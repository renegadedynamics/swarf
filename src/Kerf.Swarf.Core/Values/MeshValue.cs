using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Values;

/// <summary>
/// A mesh (an STL's triangles, docs/format-4.md D19): a surface of flat triangles, shown, measured and placed as its
/// triangles, its health reported (<see cref="Imports.MeshHealth"/>). Where it is given to an input that takes one as a
/// solid (a Cut's tool, a Result's target; C28, the owner's ruling of 4 December 2026) it is the solid it bounds, made by
/// Kerf (<see cref="Imports.MeshTaken"/>); Mesh to solid makes that a node of its own. Equality by identity, as a solid's.
/// </summary>
/// <param name="Mesh">Its triangles, in millimetres, its nodes shared where the file's coincide.</param>
/// <param name="Shape">Kerf's face holding the same triangles with no surface, which the view draws.</param>
/// <param name="Health">What is sound and what isn't.</param>
public sealed record MeshValue(Imports.Triangles Mesh, Face Shape, Imports.MeshHealth Health) : Value
{
    public override ValueKind Kind => ValueKind.Mesh;

    public override string Summary => InWords.Plain(Worded);

    internal override string Worded =>
        Bodies.Count > 1 ? $"mesh of {Bodies.Count} bodies ({string.Join(", ", Bodies.Select(b => b.Name))}), {Health.Carrying}{From}" : $"mesh, {Health.Carrying}{From}";

    private string From => Imported is null ? "" : $", from {Imported}";

    /// <summary>The name of the file it was read from ("bracket.stl"), so whatever takes it as its solid can name it; null
    /// where none is known. Kept as it is moved and turned. Never part of what the value is.</summary>
    public string? File { get; init; }

    /// <summary>The node it was given from, as the taking node names it (<c>"bracket"</c>, <c>node 3</c>), set where it goes to
    /// an input that takes a mesh as its solid, so a refusal names it; null elsewhere. Never part of what the value is.</summary>
    public string? TakenFrom { get; init; }

    /// <summary>
    /// The bodies a 3MF's build places, each named as the file names it, with its own triangles and health: a mesh of
    /// several bodies is the bodies together (<see cref="Mesh"/>, its health theirs summed), and Mesh to solid makes a solid
    /// of each. Empty for an STL, which has no bodies: the whole mesh is one.
    /// </summary>
    public IReadOnlyList<MeshBody> Bodies { get; init; } = [];

    /// <summary>Where a 3MF's mesh came from, and the unit it was in, as the maker reads it ("box.3mf, in inches, converted to
    /// mm"); null for an STL's, whose unit its health says. Said in its summary. Never part of what the value is.</summary>
    public string? Imported { get; init; }

    /// <summary>The mesh as the view shows it: Kerf's face of triangles, as a model shape that is neither a solid nor a
    /// sketch, so nothing reads it as either.</summary>
    public ModelShape Shown => _shown ??= Mark(new Assembly((Shape)Shape));

    private Assembly? _shown;

    // A copy (`with`, its warnings changed, say) makes its own shape to show, so the shape maps back to the copy, never to
    // the value it was copied from (MeshValue.Of).
    private MeshValue(MeshValue original) : base(original)
    {
        (Mesh, Shape, Health) = (original.Mesh, original.Shape, original.Health);
        (Bodies, Imported, File, TakenFrom) = (original.Bodies, original.Imported, original.File, original.TakenFrom);
    }

    // The shapes the view is given for meshes, each with its mesh, so what measures a picked face can tell one for a
    // mesh's and say so, rather than read Kerf's area of a face with no surface; and so what exports or checks a list's
    // shapes can find a mesh's triangles from its shape alone, where no node stands behind it (a loop's list).
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModelShape, MeshValue> Meshes = new();

    private Assembly Mark(Assembly shown)
    {
        Meshes.AddOrUpdate(shown, this);
        return shown;
    }

    /// <summary>Whether a shape is a mesh's, as the view shows it (<see cref="Shown"/>).</summary>
    public static bool IsMesh(ModelShape shape) => Meshes.TryGetValue(shape, out _);

    /// <summary>The mesh a shape shows (<see cref="Shown"/>), or null for any other shape.</summary>
    public static MeshValue? Of(ModelShape shape) => Meshes.TryGetValue(shape, out var mesh) ? mesh : null;

    /// <summary>Its box, in millimetres.</summary>
    public (Point3D Min, Point3D Max) Box => Mesh.Box;

    public bool Equals(MeshValue? other) => other is not null && ReferenceEquals(Mesh, other.Mesh);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Mesh);
}

/// <summary>One body of a mesh (a 3MF's object as its build places it): its name, its triangles in millimetres, and its
/// health, worked out on its own, so one body's hole is that body's.</summary>
public sealed record MeshBody(string Name, Imports.Triangles Mesh, Imports.MeshHealth Health);
