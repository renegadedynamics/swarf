using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Scene;

/// <summary>
/// The tolerances the view, Show and the assistant's pictures mesh a shape at, read through the box seam
/// (<see cref="Boxes.ViewTolerances"/>, C32): Kerf's own (<see cref="MeshTolerances.For"/>), to the bit, wherever Kerf can
/// bound the shape; where it can't (a damaged face, Kerf 0.10.0-offline.18's decision 12602, whose box is the whole space)
/// a thousandth of its edges' extent, a fineness for drawing, never a size; its caller says so (<see cref="Unbounded"/>).
/// </summary>
public static class ViewTolerances
{
    /// <summary>The words a caller says where a shape can't be bounded: what is wrong, and what can't be trusted.</summary>
    public const string Unbounded = "Kerf can't bound some of its faces (a damaged face, with an edge Kerf can't read), " +
                                    "so it is drawn as fine as its edges' extent asks, and its size, and anything placed or sized by its box, can't be trusted";

    /// <summary>Whether a box bounds anything: neither Kerf's whole space nor open on any side.</summary>
    public static bool IsBounded(BoundingBox box) => Boxes.IsBounded(box);

    /// <summary>
    /// The tolerances to mesh <paramref name="shape"/> at for viewing, and whether Kerf could bound it. Throws where
    /// neither the shape nor its edges can be bounded, or its edges have no extent, as no tolerance would then be sensible.
    /// </summary>
    public static (MeshTolerances Tolerances, bool Bounded) For(IShape shape) => Boxes.ViewTolerances(shape);
}
