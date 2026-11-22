using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of Pattern along a path as one piece of code, which the node runs and the C# export writes into the class
/// it exports (C9: it runs without Swarf), so the graph and the code can't disagree: what the node refuses, the code
/// throws, with the same code and words (<see cref="Refused"/>). Between the markers only Kerf, System and LINQ are
/// used, and every type is written as the exported file's usings find it.
/// <para>
/// Where the copies go: the solid itself is the first, where it is; each copy is moved by where the path has got to from
/// its start, measured along the path's true length. Turned with the path, it is turned too, as the path's own frame
/// turns from its start: a rotation-minimising frame (the one a sweep's profile keeps, so it doesn't spin about the
/// path), carried along by the double reflection method (Wang, Jüttler, Zheng and Liu, 2008), which is exact on a path in
/// one plane, whatever the sampling, and within a hair of exact on one that isn't.
/// </para>
/// </summary>
public static class AlongAPath
{
    // <exported>
    /// <summary>
    /// The pattern along a path as one solid, as the node makes it before any target: the copies joined to the solid,
    /// keeping what it would warn of where the exported code runs (<see cref="Warned"/>): a count of 1, copies that land
    /// on the solid (<see cref="Checks.Pattern"/>), copies that cross each other (<see cref="Overlap"/>) and a start that
    /// is a near tie (<see cref="Run.Doubt"/>).
    /// </summary>
    public static Part Copies(object given, Part shape, int count, string spacingIs, double spacing, bool turn, bool reverse)
    {
        var (run, places) = Pattern(given, shape, count, spacingIs, spacing, turn, reverse);
        var copies = places.Select(p => (Shape)(p * shape).Shape).ToList();
        var joined = Checks.Pattern(shape, copies);
        if (Overlap(shape, copies, joined) is { } said)
        {
            Warned.Add("swarf.copies-overlap", said);
        }

        if (run.Doubt is { } doubt)
        {
            Warned.Add("swarf.path-start-unclear", $"{doubt} {Settles(run.Closed)}");
        }

        return joined;
    }

    /// <summary>
    /// Copies that cross each other, in words; null where none do. The joined copies' volume says whether any do; only
    /// then are the solids of every copy swept by their boxes along X, so only those whose boxes meet are Booleaned, never
    /// every pair; each pair named as the maker counts the copies, the solid itself the first. Two solids of the one copy
    /// that overlap (a list given as the shape) are the shape's own, not the pattern's, and say nothing; where the volume
    /// says copies overlap and no pair can be found, that is still said.
    /// </summary>
    public static string? Overlap(Part shape, System.Collections.Generic.IReadOnlyList<Shape> copies, Part joined)
    {
        if (copies.Count == 0 || joined.Volume >= (copies.Count + 1) * shape.Volume * (1 - 1e-6))
        {
            return null;
        }

        const double hair = 1e-5;
        static bool Across(double a0, double a1, double b0, double b1) => System.Math.Min(a1, b1) - System.Math.Max(a0, b0) > hair;
        var items = shape.Solids().Select(s => (N: 0, S: (Shape)s)).Concat(copies.SelectMany((c, k) => c.Solids().Select(s => (N: k + 1, S: (Shape)s))))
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
            return own ? null : "Some of the pattern's copies overlap each other, so they are joined where they meet.";
        }

        var named = string.Join(", ", crossing.Take(3).Select(p => $"{p.Item1} and {p.Item2}")) + (crossing.Count > 3 ? $", and {crossing.Count - 3} more pairs" : "");
        return $"The pattern's copies overlap each other: numbers {named} (counting the solid itself as number 1), so they are joined where they meet.";
    }

    // How near two points must be to be one (a closed path's ends), in millimetres; and how far two tangents may turn at a
    // join and still be one way (radians): far below anything a maker draws, far above rounding.
    private const double Near = 1e-6, Smooth = 1e-4;

    // A figure as a maker reads it: up to four places, no trailing zeros, the invariant culture; never "-0".
    private static string F(double x)
    {
        var r = System.Math.Round(x, 4);
        return (r == 0 ? 0 : r).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string P(Point3D p) => $"({F(p.X)}, {F(p.Y)}, {F(p.Z)}) mm";

    /// <summary>
    /// A path as the copies run along it: the wire, the length along it where the run starts, which way it goes (+1 the
    /// wire's own way, −1 against it), whether it closes on itself, and, where the start was a near tie, the words that
    /// say so (<see cref="Doubt"/>).
    /// </summary>
    public sealed class Run(Wire path, double start, int way, bool closed, string? doubt = null)
    {
        public Wire Path { get; } = path;

        public double Start { get; } = start;

        public int Way { get; } = way;

        public bool Closed { get; } = closed;

        public double Length { get; } = path.Length;

        /// <summary>Where the start was about as near one place as another, so it may jump as the solid moves: what to say
        /// (and what settles it, <see cref="Settles"/>).</summary>
        public string? Doubt { get; } = doubt;

        /// <summary>The wire's own length at a distance along the run.</summary>
        public double At(double s)
        {
            if (Closed)
            {
                var u = (Start + Way * s) % Length;
                return u < 0 ? u + Length : u;
            }

            return Way > 0 ? s : Length - s;
        }

        /// <summary>The points and the ways of the run (of length one) at distances along it, read off the wire's own curve
        /// in one pass from its start, each from the last, never measured from the start again for every point.</summary>
        public (Point3D[] Points, Vector3D[] Ways) Sample(System.Collections.Generic.IReadOnlyList<double> distances)
        {
            var (points, ways) = OnWire(Path, [.. distances.Select(At)]);
            return (points, [.. ways.Select(w => w * Way)]);
        }

        /// <summary>The point a distance along the run.</summary>
        public Point3D PointAt(double s) => Sample([s]).Points[0];

        /// <summary>Which way the run goes a distance along it, of length one.</summary>
        public Vector3D WayAt(double s) => Sample([s]).Ways[0];
    }

    /// <summary>
    /// Points and ways (of length one, the wire's own way) at lengths along a wire, worked out in one pass along its curve:
    /// the lengths in order, each point's parameter found from the last one's, so a path of many points costs once for all
    /// of them. Where the curve doesn't start where the wire does (it runs the other way), each is measured on its own.
    /// </summary>
    private static (Point3D[] Points, Vector3D[] Ways) OnWire(Wire wire, double[] lengths)
    {
        var points = new Point3D[lengths.Length];
        var ways = new Vector3D[lengths.Length];
        var curve = wire.AsCurve();
        var first = curve.Range.Min;
        if (curve.Evaluate(first).DistanceTo(wire.StartPoint()) > 1e-6)
        {
            for (var k = 0; k < lengths.Length; k++)
            {
                points[k] = wire.PositionAt(lengths[k], PositionMode.Length);
                ways[k] = Unit(wire.TangentAt(lengths[k], PositionMode.Length));
            }

            return (points, ways);
        }

        var order = System.Linq.Enumerable.Range(0, lengths.Length).OrderBy(k => lengths[k]).ToArray();
        var (u, at) = (first, 0.0);
        var total = wire.Length;
        foreach (var k in order)
        {
            var target = System.Math.Clamp(lengths[k], 0, total);
            if (target > at)
            {
                u = System.Math.Min(curve.ParameterAtLength(target - at, u), curve.Range.Max);
                at = target;
            }

            points[k] = curve.Evaluate(u);
            ways[k] = Unit(curve.DerivativeN(u, 1));
        }

        return (points, ways);
    }

    /// <summary>
    /// The path a pattern follows, as one run: a sketch's open curves; or, of a sketch with none, the boundary of its one
    /// face, a closed path (a circle, a rounded rectangle); or curves (a helix); or edges picked on a solid, joined end to
    /// end. Anything that isn't one path, or branches, is refused, saying where. Where it starts (<see cref="Started"/>)
    /// depends on <paramref name="near"/>, the solid the copies are of; <paramref name="reverse"/> runs it the other way.
    /// </summary>
    public static Run PathOf(object given, IShape near, bool reverse = false)
    {
        System.Collections.Generic.List<IShape1D> curves;
        var picked = false;
        if (given is Sketch sketch)
        {
            var faces = sketch.Faces();
            var bounding = faces.SelectMany(f => f.Edges()).ToList();
            var loose = sketch.Edges().Where(e => !bounding.Any(b => b.IsSame(e))).ToList();
            if (loose.Count > 0)
            {
                curves = [.. loose.Cast<IShape1D>()];
            }
            else if (faces.Count == 1 && faces[0].InnerWires().Count == 0)
            {
                curves = [faces[0].OuterWire()];
            }
            else
            {
                throw new Refused("swarf.pattern-path", faces.Count == 0
                        ? "The path's sketch has nothing in it to follow."
                        : $"The path's sketch has {(faces.Count == 1 ? "a shape with a hole in it" : $"{faces.Count} shapes")} and no open curves, so it isn't one path.",
                    "Draw the path as lines, arcs and splines (open, or closed into one loop with nothing inside it), in a sketch of its own or beside a profile.");
            }
        }
        else if (given is System.Collections.Generic.IEnumerable<Edge> edges)
        {
            // Edges picked on a solid: Kerf's edges, which a list of curves is not.
            curves = [.. edges.Cast<IShape1D>()];
            picked = true;
        }
        else if (given is System.Collections.Generic.IEnumerable<IShape1D> shapes)
        {
            curves = [.. shapes];
        }
        else
        {
            throw new Refused("swarf.pattern-path", "The path isn't a sketch, a curve or edges.", "Give a sketch's path, a helix, or edges picked on a solid.");
        }

        var what = picked ? "edges" : "curves";
        if (curves.Count == 0)
        {
            throw new Refused("swarf.pattern-path", "The path has nothing in it to follow.", "Give curves or edges that join end to end into one path.");
        }

        // Three or more ends meeting at one point is a branch: there is no one way on from there.
        var ends = curves.SelectMany(c => new[] { c.StartPoint(), c.EndPoint() }).ToList();
        foreach (var end in ends)
        {
            if (ends.Count(e => e.DistanceTo(end) < 1e-4) > 2)
            {
                throw new Refused("swarf.pattern-path", $"The path branches at {P(end)}: three or more of its {what} meet there, so it isn't one path.",
                    "Give curves or edges that join end to end, each meeting only the next, with no branches.");
            }
        }

        var wires = Wire.Combine(curves);
        if (wires.Count != 1)
        {
            throw new Refused("swarf.pattern-path", $"The path must join end to end into one; its {what} make {wires.Count} separate pieces.",
                "Give curves or edges that join end to end, with no gaps between them.");
        }

        return Started(wires[0], picked ? null : curves[0], near, reverse);
    }

    // How near two distances must be to be a tie, in millimetres: a start that would jump with a move of a micron.
    private const double Tie = 1e-3;

    // How near two distances must be for the start to be said to be in doubt, which reaches further than a tie: within a
    // hundredth of the path's length, so a move of the solid small beside the path can swing every copy round it, but
    // never once the farther is half as far again as the nearer, where the solid is plainly nearer one place (a solid on a
    // loop's edge, or by a corner); never less than a tie. On a 40 by 20 plate's loop, 120 round: a solid 0.5 mm off the
    // middle line is 9.5 mm from one side and 10.5 from the other, within 1.2, and is said.
    private static double Reach(double length, double nearer) => System.Math.Max(Tie, System.Math.Min(length / 100, nearer / 2));

    /// <summary>What settles a start in doubt (<see cref="Run.Doubt"/>), said with it: moving the solid so the place to
    /// start is plainly its nearest; Run the other way only turns the run, from the same start.</summary>
    public static string Settles(bool closed) => closed
        ? "Move the solid nearer the place where the copies should start, so that place is plainly its nearest; Run the other way " +
          "(under More options) turns which way round they go, not where they start."
        : "Move the solid nearer the end the copies should start from, so that end is plainly its nearest; Run the other way " +
          "(under More options) then starts them from the other end.";

    // Nearer first, by more than a tie; else the lower X, then Y, then Z, so the rule always gives one answer.
    private static int Nearer((double D, Point3D P) a, (double D, Point3D P) b) =>
        System.Math.Abs(a.D - b.D) > Tie ? a.D.CompareTo(b.D)
        : a.P.X != b.P.X ? a.P.X.CompareTo(b.P.X)
        : a.P.Y != b.P.Y ? a.P.Y.CompareTo(b.P.Y)
        : a.P.Z.CompareTo(b.P.Z);

    /// <summary>
    /// Where a path's run starts and which way it goes, continuous in where the solid is, so moving it a hair moves the
    /// copies a hair, never round the path:
    /// <list type="bullet">
    /// <item>A <b>closed</b> path, a sketch's or picked edges alike, starts at its point nearest the solid copied (the middle
    /// of its box), so the first copy is the solid where it stands and each keeps the solid's own offset from the path (a
    /// pin on a plate's edge, patterned round the edge, stays on it); it runs anticlockwise seen from its normal's tip,
    /// the normal pointed by D10's rule (up, else +X, else +Y).</item>
    /// <item>An <b>open</b> sketch's path or a curve runs from where its first curve starts, as drawn or made; open
    /// picked edges, which have no drawn way, from their end nearest the solid.</item>
    /// </list>
    /// <paramref name="reverse"/> runs it the other way: a loop clockwise, an open path from its other end. Where the
    /// nearest place is a tie (the solid at a loop's middle, or as near both ends), the run says so (<see cref="Run.Doubt"/>).
    /// </summary>
    public static Run Started(Wire wire, IShape1D? drawn, IShape near, bool reverse)
    {
        var box = near.AsShape().Bounds();
        var c = new Point3D((box.Min.X + box.Max.X) / 2, (box.Min.Y + box.Max.Y) / 2, (box.Min.Z + box.Max.Z) / 2);
        var length = wire.Length;
        var flip = reverse ? -1 : 1;
        var closed = wire.StartPoint().DistanceTo(wire.EndPoint()) < Near;
        if (!closed)
        {
            var (a, b) = (wire.StartPoint(), wire.EndPoint());
            if (drawn is not null)
            {
                // From where the first curve starts, whichever way Kerf joined the wire (or, where it starts mid-path, its other end).
                bool AnEnd(Point3D p) => p.DistanceTo(a) < 1e-4 || p.DistanceTo(b) < 1e-4;
                var from = AnEnd(drawn.StartPoint()) ? drawn.StartPoint() : drawn.EndPoint();
                var backwards = from.DistanceTo(b) < 1e-4 && from.DistanceTo(a) >= 1e-4;
                return new Run(wire, 0, (backwards ? -1 : 1) * flip, false);
            }

            var (da, db) = (a.DistanceTo(c), b.DistanceTo(c));
            var doubt = System.Math.Abs(da - db) <= Reach(length, System.Math.Min(da, db))
                ? $"The solid is about as near the path's two ends, {P(a)} ({F(da)} mm away) and {P(b)} ({F(db)} mm), so which end the copies start from may jump to the other as it moves."
                : null;
            return new Run(wire, 0, (Nearer((da, a), (db, b)) <= 0 ? 1 : -1) * flip, false, doubt);
        }

        // The loop's normal by Newell's sum over points along it in the wire's own order: which way it points says which
        // way round the wire runs; the run goes anticlockwise about that normal pointed as D10 points axes.
        const int n = 1024;
        var (ps, _) = OnWire(wire, [.. System.Linq.Enumerable.Range(0, n).Select(k => length * k / n)]);
        double nx = 0, ny = 0, nz = 0;
        for (var k = 0; k < n; k++)
        {
            var (p, q) = (ps[k], ps[(k + 1) % n]);
            nx += (p.Y - q.Y) * (p.Z + q.Z);
            ny += (p.Z - q.Z) * (p.X + q.X);
            nz += (p.X - q.X) * (p.Y + q.Y);
        }

        var tiny = 1e-9 * System.Math.Max(1, System.Math.Sqrt(nx * nx + ny * ny + nz * nz));
        var up = System.Math.Abs(nz) > tiny ? nz > 0 : System.Math.Abs(nx) > tiny ? nx > 0 : ny >= 0;

        // Its point nearest the solid: each dip of the distance along the samples refined, and the nearest of them; a
        // second dip as near is a tie, said.
        var d = ps.Select(p => p.DistanceTo(c)).ToArray();
        var dips = System.Linq.Enumerable.Range(0, n).Where(k => d[k] <= d[(k + n - 1) % n] && d[k] <= d[(k + 1) % n])
                         .OrderBy(k => d[k]).ThenBy(k => k).ToList();
        var nearest = dips[0];
        var best = Refined(wire, c, length, length * nearest / n, length / n);
        // Another dip, well round the loop from the nearest, about as near (Reach, and what the samples can tell): refined,
        // and said if it is.
        var reach = Reach(length, best.D);
        var other = dips.Skip(1).Where(k => Around(length * k / n, length * nearest / n, length) > 4 * length / n && d[k] <= d[nearest] + reach + length / n)
                        .Select(k => ((double At, double D, Point3D P)?)Refined(wire, c, length, length * k / n, length / n))
                        .FirstOrDefault(x => System.Math.Abs(x!.Value.D - best.D) <= reach);
        var said = other is { } o
            ? $"The solid is about as near two places on the path, {P(best.P)} ({F(best.D)} mm away) and {P(o.P)} ({F(o.D)} mm), so where the copies start may jump to the other as it moves."
            : null;
        return new Run(wire, best.At, (up ? 1 : -1) * flip, true, said);
    }

    // How far apart two lengths are round a loop, the short way.
    private static double Around(double a, double b, double length) => System.Math.Min(System.Math.Abs(a - b), length - System.Math.Abs(a - b));

    // The nearest point to c within a step either side of a length round a loop, by golden-section search.
    private static (double At, double D, Point3D P) Refined(Wire wire, Point3D c, double length, double at, double step)
    {
        double Wrap(double s) => ((s % length) + length) % length;
        double Distance(double s) => wire.PositionAt(Wrap(s), PositionMode.Length).DistanceTo(c);
        var (lo, hi) = (at - step, at + step);
        const double g = 0.6180339887498949;
        var (x1, x2) = (hi - g * (hi - lo), lo + g * (hi - lo));
        var (f1, f2) = (Distance(x1), Distance(x2));
        for (var k = 0; k < 40; k++)
        {
            if (f1 <= f2)
            {
                (hi, x2, f2) = (x2, x1, f1);
                x1 = hi - g * (hi - lo);
                f1 = Distance(x1);
            }
            else
            {
                (lo, x1, f1) = (x1, x2, f2);
                x2 = lo + g * (hi - lo);
                f2 = Distance(x2);
            }
        }

        var s = Wrap((lo + hi) / 2);
        var p = wire.PositionAt(s, PositionMode.Length);
        return (s, p.DistanceTo(c), p);
    }

    /// <summary>The path given, and where each copy after the solid itself goes along it (<see cref="Distances"/>,
    /// <see cref="Places"/>): the whole rule, one call, for the node and the exported code alike.</summary>
    public static (Run Path, System.Collections.Generic.IReadOnlyList<Location> Places) Pattern(object given, IShape near, int count, string spacingIs, double spacing,
                                                                                               bool turn, bool reverse = false)
    {
        var path = PathOf(given, near, reverse);
        return (path, Places(path, Distances(path, count, spacingIs, spacing), turn));
    }

    /// <summary>Where a path has a corner, the curves either side of a join running different ways; none on a smooth path.</summary>
    public static System.Collections.Generic.IReadOnlyList<Point3D> Corners(Run run)
    {
        var edges = run.Path.OrderEdges();
        var corners = new System.Collections.Generic.List<Point3D>();
        var closed = run.Closed;
        for (var k = 0; k < edges.Count - (closed ? 0 : 1); k++)
        {
            var (a, b) = (edges[k], edges[(k + 1) % edges.Count]);
            if (edges.Count == 1 && !closed)
            {
                break;
            }

            // The point the two share, and each one's way along the path there, however each edge runs.
            var aEnd = a.EndPoint();
            var at = new[] { b.StartPoint(), b.EndPoint() }.Any(q => q.DistanceTo(aEnd) < 1e-4) ? aEnd : a.StartPoint();
            var ta = at.DistanceTo(aEnd) < 1e-4 ? a.TangentAt(1.0) : -a.TangentAt(0.0);
            var tb = b.StartPoint().DistanceTo(at) < 1e-4 ? b.TangentAt(0.0) : -b.TangentAt(1.0);
            var cos = (ta.X * tb.X + ta.Y * tb.Y + ta.Z * tb.Z) / (Length(ta) * Length(tb));
            if (System.Math.Acos(System.Math.Clamp(cos, -1, 1)) > Smooth)
            {
                corners.Add(at);
            }
        }

        return corners;
    }

    private static double Length(Vector3D v) => System.Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);

    /// <summary>
    /// How far along the path each copy is, the solid itself the first at 0: <paramref name="spacingIs"/> <c>whole</c>,
    /// the count spread from the start to the end (on a closed path evenly round, the last never on the first);
    /// <c>between</c>, the spacing apart, the count given; <c>fit</c>, the spacing apart, as many as the path holds, on a
    /// loop every gap, the last back to the first too, at least the spacing. A path too short for them, or a closed one
    /// they would come round onto their own start, is refused.
    /// </summary>
    public static double[] Distances(Run path, int count, string spacingIs, double spacing)
    {
        var length = path.Length;
        var closed = path.Closed;
        var shorter = "Give a smaller Count or Spacing, or choose As many as fit, or The whole path to spread them over it.";
        if (spacingIs == "whole")
        {
            var step = count <= 1 ? 0 : closed ? length / count : length / (count - 1);
            return [.. System.Linq.Enumerable.Range(0, count).Select(k => k * step)];
        }

        if (spacing <= 0)
        {
            throw new Refused("swarf.path-spacing", $"The Spacing along a path must be more than 0 mm; it is {F(spacing)} mm.", "Give how far apart the copies are, along the path.");
        }

        if (spacingIs == "fit")
        {
            // From the start, every spacing, while the path lasts: to its end on an open path; on a loop as many as leave
            // the gap from the last back to the first at least the spacing too (an exact fit, to a hair, gives that many).
            count = (int)System.Math.Floor(length / spacing + 1e-9) + (closed ? 0 : 1);
            if (count > 1000)
            {
                throw new Refused("swarf.path-spacing", $"{count} copies fit along the path {F(spacing)} mm apart; a pattern makes at most 1000.", "Give a bigger Spacing.");
            }

            return [.. System.Linq.Enumerable.Range(0, System.Math.Max(count, 1)).Select(k => k * spacing)];
        }

        var needed = (count - 1) * spacing;
        if (closed && needed >= length - Near)
        {
            throw new Refused("swarf.path-wraps",
                $"{count} copies {F(spacing)} mm apart need {F(needed)} mm of path from the first to the last, and the path is a loop {F(length)} mm round, so the last " +
                (System.Math.Abs(needed - length) <= Near ? "lands on the first." : "comes round past the first."),
                "Give a smaller Count or Spacing, or choose As many as fit, or The whole path to spread them evenly round it.");
        }

        if (!closed && needed > length + Near)
        {
            throw new Refused("swarf.path-too-short",
                $"{count} copies {F(spacing)} mm apart need {F(needed)} mm of path from the first to the last, and the path is {F(length)} mm long.", shorter);
        }

        return [.. System.Linq.Enumerable.Range(0, count).Select(k => k * spacing)];
    }

    /// <summary>
    /// Where each copy goes, after the solid itself: moved by where the path has got to from its start; and, turned
    /// (<paramref name="turn"/>), turned as the path's rotation-minimising frame turns, about its place on the path. A
    /// path with a corner has no one way it runs there, so turning with it is refused, naming the corner. Every point is
    /// read off the path in one pass, and the frame carried along once, each copy's read off as it is passed.
    /// </summary>
    public static System.Collections.Generic.IReadOnlyList<Location> Places(Run path, double[] distances, bool turn)
    {
        if (!turn)
        {
            var (points, _) = path.Sample([0, .. distances.Skip(1)]);
            var start = points[0];
            return [.. points.Skip(1).Select(p => new Location(new Vector3D(p.X - start.X, p.Y - start.Y, p.Z - start.Z)))];
        }

        if (Corners(path) is { Count: > 0 } corners)
        {
            throw new Refused("swarf.path-corner",
                $"The path has {(corners.Count == 1 ? "a corner" : $"{corners.Count} corners")}, at {P(corners[0])}{(corners.Count > 1 ? " and more" : "")}, where it runs no one way, so the copies can't turn with it there.",
                "Round the path's corners (Round corners on its sketch, or a fillet), or switch off Turn with the path to keep each copy as the solid is.");
        }

        // The frame carried along, from the start to the last copy, through samples close enough that a path at a slant
        // stays within a hair (a path in one plane is exact whatever the sampling), and through each copy's own place.
        var last = distances.Length == 0 ? 0 : distances.Max();
        const int samples = 512;
        var at = System.Linq.Enumerable.Range(0, samples + 1).Select(k => last * k / samples).Concat(distances).Distinct().Order().ToList();
        var (x, t) = path.Sample(at);
        // Any way square to the first tangent will do: a rotation-minimising frame turned about the tangent at the start
        // is the same frame turned so at every point, so the turn from the start to a copy is the same.
        var r = new Vector3D[at.Count];
        r[0] = Unit(Square(t[0]));
        for (var k = 0; k + 1 < at.Count; k++)
        {
            r[k + 1] = Reflected(x[k], x[k + 1], t[k], t[k + 1], r[k]);
        }

        var index = new System.Collections.Generic.Dictionary<double, int>();
        for (var k = 0; k < at.Count; k++)
        {
            index[at[k]] = k;
        }

        var first = new Location(new Plane(x[0], r[0], t[0])).Inverse();
        return [.. distances.Skip(1).Select(s =>
        {
            var k = index[s];
            return new Location(new Plane(x[k], r[k], t[k])) * first;
        })];
    }

    // The next frame's way across, by double reflection: reflect in the plane square to the chord, then in the plane
    // square to the difference of the tangents so reflected, so the frame turns no more than the tangent makes it.
    private static Vector3D Reflected(Point3D x0, Point3D x1, Vector3D t0, Vector3D t1, Vector3D r0)
    {
        var v1 = new Vector3D(x1.X - x0.X, x1.Y - x0.Y, x1.Z - x0.Z);
        var c1 = Dot(v1, v1);
        if (c1 < 1e-24)
        {
            return r0;
        }

        var rL = r0 - v1 * (2 / c1 * Dot(v1, r0));
        var tL = t0 - v1 * (2 / c1 * Dot(v1, t0));
        var v2 = t1 - tL;
        var c2 = Dot(v2, v2);
        var r1 = c2 < 1e-24 ? rL : rL - v2 * (2 / c2 * Dot(v2, rL));
        // Kept square to the tangent and of unit length, against rounding over many steps.
        return Unit(r1 - t1 * Dot(r1, t1));
    }

    private static double Dot(Vector3D a, Vector3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static Vector3D Unit(Vector3D v) => v * (1 / Length(v));

    // A way square to a direction: across it from whichever of Z and X is less along it.
    private static Vector3D Square(Vector3D d)
    {
        var other = System.Math.Abs(d.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
        return new Vector3D(d.Y * other.Z - d.Z * other.Y, d.Z * other.X - d.X * other.Z, d.X * other.Y - d.Y * other.X);
    }
    // </exported>
}
