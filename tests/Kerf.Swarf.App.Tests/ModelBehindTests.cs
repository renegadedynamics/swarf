using Kerf.Modeling;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The rest of the model behind the selected node (the roadmap's "Measure and context"; C17): what <see cref="Shown"/>
/// gives for a step in the middle, the graph's result, a Cut's tool, a branch the result doesn't use, a function's body,
/// a loop's, a result that failed or is still being worked out; and the bodies shown, each its own colour and eye.
/// </summary>
public sealed class ModelBehindTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node n) => new(n.Id);

    private static Node N(string op, params (string, Argument)[] arguments) => Node.Create(op, 1, arguments);

    private static Node Box(string name, double size) =>
        N("part.box", ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size))).WithName(name);

    private static Node Pin() => N("part.cylinder", ("diameter", Mm(4)), ("height", Mm(50))).WithName("pin");

    private static async Task<AppState> Evaluated(Graph graph, NodeId? select)
    {
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        return Commands.WithResults(AppState.Empty with { Graph = graph, Selected = select }, graph, results, evaluating: false);
    }

    /// <summary>A plate, a pin, the pin cut from the plate (holed), and holed's edges rounded (the graph's result).</summary>
    private static (Graph Graph, Node Plate, Node Pin, Node Holed, Node End) Drilled()
    {
        var plate = Box("plate", 20);
        var pin = Pin();
        var holed = N("op.cut", ("target", Ref(plate)), ("tool", Ref(pin))).WithName("holed");
        var end = N("op.move", ("shape", Ref(holed)), ("by", Literals.Vector(0, 0, 0))).WithName("placed");
        return (Graph.Of(plate, pin, holed, end), plate, pin, holed, end);
    }

    [Fact]
    public async Task A_step_in_the_middle_shows_its_own_shape_with_the_graphs_result_behind_it()
    {
        var (graph, plate, _, _, end) = Drilled();
        var s = await Evaluated(graph, plate.Id);

        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.Equal(plate.Id, shown.Node); // the step itself, solid, picked and measured, as always
        Assert.Same(Shown.ShapeOf(s.ResultOf(plate.Id)), shown.Shape);
        var rest = Assert.Single(shown.Context);
        Assert.Equal(end.Id.Value + Shown.ContextSuffix, rest.Id);
        Assert.Same(Shown.ShapeOf(s.ResultOf(end.Id)), rest.Shape); // the model as it finally is
        Assert.Null(shown.ContextNote);
        Assert.Empty(shown.Others); // not focus's, nor the sketch's
    }

    [Fact]
    public async Task The_graphs_result_selected_shows_as_it_always_did()
    {
        var (graph, _, _, _, end) = Drilled();
        foreach (var select in new NodeId?[] { end.Id, null })
        {
            var shown = Assert.IsType<Shown>(Shown.For(await Evaluated(graph, select)));
            Assert.Equal(end.Id, shown.Node);
            Assert.Empty(shown.Context);
            Assert.Null(shown.ContextNote);
        }
    }

    [Fact]
    public async Task A_cuts_tool_shows_solid_inside_the_part_ghosted_behind_it()
    {
        var (graph, _, pin, _, end) = Drilled();
        var s = await Evaluated(graph, pin.Id);

        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.Equal(pin.Id, shown.Node); // the step: the pin
        Assert.Same(Shown.ShapeOf(s.ResultOf(end.Id)), Assert.Single(shown.Context).Shape); // the part with its hole, behind
        Assert.Null(shown.ContextNote); // the pin leads to the result, by the cut
    }

    [Fact]
    public async Task A_node_the_result_doesnt_use_is_said_so_with_the_result_behind_it()
    {
        var spare = Box("spare", 5);
        var (graph, _, _, _, end) = Drilled();
        graph = Graph.Of([spare, .. graph.Nodes]);
        var s = await Evaluated(graph, spare.Id);

        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.Equal(spare.Id, shown.Node);
        Assert.Same(Shown.ShapeOf(s.ResultOf(end.Id)), Assert.Single(shown.Context).Shape);
        Assert.Equal("spare isn't used by placed, the graph's result, ghosted behind it", shown.ContextNote);
    }

    [Fact]
    public async Task A_failed_result_downstream_isnt_shown_and_the_note_says_why()
    {
        var (graph, plate, _, holed, end) = Drilled();
        var s = await Evaluated(graph, plate.Id);
        var failed = new Dictionary<NodeId, Value>(s.Results) { [end.Id] = new ErrorValue("swarf.test", "It failed.") };
        s = Commands.WithResults(s, graph, failed, evaluating: false);

        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.Equal(plate.Id, shown.Node);
        Assert.Empty(shown.Context); // nothing stale or guessed in its place
        Assert.Equal("the rest of the model isn't shown: placed, the graph's result, failed", shown.ContextNote);

        var notRun = new Dictionary<NodeId, Value>(s.Results) { [end.Id] = new ErrorValue(ErrorValue.NotRunCode, "An input failed.") };
        Assert.Equal("the rest of the model isn't shown: placed, the graph's result, didn't run, as an input failed",
                     Shown.For(Commands.WithResults(s, graph, notRun, evaluating: false))!.ContextNote);

        // The selected node failed itself: its marks are the point, so nothing is ghosted over them, and nothing said.
        var own = new Dictionary<NodeId, Value>(s.Results) { [holed.Id] = new ErrorValue("swarf.test", "It failed."), [end.Id] = new ErrorValue(ErrorValue.NotRunCode, "x") };
        var mine = Shown.For(Commands.WithResults(s with { Selected = holed.Id }, graph, own, evaluating: false));
        Assert.True(mine is null || mine.Context.Count == 0 && mine.ContextNote is null);
    }

    [Fact]
    public async Task A_result_still_being_worked_out_isnt_shown_and_the_note_says_so()
    {
        var (graph, plate, _, _, end) = Drilled();
        var s = await Evaluated(graph, plate.Id);
        var partial = s.Results.Where(r => r.Key != end.Id).ToDictionary(r => r.Key, r => r.Value);
        var working = Commands.WithResults(s, graph, partial, evaluating: true);

        var shown = Assert.IsType<Shown>(Shown.For(working));
        Assert.Empty(shown.Context);
        Assert.Equal("the rest of the model (placed) is being worked out", shown.ContextNote);

        // Results kept from before a change, shown meanwhile, are never taken for the result as it now is.
        var stale = Assert.IsType<Shown>(Shown.For(s with { Stale = true }));
        Assert.Empty(stale.Context);
        Assert.Equal("the rest of the model (placed) is being worked out", stale.ContextNote);
    }

    [Fact]
    public async Task Turned_off_nothing_is_ghosted_or_said()
    {
        var (graph, plate, _, _, _) = Drilled();
        var s = Commands.View(await Evaluated(graph, plate.Id), v => v with { ModelBehind = false });
        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.Empty(shown.Context);
        Assert.Null(shown.ContextNote);
    }

    [Fact]
    public async Task A_shape_already_drawn_solid_isnt_drawn_again_behind_itself()
    {
        // The graph's result is a list holding the selected node's box: the others of the list are ghosted, not the box.
        var (a, b, c) = (Box("a", 10), Box("b", 12), Box("c", 14));
        var list = N(Flow.List).WithName("parts").WithBlocks(Block.Of("items", a, b, c));
        var s = await Evaluated(Graph.Of(list), b.Id);

        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.Equal(b.Id, shown.Node);
        Assert.Equal([a.Id.Value + Shown.ContextSuffix, c.Id.Value + Shown.ContextSuffix], shown.Context.Select(i => i.Id));
        Assert.Empty(shown.Others);

        // Focused among them (Q), focus ghosts them, and the rest of the model doesn't ghost them a second time.
        var focused = Assert.IsType<Shown>(Shown.For(Commands.Focus(s, list.Id)));
        Assert.Equal(2, focused.Others.Count);
        Assert.Empty(focused.Context);
    }

    [Fact]
    public async Task In_a_loops_body_a_step_of_the_last_pass_has_the_graphs_result_behind_it()
    {
        var plate = Box("plate", 20);
        var loop = N(Flow.Repeat, ("count", new Literal(new NumberValue(3, Dimension.None))), ("from", Ref(plate))).WithName("drilled");
        var pin = Pin();
        var cut = N("op.cut", ("target", Ref(loop)), ("tool", Ref(pin))).WithName("bored");
        loop = loop.WithBlocks(Block.Of("body", pin, cut));
        var s = await Evaluated(Graph.Of(plate, loop), pin.Id);

        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.Equal(pin.Id, shown.Node);
        Assert.Same(Shown.ShapeOf(s.ResultOf(loop.Id)), Assert.Single(shown.Context).Shape);
        Assert.Null(shown.ContextNote);

        // The body's last step on its last pass is the loop's result: drawn solid, so not again behind itself.
        Assert.Empty(Shown.For(s with { Selected = cut.Id })!.Context);
    }

    [Fact]
    public async Task In_a_functions_body_the_bodys_result_as_previewed_is_behind_a_step()
    {
        var graph = Examples.HolePlate();
        var w = new FileWorkspace(graph);
        await w.Settle(TestContext.Current.CancellationToken);
        var hole = Assert.Single(graph.Functions);
        w.Apply(s => Commands.Select(s with { Editing = hole.Id }, hole.Body[0].Id));
        await w.Settle(TestContext.Current.CancellationToken);

        var s = w.State;
        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.Equal(hole.Body[0].Id, shown.Node); // the cylinder
        // Behind it, the body's result (its last node) as it's previewed: never the graph's, which isn't where the body is.
        Assert.Same(Shown.ShapeOf(s.ResultOf(hole.Body[^1].Id)), Assert.Single(shown.Context).Shape);
    }

    // ----- Bodies

    /// <summary>Two boxes apart, joined: one result of two solids; then a box on its own after, the graph's result.</summary>
    private static (Graph Graph, Node Pair, Node Size) TwoBodies(double size = 8)
    {
        var a = Box("left", 10);
        var right = Box("right", 10);
        var moved = N("op.move", ("shape", Ref(right)), ("by", Literals.Vector(40, 0, 0)));
        var pair = N("op.join", ("target", Ref(a)), ("tool", Ref(moved))).WithName("pair");
        var other = Box("other", size);
        return (Graph.Of(a, right, moved, pair, other), pair, other);
    }

    [Fact]
    public async Task One_body_is_drawn_in_the_plain_colour_with_no_list()
    {
        var s = await Evaluated(Graph.Of(Box("plate", 10)), null);
        var bodies = Bodies.Of(s, Shown.For(s));
        var only = Assert.Single(bodies.Bodies);
        Assert.Equal(-1, only.Colour);
        Assert.False(bodies.Several);
    }

    [Fact]
    public async Task Each_solid_of_a_result_is_a_body_of_its_own_colour_kept_across_an_unrelated_edit()
    {
        var (graph, pair, other) = TwoBodies();
        var s = await Evaluated(graph, pair.Id);
        var bodies = Bodies.Of(s, Shown.For(s));
        Assert.Equal(["pair, body 1 of 2", "pair, body 2 of 2"], bodies.Bodies.Select(b => b.Name));
        Assert.Equal([0, 1], bodies.Bodies.Select(b => b.Colour));
        Assert.True(bodies.Several);

        // The map the viewer colours by: every face of the result is of one of the two bodies, half each.
        var map = BodyMap.Of(Shown.ShapeOf(s.ResultOf(pair.Id))!);
        Assert.Equal(2, map.Count);
        Assert.Equal(6, map.Faces.Count(f => f == 0));
        Assert.Equal(6, map.Faces.Count(f => f == 1));

        // An edit that doesn't touch them (the other box's size), worked out again: the same bodies, the same colours.
        var edited = graph.Replace(other with { Arguments = Node.Args(("length", Mm(9)), ("width", Mm(9)), ("height", Mm(9))) });
        var again = await Evaluated(edited, pair.Id);
        Assert.Equal(bodies.Bodies.Select(b => (b.Item, b.Solid, b.Name, b.Colour)), Bodies.Of(again, Shown.For(again)).Bodies.Select(b => (b.Item, b.Solid, b.Name, b.Colour)));
    }

    [Fact]
    public async Task Hiding_a_body_changes_no_result_no_file_and_no_export_and_lets_go_of_its_picks()
    {
        var (graph, pair, _) = TwoBodies();
        var s = await Evaluated(graph, pair.Id);
        var map = BodyMap.Of(Shown.ShapeOf(s.ResultOf(pair.Id))!);
        var onFirst = new ElementRef(pair.Id.Value, ElementKind.Face, Array.IndexOf(map.Faces, 0));
        var onSecond = new ElementRef(pair.Id.Value, ElementKind.Face, Array.IndexOf(map.Faces, 1));
        s = Commands.Pick(s, new HashSet<ElementRef> { onFirst, onSecond });
        var file = GraphFile.Write(s.Graph);
        var export = ShapeExport.Write(s.Graph, s.Results, ShapeFormat.Stl, pair.Id, TestContext.Current.CancellationToken).Data;
        var size = Shown.For(s)!.Shape;

        var second = Bodies.Of(s, Shown.For(s)).Bodies[1];
        var hidden = Bodies.Show(s, second, shown: false);

        Assert.Equal([new HiddenBody(pair.Id.Value, 1, 2)], hidden.View.HiddenBodies);
        Assert.True(Bodies.Of(hidden, Shown.For(hidden)).Bodies[1].Hidden);
        Assert.Same(s.Graph, hidden.Graph); // not an edit: nothing to undo, nothing saved
        Assert.Same(s.Results, hidden.Results);
        Assert.Equal(file, GraphFile.Write(hidden.Graph));
        Assert.Equal(export, ShapeExport.Write(hidden.Graph, hidden.Results, ShapeFormat.Stl, pair.Id, TestContext.Current.CancellationToken).Data);
        Assert.Same(size, Shown.For(hidden)!.Shape); // what's measured as the selection's size is the whole result still
        Assert.Equal([onFirst], hidden.Picked); // what isn't drawn can't stay picked

        var back = Bodies.Show(hidden, Bodies.Of(hidden, Shown.For(hidden)).Bodies[1], shown: true);
        Assert.Empty(back.View.HiddenBodies);
        Assert.Empty(Commands.ShowAll(hidden).View.HiddenBodies); // A shows every body again too
    }

    [Fact]
    public async Task A_body_hidden_when_its_result_had_another_count_is_shown_again_saying_so()
    {
        var (graph, pair, _) = TwoBodies();
        var s = await Evaluated(graph, pair.Id);
        s = Commands.View(s, v => v with { HiddenBodies = new HashSet<HiddenBody> { new(pair.Id.Value, 1, 3) } }); // hidden when it had three

        var bodies = Bodies.Of(s, Shown.For(s));
        Assert.All(bodies.Bodies, b => Assert.False(b.Hidden));
        Assert.Equal("a body hidden in pair is shown again: it has 2 bodies now, so which was hidden can't be told (Show all forgets it)", Assert.Single(bodies.Lost));
    }
}
