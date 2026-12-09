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
    private static Graph Ceiling(double length, double width, params Node[] through) => Ceiling(length, width, [], through);

    // The same, with nodes the tools are made from (not cut themselves) put in first.
    private static Graph Ceiling(double length, double width, IEnumerable<Node> helpers, params Node[] through)
    {
        var block = N("part.box", ("length", Mm(length + 10)), ("width", Mm(width + 12)), ("height", Mm(10)));
        var pocket = N("part.box", ("length", Mm(length)), ("width", Mm(width)), ("height", Mm(5)));
        var moved = N("op.move", ("shape", R(pocket)), ("by", Literals.Vector(0, 0, -0.001)));
        var nodes = new List<Node> { block, pocket, moved };
        nodes.AddRange(helpers);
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

    // ----- The judge's rule, worked from the geometry (the second review, 23 November 2026). Lines are laid across a
    // ceiling W wide, along Y, at every X across the hole; on each, the hole cuts it only where its chord is at least a
    // nozzle line (0.4 mm), a narrower chord being bridged over; a piece then counts where its cut end lies more than two
    // nozzle lines (0.8 mm) from a held edge, which would hold it by the lines laid along that edge. The figure is the
    // longest such piece.
    private const double Nozzle = 0.4, Wall = 0.8;

    // The longest counting piece across a straight ceiling W wide (walls at y = ±W/2), the hole's chords at each x given.
    private static double Longest(double width, double from, double to, Func<double, (double Lo, double Hi)?> hole)
    {
        var longest = 0.0;
        for (var x = from; x <= to; x += 0.001)
        {
            if (hole(x) is not var (lo, hi) || hi - lo < Nozzle)
            {
                continue;
            }

            foreach (var (piece, end) in new[] { (lo + width / 2, lo), (width / 2 - hi, hi) })
            {
                if (piece > 0 && width / 2 - Math.Abs(end) > Wall)
                {
                    longest = Math.Max(longest, piece);
                }
            }
        }

        return longest;
    }

    private static (double, double)? Disc(double x, double d) => Math.Abs(x) < d / 2 ? (-Math.Sqrt(d * d / 4 - x * x), Math.Sqrt(d * d / 4 - x * x)) : null;

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(6.6)]
    [InlineData(7)]
    public async Task A_round_hole_through_a_narrow_ceiling_is_judged_on_every_line_across_it(double diameter)
    {
        // Near its sides a round hole cuts the lines across the 8 mm into pieces of nearly (8 − 0.4) / 2, whatever its size:
        // the middle line's rim is the shortest piece, not the longest (Ø6.6 and Ø7 were passed by the middle line).
        var expected = Longest(8, -diameter / 2, diameter / 2, x => Disc(x, diameter));
        var finding = await TheCeiling(Ceiling(40, 8, Round(diameter)));
        Assert.Equal("swarf.print-bridge-hole", finding.Code);
        Assert.InRange(finding.Region!.Pierced!.Value, expected - Nozzle, expected + Nozzle);
        // The advice is anyone's, for any ceiling: no setting this ceiling's maker lacks.
        Assert.Contains("print it the other way up, or support it", finding.Message);
        Assert.DoesNotContain("Bridging", finding.Message);
        Assert.DoesNotContain("stepped", finding.Message);
    }

    [Fact]
    public async Task A_hole_narrower_than_a_nozzle_line_is_bridged_over()
    {
        Assert.Equal("swarf.print-bridge", (await TheCeiling(Ceiling(40, 8, Round(0.3)))).Code);
    }

    [Theory]
    [InlineData(0.0, 3.5)]
    [InlineData(3.0, 6.5)]
    public async Task A_square_hole_with_an_arm_is_cut_by_the_arm(double armY, double pieces)
    {
        // A 7 × 7 square (its rim 0.5 mm, quiet) and an arm 1 mm wide from x 3.5 to 6.5: in the middle (a T), the arm cuts
        // each line into pieces of 3.5 mm; at the square's corner (an L), into 6.5 mm and 0.5 mm.
        var armBox = Oblong(3, 1);
        var arm = N("op.move", ("shape", R(armBox)), ("by", Literals.Vector(5, armY, 0)));
        var expected = Longest(8, 3.5, 6.5, _ => (armY - 0.5, armY + 0.5));
        Assert.Equal(pieces, expected, 2);
        var finding = await TheCeiling(Ceiling(40, 8, [armBox], Oblong(7, 7), arm));
        Assert.Equal("swarf.print-bridge-hole", finding.Code);
        Assert.InRange(finding.Region!.Pierced!.Value, expected - Nozzle, expected + Nozzle);
    }

    [Fact]
    public async Task An_oblong_hole_at_45_degrees_is_judged_on_every_line()
    {
        // A 6 × 3 oblong turned 45° in an 8 mm ceiling: its chord along each line worked from its four sides.
        var (c, s) = (Math.Cos(Math.PI / 4), Math.Sin(Math.PI / 4));
        (double, double)? Chord(double x)
        {
            // Points (x, y) with |x c + y s| ≤ 3 and |−x s + y c| ≤ 1.5.
            var (lo, hi) = (double.MinValue, double.MaxValue);
            foreach (var (a, b, half) in new[] { (c, s, 3.0), (-s, c, 1.5) })
            {
                var (y1, y2) = ((-half - a * x) / b, (half - a * x) / b);
                (lo, hi) = (Math.Max(lo, Math.Min(y1, y2)), Math.Min(hi, Math.Max(y1, y2)));
            }

            return hi > lo ? (lo, hi) : null;
        }

        var expected = Longest(8, -4, 4, Chord);
        var oblong = Oblong(6, 3);
        var turned = N("op.rotate", ("shape", R(oblong)), ("axis", new Literal(AxisValue.Named("Z")!)), ("angle", new Literal(new NumberValue(45, Dimension.Angle))));
        var finding = await TheCeiling(Ceiling(40, 8, [oblong], turned));
        Assert.Equal("swarf.print-bridge-hole", finding.Code);
        Assert.InRange(finding.Region!.Pierced!.Value, expected - Nozzle, expected + Nozzle);
    }

    [Fact]
    public async Task A_ring_ceiling_is_judged_out_to_its_rim()
    {
        // A Ø20 pocket from below with a Ø14 hole up through its roof: near the hole's sides the lines run from the rim to the
        // hole, √(100 − x²) − √(49 − x²) long, longest where the hole's chord is a nozzle line: about 6.9 mm.
        var x = Math.Sqrt(49 - Nozzle * Nozzle / 4);
        var expected = Math.Sqrt(100 - x * x) - Nozzle / 2;
        var block = N("part.box", ("length", Mm(60)), ("width", Mm(60)), ("height", Mm(10)));
        var pocket = N("part.cylinder", ("diameter", Mm(20)), ("height", Mm(5)));
        var moved = N("op.move", ("shape", R(pocket)), ("by", Literals.Vector(0, 0, -0.001)));
        var cut = N("op.cut", ("target", R(block)), ("tool", R(moved)));
        var hole = Round(14);
        var through = N("op.cut", ("target", R(cut)), ("tool", R(hole)));
        var finding = await TheCeiling(Graph.Of(block, pocket, moved, cut, hole, through));
        Assert.Equal("swarf.print-bridge-hole", finding.Code);
        Assert.InRange(finding.Region!.Pierced!.Value, expected - Nozzle, expected + Nozzle);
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
        var top = part.Faces().Select((f, i) => (f, i)).Where(x => x.f.TryGetPlane is not null).OrderByDescending(x => x.f.Area).First(x => x.f.NormalAt().Z > 0.999).i;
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
