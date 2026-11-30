using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// What Swarf checks of a solid Kerf made by offsetting faces (Shell, Thicken), as Kerf's own measures of it can be quietly
/// off (Kerf 0.10.0-offline.13, the review of K-34).
/// </summary>
public static class OffsetChecks
{
    /// <summary>The warning that the volume Kerf measures at its usual precision isn't confirmed by a finer measure.</summary>
    public const string VolumeOff = "swarf.volume-unconfirmed";

    /// <summary>The warning that an outward shell's walls over a free-form face were extended to the opening approximately.</summary>
    public const string RimApproximate = "swarf.shell-rim-approximate";

    // The volume a solid shows (Kerf.Modeling's Volume) is integrated to a relative 1e-6, each face checked against one ten
    // times finer, yet a face on an offset surface can agree with itself there and still be far out: the leaning bowl
    // shelled outward 0.5 mm reads 7115.3737 at 1e-6 and 7115.3741 at 1e-8, and 7126.2127 at 1e-10, against 7126.2145 by
    // Pappus worked apart from Kerf (0.15% low, unsaid). A check at 1e-8 would pass it, so the finer measure is 1e-10. It
    // costs the default's time again or twice it (the leaning bowl shelled in 2 mm: 2.6 s and 5.9 s on a loaded machine;
    // an M8 bolt's, were it checked, 0.2 s and 0.45 s), so only a result with a face on an offset surface is checked, the
    // faces where it went wrong: a shell or thickening of planes, cylinders, cones, spheres and tori makes faces of the same
    // kinds, measured in closed form.
    private const double Finer = 1e-10;

    // The two measures agree to this, relatively, or the volume is said to be off.
    private const double Agree = 1e-6;

    /// <summary>
    /// The solid made, with a warning where its volume at Kerf's usual precision differs from a finer measure by more than
    /// a part in a million, or where it couldn't be measured finer. Anything else is returned as it is.
    /// </summary>
    public static Value Volume(Value made, string noun)
    {
        if (made is not PartValue part || !part.Part.Faces().Any(f => f.GeomType == GeomType.Offset))
        {
            return made;
        }

        double shown, finer;
        try
        {
            shown = part.Part.Volume;
            finer = ((Shape)part.Part).IntegrateVolume(new MassOptions { Tolerance = Finer });
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return part with
            {
                Warnings = [.. part.Warnings, new Notice(VolumeOff, $"The {noun}'s volume couldn't be confirmed: Kerf couldn't measure it more finely than it shows it, so the volume shown may be off.")
                {
                    Try = "Treat the volume as approximate; check the part's size in the view or in a slicer before relying on it.",
                    Detail = ErrorValue.Words(e.Message),
                }],
            };
        }

        if (Math.Abs(shown - finer) <= Agree * Math.Abs(finer))
        {
            return made;
        }

        var off = Math.Abs(shown - finer) / Math.Abs(finer);
        return part with
        {
            Warnings = [.. part.Warnings, new Notice(VolumeOff,
                $"The {noun} is built, but its volume as shown, {NumberValue.Format(shown)} mm³, isn't confirmed: measured more finely it is " +
                $"{NumberValue.Format(finer)} mm³, {Percent(off)} {(finer > shown ? "more" : "less")}. Kerf's usual measure of a face offset from a curved one can be off so; the finer figure is the nearer.")
            {
                Try = $"Take the volume as {NumberValue.Format(finer)} mm³; anything worked out from the volume shown (a weight, say) is off by as much.",
            }],
        };
    }

    /// <summary>
    /// An outward shell of a solid with a free-form face (a spline turned or lofted, a B-spline or Bézier surface) among its
    /// walls, with a warning: Kerf extends such a wall's offset up to the open face by an approximation, so where the wall
    /// meets the opening it isn't exactly the offset (the leaning bowl shelled outward 2 mm: its rim a B-spline 0.003 mm out
    /// of round, the wall right away from it). Anything else is returned as it is.
    /// </summary>
    public static Value Rim(Value made, Part solid, IEnumerable<Face> openings, bool outward)
    {
        if (!outward || made is not PartValue part)
        {
            return made;
        }

        var open = openings.ToList();
        var freeForm = solid.Faces().Any(f => f.GeomType is GeomType.BSpline or GeomType.Bezier or GeomType.Revolution &&
                                              !open.Any(o => ((Shape)o).IsSame((Shape)f)));
        if (!freeForm)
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

    private static string Percent(double fraction) =>
        fraction >= 0.001 ? $"{NumberValue.Format(Math.Round(fraction * 100, 2))}%" : $"{Checks.AtMost(fraction * 100)}%";
}
