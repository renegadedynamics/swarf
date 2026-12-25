using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// What Swarf checks of a shell's shape where Kerf's offset of a curved face is approximate at an opening (Kerf #162), for as long as that lasts (C37:
/// KerfStillTests says when it can go). The volume, which can be off too, is measured finer wherever it is shown
/// (<see cref="Volumes"/>), since a warning on the node that made the solid was lost at the next.
/// </summary>
public static class OffsetChecks
{
    /// <summary>The warning that an outward shell's walls over a free-form face were extended to the opening approximately.</summary>
    public const string RimApproximate = "swarf.shell-rim-approximate";

    /// <summary>
    /// An outward shell with a warning where a free-form face of the solid (a lofted one, a B-spline or Bézier
    /// surface) meets an open face: Kerf extends such a wall's offset up to the opening by an approximation, so where it meets
    /// the opening it isn't exactly the offset (a lofted cup shelled outward 2 mm: its rim 0.0006 mm out of
    /// round, the wall right away from it). A turned spline's is exact in Kerf 0.13.0, so it isn't said of one. A free-form face away from the openings isn't extended, so isn't said. Anything
    /// else is returned as it is.
    /// </summary>
    public static Value Rim(Value made, Part solid, IEnumerable<Face> openings, bool outward)
    {
        if (!outward || made is not PartValue part)
        {
            return made;
        }

        var open = openings.ToList();
        var rims = open.SelectMany(o => o.Edges()).Select(e => (Shape)e).ToList();
        var meets = solid.Faces().Any(f => f.GeometryKind is GeometryKind.BSpline or GeometryKind.Bezier &&
                                           !open.Any(o => ((Shape)o).IsSame((Shape)f)) &&
                                           f.Edges().Any(e => rims.Any(r => r.IsSame((Shape)e))));
        if (!meets)
        {
            return made;
        }

        return part with
        {
            Warnings = [.. part.Warnings, new Notice(RimApproximate,
                "The shell is built, but its outside walls over the solid's free-form faces (lofted ones) are approximate where they " +
                "meet the open faces: Kerf extends them that far by an approximation, so the rim there may be slightly out of shape, and the volume a little off.")
            {
                Try = "Check the rim's size where it matters before printing; shelling inside keeps the outside exact.",
            }],
        };
    }
}
