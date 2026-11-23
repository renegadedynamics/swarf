using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Place against (the roadmap's phase 3: "put this on that face"; align): a lid on its box, a bracket against a wall, a peg
/// in a hole, two tops made flush. Every placement is checked vertex by vertex against a turn and a move worked out by
/// hand here, never read back from Kerf; and it follows both faces as the model changes.
/// </summary>
public sealed class PlaceAgainstTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(params Node[] nodes) =>
        await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);

    private static async Task<Value> Last(params Node[] nodes) => (await Run(nodes))[nodes[^1].Id];

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    // The placement's own warnings: its selectors, made here without what they selected, say that too.
    private static List<Notice> Own(Value v) => [.. v.Warnings.Where(w => w.Code.StartsWith("swarf.placed", StringComparison.Ordinal))];

    private static Selector Bottom(Node of) => Select("select.faces", Ref(of), ".GroupBy(Axis.Z).First()");

    private static Selector Top(Node of) => Select("select.faces", Ref(of), ".GroupBy(Axis.Z).Last()");

    private static Node Place(Selector face, Selector against, params (string, Argument)[] more) =>
        Node(BuiltIn.PlaceAgainst, [("face", face), ("against", against), .. more]);

    private static Node Moved(Node of, double x, double y, double z) => Node("op.move", ("shape", Ref(of)), ("by", Vector(x, y, z)));

    // Every vertex of the placed part is where the hand-worked map puts the same vertex of the part as given: as sets, to a
    // millionth of a millimetre (Kerf may number them afresh).
    private static void Mapped(Part given, Part placed, Func<(double X, double Y, double Z), (double X, double Y, double Z)> map)
    {
        static string Key((double X, double Y, double Z) p) =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{R(p.X)},{R(p.Y)},{R(p.Z)}");
        static double R(double x) => Math.Round(x, 6) is var r && r == 0 ? 0 : r;
        var expected = given.Vertices().Select(v => v.Center()).Select(p => Key(map((p.X, p.Y, p.Z)))).Order(StringComparer.Ordinal).ToList();
        var actual = placed.Vertices().Select(v => v.Center()).Select(p => Key((p.X, p.Y, p.Z))).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(expected, actual);
        Assert.Equal(given.Volume, placed.Volume, 6);
    }

    // ----- On it

    [Fact]
    public async Task A_lid_goes_on_its_box_centre_on_centre_and_keeps_its_way_round()
    {
        // The box 40 × 20 × 10 centred on the origin: its top at z = 5, centred on (0, 0, 5). The lid 30 × 16 × 4 away at
        // (100, 50, 20): its bottom's centre (100, 50, 18). The two normals (−Z, +Z) face each other already: no turn; the
        // move is (0, 0, 5) − (100, 50, 18) = (−100, −50, −13).
        var box = Box(40, 20, 10);
        var lid = Box(30, 16, 4);
        var away = Moved(lid, 100, 50, 20);
        var place = Place(Bottom(away), Top(box));
        var results = await Run(box, lid, away, place);
        var placed = PartOf(results[place.Id]);
        Mapped(PartOf(results[away.Id]), placed, p => (p.X - 100, p.Y - 50, p.Z - 13));
        Assert.Empty(Own(results[place.Id]));
        var bounds = placed.Shape.Bounds();
        Assert.Equal(5, bounds.Min.Z, 9);
        Assert.Equal(9, bounds.Max.Z, 9);
    }

    [Fact]
    public async Task The_lid_stays_on_the_box_when_the_box_grows_or_moves()
    {
        // A box of 60 × 30 × 16 has its top at z = 8, then moved by (7, −3, 2): at z = 10, centred on (7, −3, 10). The lid's
        // bottom (centred on (100, 50, 18)) goes there: by (−93, −53, −8).
        var box = Box(60, 30, 16);
        var shifted = Moved(box, 7, -3, 2);
        var lid = Box(30, 16, 4);
        var away = Moved(lid, 100, 50, 20);
        var place = Place(Bottom(away), Top(shifted));
        var results = await Run(box, shifted, lid, away, place);
        Mapped(PartOf(results[away.Id]), PartOf(results[place.Id]), p => (p.X - 93, p.Y - 53, p.Z - 8));
    }

    [Fact]
    public async Task A_lid_put_on_by_its_top_is_turned_over_about_X()
    {
        // The lid's top (+Z, centred on (100, 50, 22)) onto the box's top: its normal must go to −Z. Every turn doing that
        // leaves its up pointing down, a tie; of them the rule keeps X along X: the half turn about X, (x, y, z) → (x, −y,
        // −z) about the face's centre, which then lands on (0, 0, 5).
        var box = Box(40, 20, 10);
        var lid = Box(30, 16, 4);
        var away = Moved(lid, 100, 50, 20);
        var place = Place(Top(away), Top(box));
        var results = await Run(box, lid, away, place);
        Mapped(PartOf(results[away.Id]), PartOf(results[place.Id]), p => (p.X - 100, -(p.Y - 50), -(p.Z - 22) + 5));
    }

    [Fact]
    public async Task A_bracket_against_a_wall_stands_upright()
    {
        // The wall 10 × 40 × 30 centred: its right face at x = 5, normal +X, centred on (5, 0, 0). The bracket 20 × 4 × 10
        // centred: its back face's normal −Y, centred on (0, −2, 0). Taking −Y to −X, the turn that keeps up up is a quarter
        // turn about Z, clockwise seen from above: (x, y, z) → (y, −x, z). So the bracket spans x 5 to 9, upright.
        var wall = Box(10, 40, 30);
        var bracket = Box(20, 4, 10);
        var back = Select("select.faces", Ref(bracket), ".GroupBy(Axis.Y).First()");
        var right = Select("select.faces", Ref(wall), ".GroupBy(Axis.X).Last()");
        var place = Place(back, right);
        var results = await Run(wall, bracket, place);
        Mapped(PartOf(results[bracket.Id]), PartOf(results[place.Id]), p => (p.Y + 2 + 5, -p.X, p.Z));
    }

    [Fact]
    public async Task Turn_slide_and_gap_are_measured_on_the_face_it_goes_on()
    {
        // The lid on the box as above, then turned 90° anticlockwise seen from above (about +Z through the landing point),
        // slid 3 along the top's X and −2 along its Y, and lifted 1: (x, y, z) about the bottom's centre (100, 50, 18) →
        // (−(y − 50), x − 100, z − 18) + (3, −2, 5 + 1).
        var box = Box(40, 20, 10);
        var lid = Box(30, 16, 4);
        var away = Moved(lid, 100, 50, 20);
        var place = Place(Bottom(away), Top(box), ("turn", Deg(90)), ("slide-x", Mm(3)), ("slide-y", Mm(-2)), ("gap", Mm(1)));
        var results = await Run(box, lid, away, place);
        Mapped(PartOf(results[away.Id]), PartOf(results[place.Id]), p => (-(p.Y - 50) + 3, p.X - 100 - 2, p.Z - 18 + 6));
    }

    [Fact]
    public async Task A_turned_part_keeps_its_own_turn_when_it_is_put_on()
    {
        // The lid turned 30° about Z first: its bottom still faces −Z, so no turn is needed, and the rule adds none (X is
        // kept as it is, not set back along the model's X). Only the move: by (0, 0, 5) − (0, 0, −2) = (0, 0, 7).
        var box = Box(40, 20, 10);
        var lid = Box(30, 16, 4);
        var turned = Node("op.rotate", ("shape", Ref(lid)), ("axis", AxisOf("Z")), ("angle", Deg(30)));
        var place = Place(Bottom(turned), Top(box));
        var results = await Run(box, lid, turned, place);
        Mapped(PartOf(results[turned.Id]), PartOf(results[place.Id]), p => (p.X, p.Y, p.Z + 7));
    }

    [Fact]
    public async Task The_faces_meet_in_one_plane_on_a_slanted_face()
    {
        // A box turned 30° about Y: its top's normal (sin 30°, 0, cos 30°). The lid's bottom must lie in that plane, facing
        // the other way, its centre on the top's centre: checked as geometry, every point of the placed bottom on the plane.
        var box = Box(40, 20, 10);
        var tilted = Node("op.rotate", ("shape", Ref(box)), ("axis", AxisOf("Y")), ("angle", Deg(30)));
        var lid = Box(30, 16, 4);
        var away = Moved(lid, 100, 50, 20);
        // The top by its number: once turned, the box's end rises higher than its top, so no grouping along Z finds it.
        var number = new Box(40, 20, 10).Faces().ToList().FindIndex(f => f.NormalAt().Z > 0.5);
        var place = Place(Bottom(away), Select("select.faces", Ref(tilted), $".Numbered({number})"));
        var results = await Run(box, tilted, lid, away, place);
        var placed = PartOf(results[place.Id]);
        var (s, c) = (Math.Sin(Math.PI / 6), Math.Cos(Math.PI / 6));
        // The top's centre: (0, 0, 5) turned 30° about Y, (5 sin 30°, 0, 5 cos 30°).
        var (tx, tz) = (5 * s, 5 * c);
        var bottom = placed.Faces().Single(f => Math.Abs(f.NormalAt().X + s) < 1e-9 && Math.Abs(f.NormalAt().Z + c) < 1e-9);
        foreach (var v in bottom.Vertices().Select(v => v.Center()))
        {
            Assert.Equal(0, (v.X - tx) * s + (v.Z - tz) * c, 9);
        }

        var centre = bottom.Center(CenterOf.Mass);
        Assert.Equal(tx, centre.X, 9);
        Assert.Equal(0, centre.Y, 9);
        Assert.Equal(tz, centre.Z, 9);
    }

    [Fact]
    public async Task Rebuilding_the_face_upstream_turns_nothing()
    {
        // The lid chamfered along its top edges: its bottom face is rebuilt by Kerf, numbered and parametrised afresh. The
        // placement is the same move, (0, 0, 7), and no quarter turn: the rule reads the two normals alone.
        var box = Box(40, 20, 10);
        var lid = Box(30, 16, 4);
        var chamfered = Node("op.chamfer", ("edges", Select("select.edges", Ref(lid), ".GroupBy(Axis.Z).Last()")), ("length", Mm(1)));
        var place = Place(Bottom(chamfered), Top(box));
        var results = await Run(box, lid, chamfered, place);
        Mapped(PartOf(results[chamfered.Id]), PartOf(results[place.Id]), p => (p.X, p.Y, p.Z + 7));
    }

    // ----- Flush with it

    [Fact]
    public async Task Flush_lifts_a_part_until_its_top_is_level_with_the_others()
    {
        // A cube 10 tall centred (top at z = 5) beside a box 20 tall moved to x = 30 (top at z = 10): flush, the cube's top
        // goes into the box's top's plane, facing the same way: no turn, only (0, 0, 5) along the normal; across the plane it
        // stays where it stood.
        var cube = Box(10, 10, 10);
        var tall = Box(10, 10, 20);
        var beside = Moved(tall, 30, 0, 0);
        var place = Place(Top(cube), Top(beside), ("how", Choice("flush")));
        var results = await Run(cube, tall, beside, place);
        Mapped(PartOf(results[cube.Id]), PartOf(results[place.Id]), p => (p.X, p.Y, p.Z + 5));
        Assert.Empty(Own(results[place.Id]));
    }

    // ----- Axes in line

    [Fact]
    public async Task A_peg_goes_into_a_hole_centre_on_centre_and_follows_it()
    {
        // A plate 40 × 40 × 10 centred with a hole 8 across at (10, 0); a peg 6 across and 30 long, centred, away at (100, 0,
        // 0). Both axes point up (+Z, D10's rule), so no turn; the peg's middle (100, 0, 0) goes to the hole's (10, 0, 0):
        // by (−90, 0, 0). Moving the hole to (−5, 3) takes the peg with it: by (−105, 3, 0).
        foreach (var (hx, hy) in new[] { (10.0, 0.0), (-5.0, 3.0) })
        {
            var plate = Box(40, 40, 10);
            var drill = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(20)), ("align", Choice("centre")));
            var at = Moved(drill, hx, hy, 0);
            var holed = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(at)));
            var peg = Node("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30)), ("align", Choice("centre")));
            var away = Moved(peg, 100, 0, 0);
            var place = Place(Select("select.faces", Ref(away), ".Where(GeomType.Cylinder)"), Select("select.faces", Ref(holed), ".Where(GeomType.Cylinder)"),
                ("how", Choice("axes")));
            var results = await Run(plate, drill, at, holed, peg, away, place);
            Mapped(PartOf(results[away.Id]), PartOf(results[place.Id]), p => (p.X - 100 + hx, p.Y + hy, p.Z));
            Assert.Empty(Own(results[place.Id]));
        }
    }

    [Fact]
    public async Task A_peg_too_big_for_its_hole_overlaps_and_says_how_much()
    {
        // A peg 10 across in a hole 8 across through a plate 10 thick: they share the ring between, π (5² − 4²) × 10 =
        // 90π ≈ 282.743 mm³.
        var plate = Box(40, 40, 10);
        var drill = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(20)), ("align", Choice("centre")));
        var holed = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(drill)));
        var peg = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(30)), ("align", Choice("centre")));
        var away = Moved(peg, 100, 0, 0);
        var place = Place(Select("select.faces", Ref(away), ".Where(GeomType.Cylinder)"), Select("select.faces", Ref(holed), ".Where(GeomType.Cylinder)"),
            ("how", Choice("axes")));
        var warning = Assert.Single(Own((await Run(plate, drill, holed, peg, away, place))[place.Id]));
        Assert.Equal(Placing.Overlaps, warning.Code);
        Assert.Contains("282.743 mm³", warning.Message);
    }

    // ----- Loud

    [Fact]
    public async Task A_lid_flipped_into_its_box_overlaps_and_says_how_much()
    {
        // Flipped, the lid's bottom faces up and goes on the box's top facing the same way: the lid inside the box, all of
        // its 30 × 16 × 4 = 1920 mm³.
        var box = Box(40, 20, 10);
        var lid = Box(30, 16, 4);
        var away = Moved(lid, 100, 50, 20);
        var place = Place(Bottom(away), Top(box), ("flip", new Literal(new BooleanValue(true))));
        var warning = Assert.Single(Own((await Run(box, lid, away, place))[place.Id]));
        Assert.Equal(Placing.Overlaps, warning.Code);
        Assert.Contains("1920 mm³", warning.Message);
    }

    [Fact]
    public async Task A_slide_off_the_face_is_said()
    {
        // The lid 30 wide on a top 40 wide: slid 36 along X its left edge is at 21, past the top's right edge at 20.
        var box = Box(40, 20, 10);
        var lid = Box(30, 16, 4);
        var place = Place(Bottom(lid), Top(box), ("slide-x", Mm(36)));
        var warning = Assert.Single(Own((await Run(box, lid, place))[place.Id]));
        Assert.Equal(Placing.OffFace, warning.Code);
    }

    [Fact]
    public async Task Faces_that_dont_fit_the_pair_are_refused_in_words()
    {
        var box = Box(40, 20, 10);
        var peg = Node("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30)));
        var side = Select("select.faces", Ref(peg), ".Where(GeomType.Cylinder)");
        var curved = Assert.IsType<ErrorValue>(await Last(box, peg, Place(side, Top(box))));
        Assert.Equal("swarf.place-not-flat", curved.Code);
        Assert.Contains("the Face is curved", curved.Message);

        var flat = Assert.IsType<ErrorValue>(await Last(box, peg, Place(Top(peg), Top(box), ("how", Choice("axes")))));
        Assert.Equal("swarf.place-not-round", flat.Code);

        var two = Assert.IsType<ErrorValue>(await Last(box, peg, Place(Select("select.faces", Ref(peg), ".ParallelTo(Axis.Z)"), Top(box))));
        Assert.Equal("swarf.place-one-face", two.Code);
        Assert.Contains("it was given 2 faces", two.Message);

        var same = Assert.IsType<ErrorValue>(await Last(box, Place(Bottom(box), Top(box))));
        Assert.Equal(BuiltIn.PlaceSamePart, same.Code);
    }

    [Fact]
    public async Task Two_parts_each_placed_on_the_other_are_refused_naming_both()
    {
        // The lid on the box; then the box on the placed lid, which is made from the box: a cycle in what is meant.
        var box = Box(40, 20, 10).Named("box");
        var lid = Box(30, 16, 4).Named("lid");
        var first = Place(Bottom(lid), Top(box)).Named("seated");
        var second = Place(Bottom(box), Top(first));
        var error = Assert.IsType<ErrorValue>(await Last(box, lid, first, second));
        Assert.Equal(BuiltIn.PlaceCycle, error.Code);
        Assert.Contains("Face is of box", error.Message);
        Assert.Contains("Against of seated, which is made from box", error.Message);
    }

    // ----- Suppress

    [Fact]
    public async Task A_suppressed_placement_hands_on_its_part_unmoved_and_one_whose_target_is_off_is_off_with_it()
    {
        var box = Box(40, 20, 10);
        var lid = Box(30, 16, 4);
        var place = Place(Bottom(lid), Top(box));
        var after = Moved(place, 0, 0, 0);
        var off = await Run(box, lid, place with { Suppressed = true }, after);
        // Handed on as a delete would hand it: the lid where it was, z from −2 to 2.
        Assert.Equal(-2, PartOf(off[after.Id]).Shape.Bounds().Min.Z, 9);

        var withBoxOff = await Run(box with { Suppressed = true }, lid, place);
        Assert.IsType<OffValue>(withBoxOff[place.Id]);
    }

    [Fact]
    public async Task A_placed_part_patterns_and_mirrors_where_it_is_placed()
    {
        // The lid on the box (z from 5 to 9), patterned 3 along X 35 apart (between): copies at x 0, 35, 70; mirrored about
        // XY: the lid below the box too, z from −9 to −5.
        var box = Box(40, 20, 10);
        var lid = Box(30, 16, 4);
        var place = Place(Bottom(lid), Top(box));
        var row = Node("op.pattern-line", ("shape", Ref(place)), Dir(1, 0, 0), ("spacing", Mm(35)), ("count", Plain(3)), ("result", Choice("new")));
        var mirror = Node("op.mirror", ("shape", Ref(place)), ("plane", PlaneOf("XY")), ("result", Choice("new")));
        var results = await Run(box, lid, place, row, mirror);
        var copies = PartOf(results[row.Id]);
        Assert.Equal(3, copies.Solids().Count);
        Assert.Equal(85, copies.Shape.Bounds().Max.X, 6);
        Assert.Equal(5, copies.Shape.Bounds().Min.Z, 6);
        Assert.Equal(-9, PartOf(results[mirror.Id]).Shape.Bounds().Min.Z, 6);
    }

    [Fact]
    public async Task A_cones_axis_lines_up_with_a_holes()
    {
        // A cone 10 across tapering to 4, 20 tall, centred, away at (100, 0, 0), its axis up: put in line with a hole 8
        // across at (−6, 4) through a plate. The cone's side's centre of area drops onto its axis at x 100, y 0, at the
        // height of that centre: by hand, for a frustum of radii R = 5, r = 2 and height h = 20 centred on z = 0, the side's
        // centre is h/3 · (R + 2r)/(R + r) above its bottom = 20/3 · 9/7 = 8.5714…, so at z = −10 + 8.5714… = −1.4286; it
        // goes to the hole's middle, z = 0: moved (−106, 4, 1.4286).
        var plate = Box(40, 40, 10);
        var drill = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(20)), ("align", Choice("centre")));
        var at = Moved(drill, -6, 4, 0);
        var holed = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(at)));
        var cone = Node("part.cone", ("diameter", Mm(10)), ("tip", Mm(4)), ("height", Mm(20)), ("align", Choice("centre")));
        var away = Moved(cone, 100, 0, 0);
        var place = Place(Select("select.faces", Ref(away), ".Where(GeomType.Cone)"), Select("select.faces", Ref(holed), ".Where(GeomType.Cylinder)"),
            ("how", Choice("axes")));
        var results = await Run(plate, drill, at, holed, cone, away, place);
        var lift = 10 - 20.0 / 3 * 9 / 7;
        Mapped(PartOf(results[away.Id]), PartOf(results[place.Id]), p => (p.X - 106, p.Y + 4, p.Z + lift));
    }

    // ----- The turn holds steady through a hair of tilt

    [Fact]
    public void A_tilt_in_the_target_moves_the_part_by_no_more_than_the_tilt_within_each_regime()
    {
        // A part 10 × 4 × 2 placed by each of its six faces On each of a box's six faces, the box tilted about X and about
        // Y by 0 to 45°. Between any two tilts with the part in the same regime (turned over first where it must turn more
        // than 150°, else the shortest arc), every point of the part moves by no more than the change of tilt explains: a
        // turn of that much about a line through the box's middle, so at most the change in radians times the distance
        // (every point is within 60 mm of it), twice over for the part's own turn, plus rounding. Only where the regime
        // changes (at 150°, a face turned 30° from opposite) may it jump, and that is said in the rule.
        var part = new Box(10, 4, 2);
        var probes = part.Vertices().Select(v => v.Center()).ToList();
        double[] tilts = [0, 1e-9, 1e-7, 1e-5, 0.001, 0.1, 1, 5, 15, 29, 31, 45];
        foreach (var about in new[] { new Kerf.Geometry.Vector3D(1, 0, 0), new Kerf.Geometry.Vector3D(0, 1, 0) })
        {
            for (var target = 0; target < 6; target++)
            {
                for (var mine = 0; mine < 6; mine++)
                {
                    (List<Kerf.Geometry.Point3D> Points, bool Over) At(double degrees)
                    {
                        var box = new Box(40, 20, 10).Rotate(new Axis(new Kerf.Geometry.Point3D(0, 0, 0), about), degrees);
                        var theirs = box.Faces()[target];
                        var face = part.Faces()[mine];
                        var landing = Placing.Land(new ShapeList<Kerf.Topology.Face>([face]), new ShapeList<Kerf.Topology.Face>([theirs]), "on", 0, 0, 0, 0, 0, false);
                        var (n, m) = (face.NormalAt(), theirs.NormalAt());
                        var apart = Math.Acos(Math.Clamp(-(n.X * m.X + n.Y * m.Y + n.Z * m.Z), -1, 1));
                        return ([.. probes.Select(landing.Map)], Math.PI - apart <= Placing.TurnedOverBand);
                    }

                    var previous = At(tilts[0]);
                    for (var k = 1; k < tilts.Length; k++)
                    {
                        var now = At(tilts[k]);
                        if (now.Over == previous.Over)
                        {
                            var change = (tilts[k] - tilts[k - 1]) * Math.PI / 180;
                            var most = previous.Points.Zip(now.Points).Max(p => Math.Sqrt(Math.Pow(p.First.X - p.Second.X, 2) + Math.Pow(p.First.Y - p.Second.Y, 2) + Math.Pow(p.First.Z - p.Second.Z, 2)));
                            Assert.True(most <= 2 * change * 60 + 1e-9, $"face {mine} on face {target}, tilted {tilts[k - 1]}° to {tilts[k]}° about {about}: a point moved {most} mm");
                        }

                        previous = now;
                    }
                }
            }
        }
    }

    [Fact]
    public void A_lid_put_on_by_its_top_onto_a_face_a_hair_off_level_is_turned_over_about_its_X()
    {
        // The review's case: a part with a lug at +X put on by its top onto a box's top tilted about Y by 0 to 1e-5° and by
        // 0.001° and more: always turned over about X, so the lug stays at +X (x of the lug's corner unchanged in sign).
        var plate = new Box(10, 4, 2);
        var top = plate.Faces().Single(f => f.NormalAt().Z > 0.5);
        foreach (var tilt in new[] { 0, 1e-7, 1e-5, 0.001, 0.1, 1, 15, 29 })
        {
            var box = new Box(40, 20, 10).Rotate(new Axis(new Kerf.Geometry.Point3D(0, 0, 0), new Kerf.Geometry.Vector3D(0, 1, 0)), tilt);
            var theirs = box.Faces().MaxBy(f => f.NormalAt().Z)!;
            var landing = Placing.Land(new ShapeList<Kerf.Topology.Face>([top]), new ShapeList<Kerf.Topology.Face>([theirs]), "on", 0, 0, 0, 0, 0, false);
            // Turned over about X, the part's +X end (5, 0, 1) stays towards +X of the top's centre, and its +Y side goes to −Y.
            var end = landing.Map(new Kerf.Geometry.Point3D(5, 0, 1));
            var side = landing.Map(new Kerf.Geometry.Point3D(0, 2, 1));
            var (c, sn) = (Math.Cos(tilt * Math.PI / 180), Math.Sin(tilt * Math.PI / 180));
            var along = (end.X - landing.At.X) * c - (end.Z - landing.At.Z) * sn; // along the tilted top's own X
            Assert.True(along > 4.9, $"tilted {tilt}°: the +X end went to {along} along the top's X");
            Assert.True(side.Y - landing.At.Y < -1.9, $"tilted {tilt}°: the +Y side went to {side.Y - landing.At.Y}");
        }

        // At the regime's edge, 150°, the two rules meet and differ: said in the rule. Tilted 31° about Y, the shortest arc
        // turns the part over about Y, so its +X end goes to −X: a half turn about the normal from the answer at 29°.
        var steep = new Box(40, 20, 10).Rotate(new Axis(new Kerf.Geometry.Point3D(0, 0, 0), new Kerf.Geometry.Vector3D(0, 1, 0)), 31);
        var face = steep.Faces().MaxBy(f => f.NormalAt().Z)!;
        var beyond = Placing.Land(new ShapeList<Kerf.Topology.Face>([top]), new ShapeList<Kerf.Topology.Face>([face]), "on", 0, 0, 0, 0, 0, false);
        var x = new Kerf.Geometry.Vector3D(Math.Cos(31 * Math.PI / 180), 0, -Math.Sin(31 * Math.PI / 180));
        var moved = beyond.Map(new Kerf.Geometry.Point3D(5, 0, 1));
        Assert.True((moved.X - beyond.At.X) * x.X + (moved.Z - beyond.At.Z) * x.Z < -4.9);
    }

    // ----- Snap points

    [Fact]
    public void The_handles_snap_to_centred_edges_in_line_and_square_turns()
    {
        // The lid 30 × 16 on the top 40 × 20: centred at 0; the lid's left edge (−15) on the top's (−20) at −5, its right
        // (15) on the top's (20) at 5; along Y, −2 and 2. Its edges line up with the top's every quarter turn.
        var top = new Box(40, 20, 10).Faces().Single(f => f.NormalAt().Z > 0.5);
        var bottom = new Box(30, 16, 4).Faces().Single(f => f.NormalAt().Z < -0.5);
        var landing = Placing.Land(new ShapeList<Kerf.Topology.Face>([bottom]), new ShapeList<Kerf.Topology.Face>([top]), "on", 0, 0, 0, 0, 0, false);
        Assert.Equal([0.0, -5, 5], landing.AlongX.Select(n => n.Value));
        Assert.Equal(["centred", "edges in line", "edges in line"], landing.AlongX.Select(n => n.Name));
        Assert.Equal([0.0, -2, 2], landing.AlongY.Select(n => n.Value));
        Assert.Equal([-90.0, 0, 90, 180], landing.Square);
    }
}
