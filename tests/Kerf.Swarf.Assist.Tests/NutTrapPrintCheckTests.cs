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
        var top = part.Faces().Select((f, i) => (f, i)).Where(x => x.f.TryGetPlane is not null)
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
        // The lines across the flats just inside the hole's sides, where its chord is a nozzle line, are cut into pieces of the
        // hexagon's half height there less half a nozzle line: at x = √(1.7² − 0.2²) = 1.688, √3 (3.291 − 1.688) − 0.2 = 2.58 mm.
        var x = Math.Sqrt(1.7 * 1.7 - 0.04);
        var expected = Math.Sqrt(3) * (5.7 / Math.Sqrt(3) - x) - 0.2;
        Assert.InRange(finding.Region.Pierced!.Value, expected - 0.4, expected + 0.4);
        Assert.Contains("held at one end only", finding.Message);
        // The advice is the trap's own setting, as it has no bridging.
        Assert.Contains("Stepped layers for the Bridging of trap", finding.Message);
    }

    [Fact]
    public async Task Bridging_at_the_other_end_of_the_pocket_is_said_so_and_never_advised_again()
    {
        // A trap from the side with stepped layers, printed with the hole's face down: its layers are over the pocket's
        // other end, so this end is a ceiling with the hole through it.
        var findings = Said("side stepped, hole's face down",
                            PrintChecks.Run(await FaceDown(("entry", Choice("side")), ("slot-length", Mm(20)), ("bridging", Choice("stepped"))), Printer.Default,
                                            cancellationToken: Token));
        var holed = Assert.Single(findings, f => f.Code == "swarf.print-bridge-hole");
        Assert.Contains("the bridging layers are at the other end of the pocket", holed.Message);
        Assert.Contains("print it the other way up", holed.Message);
        Assert.DoesNotContain("Stepped layers for", holed.Message);
    }

    [Fact]
    public async Task A_sacrificial_layer_is_judged_by_the_traps_own_layer_height()
    {
        // The trap's layer is 0.2 mm; a printer whose first layer is 0.3 mm doesn't make it too thin.
        var tall = Printer.Default with { Limits = Printer.Default.Limits with { FirstLayer = 0.3 } };
        var skin = Assert.Single(PrintChecks.Run(await FaceDown(("bridging", Choice("sacrificial"))), tall, cancellationToken: Token).Findings,
                                 f => f.Code == "swarf.print-flat-skin");
        Assert.True(skin.Note);
        Assert.Contains("sacrificial layer of trap", skin.Message);
        Assert.Contains("its Layer height, 0.2 mm", skin.Message);
    }

    // Every nut of the table, from the face with stepped layers, printed with that face on the bed: what the checks say of
    // each, the longest bridge, and, where it is over the limit, that the finding says it is the trap's stepped layers.
    [Fact]
    public async Task Stepped_layers_for_every_nut_measured()
    {
        foreach (var key in new[] { "M2", "M2.5", "M3", "M4", "M5", "M6", "M8", "M10", "M12" })
        {
            var plate = Node.Create("part.box", 1, ("length", Mm(60)), ("width", Mm(60)), ("height", Mm(20))).WithName("plate");
            var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version, ("at", Literals.Vector(0, 0, 20)), ("target", new NodeReference(plate.Id)),
                                   ("kind", Choice("nut")), ("nut", Choice(key)), ("bridging", Choice("stepped"))).WithName("trap");
            var drawn = await Worked(Graph.Of(plate, hole).WithRow(TableKind.Nuts, TableLibrary.Swarf.Row(TableKind.Nuts, key)!));
            var part = PrintFace.Printed(drawn)!.Value.Shape;
            var top = part.Faces().Select((f, i) => (f, i)).Where(x => x.f.TryGetPlane is not null).OrderByDescending(x => x.f.Area).First(x => x.f.NormalAt().Z > 0.999).i;
            var findings = PrintChecks.Run(await Worked(PrintFace.PutOnBed(drawn, part, top).Graph), Printer.Default, cancellationToken: Token).Findings;
            var longest = findings.Where(f => f.Check == PrintCheck.Overhangs).Max(f => f.Region!.Figure);
            output.WriteLine($"{key}: longest bridge {longest:0.00} mm; {string.Join("; ", findings.Select(f => $"{f.Code} {f.Region?.Figure:0.00}"))}");
            Assert.All(findings, f => Assert.Contains(f.Code, new[] { "swarf.print-bridge", "swarf.print-long-bridge", "swarf.print-bridge-hole" }));
            // Up to M6 every line is a short bridge; from M8, what isn't is said as the trap's stepped layers, never left unsaid.
            Assert.All(findings.Where(f => f.Code == "swarf.print-bridge-hole"), f => Assert.Contains($"stepped bridging layers of trap, for an {key} nut", f.Message));
            if (key is "M2" or "M2.5" or "M3" or "M4" or "M5" or "M6")
            {
                Assert.All(findings, f => Assert.Equal("swarf.print-bridge", f.Code));
            }
            Assert.All(findings.Where(f => f.Code == "swarf.print-long-bridge"), f => Assert.Contains($"stepped bridging layers of trap, for an {key} nut", f.Message));
        }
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
        // At the trap's own Layer height of 0.1 mm, but the printer laying 0.2 mm layers: a slicer may leave it out, warned,
        // with how to make them agree.
        var thin = PrintChecks.Run(await FaceDown(("bridging", Choice("sacrificial")), ("layer", Mm(0.1))), Printer.Default, cancellationToken: Token);
        var thinSkin = Assert.Single(thin.Findings, f => f.Code == "swarf.print-flat-skin");
        Assert.False(thinSkin.Note);
        Assert.Contains("may leave it out", thinSkin.Message);
        Assert.Contains("make the trap's Layer height 0.2 mm", thinSkin.Message);
        // Printed the other way up, the layer is the pocket's floor, and bridges the bolt hole under it.
        var upright = PrintChecks.Run(await Worked(Trapped(("bridging", Choice("sacrificial")))), Printer.Default, cancellationToken: Token);
        Assert.Contains("a bridge across the bolt hole", Assert.Single(upright.Findings, f => f.Code == "swarf.print-flat-skin").Message);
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
        // Its ceiling's middle is off the axis, towards the slot; it is still the trap's.
        Assert.Contains("Stepped layers for the Bridging of trap", plain[0].Message);
        var stepped = Said("side stepped, as drawn", PrintChecks.Run(await Worked(Trapped(("entry", Choice("side")), ("slot-length", Mm(20)), ("bridging", Choice("stepped")))),
                                                                     Printer.Default, cancellationToken: Token));
        Assert.All(stepped, f => Assert.Equal("swarf.print-bridge", f.Code));
        // From the face, printed as drawn, the pocket opens upwards: nothing to say.
        Assert.Empty(Said("face, as drawn", PrintChecks.Run(await Worked(Trapped()), Printer.Default, cancellationToken: Token)));
    }

    // ----- The second review (23 November 2026): advice that, followed, clears the finding.

    private async Task<IReadOnlyList<PrintFinding>> Checked(string entry, string bridging, bool faceDown)
    {
        var more = new List<(string, Argument)> { ("entry", Choice(entry)), ("bridging", Choice(bridging)) };
        if (entry == "side")
        {
            more.Add(("slot-length", Mm(20)));
        }

        var s = faceDown ? await FaceDown([.. more]) : await Worked(Trapped([.. more]));
        return Said($"{entry}, {bridging}, {(faceDown ? "hole's face down" : "as drawn")}", PrintChecks.Run(s, Printer.Default, cancellationToken: Token));
    }

    [Theory]
    [InlineData("face", false)]
    [InlineData("face", true)]
    [InlineData("far", false)]
    [InlineData("far", true)]
    [InlineData("side", false)]
    [InlineData("side", true)]
    public async Task Following_a_traps_advice_clears_its_ceiling(string entry, bool faceDown)
    {
        var holed = (await Checked(entry, "none", faceDown)).Where(f => f.Code == "swarf.print-bridge-hole").ToList();
        if (holed.Count == 0)
        {
            return; // the pocket opens upwards this way up: nothing to clear
        }

        var advice = Assert.Single(holed).Message;
        var (bridging, flip) = advice.Contains("print it the other way up and choose Stepped layers", StringComparison.Ordinal) ? ("stepped", true)
            : advice.Contains("choose Stepped layers for the Bridging of trap", StringComparison.Ordinal) ? ("stepped", false)
            : advice.Contains("print it the other way up", StringComparison.Ordinal) ? ("none", true)
            : throw new Xunit.Sdk.XunitException($"no advice for the trap: {advice}");
        // From the side printed with the hole's face down, Bridging lays its layers at the pocket's other end, so choosing
        // it alone would be a dead end: the advice says to turn it over as well.
        Assert.Equal(entry == "side" && faceDown, flip);
        Assert.DoesNotContain(await Checked(entry, bridging, flip ? !faceDown : faceDown), f => f.Code == "swarf.print-bridge-hole");
    }

    [Fact]
    public async Task A_patterned_traps_copies_are_advised_as_any_ceiling_every_time()
    {
        // The Hole records its trap where it made it: a pattern's copies, placed elsewhere, are any ceiling's, and only the
        // trap in its own place is told its own setting, however often it is checked and after whatever else ran.
        for (var pass = 0; pass < 3; pass++)
        {
            await Checked("side", "stepped", true);
            var plate = Node.Create("part.box", 1, ("length", Mm(30)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
            var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version, ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)),
                                   ("kind", Choice("nut"))).WithName("trap");
            var pattern = Node.Create("op.pattern-line", Registry.Default.Find("op.pattern-line")!.Version, ("shape", new NodeReference(hole.Id)),
                                      ("count", new Literal(new NumberValue(3, Dimension.None))), ("spacing", Mm(40)));
            var drawn = await Worked(Graph.Of(plate, hole, pattern).WithRow(TableKind.Nuts, TableLibrary.Swarf.Row(TableKind.Nuts, "M3")!));
            var part = PrintFace.Printed(drawn)!.Value.Shape;
            var top = part.Faces().Select((f, i) => (f, i)).Where(x => x.f.TryGetPlane is not null).OrderByDescending(x => x.f.Area).First(x => x.f.NormalAt().Z > 0.999).i;
            var findings = Said($"pattern, pass {pass}", PrintChecks.Run(await Worked(PrintFace.PutOnBed(drawn, part, top).Graph), Printer.Default, cancellationToken: Token));
            var holed = findings.Where(f => f.Code == "swarf.print-bridge-hole").ToList();
            Assert.Equal(3, holed.Count);
            Assert.Single(holed, f => f.Message.Contains("pocket of trap", StringComparison.Ordinal));
        }
    }
}
