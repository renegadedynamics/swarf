using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The three steps Swarf applies itself (D5 of docs/format-4.md): the edges round some faces, a chain of edges that meet
/// smoothly, and the nearest to a point; and a step's axis taken from a node (D5, D10). In the file, in the evaluator,
/// in the check and in the export.
/// </summary>
public sealed class NewStepTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<Value> Last(Graph graph) => (await new Evaluator().Evaluate(graph, Token))[graph.Nodes[^1].Id];

    // A plate with a hole through it: its top face has an outer boundary of four lines and a hole's rim.
    private static Node Plate() => Box(40, 30, 10).Named("plate");

    private static (Node Plate, Node Bore, Node Drilled) Drilled()
    {
        var plate = Plate();
        var bore = Node("part.cylinder", ("diameter", Mm(6)), ("height", Mm(40)), ("align", new Literal(new ChoiceValue("centre")))).Named("bore");
        var drilled = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(bore))).Named("drilled");
        return (plate, bore, drilled);
    }

    private static Selector TopFace(Argument of) => Select("select.faces", of, ".GroupBy(Axis.Z).Last()");

    private static Selector EdgesOf(Argument of, EdgeLoop loop, string after = "") =>
        new(Selects.Edges, of, SelectorSteps.Of([new OfStep(TopFace(of), loop), .. SelectorSteps.Parse(after).Steps]), null);

    [Theory]
    [InlineData(EdgeLoop.All, 5, "circle+line")]
    [InlineData(EdgeLoop.Outer, 4, "line")]
    [InlineData(EdgeLoop.Holes, 1, "circle")]
    public async Task The_edges_round_a_face_are_all_of_them_its_outer_boundary_or_its_holes(EdgeLoop loop, int count, string types)
    {
        var (plate, bore, drilled) = Drilled();
        var edges = Assert.IsType<EdgesValue>(await Last(Linked(plate, bore, drilled, Node("select.edges", ("select", EdgesOf(Ref(drilled), loop))))));
        Assert.Equal(count, edges.Count);
        Assert.Equal(types, string.Join("+", edges.Now!.Types));
    }

    [Theory]
    [InlineData(false, EdgeLoop.All, 7, 0)]
    [InlineData(false, EdgeLoop.Outer, 6, 0)]
    [InlineData(false, EdgeLoop.Holes, 0, 0)]
    [InlineData(true, EdgeLoop.All, 8, 1)]
    [InlineData(true, EdgeLoop.Outer, 6, 0)]
    [InlineData(true, EdgeLoop.Holes, 1, 1)]
    public void Several_faces_are_taken_together_as_the_region_they_make(bool drilled, EdgeLoop loop, int count, int circles)
    {
        // A 40 × 30 × 10 box's top face and its side face at +X, which share the top's edge at x = 20: that edge is inside
        // the region the two make, so in neither its outside nor its openings, and in "all" once. The outside is the
        // top's other three edges and the side's other three. With a hole r3 through the middle, the top's rim is the
        // region's one opening.
        Part part = new Kerf.Modeling.Box(40, 30, 10);
        if (drilled)
        {
            part = part.Subtract(new Kerf.Modeling.Cylinder(3, 20)).Value;
        }

        var top = part.Faces().Single(f => f.GeometryKind == GeometryKind.Plane && Math.Abs(f.Center().Z - 5) < 1e-6);
        var side = part.Faces().Single(f => f.GeometryKind == GeometryKind.Plane && Math.Abs(f.Center().X - 20) < 1e-6);
        var faces = new FacesValue(new ShapeList<Kerf.Topology.Face>([top, side]), part);
        var edges = SwarfSteps.EdgesRound(part, new ShapeList<Kerf.Topology.Shape>(part.Edges().Select(e => e.AsShape())), new OfStep(new Literal(faces), loop));
        Assert.Equal(count, edges.Count);
        Assert.Equal(circles, edges.Count(e => e.GeometryKind == GeometryKind.Circle));
        var shared = part.Edges().Single(e => e.GeometryKind == GeometryKind.Line && Math.Abs(e.Center().X - 20) < 1e-6 && Math.Abs(e.Center().Z - 5) < 1e-6);
        Assert.Equal(loop == EdgeLoop.All, edges.Any(e => e.IsSame(shared)));
    }

    [Fact]
    public void A_ring_of_faces_round_a_gap_has_the_gap_as_its_opening_and_a_cylinders_side_both_rims_outside()
    {
        // A square frame of four bars, 40 mm across with a 20 mm gap, joined: its top is a ring of faces round the gap
        // (or one face with the gap as a hole, if Kerf merges them). Either way the gap's four edges are the region's
        // opening and every edge of its outside is on the frame's outer square. And a cylinder's side, whose two rims
        // are both its outer boundary (its seam inside it), has both outside and no opening.
        Part frame = Placement.At(new Kerf.Geometry.Point3D(0, 15, 0)) * new Kerf.Modeling.Box(40, 10, 4);
        frame = frame.Add(Placement.At(new Kerf.Geometry.Point3D(0, -15, 0)) * new Kerf.Modeling.Box(40, 10, 4)).Value
            .Add(Placement.At(new Kerf.Geometry.Point3D(15, 0, 0)) * new Kerf.Modeling.Box(10, 20, 4)).Value
            .Add(Placement.At(new Kerf.Geometry.Point3D(-15, 0, 0)) * new Kerf.Modeling.Box(10, 20, 4)).Value;
        var tops = frame.Faces().Where(f => f.GeometryKind == GeometryKind.Plane && Math.Abs(f.Center().Z - 2) < 1e-6).ToList();
        var opening = SwarfSteps.Region(tops, EdgeLoop.Holes);
        Assert.Equal(4, opening.Count);
        Assert.All(opening, e => Assert.True(Math.Abs(e.Center().X) <= 10 + 1e-6 && Math.Abs(e.Center().Y) <= 10 + 1e-6));
        Assert.All(SwarfSteps.Region(tops, EdgeLoop.Outer), e => Assert.True(Math.Abs(Math.Abs(e.Center().X) - 20) < 1e-6 || Math.Abs(Math.Abs(e.Center().Y) - 20) < 1e-6));

        Part cylinder = new Kerf.Modeling.Cylinder(5, 10);
        var round = cylinder.Faces().Single(f => f.GeometryKind == GeometryKind.Cylinder);
        Assert.Equal(2, SwarfSteps.Region([round], EdgeLoop.Outer).Count);
        Assert.Empty(SwarfSteps.Region([round], EdgeLoop.Holes));
        Assert.Equal(3, SwarfSteps.Region([round], EdgeLoop.All).Count); // its seam too
    }

    [Fact]
    public void A_hole_touching_the_outside_at_a_corner_is_still_an_opening()
    {
        // A 40 × 40 × 5 plate (z from -2.5 to 2.5) with a diamond hole whose corner touches the plate's edge at (20, 0): its
        // corners at (20, 0), (10, 10), (0, 0) and (10, -10). The top face's outer wire is five lines (the edge at x = 20
        // split where the corner touches), its hole's four. Joined by shared end points, the two became one loop and the
        // hole was outside; the face's own wires keep them apart at the corner where they touch.
        Part plate = new Kerf.Modeling.Box(40, 40, 5);
        var diamond = Placement.At(new Kerf.Geometry.Point3D(10, 0, 0)) * ((Part)new Kerf.Modeling.Box(10 * Math.Sqrt(2), 10 * Math.Sqrt(2), 20)).Rotated(Axis3D.ZAxis, Angle.FromDegrees(45));
        var touched = plate.Subtract(diamond).Value;
        var top = touched.Faces().Single(f => f.GeometryKind == GeometryKind.Plane && Math.Abs(f.Center().Z - 2.5) < 1e-6);
        Assert.Equal(2, top.Wires().Count);
        var outer = SwarfSteps.Region([top], EdgeLoop.Outer);
        Assert.Equal(5, outer.Count);
        Assert.All(outer, e => Assert.True(Math.Abs(Math.Abs(e.Center().X) - 20) < 1e-6 || Math.Abs(Math.Abs(e.Center().Y) - 20) < 1e-6));
        var holes = SwarfSteps.Region([top], EdgeLoop.Holes);
        Assert.Equal(4, holes.Count);
        Assert.All(holes, e => Assert.True(e.Center().X > 4.9 && e.Center().X < 15.1));
    }

    [Theory]
    [InlineData(EdgeLoop.Outer, 4, 0)]
    [InlineData(EdgeLoop.Holes, 1, 1)]
    [InlineData(EdgeLoop.All, 7, 2)]
    public void A_plates_top_taken_with_a_holes_wall_has_the_holes_bottom_rim_for_its_opening(EdgeLoop loop, int count, int circles)
    {
        // A 40 × 30 × 10 box (z from -5 to 5) with a hole r3 through its middle: its top face and the hole's wall taken
        // together. The hole's top rim lies between the two, so inside the region; its boundary is the top's four outer
        // lines and the hole's bottom rim, at z = -5 (the wall's seam is inside it too). Judged by 3D boxes, the rim's,
        // at the bottom, lay inside no other loop's (the top's is flat at z = 5), so it was outside. The loop of greatest
        // extent is the outside, and the rest openings, on a region that isn't flat as on one that is.
        Part part = ((Part)new Kerf.Modeling.Box(40, 30, 10)).Subtract(new Kerf.Modeling.Cylinder(3, 20)).Value;
        var top = part.Faces().Single(f => f.GeometryKind == GeometryKind.Plane && Math.Abs(f.Center().Z - 5) < 1e-6);
        var wall = part.Faces().Single(f => f.GeometryKind == GeometryKind.Cylinder);
        var edges = SwarfSteps.Region([top, wall], loop);
        Assert.Equal(count, edges.Count);
        Assert.Equal(circles, edges.Count(e => e.GeometryKind == GeometryKind.Circle));
        if (loop == EdgeLoop.Holes)
        {
            Assert.Equal(-5, edges[0].Center().Z, 6);
        }
    }

    [Fact]
    public async Task Top_edges_but_not_the_holes_rim_round_the_plate()
    {
        // D5's own example: "top edges, but not the hole's rim" is of the top face with the outer loop.
        var (plate, bore, drilled) = Drilled();
        var round = Node("op.fillet", ("edges", EdgesOf(Ref(drilled), EdgeLoop.Outer)), ("radius", Mm(2)));
        var rounded = Assert.IsType<PartValue>(await Last(Linked(plate, bore, drilled, round)));
        Assert.Equal(4 + 6 + 1, rounded.Part.Faces().Count); // four rounds added to the drilled plate's seven faces
    }

    [Fact]
    public async Task An_of_step_in_a_selector_of_faces_or_of_another_solids_faces_is_the_selectors_error()
    {
        var (plate, bore, drilled) = Drilled();
        var faces = new Selector(Selects.Faces, Ref(drilled), SelectorSteps.Of([new OfStep(TopFace(Ref(drilled)), EdgeLoop.All)]), null);
        var error = Assert.IsType<ErrorValue>(await Last(Linked(plate, bore, drilled, Node("select.faces", ("select", faces)))));
        Assert.Contains("selects edges, and this selector selects faces", error.Message);

        var other = new Selector(Selects.Edges, Ref(drilled), SelectorSteps.Of([new OfStep(TopFace(Ref(plate)), EdgeLoop.All)]), null);
        var another = Assert.IsType<ErrorValue>(await Last(Linked(plate, bore, drilled, Node("select.edges", ("select", other)))));
        Assert.Contains("another shape's", another.Message);
    }

    [Fact]
    public async Task A_chain_carries_an_edge_on_along_the_edges_that_meet_it_smoothly()
    {
        // A box with its upright edges rounded: one straight top edge, chained, is the whole top outline, its four lines
        // and the four arcs between them. A plain box's top edge meets its neighbours at corners, and stays alone.
        var plate = Plate();
        var round = Node("op.fillet", ("edges", Select("select.edges", Ref(plate), ".ParallelTo(Axis.Z)")), ("radius", Mm(3))).Named("round");
        var one = ".GroupBy(Axis.Z).Last().Where(GeomType.Line).GroupBy(Axis.X).Last()";
        var chained = Assert.IsType<EdgesValue>(await Last(Linked(plate, round, Selecting("select.edges", Ref(round), one + ".Chain()"))));
        Assert.Equal(8, chained.Count);
        Assert.Equal(["circle", "line"], chained.Now!.Types);

        var alone = Assert.IsType<EdgesValue>(await Last(Linked(plate, Selecting("select.edges", Ref(plate), one + ".Chain()"))));
        Assert.Equal(1, alone.Count);
    }

    [Fact]
    public async Task Near_keeps_the_nearest_and_a_tie_is_an_error_never_a_coin_toss()
    {
        var plate = Plate();
        var near = Assert.IsType<EdgesValue>(await Last(Linked(plate, Selecting("select.edges", Ref(plate), ".Near(20, 0, 5)"))));
        Assert.Equal(1, near.Count);
        Assert.Equal([20, 0, 5], near.Now!.Elements![0].At);

        var two = Assert.IsType<EdgesValue>(await Last(Linked(plate, Selecting("select.edges", Ref(plate), ".Near(0, 0, 5, 2)"))));
        Assert.Equal(2, two.Count); // the two long top edges, 15 mm from the point

        var tie = Assert.IsType<ErrorValue>(await Last(Linked(plate, Selecting("select.edges", Ref(plate), ".Near(0, 0, 5)"))));
        Assert.Equal("swarf.bad-selector", tie.Code);
        Assert.Contains("as near as each other", tie.Message);
    }

    [Fact]
    public async Task A_steps_axis_may_be_taken_from_a_node()
    {
        // An axis node moved through a point keeps Z's direction: parallel to it are the four upright edges.
        var plate = Plate();
        var pivot = Node("axis.through", ("axis", AxisOf("Z")), ("point", Vector(40, 0, 0))).Named("pivot");
        var uprights = new Selector(Selects.Edges, Ref(plate), SelectorSteps.Of([new ParallelStep(Ref(pivot))]), null);
        var edges = Assert.IsType<EdgesValue>(await Last(Linked(plate, pivot, Node("select.edges", ("select", uprights)))));
        Assert.Equal(4, edges.Count);

        // And it survives the file, as a reference, checked as one.
        var graph = Linked(plate, pivot, Node("select.edges", ("select", uprights)));
        var json = GraphFile.Write(graph);
        Assert.Matches("\"step\": \"parallel\",\\s*\"to\": \\{\\s*\"node\"", json);
        Assert.Equal(graph.Nodes[2].Arguments["select"], GraphFile.Read(json).Nodes[2].Arguments["select"]);
    }

    [Fact]
    public void The_steps_survive_the_file_as_D5_writes_them()
    {
        var (plate, bore, drilled) = Drilled();
        var near = new Selector(Selects.Edges, Ref(drilled), SelectorSteps.Of([new NearStep(Vector(10, 0, 5), SelectorStep.Plain(2)), new ChainStep()]), null);
        var graph = Linked(plate, bore, drilled, Node("select.edges", ("select", EdgesOf(Ref(drilled), EdgeLoop.Outer))), Node("select.edges", ("select", near)));
        var json = GraphFile.Write(graph);
        Assert.Matches("\"step\": \"of\",\\s*\"faces\": \\{\\s*\"select\": \"faces\"", json);
        Assert.Matches("\"loop\": \"outer\"", json);
        Assert.Matches("\"step\": \"near\",\\s*\"point\": \\{\\s*\"call\": \"value.vector\"", json);
        Assert.Matches("\"step\": \"chain\"\\s*\\}", json);
        var read = GraphFile.Read(json);
        Assert.Equal(json, GraphFile.Write(read));
        Assert.Equal(graph.Nodes[3].Arguments["select"], read.Nodes[3].Arguments["select"]);
        Assert.Equal(graph.Nodes[4].Arguments["select"], read.Nodes[4].Arguments["select"]);
    }

    public static TheoryData<string, string> Refused => new()
    {
        { """{ "select": "faces", "of": { "node": "a" }, "steps": [ { "step": "chain" } ], "expect": "unset" }""", "step 1: a \"chain\" step selects edges, and this selector selects faces." },
        { """{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "of", "faces": { "node": "a" }, "loop": "outer" } ], "expect": "unset" }""", "an \"of\" step takes a selector of faces" },
        { """{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "of", "faces": { "select": "faces", "of": { "node": "a" }, "steps": [], "expect": "unset" }, "loop": "inner" } ], "expect": "unset" }""", "\"inner\" isn't a loop of a face's edges (all, outer, holes)." },
        { """{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "near", "point": { "call": "value.vector", "arguments": { "x": { "number": 0, "unit": "mm" }, "y": { "number": 0, "unit": "mm" }, "z": { "number": 0, "unit": "mm" } } }, "count": { "number": 0 } } ], "expect": "unset" }""", "how many it keeps is a whole number, 1 or more." },
        { """{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "near", "point": { "call": "value.vector", "arguments": { "x": { "number": 0, "unit": "mm" }, "y": { "number": 0, "unit": "mm" }, "z": { "number": 0, "unit": "mm" } } } } ], "expect": "unset" }""", "\"count\" is missing." },
        { """{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "chain", "to": { "axis": "Z" } } ], "expect": "unset" }""", "unknown field \"to\"" },
        { """{ "select": "edges", "of": { "node": "a" }, "steps": [ { "step": "parallel", "to": { "select": "edges", "of": { "node": "a" }, "steps": [], "expect": "unset" } } ], "expect": "unset" }""", "a step's axis is X, Y or Z written in" },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void A_step_the_app_and_the_tools_could_not_have_made_is_refused_saying_where(string selector, string expected)
    {
        var file = $$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{FileSettings.Json}} "nodes": [ { "id": "a", "operation": "part.box", "arguments": {} }, { "id": "b", "operation": "{{(selector.Contains("\"faces\", \"of\"", StringComparison.Ordinal) && selector.StartsWith("{ \"select\": \"faces\"", StringComparison.Ordinal) ? "select.faces" : "select.edges")}}", "arguments": { "select": {{selector}} } } ] }""";
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(file));
        Assert.Contains(expected, e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Suggestions_from_picks_try_the_new_rules_first_and_the_nearest_after_Kerfs()
    {
        // The top's outer edges of a drilled plate, picked: the top face's outer loop first, every suggestion proved.
        Part drilled = new Kerf.Modeling.Box(40, 30, 10).Subtract(new Cylinder(3, 40)).Value;
        var outer = SelectorSearch.Selected(drilled, Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last().Where(GeomType.Line)"));
        var found = SelectorSearch.Suggest(drilled, Selects.Edges, outer);
        var first = Assert.IsType<OfStep>(Assert.Single(found[0].Steps));
        Assert.Equal(EdgeLoop.Outer, first.Loop);
        Assert.Same(SelectorSearch.ThisShape, Assert.IsType<Selector>(first.Faces).Of); // bound to the node it is written in
        Assert.All(found, s => Assert.Equal(outer, SelectorSearch.Selected(drilled, Selects.Edges, s)));

        // A rounded top outline, picked whole: one of its edges' rule, chained.
        Part box = new Kerf.Modeling.Box(40, 30, 10);
        Part rounded = Kerf.Modeling.Operations.Fillet(box, box.Edges().ParallelTo(Axis3D.ZAxis), 3).Value;
        var outline = SelectorSearch.Selected(rounded, Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"));
        Assert.Contains(SelectorSearch.Suggest(rounded, Selects.Edges, outline), s => s.Steps[^1] is ChainStep);

        // One edge: Kerf's rules, then (where there is room among those asked for) the nearest its centre.
        var one = SelectorSearch.Selected(drilled, Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()"));
        var single = SelectorSearch.Suggest(drilled, Selects.Edges, one);
        Assert.IsType<NearStep>(Assert.Single(single[^1].Steps));
        Assert.True(single[0].Steps.All(step => step.IsKerfs));

        // Bound to a node, the faces select of it, and the steps still select the picks.
        var bound = found[0].Bound(new NodeReference(new NodeId("abcdefghij")));
        Assert.Equal(new NodeReference(new NodeId("abcdefghij")), Assert.IsType<Selector>(((OfStep)bound.Steps[0]).Faces).Of);
    }

    [Theory]
    [InlineData(".Chain()")]
    [InlineData(".Near(10, 0, 5)")]
    [InlineData(".Near(10, 0, 5, 2)")]
    [InlineData(".GroupBy(Axis.Z).Last().Chain().Near(0, 0, 5)")]
    public void Steps_text_reads_back_as_written(string text)
    {
        Assert.Equal(text, SelectorSteps.Parse(text).ToString());
    }

    [Fact]
    public void Text_that_needs_a_node_to_read_it_against_says_so()
    {
        Assert.Contains("takes a selector of faces", Assert.Throws<SelectorException>(() => SelectorSteps.Parse(".OuterEdgesOf(faces(@plate))")).Message);
        Assert.Contains("A step's axis is X, Y or Z here", Assert.Throws<SelectorException>(() => SelectorSteps.Parse(".ParallelTo(@pivot)")).Message);
    }

    // A fillet of the edges parallel to an axis node: the axis by reference, as the file holds it.
    private static Graph Axis(Node plate)
    {
        var pivot = Node("axis.through", ("axis", AxisOf("Z")), ("point", Vector(40, 0, 0))).Named("pivot");
        return Linked(plate, pivot, Node("op.fillet", ("edges", new Selector(Selects.Edges, Ref(plate), SelectorSteps.Of([new ParallelStep(Ref(pivot))]), null)), ("radius", Mm(2))));
    }

    [Theory]
    [InlineData("of")]
    [InlineData("chain")]
    [InlineData("near")]
    [InlineData("axis")]
    public async Task The_code_writes_each_step_as_a_helper_and_gives_the_graphs_result(string step)
    {
        var (plate, bore, drilled) = Drilled();
        var graph = step switch
        {
            "of" => Linked(plate, bore, drilled, Node("op.fillet", ("edges", EdgesOf(Ref(drilled), EdgeLoop.Outer)), ("radius", Mm(2)))),
            "chain" => Linked(plate, Node("op.fillet", ("edges", Select("select.edges", Ref(plate), ".ParallelTo(Axis.Z)")), ("radius", Mm(3))).Named("round"),
                Node("op.chamfer", ("edges", Select("select.edges", Up, ".GroupBy(Axis.Z).Last().Where(GeomType.Line).GroupBy(Axis.X).Last().Chain()")), ("length", Mm(1)))),
            "near" => Linked(plate, Node("op.fillet", ("edges", Select("select.edges", Ref(plate), ".Near(20, 0, 5)")), ("radius", Mm(2)))),
            _ => Axis(plate),
        };
        var expected = Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, Token))[graph.Nodes[^1].Id]);
        var code = CSharpExport.Export(graph);
        var part = Assert.IsType<Part>(ExportTests.Run(code), exactMatch: false);
        Assert.True(Math.Abs(expected.Part.Volume - part.Volume) < 1e-6 * Math.Max(1, expected.Part.Volume), $"{step}: {expected.Part.Volume} vs {part.Volume}\n{code}");
        Assert.Equal(expected.Part.Faces().Count, part.Faces().Count);
        if (step != "axis")
        {
            Assert.Contains(step switch { "of" => "public static ShapeList<Edge> OuterEdgesOf(", "chain" => "public static ShapeList<Edge> Chain(", _ => "public static ShapeList<T> Near<T>(" }, code);
        }
    }
}
