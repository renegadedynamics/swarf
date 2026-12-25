using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.Agreed;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A Shell's outside corners, and a Thicken to one side (step 3 of docs/kerf-features.md): volumes by hand, in the graph and
/// in the C# it exports, the defaults as they always were, and what can't be done said.
/// </summary>
public sealed class ShapingOptionsTests
{
    private static Node Shell(Node box, string side, string? corners)
    {
        var node = Node("op.shell", ("openings", TopOf("select.faces", Ref(box))), ("thickness", Mm(2)), ("side", Choice(side)));
        return corners is null ? node : node.WithArgument("corners", Choice(corners));
    }

    [Fact]
    public async Task Sharp_corners_make_a_box_round_a_box()
    {
        // Walls 2 mm round a 40 × 30 × 20 box and under it, their edges square: a 44 × 34 × 22 box, less the box.
        var box = Box(40, 30, 20);
        var sharp = PartOf(await Last(box, Shell(box, "outside", "sharp")));
        Assert.Equal(44 * 34 * 22 - 40 * 30 * 20, sharp.Volume, 6);

        // Rounded is what it always was, and is what a node without the choice means.
        var (rounded, plain) = (PartOf(await Last(box, Shell(box, "outside", "rounded"))), PartOf(await Last(box, Shell(box, "outside", null))));
        Assert.Equal(plain.Volume, rounded.Volume);
        Assert.True(rounded.Volume < sharp.Volume - 1);
    }

    [Fact]
    public async Task Inside_a_boxs_corners_are_sharp_either_way()
    {
        var box = Box(40, 30, 20);
        foreach (var corners in new[] { "sharp", "rounded" })
        {
            Assert.Equal(40 * 30 * 20 - 36 * 26 * 18, PartOf(await Last(box, Shell(box, "inside", corners))).Volume, 6);
        }
    }

    [Fact]
    public void A_shell_with_rounded_corners_is_written_as_it_was()
    {
        var box = Box(40, 30, 20);
        // The call names no join; Swarf's own checks of a shell, written beside it, do.
        Assert.DoesNotContain("Join = JoinKind.Intersection", CSharpExport.Export(Linked(box, Shell(box, "outside", null))), StringComparison.Ordinal);
    }

    private static Node Thicken(Node box, string faces, double thickness, string towards, string direction = BuiltIn.OneSide) =>
        Node("op.thicken", ("faces", Select("select.faces", Ref(box), faces)), ("thickness", Mm(thickness)), ("direction", Choice(direction)),
            ("towards", AxisOf(towards)), ("result", Choice("new")));

    [Fact]
    public async Task Faces_that_face_apart_thicken_the_same_way()
    {
        // A 20 × 20 × 10 box's top and bottom, 2 mm each: out, one goes up and the other down; to one side, both up.
        var box = Box(20, 20, 10);
        const string both = ".Near(0, 0, 0, 2)";
        var up = PartOf(await Last(box, Thicken(box, both, 2, "Z")));
        Assert.Equal(1600, up.Volume, 6);
        Assert.Equal((-5, 7), (Math.Round(up.Shape.Bounds().Value.Minimum.Z, 9), Math.Round(up.Shape.Bounds().Value.Maximum.Z, 9)));
        var down = PartOf(await Last(box, Thicken(box, both, 2, "Z", BuiltIn.OtherSide)));
        Assert.Equal((-7, 5), (Math.Round(down.Shape.Bounds().Value.Minimum.Z, 9), Math.Round(down.Shape.Bounds().Value.Maximum.Z, 9)));
        var outwards = PartOf(await Last(box, Thicken(box, both, 2, "Z", "out")));
        Assert.Equal((-7, 7), (Math.Round(outwards.Shape.Bounds().Value.Minimum.Z, 9), Math.Round(outwards.Shape.Bounds().Value.Maximum.Z, 9)));
    }

    [Fact]
    public async Task A_face_with_no_one_side_that_way_is_refused()
    {
        var box = Box(20, 20, 10);
        var along = ErrorOf(await Last(box, Thicken(box, ".Near(10, 0, 0)", 2, "Z")));
        Assert.Equal("swarf.thicken-no-side", along.Code);
        // A cylinder's whole side faces every way round.
        var cylinder = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(10)));
        Assert.Equal("swarf.thicken-no-side", ErrorOf(await Last(cylinder, Thicken(cylinder, ".Where(GeomType.Cylinder)", 2, "X"))).Code);
    }

    [Theory]
    // Part of a cylinder's side, from X round: half of it faces its middle's way all over, and more than half turns away.
    [InlineData(120, true)]
    [InlineData(180, true)]
    [InlineData(200, false)]
    [InlineData(340, false)]
    [InlineData(355, false)]
    public async Task A_round_face_has_one_side_while_no_part_of_it_faces_away(double angle, bool made)
    {
        var part = Node("part.cylinder", ("diameter", Mm(20)), ("height", Mm(10)), ("angle", Deg(angle)));
        var turned = Node("op.rotate", ("shape", Ref(part)), ("axis", AxisOf("Z")), ("angle", Deg(-angle / 2)));
        var value = await Last(part, turned, Thicken(turned, ".Where(GeomType.Cylinder)", 2, "X"));
        if (made)
        {
            Assert.Equal(Math.PI * 44 * 10 * angle / 360, PartOf(value).Volume, 5);
        }
        else
        {
            Assert.Equal("swarf.thicken-no-side", ErrorOf(value).Code);
        }
    }

    [Theory]
    [InlineData(0.001, false)]
    [InlineData(0.9, false)]
    [InlineData(1.1, true)]
    public async Task A_flat_face_within_a_degree_of_square_to_it_has_no_side_that_way(double lean, bool made)
    {
        var box = Box(20, 20, 10);
        var leaning = Node("op.rotate", ("shape", Ref(box)), ("axis", AxisOf("Y")), ("angle", Deg(lean)));
        var value = await Last(box, leaning, Thicken(leaning, ".GroupBy(Axis.X).Last()", 2, "Z"));
        Assert.Equal(made ? null : "swarf.thicken-no-side", (value as ErrorValue)?.Code);
    }

    [Fact]
    public async Task Thickened_to_one_side_it_joins_and_cuts()
    {
        var box = Box(20, 20, 10);
        var joined = Thicken(box, ".GroupBy(Axis.Z).First()", 3, "Z").WithArgument("result", Choice("cut")).WithArgument("target", Ref(box));
        Assert.Equal(20 * 20 * 7, PartOf(await Last(box, joined)).Volume, 6);
    }

    [Fact]
    public async Task In_an_L_the_insides_crook_is_sharp_only_where_asked()
    {
        // A 40 × 40 × 20 box less a 20 × 20 corner, walls inside: at the crook the wall turns outwards, an arc or a corner.
        // Rounded, the wall keeps π · 2² / 4 of the 2 × 2 square there, 18 mm deep; sharp, all of it.
        var (blank, tool) = (Box(40, 40, 20), Box(20, 20, 20));
        var moved = Node("op.move", ("shape", Ref(tool)), ("by", Vector(10, 10, 0)));
        var ell = Node("op.cut", ("target", Ref(blank)), ("tool", Ref(moved)));
        var sharp = PartOf(await Last(blank, tool, moved, ell, Shell(ell, "inside", "sharp"))).Volume;
        var rounded = PartOf(await Last(blank, tool, moved, ell, Shell(ell, "inside", "rounded"))).Volume;
        Assert.Equal((4 - Math.PI) * 18, sharp - rounded, 5);
    }
}
