// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), where the program uses it: so a number that reaches an operation as the program runs is
// checked by the node's own rule, and a step Kerf refuses with no code of its own is refused as the node refuses it. It
// uses only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Geometry;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The checks a node makes of what it is given that the exported code must make too (C9): a number's least, most and
/// finiteness (<see cref="Parameter.Check"/> asks <see cref="Problem"/> for its words), a pattern's count a whole number,
/// and a Draft or a Loft that Kerf refuses with an exception and no code. The nodes ask these for their words; the
/// exported code calls them.
/// </summary>
public static class Checks
{
    // <exported>
    /// <summary>A number as Swarf shows it: up to four decimal places, the invariant culture.</summary>
    public static string Figure(double x) => x.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Why a number doesn't suit a parameter (its name, the unit it is shown in, its least, whether the least is
    /// excluded, its most), or null where it does: the node's own words.</summary>
    public static string? Problem(double number, string name, string unit, double? least, bool exclusive, double? most) =>
        least is { } min && (exclusive ? number <= min : number < min)
            ? $"{name} must be {(exclusive ? "more than" : "at least")} {/*<*/Values.InWords.Limit(unit, min, up: true, /*>*/Figure(min)/*<*/)/*>*/}; it is {/*<*/Values.InWords.Limit(unit, number, null, /*>*/Figure(number)/*<*/)/*>*/}{unit}."
            : most is { } max && number > max ? $"{name} must be at most {/*<*/Values.InWords.Limit(unit, max, up: false, /*>*/Figure(max)/*<*/)/*>*/}; it is {/*<*/Values.InWords.Limit(unit, number, null, /*>*/Figure(number)/*<*/)/*>*/}{unit}."
            : !double.IsFinite(number) ? $"{name} must be a finite number."
            : null;

    /// <summary>A number worked out as the program runs, given to a parameter: itself where the node would take it, else the
    /// node's refusal. <paramref name="unit"/> is how its figure is shown (" mm", "°").</summary>
    public static double Number(double value, string name, double? atLeast = null, double? moreThan = null, double? atMost = null, string unit = "") =>
        Problem(value, name, unit, moreThan ?? atLeast, moreThan is not null, atMost) is { } said ? throw new Refused("swarf.wrong-argument", said) : value;

    /// <summary>The Extrude's refusal of a distance of 0.</summary>
    public const string NoDistance = "The distance can't be zero: nothing would be made.";

    /// <summary>An Extrude's distance worked out as the program runs: 0 makes nothing, refused as the node refuses it.</summary>
    public static double NotZero(double distance) => distance == 0 ? throw new Refused("swarf.zero-distance", NoDistance) : distance;

    /// <summary>Why a loop's count can't be one: it isn't a whole number, 0 or more; or null.</summary>
    public static string? BadPasses(double count) =>
        count < 0 || count != System.Math.Floor(count) ? $"A loop's count must be a whole number, 0 or more; it is {Figure(count)}." : null;

    /// <summary>A Repeat's count worked out as the program runs, checked as the loop checks it.</summary>
    public static double Passes(double count) =>
        BadPasses(Number(count, "Count", atLeast: 0)) is { } said ? throw new Refused("swarf.bad-count", said) : count;

    /// <summary>Why a pattern's count isn't a whole number, or null: rounding 2.5 quietly would be wrong.</summary>
    public static string? NotWhole(double count) => count != System.Math.Floor(count) ? $"Count must be a whole number; it is {Figure(count)}." : null;

    /// <summary>What to try for a count that isn't whole.</summary>
    public const string WholeTry = "Give how many there are, the solid itself included: 3 is the solid and two copies.";

    /// <summary>A pattern's count, checked as the node checks it (1 to 1000, and whole), as a whole number.</summary>
    public static int PatternCount(double count) =>
        NotWhole(Number(count, "Count", atLeast: 1, atMost: 1000)) is { } said ? throw new Refused("swarf.whole-number", said, WholeTry) : (int)count;

    /// <summary>The warning of a pattern that makes no copies, and what to try.</summary>
    public const string PatternOneSaid = "A count of 1 makes no copies: the pattern is the solid alone.",
        PatternOneTry = "Give Count 2 or more: it is how many there are, the solid itself included.";

    /// <summary>The warning of a pattern whose copies all land on the solid itself.</summary>
    public const string PatternSameSaid = "Every copy lands on the solid itself, so the pattern adds nothing to it.";

    /// <summary>Whether every copy's corners land on the solid itself: on a corner of it, or on its surface.</summary>
    public static bool Lands(Part shape, System.Collections.Generic.IReadOnlyList<Kerf.Topology.Shape> copies)
    {
        static (long, long, long) Key(Kerf.Geometry.Point3D p) => ((long)System.Math.Round(p.X * 1e6), (long)System.Math.Round(p.Y * 1e6), (long)System.Math.Round(p.Z * 1e6));
        var corners = System.Linq.Enumerable.ToHashSet(System.Linq.Enumerable.Select(shape.Shape.Vertices(), v => Key(v.Center())));
        foreach (var copy in copies)
        {
            foreach (var vertex in copy.Vertices())
            {
                var at = vertex.Center();
                // Only the warning that the pattern adds nothing hangs on it (the volume, unchanged, already says so); a
                // corner Kerf can't prove on the solid isn't claimed to land, so that warning isn't given on a guess.
                if (!corners.Contains(Key(at)) && !Near(shape.Shape, at, 1e-5, _ => false))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>A pattern's copies joined to the solid they copy, as the node joins them, keeping what it warns of: a
    /// count of 1, copies that all land on the solid, or, for a row or a ring spread as <paramref name="spread"/> says,
    /// copies that overlap each other (null where they are meant to, so nothing is said of it).</summary>
    public static Part Pattern(Part shape, System.Collections.Generic.IEnumerable<Kerf.Topology.Shape> copies, Spread? spread = null)
    {
        var list = System.Linq.Enumerable.ToList(copies);
        var joined = Warned.Kept(shape.Add(list)).Value;
        if (list.Count == 0)
        {
            Warned.Add("swarf.pattern-one", PatternOneSaid);
        }
        else if (System.Math.Abs(joined.Volume - shape.Volume) <= 1e-6 * System.Math.Max(1, System.Math.Abs(shape.Volume)) && Lands(shape, list))
        {
            Warned.Add("swarf.pattern-same", PatternSameSaid);
        }
        else if (spread is not null && Overlap(shape, list, joined, spread) is { } overlap)
        {
            Warned.Add(CopiesOverlap, overlap.Said);
        }

        return joined;
    }

    /// <summary>The warning of a pattern's copies that overlap each other, so are joined where they meet.</summary>
    public const string CopiesOverlap = "swarf.copies-overlap";

    /// <summary>
    /// How a row's or a ring's copies are spread, so how far they overlap can be measured: what moves the solid by a step
    /// (millimetres along a line, degrees about an axis), the step from one copy to the next, the step's unit and its way
    /// in words, how far the solid reaches along the way the copies go (its length along a line, the angle its box spans
    /// seen down an axis), and, for a ring all the way round, how many there are, as its last copy is the first's
    /// neighbour too.
    /// </summary>
    public sealed class Spread
    {
        // The most Booleans spent checking that copies a step apart stand apart, beyond those that find the step: a solid
        // whose copies meet many others (a comb, separate pieces far apart) costs no more than this, and is then not
        // claimed to stand apart (wrong must be loud: a figure not checked is not given as one that clears).
        private const int Budget = 48;

        private readonly System.Func<Part, double, Part> _move;
        private readonly System.Func<Part, double> _reach;
        private readonly bool _ring;
        private readonly System.Collections.Generic.Dictionary<double, bool> _overlaps = new();
        private int _checked;

        private Spread(System.Func<Part, double, Part> move, double step, string unit, string way, System.Func<Part, double> reach, bool ring, int round)
        {
            (_move, _reach, _ring) = (move, reach, ring);
            (Step, Unit, Way, Round) = (step, unit, way, round);
        }

        /// <summary>The step from one copy to the next, as given: negative runs the other way.</summary>
        public double Step { get; }

        /// <summary>Whether any step was taken to overlap only because Kerf's Boolean failed or left it in doubt: a step found
        /// beside one is then not known to be the least, so it isn't said to be.</summary>
        public bool Doubted { get; private set; }

        /// <summary>The step's unit as a figure is followed by it: " mm", "°".</summary>
        public string Unit { get; }

        /// <summary>Which way the step goes, in words: "along the Direction", "round the axis".</summary>
        public string Way { get; }

        /// <summary>For a ring all the way round, how many copies; else 0.</summary>
        public int Round { get; }

        /// <summary>Whether the copies turn about an axis, so are measured in degrees the shorter way round.</summary>
        public bool Turns => _ring;

        /// <summary>A row's copies, <paramref name="step"/> millimetres apart along <paramref name="direction"/>. Two copies
        /// stand apart once the step is the solid's length along the direction: it lies between two planes square to it.</summary>
        public static Spread Line(Axis3D direction, double step)
        {
            var d = direction.Direction;
            var (x, y, z) = (d.X, d.Y, d.Z);
            var length = System.Math.Sqrt(x * x + y * y + z * z);
            (x, y, z) = (x / length, y / length, z / length);
            return new Spread((p, s) => Placement.Translation(new Kerf.Geometry.Vector3D(x * s, y * s, z * s)) * p, step, " mm", "along the Direction", p =>
            {
                var b = Boxes.Of(p).Box;
                var along = (from cx in new[] { b.Minimum.X, b.Maximum.X } from cy in new[] { b.Minimum.Y, b.Maximum.Y } from cz in new[] { b.Minimum.Z, b.Maximum.Z }
                             select cx * x + cy * y + cz * z).ToList();
                return along.Max() - along.Min();
            }, false, 0);
        }

        /// <summary>A ring's copies, <paramref name="step"/> degrees apart about <paramref name="axis"/>; <paramref name="whole"/>
        /// where they go all the way round, <paramref name="count"/> of them. Two copies stand apart once they are the angle
        /// the solid's box spans seen down the axis apart, the shorter way round, where that is less than half a turn (the
        /// box clear of the axis): each then lies in a wedge of its own.</summary>
        public static Spread Ring(Axis3D axis, double step, int count, bool whole) =>
            new((p, s) => p.Rotated(axis, Angle.FromDegrees(s)), step, "°", "round the axis", p => Wedge(p, axis), true, whole ? count : 0);

        // The angle a solid's box spans about an axis, seen down it: its corners' angles about the axis, from the box's
        // middle's. A box on the axis spans all of it.
        private static double Wedge(Part p, Axis3D axis)
        {
            var (o, d) = (axis.Origin, axis.Direction);
            var (ax, ay, az) = (d.X, d.Y, d.Z);
            var b = Boxes.Of(p).Box;
            (double X, double Y, double Z) Across(double x, double y, double z)
            {
                var (vx, vy, vz) = (x - o.X, y - o.Y, z - o.Z);
                var t = vx * ax + vy * ay + vz * az;
                return (vx - t * ax, vy - t * ay, vz - t * az);
            }

            var m = Across((b.Minimum.X + b.Maximum.X) / 2, (b.Minimum.Y + b.Maximum.Y) / 2, (b.Minimum.Z + b.Maximum.Z) / 2);
            var r = System.Math.Sqrt(m.X * m.X + m.Y * m.Y + m.Z * m.Z);
            if (r < 1e-9)
            {
                return 360;
            }

            // A frame square to the axis: u towards the box's middle, w a quarter turn on from it.
            var (ux, uy, uz) = (m.X / r, m.Y / r, m.Z / r);
            var (wx, wy, wz) = (ay * uz - az * uy, az * ux - ax * uz, ax * uy - ay * ux);
            var angles = (from cx in new[] { b.Minimum.X, b.Maximum.X } from cy in new[] { b.Minimum.Y, b.Maximum.Y } from cz in new[] { b.Minimum.Z, b.Maximum.Z }
                          let v = Across(cx, cy, cz)
                          select System.Math.Atan2(v.X * wx + v.Y * wy + v.Z * wz, v.X * ux + v.Y * uy + v.Z * uz) * 180 / System.Math.PI).ToList();
            return angles.Max() - angles.Min();
        }

        /// <summary>A step known, from the solid's box alone, to stand any two copies that far apart or further apart: its
        /// length along a row; for a ring, the angle its box spans, where less than half a turn. Null where no such step is
        /// known (a ring's solid across its axis, or nearly).</summary>
        public double? Proof(Part shape)
        {
            var reach = _reach(shape);
            return !_ring ? reach : reach < 180 ? reach : null;
        }

        /// <summary>How far apart two copies <paramref name="steps"/> steps of <paramref name="step"/> apart are: along a
        /// row, so many steps; round a ring, the shorter way round.</summary>
        public double Gap(double step, int steps)
        {
            var gap = System.Math.Abs(step) * steps;
            if (!_ring)
            {
                return gap;
            }

            gap %= 360;
            return System.Math.Min(gap, 360 - gap);
        }

        // Whether the solid and its copy moved by a step share more than a hair of it: a Boolean that fails, or one Kerf
        // leaves in doubt, proves nothing, so is taken as overlapping, which keeps a step said to clear one that truly does. Each step is worked once.
        private bool Overlaps(Part shape, double step)
        {
            var key = System.Math.Round(step, 9);
            if (!_overlaps.TryGetValue(key, out var overlaps))
            {
                // Where Kerf's answer is in doubt (Ask), as where it fails: overlapping, and the step found not the least (Doubted).
                // A fault in Kerf ends the search (KerfFaults), saying which step was being tried.
                var moved = _move(shape, key).Shape;
                Asked asked;
                try
                {
                    asked = Ask(shape.Intersect(moved), shape.Shape, moved);
                }
                catch (KerfFaulted fault)
                {
                    throw new KerfFaulted($"whether copies {/*<*/Values.InWords.Limit(Unit, key, null, /*>*/Checks.Figure(key)/*<*/)/*>*/}{Unit} apart overlap, to find a step that stands them apart", fault.Diagnostics, false, fault);
                }

                Doubted |= asked.Sure is null;
                overlaps = asked.Sure is not { } shared || shared.Volume > 1e-9 * System.Math.Max(1, shape.Volume);
                _overlaps[key] = overlaps;
            }

            return overlaps;
        }

        /// <summary>
        /// Whether <paramref name="count"/> copies of the solid, <paramref name="step"/> apart as this spread lays them
        /// (round a ring, from the first, so the last may come back round to it), all stand apart: every pair, not only
        /// neighbours, as a solid of separate pieces or one not convex may meet a copy further along while clearing the
        /// next. A pair as far apart as <see cref="Proof"/> or further needs no Boolean; the rest, one each for each
        /// distance, up to a budget, beyond which the copies aren't taken to stand apart.
        /// </summary>
        public bool Stands(Part shape, double step, int count)
        {
            var proof = Proof(shape);
            var gaps = new System.Collections.Generic.SortedSet<double>();
            for (var k = 1; k < count; k++)
            {
                var gap = Gap(step, k);
                if (proof is { } p && gap >= p - 1e-9)
                {
                    if (!_ring)
                    {
                        break; // along a row, every pair further on is further apart
                    }

                    continue;
                }

                gaps.Add(System.Math.Round(gap, 9));
            }

            foreach (var gap in gaps)
            {
                if (gap < 1e-9)
                {
                    return false; // copies on top of each other
                }

                if (!_overlaps.ContainsKey(gap) && _checked++ >= Budget)
                {
                    return false;
                }

                if (Overlaps(shape, gap))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// A step that stands two neighbouring copies apart, or null where none up to the solid's reach does (a ring's
        /// solid across its axis). Found between a step where they overlap (the step given, where its neighbours do, as
        /// <paramref name="neighbours"/> says; else nothing) and one where they don't (the reach, or the step given where its
        /// neighbours clear and only copies further apart meet): the reach itself where they still overlap a thousandth
        /// short of it (a box's, a cylinder's: one Boolean), else by halving to a thousandth, rounded up. The least along a
        /// row for a convex solid, whose copies overlap for every step short of it; round a ring, or for any other solid, a
        /// step that stands two neighbours apart, which <see cref="Stands"/> checks against every pair before it is given.
        /// </summary>
        public double? Clear(Part shape, bool neighbours)
        {
            const double fine = 1e-3;
            var reach = _ring ? System.Math.Min(_reach(shape), 180) : _reach(shape);
            var step = Gap(Step, 1);
            var (lo, hi) = (0.0, reach);
            if (step < reach)
            {
                if (neighbours || Overlaps(shape, step))
                {
                    lo = step;
                }
                else
                {
                    hi = step;
                }
            }

            if (hi == reach)
            {
                if (!(hi > lo) || Overlaps(shape, hi))
                {
                    return null;
                }

                if (Overlaps(shape, System.Math.Max(lo, hi - fine)))
                {
                    return hi;
                }
            }

            for (var n = 0; n < 40 && hi - lo > fine; n++)
            {
                var mid = (lo + hi) / 2;
                if (Overlaps(shape, mid))
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            return System.Math.Ceiling(hi / fine - 1e-6) * fine;
        }
    }

    /// <summary>
    /// A step that stands a pattern's copies apart: <paramref name="Least"/> where it is the step found that stands two
    /// neighbours apart, checked against every pair of the pattern's copies laid out at it (<see cref="Spread.Clear"/>,
    /// <see cref="Spread.Stands"/>); else the solid's reach, which stands any two copies at least that far apart
    /// (<see cref="Spread.Proof"/>). <paramref name="Stands"/> checks a step and a count the words would give, so only
    /// figures that clear are given.
    /// </summary>
    public sealed record Clearing(double Step, bool Least, System.Func<double, int, bool> Stands)
    {
        /// <summary>Where it is the step found (<see cref="Least"/>): whether Kerf left a step tried on the way in doubt, so
        /// that, taken as overlapping, a smaller one may clear too and this one isn't known to be the least.</summary>
        public bool InDoubt { get; init; }
    }

    /// <summary>Copies that overlap each other, in words; which pairs (numbered as the maker counts them, the solid itself
    /// the first); and, where the spread is known, a step that stands them apart, or none where none could be checked
    /// (<paramref name="Unsure"/> where one was found for neighbours but copies further apart still meet at it).</summary>
    public sealed record Overlapping(string Said, Clearing? Clear, System.Collections.Generic.IReadOnlyCollection<(int, int)> Pairs, bool Unsure = false)
    {
        /// <summary>Whether Kerf left a Boolean of the search for a step in doubt, so that where none is given
        /// (<see cref="Unsure"/>), the doubt may be why, not copies further apart that meet.</summary>
        public bool InDoubt { get; init; }
    }

    /// <summary>
    /// Copies that overlap each other, in any pattern; null where none do. The joined copies' volume says whether any do;
    /// only then are the solids of every copy swept by their boxes along X, so only those whose boxes meet are Booleaned,
    /// never every pair; each pair named as the maker counts the copies, the solid itself the first. Two solids of the one
    /// copy that overlap (a list given as the shape) are the shape's own, not the pattern's, and say nothing; where the
    /// volume says copies overlap and no pair can be found, that is still said. Where the <paramref name="spread"/> is
    /// known (a row, a ring), how far each pair overlaps is said, along the way the copies go: the step that stands them
    /// apart (<see cref="Clearing"/>, where it is the one found and checked) less how far apart the pair is (round a
    /// ring, the shorter way, so the last copy and the first of a part ring that comes back round too); a pair
    /// overlapping by no more than a hair, touching, isn't said, as it isn't an overlap. Only the deepest two depths are
    /// said pair by pair, the rest counted.
    /// </summary>
    public static Overlapping? Overlap(Part shape, System.Collections.Generic.IReadOnlyList<Kerf.Topology.Shape> copies, Part joined, Spread? spread = null)
    {
        if (copies.Count == 0 || joined.Volume >= (copies.Count + 1) * shape.Volume * (1 - 1e-6))
        {
            return null;
        }

        const double hair = 1e-5;
        static bool Across(double a0, double a1, double b0, double b1) => System.Math.Min(a1, b1) - System.Math.Max(a0, b0) > hair;
        var items = shape.Solids().Select(s => (N: 0, S: (Kerf.Topology.Shape)s))
                         .Concat(copies.SelectMany((c, k) => c.Solids().Select(s => (N: k + 1, S: (Kerf.Topology.Shape)s))))
                         .Select(x => (x.N, x.S, B: Boxes.Of(x.S).Box)).OrderBy(x => x.B.Minimum.X).ThenBy(x => x.N).ToList();
        var crossing = new System.Collections.Generic.SortedSet<(int, int)>();
        // Pairs of copies whose Boolean Kerf left in doubt (Ask): never taken as apart, said as pairs that may overlap.
        var doubted = new System.Collections.Generic.SortedSet<(int, int)>();
        var own = false;
        for (var a = 0; a < items.Count; a++)
        {
            for (var b = a + 1; b < items.Count && items[b].B.Minimum.X <= items[a].B.Maximum.X - hair; b++)
            {
                var (p, q) = (items[a], items[b]);
                if (!Across(p.B.Minimum.Y, p.B.Maximum.Y, q.B.Minimum.Y, q.B.Maximum.Y) || !Across(p.B.Minimum.Z, p.B.Maximum.Z, q.B.Minimum.Z, q.B.Maximum.Z))
                {
                    continue;
                }

                var asked = Ask(new Part(p.S).Intersect(q.S), p.S, q.S);
                if (asked.Doubtful)
                {
                    if (p.N != q.N)
                    {
                        doubted.Add((System.Math.Min(p.N, q.N) + 1, System.Math.Max(p.N, q.N) + 1));
                    }

                    continue;
                }

                if (!asked.Result.TryGetValue(out var shared) || shared.Volume <= 1e-6 * System.Math.Min(p.S.Volume, q.S.Volume))
                {
                    continue;
                }

                if (p.N == q.N)
                {
                    own = true;
                }
                else
                {
                    crossing.Add((System.Math.Min(p.N, q.N) + 1, System.Math.Max(p.N, q.N) + 1));
                }
            }
        }

        static string Named(System.Collections.Generic.IReadOnlyCollection<(int, int)> pairs) =>
            string.Join(", ", pairs.Take(3).Select(p => $"{p.Item1} and {p.Item2}")) +
            (pairs.Count > 3 ? $", and {pairs.Count - 3} more {(pairs.Count == 4 ? "pair" : "pairs")}" : "");
        // What was found, with the pairs Kerf left in doubt said beside it: never dropped, never counted as overlapping.
        const string whyDoubted = ", as Kerf's Boolean that finds it failed or gave a warning that leaves it in doubt.";
        Overlapping? Doubted(Overlapping? found) =>
            doubted.Count == 0 ? found
            : found is null ? new Overlapping($"Some of the pattern's copies may overlap each other: whether numbers {Named(doubted)} (counting the solid itself as number 1) do " +
                                              $"isn't known{whyDoubted}", null, crossing)
            : found.Pairs.Count == 0
                ? found with { Said = $"{found.Said} Which of them do isn't known, as Kerf's Boolean that finds it failed or gave a warning that leaves it in doubt for numbers " +
                                      $"{Named(doubted)} (counting the solid itself as number 1)." }
                : found with { Said = $"{found.Said} Whether numbers {Named(doubted)} overlap too isn't known{whyDoubted}" };
        if (crossing.Count == 0)
        {
            return Doubted(own ? null : new Overlapping("Some of the pattern's copies overlap each other, so they are joined where they meet.", null, crossing));
        }
        const string counting = " (counting the solid itself as number 1), so they are joined where they meet.";
        if (spread is null)
        {
            return Doubted(new Overlapping($"The pattern's copies overlap each other: numbers {Named(crossing)}{counting}", null, crossing));
        }

        // A step that stands them apart: the one found for neighbours, where every pair of the copies laid out at it stands
        // apart too (round a ring, as many as fit all the way round at it); else the solid's reach, which always does.
        var count = copies.Count + 1;
        int Steps((int, int) p) => spread.Round > 0 ? System.Math.Min(p.Item2 - p.Item1, spread.Round - (p.Item2 - p.Item1)) : p.Item2 - p.Item1;
        var found = spread.Clear(shape, crossing.Any(p => Steps(p) == 1));
        bool Stands(double s, int n) => spread.Stands(shape, s, n);
        // A step found is one Kerf surely clears, every pair checked (a doubt is taken as overlapping); where Kerf left a step
        // tried in doubt on the way, it isn't known to be the least, and says so (InDoubt), never called least.
        Clearing? clear = found is { } c && Stands(c, spread.Turns ? System.Math.Min(count, (int)System.Math.Floor(360 / c + 1e-9)) : count)
            ? new Clearing(c, true, Stands) { InDoubt = spread.Doubted }
            : spread.Proof(shape) is { } proof ? new Clearing(proof, false, Stands) : null;

        // How far each pair overlaps, from the step found, less how far apart the pair is; none where the step found isn't
        // one that stands every pair apart, as the depth would then be no measure of anything.
        double? Depth((int, int) p) => clear is { Least: true, InDoubt: false } ? clear.Step - spread.Gap(spread.Step, p.Item2 - p.Item1) : null;
        var said = crossing.Where(p => Depth(p) is not { } d || System.Math.Abs(d) > hair).ToList();
        if (said.Count == 0)
        {
            return Doubted(null);
        }

        var groups = said.GroupBy(p => Depth(p) is { } d && d > hair ? System.Math.Round(d, 4) : (double?)null).OrderByDescending(g => g.Key ?? double.MaxValue).ToList();
        var parts = groups.Take(2).Select(g => $"numbers {Named([.. g])}" + (g.Key is { } d ? $" by {/*<*/Values.InWords.Limit(spread.Unit, d, null, /*>*/Figure(d)/*<*/)/*>*/}{spread.Unit}" : "")).ToList();
        var more = groups.Skip(2).Sum(g => g.Count());
        if (more > 0)
        {
            parts.Add($"and {more} more {(more == 1 ? "pair" : "pairs")} by less");
        }

        var way = groups.Any(g => g.Key is not null) ? $" {spread.Way}" : "";
        return Doubted(new Overlapping($"The pattern's copies overlap each other: {string.Join("; ", parts)}{way}{counting}", clear, crossing,
                                       clear is null && found is not null) { InDoubt = spread.Doubted });
    }

    /// <summary>The Draft's refusal of no angle.</summary>
    public const string NoAngle = "The angle can't be zero: nothing would be drafted.";

    /// <summary>Faces drafted, as the Draft node drafts them: no angle refused in the node's words. Faces Kerf can't draft
    /// (a sphere's, a spline's) are Kerf's failure, <c>modeling.draft-failed</c>, as in the graph.</summary>
    public static Part Draft(Part solid, ShapeList<Kerf.Topology.Face> faces, Frame3D plane, double angle)
    {
        if (angle == 0)
        {
            throw new Refused("swarf.zero-angle", NoAngle);
        }

        return Warned.Kept(Drafted(solid, faces, plane, angle)).Value;
    }

    /// <summary>The error of a draft of a face with something beside it that it can't get past.</summary>
    public const string DraftBlocked = "swarf.draft-blocked";

    /// <summary>Kerf's draft, refused in words where Kerf throws instead (C37; Kerf #267): a side under a rounded edge at any
    /// angle, or one that would reach a hole or the edge of its block.</summary>
    public static Kerf.Result<Part> Drafted(Part solid, ShapeList<Kerf.Topology.Face> faces, Frame3D plane, double angle)
    {
        try
        {
            return Kerf.Modeling.Operations.Draft(solid, faces, plane, Angle.FromDegrees(angle));
        }
        catch (System.InvalidOperationException e) when (e.Message.Contains("empty Shape has no center", System.StringComparison.Ordinal))
        {
            throw new Refused(DraftBlocked, $"The {(faces.Count == 1 ? "face" : "faces")} can't be tilted by {Figure(angle)}°: something beside {(faces.Count == 1 ? "it" : "them")} is in the way, such as a rounded edge or a hole.",
                "Draft first, then round the edges. If nothing beside them is rounded, try a smaller angle.");
        }
    }

    /// <summary>The code of a sweep's profile, to be put at the path's start, that wasn't drawn level with XY.</summary>
    public const string SectionPlane = "swarf.sweep-section-plane";

    /// <summary>The code of a sweep's profile, left where it is, that isn't on the path (refused) or lies well off square to it (a warning).</summary>
    public const string SectionOffPath = "swarf.sweep-section-off-path";

    /// <summary>
    /// A sweep's profile put at the path's start, facing along it, as the Sweep node puts it: its X and Y where they were drawn, about the
    /// start, and its height above XY taken off, as otherwise it would lie that far ahead of the start and Kerf would carry it off the path.
    /// One that isn't level is refused: which way up it is meant can't be read from a sketch once it is made, and swept as if drawn on XY
    /// it is edge on, or comes out thinner than it was drawn.
    /// </summary>
    public static Sketch SweepFromStart(Sketch profile, Kerf.Topology.Wire path, Kerf.Geometry.CurveFrameMode turned)
    {
        const string leave = "or place it across the path where it belongs, and choose Where it is for Profile";
        double? height = null;
        foreach (var face in profile.Faces())
        {
            if (SweepLean(face.NormalAt(), new Kerf.Geometry.Vector3D(0, 0, 1)) is var lean && lean > 0.01)
            {
                throw new Refused(SectionPlane, $"The Sketch is drawn on a plane {SweepFigure(lean)}° from level, and At the start takes a sketch as drawn on XY.",
                    $"Draw it on XY, about the origin; {leave}.");
            }

            var z = face.Center().Z;
            if (height is { } first && System.Math.Abs(z - first) > 1e-4)
            {
                throw new Refused(SectionPlane, $"The Sketch has faces at different heights, {SweepLength(first)} mm and {SweepLength(z)} mm, and At the start puts them all at the path's start.",
                    $"Draw them all on XY, about the origin; {leave}.");
            }

            height ??= z;
        }

        var start = path.PlacementAt(0, frameMode: turned);
        return (height is { } up && System.Math.Abs(up) > 1e-9 ? start * Kerf.Topology.Placement.Translation(new Kerf.Geometry.Vector3D(0, 0, -up)) : start) * profile;
    }

    /// <summary>A sweep's profile left where it is, as the Sweep node leaves it: refused where it isn't on the path, and warned of where it lies
    /// well off square to it.</summary>
    public static Sketch SweepFromWhereItIs(Sketch profile, Kerf.Topology.Wire path, Kerf.Geometry.Vector3D? up)
    {
        if (SweepOffPath(profile, path, up) is { } doubt)
        {
            Warned.Add(SectionOffPath, doubt.Said);
        }

        return profile;
    }

    /// <summary>How far off square to the path a profile placed part-way along it may lie, in degrees, before it is said. A thread's or a spring's
    /// is drawn on a plane through the helix's axis, off by the helix's own slope (5.7° for a 5 mm pitch 16 mm across), and is meant so; at 10°
    /// the solid is 1.5% thinner across the path than the profile drawn.</summary>
    public const double LeanUnsaid = 10;

    /// <summary>
    /// What to warn of a sweep's profile left where it is; null where there is nothing to say. Kerf carries it from where the path crosses its
    /// plane, the crossing nearest it: so one anywhere along the path, or to one side of it, is swept as drawn, both ways from there. Where the
    /// path doesn't cross its plane, or only somewhere further off than an end it lies beyond, the whole solid is carried off the path by as much: that is
    /// refused, unless the path is one straight line, where it is right anywhere. Where the path crosses its plane at a slant (a profile
    /// drawn ahead of the start of a path that bends) the solid is thinner across the path than the profile: that is warned of, but for one on the plane of an open
    /// path's end, which was plainly placed there. Kept facing <paramref name="up"/>, only the way it heads round that axis counts, as it is meant to keep its tilt to it.
    /// </summary>
    public static (string Said, string Try)? SweepOffPath(Sketch profile, Kerf.Topology.Wire path, Kerf.Geometry.Vector3D? up)
    {
        var edges = System.Linq.Enumerable.ToList(path.Edges());
        if (System.Linq.Enumerable.All(edges, e => e.GeometryKind == GeometryKind.Line && SweepLean(e.TangentAt(0), edges[0].TangentAt(0)) < 1e-4))
        {
            return null;
        }

        var curve = path.AsCurve();
        var (least, most) = (curve.Range.Minimum, curve.Range.Maximum);
        var (start, end) = (curve.Evaluate(least), curve.Evaluate(most));
        var closed = start.DistanceTo(end) < 1e-4;

        // Points close enough together that the chords are the path's length to a thousandth, so no turn of a helix is stepped over.
        double[] at;
        Kerf.Geometry.Point3D[] points;
        for (var n = 128; ; n *= 2)
        {
            at = [.. System.Linq.Enumerable.Select(System.Linq.Enumerable.Range(0, n + 1), k => least + ((most - least) * k / n))];
            points = [.. System.Linq.Enumerable.Select(at, curve.Evaluate)];
            if (n >= 1 << 15 || System.Linq.Enumerable.Sum(System.Linq.Enumerable.Range(1, n), k => points[k].DistanceTo(points[k - 1])) > 0.999 * path.Length)
            {
                break;
            }
        }

        // The way along the path either side of a place on it, which differ at a corner: the nearer square to the profile counts.
        double LeanAt(double u, Kerf.Geometry.Vector3D normal)
        {
            var hair = (most - least) * 1e-6;
            double Side(double v) => SweepHeading(curve.Derivative(System.Math.Clamp(v < least && closed ? v + most - least : v > most && closed ? v - most + least : v, least, most), 1), normal, up);
            return System.Math.Min(Side(u - hair), Side(u + hair));
        }

        const string mend = "Place it across the path, square to it; or draw it on XY about the origin and choose At the start for Profile, which puts it there.";
        (Kerf.Geometry.Point3D Point, double Lean)? worst = null;
        foreach (var face in profile.Faces())
        {
            var (centre, normal) = (face.Center(), face.NormalAt());
            double Off(Kerf.Geometry.Point3D p) => (p - centre).Dot(normal) / normal.Magnitude;
            (Kerf.Geometry.Point3D Point, double Lean, bool AtAnEnd)? crossed = null;
            void Cross(double u, bool atAnEnd)
            {
                var p = curve.Evaluate(u);
                if ((crossed is not { } nearest || p.DistanceTo(centre) < nearest.Point.DistanceTo(centre) - 1e-4) && LeanAt(u, normal) is var lean && (atAnEnd || lean < 89))
                {
                    crossed = (p, lean, atAnEnd);
                }
            }

            // As near its plane as Kerf takes an end to be on it; the ends first, as the path also passes through the plane there.
            foreach (var u in closed ? System.Array.Empty<double>() : [least, most])
            {
                if (System.Math.Abs(Off(curve.Evaluate(u))) <= 1e-5)
                {
                    Cross(u, true);
                }
            }

            for (var k = 0; k < points.Length; k++)
            {
                if (System.Math.Abs(Off(points[k])) <= 1e-5)
                {
                    Cross(at[k], false);
                }
                else if (k > 0 && Off(points[k - 1]) > 0 != Off(points[k]) > 0)
                {
                    var (low, high, above) = (at[k - 1], at[k], Off(points[k - 1]) > 0);
                    for (var n = 0; n < 60; n++)
                    {
                        var middle = (low + high) / 2;
                        (low, high) = Off(curve.Evaluate(middle)) > 0 == above ? (middle, high) : (low, middle);
                    }

                    Cross(low, false);
                }
            }

            var near = start.DistanceTo(centre) <= end.DistanceTo(centre) ? start : end;
            if (crossed is null && !closed && System.Math.Min(System.Math.Abs(Off(start)), System.Math.Abs(Off(end))) <= 0.01)
            {
                continue; // at an end but for rounding (a figure typed to two places), which is where Kerf takes it to be
            }

            if (crossed is null && closed)
            {
                throw new Refused(SectionOffPath, $"The Sketch isn't on the path: the path never crosses the plane it is on, at {At(centre)}.", mend);
            }

            if (crossed is null)
            {
                near = System.Math.Abs(Off(start)) <= System.Math.Abs(Off(end)) ? start : end;
            }

            if (crossed is null || (!closed && !crossed.Value.AtAnEnd && crossed.Value.Lean > 1 && near.DistanceTo(centre) < crossed.Value.Point.DistanceTo(centre)))
            {
                throw new Refused(SectionOffPath,
                    $"The Sketch isn't on the path: the path {(near == start ? "starts" : "ends")} at {At(near)}, {Fine(System.Math.Abs(Off(near)))} mm from the plane the Sketch is on, so the solid would run off to one side of it.", mend);
            }

            if (crossed is { AtAnEnd: false } slanted && slanted.Lean > LeanUnsaid && !(worst?.Lean >= slanted.Lean))
            {
                worst = (slanted.Point, slanted.Lean);
            }
        }

        return worst is not { } leaning ? null
            : ($"The Sketch isn't square to the path where the path crosses its plane, at {At(leaning.Point)}: it leans {SweepFigure(leaning.Lean)}° from square, so the solid is thinner across the path than the profile drawn.", mend);

        static string At(Kerf.Geometry.Point3D p) => $"({SweepLength(p.X)}, {SweepLength(p.Y)}, {SweepLength(p.Z)}) mm";
    }

    /// <summary>How far a profile's plane is from square to the way the path runs, in degrees: seen along an axis it keeps facing, where there is one.</summary>
    public static double SweepHeading(Kerf.Geometry.Vector3D along, Kerf.Geometry.Vector3D normal, Kerf.Geometry.Vector3D? up)
    {
        if (up is { } axis)
        {
            Kerf.Geometry.Vector3D Level(Kerf.Geometry.Vector3D v) => v - (axis * (v.Dot(axis) / axis.Dot(axis)));
            var (way, facing) = (Level(along), Level(normal));
            if (way.Magnitude > 1e-6 * along.Magnitude && facing.Magnitude > 1e-6 * normal.Magnitude)
            {
                return SweepLean(way, facing);
            }
        }

        return SweepLean(along, normal);
    }

    // The angle between two lines, in degrees, whichever way along each.
    private static double SweepLean(Kerf.Geometry.Vector3D a, Kerf.Geometry.Vector3D b) => System.Math.Atan2(a.Cross(b).Magnitude, System.Math.Abs(a.Dot(b))) * 180 / System.Math.PI;

    // A figure to a hundredth, as a maker reads it, never "-0". These helpers are named for the sweep, as a program carries every member of
    // Checks whose name it writes anywhere: a plainer name put them in programs with no sweep.
    private static string SweepFigure(double x) => (System.Math.Round(x, 2) is var r && r == 0 ? 0 : r).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    // The same of a length, carried as a value so it is said in the document's own unit.
    private static string SweepLength(double mm) => /*<*/Values.InWords.Figure(mm, /*>*/SweepFigure(mm)/*<*/, 2)/*>*/;

    /// <summary>The code of a point Kerf couldn't place inside or outside a shape.</summary>
    public const string Undecided = "swarf.point-undecided";

    /// <summary>
    /// Kerf's answer to whether a point is in a solid or on a face (<paramref name="ask"/> of <paramref name="point"/>, its
    /// <c>IsInside</c>). Kerf 0.10.0 may not be able to decide, where the point lies so near a curved face that no line
    /// from it can be proved to cross where it does; it then throws, and the step is refused in Swarf's words, the node's
    /// error in the graph and the same in the exported code, never read as outside (wrong must be loud).
    /// </summary>
    public static bool Decided(System.Func<Kerf.Geometry.Point3D, bool> ask, Kerf.Geometry.Point3D point)
    {
        try
        {
            return ask(point);
        }
        catch (ModelingException e) when (e.Error.Code == Kerf.Measurement.MeasurementDiagnostics.ClassificationUnknown)
        {
            throw new Refused(Undecided,
                $"Kerf couldn't tell whether the point ({/*<*/Values.InWords.Figure(point.X, /*>*/Figure(point.X)/*<*/)/*>*/}, {/*<*/Values.InWords.Figure(point.Y, /*>*/Figure(point.Y)/*<*/)/*>*/}, {/*<*/Values.InWords.Figure(point.Z, /*>*/Figure(point.Z)/*<*/)/*>*/}) mm is inside the shape: it lies too near a curved face to be sure, so it isn't taken as outside.",
                /*<*/Values.InWords.Fixed(/*>*/"Move the feature a little (0.01 mm will do), so it doesn't graze the curved face; or check the solid is valid."/*<*/)/*>*/)
            {
                Detail = e.Error.Message,
            };
        }
    }

    /// <summary>
    /// Kerf's distance from a solid to another shape (<paramref name="measure"/>, its <c>DistanceTo</c>): Kerf 0.10.0 asks
    /// whether one lies inside the other, and where it can't decide a point it fails rather than guess
    /// (<c>measurement.classification-unknown</c>); the step is then refused in Swarf's words, as <see cref="Decided"/>
    /// refuses, never taken as near or as apart.
    /// </summary>
    public static double Distance(System.Func<double> measure)
    {
        try
        {
            return measure();
        }
        catch (ModelingException e) when (e.Error.Code == Kerf.Measurement.MeasurementDiagnostics.ClassificationUnknown)
        {
            throw new Refused(Undecided,
                "Kerf couldn't measure how far apart two shapes are and be sure it is right: it couldn't tell whether a point lies inside one, as it is too near a curved face.",
                /*<*/Values.InWords.Fixed(/*>*/"Move the feature a little (0.01 mm will do), so it doesn't graze the curved face; or check the solid is valid."/*<*/)/*>*/)
            {
                Detail = e.Error.Message,
            };
        }
    }

    /// <summary>The code of a check that turns on a distance Kerf couldn't prove closely enough to tell which way it goes.</summary>
    public const string DistanceUndecided = "swarf.distance-undecided";

    /// <summary>
    /// How near a distance may come to the line a check draws (a least gap, the least wall) and still be at it, in
    /// millimetres: a millionth, the figure under which two shapes touch (Check fit's <c>Meeting</c>). Far below anything a
    /// printer or a mill makes, and above what Kerf proves a distance settled in closed form to (Kerf 0.10.0-offline.8, its
    /// decision 11305: 1e-7, or 2e-7 against a solid), so a wall or a gap made exactly at its line is settled by Kerf's
    /// proof alone, where a billionth left it undecided. A distance proved only to a search's share (a thousandth of it:
    /// free-form faces, most pairs with a cone, two skew circles) can still lie either side, and is said as such.
    /// </summary>
    public const double AtTheLine = 1e-6;

    /// <summary>
    /// A distance as Kerf proves it (Kerf 0.10.0-offline.7, its decisions 10602 and 10709; offline.8's 11305):
    /// <see cref="Found"/> is how far apart two real points of the shapes are, so the least is never more;
    /// <see cref="Least"/> is the least it may be. Proved, the least is within Kerf's allowance of the figure, what the
    /// method that settled it proves: 1e-7 (2e-7 against a solid) where every near pair is settled in closed form, up to a
    /// thousandth of the figure where a search proves only that share. Unproved (<c>measurement.distance-unproven</c>), Kerf
    /// searched a face only so far, or couldn't place a point near a solid's boundary, and the least may be as low as its
    /// <c>lower</c>. A check against a figure is sure only where both lie on one side of it. <see cref="Allowance"/> is
    /// Kerf's own, as it gives it: the words say it, never the figure less the least, whose subtraction is noisy at the
    /// figure's last place (at 100 mm an allowance of 1e-7 comes back 9.9999994e-8) and could be said under what Kerf proved.
    /// </summary>
    public readonly record struct Apart(double Found, double Least, bool Proved, double Allowance)
    {
        /// <summary>Whether Kerf's measure passed through an approximation it kept past its tolerance
        /// (<c>geometry.conversion-inexact</c>): then even <see cref="Found"/> is of shapes Kerf moved, not two real points,
        /// so it is only about the distance, and nothing is proved of how near they come (the least is nought).</summary>
        public bool Approximated { get; init; }

        /// <summary>
        /// Whether the least is at most <paramref name="within"/>, where Kerf proved which; where it didn't (the figure and
        /// the least lie either side of it), <paramref name="unsure"/>'s answer: the caller's own way of deciding, its exact
        /// test, or what it says it may be. There is no answer without one, so an unproved distance is never read as if it
        /// were proved one way or the other by default.
        /// </summary>
        public bool Within(double within, System.Func<bool> unsure) => Found <= within || (Least <= within && unsure());

        /// <summary>Whether Kerf proved which side of <paramref name="within"/> the least is.</summary>
        public bool Settles(double within) => Found <= within || Least > within;

        /// <summary>The figure of <paramref name="what"/>, <paramref name="less"/> taken off it, and how closely Kerf proves
        /// it, in Swarf's words: "Kerf measured the wall as 1 mm, proved only to within 0.0036 mm", or "Kerf found the wall
        /// 1 mm, but couldn't prove there is no nearer place, and it may be as little as 0.6 mm".</summary>
        public string Figures(string what, double less = 0) => Proved
            ? $"Kerf measured {what} as {Fine(System.Math.Max(0, Found - less))} mm, proved only to within {AtMost(Allowance)} mm"
            : $"Kerf found {what} {About}{Fine(System.Math.Max(0, Found - less))} mm, but couldn't prove there is no nearer place, and it may be as little as {AtLeast(System.Math.Max(0, Least - less))} mm";

        /// <summary>How the figure stands, in Swarf's words: "proved to within 0.0002 mm", or what Kerf couldn't prove.</summary>
        public string Said => Proved
            ? $"Kerf proves a distance to within {AtMost(Allowance)} mm"
            : $"Kerf found them {About}{Fine(Found)} mm apart but couldn't prove there is no nearer place: {Lowest}";

        /// <summary>"about " where the figure was measured through an approximation (<see cref="Approximated"/>), so is of
        /// shapes Kerf moved; nothing otherwise.</summary>
        public string About => Approximated ? "about " : "";

        /// <summary>The least it may be, in words: "the least may be as little as 0.0993 mm", or that they may even touch or overlap (a point Kerf couldn't place inside or outside a solid leaves nothing proved).</summary>
        public string Lowest => Least <= 1e-6 ? "they may even touch or overlap" : $"the least may be as little as {AtLeast(Least)} mm";
    }

    /// <summary>
    /// Kerf's distance read as <see cref="Apart"/>, or null where Kerf failed to measure it. The <c>lower</c> of an unproved
    /// one is the least it may be; a proved one's, its figure less the allowance. Where Kerf also kept an approximation past
    /// its tolerance on the way (<c>geometry.conversion-inexact</c>, which any of its watched operations may give from
    /// 0.10.0-offline.8), the figure is of shapes moved from the true ones by an amount Kerf doesn't give in the model's
    /// units (its <c>largest</c> may be a parameter's, is the worst by its ratio to its tolerance, and the approximations of
    /// both shapes add), so nothing is proved of the least: it is nought, the shapes may even meet (Kerf request 57).
    /// </summary>
    public static Apart? Proof(Kerf.Result<Kerf.Measurement.DistanceResult> measured)
    {
        if (!measured.TryGetValue(out var distance) || distance.Solutions.Length == 0)
        {
            return null;
        }

        double? lower = null;
        var inexact = false;
        foreach (var diagnostic in measured.Diagnostics)
        {
            if (diagnostic.Code == Kerf.Measurement.MeasurementDiagnostics.DistanceUnproven)
            {
                // Without its lower, nothing is proved but that the least is no less than nought.
                lower = System.Math.Min(lower ?? double.PositiveInfinity, diagnostic.TryGetValue("lower", out var l) ? l : 0);
            }
            else if (diagnostic.Code == Kerf.Geometry.GeometryDiagnostics.ConversionInexact)
            {
                inexact = true;
            }
        }

        var least = inexact ? 0 : lower ?? distance.Value - distance.Uncertainty;
        return new Apart(distance.Value, System.Math.Max(0, System.Math.Min(least, distance.Value)), lower is null && !inexact, distance.Uncertainty) { Approximated = inexact };
    }

    /// <summary>
    /// Whether two shapes come within <paramref name="within"/> of each other, as Kerf proves it, for a check that has no
    /// safe answer of its own. Where the answer turns on less than Kerf proved (the figure within its allowance of
    /// <paramref name="within"/>, or a distance it couldn't prove either side of it), the step is refused in Swarf's words,
    /// saying <paramref name="what"/> was checked ("whether the profile's holes touch"), never taken as near or as apart
    /// (wrong must be loud). A check with a safe side (a warning it can give, a way round it can take) asks
    /// <see cref="Near(Kerf.Topology.Shape, Kerf.Topology.Shape, double, System.Func{Apart, bool})"/> and decides for itself instead: a refusal there would
    /// fail a part that builds. A point Kerf can't place inside or outside is refused as <see cref="Distance"/> refuses it.
    /// </summary>
    public static bool Within(Kerf.Topology.Shape a, Kerf.Topology.Shape b, double within, string what)
    {
        var apart = Measured(a, b);
        return apart.Within(within, () => throw new Refused(DistanceUndecided,
            $"Kerf couldn't measure a distance closely enough to tell {what}: " +
            $"{(apart.Proved ? $"it is {Fine(apart.Found)} mm, within {AtMost(apart.Allowance)} mm (as closely as Kerf proves it) of the {Fine(within)} mm that decides it" : $"{apart.Said}, and {Fine(within)} mm decides it")}.",
            /*<*/Values.InWords.Fixed(/*>*/"Move the feature a little (0.01 mm will do), so it is clearly clear of the other shape or clearly on it."/*<*/)/*>*/));
    }

    /// <summary>
    /// Whether two shapes come within <paramref name="within"/> of each other, where Kerf proves which; where it doesn't,
    /// <paramref name="unsure"/> decides, given what Kerf measured: the caller's exact test where it has one, else the
    /// outcome it says "may" of (a wall that may be thin). It must be given, so a check can't take a side by default.
    /// Kerf's failure is raised as <see cref="Measured(Kerf.Topology.Shape, Kerf.Topology.Shape)"/> raises it.
    /// </summary>
    public static bool Near(Kerf.Topology.Shape a, Kerf.Topology.Shape b, double within, System.Func<Apart, bool> unsure)
    {
        var apart = Measured(a, b);
        return apart.Within(within, () => unsure(apart));
    }

    /// <summary>Whether a shape comes within <paramref name="within"/> of a point, as <see cref="Near(Kerf.Topology.Shape, Kerf.Topology.Shape, double, System.Func{Apart, bool})"/>.</summary>
    public static bool Near(Kerf.Topology.Shape a, Kerf.Geometry.Point3D point, double within, System.Func<Apart, bool> unsure) =>
        Near(a, Kerf.Construction.ShapeFactory.VertexAt(point), within, unsure);

    /// <summary>
    /// Kerf's distance between two shapes as <see cref="Apart"/>. Where Kerf fails, its failure is raised as its own
    /// shorthand raises it (a point it can't place refused as <see cref="Distance"/> refuses it), so the node fails with
    /// Kerf's code and words, never with a figure.
    /// </summary>
    public static Apart Measured(Kerf.Topology.Shape a, Kerf.Topology.Shape b)
    {
        var measured = Kerf.Measurement.MeasureOperations.Distance(a, b);
        // <not-exported>
        measured = Values.KerfSeam.With(measured); // a test's warning, to show a node says it (Swarf alone)
        // </not-exported>
        // Any other warning Kerf gives with the distance (an approximation it kept past its tolerance, from Kerf
        // 0.10.0-offline.8) is kept as the node's, once however often the check measures: only the distance's own proof is
        // the check's to decide on (it makes the distance unproved too, Proof).
        if (measured.IsSuccess)
        {
            Warned.KeepOnce(System.Linq.Enumerable.Where(measured.Diagnostics, d => d.Code != Kerf.Measurement.MeasurementDiagnostics.DistanceUnproven));
        }

        return Proof(measured) ?? new Apart(Distance(() => a.DistanceTo(b)), 0, false, double.NaN);
    }

    /// <summary>
    /// Kerf's distance used only where nothing of the node's result hangs on its warnings: a hint something else confirms (a
    /// taper's loops' nearest, which their offsets then check), or any point Kerf finds on a face to remember it by. Named so
    /// that it is a choice, not a call that forgets them; its proof is read as <see cref="Proof"/> reads it.
    /// </summary>
    public static Kerf.Result<Kerf.Measurement.DistanceResult> Hinted(Kerf.Topology.Shape a, Kerf.Topology.Shape b) => Kerf.Measurement.MeasureOperations.Distance(a, b);

    /// <summary>
    /// What a Boolean gave that a node only asks a question of, never making its value of it (whether two copies overlap,
    /// what a hole's tool reaches behind its face, whether a nut trap's pocket and its air meet): Kerf's result, and
    /// whether the answer is in doubt (<see cref="Doubts"/>, or Kerf gave none), so the node takes the safe side and says
    /// so rather than decide by it quietly.
    /// </summary>
    public sealed record Asked(Kerf.Result<Part> Result, bool Doubtful)
    {
        /// <summary>What Kerf gave, where it gave it with nothing to leave it in doubt; else null, the caller's safe side.</summary>
        public Part? Sure => !Doubtful && Result.TryGetValue(out var part) ? part : null;
    }

    /// <summary>
    /// A Boolean a node asks a question of (<see cref="Asked"/>), between <paramref name="a"/> and <paramref name="b"/>
    /// (the first of a list): its warnings kept as the node's, once however often it asks (<see cref="Warned.KeepOnce"/>;
    /// in the exported code, in <c>Warned.Said</c>), but <c>boolean.empty-result</c>, which is the answer itself; and
    /// whether the answer may be wrong, so the caller takes the safe side and says so. The one way a node asks one.
    /// </summary>
    public static Asked Ask(Kerf.Result<Part> result, Kerf.Topology.Shape a, Kerf.Topology.Shape b)
    {
        // <not-exported>
        result = Values.KerfSeam.WithBoolean(result, a, b); // a test's warning, to show each question takes the safe side (Swarf alone)
        result = Values.KerfSeam.Planted("boolean", result);
        // </not-exported>
        // A fault in Kerf is no answer to take the safe side of: it ends the check (KerfFaults).
        KerfFaults.Check(result.Diagnostics, "a Boolean it asked of Kerf, to check the result");
        if (!result.IsSuccess)
        {
            return new Asked(result, true);
        }

        var warnings = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(result.Diagnostics,
            d => d.Severity == Kerf.Severity.Warning && d.Code.Value != EmptyResult));
        Warned.KeepOnce(warnings);
        return new Asked(result, Doubts(warnings));
    }

    /// <summary>
    /// Any other result of Kerf's a node only asks a question of (an offset of a taper's outline, the prism that finds what
    /// is in line with a profile), as <see cref="Ask(Kerf.Result{Part}, Kerf.Topology.Shape, Kerf.Topology.Shape)"/> asks a
    /// Boolean: its warnings kept as the node's, once however often it asks, but those of <paramref name="read"/>, which the
    /// caller reads and says itself (an offset's <c>offset.approximate</c>, which a taper's guard reads); and whether it is in
    /// doubt (<paramref name="doubtful"/>): Kerf failed, or gave any other warning. The caller takes its safe side and says so.
    /// </summary>
    public static Kerf.Result<T> Ask<T>(Kerf.Result<T> result, out bool doubtful, params string[] read)
    {
        // <not-exported>
        result = Values.KerfSeam.WithQuestion(result); // a test's warning, to show each question takes the safe side (Swarf alone)
        result = Values.KerfSeam.Planted("question", result);
        // </not-exported>
        // A fault in Kerf is no answer to take the safe side of: it ends the judgement (KerfFaults).
        KerfFaults.Check(result.Diagnostics, "an offset or other step it asked of Kerf, to judge the result");
        if (!result.IsSuccess)
        {
            doubtful = true;
            return result;
        }

        var warnings = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(result.Diagnostics,
            d => d.Severity == Kerf.Severity.Warning && System.Array.IndexOf(read, d.Code.Value) < 0));
        Warned.KeepOnce(warnings);
        doubtful = warnings.Count > 0;
        return result;
    }

    // Kerf's codes for a Boolean's answer that is nothing shared, and for one proved wrong at first and made again, exactly
    // (the other way round, or each crossing near a vertex given its own), and checked.
    private const string EmptyResult = "boolean.empty-result";

    private static readonly string[] MadeAgainExactly = ["boolean.retried-with-inputs-swapped", "boolean.retried-with-separate-crossing-vertices"];

    /// <summary>
    /// Whether any of Kerf's warnings on a Boolean leaves its answer in doubt: any but its empty result (the answer) and a
    /// Boolean made again exactly and checked (<c>boolean.other-way-round</c>, <c>boolean.crossings-apart</c>). One made
    /// again with a fuzzy value (<c>boolean.fuzzy-value</c>) is in doubt: within that value Kerf joins what nearly meets, so
    /// an overlap thinner than it may come out a touch, and a gap as thin a touch too; Kerf names the value only in its
    /// words (up to a thousand times the shapes' tolerance), so Swarf can't tell how thin. An approximation kept past its
    /// tolerance, pieces a builder left out, and any warning Swarf doesn't know are in doubt too. Check fit's intersections
    /// and a node's questions alike. From Kerf 0.11 (its decision 3088) a Boolean made again to close its faces' gaps
    /// (<c>boolean.made-again-closed</c>) says whether the result is exact (<c>exact</c> 1: made from the inputs as given, or
    /// with their spheres turned where <c>boolean.retried-with-spheres-turned</c> says so, valid, checked, with no gap at all):
    /// it, and the turned spheres it vouches for, are no doubt where every such warning says 1, as Kerf advises; one that says
    /// 0, or says nothing, is.
    /// </summary>
    public static bool Doubts(System.Collections.Generic.IEnumerable<Kerf.Diagnostic> warnings)
    {
        var all = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(warnings, d => d.Severity == Kerf.Severity.Warning));
        var closed = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(all, d => d.Code.Value == MadeAgainClosed));
        var exact = closed.Count > 0 && System.Linq.Enumerable.All(closed, d => d.TryGetValue("exact", out var e) && e == 1);
        return System.Linq.Enumerable.Any(all, d => d.Code.Value != EmptyResult && System.Array.IndexOf(MadeAgainExactly, d.Code.Value) < 0 &&
                                                    !(exact && (d.Code.Value == MadeAgainClosed || d.Code.Value == SpheresTurned)));
    }

    // Kerf's codes for a Boolean made again to close its faces' gaps, and for one made again with its spheres turned
    // (Kerf 0.11, its decisions 3022 and 3088).
    private const string MadeAgainClosed = "boolean.made-again-closed";
    private const string SpheresTurned = "boolean.retried-with-spheres-turned";

    /// <summary>Kerf's distance from a shape to a point as <see cref="Apart"/>, as <see cref="Measured(Kerf.Topology.Shape, Kerf.Topology.Shape)"/>.</summary>
    public static Apart Measured(Kerf.Topology.Shape a, Kerf.Geometry.Point3D point) => Measured(a, Kerf.Construction.ShapeFactory.VertexAt(point));

    /// <summary>Whether a shape comes within <paramref name="within"/> of a point, as <see cref="Within(Kerf.Topology.Shape, Kerf.Topology.Shape, double, string)"/>.</summary>
    public static bool Within(Kerf.Topology.Shape a, Kerf.Geometry.Point3D point, double within, string what) => Within(a, Kerf.Construction.ShapeFactory.VertexAt(point), within, what);

    /// <summary>
    /// A small distance as Swarf says it: three significant figures, at least four places, never nought for one that isn't,
    /// rounded to the nearest. Only for a figure with no safe side, such as a distance Kerf found between two real points.
    /// A bound has a safe side and is never said with this: an allowance, or anything said as "at most" or "within", goes
    /// through <see cref="AtMost"/>; a least, or anything said as "at least" or "as little as", through <see cref="AtLeast"/>.
    /// </summary>
    public static string Fine(double mm) =>
        mm == 0 ? /*<*/Values.InWords.Figure(0, /*>*/"0"/*<*/)/*>*/ : /*<*/Values.InWords.Figure(mm, /*>*/System.Math.Round(mm, System.Math.Clamp(System.Math.Max(4, 2 - (int)System.Math.Floor(System.Math.Log10(System.Math.Abs(mm)))), 0, 15))
                               .ToString("0.###############", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 4)/*>*/;

    /// <summary>A bound said as a most ("at most", "within", an allowance), at the places <see cref="Fine"/> gives it but
    /// rounded up, so it is never said under what it bounds: 0.0998427 is "0.0999", and an allowance of 1.00004e-7 is
    /// "0.000000101", never "0.0000001".</summary>
    public static string AtMost(double mm) => Directed(mm, up: true);

    /// <summary>A bound said as a least ("at least", "as little as"), at the places <see cref="Fine"/> gives it but rounded
    /// down, so it is never said over what Kerf proved: 0.0496 is "0.0496", 0.04938 "0.0493", 0.049251 "0.0492".</summary>
    public static string AtLeast(double mm) => Directed(mm, up: false);

    private static string Directed(double mm, bool up)
    {
        if (mm == 0 || !double.IsFinite(mm))
        {
            return Fine(mm);
        }

        // Fine's places: four, or more for a figure under a hundredth, so the two say a figure alike but for its last place.
        var places = System.Math.Clamp(System.Math.Max(4, 2 - (int)System.Math.Floor(System.Math.Log10(System.Math.Abs(mm)))), 0, 15);
        return /*<*/Values.InWords.Figure(mm, /*>*/Rounded(mm, places, up).ToString("0.###############", System.Globalization.CultureInfo.InvariantCulture)/*<*/, places, up)/*>*/;
    }

    /// <summary>
    /// A figure at <paramref name="places"/> places, rounded up or cut down, so a bound said is never on the wrong side of
    /// what it bounds. A figure on the places but for four units in the last place of the double it is scaled to is said as
    /// it is: 3.6 × 0.001 is 0.0036000000000000003 in doubles, and nothing finer than that can be told apart. Anything
    /// further off goes to the next place up or down, however near: 99.9999999 cut down is 99.9999, never 100.
    /// </summary>
    public static double Rounded(double value, int places, bool up)
    {
        var scale = System.Math.Pow(10, places);
        var scaled = value * scale;
        var whole = System.Math.Round(scaled);
        var size = System.Math.Abs(scaled);
        if (System.Math.Abs(scaled - whole) <= 4 * (System.Math.BitIncrement(size) - size))
        {
            return whole / scale;
        }

        var said = (up ? System.Math.Ceiling(scaled) : System.Math.Floor(scaled)) / scale;
        // Where the division lands a hair on the wrong side, one place further, so the direction always holds.
        return up ? (said < value ? said + 1 / scale : said) : (said > value ? said - 1 / scale : said);
    }

    /// <summary>The error of an operation whose solid has no volume.</summary>
    public const string NoVolume = "swarf.no-volume";

    /// <summary>What to try where a revolve makes a solid of no volume.</summary>
    public const string TurnedFlat = "A sketch turned about an axis square to its plane only turns within that plane, as a circle on XY does about Z. " +
        "Choose the axis to turn round in the inspector: the sketch's vertical or horizontal, or another in the sketch's plane, " +
        "with the sketch to one side of it; or draw the sketch on a plane that holds the axis (XZ or YZ, for Z).";

    /// <summary>What a revolve of <paramref name="sketch"/> about <paramref name="axis"/> made, refused where the axis is square to
    /// the sketch, within the hair the Revolve node allows (Planes.SquareTo: turned a hair off square, Kerf gives a film a
    /// few millionths of a millimetre thick), or where it has no volume. Booleans.IsEmpty isn't asked for that: a program
    /// without a Boolean isn't given that class.</summary>
    public static Part Revolved(Sketch sketch, Axis3D axis, Part part)
    {
        var a = axis.Direction;
        var flat = sketch.Faces().All(f => f.NormalAt() is var n && System.Math.Abs(System.Math.Abs(n.X * a.X + n.Y * a.Y + n.Z * a.Z) - 1) < 1e-9);
        return flat || part.Solids().Count == 0 || System.Math.Abs(part.Volume) <= 1e-9 ? throw new Refused(NoVolume, "Revolve made a solid with no volume.", TurnedFlat) : part;
    }
    // </exported>
}
