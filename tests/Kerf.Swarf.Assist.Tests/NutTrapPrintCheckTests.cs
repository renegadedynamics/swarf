using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// What the print checks say of nut traps (23 November 2026), measured, not asserted from the design: an M3 trap entered
/// from the face, printed with that face on the bed, so the pocket's closed end is a ceiling with the round hole going on
/// up through it; with no bridging, a sacrificial layer and stepped layers; and one entered from the side, printed as drawn.
/// </summary>
public sealed class NutTrapPrintCheckTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Choice(string key) => new(new ChoiceValue(key));

    private static async Task<AppState> Worked(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    // A 30 × 30 × 10 plate standing on the XY plane, an M3 nut trap at the middle of its top.
    private static Graph Trapped(params (string, Argument)[] more)
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(30)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
        var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version,
            [("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)), ("kind", Choice("nut")), .. more]).WithName("trap");
        return Graph.Of(plate, hole).WithRow(TableKind.Nuts, TableLibrary.Swarf.Row(TableKind.Nuts, "M3")!);
    }

    // The same, printed with its top face, where the nut goes in, on the bed.
    private static async Task<AppState> FaceDown(params (string, Argument)[] more)
    {
        var drawn = await Worked(Trapped(more));
        var part = PrintFace.Printed(drawn)!.Value.Shape;
        var top = part.Faces().Select((f, i) => (f, i)).Where(x => x.f.IsPlanar is not null)
            .OrderByDescending(x => x.f.Area).First(x => x.f.NormalAt().Z > 0.999).i;
        return await Worked(PrintFace.PutOnBed(drawn, part, top).Graph);
    }

    private IReadOnlyList<PrintFinding> Said(string what, PrintReport report)
    {
        output.WriteLine($"{what}: {report.Findings.Count} findings");
        foreach (var f in report.Findings)
        {
            output.WriteLine($"   [{f.Check}, {f.Code}] {f.Message}");
        }

        return report.Findings;
    }

    [Fact]
    public async Task With_no_bridging_the_ceiling_over_the_hex_is_a_bridge_with_the_hole_through_it()
    {
        // The pocket's end, 5.7 mm across its flats, with the Ø3.4 hole going on up through it: a bridge by its span, but
        // the lines beside the hole are held at one end only, which the bridge's rule alone would call sound.
        var finding = Assert.Single(Said("no bridging, face down", PrintChecks.Run(await FaceDown(), Printer.Default, cancellationToken: Token)));
        Assert.Equal("swarf.print-bridge-hole", finding.Code);
        Assert.False(finding.Note);
        Assert.Equal(5.7, finding.Region!.Figure, 1);
        Assert.InRange(finding.Region.Pierced!.Value, 3.3, 3.41);
        Assert.Contains("held at one end only", finding.Message);
    }

    [Fact]
    public async Task A_sacrificial_layer_is_a_bridge_across_the_hex_and_a_flat_skin_one_layer_thick()
    {
        var findings = Said("sacrificial, face down", PrintChecks.Run(await FaceDown(("bridging", Choice("sacrificial"))), Printer.Default, cancellationToken: Token));
        var bridge = Assert.Single(findings, f => f.Check == PrintCheck.Overhangs);
        Assert.Equal("swarf.print-bridge", bridge.Code);
        Assert.Equal(5.7, bridge.Region!.Figure, 1);
        Assert.Null(bridge.Region.Pierced);
        // The layer is 0.2 mm thick: thin as a wall, but laid flat it prints as one layer, said quietly as that.
        var skin = Assert.Single(findings, f => f.Check == PrintCheck.Walls);
        Assert.Equal("swarf.print-flat-skin", skin.Code);
        Assert.True(skin.Note);
        Assert.Equal(2, findings.Count);
        // Thinner than a layer, it may be left out.
        var thin = PrintChecks.Run(await FaceDown(("bridging", Choice("sacrificial")), ("layer", Mm(0.1))), Printer.Default, cancellationToken: Token);
        Assert.Contains("may leave it out", Assert.Single(thin.Findings, f => f.Code == "swarf.print-flat-skin").Message);
    }

    [Fact]
    public async Task Stepped_layers_are_bridges_within_the_limit_and_nothing_else()
    {
        // The first layer's two pieces, held on the hexagon's two sides that meet, bridged along the slot (5.12 mm at most);
        // the second's, across the slot, 3.5 mm; and the rim round the hole above the square, the hole's own perimeter.
        var findings = Said("stepped, face down", PrintChecks.Run(await FaceDown(("bridging", Choice("stepped"))), Printer.Default, cancellationToken: Token));
        Assert.All(findings, f => Assert.Equal("swarf.print-bridge", f.Code));
        Assert.All(findings, f => Assert.True(f.Region!.Figure <= 5.7 && f.Region.Pierced is null));
        Assert.Equal(2, findings.Count(f => Math.Abs(f.Region!.Figure - 5.12) < 0.05));
        Assert.True(findings.Count >= 4);
    }

    [Fact]
    public async Task From_the_side_printed_as_drawn_the_pockets_ceiling_is_said_as_from_the_face()
    {
        var plain = Said("side, as drawn", PrintChecks.Run(await Worked(Trapped(("entry", Choice("side")), ("slot-length", Mm(20)))), Printer.Default,
                                                           cancellationToken: Token));
        Assert.Equal("swarf.print-bridge-hole", Assert.Single(plain).Code);
        var stepped = Said("side stepped, as drawn", PrintChecks.Run(await Worked(Trapped(("entry", Choice("side")), ("slot-length", Mm(20)), ("bridging", Choice("stepped")))),
                                                                     Printer.Default, cancellationToken: Token));
        Assert.All(stepped, f => Assert.Equal("swarf.print-bridge", f.Code));
        // From the face, printed as drawn, the pocket opens upwards: nothing to say.
        Assert.Empty(Said("face, as drawn", PrintChecks.Run(await Worked(Trapped()), Printer.Default, cancellationToken: Token)));
    }
}
