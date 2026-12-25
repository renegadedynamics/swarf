using System.Diagnostics;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Every pass and call remembers its own case, in the app (C14, the owner's decisions of 3 December 2026, and the second
/// review's findings): one structural pass in every edit keeps each selector's memory where it belongs, debts are paid from
/// the run that reaches them, copies inherit, a fresh call or pass is noted as not checked yet, and the problems list folds
/// a body's warnings by call. Each path ends with a save and a reopen.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(25, "Repeats of thousands of passes, timed: 25 s a case, 1 to 2 min in all on a loaded machine (25 December 2026).")]
public sealed class PerCaseStateTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    private static Node Box(string name, double l = 30, double w = 20, double h = 10) =>
        N("part.box", ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h))).WithName(name);

    private static Selector Uprights(Argument of) => new(Selects.Edges, of, SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null);

    private static Selector SelectorOf(Graph graph, string node, string path = "edges") =>
        SelectorPlace.In(graph.Named(node) ?? graph.EveryNode().First(n => n.Name == node)).First(f => f.Path == path).Selector;

    private static async Task<PumpedStore> Opened(Graph graph)
    {
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(graph, "cases.swarf"));
        await store.Settle();
        return store;
    }

    // Saved and opened again: the file holds what the state did, and Swarf reads it back without a word.
    private static Graph SavedAndReopened(AppState s)
    {
        var text = GraphFile.Write(s.Graph);
        var back = GraphFile.Read(text);
        Assert.Equal(text, GraphFile.Write(back));
        return back;
    }

    // A plate, and a Repeat of `count` holding a fillet of the plate's uprights, each pass its own.
    private static Graph Looped(double count, out Node loop, out Node fillet)
    {
        var plate = Box("plate");
        loop = N(Flow.Repeat, ("count", Plain(count))).WithName("again");
        fillet = N("op.fillet", ("edges", Uprights(Ref(plate))), ("radius", Mm(1))).WithName("rounded");
        loop = loop.WithBlocks(Block.Of("body", fillet));
        return Graph.Of(plate, loop);
    }

    // An edit's account is worked out before the structural pass moves what a selector remembers (here, a selector given
    // inside a loop's body with an expect, which the pass makes a case or drops): the account names the selector as the
    // graph now holds it, so it is true and putting it back applies. But only where the two differ in memory alone: an
    // account naming other steps than the graph holds stays as it was, untrue, never made true by the pass.
    [Fact]
    public async Task An_account_names_a_selector_as_the_pass_left_its_memory_and_never_another()
    {
        var store = await Opened(Looped(2, out _, out _));
        var s = store.State;
        var rounded = s.Graph.EveryNode().First(n => n.Name == "rounded");
        var was = rounded.Arguments["edges"];
        var remembered = SelectorOf(s.Graph, "rounded").Cases.Entries.First().Value.Expect;
        var plate = s.Graph.Named("plate")!;
        var given = Uprights(Ref(plate)).Paid(remembered);

        var edited = Commands.Edit(s, s.Graph.Replace(rounded.WithArgument("edges", given)), told: new Told { Changes = [new InputChange(rounded.Id, "edges", was, given)] });
        var held = edited.Graph.EveryNode().First(n => n.Name == "rounded").Arguments["edges"];
        Assert.NotEqual<Argument>(given, held); // the pass moved its memory
        Assert.Equal(held, Assert.Single(edited.Told!.Changes).Now);
        Assert.True(Commands.Applies(edited.Graph, edited.Told.Changes[0]));

        var other = new Selector(Selects.Edges, Ref(plate), SelectorSteps.Parse(".ParallelTo(Axis.X)"), null).Paid(remembered);
        var untrue = Commands.Edit(s, s.Graph.Replace(rounded.WithArgument("edges", given)), told: new Told { Changes = [new InputChange(rounded.Id, "edges", was, other)] });
        Assert.Equal(other, Assert.Single(untrue.Told!.Changes).Now);
        Assert.False(Commands.Applies(untrue.Graph, untrue.Told.Changes[0]));
    }

    // ----- MUST 2: debts paid from the run that reaches them

    [Fact]
    public async Task A_Repeats_count_raised_pays_the_new_passes_from_the_run_and_notes_them()
    {
        var store = await Opened(Looped(2, out var loop, out _));
        Assert.Equal(2, SelectorOf(store.State.Graph, "rounded").Cases.Count);
        store.Dispatch(s => Commands.SetArgument(s, loop.Id, "count", Plain(5)));
        await store.Settle();
        var cases = SelectorOf(store.State.Graph, "rounded").Cases;
        Assert.Equal(5, cases.Count);
        Assert.Single(store.State.History.Undo); // the edit, no more: the fill is none
        // Every pass the store filled says, folded on the loop, that it isn't checked yet; remembered there, it is.
        Assert.Contains(store.State.ResultOf(loop.Id)!.Warnings, w => w.Note && w.Code == BuiltIn.SelectionNotChecked);
        store.Dispatch(s => Commands.RememberUnder(s, loop.Id).State);
        await store.Settle();
        Assert.All(SelectorOf(store.State.Graph, "rounded").Cases.Entries, e => Assert.False(e.Value.AsMade));
        Assert.DoesNotContain(store.State.Results.Values.SelectMany(v => v.Warnings), w => w.Note);
        Assert.Equal(5, SelectorOf(SavedAndReopened(store.State), "rounded").Cases.Count);
    }

    [Fact]
    public async Task A_While_whose_upstream_edit_adds_passes_and_a_count_from_an_expression_are_paid_never_left_unremembered()
    {
        // A While running while its pass is below a Number; and a Repeat whose count is that Number doubled.
        var plate = Box("plate");
        var limit = N("value.number", ("value", Plain(2)), ("kind", new Literal(new ChoiceValue("number")))).WithName("limit");
        var whileLoop = N(Flow.While, ("limit", Plain(100))).WithName("whilst");
        var condition = N("value.boolean", ("value", new Call("math.less", 1, Node.Args(("a", new LoopVariable(whileLoop.Id)), ("b", Ref(limit)))))).WithName("going");
        var inWhile = N("op.fillet", ("edges", Uprights(Ref(plate))), ("radius", Mm(1))).WithName("w");
        whileLoop = whileLoop.WithBlocks(Block.Of("condition", condition), Block.Of("body", inWhile));
        var repeat = N(Flow.Repeat, ("count", new Call("math.multiply", 1, Node.Args(("a", Ref(limit)), ("b", Plain(2)))))).WithName("doubled");
        var inRepeat = N("op.fillet", ("edges", Uprights(Ref(plate))), ("radius", Mm(1))).WithName("r");
        repeat = repeat.WithBlocks(Block.Of("body", inRepeat));
        var store = await Opened(Graph.Of(plate, limit, whileLoop, repeat));
        Assert.True(store.State.ResultOf(whileLoop.Id) is PartValue, $"{store.State.ResultOf(whileLoop.Id)} {store.State.ResultOf(condition.Id)}");
        Assert.Equal(2, SelectorOf(store.State.Graph, "w").Cases.Count);
        Assert.Equal(4, SelectorOf(store.State.Graph, "r").Cases.Count);

        store.Dispatch(s => Commands.SetArgument(s, limit.Id, "value", Plain(4)));
        await store.Settle();
        Assert.Equal(4, SelectorOf(store.State.Graph, "w").Cases.Count);
        Assert.Equal(8, SelectorOf(store.State.Graph, "r").Cases.Count);
        Assert.DoesNotContain(store.State.Results.Values.SelectMany(v => v.Warnings), w => w.Code == BuiltIn.NotRemembered);
        var back = SavedAndReopened(store.State);
        Assert.Equal(8, SelectorOf(back, "r").Cases.Count);
    }

    // ----- MUST 1: one structural pass, every edit

    // Round(shape) rounds its input's uprights; a box and a Repeat of two, and a call of Round on the box.
    private static Graph Rounding(out Node call, out Node loop, out Node other, out Function function)
    {
        var body = N("op.fillet", ("edges", Uprights(new Input("shape"))), ("radius", Mm(1))).WithName("round");
        function = new Function("fn.r0und", "Round", [new FunctionInput("shape", ValueKind.Part)], [body]);
        var plate = Box("plate");
        call = N("fn.r0und", ("shape", Ref(plate))).WithName("called");
        loop = N(Flow.Repeat, ("count", Plain(2))).WithName("again");
        other = N(Flow.Repeat, ("count", Plain(3))).WithName("other");
        return Graph.Of(plate, call, loop, other) with { Functions = [function] };
    }

    [Fact]
    public async Task A_call_dragged_into_a_Repeat_from_one_loop_to_another_and_out_keeps_its_case_at_each_save()
    {
        var store = await Opened(Rounding(out var call, out var loop, out var other, out _));
        string[] Ways(AppState s) => [.. SelectorOf(s.Graph, "round").Cases.Ways];
        Assert.Equal([call.Id.Value], Ways(store.State));
        var remembered = SelectorOf(store.State.Graph, "round").Cases[call.Id.Value]!.Expect;

        // Into the Repeat: the instance it was is that loop's first pass; the second is owed and paid by the run.
        store.Dispatch(s => Commands.Edit(s, s.Graph.Remove(call.Id).Replace(s.Graph.Named("again")!.WithBlock("body", [s.Graph.Named("called")!]))));
        await store.Settle();
        Assert.Equal([$"{loop.Id.Value}#0/{call.Id.Value}", $"{loop.Id.Value}#1/{call.Id.Value}"], Ways(store.State));
        Assert.Equal(remembered, SelectorOf(store.State.Graph, "round").Cases[$"{loop.Id.Value}#0/{call.Id.Value}"]!.Expect);
        Assert.Equal(Ways(store.State), SelectorOf(SavedAndReopened(store.State), "round").Cases.Ways.ToArray());

        // From that loop to the other: each instance moved to the other's first pass (the shown, the last, is kept).
        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(s.Graph.Named("again")!.WithBlock("body", [])).Replace(s.Graph.Named("other")!.WithBlock("body", [s.Graph.Named("called")!]))));
        await store.Settle();
        Assert.All(Ways(store.State), w => Assert.StartsWith($"{other.Id.Value}#", w, StringComparison.Ordinal));
        Assert.Equal(3, Ways(store.State).Length);
        SavedAndReopened(store.State);

        // Out of every loop: the shown pass's case is the call's.
        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(s.Graph.Named("other")!.WithBlock("body", [])).InsertAfter(s.Graph.Named("plate")!.Id, s.Graph.Named("called")!)));
        await store.Settle();
        Assert.Equal([call.Id.Value], Ways(store.State));
        SavedAndReopened(store.State);

        // Undo brings each back as it was.
        store.Dispatch(Commands.Undo);
        Assert.All(Ways(store.State), w => Assert.StartsWith($"{other.Id.Value}#", w, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_step_with_expect_moved_into_a_loop_remembers_it_for_the_first_pass_and_back_out_for_expect()
    {
        var plate = Box("plate");
        var fillet = N("op.fillet", ("edges", Uprights(Ref(plate))), ("radius", Mm(1))).WithName("rounded");
        var loop = N(Flow.Repeat, ("count", Plain(2))).WithName("again");
        var store = await Opened(Graph.Of(plate, fillet, loop));
        var expect = SelectorOf(store.State.Graph, "rounded").Expect!;
        store.Dispatch(s => Commands.Edit(s, s.Graph.Remove(fillet.Id).Replace(s.Graph.Named("again")!.WithBlock("body", [s.Graph.Named("rounded")!]))));
        await store.Settle();
        var inside = SelectorOf(store.State.Graph, "rounded");
        Assert.Null(inside.Expect);
        Assert.Equal(expect, inside.Cases[$"{loop.Id.Value}#0"]!.Expect);
        Assert.Equal(2, inside.Cases.Count);
        SavedAndReopened(store.State);

        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(s.Graph.Named("again")!.WithBlock("body", [])).InsertAfter(plate.Id, s.Graph.Named("rounded")!)));
        await store.Settle();
        Assert.NotNull(SelectorOf(store.State.Graph, "rounded").Expect);
        Assert.True(SelectorOf(store.State.Graph, "rounded").Cases.IsEmpty);
        SavedAndReopened(store.State);
    }

    [Fact]
    public async Task A_function_deleted_while_its_calls_remain_and_a_call_deleted_take_their_cases_with_them_in_that_edit()
    {
        var store = await Opened(Rounding(out var call, out _, out _, out var function));
        var second = N(function.Id, ("shape", Ref(store.State.Graph.Named("plate")!))).WithName("second");
        store.Dispatch(s => Commands.Edit(s, s.Graph.InsertAfter(call.Id, second)));
        await store.Settle();
        Assert.Equal(2, SelectorOf(store.State.Graph, "round").Cases.Count);

        store.Dispatch(s => Commands.Edit(s, s.Graph.Remove(second.Id)));
        await store.Settle();
        Assert.Equal([call.Id.Value], SelectorOf(store.State.Graph, "round").Cases.Ways);
        SavedAndReopened(store.State);
        store.Dispatch(Commands.Undo);
        Assert.Equal(2, SelectorOf(store.State.Graph, "round").Cases.Count); // undone, with what it was for

        // Swarf has no command that deletes a function while calls of it remain, and a file holding such calls is refused
        // (an unknown operation, loudly). What the structural pass does there is still right: no way through a call of
        // a function that is gone, nor one rooted at that function's defaults, is kept.
        var gone = Cases.Kept(store.State.Graph with { Functions = [function with { Id = "fn.other" }] });
        Assert.True(SelectorOf(gone, "round").Cases.IsEmpty);
    }

    [Fact]
    public void A_functions_id_is_never_made_from_its_name_so_a_deleted_one_recreated_is_another()
    {
        var s = Commands.Opened(Graph.Empty, "f.swarf");
        var a = Commands.NewFunction(s, "Round");
        var id = a.Graph.Functions[0].Id;
        Assert.NotEqual("fn.round", id);
        var deleted = Commands.Edit(a, a.Graph with { Functions = [] });
        Assert.NotEqual(id, Commands.NewFunction(deleted, "Round").Graph.Functions[0].Id);
    }

    // ----- R2: copies inherit; fresh calls are noted

    [Fact]
    public async Task Duplicate_copies_each_case_to_the_copy_and_a_fresh_call_is_noted()
    {
        var store = await Opened(Rounding(out var call, out _, out _, out var function));
        store.Dispatch(s => Commands.RememberUnder(s, call.Id).State);
        await store.Settle();
        Assert.False(SelectorOf(store.State.Graph, "round").Cases[call.Id.Value]!.AsMade);

        store.Dispatch(s => Commands.Duplicate(s, Registry.Default, call.Id));
        await store.Settle();
        var cases = SelectorOf(store.State.Graph, "round").Cases;
        Assert.Equal(2, cases.Count);
        Assert.All(cases.Entries, e => Assert.False(e.Value.AsMade)); // a copy doesn't nag
        Assert.Equal(cases.Entries.First().Value, cases.Entries.Last().Value);

        // A fresh call (added, not copied): filled from the run, and noted.
        var fresh = N(function.Id, ("shape", Ref(store.State.Graph.Named("plate")!))).WithName("fresh");
        store.Dispatch(s => Commands.Edit(s, s.Graph.InsertAfter(call.Id, fresh)));
        await store.Settle();
        Assert.True(SelectorOf(store.State.Graph, "round").Cases[fresh.Id.Value]!.AsMade);
        var note = Assert.Single(store.State.ResultOf(fresh.Id)!.Warnings, w => w.Note);
        Assert.Equal(BuiltIn.SelectionNotChecked, note.Code);
        Assert.Equal(1, Problems.Of(store.State).Notes);
        Assert.Equal(0, Problems.Of(store.State).Warnings);
        SavedAndReopened(store.State);
    }

    // What Swarf and the exported program say of the selections, each instance's warning as "code: words" (the program's
    // words name the instance first, as Swarf names it), sorted: the C# export checks each call and pass (C9, C14).
    private static async Task<(List<string> Swarf, List<string> Code)> SaidBoth(Graph graph)
    {
        string[] codes = [BuiltIn.SelectionChanged, BuiltIn.NotRemembered, BuiltIn.CasesFull];
        var told = new System.Collections.Concurrent.ConcurrentBag<Core.Evaluation.SelectorResult>();
        var results = await new Core.Evaluation.Evaluator().Evaluate(graph, TestContext.Current.CancellationToken, onSelection: told.Add);
        var swarf = told.SelectMany(r => r.Value.Warnings.Where(w => codes.Contains(w.Code)).Select(w => $"{w.Code}: " +
            (r.Place.Way is null || w.Code == BuiltIn.CasesFull ? w.Message : $"{char.ToUpperInvariant(Ways.Named(graph, r.Place.Way)[0])}{Ways.Named(graph, r.Place.Way)[1..]}: {w.Message}")))
            .Order(StringComparer.Ordinal).ToList();
        var words = new List<IReadOnlyList<string>>();
        var built = Core.Tests.ExportSweep.Build([Core.Export.CSharpExport.Export(graph, results: results)], new List<IReadOnlyList<string>>(), words: words);
        Assert.False(built[0] is Exception, built[0]?.ToString());
        return (swarf, [.. words[0].Where(w => codes.Any(c => w.StartsWith(c + ": ", StringComparison.Ordinal))).Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public async Task A_duplicated_call_and_loop_are_each_checked_against_their_own_cases_in_the_exported_code()
    {
        var plate = Box("plate");
        var block = Box("block", 40, 30, 20);
        var body = N("op.fillet", ("edges", Uprights(new Input("shape"))), ("radius", Mm(1))).WithName("round");
        var function = new Function("fn.r0und", "Round", [new FunctionInput("shape", ValueKind.Part)], [body]);
        var call = N("fn.r0und", ("shape", Ref(plate))).WithName("called");
        var loop = N(Flow.Repeat, ("count", Plain(2)), ("from", Ref(block))).WithName("again");
        var eased = N("op.chamfer", ("edges", new Selector(Selects.Edges, Ref(loop), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null)), ("length", Mm(0.5))).WithName("eased");
        loop = loop.WithBlocks(Block.Of("body", eased));
        var store = await Opened(Graph.Of(plate, call, block, loop) with { Functions = [function] });
        store.Dispatch(s => Commands.Duplicate(s, Registry.Default, call.Id));
        await store.Settle();
        store.Dispatch(s => Commands.Duplicate(s, Registry.Default, loop.Id));
        await store.Settle();
        var graph = store.State.Graph;
        var copy = graph.Nodes.Single(n => n.Operation == call.Operation && n.Id != call.Id);
        var loopCopy = graph.Nodes.Single(n => n.Operation == Flow.Repeat && n.Id != loop.Id);
        Assert.Equal(2, SelectorOf(graph, "round").Cases.Count);
        var both = await SaidBoth(graph);
        Assert.Equal(both.Swarf, both.Code);
        Assert.Empty(both.Code);

        // The copies' cases made unlike what they select: Swarf warns of the copies alone, and so does the code, by their ids.
        Kerf.Modeling.Part cube = new Kerf.Modeling.Box(10, 10, 10);
        var other = new CaseEntry(Expectation.Of(cube.Edges(), cube));
        var bodyNode = graph.Find(body.Id)!.Node;
        graph = graph.Replace(SelectorPlace.With(bodyNode, "edges", s => s.WithCases(s.Cases.With(copy.Id.Value, other))));
        var easedCopy = loopCopy.Block("body")!.Nodes.Single();
        graph = graph.Replace(SelectorPlace.With(graph.Find(easedCopy.Id)!.Node, "edges", s => s.WithCases(s.Cases.With($"{loopCopy.Id.Value}#1", other))));
        var changed = await SaidBoth(graph);
        Assert.Equal(changed.Swarf, changed.Code);
        Assert.Equal(2, changed.Code.Count);
        Assert.All(changed.Code, c => Assert.StartsWith(BuiltIn.SelectionChanged, c, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cut_and_paste_in_the_same_document_moves_a_calls_case()
    {
        var store = await Opened(Rounding(out var call, out _, out _, out _));
        var remembered = SelectorOf(store.State.Graph, "round").Cases[call.Id.Value]!;
        var clip = Clip.Of(store.State.Graph, call.Id)! with { Cut = true };
        store.Dispatch(s => Commands.Edit(s, s.Graph.Remove(call.Id)));
        await store.Settle();
        Assert.True(SelectorOf(store.State.Graph, "round").Cases.IsEmpty);
        store.Dispatch(s => Commands.Paste(s, Registry.Default, clip).State);
        await store.Settle();
        var pasted = store.State.Graph.Nodes.Single(n => n.Operation == call.Operation);
        // Its original gone, only its part's being as it was vouches for it, as it does here: nothing is said.
        var moved = SelectorOf(store.State.Graph, "round").Cases[pasted.Id.Value]!;
        Assert.Equal(remembered, moved with { Expect = moved.Expect with { Doubt = null } });
        Assert.DoesNotContain(store.State.ResultOf(pasted.Id)!.Warnings, w => w.Code == BuiltIn.SelectionChanged);
        SavedAndReopened(store.State);
    }

    [Fact]
    public void Only_the_listed_codes_may_be_notes()
    {
        // The second (C28, 4 December 2026): flat triangles merged into faces within 0.001 mm of their planes, said quietly
        // with the figures in its detail, as the owner ruled; past 0.001 mm the same code is a warning.
        // Beside them, from Kerf 0.12.0, every info of Kerf's (its decision 3371, the owner's request of 15 December 2026),
        // whatever its code: Notice.From makes it a note.
        // The third and fourth (C28, 22 December 2026): a BREP's millimetres and the size read, said each time as the format
        // names no unit, and a glTF's looks left out, which loses nothing of the shape.
        // Two of a bill of materials (C33, 23 December 2026): kinds that look alike and are counted apart, and parts left out as
        // suppressed, neither of which makes the count wrong.
        // The last two (22 December 2026): a taper's Corners or Holes that changed nothing, as the profile has none to change.
        Assert.Equal([Bills.Alike, Bills.LeftOut, Core.Imports.BrepImport.UnitAssumed, Core.Imports.GltfReader.LooksLeftOut, "swarf.mesh-faces-merged", BuiltIn.SelectionNotChecked,
            BuiltIn.TaperNoHoles, BuiltIn.TaperRoundsNothing], Notice.Notes.Order(StringComparer.Ordinal));
    }

    // ----- The problems list folds a body's warnings by call

    [Fact]
    public async Task A_bodys_change_in_twenty_five_calls_is_one_line_saying_in_how_many()
    {
        var body = N("op.fillet", ("edges", Uprights(new Input("shape"))), ("radius", Mm(1))).WithName("round");
        var function = new Function("fn.r0und", "Round", [new FunctionInput("shape", ValueKind.Part)], [body]);
        var plate = Box("plate");
        var calls = Enumerable.Range(0, 25).Select(i => N("fn.r0und", ("shape", Ref(plate))).WithName($"c{i}")).ToList();
        var store = await Opened(Graph.Of([plate, .. calls]) with { Functions = [function] });
        store.Dispatch(s => Commands.RememberUnder(s, calls[0].Id).State);
        foreach (var c in calls)
        {
            store.Dispatch(s => Commands.RememberUnder(s, c.Id).State);
        }

        await store.Settle();
        // The plate given a hole: every call's uprights grow by the hole's, each its own change.
        var hole = N("part.cylinder", ("diameter", Mm(4)), ("height", Mm(30))).WithName("bore");
        store.Dispatch(s => Commands.Edit(s, s.Graph.InsertAfter(plate.Id, hole)));
        await store.Settle();
        var cut = N("op.cut", ("target", Ref(plate)), ("tool", Ref(hole))).WithName("drilled");
        store.Dispatch(s =>
        {
            var g = s.Graph.InsertAfter(hole.Id, cut);
            foreach (var c in calls)
            {
                g = g.Replace(g.Named(c.Name!)!.WithArgument("shape", Ref(cut)));
            }

            return Commands.Edit(s, g);
        });
        await store.Settle();
        var lines = Problems.Of(store.State).Items.Where(p => p.Kind == ProblemKind.Warning && (p.OwnCode ?? p.Code) == BuiltIn.SelectionChanged).ToList();
        var line = Assert.Single(lines);
        Assert.Equal(25, line.Instances.Count == 0 ? 1 : line.Instances.Count);
        Assert.Contains("(in 25 calls)", line.Message, StringComparison.Ordinal);
    }

    // ----- MUST 1 of the code review: every instance reached in the app

    [Fact]
    public async Task A_five_pass_Repeat_picked_noted_remembered_and_a_changed_pass_accepted_from_the_problems_list()
    {
        // A plate, and a Repeat of five holding a fillet with no rule yet.
        var plate = Box("plate");
        var loop = N(Flow.Repeat, ("count", Plain(5))).WithName("again");
        var fillet = N("op.fillet", ("edges", new Selector(Selects.Edges, Ref(plate), null, null)), ("radius", Mm(1))).WithName("rounded");
        loop = loop.WithBlocks(Block.Of("body", fillet));
        var store = await Opened(Graph.Of(plate, loop));
        Assert.Equal(5, store.State.Passes[loop.Id]);

        // Pass 3 chosen and shown, then picked on: the pick is that pass's, looked at; the other four are paid as made.
        store.Dispatch(s => Commands.Select(Commands.Show(s, Ways.Pass(null, loop.Id, 2)), fillet.Id));
        await store.Settle();
        Assert.Equal(2, Commands.ShownPass(store.State, loop.Id));
        store.Dispatch(s => Choose.Start(s, Registry.Default, fillet.Id));
        var shown = ((PartValue)store.State.ResultOf(plate.Id)!).Part;
        foreach (var edge in SelectorSearch.Selected(shown, Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z)")))
        {
            store.Dispatch(s => Choose.Click(s, new ElementRef(plate.Id.Value, ElementKind.Edge, edge)));
        }

        // Remembered for the pass picked on, never the first by default, though the results were a click behind.
        Assert.True(SelectorOf(store.State.Graph, "rounded").Cases.Has(Ways.Pass(null, loop.Id, 2)));
        store.Dispatch(Choose.Finish);
        await store.Settle();
        var cases = SelectorOf(store.State.Graph, "rounded").Cases;
        Assert.Equal(5, cases.Count);
        Assert.False(cases[Ways.Pass(null, loop.Id, 2)]!.AsMade); // picked on, looked at
        Assert.Equal(4, cases.Entries.Count(e => e.Value.AsMade));

        // The note, on the loop, names what exists: the inspector's Show pass and Remember every pass.
        var note = Assert.Single(store.State.ResultOf(loop.Id)!.Warnings, w => w.Note);
        Assert.Contains("Show pass", note.Message, StringComparison.Ordinal);
        Assert.Contains("Remember every pass", note.Message, StringComparison.Ordinal);
        Assert.Equal(4, note.Instances.Count);
        var line = Assert.Single(Problems.Of(store.State).Items, p => p.Kind == ProblemKind.Note);
        Assert.Equal(4, line.Instances.Count);

        // Remembered every pass: nothing changed, so done at once, and the note goes.
        Assert.Empty(Commands.RememberingUnder(store.State, loop.Id).Changed);
        store.Dispatch(s => Commands.RememberUnder(s, loop.Id).State);
        await store.Settle();
        Assert.All(SelectorOf(store.State.Graph, "rounded").Cases.Entries, e => Assert.False(e.Value.AsMade));
        Assert.Equal(0, Problems.Of(store.State).Notes);

        // Pass 2 remembered otherwise (as a file holds it), so it changed there and only there: one line, opening pass 2.
        var left = Sel.Remembered(30, 20, 10, ".ParallelTo(Axis.Z).GroupBy(Axis.X).First()");
        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(SelectorPlace.With(s.Graph[fillet.Id], "edges", x => x.WithCases(x.Cases.With(Ways.Pass(null, loop.Id, 1), new CaseEntry(left)))))));
        await store.Settle();
        var changed = Assert.Single(Problems.Of(store.State).Items, p => (p.OwnCode ?? p.Code) == BuiltIn.SelectionChanged);
        Assert.Equal(Ways.Pass(null, loop.Id, 1), changed.Way);
        store.Dispatch(s => Views.ProblemsPanel.Open(s, changed));
        await store.Settle();
        Assert.Equal(1, Commands.ShownPass(store.State, loop.Id));
        Assert.Contains(store.State.ResultOf(fillet.Id)!.Warnings, w => w.Code == BuiltIn.SelectionChanged); // the pass shown says it

        // Remember every pass now says what changed first; accepted from the line, the warning goes.
        Assert.Single(Commands.RememberingUnder(store.State, loop.Id).Changed);
        store.Dispatch(s => Commands.Remember(s, [new SelectorPlace(fillet.Id, "edges", changed.Way)]).State);
        await store.Settle();
        Assert.DoesNotContain(Problems.Of(store.State).Items, p => (p.OwnCode ?? p.Code) == BuiltIn.SelectionChanged);
        SavedAndReopened(store.State);
    }

    [Fact]
    public async Task A_call_in_a_pass_is_shown_by_its_way_and_its_change_accepted_from_the_problems_list()
    {
        var body = N("op.fillet", ("edges", Uprights(new Input("shape"))), ("radius", Mm(1))).WithName("round");
        var function = new Function("fn.r0und", "Round", [new FunctionInput("shape", ValueKind.Part)], [body]);
        var plate = Box("plate");
        var call = N("fn.r0und", ("shape", Ref(plate))).WithName("c");
        var loop = N(Flow.Repeat, ("count", Plain(3))).WithName("again").WithBlocks(Block.Of("body", call));
        var store = await Opened(Graph.Of(plate, loop) with { Functions = [function] });
        var second = $"{Ways.Pass(null, loop.Id, 1)}/{call.Id.Value}";
        Assert.True(SelectorOf(store.State.Graph, "round").Cases.Has(second));

        var left = Sel.Remembered(30, 20, 10, ".ParallelTo(Axis.Z).GroupBy(Axis.X).First()");
        store.Dispatch(s => Commands.Edit(s, s.Graph.ReplaceAll([SelectorPlace.With(s.Graph[body.Id], "edges", x => x.WithCases(x.Cases.With(second, new CaseEntry(left))))])));
        await store.Settle();
        var changed = Assert.Single(Problems.Of(store.State).Items, p => (p.OwnCode ?? p.Code) == BuiltIn.SelectionChanged);
        Assert.Equal(second, changed.Way);

        // Opened: the function previewed with that call in that pass, its fillet saying it.
        store.Dispatch(s => Views.ProblemsPanel.Open(s, changed));
        await store.Settle();
        Assert.Equal(second, store.State.ShownInstances[function.Id]);
        Assert.Contains(store.State.ResultOf(body.Id)!.Warnings, w => w.Code == BuiltIn.SelectionChanged);
        store.Dispatch(s => Commands.Remember(s, [new SelectorPlace(body.Id, "edges", second)]).State);
        await store.Settle();
        Assert.DoesNotContain(Problems.Of(store.State).Items, p => (p.OwnCode ?? p.Code) == BuiltIn.SelectionChanged);
    }

    // ----- The re-review's MUST: nothing unreached is let go but passes beyond a loop that ran to its end

    // A plate, and a Repeat of five rounding the plate's longest edges, the radius 1 + r × the pass; and `upto`, below which
    // a pass is inside an If that rounds, else not. Widening the plate past its length makes its longest edges another set.
    private static (Graph Graph, Node Plate, Node R, Node Upto, Node Loop) Widening(bool withIf)
    {
        var plate = Box("plate");
        var r = N("value.number", ("value", Mm(0))).WithName("r");
        var upto = N("value.number", ("value", Plain(5)), ("kind", new Literal(new ChoiceValue("number")))).WithName("upto");
        var loop = N(Flow.Repeat, ("count", Plain(5))).WithName("again");
        var radius = new Call("math.add", 1, Node.Args(("a", Mm(1)), ("b", new Call("math.multiply", 1, Node.Args(("a", Ref(r)), ("b", new LoopVariable(loop.Id)))))));
        var fillet = N("op.fillet", ("edges", new Selector(Selects.Edges, Ref(plate), SelectorSteps.Parse(".GroupBy(ShapeKey.Length).Last()"), null)), ("radius", radius)).WithName("rounded");
        if (withIf)
        {
            var taken = N("value.boolean", ("value", new Call("math.less", 1, Node.Args(("a", new LoopVariable(loop.Id)), ("b", Ref(upto)))))).WithName("taken");
            var branch = N(Flow.If, ("condition", Ref(taken)), ("from", Ref(plate))).WithName("maybe").WithBlocks(Block.Of("then", fillet), Block.Of("else"));
            loop = loop.WithBlocks(Block.Of("body", taken, branch));
        }
        else
        {
            loop = loop.WithBlocks(Block.Of("body", fillet));
        }

        return (Graph.Of(plate, r, upto, loop), plate, r, upto, loop);
    }

    private static IReadOnlyList<int> ChangedPasses(AppState s, NodeId loop) =>
        [.. s.Selections.Where(k => k.Key.Way is { } w && Ways.AsPass(Ways.Segments(w)[0]) is { } p && p.Loop == loop &&
                                    k.Value.Warnings.Any(w => w.Code == BuiltIn.SelectionChanged))
            .Select(k => Ways.AsPass(k.Key.Way!)!.Value.Pass).Distinct().Order()];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Passes_a_failure_or_a_branch_left_unreached_keep_what_they_remember_and_warn_when_reached_again(bool withIf)
    {
        var (graph, plate, r, upto, loop) = Widening(withIf);
        var store = await Opened(graph);
        store.Dispatch(s => Commands.RememberUnder(s, loop.Id).State);
        await store.Settle();
        Assert.Equal(5, SelectorOf(store.State.Graph, "rounded").Cases.Count);

        // Passes 1 to 4 left unreached: by a fillet too large from pass 1 (the loop fails there), or by the If not taken.
        store.Dispatch(s => withIf ? Commands.SetArgument(s, upto.Id, "value", Plain(1)) : Commands.SetArgument(s, r.Id, "value", Mm(20)));
        await store.Settle();
        Assert.Equal(5, SelectorOf(store.State.Graph, "rounded").Cases.Count); // nothing let go

        // The plate widened past its length: its longest edges another set, for every pass.
        store.Dispatch(s => Commands.SetArgument(s, plate.Id, "width", Mm(40)));
        await store.Settle();

        // Mended by an edit of its own, not undo: passes 1 to 4 reached again, and each says its selection changed.
        store.Dispatch(s => withIf ? Commands.SetArgument(s, upto.Id, "value", Plain(5)) : Commands.SetArgument(s, r.Id, "value", Mm(0)));
        await store.Settle();
        Assert.Equal([0, 1, 2, 3, 4], ChangedPasses(store.State, loop.Id));
        Assert.DoesNotContain(SelectorOf(store.State.Graph, "rounded").Cases.Entries, e => e.Value.AsMade);
    }

    [Fact]
    public async Task A_loop_given_fewer_passes_that_ran_to_its_end_lets_the_rest_go()
    {
        var (graph, _, _, _, loop) = Widening(false);
        var store = await Opened(graph);
        store.Dispatch(s => Commands.SetArgument(s, loop.Id, "count", Plain(2)));
        await store.Settle();
        Assert.Equal(2, SelectorOf(store.State.Graph, "rounded").Cases.Count);
    }

    [Fact]
    public async Task A_call_whose_input_failed_keeps_its_case_and_warns_when_mended()
    {
        var body = N("op.fillet", ("edges", new Selector(Selects.Edges, new Input("shape"), SelectorSteps.Parse(".GroupBy(ShapeKey.Length).Last()"), null)), ("radius", Mm(1))).WithName("round");
        var function = new Function("fn.r0und", "Round", [new FunctionInput("shape", ValueKind.Part)], [body]);
        var plate = Box("plate");
        var call = N("fn.r0und", ("shape", Ref(plate))).WithName("c");
        var store = await Opened(Graph.Of(plate, call) with { Functions = [function] });
        store.Dispatch(s => Commands.RememberUnder(s, call.Id).State);
        await store.Settle();
        store.Dispatch(s => Commands.SetArgument(s, plate.Id, "length", Mm(0))); // the input fails: the call isn't run
        await store.Settle();
        Assert.True(SelectorOf(store.State.Graph, "round").Cases.Has(call.Id.Value));
        store.Dispatch(s => Commands.SetArgument(s, plate.Id, "width", Mm(40)));
        await store.Settle();
        store.Dispatch(s => Commands.SetArgument(s, plate.Id, "length", Mm(30))); // mended: the call's longest edges are another set
        await store.Settle();
        Assert.Contains(store.State.Selections, k => k.Key.Way == call.Id.Value && k.Value.Warnings.Any(w => w.Code == BuiltIn.SelectionChanged));
    }

    [Fact]
    public async Task A_check_says_the_unchecked_selections_its_parts_are_made_from_and_that_results_are_coming_while_they_are()
    {
        // The re-review's SHOULD 2: only what the part checked is made from; and while results are worked out, said so.
        var other = Box("other", 10, 10, 10);
        var store = await Opened(Looped(3, out var loop, out _) is var g ? g with { Nodes = g.Nodes.Push(other) } : null!);
        store.Dispatch(s => Commands.SetArgument(s, loop.Id, "count", Plain(4))); // a pass gained: not checked yet
        await store.Settle();
        Assert.Contains("again", Selectors.Unchecked(store.State, loop.Id) ?? "", StringComparison.Ordinal);
        Assert.Null(Selectors.Unchecked(store.State, other.Id));
        var stale = store.State with { Graph = store.State.Graph.Replace(other.WithName("moved")) };
        Assert.StartsWith("Results are being worked out", Selectors.Unchecked(stale, other.Id), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_step_with_cases_moved_loop_to_loop_into_a_body_body_to_body_and_back_keeps_a_graph_that_saves()
    {
        // The re-check's MUST: what the structural pass found of a map is kept by the block it was found in too; a step that
        // moves keeps its node and the skeleton, and its old ways must be moved, never left.
        var plate = Box("plate");
        var l1 = N(Flow.Repeat, ("count", Plain(2))).WithName("l1");
        var l2 = N(Flow.Repeat, ("count", Plain(3))).WithName("l2");
        var piece = Box("piece");
        var fillet = N("op.fillet", ("edges", Uprights(Ref(piece))), ("radius", Mm(1))).WithName("rounded");
        l1 = l1.WithBlocks(Block.Of("body", piece, fillet));
        var f = new Function("fn.f1", "F", [], [N("part.box", ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5))).WithName("fbox")]);
        var g = new Function("fn.g1", "G", [], [N("part.box", ("length", Mm(6)), ("width", Mm(6)), ("height", Mm(6))).WithName("gbox")]);
        var callF = N("fn.f1").WithName("cf");
        var callG = N("fn.g1").WithName("cg");
        var store = await Opened(Graph.Of(plate, l1, l2, callF, callG) with { Functions = [f, g] });
        Assert.Equal(2, SelectorOf(store.State.Graph, "rounded").Cases.Count);

        // The box and its rounding moved together, as a maker drags two steps.
        Graph Moved(Graph graph, Func<Graph, Node[], Graph> into)
        {
            var nodes = new[] { graph.EveryNode().Single(n => n.Name == "piece"), graph.EveryNode().Single(n => n.Name == "rounded") };
            return into(graph.RemoveAll([nodes[0].Id, nodes[1].Id]), nodes);
        }

        Graph IntoLoop(Graph graph, Node[] nodes, string loop) => graph.Replace(graph.Named(loop)!.WithBlock("body", [.. nodes]));
        Graph IntoFunction(Graph graph, Node[] nodes, string id) => graph.InsertIntoFunction(id, 0, nodes[1]).InsertIntoFunction(id, 0, nodes[0]);
        string[] Ways(AppState s) => [.. SelectorOf(s.Graph, "rounded").Cases.Ways];
        async Task Step(Func<Graph, Node[], Graph> into, string startsWith)
        {
            store.Dispatch(s => Commands.Edit(s, Moved(s.Graph, into)));
            await store.Settle();
            Assert.NotEmpty(Ways(store.State));
            Assert.All(Ways(store.State), w => Assert.StartsWith(startsWith, w, StringComparison.Ordinal));
            SavedAndReopened(store.State);
        }

        await Step((gr, n) => IntoLoop(gr, n, "l2"), l2.Id.Value);           // loop to loop
        await Step((gr, n) => IntoFunction(gr, n, "fn.f1"), callF.Id.Value);  // loop to a function's body
        await Step((gr, n) => IntoFunction(gr, n, "fn.g1"), callG.Id.Value);  // body to body
        await Step((gr, n) => IntoLoop(gr, n, "l1"), l1.Id.Value);           // and back to a loop
    }

    [Fact]
    public async Task An_inner_loop_ended_sooner_in_every_call_of_every_pass_lets_its_dead_passes_go_and_the_cap_stops_saying_full()
    {
        // The re-check's SHOULD: a Repeat of 100 inside a function, called in a Repeat of 100: 10,000 instances, beyond the
        // most kept. The inner count lowered to 10 leaves 1,000: what is dead in each instance goes, and nothing is full.
        var count = N("value.number", ("value", Plain(100)), ("kind", new Literal(new ChoiceValue("number")))).WithName("inner");
        var fillet = N("op.fillet", ("edges", Uprights(new Input("shape"))), ("radius", Mm(1))).WithName("rounded");
        var innerLoop = N(Flow.Repeat, ("count", new Input("n"))).WithName("deep").WithBlocks(Block.Of("body", fillet));
        var function = new Function("fn.inner", "Inner", [new FunctionInput("shape", ValueKind.Part), new FunctionInput("n", ValueKind.Number, Dimension.None)], [innerLoop]);
        var plate = Box("plate");
        var call = N("fn.inner", ("shape", Ref(plate)), ("n", Ref(count))).WithName("c");
        var outer = N(Flow.Repeat, ("count", Plain(100))).WithName("outer").WithBlocks(Block.Of("body", call));
        var store = await Opened(Graph.Of(plate, count, outer) with { Functions = [function] });
        Assert.Equal(CaseMap.Most, SelectorOf(store.State.Graph, "rounded").Cases.Count);
        Assert.Contains(store.State.Selections.Values.SelectMany(v => v.Warnings), w => w.Code == BuiltIn.CasesFull);

        store.Dispatch(s => Commands.SetArgument(s, count.Id, "value", Plain(10)));
        await store.Settle();
        Assert.Equal(1000, SelectorOf(store.State.Graph, "rounded").Cases.Count);
        Assert.DoesNotContain(store.State.Results.Values.SelectMany(v => v.Warnings), w => w.Code is BuiltIn.CasesFull or BuiltIn.MadeFromUncheckedSelection);
        Assert.DoesNotContain(store.State.Selections.Values.SelectMany(v => v.Warnings), w => w.Code == BuiltIn.CasesFull);
    }

    // ----- MUST 2 of the code review: a deterministic cap, and nothing over it silent

    // Round(shape) called by a call in a Repeat of `count` passes (the loop's id sorting first) and by cA after it (its id
    // sorting last), and a move made from cA.
    private static Graph Capped(int count, bool callFirst)
    {
        var body = N("op.fillet", ("edges", Uprights(new Input("shape"))), ("radius", Mm(1))).WithName("round");
        var function = new Function("fn.r0und", "Round", [new FunctionInput("shape", ValueKind.Part)], [body]);
        var plate = Box("plate");
        var inLoop = new Node(new NodeId("bbbbbbbbbb"), "c", "fn.r0und", 1, Node.Args(("shape", Ref(plate))));
        var loop = new Node(new NodeId("aaaaaaaaaa"), "again", Flow.Repeat, 1, Node.Args(("count", Plain(count)))).WithBlocks(Block.Of("body", inLoop));
        var cA = new Node(new NodeId("zzzzzzzzzz"), "cA", "fn.r0und", 1, Node.Args(("shape", Ref(plate))));
        var after = N("op.move", ("shape", Ref(cA)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 1))).WithName("after");
        return (callFirst ? Graph.Of(plate, cA, after, loop) : Graph.Of(plate, loop, cA, after)) with { Functions = [function] };
    }

    [Fact]
    public async Task The_cap_keeps_the_lowest_ways_whatever_the_history_and_what_goes_over_says_so_and_travels()
    {
        var most = CaseMap.Most;
        // One history: the loop of the most there are, then cA beyond it. cA can't be checked, and says so, and what is
        // made from it carries it.
        var store = await Opened(Capped(most, callFirst: false));
        var cases = SelectorOf(store.State.Graph, "round").Cases;
        Assert.Equal(most, cases.Count);
        Assert.False(cases.Has("zzzzzzzzzz"));
        Assert.Contains(store.State.ResultOf(store.State.Graph.Named("after")!.Id)!.Warnings, w => w.Code == BuiltIn.MadeFromUncheckedSelection);
        Assert.Equal(1, Problems.Of(store.State).Items.Count(p => (p.OwnCode ?? p.Code) == BuiltIn.CasesFull && p.Kind == ProblemKind.Warning));

        // The other: cA first, then the loop. The same cases at the end, the lowest ways.
        var other = await Opened(Capped(most, callFirst: true));
        Assert.Equal(cases.Ways, SelectorOf(other.State.Graph, "round").Cases.Ways);

        // The count lowered: the passes no longer reached are let go, so cA fits, and is paid (as made: a note, not silence).
        store.Dispatch(s => Commands.SetArgument(s, new NodeId("aaaaaaaaaa"), "count", Plain(most - 10)));
        await store.Settle();
        cases = SelectorOf(store.State.Graph, "round").Cases;
        Assert.Equal(most - 10 + 1, cases.Count);
        Assert.True(cases["zzzzzzzzzz"]!.AsMade);
        Assert.DoesNotContain(store.State.Results.Values.SelectMany(v => v.Warnings), w => w.Code is BuiltIn.CasesFull or BuiltIn.MadeFromUncheckedSelection or BuiltIn.NotRemembered);

        // c0 added, a call of its own: paid too, as there is room.
        var c0 = N("fn.r0und", ("shape", Ref(store.State.Graph.Named("plate")!))).WithName("c0");
        store.Dispatch(s => Commands.Edit(s, s.Graph.Append(c0)));
        await store.Settle();
        Assert.True(SelectorOf(store.State.Graph, "round").Cases.Has(c0.Id.Value));
        SavedAndReopened(store.State);
    }

    // ----- Budgets that catch a quadratic (measured; asserted only against each other on the same machine)

    // Room for one pause on a shared machine: GitHub's Linux measured 28 ms and then 288 ms (v0.12.0-rc.1), ten times rather than
    // four. A cost that went as the square would be sixteen times, 448 ms, and still fail.
    private static readonly TimeSpan Hiccup = TimeSpan.FromMilliseconds(150);

    // A Repeat of `count` passes, each its own box a hundredth of a millimetre longer than the pass before, its uprights
    // selected: every pass's selection its own (the code review: a budget of identical passes proves less).
    private static Graph Distinct(double count, out Node loop)
    {
        loop = N(Flow.Repeat, ("count", Plain(count))).WithName("again");
        var step = new Call("math.multiply", 1, Node.Args(("a", Mm(0.01)), ("b", new LoopVariable(loop.Id))));
        var length = new Call("math.add", 1, Node.Args(("a", Mm(30)), ("b", step)));
        var box = N("part.box", ("length", length), ("width", Mm(20)), ("height", Mm(10))).WithName("piece");
        var picked = N(BuiltIn.SelectEdges, ("select", Uprights(Ref(box)))).WithName("rounded");
        loop = loop.WithBlocks(Block.Of("body", box, picked));
        return Graph.Of(loop);
    }

    [Fact]
    public async Task A_Repeat_of_four_thousand_passes_costs_about_four_times_one_of_a_thousand()
    {
        async Task<(TimeSpan Fill, TimeSpan Remember, TimeSpan SaveOpen, int Bytes)> Measure(int count)
        {
            var clock = Stopwatch.StartNew();
            var store = await Opened(Distinct(count, out var loop));
            var fill = clock.Elapsed;
            var cases = SelectorOf(store.State.Graph, "rounded", "select").Cases;
            Assert.Equal(count, cases.Count); // paid in one batch, one map
            Assert.Equal(count, cases.Entries.Select(e => e.Value.Expect).Distinct().Count()); // each pass its own
            clock.Restart();
            store.Dispatch(s => Commands.RememberUnder(s, loop.Id).State);
            await store.Settle();
            var remember = clock.Elapsed;
            clock.Restart();
            var text = GraphFile.Write(store.State.Graph);
            GraphFile.Read(text);
            var saveOpen = clock.Elapsed;
            return (fill, remember, saveOpen, text.Length);
        }

        // The least of three of each, so a collection or a busy machine in one run isn't taken for the cost.
        async Task<(TimeSpan Fill, TimeSpan Remember, TimeSpan SaveOpen, int Bytes)> Least(int count)
        {
            var runs = new[] { await Measure(count), await Measure(count), await Measure(count) };
            return (runs.Min(r => r.Fill), runs.Min(r => r.Remember), runs.Min(r => r.SaveOpen), runs[0].Bytes);
        }

        await Measure(50); // warm
        var small = await Least(1000);
        var large = await Least(4000);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"1,000 passes: fill {small.Fill.TotalMilliseconds:F0} ms, remember all {small.Remember.TotalMilliseconds:F0} ms, save and open {small.SaveOpen.TotalMilliseconds:F0} ms, {small.Bytes:N0} bytes\n" +
            $"4,000 passes: fill {large.Fill.TotalMilliseconds:F0} ms, remember all {large.Remember.TotalMilliseconds:F0} ms, save and open {large.SaveOpen.TotalMilliseconds:F0} ms, {large.Bytes:N0} bytes");
        Assert.True(large.Fill < (small.Fill * 8) + Hiccup, $"fill: {large.Fill} for 4,000 against {small.Fill} for 1,000");
        Assert.True(large.Remember < (small.Remember * 8) + Hiccup, $"remember all: {large.Remember} against {small.Remember}");
        Assert.True(large.SaveOpen < (small.SaveOpen * 8) + Hiccup, $"save and open: {large.SaveOpen} against {small.SaveOpen}");
    }

    [Fact]
    public async Task A_count_raised_by_a_thousand_and_a_hundred_edits_cost_much_the_same_whatever_the_map_holds()
    {
        // The code review's budgets: a loop calling Round, just after its count is raised; and a large map edited a hundred
        // times. Each at a map of 1,000 and of 4,000, the larger no more than eight times the smaller.
        async Task<(TimeSpan Raise, TimeSpan Edits)> Measure(int count)
        {
            var body = N("op.fillet", ("edges", Uprights(new Input("shape"))), ("radius", Mm(1))).WithName("round");
            var function = new Function("fn.r0und", "Round", [new FunctionInput("shape", ValueKind.Part)], [body]);
            var plate = Box("plate");
            var loop = N(Flow.Repeat, ("count", Plain(count))).WithName("again").WithBlocks(Block.Of("body", N("fn.r0und", ("shape", Ref(plate))).WithName("c")));
            var store = await Opened(Graph.Of(plate, loop) with { Functions = [function] });
            var clock = Stopwatch.StartNew();
            store.Dispatch(s => Commands.SetArgument(s, loop.Id, "count", Plain(count + 1000)));
            await store.Settle();
            var raise = clock.Elapsed;
            Assert.Equal(count + 1000, SelectorOf(store.State.Graph, "round").Cases.Count);
            clock.Restart();
            for (var i = 0; i < 100; i++)
            {
                store.Dispatch(s => Commands.Rename(s, plate.Id, $"plate{i}"));
            }

            await store.Settle();
            return (raise, clock.Elapsed);
        }

        await Measure(100); // warm
        var small = await Measure(1000);
        var large = await Measure(4000);
        TestContext.Current.TestOutputHelper?.WriteLine($"raised by 1,000: {small.Raise.TotalMilliseconds:F0} ms at 1,000, {large.Raise.TotalMilliseconds:F0} ms at 4,000; " +
                                                        $"100 edits: {small.Edits.TotalMilliseconds:F0} ms at 2,000, {large.Edits.TotalMilliseconds:F0} ms at 5,000");
        Assert.True(large.Raise < (small.Raise * 8) + Hiccup, $"raise: {large.Raise} against {small.Raise}");
        Assert.True(large.Edits < (small.Edits * 8) + Hiccup, $"edits: {large.Edits} against {small.Edits}");
    }

    [Fact]
    public async Task A_hundred_edits_of_one_unrelated_number_cost_the_same_at_five_thousand_cases_as_at_two()
    {
        // The re-review's SHOULD 1: what an edit costs the store's own bookkeeping of cases is what it changed, never every
        // pass a selector remembers: the edit with its structural pass (Cases.Kept), the save's check (GraphCheck), and
        // what may be owed (Selectors.MayOwe). Working the model out again after it is the evaluator's, and runs every pass
        // whatever the edit, so it is left out here.
        // The first edit after the model settled is measured by itself: it brings what every pass remembers up to what it then gave (C14, 24
        // December 2026), once, so it costs in proportion to them (some 16 microseconds each), and the rest must not.
        async Task<(TimeSpan First, TimeSpan Later)> Edits(int count)
        {
            var spare = N("value.number", ("value", Mm(1))).WithName("spare");
            var store = await Opened(Looped(count, out _, out _) is var g ? g with { Nodes = g.Nodes.Push(spare) } : null!);
            Assert.Equal(count, SelectorOf(store.State.Graph, "rounded").Cases.Count);
            var s = store.State;
            var clock = Stopwatch.StartNew();
            var first = TimeSpan.Zero;
            for (var i = 0; i <= 100; i++)
            {
                s = Commands.SetArgument(s, spare.Id, "value", Mm(2 + i));
                Assert.Null(Core.Files.GraphFile.Problem(s.Graph));
                Selectors.MayOwe(s.Graph);
                if (i == 0)
                {
                    first = clock.Elapsed;
                    clock.Restart();
                }
            }

            return (first, clock.Elapsed);
        }

        await Edits(200); // warm
        // The quickest of each, measured again while it looks slow: a busy machine slows some runs, a real cost slows every one.
        var (two, five) = ((First: TimeSpan.MaxValue, Later: TimeSpan.MaxValue), (First: TimeSpan.MaxValue, Later: TimeSpan.MaxValue));
        bool Same() => five.Later < two.Later * 1.5 + TimeSpan.FromMilliseconds(20) && five.First < two.First * 2.5 * 1.5 + TimeSpan.FromMilliseconds(50);
        for (var run = 0; run < 2 || (run < 8 && !Same()); run++)
        {
            (two, five) = (Min(two, await Edits(2000)), Min(five, await Edits(5000)));
        }

        static (TimeSpan First, TimeSpan Later) Min((TimeSpan First, TimeSpan Later) a, (TimeSpan First, TimeSpan Later) b) =>
            (a.First < b.First ? a.First : b.First, a.Later < b.Later ? a.Later : b.Later);
        TestContext.Current.TestOutputHelper?.WriteLine($"The first edit: {two.First.TotalMilliseconds:F1} ms at 2,000 cases, {five.First.TotalMilliseconds:F1} ms at 5,000; the 100 after it: {two.Later.TotalMilliseconds:F1} and {five.Later.TotalMilliseconds:F1} ms");
        Assert.True(Same(), $"{five} at 5,000 against {two} at 2,000");
    }

    [Fact]
    public async Task A_fill_across_a_deep_undo_history_costs_in_proportion_to_it()
    {
        async Task<TimeSpan> Fill(int history)
        {
            var store = await Opened(Looped(2, out var loop, out _));
            for (var i = 0; i < history; i++)
            {
                store.Dispatch(s => Commands.SetArgument(s, s.Graph.Named("plate")!.Id, "height", Mm(10 + (i % 2))));
            }

            await store.Settle();
            var clock = Stopwatch.StartNew();
            store.Dispatch(s => Commands.SetArgument(s, loop.Id, "count", Plain(500)));
            await store.Settle();
            Assert.Equal(500, SelectorOf(store.State.Graph, "rounded").Cases.Count);
            return clock.Elapsed;
        }

        await Fill(0); // warm
        // A fill reaches every graph the history holds (undo never brings a debt back), so it costs in proportion to the
        // history, never more: twice the steps, about twice the time.
        var fifty = new[] { await Fill(50), await Fill(50) }.Min();
        var hundred = new[] { await Fill(100), await Fill(100) }.Min();
        TestContext.Current.TestOutputHelper?.WriteLine($"500 passes filled: {fifty.TotalMilliseconds:F0} ms across 50 undo steps, {hundred.TotalMilliseconds:F0} ms across 100");
        Assert.True(hundred < fifty * 4 + TimeSpan.FromMilliseconds(100), $"{hundred} across 100 undo steps against {fifty} across 50");
    }

    // ----- The code review's other designed tests

    [Fact]
    public void Steps_taken_into_a_function_inside_a_loop_keep_each_pass_as_the_new_calls()
    {
        // SHOULD 4: a step in a Repeat with a case for each pass, taken into a function whose call is in the loop: each
        // pass's case becomes the call's in that pass (again#k/call), never lost.
        var plate = Box("plate");
        var loop = N(Flow.Repeat, ("count", Plain(3))).WithName("again");
        var fillet = N("op.fillet", ("edges", Uprights(Ref(plate))), ("radius", Mm(1))).WithName("rounded");
        var expect = Sel.Remembered(30, 20, 10, ".ParallelTo(Axis.Z)");
        var cases = CaseMap.Of(Enumerable.Range(0, 3).Select(p => new KeyValuePair<string, CaseEntry>(Ways.Pass(null, loop.Id, p), new CaseEntry(expect))));
        var inFunction = fillet.WithArgument("edges", ((Selector)fillet.Arguments["edges"]).WithCases(cases));
        var function = new Function("fn.r0und", "Round", [], [inFunction]);
        var call = N("fn.r0und").WithName("c");
        var graph = Graph.Of(plate, loop.WithBlocks(Block.Of("body", call))) with { Functions = [function] };
        var kept = Cases.Kept(graph);
        Assert.Equal(Enumerable.Range(0, 3).Select(p => $"{Ways.Pass(null, loop.Id, p)}/{call.Id.Value}"), SelectorOf(kept, "rounded").Cases.Ways);
    }

    [Fact]
    public void A_pass_written_two_ways_is_refused()
    {
        Assert.Null(Ways.AsPass("again#01"));
        Assert.Equal(1, Ways.AsPass("again#1")!.Value.Pass);
    }

    [Fact]
    public async Task A_While_counts_only_the_passes_its_body_ran()
    {
        var plate = Box("plate");
        var loop = N(Flow.While, ("limit", Plain(100))).WithName("whilst");
        var condition = N("value.boolean", ("value", new Call("math.less", 1, Node.Args(("a", new LoopVariable(loop.Id)), ("b", Plain(3)))))).WithName("going");
        var body = N("op.fillet", ("edges", Uprights(Ref(plate))), ("radius", Mm(1))).WithName("w");
        loop = loop.WithBlocks(Block.Of("condition", condition), Block.Of("body", body));
        var store = await Opened(Graph.Of(plate, loop));
        Assert.Equal(3, store.State.Passes[loop.Id]);
        Assert.Equal(2, Commands.ShownPass(store.State, loop.Id)); // the last pass its body ran, never the condition's fourth
    }
}
