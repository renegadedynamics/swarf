using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Evaluation;

/// <summary>
/// Which of the threads a step was handed are still on its result, judged from the solid (round 5 of the review, 23
/// November 2026: records counted without looking at the solid outlived threads cut, split or drilled away).
/// <para>
/// A thread is on a solid where its flanks are still the solid's surface. Its place (<see cref="ThreadPlace"/>) says where
/// the flanks are: at each of several stations along its whole form, the point on the flank a quarter pitch past the crest
/// nearest the station, at the pitch radius, at twelve angles round (so a sector of a thread 30° wide or more is found
/// at any turn). A station is still there where any of its points lies
/// within <see cref="Tolerance"/> of the solid's faces, measured by Kerf's exact distance to the faces whose boxes reach
/// it (Kerf 0.9.0 can't say reliably whether a point a hundredth into a thread's groove is inside: docs/kerf-requests.md,
/// 43). A thread with no station left is gone; one with some is kept, its span trimmed to the stations left, to within
/// half a station's spacing.
/// </para>
/// <para>
/// Stations are a pitch apart or less (round 6 of the review: 1.175 mm apart, half a millimetre of thread left at the far
/// end of an M5 was judged gone, and a 40° sector at most turns).
/// Bounded: every face's box once a step; each thread at most <see cref="MostStations"/> stations of twelve points, each
/// measured only against the faces near it, and a station stops at its first point found. Cost on the owner's Mac: see
/// C22's note (a plate of 100 tapped holes cut by a box).
/// </para>
/// </summary>
internal static class ThreadsOnSolid
{
    /// <summary>How near the solid's surface a flank point must be to be the thread's: twice the thread's own measure.</summary>
    public const double Tolerance = 2 * Operations.Threads.SurfaceTolerance;

    /// <summary>The most stations a thread is judged at.</summary>
    public const int MostStations = 32;

    /// <summary>How many angles round the axis each station is looked for at.</summary>
    public const int Angles = 12;

    /// <summary>The marks whose threads are still on <paramref name="solid"/>, each trimmed to what is left of it.</summary>
    public static List<ThreadMark> Kept(Part solid, IReadOnlyList<ThreadMark> marks)
    {
        var kept = new List<ThreadMark>();
        if (marks.Count == 0)
        {
            return kept;
        }

        var faces = solid.Faces();
        var boxes = faces.Select(f => Boxes.Loose((Shape)f).Box).ToArray();
        foreach (var mark in marks)
        {
            if (Left(mark.Place, mark.LeftHanded, faces, boxes) is { } place)
            {
                kept.Add(mark with { Place = place });
            }
        }

        return kept;
    }

    // The place of what is left of a thread, or null where nothing is.
    private static ThreadPlace? Left(ThreadPlace place, bool leftHanded, IReadOnlyList<Face> faces, BoundingBox[] boxes)
    {
        var (o, z, x) = (place.Origin, place.Axis, place.Across);
        var y = (z.Y * x.Z - z.Z * x.Y, z.Z * x.X - z.X * x.Z, z.X * x.Y - z.Y * x.X);
        var pitchRadius = place.Major - Operations.Threads.PitchDepth * place.Pitch / 2;
        var reach = place.Major + place.Pitch;

        // The faces near the thread at all: those whose boxes meet the box round its span.
        var (a, b) = (At(o, z, place.From), At(o, z, place.To));
        var near = new List<int>();
        for (var f = 0; f < boxes.Length; f++)
        {
            var box = boxes[f];
            if (box.Maximum.X >= Math.Min(a.X, b.X) - reach && box.Minimum.X <= Math.Max(a.X, b.X) + reach &&
                box.Maximum.Y >= Math.Min(a.Y, b.Y) - reach && box.Minimum.Y <= Math.Max(a.Y, b.Y) + reach &&
                box.Maximum.Z >= Math.Min(a.Z, b.Z) - reach && box.Minimum.Z <= Math.Max(a.Z, b.Z) + reach)
            {
                near.Add(f);
            }
        }

        if (near.Count == 0)
        {
            return null;
        }

        // Stations at both ends of the span and a pitch apart or less between, so the last half millimetre at either end is
        // looked at; a station's points, round the helix, reach a quarter pitch below it and three quarters above.
        var span = place.To - place.From;
        var gaps = Math.Clamp((int)Math.Ceiling(span / place.Pitch - 1e-9), 1, MostStations - 1);
        var step = span / gaps;
        int? first = null, last = null;
        for (var k = 0; k <= gaps; k++)
        {
            if (Present(place.From + k * step))
            {
                first ??= k;
                last = k;
            }
        }

        return first is { } from && last is { } to
            ? place with { From = place.From + Math.Max(0, from - 0.5) * step, To = place.From + Math.Min(gaps, to + 0.5) * step }
            : null;

        bool Present(double t)
        {
            for (var q = 0; q < Angles; q++)
            {
                var angle = q * 2 * Math.PI / Angles;
                // The crest at this angle nearest the station (a right-hand thread's rises along the axis going round), and
                // the flank a quarter pitch past it, where the form crosses the pitch radius.
                var crest = (leftHanded ? -1 : 1) * angle / (2 * Math.PI) * place.Pitch;
                crest += place.Pitch * Math.Round((t - crest) / place.Pitch);
                var along = crest + place.Pitch / 4;
                var (c, s) = (Math.Cos(angle) * pitchRadius, Math.Sin(angle) * pitchRadius);
                var p = new Point3D(o.X + z.X * along + x.X * c + y.Item1 * s, o.Y + z.Y * along + x.Y * c + y.Item2 * s, o.Z + z.Z * along + x.Z * c + y.Item3 * s);
                foreach (var f in near)
                {
                    var box = boxes[f];
                    if (p.X < box.Minimum.X - Tolerance || p.X > box.Maximum.X + Tolerance || p.Y < box.Minimum.Y - Tolerance || p.Y > box.Maximum.Y + Tolerance ||
                        p.Z < box.Minimum.Z - Tolerance || p.Z > box.Maximum.Z + Tolerance)
                    {
                        continue;
                    }

                    // Where Kerf can't prove which side of the tolerance the point is, the thread is kept, not dropped: a mark
                    // lost would leave its fit unsaid, where one kept is said and can be looked at.
                    if (Operations.Checks.Near(faces[f], p, Tolerance, _ => true))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    private static (double X, double Y, double Z) At((double X, double Y, double Z) o, (double X, double Y, double Z) z, double t) =>
        (o.X + z.X * t, o.Y + z.Y * t, o.Z + z.Z * t);
}
