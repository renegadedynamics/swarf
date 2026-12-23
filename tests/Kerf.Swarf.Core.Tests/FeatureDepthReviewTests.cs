using System.Reflection;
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

/// <summary>
/// The review of phase 3's feature depth (21 November 2026), case by case, each with its figures worked by hand: Up to a
/// face judged by the face itself, never by corners; the first face into a solid from a sketch on it, and a face in the
/// middle; a taper that closes a round profile or a hole, caught before Kerf is asked; Through judged by the material in
/// line, not a box; a chamfer too long said by the figure that doesn't fit; and every refusal thrown by the exported code
/// with its code.
/// </summary>
public sealed class FeatureDepthReviewTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<Value> Last(params Node[] nodes) => (await new Evaluator().Evaluate(Graph.Of(nodes), Token))[nodes[^1].Id];

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private static ErrorValue ErrorOf(Value v) => v as ErrorValue ?? throw new Xunit.Sdk.XunitException($"Not an error: {v}");

    private static Node UpTo(Node profile, Selector face, string result = "new", Node? target = null)
    {
        var node = Node("op.extrude", ("profile", Ref(profile)), ("extent", Choice(BuiltIn.UpToFace)), ("face", face), ("result", Choice(result)));
        return target is null ? node : node.WithArgument("target", Ref(target));
    }

    private static Node Distance(Node profile, double distance, double taper, string extent = "distance", string result = "new", Node? target = null)
    {
        var node = Node("op.extrude", ("profile", Ref(profile)), ("distance", Mm(distance)), ("extent", Choice(extent)), ("taper", Deg(taper)), ("result", Choice(result)));
        return target is null ? node : node.WithArgument("target", Ref(target));
    }

    private static Node Through(Node profile, string result, Node target, double taper = 0) =>
        Node("op.extrude", ("profile", Ref(profile)), ("extent", Choice("through")), ("taper", Deg(taper)), ("result", Choice(result)), ("target", Ref(target)));

    private static Node Moved(Node shape, double x, double y, double z) => Node("op.move", ("shape", Ref(shape)), ("by", Vector(x, y, z)));

    // A ring: a disc of radius r with a hole of radius h, the small disc cut from the large.
    private static Node[] Ring(double r, double h)
    {
        var (outer, inner) = (Disc(r), Disc(h));
        return [outer, inner, Node("op.cut", ("target", Ref(outer)), ("tool", Ref(inner)))];
    }

    // ----- B1: the far end judged over every face, never by its corners

    [Theory]
    [InlineData("op.chamfer")]
    [InlineData("op.fillet")]
    public async Task A_disc_partly_under_a_chamfer_or_a_round_beside_the_face_is_refused(string edge)
    {
        // A slab 40 × 40 × 4, its bottom at z = 18, its bottom edge at x = -20 bevelled or rounded 3 mm; a disc of radius 5
        // at (-14.5, 0) reaches x = -19.5, under the bevel, so the bottom face doesn't lie across all of it.
        var box = Box(40, 40, 4);
        var slab = Moved(box, 0, 0, 20);
        var edges = Select("select.edges", Ref(slab), ".GroupBy(Axis.Z).First().GroupBy(Axis.X).First()");
        var worked = edge == "op.chamfer" ? Node("op.chamfer", ("edges", edges), ("length", Mm(3))) : Node("op.fillet", ("edges", edges), ("radius", Mm(3)));
        var disc = Disc(5);
        var placed = Moved(disc, -14.5, 0, 0);
        var refused = ErrorOf(await Last(box, slab, worked, disc, placed, UpTo(placed, Select("select.faces", Ref(worked), ".Near(0, 0, 10)"))));
        Assert.Equal(BuiltIn.UpToPastTheFace, refused.Code);

        // Clear of the edge, the boss ends on the bottom: π × 25 × 18.
        var clear = Moved(disc, -10, 0, 0);
        Assert.Equal(Math.PI * 25 * 18, PartOf(await Last(box, slab, worked, disc, clear, UpTo(clear, Select("select.faces", Ref(worked), ".Near(0, 0, 10)")))).Volume, 6);
    }

    // ----- B2: the first face into the material, and a face in the middle

    [Fact]
    public async Task A_cut_from_a_block_top_goes_down_to_the_ceiling_of_the_void_inside()
    {
        // A 40 mm cube (z from -20 to 20) with a closed 20 mm void (z from -10 to 10); a 4 × 4 square on its top, cut down
        // to the void's ceiling: 4 × 4 × 10 = 160 more taken away.
        var cube = Box(40, 40, 40);
        var hollow = Box(20, 20, 20);
        var block = Node("op.cut", ("target", Ref(cube)), ("tool", Ref(hollow))).Named("block");
        var square = Rect(4, 4).WithArgument("plane", PlaneOf("XY", 20));
        var cut = PartOf(await Last(cube, hollow, block, square, UpTo(square, Select("select.faces", Ref(block), ".Near(0, 0, 11)"), "cut", block)));
        Assert.Equal(64000 - 8000 - 160, cut.Volume, 6);

        // The void's floor, beyond the ceiling: a new solid from the top to it, 4 × 4 × 30.
        var down = PartOf(await Last(cube, hollow, block, square, UpTo(square, Select("select.faces", Ref(block), ".Near(0, 0, -11)"))));
        Assert.Equal(480, down.Volume, 6);
    }

    [Fact]
    public async Task A_window_is_cut_through_a_cup_wall_up_to_its_inside_face()
    {
        // A box 40 × 40 × 20 centred on the origin, shelled 2 mm inside, its top open: a 6 × 6 square on the outside of the
        // +X wall (drawn about the origin's place on that face's plane, the wall's middle), cut up to the wall's inside
        // face, takes 6 × 6 × 2 = 72.
        var box = Box(40, 40, 20);
        var cup = Node("op.shell", ("openings", Select("select.faces", Ref(box), ".GroupBy(Axis.Z).Last()")), ("thickness", Mm(2))).Named("cup");
        var square = Rect(6, 6).WithArgument("plane", Select("select.faces", Ref(cup), ".GroupBy(Axis.X).Last()"));
        var before = PartOf(await Last(box, cup)).Volume;
        var cut = PartOf(await Last(box, cup, square, UpTo(square, Select("select.faces", Ref(cup), ".Near(17, 0, 0)"), "cut", cup)));
        Assert.Equal(before - 72, cut.Volume, 6);
    }

    [Fact]
    public async Task A_face_along_the_way_is_not_in_the_way_and_the_sound_cases_keep_their_volumes()
    {
        // A block's side, parallel to the profile's normal: not reached, never "wider than the face".
        var box = Box(40, 40, 4);
        var block = Moved(box, 0, 0, 20);
        var square = Rect(10, 10);
        var along = ErrorOf(await Last(box, block, square, UpTo(square, Select("select.faces", Ref(block), ".GroupBy(Axis.X).Last()"))));
        Assert.Equal(BuiltIn.UpToNotReached, along.Code);
        Assert.Contains("along the way the profile goes", along.Message, StringComparison.Ordinal);

        // Flat, 18 up: 1800; from inside a sphere of radius 20, a 6 × 6 square up to its face.
        Assert.Equal(1800, PartOf(await Last(box, block, square, UpTo(square, Select("select.faces", Ref(block), ".GroupBy(Axis.Z).First()")))).Volume, 6);
        var ball = Node("part.sphere", ("diameter", Mm(40)), ("align", Choice("centre")));
        var small = Rect(6, 6);
        Assert.Equal(714.5713, PartOf(await Last(ball, small, UpTo(small, Select("select.faces", Ref(ball), "")))).Volume, 3);
    }

    [Fact]
    public async Task A_boss_up_to_a_cylinders_side_and_a_spheres_underside_ends_on_the_curve()
    {
        // A rod of diameter 16 lying along X, 20 up: under a 10 × 10 square the boss is 20 - √(64 - y²) tall, so its
        // volume is 10 (200 - ∫ √(64 - y²) dy over -5..5) = 10 (200 - 5√39 - 64 asin(5/8)).
        var cylinder = Node("part.cylinder", ("diameter", Mm(16)), ("height", Mm(40)), ("align", Choice("centre")));
        var lying = Node("op.rotate", ("shape", Ref(cylinder)), ("axis", AxisOf("Y")), ("angle", Deg(90)));
        var rod = Moved(lying, 0, 0, 20);
        var square = Rect(10, 10);
        var expected = 10 * (200 - 5 * Math.Sqrt(39) - 64 * Math.Asin(5.0 / 8));
        Assert.Equal(expected, PartOf(await Last(cylinder, lying, rod, square, UpTo(square, Select("select.faces", Ref(rod), ".Where(GeomType.Cylinder)")))).Volume, 4);

        // A ball of diameter 30 centred 30 up: the boss under it is 30 - √(225 - x² - y²) tall, summed numerically.
        var sphere = Node("part.sphere", ("diameter", Mm(30)), ("align", Choice("centre")));
        var ball = Moved(sphere, 0, 0, 30);
        var sum = 0.0;
        const int steps = 400;
        for (var i = 0; i < steps; i++)
        {
            for (var j = 0; j < steps; j++)
            {
                var (x, y) = (-5 + 10 * (i + 0.5) / steps, -5 + 10 * (j + 0.5) / steps);
                sum += 30 - Math.Sqrt(225 - x * x - y * y);
            }
        }

        Assert.Equal(sum * 100 / (steps * steps), PartOf(await Last(sphere, ball, square, UpTo(square, Select("select.faces", Ref(ball), "")))).Volume, 2);
    }

    // ----- B3: a taper that closes, caught before Kerf is asked

    [Fact]
    public async Task A_disc_tapered_past_its_centre_is_refused_with_the_most_that_fits()
    {
        // A disc of radius 5 at 45°: it closes 5 mm along. Kerf would give a valid hourglass.
        var disc = Disc(5);
        var closed = ErrorOf(await Last(disc, Distance(disc, 6, 45)));
        Assert.Equal(BuiltIn.TaperCloses, closed.Code);
        Assert.Contains("the profile, or a part of it, narrows to nothing 5 mm along", closed.Message, StringComparison.Ordinal);
        Assert.Equal("Make the taper at most 39.8°, or the Distance at most 4.99 mm.", closed.Try);

        // Each figure it gives works when typed.
        Assert.IsType<PartValue>(await Last(disc, Distance(disc, 6, 39.8)));
        Assert.IsType<PartValue>(await Last(disc, Distance(disc, 4.99, 45)));
    }

    [Theory]
    [InlineData(10, 4, 45, 4, "distance", "a hole runs into the edge or another hole 3 mm along")]
    [InlineData(10, 4, -45, 5, "distance", "a hole closes 4 mm along")]
    [InlineData(10, 4, 45, 8, "symmetric", "a hole runs into the edge or another hole 3 mm along")]
    public async Task A_ring_whose_taper_closes_its_hole_or_meets_it_is_refused(double r, double h, double taper, double distance, string extent, string said)
    {
        var ring = Ring(r, h);
        var closed = ErrorOf(await Last([.. ring, Distance(ring[^1], distance, taper, extent)]));
        Assert.Equal(BuiltIn.TaperCloses, closed.Code);
        Assert.Contains(said, closed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_square_ring_and_a_tapered_pocket_that_would_meet_are_refused_and_a_short_one_is_made()
    {
        // A square 20 with a square hole 8: at 45° the outside moves in and the hole out, and they meet 3 mm along.
        var outer = Rect(20, 20);
        var inner = Rect(8, 8);
        var ring = Node("op.cut", ("target", Ref(outer)), ("tool", Ref(inner)));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last(outer, inner, ring, Distance(ring, 4, 45))).Code);

        // The round ring cut 4 deep into a block at 45°: the same, as a pocket.
        var block = Box(40, 40, 10).Named("block");
        var rings = Ring(10, 4);
        var placed = Node("op.move", ("shape", Ref(rings[^1])), ("by", Vector(0, 0, 5)));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last([block, .. rings, placed, Distance(placed, 4, 45, result: "cut", target: block)])).Code);

        // 2.9 mm along, the round ring stays whole: a ring of cones, the outside narrowing and the hole widening.
        var tan = 1.0;
        var made = PartOf(await Last([.. rings, Distance(rings[^1], 2.9, 45)]));
        double Cone(double radius, double height, double t) => Math.PI * height / 3 * (radius * radius + radius * (radius - height * t) + (radius - height * t) * (radius - height * t));
        Assert.Equal(Cone(10, 2.9, tan) - Cone(4, 2.9, -tan), made.Volume, 4);
    }

    // ----- The re-review: faces that grow into each other, Symmetric's figures, Through's overshoot

    // Two 4 × 4 squares side by side, 1 mm apart, as one sketch of two faces.
    private static Node[] TwoSquares(double gap = 1)
    {
        var (left, right) = (Rect(4, 4), Rect(4, 4));
        var (l, r) = (Moved(left, -(2 + gap / 2), 0, 0), Moved(right, 2 + gap / 2, 0, 0));
        return [left, right, l, r, Node("op.join", ("target", Ref(l)), ("tool", Ref(r)))];
    }

    [Fact]
    public async Task Faces_that_a_negative_taper_grows_into_each_other_are_refused_with_figures_that_work()
    {
        // Leaning out 45° over 0.8 mm, each square grows 0.8 mm a side: they meet 0.5 mm along. Kerf would give two
        // overlapping solids, valid, as one part.
        var two = TwoSquares();
        var refused = ErrorOf(await Last([.. two, Distance(two[^1], 0.8, -45)]));
        Assert.Equal(BuiltIn.TaperCloses, refused.Code);
        Assert.Contains("run into each other 0.5 mm along", refused.Message, StringComparison.Ordinal);
        Assert.Equal("Make the taper at most -32°, or the Distance at most 0.49 mm.", refused.Try);
        Assert.IsType<PartValue>(await Last([.. two, Distance(two[^1], 0.8, -32)]));
        Assert.IsType<PartValue>(await Last([.. two, Distance(two[^1], 0.49, -45)]));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last([.. two, Distance(two[^1], 0.5, -45)])).Code); // a hair more

        // Leaning in, they draw apart: made, as two solids.
        Assert.Equal(2, PartOf(await Last([.. two, Distance(two[^1], 0.8, 45)])).Solids().Count);
    }

    // ----- The third round: one judge, with Kerf's own (mitred) corners

    [Fact]
    public async Task Squares_whose_square_corners_meet_leaning_out_are_refused_at_their_true_limit()
    {
        // Four 4 × 4 squares centred at (±3, ±3): 2 apart, so leaning out their mitred sides meet 1 mm out, where rounded
        // corners would meet only at √2. At 45°, a Distance of 1 is the limit.
        var parts = new List<Node>();
        Node? joined = null;
        foreach (var (x, y) in new[] { (-3.0, -3.0), (3.0, -3.0), (-3.0, 3.0), (3.0, 3.0) })
        {
            var square = Rect(4, 4);
            var moved = Moved(square, x, y, 0);
            parts.AddRange([square, moved]);
            if (joined is null)
            {
                joined = moved;
            }
            else
            {
                joined = Node("op.join", ("target", Ref(joined)), ("tool", Ref(moved)));
                parts.Add(joined);
            }
        }

        Node[] With(double distance, double taper) => [.. parts, Distance(joined!, distance, taper)];
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last(With(1.2, -45))).Code);
        var refused = ErrorOf(await Last(With(1.6, -45)));
        Assert.Contains("run into each other 1 mm along", refused.Message, StringComparison.Ordinal);
        Assert.Equal("Make the taper at most -32°, or the Distance at most 0.99 mm.", refused.Try);
        Assert.IsType<PartValue>(await Last(With(0.99, -45)));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last(With(1.0, -45))).Code);
        Assert.IsType<PartValue>(await Last(With(1.6, -32)));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last(With(1.6, -32.01))).Code);
    }

    [Fact]
    public async Task A_turned_hole_whose_point_pierces_the_edge_is_refused_at_its_true_limit()
    {
        // A 20 × 20 square with a 4 × 4 hole turned 45°, its point 2 mm from the right edge. Leaning in 45°, the outside
        // moves in by d and the hole's mitred point out by d√2: they meet at d = 2 / (1 + √2) = 0.8284.
        var outer = Rect(20, 20);
        var hole = Rect(4, 4);
        var turned = Node("op.rotate", ("shape", Ref(hole)), ("axis", AxisOf("Z")), ("angle", Deg(45)));
        var placed = Moved(turned, 8 - 2 * Math.Sqrt(2), 0, 0);
        var ring = Node("op.cut", ("target", Ref(outer)), ("tool", Ref(placed)));
        Node[] With(double distance, double taper) => [outer, hole, turned, placed, ring, Distance(ring, distance, taper)];
        var refused = ErrorOf(await Last(With(0.9, 45)));
        Assert.Contains("a hole runs into the edge or another hole 0.83 mm along", refused.Message, StringComparison.Ordinal);
        Assert.Equal("Make the taper at most 42.62°, or the Distance at most 0.82 mm.", refused.Try);
        Assert.IsType<PartValue>(await Last(With(0.82, 45)));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last(With(0.83, 45))).Code);
        Assert.IsType<PartValue>(await Last(With(0.9, 42.62)));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last(With(0.9, 42.63))).Code);
    }

    // ----- The fourth round: the outline must keep its shape, and a second guard by volume

    // The faces the last of these nodes gives, a sketch's.
    private static async Task<IReadOnlyList<Kerf.Topology.Face>> FacesOf(Node[] nodes) => ((SketchValue)await Last(nodes)).Sketch.Faces();

    // A closed outline of lines through the points, each fixed where it is drawn.
    private static Node Outline(params (double X, double Y)[] at)
    {
        var lines = new List<string>();
        for (var k = 0; k < at.Length; k++)
        {
            var (p, q) = (at[k], at[(k + 1) % at.Length]);
            lines.Add(FormattableString.Invariant($"line l{k} ({p.X}, {p.Y}) ({q.X}, {q.Y})"));
        }

        for (var k = 0; k < at.Length; k++)
        {
            lines.Add($"coincident l{k}.end l{(k + 1) % at.Length}.start");
            lines.Add($"fix l{k}.start");
        }

        return Sketch(string.Join("\n", lines));
    }

    // A 20 × 20 square with a slot 2 wide and 10 deep cut in from its right side: leaning out, the slot's walls meet at 1.
    private static Node CShape() => Outline((-10, -10), (10, -10), (10, -1), (0, -1), (0, 1), (10, 1), (10, 10), (-10, 10));

    // A 20 × 10 "house": its top corners cut off at 45°, leaving a 2 mm top and two 1 mm sides. Leaning in, the 1 mm
    // sides shrink to nothing at 1 / (1 + √2) / ... = 0.7071 along at 45°.
    private static Node House() => Outline((-10, 0), (10, 0), (10, 1), (1, 10), (-1, 10), (-10, 1));

    [Fact]
    public async Task A_slot_whose_walls_meet_leaning_out_is_refused_where_the_outline_changes_shape()
    {
        var c = CShape();
        foreach (var distance in new[] { 1.5, 3.0 })
        {
            var refused = ErrorOf(await Last(c, Distance(c, distance, -45)));
            Assert.Equal(BuiltIn.TaperCloses, refused.Code);
            Assert.Contains("a gap in the profile closes", refused.Message, StringComparison.Ordinal);
            Assert.Contains(" 1 mm along", refused.Message, StringComparison.Ordinal);
            Assert.Contains("Swarf can't yet taper past where the profile changes shape", refused.Message, StringComparison.Ordinal);
        }

        var at = ErrorOf(await Last(c, Distance(c, 1.5, -45)));
        Assert.Equal("Make the taper at most -33.69°, or the Distance at most 0.99 mm.", at.Try);
        Assert.IsType<PartValue>(await Last(c, Distance(c, 0.99, -45)));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last(c, Distance(c, 1.0, -45))).Code);
        Assert.IsType<PartValue>(await Last(c, Distance(c, 1.5, -33.69)));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last(c, Distance(c, 1.5, -33.7))).Code);
    }

    [Fact]
    public async Task A_house_whose_short_sides_shrink_to_nothing_leaning_in_is_refused_saying_where()
    {
        var house = House();
        foreach (var distance in new[] { 2.0, 3.0, 3.5 })
        {
            var refused = ErrorOf(await Last(house, Distance(house, distance, 45)));
            Assert.Equal(BuiltIn.TaperCloses, refused.Code);
            Assert.Contains("an edge of the profile shrinks to nothing near (", refused.Message, StringComparison.Ordinal);
            Assert.Contains("0.71 mm along", refused.Message, StringComparison.Ordinal);
        }

        var two = ErrorOf(await Last(house, Distance(house, 2, 45)));
        Assert.Equal("Make the taper at most 19.47°, or the Distance at most 0.7 mm.", two.Try);
        Assert.IsType<PartValue>(await Last(house, Distance(house, 0.7, 45)));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last(house, Distance(house, 0.71, 45))).Code);
        Assert.IsType<PartValue>(await Last(house, Distance(house, 2, 19.47)));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last(house, Distance(house, 2, 19.48))).Code);
    }

    [Fact]
    public async Task Kerfs_own_finding_that_the_outline_changes_shape_is_said_in_Swarfs_words_with_its_figure()
    {
        // The C leaning out 45° over 1.5 mm, Swarf's rule in the plane off: Kerf 0.10.0-offline.4 refuses it itself
        // (modeling.taper-changes-shape), its slot's side shrinking away 1 mm along. Said as Swarf says a taper that changes
        // shape, Kerf's figure in the words and what to try, Kerf's own words the detail.
        var faces = await FacesOf([CShape()]);
        FeatureDepth.Probing.Value = new FeatureDepth.Probe { NoShapeRule = true };
        try
        {
            var refused = Assert.Throws<Refused>(() => FeatureDepth.Tapered(faces, 1.5, false, -45));
            Assert.Equal(BuiltIn.TaperCloses, refused.Code);
            Assert.StartsWith("A taper of -45° over a Distance of 1.5 mm can't be made: the profile's outline changes shape 1 mm along", refused.Said, StringComparison.Ordinal);
            // Tried before it is said: 1 mm itself isn't made, where the slot's side is just gone.
            Assert.Equal("Make the Distance at most 0.99 mm, or the taper smaller.", refused.Try);
            Assert.NotNull(refused.Detail);
            Assert.DoesNotContain(refused.Detail!, refused.Said, StringComparison.Ordinal);
        }
        finally
        {
            FeatureDepth.Probing.Value = null;
        }
    }

    [Fact]
    public async Task With_the_first_rule_off_the_volume_guard_or_Kerfs_own_check_catches_them_and_a_curved_one()
    {
        // A keyhole: a disc of radius 5 with a stub 2 wide and 9 long below it, lines and arcs, which Kerf drafts. Leaning
        // in, the stub's end shrinks to nothing 1 mm along; past it, Kerf builds a solid that crosses itself.
        var disc = Disc(5);
        var bar = Rect(2, 12);
        var stub = Moved(bar, 0, -8, 0);
        var keyhole = Node("op.join", ("target", Ref(disc)), ("tool", Ref(stub)));
        var cases = new (Node[] Nodes, double Distance, double Taper)[]
        {
            ([CShape()], 1.5, -45), ([House()], 2, 45),
        };

        // The rule is switched off for this test's own calls only (the probe flows with them, never into another test's).
        foreach (var (nodes, distance, taper) in cases)
        {
            var faces = await FacesOf(nodes);
            FeatureDepth.Probing.Value = new FeatureDepth.Probe { NoShapeRule = true };
            try
            {
                // From Kerf 0.10.0-offline.4, Kerf's own taper check may refuse first, where its outline changes shape
                // (modeling.taper-changes-shape, how far along as its bound): either way refused, never built.
                var refused = Assert.Throws<Refused>(() => FeatureDepth.Tapered(faces, distance, false, taper));
                Assert.Equal(BuiltIn.TaperCloses, refused.Code);
                Assert.True(refused.Said.Contains("the tapered solid Kerf built isn't the one the profile describes", StringComparison.Ordinal) ||
                            refused.Said.Contains("the profile's outline changes shape ", StringComparison.Ordinal), refused.Said);
            }
            finally
            {
                FeatureDepth.Probing.Value = null;
            }
        }

        // The curved one, with the rule off: Kerf can't build it past where the stub's end goes, which is said. A disc with a
        // bite out of it, two arcs meeting at two corners, keeps its shape leaning in, and the guard passes it: its corners
        // move along curves, which the guard's finer sum follows.
        var curvedFaces = await FacesOf([disc, bar, stub, keyhole]);
        FeatureDepth.Probing.Value = new FeatureDepth.Probe { NoShapeRule = true };
        try
        {
            Assert.Equal(BuiltIn.TaperCloses, Assert.Throws<Refused>(() => FeatureDepth.Tapered(curvedFaces, 1.5, false, 45)).Code);
        }
        finally
        {
            FeatureDepth.Probing.Value = null;
        }

        var (whole, bit) = (Disc(10), Disc(3));
        var bitten = Moved(bit, 8, 0, 0);
        var bite = Node("op.cut", ("target", Ref(whole)), ("tool", Ref(bitten)));
        Assert.IsType<PartValue>(await Last(whole, bit, bitten, bite, Distance(bite, 3, 45)));

        // With the first rule on, the curved one is refused by it, where the stub's end goes.
        Assert.Contains("the profile's outline changes shape near (0, -13, 0) mm, 1 mm along", ErrorOf(await Last(disc, bar, stub, keyhole, Distance(keyhole, 1.5, 45))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refusal_builds_the_profile_at_most_three_times_and_an_accepted_taper_once()
    {
        // Counted on the calls themselves, as the probe flows with them.
        async Task<int> Builds(Node[] nodes, double distance, double taper)
        {
            var faces = await FacesOf(nodes);
            var probe = new FeatureDepth.Probe();
            FeatureDepth.Probing.Value = probe;
            try
            {
                try
                {
                    FeatureDepth.Tapered(faces, distance, false, taper);
                }
                catch (Refused)
                {
                }

                return probe.Builds;
            }
            finally
            {
                FeatureDepth.Probing.Value = null;
            }
        }

        Assert.InRange(await Builds([CShape()], 1.5, -45), 0, FeatureDepth.MostBuilds);
        Assert.InRange(await Builds([House()], 3, 45), 0, FeatureDepth.MostBuilds);
        Assert.InRange(await Builds(Ring(10, 4), 4, 45), 0, FeatureDepth.MostBuilds);
        Assert.InRange(await Builds([Disc(5)], 6, 45), 0, FeatureDepth.MostBuilds);
        Assert.InRange(await Builds(TwoSquares(), 0.8, -45), 0, FeatureDepth.MostBuilds);
        Assert.Equal(1, await Builds([Disc(5)], 2, 10));
    }

    // ----- The fifth round: Through's advice, the guard knowing its own error, and the words

    // A refusal's advice, each figure typed back: accepted; a hundredth more, refused. A refusal must give figures.
    private static async Task AdviceHolds(Node[] nodes, double distance, double taper, string extent = "distance")
    {
        Node With(double d, double t) => Distance(nodes[^1], d, t, extent);
        var refused = ErrorOf(await Last([.. nodes, With(distance, taper)]));
        Assert.Equal(BuiltIn.TaperCloses, refused.Code);
        var most = System.Text.RegularExpressions.Regex.Match(refused.Try!, @"taper at most (-?[0-9.]+)°");
        var far = System.Text.RegularExpressions.Regex.Match(refused.Try!, @"Distance at most ([0-9.]+) mm");
        Assert.True(most.Success && far.Success, refused.Message + " | " + refused.Try);
        var t = double.Parse(most.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var d = double.Parse(far.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.IsType<PartValue>(await Last([.. nodes, With(distance, t)]));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last([.. nodes, With(distance, t + Math.Sign(t) * 0.01)])).Code);
        Assert.IsType<PartValue>(await Last([.. nodes, With(d, taper)]));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last([.. nodes, With(d + 0.01, taper)])).Code);
    }

    [Fact]
    public async Task Through_a_plate_accepts_the_taper_it_advises_whether_it_closes_just_past_or_just_short_of_the_far_face()
    {
        // A 10 × 10 square through a 6 mm plate at 45°: it closes 5 mm along, inside the plate. Advised 39.8°, which
        // closes 0.0003 mm past the far face (the extra past it shrinks to fit), accepted: the plate less the frustum.
        var plate = Box(100, 100, 6).Named("plate");
        var square = Rect(10, 10).WithArgument("plane", PlaneOf("XY", 3));
        var refused = ErrorOf(await Last(plate, square, Through(square, "cut", plate, 45)));
        Assert.Equal("Make the taper at most 39.8°.", refused.Try);
        var tan = Math.Tan(39.8 * Math.PI / 180);
        var b = 10 - 12 * tan;
        var cut = PartOf(await Last(plate, square, Through(square, "cut", plate, 39.8)));
        Assert.Equal(60000 - 6.0 / 3 * (100 + b * b + 10 * b), cut.Volume, 3);
        // 39.81° closes 0.0004 mm short of the far face: refused.
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last(plate, square, Through(square, "cut", plate, 39.81))).Code);
    }

    // The overlap of two discs of radius 5 centred 6 apart: a lens, its corners where the arcs meet.
    private static Node[] Lens()
    {
        var (left, right) = (Disc(5), Disc(5));
        var (l, r) = (Moved(left, -3, 0, 0), Moved(right, 3, 0, 0));
        return [left, right, l, r, Node("op.intersect", ("target", Ref(l)), ("tool", Ref(r)))];
    }

    // The lens shrunk by s is the overlap of discs of radius 5 - s, the same centres; integrated along the length.
    private static double LensVolume(double distance)
    {
        static double Area(double radius) => radius <= 3 ? 0 : 2 * radius * radius * Math.Acos(3 / radius) - 6 * Math.Sqrt(radius * radius - 9);
        const int steps = 2000;
        var sum = 0.0;
        for (var k = 0; k <= steps; k++)
        {
            sum += (k == 0 || k == steps ? 1 : k % 2 == 1 ? 4 : 2) * Area(5 - distance * k / steps);
        }

        return distance / (3 * steps) * sum;
    }

    [Fact]
    public async Task A_lens_tapered_is_accepted_with_its_true_volume_and_refused_past_its_close_with_figures()
    {
        var lens = Lens();
        foreach (var distance in new[] { 0.5, 1.5, 1.9 })
        {
            var made = Assert.IsType<PartValue>(await Last([.. lens, Distance(lens[^1], distance, 45)]));
            Assert.Equal(LensVolume(distance), made.Part.Volume, 4);
            Assert.DoesNotContain(made.Warnings, w => w.Code == BuiltIn.TaperUnchecked);
        }

        await AdviceHolds(lens, 2.1, 45);
    }

    // The upper half of a disc of radius 10: an arc and a straight side meeting at two corners.
    private static Node[] HalfDisc()
    {
        var (disc, bar) = (Disc(10), Rect(20, 10));
        var upper = Moved(bar, 0, 5, 0);
        return [disc, bar, upper, Node("op.intersect", ("target", Ref(disc)), ("tool", Ref(upper)))];
    }

    [Fact]
    public async Task A_half_disc_leaning_in_is_advised_and_leaning_out_where_the_draft_fails_is_ruled_exactly()
    {
        var half = HalfDisc();
        await AdviceHolds(half, 4, 60);

        // Leaning out 60° over 5.5 mm its corners are kept, but Kerf's draft fails. Kerf 0.10.0-offline.5 lofted it, 1.04%
        // short, and refused it; offline.6 rules its sides exactly (its decisions 3208 to 3211: the arc's side a cone, the
        // line's a plane), so it is built, clean, at the taper's 2781.636 mm³, the figure the refusal gave and Swarf's guard
        // checks.
        var made = Assert.IsType<PartValue>(await Last([.. half, Distance(half[^1], 5.5, -60)]));
        Assert.Empty(made.Warnings);
        Assert.Equal(2781.636, made.Part.Volume, 3);
    }

    [Fact]
    public async Task A_disc_with_eight_bumps_and_a_half_disc_through_a_plate_give_figures_that_hold()
    {
        var parts = new List<Node> { Disc(10) };
        Node joined = parts[0];
        for (var k = 0; k < 8; k++)
        {
            var bump = Disc(2);
            var placed = Moved(bump, 10 * Math.Cos(k * Math.PI / 4), 10 * Math.Sin(k * Math.PI / 4), 0);
            joined = Node("op.join", ("target", Ref(joined)), ("tool", Ref(placed)));
            parts.AddRange([bump, placed, joined]);
        }

        var bumpy = await Last([.. parts, Distance(joined, 1, 45)]);
        if (bumpy is ErrorValue)
        {
            await AdviceHolds([.. parts], 1, 45);
        }

        // A half disc cut through a 12 mm plate at 40°: refused with a taper that, typed, is accepted.
        var plate = Box(60, 60, 12).Named("plate");
        var half = HalfDisc();
        var placedHalf = Node("op.move", ("shape", Ref(half[^1])), ("by", Vector(0, 0, 6)));
        var through = ErrorOf(await Last([plate, .. half, placedHalf, Through(placedHalf, "cut", plate, 40)]));
        var most = double.Parse(System.Text.RegularExpressions.Regex.Match(through.Try!, @"taper at most ([0-9.]+)°").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.IsType<PartValue>(await Last([plate, .. half, placedHalf, Through(placedHalf, "cut", plate, most)]));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last([plate, .. half, placedHalf, Through(placedHalf, "cut", plate, most + 0.01)])).Code);
    }

    [Fact]
    public async Task A_round_that_shrinks_to_nothing_is_said_as_that_and_a_gap_closing_at_its_distance_as_a_gap()
    {
        // An L whose inside corner is rounded 2 mm: leaning out, the round shrinks to nothing 2 mm along.
        var l = Sketch(string.Join("\n",
            "line a (0, 0) (20, 0)", "line b (20, 0) (20, 8)", "line c (20, 8) (10, 8)", "arc r (10, 10) (8, 10) (10, 8)",
            "line d (8, 10) (8, 20)", "line e (8, 20) (0, 20)", "line f (0, 20) (0, 0)",
            "coincident a.end b.start", "coincident b.end c.start", "coincident c.end r.end", "coincident r.start d.start",
            "coincident d.end e.start", "coincident e.end f.start", "coincident f.end a.start",
            "fix a.start", "fix b.start", "fix c.start", "fix r.center", "fix d.start", "fix e.start", "fix f.start"));
        var rounded = ErrorOf(await Last(l, Distance(l, 3, -45)));
        Assert.True(rounded.Message.Contains("a rounded corner of the profile shrinks to nothing near (", StringComparison.Ordinal), rounded.Message);
        Assert.Contains(" 2 mm along", rounded.Message, StringComparison.Ordinal);

        // The C exactly at the distance its gap closes: one face, so a gap, not two faces.
        var c = CShape();
        var at = ErrorOf(await Last(c, Distance(c, 1, -45)));
        Assert.Contains("a gap in the profile closes", at.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("faces run into each other", at.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refusal_names_what_happens_where_it_happens_not_the_far_ends_state()
    {
        // A 20 × 6 rectangle rounded 1 mm leaning in 20°: its rounds vanish 2.75 mm along, long before it closes (8.24).
        var rounded = Sketch(Core.Sketching.Starters.RoundedRectangle(20, 6, 1));
        foreach (var distance in new[] { 5.0, 10.0 })
        {
            var refused = ErrorOf(await Last(rounded, Distance(rounded, distance, 20)));
            Assert.True(refused.Message.Contains("a rounded corner of the profile shrinks to nothing near (", StringComparison.Ordinal) &&
                        refused.Message.Contains(" 2.75 mm along", StringComparison.Ordinal), refused.Message);
        }

        // A disc of radius 10 with eight bumps of radius 2 on its rim, leaning in 45°: 1 mm along, the disc's circle (9) and a
        // bump's (1) only just touch, so the corner between them parts, long before anything narrows to nothing; over 3 mm it
        // says that, not the far end's state.
        var parts = new List<Node> { Disc(10) };
        var joined = parts[0];
        for (var k = 0; k < 8; k++)
        {
            var bump = Disc(2);
            var placed = Moved(bump, 10 * Math.Cos(k * Math.PI / 4), 10 * Math.Sin(k * Math.PI / 4), 0);
            joined = Node("op.join", ("target", Ref(joined)), ("tool", Ref(placed)));
            parts.AddRange([bump, placed, joined]);
        }

        var bumpy = ErrorOf(await Last([.. parts, Distance(joined, 3, 45)]));
        Assert.True(bumpy.Message.Contains("where a curve meets another side, the two sides part 1 mm along", StringComparison.Ordinal), bumpy.Message);

        // A dumbbell: two 10 mm squares joined by a bar 2 wide. Leaning in 45°, the bar's neck closes 1 mm along: said so
        // at exactly 1 mm as past it.
        var (a, b, bar) = (Rect(10, 10), Rect(10, 10), Rect(8, 2));
        var (left, right) = (Moved(a, -7, 0, 0), Moved(b, 7, 0, 0));
        var halves = Node("op.join", ("target", Ref(left)), ("tool", Ref(right)));
        var bell = Node("op.join", ("target", Ref(halves)), ("tool", Ref(bar)));
        foreach (var distance in new[] { 1.0, 1.5 })
        {
            var refused = ErrorOf(await Last(a, b, bar, left, right, halves, bell, Distance(bell, distance, 45)));
            Assert.True(refused.Message.Contains("a neck in the profile closes", StringComparison.Ordinal) &&
                        refused.Message.Contains(" 1 mm along", StringComparison.Ordinal), refused.Message);
        }
    }

    [Fact]
    public async Task A_loft_of_lines_and_arcs_too_far_from_the_taper_is_said_with_Kerfs_figures()
    {
        // The words of Kerf's refusal of a loft of lines and arcs (modeling.taper-inexact, its figures true: decision 3207).
        // The half disc leaning out 60° over 5.5 mm was such a loft (Kerf 0.10.0-offline.5) and is ruled exactly from
        // offline.6, so no profile Swarf draws reaches it now: the refusal is said from Kerf's figures as the judge has them.
        var refused = FeatureDepth.Inexact(-60, $"over a Distance of {InWords.Fixed("5.5 mm")}", drafted: true, both: false, volume: 2752.842, expected: 2781.636, largest: 0.434, mean: 0.0772);
        Assert.Equal("A taper of -60° over a Distance of 5.5 mm can't be made near enough: Kerf couldn't draft or rule this profile's sides exactly, so it lofted " +
                     "them to its outline offset at the far end, and its loft strays from the taper's sides as far as 0.434 mm (0.0772 mm on average) where Kerf sampled it (it may stray further between the samples), more " +
                     "than the 0.05 mm Swarf accepts. The solid Kerf built holds 2752.842 mm³, where the taper holds 2781.636 mm³ (1.04% less than the taper's).",
                     refused.Said);
        Assert.Equal("Extrude it straight, with a Taper of 0°, which is exact.", refused.Try);
        // Refused by its volume within the limit, its sides' furthest, 0.0123401, is said rounded up as where Kerf sampled.
        var byVolume = FeatureDepth.Inexact(-60, $"over a Distance of {InWords.Fixed("5.5 mm")}", drafted: true, both: false, volume: 2752.842, expected: 2781.636, largest: 0.0123401, mean: 0.0012);
        Assert.Contains("though its sides stray from the taper's only as far as 0.0124 mm where Kerf sampled them (they may stray further between the samples)", byVolume.Said, StringComparison.Ordinal);

        // Over 8 mm the draft holds, and it is built.
        var half = HalfDisc();
        var made = Assert.IsType<PartValue>(await Last([.. half, Distance(half[^1], 8, -60)]));
        Assert.Empty(made.Warnings);
    }

    [Fact]
    public void What_a_test_counts_is_not_written_into_the_exported_code()
    {
        var square = Rect(10, 10);
        var code = CSharpExport.Export(Linked(square, Distance(square, 5, 10)));
        Assert.Contains("class FeatureDepth", code, StringComparison.Ordinal);
        Assert.DoesNotContain("Probe", code, StringComparison.Ordinal);
        Assert.DoesNotContain("not-exported", code, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_curved_profile_and_the_earlier_cases_accept_what_they_advise_and_refuse_a_hair_more()
    {
        // The disc of radius 5 at 45° over 6 (closes at 5); the squares 1 mm apart at -45° (meet at 0.5).
        var disc = Disc(5);
        Assert.IsType<PartValue>(await Last(disc, Distance(disc, 4.99, 45)));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last(disc, Distance(disc, 5, 45))).Code);
        Assert.IsType<PartValue>(await Last(disc, Distance(disc, 6, 39.8)));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last(disc, Distance(disc, 6, 39.81))).Code);
        var two = TwoSquares();
        Assert.IsType<PartValue>(await Last([.. two, Distance(two[^1], 0.49, -45)]));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last([.. two, Distance(two[^1], 0.5, -45)])).Code);
    }

    [Fact]
    public async Task Faces_named_in_a_refusal_are_told_apart_and_no_figure_reads_minus_nought()
    {
        // A ring and the island inside it, leaning out: they share a centre, so each is named by its size too.
        var (outer, hole, island) = (Disc(10), Disc(4), Disc(2));
        var ring = Node("op.cut", ("target", Ref(outer)), ("tool", Ref(hole)));
        var both = Node("op.join", ("target", Ref(ring)), ("tool", Ref(island)));
        var refused = ErrorOf(await Last(outer, hole, island, ring, both, Distance(both, 3, -45)));
        Assert.DoesNotContain("-0", refused.Message, StringComparison.Ordinal);
        Assert.Contains("mm² at (0, 0, 0)", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_alphabet_tapers_and_letters_Kerf_cant_are_said_by_their_corner_and_advise_what_builds()
    {
        // Kerf 0.9.0 lofted a font's curved letters to an offset copy, which failed for most of them at any taper; Kerf
        // 0.10.0-offline.8 follows the outline exactly (its decisions 3216 and 3217), so the capitals at 1° over 1 mm build,
        // judged by Swarf's guard, with nothing to warn of. "p4y" is refused at the p's corner, the first face Kerf reaches,
        // with a Distance that builds. "Hi" is lines: it tapers.
        var alphabet = Node("sketch.text", ("text", new Literal(new TextValue("ABCDEFGHIJKLMNOPQRSTUVWXYZ"))), ("size", Mm(10)));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var made = PartOf(await Last(alphabet, Distance(alphabet, 1, 1)));
        Assert.True(made.Volume > 0);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"took {watch.Elapsed}");
        var curly = Node("sketch.text", ("text", new Literal(new TextValue("p4y"))), ("size", Mm(10)));
        var refused = ErrorOf(await Last(curly, Distance(curly, 1, 1)));
        Assert.Equal("swarf.taper-corner-unmet", refused.Code);
        Assert.Contains("of the 1st face from the left, of ", refused.Message, StringComparison.Ordinal);
        // The p parts 0.170752 along, but its 4 parts sooner (0.0585741), so the Distance advised is the one that builds;
        // each figure is said cut down.
        Assert.Contains("the two sides part 0.1707 mm along", refused.Message, StringComparison.Ordinal);
        Assert.StartsWith("Make the Distance at most 0.05 mm (another corner parts sooner, 0.0585 mm along), or the taper smaller;", refused.Try, StringComparison.Ordinal);
        var most = double.Parse(refused.Try!["Make the Distance at most ".Length..refused.Try!.IndexOf(" mm", StringComparison.Ordinal)], System.Globalization.CultureInfo.InvariantCulture);
        Assert.IsType<PartValue>(await Last(curly, Distance(curly, most, 1)));
        var hi = Node("sketch.text", ("text", new Literal(new TextValue("Hi"))), ("size", Mm(10)));
        Assert.IsType<PartValue>(await Last(hi, Distance(hi, 1, 1)));
        Assert.IsType<PartValue>(await Last(hi, Distance(hi, 1, -0.1)));
    }

    [Fact]
    public async Task Text_leaning_out_until_its_letters_meet_is_refused()
    {
        var words = Node("sketch.text", ("text", new Literal(new TextValue("II"))), ("size", Mm(10)));
        var refused = ErrorOf(await Last(words, Distance(words, 5, -45)));
        Assert.Equal(BuiltIn.TaperCloses, refused.Code);
        Assert.Contains("run into each other", refused.Message, StringComparison.Ordinal);
        Assert.IsType<PartValue>(await Last(words, Distance(words, 0.2, -5)));
    }

    [Fact]
    public async Task A_symmetric_taper_is_said_and_advised_in_the_distance_the_maker_types()
    {
        // The ring 10 / 4, Symmetric 8 at 45°: 4 each side, where the hole meets the edge at 3. Up to 6 in all fits.
        var ring = Ring(10, 4);
        var refused = ErrorOf(await Last([.. ring, Distance(ring[^1], 8, 45, "symmetric")]));
        Assert.Contains("over a Distance of 8 mm, Symmetric (4 mm each side)", refused.Message, StringComparison.Ordinal);
        Assert.Contains("3 mm along each side", refused.Message, StringComparison.Ordinal);
        Assert.Equal("Make the taper at most 36.86°, or the Distance at most 5.99 mm.", refused.Try);
        Assert.IsType<PartValue>(await Last([.. ring, Distance(ring[^1], 5.99, 45, "symmetric")]));
        Assert.IsType<PartValue>(await Last([.. ring, Distance(ring[^1], 8, 36.86, "symmetric")]));
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last([.. ring, Distance(ring[^1], 6, 45, "symmetric")])).Code);
    }

    [Fact]
    public async Task A_tapered_cut_through_is_judged_over_the_plate_not_its_overshoot()
    {
        // A 10 × 10 square through a 4 mm plate at 45°: the hole narrows to 2 × 2 at the far face, a frustum of
        // 4/3 (100 + 4 + 20). The 1 mm past the plate would close it; it is shortened, not refused.
        var plate = Box(40, 40, 4).Named("plate");
        var square = Rect(10, 10).WithArgument("plane", PlaneOf("XY", 2));
        var cut = PartOf(await Last(plate, square, Through(square, "cut", plate, 45)));
        Assert.Equal(6400 - 4.0 / 3 * 124, cut.Volume, 4);

        // Past what the plate allows, the advice is a taper only: no length can be typed for Through.
        var thick = Box(40, 40, 12).Named("plate");
        var high = Rect(10, 10).WithArgument("plane", PlaneOf("XY", 6));
        var refused = ErrorOf(await Last(thick, high, Through(high, "cut", thick, 45)));
        Assert.Contains("through the target, 12 mm of it in line", refused.Message, StringComparison.Ordinal);
        Assert.Matches(@"^Make the taper at most [0-9.]+°\.$", refused.Try);
    }

    // ----- B6: Through judged by the material in line, along the profile's own direction

    [Fact]
    public async Task Through_from_a_tilted_sketch_cuts_the_sphere_in_its_way()
    {
        // A sphere of diameter 20 centred 17 up; a 60 × 60 square on XY turned 45° about X: the sphere's centre is
        // 17 cos 45° = 12.02 in front of it, more than its radius, so all of it is on the normal's side, in line.
        var sphere = Node("part.sphere", ("diameter", Mm(20)), ("align", Choice("centre")));
        var ball = Moved(sphere, 0, 0, 17);
        var square = Rect(60, 60);
        var turned = Node("op.rotate", ("shape", Ref(square)), ("axis", AxisOf("X")), ("angle", Deg(45)));
        Assert.Equal(4000 * Math.PI / 3, PartOf(await Last(sphere, ball, square, turned, Through(turned, "intersect", ball))).Volume, 3);
        Assert.Equal(BuiltIn.EmptyCut, ErrorOf(await Last(sphere, ball, square, turned, Through(turned, "cut", ball))).Code);
    }

    [Fact]
    public async Task Through_from_the_middle_of_a_block_cuts_the_side_the_sketch_faces_and_says_so()
    {
        // A box 40 × 40 × 20 (z from -10 to 10), a 10 × 10 square on XY: material both ways. It cuts up, 10 deep.
        var block = Box(40, 40, 20).Named("block");
        var square = Rect(10, 10);
        var cut = Assert.IsType<PartValue>(await Last(block, square, Through(square, "cut", block)));
        Assert.Equal(32000 - 1000, cut.Part.Volume, 6);
        Assert.Equal(10, cut.Part.Faces().GroupBy(Axis3D.ZAxis).Last().First().Bounds().Value.Maximum.Z, 6);
        var warning = Assert.Single(cut.Warnings, w => w.Code == BuiltIn.ThroughOneSide);
        Assert.Contains("the way the sketch faces, 10 mm", warning.Message, StringComparison.Ordinal);
        Assert.Contains("One way with a Distance of 11 mm", warning.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Faces_facing_different_ways_have_a_code_of_their_own()
    {
        // Every face of a block, as the profile of a cut through it: they face six ways.
        var block = Box(40, 40, 20).Named("block");
        var all = Select("select.faces", Ref(block), "");
        var refused = ErrorOf(await Last(block, Node("op.extrude", ("profile", all), ("extent", Choice("through")), ("result", Choice("cut")), ("target", Ref(block)))));
        Assert.Equal("swarf.profile-faces-differ", refused.Code);
    }

    // ----- B5: a chamfer too long, said by the figure that doesn't fit

    [Fact]
    public async Task A_second_length_or_an_angle_too_large_is_said_and_the_most_that_fits_works()
    {
        // The top's four edges: from Kerf 0.12 one edge's chamfer too long for a face beside it is built, run past the
        // face's end and warned (fillet.past-face-end, its decision 3183); round the top, the corners refuse it.
        var box = Box(20, 20, 20);
        Node Chamfer(string kind, (string, Argument) figure) => Node("op.chamfer", ("edges", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()")),
            ("kind", Choice(kind)), ("length", Mm(2)), figure, ("face", Select("select.faces", Ref(box), ".GroupBy(Axis.Z).Last()")));
        var second = ErrorOf(await Last(box, Chamfer("two-lengths", ("second", Mm(25)))));
        Assert.StartsWith("The Second length, 25 mm, is too long", second.Message, StringComparison.Ordinal);
        var most = double.Parse(System.Text.RegularExpressions.Regex.Match(second.Try!, @"at most ([0-9.]+) mm").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(most, 19, 20);
        Assert.IsType<PartValue>(await Last(box, Chamfer("two-lengths", ("second", Mm(most)))));

        var angle = ErrorOf(await Last(box, Chamfer("angle", ("angle", Deg(89)))));
        Assert.StartsWith("The Angle, 89°, makes the bevel cut back further along the other face than fits", angle.Message, StringComparison.Ordinal);
        var steepest = double.Parse(System.Text.RegularExpressions.Regex.Match(angle.Try!, @"at most ([0-9.]+)°").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.IsType<PartValue>(await Last(box, Chamfer("angle", ("angle", Deg(steepest)))));
    }

    [Fact]
    public async Task An_angle_on_an_edge_not_square_is_the_angle_asked()
    {
        // A box whose sides are drafted 10° about its foot: they meet the bottom at 80°. 1 mm along the bottom at 45°: from
        // Kerf 0.11 the bevel is at 45° to the bottom (before, Kerf cut back 1 along the side, a bevel at 50°, which Swarf
        // warned of).
        var box = Box(20, 20, 20);
        var drafted = Node("op.draft", ("faces", Select("select.faces", Ref(box), ".GroupBy(Axis.Z)[1]")), ("angle", Deg(10)), ("plane", PlaneOf("XY", -10)));
        var bottom = ".GroupBy(Axis.Z).First()";
        var chamfer = Node("op.chamfer", ("edges", Select("select.edges", Ref(drafted), bottom + ".GroupBy(Axis.Y).First()")), ("kind", Choice("angle")),
            ("length", Mm(1)), ("angle", Deg(45)), ("face", Select("select.faces", Ref(drafted), bottom)));
        var part = Assert.IsType<PartValue>(await Last(box, drafted, chamfer)).Part;
        var bevel = Assert.Single(part.Faces().Select(f => Math.Acos(Math.Clamp(f.NormalAt(f.Center()).Dot(new Kerf.Geometry.Vector3D(0, 0, -1)), -1, 1)) * 180 / Math.PI),
                                  a => a is > 30 and < 60);
        Assert.Equal(45, bevel, 6);
    }

    // ----- B4: what the node refuses, the exported code throws, with its code

    public static TheoryData<string> Refusals => new()
    {
        "taper up to a face", "through a join", "scale by -2", "up to a face too small", "up to a face missed", "taper closes", "through misses",
        "chamfer of two first faces", "chamfer edge off its face", "faces that grow into each other", "a symmetric taper that closes", "a second length too long", "a length too long",
    };

    private static Graph Refusing(string name)
    {
        var square = Rect(10, 10);
        var box = Box(20, 20, 20).Named("block");
        Selector Faces(Node of, string steps) => Select("select.faces", Ref(of), steps);
        Node Chamfer(string edges, string faces) => Node("op.chamfer", ("edges", Select("select.edges", Ref(box), edges)), ("kind", Choice("two-lengths")),
            ("length", Mm(1)), ("second", Mm(2)), ("face", Faces(box, faces)));
        var small = Node("part.box", ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(4)));
        var above = Moved(small, 0, 0, 20);
        var aside = Moved(small, 100, 0, 20);
        var (two, ring) = (TwoSquares(), Ring(10, 4));
        return name switch
        {
            "taper up to a face" => Linked(small, above, square, UpTo(square, Faces(above, ".GroupBy(Axis.Z).First()")).WithArgument("taper", Deg(5))),
            "through a join" => Linked(box, square, Through(square, "join", box)),
            "scale by -2" => Linked(box, Node("op.scale", ("shape", Ref(box)), ("factor", Plain(-2)))),
            "up to a face too small" => Linked(small, above, square, UpTo(square, Faces(above, ".GroupBy(Axis.Z).First()"))),
            "up to a face missed" => Linked(small, aside, square, UpTo(square, Faces(aside, ".GroupBy(Axis.Z).First()"))),
            "taper closes" => Linked(square, Distance(square, 10, 45)),
            "through misses" => Linked(small, aside, square, Through(square, "cut", aside)),
            "chamfer of two first faces" => Linked(box, Chamfer(".GroupBy(Axis.Z).Last()", ".GroupBy(Axis.X)[1]")),
            "chamfer edge off its face" => Linked(box, Chamfer("", ".GroupBy(Axis.Z).Last()")),
            "faces that grow into each other" => Graph.Of([.. two, Distance(two[^1], 0.8, -45)]),
            "a symmetric taper that closes" => Graph.Of([.. ring, Distance(ring[^1], 8, 45, "symmetric")]),
            "a length too long" => Linked(box, Node("op.chamfer", ("edges", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()")),
                ("kind", Choice("two-lengths")), ("length", Mm(25)), ("second", Mm(2)), ("face", Faces(box, ".GroupBy(Axis.Z).Last()")))),
            "a second length too long" => Linked(box, Node("op.chamfer", ("edges", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()")),
                ("kind", Choice("two-lengths")), ("length", Mm(2)), ("second", Mm(25)), ("face", Faces(box, ".GroupBy(Axis.Z).Last()")))),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
    }

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task What_the_node_refuses_the_exported_code_throws_with_its_code(string name)
    {
        var graph = Refusing(name);
        var error = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(graph, Token))[graph.Nodes[^1].Id]);

        var thrown = Assert.Throws<TargetInvocationException>(() => ExportTests.Run(CSharpExport.Export(graph)));
        Assert.StartsWith(error.Code + ": " + error.Message, thrown.InnerException!.Message, StringComparison.Ordinal);
    }

    // Where Kerf says a taper's outline changes shape is said rounded up to a hundredth from its bound less a millionth
    // (Kerf's tolerance): to the nearest, a bound of 2.344 read "past 2.34", and a Distance of 2.342 builds past that.
    [Theory]
    [InlineData(2.344, "2.35")]
    [InlineData(2.3400011, "2.35")]
    [InlineData(2.3400005, "2.34")]
    [InlineData(2.34, "2.34")]
    [InlineData(2.3399999999, "2.34")]
    [InlineData(1.0000000002, "1")]
    public void Where_Kerf_says_a_taper_changes_shape_is_said_rounded_up(double bound, string said)
    {
        Assert.Equal(said, InWords.Plain(FeatureDepth.Past(bound)));
        Assert.True(double.Parse(said, System.Globalization.CultureInfo.InvariantCulture) >= bound - 1e-6);
    }

    // Where Swarf's search found it fails is said at or past the true point, which lies in (fits, fails]: the hundredth over
    // the last place that held where a probe there fails, else the hundredth over the first place found failing. From the
    // last place that held alone, a true point of 2.34015 read 2.34, and a Distance of 2.3401 builds.
    [Theory]
    [InlineData(2.3401, 2.3402, 2.34015, 2.35)]
    [InlineData(2.3399, 2.3401, 2.34, 2.34)]
    [InlineData(2.3399, 2.3401, 2.34005, 2.35)]
    [InlineData(3.99999, 4.00003, 4.0, 4.0)]
    [InlineData(3.99999, 4.00003, 4.00001, 4.01)]
    [InlineData(0.5841, 0.5843, 0.5842, 0.59)]
    [InlineData(2.33, 2.3333, 2.3301, 2.34)]
    public void Where_the_search_found_a_taper_fails_is_said_at_or_past_the_true_point(double fits, double fails, double truth, double said)
    {
        var probes = 0;
        var reached = FeatureDepth.Reached(fits, fails, d => { probes++; return d >= truth; });
        Assert.Equal(said, reached, 12);
        Assert.True(reached >= truth && probes <= 1, $"{reached} for a true point of {truth}, {probes} probes");
    }
}
