using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The made-by step (F14) through every edit that walks a graph: the node it names is a reference by id, so a rename
/// changes only how it is written; a delete leaves it missing, never handed to the deleted node's base (which didn't
/// make what it made); a step put after the maker takes its place in the selector's shape but not in the step, which is
/// then loud; a copy names the maker's copy; a paste out of sight leaves it missing; a move never puts the maker below
/// it. And the rule finder offering it when the picks are exactly what the node made, in words that name it.
/// </summary>
public sealed class MadeByEditTests(ITestOutputHelper output)
{
    private static readonly Registry Registry = Registry.Default;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    private static Node Named(AppState s, string name) => s.Graph.EveryNode().Single(n => n.Name == name);

    // A plate with a hole cut through it, its two rims rounded by what the cut made, narrowed to circles.
    private static (Node Plate, Node Bore, Node Drilled, Node Rounded) Drilled()
    {
        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
        var bore = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(40)), ("align", new Literal(new ChoiceValue("centre")))).WithName("bore");
        var drilled = N("op.cut", ("target", Ref(plate)), ("tool", Ref(bore))).WithName("drilled");
        var rims = new Selector(Selects.Edges, Ref(drilled), SelectorSteps.Of([new MadeByStep(Ref(drilled)), new TypeStep(GeomType.Circle)]), null);
        var rounded = N("op.fillet", ("edges", rims), ("radius", Mm(1))).WithName("rounded");
        return (plate, bore, drilled, rounded);
    }

    private static Selector Rims(AppState s) => Assert.IsType<Selector>(Named(s, "rounded").Arguments["edges"]);

    private static Argument Maker(Selector selector) => Assert.IsType<MadeByStep>(selector.Steps!.Steps[0]).Node;

    private static async Task<Value> Result(AppState s, string name) => (await new Evaluator().Evaluate(s.Graph, Token))[Named(s, name).Id];

    private static async Task<Value> Result(AppState s, Node node) => (await new Evaluator().Evaluate(s.Graph, Token))[node.Id];

    [Fact]
    public async Task A_rename_changes_how_the_maker_is_written_not_what_it_names()
    {
        var (plate, bore, drilled, rounded) = Drilled();
        var s = Commands.Rename(AppState.Empty with { Graph = Graph.Of(plate, bore, drilled, rounded) }, drilled.Id, "bored");
        Assert.Equal(Ref(drilled), Maker(Rims(s)));
        Assert.Equal("edges(@bored: .MadeBy(@bored).Where(GeomType.Circle))", Selectors.Written(s.Graph, rounded.Id, Rims(s)));
        Assert.Equal("edges › made by bored › circles", Selectors.Describe(Rims(s).Steps, Selects.Edges, s.Graph));
        Assert.IsType<PartValue>(await Result(s, "rounded"));
    }

    [Fact]
    public async Task A_delete_hands_the_shape_on_and_leaves_the_maker_missing_saying_what_it_was()
    {
        // Deleting the cut hands its users the plate, its base; but the plate didn't make the rims, so the step names
        // nothing, which the node says, never quietly what the plate made.
        var (plate, bore, drilled, rounded) = Drilled();
        var s = AppState.Empty with { Graph = Graph.Of(plate, bore, drilled, rounded) };
        var plan = Deleting.Plan(s.Graph, Registry, drilled.Id)!;
        Assert.True(plan.Asks);
        var after = Commands.DeleteNode(s, drilled.Id, Registry);
        GraphFile.Read(GraphFile.Write(after.Graph));
        var rims = Rims(after);
        Assert.Equal(Ref(plate), rims.Of);
        var missing = Assert.IsType<Missing>(Maker(rims));
        Assert.Equal("drilled", missing.Was);
        Assert.Equal("edges(@plate: .MadeBy((missing: was drilled)).Where(GeomType.Circle))", Selectors.Written(after.Graph, rounded.Id, rims));
        var error = Assert.IsType<ErrorValue>(await Result(after, "rounded"));
        Assert.Equal(Evaluator.MissingInputCode, error.Code);
    }

    [Fact]
    public async Task A_step_put_after_the_maker_takes_its_place_in_the_shape_not_in_the_step_which_is_then_loud()
    {
        // A move added after the cut: the fillet's edges are now of the move (D2, rule 3), and the step still names the
        // cut. Swarf can't yet follow what the cut made through the move: the fillet's error, never another selection.
        var (plate, bore, drilled, rounded) = Drilled();
        var s = AppState.Empty with { Graph = Graph.Of(plate, bore, drilled, rounded), Selected = drilled.Id };
        var added = Commands.AddNode(s, Registry, "op.move");
        var moved = added.Graph.Nodes[3];
        Assert.Equal("op.move", moved.Operation);
        var rims = Rims(added);
        Assert.Equal(new NodeReference(moved.Id), rims.Of);
        Assert.Equal(Ref(drilled), Maker(rims));
        var error = Assert.IsType<ErrorValue>(await Result(added, "rounded"));
        Assert.Equal(SwarfSteps.MadeByElsewhere, error.Code);
    }

    [Fact]
    public async Task A_copy_of_the_maker_and_its_user_names_the_maker_s_copy()
    {
        // In a group, the cut and the fillet together; the group duplicated: the copy's fillet selects of the copy's cut
        // and names it, each by its new id, and works.
        var (plate, bore, drilled, rounded) = Drilled();
        var group = N(Flow.Group).WithBlocks(Block.Of("nodes", drilled, rounded)).WithName("feature");
        var s = AppState.Empty with { Graph = Graph.Of(plate, bore, group) };
        var copied = Commands.Duplicate(s, Registry, group.Id);
        var copy = copied.Graph.Nodes[3];
        var inside = copy.Blocks[0].Nodes;
        var rims = Assert.IsType<Selector>(inside[1].Arguments["edges"]);
        Assert.Equal(new NodeReference(inside[0].Id), rims.Of);
        Assert.Equal(new NodeReference(inside[0].Id), Maker(rims));
        Assert.NotEqual(drilled.Id, inside[0].Id);
        GraphFile.Read(GraphFile.Write(copied.Graph));
        Assert.IsType<GroupValue>((await new Evaluator().Evaluate(copied.Graph, Token))[copy.Id]);
    }

    [Fact]
    public void A_paste_where_the_maker_can_t_be_seen_leaves_it_missing_as_the_shape_is()
    {
        var (plate, bore, drilled, rounded) = Drilled();
        var graph = Graph.Of(plate, bore, drilled, rounded);
        var (pasted, _) = Commands.Paste(AppState.Empty, Registry, Clip.Of(graph, rounded.Id)!);
        var rims = Assert.IsType<Selector>(pasted.Graph.Nodes.Single().Arguments["edges"]);
        Assert.IsType<Missing>(rims.Of);
        Assert.IsType<Missing>(Maker(rims));
        GraphFile.Read(GraphFile.Write(pasted.Graph));
    }

    [Fact]
    public async Task Each_way_a_maker_goes_missing_is_said_truly_and_the_same_in_the_step_and_the_error()
    {
        // Deleted, or out of sight where pasted: the step's words and the node's error say the same, and say which.
        var (plate, _, _, _) = Drilled();
        foreach (var (gone, said) in new[] { (Missing.WasDeleted, "which was deleted"), (Missing.NotWherePasted, "which can't be seen where this was pasted") })
        {
            var rims = new Selector(Selects.Edges, Ref(plate), SelectorSteps.Of([new MadeByStep(new Missing("drilled", "the Cut it used", gone))]), null);
            var node = N("select.edges", ("select", rims));
            var s = AppState.Empty with { Graph = Graph.Of(plate, node) };
            Assert.Equal($"edges › made by drilled, {said}", Selectors.Describe(rims.Steps, Selects.Edges, s.Graph));
            var error = Assert.IsType<ErrorValue>(await Result(s with { Graph = s.Graph }, node));
            Assert.Equal($"These edges are those made by drilled, {said}.", error.Message);
            Assert.DoesNotContain("The node whose operation made them", error.Message + error.Try, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_splice_never_says_the_maker_was_deleted_it_is_still_in_the_model()
    {
        // Splicing the cut down below the fillet that selects what it made: the cut is still there, below. The step keeps
        // naming it, so the splice is refused (the fillet would name a node below it) or, if it goes ahead, the step says
        // what is so; never "drilled was deleted".
        var (plate, bore, drilled, rounded) = Drilled();
        var s = AppState.Empty with { Graph = Graph.Of(plate, bore, drilled, rounded) };
        var outcome = Moves.Step(s, drilled.Id, 1, MoveMode.Splice);
        var words = string.Join(" ", outcome.Refused ?? "", outcome.Question ?? "",
            outcome.State.Told is { } told ? Telling.Text(outcome.State.Graph, Registry, told, false) : "");
        Assert.DoesNotContain("deleted", words, StringComparison.Ordinal);
        var after = outcome.State;
        Assert.IsType<NodeReference>(Maker(Rims(after)));
        GraphFile.Read(GraphFile.Write(after.Graph));
        if (outcome.Moved)
        {
            var error = Assert.IsType<ErrorValue>(await Result(after, "rounded"));
            Assert.DoesNotContain("deleted", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_move_never_puts_the_maker_below_the_step_that_names_it()
    {
        // A selector of the plate naming the cut (an error, but a use): the fillet moved up past the cut carries the cut
        // up with it, or is refused; never left above it.
        var (plate, bore, drilled, _) = Drilled();
        var odd = N("op.fillet", ("edges", new Selector(Selects.Edges, Ref(plate), SelectorSteps.Of([new MadeByStep(Ref(drilled))]), null)), ("radius", Mm(1))).WithName("odd");
        var s = AppState.Empty with { Graph = Graph.Of(plate, bore, drilled, odd) };
        var outcome = Moves.Step(s, odd.Id, -1, MoveMode.Carry);
        var order = outcome.State.Graph.Nodes.Select(n => n.Id).ToList();
        Assert.True(order.IndexOf(drilled.Id) < order.IndexOf(odd.Id));
        GraphFile.Read(GraphFile.Write(outcome.State.Graph));
    }

    // ----- The maker as a path, as the shape is (N2)

    // A plate, a bore, and a group "feature" holding the cut "drilled" and, after it, "rims": a fillet of its rims by
    // what drilled made.
    private static AppState Grouped()
    {
        var (plate, bore, drilled, rounded) = Drilled();
        var feature = N(Flow.Group).WithBlocks(Block.Of("nodes", drilled, rounded.WithName("rims"))).WithName("feature");
        return AppState.Empty with { Graph = Graph.Of(plate, bore, feature) };
    }

    private static Selector RimsOf(AppState s) => Assert.IsType<Selector>(Named(s, "rims").Arguments["edges"]);

    private static async Task<int> RimCount(AppState s)
    {
        var evaluated = await Selectors.Evaluated(s.Graph, new Evaluator(), Token);
        var rims = Named(s, "rims");
        var at = SelectorPlace.In(rims).Single();
        return Assert.IsType<EdgesValue>(evaluated.Selections[new SelectorPlace(rims.Id, at.Path)]).Count;
    }

    // Saved and opened again, the same model: the same rims.
    private static async Task<AppState> Reopened(AppState s)
    {
        var read = GraphFile.Read(GraphFile.Write(s.Graph));
        var again = s with { Graph = read };
        Assert.Equal(await RimCount(s), await RimCount(again));
        return again;
    }

    [Theory]
    [InlineData(MoveMode.Carry)]
    [InlineData(MoveMode.Splice)]
    public async Task Moving_the_step_out_of_the_group_writes_its_maker_as_its_shape_a_path_and_it_saves(MoveMode mode)
    {
        var s = Grouped();
        Assert.Equal(2, await RimCount(s));
        var rims = Named(s, "rims");
        // Out of the group, to after it.
        var outcome = Moves.Out(s, rims.Id, mode);
        Assert.True(outcome.Moved, outcome.Refused);
        var after = outcome.State;
        Assert.Contains(after.Graph.Nodes, n => n.Name == "rims");
        var selector = RimsOf(after);
        Assert.IsType<PathReference>(Maker(selector));
        if (mode == MoveMode.Carry)
        {
            // A plain move changes no reference: both are written the one way they can be seen from outside the group.
            Assert.Equal(selector.Of, Maker(selector));
            Assert.Equal("edges(@feature.drilled: .MadeBy(@feature.drilled).Where(GeomType.Circle))", Selectors.Written(after.Graph, Named(after, "rims").Id, selector));
        }

        // A splice gives the shape what is before its new place, the group, whose shape is drilled's: the same solid,
        // with the same record, so the maker is still its shape.
        Assert.Equal(2, await RimCount(await Reopened(after)));
    }

    [Fact]
    public async Task Moving_it_back_into_the_group_and_renaming_either_keeps_its_maker_its_shape()
    {
        var s = Grouped();
        s = Moves.Out(s, Named(s, "rims").Id, MoveMode.Carry).State;
        // Back in: a plain reference again, for both.
        var back = Moves.In(s, Named(s, "rims").Id, MoveMode.Carry);
        Assert.True(back.Moved, back.Refused);
        s = back.State;
        Assert.Equal(RimsOf(s).Of, Maker(RimsOf(s)));
        Assert.Equal(2, await RimCount(await Reopened(s)));

        // Out again, then the group renamed: the path follows, in both.
        s = Moves.Out(s, Named(s, "rims").Id, MoveMode.Carry).State;
        s = Commands.Rename(s, Named(s, "feature").Id, "boring");
        Assert.Equal("edges(@boring.drilled: .MadeBy(@boring.drilled).Where(GeomType.Circle))", Selectors.Written(s.Graph, Named(s, "rims").Id, RimsOf(s)));
        Assert.Equal(2, await RimCount(await Reopened(s)));

        // The cut inside renamed: a path names it by its name, and a rename doesn't rewrite paths (for a shape either):
        // both still say drilled, the same, and the node's error says there is nothing named drilled, loud.
        s = Commands.Rename(s, Named(s, "drilled").Id, "bored");
        Assert.Equal("edges(@boring.drilled: .MadeBy(@boring.drilled).Where(GeomType.Circle))", Selectors.Written(s.Graph, Named(s, "rims").Id, RimsOf(s)));
        Assert.Equal("swarf.no-property", Assert.IsType<ErrorValue>(await Result(s, "rims")) is var e && e.IsNotRun ? "not run" : e.Code);
        GraphFile.Read(GraphFile.Write(s.Graph));
    }

    [Fact]
    public async Task Deleting_the_group_leaves_the_maker_missing_truly_said()
    {
        var s = Grouped();
        s = Moves.Out(s, Named(s, "rims").Id, MoveMode.Carry).State;
        var after = Commands.DeleteNode(s, Named(s, "feature").Id, Registry);
        GraphFile.Read(GraphFile.Write(after.Graph));
        var maker = Assert.IsType<Missing>(Maker(RimsOf(after)));
        Assert.Equal(Missing.WasDeleted, maker.Gone);
        Assert.Contains("which was deleted", Selectors.Describe(RimsOf(after).Steps, Selects.Edges, after.Graph), StringComparison.Ordinal);
        Assert.IsType<ErrorValue>(await Result(after, "rims"));
    }

    [Fact]
    public async Task A_maker_by_path_names_itself_as_the_inspector_shows_a_path_and_exports()
    {
        var s = Grouped();
        s = Moves.Out(s, Named(s, "rims").Id, MoveMode.Carry).State;
        Assert.Equal("edges › made by feature.drilled › circles", Selectors.Describe(RimsOf(s).Steps, Selects.Edges, s.Graph));
        var code = Core.Export.CSharpExport.Export(s.Graph);
        Assert.Contains("Maker(", code, StringComparison.Ordinal);
        await Task.CompletedTask;
    }

    // ----- The rule finder, in a pick

    [Fact]
    public async Task Picking_the_hole_s_two_rims_chooses_made_by_the_cut_narrowed_to_circles_and_says_so()
    {
        var (plate, bore, drilled, _) = Drilled();
        var fresh = N("op.fillet", ("edges", new Selector(Selects.Edges, Ref(drilled), null, null)), ("radius", Mm(1))).WithName("rounded");
        var graph = Graph.Of(plate, bore, drilled, fresh);
        var evaluated = await Selectors.Evaluated(graph, new Evaluator(), Token);
        var s = Commands.WithResults(AppState.Empty with { Graph = graph }, graph, evaluated.Results, evaluating: false, evaluated.Selections);
        s = Choose.Start(s, Registry, fresh.Id);
        Assert.NotNull(s.Choosing);

        var part = ((PartValue)s.ResultOf(drilled.Id)!).Part;
        var all = part.Edges().ToList();
        var rims = part.Edges(Select.Last).Where(e => e.GeomType == GeomType.Circle).Select(e => all.FindIndex(a => a.IsSame(e))).ToList();
        Assert.Equal(2, rims.Count);
        // Each pick a command of its own, before the graph is worked out again (as a quick second click is); timed whole,
        // as the bar's pick is (printed, not judged: no test hangs on the machine's speed).
        foreach (var rim in rims)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            s = Choose.Click(s, new ElementRef(drilled.Id.Value, ElementKind.Edge, rim));
            output.WriteLine($"A pick's whole command: {clock.Elapsed.TotalMilliseconds:F1} ms");
            Assert.Null(s.Choosing?.Said);
        }

        // One made-by rule, first; the plain rules keep their places after it.
        Assert.Equal(".MadeBy(…).Where(GeomType.Circle)", s.Choosing!.Offered[0].ToString());
        Assert.Single(s.Choosing.Offered, rule => rule.Steps.Any(step => step is MadeByStep));
        Assert.Contains(s.Choosing.Offered, rule => rule.ToString() == ".Where(GeomType.Circle)");

        var chosen = Assert.IsType<Selector>(s.Graph[fresh.Id].Arguments["edges"]);
        Assert.Equal("edges(@drilled: .MadeBy(@drilled).Where(GeomType.Circle))", Selectors.Written(s.Graph, fresh.Id, chosen));
        Assert.NotSame(chosen.Of, Maker(chosen)); // two objects, so a delete tells the shape from the maker
        Assert.Equal("edges › made by drilled › circles", Selectors.Describe(chosen.Steps, Selects.Edges, s.Graph));
        Assert.Equal(2, Assert.IsType<Selector>(s.Graph[fresh.Id].Arguments["edges"]).Expect!.Count);
        Assert.IsType<PartValue>((await new Evaluator().Evaluate(s.Graph, Token))[fresh.Id]);
    }

    [Fact]
    public async Task Picks_on_a_move_s_result_are_not_offered_made_by_the_move()
    {
        // The move's copy carries the record of what it moved: offering made-by would be a rule that is its error.
        var (plate, bore, drilled, _) = Drilled();
        var moved = N("op.move", ("shape", Ref(drilled)), ("by", Literals.Vector(0, 0, 5))).WithName("moved");
        var graph = Graph.Of(plate, bore, drilled, moved);
        var s = Commands.WithResults(AppState.Empty with { Graph = graph }, graph, await new Evaluator().Evaluate(graph, Token), evaluating: false);
        var part = ((PartValue)s.ResultOf(moved.Id)!).Part;
        var all = part.Edges().ToList();
        int[] rims = [.. part.Edges().Where(e => e.GeomType == GeomType.Circle).Select(e => all.FindIndex(a => a.IsSame(e))).Order()];
        var offered = Selectors.MadeByFirst(s, moved.Id, part, Selects.Edges, rims, SelectorSearch.Suggest(part, Selects.Edges, rims));
        Assert.DoesNotContain(offered, rule => rule.Steps.Any(step => step is MadeByStep));
    }
}
