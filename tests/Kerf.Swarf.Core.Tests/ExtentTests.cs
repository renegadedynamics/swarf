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
/// How far an Extrude goes and how its sides lean (phase 3's feature depth, 21 November 2026): up to a face, through the
/// target, and a taper. Volumes and bounds worked by hand on simple shapes, every error reached, and what the made-by step
/// gives for each. The starters' rectangles are centred on the origin, and a centred box straddles the XY plane.
/// </summary>
public sealed class ExtentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<Value> Last(params Node[] nodes) => (await new Evaluator().Evaluate(Graph.Of(nodes), Token))[nodes[^1].Id];

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private static ErrorValue ErrorOf(Value v) => v as ErrorValue ?? throw new Xunit.Sdk.XunitException($"Not an error: {v}");

    private static readonly double Tan10 = Math.Tan(10 * Math.PI / 180);

    // A slab 40 × 40 × 4, tilted 30° about X, its middle 20 above the origin: its bottom face is the plane
    // z = 20 - 2 / cos 30° + y tan 30°, which lies across a 10 × 10 square on XY.
    private static (Node Box, Node Tilted, Node Slab) Slab()
    {
        var box = Box(40, 40, 4);
        var tilted = Node("op.rotate", ("shape", Ref(box)), ("axis", AxisOf("X")), ("angle", Deg(30)));
        var slab = Node("op.move", ("shape", Ref(tilted)), ("by", Vector(0, 0, 20))).Named("slab");
        return (box, tilted, slab);
    }

    private static Node UpTo(Node profile, Selector face, string result = "new", Node? target = null, double taper = 0)
    {
        var node = Node("op.extrude", ("profile", Ref(profile)), ("extent", Choice(BuiltIn.UpToFace)), ("face", face), ("result", Choice(result)));
        node = target is null ? node : node.WithArgument("target", Ref(target));
        return taper == 0 ? node : node.WithArgument("taper", Deg(taper));
    }

    private static Node Distance(Node profile, double distance, double taper, string extent = "distance", string result = "new", Node? target = null)
    {
        var node = Node("op.extrude", ("profile", Ref(profile)), ("distance", Mm(distance)), ("extent", Choice(extent)), ("taper", Deg(taper)), ("result", Choice(result)));
        return target is null ? node : node.WithArgument("target", Ref(target));
    }

    private static Node Through(Node profile, string result, Node target, double taper = 0) =>
        Node("op.extrude", ("profile", Ref(profile)), ("extent", Choice("through")), ("taper", Deg(taper)), ("result", Choice(result)), ("target", Ref(target)));

    // The frustum a square of side a tapers to over h, its sides leaning by the angle: h/3 (A + B + √(AB)).
    private static double Frustum(double a, double h, double tan)
    {
        var b = a - 2 * h * tan;
        return h / 3 * (a * a + b * b + a * b);
    }

    // The same for a disc of radius r.
    private static double Cone(double r, double h, double tan)
    {
        var top = r - h * tan;
        return Math.PI * h / 3 * (r * r + r * top + top * top);
    }

    // ----- Up to a face

    [Fact]
    public async Task A_boss_goes_up_to_a_slanted_face_and_ends_on_it()
    {
        var (box, tilted, slab) = Slab();
        var square = Rect(10, 10);
        var boss = PartOf(await Last(box, tilted, slab, square, UpTo(square, Select("select.faces", Ref(slab), ".Near(0, 0, 15)"))));
        // A prism under a plane holds its area times the plane's height over its middle.
        var middle = 20 - 2 / Math.Cos(Math.PI / 6);
        Assert.Equal(100 * middle, boss.Volume, 6);
        Assert.Equal(middle + 5 * Math.Tan(Math.PI / 6), boss.Shape.Bounds().Value.Maximum.Z, 6);
        Assert.Equal(middle - 5 * Math.Tan(Math.PI / 6), boss.Faces().Max(f => f.Bounds().Value.Minimum.Z), 6);
    }

    [Fact]
    public async Task A_face_behind_the_sketch_is_reached_by_going_the_other_way()
    {
        // A slab whose top is 18 below the sketch: the boss goes down to it.
        var slab = Node("op.move", ("shape", Ref(Box(40, 40, 4))), ("by", Vector(0, 0, -20)));
        var plate = Box(40, 40, 4);
        slab = Node("op.move", ("shape", Ref(plate)), ("by", Vector(0, 0, -20)));
        var square = Rect(10, 10);
        var down = PartOf(await Last(plate, slab, square, UpTo(square, Select("select.faces", Ref(slab), ".Near(0, 0, -15)"))));
        Assert.Equal(1800, down.Volume, 6);
        Assert.Equal((-18, 0), (Math.Round(down.Shape.Bounds().Value.Minimum.Z, 9), Math.Round(down.Shape.Bounds().Value.Maximum.Z, 9)));
    }

    [Fact]
    public async Task A_pocket_is_cut_from_the_top_down_to_the_bottom_face()
    {
        // A box 40 × 40 × 20 (z from -10 to 10), a square on its top cut down to its bottom: right through, 10 × 10 × 20.
        var box = Box(40, 40, 20).Named("block");
        var square = Rect(10, 10).WithArgument("plane", PlaneOf("XY", 10));
        var cut = PartOf(await Last(box, square, UpTo(square, Select("select.faces", Ref(box), ".GroupBy(Axis.Z).First()"), "cut", box)));
        Assert.Equal(32000 - 2000, cut.Volume, 6);
    }

    [Fact]
    public async Task A_face_smaller_than_the_profile_or_out_of_its_way_is_refused_saying_which()
    {
        // A 4 × 4 block above a 10 × 10 square: the square would end partly on nothing.
        var block = Node("op.move", ("shape", Ref(Box(4, 4, 4))), ("by", Vector(0, 0, 22)));
        var small = Box(4, 4, 4);
        block = Node("op.move", ("shape", Ref(small)), ("by", Vector(0, 0, 22)));
        var square = Rect(10, 10);
        var past = ErrorOf(await Last(small, block, square, UpTo(square, Select("select.faces", Ref(block), ".GroupBy(Axis.Z).First()"))));
        Assert.Equal(BuiltIn.UpToPastTheFace, past.Code);
        Assert.StartsWith("Make the profile fit inside the face", past.Try, StringComparison.Ordinal);

        // A block off to the side: never met, either way.
        var aside = Node("op.move", ("shape", Ref(small)), ("by", Vector(100, 0, 22)));
        var missed = ErrorOf(await Last(small, aside, square, UpTo(square, Select("select.faces", Ref(aside), ".GroupBy(Axis.Z).First()"))));
        Assert.Equal(BuiltIn.UpToNotReached, missed.Code);
        Assert.Contains("never meets it", missed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Up_to_a_face_takes_one_face_and_no_taper()
    {
        var (box, tilted, slab) = Slab();
        var square = Rect(10, 10);
        var six = ErrorOf(await Last(box, tilted, slab, square, UpTo(square, Select("select.faces", Ref(slab), ""))));
        Assert.Equal(BuiltIn.UpToOneFace, six.Code);
        Assert.Equal("Up to a face goes up to one face, and 6 are chosen.", six.Message);
        // A selector with no rule yet is a face not given, as any input not given is, saying how to give it.
        var none = ErrorOf(await Last(box, tilted, slab, square, UpTo(square, Select("select.faces", Ref(slab), null))));
        Assert.Equal("swarf.missing-argument", none.Code);
        Assert.StartsWith("Pick them in the view", none.Try, StringComparison.Ordinal);

        var tapered = ErrorOf(await Last(box, tilted, slab, square, UpTo(square, Select("select.faces", Ref(slab), ".Near(0, 0, 15)"), taper: 5)));
        Assert.Equal(BuiltIn.TaperUpToFace, tapered.Code);
        Assert.StartsWith("Set the Taper to 0°", tapered.Try, StringComparison.Ordinal);
    }

    // ----- Through

    [Theory]
    [InlineData(20)]
    [InlineData(60)]
    public async Task A_cut_through_goes_through_the_whole_target_however_large(double height)
    {
        // The square on the box's top cut through; made taller, it is still cut through.
        var box = Box(40, 40, height).Named("block");
        var square = Rect(10, 10).WithArgument("plane", PlaneOf("XY", height / 2));
        var cut = PartOf(await Last(box, square, Through(square, "cut", box)));
        Assert.Equal(1600 * height - 100 * height, cut.Volume, 6);
    }

    [Fact]
    public async Task A_cut_through_from_under_the_target_goes_up_into_it()
    {
        // A box standing on XY (z from 0 to 20), the square on XY under it: nothing is below, so it cuts upwards.
        var box = Node("part.box", ("length", Mm(40)), ("width", Mm(40)), ("height", Mm(20)));
        var square = Rect(10, 10);
        Assert.Equal(32000 - 2000, PartOf(await Last(box, square, Through(square, "cut", box))).Volume, 6);
        // An intersection through: the square's prism through the box.
        Assert.Equal(2000, PartOf(await Last(box, square, Through(square, "intersect", box))).Volume, 6);
    }

    [Fact]
    public async Task Through_is_only_for_a_cut_or_an_intersection()
    {
        var box = Box(40, 40, 20);
        var square = Rect(10, 10);
        var joined = ErrorOf(await Last(box, square, Through(square, "join", box)));
        Assert.Equal(BuiltIn.ThroughNeedsACut, joined.Code);
        Assert.StartsWith("Choose Cut (or Intersect) for the Result", joined.Try, StringComparison.Ordinal);
    }

    // ----- A taper

    [Fact]
    public async Task A_tapered_boss_is_a_frustum_narrowing_away_from_the_sketch()
    {
        var square = Rect(10, 10);
        var boss = PartOf(await Last(square, Distance(square, 5, 10)));
        Assert.Equal(Frustum(10, 5, Tan10), boss.Volume, 6);
        var top = boss.Faces().GroupBy(Axis3D.ZAxis).Last().First();
        Assert.Equal(5 - 5 * Tan10, top.Bounds().Value.Maximum.X, 6);
        Assert.Equal(5, boss.Shape.Bounds().Value.Maximum.X, 6); // widest at the sketch

        // Negative leans out: wider at the top.
        var flared = PartOf(await Last(square, Distance(square, 5, -10)));
        Assert.Equal(Frustum(10, 5, -Tan10), flared.Volume, 6);

        // Symmetric: a frustum each way, each narrowing away from the sketch.
        var both = PartOf(await Last(square, Distance(square, 10, 10, "symmetric")));
        Assert.Equal(2 * Frustum(10, 5, Tan10), both.Volume, 6);
    }

    [Fact]
    public async Task A_hole_in_a_tapered_profile_leans_the_other_way()
    {
        // A disc of radius 10 with a hole of radius 4: the outside narrows, the hole widens, as a moulded part's do.
        // A ring, the small disc cut from the large (a sketch with a circle in a circle has the inner disc as a face too).
        var (outer, inner) = (Disc(10), Disc(4));
        var ring = Node("op.cut", ("target", Ref(outer)), ("tool", Ref(inner)));
        var tapered = PartOf(await Last(outer, inner, ring, Distance(ring, 5, 10)));
        Assert.Equal(Cone(10, 5, Tan10) - Cone(4, 5, -Tan10), tapered.Volume, 6);
    }

    [Fact]
    public async Task A_tapered_pocket_narrows_going_into_the_material()
    {
        // A square pocket 5 deep in the top of a box 40 × 40 × 20, its walls leaning in 10°.
        var box = Box(40, 40, 20).Named("block");
        var square = Rect(10, 10).WithArgument("plane", PlaneOf("XY", 10));
        var pocket = PartOf(await Last(box, square, Distance(square, 5, 10, result: "cut", target: box)));
        Assert.Equal(32000 - Frustum(10, 5, Tan10), pocket.Volume, 6);

        // Through, tapered: the same lean right through.
        var through = PartOf(await Last(box, square, Through(square, "cut", box, taper: 5)));
        var tan5 = Math.Tan(5 * Math.PI / 180);
        Assert.Equal(32000 - Frustum(10, 20, tan5), through.Volume, 4);
    }

    [Fact]
    public async Task A_taper_that_closes_the_profile_is_refused_saying_how_far_each_side_moves()
    {
        var square = Rect(10, 10);
        var closed = ErrorOf(await Last(square, Distance(square, 10, 45)));
        Assert.Equal(BuiltIn.TaperCloses, closed.Code);
        // A 10 mm square at 45°: each side meets the middle 5 mm along.
        Assert.Contains("the profile, or a part of it, narrows to nothing 5 mm along", closed.Message, StringComparison.Ordinal);
        Assert.Equal("Make the taper at most 26.56°, or the Distance at most 4.99 mm.", closed.Try);
    }

    [Fact]
    public async Task A_zero_taper_is_the_extrusion_it_always_was()
    {
        // Left out or written in at 0°, the same solid as Kerf's plain extrusion, with its record.
        var square = Rect(10, 20);
        var plain = PartOf(await Last(square, Node("op.extrude", ("profile", Ref(square)), ("distance", Mm(7)))));
        var zero = PartOf(await Last(square, Distance(square, 7, 0)));
        Assert.Equal(1400, plain.Volume, 9);
        Assert.Equal(plain.Volume, zero.Volume);
        Assert.NotNull(zero.History);
    }

    // ----- What the made-by step gives

    [Fact]
    public async Task A_tapered_extrusion_drafted_or_ruled_is_named_by_what_it_made_and_one_both_ways_says_it_cant()
    {
        // Kerf 0.10.0-offline.5 keeps a record of a tapered extrusion whose sides it drafts (its decision 32710): made a new
        // solid from a sketch, all six of its faces are the extrusion's, as an untapered one's are. It had none.
        var square = Rect(10, 10);
        var tapered = Distance(square, 5, 10).Named("boss");
        var made = Node("select.faces", ("select", new Selector(Selects.Faces, Ref(tapered), SelectorSteps.Of([new MadeByStep(Ref(tapered))]), null)));
        Assert.Equal(6, Assert.IsType<FacesValue>(await Last(square, tapered, made)).Count);

        // An ellipse's curve, which offline.5 lofted, with no record: offline.6 rules its side exactly and keeps the record
        // (its decision 3211). The side of its one closed edge is two faces meeting along a smooth ruling (decision 3214),
        // so with its two ends it made four.
        var oval = Kerf.Swarf.Core.Sketching.SketchNodes.Create("ellipse oval (0, 0) (20, 0) 5\nfix oval");
        var ruled = Distance(oval, 4, 5).Named("ruled");
        var sides = Node("select.faces", ("select", new Selector(Selects.Faces, Ref(ruled), SelectorSteps.Of([new MadeByStep(Ref(ruled))]), null)));
        Assert.Equal(4, Assert.IsType<FacesValue>(await Last(oval, ruled, sides)).Count);

        // Tapered both ways (Symmetric), its two halves fused, Kerf keeps none, which is said.
        var both = Node("op.extrude", ("profile", Ref(oval)), ("distance", Mm(4)), ("extent", Choice("symmetric")), ("taper", Deg(5)), ("result", Choice("new"))).Named("both");
        var unmade = Node("select.faces", ("select", new Selector(Selects.Faces, Ref(both), SelectorSteps.Of([new MadeByStep(Ref(both))]), null)));
        var error = ErrorOf(await Last(oval, both, unmade));
        Assert.Equal(SwarfSteps.MadeByUnrecorded, error.Code);
        Assert.Contains("Kerf keeps no record", error.Message, StringComparison.Ordinal);
        Assert.Contains("a taper Kerf had to loft or made both ways", error.Try, StringComparison.Ordinal);

        // A square tapered both ways, which Kerf drafts: none either.
        var drafted = Node("op.extrude", ("profile", Ref(square)), ("distance", Mm(4)), ("extent", Choice("symmetric")), ("taper", Deg(5)), ("result", Choice("new"))).Named("drafted");
        var none = Node("select.faces", ("select", new Selector(Selects.Faces, Ref(drafted), SelectorSteps.Of([new MadeByStep(Ref(drafted))]), null)));
        Assert.Equal(SwarfSteps.MadeByUnrecorded, ErrorOf(await Last(square, drafted, none)).Code);
    }

    [Fact]
    public async Task What_an_extrusion_through_made_can_be_named_and_up_to_a_face_as_a_new_solid_says_it_cant()
    {
        // Up to a face is the prism split by the face, and Kerf keeps the split's record only inside its own operations:
        // as a new solid, what it made can't be named, and that is said. Joined or cut, the Boolean's record names it.
        var (box, tilted, slab) = Slab();
        var square = Rect(10, 10);
        var boss = UpTo(square, Select("select.faces", Ref(slab), ".Near(0, 0, 15)")).Named("boss");
        var made = Node("select.faces", ("select", new Selector(Selects.Faces, Ref(boss), SelectorSteps.Of([new MadeByStep(Ref(boss))]), null)));
        Assert.Equal(SwarfSteps.MadeByUnrecorded, ErrorOf(await Last(box, tilted, slab, square, boss, made)).Code);

        var block = Box(40, 40, 20).Named("block");
        var top = Rect(10, 10).WithArgument("plane", PlaneOf("XY", 10));
        var hole = Through(top, "cut", block).Named("hole");
        var walls = Node("select.faces", ("select", new Selector(Selects.Faces, Ref(hole), SelectorSteps.Of([new MadeByStep(Ref(hole))]), null)));
        Assert.Equal(4, Assert.IsType<FacesValue>(await Last(block, top, hole, walls)).Count); // the square hole's four walls
    }
}
