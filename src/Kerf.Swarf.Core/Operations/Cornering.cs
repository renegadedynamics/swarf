// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever it rounds or cuts a sketch's corners, so the exported program gives and refuses as the
// node does.
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Round corners' and Chamfer corners' check of what Kerf made. Kerf 0.12 rounds a hole of two curves with one corner between
/// them (a drop) by keeping the wrong side of the corner, so the hole all but closes, and says nothing. Between the markers only
/// Kerf, System and LINQ are used, and every type is written as the exported file's usings find it.
/// </summary>
public static class Cornering
{
    // <exported>
    /// <summary>Corners Kerf rounded or cut otherwise than asked, by Swarf's own check.</summary>
    public const string Wrong = "swarf.corners-wrong";

    // Points nearer than this are one, in millimetres; and a turn smaller than this, in radians, is no corner.
    private const double Near = 1e-6, Smooth = 1e-4;

    // Where two edges of an outline meet: the one that arrives there and the one that leaves, each run forwards or back, with the face
    // on the left of them as it is seen from the side its normal points to; none, where there is no face.
    private readonly record struct Joint(Edge In, bool InForward, Edge Out, bool OutForward, Point3D At, Vector3D? Normal);

    /// <summary>
    /// Every corner of a sketch rounded, checked: a place where a curve runs smoothly on into another is none, and Kerf refuses some of
    /// those (a spline in two parts). A sketch of curves alone is Kerf's to judge, as where three of them meet.
    /// </summary>
    public static global::Kerf.Result<Sketch> Rounded(Sketch sketch, double radius)
    {
        static ShapeList<Vertex> Corners(Sketch s)
        {
            var at = Joints(s).Where(j => Turned(j) > Smooth).Select(j => j.At).ToList();
            return new ShapeList<Vertex>(s.Vertices().Where(v => at.Any(p => Far(p, v.Point) <= Near)));
        }

        return sketch.Faces().Count > 0 && Corners(sketch).Count == 0
            ? global::Kerf.Result<Sketch>.Success(sketch)
            : Checked(sketch, radius, false, s => s.Faces().Count > 0 ? Corners(s) : s.Vertices());
    }

    /// <summary>The corners asked for cut off, so far back along each side, checked.</summary>
    public static global::Kerf.Result<Sketch> Chamfered(Sketch sketch, double length, System.Func<Sketch, ShapeList<Vertex>> corners) =>
        Checked(sketch, length, true, corners);

    private static global::Kerf.Result<Sketch> Made(Sketch sketch, double size, bool cut, ShapeList<Vertex> corners) =>
        cut ? global::Kerf.Modeling.Operations.Chamfer(sketch, corners, size) : global::Kerf.Modeling.Operations.Fillet(sketch, corners, size);

    // Where Kerf makes other than was asked, it is asked again with each outline of one or two curves given in more pieces, which it gets
    // right; and refused where that is wrong too.
    private static global::Kerf.Result<Sketch> Checked(Sketch sketch, double size, bool cut, System.Func<Sketch, ShapeList<Vertex>> corners)
    {
        var first = Made(sketch, size, cut, corners(sketch));
        var failed = !first.TryGetValue(out var made);
        if (!failed && Right(sketch, made!, size))
        {
            return first;
        }

        if (Halved(sketch) is { } halved)
        {
            var again = Made(halved, size, cut, corners(halved));
            if (again.TryGetValue(out var second) && Right(sketch, second, size))
            {
                return again;
            }
        }

        return failed ? first : throw new Refused(Wrong, "Kerf didn't make every corner of this sketch as asked, so it isn't shown.",
            "Try a slightly different size; or draw the corners rounded or cut in the sketch itself.");
    }

    /// <summary>
    /// Whether a sketch is another with its corners rounded or cut: as many faces, as many holes in each, each corner's arc or line
    /// from one of its sides to the other, and the area and the length no more changed than those take off or fill in.
    /// </summary>
    public static bool Right(Sketch before, Sketch after, double size)
    {
        static string Holes(Sketch s) => string.Join(' ', s.Faces().Select(f => f.Wires().Count).Order());
        if (Holes(before) != Holes(after))
        {
            return false;
        }

        var edges = after.Edges().Select(e => (Edge: e, From: e.PositionAt(0), To: e.PositionAt(1), Middle: e.PositionAt(0.5))).ToList();
        var taken = new System.Collections.Generic.HashSet<int>();
        var (area, spare, length) = (0.0, 0.0, 0.0);
        var joints = Joints(before);
        foreach (var joint in joints)
        {
            var turn = Turned(joint);
            if (turn <= Smooth)
            {
                continue;
            }

            // The arc or line across it is the nearest there is from one side to the other.
            var across = Enumerable.Range(0, edges.Count).Where(i => !taken.Contains(i)).OrderBy(i => Far(edges[i].Middle, joint.At)).Take(12)
                .FirstOrDefault(i => Across(joint, edges[i].Edge, edges[i].From, edges[i].To), -1);
            if (across < 0)
            {
                // Kerf leaves a joint that is all but smooth as it is, and one where so little would change can't be told.
                if (turn > 0.02 && turn * size > 10 * Near)
                {
                    return false;
                }

                continue;
            }

            taken.Add(across);
            var (edge, from, to, _) = edges[across];
            var forward = On(joint.In, from) && On(joint.Out, to);
            var (p, q) = forward ? (from, to) : (to, from);
            var (one, other) = (Share(joint.In, joint.InForward ? 1 : 0, p), Share(joint.Out, joint.OutForward ? 0 : 1, q));
            length += edge.Length - (System.Math.Abs(other.To - other.From) * joint.Out.Length) - (System.Math.Abs(one.To - one.From) * joint.In.Length);
            if (joint.Normal is { } normal)
            {
                // What is now left out or filled in: round by the arc or the line, and back by the corner.
                System.Collections.Generic.List<Point3D> loop = [.. Points(edge, forward ? 0 : 1, forward ? 1 : 0), .. Points(joint.Out, other.To, other.From), .. Points(joint.In, one.From, one.To)];
                // By chords, whose error is a quarter as great for twice as many: so all but none of it is left.
                var change = ((4 * Round(loop, normal)) - Round([.. loop.Where((_, i) => i % 33 % 2 == 0)], normal)) / 3;
                area += change;
                spare += System.Math.Abs(change);
            }
        }

        // An edge between two faces is a side of both, and is rounded in each.
        static double Long(Sketch s) => (s.Faces().Count == 0 ? s.Edges() : s.Faces().SelectMany(f => f.Edges())).Sum(e => e.Length);
        var was = Long(before);
        return System.Math.Abs(Long(after) - was - length) <= (Near * (joints.Count + 1)) + (1e-8 * was) &&
            (before.Faces().Count == 0 || System.Math.Abs(after.Area - before.Area - area) <= (0.01 * spare) + (Near * was) + (1e-9 * before.Area));
    }

    // The angle one edge turns by into the next, in radians.
    private static double Turned(Joint joint) =>
        System.Math.Acos(System.Math.Clamp(Dot(Way(joint.In, joint.InForward ? 1 : 0, joint.InForward), Way(joint.Out, joint.OutForward ? 0 : 1, joint.OutForward)), -1, 1));

    // Whether an edge goes from one side of a corner to the other, starting about as far along each: not what is left of one of them.
    // An arc leaves the one the way it goes and runs into the other so, not the long way round.
    private static bool Across(Joint joint, Edge edge, Point3D from, Point3D to)
    {
        var forward = On(joint.In, from) && On(joint.Out, to);
        var (near, far) = (System.Math.Min(Far(from, joint.At), Far(to, joint.At)), System.Math.Max(Far(from, joint.At), Far(to, joint.At)));
        if ((!forward && !(On(joint.In, to) && On(joint.Out, from))) || near < 0.05 * far)
        {
            return false;
        }

        var (p, q) = forward ? (from, to) : (to, from);
        return edge.Radius is null ||
            (Dot(Way(edge, forward ? 0 : 1, forward), Way(joint.In, joint.In.ParameterAtPoint(p), joint.InForward)) > 0.99 &&
             Dot(Way(edge, forward ? 1 : 0, forward), Way(joint.Out, joint.Out.ParameterAtPoint(q), joint.OutForward)) > 0.99);
    }

    // Every place where two edges of a sketch's outlines meet; or, of one with no faces, of its curves.
    private static System.Collections.Generic.List<Joint> Joints(Sketch sketch)
    {
        var made = new System.Collections.Generic.List<Joint>();
        foreach (var face in sketch.Faces())
        {
            var normal = face.NormalAt();
            var rings = face.Wires().Select(w => Ring([.. w.Edges()])).Select(r => (Edges: r, Area: Round([.. r.SelectMany(e => Points(e.Edge, e.Forward ? 0 : 1, e.Forward ? 1 : 0))], normal))).ToList();
            var outer = rings.Count == 0 ? 0 : rings.Max(r => System.Math.Abs(r.Area));
            foreach (var (ring, area) in rings)
            {
                // The outline goes anticlockwise and a hole clockwise, so that the face is on the left of both.
                var run = area > 0 == (System.Math.Abs(area) == outer) ? ring : [.. ring.AsEnumerable().Reverse().Select(e => (e.Edge, !e.Forward))];
                for (var i = 0; i < run.Count; i++)
                {
                    var (into, on) = (run[i], run[(i + 1) % run.Count]);
                    made.Add(new(into.Edge, into.Forward, on.Edge, on.Forward, into.Edge.PositionAt(into.Forward ? 1 : 0), normal));
                }
            }
        }

        if (made.Count == 0)
        {
            // Curves alone: wherever two of them, and no more, end.
            var ends = sketch.Edges().SelectMany(e => new[] { (Edge: e, Start: true, At: e.PositionAt(0)), (Edge: e, Start: false, At: e.PositionAt(1)) }).ToList();
            foreach (var end in ends)
            {
                var here = ends.Where(e => Far(e.At, end.At) <= Near).ToList();
                if (here.Count == 2 && here[0] == end)
                {
                    made.Add(new(end.Edge, !end.Start, here[1].Edge, here[1].Start, end.At, null));
                }
            }
        }

        return made;
    }

    // A closed wire's edges in the order they are met, each run forwards or back.
    private static System.Collections.Generic.List<(Edge Edge, bool Forward)> Ring(System.Collections.Generic.List<Edge> edges)
    {
        var ring = new System.Collections.Generic.List<(Edge Edge, bool Forward)> { (edges[0], true) };
        edges.RemoveAt(0);
        for (var at = ring[0].Edge.PositionAt(1); edges.Count > 0;)
        {
            var next = edges.MinBy(e => System.Math.Min(Far(e.PositionAt(0), at), Far(e.PositionAt(1), at)))!;
            var forward = Far(next.PositionAt(0), at) <= Far(next.PositionAt(1), at);
            ring.Add((next, forward));
            edges.Remove(next);
            at = next.PositionAt(forward ? 1 : 0);
        }

        return ring;
    }

    // The sketch with each outline of one or two curves, and a corner, in more pieces of the same curves; or null where it has none.
    private static Sketch? Halved(Sketch sketch)
    {
        if (!sketch.Faces().Any(f => f.Wires().Any(w => w.Edges().Count < 3)))
        {
            return null;
        }

        Wire Cut(Wire wire)
        {
            var edges = wire.Edges().ToList();
            return edges.Count > 2 || (edges.Count == 1 && Dot(Way(edges[0], 0, true), Way(edges[0], 1, true)) > 1 - 5e-9)
                ? wire
                : Warned.Value(global::Kerf.Construction.ShapeFactory.FromEdgesInAnyOrder(edges.SelectMany(e => new[] { e.Trim(0, 0.5), e.Trim(0.5, 1) })));
        }

        return new Sketch(sketch.Faces().Select(face =>
        {
            var wires = face.Wires().OrderByDescending(w => System.Math.Abs(Round([.. Ring([.. w.Edges()]).SelectMany(e => Points(e.Edge, e.Forward ? 0 : 1, e.Forward ? 1 : 0))], face.NormalAt()))).ToList();
            var made = Warned.Value(global::Kerf.Construction.ShapeFactory.FromWires(Cut(wires[0]), wires.Skip(1).Select(Cut), planarOnly: true, fix: true));
            return (Shape)(Dot(made.NormalAt(), face.NormalAt()) < 0 ? made.Reversed() : made);
        }));
    }

    // The area round some points, as seen from the side a normal points to: more than nought where they go anticlockwise.
    private static double Round(System.Collections.Generic.List<Point3D> points, Vector3D normal)
    {
        var (o, area) = (points[0], 0.0);
        for (var i = 1; i + 1 < points.Count; i++)
        {
            var (ax, ay, az) = (points[i].X - o.X, points[i].Y - o.Y, points[i].Z - o.Z);
            var (bx, by, bz) = (points[i + 1].X - o.X, points[i + 1].Y - o.Y, points[i + 1].Z - o.Z);
            area += (normal.X * ((ay * bz) - (az * by))) + (normal.Y * ((az * bx) - (ax * bz))) + (normal.Z * ((ax * by) - (ay * bx)));
        }

        return area / 2;
    }

    // Places along an edge, from one share of its length to another.
    private static System.Collections.Generic.IEnumerable<Point3D> Points(Edge edge, double from, double to) =>
        Enumerable.Range(0, 33).Select(i => edge.PositionAt(from + ((to - from) * i / 32)));

    // From an end of an edge, 0 or 1, to a point on it, as shares of its length: a closed one's ends are at one point.
    private static (double From, double To) Share(Edge edge, double end, Point3D p) => (end, Far(edge.PositionAt(end), p) <= Near ? end : edge.ParameterAtPoint(p));

    private static bool On(Edge edge, Point3D p) => ((Shape)edge).DistanceTo(p) <= Near;

    private static Vector3D Way(Edge edge, double at, bool forward) => edge.TangentAt(System.Math.Clamp(at, 0, 1)) is var way && forward ? way : way * -1;

    private static double Dot(Vector3D a, Vector3D b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);

    private static double Far(Point3D a, Point3D b) => System.Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)) + ((a.Z - b.Z) * (a.Z - b.Z)));
    // </exported>
}
