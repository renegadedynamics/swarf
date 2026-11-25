using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// How a drawing's closed paths stand to one another, worked out before anything is handed to Kerf (C28): which are the
/// same path drawn twice, which touch, which lie inside which and which cross, each by points of one tested against the
/// other with a tolerance, so a path that shares an edge with another is never taken as inside it or crossing it. Every
/// test is counted against the planner's bound.
/// </summary>
public static partial class DrawingSketch
{
    /// <summary>Points this close to a path are on it.</summary>
    private const double On = 1e-6;

    /// <summary>How one closed path stands to another: apart, touching (boundaries meeting, insides apart), inside it,
    /// holding it, or crossing it (each has points inside the other and outside it).</summary>
    private enum Rel
    {
        Apart,
        Touch,
        Inside,
        Holds,
        Cross,
    }

    /// <summary>Every pair of closed paths whose boxes meet, and how they stand, from either one's side.</summary>
    private sealed class Relations
    {
        private readonly Dictionary<(int, int), (Rel Rel, bool Touching)> _pairs = [];
        private readonly Dictionary<int, List<int>> _near = [];

        public void Set(int a, int b, Rel rel, bool touching)
        {
            if (rel == Rel.Apart)
            {
                return;
            }

            _pairs[(Math.Min(a, b), Math.Max(a, b))] = (a < b ? rel : Flip(rel), touching);
            Near(a).Add(b);
            Near(b).Add(a);
        }

        private List<int> Near(int a) => _near.TryGetValue(a, out var list) ? list : _near[a] = [];

        /// <summary>The paths that stand in any way but apart from one.</summary>
        public IReadOnlyList<int> Of(int a) => _near.GetValueOrDefault(a) ?? (IReadOnlyList<int>)[];

        /// <summary>How <paramref name="a"/> stands to <paramref name="b"/>: inside means a is inside b.</summary>
        public (Rel Rel, bool Touching) Get(int a, int b)
        {
            if (!_pairs.TryGetValue((Math.Min(a, b), Math.Max(a, b)), out var r))
            {
                return (Rel.Apart, false);
            }

            return a < b ? r : (Flip(r.Rel), r.Touching);
        }

        public IEnumerable<(int A, int B, Rel Rel, bool Touching)> All => _pairs.Select(p => (p.Key.Item1, p.Key.Item2, p.Value.Rel, p.Value.Touching));

        private static Rel Flip(Rel r) => r switch { Rel.Inside => Rel.Holds, Rel.Holds => Rel.Inside, _ => r };
    }

    /// <summary>A closed path's segments in a grid, for finding which are near a point and how often it is wound round.</summary>
    private sealed class LoopIndex
    {
        private readonly IReadOnlyList<P2> _p;
        private readonly Box _box;
        private readonly int _k;
        private readonly double _cw, _ch;
        private readonly List<int>[]? _cells;

        public LoopIndex(IReadOnlyList<P2> polygon, Box box)
        {
            (_p, _box) = (polygon, box);
            if (polygon.Count <= 32)
            {
                _k = 1;
                (_cw, _ch) = (1, 1);
                return;
            }

            _k = Math.Clamp((int)Math.Sqrt(polygon.Count), 1, 256);
            (_cw, _ch) = (Math.Max((box.MaxX - box.MinX) / _k, 1e-12), Math.Max((box.MaxY - box.MinY) / _k, 1e-12));
            _cells = new List<int>[_k * _k];
            for (var i = 0; i < polygon.Count; i++)
            {
                var (a, b) = (polygon[i], polygon[(i + 1) % polygon.Count]);
                for (var x = Col(Math.Min(a.X, b.X)); x <= Col(Math.Max(a.X, b.X)); x++)
                {
                    for (var y = Row(Math.Min(a.Y, b.Y)); y <= Row(Math.Max(a.Y, b.Y)); y++)
                    {
                        (_cells[(y * _k) + x] ??= []).Add(i);
                    }
                }
            }
        }

        private int Col(double x) => Math.Clamp((int)Math.Floor((x - _box.MinX) / _cw), 0, _k - 1);

        private int Row(double y) => Math.Clamp((int)Math.Floor((y - _box.MinY) / _ch), 0, _k - 1);

        private IEnumerable<int> Segments(int x0, int x1, int y0, int y1)
        {
            if (_cells is null)
            {
                for (var i = 0; i < _p.Count; i++)
                {
                    yield return i;
                }

                yield break;
            }

            for (var y = y0; y <= y1; y++)
            {
                for (var x = x0; x <= x1; x++)
                {
                    foreach (var i in _cells[(y * _k) + x] ?? [])
                    {
                        yield return i;
                    }
                }
            }
        }

        /// <summary>Whether a point is on the path, within <see cref="On"/>.</summary>
        public bool Touches(P2 p, Work work)
        {
            if (p.X < _box.MinX - On || p.X > _box.MaxX + On || p.Y < _box.MinY - On || p.Y > _box.MaxY + On)
            {
                return false;
            }

            foreach (var i in Segments(Col(p.X - On), Col(p.X + On), Row(p.Y - On), Row(p.Y + On)))
            {
                work.Add();
                if (Distance(p, _p[i], _p[(i + 1) % _p.Count]) <= On)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>How many times the path winds round a point off it, counter-clockwise positive: the sides crossing the
        /// ray to its right, each counted once, in the cell where it crosses the point's row.</summary>
        public int Winding(P2 p, Work work)
        {
            if (p.Y < _box.MinY || p.Y > _box.MaxY || p.X > _box.MaxX)
            {
                return 0;
            }

            var w = 0;
            if (_cells is null)
            {
                for (var i = 0; i < _p.Count; i++)
                {
                    work.Add();
                    w += Crossing(i, p, out _);
                }

                return w;
            }

            var row = Row(p.Y);
            for (var x = Col(p.X); x < _k; x++)
            {
                foreach (var i in _cells[(row * _k) + x] ?? [])
                {
                    work.Add();
                    var c = Crossing(i, p, out var at);
                    if (c != 0 && Col(at) == x)
                    {
                        w += c;
                    }
                }
            }

            return w;
        }

        // Whether side i crosses the ray to the right of a point, upwards (+1) or downwards (−1), and where.
        private int Crossing(int i, P2 p, out double at)
        {
            var (a, b) = (_p[i], _p[(i + 1) % _p.Count]);
            at = 0;
            var up = a.Y <= p.Y && b.Y > p.Y;
            if (!up && !(a.Y > p.Y && b.Y <= p.Y))
            {
                return 0;
            }

            at = a.X + ((p.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y));
            return at > p.X ? (up ? 1 : -1) : 0;
        }
    }

    private static double Distance(P2 p, P2 a, P2 b)
    {
        var ab = b - a;
        var l = (ab.X * ab.X) + (ab.Y * ab.Y);
        var t = l == 0 ? 0 : Math.Clamp((((p.X - a.X) * ab.X) + ((p.Y - a.Y) * ab.Y)) / l, 0, 1);
        return (p - (a + (t * ab))).Length;
    }

    // The points of a path's outline tested against another: its corners and the middles of its sides.
    private static IEnumerable<P2> TestPoints(IReadOnlyList<P2> outline)
    {
        for (var i = 0; i < outline.Count; i++)
        {
            yield return outline[i];
            yield return 0.5 * (outline[i] + outline[(i + 1) % outline.Count]);
        }
    }

    // How one closed path stands to another, by its points and the other's: a path's points all on or inside the other,
    // one inside, is inside it; points inside and outside, it crosses; points only on and outside, from both sides, touch.
    private static (Rel Rel, bool Touching) Relate(Loop a, LoopIndex ia, Loop b, LoopIndex ib, Work work)
    {
        var (ai, ao, an) = Classify(a.Outline, ib, work);
        if (ai > 0 && ao > 0)
        {
            return (Rel.Cross, true);
        }

        var (bi, bo, bn) = Classify(b.Outline, ia, work);
        if (bi > 0 && bo > 0)
        {
            return (Rel.Cross, true);
        }

        var touching = an > 0 || bn > 0;
        if (ai > 0 && bi > 0)
        {
            return (Rel.Cross, true); // each has points inside the other: overlapping
        }

        if (ai > 0)
        {
            return (Rel.Inside, touching);
        }

        if (bi > 0)
        {
            return (Rel.Holds, touching);
        }

        if (ao == 0 && bo == 0)
        {
            return (Rel.Cross, true); // every point of each on the other: the same path, not taken as one
        }

        return touching ? (Rel.Touch, true) : (Rel.Apart, false);
    }

    private static (int In, int Out, int On) Classify(IReadOnlyList<P2> outline, LoopIndex other, Work work)
    {
        var (i, o, n) = (0, 0, 0);
        foreach (var p in TestPoints(outline))
        {
            if (other.Touches(p, work))
            {
                n++;
            }
            else if (other.Winding(p, work) != 0)
            {
                i++;
            }
            else
            {
                o++;
            }

            if (i > 0 && o > 0)
            {
                break;
            }
        }

        return (i, o, n);
    }

    // How every pair of live closed paths whose boxes meet stands, those found crossing already among them.
    private static (Relations Relations, Dictionary<int, LoopIndex> Index) Related(List<Loop> loops, IReadOnlyCollection<int> live, IReadOnlySet<(int A, int B)> crossing, Work work)
    {
        var relations = new Relations();
        var index = new Dictionary<int, LoopIndex>();
        LoopIndex Ix(int i) => index.TryGetValue(i, out var x) ? x : index[i] = new LoopIndex(loops[i].Outline, loops[i].Box);
        foreach (var (a, b) in crossing)
        {
            relations.Set(a, b, Rel.Cross, true);
        }

        var among = live.ToList();
        if (among.Count < 2)
        {
            return (relations, index);
        }

        var grid = new Grid<int>([.. among.Select(i => Inflated(loops[i].Box))], among, work);
        foreach (var a in among)
        {
            foreach (var b in grid.Near(Inflated(loops[a].Box)))
            {
                work.Add();
                if (b <= a || crossing.Contains((a, b)) || !Inflated(loops[a].Box).Meets(loops[b].Box))
                {
                    continue;
                }

                var (rel, touching) = Relate(loops[a], Ix(a), loops[b], Ix(b), work);
                relations.Set(a, b, rel, touching);
            }
        }

        return (relations, index);
    }

    private static Box Inflated(Box b) => new(b.MinX - On, b.MinY - On, b.MaxX + On, b.MaxY + On);

    // ----- The same path drawn twice

    // The distance from a point to a piece: exact for a line, by search along it for a curve.
    private static double Distance(P2 p, Piece piece)
    {
        if (piece is LinePiece l)
        {
            return Distance(p, l.From, l.To);
        }

        const int n = 64;
        var (best, at) = (double.MaxValue, 0.0);
        for (var k = 0; k <= n; k++)
        {
            var d = (piece.Along((double)k / n) - p).Length;
            if (d < best)
            {
                (best, at) = (d, (double)k / n);
            }
        }

        // Golden-section search either side of the nearest sample.
        var (lo, hi) = (Math.Max(0, at - (1.0 / n)), Math.Min(1, at + (1.0 / n)));
        const double g = 0.6180339887498949;
        var (x1, x2) = (hi - (g * (hi - lo)), lo + (g * (hi - lo)));
        var (f1, f2) = ((piece.Along(x1) - p).Length, (piece.Along(x2) - p).Length);
        for (var k = 0; k < 60; k++)
        {
            if (f1 < f2)
            {
                (hi, x2, f2) = (x2, x1, f1);
                x1 = hi - (g * (hi - lo));
                f1 = (piece.Along(x1) - p).Length;
            }
            else
            {
                (lo, x1, f1) = (x1, x2, f2);
                x2 = lo + (g * (hi - lo));
                f2 = (piece.Along(x2) - p).Length;
            }
        }

        return Math.Min(best, Math.Min(f1, f2));
    }

    // A box round a piece (its control points' for a curve, which hold it).
    private static Box BoxOf(Piece piece) => piece switch
    {
        LinePiece l => Box.Of([l.From, l.To]),
        BezierPiece b => Box.Of(b.Points),
        SplinePiece s => Box.Of(s.Control),
        ConicPiece c => new Box(c.Centre.X - c.Major, c.Centre.Y - c.Major, c.Centre.X + c.Major, c.Centre.Y + c.Major),
        _ => Box.Of([piece.Start, piece.End]),
    };

    // Whether every point along each run of pieces is on the other: the same curve, whatever its direction, its start, or
    // how it is cut into pieces.
    private static bool Coincide(IReadOnlyList<Piece> a, IReadOnlyList<Piece> b, Work work) => AllOn(a, b, work) && AllOn(b, a, work);

    private static bool AllOn(IReadOnlyList<Piece> of, IReadOnlyList<Piece> on, Work work)
    {
        var boxes = on.Select(p => Inflated(BoxOf(p))).ToList();
        var grid = new Grid<int>(boxes, Enumerable.Range(0, on.Count), work);
        foreach (var piece in of)
        {
            var steps = piece is LinePiece ? 2 : 8;
            for (var k = 0; k <= steps; k++)
            {
                var p = piece.Along((double)k / steps);
                var near = false;
                foreach (var j in grid.Near(new Box(p.X, p.Y, p.X, p.Y)))
                {
                    work.Add(on[j] is LinePiece ? 1 : 200);
                    if (boxes[j].Holds(p) && Distance(p, on[j]) <= On)
                    {
                        near = true;
                        break;
                    }
                }

                if (!near)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // Candidates for being the same path: those whose boxes and sizes agree, found by their boxes' corners in a hash.
    private static IEnumerable<(int A, int B)> Alike(IReadOnlyList<Box> boxes, Work work)
    {
        const double cell = 0.05;
        (long, long) Key(Box b) => ((long)Math.Floor(b.MinX / cell), (long)Math.Floor(b.MinY / cell));
        var cells = new Dictionary<(long, long), List<int>>();
        for (var i = 0; i < boxes.Count; i++)
        {
            var (x, y) = Key(boxes[i]);
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    foreach (var j in cells.GetValueOrDefault((x + dx, y + dy)) ?? [])
                    {
                        work.Add();
                        var (a, b) = (boxes[j], boxes[i]);
                        var tol = Math.Min(cell, (1e-3 * Math.Max(a.MaxX - a.MinX, a.MaxY - a.MinY)) + On);
                        if (Math.Abs(a.MinX - b.MinX) <= tol && Math.Abs(a.MinY - b.MinY) <= tol && Math.Abs(a.MaxX - b.MaxX) <= tol && Math.Abs(a.MaxY - b.MaxY) <= tol)
                        {
                            yield return (j, i);
                        }
                    }
                }
            }

            (cells.TryGetValue((x, y), out var list) ? list : cells[(x, y)] = []).Add(i);
        }
    }

    // Closed paths drawn twice taken once: of one filled shape, its turns kept, so the fill rule paints as the file does;
    // of different shapes, or outlines, the later dropped. How many were dropped.
    private static int Deduplicated(List<Loop> loops, Work work)
    {
        var gone = new bool[loops.Count];
        var dropped = 0;
        foreach (var (a, b) in Alike([.. loops.Select(l => l.Box)], work).ToList())
        {
            if (gone[a] || gone[b])
            {
                continue;
            }

            var (la, lb) = (loops[a], loops[b]);
            if (la.Filled != lb.Filled || Math.Abs(Math.Abs(la.SignedArea) - Math.Abs(lb.SignedArea)) > (0.02 * Math.Abs(la.SignedArea)) + 1e-9 ||
                !Coincide(la.Pieces, lb.Pieces, work))
            {
                continue;
            }

            gone[b] = true;
            dropped++;
            if (la.Filled && la.Shape == lb.Shape)
            {
                loops[a] = la with { Times = la.Times + (Math.Sign(la.SignedArea) == Math.Sign(lb.SignedArea) ? lb.Times : -lb.Times), Copies = la.Copies + lb.Copies };
            }
        }

        for (var i = loops.Count - 1; i >= 0; i--)
        {
            if (gone[i])
            {
                loops.RemoveAt(i);
            }
        }

        return dropped;
    }

    // Open paths (and construction lines) drawn twice taken once; how many were dropped.
    private static int DeduplicatedLines(List<IReadOnlyList<Piece>> paths, Work work)
    {
        var boxes = paths.Select(p => Box.Of(p.SelectMany(q => new[] { q.Start, q.End, q.Along(0.5) }))).ToList();
        var gone = new bool[paths.Count];
        var dropped = 0;
        foreach (var (a, b) in Alike(boxes, work).ToList())
        {
            if (!gone[a] && !gone[b] && Coincide(paths[a], paths[b], work))
            {
                gone[b] = true;
                dropped++;
            }
        }

        for (var i = paths.Count - 1; i >= 0; i--)
        {
            if (gone[i])
            {
                paths.RemoveAt(i);
            }
        }

        return dropped;
    }

    // ----- The check behind every drawing: no face overlaps another

    /// <summary>
    /// How much of some faces' area is covered twice: the sum of their areas less the area of their union (by Kerf's union,
    /// in pairs). Zero for faces that only touch.
    /// </summary>
    internal static double Overlap(IReadOnlyList<Shape> faces, CancellationToken cancellationToken, ImportCounts? counts = null)
    {
        if (faces.Count < 2)
        {
            return 0;
        }

        var sum = faces.Sum(f => new Sketch([f]).Area);
        var union = Balanced(faces, cancellationToken, counts).Sum(f => new Sketch([f]).Area);
        var overlap = sum - union;
        return overlap > (1e-7 * sum) + 1e-9 ? overlap : 0;
    }

    /// <summary>Faces united in pairs, then pairs of those, and so on: each union small, so many faces that meet in a chain
    /// or a grid unite in about as many steps as there are faces (measured: 300 circles in a chain 0.6 s, 476 squares of a
    /// grid touching 0.3 s), where one at a time each union grows with all before it. The faces of the union.</summary>
    private static IReadOnlyList<Shape> Balanced(IReadOnlyList<Shape> faces, CancellationToken cancellationToken, ImportCounts? counts)
    {
        var level = faces.Select(f => new Sketch([f])).ToList();
        while (level.Count > 1)
        {
            var next = new List<Sketch>();
            for (var i = 0; i < level.Count; i += 2)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (i + 1 < level.Count)
                {
                    if (counts is not null)
                    {
                        counts.KerfCalls++;
                    }

                    next.Add(Warned.Kept(level[i].Add(level[i + 1])).Value);
                }
                else
                {
                    next.Add(level[i]);
                }
            }

            level = next;
        }

        return [.. level[0].Faces().Select(f => (Shape)f)];
    }
}
