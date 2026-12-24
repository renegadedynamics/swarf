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
[Kerf.Swarf.Tests.RunsLong(30, "tapered text and splines, each built in the graph and in compiled C# (22 December 2026).")]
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
    public async Task The_arch_tapered_20_degrees_over_4_mm_is_ruled_exactly_at_the_volume_the_profile_describes()
    {
        // Kerf 0.10.0-offline.5 lofted the spline, trimmed at the floor's corners, 0.0215 mm off the taper's sides, and built
        // 1421.579 mm³ with the warning. Offline.6 rules each side exactly to its own offset (its decisions 3208 to 3211), so
        // it builds, clean, the 1422.513 mm³ the profile describes, worked here apart from Kerf and Swarf's guard alike.
        var arch = Arch();
        var made = Assert.IsType<PartValue>(await Last(arch, Tapered(arch, 4, 20)));
        Assert.Empty(made.Warnings);
        Assert.Equal(Volume(ArchArea, 4, 20), made.Part.Volume, 2);
        // The exported code builds it too.
        ExportTests.Run(CSharpExport.Export(Graph.Of(arch, Tapered(arch, 4, 20))));
    }

    [Theory]
    [InlineData(4, 5)]
    [InlineData(1, 20)]
    [InlineData(1, 5)]
    public async Task The_arch_tapered_less_is_ruled_exactly_too(double distance, double taper)
    {
        // Each warned by offline.5 (its loft 0.00111, 0.0012 and 0.0000674 mm off): clean now, at the profile's volume.
        var arch = Arch();
        var made = Assert.IsType<PartValue>(await Last(arch, Tapered(arch, distance, taper)));
        Assert.Empty(made.Warnings);
        Assert.Equal(Volume(ArchArea, distance, taper), made.Part.Volume, 2);
    }

    [Fact]
    public async Task An_ellipse_tapered_is_accepted_at_Steiners_volume_and_a_smooth_closed_spline_ruled_exactly()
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
        // check of its volume; offline.5 built its loft with the warning, 8.46e-6 mm off. Offline.6 rules its side exactly
        // (its decisions 3208 to 3211), clean, within 1e-5 of the figure worked by hand.
        var smooth = Assert.IsType<PartValue>(await Last(loop, Tapered(loop, 4, 10)));
        Assert.Empty(smooth.Warnings);
        Assert.True(Math.Abs(smooth.Part.Volume - 961.18373) <= 1e-5 * 961.18373, $"{smooth.Part.Volume}");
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
                // loft on offline.4, built with a warning of the hole's loft on offline.5 (the O 2.24e-5 mm, the o 2.46e-6,
                // the 0 3.77e-6, the D 2.08e-3). Offline.6 rules each side exactly (its decisions 3208 to 3211): clean, and
                // Swarf's guard finds its volume the outline's sides carried straight on, to a part in 10⁵.
                var made = Assert.IsType<PartValue>(value);
                Assert.Empty(made.Warnings);
                if (text == "O")
                {
                    // The outline's sides carried straight on hold 16.62928008 mm³ (the outline's mitred offset area
                    // integrated by Simpson's rule on 32 pieces, worked apart from Kerf in the review); offline.5's loft
                    // held 16.62929, its sides' figure. Within a part in 10⁷.
                    Assert.True(Math.Abs(made.Part.Volume - 16.62928008) <= 1e-7 * 16.62928008, $"{made.Part.Volume}");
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
    public async Task A_stretched_smooth_closed_spline_is_ruled_exactly_at_Steiners_volume()
    {
        // Control points at (±20, ±5), smooth all round, 10° over 4 mm: Kerf builds 928.877 mm³ where Steiner's figure for
        // the outline drawn in (convex, drawn in less than its least radius of curvature) is h·A − P·t·h²/2 + π·t²·h³/3.
        var loop = Closed((20, 5), (-20, 5), (-20, -5), (20, -5));
        var (area, length) = Measured(loop);
        var t = Math.Tan(10 * Math.PI / 180);
        var steiner = 4 * area - length * t * 16 / 2 + Math.PI * t * t * 64 / 3;
        Assert.Equal(928.893, steiner, 3);
        // Refused by Swarf's guard before (a part in 10⁵); Kerf 0.10.0-offline.5 lofted it 0.000839 mm off the taper's sides
        // and built 928.877 mm³ with the warning. Offline.6 rules its side exactly (its decisions 3208 to 3211, Steiner's
        // figure its far end's area and volume, 3210): clean, at Steiner's volume.
        var made = Assert.IsType<PartValue>(await Last(loop, Tapered(loop, 4, 10)));
        Assert.Empty(made.Warnings);
        Assert.True(Math.Abs(made.Part.Volume - steiner) <= 1e-6 * steiner, $"{made.Part.Volume} against Steiner's {steiner}");
    }

    [Fact]
    public async Task An_eight_point_blob_Kerf_lofted_badly_from_where_its_seam_is_is_ruled_exactly_wherever_its_seam_is()
    {
        // Smooth all round, 10° over 4 mm. Kerf 0.10.0-offline.5 lofted it to a valid solid of 82.707 mm³, 9.87 mm off the
        // taper's sides, and refused it: a fault of Kerf's from where its seam is (docs/kerf-requests.md, 52; Swarf's starts
        // at the middle of its closing leg). Offline.6 rules its side exactly, whatever the seam (Kerf's test of it, every
        // seam within 1.2e-11 of 1714.0325 mm³): clean. Drawn in by d the outline keeps at least A − P·d of its area (any
        // region does), so the true taper holds at least h·A − P·t·h²/2, and at most h·A.
        var blob = Closed((13, 1), (5, 7), (-2, 20), (-6, 8), (-8, -2), (-10, -8), (0, -16), (16, -12));
        var (area, length) = Measured(blob);
        var t = Math.Tan(10 * Math.PI / 180);
        var (least, most) = (4 * area - length * t * 16 / 2, 4 * area);
        var made = Assert.IsType<PartValue>(await Last(blob, Tapered(blob, 4, 10)));
        Assert.Empty(made.Warnings);
        Assert.InRange(made.Part.Volume, 1714.032, 1714.033);
        Assert.InRange(made.Part.Volume, least, most);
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
    public async Task The_blob_beside_a_square_is_ruled_exactly_where_it_was_refused()
    {
        // Kerf 0.10.0-offline.5 lofted the blob badly (82.707 mm³ of its 1714.032) and refused the profile; offline.6 rules
        // it exactly: the blob's 1714.0325 mm³ and the square's own, clean.
        var two = BlobAndSquare();
        var made = Assert.IsType<PartValue>(await Last(two, Tapered(two, 4, 10)));
        Assert.Empty(made.Warnings);
        Assert.Equal(2, made.Part.Solids().Count);
        Assert.InRange(made.Part.Solids().Max(s => s.Volume), 1714.032, 1714.033);
    }

    // The blob as Kerf makes it (a clamped cubic B-spline whose poles are its points, from the middle of the leg from the
    // last to the first and back there), moved along x: its seam at (14.5, -5.5) + dx, where Kerf's fallback loft of its
    // side, leaning out 17° or more over 4 mm, is built near the taper and not exactly (Kerf's own case, "foldblob": the
    // side's offset folds back on itself, so it can't be ruled). Swarf's Spline tool draws the curve with its seam
    // elsewhere, so this profile is made in Kerf, and judged by Swarf's one judge, as the exported code calls it.
    internal static Kerf.Topology.Face KerfBlob(double dx)
    {
        (double X, double Y)[] points = [(13, 1), (5, 7), (-2, 20), (-6, 8), (-8, -2), (-10, -8), (0, -16), (16, -12)];
        var middle = new Point3D((points[0].X + points[^1].X) / 2 + dx, (points[0].Y + points[^1].Y) / 2, 0);
        List<Point3D> poles = [middle, .. points.Select(p => new Point3D(p.X + dx, p.Y, 0)), middle];
        var spans = poles.Count - 3;
        List<double> knots = [0, 0, 0, .. Enumerable.Range(0, spans + 1).Select(i => (double)i), spans, spans, spans];
        return global::Kerf.Construction.ShapeFactory.FromWire(global::Kerf.Construction.ShapeFactory.FromEdgesInAnyOrder([new BSpline(poles, knots, 3).Edge]).Value, planarOnly: true, fix: true).Value;
    }

    // A 20 × 30 rectangle to the blob's left.
    private static Kerf.Topology.Face LeftOfBlob() => global::Kerf.Construction.ShapeFactory.FromWire(global::Kerf.Construction.ShapeFactory.Polygon([new(-40, -30, 0), new(-20, -30, 0), new(-20, 0, 0), new(-40, 0, 0)], closed: true).Value, planarOnly: true, fix: true).Value;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_corner_Kerf_cant_taper_in_a_profile_of_several_faces_is_said_of_the_face_Kerf_says(bool fourFirst)
    {
        // Kerf tapers each face of a profile apart, refuses at the first it can't, and says which by its value `face` (Kerf
        // 0.10.0-offline.6, its decision 3215), which Swarf reads rather than tapering each face in a call of its own. The
        // letter 4 at 1° over 1 mm, given first or second beside a rectangle to its left: at the sharp corner of its hole where
        // a line meets a Bézier that curves tightly away, the sides part 0.0585741 mm along, said cut down to 0.0585 (Kerf 0.10.0-offline.8's
        // modeling.taper-corner-unmet, its decision 3216). The 4 is named, the 2nd from the left either way.
        var four = await Letter("4");
        IReadOnlyList<Kerf.Topology.Face> faces = fourFirst ? [four, LeftOfBlob()] : [LeftOfBlob(), four];
        var refused = Assert.Throws<Refused>(() => FeatureDepth.Tapered(faces, 1, false, 1));
        Assert.Equal("swarf.taper-corner-unmet", refused.Code);
        Assert.StartsWith("A taper of 1° over a Distance of 1 mm can't be made: at a sharp corner of the 2nd face from the left, of ", refused.Said, StringComparison.Ordinal);
        Assert.Contains(" where a curve meets another side, the two sides part 0.0585 mm along: the taper opens the corner out", refused.Said, StringComparison.Ordinal);
        Assert.Contains("Beside a side curved as tightly as this, a sharp corner parts almost at once.", refused.Said, StringComparison.Ordinal);
        Assert.DoesNotContain("600", refused.Said, StringComparison.Ordinal); // the rectangle's area, never named
        Assert.Contains("at the corner at (", refused.Detail ?? "", StringComparison.Ordinal); // Kerf's words give its place
        Assert.StartsWith("Make the Distance at most 0.05 mm, or the taper smaller; or round that corner in the sketch", refused.Try, StringComparison.Ordinal);
        Assert.DoesNotContain("rounded corner", refused.Try, StringComparison.Ordinal); // Kerf's corner kind isn't in this Kerf
        // What it advises builds.
        Assert.True(FeatureDepth.Tapered(faces, 0.05, false, 1).Volume > 0);

        // The blob leaning out 50° over 4 mm beside the rectangle, refused before as its loft strayed 0.0776 mm, is ruled now
        // (offline.8, its decisions 3216 and 3217), clean, at the volume Kerf builds.
        IReadOnlyList<Kerf.Topology.Face> blob = fourFirst ? [KerfBlob(0), LeftOfBlob()] : [LeftOfBlob(), KerfBlob(0)];
        Core.Warned.Begin();
        var made = FeatureDepth.Tapered(blob, 4, false, -50);
        Assert.Empty(Core.Warned.Said);
        Assert.Equal(Kerf.Modeling.Operations.Extrude(blob, 4, new Kerf.Modeling.ModelExtrudeOptions { Taper = Angle.FromDegrees(-50) }).Value.Volume, made.Volume, 9);
    }

    // A letter's face, as Swarf's Text gives it at 10 mm.
    private static async Task<Kerf.Topology.Face> Letter(string letter)
    {
        var text = Node("sketch.text", ("text", new Literal(new TextValue(letter))), ("size", Mm(10)));
        return Assert.Single(Assert.IsType<SketchValue>(await Last(text)).Sketch.Faces());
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
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_plate_round_an_island_is_ruled_exactly_whichever_way_it_was_drawn(bool symmetric)
    {
        // Kerf 0.10.0-offline.5 lofted the blob (as the island, or as the plate's hole) and refused one loft or the other,
        // which Swarf named by tapering each face in its own call. Offline.6 rules both exactly, whatever the seam (its
        // decisions 3208 to 3211): built clean, the same solid drawn blob first or plate first.
        var volumes = new List<double>();
        foreach (var plateFirst in new[] { false, true })
        {
            var plate = BlobInPlate(plateFirst);
            var made = Assert.IsType<PartValue>(await Last(plate, symmetric ? Symmetric(plate, 4, 10) : Tapered(plate, 4, 10)));
            Assert.Empty(made.Warnings);
            Assert.Equal(2, made.Part.Solids().Count);
            volumes.Add(made.Part.Volume);
        }

        Assert.Equal(volumes[0], volumes[1], 6);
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
        // Leaning out isn't offered: the profile's faces touch one another too, and would grow into each other.
        Assert.Equal("Draw the hole clear of the edge.", refused.Try);
        Assert.IsType<ErrorValue>(await Last(crescent, Tapered(crescent, 2, -5)));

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

        // 10° and 5° in over 4 mm: Kerf rules both faces exactly (offline.5 refused the blob's loft at 10° and warned of both at
        // 5°); leaning in they part, meeting only along the edge they share at the start, so Swarf builds it (it refused it,
        // naming the plate twice, as running into itself). The blob's solid at 10° is its own 1714.0325 mm³.
        var ten = Assert.IsType<PartValue>(await Last(plate, Tapered(plate, 4, 10)));
        Assert.Empty(ten.Warnings);
        Assert.Contains(ten.Part.Solids(), s => s.Volume is >= 1714.032 and <= 1714.033);
        var made = Assert.IsType<PartValue>(await Last(plate, Tapered(plate, 4, 5)));
        Assert.Empty(made.Warnings);
        // The plate is the 60 mm square less the blob's hole, and the island fills it: the hole grows by the blob's length
        // P times d as the island shrinks by it (their corner-free terms cancel), so the two hold the square's taper less
        // P·t·h², worked here from the square's sides and the blob's length apart from Kerf (offline.5's lofts held
        // 14117.1476). Within a part in 10⁷.
        var (_, length) = Measured(plate);
        var t = Math.Tan(5 * Math.PI / 180);
        var square = 4 * 3600 - 240 * t * 16 / 2 + 4 * t * t * 64 / 3;
        var worked = square - length * t * 16;
        Assert.True(Math.Abs(made.Part.Volume - worked) <= 1e-7 * worked, $"{made.Part.Volume} against {worked}");

        // Leaning out they overlap from the start: refused, naming the two faces, with nothing to search.
        var outwards = Assert.IsType<ErrorValue>(await Last(plate, Tapered(plate, 4, -10)));
        Assert.Equal(BuiltIn.TaperCloses, outwards.Code);
        Assert.Equal("A taper of -10° over a Distance of 4 mm can't be made: the 1st face from the left, of 3142.91 mm² at (-0.3052, 0.2231, 0) mm and the 2nd face " +
                     "from the left, of 457.09 mm² at (2.0988, -1.5338, 0) mm touch in the profile, so leaning out, each grows into the other from the start.", outwards.Message);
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
    [InlineData("blob, rectangle")]
    [InlineData("rectangle, blob")]
    [InlineData("two blobs")]
    public void What_Swarfs_guard_allows_a_warned_taper_is_Kerfs_bounds_and_would_catch_a_hole_not_cut_or_a_face_left_out(string drawn)
    {
        // The guard allows the sum of Kerf's bounds on each loft it accepted (FeatureDepth.TaperAllowance), so it doesn't
        // refuse what Kerf accepts, and far less than a small face's taper, so a solid with one left out would be refused.
        // Kerf's blob leaning out 20° over 4 mm, beside a rectangle or another blob, tapered by Kerf itself: Kerf lofted it and
        // warned until 0.10.0-offline.8 rules it (its decisions 3216 and 3218: the fold guard had its sign the wrong way
        // round), clean. Kerf now lofts nothing it has met, so the warning a loft gives is made here as Kerf words it (its
        // largest, mean and wire, and the face it is of) and given to the guard.
        IReadOnlyList<Kerf.Topology.Face> faces = drawn switch
        {
            "blob, rectangle" => [KerfBlob(0), LeftOfBlob()],
            "rectangle, blob" => [LeftOfBlob(), KerfBlob(0)],
            _ => [KerfBlob(0), KerfBlob(60)],
        };
        var options = new Kerf.Modeling.ModelExtrudeOptions { Taper = Angle.FromDegrees(-20), MaxTaperDeviation = FeatureDepth.TaperLimit };
        var made = Kerf.Modeling.Operations.Extrude(faces, 4, options);
        Assert.DoesNotContain(made.Diagnostics, d => d.Code == Kerf.Modeling.ModelingDiagnostics.TaperApproximate);
        var blob = faces[0].Area < faces[^1].Area ? 0 : faces.Count - 1; // the blob, or the first of two
        List<Kerf.Diagnostic> approximate = [Kerf.Diagnostic.Warning(Kerf.Modeling.ModelingDiagnostics.TaperApproximate, "Kerf's words.")
            .WithValue("largest", 0.0079).WithValue("mean", 0.002).WithValue("wire", 0).WithValue(FeatureDepth.FaceValue, blob)];
        // Each face's warnings as the judge has them, by the face Kerf says each is of (Kerf 0.10.0-offline.6's `face`).
        var byFace = FeatureDepth.ByFace(approximate, faces.Count);
        for (var k = 0; k < faces.Count; k++)
        {
            Assert.Equal(k == blob ? 1 : 0, byFace[k].Count);
        }

        var allowance = FeatureDepth.TaperAllowance(faces, 4, false, -20, byFace);
        var smallest = faces.Min(f => f.Area);
        Assert.True(allowance > 0);
        Assert.True(allowance < 0.1 * smallest, $"{allowance} against a face of {smallest} mm², 4 mm tall");
        // And Swarf's judge builds what Kerf built, with nothing to warn of.
        Core.Warned.Begin();
        Assert.Equal(made.Value.Volume, FeatureDepth.Tapered(faces, 4, false, -20).Volume, 9);
        Assert.Empty(Core.Warned.Said);
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant($"{drawn}: allows {allowance} mm³ of {made.Value.Volume}"));
    }

    [Fact]
    public async Task The_letter_C_is_ruled_exactly_where_it_was_refused_at_its_corners()
    {
        // The letter C at 1° over 1 mm: refused by Swarf's guard before (13.4752 mm³ against 13.4746, its curves meeting its
        // ends' lines at corners), then built with a warning of its loft, 0.00142 mm off (Kerf 0.10.0-offline.5). Offline.6
        // rules its sides exactly, the corners trimmed where the offsets cross (its decisions 3208 to 3211): clean, at the
        // volume Swarf's guard works out.
        var c = Node("sketch.text", ("text", new Literal(new TextValue("C"))), ("size", Mm(10)));
        var made = Assert.IsType<PartValue>(await Last(c, Tapered(c, 1, 1)));
        Assert.Empty(made.Warnings);
        Assert.Equal(13.4746, made.Part.Volume, 3);
    }

    [Theory]
    [InlineData("t")]
    [InlineData("P")]
    public async Task A_letter_Kerf_lofted_too_far_from_the_taper_is_ruled_exactly(string text)
    {
        // Kerf 0.10.0-offline.5 refused the t and the P past the limit (their lofts 0.538 and 0.51 mm off, holding 6.927 of
        // 6.971 mm³ and 13.734 of 14.057). Offline.6 rules them exactly (2e-8 to 6.8e-8 mm off, Kerf's tests): clean, at the
        // taper's volume, and the exported code builds them too.
        var letters = Node("sketch.text", ("text", new Literal(new TextValue(text))), ("size", Mm(10)));
        var made = Assert.IsType<PartValue>(await Last(letters, Tapered(letters, 1, 1)));
        Assert.Empty(made.Warnings);
        Assert.Equal(text == "t" ? 6.971 : 14.057, made.Part.Volume, 3);
        ExportTests.Run(CSharpExport.Export(Graph.Of(letters, Tapered(letters, 1, 1))));
    }

    [Fact]
    public async Task Text_Kerf_cant_taper_is_said_by_its_corner_and_the_rest_tapers()
    {
        // Kerf 0.10.0-offline.8 follows a letter's outline exactly (its decisions 3216 and 3217): the A, refused before as
        // Kerf couldn't offset it, is built. Swarf's own guard couldn't offset it in the plane to check the volume until Kerf
        // 0.13.0, and said so; it can now, so it is built clean. The 4, the p and the y at 1° over 1 mm are refused at a sharp corner where
        // a line meets a Bézier that curves tightly away, each with how far along its sides part; the y at 0.5° parts past
        // its far end, so it is built.
        var a = Node("sketch.text", ("text", new Literal(new TextValue("A"))), ("size", Mm(10)));
        var made = Assert.IsType<PartValue>(await Last(a, Tapered(a, 1, 1)));
        Assert.Empty(made.Warnings);
        // Kerf's bounds, 0.0585741, 0.170752 and 0.648381, said cut down: the sides part no sooner than said.
        foreach (var (letter, along, most) in new[] { ("4", "0.0585", "0.05"), ("p", "0.1707", "0.17"), ("y", "0.6483", "0.64") })
        {
            var text = Node("sketch.text", ("text", new Literal(new TextValue(letter))), ("size", Mm(10)));
            var refused = Assert.IsType<ErrorValue>(await Last(text, Tapered(text, 1, 1)));
            Assert.Equal("swarf.taper-corner-unmet", refused.Code);
            Assert.Contains($"at a sharp corner of the profile where a curve meets another side, the two sides part {along} mm along", refused.Message, StringComparison.Ordinal);
            Assert.StartsWith($"Make the Distance at most {most} mm, or the taper smaller;", refused.Try, StringComparison.Ordinal);
            Assert.Contains("of face 0's", refused.Detail ?? "", StringComparison.Ordinal); // Kerf's words, the detail, name its place
            // "Almost at once" only where the sides part within a tenth of a millimetre: the 4, not the p or the y.
            Assert.Equal(letter == "4", refused.Message.Contains("parts almost at once", StringComparison.Ordinal));
        }

        var y = Node("sketch.text", ("text", new Literal(new TextValue("y"))), ("size", Mm(10)));
        Assert.IsType<PartValue>(await Last(y, Tapered(y, 1, 0.5)));
        // And a short one, whose offset leaves its slightest corner's sides 1e-6 mm apart: the corner is still there.
        Assert.Empty(Assert.IsType<PartValue>(await Last(y, Tapered(y, 0.05, 1))).Warnings);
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
        // Where it closes is said rounded up (FeatureDepth.Past): 0.585 or so, "0.59", where to the nearest it read 0.58, under
        // it; the Distance advised, 0.58, is under it and built.
        Assert.Equal("A taper of 30° over a Distance of 1 mm can't be made: part of the profile closes 0.59 mm along, where each side has moved 0.34 mm.", refused.Message);
        Assert.Equal("Make the taper at most 18.63°, or the Distance at most 0.58 mm.", refused.Try);
    }
}
