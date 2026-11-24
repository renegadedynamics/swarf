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
        Assert.StartsWith("The least turn between copies that stands them apart is 28.07", said.Try);
        Assert.Contains("give a Count of 12 or fewer, or move the solid further from the axis.", said.Try, StringComparison.Ordinal);

        // Twelve round, 30° apart, stand clear; a box on the axis can't be stood apart by turning, and says so.
        Assert.DoesNotContain((await Last(cube, moved, Node("op.pattern-circle", ("shape", Ref(moved)), ("count", Plain(12))))).Warnings,
                              w => w.Code == BuiltIn.CopiesOverlap);
        var star = Overlap(await Last(cube, Node("op.pattern-circle", ("shape", Ref(cube)), ("count", Plain(6)))));
        Assert.StartsWith("No turn about the axis stands them apart as the solid lies: move the solid further from the axis", star.Try);

        // Over 90° only, five copies 22.5° apart: an Angle of 4 × 28.07° would clear, or a Count of 4.
        var part = Overlap(await Last(cube, moved, Node("op.pattern-circle", ("shape", Ref(moved)), ("count", Plain(5)), ("angle", Deg(90)))));
        Assert.Contains("give an Angle of 112.2", part.Try, StringComparison.Ordinal);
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
}
