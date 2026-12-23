using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.BothWays;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Where a curve starts, picked (owner, 22 December 2026: keep the rule, add a selector for the starting point): a Curve from
/// edges' Start, and that a sweep, copies, text and points along it start there. Each by the graph, a saved file opened again and
/// the exported C# (<see cref="BothWays"/>).
/// </summary>
[Kerf.Swarf.Tests.RunsLong(3, "Each case is worked out three times, its C# compiled: about a minute in all (22 December 2026).")]
public sealed class CurveStartTests
{
    private const string Top = ".GroupBy(Axis.Z).Last()";

    private static Node Block() => Box(40, 20, 10).Named("block");

    private static Selector Edges(Node of, string steps) => Select("select.edges", Ref(of), steps);

    // The upright edge at one of a block's corners, whose top end alone is on the block's top.
    private static Selector Upright(Node of, bool right, bool back) =>
        Edges(of, $".ParallelTo(Axis.Z).GroupBy(Axis.X)[{(right ? "^1" : "0")}].GroupBy(Axis.Y)[{(back ? "^1" : "0")}]");

    private static Node OfEdges(Argument edges, Argument? start = null, bool reverse = false)
    {
        var node = Node("curve.of-edges", ("edges", edges), ("reverse", new Literal(new BooleanValue(reverse))));
        return start is null ? node : node.WithArgument("start", start);
    }

    private static Node Line(params (double X, double Y, double Z)[] points) => Polyline(false, points);

    private static Node Loop(params (double X, double Y, double Z)[] points) => Polyline(true, points);

    private static Node Polyline(bool closed, (double X, double Y, double Z)[] points) =>
        Node("curve.polyline", ("points", new ArgumentList([.. points.Select(p => (Argument)Vector(p.X, p.Y, p.Z))])), ("ends", Choice(closed ? "closed" : "open")));

    private static Node Turned(Node shape, string axis, double degrees) => Node("op.rotate", ("shape", Ref(shape)), ("axis", AxisOf(axis)), ("angle", Deg(degrees)));

    private static Node Moved(Node shape, double x, double y, double z) => Node("op.move", ("shape", Ref(shape)), ("by", Vector(x, y, z)));

    private static Node Pin(double diameter, double height) => Node("part.cylinder", ("diameter", Mm(diameter)), ("height", Mm(height)), ("align", Choice("centre")));

    private static CurveValue Curve(Value v) => v as CurveValue ?? throw new Xunit.Sdk.XunitException($"Not a curve: {v} {(v as ErrorValue)?.Message}");

    // Where a curve starts, and where it has got to a little way on.
    private static void Starts(Value value, (double X, double Y, double Z) at, (double X, double Y, double Z) towards)
    {
        var curve = Curve(value);
        var from = new Point3D(at.X, at.Y, at.Z);
        Near(from, curve.Start);
        var on = SpaceCurves.CourseOf(curve.Segments).At(0.01);
        Assert.True((on - from).Dot(new Vector3D(towards.X, towards.Y, towards.Z)) > 0.0098, $"It goes to {on}.");
    }

    private static async Task<ErrorValue> Refused(string code, string says, params Node[] nodes)
    {
        var error = ErrorOf(await Last(nodes));
        Assert.True(code == error.Code, $"{error.Code}: {error.Message}");
        Assert.Contains(says, error.Message, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(error.Try));
        return error;
    }

    // ----- Where it starts

    [Fact]
    public async Task A_loop_starts_at_the_corner_picked_and_goes_the_way_it_went()
    {
        var block = Block();
        Starts(await Last(block, OfEdges(Edges(block, Top))), (20, 10, 5), (-1, 0, 0)); // the rule, as it was
        foreach (var (right, back, on) in new[] { (false, false, (1.0, 0.0, 0.0)), (true, false, (0.0, 1.0, 0.0)), (true, true, (-1.0, 0.0, 0.0)), (false, true, (0.0, -1.0, 0.0)) })
        {
            var value = await Last(block, OfEdges(Edges(block, Top), Upright(block, right, back)));
            Starts(value, (right ? 20 : -20, back ? 10 : -10, 5), on);
            Assert.Empty(value.Warnings);
            Assert.Equal((true, 4, 120.0), (Curve(value).Closed, Curve(value).Segments.Count, Math.Round(Curve(value).Length, 6)));
        }

        Starts(await Last(block, OfEdges(Edges(block, Top), Upright(block, false, false), reverse: true)), (-20, -10, 5), (0, 1, 0));
    }

    [Fact]
    public void Any_two_edges_that_meet_at_the_corner_say_it_in_any_order_and_either_way_round()
    {
        var block = new Box(40, 20, 10);
        var top = block.Edges().Where(e => e.StartPoint().Z > 4 && e.EndPoint().Z > 4).ToList();
        var corner = new Point3D(-20, 10, 5);
        var here = block.Edges().Where(e => e.StartPoint().DistanceTo(corner) < 1e-6 || e.EndPoint().DistanceTo(corner) < 1e-6).ToList();
        Assert.Equal(3, here.Count);
        foreach (var picked in new List<Edge>[] { [here[0], here[1]], [here[1], here[0]], [here[2].Reversed(), here[1]], here })
        {
            Near(corner, SpaceCurves.OfEdges(top, start: picked)[0].PositionAt(0));
            Near(corner, SpaceCurves.OfEdges(Enumerable.Reverse(top).Select(e => e.Reversed()).ToList(), start: picked)[0].PositionAt(0));
        }
    }

    [Fact]
    public async Task An_open_run_starts_at_the_end_picked_and_nowhere_else()
    {
        // Two of the top's edges, which join at a corner.
        var block = Block();
        var run = Edges(block, $".Numbered({string.Join(", ", TopNumbers(e => e.Center() is { X: > 19 } or { Y: < -9 }))})");
        var ruled = Curve(await Last(block, OfEdges(run)));
        var (a, b) = (ruled.Start, ruled.End);
        foreach (var end in new[] { a, b })
        {
            var value = Curve(await Last(block, OfEdges(run, Upright(block, end.X > 0, end.Y > 0))));
            Near(end, value.Start);
            Near(end.DistanceTo(a) < 1e-6 ? b : a, value.End);
        }

        var middle = ruled.Segments[0].PositionAt(1);
        var error = await Refused("swarf.start-not-an-end", "part-way along the curve", block, OfEdges(run, Upright(block, middle.X > 0, middle.Y > 0)));
        Assert.Contains("starts at one of its ends", error.Message, StringComparison.Ordinal);
        Assert.Equal("start", error.Input);
        Assert.Equal("reverse", (await Refused("swarf.start-and-reverse", "the other way", block, OfEdges(run, Upright(block, a.X > 0, a.Y > 0), reverse: true))).Input);
    }

    [Theory]
    [InlineData(0.25)]
    [InlineData(0.6)]
    public async Task A_circle_starts_at_a_point_on_it_wherever_its_seam_is(double part)
    {
        var pin = Pin(60, 30);
        var turned = Turned(pin, "Z", 37);
        var rim = Edges(turned, Top);
        var point = Node("point.along", ("curve", rim), ("measured", Choice("part")), ("part", Plain(part)));
        var (x, y) = (30 * Math.Cos(part * Math.Tau), 30 * Math.Sin(part * Math.Tau));
        var value = await Last(pin, turned, point, OfEdges(rim, Ref(point)));
        Starts(value, (x, y, 15), (-y / 30, x / 30, 0));
        Assert.Equal(60 * Math.PI, Curve(value).Length, 1e-6);
        // And a rod bent round it from there is the whole ring.
        var curve = OfEdges(rim, Ref(point));
        var disc = Disc(2);
        var ring = Assert.IsType<PartValue>(await Last(pin, turned, point, curve, disc, Node("op.sweep", ("path", Ref(curve)), ("sketch", Ref(disc)), ("result", Choice("new")))));
        Assert.Equal(Math.Tau * 30 * 4 * Math.PI, ring.Part.Volume, 0.01);
    }

    [Fact]
    public async Task A_straight_side_is_cut_where_it_starts_and_a_start_by_a_corner_is_the_corner()
    {
        var block = Block();
        var value = Curve(await Last(block, OfEdges(Edges(block, Top), Vector(5, -10, 5))));
        Assert.Equal((5, 120.0), (value.Segments.Count, Math.Round(value.Length, 6)));
        Starts(value, (5, -10, 5), (1, 0, 0));
        // A figure typed to three places is near enough, and the start is the corner itself: no sliver.
        value = Curve(await Last(block, OfEdges(Edges(block, Top), Vector(-19.9995, -10, 5))));
        Assert.Equal(4, value.Segments.Count);
        Starts(value, (-20, -10, 5), (1, 0, 0));
    }

    [Fact]
    public async Task A_loop_of_one_edge_with_one_corner_starts_at_it_by_that_edge()
    {
        // A teardrop: one spline that ends where it starts, coming back another way.
        var drop = Node("curve.spline", ("points", new ArgumentList([Vector(0, 0, 0), Vector(10, 12, 0), Vector(20, 0, 0), Vector(10, -12, 0), Vector(0, 0, 0)])), ("ends", Choice("open")));
        Starts(await Last(drop, OfEdges(Ref(drop))), (0, 0, 0), (0, 1, 0));
        var made = Curve((await new Evaluator().Evaluate(Linked(drop), TestContext.Current.CancellationToken))[drop.Id]);
        var edge = made.Segments[0].Edges()[0];
        Near(new Point3D(0, 0, 0), SpaceCurves.OfEdges(new List<Edge> { edge }, start: new List<Edge> { edge })[0].PositionAt(0));
        // A circle has none, wherever Kerf begins it.
        var rim = new Cylinder(5, 10).Edges().First(e => e.GeometryKind == GeometryKind.Circle);
        var refused = Assert.Throws<Refused>(() => SpaceCurves.OfEdges(new List<Edge> { rim }, start: new List<Edge> { rim }));
        Assert.Equal("swarf.start-unclear", refused.Code);
        Assert.Contains("no corner", refused.Said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_made_curve_is_given_another_start_and_keeps_its_way()
    {
        var clockwise = Loop((0, 0, 3), (0, 20, 3), (30, 20, 3), (30, 0, 3));
        Starts(await Last(clockwise, OfEdges(Ref(clockwise))), (0, 0, 3), (0, 1, 0));
        Starts(await Last(clockwise, OfEdges(Ref(clockwise), Vector(30, 20, 3))), (30, 20, 3), (0, -1, 0));
        Starts(await Last(clockwise, OfEdges(Ref(clockwise), Vector(30, 20, 3), reverse: true)), (30, 20, 3), (-1, 0, 0));
        var helix = Node("curve.helix");
        var foot = Curve(await Last(helix));
        var down = Curve(await Last(helix, OfEdges(Ref(helix), Place(foot.End))));
        Near(foot.End, down.Start);
        Near(foot.Start, down.End);
    }

    private static Argument Place(Point3D p) => Vector(p.X, p.Y, p.Z);

    // ----- What isn't a start

    [Fact]
    public async Task What_names_no_place_on_the_curve_is_refused_and_never_the_rule_instead()
    {
        var block = Block();
        var top = Edges(block, Top);
        await Refused("swarf.start-off-curve", "10 mm away", block, OfEdges(top, Vector(-20, -10, -5)));
        await Refused("swarf.start-off-curve", "0.5 mm away", block, OfEdges(top, Vector(0, -10.5, 5))); // more than a hundredth of 40 mm
        await Refused("swarf.start-unclear", "don't all end at one point", block, OfEdges(top, Edges(block, ".ParallelTo(Axis.Z)")));
        await Refused("swarf.start-unclear", "2 places on the curve", block, OfEdges(top, Edges(block, Top + ".GroupBy(Axis.X)[0]")));
        // A rule that finds nothing is the selector's own error.
        Assert.IsType<ErrorValue>(await Last(block, OfEdges(top, Edges(block, ".Where(GeomType.Circle)"))));
        // The corner of a block that was then moved is no corner of the moved one.
        var moved = Moved(block, 3, 0, 0);
        await Refused("swarf.start-off-curve", "3 mm away", block, moved, OfEdges(Edges(moved, Top), Upright(block, false, true)));
        // Nor where it comes part-way along one of its sides.
        await Refused("swarf.start-not-a-corner", "part-way along the curve", block, moved, OfEdges(Edges(moved, Top), Upright(block, true, true)));
        Starts(await Last(block, moved, OfEdges(Edges(moved, Top), Upright(moved, false, false))), (-17, -10, 5), (1, 0, 0));
        // An open curve says where its ends are, too.
        var line = Line((0, 0, 0), (10, 0, 0), (10, 10, 0));
        var off = await Refused("swarf.start-off-curve", "(0, 0, 0) mm or (10, 10, 0) mm", line, OfEdges(Ref(line), Vector(0, 5, 0)));
        Assert.Contains("5 mm away", off.Message, StringComparison.Ordinal);
    }

    // Within a millionth of the curve's largest dimension, and never less than 0.001 mm, nothing is said; to a hundredth, the
    // nearest place is taken and that is said (owner, 23 December 2026).
    [Theory]
    [InlineData(0, -10.0009, 0, -10, null)]
    [InlineData(0, -10.002, 0, -10, "0.002 mm")]
    [InlineData(5, -10.39, 5, -10, "0.39 mm")]
    [InlineData(5, -9.7, 5, -10, "0.3 mm")]
    [InlineData(-19.9, -10, -19.9, -10, null)] // on the curve, near a corner: never pulled to it
    [InlineData(-20.2, -10.2, -20, -10, "mm from the curve")] // outside a corner, which is the nearest place
    [InlineData(-19.9995, -10.1, -20, -10, "mm from the curve")] // nearest a hair from the corner: the corner, and no sliver
    public async Task A_point_a_little_off_the_curve_is_moved_to_the_nearest_place_and_that_is_said(double x, double y, double toX, double toY, string? says)
    {
        var block = Block();
        var value = await Last(block, OfEdges(Edges(block, Top), Vector(x, y, 5)));
        Near(new Point3D(toX, toY, 5), Curve(value).Start);
        Assert.Equal((toX, toY) == (-20, -10) ? 4 : 5, Curve(value).Segments.Count);
        if (says is null)
        {
            Assert.Empty(value.Warnings);
        }
        else
        {
            var said = Assert.Single(value.Warnings);
            Assert.Equal("swarf.start-moved", said.Code);
            Assert.Contains(says, said.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task How_far_off_a_start_may_be_goes_by_the_curves_size()
    {
        // 100 m square: 0.09 mm off is on it, 900 mm off is moved, and 1,100 mm refused. 1 mm square: 0.02 mm off is refused.
        const double far = 100_000;
        var large = Loop((0, 0, 0), (far, 0, 0), (far, far, 0), (0, far, 0));
        var value = await Last(large, OfEdges(Ref(large), Vector(500, 0.09, 0)));
        Assert.Empty(value.Warnings);
        value = await Last(large, OfEdges(Ref(large), Vector(50_000, -900, 0)));
        Near(new Point3D(50_000, 0, 0), Curve(value).Start, 0.0001);
        Assert.Contains("900 mm from the curve", Assert.Single(value.Warnings).Message, StringComparison.Ordinal);
        await Refused("swarf.start-off-curve", "mm away", large, OfEdges(Ref(large), Vector(50_000, -1100, 0)));
        var small = Loop((0, 0, 0), (1, 0, 0), (1, 1, 0), (0, 1, 0));
        await Refused("swarf.start-off-curve", "0.02 mm away", small, OfEdges(Ref(small), Vector(0.5, -0.02, 0)));
    }

    [Fact]
    public async Task A_point_about_as_near_two_places_is_refused_and_an_open_curves_end_is_taken_from_either_side()
    {
        // Just inside a corner, as near one side as the other; and between two legs 0.6 mm apart.
        var block = Block();
        await Refused("swarf.start-unclear", "about as near two places", block, OfEdges(Edges(block, Top), Vector(-19.8, -9.8, 5)));
        var slit = Loop((0, 0, 0), (100, 0, 0), (100, 0.6, 0), (0, 0.6, 0));
        await Refused("swarf.start-unclear", "about as near two places", slit, OfEdges(Ref(slit), Vector(50, 0.3, 0)));
        Starts(await Last(slit, OfEdges(Ref(slit), Vector(50, 0.1, 0))), (50, 0, 0), (1, 0, 0));
        // An open curve starts only at an end: one a little past it, short of it or beside it is that end, said.
        var line = Line((0, 0, 0), (100, 0, 0));
        foreach (var (x, y) in new[] { (100.5, 0.0), (99.5, 0.0), (100.0, 0.5) })
        {
            var value = await Last(line, OfEdges(Ref(line), Vector(x, y, 0)));
            Starts(value, (100, 0, 0), (-1, 0, 0));
            Assert.Contains("0.5 mm from the nearer end of the curve", Assert.Single(value.Warnings).Message, StringComparison.Ordinal);
        }

        await Refused("swarf.start-not-an-end", "part-way along", line, OfEdges(Ref(line), Vector(98, 0, 0)));
        await Refused("swarf.start-off-curve", "one of its ends", line, OfEdges(Ref(line), Vector(102, 0, 0)));
    }

    // Inside a shallow corner each side has a place as near, a hair apart: the corner between them, never "two places".
    [Theory]
    [InlineData(360, 49.5)]
    [InlineData(72, 49.9)]
    [InlineData(36, 49.5)]
    public async Task A_point_just_inside_a_shallow_corner_starts_at_it(int sides, double x)
    {
        var loop = Loop([.. Enumerable.Range(0, sides).Select(k => (50 * Math.Cos(Math.Tau * k / sides), 50 * Math.Sin(Math.Tau * k / sides), 0.0))]);
        var value = await Last(loop, OfEdges(Ref(loop), Vector(x, 0, 0)));
        Near(new Point3D(50, 0, 0), Curve(value).Start);
        Assert.Equal((sides, "swarf.start-moved"), (Curve(value).Segments.Count, Assert.Single(value.Warnings).Code));
    }

    [Fact]
    public async Task Near_a_place_the_curve_passes_twice_says_so_and_a_coil_is_as_wide_as_it_is()
    {
        var crossed = Loop((-50, -20, 0), (50, 20, 0), (50, -20, 0), (-50, 20, 0));
        await Refused("swarf.start-unclear", "more than once", crossed, OfEdges(Ref(crossed), Vector(0, 0, 0.3)));
        // 64 turns: looked at 64 times evenly, it is all on one side. 0.728 mm is less than a hundredth of its 100 mm.
        var coil = Node("curve.helix", ("diameter", Mm(100)), ("pitch", Mm(0.5)), ("height", Mm(32)));
        var end = Curve(await Last(coil)).End;
        Assert.Equal("swarf.start-moved", Assert.Single((await Last(coil, OfEdges(Ref(coil), Vector(end.X + 0.728, end.Y, end.Z)))).Warnings).Code);
    }

    [Fact]
    public async Task A_place_the_curve_passes_twice_is_refused_and_two_curves_meeting_there_are_not()
    {
        // A bow tie of points whose two loops share a corner.
        var bow = Loop((0, 0, 0), (10, 10, 0), (10, -10, 0), (0, 0, 0.0), (-10, 10, 0), (-10, -10, 0));
        await Refused("swarf.start-unclear", "more than once", bow, OfEdges(Ref(bow), Vector(0, 0, 0)));
        Starts(await Last(bow, OfEdges(Ref(bow), Vector(10, -10, 0))), (10, -10, 0), (-Math.Sqrt(0.5), Math.Sqrt(0.5), 0));
        // The block's front loop meets its top along an edge, at the corner picked: only the curve given counts.
        var block = Block();
        var across = Edges(block, ".ParallelTo(Axis.Y).GroupBy(Axis.X)[0].GroupBy(Axis.Z)[^1]");
        Starts(await Last(block, OfEdges(Edges(block, ".GroupBy(Axis.Y)[0]"), across)), (-20, -10, 5), (1, 0, 0));
    }

    // ----- What follows it

    [Fact]
    public async Task Copies_round_a_loop_start_there_and_go_its_way_wherever_the_solid_is()
    {
        var block = Block();
        var peg = Box(1, 1, 1);
        async Task<Part> Copies(Node curve, bool reverse = false) => Assert.IsType<PartValue>(await Last(block, curve, peg,
            Node("op.pattern-path", ("shape", Ref(peg)), ("path", Ref(curve)), ("count", Plain(2)), ("spacing-is", Choice("between")), ("spacing", Mm(10)),
                ("reverse", new Literal(new BooleanValue(reverse)))))).Part;
        // From the front left corner, along +X: the second is 10 mm along X, and with it reversed 10 along Y.
        async Task Goes(Node curve, double x, double y, bool reverse = false)
        {
            var made = await Copies(curve, reverse);
            var box = made.Bounds().Value;
            Near(new Point3D(x / 2, y / 2, 0), box.Center);
            Assert.Equal(2, made.Volume, 1e-9);
        }

        await Goes(OfEdges(Edges(block, Top), Upright(block, false, false)), 10, 0);
        await Goes(OfEdges(Edges(block, Top), Upright(block, false, false)), 0, 10, reverse: true);
        await Goes(OfEdges(Edges(block, Top), Upright(block, false, false), reverse: true), 0, 10);
        await Goes(OfEdges(Edges(block, Top), Upright(block, true, true)), -10, 0);
        // With none, by the pattern's own rule: the middle of the block is as near the front as the back, which it says.
        var unsaid = OfEdges(Edges(block, Top));
        var value = await Last(block, unsaid, peg, Node("op.pattern-path", ("shape", Ref(peg)), ("path", Ref(unsaid)), ("count", Plain(2))));
        Assert.Contains(value.Warnings, w => w.Code == "swarf.path-start-unclear");
    }

    [Fact]
    public async Task A_curve_taken_on_as_a_curve_through_a_list_or_a_function_keeps_its_start()
    {
        var block = Block();
        var peg = Box(1, 1, 1);
        var curve = OfEdges(Edges(block, Top), Upright(block, false, false));
        var again = OfEdges(Ref(curve));
        Node Row(Argument path) => Node("op.pattern-path", ("shape", Ref(peg)), ("path", path), ("count", Plain(2)), ("spacing-is", Choice("between")), ("spacing", Mm(10)));
        Near(new Point3D(5, 0, 0), Assert.IsType<PartValue>(await Last(block, curve, again, peg, Row(Ref(again)))).Part.Bounds().Value.Center);
        var function = new Function("fn.row", "Row", [new FunctionInput("path", ValueKind.Curve), new FunctionInput("peg", ValueKind.Part)],
            [Row(new Input("path")).WithArgument("shape", new Input("peg"))]);
        var call = Graphs.Node.Create("fn.row", 1, ("path", Ref(curve)), ("peg", Ref(peg)));
        Near(new Point3D(5, 0, 0), Assert.IsType<PartValue>(await Last(Linked(block, curve, peg, call) with { Functions = [function] })).Part.Bounds().Value.Center);
    }

    [Fact]
    public async Task A_sweeps_profile_and_a_point_along_it_start_there()
    {
        var block = Block();
        var curve = OfEdges(Edges(block, Top), Upright(block, false, false));
        At(-10, -10, 5, await Last(block, curve, Node("point.along", ("curve", Ref(curve)), ("measured", Choice("distance")), ("distance", Mm(10)))));
        // A disc standing where the curve starts, left where it is, is swept the whole way round.
        var disc = Sketch("circle a (-10, 5) 1");
        var standing = Node("sketch.place", ("sketch", Ref(disc)), ("plane", PlaneOf("YZ", -20)));
        var swept = Assert.IsType<PartValue>(await Last(block, curve, disc, standing,
            Node("op.sweep", ("path", Ref(curve)), ("sketch", Ref(standing)), ("profile", Choice("where-it-is")), ("result", Choice("new")))));
        Assert.InRange(swept.Part.Volume, Math.PI * 118, Math.PI * 121);
    }

    [Fact]
    public async Task Text_round_a_closed_path_starts_there_and_reads_as_before()
    {
        var ring = Disc(20);
        Node Words(Argument path, string across, bool reverse = false) => Node("sketch.text", ("text", new Literal(new TextValue("I"))), ("size", Mm(4)), ("lies", Choice("path")),
            ("path", path), ("across", Choice(across)), ("reverse", new Literal(new BooleanValue(reverse))));
        static Point3D Middle(Value v) => (v as SketchValue ?? throw new Xunit.Sdk.XunitException($"{(v as ErrorValue)?.Message}")).Sketch.Bounds().Value.Center;
        // A curve with no Start is as the sketch itself: about the top, outside.
        var plain = OfEdges(Ref(ring));
        var top = Middle(await Last(ring, Words(Ref(ring), "centre")));
        Near(top, Middle(await Last(ring, plain, Words(Ref(plain), "centre"))));
        Assert.True(top.Y > 20);
        // From the left, it stands there: outside it, and inside it the other way.
        var left = OfEdges(Ref(ring), Vector(-20, 0, 0));
        var outside = Middle(await Last(ring, left, Words(Ref(left), "centre")));
        Assert.True(outside.X < -20 && Math.Abs(outside.Y) < 0.1, $"{outside}");
        var inside = Middle(await Last(ring, left, Words(Ref(left), "centre", reverse: true)));
        Assert.True(inside.X > -20 && inside.X < -15 && Math.Abs(inside.Y) < 0.1, $"{inside}");
        // On a sketch on another plane, it is on that plane. An edge of a solid is on none known.
        var lifted = Node("sketch.place", ("sketch", Ref(ring)), ("plane", PlaneOf("XZ", 7)));
        var there = OfEdges(Ref(lifted), Vector(-20, -7, 0));
        var stood = Middle(await Last(ring, lifted, there, Words(Ref(there), "centre")));
        Assert.True(stood.X < -20 && Math.Abs(stood.Y + 7) < 1e-6 && Math.Abs(stood.Z) < 0.1, $"{stood}");
        var pin = Pin(40, 5);
        var rim = OfEdges(Edges(pin, Top));
        Assert.Equal("swarf.text-path", ErrorOf(await Last(pin, rim, Words(Ref(rim), "centre"))).Code);
    }

    // ----- Edits, loops, groups and steps left out

    private static async Task<Value> Edited(Node[] made, Node node, string input, Argument to)
    {
        var settled = await Filled(Linked(made));
        Assert.Empty((await new Evaluator().Evaluate(settled, TestContext.Current.CancellationToken))[made[^1].Id].Warnings);
        return await Last(settled.Replace(settled[node.Id].WithArgument(input, to)));
    }

    [Fact]
    public async Task The_start_stays_at_its_corner_through_edits_and_says_nothing()
    {
        var block = Block();
        var turned = Turned(block, "Z", 0);
        Node[] made = [block, turned, OfEdges(Edges(turned, Top), Upright(turned, false, false))];
        var longer = await Edited(made, block, "length", Mm(90));
        Starts(longer, (-45, -10, 5), (1, 0, 0));
        Assert.Empty(longer.Warnings);
        // Where a point moved the start, that is what was asked: only which way round it goes is the rule's to remember.
        var at = Node("value.vector", ("x", Mm(20)), ("y", Mm(10)), ("z", Mm(5)));
        var slid = await Edited([block, at, OfEdges(Edges(block, Top), Ref(at))], at, "x", Mm(-20));
        Starts(slid, (-20, 10, 5), (0, -1, 0));
        Assert.Empty(slid.Warnings);
        // Moved off the curve by an edit, it is an error, not the rule's start.
        Assert.Equal("swarf.start-off-curve", ErrorOf(await Edited([block, at, OfEdges(Edges(block, Top), Ref(at))], at, "x", Mm(-21))).Code);
    }

    [Fact]
    public async Task A_loop_turned_over_that_goes_the_other_way_round_says_so_though_its_start_was_given()
    {
        var block = Block();
        var tipped = Turned(block, "X", 0);
        // The same face, by where it started: the block's own, then turned over.
        var face = ".Numbered(" + string.Join(", ", TopNumbers(_ => true)) + ")";
        var upright = Edges(tipped, $".Numbered({UprightNumber()})");
        var made = new[] { block, tipped, OfEdges(Edges(tipped, face), upright) };
        var settled = await Filled(Linked(made));
        var value = (await new Evaluator().Evaluate(settled.Replace(settled[tipped.Id].WithArgument("angle", Deg(170))), TestContext.Current.CancellationToken))[made[^1].Id];
        var said = value.Warnings.Where(w => w.Code == BuiltIn.SelectionChanged && w.Message.StartsWith("The loop", StringComparison.Ordinal)).ToList();
        Assert.Contains("way round", Assert.Single(said).Message, StringComparison.Ordinal);
    }

    // ----- A part turned, mirrored and resized under a start picked by rule

    // A block, with a hole by the corner picked or without, turned by nothing, and a curve round its top.
    private static (Node[] Made, Node Block, Node Turn) Plate(bool hole, Func<Node, Argument?> start)
    {
        var block = Block();
        var (pin, off) = (Pin(4, 50), Node("op.move", ("shape", new Input("")), ("by", Vector(-6, -5, 0))));
        off = off.WithArgument("shape", Ref(pin));
        var cut = Node("op.cut", ("target", Ref(block)), ("tool", Ref(off)));
        var turn = Turned(hole ? cut : block, "Z", 0);
        var curve = OfEdges(Edges(turn, Top + (hole ? ".Where(GeomType.Line)" : "")), start(turn));
        return (hole ? [block, pin, off, cut, turn, curve] : [block, turn, curve], block, turn);
    }

    // After an edit: the value, all three ways, and what is said of the loop and where it starts.
    private static async Task<(Value Value, string? Said)> After(Node[] made, params (Node Node, string Input, Argument To)[] edits)
    {
        var settled = await Filled(Linked(made));
        Assert.Empty((await new Evaluator().Evaluate(settled, TestContext.Current.CancellationToken))[made[^1].Id].Warnings);
        foreach (var (node, input, to) in edits)
        {
            settled = settled.Replace(settled[node.Id].WithArgument(input, to));
        }

        var value = await Last(settled);
        return (value, value.Warnings.SingleOrDefault(w => w.Code == BuiltIn.SelectionChanged && w.Message.StartsWith("The loop", StringComparison.Ordinal))?.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_start_picked_by_rule_says_so_when_a_turn_puts_it_at_another_corner(bool hole)
    {
        var picked = (Node of) => (Argument?)Upright(of, false, false);
        foreach (var degrees in new[] { 30, 90, 180, 270 })
        {
            foreach (var length in degrees == 30 ? new[] { 40 } : [40, 90])
            {
                var (made, block, turn) = Plate(hole, picked);
                var (value, said) = await After(made, (turn, "angle", Deg(degrees)), (block, "length", Mm(length)));
                // The corner picked went round with the part; the rule finds the one now to the front and left.
                var angle = degrees * Math.PI / 180;
                var (x, y) = (-length / 2.0, -10.0);
                var gone = new Point3D(x * Math.Cos(angle) - y * Math.Sin(angle), x * Math.Sin(angle) + y * Math.Cos(angle), 5);
                Assert.True(gone.DistanceTo(Curve(value).Start) > 1, $"{degrees}, {length}");
                Assert.True(said?.Contains("can't be told", StringComparison.Ordinal), $"{degrees}, {length}: {said ?? "nothing said"}");
            }
        }

        // Turned over, other edges are where the loop was, and the corner picked is below.
        foreach (var axis in new[] { "X", "Y" })
        {
            var (made, block, turn) = Plate(hole, picked);
            Assert.Contains("can't be told", (await After(made, (turn, "axis", AxisOf(axis)), (turn, "angle", Deg(180)))).Said, StringComparison.Ordinal);
            (made, block, turn) = Plate(hole, picked);
            Assert.Contains("can't be told", (await After(made, (turn, "axis", AxisOf(axis)), (turn, "angle", Deg(180)), (block, "length", Mm(90)))).Said, StringComparison.Ordinal);
        }
    }

    // With no Start the rule goes by place, so where a part turned over leaves the outline exactly where it was, the start and all that is
    // made along it are where they were too, and nothing is said (owner, 22 December 2026). Where the outline moved, it is said.
    [Theory]
    [InlineData("X", false)]
    [InlineData("Y", false)]
    [InlineData("XY", false)]
    [InlineData("X", true)]
    [InlineData("Y", true)]
    public async Task A_curve_given_no_start_says_nothing_of_a_part_turned_over_onto_itself_and_says_so_where_its_outline_moved(string over, bool off)
    {
        foreach (var hole in new[] { false, true })
        {
            var made = Plate(hole, _ => null).Made[..^1];
            made = off ? [.. made, Moved(made[^1], 7, 3, 0)] : made;
            var turn = (over == "XY" ? Node("op.mirror", ("shape", Ref(made[^1])), ("plane", PlaneOf(over)), ("result", Choice("new"))) : Turned(made[^1], over, 180)) with { Suppressed = true };
            var rim = Edges(turn, Top + (hole ? ".Where(GeomType.Line)" : ""));
            var curve = OfEdges(rim);
            var point = Node("point.along", ("curve", rim), ("measured", Choice("part")), ("part", Plain(0.1)));
            var settled = await Filled(Linked([.. made, turn, point, curve]));
            var was = await new Evaluator().Evaluate(settled, TestContext.Current.CancellationToken);
            var turned = settled.Replace(settled[turn.Id] with { Suppressed = false });
            var now = await new Evaluator().Evaluate(turned, TestContext.Current.CancellationToken);
            await Last(turned);
            var (from, to) = ((VectorValue)was[point.Id], (VectorValue)now[point.Id]);
            var still = Curve(was[curve.Id]).Start.DistanceTo(Curve(now[curve.Id]).Start) + (from.ToVector() - to.ToVector()).Magnitude < 1e-6;
            Assert.Equal(!off, still);
            Assert.All([curve, point], n => Assert.Equal(off, now[n.Id].Warnings.Any(w => w.Code == BuiltIn.SelectionChanged && w.Message.StartsWith("The loop", StringComparison.Ordinal))));
        }
    }

    [Theory]
    [InlineData("YZ")]
    [InlineData("XZ")]
    [InlineData("XY")]
    public async Task A_start_picked_by_rule_says_so_when_the_part_is_mirrored(string plane)
    {
        foreach (var hole in new[] { true, false })
        {
            // Left out, the mirror hands on the part; put back, it is the part mirrored.
            var made = Plate(hole, _ => null).Made[..^1];
            var mirror = Node("op.mirror", ("shape", Ref(made[^1])), ("plane", PlaneOf(plane)), ("result", Choice("new"))) with { Suppressed = true };
            var curve = OfEdges(Edges(mirror, Top + (hole ? ".Where(GeomType.Line)" : "")), Upright(mirror, false, false));
            var settled = await Filled(Linked([.. made, mirror, curve]));
            Assert.Empty((await new Evaluator().Evaluate(settled, TestContext.Current.CancellationToken))[curve.Id].Warnings);
            var value = await Last(settled.Replace(settled[mirror.Id] with { Suppressed = false }));
            Assert.Contains(value.Warnings, w => w.Code == BuiltIn.SelectionChanged && w.Message.StartsWith("The loop still starts", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task A_start_picked_by_rule_that_is_still_its_corner_says_nothing()
    {
        foreach (var hole in new[] { true, false })
        {
            foreach (var edit in new Func<Node, Node, (Node, string, Argument)[]>[]
            {
                (block, turn) => [(turn, "angle", Deg(360))],
                (block, turn) => [(block, "length", Mm(90))],
                (block, turn) => [(block, "length", Mm(18))],
                (block, turn) => [(block, "length", Mm(20)), (block, "width", Mm(40))],
                (block, turn) => [(block, "height", Mm(30))],
            })
            {
                var (made, block, turn) = Plate(hole, of => Upright(of, false, false));
                Assert.Null((await After(made, edit(block, turn))).Said);
            }

            // Holes cut in the part number its edges afresh, and move nothing.
            foreach (var (height, x, y, z) in new[] { (50, 0, 0, 0), (10, 3, 4, 5), (10, 0, 0, 5), (10, 0, 0, -5) })
            {
                var plate = Plate(hole, _ => null).Made[..^1];
                var (pin, line) = (Pin(3, height), Top + ".Where(GeomType.Line)");
                var at = Moved(pin, x, y, z);
                var cut = Node("op.cut", ("target", Ref(plate[^1])), ("tool", Ref(at))) with { Suppressed = true };
                var curve = OfEdges(Edges(cut, line), Upright(cut, false, false));
                var settled = await Filled(Linked([.. plate, pin, at, cut, curve]));
                var value = await Last(settled.Replace(settled[cut.Id] with { Suppressed = false }));
                Starts(value, (-20, -10, 5), (1, 0, 0));
                Assert.DoesNotContain(value.Warnings, w => w.Message.StartsWith("The loop", StringComparison.Ordinal));
            }
        }
    }

    [Fact]
    public async Task A_point_typed_stays_where_it_was_typed_and_says_nothing()
    {
        foreach (var hole in new[] { true, false })
        {
            var (made, block, turn) = Plate(hole, _ => Vector(-20, -10, 5));
            var (value, said) = await After(made, (turn, "angle", Deg(180)));
            Starts(value, (-20, -10, 5), (1, 0, 0));
            Assert.Null(said);
            (made, block, turn) = Plate(hole, _ => Vector(-20, -10, 5));
            (value, said) = await After(made, (block, "length", Mm(90)));
            Starts(value, (-20, -10, 5), (1, 0, 0)); // part-way along the longer side now
            Assert.Null(said);
        }
    }

    // ----- A sweep that starts near a corner

    [Theory]
    [InlineData("round")]
    [InlineData("mitred")]
    public async Task A_sweep_that_starts_too_near_a_corner_says_how_far_off_to_start(string corners)
    {
        var block = Block();
        Node[] From(double x, Node sketch)
        {
            var curve = OfEdges(Edges(block, Top), Vector(x, -10, 5));
            return [block, curve, sketch, Node("op.sweep", ("path", Ref(curve)), ("sketch", Ref(sketch)), ("profile", Choice("at-start")), ("corners", Choice(corners)), ("result", Choice("new")))];
        }

        var disc = Disc(1);
        foreach (var x in new[] { -19.5, 19.1, 19.9989 })
        {
            var error = ErrorOf(await Last(From(x, disc)));
            Assert.Equal("modeling.sweep-corner-too-tight", error.Code);
            Assert.Contains($"starts {NumberValue.Format(20 - Math.Abs(x))} mm from one of its corners", error.Message, StringComparison.Ordinal);
            Assert.Contains("at the corner itself, or at least 1.01 mm from it", error.Try, StringComparison.Ordinal);
        }

        // What it says to do works: at the corner, and that far from it.
        var whole = Assert.IsType<PartValue>(await Last(From(-20, disc))).Part.Volume;
        foreach (var x in new[] { -18.99, 18.99, 0 })
        {
            Assert.Equal(whole, Assert.IsType<PartValue>(await Last(From(x, disc))).Part.Volume, whole * 1e-4);
        }

        // A square one too, whose way round matters.
        var square = Rect(1.5, 1.5);
        whole = Assert.IsType<PartValue>(await Last(From(-20, square))).Part.Volume;
        Assert.Equal(whole, Assert.IsType<PartValue>(await Last(From(0, square))).Part.Volume, whole * 1e-3);

        // Too large for the path wherever it starts: starting elsewhere wouldn't help, so isn't said.
        Assert.DoesNotContain("Start", ErrorOf(await Last(From(-19, Disc(12)))).Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_point_off_an_open_curve_is_asked_for_at_one_of_its_ends()
    {
        var line = Line((0, 0, 0), (10, 0, 0), (10, 10, 0));
        var error = await Refused("swarf.start-off-curve", "one of its ends", line, OfEdges(Ref(line), Vector(5, 3, 0)));
        Assert.StartsWith("Give one of its ends", error.Try, StringComparison.Ordinal);
    }

    private static IEnumerable<int> TopNumbers(Func<Edge, bool> which) => new Box(40, 20, 10).Edges().Select((e, k) => (e, k)).Where(x => x.e.StartPoint().Z > 4 && x.e.EndPoint().Z > 4 && which(x.e)).Select(x => x.k);

    private static int UprightNumber() => new Box(40, 20, 10).Edges().Select((e, k) => (e, k))
        .First(x => Math.Abs(x.e.StartPoint().Z - x.e.EndPoint().Z) > 1 && x.e.StartPoint() is { X: < 0, Y: < 0 }).k;

    [Fact]
    public async Task In_a_loop_a_group_and_after_a_step_left_out_it_starts_where_it_is_told()
    {
        // Each pass starts its curve 10 mm further along a line of pegs' path, and joins the pegs.
        var block = Block();
        var peg = Box(1, 1, 1);
        var none = Node("value.list");
        var loop = Node("flow.repeat", ("count", Plain(3)), ("from", Ref(none)));
        var at = Node("value.vector", ("x", Expression(new LoopVariable(loop.Id), "×", Mm(5))), ("y", Mm(-10)), ("z", Mm(5)));
        var curve = OfEdges(Edges(block, Top), Ref(at));
        var end = Node("point.along", ("curve", Ref(curve)), ("measured", Choice("distance")), ("distance", Mm(2)));
        loop = loop.WithBlocks(Graphs.Block.Of("body", at, curve, end, Node("list.push", ("list", Ref(loop)), ("item", Ref(end)))));
        var points = Assert.IsType<ListValue>(await Last(block, none, loop)).Items.Cast<VectorValue>().ToList();
        Assert.Equal([2.0, 7.0, 12.0], points.Select(p => Math.Round(p.X, 6)));

        var inside = OfEdges(Edges(block, Top), Upright(block, false, false)).Named("rail");
        var group = Graphs.Node.Create(Flow.Group, 1).WithName("frame").WithBlocks(Graphs.Block.Of("nodes", inside));
        At(-10, -10, 5, await Last(block, group, Node("point.along", ("curve", new PathReference(Ref(group), [new NameStep("rail")])), ("measured", Choice("distance")), ("distance", Mm(10)))));

        // A Move that is left out hands on the block, and the corner is the block's.
        var moved = Moved(block, 7, 0, 0) with { Suppressed = true };
        Starts(await Last(block, moved, OfEdges(Edges(moved, Top), Upright(moved, false, false))), (-20, -10, 5), (1, 0, 0));
        // The point it starts at left out is no start: it isn't the rule's instead.
        var point = Node("value.vector", ("x", Mm(-20)), ("y", Mm(-10)), ("z", Mm(5))) with { Suppressed = true };
        var off = OfEdges(Edges(block, Top), Ref(point));
        var value = (await new Evaluator().Evaluate(Linked(block, point, off), TestContext.Current.CancellationToken))[off.Id];
        Assert.False(value is CurveValue, $"{value}");
    }
}
