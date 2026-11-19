using System.Numerics;

namespace Kerf.Swarf.Scene;

/// <summary>What kind of part of a shape an element is.</summary>
public enum ElementKind
{
    Face,
    Edge,
    Vertex,
}

/// <summary>Which kinds of element picking may return: the selection filter (vision.md).</summary>
[Flags]
public enum ElementKinds
{
    None = 0,
    Faces = 1,
    Edges = 2,
    Vertices = 4,
    All = Faces | Edges | Vertices,
}

/// <summary>
/// One face, edge or vertex of one scene item (C17): the item's id, chosen by the host, and the element's index as the
/// kernel numbers the result's subshapes (the order of <c>Faces()</c>, <c>Edges()</c> and <c>Vertices()</c>).
/// </summary>
public readonly record struct ElementRef(string Item, ElementKind Kind, int Index)
{
    public override string ToString() => $"{Item} {Kind.ToString().ToLowerInvariant()} {Index}";
}

/// <summary>An axis-aligned box. <see cref="Empty"/> contains nothing and is the identity for <see cref="Union"/>.</summary>
public readonly record struct Bounds(Vector3 Min, Vector3 Max)
{
    public static Bounds Empty { get; } = new(new Vector3(float.PositiveInfinity), new Vector3(float.NegativeInfinity));

    public bool IsEmpty => Min.X > Max.X || Min.Y > Max.Y || Min.Z > Max.Z;
    public Vector3 Centre => (Min + Max) / 2;
    public Vector3 Size => IsEmpty ? Vector3.Zero : Max - Min;
    public float Diagonal => Size.Length();

    public Bounds Union(Bounds other) => new(Vector3.Min(Min, other.Min), Vector3.Max(Max, other.Max));
    public Bounds Including(Vector3 point) => new(Vector3.Min(Min, point), Vector3.Max(Max, point));

    /// <summary>The eight corners (meaningless when empty).</summary>
    public Vector3[] Corners() =>
    [
        new(Min.X, Min.Y, Min.Z), new(Max.X, Min.Y, Min.Z), new(Min.X, Max.Y, Min.Z), new(Max.X, Max.Y, Min.Z),
        new(Min.X, Min.Y, Max.Z), new(Max.X, Min.Y, Max.Z), new(Min.X, Max.Y, Max.Z), new(Max.X, Max.Y, Max.Z),
    ];

    /// <summary>Where a ray enters the box (0 if it starts inside), or null if it misses it.</summary>
    public float? Enter(Ray ray)
    {
        if (IsEmpty)
        {
            return null;
        }

        var inv = Vector3.One / ray.Direction;
        var t1 = (Min - ray.Origin) * inv;
        var t2 = (Max - ray.Origin) * inv;
        var near = Vector3.Min(t1, t2);
        var far = Vector3.Max(t1, t2);
        var tNear = MathF.Max(MathF.Max(near.X, near.Y), MathF.Max(near.Z, 0));
        var tFar = MathF.Min(MathF.Min(far.X, far.Y), far.Z);
        return tNear <= tFar ? tNear : null;
    }

    /// <summary>These bounds moved by an offset.</summary>
    public Bounds Moved(Vector3 by) => IsEmpty ? this : new(Min + by, Max + by);

    public Bounds Inflated(float by) => IsEmpty ? this : new(Min - new Vector3(by), Max + new Vector3(by));
}

/// <summary>A ray: points <c>Origin + t * Direction</c> for t ≥ 0. Distances along it are in units of the direction.</summary>
public readonly record struct Ray(Vector3 Origin, Vector3 Direction)
{
    public Vector3 At(float t) => Origin + Direction * t;
}
