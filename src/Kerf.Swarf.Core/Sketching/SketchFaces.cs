// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever a sketch's Faces from is Every closed path: so the app and the exported code keep
// the same regions as faces by the very same code. It names nothing outside Kerf, System, System.Linq and Swarf's own
// Refused (written into the exported code too), so it reads alike in both places.

using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A sketch's <b>Faces from</b> (C20, draft 32, proposed 23 November 2026): which of the regions its curves enclose
/// (Kerf's FindRegions) are its faces. <b>Every region</b>, as a sketch always was: each one. <b>Every closed path</b>: a
/// closed curve inside another is a hole, one inside that a face again.
/// <para>
/// Every closed path is decided from the sketch's own loops and Kerf's regions, never by a ray through sampled points. The
/// curves' ends are put together within <see cref="Meets"/>, the one tolerance for ends that meet (the importer's own,
/// <c>DrawingSketch.Closes</c>); a point where more than two meet is a branch, refused, naming the curves and the place. Where
/// none branches, runs of curves back to their start are loops (each made Kerf's face from its curves with their ends made
/// exactly one point, after a test that it doesn't cross itself), and runs that end where no other curve does are open
/// paths. Every region Kerf finds must be bounded by loops alone: one beside an open path is refused, naming the place and,
/// where an outline nearly closes, the gap (the review: Kerf's regions closed a gap of a thousandth that the loops didn't,
/// and the plate went without a word). A region is kept where a point well inside it lies inside an odd number of loops,
/// by Kerf's own point-in-face, each loop tried only where its box holds the point. Whatever Kerf throws on the way is a
/// coded refusal, never an exception a maker reads.
/// </para>
/// </summary>
public static class SketchFaces
{
    // <exported>
    /// <summary>Every closed path, where the sketch's closed paths branch: more than two curve ends meet at one point.</summary>
    public const string Branches = "swarf.sketch-paths-branch";

    /// <summary>Every closed path, where a closed path crosses itself, so it has no inside to count.</summary>
    public const string CrossesItself = "swarf.sketch-path-crosses-itself";

    /// <summary>Every closed path, where a region is too thin for any point of it to be told inside or outside surely.</summary>
    public const string TooThin = "swarf.sketch-face-too-thin";

    /// <summary>Every closed path, where a region is bounded by an open path: an outline that doesn't close, or an open
    /// curve that divides a face.</summary>
    public const string NotClosed = "swarf.sketch-path-not-closed";

    /// <summary>Every closed path, where Kerf couldn't make a loop's face or judge a region: refused, never thrown.</summary>
    public const string Failed = "swarf.sketch-faces-failed";

    /// <summary>How near two curve ends are to be one point, everywhere a sketch's ends meet: the drawing importer's own
    /// (its paths are joined within it).</summary>
    /// <remarks>Measured as a point's distance to an edge, which Kerf solves on the curve and never leaves unproved
    /// (its <c>measurement.distance-unproven</c> is of a face searched only so far); so this file needs no proof of it, and
    /// names nothing more than it did.</remarks>
    public const double Meets = 1e-6;

    // How near ends Kerf's FindRegions joins by itself: each vertex's tolerance, 1e-7 for curves Kerf makes.
    private const double KerfJoins = 1e-7;

    /// <summary>
    /// Of a sketch's regions (Kerf's FindRegions of its curves), those Every closed path keeps: inside an odd number of its
    /// closed loops. <paramref name="curves"/> are the curves the regions were made of (all that aren't construction), by
    /// the names the sketch gives them. Throws <see cref="Refused"/>, naming the place, where that can't be said.
    /// </summary>
    public static Sketch Nested(Sketch regions, System.Collections.Generic.IEnumerable<(string Name, IShape Curve)> curves)
    {
        var named = new System.Collections.Generic.List<(string Name, Edge Edge)>();
        foreach (var (name, curve) in curves)
        {
            foreach (var e in curve.AsShape().Edges())
            {
                named.Add((name, e));
            }
        }

        if (named.Count == 0)
        {
            return regions;
        }

        string where = "the sketch";
        try
        {
            var (loops, open, moved) = Loops(named);
            // Kerf's regions join ends within its own vertices' tolerance (about 2e-7), finer than Meets: where the loops
            // joined ends Kerf's didn't, the regions are made again of the curves as joined, so a corner open by 5e-7 is
            // closed for both alike, never a loop that has no region (the review: a square open so by 5e-7 threw).
            var found = moved
                ? Warned.Kept(Kerf.Modeling.Operations.FindRegions(loops.SelectMany(l => l).Select(l => (IShape)l.Edge).Concat(open.SelectMany(o => o.Edges).Select(e => (IShape)e.Edge)))) is var again && again.TryGetValue(out var joined)
                    ? joined.Faces() : []
                : regions.Faces();
            // An outline left open by a hair (its ends a hundredth of its size apart or less) is refused, saying so, whether or
            // not Kerf's regions closed it: else the hole inside it would quietly be the face, and the plate nothing.
            foreach (var path in open)
            {
                if (Nearly(path))
                {
                    throw NotClosedAt(path);
                }
            }

            if (found.Count == 0)
            {
                return new Sketch(System.Array.Empty<Shape>());
            }

            var faces = new System.Collections.Generic.List<(Face Face, (double X0, double Y0, double X1, double Y1) Box)>();
            foreach (var loop in loops)
            {
                var start = loop[0].Edge.PositionAt(0);
                where = "the closed path starting at " + Place(start.X, start.Y);
                if (CrossingOf(loop) is { } crossing)
                {
                    throw new Refused(CrossesItself,
                        $"Every closed path needs each closed path to go round once without crossing itself, and {Names(loop.Select(l => l.Name))} cross themselves at {Place(crossing.X, crossing.Y)}, so they have no inside to count.",
                        "Move the curves apart where they cross, or choose Every region.");
                }

                var face = Warned.Kept(global::Kerf.Construction.ShapeFactory.FromWire(Warned.Kept(global::Kerf.Construction.ShapeFactory.FromEdgesInAnyOrder(loop.Select(l => l.Edge))).Value, planarOnly: true, fix: true)).Value;
                var b = Boxes.Of((Shape)face).Box;
                faces.Add((face, (b.Minimum.X, b.Minimum.Y, b.Maximum.X, b.Maximum.Y)));
            }

            // Every region bounded by loops alone: an edge of one that lies on no loop lies on an open path.
            var loopEdges = loops.SelectMany(l => l).Select(l => (l.Edge, Box: Bounds(l.Edge))).ToList();
            var openEdges = open.SelectMany(o => o.Edges.Select(e => (Open: o, e.Edge, Box: Bounds(e.Edge)))).ToList();
            var kept = new System.Collections.Generic.List<Shape>();
            foreach (var region in found)
            {
                where = "a face near " + Middle(region);
                foreach (var edge in ((Shape)region).Edges())
                {
                    var m = edge.PositionAt(0.5);
                    if (!loopEdges.Any(l => Holds(l.Box, m) && ((Shape)l.Edge).DistanceTo(m) <= Meets) &&
                        openEdges.FirstOrDefault(o => Holds(o.Box, m) && ((Shape)o.Edge).DistanceTo(m) <= Meets) is { Open: { } path })
                    {
                        throw NotClosedAt(path);
                    }
                }

                var (x, y) = WellInside(region);
                var p = new Point3D(x, y, 0);
                var inside = 0;
                foreach (var (face, (x0, y0, x1, y1)) in faces)
                {
                    if (x >= x0 && x <= x1 && y >= y0 && y <= y1 && face.IsInside(p, 1e-9))
                    {
                        inside++;
                    }
                }

                if (inside % 2 == 1)
                {
                    kept.Add(region);
                }
            }

            return new Sketch(kept);
        }
        catch (System.Exception e) when (KerfFaults.Catches(e, asWas: false, out var threw) && KerfFaults.Threw(e, asWas: true) == threw)
        {
            // Only Kerf's refusal is said as Kerf failing there, with a way round it (C10): a bug in Kerf ends the work as
            // Kerf's (KerfFaulted), and Swarf's own (a refusal of its own, a fault in its own code here), or one whose fault
            // can't be told, isn't caught, so it is said as what it is. So is an argument exception Kerf doesn't mark (where
            // Threw with asWas differs): its frames call it a bug, but Kerf's upper layers refuse sizes so, so it goes on to
            // the evaluator, which says it as Swarf's or Kerf's, to report, as the search for a pick's rule does.
            KerfFaults.Caught(e, threw, "to work out by Every closed path which areas of a sketch are faces, at " + where);
            throw new Refused(Failed,
                $"Swarf couldn't work out by Every closed path which areas are faces at {where}: Kerf failed there.",
                "Choose Every region, or redraw the curves there.") { Detail = e.Message };
        }
    }

    /// <summary>A sketch's curves as paths: its closed loops, each its curves in order round it, and its open paths.</summary>
    public sealed record Paths(System.Collections.Generic.List<System.Collections.Generic.List<(string Name, Edge Edge)>> Loops, System.Collections.Generic.List<OpenPath> Open, bool Moved);

    /// <summary>An open path: its curves, end to end, and its two ends that meet no other curve.</summary>
    public sealed record OpenPath(System.Collections.Generic.IReadOnlyList<(string Name, Edge Edge)> Edges, Point3D From, Point3D To);

    /// <summary>
    /// The closed loops some curves make, each its curves in order round it, their ends made exactly one point where they
    /// meet within <see cref="Meets"/> (a circle or an ellipse alone a loop); and the open paths, whose ends meet no other.
    /// Throws <see cref="Refused"/> where more than two ends meet at one point, naming the curves.
    /// </summary>
    public static Paths Loops(System.Collections.Generic.IReadOnlyList<(string Name, Edge Edge)> edges)
    {
        var loops = new System.Collections.Generic.List<System.Collections.Generic.List<(string Name, Edge Edge)>>();
        var opens = new System.Collections.Generic.List<OpenPath>();
        // Each end to a point: within Meets of a point already placed, else a point of its own. A grid of that size finds the
        // near ones, so this costs no more than the ends.
        var points = new System.Collections.Generic.List<Point3D>();
        var grid = new System.Collections.Generic.Dictionary<(long, long), System.Collections.Generic.List<int>>();
        int PointOf(Point3D q)
        {
            var (kx, ky) = ((long)Math.Floor(q.X / Meets), (long)Math.Floor(q.Y / Meets));
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    if (grid.TryGetValue((kx + dx, ky + dy), out var near))
                    {
                        foreach (var i in near)
                        {
                            if (Math.Abs(points[i].X - q.X) <= Meets && Math.Abs(points[i].Y - q.Y) <= Meets)
                            {
                                return i;
                            }
                        }
                    }
                }
            }

            points.Add(q);
            if (!grid.TryGetValue((kx, ky), out var cell))
            {
                grid[(kx, ky)] = cell = [];
            }

            cell.Add(points.Count - 1);
            return points.Count - 1;
        }

        var ends = new System.Collections.Generic.List<(string Name, Edge Edge, int A, int B)>();
        foreach (var (name, e) in edges)
        {
            var (s, t) = (e.PositionAt(0), e.PositionAt(1));
            if (Math.Abs(s.X - t.X) <= Meets && Math.Abs(s.Y - t.Y) <= Meets)
            {
                loops.Add([(name, e)]); // closed by itself
                continue;
            }

            ends.Add((name, e, PointOf(s), PointOf(t)));
        }

        var at = new System.Collections.Generic.List<int>[points.Count];
        for (var k = 0; k < ends.Count; k++)
        {
            (at[ends[k].A] ??= []).Add(k);
            (at[ends[k].B] ??= []).Add(k);
        }

        for (var i = 0; i < points.Count; i++)
        {
            if (at[i] is { Count: > 2 } meeting)
            {
                // Two drawn along each other: the same two points, the same middle.
                var along = meeting.SelectMany(j => meeting.Where(k => k > j && Same(ends[j], ends[k])).Select(k => (ends[j].Name, ends[k].Name))).FirstOrDefault();
                var said = along.Item1 is { } first
                    ? $"{first} and {along.Item2} lie along each other, so {meeting.Count} ends meet at {Place(points[i].X, points[i].Y)} ({Names(meeting.Select(j => ends[j].Name))})"
                    : $"{meeting.Count} ends meet at {Place(points[i].X, points[i].Y)}: {Names(meeting.Select(j => ends[j].Name))} end there";
                throw new Refused(Branches,
                    $"Every closed path needs each curve's end to meet exactly one other, and {said}, so which side is inside means nothing there.",
                    along.Item1 is not null ? "Delete one of the two, or choose Every region." : "End the curves that branch elsewhere, make one of them construction, or choose Every region.");
            }
        }

        // Each curve with its ends exactly at its points, so a loop joined within Meets closes exactly; whether any moved
        // further than Kerf's regions join ends themselves (1e-7 each end's), so that they must be made again.
        var moved = false;
        (string Name, Edge Edge) Joined(int k)
        {
            var (edge, a, b) = (ends[k].Edge, points[ends[k].A], points[ends[k].B]);
            moved |= Distance(edge.PositionAt(0), a) > KerfJoins || Distance(edge.PositionAt(1), b) > KerfJoins;
            return (ends[k].Name, Ended(edge, a, b));
        }

        // Walk each run of curves from point to point: back where it began, a loop; ending at a point only it reaches, open.
        var walked = new bool[ends.Count];
        for (var k = 0; k < ends.Count; k++)
        {
            if (walked[k])
            {
                continue;
            }

            var run = new System.Collections.Generic.List<int>();
            var stops = new System.Collections.Generic.List<int>();
            foreach (var from in new[] { ends[k].A, ends[k].B })
            {
                var (edge, here) = (k, from);
                while (true)
                {
                    if (!walked[edge])
                    {
                        walked[edge] = true;
                        run.Add(edge);
                    }

                    var next = at[here].FirstOrDefault(j => j != edge && !walked[j], -1);
                    if (next < 0)
                    {
                        if (at[here].Count < 2)
                        {
                            stops.Add(here);
                        }

                        break;
                    }

                    (edge, here) = (next, ends[next].A == here ? ends[next].B : ends[next].A);
                }
            }

            if (stops.Count == 0)
            {
                loops.Add([.. run.Select(Joined)]);
            }
            else
            {
                opens.Add(new OpenPath([.. run.Select(j => (ends[j].Name, ends[j].Edge))], points[stops[0]], points[stops[^1]]));
            }
        }

        return new Paths(loops, opens, moved);

        bool Same((string Name, Edge Edge, int A, int B) x, (string Name, Edge Edge, int A, int B) y)
        {
            if (!((x.A == y.A && x.B == y.B) || (x.A == y.B && x.B == y.A)))
            {
                return false;
            }

            var (p, q) = (x.Edge.PositionAt(0.5), y.Edge.PositionAt(0.5));
            return Math.Abs(p.X - q.X) <= Meets && Math.Abs(p.Y - q.Y) <= Meets;
        }
    }

    // A curve with its ends moved exactly to the points given (each within Meets of where it was): a line, an arc, a Bézier
    // or a B-spline made again so; any other kind as it was.
    private static Edge Ended(Edge edge, Point3D start, Point3D end)
    {
        var (s, t) = (edge.PositionAt(0), edge.PositionAt(1));
        if (Distance(s, start) == 0 && Distance(t, end) == 0)
        {
            return edge;
        }

        var curve = edge.AsCurve();
        var (u0, u1) = (curve.Range.Minimum, curve.Range.Maximum);
        // The curve's own start is the edge's start or its end, as the edge runs along it or against it.
        var forward = Distance(curve.Evaluate(u0), s) <= Distance(curve.Evaluate(u0), t);
        var (first, last) = forward ? (start, end) : (end, start);
        if (curve.TryGetLine(out _))
        {
            return Warned.Kept(global::Kerf.Construction.ShapeFactory.Line(first, last)).Value;
        }

        if (curve.TryGetCircle(out _))
        {
            return new ThreePointArc(first, curve.Evaluate(0.5 * (u0 + u1)), last).Edge;
        }

        if (curve.TryGetBezier(out var bezier) && u0 <= bezier.FirstParameter && u1 >= bezier.LastParameter)
        {
            var poles = bezier.ControlPoints.ToArray();
            (poles[0], poles[^1]) = (first, last);
            return new Bezier(poles, bezier.IsRational ? [.. bezier.Weights] : null).Edge;
        }

        if (curve.TryGetBSpline(out var spline) && !spline.IsPeriodic && u0 <= spline.FirstParameter && u1 >= spline.LastParameter)
        {
            var poles = spline.ControlPoints.ToArray();
            (poles[0], poles[^1]) = (first, last);
            return new BSpline(poles, spline.KnotSequence, spline.Degree, spline.IsRational ? [.. spline.Weights] : null).Edge;
        }

        return edge;
    }

    // Where a loop crosses itself, if it does: its curves as Kerf's points along them, a segment of one curve against those of
    // the others (and of the same curve, past its neighbours), found by a grid; none where they only meet end to end.
    private static Point3D? CrossingOf(System.Collections.Generic.IReadOnlyList<(string Name, Edge Edge)> loop)
    {
        var segments = new System.Collections.Generic.List<(Point3D A, Point3D B, int Curve, int Index, int Count)>();
        var size = 1.0;
        foreach (var (_, e) in loop)
        {
            var b = Boxes.Of((Shape)e).Box;
            size = Math.Max(size, Math.Max(b.Maximum.X - b.Minimum.X, b.Maximum.Y - b.Minimum.Y));
        }

        for (var c = 0; c < loop.Count; c++)
        {
            var points = loop[c].Edge.Positions(size * 1e-4);
            for (var i = 0; i + 1 < points.Count; i++)
            {
                segments.Add((points[i], points[i + 1], c, i, points.Count - 1));
            }
        }

        var cell = size / Math.Max(1, Math.Sqrt(segments.Count));
        var grid = new System.Collections.Generic.Dictionary<(long, long), System.Collections.Generic.List<int>>();
        for (var k = 0; k < segments.Count; k++)
        {
            var (a, b, _, _, _) = segments[k];
            for (var x = (long)Math.Floor(Math.Min(a.X, b.X) / cell); x <= (long)Math.Floor(Math.Max(a.X, b.X) / cell); x++)
            {
                for (var y = (long)Math.Floor(Math.Min(a.Y, b.Y) / cell); y <= (long)Math.Floor(Math.Max(a.Y, b.Y) / cell); y++)
                {
                    if (!grid.TryGetValue((x, y), out var list))
                    {
                        grid[(x, y)] = list = [];
                    }

                    foreach (var j in list)
                    {
                        if (Crosses(segments[j], segments[k], loop.Count) is { } at)
                        {
                            return at;
                        }
                    }

                    list.Add(k);
                }
            }
        }

        return null;

        static Point3D? Crosses((Point3D A, Point3D B, int Curve, int Index, int Count) s, (Point3D A, Point3D B, int Curve, int Index, int Count) t, int curves)
        {
            // Neighbours along one curve, and the ends where one curve meets the next, touch without crossing.
            if (s.Curve == t.Curve && Math.Abs(s.Index - t.Index) <= 1)
            {
                return null;
            }

            static double Turn(Point3D o, Point3D p, Point3D q) => ((p.X - o.X) * (q.Y - o.Y)) - ((p.Y - o.Y) * (q.X - o.X));
            var scale = Math.Max(Distance(s.A, s.B), Distance(t.A, t.B));
            var e = 1e-9 * scale * scale;
            var (d1, d2, d3, d4) = (Turn(t.A, t.B, s.A), Turn(t.A, t.B, s.B), Turn(s.A, s.B, t.A), Turn(s.A, s.B, t.B));
            if (!((d1 > e && d2 < -e) || (d1 < -e && d2 > e)) || !((d3 > e && d4 < -e) || (d3 < -e && d4 > e)))
            {
                return null;
            }

            var r = d1 / (d1 - d2);
            return new Point3D(s.A.X + (r * (s.B.X - s.A.X)), s.A.Y + (r * (s.B.Y - s.A.Y)), 0);
        }
    }

    // Whether an open path all but closes: its ends a hundredth of its size apart or less.
    private static bool Nearly(OpenPath path)
    {
        var box = path.Edges.Select(e => Boxes.Of((Shape)e.Edge).Box).ToList();
        var size = Math.Max(box.Max(b => b.Maximum.X) - box.Min(b => b.Minimum.X), box.Max(b => b.Maximum.Y) - box.Min(b => b.Minimum.Y));
        return Distance(path.From, path.To) <= 0.01 * Math.Max(size, 1e-9);
    }

    private static Refused NotClosedAt(OpenPath path)
    {
        var gap = Distance(path.From, path.To);
        var names = Names(path.Edges.Select(e => e.Name));
        return Nearly(path)
            ? new Refused(NotClosed,
                $"Every closed path needs each outline closed, and the one of {names} isn't: its ends at {Place((path.From.X + path.To.X) / 2, (path.From.Y + path.To.Y) / 2)} are {Length(gap)} mm apart, {(/*<*/Values.InWords.Plain(/*>*/Length(gap)/*<*/)/*>*/ == /*<*/Values.InWords.Plain(/*>*/Length(Meets)/*<*/)/*>*/ ? "just " : "")}more than a sketch joins ({Length(Meets)} mm), so the face it bounds can't be told inside or out.",
                "Close it (join the ends, or drag one onto the other), or choose Every region.")
            : new Refused(NotClosed,
                $"Every closed path needs every face bounded by closed paths, and {names} is an open path (its ends at {Place(path.From.X, path.From.Y)} and {Place(path.To.X, path.To.Y)} meet no other curve's end, so it closes no path, even where an end is held on a curve) that bounds a face.",
                "Make it construction, close it, or choose Every region.");
    }

    /// <summary>
    /// A point well inside a face: inside it, and further from its edges than the test of a point against a loop can blur.
    /// Points stepped in from the middle of each edge first, ever closer, then the middles of the largest triangles of Kerf's
    /// mesh; where none is, the face is too thin to judge, and that is refused, naming where it is. The mesh comes last as it
    /// is dear: a plate's face with 1,600 holes took Kerf 8 s to mesh (the second review's plate, 12.5 s in all).
    /// </summary>
    public static (double X, double Y) WellInside(Face face)
    {
        var shape = (Shape)face;
        var edges = shape.Edges().Select(e => (Edge: e, Box: Bounds(e))).ToList();
        var box = Boxes.Of(shape).Box;
        var size = Math.Max(1e-9, Math.Max(box.Maximum.X - box.Minimum.X, box.Maximum.Y - box.Minimum.Y));
        // How finely Kerf is asked: 1e-12, or on a face metres across no finer than its figures go, where Kerf can't finish.
        var fine = Math.Max(1e-12, size * 1e-14);
        bool Good(double x, double y, double margin)
        {
            var p = new Point3D(x, y, 0);
            // Only the edges whose boxes come within the margin can be within it.
            return face.IsInside(p, fine) &&
                   !edges.Any(e => x >= e.Box.X0 - margin && x <= e.Box.X1 + margin && y >= e.Box.Y0 - margin && y <= e.Box.Y1 + margin && ((Shape)e.Edge).DistanceTo(p) <= margin);
        }

        foreach (var (e, _) in edges.Take(16))
        {
            var (m, a, b) = (e.PositionAt(0.5), e.PositionAt(0.49), e.PositionAt(0.51));
            var (tx, ty) = (b.X - a.X, b.Y - a.Y);
            var length = Math.Sqrt((tx * tx) + (ty * ty));
            if (length == 0)
            {
                continue;
            }

            var (nx, ny) = (-ty / length, tx / length);
            for (var k = 2; k <= 9; k++)
            {
                var step = size * Math.Pow(10, -k);
                foreach (var side in new[] { 1.0, -1.0 })
                {
                    var (x, y) = (m.X + (side * step * nx), m.Y + (side * step * ny));
                    if (Good(x, y, Math.Max(1e-7, step / 4)))
                    {
                        return (x, y);
                    }
                }
            }
        }

        // A face Kerf can't mesh fails (meshing.failed, from Kerf 0.10.0-offline.22) where it gave no triangles: no point
        // well inside it is had from its mesh either, so it is said as one too thin to tell, by the one rule for what Kerf
        // throws (C10): a bug in Kerf ends the work as Kerf's.
        Kerf.Modeling.ViewerMesh mesh;
        try
        {
            mesh = shape.Triangulate();
        }
        catch (System.Exception e) when (KerfFaults.Catches(e, asWas: false, out var threw))
        {
            KerfFaults.Caught(e, threw, "a face's mesh, for a point well inside it");
            throw new Refused(TooThin,
                $"A face near {Middle(face)} couldn't be meshed by Kerf, so Swarf can't tell surely which closed paths it is inside, and Every closed path can't say whether it is a face.",
                "Make it wider, or choose Every region.");
        }

        var triangles = new System.Collections.Generic.List<(double Area, double X, double Y)>();
        foreach (var f in mesh.Faces)
        {
            var p = f.NodePositions.Span;
            var t = f.Triangles.Span;
            for (var i = 0; i + 2 < t.Length; i += 3)
            {
                var (ax, ay) = (p[3 * t[i]], p[(3 * t[i]) + 1]);
                var (cx, cy) = (p[3 * t[i + 1]], p[(3 * t[i + 1]) + 1]);
                var (dx, dy) = (p[3 * t[i + 2]], p[(3 * t[i + 2]) + 1]);
                triangles.Add((Math.Abs(((cx - ax) * (dy - ay)) - ((cy - ay) * (dx - ax))), (ax + cx + dx) / 3, (ay + cy + dy) / 3));
            }
        }

        foreach (var (_, x, y) in triangles.OrderByDescending(t => t.Area).Take(12))
        {
            if (Good(x, y, 1e-7))
            {
                return (x, y);
            }
        }

        throw new Refused(TooThin,
            $"A face near {Middle(face)} is too thin for Swarf to tell surely which closed paths it is inside, so Every closed path can't say whether it is a face.",
            "Make it wider, or choose Every region.");
    }

    private static (double X0, double Y0, double X1, double Y1) Bounds(Edge e)
    {
        var b = Boxes.Of((Shape)e).Box;
        return (b.Minimum.X, b.Minimum.Y, b.Maximum.X, b.Maximum.Y);
    }

    private static bool Holds((double X0, double Y0, double X1, double Y1) b, Point3D p) =>
        p.X >= b.X0 - Meets && p.X <= b.X1 + Meets && p.Y >= b.Y0 - Meets && p.Y <= b.Y1 + Meets;

    private static double Distance(Point3D a, Point3D b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    private static string Middle(Face face)
    {
        var c = Boxes.Of((Shape)face).Box;
        return Place((c.Minimum.X + c.Maximum.X) / 2, (c.Minimum.Y + c.Maximum.Y) / 2);
    }

    // Names in words, each once, in the order met: "line3, line7 and arc2".
    private static string Names(System.Collections.Generic.IEnumerable<string> names)
    {
        var list = names.Distinct(System.StringComparer.Ordinal).ToList();
        return list.Count switch
        {
            0 => "the curves",
            1 => list[0],
            _ => string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1],
        };
    }

    private static string Length(double x) => /*<*/Values.InWords.Figure(x, /*>*/x.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)/*<*/)/*>*/;

    private static string Place(double x, double y) =>
        "(" + /*<*/Values.InWords.Figure(x, /*>*/(Math.Round(x, 3) + 0.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 3)/*>*/ + ", " +
        /*<*/Values.InWords.Figure(y, /*>*/(Math.Round(y, 3) + 0.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 3)/*>*/ + ") mm";
    // </exported>
}
