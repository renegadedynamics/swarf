using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Swarf's rules for a frame taken from a face or an edge of a part (C9, C34; docs/assemblies.md): what a joint holds one part to
/// another by. An origin, a Z and an X, each decided by what was picked and by ways written down, never by how the model happened to
/// be made: Kerf starts a hole's circle where its cutter's seam was, and runs an axis whichever way the cutter ran.
/// <para>
/// <b>A kept way</b> (<see cref="Directed"/>) says which of the two ways along a line is meant: the one nearer +X, say, of the
/// shape as it is drawn. <b>Zero from</b> (<see cref="Across"/>) says where a turn about Z is counted from: a way laid flat across
/// it. Both turn smoothly as the shape does, and where they can't tell they refuse, saying what to choose instead. Neither knows
/// anything of joints, so another input that turns something about a line could keep its way by them.
/// </para>
/// </summary>
public static class JointFrames
{
    // <exported>
    /// <summary>How near a line may come to square to its kept way, or a frame's Z to the way its zero is from, in degrees, and
    /// still be told: any nearer and a hair's change would turn it right round.</summary>
    public const double Least = 5;

    /// <summary>The way out of the solid, where what is picked has one.</summary>
    public const string Out = "out";

    /// <summary>Where on a straight edge: its middle, or the end its Z points from or to.</summary>
    public const string Middle = "middle", Start = "start", End = "end";

    /// <summary>What a frame's zero is from where it is an edge or a face of the part.</summary>
    public const string Picked = "pick";

    /// <summary>What a frame is refused by: what was picked, the way it points, where on it, and where its zero is from.</summary>
    public const string BadPick = "swarf.frame-pick", BadWay = "swarf.frame-way", BadPlace = "swarf.frame-place", BadZero = "swarf.frame-zero",
                        BadZeroPick = "swarf.frame-zero-pick", BadZeroWay = "swarf.frame-zero-way";

    /// <summary>
    /// The frame of one face or edge of a part, in the part's shape as it is drawn.
    /// </summary>
    /// <param name="pick">The faces, or the edges, picked: one of either.</param>
    /// <param name="shape">The shape they are of.</param>
    /// <param name="points">Which way Z points: <see cref="Out"/>, or a kept way (<c>plus-x</c> to <c>minus-z</c>).</param>
    /// <param name="at">Where on a straight edge.</param>
    /// <param name="zero">Where X is from: <c>x</c>, <c>y</c> or <c>z</c> of the shape, or <see cref="Picked"/>.</param>
    /// <param name="zeroPick">The straight edge or flat face it is from, where it is picked.</param>
    /// <param name="zeroPoints">Which way that points.</param>
    /// <param name="offset">How far it is moved along its own X, Y and Z.</param>
    /// <param name="turn">How far it is then turned about its Z, in degrees.</param>
    /// <param name="part">What the part is called.</param>
    /// <param name="took">Told the frame before it was moved or turned; the size, along its own X, Y and Z, of what its origin is the middle or an end of; and the face or edge.</param>
    public static Frame3D Of(object pick, ModelShape shape, string points, string at, string zero, object? zeroPick, string zeroPoints, Vector3D offset, double turn, string part,
                             System.Action<Frame3D, double[], object>? took = null)
    {
        var item = One(pick, part, BadPick, "The frame is taken from");
        if (at != Middle && !(item is Edge { GeometryKind: GeometryKind.Line }))
        {
            throw new Refused(BadPlace, $"Only a straight edge has ends, and what is picked on {part} is {What(item)}.", "Set Where to Its middle, or pick a straight edge.");
        }

        var (z, line, origin, size) = Lines(item, shape, points, at, part);
        var x = Across(z, zero == Picked ? Aimed(One(zeroPick, part, BadZeroPick, "Zero is taken from"), zeroPoints, part) : zero, part);
        if (item is Face face && line is { } within)
        {
            (origin, size) = Centred(face, within, x, z, size is null);
        }

        var frame = Frame3D.At(origin, x, z);
        took?.Invoke(frame, size ?? [0, 0, 0], item);
        var (u, v) = (frame.XDirection, frame.YDirection);
        var (c, s) = (System.Math.Cos(turn * System.Math.PI / 180), System.Math.Sin(turn * System.Math.PI / 180));
        var o = frame.Origin + (V(u) * offset.X + V(v) * offset.Y + z * offset.Z);
        return Frame3D.At(o, V(u) * c + V(v) * s, z);
    }

    /// <summary>
    /// A line's direction, pointing the kept way along it: of its two ways, the one nearer the way named. Refused where the line is
    /// within <see cref="Least"/> of square to that, as which is nearer would change at a hair.
    /// </summary>
    public static Vector3D Directed(Vector3D along, string way, string part, string what, string input = "Points", string code = BadWay)
    {
        var d = Unit(along);
        var near = d.Dot(Way(way));
        return System.Math.Abs(near) >= System.Math.Sin(Least * System.Math.PI / 180) ? d * System.Math.Sign(near)
            : throw new Refused(code, $"{Capital(what)} on {part} runs along {Words(d)}, within {Least}° of square to {Named(way)}, so {Named(way)} doesn't say which way along it is meant.", Choose(d, input));
    }

    /// <summary>
    /// Where a turn about <paramref name="z"/> is counted from: a way laid flat across it. A way of the shape's own (<c>x</c>,
    /// <c>y</c>, <c>z</c>) or one given as a direction. Refused within <see cref="Least"/> of along it, where nothing is left to lay flat.
    /// </summary>
    public static Vector3D Across(Vector3D z, object from, string part)
    {
        var way = from is Vector3D given ? given : Axis((string)from);
        var flat = way - z * z.Dot(way);
        if (Length(flat) >= System.Math.Sin(Least * System.Math.PI / 180))
        {
            return Unit(flat);
        }

        // The shape's own way most nearly square to it.
        var best = System.Linq.Enumerable.MinBy(["x", "y", "z"], k => System.Math.Round(System.Math.Abs(Axis(k).Dot(z)), 6))!.ToUpperInvariant();
        throw from is string own
            ? new Refused(BadZero, $"The frame on {part} points along {Words(z)}, within {Least}° of {part}'s own {own.ToUpperInvariant()}, so its zero can't be counted from {own.ToUpperInvariant()}.", $"Set Zero from to {best}.")
            : new Refused(BadZeroPick, $"What Zero from is picked from on {part} points within {Least}° of the way the frame points, along {Words(z)}, so it says nothing of where a turn starts.", $"Set Zero from to {best}, or pick an edge that runs across it.");
    }

    // The one face or edge picked.
    private static object One(object? pick, string part, string code, string what)
    {
        var (count, one, kind) = pick switch
        {
            ShapeList<Face> faces => (faces.Count, faces.Count == 1 ? faces[0] : null, "faces"),
            ShapeList<Edge> edges => (edges.Count, edges.Count == 1 ? (object)edges[0] : null, "edges"),
            _ => throw new System.ArgumentException("A frame is taken from faces or edges."),
        };
        return one ?? throw new Refused(code, count == 0 ? $"{what} one face or one edge of {part}, and its rule finds none there now." : $"{what} one face or one edge of {part}, and its rule finds {count} {kind}.",
            $"Pick the one you mean on {part}.");
    }

    // What a frame's Z is along, its origin, and the extent of what that is the middle or an end of. For a face whose origin is found
    // once its X is known, a point on the plane or the axis in Line; the size, along the frame's own ways, is null for one round an axis.
    private static (Vector3D Z, Point3D? Line, Point3D Origin, double[]? Size) Lines(object item, ModelShape shape, string points, string at, string part)
    {
        switch (item)
        {
            case Face flat when flat.TryGetPlane(out _):
            {
                var n = Unit(flat.NormalAt()); // with the face's orientation: out of the solid
                return (points == Out ? n : Directed(n, points, part, "the way the face looks"), flat.PositionAt(0.5, 0.5), default, [0, 0, 0]);
            }

            case Face { GeometryKind: GeometryKind.Cylinder or GeometryKind.Cone, AxisOfRotation: { } axis }:
                return (Directed(NoOut(V(axis.Direction), points, "The axis of a round face", part), points, part, "the round face's axis"), axis.Origin, default, null);
            case Face { GeometryKind: GeometryKind.Sphere } ball when ball.TryGetSurface(out var surface) && surface is SphericalSurface sphere:
                NoOut(new Vector3D(0, 0, 1), points, "A ball", part);
                return (Way(points), null, sphere.Sphere.Origin, null);
            case Edge { GeometryKind: GeometryKind.Circle, ArcCenter: { } centre } arc:
            {
                // Square to its plane, from two of its radii: a quarter of the way round it is never opposite its start, nor at it.
                var square = (arc.PositionAt(0) - centre).Cross(arc.PositionAt(0.25) - centre);
                // A whole circle's centre is no nearer an end of it; an arc's moves as the arc is made bigger.
                double[] size = arc.PositionAt(0).DistanceTo(arc.PositionAt(1)) < 1e-6 ? [0, 0, 0] : [2 * centre.DistanceTo(arc.PositionAt(0)), 2 * centre.DistanceTo(arc.PositionAt(0)), 0];
                return (points == Out ? OutOf(arc, shape, square, part) : Directed(square, points, part, "the circle's axis"), null, centre, size);
            }

            case Edge { GeometryKind: GeometryKind.Line } edge:
            {
                var (p, q) = (edge.PositionAt(0), edge.PositionAt(1));
                var z = Directed(NoOut(q - p, points, "A straight edge", part), points, part, "the edge");
                var (from, to) = (q - p).Dot(z) > 0 ? (p, q) : (q, p);
                return (z, null, at == Start ? from : at == End ? to : from + (to - from) * 0.5, [0, 0, p.DistanceTo(q)]);
            }

            default:
                throw new Refused(BadPick, $"What is picked on {part} is {What(item)}, which has no one middle or way for a frame.",
                    "Pick a flat or a round face, a ball, a circle's edge or a straight edge.");
        }
    }

    // What has two ways and no way out, asked to point out: which to choose, by the way it runs.
    private static Vector3D NoOut(Vector3D along, string points, string what, string part) => points != Out ? along
        : throw new Refused(BadWay, $"{what} has no way out of {part}, only a line with two ways along it, so which it points has to be said.", Choose(Unit(along), "Points"));

    // The way out of the solid at a circle: the way the one flat face it borders looks.
    private static Vector3D OutOf(Edge arc, ModelShape shape, Vector3D square, string part)
    {
        var ways = new System.Collections.Generic.List<Vector3D>();
        foreach (var face in shape.Faces())
        {
            if (face.TryGetPlane(out _) && System.Linq.Enumerable.Any(face.Edges(), e => e.AsShape().IsSame(arc.AsShape())))
            {
                ways.Add(Unit(face.NormalAt()));
            }
        }

        return ways.Count > 0 && ways.TrueForAll(w => w.Dot(ways[0]) > 0.5) ? ways[0]
            : throw new Refused(BadWay, $"The circle picked on {part} borders {(ways.Count == 0 ? "no flat face" : "flat faces that look opposite ways")}, so it has no way out of {part}, and which way it points has to be said.",
                Choose(Unit(square), "Points"));
    }

    // The middle of a face's box, measured along the frame's own X and Y on its plane, so it is on the face's plane however that
    // slants; or half way along a round face, on its axis. With the size, along the frame's own ways, of what it is the middle of.
    private static (Point3D Origin, double[] Size) Centred(Face face, Point3D on, Vector3D x, Vector3D z, bool round)
    {
        var frame = Frame3D.At(on, x, z);
        var box = Boxes.Of(face.AsShape().Moved(Placement.FromFrame(frame).Inverted())).Box;
        var (low, high) = (box.Minimum, box.Maximum);
        return round ? (on + z * ((low.Z + high.Z) / 2), [0, 0, high.Z - low.Z])
            : (on + V(frame.XDirection) * ((low.X + high.X) / 2) + V(frame.YDirection) * ((low.Y + high.Y) / 2), [high.X - low.X, high.Y - low.Y, 0]);
    }

    // Which way the edge or the face that a frame's zero is from points.
    private static object Aimed(object item, string points, string part) => item switch
    {
        Face flat when flat.TryGetPlane(out _) => Unit(flat.NormalAt()) is var n && points == Out ? n : Directed(Unit(flat.NormalAt()), points, part, "the way the face for its zero looks", "Zero points", BadZeroWay),
        Edge { GeometryKind: GeometryKind.Line } edge when edge.PositionAt(1) - edge.PositionAt(0) is var along =>
            points != Out ? Directed(along, points, part, "the edge for its zero", "Zero points", BadZeroWay)
                : throw new Refused(BadZeroWay, $"The edge on {part} that its zero is from runs two ways, so which it points has to be said.", Choose(Unit(along), "Zero points")),
        _ => throw new Refused(BadZeroPick, $"What its zero is from on {part} is {What(item)}, which points no one way.", "Pick a straight edge or a flat face, or set Zero from to X, Y or Z."),
    };

    /// <summary>The shape's own X, Y or Z that a line runs nearest along, as a kept way: what is offered when one has to be chosen.
    /// Always the plus one, as which way the line itself runs is only how it happened to be made.</summary>
    public static string Nearest(Vector3D d)
    {
        // Of ways as near as each other to rounding, the first, so a line at 45° isn't told one way today and another tomorrow.
        return "plus-" + System.Linq.Enumerable.MaxBy(["x", "y", "z"], k => System.Math.Round(System.Math.Abs(Axis(k).Dot(d)), 6));
    }

    private static string Choose(Vector3D d, string input)
    {
        var way = Nearest(d);
        return $"Set {input} to {Named(way)}, or to {Named("minus-" + way[^1])} for the other way.";
    }

    private static Vector3D Way(string way) => Axis(way[^1..]) * (way.StartsWith("minus", System.StringComparison.Ordinal) ? -1 : 1);

    private static Vector3D Axis(string name) => name switch
    {
        "x" => new Vector3D(1, 0, 0),
        "y" => new Vector3D(0, 1, 0),
        "z" => new Vector3D(0, 0, 1),
        _ => throw new System.ArgumentException($"No way {name}."),
    };

    private static string Named(string way) => (way.StartsWith("minus", System.StringComparison.Ordinal) ? "−" : "+") + way[^1..].ToUpperInvariant();

    // "an elliptical edge", "a flat face": what was picked, where it won't do.
    private static string What(object item)
    {
        var (kind, of) = item is Face face ? (face.TryGetPlane(out _) ? GeometryKind.Plane : face.GeometryKind, "face") : (((Edge)item).GeometryKind, "edge");
        return kind switch
        {
            GeometryKind.Plane => $"a flat {of}",
            GeometryKind.Line => $"a straight {of}",
            GeometryKind.Circle => "a circle's edge",
            GeometryKind.Ellipse => "an ellipse's edge",
            GeometryKind.Cylinder or GeometryKind.Cone => $"a round {of}",
            GeometryKind.Sphere => $"a ball's {of}",
            GeometryKind.Torus => $"a rounded {of} that goes round a ring",
            _ => $"a curved {of}",
        };
    }

    private static string Capital(string words) => char.ToUpperInvariant(words[0]) + words[1..];

    private static string Words(Vector3D d)
    {
        string N(double x) => (System.Math.Round(x, 3) + 0.0).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return $"({N(d.X)}, {N(d.Y)}, {N(d.Z)})";
    }

    private static Vector3D V(Direction3D d) => new(d.X, d.Y, d.Z);

    private static double Length(Vector3D v) => System.Math.Sqrt(v.Dot(v));

    private static Vector3D Unit(Vector3D v) => v * (1 / Length(v));
    // </exported>
}
