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
        Assert.Contains("edge1 is an edge of plate", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.False(store.State.Sketching.Said.Problem);
        Assert.Equal(["edge1"], store.State.Sketching.Selected);

        await store.Settle();
        var line = Assert.IsType<GroupValue>(store.State.ResultOf(made.Id));
        Assert.Equal(-30, Assert.IsType<VectorValue>(line.Named["start"]).X, 9);
        Assert.DoesNotContain(store.State.ResultOf(sketch)!.Warnings, w => w.Code == BuiltIn.SelectionChanged);

        // The same edge again isn't made twice.
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        Assert.Single(SketchNodes.NodesOf(store.State.Graph[sketch]), ModelEdges.Is);
        Assert.Contains("already has that edge as a model edge: edge1", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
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
        Assert.True(SketchNodes.NodesOf(store.State.Graph[sketch]).Count(ModelEdges.Is) == 5, store.State.Sketching!.Said!.Text.ToString());
        var said = store.State.Sketching!.Said!.Text.ToString();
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
        Assert.Contains("4 model edges round the outside of that face", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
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
        Assert.DoesNotContain(store.State.ResultOf(sketch)!.Warnings, w => w.Code is ConstrainedSketches.SideChanged or ConstrainedSketches.NotFollowed or
            ConstrainedSketches.FollowFlipped or ConstrainedSketches.FollowJumped);
    }

    private static VectorValue Centre(AppState s, NodeId sketch, string circle) =>
        Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(Assert.IsType<SketchValue>(s.ResultOf(sketch)).Parts[circle]).Named["center"]);

    // A hole fixed where it was drawn, and held 10 mm from the plate's left edge: on the 60 plate both hold, at (−20, −10).
    // The plate made 140 long, outside sketch mode: the edge moves to −70 and the two can't both hold, so the sketch doesn't
    // solve against the model as it now is. Back in sketch mode, with the circle tool.
    private static async Task<(PumpedStore Store, Node Plate, NodeId Sketch, Node Hole)> NotSolvingOnAGrownPlate()
    {
        var (store, plate, sketch) = await OnThePlate();
        var part = PartOf(store.State, plate.Id);
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        await store.Settle();
        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(SketchNodes.Add(s.Graph[sketch],
            ["circle h1 (-20, -10) 3", "fix h1.center", "distance h1.center edge1 = 10 mm", "radius h1 = 3 mm"]).Sketch!)));
        store.Dispatch(SketchCommands.Exit);
        await store.Settle();
        Assert.IsType<SketchValue>(store.State.ResultOf(sketch));
        store.Dispatch(s => Commands.SetArgument(s, plate.Id, "length", Mm(140)));
        await store.Settle();
        Assert.IsType<ErrorValue>(store.State.ResultOf(sketch));
        store.Dispatch(s => SketchCommands.Tool(SketchCommands.Enter(s, sketch), SketchTool.Circle));
        return (store, plate, sketch, SketchNodes.NodesOf(store.State.Graph[sketch]).Single(n => n.Name == "h1"));
    }

    private static Node EdgeOf(AppState s, NodeId sketch) => SketchNodes.NodesOf(s.Graph[sketch]).Single(ModelEdges.Is);

    [Fact]
    public async Task A_maker_is_never_stuck_in_a_sketch_that_doesnt_solve_against_the_model_as_it_now_is()
    {
        // The directing session's "never stuck": drawing, adding from the palette, typing a point in the inspector and taking
        // something away each go through, each storing the drawing as stored with the model edge where it now is (−70), the
        // moment the maker is shown; the sketch's own error stays until it is put right.
        var (store, _, sketch, hole) = await NotSolvingOnAGrownPlate();
        string? refused = null;
        store.Store.Refused += said => refused = said;

        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(0, 0), 0.5, snapping: false, adding: false));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(3, 0), 0.5, snapping: false, adding: false));
        Assert.Contains(SketchNodes.NodesOf(store.State.Graph[sketch]), n => n.Name == "circle1");
        Assert.False(store.State.Sketching!.Said?.Problem == true, store.State.Sketching.Said?.Text.ToString());
        Assert.Equal(-70, ModelEdges.Projection.Stored(EdgeOf(store.State, sketch))!.Points[0].X, 9);
        // The first hole as it was stored: the sketch doesn't solve, so there is no other place to store it.
        Assert.Equal(new VectorValue(-20, -10, 0), Assert.IsType<Literal>(SketchNodes.NodesOf(store.State.Graph[sketch]).Single(n => n.Name == "h1").Arguments["center"]).Value);

        store.Dispatch(s => Commands.AddInto(s, Registry, "geometry.circle", sketch, SketchNodes.Nodes));
        Assert.Equal(3, SketchNodes.NodesOf(store.State.Graph[sketch]).Count(n => n.Operation == "geometry.circle"));
        // Given its centre in the inspector, as a new node waits to be.
        var palette = store.State.Selected!.Value;
        store.Dispatch(s => Commands.SetArgument(s, palette, "center", new Literal(new VectorValue(10, 10, 0))));
        Assert.Equal(new VectorValue(10, 10, 0), Assert.IsType<Literal>(store.State.Graph.Find(palette)!.Node.Arguments["center"]).Value);

        var drawn = SketchNodes.NodesOf(store.State.Graph[sketch]).Single(n => n.Name == "circle1");
        store.Dispatch(s => Commands.DeleteNode(s, drawn.Id, Registry));
        Assert.DoesNotContain(SketchNodes.NodesOf(store.State.Graph[sketch]), n => n.Name == "circle1");
        Assert.Null(refused);
        await store.Settle();
        Assert.IsType<ErrorValue>(store.State.ResultOf(sketch)); // the hole still fixed at −20 and held 10 from −70

        // The point typed in the inspector goes through too, and puts it right: fixed where it now is, (−60, −10), it is
        // 10 mm from the edge at −70, and the sketch solves.
        var before = store.State.Graph;
        store.Dispatch(s => Commands.SetArgument(s, hole.Id, "center", new Literal(new VectorValue(-60, -10, 0))));
        Assert.NotSame(before, store.State.Graph);
        Assert.Null(refused);
        await store.Settle();
        Assert.True(store.State.ResultOf(sketch) is SketchValue, (store.State.ResultOf(sketch) as ErrorValue)?.Message);
    }

    [Fact]
    public async Task The_edit_that_solves_a_sketch_afresh_against_the_model_as_it_now_is_says_so_once()
    {
        // The review's case: the hole fixed at (−20, −10) and held 10 mm from the left edge, the plate made 140, so the sketch
        // doesn't follow its edge there and has no answer. The maker draws a circle c at (−60, 10): it goes through (never
        // stuck), storing the drawing as it was beside the edge where it now is, and from there the sketch is solved in one go
        // from a drawing made against another model. That edit says so; the next says nothing more of it.
        var (store, _, sketch, _) = await NotSolvingOnAGrownPlate();
        var error = Assert.IsType<ErrorValue>(store.State.ResultOf(sketch));
        Assert.Equal(ConstrainedSketches.NotFollowed, error.Code);
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(-60, 10), 0.5, snapping: false, adding: false));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(-57, 10), 0.5, snapping: false, adding: false));
        Assert.Contains(SketchNodes.NodesOf(store.State.Graph[sketch]), n => n.Operation == "geometry.circle" && n.Name != "h1");
        var told = Assert.IsType<Told>(store.State.Told);
        Assert.Equal([sketch], told.Afresh);
        var said = Telling.Text(store.State.Graph, Registry, told);
        Assert.Equal("holes has been solved afresh against the model as it now is, in one go, from a drawing made against the model as it was: its model edges " +
                     "had moved since it was last drawn, and it couldn't follow them there. What is held to a model edge may have landed on another side of it: look.", said);

        // Drawn again, the second circle is added, and nothing is stored afresh: the snapshot is of the model as it now is
        // already.
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(-50, 10), 0.5, snapping: false, adding: false));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(-48, 10), 0.5, snapping: false, adding: false));
        Assert.Equal(2, SketchNodes.NodesOf(store.State.Graph[sketch]).Count(n => n.Operation == "geometry.circle" && n.Name != "h1"));
        Assert.False(store.State.Sketching!.Said?.Problem == true, store.State.Sketching.Said?.Text.ToString());
        Assert.True(store.State.Told is null || store.State.Told.Afresh.Count == 0 || ReferenceEquals(store.State.Told, told));
    }

    [Fact]
    public void A_told_with_nothing_kept_by_number_is_inherited_as_the_very_same_object()
    {
        // An edit that says nothing of its own leaves what the last said; where there is no kept-by-number sentence to take
        // away, it is the same object, so a Told whose sketch was solved afresh doesn't look new to an assistant comparing by
        // reference, and isn't said again.
        var told = new Told { Afresh = [NodeId.New()] };
        Assert.Same(told, told.Inherited);
    }

    [Fact]
    public async Task A_press_that_cant_drag_in_a_sketch_that_doesnt_solve_says_why_when_let_go()
    {
        // The sketch has no answer, so nothing can be dragged (Kerf drags from an answer): a press on the hole is a grab that
        // moves nothing, and letting it go having moved says why and what to do, never nothing at all.
        var (store, _, _, _) = await NotSolvingOnAGrownPlate();
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Select));
        // Pressed on the hole's centre where the view shows it (where Kerf's solve stopped, drawn as failed).
        var at = Assert.IsType<SketchView>(SketchView.Of(store.State, store.State.Sketching!.Node)).Solution.Position("h1.center");
        var grab = Assert.IsType<SketchGrab>(SketchCommands.Grab(store.State, at, 0.5));
        Assert.Equal(SketchCommands.NotDragged, grab.Refused);
        var to = new Kerf.Geometry.Point2D(at.X + 10, at.Y);
        var dragged = SketchCommands.DragTo(grab, to);
        Assert.Same(grab, dragged);
        var before = store.State.Graph;
        store.Dispatch(s => SketchCommands.Drop(s, dragged, to, 0.5));
        Assert.Same(before, store.State.Graph);
        Assert.Equal(SketchCommands.NotDragged, store.State.Sketching!.Said!.Text);
        Assert.True(store.State.Sketching.Said.Problem);
        Assert.StartsWith("Nothing was dragged: the sketch doesn't solve as it now is", SketchCommands.NotDragged, StringComparison.Ordinal);
        // It points where the sketch's error points: an edit that solves it afresh, drawing, typing a value, adding or deleting.
        Assert.Contains("solves it afresh against the model as it now is", SketchCommands.NotDragged, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sketch_that_cant_follow_is_shown_failed_in_sketch_mode_with_its_own_words_and_nothing_throws()
    {
        // The view's solve and the snapshot follow the sketch as the evaluation does (one follow, shared): neither throws on
        // a sketch whose following stops, and the view says why in following's words.
        var (store, _, sketch, _) = await NotSolvingOnAGrownPlate();
        var view = Assert.IsType<SketchView>(SketchView.Of(store.State, sketch));
        Assert.True(view.Failed);
        Assert.NotNull(SketchCommands.Snapshot(store.State, sketch));
        Assert.Contains("The sketch couldn't follow its model edges to where they now are", view.State, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_circle_drawn_at_once_after_the_first_is_not_refused_while_the_model_is_worked_out()
    {
        // The third review: after one circle, the next was refused, "the model is still being worked out", constantly on a
        // heavy model. Its own edit starts the model being worked out again, but nothing above the sketch has changed, so
        // where its model edges are is still known. Here the evaluation is held between the two: nothing is pumped.
        var (store, plate, sketch) = await OnThePlate();
        var part = PartOf(store.State, plate.Id);
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        await store.Settle();
        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(SketchNodes.Add(s.Graph[sketch],
            ["circle h1 (-20, -10) 3", "distance h1.center edge1 = 10 mm", "vdistance origin h1.center = 10 mm", "radius h1 = 3 mm"]).Sketch!)));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Circle));

        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(0, 0), 0.5, snapping: false, adding: false));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(3, 0), 0.5, snapping: false, adding: false));
        Assert.True(store.State.Evaluating);
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(10, 0), 0.5, snapping: false, adding: false));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(13, 0), 0.5, snapping: false, adding: false));
        Assert.True(store.State.Sketching!.Said?.Problem != true, store.State.Sketching.Said?.Text.ToString());
        Assert.Equal(3, SketchNodes.NodesOf(store.State.Graph[sketch]).Count(n => n.Operation == "geometry.circle"));
        Assert.Equal(-30, ModelEdges.Projection.Stored(EdgeOf(store.State, sketch))!.Points[0].X, 9);
    }

    [Fact]
    public async Task What_is_still_refused_is_said_where_the_maker_sees_it()
    {
        // With the maker never stuck, these are left. 1. A position written while the model above the sketch is still being
        // worked out after a change there: where its model edges are isn't known, so nothing is stored beside them, and the
        // bar says why; so does an edit from the graph, which the net under every edit refuses, said by the app.
        var (store, plate, sketch) = await OnThePlate();
        var part = PartOf(store.State, plate.Id);
        store.Dispatch(s => SketchCommands.PickModelEdge(s, plate.Id, part, ElementKind.Edge, LeftTop(part)));
        await store.Settle();
        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(SketchNodes.Add(s.Graph[sketch],
            ["circle h1 (-20, -10) 3", "distance h1.center edge1 = 10 mm", "vdistance origin h1.center = 10 mm", "radius h1 = 3 mm"]).Sketch!)));
        await store.Settle();
        string? refused = null;
        store.Store.Refused += said => refused = said;

        store.Dispatch(s => Commands.SetArgument(s, plate.Id, "length", Mm(140))); // and not worked out yet
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Circle));
        var before = store.State.Graph;
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(0, 0), 0.5, snapping: false, adding: false));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(3, 0), 0.5, snapping: false, adding: false));
        Assert.Same(before, store.State.Graph);
        Assert.Equal(SketchCommands.StillWorkedOut, store.State.Sketching!.Said!.Text);
        Assert.True(store.State.Sketching.Said.Problem);

        var hole = SketchNodes.NodesOf(store.State.Graph[sketch]).Single(n => n.Name == "h1");
        store.Dispatch(s => Commands.Duplicate(s, Registry, hole.Id));
        Assert.Same(before, store.State.Graph);
        Assert.Equal(SketchCommands.StillWorkedOut, refused);

        // Worked out, the same go through.
        await store.Settle();
        refused = null;
        store.Dispatch(s => Commands.Duplicate(s, Registry, hole.Id));
        Assert.NotSame(before, store.State.Graph);
        Assert.Null(refused);

        // 2. A model edge's stored place typed: it is Swarf's, kept with the drawing.
        var edge = EdgeOf(store.State, sketch);
        before = store.State.Graph;
        store.Dispatch(s => Commands.SetArgument(s, edge.Id, "start", new Literal(new VectorValue(0, 0, 0))));
        Assert.Same(before, store.State.Graph);
        Assert.Contains("isn't typed", refused, StringComparison.Ordinal);

        // 3. A sketch gone from the graph.
        Assert.Equal("Nothing was changed: that sketch is no longer in the graph.", SketchCommands.Redrawn(store.State, NodeId.New(), (k, _) => k).Problem);
    }

    [Fact]
    public async Task A_model_edge_added_where_there_is_nothing_above_the_sketch_is_refused_saying_why()
    {
        // 4. A model edge is of a shape before the sketch: with none, nothing is added, and why is said.
        var sketch = Node.Create(Flow.Sketch, 1).WithBlocks(Block.Of(SketchNodes.Nodes)).WithName("alone");
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "alone.swarf"));
        string? refused = null;
        store.Store.Refused += said => refused = said;
        var before = store.State.Graph;
        store.Dispatch(s => Commands.AddInto(s, Registry, ModelEdges.Operation, sketch.Id, SketchNodes.Nodes));
        Assert.Same(before, store.State.Graph);
        Assert.StartsWith("No model edge was added: a model edge is an edge of a shape made before the sketch", refused, StringComparison.Ordinal);
        await store.Settle();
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
