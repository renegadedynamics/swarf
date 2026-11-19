using System.Numerics;

namespace Kerf.Swarf.Viewer;

/// <summary>
/// A section plane (vision.md: seeing inside): everything on the far side of the plane, where Normal · p > Offset, is cut
/// away, drawn nowhere and picked never; where the plane passes through a solid it shows a filled, hatched cap.
/// </summary>
public readonly record struct SectionPlane(Vector3 Normal, float Offset)
{
    /// <summary>The plane's equation for the shaders: a point is cut away where (p, 1) · Equation > 0.</summary>
    public Vector4 Equation => new(Normal, -Offset);

    /// <summary>Whether a point is kept, with a little slack so a cap's own edges aren't lost.</summary>
    public bool Keeps(Vector3 point) => Vector3.Dot(Normal, point) <= Offset + 1e-4f * MathF.Max(1, MathF.Abs(Offset));
}

/// <summary>
/// A section box (vision.md: section planes and boxes), square to the axes: what's outside it is cut away, drawn nowhere
/// and picked never; where a face passes through a solid it shows a cap, as a plane's does.
/// </summary>
public readonly record struct SectionBox(Vector3 Min, Vector3 Max)
{
    /// <summary>Its six faces as section planes, each cutting away what's beyond it: +X, −X, +Y, −Y, +Z, −Z.</summary>
    public IReadOnlyList<SectionPlane> Planes =>
    [
        new(Vector3.UnitX, Max.X), new(-Vector3.UnitX, -Min.X),
        new(Vector3.UnitY, Max.Y), new(-Vector3.UnitY, -Min.Y),
        new(Vector3.UnitZ, Max.Z), new(-Vector3.UnitZ, -Min.Z),
    ];

    /// <summary>This box with one face (by its index in <see cref="Planes"/>) moved to an offset along its normal, kept
    /// at least <paramref name="gap"/> from the face opposite.</summary>
    public SectionBox WithFace(int face, float offset, float gap)
    {
        var axis = face / 2;
        float Get(Vector3 v) => axis switch { 0 => v.X, 1 => v.Y, _ => v.Z };
        Vector3 Set(Vector3 v, float x) => axis switch { 0 => v with { X = x }, 1 => v with { Y = x }, _ => v with { Z = x } };
        return face % 2 == 0
            ? this with { Max = Set(Max, MathF.Max(offset, Get(Min) + gap)) }
            : this with { Min = Set(Min, MathF.Min(-offset, Get(Max) - gap)) };
    }
}
