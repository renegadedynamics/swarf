// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever the program makes a solid of a mesh: so the app and the exported code judge a mesh
// sound by the very same code, not two copies that could drift apart. It uses only System, on plain arrays.

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// Whether a mesh's triangles are sound enough to be made a solid, on plain arrays (x, y, z a node; three node numbers a
/// triangle): its edges (open, shared by more than two, wound against their neighbours), its triangles of no area, its
/// separate pieces, the volume it encloses by its winding, and the pairs of triangles that cross each other, found by a
/// grid and bounded in work. <see cref="MeshHealth"/> is made of these, and the exported program's Mesh to solid refuses by
/// them, so the two refuse the same meshes for the same reasons.
/// </summary>
public static class MeshCheck
{
    // <exported>
    /// <summary>The most triangles checked for crossing each other.</summary>
    public const int CrossingLimit = 200_000;

    /// <summary>The most pairs of triangles compared for crossing, and the most places in the grid they are put.</summary>
    public const long MaxCrossingWork = 20_000_000;

    /// <summary>What a mesh's edges and triangles say, counted: open edges and the holes they make, edges of more than two
    /// triangles, edges wound against their neighbours, triangles of no area, separate pieces, and the volume its winding
    /// encloses. Cancellable.</summary>
    public static (int OpenEdges, int Holes, int OverShared, int Flipped, int Degenerate, int Pieces, double SignedVolume) Count(double[] p, int[] t, System.Threading.CancellationToken cancellationToken)
    {
        var nodes = p.Length / 3;
        var count = t.Length / 3;
        // Each undirected edge: how many triangles have it, and the sum of their directions along it (+1 a to b with a < b,
        // -1 b to a), so two triangles wound alike sum to 2 or -2 and two wound against each other to 0. Keyed by a tuple,
        // whose hash mixes the two (a long of the halves hashes to their exclusive or, which collides on a grid).
        var edges = new System.Collections.Generic.Dictionary<(int Lo, int Hi), (int Uses, int Way)>((count * 3 / 2) + 1);
        var pieces = Enumerable.Range(0, nodes).ToArray();
        var degenerate = 0;
        double volume = 0;
        for (var i = 0; i < count; i++)
        {
            if ((i & 0xFFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var (a, b, c) = (t[3 * i], t[(3 * i) + 1], t[(3 * i) + 2]);
            var (ux, uy, uz) = (p[3 * b] - p[3 * a], p[(3 * b) + 1] - p[(3 * a) + 1], p[(3 * b) + 2] - p[(3 * a) + 2]);
            var (vx, vy, vz) = (p[3 * c] - p[3 * a], p[(3 * c) + 1] - p[(3 * a) + 1], p[(3 * c) + 2] - p[(3 * a) + 2]);
            var (cx, cy, cz) = ((uy * vz) - (uz * vy), (uz * vx) - (ux * vz), (ux * vy) - (uy * vx));
            var area = Math.Sqrt((cx * cx) + (cy * cy) + (cz * cz));
            var scale = Math.Sqrt((ux * ux) + (uy * uy) + (uz * uz)) * Math.Sqrt((vx * vx) + (vy * vy) + (vz * vz));
            if (a == b || b == c || a == c || area <= 1e-12 * Math.Max(1, scale))
            {
                degenerate++;
            }

            // The divergence theorem: each triangle with the origin a tetrahedron, signed by its winding.
            volume += ((p[3 * a] * ((p[(3 * b) + 1] * p[(3 * c) + 2]) - (p[(3 * b) + 2] * p[(3 * c) + 1]))) -
                       (p[(3 * a) + 1] * ((p[3 * b] * p[(3 * c) + 2]) - (p[(3 * b) + 2] * p[3 * c]))) +
                       (p[(3 * a) + 2] * ((p[3 * b] * p[(3 * c) + 1]) - (p[(3 * b) + 1] * p[3 * c])))) / 6;
            Add(edges, a, b);
            Add(edges, b, c);
            Add(edges, c, a);
            Join(pieces, a, b);
            Join(pieces, b, c);
        }

        int open = 0, over = 0, flipped = 0;
        var holes = Enumerable.Range(0, nodes).ToArray();
        var onHoles = new System.Collections.Generic.HashSet<int>();
        foreach (var (key, (uses, way)) in edges)
        {
            if (uses == 1)
            {
                open++;
                Join(holes, key.Lo, key.Hi);
                onHoles.Add(key.Lo);
                onHoles.Add(key.Hi);
            }
            else if (uses > 2)
            {
                over++;
            }
            else if (way != 0)
            {
                flipped++;
            }
        }

        var used = new System.Collections.Generic.HashSet<int>(t);
        return (open, onHoles.Select(n => Find(holes, n)).Distinct().Count(), over, flipped, degenerate,
                          used.Select(n => Find(pieces, n)).Distinct().Count(), volume);
    }

    private static void Add(System.Collections.Generic.Dictionary<(int Lo, int Hi), (int Uses, int Way)> edges, int from, int to)
    {
        if (from == to)
        {
            return;
        }

        var (lo, hi, way) = from < to ? (from, to, 1) : (to, from, -1);
        edges[(lo, hi)] = edges.TryGetValue((lo, hi), out var e) ? (e.Uses + 1, e.Way + way) : (1, way);
    }

    private static int Find(int[] parent, int x)
    {
        while (parent[x] != x)
        {
            parent[x] = parent[parent[x]];
            x = parent[x];
        }

        return x;
    }

    private static void Join(int[] parent, int a, int b)
    {
        var (ra, rb) = (Find(parent, a), Find(parent, b));
        if (ra != rb)
        {
            parent[ra] = rb;
        }
    }

    /// <summary>
    /// How many pairs of triangles cross each other, where they share no corner: each triangle's box put in the cells of a
    /// grid it covers, and the pairs in a cell tested once. Null where it isn't checked: more than
    /// <see cref="CrossingLimit"/> triangles, or triangles crowding so (a fan round one corner) that the work would pass
    /// <see cref="MaxCrossingWork"/>. <paramref name="counted"/>, where given, is told the work done (for the tests of the
    /// bound). Cancellable.
    /// </summary>
    public static int? Crossings(double[] p, int[] t, System.Threading.CancellationToken cancellationToken, Action<long>? counted = null)
    {
        var count = t.Length / 3;
        if (count > CrossingLimit)
        {
            return null;
        }

        if (count < 2)
        {
            return 0;
        }

        double[] min = [double.MaxValue, double.MaxValue, double.MaxValue], max = [double.MinValue, double.MinValue, double.MinValue];
        foreach (var n in t)
        {
            for (var k = 0; k < 3; k++)
            {
                min[k] = Math.Min(min[k], p[(3 * n) + k]);
                max[k] = Math.Max(max[k], p[(3 * n) + k]);
            }
        }

        // About one triangle a cell, on average, over the box's volume (or area, for a flat one).
        var extent = Math.Max(max[0] - min[0], Math.Max(max[1] - min[1], max[2] - min[2]));
        var cell = Math.Max(extent / Math.Max(1, Math.Cbrt(count) * 2), 1e-9);
        int Cells(double length) => Math.Clamp((int)Math.Ceiling(length / cell), 1, 512);
        var (nx, ny, nz) = (Cells(max[0] - min[0]), Cells(max[1] - min[1]), Cells(max[2] - min[2]));
        var grid = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<int>>();
        int Index(double v, double lo, int n) => Math.Clamp((int)((v - lo) / cell), 0, n - 1);
        long placed = 0;
        for (var i = 0; i < count; i++)
        {
            var lo = new int[3];
            var hi = new int[3];
            for (var k = 0; k < 3; k++)
            {
                var (a, b, c) = (p[(3 * t[3 * i]) + k], p[(3 * t[(3 * i) + 1]) + k], p[(3 * t[(3 * i) + 2]) + k]);
                var n = k == 0 ? nx : k == 1 ? ny : nz;
                lo[k] = Index(Math.Min(a, Math.Min(b, c)), min[k], n);
                hi[k] = Index(Math.Max(a, Math.Max(b, c)), min[k], n);
            }

            placed += (long)(hi[0] - lo[0] + 1) * (hi[1] - lo[1] + 1) * (hi[2] - lo[2] + 1);
            if (placed > MaxCrossingWork)
            {
                counted?.Invoke(placed);
                return null;
            }

            for (var x = lo[0]; x <= hi[0]; x++)
            {
                for (var y = lo[1]; y <= hi[1]; y++)
                {
                    for (var z = lo[2]; z <= hi[2]; z++)
                    {
                        var key = (((x * ny) + y) * nz) + z;
                        if (!grid.TryGetValue(key, out var list))
                        {
                            grid[key] = list = new System.Collections.Generic.List<int>();
                        }

                        list.Add(i);
                    }
                }
            }
        }

        // How many pairs there are to compare, before any is: past the bound, not checked.
        var pairs = grid.Values.Sum(l => (long)l.Count * (l.Count - 1) / 2);
        counted?.Invoke(placed + grid.Count);
        if (pairs > MaxCrossingWork)
        {
            return null;
        }

        var found = new System.Collections.Generic.HashSet<(int, int)>();
        var tested = 0L;
        foreach (var list in grid.Values)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if ((++tested & 0xFFFF) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                for (var j = i + 1; j < list.Count; j++)
                {
                    var (s, u) = list[i] < list[j] ? (list[i], list[j]) : (list[j], list[i]);
                    if (!found.Contains((s, u)) && !SharesCorner(t, s, u) && Cross(p, t, s, u))
                    {
                        found.Add((s, u));
                    }
                }
            }
        }

        counted?.Invoke(tested);
        return found.Count;
    }

    /// <summary>
    /// Why a mesh can't be made a solid, in words, or null where it can: closed (every edge of two triangles), wound one
    /// way, facing out, no triangle of no area, none crossing another (checked), and one piece: the same
    /// rule a mesh's health judges it sound by.
    /// </summary>
    public static string? Unsound(double[] p, int[] t, System.Threading.CancellationToken cancellationToken)
    {
        var c = Count(p, t, cancellationToken);
        var closed = c.OpenEdges == 0 && c.OverShared == 0;
        if (!closed)
        {
            return c.OpenEdges > 0 ? $"not closed ({c.OpenEdges} open edges)" : $"{c.OverShared} edges shared by more than two triangles";
        }

        if (c.Flipped > 0)
        {
            return $"triangles wound against their neighbours along {c.Flipped} edges (flipped)";
        }

        if (c.SignedVolume < 0)
        {
            return "inside out (every triangle faces in)";
        }

        if (c.Degenerate > 0)
        {
            return $"{c.Degenerate} triangles of no area";
        }

        if (c.Pieces != 1)
        {
            return $"{c.Pieces} separate pieces";
        }

        return Crossings(p, t, cancellationToken) switch
        {
            null => "too many triangles to check whether it crosses itself",
            > 0 and var n => $"crossing itself ({n} pairs of triangles)",
            _ => null,
        };
    }

    private static bool SharesCorner(int[] t, int s, int u)
    {
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                if (t[(3 * s) + i] == t[(3 * u) + j])
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Whether two triangles that share no corner cross: each has corners strictly on both sides of the other's plane (so
    // one only touching the other, a corner or an edge on it, or lying in its plane, doesn't), and the two segments where
    // each meets the other's plane overlap along the line the planes share by more than nothing. At whole-number
    // coordinates the crossing often passes exactly through edges and corners, which a test of an edge through the other's
    // inside misses: this one doesn't.
    private static bool Cross(double[] p, int[] t, int s, int u)
    {
        double[] P(int tri, int corner) => [p[3 * t[(3 * tri) + corner]], p[(3 * t[(3 * tri) + corner]) + 1], p[(3 * t[(3 * tri) + corner]) + 2]];
        var (a, b, c) = (P(s, 0), P(s, 1), P(s, 2));
        var (d, e, f) = (P(u, 0), P(u, 1), P(u, 2));
        var n1 = Crossed(Minus(b, a), Minus(c, a));
        var n2 = Crossed(Minus(e, d), Minus(f, d));
        var (l1, l2) = (Length(n1), Length(n2));
        if (l1 <= 0 || l2 <= 0)
        {
            return false; // a triangle of no area: counted as that, not as a crossing
        }

        var scale = Math.Max(Math.Max(Length(Minus(b, a)), Length(Minus(c, a))), Math.Max(Length(Minus(e, d)), Length(Minus(f, d))));
        var eps = 1e-9 * scale;
        double D(double[] n, double l, double[] o, double[] q) => Dot(n, Minus(q, o)) / l;
        var (da, db, dc) = (D(n2, l2, d, a), D(n2, l2, d, b), D(n2, l2, d, c));
        var (dd, de, df) = (D(n1, l1, a, d), D(n1, l1, a, e), D(n1, l1, a, f));
        static bool BothSides(double x, double y, double z, double eps) => Math.Max(x, Math.Max(y, z)) > eps && Math.Min(x, Math.Min(y, z)) < -eps;
        if (!BothSides(da, db, dc, eps) || !BothSides(dd, de, df, eps))
        {
            return false;
        }

        var line = Crossed(n1, n2);
        if (Length(line) <= 1e-12 * l1 * l2)
        {
            return false; // in parallel planes
        }

        var (s0, s1) = Interval(line, (a, da), (b, db), (c, dc));
        var (t0, t1) = Interval(line, (d, dd), (e, de), (f, df));
        var overlap = Math.Min(s1, t1) - Math.Max(s0, t0);
        return overlap > eps * Length(line);
    }

    // Where a triangle meets a plane, as an interval along a line's direction: the points on its edges where the signed
    // distances change sign (a corner on the plane is such a point itself).
    private static (double From, double To) Interval(double[] line, (double[] P, double D) a, (double[] P, double D) b, (double[] P, double D) c)
    {
        var points = new System.Collections.Generic.List<double>(3);
        foreach (var ((q, dq), (r, dr)) in new[] { (a, b), (b, c), (c, a) })
        {
            if (dq == 0)
            {
                points.Add(Dot(line, q));
            }

            if (dq * dr < 0)
            {
                var k = dq / (dq - dr);
                points.Add(Dot(line, [q[0] + ((r[0] - q[0]) * k), q[1] + ((r[1] - q[1]) * k), q[2] + ((r[2] - q[2]) * k)]));
            }
        }

        return points.Count == 0 ? (0, -1) : (points.Min(), points.Max());
    }

    private static double[] Minus(double[] a, double[] b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];

    private static double[] Crossed(double[] a, double[] b) => [(a[1] * b[2]) - (a[2] * b[1]), (a[2] * b[0]) - (a[0] * b[2]), (a[0] * b[1]) - (a[1] * b[0])];

    private static double Dot(double[] a, double[] b) => (a[0] * b[0]) + (a[1] * b[1]) + (a[2] * b[2]);

    private static double Length(double[] a) => Math.Sqrt(Dot(a, a));
    // </exported>
}
