using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// What the Hole node needs besides Kerf's hole operations: where its points are, and where each hole goes on the solid.
/// The screw sizes are data, not code (D18 of docs/format-4.md): Swarf's own are in <c>Tables/tables.json</c>, and a
/// document reads only the rows copied into it. The C# export writes the same logic as <see cref="ExportedCode"/>,
/// beside it here so the two are changed together; a test runs the export and compares.
/// </summary>
public static class Holes
{
    /// <summary>The countersink's included angle for metric countersunk screws (ISO 10642), in degrees.</summary>
    public const double CountersinkAngle = 90;

    /// <summary>How far a point may be from a face and still be on it, in millimetres: a solved, placed sketch's points
    /// are within a hair of the face; a point visibly off it isn't on it.</summary>
    public const double OnFace = 1e-5;

    /// <summary>The error of a point that can't take a hole.</summary>
    public const string HolePoint = "swarf.hole-point";

    // How a maker puts a sketch of points on the face to drill, in the words on screen, by a way that works: with the
    // sketch selected the view shows only the sketch, so the face is picked with the solid selected, made a Faces node
    // there (the picks panel's "Selector node"), and chosen in the sketch's Plane list (HoleAdviceUiTests follows it).
    private const string Steps = "select the target, click that face in the view and choose Selector node; then select the sketch and " +
                                 "choose the new Faces node in its Plane list.";

    private const string OnTheFace = "Put the sketch on the face to drill: " + Steps;

    /// <summary>
    /// The advice for a sketch's point off the target where the sketch comes before the target in the graph: a node uses
    /// only what is above it, so the target's Faces node, made after the target, can't be the sketch's Plane until the
    /// sketch is moved below the target, by the palette's Move the node down (a plain move, which changes no input). Put
    /// in by the evaluator, which knows the order (<see cref="SketchFirst"/>).
    /// </summary>
    public const string SketchBeforeTarget = "The sketch comes before the target in the graph, so the target's faces can't be its Plane " +
                                             "yet: first select the sketch and move it below the target (Move the node down, Alt+Down, " +
                                             "until it is after the target). Then " + Steps + " Or move the point onto the face.";

    /// <summary>A Hole's error about a sketch's point off the target, with the advice for a sketch that comes before the
    /// target; any other result as it is.</summary>
    public static Value SketchFirst(Value result) =>
        result is ErrorValue { Code: HolePoint, Try: OnTheFace + " Or move the point onto the face." } refused ? refused with { Try = SketchBeforeTarget } : result;

    /// <summary>
    /// Where a Hole's points are, from what its At was given: a sketch's points, a point, or a list of points; or the
    /// node's error, saying what it was given that has none.
    /// </summary>
    public static (IReadOnlyList<Point3D> Points, ErrorValue? None) PointsOf(Value at)
    {
        switch (at)
        {
            case SketchValue sketch:
                var points = PointsOf(sketch.Sketch);
                return points.Count > 0 ? (points, null)
                    : ([], new ErrorValue("swarf.no-points", "The sketch has no points to put holes at.")
                    {
                        Try = "Draw them in the sketch with the Point tool (points that aren't construction).",
                    });
            case VectorValue v:
                return ([new Point3D(v.X, v.Y, v.Z)], null);
            case ListValue list:
                var found = new List<Point3D>();
                for (var n = 0; n < list.Items.Count; n++)
                {
                    if (list.Items[n] is not VectorValue p)
                    {
                        return ([], new ErrorValue("swarf.no-points", $"Item {n + 1} of At is {Parameter.Describe(list.Items[n].Kind)}, not a point.")
                        {
                            Try = "Give At a list of points (vectors), a point, or a sketch with points.",
                        });
                    }

                    found.Add(new Point3D(p.X, p.Y, p.Z));
                }

                return found.Count > 0 ? (found, null)
                    : ([], new ErrorValue("swarf.no-points", "At is an empty list, so there are no points to put holes at.")
                    {
                        Try = "Check what makes the list: a loop that ran no passes makes none.",
                    });
            default:
                return ([], new ErrorValue("swarf.no-points", $"At is {Parameter.Describe(at.Kind)}, which has no points to put holes at.")
                {
                    Try = "Give At a sketch with points, a point, or a list of points.",
                });
        }
    }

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
    /// between faces, so which way to drill isn't clear. Points are numbered from 1, as the maker counts them. The words
    /// are the inspector's: the Target, and a Sketch's Plane, which is where a sketch goes on a face since F11.
    /// </summary>
    /// <param name="shape">The solid drilled.</param>
    /// <param name="points">Where the holes go.</param>
    /// <param name="at">What At was given, so the advice fits it: a sketch is put on the face, a point or a list's item
    /// moved.</param>
    public static (IReadOnlyList<Placement>? Locations, ErrorValue? Problem) Locations(Part shape, IReadOnlyList<Point3D> points, Value? at = null)
    {
        var faces = shape.Faces();
        var locations = new List<Placement>();
        for (var n = 0; n < points.Count; n++)
        {
            var point = points[n];
            var on = faces.Where(f => Checks.Decided(q => f.IsInside(q, OnFace), point)).ToList();
            if (on.Count == 0)
            {
                return (null, new ErrorValue(HolePoint, $"Point {n + 1}, at {Describe(point)}, isn't on the target's surface, so it can't take a hole.")
                {
                    Try = at switch
                    {
                        VectorValue => "Give At a point on the target's surface, on the face to drill.",
                        ListValue => $"Check item {n + 1} of At, and what makes the list: each point must be on the target's surface.",
                        _ => OnTheFace + " Or move the point onto the face.",
                    },
                });
            }

            var normal = on[0].NormalAt(point);
            if (on.Skip(1).Any(f => f.NormalAt(point).Dot(normal) < 1 - 1e-9))
            {
                return (null, new ErrorValue(HolePoint, $"Point {n + 1}, at {Describe(point)}, is on an edge between faces, so which way to drill isn't clear.")
                {
                    Try = "Move it onto one face, clear of the edge.",
                });
            }

            locations.Add(on[0].PlacementAt(point));
        }

        return (locations, null);
    }

    /// <summary>A depth that goes right through the solid from any point on it: more than its bounding box's diagonal.</summary>
    public static double ThroughDepth(Part shape) => Boxes.Enclosure(shape).Holding.Diagonal + 1;

    private static string Describe(Point3D p) =>
        Values.InWords.Alone($"({N(p.X)}, {N(p.Y)}, {N(p.Z)})");

    private static string N(double x) => Values.InWords.Figure(x, Values.NumberValue.Format(x), 4);

    /// <summary>
    /// The same as <see cref="PointsOf(Value)"/>, <see cref="Locations"/> and <see cref="ThroughDepth"/>, as C# for an exported
    /// graph that has a Hole node (C9: it runs without Swarf). A point that can't take a hole throws, as the node's error.
    /// </summary>
    public const string ExportedCode = """

            /// <summary>A hole's tool cut from the target at each place (Swarf's Hole node), the tool made once as the node makes it:
            /// what Kerf warns of the cut kept (Warned.Said), as the node keeps it.</summary>
            private static Part Drilled(Part target, Placement[] at, Part tool) =>
                Warned.Kept(target.Subtract(at.Select(l => (Shape)(l * tool).Shape))).Value;

            /// <summary>Where a hole goes at each point (Swarf's Hole node): a sketch's points, a point, or a list of points; on
            /// the face of the solid the point is on, Z out of the solid, so the hole, which Kerf cuts down its own -Z, goes in.</summary>
            private static Placement[] HoleLocations(Part shape, object at)
            {
                System.Collections.Generic.List<Point3D> points = at switch
                {
                    Sketch sketch => sketch.Vertices().Where(v => !sketch.Edges().SelectMany(e => e.Vertices()).Any(e => e.IsSame(v))).Select(v => v.Center()).ToList(),
                    Vector3D p => [new Point3D(p.X, p.Y, p.Z)],
                    System.Collections.Generic.IEnumerable<object> items => items.Select((item, n) => item is Vector3D p
                        ? new Point3D(p.X, p.Y, p.Z)
                        : throw new Refused("swarf.no-points", $"Item {n + 1} of the hole's points isn't a point.")).ToList(),
                    _ => throw new Refused("swarf.no-points", "A hole's points are a sketch's, a point, or a list of points."),
                };
                if (points.Count == 0)
                {
                    throw new Refused("swarf.no-points", "There are no points to put holes at.");
                }

                var faces = shape.Faces();
                return points.Select((point, n) =>
                {
                    var on = faces.Where(f => Checks.Decided(q => f.IsInside(q, 1e-5), point)).ToList();
                    if (on.Count == 0)
                    {
                        throw new Refused("swarf.hole-point", $"Point {n + 1}, at {point}, isn't on the solid's surface, so it can't take a hole.");
                    }

                    var normal = on[0].NormalAt(point);
                    if (on.Skip(1).Any(f => f.NormalAt(point).Dot(normal) < 1 - 1e-9))
                    {
                        throw new Refused("swarf.hole-point", $"Point {n + 1}, at {point}, is on an edge between faces, so which way to drill isn't clear.");
                    }

                    return on[0].PlacementAt(point);
                }).ToArray();
            }

            /// <summary>A depth that goes right through the solid from any point on it: more than its bounding box's diagonal.</summary>
            private static double ThroughDepth(Part shape) => Boxes.Enclosure(shape).Holding.Diagonal + 1;

        """;
}
