using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Whether a surface passes through itself: proved either way from its control points, never looked for with a grid, between whose places a
/// narrow crossing falls unseen (the second review of Patch, 23 December 2026), as Kerf calls one that does valid (Kerf #135). One piece of code, which the node runs and the C# export
/// writes into the class it exports (C9). Between the markers only Kerf, System and LINQ are used, and every type is written as the exported
/// file's usings find it.
/// <para>
/// A piece of the surface lies within the hull of its control points, so two pieces whose hulls are apart don't meet. And a rectangle of it
/// meets itself nowhere where all its slopes one way are within a cone, all those the other way are within another, and no line is in both: from
/// one place to any other is then so much of one and so much of the other, which can't come to nothing. So the surface is halved, and its
/// halves again, until every pair of pieces is proved to be apart or to lie in one such rectangle; or an edge of one is proved to go
/// through the other; or they are too small to matter, or too many, and it can't be told.
/// </para>
/// </summary>
public static class SelfCrossing
{
    // <exported>
    // How much is looked at before what is left is said to be unsure: counts, never a time, so every computer says the same. The pairs take
    // a second or two, and the control points of the pieces about 100 MB.
    private const int MostPairs = 1_500_000, MostPoints = 3_000_000, MostUnsure = 500;

    // Pieces this small beside the whole aren't halved again: a thousandth of a millimetre on a patch 100 mm across.
    private const double Least = 1e-5;

    /// <summary>
    /// Whether a face passes through itself, and whether that can't be told. The outline is that of a face trimmed within its surface, in
    /// lines from place to place in its own two directions, 0 to 1 each; null for one that is all its surface.
    /// </summary>
    public static (bool Crosses, bool Unsure) Look(Face face, System.Collections.Generic.IReadOnlyList<((double U, double V) A, (double U, double V) B)>? outline, System.Action check)
    {
        if (Overhangs.Controls(face) is not { } made || made.Points.Length * made.Points[0].Length > MostPoints / 2)
        {
            return (false, true);
        }

        var whole = Piece.Of(made.Points, made.DegreeU, made.DegreeV, made.U, made.V);
        // By the surface's own size, not its control points': those of a dome held to a point in it swing millions of millimetres off it and back,
        // and nothing would be small beside them.
        var places = (from i in Enumerable.Range(0, 9) from j in Enumerable.Range(0, 9) select face.PositionAt(i / 8.0, j / 8.0)).ToList();
        var least = Least * System.Math.Min(whole.Across, places.Max(p => p.DistanceTo(places[0])));
        var (points, unsure) = (0, 0);
        var pairs = new System.Collections.Generic.Stack<(Piece A, Piece B)>();
        void Halve(Piece piece)
        {
            if (piece.Halves is null)
            {
                points += 2 * piece.Halve();
            }
        }

        pairs.Push((whole, whole));
        for (var n = 0; pairs.TryPop(out var pair); n++)
        {
            if (n % 64 == 0)
            {
                check();
            }

            if (n > MostPairs || points > MostPoints || unsure > MostUnsure)
            {
                return (false, true);
            }

            var (a, b) = pair;
            if (outline is not null && (a.Within(outline) == false || b.Within(outline) == false))
            {
                continue;
            }

            if (ReferenceEquals(a, b))
            {
                // One piece with itself.
                if (a.Across <= least || Piece.Apart([a]))
                {
                    continue;
                }

                Halve(a);
                var (first, second) = a.Halves!.Value;
                pairs.Push((first, second));
                pairs.Push((second, second));
                pairs.Push((first, first));
                continue;
            }

            if (a.Clear(b) || Piece.Apart([a, b]) && whole.Between(a, b) is { } between && Piece.Apart(between))
            {
                continue;
            }

            if ((a.Through(b) || b.Through(a)) && (outline is null || (a.Within(outline) == true && b.Within(outline) == true)))
            {
                return (true, false);
            }

            if (a.Across <= least && b.Across <= least)
            {
                // Two pieces about one place, with all that is between them there too, are where sides come together in a point, not two walls.
                unsure += whole.Together(a, b, 4 * least, Halve) ? 0 : 1;
                continue;
            }

            var (large, small) = a.Across >= b.Across ? (a, b) : (b, a);
            Halve(large);
            pairs.Push((large.Halves!.Value.First, small));
            pairs.Push((large.Halves!.Value.Second, small));
        }

        return (false, unsure > 0);
    }

    // The slopes one way of a piece: all within so wide an angle of one line. None where it has no length that way.
    private readonly record struct Cone(Vector3D Axis, double Angle);

    // A rectangle of the surface: its control points times their weights (x, y, z, w), a row for each along U; several knot spans of them, or
    // part of one.
    private sealed class Piece
    {
        private readonly double[][][] _at;
        private readonly int _u0, _u1, _v0, _v1, _degreeU, _degreeV;
        private readonly double[] _us, _vs; // the parameters at the ends of its spans
        private readonly Point3D _centre;
        private readonly Vector3D[] _axes;
        private readonly double[] _half;
        private readonly double _bowU, _bowV, _longU, _longV;
        private readonly double _rounding; // no control point is further than this from where exact sums would have it
        private (bool Known, Cone? U, Cone? V) _cones;
        private (bool Known, bool? Within) _within;

        private Piece(double[][][] at, (int From, int To) u, (int From, int To) v, int degreeU, int degreeV, double[] us, double[] vs, double rounding)
        {
            _rounding = rounding;
            (_at, _u0, _u1, _v0, _v1, _degreeU, _degreeV, _us, _vs) = (at, u.From, u.To, v.From, v.To, degreeU, degreeV, us, vs);
            // A box round its control points, set along it: as thin as it is flat.
            var (p, q, r, s) = (P(_u0, _v0), P(_u1, _v0), P(_u0, _v1), P(_u1, _v1));
            var (along, other) = ((q - p) + (s - r), (r - p) + (s - q));
            var first = Unit(along.Magnitude >= other.Magnitude ? along : other) ?? new Vector3D(1, 0, 0);
            var third = Unit(along.Cross(other)) is { } n && System.Math.Abs(n.Dot(first)) < 1e-6 ? n : Unit(first.Cross(System.Math.Abs(first.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0)))!.Value;
            _axes = [first, third.Cross(first), third];
            var (low, high) = (new double[] { double.MaxValue, double.MaxValue, double.MaxValue }, new double[] { double.MinValue, double.MinValue, double.MinValue });
            for (var i = _u0; i <= _u1; i++)
            {
                for (var j = _v0; j <= _v1; j++)
                {
                    var from = P(i, j) - p;
                    for (var k = 0; k < 3; k++)
                    {
                        var x = from.Dot(_axes[k]);
                        (low[k], high[k]) = (System.Math.Min(low[k], x), System.Math.Max(high[k], x));
                    }
                }
            }

            _half = [(high[0] - low[0]) / 2, (high[1] - low[1]) / 2, (high[2] - low[2]) / 2];
            _centre = p + ((low[0] + high[0]) / 2 * _axes[0]) + ((low[1] + high[1]) / 2 * _axes[1]) + ((low[2] + high[2]) / 2 * _axes[2]);
            Across = 2 * System.Math.Sqrt((_half[0] * _half[0]) + (_half[1] * _half[1]) + (_half[2] * _half[2]));
            // How far its lines each way bow from straight, and how long they are.
            for (var j = _v0; j <= _v1; j++)
            {
                var (a, b) = (P(_u0, j), P(_u1, j));
                _longU = System.Math.Max(_longU, (b - a).Magnitude);
                for (var i = _u0 + 1; i < _u1; i++)
                {
                    _bowU = System.Math.Max(_bowU, Off(P(i, j), a, b));
                }
            }

            for (var i = _u0; i <= _u1; i++)
            {
                var (a, b) = (P(i, _v0), P(i, _v1));
                _longV = System.Math.Max(_longV, (b - a).Magnitude);
                for (var j = _v0 + 1; j < _v1; j++)
                {
                    _bowV = System.Math.Max(_bowV, Off(P(i, j), a, b));
                }
            }
        }

        public static Piece Of(double[][][] at, int degreeU, int degreeV, double[] us, double[] vs, double rounding = 0)
        {
            // Each sum is off by its last digit at most, so what a halving adds is no more than that of the largest, once for each step of it; and as
            // much for getting the control points in the first place. A weight is off so too, and what it divides by that share.
            var all = at.SelectMany(row => row).ToList();
            var (most, light, heavy) = (all.Max(p => System.Math.Max(System.Math.Abs(p[0]), System.Math.Max(System.Math.Abs(p[1]), System.Math.Abs(p[2])))), all.Min(p => p[3]), all.Max(p => p[3]));
            return new(at, (0, at.Length - 1), (0, at[0].Length - 1), degreeU, degreeV, us, vs, rounding + (System.Math.Max(degreeU, degreeV) * 2.3e-16 * most / light * (1 + (heavy / light))));
        }

        /// <summary>No two places of it are further apart than this.</summary>
        public double Across { get; }

        public (Piece First, Piece Second)? Halves { get; private set; }

        private (double U0, double U1, double V0, double V1) Range => (_us[0], _us[^1], _vs[0], _vs[^1]);

        private Point3D P(int i, int j) => _at[i][j] is var p && p[3] == 1 ? new Point3D(p[0], p[1], p[2]) : new Point3D(p[0] / p[3], p[1] / p[3], p[2] / p[3]);

        /// <summary>Halves it, the way it bows more, or where it is all but flat, the longer way; the control points that took.</summary>
        public int Halve()
        {
            var alongU = System.Math.Max(_bowU, _bowV) > 1e-3 * Across ? _bowU >= _bowV : _longU >= _longV;
            var (spansU, spansV) = (_us.Length - 1, _vs.Length - 1);
            if (alongU && spansU > 1)
            {
                var m = spansU / 2;
                Halves = (new Piece(_at, (_u0, _u0 + (m * _degreeU)), (_v0, _v1), _degreeU, _degreeV, _us[..(m + 1)], _vs, _rounding), new Piece(_at, (_u0 + (m * _degreeU), _u1), (_v0, _v1), _degreeU, _degreeV, _us[m..], _vs, _rounding));
                return 0;
            }

            if (!alongU && spansV > 1)
            {
                var m = spansV / 2;
                Halves = (new Piece(_at, (_u0, _u1), (_v0, _v0 + (m * _degreeV)), _degreeU, _degreeV, _us, _vs[..(m + 1)], _rounding), new Piece(_at, (_u0, _u1), (_v0 + (m * _degreeV), _v1), _degreeU, _degreeV, _us, _vs[m..], _rounding));
                return 0;
            }

            var (rows, columns) = (_u1 - _u0 + 1, _v1 - _v0 + 1);
            if (alongU)
            {
                var (first, second) = (new double[rows][][], new double[rows][][]);
                var lines = Enumerable.Range(0, columns).Select(j => Halved([.. Enumerable.Range(0, rows).Select(i => _at[_u0 + i][_v0 + j])])).ToArray();
                for (var i = 0; i < rows; i++)
                {
                    (first[i], second[i]) = ([.. lines.Select(l => l.First[i])], [.. lines.Select(l => l.Second[i])]);
                }

                var middle = (_us[0] + _us[^1]) / 2;
                Halves = (Of(first, _degreeU, _degreeV, [_us[0], middle], _vs, _rounding), Of(second, _degreeU, _degreeV, [middle, _us[^1]], _vs, _rounding));
            }
            else
            {
                var lines = Enumerable.Range(0, rows).Select(i => Halved(_at[_u0 + i][_v0..(_v1 + 1)])).ToArray();
                var middle = (_vs[0] + _vs[^1]) / 2;
                Halves = (Of([.. lines.Select(l => l.First)], _degreeU, _degreeV, _us, [_vs[0], middle], _rounding), Of([.. lines.Select(l => l.Second)], _degreeU, _degreeV, _us, [middle, _vs[^1]], _rounding));
            }

            return rows * columns;
        }

        // A Bézier's control points for each half of it.
        private static (double[][] First, double[][] Second) Halved(double[][] of)
        {
            var left = of.Select(p => (double[])p.Clone()).ToArray();
            var (first, second) = (new double[of.Length][], new double[of.Length][]);
            for (var n = 0; n < of.Length; n++)
            {
                first[n] = (double[])left[0].Clone();
                second[^(n + 1)] = (double[])left[of.Length - 1 - n].Clone();
                for (var i = 0; i < of.Length - 1 - n; i++)
                {
                    for (var c = 0; c < 4; c++)
                    {
                        left[i][c] = (left[i][c] + left[i + 1][c]) / 2;
                    }
                }
            }

            return (first, second);
        }

        /// <summary>Whether the boxes round two pieces are apart.</summary>
        public bool Clear(Piece other)
        {
            var between = other._centre - _centre;
            if (between.Magnitude > ((Across + other.Across) / 2) + (2 * (_rounding + other._rounding)))
            {
                return true;
            }

            bool Along(Vector3D way)
            {
                double Reach(Piece of) => (of._half[0] * System.Math.Abs(of._axes[0].Dot(way))) + (of._half[1] * System.Math.Abs(of._axes[1].Dot(way))) + (of._half[2] * System.Math.Abs(of._axes[2].Dot(way)));
                // A millionth of a millionth past them, for the rounding.
                return System.Math.Abs(between.Dot(way)) > ((Reach(this) + Reach(other)) * (1 + 1e-12)) + (2 * (_rounding + other._rounding));
            }

            return _axes.Any(Along) || other._axes.Any(Along) || _axes.Any(x => other._axes.Any(y => Unit(x.Cross(y)) is { } way && Along(way)));
        }

        /// <summary>Whether pieces that make a rectangle, or are within one, are proved to have no two places of it at one point.</summary>
        public static bool Apart(System.Collections.Generic.IReadOnlyList<Piece> pieces)
        {
            if (Joined(pieces.Select(p => p.Cones.U)) is not { } u || Joined(pieces.Select(p => p.Cones.V)) is not { } v)
            {
                return false;
            }

            var between = System.Math.Acos(System.Math.Clamp(u.Axis.Dot(v.Axis), -1, 1));
            return u.Angle + v.Angle < System.Math.Min(between, System.Math.PI - between) - 1e-9;
        }

        // The cone round some cones, or none where there is none, or no one way for it.
        private static Cone? Joined(System.Collections.Generic.IEnumerable<Cone?> of)
        {
            var cones = of.Where(c => c is not null).Select(c => c!.Value).ToList();
            if (cones.Count == 0 || cones.Any(c => c.Angle >= System.Math.PI / 2) || Unit(cones.Aggregate(new Vector3D(0, 0, 0), (sum, c) => sum + c.Axis)) is not { } axis)
            {
                return null;
            }

            return cones.Count == 1 ? cones[0] : new Cone(axis, cones.Max(c => System.Math.Acos(System.Math.Clamp(axis.Dot(c.Axis), -1, 1)) + c.Angle));
        }

        private (Cone? U, Cone? V) Cones
        {
            get
            {
                _cones = _cones.Known ? _cones : (true, Slopes(1, 0), Slopes(0, 1));
                return (_cones.U, _cones.V);
            }
        }

        // The slopes one way are steps between control points, so many of each, each a little off where the weights differ: by no more than the
        // difference times how far the piece reaches. A step of nothing (a side that is a point) has no way to go.
        private Cone? Slopes(int du, int dv)
        {
            var steps = new System.Collections.Generic.List<(Vector3D Way, double Off)>();
            var sum = new Vector3D(0, 0, 0);
            for (var i = _u0; i <= _u1 - du; i++)
            {
                for (var j = _v0; j <= _v1 - dv; j++)
                {
                    var step = P(i + du, j + dv) - P(i, j);
                    var length = step.Magnitude;
                    var (w, x) = (_at[i][j][3], _at[i + du][j + dv][3]);
                    var off = w == x ? 0 : System.Math.Abs(x - w) * Across / System.Math.Min(w, x);
                    off += length > 1e-9 * Across ? 4 * _rounding : 0;
                    if (length <= 1e-9 * Across && off <= 1e-9 * Across)
                    {
                        continue;
                    }

                    var way = off < length ? step * (1 / length) : new Vector3D(0, 0, 0);
                    steps.Add((way, off < length ? System.Math.Asin(off / length) : System.Math.PI));
                    sum += way;
                }
            }

            return steps.Count == 0 ? null : Unit(sum) is not { } axis ? new Cone(new Vector3D(1, 0, 0), System.Math.PI)
                : new Cone(axis, steps.Max(s => System.Math.Acos(System.Math.Clamp(axis.Dot(s.Way), -1, 1)) + s.Off));
        }

        /// <summary>The pieces of this one that cover the rectangle round two of them, or null where one of those proves nothing already.</summary>
        public System.Collections.Generic.List<Piece>? Between(Piece a, Piece b)
        {
            var found = new System.Collections.Generic.List<Piece>();
            return Cover(Round(a, b), piece =>
            {
                found.Add(piece);
                return Apart([piece]);
            }, null) ? found : null;
        }

        /// <summary>Whether all of the rectangle round two pieces is within so small a place, halving what is in the way of saying.</summary>
        public bool Together(Piece a, Piece b, double within, System.Action<Piece> halve) =>
            Cover(Round(a, b), piece => piece.Across <= within && (piece._centre - a._centre).Magnitude <= within, piece =>
            {
                if (piece.Across <= within / 4)
                {
                    return false;
                }

                halve(piece);
                return true;
            });

        private static (double U0, double U1, double V0, double V1) Round(Piece a, Piece b)
        {
            var ((a0, a1, a2, a3), (b0, b1, b2, b3)) = (a.Range, b.Range);
            return (System.Math.Min(a0, b0), System.Math.Max(a1, b1), System.Math.Min(a2, b2), System.Math.Max(a3, b3));
        }

        // Asks of each of the largest pieces within a rectangle, and of those across its edge that aren't halved (unless `halve` does it);
        // false as soon as one says no.
        private bool Cover((double U0, double U1, double V0, double V1) of, System.Func<Piece, bool> ask, System.Func<Piece, bool>? halve)
        {
            var (u0, u1, v0, v1) = Range;
            if (u1 <= of.U0 || u0 >= of.U1 || v1 <= of.V0 || v0 >= of.V1)
            {
                return true;
            }

            var inside = u0 >= of.U0 && u1 <= of.U1 && v0 >= of.V0 && v1 <= of.V1;
            return inside || (Halves is null && halve?.Invoke(this) != true) ? ask(this) : Halves!.Value.First.Cover(of, ask, halve) && Halves!.Value.Second.Cover(of, ask, halve);
        }

        /// <summary>
        /// Whether one of its edges is proved to go through another piece. The edge is as near the line between its ends as its control points
        /// are; the other lies as near a flat shape of four sides as its are. The line goes from one side of the flat shape to the other,
        /// further than both, and passes it further in from its sides than both can stray while it does.
        /// </summary>
        public bool Through(Piece other)
        {
            Point3D[] sides = [other.P(other._u0, other._v0), other.P(other._u1, other._v0), other.P(other._u1, other._v1), other.P(other._u0, other._v1)];
            if (Unit((sides[2] - sides[0]).Cross(sides[3] - sides[1])) is not { } up)
            {
                return false;
            }

            var on = sides[0] + (((sides[1] - sides[0]) + (sides[2] - sides[0]) + (sides[3] - sides[0])) * 0.25);
            // How far the other strays: off the plane, and at its edges off the lines between its corners.
            var flat = 0.0;
            for (var i = other._u0; i <= other._u1; i++)
            {
                for (var j = other._v0; j <= other._v1; j++)
                {
                    flat = System.Math.Max(flat, System.Math.Abs((other.P(i, j) - on).Dot(up)));
                }
            }

            if (flat > 0.2 * other.Across)
            {
                return false;
            }

            var stray = System.Math.Max(System.Math.Max(other.Bow(0, 0), other.Bow(0, 1)), System.Math.Max(other.Bow(1, 0), other.Bow(1, 1)));
            for (var n = 0; n < 4; n++)
            {
                var (alongU, end) = (n / 2, n % 2);
                var (a, b) = alongU == 1 ? (P(_u0, end == 0 ? _v0 : _v1), P(_u1, end == 0 ? _v0 : _v1)) : (P(end == 0 ? _u0 : _u1, _v0), P(end == 0 ? _u0 : _u1, _v1));
                var (from, to) = ((a - on).Dot(up), (b - on).Dot(up));
                if (from * to >= 0)
                {
                    continue;
                }

                var bow = Bow(alongU, end);
                var hair = (1e-12 * (Across + other.Across)) + (4 * (_rounding + other._rounding));
                if (System.Math.Min(System.Math.Abs(from), System.Math.Abs(to)) <= flat + bow + hair)
                {
                    continue;
                }

                var at = a + ((b - a) * (from / (from - to)));
                var clear = stray + bow + ((flat + bow) * (b - a).Magnitude / System.Math.Abs(from - to)) + hair;
                // In from every side by more than that: the sides go round the middle one way.
                if (Enumerable.Range(0, 4).All(k => Unit(sides[(k + 1) % 4] - sides[k]) is { } side && up.Cross(side).Dot(at - sides[k]) > clear))
                {
                    return true;
                }
            }

            return false;
        }

        // How far an edge strays from the line between its ends: along U or V, at the first end of the other or the last.
        private double Bow(int alongU, int end)
        {
            var most = 0.0;
            if (alongU == 1)
            {
                var j = end == 0 ? _v0 : _v1;
                for (var i = _u0 + 1; i < _u1; i++)
                {
                    most = System.Math.Max(most, Off(P(i, j), P(_u0, j), P(_u1, j)));
                }
            }
            else
            {
                var i = end == 0 ? _u0 : _u1;
                for (var j = _v0 + 1; j < _v1; j++)
                {
                    most = System.Math.Max(most, Off(P(i, j), P(i, _v0), P(i, _v1)));
                }
            }

            return most;
        }

        /// <summary>Whether it is inside a trimmed face's outline: null where the outline crosses it, or comes as near as its places may be off.</summary>
        public bool? Within(System.Collections.Generic.IReadOnlyList<((double U, double V) A, (double U, double V) B)> outline)
        {
            if (!_within.Known)
            {
                const double near = 0.004;
                var (u0, u1, v0, v1) = Range;
                var (u, v) = ((u0 + u1) / 2, (v0 + v1) / 2);
                var (halfU, halfV) = (((u1 - u0) / 2) + near, ((v1 - v0) / 2) + near);
                var crossed = false;
                var inside = false;
                foreach (var ((au, av), (bu, bv)) in outline)
                {
                    // A line meets a box unless one of three ways parts them: across, up, and square to the line.
                    var (cu, cv, du, dv) = (((au + bu) / 2) - u, ((av + bv) / 2) - v, System.Math.Abs(bu - au) / 2, System.Math.Abs(bv - av) / 2);
                    crossed |= System.Math.Abs(cu) <= halfU + du && System.Math.Abs(cv) <= halfV + dv &&
                               System.Math.Abs((cu * (bv - av)) - (cv * (bu - au))) <= (halfU * System.Math.Abs(bv - av)) + (halfV * System.Math.Abs(bu - au));
                    inside ^= av > v != bv > v && u < au + ((v - av) / (bv - av) * (bu - au));
                }

                _within = (true, crossed ? null : inside);
            }

            return _within.Within;
        }

        // How far a point is from the line between two others.
        private static double Off(Point3D p, Point3D a, Point3D b)
        {
            var (line, from) = (b - a, p - a);
            var length = line.Dot(line);
            return (from - (line * (length > 0 ? System.Math.Clamp(from.Dot(line) / length, 0, 1) : 0))).Magnitude;
        }

        private static Vector3D? Unit(Vector3D v) => v.Magnitude is > 0 and var length ? v * (1 / length) : null;
    }
    // </exported>
}
