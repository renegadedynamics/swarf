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
}
