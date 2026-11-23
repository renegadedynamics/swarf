using Kerf.Geometry;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Export;

/// <summary>
/// A solid's mesh with its points made one where faces share them, as every file and check Swarf makes from a mesh takes
/// it: an STL's and a 3MF's bodies (<see cref="BodyMeshes"/>) and the print checks'. Each is made here, and the same way:
/// Kerf's mesh of the solid as drawn, without its own placement; its points made one where they are one point
/// (<see cref="Weld"/>); and then moved by that placement, each point once, in double precision. So a solid moved, turned
/// or placed by any steps (Kerf's Move, Rotate and Place keep the solid and change its placement alone) meshes as its
/// as-drawn mesh, the same triangles moved: closed whenever that is, and the same in the app, on the command line and
/// from an exported program.
/// </summary>
/// <remarks>
/// Why (Kerf request 47, measured 23 November 2026): Kerf 0.9.0 works out each face's points through the face's own
/// placement composed with the solid's. Where the faces carry placements of their own (a Join of parts that were moved) and
/// the solid is then turned, the compositions round differently, by about 1e-15 mm: a point on Z = 0 comes out 1.1e-15 on
/// one face and 1.8e-15 on the next, single precision keeps the two apart, and the mesh is open along their edges. Meshed
/// as drawn, the solid's own turn is out of it. A solid whose faces were turned before a Boolean joined them to others (a
/// part turned and moved, then joined to a base) carries the split inside it, so the weld takes nodes within a millionth of
/// a millionth of the model's size of each other, in double precision, as one point: one point that arithmetic has split,
/// never a gap (a metre-long part's bound is 1e-9 mm, ten million times under the 0.01 mm a new document exports to). A
/// mesh still open for any other reason is said (<c>swarf.mesh-open</c>).
/// </remarks>
/// <param name="Positions">Each point's x, y and z, in millimetres, in single precision.</param>
/// <param name="Triangles">Three indices into the points for each triangle, counter-clockwise seen from outside.</param>
/// <param name="Faces">Each of Kerf's faces' run of triangles (its first and how many), in the order of Kerf's mesh, which is
/// the solid's own order of its faces.</param>
/// <param name="Normals">The surface's unit normal at each corner of each triangle (nine numbers a triangle), where asked for;
/// none otherwise.</param>
public sealed record SolidMesh(float[] Positions, int[] Triangles, IReadOnlyList<(int First, int Count)> Faces, float[] Normals)
{
    /// <summary>How many triangles.</summary>
    public int TriangleCount => Triangles.Length / 3;

    /// <summary>
    /// The solid's mesh, made as drawn and moved by its placement; Kerf's own failure, with its diagnostics, where Kerf
    /// couldn't mesh it, and Kerf's warnings carried with a mesh.
    /// </summary>
    public static Result<SolidMesh> Of(Shape solid, MeshOptions options, bool normals = false, IProgress<double>? progress = null,
                                       CancellationToken cancellationToken = default)
    {
        var placement = solid.Location.ToPlacement();
        var drawn = placement.IsIdentity ? solid : solid.Located(new Location());
        return drawn.Mesh(options, progress, cancellationToken).Map(mesh => Welded(mesh, placement.IsIdentity ? null : placement.Transformation, normals, cancellationToken));
    }

    // The points made one where they are one point (Weld), each triangle with two corners at one point dropped (a sliver at a
    // pole encloses nothing); then, where the solid is placed, every point moved once.
    private static SolidMesh Welded(Kerf.Meshing.ShapeMesh mesh, Transform3D? placement, bool normals, CancellationToken cancellationToken)
    {
        // Each node in double precision, as Kerf worked it out before rounding it to the single-precision one it gives.
        var exact = new double[3 * mesh.NodeCount];
        foreach (var face in mesh.Faces)
        {
            var nodes = face.GetNodes();
            for (var i = 0; i < nodes.Length; i++)
            {
                (exact[3 * (face.FirstNode + i)], exact[3 * (face.FirstNode + i) + 1], exact[3 * (face.FirstNode + i) + 2]) = (nodes[i].X, nodes[i].Y, nodes[i].Z);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var (map, positions, firsts, bound, joined, _) = Weld(mesh.Positions.Span, exact);
        cancellationToken.ThrowIfCancellationRequested();
        var triangles = new List<int>(mesh.TriangleCount * 3);
        var cornerNormals = new List<float>(normals ? mesh.TriangleCount * 9 : 0);
        var faces = new List<(int, int)>(mesh.Faces.Count);
        var sourceNormals = mesh.Normals.Span;
        foreach (var face in mesh.Faces)
        {
            // Each face's triangles index its own points, from its first.
            var own = face.Triangles.Span;
            var first = triangles.Count / 3;
            for (var i = 0; i + 2 < own.Length; i += 3)
            {
                var (a, b, c) = (map[face.FirstNode + own[i]], map[face.FirstNode + own[i + 1]], map[face.FirstNode + own[i + 2]]);
                if (a == b || b == c || a == c)
                {
                    continue;
                }

                triangles.AddRange([a, b, c]);
                if (normals)
                {
                    for (var k = 0; k < 3; k++)
                    {
                        var node = face.FirstNode + own[i + k];
                        cornerNormals.AddRange([sourceNormals[3 * node], sourceNormals[3 * node + 1], sourceNormals[3 * node + 2]]);
                    }
                }
            }

            faces.Add((first, triangles.Count / 3 - first));
        }

        var p = positions;
        var t = triangles.ToArray();
        var nn = cornerNormals.ToArray();
        if (placement is { } move)
        {
            Moved(p, firsts, exact, t, nn, move);
        }

        return new SolidMesh(p, t, faces, nn) { Bound = bound, Joined = joined };
    }

    /// <summary>
    /// The bound below which two points are one, as a share of the model's size (<see cref="Bound"/>): 1e-12. Measured
    /// (23 November 2026, every kept solid as it is, turned and moved, and joined after: the guard sweep): the farthest
    /// apart Kerf's faces give one point is about 2e-17 of the size, a few steps of double precision, so the bound has
    /// fifty thousand times that to spare, for a part moved far off and back; and it stays far under anything real, 1e-9 mm
    /// on a part a metre long, ten million times under the 0.01 mm a new document exports to, and far under the 6e-5 mm
    /// steps an STL's single precision holds a metre from the origin.
    /// </summary>
    internal const double Share = 1e-12;

    /// <summary>The least bound, in millimetres, for a model at the origin with no size to speak of.</summary>
    internal const double Least = 1e-12;

    /// <summary>
    /// How close two nodes' places in double precision must be, in millimetres along each axis, to be one point:
    /// <see cref="Share"/> of the model's size (its largest coordinate, as drawn), and never less than <see cref="Least"/>.
    /// The size is the largest coordinate, not the box's diagonal, as double precision's rounding grows with the numbers
    /// rounded, and a part far from the origin rounds as its distance does.
    /// </summary>
    internal double Bound { get; init; }

    /// <summary>The farthest apart, in millimetres along an axis, of two nodes the bound made one that single precision
    /// had kept apart; 0 where it made none so.</summary>
    internal double Joined { get; init; }

    /// <summary>
    /// The nodes made points: each node's point, and the points' places. Two nodes are one point where their
    /// single-precision places are equal (+0.0f makes −0 and 0 one), as Kerf meshes an edge once and both faces share its
    /// points; or where their double-precision places agree to within <see cref="Bound"/> along each axis, as faces either
    /// side of an edge can round the same point apart by a part in 10^16 (Kerf request 47), and single precision keeps
    /// such points apart at zero. The bound is far below any gap a printer or a slicer could see (<see cref="Share"/>), so
    /// it closes no real one. Points are the connected sets of nodes so
    /// joined, whatever order they come in, found by a grid of cells 64 bounds wide with the cells next door looked in where
    /// a node is within the bound of its cell's side; each point takes its first node's single-precision place, so a mesh
    /// nothing split is exactly what the exact weld gave.
    /// </summary>
    internal static (int[] Map, float[] Positions, int[] Firsts, double Bound, double Joined, long Compared) Weld(ReadOnlySpan<float> single, double[] exact)
    {
        var count = single.Length / 3;
        var largest = 0.0;
        foreach (var v in exact)
        {
            largest = Math.Max(largest, Math.Abs(v));
        }

        var bound = Math.Max(Share * largest, Least);
        var parent = new int[count];
        for (var i = 0; i < count; i++)
        {
            parent[i] = i;
        }

        // Nodes of one single-precision place first: the exact weld's points, each a set.
        var same = new Dictionary<(float, float, float), int>();
        for (var i = 0; i < count; i++)
        {
            var key = (single[3 * i] + 0.0f, single[3 * i + 1] + 0.0f, single[3 * i + 2] + 0.0f);
            if (same.TryGetValue(key, out var first))
            {
                Union(parent, first, i);
            }
            else
            {
                same.Add(key, i);
            }
        }

        // Then nodes within the bound in double precision. A node is checked against every earlier node in its cell and,
        // where it lies within the bound of a side, the cell across that side: so every pair within the bound is met once.
        var size = 64 * bound;
        var heads = new Dictionary<(long, long, long), int>();
        var next = new int[count];
        var joined = 0.0;
        var compared = 0L;
        Span<long> xs = stackalloc long[2], ys = stackalloc long[2], zs = stackalloc long[2];
        for (var i = 0; i < count; i++)
        {
            var (x, y, z) = (exact[3 * i], exact[3 * i + 1], exact[3 * i + 2]);
            var (cx, cy, cz) = (Cell(x, size), Cell(y, size), Cell(z, size));
            var nx = Beside(x, cx, size, bound, xs);
            var ny = Beside(y, cy, size, bound, ys);
            var nz = Beside(z, cz, size, bound, zs);
            for (var a = 0; a < nx; a++)
            {
                for (var b = 0; b < ny; b++)
                {
                    for (var c = 0; c < nz; c++)
                    {
                        for (var j = heads.GetValueOrDefault((xs[a], ys[b], zs[c]), -1); j >= 0; j = next[j])
                        {
                            compared++;
                            var apart = Math.Max(Math.Abs(exact[3 * j] - x), Math.Max(Math.Abs(exact[3 * j + 1] - y), Math.Abs(exact[3 * j + 2] - z)));
                            if (apart <= bound)
                            {
                                if (Find(parent, i) != Find(parent, j) && !SameSingle(single, i, j))
                                {
                                    joined = Math.Max(joined, apart);
                                }

                                Union(parent, i, j);
                            }
                        }
                    }
                }
            }

            next[i] = heads.GetValueOrDefault((cx, cy, cz), -1);
            heads[(cx, cy, cz)] = i;
        }

        // Each set a point, numbered in the order of its first node, at that node's single-precision place.
        var map = new int[count];
        var pointOf = new int[count];
        Array.Fill(pointOf, -1);
        var positions = new List<float>();
        var firsts = new List<int>();
        for (var i = 0; i < count; i++)
        {
            var root = Find(parent, i);
            if (pointOf[root] < 0)
            {
                pointOf[root] = positions.Count / 3;
                firsts.Add(root);
                positions.Add(single[3 * root] + 0.0f);
                positions.Add(single[3 * root + 1] + 0.0f);
                positions.Add(single[3 * root + 2] + 0.0f);
            }

            map[i] = pointOf[root];
        }

        return (map, [.. positions], [.. firsts], bound, joined, compared);
    }

    private static long Cell(double v, double size) => (long)Math.Floor(v / size);

    // The cells along one axis a node within the bound of might lie in: its own, and the one across a side it is near.
    private static int Beside(double v, long cell, double size, double bound, Span<long> cells)
    {
        cells[0] = cell;
        var from = v - cell * size;
        if (from <= bound)
        {
            cells[1] = cell - 1;
            return 2;
        }

        if (size - from <= bound)
        {
            cells[1] = cell + 1;
            return 2;
        }

        return 1;
    }

    private static bool SameSingle(ReadOnlySpan<float> single, int i, int j) =>
        single[3 * i] + 0.0f == single[3 * j] + 0.0f && single[3 * i + 1] + 0.0f == single[3 * j + 1] + 0.0f && single[3 * i + 2] + 0.0f == single[3 * j + 2] + 0.0f;

    private static int Find(int[] parent, int i)
    {
        while (parent[i] != i)
        {
            parent[i] = parent[parent[i]];
            i = parent[i];
        }

        return i;
    }

    // The two sets made one, its root the lower node, so each point's first node is its root whatever the order of joining.
    private static void Union(int[] parent, int a, int b)
    {
        var (ra, rb) = (Find(parent, a), Find(parent, b));
        if (ra != rb)
        {
            parent[Math.Max(ra, rb)] = Math.Min(ra, rb);
        }
    }

    // The points moved by the placement, each once, from its first node's place in double precision, and rounded to single
    // precision once, as Kerf rounds its own; so points that were one stay one. The normals turned with them; and the
    // triangles wound the other way where the placement reflects, so they still face out.
    private static void Moved(float[] positions, int[] firsts, double[] exact, int[] triangles, float[] normals, Transform3D move)
    {
        for (var k = 0; k < firsts.Length; k++)
        {
            var n = firsts[k];
            var q = move * new Point3D(exact[3 * n], exact[3 * n + 1], exact[3 * n + 2]);
            positions[3 * k] = (float)q.X + 0.0f;
            positions[3 * k + 1] = (float)q.Y + 0.0f;
            positions[3 * k + 2] = (float)q.Z + 0.0f;
        }

        for (var i = 0; i + 2 < normals.Length; i += 3)
        {
            var d = move * new Vector3D(normals[i], normals[i + 1], normals[i + 2]);
            var length = Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
            normals[i] = (float)(d.X / length);
            normals[i + 1] = (float)(d.Y / length);
            normals[i + 2] = (float)(d.Z / length);
        }

        if (move.IsNegative)
        {
            for (var t = 0; t < triangles.Length; t += 3)
            {
                (triangles[t + 1], triangles[t + 2]) = (triangles[t + 2], triangles[t + 1]);
                for (var k = 0; normals.Length > 0 && k < 3; k++)
                {
                    (normals[9 * (t / 3) + 3 + k], normals[9 * (t / 3) + 6 + k]) = (normals[9 * (t / 3) + 6 + k], normals[9 * (t / 3) + 3 + k]);
                }
            }
        }
    }
}
