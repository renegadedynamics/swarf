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

    // ----- Joins, cuts and intersections

    [Fact]
    public void A_ball_sunk_half_way_into_a_bar_is_taken_whole()
    {
        var (bar, ball) = ((Part)new Cylinder(5, 20), (Part)(Placement.Translation(-4.9, 0, 0) * new Sphere(4)));
        var cut = bar.Subtract(ball);
        var taken = cut.TryGetValue(out var left) ? bar.Volume - left.Volume : 0;
        Still(taken > 200 && !Warns(cut), $"Kerf #242: the cut takes {taken:G6} mm³, where they share 118.388", "Take Booleans.Impossible out, with its callers, if Kerf #248 is mended too.");
    }

    // ----- Drafts

    [Fact]
    public void A_draft_of_a_side_under_a_round_throws()
    {
        Part box = new Box(20, 20, 10);
        var rounded = Fillet(box, box.Edges().GroupBy(Axis3D.ZAxis).Last(), 2).Value;
        var thrown = Record.Exception(() => (object)Draft(rounded, Facing(rounded, new(1, 0, 0)), Frame3D.XY, Angle.FromDegrees(5)));
        Still(thrown is InvalidOperationException, $"Kerf #267: {thrown?.Message ?? "it is refused or made"}", "Take the catch out of Checks.Drafted, and swarf.draft-blocked with it if Kerf's refusal says enough (Explain has modeling.draft-failed).");
    }

    // ----- Shells

    [Fact]
    public void A_shell_opened_through_a_dish_is_held_only_loosely_and_turned_out()
    {
        var lid = (Part)(new Cylinder(20, 30, align: Up) - Placement.Translation(0, 0, 50) * new Sphere(25));
        var made = Offset(lid, -2, new ModelOffsetOptions { Openings = [lid.Faces().Single(f => f.GeometryKind == GeometryKind.Sphere)] });
        var loosest = made.TryGetValue(out var shell) ? shell.Edges().Max(e => e.Tolerance) : 0;
        Still(loosest > 2, $"Kerf #156: walls 2 mm thick are held to {loosest:G3} mm, or refused: {made.Error}", "Take the openings that aren't flat, with MayGrow, out of Shells.Amiss.");
    }

    // What is left of #179 in 0.13.1: the inside walls it leaves shut are refused now, and an outside one, thin beside the round, still runs over.
    [Fact]
    public void An_outside_wall_runs_on_over_its_opening_from_a_rounded_edge()
    {
        Part box = new Box(40, 30, 20, align: Up);
        var solid = Fillet(box, box.Edges().Where(e => e.Center().X > 19 && e.Center().Z > 19).ToList(), 5).Value;
        var made = Offset(solid, 0.5, new ModelOffsetOptions { Openings = [Facing(solid, new(0, 0, 1))] });
        var over = made.TryGetValue(out var shell) ? shell.Faces().Count(f => f.GeometryKind == GeometryKind.Plane && f.NormalAt().Z < -0.99 && Math.Abs(f.Center().Z - 20) < 1e-6) : 0;
        Still(over > 0 && !Warns(made), $"Kerf #232: {over} faces over the opening, or refused: {made.Error}", "Take Shells.Covered out, and Shells.Amiss's refusal by it.");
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
    public void A_move_loses_the_edge_where_two_bores_cross()
    {
        // A bore of 4 along X and one of 4 up through it, their axes 3 apart; then another bore, clear of both, made wider.
        var solid = (Part)(new Box(60, 40, 12, align: Up) - Placement.Translation(0, 0, 5) * Placement.Rotation(Angle.Zero, Angle.FromDegrees(90), Angle.Zero) * Placement.Translation(0, 0, -50) * new Cylinder(2, 100, align: Up)
            - Placement.Translation(4, 3, -5) * new Cylinder(2, 40, align: Up) - Placement.Translation(-20, 12, -5) * new Cylinder(3, 40, align: Up));
        var made = OffsetFaces(solid, [solid.Faces().Where(f => f.GeometryKind == GeometryKind.Cylinder).MaxBy(f => f.Center().Y)!], -1);
        var off = made.TryGetValue(out var moved) ? moved.Volume - (solid.Volume - (Math.PI * 7 * 12)) : 0;
        Still(Math.Abs(off) > 1 && !Warns(made), $"Kerf #231: {off} mm³ off, or refused: {made.Error}", "Take the edge lost, swarf.move-faces-wrong, out of FaceMoves.Judged.");
    }

    // In the changelog of Kerf 0.13.1, among what it doesn't mend.
    [Fact]
    public void A_dish_beside_a_moved_face_is_carried_on_straight()
    {
        static Part Dished(double high) => (Part)(new Box(40, 40, high, align: Up) - Placement.Translation(0, 0, 24) * new Sphere(8));
        var solid = Dished(20);
        var made = OffsetFaces(solid, [Facing(solid, new(0, 0, 1))], 1);
        var off = made.TryGetValue(out var moved) ? moved.Volume - Dished(21).Volume : 0;
        Still(Math.Abs(off) > 1 && !Warns(made), $"Kerf 0.13.1's changelog: {off} mm³ off, or refused: {made.Error}", "Take swarf.move-faces-straightened out of FaceMoves.Judged.");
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

    // Kerf's own changelog has it among its known faults too.
    [Fact]
    public void A_round_takes_a_pin_beside_it_away()
    {
        Part box = new Box(20, 15, 10);
        var rounded = Fillet(box, [box.Edges().Where(e => Math.Abs(e.PositionAt(0).Z - e.PositionAt(1).Z) > 9).MaxBy(e => e.Center().X + e.Center().Y)!], 5).Value;
        var pinned = rounded.Add(new Part(new Cylinder(0.2, 1)).Moved(Placement.Translation(-9, 0, 5.5))).Value;
        var made = Fillet(pinned, pinned.Edges().Where(e => new[] { 0, 0.5, 1 }.All(t => Math.Abs(e.PositionAt(t).Z - 5) < 1e-6) && e.Radius is not 0.2).ToList(), 3);
        var top = made.TryGetValue(out var solid) ? solid.Bounds().Value.Maximum.Z : 6;
        Still(top < 5.5 && !Warns(made), $"Kerf #219: the pin's top is at {top}, or it is said: {made.Error}", "Take Losses.Gone, and what calls it, out.");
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
        Still(made.IsFailure, $"Kerf #220: made, {(made.IsSuccess ? made.Value.Shape.Volume : 0)} mm³ of {5 * Math.PI * 84}", "Sweeping's Route.Piece needn't draw straight pieces afresh.");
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
        Still(made.Error?.Code.Value == "engine.out-of-range", $"Kerf #221: they are drawn, or: {made.Error}", "Projections can give Kerf the faces as they are, not as one shape.");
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
    public void The_mesh_of_a_step_narrower_than_its_facets_is_open_with_nothing_said()
    {
        // A lofted post with a cap a hair smaller on it, and a pin through the step between them.
        static Sketch Ring(double r, double z) => Placement.Translation(0, 0, z) * new Ellipse(r, r);
        var part = (Part)(Loft([Ring(16.5, 38), Ring(15.5, 74)]).Value.Part + Placement.Translation(0, 0, 74) * new Cylinder(15.4919, 6, align: Up) +
            Placement.Translation(-4, 0, 60) * Placement.Rotation(Angle.Zero, Angle.FromDegrees(-62), Angle.Zero) * new Cylinder(8, 25, align: Up));
        Meshed(part.Shape, 0.05, out var made);
        var edges = new Dictionary<(int, int), int>();
        foreach (var t in made.Value.ToPointTriangleArray())
        {
            foreach (var (from, to) in new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) })
            {
                edges[(Math.Min(from, to), Math.Max(from, to))] = edges.GetValueOrDefault((Math.Min(from, to), Math.Max(from, to))) + (from < to ? 1 : -1);
            }
        }

        var open = edges.Values.Count(n => n != 0);
        Still(part.IsValid && open > 0 && !Warns(made), $"Kerf #225: {open} edges with a triangle on one side alone", "Swarf's words for a mesh that is open or off its solid (SolidMesh, BodyMeshes.Check) may have no known cause left but #149: see C37's table.");
    }
}
