using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Scene;

/// <summary>
/// The tolerances the view and the assistant's pictures mesh a shape at. Kerf's own (<see cref="MeshTolerances.For"/>, a
/// thousandth of the shape's box's diagonal) is absurd where Kerf can't bound the shape: a face with an edge it can't read
/// (a damaged shape's, Kerf 0.10.0-offline.18's decision 12602) on a surface that continues past its range, whose edge
/// doesn't lie on it, is boxed as the whole space, so the view meshed it at a deflection of 3.5e97 mm, six triangles,
/// without a word. Such a shape is meshed at a thousandth of its edges' box's diagonal instead, which every face's
/// boundary lies in, and its caller says so (<see cref="Bounded"/> false).
/// </summary>
public static class ViewTolerances
{
    // Kerf's figures in MeshTolerances.For: a deviation of 0.1% of the diagonal, an angle of 0.2 radians, and a millimetre's
    // thousandth for a shape with no size. Kept the same, to the bit, so a shape Kerf can bound meshes as it did.
    private const double Deviation = 0.1;
    private const double Angular = 0.2;
    private const double Sizeless = 1e-3;

    /// <summary>The words a caller says where a shape can't be bounded: what is wrong, and what can't be trusted.</summary>
    public const string Unbounded = "Kerf can't bound some of its faces (a damaged face, with an edge Kerf can't read), " +
                                    "so it is drawn as fine as its edges' extent asks, and its size, and anything placed or sized by its box, can't be trusted";

    /// <summary>Whether a box bounds anything: neither Kerf's whole space nor open on any side.</summary>
    public static bool IsBounded(BoundingBox box) => box.IsEmpty || !box.IsInfinite && double.IsFinite(box.Diagonal);

    /// <summary>
    /// The tolerances to mesh <paramref name="shape"/> at for viewing, and whether Kerf could bound it. Throws where neither
    /// the shape nor its edges can be bounded, as no tolerance would then be sensible and meshing could run for ever.
    /// </summary>
    public static (MeshTolerances Tolerances, bool Bounded) For(IShape shape)
    {
        var s = shape.AsShape();
        if (s.IsEmpty)
        {
            return (new MeshTolerances(Sizeless, Angular), true);
        }

        var box = s.Bounds();
        if (IsBounded(box))
        {
            return (Of(box.Diagonal), true);
        }

        var edges = s.AllEdges().Aggregate(BoundingBox.Empty, (b, e) => b.Union(((Shape)e).Bounds()));
        if (edges.IsEmpty || !IsBounded(edges))
        {
            throw new InvalidOperationException("Kerf can't bound the shape or its edges (a damaged face), so it can't be meshed to be drawn.");
        }

        return (Of(edges.Diagonal), false);
    }

    /// <summary>The shape's mesh for viewing, at <see cref="For"/>'s tolerances.</summary>
    public static ShapeMesh Mesh(IShape shape) => shape.Triangulate(For(shape).Tolerances);

    private static MeshTolerances Of(double diagonal) => new(diagonal > Constants.Tolerance ? diagonal * Deviation / 100 : Sizeless, Angular);
}
