using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of Pattern along a path as one piece of code, which the node runs and the C# export writes into the class
/// it exports (C9: it runs without Swarf), so the graph and the code can't disagree: what the node refuses, the code
/// throws, with the same code and words (<see cref="Refused"/>). Between the markers only Kerf, System and LINQ are
/// used, and every type is written as the exported file's usings find it.
/// <para>
/// Where the copies go: the solid itself is the first, where it is; each copy is moved by where the path has got to from
/// its start, measured along the path's true length. Turned with the path, it is turned too, as the path's own frame
/// turns from its start: a rotation-minimising frame (the one a sweep's profile keeps, so it doesn't spin about the
/// path), carried along by the double reflection method (Wang, Jüttler, Zheng and Liu, 2008), which is exact on a path in
/// one plane, whatever the sampling, and within a hair of exact on one that isn't.
/// </para>
/// </summary>
public static class AlongAPath
{
    /// <summary>The source between the markers, for the export, as FeatureDepth's is.</summary>
    public static string ExportedCode()
    {
        using var stream = typeof(AlongAPath).Assembly.GetManifestResourceStream("Kerf.Swarf.Core.Operations.AlongAPath.cs")
                           ?? throw new InvalidOperationException("Swarf's own AlongAPath.cs isn't embedded in it.");
        using var reader = new StreamReader(stream);
        // Read whatever line endings the file was checked out with (Windows writes \r\n), and written with \n.
        var lines = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var from = Array.FindIndex(lines, l => l.Trim() == "// <exported>");
        var to = Array.FindIndex(lines, l => l.Trim() == "// </exported>");
        var body = lines[(from + 1)..to].Select(l => l.Length == 0 ? l : "    " + l);
        return "\n    /// <summary>Swarf's rules for a pattern along a path (C9).</summary>\n" +
               "    private static class AlongAPath\n    {\n" + string.Join('\n', body).TrimEnd() + "\n    }\n";
    }

    // <exported>
    /// <summary>What the pattern refuses, thrown: its code, what is wrong and what to try, as the node says them.</summary>
    public sealed class Refused(string code, string said, string tryThis) : System.Exception(code + ": " + said)
    {
        public string Code { get; } = code;

        public string Said { get; } = said;

        public string Try { get; } = tryThis;
    }

    // How near two points must be to be one (a closed path's ends), in millimetres; and how far two tangents may turn at a
    // join and still be one way (radians): far below anything a maker draws, far above rounding.
    private const double Near = 1e-6, Smooth = 1e-4;

    // A figure as a maker reads it: up to four places, no trailing zeros, the invariant culture; never "-0".
    private static string F(double x)
    {
        var r = System.Math.Round(x, 4);
        return (r == 0 ? 0 : r).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string P(Point3D p) => $"({F(p.X)}, {F(p.Y)}, {F(p.Z)}) mm";

    /// <summary>
    /// The path a pattern follows, as one wire: a sketch's open curves; or, of a sketch with none, the boundary of its one
    /// face, a closed path (a circle, a rounded rectangle); or curves (a helix) or edges picked on a solid, joined end to
    /// end. Anything that isn't one path is refused.
    /// </summary>
    public static Wire PathOf(object given)
    {
        System.Collections.Generic.IEnumerable<IShape1D> curves;
        if (given is Sketch sketch)
        {
            var faces = sketch.Faces();
            var bounding = faces.SelectMany(f => f.Edges()).ToList();
            var loose = sketch.Edges().Where(e => !bounding.Any(b => b.IsSame(e))).ToList();
            if (loose.Count > 0)
            {
                curves = loose.Cast<IShape1D>();
            }
            else if (faces.Count == 1 && faces[0].InnerWires().Count == 0)
            {
                curves = [faces[0].OuterWire()];
            }
            else
            {
                throw new Refused("swarf.pattern-path", faces.Count == 0
                        ? "The path's sketch has nothing in it to follow."
                        : $"The path's sketch has {(faces.Count == 1 ? "a shape with a hole in it" : $"{faces.Count} shapes")} and no open curves, so it isn't one path.",
                    "Draw the path as lines, arcs and splines (open, or closed into one loop with nothing inside it), in a sketch of its own or beside a profile.");
            }
        }
        else if (given is System.Collections.Generic.IEnumerable<IShape1D> shapes)
        {
            curves = shapes;
        }
        else
        {
            throw new Refused("swarf.pattern-path", "The path isn't a sketch, a curve or edges.", "Give a sketch's path, a helix, or edges picked on a solid.");
        }

        var wires = Wire.Combine(curves.ToList());
        if (wires.Count != 1)
        {
            throw new Refused("swarf.pattern-path", wires.Count == 0 ? "The path has nothing in it to follow." : $"The path must join end to end into one; it makes {wires.Count} separate pieces.",
                "Give curves or edges that join end to end, with no gaps or branches.");
        }

        return wires[0];
    }

    /// <summary>The path given, and where each copy after the solid itself goes along it (<see cref="Distances"/>,
    /// <see cref="Places"/>): the whole rule, one call, for the node and the exported code alike.</summary>
    public static (Wire Path, System.Collections.Generic.IReadOnlyList<Location> Places) Pattern(object given, int count, string spacingIs, double spacing, bool turn)
    {
        var path = PathOf(given);
        return (path, Places(path, Distances(path, count, spacingIs, spacing), turn));
    }

    /// <summary>Whether a path closes on itself: its two ends one point.</summary>
    public static bool Closed(Wire path) => path.StartPoint().DistanceTo(path.EndPoint()) < Near;

    /// <summary>Where a path has a corner, the curves either side of a join running different ways; none on a smooth path.</summary>
    public static System.Collections.Generic.IReadOnlyList<Point3D> Corners(Wire path)
    {
        var edges = path.OrderEdges();
        var corners = new System.Collections.Generic.List<Point3D>();
        var closed = Closed(path);
        for (var k = 0; k < edges.Count - (closed ? 0 : 1); k++)
        {
            var (a, b) = (edges[k], edges[(k + 1) % edges.Count]);
            if (edges.Count == 1 && !closed)
            {
                break;
            }

            // The point the two share, and each one's way along the path there, however each edge runs.
            var aEnd = a.EndPoint();
            var at = new[] { b.StartPoint(), b.EndPoint() }.Any(q => q.DistanceTo(aEnd) < 1e-4) ? aEnd : a.StartPoint();
            var ta = at.DistanceTo(aEnd) < 1e-4 ? a.TangentAt(1.0) : -a.TangentAt(0.0);
            var tb = b.StartPoint().DistanceTo(at) < 1e-4 ? b.TangentAt(0.0) : -b.TangentAt(1.0);
            var cos = (ta.X * tb.X + ta.Y * tb.Y + ta.Z * tb.Z) / (Length(ta) * Length(tb));
            if (System.Math.Acos(System.Math.Clamp(cos, -1, 1)) > Smooth)
            {
                corners.Add(at);
            }
        }

        return corners;
    }

    private static double Length(Vector3D v) => System.Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);

    /// <summary>
    /// How far along the path each copy is, the solid itself the first at 0: <paramref name="spacingIs"/> <c>whole</c>,
    /// the count spread from the start to the end (on a closed path evenly round, the last never on the first);
    /// <c>between</c>, the spacing apart, the count given; <c>fit</c>, the spacing apart, as many as the path holds.
    /// A path too short for them, or a closed one they would come round onto their own start, is refused.
    /// </summary>
    public static double[] Distances(Wire path, int count, string spacingIs, double spacing)
    {
        var length = path.Length;
        var closed = Closed(path);
        var shorter = "Give a smaller Count or Spacing, or choose As many as fit, or The whole path to spread them over it.";
        if (spacingIs == "whole")
        {
            var step = count <= 1 ? 0 : closed ? length / count : length / (count - 1);
            return [.. System.Linq.Enumerable.Range(0, count).Select(k => k * step)];
        }

        if (spacing <= 0)
        {
            throw new Refused("swarf.path-spacing", $"The Spacing along a path must be more than 0 mm; it is {F(spacing)} mm.", "Give how far apart the copies are, along the path.");
        }

        if (spacingIs == "fit")
        {
            // From the start, every spacing, while the path lasts: to its end on an open path, short of the start again on
            // a closed one (a copy there would be on the first).
            count = closed ? (int)System.Math.Ceiling(length / spacing - 1e-9) : (int)System.Math.Floor(length / spacing + 1e-9) + 1;
            if (count > 1000)
            {
                throw new Refused("swarf.path-spacing", $"{count} copies fit along the path {F(spacing)} mm apart; a pattern makes at most 1000.", "Give a bigger Spacing.");
            }

            return [.. System.Linq.Enumerable.Range(0, System.Math.Max(count, 1)).Select(k => k * spacing)];
        }

        var needed = (count - 1) * spacing;
        if (closed && needed >= length - Near)
        {
            throw new Refused("swarf.path-wraps",
                $"{count} copies {F(spacing)} mm apart need {F(needed)} mm of path from the first to the last, and the path is a loop {F(length)} mm round, so the last " +
                (System.Math.Abs(needed - length) <= Near ? "lands on the first." : "comes round past the first."),
                "Give a smaller Count or Spacing, or choose As many as fit, or The whole path to spread them evenly round it.");
        }

        if (!closed && needed > length + Near)
        {
            throw new Refused("swarf.path-too-short",
                $"{count} copies {F(spacing)} mm apart need {F(needed)} mm of path from the first to the last, and the path is {F(length)} mm long.", shorter);
        }

        return [.. System.Linq.Enumerable.Range(0, count).Select(k => k * spacing)];
    }

    /// <summary>
    /// Where each copy goes, after the solid itself: moved by where the path has got to from its start; and, turned
    /// (<paramref name="turn"/>), turned as the path's rotation-minimising frame turns, about its place on the path. A
    /// path with a corner has no one way it runs there, so turning with it is refused, naming the corner.
    /// </summary>
    public static System.Collections.Generic.IReadOnlyList<Location> Places(Wire path, double[] distances, bool turn)
    {
        var start = path.PositionAt(0, PositionMode.Length);
        if (!turn)
        {
            return [.. distances.Skip(1).Select(s =>
            {
                var p = path.PositionAt(s, PositionMode.Length);
                return new Location(new Vector3D(p.X - start.X, p.Y - start.Y, p.Z - start.Z));
            })];
        }

        if (Corners(path) is { Count: > 0 } corners)
        {
            throw new Refused("swarf.path-corner",
                $"The path has {(corners.Count == 1 ? "a corner" : $"{corners.Count} corners")}, at {P(corners[0])}{(corners.Count > 1 ? " and more" : "")}, where it runs no one way, so the copies can't turn with it there.",
                "Round the path's corners (Round corners on its sketch, or a fillet), or switch off Turn with the path to keep each copy as the solid is.");
        }

        // The frame carried along, from the start to the last copy, through samples close enough that a path at a slant
        // stays within a hair (a path in one plane is exact whatever the sampling), and through each copy's own place.
        var length = path.Length;
        const int samples = 512;
        var at = System.Linq.Enumerable.Range(0, samples + 1).Select(k => length * k / samples).Concat(distances).Distinct().Order().ToList();
        var x = at.Select(s => path.PositionAt(s, PositionMode.Length)).ToList();
        var t = at.Select(s => Unit(path.TangentAt(s, PositionMode.Length))).ToList();
        // Any way square to the first tangent will do: a rotation-minimising frame turned about the tangent at the start
        // is the same frame turned so at every point, so the turn from the start to a copy is the same.
        var r = new System.Collections.Generic.List<Vector3D> { Unit(Square(t[0])) };
        for (var k = 0; k + 1 < at.Count; k++)
        {
            r.Add(Reflected(x[k], x[k + 1], t[k], t[k + 1], r[k]));
        }

        var first = new Location(new Plane(x[0], r[0], t[0])).Inverse();
        return [.. distances.Skip(1).Select(s =>
        {
            var k = at.IndexOf(s);
            return new Location(new Plane(x[k], r[k], t[k])) * first;
        })];
    }

    // The next frame's way across, by double reflection: reflect in the plane square to the chord, then in the plane
    // square to the difference of the tangents so reflected, so the frame turns no more than the tangent makes it.
    private static Vector3D Reflected(Point3D x0, Point3D x1, Vector3D t0, Vector3D t1, Vector3D r0)
    {
        var v1 = new Vector3D(x1.X - x0.X, x1.Y - x0.Y, x1.Z - x0.Z);
        var c1 = Dot(v1, v1);
        if (c1 < 1e-24)
        {
            return r0;
        }

        var rL = r0 - v1 * (2 / c1 * Dot(v1, r0));
        var tL = t0 - v1 * (2 / c1 * Dot(v1, t0));
        var v2 = t1 - tL;
        var c2 = Dot(v2, v2);
        var r1 = c2 < 1e-24 ? rL : rL - v2 * (2 / c2 * Dot(v2, rL));
        // Kept square to the tangent and of unit length, against rounding over many steps.
        return Unit(r1 - t1 * Dot(r1, t1));
    }

    private static double Dot(Vector3D a, Vector3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static Vector3D Unit(Vector3D v) => v * (1 / Length(v));

    // A way square to a direction: across it from whichever of Z and X is less along it.
    private static Vector3D Square(Vector3D d)
    {
        var other = System.Math.Abs(d.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
        return new Vector3D(d.Y * other.Z - d.Z * other.Y, d.Z * other.X - d.X * other.Z, d.X * other.Y - d.Y * other.X);
    }
    // </exported>
}
