// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever it rounds or cuts a sketch's corners, or makes a hull, a full round, a superellipse or a line given a width, so the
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
    /// side into its end) there is no corner: Kerf's rounding leaves such a joint as it is, but its chamfer cuts a flat there.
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

    /// <summary>
    /// A sketch with every corner rounded. Kerf (0.13.0) refuses the corner of an outline that is one curve, as a drop drawn as one
    /// closed spline, where that curve meets itself (Kerf #157): so it is asked again with such an outline in two halves of the same curve.
    /// </summary>
    public static global::Kerf.Result<Sketch> Rounded(Sketch sketch, double radius)
    {
        var made = global::Kerf.Modeling.Operations.Fillet(sketch, sketch.Vertices(), radius);
        if (made.IsSuccess || !sketch.Faces().Any(f => f.Wires().Any(w => w.Edges().Count == 1)))
        {
            return made;
        }

        static Wire Cut(Wire wire) => wire.Edges() is [var edge]
            ? Warned.Value(global::Kerf.Construction.ShapeFactory.FromEdgesInAnyOrder(new[] { edge.Trim(0, 0.5), edge.Trim(0.5, 1) }))
            : wire;
        var halved = new Sketch(sketch.Faces().Select(face =>
        {
            var again = Warned.Value(global::Kerf.Construction.ShapeFactory.FromWires(Cut(Warned.Value(face.OuterWire())), face.InnerWires().Select(Cut), planarOnly: true, fix: true));
            var (n, z) = (again.NormalAt(), face.NormalAt());
            return (Shape)((n.X * z.X) + (n.Y * z.Y) + (n.Z * z.Z) < 0 ? again.Reversed() : again);
        }));
        var second = global::Kerf.Modeling.Operations.Fillet(halved, halved.Vertices(), radius);
        return second.IsSuccess ? second : made;
    }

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

    /// <summary>Line to shape as the exported program makes it: the node's, its warnings kept (<see cref="Warned"/>).</summary>
    public static Sketch Widened(Sketch sketch, Frame3D? frame, double width, bool roundCorners, bool roundEnds)
    {
        var (made, warnings) = Band(sketch, frame, width, roundCorners, roundEnds);
        foreach (var (code, said, _) in warnings)
        {
            Warned.Add(code, said);
        }

        return made;
    }

    /// <summary>
    /// Every line and curve of a sketch as a band of a width, half each side of it: all that a line of that width, square
    /// across the curve at its middle, passes over as it goes along it. So at a bend tighter than half the width the inside
    /// is filled, as a broad pen fills it. Corners are sharp (the bands' sides run on until they meet) or round (about the
    /// corner); the ends of an open run are cut square across or rounded past the end by half the width. And what to warn of.
    /// <para>
    /// The band is made of pieces that can't fold over themselves, and its outline worked out from theirs (<see cref="Covering"/>), as
    /// Kerf's trace folds at a tight bend and counts the fold twice, and its joins can't be relied on for pieces that lie edge
    /// against edge.
    /// </para>
    /// </summary>
    public static (Sketch Sketch, System.Collections.Generic.IReadOnlyList<(string Code, string Said, string Try)> Warnings) Band(
        Sketch sketch, Frame3D? frame, double width, bool roundCorners, bool roundEnds)
    {
        var (plane, home) = Laid(sketch, frame, "Line to shape");
        var half = width / 2;
        var strands = home.Edges().SelectMany(Strands).ToList();
        if (strands.Count == 0)
        {
            throw new Refused(NothingDrawn, "No lines or curves are drawn in the sketch, so there is nothing to give a width.", "Draw a line, an arc or a spline in it first.");
        }

        if (strands.Count > MostStrands)
        {
            throw new Refused(TooMany, $"The sketch has {strands.Count} lines and curves, and a band is made of at most {MostStrands}.",
                "Draw it with fewer (an arc for each run of short lines), or give parts of it a Line to shape of their own.");
        }

        // The tightest bend of them all, so that the width advised is one that works.
        if (strands.Where(s => s.Curve is not (LineCurve3D or CircleCurve3D)).Select(s => Tightest(s.Curve, s.Range)).DefaultIfEmpty((Radius: double.MaxValue, At: default)).MinBy(t => t.Radius) is var bend &&
            bend.Radius <= half * (1 + 1e-6))
        {
            throw new Refused(TooTight, $"A curve bends to a radius of {Fine(bend.Radius)} mm near {Place(bend.At)}, tighter than half the width, and a band there would fold over itself.",
                (Works(bend.Radius) is > 0 and var most ? $"Make the width {/*<*/Values.InWords.CutDown(/*>*/Fine(most)/*<*/)/*>*/} mm or less, or draw" : "Draw") + " that bend with arcs and lines, which may be as tight as you like.");
        }

        var warnings = new System.Collections.Generic.List<(string, string, string)>();
        // Each piece by its sides, itself on the left of them all.
        var pieces = new System.Collections.Generic.List<System.Collections.Generic.List<Covering.Side>>();
        // Arcs tighter than half the width: where their middle is, and the two ways out of it that the arc's own piece leaves open.
        var pinches = new System.Collections.Generic.List<(Point3D Middle, double One, double Other)>();
        foreach (var strand in strands)
        {
            Along(strand, half, pieces, pinches);
        }

        // Every point where curves end, and which way each leaves it, as an angle.
        var ends = new System.Collections.Generic.List<(Point3D At, System.Collections.Generic.List<double> Ways)>();
        foreach (var (at, way) in strands.SelectMany(s => new[] { (s.Start, s.Leaves), (s.End, s.Arrives * -1) }))
        {
            var i = ends.FindIndex(e => Apart(e.At, at) <= Near);
            if (i < 0)
            {
                ends.Add((at, []));
                i = ends.Count - 1;
            }
            else if (Apart(ends[i].At, at) is > 1e-9 and var gap)
            {
                // Ends as good as together: the hair between them is part of the band, not a slit across it.
                pieces.Add(Bar(new Point3D(at.X + (way.X * gap), at.Y + (way.Y * gap), 0), new Point3D(at.X - (way.X * gap), at.Y - (way.Y * gap), 0), half));
            }

            ends[i].Ways.Add(System.Math.Atan2(way.Y, way.X));
        }

        foreach (var (at, ways) in ends)
        {
            // The widest gap between one way out and the next, anticlockwise: past half a turn, that is the corner's outside.
            var round = ways.Order().ToList();
            var (first, gap) = Enumerable.Range(0, round.Count)
                .Select(i => (round[i], i + 1 < round.Count ? round[i + 1] - round[i] : round[0] + Turn - round[i])).MaxBy(g => g.Item2);
            // What is open there, between the square end of one band and that of the next.
            var (from, open) = (first + (System.Math.PI / 2), gap - System.Math.PI);
            if (ways.Count == 1)
            {
                if (roundEnds)
                {
                    Wedge(pieces, at, 0, half, from, System.Math.PI);
                }
            }
            else if (open <= 1e-12)
            {
                // Straight on, or curves on every side: no outside to fill.
            }
            else if (roundCorners)
            {
                Wedge(pieces, at, 0, half, from, open);
            }
            else
            {
                // The sides, run on, meet this far from the corner.
                var reach = half / System.Math.Cos(open / 2);
                if (System.Math.PI - open < SharpestCorner)
                {
                    throw new Refused(SharpForever, $"The sketch doubles back on itself at {Place(at)}, so sharp corners there would run on without end.", "Choose Round corners.");
                }

                if (reach > LongCorner * width)
                {
                    warnings.Add((SharpLong, $"The corner at {Place(at)} is so narrow that its sides run on {Figure(reach)} mm past it before they meet.", "Choose Round corners to stop it at half the width."));
                }

                pieces.Add(Round([at, Out(at, half, from), Out(at, reach, from + (open / 2)), Out(at, half, from + open)]));
            }
        }

        var made = Covering.Of(pieces, out var touching) ?? throw (touching is { } point ? new Refused(OnlyTouches,
            $"Two parts of the band only just touch, at {Place(point)}, where it would hold together by a single point.",
            /*<*/Values.InWords.Fixed(/*>*/"Make the width a little more or less (0.01 mm will do), so that they clearly join or clearly part."/*<*/)/*>*/) : new Refused(MadeWrong, "The outline of this band couldn't be worked out so that it closes, so it isn't shown.",
            "Try a slightly different width, or give some of the lines a Line to shape of their own; and please report it, with the file."));
        foreach (var (middle, one, other) in pinches)
        {
            var step = half * 1e-3;
            if (!pieces.Any(p => Covering.Covers(p, Out(middle, step, one), Near / 10)) && !pieces.Any(p => Covering.Covers(p, Out(middle, step, other), Near / 10)))
            {
                warnings.Add((Pinched, $"The band narrows to a point at {Place(middle)}: an arc there bends tighter than half the width, and is cut square at both its ends.",
                    "Choose Round ends, make the width smaller, or carry the arc on with a line."));
            }
        }

        return (Placement.FromFrame(plane) * made, warnings);
    }

    /// <summary>A band whose sides touch at a point, and do no more, where Kerf can't hold the shape.</summary>
    public const string OnlyTouches = "swarf.band-only-touches";

    /// <summary>More lines and curves than a band is made of.</summary>
    public const string TooMany = "swarf.band-too-many-lines";

    // The time goes as the square of how many overlap: this many, all under one wide pen, take some seconds.
    private const int MostStrands = 2000;

    /// <summary>A bend tighter than half the width, of a curve whose band Kerf can't make there.</summary>
    public const string TooTight = "swarf.band-bend-too-tight";

    /// <summary>A sharp corner where a line doubles back on itself, whose sides never meet.</summary>
    public const string SharpForever = "swarf.sharp-corner-endless";

    /// <summary>A sharp corner so narrow that it runs far past where the lines meet.</summary>
    public const string SharpLong = "swarf.sharp-corner-long";

    /// <summary>A band that narrows to a point at the middle of a tight arc.</summary>
    public const string Pinched = "swarf.band-pinched";

    // A whole turn; the narrowest corner, in radians, whose sides are run on until they meet (one degree); and how many times
    // the width past the corner that may be before it is said (twice: a corner of about 29 degrees).
    private const double Turn = 2 * System.Math.PI, SharpestCorner = System.Math.PI / 180, LongCorner = 2;

    private static Point3D Out(Point3D from, double far, double way) => new(from.X + (far * System.Math.Cos(way)), from.Y + (far * System.Math.Sin(way)), 0);

    private static string Place(Point3D p) => $"({Figure(p.X)}, {Figure(p.Y)}) mm";

    // A curve of the sketch, or as much of one as has no corner in it: its ends, and the way it goes at each.
    private readonly record struct Strand(Curve3D Curve, Interval Range, Point3D Start, Point3D End, Vector3D Leaves, Vector3D Arrives, double Length);

    // An edge as strands: itself, or a spline with corners inside it (one read from a drawing, say) in parts between them.
    private static System.Collections.Generic.IEnumerable<Strand> Strands(Edge edge)
    {
        if (!edge.TryGetCurve(out var curve, out var range))
        {
            throw new Refused(MadeWrong, "Kerf has no curve for one of the sketch's edges, so its band can't be made.", "Draw it again.");
        }

        while (curve is TrimmedCurve3D trimmed)
        {
            curve = trimmed.BasisCurve;
        }

        if (curve is LineCurve3D or CircleCurve3D)
        {
            return [new(curve, range, edge.PositionAt(0), edge.PositionAt(1), edge.TangentAt(0), edge.TangentAt(1), edge.Length)];
        }

        Vector3D Way(double u) => curve.Derivative(u, 1) is var d && System.Math.Sqrt((d.X * d.X) + (d.Y * d.Y)) is var speed ? new Vector3D(d.X / speed, d.Y / speed, 0) : default;
        // Just inside each part, as at a corner the curve has a way in and another out.
        var hair = (range.Maximum - range.Minimum) * 1e-9;
        var corners = curve is BSplineCurve3D spline
            ? spline.Knots.Where(k => k > range.Minimum + hair && k < range.Maximum - hair && Way(k - hair) is var a && Way(k + hair) is var b && System.Math.Abs((a.X * b.Y) - (a.Y * b.X)) + System.Math.Max(0, -((a.X * b.X) + (a.Y * b.Y))) > 1e-5)
            : [];
        var stops = corners.Prepend(range.Minimum).Append(range.Maximum).ToList();
        // Each part a curve of its own, as at a corner the whole has only the way out of it.
        return stops.Zip(stops.Skip(1)).Select(s =>
        {
            var part = curve is BSplineCurve3D whole && (stops.Count > 2 || range.Minimum > whole.Range.Minimum + hair || range.Maximum < whole.Range.Maximum - hair) ? whole.Segmented(s.First, s.Second, hair) : curve;
            Vector3D Along(double u) => part.Derivative(u, 1) is var d && System.Math.Sqrt((d.X * d.X) + (d.Y * d.Y)) is var speed ? new Vector3D(d.X / speed, d.Y / speed, 0) : default;
            return new Strand(part, new Interval(s.First, s.Second), part.Evaluate(s.First), part.Evaluate(s.Second), Along(s.First), Along(s.Second), 0);
        });
    }

    // One strand's band, in pieces none of which lies on itself.
    private static void Along(Strand strand, double half, System.Collections.Generic.List<System.Collections.Generic.List<Covering.Side>> pieces,
        System.Collections.Generic.List<(Point3D Middle, double One, double Other)> pinches)
    {
        var (a, b) = (strand.Start, strand.End);
        if (strand.Curve is LineCurve3D)
        {
            pieces.Add(Bar(a, b, half));
        }
        else if (strand.Curve is CircleCurve3D c)
        {
            var (middle, radius, sweep) = (c.Circle.Frame.Origin, c.Radius, strand.Length / c.Radius);
            var (inner, outer) = (System.Math.Abs(radius - half), radius + half);
            if (sweep >= Turn - 1e-12)
            {
                // Tighter than half the width, the band covers its own middle.
                Wedge(pieces, middle, radius < half ? 0 : inner, outer, 0, Turn);
                return;
            }

            // Anticlockwise from its first end, or, drawn clockwise, from its last.
            var start = ((a.X - middle.X) * strand.Leaves.Y) - ((a.Y - middle.Y) * strand.Leaves.X) > 0 ? a : b;
            var from = System.Math.Atan2(start.Y - middle.Y, start.X - middle.X);
            Wedge(pieces, middle, radius < half ? 0 : inner, outer, from, sweep);
            if (radius < half && inner > Near)
            {
                // Tighter: the pen's inner end goes through the middle and out at the far side, over a smaller arc there.
                Wedge(pieces, middle, 0, inner, from + System.Math.PI, sweep);
                if (sweep < System.Math.PI - 1e-9)
                {
                    pinches.Add((middle, from + sweep + ((System.Math.PI - sweep) / 2), from - ((System.Math.PI - sweep) / 2)));
                }
            }
        }
        else
        {
            Splined(strand.Curve, strand.Range, half, pieces);
        }
    }

    // The places looked at along a curve: many in each of a spline's spans, as it may bend sharply in one and not in the next.
    private static System.Collections.Generic.List<double> Places(Curve3D curve, Interval range)
    {
        var knots = curve is BSplineCurve3D spline ? spline.Knots.ToList() : [];
        var stops = knots.Where(k => k > range.Minimum && k < range.Maximum).Prepend(range.Minimum).Append(range.Maximum).ToList();
        return [.. stops.Zip(stops.Skip(1)).SelectMany(s => Enumerable.Range(0, 48).Select(i => s.First + ((s.Second - s.First) * i / 48))), range.Maximum];
    }

    // The smallest radius a curve bends to, and where.
    private static (double Radius, Point3D At) Tightest(Curve3D curve, Interval range)
    {
        double Radius(double u)
        {
            var (one, two) = (curve.Derivative(u, 1), curve.Derivative(u, 2));
            var speed = System.Math.Sqrt((one.X * one.X) + (one.Y * one.Y));
            return speed * speed * speed / System.Math.Max(1e-300, System.Math.Abs((one.X * two.Y) - (one.Y * two.X)));
        }

        var at = Places(curve, range);
        var bends = at.Select(Radius).ToList();
        var least = bends.Min();
        var near = 1.5 * least;
        var place = at[bends.IndexOf(least)];
        // Between the places looked at it may bend tighter still: closer in about each that is tighter than those beside it, if near the tightest.
        foreach (var i in Enumerable.Range(0, at.Count).Where(i => bends[i] <= near && (i == 0 || bends[i] <= bends[i - 1]) && (i == at.Count - 1 || bends[i] <= bends[i + 1])))
        {
            var (low, high) = (at[System.Math.Max(0, i - 1)], at[System.Math.Min(at.Count - 1, i + 1)]);
            for (var n = 0; n < 40; n++)
            {
                var (p, q) = (low + ((high - low) / 3), high - ((high - low) / 3));
                (low, high) = Radius(p) < Radius(q) ? (low, q) : (p, high);
            }

            if (Radius((low + high) / 2) is var radius && radius < least)
            {
                (least, place) = (radius, (low + high) / 2);
            }
        }

        return (least, curve.Evaluate(place));
    }

    // The band of any other curve, in parts that each turn little more than a radian: as no bend is as tight as half the width, each point of
    // a part is then square across from one point of the curve alone.
    private static void Splined(Curve3D curve, Interval range, double half, System.Collections.Generic.List<System.Collections.Generic.List<Covering.Side>> pieces)
    {
        var at = Places(curve, range);
        var (begun, turned, least, greatest) = (at[0], 0.0, 0.0, 0.0);
        for (var i = 1; i < at.Count; i++)
        {
            var (d, e) = (curve.Derivative(at[i - 1], 1), curve.Derivative(at[i], 1));
            turned += System.Math.Atan2((d.X * e.Y) - (d.Y * e.X), (d.X * e.X) + (d.Y * e.Y));
            (least, greatest) = (System.Math.Min(least, turned), System.Math.Max(greatest, turned));
            if (i < at.Count - 1 && greatest - least < 1.2)
            {
                continue;
            }

            var strip = new Covering.Strip(curve, begun, at[i]);
            var (right, left) = (Covering.Beside(strip, -half, false), Covering.Beside(strip, half, true));
            pieces.Add([right, Covering.Line(right.End, left.Start), left, Covering.Line(left.End, right.Start)]);
            (begun, turned, least, greatest) = (at[i], 0, 0, 0);
        }
    }

    // What is half the width each side of a line.
    private static System.Collections.Generic.List<Covering.Side> Bar(Point3D a, Point3D b, double half)
    {
        var side = System.Math.Atan2(b.Y - a.Y, b.X - a.X) + (System.Math.PI / 2);
        return Round([Out(a, half, side), Out(a, -half, side), Out(b, -half, side), Out(b, half, side)]);
    }

    private static System.Collections.Generic.List<Covering.Side> Round(Point3D[] corners) => [.. corners.Select((p, i) => Covering.Line(p, corners[(i + 1) % corners.Length]))];

    // Part of a disc or of a ring, anticlockwise from an angle, in pieces of less than half a turn, so that each is what is within all its sides.
    private static void Wedge(System.Collections.Generic.List<System.Collections.Generic.List<Covering.Side>> pieces, Point3D middle, double inner, double outer, double from, double sweep)
    {
        var parts = (int)System.Math.Ceiling(sweep / 2.2);
        for (var i = 0; i < parts; i++)
        {
            var (a, b) = (from + (sweep * i / parts), i == parts - 1 ? from + sweep : from + (sweep * (i + 1) / parts));
            System.Collections.Generic.List<Covering.Side> piece =
            [
                Covering.Arc(middle, outer, a, b - a), Covering.Line(Out(middle, outer, b), Out(middle, inner, b)), Covering.Line(Out(middle, inner, a), Out(middle, outer, a)),
            ];
            if (inner > 0)
            {
                piece.Add(Covering.Arc(middle, inner, b, a - b));
            }

            pieces.Add(piece);
        }
    }

    // The widest band a bend of this radius takes, rounded down to so many figures that it still does; none where that is too fine
    // to be worth advising, or to be sure of.
    private static double Works(double radius)
    {
        var most = 2 * radius * 0.999;
        var place = System.Math.Pow(10, System.Math.Floor(System.Math.Log10(most)) - 3);
        return most >= 0.02 ? System.Math.Floor(most / place) * place : 0;
    }

    // Four figures, however small.
    private static string Fine(double x) => x >= 1 ? Figure(x) : /*<*/Values.InWords.Figure(x, /*>*/double.Parse(x.ToString("G4", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture)
        .ToString("0.##########", System.Globalization.CultureInfo.InvariantCulture)/*<*/)/*>*/;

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

    public static string Strays(double off, double order) => $"The curve is up to {Figure(off)} mm from a true superellipse of squareness {/*<*/Values.InWords.NoLength(/*>*/Figure(order)/*<*/)/*>*/}.";

    public const string StraysTry = "For corners as square as this, a Rounded rectangle is exact.";

    private static string Figure(double x) => /*<*/Values.InWords.Figure(x, /*>*/(System.Math.Round(x, 3) + 0.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 3)/*>*/;
    // </exported>
}
