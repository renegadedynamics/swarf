using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a selector that remembers nothing is owed, and how the store pays it (D6 of docs/format-4.md; the review of
/// F5). The rules, each held here by a test that fails without it:
/// <list type="number">
/// <item>A fill belongs to the graph it was owed by: the graph in which the debt first appeared pays it, from its own
/// evaluation, whatever is dispatched before its results arrive; one it couldn't pay floats, and the first shown graph
/// to settle with a good selection pays it.</item>
/// <item>Filling is not an edit: no undo step, the document no more changed than it was, the count of edits untouched,
/// what the last edit said left as it was.</item>
/// <item>Undo and redo never undo a fill: it reaches the selector in every graph the history holds.</item>
/// <item>No warning while the answer is on its way: a selector waiting to be paid is shown as being worked out, and
/// warns only once its graph has settled without paying it.</item>
/// <item>Remembering anew is a deliberate act: nothing else replaces what a selector remembers.</item>
/// <item>In a loop's body, the last pass.</item>
/// <item>The queue is bounded by new debts, not by edits; it goes with the document, and with the last graph that
/// needs it; and nothing waits for ever on an evaluation of a graph the maker has left.</item>
/// </list>
/// The store's posted work is run by hand (<see cref="PumpedStore"/>), so "before the results arrive" is exact: no
/// result has reached the state until the test runs the queue.
/// </summary>
public sealed class SelectorFillTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    private static Node Box(string name) => N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName(name);

    private static Node Bore(string name) => N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(40)), ("align", new Literal(new ChoiceValue("centre")))).WithName(name);

    private static Node Named(AppState s, string name) => s.Graph.EveryNode().Single(n => n.Name == name);

    private static Node Named(Graph graph, string name) => graph.EveryNode().Single(n => n.Name == name);

    /// <summary>A fillet of a shape's top edges that remembers nothing: as a file written elsewhere holds one.</summary>
    private static Node Fillet(Node of, string name = "rounded", string steps = ".GroupBy(Axis.Z).Last()") =>
        N("op.fillet", ("edges", Sel.Edges(Ref(of), steps)), ("radius", Mm(1))).WithName(name);

    /// <summary>The top edges of the 40 × 30 × 10 box, as a selector remembers them.</summary>
    private static readonly Expectation TopEdges = Sel.Remembered(40, 30, 10, ".GroupBy(Axis.Z).Last()"); // the box stands on the XY plane (D13)

    private static AppState Ruled(AppState s) => Sel.Ruled(s);

    private static PumpedStore Open(params Node[] nodes)
    {
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(nodes), "selectors.swarf"));
        return store;
    }

    private static bool WarnsNotRemembered(Value? value) => value?.Warnings.Any(w => w.Code == BuiltIn.NotRemembered) == true;

    private static string? Changed(AppState s, string node) => Changed(s, Named(s, node).Id);

    private static string? Changed(AppState s, NodeId node) =>
        s.ResultOf(node)?.Warnings.FirstOrDefault(w => w.Code == BuiltIn.SelectionChanged)?.Message;

    // ----- 2. Filling is not an edit; 4. no warning while the answer is on its way

    [Fact]
    public async Task A_file_only_opened_is_filled_from_its_own_results_and_is_no_more_changed_than_it_was()
    {
        // The fillet is held until the test lets it go, so the moment it hasn't a result is there to be seen, whatever the
        // order the thread pool runs things in. Without the hold, the fill's answer could reach the store before the first
        // run's results did, and the run the fill starts finish before its results were taken, plate and fillet together:
        // the moment never came (seen once at load 14, and made to happen by running the posts in that order).
        var fillet = new TaskCompletionSource();
        var evaluator = new Core.Evaluation.Evaluator(Registry, async (work, token) =>
        {
            var value = await Task.Run(work, token);
            if (value is PartValue { Part: var part } && part.Faces().Count > 6) // the box rounded: its 6 faces and 4 more
            {
                await fillet.Task.WaitAsync(token);
            }

            return value;
        });
        var plate = Box("plate");
        var store = new PumpedStore(evaluator: evaluator);
        var (warned, held) = (false, false);
        store.Store.Changed += (_, after) =>
        {
            warned |= WarnsNotRemembered(after.ResultOf(Named(after, "rounded").Id));
            // Shown as being worked out, like any stale result: the plate has its result, the fillet none yet.
            held |= after.Evaluating && after.ResultOf(plate.Id) is not null && after.ResultOf(Named(after, "rounded").Id) is null;
        };
        store.Dispatch(_ => Commands.Opened(Graph.Of(plate, Fillet(plate)), "selectors.swarf"));
        var opened = store.State.Graph;
        Assert.Null(Sel.In(Named(opened, "rounded")).Expect);
        await store.Until(() => held);
        fillet.SetResult();
        await store.Settle();

        var s = store.State;
        Assert.Equal(TopEdges, Sel.In(Named(s, "rounded")).Expect);
        Assert.False(s.CanUndo);         // not an edit: there is nothing to undo
        Assert.False(s.Dirty);           // and the maker only opened it: no mark in the title, no copy kept, no question on closing
        Assert.Same(s.Graph, s.Saved);
        Assert.Equal("selectors.swarf – Swarf", s.Title);
        Assert.Equal(1, s.Edits);        // opening it was the one change of graph; the fill counted none
        Assert.False(s.Evaluating);
        Assert.False(warned);            // never said it remembers nothing: the answer was on its way
        Assert.True(held);
        Assert.Empty(Assert.IsType<PartValue>(s.ResultOf(Named(s, "rounded").Id)).Warnings);
        // The file on disk is as it was; the next save writes what is remembered.
        Assert.Contains("\"expect\": \"unset\"", GraphFile.Write(opened), StringComparison.Ordinal);
        Assert.DoesNotContain("unset", GraphFile.Write(s.Graph), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_routine_add_never_warns_that_nothing_is_remembered()
    {
        // Rewritten from the test that asserted the warning appeared after an add (the review of F5): a box and a fillet
        // from the palette, added before any result is in, so the fillet's selector can't yet say what it selects.
        var store = new PumpedStore();
        var warned = false;
        store.Store.Changed += (_, after) => warned |= after.Results.Values.Any(WarnsNotRemembered);
        store.Dispatch(s => Ruled(Commands.AddNode(Commands.AddNode(s, Registry, "part.box"), Registry, "op.fillet")));
        var fillet = store.State.Graph.Nodes[1].Id;
        Assert.Null(Sel.In(store.State.Graph[fillet]).Expect);
        var undos = store.State.History.Undo.Count;
        await store.Settle();

        Assert.False(warned);
        Assert.NotNull(Sel.In(store.State.Graph[fillet]).Expect);
        Assert.Equal(undos, store.State.History.Undo.Count); // the fill added no step
        Assert.True(store.State.Dirty);                      // the add was an edit; the fill changed nothing about that
        Assert.Empty(store.State.ResultOf(fillet)!.Warnings);
    }

    [Fact]
    public async Task A_selector_that_cant_be_paid_stays_owed_says_so_once_settled_and_is_paid_by_the_graph_that_mends_it()
    {
        // A fillet too large for the plate fails; a chamfer of its edges has nothing to select of.
        var plate = Box("plate");
        var tooLarge = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z)"), Ref(plate), Sel.Remembered(40, 30, 10, ".ParallelTo(Axis.Z)"))), ("radius", Mm(50))).WithName("tooLarge");
        var chamfer = N("op.chamfer", ("edges", Sel.Edges(Ref(tooLarge), ".GroupBy(Axis.Z).Last()")), ("length", Mm(1))).WithName("bevelled");
        var graph = Graph.Of(plate, tooLarge, chamfer);
        var store = new PumpedStore();
        var changes = 0;
        store.Store.Changed += (_, _) => changes++;
        store.Dispatch(_ => Commands.Opened(graph, "selectors.swarf"));
        await store.Settle(); // it settles: nothing to pay, so nothing to work out again, and it doesn't go round

        Assert.Same(graph, store.State.Graph);
        Assert.False(store.State.Dirty);
        Assert.True(Sel.In(Named(store.State, "bevelled")).IsOwed);
        Assert.True(Assert.IsType<ErrorValue>(store.State.ResultOf(chamfer.Id)).IsNotRun);
        Assert.InRange(changes, 1, 12); // the results arriving, and no more

        // Mended, the graph that first gives it a good selection pays it.
        store.Dispatch(s => Commands.SetArgument(s, tooLarge.Id, "radius", Mm(2)));
        await store.Settle();
        Assert.NotNull(Sel.In(Named(store.State, "bevelled")).Expect);
        Assert.Empty(Assert.IsType<PartValue>(store.State.ResultOf(chamfer.Id)).Warnings);
    }

    [Fact]
    public async Task The_root_case_worked_out_with_the_defaults_pays_no_case_for_them()
    {
        // C14: a function's defaults are an instance only where the maker previews them. The paying run works its body out
        // with its defaults as the root case (for a sketch's snapshot), and told that as an instance reached, so the store
        // paid the defaults a case when that run answered before the shown one, and not when after (15 December 2026: the
        // test below failed every time on one machine and passed on another). The tools' fill and the paying run alike
        // pay only the call reached.
        var body = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", new Input("height"))).WithName("body");
        var round = N("op.fillet", ("edges", new Selector(Selects.Edges, Ref(body), SelectorSteps.Parse(".GroupBy(ShapeKey.Length).Last()"), null)), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("height", ValueKind.Number, Dimension.Length, Default: Mm(10))], [body, round]);
        var call = N("fn.ease", ("height", Mm(80))).WithName("called");
        var graph = Graph.Of(call) with { Functions = [function] };

        var evaluation = await Selectors.Evaluated(graph, new Core.Evaluation.Evaluator(), TestContext.Current.CancellationToken);
        Assert.Equal([call.Id.Value], evaluation.Selections.Keys.Where(p => p.Node == round.Id && p.Way is not null).Select(p => p.Way));
        Assert.Equal([call.Id.Value], Sel.In((await Selectors.Filled(graph, new Core.Evaluation.Evaluator(), TestContext.Current.CancellationToken)).Functions[0].Body[1]).Cases.Ways);
    }

    [Fact]
    public async Task Each_call_remembers_its_own_case_said_as_not_checked_until_remembered()
    {
        // C14 (the owner's decision of 3 December 2026): each call remembers its own, a new one filled from the run that
        // reaches it and said as not checked yet, a note, never a warning, until the maker remembers it. Its defaults are
        // a case of their own, reached only once previewed.
        var body = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", new Input("height"))).WithName("body");
        var round = N("op.fillet", ("edges", new Selector(Selects.Edges, Ref(body), SelectorSteps.Parse(".GroupBy(ShapeKey.Length).Last()"), null)), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("height", ValueKind.Number, Dimension.Length, Default: Mm(10))], [body, round]);
        var call = N("fn.ease", ("height", Mm(80))).WithName("called");
        var graph = Graph.Of(call) with { Functions = [function] };

        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(graph, "ease.swarf") with { Editing = function.Id, PreviewWith = call.Id });
        await store.Settle();
        // The call's longest edges, 80 mm high, are its four uprights: its own, remembered as made.
        var selector = Sel.In(store.State.Graph.Functions[0].Body[1]);
        Assert.Null(selector.Expect);
        var entry = Assert.Single(selector.Cases.Entries);
        Assert.Equal(call.Id.Value, entry.Key);
        Assert.Equal(Sel.Remembered(40, 30, 80, ".GroupBy(ShapeKey.Length).Last()"), entry.Value.Expect);
        Assert.True(entry.Value.AsMade);
        Assert.False(store.State.Dirty);
        Assert.Single(store.State.History.Undo.Concat(store.State.History.Redo).DefaultIfEmpty()); // no edit: the fill is none
        var note = Assert.Single(store.State.ResultOf(round.Id)!.Warnings);
        Assert.True(note.Note);
        Assert.Equal(BuiltIn.SelectionNotChecked, note.Code);
        Assert.Equal("Not checked yet: this selector remembers what it selected when called was made (4 edges). Check it, and choose Remember this selection.",
            note.Message.Split(": ", 2)[^1] == note.Message ? note.Message : note.Message[(note.Message.IndexOf("Not checked", StringComparison.Ordinal))..]);
        Assert.Equal("as called calls it", Commands.RememberedFrom(store.State, round.Id, "edges"));

        // Remembered: checked, the note gone, an edit.
        store.Dispatch(s => Commands.Remember(s, round.Id, "edges"));
        await store.Settle();
        Assert.False(Sel.In(store.State.Graph.Functions[0].Body[1]).Cases[call.Id.Value]!.AsMade);
        Assert.Empty(store.State.ResultOf(round.Id)!.Warnings);
        Assert.Empty(Problems.Of(store.State).Items);

        // Previewed with the defaults: a case of its own, reached now, and so remembered (as made).
        store.Dispatch(s => s with { PreviewWith = Tree.Defaults });
        await store.Settle();
        var defaults = Sel.In(store.State.Graph.Functions[0].Body[1]).Cases[Ways.Defaults(function.Id)];
        Assert.Equal(Sel.Remembered(40, 30, 10, ".GroupBy(ShapeKey.Length).Last()"), defaults!.Expect);
    }

    [Fact]
    public async Task A_calls_changed_selection_is_said_at_that_call_with_its_marks_and_Remember_there_takes_that_calls()
    {
        // The fillet remembers, for the call 80 mm high, the box's top edges; its rule selects the uprights. Previewed with
        // the call, the change is said as the call's own, with its marks (its shape is the one shown); Remember there
        // remembers that call's, and nothing else.
        var body = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", new Input("height"))).WithName("body");
        var call = N("fn.ease", ("height", Mm(80))).WithName("called");
        var round = N("op.fillet", ("edges", new Selector(Selects.Edges, Ref(body), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null,
            CaseMap.Of([new(call.Id.Value, new CaseEntry(Sel.Remembered(40, 30, 80, ".GroupBy(Axis.Z).Last()")))]))), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("height", ValueKind.Number, Dimension.Length, Default: Mm(10))], [body, round]);
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(call) with { Functions = [function] }, "ease.swarf") with { Editing = function.Id, PreviewWith = call.Id });
        await store.Settle();

        var warning = store.State.ResultOf(round.Id)!.Warnings.Single(w => w.Code == BuiltIn.SelectionChanged);
        Assert.StartsWith("Edges: This selector now selects", warning.Message);
        Assert.NotEmpty(warning.Where);
        Assert.Null(Commands.CanRemember(store.State, round.Id, "edges"));
        Assert.Equal("as called calls it", Commands.RememberedFrom(store.State, round.Id, "edges"));
        // What is made from the call says so, naming it, once in the problems list.
        Assert.Contains(store.State.ResultOf(call.Id)!.Warnings, w => w.Code == BuiltIn.MadeFromChangedSelection && w.Message.Contains("as called calls it", StringComparison.Ordinal));

        store.Dispatch(s => Commands.Remember(s, round.Id, "edges"));
        await store.Settle();
        Assert.Equal(Sel.Remembered(40, 30, 80, ".ParallelTo(Axis.Z)"), Sel.In(store.State.Graph.Functions[0].Body[1]).Cases[call.Id.Value]!.Expect);
        Assert.Empty(store.State.ResultOf(round.Id)!.Warnings);
        Assert.DoesNotContain(store.State.ResultOf(call.Id)!.Warnings, w => w.Code == BuiltIn.MadeFromChangedSelection);
    }

    [Fact]
    public async Task A_call_whose_selection_fails_says_so_there_and_is_paid_by_the_run_that_mends_it()
    {
        // A function with no defaults, called first with a sketch, whose edges none of them stand upright, so the body's
        // selector selects nothing there; then with a solid. Each call is its own: the solid's is paid at once; the
        // sketch's says its error where it is previewed, and is paid by the first run that reaches it with a good
        // selection, as a fill, not an edit.
        var sketch = Node.Create("sketch.drawn", 1).WithName("outline");
        sketch = Core.Sketching.SketchNodes.WithText(sketch, Core.Sketching.Drawing.Rectangle).Sketch!;
        var plate = Box("plate");
        var round = N("op.fillet", ("edges", new Selector(Selects.Edges, new Input("shape"), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("shape", ValueKind.Any)], [round]);
        var first = N("fn.ease", ("shape", Ref(sketch))).WithName("flat");
        var second = N("fn.ease", ("shape", Ref(plate))).WithName("solid");
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(sketch, plate, first, second) with { Functions = [function] }, "ease.swarf") with { Editing = function.Id, PreviewWith = second.Id });
        await store.Settle();

        var s = store.State;
        var cases = Sel.In(Named(s, "eased")).Cases;
        Assert.Equal([second.Id.Value], cases.Ways);
        Assert.Equal(4, cases[second.Id.Value]!.Expect.Count);
        Assert.False(s.Dirty);

        store.Dispatch(state => state with { PreviewWith = first.Id });
        await store.Settle();
        Assert.Equal("swarf.selects-nothing", Assert.IsType<ErrorValue>(store.State.ResultOf(round.Id)).Code); // loud, at that call

        store.Dispatch(state => Commands.SetArgument(state, first.Id, "shape", Ref(plate)));
        await store.Settle();
        s = store.State;
        Assert.Equal(4, Sel.In(Named(s, "eased")).Cases[first.Id.Value]!.Expect.Count);
        Assert.Single(s.History.Undo); // the edit, and no more: the fill is none
    }

    [Fact]
    public async Task A_call_the_graph_doesnt_reach_owes_nothing_shows_nothing_and_nothing_is_made_from_it()
    {
        // The case swarf.selection-unchecked was for (retired, C14): a function with no default, first called inside a
        // branch not taken, then called where the graph reaches it. The reached call is checked against its own case;
        // the one not reached makes nothing, so nothing carries anything from it, and its preview has nothing to show,
        // never the defaults under its name.
        var plate = Box("plate");
        var round = N("op.fillet", ("edges", new Selector(Selects.Edges, new Input("shape"), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("shape", ValueKind.Any)], [round]);
        var first = N("fn.ease", ("shape", Ref(plate))).WithName("flat");
        var never = N(Flow.If, ("condition", new Literal(new BooleanValue(false))), ("from", Ref(plate))).WithName("never").WithBlocks(Block.Of("then", first), Block.Of("else"));
        var second = N("fn.ease", ("shape", Ref(plate))).WithName("solid");
        var graph = Graph.Of(plate, never, second) with { Functions = [function] };
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(graph, "ease.swarf") with { Editing = function.Id, PreviewWith = second.Id });
        await store.Settle();

        var s = store.State;
        Assert.Equal([second.Id.Value], Sel.In(Named(s, "eased")).Cases.Ways);
        Assert.DoesNotContain(s.Results.Values.SelectMany(v => v.Warnings), w => w.Code is "swarf.selection-unchecked" or BuiltIn.SelectionChanged);

        store.Dispatch(state => state with { PreviewWith = first.Id });
        await store.Settle();
        s = store.State;
        Assert.Equal(AppStore.CallNotReached, Assert.IsType<ErrorValue>(s.ResultOf(round.Id)).Code);
        Assert.Same(s.Graph, Commands.Remember(s, round.Id, "edges").Graph);
        Assert.False(s.Dirty);

        // And the tools' own evaluation pays the reached call alone.
        Assert.Equal([second.Id.Value], Sel.In((await Selectors.Filled(graph, new Core.Evaluation.Evaluator(), TestContext.Current.CancellationToken)).Functions[0].Body[0]).Cases.Ways);
    }

    // ----- 1. A fill belongs to the graph it was owed by

    [Fact]
    public async Task An_edit_dispatched_before_the_first_results_arrive_cant_get_in_ahead_of_the_fill()
    {
        // The confirmed fault, in the app: a block, a bore, and a fillet of the block's top edges that remembers
        // nothing. Before any result has arrived, a Cut is added after the bore: it takes the block's place (D2, rule
        // 3), so the fillet rounds the cut and selects five edges, the hole's rim among them. The fillet is owed what
        // it selected in the graph as it was opened, four; filled from the edit's graph it would remember five and say
        // nothing.
        var (block, bore) = (Box("block"), Bore("bore"));
        var store = Open(block, bore, Fillet(block));
        Assert.Empty(store.State.Results); // nothing has arrived: the queue hasn't been run
        store.Dispatch(s => Commands.AddNode(s with { Selected = bore.Id }, Registry, "op.cut"));
        var cut = store.State.Graph.Nodes[2];
        Assert.Equal(Ref(cut), Sel.Of(Named(store.State, "rounded"))); // the edit moved the fillet onto the cut
        Assert.True(Sel.In(Named(store.State, "rounded")).IsOwed);
        await store.Settle();

        var s = store.State;
        Assert.Equal(TopEdges, Sel.In(Named(s, "rounded")).Expect); // the opened graph's four
        Assert.Contains("5 edges instead of 4", Changed(s, "rounded"), StringComparison.Ordinal);
        // The opened graph, now an undo step, was paid too, and is what undo goes back to.
        var before = Assert.Single(s.History.Undo).Graph;
        Assert.Equal(TopEdges, Sel.In(Named(before, "rounded")).Expect);
        Assert.Equal(Ref(block), Sel.Of(Named(before, "rounded")));
        Assert.Equal(2, s.Edits); // the open and the add: the fill counted none
    }

    [Fact]
    public async Task A_debt_its_own_graph_couldnt_pay_floats_and_is_paid_by_the_graph_that_settles_never_one_passed_through()
    {
        // Rewritten with the third review of F5, which replaced "the earliest graph that gives a good selection pays"
        // for a debt its own graph couldn't pay: such a debt has no earlier right answer for an edit to overtake, and
        // the graphs a maker passes through on the way to mending it aren't ones they settled on. So it floats, and the
        // first shown evaluation to finish with a good selection pays it. A fillet too large fails, so a chamfer of its
        // top edges is owed and can't be paid by the graph as opened.
        var plate = Box("plate");
        var bore = Bore("bore");
        var tooLarge = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z)"), Ref(plate), Sel.Remembered(40, 30, 10, ".ParallelTo(Axis.Z)"))), ("radius", Mm(50))).WithName("eased");
        var chamfer = N("op.chamfer", ("edges", Sel.Edges(Ref(tooLarge), ".GroupBy(Axis.Z).Last()")), ("length", Mm(0.5))).WithName("bevelled");
        var cut = N("op.cut", ("target", Ref(tooLarge)), ("tool", Ref(bore))).WithName("drilled");
        AppState Mend(AppState s) => Commands.SetArgument(s, tooLarge.Id, "radius", Mm(2));
        AppState Drill(AppState s) => Commands.TakePlace(Commands.Edit(s, s.Graph.InsertAfter(tooLarge.Id, cut)), Registry, cut.Id);

        // Mended, then a Cut of the bore put between before the mend's results: the chamfer moves onto the cut (nine
        // edges, with the hole's rim). Neither edit makes a new debt, so neither queues anything; the graph that
        // settles is the cut's, and it pays.
        var store = Open(plate, bore, tooLarge, chamfer);
        await store.Settle();
        Assert.True(Sel.In(Named(store.State, "bevelled")).IsOwed);
        store.Dispatch(Mend);
        store.Dispatch(Drill);
        Assert.Equal(0, store.Store.Queued);
        await store.Settle();
        Assert.Equal(9, Sel.In(Named(store.State, "bevelled")).Expect!.Count);
        Assert.Null(Changed(store.State, "bevelled"));

        // Where the mended graph does settle, it pays (eight), and the cut after it warns.
        store = Open(plate, bore, tooLarge, chamfer);
        await store.Settle();
        store.Dispatch(Mend);
        await store.Settle();
        Assert.Equal(8, Sel.In(Named(store.State, "bevelled")).Expect!.Count);
        store.Dispatch(Drill);
        await store.Settle();
        Assert.Equal(8, Sel.In(Named(store.State, "bevelled")).Expect!.Count);
        Assert.Contains("9 edges instead of 8", Changed(store.State, "bevelled"), StringComparison.Ordinal);
    }

    // ----- 3. Undo and redo never undo a fill

    [Fact]
    public async Task Undo_and_redo_never_bring_back_a_selector_to_be_filled_again_from_another_graph()
    {
        // Add a fillet, let it fill, insert a cut above it (it warns), undo twice, redo twice: the warning is as it
        // was and nothing was remembered anew.
        var (block, bore) = (Box("block"), Bore("bore"));
        var store = Open(block, bore);
        await store.Settle();
        store.Dispatch(s => Ruled(Commands.AddNode(s with { Selected = bore.Id }, Registry, "op.fillet")));
        var fillet = store.State.Graph.Nodes[2].Id;
        store.Dispatch(s => Commands.SelectOf(s, Registry, fillet, "edges", block.Id));
        await store.Settle();
        var four = Sel.In(store.State.Graph[fillet]).Expect;
        Assert.Equal(TopEdges, four);

        store.Dispatch(s => Commands.AddNode(s with { Selected = bore.Id }, Registry, "op.cut"));
        await store.Settle();
        var warning = Changed(store.State, fillet);
        Assert.Contains("5 edges instead of 4", warning, StringComparison.Ordinal);
        var cutGraph = store.State.Graph;

        store.Dispatch(Commands.Undo);
        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.True(store.State.Graph.Find(fillet) is null || Sel.In(store.State.Graph[fillet]).Expect is not null);
        store.Dispatch(Commands.Redo);
        Assert.Equal(four, Sel.In(store.State.Graph[fillet]).Expect); // back at once: remembered in the history, not filled again
        store.Dispatch(Commands.Redo);
        await store.Settle();

        Assert.Same(cutGraph, store.State.Graph);
        Assert.Equal(four, Sel.In(store.State.Graph[fillet]).Expect);
        Assert.Equal(warning, Changed(store.State, fillet));
    }

    [Fact]
    public async Task A_fill_reaches_its_graph_where_it_sits_in_the_history_even_undone_before_its_results_arrived()
    {
        var block = Box("block");
        var store = Open(block);
        await store.Settle();
        // A fillet added and undone before any of its results arrive: its graph is a redo step when it is paid.
        store.Dispatch(s => Ruled(Commands.AddNode(s, Registry, "op.fillet")));
        var fillet = store.State.Graph.Nodes[1].Id;
        store.Dispatch(Commands.Undo);
        Assert.True(Sel.In(Assert.Single(store.State.History.Redo).Graph[fillet]).IsOwed);
        await store.Settle();
        Assert.Equal(TopEdges, Sel.In(Assert.Single(store.State.History.Redo).Graph[fillet]).Expect);
        Assert.False(store.State.CanUndo && store.State.Graph.Find(fillet) is not null);

        // Redone, it is there remembering, at once: nothing is owed, so nothing can be paid by a later graph.
        store.Dispatch(Commands.Redo);
        Assert.Equal(TopEdges, Sel.In(store.State.Graph[fillet]).Expect);
        await store.Settle();
    }

    [Fact]
    public async Task A_graph_that_turns_up_holding_a_selector_already_paid_is_given_what_was_paid_on_the_way_in()
    {
        // A node copied while its selector was owed (the clipboard keeps it as it was), pasted after the block has
        // been made far taller: it would be paid by the later graph, remembering a selection 200 mm up. The store's
        // ledger pays it what the selector was paid, before the graph it arrives in is anything's.
        var block = Box("block");
        var store = Open(block, Fillet(block));
        var copied = Sel.In(Named(store.State, "rounded")); // as it was copied: owed
        Assert.True(copied.IsOwed);
        await store.Settle();
        store.Dispatch(s => Commands.SetArgument(s, block.Id, "height", Mm(200)));
        await store.Settle();

        var pasted = N("op.chamfer", ("edges", copied), ("length", Mm(1))).WithName("pasted");
        store.Dispatch(s => Commands.Edit(s, s.Graph.Append(pasted)));
        Assert.Equal(TopEdges, Sel.In(Named(store.State, "pasted")).Expect); // at once, from the ledger: never from this graph
        await store.Settle();
        Assert.Equal(TopEdges, Sel.In(Named(store.State, "pasted")).Expect);
        // And it doesn't warn: the same top edges, higher up, are where they were relative to the block (D6), as a box
        // made taller always is. Paid from the later graph, it would remember them there, and no worse; but it is paid
        // what it was owed, and the ledger's answer is what is checked.
        Assert.Null(Changed(store.State, "pasted"));
    }

    // ----- 2. Filling is not an edit, to anything else either

    [Fact]
    public async Task What_the_last_edit_said_is_untouched_by_a_fill_and_its_changes_can_still_be_put_back()
    {
        // The cut's account names the fillet's input, whose selector is then paid: the account is the same object (a
        // message the maker dismissed stays dismissed), and its change still applies, so it can still be put back.
        var (block, bore) = (Box("block"), Bore("bore"));
        var store = Open(block, bore, Fillet(block));
        store.Dispatch(s => Commands.AddNode(s with { Selected = bore.Id }, Registry, "op.cut"));
        var told = store.State.Told;
        Assert.NotNull(told);
        var change = Assert.Single(told.Changes);
        Assert.True(Assert.IsType<Selector>(change.Now).IsOwed);
        await store.Settle();

        Assert.Same(told, store.State.Told);
        Assert.NotNull(Sel.In(Named(store.State, "rounded")).Expect);
        Assert.True(Commands.Applies(store.State.Graph, change));
        store.Dispatch(s => Commands.PutBack(s, Registry, change.Node, [change.Parameter]));
        await store.Settle();
        Assert.Equal(Ref(block), Sel.Of(Named(store.State, "rounded")));
        Assert.Equal(TopEdges, Sel.In(Named(store.State, "rounded")).Expect); // put back as it was, and paid as it was
    }

    [Fact]
    public async Task A_drag_begun_before_a_fill_is_dropped_after_it_and_takes_nothing_back()
    {
        // What the graph panel does: the drag starts from a state, previews a graph made from it, and drops that. A
        // fill arriving between is not an edit, so the drop isn't refused; and the preview, made before the fill, is
        // given what was paid before it is dropped.
        var (block, bore) = (Box("block"), Bore("bore"));
        var store = Open(block, bore, Fillet(block));
        var start = store.State;
        var preview = Moves.Step(start, bore.Id, -1, MoveMode.Carry).State.Graph; // the bore dragged above the block
        Assert.True(Sel.In(Named(preview, "rounded")).IsOwed);
        await store.Settle(); // the fill arrives mid-drag

        Assert.NotSame(start.Graph, store.State.Graph);
        Assert.Equal(start.Edits, store.State.Edits); // not an edit: the drag goes on
        var filled = store.Store.Filled(preview);
        Assert.Equal(TopEdges, Sel.In(Named(filled, "rounded")).Expect);
        store.Dispatch(s => Moves.Dropped(s, bore.Id, filled, MoveMode.Carry).State);
        Assert.Equal(["bore", "block", "rounded"], store.State.Graph.Nodes.Select(n => n.Name));
        Assert.Equal(TopEdges, Sel.In(Named(store.State, "rounded")).Expect);

        // An edit while dragging is still an edit, and the drop would be refused on it.
        var again = store.State;
        store.Dispatch(s => Commands.SetArgument(s, block.Id, "height", Mm(12)));
        Assert.NotEqual(again.Edits, store.State.Edits);
        await store.Settle();
    }

    // ----- 5. Remembering anew is a deliberate act

    [Fact]
    public async Task A_selector_given_again_as_it_is_keeps_what_it_remembers_and_another_rule_or_shape_is_another_selector()
    {
        var (block, bore) = (Box("block"), Bore("bore"));
        var store = Open(block, bore, Fillet(block));
        await store.Settle();
        var s = store.State;
        var fillet = Named(s, "rounded");
        var held = Sel.In(fillet);

        // The same shape and steps, with nothing remembered (as the tools' text gives one): nothing changes.
        Assert.Same(s, Commands.SetArgument(s, fillet.Id, "edges", Sel.Edges(Ref(block), ".GroupBy(Axis.Z).Last()")));
        Assert.Same(s, Commands.SetSteps(s, fillet.Id, "edges", SelectorSteps.Parse(".GroupBy(Axis.Z).Last()")));
        Assert.Same(s, Commands.SelectOf(s, Registry, fillet.Id, "edges", block.Id));
        Assert.Same(s, Commands.Remember(s, fillet.Id, "edges")); // it remembers exactly what it selects

        // Another rule, or another shape, is another selector: it remembers nothing of the old one, and is owed its own.
        var stepped = Sel.In(Commands.SetSteps(s, fillet.Id, "edges", SelectorSteps.Parse(".ParallelTo(Axis.Z)")).Graph[fillet.Id]);
        Assert.True(stepped.IsOwed);
        Assert.NotSame(held.Owed, stepped.Owed);
        var moved = Sel.In(Commands.SelectOf(s, Registry, fillet.Id, "edges", bore.Id).Graph[fillet.Id]);
        Assert.True(moved.IsOwed);
        Assert.NotSame(held.Owed, moved.Owed);
        // Picks know what they select, having been made on the solid in the view: that is remembered at once.
        var picked = Sel.Remembered(40, 30, 10, ".ParallelTo(Axis.Z)");
        Assert.Equal(picked, Sel.In(Commands.SetSteps(s, fillet.Id, "edges", SelectorSteps.Parse(".ParallelTo(Axis.Z)"), picked).Graph[fillet.Id]).Expect);
        Assert.Equal(picked, Sel.In(Commands.UseSelection(s, Registry, fillet.Id, "edges", Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z)"), picked, block.Id).Graph[fillet.Id]).Expect);

        // A step taking the block's place keeps the selector, and what it remembers: only its shape's reference moves.
        var cut = Commands.AddNode(s with { Selected = bore.Id }, Registry, "op.cut");
        Assert.Equal(TopEdges, Sel.In(Named(cut, "rounded")).Expect);
        Assert.Same(held.Owed, Sel.In(Named(cut, "rounded")).Owed);
    }

    [Fact]
    public async Task Remember_this_selection_says_why_it_cant_while_the_result_isnt_in_and_takes_the_result_when_it_is()
    {
        // A fillet remembering eight edges where its rule selects four: it warns, until that is accepted.
        var plate = Box("plate");
        var stale = TopEdges with { Count = 8 };
        var fillet = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(plate), stale)), ("radius", Mm(2))).WithName("eased");
        var store = Open(plate, fillet);

        // Not worked out yet: pressed now it would do nothing, so it says to wait, and changes nothing.
        Assert.Equal("Wait for the model to be worked out.", Commands.CanRemember(store.State, fillet.Id, "edges"));
        Assert.Same(store.State, Commands.Remember(store.State, fillet.Id, "edges"));

        await store.Settle();
        Assert.Equal(BuiltIn.SelectionChanged, Assert.Single(store.State.ResultOf(fillet.Id)!.Warnings).Code);
        Assert.Equal(stale, Sel.In(Named(store.State, "eased")).Expect); // never overwritten by a fill: it remembers something
        Assert.Null(Commands.CanRemember(store.State, fillet.Id, "edges"));

        store.Dispatch(s => Commands.Remember(s, fillet.Id, "edges"));
        await store.Settle();
        Assert.Equal(TopEdges, Sel.In(Named(store.State, "eased")).Expect);
        Assert.Single(store.State.History.Undo); // an edit like any other, undone like any other
        Assert.Empty(store.State.ResultOf(fillet.Id)!.Warnings);

        // No rule, and a rule that selects nothing, each say why there is nothing to remember.
        store.Dispatch(s => Commands.SetSteps(s, fillet.Id, "edges", null));
        await store.Settle();
        Assert.Equal("Nothing is chosen yet, so there is nothing to remember.", Commands.CanRemember(store.State, fillet.Id, "edges"));
        store.Dispatch(s => Commands.SetSteps(s, fillet.Id, "edges", SelectorSteps.Parse(".Where(GeomType.Circle)")));
        await store.Settle();
        Assert.Equal("It selects nothing that can be remembered: see the node's message.", Commands.CanRemember(store.State, fillet.Id, "edges"));
    }

    // ----- 6. In a loop's body, the last pass

    [Fact]
    public async Task In_a_loops_body_each_pass_is_paid_its_own_and_Remember_takes_the_pass_shown()
    {
        // Each pass bevels the top edges of the running result, so the top face is 2 mm smaller each way every pass:
        // 40 × 30 before the first pass, 38 × 28 before the second, 36 × 26 before a third. Each pass remembers its own
        // (C14, 3 December 2026), paid from the run that reaches it; the selection shown is the last pass's.
        var block = Box("block");
        var loop = N(Flow.Repeat, ("count", new Literal(new NumberValue(2, Dimension.None))), ("from", Ref(block))).WithName("stepped");
        var chamfer = N("op.chamfer", ("edges", Sel.Edges(Ref(loop), ".GroupBy(Axis.Z).Last()")), ("length", Mm(1))).WithName("eased");
        var store = Open(block, loop.WithBlocks(Block.Of("body", chamfer)));
        await store.Settle();
        CaseMap Cases() => Sel.In(Named(store.State, "eased")).Cases;
        Assert.Null(Sel.In(Named(store.State, "eased")).Expect);
        Assert.Equal([40, 30, 0], Cases()[Ways.Pass(null, loop.Id, 0)]!.Expect.Around.Size);
        Assert.Equal([38, 28, 0], Cases()[Ways.Pass(null, loop.Id, 1)]!.Expect.Around.Size);
        Assert.Equal(4, Assert.IsAssignableFrom<SelectionValue>(Selectors.Selection(store.State, chamfer.Id, "edges")).Count);

        store.Dispatch(s => Commands.SetArgument(s, loop.Id, "count", new Literal(new NumberValue(3, Dimension.None))));
        await store.Settle();
        Assert.Equal([36, 26, 0], Cases()[Ways.Pass(null, loop.Id, 2)]!.Expect.Around.Size); // the new pass, its own
        Assert.True(Cases()[Ways.Pass(null, loop.Id, 2)]!.AsMade);
        store.Dispatch(s => Commands.Remember(s, chamfer.Id, "edges"));
        Assert.False(Cases()[Ways.Pass(null, loop.Id, 2)]!.AsMade); // the last pass, as the maker sees it, now checked
        Assert.True(Cases()[Ways.Pass(null, loop.Id, 1)]!.AsMade); // the others still to look at
        await store.Settle();
    }

    // ----- A copy and its original share a debt, and are each paid their own

    [Fact]
    public async Task A_copy_and_its_original_in_the_graph_that_pays_are_each_paid_their_own_selection()
    {
        // Found by reading (the third review of F5): a copy keeps its original's debt, and the debt was paid once, from
        // whichever came first in reading order, so a copy whose shape is another solid remembered what the original
        // selected: loud afterwards, but stored wrong. A group holding a box and a fillet of it, duplicated, and the
        // copy's box made twice as long, in one command (as an assistant's call is), before any result arrives.
        var inner = Box("inner");
        var part = N(Flow.Group).WithName("part").WithBlocks(Block.Of("nodes", inner, Fillet(inner)));
        var store = Open(part);
        NodeId copied = default;
        store.Dispatch(s =>
        {
            var duplicated = Commands.Duplicate(s, Registry, part.Id);
            copied = duplicated.Selected!.Value;
            return Commands.SetArgument(duplicated, duplicated.Graph[copied].Blocks[0].Nodes[0].Id, "length", Mm(80));
        });
        var (original, copy) = (Sel.In(store.State.Graph[part.Id].Blocks[0].Nodes[1]), Sel.In(store.State.Graph[copied].Blocks[0].Nodes[1]));
        Assert.Same(original.Owed, copy.Owed); // one debt, held at two places
        await store.Settle();

        Assert.Equal(TopEdges, Sel.In(store.State.Graph[part.Id].Blocks[0].Nodes[1]).Expect);
        Assert.Equal([80, 30, 0], Sel.In(store.State.Graph[copied].Blocks[0].Nodes[1]).Expect!.Around.Size); // its own, the longer box's
        Assert.Null(Changed(store.State, store.State.Graph[copied].Blocks[0].Nodes[1].Id));

        // And where both are in one graph from the start, as the tools and the examples fill one.
        var (a, b) = (Box("a"), N("part.box", ("length", Mm(80)), ("width", Mm(30)), ("height", Mm(10))).WithName("b"));
        var first = Sel.Edges(Ref(a), ".GroupBy(Axis.Z).Last()");
        var second = first.Following(argument => Equals(argument, Ref(a)) ? Ref(b) : argument);
        Assert.Same(first.Owed, second.Owed);
        var graph = Graph.Of(a, b, N("op.fillet", ("edges", first), ("radius", Mm(1))).WithName("ra"), N("op.fillet", ("edges", second), ("radius", Mm(1))).WithName("rb"));
        var filled = await Sel.Filled(graph);
        Assert.Equal(TopEdges, Sel.In(Named(filled, "ra")).Expect);
        Assert.Equal([80, 30, 0], Sel.In(Named(filled, "rb")).Expect!.Around.Size);
    }

    [Fact]
    public async Task A_copy_made_after_an_edit_and_before_the_answer_is_paid_what_its_original_is_and_warns()
    {
        // Confirmed by running (the fourth review of F5): the Cut moves the owed fillet onto the cut, five top edges,
        // and the fillet is then duplicated, all before any result arrives. The copy is the same selector (the same
        // shape, the same rule, in the same graph), so it is the same selection: owed what the opened graph pays, four,
        // and warning of five, as its original does. Owed by its own graph, it remembered the five in silence, and
        // what a copy remembered depended on whether it was made before the answer or after.
        var (block, bore) = (Box("block"), Bore("bore"));
        var store = Open(block, bore, Fillet(block));
        store.Dispatch(s => Commands.AddNode(s with { Selected = bore.Id }, Registry, "op.cut"));
        var original = Named(store.State, "rounded").Id;
        store.Dispatch(s => Commands.Duplicate(s, Registry, original));
        var copy = store.State.Selected!.Value;
        Assert.NotEqual(original, copy);
        Assert.Equal(Sel.Of(store.State.Graph[original]), Sel.Of(store.State.Graph[copy]));
        Assert.Same(Sel.In(store.State.Graph[original]).Owed, Sel.In(store.State.Graph[copy]).Owed);
        Assert.Equal(1, store.Store.Queued); // the copy waits for the opened graph's answer: nothing more is queued
        await store.Settle();

        var s = store.State;
        Assert.Equal(TopEdges, Sel.In(s.Graph[original]).Expect);
        Assert.Equal(TopEdges, Sel.In(s.Graph[copy]).Expect);
        Assert.Contains("5 edges instead of 4", Changed(s, original), StringComparison.Ordinal);
        Assert.Contains("5 edges instead of 4", Changed(s, copy), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_selector_cut_and_pasted_before_the_answer_is_paid_what_it_was_owed_and_warns()
    {
        // A move, not a copy: the owed fillet, moved onto the cut, is cut and pasted back after the cut before any
        // result arrives. The paste has new ids and keeps the debt; it is the same selector, so it is paid the opened
        // graph's four and warns of five.
        var (block, bore) = (Box("block"), Bore("bore"));
        var store = Open(block, bore, Fillet(block));
        store.Dispatch(s => Commands.AddNode(s with { Selected = bore.Id }, Registry, "op.cut"));
        var cut = store.State.Graph.Nodes[2].Id;
        var fillet = Named(store.State, "rounded");
        var clip = Clip.Of(store.State.Graph, fillet.Id)!;
        store.Dispatch(s => Commands.DeleteNode(s with { Selected = fillet.Id }, fillet.Id, Registry));
        store.Dispatch(s => Commands.Paste(s with { Selected = cut }, Registry, clip).State);
        var pasted = Named(store.State, "rounded");
        Assert.NotEqual(fillet.Id, pasted.Id);
        Assert.Same(Sel.In(fillet).Owed, Sel.In(pasted).Owed);
        Assert.Equal(1, store.Store.Queued);
        await store.Settle();

        Assert.Equal(TopEdges, Sel.In(Named(store.State, "rounded")).Expect);
        Assert.Contains("5 edges instead of 4", Changed(store.State, "rounded"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_copy_made_after_the_answer_carries_what_its_original_remembers_and_warns()
    {
        var (block, bore) = (Box("block"), Bore("bore"));
        var store = Open(block, bore, Fillet(block));
        store.Dispatch(s => Commands.AddNode(s with { Selected = bore.Id }, Registry, "op.cut"));
        await store.Settle();
        var original = Named(store.State, "rounded").Id;
        store.Dispatch(s => Commands.Duplicate(s, Registry, original));
        var copy = store.State.Selected!.Value;
        await store.Settle();

        // What was said of the original and isn't answered comes with it, beside the edges as they were (C14).
        var held = Sel.In(store.State.Graph[copy]).Expect!;
        Assert.Equal(TopEdges, held with { Doubt = null });
        Assert.Contains("5 edges instead of 4", held.Doubt, StringComparison.Ordinal);
        Assert.Contains("5 edges instead of 4", Changed(store.State, copy), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_group_duplicated_with_its_solid_before_the_answer_is_another_selection_owed_by_its_own_graph()
    {
        // The copy's selector is of the copied solid: another shape, so another selection, and its own graph pays it.
        var inner = Box("inner");
        var part = N(Flow.Group).WithName("part").WithBlocks(Block.Of("nodes", inner, Fillet(inner)));
        var store = Open(part);
        store.Dispatch(s => Commands.Duplicate(s, Registry, part.Id));
        var copied = store.State.Selected!.Value;
        Assert.NotEqual(Sel.Of(store.State.Graph[part.Id].Blocks[0].Nodes[1]), Sel.Of(store.State.Graph[copied].Blocks[0].Nodes[1]));
        Assert.Equal(2, store.Store.Queued); // the opened graph for the original, the duplicate's for the copy
        await store.Settle();

        var (original, copy) = (store.State.Graph[part.Id].Blocks[0].Nodes[1], store.State.Graph[copied].Blocks[0].Nodes[1]);
        Assert.Equal(TopEdges, Sel.In(original).Expect);
        Assert.Equal(TopEdges, Sel.In(copy).Expect);
        Assert.Null(Changed(store.State, original.Id));
        Assert.Null(Changed(store.State, copy.Id));
    }

    // ----- 7. The queue is bounded by new debts, not by edits; and nothing waits for ever

    /// <summary>An operation for tests that gives 10 mm, and, given 1, first waits until <see cref="Open"/> is set (or
    /// its run is cancelled), then gives <see cref="Shut"/>: an evaluation that is stuck for as long as a test wants,
    /// with no clock.</summary>
    private sealed class Gate : IDisposable
    {
        public ManualResetEventSlim Open { get; } = new(false);

        // What it gives, in millimetres, once opened after being shut.
        public double Shut { get; init; } = 10;

        // Whether, once opened after being shut, it makes the evaluator itself fail. The evaluator turns anything else an
        // operation throws into an error value, so a cancellation no run asked for is the one way to do that.
        public bool Throws { get; init; }

        public Registry Registry => new(BuiltIn.All.Append(new Operation
        {
            Id = "test.gate", DisplayName = "Gate", Category = "Test", NameStem = "gate",
            Parameters = [new Parameter("shut", "Shut", ValueKind.Number) { Default = new NumberValue(0, Dimension.None) }],
            Output = ValueKind.Number,
            Chain = Chain.None,
            Export = e => e["shut"],
            Evaluate = i =>
            {
                if (i["shut"] is NumberValue { Number: 1 })
                {
                    Open.Wait(Kerf.Cancellation.Current);
                    if (Throws)
                    {
                        throw new OperationCanceledException("The test's gate failed, as it was asked to.");
                    }

                    return new NumberValue(Shut, Dimension.Length);
                }

                return new NumberValue(10, Dimension.Length);
            },
        }));

        public static Node Node(double shut) => N("test.gate", ("shut", new Literal(new NumberValue(shut, Dimension.None)))).WithName("gate");

        public void Dispose()
        {
            Open.Set(); // whatever the test did, nothing is left waiting
            Open.Dispose();
        }
    }

    // A function whose body rounds its input, with no call and no default: its body is reached by no evaluation, so
    // what its selector is owed can never be paid.
    private static Function Unreachable() =>
        new("fn.ease", "Ease", [new FunctionInput("shape", ValueKind.Any)],
            [N("op.fillet", ("edges", new Selector(Selects.Edges, new Input("shape"), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(1))).WithName("eased")]);

    [Fact]
    public async Task Six_edits_with_a_debt_that_can_never_be_paid_queue_no_more_than_the_first_graph()
    {
        // Confirmed by running: each edit queued a whole evaluation that nothing cancelled, six for six quick edits.
        var plate = Box("plate");
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(plate) with { Functions = [Unreachable()] }, "ease.swarf"));
        Assert.Equal(1, store.Store.Queued); // the debt is new here: this graph is asked whether it can pay
        foreach (var height in new[] { 11.0, 12, 13, 14, 15, 16 })
        {
            store.Dispatch(s => Commands.SetArgument(s, plate.Id, "height", Mm(height)));
        }

        Assert.Equal(1, store.Store.Queued); // none of the six made a new debt
        await store.Settle();
        Assert.Equal(0, store.Store.Queued);
        Assert.True(Sel.In(store.State.Graph.Functions[0].Body[0]).IsOwed); // and still owed: nothing reaches it
    }

    [Fact]
    public async Task A_drag_over_a_failed_shape_queues_nothing_and_its_debt_is_paid_by_the_graph_it_settles_on()
    {
        // A fillet too large fails, so a chamfer of it is owed and its own graph can't pay. The maker drags the radius
        // down to mend it: each step is a graph, sharing nothing downstream with the last, and none is one the maker
        // settled on. None queues anything, nothing is said while the drag goes on, and the graph it ends on pays.
        var plate = Box("plate");
        var tooLarge = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z)"), Ref(plate), Sel.Remembered(40, 30, 10, ".ParallelTo(Axis.Z)"))), ("radius", Mm(50))).WithName("eased");
        var chamfer = N("op.chamfer", ("edges", Sel.Edges(Ref(tooLarge), ".GroupBy(Axis.Z).Last()")), ("length", Mm(0.5))).WithName("bevelled");
        var store = Open(plate, tooLarge, chamfer);
        await store.Settle();
        Assert.True(Sel.In(Named(store.State, "bevelled")).IsOwed);
        Assert.True(WarnsNotRemembered(store.State.ResultOf(chamfer.Id)) || store.State.ResultOf(chamfer.Id) is ErrorValue);

        var warned = false;
        store.Store.Changed += (_, after) => warned |= WarnsNotRemembered(after.ResultOf(chamfer.Id));
        foreach (var radius in new[] { 40.0, 30, 20, 10, 5, 2 })
        {
            store.Dispatch(s => Commands.SetArgument(s, tooLarge.Id, "radius", Mm(radius)));
            Assert.Equal(0, store.Store.Queued);
        }

        await store.Settle();
        Assert.Equal(8, Sel.In(Named(store.State, "bevelled")).Expect!.Count); // the eased plate's eight top edges
        Assert.Empty(Assert.IsType<PartValue>(store.State.ResultOf(chamfer.Id)).Warnings);
        Assert.False(warned);
    }

    [Fact]
    public async Task Opening_another_document_empties_the_queue()
    {
        var block = Box("block");
        var store = Open(block, Fillet(block));
        Assert.Equal(1, store.Store.Queued);
        store.Dispatch(_ => Commands.Opened(Graph.Of(Box("other")), "other.swarf"));
        Assert.Equal(0, store.Store.Queued); // nothing owed to the last document is wanted, nor waited for
        await store.Settle();
        Assert.Equal("other", Assert.Single(store.State.Graph.Nodes).Name);
    }

    [Fact]
    public async Task An_evaluation_owed_to_a_debt_no_graph_holds_any_longer_is_abandoned()
    {
        // A fillet added and undone before its results arrive is still held by the redo step, so its evaluation is still
        // wanted; an edit then clears the redo history, and nothing holds the debt: the evaluation goes.
        var block = Box("block");
        var store = Open(block);
        await store.Settle();
        store.Dispatch(s => Ruled(Commands.AddNode(s, Registry, "op.fillet")));
        Assert.Equal(1, store.Store.Queued);
        store.Dispatch(Commands.Undo);
        Assert.Equal(1, store.Store.Queued);
        store.Dispatch(s => Commands.SetArgument(s, block.Id, "height", Mm(12)));
        Assert.False(store.State.CanRedo);
        Assert.Equal(0, store.Store.Queued);
        await store.Settle();
    }

    [Fact]
    public async Task An_owed_evaluation_that_never_answers_blocks_nothing_once_patience_is_out_and_still_pays_if_it_does()
    {
        // A plate whose height comes from a gate, shut: the graph as opened can't be worked out until the gate opens.
        // The fillet's debt is new there, so that graph's evaluation, which nothing cancels, is the one to pay it. The
        // maker opens the gate's input (an edit), and the shown graph settles; the evaluation owed is still stuck.
        using var gate = new Gate();
        var time = new ManualTime();
        var store = new PumpedStore(gate.Registry, time);
        var shut = Gate.Node(1);
        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Ref(shut))).WithName("plate");
        var fillet = Fillet(plate);
        store.Dispatch(_ => Commands.Opened(Graph.Of(shut, plate, fillet), "gate.swarf"));
        store.Dispatch(s => Commands.SetArgument(s, shut.Id, "shut", new Literal(new NumberValue(0, Dimension.None))));

        // Settled, but for what it waits on: the fillet held as being worked out, and not idle; patience is running.
        await store.Until(() => time.Armed);
        Assert.Null(store.State.ResultOf(fillet.Id));
        Assert.NotNull(store.State.ResultOf(plate.Id));
        Assert.False(store.Store.Idle.IsCompleted);

        // Patience out: set aside, and nothing waits for it. Idle, so an assistant's call returns; and the fillet shown
        // as it is, saying that nothing is remembered.
        time.Fire();
        await store.Settle();
        Assert.Equal((0, 1), (store.Store.Queued, store.Store.SetAside));
        Assert.True(Sel.In(Named(store.State, "rounded")).IsOwed);
        Assert.True(WarnsNotRemembered(store.State.ResultOf(fillet.Id)));
        Assert.False(store.State.Evaluating);

        // A later debt is paid while it is still stuck: nothing queued behind it waits on it.
        store.Dispatch(s => Ruled(Commands.AddNode(s with { Selected = fillet.Id }, Registry, "op.chamfer")));
        var chamfer = store.State.Selected!.Value;
        await store.Settle();
        Assert.NotNull(Sel.In(store.State.Graph[chamfer]).Expect);
        Assert.True(Sel.In(Named(store.State, "rounded")).IsOwed);

        // And when it does answer, what it pays is paid then: it is still the one graph that may pay that debt.
        gate.Open.Set();
        await store.Until(() => store.Store.SetAside == 0);
        await store.Settle();
        Assert.Equal(TopEdges, Sel.In(Named(store.State, "rounded")).Expect);
        Assert.False(WarnsNotRemembered(store.State.ResultOf(fillet.Id)));
    }

    [Fact]
    public async Task An_owed_evaluation_that_fails_pays_nothing_floats_nothing_and_says_so_where_the_debt_is()
    {
        // Found by reading (the fourth review of F5): an evaluation owed to a debt that failed with an exception was
        // taken as an answer of nothing, so the debt floated and the next shown run, of a later and edited graph, paid
        // it with no warning. A failure shows nothing about what the graph it was owed by selects: the debt stays owed,
        // warns that nothing is remembered, and the failure is said. The opened graph's evaluation waits on a gate that
        // then fails; the maker's edit meanwhile is a graph that works out well.
        using var gate = new Gate { Throws = true };
        var time = new ManualTime();
        var store = new PumpedStore(gate.Registry, time);
        var shut = Gate.Node(1);
        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Ref(shut))).WithName("plate");
        var fillet = Fillet(plate);
        store.Dispatch(_ => Commands.Opened(Graph.Of(shut, plate, fillet), "gate.swarf"));
        store.Dispatch(s => Commands.SetArgument(s, shut.Id, "shut", new Literal(new NumberValue(0, Dimension.None))));
        await store.Until(() => time.Armed); // the shown graph has settled; the opened graph's evaluation waits on the gate
        gate.Open.Set();
        await store.Settle();

        Assert.Equal((0, 0), (store.Store.Queued, store.Store.SetAside)); // nothing left waiting, nothing stuck
        Assert.True(store.Store.Idle.IsCompleted);
        Assert.False(store.State.Evaluating);
        Assert.True(Sel.In(Named(store.State, "rounded")).IsOwed); // not paid by the edited graph
        var result = store.State.ResultOf(fillet.Id);
        Assert.True(WarnsNotRemembered(result));
        Assert.Contains(result!.Warnings, w => w.Code == "swarf.evaluator-failed"); // the failure isn't lost
        Assert.Null(Commands.CanRemember(store.State, fillet.Id, "edges"));         // and Remember stands beside it

        // The next graph doesn't pay it either: nothing is remembered until the maker says so.
        store.Dispatch(s => Commands.SetArgument(s, plate.Id, "length", Mm(50)));
        await store.Settle();
        Assert.True(Sel.In(Named(store.State, "rounded")).IsOwed);
        Assert.True(WarnsNotRemembered(store.State.ResultOf(fillet.Id)));

        // A new debt after it is handled as any is.
        store.Dispatch(s => Ruled(Commands.AddNode(s with { Selected = fillet.Id }, Registry, "op.chamfer")));
        var chamfer = store.State.Selected!.Value;
        await store.Settle();
        Assert.NotNull(Sel.In(store.State.Graph[chamfer]).Expect);
        Assert.False(WarnsNotRemembered(store.State.ResultOf(chamfer)));

        // Remembered, it is the maker's act, and the warnings go.
        store.Dispatch(s => Commands.Remember(s, fillet.Id, "edges"));
        await store.Settle();
        Assert.NotNull(Sel.In(Named(store.State, "rounded")).Expect);
        Assert.Empty(store.State.ResultOf(fillet.Id)!.Warnings);
    }

    [Fact]
    public async Task Held_results_are_shown_when_a_late_answer_cant_pay_after_the_shown_graph_has_settled()
    {
        // Found while building the queue: the held results were let go only where the wait ended inside the same pump,
        // so an answer arriving after the shown graph had settled, and paying nothing, left them held as "being worked
        // out" for good. Made certain here, with no clock: a function whose first call's input waits on a gate, then
        // fails (a box 0 mm high); looked at with its second call, which selects well but isn't what pays.
        using var gate = new Gate { Shut = 0 };
        var time = new ManualTime();
        var store = new PumpedStore(gate.Registry, time);
        var shut = Gate.Node(1);
        var stub = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Ref(shut))).WithName("stub");
        var plate = Box("plate");
        var round = N("op.fillet", ("edges", new Selector(Selects.Edges, new Input("shape"), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("shape", ValueKind.Any)], [round]);
        var (first, second) = (N("fn.ease", ("shape", Ref(stub))).WithName("flat"), N("fn.ease", ("shape", Ref(plate))).WithName("solid"));
        store.Dispatch(_ => Commands.Opened(Graph.Of(shut, stub, plate, first, second) with { Functions = [function] }, "ease.swarf") with { Editing = function.Id, PreviewWith = second.Id });
        store.Dispatch(s => Commands.SetArgument(s, shut.Id, "shut", new Literal(new NumberValue(0, Dimension.None))));

        await store.Until(() => time.Armed); // the shown graph has settled; the opened graph's evaluation waits on the gate
        Assert.Null(store.State.ResultOf(round.Id)); // held: the answer is on its way
        gate.Open.Set();
        await store.Settle();
        // Each call its own (C14): the second, looked at, is paid by the run that reached it; what it shows is said, not held
        // for ever.
        Assert.Contains(second.Id.Value, Sel.In(store.State.Graph.Functions[0].Body[0]).Cases.Ways);
        Assert.NotNull(store.State.ResultOf(round.Id));
        Assert.Contains(store.State.ResultOf(round.Id)!.Warnings, w => w.Code == BuiltIn.SelectionNotChecked);
        Assert.False(store.State.Evaluating);
    }

    // ----- What an edit leaves with nothing using it (D2, rule 4, for every edit)

    [Fact]
    public void A_step_that_works_on_an_earlier_solid_says_what_it_passed_over_and_a_new_solid_says_nothing()
    {
        var (plate, bore) = (Box("plate"), Bore("bore"));
        var s = AppState.Empty with { Graph = Graph.Of(plate) };
        // A new solid after the plate begins something else: nothing was taken from the plate, and nothing is said.
        s = Commands.Edit(s, s.Graph.Append(bore));
        Assert.Null(s.Told);
        s = Commands.AddNode(s with { Selected = bore.Id }, Registry, "op.cut");
        var cut = s.Graph.Nodes[2];
        Assert.Equal((Ref(bore), Ref(plate)), (cut.Arguments["tool"], cut.Arguments["target"]));

        // A fillet added after the cut rounds the cut. Set to round the plate instead, the cut is passed over: said,
        // by name, with the step that did it and what that step works on.
        s = Ruled(Commands.AddNode(s with { Selected = cut.Id }, Registry, "op.fillet"));
        var fillet = s.Graph.Nodes[3];
        Assert.Equal(Ref(cut), Sel.Of(fillet));
        s = Commands.SelectOf(s, Registry, fillet.Id, "edges", plate.Id);
        Assert.Equal([cut.Id], s.Told!.Unused);
        Assert.Equal($"Nothing uses {Telling.Name(s.Graph, cut.Id)} now: {Telling.Name(s.Graph, fillet.Id)} works on plate, the step before it.", Telling.Text(s.Graph, Registry, s.Told));

        // Put back onto the cut, nothing is unused, and nothing of the kind is said.
        s = Commands.SelectOf(s, Registry, fillet.Id, "edges", cut.Id);
        Assert.Null(Telling.Text(s.Graph, Registry, s.Told!));
    }

    [Fact]
    public void A_step_given_an_earlier_solid_as_its_base_says_what_it_passes_over_even_where_that_was_unused_already()
    {
        // The third review of F5: the cut is unused from the moment a new solid follows it, so whether it was in use
        // before the edit can't decide whether the edit passed it over. What the edit did decides: it made, or gave
        // another base to, a step that works on an earlier version of the cut's own shape.
        var (plate, bore, peg) = (Box("plate"), Bore("bore"), Box("peg"));
        var cut = N("op.cut", ("target", Ref(plate)), ("tool", Ref(bore))).WithName("drilled");
        var s = AppState.Empty with { Graph = Graph.Of(plate, bore, cut) };
        s = Commands.Edit(s, s.Graph.Append(peg));
        Assert.Null(s.Told); // a new solid begins something else

        // Made: a Join of the peg to the plate.
        var join = N("op.join", ("target", Ref(plate)), ("tool", Ref(peg))).WithName("joined");
        var joined = Commands.Edit(s, s.Graph.Append(join));
        Assert.Equal([cut.Id], joined.Told!.Unused);
        Assert.Equal("Nothing uses drilled now: joined works on plate, the step before it.", Telling.Text(joined.Graph, Registry, joined.Told));

        // Given another base: a fillet of the peg, set to round the plate. The peg lost what used it, said plainly.
        var fillet = Fillet(peg);
        s = Commands.Edit(s, s.Graph.Append(fillet));
        Assert.Null(s.Told);
        s = Commands.SelectOf(s, Registry, fillet.Id, "edges", plate.Id);
        Assert.Equal("Nothing uses drilled now: rounded works on plate, the step before it. Nothing uses peg.", Telling.Text(s.Graph, Registry, s.Told!));

        // A branch the edit didn't make stays unsaid: the fillet's radius changed, and another new solid.
        var before = s.Told;
        s = Commands.SetArgument(s, fillet.Id, "radius", Mm(2));
        Assert.Same(before, s.Told);
        s = Commands.Edit(s, s.Graph.Append(Box("spare")));
        Assert.Same(before, s.Told); // the fillet was last, and what follows it begins something else
    }

    // ----- New selectors, and the nearest shape a new one may select of

    [Fact]
    public void A_selector_of_the_inspectors_making_is_of_the_nearest_solid_for_the_four_and_of_a_sketch_only_where_one_will_do()
    {
        // A plate, then a sketch: "A selector" on a Fillet after the sketch must not select of the sketch (confirmed:
        // it did, and the fillet then failed, saying its edges were a sketch's).
        var plate = Box("plate");
        var sketch = Node.Create("sketch.drawn", 1).WithName("outline");
        sketch = Core.Sketching.SketchNodes.WithText(sketch, Core.Sketching.Drawing.Rectangle).Sketch!;
        foreach (var (operation, parameter) in new[] { ("op.fillet", "edges"), ("op.chamfer", "edges"), ("op.shell", "openings"), ("op.draft", "faces"), ("op.move-faces", "faces") })
        {
            var node = Node.Create(operation, 1);
            var s = AppState.Empty with { Graph = Graph.Of(plate, sketch, node) };
            var made = Selectors.New(s, Registry, node.Id, Registry.Find(operation)!.Parameter(parameter)!);
            Assert.Equal(Ref(plate), made!.Of);
            Assert.Null(made.Steps); // no rule chosen for the maker (D7): the editor offers some
            Assert.Null(made.Expect);
        }

        // An Extrude's profile may be faces of a sketch: the nearest shape, which is the sketch.
        var extrude = Node.Create("op.extrude", 1);
        var state = AppState.Empty with { Graph = Graph.Of(plate, sketch, extrude) };
        Assert.Equal(Ref(sketch), Selectors.New(state, Registry, extrude.Id, Registry.Find("op.extrude")!.Parameter("profile")!)!.Of);
        // With only a sketch above, a Fillet has no solid to select of: there is no selector to make.
        var alone = Node.Create("op.fillet", 1);
        Assert.Null(Selectors.New(AppState.Empty with { Graph = Graph.Of(sketch, alone) }, Registry, alone.Id, Registry.Find("op.fillet")!.Parameter("edges")!));
    }
}
