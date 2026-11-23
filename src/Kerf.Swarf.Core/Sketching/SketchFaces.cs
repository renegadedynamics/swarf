// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever a sketch's Faces from is Every closed path: so the app and the exported code keep
// the same regions as faces by the very same code. It names nothing outside Kerf, System, System.Linq and Swarf's own
// Refused (written into the exported code too), so it reads alike in both places.

using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A sketch's <b>Faces from</b> (C20, draft 32, proposed 23 November 2026): which of the regions its curves enclose
/// (Kerf's MakeRegions) are its faces. <b>Every region</b>, as a sketch always was: each one. <b>Every closed path</b>: a
/// closed curve inside another is a hole, one inside that a face again.
/// <para>
/// Every closed path is decided from the sketch's own loops and Kerf's regions, never by a ray through sampled points (the
/// review of 23 November 2026: a circle's sampled polygon that didn't quite close counted three times, and a face went
/// without a word). The curves' ends are put together where they meet; a point where more than two meet is a branch, and
/// Every closed path refuses it, naming the place, as which side of a branch is inside means nothing. Where none branches,
/// the curves are open paths (an end meeting nothing: they divide what they cross, as in any sketch) and closed loops,
/// each made Kerf's face; a region is kept where a point well inside it lies inside an odd number of those faces, by Kerf's
/// own point-in-face. A loop that crosses itself has no inside to count, and is refused, naming where it starts.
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

    /// <summary>How near two curve ends are to be one point: the drawing's own (Kerf's sketch joins them far closer).</summary>
    public const double Meets = 1e-6;

    /// <summary>
    /// Of a sketch's regions (Kerf's MakeRegions of its curves), those Every closed path keeps: inside an odd number of its
    /// closed loops. <paramref name="curves"/> are the curves the regions were made of (all that aren't construction), open
    /// or closed. Throws <see cref="Refused"/> where the closed paths branch, a loop crosses itself, or a region is too
    /// thin to judge, naming the place.
    /// </summary>
    public static Sketch Nested(Sketch regions, System.Collections.Generic.IEnumerable<IShape> curves)
    {
        var edges = curves.SelectMany(c => c.AsShape().Edges()).ToList();
        var found = regions.Faces();
        if (edges.Count == 0 || found.Count == 0)
        {
            return regions;
        }

        var loops = new System.Collections.Generic.List<(Face Face, (double X0, double Y0, double X1, double Y1) Box)>();
        foreach (var loop in Loops(edges))
        {
            var face = Face.Make(Wire.Make(loop));
            if (!((Shape)face).IsValid)
            {
                var at = loop[0].PositionAt(0);
                throw new Refused(CrossesItself,
                    $"Every closed path needs each closed path to go round once without crossing itself, and the one starting at {Place(at.X, at.Y)} crosses itself, so it has no inside to count.",
                    "Move its curves apart where they cross, or choose Every region.");
            }

            var b = ((Shape)face).Bounds();
            loops.Add((face, (b.Min.X, b.Min.Y, b.Max.X, b.Max.Y)));
        }

        var kept = new System.Collections.Generic.List<Shape>();
        foreach (var region in found)
        {
            var (x, y) = WellInside(region);
            var p = new Point3D(x, y, 0);
            var inside = 0;
            foreach (var (face, (x0, y0, x1, y1)) in loops)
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

    /// <summary>
    /// The closed loops some curves make, each its edges in order round it: a closed edge (a circle, an ellipse) alone, or
    /// edges end to end back to where they began. Edges with an end that meets no other are open paths, and in no loop.
    /// Throws <see cref="Refused"/> where more than two ends meet at one point.
    /// </summary>
    public static System.Collections.Generic.List<System.Collections.Generic.List<Edge>> Loops(System.Collections.Generic.IReadOnlyList<Edge> edges)
    {
        var loops = new System.Collections.Generic.List<System.Collections.Generic.List<Edge>>();
        // Each end to a point: the first end within Meets of one already placed, else a point of its own. A grid of that
        // size finds the near ones, so this costs no more than the ends.
        var points = new System.Collections.Generic.List<(double X, double Y)>();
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

            points.Add((q.X, q.Y));
            if (!grid.TryGetValue((kx, ky), out var cell))
            {
                grid[(kx, ky)] = cell = [];
            }

            cell.Add(points.Count - 1);
            return points.Count - 1;
        }

        var ends = new System.Collections.Generic.List<(Edge Edge, int A, int B)>();
        foreach (var e in edges)
        {
            var (s, t) = (e.PositionAt(0), e.PositionAt(1));
            if (Math.Abs(s.X - t.X) <= Meets && Math.Abs(s.Y - t.Y) <= Meets)
            {
                loops.Add([e]); // closed by itself
                continue;
            }

            ends.Add((e, PointOf(s), PointOf(t)));
        }

        var meeting = new int[points.Count];
        foreach (var (_, a, b) in ends)
        {
            meeting[a]++;
            meeting[b]++;
        }

        for (var i = 0; i < points.Count; i++)
        {
            if (meeting[i] > 2)
            {
                throw new Refused(Branches,
                    $"Every closed path needs each curve's end to meet exactly one other, and {meeting[i]} ends meet at {Place(points[i].X, points[i].Y)}, so which side is inside means nothing there.",
                    "End the curves that branch elsewhere, make one of them construction, or choose Every region.");
            }
        }

        // Walk each run of edges from point to point: back where it began, a loop; ending at a point only it reaches, open.
        var at = new System.Collections.Generic.List<int>[points.Count];
        for (var k = 0; k < ends.Count; k++)
        {
            (at[ends[k].A] ??= []).Add(k);
            (at[ends[k].B] ??= []).Add(k);
        }

        var walked = new bool[ends.Count];
        for (var k = 0; k < ends.Count; k++)
        {
            if (walked[k])
            {
                continue;
            }

            var run = new System.Collections.Generic.List<Edge>();
            var closed = true;
            // Out from k's first end, then from its second, collecting the run.
            foreach (var from in new[] { ends[k].A, ends[k].B })
            {
                var (edge, here) = (k, from);
                while (true)
                {
                    if (!walked[edge])
                    {
                        walked[edge] = true;
                        run.Add(ends[edge].Edge);
                    }

                    var next = at[here].FirstOrDefault(j => j != edge && !walked[j], -1);
                    if (next < 0)
                    {
                        if (meeting[here] < 2)
                        {
                            closed = false;
                        }

                        break;
                    }

                    (edge, here) = (next, ends[next].A == here ? ends[next].B : ends[next].A);
                }
            }

            if (closed)
            {
                loops.Add(run);
            }
        }

        return loops;
    }

    /// <summary>
    /// A point well inside a face: inside it, and further from its edges than the test of a point against a loop can blur.
    /// The middles of the largest triangles of Kerf's mesh first, then points stepped in from the middle of each edge, ever
    /// closer; where none is, the face is too thin to judge, and that is refused, naming where it is.
    /// </summary>
    public static (double X, double Y) WellInside(Face face)
    {
        var shape = (Shape)face;
        var edges = shape.Edges().ToList();
        var box = shape.Bounds();
        var size = Math.Max(1e-9, Math.Max(box.Max.X - box.Min.X, box.Max.Y - box.Min.Y));
        bool Good(double x, double y, double margin)
        {
            var p = new Point3D(x, y, 0);
            return face.IsInside(p, 1e-12) && edges.Min(e => ((Shape)e).DistanceTo(p)) > margin;
        }

        var mesh = shape.Triangulate();
        var triangles = new System.Collections.Generic.List<(double Area, double X, double Y)>();
        foreach (var f in mesh.Faces)
        {
            var p = f.Positions.Span;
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

        foreach (var e in edges.Take(16))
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

        var c = shape.Bounds();
        throw new Refused(TooThin,
            $"A face near {Place((c.Min.X + c.Max.X) / 2, (c.Min.Y + c.Max.Y) / 2)} is too thin for Swarf to tell surely which closed paths it is inside, so Every closed path can't say whether it is a face.",
            "Make it wider, or choose Every region.");
    }

    private static string Place(double x, double y) =>
        "(" + Math.Round(x, 3).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ", " +
        Math.Round(y, 3).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ")";
    // </exported>
}
