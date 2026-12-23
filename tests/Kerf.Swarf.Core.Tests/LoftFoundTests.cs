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

    private static string Said(LoftFound found, string name) => found.Figures.Single(f => f.Name == name).Text(v => v.Summary);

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
    public void A_holes_bulge_counts_and_a_bend_has_none_that_means_anything()
    {
        Sketch Holed(double z, double r) => Square(z, 60) - Disc(z, r);
        var (found, part) = Made(Smooth, Holed(0, 10), Holed(20, 14), Holed(40, 14), Holed(60, 10));
        Assert.Equal(On(part).Where(p => p.Z is > 21 and < 39).Select(p => Math.Sqrt(p.X * p.X + p.Y * p.Y)).Where(r => r < 25).Max() - 14, Number(found, "Bulge"), 0.01);

        var lying = new Frame3D(new Point3D(40, 0, 40), new Direction3D(1, 0, 0), new Direction3D(0, 1, 0)) * Square(0, 20);
        Assert.DoesNotContain(Made(Smooth, Square(0, 20), lying).Found.Figures, f => f.Name == "Bulge");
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
        Assert.Equal("its sides run along the rail, within 0.001 mm", Said(found, "Rails"));
        Assert.All(Enumerable.Range(0, 41), k => Assert.True(part.Edges().Min(e => ((Shape)e).DistanceTo(rail.PositionAt(k / 40.0))) < 0.001));
        // Drawn out by the rail, past its sections: 6 mm each way.
        Assert.Equal(6 * Math.Sqrt(2), Number(found, "Bulge"), 0.01);
        Assert.Equal(4, found.Joins.Count); // Kerf's report lists the rail's alone

        var arc = new Curve(new Frame3D(new Point3D(40, 0, 0), new Direction3D(0, -1, 0), new Direction3D(1, 0, 0)) * new CenterArc(new Point3D(0, 0, 0), 40, Angle.FromDegrees(180), Angle.FromDegrees(-90)));
        var end = new Frame3D(new Point3D(40, 0, 40), new Direction3D(1, 0, 0), new Direction3D(0, 1, 0)) * Square(0, 20);
        (found, _) = Made(new() { Centerline = arc }, Square(0, 20), end);
        Assert.Equal("radius 40 mm along the centreline, and the loft reaches 10 mm towards its inside", Said(found, "Tightest bend"));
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
            Assert.Equal(options == Straight ? 16 : 8, found.Joins.Count); // two lines end to end where each stretch has its own
            Assert.All(found.Joins, j => Assert.True(Math.Abs(j.Line[0].Z - j.Line[^1].Z) > 19));
            Assert.Equal(options == Straight ? 32 : 24, found.Joins.Sum(j => j.At.Count));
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
        Assert.Equal(["Twist"], found.Figures.Select(f => f.Name));
        Assert.Equal(4 * 4, found.Joins.SelectMany(j => j.At).Select(p => (Math.Round(p.X, 3), Math.Round(p.Y, 3), Math.Round(p.Z, 3))).Distinct().Count());
        (found, _) = Made(new() { Closed = true, Interpolation = LoftInterpolation.Straight }, At(0), At(90), At(180), At(270));
        Assert.Equal(16, found.Joins.Count);
    }

    [Fact]
    public void A_loft_of_many_corners_is_read_soon_enough_to_show()
    {
        var (found, _) = Made(Smooth, Ngon(0, 50, 200), Ngon(20, 60, 200), Ngon(40, 50, 200));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(200, found.Joins.Count);
        var joins = clock.Elapsed;
        Assert.NotEmpty(found.Figures);
        TestContext.Current.TestOutputHelper?.WriteLine($"joins {joins.TotalMilliseconds} ms, figures {(clock.Elapsed - joins).TotalMilliseconds} ms");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2) * Machine.Slower, $"{joins.TotalMilliseconds} and {clock.Elapsed.TotalMilliseconds} ms");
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
        Assert.Equal(alone.Figures.Select(f => f.Text(v => v.Summary)), joined.Figures.Select(f => f.Text(v => v.Summary)));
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
