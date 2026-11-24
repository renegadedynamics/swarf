// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), where the program uses it: so a number that reaches an operation as the program runs is
// checked by the node's own rule, and a step Kerf refuses with no code of its own is refused as the node refuses it. It
// uses only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Modeling;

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
            ? $"{name} must be {(exclusive ? "more than" : "at least")} {Figure(min)}; it is {Figure(number)}{unit}."
            : most is { } max && number > max ? $"{name} must be at most {Figure(max)}; it is {Figure(number)}{unit}."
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
                if (!corners.Contains(Key(at)) && Distance(() => shape.Shape.DistanceTo(at)) > 1e-5)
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
        var joined = shape.Add(list).Value;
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
    /// in words, a step known to stand two copies apart, and, for a ring all the way round, how many there are, as its
    /// last copy is the first's neighbour too.
    /// </summary>
    public sealed class Spread
    {
        private readonly System.Func<Part, double, Part> _move;
        private readonly System.Func<Part, double> _apart;

        private Spread(System.Func<Part, double, Part> move, double step, string unit, string way, System.Func<Part, double> apart, int round)
        {
            (_move, _apart) = (move, apart);
            (Step, Unit, Way, Round) = (step, unit, way, round);
        }

        /// <summary>The step from one copy to the next, as given: negative runs the other way.</summary>
        public double Step { get; }

        /// <summary>The step's unit as a figure is followed by it: " mm", "°".</summary>
        public string Unit { get; }

        /// <summary>Which way the step goes, in words: "along the Direction", "round the axis".</summary>
        public string Way { get; }

        /// <summary>For a ring all the way round, how many copies; else 0.</summary>
        public int Round { get; }

        /// <summary>A row's copies, <paramref name="step"/> millimetres apart along <paramref name="direction"/>. Two copies
        /// stand apart once the step is the solid's length along the direction: it lies between two planes square to it.</summary>
        public static Spread Line(Axis direction, double step)
        {
            var d = direction.Direction;
            var (x, y, z) = (d.X, d.Y, d.Z);
            var length = System.Math.Sqrt(x * x + y * y + z * z);
            (x, y, z) = (x / length, y / length, z / length);
            return new Spread((p, s) => new Location(new Kerf.Geometry.Vector3D(x * s, y * s, z * s)) * p, step, " mm", "along the Direction", p =>
            {
                var b = p.Bounds();
                var along = (from cx in new[] { b.Min.X, b.Max.X } from cy in new[] { b.Min.Y, b.Max.Y } from cz in new[] { b.Min.Z, b.Max.Z }
                             select cx * x + cy * y + cz * z).ToList();
                return along.Max() - along.Min();
            }, 0);
        }

        /// <summary>A ring's copies, <paramref name="step"/> degrees apart about <paramref name="axis"/>; <paramref name="whole"/>
        /// where they go all the way round, <paramref name="count"/> of them. Two copies stand apart once the step is the
        /// angle the solid's box spans seen down the axis, where that is less than half a turn (the box clear of the axis).</summary>
        public static Spread Ring(Axis axis, double step, int count, bool whole) =>
            new((p, s) => p.Rotate(axis, s), step, "°", "round the axis", p => Wedge(p, axis), whole ? count : 0);

        // The angle a solid's box spans about an axis, seen down it: its corners' angles about the axis, from the box's
        // middle's. A box whose corners span half a turn or more holds the axis, or nearly: half a turn is then the bound.
        private static double Wedge(Part p, Axis axis)
        {
            var (o, d) = (axis.Position, axis.Direction);
            var (ax, ay, az) = (d.X, d.Y, d.Z);
            var b = p.Bounds();
            (double X, double Y, double Z) Across(double x, double y, double z)
            {
                var (vx, vy, vz) = (x - o.X, y - o.Y, z - o.Z);
                var t = vx * ax + vy * ay + vz * az;
                return (vx - t * ax, vy - t * ay, vz - t * az);
            }

            var m = Across((b.Min.X + b.Max.X) / 2, (b.Min.Y + b.Max.Y) / 2, (b.Min.Z + b.Max.Z) / 2);
            var r = System.Math.Sqrt(m.X * m.X + m.Y * m.Y + m.Z * m.Z);
            if (r < 1e-9)
            {
                return 180;
            }

            // A frame square to the axis: u towards the box's middle, w a quarter turn on from it.
            var (ux, uy, uz) = (m.X / r, m.Y / r, m.Z / r);
            var (wx, wy, wz) = (ay * uz - az * uy, az * ux - ax * uz, ax * uy - ay * ux);
            var angles = (from cx in new[] { b.Min.X, b.Max.X } from cy in new[] { b.Min.Y, b.Max.Y } from cz in new[] { b.Min.Z, b.Max.Z }
                          let v = Across(cx, cy, cz)
                          select System.Math.Atan2(v.X * wx + v.Y * wy + v.Z * wz, v.X * ux + v.Y * uy + v.Z * uz) * 180 / System.Math.PI).ToList();
            var span = angles.Max() - angles.Min();
            return System.Math.Min(span, 180);
        }

        // Whether the solid and its copy moved by a step share more than a hair of it: a Boolean that fails proves nothing,
        // so is taken as overlapping, which keeps the step found below one that truly stands them apart.
        private bool Overlaps(Part shape, double step) =>
            !shape.Common(_move(shape, step).Shape).TryGetValue(out var shared) || shared.Volume > 1e-9 * System.Math.Max(1, shape.Volume);

        /// <summary>
        /// The least step that stands two neighbouring copies apart, or null where none up to the bound does (a ring's solid
        /// across its axis). Found between the step given, where they overlap, and the bound, where they don't: the bound
        /// itself where they still overlap a thousandth short of it (a box's, a cylinder's: one Boolean), else by halving to
        /// a thousandth, rounded up. Exact for a convex solid, whose copies overlap for every step short of it; for any other,
        /// a step that stands them apart, no more than the bound.
        /// </summary>
        public double? Clear(Part shape)
        {
            const double fine = 1e-3;
            var (lo, hi) = (System.Math.Abs(Step), _apart(shape));
            if (!(hi > lo) || Overlaps(shape, hi))
            {
                return null;
            }

            if (Overlaps(shape, System.Math.Max(lo, hi - fine)))
            {
                return hi;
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

    /// <summary>Copies that overlap each other, in words, with the least step that stands them apart where the spread is
    /// known and one does (<see cref="Spread.Clear"/>).</summary>
    public sealed record Overlapping(string Said, double? Clear);

    /// <summary>
    /// Copies that overlap each other, in any pattern; null where none do. The joined copies' volume says whether any do;
    /// only then are the solids of every copy swept by their boxes along X, so only those whose boxes meet are Booleaned,
    /// never every pair; each pair named as the maker counts the copies, the solid itself the first. Two solids of the one
    /// copy that overlap (a list given as the shape) are the shape's own, not the pattern's, and say nothing; where the
    /// volume says copies overlap and no pair can be found, that is still said. Where the <paramref name="spread"/> is
    /// known (a row, a ring), how far each pair overlaps is said, along the way the copies go: the least step that stands
    /// them apart less how far apart the pair is; a pair overlapping by no more than a hair, touching, isn't said, as it
    /// isn't an overlap.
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
                         .Select(x => (x.N, x.S, B: x.S.Bounds())).OrderBy(x => x.B.Min.X).ThenBy(x => x.N).ToList();
        var crossing = new System.Collections.Generic.SortedSet<(int, int)>();
        var own = false;
        for (var a = 0; a < items.Count; a++)
        {
            for (var b = a + 1; b < items.Count && items[b].B.Min.X <= items[a].B.Max.X - hair; b++)
            {
                var (p, q) = (items[a], items[b]);
                if (!Across(p.B.Min.Y, p.B.Max.Y, q.B.Min.Y, q.B.Max.Y) || !Across(p.B.Min.Z, p.B.Max.Z, q.B.Min.Z, q.B.Max.Z) ||
                    !new Part(p.S).Common(q.S).TryGetValue(out var shared) || shared.Volume <= 1e-6 * System.Math.Min(p.S.Volume, q.S.Volume))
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

        if (crossing.Count == 0)
        {
            return own ? null : new Overlapping("Some of the pattern's copies overlap each other, so they are joined where they meet.", null);
        }

        static string Named(System.Collections.Generic.IReadOnlyCollection<(int, int)> pairs) =>
            string.Join(", ", pairs.Take(3).Select(p => $"{p.Item1} and {p.Item2}")) +
            (pairs.Count > 3 ? $", and {pairs.Count - 3} more {(pairs.Count == 4 ? "pair" : "pairs")}" : "");
        const string counting = " (counting the solid itself as number 1), so they are joined where they meet.";
        if (spread is null)
        {
            return new Overlapping($"The pattern's copies overlap each other: numbers {Named(crossing)}{counting}", null);
        }

        // How far each pair overlaps, by how many steps apart it is (round a ring all the way round, the shorter way).
        var clear = spread.Clear(shape);
        var step = System.Math.Abs(spread.Step);
        int Apart((int, int) p) => spread.Round > 0 ? System.Math.Min(p.Item2 - p.Item1, spread.Round - (p.Item2 - p.Item1)) : p.Item2 - p.Item1;
        double? Depth((int, int) p) => clear is { } c ? c - Apart(p) * step : null;
        var said = crossing.Where(p => Depth(p) is not { } d || System.Math.Abs(d) > hair).ToList();
        if (said.Count == 0)
        {
            return null;
        }

        var groups = said.GroupBy(p => Depth(p) is { } d && d > hair ? System.Math.Round(d, 4) : (double?)null).OrderByDescending(g => g.Key ?? double.MaxValue).ToList();
        var parts = groups.Select(g => $"numbers {Named([.. g])}" + (g.Key is { } d ? $" by {Figure(d)}{spread.Unit}" : ""));
        var way = groups.Any(g => g.Key is not null) ? $" {spread.Way}" : "";
        return new Overlapping($"The pattern's copies overlap each other: {string.Join("; ", parts)}{way}{counting}", clear);
    }

    /// <summary>The Draft's refusal of no angle.</summary>
    public const string NoAngle = "The angle can't be zero: nothing would be drafted.";

    /// <summary>Faces drafted, as the Draft node drafts them: no angle refused in the node's words. Faces Kerf can't draft
    /// (a sphere's, a spline's) are Kerf's failure, <c>modeling.draft-failed</c>, as in the graph.</summary>
    public static Part Draft(Part solid, ShapeList<Kerf.Topology.Face> faces, Plane plane, double angle)
    {
        if (angle == 0)
        {
            throw new Refused("swarf.zero-angle", NoAngle);
        }

        return Kerf.Modeling.Operations.Draft(solid, faces, plane, angle).Value;
    }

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
        catch (ModelingException e) when (e.Error.Code == ModelingDiagnostics.ClassificationUnknown)
        {
            throw new Refused(Undecided,
                $"Kerf couldn't tell whether the point ({Figure(point.X)}, {Figure(point.Y)}, {Figure(point.Z)}) is inside the shape: it lies too near a curved face to be sure, so it isn't taken as outside.",
                "Move the feature a little (0.01 mm will do), so it doesn't graze the curved face; or check the solid is valid.")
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
        catch (ModelingException e) when (e.Error.Code == Kerf.Measurement.MeasureOperations.ClassificationUnknown || e.Error.Code == ModelingDiagnostics.ClassificationUnknown)
        {
            throw new Refused(Undecided,
                "Kerf couldn't measure how far apart two shapes are and be sure it is right: it couldn't tell whether a point lies inside one, as it is too near a curved face.",
                "Move the feature a little (0.01 mm will do), so it doesn't graze the curved face; or check the solid is valid.")
            {
                Detail = e.Error.Message,
            };
        }
    }
    // </exported>
}
