using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// What the print checks say of threads (23 November 2026): an M5 tapped plate standing upright and lying on its side, and a
/// printed M8 bolt. The findings are few and true: a thread is its flanks judged by slope and its crest (narrower than a
/// nozzle line, so said once as a thin wall), never a dozen walls; and a tapped part put on the bed by a face exports closed, its thread whole.
/// </summary>
public sealed class ThreadPrintCheckTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Choice(string key) => new(new ChoiceValue(key));

    private static async Task<AppState> Worked(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    private static Graph TappedPlate()
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10))).WithName("plate");
        var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version, ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)),
            ("kind", Choice("threaded")), ("thread", Choice("M5"))).WithName("tapped");
        return Graph.Of(plate, hole).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, "M5")!);
    }

    private static Graph PrintedBolt()
    {
        var head = Node.Create("part.cylinder", 1, ("diameter", Mm(13)), ("height", Mm(5))).WithName("head");
        var shank = Node.Create("part.cylinder", 1, ("diameter", Mm(8)), ("height", Mm(16))).WithName("shank");
        var raised = Node.Create("op.move", 1, ("shape", new NodeReference(shank.Id)), ("by", Literals.Vector(0, 0, 5))).WithName("raised");
        var blank = Node.Create("op.join", 1, ("target", new NodeReference(head.Id)), ("tool", new NodeReference(raised.Id))).WithName("blank");
        var face = new Selector(Selects.Faces, new NodeReference(blank.Id), SelectorSteps.Parse(".Where(GeomType.Cylinder).GroupBy(Axis.Z).Last()"), null);
        var bolt = Node.Create("op.thread", 1, ("face", face), ("thread", Choice("M8"))).WithName("bolt");
        return Graph.Of(head, shank, raised, blank, bolt).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, "M8")!);
    }

    // The report's findings, each written to the test's output in its own words.
    private IReadOnlyList<PrintFinding> Said(string what, PrintReport report)
    {
        output.WriteLine($"{what}: {report.Findings.Count} findings");
        foreach (var f in report.Findings)
        {
            output.WriteLine($"   [{f.Check}, {f.Code}] {f.Message}");
        }

        return report.Findings;
    }

    // A face of the result facing a way: its number among the faces.
    private static int Facing(AppState s, System.Numerics.Vector3 way)
    {
        var part = PrintFace.Printed(s)!.Value.Shape;
        return part.Faces().Select((f, i) => (f, i)).Where(x => x.f.IsPlanar is not null)
            .OrderByDescending(x => x.f.Area)
            .First(x => x.f.NormalAt() is var n && System.Numerics.Vector3.Distance(new((float)n.X, (float)n.Y, (float)n.Z), way) < 1e-6f).i;
    }

    // Whether a finding lies within a radius of the Z axis (in the part's own coordinates, as the regions are given).
    private static bool Within(PrintFinding f, double radius) =>
        f.Region is { } r && Math.Max(Math.Max(Math.Abs(r.Box.Min.X), Math.Abs(r.Box.Max.X)), Math.Max(Math.Abs(r.Box.Min.Y), Math.Abs(r.Box.Max.Y))) <= radius;

    // The thread's one thin wall, if said: its crest. An ISO crest is a flat P/4 wide in a hole (P/8 on a bolt), narrowed
    // by the allowance's 2·(a/2)·tan 30° = 0.115 mm, so a 0.1 mm crest on an M5 hole and a 0.04 mm one on an M8 bolt are
    // true; what would be wrong is a dozen walls, or one outside the thread.
    private static void CrestAtMost(IReadOnlyList<PrintFinding> findings, double radius, double crest)
    {
        var walls = findings.Where(f => f.Code == "swarf.print-thin-wall").ToList();
        Assert.True(walls.Count <= 1, $"{walls.Count} thin walls for one thread");
        Assert.All(walls, w => Assert.True(Within(w, radius) && w.Region!.Figure <= crest, $"a wall of {w.Region?.Figure} mm, not the crest"));
    }

    [Fact]
    public async Task An_upright_tapped_hole_is_its_flanks_by_slope_and_its_crest()
    {
        var findings = Said("M5 tapped through a plate, upright", PrintChecks.Run(await Worked(TappedPlate()), Printer.Default, cancellationToken: Token));
        // The downward flanks, 60° from vertical (ISO's 30° half-angle), as one overhang within the hole; and the crest.
        var overhang = Assert.Single(findings, f => f.Check == PrintCheck.Overhangs);
        Assert.InRange(overhang.Region!.Figure, 59, 61);
        Assert.True(Within(overhang, 2.7));
        CrestAtMost(findings, 2.7, 0.15);
        Assert.True(findings.Count <= 2, $"{findings.Count} findings");
    }

    [Fact]
    public async Task A_tapped_hole_lying_flat_is_said_in_a_few_findings_within_the_hole()
    {
        var upright = await Worked(TappedPlate());
        var side = PrintFace.PutOnBed(upright, PrintFace.Printed(upright)!.Value.Shape, Facing(upright, -System.Numerics.Vector3.UnitY));
        var findings = Said("M5 tapped through a plate, lying on its side", PrintChecks.Run(await Worked(side.Graph), Printer.Default, cancellationToken: Token));
        // Every finding is the thread's: its roof (flanks by slope, the hole's top), its crest, its knife edge at the far face.
        Assert.All(findings, f => Assert.True(Within(f, 2.7), $"{f.Message} is outside the hole"));
        Assert.All(findings.Where(f => f.Check == PrintCheck.Overhangs), f => Assert.True(f.Region!.Centre.Y > 0, "an overhang not in the hole's roof"));
        CrestAtMost(findings, 2.7, 0.15);
        Assert.True(findings.Count <= 4, $"{findings.Count} findings");
    }

    [Fact]
    public async Task A_printed_bolt_is_its_flanks_by_slope_and_its_crest()
    {
        var findings = Said("an M8 bolt standing on its head", PrintChecks.Run(await Worked(PrintedBolt()), Printer.Default, cancellationToken: Token));
        var overhang = Assert.Single(findings, f => f.Check == PrintCheck.Overhangs);
        Assert.InRange(overhang.Region!.Figure, 59, 61);
        Assert.True(Within(overhang, 4.1));
        CrestAtMost(findings, 4.1, 0.06);
        Assert.True(findings.Count <= 2, $"{findings.Count} findings");
    }

    [Fact]
    public async Task A_tapped_part_put_on_the_bed_by_a_face_exports_closed_with_its_thread_whole()
    {
        // The as-drawn mesh, rigidly moved: the same triangles, every one; and closed (an open mesh is said by the export).
        var upright = await Worked(TappedPlate());
        var drawn = Exports.Write(upright, ShapeFormat.Stl, cancellationToken: Token);
        var side = await Worked(PrintFace.PutOnBed(upright, PrintFace.Printed(upright)!.Value.Shape, Facing(upright, -System.Numerics.Vector3.UnitY)).Graph);
        var turned = Exports.Write(side, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal(drawn.Data.Length, turned.Data.Length);
        Assert.Contains(turned.Warnings, w => w.Code == "swarf.export-turned-for-print");
        Assert.DoesNotContain(turned.Warnings, w => w.Code.Contains("open", StringComparison.Ordinal) || w.Code.Contains("not-meshed", StringComparison.Ordinal) ||
                                                    w.Code.Contains("faces-left-out", StringComparison.Ordinal));
        // The thread is there: as many triangles as the as-drawn, far more than a plain bore's.
        Assert.True(BitConverter.ToUInt32(turned.Data, 80) > 5000);
    }
}
