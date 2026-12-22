using Kerf.Construction;
using Kerf.Geometry;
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

/// <summary>Round corners' and Chamfer corners' check of what Kerf made (<see cref="Cornering"/>): the wrong mended or refused, the right let by.</summary>
public sealed class CorneringTests
{
    private static Edge Line(double x, double y, double u, double v) => ShapeFactory.Line(new Point3D(x, y, 0), new Point3D(u, v, 0)).Value;

    private static Edge Curve(params (double X, double Y)[] poles) =>
        ShapeFactory.FromCurve(new BSplineCurve3D([.. poles.Select(p => new Point3D(p.X, p.Y, 0))], [0.0, 1], [4, 4], 3, false, default)).Value;

    private static Wire Wired(params Edge[] edges) => ShapeFactory.FromEdgesInAnyOrder(edges).Value;

    // A drop, its one corner at the origin and smooth at the top, as a hole in a square.
    private static Sketch Drop() => new(ShapeFactory.FromWires(
        Wired(Line(-20, -20, 20, -20), Line(20, -20, 20, 30), Line(20, 30, -20, 30), Line(-20, 30, -20, -20)),
        [Wired(Curve((0, 0), (3, 4), (6, 12), (0, 12)), Curve((0, 12), (-6, 12), (-3, 4), (0, 0)))], planarOnly: true, fix: true).Value);

    // What rounding a corner between two straight sides takes off, or fills in.
    private static double Taken(double radius, double angle) => radius * radius * ((1 / Math.Tan(angle / 2)) - ((Math.PI - angle) / 2));

    [Theory]
    [InlineData(0.001)]
    [InlineData(0.05)]
    [InlineData(0.5)]
    public void A_hole_of_two_curves_with_one_corner_is_rounded_where_Kerf_alone_all_but_fills_it(double radius)
    {
        var drop = Drop();
        // Kerf 0.12.1's fault, asked for: where this fails Kerf has mended it, and Cornering may go.
        var alone = Kerf.Modeling.Operations.Fillet(drop, drop.Vertices(), radius).Value;
        Assert.True(alone.Area > 1998, $"{alone.Area}");
        Assert.False(Cornering.Right(drop, alone, radius));

        var made = Cornering.Rounded(drop, radius).Value;
        // The four corners off, and the drop's filled in: near enough by its sides' straight beginnings, 3 across to 4 up.
        var change = Taken(radius, 2 * Math.Atan(0.75)) - (4 * Taken(radius, Math.PI / 2));
        Assert.Equal(drop.Area + change, made.Area, (0.2 * radius * radius) + 1e-6);
        Assert.Equal(2, Assert.Single(made.Faces()).Wires().Count);
    }

    [Theory]
    [InlineData("sharp", "flat")]
    [InlineData("round", "round")]
    public async Task The_loop_of_a_splines_band_keeps_its_hole_when_its_corners_are_rounded(string corners, string ends)
    {
        var loop = Sketch("spline s (0, 0) (20, 10) (10, 20) (0, 10) (20, 0)\nfix s");
        var band = Node("sketch.line-to-shape", ("sketch", Ref(loop)), ("width", Mm(2)), ("corners", Choice(corners)), ("ends", Choice(ends)));
        var rounded = Node("sketch.round-corners", ("sketch", Ref(band)), ("radius", Mm(0.3)));
        Node[] nodes = [loop, band, rounded];
        var values = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        var before = Assert.IsType<SketchValue>(values[band.Id]);
        var after = values[rounded.Id] as SketchValue ?? throw new Xunit.Sdk.XunitException($"{values[rounded.Id]}");
        Assert.Equal(before.Sketch.Area, after.Sketch.Area, 0.5);
        Assert.Equal(2, Assert.Single(after.Sketch.Faces()).Wires().Count);
        Assert.Equal(after.Sketch.Area, Assert.IsAssignableFrom<Sketch>(ExportTests.Run(CSharpExport.Export(Linked(nodes)))).Area, 9);
    }

    [Fact]
    public async Task A_drop_drawn_as_one_spline_is_rounded_at_its_one_corner()
    {
        var drop = Sketch("spline s (0, 0) (6, 10) (0, 14) (-6, 10) (0, 0)\nfix s");
        var rounded = Node("sketch.round-corners", ("sketch", Ref(drop)), ("radius", Mm(1)));
        var values = await new Evaluator().Evaluate(Linked(drop, rounded), TestContext.Current.CancellationToken);
        Assert.InRange(Assert.IsType<SketchValue>(values[drop.Id]).Sketch.Area - Assert.IsType<SketchValue>(values[rounded.Id]).Sketch.Area, 0.5, 1);
    }

    [Fact]
    public void Where_one_spline_runs_smoothly_into_another_there_is_no_corner_to_round()
    {
        // The drop with its long side in two parts: Kerf alone says the smooth place between them has no room for the radius.
        var side = Curve((0, 0), (3, 4), (6, 12), (0, 12));
        var parts = new[] { side.Trim(0, 0.4), side.Trim(0.4, 1), Curve((0, 12), (-6, 12), (-3, 4), (0, 0)) };
        var drop = new Sketch(ShapeFactory.FromWire(Wired(parts), planarOnly: true, fix: true).Value);
        var made = Cornering.Rounded(drop, 0.5).Value;
        Assert.Equal(drop.Area - Taken(0.5, 2 * Math.Atan(0.75)), made.Area, 0.05);
        Assert.Equal(4, made.Edges().Count);

        // One all of whose places are smooth is as it was.
        var egg = new Sketch(ShapeFactory.FromWire(Wired(Curve((0, 0), (6, 0), (6, 12), (0, 12)), Curve((0, 12), (-3, 12), (-3, 0), (0, 0))), planarOnly: true, fix: true).Value);
        Assert.Equal(egg.Area, Cornering.Rounded(egg, 0.5).Value.Area, 9);
    }

    [Fact]
    public void What_isnt_the_sketch_with_its_corners_done_is_refused()
    {
        var square = new Sketch(ShapeFactory.FromWire(Wired(Line(0, 0, 10, 0), Line(10, 0, 10, 10), Line(10, 10, 0, 10), Line(0, 10, 0, 0)), planarOnly: true, fix: true).Value);
        Sketch Rounded(Sketch s, int corners, double radius) => Kerf.Modeling.Operations.Fillet(s, s.Vertices().Take(corners), radius).Value;

        Assert.True(Cornering.Right(square, Rounded(square, 4, 2), 2));
        Assert.True(Cornering.Right(square, Kerf.Modeling.Operations.Chamfer(square, square.Vertices(), 2).Value, 2));
        Assert.False(Cornering.Right(square, square, 2));
        Assert.False(Cornering.Right(square, Rounded(square, 3, 2), 2));
        Assert.False(Cornering.Right(Drop(), square, 2));
        var refused = Assert.Throws<Refused>(() => Cornering.Chamfered(square, 2, s => new ShapeList<Vertex>(s.Vertices().Take(3))));
        Assert.Equal(Cornering.Wrong, refused.Code);
        Assert.False(string.IsNullOrEmpty(refused.Try));
    }
}
