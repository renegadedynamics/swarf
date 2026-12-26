using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Draft, thicken and split (owner's order, 16 November 2026): volumes worked by hand, the loud cases, and the
/// exports. Swarf's box is centred on the origin, so a 20 × 20 × 10 box runs from z = -5 to 5.</summary>
public sealed class ShapingTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private static Selector FacesOf(Node shape, string steps) => Select("select.faces", Ref(shape), steps);

    // The box's four sides: its faces grouped by height are the bottom, the sides and the top.
    private const string Sides = ".GroupBy(Axis.Z)[1]";

    private static Node DraftNode(Node box, double angle, string faces = Sides) =>
        Node("op.draft", ("faces", FacesOf(box, faces)), ("angle", Deg(angle)), ("plane", PlaneOf("XY")));

    private static Node ThickenNode(Argument faces, double thickness, string direction = "out", string result = "new", Node? target = null) =>
        target is null
            ? Node("op.thicken", ("faces", faces), ("thickness", Mm(thickness)), ("direction", Choice(direction)), ("result", Choice(result)))
            : Node("op.thicken", ("faces", faces), ("thickness", Mm(thickness)), ("direction", Choice(direction)), ("result", Choice(result)), ("target", Ref(target)));

    private static Node SplitNode(double offset, string keep, string plane = "xy") =>
        Node("op.split", ("shape", Up), ("plane", PlaneOf(plane.ToUpperInvariant(), offset)), ("keep", Choice(keep)));

    [Fact]
    public async Task Drafted_sides_narrow_the_box_going_up_by_the_angle()
    {
        // Each side tilts 5° about z = 0: the box is 20 - 2z·tan 5° across at height z, so its volume is
        // ∫ (20 - 2z·t)² dz from -5 to 5 = 4000 + 4t²·250/3.
        var box = Box(20, 20, 10);
        var t = Math.Tan(5 * Math.PI / 180);
        var narrowing = PartOf(await Last(box, DraftNode(box, 5)));
        Assert.Equal(4000 + 4 * t * t * 250 / 3, narrowing.Volume, 6);
        Assert.Equal(10 + 5 * t, narrowing.Shape.Bounds().Value.Maximum.X, 6); // the bottom is widest
        var top = narrowing.Faces().GroupBy(Axis3D.ZAxis).Last().First();
        Assert.Equal(10 - 5 * t, top.Bounds().Value.Maximum.X, 6);

        var widening = PartOf(await Last(box, DraftNode(box, -5)));
        Assert.Equal(10 + 5 * t, widening.Faces().GroupBy(Axis3D.ZAxis).Last().First().Bounds().Value.Maximum.X, 6);
    }

    // Kerf #267: Kerf throws there, where it should refuse.
    [Fact]
    public async Task A_side_under_a_rounded_edge_that_cant_be_drafted_says_to_draft_first()
    {
        var box = Box(20, 20, 10);
        var round = Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(2)));
        var error = Assert.IsType<ErrorValue>(await Last(box, round, DraftNode(round, 5)));
        TestContext.Current.TestOutputHelper?.WriteLine($"{error.Code}: {error.Message} | {error.Try} | {error.Detail}");
        Assert.Equal(Checks.DraftBlocked, error.Code);
        Assert.Contains("Draft first, then round", error.Try, StringComparison.Ordinal);

        // As the exported code drafts it; and drafted first, then rounded, it is made.
        var part = PartOf(await Last(box, round));
        var side = part.Faces().Where(f => f.TryGetPlane(out _)).MaxBy(f => f.NormalAt().X)!;
        Assert.Equal(Checks.DraftBlocked, Assert.Throws<Refused>(() => Checks.Draft(part, new([side]), Kerf.Geometry.Frame3D.XY, 5)).Code);
        var drafted = DraftNode(box, 5);
        PartOf(await Last(box, drafted, Node("op.fillet", ("edges", Select("select.edges", Ref(drafted), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(2)))));
    }

    [Fact]
    public async Task A_draft_that_cant_be_made_says_so()
    {
        var box = Box(20, 20, 10);
        Assert.Equal("swarf.zero-angle", Assert.IsType<ErrorValue>(await Last(box, DraftNode(box, 0))).Code);
        // The top faces up, along the pull: it can't be tilted about the plane it's parallel to.
        Assert.Equal("modeling.draft-failed", Assert.IsType<ErrorValue>(await Last(box, DraftNode(box, 5, ".GroupBy(Axis.Z).Last()"))).Code);
        var ball = Node("part.sphere", ("diameter", Mm(10)));
        var round = await Last(ball, DraftNode(ball, 5, ""));
        // Kerf's failure since 0.10.0 (it threw with no code), naming the face, said in Swarf's words.
        var refused = Assert.IsType<ErrorValue>(round);
        Assert.Equal("modeling.draft-failed", refused.Code);
        Assert.Equal("The draft can't tilt its face (face 0) by 5°.", refused.Message);
        Assert.StartsWith("Draft only flat faces and the sides of cylinders and cones", refused.Try);
        Assert.Contains("Sphere", refused.Detail); // Kerf's words, as the detail
    }

    [Fact]
    public async Task A_thickened_sketch_is_a_plate_out_in_or_on_each_side()
    {
        var circle = Disc(5);
        var outwards = PartOf(await Last(circle, ThickenNode(Up, 3)));
        Assert.Equal(75 * Math.PI, outwards.Volume, 6);
        Assert.Equal((0, 3), (outwards.Shape.Bounds().Value.Minimum.Z, outwards.Shape.Bounds().Value.Maximum.Z));
        var inwards = PartOf(await Last(circle, ThickenNode(Up, 3, "in")));
        Assert.Equal((-3, 0), (inwards.Shape.Bounds().Value.Minimum.Z, inwards.Shape.Bounds().Value.Maximum.Z));
        var both = PartOf(await Last(circle, ThickenNode(Up, 3, "each-side")));
        Assert.Equal(150 * Math.PI, both.Volume, 6); // the thickness each way
    }

    [Fact]
    public async Task A_solids_faces_thickened_make_a_skin_or_join_it()
    {
        // A cylinder's round face 1 mm outwards: a tube of radii 5 and 6, 10 tall.
        var cylinder = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(10)), ("align", Choice("centre")));
        var skin = PartOf(await Last(cylinder, ThickenNode(FacesOf(cylinder, ".Where(GeomType.Cylinder)"), 1)));
        Assert.Equal(Math.PI * (36 - 25) * 10, skin.Volume, 6);

        // A box's top 2 mm up, joined to it: a box 2 mm taller.
        var box = Box(20, 20, 10);
        var taller = PartOf(await Last(box, ThickenNode(FacesOf(box, ".GroupBy(Axis.Z).Last()"), 2, result: "join", target: box)));
        Assert.Equal(20 * 20 * 12, taller.Volume, 6);
    }

    [Fact]
    public async Task A_cones_side_thickened_across_its_tip_is_the_thick_cone_and_past_its_rim_is_refused_saying_how_far()
    {
        // Swarf's request 68, answered in Kerf 0.10.0-offline.21 (its decisions 6801 and 6804). The side of a cone that comes
        // to a point, thickened outwards, was a "solid" whose faces reached the whole space (about 3.7e102 mm³), with no
        // word from Kerf; Swarf said only that it couldn't bound it. It is now the thick cone, its outer cone carried on to
        // its own sharp tip, bounded, and nothing said. Inwards it was refused; it is now the cone carried down its axis by
        // the thickness over the sine of its half-angle.
        var cone = Node("part.cone", ("diameter", Mm(20)), ("tip", Mm(0)), ("height", Mm(20)));
        var side = FacesOf(cone, ".Where(GeomType.Cone)");
        var outwards = await Last(cone, ThickenNode(side, 2));
        Assert.DoesNotContain(outwards.Warnings, w => w.Code == Boxes.Code);
        var part = PartOf(outwards);
        Assert.Equal(1671.27663, part.Volume, 4);
        foreach (var figure in new[] { Volumes.Of(part), Volumes.AreaOf(part) })
        {
            Assert.False(figure.Unbounded);
        }

        Assert.Equal(1168.6218053, PartOf(await Last(cone, ThickenNode(side, 2, "in"))).Volume, 6);

        // Past where its wide end's rim reaches the axis (its radius over the cosine of its half-angle, 10 / cos 26.57° =
        // 11.1803 mm), Kerf refuses it with how far it can go as a bound: said as what can't fit, never as what does.
        var past = Assert.IsType<ErrorValue>(await Last(cone, ThickenNode(side, 12, "in")));
        Assert.Contains("offset.too-large", past.KerfCodes);
        Assert.Equal("The face couldn't be thickened by 12 mm: face 0 can't be thickened towards the centre it curves about by 11.181 mm or more.", past.Message);
        const string Sampled = " If a free-form face still fails, thicken by less again: Kerf finds its bound from points it samples, and it may bend more sharply between them.";
        Assert.Equal("Thicken by 11.1 mm or less, or the other way." + Sampled, past.Try);

        // Each side (the review of kerf/offline-21, N1), there is no other way to thicken: it says one way only, away from the
        // centre. Kerf's bound is the same, as the inward half is the one that can't fit.
        var each = Assert.IsType<ErrorValue>(await Last(cone, ThickenNode(side, 12, BuiltIn.EachSide)));
        Assert.Contains("offset.too-large", each.KerfCodes);
        Assert.Equal("Thicken by 11.1 mm or less on each side, or thicken it one way only, away from the centre it curves about." + Sampled, each.Try);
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
        Assert.Equal(0, front.Shape.Bounds().Value.Maximum.Y, 6);
    }

    [Fact]
    public async Task A_split_that_leaves_nothing_is_an_error()
    {
        var box = Box(20, 20, 10);
        var value = await Last(box, SplitNode(50, "top"));
        Assert.Equal("Nothing of the solid is on the top side of the plane.", Assert.IsType<ErrorValue>(value).Message);
    }

    [Theory]
    [InlineData("top")]
    [InlineData("both")]
    public async Task A_split_whose_plane_misses_the_solid_says_so(string keep)
    {
        // A box standing on the bed, split at XY, its bottom face: the whole box comes back, or one piece where both
        // sides were asked for. Right, but never what a split is for, so it warns, naming the plane (D13's review).
        var box = Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(10)));
        var split = Node("op.split", ("shape", Ref(box)), ("plane", PlaneOf("XY")), ("keep", Choice(keep)));
        var value = Assert.IsType<PartValue>(await Last(box, split));
        Assert.Equal(4000, value.Part.Volume, 6);
        var warning = Assert.Single(value.Warnings);
        Assert.Equal(BuiltIn.SplitNothing, warning.Code);
        Assert.StartsWith("The plane, XY, doesn't cross the solid", warning.Message, StringComparison.Ordinal);
        Assert.StartsWith("Move the plane through the part", warning.Try, StringComparison.Ordinal);

        // Through the middle, it splits, and says nothing.
        var through = Node("op.split", ("shape", Ref(box)), ("plane", PlaneOf("XY", 5)), ("keep", Choice(keep)));
        Assert.Empty(Assert.IsType<PartValue>(await Last(box, through)).Warnings);
    }

    [Fact]
    public async Task They_export_as_Kerfs_calls_and_give_the_graphs_results()
    {
        var box = Box(20, 20, 10);
        var drafted = DraftNode(box, 4);
        var circle = Disc(5);
        var plate = ThickenNode(Up, 2, "in");
        var skin = ThickenNode(FacesOf(drafted, ".GroupBy(Axis.Z).Last()"), 1, "each-side", "join", drafted);
        var halves = Node("op.split", ("shape", Ref(skin)), ("plane", PlaneOf("YZ", 3)), ("keep", Choice("both")));
        var graph = Linked(box, drafted, circle, plate, skin, halves);
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var code = CSharpExport.Export(graph);
        Assert.Contains("Draft(", code);
        Assert.Contains("Thicken(", code);
        Assert.Contains("Split(", code);
        Assert.Equal(PartOf(results[halves.Id]).Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 9);

        // The plate, a sketch thickened, exports too: on its own as the graph's last node.
        var plateGraph = Linked(circle, plate);
        var plateResult = PartOf((await new Evaluator().Evaluate(plateGraph, TestContext.Current.CancellationToken))[plate.Id]);
        Assert.Equal(plateResult.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(plateGraph))).Volume, 9);
    }
}
