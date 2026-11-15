using System.Numerics;

namespace Kerf.Swarf.Scene;

/// <summary>
/// A bounding-volume tree over one item's triangles, for picking on the CPU (C18). Built with a binned surface-area
/// heuristic (spike B: 0.7 s for 1.2 million triangles on the desktop, so a big item is built off the UI thread). Nodes
/// are flattened into arrays, so a cast allocates nothing.
/// </summary>
public sealed class TriangleTree
{
    private const int Bins = 12;
    private const int LeafSize = 4;

    private readonly float[] _vertices;    // the item's vertex buffer: x, y, z, nx, ny, nz each
    private readonly int _stride;
    private readonly uint[] _indices;
    private readonly int[] _tris;          // triangle numbers, reordered so each leaf's are contiguous
    private Vector3[] _min, _max;          // per node
    private int[] _left;                   // per node: first child (the second is left + 1), or -1 for a leaf
    private int[] _first, _count;          // per node: a leaf's range in _tris
    private readonly Vector3[] _centroid, _tmin, _tmax;

    public int NodeCount { get; private set; }
    public int Depth { get; private set; }

    /// <param name="vertices">Vertex data, <paramref name="stride"/> floats a vertex, the position first.</param>
    /// <param name="indices">Three vertex numbers a triangle.</param>
    public TriangleTree(float[] vertices, int stride, uint[] indices)
    {
        _vertices = vertices;
        _stride = stride;
        _indices = indices;
        var n = indices.Length / 3;
        _tris = new int[n];
        _centroid = new Vector3[n];
        _tmin = new Vector3[n];
        _tmax = new Vector3[n];
        for (var t = 0; t < n; t++)
        {
            _tris[t] = t;
            var (a, b, c) = Corners(t);
            _tmin[t] = Vector3.Min(a, Vector3.Min(b, c));
            _tmax[t] = Vector3.Max(a, Vector3.Max(b, c));
            _centroid[t] = (a + b + c) / 3;
        }

        var capacity = Math.Max(1, n / 2 + 1);
        _min = new Vector3[capacity];
        _max = new Vector3[capacity];
        _left = new int[capacity];
        _first = new int[capacity];
        _count = new int[capacity];
        NodeCount = 1;
        if (n > 0)
        {
            Build(0, 0, n, 1);
        }
        else
        {
            (_min[0], _max[0], _left[0]) = (new Vector3(float.PositiveInfinity), new Vector3(float.NegativeInfinity), -1);
        }
    }

    public Vector3 Position(uint vertex) =>
        new(_vertices[vertex * _stride], _vertices[vertex * _stride + 1], _vertices[vertex * _stride + 2]);

    public (Vector3 A, Vector3 B, Vector3 C) Corners(int triangle) =>
        (Position(_indices[triangle * 3]), Position(_indices[triangle * 3 + 1]), Position(_indices[triangle * 3 + 2]));

    private void Build(int node, int first, int count, int depth)
    {
        Depth = Math.Max(Depth, depth);
        Vector3 bmin = new(float.MaxValue), bmax = new(float.MinValue), cmin = new(float.MaxValue), cmax = new(float.MinValue);
        for (var i = first; i < first + count; i++)
        {
            var t = _tris[i];
            bmin = Vector3.Min(bmin, _tmin[t]);
            bmax = Vector3.Max(bmax, _tmax[t]);
            cmin = Vector3.Min(cmin, _centroid[t]);
            cmax = Vector3.Max(cmax, _centroid[t]);
        }

        (_min[node], _max[node], _left[node], _first[node], _count[node]) = (bmin, bmax, -1, first, count);
        if (count <= LeafSize)
        {
            return;
        }

        // The axis and bin boundary with the least surface-area cost.
        var bestCost = float.MaxValue;
        int bestAxis = -1, bestSplit = -1;
        Span<int> binCount = stackalloc int[Bins];
        Span<Vector3> binMin = stackalloc Vector3[Bins];
        Span<Vector3> binMax = stackalloc Vector3[Bins];
        for (var axis = 0; axis < 3; axis++)
        {
            var lo = cmin[axis];
            var extent = cmax[axis] - lo;
            if (extent <= 0)
            {
                continue;
            }

            binCount.Clear();
            binMin.Fill(new Vector3(float.MaxValue));
            binMax.Fill(new Vector3(float.MinValue));
            for (var i = first; i < first + count; i++)
            {
                var t = _tris[i];
                var b = Bin(_centroid[t][axis], lo, extent);
                binCount[b]++;
                binMin[b] = Vector3.Min(binMin[b], _tmin[t]);
                binMax[b] = Vector3.Max(binMax[b], _tmax[t]);
            }

            for (var split = 1; split < Bins; split++)
            {
                int nl = 0, nr = 0;
                Vector3 lmin = new(float.MaxValue), lmax = new(float.MinValue), rmin = new(float.MaxValue), rmax = new(float.MinValue);
                for (var b = 0; b < Bins; b++)
                {
                    if (binCount[b] == 0)
                    {
                        continue;
                    }

                    if (b < split)
                    {
                        nl += binCount[b];
                        lmin = Vector3.Min(lmin, binMin[b]);
                        lmax = Vector3.Max(lmax, binMax[b]);
                    }
                    else
                    {
                        nr += binCount[b];
                        rmin = Vector3.Min(rmin, binMin[b]);
                        rmax = Vector3.Max(rmax, binMax[b]);
                    }
                }

                if (nl == 0 || nr == 0)
                {
                    continue;
                }

                var cost = nl * Area(lmin, lmax) + nr * Area(rmin, rmax);
                if (cost < bestCost)
                {
                    (bestCost, bestAxis, bestSplit) = (cost, axis, split);
                }
            }
        }

        if (bestAxis < 0)
        {
            return; // every centroid in one place: stay a leaf
        }

        var loB = cmin[bestAxis];
        var ext = cmax[bestAxis] - loB;
        int l = first, r = first + count - 1;
        while (l <= r)
        {
            if (Bin(_centroid[_tris[l]][bestAxis], loB, ext) < bestSplit)
            {
                l++;
            }
            else
            {
                (_tris[l], _tris[r]) = (_tris[r], _tris[l]);
                r--;
            }
        }

        var leftCount = l - first;
        if (leftCount == 0 || leftCount == count)
        {
            return;
        }

        var child = NodeCount;
        NodeCount += 2;
        EnsureCapacity(NodeCount);
        _left[node] = child;
        Build(child, first, leftCount, depth + 1);
        Build(child + 1, l, count - leftCount, depth + 1);
    }

    private static int Bin(float value, float lo, float extent) => Math.Min(Bins - 1, (int)((value - lo) / extent * Bins));

    private void EnsureCapacity(int n)
    {
        if (n <= _min.Length)
        {
            return;
        }

        var c = Math.Max(n, _min.Length * 2);
        Array.Resize(ref _min, c);
        Array.Resize(ref _max, c);
        Array.Resize(ref _left, c);
        Array.Resize(ref _first, c);
        Array.Resize(ref _count, c);
    }

    private static float Area(Vector3 min, Vector3 max)
    {
        var d = max - min;
        return d.X * d.Y + d.Y * d.Z + d.Z * d.X;
    }

    /// <summary>The nearest triangle the ray hits, and the distance along it.</summary>
    public bool Nearest(Ray ray, out int triangle, out float distance)
    {
        var nearest = new NearestHit { Triangle = -1, Distance = float.MaxValue };
        Visit(ray, ref nearest);
        (triangle, distance) = (nearest.Triangle, nearest.Distance);
        return triangle >= 0;
    }

    /// <summary>Every triangle the ray hits, in no particular order.</summary>
    public void All(Ray ray, Action<int, float> hit)
    {
        var all = new AllHits { Hit = hit };
        Visit(ray, ref all);
    }

    // What a walk does with each hit. Hit returns how far along the ray is still of interest, so a nearest-only walk
    // culls boxes beyond the best hit so far. Structs, so a walk allocates nothing.
    private interface IHits
    {
        float Hit(int triangle, float distance);
    }

    private struct NearestHit : IHits
    {
        public int Triangle;
        public float Distance;

        public float Hit(int triangle, float distance)
        {
            if (distance < Distance)
            {
                (Triangle, Distance) = (triangle, distance);
            }

            return Distance;
        }
    }

    private struct AllHits : IHits
    {
        public Action<int, float> Hit;

        float IHits.Hit(int triangle, float distance)
        {
            Hit(triangle, distance);
            return float.MaxValue;
        }
    }

    private void Visit<T>(Ray ray, ref T hits) where T : struct, IHits
    {
        var limit = float.MaxValue;
        var inv = Vector3.One / ray.Direction;
        Span<int> stack = stackalloc int[Math.Max(64, Depth + 2)];
        var sp = 0;
        stack[sp++] = 0;
        while (sp > 0)
        {
            var node = stack[--sp];
            if (!HitBox(_min[node], _max[node], ray.Origin, inv, limit, out _))
            {
                continue;
            }

            if (_left[node] < 0)
            {
                for (var i = _first[node]; i < _first[node] + _count[node]; i++)
                {
                    var t = _tris[i];
                    var (a, b, c) = Corners(t);
                    if (HitTriangle(ray.Origin, ray.Direction, a, b, c, out var d) && d < limit)
                    {
                        limit = hits.Hit(t, d);
                    }
                }

                continue;
            }

            // The nearer child first, so the farther is often culled by the hit found in it.
            var c0 = _left[node];
            var c1 = c0 + 1;
            var h0 = HitBox(_min[c0], _max[c0], ray.Origin, inv, limit, out var t0);
            var h1 = HitBox(_min[c1], _max[c1], ray.Origin, inv, limit, out var t1);
            if (h0 && h1)
            {
                if (t0 > t1)
                {
                    (c0, c1) = (c1, c0);
                }

                stack[sp++] = c1;
                stack[sp++] = c0;
            }
            else if (h0)
            {
                stack[sp++] = c0;
            }
            else if (h1)
            {
                stack[sp++] = c1;
            }
        }
    }

    private static bool HitBox(Vector3 min, Vector3 max, Vector3 o, Vector3 inv, float limit, out float tNear)
    {
        var t1 = (min - o) * inv;
        var t2 = (max - o) * inv;
        var tmin = Vector3.Min(t1, t2);
        var tmax = Vector3.Max(t1, t2);
        tNear = MathF.Max(MathF.Max(tmin.X, tmin.Y), MathF.Max(tmin.Z, 0));
        var tFar = MathF.Min(MathF.Min(tmax.X, tmax.Y), MathF.Min(tmax.Z, limit));
        return tNear <= tFar;
    }

    /// <summary>Möller–Trumbore: whether the ray crosses the triangle (either side), and how far along.</summary>
    public static bool HitTriangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
    {
        t = 0;
        var e1 = b - a;
        var e2 = c - a;
        var p = Vector3.Cross(d, e2);
        var det = Vector3.Dot(e1, p);
        if (MathF.Abs(det) < 1e-20f)
        {
            return false;
        }

        var invDet = 1 / det;
        var s = o - a;
        var u = Vector3.Dot(s, p) * invDet;
        if (u < 0 || u > 1)
        {
            return false;
        }

        var q = Vector3.Cross(s, e1);
        var v = Vector3.Dot(d, q) * invDet;
        if (v < 0 || u + v > 1)
        {
            return false;
        }

        t = Vector3.Dot(e2, q) * invDet;
        return t > 0;
    }
}
