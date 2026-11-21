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
/// A sketch's model edges (D11 of docs/format-4.md, work item F11b) as the app works with them: the model shown behind
/// the sketch in sketch mode, a click with Model edge making one, drawing tools snapping to it, the view's marks, the
/// problems list, and every edit that walks references reaching the selector inside it.
/// </summary>
public sealed class ModelEdgeStateTests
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
        store.Dispatch(s => SketchCommands.Tool(SketchCommands.Enter(s, sketch.Id), SketchTool.ModelEdge));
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
    public async Task A_click_on_an_edge_with_Model_edge_makes_a_model_edge_of_it_and_says_so()
    {
        var (store, plate, sketch) = await OnThePlate();
        var part = PartOf(store.State, plate.Id);
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        var made = Assert.Single(SketchNodes.NodesOf(store.State.Graph[sketch]), ModelEdges.Is);
        Assert.Equal("edge1", made.Name);
        var edge = Sel.In(made, ModelEdges.Of);
        Assert.Equal(new NodeReference(plate.Id), edge.Of);
        Assert.NotNull(edge.Expect); // a pick knows what it selects, and remembers it at once (D6)
        Assert.Contains("edge1 is an edge of plate", store.State.Sketching!.Said!.Text, StringComparison.Ordinal);
        Assert.False(store.State.Sketching.Said.Problem);
        Assert.Equal(["edge1"], store.State.Sketching.Selected);

        await store.Settle();
        var line = Assert.IsType<GroupValue>(store.State.ResultOf(made.Id));
        Assert.Equal(-30, Assert.IsType<VectorValue>(line.Named["start"]).X, 9);
        Assert.DoesNotContain(store.State.ResultOf(sketch)!.Warnings, w => w.Code == BuiltIn.SelectionChanged);

        // The same edge again isn't made twice.
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        Assert.Single(SketchNodes.NodesOf(store.State.Graph[sketch]), ModelEdges.Is);
        Assert.Contains("already has that edge as a model edge: edge1", store.State.Sketching!.Said!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_click_on_a_face_makes_a_model_edge_of_each_edge_round_it_that_the_sketch_can_hold()
    {
        var (store, plate, sketch) = await OnThePlate();
        var part = PartOf(store.State, plate.Id);
        int Face(Func<Kerf.Geometry.Point3D, bool> at) => Enumerable.Range(0, part.Faces().Count).Single(i => at(part.Faces()[i].Center()));

        // The top face: its four edges.
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, part, ElementKind.Face, Face(c => c.Z > 9.9)));
        Assert.Equal(4, SketchNodes.NodesOf(store.State.Graph[sketch]).Count(ModelEdges.Is));

        // The front face: its two upright edges run straight towards the top's plane, so are left out, said; of the two
        // along X, the top one is a model edge already, and the bottom one is new.
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, part, ElementKind.Face, Face(c => c.Y < -19.9)));
        Assert.True(SketchNodes.NodesOf(store.State.Graph[sketch]).Count(ModelEdges.Is) == 5, store.State.Sketching!.Said!.Text);
        var said = store.State.Sketching!.Said!.Text;
        Assert.Contains("2 edges the sketch can't hold left out", said, StringComparison.Ordinal);
        Assert.Contains("only a point", said, StringComparison.Ordinal);
        Assert.Contains("Already model edges", said, StringComparison.Ordinal);
        await store.Settle();
        Assert.IsType<SketchValue>(store.State.ResultOf(sketch)) ;
    }

    [Fact]
    public async Task A_circle_drawn_at_the_plates_corner_is_held_to_the_corner_and_follows_it()
    {
        // The newcomer's case: a circle whose centre is clicked on the plate's corner, the start of the model edge along
        // its left side (its end with the smaller y, the edge being upright on the top face), is joined to it (Coincident),
        // so when the plate grows the circle stays at the corner. The edit stores where the model edge was, as it stores
        // where the circle was drawn, so the sketch can follow it.
        var (store, plate, sketch) = await OnThePlate();
        var part = PartOf(store.State, plate.Id);
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Circle));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(-30.1, -20.1), 0.5, snapping: true, adding: false));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(-27, -20), 0.5, snapping: false, adding: false));
        var text = SketchNodes.Text(store.State.Graph[sketch]).Text;
        Assert.Contains("coincident", text, StringComparison.Ordinal);
        Assert.Contains("edge1.start", text, StringComparison.Ordinal);
        var stored = ModelEdges.Projection.Stored(SketchNodes.NodesOf(store.State.Graph[sketch]).Single(ModelEdges.Is));
        Assert.Equal((-30, -20, -30, 20), (stored!.Points[0].X, stored.Points[0].Y, stored.Points[1].X, stored.Points[1].Y));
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
    public async Task A_model_edge_is_drawn_as_what_it_is_and_offers_no_construction()
    {
        var (store, plate, sketch) = await OnThePlate();
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, PartOf(s, plate.Id), ElementKind.Edge, LeftTop(PartOf(s, plate.Id))));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Select));
        var view = SketchView.Of(store.State with { Sketching = store.State.Sketching! with { Selected = [] } }, sketch)!;
        Assert.Equal(ModelEdges.Kind, Assert.Single(view.Entities).Kind);
        Assert.Contains(view.Lines, l => l.Kind == SketchMark.ModelEdge);
        Assert.DoesNotContain(SketchCommands.Offers(store.State with { Sketching = store.State.Sketching! with { Selected = ["edge1"] } }), o => o.Id == "construction");
    }

    [Fact]
    public async Task A_step_added_before_the_sketch_takes_the_plates_place_in_its_model_edges_and_a_delete_leaves_them_missing()
    {
        var (store, plate, sketch) = await OnThePlate();
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, PartOf(s, plate.Id), ElementKind.Edge, LeftTop(PartOf(s, plate.Id))));
        store.Dispatch(SketchCommands.Exit);
        var modelEdge = SketchNodes.NodesOf(store.State.Graph[sketch]).Single(ModelEdges.Is).Id;

        // D2 rule 3: a Move after the plate takes its place for everything below, the model edge's selector too.
        store.Dispatch(s => Commands.AddNode(s with { Selected = plate.Id }, Registry, "op.move"));
        var moved = store.State.Selected!.Value;
        Assert.Equal(new NodeReference(moved), Sel.In(store.State.Graph.Find(modelEdge)!.Node, ModelEdges.Of).Of);
        Assert.Contains(sketch, new Dependencies(store.State.Graph).UsedBy(moved));

        // Deleting what it selects of leaves a missing input, saying what it was, its rule and memory kept (D2, D4).
        store.Dispatch(s => Commands.DeleteNode(s, moved, Registry));
        store.Dispatch(s => Commands.DeleteNode(s, plate.Id, Registry));
        var edge = Sel.In(store.State.Graph.Find(modelEdge)!.Node, ModelEdges.Of);
        Assert.IsType<Missing>(edge.Of);
        Assert.NotNull(edge.Steps);
        await store.Settle();
        // The sketch's plane was the plate's face too: the sketch says what went, and its nodes, the model edge among them, wait on it.
        Assert.Equal("swarf.missing-input", Assert.IsType<ErrorValue>(store.State.ResultOf(sketch)).Code);
        Assert.True(Assert.IsType<ErrorValue>(store.State.ResultOf(modelEdge)).IsNotRun);
    }

    [Fact]
    public async Task A_model_edge_added_as_a_node_selects_of_the_solid_before_the_sketch_and_says_no_edge_is_chosen()
    {
        // From the palette or an assistant's add, into the sketch: its edge a selector of the plate with no rule (D7),
        // which says so, until one is picked or a rule chosen.
        var (store, plate, sketch) = await OnThePlate();
        store.Dispatch(SketchCommands.Exit);
        store.Dispatch(s => Commands.Select(s, sketch));
        store.Dispatch(s => Commands.AddInto(s, Registry, ModelEdges.Operation, sketch, SketchNodes.Nodes));
        var added = store.State.Graph.Find(store.State.Selected!.Value)!.Node;
        Assert.True(ModelEdges.Is(added));
        var edge = Sel.In(added, ModelEdges.Of);
        Assert.Equal(new NodeReference(plate.Id), edge.Of);
        Assert.Null(edge.Steps);
        await store.Settle();
        // Nothing is held to it yet, so it is a warning on it, carried by the sketch, and stops nothing.
        Assert.Contains(store.State.ResultOf(added.Id)!.Warnings, w => w.Code == ModelEdges.NoEdge);
        Assert.IsNotType<ErrorValue>(store.State.ResultOf(sketch));
    }

    [Fact]
    public async Task A_copy_of_the_sketch_has_the_same_model_edges_remembering_them()
    {
        var (store, plate, sketch) = await OnThePlate();
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, PartOf(s, plate.Id), ElementKind.Edge, LeftTop(PartOf(s, plate.Id))));
        store.Dispatch(SketchCommands.Exit);
        var original = Sel.In(SketchNodes.NodesOf(store.State.Graph[sketch]).Single(ModelEdges.Is), ModelEdges.Of);
        store.Dispatch(s => Commands.Duplicate(s, Registry, sketch));
        var copy = store.State.Graph[store.State.Selected!.Value];
        var copied = Sel.In(SketchNodes.NodesOf(copy).Single(ModelEdges.Is), ModelEdges.Of);
        Assert.Equal(original.Of, copied.Of);
        Assert.Equal(original.Expect, copied.Expect);
        Assert.NotEqual(SketchNodes.NodesOf(store.State.Graph[sketch]).Single(ModelEdges.Is).Id, SketchNodes.NodesOf(copy).Single(ModelEdges.Is).Id);
    }

    [Fact]
    public async Task A_click_on_a_face_takes_the_edges_round_its_outside_and_not_its_holes_rims()
    {
        // A plate with two holes through it: its top face has four outside edges and two rims. A click on it makes four
        // model edges; a rim is taken by clicking the rim.
        var plate = Node.Create("part.box", 1, ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(10))).WithName("blank");
        var bore = Node.Create("part.cylinder", 1, ("diameter", Mm(6)), ("height", Mm(40)), ("align", new Literal(new ChoiceValue("centre")))).WithName("bore");
        var two = Node.Create("op.move", 1, ("shape", new NodeReference(bore.Id)), ("by", Literals.Vector(-15, 0, 0))).WithName("two");
        var drilled = Node.Create("op.cut", 1, ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(bore.Id))).WithName("drilled");
        var again = Node.Create("op.cut", 1, ("target", new NodeReference(drilled.Id)), ("tool", new NodeReference(two.Id))).WithName("plate");
        var sketch = Node.Create(Flow.Sketch, 1, ("plane", Sel.Faces(new NodeReference(again.Id), ".GroupBy(Axis.Z).Last()")))
            .WithBlocks(Block.Of(SketchNodes.Nodes)).WithName("holes");
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(plate, bore, two, drilled, again, sketch), "plate.swarf"));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Tool(SketchCommands.Enter(s, sketch.Id), SketchTool.ModelEdge));
        var part = PartOf(store.State, again.Id);
        var top = Enumerable.Range(0, part.Faces().Count).Single(i => part.Faces()[i].Center().Z > 9.9);
        Assert.Equal(6, part.Faces()[top].Edges().Count);
        store.Dispatch(s => SketchCommands.PickModelEdge(s, again.Id, part, ElementKind.Face, top));
        Assert.Equal(4, SketchNodes.NodesOf(store.State.Graph[sketch.Id]).Count(ModelEdges.Is));
        Assert.Contains("4 model edges round the outside of that face", store.State.Sketching!.Said!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_click_with_Model_edge_on_nothing_of_the_model_says_what_to_click()
    {
        var (store, _, _) = await OnThePlate();
        store.Dispatch(SketchCommands.MissedModelEdge);
        Assert.Equal(SketchCommands.ModelEdgeMissed, store.State.Sketching!.Said!.Text);
        Assert.True(store.State.Sketching.Said.Problem);

        // A click on the plane, which isn't taken with Model edge, says the same.
        store.Dispatch(s => s with { Sketching = s.Sketching! with { Said = null } });
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(0, 0), 0.5, snapping: false, adding: false));
        Assert.Equal(SketchCommands.ModelEdgeMissed, store.State.Sketching!.Said!.Text);
    }

    [Fact]
    public async Task A_changed_selection_is_one_problem_at_the_model_edge_with_the_sketch_and_the_part_made_from_it_under_it()
    {
        // The model edge remembers the plate's left top edge, and its rule gives the left bottom one: another edge. The
        // problems list says it once, at the model edge, the sketch and the Extrude made from it folded under it (C24).
        var (store, plate, sketch) = await OnThePlate();
        var part = PartOf(store.State, plate.Id);
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        store.Dispatch(SketchCommands.Exit);
        var modelEdge = SketchNodes.NodesOf(store.State.Graph[sketch]).Single(ModelEdges.Is);
        var other = Sel.In(modelEdge, ModelEdges.Of);
        var bottom = new Selector(other.Selects, other.Of, Core.Selection.SelectorSteps.Parse(".ParallelTo(Axis.Y).GroupBy(Axis.Z).First().GroupBy(Axis.X).First()"), other.Expect);
        var drawn = SketchNodes.Add(SketchNodes.With(store.State.Graph[sketch], modelEdge.Id, n => n.WithArgument(ModelEdges.Of, bottom)),
            ["circle c (-20, 0) 3", "distance c.center edge1 = 10 mm", "horizontal c.center origin", "radius c = 3 mm"]).Sketch!;
        var peg = Node.Create("op.extrude", 1, ("profile", new NodeReference(sketch)), ("distance", Mm(4))).WithName("peg");
        store.Dispatch(s => Commands.Opened(Graph.Of(store.State.Graph[plate.Id], drawn, peg), "plate.swarf"));
        await store.Settle();
        var changed = Problems.Of(store.State).Items.Where(p => p.Code == BuiltIn.SelectionChanged).ToList();
        var one = Assert.Single(changed);
        Assert.Equal(modelEdge.Id, one.Node);
        Assert.Equal([sketch, peg.Id], one.Waiting);
        Assert.Equal("2 nodes made with it carry this", Problems.WaitingText(one));
        Assert.Contains(store.State.ResultOf(peg.Id)!.Warnings, w => w.Code == BuiltIn.SelectionChanged);
    }
    [Fact]
    public async Task A_hole_drawn_after_the_model_changed_outside_sketch_mode_lands_where_it_was_drawn()
    {
        // The second review's fault 3, by sketch mode. A hole 10 mm from the left top edge of the 60 mm plate, drawn at
        // (−20, −10), the edge stored at x = −30 beside it. The plate made 140 long outside sketch mode: the edge at −70 and
        // the hole at (−60, −10). In sketch mode a circle is drawn at (−60, 10), where the maker sees room for it, and held
        // 10 mm from the edge: the click's edit brings the drawing up to date with the edge first (the first hole stored at
        // −60, the edge at −70), so the circle lands at (−60, 10), not 10 mm outside the plate at (−80, 10).
        var (store, plate, sketch) = await OnThePlate();
        var part = PartOf(store.State, plate.Id);
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        await store.Settle();
        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(SketchNodes.Add(s.Graph[sketch],
            ["circle h1 (-20, -10) 3", "distance h1.center edge1 = 10 mm", "vdistance origin h1.center = 10 mm", "radius h1 = 3 mm"]).Sketch!)));
        store.Dispatch(SketchCommands.Exit);
        await store.Settle();
        Assert.Equal(-30, ModelEdges.Projection.Stored(SketchNodes.NodesOf(store.State.Graph[sketch]).Single(ModelEdges.Is))!.Points[0].X, 9);

        store.Dispatch(s => Commands.SetArgument(s, plate.Id, "length", Mm(140)));
        await store.Settle();
        Assert.Equal(-60, Centre(store.State, sketch, "h1").X, 6);

        store.Dispatch(s => SketchCommands.Tool(SketchCommands.Enter(s, sketch), SketchTool.Circle));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(-60, 10), 0.5, snapping: false, adding: false));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(-57, 10), 0.5, snapping: false, adding: false));
        var drawn = SketchNodes.NodesOf(store.State.Graph[sketch]).Single(n => n.Operation == "geometry.circle" && n.Name != "h1");
        // The snapshot, of one moment: the first hole and the edge both where the plate of 140 puts them.
        var stored = SketchNodes.NodesOf(store.State.Graph[sketch]);
        Assert.Equal(-70, ModelEdges.Projection.Stored(stored.Single(ModelEdges.Is))!.Points[0].X, 9);
        Assert.Equal(new VectorValue(-60, -10, 0), Assert.IsType<Literal>(stored.Single(n => n.Name == "h1").Arguments["center"]).Value);

        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(SketchNodes.Add(s.Graph[sketch], [$"distance {drawn.Name}.center edge1 = 10 mm"]).Sketch!)));
        await store.Settle();
        var centre = Centre(store.State, sketch, drawn.Name!);
        Assert.Equal(-60, centre.X, 6);
        Assert.Equal(10, centre.Y, 6);
        Assert.DoesNotContain(store.State.ResultOf(sketch)!.Warnings, w => w.Code == ConstrainedSketches.SideChanged);
    }

    private static VectorValue Centre(AppState s, NodeId sketch, string circle) =>
        Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(Assert.IsType<SketchValue>(s.ResultOf(sketch)).Parts[circle]).Named["center"]);

    [Fact]
    public async Task A_point_typed_in_the_inspector_where_the_sketch_cant_be_brought_up_to_date_is_refused_saying_why()
    {
        // A hole fixed where it was drawn, and held 10 mm from the left edge: on the 60 plate both hold, at (−20, −10). The
        // plate made 140 long, the edge moves to −70 and the two can't both hold, so the sketch doesn't solve, and its drawing
        // can't be brought up to date with the edge: a position typed now would be stored beside where the edge was, so it
        // isn't, and why is said. A model edge's stored place isn't typed at all.
        var (store, plate, sketch) = await OnThePlate();
        var part = PartOf(store.State, plate.Id);
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        await store.Settle();
        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(SketchNodes.Add(s.Graph[sketch],
            ["circle h1 (-20, -10) 3", "fix h1.center", "distance h1.center edge1 = 10 mm", "radius h1 = 3 mm"]).Sketch!)));
        store.Dispatch(SketchCommands.Exit);
        await store.Settle();
        var nodes = SketchNodes.NodesOf(store.State.Graph[sketch]);
        var (hole, edge) = (nodes.Single(n => n.Name == "h1"), nodes.Single(ModelEdges.Is));
        Assert.Contains("isn't typed", SketchCommands.ArgumentRefused(store.State, edge.Id, "start", new Literal(new VectorValue(0, 0, 0))), StringComparison.Ordinal);
        Assert.Null(SketchCommands.ArgumentRefused(store.State, hole.Id, "radius", new Literal(new NumberValue(4, Dimension.Length))));

        store.Dispatch(s => Commands.SetArgument(s, plate.Id, "length", Mm(140)));
        await store.Settle();
        Assert.IsType<ErrorValue>(store.State.ResultOf(sketch));
        var refused = SketchCommands.ArgumentRefused(store.State, hole.Id, "center", new Literal(new VectorValue(-60, -10, 0)));
        Assert.NotNull(refused);
        Assert.Contains("doesn't solve against the model as it now is", refused, StringComparison.Ordinal);
        var before = store.State.Graph;
        store.Dispatch(s => Commands.SetArgument(s, hole.Id, "center", new Literal(new VectorValue(-60, -10, 0))));
        Assert.Same(before, store.State.Graph);

        // Taking the fix away writes no position, so it is made; then the sketch solves, and a position is taken, beside
        // the drawing brought up to date: the edge stored at −70.
        store.Dispatch(s => SketchCommands.Remove(s, sketch, "fix1"));
        await store.Settle();
        Assert.IsType<SketchValue>(store.State.ResultOf(sketch));
        store.Dispatch(s => Commands.SetArgument(s, hole.Id, "center", new Literal(new VectorValue(-55, -10, 0))));
        Assert.Equal(-70, ModelEdges.Projection.Stored(SketchNodes.NodesOf(store.State.Graph[sketch]).Single(ModelEdges.Is))!.Points[0].X, 9);
    }
    [Fact]
    public async Task Geometry_put_into_a_sketch_from_the_graph_has_the_drawing_brought_up_to_date_under_it()
    {
        // Any other way into a sketch than sketch mode or the tools (a copy of a node in it, a node from the palette): the
        // edit is laid over the drawing brought up to date, so the drawing and its model edge are still of one moment. The
        // hole drawn on the 60 plate, the plate made 140: a copy of the hole made in the graph leaves the hole and the
        // edge stored where the 140 plate puts them, (−60, −10) and −70.
        var (store, plate, sketch) = await OnThePlate();
        var part = PartOf(store.State, plate.Id);
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        await store.Settle();
        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(SketchNodes.Add(s.Graph[sketch],
            ["circle h1 (-20, -10) 3", "distance h1.center edge1 = 10 mm", "vdistance origin h1.center = 10 mm", "radius h1 = 3 mm"]).Sketch!)));
        store.Dispatch(SketchCommands.Exit);
        store.Dispatch(s => Commands.SetArgument(s, plate.Id, "length", Mm(140)));
        await store.Settle();

        var hole = SketchNodes.NodesOf(store.State.Graph[sketch]).Single(n => n.Name == "h1");
        store.Dispatch(s => Commands.Duplicate(s, Registry, hole.Id));
        var nodes = SketchNodes.NodesOf(store.State.Graph[sketch]);
        Assert.Equal(2, nodes.Count(n => n.Operation == "geometry.circle"));
        Assert.Equal(-70, ModelEdges.Projection.Stored(nodes.Single(ModelEdges.Is))!.Points[0].X, 9);
        Assert.Equal(new VectorValue(-60, -10, 0), Assert.IsType<Literal>(nodes.Single(n => n.Name == "h1").Arguments["center"]).Value);
    }
}
