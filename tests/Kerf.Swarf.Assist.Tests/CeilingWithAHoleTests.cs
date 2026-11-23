using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// A ceiling with a hole through it (C29's notes, the nut traps' first review, 23 November 2026): the hole is judged along
/// the lines a slicer lays across the ceiling, by the pieces those lines are cut into either side of it, each held at one
/// end only; and the advice is what anyone can do of any ceiling, never a setting the feature lacks.
/// </summary>
public sealed class CeilingWithAHoleTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node N(string op, params (string, Argument)[] args) => Node.Create(op, Registry.Default.Find(op)!.Version, args);

    private static NodeReference R(Node n) => new(n.Id);

    private static async Task<AppState> Worked(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    // A block standing on the bed, a pocket cut up into it from below to 5 mm (its roof the ceiling), and tools cut down
    // through the roof.
    private static Graph Ceiling(double length, double width, params Node[] through)
    {
        var block = N("part.box", ("length", Mm(length + 10)), ("width", Mm(width + 12)), ("height", Mm(10)));
        var pocket = N("part.box", ("length", Mm(length)), ("width", Mm(width)), ("height", Mm(5)));
        var moved = N("op.move", ("shape", R(pocket)), ("by", Literals.Vector(0, 0, -0.001)));
        var nodes = new List<Node> { block, pocket, moved };
        var last = N("op.cut", ("target", R(block)), ("tool", R(moved)));
        nodes.Add(last);
        foreach (var tool in through)
        {
            nodes.Add(tool);
            last = N("op.cut", ("target", R(last)), ("tool", R(tool)));
            nodes.Add(last);
        }

        return Graph.Of([.. nodes]);
    }

    private static Node Oblong(double length, double width) => N("part.box", ("length", Mm(length)), ("width", Mm(width)), ("height", Mm(30)));

    private static Node Round(double diameter) => N("part.cylinder", ("diameter", Mm(diameter)), ("height", Mm(30)));

    private async Task<PrintFinding> TheCeiling(Graph graph)
    {
        var report = PrintChecks.Run(await Worked(graph), Printer.Default, cancellationToken: Token);
        foreach (var f in report.Findings)
        {
            output.WriteLine($"[{f.Code}] {f.Message}");
        }

        return Assert.Single(report.Findings, f => f.Check == PrintCheck.Overhangs);
    }

    [Theory]
    [InlineData(40, 8)]
    [InlineData(8, 40)]
    public async Task An_oblong_hole_along_a_narrow_ceiling_cuts_every_line_into_pieces_held_at_one_end(double length, double width)
    {
        // An 8 mm ceiling with a hole 3 mm wide running 30 mm along it: every line laid across the 8 mm is cut into two pieces
        // of 2.5 mm, each held at one end only. Either way round.
        var hole = length > width ? Oblong(30, 3) : Oblong(3, 30);
        var finding = await TheCeiling(Ceiling(length, width, hole));
        Assert.Equal("swarf.print-bridge-hole", finding.Code);
        Assert.Equal(8, finding.Region!.Figure, 1);
        Assert.InRange(finding.Region.Pierced!.Value, 2.4, 2.6);
        Assert.Contains("pieces up to 2.5 mm long", finding.Message);
    }

    [Fact]
    public async Task A_round_hole_through_a_narrow_ceiling_is_judged_by_the_pieces_either_side()
    {
        var finding = await TheCeiling(Ceiling(40, 8, Round(3)));
        Assert.Equal("swarf.print-bridge-hole", finding.Code);
        Assert.InRange(finding.Region!.Pierced!.Value, 2.4, 2.6);
        // The advice is anyone's, for any ceiling: no setting this ceiling's maker lacks.
        Assert.Contains("print it the other way up, or support it", finding.Message);
        Assert.DoesNotContain("Bridging", finding.Message);
        Assert.DoesNotContain("stepped", finding.Message);
        // A hole leaving less than two nozzle lines either side is the hole's own perimeter, not bridge lines.
        Assert.Equal("swarf.print-bridge", (await TheCeiling(Ceiling(40, 8, Round(6.6)))).Code);
    }

    [Fact]
    public async Task The_brackets_slot_is_measured_along_the_lines_not_by_its_length()
    {
        // The bracket on its face 1: the plate a ceiling 50 mm across, its 40 × 6 slot through it. The lines run across the
        // 50 mm, and the slot cuts them over 6 mm of it; the pieces beside it are what is held at one end.
        var path = Path.Combine(Root(), "tests", "files", "4", "bracket.swarf");
        var s = await Worked(GraphFile.Read(await File.ReadAllBytesAsync(path, Token)));
        var printed = PrintFace.Printed(s)!.Value.Shape;
        var report = PrintChecks.Run(await Worked(PrintFace.PutOnBed(s, printed, 1).Graph), Printer.Default, cancellationToken: Token);
        var holed = Assert.Single(report.Findings, f => f.Code == "swarf.print-bridge-hole");
        output.WriteLine(holed.Message);
        Assert.DoesNotContain("40 mm", holed.Message);
        Assert.True(holed.Region!.Pierced < 50 - 6 + 0.1, $"pieces of {holed.Region.Pierced} mm");
    }

    private static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Swarf.slnx")))
        {
            root = root.Parent;
        }

        return root!.FullName;
    }

    [Fact]
    public async Task A_counterbore_printed_upside_down_is_told_what_anyone_can_do()
    {
        var plate = N("part.box", ("length", Mm(30)), ("width", Mm(30)), ("height", Mm(10)));
        var hole = N("op.hole", ("at", Literals.Vector(0, 0, 10)), ("target", R(plate)), ("kind", new Literal(new ChoiceValue("counterbored"))),
                     ("size", new Literal(new ChoiceValue("M5"))));
        var graph = Graph.Of(plate, hole).WithRow(TableKind.Screws, TableLibrary.Swarf.Row(TableKind.Screws, "M5")!);
        var drawn = await Worked(graph);
        var part = PrintFace.Printed(drawn)!.Value.Shape;
        var top = part.Faces().Select((f, i) => (f, i)).Where(x => x.f.IsPlanar is not null).OrderByDescending(x => x.f.Area).First(x => x.f.NormalAt().Z > 0.999).i;
        var report = PrintChecks.Run(await Worked(PrintFace.PutOnBed(drawn, part, top).Graph), Printer.Default, cancellationToken: Token);
        var holed = Assert.Single(report.Findings, f => f.Code == "swarf.print-bridge-hole");
        Assert.Contains("print it the other way up, or support it", holed.Message);
        Assert.DoesNotContain("Bridging", holed.Message);
    }

    [Theory]
    [InlineData(0.15, false)]
    [InlineData(0.19, true)]
    [InlineData(0.25, true)]
    public async Task A_flat_skin_is_judged_by_the_printers_layer_height_in_words_that_agree(double thick, bool prints)
    {
        // A fin standing out of a block, laid flat: printed as layers, of the printer's own height (0.2 mm unless given).
        var block = N("part.box", ("length", Mm(10)), ("width", Mm(20)), ("height", Mm(10)));
        var fin = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(thick)));
        var moved = N("op.move", ("shape", R(fin)), ("by", Literals.Vector(12, 0, 5)));
        var joined = N("op.join", ("target", R(block)), ("tool", R(moved)));
        var s = await Worked(Graph.Of(block, fin, moved, joined));
        var skin = Assert.Single(PrintChecks.Run(s, Printer.Default, cancellationToken: Token).Findings, f => f.Code == "swarf.print-flat-skin");
        output.WriteLine(skin.Message);
        Assert.Equal(prints, skin.Note);
        Assert.Contains("0.2 mm, the printer's layer height", skin.Message);
        if (thick < 0.2)
        {
            Assert.DoesNotContain("at least one layer", skin.Message);
        }

        // The first layer's height doesn't decide it: at a 0.3 mm first layer, the same.
        var tall = Printer.Default with { Limits = Printer.Default.Limits with { FirstLayer = 0.3 } };
        Assert.Equal(prints, Assert.Single(PrintChecks.Run(s, tall, cancellationToken: Token).Findings, f => f.Code == "swarf.print-flat-skin").Note);
        // A printer laying 0.3 mm layers: under one, a slicer may leave it out.
        var coarse = Printer.Default with { Limits = Printer.Default.Limits with { Layer = 0.3 } };
        Assert.False(Assert.Single(PrintChecks.Run(s, coarse, cancellationToken: Token).Findings, f => f.Code == "swarf.print-flat-skin").Note);
    }
}
