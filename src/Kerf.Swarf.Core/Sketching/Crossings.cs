using System.Globalization;
using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// Where a sketch's curves cross without being joined, and where its open ends nearly meet (C20, proposed 21 November
/// 2026). Kerf makes a sketch's faces from every bounded area its curves enclose (FindRegions: Fusion's profiles), so
/// curves that cross split the faces there, and a profile dragged through itself becomes the pieces between the crossings,
/// not the outline drawn; and Swarf takes curves whose ends are joined to nothing as open curves (a path, docs/sketch-nodes.md
/// decision 2), so four lines crossing like a # make no face at all. Either may be what the maker meant, and either may not,
/// so each is said, never shown quietly as right.
/// <para>
/// Only the sketch's profile counts: its lines, circles, arcs, ellipses and splines that aren't construction (a construction line crossing
/// the outline is how a centreline is drawn). Curves that only touch don't count: a tangency, or an end lying on another
/// curve (a T), leaves the faces as drawn. Worked out from the solve's positions, pair by pair with a box round each curve
/// to pass over those that can't meet, so a sketch of a few hundred curves is checked in a millisecond or two.
/// </para>
/// </summary>
public static class Crossings
{
    /// <summary>The warning for curves that cross where neither ends.</summary>
    public const string Code = "swarf.sketch-curves-cross";

    /// <summary>The warning for a sketch with curves and no face where one looks meant: curves that cross, ends that nearly
    /// meet, or an end lying on a curve.</summary>
    public const string NoFaceCode = "swarf.sketch-no-face";

    // An end within this of a crossing is a join or a touch, not a crossing: the distance within which the text form takes
    // two ends drawn in the same place as joined (Drawing.LooseOf), far more than a solve leaves between joined ends.
    private const double AtEnd = 1e-6;

    /// <summary>Two curves crossing at a point that is an end of neither.</summary>
    public sealed record Crossing(string A, string B, Point2D At);

    // A line from P to Q, or an arc about C of radius R from angle S counter-clockwise through Sweep (a circle: 2π), with
    // the box round it; or any other curve (an ellipse, a spline: General), from P to Q where it has ends, found where it
    // meets and lies by its entity (SketchGeometry).
    private sealed record Curve(string Id, bool IsLine, Point2D P, Point2D Q, Point2D C, double R, double S, double Sweep,
        double MinX, double MinY, double MaxX, double MaxY)
    {
        /// <summary>The entity it is, for what SketchGeometry finds of any curve.</summary>
        public SketchEntity Source { get; init; } = null!;

        /// <summary>Whether it is neither a line nor round (an ellipse, a spline): found where it meets and lies by its
        /// entity alone.</summary>
        public bool General { get; init; }

        public bool Closed => General ? SketchGeometry.Ends(Source) is null : !IsLine && Sweep >= 2 * Math.PI;
    }

    private static Curve? Of(string id, SketchEntity entity) => Made(id, entity) is { } made ? made with { Source = entity } : null;

    private static Curve? Made(string id, SketchEntity entity) => entity switch
    {
        SketchLine l => new Curve(id, true, l.Start, l.End, default, 0, 0, 0,
            Math.Min(l.Start.X, l.End.X), Math.Min(l.Start.Y, l.End.Y), Math.Max(l.Start.X, l.End.X), Math.Max(l.Start.Y, l.End.Y)),
        SketchCircle c => new Curve(id, false, default, default, c.Center, c.Radius, 0, 2 * Math.PI,
            c.Center.X - c.Radius, c.Center.Y - c.Radius, c.Center.X + c.Radius, c.Center.Y + c.Radius),
        // The whole circle's box: an arc's own is smaller, but this one is cheap and never too small.
        SketchArc a => new Curve(id, false, a.Start, a.End, a.Center, a.Radius, Math.Atan2(a.Start.Y - a.Center.Y, a.Start.X - a.Center.X),
            Math.Clamp(a.SweepAngle.Degrees * Math.PI / 180, 0, 2 * Math.PI),
            a.Center.X - a.Radius, a.Center.Y - a.Radius, a.Center.X + a.Radius, a.Center.Y + a.Radius),
        // An ellipse or a spline: its ends where it has them (a closed one's are never used), its box round its curve.
        SketchEllipse or SketchEllipseArc or SketchSpline => General(id, entity),
        _ => null,
    };

    private static Curve General(string id, SketchEntity entity)
    {
        var (min, max) = SketchGeometry.Box(entity);
        var ends = SketchGeometry.Ends(entity);
        return new Curve(id, false, ends?.Start ?? min, ends?.End ?? min, default, 0, 0, 0, min.X, min.Y, max.X, max.Y) { General = true };
    }

    /// <summary>Every place two of the profile's curves cross where neither ends, in the order the curves are given.</summary>
    public static IReadOnlyList<Crossing> Of(IEnumerable<string> profile, SketchSolution solution)
    {
        var curves = profile.Select(id => Of(id, solution.Entity(id))).OfType<Curve>().ToList();
        var found = new List<Crossing>();
        // A spline that crosses itself (a figure of eight, one winding twice) is a crossing too: its faces are the areas
        // between the crossings, as two curves' are, not the curve drawn.
        foreach (var c in curves.Where(c => c.General))
        {
            found.AddRange(SketchGeometry.SelfCrossing(c.Source).Select(p => new Crossing(c.Id, c.Id, p)));
        }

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
        if (a.General || b.General)
        {
            // An ellipse or a spline with anything: where their curves cross (SketchGeometry finds only crossings, never touches).
            foreach (var p in SketchGeometry.Crossing(a.Source, b.Source))
            {
                yield return p;
            }

            yield break;
        }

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

        if (c.General)
        {
            // Away from its ends (above), and on it: SketchGeometry's crossings are within its ends already.
            return SketchGeometry.DistanceTo(c.Source, p) <= AtEnd;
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

    /// <summary>Two open ends that nearly meet, joined to nothing, how far apart they are, and whether they are one open
    /// path's own start and finish (else the ends of two pieces).</summary>
    public sealed record Gap(string A, string B, double Apart, bool OnePath);

    /// <summary>An open end lying on another curve away from that curve's ends, and not held there: a T meant to close, or
    /// what Trim leaves of a fixed curve (its new ends held where they are, not joined).</summary>
    public sealed record Resting(string End, string Curve, Point2D At);

    /// <summary>Why a sketch's open curves close nothing, besides crossing: ends that nearly meet, and ends that lie on a curve.</summary>
    public sealed record Openings(IReadOnlyList<Gap> Gaps, IReadOnlyList<Resting> Resting)
    {
        public bool Any => Gaps.Count > 0 || Resting.Count > 0;
    }

    /// <summary>
    /// The open ends of the profile's lines and arcs, each joined to no other end and not held on a curve by an On
    /// (<paramref name="held"/>, as the text form names ends: <c>a.end</c>), that nearly meet another (closer than a fiftieth
    /// of the size of the curves themselves, so an outline left just open, not a path's two ends) or lie on another curve
    /// away from its ends. The closest gaps first.
    /// </summary>
    public static Openings Open(IReadOnlyList<string> profile, SketchSolution solution, IReadOnlySet<string> held)
    {
        var curves = profile.Select(id => Of(id, solution.Entity(id))).OfType<Curve>().ToList();
        var ends = new List<(Curve Curve, string Name, Point2D At)>();
        foreach (var c in curves.Where(c => !c.Closed))
        {
            ends.Add((c, $"{c.Id}.start", c.P));
            ends.Add((c, $"{c.Id}.end", c.Q));
        }

        if (ends.Count < 2)
        {
            return new([], []);
        }

        // Which ends are one path: a curve's own two, and ends drawn in one place.
        var parent = Enumerable.Range(0, ends.Count).ToArray();
        int Root(int k) => parent[k] == k ? k : parent[k] = Root(parent[k]);
        for (var k = 0; k + 1 < ends.Count; k += 2)
        {
            parent[Root(k)] = Root(k + 1);
        }

        var joined = new bool[ends.Count];
        for (var i = 0; i < ends.Count; i++)
        {
            for (var j = i + 1; j < ends.Count; j++)
            {
                if (Distance(ends[i].At, ends[j].At) <= AtEnd)
                {
                    (joined[i], joined[j]) = (true, true);
                    parent[Root(i)] = Root(j);
                }
            }
        }

        // The size of the curves themselves, every one's box, so one arc drawn nearly round is measured by its circle.
        var size = Distance(new Point2D(curves.Min(c => c.MinX), curves.Min(c => c.MinY)), new Point2D(curves.Max(c => c.MaxX), curves.Max(c => c.MaxY)));
        var near = size / 50;
        var open = Enumerable.Range(0, ends.Count).Where(k => !joined[k] && !held.Contains(ends[k].Name)).ToList();
        var gaps = new List<Gap>();
        for (var i = 0; i < open.Count; i++)
        {
            for (var j = i + 1; j < open.Count; j++)
            {
                var (a, b) = (ends[open[i]], ends[open[j]]);
                // A line's own two ends never close it; an arc's can (an arc drawn nearly round).
                var apart = Distance(a.At, b.At);
                if (apart <= near && (!ReferenceEquals(a.Curve, b.Curve) || !a.Curve.IsLine))
                {
                    gaps.Add(new Gap(a.Name, b.Name, apart, Root(open[i]) == Root(open[j])));
                }
            }
        }

        var resting = new List<Resting>();
        foreach (var k in open)
        {
            var (curve, name, at) = ends[k];
            if (curves.FirstOrDefault(c => !ReferenceEquals(c, curve) && On(c, at) && Inside(c, at)) is { } under)
            {
                resting.Add(new Resting(name, under.Id, at));
            }
        }

        return new([.. gaps.OrderBy(g => g.Apart)], resting);
    }

    // Whether a point lies on a curve's line or circle, to within what a solve leaves between joined points.
    private static bool On(Curve c, Point2D p)
    {
        if (c.General)
        {
            return SketchGeometry.DistanceTo(c.Source, p) <= AtEnd;
        }

        if (!c.IsLine)
        {
            return Math.Abs(Distance(p, c.C) - c.R) <= AtEnd;
        }

        var (dx, dy) = (c.Q.X - c.P.X, c.Q.Y - c.P.Y);
        var length = Math.Sqrt(dx * dx + dy * dy);
        return length > AtEnd && Math.Abs((p.X - c.P.X) * dy - (p.Y - c.P.Y) * dx) / length <= AtEnd;
    }

    private const int Shown = 4;

    private static string Listed(IReadOnlyList<Crossing> crossings) =>
        string.Join("; ", crossings.Take(Shown).Select(c => c.A == c.B ? $"{c.A} crosses itself at {At(c.At)}" : $"{c.A} crosses {c.B} at {At(c.At)}")) +
        (crossings.Count > Shown ? $"; and {crossings.Count - Shown} more" : "");

    private static IReadOnlyList<Place> Places(IEnumerable<string> ids) => [.. ids.Distinct(StringComparer.Ordinal).Select(Explain.Sketch)];

    /// <summary>
    /// The warning for curves that cross in a sketch with faces, where the crossings cut its faces: which cross and where,
    /// that its faces are the areas the curves enclose between the crossings, how many, and what a maker can do.
    /// </summary>
    public static Notice Cutting(IReadOnlyList<Crossing> crossings, int faces) =>
        new(Code, $"Curves of the sketch cross where they aren't joined: {Listed(crossings)}. Its faces are the areas the curves enclose between the " +
                  $"crossings: {faces} {(faces == 1 ? "face" : "faces")}.")
        {
            Try = "If those are the areas you want, leave it as it is. If not: move the curves apart (drag them, or change a dimension); make a helper " +
                  "line Construction (select it and choose Construction); or trim away the piece you don't want (Trim, X, in sketch mode).",
            Where = Places(crossings.SelectMany(c => new[] { c.A, c.B })),
        };

    /// <summary>
    /// The warning for curves that cross in a sketch with faces, where each crossing is with an open curve that encloses
    /// nothing and the faces are as drawn: nothing is said of faces changing, as none did.
    /// </summary>
    public static Notice Helper(IReadOnlyList<Crossing> crossings, IReadOnlySet<string> open)
    {
        var helpers = Helpers(crossings, open);
        var them = helpers.Count == 1 ? $"{helpers[0]} is an open curve" : $"{string.Join(" and ", helpers)} are open curves";
        return new Notice(Code, $"Curves of the sketch cross where they aren't joined: {Listed(crossings)}. {them}, enclosing nothing, so the faces are as " +
                                "drawn, and the open curves are kept beside them.")
        {
            // Construction is offered with exactly one thing selected (SketchCommands.Offers), so two helpers are made so one at a time.
            Try = helpers.Count == 1
                ? "If it's a helper line, make it Construction (select it and choose Construction), and this goes. If meant to be part of an outline, join the ends to it."
                : "If they're helper lines, make them Construction (select each and choose Construction), and this goes. If meant to be part of an outline, join the ends to it.",
            Where = Places(crossings.SelectMany(c => new[] { c.A, c.B })),
        };
    }

    /// <summary>The open curves <see cref="Helper"/> names: those among the crossing curves that enclose nothing.</summary>
    public static IReadOnlyList<string> Helpers(IReadOnlyList<Crossing> crossings, IReadOnlySet<string> open) =>
        [.. crossings.SelectMany(c => new[] { c.A, c.B }).Where(open.Contains).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// The one warning for a sketch with curves and no face where one looks meant: each way its curves fail to close, with
    /// its curves and place (curves that cross, ends that nearly meet, an end lying on a curve), and what works for each.
    /// </summary>
    public static Notice NoFace(IReadOnlyList<Crossing> crossings, Openings openings)
    {
        var why = new List<string>();
        var tries = new List<string>();
        if (crossings.Count > 0)
        {
            why.Add($"{Listed(crossings)}, where neither ends");
            tries.Add("Where curves cross, trim back to the crossing (Trim, X, in sketch mode: click each piece past it) so the ends meet.");
        }

        if (openings.Gaps.Count > 0)
        {
            why.Add(string.Join("; ", openings.Gaps.Take(Shown).Select(g => $"{g.A} and {g.B} are {Mm(g.Apart)} apart, not joined")));
            tries.Add("Where ends are apart, join them: drag one onto the other (it snaps there and joins), or select both and choose Coincident.");
            if (openings.Gaps.Any(g => g.OnePath))
            {
                tries.Add("If it's a path to sweep along, not an outline, its own start and finish needn't meet.");
            }

            if (openings.Gaps.Any(g => !g.OnePath))
            {
                tries.Add("A path to sweep along must join end to end too: Sweep refuses pieces that don't.");
            }
        }

        if (openings.Resting.Count > 0)
        {
            why.Add(string.Join("; ", openings.Resting.Take(Shown).Select(r => $"{r.End} lies on {r.Curve} at {At(r.At)}, away from its ends, and isn't joined to it")));
            tries.Add("Where an end lies on a curve, trim away the piece of that curve past it (Trim, X, in sketch mode), so the two end where they meet.");
        }

        if (crossings.Count > 0 || openings.Resting.Count > 0)
        {
            tries.Add("Or add a Regions node after the sketch, which makes a face of every area the curves enclose, as they are.");
        }

        return new Notice(NoFaceCode, $"The sketch has no face: a face is made where curves join end to end into an outline, and these don't: {string.Join("; ", why)}.")
        {
            Try = string.Join(" ", tries),
            Where = Places(crossings.SelectMany(c => new[] { c.A, c.B })
                                    .Concat(openings.Gaps.Take(Shown).SelectMany(g => new[] { Owner(g.A), Owner(g.B) }))
                                    .Concat(openings.Resting.Take(Shown).SelectMany(r => new[] { Owner(r.End), r.Curve }))),
        };

        static string Owner(string end) => end[..end.LastIndexOf('.')];
    }

    private static string At(Point2D p) => $"({Mm(p.X)}, {Mm(p.Y)})";

    // A length to the thousandth of a millimetre, never "-0". Always millimetres, as every message of Swarf's and Kerf's
    // puts a length into words (a document's unit is the inspector's, not the messages').
    private static string Mm(double x) => (Math.Round(x, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture) + " mm";
}
