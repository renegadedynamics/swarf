using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.BothWays;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a node remembers of what its own rule took (<see cref="Node.Taken"/>): where a curve of picked edges starts and which
/// way it runs, and which of several places a curve meets a face. Each test makes a model, lets it settle, edits it, and
/// looks at what the node then says, in the graph, the graph reopened and the C# it exports: a flip or a change of count warns,
/// naming both places; a part moved, resized or turned a quarter says nothing.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(8, "Each case exports its model as C# and compiles it, some several times: 90 s in all on a loaded machine (22 December 2026).")]
public sealed class SpaceTakenTests
{
    private const string Top = ".GroupBy(Axis.Z).Last()";
    private const string TopAlongX = ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()";
    private const string Side = ".Where(GeomType.Cylinder)";

    private static Graphs.Selector Edges(Node of, string steps) => Select("select.edges", Ref(of), steps);

    private static Graphs.Selector Faces(Node of, string steps) => Select("select.faces", Ref(of), steps);

    private static Node Along(Argument curve, double part) => Node("point.along", ("curve", curve), ("measured", Choice("part")), ("part", Plain(part)));

    private static Node OfEdges(Argument edges) => Node("curve.of-edges", ("edges", edges));

    private static Node Meeting(Argument curve, Argument face, string which, double? number = null) =>
        number is { } n ? Node("point.meeting", ("curve", curve), ("face", face), ("which", Choice(which)), ("number", Plain(n)))
        : Node("point.meeting", ("curve", curve), ("face", face), ("which", Choice(which)));

    private static Node Polyline(string ends, params (double X, double Y, double Z)[] points) =>
        Node("curve.polyline", ("points", new ArgumentList([.. points.Select(p => (Argument)Vector(p.X, p.Y, p.Z))])), ("ends", Choice(ends)));

    private static Node Pin(double diameter, double height) => Node("part.cylinder", ("diameter", Mm(diameter)), ("height", Mm(height)));

    private static Node Turned(Node shape, string axis, double degrees) => Node("op.rotate", ("shape", Ref(shape)), ("axis", AxisOf(axis)), ("angle", Deg(degrees)));

    private static Node Moved(Node shape, double x, double y, double z) => Node("op.move", ("shape", Ref(shape)), ("by", Vector(x, y, z)));

    // The last node of a model that has settled and then had one node's input changed, all three ways.
    private static async Task<Value> Edited(Node[] made, Node node, string input, Argument to)
    {
        var settled = await Filled(Linked(made));
        Assert.All((await new Evaluator().Evaluate(settled, TestContext.Current.CancellationToken))[made[^1].Id].Warnings, w => Assert.NotEqual(BuiltIn.SelectionChanged, w.Code));
        return await Last(settled.Replace(settled[node.Id].WithArgument(input, to)));
    }

    // What a node says of its own rule, not of its selectors.
    private static string? Said(Value value)
    {
        Assert.False(value is ErrorValue, (value as ErrorValue)?.Message);
        return value.Warnings.SingleOrDefault(w => w.Code == BuiltIn.SelectionChanged &&
            (w.Message.StartsWith("The ", StringComparison.Ordinal) || w.Message.StartsWith("Which place", StringComparison.Ordinal)))?.Message;
    }

    // A plate 10 thick in Y whose top edge slopes from z = 10 at x = 0 to z = far at x = 40.
    private static (Node[] Made, Node Profile) Ramp(double far)
    {
        var profile = RampProfile(far);
        var regions = Node("sketch.regions", ("curves", Ref(profile)));
        var ramp = Node("op.extrude", ("profile", Ref(regions)), ("distance", Mm(10)), ("result", Choice("new")));
        return ([profile, regions, ramp], profile);
    }

    private static Node RampProfile(double far) => Polyline("closed", (0, 0, 0), (40, 0, 0), (40, 0, far), (0, 0, 10));

    private const string Slope = ".GroupBy(Axis.Y).First().GroupBy(Axis.Z).Last()";

    [Theory]
    [InlineData(9.9, 10.1, true)]
    [InlineData(9.9, 9.5, false)]
    [InlineData(9.9, 2, false)]
    [InlineData(12, 30, false)]
    public async Task An_edge_that_tips_the_other_way_says_so(double was, double now, bool warns)
    {
        foreach (var point in new[] { true, false })
        {
            var (made, profile) = Ramp(was);
            var edge = Edges(made[^1], Slope);
            var value = await Edited([.. made, point ? Along(edge, 0.25) : OfEdges(edge)], profile, "points", RampProfile(now).Arguments["points"]);
            var said = Said(value);
            Assert.Equal(warns, said is not null);
            if (warns)
            {
                Assert.Contains("now runs the other way", said, StringComparison.Ordinal);
                Assert.Contains("starts at (0, 0, 10) mm", said, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public async Task The_result_is_still_by_the_rule_and_what_follows_carries_the_warning()
    {
        var (made, profile) = Ramp(9.9);
        var point = Along(Edges(made[^1], Slope), 0.25);
        var box = Box(1, 1, 1);
        var settled = await Filled(Linked([.. made, point, box, Node("op.move", ("shape", Ref(box)), ("by", Ref(point)))]));
        var edited = settled.Replace(settled[profile.Id].WithArgument("points", RampProfile(10.1).Arguments["points"]));
        var results = await new Evaluator().Evaluate(edited, TestContext.Current.CancellationToken);
        At(10, 0, 10.025, results[point.Id]);
        Assert.Contains(results[edited.Nodes[^1].Id].Warnings, w => w.Code == BuiltIn.MadeFromChangedSelection);
        var warning = results[point.Id].Warnings.Single(w => w.Code == BuiltIn.SelectionChanged);
        Assert.Contains("remember it", warning.Try, StringComparison.Ordinal);
        Assert.Equal(2, warning.Where.Count);
    }

    [Theory]
    [InlineData(-0.001, 0.001, true)]
    [InlineData(5, 40, false)]
    [InlineData(0, 90, true)] // the corner furthest along X and Y is another of its corners
    public async Task A_boxs_top_loop_that_starts_at_another_corner_says_so(double was, double now, bool warns)
    {
        var box = Box(40, 20, 10);
        var turned = Turned(box, "Z", was);
        foreach (var last in new[] { Along(Edges(turned, Top), 0), OfEdges(Edges(turned, Top)) })
        {
            var said = Said(await Edited([box, turned, last], turned, "angle", Deg(now)));
            Assert.True(warns == said is not null, said);
        }
    }

    [Fact]
    public async Task A_pins_rim_that_turns_over_says_so()
    {
        var pin = Pin(16, 30);
        var lying = Turned(pin, "X", 89.9);
        var said = Said(await Edited([pin, lying, Along(Edges(lying, ".GroupBy(Axis.Y).Last()"), 0.25)], lying, "angle", Deg(90.1)));
        Assert.Contains("runs the other way round", said, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("length", 40, 90)]
    [InlineData("length", 40, 4)]
    [InlineData("width", 20, 200)]
    [InlineData("width", 20, 0.5)]
    [InlineData("height", 10, 70)]
    public async Task A_part_resized_says_nothing(string size, double was, double now)
    {
        var box = Box(40, 20, 10).WithArgument(size, Mm(was));
        foreach (var steps in new[] { TopAlongX, Top, ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()" })
        {
            Assert.Null(Said(await Edited([box, OfEdges(Edges(box, steps))], box, size, Mm(now))));
        }
    }

    [Theory]
    [InlineData(500, 0, 0)]
    [InlineData(-37, 12, 0.25)]
    [InlineData(0, 0, -1000)]
    public async Task A_part_moved_says_nothing(double x, double y, double z)
    {
        var box = Box(40, 20, 10);
        var pin = Pin(16, 30);
        var (movedBox, movedPin) = (Moved(box, 0, 0, 0), Moved(pin, 0, 0, 0));
        foreach (var steps in new[] { TopAlongX, Top })
        {
            Assert.Null(Said(await Edited([box, movedBox, Along(Edges(movedBox, steps), 0.3)], movedBox, "by", Vector(x, y, z))));
        }

        Assert.Null(Said(await Edited([pin, movedPin, Along(Edges(movedPin, Top), 0.3)], movedPin, "by", Vector(x, y, z))));
        // A pin made fatter, and spun so that its seam moves.
        Assert.Null(Said(await Edited([pin, Along(Edges(pin, Top), 0.3)], pin, "diameter", Mm(90))));
        var spun = Turned(pin, "Z", 0);
        Assert.Null(Said(await Edited([pin, spun, Along(Edges(spun, Top), 0.3)], spun, "angle", Deg(133))));
    }

    [Theory]
    [InlineData("X", 90)]
    [InlineData("Y", 90)]
    [InlineData("Z", 90)]
    [InlineData("Z", 270)]
    public async Task An_edge_of_a_part_turned_a_quarter_runs_the_way_it_ran_or_says_so(string axis, double angle)
    {
        // The edge from (-20, 10, 5) to (20, 10, 5): carried by the turn, does the rule start it at the end it did?
        var box = Box(40, 20, 10);
        var turned = Turned(box, axis, 0);
        var number = ((PartValue)await Last(box)).Part.Edges().Select((e, i) => (e, i)).Single(e => e.e.AsShape().Center().DistanceTo(new Geometry.Point3D(0, 10, 5)) < 1e-6).i;
        var value = await Edited([box, turned, Along(Edges(turned, $".Numbered({number})"), 0)], turned, "angle", Deg(angle));
        var a = angle * Math.PI / 180;
        var start = axis switch
        {
            "X" => (-20.0, 10 * Math.Cos(a) - 5 * Math.Sin(a), 10 * Math.Sin(a) + 5 * Math.Cos(a)),
            "Y" => (-20 * Math.Cos(a) + 5 * Math.Sin(a), 10.0, 20 * Math.Sin(a) + 5 * Math.Cos(a)),
            _ => (-20 * Math.Cos(a) - 10 * Math.Sin(a), -20 * Math.Sin(a) + 10 * Math.Cos(a), 5.0),
        };
        var point = Assert.IsType<VectorValue>(value);
        var same = new Geometry.Point3D(point.X, point.Y, point.Z).DistanceTo(new(start.Item1, start.Item2, start.Item3)) < 1e-6;
        Assert.Equal(same, Said(value) is null);
    }

    [Fact]
    public async Task A_loop_whose_corners_are_rounded_says_nothing_and_one_whose_sides_swap_is_read_as_turned()
    {
        // The corners by their number, so that only the loop is asked about.
        var box = Box(40, 20, 10);
        var eased = Node("op.fillet", ("edges", Edges(box, ".ParallelTo(Axis.Z)")), ("radius", Mm(0.01)));
        Node[] made = [box, eased, Along(Edges(eased, Top), 0.1)];
        foreach (var radius in new[] { 0.5, 4, 9 })
        {
            Assert.Null(Said(await Edited(made, eased, "radius", Mm(radius))));
        }

        // A sketch's own outline, made longer than it was wide: no. Made exactly as wide as it was long, it can't be told from
        // one turned a quarter, whose start is another corner: said, as a selector's elements are read then.
        foreach (var (was, now, warns) in new[] { ((40, 20), (20, 41), false), ((40, 4), (4, 41), false), ((40, 20), (20, 40), true) })
        {
            var (before, after) = (Rect(was.Item1, was.Item2), Rect(now.Item1, now.Item2));
            var settled = await Filled(Linked(before, Along(Ref(before), 0.1)));
            Assert.Equal(warns, Said(await Last(settled.Replace(after with { Id = before.Id }))) is not null);
        }
    }

    [Fact]
    public async Task Several_edges_as_one_run_are_one_and_a_loop_opened_says_so()
    {
        // Two top edges that join at (20, 10): from (20, -10) round to (-20, 10), or the other way? Resized, the same.
        var box = Box(40, 20, 10);
        var edges = ((PartValue)await Last(box)).Part.Edges();
        string Numbers(Func<Geometry.Point3D, bool> which) => $".Numbered({string.Join(", ", Enumerable.Range(0, edges.Count).Where(k => which(edges[k].AsShape().Center())))})";
        var two = Numbers(c => c.Z > 4 && c.X + c.Y > 5);
        Assert.Null(Said(await Edited([box, OfEdges(Edges(box, two))], box, "length", Mm(44))));
        // Its selector given one edge fewer where the node can't see it chosen: made here by an edit of the graph itself.
        var loop = Along(Edges(box, Numbers(c => c.Z > 4)), 0);
        var settled = await Filled(Linked(box, loop));
        var opened = settled.Replace(settled[loop.Id].WithArgument("curve", Edges(box, two)));
        Assert.StartsWith("The curve is now open, where it was closed", Said(await Last(opened)), StringComparison.Ordinal);
    }

    // ----- Meetings

    private static Node Path(bool fromOutside) => fromOutside
        ? Polyline("open", (-30, 0, 0), (30, 0, 0), (30, 10, 0), (-30, 10, 0))
        : Polyline("open", (0, 0, 0), (30, 0, 0), (30, 10, 0), (-30, 10, 0));

    [Theory]
    [InlineData("number", 1.0)]
    [InlineData("first", null)]
    public async Task A_meeting_added_before_the_one_chosen_says_so(string which, double? number)
    {
        // The wall's side at x = -3: a path from inside the wall meets it once, one from outside it twice.
        var wall = Box(6, 40, 60);
        var path = Path(false);
        var value = await Edited([wall, path, Meeting(Ref(path), Faces(wall, ".GroupBy(Axis.X).First()"), which, number)], path, "points", Path(true).Arguments["points"]);
        At(-3, 0, 0, value);
        Assert.Equal("The curve now meets the face twice, not once as when this was made. The place taken is at (-3, 0, 0) mm; it was at (-3, 10, 0) mm.", Said(value));
    }

    [Fact]
    public async Task Meetings_whose_part_is_moved_or_resized_say_nothing_and_one_taken_for_another_does()
    {
        // Three posts' worth of crossings: a comb of a path going down and up through a plate's top.
        static Node Comb(params double[] at) => Polyline("open", [.. at.SelectMany((x, k) => k % 2 == 0 ? new[] { (x, 0.0, 10.0), (x, 0.0, -10.0) } : [(x, 0.0, -10.0), (x, 0.0, 10.0)])]);
        var plate = Box(80, 40, 4);
        var comb = Comb(-30, -10, 10);
        Node[] made = [plate, comb, Meeting(Ref(comb), Faces(plate, Top), "number", 1)];
        Assert.Null(Said(await Edited(made, comb, "points", Comb(-27, -8, 11).Arguments["points"])));
        Assert.Null(Said(await Edited(made, plate, "height", Mm(9))));
        Assert.Null(Said(await Edited(made, plate, "length", Mm(76))));
        // The first tooth goes and one is added at the other end: as many as there were, but the first is another.
        // That is also the comb moved by its own pitch, so which it is can't be told; and it is still said once the plate changes too.
        var settled = await Filled(Linked(made));
        var edited = settled.Replace(settled[comb.Id].WithArgument("points", Comb(-10, 10, 30).Arguments["points"]));
        foreach (var height in new[] { 4, 5, 9 })
        {
            var said = Said(await Last(edited.Replace(edited[plate.Id].WithArgument("height", Mm(height)))));
            Assert.StartsWith("Which place the curve meets the face is taken may have changed", said, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("first", 5)]
    [InlineData("first", 9)]
    [InlineData("last", 9)]
    [InlineData("last", -60)]
    public async Task A_curve_moved_with_its_part_meets_the_face_at_the_same_place(string which, double by)
    {
        // A pin's top rim through a wall's face: moved along the wall by more than its own radius, it is the same place on the rim.
        var (pin, wall) = (Pin(16, 30), Box(300, 60, 80));
        var (moved, back) = (Moved(pin, 0, 0, 0), Moved(wall, 0, -30, 0));
        Node[] made = [pin, moved, wall, back, Meeting(Edges(moved, Top), Faces(back, ".GroupBy(Axis.Y).Last()"), which)];
        var value = await Edited(made, moved, "by", Vector(by, 0, 0));
        At((which == "first" ? 8 : -8) + by, 0, 30, value);
        Assert.Null(Said(value));
        Assert.Null(Said(await Edited(made, pin, "diameter", Mm(70))));
    }

    [Theory]
    [InlineData(6, 10)]
    [InlineData(0, 18)]
    [InlineData(-5, 20)]
    public async Task A_zigzag_moved_or_stretched_meets_the_face_at_the_same_place(double by, double spacing)
    {
        static ArgumentList Zigzag(double by, double spacing) =>
            new([.. Enumerable.Range(0, 8).Select(k => (Argument)Vector(by + (k / 2 * spacing), 0, k % 4 is 0 or 3 ? 10 : -10))]);
        var (plate, zigzag) = (Box(200, 40, 4), Polyline("open", (0, 0, 0), (1, 0, 0)).WithArgument("points", Zigzag(0, 10)));
        foreach (var number in new[] { 1, 2, 4 })
        {
            var value = await Edited([plate, zigzag, Meeting(Ref(zigzag), Faces(plate, Top), "number", number)], zigzag, "points", Zigzag(by, spacing));
            At(by + ((number - 1) * spacing), 0, 2, value);
            Assert.Null(Said(value));
        }
    }

    [Fact]
    public async Task A_face_moved_along_the_curve_is_met_at_the_same_place_and_another_number_is_another_place()
    {
        var (pin, line) = (Pin(16, 30), Node("curve.line", ("start", Vector(-300, 0, 15)), ("end", Vector(300, 0, 15))));
        var moved = Moved(pin, 0, 0, 0);
        Assert.Null(Said(await Edited([pin, moved, line, Meeting(Ref(line), Faces(moved, Side), "last")], moved, "by", Vector(100, 3, 0))));

        // The number comes from a node, so another is an edit elsewhere, and is said; in the graph, reopened and in the code.
        var n = Node("value.number", ("value", Plain(1)), ("kind", Choice("number")));
        Node Numbered(Node to) => Node("point.meeting", ("curve", Ref(line)), ("face", Faces(pin, Side)), ("which", Choice("number")), ("number", Ref(to)));
        var other = await Edited([n, pin, line, Numbered(n)], n, "value", Plain(2));
        At(8, 0, 15, other);
        Assert.Equal("Which place the curve meets the face is taken has changed: it is now number 2 along the curve, at (8, 0, 15) mm, not number 1, which was at (-8, 0, 15) mm when this was made.", Said(other));

        // And whatever else the edit changes: the pin moved by its own width, so that the other side is where this one was.
        foreach (var by in new[] { -16, -14, -20, 5 })
        {
            var (slid, number) = (Moved(pin, 0, 0, 0), Node("value.number", ("value", Plain(1)), ("kind", Choice("number"))));
            var settled = await Filled(Linked(number, pin, slid, line, Node("point.meeting", ("curve", Ref(line)), ("face", Faces(slid, Side)), ("which", Choice("number")), ("number", Ref(number)))));
            var edited = settled.Replace(settled[number.Id].WithArgument("value", Plain(2)));
            Assert.Contains("now number 2 along the curve", Said(await Last(edited.Replace(edited[slid.Id].WithArgument("by", Vector(by, 0, 0))))), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(4, 6)]
    [InlineData(3, 4)]
    [InlineData(2, 1)]
    public async Task A_number_that_changes_with_the_faces_size_is_said(double was, double now)
    {
        // The third review's case: one parameter for which tooth, and how long and thick the plate is.
        var n = Node("value.number", ("value", Plain(was)), ("kind", Choice("number")));
        var comb = Polyline("open", [.. Enumerable.Range(0, 8).SelectMany(k => new[] { (-35.0 + (k * 10), 0.0, k % 2 == 0 ? 20.0 : -20), (-35.0 + (k * 10), 0.0, k % 2 == 0 ? -20.0 : 20) })]);
        var plate = Node("part.box", ("length", Expression(Mm(200), "+", Expression(Ref(n), "×", Mm(20)))), ("width", Mm(40)), ("height", Expression(Mm(4), "+", Expression(Ref(n), "×", Mm(1)))));
        var point = Node("point.meeting", ("curve", Ref(comb)), ("face", Faces(plate, Top)), ("which", Choice("number")), ("number", Ref(n)));
        Assert.Contains($"now number {now} along the curve", Said(await Edited([n, comb, plate, point], n, "value", Plain(now))), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("first", 0)]
    [InlineData("last", 0)]
    [InlineData("first", 3)]
    public async Task A_curve_run_the_other_way_is_said_until_it_is_put_back(string which, double aside)
    {
        // Ends swapped, or a polyline's points listed backwards: then other edits, none of which puts it right.
        foreach (var points in new[] { new[] { (-30.0, 0.0), (30, 0) }, [(-40, 0), (-20, 5), (20, 5), (40, 0)] })
        {
            Node Path(bool back, double by) => Polyline("open", [.. (back ? points.Reverse() : points).Select(p => (p.Item1, p.Item2 - by, 15.0))]);
            var (pin, path) = (Pin(16, 30), Path(false, 0));
            var settled = await Filled(Linked(pin, path, Meeting(Ref(path), Faces(pin, Side), which)));
            Graph Now(Node path2, double diameter) => settled.Replace(settled[path.Id].WithArgument("points", path2.Arguments["points"])).Replace(settled[pin.Id].WithArgument("diameter", Mm(diameter)));
            foreach (var diameter in new[] { 16, 18, 16, 21 })
            {
                Assert.StartsWith("Which place the curve meets the face is taken may have changed", Said(await Last(Now(Path(true, aside), diameter))), StringComparison.Ordinal);
            }

            Assert.Null(Said(await Last(Now(Path(false, aside), 18))));
            Assert.Null(Said(await Last(Now(Path(false, 0), 16))));
        }
    }

    [Fact]
    public async Task A_typed_curve_and_its_face_turned_as_one_say_nothing()
    {
        // The line typed again as it lies once turned by 120 degrees, and the slab turned with it. The slab alone, or the line
        // alone, is another matter.
        static Node Line(double degrees)
        {
            var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
            Argument At(double x, double y) => Vector((cos * x) - (sin * y), (sin * x) + (cos * y), 0);
            return Node("curve.polyline", ("points", new ArgumentList([At(-30, 4), At(30, 4)])), ("ends", Choice("open")));
        }

        var (box, line) = (Box(20, 60, 60), Line(0));
        var hole = Pin(12, 100);
        var ring = Node("op.cut", ("target", Ref(box)), ("tool", Ref(hole)));
        var turned = Turned(ring, "Z", 0);
        var settled = await Filled(Linked(box, hole, ring, turned, line, Meeting(Ref(line), Faces(turned, Side), "first")));
        async Task<string?> After(double lineBy, double slabBy) => Said(await Last(
            settled.Replace(settled[line.Id].WithArgument("points", Line(lineBy).Arguments["points"])).Replace(settled[turned.Id].WithArgument("angle", Deg(slabBy)))));
        Assert.Null(await After(120, 120));
        Assert.Null(await After(40, 40));
        Assert.NotNull(await After(180, 0));
    }

    // ----- Loops of one edge

    private static Node Smooth(params (double X, double Y)[] points) => Node("curve.spline", ("points", new ArgumentList([.. points.Select(p => (Argument)Vector(p.X, p.Y, 0))])), ("ends", Choice("closed")));

    private static readonly (double X, double Y)[] Egg = [(33.3, -0.9), (10, 8), (-20, 6), (-20, -6), (10, -8)];

    private static (double, double)[] Lobes(double lower) => [(0, 0), (lower, 0), (lower, 10), (10, 12), (10, 28), (40, 30), (40, 40), (0, 40)];

    [Fact]
    public async Task A_loop_of_one_smooth_edge_that_starts_elsewhere_on_it_says_so_and_a_round_one_has_no_elsewhere()
    {
        async Task<string?> Says((double, double)[] was, (double, double)[] now, bool raised)
        {
            var spline = Smooth(was);
            var regions = Node("sketch.regions", ("curves", Ref(spline)));
            var plate = Node("op.extrude", ("profile", Ref(regions)), ("distance", Mm(10)), ("result", Choice("new")));
            return Said(await Edited(raised ? [spline, regions, plate, Along(Edges(plate, Top), 0)] : [spline, regions, Along(Ref(regions), 0)], spline, "points", Smooth(now).Arguments["points"]));
        }

        static (double, double)[] Turned((double X, double Y)[] points, double degrees)
        {
            var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
            return [.. points.Select(p => ((cos * p.X) - (sin * p.Y), (sin * p.X) + (cos * p.Y)))];
        }

        foreach (var raised in new[] { false, true })
        {
            foreach (var (was, now) in new[] { (Lobes(30), Lobes(50)), (Lobes(38), Lobes(42)), (Egg, Turned(Egg, 90)), (Egg, Turned(Egg, 180)) })
            {
                Assert.Contains("can't be told", await Says(was, now, raised), StringComparison.Ordinal);
            }

            // Resized, moved, or turned a little: it still starts at its point, or near it.
            foreach (var now in new (double, double)[][] { [.. Egg.Select(p => (p.X * 1.5, p.Y * 1.5))], [.. Egg.Select(p => (p.X * 1.3, p.Y))], [.. Egg.Select(p => (p.X, p.Y * 1.4))], [.. Egg.Select(p => (p.X - 70, p.Y + 9))], Turned(Egg, 20), Turned(Egg, -20) })
            {
                Assert.Null(await Says(Egg, now, raised));
            }

            Assert.Null(await Says(Lobes(30), Lobes(34), raised));
        }
    }

    [Fact]
    public async Task A_lofts_top_turned_and_enlarged_says_so_though_its_edges_keep_their_numbers()
    {
        // The third review's case: a loft joins corners by shape, so the edges of a turned section take one another's numbers.
        static Node Section(double z, double size, double degrees)
        {
            var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
            return Polyline("closed", [.. new[] { (0.0, 0.0), (size, 0), (size * 1.2, size * 0.6), (0, size * 0.5) }.Select(p => (Math.Round((cos * p.Item1) - (sin * p.Item2), 6), Math.Round((sin * p.Item1) + (cos * p.Item2), 6), z))]);
        }

        foreach (var between in new[] { "smooth", "no-bulge", "straight" })
        {
            var (low, high) = (Section(0, 30, 0), Section(20, 20, 0));
            var (lowRegions, highRegions) = (Node("sketch.regions", ("curves", Ref(low))), Node("sketch.regions", ("curves", Ref(high))));
            var sections = Node("value.list").WithBlocks(Graphs.Block.Of("items", Moved(lowRegions, 0, 0, 0), Moved(highRegions, 0, 0, 0)));
            var loft = Node("op.loft", ("sections", Ref(sections)), ("between", Choice(between)), ("result", Choice("new")));
            Node[] made = [low, high, lowRegions, highRegions, sections, loft, Along(Edges(loft, Top), 0)];
            Assert.Null(Said(await Edited(made, high, "points", Section(20, 45, 0).Arguments["points"])));
            foreach (var degrees in new[] { 90, 180 })
            {
                Assert.Contains("can't be told", Said(await Edited(made, high, "points", Section(20, 45, degrees).Arguments["points"])), StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData(30, 50)]
    [InlineData(30, 41)]
    [InlineData(20, 60)]
    public async Task A_bracket_whose_lower_arm_outgrows_its_upper_says_where_its_start_went(double was, double now)
    {
        // The second review's case: from the upper arm's corner to the lower's.
        static ArgumentList C(double foot) => new([.. new[] { (0.0, 0.0), (foot, 0), (foot, 10), (10, 10), (10, 30), (40, 30), (40, 40), (0, 40) }.Select(p => (Argument)Vector(p.Item1, p.Item2, 0))]);
        var sketch = Polyline("closed", (0, 0, 0), (1, 0, 0), (1, 1, 0)).WithArgument("points", C(was));
        var regions = Node("sketch.regions", ("curves", Ref(sketch)));
        var plate = Node("op.extrude", ("profile", Ref(regions)), ("distance", Mm(10)), ("result", Choice("new")));
        var said = Said(await Edited([sketch, regions, plate, Along(Edges(plate, Top), 0)], sketch, "points", C(now)));
        Assert.Equal($"The loop now starts at ({now}, 10, 10) mm: the place it started from when this was made ((40, 40, 10) mm then) is now at (40, 40, 10) mm.", said);
        Assert.NotNull(Said(await Edited([sketch, regions, Along(Ref(regions), 0)], sketch, "points", C(now))));
    }

    [Fact]
    public async Task A_slot_starts_part_way_round_its_end_and_says_so_when_it_slides_along_it_or_to_the_other()
    {
        // A box rounded almost to a slot, whose top starts on the rounded corner furthest towards +X.
        var box = Box(40, 20, 10);
        var slot = Node("op.fillet", ("edges", Edges(box, ".ParallelTo(Axis.Z)")), ("radius", Mm(9.99)));
        var turned = Turned(slot, "Z", 10);
        Node[] made = [box, slot, turned, Along(Edges(turned, Top), 0)];
        Assert.Null(Said(await Edited(made, box, "length", Mm(70))));
        Assert.Null(Said(await Edited(made, turned, "angle", Deg(12))));
        Assert.StartsWith("The loop now starts at", Said(await Edited(made, turned, "angle", Deg(60))), StringComparison.Ordinal);
        Assert.StartsWith("The loop now starts at", Said(await Edited(made, turned, "angle", Deg(170))), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_only_meeting_and_a_curve_that_was_made_have_nothing_to_remember()
    {
        var wall = Box(6, 40, 60);
        var path = Path(false);
        var only = Linked(wall, path, Meeting(Ref(path), Faces(wall, ".GroupBy(Axis.X).First()"), "only"));
        Assert.Empty((await Last(only)).Warnings);
        var helix = Node("curve.helix", ("pitch", Mm(5)), ("height", Mm(20)), ("diameter", Mm(16)));
        var value = await Edited([helix, Along(Ref(helix), 0.5)], helix, "height", Mm(60));
        Assert.Empty(value.Warnings);
        // Nor is it missed where nothing is recorded.
        var unset = Linked(helix, Along(Ref(helix), 0.5) with { Taken = Graphs.Selector.OfPlaces() });
        Assert.Empty((await new Evaluator().Evaluate(unset, TestContext.Current.CancellationToken))[unset.Nodes[^1].Id].Warnings);
    }

    [Fact]
    public async Task One_that_remembers_nothing_says_so()
    {
        var box = Box(40, 20, 10);
        var graph = Linked(box, Along(Edges(box, TopAlongX), 0.5));
        var value = (await new Evaluator().Evaluate(GraphFile.Read(GraphFile.Write(graph)), TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
        Assert.Contains(value.Warnings, w => w.Code == BuiltIn.NotRemembered && w.Message.StartsWith("Where this was taken", StringComparison.Ordinal));
    }

    // ----- Inside a loop and a function

    [Fact]
    public async Task In_a_loop_each_pass_remembers_its_own()
    {
        // Two passes: the slope as made, and one whose far end is 0.4 lower.
        var profile = RampProfile(9.9);
        var regions = Node("sketch.regions", ("curves", Ref(profile)));
        var ramp = Node("op.extrude", ("profile", Ref(regions)), ("distance", Mm(10)), ("result", Choice("new")));
        var start = Node("value.list");
        var loop = Node("flow.repeat", ("count", Plain(2)), ("from", Ref(start)));
        var turned = Node("op.rotate", ("shape", Ref(ramp)), ("axis", AxisOf("Y")), ("angle", Expression(new LoopVariable(loop.Id), "×", Deg(-20))));
        var point = Along(Edges(turned, ".GroupBy(Axis.Y).First().GroupBy(Axis.Z).Last()"), 0);
        loop = loop.WithBlocks(Graphs.Block.Of("body", turned, point, Node("list.push", ("list", Ref(loop)), ("item", Ref(point)))));
        var settled = await Filled(Linked(profile, regions, ramp, start, loop));
        Assert.Equal(2, settled.EveryNode().Single(n => n.Operation == "point.along").Taken!.Cases.Count);
        Assert.IsType<ListValue>(await Last(settled));

        // Tipped a little, only the first pass's edge runs the other way; the second still slopes as it did.
        var edited = settled.Replace(settled[profile.Id].WithArgument("points", RampProfile(10.1).Arguments["points"]));
        var told = new List<SelectorResult>();
        await new Evaluator().Evaluate(edited, TestContext.Current.CancellationToken, onSelection: t => { lock (told) { told.Add(t); } });
        var places = told.Where(t => t.Place.Path == SelectorPlace.Taken).OrderBy(t => t.Place.Way, StringComparer.Ordinal).ToList();
        Assert.Equal([true, false], places.Select(t => t.Value.Warnings.Any(w => w.Code == BuiltIn.SelectionChanged)));
        // And so does the code it exports, which knows which pass it is in.
        var said = new List<IReadOnlyList<string>>();
        Assert.IsNotType<Exception>(ExportSweep.Build([Export.CSharpExport.Export(edited)], said)[0], exactMatch: false);
        Assert.Contains(BuiltIn.SelectionChanged, said[0]);
        said.Clear();
        ExportSweep.Build([Export.CSharpExport.Export(settled)], said);
        Assert.DoesNotContain(BuiltIn.SelectionChanged, said[0]);
    }

    [Fact]
    public async Task In_a_function_each_call_remembers_its_own_and_the_code_says_which()
    {
        // A function that tilts a block by its input and gives the start of its top edge: called with -1 and with -30 degrees.
        var tilt = new FunctionInput("tilt", ValueKind.Number, Dimension.Angle);
        var box = Box(40, 20, 10);
        var tilted = Node("op.rotate", ("shape", Ref(box)), ("axis", AxisOf("Y")), ("angle", new Input("tilt")));
        var function = new Function("fn.start", "Start", [tilt], Body(box, tilted, Along(Edges(tilted, ".GroupBy(Axis.Y).Last().GroupBy(Axis.Z).Last()"), 0)));
        var (one, two) = (Node("fn.start", ("tilt", Deg(-1))), Node("fn.start", ("tilt", Deg(-30))));
        var settled = await Filled(new Graph(Body(one, two)) { Functions = [function] });
        Assert.Equal(2, settled.EveryNode().Single(n => n.Operation == "point.along").Taken!.Cases.Count);
        Assert.Empty((await Last(settled)).Warnings);
        var edited = settled.Replace(settled[two.Id].WithArgument("tilt", Deg(1)));
        var results = await new Evaluator().Evaluate(edited, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(results[one.Id].Warnings, w => w.Code is BuiltIn.SelectionChanged or BuiltIn.MadeFromChangedSelection);
        Assert.Contains(results[two.Id].Warnings, w => w.Code is BuiltIn.SelectionChanged or BuiltIn.MadeFromChangedSelection);
        var said = new List<IReadOnlyList<string>>();
        ExportSweep.Build([Export.CSharpExport.Export(edited)], said);
        Assert.Contains(BuiltIn.SelectionChanged, said[0]);
    }

    [Fact]
    public async Task More_meetings_than_are_remembered_one_by_one_keep_their_count()
    {
        var helix = Node("curve.helix", ("pitch", Mm(1)), ("height", Mm(150)), ("diameter", Mm(16)));
        var wall = Box(6, 40, 400);
        Node[] made = [helix, wall, Meeting(Ref(helix), Faces(wall, ".GroupBy(Axis.X).Last()"), "last")];
        var settled = await Filled(Linked(made));
        var taken = settled.Nodes[^1].Taken!.Expect!;
        Assert.Equal((300, 1), (taken.Count, taken.Places!.Count));
        Assert.Empty((await Last(settled)).Warnings);
        Assert.Equal(299, taken.Chosen);
        Assert.StartsWith("The curve now meets the face 280 times, not 300 times", Said(await Edited(made, helix, "height", Mm(140))), StringComparison.Ordinal);
    }

    // ----- The file

    [Fact]
    public async Task The_file_holds_it_and_refuses_what_it_couldnt_be()
    {
        var box = Box(40, 20, 10);
        var text = GraphFile.Write(await Filled(Linked(box, Along(Edges(box, TopAlongX), 0.5))));
        Assert.Contains("\"taken\"", text, StringComparison.Ordinal);
        Assert.Contains("\"chosen\": 0", text, StringComparison.Ordinal);
        void Refuses(string from, string to, string why)
        {
            Assert.Contains(from, text, StringComparison.Ordinal);
            Assert.Contains(why, Assert.Throws<GraphFileException>(() => GraphFile.Read(text.Replace(from, to, StringComparison.Ordinal))).Message, StringComparison.Ordinal);
        }

        Refuses("\"chosen\": 0", "\"chosen\": 3", "there is no 3");
        Refuses("\"corners\": [[", "\"corners\": [[0, 0, 0], [", "\"corners\" is where each of");
        Refuses("\"open\"", "\"closed\"", "it holds 8 places");
        Refuses("\"open\"", "\"line\"", "its one type is");
        Refuses("\"taken\"", "\"took\"", "unknown field \"took\"");
        Refuses("\"operation\": \"point.along\"", "\"operation\": \"value.list\"", "");
        var inline = Linked(box, Node("op.move", ("shape", Ref(box)), ("by", new Call("point.along", 1, Along(Edges(box, TopAlongX), 0.5).Arguments))));
        Assert.Contains("goes in a node of its own", Assert.Throws<GraphFileException>(() => GraphFile.Read(GraphFile.Write(inline))).Message, StringComparison.Ordinal);
    }
}
