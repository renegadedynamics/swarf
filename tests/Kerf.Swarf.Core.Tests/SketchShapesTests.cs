using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The shapes made of a sketch's curves (docs/kerf-features.md, step 8): Superellipse, Chamfer corners, Hull, Full round and
/// Line to shape. Areas worked by hand, on XY and on a slanted plane; every refusal; the export run and compared.
/// </summary>
public sealed class SketchShapesTests
{
    private static async Task<Value> Last(params Node[] nodes) =>
        (await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken))[nodes[^1].Id];

    // The sketch the last node gives, the exported program's the same.
    private static async Task<SketchValue> Made(params Node[] nodes)
    {
        var last = await Last(nodes);
        var made = last as SketchValue ?? throw new Xunit.Sdk.XunitException($"Not a sketch: {last}");
        var exported = Assert.IsAssignableFrom<Sketch>(ExportTests.Run(CSharpExport.Export(Linked(nodes))));
        Assert.Equal(made.Sketch.Area, exported.Area, 9);
        Assert.Equal(made.Sketch.Faces().Count, exported.Faces().Count);
        return made;
    }

    private static async Task<ErrorValue> Refuses(string code, params Node[] nodes)
    {
        var last = await Last(nodes);
        var error = last as ErrorValue ?? throw new Xunit.Sdk.XunitException($"Not refused: {last}");
        Assert.True(error.Code == code, $"{error.Code}: {error.Message}");
        Assert.False(string.IsNullOrEmpty(error.Try));
        Assert.ThrowsAny<Exception>(() => ExportTests.Run(CSharpExport.Export(Linked(nodes))));
        return error;
    }

    // Drawn on XY, or on XZ moved off the origin and leant over.
    private static Node[] On(string plane, string drawing)
    {
        if (plane == "XY")
        {
            return [Sketch(drawing)];
        }

        var drawn = Sketch(drawing).WithArgument("plane", PlaneOf("XZ", 7));
        return [drawn, Node("op.rotate", ("shape", Ref(drawn)), ("axis", AxisOf("X")), ("angle", Deg(25)))];
    }

    private static Node Of(string operation, Node sketch, params (string, Argument)[] arguments) => Node(operation, [("sketch", Ref(sketch)), .. arguments]);

    private static Node FullRound(Node sketch, string steps, bool hollow = false) =>
        Node("sketch.full-round", ("edge", Select("select.edges", Ref(sketch), steps)), ("hollow", new Literal(new BooleanValue(hollow))));

    public static TheoryData<string> Planes() => new("XY", "tilted");

    // ----- Superellipse

    // Its area: width × height × Γ(1 + 1/n)² / Γ(1 + 2/n).
    [Theory]
    [InlineData(1, 0.5)]
    [InlineData(2, Math.PI / 4)]
    [InlineData(4, 0.9270373386)]
    public async Task A_superellipse_has_its_formulas_area(double order, double share)
    {
        var made = await Made(Node("sketch.superellipse", ("width", Mm(40)), ("height", Mm(20)), ("order", Plain(order))));
        Assert.Equal(800 * share, made.Sketch.Area, 1);
        Assert.Empty(made.Warnings);
        var box = made.Sketch.Bounds().Value;
        Assert.Equal((-20, 20, -10, 10), (Math.Round(box.Minimum.X, 4), Math.Round(box.Maximum.X, 4), Math.Round(box.Minimum.Y, 4), Math.Round(box.Maximum.Y, 4)));
    }

    [Theory]
    [InlineData(1.3)]
    [InlineData(3)]
    [InlineData(8)]
    [InlineData(20)]
    public async Task A_superellipse_that_strays_says_by_how_much(double order)
    {
        foreach (var size in new[] { 1.0, 40, 1000 })
        {
            var made = await Made(Node("sketch.superellipse", ("width", Mm(size)), ("height", Mm(size)), ("order", Plain(order))));
            var (_, off) = SketchShapes.Swelled(size, size, order);
            Assert.Equal(off > SketchShapes.SuperellipseOff, made.Warnings.Any(w => w.Code == SketchShapes.SuperellipseNear));
        }
    }

    // ----- Chamfer corners

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task Every_corner_is_cut_the_same_length_back(string plane)
    {
        var on = On(plane, Sketching.Starters.Rectangle(20, 10));
        var made = await Made([.. on, Of("sketch.chamfer-corners", on[^1], ("length", Mm(2)))]);
        Assert.Equal(200 - (4 * 2), made.Sketch.Area, 6);
        Assert.Equal(8, made.Sketch.Edges().Count);
        Assert.NotNull(made.Frame);
    }

    [Fact]
    public async Task A_chamfer_too_large_and_a_sketch_with_points_are_refused_as_a_rounding_is()
    {
        var rectangle = Sketch(Sketching.Starters.Rectangle(20, 10));
        var chamfer = Assert.IsType<ErrorValue>(await Last(rectangle, Of("sketch.chamfer-corners", rectangle, ("length", Mm(6)))));
        var round = Assert.IsType<ErrorValue>(await Last(rectangle, Of("sketch.round-corners", rectangle, ("radius", Mm(6)))));
        Assert.Equal(round.Input, chamfer.Input);
        Assert.Contains("too large", round.Message, StringComparison.Ordinal);
        Assert.Contains("too large", chamfer.Message, StringComparison.Ordinal);

        var points = Sketch(Sketching.Starters.Rectangle(20, 10) + "\npoint p (1, 1)\nfix p");
        Assert.Equal(((ErrorValue)await Last(points, Of("sketch.round-corners", points, ("radius", Mm(1))))).Code,
                     ((ErrorValue)await Last(points, Of("sketch.chamfer-corners", points, ("length", Mm(1))))).Code);
    }

    [Fact]
    public async Task Where_a_line_runs_smoothly_into_a_curve_there_is_no_corner()
    {
        // A tombstone: a 20 × 10 rectangle with a half disc of radius 10 on top, its two bottom corners alone corners.
        var stone = Sketch("line base (-10, 0) (10, 0)\nline right (10, 0) (10, 10)\narc top (0, 10) (10, 10) (-10, 10)\nline left (-10, 10) (-10, 0)\n" +
                           "coincident base.end right.start\ncoincident right.end top.start\ncoincident top.end left.start\ncoincident left.end base.start\n" +
                           "fix base\nfix right\nfix left\nfix top");
        var whole = 200 + (Math.PI * 50);
        Assert.Equal(whole - 4, (await Made(stone, Of("sketch.chamfer-corners", stone, ("length", Mm(2))))).Sketch.Area, 6);
        Assert.Equal(whole - (2 * (4 - Math.PI)), (await Made(stone, Of("sketch.round-corners", stone, ("radius", Mm(2))))).Sketch.Area, 6);
        var disc = Disc(5);
        await Refuses(SketchShapes.NoCorners, disc, Of("sketch.chamfer-corners", disc, ("length", Mm(2))));
        Assert.Equal(Math.PI * 25, (await Made(disc, Of("sketch.round-corners", disc, ("radius", Mm(2))))).Sketch.Area, 6);
    }

    // ----- Hull

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task A_hull_of_two_discs_is_a_link(string plane)
    {
        // Radius 5 both, 30 apart: the slot round them.
        var on = On(plane, "circle a (0, 0) 5\ncircle b (30, 0) 5\nfix a\nfix b");
        var made = await Made([.. on, Of("sketch.hull", on[^1])]);
        Assert.Equal((Math.PI * 25) + 300, made.Sketch.Area, 2);
        Assert.Single(made.Sketch.Faces());
        Assert.NotNull(made.Frame);
    }

    [Fact]
    public async Task A_hull_goes_round_points_open_lines_and_faces_together()
    {
        // A 10 × 10 square's bottom, as a line, and a peg 10 above its middle: a triangle.
        var peg = Sketch("line a (-5, 0) (5, 0)\npoint p (0, 10)\nfix a\nfix p");
        Assert.Equal(50, (await Made(peg, Of("sketch.hull", peg))).Sketch.Area, 6);
        var pegs = Sketch("point a (0, 0)\npoint b (10, 0)\npoint c (10, 10)\npoint d (0, 10)\npoint e (5, 5)\nfix a\nfix b\nfix c\nfix d\nfix e");
        Assert.Equal(100, (await Made(pegs, Of("sketch.hull", pegs))).Sketch.Area, 6);
        // A notch is spanned and a hole filled.
        var holed = Sketch(Sketching.Starters.Rectangle(20, 10) + "\ncircle hole (0, 0) 2\nfix hole");
        Assert.Equal(200, (await Made(holed, Of("sketch.hull", holed))).Sketch.Area, 6);
    }

    [Fact]
    public async Task A_hull_of_what_lies_in_one_line_or_of_nothing_is_refused()
    {
        var line = Sketch("line a (-5, 0) (5, 0)\nfix a");
        await Refuses(SketchShapes.HullFlat, line, Of("sketch.hull", line));
        var point = Sketch("point a (-5, 0)\nfix a");
        await Refuses(SketchShapes.HullFlat, point, Of("sketch.hull", point));
    }

    // ----- Full round

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task A_bars_end_is_rounded_right_across_or_scooped_out(string plane)
    {
        var on = On(plane, Sketching.Starters.Rectangle(20, 10));
        // One of the two short sides: half a disc of radius 5 in place of the last 5 × 10.
        const string end = ".GroupBy(Axis.X).Last()";
        var round = await Made([.. on, FullRound(on[^1], end)]);
        Assert.Equal(200 - 50 + (Math.PI * 12.5), round.Sketch.Area, 6);
        Assert.NotNull(round.Frame);
    }

    [Fact]
    public async Task Full_round_takes_one_edge_of_a_sketch()
    {
        var bar = Sketch(Sketching.Starters.Rectangle(20, 10));
        await Refuses(SketchShapes.OneEdge, bar, FullRound(bar, ".GroupBy(ShapeKey.Length).First()"));
        var box = Box(10, 10, 10);
        await Refuses("swarf.wrong-argument", box, FullRound(box, ".GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()"));
    }

    [Fact]
    public async Task What_a_full_round_makes_is_on_its_sketchs_plane()
    {
        // Revolved about the sketch's own vertical, which only a sketch whose plane is known has.
        var bar = Sketch("line a (10, 0) (20, 0)\nline b (20, 0) (20, 40)\nline c (20, 40) (10, 40)\nline d (10, 40) (10, 0)\n" +
                         "coincident a.end b.start\ncoincident b.end c.start\ncoincident c.end d.start\ncoincident d.end a.start\nfix a\nfix b\nfix c\nfix d").WithArgument("plane", PlaneOf("XZ"));
        var end = FullRound(bar, ".GroupBy(Axis.Z).Last()");
        var ring = Node("op.revolve", ("sketch", Ref(end)), ("axis", AxisOf("Z")), ("result", Choice("new")));
        var made = (await Last(bar, end, ring) as PartValue ?? throw new Xunit.Sdk.XunitException($"{await Last(bar, end)}; {await Last(bar, end, ring)}")).Part;
        Assert.Equal(made.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(Linked(bar, end, ring)))).Volume, 6);
    }

    // ----- Line to shape

    private static Node Band(Node sketch, double width, string corners = "sharp", string ends = "flat") =>
        Of("sketch.line-to-shape", sketch, ("width", Mm(width)), ("corners", Choice(corners)), ("ends", Choice(ends)));

    [Theory]
    [MemberData(nameof(Planes))]
    public async Task An_open_line_is_a_band_with_its_corners_and_ends_as_asked(string plane)
    {
        // An L, 20 along and 10 up, 2 wide: 30 × 2, plus the corner's outer square millimetre less the overlap inside it.
        var on = On(plane, "line a (0, 0) (20, 0)\nline b (20, 0) (20, 10)\nfix a\nfix b");
        var l = on[^1];
        // Two bands, 40 and 20 in area, share a 1 × 1 square, and the sharp corner adds one outside; a round one a quarter disc.
        Assert.Equal(60, (await Made([.. on, Band(l, 2)])).Sketch.Area, 6);
        Assert.Equal(59 + (Math.PI / 4), (await Made([.. on, Band(l, 2, "round")])).Sketch.Area, 6);
        Assert.Equal(60 + Math.PI, (await Made([.. on, Band(l, 2, "sharp", "round")])).Sketch.Area, 6);
        var both = await Made([.. on, Band(l, 2, "round", "round")]);
        Assert.Equal(59 + (Math.PI / 4) + Math.PI, both.Sketch.Area, 6);
        Assert.Single(both.Sketch.Faces());
        Assert.NotNull(both.Frame);
    }

    [Fact]
    public async Task A_closed_shape_gives_a_band_round_it_and_an_arc_a_bent_one()
    {
        var disc = Disc(10);
        Assert.Equal(Math.PI * ((11 * 11) - (9 * 9)), (await Made(disc, Band(disc, 2))).Sketch.Area, 6);
        var rectangle = Rect(20, 10);
        Assert.Equal((22 * 12) - (18 * 8), (await Made(rectangle, Band(rectangle, 2))).Sketch.Area, 6);
        Assert.Equal((22 * 12) - (18 * 8) - (4 - Math.PI), (await Made(rectangle, Band(rectangle, 2, "round"))).Sketch.Area, 6);
        var arc = Sketch("arc a (0, 0) (10, 0) (0, 10)\nfix a");
        Assert.Equal(Math.PI * ((11 * 11) - (9 * 9)) / 4, (await Made(arc, Band(arc, 2))).Sketch.Area, 6);
    }

    [Fact]
    public async Task Lines_that_cross_or_meet_three_at_a_point_are_all_there()
    {
        var cross = Sketch("line a (-10, 0) (10, 0)\nline b (0, -10) (0, 10)\nfix a\nfix b");
        Assert.Equal(76, (await Made(cross, Band(cross, 2))).Sketch.Area, 6);
        var tee = Sketch("line a (-10, 0) (0, 0)\nline b (0, 0) (10, 0)\nline c (0, 0) (0, 10)\nfix a\nfix b\nfix c");
        Assert.Equal(40 + 18, (await Made(tee, Band(tee, 2))).Sketch.Area, 6);
    }

    [Fact]
    public async Task Points_alone_have_nothing_to_give_a_width()
    {
        var point = Sketch("point a (-5, 0)\nfix a");
        await Refuses(SketchShapes.NothingDrawn, point, Band(point, 2));
    }
}
