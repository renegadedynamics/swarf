using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A row's or a ring's copies that overlap each other warn (the owner's ruling, 24 November 2026), as a path's always did
/// (<c>swarf.copies-overlap</c>): naming the copies, how far they overlap along the way they go, and in the Try the least
/// spacing that stands them apart; Meant to overlap, saved in the file, says nothing of it. Touching isn't overlapping.
/// Figures worked by hand.
/// </summary>
public sealed class PatternOverlapTests
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph) => await new Evaluator().Evaluate(graph, Token);

    private static async Task<Value> Last(params Node[] nodes) => (await Run(Linked(nodes)))[nodes[^1].Id];

    private static Literal Meant(bool on) => new(new BooleanValue(on));

    // A row of 10 mm cubes, centred on the origin, along X.
    private static Node Row(Node cube, double count, double spacing, string result = "new", Node? target = null, bool? meant = null, string spacingIs = "between")
    {
        var arguments = new List<(string, Argument)>
        {
            ("shape", Ref(cube)), ("count", Plain(count)), ("spacing", Mm(spacing)), ("spacing-is", Choice(spacingIs)), ("result", Choice(result)),
        };
        if (target is not null)
        {
            arguments.Add(("target", Ref(target)));
        }

        if (meant is { } on)
        {
            arguments.Add((BuiltIn.MeantToOverlapName, Meant(on)));
        }

        return Node("op.pattern-line", [.. arguments]);
    }

    private static Notice Overlap(Value value) => Assert.Single(value.Warnings, w => w.Code == BuiltIn.CopiesOverlap);

    [Fact]
    public async Task Four_10_mm_cubes_5_mm_apart_warn_naming_the_copies_how_far_and_the_least_spacing_that_clears()
    {
        var cube = Box(10, 10, 10);
        var row = await Last(cube, Row(cube, 4, 5));
        // One lump 25 mm long, as before; now said.
        Assert.Equal(2500, Assert.IsType<PartValue>(row).Part.Volume, 6);
        var said = Overlap(row);
        Assert.Equal("The pattern's copies overlap each other: numbers 1 and 2, 2 and 3, 3 and 4 by 5 mm along the Direction (counting the solid itself " +
                     "as number 1), so they are joined where they meet.", said.Message);
        Assert.StartsWith("The least Spacing that stands them apart is 10 mm. If they're meant to overlap, switch on Meant to overlap", said.Try);

        // Two cubes 2 apart as well as 1 apart: each pair with its own depth, the deepest first.
        var tight = Overlap(await Last(cube, Row(cube, 3, 3)));
        Assert.Contains("numbers 1 and 2, 2 and 3 by 7 mm; numbers 1 and 3 by 4 mm along the Direction", tight.Message, StringComparison.Ordinal);

        // A negative Spacing runs back, and its least is negative too; first to last, the whole row's, or a smaller Count.
        Assert.StartsWith("The least Spacing that stands them apart is -10 mm.", Overlap(await Last(cube, Row(cube, 4, -5))).Try);
        Assert.StartsWith("The least Spacing, first to last, that stands them apart is 30 mm; or give a Count of 2 or fewer.",
                          Overlap(await Last(cube, Row(cube, 4, 15, spacingIs: "whole"))).Try);
    }

    [Fact]
    public async Task Joined_cut_or_a_new_solid_the_copies_overlap_and_say_so()
    {
        // As a New solid the copies are joined to each other just the same (one solid where four might have been meant), so
        // it is said in every Result; cut, they cut as one slot.
        var cube = Box(10, 10, 10);
        Overlap(await Last(cube, Row(cube, 4, 5, "new")));
        Overlap(await Last(cube, Row(cube, 4, 5, "join", cube)));
        var plate = Node("op.move", ("shape", Box(100, 20, 4) is var p ? Ref(p) : Up), ("by", Vector(30, 0, 0)));
        var slot = await Last(cube, p, plate, Row(cube, 4, 5, "cut", plate));
        Overlap(slot);
    }

    [Fact]
    public async Task Meant_to_overlap_says_nothing_and_the_copies_are_joined_as_before()
    {
        var cube = Box(10, 10, 10);
        var row = await Last(cube, Row(cube, 4, 5, meant: true));
        Assert.DoesNotContain(row.Warnings, w => w.Code == BuiltIn.CopiesOverlap);
        Assert.Equal(2500, Assert.IsType<PartValue>(row).Part.Volume, 6);
        // Off is the default, and says it.
        Overlap(await Last(cube, Row(cube, 4, 5, meant: false)));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(10 - 1e-7)] // overlapping by less than the model's tolerance is touching
    [InlineData(12)]
    public async Task Copies_that_touch_or_stand_apart_say_nothing(double spacing)
    {
        var cube = Box(10, 10, 10);
        var row = await Last(cube, Row(cube, 4, spacing));
        Assert.DoesNotContain(row.Warnings, w => w.Code == BuiltIn.CopiesOverlap);
    }

    [Fact]
    public async Task A_ring_whose_copies_overlap_says_how_far_round_the_axis_and_how_many_fit()
    {
        // A 4 mm cube centred 10 mm out on X spans 2 × atan(2 / 8) = 28.0725° about Z, seen from its inner corners; sixteen
        // round, 22.5° apart, each overlaps its neighbours, the last the first too, by about 5.57°. Twelve fit round.
        var cube = Box(4, 4, 4);
        var moved = Node("op.move", ("shape", Ref(cube)), ("by", Vector(10, 0, 0)));
        var ring = await Last(cube, moved, Node("op.pattern-circle", ("shape", Ref(moved)), ("count", Plain(16))));
        var said = Overlap(ring);
        Assert.StartsWith("The pattern's copies overlap each other: numbers 1 and 2, 1 and 16, 2 and 3, and 13 more pairs by 5.57", said.Message);
        Assert.Contains("° round the axis (counting the solid itself as number 1)", said.Message, StringComparison.Ordinal);
        // Not said to be the least: about an axis the turn found clears, but a smaller one might too.
        Assert.StartsWith("A turn of 28.0725° between copies stands them apart:", said.Try);
        Assert.Contains("give a Count of 12 or fewer, or move the solid further from the axis.", said.Try, StringComparison.Ordinal);

        // Twelve round, 30° apart, stand clear; a box on the axis can't be stood apart by turning, and says so.
        Assert.DoesNotContain((await Last(cube, moved, Node("op.pattern-circle", ("shape", Ref(moved)), ("count", Plain(12))))).Warnings,
                              w => w.Code == BuiltIn.CopiesOverlap);
        var star = Overlap(await Last(cube, Node("op.pattern-circle", ("shape", Ref(cube)), ("count", Plain(6)))));
        Assert.StartsWith("No turn up to half a turn was found that stands two copies apart as the solid lies: move the solid further from the axis.", star.Try);

        // Over 90° only, five copies 22.5° apart: an Angle from 4 × 28.0725° to a turn short of all the way round would
        // clear, or 360°, or a Count of 4.
        var part = Overlap(await Last(cube, moved, Node("op.pattern-circle", ("shape", Ref(moved)), ("count", Plain(5)), ("angle", Deg(90)))));
        Assert.Contains("give an Angle from 112.29° to 331.9275° (or 360°, all the way round)", part.Try, StringComparison.Ordinal);
        Assert.Contains("a Count of 4 or fewer", part.Try, StringComparison.Ordinal);
        Assert.DoesNotContain("1 and 5", part.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Along_a_path_the_switch_says_nothing_too()
    {
        var line = Sketch("line a (0, 0) (40, 0)\nfix a");
        var cube = Box(10, 10, 10);
        Node Along(bool on) => Node("op.pattern-path", ("shape", Ref(cube)), ("path", Ref(line)), ("count", Plain(4)), ("spacing-is", Choice("between")),
            ("spacing", Mm(5)), (BuiltIn.MeantToOverlapName, Meant(on)));
        Overlap(await Last(line, cube, Along(false)));
        Assert.DoesNotContain((await Last(line, cube, Along(true))).Warnings, w => w.Code == BuiltIn.CopiesOverlap);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_exported_code_warns_as_the_node_does_unless_they_are_meant_to_overlap(bool meant)
    {
        var cube = Box(10, 10, 10);
        var small = Box(4, 4, 4);
        var moved = Node("op.move", ("shape", Ref(small)), ("by", Vector(10, 0, 0)));
        foreach (var graph in new[]
                 {
                     Linked(cube, Row(cube, 4, 5, meant: meant)),
                     Linked(small, moved, Node("op.pattern-circle", ("shape", Ref(moved)), ("count", Plain(16)), (BuiltIn.MeantToOverlapName, Meant(meant)))),
                 })
        {
            var results = await Run(graph);
            Assert.Equal(!meant, ExportSweep.Warned(results).Contains(BuiltIn.CopiesOverlap));
            var kept = new List<IReadOnlyList<string>>();
            var built = ExportSweep.Build([CSharpExport.Export(graph)], kept);
            Assert.IsAssignableFrom<Kerf.Modeling.Part>(built[0]);
            Assert.Equal(!meant, kept[0].Contains(BuiltIn.CopiesOverlap));
        }
    }

    [Fact]
    public async Task Meant_to_overlap_is_saved_in_the_file_and_read_back()
    {
        var cube = Box(10, 10, 10);
        var graph = Linked(cube, Row(cube, 4, 5, meant: true));
        var text = GraphFile.Write(graph);
        Assert.Contains("\"overlap\": {", text, StringComparison.Ordinal);
        var read = GraphFile.Read(text);
        var row = read.Nodes[read.Nodes.Count - 1];
        Assert.Equal(Meant(true), row.Arguments[BuiltIn.MeantToOverlapName]);
        Assert.DoesNotContain((await Run(read))[row.Id].Warnings, w => w.Code == BuiltIn.CopiesOverlap);

        // Off, as a new node has it, the file says nothing of it: a pattern written before the switch reads as off.
        var plain = GraphFile.Write(Linked(cube, Row(cube, 4, 5)));
        Assert.DoesNotContain("\"overlap\"", plain, StringComparison.Ordinal);
    }

    // A 4 mm cube 10 mm out on X, as the ring above: two copies clear at a turn of 28.0725° (2 × atan(2 / 8)).
    private static async Task<Notice?> Ring(double count, double angle)
    {
        var cube = Box(4, 4, 4);
        var moved = Node("op.move", ("shape", Ref(cube)), ("by", Vector(10, 0, 0)));
        var ring = await Last(cube, moved, Node("op.pattern-circle", ("shape", Ref(moved)), ("count", Plain(count)), ("angle", Deg(angle))));
        return ring.Warnings.SingleOrDefault(w => w.Code == BuiltIn.CopiesOverlap);
    }

    private static double Number(string figure) => double.Parse(figure, System.Globalization.CultureInfo.InvariantCulture);

    // Every Count and Angle a ring's Try gives, as the maker would type them: each end of an Angle's range, 360° where
    // offered, a Count with the Angle it goes with (the Angle given, unless one is named), and one fewer too.
    private static List<(double Count, double Angle)> Advised(string said, double count, double angle)
    {
        var typed = new List<(double, double)>();
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(said, @"a Count of (\d+) or fewer( with an Angle of (-?[\d.]+)°)?"))
        {
            var with = m.Groups[3].Success ? Number(m.Groups[3].Value) : angle;
            typed.Add((Number(m.Groups[1].Value), with));
            typed.Add((Number(m.Groups[1].Value) - 1, with));
        }

        var angles = System.Text.RegularExpressions.Regex.Replace(said, @"a Count of \d+ or fewer with an Angle of -?[\d.]+°", "");
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(angles, @"an Angle from (-?[\d.]+)° to (-?[\d.]+)°"))
        {
            typed.Add((count, Number(m.Groups[1].Value)));
            typed.Add((count, Number(m.Groups[2].Value)));
        }

        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(angles, @"(?:an Angle of|\(or) (-?[\d.]+)°"))
        {
            typed.Add((count, Number(m.Groups[1].Value)));
        }

        return typed;
    }

    [Theory]
    // The review's: thirteen over 300°, where no Angle fits thirteen (12 × 28.07° is past 360° − 28.07°), so a Count is
    // given; and the Angles it once gave, 336.9° on, where only the last copy, come back round, meets the first.
    [InlineData(13, 300)]
    [InlineData(13, 336.9)]
    [InlineData(13, 337)]
    [InlineData(13, 359)]
    [InlineData(13, 360)]
    // Twelve over 350°: only the first and last meet, 10° apart the other way; Angles from 308.8° to 331.93° fit, or 360°.
    [InlineData(12, 350)]
    [InlineData(12, 345)]
    [InlineData(12, 359)]
    [InlineData(11, 350)]
    [InlineData(2, 350)]
    [InlineData(5, 90)]
    [InlineData(5, -90)]
    [InlineData(5, 350)]
    [InlineData(16, 360)]
    public async Task Every_Count_and_Angle_a_rings_Try_gives_stands_the_copies_apart_when_typed_back(double count, double angle)
    {
        var said = Assert.IsType<Notice>(await Ring(count, angle));
        Assert.DoesNotContain("No turn", said.Try, StringComparison.Ordinal);
        Assert.DoesNotContain("least", said.Try, StringComparison.Ordinal);
        var typed = Advised(said.Try!, count, angle);
        Assert.NotEmpty(typed);
        foreach (var (n, a) in typed.Distinct())
        {
            // No Angle outside (n − 1) × 28.0725° to 360° − 28.0725°, but 360° itself.
            Assert.True(Math.Abs(a) >= 360 || Math.Abs(a) <= 331.9275 && Math.Abs(a) >= (n - 1) * 28.0725 - 1e-9, $"{said.Try} gives {n} over {a}°");
            Assert.True(await Ring(n, a) is null, $"{said.Try}: {n} over {a}° still overlap: {(await Ring(n, a))?.Message}");
        }
    }

    [Fact]
    public async Task A_part_ring_whose_last_copy_comes_back_round_onto_the_first_says_so_and_how_far()
    {
        // Twelve over 350°, 31.8° apart: neighbours clear, but the last copy is 10° short of the first, the other way round.
        var twelve = Assert.IsType<Notice>(await Ring(12, 350));
        Assert.StartsWith("The pattern's copies overlap each other: numbers 1 and 12 by 18.0725° round the axis", twelve.Message);
        Assert.StartsWith("Only the first copy and the last overlap, the other way round, where they are 10° apart. A turn of 28.0725° between " +
                          "copies stands them apart: give an Angle from 308.7975° to 331.9275° (or 360°, all the way round), or move the solid " +
                          "further from the axis.", twelve.Try);

        // Thirteen over 336.9°, the Angle once advised: 23.1° apart the other way, by 4.97°; no Angle fits thirteen, so
        // the Count that fits all the way round.
        var thirteen = Assert.IsType<Notice>(await Ring(13, 336.9));
        Assert.StartsWith("The pattern's copies overlap each other: numbers 1 and 13 by 4.9725° round the axis", thirteen.Message);
        Assert.StartsWith("Only the first copy and the last overlap, the other way round, where they are 23.1° apart. A turn of 28.0725° between " +
                          "copies stands them apart: give a Count of 12 or fewer with an Angle of 360°, or move the solid further from the axis.",
                          thirteen.Try);

        // Thirteen over 300°: neighbours overlap, and no Angle fits; only the Count.
        Assert.StartsWith("A turn of 28.0725° between copies stands them apart: give a Count of 11 or fewer, or move the solid further from the axis.",
                          Assert.IsType<Notice>(await Ring(13, 300)).Try);
    }

    // Three 1 mm pegs, at 0, at 6, and at 8 but 5 mm off in Y, joined as one solid of three: a copy clears its neighbour
    // once 1 mm on, but meets the one five or six steps further at 5 to 7 mm; 9 mm long along X.
    private static async Task<Notice?> Pegs(double count, double spacing)
    {
        var a = Box(1, 1, 1);
        var b = Box(1, 1, 1);
        var c = Box(1, 1, 1);
        var bm = Node("op.move", ("shape", Ref(b)), ("by", Vector(6, 0, 0)));
        var cm = Node("op.move", ("shape", Ref(c)), ("by", Vector(8, 5, 0)));
        var two = Node("op.join", ("target", Ref(a)), ("tool", Ref(bm)));
        var three = Node("op.join", ("target", Ref(two)), ("tool", Ref(cm)));
        var row = await Last(a, b, c, bm, cm, two, three, Row(three, count, spacing));
        return row.Warnings.SingleOrDefault(w => w.Code == BuiltIn.CopiesOverlap);
    }

    [Fact]
    public async Task A_step_that_clears_neighbours_but_not_copies_further_on_is_not_given_as_the_least()
    {
        // Three pegs: the least step for neighbours, 1 mm, holds for three copies (checked: one and two steps apart), so is
        // given as the least, and clears when typed back.
        var three = Assert.IsType<Notice>(await Pegs(3, 0.5));
        var least = System.Text.RegularExpressions.Regex.Match(three.Try!, @"^The least Spacing that stands them apart is ([\d.]+) mm\.");
        Assert.True(least.Success, three.Try);
        Assert.True(Number(least.Groups[1].Value) is >= 1 and <= 1.001, three.Try);
        Assert.Null(await Pegs(3, Number(least.Groups[1].Value)));

        // Twelve: at 1.001 mm the first and the seventh meet, so not the least nor any figure that fails; the solid's length,
        // which always clears, said as a bound, and no depth, as it would measure nothing.
        var twelve = Assert.IsType<Notice>(await Pegs(12, 0.5));
        Assert.StartsWith("A Spacing of 9 mm or more stands them apart, as the solid is 9 mm long along the Direction.", twelve.Try);
        Assert.DoesNotContain(" by ", twelve.Message, StringComparison.Ordinal);
        Assert.Null(await Pegs(12, 9));
    }

    [Fact]
    public async Task A_ring_of_a_solid_whose_pieces_lie_far_apart_gives_no_Count_its_copies_would_still_overlap_at()
    {
        // Two 2 mm blobs 150° apart round Z, forty round, 9° apart: the turn that clears neighbours, about 12.68°, would fit
        // 28 round, but there the first meets the twelfth and thirteenth, 150° on. Its box holds the axis, so no bound is
        // known either: no figure is given.
        var blob = Box(2, 2, 2);
        var moved = Node("op.move", ("shape", Ref(blob)), ("by", Vector(10, 0, 0)));
        var turned = Node("op.rotate", ("shape", Ref(moved)), ("angle", Deg(150)));
        var both = Node("op.join", ("target", Ref(moved)), ("tool", Ref(turned)));
        var ring = await Last(blob, moved, turned, both, Node("op.pattern-circle", ("shape", Ref(both)), ("count", Plain(40))));
        var said = Overlap(ring);
        Assert.StartsWith("The copies meet copies other than their neighbours, so no turn is given as one that stands them all apart", said.Try);
        Assert.DoesNotContain("28", said.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Past_the_deepest_two_depths_the_rest_of_the_pairs_are_counted()
    {
        // A bar 8 mm across, 10 mm out, spans 47.92° about Z: 24 round, 15° apart, overlaps one, two and three steps on, by
        // 32.92°, 17.92° and 2.92°. The two deepest are said pair by pair, the third counted.
        var bar = Box(2, 8, 2);
        var moved = Node("op.move", ("shape", Ref(bar)), ("by", Vector(10, 0, 0)));
        var said = Overlap(await Last(bar, moved, Node("op.pattern-circle", ("shape", Ref(moved)), ("count", Plain(24)))));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(said.Message, "numbers ").Count);
        Assert.Contains("by 17.92", said.Message, StringComparison.Ordinal);
        Assert.Contains("; and 24 more pairs by less round the axis (counting the solid itself as number 1)", said.Message, StringComparison.Ordinal);
    }
}
