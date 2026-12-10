using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// What Swarf checks of a shell's shape where Kerf's offset of a curved face can be quietly off (Kerf 0.10.0-offline.13, the
/// review of K-34; Kerf request 60). The volume, which can be off too, is measured finer wherever it is shown
/// (<see cref="Volumes"/>), since a warning on the node that made the solid was lost at the next.
/// </summary>
public static class OffsetChecks
{
    /// <summary>The warning that an outward shell's walls over a free-form face were extended to the opening approximately.</summary>
    public const string RimApproximate = "swarf.shell-rim-approximate";

    /// <summary>
    /// An outward shell with a warning where a free-form face of the solid (a spline turned or lofted, a B-spline or Bézier
    /// surface) meets an open face: Kerf extends such a wall's offset up to the opening by an approximation, so where it meets
    /// the opening it isn't exactly the offset (the leaning bowl shelled outward 2 mm: its rim a B-spline 0.003 mm out of
    /// round, the wall right away from it). A free-form face away from the openings isn't extended, so isn't said. Anything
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
        var meets = solid.Faces().Any(f => f.GeometryKind is GeometryKind.BSpline or GeometryKind.Bezier or GeometryKind.Revolution &&
                                           !open.Any(o => ((Shape)o).IsSame((Shape)f)) &&
                                           f.Edges().Any(e => rims.Any(r => r.IsSame((Shape)e))));
        if (!meets)
        {
            return made;
        }

        return part with
        {
            Warnings = [.. part.Warnings, new Notice(RimApproximate,
                "The shell is built, but its outside walls over the solid's free-form faces (a turned or lofted spline) are approximate where they " +
                "meet the open faces: Kerf extends them that far by an approximation, so the rim there may be slightly out of shape, and the volume a little off.")
            {
                Try = "Check the rim's size where it matters before printing; shelling inside keeps the outside exact.",
            }],
        };
    }
}
