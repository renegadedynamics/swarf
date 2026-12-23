using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A sketch's snapshot owed and filled (D11, C20; decided by the directing session after the soak, 21 November 2026): a
/// sketch whose model edges have no place stored owes its snapshot, and the graph it is owed by pays it from its own
/// evaluation, every model edge's place with the drawing's positions as that solve gives them, as a selector's memory is
/// paid (D6; <see cref="SelectorFillTests"/>). The case is the kept file sketch-with-model-edges as it was before the
/// fill: a hole held 10 mm from a 60 × 30 plate's left and front edges, which, the plate made 30 long, was solved at
/// x = −25, outside the plate, with nothing said but by luck.
/// </summary>
public sealed class SnapshotFillTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // The kept file as it was before the fill (nothing stored, and its selectors remembering nothing), as the kept files'
    // own builder makes it: the plate, the sketch, the cut.
    private static Graph Unfilled() => FileCompatibilityTests.Forms().Single(f => f.Name == "sketch-with-model-edges").Graph;

    private static Node Sketch(Graph graph) => graph.EveryNode().Single(n => n.Operation == Flow.Sketch);

    private static Node Inside(Graph graph, string name) => SketchNodes.NodesOf(Sketch(graph)).Single(n => n.Name == name);

    private static VectorValue Centre(AppState s) => (VectorValue)Assert.IsType<GroupValue>(s.ResultOf(Inside(s.Graph, "hole").Id)).Named["center"];

    // Where a model edge is stored, as its line's start (the stored places are those of the 60-long plate: x = −30 for the
    // left edge, y = −15 for the front).
    private static Kerf.Geometry.Point2D? Stored(Graph graph, string edge) => ModelEdges.Projection.Stored(Inside(graph, edge))?.Points[0];

    private static PumpedStore Open(Graph graph)
    {
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(graph, "sketch-with-model-edges.swarf"));
        return store;
    }

    private static AppState Length(AppState s, double length) => Commands.SetArgument(s, s.Graph.Nodes[0].Id, "length", Mm(length));

    private static bool SaysNotRemembered(Value? value) => value?.Warnings.Any(w => w.Code == Snapshot.NotRemembered) == true;

    [Fact]
    public async Task Before_any_fill_the_sketch_says_its_model_edges_have_no_place_remembered()
    {
        // Worked out with no store (the core evaluator, the exported code's case): one solve, nothing followed. On the
        // plate as drawn the hole is right, at (−20, −5), and said to be unchecked; made 30 long, one solve puts it at
        // x = −25, outside the plate, which is why the sketch says so rather than showing it as surely right.
        var graph = Unfilled();
        Assert.True(Snapshot.Owes(Sketch(graph)));
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.True(SaysNotRemembered(results[Sketch(graph).Id]));
        var centre = (VectorValue)((GroupValue)results[Inside(graph, "hole").Id]).Named["center"];
        Assert.Equal((-20.0, -5.0), (Math.Round(centre.X, 6), Math.Round(centre.Y, 6)));

        var shorter = graph.Replace(graph.Nodes[0].WithArgument("length", Mm(30)));
        var once = await new Evaluator().Evaluate(shorter, TestContext.Current.CancellationToken);
        Assert.True(SaysNotRemembered(once[Sketch(graph).Id]));
        Assert.Equal(-25, ((VectorValue)((GroupValue)once[Inside(graph, "hole").Id]).Named["center"]).X, 6);
    }

    [Fact]
    public async Task A_file_opened_is_filled_once_with_both_halves_and_the_plate_made_30_long_is_followed_from_it()
    {
        var opened = Unfilled();
        var store = Open(opened);
        var warned = false;
        store.Store.Changed += (_, after) => warned |= SaysNotRemembered(after.ResultOf(Sketch(after.Graph).Id));
        await store.Settle();

        // Filled: both model edges' places and the hole where the solve put it, written together; not an edit.
        var s = store.State;
        Assert.False(Snapshot.Owes(Sketch(s.Graph)));
        Assert.Equal(new Kerf.Geometry.Point2D(-30, -15), Stored(s.Graph, "left"));
        Assert.Equal(new Kerf.Geometry.Point2D(-30, -15), Stored(s.Graph, "front"));
        Assert.Equal(new VectorValue(-20, -5, 0), ((Literal)Inside(s.Graph, "hole").Arguments["center"]).Value);
        Assert.False(s.CanUndo);
        Assert.False(s.Dirty);
        Assert.Same(s.Graph, s.Saved);
        Assert.Equal(1, s.Edits);
        Assert.False(warned); // never said while the answer was on its way, and not after: it was filled
        Assert.Equal(0, store.Store.Queued);

        // The plate made 30 long: followed from the snapshot, the hole 10 mm inside the left edge, at x = −5, and the
        // snapshot not filled again (it is still the 60-long plate's moment; only an edit to the sketch writes another).
        store.Dispatch(state => Length(state, 30));
        await store.Settle();
        Assert.Equal(-5, Centre(store.State).X, 6);
        Assert.Equal(-5, Centre(store.State).Y, 6);
        Assert.False(SaysNotRemembered(store.State.ResultOf(Sketch(store.State.Graph).Id)));
        Assert.Equal(new Kerf.Geometry.Point2D(-30, -15), Stored(store.State.Graph, "left"));
        Assert.Same(Sketch(s.Graph), Sketch(store.State.Graph));
        Assert.Equal(0, store.Store.Queued);
        // Saved, the file carries the snapshot, and opened again it is owed nothing.
        Assert.False(Snapshot.Owes(Sketch(GraphFile.Read(GraphFile.Write(store.State.Graph)))));
    }

    [Fact]
    public async Task An_edit_before_the_answer_is_followed_from_the_graph_the_debt_appeared_in_and_undo_and_redo_keep_the_fill()
    {
        // The plate made 30 long before any result of the file as opened has arrived: the graph the debt appeared in, the
        // 60-long plate's, pays it, so the edit can't get in ahead and have the hole solved in one go at −25.
        var store = Open(Unfilled());
        store.Dispatch(s => Length(s, 30));
        await store.Settle();
        var s = store.State;
        Assert.Equal(new Kerf.Geometry.Point2D(-30, -15), Stored(s.Graph, "left"));
        Assert.Equal(-5, Centre(s).X, 6);
        Assert.False(SaysNotRemembered(s.ResultOf(Sketch(s.Graph).Id)));

        // Undo and redo never undo a fill: the graph before the edit holds the snapshot too.
        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.False(Snapshot.Owes(Sketch(store.State.Graph)));
        Assert.Equal(-20, Centre(store.State).X, 6);
        Assert.Same(store.State.Graph, store.State.Saved); // the file as opened, filled: still not changed
        store.Dispatch(Commands.Redo);
        await store.Settle();
        Assert.False(Snapshot.Owes(Sketch(store.State.Graph)));
        Assert.Equal(-5, Centre(store.State).X, 6);
        Assert.Equal(0, store.Store.Queued);
    }

    [Fact]
    public async Task A_sketch_that_doesnt_solve_when_opened_stays_owed_and_is_filled_once_it_solves()
    {
        // The plate in error as opened (no length): the sketch on it doesn't run, so its snapshot can't be paid and it
        // stays owed, with nothing filled by halves. Mended, the first shown graph in which the sketch solves pays it; then
        // the plate made 30 long is followed from there.
        var graph = Unfilled();
        graph = graph.Replace(graph.Nodes[0].WithArgument("length", Mm(-1)));
        var store = Open(graph);
        await store.Settle();
        Assert.True(Snapshot.Owes(Sketch(store.State.Graph)));
        Assert.Null(Stored(store.State.Graph, "front"));
        Assert.IsType<ErrorValue>(store.State.ResultOf(Sketch(store.State.Graph).Id));
        Assert.Equal(0, store.Store.Queued);

        store.Dispatch(s => Length(s, 60));
        await store.Settle();
        Assert.False(Snapshot.Owes(Sketch(store.State.Graph)));
        Assert.Equal(new Kerf.Geometry.Point2D(-30, -15), Stored(store.State.Graph, "left"));
        Assert.Equal(new Kerf.Geometry.Point2D(-30, -15), Stored(store.State.Graph, "front"));
        Assert.False(SaysNotRemembered(store.State.ResultOf(Sketch(store.State.Graph).Id)));

        store.Dispatch(s => Length(s, 30));
        await store.Settle();
        Assert.Equal(-5, Centre(store.State).X, 6);
    }

    [Fact]
    public async Task A_functions_body_is_filled_from_its_root_case_whichever_call_is_previewed()
    {
        // A function making the plate and its drilled hole, its length an input whose default is 60 (so the defaults are
        // its root case, C14: one drawing for every call), called with 30 and previewed with that call: the snapshot is the defaults' (the left edge at
        // x = −30), and the call's plate, 30 long, is followed from it, the hole at x = −5.
        var plate = Node.Create("part.box", 1, ("length", new Input("length")), ("width", Mm(30)), ("height", Mm(8))).WithName("plate");
        var top = Sel.Faces(new NodeReference(plate.Id), ".GroupBy(Axis.Z).Last()");
        var sketch = Node.Create(Flow.Sketch, 1, ("plane", top)).WithBlocks(Block.Of(SketchNodes.Nodes)).WithName("holes");
        sketch = ModelEdges.Add(sketch, Sel.Edges(new NodeReference(plate.Id), ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"), "left").Sketch;
        sketch = ModelEdges.Add(sketch, Sel.Edges(new NodeReference(plate.Id), ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()"), "front").Sketch;
        sketch = SketchNodes.Add(sketch, ["circle hole (-18, -3) 3", "distance hole.center left = 10 mm", "distance hole.center front = 10 mm", "diameter hole = 6 mm"]).Sketch!;
        var function = new Function("fn.drilled", "Drilled", [new FunctionInput("length", ValueKind.Number, Dimension.Length, Default: Mm(60))], [plate, sketch]);
        var call = Node.Create("fn.drilled", 1, ("length", Mm(30))).WithName("called");
        var graph = Graph.Of(call) with { Functions = [function] };
        Assert.Equal(Ways.Defaults(function.Id), Tree.RootWay(graph, function, []));

        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(graph, "drilled.swarf") with { Editing = function.Id, PreviewWith = call.Id });
        await store.Settle();
        var s = store.State;
        Assert.False(Snapshot.Owes(Sketch(s.Graph)));
        Assert.Equal(new Kerf.Geometry.Point2D(-30, -15), Stored(s.Graph, "left"));
        Assert.Equal(new VectorValue(-20, -5, 0), ((Literal)Inside(s.Graph, "hole").Arguments["center"]).Value);
        Assert.Equal(-5, Centre(s).X, 6);
        Assert.False(s.Dirty);
    }

    [Fact]
    public async Task A_functions_body_is_filled_from_its_first_call_reached_whichever_call_is_previewed()
    {
        // M6 of the review of 3 December 2026: with no defaults for every input, the root case is the first call reached; the
        // snapshot is that call's (the plate 30 long, its left edge at x = −15) though the second, 60 long, is previewed.
        var plate = Node.Create("part.box", 1, ("length", new Input("length")), ("width", Mm(30)), ("height", Mm(8))).WithName("plate");
        var top = Sel.Faces(new NodeReference(plate.Id), ".GroupBy(Axis.Z).Last()");
        var sketch = Node.Create(Flow.Sketch, 1, ("plane", top)).WithBlocks(Block.Of(SketchNodes.Nodes)).WithName("holes");
        sketch = ModelEdges.Add(sketch, Sel.Edges(new NodeReference(plate.Id), ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"), "left").Sketch;
        sketch = SketchNodes.Add(sketch, ["circle hole (-5, 0) 3", "distance hole.center left = 10 mm", "diameter hole = 6 mm"]).Sketch!;
        var function = new Function("fn.drilled", "Drilled", [new FunctionInput("length", ValueKind.Number, Dimension.Length)], [plate, sketch]);
        var first = Node.Create("fn.drilled", 1, ("length", Mm(30))).WithName("short");
        var second = Node.Create("fn.drilled", 1, ("length", Mm(60))).WithName("long");
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(first, second) with { Functions = [function] }, "drilled.swarf") with { Editing = function.Id, PreviewWith = second.Id });
        await store.Settle();
        Assert.False(Snapshot.Owes(Sketch(store.State.Graph)));
        Assert.Equal(-15, Stored(store.State.Graph, "left")!.Value.X, 6);
    }

    [Fact]
    public async Task Filled_with_no_store_both_halves_are_written_and_the_change_is_followed()
    {
        // The examples', the kept files' and the tests' way (Selectors.Filled): one evaluation pays what selectors are owed
        // and what sketches are, together.
        var filled = await Sel.Filled(Unfilled());
        Assert.False(Snapshot.Owes(Sketch(filled)));
        Assert.Equal(new Kerf.Geometry.Point2D(-30, -15), Stored(filled, "left"));
        var shorter = filled.Replace(filled.Nodes[0].WithArgument("length", Mm(30)));
        var results = await new Evaluator().Evaluate(shorter, TestContext.Current.CancellationToken);
        Assert.False(SaysNotRemembered(results[Sketch(filled).Id]));
        Assert.Equal(-5, ((VectorValue)((GroupValue)results[Inside(filled, "hole").Id]).Named["center"]).X, 6);
        // Filled again, nothing changes: it is owed nothing.
        Assert.Same(filled, await Sel.Filled(filled));
    }

    // ----- After the review (21 November 2026): the fill is said, once, where it happens; a copy takes its original's answer

    [Fact]
    public async Task A_fill_is_said_once_naming_the_sketch_and_never_on_the_node()
    {
        // The review's case: the kept file with the plate made 30 long in the file before anything worked it out. With
        // nothing stored there is no knowing it was drawn against the 60-long plate, so the one solve puts the hole at
        // (−25, −5), outside the plate, and that is what is remembered: the fill takes the drawing at its word, so it is
        // said, once, for the maker to look, and never as a warning on the node, which would outlast its truth.
        var graph = Unfilled();
        graph = graph.Replace(graph.Nodes[0].WithArgument("length", Mm(30)));
        var store = new PumpedStore();
        var said = new List<string>();
        store.Store.Noticed += said.Add;
        store.Dispatch(_ => Commands.Opened(graph, "sketch-with-model-edges.swarf"));
        await store.Settle();
        var s = store.State;
        Assert.Equal(-25, Centre(s).X, 6);
        var name = Telling.Name(s.Graph, Sketch(s.Graph).Id);
        Assert.Equal(AppStore.SnapshotsFilled([name]), Assert.Single(said));
        Assert.StartsWith($"{name} had model edges with no remembered place", said[0], StringComparison.Ordinal);
        // True in every case: the places are where the model put them when the sketch was first worked out, which needn't
        // be the model as it is by the time the answer arrives (an edit made meanwhile; the second review).
        Assert.Contains("where the model put them when it was first worked out", said[0], StringComparison.Ordinal);
        Assert.DoesNotContain("as it is", said[0], StringComparison.Ordinal);
        Assert.False(s.Dirty);
        Assert.False(SaysNotRemembered(s.ResultOf(Sketch(s.Graph).Id)));

        // Never said again for the same sketch, whatever is worked out after.
        store.Dispatch(state => Length(state, 60));
        await store.Settle();
        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.Single(said);
    }

    [Fact]
    public async Task A_copy_made_before_its_originals_fill_takes_the_originals_answer()
    {
        // The plate made 30 long and the sketch duplicated before the answer to the file as opened has arrived: the copy
        // is the same drawing of the same model edges (their selectors the same selectors), so, as a selector's copy does,
        // it takes its original's answer, from the 60-long plate's moment, and both holes are at x = −5. (Owed by its own
        // graph, the copy was stored at −25, outside the plate, in silence.)
        var store = Open(Unfilled());
        var sketch = Sketch(store.State.Graph).Id;
        store.Dispatch(s => Length(s, 30));
        store.Dispatch(s => Commands.Duplicate(s, Registry.Default, sketch));
        await store.Settle();
        var s = store.State;
        var sketches = s.Graph.Nodes.Where(n => n.Operation == Flow.Sketch).ToList();
        Assert.Equal(2, sketches.Count);
        foreach (var k in sketches)
        {
            Assert.False(Snapshot.Owes(k));
            var left = SketchNodes.NodesOf(k).Single(n => n.Name == "left");
            Assert.Equal(-30, ModelEdges.Projection.Stored(left)!.Points[0].X, 9);
            var hole = SketchNodes.NodesOf(k).Single(n => n.Name == "hole");
            Assert.Equal(-5, ((VectorValue)Assert.IsType<GroupValue>(s.ResultOf(hole.Id)).Named["center"]).X, 6);
        }

        Assert.Equal(0, store.Store.Queued);
    }

    [Theory]
    [InlineData("palette")]
    [InlineData("duplicate")]
    [InlineData("paste")]
    public async Task A_second_model_edge_comes_into_a_sketch_that_holds_model_edges(string how)
    {
        // Through the net under every edit (InStep): a model edge added from the palette, a model edge duplicated, or one
        // pasted into the sketch. The sketch's snapshot is brought up to date and the new edge laid over it; nothing is
        // refused for it, as a new edge with nothing held to it yet has nothing to be out of step with.
        var store = Open(Unfilled());
        await store.Settle();
        var front = Inside(store.State.Graph, "front");
        var refusals = new List<string>();
        store.Store.Refused += refusals.Add;
        var before = SketchNodes.NodesOf(Sketch(store.State.Graph)).Count(ModelEdges.Is);
        switch (how)
        {
            case "palette":
                store.Dispatch(s => Commands.AddNode(Commands.Select(s, front.Id), Registry.Default, ModelEdges.Operation));
                break;
            case "duplicate":
                store.Dispatch(s => Commands.Duplicate(s, Registry.Default, front.Id));
                break;
            default:
                store.Dispatch(s => Commands.Paste(Commands.Select(s, front.Id), Registry.Default, Clip.Of(s.Graph, front.Id)!).State);
                break;
        }

        await store.Settle();
        Assert.Empty(refusals);
        Assert.Equal(before + 1, SketchNodes.NodesOf(Sketch(store.State.Graph)).Count(ModelEdges.Is));
        Assert.Equal(-20, Centre(store.State).X, 6); // the sketch still where it was
    }
}
