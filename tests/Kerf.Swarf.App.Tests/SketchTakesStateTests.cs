using Kerf.Modeling;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a Sketch takes (D11 of docs/format-4.md, work item F11), as the app and the tools work with it: its origin, an
/// argument of its own that no walk of references counts, and a name nothing else in a sketch can have.
/// </summary>
public sealed class SketchTakesStateTests
{
    private static readonly Registry Registry = Registry.Default;

    [Fact]
    public void A_starter_held_to_its_origin_is_used_by_nothing_and_deleting_its_extrude_says_so()
    {
        // Every starter holds itself to its origin: that is no use of the sketch by itself.
        var s = Commands.AddStarter(AppState.Empty, Registry, "Rectangle");
        var sketch = s.Selected!.Value;
        Assert.Empty(new Dependencies(s.Graph).UsedBy(sketch));
        Assert.Contains(SketchNodes.NodesOf(s.Graph.Find(sketch)!.Node), n => n.Arguments.Values.Contains(SketchFrame.Origin));

        s = Commands.AddNode(s, Registry, "op.extrude");
        var extrude = s.Selected!.Value;
        s = Commands.AddNode(s, Registry, "part.box"); // so the sketch isn't left the graph's last node, its result
        var plan = Deleting.Plan(s.Graph, Registry, extrude)!;
        Assert.Equal([sketch], plan.Told.Unused);
    }

    [Fact]
    public void A_copy_of_a_sketch_carries_its_origin_as_it_is()
    {
        var s = Commands.AddStarter(AppState.Empty, Registry, "Circle");
        var copied = Commands.Duplicate(s, Registry, s.Selected!.Value);
        var copy = copied.Graph.Find(copied.Selected!.Value)!.Node;
        Assert.Contains(SketchNodes.NodesOf(copy), n => n.Arguments.Values.Contains(SketchFrame.Origin));
        Assert.Contains("coincident circle.center origin", SketchNodes.Text(copy).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_in_a_sketch_can_be_renamed_origin_and_a_sketch_given_one_otherwise_refuses_lines_without_throwing()
    {
        var s = Commands.AddStarter(AppState.Empty, Registry, "Rectangle");
        var sketch = s.Graph.Find(s.Selected!.Value)!.Node;
        var bottom = SketchNodes.NodesOf(sketch).Single(n => n.Name == "bottom");
        Assert.Contains("the sketch's own origin", Commands.CheckName(s.Graph, bottom.Id, "origin"), StringComparison.Ordinal);
        Assert.Same(s, Commands.Rename(s, bottom.Id, "origin"));

        // Outside a sketch, origin is a name like any other.
        var box = Commands.AddNode(AppState.Empty, Registry, "part.box");
        Assert.Null(Commands.CheckName(box.Graph, box.Selected!.Value, "origin"));

        // A sketch that has one all the same (made some other way): adding to it is refused as data, never thrown.
        var renamed = SketchNodes.With(sketch, bottom.Id, n => n.WithName("origin"));
        var (added, problem) = SketchNodes.Add(renamed, ["point p (1, 1)"]);
        Assert.Null(added);
        Assert.Contains("the sketch's own origin", problem, StringComparison.Ordinal);

        // So is one with two of one name.
        var top = SketchNodes.NodesOf(sketch).Single(n => n.Name == "top");
        var twice = SketchNodes.With(sketch, top.Id, n => n.WithName("bottom"));
        Assert.Contains("called bottom", SketchNodes.Add(twice, ["point p (1, 1)"]).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_with_a_point_called_origin_in_a_sketch_is_refused_saying_whose_name_it_is()
    {
        var s = Commands.AddStarter(AppState.Empty, Registry, "Rectangle");
        var text = GraphFile.Write(s.Graph).Replace("\"name\": \"bottom\"", "\"name\": \"origin\"", StringComparison.Ordinal);
        Assert.NotEqual(GraphFile.Write(s.Graph), text);
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Read(text));
        Assert.Contains("the sketch's own origin", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Sketch_on_it_is_offered_for_one_flat_face_of_a_solid_and_nothing_else()
    {
        var box = new Kerf.Modeling.Box(40, 20, 10);
        var cylinder = new Kerf.Modeling.Cylinder(5, 10);
        var id = NodeId.New();
        int Flat(Kerf.Modeling.Part part) => Enumerable.Range(0, part.Faces().Count).First(i => Core.Operations.Planes.FrameOf(part.Faces()[i]) is not null);
        int Curved(Kerf.Modeling.Part part) => Enumerable.Range(0, part.Faces().Count).First(i => Core.Operations.Planes.FrameOf(part.Faces()[i]) is null);

        Assert.True(new Views.PicksPanel.Picks(id, box, Core.Selection.Selects.Faces, [Flat(box)]).OneFlatFace);
        Assert.True(new Views.PicksPanel.Picks(id, cylinder, Core.Selection.Selects.Faces, [Flat(cylinder)]).OneFlatFace);
        Assert.False(new Views.PicksPanel.Picks(id, cylinder, Core.Selection.Selects.Faces, [Curved(cylinder)]).OneFlatFace);
        Assert.False(new Views.PicksPanel.Picks(id, box, Core.Selection.Selects.Faces, [0, 1]).OneFlatFace);
        Assert.False(new Views.PicksPanel.Picks(id, box, Core.Selection.Selects.Edges, [0]).OneFlatFace);
    }

    // ----- Item 1: sketch mode keeps its plane while an edit is worked out

    private static Literal Mm(double x) => new(new Core.Values.NumberValue(x, Core.Values.Dimension.Length));

    private static Node Box() =>
        Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("box");

    // The face's plane: y = −10, facing −Y, X along the model's X.
    private static void OnTheFront(Kerf.Modeling.Plane? frame)
    {
        Assert.NotNull(frame);
        Assert.Equal(-1, frame!.ZDir.Y, 9);
        Assert.Equal(-10, frame.Origin.Y, 9);
        Assert.Equal(1, frame.XDir.X, 9);
    }

    private static async Task<(PumpedStore Store, NodeId Sketch)> Drawing(Func<Node, Argument> plane, params Node[] before)
    {
        var sketch = SketchNodes.Create("circle c (0, 5) 3\nfix c.center\nradius c = 3 mm");
        var store = new PumpedStore();
        var nodes = before.ToList();
        sketch = sketch.WithArgument("plane", plane(before[^1]));
        nodes.Add(sketch);
        store.Dispatch(_ => Commands.Opened(Graph.Of([.. nodes]), "drawing.swarf"));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        return (store, sketch.Id);
    }

    [Fact]
    public async Task On_a_face_sketch_mode_keeps_its_plane_while_an_edit_is_worked_out()
    {
        var (store, sketch) = await Drawing(box => Sel.Faces(new NodeReference(box.Id), ".GroupBy(Axis.Y).First()"), Box());
        OnTheFront(SketchCommands.Frame(store.State, sketch));

        // A point clicked: the results are now of the graph before it, and stay so until the evaluation is let through.
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Point));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(12, 7), 0.5, snapping: false, adding: false));
        Assert.Null(store.State.ResultOf(sketch));
        OnTheFront(SketchCommands.Frame(store.State, sketch));

        // A second click in that time is read on the face too: it is taken, not held back.
        var before = SketchNodes.NodesOf(store.State.Graph[sketch]).Count;
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(-12, 7), 0.5, snapping: false, adding: false));
        Assert.Equal(before + 1, SketchNodes.NodesOf(store.State.Graph[sketch]).Count);
        OnTheFront(SketchCommands.Frame(store.State, sketch));

        await store.Settle();
        OnTheFront(SketchCommands.Frame(store.State, sketch));
    }

    [Fact]
    public async Task On_a_plane_node_sketch_mode_keeps_its_plane_while_an_edit_is_worked_out()
    {
        var box = Box();
        var front = Node.Create("plane.of-face", 1, ("face", Sel.Faces(new NodeReference(box.Id), ".GroupBy(Axis.Y).First()"))).WithName("front");
        var (store, sketch) = await Drawing(plane => new NodeReference(plane.Id), box, front);
        OnTheFront(SketchCommands.Frame(store.State, sketch));
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Point));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(12, 7), 0.5, snapping: false, adding: false));
        Assert.Null(store.State.ResultOf(front.Id));
        OnTheFront(SketchCommands.Frame(store.State, sketch));
        await store.Settle();
    }

    [Fact]
    public async Task A_sketch_in_conflict_on_a_face_keeps_its_plane()
    {
        // Its own result is no sketch, so its plane comes from the face it is on, or as it was last known.
        var (store, sketch) = await Drawing(box => Sel.Faces(new NodeReference(box.Id), ".GroupBy(Axis.Y).First()"), Box());
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Point));
        var conflict = SketchNodes.Add(store.State.Graph[sketch], ["radius c = 4 mm"]).Sketch!;
        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(conflict), s.Selected));
        await store.Settle();
        Assert.IsType<Core.Values.ErrorValue>(store.State.ResultOf(sketch));
        OnTheFront(SketchCommands.Frame(store.State, sketch));

        // Entered afresh while it is in conflict: its face still says where it is.
        store.Dispatch(SketchCommands.Exit);
        store.Dispatch(s => SketchCommands.Enter(s, sketch));
        OnTheFront(SketchCommands.Frame(store.State, sketch));
    }

    [Fact]
    public async Task Entered_before_the_model_is_worked_out_a_click_is_held_back_and_the_bar_says_why()
    {
        var box = Box();
        var sketch = SketchNodes.Create("circle c (0, 5) 3\nfix c.center").WithArgument("plane", Sel.Faces(new NodeReference(box.Id), ".GroupBy(Axis.Y).First()"));
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(box, sketch), "drawing.swarf"));
        store.Dispatch(s => SketchCommands.Tool(SketchCommands.Enter(s, sketch.Id), SketchTool.Point));
        Assert.Null(SketchCommands.Frame(store.State, sketch.Id));

        var graph = store.State.Graph;
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(12, 7), 0.5, snapping: false, adding: false));
        Assert.Same(graph, store.State.Graph);
        Assert.Equal(SketchCommands.Working, store.State.Sketching!.Said!.Text);

        await store.Settle();
        OnTheFront(SketchCommands.Frame(store.State, sketch.Id));
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(12, 7), 0.5, snapping: false, adding: false));
        Assert.NotSame(graph, store.State.Graph);
    }

    [Fact]
    public void On_a_plane_written_in_the_plane_is_known_with_no_results_at_all()
    {
        var sketch = SketchNodes.Create("circle c (0, 5) 3\nfix c.center").WithArgument("plane", new Literal(Core.Values.PlaneValue.Named("XZ")!));
        var s = SketchCommands.Enter(Commands.Opened(Graph.Of(sketch), "drawing.swarf"), sketch.Id);
        Assert.Equal(-1, SketchCommands.Frame(s, sketch.Id)!.ZDir.Y, 9);
    }

    // ----- Item 5: a starter goes where the maker is drawing

    [Fact]
    public async Task A_starter_chosen_while_a_sketch_is_open_is_drawn_in_that_sketch_on_its_plane()
    {
        var box = Box();
        var face = Commands.AddForSelection(Commands.Opened(Graph.Of(box), "drawing.swarf"), Registry, Flow.Sketch, Core.Selection.Selects.Faces,
            Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Y).First()"), null, box.Id);
        var sketch = face.Selected!.Value;
        var store = new PumpedStore();
        store.Dispatch(_ => SketchCommands.Enter(face, sketch));
        await store.Settle();
        Assert.Equal(SketchCommands.EmptyHint, store.State.Sketching!.Said!.Text);
        Assert.Contains("drawn in this sketch", SketchCommands.EmptyHint, StringComparison.Ordinal);

        store.Dispatch(s => Commands.AddStarter(s, Registry, "Rectangle"));
        await store.Settle();
        var s = store.State;
        Assert.Equal(2, s.Graph.Nodes.Count); // no sketch of its own on the bed
        Assert.Equal(sketch, s.Sketching!.Node);
        Assert.Contains("Rectangle drawn in", s.Sketching.Said!.Text, StringComparison.Ordinal);
        Assert.Contains("width: length bottom = 40 mm", SketchNodes.Text(s.Graph[sketch]).Text, StringComparison.Ordinal);

        // On the face: the box's front, y = −10, the rectangle centred on the model's origin dropped onto it.
        var drawn = Assert.IsType<Core.Values.SketchValue>(s.ResultOf(sketch)).Sketch.Bounds();
        Assert.Equal(-10, drawn.Min.Y, 6);
        Assert.Equal(-10, drawn.Max.Y, 6);
        Assert.Equal(0, (drawn.Min.X + drawn.Max.X) / 2, 6);
        Assert.Equal(40, drawn.Max.X - drawn.Min.X, 6);
    }

    [Fact]
    public void A_starter_whose_names_the_open_sketch_has_already_chooses_its_tool_and_says_why()
    {
        var s = Commands.AddStarter(AppState.Empty, Registry, "Rectangle");
        s = SketchCommands.Enter(s, s.Selected!.Value);
        var graph = s.Graph;
        var chosen = Commands.AddStarter(s, Registry, "Rectangle");
        Assert.Same(graph, chosen.Graph);
        Assert.Equal(SketchTool.Rectangle, chosen.Sketching!.Tool);
        Assert.Contains("its tool is chosen", chosen.Sketching.Said!.Text, StringComparison.Ordinal);

        // A shape whose names are free goes in beside it.
        var both = Commands.AddStarter(s, Registry, "Polygon", sides: 5);
        Assert.Equal(SketchTool.Select, both.Sketching!.Tool);
        Assert.Contains("rim", SketchNodes.Text(both.Graph[s.Selected!.Value]).Text, StringComparison.Ordinal);

        // A second polygon's are taken: its tool, with the sides chosen.
        var polygon = Commands.AddStarter(both, Registry, "Polygon", sides: 5);
        Assert.Equal(SketchTool.Polygon, polygon.Sketching!.Tool);
        Assert.Equal(5, polygon.Sketching.Sides);
    }

    [Fact]
    public async Task A_starter_with_one_flat_face_picked_makes_its_sketch_on_that_face()
    {
        var box = Box();
        var s = Commands.AddStarterOn(Commands.Opened(Graph.Of(box), "drawing.swarf"), Registry, "Circle", 6,
            Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null, box.Id);
        var sketch = s.Graph[s.Selected!.Value];
        Assert.Equal("circle1", sketch.Name);
        Assert.IsType<Selector>(sketch.Arguments["plane"]);
        var store = new PumpedStore();
        store.Dispatch(_ => s);
        await store.Settle();
        var drawn = Assert.IsType<Core.Values.SketchValue>(store.State.ResultOf(sketch.Id)).Sketch.Bounds();
        Assert.Equal(10, drawn.Min.Z, 6);
        Assert.Equal(20, drawn.Max.X - drawn.Min.X, 6);
    }
}
