using System.Numerics;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// The print checks' geometry against shapes whose answer is known by construction: a ball's cap past 45°, a cone at
/// and past the limit, a ledge, a bridge short and long, a small hole lying flat; a plate, a wedge, a fin, a tube, a shell,
/// a hole near a face, a rib standing proud, and a part with no thin wall. Every figure is checked against the shape's own,
/// worked by hand; the work is counted, never timed.
/// </summary>
public sealed class PrintGeometryTests
{
    private static readonly Vector3 Down = -Vector3.UnitZ;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static PrintFound Check(Shape shape, Vector3? down = null, PrintLimits? limits = null, bool walls = true) =>
        PrintGeometry.Check([new PrintItem(new Part(shape), [0])], down ?? Down, limits ?? PrintLimits.Default, walls, cancellationToken: Token);

    private static Shape Box(double x, double y, double z, double atX = 0, double atY = 0, double atZ = 0) =>
        global::Kerf.Construction.Primitives.Box(x, y, z).Value.Shape.Moved(Placement.Translation(new Vector3D(atX, atY, atZ)));

    private static IEnumerable<PrintRegion> Of(PrintFound found, PrintRegionKind kind) => found.Regions.Where(r => r.Kind == kind);

    [Fact]
    public void A_box_on_the_bed_has_no_overhang_and_rests_on_its_bottom()
    {
        var found = Check(Box(20, 20, 10));
        Assert.Empty(found.Regions);
        Assert.Single(found.OnBed);
        Assert.True(found.FlatBase);
        Assert.Equal(new Vector3(20, 20, 10), found.Size);
    }

    [Fact]
    public void A_joined_part_turned_and_then_moved_is_closed_and_found_as_it_was_unmoved()
    {
        // Kerf request 47: Kerf's own mesh of this part, turned and moved, is open at six edges, so its walls couldn't be
        // measured. The checks' mesh is the as-drawn mesh moved: closed, and the same findings turned with the part.
        var joined = (new Part(Box(40, 20, 10, -20, -10, 0)) + Box(5, 5, 5, 12.5, 2.5, 10)).Shape;
        var unmoved = Check(joined, -Vector3.UnitY); // the way that is down once turned
        var found = Check(joined.Rotated(Axis3D.XAxis, Angle.FromDegrees(90)).Translated(new Vector3D(0, 0, 10)));
        Assert.Empty(unmoved.NotClosed);
        Assert.Empty(found.NotClosed);
        Assert.Equal(unmoved.Samples, found.Samples);
        Assert.Equal(unmoved.Regions.Select(r => (r.Kind, Math.Round(r.Area, 3))), found.Regions.Select(r => (r.Kind, Math.Round(r.Area, 3))));
    }

    [Fact]
    public void A_balls_underside_is_the_cap_past_the_limit_not_the_whole_ball()
    {
        // r = 10: the cap within 45° of the bottom pole faces down more than 45° from vertical: 2πr²(1 − cos 45°).
        var found = Check(global::Kerf.Construction.Primitives.Sphere(10).Value.Shape, walls: false);
        var overhang = Assert.Single(Of(found, PrintRegionKind.Overhang));
        var cap = 2 * Math.PI * 100 * (1 - Math.Cos(Math.PI / 4));
        Assert.InRange(overhang.Area, cap * 0.995, cap * 1.005);
        Assert.InRange(overhang.Figure, 89, 90);
        Assert.False(overhang.WholeFaces);
        Assert.False(found.FlatBase); // a ball stands on a point
    }

    [Fact]
    public void A_cone_at_exactly_the_limit_is_not_said_and_one_past_it_is_whole()
    {
        // Widening upwards by its height: exactly 45° from vertical, as a countersink drilled from below is.
        Assert.Empty(Check(global::Kerf.Construction.Primitives.Cone(5, 10, 5).Value.Shape, walls: false).Regions);

        // Widening by 6 over 5: atan(6/5) = 50.19° from vertical, all of its side; its area π(r1 + r2)·slant.
        var found = Check(global::Kerf.Construction.Primitives.Cone(5, 11, 5).Value.Shape, walls: false);
        var side = Assert.Single(Of(found, PrintRegionKind.Overhang));
        var area = Math.PI * 16 * Math.Sqrt(25 + 36);
        Assert.InRange(side.Area, area * 0.995, area * 1.001);
        Assert.InRange(side.Figure, 50.0, 50.4);
    }

    [Fact]
    public void A_ledge_is_an_overhang_held_on_one_side()
    {
        // A block with a 10 × 20 shelf at its top, 2 mm thick, sticking out from one side: its underside is held only at the block.
        var shape = Box(20, 20, 10) + (Box(10, 20, 2, 20, 0, 8));
        var found = Check(shape, walls: false);
        var ledge = Assert.Single(Of(found, PrintRegionKind.Overhang));
        Assert.Equal(200, ledge.Area, 6);
        Assert.Equal(90, ledge.Figure, 3);
        Assert.True(ledge.WholeFaces);
    }

    [Fact]
    public void A_doorway_is_a_bridge_when_short_and_a_long_bridge_when_not()
    {
        // A wall 30 long and 10 thick with a doorway 8 wide and 6 high through it: its ceiling is held at both jambs.
        var shortDoor = Box(30, 10, 10) - (Box(8, 10, 6, 11, 0, 0));
        var bridge = Assert.Single(Check(shortDoor, walls: false).Regions);
        Assert.Equal(PrintRegionKind.Bridge, bridge.Kind);
        Assert.Equal(8, bridge.Figure, 4);
        Assert.Equal(80, bridge.Area, 6);

        var longDoor = Box(40, 10, 10) - (Box(14, 10, 6, 13, 0, 0));
        var sagging = Assert.Single(Check(longDoor, walls: false).Regions);
        Assert.Equal(PrintRegionKind.LongBridge, sagging.Kind);
        Assert.Equal(14, sagging.Figure, 4);
    }

    [Fact]
    public void A_small_hole_lying_flat_is_left_out_and_a_large_one_is_not()
    {
        Shape Drilled(double diameter) =>
            Box(20, 20, 20) - (global::Kerf.Construction.Primitives.Cylinder(diameter / 2, 20, Frame3D.At(new Point3D(0, 10, 10), new Vector3D(0, 1, 0), new Vector3D(1, 0, 0))).Value.Shape);
        var small = Check(Drilled(5), walls: false);
        Assert.Empty(small.Regions);
        Assert.Equal(1, small.SmallHoles);

        var large = Check(Drilled(10), walls: false);
        Assert.Equal(0, large.SmallHoles);
        var top = Assert.Single(Of(large, PrintRegionKind.Overhang));
        // The hole's top, within 45° of straight up: a quarter of its circumference, 20 long: (π·10/4)·20.
        Assert.InRange(top.Area, Math.PI * 10 / 4 * 20 * 0.99, Math.PI * 10 / 4 * 20 * 1.01);
    }

    [Fact]
    public void Turned_onto_its_side_the_size_and_the_bed_follow()
    {
        // 20 × 10 × 5, its −Y side down: across the bed 20 by 5, and 10 tall.
        var found = Check(Box(20, 10, 5), new Vector3(0, -1, 0), walls: false);
        Assert.Equal(20, found.Size.X, 3);
        Assert.Equal(5, found.Size.Y, 3);
        Assert.Equal(10, found.Size.Z, 3);
        Assert.Single(found.OnBed);
        Assert.Empty(found.Regions);
    }

    [Fact]
    public void A_small_hole_tilted_is_left_out_and_a_cove_and_a_groove_are_judged_as_any_face()
    {
        // A Ø5 bore at 10° to the bed: a whole round, so left out at any tilt.
        var tilt = 10 * Math.PI / 180;
        var tilted = Box(20, 20, 20) - global::Kerf.Construction.Primitives.Cylinder(2.5, 30, Frame3D.At(new Point3D(-3, 10, 10 - 3 * Math.Tan(tilt)), new Vector3D(0, 1, 0), new Vector3D(Math.Cos(tilt), 0, Math.Sin(tilt)))).Value.Shape;
        var found = Check(tilted, walls: false);
        Assert.Equal(1, found.SmallHoles);
        Assert.Empty(found.Regions);

        // A half-round groove r 1.5 along a wall: no whole bore, so its upper half is an overhang.
        var groove = Box(20, 20, 10) - global::Kerf.Construction.Primitives.Cylinder(1.5, 20, Frame3D.At(new Point3D(0, 0, 5), new Vector3D(1, 0, 0), new Vector3D(0, 1, 0))).Value.Shape;
        var grooved = Check(groove, walls: false);
        Assert.Equal(0, grooved.SmallHoles);
        Assert.Single(Of(grooved, PrintRegionKind.Overhang));

        // A concave cove r 2 in the corner under a ledge: judged by its slope, one overhang with the ledge's underside.
        var ledge = Box(20, 20, 10) + Box(10, 20, 2, 20, 0, 8) + (Box(2, 20, 2, 20, 0, 6) - global::Kerf.Construction.Primitives.Cylinder(2, 20, Frame3D.At(new Point3D(22, 0, 6), new Vector3D(1, 0, 0), new Vector3D(0, 1, 0))).Value.Shape);
        var coved = Check(ledge, walls: false);
        Assert.Equal(0, coved.SmallHoles);
        var under = Assert.Single(Of(coved, PrintRegionKind.Overhang));
        Assert.True(under.Area > 160); // the ledge's free underside, 8 × 20, and the cove's steep part with it

        // A Ø5 bore through two posts and the lintel between them, its top half open under the lintel there: that stretch
        // is an overhang, never left out as a small hole.
        var posts = Box(30, 10, 12) - Box(10, 10, 6, 10, 0, 0) - global::Kerf.Construction.Primitives.Cylinder(2.5, 30, Frame3D.At(new Point3D(0, 5, 6), new Vector3D(0, 1, 0), new Vector3D(1, 0, 0))).Value.Shape;
        var lintel = Check(posts, walls: false);
        Assert.Contains(Of(lintel, PrintRegionKind.Overhang).Concat(Of(lintel, PrintRegionKind.LongBridge)).Concat(Of(lintel, PrintRegionKind.Bridge)),
                        r => r.Box.Min.X < 19 && r.Box.Max.X > 11 && r.Box.Max.Z > 7);

        // A half-round Ø5 groove along a ledge's ceiling: no whole bore, an overhang.
        var ceiling = Box(20, 20, 10) + Box(10, 20, 2, 20, 0, 8) - global::Kerf.Construction.Primitives.Cylinder(2.5, 20, Frame3D.At(new Point3D(25, 0, 8), new Vector3D(1, 0, 0), new Vector3D(0, 1, 0))).Value.Shape;
        var grooved2 = Check(ceiling, walls: false);
        Assert.Equal(0, grooved2.SmallHoles);
        Assert.NotEmpty(Of(grooved2, PrintRegionKind.Overhang));
    }

    [Fact]
    public void Plates_under_the_limit_are_one_wall_each_and_those_at_it_are_none()
    {
        Assert.Single(Of(Check(Box(30, 30, 0.77)), PrintRegionKind.ThinWall));
        Assert.Empty(Of(Check(Box(30, 30, 0.79)), PrintRegionKind.ThinWall));
    }

    [Fact]
    public void A_web_between_two_holes_is_one_thin_wall()
    {
        // Two Ø4 holes 4.5 apart, centre to centre: a web of 0.5 between them.
        var web = Box(30, 20, 10) - global::Kerf.Construction.Primitives.Cylinder(2, 10, Frame3D.At(new Point3D(12.75, 10, 0))).Value.Shape - global::Kerf.Construction.Primitives.Cylinder(2, 10, Frame3D.At(new Point3D(17.25, 10, 0))).Value.Shape;
        var wall = Assert.Single(Of(Check(web), PrintRegionKind.ThinWall));
        Assert.InRange(wall.Figure, 0.49, 0.52);
    }

    [Fact]
    public void A_cone_has_a_sharp_tip_not_thin_walls_and_its_rim_on_the_bed_says_nothing()
    {
        var found = Check(global::Kerf.Construction.Primitives.Cone(10, 0, 20).Value.Shape);
        Assert.Empty(Of(found, PrintRegionKind.ThinWall));
        var tip = Assert.Single(Of(found, PrintRegionKind.SharpEdge));
        Assert.True(tip.Box.Min.Z > 15); // near the tip, at the top: the rim, on the bed, isn't said
    }

    [Fact]
    public void A_plate_thinner_than_the_limit_is_thin_all_over_and_reads_its_thickness()
    {
        var found = Check(Box(30, 30, 0.5));
        var plate = Assert.Single(Of(found, PrintRegionKind.ThinWall));
        Assert.InRange(plate.Figure, 0.499, 0.502);
        // Both its sides read 0.5, joined as one wall, its area one side's: 30 × 30. Its rim reads across the plate, 30 mm.
        Assert.InRange(plate.Area, 900 * 0.98, 900 * 1.02);
        Assert.Equal(0, found.Samples.Unread);
    }

    [Fact]
    public void A_plate_at_or_over_the_limit_is_not_thin()
    {
        Assert.Empty(Of(Check(Box(30, 30, 1)), PrintRegionKind.ThinWall));
        // Exactly the limit is at it, not under it.
        Assert.Empty(Of(Check(Box(30, 30, 0.8)), PrintRegionKind.ThinWall));
    }

    [Fact]
    public void A_wedge_is_thin_from_where_it_reaches_the_limit_to_its_edge()
    {
        // 50 long, 5 high at x = 0 and nothing at x = 50: 5(1 − x/50) < 0.8 − 0.02 from x = 42.2 on.
        var wedge = global::Kerf.Construction.Primitives.Wedge(50, 5, 20, new global::Kerf.Construction.WedgeOptions { TopMinimum = (0, 0), TopMaximum = (0, 20) }).Value.Shape;
        var found = Check(wedge);
        var thin = Assert.Single(Of(found, PrintRegionKind.ThinWall));
        Assert.InRange(thin.Box.Min.X, 42.2 - 0.5, 42.2 + 0.5);
        // The wall reaches to within the limit of its knife edge; there the material is the edge's, said once.
        Assert.InRange(thin.Box.Max.X, 48.5, 50.01);
        Assert.InRange(thin.Figure, 0, 0.3);
        Assert.True(Of(found, PrintRegionKind.SharpEdge).Count() == 1, string.Join("; ", Of(found, PrintRegionKind.SharpEdge).Select(e => $"{e.Box.Min}-{e.Box.Max} face {e.Faces[0]}")));
    }

    [Fact]
    public void A_tapered_rib_with_a_flat_top_is_a_thin_wall_whatever_the_angle_between_its_sides()
    {
        // Ribs 5 tall and 20 long, tops 0.4 wide, their sides 35° and 45° apart: their sides share no edge, so the thin
        // top is a wall; no edge of them is sharp (the top meets each side at more than 90°).
        foreach (var degrees in new[] { 35.0, 45.0 })
        {
            var half = Math.Tan(degrees / 2 * Math.PI / 180) * 5;
            var rib = global::Kerf.Construction.Primitives.Wedge(0.4 + 2 * half, 5, 20, new global::Kerf.Construction.WedgeOptions { TopMinimum = (half, 0), TopMaximum = (half + 0.4, 20) }).Value.Shape;
            var found = Check(rib);
            Assert.True(Of(found, PrintRegionKind.ThinWall).Count() == 1, string.Join("; ", Of(found, PrintRegionKind.ThinWall).Select(e => $"{e.Box.Min}-{e.Box.Max} {e.Figure} f{string.Join(",", e.Faces)}")));
            var wall = Assert.Single(Of(found, PrintRegionKind.ThinWall));
            Assert.True(wall.Figure is > 0.3 and < 0.6, $"{degrees}°: {wall.Figure}"); // along its leaning normal, half a spacing below the top
            Assert.DoesNotContain(Of(found, PrintRegionKind.SharpEdge), e => e.Box.Min.Y > 1); // nothing sharp at its top
        }
    }

    [Fact]
    public void A_steep_point_whose_rays_graze_still_has_its_sharp_tip_said()
    {
        // A cone of 80° at its point, standing on its base: its tip, away from the bed, is a sharp edge by its shape.
        var cone = global::Kerf.Construction.Primitives.Cone(10, 0, 10 / Math.Tan(40 * Math.PI / 180)).Value.Shape;
        var tip = Assert.Single(Of(Check(cone), PrintRegionKind.SharpEdge));
        Assert.True(tip.Box.Min.Z > 10);
    }

    [Fact]
    public void A_fin_on_a_block_is_thin_and_the_block_is_not()
    {
        var shape = Box(20, 20, 10) + (Box(0.5, 10, 8, 9.75, 5, 10));
        var fin = Assert.Single(Of(Check(shape), PrintRegionKind.ThinWall));
        Assert.InRange(fin.Figure, 0.499, 0.502);
        Assert.InRange(fin.Box.Min.Z, 10 - 0.01, 18);
    }

    [Fact]
    public void A_tube_of_wall_0_6_reads_0_6()
    {
        var tube = global::Kerf.Construction.Primitives.Cylinder(5, 20).Value.Shape - (global::Kerf.Construction.Primitives.Cylinder(4.4, 20).Value.Shape);
        var wall = Assert.Single(Of(Check(tube), PrintRegionKind.ThinWall));
        Assert.InRange(wall.Figure, 0.58, 0.61);
    }

    [Fact]
    public void A_hollow_box_of_wall_0_6_reads_0_6()
    {
        var shell = Box(20, 20, 20) - (Box(18.8, 18.8, 18.8, 0.6, 0.6, 0.6));
        var walls = Of(Check(shell), PrintRegionKind.ThinWall).ToList();
        Assert.NotEmpty(walls);
        Assert.All(walls, w => Assert.InRange(w.Figure, 0.599, 0.602));
    }

    [Fact]
    public void A_hole_near_a_face_leaves_a_thin_wall_between_them()
    {
        // A Ø3 hole whose side comes within 0.5 of the block's side.
        var shape = Box(20, 20, 10) - (global::Kerf.Construction.Primitives.Cylinder(1.5, 10, Frame3D.At(new Point3D(2, 10, 0))).Value.Shape);
        var wall = Assert.Single(Of(Check(shape), PrintRegionKind.ThinWall));
        Assert.InRange(wall.Figure, 0.49, 0.52);
    }

    [Fact]
    public void A_rib_standing_0_3_proud_is_no_wall_and_a_sound_part_has_none()
    {
        // As embossed text stands: 2 mm wide strokes, 0.3 mm proud. Its height isn't a thickness: across it, it is 2 mm.
        var embossed = Box(30, 30, 3) + (Box(20, 2, 0.3, 5, 14, 3));
        Assert.Empty(Of(Check(embossed), PrintRegionKind.ThinWall));

        // A block with holes well inside it, sharp outside corners and a round boss: nothing thin, no false alarm.
        var sound = Box(40, 30, 10) - (global::Kerf.Construction.Primitives.Cylinder(1.5, 10, Frame3D.At(new Point3D(10, 15, 0))).Value.Shape)
                                     - (global::Kerf.Construction.Primitives.Cylinder(1.5, 10, Frame3D.At(new Point3D(30, 15, 0))).Value.Shape)
                                     + (global::Kerf.Construction.Primitives.Cylinder(4, 5, Frame3D.At(new Point3D(20, 15, 10))).Value.Shape);
        var found = Check(sound);
        Assert.Empty(Of(found, PrintRegionKind.ThinWall));
        Assert.Equal(0, found.Samples.Unread);
    }

    [Fact]
    public void The_points_measured_are_counted_from_the_area_and_the_limit()
    {
        // A 30 × 30 × 10 block: 3,000 mm² of surface at a spacing of 0.4 mm is about 3000 / 0.16 = 18,750 points, and
        // each triangle at least its own one.
        var found = Check(Box(30, 30, 10));
        Assert.Equal(0.4, found.Spacing, 9);
        Assert.False(found.Coarse);
        Assert.True(found.Samples.Measured is > 18_000 and < 22_000, $"{found.Samples.Measured}");
    }

    [Fact]
    public void A_cancelled_check_stops()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() =>
            PrintGeometry.Check([new PrintItem(new Part(Box(10, 10, 10)), [0])], Down, PrintLimits.Default, cancellationToken: cancel.Token));
    }

    [Fact]
    public void The_turn_puts_the_way_down_onto_the_bed()
    {
        foreach (var d in new[] { -Vector3.UnitZ, Vector3.UnitZ, -Vector3.UnitY, Vector3.UnitX, Vector3.Normalize(new Vector3(1, -1, -1)) })
        {
            var turned = Vector3.Transform(d, PrintGeometry.Turning(d));
            Assert.Equal(-1, turned.Z, 5);
            var exactly = PrintGeometry.TurningExactly((d.X, d.Y, d.Z));
            var q = exactly is var (axis, degrees)
                ? Quaternion.CreateFromAxisAngle(new Vector3((float)axis.X, (float)axis.Y, (float)axis.Z), (float)(degrees * Math.PI / 180))
                : Quaternion.Identity;
            Assert.Equal(-1, Vector3.Transform(d, q).Z, 5);
        }
    }
}
