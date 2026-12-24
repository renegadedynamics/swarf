using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// A loft's sides, followed from section to section for what it did (<see cref="LoftFound"/>): by which edge meets which at a
/// corner, never by looking near and far for one, as a loft along a centreline has edges across it where its bends begin, and one of
/// many corners has too many to search.
/// <para>
/// Kerf makes a loft's sides on one parameter that runs along it: 0 at the first section, 1 at the last, and the same at each section between
/// for every side and every hole (measured on Kerf 0.13.0; where it isn't so, the section is looked for on that side alone). So the places
/// of the sections are found once, and each side is asked only whether it is there.
/// </para>
/// </summary>
internal sealed class LoftSides
{
    // How near a section a place must be to be on it: Kerf makes a loft's edges to a ten-millionth of a millimetre, and fits a
    // section it brings on to a face to a millionth of its size.
    private const double On = 1e-4;

    // How many places are looked at between two sections. A smooth loft's side is one bow there, whose top is missed by less than
    // a thousandth of its height.
    private const int Between = 48;

    private readonly bool _closed;
    private readonly Action _check;
    private readonly List<Line> _edges = [];
    private readonly List<int>[] _at; // the edges at each corner
    private readonly List<int>[] _on; // the sections each corner is on
    private readonly List<Side> _faces = [];
    private readonly Lazy<List<Chain>> _chains;
    private readonly Lazy<List<Strip>> _strips;

    // Where along the sides' parameter each stop is, once found on one side.
    private double[]? _stops;

    /// <param name="made">The loft.</param>
    /// <param name="sections">Its sections.</param>
    /// <param name="closed">Whether they are joined in a ring.</param>
    /// <param name="check">Called between pieces of the work, each far shorter than anyone would notice; it ends the work by throwing.</param>
    public LoftSides(ModelShape made, IReadOnlyList<Shape> sections, bool closed, Action check)
    {
        _closed = closed;
        _check = check;
        Sections = [.. sections.Select(s => new LoftSection(s, check))];
        var corners = new Corners();
        var known = new Dictionary<Edge, int>(ShapeComparer<Edge>.Same);
        foreach (var edge in made.Edges())
        {
            check();
            var curve = edge.AsCurve();
            var (from, to) = (curve.Range.Minimum, curve.Range.Maximum);
            var (a, middle, b) = (curve.Evaluate(from), curve.Evaluate((from + to) / 2), curve.Evaluate(to));
            if (a.DistanceTo(b) <= On && a.DistanceTo(middle) <= On)
            {
                continue; // the nothing a side ends in at a point
            }

            known[edge] = _edges.Count;
            _edges.Add(new Line(edge.GeometryKind == GeometryKind.Line, curve.Evaluate, from, to, corners.Of(a), corners.Of(b), middle));
        }

        _at = [.. Enumerable.Range(0, corners.Count).Select(_ => new List<int>())];
        foreach (var (n, edge) in _edges.Index())
        {
            _at[edge.A].Add(n);
            if (edge.B != edge.A)
            {
                _at[edge.B].Add(n);
            }
        }

        _on = [.. Enumerable.Range(0, corners.Count).Select(c => Enumerable.Range(0, Sections.Count).Where(s => Sections[s].Near(corners[c])).ToList())];
        foreach (var edge in _edges)
        {
            check();
            edge.Own = _on[edge.A].Any(s => Sections[s].Point is null && _on[edge.B].Contains(s) && Sections[s].Near(edge.Middle) &&
                Sections[s].Near(edge.At(edge.From + (edge.To - edge.From) * 0.21)));
        }

        foreach (var face in made.Faces())
        {
            check();
            var side = new Side(face, [.. face.Edges().Select(e => known.GetValueOrDefault(e, -1)).Where(n => n >= 0).Distinct()]);
            // An end cap has only the section's own edges round it.
            if (side.Edges.Any(n => !_edges[n].Own))
            {
                side.Edges.ForEach(n => _edges[n].Faces.Add(_faces.Count));
                _faces.Add(side);
            }
        }

        _chains = new(Follow);
        _strips = new(Strips);
    }

    public IReadOnlyList<LoftSection> Sections { get; }

    // The sections in the order they are passed: in a ring, the first again at the end.
    private int Stops => Sections.Count + (_closed ? 1 : 0);

    private LoftSection Stop(int n) => Sections[n % Sections.Count];

    // ----- The joins

    /// <summary>Every line the sections are joined along. Throws where one can't be followed from a section to a section, or doesn't
    /// pass each between: a line that isn't the loft's would be worse than none.</summary>
    public List<LoftJoin> Joins() => [.. _chains.Value.Select(c =>
    {
        _check();
        List<Point3D> at = [.. Passed(c).Select(p => p.At)]; // first, as it may turn the line round
        return new LoftJoin(c.Drawn(Sections.Count), at);
    })];

    // Each line along the loft: an edge from a corner on a section, and at each corner after it the edge straight across, which is
    // the one no side has both of. So an edge across the loft, where a bend of the centreline begins, is never turned along, nor a section's own.
    private List<Chain> Follow()
    {
        var chains = new List<Chain>();
        var used = new bool[_edges.Count];
        // From the first section's corners before the rest: a line that begins part-way along begins at a section too.
        foreach (var start in Enumerable.Range(0, _edges.Count).Where(n => !_edges[n].Own).OrderBy(n => Math.Min(First(_edges[n].A), First(_edges[n].B))))
        {
            if (used[start] || Math.Min(First(_edges[start].A), First(_edges[start].B)) == int.MaxValue)
            {
                continue; // across the loft at a bend: no section has a corner of it
            }

            var edge = _edges[start];
            used[start] = true;
            var forwards = First(edge.A) <= First(edge.B);
            var (tail, head) = forwards ? (edge.A, edge.B) : (edge.B, edge.A);
            var chain = new Chain();
            chain.Pieces.Add((edge, forwards));
            chain.Corners.AddRange([tail, head]);
            Run(start, head, chain.Pieces.Add, chain.Corners.Add);
            Run(start, tail, piece => chain.Pieces.Insert(0, (piece.Edge, !piece.Forwards)), c => chain.Corners.Insert(0, c));
            if (_on[chain.Corners[0]].Count == 0 || _on[chain.Corners[^1]].Count == 0)
            {
                throw new InvalidOperationException("A line along the loft doesn't end at a section.");
            }

            chains.Add(chain);
        }

        return chains;

        int First(int corner) => _on[corner].Count == 0 ? int.MaxValue : _on[corner][0];

        void Run(int from, int corner, Action<(Line Edge, bool Forwards)> add, Action<int> pass)
        {
            while (!Ends(corner))
            {
                var ahead = _at[corner].Where(n => n != from && !used[n] && !_edges[n].Own && !_edges[n].Faces.Intersect(_edges[from].Faces).Any()).ToList();
                if (ahead is not [var next])
                {
                    return;
                }

                used[next] = true;
                var forwards = _edges[next].A == corner;
                corner = forwards ? _edges[next].B : _edges[next].A;
                add((_edges[next], forwards));
                pass(corner);
                from = next;
            }
        }
    }

    // Nothing runs on past the first section or the last; a ring is once round.
    private bool Ends(int corner) => _on[corner].Contains(0) || !_closed && _on[corner].Contains(Sections.Count - 1);

    // Where a line passes each section, in order, with the stop it is of: read the way it was followed, or the other.
    private List<(int Stop, Point3D At)> Passed(Chain chain)
    {
        if (chain.Passed is { } known)
        {
            return known;
        }

        _check();
        if (Walked(chain) is not { } passed)
        {
            chain.Turn();
            passed = Walked(chain) ?? throw new InvalidOperationException("A line along the loft misses a section.");
        }

        return chain.Passed = passed;
    }

    private List<(int Stop, Point3D At)>? Walked(Chain chain)
    {
        var (next, last) = (_on[chain.Corners[0]][0], _on[chain.Corners[^1]] is var ends && _closed && ends.Contains(0) ? Sections.Count : ends[^1]);
        var passed = new List<(int Stop, Point3D At)>();
        for (var n = 0; n < chain.Corners.Count; n++)
        {
            // At a corner, by the edge before it or the one after.
            var (edge, forwards) = chain.Pieces[Math.Min(n, chain.Pieces.Count - 1)];
            if (next <= last && _on[chain.Corners[n]].Contains(next % Sections.Count) && (next < Sections.Count || n > 0))
            {
                passed.Add((next++, edge.At(n < chain.Pieces.Count == forwards ? edge.From : edge.To)));
            }

            // Within one edge: the sections a smooth loft's side goes through with no corner there.
            var after = forwards ? edge.From : edge.To;
            while (n < chain.Pieces.Count && next < last && Find(edge.At, after, forwards ? edge.To : edge.From, next) is { } at)
            {
                passed.Add((next++, edge.At(at)));
                after = at;
            }
        }

        return next == last + 1 && passed.Count > 1 ? passed : null;
    }

    // Where along a line a stop is, between two shares of its way but at neither: where the stop is on every side, if it is there on this one, or looked for.
    private double? Find(Func<double, Point3D> at, double from, double to, int stop)
    {
        var (low, high) = (Math.Min(from, to), Math.Max(from, to));
        var edge = (high - low) * 1e-9;
        if (_stops is { } stops && !double.IsNaN(stops[stop]) && stops[stop] > low + edge && stops[stop] < high - edge && Stop(stop).Near(at(stops[stop])))
        {
            return stops[stop];
        }

        return Stop(stop).Crossed(at, from, to).Cast<double?>().FirstOrDefault(t => t > low + edge && t < high - edge);
    }

    // ----- The sides

    // The curved sides, each followed from where it starts to where it ends: at a bend of the centreline a side is cut across, and carries on.
    private List<Strip> Strips()
    {
        var pieces = new List<Piece>();
        foreach (var (n, side) in _faces.Index())
        {
            if (side.Face.AsSurface() is BSplineSurface or BezierSurface)
            {
                var surface = side.Face.AsSurface();
                if (!side.Face.UVBounds().TryGetValue(out var bounds))
                {
                    throw new InvalidOperationException("A side of the loft has no bounds.");
                }

                pieces.Add(new Piece(n, surface, bounds.Item1, bounds.Item2));
            }
        }

        // The piece that carries another on starts where that ends, by the parameter and by both corners.
        var corners = new Corners();
        var starts = new Dictionary<(int, int), Piece>();
        foreach (var piece in pieces.Where(p => p.V.Minimum > 1e-9))
        {
            starts[(corners.Of(piece.At(0, piece.V.Minimum)), corners.Of(piece.At(1, piece.V.Minimum)))] = piece;
        }

        var strips = new List<Strip>();
        var carried = new HashSet<Piece>();
        foreach (var piece in pieces.OrderBy(p => p.V.Minimum))
        {
            if (!carried.Add(piece))
            {
                continue;
            }

            var strip = new List<Piece> { piece };
            while (starts.TryGetValue((corners.Of(strip[^1].At(0, strip[^1].V.Maximum)), corners.Of(strip[^1].At(1, strip[^1].V.Maximum))), out var next) &&
                   Math.Abs(next.V.Minimum - strip[^1].V.Maximum) < 1e-9 && carried.Add(next))
            {
                strip.Add(next);
            }

            strips.Add(new Strip(strip));
        }

        foreach (var strip in strips)
        {
            Place(strip);
        }

        return strips;
    }

    // Finds where each stop is along a side: where it was on the last, or, for the first and for one that differs, by looking.
    private void Place(Strip strip)
    {
        _check();
        var places = Enumerable.Repeat(double.NaN, Stops).ToArray();
        var (low, high) = (strip.From, strip.To);
        const double inside = 0.37; // along no line of a side's own
        if (_stops is { } stops && Enumerable.Range(0, Stops).All(n => stops[n] < low - 1e-9 || stops[n] > high + 1e-9 || Stop(n).Holds(strip.At(inside, stops[n]))))
        {
            strip.Places = [.. stops.Select(v => v < low - 1e-9 || v > high + 1e-9 ? double.NaN : v)];
            return;
        }

        // A straight loft's sides run each from one section to the next.
        var (starting, ending) = (strip.At(inside, low), strip.At(inside, high));
        for (var n = 0; n + 1 < Stops; n++)
        {
            foreach (var (a, b, from, to) in new[] { (starting, ending, low, high), (ending, starting, high, low) })
            {
                if (Stop(n).Near(a) && Stop(n + 1).Near(b))
                {
                    (places[n], places[n + 1]) = (from, to);
                    strip.Places = places;
                    if (Stops == 2 && from < to)
                    {
                        _stops ??= places;
                    }

                    return;
                }
            }
        }

        var after = low;
        for (var n = 0; n < Stops; n++)
        {
            if (n == 0 && Stop(0).Near(starting))
            {
                places[0] = low;
            }
            else if (n == Stops - 1 && Stop(n).Near(ending))
            {
                places[n] = high;
            }
            else if (Stop(n).Crossed(v => strip.At(inside, v), after, high).Cast<double?>().FirstOrDefault(v => v > after) is { } at)
            {
                (places[n], after) = (at, at);
            }
        }

        strip.Places = places;
        if (!places.Any(double.IsNaN))
        {
            _stops = places;
        }
    }

    // ----- What is measured on them

    /// <summary>
    /// The furthest any side goes past the two sections it is between, sideways and past either's plane: null where a stretch couldn't be
    /// followed on every side, as a figure for the rest alone would read as the whole loft's.
    /// </summary>
    public ((double Far, int Stretch) Across, (double Far, int Section) Along)? Past()
    {
        var (across, along) = ((Far: 0.0, Stretch: 0), (Far: 0.0, Section: 0));
        // Kerf makes a smooth loft's sides no other way than these.
        if (Stops < 2 || _faces.Any(f => f.Face.AsSurface() is not (BSplineSurface or BezierSurface or PlaneSurface)))
        {
            return null;
        }

        // Fewer lines up each of many sides, which are the nearer to flat for it.
        var columns = _faces.Count > 60 ? 3 : 8;
        // A flat side goes no further than its edges, which are its neighbours' too; were every side flat, nothing would.
        foreach (var strip in _strips.Value)
        {
            for (var n = 0; n + 1 < Stops; n++)
            {
                if (double.IsNaN(strip.Places[n]) || double.IsNaN(strip.Places[n + 1]))
                {
                    if (_strips.Value.All(s => double.IsNaN(s.Places[n]) || double.IsNaN(s.Places[n + 1])) || strip.Covers(n))
                    {
                        return null;
                    }

                    continue;
                }

                var way = Sections[n + 1].Centre - Sections[n].Centre;
                var up = Sections[n].Facing ?? Sections[n + 1].Facing ?? way;
                up *= (up.Dot(way) < 0 ? -1 : 1) / Math.Max(up.Magnitude, 1e-300);
                Vector3D Seen(Vector3D v) => way.Magnitude < 1e-9 ? v : v - way * (v.Dot(way) / way.Dot(way));
                for (var c = 0; c <= columns; c++)
                {
                    _check();
                    var u = (double)c / columns;
                    var (from, to) = (strip.At(u, strip.Places[n]), strip.At(u, strip.Places[n + 1]));
                    var chord = Seen(to - from);
                    for (var k = 1; k < Between; k++)
                    {
                        var place = strip.At(u, strip.Places[n] + (strip.Places[n + 1] - strip.Places[n]) * k / Between);
                        var p = Seen(place - from);
                        var share = chord.Dot(chord) < 1e-18 ? 0 : Math.Clamp(p.Dot(chord) / chord.Dot(chord), 0, 1);
                        across = Most(across, (p - chord * share).Magnitude, n);
                        along = Most(Most(along, (from - place).Dot(up), n), (place - to).Dot(up), n + 1);
                    }
                }
            }
        }

        return (across, along);

        static (double, int) Most((double Far, int Where) most, double far, int where) => far > most.Far ? (far, where) : most;
    }

    /// <summary>
    /// How far the sides turn from each section to the next, about the middles of the places they run between, for the outline and for each
    /// hole, as the least and the most any line of them turns (a line turned the other way is under nought): null for one that couldn't be followed. Nothing for a stretch to or from a point, where there is no way round to be turned.
    /// </summary>
    public List<(int Stretch, bool Hole, (double Least, double Most)? Degrees)> Turns()
    {
        var turns = new List<(int, bool, (double, double)?)>();
        foreach (var round in Rounds())
        {
            var curved = _strips.Value.Where(s => round.Contains(s.Pieces[0].Face)).ToList();
            var others = round.Where(f => _faces[f].Face.AsSurface() is not (BSplineSurface or BezierSurface)).ToList();
            // A cone or a cylinder is a circle carried on to a circle, whose lines run straight up it.
            var circles = round.All(f => _faces[f].Face.GeometryKind is GeometryKind.Cone or GeometryKind.Cylinder);
            var hole = _chains.Value.Where(c => c.Pieces[0].Edge.Faces.Any(round.Contains)).Select(Passed)
                .Any(c => Stop(c[0].Stop).Point is null ? Stop(c[0].Stop).InHole(c[0].At) : Stop(c[^1].Stop).InHole(c[^1].At));
            for (var n = 0; n + 1 < Stops; n++)
            {
                if (Stop(n).Point is not null || Stop(n + 1).Point is not null)
                {
                    continue;
                }

                var runs = new List<Run>();
                foreach (var strip in curved.Where(s => !double.IsNaN(s.Places[n]) && !double.IsNaN(s.Places[n + 1])))
                {
                    _check();
                    var (a, b) = (strip.Places[n], strip.Places[n + 1]);
                    Runs(runs, u => strip.At(u, a), u => strip.At(u, b), u => strip.At(u, a + (b - a) * 0.02), u => strip.At(u, b - (b - a) * 0.02));
                }

                // A flat side, or a corner's piece of a cone, between its two edges along the loft.
                foreach (var side in others)
                {
                    _check();
                    if (_faces[side].Edges.Select(e => _edges[e]).Where(e => !e.Own).Select(e => Running(e, n)).ToList() is [{ } one, { } other])
                    {
                        Runs(runs, u => one.From + (other.From - one.From) * u, u => one.To + (other.To - one.To) * u);
                    }
                }

                turns.Add((n, hole, circles ? (0, 0) : Turn(runs, Stop(n).Facing, Stop(n + 1).Facing)));
            }
        }

        return turns;

        // An edge the way it runs from one section to the next, if it does.
        (Point3D From, Point3D To)? Running(Line edge, int n)
        {
            var next = (n + 1) % Sections.Count;
            var (a, b) = (edge.At(edge.From), edge.At(edge.To));
            return _on[edge.A].Contains(n) && _on[edge.B].Contains(next) ? (a, b) : _on[edge.B].Contains(n) && _on[edge.A].Contains(next) ? (b, a) : null;
        }

        // Lines up a side, each with how much of each section it stands for, so that a section's middle is its own outline's, however many pieces
        // the sides are made in, or wherever their places crowd together.
        static void Runs(List<Run> runs, Func<double, Point3D> from, Func<double, Point3D> to, Func<double, Point3D>? leaving = null, Func<double, Point3D>? arriving = null)
        {
            const int lines = 32;
            for (var k = 0; k < lines; k++)
            {
                var (low, u, high) = ((double)k / lines, (k + 0.5) / lines, (k + 1.0) / lines);
                var (a, b) = (from(u), to(u));
                runs.Add(new Run(a, leaving?.Invoke(u) ?? b, arriving?.Invoke(u) ?? a, b, from(low).DistanceTo(from(high)), to(low).DistanceTo(to(high))));
            }
        }
    }

    // One line of a side between two sections, which way it leaves the one and arrives at the other, and how much of each it stands for.
    private readonly record struct Run(Point3D From, Point3D Leaving, Point3D Arriving, Point3D To, double Starts, double Ends);

    // The least and the most the lines between two sections turn about the sections' middles, the second section stood square with the first by the
    // least tilt that does it. Null with too few to say, or where the loft comes right back round on itself, which is no one tilt.
    private static (double Least, double Most)? Turn(List<Run> runs, Vector3D? facing, Vector3D? next)
    {
        var (starts, ends) = (runs.Sum(r => r.Starts), runs.Sum(r => r.Ends));
        if (starts < 1e-12 || ends < 1e-12)
        {
            return null;
        }

        var origin = runs[0].From;
        Point3D Middle(Func<Run, Point3D> place, bool end) => origin + runs.Aggregate(new Vector3D(0, 0, 0), (sum, r) => sum + (place(r) - origin) * (end ? r.Ends / ends : r.Starts / starts));
        var (from, to) = (Middle(r => r.From, false), Middle(r => r.To, true));
        var way = to - from;
        // Which way a section faces is by the way to the other, but where that runs along it, as round a half turn, by the way its sides go there:
        // they alone may set off backwards, where a weight swings them. One in no one plane, a surface's straight line, is turned about the way.
        Vector3D Up(Vector3D? plane, Vector3D sides)
        {
            var up = plane ?? way;
            up *= 1 / Math.Max(up.Magnitude, 1e-300);
            return up.Dot(Math.Abs(up.Dot(way)) > 0.1 * way.Magnitude ? way : sides) < 0 ? up * -1 : up;
        }

        var leaves = Up(facing, Middle(r => r.Leaving, false) - from);
        var arrives = Up(next, to - Middle(r => r.Arriving, true));
        var (axis, cosine) = (arrives.Cross(leaves), arrives.Dot(leaves));
        if (cosine < -0.999)
        {
            return null;
        }

        Vector3D Stood(Vector3D v) => v * cosine + axis.Cross(v) + axis * (axis.Dot(v) / (1 + cosine));
        var turns = runs.Select(r => (A: r.From - from, B: Stood(r.To - to))).Where(r => r.A.Magnitude > 1e-9 && r.B.Magnitude > 1e-9) // the middle itself turns no way
            .Select(r => Math.Atan2(r.A.Cross(r.B).Dot(leaves), r.A.Dot(r.B)) * 180 / Math.PI).ToList();
        if (turns.Count == 0)
        {
            return null;
        }

        // Turned half-way round, the lines are told one way or the other by a rounding: all one way.
        if (turns.Max() > 179 && turns.Min() < -179)
        {
            turns = [.. turns.Select(t => t < -179 ? t + 360 : t)];
        }

        return (turns.Min(), turns.Max());
    }

    // The sides that go round together: the outline's, and each hole's, which meet one another only at the ends' caps.
    private List<HashSet<int>> Rounds()
    {
        var rounds = new List<HashSet<int>>();
        var seen = new HashSet<int>();
        foreach (var start in Enumerable.Range(0, _faces.Count))
        {
            if (!seen.Add(start))
            {
                continue;
            }

            var round = new HashSet<int> { start };
            var ahead = new Stack<int>([start]);
            while (ahead.TryPop(out var face))
            {
                foreach (var next in _faces[face].Edges.SelectMany(e => _edges[e].Faces).Where(seen.Add))
                {
                    round.Add(next);
                    ahead.Push(next);
                }
            }

            rounds.Add(round);
        }

        return rounds;
    }

    // ----- What they are made of

    private sealed record Line(bool Straight, Func<double, Point3D> At, double From, double To, int A, int B, Point3D Middle)
    {
        /// <summary>Whether it is a section's own, or a part of it.</summary>
        public bool Own { get; set; }

        /// <summary>The sides it is an edge of.</summary>
        public List<int> Faces { get; } = [];
    }

    private sealed record Side(Face Face, List<int> Edges);

    // Edges end to end, and the corners between, one more than they are.
    private sealed class Chain
    {
        public List<(Line Edge, bool Forwards)> Pieces { get; private set; } = [];
        public List<int> Corners { get; } = [];

        /// <summary>Where it passes each section, once found.</summary>
        public List<(int Stop, Point3D At)>? Passed { get; set; }

        public void Turn()
        {
            Pieces = [.. Pieces.AsEnumerable().Reverse().Select(p => (p.Edge, !p.Forwards))];
            Corners.Reverse();
        }

        /// <summary>It as places to draw straight between: two for a straight edge, enough for a curved one that its bends show.</summary>
        public List<Point3D> Drawn(int sections)
        {
            var count = Math.Max(8, Math.Max(24, 8 * sections) / Pieces.Count);
            var places = new List<Point3D>();
            foreach (var (edge, forwards) in Pieces)
            {
                var steps = edge.Straight ? 1 : count;
                for (var k = places.Count == 0 ? 0 : 1; k <= steps; k++)
                {
                    var share = (double)(forwards ? k : steps - k) / steps;
                    places.Add(edge.At(edge.From + (edge.To - edge.From) * share));
                }
            }

            return places;
        }
    }

    private sealed record Piece(int Face, Surface Surface, Interval U, Interval V)
    {
        public Point3D At(double u, double v) => Surface.Evaluate(U.Minimum + U.Length * u, v);
    }

    private sealed class Strip(List<Piece> pieces)
    {
        public List<Piece> Pieces => pieces;
        public double From => pieces[0].V.Minimum;
        public double To => pieces[^1].V.Maximum;

        /// <summary>Where along it each stop is; not a number for one it doesn't pass.</summary>
        public double[] Places { get; set; } = [];

        /// <summary>Whether it passes a section before a stretch and one after, so must pass that stretch too.</summary>
        public bool Covers(int stretch) => Places.Take(stretch + 1).Any(double.IsFinite) && Places.Skip(stretch + 1).Any(double.IsFinite);

        public Point3D At(double u, double v) => (pieces.Count == 1 ? pieces[0] : pieces.Find(p => v <= p.V.Maximum) ?? pieces[^1]).At(u, v);
    }

    /// <summary>Places told apart: each a number, the same for any within <see cref="On"/> of it.</summary>
    private sealed class Corners
    {
        private const double Cell = 8 * On;
        private readonly List<Point3D> _places = [];
        private readonly Dictionary<(long, long, long), List<int>> _cells = [];

        public int Count => _places.Count;

        public Point3D this[int n] => _places[n];

        public int Of(Point3D p)
        {
            static long Of(double x) => (long)Math.Floor(x / Cell);
            var (x, y, z) = (Of(p.X), Of(p.Y), Of(p.Z));
            for (var n = 0; n < 27; n++)
            {
                if (_cells.TryGetValue((x + n % 3 - 1, y + n / 3 % 3 - 1, z + n / 9 - 1), out var near))
                {
                    foreach (var known in near)
                    {
                        if (_places[known].DistanceTo(p) <= On)
                        {
                            return known;
                        }
                    }
                }
            }

            _places.Add(p);
            (_cells.TryGetValue((x, y, z), out var cell) ? cell : _cells[(x, y, z)] = []).Add(_places.Count - 1);
            return _places.Count - 1;
        }
    }
}
