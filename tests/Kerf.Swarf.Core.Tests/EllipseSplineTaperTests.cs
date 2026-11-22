using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A tapered Extrude of a profile whose sides Kerf lofts (an ellipse's, a spline's, a letter's curves), judged as one
/// whose sides it drafts is (FeatureDepth's second guard, the volume against the mitred offset's area integrated along
/// the length; C20 and the feature-depth conventions, 22 November 2026). Each volume against a figure worked here
/// independently of Kerf: the arch's inward offset with sharp corners made from its own Bézier, its area by the shoelace,
/// integrated by Simpson's rule over 80 slices; a smooth convex outline's by Steiner, A − P·d + π·d².
/// </summary>
public sealed class EllipseSplineTaperTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<Value> Last(params Node[] nodes) => (await new Evaluator().Evaluate(Graph.Of(nodes), Token))[nodes[^1].Id];

    private static Node Tapered(Node profile, double distance, double taper) =>
        Node("op.extrude", ("profile", Ref(profile)), ("distance", Mm(distance)), ("taper", Deg(taper)), ("result", Choice("new")));

    // The arch over its floor: the cubic Bézier (0, 0), (10, 20), (30, 20), (40, 0) and the line back.
    private static Node Arch() => SketchNodes.Create("""
        spline arch (0, 0) (10, 20) (30, 20) (40, 0)
        line floor (40, 0) (0, 0)
        coincident arch.end floor.start
        coincident floor.end arch.start
        fix arch
        """);

    // The arch drawn in by d, its corners kept sharp: the Bézier moved d along its inward normal, above the floor moved up
    // by d, closed along the floor; its area by the shoelace over 20 000 steps of the curve.
    private static double ArchArea(double d)
    {
        Point2D[] q = [new(0, 0), new(10, 20), new(30, 20), new(40, 0)];
        (Point2D At, Point2D Inward) B(double t)
        {
            var u = 1 - t;
            var at = new Point2D(u * u * u * q[0].X + 3 * u * u * t * q[1].X + 3 * u * t * t * q[2].X + t * t * t * q[3].X,
                                 u * u * u * q[0].Y + 3 * u * u * t * q[1].Y + 3 * u * t * t * q[2].Y + t * t * t * q[3].Y);
            var (dx, dy) = (3 * u * u * (q[1].X - q[0].X) + 6 * u * t * (q[2].X - q[1].X) + 3 * t * t * (q[3].X - q[2].X),
                            3 * u * u * (q[1].Y - q[0].Y) + 6 * u * t * (q[2].Y - q[1].Y) + 3 * t * t * (q[3].Y - q[2].Y));
            var length = Math.Sqrt(dx * dx + dy * dy);
            return (at, new Point2D(dy / length, -dx / length)); // the curve runs left to right over the region: inward is down
        }

        const int steps = 20_000;
        var points = new List<Point2D>();
        Point2D? previous = null;
        for (var k = 0; k <= steps; k++)
        {
            var (at, inward) = B(1.0 * k / steps);
            var p = new Point2D(at.X + d * inward.X, at.Y + d * inward.Y);
            if (previous is { } before && (before.Y - d) * (p.Y - d) < 0)
            {
                // Where the drawn-in curve crosses the drawn-in floor: a corner.
                var s = (d - before.Y) / (p.Y - before.Y);
                points.Add(new Point2D(before.X + s * (p.X - before.X), d));
            }

            if (p.Y >= d)
            {
                points.Add(p);
            }

            previous = p;
        }

        var area = 0.0;
        for (var k = 0; k < points.Count; k++)
        {
            var (a, b) = (points[k], points[(k + 1) % points.Count]);
            area += (a.X * b.Y - b.X * a.Y) / 2;
        }

        return Math.Abs(area);
    }

    // The volume of a taper whose section z along is the outline drawn in by z·tan θ: Simpson's rule over 80 slices.
    private static double Volume(Func<double, double> area, double distance, double taper)
    {
        const int slices = 80;
        var t = Math.Tan(taper * Math.PI / 180);
        var sum = 0.0;
        for (var k = 0; k <= slices; k++)
        {
            sum += (k == 0 || k == slices ? 1 : k % 2 == 1 ? 4 : 2) * area(distance * k / slices * t);
        }

        return distance / (3 * slices) * sum;
    }

    [Fact]
    public void The_arch_drawn_in_is_worked_out_as_the_review_worked_it()
    {
        Assert.Equal(420, ArchArea(0), 4);
        // The review's figure for 20° over 4 mm.
        Assert.Equal(1422.513, Volume(ArchArea, 4, 20), 2);
    }

    [Fact]
    public async Task The_arch_tapered_20_degrees_over_4_mm_is_refused_as_Kerf_built_it_wrongly()
    {
        // Kerf builds a valid 1421.579 mm³ where the profile describes 1422.513: its loft of the spline, trimmed at the floor's
        // corners, is inexact. Refused, saying so and what helps.
        var arch = Arch();
        var refused = Assert.IsType<ErrorValue>(await Last(arch, Tapered(arch, 4, 20)));
        Assert.Equal(BuiltIn.TaperCloses, refused.Code);
        Assert.Contains("it holds 1421.5", refused.Message, StringComparison.Ordinal);
        Assert.Contains("the loft is inexact", refused.Message, StringComparison.Ordinal);
        Assert.StartsWith("Round the corners where a curve meets another side", refused.Try, StringComparison.Ordinal);
        // The exported code says the same.
        var graph = Graph.Of(arch, Tapered(arch, 4, 20));
        var thrown = Assert.Throws<System.Reflection.TargetInvocationException>(() => ExportTests.Run(CSharpExport.Export(graph)));
        Assert.StartsWith(refused.Code + ": " + refused.Message, thrown.InnerException!.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(4, 5)]
    [InlineData(1, 20)]
    [InlineData(1, 5)]
    public async Task The_arch_tapered_less_is_refused_while_the_error_passes_the_guards_tolerance_and_accepted_within_it(double distance, double taper)
    {
        var arch = Arch();
        var truth = Volume(ArchArea, distance, taper);
        var value = await Last(arch, Tapered(arch, distance, taper));
        TestContext.Current.TestOutputHelper?.WriteLine(value is PartValue p ? $"made {p.Part.Volume} against {truth}" : $"refused, truth {truth}");
        if (value is PartValue made)
        {
            // Accepted only within the guard's tolerance, a part in 10⁵, of the figure worked here.
            Assert.True(Math.Abs(made.Part.Volume - truth) <= 1e-5 * truth, $"{made.Part.Volume} against {truth}");
        }
        else
        {
            var error = Assert.IsType<ErrorValue>(value);
            Assert.Equal(BuiltIn.TaperCloses, error.Code);
            Assert.Contains("the loft is inexact", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_smooth_closed_spline_and_an_ellipse_tapered_are_accepted_at_Steiners_volume()
    {
        // No corner, so the loft is exact: the section drawn in by d is A − P·d + π·d² (Steiner, a convex outline, d less
        // than its least radius of curvature), integrated exactly: h·A − P·t·h²/2 + π·t²·h³/3.
        static double Steiner(double area, double perimeter, double h, double taper)
        {
            var t = Math.Tan(taper * Math.PI / 180);
            return h * area - perimeter * t * h * h / 2 + Math.PI * t * t * h * h * h / 3;
        }

        foreach (var taper in new[] { 5.0, 10.0, 15.0 })
        {
            var oval = SketchNodes.Create("ellipse oval (0, 0) (20, 0) 5\nfix oval");
            var (a, b) = (20.0, 5.0);
            var h2 = Math.Pow((a - b) / (a + b), 2);
            var perimeter = Math.PI * (a + b) * (1 + 3 * h2 / (10 + Math.Sqrt(4 - 3 * h2)));
            var part = Assert.IsType<PartValue>(await Last(oval, Tapered(oval, 4, taper)));
            Assert.True(Math.Abs(part.Part.Volume - Steiner(Math.PI * a * b, perimeter, 4, taper)) <= 1e-5 * part.Part.Volume, $"{taper}°: {part.Part.Volume}");
        }

        var loop = SketchNodes.Create("""
            spline loop (10, 0) (10, 10) (-10, 10) (-10, -10) (10, -10) (10, 0)
            line loop_closing (10, -10) (10, 10) construction
            coincident loop_closing.start loop.p4
            coincident loop_closing.end loop.p1
            midpoint loop.start loop_closing
            coincident loop.end loop.start
            fix loop.p1
            fix loop.p2
            fix loop.p3
            fix loop.p4
            """);
        var input = SketchInput.Of(loop).Input!.Solve(new Dictionary<string, Value>()).Solved!.Value.Value;
        var spline = (Kerf.Sketching.SketchSpline)input.Entity("loop");
        var length = 0.0;
        for (var k = 0; k < 200_000; k++)
        {
            var (p, q) = (spline.Evaluate(3.0 * k / 200_000), spline.Evaluate(3.0 * (k + 1) / 200_000));
            length += Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y));
        }

        var smooth = Assert.IsType<PartValue>(await Last(loop, Tapered(loop, 4, 10)));
        Assert.True(Math.Abs(smooth.Part.Volume - Steiner(260, length, 4, 10)) <= 1e-5 * smooth.Part.Volume, $"{smooth.Part.Volume} against {Steiner(260, length, 4, 10)}");
    }

    [Fact]
    public async Task What_asking_the_guard_of_a_lofted_profile_costs()
    {
        // Off unless SWARF_COSTS=1: it reads the clock, and decides nothing. Each taper evaluated uncached, best of three,
        // with the guard asked and (as before) not.
        if (Environment.GetEnvironmentVariable("SWARF_COSTS") != "1")
        {
            return;
        }

        var hi = Node("sketch.text", ("text", new Literal(new TextValue("Hi"))), ("size", Mm(10)));
        var o = Node("sketch.text", ("text", new Literal(new TextValue("O"))), ("size", Mm(10)));
        var oval = SketchNodes.Create("ellipse oval (0, 0) (20, 0) 5\nfix oval");
        var loop = SketchNodes.Create("spline loop (10, 0) (10, 10) (-10, 10) (-10, -10) (10, -10) (10, 0)\nline loop_closing (10, -10) (10, 10) construction\n" +
                                      "coincident loop_closing.start loop.p4\ncoincident loop_closing.end loop.p1\nmidpoint loop.start loop_closing\n" +
                                      "coincident loop.end loop.start\nfix loop.p1\nfix loop.p2\nfix loop.p3\nfix loop.p4");
        foreach (var (name, profile, distance, taper) in new[] { ("ellipse 10°", oval, 4.0, 10.0), ("smooth spline 10°", loop, 4.0, 10.0), ("\"Hi\" 1°", hi, 1.0, 1.0), ("\"O\" 1°", o, 1.0, 1.0) })
        {
            double Time(bool guard)
            {
                var best = double.MaxValue;
                for (var k = 0; k < 3; k++)
                {
                    FeatureDepth.Probing.Value = new FeatureDepth.Probe { NoLoftedGuard = !guard };
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    _ = new Evaluator { Caches = false }.Evaluate(Graph.Of(profile, Tapered(profile, distance, taper)), Token).GetAwaiter().GetResult();
                    best = Math.Min(best, clock.Elapsed.TotalMilliseconds);
                    FeatureDepth.Probing.Value = null;
                }

                return best;
            }

            TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant($"{name}: {Time(false):0.0} ms unguarded, {Time(true):0.0} ms guarded"));
        }

        await Task.CompletedTask;
    }

    [Theory]
    [InlineData("Hi")]
    [InlineData("O")]
    [InlineData("D")]
    public async Task Text_tapered_is_made_right_or_refused_saying_why(string text)
    {
        var letters = Node("sketch.text", ("text", new Literal(new TextValue(text))), ("size", Mm(10)));
        var value = await Last(letters, Tapered(letters, 1, 1));
        TestContext.Current.TestOutputHelper?.WriteLine(value is PartValue p ? $"{text}: made {p.Part.Volume}" : $"{text}: {((ErrorValue)value).Code} {((ErrorValue)value).Message}");
        switch (text)
        {
            case "Hi":
                Assert.IsType<PartValue>(value); // lines: drafted, as before
                break;
            case "O":
                // Free-form curves, but no corner: lofted exactly, and the guard, now asked, agrees within its tolerance.
                Assert.IsType<PartValue>(value);
                break;
            default:
                // "D": a curve meeting the upright at corners, lofted inexactly: refused, where before it was accepted unchecked.
                var error = Assert.IsType<ErrorValue>(value);
                Assert.Equal(BuiltIn.TaperCloses, error.Code);
                Assert.Contains("the loft is inexact", error.Message, StringComparison.Ordinal);
                break;
        }
    }
}
