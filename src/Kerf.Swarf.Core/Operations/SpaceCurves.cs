using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using static Kerf.Modeling.Operations;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of points and curves in space as one piece of code, which the nodes run and the C# export writes into the
/// class it exports (C9: it runs without Swarf), so the graph and the code can't disagree: what a node refuses, the code
/// throws, with the same code and words (<see cref="Refused"/>). Between the markers only Kerf, System and LINQ are used,
/// and every type is written as the exported file's usings find it.
/// <para>
/// What a point is measured along, and what a curve node gives, is a <see cref="Course"/>: one connected run of edges, with
/// a start and a way, both of which Swarf states. A curve that was made (a helix, a polyline) or drawn (a sketch's open
/// curves) runs as it was made. Edges picked on a solid have no way of their own: the solid's history gave each one, and an
/// edit may give it another. So their course is told from where they lie, by D10's rule for axes: it runs up, else towards
/// +X, else +Y.
/// </para>
/// </summary>
public static class SpaceCurves
{
    // <exported>
    // How near two ends must be to join, in millimetres, as a pattern's path takes them: far below anything a maker draws,
    // far above rounding. Two points nearer than this are one place, too near to run a curve between.
    private const double Join = 1e-4;

    // How far from level a run's ends may be and still be level, and how near two places to be a tie: what a Boolean may
    // leave between two ends that are drawn level, so its rounding never decides which way an edge runs.
    private const double Level = 1e-6;

    // A curve nearer a face than this, either side of the middle of the run where it is within a micron of it, lies in the
    // face; a tangent of a round one, however large, has left it by more than twice this there (by the square of the way
    // along: a quarter of a micron). Length can't tell the two apart: a tangent of a 5 m cylinder runs 0.2 mm in the micron.
    private const double Lying = 1e-7;

    // A figure as a maker reads it: up to four places, no trailing zeros, the invariant culture; never "-0".
    private static string F(double x)
    {
        var r = System.Math.Round(x, 4);
        return /*<*/Values.InWords.Figure(x, /*>*/(r == 0 ? 0 : r).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 4)/*>*/;
    }

    // Two figures told apart: to four places, or to as many more as it takes for them not to read the same.
    private static (string A, string B) Apart(double a, double b)
    {
        for (var places = 4; places < 12; places++)
        {
            var form = "0." + new string('#', places);
            var (x, y) = (a.ToString(form, System.Globalization.CultureInfo.InvariantCulture), b.ToString(form, System.Globalization.CultureInfo.InvariantCulture));
            if (x != y)
            {
                return (/*<*/Values.InWords.Figure(a, /*>*/x/*<*/, places)/*>*/, /*<*/Values.InWords.Figure(b, /*>*/y/*<*/, places)/*>*/);
            }
        }

        return (F(a), F(b));
    }

    private static string P(Point3D p) => $"({F(p.X)}, {F(p.Y)}, {F(p.Z)}) mm";

    /// <summary>One edge of a course, and whether the course runs along it against the edge's own way.</summary>
    public sealed class Stretch(Edge edge, bool backwards)
    {
        public Edge Edge { get; } = edge;

        public bool Backwards { get; } = backwards;

        public double Length { get; } = edge.Length;

        public Point3D Start { get; } = backwards ? edge.EndPoint() : edge.StartPoint();

        public Point3D End { get; } = backwards ? edge.StartPoint() : edge.EndPoint();

        /// <summary>Whether the course runs from the curve's last parameter to its first: against the edge's way, or along
        /// an edge that is itself its curve reversed, but not both.</summary>
        public bool Down { get; } = backwards != (edge.Orientation == Orientation.Reversed);

        public Stretch Turned() => new(Edge, !Backwards);

        /// <summary>The point a distance along it from its start, by length.</summary>
        public Point3D At(double s)
        {
            var part = Length <= 0 ? 0 : System.Math.Clamp(s / Length, 0, 1);
            return Warned.Kept(ReferencePoints.Along(Edge, Backwards ? 1 - part : part)).Value;
        }

        /// <summary>How far along it, from its start, a parameter of its curve is.</summary>
        public double DistanceTo(double parameter)
        {
            var curve = Edge.AsCurve();
            return curve.LengthBetween(Down ? curve.Range.Maximum : curve.Range.Minimum, parameter);
        }

        /// <summary>The edge itself, running the course's way.</summary>
        public Edge Run => Backwards ? Edge.Reversed() : Edge;

        /// <summary>The piece of it between two distances along it, running the course's way.</summary>
        public Edge Piece(double from, double to) => Run.Trim(from / Length, to / Length); // Trim's positions are parts of the length
    }

    /// <summary>One connected run of edges, in order, each starting where the one before ends: where it starts, which way it
    /// goes and whether it closes are all settled.</summary>
    public sealed class Course(System.Collections.Generic.IReadOnlyList<Stretch> stretches, bool closed, double offset = 0, bool made = false)
    {
        public System.Collections.Generic.IReadOnlyList<Stretch> Stretches { get; } = stretches;

        public bool Closed { get; } = closed;

        /// <summary>Whether its start and way were given, by how it was made or drawn; else Swarf's rule chose them.</summary>
        public bool Made { get; } = made;

        /// <summary>Where a closed course starts, as a distance along its stretches: its start may be part-way along an edge
        /// (a circle has no end to start at).</summary>
        public double Offset { get; } = offset;

        public double Length { get; } = stretches.Sum(s => s.Length);

        /// <summary>The point a distance along it from its start.</summary>
        public Point3D At(double s)
        {
            var left = Offset + s;
            if (Closed && left > Length)
            {
                left -= Length;
            }

            foreach (var stretch in Stretches)
            {
                if (left <= stretch.Length)
                {
                    return stretch.At(left);
                }

                left -= stretch.Length;
            }

            return Stretches[^1].End;
        }

        /// <summary>How far along it, from its start, a place on one of its stretches is, given how far along that one.</summary>
        public double DistanceTo(int stretch, double along)
        {
            var at = Stretches.Take(stretch).Sum(s => s.Length) + along - Offset;
            if (Closed)
            {
                at = at < -Level ? at + Length : at;
                at = at > Length - Level ? 0 : at; // its end is its start
            }

            return System.Math.Clamp(at, 0, Length);
        }

        /// <summary>Its stretches from the one its start is on, and how far along that one it starts: 0 but for a closed one that
        /// starts part-way along an edge.</summary>
        public (System.Collections.Generic.IReadOnlyList<Stretch> Run, double Into) FromStart()
        {
            var (start, into) = (0, Offset);
            while (start < Stretches.Count - 1 && into >= Stretches[start].Length - Level)
            {
                into -= Stretches[start].Length;
                start++;
            }

            into = into < Level || into > Stretches[start].Length - Level ? 0 : into;
            return ([.. Enumerable.Range(0, Stretches.Count).Select(k => Stretches[(start + k) % Stretches.Count])], into);
        }
    }

    /// <summary>
    /// The one course of what was given: a curve's segments or a sketch's open curves, from where the first was made or
    /// drawn from; the boundary of a sketch of one closed shape; or edges picked on a solid. Anything that isn't one
    /// connected run, or that branches, is refused, saying where. <paramref name="reverse"/> runs it the other way: an open
    /// one from its other end, a closed one from the same start.
    /// </summary>
    public static Course CourseOf(object given, bool reverse = false)
    {
        // A selection carried with the shape it is of (a function's input, a list's item).
        if (given is System.ValueTuple<ModelShape, ShapeList<Edge>> carried)
        {
            given = carried.Item2;
        }

        System.Collections.Generic.List<Edge> edges;
        var (made, what) = (true, "curves");
        if (given is Sketch sketch)
        {
            var faces = sketch.Faces();
            var bounding = faces.SelectMany(f => f.Edges()).ToList();
            edges = [.. sketch.Edges().Where(e => !bounding.Any(b => b.IsSame(e)))];
            if (edges.Count == 0)
            {
                if (faces.Count != 1 || faces[0].InnerWires().Count > 0)
                {
                    throw new Refused("swarf.not-one-curve", faces.Count == 0
                            ? "The sketch has no curves in it to run along."
                            : $"The sketch has {(faces.Count == 1 ? "a shape with a hole in it" : $"{faces.Count} shapes")} and no open curves, so it isn't one curve.",
                        "Draw one curve in a sketch of its own: lines, arcs and splines joined end to end, open or closed into one shape.");
                }

                // A closed shape has no start its drawing gives: the solver may have put its curves in any order.
                (edges, made) = ([.. faces[0].Edges()], false);
            }
        }
        else if (given is System.Collections.Generic.IEnumerable<Edge> picked)
        {
            (edges, made, what) = ([.. picked], false, "edges");
        }
        else if (given is System.Collections.Generic.IEnumerable<Curve> curves)
        {
            edges = [.. curves.SelectMany(c => c.Edges())];
            // A curve that was made runs in the order it was made, wherever it passes: one that crosses itself at a corner has
            // no branch there, as which way it goes on is known.
            if (InOrder(edges) is { } known)
            {
                return reverse ? new Course([.. Enumerable.Reverse(known.Stretches).Select(s => s.Turned())], known.Closed, made: true) : known;
            }
        }
        else
        {
            throw new Refused("swarf.not-one-curve", "What was given isn't a curve, a sketch or edges.", "Give a curve, a sketch's curves, or edges picked on a solid.");
        }

        return Joined(edges, made, what, reverse);
    }

    // Edges that already run on, each from the end of the one before, as a made curve's do; null where they don't.
    private static Course? InOrder(System.Collections.Generic.IReadOnlyList<Edge> given)
    {
        var edges = given.Where(e => e.Length > 1e-7).ToList();
        for (var k = 1; k < edges.Count; k++)
        {
            if (edges[k - 1].EndPoint().DistanceTo(edges[k].StartPoint()) >= Join)
            {
                return null;
            }
        }

        return edges.Count == 0 ? null : new Course([.. edges.Select(e => new Stretch(e, false))], edges[^1].EndPoint().DistanceTo(edges[0].StartPoint()) < Join, made: true);
    }

    // The edges as one course.
    private static Course Joined(System.Collections.Generic.IReadOnlyList<Edge> given, bool made, string what, bool reverse)
    {
        // An edge picked twice is one edge; one with no length (a sphere's pole) adds nothing to run along.
        var edges = new System.Collections.Generic.List<Edge>();
        foreach (var edge in given)
        {
            if (edge.Length > 1e-7 && !edges.Any(e => e.IsSame(edge)))
            {
                edges.Add(edge);
            }
        }

        if (edges.Count == 0)
        {
            throw new Refused("swarf.not-one-curve", $"There are no {what} to run along.", what == "edges" ? "Pick an edge, or several that join end to end." : "Give a curve with some length.");
        }

        const string joining = "Give ones that join end to end, each meeting only the next, with no gaps and no branches.";
        var ends = edges.SelectMany(e => new[] { e.StartPoint(), e.EndPoint() }).ToList();
        int Meeting(Point3D p) => ends.Count(e => e.DistanceTo(p) < Join);
        foreach (var end in ends)
        {
            if (Meeting(end) > 2)
            {
                throw new Refused("swarf.not-one-curve", $"The {what} branch at {P(end)}: three or more ends meet there, so they aren't one curve.", joining);
            }
        }

        var (run, closed) = Walked(edges, Meeting);
        if (run.Count < edges.Count)
        {
            throw new Refused("swarf.not-one-curve", Apart(edges, run, Meeting, what), joining);
        }

        if (closed && run.Count == 2 && run[0].At(run[0].Length / 2).DistanceTo(run[1].At(run[1].Length / 2)) < Join)
        {
            throw new Refused("swarf.not-one-curve", $"The two {what} lie on one another, from {P(run[0].Start)} to {P(run[0].End)}, so they aren't one curve.", "Give one of them.");
        }

        System.Collections.Generic.List<Stretch> Turned() => [.. Enumerable.Reverse(run).Select(s => s.Turned())];
        if (made)
        {
            // From where the first curve was made or drawn from; where that is a join, not an end, from its other end if that
            // is one (as a pattern's path starts), else the way the first curve runs.
            var first = run.First(s => s.Edge.IsSame(edges[0]));
            var against = !closed && Meeting(edges[0].StartPoint()) > 1 && Meeting(edges[0].EndPoint()) == 1;
            run = first.Backwards == against ? run : Turned();
            return new Course(reverse ? Turned() : run, closed, made: true);
        }

        if (!closed)
        {
            // Picked: the end D10's rule for axes starts from, whatever order they were picked in or made in.
            var (a, b) = (run[0].Start, run[^1].End);
            run = Up(b.X - a.X, b.Y - a.Y, b.Z - a.Z, Level) != reverse ? run : Turned();
            return new Course(run, false);
        }

        // Closed: anticlockwise about its own normal, pointed by the same rule, from its point furthest along +X (then +Y,
        // then +Z), wherever its edges happen to join.
        var (nx, ny, nz) = Around(run);
        var size = System.Math.Sqrt(nx * nx + ny * ny + nz * nz);
        var length = run.Sum(s => s.Length);
        if (size < 1e-9 * length * length)
        {
            throw new Refused("swarf.not-one-curve", $"The {what} close into a loop that faces no one way, so which way round it runs can't be told.",
                "Give part of the loop: edges that join end to end and don't close.");
        }

        run = Up(nx / size, ny / size, nz / size, Level) != reverse ? run : Turned();
        return new Course(run, true, Furthest(run));
    }

    // Whether a way points up, else towards +X, else +Y: D10's rule for an axis from geometry.
    private static bool Up(double x, double y, double z, double hair) =>
        System.Math.Abs(z) > hair ? z > 0 : System.Math.Abs(x) > hair ? x > 0 : y >= 0;

    // As many of the edges as run on, end to end, from a free end (from the first edge's start where every end is met), and
    // whether they come back to where they started.
    private static (System.Collections.Generic.List<Stretch> Run, bool Closed) Walked(System.Collections.Generic.IReadOnlyList<Edge> edges, System.Func<Point3D, int> meeting)
    {
        bool Free(Point3D p) => meeting(p) == 1;
        var left = edges.ToList();
        var from = left.FindIndex(e => Free(e.StartPoint()) || Free(e.EndPoint()));
        var closed = from < 0;
        var first = closed ? new Stretch(left[0], false) : new Stretch(left[from], !Free(left[from].StartPoint()));
        left.RemoveAt(closed ? 0 : from);
        var run = new System.Collections.Generic.List<Stretch> { first };
        while (!closed || run.Count == 1 || run[^1].End.DistanceTo(first.Start) >= Join)
        {
            var at = run[^1].End;
            var next = left.FindIndex(e => e.StartPoint().DistanceTo(at) < Join || e.EndPoint().DistanceTo(at) < Join);
            if (next < 0)
            {
                break;
            }

            run.Add(new Stretch(left[next], left[next].StartPoint().DistanceTo(at) >= Join));
            left.RemoveAt(next);
        }

        return (run, closed);
    }

    // Edges that make several pieces: how many, and where the first piece's nearest gap is.
    private static string Apart(System.Collections.Generic.IReadOnlyList<Edge> edges, System.Collections.Generic.List<Stretch> run, System.Func<Point3D, int> meeting, string what)
    {
        var others = edges.Where(e => !run.Any(s => s.Edge.IsSame(e))).ToList();
        var (pieces, rest) = (1, others);
        while (rest.Count > 0)
        {
            var piece = Walked(rest, meeting).Run;
            rest = [.. rest.Where(e => !piece.Any(s => s.Edge.IsSame(e)))];
            pieces++;
        }

        var (from, to) = (new[] { run[0].Start, run[^1].End }, others.SelectMany(e => new[] { e.StartPoint(), e.EndPoint() }).ToList());
        var (a, b) = from.SelectMany(p => to.Select(q => (P: p, Q: q))).MinBy(g => g.P.DistanceTo(g.Q));
        return $"The {what} make {pieces} separate pieces, not one curve: the nearest ends of the first and another are {F(a.DistanceTo(b))} mm apart, at {P(a)} and {P(b)}.";
    }

    // Points along a closed run, enough to tell which way it faces: a straight stretch by its start, any other by 64.
    private static (double X, double Y, double Z) Around(System.Collections.Generic.List<Stretch> run)
    {
        var points = new System.Collections.Generic.List<Point3D>();
        foreach (var stretch in run)
        {
            points.Add(stretch.Start);
            if (stretch.Edge.GeometryKind != GeometryKind.Line)
            {
                points.AddRange(Enumerable.Range(1, 63).Select(k => stretch.At(stretch.Length * k / 64)));
            }
        }

        // Newell's sum, measured from the first point, so a loop far from the origin loses no figures.
        var o = points[0];
        double nx = 0, ny = 0, nz = 0;
        for (var k = 0; k < points.Count; k++)
        {
            var (p, q) = (points[k], points[(k + 1) % points.Count]);
            nx += (p.Y - q.Y) * (p.Z + q.Z - 2 * o.Z);
            ny += (p.Z - q.Z) * (p.X + q.X - 2 * o.X);
            nz += (p.X - q.X) * (p.Y + q.Y - 2 * o.Y);
        }

        return (nx, ny, nz);
    }

    // How far along a closed run its point furthest along +X is (then +Y, then +Z, of those as far): one of its stretches'
    // starts, or where a curved one turns back.
    private static double Furthest(System.Collections.Generic.List<Stretch> run)
    {
        var found = new System.Collections.Generic.List<(Point3D At, int Stretch, double? Parameter)>();
        for (var k = 0; k < run.Count; k++)
        {
            found.Add((run[k].Start, k, null));
            if (run[k].Edge.GeometryKind == GeometryKind.Line)
            {
                continue;
            }

            var curve = run[k].Edge.AsCurve();
            var (from, to) = (curve.Range.Minimum, curve.Range.Maximum);
            foreach (var along in new System.Func<double, double>[] { u => curve.Derivative(u, 1).X, u => curve.Derivative(u, 1).Y, u => curve.Derivative(u, 1).Z })
            {
                const int steps = 64;
                var ways = Enumerable.Range(0, steps + 1).Select(i => along(from + (to - from) * i / steps)).ToArray();
                for (var i = 0; i < steps; i++)
                {
                    if (ways[i] > 0 && ways[i + 1] <= 0)
                    {
                        var (lo, hi) = (from + (to - from) * i / steps, from + (to - from) * (i + 1) / steps);
                        for (var n = 0; n < 60; n++)
                        {
                            var mid = (lo + hi) / 2;
                            (lo, hi) = along(mid) > 0 ? (mid, hi) : (lo, mid);
                        }

                        found.Add((curve.Evaluate(lo), k, lo));
                    }
                }
            }
        }

        foreach (var along in new System.Func<Point3D, double>[] { p => p.X, p => p.Y, p => p.Z })
        {
            var most = found.Max(f => along(f.At));
            found = [.. found.Where(f => along(f.At) >= most - Level)];
        }

        var best = found[0];
        var before = run.Take(best.Stretch).Sum(s => s.Length);
        var on = best.Parameter is { } u ? run[best.Stretch].DistanceTo(u) : 0;
        return on < Level || on > run[best.Stretch].Length - Level ? before + (on < Level ? 0 : run[best.Stretch].Length) : before + on;
    }

    // ----- Points

    /// <summary>The point part-way along a curve, a sketch's curves or edges: <paramref name="measured"/> <c>part</c>, a
    /// fraction of its true length (0 its start, 1 its end); <c>distance</c>, millimetres along it from its start.</summary>
    /// <param name="took">Told where the curve's start and way were taken from (<see cref="Told"/>).</param>
    public static Vector3D Along(object given, string measured, double amount, bool reverse = false, Took? took = null)
    {
        var part = measured == "part";
        if (Checks.Problem(amount, part ? "Part" : "Distance", part ? "" : " mm", 0, false, part ? 1 : null) is { } wrong)
        {
            throw new Refused("swarf.wrong-argument", wrong);
        }

        var course = CourseOf(given, reverse);
        var s = part ? amount * course.Length : amount;
        if (s > course.Length + Level)
        {
            var (length, asked) = Apart(course.Length, s);
            throw new Refused("swarf.past-the-end", $"The curve is {length} mm long, so {asked} mm along it is past its end.",
                "Give a distance no longer than the curve, or measure it as part of the way.");
        }

        Told(course, took);
        return Vector(course.At(System.Math.Min(s, course.Length)));
    }

    private static Vector3D Vector(Point3D p) => new(p.X, p.Y, p.Z);

    /// <summary>One place a curve meets a face: how far along the curve from its start, the point, whether it only touches
    /// the face there, and whether that is at an end of one of the curve's edges.</summary>
    public readonly record struct Met(double Along, Point3D At, bool Touches, bool AtEnd);

    /// <summary>
    /// Every place a course meets a face, in order from its start. A stretch that lies in the face is refused, as it has no
    /// one point there; a point the curve comes to more than once, as each of two edges does where they join, is one place.
    /// </summary>
    public static System.Collections.Generic.IReadOnlyList<Met> Meetings(Course course, Face face)
    {
        var found = new System.Collections.Generic.List<Met>();
        for (var k = 0; k < course.Stretches.Count; k++)
        {
            var stretch = course.Stretches[k];
            // An edge that closes on itself is asked about by halves: Kerf gives a meeting at its seam half-way round instead,
            // and can give one there that isn't on the face at all.
            var pieces = stretch.Start.DistanceTo(stretch.End) < Join
                ? new[] { (Piece: new Stretch(stretch.Piece(0, stretch.Length / 2), false), From: 0.0), (Piece: new Stretch(stretch.Piece(stretch.Length / 2, stretch.Length), false), From: stretch.Length / 2) }
                : [(Piece: stretch, From: 0.0)];
            foreach (var (piece, from) in pieces)
            {
                foreach (var m in Warned.Kept(ReferencePoints.Intersections(piece.Edge, face, new Kerf.Measurement.MeetingOptions { StretchLength = Join })).Value)
                {
                    if (m.Kind == Kerf.Measurement.MeetingKind.Stretch && LiesIn(piece, face, m))
                    {
                        throw new Refused("swarf.edge-in-face", $"The curve lies in the face from {P(m.Start.Point)} to {P(m.End.Point)}, so there is no one point where it meets it.",
                            "Pick a face the curve passes through, or use Point along a curve for a point on the curve.");
                    }

                    var along = course.DistanceTo(k, from + piece.DistanceTo(m.Point.Parameter));
                    // What Kerf says is on both is looked at: a place that isn't is never given as a point.
                    if (course.At(along).DistanceTo(m.Point.Point) > OnBoth || OffFace(m.Point.Point, face) > OnBoth)
                    {
                        throw new Refused("swarf.meeting-unsure", $"Kerf found the curve meeting the face at {P(m.Point.Point)}, which isn't on both, so where they meet can't be told.",
                            "Move the curve or the face a little, or use Point along a curve.");
                    }

                    found.Add(new Met(along, m.Point.Point, m.Kind != Kerf.Measurement.MeetingKind.Crossing, m.Flags.HasFlag(Kerf.Measurement.MeetingFlags.AtEdgeEnd)));
                }
            }
        }

        var places = new System.Collections.Generic.List<Met>();
        foreach (var met in found.OrderBy(m => m.Along))
        {
            // Where two of its edges join, or a closed one was cut, each only ends on the face: whether the curve goes through
            // there is seen from either side. At an end of the whole curve there is no other side to see.
            var ends = !course.Closed && (met.Along < Join || met.Along > course.Length - Join);
            var touches = met.AtEnd ? !ends && !GoesThrough(course, met, face) : met.Touches;
            // One place, however often the curve comes to it: it goes through there if it does so any of the times.
            var known = places.FindIndex(p => p.At.DistanceTo(met.At) < Join);
            if (known < 0)
            {
                places.Add(met with { Touches = touches });
            }
            else
            {
                places[known] = places[known] with { Touches = places[known].Touches && touches };
            }
        }

        return places;
    }

    // How far from both a point Kerf says is on a curve and a face may be, in millimetres: its point of a tangent of a large
    // cylinder is off along the tangent by a few ten-thousandths; a place that isn't one is off by the size of the part.
    private const double OnBoth = 0.01;

    private static double OffFace(Point3D p, Face face) =>
        Warned.Kept(Kerf.Measurement.MeasureOperations.Distance(Kerf.Construction.ShapeFactory.VertexAt(p), face)).Value.Value;

    // Whether a run of a curve within a micron of a face lies in it, or only passes that near at a touch.
    private static bool LiesIn(Stretch piece, Face face, Kerf.Measurement.EdgeFaceMeeting run)
    {
        var curve = piece.Edge.AsCurve();
        var (from, to) = (run.Start.Parameter, run.End.Parameter);
        return OffFace(curve.Evaluate(from + (to - from) / 4), face) < Lying && OffFace(curve.Evaluate(from + (to - from) * 3 / 4), face) < Lying;
    }

    // Whether a curve goes through a face where two of its edges join on it: whether it is on one side of the face a little
    // before, and on the other a little after.
    private static bool GoesThrough(Course course, Met met, Face face)
    {
        var step = System.Math.Min(0.01, course.Stretches.Min(s => s.Length) / 4);
        var normal = face.NormalAt(met.At);
        double Side(double along)
        {
            var p = course.At(along < 0 ? along + course.Length : along > course.Length ? along - course.Length : along);
            return (p - met.At).Dot(normal) / step;
        }

        var (before, after) = (Side(met.Along - step), Side(met.Along + step));
        // Nearer level than this, it runs along the face there, and doesn't plainly go through it.
        const double level = 1e-3;
        return System.Math.Abs(before) > level && System.Math.Abs(after) > level && before > 0 != after > 0;
    }

    /// <summary>The point where a curve meets a face, as the node gives it, keeping what it would warn of where the exported
    /// code runs (<see cref="Warned"/>).</summary>
    public static Vector3D Meeting(object given, object face, string which, double number = 1, Took? took = null)
    {
        var (at, doubt) = Chosen(given, face, which, number, took);
        if (doubt is not null)
        {
            Warned.Add("swarf.only-touches", doubt);
        }

        return at;
    }

    /// <summary>
    /// The one place a curve meets a face: <paramref name="which"/> <c>only</c>, refused where there are several, so none is
    /// picked without a word; <c>first</c> or <c>last</c> from the curve's start; or <c>number</c>, counted from 1. With
    /// what to warn of, if it only touches the face there.
    /// </summary>
    public static (Vector3D At, string? Doubt) Chosen(object given, object face, string which, double number, Took? took = null)
    {
        if (face is System.ValueTuple<ModelShape, ShapeList<Face>> carried)
        {
            face = carried.Item2;
        }

        if (which == "number" && Checks.Problem(number, "Number", "", 1, false, null) is { } wrong)
        {
            throw new Refused("swarf.wrong-argument", wrong);
        }

        var faces = face is System.Collections.Generic.IEnumerable<Face> some ? some.ToList() : [];
        if (faces.Count != 1)
        {
            throw new Refused("swarf.one-face", $"Where the curve meets a face takes one face; it was given {(faces.Count == 0 ? "none" : faces.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))}.", "Pick one face.");
        }

        var course = CourseOf(given);
        var places = Meetings(course, faces[0]);
        if (places.Count == 0)
        {
            throw new Refused("swarf.no-meeting", "The curve doesn't meet the face.",
                "A face ends at its edges, and a curve at its ends: neither is carried on to meet the other. Pick a face the curve reaches, or make the curve longer.");
        }

        var start = course.At(0);
        string List() => string.Join("; ", places.Take(6).Select((p, k) => $"{k + 1} at {P(p.At)}")) + (places.Count > 6 ? $"; and {places.Count - 6} more" : "");
        if (which == "only" && places.Count > 1)
        {
            throw new Refused("swarf.several-meetings", $"The curve meets the face {(places.Count == 2 ? "twice" : $"{places.Count} times")}: {List()}, counted from the curve's start at {P(start)}.",
                "Choose which with Which: the first, the last, or one by its number.");
        }

        if (which == "number" && (number != System.Math.Floor(number) || number > places.Count))
        {
            throw new Refused("swarf.no-such-meeting", $"There is no meeting {F(number)}: the curve meets the face {(places.Count == 1 ? "once" : places.Count == 2 ? "twice" : $"{places.Count} times")}: {List()}.",
                places.Count == 1 ? "Choose the only one." : $"Give a whole number from 1 to {places.Count}.");
        }

        var index = which switch { "last" => places.Count - 1, "number" => (int)number - 1, _ => 0 };
        var chosen = places[index];
        if (which == "only")
        {
            took?.Invoke("made", [], 0, [], ([], 0, [], course.At)); // there is no other it could have been
        }
        else
        {
            took?.Invoke("meetings", [.. places.Select(p => p.At)], index, [], Whole(course, [.. places.Select(p => p.Along)]));
        }

        return (Vector(chosen.At), chosen.Touches
            ? $"The curve only touches the face at {P(chosen.At)}, and doesn't pass through it: a small change to either may leave no point there."
            : null);
    }

    // ----- What a rule took, for the node to remember

    /// <summary>
    /// Told what a rule took, so that a node can remember it and say when an edit changes it (<c>Expectation.OfPlaces</c>): what
    /// it is (<c>made</c>, whose start and way were given; <c>open</c> or <c>closed</c>, a run whose start and way the rule
    /// chose; <c>meetings</c>, the places a curve meets a face), the places, which of them was chosen, and for a run, the
    /// places as they would be had it started elsewhere or run the other way; and the curve itself: its edges from its start, how
    /// far along the first it starts, which edge and what part of the way along it each place is, and the point a distance along.
    /// </summary>
    public delegate void Took(string kind, System.Collections.Generic.IReadOnlyList<Point3D> places, int chosen,
                              System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<Point3D>> others,
                              (System.Collections.Generic.IReadOnlyList<(Edge Edge, bool Down)> Run, double Into, System.Collections.Generic.IReadOnlyList<(int Edge, double Part)> On, System.Func<double, Point3D> At) course);

    // A curve as it is told, with where on its edges some distances along it are.
    private static (System.Collections.Generic.IReadOnlyList<(Edge Edge, bool Down)> Run, double Into, System.Collections.Generic.IReadOnlyList<(int Edge, double Part)> On, System.Func<double, Point3D> At) Whole(
        Course course, params System.Collections.Generic.IReadOnlyList<double> distances)
    {
        var (run, into) = course.FromStart();
        // A circle's own end is no place on it that a maker could tell from another: it is counted from where the curve starts.
        into = run.Count == 1 && run[0].Edge.GeometryKind == GeometryKind.Circle ? 0 : into;
        (int Edge, double Part) On(double distance)
        {
            var left = course.Closed ? (distance + into) % course.Length : distance;
            for (var k = 0; k < run.Count; k++)
            {
                if (left <= run[k].Length || k == run.Count - 1)
                {
                    return (k, System.Math.Clamp(left / run[k].Length, 0, 1));
                }

                left -= run[k].Length;
            }

            return (0, 0);
        }

        return ([.. run.Select(s => (s.Edge, s.Down))], into, [.. distances.Select(On)], course.At);
    }

    // A run told by places along it, an even share of its length apart, from its start.
    private static void Told(Course course, Took? took)
    {
        if (took is null)
        {
            return;
        }

        if (course.Made)
        {
            took("made", [], 0, [], ([], 0, [], course.At));
            return;
        }

        var length = course.Length;
        if (!course.Closed)
        {
            Point3D[] run = [.. Enumerable.Range(0, 5).Select(k => course.At(length * k / 4))];
            took("open", run, 0, [[.. Enumerable.Reverse(run)]], Whole(course, 0));
            return;
        }

        // Round a loop: as it would be from each of the other places, and from the corners nearest its start on either side
        // (a thin plate's are nearer than any share of its length), each way round.
        const int shares = 8;
        Point3D[] From(double start) => [.. Enumerable.Range(0, shares).Select(k => course.At((start + length * k / shares) % length))];
        Point3D[] Shifted(Point3D[] loop, int by) => [.. Enumerable.Range(0, shares).Select(k => loop[(k + by) % shares])];
        Point3D[] Back(Point3D[] loop) => [.. Enumerable.Range(0, shares).Select(k => loop[(shares - k) % shares])];
        var loop = From(0);
        var others = new System.Collections.Generic.List<System.Collections.Generic.IReadOnlyList<Point3D>> { Back(loop) };
        for (var k = 1; k < shares; k++)
        {
            others.Add(Shifted(loop, k));
            others.Add(Back(Shifted(loop, k)));
        }

        var corners = new System.Collections.Generic.List<double>();
        var at = -course.Offset;
        foreach (var stretch in course.Stretches)
        {
            corners.Add(at < 0 ? at + length : at);
            at += stretch.Length;
        }

        foreach (var corner in corners.Where(c => c > Join && c < length - Join).OrderBy(c => System.Math.Min(c, length - c)).Take(8))
        {
            var other = From(corner);
            others.Add(other);
            others.Add(Back(other));
        }

        took("closed", loop, 0, others, Whole(course, 0));
    }

    // A run whose start the maker gave: which way round a closed one goes is still the rule's, to be remembered, and where edges said
    // its start, which corner of the part that was. (An open one runs from its start to its other end, which leaves nothing to choose.)
    private static void ToldWay(Course course, Took? took, bool corner)
    {
        if (took is not null && (course.Made || !course.Closed))
        {
            took("made-start", [], 0, [], ([], 0, [], course.At));
        }
        else
        {
            Told(course, took is null ? null : (_, places, chosen, others, whole) => took(corner ? "closed-corner" : "closed-start", places, chosen, others, whole));
        }
    }

    // ----- Curves

    /// <summary>A sweep's path: a curve in the order and from the end it runs from (Kerf's joining may start a closed one at any
    /// of its edges); a sketch's open curves or edges, joined in any order. Every wire they make.</summary>
    public static System.Collections.Generic.IReadOnlyList<Wire> Path(object given)
    {
        if (given is System.Collections.Generic.IEnumerable<Curve> curves && Warned.Kept(Kerf.Construction.ShapeFactory.FromEdges(curves.SelectMany(c => c.Edges()))).TryGetValue(out var ordered))
        {
            return [ordered];
        }

        return [.. Warned.Kept(ConnectEdges((System.Collections.Generic.IEnumerable<IShape1D>)given)).Value];
    }

    /// <summary>A straight line from one point to another.</summary>
    public static System.Collections.Immutable.ImmutableList<Curve> Line(Vector3D from, Vector3D to)
    {
        if ((to - from).Magnitude < Join)
        {
            throw new Refused("swarf.points-together", $"The line starts and ends at one point, {P(Point(from))}, so it has no length.", "Move one of its ends.");
        }

        return System.Collections.Immutable.ImmutableList.Create<Curve>(new Line(Point(from), Point(to)));
    }

    /// <summary>Straight lines through points, in order, one to each; closed, one more from the last back to the first. With a
    /// warning kept where the exported code runs, if it crosses itself.</summary>
    public static System.Collections.Immutable.ImmutableList<Curve> Polyline(System.Collections.IEnumerable points, string ends, System.Collections.Generic.IReadOnlyList<int>? off = null)
    {
        var (curve, doubt) = Lines(points, ends, off);
        return Doubted(curve, doubt, off);
    }

    /// <summary>A smooth curve through points, in order (<see cref="Smooth"/>), its warning kept as a polyline's is.</summary>
    public static System.Collections.Immutable.ImmutableList<Curve> Spline(System.Collections.IEnumerable points, string ends, Vector3D? leaves = null, Vector3D? arrives = null, System.Collections.Generic.IReadOnlyList<int>? off = null)
    {
        var (curve, doubt) = Smooth(points, ends, leaves, arrives, off);
        return Doubted(curve, doubt, off);
    }

    private static System.Collections.Immutable.ImmutableList<Curve> Doubted(System.Collections.Immutable.ImmutableList<Curve> curve, string? doubt, System.Collections.Generic.IReadOnlyList<int>? off)
    {
        if (PointsOff(off) is { } without)
        {
            Warned.Add("swarf.curve-item-off", without);
        }

        if (doubt is not null)
        {
            Warned.Add("swarf.curve-crosses-itself", doubt);
        }

        return curve;
    }

    /// <summary>What to say of the points a list was made without, as they are off: their places in it, counted from 1. Null where there are none.</summary>
    public static string? PointsOff(System.Collections.Generic.IReadOnlyList<int>? off) => off is not { Count: > 0 } ? null
        : off.Count == 1 ? $"Item {off[0]} of the list of points is off, so the curve was made without it."
        : $"Items {string.Join(", ", off.Take(off.Count - 1))} and {off[^1]} of the list of points are off, so the curve was made without them.";

    /// <summary>A polyline, and what to warn of: that it crosses or runs over itself, and where.</summary>
    public static (System.Collections.Immutable.ImmutableList<Curve> Curve, string? Doubt) Lines(System.Collections.IEnumerable points, string ends, System.Collections.Generic.IReadOnlyList<int>? off = null)
    {
        var closed = ends == "closed";
        var at = Through(points, closed, "polyline", off);
        if (!closed && at.Count > 2 && at[^1].DistanceTo(at[0]) < Join)
        {
            throw new Refused("swarf.points-together", $"The polyline's last point is its first, {P(at[0])}, though its ends are open.", "Leave the last point out and choose Closed for its Ends.");
        }

        var corners = closed ? [.. at, at[0]] : at;
        var legs = System.Collections.Immutable.ImmutableList.CreateRange(Enumerable.Range(0, corners.Count - 1).Select(k => (Curve)new Line(corners[k], corners[k + 1])));
        return (legs, Crossing(corners, closed) is { } place ? $"The polyline crosses or runs over itself, near {P(place)}." : null);
    }

    /// <summary>
    /// A spline through points, and what to warn of, as a polyline. Its ends: <c>open</c>, free to take the way that is
    /// smoothest; <c>leaves</c>, <c>arrives</c> or <c>both</c>, along the ways given; or <c>closed</c>, smooth through the
    /// first point.
    /// </summary>
    public static (System.Collections.Immutable.ImmutableList<Curve> Curve, string? Doubt) Smooth(System.Collections.IEnumerable points, string ends, Vector3D? leaves, Vector3D? arrives, System.Collections.Generic.IReadOnlyList<int>? off = null)
    {
        var closed = ends == "closed";
        var at = Through(points, closed, "spline", off);
        SplinePoint Along(Point3D point, Vector3D way, string name)
        {
            if (!(way.Magnitude > 0))
            {
                throw new Refused("swarf.no-direction", $"{name} is (0, 0, 0), which points no way.", "Give the way the curve goes there: (1, 0, 0) along X.");
            }

            return new SplinePoint(point).With(new SplineTangent.Along(way));
        }

        var through = at.Select(p => new SplinePoint(p)).ToArray();
        if (leaves is { } first)
        {
            through[0] = Along(at[0], first, "Starts along");
        }

        if (arrives is { } last)
        {
            through[^1] = Along(at[^1], last, "Ends along");
        }

        if (at.Count == 2 && !closed && leaves.HasValue != arrives.HasValue)
        {
            // Between two points with one end given a way, the free end takes the way that leaves the curve straight there, as a
            // free end of more points does: said to Kerf, which would stop dead at that end instead, with no way to sweep along.
            // It is worked out from how fast Kerf leaves the given end, which depends on more than the way (docs/kerf-requests.md,
            // 102): so Kerf is asked first, with the free end along the chord, which doesn't change the given one.
            var (given, free) = leaves.HasValue ? (0, 1) : (1, 0);
            var chord = at[1] - at[0];
            through[free] = new SplinePoint(at[free]).With(new SplineTangent.Along(chord));
            var trial = Kerf.Modeling.Spline.Make(through, false).Value.Edges()[0].AsCurve();
            var leaving = trial.Derivative(given == 0 ? trial.Range.Minimum : trial.Range.Maximum, 1) * (trial.Range.Maximum - trial.Range.Minimum);
            through[free] = new SplinePoint(at[free]).With(new SplineTangent.Along(chord * 3 - leaving));
        }

        Curve made = Warned.Kept(Kerf.Modeling.Spline.Make(through, closed)).Value;
        var curve = made.Edges()[0].AsCurve();
        foreach (var (u, name) in new[] { (curve.Range.Minimum, "start"), (curve.Range.Maximum, "end") })
        {
            // A sweep and a loft follow the way a curve sets off and arrives: a spline that turns back on the spot there has none.
            if (curve.Derivative(u, 1).Magnitude * (curve.Range.Maximum - curve.Range.Minimum) < 1e-6 * made.Length)
            {
                throw new Refused("swarf.no-way-at-its-end", $"The spline goes no way at its {name}: it is made to turn back on the spot there.",
                    "Give a direction nearer the way to the next point, or put another point between them.");
            }
        }

        // Straight chords, near enough to see where it may cross itself, each then followed onto the curve.
        var steps = System.Math.Clamp(6000 / at.Count, 8, 48) * at.Count;
        var parameters = Enumerable.Range(0, steps + 1).Select(k => curve.Range.Minimum + ((curve.Range.Maximum - curve.Range.Minimum) * k / steps)).ToArray();
        var place = Crossing([.. parameters.Select(curve.Evaluate)], closed || at[^1].DistanceTo(at[0]) < Join, (i, j) => Settled(made.Edges()[0], parameters, i, j));
        return (System.Collections.Immutable.ImmutableList.Create(made), place is { } p ? $"The spline crosses or runs over itself, near {P(p)}." : null);
    }

    /// <summary>The first piece of a curve whose start the maker gave (<see cref="OfEdges"/>): what tells whatever follows the
    /// curve to start here, where it has a rule of its own for a curve given none. It is the curve's own first piece, not a flag
    /// kept beside it, so it goes wherever the curve does: into a list, a function, the exported code.</summary>
    /// <param name="edges">The piece.</param>
    /// <param name="partWay">Whether it starts part-way along an edge, which was cut there: the curve's last piece is the rest of it.</param>
    public sealed class StartsHere(System.Collections.Generic.IEnumerable<Edge> edges, bool partWay) : Curve(edges)
    {
        /// <summary>Whether the curve starts part-way along an edge, and not at a corner.</summary>
        public bool PartWay { get; } = partWay;
    }

    /// <summary>Edges picked on a solid (or a sketch's curves, or a curve) as one curve, in the order and the way its course runs:
    /// each edge a segment, and a closed one that starts part-way along an edge cut there. <paramref name="start"/>, where given,
    /// is where it starts: a point, or edges that end there; else it starts by <see cref="CourseOf"/>'s rule.</summary>
    public static System.Collections.Immutable.ImmutableList<Curve> OfEdges(object given, bool reverse = false, Took? took = null, object? start = null)
    {
        var (curve, doubt) = Started(given, reverse, took, start);
        if (doubt is not null)
        {
            Warned.Add("swarf.start-moved", doubt);
        }

        return curve;
    }

    /// <summary>The curve <see cref="OfEdges"/> gives, and what to warn of: that the point given for its start was moved onto it.</summary>
    public static (System.Collections.Immutable.ImmutableList<Curve> Curve, string? Doubt) Started(object given, bool reverse, Took? took, object? start)
    {
        string? doubt = null;
        var course = start is null ? CourseOf(given, reverse) : StartedAt(CourseOf(given), start, reverse, out doubt);
        if (start is null)
        {
            Told(course, took);
        }
        else
        {
            ToldWay(course, took, corner: start is not Vector3D);
        }

        var (run, into) = course.FromStart();
        Curve[] made = into == 0 ? [.. run.Select(s => new Curve([s.Run]))]
            : [new Curve([run[0].Piece(into, run[0].Length)]), .. run.Skip(1).Select(s => new Curve([s.Run])), new Curve([run[0].Piece(0, into)])];
        // A curve that was given a start keeps it, taken on as a curve once more.
        var kept = start is null && course.Closed ? (given as System.Collections.Generic.IEnumerable<Curve>)?.FirstOrDefault() as StartsHere : null;
        if (start is not null || kept is not null)
        {
            made[0] = new StartsHere(made[0].Edges(), into > 0 || kept is { PartWay: true });
        }

        return (System.Collections.Immutable.ImmutableList.Create(made), doubt);
    }

    // ----- A start the maker gave

    // How far off its curve a start may be, in millimetres, and still be on it: figures typed to three places are, and the start
    // is then put on the curve, at its corner where one is as near.
    private const double OnCurve = 1e-3;

    // A point may be further off the larger the curve is (owner, 23 December 2026), as shares of its largest dimension: within
    // the first it is on the curve and nothing is said; within the second it is moved to the nearest place, and that is warned of.
    private const double OnShare = 1e-6, MovedShare = 0.01;

    // Two places are about equally near where the further is no more than this many times as far: which was meant can't be told.
    private const double AsNear = 1.25;

    // The course from the place given: a closed one from there, the way it ran; an open one from whichever end that is.
    private static Course StartedAt(Course course, object start, bool reverse, out string? doubt)
    {
        doubt = null;
        if (start is System.ValueTuple<ModelShape, ShapeList<Edge>> carried)
        {
            start = carried.Item2;
        }

        // Every place meant: the one point given, or the points where the edges given all end.
        var picked = start as System.Collections.Generic.IEnumerable<Edge>;
        var meant = start is Vector3D v ? [Point(v)] : picked is not null ? Ends([.. picked])
            : throw new Refused("swarf.wrong-argument", "The Start isn't a point or edges.", "Give a point, or edges that meet at the corner to start from.");
        var ends = course.Closed ? "" : $" It is open, so it starts at one of its ends: {P(course.At(0))} or {P(course.At(course.Length))}.";
        var size = picked is null ? Largest(course) : 0;
        var (close, far) = (System.Math.Max(OnCurve, OnShare * size), MovedShare * size);
        var found = meant.Select(p => (At: p, Near: Nearest(course, p, close))).ToList();
        var on = found.Where(f => f.Near.Any(n => n.Off <= close)).ToList();
        if (picked is null && Moved(course, meant[0], on.Count > 0, close, far) is { } moved)
        {
            doubt = $"The Start, at {P(meant[0])}, is {Apart(0, meant[0].DistanceTo(moved.At)).B} mm from {(course.Closed ? "the curve, so the curve starts at the nearest place on it" : "the nearer end of the curve, so the curve starts at that end")}, {P(moved.At)}.";
            on = [(moved.At, [moved])];
        }

        if (on.Count == 0)
        {
            var (at, near) = found.MinBy(f => f.Near[0].Off);
            throw new Refused("swarf.start-off-curve",
                $"The Start, at {P(at)}, isn't on the curve: the nearest place on it is {P(near[0].At)}, {Apart(0, near[0].Off).B} mm away.{ends}",
                !course.Closed ? "Give one of its ends: a point there, or edges that end there."
                    : picked is null ? "Give a point on the curve, such as one from Point along a curve." : "Pick edges that end at a corner of the curve itself, on the same part, where it is now.");
        }

        if (!course.Closed)
        {
            // Only an end will do, so a point the curve also passes on its way is the end it is at.
            var (a, b) = (course.At(0), course.At(course.Length));
            var (first, last) = (on.Min(f => f.At.DistanceTo(a)) is var x && x <= close, on.Min(f => f.At.DistanceTo(b)) is var y && y <= close);
            if (first && last)
            {
                throw new Refused("swarf.start-unclear", $"The Start is at both ends of the curve, {P(a)} and {P(b)}, so which is meant can't be told.",
                    "Give one end: pick another edge that ends there too, or give a point.");
            }

            if (!first && !last)
            {
                throw new Refused("swarf.start-not-an-end", $"The Start, at {P(on[0].At)}, is part-way along the curve.{ends}", "Pick one of its ends, or leave edges out so that the curve ends there.");
            }

            if (reverse)
            {
                throw new Refused("swarf.start-and-reverse", $"The curve is open and starts at {P(first ? a : b)}, as its Start says, so it can only run to its other end, not the other way.",
                    "Switch off Run the other way; or, to start from the other end, give that end as the Start.");
            }

            return first ? new Course(course.Stretches, false, made: course.Made)
                : new Course([.. Enumerable.Reverse(course.Stretches).Select(s => s.Turned())], false, made: course.Made);
        }

        if (on.Count > 1)
        {
            throw new Refused("swarf.start-unclear", $"The edges given for the Start end at {on.Count} places on the curve, {P(on[0].At)} and {P(on[1].At)}, so which is meant can't be told.",
                "Pick another edge that ends at the corner too, so that they all meet only there; or give a point.");
        }

        // Edges say a corner, so it must be one of the curve's: part-way along one of its edges, the corner has been rounded off or
        // the edges are of the part before it was moved, and starting there would be no start anyone picked.
        var corner = course.Stretches.MinBy(s => s.Start.DistanceTo(on[0].At))!.Start;
        if (picked is not null && corner.DistanceTo(on[0].At) > OnCurve)
        {
            throw new Refused("swarf.start-not-a-corner",
                $"The edges given for the Start meet at {P(on[0].At)}, which is part-way along the curve and not at one of its corners: the nearest is {P(corner)}, {F(corner.DistanceTo(on[0].At))} mm away.",
                "Pick edges that meet at a corner of the curve, on the same part, where it is now; or, to start part-way along, give a point there, such as one from Point along a curve.");
        }

        var here = on[0].Near.Where(n => n.Off <= close).ToList();
        if (here.Count > 1)
        {
            throw new Refused("swarf.start-unclear", $"The curve comes to {P(on[0].At)} more than once, {F(here[0].Along)} mm and {F(here[1].Along)} mm along it, so where on it to start can't be told.",
                "Start from a place it passes once.");
        }

        var turned = reverse ? [.. Enumerable.Reverse(course.Stretches).Select(s => s.Turned())] : course.Stretches;
        var along = course.Offset + here[0].Along;
        along = reverse ? course.Length - along : along;
        along = along < 0 ? along + course.Length : along >= course.Length ? along - course.Length : along;
        return new Course(turned, true, along, course.Made);
    }

    // The largest of a course's sizes along X, Y and Z, from points along it: near enough to say how far off it a point may be.
    // The steps are a prime number, so that a coil of a round number of turns isn't looked at on one side alone.
    private static double Largest(Course course)
    {
        var points = course.Stretches.SelectMany(s => s.Edge.AsCurve() is var c ? Enumerable.Range(0, 98).Select(i => c.Evaluate(c.Range.Minimum + (c.Range.Maximum - c.Range.Minimum) * i / 97)) : []).ToList();
        return new System.Func<Point3D, double>[] { p => p.X, p => p.Y, p => p.Z }.Max(along => points.Max(along) - points.Min(along));
    }

    // Where a point given for a start that isn't on the course, but is near it, is moved to: the nearest end of an open one (no
    // other place will do), or the nearest place of a closed one. Null where it is where it may start already, or too far off.
    private static (double Off, double Along, Point3D At)? Moved(Course course, Point3D p, bool on, double close, double far)
    {
        if (course.Closed && on)
        {
            return null;
        }

        var places = course.Closed ? Dips(course, p, close)
            : [.. new[] { 0, course.Length }.Select(along => (Off: p.DistanceTo(course.At(along)), Along: along, At: course.At(along))).OrderBy(e => e.Off)];
        var best = places[0];
        if (best.Off > far || best.Off <= close)
        {
            return null;
        }

        var tied = places.Where(q => q.Off <= AsNear * best.Off).ToList();
        double Between(double a, double b) => System.Math.Abs(a - b) is var d && course.Closed ? System.Math.Min(d, course.Length - d) : d;
        if (course.Closed && tied.Count > 1 && tied.All(q => Between(q.Along, best.Along) <= best.Off))
        {
            // Just inside a shallow corner, as a many-sided loop's, each side has a place, and they are nearer one another than
            // the point is to either: one place, and the corner between them is it.
            var middle = course.Stretches.Select((s, k) => (course.DistanceTo(k, 0), At: s.Start)).Select(c => (Off: p.DistanceTo(c.At), Along: c.Item1, c.At)).MinBy(c => c.Off);
            return (0, middle.Along, middle.At);
        }

        if (tied.Count > 1 && best.At.DistanceTo(places[1].At) <= close)
        {
            throw new Refused("swarf.start-unclear", $"The curve comes to {P(best.At)}, the nearest place to the Start, more than once, so where on it to start can't be told.",
                "Start from a place it passes once.");
        }

        if (tied.Count > 1)
        {
            throw new Refused("swarf.start-unclear",
                $"The Start, at {P(p)}, isn't on the curve, and is about as near two places on it: {P(best.At)}, {Apart(0, best.Off).B} mm away, and {P(places[1].At)}, {Apart(0, places[1].Off).B} mm away. So which is meant can't be told.",
                "Give a point nearer to one of them.");
        }

        return (0, best.Along, best.At);
    }

    // Every place where a course comes nearer a point than it does on either side, nearest first; at a corner where one is as
    // near as a start by a corner may be, so that no sliver of an edge is left.
    private static System.Collections.Generic.List<(double Off, double Along, Point3D At)> Dips(Course course, Point3D p, double close)
    {
        double Away(double along) => p.DistanceTo(course.At(along < 0 ? along + course.Length : along > course.Length ? along - course.Length : along));
        double Round(double a, double b) => System.Math.Abs(a - b) is var d ? System.Math.Min(d, course.Length - d) : d;
        var all = Places(course, p);
        var corners = all.Where(f => course.Stretches.Any(s => s.Start.DistanceTo(f.At) == 0 || s.End.DistanceTo(f.At) == 0)).ToList();
        var dips = new System.Collections.Generic.List<(double Off, double Along, Point3D At)>();
        foreach (var f in all.OrderBy(f => f.Off))
        {
            // An edge's end is no dip where the next edge runs on nearer.
            if (dips.Any(d => Round(d.Along, f.Along) <= 4 * close) || Away(f.Along - close) < f.Off - 1e-9 || Away(f.Along + close) < f.Off - 1e-9)
            {
                continue;
            }

            var corner = corners.Where(c => Round(c.Along, f.Along) <= close).ToList();
            dips.Add(corner.Count > 0 ? (f.Off, corner[0].Along, corner[0].At) : f);
        }

        return dips.Count > 0 ? dips : [all.MinBy(f => f.Off)];
    }

    // The points where edges all end: usually one, the corner they meet at. An edge alone has its two ends, or, closed on itself,
    // its one corner; where it closes smoothly it has none, and where Kerf happens to start it isn't a place a maker picked.
    private static System.Collections.Generic.List<Point3D> Ends(System.Collections.Generic.IReadOnlyList<Edge> edges)
    {
        const string pick = "Pick the edges that meet at the corner to start from, and nothing else; for a place that is no corner, give a point, such as one from Point along a curve.";
        if (edges.Count == 0)
        {
            throw new Refused("swarf.start-unclear", "No edges are given for the Start.", pick);
        }

        var shared = new System.Collections.Generic.List<Point3D>();
        foreach (var p in new[] { edges[0].StartPoint(), edges[0].EndPoint() })
        {
            if (!shared.Any(q => q.DistanceTo(p) < Join) && edges.All(e => p.DistanceTo(e.StartPoint()) < Join || p.DistanceTo(e.EndPoint()) < Join))
            {
                shared.Add(p);
            }
        }

        if (shared.Count == 0)
        {
            throw new Refused("swarf.start-unclear", $"The {edges.Count} edges given for the Start don't all end at one point, so there is no corner to start from.", pick);
        }

        if (edges.All(e => e.StartPoint().DistanceTo(e.EndPoint()) < Join && Smoothly(e)))
        {
            throw new Refused("swarf.start-unclear", "The edge given for the Start closes on itself with no corner, so it says no place to start.", pick);
        }

        return shared;
    }

    // Whether a closed edge runs on where it comes round, with no corner there.
    private static bool Smoothly(Edge edge)
    {
        var curve = edge.AsCurve();
        var (from, to) = (curve.Derivative(curve.Range.Minimum, 1), curve.Derivative(curve.Range.Maximum, 1));
        double Size(Vector3D v) => System.Math.Sqrt(v.Dot(v));
        return from.Dot(to) >= System.Math.Cos(1e-3) * Size(from) * Size(to);
    }

    // The places on a course nearest a point, nearest first: how far off, how far along from its start, and where. Every place as
    // near as a start may be is given, each once, so that a curve which comes back to one says so; else the nearest alone.
    private static System.Collections.Generic.List<(double Off, double Along, Point3D At)> Nearest(Course course, Point3D p, double close)
    {
        var found = Places(course, p);
        // The ends come first of those near enough, then the nearest; and of two found by one another, along the curve, the first.
        var near = new System.Collections.Generic.List<(double Off, double Along, Point3D At)>();
        double Round(double a, double b) => System.Math.Abs(a - b) is var d && course.Closed ? System.Math.Min(d, course.Length - d) : d;
        var corners = found.Where(f => f.Off <= close && course.Stretches.Any(s => s.Start.DistanceTo(f.At) == 0 || s.End.DistanceTo(f.At) == 0)).OrderBy(f => f.Off).ToList();
        foreach (var f in corners.Concat(found.Where(f => f.Off <= close).OrderBy(f => f.Off)))
        {
            if (!near.Any(n => Round(n.Along, f.Along) <= 4 * close))
            {
                near.Add(f);
            }
        }

        return near.Count > 0 ? near : [found.MinBy(f => f.Off)];
    }

    // The ends of a course's edges, and the places along each that are nearer a point than those beside them.
    private static System.Collections.Generic.List<(double Off, double Along, Point3D At)> Places(Course course, Point3D p)
    {
        var found = new System.Collections.Generic.List<(double Off, double Along, Point3D At)>();
        for (var k = 0; k < course.Stretches.Count; k++)
        {
            var stretch = course.Stretches[k];
            // At one of its ends first, so that a start by a corner is the corner, and leaves no sliver of an edge.
            foreach (var (end, at) in new[] { (stretch.Start, 0.0), (stretch.End, stretch.Length) })
            {
                found.Add((p.DistanceTo(end), course.DistanceTo(k, at), end));
            }

            var curve = stretch.Edge.AsCurve();
            var (from, to) = (curve.Range.Minimum, curve.Range.Maximum);
            double Off(double u) => curve.Evaluate(u).DistanceTo(p);
            // A line is nearest once, and a circle; a spline may come by as often as it has points.
            var steps = stretch.Edge.GeometryKind == GeometryKind.Line ? 2 : stretch.Edge.GeometryKind == GeometryKind.Circle ? 64 : 4096;
            double At(int i) => from + (to - from) * i / steps;
            var offs = Enumerable.Range(0, steps + 1).Select(i => Off(At(i))).ToArray();
            for (var i = 0; i <= steps; i++)
            {
                if (i > 0 && offs[i - 1] < offs[i] || i < steps && offs[i + 1] < offs[i])
                {
                    continue;
                }

                var (lo, hi) = (At(System.Math.Max(i - 1, 0)), At(System.Math.Min(i + 1, steps)));
                for (var n = 0; n < 80; n++)
                {
                    var (a, b) = (lo + (hi - lo) * 0.381966011250105, hi - (hi - lo) * 0.381966011250105);
                    (lo, hi) = Off(a) <= Off(b) ? (lo, b) : (a, hi);
                }

                var u = (lo + hi) / 2;
                found.Add((Off(u), course.DistanceTo(k, stretch.DistanceTo(u)), curve.Evaluate(u)));
            }
        }

        return found;
    }

    private static Point3D Point(Vector3D v) => new(v.X, v.Y, v.Z);

    // The points a curve is asked to go through, enough of them and each apart from the next; each named by its place in the list as the maker sees
    // it, those that are off counted.
    private static System.Collections.Generic.List<Point3D> Through(System.Collections.IEnumerable points, bool closed, string what, System.Collections.Generic.IReadOnlyList<int>? off)
    {
        int Place(int n) => Enumerable.Range(1, n + 1 + (off?.Count ?? 0)).Except(off ?? []).ElementAt(n);
        var at = new System.Collections.Generic.List<Point3D>();
        foreach (var item in points)
        {
            at.Add(item is Vector3D v ? Point(v) : throw new Refused("swarf.not-a-point", $"Item {Place(at.Count)} of Points isn't a point.", "Give a list of points: each three lengths, or a node that gives a point."));
        }

        var least = closed ? 3 : 2;
        if (at.Count < least)
        {
            throw new Refused("swarf.too-few-points", $"A {(closed ? "closed " : "")}{what} needs at least {(closed ? "three" : "two")} points; it was given {(at.Count == 0 ? "none" : at.Count == 1 ? "one" : "two")}.",
                (closed && at.Count == 2 ? "Add a point, or choose open Ends." : "Add a point.") + (off is { Count: > 0 } ? " Or turn on those in the list that are off." : ""));
        }

        for (var k = 1; k < at.Count; k++)
        {
            if (at[k].DistanceTo(at[k - 1]) < Join)
            {
                throw new Refused("swarf.points-together", $"Points {Place(k - 1)} and {Place(k)} are at one place, {P(at[k])}: a {what} can't go from a point to itself.", "Take one of them out, or move it.");
            }
        }

        if (closed && at[^1].DistanceTo(at[0]) < Join)
        {
            throw new Refused("swarf.points-together", $"The last point is the first, {P(at[0])}: a closed {what} comes back to its first point by itself.", "Take the last point out.");
        }

        return at;
    }

    // Where a run of straight chords first comes back within a hair of itself; null where it never does. Chords that follow one
    // another meet, so they count only where one runs back over the other. A chord of a curve only stands near it: `settled`
    // then says where the curve itself comes back, if it does.
    private static Point3D? Crossing(System.Collections.Generic.IReadOnlyList<Point3D> corners, bool closed, System.Func<int, int, Point3D?>? settled = null)
    {
        var n = corners.Count - 1;
        // How far a chord may stand off its curve: a chord's own length bounds the bow of a smooth stretch amply.
        double Near(int k) => settled is null ? Join / 2 : corners[k].DistanceTo(corners[k + 1]) / 4;
        // Looked for along the way the curve spreads furthest, so chords far apart are never compared, whatever plane it is in.
        var ways = new System.Func<Point3D, double>[] { p => p.X, p => p.Y, p => p.Z };
        var on = ways.MaxBy(way => corners.Max(way) - corners.Min(way))!;
        var least = Enumerable.Range(0, n).Select(k => System.Math.Min(on(corners[k]), on(corners[k + 1])) - Near(k)).ToArray();
        var most = Enumerable.Range(0, n).Select(k => System.Math.Max(on(corners[k]), on(corners[k + 1])) + Near(k)).ToArray();
        var order = Enumerable.Range(0, n).OrderBy(k => least[k]).ToArray();
        (int First, Point3D At)? found = null;
        for (var a = 0; a < n; a++)
        {
            for (var b = a + 1; b < n && least[order[b]] <= most[order[a]]; b++)
            {
                var (i, j) = (System.Math.Min(order[a], order[b]), System.Math.Max(order[a], order[b]));
                if (found is { } sooner && sooner.First <= i)
                {
                    continue;
                }

                var (next, round) = (j == i + 1, closed && i == 0 && j == n - 1);
                Point3D? place = null;
                if (next || round)
                {
                    if (settled is null)
                    {
                        // Two legs sharing a corner run over one another where the far end of either lies on the other.
                        var (one, other) = next ? (corners[i], corners[j + 1]) : (corners[i + 1], corners[j]);
                        place = Off(one, corners[j], corners[j + 1]) < Level ? one : Off(other, corners[i], corners[i + 1]) < Level ? other : null;
                    }
                }
                else
                {
                    var (gap, at) = Gap(corners[i], corners[i + 1], corners[j], corners[j + 1]);
                    place = gap < Near(i) + Near(j) ? settled is null ? at : settled(i, j) : null;
                }

                found = place is { } p ? (i, p) : found;
            }
        }

        return found?.At;
    }

    // Two places on a curve, found from a chord near each, moved along it until they are as near one another as they come: the
    // one place where they are, if the curve passes it twice, and null where they stay apart or are the same place on it.
    private static Point3D? Settled(Edge edge, double[] parameters, int i, int j)
    {
        var curve = edge.AsCurve();
        var (least, most) = (parameters[0], parameters[^1]);
        var (u, v) = ((parameters[i] + parameters[i + 1]) / 2, (parameters[j] + parameters[j + 1]) / 2);
        for (var n = 0; n < 40; n++)
        {
            var (p, q) = (curve.Evaluate(u), curve.Evaluate(v));
            var (du, dv) = (curve.Derivative(u, 1), curve.Derivative(v, 1));
            var gap = p - q;
            // Least squares for the two steps that close the gap, damped a hair so stretches that run together settle too.
            double a = du.Dot(du), b = -du.Dot(dv), c = dv.Dot(dv), e = -du.Dot(gap), f = dv.Dot(gap);
            var damped = 1e-9 * (a + c);
            var by = ((a + damped) * (c + damped)) - (b * b);
            if (!(by > 0))
            {
                break;
            }

            var (su, sv) = (((e * (c + damped)) - (b * f)) / by, (((a + damped) * f) - (b * e)) / by);
            (u, v) = (System.Math.Clamp(u + su, least, most), System.Math.Clamp(v + sv, least, most));
        }

        // Its ends meeting are not a crossing, nor are two places nearer along it than a chord, which are one.
        var (at, other) = (curve.Evaluate(u), curve.Evaluate(v));
        var chord = parameters[1] - parameters[0];
        var ends = System.Math.Min(u, v) < least + chord && System.Math.Max(u, v) > most - chord && curve.Evaluate(least).DistanceTo(curve.Evaluate(most)) < Join;
        return System.Math.Abs(u - v) > chord && !ends && at.DistanceTo(other) < Join ? at : null;
    }

    private static double Off(Point3D p, Point3D from, Point3D to)
    {
        var way = to - from;
        var part = System.Math.Clamp((p - from).Dot(way) / way.Dot(way), 0, 1);
        return p.DistanceTo(from + (way * part));
    }

    // How near two straight stretches come, and where on the first.
    private static (double Gap, Point3D At) Gap(Point3D a, Point3D b, Point3D c, Point3D d)
    {
        var (u, v, w) = (b - a, d - c, a - c);
        double uu = u.Dot(u), uv = u.Dot(v), vv = v.Dot(v), uw = u.Dot(w), vw = v.Dot(w);
        var by = (uu * vv) - (uv * uv);
        // Where neither end is nearest, both lines' nearest places are inside them; else one of the four ends is.
        if (by > 1e-12 * uu * vv && ((uv * vw) - (vv * uw)) / by is >= 0 and <= 1 and var s && ((uu * vw) - (uv * uw)) / by is >= 0 and <= 1 and var t)
        {
            var at = a + (u * s);
            return (at.DistanceTo(c + (v * t)), at);
        }

        return new[] { (Off(a, c, d), a), (Off(b, c, d), b), (Off(c, a, b), c), (Off(d, a, b), d) }.MinBy(e => e.Item1);
    }
    // </exported>

    /// <summary>Where a curve would start, given a start; null where it would be refused.</summary>
    public static Point3D? StartOf(object given, object start)
    {
        try
        {
            return OfEdges(given, start: start)[0].PositionAt(0);
        }
        catch (Refused)
        {
            return null;
        }
    }
}
