using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Check fit judged by what Kerf proves of a distance (Kerf 0.10.0-offline.7, its decisions 10602 and 10709): a figure is
/// how far apart two real points are, proved the least to within Kerf's allowance (the deflection or a thousandth of the
/// figure), or not proved at all (<c>measurement.distance-unproven</c>, with the least it may be). A pair whose figure and
/// least lie either side of the least gap is never said as clear. Figures by hand: a Ø5.8 peg in a Ø6 hole is 0.1 mm off
/// all round; tilted by 1e-5 rad (0.000573°) about a point at its foot, Kerf finds 0.0999 mm and can't prove the least,
/// which may be as little as 0.0993 mm; a Ø2 ball whose centre is 3 mm out from the tube of a boss's 2 mm fillet, at 45°,
/// touches it.
/// </summary>
public sealed class FitCheckProofTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Op(string id, string name, params (string, Argument)[] args) => Node.Create(id, Registry.Default.Find(id)!.Version, args).WithName(name);

    private static Node Box(double x, double y, double z, string name) => Op("part.box", name, ("length", Mm(x)), ("width", Mm(y)), ("height", Mm(z)));

    private static Node Cyl(double d, double h, string name) => Op("part.cylinder", name, ("diameter", Mm(d)), ("height", Mm(h)));

    private static Node Moved(Node shape, double x, double y, double z, string name) => Op("op.move", name, ("shape", new NodeReference(shape.Id)), ("by", Literals.Vector(x, y, z)));

    private static Node Tilted(Node shape, double degrees, string name) =>
        Op("op.rotate", name, ("shape", new NodeReference(shape.Id)), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", new Literal(new NumberValue(degrees, Dimension.Angle))));

    private static Node Cut(Node target, Node tool, string name) => Op("op.cut", name, ("target", new NodeReference(target.Id)), ("tool", new NodeReference(tool.Id)));

    private static Node List(params Node[] items) => Op(Flow.List, "parts").WithBlocks(Block.Of("items", items));

    private async Task<FitReport> Check(Graph graph, double gap)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        var s = Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
        var report = FitChecks.Run(s, gap, cancellationToken: Token);
        output.WriteLine(FitChecks.Text(report, id => id.Value));
        return report;
    }

    // A Ø5.8 peg standing in a Ø6 hole through a 20 × 20 × 10 plate, tilted about X at its foot by the angle given.
    private static Graph Peg(double degrees)
    {
        var plate = Box(20, 20, 10, "plate");
        var drill = Cyl(6, 30, "drill");
        var down = Moved(drill, 0, 0, -10, "down");
        var peg = Cyl(5.8, 20, "peg");
        var low = Moved(peg, 0, 0, -5, "low");
        return Graph.Of(plate, drill, down, peg, low, List(Cut(plate, down, "holed"), Tilted(low, degrees, "tilted")));
    }

    [Fact]
    public async Task A_tilted_peg_Kerf_cant_prove_is_too_close_where_even_its_figure_is_and_says_the_least()
    {
        var pair = Assert.Single((await Check(Peg(0.000573), gap: 0.2)).Pairs);
        Assert.Equal(FitKind.TooClose, pair.Kind);
        Assert.Contains("are at most 0.0999 mm apart at the nearest, and may be as little as 0.099", pair.Message);
        Assert.Contains("(Kerf couldn't prove there is no nearer place)", pair.Message);
    }

    [Fact]
    public async Task A_tilted_peg_whose_least_gap_lies_between_Kerfs_figure_and_its_least_is_not_checked_never_clear()
    {
        // Kerf's figure, 0.0999, is over a least gap of 0.0996; the least it proves, 0.0993, is under it.
        var report = await Check(Peg(0.000573), gap: 0.0996);
        var pair = Assert.Single(report.Pairs);
        Assert.Equal(FitKind.Unchecked, pair.Kind);
        Assert.Equal(FitChecks.Unproven, pair.Code);
        Assert.Contains("Kerf found them 0.0999 mm apart, but couldn't prove there is no nearer place, and they may be as little as 0.099", pair.Message);
        Assert.Contains("you want between parts isn't known.", pair.Message);
        Assert.Equal("1 pair not checked; no overlap among the rest", report.Counted);
    }

    [Fact]
    public async Task A_tilted_peg_whose_least_clears_the_gap_is_apart_and_says_what_Kerf_proved()
    {
        var pair = Assert.Single((await Check(Peg(0.000573), gap: 0.05)).Pairs);
        Assert.Equal(FitKind.Apart, pair.Kind);
        Assert.Contains("(Kerf couldn't prove there is no nearer place, but proved they are at least 0.099", pair.Message);
    }

    [Theory]
    [InlineData(0.1, FitKind.Borderline)] // 0.1 proved to within 0.0001: it may be 0.0999
    [InlineData(0.09995, FitKind.Borderline)] // over 0.0999, the least proved
    [InlineData(0.0998, FitKind.Apart)]
    [InlineData(0.10001, FitKind.TooClose)]
    public async Task A_peg_standing_straight_is_proved_and_a_gap_within_Kerfs_allowance_of_it_is_borderline(double gap, FitKind kind)
    {
        var pair = Assert.Single((await Check(Peg(0), gap)).Pairs);
        Assert.Equal(kind, pair.Kind);
        if (kind == FitKind.Borderline)
        {
            Assert.Equal("swarf.fit-borderline", pair.Code);
            Assert.False(pair.Note);
            Assert.Contains("and Kerf proves a distance to within 0.0001 mm, so whether they are closer than", pair.Message);
        }
    }

    [Fact]
    public async Task A_ball_touching_a_filleted_boss_touches()
    {
        // The boss's fillet is a torus: its tube's centre circle is 3 across the axis at z 8, its tube 2 thick. The ball,
        // Ø2 (Kerf's sphere sits on the plane z 0), is centred 3 from that circle at 45°: on the fillet, nothing shared.
        var boss = Cyl(10, 10, "boss");
        var edges = new Selector(Selects.Edges, new NodeReference(boss.Id), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null);
        var rounded = Op("op.fillet", "rounded", ("edges", edges), ("radius", Mm(2)));
        var ball = Op("part.sphere", "ball", ("diameter", Mm(2)));
        var c = 3 * Math.Sqrt(0.5);
        var report = await Check(Graph.Of(boss, ball, List(rounded, Moved(ball, 3 + c, 0, 7 + c, "placed"))), gap: 0.2);
        var pair = Assert.Single(report.Pairs);
        Assert.Equal(FitKind.Touching, pair.Kind);
        Assert.Equal(0, pair.Distance);
    }
}
