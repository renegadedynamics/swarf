using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Holes for screws (release 0.1.0, B11): plain, counterbored and countersunk holes at a constrained sketch's points,
/// their volumes checked against figures worked by hand from the standard sizes; every way they can be wrong refused
/// with a reason; and exported as Kerf's calls that give the graph's result.
/// </summary>
public sealed class HoleTests
{
    private static Literal Text(string t) => new(new TextValue(t));

    private static Node Sketch(string drawing) => Node("sketch.constrained", ("drawing", Text(drawing)));

    // Two points 20 mm apart, held where they are.
    private const string TwoPoints = "point a (-10, 0)\npoint b (10, 0)\nfix a\nfix b";

    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private const double Plate = 40 * 20 * 5;

    /// <summary>A 40 × 20 × 5 plate centred on the origin, two points placed on its top face, and a hole node there.</summary>
    private static Node[] Drilled(string drawing, params (string, Argument)[] hole)
    {
        var plate = Box(40, 20, 5);
        var points = Sketch(drawing);
        var placed = Node("sketch.on-face", ("sketch", Up), ("face", TopOf("select.faces", Ref(plate))));
        return [plate, points, placed, Node("op.hole", [("sketch", Up), ("shape", Ref(plate)), .. hole])];
    }

    private static double Cylinder(double diameter, double length) => Math.PI * diameter * diameter / 4 * length;

    [Fact]
    public async Task Plain_through_holes_for_M3_screws_are_ISO_273s_clearance()
    {
        var part = PartOf(await Last(Drilled(TwoPoints)));
        Assert.Equal(Plate - 2 * Cylinder(3.4, 5), part.Volume, 6);
    }

    [Theory]
    [InlineData("M4", 4.5, 8, 4.4)]
    [InlineData("M6", 6.6, 11, 6.4)]
    public async Task Counterbored_holes_fit_a_socket_head_cap_screw(string size, double clearance, double bore, double boreDepth)
    {
        var plate = Box(40, 20, 10);
        var placed = Node("sketch.on-face", ("sketch", Up), ("face", TopOf("select.faces", Ref(plate))));
        var part = PartOf(await Last(plate, Sketch(TwoPoints), placed,
            Node("op.hole", ("sketch", Up), ("shape", Ref(plate)), ("kind", Choice("Counterbored")), ("size", Choice(size)))));
        Assert.Equal(40 * 20 * 10 - 2 * (Cylinder(clearance, 10 - boreDepth) + Cylinder(bore, boreDepth)), part.Volume, 6);
    }

    [Theory]
    [InlineData("M3", 3.4, 6.72)]
    [InlineData("M5", 5.5, 11.2)]
    public async Task Countersunk_holes_are_90_degrees_to_an_ISO_10642_head(string size, double clearance, double head)
    {
        var part = PartOf(await Last(Drilled(TwoPoints, ("kind", Choice("Countersunk")), ("size", Choice(size)))));
        // At 90°, the cone narrows from the head's radius to the hole's over the difference of the two.
        var (big, small) = (head / 2, clearance / 2);
        var cone = big - small;
        var frustum = Math.PI * cone * (big * big + big * small + small * small) / 3;
        Assert.Equal(Plate - 2 * (frustum + Cylinder(clearance, 5 - cone)), part.Volume, 6);
    }

    [Fact]
    public async Task Custom_sizes_and_a_depth_are_given_by_hand()
    {
        var part = PartOf(await Last(Drilled(TwoPoints, ("size", Choice("Custom")), ("diameter", Mm(6)), ("ends", Choice("To a depth")), ("depth", Mm(3)))));
        Assert.Equal(Plate - 2 * Cylinder(6, 3), part.Volume, 6);

        var bored = PartOf(await Last(Drilled(TwoPoints, ("kind", Choice("Counterbored")), ("size", Choice("Custom")), ("diameter", Mm(3)),
            ("head", Mm(7)), ("bore", Mm(2)), ("ends", Choice("To a depth")), ("depth", Mm(4)))));
        Assert.Equal(Plate - 2 * (Cylinder(3, 2) + Cylinder(7, 2)), bored.Volume, 6);
    }

    [Fact]
    public async Task Points_where_the_solid_starts_drill_into_it_from_there()
    {
        // The plate from z = 0 to 5, and the points drawn on XY, on its bottom face: the blind holes go up into it.
        var plate = Node("op.move", ("shape", Up), ("offset", Vector(0, 0, 2.5)));
        var part = PartOf(await Last(Box(40, 20, 5), plate, Sketch(TwoPoints),
            Node("op.hole", ("sketch", Up), ("shape", Ref(plate)), ("size", Choice("M8")), ("ends", Choice("To a depth")), ("depth", Mm(3)))));
        Assert.Equal(Plate - 2 * Cylinder(9, 3), part.Volume, 6);
        var solid = Assert.Single(part.Solids());
        Assert.False(solid.IsInside(new Point3D(10, 0, 1)));
        Assert.True(solid.IsInside(new Point3D(10, 0, 4)));
    }

    [Fact]
    public async Task A_sketch_without_points_is_refused()
    {
        var plate = Box(40, 20, 5);
        var error = Assert.IsType<ErrorValue>(await Last(plate, Node("sketch.rectangle"), Node("op.hole", ("sketch", Up), ("shape", Ref(plate)))));
        Assert.Equal("swarf.no-points", error.Code);
        Assert.Contains("no points to put holes at", error.Message);
    }

    [Fact]
    public async Task A_point_off_the_solid_or_on_an_edge_is_refused_naming_it()
    {
        // Drawn on XY, the points are in the middle of a plate centred on the origin, not on its surface.
        var plate = Box(40, 20, 5);
        var inside = Assert.IsType<ErrorValue>(await Last(plate, Sketch(TwoPoints), Node("op.hole", ("sketch", Up), ("shape", Ref(plate)))));
        Assert.Equal("swarf.hole-point", inside.Code);
        Assert.Contains("Point 1, at (-10, 0, 0), isn't on the solid's surface", inside.Message);

        var edge = Assert.IsType<ErrorValue>(await Last(Drilled("point a (0, 0)\npoint b (20, 0)\nfix a\nfix b")));
        Assert.Equal("swarf.hole-point", edge.Code);
        Assert.Contains("Point 2, at (20, 0, 2.5), is on an edge between faces", edge.Message);
    }

    [Theory]
    [InlineData("Counterbored", 3, 3, 2, "Through", 10, "The counterbore must be wider than the hole")]
    [InlineData("Countersunk", 4, 3, 2, "Through", 10, "The countersink must be wider than the hole")]
    [InlineData("Counterbored", 3, 6, 2, "To a depth", 2, "The hole must be deeper than its counterbore: it is 2 mm deep, and the counterbore 2 mm.")]
    [InlineData("Countersunk", 3, 6, 2, "To a depth", 2.5, "The hole must be at least 3 mm deep")]
    public async Task Sizes_that_would_make_another_hole_are_refused(string kind, double diameter, double head, double bore, string ends, double depth,
                                                                     string expected)
    {
        var error = Assert.IsType<ErrorValue>(await Last(Drilled(TwoPoints, ("kind", Choice(kind)), ("size", Choice("Custom")), ("diameter", Mm(diameter)),
            ("head", Mm(head)), ("bore", Mm(bore)), ("ends", Choice(ends)), ("depth", Mm(depth)))));
        Assert.Equal("swarf.hole-size", error.Code);
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public async Task A_constrained_sketchs_points_go_with_its_faces_and_construction_points_dont()
    {
        // A 40 × 20 rectangle with a point in it: one face, and the point beside it; extruding takes the face alone.
        var drawing = BuiltIn.All.First(o => o.Id == "sketch.constrained").Parameter("drawing")!.Default is TextValue t ? t.Text : "";
        var sketch = Assert.IsType<SketchValue>(await Last(Sketch(drawing + "\npoint p (20, 10)\nfix p\npoint q (5, 5) construction\nfix q")));
        Assert.Equal(800, sketch.Sketch.Area, 9);
        Assert.Equal(new Point3D(20, 10, 0), Assert.Single(Holes.PointsOf(sketch.Sketch)));
        Assert.EndsWith("1 point", sketch.Summary);

        var plate = PartOf(await Last(Sketch(drawing + "\npoint p (20, 10)\nfix p"), Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(5)))));
        Assert.Equal(4000, plate.Volume, 9);
    }

    [Fact]
    public async Task A_sketch_of_points_alone_extrudes_to_nothing_and_says_so()
    {
        var points = Assert.IsType<SketchValue>(await Last(Sketch(TwoPoints)));
        Assert.Equal(2, Holes.PointsOf(points.Sketch).Count);

        var extruded = Assert.IsType<ErrorValue>(await Last(Sketch(TwoPoints), Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(5)))));
        Assert.Equal("swarf.no-faces", extruded.Code);
        Assert.Contains("only points (where holes go)", extruded.Message);

        var rounded = Assert.IsType<ErrorValue>(await Last(Sketch(TwoPoints), Node("sketch.round-corners", ("sketch", Up))));
        Assert.Equal("swarf.sketch-points", rounded.Code);
    }

    [Fact]
    public async Task Each_kind_exports_as_Kerfs_calls_and_gives_the_graphs_result()
    {
        var graphs = new[]
        {
            Graph.Of(Drilled(TwoPoints)),
            Graph.Of(Drilled(TwoPoints, ("kind", Choice("Counterbored")), ("size", Choice("M5")))),
            Graph.Of(Drilled(TwoPoints, ("kind", Choice("Countersunk")), ("size", Choice("M4")), ("ends", Choice("To a depth")), ("depth", Mm(4.5)))),
            Graph.Of(Drilled(TwoPoints, ("kind", Choice("Countersunk")), ("size", Choice("Custom")), ("diameter", Mm(3)), ("head", Mm(6)),
                ("angle", Deg(82)))),
        };
        foreach (var graph in graphs)
        {
            var expected = PartOf((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
            var code = CSharpExport.Export(graph);
            Assert.Contains("HoleLocations(", code);
            var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
            Assert.Equal(expected.Volume, part.Volume, 9);
        }
    }

    [Fact]
    public async Task A_sketch_with_faces_and_points_exports_both()
    {
        // The plate's outline and its hole points in one sketch, as Fusion makes them: extruded up from XY, then drilled
        // from the bottom face, where the points are.
        var drawing = BuiltIn.All.First(o => o.Id == "sketch.constrained").Parameter("drawing")!.Default is TextValue t ? t.Text : "";
        var sketch = Sketch(drawing + "\npoint p (10, 10)\npoint q (30, 10)\nfix p\nfix q");
        var plate = Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(5)));
        var graph = Graph.Of(sketch, plate, Node("op.hole", ("sketch", Ref(sketch)), ("shape", Ref(plate)), ("size", Choice("M4"))));
        var expected = PartOf((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
        Assert.Equal(4000 - 2 * Cylinder(4.5, 5), expected.Volume, 6);
        var code = CSharpExport.Export(graph);
        var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
        Assert.Equal(expected.Volume, part.Volume, 9);
    }
}
