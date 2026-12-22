using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Loft (owner's order, 16 November 2026): a solid through sketches placed one above another, checked against
/// volumes worked by hand, the loud cases, and the export.</summary>
public sealed class LoftTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    // A sketch placed on XY at a height: an item of the sections list.
    private static Node At(Node sketch, double height) =>
        Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneOf("XY", height)));

    private static Node Sections(params Node[] items) => Node("value.list").WithBlocks(Block.Of("items", items));

    private static Node LoftNode(bool straight = false) => LoftOf(("between", Choice(straight ? "straight" : "smooth")));

    private static Node LoftOf(params (string, Argument)[] given) => Node("op.loft", [("sections", Up), .. given]);

    [Fact]
    public async Task A_square_to_a_smaller_square_is_a_frustum()
    {
        var big = Rect(20, 20);
        var small = Rect(10, 10);
        var part = PartOf(await Last(big, small, Sections(At(big, 0), At(small, 10)), LoftNode()));
        // A square frustum: h/3 (A₁ + A₂ + √(A₁A₂)).
        Assert.Equal(10.0 / 3 * (400 + 100 + 200), part.Volume, 6);
    }

    [Fact]
    public async Task Through_three_circles_straight_is_two_cone_frusta_and_smooth_is_not()
    {
        var wide = Disc(10);
        var narrow = Disc(5);
        Node[] Nodes(bool straight) => [wide, narrow, Sections(At(wide, 0), At(narrow, 10), At(wide, 20)), LoftNode(straight)];
        var straight = PartOf(await Last(Nodes(true)));
        Assert.Equal(2 * Math.PI * 10 / 3 * (100 + 50 + 25), straight.Volume, 6);
        var smooth = PartOf(await Last(Nodes(false)));
        Assert.NotEqual(straight.Volume, smooth.Volume, 3); // curved through the waist, not straight
        Assert.True(smooth.IsValid);
    }

    [Fact]
    public async Task Fewer_than_two_sections_or_a_solid_among_them_is_an_error()
    {
        var circle = Disc(5);
        Assert.Contains("at least two sections", Assert.IsType<ErrorValue>(await Last(circle, Sections(At(circle, 0)), LoftNode())).Message);
        var box = Box(4, 4, 4);
        var mixed = await Last(circle, box, Sections(At(circle, 0), Node("op.move", ("shape", Ref(box)), ("by", Vector(0, 0, 10)))), LoftNode());
        Assert.Contains("Sections must all be sketches, or a point first or last; item 1 is solid", Assert.IsType<ErrorValue>(mixed).Message);
    }

    [Fact]
    public async Task Sections_with_different_numbers_of_holes_are_refused_saying_so()
    {
        var square = Rect(20, 20);
        var hole = Disc(3);
        var holed = Node("op.cut", ("target", Ref(square)), ("tool", Ref(hole)));
        var value = await Last(square, hole, holed, Sections(At(holed, 0), At(square, 10)), LoftNode());
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Equal("The sections have different numbers of holes (a point has none), and a loft carries each hole through every section.", error.Message);
        Assert.NotNull(error.Try);
        Assert.NotNull(error.Detail); // Kerf's words, kept under the message
    }

    [Fact]
    public async Task Sections_on_one_plane_are_refused_saying_so()
    {
        // Two circles both on XY. Kerf 0.10.0-offline.6 refused the loft as enclosing nothing (construction.no-volume),
        // which the guide's loft page names; Kerf 0.12 finds it sooner, the second section lying edge on to the loft's way
        // (modeling.loft-section-edge-on). From Kerf 0.12.0 its value and words agree (its decision 3378, Swarf's request
        // 74): the first section, edge on to the way to the second.
        var wide = Disc(10);
        var narrow = Disc(5);
        var error = Assert.IsType<ErrorValue>(await Last(wide, narrow, Sections(At(wide, 0), At(narrow, 0)), LoftNode()));
        Assert.Equal("Section 1 lies edge on to the way the loft goes there, so the loft can't pass through it: it shares a plane with its neighbour, or is turned along the loft.", error.Message);
        Assert.Contains("on a plane of their own", error.Try, StringComparison.Ordinal);
        Assert.NotNull(error.Detail);
    }

    [Fact]
    public async Task It_exports_as_Kerfs_Loft_and_gives_the_graphs_result()
    {
        var big = Rect(20, 20);
        var small = Disc(5);
        var graph = Linked(big, small, Sections(At(big, 0), At(small, 15)), LoftNode());
        var expected = PartOf((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
        var code = CSharpExport.Export(graph);
        Assert.Contains("Loft(", code);
        Assert.Equal(expected.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 9);
    }

    [Fact]
    public async Task A_loft_that_bulges_past_its_sections_says_so_as_a_share_of_their_size()
    {
        // Two like discs and then a small one, close above: smooth swings past the first two.
        Node[] Nodes(bool straight)
        {
            var (wide, narrow) = (Disc(10), Disc(3));
            return [wide, narrow, Sections(At(wide, 0), At(wide, 20), At(narrow, 24)), LoftNode(straight)];
        }

        var smooth = await Last(Nodes(false));
        Assert.True(PartOf(smooth).Bounds().Value.Maximum.X > 10.5);
        var notice = Assert.Single(smooth.Warnings, w => w.Code == "modeling.loft-overshoot");
        Assert.False(notice.Unexplained);
        // Kerf's figure is a share of the largest section's size, so never millimetres.
        Assert.Matches(@"^The loft strays past its sections between them, by [\d.]+% of the largest section's size: ", notice.Message);
        Assert.Contains("choose Don't bulge between sections, or Straight", notice.Try, StringComparison.Ordinal);

        Assert.DoesNotContain((await Last(Nodes(true))).Warnings, w => w.Code == "modeling.loft-overshoot");
    }
}
