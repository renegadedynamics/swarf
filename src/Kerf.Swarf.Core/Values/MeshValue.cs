using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Values;

/// <summary>
/// A mesh (an STL's triangles, docs/format-4.md D19): a surface of flat triangles with no solid inside it as far as Kerf
/// knows, so not a solid and never shown or passed as one. It is shown, measured and placed, and its health is reported
/// (<see cref="Imports.MeshHealth"/>); Mesh to solid makes a solid of a sound one, as an explicit step. Equality by
/// identity, as a solid's.
/// </summary>
/// <param name="Mesh">Its triangles, in millimetres, its nodes shared where the file's coincide.</param>
/// <param name="Shape">Kerf's face holding the same triangles with no surface, which the view draws.</param>
/// <param name="Health">What is sound and what isn't.</param>
public sealed record MeshValue(Imports.Triangles Mesh, Face Shape, Imports.MeshHealth Health) : Value
{
    public override ValueKind Kind => ValueKind.Mesh;

    public override string Summary => $"mesh, {Health.Said}";

    /// <summary>The mesh as the view shows it: Kerf's face of triangles, as a model shape that is neither a solid nor a
    /// sketch, so nothing reads it as either.</summary>
    public ModelShape Shown => _shown ??= Mark(new Assembly((Shape)Shape));

    private Assembly? _shown;

    // The shapes the view is given for meshes, so what measures a picked face can tell one for a mesh's and say so,
    // rather than read Kerf's area of a face with no surface.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModelShape, object> Meshes = new();

    private static Assembly Mark(Assembly shown)
    {
        Meshes.AddOrUpdate(shown, Meshes);
        return shown;
    }

    /// <summary>Whether a shape is a mesh's, as the view shows it (<see cref="Shown"/>).</summary>
    public static bool IsMesh(ModelShape shape) => Meshes.TryGetValue(shape, out _);

    /// <summary>Its box, in millimetres.</summary>
    public (Point3D Min, Point3D Max) Box => Mesh.Box;

    public bool Equals(MeshValue? other) => other is not null && ReferenceEquals(Mesh, other.Mesh);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Mesh);
}
