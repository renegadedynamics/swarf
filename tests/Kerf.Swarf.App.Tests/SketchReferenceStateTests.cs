using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A sketch's references to the model's edges (D11 of docs/format-4.md, work item F11b) as the app works with them: the
/// model shown behind the sketch in sketch mode, a click with Reference making one, drawing tools snapping to it, the
/// view's marks, and every edit that walks references reaching the selector inside it.
/// </summary>
public sealed class SketchReferenceStateTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // A 60 × 40 × 10 plate standing on the bed, and an empty sketch on its top face, in sketch mode, the model worked out.
    private static async Task<(PumpedStore Store, Node Plate, NodeId Sketch)> OnThePlate()
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(10))).WithName("plate");
        var sketch = Node.Create(Flow.Sketch, 1, ("plane", Sel.Faces(new NodeReference(plate.Id), ".GroupBy(Axis.Z).Last()")))
            .WithBlocks(Block.Of(SketchNodes.Nodes)).WithName("holes");
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(plate, sketch), "plate.swarf"));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Tool(SketchCommands.Enter(s, sketch.Id), SketchTool.Reference));
        return (store, plate, sketch.Id);
    }

    private static Part PartOf(AppState s, NodeId id) => Assert.IsType<PartValue>(s.ResultOf(id)).Part;

    // The index of the plate's edge along Y at x = −30, z = 10: its left top edge, as the view numbers it.
    private static int LeftTop(Part part) =>
        Enumerable.Range(0, part.Edges().Count).Single(i => part.Edges()[i].Center() is { X: < -29.9, Z: > 9.9 } c && Math.Abs(c.Y) < 1e-6);

    [Fact]
    public async Task In_sketch_mode_the_model_is_shown_behind_the_sketch_and_can_be_hidden()
    {
        var (store, plate, sketch) = await OnThePlate();
        var shown = Shown.For(store.State)!;
        Assert.Equal(sketch, shown.Node);
        var behind = Assert.Single(shown.Others);
        Assert.Equal(plate.Id, behind.Node);
        Assert.EndsWith(SketchCommands.BehindSuffix, behind.Id, StringComparison.Ordinal);

        store.Dispatch(s => Commands.View(s, v => v with { ModelBehindSketch = false }));
        Assert.Empty(Shown.For(store.State)!.Others);

        // Out of sketch mode, the sketch alone, as before.
        store.Dispatch(s => Commands.View(s, v => v with { ModelBehindSketch = true }));
        store.Dispatch(SketchCommands.Exit);
        store.Dispatch(s => Commands.Select(s, sketch));
        Assert.Empty(Shown.For(store.State)!.Others);
    }

    [Fact]
    public async Task A_click_on_an_edge_with_Reference_refers_to_it_and_says_so()
    {
        var (store, plate, sketch) = await OnThePlate();
        var part = PartOf(store.State, plate.Id);
        store.Dispatch(s => SketchCommands.Refer(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        var reference = Assert.Single(SketchNodes.NodesOf(store.State.Graph[sketch]), SketchReferences.Is);
        Assert.Equal("ref1", reference.Name);
        var edge = Sel.In(reference, SketchReferences.Of);
        Assert.Equal(new NodeReference(plate.Id), edge.Of);
        Assert.NotNull(edge.Expect); // a pick knows what it selects, and remembers it at once (D6)
        Assert.Contains("ref1 refers to an edge of plate", store.State.Sketching!.Said!.Text, StringComparison.Ordinal);
        Assert.Equal(["ref1"], store.State.Sketching.Selected);

        await store.Settle();
        var line = Assert.IsType<GroupValue>(store.State.ResultOf(reference.Id));
        Assert.Equal(-30, Assert.IsType<VectorValue>(line.Named["start"]).X, 9);
        Assert.DoesNotContain(store.State.ResultOf(sketch)!.Warnings, w => w.Code == BuiltIn.SelectionChanged);

        // The same edge again isn't referred to twice.
        store.Dispatch(s => SketchCommands.Refer(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        Assert.Single(SketchNodes.NodesOf(store.State.Graph[sketch]), SketchReferences.Is);
        Assert.Contains("already refers to that edge: ref1", store.State.Sketching!.Said!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_click_on_a_face_refers_to_each_edge_round_it_that_the_sketch_can_hold()
    {
        var (store, plate, sketch) = await OnThePlate();
        var part = PartOf(store.State, plate.Id);
        int Face(Func<Kerf.Geometry.Point3D, bool> at) => Enumerable.Range(0, part.Faces().Count).Single(i => at(part.Faces()[i].Center()));

        // The top face: its four edges.
        store.Dispatch(s => SketchCommands.Refer(s, plate.Id, part, ElementKind.Face, Face(c => c.Z > 9.9)));
        Assert.Equal(4, SketchNodes.NodesOf(store.State.Graph[sketch]).Count(SketchReferences.Is));

        // The front face: its two upright edges run straight towards the top's plane, so are left out, said; of the two
        // along X, the top one is referred to already (ref?), and the bottom one is new.
        store.Dispatch(s => SketchCommands.Refer(s, plate.Id, part, ElementKind.Face, Face(c => c.Y < -19.9)));
        Assert.True(SketchNodes.NodesOf(store.State.Graph[sketch]).Count(SketchReferences.Is) == 5, store.State.Sketching!.Said!.Text);
        var said = store.State.Sketching!.Said!.Text;
        Assert.Contains("2 edges the sketch can't hold left out", said, StringComparison.Ordinal);
        Assert.Contains("only a point", said, StringComparison.Ordinal);
        Assert.Contains("Already referred to", said, StringComparison.Ordinal);
        await store.Settle();
        Assert.IsType<SketchValue>(store.State.ResultOf(sketch)) ;
    }

    [Fact]
    public async Task A_circle_drawn_at_the_plates_corner_is_held_to_the_corner_and_follows_it()
    {
        // The newcomer's case: a circle whose centre is clicked on the plate's corner, where two references meet, is joined
        // to it (Coincident), so when the plate grows the circle stays at the corner.
        var (store, plate, sketch) = await OnThePlate();
        var part = PartOf(store.State, plate.Id);
        store.Dispatch(s => SketchCommands.Refer(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Circle));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(-30.1, -20.1), 0.5, snapping: true, adding: false));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(-27, -20), 0.5, snapping: false, adding: false));
        var text = SketchNodes.Text(store.State.Graph[sketch]).Text;
        Assert.Contains("coincident", text, StringComparison.Ordinal);
        Assert.Contains("ref1.", text, StringComparison.Ordinal);
        await store.Settle();
        var centre = Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(Assert.IsType<SketchValue>(store.State.ResultOf(sketch)).Parts["circle1"]).Named["center"]);
        Assert.Equal(-30, centre.X, 6);
        Assert.Equal(-20, centre.Y, 6);

        store.Dispatch(s => Commands.SetArgument(Commands.SetArgument(s, plate.Id, "length", Mm(100)), plate.Id, "width", Mm(80)));
        await store.Settle();
        centre = Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(Assert.IsType<SketchValue>(store.State.ResultOf(sketch)).Parts["circle1"]).Named["center"]);
        Assert.Equal(-50, centre.X, 6);
        Assert.Equal(-40, centre.Y, 6);
    }

    [Fact]
    public async Task A_reference_is_drawn_as_what_it_is_and_offers_no_construction()
    {
        var (store, plate, sketch) = await OnThePlate();
        store.Dispatch(s => SketchCommands.Refer(s, plate.Id, PartOf(s, plate.Id), ElementKind.Edge, LeftTop(PartOf(s, plate.Id))));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Select));
        var view = SketchView.Of(store.State with { Sketching = store.State.Sketching! with { Selected = [] } }, sketch)!;
        Assert.Equal(SketchReferences.Kind, Assert.Single(view.Entities).Kind);
        Assert.Contains(view.Lines, l => l.Kind == SketchMark.Reference);
        Assert.DoesNotContain(SketchCommands.Offers(store.State with { Sketching = store.State.Sketching! with { Selected = ["ref1"] } }), o => o.Id == "construction");
    }

    [Fact]
    public async Task A_step_added_before_the_sketch_takes_the_plates_place_in_its_references_and_a_delete_leaves_them_missing()
    {
        var (store, plate, sketch) = await OnThePlate();
        store.Dispatch(s => SketchCommands.Refer(s, plate.Id, PartOf(s, plate.Id), ElementKind.Edge, LeftTop(PartOf(s, plate.Id))));
        store.Dispatch(SketchCommands.Exit);
        var reference = SketchNodes.NodesOf(store.State.Graph[sketch]).Single(SketchReferences.Is).Id;

        // D2 rule 3: a Move after the plate takes its place for everything below, the reference's selector too.
        store.Dispatch(s => Commands.AddNode(s with { Selected = plate.Id }, Registry, "op.move"));
        var moved = store.State.Selected!.Value;
        Assert.Equal(new NodeReference(moved), Sel.In(store.State.Graph.Find(reference)!.Node, SketchReferences.Of).Of);
        Assert.Contains(sketch, new Dependencies(store.State.Graph).UsedBy(moved));

        // Deleting what it selects of leaves a missing input, saying what it was, its rule and memory kept (D2, D4).
        store.Dispatch(s => Commands.DeleteNode(s, moved, Registry));
        store.Dispatch(s => Commands.DeleteNode(s, plate.Id, Registry));
        var edge = Sel.In(store.State.Graph.Find(reference)!.Node, SketchReferences.Of);
        Assert.IsType<Missing>(edge.Of);
        Assert.NotNull(edge.Steps);
        await store.Settle();
        // The sketch's plane was the plate's face too: the sketch says what went, and its nodes, the reference among them, wait on it.
        Assert.Equal("swarf.missing-input", Assert.IsType<ErrorValue>(store.State.ResultOf(sketch)).Code);
        Assert.True(Assert.IsType<ErrorValue>(store.State.ResultOf(reference)).IsNotRun);
    }

    [Fact]
    public async Task A_reference_added_as_a_node_selects_of_the_solid_before_the_sketch_and_says_no_edge_is_chosen()
    {
        // From the palette or an assistant's add, into the sketch: its edge a selector of the plate with no rule (D7),
        // which says so, until one is picked or a rule chosen.
        var (store, plate, sketch) = await OnThePlate();
        store.Dispatch(SketchCommands.Exit);
        store.Dispatch(s => Commands.Select(s, sketch));
        store.Dispatch(s => Commands.AddInto(s, Registry, SketchReferences.Operation, sketch, SketchNodes.Nodes));
        var added = store.State.Graph.Find(store.State.Selected!.Value)!.Node;
        Assert.True(SketchReferences.Is(added));
        var edge = Sel.In(added, SketchReferences.Of);
        Assert.Equal(new NodeReference(plate.Id), edge.Of);
        Assert.Null(edge.Steps);
        await store.Settle();
        Assert.Equal(SketchReferences.NoEdge, Assert.IsType<ErrorValue>(store.State.ResultOf(added.Id)).Code);
    }

    [Fact]
    public async Task A_copy_of_the_sketch_refers_to_the_same_edges_remembering_them()
    {
        var (store, plate, sketch) = await OnThePlate();
        store.Dispatch(s => SketchCommands.Refer(s, plate.Id, PartOf(s, plate.Id), ElementKind.Edge, LeftTop(PartOf(s, plate.Id))));
        store.Dispatch(SketchCommands.Exit);
        var original = Sel.In(SketchNodes.NodesOf(store.State.Graph[sketch]).Single(SketchReferences.Is), SketchReferences.Of);
        store.Dispatch(s => Commands.Duplicate(s, Registry, sketch));
        var copy = store.State.Graph[store.State.Selected!.Value];
        var copied = Sel.In(SketchNodes.NodesOf(copy).Single(SketchReferences.Is), SketchReferences.Of);
        Assert.Equal(original.Of, copied.Of);
        Assert.Equal(original.Expect, copied.Expect);
        Assert.NotEqual(SketchNodes.NodesOf(store.State.Graph[sketch]).Single(SketchReferences.Is).Id, SketchNodes.NodesOf(copy).Single(SketchReferences.Is).Id);
    }
}
