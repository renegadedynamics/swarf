using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A sketch's model edges (D11 of docs/format-4.md, work item F11b): an edge of the model projected onto the sketch's
/// plane, held where the model puts it, which the sketch's own geometry is constrained and dimensioned to, and which moves
/// with the edge when the part changes, the geometry keeping its side of it. The figures are worked by hand in each test.
/// </summary>
public sealed class ModelEdgeTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Results(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    // A plate standing on the bed (D13): x from −L/2 to L/2, y from −W/2 to W/2, z from 0 to H.
    private static Node Plate(double length, double width, double height = 10) =>
        Node("part.box", ("length", Mm(length)), ("width", Mm(width)), ("height", Mm(height))).Named("plate");

    // An edge of the plate, as a selector: its top edges run along X and Y at z = H.
    private static Selector Edge(Node of, string steps) => Select(BuiltIn.SelectEdges, Ref(of), steps);

    private const string TopLeft = ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()";
    private const string TopFront = ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()";
    private const string BottomBack = ".ParallelTo(Axis.X).GroupBy(Axis.Z).First().GroupBy(Axis.Y).Last()";
    private const string TopRight = ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()";

    /// <summary>A sketch on the plate's top face holding these model edges, then these lines of the text form.</summary>
    private static Node Sketched(Node plate, IEnumerable<(string Name, Selector Edge)> edges, params string[] lines)
    {
        var sketch = Node(Flow.Sketch, ("plane", TopOf(BuiltIn.SelectFaces, Ref(plate)))).WithBlocks(Block.Of(SketchNodes.Nodes));
        foreach (var (name, edge) in edges)
        {
            sketch = ModelEdges.Add(sketch, edge, name).Sketch;
        }

        var (drawn, problem) = SketchNodes.Add(sketch, lines);
        Assert.Null(problem);
        return drawn!.Named("holes");
    }

    private static VectorValue Centre(Value sketch, string circle) =>
        Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(Assert.IsType<SketchValue>(sketch).Parts[circle]).Named["center"]);

    private static void Near(double x, double y, double z, VectorValue v) =>
        Assert.True(Math.Abs(v.X - x) < 1e-6 && Math.Abs(v.Y - y) < 1e-6 && Math.Abs(v.Z - z) < 1e-6, $"({v.X}, {v.Y}, {v.Z}), not ({x}, {y}, {z})");

    [Fact]
    public async Task A_hole_dimensioned_from_the_plates_two_edges_stays_put_from_them_when_the_plate_grows()
    {
        // A 60 × 40 plate: its left top edge is at x = −30, its front one at y = −20. A hole 10 mm in from each is at
        // (−20, −10), on the top face 10 mm up. The plate made 100 × 80: the edges are at x = −50 and y = −40, so the hole
        // is at (−40, −30), still 10 mm in from each, where a hole held to the sketch's origin would have stayed put.
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("left", Edge(plate, TopLeft)), ("front", Edge(plate, TopFront))],
            "circle hole (-18, -12) 3", "distance hole.center left = 10 mm", "distance hole.center front = 10 mm", "radius hole = 3 mm");
        var graph = await Filled(Linked(plate, holes));
        var before = await Results(graph);
        Near(-20, -10, 10, Centre(before[holes.Id], "hole"));
        Assert.Empty(before[holes.Id].Warnings);

        var grown = Linked(graph.Nodes[0].WithArgument("length", Mm(100)).WithArgument("width", Mm(80)), graph.Nodes[1]);
        var after = await Results(grown);
        Near(-40, -30, 10, Centre(after[holes.Id], "hole"));
        // The plate grown is the same plate, its edges where they now are: nothing to say.
        Assert.Empty(after[holes.Id].Warnings);

        // Each model edge's own result is its edge where it now is, in the sketch's coordinates: a line along the left.
        var left = SketchNodes.NodesOf(holes).Single(n => n.Name == "left");
        var line = Assert.IsType<GroupValue>(after[left.Id]);
        Assert.Equal(-50, Assert.IsType<VectorValue>(line.Named["start"]).X, 9);
        Assert.Equal(80, Assert.IsType<NumberValue>(line.Named["length"]).Number, 9);
    }

    [Fact]
    public async Task A_model_edge_of_another_face_is_that_edge_seen_on_the_sketchs_plane()
    {
        // The plate's bottom back edge (y = 20, z = 0), seen on the top face, is the line y = 20 there. A hole 8 mm from it
        // is at y = 12; the plate made 60 mm wide, the edge is at y = 30 and the hole at y = 22. x is held to the origin.
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("back", Edge(plate, BottomBack))],
            "circle hole (0, 10) 2", "distance hole.center back = 8 mm", "radius hole = 2 mm", "vertical hole.center origin");
        var graph = await Filled(Linked(plate, holes));
        Near(0, 12, 10, Centre((await Results(graph))[holes.Id], "hole"));
        var wider = Linked(graph.Nodes[0].WithArgument("width", Mm(60)), graph.Nodes[1]);
        Near(0, 22, 10, Centre((await Results(wider))[holes.Id], "hole"));
    }

    [Fact]
    public async Task A_circle_held_concentric_with_a_bosss_rim_follows_the_boss()
    {
        // A boss 12 mm across moved to (5, 3): its top rim, seen on XY, is a circle about (5, 3) of radius 6. A circle held
        // concentric with it, 20 mm across, is about (5, 3); the boss moved to (−8, 2), so is the circle.
        var boss = Node("part.cylinder", ("diameter", Mm(12)), ("height", Mm(20))).Named("post");
        var moved = Node("op.move", ("shape", Ref(boss)), ("by", Vector(5, 3, 0))).Named("boss");
        var sketch = Node(Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes));
        sketch = ModelEdges.Add(sketch, Edge(moved, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()"), "rim").Sketch;
        var (ring, problem) = SketchNodes.Add(sketch, ["circle ring (4, 4) 9", "concentric ring rim", "diameter ring = 20 mm"]);
        Assert.Null(problem);
        var graph = await Filled(Linked(boss, moved, ring!.Named("ring")));
        var results = await Results(graph);
        Near(5, 3, 0, Centre(results[ring!.Id], "ring"));
        var rim = Assert.IsType<GroupValue>(results[SketchNodes.NodesOf(ring).Single(n => n.Name == "rim").Id]);
        Assert.Equal(6, Assert.IsType<NumberValue>(rim.Named["radius"]).Number, 9);

        var elsewhere = Linked(graph.Nodes[0], graph.Nodes[1].WithArgument("by", Vector(-8, 2, 0)), graph.Nodes[2]);
        Near(-8, 2, 0, Centre((await Results(elsewhere))[ring!.Id], "ring"));
    }

    [Fact]
    public async Task A_model_edge_isnt_part_of_the_sketchs_faces()
    {
        // The plate's edges seen on its top face would enclose 2,400 mm²; only the hole's 28.27 mm² is the sketch's.
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("left", Edge(plate, TopLeft)), ("front", Edge(plate, TopFront))],
            "circle hole (-20, -10) 3", "distance hole.center left = 10 mm", "distance hole.center front = 10 mm", "radius hole = 3 mm");
        var sketch = Assert.IsType<SketchValue>((await Results(await Filled(Linked(plate, holes))))[holes.Id]).Sketch;
        Assert.Single(sketch.Faces());
        Assert.Equal(Math.PI * 9, sketch.Area, 6);
    }

    [Fact]
    public async Task An_edge_seen_end_on_is_refused_saying_what_would_work()
    {
        // An upright edge of the plate, seen on its top face, is a point.
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("corner", Edge(plate, ".ParallelTo(Axis.Z).GroupBy(Axis.X).First().GroupBy(Axis.Y).First()"))],
            "circle hole (0, 0) 2", "on hole.center corner");
        var results = await Results(await Filled(Linked(plate, holes)));
        var edge = Assert.IsType<ErrorValue>(results[SketchNodes.NodesOf(holes).Single(n => n.Name == "corner").Id]);
        Assert.Equal(ModelEdges.EndOn, edge.Code);
        Assert.Contains("only a point", edge.Message, StringComparison.Ordinal);
        Assert.Contains("Pick an edge that lies along the sketch's plane", edge.Try, StringComparison.Ordinal);
        var sketch = Assert.IsType<ErrorValue>(results[holes.Id]);
        Assert.Equal(ModelEdges.EndOn, sketch.Code);
        Assert.StartsWith("corner:", sketch.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_circle_seen_at_an_angle_is_an_ellipse_and_is_refused()
    {
        // A post turned 45° about X: its top rim, seen on XY, is an ellipse, which a sketch can't hold.
        var post = Node("part.cylinder", ("diameter", Mm(12)), ("height", Mm(20)));
        var turned = Node("op.rotate", ("shape", Ref(post)), ("axis", AxisOf("X")), ("angle", Deg(45))).Named("turned");
        var sketch = ModelEdges.Add(Node(Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes)),
            Edge(turned, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()"), "rim").Sketch;
        var (drawn, _) = SketchNodes.Add(sketch, ["circle c (0, 0) 3", "concentric c rim"]);
        var results = await Results(await Filled(Linked(post, turned, drawn!)));
        var edge = Assert.IsType<ErrorValue>(results[SketchNodes.NodesOf(drawn!).Single(n => n.Name == "rim").Id]);
        Assert.Equal(ModelEdges.Ellipse, edge.Code);
        Assert.Contains("ellipse", edge.Message, StringComparison.Ordinal);
        Assert.Contains("parallel to the sketch's plane", edge.Try, StringComparison.Ordinal);
        Assert.Equal(ModelEdges.Ellipse, Assert.IsType<ErrorValue>(results[drawn!.Id]).Code);
    }

    [Fact]
    public async Task A_circle_seen_edge_on_is_refused_not_taken_for_a_line()
    {
        // The post's top rim seen on XZ is only a line across: never taken for one.
        var post = Node("part.cylinder", ("diameter", Mm(12)), ("height", Mm(20)));
        var sketch = ModelEdges.Add(Node(Flow.Sketch, ("plane", PlaneOf("XZ"))).WithBlocks(Block.Of(SketchNodes.Nodes)),
            Edge(post, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()"), "rim").Sketch;
        var (drawn, _) = SketchNodes.Add(sketch, ["circle c (0, 0) 3", "concentric c rim"]);
        var results = await Results(await Filled(Linked(post, drawn!)));
        var edge = Assert.IsType<ErrorValue>(results[SketchNodes.NodesOf(drawn!).Single(n => n.Name == "rim").Id]);
        Assert.Equal(ModelEdges.Ellipse, edge.Code);
        Assert.Contains("edge-on", edge.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_selector_of_more_than_one_edge_is_refused_naming_how_many()
    {
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("top", Edge(plate, ".GroupBy(Axis.Z).Last()"))], "circle hole (0, 0) 2", "on hole.center top");
        var results = await Results(await Filled(Linked(plate, holes)));
        var edge = Assert.IsType<ErrorValue>(results[SketchNodes.NodesOf(holes).Single(n => n.Name == "top").Id]);
        Assert.Equal(ModelEdges.NotOneEdge, edge.Code);
        Assert.Contains("selects 4 edges", edge.Message, StringComparison.Ordinal);
        Assert.Equal(4, edge.Where.Count);
    }

    [Fact]
    public async Task An_edge_that_has_gone_and_is_held_to_is_the_model_edges_error_and_the_sketchs_naming_what_is_held()
    {
        // The rule selects a circle, and the plate has none: nothing is selected, which is an error, never a sketch
        // solved as if the edge were somewhere; the hole is held to it, so the sketch fails, saying so.
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("rim", Edge(plate, ".Where(GeomType.Circle)"))], "circle hole (0, 0) 2", "concentric hole rim");
        var results = await Results(Linked(plate, holes));
        Assert.IsType<ErrorValue>(results[SketchNodes.NodesOf(holes).Single(n => n.Name == "rim").Id]);
        var sketch = Assert.IsType<ErrorValue>(results[holes.Id]);
        Assert.StartsWith("rim:", sketch.Message, StringComparison.Ordinal);
        Assert.EndsWith("hole is held to it.", sketch.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_edge_that_has_gone_with_nothing_held_to_it_is_a_warning_and_the_sketch_is_worked_out_without_it()
    {
        // A rim taken with the face it was on, the hole since gone: nothing is held to it, so it stops nothing. It says so
        // once, on itself, carried by the sketch.
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("rim", Edge(plate, ".Where(GeomType.Circle)"))], "circle hole (0, 0) 2", "radius hole = 2 mm", "coincident hole.center origin");
        var results = await Results(Linked(plate, holes));
        var rim = SketchNodes.NodesOf(holes).Single(n => n.Name == "rim");
        var said = Assert.Single(Assert.IsType<GroupValue>(results[rim.Id]).Warnings);
        Assert.Contains("Nothing in the sketch is held to it", said.Message, StringComparison.Ordinal);
        Assert.Equal(rim.Id, said.RaisedAt);
        var sketch = Assert.IsType<SketchValue>(results[holes.Id]);
        Assert.Equal(Math.PI * 4, sketch.Sketch.Area, 6);
        var carried = Assert.Single(sketch.Warnings, w => w.RaisedAt == rim.Id);
        Assert.StartsWith("rim: ", carried.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_different_edge_selected_in_its_place_warns_at_the_model_edge_and_travels_with_the_sketch_and_what_is_made_from_it()
    {
        // The left top edge of a 60 × 40 plate, remembered; then a block 10 × 20 × 30 joined at the plate's left end
        // stands above it, so the rule's "highest, then leftmost" edge along Y is the block's top edge (20 mm long, 30 mm
        // up), not the plate's (40 mm, 10 mm up). The sketch still solves, against the edge it now selects, and says so:
        // raised at the model edge, carried by the sketch and by the Extrude made from it, which may be wrong too.
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("left", Edge(plate, TopLeft))],
            "circle hole (-20, 0) 3", "distance hole.center left = 10 mm", "radius hole = 3 mm", "horizontal hole.center origin");
        var filled = await Filled(Linked(plate, holes));
        var block = Node("part.box", ("length", Mm(10)), ("width", Mm(20)), ("height", Mm(30)));
        var placed = Node("op.move", ("shape", Ref(block)), ("by", Vector(-25, 0, 0)));
        var joined = Node("op.join", ("target", Ref(plate)), ("tool", Ref(placed)));
        var sketch = filled.Nodes[1];
        // The model edge now selects of the joined part, as D2's rule 3 makes it when a step is added before the sketch,
        // keeping what it remembers (a reference followed keeps its debt, D6).
        var left = SketchNodes.NodesOf(sketch).Single(n => n.Name == "left");
        var repointed = SketchNodes.With(sketch, left.Id, n => n.WithArgument(ModelEdges.Of,
            ((Selector)n.Arguments[ModelEdges.Of]) with { Of = Ref(joined) }));
        var peg = Node("op.extrude", ("profile", Ref(repointed)), ("distance", Mm(5)));
        var results = await Results(Linked(filled.Nodes[0], block, placed, joined, repointed, peg));
        var warned = results[left.Id].Warnings.Single(w => w.Code == BuiltIn.SelectionChanged);
        Assert.Equal(left.Id, warned.RaisedAt);
        Assert.NotEmpty(warned.Where);
        Assert.Contains(results[repointed.Id].Warnings, w => w.Code == BuiltIn.SelectionChanged && w.RaisedAt == left.Id && w.Message.StartsWith("left: ", StringComparison.Ordinal));
        Assert.Contains(results[peg.Id].Warnings, w => w.Code == BuiltIn.SelectionChanged && w.RaisedAt == left.Id);
    }

    [Fact]
    public async Task A_model_edge_and_a_drawn_point_held_on_it_in_conflict_names_the_constraints_and_keeps_the_model_edge_where_it_is()
    {
        // A point fixed 5 mm from the left edge, then held on it: the two can't both hold, and the model edge doesn't move.
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("left", Edge(plate, TopLeft))],
            "circle hole (-25, 0) 2", "fix hole.center at (-25, 0)", "on hole.center left", "radius hole = 2 mm");
        var results = await Results(await Filled(Linked(plate, holes)));
        Assert.IsType<ErrorValue>(results[holes.Id]);
        Assert.IsType<GroupValue>(results[SketchNodes.NodesOf(holes).Single(n => n.Name == "left").Id]);
    }

    [Fact]
    public async Task A_model_edge_is_written_to_the_file_as_a_node_holding_its_selector_and_read_back_as_it_was()
    {
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("left", Edge(plate, TopLeft))], "circle hole (-20, 0) 3", "distance hole.center left = 10 mm");
        var graph = await Filled(Linked(plate, holes));
        var json = Files.GraphFile.Write(graph);
        Assert.Contains("\"operation\": \"geometry.model-edge\"", json, StringComparison.Ordinal);
        Assert.Contains("\"of\": {", json, StringComparison.Ordinal);
        var read = Files.GraphFile.Read(json);
        Assert.Equal(json, Files.GraphFile.Write(read));
    }

    [Fact]
    public void A_model_edge_of_the_sketch_itself_or_of_something_in_it_is_refused_by_the_file_at_any_depth()
    {
        // Of a shape before the sketch, always: the sketch is what it is part of, and nothing in it has edges of the model.
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("left", Edge(plate, TopLeft))], "circle hole (-20, 0) 3");
        var left = SketchNodes.NodesOf(holes).Single(n => n.Name == "left");
        var own = SketchNodes.With(holes, left.Id, n => n.WithArgument(ModelEdges.Of, Edge(holes, TopLeft)));
        var refused = Assert.Throws<Files.GraphFileException>(() => Files.GraphFile.Write(Linked(plate, own)));
        Assert.Contains("in a sketch, a selector selects of a shape before the sketch, and this is the sketch itself", refused.Message, StringComparison.Ordinal);

        var circle = SketchNodes.NodesOf(holes).Single(n => n.Name == "hole");
        var inside = SketchNodes.With(holes, left.Id, n => n.WithArgument(ModelEdges.Of, Edge(circle, TopLeft)));
        refused = Assert.Throws<Files.GraphFileException>(() => Files.GraphFile.Write(Linked(plate, inside)));
        Assert.Contains("is in the sketch", refused.Message, StringComparison.Ordinal);

        // Through a nested selector: of the plate, by an "of" step whose faces are the sketch's. Refused the same way, not
        // left to the evaluator.
        var nested = new Selector(Selection.Selects.Edges, Ref(plate),
            Selection.SelectorSteps.Of([new Selection.OfStep(Select(BuiltIn.SelectFaces, Ref(holes), ""), Selection.EdgeLoop.Outer)]), null);
        var deep = SketchNodes.With(holes, left.Id, n => n.WithArgument(ModelEdges.Of, nested));
        refused = Assert.Throws<Files.GraphFileException>(() => Files.GraphFile.Write(Linked(plate, deep)));
        Assert.Contains("this is the sketch itself", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_model_edge_with_no_selector_is_refused_by_the_file_saying_what_is_wanted()
    {
        // One spelling of "no edge chosen yet": a selector with no rule. Nothing at all, or a bare node, is refused.
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("left", Select(BuiltIn.SelectEdges, Ref(plate), null))], "circle hole (-20, 0) 3");
        var left = SketchNodes.NodesOf(holes).Single(n => n.Name == "left");
        Files.GraphFile.Write(Linked(plate, holes)); // the selector with no rule is written, as every such selector is

        var none = SketchNodes.With(holes, left.Id, n => n with { Arguments = n.Arguments.Remove(ModelEdges.Of) });
        var refused = Assert.Throws<Files.GraphFileException>(() => Files.GraphFile.Write(Linked(plate, none)));
        Assert.Contains("a model edge holds a selector of one edge", refused.Message, StringComparison.Ordinal);
        Assert.Contains("it has none", refused.Message, StringComparison.Ordinal);

        var bare = SketchNodes.With(holes, left.Id, n => n.WithArgument(ModelEdges.Of, Ref(plate)));
        refused = Assert.Throws<Files.GraphFileException>(() => Files.GraphFile.Write(Linked(plate, bare)));
        Assert.Contains("this isn't one", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_text_form_writes_a_model_edge_by_its_name_and_keeps_it_but_cant_make_one()
    {
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("left", Edge(plate, TopLeft))], "circle hole (-20, 0) 3", "distance hole.center left = 10 mm");
        var text = SketchNodes.Text(holes).Text;
        Assert.StartsWith("model-edge left\n", text, StringComparison.Ordinal);

        // Read back, the model edge is the very node, with its selector.
        var (again, problem) = SketchNodes.WithText(holes, text);
        Assert.Null(problem);
        Assert.Equal(SketchNodes.NodesOf(holes).Single(n => n.Name == "left"), SketchNodes.NodesOf(again!).Single(n => n.Name == "left"));

        // One the sketch hasn't got is refused, saying how one is made.
        var (_, refused) = SketchNodes.WithText(holes, text + "\nmodel-edge other");
        Assert.Contains("there's no model edge called other", refused, StringComparison.Ordinal);
        Assert.Contains("picking the edge in sketch mode", refused, StringComparison.Ordinal);
        var (_, added) = SketchNodes.Add(holes, ["model-edge other"]);
        Assert.Contains("there's no model edge called other", added, StringComparison.Ordinal);
    }

    // ----- A line's ends are the geometry's (owner's decision, D11)

    /// <summary>The sketch as sketch mode leaves it after an edit: every entity drawn where the solve put it, each model
    /// edge stored where it then was (<see cref="SketchNodes.WithPositions"/>).</summary>
    private static Node Redrawn(Node sketch, IReadOnlyDictionary<NodeId, Value> results)
    {
        var input = SketchInput.Of(sketch, null, results.GetValueOrDefault).Input!;
        var solving = input.Solve(new Dictionary<string, Value>());
        Assert.True(solving.Solved!.Value.TryGetValue(out var solution));
        var ids = SketchNodes.Names(sketch).ToDictionary(kv => kv.Value, kv => kv.Key);
        return SketchNodes.WithPositions(sketch, solution!, ids);
    }

    private static Node PlateOf(Node shape) => Node(Flow.Sketch, ("plane", TopOf(BuiltIn.SelectFaces, Ref(shape)))).WithBlocks(Block.Of(SketchNodes.Nodes));

    [Fact]
    public async Task A_lines_start_is_its_end_with_the_smaller_x_or_where_it_is_upright_the_smaller_y()
    {
        // The plate's top left edge, upright on the top face: from (−30, −20) to (−30, 20) whichever way Kerf runs it; the
        // top front edge, across: from (−30, −20) to (30, −20).
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("left", Edge(plate, TopLeft)), ("front", Edge(plate, TopFront))], "circle hole (0, 0) 2");
        var results = await Results(await Filled(Linked(plate, holes)));
        var left = ModelEdges.Projection.From(results[SketchNodes.NodesOf(holes).Single(n => n.Name == "left").Id])!;
        var front = ModelEdges.Projection.From(results[SketchNodes.NodesOf(holes).Single(n => n.Name == "front").Id])!;
        Assert.Equal((-30, -20, -30, 20), (left.Points[0].X, left.Points[0].Y, left.Points[1].X, left.Points[1].Y));
        Assert.Equal((-30, -20, 30, -20), (front.Points[0].X, front.Points[0].Y, front.Points[1].X, front.Points[1].Y));
    }

    public static TheoryData<string> UnrelatedChanges => ["fillet", "chamfer", "rebate", "step"];

    [Theory]
    [MemberData(nameof(UnrelatedChanges))]
    public async Task A_peg_held_to_an_end_of_an_edge_stays_at_that_end_after_a_change_upstream_that_turns_the_edge_round(string change)
    {
        // A 60 × 40 × 10 plate, a sketch on its top, a peg held to the start of its top left edge: at (−30, −20), the end
        // with the smaller y, the edge being upright there. Then, before the sketch: the two right-hand upright edges
        // filleted (2 mm); the left top edge chamfered (1 mm), so the top face's left edge is at x = −29; a rebate 4 mm
        // wide and 3 deep cut along the left top edge, so it is at x = −26; a step 10 × 40 × 5 joined on the left, which
        // leaves the top face's left edge where it was. Each may turn Kerf's edge round; the peg stays at the end with the
        // smaller y, y = −20, every time, and nothing need be said.
        var plate = Plate(60, 40);
        var box = Node("part.box", ("length", Mm(change == "rebate" ? 4 : 10)), ("width", Mm(change == "rebate" ? 50 : 40)), ("height", Mm(change == "rebate" ? 3 : 5)));
        var placed = Node("op.move", ("shape", Ref(box)), ("by", change == "rebate" ? Vector(-28, 0, 7) : Vector(-35, 0, 0)));
        var (made, x) = change switch
        {
            "fillet" => (Node("op.fillet", ("edges", Edge(plate, ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last()")), ("radius", Mm(2))), -30.0),
            "chamfer" => (Node("op.chamfer", ("edges", Edge(plate, TopLeft)), ("length", Mm(1))), -29.0),
            "rebate" => (Node("op.cut", ("target", Ref(plate)), ("tool", Ref(placed))), -26.0),
            _ => (Node("op.join", ("target", Ref(plate)), ("tool", Ref(placed))), -30.0),
        };
        Node[] nodes = change is "rebate" or "step" ? [plate, box, placed, made] : [plate, made];

        string[] lines = ["circle peg (-29, -19) 2", "coincident peg.center left.start", "radius peg = 2 mm"];
        var before = SketchNodes.Add(ModelEdges.Add(PlateOf(plate), Edge(plate, TopLeft), "left").Sketch, lines).Sketch!.Named("pegs");
        Near(-30, -20, 10, Centre((await Results(await Filled(Linked(plate, before))))[before.Id], "peg"));

        var sketch = SketchNodes.Add(ModelEdges.Add(PlateOf(made), Edge(made, TopLeft), "left").Sketch, lines).Sketch!.Named("pegs");
        var results = await Results(await Filled(Linked([.. nodes, sketch])));
        Near(x, -20, 10, Centre(results[sketch.Id], "peg"));
        Assert.DoesNotContain(results[sketch.Id].Warnings, w => w.Code == ModelEdges.EndsUnclear);
    }

    // A bar 10 × 40 × 5 on XY, turned about Z by an angle, and a sketch on XY written in holding its top left edge as "side",
    // a peg held to side.start: drawn at 0°, where the edge runs upright from (−5, −20) to (−5, 20), so its start is the lower
    // end, and stored so (as sketch mode stores it).
    private static async Task<(Node Bar, Node Turned, Node Pegs, Node Side)> PegOnABar()
    {
        var bar = Node("part.box", ("length", Mm(10)), ("width", Mm(40)), ("height", Mm(5))).Named("bar");
        var turned = Node("op.rotate", ("shape", Ref(bar)), ("axis", AxisOf("Z")), ("angle", Deg(0))).Named("turned");
        var sketch = SketchNodes.Add(ModelEdges.Add(Node(Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes)),
                Edge(turned, ".GroupBy(Axis.Z).Last().Where(GeomType.Line).GroupBy(Axis.X).First()"), "side").Sketch,
            ["circle peg (-5, -20) 1", "coincident peg.center side.start", "radius peg = 1 mm"]).Sketch!.Named("pegs");
        var graph = await Filled(Linked(bar, turned, sketch));
        var results = await Results(graph);
        Near(-5, -20, 0, Centre(results[sketch.Id], "peg"));
        var drawn = Redrawn(graph.Nodes[2], results);
        var side = SketchNodes.NodesOf(drawn).Single(n => n.Name == "side");
        Assert.Equal((-5, -20, -5, 20), Ends(ModelEdges.Projection.Stored(side)!));
        return (graph.Nodes[0], graph.Nodes[1], drawn, side);
    }

    private static (double, double, double, double) Ends(ModelEdges.Projection p) =>
        (Math.Round(p.Points[0].X, 3) + 0.0, Math.Round(p.Points[0].Y, 3) + 0.0, Math.Round(p.Points[1].X, 3) + 0.0, Math.Round(p.Points[1].Y, 3) + 0.0);

    [Fact]
    public async Task A_hair_of_turn_swaps_no_ends_the_peg_held_to_the_start_stays_where_it_was_and_nothing_is_said()
    {
        // The second review's fault 6. Turned by 0.00001°, the edge's upper end is the further left by about 7e-6 mm, so the
        // rule for a new model edge (smaller x) would make it the start and take the peg to (−5, 20). The stored ends decide:
        // the lower end is nearer where the start was, so the start stays there, and the peg at (−5, −20), to well within a
        // thousandth (the turn moves it by about 4e-6 mm). Nothing has changed places, so nothing is said.
        var (bar, turned, pegs, side) = await PegOnABar();
        var results = await Results(Linked(bar, turned.WithArgument("angle", Deg(0.00001)), pegs));
        var centre = Centre(results[pegs.Id], "peg");
        Assert.True(Math.Abs(centre.X + 5) < 1e-3 && Math.Abs(centre.Y + 20) < 1e-3, $"({centre.X}, {centre.Y})");
        Assert.DoesNotContain(results[pegs.Id].Warnings, w => w.Code == ModelEdges.EndsUnclear);
        Assert.DoesNotContain(results[side.Id].Warnings, w => w.Code == ModelEdges.EndsUnclear);
    }

    [Fact]
    public async Task A_line_turned_past_upright_keeps_its_ends_by_where_they_were_whichever_has_the_smaller_x()
    {
        // Turned 10° anticlockwise: the lower end (−5, −20) goes to (−5cos10 + 20sin10, −5sin10 − 20cos10) = (−1.451, −20.564),
        // the upper to (−5cos10 − 20sin10, −5sin10 + 20cos10) = (−8.397, 18.828), now the further left, so the rule for a new
        // model edge would make it the start. The start is still the end nearer where it was, the lower one, and the peg with
        // it. (The edge GroupBy X First is still the bar's left side: its middle, (−4.924, −0.868), is the leftmost.)
        var (bar, turned, pegs, side) = await PegOnABar();
        var results = await Results(Linked(bar, turned.WithArgument("angle", Deg(10)), pegs));
        Near(-1.451, -20.564, 0, Round(Centre(results[pegs.Id], "peg")));
        Assert.Equal((-1.451, -20.564, -8.397, 18.828), Ends(ModelEdges.Projection.From(results[side.Id])!));
        Assert.DoesNotContain(results[pegs.Id].Warnings, w => w.Code == ModelEdges.EndsUnclear);
    }

    private static VectorValue Round(VectorValue v) => new(Math.Round(v.X, 3) + 0.0, Math.Round(v.Y, 3) + 0.0, Math.Round(v.Z, 3) + 0.0);

    [Fact]
    public void A_line_whose_ends_cant_be_told_apart_by_where_they_were_is_named_by_the_rule_and_said()
    {
        // An edge stored from (0, −20) to (0, 20), now turned a quarter about its middle: from (20, 0) to (−20, 0), each end
        // as near the stored start as the other. Nearness can't decide, so the rule for a new model edge does (the end with
        // the smaller x, (−20, 0), is the start), and the model edge says so, loud, naming itself.
        var stored = new ModelEdges.Projection("line", [new Kerf.Geometry.Point2D(0, -20), new Kerf.Geometry.Point2D(0, 20)]);
        var edge = Kerf.Topology.Edge.MakeLine(new Kerf.Geometry.Point3D(20, 0, 0), new Kerf.Geometry.Point3D(-20, 0, 0));
        var value = ModelEdges.Project(new EdgesValue(new Kerf.Modeling.ShapeList<Kerf.Topology.Edge>([edge]), edge), PlaneValue.Named("XY")!, stored, "side");
        var projected = ModelEdges.Projection.From(value)!;
        Assert.Equal((-20, 0, 20, 0), Ends(projected));
        var said = Assert.Single(value.Warnings, w => w.Code == ModelEdges.EndsUnclear);
        Assert.StartsWith("side's ends can't be told apart", said.Message, StringComparison.Ordinal);
    }

    // ----- Geometry keeps its side of a model edge (owner's decision, D11 and C20)

    // A hole 10 mm in from the plate's left and front top edges, drawn where the solve put it on a 60 × 40 plate, the edges
    // stored where they were: at (−20, −10).
    private static async Task<(Node Plate, Node Holes)> HoleDrawnOnAPlate()
    {
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("left", Edge(plate, TopLeft)), ("front", Edge(plate, TopFront))],
            "circle hole (-20, -10) 3", "distance hole.center left = 10 mm", "distance hole.center front = 10 mm", "radius hole = 3 mm");
        var graph = await Filled(Linked(plate, holes));
        var results = await Results(graph);
        Near(-20, -10, 10, Centre(results[holes.Id], "hole"));
        return (graph.Nodes[0], Redrawn(graph.Nodes[1], results));
    }

    [Fact]
    public async Task A_hole_held_to_two_edges_keeps_inside_them_when_the_plate_shrinks_past_where_it_was_drawn()
    {
        // The plate made 30 × 16: its left edge at x = −15, its front at y = −8, both past the hole as drawn. The drawing
        // moved with them (15 across, 12 up) puts the hole at (−5, 2), 10 mm inside each, where the solve keeps it;
        // started where it was drawn, a distance having no side, it would go to (−25, −18), 10 mm outside the plate.
        var (plate, holes) = await HoleDrawnOnAPlate();
        var results = await Results(Linked(plate.WithArgument("length", Mm(30)).WithArgument("width", Mm(16)), holes));
        Near(-5, 2, 10, Centre(results[holes.Id], "hole"));
        Assert.DoesNotContain(results[holes.Id].Warnings, w => w.Code == ConstrainedSketches.SideChanged);
    }

    [Fact]
    public async Task A_hole_held_to_two_edges_stays_inside_them_when_the_plate_is_moved_under_the_sketch()
    {
        // The plate moved by (15, −7, 3) before the sketch: the sketch is on its top face, placed from the model's origin
        // dropped onto it, so in the sketch the left edge is at x = −30 + 15 = −15 and the front at y = −20 − 7 = −27. The
        // hole is 10 mm inside each: (−5, −17), on the face 13 mm up.
        var (plate, holes) = await HoleDrawnOnAPlate();
        var moved = Node("op.move", ("shape", Ref(plate)), ("by", Vector(15, -7, 3))).Named("moved");
        Node Of(Node n) => SketchNodes.With(n, SketchNodes.NodesOf(n).Single(e => e.Name == "left").Id, e => e.WithArgument(ModelEdges.Of, ((Selector)e.Arguments[ModelEdges.Of]) with { Of = Ref(moved) }));
        var on = Of(holes);
        on = SketchNodes.With(on, SketchNodes.NodesOf(on).Single(e => e.Name == "front").Id, e => e.WithArgument(ModelEdges.Of, ((Selector)e.Arguments[ModelEdges.Of]) with { Of = Ref(moved) }));
        on = on.WithArgument("plane", ((Selector)on.Arguments["plane"]) with { Of = Ref(moved) });
        var results = await Results(Linked(plate, moved, on));
        Near(-5, -17, 13, Centre(results[on.Id], "hole"));
        Assert.DoesNotContain(results[on.Id].Warnings, w => w.Code == ConstrainedSketches.SideChanged);
    }

    [Fact]
    public async Task A_hole_held_to_two_edges_still_follows_them_when_the_plate_grows()
    {
        // 100 × 80: the edges at x = −50 and y = −40, the hole at (−40, −30).
        var (plate, holes) = await HoleDrawnOnAPlate();
        var results = await Results(Linked(plate.WithArgument("length", Mm(100)).WithArgument("width", Mm(80)), holes));
        Near(-40, -30, 10, Centre(results[holes.Id], "hole"));
        Assert.DoesNotContain(results[holes.Id].Warnings, w => w.Code == ConstrainedSketches.SideChanged);
    }

    [Fact]
    public async Task A_hole_that_cant_keep_its_side_of_an_edge_is_said_naming_the_hole_and_the_edge()
    {
        // A hole fixed where it was drawn, (−20, −10), 10 mm inside the left edge (x = −30), measured from it. The plate
        // made 30 long: its left edge at x = −15, so the hole, which its fix holds at x = −20, is 5 mm outside it, on the
        // other side. Nothing can put it back: said, never quietly shown.
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("left", Edge(plate, TopLeft))],
            "circle hole (-20, -10) 3", "fix hole.center", "distance hole.center left", "radius hole = 3 mm");
        var graph = await Filled(Linked(plate, holes));
        var drawn = Redrawn(graph.Nodes[1], await Results(graph));
        var results = await Results(Linked(graph.Nodes[0].WithArgument("length", Mm(30)), drawn));
        Near(-20, -10, 10, Centre(results[drawn.Id], "hole"));
        var said = Assert.Single(results[drawn.Id].Warnings, w => w.Code == ConstrainedSketches.SideChanged);
        Assert.StartsWith("hole is now on the other side of left", said.Message, StringComparison.Ordinal);
    }
    // ----- The second review's cases (the directing session's design after it): one start, one solve, an honest check

    /// <summary>A sketch on a 60 × 40 plate's top holding these model edges and lines, worked out, then stored as sketch mode
    /// stores it (its snapshot: every position and every model edge's place from that solve).</summary>
    private static async Task<(Node Plate, Node Sketch)> DrawnOnAPlate(IEnumerable<(string Name, string Steps)> edges, params string[] lines)
    {
        var plate = Plate(60, 40);
        var graph = await Filled(Linked(plate, Sketched(plate, edges.Select(e => (e.Name, Edge(plate, e.Steps))), lines)));
        var results = await Results(graph);
        Assert.IsType<SketchValue>(results[graph.Nodes[1].Id]);
        return (graph.Nodes[0], Redrawn(graph.Nodes[1], results));
    }

    private static GroupValue Part(Value sketch, string name) => Assert.IsType<GroupValue>(Assert.IsType<SketchValue>(sketch).Parts[name]);

    private static VectorValue At(Value sketch, string name, string point) => Assert.IsType<VectorValue>(Part(sketch, name).Named[point]);

    private static void NoSideChanged(Value sketch) => Assert.DoesNotContain(sketch.Warnings, w => w.Code == ConstrainedSketches.SideChanged);

    [Fact]
    public async Task A_rectangle_held_to_the_left_edge_and_to_the_origin_keeps_both_when_the_plate_grows()
    {
        // Fault 1. On the 60 plate the left edge is at x = −30: the rectangle's left side 10 mm in, at −20; its right side
        // 5 mm right of the origin, at 5. The plate made 140: the left edge at −70, so the left side starts 40 further left,
        // at −60, and the right side, held to the origin alone, starts where it was drawn, and stays at 5 (not −5).
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft)],
            "line b (-20, -10) (5, -10)", "line r (5, -10) (5, 10)", "line t (5, 10) (-20, 10)", "line l (-20, 10) (-20, -10)",
            "coincident b.end r.start", "coincident r.end t.start", "coincident t.end l.start", "coincident l.end b.start",
            "horizontal b", "horizontal t", "vertical r", "vertical l",
            "distance l left = 10 mm", "hdistance origin r.start = 5 mm", "vdistance origin b.start = 10 mm", "length r = 20 mm");
        var results = await Results(Linked(plate.WithArgument("length", Mm(140)), sketch));
        var drawn = results[sketch.Id];
        Near(-60, 10, 10, At(drawn, "l", "start"));
        Near(5, -10, 10, At(drawn, "r", "start"));
        NoSideChanged(drawn);
    }

    [Fact]
    public async Task A_line_held_parallel_to_an_edge_and_placed_from_the_origin_stays_where_the_origin_puts_it()
    {
        // Fault 2. Parallel fixes no position, so nothing is moved by the plate growing to 140: m stays at x = 5.
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft)],
            "line m (5, -10) (5, 10)", "parallel m left", "hdistance origin m.start = 5 mm", "vdistance origin m.start = 10 mm", "length m = 20 mm");
        var drawn = (await Results(Linked(plate.WithArgument("length", Mm(140)), sketch)))[sketch.Id];
        Near(5, -10, 10, At(drawn, "m", "start"));
        Near(5, 10, 10, At(drawn, "m", "end"));
        NoSideChanged(drawn);
    }

    [Fact]
    public async Task A_rib_whose_ends_are_held_to_two_edges_follows_each_end_to_its_own()
    {
        // Fault 4. From (−20, 0) to (20, 0), 10 mm in from the left (−30) and the right (30). The plate made 30 long: the
        // edges at −15 and 15, so the start starts 15 to the right and the end 15 to the left: (−5, 0) to (5, 0).
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft), ("right", TopRight)],
            "line rib (-20, 0) (20, 0)", "distance rib.start left = 10 mm", "distance rib.end right = 10 mm", "horizontal rib", "horizontal rib.start origin");
        var drawn = (await Results(Linked(plate.WithArgument("length", Mm(30)), sketch)))[sketch.Id];
        Near(-5, 0, 10, At(drawn, "rib", "start"));
        Near(5, 0, 10, At(drawn, "rib", "end"));
        NoSideChanged(drawn);
    }

    [Fact]
    public async Task A_hole_held_to_two_edges_follows_the_left_one_when_a_step_is_joined_on_the_left()
    {
        // A step 20 × 40 × 10 joined against the plate's left end (x from −50 to −30), level with its top: the top face's
        // left edge is now at x = −50, its front still at y = −20, so the hole 10 mm in from each is at (−40, −10).
        var (plate, holes) = await HoleDrawnOnAPlate();
        var step = Node("part.box", ("length", Mm(20)), ("width", Mm(40)), ("height", Mm(10)));
        var placed = Node("op.move", ("shape", Ref(step)), ("by", Vector(-40, 0, 0)));
        var joined = Node("op.join", ("target", Ref(plate)), ("tool", Ref(placed))).Named("joined");
        var results = await Results(Linked(plate, step, placed, joined, Repointed(holes, joined)));
        Near(-40, -10, 10, Centre(results[holes.Id], "hole"));
        NoSideChanged(results[holes.Id]);
    }

    [Fact]
    public async Task A_point_on_the_left_edge_and_held_from_the_front_follows_both_when_the_plate_shrinks()
    {
        // On the left edge, at y = −10 (10 mm from the front). The plate made 30 × 16: on the left edge at x = −15, and 10 mm
        // from the front, now at −8: (−15, 2). Only the distance moves the start, across the front; on fixes no side.
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft), ("front", TopFront)],
            "point p (-30, -10)", "on p left", "distance p front = 10 mm");
        var drawn = (await Results(Linked(plate.WithArgument("length", Mm(30)).WithArgument("width", Mm(16)), sketch)))[sketch.Id];
        Near(-15, 2, 10, At(drawn, "p", "at"));
        NoSideChanged(drawn);
    }

    [Fact]
    public async Task A_line_at_an_angle_to_the_front_with_its_start_held_to_two_edges_is_loud_where_its_end_starts_behind_it()
    {
        // From 10 mm in from the left and front, 10 long at 30° to the front edge: on the 60 × 40 plate from (−20, −10) to
        // (−20 + 10cos30, −10 + 10sin30) = (−11.340, −5). Grown to 100 × 80, its start starts at (−40, −30), 20 left and 20
        // down, its end where it was drawn: the line starts running up and to the right still, at atan(25/28.66) = 41°, and
        // the solve takes it to (−40, −30) to (−31.340, −25).
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft), ("front", TopFront)],
            "line s (-20, -10) (-11.34, -5)", "distance s.start left = 10 mm", "distance s.start front = 10 mm", "angle front s = 30°", "length s = 10 mm");
        var grown = (await Results(Linked(plate.WithArgument("length", Mm(100)).WithArgument("width", Mm(80)), sketch)))[sketch.Id];
        Near(-40, -30, 10, At(grown, "s", "start"));
        Near(-31.340, -25, 10, Round(At(grown, "s", "end")));
        NoSideChanged(grown);

        // The second review's case, the plate made 30 × 16: the start starts at (−5, 2), 15 right and 12 up, and only it
        // (the design moves no other point of the line); the end starts where it was drawn, (−11.340, −5), behind the start,
        // so the line starts running down to the left, at 228°, nearer 210° than 30°, and the solve meets the angle the
        // opposite way round. Kerf says so, and the sketch is that error, naming the angle: loud, never the line quietly
        // reversed. (Where it would be: (−5, 2) to (3.660, 7).)
        var shrunk = Assert.IsType<ErrorValue>((await Results(Linked(plate.WithArgument("length", Mm(30)).WithArgument("width", Mm(16)), sketch)))[sketch.Id]);
        Assert.Contains("angle1", shrunk.Message, StringComparison.Ordinal);
        Assert.Contains("the opposite way round", shrunk.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hole_held_from_the_left_edge_and_from_the_origin_keeps_both_when_the_plate_shrinks()
    {
        // 10 mm from the left edge and 25 mm from the origin: on the 60 plate at (−20, −√(25² − 20²)) = (−20, −15). The plate
        // made 30 long: x = −5, and y = −√(25² − 5²) = −24.495, still below the origin, as a distance between points has no
        // side and the solve goes from (−5, −15).
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft)],
            "circle hole (-20, -15) 3", "distance hole.center left = 10 mm", "distance hole.center origin = 25 mm", "radius hole = 3 mm");
        var drawn = (await Results(Linked(plate.WithArgument("length", Mm(30)), sketch)))[sketch.Id];
        Near(-5, -24.495, 10, Round(Centre(drawn, "hole")));
        NoSideChanged(drawn);
    }

    [Fact]
    public async Task A_hole_that_goes_across_the_origin_says_so_naming_the_hole_and_the_origin()
    {
        // 10 mm from the left edge, level with the origin, measured from it (driven): on the 60 plate at (−20, 0), left of the
        // origin. The plate made 10 long: its left edge at −5, so the hole is at (5, 0), right of the origin, where nothing
        // could keep it. Said, with what to do, never quietly shown as the hole the maker drew.
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft)],
            "circle hole (-20, 0) 3", "distance hole.center left = 10 mm", "horizontal hole.center origin", "hdistance origin hole.center", "radius hole = 3 mm");
        var drawn = (await Results(Linked(plate.WithArgument("length", Mm(10)), sketch)))[sketch.Id];
        Near(5, 0, 10, Centre(drawn, "hole"));
        var said = Assert.Single(drawn.Warnings, w => w.Code == ConstrainedSketches.SideChanged);
        Assert.StartsWith("hole is now on the other side of the origin from where it was drawn (to its left)", said.Message, StringComparison.Ordinal);
        Assert.Contains("Look at hole", said.Try, StringComparison.Ordinal);
    }

    /// <summary>A sketch whose model edges, and whose plane, select of <paramref name="of"/>: the same selectors of another
    /// node, keeping what they remember, as D2's rule 3 leaves them when a step is added before the sketch.</summary>
    private static Node Repointed(Node sketch, Node of)
    {
        foreach (var edge in SketchNodes.NodesOf(sketch).Where(ModelEdges.Is))
        {
            sketch = SketchNodes.With(sketch, edge.Id, e => e.WithArgument(ModelEdges.Of, ((Selector)e.Arguments[ModelEdges.Of]) with { Of = Ref(of) }));
        }

        return sketch.Arguments.GetValueOrDefault("plane") is Selector plane ? sketch.WithArgument("plane", plane with { Of = Ref(of) }) : sketch;
    }
}
