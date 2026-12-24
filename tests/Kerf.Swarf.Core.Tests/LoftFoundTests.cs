using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a loft says it did, and the lines that join its sections (step 12d of docs/kerf-features.md): each figure held to a
/// measure of the solid itself made here, never to Kerf's report, and each line to the solid's own edges.
/// </summary>
public sealed class LoftFoundTests
{
    private static readonly ModelLoftOptions Smooth = new(), Straight = new() { Interpolation = LoftInterpolation.Straight };

    private static Sketch Poly(double z, params (double X, double Y)[] at) => Operations(at.Select((a, n) =>
        (IShape)new Line(new Point3D(a.X, a.Y, z), new Point3D(at[(n + 1) % at.Length].X, at[(n + 1) % at.Length].Y, z))));

    private static Sketch Operations(IEnumerable<IShape> curves) => Kerf.Modeling.Operations.FindRegions(curves).Value;

    private static Sketch Square(double z, double side, double turned = 0, double x = 0, double y = 0) => Poly(z, [.. new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }.Select(c =>
    {
        var (sin, cos) = Math.SinCos(turned * Math.PI / 180);
        var (a, b) = (c.Item1 * side / 2, c.Item2 * side / 2);
        return (x + a * cos - b * sin, y + a * sin + b * cos);
    })]);

    private static Sketch Disc(double z, double radius) => Operations(new Circle(radius).Moved(Placement.Translation(new Vector3D(0, 0, z))).Edges().Select(e => (IShape)e));

    private static Sketch Ngon(double z, double radius, int corners) =>
        Poly(z, [.. Enumerable.Range(0, corners).Select(k => (radius * Math.Cos(2 * Math.PI * k / corners), radius * Math.Sin(2 * Math.PI * k / corners)))]);

    private static Shape Tip(double z) => Kerf.Construction.ShapeFactory.VertexAt(new Point3D(0, 0, z));

    private static (LoftFound Found, Part Part) Made(ModelLoftOptions options, params IShape[] sections)
    {
        var lofted = Kerf.Modeling.Operations.Loft(sections, options).Value;
        return (new LoftFound(lofted.Part, lofted.Report, [.. sections.Select(s => s is Sketch k ? (Shape)k.Shape : (Shape)s)], options), lofted.Part);
    }

    private static string Said(LoftFound found, string name) => found.Figures.Single(f => f.Name == name).Text(Settings.Default);

    private static double Number(LoftFound found, string name, int at = 0) => found.Figures.Single(f => f.Name == name).Numbers[at].Number;

    private static IEnumerable<Point3D> On(Part part, int fine = 100) => part.Faces().SelectMany(f =>
        Enumerable.Range(0, (fine + 1) * (fine + 1)).Select(k => f.PositionAt((double)(k % (fine + 1)) / fine, (double)(k / (fine + 1)) / fine)));

    // ----- Bulge

    [Fact]
    public void The_bulge_is_how_far_the_solid_goes_past_the_sections_it_is_between()
    {
        var (found, part) = Made(Smooth, Disc(0, 10), Disc(5, 20), Disc(40, 20), Disc(45, 10));
        var past = On(part).Max(p => Math.Sqrt(p.X * p.X + p.Y * p.Y)) - 20;
        Assert.InRange(past, 5.9, 6);
        Assert.Equal(past, Number(found, "Bulge"), 0.01);
        Assert.Contains("between sections 2 and 3", Said(found, "Bulge"), StringComparison.Ordinal);

        // A waist that dips inside its sections strays as much.
        (found, part) = Made(Smooth, Disc(0, 14), Disc(20, 10), Disc(40, 10), Disc(60, 14));
        var inside = 10 - On(part).Where(p => p.Z is > 1 and < 59 && p.X * p.X + p.Y * p.Y > 25).Min(p => Math.Sqrt(p.X * p.X + p.Y * p.Y));
        Assert.Equal(inside, Number(found, "Bulge"), 0.01);
    }

    [Fact]
    public void The_bulge_is_the_same_wherever_the_loft_starts_round_and_whatever_its_shape()
    {
        // Every section the same shape, so all of it goes past by one figure; Kerf's, along axes that turn with where the loft starts, is less for the L.
        foreach (var shape in new (double X, double Y)[][] { [(0, 0), (30, 0), (30, 5), (5, 5), (5, 30), (0, 30)], [(0, 0), (30, 0), (0, 15)], [(0, 0), (100, 0), (100, 5), (0, 5)] })
        {
            Sketch At(double z, double y) => Poly(z, [.. shape.Select(p => (p.X, p.Y + y))]);
            var (found, part) = Made(Smooth, At(0, 0), At(5, 10), At(40, 10), At(45, 0));
            Assert.Equal(On(part).Max(p => p.Y) - 10 - shape.Max(p => p.Y), Number(found, "Bulge"), 0.01);
        }
    }

    [Fact]
    public void A_loft_that_keeps_between_its_sections_says_so_and_a_straight_one_has_no_bulge_to_say()
    {
        Assert.Equal("none past its sections", Said(Made(new() { Interpolation = LoftInterpolation.NoOvershoot }, Disc(0, 10), Disc(5, 20), Disc(40, 20), Disc(45, 10)).Found, "Bulge"));
        Assert.Equal("none past its sections", Said(Made(Smooth, Square(0, 20), Square(20, 30)).Found, "Bulge"));
        Assert.DoesNotContain(Made(Straight, Square(0, 20), Square(20, 30)).Found.Figures, f => f.Name == "Bulge");
    }

    [Fact]
    public void A_holes_bulge_counts_and_where_it_cant_be_measured_it_says_why()
    {
        Sketch Holed(double z, double r) => Square(z, 60) - Disc(z, r);
        var (found, part) = Made(Smooth, Holed(0, 10), Holed(20, 14), Holed(40, 14), Holed(60, 10));
        Assert.Equal(On(part).Where(p => p.Z is > 21 and < 39).Select(p => Math.Sqrt(p.X * p.X + p.Y * p.Y)).Where(r => r < 25).Max() - 14, Number(found, "Bulge"), 0.01);

        var lying = new Frame3D(new Point3D(40, 0, 40), new Direction3D(1, 0, 0), new Direction3D(0, 1, 0)) * Square(0, 20);
        Assert.Equal("not measured, as sections 1 and 2 aren't parallel", Said(Made(Smooth, Square(0, 20), lying).Found, "Bulge"));
    }

    // ----- Twist

    [Theory]
    [InlineData(10)]
    [InlineData(-30)]
    [InlineData(44)]
    public void The_twist_is_how_far_the_corners_turn(double turned)
    {
        Assert.Equal(Math.Abs(turned), Number(Made(Straight, Square(0, 20), Square(20, 20, turned)).Found, "Twist"), 0.1);
        Assert.Contains("between sections 2 and 3", Said(Made(Smooth, Square(0, 20), Square(20, 20), Square(40, 20, turned)).Found, "Twist"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_hole_that_twists_inside_an_outline_that_doesnt_is_said()
    {
        // Kerf's own twist is the outline's alone, and reads 0 here.
        var (found, _) = Made(Straight, Square(0, 60) - Square(0, 10), Square(20, 60) - Square(20, 10, 40));
        Assert.Equal("about 40° between sections 1 and 2, round a hole", Said(found, "Twist"));
        Assert.Equal("none", Said(Made(Straight, Square(0, 60) - Square(0, 10), Square(20, 60) - Square(20, 12)).Found, "Twist"));
        // One that turns with its outline is no news of the hole.
        Assert.Equal("about 20° between sections 1 and 2", Said(Made(Straight, Square(0, 60) - Square(0, 20), Square(20, 60, 20) - Square(20, 20, 20)).Found, "Twist"));
    }

    [Theory]
    [InlineData(0.01)]
    [InlineData(1000)]
    public void A_tiny_loft_and_a_huge_one_say_the_same_in_proportion(double scale)
    {
        var (found, _) = Made(Smooth, Disc(0, 10 * scale), Disc(5 * scale, 20 * scale), Disc(40 * scale, 20 * scale), Disc(45 * scale, 10 * scale));
        Assert.InRange(Number(found, "Bulge") / scale, 5.85, 6); // 0.059 mm at the smallest
        Assert.All(found.Joins, j => Assert.Equal(4, j.At.Count));
    }

    // ----- The ends

    [Fact]
    public void Each_end_says_its_own_lean()
    {
        // 10 mm out over the first 5 mm and 2 mm in over the last 40.
        var (found, part) = Made(Straight, Disc(0, 10), Disc(5, 20), Disc(45, 18));
        Assert.True(part.IsValid);
        Assert.Equal("leaves the first section at up to about 63° from square", Said(found, "At the start"));
        Assert.Equal("arrives at the last section at up to about 2.9° from square", Said(found, "At the end"));

        (found, _) = Made(new() { Start = new SectionCondition.Perpendicular(1), End = new SectionCondition.Perpendicular(1, Angle.FromDegrees(20)) }, Square(0, 20), Square(20, 30));
        Assert.Equal("leaves the first section square to it", Said(found, "At the start"));
        Assert.Equal("arrives at the last section at up to about 20° from square", Said(found, "At the end"));
    }

    [Fact]
    public void A_point_has_no_lean_and_its_sides_all_run_to_it()
    {
        var (found, _) = Made(Smooth, Square(0, 20), Tip(30));
        Assert.DoesNotContain(found.Figures, f => f.Name == "At the end");
        Assert.Equal("leaves the first section at up to about 18° from square", Said(found, "At the start"));
        Assert.Equal(4, found.Joins.Count);
        Assert.All(found.Joins, j => Assert.Contains(j.At, p => p.DistanceTo(new Point3D(0, 0, 30)) < 1e-6));
        (found, _) = Made(Smooth, Tip(-10), Square(0, 20), Square(15, 18));
        Assert.DoesNotContain(found.Figures, f => f.Name == "At the start");
        Assert.All(found.Joins, j => Assert.Equal(3, j.At.Count));
    }

    // ----- What it follows

    [Fact]
    public void Rails_and_a_centreline_say_how_near_and_how_tight()
    {
        var rail = new Curve(new Spline([new Point3D(10, 10, 0), new Point3D(16, 16, 15), new Point3D(10, 10, 30)]));
        var (found, part) = Made(new() { Rails = [new LoftRail(rail)] }, Square(0, 20), Square(30, 20));
        Assert.Equal("its sides run along the rail, within 0.00001 mm, as measured", Said(found, "Rails"));
        Assert.All(Enumerable.Range(0, 41), k => Assert.True(part.Edges().Min(e => ((Shape)e).DistanceTo(rail.PositionAt(k / 40.0))) < 0.00001));
        // Drawn out by the rail, past its sections: 6 mm each way.
        Assert.Equal(6 * Math.Sqrt(2), Number(found, "Bulge"), 0.01);
        Assert.Equal(4, found.Joins.Count); // Kerf's report lists the rail's alone

        var arc = new Curve(new Frame3D(new Point3D(40, 0, 0), new Direction3D(0, -1, 0), new Direction3D(1, 0, 0)) * new CenterArc(new Point3D(0, 0, 0), 40, Angle.FromDegrees(180), Angle.FromDegrees(-90)));
        var end = new Frame3D(new Point3D(40, 0, 40), new Direction3D(1, 0, 0), new Direction3D(0, 1, 0)) * Square(0, 20);
        (found, _) = Made(new() { Centerline = arc }, Square(0, 20), end);
        Assert.Equal("where the centreline's radius is 40 mm, and the loft reaches 10 mm towards its inside", Said(found, "Bend nearest to folding"));
        Assert.Equal("not measured along a centreline that bends", Said(found, "Bulge"));
    }

    // ----- The joins

    [Fact]
    public void Every_corner_is_joined_even_to_a_section_with_none()
    {
        // Kerf's report lists one line here; the solid has one from each corner, and one from where the circle starts.
        var (found, part) = Made(Smooth, Square(0, 20), Disc(20, 20), Square(40, 20));
        foreach (var (x, y) in new[] { (10, 10), (-10, 10), (-10, -10), (10, -10) })
        {
            var from = Assert.Single(found.Joins, j => j.At.Any(p => p.DistanceTo(new Point3D(x, y, 0)) < 1e-6));
            Assert.Contains(from.At, p => Math.Abs(p.Z - 20) < 1e-6 && Math.Abs(p.DistanceTo(new Point3D(0, 0, 20)) - 20) < 1e-6); // on the circle
            Assert.Contains(from.At, p => p.DistanceTo(new Point3D(x, y, 40)) < 1e-6);
        }

        Assert.All(found.Joins.SelectMany(j => j.Line), p => Assert.True(part.Edges().Min(e => ((Shape)e).DistanceTo(p)) < 1e-6));
    }

    [Fact]
    public void A_holes_corners_are_joined_and_no_line_is_a_sections_own()
    {
        foreach (var options in new[] { Straight, Smooth })
        {
            var (found, _) = Made(options, Square(0, 40) - Square(0, 10), Square(20, 30, 10) - Square(20, 8, 10), Square(40, 40) - Square(40, 10));
            // One line all the way up from each corner, though a Straight loft has an edge of its own for each stretch.
            Assert.Equal(8, found.Joins.Count);
            Assert.All(found.Joins, j => Assert.Equal([0, 20, 40], j.At.Select(p => Math.Round(p.Z, 6))));
        }
    }

    [Fact]
    public void A_ring_is_joined_all_the_way_round_with_no_ends()
    {
        Sketch At(double degrees)
        {
            var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
            return new Frame3D(new Point3D(50 * cos, 50 * sin, 0), new Direction3D(-sin, cos, 0), new Direction3D(cos, sin, 0)) * Square(0, 10);
        }

        var (found, _) = Made(new() { Closed = true }, At(0), At(90), At(180), At(270));
        Assert.Equal(["Bulge", "Twist"], found.Figures.Select(f => f.Name));
        Assert.Equal("not measured round a ring", Said(found, "Bulge"));
        Assert.Equal("none", Said(found, "Twist"));
        Assert.Equal(4, found.Joins.Count);
        Assert.Equal(4 * 4, found.Joins.SelectMany(j => j.At).Select(p => (Math.Round(p.X, 3), Math.Round(p.Y, 3), Math.Round(p.Z, 3))).Distinct().Count());
        (found, _) = Made(new() { Closed = true, Interpolation = LoftInterpolation.Straight }, At(0), At(90), At(180), At(270));
        Assert.Equal(4, found.Joins.Count);
        Assert.All(found.Joins, j => Assert.True(j.Line[0].DistanceTo(j.Line[^1]) < 1e-6)); // each right round to where it began
    }

    [Fact]
    public void A_loft_of_many_corners_and_sections_is_read_soon_enough_to_show()
    {
        // The review's: 9 s, before the edges were followed from corner to corner; about 0.4 s now. Four times that for a busy machine.
        var (found, _) = Made(Smooth, [.. Enumerable.Range(0, 12).Select(k => Ngon(20 * k, 50 + k % 2 * 6, 90))]);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(90, found.Joins.Count);
        Assert.NotEmpty(found.Figures);
        TestContext.Current.TestOutputHelper?.WriteLine($"{clock.Elapsed.TotalMilliseconds} ms");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(4) * Machine.Slower, $"{clock.Elapsed.TotalMilliseconds} ms");
        Assert.All(found.Joins, j => Assert.Equal(12, j.At.Count));
    }

    // ----- What the review of 23 December 2026 found

    private static Sketch Blob(double z, double turned) // four lobes, all one spline: one corner, and so one join
    {
        var places = Enumerable.Range(0, 32).Select(k =>
        {
            var (at, out_) = (2 * Math.PI * k / 32, 10 + 3 * Math.Cos(4 * 2 * Math.PI * k / 32));
            return new Point3D(out_ * Math.Cos(at + turned * Math.PI / 180), out_ * Math.Sin(at + turned * Math.PI / 180), z);
        }).ToList();
        return Operations([new Spline([.. places, places[0]])]);
    }

    private static Sketch Oval(double z, double turned)
    {
        var (sin, cos) = Math.SinCos(turned * Math.PI / 180);
        return new Frame3D(new Point3D(0, 0, z), new Direction3D(0, 0, 1), new Direction3D(cos, sin, 0)) * new Ellipse(20, 8);
    }

    // Up, round a bend, across, round another and up again: straights and bends of 20 mm.
    private static Curve Bends(int bends)
    {
        var s = 20 * Math.Sqrt(0.5);
        List<IShape> runs = [new Line(new(0, 0, 0), new(0, 0, 20)), new ThreePointArc(new(0, 0, 20), new(20 - s, 0, 20 + s), new(20, 0, 40)), new Line(new(20, 0, 40), new(40, 0, 40))];
        if (bends > 1)
        {
            runs.AddRange([new ThreePointArc(new(40, 0, 40), new(40 + s, 0, 60 - s), new(60, 0, 60)), new Line(new(60, 0, 60), new(60, 0, 80))]);
        }

        return new Curve(runs.SelectMany(r => r switch { Line l => l.Edges(), ThreePointArc a => a.Edges(), _ => throw new InvalidOperationException() }));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Along_a_centreline_the_cuts_across_its_sides_at_each_bend_are_no_joins(int bends)
    {
        var end = bends == 1 ? new Frame3D(new Point3D(40, 0, 40), new Direction3D(1, 0, 0), new Direction3D(0, 1, 0)) * Square(0, 10)
            : new Frame3D(new Point3D(60, 0, 80), new Direction3D(0, 0, 1), new Direction3D(1, 0, 0)) * Square(0, 10);
        var (found, part) = Made(new() { Centerline = Bends(bends) }, Square(0, 10), end);
        Assert.True(part.Edges().Count > 4 + 8, "it has cuts across its sides");
        Assert.Equal(4, found.Joins.Count);
        // Each from a corner of the first section to one of the last, every one its own, along the solid's edges all the way.
        Assert.All(found.Joins, j => Assert.Equal(2, j.At.Count));
        foreach (var at in new[] { 0, 1 })
        {
            Assert.Equal(4, found.Joins.Select(j => j.At[at]).Select(p => (Math.Round(p.X, 4), Math.Round(p.Y, 4), Math.Round(p.Z, 4))).Distinct().Count());
        }

        Assert.All(found.Joins, j => Assert.True(Math.Abs(j.At[0].Z) < 1e-6 && j.At[1].DistanceTo(end.Center()) < 7.08));
        Assert.All(found.Joins.SelectMany(j => j.Line), p => Assert.True(part.Edges().Min(e => ((Shape)e).DistanceTo(p)) < 1e-6));
        Assert.Equal("none", Said(found, "Twist"));
        Assert.Contains("radius is 20 mm, and the loft reaches 5 mm", Said(found, "Bend nearest to folding"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_centreline_with_a_rail_says_what_it_did_of_both()
    {
        var rail = new Curve(new Spline([new Point3D(10, 10, 0), new Point3D(14, 14, 15), new Point3D(10, 10, 30)]));
        var (found, part) = Made(new() { Rails = [new LoftRail(rail)], Centerline = new Curve(new Line(new Point3D(0, 0, 0), new Point3D(0, 0, 30))) }, Square(0, 20), Square(30, 20));
        Assert.Equal(4, found.Joins.Count);
        Assert.StartsWith("its sides run along the rail, within ", Said(found, "Rails"), StringComparison.Ordinal);
        // Seen along a straight centreline, as with none: as far out as the solid's own furthest corner.
        Assert.Equal(On(part).Max(p => (p.X + p.Y) / Math.Sqrt(2)) - 10 * Math.Sqrt(2), Number(found, "Bulge"), 0.02);
        Assert.DoesNotContain(found.Figures, f => f.Name == LoftFound.NearestToFolding); // it has no bend
    }

    [Fact]
    public void A_hole_joined_by_one_line_is_measured_as_its_outline_twin_is()
    {
        var (found, _) = Made(Straight, Square(0, 60) - Blob(0, 0), Square(20, 60) - Blob(20, 30));
        Assert.Equal("about 30° between sections 1 and 2, round a hole", Said(found, "Twist"));

        // A turned oval's joined points don't turn as one, so no one figure is said, and the hole's are its twin's.
        var outline = Made(Straight, Oval(0, 0), Oval(20, 40)).Found;
        var hole = Made(Straight, Square(0, 60) - Oval(0, 0), Square(20, 60) - Oval(20, 40)).Found;
        Assert.StartsWith("uneven: its lines turn from ", Said(outline, "Twist"), StringComparison.Ordinal);
        Assert.Equal(Said(outline, "Twist") + ", round a hole", Said(hole, "Twist"));
    }

    [Fact]
    public void One_figure_is_said_of_a_twist_only_where_its_lines_turn_within_half_a_degree_of_one_another()
    {
        Assert.Equal(0.5, LoftFound.Together);
        // A square to one the same shape, moved and grown as well: every line turns by the one figure.
        Assert.Equal("about 25° between sections 1 and 2", Said(Made(Straight, Square(0, 20), Square(20, 30, 25, 5, 3)).Found, "Twist"));

        // An oval to one turned 40°: measured here from the solid's own lines, evenly up each side, about the middles of the outlines.
        var (found, part) = Made(Straight, Oval(0, 0), Oval(20, 40));
        var (least, most) = Turned(part, new(0, 0, 0), new(0, 0, 20));
        Assert.True(least < -5 && most > 5, $"{least} to {most}");
        var said = found.Figures.Single(f => f.Name == "Twist");
        Assert.StartsWith("uneven: its lines turn from ", said.Said, StringComparison.Ordinal);
        Assert.Contains(" one way to ", said.Said, StringComparison.Ordinal);
        Assert.EndsWith(" the other, between sections 1 and 2", said.Said, StringComparison.Ordinal);
        Assert.Equal(Math.Max(-least, most), said.Numbers[0].Number, 1.0);
        Assert.Equal(Math.Min(-least, most), said.Numbers[1].Number, 1.0);

        // A thin L's middle is outside it, so its lines turn every way about it, and no two figures say anything.
        Assert.Equal("uneven: its lines turn every way, between sections 1 and 2",
            Said(Made(Straight, Poly(0, (0, 0), (30, 0), (30, 5), (5, 5), (5, 30), (0, 30)), Square(20, 30, 0, 15, 15)).Found, "Twist"));

        static (double, double) Turned(Part part, Point3D from, Point3D to)
        {
            var turns = part.Faces().Where(f => Math.Abs(f.NormalAt(f.Center()).Z) < 0.99).SelectMany(f => Enumerable.Range(1, 63).Select(k =>
            {
                Point3D[] ends = [f.PositionAt(k / 64.0, 0), f.PositionAt(k / 64.0, 1), f.PositionAt(0, k / 64.0), f.PositionAt(1, k / 64.0)];
                var up = Math.Abs(ends[0].Z - ends[1].Z) > 19.9 ? ends[..2] : ends[2..];
                var (a, b) = (up.MinBy(p => p.Z) - from, up.MaxBy(p => p.Z) - to);
                return Math.IEEERemainder((Math.Atan2(b.Y, b.X) - Math.Atan2(a.Y, a.X)) * 180 / Math.PI, 360);
            })).ToList();
            return (turns.Min(), turns.Max());
        }
    }

    [Fact]
    public void Sides_that_go_back_past_a_section_are_measured_along_the_loft_and_none_is_never_said_of_them()
    {
        var hard = new ModelLoftOptions { Start = new SectionCondition.Perpendicular(6), End = new SectionCondition.Perpendicular(6) };
        var (found, part) = Made(hard, Square(0, 20), Square(15, 25), Square(30, 40));
        Assert.NotEqual("none past its sections", Said(found, "Bulge"));
        Assert.Contains("past the plane of section 2", Said(found, "Bulge"), StringComparison.Ordinal);
        // A side leaves the second section and comes back down past it, as far as the solid's own sides turn back.
        var back = part.Faces().Where(f => f.NormalAt(f.Center()).Z is < 0.99 and > -0.99).SelectMany(f => Enumerable.Range(0, 21).Select(u => Fallen(f, u / 20.0, 15))).Max();
        Assert.Equal(back, found.Figures[0].Numbers[^1].Number, 0.05);

        (found, part) = Made(Smooth, Disc(0, 10), Disc(1, 40), Disc(60, 40), Disc(61, 10));
        var below = -On(part).Min(p => p.Z);
        Assert.InRange(below, 4, 6);
        Assert.Equal(below, found.Figures[0].Numbers[^1].Number, 0.05);
        Assert.Matches("past the plane of section [14]$", Said(found, "Bulge"));

        // How far below a plane a line up a side comes after it has first risen past it, or above it before it is last under it.
        static double Fallen(Face face, double u, double plane)
        {
            var heights = Enumerable.Range(0, 2001).Select(k => face.PositionAt(u, k / 2000.0).Z).ToList();
            if (heights[0] > heights[^1])
            {
                heights.Reverse();
            }

            var (first, last) = (heights.FindIndex(z => z >= plane), heights.FindLastIndex(z => z <= plane));
            return first < 0 || last < first ? 0 : Math.Max(plane - heights.Skip(first).Min(), heights.Take(last + 1).Max() - plane);
        }
    }

    [Fact]
    public void Two_sections_a_hair_apart_keep_their_dots_and_their_bulge()
    {
        var (found, part) = Made(Smooth, Square(0, 20), Square(30, 40), Square(31, 40), Square(60, 20));
        Assert.Equal(4, found.Joins.Count);
        Assert.All(found.Joins, j => Assert.Equal([0, 30, 31, 60], j.At.Select(p => Math.Round(p.Z, 4))));
        Assert.StartsWith("about ", Said(found, "Bulge"), StringComparison.Ordinal);
        Assert.True(part.IsValid);
    }

    [Fact]
    public void Round_a_ring_the_twist_is_what_its_corners_turn_and_each_line_passes_every_section()
    {
        Sketch Around(double degrees, double turned)
        {
            var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
            return new Frame3D(new Point3D(50 * cos, 50 * sin, 0), new Direction3D(-sin, cos, 0), new Direction3D(cos, sin, 0)) * Square(0, 10, turned);
        }

        Sketch[] sections = [Around(0, 0), Around(90, 20), Around(180, 10), Around(270, 5)];
        var (found, _) = Made(new() { Closed = true }, sections);
        Assert.Equal("about 20° between sections 1 and 2", Said(found, "Twist"));
        Assert.Equal(4, found.Joins.Count);
        // Measured from the dots alone: each is on a corner, and turns about its section's middle, out from the ring's, by as much.
        foreach (var join in found.Joins)
        {
            Assert.All(sections, s => Assert.Contains(join.At, p => s.Vertices().Any(v => v.Center().DistanceTo(p) < 1e-4)));
            double Turned(int n)
            {
                var (middle, out_) = (sections[n].Center(), Math.PI / 2 * n);
                var by = join.At.First(p => sections[n].Vertices().Any(v => v.Center().DistanceTo(p) < 1e-4)) - middle;
                return Math.Atan2(by.Z, by.X * Math.Cos(out_) + by.Y * Math.Sin(out_)) * 180 / Math.PI;
            }

            Assert.Equal(20, Math.Abs(Math.IEEERemainder(Turned(1) - Turned(0), 360)), 0.01);
        }
    }

    [Fact]
    public void A_small_length_is_rounded_in_the_documents_own_unit_and_never_to_nought()
    {
        var inches = Settings.Default with { Length = NumberUnit.Inch };
        var rail = new Curve(new Spline([new Point3D(10, 10, 0), new Point3D(16, 16, 15), new Point3D(10, 10, 30)]));
        var (found, _) = Made(new() { Rails = [new LoftRail(rail)] }, Square(0, 20), Square(30, 20));
        Assert.Equal("its sides run along the rail, within less than 0.000001 in, as measured", found.Figures.Single(f => f.Name == "Rails").Text(inches));
        Assert.Equal("less than 0.000001 in", inches.ShowMeasured(1e-5));
        Assert.Equal("0.01 mm", Settings.Default.ShowMeasured(0.0104));
        Assert.Equal("5.93 mm", Settings.Default.ShowMeasured(5.9312));
        Assert.Equal("0.234 in", inches.ShowMeasured(5.9312));
        for (var mm = 1e-6; mm < 1e4; mm *= 1.7)
        {
            Assert.False(inches.ShowMeasured(mm).StartsWith("0 ", StringComparison.Ordinal), $"{mm} mm");
            Assert.False(Settings.Default.ShowMeasured(mm).StartsWith("0 ", StringComparison.Ordinal), $"{mm} mm");
        }
    }

    [Fact]
    public void Nothing_in_the_report_can_fail_a_loft_that_built()
    {
        // Sections it can make nothing of, as a fault in reading them would be: only what it says suffers.
        var sections = new[] { Square(0, 20), Square(20, 30) };
        var lofted = Kerf.Modeling.Operations.Loft(sections, Smooth).Value;
        foreach (var odd in new Shape[][] { [], [Tip(0)], [Tip(500), Tip(900)] })
        {
            var found = new LoftFound(lofted.Part, lofted.Report, odd, Smooth);
            Assert.NotEmpty(found.Figures);
            Assert.DoesNotContain(found.Figures, f => f.Name is "Bulge" or "Twist" && f.Text(Settings.Default).StartsWith("none", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_fault_of_Swarfs_own_ends_as_not_measured_and_isnt_met_again()
    {
        var lofted = Kerf.Modeling.Operations.Loft([Square(0, 20), Square(20, 30)], Smooth).Value;
        var broken = new Broken();
        var found = new LoftFound(lofted.Part, lofted.Report, broken, Smooth);
        Assert.Equal("not measured", Said(found, LoftFound.WhatItDid));
        Assert.Empty(found.Joins);
        var asked = broken.Asked;
        Assert.True(asked > 0);
        _ = found.Figures;
        Assert.Equal(asked, broken.Asked);
    }

    // Sections that can't be read, by a fault no filter knows.
    private sealed class Broken : IReadOnlyList<Shape>
    {
        public int Asked { get; private set; }

        public int Count => throw Fault();

        public Shape this[int index] => throw Fault();

        public IEnumerator<Shape> GetEnumerator() => throw Fault();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => throw Fault();

        private NullReferenceException Fault()
        {
            Asked++;
            return new NullReferenceException();
        }
    }

    [Fact]
    public async Task Asked_for_it_is_worked_out_on_another_thread_and_says_when()
    {
        var (found, _) = Made(Smooth, Square(0, 20), Square(20, 30));
        Assert.False(found.Ready);
        var landed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        static void Failing() => throw new InvalidOperationException("a listener's own fault");
        void Landed()
        {
            if (found.Ready)
            {
                landed.TrySetResult();
            }
        }

        LoftFound.Landed += Failing; // heard first, and must keep nobody else from hearing
        LoftFound.Landed += Landed;
        try
        {
            found.Ask();
            found.Ask(); // again does nothing
            await landed.Task.WaitAsync(TimeSpan.FromSeconds(30) * Machine.Slower, TestContext.Current.CancellationToken);
        }
        finally
        {
            LoftFound.Landed -= Landed;
            LoftFound.Landed -= Failing;
        }

        Assert.Equal(4, found.Joins.Count);
    }

    // ----- The nodes

    private static Node At(Node sketch, double height) => Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneOf("XY", height)));

    private static Node List(params Node[] items) => Node("value.list").WithBlocks(Block.Of("items", items));

    [Fact]
    public async Task The_nodes_result_says_it_joined_to_a_part_or_not_and_no_later_nodes_does()
    {
        var (square, wide, box) = (Rect(20, 20), Rect(30, 30), Box(40, 40, 5));
        var loft = Node("op.loft", ("sections", Up), ("result", Choice("new")));
        var list = List(At(square, 5), At(wide, 25));
        var onto = Node("op.loft", ("sections", Ref(list)), ("result", Choice("join")), ("target", Ref(box)));
        var moved = Node("op.move", ("shape", Ref(onto)), ("by", Vector(100, 0, 0)));
        var results = await new Evaluator().Evaluate(Linked(square, wide, box, list, loft, onto, moved), TestContext.Current.CancellationToken);
        var (alone, joined, after) = (Assert.IsType<PartValue>(results[loft.Id]), Assert.IsType<PartValue>(results[onto.Id]), Assert.IsType<PartValue>(results[moved.Id]));
        Assert.Equal(["Bulge", "Twist", "At the start", "At the end"], alone.Figures.Select(f => f.Name));
        Assert.Equal(alone.Figures.Select(f => f.Text(Settings.Default)), joined.Figures.Select(f => f.Text(Settings.Default)));
        Assert.Equal(4, joined.Loft!.Joins.Count); // the loft's own, none of the box's
        Assert.Empty(after.Figures);
        Assert.Null(after.Loft);
    }

    [Fact]
    public async Task A_loft_in_a_group_gives_its_lines_only_where_its_own_solid_is()
    {
        var (square, wide) = (Rect(20, 20), Rect(30, 30));
        var list = List(At(square, 0), At(wide, 25));
        var loft = Node("op.loft", ("sections", Ref(list)), ("result", Choice("new")));
        var moved = Node("op.move", ("shape", Ref(loft)), ("by", Vector(100, 0, 0)));
        var plain = Node("value.group").WithBlocks(Block.Of("nodes", list, loft));
        var results = await new Evaluator().Evaluate(Linked(square, wide, plain), TestContext.Current.CancellationToken);
        var (inside, whole) = (Assert.IsType<PartValue>(results[loft.Id]), results[plain.Id]);
        Assert.NotNull(inside.Loft);
        // A group whose result is the loft's own solid hands on what it found; the lines are that solid's edges either way.
        if (whole is PartValue { Loft: { } handed } group)
        {
            Assert.All(handed.Joins.SelectMany(j => j.Line), p => Assert.True(group.Part.Edges().Min(e => ((Shape)e).DistanceTo(p)) < 1e-6));
        }

        var shifted = Node("value.group").WithBlocks(Block.Of("nodes", list, loft, moved));
        results = await new Evaluator().Evaluate(Linked(square, wide, shifted), TestContext.Current.CancellationToken);
        Assert.Null((results[shifted.Id] as PartValue)?.Loft);
    }

    [Fact]
    public async Task A_loop_or_a_function_whose_result_is_the_loft_hands_on_what_it_did()
    {
        var (square, wide, box) = (Rect(20, 20), Rect(30, 30), Box(5, 5, 5));
        var loop = Node("flow.repeat", ("count", Plain(3)), ("from", Ref(box)));
        var list = List(At(square, 0), At(wide, 25));
        var loft = Node("op.loft", ("sections", Ref(list)), ("result", Choice("new")));
        loop = loop.WithBlocks(Block.Of("body", list, loft));
        var after = Node("op.move", ("shape", Ref(loop)), ("by", Vector(100, 0, 0)));
        var results = await new Evaluator().Evaluate(Linked(square, wide, box, loop, after), TestContext.Current.CancellationToken);
        Assert.True(results[loop.Id] is PartValue, (results[loop.Id] as ErrorValue)?.Message);
        var whole = Assert.IsType<PartValue>(results[loop.Id]);
        Assert.Equal(4, whole.Loft!.Joins.Count);
        Assert.All(whole.Loft.Joins.SelectMany(j => j.Line), p => Assert.True(whole.Part.Edges().Min(e => ((Shape)e).DistanceTo(p)) < 1e-6));
        Assert.Null(Assert.IsType<PartValue>(results[after.Id]).Loft);

        var (small, big) = (Rect(20, 20), Rect(30, 30));
        var through = List(At(small, 0), At(big, 25));
        var inside = Node("op.loft", ("sections", Ref(through)), ("result", Choice("new")));
        var call = Node("fn.cup", ("tall", Plain(1)));
        var graph = Linked(call) with { Functions = [new Function("fn.cup", "Cup", [new FunctionInput("tall", ValueKind.Number, Dimension.None)], [small, big, through, inside])] };
        results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.True(results[call.Id] is PartValue, (results[call.Id] as ErrorValue)?.Message);
        var cup = Assert.IsType<PartValue>(results[call.Id]);
        Assert.Equal(4, cup.Loft!.Joins.Count);
        Assert.Equal(whole.Figures.Select(f => f.Text(Settings.Default)), cup.Figures.Select(f => f.Text(Settings.Default)));
    }

    [Fact]
    public async Task The_warning_of_straying_says_where_and_claims_no_share_of_a_size()
    {
        var (thin, fat) = (S.Disc(10), S.Disc(40));
        var list = List(At(thin, 0), At(fat, 1), At(fat, 60), At(thin, 61));
        var loft = Node("op.loft", ("sections", Ref(list)), ("result", Choice("new")));
        var results = await new Evaluator().Evaluate(Linked(thin, fat, list, loft), TestContext.Current.CancellationToken);
        Assert.True(results[loft.Id] is PartValue, (results[loft.Id] as ErrorValue)?.Message);
        var part = Assert.IsType<PartValue>(results[loft.Id]);
        var said = Assert.Single(part.Warnings, w => w.Code == "modeling.loft-overshoot").Message;
        var match = System.Text.RegularExpressions.Regex.Match(said, @"^The loft strays past its sections between sections \d and \d, the most near \((-?[\d.]+)(?: mm)?, (-?[\d.]+)(?: mm)?, (-?[\d.]+)(?: mm)?\) mm\.");
        Assert.True(match.Success, said);
        var at = new Point3D(Figure(1), Figure(2), Figure(3));
        Assert.True(part.Part.Faces().Min(f => ((Shape)f).DistanceTo(at)) < 0.01, said); // a place on the solid itself
        Assert.DoesNotContain("%", said, StringComparison.Ordinal);
        Assert.DoesNotContain("none", part.Figures[0].Text(Settings.Default), StringComparison.Ordinal);
        double Figure(int n) => double.Parse(match.Groups[n].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task A_surface_lofts_result_says_it_too()
    {
        Node Line(double y, double z) => Node("curve.polyline", ("points", new ArgumentList([Vector(0, y, z), Vector(20, y, z)])));
        var lines = new[] { Line(0, 0), Line(10, 5), Line(10, 40), Line(0, 45) };
        var made = await BothWays.Last(List(lines), Node("op.surface-loft", ("sections", Up)));
        var surface = Assert.IsType<SurfaceValue>(made);
        Assert.Equal(["Bulge", "Twist"], surface.Figures.Select(f => f.Name)); // a straight line has no one square way out of it
        var past = surface.Shell.Faces().SelectMany(f => Enumerable.Range(0, 201).Select(k => f.PositionAt(0.5, k / 200.0)).Concat(Enumerable.Range(0, 201).Select(k => f.PositionAt(k / 200.0, 0.5)))).Max(p => p.Y) - 10;
        Assert.Equal(past, surface.Figures[0].Numbers[0].Number, 0.01);
        Assert.Equal(2, surface.Loft!.Joins.Count); // its two open sides
    }
}
