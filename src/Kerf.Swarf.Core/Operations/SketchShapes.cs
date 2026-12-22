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
    /// Kerf's own trace folds over itself at a tight bend, and gives the fold as area drawn twice, without a word. So the band is
    /// made of pieces that can't fold, each with an area known beforehand and checked, and what Kerf joins them into is
    /// checked against the pieces, for too much and too little.
    /// </para>
    /// </summary>
    public static (Sketch Sketch, System.Collections.Generic.IReadOnlyList<(string Code, string Said, string Try)> Warnings) Band(
        Sketch sketch, Frame3D? frame, double width, bool roundCorners, bool roundEnds)
    {
        var (plane, home) = Laid(sketch, frame, "Line to shape");
        var edges = home.Edges().ToList();
        if (edges.Count == 0)
        {
            throw new Refused(NothingDrawn, "No lines or curves are drawn in the sketch, so there is nothing to give a width.", "Draw a line, an arc or a spline in it first.");
        }

        var half = width / 2;
        var warnings = new System.Collections.Generic.List<(string, string, string)>();
        // Each edge's own pieces, and those of the corners and ends between them.
        var along = new System.Collections.Generic.List<System.Collections.Generic.List<Face>>();
        var corners = new System.Collections.Generic.List<Face>();
        // The same, but with a whole disc for each part of one.
        var discs = new System.Collections.Generic.List<Face>();
        // Which run of edges each is in: edges that go on from one to the next smoothly, or as good as.
        var run = Enumerable.Range(0, edges.Count).ToArray();
        // Arcs tighter than half the width: where their middle is, and the two ways out of it that the arc's own piece leaves open.
        var pinches = new System.Collections.Generic.List<(Point3D Middle, double One, double Other)>();
        foreach (var edge in edges)
        {
            along.Add([.. Along(edge, half, pinches)]);
        }

        // Every point where curves end, and which way each leaves it, as an angle.
        var ends = new System.Collections.Generic.List<(Point3D At, System.Collections.Generic.List<double> Ways, System.Collections.Generic.List<int> Of)>();
        foreach (var (at, way, of) in edges.SelectMany((e, i) => new[] { (e.PositionAt(0), e.TangentAt(0), i), (e.PositionAt(1), e.TangentAt(1) * -1, i) }))
        {
            var i = ends.FindIndex(e => Apart(e.At, at) <= Near);
            if (i < 0)
            {
                ends.Add((at, [], []));
                i = ends.Count - 1;
            }

            ends[i].Ways.Add(System.Math.Atan2(way.Y, way.X));
            ends[i].Of.Add(of);
        }

        foreach (var (at, ways, of) in ends)
        {
            // The widest gap between one way out and the next, anticlockwise: past half a turn, that is the corner's outside.
            var round = ways.Order().ToList();
            var (first, gap) = Enumerable.Range(0, round.Count)
                .Select(i => (round[i], i + 1 < round.Count ? round[i + 1] - round[i] : round[0] + Turn - round[i])).MaxBy(g => g.Item2);
            // What is open there, between the square end of one band and that of the next.
            var (from, open) = (first + (System.Math.PI / 2), gap - System.Math.PI);
            var slight = half * open * open / 8 <= AsRound;
            if (ways.Count == 2 && slight)
            {
                var (one, other) = (run[of[0]], run[of[1]]);
                run = [.. run.Select(n => n == other ? one : n)];
            }

            if (ways.Count == 1)
            {
                if (roundEnds)
                {
                    corners.Add(Pie(at, half, from, System.Math.PI));
                    discs.Add(Ring(at, half, 0));
                }
            }
            else if (open * half <= Near)
            {
                // Straight on, or curves on every side: no outside to fill.
            }
            else if (roundCorners && !slight)
            {
                corners.Add(Pie(at, half, from, open));
                discs.Add(Ring(at, half, 0));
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

                var corner = Filled(Straight([at, Out(at, half, from), Out(at, reach, from + (open / 2)), Out(at, half, from + open)]));
                if (ways.Count == 2 && slight)
                {
                    along[of[0]].Add(corner);
                }
                else
                {
                    corners.Add(corner);
                    discs.Add(corner);
                }
            }
        }

        // Each run first, which Kerf can trace as one curve though its pieces meet too nearly in line for it to join; then the runs.
        var runs = run.Distinct().Select(n => Enumerable.Range(0, edges.Count).Where(i => run[i] == n).ToList())
            .Select(those => Joined([.. those.SelectMany(i => along[i])], [], [], [], [.. those.SelectMany(i => along[i])], [.. those.Select(i => edges[i])], half)).ToList();
        var pieces = along.SelectMany(p => p).Concat(corners).ToList();
        var (made, warned) = Joined([.. runs.SelectMany(m => m.Sketch.Faces())], corners, discs, [.. runs.SelectMany(m => m.Warned)], pieces, edges, half);
        Warned.KeepOnce(warned);
        foreach (var (middle, one, other) in pinches)
        {
            var step = half * 1e-3;
            if (!pieces.Any(f => f.IsInside(Out(middle, step, one), Near / 10)) && !pieces.Any(f => f.IsInside(Out(middle, step, other), Near / 10)))
            {
                warnings.Add((Pinched, $"The band narrows to a point at {Place(middle)}: an arc there bends tighter than half the width, and is cut square at both its ends.",
                    "Choose Round ends, make the width smaller, or carry the arc on with a line."));
            }
        }

        return (Placement.FromFrame(plane) * made, warnings);
    }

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

    // A corner that turns so little that its round and its sharp outside are nearer to each other than this, in millimetres, is
    // made sharp, and the curves it joins are one run.
    private const double AsRound = 1e-5;

    private static Point3D Out(Point3D from, double far, double way) => new(from.X + (far * System.Math.Cos(way)), from.Y + (far * System.Math.Sin(way)), 0);

    private static string Place(Point3D p) => $"({Figure(p.X)}, {Figure(p.Y)}) mm";

    // One curve's band, in pieces none of which lies on itself.
    private static System.Collections.Generic.IEnumerable<Face> Along(Edge edge, double half, System.Collections.Generic.List<(Point3D Middle, double One, double Other)> pinches)
    {
        if (!edge.TryGetCurve(out var curve, out var range))
        {
            throw new Refused(MadeWrong, "Kerf has no curve for one of the sketch's edges, so its band can't be made.", "Draw it again.");
        }

        while (curve is TrimmedCurve3D trimmed)
        {
            curve = trimmed.BasisCurve;
        }

        var (a, b, length) = (edge.PositionAt(0), edge.PositionAt(1), edge.Length);
        if (curve is LineCurve3D)
        {
            var side = System.Math.Atan2(b.Y - a.Y, b.X - a.X) + (System.Math.PI / 2);
            return [Known(Filled(Straight([Out(a, half, side), Out(a, -half, side), Out(b, -half, side), Out(b, half, side)])), 2 * half * length, a)];
        }

        if (curve is CircleCurve3D c)
        {
            var (middle, radius, sweep) = (c.Circle.Frame.Origin, c.Radius, length / c.Radius);
            var (inner, outer) = (System.Math.Abs(radius - half), radius + half);
            var folded = radius < half;
            if (sweep >= Turn - 1e-9)
            {
                // Tighter than half the width, the band covers its own middle.
                return [Known(Ring(middle, outer, folded || inner <= Near ? 0 : inner), System.Math.PI * ((outer * outer) - (folded ? 0 : inner * inner)), middle)];
            }

            // Anticlockwise from its first end, or, drawn clockwise, from its last.
            var (out0, way) = (new Vector3D(a.X - middle.X, a.Y - middle.Y, 0), edge.TangentAt(0));
            var start = (out0.X * way.Y) - (out0.Y * way.X) > 0 ? a : b;
            var from = System.Math.Atan2(start.Y - middle.Y, start.X - middle.X);
            if (!folded && inner > Near)
            {
                return
                [
                    Known(Filled([Arc(middle, outer, from, sweep), Line(Out(middle, outer, from + sweep), Out(middle, inner, from + sweep)),
                                  Arc(middle, inner, from, sweep), Line(Out(middle, inner, from), Out(middle, outer, from))]), 2 * half * length, a),
                ];
            }

            // Tighter: the pen's inner end goes through the middle and out at the far side, over a smaller arc there.
            if (inner > Near && sweep < System.Math.PI - 1e-9)
            {
                pinches.Add((middle, from + sweep + ((System.Math.PI - sweep) / 2), from - ((System.Math.PI - sweep) / 2)));
            }

            var near = Pie(middle, outer, from, sweep);
            return inner > Near ? [near, Pie(middle, inner, from + System.Math.PI, sweep)] : [near];
        }

        return Splined(curve, range, half);
    }

    // The band of any other curve, by Kerf's trace, in parts that each turn less than a right angle: where no bend is as tight
    // as half the width, no part's band can then lie on itself.
    private static System.Collections.Generic.List<Face> Splined(Curve3D curve, Interval range, double half)
    {
        double Radius(double u)
        {
            var (one, two) = (curve.Derivative(u, 1), curve.Derivative(u, 2));
            var speed = System.Math.Sqrt((one.X * one.X) + (one.Y * one.Y));
            return speed * speed * speed / System.Math.Max(1e-300, System.Math.Abs((one.X * two.Y) - (one.Y * two.X)));
        }

        // Many places in each of a spline's spans, as it may bend sharply in one and not in the next.
        var knots = curve is BSplineCurve3D spline ? spline.Knots.ToList() : [];
        var stops = knots.Where(k => k > range.Minimum && k < range.Maximum).Prepend(range.Minimum).Append(range.Maximum).ToList();
        var at = stops.Zip(stops.Skip(1)).SelectMany(s => Enumerable.Range(0, 48).Select(i => s.First + ((s.Second - s.First) * i / 48))).Append(range.Maximum).ToList();
        var tightest = Enumerable.Range(0, at.Count).MinBy(i => Radius(at[i]));
        var (low, high) = (at[System.Math.Max(0, tightest - 1)], at[System.Math.Min(at.Count - 1, tightest + 1)]);
        for (var i = 0; i < 40; i++)
        {
            var (p, q) = (low + ((high - low) / 3), high - ((high - low) / 3));
            (low, high) = Radius(p) < Radius(q) ? (low, q) : (p, high);
        }

        var place = new[] { at[tightest], (low + high) / 2 }.MinBy(Radius);
        var radius = Radius(place);
        if (radius <= half * (1 + 1e-6))
        {
            // The widest that works, rounded down so that it does.
            var most = System.Math.Floor(2 * radius * 0.999 * 1000) / 1000;
            throw new Refused(TooTight, $"A curve bends to a radius of {Figure(radius)} mm near {Place(curve.Evaluate(place))}, tighter than half the width, and a band there would fold over itself.",
                (most > 0 ? $"Make the width {Figure(most)} mm or less, or " : "") + "draw that bend with arcs and lines, which may be as tight as you like.");
        }

        var made = new System.Collections.Generic.List<Face>();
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

            var part = Warned.Value(global::Kerf.Construction.ShapeFactory.FromCurve(curve, new Interval(begun, at[i])));
            var faces = Warned.Value(Kerf.Modeling.Operations.Trace((IShape)part, 2 * half)).Faces().ToList();
            if (faces.Count != 1)
            {
                throw Left(curve.Evaluate(begun));
            }

            made.Add(Known(faces[0], 2 * half * part.Length, curve.Evaluate(begun), 2e-4 * part.Length));
            (begun, turned, least, greatest) = (at[i], 0, 0, 0);
        }

        return made;
    }

    // A piece with the area it must have. A spline's sides are Kerf's approximations, each off by up to about a ten thousandth of a
    // millimetre however narrow the band, so theirs is allowed that along its length besides.
    private static Face Known(Face face, double area, Point3D near, double sides = 0) =>
        System.Math.Abs(face.Area - area) <= (1e-4 * area) + sides ? face : throw Left(near);

    private static Refused Left(Point3D near) => new(MadeWrong, $"Kerf couldn't make the band right near {Place(near)}, so it isn't shown.",
        "Try a slightly different width, or give the lines there a Line to shape of their own; and please report it, with the file.");

    private static Edge Line(Point3D a, Point3D b) => Warned.Value(global::Kerf.Construction.ShapeFactory.Line(a, b));

    private static Edge Arc(Point3D middle, double radius, double from, double sweep) => Warned.Value(global::Kerf.Construction.ShapeFactory.Arc(
        new Circle3D(Frame3D.At(new Point3D(middle.X, middle.Y, 0), new Vector3D(1, 0, 0), new Vector3D(0, 0, 1)), radius), Angle.FromRadians(from), Angle.FromRadians(from + sweep)));

    private static Edge[] Straight(Point3D[] corners) => [.. corners.Select((p, i) => Line(p, corners[(i + 1) % corners.Length]))];

    // The face some edges go round, facing up.
    private static Face Filled(Edge[] edges) => Upward(Warned.Value(global::Kerf.Construction.ShapeFactory.FromWire(
        Warned.Value(global::Kerf.Construction.ShapeFactory.FromEdgesInAnyOrder(edges)), planarOnly: true, fix: true)));

    private static Face Upward(Face face) => face.NormalAt().Z < 0 ? face.Reversed() : face;

    // Part of a disc, anticlockwise from an angle.
    private static Face Pie(Point3D middle, double radius, double from, double sweep)
    {
        var centre = new Point3D(middle.X, middle.Y, 0);
        return Known(Filled([Arc(middle, radius, from, sweep), Line(Out(centre, radius, from + sweep), centre), Line(centre, Out(centre, radius, from))]), radius * radius * sweep / 2, centre);
    }

    // A disc, with a round hole in its middle or none.
    private static Face Ring(Point3D middle, double outer, double inner)
    {
        Wire Round(double radius) => Warned.Value(global::Kerf.Construction.ShapeFactory.FromEdgesInAnyOrder(new[]
        {
            Warned.Value(global::Kerf.Construction.ShapeFactory.Circle(new Circle3D(Frame3D.At(new Point3D(middle.X, middle.Y, 0), new Vector3D(1, 0, 0), new Vector3D(0, 0, 1)), radius))),
        }));
        return Upward(Warned.Value(global::Kerf.Construction.ShapeFactory.FromWires(Round(outer), inner > 0 ? new[] { Round(inner) } : System.Array.Empty<Wire>(), planarOnly: true, fix: true)));
    }

    // Bands joined with the corners between them into one sketch, by the first of a few ways whose result is right and which Kerf
    // doesn't warn of: all at once; Kerf's own trace of the lines together, which has no joins to make between one spline and
    // the next; one after another; and with whole discs at round corners and ends, which cross the bands where parts of discs
    // only meet them, and Kerf now and then leaves what meets unjoined. Failing that, one that is right, with what Kerf warned
    // of; refused where none is. What is right is told by the pieces it is all made of; what Kerf warned of the bands (before)
    // is a warning of what is joined from them.
    private static (Sketch Sketch, System.Collections.Generic.List<global::Kerf.Diagnostic> Warned) Joined(
        System.Collections.Generic.List<Face> bands, System.Collections.Generic.List<Face> corners, System.Collections.Generic.List<Face> discs,
        System.Collections.Generic.List<global::Kerf.Diagnostic> before, System.Collections.Generic.List<Face> pieces, System.Collections.Generic.List<Edge> edges, double half)
    {
        var first = new Sketch(bands.Take(1).Select(f => (Shape)f));
        if (bands.Count + corners.Count == 1)
        {
            return (first, before);
        }

        global::Kerf.Result<Sketch> AtOnce(System.Collections.Generic.IEnumerable<Face> with) => first.Add(bands.Skip(1).Concat(with).Select(f => (IShape)f));
        global::Kerf.Result<Sketch> InTurn(System.Collections.Generic.IEnumerable<Face> with) => bands.Skip(1).Concat(with).Aggregate(
            (global::Kerf.Result<Sketch>)first, (made, part) => made.TryGetValue(out var so) ? so.Add(new Sketch(new[] { (Shape)part })) : made);
        var boxes = pieces.Select(f => Boxes.Of((Shape)f).Box).ToList();
        var ways = new System.Collections.Generic.List<(System.Func<global::Kerf.Result<Sketch>> Make, bool OfBands)>
        {
            (() => AtOnce(corners), true), (() => Kerf.Modeling.Operations.Trace(edges.Select(e => (IShape)e), 2 * half), false), (() => InTurn(corners), true),
        };
        if (discs.Count > 0)
        {
            ways.Add((() => AtOnce(discs), true));
            ways.Add((() => InTurn(discs), true));
        }

        (Sketch Sketch, System.Collections.Generic.List<global::Kerf.Diagnostic> Warned)? doubted = null;
        var wrong = pieces[0].Center();
        foreach (var (make, ofBands) in ways)
        {
            var made = Warned.Trying(make);
            if (!made.TryGetValue(out var sketch))
            {
                continue;
            }

            if (Wrong(sketch, pieces, boxes, half) is { } at)
            {
                wrong = at;
                continue;
            }

            // What the last step warned of, what the sketch carries of the steps before it, and what was said of the bands.
            var warned = made.Diagnostics.Concat(sketch.Warnings).Concat(ofBands ? before : [])
                .Where(d => d.Severity == global::Kerf.Severity.Warning).Distinct().ToList();
            if (warned.Count == 0)
            {
                return (sketch, warned);
            }

            doubted ??= (sketch, warned);
        }

        return doubted ?? throw Left(wrong);
    }

    // Where what was made of some pieces isn't them joined, or null. A hair to each side of every piece's own edges: where a
    // piece is, exactly one face must be, and where none is, none. And of every edge made: one side of it must be outside, or
    // two faces only lie against each other there, and aren't joined.
    private static Point3D? Wrong(Sketch made, System.Collections.Generic.List<Face> pieces, System.Collections.Generic.List<BoundingBox> boxes, double half)
    {
        var faces = made.Faces().ToList();
        // How far to each side: well past what Kerf's approximation of a spline's side may be off, but little beside the width.
        var hair = System.Math.Min(half / 50, System.Math.Max(half / 1000, 2e-3));
        var bounds = faces.Select(f => Boxes.Of((Shape)f).Box).ToList();
        static bool Holds(BoundingBox box, Point3D p) => p.X >= box.Minimum.X - Near && p.X <= box.Maximum.X + Near && p.Y >= box.Minimum.Y - Near && p.Y <= box.Maximum.Y + Near;
        int In(System.Collections.Generic.List<Face> of, System.Collections.Generic.List<BoundingBox> within, Point3D p) =>
            Enumerable.Range(0, of.Count).Count(i => Holds(within[i], p) && of[i].IsInside(p, Near / 10));
        // Tried again a little further off, as a point may fall on another piece's edge, or where Kerf can't tell.
        static bool Somewhere(double[] fars, System.Func<double, bool> right) => fars.Any(far =>
        {
            try
            {
                return right(far);
            }
            catch (ModelingException e) when (e.Error.Code == global::Kerf.Measurement.MeasurementDiagnostics.ClassificationUnknown)
            {
                return false;
            }
        });
        static Point3D Beside(Edge edge, double at, double off)
        {
            var (p, t) = (edge.PositionAt(at), edge.TangentAt(at));
            return new Point3D(p.X - (t.Y * off), p.Y + (t.X * off), 0);
        }

        foreach (var edge in pieces.SelectMany(f => f.Edges()))
        {
            foreach (var at in new[] { 0.021, 0.27, 0.58, 0.973 })
            {
                foreach (var side in new[] { -hair, hair })
                {
                    if (!Somewhere([1, 1.7, 2.9], far => Beside(edge, at, side * far) is var p && In(faces, bounds, p) == System.Math.Min(1, In(pieces, boxes, p))))
                    {
                        return edge.PositionAt(at);
                    }
                }
            }
        }

        foreach (var edge in made.Edges())
        {
            // Nearer and nearer, as beside a cusp or a very short edge the other side of the outline is close by.
            if (!Somewhere([1, 0.3, 0.1, 0.03, 0.01], far => In(faces, bounds, Beside(edge, 0.47, hair * far)) + In(faces, bounds, Beside(edge, 0.47, -hair * far)) == 1))
            {
                return edge.PositionAt(0.47);
            }
        }

        return null;
    }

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
