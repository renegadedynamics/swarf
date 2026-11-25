using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a thread's tools take out of a part, worked independently of Kerf and of Threads' own volume checks (the review of
/// Kerf 0.10.0-offline.5's adoption, 25 November 2026): at each angle round the axis and each height along it, the union
/// of the radial spans the tools cover, integrated by the midpoint rule (240 angles, 300 heights a pitch). The screw at
/// angle θ covers the heights from its bottom plus θ's share of a pitch for its turns, radially between its plain wall and
/// the form's side (ISO 68-1, <see cref="Threads.Side"/>); the core, the bore, the lead-in's cone, the plain bores at the
/// ends and a bolt's chamfer ring are round. Hand and phase don't change the volume. Agrees with Pappus and with
/// <see cref="Threads.LeadInTakes"/> where they apply. The midpoint rule's own error, from the helix's ends and the round
/// tools' edges, falls as the square of the step (it reached 2e-4 of what is taken on a short thread at this resolution),
/// so a figure is judged by <see cref="Judge"/>: worked at this resolution and twice it, and extrapolated (Richardson's).
/// </summary>
internal static class ThreadVolumes
{
    /// <summary>
    /// What a thread's tools take, worked at this resolution and twice it and extrapolated (the finer and a third of what it
    /// moved, as the rule's error falls as the step's square), and how far a cut may be from it: 5e-5 of it (a short M12
    /// blind hole stays 3.6e-5 from Kerf's figure however finely it is worked, a difference not found) and a third of what
    /// the finer moved (what is left of the rule's error).
    /// </summary>
    public static (double Taken, double Allowed) Judge(System.Func<int, double> worked)
    {
        var (coarse, fine) = (worked(1), worked(2));
        var moved = Math.Abs(fine - coarse);
        return (fine + (fine - coarse) / 3, 5e-5 * fine + moved / 3);
    }

    private const int Angles = 240;
    private const double HeightsAPitch = 300;

    // The form's side's radius a height s from a crest's middle, a pitch tall.
    private static double Side(double rMajor, double rMinor, double pitch, double s)
    {
        var side = Threads.Side(rMajor, rMinor, pitch);
        for (var k = 0; k + 1 < side.Length; k++)
        {
            if (s <= side[k + 1].Z)
            {
                var t = (s - side[k].Z) / (side[k + 1].Z - side[k].Z);
                return side[k].R + t * (side[k + 1].R - side[k].R);
            }
        }

        return side[^1].R;
    }

    // The area, over a radian, of the union of radial spans: the integral of r dr over it.
    private static double Union(List<(double A, double B)> spans)
    {
        spans.Sort((x, y) => x.A.CompareTo(y.A));
        double sum = 0, a = double.NaN, b = double.NaN;
        foreach (var (x, y) in spans)
        {
            if (y <= x)
            {
                continue;
            }

            if (double.IsNaN(a))
            {
                (a, b) = (x, y);
            }
            else if (x <= b)
            {
                b = Math.Max(b, y);
            }
            else
            {
                sum += (b * b - a * a) / 2;
                (a, b) = (x, y);
            }
        }

        return double.IsNaN(a) ? sum : sum + (b * b - a * a) / 2;
    }

    // The integral over every angle and every height of the part from low to 0 of what the spans at each give.
    private static double Integrate(double low, double pitch, Action<double, double, List<(double, double)>> spans, int finer = 1)
    {
        var angles = Angles * finer;
        var steps = (int)Math.Ceiling(-low / pitch * HeightsAPitch * finer);
        var dz = -low / steps;
        var total = 0.0;
        var at = new List<(double, double)>(8);
        for (var j = 0; j < angles; j++)
        {
            var share = (j + 0.5) / angles;
            for (var i = 0; i < steps; i++)
            {
                at.Clear();
                spans(share, low + (i + 0.5) * dz, at);
                total += Union(at);
            }
        }

        return total * 2 * Math.PI / angles * dz;
    }

    /// <summary>
    /// What a threaded hole's tools take from a part solid from <paramref name="low"/> up to its top at 0, about the hole's
    /// axis (all of it within the tools' reach of the axis), as <see cref="Threads.HoleTool"/> and Tapped's ends make them.
    /// </summary>
    public static double Hole(double major, double pitch, double allowance, double reach, bool through, double? threadDepth, bool leadIn, double low, int finer = 1)
    {
        var rMajor = (major + allowance) / 2;
        var rMinor = (Threads.MinorOf(major, pitch) + allowance) / 2;
        var inner = rMinor / 2;
        var core = (inner + rMinor) / 2;
        var bottom = Threads.ScrewBottom(reach, through, threadDepth, pitch);
        var turns = Threads.TurnsReaching(bottom, 1.5 * pitch, pitch);
        var floor = through ? -reach - pitch / 2 : -reach;
        var coreBottom = bottom + 1.25 * pitch;
        var bored = threadDepth is not null || !through;
        var boreTop = bottom + 1.5 * pitch;
        var mouth = Threads.LeadInMouth(major, pitch, allowance);
        var coneLow = -(mouth - rMinor * 0.625);
        return Integrate(low, pitch, (share, z, at) =>
        {
            var w = z - bottom - share * pitch;
            if (w >= 0 && w <= turns * pitch)
            {
                at.Add((inner, Side(rMajor, rMinor, pitch, w % pitch - pitch / 2)));
            }

            if (z >= coreBottom && z <= pitch / 2)
            {
                at.Add((0, core));
            }

            if (bored && z >= floor && z <= boreTop)
            {
                at.Add((0, rMinor - Threads.Hair));
            }

            if (leadIn && z >= coneLow && z <= pitch)
            {
                at.Add((0, mouth + z));
            }

            if (!leadIn && z >= -pitch / 16 && z <= pitch)
            {
                at.Add((0, rMajor + Threads.Hair));
            }

            if (through && threadDepth is null && z >= -reach - pitch && z <= -reach + pitch / 16)
            {
                at.Add((0, rMajor + Threads.Hair));
            }
        }, finer);
    }

    /// <summary>
    /// What a bolt's thread takes from a shank of <paramref name="radius"/> that ends free at 0 and runs
    /// <paramref name="available"/> down to a head, threaded <paramref name="length"/> (null: the whole face) with its
    /// chamfer, as <see cref="Threads.Threaded"/> makes it: the screw's span from the form's side out to its wall, half a
    /// pitch past the shank, and the chamfer ring's 45° from the root.
    /// </summary>
    public static double Bolt(double major, double pitch, double allowance, double radius, double available, double? length, bool chamfer, int finer = 1)
    {
        var rMajor = (major - allowance) / 2;
        var rMinor = (Threads.MinorOf(major, pitch) - allowance) / 2;
        const double clear = 0.01;
        var t = length ?? available;
        var whole = t >= available - 1e-9;
        // The far end is a head, never free: the screw stops a hair short of it.
        var bottom = whole ? -available + clear : Math.Max(-t - 1.5 * pitch, -available + clear);
        var turns = Threads.TurnsReaching(bottom, 1.5 * pitch, pitch);
        var wall = Math.Max(radius, rMajor) + pitch / 2;
        var e = pitch / 4;
        return Integrate(-available, pitch, (share, z, at) =>
        {
            var w = z - bottom - share * pitch;
            if (w >= 0 && w <= turns * pitch)
            {
                at.Add((Side(rMajor, rMinor, pitch, w % pitch - pitch / 2), Math.Min(wall, radius)));
            }

            if (chamfer && z <= e && z >= e - (wall + 2 * e - rMinor))
            {
                at.Add((Math.Max(0, rMinor - z), Math.Min(wall + e, radius)));
            }
        }, finer);
    }
}
