using System.Numerics;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.Viewer;

/// <summary>
/// A region tinted over the model (a host command, like <see cref="ProblemMark"/>): the print checks' overhangs and thin
/// walls. Its triangles lie on the item's own triangles, so they are drawn over the faces they tint, never through the
/// part; in the item's coordinates, so an exploded view moves them with it. Never picked, never fitted to, never exported.
/// </summary>
/// <param name="Item">The item it is on; null for a tint in the world's coordinates (the print bed's plane).</param>
/// <param name="Triangles">Three corners a triangle, six floats a corner: position, then normal.</param>
/// <param name="Colour">Its colour, from the host's tokens.</param>
public sealed record Tint(string? Item, float[] Triangles, Vector3 Colour)
{
    /// <summary>How strongly it is drawn: stronger for the one the maker has chosen.</summary>
    public float Alpha { get; init; } = 0.5f;
}

/// <summary>
/// The triangles of a tint, made from an item's own: a whole face; the part of a face whose surface faces down past a
/// slope (cut where the slope, linear between each triangle's corners' normals, crosses it: the print checks' own rule);
/// or the part of a face near points measured (each triangle split into pieces no longer than the reach, and those whose
/// middle is within the reach of a point kept).
/// </summary>
public static class Tints
{
    /// <summary>Every triangle of a face.</summary>
    public static float[] Face(SceneItem item, int face)
    {
        var out_ = new List<float>();
        if (face < 0 || face >= item.FaceCount)
        {
            return [];
        }

        for (var t = item.FaceTriangles[face]; t < item.FaceTriangles[face + 1]; t++)
        {
            var (a, b, c) = Corners(item, t);
            Add(out_, a.P, a.N, b.P, b.N, c.P, c.N);
        }

        return [.. out_];
    }

    /// <summary>The part of a face whose outward normal n has n·down above <paramref name="sinLimit"/>.</summary>
    public static float[] Sloped(SceneItem item, int face, Vector3 down, float sinLimit)
    {
        var out_ = new List<float>();
        if (face < 0 || face >= item.FaceCount)
        {
            return [];
        }

        Span<Vector3> kept = stackalloc Vector3[4];
        for (var t = item.FaceTriangles[face]; t < item.FaceTriangles[face + 1]; t++)
        {
            var (a, b, c) = Corners(item, t);
            var n = Clip(a.P, b.P, c.P, Vector3.Dot(a.N, down) - sinLimit, Vector3.Dot(b.N, down) - sinLimit, Vector3.Dot(c.N, down) - sinLimit, kept);
            var normal = Vector3.Normalize(a.N + b.N + c.N);
            for (var i = 1; i + 1 < n; i++)
            {
                Add(out_, kept[0], normal, kept[i], normal, kept[i + 1], normal);
            }
        }

        return [.. out_];
    }

    /// <summary>The part of a face within <paramref name="reach"/> of any of <paramref name="points"/>.</summary>
    public static float[] Near(SceneItem item, int face, IReadOnlyList<Vector3> points, float reach)
    {
        var out_ = new List<float>();
        if (face < 0 || face >= item.FaceCount || points.Count == 0 || !(reach > 0))
        {
            return [];
        }

        (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X / reach), (int)MathF.Floor(p.Y / reach), (int)MathF.Floor(p.Z / reach));
        var grid = new Dictionary<(int, int, int), List<Vector3>>();
        foreach (var p in points)
        {
            var c = Cell(p);
            (grid.TryGetValue(c, out var list) ? list : grid[c] = []).Add(p);
        }

        bool Close(Vector3 p)
        {
            var (x, y, z) = Cell(p);
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dz = -1; dz <= 1; dz++)
                    {
                        if (grid.TryGetValue((x + dx, y + dy, z + dz), out var near) && near.Any(q => Vector3.DistanceSquared(p, q) <= reach * reach))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        for (var t = item.FaceTriangles[face]; t < item.FaceTriangles[face + 1]; t++)
        {
            var (a, b, c) = Corners(item, t);
            var longest = MathF.Max(Vector3.Distance(a.P, b.P), MathF.Max(Vector3.Distance(b.P, c.P), Vector3.Distance(c.P, a.P)));
            // Pieces no longer than the reach, at most 64 a side, so a long thin triangle can't make millions.
            var steps = Math.Clamp((int)MathF.Ceiling(longest / reach), 1, 64);
            for (var i = 0; i < steps; i++)
            {
                for (var j = 0; j < steps - i; j++)
                {
                    // Two pieces per cell of the triangle's own grid, the upright one and (where there is room) the other.
                    Piece(i, j, i + 1, j, i, j + 1);
                    if (i + j + 2 <= steps)
                    {
                        Piece(i + 1, j, i + 1, j + 1, i, j + 1);
                    }
                }
            }

            void Piece(int i1, int j1, int i2, int j2, int i3, int j3)
            {
                Vector3 At(int i, int j, Vector3 pa, Vector3 pb, Vector3 pc) => pa + (pb - pa) * ((float)i / steps) + (pc - pa) * ((float)j / steps);
                var (p1, p2, p3) = (At(i1, j1, a.P, b.P, c.P), At(i2, j2, a.P, b.P, c.P), At(i3, j3, a.P, b.P, c.P));
                if (!Close((p1 + p2 + p3) / 3))
                {
                    return;
                }

                var (n1, n2, n3) = (Vector3.Normalize(At(i1, j1, a.N, b.N, c.N)), Vector3.Normalize(At(i2, j2, a.N, b.N, c.N)), Vector3.Normalize(At(i3, j3, a.N, b.N, c.N)));
                Add(out_, p1, n1, p2, n2, p3, n3);
            }
        }

        return [.. out_];
    }

    /// <summary>A flat rectangle in the world, as two triangles facing <paramref name="normal"/>: the print bed's plane.</summary>
    public static float[] Rectangle(Vector3 centre, Vector3 right, Vector3 back, float width, float depth, Vector3 normal)
    {
        var (r, b) = (right * (width / 2), back * (depth / 2));
        var (p1, p2, p3, p4) = (centre - r - b, centre + r - b, centre + r + b, centre - r + b);
        var out_ = new List<float>();
        Add(out_, p1, normal, p2, normal, p3, normal);
        Add(out_, p1, normal, p3, normal, p4, normal);
        return [.. out_];
    }

    /// <summary>The part of triangle abc where the linear function with values sa, sb, sc at its corners is above 0: up to
    /// four corners, in order (the print checks cut a face by the same rule).</summary>
    public static int Clip(Vector3 a, Vector3 b, Vector3 c, float sa, float sb, float sc, Span<Vector3> kept)
    {
        Span<Vector3> p = [a, b, c];
        Span<float> s = [sa, sb, sc];
        var n = 0;
        for (var i = 0; i < 3; i++)
        {
            var j = (i + 1) % 3;
            if (s[i] > 0)
            {
                kept[n++] = p[i];
            }

            if ((s[i] > 0) != (s[j] > 0))
            {
                kept[n++] = p[i] + (p[j] - p[i]) * (s[i] / (s[i] - s[j]));
            }
        }

        return n;
    }

    private static ((Vector3 P, Vector3 N) A, (Vector3 P, Vector3 N) B, (Vector3 P, Vector3 N) C) Corners(SceneItem item, int t)
    {
        (Vector3, Vector3) Corner(uint v)
        {
            var o = (int)v * SceneItem.VertexStride;
            var x = item.Vertices;
            return (new Vector3(x[o], x[o + 1], x[o + 2]), new Vector3(x[o + 3], x[o + 4], x[o + 5]));
        }

        return (Corner(item.Indices[3 * t]), Corner(item.Indices[3 * t + 1]), Corner(item.Indices[3 * t + 2]));
    }

    private static void Add(List<float> to, Vector3 a, Vector3 na, Vector3 b, Vector3 nb, Vector3 c, Vector3 nc) =>
        to.AddRange([a.X, a.Y, a.Z, na.X, na.Y, na.Z, b.X, b.Y, b.Z, nb.X, nb.Y, nb.Z, c.X, c.Y, c.Z, nc.X, nc.Y, nc.Z]);
}
