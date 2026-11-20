using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>A standard screw's holes, in millimetres: see <see cref="Holes.Screws"/> for where each figure comes from.</summary>
public sealed record ScrewSize(double Clearance, double CounterboreDiameter, double CounterboreDepth, double CountersinkDiameter);

/// <summary>
/// What the Hole node needs besides Kerf's hole operations: the standard screw sizes, a sketch's points, and where each
/// hole goes on the solid. The C# export writes the same logic as <see cref="ExportedCode"/>, beside it here so the two
/// are changed together; a test runs the export and compares.
/// </summary>
public static class Holes
{
    /// <summary>
    /// The standard sizes, in one place so each figure has one source. Clearance holes are ISO 273's medium (normal)
    /// series. Counterbores fit ISO 4762 socket head cap screws: the diameters and depths of DIN 974-1, which are the
    /// head's diameter and height with room to spare, so the head sits just below the surface. Countersinks fit ISO 10642
    /// countersunk socket head screws: 90°, to the head's theoretical largest diameter, so the head sits flush.
    /// </summary>
    public static IReadOnlyDictionary<string, ScrewSize> Screws { get; } = new Dictionary<string, ScrewSize>(StringComparer.Ordinal)
    {
        ["M3"] = new(3.4, 6.5, 3.4, 6.72),
        ["M4"] = new(4.5, 8, 4.4, 8.96),
        ["M5"] = new(5.5, 10, 5.4, 11.2),
        ["M6"] = new(6.6, 11, 6.4, 13.44),
        ["M8"] = new(9, 15, 8.6, 17.92),
    };

    /// <summary>The countersink's included angle for metric countersunk screws (ISO 10642), in degrees.</summary>
    public const double CountersinkAngle = 90;

    /// <summary>How far a point may be from a face and still be on it, in millimetres: a solved, placed sketch's points
    /// are within a hair of the face; a point visibly off it isn't on it.</summary>
    public const double OnFace = 1e-5;

    /// <summary>
    /// A sketch's points: its vertices that aren't the ends of any of its edges. A sketch keeps its points so
    /// (ConstrainedSketches); a rectangle or a circle has none.
    /// </summary>
    public static IReadOnlyList<Point3D> PointsOf(Sketch sketch) => Found.GetValue(sketch, s =>
    {
        var ends = s.Edges().SelectMany(e => e.Vertices()).ToList();
        return [.. s.Vertices().Where(v => !ends.Any(e => e.IsSame(v))).Select(v => v.Center())];
    });

    // Kept for each sketch, which is immutable: the output column and the summary ask on every redraw, and a long text's
    // hundreds of vertices take milliseconds to compare.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Sketch, IReadOnlyList<Point3D>> Found = [];

    /// <summary>
    /// Where each hole goes: at the point, on the face of the solid it's on, Z out of the solid, so a hole (which Kerf
    /// cuts down its own -Z) goes in. Or why a point can't take one: it isn't on the solid's surface, or it's on an edge
    /// between faces, so which way to drill isn't clear. Points are numbered from 1, as the maker counts them.
    /// </summary>
    public static (IReadOnlyList<Location>? Locations, string? Problem) Locations(Part shape, IReadOnlyList<Point3D> points)
    {
        var faces = shape.Faces();
        var locations = new List<Location>();
        for (var n = 0; n < points.Count; n++)
        {
            var point = points[n];
            var on = faces.Where(f => f.IsInside(point, OnFace)).ToList();
            if (on.Count == 0)
            {
                return (null, $"Point {n + 1}, at {Describe(point)}, isn't on the solid's surface, so it can't take a hole. Place the sketch on the face " +
                              "to drill (Place, with the face as its plane), or move the point onto it.");
            }

            var normal = on[0].NormalAt(point);
            if (on.Skip(1).Any(f => f.NormalAt(point).Dot(normal) < 1 - 1e-9))
            {
                return (null, $"Point {n + 1}, at {Describe(point)}, is on an edge between faces, so which way to drill isn't clear. Move it onto one face.");
            }

            locations.Add(on[0].LocationAt(point));
        }

        return (locations, null);
    }

    /// <summary>A depth that goes right through the solid from any point on it: more than its bounding box's diagonal.</summary>
    public static double ThroughDepth(Part shape) => shape.Shape.Bounds().Diagonal + 1;

    private static string Describe(Point3D p) =>
        $"({Values.NumberValue.Format(p.X)}, {Values.NumberValue.Format(p.Y)}, {Values.NumberValue.Format(p.Z)})";

    /// <summary>
    /// The same as <see cref="PointsOf"/>, <see cref="Locations"/> and <see cref="ThroughDepth"/>, as C# for an exported
    /// graph that has a Hole node (C9: it runs without Swarf). A point that can't take a hole throws, as the node's error.
    /// </summary>
    public const string ExportedCode = """

            /// <summary>Where a hole goes at each of a sketch's points (Swarf's Hole node): on the face of the solid the point is
            /// on, Z out of the solid, so the hole, which Kerf cuts down its own -Z, goes in.</summary>
            private static Location[] HoleLocations(Part shape, Sketch sketch)
            {
                var ends = sketch.Edges().SelectMany(e => e.Vertices()).ToList();
                var points = sketch.Vertices().Where(v => !ends.Any(e => e.IsSame(v))).Select(v => v.Center()).ToList();
                if (points.Count == 0)
                {
                    throw new InvalidOperationException("The sketch has no points to put holes at.");
                }

                var faces = shape.Faces();
                return points.Select((point, n) =>
                {
                    var on = faces.Where(f => f.IsInside(point, 1e-5)).ToList();
                    if (on.Count == 0)
                    {
                        throw new InvalidOperationException($"Point {n + 1}, at {point}, isn't on the solid's surface, so it can't take a hole.");
                    }

                    var normal = on[0].NormalAt(point);
                    if (on.Skip(1).Any(f => f.NormalAt(point).Dot(normal) < 1 - 1e-9))
                    {
                        throw new InvalidOperationException($"Point {n + 1}, at {point}, is on an edge between faces, so which way to drill isn't clear.");
                    }

                    return on[0].LocationAt(point);
                }).ToArray();
            }

            /// <summary>A depth that goes right through the solid from any point on it: more than its bounding box's diagonal.</summary>
            private static double ThroughDepth(Part shape) => shape.Shape.Bounds().Diagonal + 1;

        """;
}
