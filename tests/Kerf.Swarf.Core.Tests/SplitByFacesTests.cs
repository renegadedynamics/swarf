using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.Agreed;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A Split along faces (step 1 of docs/kerf-features.md): a curved face, and several joined, cut where they are, the top
/// the side they face; one flat face is its whole plane, as it always was; and each way it can't be done, said. Volumes by
/// hand, in the graph and in the C# it exports.
/// </summary>
public sealed class SplitByFacesTests
{
    // A 40 × 40 × 20 box, its middle on the origin.
    private static Node Block() => Box(40, 40, 20).Named("block");

    // A cylinder of radius 60 lying along Y, its axis 60 below the origin, so its side rises through the block and is
    // highest, z = 0, over x = 0.
    private static Node[] Drum(double length = 100, double up = -60)
    {
        var upright = Node("part.cylinder", ("diameter", Mm(120)), ("height", Mm(length)), ("align", Choice("centre")));
        var lying = Node("op.rotate", ("shape", Ref(upright)), ("axis", AxisOf("X")), ("angle", Deg(90)));
        return [upright, lying, Node("op.move", ("shape", Ref(lying)), ("by", Vector(0, 0, up))).Named("drum")];
    }

    private static Node Split(Node shape, Node cutter, string steps, string keep) =>
        Node("op.split", ("shape", Ref(shape)), ("plane", Select("select.faces", Ref(cutter), steps)), ("keep", Choice(keep)));

    private const string Round = ".Where(GeomType.Cylinder)";

    // What of the block is under the drum's side: 40 · ∫ (√(60² − x²) − 60 + 10) dx over x from -20 to 20.
    private static readonly double Under = 40 * (20 * Math.Sqrt(3200) + 3600 * Math.Asin(1 / 3.0) - 50 * 40);

    [Theory]
    [InlineData("top")]
    [InlineData("bottom")]
    [InlineData("both")]
    public async Task A_curved_face_cuts_where_it_is_its_top_the_side_it_faces(string keep)
    {
        var block = Block();
        var drum = Drum();
        var made = PartOf(await Last([block, .. drum, Split(block, drum[^1], Round, keep)]));
        // The drum's side faces out of the drum: up, here.
        Assert.Equal(keep switch { "top" => 32000 - Under, "bottom" => Under, _ => 32000 }, made.Volume, 4);
        Assert.Equal(keep == "both" ? 2 : 1, made.Solids().Count);
    }

    [Theory]
    // A small box's top, z = 30, and a plane there, over the block, whose top is z = 10.
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_flat_face_or_a_plane_that_misses_is_said_in_the_code_as_the_node_says_it(bool face)
    {
        var block = Block();
        var small = Box(4, 4, 60);
        Node At(string keep) => face ? Split(block, small, ".GroupBy(Axis.Z).Last()", keep)
            : Node("op.split", ("shape", Ref(block)), ("plane", PlaneOf("XY", 30)), ("keep", Choice(keep)));
        // Last holds the code to the node's refusal, in its words, and to its warnings.
        Assert.Equal("swarf.split-empty", ErrorOf(await Last(block, small, At("top"))).Code);
        foreach (var keep in new[] { "bottom", "both" })
        {
            var kept = await Last(block, small, At(keep));
            Assert.Equal(32000, PartOf(kept).Volume, 6);
            Assert.Equal(BuiltIn.SplitNothing, Assert.Single(kept.Warnings, w => !w.Code.StartsWith("swarf.select", StringComparison.Ordinal)).Code);
        }
    }

    [Fact]
    public async Task Several_faces_that_join_cut_as_one_surface()
    {
        // A step: the floor z = 0 (x over 0) and the wall x = 0 (z over 0), cutting the block's upper right quarter off.
        var (blank, tool) = (Box(100, 100, 50), Box(100, 100, 50));
        var moved = Node("op.move", ("shape", Ref(tool)), ("by", Vector(50, 0, 25)));
        var step = Node("op.cut", ("target", Ref(blank)), ("tool", Ref(moved))).Named("step");
        foreach (var (keep, volume) in new[] { ("top", 8000.0), ("bottom", 24000.0), ("both", 32000.0) })
        {
            var block = Block();
            var made = PartOf(await Last(block, blank, tool, moved, step, Split(block, step, ".Near(0, 0, 0, 2)", keep)));
            Assert.Equal(volume, made.Volume, 6);
        }
    }

    [Fact]
    public async Task Faces_that_dont_join_are_refused()
    {
        var block = Block();
        var plate = Box(100, 100, 2);
        var error = ErrorOf(await Last(block, plate, Split(block, plate, ".Near(0, 0, 0, 2)", "both")));
        Assert.Equal("swarf.split-faces-apart", error.Code);
        Assert.Contains("don't join edge to edge", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(10, -60)] // it stops short of the block's sides
    [InlineData(100, 200)] // it is nowhere near
    public async Task A_curved_face_that_doesnt_cut_right_through_is_an_error_in_a_makers_words(double length, double up)
    {
        var block = Block();
        var drum = Drum(length, up);
        var error = ErrorOf(await Last([block, .. drum, Split(block, drum[^1], Round, "top")]));
        Assert.Contains("faces", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("plane", error.Message, StringComparison.Ordinal);
        Assert.Contains("larger", error.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task One_flat_face_is_its_whole_plane_however_small()
    {
        // A 4 mm cube's top, 2 mm over the middle, within the block: its plane cuts the block, as it always did.
        var block = Block();
        var cube = Box(4, 4, 4);
        var made = PartOf(await Last(block, cube, Split(block, cube, ".GroupBy(Axis.Z).Last()", "top")));
        Assert.Equal(40 * 40 * 8, made.Volume, 6);
    }

    [Fact]
    public async Task Every_solid_of_several_must_be_cut_or_it_is_said()
    {
        // Two blocks, the drum through one of them.
        var block = Block();
        var far = Node("op.move", ("shape", Ref(block)), ("by", Vector(200, 0, 0)));
        var both = Node("op.join", ("target", Ref(block)), ("tool", Ref(far)));
        var drum = Drum();
        var value = await Last([block, far, both, .. drum, Split(both, drum[^1], Round, "both")]);
        Assert.True(value is ErrorValue || value.Warnings.Count > 0, $"Nothing said: {value}");
    }

    [Fact]
    public async Task A_mended_file_keeps_the_faces_it_cuts_along()
    {
        var block = Block();
        var drum = Drum();
        var graph = Linked([block, .. drum, Split(block, drum[^1], Round, "top")]);
        var read = GraphFile.Read(GraphFile.Write(graph));
        var made = PartOf((await new Evaluation.Evaluator().Evaluate(read, TestContext.Current.CancellationToken))[read.Nodes[^1].Id]);
        Assert.Equal(32000 - Under, made.Volume, 4);
    }

    [Fact]
    public void Only_a_splits_plane_takes_faces_as_they_are()
    {
        Assert.Equal(["op.split.plane"], Registry.Default.All.SelectMany(o => o.Parameters.Where(p => p.TakesFaces).Select(p => $"{o.Id}.{p.Name}")));
    }

    [Fact]
    public void Faces_that_face_opposite_sides_of_their_sheet_have_no_one_top()
    {
        // Two plates' faces at z = 0 that meet along x = 0, one plate below its face and the other above: one faces up, the
        // other down.
        static Part At(double x, double z) => (Part)(Placement.Translation(new Vector3D(x, 0, z)) * new Box(50, 100, 4));
        var up = At(-25, -2).Faces().Single(f => f.NormalAt().Z > 0.9);
        var down = At(25, 2).Faces().Single(f => f.NormalAt().Z < -0.9);
        var block = new Box(40, 40, 20);
        var refused = Assert.Throws<Refused>(() => FaceRules.SplitAlong(block, [up, down], Keep.Top, out _));
        Assert.Equal("swarf.split-faces-apart", refused.Code);
        Assert.Contains("no one top", refused.Said, StringComparison.Ordinal);
        // Both facing up, they are one sheet, in either order.
        var also = At(25, -2).Faces().Single(f => f.NormalAt().Z > 0.9);
        foreach (var sheet in new Face[][] { [up, also], [also, up] })
        {
            var top = FaceRules.SplitAlong(block, sheet, Keep.Top, out var nothing);
            Assert.False(nothing);
            Assert.Equal(16000, top.Volume, 6);
            Assert.True(top.Center().Z > 0);
        }
    }

    [Fact]
    public async Task Turned_with_its_cutter_it_makes_the_same_pieces()
    {
        var block = Block();
        var drum = Drum();
        Node Turned(Node of) => Node("op.rotate", ("shape", Ref(of)), ("axis", AxisOf("Y")), ("angle", Deg(37)));
        var (a, b) = (Turned(block), Turned(drum[^1]));
        Assert.Equal(Under, PartOf(await Last([block, .. drum, a, b, Split(a, b, Round, "bottom")])).Volume, 4);
    }

    [Fact]
    public async Task A_bore_and_a_ball_inside_cut_their_plugs_out()
    {
        var block = Block();
        var pin = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(60)), ("align", Choice("centre")));
        Assert.Equal(Math.PI * 25 * 20, PartOf(await Last(block, pin, Split(block, pin, Round, "bottom"))).Volume, 5);
        var ball = Node("part.sphere", ("diameter", Mm(16)), ("align", Choice("centre")));
        Assert.Equal(32000 - 4 * Math.PI * 512 / 3, PartOf(await Last(block, ball, Split(block, ball, "", "top"))).Volume, 5);
    }
}
