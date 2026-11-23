// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever a sketch's Faces from is Every closed path: so the app and the exported code keep
// the same regions as faces by the very same code. It names nothing outside Kerf, System and System.Linq, so it reads
// alike in both places.

using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A sketch's <b>Faces from</b> (C20, draft 32, proposed 23 November 2026): which of the regions its curves enclose
/// (Kerf's MakeRegions) are its faces. <b>Every region</b>, as a sketch always was: each one. <b>Every closed path</b>, as
/// a cutter reads an outline and an imported drawing's Every closed path nests its loops: a closed curve inside another is
/// a hole, one inside that a face again; that is, a region is a face where a ray from inside it crosses the sketch's closed
/// curves an odd number of times (the even-odd rule), every closed curve counted, so two drawn along each other count twice.
/// </summary>
public static class SketchFaces
{
    // <exported>
    /// <summary>
    /// The regions a sketch's closed curves enclose kept by the even-odd rule: each region whose point inside it (the middle
    /// of the largest triangle of Kerf's mesh of it) a ray to the right of crosses the closed curves an odd number of
    /// times. The curves are taken as Kerf's points along them, within a hundred-thousandth of their size of the curve;
    /// open curves, which enclose nothing, aren't given.
    /// </summary>
    public static Sketch EvenOdd(Sketch regions, System.Collections.Generic.IEnumerable<IShape> closed)
    {
        var curves = closed.Select(c => c.AsShape()).ToList();
        if (curves.Count == 0)
        {
            return regions;
        }

        var size = 1.0;
        foreach (var c in curves)
        {
            var b = c.Bounds();
            size = Math.Max(size, Math.Max(b.Max.X - b.Min.X, b.Max.Y - b.Min.Y));
        }

        var lines = new System.Collections.Generic.List<Point3D[]>();
        foreach (var c in curves)
        {
            foreach (var e in c.Edges())
            {
                lines.Add([.. e.Positions(size * 1e-5)]);
            }
        }

        var kept = new System.Collections.Generic.List<Shape>();
        foreach (var face in regions.Faces())
        {
            var (x, y) = InsideOf(face);
            var crossed = 0;
            foreach (var line in lines)
            {
                for (var i = 0; i + 1 < line.Length; i++)
                {
                    var (a, b) = (line[i], line[i + 1]);
                    // Half open, so a ray through a point between two pieces counts it once.
                    if ((a.Y > y) != (b.Y > y) && x < a.X + ((b.X - a.X) * (y - a.Y) / (b.Y - a.Y)))
                    {
                        crossed++;
                    }
                }
            }

            if (crossed % 2 == 1)
            {
                kept.Add(face);
            }
        }

        return new Sketch(kept);
    }

    /// <summary>A point inside a face: the middle of the largest triangle of Kerf's mesh of it.</summary>
    public static (double X, double Y) InsideOf(Face face)
    {
        var mesh = ((Shape)face).Triangulate();
        var (best, bx, by) = (-1.0, 0.0, 0.0);
        foreach (var f in mesh.Faces)
        {
            var p = f.Positions.Span;
            var t = f.Triangles.Span;
            for (var i = 0; i + 2 < t.Length; i += 3)
            {
                var (ax, ay) = (p[3 * t[i]], p[(3 * t[i]) + 1]);
                var (cx, cy) = (p[3 * t[i + 1]], p[(3 * t[i + 1]) + 1]);
                var (dx, dy) = (p[3 * t[i + 2]], p[(3 * t[i + 2]) + 1]);
                var area = Math.Abs(((cx - ax) * (dy - ay)) - ((cy - ay) * (dx - ax)));
                if (area > best)
                {
                    (best, bx, by) = (area, (ax + cx + dx) / 3, (ay + cy + dy) / 3);
                }
            }
        }

        return (bx, by);
    }
    // </exported>
}
