// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever it makes a hull, a full round, a superellipse or a line given a width, so the
// exported program gives, refuses and warns as the node does.
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of the sketch shapes Kerf makes from other curves: Hull, Full round, Line to shape, and Superellipse. Between
/// the markers only Kerf, System and LINQ are used, and every type is written as the exported file's usings find it.
/// </summary>
public static class SketchShapes
{
    // <exported>
    /// <summary>Everything drawn lies along one line, so a hull round it has no area.</summary>
    public const string HullFlat = "swarf.hull-flat";

    /// <summary>Full round given no edge, or several.</summary>
    public const string OneEdge = "swarf.full-round-one-edge";

    /// <summary>A sketch with nothing drawn in it, or nothing the operation can use.</summary>
    public const string NothingDrawn = "swarf.nothing-drawn";

    /// <summary>A sketch that isn't known to be flat on one plane.</summary>
    public const string NoPlane = "swarf.no-sketch-plane";

    /// <summary>A shape Kerf made that isn't the one asked for, by Swarf's own check of it.</summary>
    public const string MadeWrong = "swarf.shape-wrong";

    /// <summary>A superellipse whose drawn curve is further from the true one than a maker could be expected to overlook.</summary>
    public const string SuperellipseNear = "swarf.superellipse-near";

    // Points nearer than this are one, in millimetres.
    private const double Near = 1e-6;

    /// <summary>A sketch with no corners to cut.</summary>
    public const string NoCorners = "swarf.no-corners";

    /// <summary>
    /// A sketch's corners: where two of its lines or curves meet at an angle. Where they run smoothly into one another (a slot's
    /// side into its end) there is nothing to round, and Kerf refuses a rounding there and cuts a flat with a chamfer.
    /// </summary>
    public static ShapeList<Vertex> Corners(Sketch sketch)
    {
        var edges = sketch.Edges();
        return new ShapeList<Vertex>(sketch.Vertices().Where(v =>
        {
            // Which way each line or curve leaves the point.
            var ways = new System.Collections.Generic.List<Vector3D>();
            foreach (var e in edges)
            {
                if (Apart(e.PositionAt(0), v.Point) <= Near)
                {
                    ways.Add(e.TangentAt(0));
                }

                if (Apart(e.PositionAt(1), v.Point) <= Near)
                {
                    ways.Add(e.TangentAt(1) * -1);
                }
            }

            // Straight on, to within a ten-thousandth of a radian.
            return ways.Count != 2 || 1 + ((ways[0].X * ways[1].X) + (ways[0].Y * ways[1].Y) + (ways[0].Z * ways[1].Z)) > 5e-9;
        }));
    }

    /// <summary>The corners a rounding is of: every one, or, of a sketch with none (a circle), what Kerf is given to leave as
    /// it is.</summary>
    public static ShapeList<Vertex> ToRound(Sketch sketch) => Corners(sketch) is { Count: > 0 } corners ? corners : sketch.Vertices();

    /// <summary>The corners a chamfer cuts: every one, and refused where there are none.</summary>
    public static ShapeList<Vertex> ToCut(Sketch sketch) => Corners(sketch) is { Count: > 0 } corners
        ? corners
        : throw new Refused(NoCorners, "The sketch has no corners to cut: its lines and curves all run smoothly into one another.", "Choose a sketch with corners.");

    /// <summary>
    /// The hull of all that is drawn in a sketch, as a band stretched round it would lie: one face on the sketch's plane.
    /// Loose points count, as pegs the band goes round.
    /// </summary>
    public static Sketch Hull(Sketch sketch, Frame3D? frame)
    {
        var (plane, home) = Laid(sketch, frame, "Hull");
        var edges = home.Edges().ToList();
        var corners = home.Vertices().Select(v => v.Point).ToList();
        var pegs = corners.Where(p => !edges.Any(e => Apart(e.PositionAt(0), p) <= Near || Apart(e.PositionAt(1), p) <= Near)).ToList();
        if (edges.Count == 0 && pegs.Count == 0)
        {
            throw new Refused(NothingDrawn, "Nothing is drawn in the sketch, so there is nothing to go round.", "Draw in the sketch first.");
        }

        // Kerf's hull is of edges, so a loose point is given as the end of a line to another point drawn: the line lies
        // inside any hull round them both, so it changes nothing.
        var from = edges.Count > 0 ? edges[0].PositionAt(0) : pegs[0];
        edges.AddRange(pegs.Where(p => Apart(p, from) > Near).Select(p => Warned.Value(global::Kerf.Construction.ShapeFactory.Line(from, p))));
        var points = edges.SelectMany(e => Enumerable.Range(0, 33).Select(i => e.PositionAt(i / 32.0))).ToList();
        if (points.Count == 0 || Flat(points)) // one point alone draws no line at all
        {
            throw new Refused(HullFlat, "All that is drawn is one point, or lies along one straight line, so a hull round it has no area.", "Draw something to one side of the line.");
        }

        var hull = Warned.Value(Kerf.Modeling.Operations.ConvexHull(edges));
        // Kerf's hull is of points along the curves: checked to hold every point drawn, within what a print or a cutter shows.
        if (hull.Faces().Count != 1 || points.Any(p => ((Shape)hull.Shape).DistanceTo(p) > 1e-3))
        {
            throw new Refused(MadeWrong, "Kerf's hull doesn't go round all that is drawn, so it isn't shown.", "Please report it, with the file.");
        }

        return Placement.FromFrame(plane) * hull;
    }

    private static bool Flat(System.Collections.Generic.List<Point3D> points)
    {
        var a = points[0];
        var b = points.MaxBy(p => Apart(a, p));
        var length = Apart(a, b);
        return length <= Near || points.All(p => System.Math.Abs(((b.X - a.X) * (p.Y - a.Y)) - ((b.Y - a.Y) * (p.X - a.X))) / length <= Near);
    }

    /// <summary>
    /// A sketch laid on XY from its plane: the one it is known to be on, else its first face's; refused where it has
    /// neither, as Kerf works these shapes out on XY alone.
    /// </summary>
    private static (Frame3D Plane, Sketch Home) Laid(Sketch sketch, Frame3D? frame, string operation)
    {
        if (frame is null && sketch.Faces() is { Count: > 0 } faces && faces[0].TryGetPlane(out var own))
        {
            var (n, z) = (faces[0].NormalAt(), own.ZDirection);
            frame = (n.X * z.X) + (n.Y * z.Y) + (n.Z * z.Z) < 0 ? own.Reversed() : own;
        }

        if (frame is not { } plane)
        {
            throw new Refused(NoPlane, $"The sketch isn't known to lie on one plane, and {operation} works on a flat sketch alone.",
                "Give it a sketch drawn on a plane, or sketches joined that are on one plane.");
        }

        return (plane, Placement.FromFrame(plane).Inverted() * sketch);
    }

    private static double Apart(Point3D a, Point3D b) =>
        System.Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)) + ((a.Z - b.Z) * (a.Z - b.Z)));

    /// <summary>
    /// One edge of a flat face replaced by an arc that touches it and both its neighbours: the end of the face rounded
    /// right across, or, hollowed, the same arc the other way.
    /// </summary>
    public static Sketch FullRound(ShapeList<Edge> edges, ModelShape of, bool hollow)
    {
        if (of is not Sketch sketch)
        {
            throw new Refused("swarf.wrong-argument", "Full round rounds an edge of a sketch, and this is an edge of a solid.",
                "Pick an edge of a sketch; for a solid's own edges, use Fillet.");
        }

        if (edges.Count != 1)
        {
            throw new Refused(OneEdge, $"Full round takes one edge at a time, and {edges.Count} are selected.", "Pick just the edge at the end to round; add another Full round for another end.");
        }

        return Warned.Value(Kerf.Modeling.Operations.FullRound(edges[0], sketch.Shape, hollow));
    }

    /// <summary>
    /// Every line and curve of a sketch as a band of a width, half each side of it. Corners are sharp (the bands' sides run
    /// on until they meet) or round (about the corner); the ends of an open run are cut square across or rounded past the
    /// end by half the width.
    /// </summary>
    public static Sketch Widened(Sketch sketch, Frame3D? frame, double width, bool roundCorners, bool roundEnds)
    {
        var (plane, home) = Laid(sketch, frame, "Line to shape");
        var edges = home.Edges().ToList();
        if (edges.Count == 0)
        {
            throw new Refused(NothingDrawn, "No lines or curves are drawn in the sketch, so there is nothing to give a width.", "Draw a line, an arc or a spline in it first.");
        }

        // Where each end meets others: one curve's end alone is an end; more are a corner.
        var ends = new System.Collections.Generic.List<(Point3D At, int Count)>();
        foreach (var p in edges.SelectMany(e => new[] { e.PositionAt(0), e.PositionAt(1) }))
        {
            var i = ends.FindIndex(e => Apart(e.At, p) <= Near);
            if (i < 0)
            {
                ends.Add((p, 1));
            }
            else
            {
                ends[i] = (ends[i].At, ends[i].Count + 1);
            }
        }

        // Sharp corners are Kerf's own, traced run by run; round ones are each curve's band and a disc at each corner.
        var pieces = roundCorners
            ? edges.SelectMany(e => Traced(new[] { e }, width).Faces()).Select(f => (Shape)f).ToList()
            : Traced(edges, width).Faces().Select(f => (Shape)f).ToList();
        pieces.AddRange(ends.Where(e => e.Count > 1 ? roundCorners : roundEnds).Select(e => (Shape)(Placement.At(new Point3D(e.At.X, e.At.Y, 0)) * new Circle(width / 2)).Faces()[0]));
        var made = new Sketch(pieces.Take(1));
        if (pieces.Count > 1)
        {
            made = Warned.Value(made.Add(pieces.Skip(1).Select(f => (IShape)f)));
        }

        // Checked: no part of a band is missing (points just inside each side of it, all along), and the whole is no more
        // than the bands, with their corners and ends, could be.
        foreach (var e in edges)
        {
            foreach (var at in new[] { 0.05, 0.25, 0.5, 0.75, 0.95 })
            {
                var (p, t) = (e.PositionAt(at), e.TangentAt(at));
                foreach (var side in new[] { -0.499, 0, 0.499 })
                {
                    if (((Shape)made.Shape).DistanceTo(new Point3D(p.X - (t.Y * side * width), p.Y + (t.X * side * width), 0)) > 1e-4)
                    {
                        throw new Refused(MadeWrong, $"Kerf left out part of the band near ({Figure(p.X)}, {Figure(p.Y)}) mm, so it isn't shown.",
                            "Make the width smaller than the tightest bend, or choose Round corners.");
                    }
                }
            }
        }

        return Placement.FromFrame(plane) * made;
    }

    private static Sketch Traced(System.Collections.Generic.IEnumerable<Edge> edges, double width) =>
        Warned.Value(Kerf.Modeling.Operations.Trace(edges.Select(e => (IShape)e), width));

    /// <summary>A superellipse, centred, as the exported program makes it: how far it strays is a warning.</summary>
    public static Sketch Superellipse(double width, double height, double order)
    {
        var (sketch, off) = Swelled(width, height, order);
        if (off > SuperellipseOff)
        {
            Warned.Add(SuperellipseNear, $"{Strays(off, order)} {StraysTry}");
        }

        return sketch;
    }

    /// <summary>
    /// The curve |x / half the width|ⁿ + |y / half the height|ⁿ = 1, and how far what is drawn strays from it at most. Kerf
    /// draws it as splines through points on it, so it is checked against the curve itself.
    /// </summary>
    public static (Sketch Sketch, double Off) Swelled(double width, double height, double order)
    {
        var made = Warned.Value(global::Kerf.Modeling.Superellipse.Make(width, height, order, SuperellipsePoints));
        // Along any line out of the middle the curve is at p / F(p), F the sum above to the power 1/n: so how far a point
        // drawn is from it, along that line, is |p| × |1 − 1 / F(p)|.
        double F(Point3D p) => System.Math.Pow(System.Math.Pow(System.Math.Abs(2 * p.X / width), order) + System.Math.Pow(System.Math.Abs(2 * p.Y / height), order), 1 / order);
        var drawn = made.Edges().Select(e => e.AsCurve()).SelectMany(c => Enumerable.Range(0, 2001)
            .Select(i => c.Evaluate(c.Range.Minimum + (i / 2000.0 * (c.Range.Maximum - c.Range.Minimum)))));
        return (made, drawn
            .Max(p => System.Math.Sqrt((p.X * p.X) + (p.Y * p.Y)) * System.Math.Abs(1 - (1 / F(p)))));
    }

    private const int SuperellipsePoints = 400;

    /// <summary>How far, in millimetres, a superellipse may stray and nothing be said.</summary>
    public const double SuperellipseOff = 0.01;

    public static string Strays(double off, double order) => $"The curve is up to {Figure(off)} mm from a true superellipse of squareness {Figure(order)}.";

    public const string StraysTry = "For corners as square as this, a Rounded rectangle is exact.";

    private static string Figure(double x) => (System.Math.Round(x, 3) + 0.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    // </exported>
}
