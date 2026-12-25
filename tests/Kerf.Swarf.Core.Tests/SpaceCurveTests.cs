using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.BothWays;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Curves in space (step 11 of docs/kerf-features.md): a line, a polyline and a spline through points, and edges picked on a
/// solid as one curve, each with its start, its way and its end stated. Lengths and places by hand, in the graph, the graph
/// reopened and the C# it exports; and the list of points they take, however it is given.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(16, "Many curves, each built in the graph, from its file and in compiled C#: up to 16 s a case, 71 s in all on a loaded machine (25 December 2026).")]
public sealed class SpaceCurveTests
{
    private static Argument Pts(params (double X, double Y, double Z)[] points) => new ArgumentList([.. points.Select(p => (Argument)Vector(p.X, p.Y, p.Z))]);

    private static Node Polyline(Argument points, string ends = "open") => Node("curve.polyline", ("points", points), ("ends", Choice(ends)));

    private static Node Spline(Argument points, string ends = "open", (double X, double Y, double Z)? leaves = null, (double X, double Y, double Z)? arrives = null)
    {
        var node = Node("curve.spline", ("points", points), ("ends", Choice(ends)));
        node = leaves is { } l ? node.WithArgument("leaves", Vector(l.X, l.Y, l.Z)) : node;
        return arrives is { } a ? node.WithArgument("arrives", Vector(a.X, a.Y, a.Z)) : node;
    }

    private static CurveValue Curve(Value v) => v as CurveValue ?? throw new Xunit.Sdk.XunitException($"Not a curve: {v} {(v as ErrorValue)?.Code} {(v as ErrorValue)?.Message} {(v as ErrorValue)?.Detail}");

    private static void Runs(CurveValue curve, (double X, double Y, double Z) from, (double X, double Y, double Z) to, double length)
    {
        Near(new Point3D(from.X, from.Y, from.Z), curve.Start);
        Near(new Point3D(to.X, to.Y, to.Z), curve.End);
        Assert.Equal(length, curve.Length, 1e-6);
        for (var k = 1; k < curve.Segments.Count; k++)
        {
            Near(curve.Segments[k - 1].PositionAt(1), curve.Segments[k].PositionAt(0));
        }
    }

    private static readonly (double, double, double)[] Bent = [(0, 0, 0), (0, 0, 20), (30, 0, 20), (30, 40, 20)];

    [Fact]
    public async Task A_line_runs_from_one_point_to_the_other()
    {
        Runs(Curve(await Last(Node("curve.line", ("start", Vector(1, 2, 3)), ("end", Vector(1, 5, -1))))), (1, 2, 3), (1, 5, -1), 5);
        Runs(Curve(await Last(Node("curve.line", ("start", Vector(1, 5, -1)), ("end", Vector(1, 2, 3))))), (1, 5, -1), (1, 2, 3), 5);
        Runs(Curve(await Last(Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(0.001, 0, 0))))), (0, 0, 0), (0.001, 0, 0), 0.001);
        Runs(Curve(await Last(Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(0, 0, 1e6))))), (0, 0, 0), (0, 0, 1e6), 1e6);
        Assert.Equal("swarf.points-together", ErrorOf(await Last(Node("curve.line", ("start", Vector(1, 2, 3)), ("end", Vector(1, 2, 3.00001))))).Code);
    }

    // A point that is off inside a List leaves another curve, so it is said: in the graph, from the exported code, and of one added to by a Push. And
    // what is wrong with a point is said by the place it has in the List as it is seen.
    [Fact]
    public async Task A_point_that_is_off_in_a_List_is_said_on_the_curve_made_without_it()
    {
        static Node Point(double x, double y, double z, bool on = true) => Node("value.vector", ("x", Mm(x)), ("y", Mm(y)), ("z", Mm(z))) with { Suppressed = !on };
        static Node Points(params Node[] items) => Node("value.list").WithBlocks(Graphs.Block.Of("items", items));
        var token = TestContext.Current.CancellationToken;
        async Task Says(string words, params Node[] nodes)
        {
            foreach (var ending in new[] { Polyline(Up), Polyline(Up, "closed"), Spline(Up), Spline(Up, "both", (0, 0, 1), (1, 0, 0)) })
            {
                var graph = Linked([.. nodes, ending]);
                var value = Curve((await new Evaluator().Evaluate(graph, token))[graph.Nodes[^1].Id]);
                Assert.Equal(words, Assert.Single(value.Warnings, w => w.Code == BuiltIn.PointOff).Message);
                var kept = new List<IReadOnlyList<string>>();
                var built = Assert.Single(ExportSweep.Build([CSharpExport.Export(graph)], null, words: kept));
                Assert.True(ExportSweep.Same(value, built, out var why), why);
                Assert.Contains(kept.Single(), w => w.Contains(words, StringComparison.Ordinal));
            }
        }

        const string second = "Item 2 of the list of points is off, so the curve was made without it.";
        var four = Points(Point(0, 0, 0), Point(5, 5, 5, on: false), Point(0, 0, 20), Point(30, 0, 20));
        await Says(second, four);
        await Says(second, four, Node("list.push", ("list", Up), ("item", Vector(30, 40, 20))));
        await Says("Items 1 and 3 of the list of points are off, so the curve was made without them.", Points(Point(9, 9, 9, on: false), Point(0, 0, 0), Point(5, 5, 5, on: false), Point(0, 0, 20), Point(30, 0, 20)));
        async Task Refuses(string words, params Node[] points)
        {
            foreach (var ending in new[] { Polyline(Up), Spline(Up) })
            {
                var error = ErrorOf(await Last(Points(points), ending));
                Assert.Contains(words, $"{error.Message} {error.Try}", StringComparison.Ordinal);
            }
        }

        await Refuses("Points 2 and 4 are at one place", Point(0, 0, 0), Point(0, 0, 20), Point(5, 5, 5, on: false), Point(0, 0, 20));
        await Refuses("Or turn on those in the list that are off.", Point(0, 0, 0), Point(0, 0, 20, on: false));
    }

    [Fact]
    public async Task A_polyline_goes_from_point_to_point_and_closed_back_to_the_first()
    {
        Runs(Curve(await Last(Polyline(Pts(Bent)))), (0, 0, 0), (30, 40, 20), 90);
        Runs(Curve(await Last(Polyline(Pts([.. Bent.Reverse()])))), (30, 40, 20), (0, 0, 0), 90);
        var closed = Curve(await Last(Polyline(Pts((0, 0, 5), (30, 0, 5), (30, 40, 5)), "closed")));
        Runs(closed, (0, 0, 5), (0, 0, 5), 120);
        Assert.True(closed.Closed);
        Runs(Curve(await Last(Polyline(Pts((0, 0, 0), (5, 0, 0))))), (0, 0, 0), (5, 0, 0), 5);
    }

    [Fact]
    public async Task Points_that_make_no_curve_are_refused_by_their_numbers()
    {
        async Task Refuses(string code, string message, Node node)
        {
            var error = ErrorOf(await Last(node));
            Assert.Equal((code, message, "points"), (error.Code, error.Message, error.Input));
        }

        await Refuses("swarf.points-together", "Points 2 and 3 are at one place, (0, 0, 20) mm: a polyline can't go from a point to itself.", Polyline(Pts((0, 0, 0), (0, 0, 20), (0, 0, 20.00001), (9, 0, 0))));
        await Refuses("swarf.points-together", "Points 1 and 2 are at one place, (0, 0, 0) mm: a spline can't go from a point to itself.", Spline(Pts((0, 0, 0), (0, 0, 0))));
        await Refuses("swarf.too-few-points", "A polyline needs at least two points; it was given one.", Polyline(Pts((0, 0, 0))));
        await Refuses("swarf.too-few-points", "A spline needs at least two points; it was given none.", Spline(Pts()));
        await Refuses("swarf.too-few-points", "A closed polyline needs at least three points; it was given two.", Polyline(Pts((0, 0, 0), (9, 0, 0)), "closed"));
        await Refuses("swarf.too-few-points", "A closed spline needs at least three points; it was given two.", Spline(Pts((0, 0, 0), (9, 0, 0)), "closed"));
        foreach (var node in new[] { Polyline(Pts((0, 0, 0), (9, 0, 0), (9, 9, 0), (0, 0, 0)), "closed"), Spline(Pts((0, 0, 0), (9, 0, 0), (9, 9, 0), (0, 0, 0)), "closed") })
        {
            Assert.StartsWith("The last point is the first, (0, 0, 0) mm", ErrorOf(await Last(node)).Message);
        }

        await Refuses("swarf.points-together", "The polyline's last point is its first, (0, 0, 0) mm, though its ends are open.", Polyline(Pts((0, 0, 0), (9, 0, 0), (9, 9, 0), (0, 0, 0))));
    }

    [Theory]
    [InlineData("crosses", "(10, 10, 0)", new double[] { 0, 0, 0, 20, 20, 0, 20, 0, 0, 0, 20, 0 })]
    [InlineData("passes a corner twice", "(10, 10, 0)", new double[] { 0, 0, 0, 10, 10, 0, 20, 20, 0, 20, 0, 0, 10, 10, 0, 0, 20, 0 })]
    [InlineData("doubles back", "(5, 0, 0)", new double[] { 0, 0, 0, 10, 0, 0, 5, 0, 0 })]
    [InlineData("ends on itself", "(10, 0, 0)", new double[] { 0, 0, 0, 20, 0, 0, 20, 20, 0, 10, 0, 0 })]
    [InlineData("passes over, 1 mm up", null, new double[] { 0, 0, 0, 20, 20, 0, 20, 0, 1, 0, 20, 1 })]
    [InlineData("a sharp corner", null, new double[] { 0, 0, 0, 20, 0, 0, 0, 0.1, 0 })]
    public async Task A_polyline_that_comes_back_on_itself_is_made_and_says_where(string how, string? place, double[] points)
    {
        var curve = Curve(await Last(Polyline(Pts([.. points.Chunk(3).Select(p => (p[0], p[1], p[2]))]))));
        Assert.True(place is null == curve.Warnings.Count is 0, how);
        if (place is not null)
        {
            var warning = Assert.Single(curve.Warnings);
            Assert.Equal((BuiltIn.CrossesItself, $"The polyline crosses or runs over itself, near {place} mm."), (warning.Code, warning.Message));
        }
    }

    [Fact]
    public async Task A_closed_polyline_that_crosses_or_folds_flat_says_so_and_a_square_does_not()
    {
        Assert.Single((await Last(Polyline(Pts((0, 0, 0), (20, 20, 0), (20, 0, 0), (0, 20, 0)), "closed"))).Warnings);
        Assert.Single((await Last(Polyline(Pts((0, 0, 0), (20, 0, 0), (10, 0, 0)), "closed"))).Warnings);
        Assert.Empty((await Last(Polyline(Pts((0, 0, 0), (20, 0, 0), (20, 20, 0), (0, 20, 0)), "closed"))).Warnings);
    }

    [Fact]
    public async Task A_spline_passes_through_its_points_and_ends_as_it_is_told()
    {
        var plain = Curve(await Last(Spline(Pts(Bent))));
        Near(new Point3D(0, 0, 0), plain.Start);
        Near(new Point3D(30, 40, 20), plain.End);
        Assert.Empty(plain.Warnings);
        foreach (var p in Bent)
        {
            Assert.True(plain.Segments[0].Edges()[0].DistanceTo(new Point3D(p.Item1, p.Item2, p.Item3)) < 1e-6);
        }

        static void Goes(CurveValue curve, double at, double x, double y, double z)
        {
            var way = curve.Segments[0].TangentAt(at);
            Assert.True(Math.Abs(way.X - x) + Math.Abs(way.Y - y) + Math.Abs(way.Z - z) < 1e-6, $"{way}");
        }

        var leaves = Curve(await Last(Spline(Pts(Bent), "leaves", leaves: (0, 0, 7))));
        Goes(leaves, 0, 0, 0, 1);
        var arrives = Curve(await Last(Spline(Pts(Bent), "arrives", arrives: (3, 0, 0))));
        Goes(arrives, 1, 1, 0, 0);
        var both = Curve(await Last(Spline(Pts((0, 0, 0), (30, 0, 30)), "both", (0, 0, 1), (1, 0, 0))));
        Goes(both, 0, 0, 0, 1);
        Goes(both, 1, 1, 0, 0);
        Runs(Curve(await Last(Spline(Pts((0, 0, 0), (3, 4, 0))))), (0, 0, 0), (3, 4, 0), 5);
        var closed = Curve(await Last(Spline(Pts((10, 0, 0), (0, 10, 0), (-10, 0, 0), (0, -10, 0)), "closed")));
        Assert.True(closed.Closed);
        Near(new Point3D(10, 0, 0), closed.Start);
        Assert.Equal(20 * Math.PI, closed.Length, 1.5); // near the circle through them
    }

    [Fact]
    public async Task A_spline_given_no_way_is_refused_on_that_end()
    {
        var leaves = ErrorOf(await Last(Spline(Pts(Bent), "both", (0, 0, 0), (1, 0, 0))));
        Assert.Equal(("swarf.no-direction", "leaves", "Starts along is (0, 0, 0), which points no way."), (leaves.Code, leaves.Input, leaves.Message));
        var arrives = ErrorOf(await Last(Spline(Pts(Bent), "arrives", arrives: (0, 0, 0))));
        Assert.Equal(("swarf.no-direction", "arrives"), (arrives.Code, arrives.Input));
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(1, 1, 0)]
    [InlineData(0, 0, 0.01)]
    [InlineData(0, 700, 0)]
    [InlineData(-1, 1, 0)]
    [InlineData(0.866, 0.5, 0)]
    [InlineData(1, 2, -3)]
    public async Task Two_points_and_one_end_given_a_way_make_a_curve_that_can_be_swept(double x, double y, double z)
    {
        var size = Math.Sqrt((x * x) + (y * y) + (z * z));
        foreach (var leaves in new[] { true, false })
        {
            var spline = leaves ? Spline(Pts((0, 0, 0), (30, 0, 0)), "leaves", leaves: (x, y, z)) : Spline(Pts((0, 0, 0), (30, 0, 0)), "arrives", arrives: (x, y, z));
            var curve = Curve(await Last(spline));
            Near(new Point3D(0, 0, 0), curve.Start);
            Near(new Point3D(30, 0, 0), curve.End);
            var way = curve.Segments[0].TangentAt(leaves ? 0 : 1);
            Assert.True(Math.Abs(way.X - (x / size)) + Math.Abs(way.Y - (y / size)) + Math.Abs(way.Z - (z / size)) < 1e-6, $"{way}");
            // The other end is straight: its bend there, of a curve by u, is |C' x C''| / |C'|^3.
            var along = curve.Segments[0].Edges()[0].AsCurve();
            var end = leaves ? along.Range.Maximum : along.Range.Minimum;
            var (first, second) = (along.Derivative(end, 1), along.Derivative(end, 2));
            Assert.True(first.Cross(second).Magnitude / Math.Pow(first.Magnitude, 3) < 1e-9, $"It bends at its free end: {first}, {second}");
            if (y == 0 && z == 0)
            {
                Assert.Equal(30, curve.Length, 1e-6);
            }

            var disc = Sketch(Kerf.Swarf.Core.Sketching.Starters.Circle(1));
            var swept = Assert.IsType<PartValue>(await Last(spline, disc, Node("op.sweep", ("path", Ref(spline)), ("sketch", Ref(disc)), ("result", Choice("new")))));
            Assert.Equal(Math.PI * 0.25 * curve.Length, swept.Part.Volume, 0.02 * swept.Part.Volume);
        }
    }

    [Theory]
    [InlineData(true, new double[] { 0, 0, 0, 20, 20, 0, 20, 0, 0, 0, 20, 0 })]
    [InlineData(true, new double[] { 0, 0, 0, 10, 0, 0, 5, 0, 0 })]
    [InlineData(false, new double[] { 0, 0, 0, 20, 20, 5, 20, 0, 10, 0, 20, 15 })]
    [InlineData(false, new double[] { 0, 0, 0, 10, 5, 0, 20, -5, 0, 30, 5, 0 })]
    [InlineData(false, new double[] { 0, 0, 0, 20, 0, 0, 20, 20, 0, 0, 0, 0 })] // a loop with a corner where its ends meet
    [InlineData(true, new double[] { 0, 0, 0, 0.02, 0.02, 0, 0.02, 0, 0, 0, 0.02, 0 })]
    [InlineData(true, new double[] { 0, 0, 0, 2e4, 2e4, 0, 2e4, 0, 0, 0, 2e4, 0 })]
    public async Task A_spline_that_crosses_itself_says_so_and_one_that_passes_over_does_not(bool crosses, double[] points)
    {
        var curve = Curve(await Last(Spline(Pts([.. points.Chunk(3).Select(p => (p[0], p[1], p[2]))]))));
        Assert.Equal(crosses ? [BuiltIn.CrossesItself] : [], curve.Warnings.Select(w => w.Code));
    }

    [Fact]
    public async Task A_circle_of_points_and_a_coil_do_not_cross()
    {
        (double, double, double)[] Round(int n, double turns, double rise) =>
            [.. Enumerable.Range(0, n).Select(k => Math.Tau * turns * k / n).Select(a => (10 * Math.Cos(a), 10 * Math.Sin(a), rise * a / Math.Tau))];
        Assert.Empty(Curve(await Last(Spline(Pts(Round(12, 1, 0)), "closed"))).Warnings);
        Assert.Empty(Curve(await Last(Spline(Pts(Round(60, 5, 0.5))))).Warnings);
        Assert.Equal([BuiltIn.CrossesItself], Curve(await Last(Spline(Pts(Round(60, 5, 0))))).Warnings.Select(w => w.Code)); // the same turn five times over
    }

    // ----- Edges as one curve

    private static Node Block() => Box(40, 20, 10).Named("block");

    private static Node OfEdges(Argument edges, bool reverse = false) => Node("curve.of-edges", ("edges", edges), ("reverse", new Literal(new BooleanValue(reverse))));

    private static Selector Edges(Node of, string steps) => Select("select.edges", Ref(of), steps);

    [Fact]
    public async Task Edges_picked_on_a_solid_are_one_curve_with_a_start_and_a_way()
    {
        var block = Block();
        const string upright = ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()";
        Runs(Curve(await Last(block, OfEdges(Edges(block, upright)))), (20, 10, -5), (20, 10, 5), 10);
        Runs(Curve(await Last(block, OfEdges(Edges(block, upright), reverse: true))), (20, 10, 5), (20, 10, -5), 10);
        Runs(Curve(await Last(block, OfEdges(Edges(block, ".GroupBy(Axis.Z).Last()")))), (20, 10, 5), (20, 10, 5), 120);
        var pin = Node("part.cylinder", ("diameter", Mm(16)), ("height", Mm(30)));
        var spun = Node("op.rotate", ("shape", Ref(pin)), ("axis", AxisOf("Z")), ("angle", Deg(37)));
        foreach (var reverse in new[] { false, true })
        {
            // Its seam at 37 degrees: cut where it starts, furthest along X.
            var rim = Curve(await Last(pin, spun, OfEdges(Edges(spun, ".GroupBy(Axis.Z).Last()"), reverse)));
            Runs(rim, (8, 0, 30), (8, 0, 30), 16 * Math.PI);
            Assert.Equal(2, rim.Segments.Count);
            Assert.Equal(reverse ? -1 : 1, rim.Segments[0].TangentAt(0).Y, 1e-6);
            // Its far side is half way along it.
            var curve = OfEdges(Edges(spun, ".GroupBy(Axis.Z).Last()"), reverse);
            At(0, reverse ? -8 : 8, 30, await Last(pin, spun, curve, Node("point.along", ("curve", Ref(curve)), ("measured", Choice("part")), ("part", Plain(0.25)))));
        }
    }

    [Fact]
    public async Task An_ellipse_is_cut_where_it_starts_by_its_length()
    {
        // A tube cut at a slant: its rim an ellipse, 8 by 8√2, its point furthest along +X (8, 0, 38).
        var pin = Node("part.cylinder", ("diameter", Mm(16)), ("height", Mm(60)));
        var turned = Node("op.rotate", ("shape", Ref(pin)), ("axis", AxisOf("Z")), ("angle", Deg(50)));
        var cutter = Box(100, 100, 100);
        var up = Node("op.move", ("shape", Ref(cutter)), ("by", Vector(0, 0, 50)));
        var tipped = Node("op.rotate", ("shape", Ref(up)), ("axis", AxisOf("Y")), ("angle", Deg(-45)));
        var raised = Node("op.move", ("shape", Ref(tipped)), ("by", Vector(0, 0, 30)));
        var cut = Node("op.cut", ("target", Ref(turned)), ("tool", Ref(raised)));
        var rim = OfEdges(Edges(cut, ".GroupBy(Axis.Z).Last()"));
        var curve = Curve(await Last(pin, turned, cutter, up, tipped, raised, cut, rim));
        Near(new Point3D(8, 0, 38), curve.Start, 1e-4);
        Near(curve.Start, curve.End, 1e-6);
        for (var k = 1; k < curve.Segments.Count; k++)
        {
            Near(curve.Segments[k - 1].PositionAt(1), curve.Segments[k].PositionAt(0), 1e-6);
        }

    }

    [Fact]
    public async Task Edges_that_are_no_one_curve_are_refused_on_them()
    {
        var block = Block();
        var apart = ErrorOf(await Last(block, OfEdges(Edges(block, ".ParallelTo(Axis.Z)"))));
        Assert.Equal(("swarf.not-one-curve", "edges"), (apart.Code, apart.Input));
        Assert.StartsWith("The edges make 4 separate pieces, not one curve: the nearest ends of the first and another are 20 mm apart", apart.Message);
        var branch = ErrorOf(await Last(block, OfEdges(Edges(block, ""))));
        Assert.Contains("branch at", branch.Message);
    }

    // ----- What takes one

    [Fact]
    public async Task A_sweep_follows_each_curve_from_its_start()
    {
        async Task<PartValue> Swept(params Node[] path)
        {
            var disc = Sketch(Kerf.Swarf.Core.Sketching.Starters.Circle(2));
            return await Last([.. path, disc, Node("op.sweep", ("path", Ref(path[^1])), ("sketch", Ref(disc)), ("result", Choice("new")))]) is PartValue p ? p : throw new Xunit.Sdk.XunitException("no sweep");
        }

        Assert.Equal(Math.PI * 30, (await Swept(Node("curve.line", ("start", Vector(5, 5, 0)), ("end", Vector(5, 5, 30))))).Part.Volume, 1e-3);
        var bent = (await Swept(Polyline(Pts(Bent)))).Part;
        Assert.InRange(bent.Volume, Math.PI * 88, Math.PI * 90);
        Assert.True((await Swept(Spline(Pts(Bent)))).Part.Volume > Math.PI * 80);
        var block = Block();
        Assert.True((await Swept(block, OfEdges(Edges(block, ".GroupBy(Axis.Z).Last()")))).Part.Volume > Math.PI * 115);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(37)]
    [InlineData(90)]
    public async Task A_sweep_round_a_rim_starts_where_the_curve_says_wherever_the_seam_is(double seam)
    {
        // A disc of radius 2 standing at the rim's stated start, (30, 0, 15), left where it is: a ring, 2π·30 by π·2².
        var pin = Node("part.cylinder", ("diameter", Mm(60)), ("height", Mm(30)), ("align", Choice("centre")));
        var turned = Node("op.rotate", ("shape", Ref(pin)), ("axis", AxisOf("Z")), ("angle", Deg(seam)));
        var rim = OfEdges(Edges(turned, ".GroupBy(Axis.Z).Last()"));
        var disc = Sketch("circle a (30, 15) 2");
        var standing = Node("sketch.place", ("sketch", Ref(disc)), ("plane", PlaneOf("XZ")));
        var ring = Assert.IsType<PartValue>(await Last(pin, turned, rim, disc, standing,
            Node("op.sweep", ("path", Ref(rim)), ("sketch", Ref(standing)), ("profile", Choice("where-it-is")), ("result", Choice("new")))));
        Assert.Equal(Math.Tau * 30 * 4 * Math.PI, ring.Part.Volume, 0.5);
    }

    [Fact]
    public async Task A_sweep_along_a_path_that_doubles_back_says_so()
    {
        var path = Polyline(Pts((0, 0, 0), (40, 0, 0), (20, 0, 0)));
        var disc = Sketch(Kerf.Swarf.Core.Sketching.Starters.Circle(2));
        var error = ErrorOf(await Last(path, disc, Node("op.sweep", ("path", Ref(path)), ("sketch", Ref(disc)), ("result", Choice("new")))));
        Assert.Equal("modeling.sweep-corner", error.Code);
        Assert.StartsWith("The path turns straight back on itself where its pieces 1 and 2 join", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_point_part_way_along_a_curve_that_crosses_itself_goes_the_way_it_was_drawn()
    {
        // Through (10, 10) twice: a branch to anything that only sees its edges.
        var curve = Polyline(Pts((0, 0, 0), (10, 10, 0), (20, 20, 0), (20, 0, 0), (10, 10, 0), (0, 20, 0)));
        Node Off(double d) => Node("point.along", ("curve", Ref(curve)), ("measured", Choice("distance")), ("distance", Mm(d)));
        var side = 10 * Math.Sqrt(2);
        At(20, 10, 0, await Last(curve, Off((2 * side) + 10)));
        At(5, 15, 0, await Last(curve, Off((3 * side) + 20 + (side / 2))));
    }

    // ----- The list of points

    [Fact]
    public async Task Points_come_from_figures_expressions_nodes_and_a_loops_list()
    {
        var width = Node("value.number", ("value", Mm(12)), ("kind", Choice("length"))).Named("width");
        var block = Block();
        var corner = Node("point.along", ("curve", Edges(block, ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()")), ("measured", Choice("part")), ("part", Plain(1)));
        var mixed = Polyline(new ArgumentList([Vector(0, 0, 0), Literals.Vector(Ref(width), Mm(0), Mm(5)), Ref(corner)]));
        var curve = Curve(await Last(width, block, corner, mixed));
        Near(new Point3D(0, 0, 0), curve.Start);
        Near(new Point3D(12, 0, 5), curve.Segments[0].PositionAt(1));
        Near(new Point3D(20, 10, 5), curve.End);

        // A List node of points, one of them made in it.
        var made = Node("value.vector", ("x", Mm(0)), ("y", Mm(0)), ("z", Mm(9)));
        var list = Graphs.Node.Create(Flow.List, 1).WithBlocks(Graphs.Block.Of("items", [Node("value.vector", ("x", Mm(3)), ("y", Mm(0)), ("z", Mm(9))), made]));
        Runs(Curve(await Last(list, Polyline(Ref(list)))), (3, 0, 9), (0, 0, 9), 3);
    }

    [Fact]
    public async Task Points_come_from_a_loop_that_pushes_them_and_from_a_loops_running_result()
    {
        // Five points of a zigzag, by the loop's pass.
        var none = Node("value.list");
        var loop = Node("flow.repeat", ("count", Plain(5)), ("from", Ref(none)));
        var point = Node("value.vector", ("x", Expression(new LoopVariable(loop.Id), "×", Mm(3))), ("y", Mm(0)), ("z", Mm(4)));
        loop = loop.WithBlocks(Graphs.Block.Of("body", point, Node("list.push", ("list", Ref(loop)), ("item", Ref(point)))));
        Runs(Curve(await Last(none, loop, Polyline(Ref(loop)))), (0, 0, 4), (12, 0, 4), 12);
        Assert.Equal("swarf.too-few-points", ErrorOf(await Last(none, loop.WithArgument("count", Plain(1)), Polyline(Ref(loop)))).Code);
    }

    [Fact]
    public async Task In_a_group_and_a_function_a_curve_takes_its_points_from_what_it_can_see()
    {
        // In a group: a point of its own and one from above, given out by the group's name.
        var above = Node("value.vector", ("x", Mm(0)), ("y", Mm(0)), ("z", Mm(9))).Named("above");
        var own = Node("value.vector", ("x", Mm(7)), ("y", Mm(0)), ("z", Mm(9))).Named("own");
        var inside = Polyline(new ArgumentList([Ref(above), Ref(own)])).Named("rail");
        var group = Graphs.Node.Create(Flow.Group, 1).WithName("frame").WithBlocks(Graphs.Block.Of("nodes", own, inside));
        var end = Node("point.along", ("curve", new PathReference(Ref(group), [new NameStep("rail")])), ("measured", Choice("part")), ("part", Plain(1)));
        At(7, 0, 9, await Last(above, group, end));

        // A function of a height, whose curve's points are its input in an expression, and an input that is a point.
        var bent = Polyline(new ArgumentList([Vector(0, 0, 0), Literals.Vector(Mm(0), Mm(0), new Input("height")), new Input("tip")]));
        var function = new Function("fn.bend", "Bend", [new FunctionInput("height", ValueKind.Number, Dimension: Dimension.Length), new FunctionInput("tip", ValueKind.Vector)], [bent]);
        var call = Graphs.Node.Create("fn.bend", 1, ("height", Mm(8)), ("tip", Vector(6, 0, 8)));
        Runs(Curve(await Last(Graph.Of(call) with { Functions = [function] })), (0, 0, 0), (6, 0, 8), 14);
    }

    [Fact]
    public async Task What_follows_a_curve_takes_each_kind()
    {
        // Three pegs along a bent line 40 long: at its start, half way and its end.
        var path = Polyline(Pts((0, 0, 0), (20, 0, 0), (20, 20, 0)));
        var peg = Box(1, 1, 1);
        var row = Node("op.pattern-path", ("shape", Ref(peg)), ("path", Ref(path)), ("count", Plain(3)));
        var pegs = Assert.IsType<PartValue>(await Last(path, peg, row)).Part;
        Assert.Equal(3, pegs.Volume, 1e-6);
        Assert.Equal(20.5, pegs.Bounds().Value.Maximum.Y, 1e-6);

        // The area a closed one bounds, as regions of a sketch.
        var loop = Polyline(Pts((0, 0, 0), (30, 0, 0), (30, 40, 0)), "closed");
        Assert.Equal(600, Assert.IsType<SketchValue>(await Last(loop, Node("sketch.regions", ("curves", Ref(loop))))).Sketch.Area, 1e-6);
    }

    [Fact]
    public async Task Curves_far_away_and_very_large_are_as_near_as_ever()
    {
        const double far = 1e6;
        Runs(Curve(await Last(Polyline(Pts((far, far, 0), (far + 3, far, 0), (far + 3, far + 4, 0)), "closed"))), (far, far, 0), (far, far, 0), 12);
        var spline = Curve(await Last(Spline(Pts((far, 0, 0), (far + 10, 5, 0), (far + 20, 0, 0)))));
        Assert.Empty(spline.Warnings);
        Near(new Point3D(far + 20, 0, 0), spline.End);
        Runs(Curve(await Last(Polyline(Pts((0, 0, 0), (-1e5, 0, 0), (-1e5, -1e5, 0))))), (0, 0, 0), (-1e5, -1e5, 0), 2e5);
    }

    [Fact]
    public async Task A_long_list_of_points_is_quick()
    {
        var points = Pts([.. Enumerable.Range(0, 1000).Select(k => (k * 0.5, 5 * Math.Sin(k * 0.2), 0.0))]);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var token = TestContext.Current.CancellationToken;
        foreach (var node in new[] { Polyline(points), Spline(points) })
        {
            Assert.Empty(Curve((await new Evaluator().Evaluate(Linked([node]), token))[node.Id]).Warnings);
        }

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"{clock.Elapsed}");

        // And as quick whichever way it runs: none is all at one X.
        var across = System.Diagnostics.Stopwatch.StartNew();
        var spline = Spline(Pts([.. Enumerable.Range(0, 1000).Select(k => (0.0, k * 0.5, 5 * Math.Sin(k * 0.2)))]));
        Assert.Empty(Curve((await new Evaluator().Evaluate(Linked([spline]), token))[spline.Id]).Warnings);
        Assert.True(across.Elapsed < TimeSpan.FromSeconds(3) || across.Elapsed < clock.Elapsed * 2, $"{across.Elapsed} against {clock.Elapsed}");
    }

    [Fact]
    public async Task What_isnt_a_point_is_said_by_its_place()
    {
        var number = Node("value.number", ("value", Mm(12)), ("kind", Choice("length"))).Named("width");
        var error = ErrorOf(await Last(number, Polyline(new ArgumentList([Vector(0, 0, 0), Ref(number)]))));
        Assert.Equal(("swarf.not-a-point", "Item 2 of Points isn't a point."), (error.Code, error.Message));

        var list = Graphs.Node.Create(Flow.List, 1).WithBlocks(Graphs.Block.Of("items", [Node("value.vector"), Box(1, 1, 1)]));
        var solid = ErrorOf(await Last(list, Polyline(Ref(list))));
        Assert.Equal(("swarf.not-a-point", "Item 2 of Points isn't a point."), (solid.Code, solid.Message));
    }

    [Fact]
    public async Task A_points_failure_or_absence_is_the_curves()
    {
        var token = TestContext.Current.CancellationToken;
        var bad = Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(0, 0, 0)));
        var point = Node("point.along", ("curve", Ref(bad)), ("measured", Choice("part")), ("part", Plain(1))).Named("tip");
        var curve = Polyline(new ArgumentList([Vector(0, 0, 0), Ref(point)]));
        var results = await new Evaluator().Evaluate(Linked([bad, point, curve]), token);
        Assert.True(ErrorOf(results[curve.Id]).IsNotRun);
        Assert.Equal(bad.Id, ErrorOf(results[curve.Id]).Cause);

        // Off, it leaves no other curve in its place: the curve is off with it.
        var line = Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(0, 0, 9)));
        var off = Node("point.along", ("curve", Ref(line)), ("measured", Choice("part")), ("part", Plain(1))) with { Suppressed = true };
        var three = Polyline(new ArgumentList([Vector(0, 0, 0), Ref(off), Vector(9, 9, 9)]));
        Assert.IsType<OffValue>((await new Evaluator().Evaluate(Linked([line, off, three]), token))[three.Id]);

        // And so says the graph alone, which the exports, the rows and what is remembered of a run all read: the code
        // leaves the curve out rather than name a point it hasn't got.
        var graph = Linked([line, off, three]);
        Assert.Equal(new Off(off.Id, false), HandingOn.Offs(graph, Registry.Default)[three.Id]);
        Assert.Contains(three.Id, HandingOn.Downstream(graph));
        Assert.Single(Assert.IsAssignableFrom<IEnumerable<Curve>>(ExportTests.Run(Export.CSharpExport.Export(graph))));

        var gone = Polyline(new ArgumentList([Vector(0, 0, 0), new Missing("tip", "tip")]));
        Assert.Equal("swarf.missing-input", ErrorOf((await new Evaluator().Evaluate(Linked([gone]), token))[gone.Id]).Code);
    }

    [Fact]
    public void A_file_holds_a_list_of_points_and_nothing_else_in_it()
    {
        var text = GraphFile.Write(Graph.Of(Polyline(Pts((0, 0, 0), (1, 2, 3)))));
        Assert.Contains("\"list\"", text);
        Assert.Equal(text, GraphFile.Write(GraphFile.Read(text)));
        var wrong = Assert.Throws<GraphFileException>(() => GraphFile.Write(Graph.Of(Polyline(new ArgumentList([Vector(0, 0, 0), Mm(5)])))));
        Assert.Contains("item 1: each is a point", wrong.Message);
        var misplaced = Assert.Throws<GraphFileException>(() => GraphFile.Write(Graph.Of(Node("curve.line", ("start", Pts((0, 0, 0))), ("end", Vector(0, 0, 9))))));
        Assert.Contains("a list of arguments goes only where several things are taken", misplaced.Message);
    }
}
