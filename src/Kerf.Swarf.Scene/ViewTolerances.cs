using Kerf.Geometry;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Scene;

/// <summary>
/// The tolerances the view, Show and the assistant's pictures mesh a shape at, read through the box seam
/// (<see cref="Boxes.ViewTolerances"/>, C32): Kerf's own (<see cref="MeshOptions.For"/>), to the bit, wherever Kerf can
/// bound the shape; where it can't (a damaged face, Kerf 0.10.0-offline.18's decision 12602, whose box is the whole space)
/// a thousandth of its edges' extent, a fineness for drawing, never a size; its caller says so (<see cref="Unbounded"/>).
/// </summary>
public static class ViewTolerances
{
    /// <summary>The words a caller says where a shape can't be bounded: the seam's (<see cref="Boxes.Words"/>), and how it is drawn.</summary>
    public const string Unbounded = Boxes.Words + "; it is drawn by its edges' extent";

    /// <summary>The words a caller says where Kerf bounds a shape only by a box larger than it (its tight box fell back,
    /// C32): it is drawn as finely as that box allows, and its size isn't known exactly.</summary>
    public const string Coarse = Boxes.CoarseWords + "; it is drawn as finely as that larger box allows";

    /// <summary>What a caller says of a shape <see cref="For"/> calls not bounded: <see cref="Coarse"/> where a box larger
    /// than it is had, else <see cref="Unbounded"/>.</summary>
    public static string Said(IShape shape) => Boxes.Enclosure(shape).IsKnown ? Coarse : Unbounded;

    /// <summary>Whether a box bounds anything: neither Kerf's whole space nor open on any side.</summary>
    public static bool IsBounded(BoundingBox box) => Boxes.IsBounded(box);

    /// <summary>
    /// The tolerances to mesh <paramref name="shape"/> at for viewing, and whether Kerf could bound it. Throws where
    /// neither the shape nor its edges can be bounded, or its edges have no extent, as no tolerance would then be sensible.
    /// </summary>
    public static (MeshOptions Tolerances, bool Bounded) For(IShape shape) => Boxes.ViewTolerances(shape);
}
