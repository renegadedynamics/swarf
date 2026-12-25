using Kerf.Construction;
using Kerf.Drawing;
using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Topology;
using Xunit;
using static Kerf.Modeling.Operations;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The faults of Kerf's that Swarf covers for (C37, whose table has every check and its test here), each shown by Kerf alone. A test here fails once its
/// fault is gone, and says what of Swarf's can go. Run them first when a new Kerf is taken: <c>--filter FullyQualifiedName~KerfStillTests</c>.
/// </summary>
/// <remarks>Nothing of Swarf's is called here, so that no check of its own can hide that a fault is mended.</remarks>
public class KerfStillTests
{
    private static readonly Alignment Up = new(Align.Center, Align.Center, Align.Minimum);

    private static Point3D P(double x, double y, double z = 0) => new(x, y, z);

    private static void Still(bool faulty, string now, string go) => Assert.True(faulty, $"Kerf no longer does this ({now}). {go}");

    private static bool Said<T>(Kerf.Result<T> made, string code) => made.Diagnostics.Any(d => d.Code.Value == code);

    private static bool Warns<T>(Kerf.Result<T> made) => made.Diagnostics.Any(d => d.Severity == Kerf.Severity.Warning);

    private static Face Facing(Part part, Vector3D way) => part.Faces().Where(f => f.GeometryKind == GeometryKind.Plane).MaxBy(f => f.NormalAt().Dot(way * (1 / way.Magnitude)))!;

    // Where what stood on the origin stands so far out along a way, pointing along it.
    private static Placement Towards(Vector3D way, double @out)
    {
        var u = way * (1 / way.Magnitude);
        var side = Math.Abs(u.X) < 0.9 ? new Vector3D(1, 0, 0).Cross(u) : new Vector3D(0, 1, 0).Cross(u);
        return Placement.FromFrame(Frame3D.At(P(u.X * @out, u.Y * @out, u.Z * @out), new Direction3D(side.X, side.Y, side.Z), new Direction3D(u.X, u.Y, u.Z)));
    }

    private static Part Within(params (Vector3D Way, double Out)[] faces) =>
        faces.Aggregate((Part)new Box(400, 400, 400), (part, f) => (Part)(part - Towards(f.Way, f.Out) * new Box(2000, 2000, 2000, align: Up)));

    private static Part Turned(params IShape[] outline) => Revolve(FillOutline(new Curve().Add(outline).Value).Value, Axis3D.YAxis, Angle.FromDegrees(360)).Value;

    // ----- Shells

    [Fact]
    public void A_bowls_outside_wall_stops_short_of_its_opening()
    {
        var bowl = Turned(new Bezier(P(20, 0), P(35, 10), P(30, 40), P(40, 60)), new Polyline(P(40, 60), P(0, 60), P(0, 0), P(20, 0)));
        var made = Offset(bowl, 40, new ModelOffsetOptions { Openings = [Facing(bowl, new(0, 1, 0))] });
        var loosest = made.TryGetValue(out var shell) ? shell.Edges().Max(e => e.Tolerance) : 0;
        Still(loosest > 10, $"Kerf #156: a wall 40 mm thick is held to {loosest:G3} mm, or refused: {made.Error}", "Take the gap out of Shells.StopsShort.");
    }

    [Fact]
    public void A_shell_opened_through_a_face_with_rounded_edges_is_left_closed()
    {
        Part box = new Box(40, 30, 20, align: Up);
        var solid = Fillet(box, box.Edges(), 3).Value;
        var made = Offset(solid, -2, new ModelOffsetOptions { Openings = [Facing(solid, new(0, 0, 1))] });
        var across = made.TryGetValue(out var shell) ? shell.Faces().Count(f => ((Shape)f).DistanceTo(P(0, 0, 20)) < 1e-6) : 0;
        Still(across > 0, $"Kerf #179: {across} faces across the opening, or refused: {made.Error}", "Take the shell that doesn't open out of Shells.StopsShort.");
    }

    [Fact]
    public void Sharp_corners_inside_a_solid_leave_a_wall_too_thin()
    {
        var solid = Within((new(0, -3, 1), 10.5), (new(0, 0, 1), 16), (new(0, 0, -1), 0), (new(0, 1, 0), 10), (new(-2, -2, 1), 10.5), (new(2, -2, 1), 10.5));
        double By(JoinKind join) => Offset(solid, -2.6, new ModelOffsetOptions { Openings = [Facing(solid, new(0, -3, 1))], Join = join }).Value.Volume;
        var (sharp, right) = (By(JoinKind.Intersection), By(JoinKind.Arc));
        Still(right - sharp > 1, $"Kerf #180: {sharp} mm³ with sharp corners, {right} mm³ right", "Take out Shells.Made's shelling as rounded, and Shells.Thinnest with what Judged says of it.");
    }

    [Fact]
    public void A_bar_cut_by_slanted_planes_shells_too_full()
    {
        var solid = (Part)(Within((new(2, 1, -3), 11.22810014347923), (new(-1, 2, 0), 13.142783324300677), (new(3, 0, 3), 13.795658670736318), (new(2, -2, 1), 14.484291479217024)) &
            Towards(new(-1, -1, 1), 0) * new Cylinder(9.871780601270395, 300));
        var made = Offset(solid, -1.2626536003605713, new ModelOffsetOptions { Openings = [Facing(solid, new(2, 1, -3))], Join = JoinKind.Intersection });
        Still(made.TryGetValue(out var shell) && shell.Volume > 9000, $"Kerf #215: {shell?.Volume} mm³, where 7934 is right, or refused: {made.Error}", "Take out Shells.Overfull, AtMost, Holds, Layer, Beyond and Bulges.");
    }

    [Fact]
    public void An_outward_wall_over_a_lofted_side_isnt_true_at_its_rim()
    {
        static Sketch Ring(double r, double z) => Placement.Translation(0, 0, z) * new Circle(r);
        var cup = Loft([Ring(12, 0), Ring(13.5, 7), Ring(18, 18)]).Value.Part;
        var made = Offset(cup, 2, new ModelOffsetOptions { Openings = [Facing(cup, new(0, 0, 1))] }).Value;
        var rims = made.Edges().Where(e => Math.Abs(e.PositionAt(0.3).Z - 18) < 1e-6).Select(e => Enumerable.Range(0, 400).Select(i => e.PositionAt(i / 400.0)).Select(p => Math.Sqrt((p.X * p.X) + (p.Y * p.Y))).ToList());
        var most = rims.Max(r => r.Max() - r.Min());
        Still(most > 1e-4, $"Kerf #162: the rim is round to {most:G3} mm", "Take out OffsetChecks.Rim.");
    }

    // ----- Faces moved and thickened

    private static bool Flat(Face f, double z) => f.GeometryKind == GeometryKind.Plane && Math.Abs(f.Center().Z - z) < 1e-6;

    [Fact]
    public void A_face_moves_out_through_another()
    {
        var pocketed = (Part)(new Box(40, 30, 10, align: Up) - Placement.Translation(0, 0, 6) * new Cylinder(5, 10, align: Up));
        var made = OffsetFaces(pocketed, pocketed.Faces().Where(f => Flat(f, 6)).ToList(), -7);
        Still(made.TryGetValue(out var moved) && moved.IsValid && !Warns(made), $"Kerf #192: {made.Error}", "Take FaceMoves.Judged and what it asks out, but for the words of a face moved too far.");
    }

    [Fact]
    public void A_right_move_of_a_face_is_thrown_away_for_its_volume()
    {
        static Sketch At(double h) => Placement.Translation(0, 0, h) * new Rectangle(6 + (2 * h), 18 - (2 * h));
        var block = Loft([At(0), At(2)], new ModelLoftOptions { Interpolation = LoftInterpolation.Straight }).Value.Part;
        var made = OffsetFaces(block, [Facing(block, new(0, 0, 1))], 2);
        Still(made.Error?.Message.Contains("its volume changed by", StringComparison.Ordinal) == true, $"Kerf #183: {(made.IsSuccess ? $"made, {made.Value.Volume} mm³ where 538.667 is right" : made.Error)}", "Take swarf.move-faces-unconfirmed out of FaceMoves.Couldnt.");
    }

    [Fact]
    public void No_face_of_a_solid_with_a_cavity_can_be_moved()
    {
        var hollow = (Part)(new Box(40, 30, 10, align: Up) - Placement.Translation(0, 0, 3) * new Box(10, 10, 4, align: Up));
        var made = OffsetFaces(hollow, hollow.Faces().Where(f => Flat(f, 10)).ToList(), 1);
        Still(made.Error?.Code.Value == "offset.failed", $"Kerf #194: moved, {(made.IsSuccess ? made.Value.Volume : 0)} mm³", "Take the hollow, and see whether the free-curved faces can go too (Kerf #193), out of FaceMoves.Couldnt.");
    }

    [Fact]
    public void Faces_that_meet_at_a_corner_are_thickened_apart()
    {
        Part box = new Box(20, 20, 20);
        var made = Thicken(new Sketch(box.Faces().Where(f => f.Center().Z > 9 || f.Center().X > 9).Select(f => (Shape)f)), 2);
        Still(made.TryGetValue(out var solid) && solid.Solids().Count == 2, $"Kerf #113: {(made.IsSuccess ? $"{made.Value.Volume} mm³, where the corner filled is 1680" : made.Error)}", "Take the corners, open and past, out of ThickenedFaces.");
    }

    [Fact]
    public void A_wall_thickened_through_itself_is_called_valid()
    {
        static Shape Wall(double z) => ShapeFactory.FromEdges([new Spline(P(0, 0, z), P(30, 0, z), P(42, 8, z), P(40, 25, z), P(25, 28, z), P(18, 15, z), P(16, 1, z)).Edges()[0]]).Value.AsShape();
        var made = Thicken(SurfaceLoft([Wall(0), Wall(20)]).Value.Surface, -3);
        Still(made.TryGetValue(out var solid) && solid.IsValid && !Warns(made), $"Kerf #130: {made.Error} {string.Join(", ", made.Diagnostics.Select(d => d.Code.Value))}", "Take swarf.thicken-walls-meet out of ThickenedFaces.");
    }

    // ----- Rounds and offsets

    // Kerf's own changelog has it among its known faults; it has no issue.
    [Fact]
    public void A_round_takes_a_pin_beside_it_away()
    {
        Part box = new Box(20, 15, 10);
        var rounded = Fillet(box, [box.Edges().Where(e => Math.Abs(e.PositionAt(0).Z - e.PositionAt(1).Z) > 9).MaxBy(e => e.Center().X + e.Center().Y)!], 5).Value;
        var pinned = rounded.Add(new Part(new Cylinder(0.2, 1)).Moved(Placement.Translation(-9, 0, 5.5))).Value;
        var made = Fillet(pinned, pinned.Edges().Where(e => new[] { 0, 0.5, 1 }.All(t => Math.Abs(e.PositionAt(t).Z - 5) < 1e-6) && e.Radius is not 0.2).ToList(), 3);
        var top = made.TryGetValue(out var solid) ? solid.Bounds().Value.Maximum.Z : 6;
        Still(top < 5.5 && !Warns(made), $"issue to be filed: the pin's top is at {top}, or it is said: {made.Error}", "Take Losses.Gone, and what calls it, out.");
    }

    [Fact]
    public void An_offset_loses_a_piece_a_hole_closes_round()
    {
        var ring = new Sketch(new Circle(20)).Subtract(new Sketch(new Circle(14))).Value.Subtract(new Sketch(new Rectangle(30, 6)).Moved(Placement.Translation(17, 0, 0))).Value;
        var made = Offset(new Sketch(new Rectangle(60, 60)).Subtract(ring).Value, -4);
        Still(made.TryGetValue(out var left) && left.Faces().Count == 1 && !Warns(made), $"Kerf #119: {(made.IsSuccess ? $"{made.Value.Faces().Count} pieces" : made.Error)}", "Take Losses.Shut, and what calls it, out.");
    }

    [Fact]
    public void The_one_corner_of_a_single_closed_curve_isnt_rounded()
    {
        var drop = ShapeFactory.FromCurve(new BSplineCurve3D([P(0, 0), P(12, 14), P(-12, 14), P(0, 0)], [0.0, 1], [4, 4], 3, false, default)).Value;
        var sketch = new Sketch([(Shape)ShapeFactory.FromWire(ShapeFactory.FromEdgesInAnyOrder([drop]).Value, planarOnly: true).Value]);
        Still(Fillet(sketch, sketch.Vertices(), 0.5).Error?.Code.Value == "modeling.fillet-failed", "Kerf #157: it is rounded", "SketchShapes.Rounded needs no second try, with the outline in halves.");
    }

    [Fact]
    public void A_face_whose_hole_touches_its_outline_isnt_made_of_wires()
    {
        var hole = new Sketch(new Circle(3)).Moved(Placement.Translation(7, 0, 0));
        Still(ShapeFactory.FromWires(new Sketch(new Rectangle(20, 20)).Wires()[0], [hole.Wires()[0]]).IsFailure, "Kerf #124: it is made", "Take Covering.CutOut out.");
    }

    // ----- Sweeps

    [Fact]
    public void A_sweep_through_sections_runs_past_them_and_swells_between()
    {
        Edge path = new Line(P(0, 0, 0), P(0, 0, 30)).Edges()[0];
        double[] discs = [5, 5, 5, 1, 5, 5];
        var made = Sweep(discs.Select((r, i) => (IShape)new Sketch(new Circle(r)).Moved(Placement.Translation(0, 0, 6 * i))), [path], new ModelSweepOptions { Multisection = true });
        var most = ShapeExtensions.Bounds(made.Value.Shape).Value.Maximum.X;
        Still(most > 6, $"Kerf #115: out to {most}, where the widest section is 5", "Take Sweeping's stretches and swarf.sweep-strays out, but for a section turned far in one step.");
    }

    [Fact]
    public void A_sweep_turned_to_a_shorter_rail_leans()
    {
        Edge path = new Line(P(0, 0, 0), P(0, 0, 50)).Edges()[0], rail = new Line(P(10, 0, 0), P(10, 0, 25)).Edges()[0];
        var made = Sweep([new Rectangle(6, 6)], [path], new ModelSweepOptions { Frame = ModelSweepFrame.Rail(ShapeFactory.FromEdges([rail]).Value) });
        Still(made.IsSuccess && made.Value.Shape.Volume < 1790, $"Kerf #117: {(made.IsSuccess ? made.Value.Shape.Volume : 0)} mm³ of 1800", "Take Sweeping.Beside's own pairing of the rail out, and what it says of a rail that leans.");
    }

    [Fact]
    public void A_ring_swept_through_sections_creases_where_it_begins()
    {
        var circle = new CenterArc(P(0, 0, 0), 40, Angle.Zero, Angle.FromDegrees(360));
        double From(double start) => Sweep([new Curve(circle.Edges()).PlacementAt(start) * new Circle(3), new Curve(circle.Edges()).PlacementAt(start + 0.5) * new Circle(6)],
            circle, new ModelSweepOptions { Multisection = true }).Value.Shape.Volume;
        var (one, other) = (From(0), From(0.1));
        Still(Math.Abs(one - other) > 1, $"Kerf #121: {one} mm³ wherever it begins", "Take swarf.sweep-crease out of Sweeping.");
    }

    [Fact]
    public void A_cone_along_a_trimmed_line_begins_where_the_whole_line_did()
    {
        var path = ShapeFactory.Line(P(0, 0, 0), P(0, 0, 30)).Value.Trim(0.5, 1);
        static IShape At(double r, double z) => new Sketch(new Circle(r)).Moved(Placement.Translation(0, 0, z));
        var made = Sweep([At(2, 15), At(8, 30)], [path], new ModelSweepOptions { Multisection = true });
        Still(made.IsFailure, $"issue to be filed: made, {(made.IsSuccess ? made.Value.Shape.Volume : 0)} mm³ of {5 * Math.PI * 84}", "Sweeping's Route.Piece needn't draw straight pieces afresh.");
    }

    [Fact]
    public void A_sweep_judges_every_bend_by_its_largest_section()
    {
        var path = new Curve().Add([new CenterArc(P(20, 0, 0), 20, Angle.FromDegrees(180), Angle.FromDegrees(-90)), new CenterArc(P(20, 80, 0), 60, Angle.FromDegrees(-90), Angle.FromDegrees(90))]).Value;
        IShape At(double t, double side) => path.PlacementAt(t) * new Rectangle(side, side);
        var made = Sweep([At(0, 4), At(1, 36)], path, new ModelSweepOptions { Multisection = true });
        var reach = made.TryGetValue(out var swept) ? swept.Report.TightestExtent : 0;
        Still(reach > 10, $"Kerf #134: {reach} mm at the first bend, where the solid reaches 3.8 to 6.3: {made.Error}", "SweepFigures can say the tightest bend as what the solid does there.");
    }

    [Fact]
    public void A_square_spring_that_doesnt_fold_is_refused_as_one_that_does()
    {
        var path = ConnectEdges([new Helix(3, 24, 6).Edge]).Value[0];
        var made = Sweep((Sketch)(path.PlacementAt(0, frameMode: CurveFrameMode.Frenet) * new Rectangle(1.2, 1.2)), path,
            new ModelSweepOptions { Frame = ModelSweepFrame.Up(new Vector3D(0, 0, 1)), Corners = SweepCorners.Round, Tolerance = 3e-4 });
        Still(made.Error?.Code.Value == "construction.sweep-folds", $"Kerf #158: {(made.IsSuccess ? "made" : made.Error)}", "Take NearSweep's second tries, Clears and Unmade out.");
    }

    [Fact]
    public void A_rail_swept_at_Kerfs_own_tolerance_comes_out_wrong()
    {
        // A closed path through 48 places, beside one through 12.
        static Point3D On(double t) => P((80 + (14 * Math.Cos(2 * t))) * Math.Cos(t), (55 + (10 * Math.Cos(3 * t))) * Math.Sin(t), 34 + (16 * Math.Cos(t + 0.4)) + (7 * Math.Sin(2 * t)));
        var middle = new Spline(Enumerable.Range(0, 12).Select(i => On(i * Math.PI / 6)), true).Edges()[0];
        Point3D Inner(double t)
        {
            var (p, d) = (middle.PositionAt(t), middle.TangentAt(t));
            var s = 6 / Math.Sqrt((d.X * d.X) + (d.Y * d.Y));
            return P(p.X - (d.Y * s), p.Y + (d.X * s), p.Z);
        }

        var path = new Spline(Enumerable.Range(0, 48).Select(i => Inner(i / 48.0)), true).Edges()[0];
        var made = Sweep([new Curve(ShapeFactory.FromEdges([path]).Value).PlacementAt(0) * new Circle(1.2)], [path]);
        var off = made.TryGetValue(out var rail) ? Math.Abs(rail.Shape.Volume / (Math.PI * 1.44 * path.Length) - 1) : 0;
        Still(off > 1e-4, $"Kerf #181: right to {off:E1} of its volume", "NearSweep.Nearness can go, and Kerf's own tolerance be taken; see that its springs (Kerf #158) are still made.");
    }

    // ----- Lofts and patches

    private static Sketch Stood(double degrees, double twist) => (Sketch)(Placement.Rotation(Axis3D.ZAxis, Angle.FromDegrees(degrees)) *
        Placement.FromFrame(Frame3D.At(P(40, 0, 0), new Direction3D(1, 0, 0), new Direction3D(0, 1, 0))) * Placement.Rotation(Axis3D.ZAxis, Angle.FromDegrees(twist)) * new Rectangle(8, 8));

    [Fact]
    public void A_ring_joined_by_shape_twists_back_in_its_last_gap()
    {
        var made = Loft(Enumerable.Range(0, 4).Select(k => Stood(90 * k, 22.5 * k)), new ModelLoftOptions { Closed = true, Interpolation = LoftInterpolation.Straight });
        var most = made.TryGetValue(out var ring) ? ring.Report.Twists.Max(t => Math.Abs(t.Degrees)) : 0;
        Still(most > 60, $"Kerf #112: at most {most}°: {made.Error}", "Take Lofts.RoundByShape out.");
    }

    [Fact]
    public void A_section_that_leans_from_its_centreline_isnt_in_the_largest_tilt()
    {
        var lean = 30 * Math.Tan(18.4 * Math.PI / 180);
        var made = Loft([(Sketch)new Rectangle(20, 20), Placement.Translation(lean, 0, 30) * new Rectangle(20, 20)],
            new ModelLoftOptions { Centerline = new Line(P(0, 0, 0), P(lean, 0, 30)) });
        var report = made.Value.Report.Centerline!;
        Still(report.Tilts.Max(t => t.Degrees) > 18 && report.LargestTilt.Degrees < 1 && !Warns(made), $"Kerf #122: largest tilt {report.LargestTilt.Degrees}°, tilts {string.Join(", ", report.Tilts)}", "Take swarf.loft-section-tilted out of Lofts.Followed.");
    }

    [Fact]
    public void A_patch_that_folds_is_called_valid()
    {
        Point3D[] at = [P(0, 0, 0), P(20, 0, 0), P(5, 5, 1), P(0, 20, 0)];
        var made = Patch.Make([.. at.Select((p, i) => (IShape)new Line(p, at[(i + 1) % 4]))]);
        Still(made.TryGetValue(out var patch) && patch.IsValid && patch.Area > 110 && !Warns(made), $"Kerf #135: {(made.IsSuccess ? $"{made.Value.Area} mm²" : made.Error)}", "Take swarf.patch-folds and -crosses out of Patches, with Look and SelfCrossing.");
    }

    [Fact]
    public void A_patch_through_a_point_is_refused_until_finer_settings_are_tried()
    {
        Point3D[] at = [P(-10, -10), P(10, -10), P(10, 10), P(-10, 10)];
        var made = Patch.Make([.. at.Select((p, i) => (IShape)new Line(p, at[(i + 1) % 4]))], new PatchOptions { Points = [P(0, 0, 10)] });
        Still(made.Error?.Code.Value == "modeling.patch-inexact", "Kerf #136: made as it is first asked for", "Patches.Near needs no finer tries; and see whether modeling.enclose-open now says where and how wide each gap is, so that Gaps can go.");
    }

    // ----- Curves on faces, and lines drawn

    [Fact]
    public void A_smooth_closed_curve_laid_on_a_face_closes_at_a_turn()
    {
        var laid = ProjectedCurve.Make(new CenterArc(P(0, 0, 20), 10, Angle.FromDegrees(0), Angle.FromDegrees(360)), [Facing(new Box(80, 60, 5), new(0, 0, 1))], new ProjectionOptions { Direction = new Vector3D(0, 0, -1) }).Value;
        var turn = Math.Asin(laid.TangentAt(1).Cross(laid.TangentAt(0)).Magnitude) * 180 / Math.PI;
        Still(turn > 0.001, $"Kerf #216: it closes to within {turn}°", "Take the mending of turns out of FaceCurves.Smooth.");
    }

    [Fact]
    public void A_line_whose_middle_falls_on_an_edge_of_a_face_is_refused_as_inexact()
    {
        // The tops of two plates with a gap between them: the first ends at x = 50. A millimetre longer, the same line is two curves on them.
        Face[] tops = [.. new[] { 0.0, 105 }.Select(x => Facing((Part)(Placement.Translation(x, 0, 0) * new Box(100, 40, 5)), new(0, 0, 1)))];
        string? By(double end) => ProjectedCurve.Make(new Line(P(-30, 0, 20), P(end, 0, 20)), tops, new ProjectionOptions { Direction = new Vector3D(0, 0, -1) }).Error?.Code.Value;
        var (on, off) = (By(130), By(131));
        Still(on == "modeling.curve-inexact" && off != on, $"Kerf #217: with its middle on the edge it gives {on}, and off it {off}", "Take the words of a curve's middle out of Explain's modeling.curve-inexact.");
    }

    [Fact]
    public void Faces_whose_lines_lie_on_one_another_cant_be_drawn_one_by_one()
    {
        var part = new Part(new Box(20, 20, 10)).Add(new Part(new Cylinder(10, 20))).Value;
        var made = DrawingOperations.ProjectLines([.. part.Faces().Select(f => new Part([(Shape)f]).Shape)], Camera.Top, cancellationToken: TestContext.Current.CancellationToken);
        Still(made.Error?.Code.Value == "engine.out-of-range", $"issue to be filed: they are drawn, or: {made.Error}", "Projections can give Kerf the faces as they are, not as one shape.");
    }

    // ----- Letters, files and meshes

    [Fact]
    public void Hebrew_is_set_from_left_to_right()
    {
        // Shin is wide and yod narrow: read from the right, shin is at the right.
        var faces = new Text("שי", 10).Faces().Select(f => ((Shape)f).Bounds().Value).OrderBy(b => b.Minimum.X).ToList();
        Assert.True(faces.Count == 2, $"The font has no Hebrew here: {faces.Count} faces.");
        double Wide(int i) => faces[i].Maximum.X - faces[i].Minimum.X;
        Still(Wide(0) > Wide(1), "Kerf #124: the first letter is at the right", "Take swarf.text-right-to-left out of Lettering.");
    }

    [Fact]
    public void A_part_of_two_solids_loses_its_colour_in_a_STEP()
    {
        var file = Path.Combine(Path.GetTempPath(), $"kerf-still-{Guid.NewGuid():N}.step");
        try
        {
            var two = new Part([(Shape)new Box(10, 10, 10).Shape, (Shape)(Placement.Translation(30, 0, 0) * new Box(10, 10, 10)).Shape]).WithColor(new Kerf.Color(1, 0, 0));
            Exporters3D.ExportStep(two, file, cancellationToken: TestContext.Current.CancellationToken);
            var read = Importers.ImportStep(file, cancellationToken: TestContext.Current.CancellationToken).Value;
            Still(read.Color is null && ((read as Assembly)?.Children ?? []).All(c => c.Color is null), "Kerf #132: it is read back with its colour", "AssemblyExport.Named needn't give each solid the part's colour for that.");
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void A_solid_read_from_BREP_with_its_shell_mirrored_twice_has_a_volume_less_than_nought()
    {
        var stand = Placement.Translation(new Vector3D(1234.5, 0, 0));
        var solid = ((Shape)Solid.Create([(Shell)((Shape)Primitives.Box(10, 20, 30).Value.Shape.Shells()[0]).Moved(stand)])).Moved(stand);
        using var file = new MemoryStream();
        Kerf.Exchange.Brep.Write(solid, file, new Kerf.Exchange.BrepWriteOptions());
        // Kerf writes no mirror, so the placement written is made one.
        var text = System.Text.RegularExpressions.Regex.Replace(System.Text.Encoding.ASCII.GetString(file.ToArray()), @"(?m)^(\s*)1\s+0\s+0\s+1234\.5\s*$", "$1-1 0 0 0");
        var read = Kerf.Exchange.Brep.Read(new MemoryStream(System.Text.Encoding.ASCII.GetBytes(text)), cancellationToken: TestContext.Current.CancellationToken);
        var volume = ((Shape)read.Value.Solids().First()).Volume;
        Still(volume < 0, $"Kerf #155: {volume} mm³ of 6000", "Take the mirror and back out of ExactSolids.FacingOut.");
    }

    private static double Meshed(Shape shape, double within, out Kerf.Result<ShapeMesh> made)
    {
        made = shape.Mesh(new MeshOptions { LinearDeflection = within, AngularDeflection = Angle.FromRadians(0.25) }, cancellationToken: TestContext.Current.CancellationToken);
        var at = made.Value.ToPointArray();
        return made.Value.ToPointTriangleArray().Sum(t => (at[t.A] - P(0, 0)).Dot((at[t.B] - P(0, 0)).Cross(at[t.C] - P(0, 0)))) / 6;
    }

    [Fact]
    public void A_hollowed_lofts_mesh_stays_off_it_however_fine()
    {
        static Sketch Ring(double r, double z) => Placement.Translation(0, 0, z) * new Circle(r);
        var solid = Loft([Ring(22, 0), Ring(23.5, 7), Ring(16, 18)]).Value.Part;
        var shell = Offset(solid, -2, new ModelOffsetOptions { Openings = [Facing(solid, new(0, 0, -1))] }).Value;
        var off = Meshed(shell.Shape, 0.002, out _) - shell.Volume;
        Still(Math.Abs(off) > 20, $"Kerf #149: {off} mm³ off at 0.002 mm", "Take Clashes.Finer out; its measuring of how far each triangle is off can go if Kerf now says that itself.");
    }

    [Fact]
    public void A_block_flush_with_a_boss_leaves_a_face_that_cant_be_meshed()
    {
        var tube = (Part)new Cylinder(21, 20, align: Up) - new Cylinder(19, 40);
        var boss = Placement.Translation(0, 0, 11) * Placement.Rotation(Angle.FromDegrees(90), Angle.Zero, Angle.Zero) * Placement.Translation(0, 0, 14) * new Cylinder(6, 11, align: Up);
        var part = (Part)(tube + boss + Placement.Translation(0, -6, 12) * new Box(12, 26, 11));
        var off = Meshed(part.Shape, 0.05, out var made) - part.Volume;
        Still(part.IsValid && Said(made, "mesh.faces-not-meshed"), $"Kerf #150: the mesh is {off} mm³ off", "Swarf's words for a mesh that is open or off its solid (SolidMesh, BodyMeshes.Check) may have no known cause left: see C37's table.");
    }
}
