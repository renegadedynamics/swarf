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
/// printed M8 bolt. Each thread is one finding in its own words (<c>swarf.print-thread</c>): which way up it prints, what its
/// flanks do then, and what its size makes of it; its flanks and teeth are never said again as generic overhangs and walls,
/// which spoke of "up to 89° from vertical" and "a wall 0.09 mm thick" (tidy/quiet-cases-and-documents). And a tapped part
/// put on the bed by a face exports closed, its thread whole.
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
            if (f.Region is { Points.Count: > 0 } r)
            {
                var points = r.Points.Values.SelectMany(p => p).ToList();
                output.WriteLine($"      {points.Count} points measured thin, z {points.Min(p => p.Z):0.###} to {points.Max(p => p.Z):0.###}, " +
                                 $"r {points.Min(p => Math.Sqrt(p.X * p.X + p.Y * p.Y)):0.###} to {points.Max(p => Math.Sqrt(p.X * p.X + p.Y * p.Y)):0.###}");
            }
        }

        return report.Findings;
    }

    // A face of the result facing a way: its number among the faces.
    private static int Facing(AppState s, System.Numerics.Vector3 way)
    {
        var part = PrintFace.Printed(s)!.Value.Shape;
        return part.Faces().Select((f, i) => (f, i)).Where(x => x.f.TryGetPlane is not null)
            .OrderByDescending(x => x.f.Area)
            .First(x => x.f.NormalAt() is var n && System.Numerics.Vector3.Distance(new((float)n.X, (float)n.Y, (float)n.Z), way) < 1e-6f).i;
    }

    // Whether a finding lies within a radius of the Z axis (in the part's own coordinates, as the regions are given).
    private static bool Within(PrintFinding f, double radius) =>
        f.Region is { } r && Math.Max(Math.Max(Math.Abs(r.Box.Min.X), Math.Abs(r.Box.Max.X)), Math.Max(Math.Abs(r.Box.Min.Y), Math.Abs(r.Box.Max.Y))) <= radius;

    // The thread's one thin wall, if said: its teeth. An ISO tooth is narrower than two nozzle lines over most of its
    // height (P/2 at the pitch line, its crest a flat P/4 wide in a hole and P/8 on a bolt; the allowance moves the whole
    // form, so these stay), so a wall is true. Its figure is the thinnest a ray reads, which near a tooth's corners and
    // cut-off ends is under the crest; never under 0.05 mm (that would be an edge's, said as the edge), never over it.
    private static void CrestAtMost(IReadOnlyList<PrintFinding> findings, double radius, double crest)
    {
        var walls = findings.Where(f => f.Code == "swarf.print-thin-wall").ToList();
        Assert.True(walls.Count <= 1, $"{walls.Count} thin walls for one thread");
        Assert.All(walls, w => Assert.True(Within(w, radius) && w.Region!.Figure is >= 0.05 && w.Region.Figure <= crest,
                                           $"a wall of {w.Region?.Figure} mm, not the teeth"));
    }

    // Nothing of a thread's flanks or teeth is said as a generic overhang or wall.
    private static void NoGenericFindings(IReadOnlyList<PrintFinding> findings) =>
        Assert.DoesNotContain(findings, f => f.Code is "swarf.print-overhang" or "swarf.print-thin-wall");

    [Fact]
    public async Task An_upright_tapped_hole_is_one_finding_in_its_threads_words()
    {
        var findings = Said("M5 tapped through a plate, upright", PrintChecks.Run(await Worked(TappedPlate()), Printer.Default, cancellationToken: Token));
        // Upright, the flanks lean 60° from vertical (ISO's 30° half-angle), each turn overhanging by no more than the
        // thread's depth: it prints, so it is a note, with its figures, its region the flanks within the hole.
        var thread = Assert.Single(findings, f => f.Code == "swarf.print-thread");
        Assert.True(thread.Note);
        Assert.StartsWith("The M5 thread of tapped prints upright, its axis vertical: its flanks lean 60° from vertical, past the 45° limit, but each turn " +
                          "overhangs by no more than the thread's depth", thread.Message, StringComparison.Ordinal);
        Assert.Contains("Each turn of its 0.8 mm pitch is 4 layers of 0.2 mm.", thread.Message, StringComparison.Ordinal);
        Assert.InRange(thread.Region!.Figure, 59, 61);
        Assert.True(Within(thread, 2.7));
        NoGenericFindings(findings);
        Assert.True(findings.Count <= 2, $"{findings.Count} findings");
    }

    [Fact]
    public async Task A_tapped_hole_lying_flat_is_one_warning_in_its_threads_words()
    {
        var upright = await Worked(TappedPlate());
        var side = PrintFace.PutOnBed(upright, PrintFace.Printed(upright)!.Value.Shape, Facing(upright, -System.Numerics.Vector3.UnitY));
        var findings = Said("M5 tapped through a plate, lying on its side", PrintChecks.Run(await Worked(side.Graph), Printer.Default, cancellationToken: Token));
        // Its flanks under the hole's roof face down nearly flat, where no support reaches: a warning, the thread's, saying
        // what printing it upright does; nothing else said within the hole but the knife edge at the far face, quietly.
        var thread = Assert.Single(findings, f => f.Code == "swarf.print-thread");
        Assert.False(thread.Note);
        Assert.StartsWith("The M5 thread of tapped prints lying on its side: under the hole's roof its flanks face down up to", thread.Message, StringComparison.Ordinal);
        Assert.Contains("printed upright, its flanks lean only 60° from vertical", thread.Message, StringComparison.Ordinal);
        Assert.True(thread.Region!.Centre.Y > 0, "the thread's overhang not in the hole's roof");
        Assert.All(findings, f => Assert.True(Within(f, 2.7), $"{f.Message} is outside the hole"));
        NoGenericFindings(findings);
        Assert.All(findings.Where(f => f.Code != "swarf.print-thread"), f => Assert.True(f.Note, $"{f.Message} is a warning"));
    }

    [Fact]
    public async Task A_printed_bolt_is_one_finding_in_its_threads_words()
    {
        var findings = Said("an M8 bolt standing on its head", PrintChecks.Run(await Worked(PrintedBolt()), Printer.Default, cancellationToken: Token));
        var thread = Assert.Single(findings, f => f.Code == "swarf.print-thread");
        Assert.StartsWith("The M8 thread of bolt prints upright, its axis vertical: its flanks lean 60° from vertical", thread.Message, StringComparison.Ordinal);
        Assert.Contains("take a nut", thread.Message, StringComparison.Ordinal);
        Assert.InRange(thread.Region!.Figure, 59, 61);
        Assert.True(Within(thread, 4.1));
        NoGenericFindings(findings);
        Assert.True(findings.Count <= 2, $"{findings.Count} findings");
    }

    [Fact]
    public async Task A_small_thread_whose_depth_is_under_a_nozzle_line_says_so_and_what_to_do()
    {
        // An M3's depth (0.27 mm with the allowance) is less than a 0.4 mm nozzle's line: its form may barely print, and the
        // advice is a tap or an insert, never that it prints; at 0.5 mm pitch each turn is 2.5 layers of 0.2 mm.
        var plate = Node.Create("part.box", 1, ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10))).WithName("plate");
        var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version, ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)),
            ("kind", Choice("threaded")), ("thread", Choice("M3"))).WithName("small");
        var graph = Graph.Of(plate, hole).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, "M3")!);
        var findings = Said("M3 tapped through a plate, upright", PrintChecks.Run(await Worked(graph), Printer.Default, cancellationToken: Token));
        var thread = Assert.Single(findings, f => f.Code == "swarf.print-thread");
        Assert.False(thread.Note);
        Assert.Contains("is 2.5 layers of 0.2 mm, too few to shape it well", thread.Message, StringComparison.Ordinal);
        Assert.Contains("is less than one line of a 0.4 mm nozzle, so its form may barely print: tap the hole after printing, or make it a pocket for a heat-set insert.",
                        thread.Message, StringComparison.Ordinal);
        NoGenericFindings(findings);
    }

    // A plate tapped through from its top, standing on its bottom, so the thread's far-face mouth is just above the bed.
    private static Graph Through(double thick, params (string, Argument)[] thread)
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(40)), ("height", Mm(thick))).WithName("plate");
        var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version,
            [("at", Literals.Vector(0, 0, thick)), ("target", new NodeReference(plate.Id)), ("kind", Choice("threaded")), .. thread]).WithName("tapped");
        return Graph.Of(plate, hole).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, "M10")!);
    }

    // A part standing h above the bed on something small: a 20 × 20 box on a 10 × 10 foot (a ceiling of 300 mm² round it), a
    // bar on two feet 24 mm apart (a bridge of 240 mm²), or a 20 × 20 box on a Ø1 pin (an overhang of 399 mm²).
    private static Graph Standing(string what, double h)
    {
        var nodes = new List<Node>();
        Node Add(Node n)
        {
            nodes.Add(n);
            return n;
        }

        Node Placed(Node shape, double x, double z) => Add(Node.Create("op.move", 1, ("shape", new NodeReference(shape.Id)), ("by", Literals.Vector(x, 0, z))));
        Node Join(Node a, Node b) => Add(Node.Create("op.join", 1, ("target", new NodeReference(a.Id)), ("tool", new NodeReference(b.Id))));
        switch (what)
        {
            case "foot":
            {
                var foot = Add(Node.Create("part.box", 1, ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(h))));
                var top = Add(Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(5))));
                Join(foot, Placed(top, 0, h));
                break;
            }
            case "feet":
            {
                var left = Add(Node.Create("part.box", 1, ("length", Mm(5)), ("width", Mm(10)), ("height", Mm(h))));
                var right = Add(Node.Create("part.box", 1, ("length", Mm(5)), ("width", Mm(10)), ("height", Mm(h))));
                var bar = Add(Node.Create("part.box", 1, ("length", Mm(34)), ("width", Mm(10)), ("height", Mm(2))));
                Join(Join(Placed(left, -14.5, 0), Placed(right, 14.5, 0)), Placed(bar, 0, h));
                break;
            }
            default:
            {
                var pin = Add(Node.Create("part.cylinder", 1, ("diameter", Mm(1)), ("height", Mm(h))));
                var top = Add(Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(5))));
                Join(pin, Placed(top, 0, h));
                break;
            }
        }

        return Graph.Of([.. nodes]);
    }

    [Theory]
    [InlineData(0.05)]
    [InlineData(0.2)]
    [InlineData(1.0)]
    public async Task A_face_is_left_to_the_first_layer_only_below_its_middle(double layer)
    {
        // Round 6 of the review: a slicer cuts each layer at its middle, so a face facing down between half the first layer and
        // the whole is printed by the second layer over air. Only one wholly lower than half is printed in the first.
        var printer = Printer.Default with { Limits = Printer.Default.Limits with { FirstLayer = layer } };
        foreach (var what in new[] { "foot", "feet", "pin" })
        {
            foreach (var h in new[] { 0.06, 0.15, 0.3, 0.9 })
            {
                var report = PrintChecks.Run(await Worked(Standing(what, h)), printer, cancellationToken: Token);
                var said = report.Findings.Any(f => f.Code is "swarf.print-overhang" or "swarf.print-long-bridge" or "swarf.print-bridge");
                Assert.True(said == h >= layer / 2, $"{what} {h} mm up, first layer {layer} mm: {(said ? "said" : "left out")}; " +
                                                     string.Join(" / ", report.Findings.Select(f => f.Message)) + " | " + string.Join(" / ", report.LeftOut));
            }
        }
    }

    [Fact]
    public async Task A_mouth_lower_than_the_first_layer_prints_with_it_and_one_higher_is_said()
    {
        // Round 5 of the review: an M10 through a 10 mm plate has a mouth P/16 = 0.09 mm deep at the bed, which read as "A flat
        // ceiling 10.2 mm across … likely to sag". Lower than half the first layer (0.1 of 0.2 mm), it prints in it, and is said
        // among what was left out.
        var report = PrintChecks.Run(await Worked(Through(10, ("thread", Choice("M10")))), Printer.Default, cancellationToken: Token);
        Said("M10 through a 10 mm plate", report);
        Assert.DoesNotContain(report.Findings, f => f.Code is "swarf.print-bridge" or "swarf.print-long-bridge" || f.Region is { Box.Max.Z: < 0.3f } r && r.Kind == PrintRegionKind.Overhang);
        Assert.Contains(report.LeftOut, l => l.Contains("lower than half the first layer (0.1 mm of 0.2 mm) above the bed", StringComparison.Ordinal));

        // A pitch of 4 mm: its mouth is 0.25 mm deep, above half the first layer, and is said.
        var coarse = PrintChecks.Run(await Worked(Through(16, ("thread", Choice("custom")), ("major", Mm(24)), ("pitch", Mm(4)))), Printer.Default, cancellationToken: Token);
        Said("a 24 mm thread of 4 mm pitch through a 16 mm plate", coarse);
        Assert.Contains(coarse.Findings, f => f.Region is { Box.Max.Z: < 0.3f } r && r.Kind is PrintRegionKind.Bridge or PrintRegionKind.LongBridge or PrintRegionKind.Overhang);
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
