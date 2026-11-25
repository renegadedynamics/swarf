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
    public async Task An_ellipse_tapered_is_accepted_at_Steiners_volume_and_a_smooth_closed_spline_refused_by_Kerfs_closer_check()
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

        // The smooth closed spline was accepted within 1e-5 of Steiner's volume. Kerf 0.10.0-offline.4 checks its own taper
        // closer (a part in 10⁹ of the volume) and refuses its loft of this one as inexact: refused, in Swarf's words,
        // Kerf's figures the detail, never shown as right.
        var smooth = Assert.IsType<ErrorValue>(await Last(loop, Tapered(loop, 4, 10)));
        Assert.Equal(BuiltIn.TaperCloses, smooth.Code);
        Assert.Contains("Kerf's own check of the solid it built finds it doesn't hold the taper's volume", smooth.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("corner", smooth.Message + smooth.Try, StringComparison.Ordinal);
        Assert.NotNull(smooth.Detail);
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
    [InlineData("o")]
    [InlineData("0")]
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
            case "O" or "o" or "0":
            {
                // Free-form curves, but no corner, and a hole: accepted on Kerf 0.10.0-offline.3. Offline.4 lofts each
                // outline apart and refuses at its own check of the first that is off, carrying that one loft, not the
                // letter's solid (for the O, the hole's, 22.611 mm³). So the refusal is Kerf's check's, Kerf's words the
                // detail, and never figures of a solid nobody built; blaming no corner.
                var wrong = Assert.IsType<ErrorValue>(value);
                Assert.Equal(BuiltIn.TaperCloses, wrong.Code);
                Assert.Contains("Kerf's own check of the tapered sides it built for one of the profile's outlines finds them not the taper's", wrong.Message, StringComparison.Ordinal);
                Assert.Contains("its loft of this profile isn't exact here", wrong.Message, StringComparison.Ordinal);
                Assert.DoesNotContain("mm³", wrong.Message, StringComparison.Ordinal);
                Assert.DoesNotContain("corner", wrong.Message + wrong.Try, StringComparison.Ordinal);
                Assert.False(string.IsNullOrWhiteSpace(wrong.Detail));
                break;
            }
            default:
                // "D": lofted inexactly, refused, where before it was accepted unchecked. Its curves meet its upright's lines
                // smoothly (its corners are between lines), so the refusal blames no corner of a curve's.
                var error = Assert.IsType<ErrorValue>(value);
                Assert.Equal(BuiltIn.TaperCloses, error.Code);
                Assert.Contains("its loft of this profile isn't exact here", error.Message, StringComparison.Ordinal);
                Assert.DoesNotContain("corner", error.Message + error.Try, StringComparison.Ordinal);
                break;
        }
    }

    // A closed spline as the Spline tool draws it through the points given: from the middle of the leg from the last point to
    // the first, round, to there again, its points fixed.
    private static Node Closed(params (double X, double Y)[] p)
    {
        var (a, b) = (p[^1], p[0]);
        var mid = (X: (a.X + b.X) / 2, Y: (a.Y + b.Y) / 2);
        var lines = new List<string>
        {
            "spline s " + string.Join(" ", new[] { mid }.Concat(p).Append(mid).Select(q => FormattableString.Invariant($"({q.X}, {q.Y})"))),
            FormattableString.Invariant($"line s_closing ({a.X}, {a.Y}) ({b.X}, {b.Y}) construction"),
            $"coincident s_closing.start s.p{p.Length}",
            "coincident s_closing.end s.p1",
            "midpoint s.start s_closing",
            "coincident s.end s.start",
        };
        lines.AddRange(Enumerable.Range(1, p.Length).Select(k => $"fix s.p{k}"));
        return SketchNodes.Create(string.Join("\n", lines));
    }

    // A spline's area (by the shoelace) and length, from 200 000 steps of Kerf.Sketching's own evaluation of the curve.
    private static (double Area, double Length) Measured(Node sketch)
    {
        var input = SketchInput.Of(sketch).Input!.Solve(new Dictionary<string, Value>()).Solved!.Value.Value;
        var spline = (Kerf.Sketching.SketchSpline)input.Entity("s");
        const int steps = 200_000;
        var (area, length) = (0.0, 0.0);
        for (var k = 0; k < steps; k++)
        {
            var (p, q) = (spline.Evaluate(spline.Spans * (double)k / steps), spline.Evaluate(spline.Spans * (double)(k + 1) / steps));
            area += (p.X * q.Y - q.X * p.Y) / 2;
            length += Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y));
        }

        return (Math.Abs(area), length);
    }

    [Fact]
    public async Task A_stretched_smooth_closed_spline_is_refused_blaming_no_corner_as_it_has_none()
    {
        // Control points at (±20, ±5), smooth all round, 10° over 4 mm: Kerf builds 928.877 mm³ where Steiner's figure for
        // the outline drawn in (convex, drawn in less than its least radius of curvature) is h·A − P·t·h²/2 + π·t²·h³/3.
        var loop = Closed((20, 5), (-20, 5), (-20, -5), (20, -5));
        var (area, length) = Measured(loop);
        var t = Math.Tan(10 * Math.PI / 180);
        var steiner = 4 * area - length * t * 16 / 2 + Math.PI * t * t * 64 / 3;
        Assert.Equal(928.893, steiner, 3);
        var refused = Assert.IsType<ErrorValue>(await Last(loop, Tapered(loop, 4, 10)));
        Assert.Equal(BuiltIn.TaperCloses, refused.Code);
        Assert.Contains("it holds 928.877 mm³, where the profile's sides carried straight on hold 928.893 mm³", refused.Message, StringComparison.Ordinal);
        Assert.Contains("its loft of this profile isn't exact here", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("corner", refused.Message + refused.Try, StringComparison.Ordinal);
        Assert.Equal("Make the taper smaller or the extrusion shorter, which brings it nearer, Swarf checking each; or extrude it straight.", refused.Try);
        // The exported code says the same.
        var thrown = Assert.Throws<System.Reflection.TargetInvocationException>(() => ExportTests.Run(CSharpExport.Export(Graph.Of(loop, Tapered(loop, 4, 10)))));
        Assert.StartsWith(refused.Code + ": " + refused.Message, thrown.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_eight_point_blob_Kerf_tapers_badly_wrong_is_refused()
    {
        // Smooth all round, 10° over 4 mm: Kerf builds a valid solid of 82.707 mm³. Drawn in by d the outline keeps at least
        // A − P·d of its area (any region does), so the true taper holds at least h·A − P·t·h²/2, and at most h·A.
        var blob = Closed((13, 1), (5, 7), (-2, 20), (-6, 8), (-8, -2), (-10, -8), (0, -16), (16, -12));
        var (area, length) = Measured(blob);
        var t = Math.Tan(10 * Math.PI / 180);
        var (least, most) = (4 * area - length * t * 16 / 2, 4 * area);
        var refused = Assert.IsType<ErrorValue>(await Last(blob, Tapered(blob, 4, 10)));
        Assert.Equal(BuiltIn.TaperCloses, refused.Code);
        var figures = System.Text.RegularExpressions.Regex.Match(refused.Message, @"it holds ([\d.]+) mm³, where the profile's sides carried straight on hold ([\d.]+) mm³");
        var (built, described) = (double.Parse(figures.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                                  double.Parse(figures.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(82.707, built, 3);
        Assert.True(built < least / 10, $"{built} against at least {least}");
        Assert.InRange(described, least, most);
        Assert.DoesNotContain("corner", refused.Message + refused.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_two_volumes_a_refusal_compares_never_read_the_same()
    {
        // The letter C at 1° over 1 mm: to a thousandth both read 13.475, so a place more is given.
        var c = Node("sketch.text", ("text", new Literal(new TextValue("C"))), ("size", Mm(10)));
        var refused = Assert.IsType<ErrorValue>(await Last(c, Tapered(c, 1, 1)));
        Assert.Contains("it holds 13.4752 mm³, where the profile's sides carried straight on hold 13.4746 mm³", refused.Message, StringComparison.Ordinal);
        // And it has corners where its curves meet its ends' lines: blamed on them, as before.
        Assert.Contains("where such a side meets another at a corner the loft is inexact", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Text_Kerf_cant_taper_is_advised_a_profile_Kerf_drafts_named_truly()
    {
        var a = Node("sketch.text", ("text", new Literal(new TextValue("A"))), ("size", Mm(10)));
        var refused = Assert.IsType<ErrorValue>(await Last(a, Tapered(a, 1, 1)));
        Assert.Equal("swarf.taper-not-built", refused.Code);
        Assert.Equal("Extrude it straight, with a Taper of 0°; or taper a profile drawn in a sketch of lines and arcs, which Kerf drafts rather than lofts.", refused.Try);
    }

    [Theory]
    [InlineData("X", 0.5)]
    [InlineData("X", 1.0)]
    [InlineData("X", 3.0)]
    [InlineData("x", 0.5)]
    [InlineData("x", 1.0)]
    [InlineData("x", 3.0)]
    public async Task A_profile_of_lines_Kerf_cant_offset_is_checked_by_its_own_offset_and_accepted(string letter, double taper)
    {
        // The letters X and x, lines only: Kerf drafts them, but can't offset them in the plane even a hair. A profile of
        // straight sides is offset exactly without it (its corners' mitred points move straight), so whether it keeps its
        // shape and the volume of its taper are known all the same: checked, and accepted with nothing to warn of. (They
        // were given with a warning that they couldn't be checked.)
        var x = Node("sketch.text", ("text", new Literal(new TextValue(letter))), ("size", Mm(10)));
        var made = Assert.IsType<PartValue>(await Last(x, Tapered(x, 1, taper)));
        Assert.Empty(made.Warnings);
        if (letter == "X" && taper == 1)
        {
            // A + P·d + K·d² integrated over the length, worked by hand: 12.773235261700963 mm³.
            Assert.Equal(12.773235261700963, made.Part.Volume, 9);
        }
    }

    [Fact]
    public async Task A_profile_of_lines_Kerf_cant_offset_that_closes_is_refused_with_how_far_it_goes()
    {
        // The X at 30° over 1 mm: its strokes narrow to nothing once each side has moved about a third of a millimetre,
        // found by its own offset where Kerf's can't be made, and the figures that work advised (it was refused as Kerf
        // couldn't build it, with nothing to advise).
        var x = Node("sketch.text", ("text", new Literal(new TextValue("X"))), ("size", Mm(10)));
        var refused = Assert.IsType<ErrorValue>(await Last(x, Tapered(x, 1, 30)));
        Assert.Equal("swarf.taper-closes", refused.Code);
        Assert.Equal("A taper of 30° over a Distance of 1 mm can't be made: part of the profile closes 0.58 mm along, where each side has moved 0.34 mm.", refused.Message);
        Assert.Equal("Make the taper at most 18.63°, or the Distance at most 0.58 mm.", refused.Try);
    }
}
