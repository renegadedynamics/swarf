using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Export;

/// <summary>
/// A solid's mesh on its shared points, as every file and check Swarf makes from a mesh takes it: an STL's and a 3MF's
/// bodies (<see cref="BodyMeshes"/>) and the print and fit checks'. Kerf (from 0.10.0, its decision 4701, Swarf's request
/// 47) meshes a solid as drawn, applies its own placement last, once, in double precision, and shares each vertex's and
/// each edge's points between the faces meeting there by the shape's topology: so a solid moved, turned or placed by any
/// steps meshes as its as-drawn mesh moved, and is closed wherever that is. This reads Kerf's points and triangles on them,
/// in Kerf's order of faces, and keeps each face's run of triangles and, where asked, each corner's normal. A mesh still
/// open for any other reason is said (<c>swarf.mesh-open</c>), and an edge whose points Kerf couldn't share is Kerf's
/// warning, said by the export (<c>swarf.mesh-points-unshared</c>).
/// </summary>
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

    /// <summary>Kerf's mesh these are read from, which Kerf's writers write as it is (an STL's or a 3MF's body).</summary>
    public Kerf.Meshing.ShapeMesh? Source { get; init; }

    /// <summary>Kerf's mesh of the solid, on its points; Kerf's own failure, with its diagnostics, where Kerf couldn't mesh it,
    /// and Kerf's warnings carried with a mesh.</summary>
    public static Result<SolidMesh> Of(Shape solid, MeshOptions options, bool normals = false, IProgress<double>? progress = null,
                                       CancellationToken cancellationToken = default) =>
        solid.Mesh(options, progress, cancellationToken).Map(mesh => OnPoints(mesh, normals));

    // Each face's triangles on the shared points, those with two corners at one point left out (a sliver at a pole encloses
    // nothing), as Kerf's GetPointTriangles gives them, with each face's run and its corners' normals kept beside them.
    private static SolidMesh OnPoints(Kerf.Meshing.ShapeMesh mesh, bool normals)
    {
        var points = mesh.NodePoints.Span;
        var sourceNormals = mesh.Normals.Span;
        var triangles = new List<int>(mesh.TriangleCount * 3);
        var cornerNormals = new List<float>(normals ? mesh.TriangleCount * 9 : 0);
        var faces = new List<(int, int)>(mesh.Faces.Count);
        foreach (var face in mesh.Faces)
        {
            var own = face.Triangles.Span;
            var first = triangles.Count / 3;
            for (var i = 0; i + 2 < own.Length; i += 3)
            {
                var (a, b, c) = (points[face.FirstNode + own[i]], points[face.FirstNode + own[i + 1]], points[face.FirstNode + own[i + 2]]);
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

        return new SolidMesh(mesh.Points.ToArray(), [.. triangles], faces, [.. cornerNormals]) { Source = mesh };
    }
}
