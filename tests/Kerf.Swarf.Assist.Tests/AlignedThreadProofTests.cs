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
    [InlineData("M5", 5.0, 5e-5, 0.0, 0.0998175522, "0.0998", "0.0000501", "their axes are 0.00005 mm apart")]
    [InlineData("M5", 5.0, 0.0, 0.0005, 0.0997741271, "0.0997", "0.0000935", "their axes are 0.0000506 mm apart and 0.0005° out of line")]
    [InlineData("M8", 8.0, 5e-5, 0.0, 0.0998214420, "0.0998", "0.0000501", "their axes are 0.00005 mm apart")]
    [InlineData("M12", 12.0, 0.0, 0.0005, 0.0997800614, "0.0997", "0.000109", "their axes are 0.0000589 mm apart and 0.0005° out of line")]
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
        return Kerf.Topology.Compound.Create([.. ((Kerf.Topology.Shape)part.Part.Shape).Faces().Select(f => (Kerf.Topology.Shape)f)]);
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
        var taken = Distances.Between(surface, Kerf.Construction.ShapeFactory.VertexAt(point), cancellationToken: Token);
        var found = taken.Result.Value;
        return (found.Solutions[0].PointOnA, found.Value);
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
        var turned = FitChecks.Travel(Transform3D.Rotation(new Axis3D(new Point3D(0, 0, 0), new Direction3D(1, 0, 0)), Angle.FromRadians(theta)), lo, hi);
        var exact = 2 * Math.Sin(theta / 2) * Math.Sqrt(3 * 3 + 10 * 10);
        Assert.InRange(turned, exact, exact * (1 + 1e-6));

        // Turned about a pivot off the box (10 mm below it), the travel grows with the reach from it: never taken from the
        // box's middle.
        var far = FitChecks.Travel(Transform3D.Rotation(new Axis3D(new Point3D(0, 0, -10), new Direction3D(1, 0, 0)), Angle.FromRadians(theta)), lo, hi);
        Assert.InRange(far, 2 * Math.Sin(theta / 2) * Math.Sqrt(3 * 3 + 20 * 20), 2 * Math.Sin(theta / 2) * Math.Sqrt(3 * 3 + 20 * 20) * (1 + 1e-6));
    }
    // ----- Each step decided on its own: how the proof falls back, and what is said (FitChecks.Moving, Bounded, Judged,
    // Flanks). Kerf proves every aligned pair the fit suite can make, so the ways it falls back are fed here by hand.

    private static readonly System.Numerics.Vector3 Origin = default;

    // An M5 thread pair as Fitting makes it: the hole's thread on the Z axis from 0 to 10, the bolt's 5e-5 aside.
    private static FitChecks.ThreadPair Pair(bool inStep = true, (double, double, double)? across = null)
    {
        var hole = new ThreadPlace((0, 0, 0), (0, 0, 1), (1, 0, 0), 0, 10, 0.8, 2.6, 2.1, true);
        var bolt = new ThreadPlace((5e-5, 0, -5), (0, 0, 1), across ?? (1, 0, 0), 0, 20, 0.8, 2.4, 1.9, false);
        return new FitChecks.ThreadPair("M5", 0.4, hole, -5, 15, 2.6, 1.9, 0.8, inStep, 5e-5, 0, 0, bolt, HoleIsA: true);
    }

    private static readonly Checks.Apart Searched = new(0.0998427, 0.049251, false, 0.0505);

    private static FitChecks.FlanksSaid Said(FitChecks.Aligned? through, double gap = 0.2, Checks.Apart? flanks = null, bool inStep = true) =>
        FitChecks.Flanks(0, 1, "tapped", "bolt_at", Pair(inStep), flanks ?? Searched, through, gap, (Origin, Origin));

    [Fact]
    public void The_move_carries_the_bolts_axis_onto_the_holes_and_none_is_made_from_an_across_along_the_axis()
    {
        var t = FitChecks.Moving(Pair())!.Value;
        var on = t * new Point3D(5e-5, 0, 3);
        Assert.Equal(0, on.X, 1e-15);
        Assert.Equal(0, on.Y, 1e-15);
        Assert.InRange(FitChecks.Travel(t, new Point3D(-3, -3, 0), new Point3D(3, 3, 10)), 5e-5, 5e-5 + 2e-12);
        Assert.Null(FitChecks.Moving(Pair(across: (0, 0, 1))));
    }

    [Fact]
    public void The_moved_pair_proves_nothing_where_Kerf_didnt_prove_it_or_a_box_wont_bound_it_or_the_travel_takes_it_all()
    {
        var t = Transform3D.Translation(new Vector3D(-5e-5, 0, 0));
        var hole = new BoundingBox(new Point3D(-3, -3, 0), new Point3D(3, 3, 10));
        var bolt = new BoundingBox(new Point3D(-2.5, -2.5, -5), new Point3D(2.5, 2.5, 15));
        var proved = new Checks.Apart(0.0998676, 0.0998675, true, 1.4e-7);
        Assert.Equal(0.0998675 - 5e-5, FitChecks.Bounded(t, proved, false, hole, bolt).Least!.Value, 1e-11);

        Assert.Equal(FitChecks.NotAligned.Unproved, FitChecks.Bounded(t, null, false, hole, bolt).Why);
        Assert.Equal(FitChecks.NotAligned.Unproved, FitChecks.Bounded(t, Searched, false, hole, bolt).Why);
        Assert.Equal(FitChecks.NotAligned.Unproved, FitChecks.Bounded(t, proved with { Approximated = true }, false, hole, bolt).Why);
        Assert.Equal(FitChecks.NotAligned.Unproved, FitChecks.Bounded(t, proved, true, hole, bolt).Why);
        Assert.Equal(FitChecks.NotAligned.Unbounded, FitChecks.Bounded(t, proved, false, BoundingBox.Empty, bolt).Why);
        Assert.Equal(FitChecks.NotAligned.Unbounded, FitChecks.Bounded(t, proved, false, hole, new BoundingBox(new Point3D(50, 50, 50), new Point3D(60, 60, 60))).Why);
        var all = FitChecks.Bounded(Transform3D.Translation(new Vector3D(-0.2, 0, 0)), proved, false, hole, bolt);
        Assert.Null(all.Least);
        // The travel, 0.2 and the bound's slack (a part in 10⁹), said rounded up: "0.2001".
        Assert.Equal("and moved onto one axis, Kerf proves them at least 0.0998 mm apart, but the move takes the bolt up to 0.2001 mm, which proves nothing", InWords.Plain(all.Why));
    }

    [Fact]
    public void The_least_proved_is_used_only_over_Kerfs_own_and_over_Kerfs_figure_it_is_a_contradiction()
    {
        var good = new FitChecks.Aligned(0.0998676, 5.01e-5, 0.0998175, null);
        Assert.Equal(0.0998175, FitChecks.Judged(good, Searched).Least);
        var noMore = FitChecks.Judged(good with { Least = 0.04 }, Searched);
        Assert.Null(noMore.Least);
        Assert.False(noMore.Contradicted);
        Assert.Equal("and moved onto one axis, Kerf proves them at least 0.0998 mm apart, but the move takes the bolt up to 0.0000501 mm, which proves no more", InWords.Plain(noMore.Why));
        var over = FitChecks.Judged(good with { Least = 0.0998500 }, Searched);
        Assert.True(over.Contradicted);
        Assert.Null(over.Least);
        Assert.Equal(0.09985, over.Claimed);
    }

    // A proof shown wrong is loud: warned, never the fit, whatever the least gap.
    [Theory]
    [InlineData(0.2)]
    [InlineData(0.06)]
    public void A_proof_through_the_aligned_pair_over_Kerfs_figure_is_warned_never_a_note(double gap)
    {
        var said = Said(FitChecks.Judged(new FitChecks.Aligned(0.0998676, 1e-8, 0.09985, null), Searched), gap);
        var pair = Assert.IsType<FitPair>(said.Warned);
        Assert.Equal((FitKind.Unchecked, FitChecks.Unproven), (pair.Kind, pair.Code));
        Assert.Null(pair.Least);
        Assert.Equal("Tapped and bolt_at: their M5 threads go together, in step, but couldn't be checked to the end: Kerf found two points of their flanks 0.0998427 mm apart, " +
                     "but the proof through the aligned pair said they are at least 0.09985 mm apart, more than that, so a proof is wrong (Kerf's or Swarf's) and isn't used: " +
                     "how near the threads come isn't known. Kerf proves a thread's distance only where both turn about one axis with one pitch, and their axes are 0.00005 mm apart, " +
                     "so it could only search them.", pair.Message);
    }

    // A claim over Kerf's figure by less than a ten-millionth still reads as the larger: places are added until it does.
    [Theory]
    [InlineData(0.0998427, 0.09984275, "0.0998427", "0.09984275")]
    [InlineData(0.09984271, 0.09984272, "0.09984271", "0.09984272")]
    [InlineData(0.0998427, 0.0998431, "0.0998427", "0.0998431")]
    public void A_contradiction_always_reads_the_claim_over_Kerfs_figure(double found, double claimed, string foundSaid, string claimedSaid)
    {
        // The figures carry their lengths, for a document in inches: what is compared is how they read in mm.
        var (first, second) = FitChecks.Ordered(found, claimed);
        Assert.Equal((foundSaid, claimedSaid), (InWords.Plain(first), InWords.Plain(second)));
        var real = Searched with { Found = found };
        var pair = Assert.IsType<FitPair>(Said(FitChecks.Judged(new FitChecks.Aligned(0.0998676, 1e-8, claimed, null), real), flanks: real).Warned);
        Assert.Contains($"flanks {foundSaid} mm apart, but the proof through the aligned pair said they are at least {claimedSaid} mm apart, more than that", pair.Message, StringComparison.Ordinal);
    }

    // Each way the aligned pair falls back is said after the cause, and the pair is said as Kerf searched it.
    [Theory]
    [InlineData("unmoved", "and Swarf couldn't move the bolt onto the hole's axis to prove it that way")]
    [InlineData("unproved", "and Kerf couldn't prove the pair moved onto one axis either")]
    [InlineData("unbounded", "and Swarf couldn't bound how far the move takes the bolt")]
    [InlineData("nothing", "and moved onto one axis, Kerf proves them at least 0.0998 mm apart, but the move takes the bolt up to 0.2001 mm, which proves nothing")]
    [InlineData("nomore", "and moved onto one axis, Kerf proves them at least 0.0998 mm apart, but the move takes the bolt up to 0.0000501 mm, which proves no more")]
    public void Each_way_the_aligned_pair_falls_back_is_said_and_the_pair_said_as_searched(string how, string why)
    {
        var through = how switch
        {
            "unmoved" => new FitChecks.Aligned(0, 0, null, FitChecks.NotAligned.Unmoved),
            "unproved" => new FitChecks.Aligned(0, 0, null, FitChecks.NotAligned.Unproved),
            "unbounded" => new FitChecks.Aligned(0.0998676, 0, null, FitChecks.NotAligned.Unbounded),
            "nothing" => FitChecks.Bounded(Transform3D.Translation(new Vector3D(-0.2, 0, 0)), new Checks.Apart(0.0998676, 0.0998675, true, 1.4e-7), false,
                                           new BoundingBox(new Point3D(-3, -3, 0), new Point3D(3, 3, 10)), new BoundingBox(new Point3D(-2.5, -2.5, -5), new Point3D(2.5, 2.5, 15))),
            _ => FitChecks.Judged(new FitChecks.Aligned(0.0998676, 5.01e-5, 0.04, null), Searched),
        };
        Assert.Equal(why, InWords.Plain(through.Why));
        var searchedWords = "Kerf proves a thread's distance only where both turn about one axis with one pitch, and their axes are 0.00005 mm apart, so it could only search them";

        // Under the least gap, as a fit is: the fit, with Kerf's least and why it is no more.
        var fit = Said(through);
        Assert.Null(fit.Warned);
        Assert.Equal((FitKind.Fit, "swarf.fit-thread"), (fit.Kind, fit.Code));
        Assert.Equal(0.049251, fit.Least);
        Assert.Equal($"their M5 threads go together, at most 0.0999 mm apart on their flanks at the nearest (Kerf proves at least 0.0492 mm, but couldn't prove there is no nearer place: " +
                     $"{searchedWords} ({why})): the fit their allowances leave (0.4 mm on the diameter between them)", InWords.Plain(fit.Fit));

        // A least gap between Kerf's least and its figure: the in-step pair Kerf only searched is warned.
        var between = Assert.IsType<FitPair>(Said(through, gap: 0.06).Warned);
        Assert.Equal((FitKind.Unchecked, FitChecks.Unproven), (between.Kind, between.Code));
        Assert.Equal("Tapped and bolt_at: their M5 threads go together, in step, at most 0.0999 mm apart on their flanks at the nearest, but couldn't be checked to the end: " +
                     "Kerf proves them only at least 0.0492 mm apart, under the 0.06 mm you want between parts, and couldn't prove there is no nearer place, so whether they are " +
                     $"closer than that isn't known. {searchedWords} ({why}).", between.Message);

        // Flanks Kerf can't prove apart at all: warned that they may touch.
        var touching = Assert.IsType<FitPair>(Said(through, flanks: new Checks.Apart(0.0998466, 0, false, 0.0998466)).Warned);
        Assert.Equal((FitKind.Unchecked, FitChecks.Unproven), (touching.Kind, touching.Code));
        Assert.Equal("Tapped and bolt_at: their M5 threads go together, in step, but couldn't be checked to the end: Kerf found their flanks 0.0998 mm apart and couldn't prove " +
                     $"there is no nearer place, so whether the threads touch isn't known. {searchedWords} ({why}).", touching.Message);
    }
}
