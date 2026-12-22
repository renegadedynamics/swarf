// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever it makes a line given a width, so the exported program gives and refuses as the node
// does.
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The outline of everything a set of simple flat pieces covers, worked out from the pieces themselves: Line to shape's joining.
/// Between the markers only Kerf, System and LINQ are used, and every type is written as the exported file's usings find it.
/// <para>
/// Not by Kerf's Booleans, nor its trace: a band's pieces lie edge against edge and all but tangent to one another by their nature,
/// which is where a Boolean of faces is weakest, and which of several doubtful joins is right can't be told from their warnings.
/// A side of a piece is part of the outline where no other piece covers it, and that is a question of where lines, arcs and a
/// spline's sides cross, answered to rounding. Kerf is given the finished outline, and must measure its area as it is here.
/// </para>
/// </summary>
public static class Covering
{
    // <exported>
    /// <summary>
    /// A side of a piece, with the piece on its left as it goes from 0 to 1: a line; an arc about <see cref="Middle"/>, anticlockwise
    /// where <see cref="Sweep"/> is positive; or, of a spline, all that is <see cref="Off"/> to the left of it from one parameter to
    /// another, backwards where the second is the smaller.
    /// </summary>
    public sealed record Side
    {
        public Point3D Start { get; init; }

        public Point3D End { get; init; }

        public Point3D Middle { get; init; }

        public double Radius { get; init; }

        public double From { get; init; }

        public double Sweep { get; init; }

        public Strip? Of { get; init; }

        public double Off { get; init; }

        public double Low { get; init; }

        public double High { get; init; }

        public double Length { get; init; }

        public bool Straight => Radius == 0 && Of is null;

        public Point3D At(double t) => t == 0 ? Start : t == 1 ? End
            : Of is { } strip ? strip.Beside(Low + (t * (High - Low)), Off)
            : Radius > 0 ? Round(Middle, Radius, From + (t * Sweep))
            : new Point3D(Start.X + (t * (End.X - Start.X)), Start.Y + (t * (End.Y - Start.Y)), 0);

        /// <summary>How far to the left of the whole line, circle or strip's side a point is: a piece is where that is so of all its sides.</summary>
        public double Left(Point3D p) =>
            Of is { } strip ? (strip.Across(p) - Off) * (High > Low ? 1 : -1)
            : Radius > 0 ? (Radius - Far(p, Middle)) * System.Math.Sign(Sweep)
            : (((End.X - Start.X) * (p.Y - Start.Y)) - ((End.Y - Start.Y) * (p.X - Start.X))) / Length;

        /// <summary>The place on the whole line, circle or spline's side that is nearest a point: from 0 to 1 where that is on this part of it.</summary>
        public double Nearest(Point3D p)
        {
            if (Of is { } strip)
            {
                return (strip.Nearest(p) - Low) / (High - Low);
            }

            if (Straight)
            {
                return (((p.X - Start.X) * (End.X - Start.X)) + ((p.Y - Start.Y) * (End.Y - Start.Y))) / (Length * Length);
            }

            // Of the turns about the middle that come to the point, the one nearest the arc's own.
            var turn = (System.Math.Atan2(p.Y - Middle.Y, p.X - Middle.X) - From) / Sweep;
            var whole = Turn / System.Math.Abs(Sweep);
            turn -= System.Math.Floor(turn / whole) * whole;
            return turn > (1 + whole) / 2 ? turn - whole : turn;
        }

        /// <summary>The same side, from one place along it to another.</summary>
        public Side Part(double a, double b) => (a, b) == (0, 1) ? this : this with
        {
            Start = At(a), End = At(b), From = From + (a * Sweep), Sweep = (b - a) * Sweep, Low = Low + (a * (High - Low)), High = Low + (b * (High - Low)), Length = Length * (b - a),
        };
    }

    /// <summary>
    /// A stretch of a spline that turns by little more than a radian and bends nowhere as tightly as the half width of its band, so
    /// that every point of the band is square across from one point of it alone.
    /// </summary>
    public sealed class Strip
    {
        private const int Steps = 24;
        private readonly Curve3D _curve;
        private readonly double[] _at;
        private readonly Point3D[] _points;

        public Strip(Curve3D curve, double low, double high)
        {
            (_curve, Low, High) = (curve, low, high);
            _at = [.. Enumerable.Range(0, Steps + 1).Select(i => i == Steps ? high : low + ((high - low) * i / Steps))];
            _points = [.. _at.Select(u => curve.Evaluate(u))];
        }

        public Curve3D Curve => _curve;

        public double Low { get; }

        public double High { get; }

        public Point3D Beside(double u, double off)
        {
            var (p, way) = (_curve.Evaluate(u), Way(_curve, u));
            return new Point3D(p.X - (off * way.Y), p.Y + (off * way.X), 0);
        }

        /// <summary>How far a point is to the left of the spline, from the nearest place on it; past an end, of the line it leaves by.</summary>
        public double Across(Point3D p)
        {
            var u = Nearest(p);
            var (at, way) = (_curve.Evaluate(u), Way(_curve, u));
            return (way.X * (p.Y - at.Y)) - (way.Y * (p.X - at.X));
        }

        /// <summary>The place on the spline a point is square across from, or the end it is past.</summary>
        public double Nearest(Point3D p)
        {
            var near = 0;
            for (var (i, least) = (0, double.MaxValue); i <= Steps; i++)
            {
                if (Far(_points[i], p) is var far && far < least)
                {
                    (near, least) = (i, far);
                }
            }

            // How far past square across the curve at u the point is: none, at the nearest place.
            double Past(double u)
            {
                var (c, d) = (_curve.Evaluate(u), _curve.Derivative(u, 1));
                return ((p.X - c.X) * d.X) + ((p.Y - c.Y) * d.Y);
            }

            var (low, high) = (_at[System.Math.Max(0, near - 1)], _at[System.Math.Min(Steps, near + 1)]);
            var (a, b) = (Past(low), Past(high));
            return a <= 0 ? low : b >= 0 ? high : Crossing(Past, low, high, a, b);
        }
    }

    public static Side Line(Point3D from, Point3D to) => new() { Start = Flat(from), End = Flat(to), Length = Far(from, to) };

    public static Side Arc(Point3D middle, double radius, double from, double sweep) => new()
    {
        Start = Round(middle, radius, from), End = Round(middle, radius, from + sweep), Middle = Flat(middle), Radius = radius, From = from, Sweep = sweep, Length = radius * System.Math.Abs(sweep),
    };

    public static Side Beside(Strip strip, double off, bool back)
    {
        var (low, high) = back ? (strip.High, strip.Low) : (strip.Low, strip.High);
        var side = new Side { Of = strip, Off = off, Low = low, High = high, Start = strip.Beside(low, off), End = strip.Beside(high, off) };
        return side with { Length = Enumerable.Range(0, 32).Sum(i => Far(side.At(i / 32.0), side.At((i + 1) / 32.0))) };
    }

    /// <summary>Whether a point is in a piece, or no further outside it than <paramref name="slack"/>.</summary>
    public static bool Covers(System.Collections.Generic.IReadOnlyList<Side> piece, Point3D p, double slack) => piece.All(s => s.Left(p) >= -slack);

    /// <summary>
    /// All that some pieces cover, as faces on XY, or null where no outline that closes could be made of their sides. Each piece is
    /// what is to the left of every one of its sides. How near two sides must be to be one is tried a few ways, as rounding, or a
    /// drawing whose ends don't quite meet, may leave two a hair apart that are meant to be the same.
    /// </summary>
    public static Sketch? Of(System.Collections.Generic.List<System.Collections.Generic.List<Side>> pieces, out Point3D? touching)
    {
        // Doubles hold about 16 figures: at 10 m from the origin, a hundred-millionth of a millimetre is still a thousand of the last.
        var reach = pieces.Max(piece => piece.Max(s => System.Math.Max(System.Math.Abs(s.Start.X), System.Math.Abs(s.Start.Y))));
        touching = null;
        foreach (var same in new[] { 1e-8, 1e-9, 1e-7, 1e-6 }.Select(s => System.Math.Max(s, reach * 1e-13)))
        {
            try
            {
                var hair = System.Math.Max(2e-7, 10 * same);
                var (outside, touches) = Parted(Outside(pieces, same), hair);
                touching ??= touches.Count > 0 ? touches[0] : null;
                if (Loops(outside, hair) is { } loops && Filled(loops) is { } made)
                {
                    return made;
                }
            }
            catch (KerfRefused)
            {
                // An outline Kerf can't make a face of, as where a slit narrows to less than Kerf tells points apart by: no more use than
                // one that doesn't close, and none at all is refused.
            }
        }

        return null;
    }

    // What of every piece's sides no other piece covers. Where sides of two pieces lie on one another the pieces are on opposite
    // sides of them, and neither is outside, or on the same one, and the first is kept.
    private static System.Collections.Generic.List<Side> Outside(System.Collections.Generic.List<System.Collections.Generic.List<Side>> pieces, double same)
    {
        var boxes = pieces.Select(piece => Box(piece, same)).ToList();
        var left = new System.Collections.Generic.List<Side>();
        for (var i = 0; i < pieces.Count; i++)
        {
            foreach (var side in pieces[i])
            {
                var open = new System.Collections.Generic.List<(double From, double To)> { (0, 1) };
                var box = Box([side], same);
                for (var k = 0; k < pieces.Count && open.Count > 0; k++)
                {
                    if (k == i || box.X0 > boxes[k].X1 || box.X1 < boxes[k].X0 || box.Y0 > boxes[k].Y1 || box.Y1 < boxes[k].Y0)
                    {
                        continue;
                    }

                    var stops = pieces[k].SelectMany(wall => Crossings(side, wall, System.Math.Max(boxes[k].X1 - boxes[k].X0, boxes[k].Y1 - boxes[k].Y0))).Append(1).Order();
                    var from = 0.0;
                    foreach (var to in stops)
                    {
                        if ((to - from) * side.Length <= same)
                        {
                            continue;
                        }

                        if (Hidden(side, (from + to) / 2, pieces[k], same, k < i))
                        {
                            open = [.. open.SelectMany(o => new[] { (o.From, To: System.Math.Min(o.To, from)), (From: System.Math.Max(o.From, to), o.To) }).Where(o => o.Item2 > o.Item1)];
                        }

                        from = to;
                    }
                }

                left.AddRange(open.Select(o => side.Part(o.From, o.To)));
                if (left.Count > MostSides)
                {
                    throw TooManyCrossings();
                }
            }
        }

        return left;
    }

    // Whether a place on a side of one piece is in another, or on a side of it that leaves nothing outside there.
    private static bool Hidden(Side side, double t, System.Collections.Generic.List<Side> other, double same, bool first)
    {
        var p = side.At(t);
        var (on, least) = (-1, double.MaxValue);
        for (var i = 0; i < other.Count; i++)
        {
            var far = other[i].Left(p);
            if (far < -same)
            {
                return false;
            }

            if (far < least)
            {
                (on, least) = (i, far);
            }
        }

        if (least > same)
        {
            return true;
        }

        // On its side: is the other piece to the left as well? A little way to the left of this side, is it further into it?
        var (a, b) = (side.At(System.Math.Max(0, t - 1e-4)), side.At(System.Math.Min(1, t + 1e-4)));
        var (length, step) = (Far(a, b), System.Math.Min(side.Length, 1) * 1e-3);
        var within = other[on].Left(new Point3D(p.X - ((b.Y - a.Y) / length * step), p.Y + ((b.X - a.X) / length * step), 0)) > least;
        return !within || first;
    }

    // Where along a side it crosses the whole line, circle or strip's side another is part of. Where they only touch, nothing changes there.
    private static System.Collections.Generic.IEnumerable<double> Crossings(Side side, Side wall, double size)
    {
        if (side.Of is null && wall.Of is null)
        {
            if (side.Straight)
            {
                var (dx, dy) = (side.End.X - side.Start.X, side.End.Y - side.Start.Y);
                if (wall.Straight)
                {
                    var (a, b) = (wall.Left(side.Start), wall.Left(side.End));
                    return a * b < 0 ? [a / (a - b)] : [];
                }

                // Where the line is nearest the middle, and how far each way from there it meets the circle.
                var (mx, my) = (side.Start.X - wall.Middle.X, side.Start.Y - wall.Middle.Y);
                var nearest = -((mx * dx) + (my * dy)) / (side.Length * side.Length);
                var off = ((mx * dy) - (my * dx)) / side.Length;
                var reach = (wall.Radius - System.Math.Abs(off)) * (wall.Radius + System.Math.Abs(off));
                return reach <= 0 ? [] : new[] { nearest - (System.Math.Sqrt(reach) / side.Length), nearest + (System.Math.Sqrt(reach) / side.Length) }.Where(t => t is > 0 and < 1);
            }

            // An arc: where it is so far out along one direction from its middle, which it is at two angles, alike each side of it.
            double toward, along;
            if (wall.Straight)
            {
                // Left(middle + r · direction) = Left(middle) + r · (direction · the wall's left).
                toward = System.Math.Atan2(wall.End.X - wall.Start.X, wall.Start.Y - wall.End.Y);
                along = -wall.Left(side.Middle);
            }
            else
            {
                var apart = Far(side.Middle, wall.Middle);
                if (apart == 0)
                {
                    return [];
                }

                toward = System.Math.Atan2(wall.Middle.Y - side.Middle.Y, wall.Middle.X - side.Middle.X);
                along = ((apart * apart) + ((side.Radius - wall.Radius) * (side.Radius + wall.Radius))) / (2 * apart);
            }

            if (System.Math.Abs(along) >= side.Radius)
            {
                return [];
            }

            var each = System.Math.Atan2(System.Math.Sqrt((side.Radius - along) * (side.Radius + along)), along);
            return new[] { toward - each, toward + each }.Select(angle =>
            {
                var t = (angle - side.From) / side.Sweep;
                var turn = Turn / System.Math.Abs(side.Sweep);
                return t - (System.Math.Floor(t / turn) * turn);
            }).Where(t => t is > 0 and < 1);
        }

        // With a spline in it: by steps, small beside the other piece, and wherever it comes near without crossing, by looking closer.
        double Left(double t) => wall.Left(side.At(t));
        var steps = (int)System.Math.Clamp(16 * side.Length / System.Math.Max(size, 1e-9), 24, 2000);
        var lefts = Enumerable.Range(0, steps + 1).Select(i => Left(i / (double)steps)).ToArray();
        var found = new System.Collections.Generic.List<double>();
        for (var i = 0; i < steps; i++)
        {
            var (t, next) = (i / (double)steps, (i + 1) / (double)steps);
            if (lefts[i] * lefts[i + 1] < 0)
            {
                found.Add(Crossing(Left, t, next, lefts[i], lefts[i + 1]));
            }

            if (i == 0 || lefts[i] == 0 || lefts[i - 1] * lefts[i] <= 0 || lefts[i] * lefts[i + 1] <= 0)
            {
                continue;
            }

            var (before, here, after) = (System.Math.Abs(lefts[i - 1]), System.Math.Abs(lefts[i]), System.Math.Abs(lefts[i + 1]));
            if (here > before || here > after || here > 2 * System.Math.Max(before - here, after - here))
            {
                continue;
            }

            // The nearest it comes, by thirds, until it is across or there is nothing left to look in.
            var (low, high, sign) = ((i - 1) / (double)steps, next, System.Math.Sign(lefts[i]));
            for (var n = 0; n < 60 && (high - low) * side.Length > 1e-10; n++)
            {
                var (p, q) = (low + ((high - low) / 3), high - ((high - low) / 3));
                var (lp, lq) = (Left(p) * sign, Left(q) * sign);
                if (System.Math.Min(lp, lq) < 0)
                {
                    var (across, value) = lp < lq ? (p, lp) : (q, lq);
                    found.Add(Crossing(Left, (i - 1) / (double)steps, across, lefts[i - 1], value * sign));
                    found.Add(Crossing(Left, across, next, value * sign, lefts[i + 1]));
                    break;
                }

                (low, high) = lp < lq ? (low, q) : (p, high);
            }
        }

        return found.Where(t => t is > 0 and < 1);
    }

    // The sides, each in two wherever another only touches it, so that an outline that touches itself there is known to; and where.
    private static (System.Collections.Generic.List<Side> Sides, System.Collections.Generic.List<Point3D> Touches) Parted(System.Collections.Generic.List<Side> sides, double hair)
    {
        var (stops, touches) = (sides.Select(_ => new System.Collections.Generic.List<double>()).ToList(), new System.Collections.Generic.List<Point3D>());
        bool Stop(int i, double t, Point3D p)
        {
            // At an end there is a joint already.
            if (t * sides[i].Length <= 2 * hair || (1 - t) * sides[i].Length <= 2 * hair || Far(sides[i].At(t), p) > hair)
            {
                return false;
            }

            stops[i].Add(t);
            return true;
        }

        // Only sides whose boxes meet, from left to right.
        var boxes = sides.Select(s => Box([s], hair)).ToList();
        var order = Enumerable.Range(0, sides.Count).OrderBy(i => boxes[i].X0).ToList();
        for (var a = 0; a < order.Count; a++)
        {
            for (var b = a + 1; b < order.Count && boxes[order[b]].X0 <= boxes[order[a]].X1; b++)
            {
                var (i, k) = (order[a], order[b]);
                if (boxes[i].Y0 > boxes[k].Y1 || boxes[i].Y1 < boxes[k].Y0)
                {
                    continue;
                }

                foreach (var p in Meetings(sides[i], sides[k]).Append(sides[i].Start).Append(sides[i].End).Append(sides[k].Start).Append(sides[k].End))
                {
                    var (t, u) = (sides[i].Nearest(p), sides[k].Nearest(p));
                    if (t is >= 0 and <= 1 && u is >= 0 and <= 1 && Far(sides[i].At(t), p) <= hair && Far(sides[k].At(u), p) <= hair && (Stop(i, t, p) | Stop(k, u, p)))
                    {
                        touches.Add(p);
                    }
                }
            }
        }

        return ([.. sides.SelectMany((side, i) => stops[i].Append(0).Append(1).Order().ToList() is var at
            ? at.Zip(at.Skip(1)).Where(s => (s.Second - s.First) * side.Length > hair).Select(s => side.Part(s.First, s.Second)) : [])], touches);
    }

    // Where two sides may run alongside one another at a point: the only places they can touch but their ends.
    private static System.Collections.Generic.IEnumerable<Point3D> Meetings(Side one, Side other)
    {
        if (one.Of is not null || other.Of is not null)
        {
            var (side, wall) = one.Of is not null ? (one, other) : (other, one);
            var steps = 32;
            var lefts = Enumerable.Range(0, steps + 1).Select(i => System.Math.Abs(wall.Left(side.At(i / (double)steps)))).ToArray();
            for (var i = 1; i < steps; i++)
            {
                if (lefts[i] > lefts[i - 1] || lefts[i] > lefts[i + 1] || lefts[i] > side.Length / steps)
                {
                    continue;
                }

                var (low, high) = ((i - 1) / (double)steps, (i + 1) / (double)steps);
                for (var n = 0; n < 60 && (high - low) * side.Length > 1e-9; n++)
                {
                    var (p, q) = (low + ((high - low) / 3), high - ((high - low) / 3));
                    (low, high) = System.Math.Abs(wall.Left(side.At(p))) < System.Math.Abs(wall.Left(side.At(q))) ? (low, q) : (p, high);
                }

                yield return side.At((low + high) / 2);
            }
        }
        else if (one.Straight != other.Straight)
        {
            var (line, arc) = one.Straight ? (one, other) : (other, one);
            yield return line.At(line.Nearest(arc.Middle));
        }
        else if (!one.Straight && Far(one.Middle, other.Middle) is > 0 and var apart)
        {
            var (x, y) = ((other.Middle.X - one.Middle.X) / apart * one.Radius, (other.Middle.Y - one.Middle.Y) / apart * one.Radius);
            yield return new Point3D(one.Middle.X + x, one.Middle.Y + y, 0);
            yield return new Point3D(one.Middle.X - x, one.Middle.Y - y, 0);
        }
    }

    // Where a function crosses nought between two places whose values have different signs: false position, the end that stays put
    // given half its weight, and a halving whenever that has gone slowly.
    private static double Crossing(System.Func<double, double> of, double low, double high, double atLow, double atHigh)
    {
        for (var (n, kept) = (0, 0); n < 80 && high - low > 1e-15 * System.Math.Max(System.Math.Abs(low), System.Math.Abs(high)); n++)
        {
            var at = n % 4 == 3 ? (low + high) / 2 : ((low * atHigh) - (high * atLow)) / (atHigh - atLow);
            if (at <= low || at >= high)
            {
                at = (low + high) / 2;
            }

            var value = of(at);
            if (value == 0)
            {
                return at;
            }

            if (value * atLow > 0)
            {
                (low, atLow, atHigh, kept) = (at, value, kept == 1 ? atHigh / 2 : atHigh, 1);
            }
            else
            {
                (high, atHigh, atLow, kept) = (at, value, kept == 2 ? atLow / 2 : atLow, 2);
            }
        }

        return (low + high) / 2;
    }

    // Sides joined end to end into closed loops, material on their left, or null where they don't close. Ends within a hair are one.
    private static System.Collections.Generic.List<System.Collections.Generic.List<Side>>? Loops(System.Collections.Generic.List<Side> sides, double hair)
    {
        // Which joint each end is at, found by the cells of a grid about it.
        var (joints, cells) = (new System.Collections.Generic.List<Point3D>(), new System.Collections.Generic.Dictionary<(long, long), System.Collections.Generic.List<int>>());
        int Joint(Point3D p)
        {
            var (x, y) = ((long)System.Math.Floor(p.X / hair), (long)System.Math.Floor(p.Y / hair));
            for (var i = -1; i <= 1; i++)
            {
                for (var j = -1; j <= 1; j++)
                {
                    if (cells.TryGetValue((x + i, y + j), out var there) && there.FindIndex(n => Far(joints[n], p) <= hair) is >= 0 and var at)
                    {
                        return there[at];
                    }
                }
            }

            joints.Add(p);
            if (!cells.TryGetValue((x, y), out var cell))
            {
                cells[(x, y)] = cell = [];
            }

            cell.Add(joints.Count - 1);
            return joints.Count - 1;
        }

        // Longest first, so a joint is at the end of a side that matters; one no longer than a hair is only a joint.
        var ends = sides.OrderByDescending(s => s.Length).Select(s => (Side: s, From: Joint(s.Start), To: Joint(s.End))).Where(s => s.From != s.To || s.Side.Length > 4 * hair).ToList();
        var leaving = ends.ToLookup(s => s.From);
        var arriving = ends.ToLookup(s => s.To);
        if (Enumerable.Range(0, joints.Count).Any(n => leaving[n].Count() != arriving[n].Count()))
        {
            return null;
        }

        // After each side, the one leaving where it ends that is next round clockwise from the way it came, so that the material
        // between the two is on their left: loops that only touch stay two.
        System.Collections.Generic.Dictionary<Side, Side> next = new(System.Collections.Generic.ReferenceEqualityComparer.Instance);
        System.Collections.Generic.HashSet<Side> taken = new(System.Collections.Generic.ReferenceEqualityComparer.Instance);
        for (var n = 0; n < joints.Count; n++)
        {
            var (from, to) = (leaving[n].Select(s => s.Side).ToList(), arriving[n].Select(s => s.Side).ToList());
            if (from.Count == 1)
            {
                next[to[0]] = from[0];
                continue;
            }

            if (from.Count == 0)
            {
                continue;
            }

            var step = from.Concat(to).Min(s => s.Length) / 8;
            double Angle(Side s, bool leaves) => leaves
                ? s.At(step / s.Length) is var p ? System.Math.Atan2(p.Y - s.Start.Y, p.X - s.Start.X) : 0
                : s.At(1 - (step / s.Length)) is var q ? System.Math.Atan2(q.Y - s.End.Y, q.X - s.End.X) : 0;
            foreach (var side in to)
            {
                var back = Angle(side, false);
                var on = from.MinBy(s => (back - Angle(s, true)) is var turn && turn <= 0 ? turn + Turn : turn)!;
                if (!taken.Add(on))
                {
                    return null;
                }

                next[side] = on;
            }
        }

        var loops = new System.Collections.Generic.List<System.Collections.Generic.List<Side>>();
        while (next.Count > 0)
        {
            var loop = new System.Collections.Generic.List<Side>();
            for (var side = next.Keys.First(); next.Remove(side, out var on); side = on)
            {
                loop.Add(side);
            }

            // One that touches itself is a loop for each time round, as an edge and a hole that touches it are.
            var passed = new System.Collections.Generic.List<int>();
            var rest = new System.Collections.Generic.List<Side>();
            foreach (var side in loop)
            {
                var at = Joint(side.Start);
                if (passed.IndexOf(at) is >= 0 and var i)
                {
                    loops.Add(Tidied(rest[i..]));
                    passed.RemoveRange(i, passed.Count - i);
                    rest.RemoveRange(i, rest.Count - i);
                }

                passed.Add(at);
                rest.Add(side);
            }

            loops.Add(Tidied(rest));
        }

        // A loop thinner than a hair all along is two sides that should have been one.
        return [.. loops.Where(l => System.Math.Abs(Area(l)) > hair * l.Sum(s => s.Length))];
    }

    // A loop with each run of sides along one line, one circle or one side of a spline as one side.
    private static System.Collections.Generic.List<Side> Tidied(System.Collections.Generic.List<Side> loop)
    {
        static Side? One(Side a, Side b) =>
            a.Of is { } strip ? b.Of is { } other && ReferenceEquals(strip.Curve, other.Curve) && a.Off == b.Off && a.High == b.Low && (a.High > a.Low) == (b.High > b.Low)
                ? a with { End = b.End, High = b.High, Length = a.Length + b.Length } : null
            : b.Of is not null || a.Straight != b.Straight ? null
            : a.Straight ? System.Math.Abs(a.Left(b.End)) <= 1e-9 && ((a.End.X - a.Start.X) * (b.End.X - b.Start.X)) + ((a.End.Y - a.Start.Y) * (b.End.Y - b.Start.Y)) > 0
                ? a with { End = b.End, Length = Far(a.Start, b.End) } : null
            : Far(a.Middle, b.Middle) <= 1e-9 && System.Math.Abs(a.Radius - b.Radius) <= 1e-9 && a.Sweep * b.Sweep > 0 ? a with { End = b.End, Sweep = a.Sweep + b.Sweep, Length = a.Length + b.Length } : null;

        var made = new System.Collections.Generic.List<Side>();
        foreach (var side in loop)
        {
            if (made.Count > 0 && One(made[^1], side) is { } one)
            {
                made[^1] = one;
            }
            else
            {
                made.Add(side);
            }
        }

        if (made.Count > 1 && One(made[^1], made[0]) is { } round)
        {
            made[0] = round;
            made.RemoveAt(made.Count - 1);
        }

        return made;
    }

    // The area a loop goes round anticlockwise: half the integral of x dy − y dx, about its own first point so that nothing is lost to
    // how far it is from the origin.
    private static double Area(System.Collections.Generic.List<Side> loop)
    {
        var o = loop[0].Start;
        double Cross(Point3D a, Point3D b) => ((a.X - o.X) * (b.Y - o.Y)) - ((a.Y - o.Y) * (b.X - o.X));
        return loop.Sum(s => (Cross(s.Start, s.End) + (s.Radius > 0 ? s.Radius * s.Radius * (s.Sweep - System.Math.Sin(s.Sweep)) : s.Of is null ? 0 : Drawn(s).Bulge)) / 2);
    }

    // The faces some loops bound: those that go anticlockwise, less the holes in each. Null where Kerf makes other than their area of them.
    private static Sketch? Filled(System.Collections.Generic.List<System.Collections.Generic.List<Side>> loops)
    {
        var areas = loops.Select(Area).ToList();
        if (areas.Count(a => a < 0) > MostHoles)
        {
            throw TooManyCrossings();
        }

        var outer = Enumerable.Range(0, loops.Count).Where(i => areas[i] > 0).ToList();
        var boxes = loops.Select(l => Box(l, 0)).ToList();
        // Whether one loop goes round another: round most of three places on the other's longest side, as one of them may be just where the
        // two touch, which is neither in nor out. At uneven places, as what is drawn by whole numbers touches at even ones.
        bool Within(int i, int o) => loops[i].MaxBy(s => s.Length)! is var side && new[] { 0.2713, 0.4391, 0.6177 }.Select(side.At).Count(p =>
            p.X >= boxes[o].X0 && p.X <= boxes[o].X1 && p.Y >= boxes[o].Y0 && p.Y <= boxes[o].Y1 && Holds(loops[o], p)) > 1;
        var holes = outer.ToDictionary(i => i, _ => new System.Collections.Generic.List<int>());
        foreach (var hole in Enumerable.Range(0, loops.Count).Where(i => areas[i] < 0))
        {
            var round = outer.Where(i => areas[i] > -areas[hole] && Within(hole, i)).ToList();
            if (round.Count == 0)
            {
                return null;
            }

            holes[round.MinBy(i => areas[i])].Add(hole);
        }

        // An outline inside another and in none of its holes is one whose hole was lost: a side of each lay just where rounding hid one
        // and not the other.
        if (outer.Count == 0 || outer.Any(i => outer.Any(o => areas[o] > areas[i] && Within(i, o) && !holes[o].Any(h => Within(i, h)))))
        {
            return null;
        }

        var faces = new System.Collections.Generic.List<Shape>();
        foreach (var i in outer)
        {
            var (outline, gone) = (Closed(loops[i]), holes[i].Select(h => Closed(loops[h])).ToList());
            var (area, around) = (areas[i] + holes[i].Sum(h => areas[h]), loops[i].Concat(holes[i].SelectMany(h => loops[h])).Sum(s => s.Length));
            var made = global::Kerf.Construction.ShapeFactory.FromWires(outline, gone, planarOnly: true, fix: true);
            var parts = made.TryGetValue(out var face) ? [Warned.Value(made)] : gone.Count > 0 ? CutOut(outline, gone) : [];
            if (System.Math.Abs(parts.Sum(f => f.Area) - area) > (1e-9 * area) + (1e-7 * around))
            {
                return null;
            }

            faces.AddRange(parts.Select(f => (Shape)(f.NormalAt().Z < 0 ? f.Reversed() : f)));
        }

        return new Sketch(faces);
    }

    // A face with holes that touch its outline or one another at a point, which Kerf won't make of their wires, but makes, sound, by
    // cutting the holes out of the whole; none, where it has any doubt of that.
    private static System.Collections.Generic.IReadOnlyList<Face> CutOut(Wire outline, System.Collections.Generic.IReadOnlyList<Wire> holes)
    {
        static Shape Whole(Wire wire) => Warned.Value(global::Kerf.Construction.ShapeFactory.FromWire(wire, planarOnly: true, fix: true));
        var cut = Warned.Trying(() => new Sketch(new[] { Whole(outline) }).Subtract(new Sketch(holes.Select(Whole))));
        return cut.TryGetValue(out var made) && !cut.Diagnostics.Any(d => d.Severity != global::Kerf.Severity.Info) && ((Shape)made.Shape).IsValid ? [.. made.Faces()] : [];
    }

    // Known before Kerf is asked, whose time to make a face goes as the square of its holes: some five seconds for this many, and
    // minutes for ten times it. The sides are those of so many holes and as many again, to stop before every crossing is found.
    private const int MostHoles = 2000, MostSides = 16000;

    private static Refused TooManyCrossings() => new("swarf.band-too-many-lines", $"The lines cross one another so often that the band would have more than {MostHoles} holes, and would take minutes to make.",
        "Draw fewer lines across one another, or make the width larger, so that the gaps between them fill.");

    private static bool Holds(System.Collections.Generic.List<Side> loop, Point3D p) => System.Math.Abs(loop.Sum(s => Swept(p, s, 0, 1, 40))) > System.Math.PI;

    // The angle a side sweeps, seen from a point: its chord's, once the point is further from that than the side ever is.
    private static double Swept(Point3D p, Side side, double from, double to, int left)
    {
        var (a, m, b) = (side.At(from), side.At((from + to) / 2), side.At(to));
        var chord = Line(a, b);
        if (left == 0 || side.Straight || (chord.Length > 0 && Far(p, m) > 2 * chord.Length && System.Math.Abs(chord.Left(m)) < chord.Length))
        {
            return System.Math.Atan2(((a.X - p.X) * (b.Y - p.Y)) - ((a.Y - p.Y) * (b.X - p.X)), ((a.X - p.X) * (b.X - p.X)) + ((a.Y - p.Y) * (b.Y - p.Y)));
        }

        return Swept(p, side, from, (from + to) / 2, left - 1) + Swept(p, side, (from + to) / 2, to, left - 1);
    }

    private static Wire Closed(System.Collections.Generic.List<Side> loop)
    {
        // From joint to joint, so that lines take up what rounding leaves between them.
        var edges = loop.SelectMany((side, i) => side.Of is not null ? Drawn(side).Edges
            : side.Radius > 0 ? Rounded(side, loop.Count == 1)
            : new[] { Warned.Value(global::Kerf.Construction.ShapeFactory.Line(loop[(i + loop.Count - 1) % loop.Count].End, side.End)) });
        return Warned.Value(global::Kerf.Construction.ShapeFactory.FromEdgesInAnyOrder(edges));
    }

    private static Edge[] Rounded(Side side, bool whole)
    {
        var circle = new Circle3D(Frame3D.At(side.Middle, new Vector3D(1, 0, 0), new Vector3D(0, 0, 1)), side.Radius);
        var (low, high) = side.Sweep > 0 ? (side.From, side.From + side.Sweep) : (side.From + side.Sweep, side.From);
        return [Warned.Value(whole ? global::Kerf.Construction.ShapeFactory.Circle(circle) : global::Kerf.Construction.ShapeFactory.Arc(circle, Angle.FromRadians(low), Angle.FromRadians(high)))];
    }

    // A side of a spline's band drawn as a spline of its own, which leaves and arrives the way the true side does and bends smoothly
    // between, as Kerf's offsets and tapers give up at the least kink and work by how many times the bend changes: only at the spline's own
    // joints, and not there either where fewer pieces do without them. And twice the area between it and its chord.
    private static (Edge[] Edges, double Bulge) Drawn(Side side)
    {
        var (strip, curve, low, high) = (side.Of!, side.Of!.Curve, System.Math.Min(side.Low, side.High), System.Math.Max(side.Low, side.High));
        var (within, inside) = (System.Math.Min(Drawing, System.Math.Abs(side.Off) * 1e-4), (high - low) * 1e-12);

        // The side's own derivative by the spline's parameter: the spline's, shorter or longer as the side is inside or outside the bend. The
        // way is the spline's at the place, and the bend that of the piece it is seen from, as at a joint it may change at once.
        Vector3D Slope(double u, double from)
        {
            var (one, two, way) = (curve.Derivative(from, 1), curve.Derivative(from, 2), Way(curve, u));
            var speed = System.Math.Sqrt((one.X * one.X) + (one.Y * one.Y));
            var share = speed * (1 - (side.Off * ((one.X * two.Y) - (one.Y * two.X)) / (speed * speed * speed)));
            return new Vector3D(way.X * share, way.Y * share, 0);
        }

        // One stretch as so many cubics of equal parameter, through points on the side; none where they stray too far from it between.
        System.Collections.Generic.List<Cubic>? Stretch(double a, double b, int pieces, bool must)
        {
            var h = (b - a) / pieces;
            var at = Enumerable.Range(0, pieces + 1).Select(i => i == pieces ? b : a + (h * i)).ToArray();
            var p = at.Select(u => strip.Beside(u, side.Off)).ToArray();
            // The slopes at which the bend is the same each side of every point between: each has to do with its neighbours' alone, so they
            // follow from the ends' in one pass each way.
            var (slopes, shares) = (new Vector3D[pieces + 1], new double[pieces + 1]);
            (slopes[0], slopes[pieces]) = (Slope(a, a + inside), Slope(b, b - inside));
            for (var i = 1; i < pieces; i++)
            {
                shares[i] = 1 / (4 - shares[i - 1]);
                slopes[i] = new Vector3D(
                    ((3 * (p[i + 1].X - p[i - 1].X) / h) - slopes[i - 1].X) * shares[i], ((3 * (p[i + 1].Y - p[i - 1].Y) / h) - slopes[i - 1].Y) * shares[i], 0);
            }

            for (var i = pieces - 1; i > 0; i--)
            {
                slopes[i] = new Vector3D(slopes[i].X - (shares[i] * slopes[i + 1].X), slopes[i].Y - (shares[i] * slopes[i + 1].Y), 0);
            }

            var third = h / 3;
            var run = Enumerable.Range(0, pieces).Select(i => new Cubic(p[i],
                new Point3D(p[i].X + (third * slopes[i].X), p[i].Y + (third * slopes[i].Y), 0),
                new Point3D(p[i + 1].X - (third * slopes[i + 1].X), p[i + 1].Y - (third * slopes[i + 1].Y), 0), p[i + 1], i == 0)).ToList();
            return must || !Enumerable.Range(0, pieces).Any(i => new[] { 0.25, 0.5, 0.75 }.Any(t => Far(run[i].At(t), strip.Beside(at[i] + (t * (at[i + 1] - at[i])), side.Off)) > within)) ? run : null;
        }

        // One edge, or three where the side closes on itself: each edge has two ends then, and Kerf neither rounds nor tapers an outline of
        // two edges rightly where only one of the two places they meet is a corner.
        var parts = Far(strip.Beside(low, side.Off), strip.Beside(high, side.Off)) <= 1e-6 ? 3 : 1;
        var made = Enumerable.Range(0, parts).Select(part =>
        {
            // From joint to joint of the spline's; then over them all where that takes fewer, as of a spline drawn through hundreds of points.
            var (from, to) = (low + ((high - low) * part / parts), part == parts - 1 ? high : low + ((high - low) * (part + 1) / parts));
            var joints = (curve is BSplineCurve3D spline ? spline.Knots.Where(k => k > from && k < to) : []).Prepend(from).Append(to).ToList();
            var run = joints.Zip(joints.Skip(1)).SelectMany(s =>
            {
                for (var pieces = 1; ; pieces *= 2)
                {
                    if (Stretch(s.First, s.Second, pieces, pieces >= 4096) is { } made)
                    {
                        return made;
                    }
                }
            }).ToList();
            for (var pieces = 1; pieces < run.Count; pieces *= 2)
            {
                run = Stretch(from, to, pieces, false) ?? run;
            }

            return run;
        }).ToList();

        // Each cubic's own share of the area about the first point, exactly.
        var o = made[0][0].A;
        double Cross(Point3D a, Point3D b) => ((a.X - o.X) * (b.Y - o.Y)) - ((a.Y - o.Y) * (b.X - o.X));
        var bulge = made.SelectMany(run => run).Sum(r => ((6 * Cross(r.A, r.B)) + (3 * Cross(r.A, r.C)) + Cross(r.A, r.D) + (3 * Cross(r.B, r.C)) + (3 * Cross(r.B, r.D)) + (6 * Cross(r.C, r.D))) / 10)
            - Cross(o, made[^1][^1].D);
        return ([.. made.Select(Joined)], side.High > side.Low ? bulge : -bulge);
    }

    // Cubics end to end as one edge. At a joint each piece's share of the parameter is such that the curve goes on at one speed past it,
    // which then needs no point of its own: it is on the line between the points each side of it, so there is no kink there, not even
    // rounding's. Where the bend goes on as well one point does for the two, where the lines through them meet. The shares are of few
    // figures, so that halving a stretch, as Kerf does to follow it, comes on its pieces' ends exactly, not a rounding to one side.
    private static Edge Joined(System.Collections.Generic.List<Cubic> run)
    {
        var (points, at, turns) = (new System.Collections.Generic.List<Point3D> { run[0].A, run[0].B }, new System.Collections.Generic.List<double> { 0 }, new System.Collections.Generic.List<int> { 4 });
        var share = 1.0;
        for (var i = 0; i < run.Count; i++)
        {
            var (now, next) = (run[i], i < run.Count - 1 ? run[i + 1] : null);
            at.Add(at[^1] + share);
            turns.Add(next is null ? 4 : next.Joint ? 2 : 1);
            if (next is null || next.Joint)
            {
                points.Add(now.C);
                points.AddRange(next is null ? [] : [next.B]);
                share *= next is null ? 1 : Far(next.A, next.B) / Far(now.C, now.D);
                var figures = System.Math.ScaleB(1, 24 - System.Math.ILogB(share));
                share = System.Math.Round(share * figures) / figures;
            }
            else
            {
                points.Add(new Point3D((2 * now.C.X) - now.B.X, (2 * now.C.Y) - now.B.Y, 0));
            }
        }

        points.Add(run[^1].D);
        return Warned.Value(global::Kerf.Construction.ShapeFactory.FromCurve(new BSplineCurve3D(points.ToArray(), at.ToArray(), turns.ToArray(), 3, false, default)));
    }

    // One cubic of a spline's side, over so much of the spline's parameter, and whether the spline's bend may change at its start.
    private sealed record Cubic(Point3D A, Point3D B, Point3D C, Point3D D, bool Joint)
    {
        public Point3D At(double t)
        {
            var (a, b, c, d) = ((1 - t) * (1 - t) * (1 - t), 3 * t * (1 - t) * (1 - t), 3 * t * t * (1 - t), t * t * t);
            return new Point3D((a * A.X) + (b * B.X) + (c * C.X) + (d * D.X), (a * A.Y) + (b * B.Y) + (c * C.Y) + (d * D.Y), 0);
        }
    }

    // How far a spline's side may be drawn from where it truly is, in millimetres; and a whole turn.
    private const double Drawing = 1e-5, Turn = 2 * System.Math.PI;

    private static (double X0, double Y0, double X1, double Y1) Box(System.Collections.Generic.IEnumerable<Side> sides, double slack)
    {
        var (x0, y0, x1, y1) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
        foreach (var side in sides)
        {
            // A curved side is never further from the points along it than half what lies between two of them.
            var steps = side.Straight ? 1 : 16;
            var wide = slack + (side.Straight ? 0 : side.Length / 32);
            for (var i = 0; i <= steps; i++)
            {
                var p = side.At(i / (double)steps);
                (x0, y0, x1, y1) = (System.Math.Min(x0, p.X - wide), System.Math.Min(y0, p.Y - wide), System.Math.Max(x1, p.X + wide), System.Math.Max(y1, p.Y + wide));
            }
        }

        return (x0, y0, x1, y1);
    }

    private static double Far(Point3D a, Point3D b) => System.Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    private static Point3D Flat(Point3D p) => new(p.X, p.Y, 0);

    private static Point3D Round(Point3D middle, double radius, double angle) => new(middle.X + (radius * System.Math.Cos(angle)), middle.Y + (radius * System.Math.Sin(angle)), 0);

    // The way a curve goes at a place on it.
    private static Vector3D Way(Curve3D curve, double u)
    {
        var d = curve.Derivative(u, 1);
        var speed = System.Math.Sqrt((d.X * d.X) + (d.Y * d.Y));
        return new Vector3D(d.X / speed, d.Y / speed, 0);
    }
    // </exported>
}
