using Kerf.Construction;
using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The shapes made of a sketch's curves (docs/kerf-features.md, step 8): Superellipse, Chamfer corners, Hull, Full round and
/// Line to shape. Areas worked by hand, on XY and on a slanted plane; every refusal; the export run and compared.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(6, "Bands and squircles, each made, exported and compared: up to 6 s a case, a minute in all (22 December 2026).")]
public sealed class SketchShapesTests
{
    private static async Task<Value> Last(params Node[] nodes) =>
        (await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken))[nodes[^1].Id];

    // The sketch the last node gives, the exported program's the same.
    private static async Task<SketchValue> Made(params Node[] nodes)
    {
        var last = await Last(nodes);
        var made = last as SketchValue ?? throw new Xunit.Sdk.XunitException($"Not a sketch: {last}");
        var exported = Assert.IsAssignableFrom<Sketch>(ExportTests.Run(CSharpExport.Export(Linked(nodes))));
        Assert.Equal(made.Sketch.Area, exported.Area, 9);
        Assert.Equal(made.Sketch.Faces().Count, exported.Faces().Count);
        return made;
    }

    private static async Task<ErrorValue> Refuses(string code, params Node[] nodes)
    {
        var last = await Last(nodes);
        var error = last as ErrorValue ?? throw new Xunit.Sdk.XunitException($"Not refused: {last}");
        Assert.True(error.Code == code, $"{error.Code}: {error.Message}");
        Assert.False(string.IsNullOrEmpty(error.Try));
        Assert.ThrowsAny<Exception>(() => ExportTests.Run(CSharpExport.Export(Linked(nodes))));
        return error;
    }

    // Drawn on XY, or on XZ moved off the origin and leant over.
    private static Node[] On(string plane, string drawing)
    {
        if (plane == "XY")
        {
            return [Sketch(drawing)];
        }

        var drawn = Sketch(drawing).WithArgument("plane", PlaneOf("XZ", 7));
        return [drawn, Node("op.rotate", ("shape", Ref(drawn)), ("axis", AxisOf("X")), ("angle", Deg(25)))];
    }

    private static Node Of(string operation, Node sketch, params (string, Argument)[] arguments) => Node(operation, [("sketch", Ref(sketch)), .. arguments]);

    private static Node FullRound(Node sketch, string steps, bool hollow = false) =>
        Node("sketch.full-round", ("edge", Select("select.edges", Ref(sketch), steps)), ("hollow", new Literal(new BooleanValue(hollow))));

    public static TheoryData<string> Planes() => new("XY", "tilted");

    // ----- Superellipse

    // Its area: width × height × Γ(1 + 1/n)² / Γ(1 + 2/n).
    [Theory]
    [InlineData(1, 0.5)]
    [InlineData(2, Math.PI / 4)]
    [InlineData(4, 0.9270373386)]
    public async Task A_superellipse_has_its_formulas_area(double order, double share)
    {
        var made = await Made(Node("sketch.superellipse", ("width", Mm(40)), ("height", Mm(20)), ("order", Plain(order))));
        Assert.Equal(800 * share, made.Sketch.Area, 1);
        Assert.Empty(made.Warnings);
        var box = made.Sketch.Bounds().Value;
        Assert.Equal((-20, 20, -10, 10), (Math.Round(box.Minimum.X, 4), Math.Round(box.Maximum.X, 4), Math.Round(box.Minimum.Y, 4), Math.Round(box.Maximum.Y, 4)));
    }

    [Theory]
    [InlineData(1.3)]
    [InlineData(3)]
    [InlineData(8)]
    [InlineData(20)]
    public async Task A_superellipse_that_strays_says_by_how_much(double order)
    {
        foreach (var size in new[] { 1.0, 40, 1000 })
        {
            var made = await Made(Node("sketch.superellipse", ("width", Mm(size)), ("height", Mm(size)), ("order", Plain(order))));
            var (_, off) = SketchShapes.Swelled(size, size, order);
            Assert.Equal(off > SketchShapes.SuperellipseOff, made.Warnings.Any(w => w.Code == SketchShapes.SuperellipseNear));
        }
    }

    // ----- Chamfer corners

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task Every_corner_is_cut_the_same_length_back(string plane)
    {
        var on = On(plane, Sketching.Starters.Rectangle(20, 10));
        var made = await Made([.. on, Of("sketch.chamfer-corners", on[^1], ("length", Mm(2)))]);
        Assert.Equal(200 - (4 * 2), made.Sketch.Area, 6);
        Assert.Equal(8, made.Sketch.Edges().Count);
        Assert.NotNull(made.Frame);
    }

    [Fact]
    public async Task A_chamfer_too_large_and_a_sketch_with_points_are_refused_as_a_rounding_is()
    {
        var rectangle = Sketch(Sketching.Starters.Rectangle(20, 10));
        var chamfer = Assert.IsType<ErrorValue>(await Last(rectangle, Of("sketch.chamfer-corners", rectangle, ("length", Mm(6)))));
        var round = Assert.IsType<ErrorValue>(await Last(rectangle, Of("sketch.round-corners", rectangle, ("radius", Mm(6)))));
        Assert.Equal(round.Input, chamfer.Input);
        Assert.Contains("too large", round.Message, StringComparison.Ordinal);
        Assert.Contains("too large", chamfer.Message, StringComparison.Ordinal);

        var points = Sketch(Sketching.Starters.Rectangle(20, 10) + "\npoint p (1, 1)\nfix p");
        Assert.Equal(((ErrorValue)await Last(points, Of("sketch.round-corners", points, ("radius", Mm(1))))).Code,
                     ((ErrorValue)await Last(points, Of("sketch.chamfer-corners", points, ("length", Mm(1))))).Code);
    }

    [Fact]
    public async Task A_corner_beside_a_spline_isnt_said_to_be_too_large_to_cut()
    {
        var drop = Sketch("spline s (0, 0) (6, 10) (0, 14)\nline a (0, 14) (0, 0)\nfix s\nfix a");
        var refused = await Refuses("fillet.unsupported-edge", drop, Of("sketch.chamfer-corners", drop, ("length", Mm(0.5))));
        Assert.Contains("with a spline or an ellipse beside it", refused.Message, StringComparison.Ordinal);
        Assert.StartsWith("Use Round corners", refused.Try!, StringComparison.Ordinal);
        Assert.InRange((await Made(drop, Of("sketch.round-corners", drop, ("radius", Mm(0.5))))).Sketch.Area, 1, ((SketchValue)await Last(drop)).Sketch.Area);
    }

    [Fact]
    public async Task Where_a_line_runs_smoothly_into_a_curve_there_is_no_corner()
    {
        // A tombstone: a 20 × 10 rectangle with a half disc of radius 10 on top, its two bottom corners alone corners.
        var stone = Sketch("line base (-10, 0) (10, 0)\nline right (10, 0) (10, 10)\narc top (0, 10) (10, 10) (-10, 10)\nline left (-10, 10) (-10, 0)\n" +
                           "coincident base.end right.start\ncoincident right.end top.start\ncoincident top.end left.start\ncoincident left.end base.start\n" +
                           "fix base\nfix right\nfix left\nfix top");
        var whole = 200 + (Math.PI * 50);
        Assert.Equal(whole - 4, (await Made(stone, Of("sketch.chamfer-corners", stone, ("length", Mm(2))))).Sketch.Area, 6);
        Assert.Equal(whole - (2 * (4 - Math.PI)), (await Made(stone, Of("sketch.round-corners", stone, ("radius", Mm(2))))).Sketch.Area, 6);
        var disc = Disc(5);
        await Refuses(SketchShapes.NoCorners, disc, Of("sketch.chamfer-corners", disc, ("length", Mm(2))));
        Assert.Equal(Math.PI * 25, (await Made(disc, Of("sketch.round-corners", disc, ("radius", Mm(2))))).Sketch.Area, 6);
    }

    // ----- Hull

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task A_hull_of_two_discs_is_a_link(string plane)
    {
        // Radius 5 both, 30 apart: the slot round them.
        var on = On(plane, "circle a (0, 0) 5\ncircle b (30, 0) 5\nfix a\nfix b");
        var made = await Made([.. on, Of("sketch.hull", on[^1])]);
        Assert.Equal((Math.PI * 25) + 300, made.Sketch.Area, 2);
        Assert.Single(made.Sketch.Faces());
        Assert.NotNull(made.Frame);
    }

    [Fact]
    public async Task A_hull_goes_round_points_open_lines_and_faces_together()
    {
        // A 10 × 10 square's bottom, as a line, and a peg 10 above its middle: a triangle.
        var peg = Sketch("line a (-5, 0) (5, 0)\npoint p (0, 10)\nfix a\nfix p");
        Assert.Equal(50, (await Made(peg, Of("sketch.hull", peg))).Sketch.Area, 6);
        var pegs = Sketch("point a (0, 0)\npoint b (10, 0)\npoint c (10, 10)\npoint d (0, 10)\npoint e (5, 5)\nfix a\nfix b\nfix c\nfix d\nfix e");
        Assert.Equal(100, (await Made(pegs, Of("sketch.hull", pegs))).Sketch.Area, 6);
        // A notch is spanned and a hole filled.
        var holed = Sketch(Sketching.Starters.Rectangle(20, 10) + "\ncircle hole (0, 0) 2\nfix hole");
        Assert.Equal(200, (await Made(holed, Of("sketch.hull", holed))).Sketch.Area, 6);
    }

    [Fact]
    public async Task A_hull_of_what_lies_in_one_line_or_of_nothing_is_refused()
    {
        var line = Sketch("line a (-5, 0) (5, 0)\nfix a");
        await Refuses(SketchShapes.HullFlat, line, Of("sketch.hull", line));
        var point = Sketch("point a (-5, 0)\nfix a");
        await Refuses(SketchShapes.HullFlat, point, Of("sketch.hull", point));
    }

    // ----- Full round

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task A_bars_end_is_rounded_right_across_or_scooped_out(string plane)
    {
        var on = On(plane, Sketching.Starters.Rectangle(20, 10));
        // One of the two short sides: half a disc of radius 5 in place of the last 5 × 10.
        const string end = ".GroupBy(Axis.X).Last()";
        var round = await Made([.. on, FullRound(on[^1], end)]);
        Assert.Equal(200 - 50 + (Math.PI * 12.5), round.Sketch.Area, 6);
        Assert.NotNull(round.Frame);
    }

    [Fact]
    public async Task Full_round_takes_one_edge_of_a_sketch()
    {
        var bar = Sketch(Sketching.Starters.Rectangle(20, 10));
        await Refuses(SketchShapes.OneEdge, bar, FullRound(bar, ".GroupBy(ShapeKey.Length).First()"));
        var box = Box(10, 10, 10);
        await Refuses("swarf.wrong-argument", box, FullRound(box, ".GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()"));
    }

    [Fact]
    public async Task What_a_full_round_makes_is_on_its_sketchs_plane()
    {
        // Revolved about the sketch's own vertical, which only a sketch whose plane is known has.
        var bar = Sketch("line a (10, 0) (20, 0)\nline b (20, 0) (20, 40)\nline c (20, 40) (10, 40)\nline d (10, 40) (10, 0)\n" +
                         "coincident a.end b.start\ncoincident b.end c.start\ncoincident c.end d.start\ncoincident d.end a.start\nfix a\nfix b\nfix c\nfix d").WithArgument("plane", PlaneOf("XZ"));
        var end = FullRound(bar, ".GroupBy(Axis.Z).Last()");
        var ring = Node("op.revolve", ("sketch", Ref(end)), ("axis", AxisOf("Z")), ("result", Choice("new")));
        var made = (await Last(bar, end, ring) as PartValue ?? throw new Xunit.Sdk.XunitException($"{await Last(bar, end)}; {await Last(bar, end, ring)}")).Part;
        Assert.Equal(made.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(Linked(bar, end, ring)))).Volume, 6);
    }

    // ----- Line to shape

    private static Node Band(Node sketch, double width, string corners = "sharp", string ends = "flat") =>
        Of("sketch.line-to-shape", sketch, ("width", Mm(width)), ("corners", Choice(corners)), ("ends", Choice(ends)));

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task An_open_line_is_a_band_with_its_corners_and_ends_as_asked(string plane)
    {
        // An L, 20 along and 10 up, 2 wide: 30 × 2, plus the corner's outer square millimetre less the overlap inside it.
        var on = On(plane, "line a (0, 0) (20, 0)\nline b (20, 0) (20, 10)\nfix a\nfix b");
        var l = on[^1];
        // Two bands, 40 and 20 in area, share a 1 × 1 square, and the sharp corner adds one outside; a round one a quarter disc.
        Assert.Equal(60, (await Made([.. on, Band(l, 2)])).Sketch.Area, 6);
        Assert.Equal(59 + (Math.PI / 4), (await Made([.. on, Band(l, 2, "round")])).Sketch.Area, 6);
        Assert.Equal(60 + Math.PI, (await Made([.. on, Band(l, 2, "sharp", "round")])).Sketch.Area, 6);
        var both = await Made([.. on, Band(l, 2, "round", "round")]);
        Assert.Equal(59 + (Math.PI / 4) + Math.PI, both.Sketch.Area, 6);
        Assert.Single(both.Sketch.Faces());
        Assert.NotNull(both.Frame);
    }

    [Fact]
    public async Task A_closed_shape_gives_a_band_round_it_and_an_arc_a_bent_one()
    {
        var disc = Disc(10);
        Assert.Equal(Math.PI * ((11 * 11) - (9 * 9)), (await Made(disc, Band(disc, 2))).Sketch.Area, 6);
        var rectangle = Rect(20, 10);
        Assert.Equal((22 * 12) - (18 * 8), (await Made(rectangle, Band(rectangle, 2))).Sketch.Area, 6);
        Assert.Equal((22 * 12) - (18 * 8) - (4 - Math.PI), (await Made(rectangle, Band(rectangle, 2, "round"))).Sketch.Area, 6);
        var arc = Sketch("arc a (0, 0) (10, 0) (0, 10)\nfix a");
        Assert.Equal(Math.PI * ((11 * 11) - (9 * 9)) / 4, (await Made(arc, Band(arc, 2))).Sketch.Area, 6);
    }

    [Fact]
    public async Task Lines_that_cross_or_meet_three_at_a_point_are_all_there()
    {
        var cross = Sketch("line a (-10, 0) (10, 0)\nline b (0, -10) (0, 10)\nfix a\nfix b");
        Assert.Equal(76, (await Made(cross, Band(cross, 2))).Sketch.Area, 6);
        var tee = Sketch("line a (-10, 0) (0, 0)\nline b (0, 0) (10, 0)\nline c (0, 0) (0, 10)\nfix a\nfix b\nfix c");
        Assert.Equal(40 + 18, (await Made(tee, Band(tee, 2))).Sketch.Area, 6);
    }

    // Arcs r 1 from 0 to an angle, and what a band of any width along it covers, worked by hand: the pen's outer half sweeps a
    // sector, and where the width is more than the arc's own across, its inner half the opposite one, over what they share.
    private static double Swept(double angle, double width)
    {
        var (outer, inner) = (1 + (width / 2), 1 - (width / 2));
        return inner >= 0
            ? ((outer * outer) - (inner * inner)) * angle / 2
            : (outer * outer * angle / 2) + (inner * inner * Math.Min(angle, (2 * Math.PI) - angle) / 2);
    }

    [Theory]
    [InlineData(1, 4, 9 * Math.PI)]
    [InlineData(3, 8, 49 * Math.PI)]
    [InlineData(0.5, 2, 2.25 * Math.PI)]
    [InlineData(1, 2, 4 * Math.PI)]
    [InlineData(10, 2, 40 * Math.PI)]
    [InlineData(0.01, 0.05, 0.035 * 0.035 * Math.PI)]
    [InlineData(500, 1200, 1100.0 * 1100 * Math.PI)]
    public async Task A_circle_tighter_than_half_the_width_is_a_disc_of_the_right_size(double radius, double width, double area)
    {
        var disc = Disc(radius);
        foreach (var corners in new[] { "sharp", "round" })
        {
            foreach (var ends in new[] { "flat", "round" })
            {
                var made = await Made(disc, Band(disc, width, corners, ends));
                Assert.Equal(1, made.Sketch.Area / area, 9);
                Assert.Single(made.Sketch.Faces());
            }
        }
    }

    [Theory]
    [InlineData(40)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(250)]
    [InlineData(340)]
    public async Task An_arc_tighter_than_half_the_width_covers_what_the_pen_does(double degrees)
    {
        var angle = degrees * Math.PI / 180;
        var arc = Sketch(FormattableString.Invariant($"arc a (0, 0) (1, 0) ({Math.Cos(angle):R}, {Math.Sin(angle):R})\nfix a"));
        foreach (var width in new[] { 1.0, 2, 4, 7 })
        {
            var made = await Made(arc, Band(arc, width));
            Assert.Equal(Swept(angle, width), made.Sketch.Area, 6);
            // Less than half round, and cut square at both ends, its two sides meet at a point alone: right, and said.
            var pinched = width > 2 && degrees < 180;
            Assert.Equal(pinched, made.Warnings.Any(w => w.Code == SketchShapes.Pinched));
            Assert.Equal(pinched ? 2 : 1, made.Sketch.Faces().Count);
            var round = await Made(arc, Band(arc, width, "round", "round"));
            Assert.Empty(round.Warnings);
            Assert.Equal(1, round.Sketch.Area / Within(arc, width / 2), 2);
        }
    }

    [Theory]
    [InlineData(300)]
    [InlineData(340)]
    [InlineData(355)]
    public async Task Round_ends_that_reach_over_each_other_are_joined_into_one_band(double degrees)
    {
        // Kerf leaves some of these as faces lying against each other, not joined (Kerf 0.12.1): the right area, but not one shape.
        var (angle, across) = (degrees * Math.PI / 180, Math.Sin((360 - degrees) * Math.PI / 360));
        var arc = Sketch(FormattableString.Invariant($"arc a (0, 0) (1, 0) ({Math.Cos(angle):R}, {Math.Sin(angle):R})\nfix a"));
        foreach (var half in new[] { 0.25, 0.5, 0.75 })
        {
            var made = await Made(arc, Band(arc, 2 * half, "round", "round"));
            var u = Math.Min(across, half);
            var over = 2 * ((u * Math.Sqrt((half * half) - (u * u))) + (half * half * Math.Asin(u / half)));
            Assert.Equal((2 * half * angle) + over, made.Sketch.Area, 6);
            Assert.Single(made.Sketch.Faces());
            Assert.Empty(made.Warnings);
        }
    }

    // Straight at the rules, of edges as an import may give them.
    private static Sketch Straight(double width, bool round, params Edge[] edges)
    {
        var (made, warnings) = SketchShapes.Band(new Sketch(edges.Select(e => (Shape)e)), Frame3D.XY, width, round, round);
        Assert.Empty(warnings);
        return made;
    }

    private static Edge Arc(double radius, double from, double sweep) =>
        ShapeFactory.Arc(new Circle3D(Frame3D.At(new Point3D(0, 0, 0), new Vector3D(1, 0, 0), new Vector3D(0, 0, 1)), radius), Angle.FromRadians(from), Angle.FromRadians(from + sweep)).Value;

    private static Edge Straight(double x, double y, double u, double v) => ShapeFactory.Line(new Point3D(x, y, 0), new Point3D(u, v, 0)).Value;

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(200)]
    public void Round_ends_close_a_gap_of_a_micron_or_so_and_square_ones_leave_it(double radius)
    {
        foreach (var gap in new[] { 0.0005, 0.001, 0.01, 0.03 })
        {
            foreach (var half in new[] { radius / 4, radius * 0.75 })
            {
                var sweep = (2 * Math.PI) - (gap / radius);
                var u = radius * Math.Sin(gap / radius / 2);
                var tube = 2 * half * radius * sweep;
                // The gap itself is 2 × half × gap: to a thousandth of that, and to Kerf's own measuring.
                var close = (2 * half * gap * 1e-3) + (tube * 1e-10);
                var ring = Straight(2 * half, true, Arc(radius, 0.3, sweep));
                Assert.InRange(ring.Area - tube - (2 * ((u * Math.Sqrt((half * half) - (u * u))) + (half * half * Math.Asin(u / half)))), -close, close);
                Assert.Single(Assert.Single(ring.Faces()).Wires(), w => w.Length < 2 * Math.PI * radius); // a hole: a ring, not a C
                var open = Straight(2 * half, false, Arc(radius, 0.3, sweep));
                Assert.InRange(open.Area - tube, -close, close);
                Assert.Single(Assert.Single(open.Faces()).Wires());
            }
        }
    }

    [Fact]
    public async Task The_ring_a_hair_from_closed_is_a_ring_from_the_node_and_when_extruded()
    {
        // 0.001 mm apart at 10 mm from the middle: 100π, where the slit left out 0.005.
        var angle = (2 * Math.PI) - 0.0001;
        var arc = Sketch(FormattableString.Invariant($"arc a (0, 0) (10, 0) ({10 * Math.Cos(angle):R}, {10 * Math.Sin(angle):R})\nfix a"));
        var band = Band(arc, 5, "round", "round");
        Assert.Equal(100 * Math.PI, (await Made(arc, band)).Sketch.Area, 1e-6);
        var solid = Assert.IsType<PartValue>(await Last(arc, band, Solid(band))).Part;
        Assert.Equal(300 * Math.PI, solid.Volume, 1e-5);
        Assert.Equal(2, Assert.Single(solid.Faces(), f => f.NormalAt() is { Z: > 0.9 }).Wires().Count);
    }

    [Theory]
    [InlineData(36, 12)]
    [InlineData(72, 12)]
    [InlineData(144, 12)]
    [InlineData(1000, 12)]
    [InlineData(100, 0.4)]
    public void Many_short_lines_are_a_band_in_seconds_however_wide_the_pen(int sides, double width)
    {
        // A regular polygon of radius 5: grown by half the width with sharp corners, less what is left inside, if anything is.
        Point3D At(int i) => new(5 * Math.Cos(2 * Math.PI * (i % sides) / sides), 5 * Math.Sin(2 * Math.PI * (i % sides) / sides), 0);
        var edges = Enumerable.Range(0, sides).Select(i => ShapeFactory.Line(At(i), At(i + 1)).Value).ToArray();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var made = Straight(width, false, edges);
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 20);
        double Area(double inradius) => sides * inradius * inradius * Math.Tan(Math.PI / sides);
        var middle = 5 * Math.Cos(Math.PI / sides);
        // The far side of a pen wider than the shape reaches back over the middle, but never past the outside.
        Assert.Equal(1, made.Area / (Area(middle + (width / 2)) - Area(Math.Max(0, middle - (width / 2)))), 9);
        Assert.Single(made.Faces());
    }

    [Fact]
    public void More_lines_than_can_be_worked_out_in_seconds_are_refused()
    {
        var edges = Enumerable.Range(0, 2001).Select(i => Straight(i, 0, i + 1, i % 2)).ToArray();
        var refused = Assert.Throws<Refused>(() => Straight(1, false, edges));
        Assert.Equal(SketchShapes.TooMany, refused.Code);
        Assert.NotEmpty(refused.Try);
    }

    [Fact]
    public void Random_chains_of_lines_and_arcs_cover_what_the_pen_does_and_no_more()
    {
        // Each point of a grid is in the band just where it is square across from some point of a line or an arc by half the width or
        // less, or within that of any point of them, with round corners and ends.
        for (var seed = 0; seed < 40; seed++)
        {
            var random = new Random(seed);
            var (x, y, way, edges) = (0.0, 0.0, random.NextDouble() * 6, new List<Edge>());
            for (var i = 0; i < 6; i++)
            {
                way += random.Next(3) == 0 ? 0 : (random.NextDouble() - 0.5) * 5;
                if (random.Next(2) == 0)
                {
                    var length = 0.3 + (random.NextDouble() * 8);
                    var (u, v) = (x + (length * Math.Cos(way)), y + (length * Math.Sin(way)));
                    edges.Add(Straight(x, y, u, v));
                    (x, y) = (u, v);
                    continue;
                }

                var (radius, sweep) = (0.2 + (random.NextDouble() * 4), 0.2 + (random.NextDouble() * 5.5));
                var (cx, cy) = (x - (radius * Math.Sin(way)), y + (radius * Math.Cos(way)));
                var at = Frame3D.At(new Point3D(cx, cy, 0), new Vector3D(1, 0, 0), new Vector3D(0, 0, 1));
                edges.Add(ShapeFactory.Arc(new Circle3D(at, radius), Angle.FromRadians(way - (Math.PI / 2)), Angle.FromRadians(way - (Math.PI / 2) + sweep)).Value);
                way += sweep;
                (x, y) = (cx + (radius * Math.Sin(way)), cy - (radius * Math.Cos(way)));
            }

            var half = 0.1 + (random.NextDouble() * 2);
            var made = Straight(2 * half, true, [.. edges]);
            var faces = made.Faces().ToList();
            var points = edges.SelectMany(e => Enumerable.Range(0, 1201).Select(i => e.PositionAt(i / 1200.0))).ToArray();
            for (var i = 0; i < 400; i++)
            {
                var near = points[random.Next(points.Length)];
                var p = new Point3D(near.X + ((random.NextDouble() - 0.5) * 5 * half), near.Y + ((random.NextDouble() - 0.5) * 5 * half), 0);
                var far = points.Min(q => q.DistanceTo(p));
                if (Math.Abs(far - half) > 0.01)
                {
                    Assert.True(faces.Count(f => f.IsInside(p, 1e-7)) == (far < half ? 1 : 0), $"chain {seed}, at {p}, {far} from it with half the width {half}");
                }
            }
        }
    }

    [Fact]
    public async Task The_width_advised_is_that_of_the_tightest_bend_of_all()
    {
        for (var seed = 0; seed < 25; seed++)
        {
            // A spline and an ellipse's arc apart from one another, in either order: whichever bends tighter.
            var random = new Random(seed);
            var points = Enumerable.Range(0, 4).Select(i => $"({i * 6}, {random.Next(-60, 60) / 10.0})");
            var spline = ((SketchValue)(await new Evaluator().Evaluate(Linked(Sketch($"spline s {string.Join(" ", points)}\nfix s")), TestContext.Current.CancellationToken)).Values.First(v => v is SketchValue)).Sketch.Edges();
            var (wide, high) = (2 + (random.NextDouble() * 5), 1 + (random.NextDouble() * 5));
            var frame = Frame3D.At(new Point3D(0, 30, 0), wide > high ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0), new Vector3D(0, 0, 1));
            var ellipse = ShapeFactory.Arc(new Ellipse3D(frame, Math.Max(wide, high), Math.Min(wide, high)), Angle.FromDegrees(-20), Angle.FromDegrees(160)).Value;
            var sketch = new Sketch((seed % 2 == 0 ? spline.Append(ellipse) : spline.Prepend(ellipse)).Select(e => (Shape)e));
            var refused = Assert.Throws<Refused>(() => SketchShapes.Band(sketch, Frame3D.XY, 500, false, false));
            Assert.Equal(SketchShapes.TooTight, refused.Code);
            var advised = double.Parse(System.Text.RegularExpressions.Regex.Match(refused.Try, @"width ([\d.]+) mm").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(SketchShapes.Band(sketch, Frame3D.XY, advised, false, false).Sketch.Area > 0);
            Assert.Throws<Refused>(() => SketchShapes.Band(sketch, Frame3D.XY, advised * 1.01, false, false));
        }

        // A bend no pen worth having goes round: no width is advised, only another way.
        var needle = new Sketch(ShapeFactory.Arc(new Ellipse3D(Frame3D.XY, 10, 0.2), Angle.FromDegrees(-60), Angle.FromDegrees(60)).Value);
        Assert.StartsWith("Draw that bend with arcs", Assert.Throws<Refused>(() => SketchShapes.Band(needle, Frame3D.XY, 1, false, false)).Try, StringComparison.Ordinal);
    }

    [Fact]
    public void A_corner_inside_a_spline_is_a_corner()
    {
        // As a drawing may give an outline: one spline of straight pieces, (0, 0) to (10, 0) to (10, 10).
        var bent = new BSplineCurve3D(new Point3D[] { new(0, 0, 0), new(10, 0, 0), new(10, 10, 0) }, new double[] { 0, 1, 2 }, new[] { 2, 1, 2 }, 1, false, default);
        var edge = ShapeFactory.FromCurve(bent).Value;
        Assert.Equal(40, Straight(2, false, edge).Area, 6);
        Assert.Equal(39 + (Math.PI / 4) + Math.PI, Straight(2, true, edge).Area, 6);
    }

    [Theory]
    [InlineData("sharp", "flat")]
    [InlineData("round", "round")]
    public async Task The_outline_of_text_is_one_band_round_each_letters_every_line(string corners, string ends)
    {
        // Its curves meet nearly in line, but not quite (half a degree out in the S), where Kerf's own joins leave gaps: each letter's band
        // is one face with nothing to warn of, and what is in it is its outline's length by the width, but for the corners.
        var text = Node("sketch.text", ("text", new Literal(new TextValue("Sa"))), ("size", Mm(20)));
        var made = await Made(text, Band(text, 0.4, corners, ends));
        Assert.Equal(3, made.Sketch.Faces().Count); // the a has an outline inside as well
        Assert.InRange(made.Sketch.Area, 57.5, 58.1);
        Assert.Empty(made.Warnings);
    }

    // The area within a distance of what is drawn, by counting a fine grid: all that a round pen covers.
    private static double Within(Node drawn, double far)
    {
        var sketch = ((SketchValue)new Evaluator().Evaluate(Linked(drawn), default).GetAwaiter().GetResult()[drawn.Id]).Sketch;
        var lines = sketch.Edges().SelectMany(e =>
        {
            var ps = Enumerable.Range(0, 97).Select(i => e.PositionAt(i / 96.0)).ToArray();
            return ps.Zip(ps.Skip(1));
        }).ToArray();
        var box = sketch.Bounds().Value;
        var (x0, y0) = (box.Minimum.X - far, box.Minimum.Y - far);
        var step = Math.Max(box.Maximum.X + far - x0, box.Maximum.Y + far - y0) / 500;
        var hits = 0;
        for (var i = 0; i <= 500; i++)
        {
            for (var j = 0; j <= 500; j++)
            {
                var (x, y) = (x0 + ((i + 0.5) * step), y0 + ((j + 0.5) * step));
                hits += lines.Any(l =>
                {
                    var (dx, dy) = (l.Second.X - l.First.X, l.Second.Y - l.First.Y);
                    var t = Math.Clamp((((x - l.First.X) * dx) + ((y - l.First.Y) * dy)) / ((dx * dx) + (dy * dy)), 0, 1);
                    var (ex, ey) = (x - l.First.X - (t * dx), y - l.First.Y - (t * dy));
                    return (ex * ex) + (ey * ey) <= far * far;
                }) ? 1 : 0;
            }
        }

        return hits * step * step;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    public async Task A_slot_and_a_rounded_rectangle_with_tight_corners_are_bands_all_round(double width)
    {
        // Sides 10 apart and rounded by 1: grown by half the width outside, and shrunk inside to square corners once the
        // width is past the rounding.
        var half = width / 2;
        static double Rounded(double x, double y, double r) => x <= 0 || y <= 0 ? 0 : (x * y) - ((4 - Math.PI) * r * r);
        var slot = Sketch(Sketching.Starters.Slot(10, 1));
        var box = Sketch(Sketching.Starters.RoundedRectangle(20, 10, 1));
        foreach (var corners in new[] { "sharp", "round" })
        {
            var made = await Made(slot, Band(slot, width, corners));
            var inside = half < 1 ? (20 * (1 - half)) + (Math.PI * (1 - half) * (1 - half)) : 0;
            Assert.Equal((20 * (1 + half)) + (Math.PI * (1 + half) * (1 + half)) - inside, made.Sketch.Area, 6);
            var round = await Made(box, Band(box, width, corners));
            Assert.Equal(Rounded(20 + width, 10 + width, 1 + half) - Rounded(20 - width, 10 - width, Math.Max(0, 1 - half)), round.Sketch.Area, 6);
            Assert.Empty(made.Warnings);
            Assert.Empty(round.Warnings);
        }
    }

    [Fact]
    public async Task A_spline_is_a_band_until_it_bends_tighter_than_half_the_width_and_then_the_width_advised_works()
    {
        var spline = Sketch("spline s (0, 0) (10, 8) (11, 8) (20, 0)\nfix s");
        var length = ((SketchValue)await Last(spline)).Sketch.Edges().Sum(e => e.Length);
        Assert.Equal(1, (await Made(spline, Band(spline, 0.5))).Sketch.Area / (length * 0.5), 3);
        foreach (var (corners, ends) in new[] { ("sharp", "flat"), ("round", "round") })
        {
            var refused = await Refuses(SketchShapes.TooTight, spline, Band(spline, 40, corners, ends));
            Assert.Equal("sketch", refused.Input);
            var advised = double.Parse(System.Text.RegularExpressions.Regex.Match(refused.Try!, @"width ([\d.]+) mm").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            Assert.InRange(advised, 0.5, 39.999);
            Assert.True((await Made(spline, Band(spline, advised, corners, ends))).Sketch.Area > 0);
        }

        // One that crosses itself is there once where it does.
        var loop = Sketch("spline s (0, 0) (20, 10) (10, 20) (0, 10) (20, 0)\nfix s");
        var round = await Made(loop, Band(loop, 2, "round", "round"));
        Assert.Equal(1, round.Sketch.Area / Within(loop, 1), 2);
    }

    [Theory]
    [InlineData("(0, 0) (5, 5) (10, -5) (15, 5) (20, 0)", 1, "flat")]
    [InlineData("(0, 0) (5, 5) (10, -5) (15, 5) (20, 0)", 1, "round")]
    [InlineData("(0, 0) (10, 2) (20, 1) (30, 0)", 2, "flat")]
    [InlineData("(0, 0) (10, 2) (20, 1) (30, 0)", 2, "round")]
    public async Task A_splines_band_is_offset_and_tapered_as_any_other_shape(string through, double width, string ends)
    {
        // Kerf gives up on a spline with the least kink in it, a hundredth of a billionth of a radian.
        var spline = Sketch($"spline s {through}\nfix s");
        var band = Band(spline, width, "round", ends);
        var length = ((SketchValue)await Last(spline)).Sketch.Edges().Sum(e => e.Length);
        // The band grown by so much all round: a square end stays square under a taper, and has its corners rounded by an offset.
        double Grown(double by) => ends == "round" ? (length * (width + (2 * by))) + (Math.PI * ((width / 2) + by) * ((width / 2) + by)) : (length + (2 * by)) * (width + (2 * by));
        foreach (var by in new[] { 0.1, 0.3 })
        {
            Assert.Equal(1, (await Made(spline, band, Node("op.offset", ("shape", Ref(band)), ("distance", Mm(by))))).Sketch.Area / (Grown(by) - (ends == "round" ? 0 : (4 - Math.PI) * by * by)), 5);
        }

        foreach (var degrees in new[] { 1.0, 3, -3 })
        {
            var solid = Node("op.extrude", ("profile", Ref(band)), ("distance", Mm(3)), ("taper", Deg(degrees)), ("result", Choice("new")));
            var by = -3 * Math.Tan(degrees * Math.PI / 180);
            Assert.Equal(1, Assert.IsType<PartValue>(await Last(spline, band, solid)).Part.Volume / ((Grown(0) + (4 * Grown(by / 2)) + Grown(by)) / 2), 4);
        }
    }

    [Theory]
    [InlineData("sharp", "flat")]
    [InlineData("round", "round")]
    public async Task Parts_that_only_touch_are_joined_at_that_point_and_a_hole_there_stays_a_hole(string corners, string ends)
    {
        // A ring from 2 to 4 out, and a line's band whose side runs past at y = 4: alone, two shapes that touch at (0, 4).
        var ring = "circle c (0, 0) 3\nfix c";
        var past = Sketch($"line a (-10, 5) (10, 5)\nfix a\n{ring}");
        var round = ends == "round" ? Math.PI : 0;
        var apart = await Made(past, Band(past, 2, corners, ends));
        Assert.Equal((12 * Math.PI) + 40 + round, apart.Sketch.Area, 6);
        Assert.Equal(2, apart.Sketch.Faces().Count);

        // Joined round by the left, what lies between is a hole that comes to a point on the outline.
        var joined = Sketch($"line a (10, 5) (-10, 5)\nline b (-10, 5) (-10, 0)\nline d (-10, 0) (-3, 0)\nfix a\nfix b\nfix d\n{ring}");
        var band = Band(joined, 2, corners, ends);
        var made = await Made(joined, band);
        var over = Math.Sqrt(15) + (16 * Math.Asin(0.25)) - 6; // of the line across the ring's own width
        var area = (12 * Math.PI) + 64 - over + (ends == "round" ? (Math.PI / 2) - (2 * (1 - (Math.PI / 4))) : 0);
        Assert.Equal(area, made.Sketch.Area, 6);
        Assert.Equal(3, Assert.Single(made.Sketch.Faces()).Wires().Count);
        Assert.Equal(3 * area, Assert.IsType<PartValue>(await Last(joined, band, Solid(band))).Part.Volume, 5);
    }

    [Fact]
    public void Rings_a_hair_from_touching_far_from_the_origin_keep_both_their_areas()
    {
        Edge Ring(double radius) => ShapeFactory.Circle(new Circle3D(Frame3D.At(new Point3D(10000, -10000, 0), new Vector3D(1, 0, 0), new Vector3D(0, 0, 1)), radius)).Value;
        foreach (var inner in new[] { 4, 4 - 1e-9, 4 - 1e-8, 4 - 1e-7 })
        {
            Assert.Equal(18 * Math.PI, Straight(1, false, Ring(5), Ring(inner)).Area, 1e-5);
        }
    }

    [Theory]
    [InlineData(200)]
    [InlineData(400)]
    public void A_very_wide_band_of_a_spline_has_its_round_ends(double width)
    {
        for (var seed = 0; seed < 20; seed++)
        {
            var random = new Random(seed);
            var poles = Enumerable.Range(0, 6).Select(i => new Point3D(width * 6 * i, width * 6 * random.NextDouble(), 0)).ToArray();
            var spline = ShapeFactory.FromCurve(new BSplineCurve3D(poles, new double[] { 0, 1, 2, 3 }, new[] { 4, 1, 1, 4 }, 3, false, default)).Value;
            Assert.Equal(1, Straight(width, true, spline).Area / ((spline.Length * width) + (Math.PI * width * width / 4)), 6);
        }
    }

    [Fact]
    public void Lines_that_cross_too_often_to_be_made_in_seconds_are_refused_in_seconds()
    {
        foreach (var lines in new[] { 144, 600, 2000 })
        {
            var random = new Random(5);
            Edge[] edges = [.. Enumerable.Range(0, lines).Select(_ => (A: random.NextDouble() * 2 * Math.PI, B: random.NextDouble() * 2 * Math.PI))
                .Select(l => Straight(50 * Math.Cos(l.A), 50 * Math.Sin(l.A), 50 * Math.Cos(l.B), 50 * Math.Sin(l.B)))];
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var refused = Assert.Throws<Refused>(() => Straight(0.01, false, edges));
            Assert.InRange(clock.Elapsed.TotalSeconds, 0, 20);
            Assert.Equal(SketchShapes.TooMany, refused.Code);
            Assert.Contains("cross", refused.Said, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(179)]
    [InlineData(90)]
    [InlineData(30)]
    [InlineData(10)]
    [InlineData(2)]
    public async Task A_sharp_corner_runs_on_until_its_sides_meet_and_says_so_where_that_is_far(double degrees)
    {
        var angle = degrees * Math.PI / 180;
        var vee = Sketch(FormattableString.Invariant($"line a (200, 0) (0, 0)\nline b (0, 0) ({200 * Math.Cos(angle):R}, {200 * Math.Sin(angle):R})\nfix a\nfix b"));
        // Two bands 200 × 2 whose shared part inside the corner is the same as what the sharp corner adds outside it.
        var made = await Made(vee, Band(vee, 2));
        Assert.Equal(800, made.Sketch.Area, 5);
        Assert.Equal(degrees < 28, made.Warnings.Any(w => w.Code == SketchShapes.SharpLong));
        Assert.Empty((await Made(vee, Band(vee, 2, "round"))).Warnings);
    }

    [Fact]
    public async Task A_line_that_doubles_back_has_no_sharp_corner_and_has_a_round_one()
    {
        var back = Sketch("line a (20, 0) (0, 0)\nline b (0, 0) (20, 0.1)\nfix a\nfix b");
        Assert.Contains("Round corners", (await Refuses(SketchShapes.SharpForever, back, Band(back, 2))).Try, StringComparison.Ordinal);
        Assert.Single((await Made(back, Band(back, 2, "round"))).Sketch.Faces());
    }

    // ----- In a group, in a loop, turned off

    public static TheoryData<string> Shapes() => new("superellipse", "chamfer-corners", "hull", "full-round", "line-to-shape", "section", "project", "text-on-path");

    private static Node Solid(Node sketch) => Node("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(3)), ("result", Choice("new")));

    private static Node[] Shape(string kind, Node on) => kind switch
    {
        "superellipse" => [Node("sketch.superellipse", ("width", Mm(8)), ("height", Mm(6)))],
        "full-round" => [FullRound(on, ".GroupBy(Axis.X).Last()")],
        "chamfer-corners" => [Of("sketch.chamfer-corners", on, ("length", Mm(1)))],
        "line-to-shape" => [Band(on, 1)],
        "section" => Solid(on) is var solid ? [solid, Node("sketch.section", ("shape", Ref(solid)), ("plane", PlaneOf("XY", 1)))] : [],
        "project" => Solid(on) is var solid ? [solid, Node("sketch.project", ("of", Choice("shape")), ("shape", Ref(solid)), ("plane", PlaneOf("XY")), ("gives", Choice("filled")))] : [],
        "text-on-path" => [Node("sketch.text", ("text", new Literal(new TextValue("ij%"))), ("size", Mm(2)), ("lies", Choice("path")), ("path", Ref(on)))],
        _ => [Of("sketch." + kind, on)],
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public async Task Each_works_in_a_group_and_in_a_loop_and_turned_off_makes_nothing(string kind)
    {
        var bar = Rect(8, 6);
        var alone = (await Made([bar, .. Shape(kind, bar)])).Sketch.Area;

        // A group's shape is its last node's.
        var inside = Rect(8, 6);
        var group = Node("value.group").WithBlocks(Block.Of("nodes", [inside, .. Shape(kind, inside)]));
        var solid = Node("op.extrude", ("profile", Ref(group)), ("distance", Mm(2)), ("result", Choice("new")));
        var graph = Linked(group, solid);
        var made = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[solid.Id];
        Assert.Equal(alone * 2, (made as PartValue ?? throw new Xunit.Sdk.XunitException($"{made}")).Part.Volume, 6);
        Assert.Equal(alone * 2, Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph))).Volume, 6);

        // Three of them, cut from a plate a pass at a time.
        var plate = Node("part.box", ("length", Mm(60)), ("width", Mm(20)), ("height", Mm(5)));
        var loop = Node("flow.repeat", ("count", Plain(3)));
        var step = Calc(new LoopVariable(loop.Id), "×", Mm(16));
        var x = Calc(Ref(step), "−", Mm(16));
        var by = Node("value.vector", ("x", Ref(x)));
        var drawn = Rect(8, 6);
        var shape = Shape(kind, drawn);
        var pin = Node("op.extrude", ("profile", Ref(shape[^1])), ("distance", Mm(20)), ("result", Choice("new")));
        var placed = Node("op.move", ("shape", Ref(pin)), ("by", Ref(by)));
        var lowered = Node("op.move", ("shape", Ref(placed)), ("by", Vector(0, 0, -10)));
        graph = Linked(plate, loop.WithBlocks(Block.Of("body", [step, x, by, drawn, .. shape, pin, placed, lowered, Node("op.cut", ("tool", Ref(lowered)), ("target", Ref(loop)))])));
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.Equal(6000 - (3 * 5 * alone), (results[loop.Id] as PartValue ?? throw new Xunit.Sdk.XunitException($"{results[loop.Id]}")).Part.Volume, 5);

        // Saved and opened again, the same.
        results = await new Evaluator().Evaluate(Files.GraphFile.Read(Files.GraphFile.Write(graph)), TestContext.Current.CancellationToken);
        Assert.Equal(6000 - (3 * 5 * alone), Assert.IsType<PartValue>(results[loop.Id]).Part.Volume, 5);

        // Turned off, nothing stands on it.
        var off = Shape(kind, bar)[^1] with { Suppressed = true };
        var on = Node("op.extrude", ("profile", Ref(off)), ("distance", Mm(2)), ("result", Choice("new")));
        Assert.IsNotType<SketchValue>(await Last(bar, off));
        Assert.True(await Last(bar, off, on) is not PartValue p || p.Part.Volume > 0, "a node turned off made an empty solid");
    }

    [Fact]
    public async Task Points_alone_have_nothing_to_give_a_width()
    {
        var point = Sketch("point a (-5, 0)\nfix a");
        await Refuses(SketchShapes.NothingDrawn, point, Band(point, 2));
    }
}
