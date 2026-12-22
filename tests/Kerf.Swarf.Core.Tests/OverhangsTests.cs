using Kerf.Construction;
using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Whether a curved face turns back on itself, proved from its control points (<see cref="Overhangs"/>), and that Up to the
/// next face is never given past an overhang a grid of points would miss (its second review, finding 1).
/// </summary>
[Kerf.Swarf.Tests.RunsLong(30, "Free-form panels cut by Kerf, some seconds each: 10 to 30 s in all on a loaded machine (22 December 2026).")]
public sealed class OverhangsTests
{
    private const double Size = 60;

    // One smooth cubic face over a grid of control points, z as given, its x and y going evenly with its parameters (each
    // control point where its knots' mean is); then a panel 5 mm thick of it.
    private static Face Sheet(int across, int along, Func<double, double, double> z)
    {
        static double At(int n, int of) => Size * (Enumerable.Range(n - 2, 3).Average(k => (double)Math.Clamp(k, 0, of - 3)) / (of - 3) - 0.5);
        var points = Enumerable.Range(0, across).SelectMany(i => Enumerable.Range(0, along).Select(j => new Point3D(At(i, across), At(j, along), z(At(i, across), At(j, along))))).ToArray();
        static double[] Knots(int n) => [.. Enumerable.Range(0, n - 2).Select(i => (double)i)];
        static int[] Times(int n) => [.. Enumerable.Range(0, n - 2).Select(i => i == 0 || i == n - 3 ? 4 : 1)];
        var surface = new BSplineSurface(new Grid<Point3D>(points, across, along), Knots(across), Knots(along), Times(across), Times(along), 3, 3, false, false);
        return ShapeFactory.FromSurface(surface, null).Value.Faces().Single();
    }

    private static Part Panel(Face sheet) => new(Kerf.Modeling.Operations.Extrude([sheet], 5, new ModelExtrudeOptions { Direction = new Vector3D(0, 0, 1) }).Value.Solids());

    // A ridge 2 mm across, between the points of a grid of 16, hanging from a flat sheet, fading out along Y before its ends.
    private static double Nub(double x, double y) => 20 - 2 * Math.Exp(-(x * x) - y * y / 60);

    private static readonly Vector3D Leaning = new Vector3D(1.5, 0, 1).Normalized();

    private static Face Square(double size, double x) =>
        new Kerf.Modeling.Rectangle(size, size).Faces().Select(f => f.Moved(Placement.Translation(x, 0, 0))).Single();

    [Fact]
    public void A_nub_that_falls_between_a_grids_points_is_never_filled_behind()
    {
        // Seen along the slant the nub hides some of the sheet behind it: it can't be cut away, so it is refused.
        var refused = Assert.Throws<Refused>(() => FeatureDepth.UpToNext([Square(50, -30)], Panel(Sheet(61, 13, Nub)), false, false, out _, Leaning));
        Assert.Equal(FeatureDepth.NextNotJudged, refused.Code);
        Assert.Contains("Up to the last face", refused.Try, StringComparison.Ordinal);
    }

    [Fact]
    public void A_curved_face_that_nowhere_turns_back_is_proved_so_and_said_to_be_sure()
    {
        // Straight up, the same nub hides nothing.
        var made = FeatureDepth.UpToNext([Square(50, 0)], Panel(Sheet(61, 13, Nub)), false, false, out var doubt);
        Assert.Null(doubt);
        // The nub's own volume, from the surface's heights, whose x and y go evenly with its parameters.
        var hung = Enumerable.Range(0, 400).Sum(i => Enumerable.Range(0, 400).Sum(j => (20 - Height((i + 0.5) / 8 - 25, (j + 0.5) / 8 - 25)) / 64));
        Assert.Equal(1, (50000 - made.Volume) / hung, 3);

        double Height(double x, double y) => s_nub.Value.Evaluate((x + 30) * 58 / 60, (y + 30) * 10 / 60).Z;
    }

    private static readonly Lazy<Surface> s_nub = new(() => Sheet(61, 13, Nub).TryGetSurface(out var s) ? s : throw new InvalidOperationException());

    [Fact]
    public void Every_kind_of_surface_is_judged_as_its_points_say()
    {
        var random = new Random(3);
        double Next(double from, double to) => from + (to - from) * random.NextDouble();
        Point3D Near(double x, double y, double z) => new(x + Next(-2, 2), y + Next(-2, 2), z + Next(-2, 2));
        var (proved, back) = (new Dictionary<SurfaceKind, int>(), new Dictionary<SurfaceKind, int>());
        for (var n = 0; n < 280; n++)
        {
            // A curve of its own for each: a spline, one with weights, an ellipse's arc.
            Curve3D curve = (n % 3) switch
            {
                0 => new BSplineCurve3D([Near(5, 0, 0), Near(9, 0, 4), Near(5, 0, 8), Near(9, 0, 12), Near(6, 0, 16)], [0.0, 1, 2], [4, 1, 4], 3),
                1 => new BSplineCurve3D([Near(5, 0, 0), Near(9, 0, 5), Near(5, 0, 10), Near(8, 0, 15)], [0.0, 1], [4, 4], 3, false, [1, Next(0.3, 3), Next(0.3, 3), 1]),
                _ => new TrimmedCurve3D(new EllipseCurve3D(new Ellipse3D(Frame3D.At(Near(12, 0, 0), xDirection: new Vector3D(0, 0, 1), zDirection: new Vector3D(0, 1, 0)), 6, 4)), 0.3, Next(1, 5)),
            };
            var (from, turn) = (Next(0, 4), Next(0.5, 6));
            Surface surface = (n % 7) switch
            {
                0 => Rippled(random),
                1 => new ExtrusionSurface(curve, new Direction3D(Next(-1, 1), 1, Next(-1, 1))),
                _ => new RevolutionSurface(curve, new Axis3D(new Point3D(-2, 1, 0), new Direction3D(0, 0, 1))),
            };
            var over = (n % 7) switch
            {
                0 => surface.Bounds,
                1 => (curve.Range, new Interval(-3, 7)),
                _ => (new Interval(from, from + Math.Min(turn, 6.2)), curve.Range),
            };

            // A ring's comes from a solid ring: Kerf 0.12.1 makes a face of part of a ring's surface with two of its edges in the
            // wrong place. A surface that bends sharply is several faces.
            var round = (n % 7) switch
            {
                3 => (Part)new Torus(9, 3, Angle.FromRadians(Next(-1, 1)), Angle.FromRadians(Next(1.2, 5)), Angle.FromRadians(turn)),
                4 => new Cylinder(5, 8, Angle.FromRadians(Math.Min(turn, 2.5))),
                5 => new Cone(5, Next(0, 1) < 0.5 ? 0 : 3, 8, Angle.FromRadians(turn)),
                6 => new Sphere(5, Angle.FromRadians(Next(-1.5, 0)), Angle.FromRadians(Next(0.2, 1.5)), Angle.FromRadians(Math.Min(turn, 2.5))),
                _ => null,
            };
            // Some mirrored, so that their surfaces turn the other way.
            round = round is null ? null : round.Rotated(Axis3D.XAxis, Angle.FromRadians(from));
            round = round is null || n % 3 != 0 ? round : new Part(Kerf.Modeling.Operations.Mirror(round, Frame3D.XY).Solids());
            var face = round is not null
                ? round.Faces().First(f => f.GeometryKind != GeometryKind.Plane)
                : ShapeFactory.FromSurface(surface, over).Value.Faces().First();
            if (n / 7 % 2 == 1)
            {
                face = face.Reversed();
            }

            // Mostly the way it faces, so that some look back nowhere and some a little.
            var way = (face.NormalAt(0.5, 0.5).Normalized() + new Vector3D(Next(-0.9, 0.9), Next(-0.9, 0.9), Next(-0.9, 0.9))).Normalized();
            var hidden = Overhangs.Unproved(face, way, 1e-5, 1e-3, out var found);
            var kind = face.ToSurface().Value.Kind;

            // How much of it looks back, by adding up many small squares of it.
            const int steps = 200;
            var seen = face.ToSurface().Value;
            var (us, vs) = seen.Bounds;
            var (turned, all) = (0.0, 0.0);
            for (var i = 0; i < steps; i++)
            {
                for (var j = 0; j < steps; j++)
                {
                    var (u, v) = (us.Minimum + us.Length * (i + 0.5) / steps, vs.Minimum + vs.Length * (j + 0.5) / steps);
                    var square = seen.Derivative(u, v, 1, 0).Cross(seen.Derivative(u, v, 0, 1)).Magnitude * us.Length * vs.Length / steps / steps;
                    all += square;
                    turned += Math.Max(0, -square * seen.Normal(u, v).ToVector().Dot(way));
                }
            }

            // The squares are of the whole face, and face outwards as it does.
            Assert.Equal(1, all / face.Area, 2);
            Assert.True(seen.Normal((us.Minimum + us.Maximum) / 2, (vs.Minimum + vs.Maximum) / 2).ToVector().Dot(face.NormalAt(0.5, 0.5)) > 0.99, $"{n} {kind}");

            // Never less than there is, and none said to be found that isn't there.
            if (found)
            {
                back[kind] = back.GetValueOrDefault(kind) + 1;
                Assert.True(turned > 0, $"{n} {kind}: said to look back, and none of its squares does.");
            }
            else
            {
                Assert.True(turned <= 1.1 * hidden + 1e-5, $"{n} {kind}: {hidden} mm² said, and {turned} looks back.");
                Assert.True(hidden <= 1e-3, $"{n} {kind}: {hidden} mm² left in doubt, and {turned} looks back.");
                proved[kind] = proved.GetValueOrDefault(kind) + 1;
            }
        }

        foreach (var kind in new[] { SurfaceKind.BSplineSurface, SurfaceKind.SurfaceOfExtrusion, SurfaceKind.SurfaceOfRevolution, SurfaceKind.Torus, SurfaceKind.Cylinder, SurfaceKind.Cone, SurfaceKind.Sphere })
        {
            Assert.True(proved.GetValueOrDefault(kind) > 2 && back.GetValueOrDefault(kind) > 2, $"{kind}: {proved.GetValueOrDefault(kind)} proved, {back.GetValueOrDefault(kind)} back.");
        }
    }

    // A small sheet with weights, uneven knots and hills of its own.
    private static BSplineSurface Rippled(Random random)
    {
        var points = Enumerable.Range(0, 42).Select(n => new Point3D(n / 7 * 3 + random.NextDouble(), n % 7 * 3 + random.NextDouble(), 5 * random.NextDouble())).ToArray();
        var weights = Enumerable.Range(0, 42).Select(_ => 0.5 + random.NextDouble()).ToArray();
        return new BSplineSurface(new Grid<Point3D>(points, 6, 7), [0.0, 1, 3], [2.0, 3, 4.5, 5, 5.5, 6], [4, 2, 4], [3, 1, 1, 1, 1, 3], 3, 2, false, false, new Grid<double>(weights, 6, 7));
    }

    [Fact]
    public void What_is_cut_off_the_surface_is_no_part_of_the_face()
    {
        // The nub, cut away with a round hole: what is left is flat, though the surface under the hole turns back.
        var sheet = Sheet(61, 13, (x, y) => 20 - 6 * Math.Exp(-(x * x + y * y) / 8));
        var whole = Overhangs.Unproved(sheet, Leaning, 1e-5, 1e-3, out var found);
        Assert.True(found && whole > 0);
        var holed = Panel(sheet).Subtract((Part)new Cylinder(16, 100)).Value.Faces().Where(f => f.GeometryKind != GeometryKind.Plane && f.GeometryKind != GeometryKind.Cylinder &&
            f.Center().Z < 21 && Math.Abs(f.NormalAt(0.1, 0.1).Z) > 0.9).ToList();
        Assert.Equal(0, Overhangs.Unproved(Assert.Single(holed), -1 * Leaning, 1e-4, 1e-3, out found));
        Assert.False(found);
    }

    [Fact]
    public void An_edge_is_bounded_from_its_control_points()
    {
        // A wave that dips 0.5 mm under the plane once, narrowly.
        var points = Enumerable.Range(0, 60).Select(i => new Point3D(i, 0, i == 37 ? -1 : 0.25)).ToArray();
        var edge = BSpline.Make(points, [0, 0, 0, .. Enumerable.Range(0, 58).Select(i => (double)i), 57, 57, 57], 3).Value.Edges().Single();
        var least = Enumerable.Range(0, 1000).Min(i => edge.PositionAt(0.6 + i * 1e-4).Z); // where the dip is
        var found = Overhangs.LeastBeyond(edge, Frame3D.At(new Point3D(5, 5, 0), zDirection: new Vector3D(0, 0, 1)), 1e-6);
        Assert.InRange(found, least - 2e-6, least + 1e-9);
    }
}
