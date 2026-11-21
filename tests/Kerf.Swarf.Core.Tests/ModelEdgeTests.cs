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
/// with the edge when the part changes, the sketch following it there step by step (D11, C20). The figures are worked by hand
/// in each test.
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

    // ----- A line's ends are named by its direction (the directing session's decision of 21 November 2026, D11)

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
        var drawn = await Results(await Filled(Linked(plate, before)));
        Near(-30, -20, 10, Centre(drawn[before.Id], "peg"));

        // Drawn on the plate and stored so, then the change made under it: the stored direction (upward) names the ends.
        // (The sketch on the changed part is made afresh, so its selectors remember that part, and given the snapshot.)
        var stored = Redrawn(before, drawn);
        var after = SketchNodes.Add(ModelEdges.Add(PlateOf(made), Edge(made, TopLeft), "left").Sketch, lines).Sketch!.Named("pegs");
        var filled = await Filled(Linked([.. nodes, after]));
        var sketch = WithSnapshotOf(filled.Nodes[^1], stored);
        var results = await Results(filled with { Nodes = filled.Nodes.SetItem(filled.Nodes.Count - 1, sketch) });
        Near(x, -20, 10, Centre(results[sketch.Id], "peg"));
        Quiet(results[sketch.Id]);
        Solved($"peg after a {change}", results, sketch);
    }

    // A sketch given another's snapshot, node by node by name: each geometry's positions, each model edge's stored place.
    private static Node WithSnapshotOf(Node sketch, Node stored)
    {
        foreach (var node in SketchNodes.NodesOf(sketch).Where(SketchNodes.IsGeometry))
        {
            var from = SketchNodes.NodesOf(stored).Single(n => n.Name == node.Name);
            sketch = SketchNodes.With(sketch, node.Id, n => from.Arguments.Where(a => a.Key != ModelEdges.Of).Aggregate(n, (e, a) => e.WithArgument(a.Key, a.Value)));
        }

        return sketch;
    }

    // A bar on XY, turned about Z by an angle, and a sketch on XY written in holding its top left edge as "side", a peg held
    // to side.start: drawn at 0° and stored so (as sketch mode stores it).
    private static async Task<(Node Bar, Node Turned, Node Pegs, Node Side)> PegOnABar(double length = 10, double width = 40)
    {
        var bar = Node("part.box", ("length", Mm(length)), ("width", Mm(width)), ("height", Mm(5))).Named("bar");
        var turned = Node("op.rotate", ("shape", Ref(bar)), ("axis", AxisOf("Z")), ("angle", Deg(0))).Named("turned");
        var (x, y) = (-length / 2, -width / 2);
        var sketch = SketchNodes.Add(ModelEdges.Add(Node(Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes)),
                Edge(turned, ".GroupBy(Axis.Z).Last().Where(GeomType.Line).GroupBy(Axis.X).First()"), "side").Sketch,
            [FormattableString.Invariant($"circle peg ({x}, {y}) 1"), "coincident peg.center side.start", "radius peg = 1 mm"]).Sketch!.Named("pegs");
        var graph = await Filled(Linked(bar, turned, sketch));
        var results = await Results(graph);
        Near(x, y, 0, Centre(results[sketch.Id], "peg"));
        var drawn = Redrawn(graph.Nodes[2], results);
        var side = SketchNodes.NodesOf(drawn).Single(n => n.Name == "side");
        Assert.Equal((x, y, x, -y), Ends(ModelEdges.Projection.Stored(side)!));
        return (graph.Nodes[0], graph.Nodes[1], drawn, side);
    }

    private static (double, double, double, double) Ends(ModelEdges.Projection p) =>
        (Math.Round(p.Points[0].X, 3) + 0.0, Math.Round(p.Points[0].Y, 3) + 0.0, Math.Round(p.Points[1].X, 3) + 0.0, Math.Round(p.Points[1].Y, 3) + 0.0);

    [Fact]
    public async Task A_hair_of_turn_swaps_no_ends_the_peg_held_to_the_start_stays_where_it_was_and_nothing_is_said()
    {
        // Turned by 0.00001°, the edge's upper end is the further left by about 7e-6 mm, so the rule for a new model edge
        // (smaller x) would make it the start and take the peg to (−5, 20). The stored direction decides: the edge still runs
        // upward, so the start is still the lower end, and the peg at (−5, −20), to well within a thousandth.
        var (bar, turned, pegs, side) = await PegOnABar();
        var results = await Results(Linked(bar, turned.WithArgument("angle", Deg(0.00001)), pegs));
        var centre = Centre(results[pegs.Id], "peg");
        Assert.True(Math.Abs(centre.X + 5) < 1e-3 && Math.Abs(centre.Y + 20) < 1e-3, $"({centre.X}, {centre.Y})");
        Quiet(results[pegs.Id]);
        Assert.Empty(results[side.Id].Warnings);
    }

    [Fact]
    public async Task A_line_turned_past_upright_keeps_its_ends_by_its_direction_whichever_has_the_smaller_x()
    {
        // Turned 10° anticlockwise: the lower end (−5, −20) goes to (−5cos10 + 20sin10, −5sin10 − 20cos10) = (−1.451, −20.564),
        // the upper to (−5cos10 − 20sin10, −5sin10 + 20cos10) = (−8.397, 18.828), now the further left, so the rule for a new
        // model edge would make it the start. The edge still runs within a quarter turn of upward from the lower end, so that
        // is the start, and the peg with it.
        var (bar, turned, pegs, side) = await PegOnABar();
        var results = await Results(Linked(bar, turned.WithArgument("angle", Deg(10)), pegs));
        Near(-1.451, -20.564, 0, Round(Centre(results[pegs.Id], "peg")));
        Assert.Equal((-1.451, -20.564, -8.397, 18.828), Ends(ModelEdges.Projection.From(results[side.Id])!));
        Quiet(results[pegs.Id], BuiltIn.SelectionChanged);
    }

    [Fact]
    public async Task A_peg_on_the_end_of_a_short_edge_that_turns_further_than_its_own_length_follows_that_end()
    {
        // The third review's fault 2. A bar 60 × 10, its left short edge "side" from (−30, −5) to (−30, 5), the peg on its
        // start. Turned 30° anticlockwise, that end goes to (−30cos30 + 5sin30, −30sin30 − 5cos30) = (−23.481, −19.330); the
        // edge's middle has moved 15.5 mm, further than its own 10 mm length, so naming the ends by nearness took the other
        // corner, (−28.481, −10.670). By direction the start is the end it was, and the sketch follows it there.
        var (bar, turned, pegs, _) = await PegOnABar(60, 10);
        var results = await Results(Linked(bar, turned.WithArgument("angle", Deg(30)), pegs));
        Near(-23.481, -19.330, 0, Round(Centre(results[pegs.Id], "peg")));
        Quiet(results[pegs.Id], BuiltIn.SelectionChanged);
        Solved("bar turned 30°", results, pegs);
    }

    [Fact]
    public async Task An_edge_turned_further_than_45_degrees_says_its_ends_may_have_changed_places()
    {
        // The 60 × 10 bar turned 60°: its left short edge is still the leftmost (its middle at (−15, −25.981)), its lower end
        // at (−30cos60 + 5sin60, −30sin60 − 5cos60) = (−10.670, −28.481). The edge can't tell a turn of 60° from one of 120°
        // the other way, so the start is the end that keeps it within a quarter turn of upward, and it says, once, that its
        // ends may have changed places; the sketch carries it.
        var (bar, turned, pegs, side) = await PegOnABar(60, 10);
        var results = await Results(Linked(bar, turned.WithArgument("angle", Deg(60)), pegs));
        Near(-10.670, -28.481, 0, Round(Centre(results[pegs.Id], "peg")));
        Solved("bar turned 60°", results, pegs);
        var said = Assert.Single(results[side.Id].Warnings, w => w.Code == ModelEdges.TurnedFar);
        Assert.StartsWith("side has turned a long way since the sketch was last drawn (more than 45°), so its ends may have changed places", said.Message, StringComparison.Ordinal);
        Assert.Contains(results[pegs.Id].Warnings, w => w.Code == ModelEdges.TurnedFar && w.RaisedAt == side.Id);
    }

    [Fact]
    public void A_line_turned_exactly_a_quarter_is_named_by_the_rule_and_said()
    {
        // An edge stored from (0, −20) to (0, 20), upward, now turned a quarter about its middle: from (20, 0) to (−20, 0),
        // across. Its direction can't tell which end was the start, so the rule for a new model edge does (the end with the
        // smaller x, (−20, 0)), and the model edge says so, loud, naming itself.
        var stored = new ModelEdges.Projection("line", [new Kerf.Geometry.Point2D(0, -20), new Kerf.Geometry.Point2D(0, 20)]);
        var edge = Kerf.Topology.Edge.MakeLine(new Kerf.Geometry.Point3D(20, 0, 0), new Kerf.Geometry.Point3D(-20, 0, 0));
        var value = ModelEdges.Project(new EdgesValue(new Kerf.Modeling.ShapeList<Kerf.Topology.Edge>([edge]), edge), PlaneValue.Named("XY")!, stored, "side");
        Assert.Equal((-20, 0, 20, 0), Ends(ModelEdges.Projection.From(value)!));
        var said = Assert.Single(value.Warnings);
        Assert.Equal(ModelEdges.EndsUnclear, said.Code);
        Assert.StartsWith("side has turned a quarter turn since the sketch was last drawn", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_slide_of_any_length_swaps_no_ends()
    {
        // The third review's fault 3: an edge stored from (−30, −20) to (−30, 20) slid 70 to the left, or 45 up, further than
        // its own length. Each end is as near the other's old place as its own, so nearness tied; the direction doesn't.
        var stored = new SketchFollow.Was("left", Start: new(-30, -20), End: new(-30, 20));
        Assert.Equal((new Kerf.Geometry.Point2D(-100, -20), new Kerf.Geometry.Point2D(-100, 20), false, false),
            SketchFollow.Ends(new(-100, 20), new(-100, -20), stored));
        Assert.Equal((new Kerf.Geometry.Point2D(-30, 25), new Kerf.Geometry.Point2D(-30, 65), false, false),
            SketchFollow.Ends(new(-30, 65), new(-30, 25), stored));
    }

    // ----- The sketch follows its model edges step by step (the directing session's design, 21 November 2026)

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

    // A hole 10 mm in from the plate's left and front top edges, stored at (−20, −10).
    private static Task<(Node Plate, Node Holes)> HoleDrawnOnAPlate() =>
        DrawnOnAPlate([("left", TopLeft), ("front", TopFront)],
            "circle hole (-20, -10) 3", "distance hole.center left = 10 mm", "distance hole.center front = 10 mm", "radius hole = 3 mm");

    // The plate grown or shrunk, the sketch on it worked out.
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Sized(Node plate, Node sketch, double length, double width) =>
        await Results(Linked(plate.WithArgument("length", Mm(length)).WithArgument("width", Mm(width)), sketch));

    // The plate moved under the sketch, the sketch (its model edges and its plane) on the moved plate, worked out: the sketch
    // is on its top face, placed from the model's origin dropped onto it, so in the sketch the plate's edges move by (x, y).
    private static async Task<(IReadOnlyDictionary<NodeId, Value> Results, Node Sketch)> Moved(Node plate, Node sketch, double x, double y, double z)
    {
        var moved = Node("op.move", ("shape", Ref(plate)), ("by", Vector(x, y, z))).Named("moved");
        var on = Repointed(sketch, moved);
        return (await Results(Linked(plate, moved, on)), on);
    }

    private static GroupValue Part(Value sketch, string name) => Assert.IsType<GroupValue>(Assert.IsType<SketchValue>(sketch).Parts[name]);

    private static VectorValue At(Value sketch, string name, string point) => Assert.IsType<VectorValue>(Part(sketch, name).Named[point]);

    // Nothing said but, where it is, that something is free (and, for a bar turned, that its selector now selects an edge
    // that has moved, which is the selector's to say): no warning of following, of an edge, or of Kerf's.
    private static void Quiet(Value sketch, params string[] also) =>
        Assert.True(sketch.Warnings.All(w => w.Code == ConstrainedSketches.NotFullyConstrained || also.Contains(w.Code)),
            string.Join(" | ", sketch.Warnings.Select(w => $"{w.Code}: {w.Message}")));

    // How many solves the sketch took where the results put its model edges, written to the test's output (for the record of
    // the work: the largest any case needs), and checked within the bound.
    private static int Solved(string what, IReadOnlyDictionary<NodeId, Value> results, Node sketch)
    {
        var solves = SketchInput.Of(sketch, null, results.GetValueOrDefault).Input!.Solve(new Dictionary<string, Value>()).Solves;
        TestContext.Current.TestOutputHelper?.WriteLine($"{what}: {solves} solves");
        Assert.InRange(solves, 1, SketchFollow.MostSolves + 1);
        return solves;
    }

    [Fact]
    public async Task A_hole_held_to_two_edges_follows_them_when_the_plate_shrinks_grows_moves_and_slides()
    {
        // 30 × 16: the left edge at −15, the front at −8, both past the hole as drawn: the hole 10 mm inside each, (−5, 2).
        // 100 × 80: (−40, −30). Moved by (15, −7, 3): the edges at −15 and −27, the hole at (−5, −17), on the face 13 up.
        // Slid by (−70, 0) or (0, 45), further than the left edge's own length (the third review's fault 3): (−90, −10) and
        // (−20, 35). Nothing said in any.
        var (plate, holes) = await HoleDrawnOnAPlate();
        var shrunk = await Sized(plate, holes, 30, 16);
        Near(-5, 2, 10, Centre(shrunk[holes.Id], "hole"));
        Quiet(shrunk[holes.Id]);
        Solved("two-edge hole shrunk 30 × 16", shrunk, holes);

        var grown = await Sized(plate, holes, 100, 80);
        Near(-40, -30, 10, Centre(grown[holes.Id], "hole"));
        Quiet(grown[holes.Id]);
        Solved("two-edge hole grown 100 × 80", grown, holes);

        foreach (var (x, y, z, at) in new[] { (15.0, -7.0, 3.0, (-5.0, -17.0, 13.0)), (-70, 0, 0, (-90, -10, 10)), (0, 45, 0, (-20, 35, 10)) })
        {
            var (results, on) = await Moved(plate, holes, x, y, z);
            Near(at.Item1, at.Item2, at.Item3, Centre(results[on.Id], "hole"));
            Quiet(results[on.Id]);
            Solved($"two-edge hole moved ({x}, {y}, {z})", results, on);
        }
    }

    [Fact]
    public async Task A_hole_held_level_with_and_10_mm_from_an_edges_end_stays_on_the_plate()
    {
        // The third review's fault 1. Drawn at (−20, −20), 10 mm from left.start (−30, −20) and level with it: a distance
        // between two points has two answers, (−20, −20) and (−40, −20). Moved by (15, −7, 3): left.start at (−15, −27), and
        // followed there the hole is at (−5, −27), on the plate (not (−25, −27), outside it). Shrunk to 30 × 16: left.start
        // at (−15, −8), the hole at (−5, −8).
        var (plate, holes) = await DrawnOnAPlate([("left", TopLeft)],
            "circle hole (-20, -20) 2", "distance hole.center left.start = 10 mm", "horizontal hole.center left.start", "radius hole = 2 mm");
        var (moved, on) = await Moved(plate, holes, 15, -7, 3);
        Near(-5, -27, 13, Centre(moved[on.Id], "hole"));
        Quiet(moved[on.Id]);
        Solved("fault 1's hole moved", moved, on);

        var shrunk = await Sized(plate, holes, 30, 16);
        Near(-5, -8, 10, Centre(shrunk[holes.Id], "hole"));
        Quiet(shrunk[holes.Id]);
        Solved("fault 1's hole shrunk", shrunk, holes);
    }

    [Fact]
    public async Task A_hole_held_15_mm_from_a_bosss_rim_centre_follows_the_boss_on_the_same_side()
    {
        // A boss 12 across at the origin, its top rim seen on XY a circle about (0, 0); a hole drawn at (15, 0), 15 mm from
        // the rim's centre and level with it. The boss moved to (40, 0): the hole at (55, 0), not (25, 0).
        var boss = Node("part.cylinder", ("diameter", Mm(12)), ("height", Mm(20))).Named("post");
        var moved = Node("op.move", ("shape", Ref(boss)), ("by", Vector(0, 0, 0))).Named("boss");
        var sketch = ModelEdges.Add(Node(Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes)), Edge(moved, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()"), "rim").Sketch;
        var holes = SketchNodes.Add(sketch, ["circle hole (15, 0) 2", "distance hole.center rim.center = 15 mm", "horizontal hole.center rim.center", "radius hole = 2 mm"]).Sketch!.Named("holes");
        var graph = await Filled(Linked(boss, moved, holes));
        var stored = Redrawn(graph.Nodes[2], await Results(graph));
        var results = await Results(Linked(graph.Nodes[0], graph.Nodes[1].WithArgument("by", Vector(40, 0, 0)), stored));
        Near(55, 0, 0, Centre(results[stored.Id], "hole"));
        Quiet(results[stored.Id]);
        Solved("boss's hole", results, stored);
    }

    [Fact]
    public async Task A_rectangle_held_to_the_left_edge_and_to_the_origin_keeps_both_when_the_plate_grows()
    {
        // On the 60 plate the left edge is at x = −30: the rectangle's left side 10 mm in, at −20; its right side 5 mm right
        // of the origin, at 5. The plate made 140: the left edge at −70, so the left side is at −60, and the right side, held
        // to the origin alone, stays at 5.
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft)],
            "line b (-20, -10) (5, -10)", "line r (5, -10) (5, 10)", "line t (5, 10) (-20, 10)", "line l (-20, 10) (-20, -10)",
            "coincident b.end r.start", "coincident r.end t.start", "coincident t.end l.start", "coincident l.end b.start",
            "horizontal b", "horizontal t", "vertical r", "vertical l",
            "distance l left = 10 mm", "hdistance origin r.start = 5 mm", "vdistance origin b.start = 10 mm", "length r = 20 mm");
        var results = await Sized(plate, sketch, 140, 40);
        Near(-60, 10, 10, At(results[sketch.Id], "l", "start"));
        Near(5, -10, 10, At(results[sketch.Id], "r", "start"));
        Quiet(results[sketch.Id]);
        Solved("rectangle grown to 140", results, sketch);
    }

    [Fact]
    public async Task A_line_held_parallel_to_an_edge_and_placed_from_the_origin_stays_where_the_origin_puts_it()
    {
        // Parallel fixes no position, so nothing moves m when the plate grows to 140: it stays at x = 5.
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft)],
            "line m (5, -10) (5, 10)", "parallel m left", "hdistance origin m.start = 5 mm", "vdistance origin m.start = 10 mm", "length m = 20 mm");
        var results = await Sized(plate, sketch, 140, 40);
        Near(5, -10, 10, At(results[sketch.Id], "m", "start"));
        Near(5, 10, 10, At(results[sketch.Id], "m", "end"));
        Quiet(results[sketch.Id]);
        Solved("parallel line grown to 140", results, sketch);
    }

    [Fact]
    public async Task A_rib_whose_ends_are_held_to_two_edges_follows_each_end_to_its_own()
    {
        // From (−20, 0) to (20, 0), 10 mm in from the left (−30) and the right (30). The plate made 30 long: (−5, 0) to (5, 0).
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft), ("right", TopRight)],
            "line rib (-20, 0) (20, 0)", "distance rib.start left = 10 mm", "distance rib.end right = 10 mm", "horizontal rib", "horizontal rib.start origin");
        var results = await Sized(plate, sketch, 30, 40);
        Near(-5, 0, 10, At(results[sketch.Id], "rib", "start"));
        Near(5, 0, 10, At(results[sketch.Id], "rib", "end"));
        Quiet(results[sketch.Id]);
        Solved("rib shrunk to 30", results, sketch);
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
        Quiet(results[holes.Id]);
        Solved("step joined on the left", results, holes);
    }

    [Fact]
    public async Task A_point_on_the_left_edge_and_held_from_the_front_follows_both_when_the_plate_shrinks()
    {
        // On the left edge, at y = −10 (10 mm from the front). The plate made 30 × 16: on the left edge at x = −15, and 10 mm
        // from the front, now at −8: (−15, 2).
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft), ("front", TopFront)],
            "point p (-30, -10)", "on p left", "distance p front = 10 mm");
        var results = await Sized(plate, sketch, 30, 16);
        Near(-15, 2, 10, At(results[sketch.Id], "p", "at"));
        Quiet(results[sketch.Id]);
        Solved("point on the left shrunk", results, sketch);
    }

    [Fact]
    public async Task A_line_at_30_degrees_to_the_front_held_by_its_start_follows_the_plate_and_its_angle_changes_as_typed()
    {
        // From 10 mm in from the left and front, 10 long at 30° to the front edge: on the 60 × 40 plate from (−20, −10) to
        // (−20 + 10cos30, −10 + 10sin30) = (−11.340, −5). Grown to 100 × 80: (−40, −30) to (−31.340, −25). Shrunk to 30 × 16,
        // past the drawing (the third review's case, where one jump failed to solve): (−5, 2) to (3.660, 7).
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft), ("front", TopFront)],
            "line s (-20, -10) (-11.34, -5)", "distance s.start left = 10 mm", "distance s.start front = 10 mm", "angle front s = 30°", "length s = 10 mm");
        var grown = await Sized(plate, sketch, 100, 80);
        Near(-40, -30, 10, At(grown[sketch.Id], "s", "start"));
        Near(-31.340, -25, 10, Round(At(grown[sketch.Id], "s", "end")));
        Quiet(grown[sketch.Id]);
        Solved("30° line grown 100 × 80", grown, sketch);

        var shrunk = await Sized(plate, sketch, 30, 16);
        Near(-5, 2, 10, At(shrunk[sketch.Id], "s", "start"));
        Near(3.660, 7, 10, Round(At(shrunk[sketch.Id], "s", "end")));
        Quiet(shrunk[sketch.Id]);
        Solved("30° line shrunk 30 × 16", shrunk, sketch);

        // The third review's fault 4: the angle typed as −30°, nothing moved. One solve, as any sketch: (−20, −10) to
        // (−20 + 10cos30, −10 − 10sin30) = (−11.340, −15), and nothing said: a value the maker changed is no flip.
        var (turned, problem) = SketchNodes.WithText(sketch, SketchNodes.Text(sketch).Text.Replace("angle front s = 30°", "angle front s = -30°", StringComparison.Ordinal));
        Assert.Null(problem);
        var typed = await Results(Linked(plate, turned!));
        Near(-20, -10, 10, At(typed[sketch.Id], "s", "start"));
        Near(-11.340, -15, 10, Round(At(typed[sketch.Id], "s", "end")));
        Quiet(typed[sketch.Id]);
        Assert.Equal(1, Solved("30° line typed −30°", typed, turned!));
    }

    [Fact]
    public async Task A_hole_held_from_the_left_edge_and_from_the_origin_keeps_both_when_the_plate_shrinks()
    {
        // 10 mm from the left edge and 25 mm from the origin: on the 60 plate at (−20, −√(25² − 20²)) = (−20, −15). The plate
        // made 30 long: x = −5, and y = −√(25² − 5²) = −24.495, still below the origin.
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft)],
            "circle hole (-20, -15) 3", "distance hole.center left = 10 mm", "distance hole.center origin = 25 mm", "radius hole = 3 mm");
        var results = await Sized(plate, sketch, 30, 40);
        Near(-5, -24.495, 10, Round(Centre(results[sketch.Id], "hole")));
        Quiet(results[sketch.Id]);
        Solved("10 from left and 25 from origin shrunk", results, sketch);
    }

    [Fact]
    public async Task Horizontal_and_vertical_distances_from_an_edges_end_keep_their_side_when_the_plate_moves()
    {
        // 10 right of and 10 above left.start (−30, −20): at (−20, −10). Moved by (15, −7, 3): left.start at (−15, −27), the
        // hole at (−5, −17).
        var (plate, holes) = await DrawnOnAPlate([("left", TopLeft)],
            "circle hole (-20, -10) 2", "hdistance left.start hole.center = 10 mm", "vdistance left.start hole.center = 10 mm", "radius hole = 2 mm");
        var (results, on) = await Moved(plate, holes, 15, -7, 3);
        Near(-5, -17, 13, Centre(results[on.Id], "hole"));
        Quiet(results[on.Id]);
        Solved("hdistance and vdistance from left.start moved", results, on);
    }

    [Fact]
    public async Task A_chain_of_holes_keeps_its_order_when_the_plate_moves_and_when_it_shrinks()
    {
        // The first 10 in from the left and the front, (−20, −10); the second 15 to the right of it, level, (−5, −10). Moved
        // 40 to the right: (20, −10) and (35, −10). Shrunk to 20 × 12, the edges at −10 and −6: (0, 4) and (15, 4).
        var (plate, holes) = await DrawnOnAPlate([("left", TopLeft), ("front", TopFront)],
            "circle a (-20, -10) 2", "distance a.center left = 10 mm", "distance a.center front = 10 mm", "radius a = 2 mm",
            "circle b (-5, -10) 2", "hdistance a.center b.center = 15 mm", "horizontal a.center b.center", "radius b = 2 mm");
        var (moved, on) = await Moved(plate, holes, 40, 0, 0);
        Near(20, -10, 10, Centre(moved[on.Id], "a"));
        Near(35, -10, 10, Centre(moved[on.Id], "b"));
        Quiet(moved[on.Id]);
        Solved("chain of holes moved 40", moved, on);

        var shrunk = await Sized(plate, holes, 20, 12);
        Near(0, 4, 10, Centre(shrunk[holes.Id], "a"));
        Near(15, 4, 10, Centre(shrunk[holes.Id], "b"));
        Quiet(shrunk[holes.Id]);
        Solved("chain of holes shrunk 20 × 12", shrunk, holes);
    }

    [Fact]
    public async Task A_rectangle_held_by_one_corner_follows_the_corner_with_no_overhang()
    {
        // 20 × 10, its lower left corner 5 right of and 5 above left.start: from (−25, −15) to (−5, −5). The plate moved 40
        // to the right: from (15, −15) to (35, −5), the same way round.
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft)],
            "line b (-25, -15) (-5, -15)", "line r (-5, -15) (-5, -5)", "line t (-5, -5) (-25, -5)", "line l (-25, -5) (-25, -15)",
            "coincident b.end r.start", "coincident r.end t.start", "coincident t.end l.start", "coincident l.end b.start",
            "horizontal b", "horizontal t", "vertical r", "vertical l", "length b = 20 mm", "length r = 10 mm",
            "hdistance left.start b.start = 5 mm", "vdistance left.start b.start = 5 mm");
        var (results, on) = await Moved(plate, sketch, 40, 0, 0);
        Near(15, -15, 10, At(results[on.Id], "b", "start"));
        Near(35, -15, 10, At(results[on.Id], "b", "end"));
        Near(35, -5, 10, At(results[on.Id], "t", "start"));
        Near(15, -5, 10, At(results[on.Id], "t", "end"));
        Quiet(results[on.Id]);
        Solved("rectangle by one corner moved 40", results, on);
    }

    public static TheoryData<string, double, double, double, double> SlotCases => new()
    {
        // name, the plate's length and width, its move along x and y; the left end's centre is 10 right of and 20 above
        // left.start, the plate's left front corner.
        { "grown to 100 × 80", 100, 80, 0, 0 },
        { "moved by (15, −7)", 60, 40, 15, -7 },
        { "shrunk to 30 × 16", 30, 16, 0, 0 },
    };

    [Theory]
    [MemberData(nameof(SlotCases))]
    public async Task A_slot_held_by_one_ends_centre_keeps_its_shape(string name, double length, double width, double x, double y)
    {
        // A slot 20 between centres, radius 4, its left end's centre held 10 right of and 20 above left.start: on the 60 × 40
        // plate about (−20, 0) and (0, 0). Wherever left.start goes, (−L/2 + x, −W/2 + y), the left centre is 10 right of and
        // 20 above it, the right 20 further right, both radii 4, and the top line 4 above the centres.
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft)],
            "line top (-20, 4) (0, 4)", "arc e2 (0, 0) (0, -4) (0, 4)", "line bottom (0, -4) (-20, -4)", "arc e1 (-20, 0) (-20, 4) (-20, -4)",
            "coincident top.end e2.end", "coincident e2.start bottom.start", "coincident bottom.end e1.end", "coincident e1.start top.start",
            "tangent top e2", "tangent bottom e2", "tangent bottom e1", "tangent top e1", "equal e1 e2",
            "horizontal top", "length top = 20 mm", "radius e1 = 4 mm",
            "hdistance left.start e1.center = 10 mm", "vdistance left.start e1.center = 20 mm");
        var sized = plate.WithArgument("length", Mm(length)).WithArgument("width", Mm(width));
        var (results, on) = await Moved(sized, sketch, x, y, 0);
        var (cx, cy) = (-length / 2 + x + 10, -width / 2 + y + 20);
        Near(cx, cy, 10, At(results[on.Id], "e1", "center"));
        Near(cx + 20, cy, 10, At(results[on.Id], "e2", "center"));
        Near(cx, cy + 4, 10, At(results[on.Id], "top", "start"));
        Near(cx + 20, cy - 4, 10, At(results[on.Id], "bottom", "start"));
        Assert.Equal(4, Assert.IsType<NumberValue>(Part(results[on.Id], "e2").Named["radius"]).Number, 6);
        Quiet(results[on.Id]);
        Solved($"slot {name}", results, on);
    }

    [Fact]
    public async Task A_small_distance_from_an_edge_is_kept_over_a_long_move_within_the_bound()
    {
        // A hole 0.2 mm right of the left edge, level with the origin: (−29.8, 0). The plate moved 100 to the right: the
        // left edge at 70, the hole at (70.2, 0), still on the plate's side of it. The steps are made for the 0.2 mm, a
        // twentieth of a millimetre each, about 2,000 of them, within the bound.
        var (plate, holes) = await DrawnOnAPlate([("left", TopLeft)],
            "circle hole (-29.8, 0) 1", "distance hole.center left = 0.2 mm", "horizontal hole.center origin", "radius hole = 1 mm");
        var (results, on) = await Moved(plate, holes, 100, 0, 0);
        Near(70.2, 0, 10, Centre(results[on.Id], "hole"));
        Quiet(results[on.Id]);
        Assert.InRange(Solved("0.2 mm from an edge moved 100", results, on), 1, SketchFollow.MostSolves);
    }

    [Fact]
    public async Task Where_following_would_take_more_solves_than_the_bound_it_is_finished_in_one_go_and_said()
    {
        // A hole 0.1 mm from the left edge (the floor), the plate moved 300: steps of 0.025 mm would be 12,000, past the
        // bound. The sketch follows as far as the bound goes (about a third of the way, the edge near x = 72, the hole 0.1
        // right of it), then solves the rest in one go: from there the edge, now at 270, is on the hole's right, a distance
        // keeps the side it starts on, and the hole lands at (269.9, 0), outside the plate. That is why it is said: following
        // wasn't finished, and the hole went across the edge.
        var (plate, holes) = await DrawnOnAPlate([("left", TopLeft)],
            "circle hole (-29.9, 0) 1", "distance hole.center left = 0.1 mm", "horizontal hole.center origin", "radius hole = 1 mm");
        var (results, on) = await Moved(plate, holes, 300, 0, 0);
        Near(269.9, 0, 10, Centre(results[on.Id], "hole"));
        var said = Assert.Single(results[on.Id].Warnings, w => w.Code == ConstrainedSketches.NotFollowed);
        Assert.StartsWith("The sketch couldn't follow its model edges all the way", said.Message, StringComparison.Ordinal);
        Assert.Contains($"more than {SketchFollow.MostSolves} solves", said.Message, StringComparison.Ordinal);
        Assert.Contains("Open the sketch", said.Try, StringComparison.Ordinal);
        Assert.Contains(results[on.Id].Warnings, w => w.Code == ConstrainedSketches.SideChanged && w.Message.StartsWith("hole is now on the other side of left", StringComparison.Ordinal));
        Assert.Equal(SketchFollow.MostSolves + 1, Solved("bound reached", results, on));
    }

    [Fact]
    public async Task A_hole_fixed_where_it_was_drawn_that_the_edge_moves_past_is_said_naming_the_hole_and_the_edge()
    {
        // A hole fixed where it was drawn, (−20, −10), 10 mm inside the left edge (x = −30), measured from it (driven). The
        // plate made 30 long: its left edge at x = −15, so the hole, which its fix holds at x = −20, is 5 mm outside it, on
        // the other side: the edge went past it on the way. Said, never quietly shown.
        var plate = Plate(60, 40);
        var holes = Sketched(plate, [("left", Edge(plate, TopLeft))],
            "circle hole (-20, -10) 3", "fix hole.center", "distance hole.center left", "radius hole = 3 mm");
        var graph = await Filled(Linked(plate, holes));
        var drawn = Redrawn(graph.Nodes[1], await Results(graph));
        var results = await Sized(graph.Nodes[0], drawn, 30, 40);
        Near(-20, -10, 10, Centre(results[drawn.Id], "hole"));
        Solved("fixed hole the edge moves past", results, drawn);
        var said = Assert.Single(results[drawn.Id].Warnings, w => w.Code == ConstrainedSketches.SideChanged);
        Assert.StartsWith("hole is now on the other side of left from where it was drawn", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hole_that_goes_across_the_origin_says_so_naming_the_hole_and_where_it_is_now()
    {
        // 10 mm from the left edge, level with the origin, measured from it (driven): on the 60 plate at (−20, 0), left of the
        // origin. The plate made 10 long: its left edge at −5, so the hole is at (5, 0), now right of the origin. Said, with
        // where it is now and what to do.
        var (plate, sketch) = await DrawnOnAPlate([("left", TopLeft)],
            "circle hole (-20, 0) 3", "distance hole.center left = 10 mm", "horizontal hole.center origin", "hdistance origin hole.center", "radius hole = 3 mm");
        var results = await Sized(plate, sketch, 10, 40);
        Near(5, 0, 10, Centre(results[sketch.Id], "hole"));
        var said = Assert.Single(results[sketch.Id].Warnings, w => w.Code == ConstrainedSketches.SideChanged);
        Assert.StartsWith("hole is now on the other side of the origin (to its right, where it was drawn to its left)", said.Message, StringComparison.Ordinal);
        Assert.Contains("Open the sketch", said.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sketch_whose_model_edges_havent_moved_is_solved_once()
    {
        // As stored, nothing moved: one solve, as a sketch with no model edge has.
        var (plate, holes) = await HoleDrawnOnAPlate();
        var results = await Results(Linked(plate, holes));
        Near(-20, -10, 10, Centre(results[holes.Id], "hole"));
        Assert.Equal(1, Solved("unmoved", results, holes));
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

    private static VectorValue Round(VectorValue v) => new(Math.Round(v.X, 3) + 0.0, Math.Round(v.Y, 3) + 0.0, Math.Round(v.Z, 3) + 0.0);
}
