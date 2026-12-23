using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Sketching;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Ellipses and splines in a sketch (C20, 22 November 2026): drawn, held by constraints and dimensions, saved, made into
/// faces and paths, and exported, each proved by figures worked by hand: an ellipse's area π·a·b, a Bézier's points and
/// the area under it, and a closed spline's area against an integration of its own B-spline, worked here independently of
/// Kerf's.
/// </summary>
public sealed class EllipseSplineTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Kerf.Modeling.Sketch SketchOf(Value v) => v is SketchValue s ? s.Sketch : throw new Xunit.Sdk.XunitException($"Not a sketch: {v}");

    // An ellipse of radii 20 and 5, its major axis level, its centre on the origin: fully held by its two dimensions.
    private const string Held = """
        ellipse oval (1, 2) (22, 3) 4
        coincident oval.center origin
        horizontal oval
        major-radius oval = 20 mm
        minor-radius oval = 5 mm
        """;

    [Fact]
    public async Task An_ellipse_held_by_its_radii_is_fully_constrained_and_its_face_is_pi_a_b()
    {
        var value = await Last(SketchNodes.Create(Held));
        // π·a·b = π · 20 · 5 = 314.159…
        Assert.Equal(Math.PI * 20 * 5, SketchOf(value).Area, 6);
        Assert.DoesNotContain(value.Warnings, w => w.Code == ConstrainedSketches.NotFullyConstrained);
    }

    [Fact]
    public async Task An_ellipse_extruded_is_pi_a_b_times_the_distance()
    {
        var part = (PartValue)await Last(SketchNodes.Create(Held), Node("op.extrude", ("profile", Up), ("distance", Mm(10))));
        // π · 20 · 5 · 10 = 3141.59… mm³
        Assert.Equal(Math.PI * 20 * 5 * 10, part.Part.Volume, 4);
    }

    [Fact]
    public async Task An_ellipses_major_axis_can_be_held_at_an_angle_and_its_named_values_say_so()
    {
        var sketch = SketchNodes.Create("""
            ellipse oval (0, 0) (10, 1) 3
            line guide (0, 0) (10, 10) construction
            fix guide
            coincident oval.center guide.start
            parallel oval guide
            major-radius oval = 10 mm
            minor-radius oval = 3 mm
            """);
        var results = await new Evaluator().Evaluate(Linked(sketch), TestContext.Current.CancellationToken);
        var oval = (GroupValue)results[SketchNodes.Ids(sketch)["oval"]];
        Assert.Equal(45, ((NumberValue)oval.Named["angle"]).Number, 6);
        Assert.Equal(10, ((NumberValue)oval.Named["major_radius"]).Number, 6);
        Assert.Equal(3, ((NumberValue)oval.Named["minor_radius"]).Number, 6);
        var major = (VectorValue)oval.Named["major"];
        Assert.Equal(10 / Math.Sqrt(2), major.X, 6);
        Assert.Equal(10 / Math.Sqrt(2), major.Y, 6);
        Assert.Equal(Math.PI * 30, SketchOf(results[sketch.Id]).Area, 6);
    }

    // A cubic of four control points is a Bézier: B(½) = (Q₀ + 3Q₁ + 3Q₂ + Q₃) / 8 = ((0 + 30 + 90 + 40) / 8, (0 + 60 + 60 + 0) / 8)
    // = (20, 15). Closed by the line back, the area under it is ∫ y dx with x = 30t + 30t² − 20t³, y = 60t(1 − t):
    // ∫₀¹ 60u (30 + 60u) dt, u = t − t², = 1800/6 + 3600/30 = 420 mm².
    private const string Arch = """
        spline arch (0, 0) (10, 20) (30, 20) (40, 0)
        line floor (40, 0) (0, 0)
        coincident arch.end floor.start
        coincident floor.end arch.start
        fix arch
        """;

    [Fact]
    public async Task A_cubic_spline_of_four_points_passes_where_its_Bezier_does_and_encloses_the_area_worked_by_hand()
    {
        var sketch = SketchNodes.Create(Arch);
        var input = SketchInput.Of(sketch).Input!;
        var solved = input.Solve(new Dictionary<string, Value>()).Solved!.Value.Value;
        var arch = Assert.IsType<SketchSpline>(solved.Entity("arch"));
        Assert.Equal(3, arch.Degree);
        Assert.Equal(1, arch.Spans);
        var middle = arch.Evaluate(0.5);
        Assert.Equal(20, middle.X, 9);
        Assert.Equal(15, middle.Y, 9);
        Assert.Equal(420, SketchOf(await Last(sketch)).Area, 6);
        var part = (PartValue)await Last(SketchNodes.Create(Arch), Node("op.extrude", ("profile", Up), ("distance", Mm(5))));
        Assert.Equal(2100, part.Part.Volume, 4);
    }

    // Swarf's closed spline (the Spline tool's, last click on the first): control points M, Q₀ … Q₃, M, M the middle of the
    // closing leg, Q₃ to Q₀, held there and the ends joined, so the curve closes smoothly through M.
    private const string Closed = """
        spline loop (10, 0) (10, 10) (-10, 10) (-10, -10) (10, -10) (10, 0)
        line loop_closing (10, -10) (10, 10) construction
        coincident loop_closing.start loop.p4
        coincident loop_closing.end loop.p1
        midpoint loop.start loop_closing
        coincident loop.end loop.start
        """;

    [Fact]
    public async Task A_closed_spline_makes_a_face_whose_area_is_that_of_its_B_spline_integrated_here()
    {
        var value = await Last(SketchNodes.Create(Closed));
        // The same curve, by Cox–de Boor on the clamped uniform knots Kerf documents (0, 0, 0, 0, 1, 2, 3, 3, 3, 3), its area
        // by Green's theorem, ½ ∮ (x dy − y dx), over 30 000 steps.
        Point2D[] q = [new(10, 0), new(10, 10), new(-10, 10), new(-10, -10), new(10, -10), new(10, 0)];
        double[] knots = [0, 0, 0, 0, 1, 2, 3, 3, 3, 3];
        Point2D At(double t)
        {
            double Basis(int i, int p, double u)
            {
                if (p == 0)
                {
                    return knots[i] <= u && u < knots[i + 1] || u == knots[^1] && knots[i] < u && u == knots[i + 1] ? 1 : 0;
                }

                var a = knots[i + p] == knots[i] ? 0 : (u - knots[i]) / (knots[i + p] - knots[i]) * Basis(i, p - 1, u);
                var b = knots[i + p + 1] == knots[i + 1] ? 0 : (knots[i + p + 1] - u) / (knots[i + p + 1] - knots[i + 1]) * Basis(i + 1, p - 1, u);
                return a + b;
            }

            var (x, y) = (0.0, 0.0);
            for (var i = 0; i < q.Length; i++)
            {
                var n = Basis(i, 3, t);
                (x, y) = (x + n * q[i].X, y + n * q[i].Y);
            }

            return new Point2D(x, y);
        }

        const int steps = 30_000;
        var area = 0.0;
        for (var k = 0; k < steps; k++)
        {
            var (a, b) = (At(3.0 * k / steps), At(3.0 * (k + 1) / steps));
            area += (a.X * b.Y - b.X * a.Y) / 2;
        }

        Assert.Equal(area, SketchOf(value).Area, 4);
        Assert.InRange(area, 200, 400); // within its control polygon, a square of side 20 (a B-spline lies within it)
    }

    [Fact]
    public async Task An_open_spline_alone_is_a_path_with_nothing_said()
    {
        var value = await Last(SketchNodes.Create("spline wave (0, 0) (10, 10) (20, -10) (30, 0)\nfix wave"));
        var sketch = SketchOf(value);
        Assert.Empty(sketch.Faces());
        Assert.Single(sketch.Edges());
        Assert.Empty(value.Warnings);
    }

    [Theory]
    [InlineData("spline s (0, 0) (1, 1)", "Line 1: a spline takes its id and 3 or more control points")]
    [InlineData("spline s (0, 0) (1, 1) 4", "Line 1: \"4\" isn't a point")]
    [InlineData("ellipse e (0, 0) (10, 0)", "Line 1: ellipse takes 3 values after its id")]
    [InlineData("ellipse e (0, 0) (10, 0) 0", "Line 1: \"0\" isn't a minor radius")]
    public void A_drawing_with_a_malformed_ellipse_or_spline_says_what_is_wrong(string drawing, string said)
    {
        var (sketch, problem) = SketchNodes.WithText(Node(Operations.Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes)), drawing);
        Assert.Null(sketch);
        Assert.StartsWith(said, problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_ellipse_whose_axis_has_no_length_is_the_sketchs_error_in_Swarfs_words()
    {
        var value = await Last(SketchNodes.Create("ellipse e (3, 4) (3, 4) 2"));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Contains("major axis has no length", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_text_form_says_both_as_it_was_written()
    {
        const string text = "ellipse oval (1, 2) (22, 3) 4\nspline wave (0, 0) (10, 10) (20, -10) (30, 0) construction\nmajor-radius oval = 20 mm\nminor-radius oval";
        Assert.Equal(text, SketchNodes.Text(SketchNodes.Create(text)).Text);
    }

    [Fact]
    public async Task Both_survive_the_file_as_points_and_a_minor_radius()
    {
        var graph = Linked(SketchNodes.Create(Held + "\nspline wave (0, 0) (10, 10) (20, -10) (30, 0)\nfix wave"));
        var json = GraphFile.Write(graph);
        Assert.Contains("\"points\"", json, StringComparison.Ordinal);
        var read = GraphFile.Read(json);
        Assert.Equal(SketchNodes.Text(graph.Nodes[0]).Text, SketchNodes.Text(read.Nodes[0]).Text);
        var value = (await new Evaluator().Evaluate(read, TestContext.Current.CancellationToken))[read.Nodes[0].Id];
        Assert.Equal(Math.PI * 100, SketchOf(value).Area, 6);
    }

    [Theory]
    [InlineData("""{"points": [[0, 0], [1]]}""")]
    [InlineData("""{"points": 3}""")]
    public void A_spline_whose_points_are_not_points_is_refused_by_the_reader(string points)
    {
        var json = GraphFile.Write(Linked(SketchNodes.Create("spline wave (0, 0) (10, 10) (20, -10)")));
        var at = json.IndexOf("\"points\": {", StringComparison.Ordinal);
        Assert.True(at > 0, json);
        var end = json.IndexOf('}', at);
        var broken = json[..(at + "\"points\": ".Length)] + points + json[(end + 1)..];
        Assert.Throws<GraphFileException>(() => GraphFile.Read(broken));
    }

    [Fact]
    public async Task A_spline_point_moved_is_solved_again_cached_as_the_uncached_evaluator_solves_it()
    {
        // The sketch's solve is cached by the whole node (Evaluator.Run.Solve): a control point moved must be another key.
        var evaluator = new Evaluator();
        foreach (var y in new[] { 20.0, 25.0, 20.0, 30.0 })
        {
            var drawing = Arch.Replace("(10, 20) (30, 20)", $"(10, {y.ToString(System.Globalization.CultureInfo.InvariantCulture)}) (30, 20)", StringComparison.Ordinal);
            var graph = Linked(SketchNodes.Create(drawing));
            var cached = (await evaluator.Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[0].Id];
            var fresh = (await new Evaluator { Caches = false }.Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[0].Id];
            Assert.Equal(SketchOf(fresh).Area, SketchOf(cached).Area);
        }
    }

    [Fact]
    public async Task An_arc_angle_exports_as_Kerfs_Sweep()
    {
        // Found on the way: the export wrote arc-angle as a method "Arc-angle", which doesn't compile. A quarter of a disc of
        // radius 5, its angle held at 90°: 25π/4 mm², extruded 2 mm.
        var graph = Linked(SketchNodes.Create("""
            arc r (0, 0) (5, 0) (0, 5)
            line down (0, 5) (0, 0)
            line along (0, 0) (5, 0)
            coincident r.end down.start
            coincident down.end along.start
            coincident along.end r.start
            fix r.center
            fix r.start
            arc-angle r = 90°
            """), Node("op.extrude", ("profile", Up), ("distance", Mm(2))));
        var expected = (PartValue)(await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
        Assert.Equal(25 * Math.PI / 4 * 2, expected.Part.Volume, 6);
        var code = CSharpExport.Export(graph);
        Assert.Contains(".SweepAngle(", code, StringComparison.Ordinal);
        Assert.Equal(expected.Part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume);
    }

    [Fact]
    public async Task Both_export_as_Kerfs_calls_and_give_the_graphs_result()
    {
        var graph = Linked(SketchNodes.Create(Held + "\n" + Arch.Replace("arch", "a2", StringComparison.Ordinal).Replace("(0, 0)", "(30, 0)", StringComparison.Ordinal)
                                                                  .Replace("(10, 20)", "(40, 20)", StringComparison.Ordinal).Replace("(30, 20)", "(60, 20)", StringComparison.Ordinal)
                                                                  .Replace("(40, 0)", "(70, 0)", StringComparison.Ordinal)),
                           Node("op.extrude", ("profile", Up), ("distance", Mm(3))));
        var expected = (PartValue)(await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
        var code = CSharpExport.Export(graph);
        Assert.Contains(".Ellipse(\"oval\"", code, StringComparison.Ordinal);
        Assert.Contains(".Spline(\"a2\", new[] {", code, StringComparison.Ordinal);
        Assert.Contains(".MajorRadius(", code, StringComparison.Ordinal);
        var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
        Assert.Equal(expected.Part.Volume, part.Volume);
    }

    [Fact]
    public void The_geometry_helpers_find_an_ellipses_quadrants_and_where_a_line_crosses_it()
    {
        var sketch = new ConstrainedSketch().Ellipse("e", new Point2D(0, 0), new Point2D(10, 0), 4).Line("l", new Point2D(5, -10), new Point2D(5, 10));
        var e = (SketchEllipse)sketch.Entity("e");
        var quadrants = SketchGeometry.Quadrants(e);
        Assert.Equal(new Point2D(10, 0), quadrants[0]);
        Assert.Equal(4, quadrants[2].Y, 12);
        // x = 5 on x²/100 + y²/16 = 1: y = ±4·√(3/4) = ±2√3.
        var crossings = SketchGeometry.Crossing(e, sketch.Entity("l")).OrderBy(p => p.Y).ToList();
        Assert.Equal(2, crossings.Count);
        Assert.Equal(-2 * Math.Sqrt(3), crossings[0].Y, 9);
        Assert.Equal(2 * Math.Sqrt(3), crossings[1].Y, 9);
        Assert.Equal(5, crossings[1].X, 9);
        // The nearest point of it to (0, 9) is the end of its minor axis, (0, 4).
        var near = SketchGeometry.Nearest(e, new Point2D(0, 9))!.Value;
        Assert.Equal(0, near.X, 5);
        Assert.Equal(4, near.Y, 9);
    }

    [Fact]
    public async Task A_line_across_an_ellipse_or_a_spline_is_said_to_cross_it_as_across_a_circle()
    {
        // The line x = 5 across the ellipse x²/100 + y²/16 = 1, at (5, ±2√3); and across the arch, under it.
        var value = await Last(SketchNodes.Create("ellipse e (0, 0) (10, 0) 4\nline l (5, -10) (5, 10)\nfix e\nfix l"));
        var crossed = Assert.Single(value.Warnings, w => w.Code == Crossings.NoFaceCode || w.Code == Crossings.Code);
        Assert.Contains("e crosses l at (5 mm, 3.464 mm)", crossed.Message, StringComparison.Ordinal);
        Assert.Contains("e crosses l at (5 mm, -3.464 mm)", crossed.Message, StringComparison.Ordinal);
        var arch = await Last(SketchNodes.Create(Arch + "\nline cut (20, -5) (20, 30)\nfix cut"));
        var cut = Assert.Single(arch.Warnings, w => w.Code == Crossings.Code);
        Assert.Contains("arch crosses cut at (20 mm, 15 mm)", cut.Message, StringComparison.Ordinal);
        Assert.Contains("floor crosses cut at (20 mm, 0 mm)", cut.Message, StringComparison.Ordinal);
    }
}
