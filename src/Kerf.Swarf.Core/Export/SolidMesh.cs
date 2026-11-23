using Kerf.Geometry;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Export;

/// <summary>
/// A solid's mesh with its points made one where faces share them, as every file and check Swarf makes from a mesh takes
/// it: an STL's and a 3MF's bodies (<see cref="BodyMeshes"/>) and the print checks'. Each is made here, and the same way:
/// Kerf's mesh of the solid as drawn, without its own placement; its points made one where they are the same point; and
/// then moved by that placement, each point once, in double precision. So a solid moved, turned or placed by any steps
/// (Kerf's Move, Rotate and Place keep the solid and change its placement alone) meshes as its as-drawn mesh, the same
/// triangles moved: closed whenever that is, and the same in the app, on the command line and from an exported program.
/// </summary>
/// <remarks>
/// Why (Kerf request 47, measured 23 November 2026): Kerf 0.9.0 works out each face's points through the face's own
/// placement composed with the solid's. Where the faces carry placements of their own (a Join of parts that were moved) and
/// the solid is then turned, the compositions round differently, by about 1e-15 mm: a point on Z = 0 comes out 1.1e-15 on
/// one face and 1.8e-15 on the next, single precision keeps the two apart, and the mesh is open along their edges. A solid
/// meshed as drawn has its faces' own placements alone, as it was drawn with, and a point moved once is one point. What this
/// can't mend is a solid whose faces were turned before they were joined to others (a Join of a part turned and moved):
/// its own placement is none, so it meshes as Kerf meshes it, and an open mesh is said (<c>swarf.mesh-open</c>).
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

    // The points made one where they are the same point, as drawn (+0.0f makes -0 and 0 one), each triangle with two corners
    // at one point dropped (a sliver at a pole encloses nothing); then, where the solid is placed, every point moved once.
    private static SolidMesh Welded(Kerf.Meshing.ShapeMesh mesh, Transform3D? placement, bool normals, CancellationToken cancellationToken)
    {
        var source = mesh.Positions.Span;
        var index = new Dictionary<(float, float, float), int>();
        var positions = new List<float>();
        var map = new int[mesh.NodeCount];
        for (var n = 0; n < mesh.NodeCount; n++)
        {
            var key = (source[3 * n] + 0.0f, source[3 * n + 1] + 0.0f, source[3 * n + 2] + 0.0f);
            if (!index.TryGetValue(key, out var at))
            {
                at = positions.Count / 3;
                index.Add(key, at);
                positions.Add(key.Item1);
                positions.Add(key.Item2);
                positions.Add(key.Item3);
            }

            map[n] = at;
        }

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

        var p = positions.ToArray();
        var t = triangles.ToArray();
        var nn = cornerNormals.ToArray();
        if (placement is { } move)
        {
            Moved(p, t, nn, move);
        }

        return new SolidMesh(p, t, faces, nn);
    }

    // The points moved by the placement, each from its single-precision place in double precision and rounded once, so points
    // that were one stay one; the normals turned with them; and the triangles wound the other way where the placement
    // reflects, so they still face out.
    private static void Moved(float[] positions, int[] triangles, float[] normals, Transform3D move)
    {
        for (var i = 0; i + 2 < positions.Length; i += 3)
        {
            var q = move * new Point3D(positions[i], positions[i + 1], positions[i + 2]);
            positions[i] = (float)q.X + 0.0f;
            positions[i + 1] = (float)q.Y + 0.0f;
            positions[i + 2] = (float)q.Z + 0.0f;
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
