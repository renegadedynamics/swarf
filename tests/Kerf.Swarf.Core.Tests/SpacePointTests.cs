using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.BothWays;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Points taken from geometry (step 10 of docs/kerf-features.md): part-way along an edge or a curve, by its true length and
/// from a start Swarf states; and where one meets a face, never picked without a word where there are several. Places by
/// hand, in the graph, the graph reopened and the C# it exports.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(14, "Many points, each found by hand, in the graph and in compiled C#: up to 14 s a case, 1 min 45 s in all on a loaded machine (25 December 2026).")]
public sealed class SpacePointTests
{
    private static Node Block() => Box(40, 20, 10).Named("block");

    private static Selector Edges(Node of, string steps) => Select("select.edges", Ref(of), steps);

    private static Selector Faces(Node of, string steps) => Select("select.faces", Ref(of), steps);

    private static Node Along(Argument curve, double part, bool reverse = false) =>
        Node("point.along", ("curve", curve), ("measured", Choice("part")), ("part", Plain(part)), ("reverse", new Literal(new BooleanValue(reverse))));

    private static Node Off(Argument curve, double distance, bool reverse = false) =>
        Node("point.along", ("curve", curve), ("measured", Choice("distance")), ("distance", Mm(distance)), ("reverse", new Literal(new BooleanValue(reverse))));

    private static Node Meeting(Argument curve, Argument face, string which = "only", double? number = null) =>
        number is { } n ? Node("point.meeting", ("curve", curve), ("face", face), ("which", Choice(which)), ("number", Plain(n)))
        : Node("point.meeting", ("curve", curve), ("face", face), ("which", Choice(which)));

    private const string Top = ".GroupBy(Axis.Z).Last()";

    // The block's upright edge at +X, +Y; its top edge along X at +Y; its top edge along Y at +X.
    private const string Upright = ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()";
    private const string TopAlongX = ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()";
    private const string TopAlongY = ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()";

    // A node in the block's place that holds the same edges made another way, some running the other way.
    private static Node[] Ways(int way)
    {
        var block = Block();
        return way switch
        {
            0 => [block],
            1 => [block, Node("op.mirror", ("shape", Ref(block)), ("plane", PlaneOf("YZ")), ("result", Choice("new")))],
            2 => [block, Node("op.rotate", ("shape", Ref(block)), ("axis", AxisOf("Z")), ("angle", Deg(180)))],
            3 => [block, Node("op.rotate", ("shape", Ref(block)), ("axis", AxisOf("X")), ("angle", Deg(180)))],
            _ => [Rect(40, 20) is var r ? r : r, Node("op.extrude", ("profile", Ref(r)), ("distance", Mm(10)), ("extent", Choice("symmetric")), ("result", Choice("new")))],
        };
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task An_edge_starts_at_its_lower_end_or_its_end_towards_minus_x_or_y_however_it_was_made(int way)
    {
        var made = Ways(way);
        At(20, 10, -2.5, await Last([.. made, Along(Edges(made[^1], Upright), 0.25)]));
        At(-10, 10, 5, await Last([.. made, Along(Edges(made[^1], TopAlongX), 0.25)]));
        At(20, -5, 5, await Last([.. made, Along(Edges(made[^1], TopAlongY), 0.25)]));
        At(20, 5, 5, await Last([.. made, Along(Edges(made[^1], TopAlongY), 0.25, reverse: true)]));
    }

    [Fact]
    public async Task Its_ends_are_nought_and_one_and_a_distance_is_from_its_start()
    {
        var block = Block();
        At(-20, 10, 5, await Last(block, Along(Edges(block, TopAlongX), 0)));
        At(20, 10, 5, await Last(block, Along(Edges(block, TopAlongX), 1)));
        At(-17, 10, 5, await Last(block, Off(Edges(block, TopAlongX), 3)));
        At(17, 10, 5, await Last(block, Off(Edges(block, TopAlongX), 3, reverse: true)));
        At(20, 10, 5, await Last(block, Off(Edges(block, TopAlongX), 40)));
        At(-20, 10, 5, await Last(block, Off(Edges(block, TopAlongX), 0)));
    }

    [Fact]
    public async Task Past_its_end_is_refused_with_its_length()
    {
        var block = Block();
        var error = ErrorOf(await Last(block, Off(Edges(block, TopAlongX), 40.5)));
        Assert.Equal(("swarf.past-the-end", "distance"), (error.Code, error.Input));
        Assert.Equal("The curve is 40 mm long, so 40.5 mm along it is past its end.", error.Message);
        // By a hair: two figures that read differently.
        Assert.Equal("The curve is 40 mm long, so 40.00001 mm along it is past its end.", ErrorOf(await Last(block, Off(Edges(block, TopAlongX), 40.00001))).Message);
        Assert.Equal("The curve is 40 mm long, so 40.000002 mm along it is past its end.", ErrorOf(await Last(block, Off(Edges(block, TopAlongX), 40.0000015))).Message);
        Assert.Equal("swarf.wrong-argument", ErrorOf(await Last(block, Off(Edges(block, TopAlongX), -1))).Code);
        Assert.Equal("swarf.wrong-argument", ErrorOf(await Last(block, Along(Edges(block, TopAlongX), 1.01))).Code);
    }

    [Fact]
    public async Task Edges_that_join_are_one_curve_measured_right_along_it()
    {
        // The top edges at +Y (40 long) and +X (20): 60 in all, from (-20, 10) to (20, -10), whichever is picked first.
        var block = Block();
        var solid = Assert.IsType<PartValue>(await Last(block)).Part;
        var all = solid.Edges();
        int Number(double x, double y) => Enumerable.Range(0, all.Count).Single(k => all[k].Center() is var c && Math.Abs(c.X - x) + Math.Abs(c.Y - y) + Math.Abs(c.Z - 5) < 1e-6);
        var (long_, across) = (Number(0, 10), Number(20, 0));
        foreach (var steps in new[] { $".Numbered({long_}, {across})", $".Numbered({across}, {long_})" })
        {
            At(-20, 10, 5, await Last(block, Along(Edges(block, steps), 0)));
            At(10, 10, 5, await Last(block, Along(Edges(block, steps), 0.5)));
            At(20, 5, 5, await Last(block, Off(Edges(block, steps), 45)));
            At(20, -5, 5, await Last(block, Off(Edges(block, steps), 5, reverse: true)));
        }
    }

    [Fact]
    public async Task A_closed_run_of_edges_starts_furthest_along_x_then_y_and_runs_anticlockwise_from_above()
    {
        // 120 round, from (20, 10): 30 along is (-10, 10).
        var block = Block();
        foreach (var steps in new[] { Top, ".GroupBy(Axis.Z).First()" })
        {
            var z = steps == Top ? 5 : -5;
            At(20, 10, z, await Last(block, Along(Edges(block, steps), 0)));
            At(-10, 10, z, await Last(block, Along(Edges(block, steps), 0.25)));
            At(20, 10, z, await Last(block, Along(Edges(block, steps), 1)));
            At(20, -10, z, await Last(block, Off(Edges(block, steps), 20, reverse: true)));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(37)]
    [InlineData(180)]
    public async Task A_circle_starts_at_its_point_furthest_along_x_wherever_its_seam_is(double turned)
    {
        var pin = Node("part.cylinder", ("diameter", Mm(16)), ("height", Mm(30)));
        var spun = Node("op.rotate", ("shape", Ref(pin)), ("axis", AxisOf("Z")), ("angle", Deg(turned)));
        foreach (var steps in new[] { ".GroupBy(Axis.Z).Last()", ".GroupBy(Axis.Z).First()" })
        {
            var z = steps.Contains("Last", StringComparison.Ordinal) ? 30 : 0;
            At(8, 0, z, await Last(pin, spun, Along(Edges(spun, steps), 0)));
            At(0, 8, z, await Last(pin, spun, Along(Edges(spun, steps), 0.25)));
            At(0, -8, z, await Last(pin, spun, Along(Edges(spun, steps), 0.25, reverse: true)));
        }
    }

    [Fact]
    public async Task On_a_part_turned_on_its_side_it_is_told_from_where_the_edge_lies_now()
    {
        // Lying along Y, its rims face along Y: from +X, up and over (anticlockwise seen from +Y is down first).
        var pin = Node("part.cylinder", ("diameter", Mm(16)), ("height", Mm(30)));
        var lying = Node("op.rotate", ("shape", Ref(pin)), ("axis", AxisOf("X")), ("angle", Deg(90)));
        At(8, 0, 0, await Last(pin, lying, Along(Edges(lying, ".GroupBy(Axis.Y).Last()"), 0)));
        At(0, 0, -8, await Last(pin, lying, Along(Edges(lying, ".GroupBy(Axis.Y).Last()"), 0.25)));
        // Along X, furthest along +X is the whole rim, so from +Y; anticlockwise seen from +X is up first.
        var across = Node("op.rotate", ("shape", Ref(pin)), ("axis", AxisOf("Y")), ("angle", Deg(90)));
        At(30, 8, 0, await Last(pin, across, Along(Edges(across, ".GroupBy(Axis.X).Last()"), 0)));
        At(30, 0, 8, await Last(pin, across, Along(Edges(across, ".GroupBy(Axis.X).Last()"), 0.25)));
    }

    [Fact]
    public async Task A_loop_whose_furthest_point_is_part_way_round_an_arc_starts_there()
    {
        // A slot's top rim, its ends half circles of radius 5 about (±10, 0): furthest along +X at (15, 0).
        var slot = Sketch(Sketching.Starters.Slot(20, 5));
        var bar = Node("op.extrude", ("profile", Ref(slot)), ("distance", Mm(4)), ("result", Choice("new")));
        At(15, 0, 4, await Last(slot, bar, Along(Edges(bar, Top), 0)));
        // A quarter of the way round, 10 + 2.5π along: past the quarter circle (2.5π) and 10 along the straight, at x = 0.
        At(0, 5, 4, await Last(slot, bar, Along(Edges(bar, Top), 0.25)));
        At(0, -5, 4, await Last(slot, bar, Along(Edges(bar, Top), 0.75)));
    }

    [Fact]
    public async Task Edges_that_branch_or_dont_join_are_refused_saying_where()
    {
        var block = Block();
        var branch = ErrorOf(await Last(block, Along(Edges(block, ""), 0.5)));
        Assert.Equal(("swarf.not-one-curve", "curve"), (branch.Code, branch.Input));
        Assert.Contains("three or more ends meet there", branch.Message, StringComparison.Ordinal);
        var apart = ErrorOf(await Last(block, Along(Edges(block, ".ParallelTo(Axis.Z)"), 0.5)));
        Assert.Contains("The edges make 4 separate pieces, not one curve: the nearest ends of the first and another are 20 mm apart", apart.Message, StringComparison.Ordinal);
        var pin = Node("part.cylinder", ("diameter", Mm(16)), ("height", Mm(30)));
        Assert.Contains("The edges make 2 separate pieces", ErrorOf(await Last(pin, Along(Edges(pin, ".Where(GeomType.Circle)"), 0.5))).Message, StringComparison.Ordinal);
        Assert.Contains("branch at", ErrorOf(await Last(pin, Along(Edges(pin, ""), 0.5))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_helix_runs_from_its_foot_and_a_sketchs_curves_from_where_the_first_was_drawn()
    {
        var helix = Node("curve.helix", ("pitch", Mm(10)), ("height", Mm(20)), ("diameter", Mm(16)));
        At(8, 0, 0, await Last(helix, Along(Ref(helix), 0)));
        At(-8, 0, 15, await Last(helix, Along(Ref(helix), 0.75)));
        At(-8, 0, 5, await Last(helix, Along(Ref(helix), 0.75, reverse: true)));

        // Drawn from the right: it starts there, though a picked edge would start at the left.
        var line = Sketch("line path (30, 0) (0, 0)\nfix path.start\nfix path.end");
        At(30, 0, 0, await Last(line, Along(Ref(line), 0)));
        At(20, 0, 0, await Last(line, Off(Ref(line), 10)));
    }

    [Fact]
    public async Task A_sketch_of_one_closed_shape_is_its_outline_and_of_several_is_refused()
    {
        var rectangle = Rect(40, 20);
        At(20, 10, 0, await Last(rectangle, Along(Ref(rectangle), 0)));
        At(-10, 10, 0, await Last(rectangle, Along(Ref(rectangle), 0.25)));
        var two = Sketch("circle a (0, 0) 5\ncircle b (30, 0) 5");
        Assert.Contains("2 shapes and no open curves", ErrorOf(await Last(two, Along(Ref(two), 0.5))).Message, StringComparison.Ordinal);
        var empty = Sketch("");
        Assert.Equal("swarf.not-one-curve", ErrorOf(await Last(empty, Along(Ref(empty), 0.5))).Code);
    }

    [Fact]
    public async Task It_goes_where_a_point_is_taken()
    {
        var block = Block();
        var middle = Along(Edges(block, TopAlongX), 0.5).Named("middle");
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(6))).Named("pin");
        var moved = Assert.IsType<PartValue>(await Last(block, middle, pin, Node("op.move", ("shape", Ref(pin)), ("by", Ref(middle)))));
        Near(new(0, 10, 8), moved.Part.Center());

        // A hole at a point in the middle of the top: half way between the ends of a line across it.
        var across = Sketch("line path (-20, 0) (20, 0)\nfix path.start\nfix path.end");
        var placed = Node("sketch.place", ("sketch", Ref(across)), ("plane", PlaneOf("XY", 5)));
        var centre = Along(Ref(placed), 0.5).Named("centre");
        var hole = Node("op.hole", ("at", Ref(centre)), ("target", Ref(block)), ("kind", Choice("plain")), ("size", Choice("custom")), ("diameter", Mm(6)), ("extent", Choice("through")));
        var drilled = Assert.IsType<PartValue>(await Last(block, across, placed, centre, hole));
        Assert.Equal(40 * 20 * 10 - Math.PI * 9 * 10, drilled.Part.Volume, 4);

        var axis = Assert.IsType<AxisValue>(await Last(block, middle, Node("axis.through", ("axis", AxisOf("Z")), ("point", Ref(middle)))));
        Near(new(0, 10, 5), axis.Axis.Origin);
    }

    [Fact]
    public async Task In_a_loop_its_part_can_come_from_the_pass()
    {
        // Four points along a 40 mm edge, 10 apart, as a list.
        var block = Block();
        var start = Node("value.list");
        var loop = Node("flow.repeat", ("count", Plain(4)), ("from", Ref(start)));
        var point = Node("point.along", ("curve", Edges(block, TopAlongX)), ("measured", Choice("distance")), ("distance", Expression(new LoopVariable(loop.Id), "×", Mm(10))));
        loop = loop.WithBlocks(Graphs.Block.Of("body", point, Node("list.push", ("list", Ref(loop)), ("item", Ref(point)))));
        var list = Assert.IsType<ListValue>(await Last(block, start, loop));
        Assert.Equal(["(-20, 10, 5) mm", "(-10, 10, 5) mm", "(0, 10, 5) mm", "(10, 10, 5) mm"], list.Items.Select(i => i.Summary));
    }

    // ----- Where a curve meets a face

    // A plate 40 × 40 × 4 about the origin, and a thin post through it, from z = -10 to 10, its middle at (6, 6).
    private static Node[] PostThroughPlate(double x = 6, double y = 6, double length = 20)
    {
        var plate = Box(40, 40, 4).Named("plate");
        var post = Box(2, 2, length);
        return [plate, post, Node("op.move", ("shape", Ref(post)), ("by", Vector(x, y, 0))).Named("moved")];
    }

    [Fact]
    public async Task An_edge_through_a_face_meets_it_at_a_point()
    {
        var made = PostThroughPlate();
        At(7, 7, 2, await Last([.. made, Meeting(Edges(made[2], Upright), Faces(made[0], Top))]));
        At(7, 7, -2, await Last([.. made, Meeting(Edges(made[2], Upright), Faces(made[0], ".GroupBy(Axis.Z).First()"))]));
    }

    [Fact]
    public async Task One_that_ends_on_the_face_meets_it_there_with_nothing_said()
    {
        var plate = Box(40, 40, 4);
        var post = Node("part.box", ("length", Mm(2)), ("width", Mm(2)), ("height", Mm(9)));
        var standing = Node("op.move", ("shape", Ref(post)), ("by", Vector(0, 0, 2)));
        var value = await Last(plate, post, standing, Meeting(Edges(standing, Upright), Faces(plate, Top)));
        At(1, 1, 2, value);
        Assert.Empty(value.Warnings);
    }

    [Fact]
    public async Task One_that_misses_is_refused()
    {
        var beside = PostThroughPlate(x: 30);
        var error = ErrorOf(await Last([.. beside, Meeting(Edges(beside[2], Upright), Faces(beside[0], Top))]));
        Assert.Equal(("swarf.no-meeting", "face"), (error.Code, error.Input));
        // Short of the face: its line would reach it, and isn't carried on to.
        var shorter = PostThroughPlate(length: 2);
        Assert.Equal("swarf.no-meeting", ErrorOf(await Last([.. shorter, Meeting(Edges(shorter[2], Upright), Faces(shorter[0], Top))])).Code);
    }

    [Fact]
    public async Task One_that_lies_in_the_face_is_refused_saying_from_where_to_where()
    {
        var block = Block();
        var error = ErrorOf(await Last(block, Meeting(Edges(block, TopAlongX), Faces(block, Top))));
        Assert.Equal("swarf.edge-in-face", error.Code);
        Assert.Contains("(-20, 10, 5) mm", error.Message, StringComparison.Ordinal);
        Assert.Contains("(20, 10, 5) mm", error.Message, StringComparison.Ordinal);
    }

    // A bar along X through a pin of radius 8 standing about the origin: its edges cross the pin's side twice.
    private static Node[] BarThroughPin(double y = 0)
    {
        var pin = Node("part.cylinder", ("diameter", Mm(16)), ("height", Mm(30))).Named("pin");
        var bar = Box(60, 2, 2);
        return [pin, bar, Node("op.move", ("shape", Ref(bar)), ("by", Vector(0, y - 1, 14))).Named("bar")];
    }

    private const string Side = ".Where(GeomType.Cylinder)";

    [Fact]
    public async Task One_that_crosses_twice_says_so_until_told_which()
    {
        var made = BarThroughPin();
        var (edge, side) = (Edges(made[2], TopAlongX), Faces(made[0], Side));
        var error = ErrorOf(await Last([.. made, Meeting(edge, side)]));
        Assert.Equal(("swarf.several-meetings", "which"), (error.Code, error.Input));
        Assert.Equal("The curve meets the face twice: 1 at (-8, 0, 15) mm; 2 at (8, 0, 15) mm, counted from the curve's start at (-30, 0, 15) mm.", error.Message);
        At(-8, 0, 15, await Last([.. made, Meeting(edge, side, "first")]));
        At(8, 0, 15, await Last([.. made, Meeting(edge, side, "last")]));
        At(8, 0, 15, await Last([.. made, Meeting(edge, side, "number", 2)]));
        var third = ErrorOf(await Last([.. made, Meeting(edge, side, "number", 3)]));
        Assert.Equal(("swarf.no-such-meeting", "number"), (third.Code, third.Input));
        Assert.Equal("swarf.no-such-meeting", ErrorOf(await Last([.. made, Meeting(edge, side, "number", 1.5)])).Code);
    }

    [Fact]
    public async Task One_that_only_touches_is_used_with_a_warning()
    {
        var made = BarThroughPin(y: 8);
        var value = await Last([.. made, Meeting(Edges(made[2], TopAlongX), Faces(made[0], Side))]);
        // A tangent runs within a micron of the side for some eight, so Kerf's place along it is as near as that.
        Near(new(0, 8, 15), value is VectorValue v ? new(v.X, v.Y, v.Z) : throw new Xunit.Sdk.XunitException(value.ToString()), 1e-2);
        Assert.Equal(BuiltIn.OnlyTouches, Assert.Single(value.Warnings).Code);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(5000)]
    [InlineData(50000)]
    public async Task A_tangent_of_a_pin_however_large_touches_it(double radius)
    {
        var pin = Node("part.cylinder", ("diameter", Mm(2 * radius)), ("height", Mm(30)));
        var line = Node("curve.line", ("start", Vector(-50, radius, 15)), ("end", Vector(50, radius, 15)));
        var value = await Last(pin, line, Meeting(Ref(line), Faces(pin, Side)));
        Near(new(0, radius, 15), value is VectorValue v ? new(v.X, v.Y, v.Z) : throw new Xunit.Sdk.XunitException(value.ToString()), 1e-2);
        Assert.Equal(BuiltIn.OnlyTouches, Assert.Single(value.Warnings).Code);
    }

    [Theory]
    [InlineData(0.01)]
    [InlineData(0.05)]
    [InlineData(1)]
    public async Task One_that_lies_in_the_face_is_refused_however_short(double length)
    {
        var plate = Box(40, 40, 4);
        var line = Node("curve.line", ("start", Vector(0, 0, 2)), ("end", Vector(length, 0, 2)));
        Assert.Equal("swarf.edge-in-face", ErrorOf(await Last(plate, line, Meeting(Ref(line), Faces(plate, Top)))).Code);
        // A pin's side, along one of its lines.
        var pin = Node("part.cylinder", ("diameter", Mm(16)), ("height", Mm(30)));
        var ruling = Node("curve.line", ("start", Vector(0, 8, 15)), ("end", Vector(0, 8, 15 + length)));
        Assert.Equal("swarf.edge-in-face", ErrorOf(await Last(pin, ruling, Meeting(Ref(ruling), Faces(pin, Side)))).Code);
    }

    private static Node Polyline(string ends, params (double X, double Y, double Z)[] points) =>
        Node("curve.polyline", ("points", new ArgumentList([.. points.Select(p => (Argument)Vector(p.X, p.Y, p.Z))])), ("ends", Choice(ends)));

    [Fact]
    public async Task A_corner_that_only_touches_warns_and_one_that_goes_through_does_not()
    {
        var plate = Box(40, 40, 4);
        var top = Faces(plate, Top);
        async Task<bool> Warns(params (double, double, double)[] points)
        {
            var path = Polyline("open", points);
            var value = await Last(plate, path, Meeting(Ref(path), top));
            At(0, 0, 2, value);
            return value.Warnings.Any(w => w.Code == BuiltIn.OnlyTouches);
        }

        Assert.True(await Warns((-10, 0, 12), (0, 0, 2), (10, 0, 12)));
        Assert.True(await Warns((-10, 0, -8), (0, 0, 2), (10, 0, -8)));
        Assert.False(await Warns((-10, 0, 12), (0, 0, 2), (10, 0, -8)));
        Assert.False(await Warns((-10, 0, 12), (0, 0, 2))); // ends on it
        // It touches there, goes round and comes back through the same point: one place, which it passes through; or touches again.
        Assert.False(await Warns((-10, 0, 12), (0, 0, 2), (10, 0, 12), (10, 10, 12), (0, 0, 2), (0, -10, -8)));
        Assert.False(await Warns((0, -10, -8), (0, 0, 2), (10, 10, 12), (10, 0, 12), (0, 0, 2), (-10, 0, 12)));
        Assert.True(await Warns((-10, 0, 12), (0, 0, 2), (10, 0, 12), (10, 10, 12), (0, 0, 2), (0, -10, 12)));
        // A closed one that starts at the corner that touches.
        var loop = Polyline("closed", (0, 0, 2), (10, 0, 12), (-10, 0, 12));
        var closed = await Last(plate, loop, Meeting(Ref(loop), top));
        At(0, 0, 2, closed);
        Assert.Equal(BuiltIn.OnlyTouches, Assert.Single(closed.Warnings).Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(45)]
    [InlineData(89)]
    public async Task A_rim_that_meets_a_wall_at_its_own_seam_meets_it_where_it_is(double turned)
    {
        // A wall whose side goes through (8, 0), turned about it: the rim meets it there and, by hand, at 180° + twice the turn.
        var disc = Node("part.cylinder", ("diameter", Mm(16)), ("height", Mm(30)), ("align", Choice("centre")));
        var block = Box(60, 60, 80);
        var behind = Node("op.move", ("shape", Ref(block)), ("by", Vector(0, -30, 0)));
        var spun = Node("op.rotate", ("shape", Ref(behind)), ("axis", AxisOf("Z")), ("angle", Deg(turned)));
        var wall = Node("op.move", ("shape", Ref(spun)), ("by", Vector(8, 0, 0)));
        Node[] made = [disc, block, behind, spun, wall];
        var a = turned * Math.PI / 180;
        var faces = ((PartValue)await Last(made)).Part.Faces();
        var number = Enumerable.Range(0, faces.Count).MaxBy(k => (-Math.Sin(a) * faces[k].Center().X) + (Math.Cos(a) * faces[k].Center().Y));
        var (rim, side) = (Edges(disc, Top), Faces(wall, $".Numbered({number})"));
        At(8, 0, 15, await Last([.. made, Meeting(rim, side, "first")]));
        At(-8 * Math.Cos(2 * a), -8 * Math.Sin(2 * a), 15, await Last([.. made, Meeting(rim, side, "last")]));
        Assert.Contains("meets the face twice", ErrorOf(await Last([.. made, Meeting(rim, side)])).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_closed_spline_that_starts_on_a_face_meets_it_there_and_where_it_comes_back()
    {
        var spline = Node("curve.spline", ("points", new ArgumentList([Vector(8, 0, 0), Vector(0, 8, 0), Vector(-8, 0, 0), Vector(0, -8, 0)])), ("ends", Choice("closed")));
        var block = Box(60, 60, 80);
        var wall = Node("op.move", ("shape", Ref(block)), ("by", Vector(0, -30, 0)));
        var side = Faces(wall, ".GroupBy(Axis.Y).Last()");
        At(8, 0, 0, await Last(spline, block, wall, Meeting(Ref(spline), side, "first")));
        At(-8, 0, 0, await Last(spline, block, wall, Meeting(Ref(spline), side, "last")));
    }

    [Fact]
    public async Task Several_edges_as_one_curve_meet_the_face_once_where_they_join_on_it()
    {
        // A line up to the plate's top and another on up from it: each ends on the face, at one place.
        var plate = Box(40, 40, 4);
        var path = Sketch("line low (0, -8) (0, 2)\nline high (0, 2) (5, 9)\ncoincident low.end high.start\nfix low.start\nfix low.end\nfix high.end");
        var upright = Node("sketch.place", ("sketch", Ref(path)), ("plane", PlaneOf("XZ")));
        At(0, 0, 2, await Last(plate, path, upright, Meeting(Ref(upright), Faces(plate, Top))));
        At(0, 0, -2, await Last(plate, path, upright, Meeting(Ref(upright), Faces(plate, ".GroupBy(Axis.Z).First()"))));
    }

    [Fact]
    public async Task A_helix_crosses_a_side_many_times_in_order_from_its_foot()
    {
        var helix = Node("curve.helix", ("pitch", Mm(5)), ("height", Mm(20)), ("diameter", Mm(16)));
        var wall = Box(6, 40, 60);
        var side = Faces(wall, ".GroupBy(Axis.X).Last()");
        var error = ErrorOf(await Last(helix, wall, Meeting(Ref(helix), side)));
        Assert.Contains("meets the face 8 times", error.Message, StringComparison.Ordinal);
        Assert.Contains("and 2 more", error.Message, StringComparison.Ordinal);
        var first = Assert.IsType<VectorValue>(await Last(helix, wall, Meeting(Ref(helix), side, "first")));
        Assert.True(first.Z is > 0 and < 1.25 && Math.Abs(first.X - 3) < 1e-6);
        var last = Assert.IsType<VectorValue>(await Last(helix, wall, Meeting(Ref(helix), side, "last")));
        Assert.True(last.Z is > 18 and < 20 && Math.Abs(last.X - 3) < 1e-6);
    }

    [Fact]
    public async Task A_loop_s_meetings_are_counted_from_where_the_loop_starts()
    {
        // The pin's rim, from (8, 0) anticlockwise, through a wall's side at x = 3: at +Y first, then at -Y.
        var pin = Node("part.cylinder", ("diameter", Mm(16)), ("height", Mm(30)), ("align", Choice("centre")));
        var spun = Node("op.rotate", ("shape", Ref(pin)), ("axis", AxisOf("Z")), ("angle", Deg(170)));
        var wall = Box(6, 40, 60);
        var (rim, side) = (Edges(spun, Top), Faces(wall, ".GroupBy(Axis.X).Last()"));
        var y = Math.Sqrt(64 - 9);
        At(3, y, 15, await Last(pin, spun, wall, Meeting(rim, side, "first")));
        At(3, -y, 15, await Last(pin, spun, wall, Meeting(rim, side, "last")));
    }

    [Fact]
    public async Task One_face_is_wanted_and_a_rule_that_finds_none_is_said()
    {
        var made = PostThroughPlate();
        var error = ErrorOf(await Last([.. made, Meeting(Edges(made[2], Upright), Faces(made[0], ""))]));
        Assert.Equal(("swarf.one-face", "face"), (error.Code, error.Input));
        Assert.Contains("it was given 6", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_count_and_the_choice_can_be_worked_out()
    {
        // Which by a Choice node, the number from a Number: known in the code only as it runs.
        var made = BarThroughPin();
        var (edge, side) = (Edges(made[2], TopAlongX), Faces(made[0], Side));
        var count = Node("value.number", ("value", Plain(2)), ("kind", Choice("number"))).Named("count");
        At(8, 0, 15, await Last([.. made, count, Node("point.meeting", ("curve", edge), ("face", side), ("which", Choice("number")), ("number", Ref(count)))]));
        var which = Node("value.choice", ("value", new Literal(new ChoiceValue("last") { Of = ["first", "last"] }))).Named("which");
        At(8, 0, 15, await Last([.. made, which, Node("point.meeting", ("curve", edge), ("face", side), ("which", Ref(which)))]));
    }

    [Fact]
    public async Task An_input_that_is_off_or_missing_is_said()
    {
        var block = Block();
        var edges = Selecting("select.edges", Ref(block), TopAlongX) with { Suppressed = true };
        var graph = Linked(block, edges, Along(Ref(edges), 0.5));
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.IsType<OffValue>(results[graph.Nodes[^1].Id]);
        var none = Linked(block, Node("point.along", ("measured", Choice("part")), ("part", Plain(0.5))));
        var missing = ErrorOf((await new Evaluator().Evaluate(none, TestContext.Current.CancellationToken))[none.Nodes[^1].Id]);
        Assert.Equal("swarf.missing-argument", missing.Code);
        Assert.Contains("Pick an edge", missing.Try, StringComparison.Ordinal);
    }
}
