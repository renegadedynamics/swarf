using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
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

    /// <summary>Kerf's mesh as Swarf takes it: the result, and every warning Kerf gave with it, to be said
    /// (<see cref="Said"/>).</summary>
    public sealed record Meshed(Result<SolidMesh> Result)
    {
        /// <summary>Kerf's warnings on the mesh, all of them, where it made one.</summary>
        public IReadOnlyList<Diagnostic> Warnings => Result.IsSuccess ? [.. Result.Diagnostics.Where(d => d.Severity == Severity.Warning)] : [];

        /// <summary>Every warning in Swarf's words, for the body called <paramref name="called"/> meshed to
        /// <paramref name="tolerance"/> ("0.01 mm").</summary>
        public IReadOnlyList<Notice> Said(string called, string tolerance) => SolidMesh.Said(Warnings, called, tolerance);
    }

    /// <summary>
    /// Kerf's mesh of the solid, on its points; Kerf's own failure, with its diagnostics, where Kerf couldn't mesh it, and
    /// every warning Kerf carried with a mesh. The one way Swarf takes a mesh it measures or writes (a source test finds any
    /// other), so no warning of Kerf's on it is left to each caller to pick out.
    /// </summary>
    public static Meshed Of(Shape solid, MeshOptions options, bool normals = false, IProgress<double>? progress = null,
                            CancellationToken cancellationToken = default) =>
        new(KerfSeam.With(solid.Mesh(options, progress, cancellationToken).Map(mesh => OnPoints(mesh, normals))));

    /// <summary>
    /// A shape's triangles as Kerf's shorthand gives them (its own tolerance for the shape), for code that reads figures
    /// off them (an imported face's triangles, a point inside a drawing's face). The shorthand raises its warnings into
    /// Kerf's capture scopes, every one open on the flow, so within a node's work they are the node's already
    /// (<see cref="KerfWarnings.Around"/>'s scope), and passed on again they would be said twice; and so within work outside a
    /// node that gathers them to say (<see cref="KerfWarnings.Gathered{T}"/>: Make editable, the one such caller). With no
    /// scope open at all there is no one to say them to: they are captured here and given to <see cref="Warned.KeepOnce"/>,
    /// which keeps them only within an exported Build's <see cref="Warned.Said"/> (and so, in Swarf, only in a test that
    /// begins one). One Swarf caller is there: the C# export writing a drawing's regions, which works out again which the
    /// node keeps, as the node did, so the same warnings are the node's, said on its value and in the export's header. The
    /// view's display meshes, which measure nothing, use Kerf's shorthand directly.
    /// </summary>
    public static Kerf.Modeling.ViewerMesh Triangulated(Shape shape)
    {
        if (KerfWarnings.InNode)
        {
            var made = Boxes.Triangulated(shape);
            Warned.KeepOnce(KerfSeam.Added); // a test's warning, which no scope of Kerf's saw
            return made;
        }

        using var raised = Kerf.Modeling.Warnings.Capture();
        var mesh = Boxes.Triangulated(shape);
        Warned.KeepOnce([.. raised.Diagnostics, .. KerfSeam.Added]);
        return mesh;
    }

    // What to try for any warning of a mesh.
    private const string LookAtIt = "Look at the mesh in a slicer before printing; a slightly different tolerance may mesh it.";

    /// <summary>
    /// Kerf's warnings on a mesh in Swarf's words, each with Kerf's own as its detail: a face further off than the tolerance
    /// (<see cref="BodyMeshes.OffTolerance(Diagnostic, string, string)"/>), edges whose points it couldn't share, faces it
    /// couldn't mesh, and any other warning said by <see cref="Explain"/> for the body's mesh, never dropped and never given
    /// another's words.
    /// </summary>
    public static IReadOnlyList<Notice> Said(IEnumerable<Diagnostic> warnings, string called, string tolerance)
    {
        var said = new List<Notice>();
        foreach (var d in warnings.Where(d => d.Severity == Severity.Warning))
        {
            if (d.Code == MeshDiagnostics.DeflectionExceeded)
            {
                said.Add(new Notice("swarf.mesh-off-tolerance", BodyMeshes.OffTolerance(d, called, tolerance)) { Detail = d.Message, Try = LookAtIt });
            }
            else if (d.Code == MeshDiagnostics.PointsUnshared)
            {
                said.Add(new Notice("swarf.mesh-points-unshared", $"Kerf couldn't share the points of some of {called}'s edges between the faces either side, so its mesh may be open there.")
                {
                    Detail = d.Message, Try = LookAtIt,
                });
            }
            else if (d.Code == MeshDiagnostics.FacesNotMeshed)
            {
                said.Add(new Notice("swarf.mesh-faces-left-out", $"Kerf couldn't mesh some of {called}'s faces, so the mesh has holes where they are.") { Detail = d.Message, Try = LookAtIt });
            }
            else
            {
                said.AddRange(Explain.Notices("mesh", null, null, [Notice.From(d)], noun: $"mesh of {called}"));
            }
        }

        return said;
    }

    // Each face's triangles on the shared points, those with two corners at one point left out (a sliver at a pole encloses
    // nothing), as Kerf's GetPointTriangles gives them, with each face's run and its corners' normals kept beside them.
    private static SolidMesh OnPoints(Kerf.Meshing.ShapeMesh mesh, bool normals)
    {
        var points = mesh.NodePointIndices.Span;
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

        return new SolidMesh(mesh.PointPositions.ToArray(), [.. triangles], faces, [.. cornerNormals]) { Source = mesh };
    }
}
