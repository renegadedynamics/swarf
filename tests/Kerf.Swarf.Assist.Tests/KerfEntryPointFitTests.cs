using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Check fit's and the print checks' distances and meshes go through Swarf's entry points (Distances.Between,
/// SolidMesh.Of), so a warning Kerf gives on any of them (forced here by <see cref="KerfSeam"/>, as no ordinary case meets
/// Kerf 0.10.0-offline.8's <c>geometry.conversion-inexact</c>) is said, and a distance it leaves unproved is never a quiet
/// clear.
/// </summary>
public sealed class KerfEntryPointFitTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Op(string id, string name, params (string, Argument)[] args) => Node.Create(id, Registry.Default.Find(id)!.Version, args).WithName(name);

    private static Node Box(string name) => Op("part.box", name, ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));

    private static Diagnostic Inexact() =>
        Diagnostic.Warning(Kerf.Geometry.GeometryOperations.ConversionInexact, "Kerf's words.").WithValue("largest", 0.001).WithValue("tolerance", 1e-7);

    private async Task<AppState> Worked(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    [Fact]
    public async Task A_pair_whose_distance_Kerf_warned_inexact_is_never_a_quiet_clear_and_the_warning_is_said()
    {
        // Two cubes exactly 0.2 apart are quiet at a least gap of 0.2 (FitCheckReviewTests); with the distance's warning,
        // the least may be 0.001 less, so the pair isn't clear, and what Kerf warned is said among what wasn't checked.
        var b = Box("b");
        var list = Op(Flow.List, "parts").WithBlocks(Block.Of("items", [Box("a"), Op("op.move", "b_at", ("shape", new NodeReference(b.Id)), ("by", Literals.Vector(10.2, 0, 0)))]));
        var state = await Worked(Graph.Of(b, list));
        using (KerfSeam.Adding(Inexact()))
        {
            var report = FitChecks.Run(state, 0.2, cancellationToken: Token);
            output.WriteLine(FitChecks.Text(report, id => id.Value));
            var pair = Assert.Single(report.Pairs);
            Assert.NotEqual(FitKind.Apart, pair.Kind);
            Assert.Contains(report.Unchecked, u => u.Code == "geometry.conversion-inexact" &&
                                                   u.Said.StartsWith("A and b_at: Kerf kept an approximation in the measurement", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task A_check_meshs_every_warning_is_said_beside_the_print_checks()
    {
        var block = Box("block");
        var state = await Worked(Graph.Of(block));
        using (KerfSeam.Adding(Inexact(), Diagnostic.Warning(Kerf.Meshing.Mesher.PointsUnshared, "Kerf's words.")))
        {
            var report = PrintChecks.Run(state, Printer.Default, cancellationToken: Token);
            Assert.Contains(report.Unchecked, u => u.StartsWith("Kerf kept an approximation in the mesh of ", StringComparison.Ordinal) &&
                                                   u.EndsWith("The checks measure that mesh.", StringComparison.Ordinal));
            Assert.Contains(report.Unchecked, u => u.StartsWith("Kerf couldn't share the points of some of ", StringComparison.Ordinal));
        }
    }

    // Two Ø10 × 10 cylinders, the second moved (7.5, 7.5, 0): 0.6066 apart at the nearest (7.5√2 − 10).
    private async Task<AppState> Cylinders()
    {
        var b = Op("part.cylinder", "b", ("diameter", Mm(10)), ("height", Mm(10)));
        var list = Op(Flow.List, "parts").WithBlocks(Block.Of("items", [Op("part.cylinder", "a", ("diameter", Mm(10)), ("height", Mm(10))),
                                                                         Op("op.move", "b_at", ("shape", new NodeReference(b.Id)), ("by", Literals.Vector(7.5, 7.5, 0)))]));
        return await Worked(Graph.Of(b, list));
    }

    [Theory]
    [InlineData(true)] // Kerf measured through an approximation kept past its tolerance: nothing proved
    [InlineData(false)] // an unproved distance whose lower is nought (as where Kerf can't place a point by a solid's boundary)
    public async Task At_a_least_gap_of_nought_a_pair_that_may_touch_is_never_clear(bool inexact)
    {
        // The review's case: at a least gap of nought the line is under nought, and a least of nought passed it, so a pair
        // that may even touch was a quiet "proved they are at least 0 mm apart", and the summary said nothing touches.
        var state = await Cylinders();
        var warning = inexact
            ? Inexact()
            : Diagnostic.Warning(Kerf.Measurement.MeasureOperations.DistanceUnproven, "Kerf's words.").WithValue("found", 0.6066).WithValue("lower", 0);
        using (KerfSeam.Adding(warning))
        {
            var report = FitChecks.Run(state, 0, cancellationToken: Token);
            output.WriteLine(FitChecks.Text(report, id => id.Value));
            var pair = Assert.Single(report.Pairs);
            Assert.Equal(FitKind.Unchecked, pair.Kind);
            Assert.Equal(FitChecks.Unproven, pair.Code);
            Assert.False(pair.Note);
            Assert.Contains("they may even touch or overlap, so whether they touch isn't known", pair.Message);
            Assert.DoesNotContain("proved they are at least", pair.Message);
            Assert.DoesNotContain("nothing overlaps", report.Counted);
            if (inexact)
            {
                // Measured through the approximation, the figure is only "about": no two real points are claimed.
                Assert.Contains("Kerf found them about 0.6066 mm apart, but measured them through an approximation", pair.Message);
            }
        }

        // Without the warning, the pair is apart, proved.
        Assert.Equal(FitKind.Apart, Assert.Single(FitChecks.Run(state, 0, cancellationToken: Token).Pairs).Kind);
    }

    [Fact]
    public void A_hole_spot_passed_over_for_Kerfs_warning_says_why()
    {
        // A click at a box's top face's centre snaps to it; where Kerf warns of the distance that checks it clear of the
        // face's edges, the centre isn't used, and the spot says why rather than vanishing into "nothing was near".
        var box = new Kerf.Modeling.Part([new Kerf.Modeling.Box(10, 10, 10).Shape]);
        var faces = box.Faces();
        var top = Enumerable.Range(0, faces.Count).MaxBy(k => faces[k].Center().Z);
        var c = faces[top].Center();
        var at = new System.Numerics.Vector3((float)c.X + 0.1f, (float)c.Y, (float)c.Z);
        Assert.Equal(HoleSnap.FaceCentre, Commands.HoleSpotOn(box, top, at, 1)!.Snap);
        using (KerfSeam.Adding(Inexact()))
        {
            var spot = Commands.HoleSpotOn(box, top, at, 1)!;
            Assert.Equal(HoleSnap.Clicked, spot.Snap);
            Assert.StartsWith("A centre near the click wasn't used: Kerf couldn't measure it clear of the face's edges without a warning (Kerf kept an approximation",
                              spot.Follows, StringComparison.Ordinal);
            Assert.Contains(". So it is fixed where you clicked", spot.Follows, StringComparison.Ordinal);
        }
    }
}
