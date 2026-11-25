using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a thread's tools take out of a part, worked independently of Kerf and of Threads' own volume checks (the reviews of
/// Kerf 0.10.0-offline.5's adoption, 25 November 2026): at each height along the axis, the area the tools cover round it,
/// worked exactly over the turn, then integrated along the axis. The screw at angle θ covers the heights from its bottom
/// plus θ's share of a pitch for its turns, radially between its plain wall and the form's side (ISO 68-1,
/// <see cref="Threads.Side"/>); the core, the bore, the lead-in's cone, the plain bores at the ends and a bolt's chamfer
/// ring are round. At a height, the form's radius along the turn is the side's, straight between its corners, so the turn's
/// integral of the area covered is worked piece by piece in closed form (as <see cref="Threads.LeadInTakes"/> works its
/// own); along the axis, Gauss's five-point rule on pieces a sixty-fourth of a pitch long, split at every height where a
/// tool starts or stops. Hand and phase don't change the volume. Agrees with Pappus and with
/// <see cref="Threads.LeadInTakes"/> where they apply.
/// </summary>
internal static class ThreadVolumes
{
    /// <summary>
    /// What a thread's tools take, worked on pieces a sixty-fourth and a hundred-and-twenty-eighth of a pitch long, and how
    /// far a cut may be from it: a part in a million of it (Kerf measures a volume to that; its cuts agree with this to
    /// about 1e-11, a short M12 blind hole, an M4 and a #8-32 bolt), and ten times what the finer working moved it (the axial
    /// rule's own error, which, the turn being exact, is all the working's).
    /// </summary>
    public static (double Taken, double Allowed) Judge(System.Func<int, double> worked)
    {
        var (coarse, fine) = (worked(1), worked(2));
        return (fine, 1e-6 * fine + 10 * Math.Abs(fine - coarse));
    }

    // Gauss-Legendre's five points and weights on [-1, 1].
    private static readonly double[] Points = [-0.9061798459386640, -0.5384693101056831, 0, 0.5384693101056831, 0.9061798459386640];
    private static readonly double[] Weights = [0.2369268850561891, 0.4786286704993665, 0.5688888888888889, 0.4786286704993665, 0.2369268850561891];

    // The integral of x² along a piece where x runs straight from a to b, h long.
    private static double Square(double a, double b, double h) => h * (a * a + a * b + b * b) / 3;

    // The integral of max(x, c)² along a piece where x runs straight from a to b, h long.
    private static double MaxSquare(double a, double b, double c, double h)
    {
        if (a >= c && b >= c)
        {
            return Square(a, b, h);
        }

        if (a <= c && b <= c)
        {
            return c * c * h;
        }

        var t = (c - a) / (b - a);
        return a > c ? Square(a, c, t * h) + c * c * (1 - t) * h : c * c * t * h + Square(c, b, (1 - t) * h);
    }

    // The integral, along the screw's own length w from a to b, of what each place gives (of the side's radius there, and
    // whether it is max or plain squared), the side repeating each pitch: w a pitch's worth past a crest's middle less half a
    // pitch is s on the side.
    private static double AlongSide((double R, double Z)[] side, double pitch, double a, double b, Func<double, double, double, double> piece)
    {
        var total = 0.0;
        for (var start = Math.Floor(a / pitch) * pitch; start < b; start += pitch)
        {
            for (var k = 0; k + 1 < side.Length; k++)
            {
                var (w0, w1) = (start + side[k].Z + pitch / 2, start + side[k + 1].Z + pitch / 2);
                var (from, to) = (Math.Max(w0, a), Math.Min(w1, b));
                if (to <= from)
                {
                    continue;
                }

                double R(double w) => side[k].R + (w - w0) / (w1 - w0) * (side[k + 1].R - side[k].R);
                total += piece(R(from), R(to), to - from);
            }
        }

        return total;
    }

    // The integral from low to 0 of what each height gives, Gauss's rule on pieces a sixty-fourth of a pitch (finer times
    // less) long, split at the heights given.
    private static double Along(double low, double pitch, IEnumerable<double> breaks, Func<double, double> at, int finer)
    {
        var cuts = breaks.Where(z => z > low && z < 0).Append(low).Append(0.0).Distinct().Order().ToList();
        var total = 0.0;
        for (var k = 0; k + 1 < cuts.Count; k++)
        {
            var (a, b) = (cuts[k], cuts[k + 1]);
            var pieces = Math.Max(1, (int)Math.Ceiling((b - a) / (pitch / (64.0 * finer))));
            var h = (b - a) / pieces;
            for (var n = 0; n < pieces; n++)
            {
                var mid = a + (n + 0.5) * h;
                for (var g = 0; g < Points.Length; g++)
                {
                    total += Weights[g] * h / 2 * at(mid + Points[g] * h / 2);
                }
            }
        }

        return total;
    }

    /// <summary>
    /// What a threaded hole's tools take from a part solid from <paramref name="low"/> up to its top at 0, about the hole's
    /// axis (all of it within the tools' reach of the axis), as <see cref="Threads.HoleTool"/> and Tapped's ends make them.
    /// </summary>
    public static double Hole(double major, double pitch, double allowance, double reach, bool through, double? threadDepth, bool leadIn, double low, int finer = 1)
    {
        var rMajor = (major + allowance) / 2;
        var rMinor = (Threads.MinorOf(major, pitch) + allowance) / 2;
        var side = Threads.Side(rMajor, rMinor, pitch);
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
        var exits = through && threadDepth is null;
        var end = rMajor + Threads.Hair;

        // The round tools' radius at a height: they all reach from the axis, so only the widest counts.
        double Disc(double z)
        {
            var d = 0.0;
            if (z >= coreBottom && z <= pitch / 2) d = Math.Max(d, core);
            if (bored && z >= floor && z <= boreTop) d = Math.Max(d, rMinor - Threads.Hair);
            if (leadIn && z >= coneLow && z <= pitch) d = Math.Max(d, mouth + z);
            if (!leadIn && z >= -pitch / 16 && z <= pitch) d = Math.Max(d, end);
            if (exits && z >= -reach - pitch && z <= -reach + pitch / 16) d = Math.Max(d, end);
            return d;
        }

        // At a height, the area covered round the turn (2π times its mean over the turn): where the screw is, from its wall
        // to the side, together with the disc; elsewhere the disc.
        double At(double z)
        {
            var d = Disc(z);
            // The screw's length at this height runs, over the turn, from z − bottom − pitch to z − bottom.
            var (a, b) = (Math.Max(0, z - bottom - pitch), Math.Min(turns * pitch, z - bottom));
            var covered = b > a ? (b - a) / pitch : 0;
            var screw = b > a
                ? d >= inner
                    ? AlongSide(side, pitch, a, b, (r0, r1, h) => MaxSquare(r0, r1, d, h)) / pitch
                    : (AlongSide(side, pitch, a, b, Square) / pitch - covered * inner * inner + covered * d * d)
                : 0;
            return Math.PI * (screw + (1 - covered) * d * d);
        }

        double[] breaks = [coreBottom, pitch / 2, floor, boreTop, coneLow, -pitch / 16, -reach - pitch, -reach + pitch / 16,
                           bottom, bottom + pitch, bottom + turns * pitch, bottom + (turns + 1) * pitch, -(mouth - rMinor), -(mouth - rMajor)];
        return Along(low, pitch, breaks, At, finer);
    }

    /// <summary>
    /// What a bolt's thread takes from a shank of <paramref name="radius"/> that ends free at 0 and runs
    /// <paramref name="available"/> down to a head, threaded <paramref name="length"/> (null: the whole face) with its
    /// chamfer, as <see cref="Threads.Threaded"/> makes it: the screw's span from the form's side out past the shank, and the
    /// chamfer ring's 45° from the root out.
    /// </summary>
    public static double Bolt(double major, double pitch, double allowance, double radius, double available, double? length, bool chamfer, int finer = 1)
    {
        var rMajor = (major - allowance) / 2;
        var rMinor = (Threads.MinorOf(major, pitch) - allowance) / 2;
        var side = Threads.Side(rMajor, rMinor, pitch);
        const double clear = 0.01;
        var t = length ?? available;
        var whole = t >= available - 1e-9;
        // The far end is a head, never free: the screw stops a hair short of it.
        var bottom = whole ? -available + clear : Math.Max(-t - 1.5 * pitch, -available + clear);
        var turns = Threads.TurnsReaching(bottom, 1.5 * pitch, pitch);
        var wall = Math.Max(radius, rMajor) + pitch / 2;
        var e = pitch / 4;
        var ringLow = e - (wall + 2 * e - rMinor);

        // At a height, the area taken round the turn: from the smaller of the side's radius (where the screw is) and the
        // chamfer's (where it is) out to the shank; both reach past it.
        double At(double z)
        {
            var c = chamfer && z >= ringLow ? Math.Max(0, rMinor - z) : double.PositiveInfinity;
            var (a, b) = (Math.Max(0, z - bottom - pitch), Math.Min(turns * pitch, z - bottom));
            var covered = b > a ? (b - a) / pitch : 0;
            // min(R, c)² = R² + c² − max(R, c)²; with no chamfer, R².
            var screw = b > a
                ? double.IsPositiveInfinity(c)
                    ? AlongSide(side, pitch, a, b, Square) / pitch
                    : AlongSide(side, pitch, a, b, (r0, r1, h) => Square(r0, r1, h) + c * c * h - MaxSquare(r0, r1, c, h)) / pitch
                : 0;
            var rest = double.IsPositiveInfinity(c) ? radius * radius : Math.Min(c, radius) * Math.Min(c, radius);
            return Math.PI * (covered * radius * radius - screw + (1 - covered) * (radius * radius - rest));
        }

        double[] breaks = [ringLow, rMinor - radius, bottom, bottom + pitch, bottom + turns * pitch, bottom + (turns + 1) * pitch, -(rMajor - rMinor)];
        return Along(-available, pitch, breaks, At, finer);
    }
}
