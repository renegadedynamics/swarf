using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// The same work, many times in one process, gives the same answers every time (C4, 23 November 2026). .NET 10's code
/// swapped in part way through a loop (on-stack replacement) once overwrote the print checks' faces' centres on arm64 from
/// the fourth check on, so a patterned part's ceilings were all taken for the original's. Every program now compiles
/// methods with loops optimised from their first call; these hold that, and catch any fault of the kind that shows
/// only once code has run a while: they fail on the old code with DOTNET_TC_QuickJitForLoops=1.
/// </summary>
public sealed class RepeatedRunTests
{
    private const int Passes = 40;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Choice(string key) => new(new ChoiceValue(key));

    private static async Task<AppState> Worked(Graph graph)
    {
        // A new evaluator each time, so the work is done again, not served from a cache.
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    [Fact]
    public void Every_program_compiles_methods_with_loops_optimised_from_the_start()
    {
        // Directory.Build.props sets it for every program, this test project among them: its runtimeconfig.json says so.
        Assert.Equal("false", AppContext.GetData("System.Runtime.TieredCompilation.QuickJitForLoops")?.ToString(), ignoreCase: true);
    }

    [Fact]
    public async Task A_patterned_part_evaluated_and_checked_again_and_again_gives_the_same_answers()
    {
        // An M3 nut trap in a 30 × 30 × 10 plate, patterned three times 40 mm apart along X, printed with the traps' face
        // on the bed: three ceilings with the bolt hole through them, their middles at X = 0, 40 and 80, only the first the
        // trap's own. Evaluated afresh and checked each pass.
        var plate = Node.Create("part.box", 1, ("length", Mm(30)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
        var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version, ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)),
                               ("kind", Choice("nut"))).WithName("trap");
        var pattern = Node.Create("op.pattern-line", Registry.Default.Find("op.pattern-line")!.Version, ("shape", new NodeReference(hole.Id)),
                                  ("count", new Literal(new NumberValue(3, Dimension.None))), ("spacing", Mm(40)));
        var graph = Graph.Of(plate, hole, pattern).WithRow(TableKind.Nuts, TableLibrary.Swarf.Row(TableKind.Nuts, "M3")!);

        (double Volume, int Faces, string Found)? first = null;
        for (var pass = 0; pass < Passes; pass++)
        {
            var drawn = await Worked(graph);
            var part = PrintFace.Printed(drawn)!.Value.Shape;
            var top = part.Faces().Select((f, i) => (f, i)).Where(x => x.f.TryGetPlane is not null).OrderByDescending(x => x.f.Area).First(x => x.f.NormalAt().Z > 0.999).i;
            var findings = PrintChecks.Run(await Worked(PrintFace.PutOnBed(drawn, part, top).Graph), Printer.Default, cancellationToken: Token).Findings;

            var holed = findings.Where(f => f.Code == "swarf.print-bridge-hole").OrderBy(f => f.Region!.Centre.X).ToList();
            Assert.Equal(3, holed.Count);
            Assert.All(holed.Zip([0.0, 40.0, 80.0]), x => Assert.True(Math.Abs(x.First.Region!.Centre.X - x.Second) < 0.01,
                                                                          $"pass {pass}: a ceiling's middle at X = {x.First.Region!.Centre.X}, not {x.Second}"));
            Assert.Single(holed, f => f.Message.Contains("pocket of trap", StringComparison.Ordinal));

            // Everything said, to the last digit, is what the first pass said.
            var found = string.Join("\n", findings.Select(f => $"{f.Code} {f.Region?.Area:R} {f.Region?.Figure:R} {f.Region?.Centre} {f.Region?.Box} {f.Message}"));
            var now = (part.ComputeVolume(), part.Faces().Count, found);
            first ??= now;
            Assert.True(first == now, $"pass {pass} differs from the first:\n{now}\nagainst\n{first}");
        }
    }
}
