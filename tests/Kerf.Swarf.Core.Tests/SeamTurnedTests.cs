using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Geometry;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.BothWays;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A round cutter turned about its own axis changes nothing but where Kerf keeps the seam (C14): a selection of its rim or its wall is the
/// same, and nothing is said. Everything that does change is still said.
/// </summary>
public sealed class SeamTurnedTests
{
    // A plate with a lug at one corner, so that it has one way round; and with the given cut out of it.
    private static Part Plate(bool lug, params Part[] cutters)
    {
        Part made = new Box(60, 40, 10);
        made = lug ? made + new Box(8, 6, 4).Moved(-24, 14, 7) : made;
        return cutters.Aggregate(made, (now, c) => now - c);
    }

    private static Part Drill(double r, double x, double y, double turn, double height = 30, double z = 0) => new Cylinder(r, height).Turned(turn).Moved(x, y, z);

    private static ShapeList<Edge> Rims(Part part, double r) => new([.. part.Edges().Where(e => e.GeometryKind == GeometryKind.Circle && Math.Abs(e.Radius!.Value - r) < 1e-6)]);

    private static ShapeList<Edge> TopRim(Part part, double r) => new([Rims(part, r).MaxBy(e => e.Center().Z)!]);

    private static ShapeList<Face> Walls(Part part, GeometryKind kind = GeometryKind.Cylinder) => new([.. part.Faces().Where(f => f.GeometryKind == kind)]);

    private static string? Edges(Part was, ShapeList<Edge> then, Part now, ShapeList<Edge> selected) =>
        Expectation.Of(then, was).Differences(Expectation.Of(selected, now), "edges");

    private static string? Faces(Part was, ShapeList<Face> then, Part now, ShapeList<Face> selected) =>
        Expectation.Of(then, was).Differences(Expectation.Of(selected, now), "faces");

    [Theory]
    [InlineData(5)]
    [InlineData(30)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(-137)]
    public void A_drill_turned_about_itself_says_nothing(double turn)
    {
        foreach (var lug in new[] { false, true })
        {
            foreach (var (x, y) in new[] { (0.0, 0.0), (11.0, 4.0) })
            {
                var (was, now) = (Plate(lug, Drill(4, x, y, 0)), Plate(lug, Drill(4, x, y, turn)));
                Assert.Null(Edges(was, TopRim(was, 4), now, TopRim(now, 4)));
                Assert.Null(Edges(was, Rims(was, 4), now, Rims(now, 4)));
                Assert.Null(Faces(was, Walls(was), now, Walls(now)));
            }

            // Beside another hole, that stays or is turned as well; stepped; coned; and in the middle of a boss that stays.
            foreach (var other in new[] { 0.0, turn })
            {
                Part Two(double a) => Plate(lug, Drill(4, 11, 4, a), Drill(4, -12, -6, a == 0 ? 0 : other));
                var (one, two) = (Two(0), Two(turn));
                Assert.Null(Edges(one, Right(one), two, Right(two)));
                static ShapeList<Edge> Right(Part p) => new([.. Rims(p, 4).Where(e => e.Center().X > 0)]);
            }

            Part Stepped(double a) => Plate(lug, Drill(3, 11, 4, a), Drill(6, 11, 4, a, 4, 5));
            Rim(Stepped(0), Stepped(turn), 6);
            Part Coned(double a) => Plate(lug, new Cone(2, 7, 10.002).Turned(a).Moved(11, 4, 0));
            Wall(Coned(0), Coned(turn));
            Part Bored(double a) => Plate(lug) + new Cylinder(9, 6).Moved(8, 0, 8) - Drill(4, 8, 0, a, 60);
            Rim(Bored(0), Bored(turn), 4);
            void Rim(Part one, Part two, double r) => Assert.Null(Edges(one, TopRim(one, r), two, TopRim(two, r)));
            void Wall(Part one, Part two) => Assert.Null(Faces(one, Walls(one, GeometryKind.Cone), two, Walls(two, GeometryKind.Cone)));
        }
    }

    [Theory]
    [InlineData(30)]
    [InlineData(90)]
    [InlineData(180)]
    public void What_did_change_is_still_said(double turn)
    {
        var was = Plate(true, Drill(4, 11, 9, 0), Drill(4, 11, -9, 0));
        ShapeList<Edge> Upper(Part p) => new([Rims(p, 4).Where(e => e.Center().Y > 0).MaxBy(e => e.Center().Z)!]);
        ShapeList<Edge> Lower(Part p) => new([Rims(p, 4).Where(e => e.Center().Y < 0).MaxBy(e => e.Center().Z)!]);
        // Another hole of the same size selected.
        var now = Plate(true, Drill(4, 11, 9, turn), Drill(4, 11, -9, turn));
        Assert.Null(Edges(was, Upper(was), now, Upper(now)));
        Assert.NotNull(Edges(was, Upper(was), now, Lower(now)));
        // The part turned half round about its middle, its lug at the other corner, a hole of its four now where another was.
        Part Four(double a) => Plate(false, Drill(4, 11, 9, 0), Drill(4, -11, 9, 0), Drill(4, 11, -9, 0), Drill(4, -11, -9, 0)) is var p ? (p + new Box(8, 6, 4).Moved(-24, 14, 7)).Turned(a) : p;
        ShapeList<Edge> Place(Part p) => new([Rims(p, 4).Where(e => e.Center() is { X: > 0, Y: > 0 }).MaxBy(e => e.Center().Z)!]);
        var (four, round) = (Four(0), Four(180));
        Assert.NotNull(Edges(four, Place(four), round, Place(round)));
        // A wall that has a hole across it isn't the same all the way round.
        Part Crossed(double a) => (Part)new Cylinder(10, 30).Turned(0) - new Cylinder(3, 12).Tipped().Moved(0, -8, 0).Turned(a);
        ShapeList<Face> Outside(Part p) => new([.. Walls(p).Where(f => f.Area > 400)]);
        var (crossed, about) = (Crossed(0), Crossed(turn));
        Assert.NotNull(Faces(crossed, Outside(crossed), about, Outside(about)));
        // A hole filled, and a boss that touches where it was remembered, its seam turned so.
        var hole = Plate(true, Drill(4, 0, 0, 0));
        var at = TopRim(hole, 4)[0].PositionAt(0.5);
        Part Boss(double a) => Plate(true) + Drill(4, at.X * 2, at.Y * 2, a, 10, 0.0001).Moved(0, 0, 3);
        var boss = Boss(turn);
        Assert.NotNull(Edges(hole, TopRim(hole, 4), boss, TopRim(boss, 4)));
    }

    // Any edit at all beside the turn: where nothing is said, the parts are the same but for their seams, and the hole selected is the one it was.
    [Fact]
    public void Nothing_is_kept_quiet_but_the_seam()
    {
        var r = new Random(20261223);
        var (same, quiet, changed) = (0, 0, 0);
        for (var n = 0; n < 400; n++)
        {
            var (length, width) = (60.0, r.Next(3) == 0 ? 60.0 : 40.0);
            var lug = r.Next(2) == 0;
            var pairs = r.Next(2) == 0; // holes in twos, the same each way round
            var holes = Enumerable.Range(0, r.Next(1, 3)).Select(k => (X: 8.0 + (13 * k), Y: (double)r.Next(-9, 10), R: r.Next(2) == 0 ? 3.0 : 4.0)).ToList();
            holes = pairs ? [.. holes, .. holes.Select(h => (-h.X, -h.Y, h.R))] : holes;
            var edit = r.Next(6);
            var turn = r.Next(15, 346);
            var chosen = r.Next(holes.Count);
            // Turned back by the part's own turn to where it faced, within what a facing is allowed (FacingAllowed), it was always judged by its place.
            if (((turn + (edit == 4 ? 180 : edit == 5 ? 90 : 0)) % 360) is < 12 or > 348)
            {
                continue;
            }

            Part Made(bool after)
            {
                var part = (Part)new Box(length, width, 10);
                part = lug ? part + new Box(8, 6, 4).Moved(-24, 14, 7) : part;
                for (var k = 0; k < holes.Count; k++)
                {
                    var (x, y, radius) = holes[k];
                    var mine = after && k == chosen;
                    part -= Drill(mine && edit == 1 ? radius + 0.02 : radius, mine && edit == 2 ? x + 0.02 : x, mine && edit == 3 ? y - 0.5 : y, after ? turn : 0);
                }

                return after && edit == 4 ? part.Turned(180) : after && edit == 5 ? part.Turned(90) : part;
            }

            // The rule is a place, as a maker's Near is: whichever hole is nearest where the chosen one was.
            ShapeList<Edge> Taken(Part p) => new([Rims(p).Where(e => Ring(e).Z > 4).MinBy(e => Math.Abs(Ring(e).X - holes[chosen].X) + Math.Abs(Ring(e).Y - holes[chosen].Y))!]);
            var (was, now) = (Made(false), Made(true));
            var (then, taken) = (Taken(was), Taken(now));
            var said = Edges(was, then, now, taken);
            // Truly the same: every round edge, whatever its seam, and every other corner.
            var alike = Same(Rims(was).Select(Ring), Rims(now).Select(Ring)) && Same(Corners(was), Corners(now)) && Same([Ring(then[0])], [Ring(taken[0])]);
            (same, quiet, changed) = (same + (alike ? 1 : 0), quiet + (said is null ? 1 : 0), changed + (alike ? 0 : 1));
            Assert.True(alike == said is null, $"{n}: edit {edit}, turned {turn}, lug {lug}, pairs {pairs}, {string.Join(" ", holes)}, chosen {chosen}: {(alike ? "the same" : "changed")}, and said {said ?? "nothing"}");
        }

        Assert.True(same > 60 && changed > 200, $"{same} the same, {quiet} quiet, {changed} changed");

        static IEnumerable<Edge> Rims(Part p) => p.Edges().Where(e => e.GeometryKind == GeometryKind.Circle);
        static (double X, double Y, double Z, double R) Ring(Edge e) => e.TryGetCurve(out var c, out _) && c is CircleCurve3D circle
            ? (circle.Circle.Frame.Origin.X, circle.Circle.Frame.Origin.Y, circle.Circle.Frame.Origin.Z, circle.Radius) : default;
        static IEnumerable<(double, double, double, double)> Corners(Part p) =>
            p.Vertices().Where(v => !Rims(p).Any(e => e.StartPoint().DistanceTo(new Point3D(v.X, v.Y, v.Z)) < 1e-6)).Select(v => (v.X, v.Y, v.Z, 0.0));
        static bool Same(IEnumerable<(double, double, double, double)> a, IEnumerable<(double, double, double, double)> b)
        {
            static List<string> Said(IEnumerable<(double, double, double, double)> x) => [.. x.Select(p => $"{p.Item1 + 0.0001:0.00} {p.Item2 + 0.0001:0.00} {p.Item3 + 0.0001:0.00} {p.Item4:0.000}").Order(StringComparer.Ordinal)];
            return Said(a).SequenceEqual(Said(b));
        }
    }

    // In a graph, saved and opened, and in the code it exports.
    [Theory]
    [InlineData("edges")]
    [InlineData("faces")]
    public async Task A_graph_and_its_code_say_nothing_of_a_cutter_turned(string what)
    {
        var plate = Box(60, 40, 10).Named("plate");
        var pin = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(30)), ("align", Choice("centre"))).Named("pin");
        var spun = Node("op.rotate", ("shape", Ref(pin)), ("axis", AxisOf("Z")), ("angle", Deg(0))).Named("spun");
        var there = Node("op.move", ("shape", Ref(spun)), ("by", Vector(11, 4, 0))).Named("there");
        var cut = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(there))).Named("cut");
        var taken = Select($"select.{what}", Ref(cut), what == "edges" ? ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()" : ".Where(GeomType.Cylinder)");
        var last = what == "edges" ? Node("op.chamfer", ("edges", taken), ("length", Mm(0.5))) : Node("op.rotate", ("shape", Ref(cut)), ("axis", taken), ("angle", Deg(5)));
        var graph = await Filled(Linked(plate, pin, spun, there, cut, last));
        foreach (var angle in new[] { 30.0, 180 })
        {
            var value = await Last(graph.Replace(graph[spun.Id].WithArgument("angle", Deg(angle))));
            Assert.False(value is ErrorValue, (value as ErrorValue)?.Message);
            Assert.DoesNotContain(value.Warnings, w => w.Code == BuiltIn.SelectionChanged);
        }
    }
}

internal static class Turning
{
    public static Part Moved(this Part part, double x, double y, double z) => new(part.Shape.Translated(new Vector3D(x, y, z)));

    public static Part Turned(this Part part, double degrees) => new(part.Shape.Rotated(Axis3D.Through(Point3D.Origin, new Vector3D(0, 0, 1)), Angle.FromDegrees(degrees)));

    public static Part Tipped(this Part part) => new(part.Shape.Rotated(Axis3D.Through(Point3D.Origin, new Vector3D(1, 0, 0)), Angle.FromDegrees(90)));
}
