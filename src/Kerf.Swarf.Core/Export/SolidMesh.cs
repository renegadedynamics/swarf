using Kerf.Geometry;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Export;

/// <summary>
/// A solid's mesh with its points made one where faces share them, as every file and check Swarf makes from a mesh takes
/// it: an STL's and a 3MF's bodies (<see cref="BodyMeshes"/>) and the print checks'. Each is made here, and the same way:
/// Kerf's mesh of the solid as drawn, without its own placement; each node moved by that placement once, in double
/// precision; and the points made one where they are one point in the file (<see cref="Weld"/>). So a solid moved, turned
/// or placed by any steps (Kerf's Move, Rotate and Place keep the solid and change its placement alone) meshes as its
/// as-drawn mesh, the same triangles moved: closed whenever that is (and the file can hold it where it is moved to), and
/// the same in the app, on the command line and from an exported program.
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
    // pole encloses nothing); the nodes are moved by the placement first.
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

        // Moved first, each node once in double precision, and rounded to single precision as the file will hold it: the
        // points are made one where they are in the file, not where they were drawn. (Drawn a long way off, single precision
        // there would make a small hole's or a fillet's points one, and moved home the file would lose them, quietly; moved
        // a long way off, the file can't hold them, and the export says so, swarf.export-tolerance-unkept.) The bound is
        // taken from the larger of the two sizes, as both roundings are in the doubles.
        var drawnSize = 0.0;
        foreach (var v in exact)
        {
            drawnSize = Math.Max(drawnSize, Math.Abs(v));
        }

        float[] single;
        if (placement is { } place)
        {
            single = new float[exact.Length];
            for (var i = 0; i + 2 < exact.Length; i += 3)
            {
                var q = place * new Point3D(exact[i], exact[i + 1], exact[i + 2]);
                (exact[i], exact[i + 1], exact[i + 2]) = (q.X, q.Y, q.Z);
                (single[i], single[i + 1], single[i + 2]) = ((float)q.X, (float)q.Y, (float)q.Z);
            }
        }
        else
        {
            // Kerf's own, which are these doubles rounded: an unplaced solid's file is what it always was.
            single = mesh.Positions.ToArray();
        }

        cancellationToken.ThrowIfCancellationRequested();
        var (map, positions, bound, joined, _) = Weld(single, exact, drawnSize);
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
            Turned(t, nn, move);
        }

        return new SolidMesh(p, t, faces, nn) { Bound = bound, Joined = joined };
    }

    /// <summary>
    /// The bound below which two points are one, as a share of the model's size (<see cref="Bound"/>): 1e-12. Measured
    /// (23 November 2026, every kept solid as it is, turned and moved, and joined after: the guard sweep): the farthest
    /// apart Kerf's faces give one point is 4.2e-17 of the size (forms/mirror-about-a-face, turned, moved and joined), a few
    /// steps of double precision, so the bound has about 24,000 times that to spare; and it stays far under anything real, 1e-9 mm
    /// on a part a metre long, ten million times under the 0.01 mm a new document exports to, and far under the 6e-5 mm
    /// steps an STL's single precision holds a metre from the origin.
    /// </summary>
    internal const double Share = 1e-12;

    /// <summary>The least bound, in millimetres, for a model at the origin with no size to speak of.</summary>
    internal const double Least = 1e-12;

    /// <summary>
    /// How close two nodes' places in double precision must be, in millimetres along each axis, to be one point:
    /// <see cref="Share"/> of the model's size (its largest coordinate, as drawn or as placed, whichever is larger), and never
    /// less than <see cref="Least"/>.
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
    /// it closes no real one. Points are the connected sets of nodes so joined, whatever order they come in, found by a grid
    /// of cells 64 bounds wide with the cell next door looked in where a node is within twice the bound of its cell's side;
    /// each point takes its first node's single-precision place, so a mesh nothing split is exactly what the exact weld gave.
    /// Being connected sets, a run of nodes each within the bound of the next is one point however long the run (forty
    /// nodes 0.9 of the bound apart span 35 bounds); harmless at Kerf's spacing, as Kerf itself takes points nearer than
    /// 1e-7 mm as one and its meshes put none so near, while the bound is 1e-9 mm on a part a metre long. The size is the
    /// largest of <paramref name="size"/> and the nodes' coordinates.
    /// </summary>
    internal static (int[] Map, float[] Positions, double Bound, double Joined, long Compared) Weld(ReadOnlySpan<float> single, double[] exact,
                                                                                                                 double size = 0)
    {
        var count = single.Length / 3;
        var largest = size;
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
        // where it lies within twice the bound of a side, the cell across that side: twice, so that a side worked out with a
        // rounding of its own can't part a pair the bound joins, whatever order they come in. A node at the very same
        // double-precision place as an earlier one is that one's point and goes no further: anything within the bound of
        // the one is within it of the other, so a crowded point (a pole, a vertex many faces meet at) is compared once.
        var cell = 64 * bound;
        var heads = new Dictionary<(long, long, long), int>();
        var at = new Dictionary<(double, double, double), int>();
        var next = new int[count];
        var joined = 0.0;
        var compared = 0L;
        Span<long> xs = stackalloc long[2], ys = stackalloc long[2], zs = stackalloc long[2];
        for (var i = 0; i < count; i++)
        {
            var (x, y, z) = (exact[3 * i], exact[3 * i + 1], exact[3 * i + 2]);
            if (at.TryGetValue((x + 0.0, y + 0.0, z + 0.0), out var twin))
            {
                Union(parent, twin, i);
                continue;
            }

            at.Add((x + 0.0, y + 0.0, z + 0.0), i);
            var (cx, cy, cz) = (Cell(x, cell), Cell(y, cell), Cell(z, cell));
            var nx = Beside(x, cx, cell, bound, xs);
            var ny = Beside(y, cy, cell, bound, ys);
            var nz = Beside(z, cz, cell, bound, zs);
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
        for (var i = 0; i < count; i++)
        {
            var root = Find(parent, i);
            if (pointOf[root] < 0)
            {
                pointOf[root] = positions.Count / 3;
                positions.Add(single[3 * root] + 0.0f);
                positions.Add(single[3 * root + 1] + 0.0f);
                positions.Add(single[3 * root + 2] + 0.0f);
            }

            map[i] = pointOf[root];
        }

        return (map, [.. positions], bound, joined, compared);
    }

    private static long Cell(double v, double size) => (long)Math.Floor(v / size);

    // The cells along one axis a node within the bound of might lie in: its own, and the one across a side it is near. Near
    // is within twice the bound: the side's place is worked out with a rounding of its own, which a pair just within the
    // bound could otherwise fall either side of.
    private static int Beside(double v, long cell, double size, double bound, Span<long> cells)
    {
        cells[0] = cell;
        var from = v - cell * size;
        if (from <= 2 * bound)
        {
            cells[1] = cell - 1;
            return 2;
        }

        if (size - from <= 2 * bound)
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

    // The normals turned with the points, and the triangles wound the other way where the placement reflects, so they still
    // face out.
    private static void Turned(int[] triangles, float[] normals, Transform3D move)
    {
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
