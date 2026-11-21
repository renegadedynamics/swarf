using System.Globalization;
using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// Where a sketch's curves cross without being joined, and where its open ends nearly meet (C20, proposed 21 November
/// 2026). Kerf makes a sketch's faces from every bounded area its curves enclose (MakeRegions: Fusion's profiles), so
/// curves that cross split the faces there, and a profile dragged through itself becomes the pieces between the crossings,
/// not the outline drawn; and Swarf takes curves whose ends are joined to nothing as open curves (a path, docs/sketch-nodes.md
/// decision 2), so four lines crossing like a # make no face at all. Either may be what the maker meant, and either may not,
/// so each is said, never shown quietly as right.
/// <para>
/// Only the sketch's profile counts: its lines, circles and arcs that aren't construction (a construction line crossing
/// the outline is how a centreline is drawn). Curves that only touch don't count: a tangency, or an end lying on another
/// curve (a T), leaves the faces as drawn. Worked out from the solve's positions, pair by pair with a box round each curve
/// to pass over those that can't meet, so a sketch of a few hundred curves is checked in a millisecond or two.
/// </para>
/// </summary>
public static class Crossings
{
    /// <summary>The warning for curves that cross where neither ends.</summary>
    public const string Code = "swarf.sketch-curves-cross";

    /// <summary>The warning for a sketch with no face whose open ends nearly meet.</summary>
    public const string EndsApartCode = "swarf.sketch-ends-apart";

    // An end within this of a crossing is a join or a touch, not a crossing: the distance within which the text form takes
    // two ends drawn in the same place as joined (Drawing.LooseOf), far more than a solve leaves between joined ends.
    private const double AtEnd = 1e-6;

    /// <summary>Two curves crossing at a point that is an end of neither.</summary>
    public sealed record Crossing(string A, string B, Point2D At);

    /// <summary>Two open ends that nearly meet, joined to nothing, and how far apart they are.</summary>
    public sealed record Gap(string A, string B, double Apart);

    // A line from P to Q, or an arc about C of radius R from angle S counter-clockwise through Sweep (a circle: 2π), with
    // the box round it.
    private sealed record Curve(string Id, bool IsLine, Point2D P, Point2D Q, Point2D C, double R, double S, double Sweep,
        double MinX, double MinY, double MaxX, double MaxY)
    {
        public bool Closed => !IsLine && Sweep >= 2 * Math.PI;
    }

    private static Curve? Of(string id, SketchEntity entity) => entity switch
    {
        SketchLine l => new Curve(id, true, l.Start, l.End, default, 0, 0, 0,
            Math.Min(l.Start.X, l.End.X), Math.Min(l.Start.Y, l.End.Y), Math.Max(l.Start.X, l.End.X), Math.Max(l.Start.Y, l.End.Y)),
        SketchCircle c => new Curve(id, false, default, default, c.Center, c.Radius, 0, 2 * Math.PI,
            c.Center.X - c.Radius, c.Center.Y - c.Radius, c.Center.X + c.Radius, c.Center.Y + c.Radius),
        // The whole circle's box: an arc's own is smaller, but this one is cheap and never too small.
        SketchArc a => new Curve(id, false, a.Start, a.End, a.Center, a.Radius, Math.Atan2(a.Start.Y - a.Center.Y, a.Start.X - a.Center.X),
            Math.Clamp(a.SweepAngle * Math.PI / 180, 0, 2 * Math.PI),
            a.Center.X - a.Radius, a.Center.Y - a.Radius, a.Center.X + a.Radius, a.Center.Y + a.Radius),
        _ => null,
    };

    /// <summary>Every place two of the profile's curves cross where neither ends, in the order the curves are given.</summary>
    public static IReadOnlyList<Crossing> Of(IEnumerable<string> profile, SketchSolution solution)
    {
        var curves = profile.Select(id => Of(id, solution.Entity(id))).OfType<Curve>().ToList();
        var found = new List<Crossing>();
        for (var i = 0; i < curves.Count; i++)
        {
            for (var j = i + 1; j < curves.Count; j++)
            {
                var (a, b) = (curves[i], curves[j]);
                if (a.MaxX < b.MinX - AtEnd || b.MaxX < a.MinX - AtEnd || a.MaxY < b.MinY - AtEnd || b.MaxY < a.MinY - AtEnd)
                {
                    continue;
                }

                found.AddRange(Meeting(a, b).Where(p => Inside(a, p) && Inside(b, p)).Select(p => new Crossing(a.Id, b.Id, p)));
            }
        }

        return found;
    }

    // Where two curves' lines or circles cross, transversally: never where they only touch (a tangency), and nothing for
    // lines on one line or arcs on one circle (overlapping, which Kerf takes as one curve).
    private static IEnumerable<Point2D> Meeting(Curve a, Curve b)
    {
        if (a.IsLine && b.IsLine)
        {
            var (d, e) = ((a.Q.X - a.P.X, a.Q.Y - a.P.Y), (b.Q.X - b.P.X, b.Q.Y - b.P.Y));
            var cross = d.Item1 * e.Item2 - d.Item2 * e.Item1;
            var scale = Math.Sqrt((d.Item1 * d.Item1 + d.Item2 * d.Item2) * (e.Item1 * e.Item1 + e.Item2 * e.Item2));
            if (Math.Abs(cross) <= 1e-12 * scale)
            {
                yield break;
            }

            var t = ((b.P.X - a.P.X) * e.Item2 - (b.P.Y - a.P.Y) * e.Item1) / cross;
            yield return new Point2D(a.P.X + t * d.Item1, a.P.Y + t * d.Item2);
            yield break;
        }

        if (a.IsLine || b.IsLine)
        {
            var (line, round) = a.IsLine ? (a, b) : (b, a);
            var (dx, dy) = (line.Q.X - line.P.X, line.Q.Y - line.P.Y);
            var length = Math.Sqrt(dx * dx + dy * dy);
            if (length <= AtEnd)
            {
                yield break;
            }

            var (ux, uy) = (dx / length, dy / length);
            // The foot of the centre on the line, and how far the centre is from it.
            var along = (round.C.X - line.P.X) * ux + (round.C.Y - line.P.Y) * uy;
            var (fx, fy) = (line.P.X + along * ux, line.P.Y + along * uy);
            var off = Math.Sqrt((round.C.X - fx) * (round.C.X - fx) + (round.C.Y - fy) * (round.C.Y - fy));
            if (off >= round.R - AtEnd)
            {
                yield break; // apart, or touching
            }

            var half = Math.Sqrt(round.R * round.R - off * off);
            yield return new Point2D(fx - half * ux, fy - half * uy);
            yield return new Point2D(fx + half * ux, fy + half * uy);
            yield break;
        }

        var (cx, cy) = (b.C.X - a.C.X, b.C.Y - a.C.Y);
        var apart = Math.Sqrt(cx * cx + cy * cy);
        if (apart >= a.R + b.R - AtEnd || apart <= Math.Abs(a.R - b.R) + AtEnd)
        {
            yield break; // apart, one inside the other, touching, or on one circle
        }

        var x = (apart * apart + a.R * a.R - b.R * b.R) / (2 * apart);
        var h = Math.Sqrt(Math.Max(0, a.R * a.R - x * x));
        var (mx, my) = (a.C.X + x * cx / apart, a.C.Y + x * cy / apart);
        yield return new Point2D(mx - h * cy / apart, my + h * cx / apart);
        yield return new Point2D(mx + h * cy / apart, my - h * cx / apart);
    }

    // Whether a point on a curve's line or circle is on the curve itself, away from its ends.
    private static bool Inside(Curve c, Point2D p)
    {
        if (!c.Closed && (Distance(p, c.P) <= AtEnd || Distance(p, c.Q) <= AtEnd))
        {
            return false;
        }

        if (c.IsLine)
        {
            var (dx, dy) = (c.Q.X - c.P.X, c.Q.Y - c.P.Y);
            var t = ((p.X - c.P.X) * dx + (p.Y - c.P.Y) * dy) / (dx * dx + dy * dy);
            return t > 0 && t < 1;
        }

        if (c.Closed)
        {
            return true;
        }

        var turn = Math.Atan2(p.Y - c.C.Y, p.X - c.C.X) - c.S;
        turn -= 2 * Math.PI * Math.Floor(turn / (2 * Math.PI));
        return turn < c.Sweep;
    }

    private static double Distance(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>
    /// Open ends of the profile's lines and arcs, each joined to no other end, that nearly meet: closer than a fiftieth of
    /// the drawing's size, so an outline left just open, not a path's two ends. The closest first.
    /// </summary>
    public static IReadOnlyList<Gap> Gaps(IEnumerable<string> profile, SketchSolution solution)
    {
        var ends = new List<(string Id, string Name, Point2D At)>();
        foreach (var id in profile)
        {
            switch (solution.Entity(id))
            {
                case SketchLine l:
                    ends.Add((id, $"{id}.start", l.Start));
                    ends.Add((id, $"{id}.end", l.End));
                    break;
                case SketchArc a:
                    ends.Add((id, $"{id}.start", a.Start));
                    ends.Add((id, $"{id}.end", a.End));
                    break;
            }
        }

        if (ends.Count < 2)
        {
            return [];
        }

        var size = Distance(new Point2D(ends.Min(e => e.At.X), ends.Min(e => e.At.Y)), new Point2D(ends.Max(e => e.At.X), ends.Max(e => e.At.Y)));
        var near = size / 50;
        var open = ends.Where(e => !ends.Any(o => o.Name != e.Name && Distance(o.At, e.At) <= AtEnd)).ToList();
        var gaps = new List<Gap>();
        for (var i = 0; i < open.Count; i++)
        {
            for (var j = i + 1; j < open.Count; j++)
            {
                // A line's own two ends never close it; an arc's can (an arc drawn nearly round).
                var apart = Distance(open[i].At, open[j].At);
                if (apart <= near && (open[i].Id != open[j].Id || solution.Entity(open[i].Id) is SketchArc))
                {
                    gaps.Add(new Gap(open[i].Name, open[j].Name, apart));
                }
            }
        }

        return [.. gaps.OrderBy(g => g.Apart)];
    }

    /// <summary>
    /// The warning for curves that cross, naming each pair and where (at most four, then how many more), with what it
    /// means for the faces: with <paramref name="faces"/> of them, that they are the pieces between the crossings; with
    /// none, that the curves are taken as open, so there is no face.
    /// </summary>
    public static Notice Warning(IReadOnlyList<Crossing> crossings, int faces)
    {
        const int shown = 4;
        var said = string.Join("; ", crossings.Take(shown).Select(c => $"{c.A} crosses {c.B} at {At(c.At)}"));
        var more = crossings.Count > shown ? $"; and {crossings.Count - shown} more" : "";
        var meaning = faces > 0
            ? $"A sketch's faces are split wherever its curves cross, so its {(faces == 1 ? "face is" : $"{faces} faces are")} the areas between the crossings, " +
              "not one face of the outline as drawn."
            : "Their ends aren't joined to anything, so the sketch takes them as open curves (a path) and makes no face.";
        return new Notice(Code, $"Curves of the sketch cross where they aren't joined: {said}{more}. {meaning}")
        {
            Try = faces > 0
                ? "If they shouldn't cross, move them apart (drag them, or change a dimension), or undo. If the pieces are what you want, trim the curves " +
                  "at the crossings (Trim, X, in sketch mode) so each ends where it meets the other."
                : "To make one face of the area they close, trim away the pieces past each crossing (Trim, X, in sketch mode: click each piece), so each " +
                  "curve ends where it meets the next. Or add a Regions node after the sketch, which makes a face of every area the curves enclose.",
            Where = [.. crossings.SelectMany(c => new[] { c.A, c.B }).Distinct(StringComparer.Ordinal).Select(Explain.Sketch)],
        };
    }

    /// <summary>The warning for a sketch with no face whose open ends nearly meet, naming the closest (at most four).</summary>
    public static Notice Warning(IReadOnlyList<Gap> gaps)
    {
        var said = string.Join("; ", gaps.Take(4).Select(g => $"{g.A} and {g.B} are {Mm(g.Apart)} apart"));
        return new Notice(EndsApartCode, $"The sketch has no face: {said}, not joined, so its outline doesn't close. A face is made only where curves are joined end to end.")
        {
            Try = "Drag one end onto the other (it snaps there and joins), or select both ends and choose Coincident. If it's a path to sweep along, " +
                  "not an outline, this doesn't matter.",
            Where = [.. gaps.Take(4).SelectMany(g => new[] { Owner(g.A), Owner(g.B) }).Distinct(StringComparer.Ordinal).Select(Explain.Sketch)],
        };

        static string Owner(string end) => end[..end.LastIndexOf('.')];
    }

    private static string At(Point2D p) => $"({Mm(p.X)}, {Mm(p.Y)})";

    // A length to the thousandth of a millimetre, never "-0".
    private static string Mm(double x) => (Math.Round(x, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture) + " mm";
}
