using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// C30's bolt a hair off its hole's axis, proved through the aligned pair (30 November 2026). Kerf proves a thread's
/// distance only where both turn about one axis, and searches a pair a hair off it, proving about half the figure at M5
/// and nothing at M8 aside or M12 turned. Check fit moves the bolt onto the hole's axis, Kerf proves that pair in closed
/// form (M5 0.0998676), and the pair as it is is at least that less the most the move takes any point of the bolt near
/// the hole (<see cref="FitChecks.Travel"/>). The figures are checked against Kerf's own found figure (two real points, so
/// the truth is no more) and, for M5, a fine measure of the truth of Swarf's own.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(60, "Bolts in tapped holes off the axis, each threaded and checked twice over (as they are, and moved onto one axis): up to 60 s a case on a loaded machine (30 November 2026).")]
public sealed class AlignedThreadProofTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Choice(string key) => new(new ChoiceValue(key));

    private static Node Op(string id, string name, params (string, Argument)[] args) => Node.Create(id, Registry.Default.Find(id)!.Version, args).WithName(name);

    // A bolt of the size given in its tapped hole through a plate 10 thick (from z = 0), the bolt 20 long from z = −5,
    // moved aside along X, or turned about the X axis (through the origin, at the plate's foot), as the fit suite's are.
    private static Graph Bolt(string size, double major, double aside, double tilt)
    {
        var plate = Op("part.box", "plate", ("length", Mm(2 * major + 10)), ("width", Mm(2 * major + 10)), ("height", Mm(10)));
        var hole = Op("op.hole", "tapped", ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)), ("kind", Choice("threaded")), ("thread", Choice(size)));
        var rod = Op("part.cylinder", "rod", ("diameter", Mm(major)), ("height", Mm(20)));
        var lowered = Op("op.move", "lowered", ("shape", new NodeReference(rod.Id)), ("by", Literals.Vector(0, 0, -5)));
        var face = new Selector(Selects.Faces, new NodeReference(lowered.Id), SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null);
        var bolt = Op("op.thread", "bolt", ("face", face), ("thread", Choice(size)), ("chamfer", new Literal(new BooleanValue(false))));
        var placed = tilt != 0
            ? Op("op.rotate", "bolt_at", ("shape", new NodeReference(bolt.Id)), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", new Literal(new NumberValue(tilt, Dimension.Angle))))
            : Op("op.move", "bolt_at", ("shape", new NodeReference(bolt.Id)), ("by", Literals.Vector(aside, 0, 0)));
        return Graph.Of(plate, rod, lowered, bolt, Op(Flow.List, "parts").WithBlocks(Block.Of("items", [hole, placed])))
                    .WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, size)!);
    }

    private static async Task<AppState> Worked(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    private FitPair Checked(AppState state, double gap = 0.2)
    {
        var pair = Assert.Single(FitChecks.Run(state, gap, cancellationToken: Token).Pairs);
        output.WriteLine($"{pair.Kind} {pair.Code} found {pair.Distance:R} least {pair.Least:R}");
        output.WriteLine(pair.Message);
        return pair;
    }

    // Each pair Kerf only searches is proved through the aligned pair: M5 aside and turned (Kerf alone proves 0.0492 and
    // 0.0495), M8 and M12 aside and turned (Kerf alone proves nothing, and they were warned, swarf.fit-unproven). The least
    // is Kerf's aligned least, 0.0998676 at M5, less the most the move takes the bolt near the hole: the aside 5e-5 itself,
    // or, turned 0.0005° (8.7e-6 rad) about the plate's foot, about 10.7 mm × 8.7e-6 at the hole's top corners. Never over
    // Kerf's found figure, which is two real points' distance; within 1.1e-4 of it.
    [Theory]
    [InlineData("M5", 5.0, 5e-5, 0.0, 0.0998176081, "0.0998", "0.0000501", "their axes are 0.00005 mm apart")]
    [InlineData("M5", 5.0, 0.0, 0.0005, 0.0997741830, "0.0997", "0.0000935", "their axes are 0.0000506 mm apart and 0.0005° out of line")]
    [InlineData("M8", 8.0, 5e-5, 0.0, 0.0998215043, "0.0998", "0.0000501", "their axes are 0.00005 mm apart")]
    [InlineData("M12", 12.0, 0.0, 0.0005, 0.0997802741, "0.0997", "0.000109", "their axes are 0.0000589 mm apart and 0.0005° out of line")]
    public async Task A_bolt_a_hair_off_its_holes_axis_is_proved_through_the_aligned_pair(string size, double major, double aside, double tilt, double least, string said,
                                                                                         string travel, string cause)
    {
        var pair = Checked(await Worked(Bolt(size, major, aside, tilt)));
        Assert.Equal((FitKind.Fit, "swarf.fit-thread"), (pair.Kind, pair.Code));
        Assert.Equal(least, pair.Least!.Value, 1e-9);
        Assert.True(pair.Least <= pair.Distance, $"proved {pair.Least:R} over the {pair.Distance:R} Kerf found of two real points");
        Assert.InRange(pair.Distance!.Value - pair.Least.Value, 0, 1.1e-4);
        Assert.StartsWith($"Tapped and bolt_at: their {size} threads go together, at most 0.0999 mm apart on their flanks at the nearest and at least {said} mm, proved through the aligned pair " +
                          $"({cause}, so Kerf could only search them as they are; moved onto one axis, it proves them at least 0.0998 mm apart, and no point of the bolt near the hole " +
                          $"moves more than {travel} mm to get there): the fit their allowances leave (0.4 mm on the diameter between them).", pair.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("couldn't prove", pair.Message, StringComparison.Ordinal);
    }

    // A least gap between the least proved and the figure found: whether they are closer than it isn't known, and it is
    // warned with the least proved through the aligned pair; under the least proved (0.06), the fit, a quiet note, where on
    // Kerf's search alone (0.0492) it was warned.
    [Fact]
    public async Task A_least_gap_between_the_proved_least_and_the_figure_is_warned_and_one_under_both_is_quiet()
    {
        var state = await Worked(Bolt("M5", 5, 5e-5, 0));
        var between = Checked(state, gap: 0.09984);
        Assert.Equal((FitKind.Unchecked, FitChecks.Unproven), (between.Kind, between.Code));
        Assert.StartsWith("Tapped and bolt_at: their M5 threads go together, in step, at most 0.0999 mm apart on their flanks at the nearest, but couldn't be checked to the end: " +
                          "they are proved only at least 0.0998 mm apart, through the aligned pair (their axes are 0.00005 mm apart", between.Message, StringComparison.Ordinal);
        Assert.Contains("so whether they are closer than that isn't known.", between.Message, StringComparison.Ordinal);

        var under = Checked(state, gap: 0.06);
        Assert.Equal((FitKind.Fit, "swarf.fit-thread"), (under.Kind, under.Code));
        Assert.Contains("and at least 0.0998 mm, proved through the aligned pair", under.Message, StringComparison.Ordinal);
    }

    // Past Swarf's tolerance for going together (axes 1e-4 mm apart), the pair isn't a thread's fit: measured as any pair,
    // as Kerf searches it, never proved through an aligned pair.
    [Fact]
    public async Task A_bolt_past_the_tolerance_for_going_together_is_never_proved_through_the_aligned_pair()
    {
        var pair = Checked(await Worked(Bolt("M5", 5, 2e-4, 0)));
        Assert.NotEqual(FitKind.Fit, pair.Kind);
        Assert.Null(pair.Least);
        Assert.DoesNotContain("aligned", pair.Message, StringComparison.Ordinal);
    }

    // An exact reference for the bolt 5e-5 aside, of Swarf's own, from the two shapes alone: points of the bolt and of the
    // hole, each the nearest on its surface to the last on the other (Kerf's distance from a point to a surface), from many
    // starts round the side the bolt moved to, at heights through a whole pitch mid-plate. Every pair so found is two real
    // points, so their least is over the truth, and it converges on it; and it agrees with the hand's figure, the aligned
    // least less the aside times sin 30° (the radial share of the flank's normal), to 2e-7. The proved least is under it
    // and within 2.6e-5 of it: the price of the plain bound (the whole aside), where the flank takes only half of it.
    [Fact]
    public async Task The_proved_least_of_a_bolt_aside_is_under_a_fine_measure_of_the_truth_and_near_it()
    {
        const double aside = 5e-5;
        var state = await Worked(Bolt("M5", 5, aside, 0));
        var pair = Checked(state);
        var proved = pair.Least!.Value;
        var parts = state.Graph.Nodes.Single(n => n.Name == "parts").Blocks.Single().Nodes;
        var hole = Surface(state, parts.Single(n => n.Name == "tapped").Id);
        var bolt = Surface(state, parts.Single(n => n.Name == "bolt_at").Id);
        var best = double.PositiveInfinity;
        for (var degrees = -4.0; degrees <= 4.0; degrees += 4)
        {
            for (var z = 4.6; z <= 5.4 + 1e-9; z += 0.05)
            {
                var angle = degrees * Math.PI / 180;
                best = Math.Min(best, Settle(hole, bolt, new Point3D(2.2 * Math.Cos(angle), 2.2 * Math.Sin(angle), z)));
            }
        }

        var aligned = 0.0998675522; // Kerf's figure in step, proved to 2e-7 (A_coarse_bolt_in_step_…, M5)
        var hand = aligned - aside * 0.5;
        output.WriteLine($"fine {best:R}; hand {hand:R}; Kerf found {pair.Distance:R}; proved {proved:R}; fine less proved {best - proved:R}");
        Assert.Equal(hand, best, 2e-7);
        Assert.True(proved <= best, $"proved {proved:R} over the truth, at most {best:R}");
        Assert.InRange(best - proved, 0, 2.6e-5);
    }

    // The faces of a part's solid, as a surface: the nearest point on it to a point outside is on a face, never the point
    // itself, as it would be inside the solid.
    private static Kerf.Topology.Shape Surface(AppState state, NodeId node)
    {
        var part = (PartValue)state.ResultOf(node)!;
        return Kerf.Topology.Compound.Create([.. ((Kerf.Topology.Shape)part.Part.AsShape()).Faces().Select(f => (Kerf.Topology.Shape)f)]);
    }

    // From a start between the two, the nearest point of the bolt to it, then of the hole to that, and back, until the
    // distance between the two points settles: the least of those distances, each between two real points.
    private static double Settle(Kerf.Topology.Shape hole, Kerf.Topology.Shape bolt, Point3D start)
    {
        var onBolt = Nearest(bolt, start).On;
        var least = double.PositiveInfinity;
        for (var i = 0; i < 6; i++)
        {
            var (onHole, apart) = Nearest(hole, onBolt);
            least = Math.Min(least, apart);
            (onBolt, apart) = Nearest(bolt, onHole);
            least = Math.Min(least, apart);
        }

        return least;
    }

    private static (Point3D On, double Apart) Nearest(Kerf.Topology.Shape surface, Point3D point)
    {
        var taken = Distances.Between(surface, Kerf.Construction.ShapeFactory.At(point), cancellationToken: Token);
        var found = taken.Result.Value;
        return (found.Solutions[0].OnA, found.Value);
    }

    // The travel is the most over the box's corners, which holds for a turn as for a move: a turn of θ about the X axis
    // takes a point (x, y, z) 2 sin(θ/2) √(y² + z²) along, the most at a corner farthest from the axis. Leaving the turn out
    // (the move of the pivot alone) would say nought here and prove too much.
    [Fact]
    public void The_travel_is_the_most_any_corner_moves_a_turn_as_well_as_a_move()
    {
        var (lo, hi) = (new Point3D(-3, -3, 0), new Point3D(3, 3, 10));
        var moved = FitChecks.Travel(Transform3D.Translation(new Vector3D(3e-5, 4e-5, 0)), lo, hi);
        Assert.InRange(moved, 5e-5, 5e-5 + 2e-12);

        const double theta = 8.7e-6;
        var turned = FitChecks.Travel(Transform3D.Rotation(new Axis3D(new Point3D(0, 0, 0), new Direction3D(1, 0, 0)), theta), lo, hi);
        var exact = 2 * Math.Sin(theta / 2) * Math.Sqrt(3 * 3 + 10 * 10);
        Assert.InRange(turned, exact, exact * (1 + 1e-6));

        // Turned about a pivot off the box (10 mm below it), the travel grows with the reach from it: never taken from the
        // box's middle.
        var far = FitChecks.Travel(Transform3D.Rotation(new Axis3D(new Point3D(0, 0, -10), new Direction3D(1, 0, 0)), theta), lo, hi);
        Assert.InRange(far, 2 * Math.Sin(theta / 2) * Math.Sqrt(3 * 3 + 20 * 20), 2 * Math.Sin(theta / 2) * Math.Sqrt(3 * 3 + 20 * 20) * (1 + 1e-6));
    }
}
