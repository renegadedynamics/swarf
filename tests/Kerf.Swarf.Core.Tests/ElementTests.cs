using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a selector selected when made, element by element (D6 of docs/format-4.md), checked against the shape as it is
/// now: each remembered element's best match among all the shape's elements must be one selected, each a different one,
/// in some frame (millimetres as they are; fractions of the shape's box; an end of the box kept; a quarter turn). The
/// review of F7's cases are kept exactly: four ways a different selection passed in silence under the margins, which
/// must all warn, and ordinary changes that warned falsely, which must all be quiet.
/// </summary>
public sealed class ElementTests
{
    // Kerf's boxes and cylinders are centred on the origin: a plate 5 mm thick has its top at z = 2.5.

    private static Expectation Of(Part part, Selects of, IReadOnlyList<int> numbers) =>
        of == Selects.Edges
            ? Expectation.Of(new ShapeList<Edge>(numbers.Select(n => part.Edges()[n])), part)
            : Expectation.Of(new ShapeList<Face>(numbers.Select(n => part.Faces()[n])), part);

    private static IEnumerable<int[]> Pairs(int count) =>
        from a in Enumerable.Range(0, count) from b in Enumerable.Range(0, count) where a < b select new[] { a, b };

    // The centre of an element's box, and its size, in millimetres.
    private static double[] At(Shape s) => Extent.Of(s.Bounds().Value).Centre;

    private static double[] Size(Shape s) => Extent.Of(s.Bounds().Value).Size;

    private static bool Near(double[] a, double x, double y, double z) => Math.Abs(a[0] - x) < 1e-3 && Math.Abs(a[1] - y) < 1e-3 && Math.Abs(a[2] - z) < 1e-3;

    // The edges of a part that are circles centred at a point, of a radius if given: a hole's rim.
    private static int[] Circles(Part part, double x, double y, double z, double? radius = null) =>
        [.. part.Edges().Select((e, i) => (e, i)).Where(p => p.e.GeometryKind == GeometryKind.Circle && Near(At(p.e), x, y, z) &&
                                                             (radius is not { } r || Math.Abs(Size(p.e)[0] - 2 * r) < 1e-3)).Select(p => p.i)];

    private static int Rim(Part part, double x, double z, double? radius = null) => Assert.Single(Circles(part, x, 0, z, radius));

    // The edges of a part's top face's outer boundary, at a height: the lines there.
    private static int[] TopLines(Part part, double z) =>
        [.. part.Edges().Select((e, i) => (e, i)).Where(p => p.e.GeometryKind == GeometryKind.Line && Math.Abs(Size(p.e)[2]) < 1e-6 && Math.Abs(At(p.e)[2] - z) < 1e-3).Select(p => p.i)];

    private static Part Drilled(Part plate, params double[] xs)
    {
        foreach (var x in xs)
        {
            plate = plate.Subtract(Placement.At(new Point3D(x, 0, 0)) * new Cylinder(3, 20)).Value;
        }

        return plate;
    }

    // Holes of radius 3 through a plate at each (x, y), cut at once.
    private static Part DrilledAt(Part plate, IEnumerable<(double X, double Y)> at) =>
        plate.Subtract(at.Select(p => (Part)(Placement.At(new Point3D(p.X, p.Y, 0)) * new Cylinder(3, 20)))).Value;

    private static int RimAt(Part part, double x, double y, double z) => Assert.Single(Circles(part, x, y, z));

    private static void Warns(Expectation then, Expectation now, string what = "edges", string? saying = null)
    {
        var difference = Values.InWords.Plain(then.Differences(now, what));
        Assert.True(difference is not null, $"no warning: {then} remembered, {now} selected");
        if (saying is not null)
        {
            Assert.Contains(saying, difference);
        }
    }

    private static void Quiet(Expectation then, Expectation now, string what = "edges", string? label = null)
    {
        var difference = Values.InWords.Plain(then.Differences(now, what));
        Assert.True(difference is null, $"{label}: {difference}");
    }

    // ----- Four ways a different selection passed in silence under the margins: each warns now

    [Theory]
    [InlineData(8.0, 10.0)]
    [InlineData(10.0, 8.0)]
    public void At_a_stepped_shafts_shoulder_the_inside_corner_and_the_outer_edge_are_told_apart(double remembered, double selected)
    {
        // A shaft of 20 mm diameter, 40 long (z from -20 to 20), stepped down to 16 mm for 30 more (z from 20 to 50). At
        // the shoulder, z = 20, two circles share a centre: the r10 outer edge and the r8 inside corner, the classic choice
        // of which to fillet. They face the same ways (up, and out of the shaft), 2 mm apart at the points remembered on
        // them. Either remembered, and the other selected, warns, saying their sizes.
        Part shaft = new Cylinder(10, 40);
        shaft = shaft.Add(Placement.At(new Point3D(0, 0, 35)) * new Cylinder(8, 30)).Value;
        var then = Of(shaft, Selects.Edges, [Assert.Single(Circles(shaft, 0, 0, 20, remembered))]);
        var now = Of(shaft, Selects.Edges, [Assert.Single(Circles(shaft, 0, 0, 20, selected))]);
        Warns(then, now, saying: $"the circle of {2 * selected} × {2 * selected} × 0 mm through");
        Warns(then, now, saying: $"in place of the one of {2 * remembered} × {2 * remembered} × 0 mm through");
        Quiet(then, then);
    }

    [Fact]
    public void A_counterbores_floor_rim_and_its_holes_mouth_are_told_apart()
    {
        // A 60 × 40 × 10 plate (z from -5 to 5), a counterbore r6 3 mm deep (its floor at z = 2) over a hole r3 through: at
        // the floor, the counterbore's corner and the hole's mouth share a centre.
        Part plate = new Box(60, 40, 10);
        plate = plate.Subtract(Placement.At(new Point3D(0, 0, 3.5)) * new Cylinder(6, 3)).Value.Subtract(new Cylinder(3, 20)).Value;
        var corner = Of(plate, Selects.Edges, [Assert.Single(Circles(plate, 0, 0, 2, 6))]);
        var mouth = Of(plate, Selects.Edges, [Assert.Single(Circles(plate, 0, 0, 2, 3))]);
        Warns(corner, mouth);
        Warns(mouth, corner);
    }

    [Fact]
    public void A_look_alike_that_appears_later_and_takes_the_pick_warns()
    {
        // A 200 mm plate with one hole, at x = 0, its top rim remembered; an identical hole added 12 mm away, and the pick
        // lands on its rim. The hole at 0 is still there, unselected: its best match isn't selected.
        Part plate = new Box(200, 50, 5);
        var one = Drilled(plate, 0);
        var two = Drilled(plate, 0, 12);
        var then = Of(one, Selects.Edges, [Rim(one, 0, 2.5)]);
        // (A circle is remembered by a point on it: its midpoint, here 3 mm to the left of its centre.)
        Warns(then, Of(two, Selects.Edges, [Rim(two, 12, 2.5)]), saying: "the circle through (9, 0, 2.5) mm in place of the one through (-3, 0, 2.5) mm");
        Quiet(then, Of(two, Selects.Edges, [Rim(two, 0, 2.5)]));
    }

    [Fact]
    public void A_plate_grown_from_200_to_600_mm_warns_when_a_numbered_pick_moves_to_the_neighbouring_hole()
    {
        // Holes 15 mm apart on a 200 mm plate; the plate made 600 mm (the holes stay where they are, at 0 and 15) and a pick
        // moves to the neighbour. Every fraction of the box shrinks to a third, so a margin from the past let it pass.
        Part plate = new Box(200, 50, 5), longer = new Box(600, 50, 5);
        var (before, after) = (Drilled(plate, 0, 15), Drilled(longer, 0, 15));
        foreach (var (from, to) in new[] { (0.0, 15.0), (15.0, 0.0) })
        {
            Warns(Of(before, Selects.Faces, [Bore(before, from)]), Of(after, Selects.Faces, [Bore(after, to)]), "faces");
            Warns(Of(before, Selects.Edges, [Rim(before, from, 2.5)]), Of(after, Selects.Edges, [Rim(after, to, 2.5)]));
            Quiet(Of(before, Selects.Edges, [Rim(before, from, 2.5)]), Of(after, Selects.Edges, [Rim(after, from, 2.5)]));
        }

        // And on a row of five, 0 to 60 mm: a pick moving to either neighbour warns, from any hole. (As fractions, the hole at
        // 45 now sits nearest where 60 was: the fraction alone isn't trusted where another hole is about as near.)
        double[] row = [0, 15, 30, 45, 60];
        var (five, fiveLonger) = (Drilled(plate, row), Drilled(longer, row));
        for (var k = 0; k < row.Length; k++)
        {
            Quiet(Of(five, Selects.Edges, [Rim(five, row[k], 2.5)]), Of(fiveLonger, Selects.Edges, [Rim(fiveLonger, row[k], 2.5)]), label: $"hole at {row[k]}");
            foreach (var n in new[] { k - 1, k + 1 }.Where(n => n >= 0 && n < row.Length))
            {
                Warns(Of(five, Selects.Edges, [Rim(five, row[k], 2.5)]), Of(fiveLonger, Selects.Edges, [Rim(fiveLonger, row[n], 2.5)]));
            }
        }

        static int Bore(Part part, double x) =>
            Assert.Single(part.Faces().Select((f, i) => (f, i)).Where(p => p.f.GeometryKind == GeometryKind.Cylinder && Near(At(p.f), x, 0, 0)).Select(p => p.i));
    }

    [Fact]
    public void Beyond_256_elements_rims_swapped_for_others_warn_by_the_box_round_them()
    {
        // A 400 × 40 × 4 plate drilled with 260 holes r0.5, 1.5 mm apart from x = -195: their 260 top rims selected, then
        // the 257th to 260th swapped for those holes' bottom rims. No element is held beyond 256; the box round them all,
        // as it was in some frame, is what is checked, and it now reaches the bottom.
        var xs = Enumerable.Range(0, 260).Select(i => -195 + i * 1.5).ToArray();
        var plate = ((Part)new Box(400, 40, 4)).Subtract(xs.Select(x => (Part)(Placement.At(new Point3D(x, 0, 0)) * new Cylinder(0.5, 20)))).Value;
        var tops = xs.Select(x => Rim(plate, x, 2)).ToArray();
        var then = Of(plate, Selects.Edges, tops);
        Assert.Null(then.Elements);
        Assert.NotNull(then.Box);
        Warns(then, Of(plate, Selects.Edges, [.. tops.Take(256), .. xs.Skip(256).Select(x => Rim(plate, x, -2))]), saying: "spanning");
        Quiet(then, then);
        Quiet(then, Of(plate, Selects.Edges, [.. tops.Reverse()]));
    }

    // ----- Ordinary changes that warned falsely: each is quiet now

    // Twelve holes 15 mm apart, dimensioned from the plate's left end (x = -L/2 + 15k, k = 1 to 12), on a plate L long.
    private static Part Row(double length) => Drilled(new Box(length, 50, 5), [.. Enumerable.Range(1, 12).Select(k => -length / 2 + 15 * k)]);

    private static int[] RowRims(Part part, double length, IEnumerable<int> ks) => [.. ks.Select(k => Rim(part, -length / 2 + 15 * k, 2.5))];

    [Fact]
    public void A_row_of_12_holes_at_a_15_mm_pitch_from_one_end_is_quiet_when_the_plate_grows_by_less_than_a_pitch()
    {
        // The plate made 210 mm from 200: each hole keeps its place from the left end, 5 mm further left. Only the frame
        // that keeps the left end, and the plate's fractions, explain it (the centre kept, or the right end, carries no
        // hole onto a hole), and both name each hole itself.
        var (before, after) = (Row(200), Row(210));
        for (var k = 1; k <= 12; k++)
        {
            Quiet(Of(before, Selects.Edges, RowRims(before, 200, [k])), Of(after, Selects.Edges, RowRims(after, 210, [k])), label: $"hole {k}");
        }

        Quiet(Of(before, Selects.Edges, RowRims(before, 200, Enumerable.Range(1, 12))), Of(after, Selects.Edges, RowRims(after, 210, Enumerable.Range(1, 12))));
        // A neighbour still warns.
        Warns(Of(before, Selects.Edges, RowRims(before, 200, [5])), Of(after, Selects.Edges, RowRims(after, 210, [6])));
    }

    // ----- A feature resized is still that feature (the second review of F7): each quiet, the box unchanged

    // Each element of a list, by the side of the part it is on: a line along X by the sign of its y, one along Y by the
    // sign of its x; so the same side's element can be found after a change.
    private static Dictionary<(int, int), int> BySide(Part part, IEnumerable<int> elements) =>
        elements.ToDictionary(i => (Math.Sign(Math.Round(At(part.Edges()[i])[0], 3)), Math.Sign(Math.Round(At(part.Edges()[i])[1], 3))));

    private static void QuietSideBySide(Part before, int[] then, Part after, int[] now, string what)
    {
        var (was, will) = (BySide(before, then), BySide(after, now));
        Assert.Equal(was.Keys.Order(), will.Keys.Order());
        foreach (var (side, i) in was)
        {
            Quiet(Of(before, Selects.Edges, [i]), Of(after, Selects.Edges, [will[side]]), label: $"{what}, the side {side}");
        }

        Quiet(Of(before, Selects.Edges, then), Of(after, Selects.Edges, now), label: $"{what}, all");
    }

    [Theory]
    [InlineData(6.0)]
    [InlineData(8.0)]
    [InlineData(12.0)]
    public void A_bosss_top_and_foot_rims_are_quiet_when_its_radius_changes(double radius)
    {
        // A 60 × 40 × 5 plate (z from -2.5 to 2.5) and a boss r5, 10 tall, standing on it (z from 2.5 to 12.5), its radius
        // made 6, 8 or 12 (as an M3 clearance hole made M5 is). The plate's box is unchanged, so only millimetres as they
        // are apply. The top rim and the foot rim face the same ways (up, and out of the boss), 10 mm apart; each has moved
        // out by the change of radius, and is still plainly the nearest along the line between them. Size is no veto:
        // the half-size limit warned on both at 8 and 12.
        static Part Boss(double r) => ((Part)new Box(60, 40, 5)).Add(Placement.At(new Point3D(0, 0, 7.5)) * new Cylinder(r, 10)).Value;
        var (before, after) = (Boss(5), Boss(radius));
        var (top, foot) = (Assert.Single(Circles(before, 0, 0, 12.5, 5)), Assert.Single(Circles(before, 0, 0, 2.5, 5)));
        var (topNow, footNow) = (Assert.Single(Circles(after, 0, 0, 12.5, radius)), Assert.Single(Circles(after, 0, 0, 2.5, radius)));
        Quiet(Of(before, Selects.Edges, [top]), Of(after, Selects.Edges, [topNow]), label: "top");
        Quiet(Of(before, Selects.Edges, [foot]), Of(after, Selects.Edges, [footNow]), label: "foot");
        Quiet(Of(before, Selects.Edges, [top, foot]), Of(after, Selects.Edges, [topNow, footNow]), label: "both");
        // The one in the other's place still warns.
        Warns(Of(before, Selects.Edges, [top]), Of(after, Selects.Edges, [footNow]));
        Warns(Of(before, Selects.Edges, [foot]), Of(after, Selects.Edges, [topNow]));
    }

    [Theory]
    [InlineData(3.0)]
    [InlineData(4.0)]
    public void A_box_rounded_on_every_edge_is_quiet_for_its_top_faces_lines_when_the_radius_changes(double radius)
    {
        // A 30 × 20 × 10 box (z from -5 to 5), every edge filleted r1, then r3 or r4. The top face's lines, where it meets the
        // fillets, lie 1 mm in from the sides, then 3 or 4. The line where a fillet meets the top and the line where it meets
        // the side are different things whatever the radius: the faces either side of the first both face up, of the
        // second both face out. So each top line's only like neighbour is the top's opposite line, 18 then 14 or 12 mm away.
        static Part Rounded(double r)
        {
            Part box = new Box(30, 20, 10);
            return Kerf.Modeling.Operations.Fillet(box, box.Edges(), r).Value;
        }

        var (before, after) = (Rounded(1), Rounded(radius));
        Assert.Equal(4, TopLines(before, 5).Length);
        QuietSideBySide(before, TopLines(before, 5), after, TopLines(after, 5), $"r1 to r{radius}");
    }

    [Fact]
    public void A_chamfers_lower_edges_are_quiet_when_its_length_goes_from_1_to_3()
    {
        // A 30 × 20 × 10 box (z from -5 to 5), its four top edges chamfered 1, then 3: the chamfer's lower edges, where it
        // meets the sides, go from z = 4 to z = 2. Each faces out and up-and-out, as no other edge does.
        static Part Chamfered(double d)
        {
            Part box = new Box(30, 20, 10);
            return Kerf.Modeling.Operations.Chamfer(box, box.Edges().GroupBy(Axis3D.ZAxis).Last(), d).Value;
        }

        var (before, after) = (Chamfered(1), Chamfered(3));
        Assert.Equal(4, TopLines(before, 4).Length);
        QuietSideBySide(before, TopLines(before, 4), after, TopLines(after, 2), "1 to 3");
    }

    [Theory]
    [InlineData(30.0, 10.0)]
    [InlineData(20.0, 16.0)]
    public void A_pockets_edges_are_quiet_when_it_is_made_longer_or_wider(double length, double width)
    {
        // A 60 × 40 × 10 plate (z from -5 to 5) and a pocket 20 × 10, 4 deep (its floor at z = 1), made 30 long or 16 wide.
        // Its rim's lines (z = 5) and its floor's (z = 1): a rim line and the floor line under it face the same ways, 4 mm
        // apart, and the side they are on moved 5 or 3 mm; along the line between them, the place is still plainly the
        // rim's. ("Another like it is about as near" warned on both.)
        static Part Pocketed(double l, double w) => ((Part)new Box(60, 40, 10)).Subtract(Placement.At(new Point3D(0, 0, 5)) * new Box(l, w, 8)).Value;
        static int[] Pocket(Part p, double z, double l, double w) =>
            [.. TopLines(p, z).Where(i => Math.Abs(At(p.Edges()[i])[0]) <= l / 2 + 1e-3 && Math.Abs(At(p.Edges()[i])[1]) <= w / 2 + 1e-3)];
        var (before, after) = (Pocketed(20, 10), Pocketed(length, width));
        Assert.Equal(4, Pocket(before, 5, 20, 10).Length);
        QuietSideBySide(before, Pocket(before, 5, 20, 10), after, Pocket(after, 5, length, width), "the rim");
        QuietSideBySide(before, Pocket(before, 1, 20, 10), after, Pocket(after, 1, length, width), "the floor");
    }

    // ----- Ambiguity is loud: where frames that each explain the change name different elements, it can't be told

    [Theory]
    [InlineData(215.0, new[] { 5, 6 })]
    [InlineData(230.0, new[] { 5, 6, 7 })]
    [InlineData(260.0, new[] { 5, 7, 9 })]
    public void A_row_whose_plate_grows_so_that_another_hole_lands_where_one_was_warns_for_that_one_and_not_the_true_one(double length, int[] picks)
    {
        // Hole 5 (x = -25 on the 200 mm plate) remembered. At 215 mm, keeping the left end gives hole 5 back (-32.5) and
        // keeping the right end gives hole 6 (-17.5); at 230, the left end hole 5 (-40), the centre hole 6 (-25), the
        // right end hole 7 (-10); at 260, the left end hole 5 (-55), the centre hole 7 (-25), the right end hole 9 (5).
        // Each of those frames carries the remembered hole exactly onto a hole, and only the left end's carries the eleven others, which
        // weren't chosen, onto holes too (C14): so the true one is told, and is quiet, and either other warns. (Until those were
        // remembered, every pick warned, the true one too: D6.)
        var (before, after) = (Row(200), Row(length));
        var then = Of(before, Selects.Edges, RowRims(before, 200, [5]));
        Quiet(then, Of(after, Selects.Edges, RowRims(after, length, [picks[0]])));
        foreach (var k in picks.Skip(1))
        {
            Warns(then, Of(after, Selects.Edges, RowRims(after, length, [k])), saying: "in place of the one");
        }

        // And the whole row.
        Quiet(Of(before, Selects.Edges, RowRims(before, 200, Enumerable.Range(1, 12))), Of(after, Selects.Edges, RowRims(after, length, Enumerable.Range(1, 12))));
    }

    [Theory]
    [InlineData(4, 5)]
    [InlineData(5, 6)]
    public void A_pair_in_the_row_shifted_along_on_a_plate_made_230_mm_warns(int first, int second)
    {
        // Holes 3 and 4 (x = -55 and -40) remembered; at 230 mm the centre kept carries them onto 4 and 5, the right end
        // onto 5 and 6, the left end onto 3 and 4, and every other hole of the row onto one too, so those are the true ones.
        var (before, after) = (Row(200), Row(230));
        var then = Of(before, Selects.Edges, RowRims(before, 200, [3, 4]));
        Warns(then, Of(after, Selects.Edges, RowRims(after, 230, [first, second])));
        Quiet(then, Of(after, Selects.Edges, RowRims(after, 230, [3, 4])));
    }

    [Theory]
    [InlineData(-20.0)]
    [InlineData(-10.0)]
    [InlineData(0.0)]
    public void A_centred_pattern_that_gains_holes_warns_whichever_is_picked(double pick)
    {
        // Holes 10 mm apart and 10 from each end, n of them on a plate 10 (n + 1) long: five (x = -20 to 20) on 60 mm, then
        // seven (x = -30 to 30) on 80. The hole at -10 remembered: the left end kept carries it to -20, the centre to -10,
        // the right end to 0, each exactly onto a hole.
        static Part Pattern(int n) => Drilled(new Box(10 * (n + 1), 50, 5), [.. Enumerable.Range(1, n).Select(k => -5.0 * (n + 1) + 10 * k)]);
        // And the four others with it: geometry can't tell which was meant, so every pick warns, the true one too, saying so (D6: a known and
        // deliberate warning).
        var (before, after) = (Pattern(5), Pattern(7));
        var (then, rim) = (Of(before, Selects.Edges, [Rim(before, -10, 2.5)]), Rim(after, pick, 2.5));
        Warns(then, Of(after, Selects.Edges, [rim]), saying: "may not be what was chosen");
        // Marked: where the hole was, and each hole the change fits.
        var places = then.Where(Of(after, Selects.Edges, [rim]), [after.Edges()[rim].AsShape()], "edges");
        Assert.Single(places, p => p.Source == Values.PlaceSource.WasSelected);
        Assert.Equal(3, places.Count(p => p.Source == Values.PlaceSource.Candidate)); // the holes each frame names
    }

    [Fact]
    public void A_grid_from_the_corner_on_a_plate_grown_both_ways_warns_for_every_pick_but_the_true_one()
    {
        // A 4 × 4 grid at a 20 mm pitch from the plate's low corner, (-50 + 20i, -50 + 20j) on a 100 mm square plate, then
        // (-60 + 20i, -60 + 20j) on 120. The hole (2, 2) remembered: the low end kept in X with the high end kept in Y, and
        // the other three such choices, each carry it onto another hole; only the low ends kept carry the other fifteen onto holes too, so
        // the true one is told, and every other of the sixteen picks warns.
        static Part Grid(double size) =>
            DrilledAt(new Box(size, size, 5), [.. from i in Enumerable.Range(1, 4) from j in Enumerable.Range(1, 4) select (-size / 2 + 20 * i, -size / 2 + 20 * j)]);
        var (before, after) = (Grid(100), Grid(120));
        var then = Of(before, Selects.Edges, [RimAt(before, -10, -10, 2.5)]);
        foreach (var (x, y) in from i in Enumerable.Range(1, 4) from j in Enumerable.Range(1, 4) select (-60.0 + 20 * i, -60.0 + 20 * j))
        {
            var now = Of(after, Selects.Edges, [RimAt(after, x, y, 2.5)]);
            if ((x, y) == (-20, -20))
            {
                Quiet(then, now);
            }
            else
            {
                Warns(then, now);
            }
        }
    }

    [Fact]
    public void A_grid_of_64_rims_on_a_plate_lengthened_by_a_pitch_warns_for_the_true_holes_and_those_one_along()
    {
        // Eight rows of holes every 10 mm across a plate, 10 mm from each end: 8 columns on 90 mm (x = -35 to 35), 9 on 100
        // (x = -40 to 40). Their 64 top rims remembered. Keeping the low end gives back the first eight columns, keeping the
        // high end the last eight: both carry every rim onto a rim.
        static Part Plate(int columns) =>
            DrilledAt(new Box(10 * (columns + 1), 90, 5), [.. from i in Enumerable.Range(1, columns) from j in Enumerable.Range(1, 8) select (-5.0 * (columns + 1) + 10 * i, -45.0 + 10 * j)]);
        var (before, after) = (Plate(8), Plate(9));
        int[] Rims(Part part, int columns, int first) =>
            [.. from i in Enumerable.Range(first, 8) from j in Enumerable.Range(1, 8) select RimAt(part, -5.0 * (columns + 1) + 10 * i, -45.0 + 10 * j, 2.5)];
        var then = Of(before, Selects.Edges, Rims(before, 8, 1));
        Warns(then, Of(after, Selects.Edges, Rims(after, 9, 1)), saying: "may not be what was chosen");
        Warns(then, Of(after, Selects.Edges, Rims(after, 9, 2)), saying: "may not be what was chosen");
        Quiet(then, Of(before, Selects.Edges, Rims(before, 8, 1)));
    }

    [Fact]
    public void Holes_40_mm_either_side_of_the_centre_are_quiet_when_the_plate_goes_from_100_to_150_mm()
    {
        // Holes at ±40 mm from the centre, which stay there; and the words never say one moved when it didn't (the margins
        // said "the circle at (-40, 0, 2.5) mm now at (-40, 0, 2.5) mm").
        var (before, after) = (Drilled(new Box(100, 50, 5), -40, 40), Drilled(new Box(150, 50, 5), -40, 40));
        foreach (var set in new[] { new[] { -40.0 }, [40.0], [-40.0, 40.0] })
        {
            Quiet(Of(before, Selects.Edges, [.. set.Select(x => Rim(before, x, 2.5))]), Of(after, Selects.Edges, [.. set.Select(x => Rim(after, x, 2.5))]));
        }

        // Swapped, it says what is so: the one at 40 selected in place of the one at -40, and nothing moved.
        var swapped = Values.InWords.Plain(Of(before, Selects.Edges, [Rim(before, -40, 2.5)]).Differences(Of(after, Selects.Edges, [Rim(after, 40, 2.5)]), "edges"));
        Assert.NotNull(swapped);
        Assert.Contains("the circle through (37, 0, 2.5) mm in place of the one through (-43, 0, 2.5) mm", swapped);
        Assert.DoesNotContain("now at", swapped);
    }

    [Fact]
    public void A_plates_four_top_edges_are_quiet_when_the_plate_under_a_boss_goes_from_20_to_60_mm_tall()
    {
        // A 100 × 60 plate 20 mm tall (z from -10 to 10) with a boss r10, 15 tall, standing on it; the plate made 60 mm tall
        // (z from -30 to 30), the boss still on its top. The plate's four top edges move up 20 mm with its top.
        static Part Plate(double h) => ((Part)new Box(100, 60, h)).Add(Placement.At(new Point3D(0, 0, h / 2 + 7.5)) * new Cylinder(10, 15)).Value;
        var (before, after) = (Plate(20), Plate(60));
        Assert.Equal(4, TopLines(before, 10).Length);
        Quiet(Of(before, Selects.Edges, TopLines(before, 10)), Of(after, Selects.Edges, TopLines(after, 30)));
        foreach (var (was, now) in TopLines(before, 10).Zip(TopLines(after, 30)))
        {
            Quiet(Of(before, Selects.Edges, [was]), Of(after, Selects.Edges, [now]));
        }
    }

    [Fact]
    public void One_hole_30_mm_from_an_end_is_quiet_when_the_plate_goes_from_100_to_200_mm()
    {
        var (before, after) = (Drilled(new Box(100, 50, 5), -50 + 30), Drilled(new Box(200, 50, 5), -100 + 30));
        Quiet(Of(before, Selects.Edges, [Rim(before, -20, 2.5)]), Of(after, Selects.Edges, [Rim(after, -70, 2.5)]));
        Quiet(Of(before, Selects.Faces, [.. before.Faces().Select((f, i) => (f, i)).Where(p => p.f.GeometryKind == GeometryKind.Cylinder).Select(p => p.i)]),
              Of(after, Selects.Faces, [.. after.Faces().Select((f, i) => (f, i)).Where(p => p.f.GeometryKind == GeometryKind.Cylinder).Select(p => p.i)]), "faces");
    }

    [Theory]
    [InlineData(40.0)]
    [InlineData(100.0)]
    [InlineData(200.0)]
    [InlineData(600.0)]
    public void A_plates_top_edges_are_quiet_at_any_length(double length)
    {
        Part before = new Box(100, 50, 5), after = new Box(length, 50, 5);
        Quiet(Of(before, Selects.Edges, TopLines(before, 2.5)), Of(after, Selects.Edges, TopLines(after, 2.5)));
        foreach (var (was, now) in TopLines(before, 2.5).Zip(TopLines(after, 2.5)))
        {
            Quiet(Of(before, Selects.Edges, [was]), Of(after, Selects.Edges, [now]), label: $"edge {was}");
        }
    }

    [Fact]
    public void A_plate_made_wider_is_quiet()
    {
        var (before, after) = (Drilled(new Box(100, 50, 5), -20, 20), Drilled(new Box(100, 80, 5), -20, 20));
        Quiet(Of(before, Selects.Edges, TopLines(before, 2.5)), Of(after, Selects.Edges, TopLines(after, 2.5)));
        Quiet(Of(before, Selects.Edges, [Rim(before, 20, 2.5)]), Of(after, Selects.Edges, [Rim(after, 20, 2.5)]));
        Quiet(Of(before, Selects.Edges, [.. TopLines(before, 2.5), Rim(before, -20, 2.5)]), Of(after, Selects.Edges, [.. TopLines(after, 2.5), Rim(after, -20, 2.5)]));
    }

    [Fact]
    public void A_bracket_whose_height_changes_is_quiet_for_its_fillets_edges()
    {
        // The bracket example's shape: an 80 × 50 plate 8 mm tall, a boss r13 14 tall from z = 0, a bore r7 through. Its
        // fillets' edges: the plate's four upright edges, and the boss's outer top rim. The plate made 12 mm tall, then
        // the boss 20 mm tall.
        static Part Bracket(double plate, double boss) =>
            ((Part)new Box(80, 50, plate)).Add(Placement.At(new Point3D(0, 0, boss / 2)) * new Cylinder(13, boss)).Value.Subtract(new Cylinder(7, 60)).Value;
        static int[] Uprights(Part p) => [.. p.Edges().Select((e, i) => (e, i)).Where(x => x.e.GeometryKind == GeometryKind.Line && Size(x.e)[0] < 1e-6 && Size(x.e)[1] < 1e-6).Select(x => x.i)];
        var before = Bracket(8, 14);
        foreach (var after in new[] { Bracket(12, 14), Bracket(8, 20) })
        {
            Quiet(Of(before, Selects.Edges, Uprights(before)), Of(after, Selects.Edges, Uprights(after)));
            var top = Extent.Of(after.Bounds().Value).Centre[2] + Extent.Of(after.Bounds().Value).Size[2] / 2;
            Quiet(Of(before, Selects.Edges, [Assert.Single(Circles(before, 0, 0, 14, 13))]), Of(after, Selects.Edges, [Assert.Single(Circles(after, 0, 0, top, 13))]));
        }

        // An L bracket: a 60 × 40 × 5 base (z from 0 to 5) and a wall 5 thick at its left end, 40 then 60 mm tall; the inside
        // corner's edge and the wall's two top edges remembered, as fillets take them. The corner stays, the top edges rise.
        static Part L(double wall) =>
            (Placement.At(new Point3D(0, 0, 2.5)) * (Part)new Box(60, 40, 5)).Add(Placement.At(new Point3D(-27.5, 0, 5 + wall / 2)) * new Box(5, 40, wall)).Value;
        static int[] Chosen(Part p, double wall) =>
            [.. p.Edges().Select((e, i) => (e, i)).Where(x => x.e.GeometryKind == GeometryKind.Line && Size(x.e)[1] > 39 &&
                                                              (Near(At(x.e), -25, 0, 5) || Near(At(x.e), -25, 0, 5 + wall) || Near(At(x.e), -30, 0, 5 + wall))).Select(x => x.i)];
        Assert.Equal(3, Chosen(L(40), 40).Length);
        Quiet(Of(L(40), Selects.Edges, Chosen(L(40), 40)), Of(L(60), Selects.Edges, Chosen(L(60), 60)));
    }

    [Fact]
    public void A_part_moved_or_turned_a_quarter_as_a_whole_is_quiet_for_the_same_elements()
    {
        // A plate with a hole off its centre (so it has one way round): 60 × 40 × 8, the hole r4 at (15, 5). Moved, or turned
        // a quarter about Z or about X (a Rotate: Kerf turns the part, and its elements keep their order), every element
        // and every pair of the same elements is quiet. A turn moves every place in millimetres and turns the box, so
        // neither of the first two frames gives them back; the quarter turn that carries the box's sizes onto the new
        // ones does, exactly.
        Part plate = ((Part)new Box(60, 40, 8)).Subtract(Placement.At(new Point3D(15, 5, 0)) * new Cylinder(4, 20)).Value;
        var changed = new (string What, Part Part)[]
        {
            ("moved", Placement.At(new Point3D(30, -12, 40)) * plate),
            ("turned about Z", plate.Rotated(Axis3D.ZAxis, Angle.FromDegrees(90))),
            ("turned about X", plate.Rotated(Axis3D.XAxis, Angle.FromDegrees(-90))),
            ("turned about Y and moved", Placement.At(new Point3D(5, 5, 5)) * plate.Rotated(Axis3D.YAxis, Angle.FromDegrees(90))),
        };
        foreach (var (what, after) in changed)
        {
            Assert.Equal(plate.Edges().Count, after.Edges().Count);
            for (var i = 0; i < plate.Edges().Count; i++)
            {
                Quiet(Of(plate, Selects.Edges, [i]), Of(after, Selects.Edges, [i]), label: $"{what}, edge {i}");
            }

            foreach (var pair in Pairs(plate.Faces().Count))
            {
                Quiet(Of(plate, Selects.Faces, pair), Of(after, Selects.Faces, pair), "faces", $"{what}, faces {string.Join(",", pair)}");
            }

            // And every other element in its place warns. Four quarter turns carry the box's sizes so (about Z: Z kept or
            // turned over, X and Y swapped either way); one edge alone fits each of them, so the box can't say which. The
            // mean of the part's vertices, off its box's centre where the hole is, turns with it and fits only one.
            for (var i = 0; i < plate.Edges().Count; i++)
            {
                for (var j = 0; j < after.Edges().Count; j++)
                {
                    if (i != j)
                    {
                        Warns(Of(plate, Selects.Edges, [i]), Of(after, Selects.Edges, [j]));
                    }
                }
            }

            for (var i = 0; i < plate.Faces().Count; i++)
            {
                for (var j = 0; j < after.Faces().Count; j++)
                {
                    if (i != j)
                    {
                        Warns(Of(plate, Selects.Faces, [i]), Of(after, Selects.Faces, [j]), "faces");
                    }
                }
            }
        }

        // Turned about X, "the top edges" are other edges of the part: a rule that now selects them warns, as it should.
        var turned = plate.Rotated(Axis3D.XAxis, Angle.FromDegrees(-90));
        var top = SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
        Warns(Expectation.Of(top.Edges(plate), plate), Expectation.Of(top.Edges(turned), turned));
    }

    [Fact]
    public void A_square_plate_with_a_hole_at_each_corner_turned_a_quarter_says_nothing_of_each_rim_and_warns_for_any_other()
    {
        // 60 × 60 × 8 (z from -4 to 4), holes r4 at (±20, ±20): eight rims. Turned a quarter about X its box is 60 × 8 × 60,
        // and eight quarter turns carry the box so; the part looks the same after each, and each carries a rim onto another. Which it
        // was is told by the ways its edges were made to run, which turn with it (C14): so each rim for itself is quiet, and any
        // picked for any other warns (56 of 56), a top rim for a bottom one among them.
        Part plate = new Box(60, 60, 8);
        plate = plate.Subtract(new[] { (-20.0, -20.0), (-20.0, 20.0), (20.0, -20.0), (20.0, 20.0) }.Select(p => (Part)(Placement.At(new Point3D(p.Item1, p.Item2, 0)) * new Cylinder(4, 20)))).Value;
        var turned = plate.Rotated(Axis3D.XAxis, Angle.FromDegrees(90));
        var rims = plate.Edges().Select((e, i) => (e, i)).Where(p => p.e.GeometryKind == GeometryKind.Circle).Select(p => p.i).ToArray();
        Assert.Equal(8, rims.Length);
        foreach (var i in rims)
        {
            foreach (var j in rims)
            {
                if (i == j)
                {
                    Quiet(Of(plate, Selects.Edges, [i]), Of(turned, Selects.Edges, [j]));
                }
                else
                {
                    Warns(Of(plate, Selects.Edges, [i]), Of(turned, Selects.Edges, [j]));
                }
            }
        }

        Quiet(Of(plate, Selects.Edges, rims), Of(turned, Selects.Edges, rims));
    }

    [Fact]
    public void A_part_turned_by_other_than_a_quarter_keeps_its_elements_and_warns_for_any_other()
    {
        // A turn of 30° turns the box into one of other sizes, so the part's own places say how it was turned (C14), whichever way.
        var plate = ((Part)new Box(60, 40, 8)).Subtract(Placement.At(new Point3D(15, 5, 0)) * new Cylinder(4, 20)).Value.Subtract(Placement.At(new Point3D(-18, 5, 0)) * new Cylinder(4, 20)).Value;
        var (rim, other) = (Assert.Single(Circles(plate, 15, 5, 4)), Assert.Single(Circles(plate, -18, 5, 4)));
        foreach (var turned in new[] { plate.Rotated(Axis3D.ZAxis, Angle.FromDegrees(30)), plate.Rotated(Axis3D.YAxis, Angle.FromDegrees(-41)), plate.Rotated(Axis3D.ZAxis, Angle.FromDegrees(180)) })
        {
            Quiet(Of(plate, Selects.Edges, [rim]), Of(turned, Selects.Edges, [rim]));
            Warns(Of(plate, Selects.Edges, [rim]), Of(turned, Selects.Edges, [other]), saying: "Its part looks to have been turned");
        }
    }

    // ----- What stood before, and stands

    [Fact]
    public void On_a_box_narrowed_from_20_to_14_mm_every_numbered_pair_that_lands_on_other_edges_warns()
    {
        // Picked by number on a 20 mm box, which is then narrowed to 14 mm. A pair that now lands on other edges must warn,
        // whichever pair it was and whichever it lands on; the same pair must not. D6 named "sixteen pairs" the box round a
        // pair let pass; they couldn't be found again as counted, and this, every pair against every other, stands in
        // their place.
        Part wide = new Box(20, 20, 20), narrow = new Box(14, 20, 20);
        foreach (var then in Pairs(12))
        {
            var remembered = Of(wide, Selects.Edges, then);
            foreach (var now in Pairs(12))
            {
                var difference = Values.InWords.Plain(remembered.Differences(Of(narrow, Selects.Edges, now), "edges"));
                Assert.True(now.SequenceEqual(then) == difference is null, $"{string.Join(",", then)} remembered, {string.Join(",", now)} selected: {difference ?? "no warning"}");
            }
        }
    }

    [Theory]
    [InlineData("taller")]
    [InlineData("wider")]
    [InlineData("moved")]
    public void A_box_made_taller_wider_or_moved_warns_of_nothing_it_selected(string change)
    {
        Part box = new Box(30, 20, 10);
        Part changed = change switch
        {
            "taller" => new Box(30, 20, 40),
            "wider" => new Box(30, 55, 10),
            _ => Placement.At(new Point3D(40, -25, 7)) * new Box(30, 20, 10),
        };

        foreach (var of in new[] { Selects.Edges, Selects.Faces })
        {
            var count = of == Selects.Edges ? 12 : 6;
            var sets = Enumerable.Range(0, count).Select(n => new[] { n }).Concat(Pairs(count)).Append([.. Enumerable.Range(0, count)]);
            foreach (var set in sets)
            {
                Quiet(Of(box, of, set), Of(changed, of, set), of == Selects.Edges ? "edges" : "faces", $"{change}, {of} {string.Join(",", set)}");
            }
        }
    }

    // ----- In the file

    [Fact]
    public void The_elements_survive_the_file_each_on_a_line_and_the_reader_is_strict()
    {
        // The top edges of a 30 × 20 × 10 box (z from -5 to 5). Each element is what it is: its type; a point on it (a
        // line's midpoint); its box's size; its length; and the ways the faces either side of it face there (the front
        // top edge lies between the front, facing -Y, and the top, facing +Z).
        var top = SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
        Part box = new Box(30, 20, 10);
        var then = Expectation.Of(top.Edges(box), box);
        Assert.Equal(4, then.Elements!.Count);
        Assert.Equal(new Extent([0, 0, 0], [30, 20, 10]), then.Shape);
        var json = GraphFile.Write(Linked(S.Box(30, 20, 10), Selecting("select.edges", Up, top.ToString(), then)));
        // Its shape by number: the document's one, its box, its vertices' mean and its places, a corner to a line.
        Assert.Contains("\"shape\": 1,", json);
        Assert.Contains("\"centre\": [0, 0, 0],\n      \"size\": [30, 20, 10],\n      \"mean\": [0, 0, 0],\n      \"marks\": [", json);
        Assert.Contains("{\"kind\": \"corner\", \"outline\": true, \"at\": [-15, -10, -5], \"look\": [1, 1, 1], \"made\": [1, 1, 1]}", json);
        // The front top edge faces forward and up, and no other of the box's edges faces as any of these do.
        Assert.Contains("\"others\": []", json);
        Assert.Contains("{\"type\": \"line\", \"at\": [0, -10, 5], \"size\": [30, 0, 0], \"measure\": 30, \"facing\": [[0, -1, 0], [0, 0, 1]]}", json);
        Assert.DoesNotContain("margin", json);
        Assert.Equal(then, Assert.IsType<Selector>(GraphFile.Read(json).Nodes[1].Arguments["select"]).Expect);

        // Neither elements nor a box; both; no shape; an unknown field; an element without each of its fields; a facing
        // that isn't a list of directions; fewer than it selected; a box where elements are held.
        JsonEdit(json, e => e.Remove("elements"), "\"elements\" is missing");
        JsonEdit(json, e => e["box"] = System.Text.Json.Nodes.JsonNode.Parse("{\"centre\": [0, 0, 5], \"size\": [30, 20, 0]}"), "\"elements\" and \"box\" both");
        JsonEdit(json, e => e.Remove("shape"), "\"shape\" is missing");
        JsonEdit(json, e => e["shape"] = 2, "there is no 2");
        JsonEdit(json, e => e["shape"] = 0, "there is no 0");
        ShapeEdit(json, e => e.Remove("mean"), "\"mean\" is missing");
        ShapeEdit(json, e => e["at"] = System.Text.Json.Nodes.JsonNode.Parse("[0, 0, 0]"), "unknown field \"at\"");
        ShapeEdit(json, e => e["marks"]![0]!["kind"] = "blob", "\"blob\" is no kind of mark");
        ShapeEdit(json, e => e["centre"] = System.Text.Json.Nodes.JsonNode.Parse("[0, 0]"), "\"centre\" is three numbers, [x, y, z].");
        ShapeEdit(json, e => e["marks"]![0]!["look"] = System.Text.Json.Nodes.JsonNode.Parse("[1, 1]"), "three numbers");
        ShapeEdit(json, e => e["marks"]![0]!["size"] = 2, "unknown field \"size\"");
        ShapeEdit(json, e => e["marks"]![0]!.AsObject().Remove("outline"), "\"outline\" is true or false");
        // Those there were like them, never left out: a file with none would be trusted, and a selection that moved said to be the same.
        JsonEdit(json, e => e.Remove("others"), "\"others\" is missing");
        JsonEdit(json, e => e["others"] = System.Text.Json.Nodes.JsonNode.Parse("[{\"like\": 4, \"at\": [[1, 2, 3, 4]]}]"), "each like one of the elements it selected");
        JsonEdit(json, e => e["others"] = System.Text.Json.Nodes.JsonNode.Parse("[{\"like\": 0, \"at\": [[1, 2, 3]]}]"), "each four numbers");
        JsonEdit(json, e => e["others"] = System.Text.Json.Nodes.JsonNode.Parse("[{\"like\": 0, \"at\": [[1, 2, 3, -4]]}]"), "from 0");
        JsonEdit(json, e => e["more-others"] = 3, "more are only counted beyond those");
        JsonEdit(json, e => e["more-others"] = 0, "1 or more, or left out");
        // What was said of it and isn't answered: kept as it was said, and never an empty one, which would say nothing of what it stands for.
        var doubted = then with { Doubt = "One of the 4 lines moved." };
        var held = GraphFile.Write(Linked(S.Box(30, 20, 10), Selecting("select.edges", Up, top.ToString(), doubted)));
        Assert.Contains("\"doubt\": \"One of the 4 lines moved.\"", held);
        Assert.Equal(doubted, Assert.IsType<Selector>(GraphFile.Read(held).Nodes[1].Arguments["select"]).Expect);
        JsonEdit(json, e => e["doubt"] = " ", "its \"doubt\" is what was said of it and isn't answered yet, or isn't there");
        JsonEdit(json, e => e["doubt"] = 3, "it is text, or a list of text and lengths");
        // That its part was changed more than once unseen: true, or not there.
        var missed = then with { Missed = true };
        held = GraphFile.Write(Linked(S.Box(30, 20, 10), Selecting("select.edges", Up, top.ToString(), missed)));
        Assert.Contains("\"missed\": true", held);
        Assert.DoesNotContain("missed", json);
        Assert.Equal(missed, Assert.IsType<Selector>(GraphFile.Read(held).Nodes[1].Arguments["select"]).Expect);
        Assert.NotEqual(then, missed);
        JsonEdit(json, e => e["missed"] = false, "\"missed\" is true, or left out");
        JsonEdit(json, e => e["missed"] = 1, "\"missed\" is true, or left out");
        // A shape no selector is of, and no shapes at all.
        Refused(json.Replace("\"shapes\": [", "\"shapes\": [ {\"centre\": [0, 0, 0], \"size\": [1, 1, 1], \"mean\": [0, 0, 0], \"marks\": []},"), "shape 2: no selector is of it");
        Assert.Contains("there is no 1", Assert.Throws<GraphFileException>(() => GraphFile.Read(json[..json.IndexOf(",\n  \"shapes\"", StringComparison.Ordinal)] + "}")).Message);
        var line = "{\"type\": \"line\", \"at\": [0, -10, 5], \"size\": [30, 0, 0], \"measure\": 30, \"facing\": [[0, -1, 0], [0, 0, 1]]}";
        Refused(json.Replace(line, line[..^1] + ", \"margin\": 0.1}"), "unknown field \"margin\"");
        Refused(json.Replace(line, line.Replace(", \"size\": [30, 0, 0]", "")), "\"size\" is missing");
        Refused(json.Replace(line, line.Replace(", \"measure\": 30", "")), "\"measure\" is missing");
        Refused(json.Replace(line, line.Replace(", \"facing\": [[0, -1, 0], [0, 0, 1]]", "")), "\"facing\" is missing");
        Refused(json.Replace(line, line.Replace("[[0, -1, 0], [0, 0, 1]]", "[0, -1, 0]")), "\"facing\" is a list of directions");
        Refused(json.Replace(line, line.Replace("[[0, -1, 0], [0, 0, 1]]", "[[0, -2, 0], [0, 0, 1]]")), "each a direction of length 1");
        Refused(json.Replace(line, line.Replace("\"measure\": 30", "\"measure\": -30")), "its measure");
        var fewer = Linked(S.Box(30, 20, 10), Selecting("select.edges", Up, top.ToString(), then with { Elements = then.Elements!.Take(3).ToArray() }));
        Assert.Contains("4 here, not 3", Assert.Throws<GraphFileException>(() => GraphFile.Write(fewer)).Message);
        var boxed = Linked(S.Box(30, 20, 10), Selecting("select.edges", Up, top.ToString(), then with { Elements = null, Box = then.Around }));
        Assert.Contains("no box", Assert.Throws<GraphFileException>(() => GraphFile.Write(boxed)).Message);

        static void Refused(string json, string message) => Assert.Contains(message, Assert.Throws<GraphFileException>(() => GraphFile.Read(json)).Message);

        static void ShapeEdit(string json, Action<System.Text.Json.Nodes.JsonObject> edit, string message)
        {
            var file = System.Text.Json.Nodes.JsonNode.Parse(json)!;
            edit(file["shapes"]![0]!.AsObject());
            Refused(file.ToJsonString(), message);
        }

        static void JsonEdit(string json, Action<System.Text.Json.Nodes.JsonObject> edit, string message)
        {
            var file = System.Text.Json.Nodes.JsonNode.Parse(json)!;
            edit(file["nodes"]![1]!["arguments"]!["select"]!["expect"]!.AsObject());
            Refused(file.ToJsonString(), message);
        }
    }

    [Fact]
    public void A_face_whose_bore_no_longer_reaches_it_is_the_same_face_and_another_truly_as_near_is_said()
    {
        // The bracket's boss (the soak, 21 November 2026): a 26 mm boss 18 high on an 80 × 50 × 8 plate, a 14 mm bore
        // through it. With the bore made 30 long, centred on the plate's bottom, it stops at z = 15, inside the boss: the
        // boss's top, a ring, is now a disc: the very face that was chosen, in the middle of the same outline, and nothing is said
        // (C14). It once warned that the disc "may not be the one … (another like it is about as near)", and later that its area
        // had changed, for the point a face is remembered by was then only one beside the bore.
        static Part Bracket(double bore)
        {
            var plate = Placement.At(new Point3D(0, 0, 4)) * (Part)new Box(80, 50, 8);
            var boss = Placement.At(new Point3D(0, 0, 9)) * (Part)new Cylinder(13, 18);
            return plate.Add(boss).Value.Subtract(new Cylinder(7, bore)).Value;
        }

        static int Top(Part p) => p.Faces().Select((f, i) => (f, i)).Where(x => x.f.GeometryKind == GeometryKind.Plane).MaxBy(x => Extent.Of(x.f.Bounds().Value).Centre[2]).i;
        var (before, after) = (Bracket(60), Bracket(30));
        var then = Of(before, Selects.Faces, [Top(before)]);
        Quiet(then, Of(after, Selects.Faces, [Top(after)]), "faces");

        // Where another like it is truly about as near, that is still said, naming it: a hole at x = 10 remembered, and
        // now two, at 6 and 15, the one at 6 selected.
        var (one, two) = (Drilled(new Box(100, 50, 5), 10), Drilled(new Box(100, 50, 5), 6, 15));
        var near = Values.InWords.Plain(Of(one, Selects.Edges, [Rim(one, 10, 2.5)]).Differences(Of(two, Selects.Edges, [Rim(two, 6, 2.5)]), "edges"));
        Assert.Equal("This selector now selects the circle through (3, 0, 2.5) mm, which may not be the one that was through (7, 0, 2.5) mm (another like " +
                     "it, through (12, 0, 2.5) mm, is about as near), unlike when it was made.", near);

        // A rival a little bigger is still like it (the review): r3 remembered at 10; now r3 at 7 and r3.5 at 14, the one
        // at 7 selected. Its size is within a quarter of the remembered one's.
        var bigger = ((Part)new Box(100, 50, 5)).Subtract(Placement.At(new Point3D(7, 0, 0)) * new Cylinder(3, 20)).Value
            .Subtract(Placement.At(new Point3D(14, 0, 0)) * new Cylinder(3.5, 20)).Value;
        var rival = Values.InWords.Plain(Of(one, Selects.Edges, [Rim(one, 10, 2.5)]).Differences(Of(bigger, Selects.Edges, [Rim(bigger, 7, 2.5)]), "edges"));
        Assert.NotNull(rival);
        Assert.Contains("is about as near)", rival);
    }

    [Fact]
    public void A_face_faces_one_way_and_a_seam_lies_on_one_face()
    {
        // A 60 × 40 × 8 plate (z from -4 to 4) with a hole r4 at (15, 5): its top face is remembered by the point of it
        // nearest the centre of its box (that centre itself), facing up; the hole's wall by the point nearest its box's
        // centre, facing the hole's axis; the wall's seam lies on that one face only, so it has one facing.
        Part plate = ((Part)new Box(60, 40, 8)).Subtract(Placement.At(new Point3D(15, 5, 0)) * new Cylinder(4, 20)).Value;
        var faces = Expectation.Of(plate.Faces(), plate).Elements!;
        var topFace = Assert.Single(faces, f => f.Type == "plane" && f.Facing[0][2] == 1);
        Assert.Equal([0, 0, 4], topFace.At);
        Assert.Equal(60 * 40 - Math.PI * 16, topFace.Measure, 2);
        var wall = Assert.Single(faces, f => f.Type == "cylinder");
        Assert.Equal(4, Distance(wall.At, [15, 5, wall.At[2]]), 3);
        Assert.Equal(1, Distance(wall.Facing[0], [0, 0, 0]), 6);
        Assert.Equal(0, wall.Facing[0][2], 6);
        var seam = Assert.Single(Expectation.Of(plate.Edges(), plate).Elements!, e => e.Type == "line" && e.Size[2] == 8 && Distance(e.At, [15, 5, 0]) > 3.9 && Distance(e.At, [15, 5, 0]) < 4.1);
        Assert.Single(seam.Facing);

        static double Distance(double[] a, double[] b) => Math.Sqrt(Enumerable.Range(0, 3).Sum(i => (a[i] - b[i]) * (a[i] - b[i])));
    }

    [Fact]
    public void More_than_256_are_remembered_by_the_box_round_them_and_never_by_elements()
    {
        // A 400 × 40 × 4 plate drilled with 130 holes r1, 3 mm apart from x = -193.5: the circles of their rims, 260 edges.
        var xs = Enumerable.Range(0, 130).Select(i => -193.5 + i * 3).ToArray();
        var plate = ((Part)new Box(400, 40, 4)).Subtract(xs.Select(x => (Part)(Placement.At(new Point3D(x, 0, 0)) * new Cylinder(1, 20)))).Value;
        var circles = SelectorSteps.Parse(".Where(GeomType.Circle)");
        var then = Expectation.Of(circles.Edges(plate), plate);
        Assert.Equal(260, then.Count);
        Assert.Null(then.Elements);
        Assert.Equal(new Extent([0, 0, 0], [389, 2, 4]), then.Box); // the rims from x = -194.5 to 194.5
        var json = GraphFile.Write(Linked(S.Box(400, 40, 4), Selecting("select.edges", Up, circles.ToString(), then)));
        Assert.Contains("\"box\": {\"centre\": [0, 0, 0], \"size\": [389, 2, 4]}", json);
        Assert.Equal(then, Assert.IsType<Selector>(GraphFile.Read(json).Nodes[1].Arguments["select"]).Expect);
        var listed = Linked(S.Box(400, 40, 4), Selecting("select.edges", Up, circles.ToString(),
            then with { Elements = [.. Enumerable.Repeat(new Element("circle", [0, 0, 0], [2, 2, 0], 6.2832, [[0, 0, 1], [1, 0, 0]]), 260)] }));
        Assert.Contains("more than the 256 remembered one by one", Assert.Throws<GraphFileException>(() => GraphFile.Write(listed)).Message);

        // 256 are held one by one.
        var held = Expectation.Of(new ShapeList<Edge>(circles.Edges(plate).Take(256)), plate);
        Assert.Equal(256, held.Elements!.Count);
    }
}
