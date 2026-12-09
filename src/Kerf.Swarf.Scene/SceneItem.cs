using Kerf.Meshing;
using System.Numerics;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Scene;

/// <summary>
/// One drawable item: a Kerf result, meshed, with the id its host chose (C17; Swarf uses the node id and a path). Faces,
/// edges and vertices keep Kerf's numbering: Kerf's <see cref="ViewerMesh"/> lists them in the order of the shape's
/// <c>Faces()</c>, <c>Edges()</c> and <c>Vertices()</c>, so an index picked here is the index of the subshape there.
/// Immutable; the arrays are plain so the viewer can upload them as they are. Making one meshes the shape and builds
/// its triangle tree, which takes a while for a big shape, so make items off the UI thread (C18).
/// </summary>
public sealed class SceneItem
{
    /// <summary>Floats a vertex in <see cref="Vertices"/>: position, then normal.</summary>
    public const int VertexStride = 6;

    public string Id { get; }

    /// <summary>Per vertex: x, y, z, nx, ny, nz. Every face's vertices, face after face.</summary>
    public float[] Vertices { get; }

    /// <summary>Three vertex numbers a triangle, face after face, so each face's triangles are one run.</summary>
    public uint[] Indices { get; }

    /// <summary>Per face, its first triangle; one more entry at the end, the triangle count.</summary>
    public int[] FaceTriangles { get; }

    /// <summary>Per segment end: x, y, z; two ends a segment, edge after edge.</summary>
    public float[] EdgePoints { get; }

    /// <summary>Per edge, its first segment; one more entry at the end, the segment count.</summary>
    public int[] EdgeSegments { get; }

    /// <summary>The vertices' positions, in Kerf's order.</summary>
    public Vector3[] Points { get; }

    public Bounds Bounds { get; }
    public TriangleTree Tree { get; }

    public int FaceCount => FaceTriangles.Length - 1;
    public int EdgeCount => EdgeSegments.Length - 1;
    public int VertexCount => Points.Length;
    public int TriangleCount => Indices.Length / 3;
    public int SegmentCount => EdgePoints.Length / 6;

    private readonly int[] _triangleFace;
    private readonly Bounds[] _edgeBounds;

    /// <summary>Makes an item from arrays laid out as the properties describe (checked: a malformed item is an error).</summary>
    public SceneItem(string id, float[] vertices, uint[] indices, int[] faceTriangles, float[] edgePoints, int[] edgeSegments, Vector3[] points)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        Check(vertices.Length % VertexStride == 0, "the vertex buffer isn't whole vertices");
        Check(indices.Length % 3 == 0, "the index buffer isn't whole triangles");
        Check(edgePoints.Length % 6 == 0, "the edge buffer isn't whole segments");
        Check(Runs(faceTriangles, indices.Length / 3), "the faces' triangle runs don't cover the triangles in order");
        Check(Runs(edgeSegments, edgePoints.Length / 6), "the edges' segment runs don't cover the segments in order");
        var vertexCount = (uint)(vertices.Length / VertexStride);
        Check(indices.All(i => i < vertexCount), "an index is past the last vertex");

        (Id, Vertices, Indices, FaceTriangles, EdgePoints, EdgeSegments, Points) = (id, vertices, indices, faceTriangles, edgePoints, edgeSegments, points);

        var bounds = Bounds.Empty;
        for (var i = 0; i < vertices.Length; i += VertexStride)
        {
            bounds = bounds.Including(new Vector3(vertices[i], vertices[i + 1], vertices[i + 2]));
        }

        _edgeBounds = new Bounds[EdgeCount];
        for (var e = 0; e < EdgeCount; e++)
        {
            var b = Bounds.Empty;
            for (var p = EdgeSegments[e] * 2; p < EdgeSegments[e + 1] * 2; p++)
            {
                b = b.Including(EdgePoint(p));
            }

            _edgeBounds[e] = b;
            bounds = bounds.Union(b);
        }

        foreach (var p in points)
        {
            bounds = bounds.Including(p);
        }

        Bounds = bounds;
        _triangleFace = new int[TriangleCount];
        for (var f = 0; f < FaceCount; f++)
        {
            _triangleFace.AsSpan(FaceTriangles[f], FaceTriangles[f + 1] - FaceTriangles[f]).Fill(f);
        }

        Tree = new TriangleTree(vertices, VertexStride, indices);
    }

    private static bool Runs(int[] starts, int total)
    {
        if (starts.Length == 0 || starts[0] != 0 || starts[^1] != total)
        {
            return false;
        }

        for (var i = 1; i < starts.Length; i++)
        {
            if (starts[i] < starts[i - 1])
            {
                return false;
            }
        }

        return true;
    }

    private static void Check(bool ok, string what)
    {
        if (!ok)
        {
            throw new ArgumentException($"A malformed scene item: {what}.");
        }
    }

    /// <summary>Meshes a shape (by default at <see cref="ViewTolerances.For"/> it, Kerf's own tolerances where Kerf can bound
    /// it) and makes an item of it.</summary>
    public static SceneItem FromShape(string id, IShape shape, MeshOptions? tolerances = null) =>
        FromMesh(id, shape.Triangulate(tolerances ?? ViewTolerances.For(shape).Tolerances));

    /// <summary>Makes an item from Kerf's mesh of a shape, keeping its numbering.</summary>
    public static SceneItem FromMesh(string id, ViewerMesh mesh)
    {
        var vertices = new float[mesh.NodeCount * VertexStride];
        var indices = new uint[mesh.TriangleCount * 3];
        var faceTriangles = new int[mesh.Faces.Count + 1];
        int v = 0, i = 0;
        for (var f = 0; f < mesh.Faces.Count; f++)
        {
            var face = mesh.Faces[f];
            var positions = face.NodePositions.Span;
            var normals = face.Normals.Span;
            var first = (uint)(v / VertexStride);
            for (var n = 0; n < face.NodeCount; n++)
            {
                positions.Slice(n * 3, 3).CopyTo(vertices.AsSpan(v));
                normals.Slice(n * 3, 3).CopyTo(vertices.AsSpan(v + 3));
                v += VertexStride;
            }

            foreach (var index in face.Triangles.Span)
            {
                indices[i++] = first + (uint)index;
            }

            faceTriangles[f + 1] = i / 3;
        }

        var edgeSegments = new int[mesh.Edges.Count + 1];
        var segments = mesh.Edges.Sum(e => Math.Max(0, e.PointCount - 1));
        var edgePoints = new float[segments * 6];
        var s = 0;
        for (var e = 0; e < mesh.Edges.Count; e++)
        {
            var points = mesh.Edges[e].Positions.Span;
            for (var p = 0; p + 1 < mesh.Edges[e].PointCount; p++)
            {
                points.Slice(p * 3, 6).CopyTo(edgePoints.AsSpan(s * 6));
                s++;
            }

            edgeSegments[e + 1] = s;
        }

        var vertexPoints = mesh.VertexPositions.Select(p => new Vector3((float)p.X, (float)p.Y, (float)p.Z)).ToArray();
        return new SceneItem(id, vertices, indices, faceTriangles, edgePoints, edgeSegments, vertexPoints);
    }

    /// <summary>
    /// The surface's normal where a ray first meets a face, from the mesh's normals at its triangle's corners (so a
    /// curved face gives the normal at that point, not its triangle's), turned towards where the ray comes from; null if
    /// the ray misses the face.
    /// </summary>
    public Vector3? NormalAt(int face, Ray ray)
    {
        if (face < 0 || face >= FaceCount)
        {
            return null;
        }

        (float T, int Triangle, float U, float V)? nearest = null;
        for (var t = FaceTriangles[face]; t < FaceTriangles[face + 1]; t++)
        {
            var (a, b, c) = Tree.Corners(t);
            // Möller and Trumbore's ray and triangle test.
            var (ab, ac) = (b - a, c - a);
            var p = Vector3.Cross(ray.Direction, ac);
            var det = Vector3.Dot(ab, p);
            if (MathF.Abs(det) < 1e-12f)
            {
                continue;
            }

            var s = ray.Origin - a;
            var u = Vector3.Dot(s, p) / det;
            var q = Vector3.Cross(s, ab);
            var v = Vector3.Dot(ray.Direction, q) / det;
            var along = Vector3.Dot(ac, q) / det;
            const float slack = 1e-4f;
            if (u < -slack || v < -slack || u + v > 1 + slack || along < 0 || nearest is { } n && n.T <= along)
            {
                continue;
            }

            nearest = (along, t, u, v);
        }

        if (nearest is not { } hit)
        {
            return null;
        }

        Vector3 Normal(int corner)
        {
            var at = (int)Indices[hit.Triangle * 3 + corner] * VertexStride + 3;
            return new Vector3(Vertices[at], Vertices[at + 1], Vertices[at + 2]);
        }

        var normal = Normal(0) * (1 - hit.U - hit.V) + Normal(1) * hit.U + Normal(2) * hit.V;
        if (normal.LengthSquared() < 1e-12f)
        {
            var (a, b, c) = Tree.Corners(hit.Triangle);
            normal = Vector3.Cross(b - a, c - a);
        }

        normal = Vector3.Normalize(normal);
        return Vector3.Dot(normal, ray.Direction) > 0 ? -normal : normal;
    }

    /// <summary>The face a triangle belongs to.</summary>
    public int FaceOf(int triangle) => _triangleFace[triangle];

    /// <summary>One end of a segment: point <paramref name="p"/> of <see cref="EdgePoints"/> (two a segment).</summary>
    public Vector3 EdgePoint(int p) => new(EdgePoints[p * 3], EdgePoints[p * 3 + 1], EdgePoints[p * 3 + 2]);

    public Bounds EdgeBounds(int edge) => _edgeBounds[edge];

    /// <summary>The bounds of one element.</summary>
    public Bounds BoundsOf(ElementKind kind, int index)
    {
        switch (kind)
        {
            case ElementKind.Face:
                var b = Bounds.Empty;
                for (var i = FaceTriangles[index] * 3; i < FaceTriangles[index + 1] * 3; i++)
                {
                    b = b.Including(Tree.Position(Indices[i]));
                }

                return b;
            case ElementKind.Edge:
                return _edgeBounds[index];
            default:
                return Bounds.Empty.Including(Points[index]);
        }
    }

    /// <summary>How many elements of a kind the item has.</summary>
    public int Count(ElementKind kind) => kind switch
    {
        ElementKind.Face => FaceCount,
        ElementKind.Edge => EdgeCount,
        _ => VertexCount,
    };
}
