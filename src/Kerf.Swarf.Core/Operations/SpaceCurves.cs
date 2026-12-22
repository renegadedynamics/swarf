using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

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

    // A run along a face shorter than this is a touch, not a stretch lying in it: an edge that is a tangent of a round face
    // stays within a micron of it for several, so Kerf's own measure (a micron's thousandfold) calls a plain touch a stretch.
    private const double Touching = 0.1;

    // A figure as a maker reads it: up to four places, no trailing zeros, the invariant culture; never "-0".
    private static string F(double x)
    {
        var r = System.Math.Round(x, 4);
        return (r == 0 ? 0 : r).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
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
    }

    /// <summary>One connected run of edges, in order, each starting where the one before ends: where it starts, which way it
    /// goes and whether it closes are all settled.</summary>
    public sealed class Course(System.Collections.Generic.IReadOnlyList<Stretch> stretches, bool closed, double offset = 0)
    {
        public System.Collections.Generic.IReadOnlyList<Stretch> Stretches { get; } = stretches;

        public bool Closed { get; } = closed;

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

        /// <summary>How far along it, from its start, a parameter of one of its stretches' curves is.</summary>
        public double DistanceTo(int stretch, double parameter)
        {
            var at = Stretches.Take(stretch).Sum(s => s.Length) + Stretches[stretch].DistanceTo(parameter) - Offset;
            if (Closed)
            {
                at = at < -Level ? at + Length : at;
                at = at > Length - Level ? 0 : at; // its end is its start
            }

            return System.Math.Clamp(at, 0, Length);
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
        }
        else
        {
            throw new Refused("swarf.not-one-curve", "What was given isn't a curve, a sketch or edges.", "Give a curve, a sketch's curves, or edges picked on a solid.");
        }

        return Joined(edges, made, what, reverse);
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
            return new Course(reverse ? Turned() : run, closed);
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
    public static Vector3D Along(object given, string measured, double amount, bool reverse = false)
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
            throw new Refused("swarf.past-the-end", $"The curve is {F(course.Length)} mm long, so {F(s)} mm along it is past its end.",
                "Give a distance no longer than the curve, or measure it as part of the way.");
        }

        return Vector(course.At(System.Math.Min(s, course.Length)));
    }

    private static Vector3D Vector(Point3D p) => new(p.X, p.Y, p.Z);

    /// <summary>One place a curve meets a face: how far along the curve from its start, the point, whether it only touches
    /// the face there, and whether that is at an end of one of the curve's edges.</summary>
    public readonly record struct Met(double Along, Point3D At, bool Touches, bool AtEnd);

    /// <summary>
    /// Every place a course meets a face, in order from its start. A stretch that lies in the face is refused, as it has no
    /// one point there; a join of two edges on the face, which each edge meets, is one place.
    /// </summary>
    public static System.Collections.Generic.IReadOnlyList<Met> Meetings(Course course, Face face)
    {
        var found = new System.Collections.Generic.List<Met>();
        for (var k = 0; k < course.Stretches.Count; k++)
        {
            var meetings = Warned.Kept(ReferencePoints.Intersections(course.Stretches[k].Edge, face, new Kerf.Measurement.MeetingOptions { StretchLength = Touching })).Value;
            foreach (var m in meetings)
            {
                if (m.Kind == Kerf.Measurement.MeetingKind.Stretch)
                {
                    throw new Refused("swarf.edge-in-face", $"The curve lies in the face from {P(m.Start.Point)} to {P(m.End.Point)}, so there is no one point where it meets it.",
                        "Pick a face the curve passes through, or use Point along a curve for a point on the curve.");
                }

                found.Add(new Met(course.DistanceTo(k, m.Point.Parameter), m.Point.Point, m.Kind == Kerf.Measurement.MeetingKind.Touch, m.Flags.HasFlag(Kerf.Measurement.MeetingFlags.AtEdgeEnd)));
            }
        }

        var places = new System.Collections.Generic.List<Met>();
        foreach (var met in found.OrderBy(m => m.Along))
        {
            if (!places.Any(p => p.AtEnd && met.AtEnd && p.At.DistanceTo(met.At) < Join))
            {
                places.Add(met);
            }
        }

        return places;
    }

    /// <summary>The point where a curve meets a face, as the node gives it, keeping what it would warn of where the exported
    /// code runs (<see cref="Warned"/>).</summary>
    public static Vector3D Meeting(object given, object face, string which, double number = 1)
    {
        var (at, doubt) = Chosen(given, face, which, number);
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
    public static (Vector3D At, string? Doubt) Chosen(object given, object face, string which, double number)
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

        var chosen = which switch { "last" => places[^1], "number" => places[(int)number - 1], _ => places[0] };
        return (Vector(chosen.At), chosen.Touches && !chosen.AtEnd
            ? $"The curve only touches the face at {P(chosen.At)}, and doesn't pass through it: a small change to either may leave no point there."
            : null);
    }
    // </exported>
}
