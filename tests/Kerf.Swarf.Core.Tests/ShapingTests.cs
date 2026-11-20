using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Draft, thicken and split (owner's order, 16 November 2026): volumes worked by hand, the loud cases, and the
/// exports. Swarf's box is centred on the origin, so a 20 × 20 × 10 box runs from z = -5 to 5.</summary>
public sealed class ShapingTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private static Call FacesOf(Node shape, string steps) => Call("select.faces", ("shape", Ref(shape)), ("steps", Steps(steps)));

    // The box's four sides: its faces grouped by height are the bottom, the sides and the top.
    private const string Sides = ".GroupBy(Axis.Z)[1]";

    private static Node DraftNode(Node box, double angle, string faces = Sides) =>
        Node("op.draft", ("shape", Ref(box)), ("faces", FacesOf(box, faces)), ("angle", Deg(angle)), ("plane", Choice("xy")), ("offset", Mm(0)));

    private static Node ThickenNode(Argument faces, double thickness, string direction = "out", string result = "new", Node? target = null) =>
        target is null
            ? Node("op.thicken", ("faces", faces), ("thickness", Mm(thickness)), ("direction", Choice(direction)), ("result", Choice(result)))
            : Node("op.thicken", ("faces", faces), ("thickness", Mm(thickness)), ("direction", Choice(direction)), ("result", Choice(result)), ("target", Ref(target)));

    private static Node SplitNode(double offset, string keep, string plane = "xy") =>
        Node("op.split", ("shape", Up), ("plane", Choice(plane)), ("offset", Mm(offset)), ("keep", Choice(keep)));

    [Fact]
    public async Task Drafted_sides_narrow_the_box_going_up_by_the_angle()
    {
        // Each side tilts 5° about z = 0: the box is 20 - 2z·tan 5° across at height z, so its volume is
        // ∫ (20 - 2z·t)² dz from -5 to 5 = 4000 + 4t²·250/3.
        var box = Box(20, 20, 10);
        var t = Math.Tan(5 * Math.PI / 180);
        var narrowing = PartOf(await Last(box, DraftNode(box, 5)));
        Assert.Equal(4000 + 4 * t * t * 250 / 3, narrowing.Volume, 6);
        Assert.Equal(10 + 5 * t, narrowing.Shape.Bounds().Max.X, 6); // the bottom is widest
        var top = narrowing.Faces().GroupBy(Axis.Z).Last().First();
        Assert.Equal(10 - 5 * t, top.Bounds().Max.X, 6);

        var widening = PartOf(await Last(box, DraftNode(box, -5)));
        Assert.Equal(10 + 5 * t, widening.Faces().GroupBy(Axis.Z).Last().First().Bounds().Max.X, 6);
    }

    [Fact]
    public async Task A_draft_that_cant_be_made_says_so()
    {
        var box = Box(20, 20, 10);
        Assert.Equal("swarf.zero-angle", Assert.IsType<ErrorValue>(await Last(box, DraftNode(box, 0))).Code);
        // The top faces up, along the pull: it can't be tilted about the plane it's parallel to.
        Assert.Equal("modeling.draft-failed", Assert.IsType<ErrorValue>(await Last(box, DraftNode(box, 5, ".GroupBy(Axis.Z).Last()"))).Code);
        var ball = Node("part.sphere", ("radius", Mm(5)));
        var round = await Last(ball, DraftNode(ball, 5, ""));
        var refused = Assert.IsType<ErrorValue>(round);
        Assert.Equal("Those faces can't be drafted.", refused.Message);
        Assert.StartsWith("Draft not supported on face(s) with geometry: SPHERE", refused.Detail); // Kerf's words, as the detail
    }

    [Fact]
    public async Task A_thickened_sketch_is_a_plate_out_in_or_both_ways()
    {
        var circle = Disc(5);
        var outwards = PartOf(await Last(circle, ThickenNode(Up, 3)));
        Assert.Equal(75 * Math.PI, outwards.Volume, 6);
        Assert.Equal((0, 3), (outwards.Shape.Bounds().Min.Z, outwards.Shape.Bounds().Max.Z));
        var inwards = PartOf(await Last(circle, ThickenNode(Up, 3, "in")));
        Assert.Equal((-3, 0), (inwards.Shape.Bounds().Min.Z, inwards.Shape.Bounds().Max.Z));
        var both = PartOf(await Last(circle, ThickenNode(Up, 3, "both-ways")));
        Assert.Equal(150 * Math.PI, both.Volume, 6); // the thickness each way
    }

    [Fact]
    public async Task A_solids_faces_thickened_make_a_skin_or_join_it()
    {
        // A cylinder's round face 1 mm outwards: a tube of radii 5 and 6, 10 tall.
        var cylinder = Node("part.cylinder", ("radius", Mm(5)), ("height", Mm(10)));
        var skin = PartOf(await Last(cylinder, ThickenNode(FacesOf(cylinder, ".Where(GeomType.Cylinder)"), 1)));
        Assert.Equal(Math.PI * (36 - 25) * 10, skin.Volume, 6);

        // A box's top 2 mm up, joined to it: a box 2 mm taller.
        var box = Box(20, 20, 10);
        var taller = PartOf(await Last(box, ThickenNode(FacesOf(box, ".GroupBy(Axis.Z).Last()"), 2, result: "join", target: box)));
        Assert.Equal(20 * 20 * 12, taller.Volume, 6);
    }

    [Fact]
    public async Task A_split_keeps_the_top_the_bottom_or_both_as_two_solids()
    {
        var box = Box(20, 20, 10);
        Assert.Equal(20 * 20 * 3, PartOf(await Last(box, SplitNode(2, "top"))).Volume, 6);
        Assert.Equal(20 * 20 * 7, PartOf(await Last(box, SplitNode(2, "bottom"))).Volume, 6);
        var both = PartOf(await Last(box, SplitNode(2, "both")));
        Assert.Equal(4000, both.Volume, 6);
        Assert.Equal(2, both.Solids().Count);

        // XZ faces -Y (as build123d's): its top is the side with y < 0.
        var front = PartOf(await Last(box, SplitNode(0, "top", "xz")));
        Assert.Equal(0, front.Shape.Bounds().Max.Y, 6);
    }

    [Fact]
    public async Task A_split_that_leaves_nothing_is_an_error()
    {
        var box = Box(20, 20, 10);
        var value = await Last(box, SplitNode(50, "top"));
        Assert.Equal("Nothing of the solid is on the top side of the plane.", Assert.IsType<ErrorValue>(value).Message);
    }

    [Fact]
    public async Task They_export_as_Kerfs_calls_and_give_the_graphs_results()
    {
        var box = Box(20, 20, 10);
        var drafted = DraftNode(box, 4);
        var circle = Disc(5);
        var plate = ThickenNode(Up, 2, "in");
        var skin = ThickenNode(FacesOf(drafted, ".GroupBy(Axis.Z).Last()"), 1, "both-ways", "join", drafted);
        var halves = Node("op.split", ("shape", Ref(skin)), ("plane", Choice("yz")), ("offset", Mm(3)), ("keep", Choice("both")));
        var graph = Graph.Of(box, drafted, circle, plate, skin, halves);
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var code = CSharpExport.Export(graph);
        Assert.Contains("Draft(", code);
        Assert.Contains("Thicken(", code);
        Assert.Contains("Split(", code);
        Assert.Equal(PartOf(results[halves.Id]).Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 9);

        // The plate, a sketch thickened, exports too: on its own as the graph's last node.
        var plateGraph = Graph.Of(circle, plate);
        var plateResult = PartOf((await new Evaluator().Evaluate(plateGraph, TestContext.Current.CancellationToken))[plate.Id]);
        Assert.Equal(plateResult.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(plateGraph))).Volume, 9);
    }
}
