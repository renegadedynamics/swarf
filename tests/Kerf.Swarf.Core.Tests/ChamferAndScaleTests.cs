using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A Chamfer of two lengths or a length and an angle, and Scale (phase 3's feature depth, 21 November 2026): volumes and
/// bounds worked by hand, every error and warning reached, and what the made-by step gives. A centred box 20 on a side runs
/// from -10 to 10.
/// </summary>
public sealed class ChamferAndScaleTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<Value> Last(params Node[] nodes) => (await new Evaluator().Evaluate(Graph.Of(nodes), Token))[nodes[^1].Id];

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private static ErrorValue ErrorOf(Value v) => v as ErrorValue ?? throw new Xunit.Sdk.XunitException($"Not an error: {v}");

    // The box's top edge along X at the front (y = -10, z = 10), its top face, and its front face.
    private const string FrontTopEdge = ".GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()";
    private const string Top = ".GroupBy(Axis.Z).Last()";
    private const string Front = ".GroupBy(Axis.Y).First()";

    private static Node Chamfer(Node box, string kind, double length, string? face, double? second = null, double? angle = null, string edges = FrontTopEdge)
    {
        var node = Node("op.chamfer", ("edges", Select("select.edges", Ref(box), edges)), ("kind", Choice(kind)), ("length", Mm(length)));
        node = face is null ? node : node.WithArgument("face", Select("select.faces", Ref(box), face));
        node = second is { } s ? node.WithArgument("second", Mm(s)) : node;
        return angle is { } a ? node.WithArgument("angle", Deg(a)) : node;
    }

    // ----- Chamfer

    [Fact]
    public async Task A_chamfer_of_2_and_5_takes_the_prism_off_with_2_on_the_first_face()
    {
        // The prism removed is a right triangle of legs 2 and 5, 20 long: 100 mm³.
        var box = Box(20, 20, 20);
        var onTop = PartOf(await Last(box, Chamfer(box, "two-lengths", 2, Top, second: 5)));
        Assert.Equal(8000 - 100, onTop.Volume, 6);
        // The top is cut back 2 from the front edge, the front 5 down from the top.
        var top = onTop.Faces().GroupBy(Axis3D.ZAxis).Last().First();
        Assert.Equal(-8, top.Bounds().Value.Minimum.Y, 6);
        var front = onTop.Faces().GroupBy(Axis3D.YAxis).First().First();
        Assert.Equal(5, front.Bounds().Value.Maximum.Z, 6);

        // Swapped, by swapping the lengths: 5 along the top, 2 down the front; the same volume.
        var swapped = PartOf(await Last(box, Chamfer(box, "two-lengths", 5, Top, second: 2)));
        Assert.Equal(8000 - 100, swapped.Volume, 6);
        Assert.Equal(-5, swapped.Faces().GroupBy(Axis3D.ZAxis).Last().First().Bounds().Value.Minimum.Y, 6);
        Assert.Equal(8, swapped.Faces().GroupBy(Axis3D.YAxis).First().First().Bounds().Value.Maximum.Z, 6);

        // Or by choosing the other face as the first.
        var other = PartOf(await Last(box, Chamfer(box, "two-lengths", 2, Front, second: 5)));
        Assert.Equal(-5, other.Faces().GroupBy(Axis3D.ZAxis).Last().First().Bounds().Value.Minimum.Y, 6);
    }

    [Fact]
    public async Task A_chamfer_of_a_length_and_an_angle_cuts_back_the_length_times_the_tangent_on_the_other_face()
    {
        // 2 along the top at 30° to it: 2 tan 30° down the front; the prism 2 × 2 tan 30° / 2 × 20.
        var box = Box(20, 20, 20);
        var cut = PartOf(await Last(box, Chamfer(box, "angle", 2, Top, angle: 30)));
        var down = 2 * Math.Tan(Math.PI / 6);
        Assert.Equal(8000 - 20 * down, cut.Volume, 6);
        Assert.Equal(10 - down, cut.Faces().GroupBy(Axis3D.YAxis).First().First().Bounds().Value.Maximum.Z, 6);
    }

    [Fact]
    public async Task An_angle_where_the_faces_dont_meet_square_is_the_angle_asked()
    {
        // A box whose sides are drafted 10° about its foot: they meet the top at 100°. From Kerf 0.11 a chamfer by a length
        // and an angle is at that angle to its first face wherever the faces meet (Kerf's decision on 3D chamfers by an
        // angle), so Swarf no longer warns that it isn't: each bevel is at 30° to the top.
        var box = Box(20, 20, 20);
        var drafted = Node("op.draft", ("faces", Select("select.faces", Ref(box), ".GroupBy(Axis.Z)[1]")), ("angle", Deg(10)), ("plane", PlaneOf("XY", -10)));
        var chamfer = Node("op.chamfer", ("edges", Select("select.edges", Ref(drafted), Top)), ("kind", Choice("angle")), ("length", Mm(1)),
            ("angle", Deg(30)), ("face", Select("select.faces", Ref(drafted), Top)));
        var part = Assert.IsType<PartValue>(await Last(box, drafted, chamfer));
        var bevels = part.Part.Faces().Select(f => Math.Acos(Math.Clamp(f.NormalAt(f.Center()).Dot(new Kerf.Geometry.Vector3D(0, 0, 1)), -1, 1)) * 180 / Math.PI)
                         .Where(a => a is > 20 and < 40).ToList();
        Assert.Equal(4, bevels.Count);
        Assert.All(bevels, a => Assert.Equal(30, a, 6));
    }

    [Fact]
    public async Task Two_lengths_need_one_first_face_with_every_edge_on_it()
    {
        var box = Box(20, 20, 20);
        var all = ErrorOf(await Last(box, Chamfer(box, "two-lengths", 2, "", second: 5)));
        Assert.Equal(BuiltIn.ChamferOneFace, all.Code);
        Assert.Equal("A chamfer of two lengths measures its first length on one face, and 6 are chosen.", all.Message);

        // An edge of the bottom isn't one of the top's.
        var off = ErrorOf(await Last(box, Chamfer(box, "two-lengths", 2, Top, second: 5, edges: ".GroupBy(Axis.Y).First()")));
        Assert.Equal(BuiltIn.ChamferEdgeOffFace, off.Code);
        Assert.StartsWith("Chamfer only edges round the first face", off.Try, StringComparison.Ordinal);

        // Too long for the faces round the top, whose corners can't be made: Kerf's refusal, said as the chamfer's.
        var tooLong = ErrorOf(await Last(box, Chamfer(box, "two-lengths", 2, Top, second: 25, edges: ".GroupBy(Axis.Z).Last()")));
        Assert.Equal("modeling.chamfer-failed", tooLong.Code);

        // On one edge, from Kerf 0.12 (its decision 3183), it runs past the side's end and is cut where the bottom is: 2 mm
        // in at the top, 0.4 mm at the bottom, so 20 × 20 × (2 + 0.4) / 2 = 480 mm³ off. Built, and said.
        var past = Assert.IsType<PartValue>(await Last(box, Chamfer(box, "two-lengths", 2, Top, second: 25)));
        Assert.Equal(8000 - 480, past.Part.Volume, 6);
        var said = Assert.Single(past.Warnings, w => w.Code == "fillet.past-face-end");
        Assert.Equal("The chamfer is wider than a face beside its edge, so it runs past that face's end: the face is gone where it ran past, and the chamfer meets the faces beyond at an edge, not smoothly.", said.Message);
        Assert.Equal("If you meant to keep the face, make it at most 20 mm.", said.Try);
    }

    [Fact]
    public async Task Equal_lengths_is_the_chamfer_it_always_was()
    {
        var box = Box(20, 20, 20);
        var plain = PartOf(await Last(box, Node("op.chamfer", ("edges", Select("select.edges", Ref(box), FrontTopEdge)), ("length", Mm(2)))));
        var equal = PartOf(await Last(box, Chamfer(box, "equal", 2, null)));
        Assert.Equal(8000 - 40, plain.Volume, 9);
        Assert.Equal(plain.Volume, equal.Volume);
    }

    [Fact]
    public async Task What_a_chamfer_of_two_lengths_made_is_its_bevel()
    {
        var box = Box(20, 20, 20);
        var chamfer = Chamfer(box, "two-lengths", 2, Top, second: 5).Named("bevel");
        var made = Node("select.faces", ("select", new Selector(Selects.Faces, Ref(chamfer), SelectorSteps.Of([new MadeByStep(Ref(chamfer))]), null)));
        var face = Assert.Single(Assert.IsType<FacesValue>(await Last(box, chamfer, made)).Faces);
        Assert.Equal(Math.Sqrt(4 + 25) * 20, face.Area, 6);
    }

    // ----- Scale

    private static Node Scale(Node shape, double factor, (double X, double Y, double Z)? about = null) =>
        about is { } p
            ? Node("op.scale", ("shape", Ref(shape)), ("factor", Plain(factor)), ("about", Vector(p.X, p.Y, p.Z)))
            : Node("op.scale", ("shape", Ref(shape)), ("factor", Plain(factor)));

    [Fact]
    public async Task A_cube_scaled_by_2_about_its_centre_and_about_its_corner()
    {
        // A 10 mm cube standing on XY, centred over the origin: x and y from -5 to 5, z from 0 to 10.
        var cube = Node("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));
        var centred = PartOf(await Last(cube, Scale(cube, 2, (0, 0, 5))));
        Assert.Equal(8000, centred.Volume, 6);
        Assert.Equal((-10, -5), (Math.Round(centred.Shape.Bounds().Value.Minimum.X, 9), Math.Round(centred.Shape.Bounds().Value.Minimum.Z, 9)));
        Assert.Equal(15, centred.Shape.Bounds().Value.Maximum.Z, 9);

        var cornered = PartOf(await Last(cube, Scale(cube, 2, (-5, -5, 0))));
        Assert.Equal(8000, cornered.Volume, 6);
        Assert.Equal((-5, -5, 0), (Math.Round(cornered.Shape.Bounds().Value.Minimum.X, 9), Math.Round(cornered.Shape.Bounds().Value.Minimum.Y, 9), Math.Round(cornered.Shape.Bounds().Value.Minimum.Z, 9)));
        Assert.Equal((15, 15, 20), (Math.Round(cornered.Shape.Bounds().Value.Maximum.X, 9), Math.Round(cornered.Shape.Bounds().Value.Maximum.Y, 9), Math.Round(cornered.Shape.Bounds().Value.Maximum.Z, 9)));

        // About the origin by default: the cube's foot stays on XY.
        var halved = PartOf(await Last(cube, Scale(cube, 0.5)));
        Assert.Equal(125, halved.Volume, 6);
        Assert.Equal((0, 5), (Math.Round(halved.Shape.Bounds().Value.Minimum.Z, 9), Math.Round(halved.Shape.Bounds().Value.Maximum.Z, 9)));
    }

    [Fact]
    public async Task A_scaled_hole_stays_round_and_a_scaled_sketch_keeps_its_plane()
    {
        var plate = Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(4)));
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(10)), ("align", Choice("centre")));
        var drilled = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(pin)));
        var big = PartOf(await Last(plate, pin, drilled, Scale(drilled, 3)));
        Assert.Contains(big.Faces(), f => f.GeometryKind == GeometryKind.Cylinder);
        Assert.Equal(27 * (1600 - Math.PI * 4 * 4), big.Volume, 4);

        var square = Rect(10, 10).WithArgument("plane", PlaneOf("XY", 5));
        var scaled = Assert.IsType<SketchValue>(await Last(square, Scale(square, 2)));
        Assert.Equal(400, scaled.Sketch.Area, 6);
        Assert.Equal(10, scaled.Frame!.Value.Origin.Z, 9); // its plane scaled with it, about the origin
    }

    [Fact]
    public async Task A_factor_of_1_warns_and_zero_or_less_is_refused()
    {
        var cube = Node("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));
        var same = Assert.IsType<PartValue>(await Last(cube, Scale(cube, 1)));
        Assert.Equal(1000, same.Part.Volume, 6);
        Assert.Equal(BuiltIn.ScaleOne, Assert.Single(same.Warnings).Code);

        var zero = ErrorOf(await Last(cube, Scale(cube, 0)));
        Assert.Equal(BuiltIn.ScaleFactor, zero.Code);
        var mirrored = ErrorOf(await Last(cube, Scale(cube, -2)));
        Assert.Equal(BuiltIn.ScaleFactor, mirrored.Code);
        Assert.StartsWith("To mirror it, use Mirror", mirrored.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_a_scale_made_cant_be_named_and_says_so()
    {
        var cube = Node("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));
        var scaled = Scale(cube, 2).Named("big");
        var made = Node("select.faces", ("select", new Selector(Selects.Faces, Ref(scaled), SelectorSteps.Of([new MadeByStep(Ref(scaled))]), null)));
        var error = ErrorOf(await Last(cube, scaled, made));
        Assert.Equal(SwarfSteps.MadeByUnrecorded, error.Code);
    }
}
