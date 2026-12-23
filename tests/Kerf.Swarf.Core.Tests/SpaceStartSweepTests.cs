using Kerf.Geometry;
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
/// Many random edits of closed loops of picked edges, each checked against the corner of the part the loop truly starts at,
/// known from how the shape was made: a start that moves to another corner, or a loop that turns to run the other way, is
/// always said; and nothing is stated that isn't so: where the start did stay, at most that it can't be told. How many edits that
/// move nothing are said too is counted, and held down, as a warning that comes for nothing teaches a maker to pass over it. (The second review of points and curves in space found 1,364 of 1,604 such moves silent.)
/// </summary>
[Kerf.Swarf.Tests.RunsLong(20, "Hundreds of edits a case, each worked out three times: a minute in all on a loaded machine (22 December 2026).")]
public sealed class SpaceStartSweepTests
{
    // A shape as made: its nodes, of which the last is the shape; the edges to run round; and the loop's corners, in order.
    private sealed record Made(Node[] Nodes, string Steps, Point3D[] Corners);

    private const string Top = ".GroupBy(Axis.Z).Last()";

    private static Node Polygon(IEnumerable<Point3D> points) =>
        Node("curve.polyline", ("points", new ArgumentList([.. points.Select(p => (Argument)Vector(p.X, p.Y, p.Z))])), ("ends", Choice("closed")));

    private static Node Turned(Node shape, string axis, double degrees) => Node("op.rotate", ("shape", Ref(shape)), ("axis", AxisOf(axis)), ("angle", Deg(degrees)));

    private static Node Moved(Node shape, double x, double y, double z) => Node("op.move", ("shape", Ref(shape)), ("by", Vector(x, y, z)));

    private static Point3D[] At(double z, params (double X, double Y)[] corners) => [.. corners.Select(c => new Point3D(c.X, c.Y, z))];

    private static Point3D Turn(Point3D p, string axis, double degrees)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        return axis switch
        {
            "X" => new(p.X, (cos * p.Y) - (sin * p.Z), (sin * p.Y) + (cos * p.Z)),
            "Y" => new((cos * p.X) + (sin * p.Z), p.Y, (cos * p.Z) - (sin * p.X)),
            _ => new((cos * p.X) - (sin * p.Y), (sin * p.X) + (cos * p.Y), p.Z),
        };
    }

    // A plate 10 thick, by its corners, whose top is run round; or, not raised, the sketch's own outline.
    // Its points may be listed from another corner, or backwards: the same plate, its edges numbered otherwise.
    private static Made Plate(Point3D[] corners, bool raised = true, int from = 0, bool back = false)
    {
        var listed = corners.Skip(from).Concat(corners.Take(from));
        var line = Polygon((back ? listed.Reverse() : listed).Select(c => new Point3D(c.X, c.Y, 0)));
        var regions = Node("sketch.regions", ("curves", Ref(line)));
        return raised ? new([line, regions, Node("op.extrude", ("profile", Ref(regions)), ("distance", Mm(10)), ("result", Choice("new")))], Top, [.. corners.Select(c => new Point3D(c.X, c.Y, 10))])
            : new([line, regions], "", [.. corners.Select(c => new Point3D(c.X, c.Y, 0))]);
    }

    private static (double, double)[] Bracket(double foot, double head, double thick, double high) =>
        [(0, 0), (foot, 0), (foot, thick), (thick, thick), (thick, high - thick), (head, high - thick), (head, high), (0, high)];

    // The same made of three boxes joined, with a hole through its back where asked, and turned.
    private static Made Joined(double foot, double head, double thick, double high, bool hole, double turn)
    {
        Node[] Placed(double length, double width, double x, double y) => Box(length, width, 10) is var box ? [box, Moved(box, x, y, 0)] : [];
        var (back, bottom, top) = (Placed(thick, high, thick / 2, high / 2), Placed(foot, thick, foot / 2, thick / 2), Placed(head, thick, head / 2, high - (thick / 2)));
        var one = Node("op.join", ("target", Ref(back[1])), ("tool", Ref(bottom[1])));
        var two = Node("op.join", ("target", Ref(one)), ("tool", Ref(top[1])));
        var pin = Node("part.cylinder", ("diameter", Mm(2)), ("height", Mm(40)));
        var placed = Moved(pin, thick / 2, high / 2, 0);
        var cut = Node("op.cut", ("target", Ref(two)), ("tool", Ref(placed))) with { Suppressed = !hole };
        // Of the top's edges, the straight ones: the loop, and not the hole's rim.
        return new([.. back, .. bottom, .. top, one, two, pin, placed, cut, Turned(cut, "Z", turn)], ".Where(GeomType.Line)" + Top,
                   [.. At(5, Bracket(foot, head, thick, high)).Select(p => Turn(p, "Z", turn))]);
    }

    private static Made Block(double length, double width, string axis, double turn, string steps, double x = 0)
    {
        var box = Box(length, width, 10);
        var turned = Turned(box, axis, turn);
        return new([box, turned, Moved(turned, x, 0, 0)], steps,
                   [.. At(5, (-length / 2, -width / 2), (length / 2, -width / 2), (length / 2, width / 2), (-length / 2, width / 2)).Select(p => Turn(p, axis, turn) + new Vector3D(x, 0, 0))]);
    }

    // A box with some of its upright corners rounded, never the one the loop starts at, as its corners are listed.
    private static Made Eased(double length, double width, double radius, params int[] eased)
    {
        var box = Box(length, width, 10);
        var nodes = new List<Node> { box };
        foreach (var (k, steps) in new[] { (0, ".GroupBy(Axis.X).First().GroupBy(Axis.Y).First()"), (1, ".GroupBy(Axis.X).Last().GroupBy(Axis.Y).First()"), (3, ".GroupBy(Axis.X).First().GroupBy(Axis.Y).Last()") })
        {
            nodes.Add(Node("op.fillet", ("edges", Select("select.edges", Ref(nodes[^1]), ".ParallelTo(Axis.Z)" + steps)), ("radius", Mm(radius))) with { Suppressed = !eased.Contains(k) });
        }

        return new([.. nodes], Top, At(5, (-length / 2, -width / 2), (length / 2, -width / 2), (length / 2, width / 2), (-length / 2, width / 2)));
    }

    private static int Corner(Made made, Point3D at) => Enumerable.Range(0, made.Corners.Length).MinBy(k => made.Corners[k].DistanceTo(at));

    // Which corner the curve starts at, and whether it goes round the way the corners are listed.
    private static (int Corner, bool Forward) Start(Made made, Value value)
    {
        var curve = value as CurveValue ?? throw new Xunit.Sdk.XunitException($"Not a curve: {(value as ErrorValue)?.Message}");
        var first = curve.Segments[0].Edges()[0];
        var (from, n) = (first.StartPoint(), made.Corners.Length);
        var at = Corner(made, from);
        Assert.True(made.Corners[at].DistanceTo(from) < 1e-3, $"It starts at {from}, no corner of the part.");
        var way = first.EndPoint() - from;
        double Along(int to) => way.Dot((made.Corners[to] - from).Normalized());
        return (at, Along((at + 1) % n) > Along((at + n - 1) % n));
    }

    // The loop's corners from where the curve starts, the way it goes.
    private static Point3D[] Round(Made made, Value value)
    {
        var ((at, forward), n) = (Start(made, value), made.Corners.Length);
        return [.. Enumerable.Range(0, n).Select(k => made.Corners[(at + (forward ? k : n - k)) % n])];
    }

    private static Graph Graphed(Made made)
    {
        var last = made.Nodes[^1];
        Argument run = made.Steps.Length == 0 ? Ref(last) : Select("select.edges", Ref(last), made.Steps);
        return Linked([.. made.Nodes, Node("curve.of-edges", ("edges", run))]);
    }

    // The model settled, then every node given the inputs the other shape's has: the edit.
    private static async Task<(Value Was, Value Now, Graph Edited)> Edit(Made was, Made now)
    {
        var token = TestContext.Current.CancellationToken;
        var settled = await Filled(Graphed(was));
        var edited = settled;
        for (var k = 0; k < was.Nodes.Length; k++)
        {
            foreach (var (name, argument) in now.Nodes[k].Arguments)
            {
                // What it holds, not which node it uses: those are the other shape's own.
                if (argument is Literal or Graphs.Call or ArgumentList)
                {
                    edited = edited.Replace(edited[was.Nodes[k].Id].WithArgument(name, argument));
                }
            }

            edited = edited.Replace(edited[was.Nodes[k].Id] with { Suppressed = now.Nodes[k].Suppressed });
        }

        var last = settled.Nodes[^1].Id;
        return ((await new Evaluator().Evaluate(settled, token))[last], (await new Evaluator().Evaluate(edited, token))[last], edited);
    }

    private static bool Says(Value value) => value.Warnings.Any(w => w.Code == BuiltIn.SelectionChanged && w.Message.StartsWith("The ", StringComparison.Ordinal));

    // Something stated of the start, and not only that it can't be told.
    private static bool States(Value value) => Says(value) && !value.Warnings.Any(w => w.Message.StartsWith("The ", StringComparison.Ordinal) && w.Message.Contains("can't be told", StringComparison.Ordinal));

    private static async Task Sweep(int edits, double harmless, Func<Random, (Made Was, Made Now)> make)
    {
        var random = new Random(20261222);
        var (moved, still, warned, stated, back) = (0, 0, 0, 0, 0);
        var silent = new List<string>();
        for (var k = 0; k < edits; k++)
        {
            var (was, now) = make(random);
            var (before, after, edited) = await Edit(was, now);
            Assert.False(Says(before));
            var says = Says(after);
            if (Start(was, before) == Start(now, after))
            {
                still++;
                warned += says ? 1 : 0;
                Assert.False(States(after), $"It starts where it did, and yet: {string.Join("; ", after.Warnings.Select(w => w.Message))}");
                continue;
            }

            // Turned onto itself: another of the part's corners is there now, but the curve given no start is the same curve, to a
            // millionth, from the same place and the same way round. Nothing made along it differs, so nothing is said.
            if (Round(was, before).Zip(Round(now, after), (a, b) => a.DistanceTo(b)).Max() < 1e-6)
            {
                back++;
                Assert.False(says, $"It is just where it was, and yet: {string.Join("; ", after.Warnings.Select(w => w.Message))}");
                continue;
            }

            moved++;
            stated += States(after) ? 1 : 0;
            if (!says)
            {
                silent.Add($"{string.Join(" ", was.Corners)} => {string.Join(" ", now.Corners)}");
            }
            else if (moved == 1)
            {
                // The file reopened and the exported C# say so too, and give the same curve.
                Assert.True(Says(await Last(edited)));
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"{edits} edits: {moved} moved the start, {silent.Count} of them silent, {stated} stated and {moved - stated - silent.Count} \"can't be told\"; {back} were put back exactly; {still} didn't, {warned} of them \"can't be told\", none stated.");
        Assert.True(silent.Count == 0, $"{silent.Count} of {moved} moved without a word: {string.Join("; ", silent.Take(5))}");
        Assert.True(moved > edits / 20, $"Only {moved} of {edits} edits moved the start, so they try nothing.");
        Assert.True(warned <= harmless * still, $"{warned} of {still} edits that moved nothing were said.");
    }

    private static double Between(Random r, double least, double most) => Math.Round(least + ((most - least) * r.NextDouble()), 2);

    [Fact]
    public Task C_shaped_plates_resized() => Sweep(400, 0, r =>
    {
        Made One() => Plate(At(0, Bracket(r.Next(12, 80), r.Next(12, 80), r.Next(3, 11), r.Next(30, 80))));
        return (One(), One());
    });

    [Fact]
    public Task Brackets_joined_of_boxes_resized_and_turned() => Sweep(100, 0, r =>
    {
        var turn = r.Next(0, 3) == 0 ? r.Next(0, 360) : 0;
        Made One() => Joined(r.Next(12, 80), r.Next(12, 80), r.Next(3, 11), r.Next(30, 80), hole: true, r.Next(0, 2) == 0 ? turn : r.Next(0, 360));
        return (One(), One());
    });

    [Fact]
    public Task A_hole_put_in_a_bracket_where_it_is_is_no_other_start() => Sweep(60, 0.3, r =>
    {
        // Half only gain the hole, which numbers the edges afresh; the rest are resized with it, and may start elsewhere.
        var (foot, head, thick, high) = (r.Next(12, 80), r.Next(12, 80), r.Next(3, 11), r.Next(30, 80));
        var was = Joined(foot, head, thick, high, hole: false, 0);
        return (was, r.Next(0, 2) == 0 ? Joined(foot, head, thick, high, hole: true, 0) : Joined(r.Next(12, 80), head, thick, high, hole: true, 0));
    });

    [Fact]
    public Task Polygons_whose_corners_move() => Sweep(800, 0.005, r =>
    {
        var (n, x, y, by) = (r.Next(3, 9), r.Next(20, 100), r.Next(10, 100), new[] { 0.02, 0.1, 0.25 }[r.Next(0, 3)]);
        var was = Enumerable.Range(0, n).Select(k => (k + (0.5 * r.NextDouble())) * Math.Tau / n).Select(a => (X: Math.Round(x * Math.Cos(a), 2), Y: Math.Round(y * Math.Sin(a), 2))).ToArray();
        return (Plate(At(0, was)), Plate(At(0, [.. was.Select(p => (p.X + Between(r, -by * x, by * x), p.Y + Between(r, -by * y, by * y)))])));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Outlines_whose_points_are_listed_afresh_and_resized(bool raised) => Sweep(400, 1, r =>
    {
        // Each edge takes another's number, and now and then all of them the numbers they would have had for another start.
        Point3D[] One() => At(0, Bracket(r.Next(12, 80), r.Next(12, 80), r.Next(3, 11), r.Next(30, 80)));
        return (Plate(One(), raised), Plate(One(), raised, r.Next(0, 8), r.Next(0, 2) == 0));
    });

    [Fact]
    public Task Sketched_outlines_turned_and_resized() => Sweep(400, 0, r =>
    {
        var (length, width) = (r.Next(5, 60), r.Next(5, 60));
        Made One(double l, double w) => r.Next(-180, 180) is var turn
            ? Plate([.. At(0, (-l / 2, -w / 2), (l / 2, -w / 2), (l / 2, w / 2), (-l / 2, w / 2)).Select(p => Turn(p, "Z", turn))], raised: false) : null!;
        return (One(length, width), r.Next(0, 2) == 0 ? One(length, width) : One(r.Next(5, 60), r.Next(5, 60)));
    });

    [Fact]
    public Task Box_tops_turned_resized_and_moved() => Sweep(800, 0.02, r =>
    {
        // Squares too, which are the same each way round, and half turns, which leave the box where it was.
        var (length, width) = (r.Next(5, 60), r.Next(5, 60));
        width = r.Next(0, 4) == 0 ? length : width;
        var turn = r.Next(0, 3) == 0 ? 0 : r.Next(-180, 180);
        return (Block(length, width, "Z", turn, Top), r.Next(0, 4) switch
        {
            0 => Block(length, width, "Z", turn + (90 * r.Next(1, 4)), Top),
            1 => Block(length, width, "Z", r.Next(-180, 180), Top, r.Next(-50, 50)),
            2 => Block(r.Next(5, 60), width, "Z", turn, Top, r.Next(-50, 50)),
            _ => Block(r.Next(5, 60), r.Next(5, 60), "Z", r.Next(-180, 180), Top),
        });
    });

    [Fact]
    public async Task A_loop_tipped_over_about_any_axis()
    {
        // The box's top by its edges' numbers, so that it is the same loop wherever it is turned to.
        var edges = ((PartValue)await Last(Box(40, 20, 10))).Part.Edges();
        var top = $".Numbered({string.Join(", ", Enumerable.Range(0, edges.Count).Where(k => edges[k].StartPoint().Z > 4.9 && edges[k].EndPoint().Z > 4.9))})";
        await Sweep(400, 0, r =>
        {
            var (length, width, axis) = (r.Next(5, 60), r.Next(5, 60), "XYZ"[r.Next(0, 3)].ToString());
            return (Block(length, width, axis, r.Next(-180, 180), top), Block(length, width, axis, r.Next(-180, 180), top));
        });
    }

    [Fact]
    public async Task Where_a_wall_crosses_a_brackets_arms_is_the_same_edge_or_it_is_said()
    {
        // A wall's face across the arms, moved about: it meets each arm twice, on edges that never meet one another, so which edge the
        // place taken is on says whether it is the one it was.
        var random = new Random(20261222);
        var (moved, still, warned) = (0, 0, 0);
        for (var k = 0; k < 800; k++)
        {
            var (thick, high) = (random.Next(3, 11), random.Next(30, 80));
            var which = new[] { "first", "last", "number" }[random.Next(0, 3)];
            (Made Plate, Node Box, Node Wall, Point3D[] Corners) One()
            {
                var corners = At(10, Bracket(random.Next(15, 80), random.Next(15, 80), thick, high));
                var box = Box(100, random.Next(0, 2) == 0 ? 400 : random.Next(400, 500), 60);
                return (Plate(corners), box, Moved(box, random.Next(12, 60) + 50.5, 0, 0), corners);
            }

            var (was, now) = (One(), One());
            // The number changed too, a time in three: then it is another place, but for a few that come to the same edge.
            var number = random.Next(1, 5);
            var another = random.Next(0, 3) == 0 ? random.Next(1, 5) : number;
            Node Met((Made Plate, Node Box, Node Wall, Point3D[]) of) => Node("point.meeting", ("curve", Select("select.edges", Ref(of.Plate.Nodes[^1]), Top)),
                ("face", Select("select.faces", Ref(of.Wall), ".GroupBy(Axis.X).First()")), ("which", Choice(which)), ("number", Plain(number)));
            var graph = Linked([.. was.Plate.Nodes, was.Box, was.Wall, Met(was)]);
            var token = TestContext.Current.CancellationToken;
            var settled = await Filled(graph);
            var edited = settled.Replace(settled[was.Plate.Nodes[0].Id].WithArgument("points", now.Plate.Nodes[0].Arguments["points"]));
            edited = edited.Replace(edited[was.Wall.Id].WithArgument("by", now.Wall.Arguments["by"]));
            edited = edited.Replace(edited[was.Box.Id].WithArgument("width", now.Box.Arguments["width"]));
            var last = graph.Nodes[^1].Id;
            edited = edited.Replace(edited[last].WithArgument("number", Plain(another)));
            if ((await new Evaluator().Evaluate(settled, token))[last] is not VectorValue before || (await new Evaluator().Evaluate(edited, token))[last] is not VectorValue after)
            {
                continue; // it misses both arms, or there is no second place
            }

            int Edge(Point3D[] c, VectorValue v) => Enumerable.Range(0, c.Length).Single(e =>
                Math.Abs(c[e].Y - v.Y) < 1e-6 && Math.Abs(c[(e + 1) % c.Length].Y - v.Y) < 1e-6);
            var renumbered = which == "number" && another != number;
            var says = after.Warnings.Any(w => w.Code == BuiltIn.SelectionChanged && !w.Message.StartsWith("Curve:", StringComparison.Ordinal) && !w.Message.StartsWith("Face:", StringComparison.Ordinal));
            Assert.True(says || !renumbered, $"{number} made {another}, and nothing said.");
            if (Edge(was.Corners, before) != Edge(now.Corners, after))
            {
                moved++;
                Assert.True(says, $"{which} {number}: ({before.X}, {before.Y}) => ({after.X}, {after.Y}) of {string.Join(" ", was.Corners)} => {string.Join(" ", now.Corners)}");
            }
            else
            {
                still++;
                warned += says && !renumbered && !after.Warnings.Any(w => w.Message.StartsWith("The curve now meets the face", StringComparison.Ordinal)) ? 1 : 0;
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"{moved + still} edits: {moved} took another place, all said; {still} didn't, {warned} of them said for more than a change of count.");
        Assert.True(moved > 40 && still > 40);
        Assert.Equal(0, warned);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(2)]
    [InlineData(5)]
    public async Task Corners_rounded_elsewhere_never_say_that_the_start_moved(double radius)
    {
        // The start stays where it is in each of these, but the loop's edges are renumbered. A rectangle is the same turned round, so
        // that it lies where it did proves nothing: that it can't be told is all there is to say.
        foreach (var (length, width) in new[] { (40.0, 20.0), (30, 30), (25, 60) })
        {
            foreach (var (was, now) in new[] { (new int[0], new[] { 0 }), ([0], [3]), ([0], [1]), ([3], [0]), ([1], [0]), ([0, 1], [1, 3]) })
            {
                var (_, after, _) = await Edit(Eased(length, width, radius, was), Eased(length, width, radius, now));
                Assert.False(States(after), string.Join("; ", after.Warnings.Select(w => w.Message)));
            }
        }
    }

    // A plate, and a feature put in it that leaves the picked loop as it was, or not yet: its nodes, and which of them switches it on.
    private static (Node[] Nodes, Node Box, Node Turned, Node Feature) Featured(double length, double width, string feature, double x)
    {
        var box = Box(length, width, 10);
        var turned = Turned(box, "Z", 0);
        // A cylinder stands on its base, a box is about its middle. A pocket goes in from below and a boss stands on the bottom, so that the top's straight edges are still the one loop.
        var tool = feature is "hole" or "blind hole" ? Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(feature == "hole" ? 40 : 12))) : Box(6, 5, 12);
        var placed = Moved(tool, x, 1, feature switch { "hole" => -20, "blind hole" => 1, _ => -7 });
        var made = Node(feature == "boss" ? "op.join" : "op.cut", ("target", Ref(turned)), ("tool", Ref(placed))) with { Suppressed = true };
        return ([box, turned, tool, placed, made], box, turned, made);
    }

    [Theory]
    [InlineData("hole")]
    [InlineData("blind hole")]
    [InlineData("pocket")]
    [InlineData("boss")]
    public async Task A_feature_put_in_a_plate_that_moves_nothing_says_nothing(string feature)
    {
        var token = TestContext.Current.CancellationToken;
        var words = new List<string>();
        foreach (var (length, width) in new[] { (40.0, 20.0), (30, 30), (25, 60) })
        {
            foreach (var x in new[] { 0.0, 4 })
            {
                var (nodes, box, turned, made) = Featured(length, width, feature, x);
                var top = Select("select.edges", Ref(made), ".Where(GeomType.Line)" + Top);
                // The loop's start; one edge's; and where the loop crosses a wall, the first place and the second.
                var wall = Box(100, 200, 60);
                var stood = Moved(wall, 55, 0, 0);
                var face = Select("select.faces", Ref(stood), ".GroupBy(Axis.X).First()");
                Node[] takers =
                [
                    Node("curve.of-edges", ("edges", top)),
                    Node("curve.of-edges", ("edges", Select("select.edges", Ref(made), ".Where(GeomType.Line).ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()"))),
                    Node("point.meeting", ("curve", top), ("face", face), ("which", Choice("first"))),
                    Node("point.meeting", ("curve", top), ("face", face), ("which", Choice("number")), ("number", Plain(2))),
                ];
                var settled = await Filled(Linked([.. nodes, wall, stood, .. takers]));
                async Task<string[]> Said(Graph graph)
                {
                    var results = await new Evaluator().Evaluate(graph, token);
                    return [.. takers.Select(t => results[t.Id]).Select(v => v is ErrorValue e ? throw new Xunit.Sdk.XunitException(e.Message)
                        : v.Warnings.FirstOrDefault(w => w.Code == BuiltIn.SelectionChanged && (w.Message.StartsWith("The ", StringComparison.Ordinal) || w.Message.StartsWith("Which place", StringComparison.Ordinal)))?.Message ?? "")];
                }

                Graph With(Graph graph) => graph.Replace(graph[made.Id] with { Suppressed = false });
                Graph Longer(Graph graph) => graph.Replace(graph[box.Id].WithArgument("length", Mm(length + 7)));
                Graph Half(Graph graph) => graph.Replace(graph[turned.Id].WithArgument("angle", Deg(180)));

                Assert.All(await Said(With(settled)), w => Assert.Equal("", w));
                double Volume(Value v) => Assert.IsType<PartValue>(v).Part.Volume;
                var volume = Volume((await new Evaluator().Evaluate(With(settled), token))[made.Id]);
                Assert.True(feature == "boss" ? volume > (length * width * 10) + 1 : volume < (length * width * 10) - 1, $"The {feature} does nothing: {volume}.");
                Assert.All(await Said(Longer(settled)), w => Assert.Equal("", w));
                // Resized with it, or in a later edit: the model compared is the same, so the words are too; and none says that it moved.
                var resized = await Said(Longer(With(settled)));
                Assert.All(resized, w => Assert.True(w.Length == 0 || w.Contains("can't be told", StringComparison.Ordinal), w));
                words.Add($"{feature} at {x} in {length} by {width}, resized: {string.Join(" / ", resized.Select(w => w.Length == 0 ? "nothing" : "can't be told"))}");
                // Turned by half, with it or before it, the outline is just where it was, and so is where it starts, by the rule: nothing is
                // said, though another of the part's corners is there now (owner, 22 December 2026: a curve given a Start says it).
                var had = await Filled(With(Linked([.. nodes, wall, stood, .. takers])));
                Assert.Equal("", (await Said(Half(had)))[0]);
                Assert.Equal("", (await Said(Half(settled)))[0]);
                var drilled = await Said(With(Half(settled)));
Assert.Equal("", drilled[0]);
                // Made longer too, it is no longer what was remembered, and is said again.
                Assert.NotEqual("", (await Said(Longer(With(Half(settled)))))[0]);
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine(string.Join("\n", words));
    }
}
