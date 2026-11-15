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
