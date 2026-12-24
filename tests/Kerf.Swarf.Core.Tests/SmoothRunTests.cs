using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>The whole smooth run (C14, step 21 of docs/kerf-features.md): what a chain step takes, by Kerf's TangentChain, and where it says it stopped.</summary>
public sealed class SmoothRunTests
{
    private static readonly Alignment Up = new(Align.Center, Align.Center, Align.Minimum);

    private static ShapeList<Shape> Edges(Part part, Func<Edge, bool> which) => new(part.Edges().Where(which).Select(e => (Shape)e));

    // A prism 5 high whose front runs 20 along X, then turns by so many degrees and runs 20 more.
    private static Part Turned(double degrees)
    {
        var a = degrees * Math.PI / 180;
        Point3D from = new(-20, 0, 0), corner = new(0, 0, 0), to = new(20 * Math.Cos(a), 20 * Math.Sin(a), 0), back = new(0, 30, 0);
        return Kerf.Modeling.Operations.Extrude(Kerf.Modeling.Operations.FillOutline(new Curve().Add([new Polyline(from, corner, to, back, from)]).Value).Value, 5).Value;
    }

    private static bool Front(Edge e) => e.Center() is var c && c.Z > 4.9 && c.X < 0 && Math.Abs(c.Y) < 1e-6;

    [Theory]
    [InlineData(0.1, 2, null)] // as an imported part's smooth edges meet, a little out
    [InlineData(0.4, 2, null)]
    [InlineData(0.6, 1, 0.6)] // a corner that hardly shows: it stops, and says so
    [InlineData(4.9, 1, 4.9)]
    [InlineData(5.5, 1, null)] // a corner anyone sees, which needs no word
    public void A_run_goes_on_through_half_a_degree_and_says_where_it_stops_at_a_slight_corner(double degrees, int count, double? said)
    {
        var part = Turned(degrees);
        var run = SwarfSteps.Chained(part, Edges(part, Front));
        Assert.Equal(count, run.Count);
        var stops = SwarfSteps.Stops(part, run);
        if (said is not { } turn)
        {
            Assert.Empty(stops);
            return;
        }

        var stop = Assert.Single(stops);
        Assert.Equal(turn, stop.Turn!.Value, 1e-6);
        Assert.True(stop.At.DistanceTo(new Point3D(0, 0, 5)) < 1e-6);
        // Past it by a second pick, there is nothing left to say.
        Assert.Empty(SwarfSteps.Stops(part, Edges(part, e => e.Center().Z > 4.9 && e.Center().Y < 1.5)));
    }

    [Fact]
    public void A_run_stops_at_a_fork_whichever_edge_was_picked_first_and_never_takes_an_arm_by_itself()
    {
        // A cylinder on a block, flush with its front: at the point they share, the front's edge carries smoothly on along itself and round the cylinder's foot.
        var part = (Part)(new Box(40, 30, 10, align: Up) + Placement.Translation(0, -5, 10) * new Cylinder(10, 5, align: Up));
        var left = Edges(part, e => e.GeometryKind == GeometryKind.Line && e.Center() is var c && Math.Abs(c.Z - 10) < 1e-6 && Math.Abs(c.Y + 15) < 1e-6 && c.X < 0);
        Assert.Single(left);
        var run = SwarfSteps.Chained(part, left);
        Assert.Single(run);
        var stop = Assert.Single(SwarfSteps.Stops(part, run));
        Assert.Null(stop.Turn);
        Assert.True(stop.At.DistanceTo(new Point3D(0, -15, 10)) < 1e-6);

        var right = Edges(part, e => e.GeometryKind == GeometryKind.Line && e.Center() is var c && Math.Abs(c.Z - 10) < 1e-6 && Math.Abs(c.Y + 15) < 1e-6 && c.X > 0);
        ShapeList<Shape> one = new([.. left, .. right]), other = new([.. right, .. left]);
        Assert.Equal(SwarfSteps.Chained(part, one).Count, SwarfSteps.Chained(part, other).Count);
    }

    [Fact]
    public void A_closed_run_is_the_same_from_each_of_its_edges_and_a_circle_is_a_run_of_its_own()
    {
        Part box = new Box(40, 30, 10, align: Up);
        Part rounded = Kerf.Modeling.Operations.Fillet(box, box.Edges().ParallelTo(Axis3D.ZAxis), 3).Value;
        var top = Edges(rounded, e => e.Center().Z > 9.9);
        Assert.Equal(8, top.Count);
        Assert.All(top, e => Assert.Equal(8, SwarfSteps.Chained(rounded, new ShapeList<Shape>([e])).Count));
        Assert.Empty(SwarfSteps.Stops(rounded, top));

        Part round = new Cylinder(5, 10, align: Up);
        Assert.Single(SwarfSteps.Chained(round, Edges(round, e => e.Center().Z > 9.9)));
        Assert.Empty(SwarfSteps.Chained(round, new ShapeList<Shape>([])));
    }

    [Theory]
    [InlineData(2.0, 40.0)]
    [InlineData(6.0, 40.0)]
    [InlineData(3.0, 90.0)]
    [InlineData(0.0, 40.0)] // the upright corners no longer rounded: the run is the one edge again
    public async Task A_run_picked_from_one_edge_follows_each_edit_and_its_exported_code_with_it(double radius, double length)
    {
        var plate = Box(length, 30, 10).Named("plate");
        var round = Node("op.fillet", ("edges", Select("select.edges", Ref(plate), ".ParallelTo(Axis.Z)")), ("radius", Mm(Math.Max(radius, 1)))).Named("round");
        Node[] nodes = radius > 0 ? [plate, round] : [plate];
        var graph = Linked([.. nodes, Node("op.chamfer", ("edges", Select("select.edges", Ref(nodes[^1]), ".GroupBy(Axis.Z).Last().Where(GeomType.Line).GroupBy(Axis.X).Last().Chain()")), ("length", Mm(1)))]);
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var (before, after) = (Assert.IsType<PartValue>(results[nodes[^1].Id]).Part, Assert.IsType<PartValue>(results[graph.Nodes[^1].Id]).Part);
        // Taken off by hand: half a square millimetre along the straights, and round each corner a quarter of the ring between
        // the cone and the cylinder; or the one edge of 30.
        var corners = Math.PI * ((radius * radius) - ((radius * radius + radius * (radius - 1) + (radius - 1) * (radius - 1)) / 3));
        var expected = radius > 0 ? 0.5 * 2 * (length + 30 - 4 * radius) + corners : 0.5 * 30;
        Assert.Equal(expected, before.Volume - after.Volume, 1e-6);
        Assert.Equal(after.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph))).Volume, 1e-6);
    }
}
