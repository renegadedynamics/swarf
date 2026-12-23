using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>One section of a loft, as its sides are followed past it (<see cref="LoftSides"/>): its outline and holes' edges, and its plane
/// where it has one.</summary>
internal sealed class LoftSection
{
    private const double On = 1e-4;

    private readonly List<(Edge Edge, Point3D Middle, double Reach, bool Hole)> _edges = [];
    private readonly List<Point3D> _corners = [];
    private readonly Action _check;

    /// <param name="shape">The section.</param>
    /// <param name="check">Called between pieces of the work (<see cref="LoftSides"/>).</param>
    public LoftSection(Shape shape, Action check)
    {
        _check = check;
        if (shape.Type == ShapeKind.Vertex)
        {
            Centre = shape.Center();
            Point = Centre;
            return;
        }

        var holes = new HashSet<Edge>(shape.Faces() is [var one, ..] ? one.InnerWires().SelectMany(w => w.Edges()) : [], ShapeComparer<Edge>.Same);
        _edges = [.. shape.Edges().Select(e => (e, e.PositionAt(0.5), e.Length / 2, holes.Contains(e)))];
        _corners = [.. shape.Vertices().Select(v => v.Center())];
        if (shape.Faces() is [var face, ..])
        {
            Centre = face.Center();
            var normal = face.NormalAt(Centre);
            Facing = new Vector3D(normal.X, normal.Y, normal.Z);
            return;
        }

        // A surface's section is a run of curves: flat where every place on it is in one plane, and a straight line is in many.
        var places = _edges.SelectMany(e => Enumerable.Range(0, 9).Select(k => e.Edge.PositionAt(k / 8.0))).ToList();
        Centre = Middle(places);
        var reach = places.Select(p => p - Centre).MaxBy(v => v.Magnitude);
        var across = places.Select(p => reach.Cross(p - Centre)).MaxBy(v => v.Magnitude);
        if (across.Magnitude > 1e-9 * reach.Magnitude * reach.Magnitude)
        {
            var up = across * (1 / across.Magnitude);
            Facing = places.All(p => Math.Abs((p - Centre).Dot(up)) <= On) ? up : null;
        }
    }

    public Point3D Centre { get; }

    /// <summary>Its place, where it is a point.</summary>
    public Point3D? Point { get; }

    /// <summary>Square to its plane, one way or the other; null for a point, a straight line, or a run that isn't flat.</summary>
    public Vector3D? Facing { get; }

    public static Point3D Middle(IEnumerable<Point3D> places)
    {
        List<Point3D> all = [.. places];
        return new Point3D(all.Average(p => p.X), all.Average(p => p.Y), all.Average(p => p.Z));
    }

    /// <summary>Whether a place is on its outline or a hole's.</summary>
    public bool Near(Point3D p)
    {
        if (Point is { } point)
        {
            return p.DistanceTo(point) <= On;
        }

        // The plane first, then its corners, where most places asked about are, and each edge by how far off it can be at the least.
        return !(Facing is { } && Math.Abs(Off(p)) > On) && (_corners.Any(c => c.DistanceTo(p) <= On) || OnEdge(p, hole: false) || OnEdge(p, hole: true));
    }

    /// <summary>Whether a place on it is on the outline of a hole.</summary>
    public bool InHole(Point3D p) => OnEdge(p, hole: true);

    private bool OnEdge(Point3D p, bool hole) => _edges.Any(e => e.Hole == hole && p.DistanceTo(e.Middle) <= e.Reach + On && From(e.Edge, p) <= On);

    // What costs the most by far, so what is asked before is whether there is time for it.
    private double From(Edge edge, Point3D p)
    {
        _check();
        return ((Shape)edge).DistanceTo(p);
    }

    /// <summary>Whether a place on a side is in it, where the sides are known to pass it at that share of their way: by its plane, if
    /// it has one, which costs nothing to ask.</summary>
    public bool Holds(Point3D p) => Facing is null ? Near(p) : Math.Abs(Off(p)) <= On / 100;

    private double Off(Point3D p) => (p - Centre).Dot(Facing!.Value);

    /// <summary>
    /// Where a line passes through it, in the order it comes to them, by the line's own parameter. Looked for closely, as two sections a hair apart are
    /// passed within a hair of the line's way, and a line that swings back past a plane crosses it more than once, once on the section.
    /// </summary>
    public IEnumerable<double> Crossed(Func<double, Point3D> line, double from, double to)
    {
        double Share(int k, int count) => from + (to - from) * k / count;
        if (Facing is { })
        {
            const int places = 2048;
            var before = Off(line(from));
            for (var k = 1; k <= places; k++)
            {
                if (k % 256 == 0)
                {
                    _check();
                }

                var here = Off(line(Share(k, places)));
                if (before * here < 0 || here == 0)
                {
                    var (low, high) = (Share(k - 1, places), Share(k, places));
                    for (var n = 0; n < 50; n++)
                    {
                        var middle = (low + high) / 2;
                        (low, high) = Off(line(middle)) < 0 == before < 0 ? (middle, high) : (low, middle);
                    }

                    if (Near(line(high)))
                    {
                        yield return high;
                    }
                }

                before = here;
            }

            yield break;
        }

        // In no one plane: where the line comes nearest it, if that is on it. Coarsely, as each place asks how far an edge is.
        double Away(double t) => Point is { } point ? line(t).DistanceTo(point) : _edges.Min(e => From(e.Edge, line(t)));
        const int looks = 256;
        var at = Enumerable.Range(0, looks + 1).Select(k => line(Share(k, looks))).ToList();
        var steps = Enumerable.Range(0, looks).Select(k => at[k].DistanceTo(at[k + 1])).ToList();
        // Half as far again as the straight way between two looks, which on a bend is less than the line goes. One further off than the
        // line could have come since the last asked about can't be on it, and isn't asked about.
        const double bend = 1.5;
        var away = new double[looks + 1];
        for (var (k, least) = (0, 0.0); k <= looks; k++)
        {
            least -= k > 0 ? steps[k - 1] * bend : 0;
            var reach = Reach(k);
            away[k] = least > 2 * reach + On ? least : least = Away(Share(k, looks));
        }

        double Reach(int k) => Math.Max(k > 0 ? steps[k - 1] : 0, k < looks ? steps[k] : 0) * bend;
        for (var k = 0; k <= looks; k++)
        {
            if (away[k] > Reach(k) + On || k > 0 && away[k - 1] <= away[k] || k < looks && away[k + 1] < away[k])
            {
                continue;
            }

            var (low, high) = (Share(Math.Max(k - 1, 0), looks), Share(Math.Min(k + 1, looks), looks));
            for (var n = 0; n < 60 && away[k] > 0; n++)
            {
                var (a, b) = (low + (high - low) / 3, high - (high - low) / 3);
                (low, high) = Away(a) < Away(b) ? (low, b) : (a, high);
            }

            var nearest = away[k] > 0 ? (low + high) / 2 : Share(k, looks);
            if (Near(line(nearest)))
            {
                yield return nearest;
            }
        }
    }
}
