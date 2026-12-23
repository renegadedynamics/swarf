using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Nut traps (proposed, 23 November 2026): a Hole whose Kind is Nut trap, a hexagonal pocket sized from the document's
/// nut table with the allowance, and the bolt's clearance hole through it. The volumes are worked by hand from the rows
/// (a hexagon w across its flats is √3/2 · w²), the pocket's turn is probed on the result, and every way it can be wrong
/// is refused or warned with its code.
/// </summary>
public sealed class NutTrapTests
{
    private static Graph Tabled(Graph graph) => graph with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() };

    private static async Task<Value> Last(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        return results[graph.Nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    // A plate centred on the origin, 30 × 30 and `thick`, a nut trap at a point of it.
    private static Graph Trapped(double thick, (double X, double Y, double Z)? at = null, params (string, Argument)[] hole) => Trapped(Box(30, 30, thick), thick, at, hole);

    private static Graph Trapped(Node plate, double thick, (double X, double Y, double Z)? at, params (string, Argument)[] hole)
    {
        var (x, y, z) = at ?? (0, 0, thick / 2);
        return Tabled(Linked(plate, Node("op.hole", [("at", Vector(x, y, z)), ("target", Ref(plate)), ("kind", Choice("nut")), .. hole])));
    }

    private static double Hexagon(double across) => Math.Sqrt(3) / 2 * across * across;

    private static double Disc(double radius) => Math.PI * radius * radius;

    private const double Plate = 30 * 30 * 10;

    // ISO 4032's width across flats and greatest thickness, ISO 4035's thin nut's greatest thickness, ISO 273's medium clearance.
    [Theory]
    [InlineData("M2", 4, 1.6, 1.2, 2.4)]
    [InlineData("M2.5", 5, 2.0, 1.6, 2.9)]
    [InlineData("M3", 5.5, 2.4, 1.8, 3.4)]
    [InlineData("M4", 7, 3.2, 2.2, 4.5)]
    [InlineData("M5", 8, 4.7, 2.7, 5.5)]
    [InlineData("M6", 10, 5.2, 3.2, 6.6)]
    [InlineData("M8", 13, 6.8, 4.0, 9)]
    [InlineData("M10", 16, 8.4, 5.0, 11)]
    [InlineData("M12", 18, 10.8, 6.0, 13.5)]
    public void A_nut_rows_figures_are_the_standards(string key, double flats, double thickness, double thin, double clearance)
    {
        var row = TableLibrary.Swarf.Row(TableKind.Nuts, key)!;
        Assert.Equal(flats, row.Number("flats"), 9);
        Assert.Equal(thickness, row.Number("thickness"), 9);
        Assert.Equal(thin, row.Number("thin"), 9);
        Assert.Equal(clearance, row.Number("clearance"), 9);
        // The bolt's hole is the screw table's own figure, so a nut trap and a plain hole of one size agree.
        Assert.Equal(TableLibrary.Swarf.Row(TableKind.Screws, key)!.Number("clearance"), clearance, 9);
        Assert.Contains("ISO 4032", row.Source);
        Assert.Contains("ISO 4035", row.Source);
        Assert.Empty(TableKind.Nuts.Doubts(row));
    }

    [Fact]
    public void A_nut_row_typed_wrongly_is_doubted()
    {
        var row = TableLibrary.Swarf.Row(TableKind.Nuts, "M3")!;
        Assert.Single(TableKind.Nuts.Doubts(row.With("flats", Mm(3))));
        Assert.Single(TableKind.Nuts.Doubts(row.With("thin", Mm(3))));
        Assert.Single(TableKind.Nuts.Doubts(row.With("thickness", Mm(24))));
    }

    [Fact]
    public async Task A_nut_trap_from_the_face_is_the_hexagon_and_the_bolts_hole()
    {
        // M3 with 0.2 mm: 5.7 mm across the flats, 2.6 mm deep; the Ø3.4 hole the 7.4 mm left.
        var trap = await Last(Trapped(10));
        var part = PartOf(trap);
        Assert.Empty(trap.Warnings);
        Assert.Equal(Plate - Hexagon(5.7) * 2.6 - Disc(1.7) * 7.4, part.Volume, 4);
        Assert.Empty(((PartValue)trap).Threads); // the nut carries the thread
        // Turn 0 lays two flats along X: across Y the pocket is 5.7 wide, its corners on X 5.7 / √3 out.
        var corner = 5.7 / Math.Sqrt(3);
        Assert.True(part.IsInside(new Point3D(0, 2.85 + 0.02, 4)));
        Assert.False(part.IsInside(new Point3D(0, 2.85 - 0.02, 4)));
        Assert.False(part.IsInside(new Point3D(corner - 0.02, 0, 4)));
        Assert.True(part.IsInside(new Point3D(corner + 0.02, 0, 4)));
        // Just under the pocket's floor, part beside the hole; the hole through.
        Assert.True(part.IsInside(new Point3D(2, 0, 5 - 2.6 - 0.02)));
        Assert.False(part.IsInside(new Point3D(0, 0, -4.9)));
    }

    [Fact]
    public async Task Turn_turns_the_flats_anticlockwise_looking_into_the_hole()
    {
        var part = PartOf(await Last(Trapped(10, null, ("turn", Deg(30)))));
        var corner = 5.7 / Math.Sqrt(3);
        // At 30° a corner is on Y and a flat's middle on X.
        Assert.False(part.IsInside(new Point3D(0, corner - 0.02, 4)));
        Assert.True(part.IsInside(new Point3D(2.85 + 0.02, 0, 4)));
        Assert.Equal(Plate - Hexagon(5.7) * 2.6 - Disc(1.7) * 7.4, part.Volume, 4);
    }

    [Fact]
    public async Task On_a_side_face_the_flats_lie_along_the_models_X_made_square_to_the_hole()
    {
        // A hole into the +Y face goes along −Y: X is square to it already, so two flats lie along X, the corners on X.
        var part = PartOf(await Last(Trapped(10, (0, 15, 0))));
        var corner = 5.7 / Math.Sqrt(3);
        Assert.False(part.IsInside(new Point3D(corner - 0.02, 14, 0)));
        Assert.True(part.IsInside(new Point3D(0, 14, 2.85 + 0.02)));
        // Into the +X face, along −X: X is the axis, so Y is the rule's, and the corners lie on Y.
        var across = PartOf(await Last(Trapped(10, (15, 0, 0))));
        Assert.False(across.IsInside(new Point3D(14, corner - 0.02, 0)));
        Assert.True(across.IsInside(new Point3D(14, 0, 2.85 + 0.02)));
    }

    [Fact]
    public async Task A_thin_nut_takes_a_shallower_pocket()
    {
        var part = PartOf(await Last(Trapped(10, null, ("nut-kind", Choice("thin")))));
        Assert.Equal(Plate - Hexagon(5.7) * 2.0 - Disc(1.7) * 8.0, part.Volume, 4);
    }

    [Fact]
    public async Task The_allowance_and_a_pocket_depth_are_the_makers()
    {
        var part = PartOf(await Last(Trapped(10, null, ("allowance", Mm(0.4)), ("pocket", Choice("to-depth")), ("pocket-depth", Mm(4)))));
        Assert.Equal(Plate - Hexagon(5.9) * 4 - Disc(1.7) * 6, part.Volume, 4);
    }

    [Fact]
    public async Task From_the_far_side_the_pocket_is_where_the_hole_comes_out()
    {
        var part = PartOf(await Last(Trapped(10, null, ("entry", Choice("far")))));
        Assert.Equal(Plate - Hexagon(5.7) * 2.6 - Disc(1.7) * 7.4, part.Volume, 4);
        Assert.False(part.IsInside(new Point3D(2.5, 0, -4)));
        Assert.True(part.IsInside(new Point3D(2.5, 0, 4)));
    }

    [Fact]
    public async Task From_the_side_a_slot_as_wide_as_the_pocket_runs_out_of_the_part()
    {
        // 2 mm under the top, along X (Slot direction 0) for 20 mm: out of the plate's side, 15 mm from the hole.
        var trap = await Last(Trapped(10, null, ("entry", Choice("side")), ("slot-length", Mm(20))));
        var part = PartOf(trap);
        Assert.Empty(trap.Warnings);
        Assert.Equal(Plate - (Hexagon(5.7) / 2 + 5.7 * 15) * 2.6 - Disc(1.7) * 7.4, part.Volume, 4);
        Assert.True(part.IsInside(new Point3D(10, 0, 4))); // part over the slot
        Assert.False(part.IsInside(new Point3D(10, 0, 2))); // the slot
        Assert.True(part.IsInside(new Point3D(10, 2.85 + 0.02, 2)));
        // Turned to 90°, along Y.
        var turned = PartOf(await Last(Trapped(10, null, ("entry", Choice("side")), ("slot-length", Mm(20)), ("slot-direction", Deg(90)))));
        Assert.False(turned.IsInside(new Point3D(0, 10, 2)));
        Assert.True(turned.IsInside(new Point3D(10, 0, 2)));
    }

    // The area of the hexagon w across its flats (flats along X) within |x| ≤ h: the stepped bridging's first layer, a slot
    // across the flats clipped by the hexagon. Worked by a sum, apart from the code that cuts it.
    private static double SlotInHexagon(double across, double h)
    {
        var corner = across / Math.Sqrt(3);
        const int steps = 200000;
        var area = 0.0;
        for (var k = 0; k < steps; k++)
        {
            var y = -across / 2 + across * (k + 0.5) / steps;
            area += 2 * Math.Min(h, corner - Math.Abs(y) / Math.Sqrt(3)) * across / steps;
        }

        return area;
    }

    [Fact]
    public async Task Stepped_layers_are_a_slot_then_a_square_then_the_round_hole()
    {
        var trap = await Last(Trapped(10, null, ("bridging", Choice("stepped"))));
        var wide = 1.7 + NutTraps.Hair;
        Assert.Equal(Plate - Hexagon(5.7) * 2.6 - SlotInHexagon(5.7, wide) * 0.2 - 4 * wide * wide * 0.2 - Disc(1.7) * (7.4 - 0.4), PartOf(trap).Volume, 3);
        var part = PartOf(trap);
        // The first layer: open across the flats (along Y), closed along X beyond the slot; the second, a square.
        Assert.False(part.IsInside(new Point3D(0, 2.5, 5 - 2.7)));
        Assert.True(part.IsInside(new Point3D(2.5, 0, 5 - 2.7)));
        Assert.True(part.IsInside(new Point3D(0, 2.5, 5 - 2.9)));
        Assert.False(part.IsInside(new Point3D(1.72, 1.72, 5 - 2.9)));
    }

    [Fact]
    public async Task A_sacrificial_layer_closes_the_pocket_for_one_layer()
    {
        var part = PartOf(await Last(Trapped(10, null, ("bridging", Choice("sacrificial")), ("layer", Mm(0.3)))));
        Assert.Equal(Plate - Hexagon(5.7) * 2.6 - Disc(1.7) * (7.4 - 0.3), part.Volume, 4);
        Assert.True(part.IsInside(new Point3D(0, 0, 5 - 2.75)));
        Assert.False(part.IsInside(new Point3D(0, 0, 5 - 3)));
    }

    [Fact]
    public async Task From_the_side_the_bridging_is_at_the_pockets_end_towards_the_holes_face()
    {
        var part = PartOf(await Last(Trapped(10, null, ("entry", Choice("side")), ("slot-length", Mm(20)), ("bridging", Choice("sacrificial")))));
        // The pocket is 2 to 4.6 mm under the top; its layer, 1.8 to 2 mm, over it.
        Assert.True(part.IsInside(new Point3D(0, 0, 5 - 1.9)));
        Assert.False(part.IsInside(new Point3D(0, 0, 5 - 1.5)));
        Assert.False(part.IsInside(new Point3D(0, 0, 5 - 3)));
    }

    [Fact]
    public async Task A_pocket_deeper_than_the_part_is_refused()
    {
        var error = Assert.IsType<ErrorValue>(await Last(Trapped(2)));
        Assert.Equal("swarf.nut-deep", error.Code);
        Assert.Contains("M3 nut's pocket, 2.6 mm deep", error.Message);
        Assert.Contains("at least 3.6 mm", error.Try);
    }

    [Fact]
    public async Task From_the_side_the_part_over_the_pocket_must_hold_its_bridging()
    {
        // Stepped layers over a pocket 0.3 mm under the face would come out of it.
        var error = Assert.IsType<ErrorValue>(await Last(Trapped(10, null, ("entry", Choice("side")), ("slot-length", Mm(20)), ("nut-depth", Mm(0.3)),
                                                                   ("bridging", Choice("stepped")))));
        Assert.Equal("swarf.nut-deep", error.Code);
        Assert.Contains("at least 1.4 mm", error.Try);
        // Under 1 mm over it, warned.
        var thin = await Last(Trapped(10, null, ("entry", Choice("side")), ("slot-length", Mm(20)), ("nut-depth", Mm(0.6))));
        Assert.Equal("swarf.nut-floor", Assert.Single(thin.Warnings).Code);
    }

    [Fact]
    public async Task A_thin_floor_under_the_nut_is_warned()
    {
        var trap = await Last(Trapped(3));
        Assert.IsType<PartValue>(trap);
        Assert.Equal("swarf.nut-floor", Assert.Single(trap.Warnings).Code);
    }

    [Fact]
    public async Task A_blind_hole_ending_in_its_pocket_or_one_from_the_far_side_is_refused()
    {
        Assert.Equal("swarf.nut-depth", Assert.IsType<ErrorValue>(await Last(Trapped(10, null, ("extent", Choice("to-depth")), ("depth", Mm(2))))).Code);
        Assert.Equal("swarf.nut-depth", Assert.IsType<ErrorValue>(await Last(Trapped(10, null, ("entry", Choice("far")), ("extent", Choice("to-depth")),
                                                                                           ("depth", Mm(8))))).Code);
        // Deeper than the pocket, it is a trap with a blind hole.
        var blind = PartOf(await Last(Trapped(10, null, ("extent", Choice("to-depth")), ("depth", Mm(6)))));
        Assert.Equal(Plate - Hexagon(5.7) * 2.6 - Disc(1.7) * 3.4, blind.Volume, 4);
    }

    [Fact]
    public async Task A_pocket_near_the_side_says_so()
    {
        // Its corners 3.29 mm out: at 11 mm from the centre, 0.7 mm of wall is left; at 13 mm it breaks out.
        var thin = await Last(Trapped(10, (11, 0, 5)));
        Assert.Contains("less than 1 mm of part round it", Assert.Single(thin.Warnings, w => w.Code == "swarf.nut-wall").Message);
        var broken = await Last(Trapped(10, (13, 0, 5)));
        Assert.Contains("breaks out of the part's side", Assert.Single(broken.Warnings, w => w.Code == "swarf.nut-wall").Message);
        // Two pockets nearer than their corners reach (6.58 mm) are refused; within a wall of that, warned.
        var overlap = Assert.IsType<ErrorValue>(await Last(Two(6)));
        Assert.Equal("swarf.nut-overlap", overlap.Code);
        Assert.Contains("at least 7.59 mm apart", overlap.Try);
        Assert.Contains("holes 1 and 2", Assert.Single((await Last(Two(7.2))).Warnings, w => w.Code == "swarf.nut-wall").Message);
    }

    // Two nut traps in a plate, a distance apart along X.
    private static Graph Two(double apart)
    {
        var plate = Box(30, 30, 10);
        var list = Node("value.list").WithBlocks(Block.Of("items", Node("value.vector", ("x", Mm(-apart / 2)), ("z", Mm(5))),
                                                          Node("value.vector", ("x", Mm(apart / 2)), ("z", Mm(5)))));
        return Tabled(Linked(plate, list, Node("op.hole", ("at", Ref(list)), ("target", Ref(plate)), ("kind", Choice("nut")))));
    }

    [Fact]
    public async Task A_slot_that_ends_in_the_part_is_refused_and_one_that_runs_on_into_it_is_warned()
    {
        var error = Assert.IsType<ErrorValue>(await Last(Trapped(10, null, ("entry", Choice("side")), ("slot-length", Mm(5)))));
        Assert.Equal("swarf.nut-slot", error.Code);
        Assert.Contains("at least 15.5 mm", error.Try);

        // A plate 40 long with an 8 mm gap cut across it 10 mm from the hole, wide enough for the nut to come in by: the slot
        // comes out at 10 and runs on in at 18.
        var plate = Box(40, 30, 10);
        var gap = Node("part.box", ("length", Mm(8)), ("width", Mm(40)), ("height", Mm(20)), ("align", Choice("centre")));
        var placed = Node("op.move", ("shape", Ref(gap)), ("by", Vector(14, 0, 0)));
        var cut = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(placed)));
        var trap = await Last(Tabled(Linked(plate, gap, placed, cut, Node("op.hole", ("at", Vector(0, 0, 5)), ("target", Ref(cut)), ("kind", Choice("nut")),
                                                                         ("entry", Choice("side")), ("slot-length", Mm(19))))));
        Assert.Equal("swarf.nut-slot-beyond", Assert.Single(trap.Warnings).Code);

        // A 2 mm slit is open to the outside, but no M3 nut, 2.6 mm thick with its allowance, comes in through it: the slot
        // must reach the part's side.
        var slit = Node("part.box", ("length", Mm(2)), ("width", Mm(40)), ("height", Mm(20)), ("align", Choice("centre")));
        var slitPlaced = Node("op.move", ("shape", Ref(slit)), ("by", Vector(11, 0, 0)));
        var slitCut = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(slitPlaced)));
        var refused = Assert.IsType<ErrorValue>(await Last(Tabled(Linked(plate, slit, slitPlaced, slitCut, Node("op.hole", ("at", Vector(0, 0, 5)),
            ("target", Ref(slitCut)), ("kind", Choice("nut")), ("entry", Choice("side")), ("slot-length", Mm(16)))))));
        Assert.Equal("swarf.nut-no-way-in", refused.Code);
    }

    [Fact]
    public async Task A_nut_trap_exports_as_code_that_gives_the_graphs_result()
    {
        foreach (var graph in new[]
                 {
                     Trapped(10, null, ("bridging", Choice("stepped")), ("turn", Deg(15))),
                     Trapped(10, null, ("entry", Choice("side")), ("slot-length", Mm(20)), ("nut-kind", Choice("thin")), ("bridging", Choice("sacrificial"))),
                 })
        {
            var expected = PartOf(await Last(graph));
            var code = CSharpExport.Export(graph);
            Assert.Contains("NutTraps.Trapped(", code);
            Assert.Contains("/* M3 */", code);
            var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
            Assert.Equal(expected.Volume, part.Volume, 6);
        }
    }

    // ----- The first review (23 November 2026): each fault it found, kept.

    // Where a hole goes on a solid at a point: its face's place there, Z out of the part.
    private static Placement On(Part part, Point3D point) => Holes.Locations(part, [point]).Locations![0];

    private static Part Plate30(double thick = 10) => new Box(30, 30, thick);

    [Fact]
    public void A_nut_from_the_far_side_into_a_closed_hollow_is_refused()
    {
        // A 30 × 30 × 20 block with a closed 20 × 20 × 6 hollow in its middle: from the top, the hole first comes out into it.
        var hollow = ((Part)new Box(30, 30, 20)).Subtract(new Box(20, 20, 6)).Value;
        var refused = Assert.Throws<Refused>(() => NutTraps.Trapped(hollow, [On(hollow, new Point3D(0, 0, 10))], "M3 nut", 5.5, 2.4, 3.4, 0.2, NutTraps.FromFar, true, 0,
                                                                    null, 0, 0, 0, 0, NutTraps.NoBridging, 0, []));
        Assert.Equal("swarf.nut-no-way-in", refused.Code);
        Assert.Contains("closed hollow", refused.Said);
        Assert.Contains("can't be put in", refused.Said);
        // A U channel's gap is open to the outside: from the far side there is the gap, and the nut goes in.
        var channel = ((Part)new Box(30, 30, 20)).Subtract(new Box(40, 20, 14)).Value;
        NutTraps.Trapped(channel, [On(channel, new Point3D(0, 0, 10))], "M3 nut", 5.5, 2.4, 3.4, 0.2, NutTraps.FromFar, true, 0, null, 0, 0, 0, 0, NutTraps.NoBridging, 0, []);
    }

    // ----- The second review (23 November 2026): whether a nut can pass the way in, not whether the hollow is closed.

    private static Part Hollow() => ((Part)new Box(30, 30, 20)).Subtract(new Box(20, 20, 6)).Value;

    [Fact]
    public void A_nut_from_the_far_side_into_a_hollow_with_only_a_vent_is_refused()
    {
        // The hollow joined to the outside by a Ø1 vent through its floor: open, but no M3 nut passes a Ø1 vent.
        var vented = Hollow().Subtract(Placement.At(new Point3D(8, 8, -6)) * new Cylinder(0.5, 10)).Value;
        var refused = Assert.Throws<Refused>(() => NutTraps.Trapped(vented, [On(vented, new Point3D(0, 0, 10))], "M3 nut", 5.5, 2.4, 3.4, 0.2, NutTraps.FromFar, true, 0,
                                                                    null, 0, 0, 0, 0, NutTraps.NoBridging, 0, []));
        Assert.Equal("swarf.nut-no-way-in", refused.Code);
        Assert.Contains("1 mm", refused.Said);
        // A 10 × 4 window in its side takes the nut edgeways: 6.58 mm across its corners, 2.6 mm thick.
        var windowed = Hollow().Subtract(Placement.At(new Point3D(12, 0, 0)) * new Box(10, 10, 4)).Value;
        var said = new List<NutTraps.Finding>();
        NutTraps.Trapped(windowed, [On(windowed, new Point3D(0, 0, 10))], "M3 nut", 5.5, 2.4, 3.4, 0.2, NutTraps.FromFar, true, 0, null, 0, 0, 0, 0, NutTraps.NoBridging, 0, said);
        Assert.DoesNotContain(said, f => f.Code.StartsWith("swarf.nut-way", StringComparison.Ordinal));
    }

    [Fact]
    public void A_slot_ending_in_a_hollow_with_only_a_vent_is_refused()
    {
        var voided = Plate30().Subtract(Placement.At(new Point3D(10, 0, 0)) * new Box(4, 10, 6)).Value;
        var vented = voided.Subtract(Placement.At(new Point3D(10, 0, -6)) * new Cylinder(0.5, 10)).Value;
        var refused = Assert.Throws<Refused>(() => NutTraps.Trapped(vented, [On(vented, new Point3D(0, 0, 5))], "M3 nut", 5.5, 2.4, 3.4, 0.2, NutTraps.FromSide, true, 0,
                                                                    null, 0, 0, 10, 2, NutTraps.NoBridging, 0, []));
        Assert.Equal("swarf.nut-no-way-in", refused.Code);
    }

    [Fact]
    public void A_slot_through_a_closed_hollow_and_out_has_no_false_thin_wall()
    {
        // The slot's own walls stop where it first comes out, into the hollow: none is probed inside it.
        var voided = Plate30().Subtract(Placement.At(new Point3D(10, 0, 0)) * new Box(4, 10, 6)).Value;
        var said = new List<NutTraps.Finding>();
        NutTraps.Trapped(voided, [On(voided, new Point3D(0, 0, 5))], "M3 nut", 5.5, 2.4, 3.4, 0.2, NutTraps.FromSide, true, 0, null, 0, 0, 20, 2, NutTraps.NoBridging, 0, said);
        Assert.DoesNotContain(said, f => f.Code == "swarf.nut-wall");
    }

    [Fact]
    public void A_slot_into_a_closed_hollow_is_refused()
    {
        var voided = Plate30().Subtract(Placement.At(new Point3D(10, 0, 0)) * new Box(4, 10, 6)).Value;
        var refused = Assert.Throws<Refused>(() => NutTraps.Trapped(voided, [On(voided, new Point3D(0, 0, 5))], "M3 nut", 5.5, 2.4, 3.4, 0.2, NutTraps.FromSide, true, 0,
                                                                    null, 0, 0, 10, 2, NutTraps.NoBridging, 0, []));
        Assert.Equal("swarf.nut-no-way-in", refused.Code);
        Assert.Contains("closed hollow", refused.Said);
        Assert.Contains("15.5", refused.Try);
    }

    [Fact]
    public async Task One_side_traps_slot_through_anothers_pocket_is_an_overlap_said_so()
    {
        var plate = Box(60, 30, 10);
        var two = Node("value.list").WithBlocks(Block.Of("items", Node("value.vector", ("x", Mm(-10)), ("z", Mm(5))), Node("value.vector", ("x", Mm(10)), ("z", Mm(5)))));
        var error = Assert.IsType<ErrorValue>(await Last(Tabled(Linked(plate, two, Node("op.hole", ("at", Ref(two)), ("target", Ref(plate)), ("kind", Choice("nut")),
                                                                                         ("entry", Choice("side")), ("slot-length", Mm(45)))))));
        Assert.Equal("swarf.nut-overlap", error.Code);
        Assert.Contains("slot of hole 1 runs into the pocket of hole 2", error.Message);
        Assert.DoesNotContain("Turn", error.Try);
        // Side by side with their slots along Y, they are apart.
        Assert.IsType<PartValue>(await Last(Tabled(Linked(plate, two, Node("op.hole", ("at", Ref(two)), ("target", Ref(plate)), ("kind", Choice("nut")),
                                                                         ("entry", Choice("side")), ("slot-length", Mm(20)), ("slot-direction", Deg(90)))))));
    }

    [Fact]
    public async Task A_nut_rows_clearance_unlike_the_screw_tables_is_said_on_the_row_and_the_trap()
    {
        // The maker opened the screw table's M3 to 3.6 for their printer; the nut table's M3 is still 3.4.
        var plate = Box(60, 30, 10);
        var plain = Node("op.hole", ("at", Vector(-15, 0, 5)), ("target", Ref(plate)), ("size", Choice("M3")));
        var trap = Node("op.hole", ("at", Vector(15, 0, 5)), ("target", Ref(plain)), ("kind", Choice("nut")));
        var graph = Tabled(Linked(plate, plain, trap));
        graph = graph.WithRow(TableKind.Screws, TableLibrary.Swarf.Row(TableKind.Screws, "M3")!.With("clearance", Mm(3.6)));
        var doubt = Assert.Single(TableKind.Nuts.Doubts(graph.Row(TableKind.Nuts, "M3")!, graph.Tables));
        Assert.Contains("3.4 mm", doubt);
        Assert.Contains("3.6 mm", doubt);
        var warned = Assert.Single((await Last(graph)).Warnings, w => w.Code == BuiltIn.RowFigures);
        Assert.Contains("screw table", warned.Message);
        Assert.Contains("3.6 mm", warned.Message);
        // Agreeing, nothing is said.
        Assert.Empty(TableKind.Nuts.Doubts(TableLibrary.Swarf.Row(TableKind.Nuts, "M3")!, Tabled(Linked(plate)).Tables));
    }

    [Fact]
    public void A_hole_that_ends_before_its_pocket_says_so()
    {
        var refused = Assert.Throws<Refused>(() => NutTraps.Trapped(Plate30(), [On(Plate30(), new Point3D(0, 0, 5))], "M3 nut", 5.5, 2.4, 3.4, 0.2, NutTraps.FromSide, false,
                                                                    1.5, null, 0, 0, 20, 2, NutTraps.NoBridging, 0, []));
        Assert.Equal("swarf.nut-depth", refused.Code);
        Assert.Contains("ends before", refused.Said);
    }

    [Fact]
    public void A_pocket_on_a_round_face_doesnt_break_out_where_the_face_curves_away()
    {
        // A D-shaped bar, a Ø30 cylinder along Y cut flat at z = 5: from its round underside, and from the flat to the far
        // (round) side. The face curving away above the pocket's mouth isn't a side the nut breaks out of.
        var bar = ((Part)new Cylinder(15, 40)).Rotated(Axis3D.XAxis, Angle.FromDegrees(90));
        var d = bar.Subtract(Placement.At(new Point3D(0, 0, 15)) * new Box(40, 50, 20)).Value;
        foreach (var (at, entry) in new[] { (new Point3D(0, 0, -15), NutTraps.FromFace), (new Point3D(0, 0, 5), NutTraps.FromFar) })
        {
            var said = new List<NutTraps.Finding>();
            NutTraps.Trapped(d, [On(d, at)], "M3 nut", 5.5, 2.4, 3.4, 0.2, entry, true, 0, null, 0, 0, 0, 0, NutTraps.NoBridging, 0, said);
            Assert.DoesNotContain(said, f => f.Code == "swarf.nut-wall");
            Assert.Contains(said, f => f.Code == "swarf.nut-face");
        }
    }

    [Theory]
    [InlineData("Face", "none", 0.2, "Nut goes in must be")]
    [InlineData("face", "Stepped", 0.2, "Bridging must be")]
    [InlineData("face", "stepped", 0, "Layer height must be more than 0")]
    public void The_exported_code_refuses_a_word_or_a_layer_it_doesnt_take_in_the_apps_words(string entry, string bridging, double layer, string said)
    {
        var refused = Assert.Throws<Refused>(() => NutTraps.Trapped(Plate30(), [On(Plate30(), new Point3D(0, 0, 5))], "M3 nut", 5.5, 2.4, 3.4, 0.2, entry, true, 0, null,
                                                                    0, 0, 0, 0, bridging, layer, []));
        Assert.Equal("swarf.wrong-argument", refused.Code);
        Assert.Contains(said, refused.Said);
        // What to give, never an empty Try: the choices, or the least figure.
        Assert.Contains(layer == 0 ? "more than 0" : "\"", refused.Try);
    }
}
