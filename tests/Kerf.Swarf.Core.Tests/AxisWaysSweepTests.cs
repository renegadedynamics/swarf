using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// An axis taken from an edge or a face keeps the way it ran when it was picked (D10; <see cref="KeptWays"/>): whatever the shape
/// is tilted, turned or moved to, through every operation that takes an axis, nothing turns the other way without an error. What
/// it should be is worked out here, by turning the way it was picked with the shape, and never by the rule under test.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(20, "Every operation that takes an axis, from each kind of edge and face, each compiled twice over: up to 17 s a case, 110 s in all, on a loaded machine (23 December 2026).")]
public sealed class AxisWaysSweepTests(ITestOutputHelper output)
{
    private static readonly Vector3D X = new(1, 0, 0), Y = new(0, 1, 0), Z = new(0, 0, 1);

    // The test's own turn about an axis through the origin (Rodrigues).
    private static Vector3D Turned(Vector3D v, Vector3D about, double degrees)
    {
        var k = about * (1 / Math.Sqrt(about.Dot(about)));
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        return v * cos + k.Cross(v) * sin + k * (k.Dot(v) * (1 - cos));
    }

    private static double Degrees(Vector3D a, Vector3D b) => Math.Atan2(Math.Sqrt(a.Cross(b).Dot(a.Cross(b))), a.Dot(b)) * 180 / Math.PI;

    // Up, else towards +X, else +Y: which way a pick points a line, in the test's own words.
    private static Vector3D PickedWay(Vector3D d) =>
        (Math.Abs(d.Z) > 1e-9 ? d.Z : Math.Abs(d.X) > 1e-9 ? d.X : d.Y) < 0 ? d * -1 : d;

    private static readonly double[] Hairs = [0, 1e-10, 1e-7, 0.001, 0.5];

    // Every awkward way a line can run: along each axis and half way between, and a hair either side of each.
    private static IEnumerable<Vector3D> Lines()
    {
        foreach (var (x, y, z) in from x in new[] { -1, 0, 1 } from y in new[] { -1, 0, 1 } from z in new[] { -1, 0, 1 } where (x, y, z) != (0, 0, 0) select (x, y, z))
        {
            foreach (var hair in Hairs)
            {
                foreach (var about in new[] { X, Y, Z })
                {
                    yield return Turned(new Vector3D(x, y, z), about, hair);
                    yield return Turned(new Vector3D(x, y, z), about, -hair);
                }
            }
        }
    }

    [Fact]
    public void However_far_it_is_turned_in_small_steps_an_axis_goes_with_its_line_or_is_refused_before_it_turns_round()
    {
        var (told, refused) = (0, 0);
        foreach (var line in Lines())
        {
            var way = KeptWays.Picked(line);
            Assert.True(Degrees(KeptWays.Along(line, way)!.Value, PickedWay(line)) < 1e-6, $"{line} was picked pointing {way}");
            foreach (var about in new[] { X, Y, Z, new Vector3D(1, 2, 3), new Vector3D(-3, 1, 0.2) })
            {
                foreach (var side in new[] { 1, -1 })
                {
                    for (var angle = 0.0; angle <= 180; angle += 2.5)
                    {
                        // Whichever way Kerf runs the edge this time.
                        var now = Turned(line, about, angle * side);
                        var (one, other) = (KeptWays.Along(now, way), KeptWays.Along(now * -1, way));
                        Assert.Equal(one is null, other is null);
                        if (one is null)
                        {
                            refused++;
                            break; // said: past here the way it was picked is the maker's to say again
                        }

                        told++;
                        var meant = Turned(PickedWay(line), about, angle * side);
                        Assert.True(Degrees(one.Value, meant) < 1e-5 && Degrees(other!.Value, meant) < 1e-5, $"{line} pointing {way}, turned {angle * side}° about {about}: {one}, not {meant}");
                    }
                }
            }
        }

        output.WriteLine($"{told} told, {refused} refused");
        Assert.True(told > 10000 && refused > 500);
    }

    [Theory]
    [InlineData(84.9, true)]
    [InlineData(85.1, false)]
    [InlineData(90, false)]
    [InlineData(94.9, false)]
    public void Within_five_degrees_of_square_to_its_way_it_is_refused_saying_both_ways(double angle, bool told)
    {
        var line = Axis3D.Through(new Point3D(1, 2, 3), Turned(X, Z, angle));
        if (told)
        {
            Assert.True(Degrees(Along(KeptWays.Of(line, "plus-x", "The edge")), Turned(X, Z, angle)) < 1e-6);
            Assert.True(Degrees(Along(KeptWays.Of(line, "minus-x", "The edge")), Turned(X, Z, angle) * -1) < 1e-6);
            return;
        }

        var e = Assert.Throws<Refused>(object? () => KeptWays.Of(line, "plus-x", "The edge"));
        Assert.Equal("swarf.axis-way", e.Code);
        Assert.Contains("within 5° of square to +X", e.Said, StringComparison.Ordinal);
        Assert.Contains("+Y", e.Try, StringComparison.Ordinal);
        Assert.Contains("−Y", e.Try, StringComparison.Ordinal);
    }

    private static Vector3D Along(Axis3D a) => new(a.Direction.X, a.Direction.Y, a.Direction.Z);

    // ----- Through every operation that takes an axis

    // Inputs that take an axis, by their kind: a new operation with one is swept with no word here.
    private static IEnumerable<(Operation Operation, Parameter Parameter)> Taking() =>
        Registry.Default.All.SelectMany(o => o.Parameters.Where(p => p.Kind == ValueKind.Axis).Select(p => (o, p)));

    // What the axis is taken from, before it is tilted: which way its line runs, and a point on it.
    private static (Node Node, Func<Argument, Selector> Pick, Vector3D Line, Point3D Through) From(string source) => source switch
    {
        // By its number, which stays its own however the block is turned; that it does is checked by where the axis runs.
        "edge" => (Box(12, 8, 30).Named("post"), of => Select("select.edges", of, ".Numbered(0)"), default, default),
        "cylinder" => (Node("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30))).Named("post"), of => Select("select.faces", of, ".Where(GeomType.Cylinder)"), Z, new Point3D(0, 0, 0)),
        _ => (Box(12, 8, 30).Named("post"), of => Select("select.faces", of, ".Numbered(0)"), default, default),
    };

    [Theory]
    [InlineData("edge", 1)]
    [InlineData("edge", 2)]
    [InlineData("cylinder", 1)]
    [InlineData("cylinder", 2)]
    [InlineData("flat face", 1)]
    [InlineData("edge", 3)]
    [InlineData("cylinder", 3)]
    public async Task Every_operation_turns_the_way_it_was_picked_in_the_graph_and_in_the_code_with_its_numbers_changed(string source, int pose)
    {
        var token = TestContext.Current.CancellationToken;
        var (post, pick, line, through) = From(source);
        if (line == default)
        {
            // Which edge or face number 0 is, read once off the block as it was made.
            var plain = Node("axis." + (source == "edge" ? "of-edge" : "of-face"), (source == "edge" ? "edge" : "face", pick(Ref(post))));
            foreach (var way in new[] { "plus-x", "plus-y", "plus-z" })
            {
                var asked = plain.WithArgument("points", Choice(way));
                if ((await new Evaluator().Evaluate(Linked(post, asked), token))[asked.Id] is AxisValue known)
                {
                    (line, through) = (Along(known.Axis), known.Axis.Origin);
                }
            }

            Assert.NotEqual(default, line);
        }

        // Laid along X (then a hair's tilt about Y takes one end up, the other down), along Y (tilted about X), or upright.
        var (goal, about, key) = pose switch { 1 => (X, Y, "Y"), 2 => (Y, X, "X"), _ => (Z, X, "X") };
        var (layAbout, layKey) = new[] { (X, "X"), (Y, "Y"), (Z, "Z") }.First(k => Math.Abs(Turned(line, k.Item1, 90).Dot(goal)) > 0.99 || Math.Abs(line.Dot(goal)) > 0.99);
        var lay = Math.Abs(line.Dot(goal)) > 0.99 ? 0 : 90;
        var laid = Node("op.rotate", ("shape", Ref(post)), ("axis", AxisOf(layKey)), ("angle", Deg(lay))).Named("laid");
        var tilt = Node("value.number", ("kind", Choice("angle")), ("value", Deg(0))).Named("tilt") with { IsParameter = true };
        var tilted = Node("op.rotate", ("shape", Ref(laid)), ("axis", AxisOf(key)), ("angle", Ref(tilt))).Named("tilted");
        var moved = Node("op.move", ("shape", Ref(tilted)), ("by", Vector(3, -4, 5))).Named("moved");
        var (start, at) = (Turned(line, layAbout, lay), Turned(through - new Point3D(0, 0, 0), layAbout, lay));
        var picked = PickedWay(start);
        var points = KeptWays.Picked(start);

        double[] tilts = [1e-7, -1e-7, 0.01, -20, 88];
        double[] inCode = [-1e-7, 88]; // each program takes its time to compile
        var (programs, given, expected, wrong) = (new List<string>(), new List<IReadOnlyDictionary<string, object?>>(), new List<(string Name, Value Last)>(), new List<string>());
        var told = new HashSet<string>();
        foreach (var (operation, parameter) in Taking())
        {
            var name = $"{operation.Id}.{parameter.Name}";
            foreach (var angle in tilts)
            {
                var way = Turned(picked, about, angle);
                var p = Turned(at, about, angle) + new Vector3D(3, -4, 5);
                (Graph Graph, NodeId Own) Of(Func<Argument, Argument> axis) => Whole(operation, parameter, [post, laid, tilt.WithArgument("value", Deg(angle)), tilted, moved], axis);
                Argument Written(double sign) => new Call("axis.along", 1, Graphs.Node.Args(("point", Vector(p.X, p.Y, p.Z)), ("direction", Vector(way.X * sign, way.Y * sign, way.Z * sign))));
                async Task<(Value Own, Value Last)> Both((Graph Graph, NodeId Own) g)
                {
                    var all = await new Evaluator().Evaluate(g.Graph, token);
                    Made(all, [post, laid, tilt, tilted, moved]);
                    return (all[g.Own], all[g.Graph.Nodes[^1].Id]);
                }

                var taken = Of(of => PointingOf(pick(of), source == "edge", points));
                var (kept, last) = await Both(taken);
                var (meant, other) = ((await Both(Of(_ => Written(1)))).Own, (await Both(Of(_ => Written(-1)))).Own);
                var called = string.Create(CultureInfo.InvariantCulture, $"{name} at {angle}°");
                if (inCode.Contains(angle))
                {
                    programs.Add(CSharpExport.Export(Zeroed(taken.Graph, tilt.Id)));
                    given.Add(new Dictionary<string, object?> { ["tilt"] = angle });
                    expected.Add((called, last));
                }

                if (angle == 88)
                {
                    if (kept is not ErrorValue { Code: KeptWays.BadAxis } e || e.Input != parameter.Name)
                    {
                        wrong.Add($"{called}: not refused by its input: {(kept as ErrorValue)?.Input} {Said(kept)}");
                    }
                }
                else if (!Alike(kept, meant))
                {
                    wrong.Add($"{called}: {Said(kept)}, not {Said(meant)}{(Alike(kept, other) ? ": the other way round" : "")}");
                }
                else if (!Alike(meant, other))
                {
                    told.Add(name);
                }
            }
        }

        foreach (var ((name, last), made) in expected.Zip(ExportSweep.Build(programs, null, given)))
        {
            // A revolve about an axis square to its sketch, but for a hair, makes a solid of no volume, which the node alone refuses.
            if (last is not ErrorValue { Code: "swarf.no-volume" } && !ExportSweep.Same(last, made, out var why))
            {
                wrong.Add($"{name}: the code isn't as the graph: {why}");
            }
        }

        output.WriteLine($"{programs.Count} programs; which way matters to: {string.Join(", ", told.Order(StringComparer.Ordinal))}");
        output.WriteLine($"and not to: {string.Join(", ", Taking().Select(t => $"{t.Operation.Id}.{t.Parameter.Name}").Except(told).Order(StringComparer.Ordinal))}");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.Contains("op.rotate.axis", told);
        Assert.Contains("op.pattern-line.direction", told);
        Assert.Contains("op.pattern-circle.axis", told);
        Assert.Contains("asm.part.axis", told);
    }

    // Place against's Axes in line takes no axis input, and turns a part by two round faces' axes all the same.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_peg_placed_in_a_level_hole_never_turns_over_when_either_tilts_a_hair(bool pegTilts)
    {
        var token = TestContext.Current.CancellationToken;
        var tilt = Node("value.number", ("kind", Choice("angle")), ("value", Deg(0))).Named("tilt") with { IsParameter = true };
        // A peg with a bar across one end, so which way round it is in can be seen; both lie along X.
        var rod = Node("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30))).Named("rod");
        var bar = Box(20, 4, 4).Named("bar");
        var peg = Node("op.join", ("target", Ref(rod)), ("tool", Ref(bar))).Named("peg");
        var sleeve = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(10))).Named("sleeve");
        Node Laid(Node of) => Node("op.rotate", ("shape", Ref(of)), ("axis", AxisOf("Y")), ("angle", Deg(90)));
        var (laidPeg, laidSleeve) = (Laid(peg).Named("laid_peg"), Laid(sleeve).Named("laid_sleeve"));
        var tilted = Node("op.rotate", ("shape", Ref(pegTilts ? laidPeg : laidSleeve)), ("axis", AxisOf("Y")), ("angle", Ref(tilt))).Named("tilted");
        var (mine, theirs) = pegTilts ? (tilted, laidSleeve) : (laidPeg, tilted);
        var placed = Node("op.place-against", ("face", Select("select.faces", Ref(mine), ".Where(GeomType.Cylinder).GroupBy(ShapeKey.Area).Last()")),
            ("against", Select("select.faces", Ref(theirs), ".Where(GeomType.Cylinder)")), ("how", Choice("axes")), ("face-points", Choice("plus-x")), ("against-points", Choice("plus-x")));
        double[] tilts = [0, 1e-7, -1e-7, 0.01, -0.01, 88];
        Graph At(double angle) => Linked(tilt.WithArgument("value", Deg(angle)), rod, bar, peg, sleeve, laidPeg, laidSleeve, tilted, placed);
        var code = CSharpExport.Export(At(0));
        var built = ExportSweep.Build([.. tilts.Select(_ => code)], null, [.. tilts.Select(a => new Dictionary<string, object?> { ["tilt"] = a })]);
        PartValue? level = null;
        foreach (var (angle, made) in tilts.Zip(built))
        {
            var all = await new Evaluator().Evaluate(At(angle), token);
            Made(all, [rod, peg, sleeve, laidPeg, laidSleeve, tilted]);
            var value = all[placed.Id];
            Assert.True(ExportSweep.Same(value, made, out var why), $"{angle}°: {why}");
            if (angle == 88)
            {
                var e = Assert.IsType<ErrorValue>(value);
                Assert.Equal((KeptWays.BadAxis, pegTilts ? "face-points" : "against-points"), (e.Code, e.Input));
                continue;
            }

            var part = value as PartValue ?? throw new Xunit.Sdk.XunitException($"{angle}°: {Said(value)}");
            level ??= part;
            var (was, now) = (level.Part.Bounds().Value, part.Part.Bounds().Value);
            Assert.True(was.Minimum.DistanceTo(now.Minimum) < 0.05 && was.Maximum.DistanceTo(now.Maximum) < 0.05, $"{angle}°: turned over: {now}, not {was}");
        }
    }

    // The exported program is of the shape before it was tilted, and is run with the tilt given: the code decides, not the export.
    private static Graph Zeroed(Graph graph, NodeId tilt) => graph.Replace(graph.Find(tilt)!.Node.WithArgument("value", Deg(0)));

    private static (Graph Graph, NodeId Own) Whole(Operation operation, Parameter parameter, Node[] before, Func<Argument, Argument> axis)
    {
        var (node, graph) = SurfaceSweepTests.Case(operation, parameter, "alone", before[0], before[^1], axis);
        // Part of a turn: none at all, or all the way round, is the same either way.
        foreach (var angle in operation.Parameters.Where(p => p.Kind == ValueKind.Number && p.Dimension == Dimension.Angle && p.Name is "angle" or "turn" && !node.Arguments.ContainsKey(p.Name)))
        {
            node = node.WithArgument(angle.Name, Deg(50));
        }

        // A part of an assembly goes nowhere else.
        var last = operation.Id == Flow.Part ? Asm.Assembly("made", node) : node;
        return (graph with { Nodes = [.. graph.Nodes.Where(n => n.Id != node.Id && before.All(b => b.Id != n.Id)), .. before, last] }, node.Id);
    }

    // Every shape before the one swept must be made, or the sweep is of nothing.
    private static void Made(IReadOnlyDictionary<NodeId, Value> all, IEnumerable<Node> before) =>
        Assert.All(before, b => Assert.False(all[b.Id] is ErrorValue, $"{b.Name}: {Said(all[b.Id])} {(all[b.Id] as ErrorValue)?.Try}"));

    private static string Said(Value v) => v is ErrorValue e ? $"{e.Code}: {e.Message}" : v is PartValue p ? $"{v.Summary} in {p.Part.Bounds().Value}" : v.Summary;

    // Whether two results are the same, to a thousandth of a millimetre, by what a maker would see of them.
    private static bool Alike(Value a, Value b) => (a, b) switch
    {
        (ErrorValue x, ErrorValue y) => x.Code == y.Code,
        (AxisValue x, AxisValue y) => Degrees(Along(x.Axis), Along(y.Axis)) < 1e-4,
        (PlacedValue x, PlacedValue y) => Alike(x.Placed, y.Placed),
        (PlaneValue x, PlaneValue y) => x.Summary == y.Summary,
        (PartValue x, PartValue y) => Math.Abs(x.Part.Volume - y.Part.Volume) < 1e-3 * Math.Max(1, x.Part.Volume) &&
                                      x.Part.Bounds().Value is var m && y.Part.Bounds().Value is var n && m.Minimum.DistanceTo(n.Minimum) < 1e-2 && m.Maximum.DistanceTo(n.Maximum) < 1e-2,
        _ => a.GetType() == b.GetType() && a.Summary == b.Summary,
    };
}
