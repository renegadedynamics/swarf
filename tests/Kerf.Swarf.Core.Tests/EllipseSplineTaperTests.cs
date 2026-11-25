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

    // A taper Kerf lofted and built within the limit (Kerf 0.10.0-offline.5, its decision 3206): its one warning, in Swarf's
    // words, saying how far the loft strays (in millimetres, written out) and within the limit Swarf passes; Kerf's words
    // the detail. The relative volume error it says, read back as a number.
    private static double Approximate(Value value, string largest)
    {
        var made = Assert.IsType<PartValue>(value);
        var warned = Assert.Single(made.Warnings, w => w.Code == "modeling.taper-approximate");
        Assert.StartsWith("The taper is approximate: Kerf lofted the profile's sides, and ", warned.Message, StringComparison.Ordinal);
        Assert.Contains($"strays from the taper's sides by up to {largest} mm", warned.Message, StringComparison.Ordinal);
        Assert.Contains("within the 0.05 mm Swarf accepts", warned.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("E-", warned.Message, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(warned.Detail));
        var said = System.Text.RegularExpressions.Regex.Match(warned.Message, @"it holds ([\d.]+)% (more|less) than its taper's volume\.");
        Assert.True(said.Success, warned.Message);
        var percent = double.Parse(said.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) / 100;
        return said.Groups[2].Value == "less" ? -percent : percent;
    }

    // That a volume's error against a figure worked here is the one the warning says, to its three significant figures.
    private static void SaysItsError(double said, double volume, double truth) =>
        Assert.True(Math.Abs((volume - truth) / truth - said) <= 0.01 * Math.Abs(said) + 1e-9, $"{volume} against {truth}: said {said}");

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
    public async Task The_arch_tapered_20_degrees_over_4_mm_is_built_saying_how_far_Kerf_s_loft_strays()
    {
        // Kerf builds a valid 1421.579 mm³ where the profile describes 1422.513: its loft of the spline, trimmed at the floor's
        // corners, strays up to 0.0215 mm from the taper's sides, within Kerf's default limit of 0.05 mm, which Swarf passes.
        // Refused before (Swarf's guard held the volume to a part in 10⁵); now built with the warning, its volume's error
        // the one worked here, and Swarf's guard allows what Kerf measured (it never refuses what Kerf accepted).
        var arch = Arch();
        var value = await Last(arch, Tapered(arch, 4, 20));
        var said = Approximate(value, "0.0215");
        Assert.Equal(1421.579, ((PartValue)value).Part.Volume, 3);
        SaysItsError(said, ((PartValue)value).Part.Volume, Volume(ArchArea, 4, 20));
        // The exported code builds it too.
        ExportTests.Run(CSharpExport.Export(Graph.Of(arch, Tapered(arch, 4, 20))));
    }

    [Theory]
    [InlineData(4, 5, "0.00111")]
    [InlineData(1, 20, "0.0012")]
    [InlineData(1, 5, "0.0000674")]
    public async Task The_arch_tapered_less_is_built_saying_how_far_its_loft_strays(double distance, double taper, string largest)
    {
        var arch = Arch();
        var value = await Last(arch, Tapered(arch, distance, taper));
        SaysItsError(Approximate(value, largest), ((PartValue)value).Part.Volume, Volume(ArchArea, distance, taper));
    }

    [Fact]
    public async Task An_ellipse_tapered_is_accepted_at_Steiners_volume_and_a_smooth_closed_spline_built_saying_how_far_it_strays()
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

        // The smooth closed spline was accepted within 1e-5 of Steiner's volume, then refused by Kerf 0.10.0-offline.4's
        // check of its volume. Offline.5 measures its loft's sides instead: 8.46e-6 mm off at most, past Kerf's tolerance of
        // 1e-6, within the limit, so built with the warning; its volume still within 1e-5 of the figure worked by hand.
        var smooth = await Last(loop, Tapered(loop, 4, 10));
        Approximate(smooth, "0.00000846");
        Assert.True(Math.Abs(((PartValue)smooth).Part.Volume - 961.18373) <= 1e-5 * 961.18373, $"{((PartValue)smooth).Part.Volume}");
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
            default:
            {
                // Free-form curves and a hole: accepted on Kerf 0.10.0-offline.3, refused at Kerf's check of one outline's
                // loft on offline.4. Offline.5 measures each loft on its sides: the hole's strays furthest, within the limit,
                // so the letter is built with the warning, naming the hole's loft (Kerf's figures: the O 2.24e-5 mm, the o
                // 2.46e-6, the 0 3.77e-6, the D 2.08e-3, its hole's loft 0.00462% short of its taper's volume).
                var largest = text switch { "O" => "0.0000224", "o" => "0.00000246", "0" => "0.00000377", _ => "0.00208" };
                Approximate(value, largest);
                Assert.Contains("its hole's loft strays", Assert.Single(value.Warnings).Message, StringComparison.Ordinal);
                if (text == "O")
                {
                    Assert.Equal(16.62929, ((PartValue)value).Part.Volume, 5);
                }

                break;
            }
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
    public async Task A_stretched_smooth_closed_spline_is_built_saying_how_far_its_loft_strays()
    {
        // Control points at (±20, ±5), smooth all round, 10° over 4 mm: Kerf builds 928.877 mm³ where Steiner's figure for
        // the outline drawn in (convex, drawn in less than its least radius of curvature) is h·A − P·t·h²/2 + π·t²·h³/3.
        var loop = Closed((20, 5), (-20, 5), (-20, -5), (20, -5));
        var (area, length) = Measured(loop);
        var t = Math.Tan(10 * Math.PI / 180);
        var steiner = 4 * area - length * t * 16 / 2 + Math.PI * t * t * 64 / 3;
        Assert.Equal(928.893, steiner, 3);
        // Refused by Swarf's guard before (a part in 10⁵); Kerf 0.10.0-offline.5 measures its loft 0.000839 mm off the
        // taper's sides, within the limit: built with the warning, its volume's error Steiner's.
        var value = await Last(loop, Tapered(loop, 4, 10));
        Assert.Equal(928.877, ((PartValue)value).Part.Volume, 3);
        SaysItsError(Approximate(value, "0.000839"), ((PartValue)value).Part.Volume, steiner);
        Assert.Equal("If that is too far for this part, draw the profile with lines and arcs, whose sides Kerf drafts exactly, or extrude it straight, with a Taper of 0°.",
                     Assert.Single(value.Warnings).Try);
    }

    [Fact]
    public async Task An_eight_point_blob_whose_loft_Kerf_makes_badly_from_where_its_seam_is_is_refused()
    {
        // Smooth all round, 10° over 4 mm: Kerf lofts it to a valid solid of 82.707 mm³, 9.87 mm off the taper's sides. A
        // fault of Kerf's (docs/kerf-requests.md, 52): the same closed curve with its seam elsewhere (Kerf's own sweep face of
        // it starts at (14.5, -5.5), Swarf's at the middle of its closing leg) is lofted 0.00225 mm off and built. Refused
        // here, with Kerf's figures. Drawn in by d the outline keeps at least A − P·d of its area (any region does), so the
        // true taper holds at least h·A − P·t·h²/2, and at most h·A.
        var blob = Closed((13, 1), (5, 7), (-2, 20), (-6, 8), (-8, -2), (-10, -8), (0, -16), (16, -12));
        var (area, length) = Measured(blob);
        var t = Math.Tan(10 * Math.PI / 180);
        var (least, most) = (4 * area - length * t * 16 / 2, 4 * area);
        // Kerf 0.10.0-offline.5 measures its loft and refuses it (9.87 mm off), giving the solid's volume and the taper's,
        // which are true: said in Swarf's words, the taper's figure checked here against the bounds worked by hand.
        var refused = Assert.IsType<ErrorValue>(await Last(blob, Tapered(blob, 4, 10)));
        Assert.Equal(BuiltIn.TaperCloses, refused.Code);
        Assert.Contains("its loft strays from the taper's sides by up to 9.87 mm", refused.Message, StringComparison.Ordinal);
        Assert.Contains("more than the 0.05 mm Swarf accepts", refused.Message, StringComparison.Ordinal);
        Assert.Equal("Draw the profile with lines and arcs, whose sides Kerf drafts exactly; or extrude it straight, with a Taper of 0°, which is exact.", refused.Try);
        Assert.False(string.IsNullOrWhiteSpace(refused.Detail));
        var figures = System.Text.RegularExpressions.Regex.Match(refused.Message, @"The solid Kerf built holds ([\d.]+) mm³, where the taper holds ([\d.]+) mm³");
        var (built, described) = (double.Parse(figures.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                                  double.Parse(figures.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(82.707, built, 3);
        Assert.True(built < least / 10, $"{built} against at least {least}");
        Assert.InRange(described, least, most);
        Assert.DoesNotContain("corner", refused.Message + refused.Try, StringComparison.Ordinal);
    }

    // The blob of the test above beside a 20 mm square, apart: a profile of two faces.
    private static Node BlobAndSquare() => SketchNodes.Create(string.Join("\n",
        "spline s (14.5, -5.5) (13, 1) (5, 7) (-2, 20) (-6, 8) (-8, -2) (-10, -8) (0, -16) (16, -12) (14.5, -5.5)",
        "line s_closing (16, -12) (13, 1) construction",
        "coincident s_closing.start s.p8", "coincident s_closing.end s.p1", "midpoint s.start s_closing", "coincident s.end s.start",
        "fix s.p1", "fix s.p2", "fix s.p3", "fix s.p4", "fix s.p5", "fix s.p6", "fix s.p7", "fix s.p8",
        "line ra (40, 0) (60, 0)", "line rb (60, 0) (60, 20)", "line rc (60, 20) (40, 20)", "line rd (40, 20) (40, 0)",
        "coincident ra.end rb.start", "coincident rb.end rc.start", "coincident rc.end rd.start", "coincident rd.end ra.start",
        "fix ra", "fix rb", "fix rc", "fix rd"));

    [Fact]
    public async Task A_refused_face_of_several_has_its_figures_said_as_that_faces_alone()
    {
        // Kerf tapers each face of a profile apart and refuses at the first it can't: its figures are that face's. The blob
        // beside a square: the blob's 82.707 and 1714.032 mm³, said as the blob's, never as the profile's two faces'.
        var two = BlobAndSquare();
        var refused = Assert.IsType<ErrorValue>(await Last(two, Tapered(two, 4, 10)));
        Assert.Equal(BuiltIn.TaperCloses, refused.Code);
        Assert.Contains("the loft of the 1st face from the left, of 457.09 mm² at (", refused.Message, StringComparison.Ordinal);
        Assert.EndsWith("That face's tapered solid holds 82.707 mm³, where its taper holds 1714.032 mm³ (95.2% less than the taper's): " +
                        "the figures are that face's alone, not the profile's.", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("The solid Kerf built", refused.Message, StringComparison.Ordinal);

        // Symmetric, Kerf tapers each side apart, so the figures are one side's: said so, for one face and of several.
        var t = Node("sketch.text", ("text", new Literal(new TextValue("t"))), ("size", Mm(10)));
        var oneSide = Assert.IsType<ErrorValue>(await Last(t, Node("op.extrude", ("profile", Ref(t)), ("distance", Mm(1)), ("extent", Choice("symmetric")), ("taper", Deg(1)), ("result", Choice("new")))));
        Assert.EndsWith("The solid Kerf built on one side of the profile holds 3.454 mm³, where the taper there holds 3.527 mm³ (2.08% less than the taper's): " +
                        "the figures are that side's alone.", oneSide.Message, StringComparison.Ordinal);
        var to = Node("sketch.text", ("text", new Literal(new TextValue("tO"))), ("size", Mm(10)));
        var sides = Assert.IsType<ErrorValue>(await Last(to, Node("op.extrude", ("profile", Ref(to)), ("distance", Mm(1)), ("extent", Choice("symmetric")), ("taper", Deg(1)), ("result", Choice("new")))));
        Assert.Contains("the loft of the 1st face from the left, of 7.14 mm² at (", sides.Message, StringComparison.Ordinal);
        Assert.Contains("That face's tapered solid on one side of the profile holds 3.454 mm³", sides.Message, StringComparison.Ordinal);

        // The word "tP": the t's figures, said as the t's.
        var tp = Node("sketch.text", ("text", new Literal(new TextValue("tP"))), ("size", Mm(10)));
        var word = Assert.IsType<ErrorValue>(await Last(tp, Tapered(tp, 1, 1)));
        Assert.Contains("the loft of the 1st face from the left, of ", word.Message, StringComparison.Ordinal);
        Assert.EndsWith("That face's tapered solid holds 6.927 mm³, where its taper holds 6.971 mm³ (0.632% less than the taper's): " +
                        "the figures are that face's alone, not the profile's.", word.Message, StringComparison.Ordinal);
    }

    // The blob drawn inside a 60 mm square plate: the sketch's two faces, the plate with the blob's hole and the blob filling
    // it, touching along the blob's edge. Written blob first or plate first, which changes where the curves' seams fall.
    private static Node BlobInPlate(bool plateFirst = false)
    {
        string[] blob =
        [
            "spline s (14.5, -5.5) (13, 1) (5, 7) (-2, 20) (-6, 8) (-8, -2) (-10, -8) (0, -16) (16, -12) (14.5, -5.5)",
            "line s_closing (16, -12) (13, 1) construction",
            "coincident s_closing.start s.p8", "coincident s_closing.end s.p1", "midpoint s.start s_closing", "coincident s.end s.start",
            "fix s.p1", "fix s.p2", "fix s.p3", "fix s.p4", "fix s.p5", "fix s.p6", "fix s.p7", "fix s.p8",
        ];
        string[] plate =
        [
            "line ra (-30, -30) (30, -30)", "line rb (30, -30) (30, 30)", "line rc (30, 30) (-30, 30)", "line rd (-30, 30) (-30, -30)",
            "coincident ra.end rb.start", "coincident rb.end rc.start", "coincident rc.end rd.start", "coincident rd.end ra.start",
            "fix ra", "fix rb", "fix rc", "fix rd",
        ];
        return SketchNodes.Create(string.Join("\n", plateFirst ? [.. plate, .. blob] : [.. blob, .. plate]));
    }

    private static Node Symmetric(Node profile, double distance, double taper) =>
        Node("op.extrude", ("profile", Ref(profile)), ("distance", Mm(distance)), ("extent", Choice("symmetric")), ("taper", Deg(taper)), ("result", Choice("new")));

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_refused_loft_of_a_plate_round_an_island_is_the_one_Kerf_refused_whichever_way_it_was_drawn(bool plateFirst, bool symmetric)
    {
        // Kerf tapers each face apart; Swarf knows the face refused by tapering each in its own call, and the loft within it
        // by Kerf's wire, never by geometry (the plate's hole and the blob that fills it have one area and centroid). Drawn
        // blob first, the blob's own loft is refused (Kerf's seam fault, request 52); plate first, the plate's hole's.
        var plate = BlobInPlate(plateFirst);
        var value = await Last(plate, symmetric ? Symmetric(plate, 4, 10) : Tapered(plate, 4, 10));
        TestContext.Current.TestOutputHelper?.WriteLine(value is ErrorValue shown ? shown.Message : value.ToString());
        // Symmetric, 2 mm each side, drawn blob first, Kerf lofts the blob near enough and builds the whole: no refusal to name.
        if (!plateFirst && symmetric)
        {
            Assert.IsType<PartValue>(value);
            return;
        }

        var refused = Assert.IsType<ErrorValue>(value);
        Assert.Equal(BuiltIn.TaperCloses, refused.Code);
        if (plateFirst)
        {
            Assert.Contains("the loft of the hole of the 1st face from the left, of 3142.91 mm² at (", refused.Message, StringComparison.Ordinal);
            Assert.Contains("That loft" + (symmetric ? " on one side of the profile" : "") + " holds ", refused.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("457.09", refused.Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("the loft of the 2nd face from the left, of 457.09 mm² at (", refused.Message, StringComparison.Ordinal);
            Assert.Contains("That face's tapered solid" + (symmetric ? " on one side of the profile" : "") + " holds ", refused.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("hole", refused.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_hole_that_touches_its_faces_edge_is_refused_leaning_in_saying_so()
    {
        // A crescent: a circle of radius 5 with one of 4 inside it, touching it, in a rectangle. Leaning in, the crescent's
        // hole grows through the edge it touches from the start: said so, with nothing to search (it said "runs into … 0 mm
        // along, where each side has moved 0 mm").
        var crescent = SketchNodes.Create(string.Join("\n",
            "circle big (0, 0) 5", "circle small (1, 0) 4", "fix big", "fix small",
            "line ra (-20, -10) (20, -10)", "line rb (20, -10) (20, 10)", "line rc (20, 10) (-20, 10)", "line rd (-20, 10) (-20, -10)",
            "coincident ra.end rb.start", "coincident rb.end rc.start", "coincident rc.end rd.start", "coincident rd.end ra.start",
            "fix ra", "fix rb", "fix rc", "fix rd"));
        var refused = Assert.IsType<ErrorValue>(await Last(crescent, Tapered(crescent, 2, 5)));
        Assert.Equal(BuiltIn.TaperCloses, refused.Code);
        Assert.Contains("touches its outer edge in the profile, so leaning in, the hole grows through that edge from the start.", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(" 0 mm along", refused.Message, StringComparison.Ordinal);
        Assert.StartsWith("Lean it out (a negative Taper)", refused.Try, StringComparison.Ordinal);

        // One face, a hole tangent inside it: the same.
        var tangent = SketchNodes.Create("circle big (0, 0) 5\ncircle small (1, 0) 4\nfix big\nfix small");
        var one = Assert.IsType<ErrorValue>(await Last(tangent, Tapered(tangent, 2, 5)));
        TestContext.Current.TestOutputHelper?.WriteLine(one.Message);
        Assert.Contains("touch", one.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(" 0 mm along", one.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Touching_solids_tapered_in_export_to_3MF_as_objects_of_their_own_each_closed()
    {
        // Two solids that touch along an edge would make an edge of four triangles in one mesh; Swarf writes each solid as
        // an object of its own, each closed, so nothing is said of them.
        var plate = BlobInPlate();
        var made = Assert.IsType<PartValue>(await Last(plate, Tapered(plate, 4, 5)));
        Assert.Equal(2, made.Part.Solids().Count);
        var file = Kerf.Swarf.Core.Export.ShapeExport.Write(made.Part, new("n"), "The plate", Kerf.Swarf.Core.Export.ShapeFormat.ThreeMf,
                                                            ExportSettings.Default, Token);
        Assert.Equal(2, file.Bodies);
        Assert.DoesNotContain(file.Warnings, w => w.Code.Contains("open", StringComparison.Ordinal) || w.Code.Contains("closed", StringComparison.Ordinal) ||
                                                 w.Code.Contains("unsound", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Faces_that_touch_are_told_apart_leaning_in_and_said_truly_leaning_out()
    {
        var plate = BlobInPlate();
        Assert.Equal(2, Assert.IsType<SketchValue>(await Last(plate)).Sketch.Faces().Count);

        // 10° in over 4 mm: Kerf builds the plate and refuses the blob; the refused face is the blob, found by the section of
        // the solid Kerf carries (its area and centroid), not the plate it touches.
        var refused = Assert.IsType<ErrorValue>(await Last(plate, Tapered(plate, 4, 10)));
        Assert.Contains("the loft of the 2nd face from the left, of 457.09 mm² at (", refused.Message, StringComparison.Ordinal);
        Assert.Contains("That face's tapered solid holds 82.707 mm³, where its taper holds 1714.032 mm³", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("3142.91", refused.Message, StringComparison.Ordinal);

        // 5° in: Kerf builds both, each warned; leaning in they part, meeting only along the edge they share at the start,
        // so Swarf builds it too (it refused it, naming the plate twice, as running into itself).
        var built = await Last(plate, Tapered(plate, 4, 5));
        var made = Assert.IsType<PartValue>(built);
        Assert.Equal(14117.1476, made.Part.Volume, 3);
        Assert.Equal(2, made.Warnings.Count(w => w.Code == "modeling.taper-approximate"));

        // Leaning out they overlap from the start: refused, naming the two faces, with nothing to search.
        var outwards = Assert.IsType<ErrorValue>(await Last(plate, Tapered(plate, 4, -10)));
        Assert.Equal(BuiltIn.TaperCloses, outwards.Code);
        Assert.Equal("A taper of -10° over a Distance of 4 mm can't be made: the 1st face from the left, of 3142.91 mm² at (-0.3052, 0.2231, 0) and the 2nd face " +
                     "from the left, of 457.09 mm² at (2.0988, -1.5338, 0) touch in the profile, so leaning out, each grows into the other from the start.", outwards.Message);
        Assert.DoesNotContain(" 0 mm along", outwards.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_circle_drawn_in_a_rectangle_tapers_in_and_is_refused_out_saying_why()
    {
        // Two faces that touch along the circle: the rectangle with its hole and the disc. Drafted (lines and arcs), exact.
        var drawn = SketchNodes.Create(string.Join("\n",
            "circle c (0, 0) 5", "fix c",
            "line ra (-20, -10) (20, -10)", "line rb (20, -10) (20, 10)", "line rc (20, 10) (-20, 10)", "line rd (-20, 10) (-20, -10)",
            "coincident ra.end rb.start", "coincident rb.end rc.start", "coincident rc.end rd.start", "coincident rd.end ra.start",
            "fix ra", "fix rb", "fix rc", "fix rd"));
        Assert.Equal(2, Assert.IsType<SketchValue>(await Last(drawn)).Sketch.Faces().Count);
        var made = Assert.IsType<PartValue>(await Last(drawn, Tapered(drawn, 2, 5)));
        Assert.Empty(made.Warnings);
        Assert.Equal(2, made.Part.Solids().Count);
        var refused = Assert.IsType<ErrorValue>(await Last(drawn, Tapered(drawn, 2, -5)));
        Assert.EndsWith("touch in the profile, so leaning out, each grows into the other from the start.", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("O")]
    [InlineData("Oi")]
    [InlineData("Do")]
    public async Task What_Swarfs_guard_allows_a_warned_taper_is_Kerfs_bounds_and_would_catch_a_hole_not_cut_or_a_face_left_out(string text)
    {
        // The guard allows the sum of Kerf's bounds on each loft it accepted (FeatureDepth.TaperAllowance), so it doesn't
        // refuse what Kerf accepts (the builds above), and far less than a hole's taper or a small face's (the O's hole, the
        // i's dot), so a solid with one not cut or left out would be refused. 1° over 1 mm, tapered by Kerf itself.
        var letters = Node("sketch.text", ("text", new Literal(new TextValue(text))), ("size", Mm(10)));
        var faces = Assert.IsType<SketchValue>(await Last(letters)).Sketch.Faces();
        var made = Kerf.Modeling.Operations.Extrude(faces, 1, new Kerf.Modeling.Operations.ExtrudeOptions { Taper = 1 });
        Assert.Contains(made.Diagnostics, d => d.Code == Kerf.Modeling.ModelingDiagnostics.TaperApproximate);
        // Each face's own warnings, from its own call, as the judge has them.
        var warnings = faces.Select(f => (IReadOnlyList<Kerf.Diagnostic>)[.. Kerf.Modeling.Operations.Extrude([f], 1, new Kerf.Modeling.Operations.ExtrudeOptions { Taper = 1 })
                                                                                .Diagnostics.Where(d => d.Code == Kerf.Modeling.ModelingDiagnostics.TaperApproximate)]).ToList();
        var allowance = FeatureDepth.TaperAllowance(faces, 1, false, 1, warnings);
        // A hole left uncut, or the smallest face left out, 1 mm tall, holds far more.
        var smallest = faces.Min(f => f.Area);
        var holes = faces.SelectMany(f => f.InnerWires()).Select(w => Kerf.Topology.Face.Make(w).Area).DefaultIfEmpty(double.MaxValue).Min();
        Assert.True(allowance > 0);
        Assert.True(allowance < 0.1 * Math.Min(smallest, holes), $"{allowance} against a face of {smallest} mm² and a hole of {holes} mm², 1 mm tall");
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant($"{text}: allows {allowance} mm³ of {made.Value.Volume}"));
    }

    [Fact]
    public async Task The_letter_C_is_built_saying_how_far_its_loft_strays_where_it_was_refused_at_its_corners()
    {
        // The letter C at 1° over 1 mm: refused by Swarf's guard before (13.4752 mm³ against 13.4746, its curves meeting its
        // ends' lines at corners); Kerf 0.10.0-offline.5 measures its loft 0.00142 mm off the taper's sides, within the
        // limit, so it is built with the warning, and Swarf's guard allows what Kerf measured.
        var c = Node("sketch.text", ("text", new Literal(new TextValue("C"))), ("size", Mm(10)));
        var value = await Last(c, Tapered(c, 1, 1));
        // Swarf's guard's figure for the taper was said to four places, too few to check the warning's error by: its
        // volume is checked against it, as the figure the guard allows.
        Assert.Equal(0.0000473, Approximate(value, "0.00142"), 9);
        Assert.Equal(13.4746, ((PartValue)value).Part.Volume, 3);
        Assert.Contains("its loft strays", Assert.Single(value.Warnings).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("t", "its loft strays from the taper's sides by up to 0.538 mm (0.0478 mm on average)", "The solid Kerf built holds 6.927 mm³, where the taper holds 6.971 mm³ (0.632% less than the taper's).")]
    [InlineData("P", "the loft of one of its outlines strays from the taper's sides by up to 0.51 mm (0.0151 mm on average)", "The solid Kerf built holds 13.734 mm³, where the taper holds 14.057 mm³ (2.3% less than the taper's).")]
    public async Task A_letter_Kerf_lofts_too_far_from_the_taper_is_refused_with_Kerf_s_true_figures(string text, string strays, string figures)
    {
        // Kerf 0.10.0-offline.5 refuses the t and the P past the limit (decision 3206), carrying the whole solid tried and
        // its true figures (decision 3207): said in Swarf's words, as the profile's solid's, and the limit Swarf passes.
        var letters = Node("sketch.text", ("text", new Literal(new TextValue(text))), ("size", Mm(10)));
        var refused = Assert.IsType<ErrorValue>(await Last(letters, Tapered(letters, 1, 1)));
        Assert.Equal(BuiltIn.TaperCloses, refused.Code);
        Assert.StartsWith("A taper of 1° over a Distance of 1 mm can't be made near enough: Kerf tapers a profile with free-form sides", refused.Message, StringComparison.Ordinal);
        Assert.Contains(strays + ", more than the 0.05 mm Swarf accepts.", refused.Message, StringComparison.Ordinal);
        Assert.EndsWith(figures, refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("smaller", refused.Try, StringComparison.Ordinal);
        // The exported code throws the same.
        var thrown = Assert.Throws<System.Reflection.TargetInvocationException>(() => ExportTests.Run(CSharpExport.Export(Graph.Of(letters, Tapered(letters, 1, 1)))));
        Assert.StartsWith(refused.Code + ": " + refused.Message, thrown.InnerException!.Message, StringComparison.Ordinal);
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
