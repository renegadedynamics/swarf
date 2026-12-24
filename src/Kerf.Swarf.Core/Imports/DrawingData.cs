using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using static System.FormattableString;

namespace Kerf.Swarf.Core.Imports;

/// <summary>A point of a drawing, in millimetres on its plane, Y up.</summary>
public readonly record struct P2(double X, double Y)
{
    public static P2 operator +(P2 a, P2 b) => new(a.X + b.X, a.Y + b.Y);
    public static P2 operator -(P2 a, P2 b) => new(a.X - b.X, a.Y - b.Y);
    public static P2 operator *(double k, P2 a) => new(k * a.X, k * a.Y);

    public double Length => Math.Sqrt((X * X) + (Y * Y));

    public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y);

    public Point3D To3D() => new(X, Y, 0);
}

/// <summary>One piece of a drawing's path, kept as the kind of curve the file has where Kerf has that kind too.</summary>
public abstract record Piece
{
    public abstract P2 Start { get; }

    public abstract P2 End { get; }

    /// <summary>Points along it, for telling which closed path is inside which: not what is built.</summary>
    public abstract IEnumerable<P2> Sample(int n);

    /// <summary>The point a fraction of the way along it, from its start (0) to its end (1), as the path runs.</summary>
    public abstract P2 Along(double s);
}

public sealed record LinePiece(P2 From, P2 To) : Piece
{
    public override P2 Start => From;
    public override P2 End => To;
    public override IEnumerable<P2> Sample(int n) => [From];
    public override P2 Along(double s) => From + (s * (To - From));
}

/// <summary>A Bézier curve of any degree by its control points (SVG's quadratic and cubic), exact in Kerf.</summary>
public sealed record BezierPiece(IReadOnlyList<P2> Points) : Piece
{
    public override P2 Start => Points[0];
    public override P2 End => Points[^1];

    public P2 At(double t)
    {
        var p = Points.ToArray();
        for (var k = p.Length - 1; k > 0; k--)
        {
            for (var i = 0; i < k; i++)
            {
                p[i] = ((1 - t) * p[i]) + (t * p[i + 1]);
            }
        }

        return p[0];
    }

    public override IEnumerable<P2> Sample(int n) => Enumerable.Range(0, n).Select(i => At((double)i / n));
    public override P2 Along(double s) => At(s);
}

/// <summary>
/// An arc of an ellipse (a circle where the radii are equal) by its centre, its major axis's direction (a unit vector), its
/// radii (<paramref name="Major"/> at least <paramref name="Minor"/>), and the angles of its parameter in radians it spans,
/// counter-clockwise in its own frame (Y the major axis turned a quarter left), <paramref name="To"/> past
/// <paramref name="From"/>. <paramref name="Backwards"/>: the path runs along it from <paramref name="To"/> to
/// <paramref name="From"/>, clockwise.
/// </summary>
public sealed record ConicPiece(P2 Centre, P2 Axis, double Major, double Minor, double From, double To, bool Backwards = false) : Piece
{
    public P2 At(double t)
    {
        var y = new P2(-Axis.Y, Axis.X);
        return Centre + (Major * Math.Cos(t) * Axis) + (Minor * Math.Sin(t) * y);
    }

    public bool Whole => To - From >= (2 * Math.PI) - 1e-12;

    public override P2 Start => Backwards ? At(To) : At(From);
    public override P2 End => Backwards ? At(From) : At(To);
    public override P2 Along(double s) => Backwards ? At(To - (s * (To - From))) : At(From + (s * (To - From)));

    public override IEnumerable<P2> Sample(int n)
    {
        var points = Enumerable.Range(0, n).Select(i => At(From + ((To - From) * i / n))).ToList();
        if (Backwards)
        {
            points.Add(At(To));
            points.Reverse();
            points.RemoveAt(points.Count - 1);
        }

        return points;
    }
}

/// <summary>A B-spline by its control points, knots (each written as many times as its multiplicity), degree and weights.</summary>
public sealed record SplinePiece(IReadOnlyList<P2> Control, IReadOnlyList<double> Knots, int Degree, IReadOnlyList<double>? Weights) : Piece
{
    public override P2 Start => At(Knots[Degree]);
    public override P2 End => At(Knots[^(Degree + 1)]);
    public override P2 Along(double s) => At(Knots[Degree] + (s * (Knots[^(Degree + 1)] - Knots[Degree])));

    /// <summary>A point of it by de Boor's rule, its weights applied.</summary>
    public P2 At(double u)
    {
        var p = Degree;
        var span = p;
        while (span < Control.Count - 1 && u >= Knots[span + 1])
        {
            span++;
        }

        var d = new (double X, double Y, double W)[p + 1];
        for (var j = 0; j <= p; j++)
        {
            var w = Weights?[span - p + j] ?? 1;
            var c = Control[span - p + j];
            d[j] = (c.X * w, c.Y * w, w);
        }

        for (var r = 1; r <= p; r++)
        {
            for (var j = p; j >= r; j--)
            {
                var i = span - p + j;
                var den = Knots[i + p - r + 1] - Knots[i];
                var a = den == 0 ? 0 : (u - Knots[i]) / den;
                d[j] = (((1 - a) * d[j - 1].X) + (a * d[j].X), ((1 - a) * d[j - 1].Y) + (a * d[j].Y), ((1 - a) * d[j - 1].W) + (a * d[j].W));
            }
        }

        return new P2(d[p].X / d[p].W, d[p].Y / d[p].W);
    }

    public override IEnumerable<P2> Sample(int n)
    {
        var (u0, u1) = (Knots[Degree], Knots[^(Degree + 1)]);
        var count = Math.Max(n, Control.Count * 4);
        return Enumerable.Range(0, count).Select(i => At(u0 + ((u1 - u0) * i / count)));
    }
}

/// <summary>
/// One path of a drawing: pieces end to end, closed or not; the shape of the file it is of (an SVG element, by its place;
/// −1 for a DXF's, whose entities are each their own), whether that shape is filled (an SVG shape with a fill: what it
/// paints is its face) or an outline (no fill: a cutter's line), and its fill rule.
/// </summary>
public sealed record DrawnPath(IReadOnlyList<Piece> Pieces, bool Closed)
{
    public int Shape { get; init; } = -1;

    public bool Filled { get; init; }

    public bool EvenOdd { get; init; }
}

/// <summary>
/// What a drawing file (SVG, DXF) holds, as Swarf reads it: its paths in millimetres, Y up; the unit it was in and how that
/// was known; and what was left out, approximated or said, by kind and count, so nothing is quietly dropped.
/// </summary>
public sealed class DrawingData
{
    public List<DrawnPath> Paths { get; } = [];

    /// <summary>What was left out, by kind as a maker reads it ("text", "images"), and how many.</summary>
    public SortedDictionary<string, int> LeftOut { get; } = new(StringComparer.Ordinal);

    /// <summary>Other notes: each a warning with its own code.</summary>
    public List<Notice> Notes { get; } = [];

    /// <summary>The unit it was in, as the maker reads it, and how that was known.</summary>
    public string Unit { get; set; } = "millimetres";

    public void Leave(string kind, int n = 1) => LeftOut[kind] = LeftOut.GetValueOrDefault(kind) + n;

    /// <summary>How many pieces in all.</summary>
    public int Pieces => Paths.Sum(p => p.Pieces.Count);
}


/// <summary>
/// A drawing made a sketch (the roadmap's "SVG and DXF into sketches"; C28), each curve the kind it was. Two meanings,
/// as the file has them:
/// <list type="bullet">
/// <item><b>What an SVG paints</b> (a shape with a fill, as SVG's default is): each shape's area by its own fill rule
/// (nonzero unless it says evenodd), a path crossing itself or its own subpaths resolved by that rule, and every painted
/// shape united where they overlap. An open subpath of a filled shape is closed for filling, as SVG paints it, and said.</item>
/// <item><b>What a cutter reads</b> (a DXF, and an SVG shape with no fill, drawn as lines alone): closed loops nest
/// even-odd, a loop inside another a hole, one inside that a face again; loops that cross each other are each a face of
/// their own, said; a loop crossing itself is split where it crosses, said.</item>
/// </list>
/// A path whose ends almost meet is left open and said, with the gap. The node's sketch and its exported C# are both made
/// from one plan (<see cref="Plan"/>), so they can't differ. Everything Kerf does here that can't be stopped once begun
/// (making a loop's wire and face, finding regions, uniting faces) is bounded first, so each call is short: see the limits.
/// </summary>
public static partial class DrawingSketch
{
    /// <summary>The most pieces a drawing may have: a logo of 2,000 Béziers is a hundredth of it.</summary>
    public const int MaxPieces = 200_000;

    /// <summary>The most straight lines round one loop: built as Kerf's polygon, in linear time, but its face takes Kerf
    /// longer than linear (measured: 4,000 lines 0.7 s, 10,000 2.6 s, 20,000 8.8 s), so past this it is refused, saying so
    /// (docs/kerf-requests.md 41).</summary>
    public const int MaxLoopLines = 6_000;

    /// <summary>The most pieces round one loop with curves in it: Kerf joins them into a wire in quadratic time (1,000 pieces
    /// 0.2 s, 4,000 1 s, 10,000 12 s), so past this it is refused, saying so.</summary>
    public const int MaxLoopCurves = 3_000;

    /// <summary>The most pieces in the paths Kerf must find regions of (a filled shape crossing itself, an outline crossing
    /// itself): its regions take it longer than linear (docs/kerf-requests.md 35).</summary>
    public const int MaxRegionPieces = 2_000;

    /// <summary>The most crossings among the curves of one shape Kerf finds the regions of: its time and memory follow the
    /// crossings, not the pieces (measured: 1,700 crossings 0.5 s, 3,500 1.0 s, 4,800 1.0 s and 83 MB, each region then
    /// classified), so a shape past this is refused, counted cheaply before anything is handed to Kerf.</summary>
    public const int MaxRegionCrossings = 3_000;

    /// <summary>The most such crossings in the whole drawing, every shape's together: about two seconds of Kerf's work.</summary>
    public const int MaxDrawingCrossings = 6_000;

    /// <summary>The most crossings of any kind in the whole drawing, between shapes as well as within one: those between
    /// filled shapes are where Kerf's unions work, and those between outlines where its regions do. Thousands of
    /// overlapping circles are refused on this before any comparison more is made.</summary>
    public const int MaxAllCrossings = 12_000;

    /// <summary>The most faces whose overlap the check behind every import measures in one cluster (it unites them).</summary>
    public const int MaxUnited = 2_000;

    /// <summary>
    /// What uniting a shape costs, by what it is made of, in microseconds a piece: the cost of uniting is the shapes'
    /// pieces, not their count, and differs by kind. Measured (Release, warm, this machine, 22 November 2026), each shape in
    /// a chain or a grid overlapping or touching its neighbours, 600 of them: a square of four lines along X and Y 0.45 to
    /// 0.5 ms (its unions merge into long straight sides), a hexagon of six lines at a slant 2.9 ms, a circle (one curve)
    /// 1.9 ms, a closed shape of two Béziers 4.4 ms, a rectangle with rounded corners (four lines along X and Y, four arcs)
    /// 6.5 ms. Each weight is at or above what was measured, so the estimate is never short.
    /// </summary>
    public const long UnitingLineAlong = 120, UnitingLine = 500, UnitingConic = 1_900, UnitingCurve = 2_200;

    /// <summary>The most a drawing's uniting may be estimated to cost (<see cref="UnitingLine"/> and the rest), every
    /// piece's together, in microseconds: about two and a half seconds. A chain of 1,000 circles comes in (1.9 s estimated,
    /// about 2 s); 2,000 don't; a QR code of 77 × 77 modules as separate squares does.</summary>
    public const long MaxUnitingCost = 2_500_000;

    /// <summary>The most comparisons Swarf's own finding of crossings, nesting and overlaps may make (pairs of segments,
    /// points against outlines, places in its grids): about a second, so a drawing whose curves are all tangled together is
    /// refused in that time, not worked on for minutes.</summary>
    public const long MaxWork = 40_000_000;

    /// <summary>What the faces of a drawing are made from (the import's Faces from).</summary>
    public enum FacesFrom
    {
        /// <summary>What it fills, where it fills anything, its outlines with no fill then construction lines; its outlines,
        /// nesting even-odd, where it fills nothing.</summary>
        Automatic,

        /// <summary>What it fills alone: outlines with no fill are construction lines.</summary>
        Filled,

        /// <summary>Every closed outline, filled or not, nesting even-odd, as a cutter reads them.</summary>
        Outlines,
    }

    // Too much work to do in good time, said with what was too much: the drawing's refusal.
    private sealed class TooMuch(string said) : Exception(said)
    {
        /// <summary>Swarf's own words for what was too much (never Kerf's).</summary>
        public string Said { get; } = said;
    }

    // A counter of comparisons, which refuses past MaxWork and checks the token as it goes.
    private sealed class Work(CancellationToken cancellationToken)
    {
        private long _done;

        public long Done => _done;

        public void Add(long n = 1)
        {
            var before = _done;
            _done += n;
            if ((before >> 14) != (_done >> 14))
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (_done > MaxWork)
            {
                throw new TooMuch("its curves cross, overlap or lie inside one another so many times that Swarf can't work out its faces in good time");
            }
        }
    }

    /// <summary>Two ends this close are one point: a path ending there is closed.</summary>
    public const double Closes = 1e-6;

    /// <summary>Ends further apart than <see cref="Closes"/> but closer than this are a gap a maker likely meant closed:
    /// said, with the gap, and left open.</summary>
    public const double NearlyCloses = 0.05;

    /// <summary>How one face of the sketch is made, so the node and the exported C# make it alike.</summary>
    public abstract record Recipe;

    /// <summary>A face of a loop, less the loops given as its holes.</summary>
    public sealed record FaceOf(int Outer, IReadOnlyList<int> Holes) : Recipe;

    /// <summary>Which of Kerf's regions of some loops' curves are kept.</summary>
    public enum Keep
    {
        /// <summary>Where the loops' filled shape paints, by its fill rule.</summary>
        Painted,

        /// <summary>Inside an odd number of the <see cref="RegionsOf.Levels"/>: outlines nesting even-odd, where outlines
        /// that cross one another are one level, cut where they cross, and a hole may touch its outline.</summary>
        Levels,

        /// <summary>Every one: the areas open curves enclose where they branch, more than two meeting at a point, so they
        /// close no path of their own (a sketch's Every region of them).</summary>
        Every,
    }

    /// <summary>The faces Kerf's regions of some loops' curves give, by their places in its list.</summary>
    public sealed record RegionsOf(IReadOnlyList<int> Loops, Keep Keep = Keep.Painted) : Recipe
    {
        /// <summary>For <see cref="Keep.Every"/>, a point where its open curves branch: what is said of it.</summary>
        public P2 At { get; init; }

        /// <summary>For <see cref="Keep.Levels"/>, the loops in levels: a region is inside a level where it is inside any of
        /// its loops. The first is the outermost.</summary>
        public IReadOnlyList<IReadOnlyList<int>> Levels { get; init; } = [];
    }

    /// <summary>Faces united into one.</summary>
    public sealed record United(IReadOnlyList<Recipe> Parts) : Recipe;

    /// <summary>
    /// What a drawing makes: its loops (each a closed run of pieces), how each face is made of them, its open curves, the
    /// warnings, or why nothing can be made.
    /// </summary>
    public sealed record Planned(IReadOnlyList<IReadOnlyList<Piece>> Loops, IReadOnlyList<Recipe> Faces, IReadOnlyList<IReadOnlyList<Piece>> Open,
                                 IReadOnlyList<IReadOnlyList<Piece>> Construction, IReadOnlyList<Notice> Warnings, ErrorValue? Problem)
    {
        /// <summary>Each loop's meaning: whether its shape is filled, by which rule, its outline as sampled, and how many
        /// times it counts (its copies' turns for nonzero, its copies for even-odd, as one drawn twice was taken once).</summary>
        public IReadOnlyList<(bool Filled, bool EvenOdd, IReadOnlyList<P2> Outline, int Turns, int Copies)> Rules { get; init; } = [];

        /// <summary>Pairs of faces (by their places in <see cref="Faces"/>) that might overlap, by how their paths stand:
        /// checked once they are made, and said if they do (the drawing's invariant: no face overlaps another).</summary>
        public IReadOnlyList<(int A, int B)> Suspects { get; init; } = [];

        /// <summary>What was left out, by kind and count: the file's own, as read, and what planning left out (an arc too
        /// short for Kerf whose chord is shorter than a path closes by). Planning tallies its own, never changing the drawing,
        /// so planning a drawing twice (Make editable plans, then builds) counts each once.</summary>
        public IReadOnlyDictionary<string, int> LeftOut { get; init; } = new SortedDictionary<string, int>(StringComparer.Ordinal);
    }

    private sealed record Loop(IReadOnlyList<Piece> Pieces, IReadOnlyList<P2> Outline, double SignedArea, Box Box, int Shape, bool Filled, bool EvenOdd)
    {
        public bool LinesOnly => Pieces.All(p => p is LinePiece);

        /// <summary>How many times it counts its own way round, its copies together (a subpath of a filled shape drawn twice:
        /// twice the same way round 2, once each way 0): what the nonzero rule counts, times its own turn.</summary>
        public int Times { get; init; }

        /// <summary>How many times it was drawn: what the even-odd rule counts.</summary>
        public int Copies { get; init; } = 1;
    }

    private readonly record struct Box(double MinX, double MinY, double MaxX, double MaxY)
    {
        public static Box Of(IEnumerable<P2> points)
        {
            double a = double.MaxValue, b = double.MaxValue, c = double.MinValue, d = double.MinValue;
            foreach (var p in points)
            {
                (a, b, c, d) = (Math.Min(a, p.X), Math.Min(b, p.Y), Math.Max(c, p.X), Math.Max(d, p.Y));
            }

            return new Box(a, b, c, d);
        }

        public bool Holds(P2 p) => p.X >= MinX && p.X <= MaxX && p.Y >= MinY && p.Y <= MaxY;

        public bool Meets(Box o) => MinX <= o.MaxX && o.MinX <= MaxX && MinY <= o.MaxY && o.MinY <= MaxY;
    }

    /// <summary>The plan of a drawing's sketch (see <see cref="Planned"/>).</summary>
    public static Planned Plan(DrawingData drawing, string name, CancellationToken cancellationToken = default, FacesFrom facesFrom = FacesFrom.Automatic, ImportCounts? counts = null)
    {
        var work = new Work(cancellationToken);
        try
        {
            return Planning(drawing, name, cancellationToken, facesFrom, work);
        }
        catch (TooMuch e)
        {
            return new Planned([], [], [], [], [], new ErrorValue("swarf.import-drawing-too-tangled", $"{name}: {e.Said}.")
            {
                Try = "Simplify the drawing in the program that made it (unite overlapping shapes, remove where a shape crosses itself), and import it again.",
            });
        }
        finally
        {
            if (counts is not null)
            {
                counts.Comparisons += work.Done;
            }
        }
    }

    private static Planned Planning(DrawingData drawing, string name, CancellationToken cancellationToken, FacesFrom facesFrom, Work work)
    {
        static Planned Fails(ErrorValue e) => new([], [], [], [], [], e);
        if (drawing.Pieces > MaxPieces)
        {
            return Fails(new ErrorValue("swarf.import-too-large", Invariant($"{name} has {drawing.Pieces:N0} curves, more than the {MaxPieces:N0} Swarf imports.")));
        }

        if (drawing.Paths.SelectMany(p => p.Pieces).Any(NotFinite))
        {
            return Fails(new ErrorValue("swarf.import-drawing-not-finite",
                $"{name} has points that aren't numbers (NaN or infinity), or are more than a kilometre away, so it can't be imported."));
        }

        var warnings = new List<Notice>(drawing.Notes);
        var leftOut = new SortedDictionary<string, int>(drawing.LeftOut, StringComparer.Ordinal);
        var loops = new List<Loop>();
        var open = new List<IReadOnlyList<Piece>>();
        var construction = new List<IReadOnlyList<Piece>>();
        var gaps = new List<double>();
        var closedForFill = 0;
        // Where a file fills anything, its faces are what it fills, and an outline with no fill (a cut line drawn round an
        // engraving) is a line, not an area: construction, never a face stacked on the painted one (C28).
        var anyFilled = drawing.Paths.Any(p => p.Filled);
        var outlinesAreLines = facesFrom == FacesFrom.Filled || facesFrom == FacesFrom.Automatic && anyFilled;
        var paths = facesFrom == FacesFrom.Outlines ? [.. drawing.Paths.Select(p => p with { Filled = false })] : drawing.Paths;
        foreach (var path in Chained(paths, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (path.Pieces.Count == 0)
            {
                continue;
            }

            if (!path.Filled && outlinesAreLines)
            {
                construction.Add([.. Joined(path.Pieces, path.Closed, leftOut)]);
                continue;
            }

            var gap = (path.Pieces[^1].End - path.Pieces[0].Start).Length;
            var isClosed = path.Closed || gap <= Closes;
            if (!isClosed && path.Filled && path.Pieces.Count > 0)
            {
                // SVG paints an open subpath of a filled shape as though closed.
                isClosed = true;
                closedForFill++;
            }
            else if (!isClosed && gap < NearlyCloses)
            {
                gaps.Add(gap);
            }

            var pieces = Joined(path.Pieces, isClosed, leftOut).ToList();
            if (pieces.Count == 0)
            {
                continue;
            }

            if (!isClosed)
            {
                open.Add(pieces);
                continue;
            }

            var outline = pieces.SelectMany(p => p.Sample(p is LinePiece ? 1 : 16)).ToList();
            var area = Area(outline);

            var lines = pieces.All(p => p is LinePiece);
            if (lines ? pieces.Count > MaxLoopLines : pieces.Count > MaxLoopCurves)
            {
                return Fails(new ErrorValue("swarf.import-drawing-outline-too-large",
                    Invariant($"{name} has an outline of {pieces.Count:N0} {(lines ? "straight lines" : "pieces with curves among them")}, more than the {(lines ? MaxLoopLines : MaxLoopCurves):N0} Kerf makes a face of in good time."))
                {
                    Try = "Simplify the outline in the program that made it (fewer points, or curves in place of many short lines), and import it again.",
                });
            }

            loops.Add(new Loop(pieces, outline, area, Box.Of(outline), path.Shape, path.Filled, path.EvenOdd) { Times = 1 });
        }

        // A closed path drawn twice (common in exported DXF and laser files) is one: kept once, said with the count, before
        // anything else is worked out, as two copies would otherwise be two faces stacked, twice the area.
        var duplicates = Deduplicated(loops, work);
        var lineDuplicates = DeduplicatedLines(open, work) + DeduplicatedLines(construction, work);

        // Which loops cross which, and which cross themselves: their outlines' segments in a grid, the crossings Kerf's regions
        // would face counted as they are found and refused past their limits before anything is handed to Kerf.
        var (crossPairs, selfCrossing, byGroup, pairCounts) = Crossings(loops, work);

        // A closed path of no signed area: a line drawn there and back encloses nothing, but a bow tie, crossing itself,
        // paints its two halves; so only one that doesn't cross itself is set aside (as an open curve, or for a filled
        // shape, as painting nothing).
        foreach (var flat in Enumerable.Range(0, loops.Count).Where(i => Math.Abs(loops[i].SignedArea) < 1e-12 && !selfCrossing.Contains(i)).Reverse().ToList())
        {
            if (!loops[flat].Filled)
            {
                // A line drawn twice, there and back, is joined into such a path: each of its pieces taken once, said.
                var once = new List<Piece>();
                foreach (var piece in loops[flat].Pieces)
                {
                    if (once.Any(q => Coincide([q], [piece], work)))
                    {
                        lineDuplicates++;
                    }
                    else
                    {
                        once.Add(piece);
                    }
                }

                open.Add(once);
            }

            loops[flat] = loops[flat] with { Pieces = [] };
        }

        var live = Enumerable.Range(0, loops.Count).Where(i => loops[i].Pieces.Count > 0).ToHashSet();

        // How every pair whose boxes meet stands: apart, touching, inside, or crossing (where a side runs along another's,
        // or a corner sits on it, as well as where they cross outright).
        var (relations, _) = Related(loops, live, crossPairs, work);
        var faces = new List<Recipe>();
        var crossedOutlines = 0;
        var splitOutlines = 0;

        // The smallest of some loops that holds each, by how they stand.
        Dictionary<int, int> Parents(IReadOnlyCollection<int> among)
        {
            var set = among as IReadOnlySet<int> ?? among.ToHashSet();
            var parent = among.ToDictionary(i => i, _ => -1);
            foreach (var i in among)
            {
                foreach (var j in relations.Of(i))
                {
                    work.Add();
                    if (set.Contains(j) && relations.Get(i, j).Rel == Rel.Inside && (parent[i] < 0 || Math.Abs(loops[j].SignedArea) < Math.Abs(loops[parent[i]].SignedArea)))
                    {
                        parent[i] = j;
                    }
                }
            }

            return parent;
        }

        bool Touching(int a, int b) => relations.Get(a, b) is { Touching: true } r && r.Rel != Rel.Apart;

        // ----- What a cutter reads: the loops of shapes with no fill, nesting even-odd.
        var outlineLoops = Enumerable.Range(0, loops.Count).Where(i => live.Contains(i) && !loops[i].Filled).ToList();
        var outlineSet = outlineLoops.ToHashSet();
        // Outlines that cross one another (or run along each other) are one unit, cut where they cross by Kerf's regions,
        // each piece a face; every other outline a unit of its own. Units nest even-odd.
        var units = new UnionFind(loops.Count);
        foreach (var (x, y, rel, _) in relations.All)
        {
            if (rel == Rel.Cross && outlineSet.Contains(x) && outlineSet.Contains(y))
            {
                units.Join(x, y);
            }
        }

        var unitLoops = outlineLoops.GroupBy(units.Find).ToDictionary(g => g.Key, g => g.ToList());
        var isCut = unitLoops.Where(u => u.Value.Count > 1 || selfCrossing.Contains(u.Value[0])).Select(u => u.Key).ToHashSet();
        var loopParent = Parents(outlineLoops);
        // A unit's parent: the unit of the smallest loop holding any of its loops, not itself.
        var unitParent = new Dictionary<int, int>();
        foreach (var (u, members) in unitLoops)
        {
            var best = -1;
            foreach (var i in members)
            {
                for (var j = loopParent[i]; j >= 0; j = loopParent[j])
                {
                    if (units.Find(j) != u)
                    {
                        if (best < 0 || Math.Abs(loops[j].SignedArea) < Math.Abs(loops[best].SignedArea))
                        {
                            best = j;
                        }

                        break;
                    }
                }
            }

            unitParent[u] = best < 0 ? -1 : units.Find(best);
        }

        var unitDepth = new Dictionary<int, int>();
        int UnitDepth(int u)
        {
            if (unitDepth.TryGetValue(u, out var d))
            {
                return d;
            }

            var chain = new List<int>();
            for (var v = u; v >= 0 && !unitDepth.ContainsKey(v) && chain.Count <= unitLoops.Count; v = unitParent[v])
            {
                chain.Add(v);
            }

            for (var k = chain.Count - 1; k >= 0; k--)
            {
                var up = unitParent[chain[k]];
                unitDepth[chain[k]] = up < 0 ? 0 : unitDepth.GetValueOrDefault(up, -1) + 1;
            }

            return unitDepth[u];
        }

        var unitChildren = unitLoops.Keys.Where(u => unitParent[u] >= 0).GroupBy(u => unitParent[u]).ToDictionary(g => g.Key, g => g.ToList());
        IEnumerable<int> Below(int u) => (unitChildren.GetValueOrDefault(u) ?? []).SelectMany(c => (IEnumerable<int>)[c, .. Below(c)]);
        // A unit with a cut unit among what it holds directly, at an even depth (a face), takes its holes with it into
        // Kerf's regions; a cut unit at an even depth with no face round it is regions of itself and all it holds.
        var families = new List<List<int>>();
        var inFamily = new HashSet<int>();
        foreach (var u in unitLoops.Keys.OrderBy(UnitDepth))
        {
            if (inFamily.Contains(u) || UnitDepth(u) % 2 != 0)
            {
                continue;
            }

            var kids = unitChildren.GetValueOrDefault(u) ?? [];
            List<int>? family = isCut.Contains(u) ? [u, .. Below(u)]
                : kids.Any(isCut.Contains) ? [u, .. kids, .. kids.Where(isCut.Contains).SelectMany(Below)]
                : null;
            if (family is not null)
            {
                families.Add(family);
                inFamily.UnionWith(family);
            }
        }

        foreach (var family in families)
        {
            var members = family.SelectMany(u => unitLoops[u]).ToList();
            var pieces = members.Sum(i => loops[i].Pieces.Count);
            if (pieces > MaxRegionPieces)
            {
                return Fails(TooManyForRegions(name, pieces));
            }

            var cutLoops = family.Where(isCut.Contains).SelectMany(u => unitLoops[u]).ToList();
            var crossings = cutLoops.Sum(i => byGroup.GetValueOrDefault(Group(loops, i))) +
                            cutLoops.SelectMany(i => cutLoops.Where(j => j > i).Select(j => pairCounts.GetValueOrDefault((i, j)))).Sum();
            if (crossings > MaxRegionCrossings)
            {
                // Outlines with no fill, cut apart where they cross: said as the drawing's outlines, not one shape's
                // curves (a grille of 40 thin rectangles crossing was "a shape whose curves cross 3,042 times").
                return Fails(cutLoops.Count > 1 ? OutlinesCrossTooOften(name, crossings) : TooManyCrossings(name, crossings));
            }

            splitOutlines += cutLoops.Count(selfCrossing.Contains);
            crossedOutlines += family.Where(isCut.Contains).Sum(u => unitLoops[u].Count > 1 ? unitLoops[u].Count : 0);
            faces.Add(new RegionsOf(members, Keep.Levels) { Levels = [.. family.Select(u => (IReadOnlyList<int>)unitLoops[u])] });
        }

        // The rest nest even-odd: a loop at an even depth a face, its children its holes; where a hole touches its outline
        // or another hole, the face is Kerf's regions of them, kept even-odd, as a face with holes touching isn't sound.
        foreach (var u in unitLoops.Keys.Where(u => !inFamily.Contains(u) && UnitDepth(u) % 2 == 0))
        {
            var i = unitLoops[u][0];
            var holes = (unitChildren.GetValueOrDefault(u) ?? []).Select(c => unitLoops[c][0]).ToList();
            var touches = holes.Any(h => Touching(h, i)) || holes.Any(h => relations.Of(h).Any(o => o != i && holes.Contains(o) && Touching(h, o)));
            faces.Add(touches && holes.Sum(h => loops[h].Pieces.Count) + loops[i].Pieces.Count <= MaxRegionPieces
                ? new RegionsOf([i, .. holes], Keep.Levels) { Levels = [[i], .. holes.Select(h => (IReadOnlyList<int>)[h])] }
                : new FaceOf(i, holes));
        }

        // ----- What an SVG paints: each filled shape by its fill rule, then the painted faces united where they meet.
        var painted = new List<Recipe>();
        foreach (var shape in Enumerable.Range(0, loops.Count).Where(i => live.Contains(i) && loops[i].Filled).GroupBy(i => loops[i].Shape))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var own = shape.ToList();
            var ownSet = own.ToHashSet();
            var evenOdd = loops[own[0]].EvenOdd;
            var parent = Parents(own);
            // Its subpaths crossing, or one inside another touching it: Kerf's regions of them all, kept by the fill rule.
            var tangled = own.Any(selfCrossing.Contains) ||
                          own.Any(i => relations.Of(i).Any(j => ownSet.Contains(j) && relations.Get(i, j).Rel == Rel.Cross)) ||
                          own.Any(i => parent[i] >= 0 && Touching(i, parent[i]));
            var paints = new Dictionary<int, bool>();
            if (!tangled)
            {
                // The region inside each loop and outside its children: painted where its winding (each loop's turns, round
                // it and every loop round it) isn't zero, or for even-odd, where it is inside an odd number of copies.
                foreach (var i in own)
                {
                    var (turns, copies) = (0, 0);
                    for (var j = i; j >= 0; j = parent[j])
                    {
                        (turns, copies) = (turns + (Math.Sign(loops[j].SignedArea) * loops[j].Times), copies + loops[j].Copies);
                    }

                    paints[i] = evenOdd ? copies % 2 == 1 : turns != 0;
                }

                // A painted region whose parent's isn't is a face; its holes the first unpainted loops below it, through any
                // painted ones (a subpath that changes nothing of what is painted is no edge of it).
                var kids = own.Where(i => parent[i] >= 0).GroupBy(i => parent[i]).ToDictionary(g => g.Key, g => g.ToList());
                var made = new List<FaceOf>();
                foreach (var i in own.Where(i => paints[i] && (parent[i] < 0 || !paints[parent[i]])))
                {
                    var holes = new List<int>();
                    var stack = new Stack<int>(kids.GetValueOrDefault(i) ?? []);
                    while (stack.TryPop(out var c))
                    {
                        if (!paints[c])
                        {
                            holes.Add(c);
                        }
                        else
                        {
                            foreach (var g in kids.GetValueOrDefault(c) ?? [])
                            {
                                stack.Push(g);
                            }
                        }
                    }

                    made.Add(new FaceOf(i, holes));
                }

                // Holes that touch each other make no sound face: then its regions, as for a tangled shape.
                tangled = made.Any(f => f.Holes.Any(h => relations.Of(h).Any(o => o != h && f.Holes.Contains(o) && Touching(h, o))));
                if (!tangled)
                {
                    painted.AddRange(made);
                    continue;
                }
            }

            var count = own.Sum(i => loops[i].Pieces.Count);
            if (count > MaxRegionPieces)
            {
                return Fails(TooManyForRegions(name, count));
            }

            if (byGroup.GetValueOrDefault(Group(loops, own[0])) > MaxRegionCrossings)
            {
                return Fails(TooManyCrossings(name, byGroup[Group(loops, own[0])]));
            }

            // Regions of its curves, each kept where the fill rule paints a point inside it (worked out as it is built).
            painted.Add(new RegionsOf(own));
        }

        // What uniting a recipe's shapes costs, estimated from their pieces before anything is handed to Kerf.
        long Cost(Recipe recipe) => recipe switch
        {
            FaceOf f => new[] { f.Outer }.Concat(f.Holes).Sum(i => UnitingCost(loops[i].Pieces)),
            RegionsOf r => r.Loops.Sum(i => UnitingCost(loops[i].Pieces)),
            United u => u.Parts.Sum(Cost),
            _ => 0,
        };
        var united = UnitedWhereTheyMeet(painted, relations, work, Cost, out var largest, out var largestCost, out var unitedAll, out var allCost);
        if (largestCost > MaxUnitingCost || allCost > MaxUnitingCost)
        {
            return Fails(new ErrorValue("swarf.import-drawing-too-many-overlapping",
                largestCost > MaxUnitingCost
                    ? Invariant($"{name} has {largest:N0} filled shapes that overlap or touch one another in one piece, too many for Swarf to unite in good time.")
                    : Invariant($"{name} has {unitedAll:N0} filled shapes overlapping or touching others, too many for Swarf to unite in one drawing in good time."))
            {
                Try = "Unite the shapes in the program that made the file (Path, Union), and import it again.",
            });
        }

        faces.AddRange(united);

        // ----- Open curves that branch: more than two ending at one point, so chaining them closes no path of its own (two
        // squares of a DXF drawn as seven lines, a common-line nest of parts), and the import's rule found no face in them.
        // Where they enclose areas, the areas are taken as faces, every one, as a sketch's Every region of them gives;
        // the curves on no closed round (a tail) stay open. Said, with the place. Clusters whose boxes meet are one recipe,
        // so where they cross Kerf's regions cut them, never two faces stacked; and a face of the drawing's own whose box
        // meets one is a suspect, measured once made and said if they overlap (the review's fourth round: deciding by
        // boxes alone left squares out without a word where they touched a part, lay inside an L-shaped part's box, or
        // two clusters' boxes met).
        var branched = new List<IReadOnlyList<Piece>>();
        var branchedAt = new List<P2>();
        var branchedSuspects = new List<(int A, int B)>();
        var (clusters, tooLarge) = Branched(open, work);
        foreach (var (members, at, box) in clusters)
        {
            var first = loops.Count + branched.Count;
            branched.AddRange(members.Select(i => open[i]));
            for (var k = 0; k < faces.Count; k++)
            {
                var (outers, holes) = Parts(faces[k]);
                if (outers.Concat(holes).Any(i => i < loops.Count && loops[i].Box.Meets(box)))
                {
                    branchedSuspects.Add((k, faces.Count));
                }
            }

            faces.Add(new RegionsOf([.. Enumerable.Range(first, members.Count)], Keep.Every) { At = at });
            branchedAt.Add(at);
        }

        if (tooLarge.Count > 0)
        {
            warnings.Add(new Notice("swarf.import-drawing-open-branch-too-large",
                $"Open curves of {name} meet more than two at a point, at {string.Join(", ", tooLarge.Take(3).Select(p => $"({At(p.X)}, {At(p.Y)}) mm"))}, but are too many for Swarf to find the areas they enclose in good time ({MaxRegionPieces:N0} curves at most), so they stay open curves with no face.")
            {
                Try = "Join the lines into closed outlines in the program that made the file (Join, or Polyline Edit), and import it again.",
            });
        }

        var taken = branched.ToHashSet();
        open = [.. open.Where(p => !taken.Contains(p))];
        // What became of them is said when they are made (Built): taken as faces, or left curves where they lie on or round
        // another face.

        if (duplicates + lineDuplicates > 0)
        {
            var said = new List<string>();
            if (duplicates > 0)
            {
                said.Add(duplicates == 1 ? "1 closed path" : Invariant($"{duplicates:N0} closed paths"));
            }

            if (lineDuplicates > 0)
            {
                said.Add(lineDuplicates == 1 ? "1 line" : Invariant($"{lineDuplicates:N0} lines"));
            }

            warnings.Add(new Notice("swarf.import-drawing-duplicates",
                $"{string.Join(" and ", said)} of {name} {(duplicates + lineDuplicates == 1 ? "is" : "are")} drawn again over another, the same curve, so each is taken once (two would be faces stacked on each other).")
            {
                Try = "Programs that export DXF or laser files often write a shape twice: remove the copies there if a cutter would cut twice.",
            });
        }

        if (construction.Count > 0)
        {
            warnings.Add(new Notice("swarf.import-drawing-construction",
                Invariant($"{(construction.Count == 1 ? "An outline" : $"{construction.Count:N0} outlines")} of {name} with no fill came in as construction lines, as the file fills other shapes: the faces are what it fills."))
            {
                Try = "To make faces of them too, choose Faces from Every closed path in the inspector.",
            });
        }

        if (closedForFill > 0)
        {
            warnings.Add(new Notice("swarf.import-svg-closed-for-fill",
                Invariant($"{(closedForFill == 1 ? "An open path" : $"{closedForFill} open paths")} of {name} {(closedForFill == 1 ? "is" : "are")} filled, so {(closedForFill == 1 ? "it is" : "they are")} closed with a straight line, as SVG paints {(closedForFill == 1 ? "it" : "them")}.")));
        }

        if (crossedOutlines > 0)
        {
            warnings.Add(new Notice("swarf.import-drawing-loops-cross",
                Invariant($"{crossedOutlines:N0} outlines of {name} cross one another or run along each other, so which is inside which can't be told: they are cut where they cross, each piece a face of its own."))
            {
                Try = "Check the drawing: a cutter reading it cuts along both outlines.",
            });
        }

        if (splitOutlines > 0)
        {
            warnings.Add(new Notice("swarf.import-drawing-loop-crosses-itself",
                Invariant($"{(splitOutlines == 1 ? "An outline" : $"{splitOutlines:N0} outlines")} of {name} cross{(splitOutlines == 1 ? "es" : "")} {(splitOutlines == 1 ? "itself" : "themselves")}: each part it encloses is a face.")));
        }

        if (gaps.Count > 0)
        {
            warnings.Add(new Notice("swarf.import-drawing-nearly-closed",
                Invariant($"{(gaps.Count == 1 ? "A path" : $"{gaps.Count} paths")} of {name} almost close{(gaps.Count == 1 ? "s" : "")}, with a gap of {InWords.Figure(gaps.Max(), Invariant($"{gaps.Max():0.######}"))} mm{(gaps.Count == 1 ? "" : " at most")}, and {(gaps.Count == 1 ? "is" : "are")} left open, so {(gaps.Count == 1 ? "it makes" : "they make")} no face."))
            {
                Try = "Close the path in the program that made it, or join its ends in a sketch.",
            });
        }

        if (leftOut.Count > 0)
        {
            var kinds = string.Join(", ", leftOut.Select(k => Invariant($"{k.Value} {k.Key}")));
            warnings.Add(new Notice("swarf.import-drawing-left-out", $"{name}: left out, as Swarf imports only its curves: {kinds}."));
        }

        if (live.Count == 0 && open.Count == 0 && construction.Count == 0 && branched.Count == 0)
        {
            return Fails(new ErrorValue("swarf.import-drawing-empty",
                $"{name} holds no curves Swarf can import{(leftOut.Count > 0 ? $" (only {string.Join(", ", leftOut.Keys)})" : "")}.")
            {
                Try = "A drawing is imported as its paths, lines, arcs and curves; text is better converted to paths (outlines) in the program that made it.",
            });
        }

        // A face faces up, as a sketch's faces do (C20, C28), whichever way the file winds its paths: Kerf's face of a loop
        // faces the way the loop turns, so a path drawn clockwise made a face facing down, and an Extrude of it went below
        // the plane (found by Make editable, 23 November 2026, whose sketch of the same curves faces up). A face's outer loop
        // is run counter-clockwise and its holes clockwise; Kerf's regions face up already.
        var oriented = loops.Select(l => l.Pieces).Concat(branched).ToList();
        foreach (var f in faces.SelectMany(FacesOfLoops))
        {
            if (loops[f.Outer].SignedArea < 0)
            {
                oriented[f.Outer] = Reversed(loops[f.Outer].Pieces);
            }

            foreach (var h in f.Holes.Where(h => loops[h].SignedArea > 0))
            {
                oriented[h] = Reversed(loops[h].Pieces);
            }
        }

        return new Planned(oriented, faces, open, construction, warnings, null)
        {
            LeftOut = leftOut,
            Rules = [.. loops.Select(l => (l.Filled, l.EvenOdd, l.Outline, l.Times, l.Copies)),
                     .. branched.Select(b => (false, false, (IReadOnlyList<P2>)b.SelectMany(p => p.Sample(p is LinePiece ? 1 : 16)).ToList(), 1, 1))],
            Suspects = [.. Suspected(faces.Take(faces.Count - clusters.Count).ToList(), relations, work), .. branchedSuspects],
        };
    }

    /// <summary>
    /// Of a drawing's open paths, those that branch and enclose areas, by cluster, each with a point where it branches and
    /// its box: the paths meeting end to end (within <see cref="Closes"/>, as <see cref="Chained"/> joins them) are a
    /// cluster where more than two ends meet at a point of it; of a cluster, the paths on some closed round (no bridge of its
    /// graph) enclose areas, and a tail doesn't. Clusters whose boxes meet are taken as one, as their curves may cross. One
    /// of more pieces than <see cref="MaxRegionPieces"/> is left open, its place given to be said.
    /// </summary>
    private static (List<(List<int> Members, P2 At, Box Box)> Clusters, List<P2> TooLarge) Branched(List<IReadOnlyList<Piece>> open, Work work)
    {
        (long, long) Key(P2 p) => ((long)Math.Round(p.X / Closes), (long)Math.Round(p.Y / Closes));
        var points = new Dictionary<(long, long), int>();
        var at = new List<P2>();
        int PointOf(P2 p)
        {
            work.Add();
            if (!points.TryGetValue(Key(p), out var k))
            {
                points[Key(p)] = k = at.Count;
                at.Add(p);
            }

            return k;
        }

        var ends = open.Select(p => (A: PointOf(p[0].Start), B: PointOf(p[^1].End))).ToList();
        var meeting = new int[at.Count];
        var touching = new List<int>[at.Count];
        for (var i = 0; i < ends.Count; i++)
        {
            meeting[ends[i].A]++;
            meeting[ends[i].B]++;
            (touching[ends[i].A] ??= []).Add(i);
            (touching[ends[i].B] ??= []).Add(i);
        }

        // The bridges of the graph of points and paths (Tarjan's, by path, so two paths between the same points are a round).
        var order = new int[at.Count];
        var low = new int[at.Count];
        var bridge = new bool[ends.Count];
        var counter = 0;
        for (var root = 0; root < at.Count; root++)
        {
            if (order[root] != 0)
            {
                continue;
            }

            var stack = new Stack<(int Point, int Via, int Next)>();
            order[root] = low[root] = ++counter;
            stack.Push((root, -1, 0));
            while (stack.Count > 0)
            {
                var (v, via, next) = stack.Pop();
                var list = touching[v] ?? [];
                if (next < list.Count)
                {
                    stack.Push((v, via, next + 1));
                    var e = list[next];
                    work.Add();
                    if (e == via)
                    {
                        continue;
                    }

                    var w = ends[e].A == v ? ends[e].B : ends[e].A;
                    if (order[w] == 0)
                    {
                        order[w] = low[w] = ++counter;
                        stack.Push((w, e, 0));
                    }
                    else
                    {
                        low[v] = Math.Min(low[v], order[w]);
                    }

                    continue;
                }

                if (via >= 0)
                {
                    var u = ends[via].A == v ? ends[via].B : ends[via].A;
                    low[u] = Math.Min(low[u], low[v]);
                    if (low[v] > order[u])
                    {
                        bridge[via] = true;
                    }
                }
            }
        }

        // Clusters: paths joined at their points.
        var cluster = new UnionFind(at.Count);
        foreach (var (a, b) in ends)
        {
            cluster.Join(a, b);
        }

        var found = new List<(List<int> Members, P2 At, Box Box)>();
        foreach (var group in Enumerable.Range(0, ends.Count).GroupBy(i => cluster.Find(ends[i].A)))
        {
            var branch = group.SelectMany(i => new[] { ends[i].A, ends[i].B }).Distinct().Where(p => meeting[p] > 2).OrderBy(p => at[p].Y).ThenBy(p => at[p].X).ToList();
            var members = group.Where(i => !bridge[i]).ToList();
            if (branch.Count == 0 || members.Count == 0)
            {
                continue;
            }

            found.Add((members, at[branch[0]], Box.Of(members.SelectMany(i => open[i]).SelectMany(p => p.Sample(p is LinePiece ? 1 : 16)))));
        }

        // Clusters whose boxes meet, one: joined until none more meets.
        var together = new UnionFind(found.Count);
        for (var a = 0; a < found.Count; a++)
        {
            for (var b = a + 1; b < found.Count; b++)
            {
                work.Add();
                if (found[a].Box.Meets(found[b].Box))
                {
                    together.Join(a, b);
                }
            }
        }

        var clusters = new List<(List<int> Members, P2 At, Box Box)>();
        var tooLarge = new List<P2>();
        foreach (var g in Enumerable.Range(0, found.Count).GroupBy(together.Find))
        {
            var members = g.SelectMany(k => found[k].Members).ToList();
            var at0 = g.Select(k => found[k].At).OrderBy(p => p.Y).ThenBy(p => p.X).First();
            if (members.Sum(i => open[i].Count) > MaxRegionPieces)
            {
                tooLarge.Add(at0);
                continue;
            }

            clusters.Add((members, at0, Box.Of(g.SelectMany(k => new[] { new P2(found[k].Box.MinX, found[k].Box.MinY), new P2(found[k].Box.MaxX, found[k].Box.MaxY) }))));
        }

        return (clusters, tooLarge);
    }

    // The faces made of a loop and its holes in a recipe, those it unites with others too.
    private static IEnumerable<FaceOf> FacesOfLoops(Recipe recipe) => recipe switch
    {
        FaceOf f => [f],
        United u => u.Parts.SelectMany(FacesOfLoops),
        _ => [],
    };

    // The group a loop's crossings count towards for Kerf's regions: its filled shape's, or an outline's own.
    private static (bool Filled, int Key) Group(List<Loop> loops, int i) => loops[i].Filled ? (true, loops[i].Shape) : (false, i);

    private static ErrorValue TooManyCrossings(string name, int count) =>
        new("swarf.import-drawing-too-tangled",
            Invariant($"{name} has a shape whose curves cross {count:N0} times or more, more than the {MaxRegionCrossings:N0} Kerf finds the regions of in good time."))
        {
            Try = "Simplify the shape in the program that made it, or remove where it crosses itself, and import it again.",
        };

    private static ErrorValue OutlinesCrossTooOften(string name, int count) =>
        new("swarf.import-drawing-too-tangled",
            Invariant($"{name}'s outlines cross one another {count:N0} times or more, more than the {MaxRegionCrossings:N0} Swarf cuts them apart at in good time to make their faces."))
        {
            Try = "Unite the outlines in the program that made the file (Path, Union), or fill them there so Swarf unites them rather than cutting them " +
                  "apart, and import it again; or import it with Faces from set to What is filled, so outlines with no fill come in as construction lines.",
        };

    private static ErrorValue TooManyForRegions(string name, int count) =>
        new("swarf.import-drawing-outline-too-large",
            Invariant($"{name} has a shape crossing itself of {count:N0} pieces, more than the {MaxRegionPieces:N0} Kerf finds the regions of in good time."))
        {
            Try = "Simplify the shape in the program that made it, or remove where it crosses itself, and import it again.",
        };

    // What uniting a loop's pieces is estimated to cost, in microseconds (UnitingLine and the rest).
    private static long UnitingCost(IReadOnlyList<Piece> pieces) => pieces.Sum(p => p switch
    {
        LinePiece l => Math.Abs(l.From.X - l.To.X) < 1e-9 || Math.Abs(l.From.Y - l.To.Y) < 1e-9 ? UnitingLineAlong : UnitingLine,
        ConicPiece => UnitingConic,
        _ => UnitingCurve,
    });

    // A face's outer loops, by which it meets another, and the loops of its holes (and what is in them).
    private static (IReadOnlyList<int> Outers, IReadOnlyList<int> Holes) Parts(Recipe r) => r switch
    {
        FaceOf f => ([f.Outer], f.Holes),
        RegionsOf { Keep: Keep.Levels } g => (g.Levels[0], [.. g.Levels.Skip(1).SelectMany(l => l)]),
        RegionsOf g => (g.Loops, []),
        United u => ([.. u.Parts.SelectMany(p => Parts(p).Outers)], []),
        _ => ([], []),
    };

    // Whether two faces' insides meet (or, where touching counts, their edges), by how their paths stand: crossing, or one
    // inside the other but not inside one of its holes.
    private static bool Meet(Recipe f, Recipe g, Relations relations, bool touchingCounts)
    {
        var (fo, fh) = Parts(f);
        var (go, gh) = Parts(g);

        // Inside one of some holes: not meeting, unless touching it and touching counts.
        bool InHole(int a, IReadOnlyList<int> holes, out bool touching)
        {
            touching = false;
            foreach (var h in holes)
            {
                if (relations.Get(a, h) is { Rel: Rel.Inside } r)
                {
                    touching = r.Touching;
                    return true;
                }
            }

            return false;
        }

        foreach (var a in fo)
        {
            foreach (var b in go)
            {
                var met = relations.Get(a, b).Rel switch
                {
                    Rel.Cross => true,
                    Rel.Touch => touchingCounts,
                    Rel.Inside => !InHole(a, gh, out var t) || (t && touchingCounts),
                    Rel.Holds => !InHole(b, fh, out var t) || (t && touchingCounts),
                    _ => false,
                };
                if (met)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The painted faces united where they overlap or touch, cluster by cluster: a face meets only those its paths stand
    // near, so separate letters, each with its own hole, are each their own face, and a grid of squares touching is the few
    // pieces it paints. Out: the costliest cluster (how many faces, and its estimated cost), and how many faces are united
    // in all, with their cost.
    private static List<Recipe> UnitedWhereTheyMeet(List<Recipe> painted, Relations relations, Work work, Func<Recipe, long> cost, out int largest, out long largestCost,
                                                    out int unitedAll, out long allCost)
    {
        (largest, largestCost, unitedAll, allCost) = (0, 0, 0, 0);
        if (painted.Count < 2)
        {
            return painted;
        }

        var owner = new Dictionary<int, int>();
        for (var k = 0; k < painted.Count; k++)
        {
            foreach (var i in Parts(painted[k]).Outers)
            {
                owner[i] = k;
            }
        }

        var groups = new UnionFind(painted.Count);
        foreach (var (a, b, _, _) in relations.All)
        {
            work.Add();
            if (owner.TryGetValue(a, out var fa) && owner.TryGetValue(b, out var fb) && fa != fb && groups.Find(fa) != groups.Find(fb) &&
                Meet(painted[fa], painted[fb], relations, touchingCounts: true))
            {
                groups.Join(fa, fb);
            }
        }

        var result = new List<Recipe>();
        foreach (var group in Enumerable.Range(0, painted.Count).GroupBy(groups.Find))
        {
            var parts = group.Select(i => painted[i]).ToList();
            if (parts.Count > 1)
            {
                var spent = parts.Sum(cost);
                (largest, largestCost) = spent > largestCost ? (parts.Count, spent) : (largest, largestCost);
                (unitedAll, allCost) = (unitedAll + parts.Count, allCost + spent);
            }
            result.Add(parts.Count == 1 ? parts[0] : new United(parts));
        }

        return result;
    }

    // Pairs of the drawing's faces whose paths say they might overlap (not merely touch): checked once made.
    private static IReadOnlyList<(int A, int B)> Suspected(List<Recipe> faces, Relations relations, Work work)
    {
        var owner = new Dictionary<int, List<int>>();
        for (var k = 0; k < faces.Count; k++)
        {
            foreach (var i in Parts(faces[k]).Outers)
            {
                (owner.TryGetValue(i, out var list) ? list : owner[i] = []).Add(k);
            }
        }

        var suspects = new HashSet<(int, int)>();
        foreach (var (a, b, _, _) in relations.All)
        {
            work.Add();
            foreach (var fa in owner.GetValueOrDefault(a) ?? [])
            {
                foreach (var fb in owner.GetValueOrDefault(b) ?? [])
                {
                    if (fa != fb && !suspects.Contains((Math.Min(fa, fb), Math.Max(fa, fb))) && Meet(faces[fa], faces[fb], relations, touchingCounts: false))
                    {
                        suspects.Add((Math.Min(fa, fb), Math.Max(fa, fb)));
                    }
                }
            }
        }

        return [.. suspects.Order()];
    }

    /// <summary>Sets joined, each found by its root (union and find).</summary>
    private sealed class UnionFind(int n)
    {
        private readonly int[] _up = [.. Enumerable.Range(0, n)];

        public int Find(int x)
        {
            while (_up[x] != x)
            {
                _up[x] = _up[_up[x]];
                x = _up[x];
            }

            return x;
        }

        public void Join(int a, int b) => _up[Find(a)] = Find(b);
    }

    // Pairs of loops whose outlines cross (by their sampled segments, in a grid), and loops that cross themselves.
    private static (IReadOnlySet<(int A, int B)> Pairs, IReadOnlySet<int> Self, Dictionary<(bool, int), int> ByGroup, Dictionary<(int, int), int> PairCounts) Crossings(List<Loop> loops, Work work)
    {
        var byGroup = new Dictionary<(bool, int), int>();
        var pairCounts = new Dictionary<(int, int), int>();
        var (counted, all) = (0, 0);
        var segments = new List<(P2 A, P2 B, int Loop, int Index, int Count)>();
        for (var l = 0; l < loops.Count; l++)
        {
            var o = loops[l].Outline;
            for (var k = 0; k < o.Count; k++)
            {
                segments.Add((o[k], o[(k + 1) % o.Count], l, k, o.Count));
            }
        }

        var pairs = new HashSet<(int, int)>();
        var self = new HashSet<int>();
        if (segments.Count < 2)
        {
            return (pairs, self, byGroup, pairCounts);
        }

        var boxes = segments.Select(s => Box.Of([s.A, s.B])).ToList();
        var grid = new Grid<int>(boxes, Enumerable.Range(0, segments.Count), work);
        for (var i = 0; i < segments.Count; i++)
        {
            var s = segments[i];
            foreach (var j in grid.Near(boxes[i]))
            {
                work.Add();
                if (j <= i)
                {
                    continue;
                }

                var t = segments[j];
                if (s.Loop == t.Loop && (Math.Abs(s.Index - t.Index) <= 1 || Math.Abs(s.Index - t.Index) == s.Count - 1))
                {
                    continue; // neighbours along one loop meet at their shared end
                }

                if (!boxes[i].Meets(boxes[j]) || !Cross(s.A, s.B, t.A, t.B))
                {
                    continue;
                }

                if (s.Loop == t.Loop)
                {
                    self.Add(s.Loop);
                }
                else
                {
                    var key = (Math.Min(s.Loop, t.Loop), Math.Max(s.Loop, t.Loop));
                    pairs.Add(key);
                    pairCounts[key] = pairCounts.GetValueOrDefault(key) + 1;
                }

                // A crossing Kerf's regions would face: within one loop, or between loops of one filled shape. Counted, and
                // refused past the drawing's limit as soon as it is reached, before anything is handed to Kerf.
                if (++all > MaxAllCrossings)
                {
                    throw new TooMuch(Invariant($"its shapes' curves cross one another more than {MaxAllCrossings:N0} times, more than Kerf unites or finds the regions of in good time"));
                }

                // Outlines that cross each other are cut where they cross, by Kerf's regions too: theirs counted alike.
                var (gs, gt) = (Group(loops, s.Loop), Group(loops, t.Loop));
                if (gs == gt || (!loops[s.Loop].Filled && !loops[t.Loop].Filled))
                {
                    byGroup[gs] = byGroup.GetValueOrDefault(gs) + 1;
                    if (++counted > MaxDrawingCrossings)
                    {
                        throw new TooMuch(Invariant($"its shapes' curves cross themselves more than {MaxDrawingCrossings:N0} times, more than Kerf finds the regions of in good time"));
                    }
                }
            }
        }

        return (pairs, self, byGroup, pairCounts);
    }

    // Whether two segments cross at a point inside both (a touch at an end isn't a crossing).
    private static bool Cross(P2 a, P2 b, P2 c, P2 d)
    {
        static double Turn(P2 o, P2 p, P2 q) => ((p.X - o.X) * (q.Y - o.Y)) - ((p.Y - o.Y) * (q.X - o.X));
        var scale = Math.Max((b - a).Length, (d - c).Length);
        var e = 1e-12 * scale * scale;
        var (d1, d2, d3, d4) = (Turn(c, d, a), Turn(c, d, b), Turn(a, b, c), Turn(a, b, d));
        return (d1 > e && d2 < -e || d1 < -e && d2 > e) && (d3 > e && d4 < -e || d3 < -e && d4 > e);
    }

    /// <summary>A uniform grid of boxes over their extent, for finding the few near any one.</summary>
    private sealed class Grid<T>
    {
        private readonly Dictionary<(int, int), List<T>> _cells = [];
        private readonly double _x0, _y0, _cell;

        public Grid(IReadOnlyList<Box> boxes, IEnumerable<T> items, Work work)
        {
            var all = boxes.Aggregate((a, b) => new Box(Math.Min(a.MinX, b.MinX), Math.Min(a.MinY, b.MinY), Math.Max(a.MaxX, b.MaxX), Math.Max(a.MaxY, b.MaxY)));
            (_x0, _y0) = (all.MinX, all.MinY);
            var extent = Math.Max(all.MaxX - all.MinX, all.MaxY - all.MinY);
            _cell = Math.Max(extent / Math.Max(1, Math.Sqrt(boxes.Count)), 1e-9);
            var k = 0;
            foreach (var item in items)
            {
                var b = boxes[k++];
                var (x0, y0, x1, y1) = (Cell(b.MinX, _x0), Cell(b.MinY, _y0), Cell(b.MaxX, _x0), Cell(b.MaxY, _y0));
                // A box spanning very many cells (one outline round everything) is put in each: there are few such.
                work.Add((long)(x1 - x0 + 1) * (y1 - y0 + 1));
                for (var x = x0; x <= x1; x++)
                {
                    for (var y = y0; y <= y1; y++)
                    {
                        if (!_cells.TryGetValue((x, y), out var list))
                        {
                            _cells[(x, y)] = list = [];
                        }

                        list.Add(item);
                    }
                }
            }
        }

        private int Cell(double v, double origin) => (int)Math.Clamp(Math.Floor((v - origin) / _cell), 0, 4096);

        public IEnumerable<T> At(P2 p) => _cells.GetValueOrDefault((Cell(p.X, _x0), Cell(p.Y, _y0))) ?? [];

        public IEnumerable<T> Near(Box b)
        {
            var seen = new HashSet<T>();
            for (var x = Cell(b.MinX, _x0); x <= Cell(b.MaxX, _x0); x++)
            {
                for (var y = Cell(b.MinY, _y0); y <= Cell(b.MaxY, _y0); y++)
                {
                    foreach (var item in _cells.GetValueOrDefault((x, y)) ?? [])
                    {
                        if (seen.Add(item))
                        {
                            yield return item;
                        }
                    }
                }
            }
        }
    }

    /// <summary>A sketch of a drawing, with its warnings; or why it can't be made.</summary>
    public static Value Build(DrawingData drawing, string name, CancellationToken cancellationToken = default, FacesFrom facesFrom = FacesFrom.Automatic, ImportCounts? counts = null) =>
        Built(drawing, name, cancellationToken, facesFrom, counts).Value;

    /// <summary>A drawing's sketch (<see cref="Build"/>), with the plan it was made from and the faces each of the plan's
    /// recipes made, in the plan's order (none for one Kerf couldn't make): what Make editable takes a face's outline from.</summary>
    internal static (Value Value, Planned Plan, IReadOnlyList<IReadOnlyList<Shape>> Made) Built(DrawingData drawing, string name, CancellationToken cancellationToken = default,
        FacesFrom facesFrom = FacesFrom.Automatic, ImportCounts? counts = null)
    {
        var plan = Plan(drawing, name, cancellationToken, facesFrom, counts);
        if (plan.Problem is { } problem)
        {
            return (problem, plan, []);
        }

        var kerf = counts ?? new ImportCounts();
        var wires = new Dictionary<int, Wire>();
        Wire WireOf(int i)
        {
            if (!wires.TryGetValue(i, out var w))
            {
                kerf.KerfCalls++;
                wires[i] = w = WireOfLoop(plan.Loops[i]);
            }

            return w;
        }

        var made = new List<IReadOnlyList<Shape>>();
        var failed = 0;
        foreach (var recipe in plan.Faces)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                made.Add([.. Made(recipe, plan, WireOf, kerf, cancellationToken)]);
            }
            catch (Exception e) when (KerfFaults.Catches(e, asWas: e is ArgumentException or InvalidOperationException or ModelingException, out var threw))
            {
                // A face Kerf refuses to make is counted and said; a bug in Kerf ends the import, as Kerf's (C10).
                KerfFaults.Caught(e, threw, "a face of the drawing");
                failed++;
                made.Add([]);
            }
        }

        var warnings = plan.Warnings.ToList();

        // Open curves that branch (RegionsOf, Keep.Every) are faces only where they lie clear of every other face of the
        // drawing: a cluster whose faces overlap another face (a frame and title block round a part, text strokes on it)
        // stays curves, said with the place, never faces stacked on the part (the review's fourth and fifth rounds: a
        // frame round a part became 28,400 mm² with the part a hole in it, and text's closed strokes faces on the plate).
        // One that only touches a face's edge, or lies inside its box, overlaps nothing, and is its faces.
        var (onFaces, asFaces) = (new List<P2>(), new List<P2>());
        foreach (var k in AsCurves(plan, made, cancellationToken, kerf))
        {
            onFaces.Add(((RegionsOf)plan.Faces[k]).At);
            made[k] = [];
        }

        for (var k = 0; k < plan.Faces.Count; k++)
        {
            if (plan.Faces[k] is RegionsOf { Keep: Keep.Every } r && made[k].Count > 0)
            {
                asFaces.Add(r.At);
            }
        }

        static string Places(List<P2> at) => string.Join(", ", at.Take(3).Select(p => $"({At(p.X)}, {At(p.Y)}) mm")) +
                                             (at.Count > 3 ? Invariant($" and {at.Count - 3:N0} more places") : "");
        if (asFaces.Count > 0)
        {
            warnings.Add(new Notice("swarf.import-drawing-open-branch",
                $"Open curves of {name} meet more than two at a point, at {Places(asFaces)}, so they close no path of their own: every area they enclose is taken as a face, as a sketch's Every region of them.")
            {
                Try = "Check the faces are the parts you mean: a cutter reading the file cuts along every line once.",
            });
        }

        if (onFaces.Count > 0)
        {
            warnings.Add(new Notice("swarf.import-drawing-open-branch-on-face",
                $"Open curves of {name} meet more than two at a point, at {Places(onFaces)}, and the areas they enclose lie on or round another face of it (a frame, a title block, text drawn as lines), so they stay curves, not faces.")
            {
                Try = "If they are parts, draw them clear of the other shapes, or join them into closed outlines in the program that made the file, and import it again.",
            });
        }

        // The invariant behind every drawing: no face overlaps another. The faces whose paths say they might are measured,
        // a cluster at a time, and an overlap said with how much, never given quietly as faces stacked.
        var clusters = new UnionFind(plan.Faces.Count);
        foreach (var (x, y) in plan.Suspects)
        {
            clusters.Join(x, y);
        }

        var (overlapping, overlap) = (0, 0.0);
        foreach (var group in plan.Suspects.SelectMany(p => new[] { p.A, p.B }).Distinct().GroupBy(clusters.Find))
        {
            var cluster = group.SelectMany(k => made[k]).ToList();
            if (cluster.Count > MaxUnited)
            {
                continue;
            }

            var o = Overlap(cluster, cancellationToken, kerf);
            if (o > 0)
            {
                (overlapping, overlap) = (overlapping + cluster.Count, overlap + o);
            }
        }

        if (overlapping > 0)
        {
            warnings.Add(new Notice("swarf.import-drawing-faces-overlap",
                $"{overlapping} faces of {name} overlap one another: {InWords.Figure(overlap, N(overlap))} mm² is inside two faces at once, so an extrusion of them gives solids that overlap.")
            {
                Try = "Check the drawing in the program that made it: shapes drawn over each other are better united there.",
            });
        }

        var shapes = made.SelectMany(m => m).ToList();
        // Open curves, and the construction lines (outlines with no fill where the file fills others): edges of the sketch,
        // never faces.
        shapes.AddRange(plan.Open.Concat(plan.Construction).Concat(CurvesLeft(plan, made)).SelectMany(p => p.Select(EdgeOf)).Select(e => (Shape)e));
        if (failed > 0)
        {
            warnings.Add(new Notice("swarf.import-drawing-path-failed",
                $"{(failed == 1 ? "A face" : $"{failed} faces")} of {name} couldn't be made by Kerf (pieces that don't meet, or a hole touching its outline), so {(failed == 1 ? "it is" : "they are")} left out.")
            {
                Try = "Check the drawing in the program that made it.",
            });
        }

        return (new SketchValue(new Sketch(shapes)) { Warnings = warnings }, plan, made);
    }

    // Of a plan's open curves that branch, the clusters whose faces overlap another face of the drawing (more than a
    // millionth of the smaller's area), by their places in the plan: those stay curves.
    private static List<int> AsCurves(Planned plan, List<IReadOnlyList<Shape>> made, CancellationToken cancellationToken, ImportCounts kerf)
    {
        var curves = new List<int>();
        for (var k = 0; k < plan.Faces.Count; k++)
        {
            if (plan.Faces[k] is not RegionsOf { Keep: Keep.Every } || made[k].Count == 0)
            {
                continue;
            }

            foreach (var (a, b) in plan.Suspects.Where(p => p.A == k || p.B == k))
            {
                var other = a == k ? b : a;
                if (made[other].Count == 0 || plan.Faces[other] is RegionsOf { Keep: Keep.Every })
                {
                    continue;
                }

                var smaller = Math.Min(made[k].Sum(f => f.Area), made[other].Sum(f => f.Area));
                if (Overlap([.. made[k], .. made[other]], cancellationToken, kerf) > 1e-6 * Math.Max(smaller, 1e-9))
                {
                    curves.Add(k);
                    break;
                }
            }
        }

        return curves;
    }

    // The curves of the open curves that branch and made no face (left curves, or Kerf found none): never lost.
    private static IEnumerable<IReadOnlyList<Piece>> CurvesLeft(Planned plan, IReadOnlyList<IReadOnlyList<Shape>> made) =>
        Enumerable.Range(0, plan.Faces.Count).Where(k => plan.Faces[k] is RegionsOf { Keep: Keep.Every } && made[k].Count == 0)
                  .SelectMany(k => ((RegionsOf)plan.Faces[k]).Loops.Select(i => plan.Loops[i]));

    // The faces a recipe makes, by Kerf.
    private static IEnumerable<Shape> Made(Recipe recipe, Planned plan, Func<int, Wire> wire, ImportCounts kerf, CancellationToken cancellationToken)
    {
        switch (recipe)
        {
            case FaceOf f:
                kerf.KerfCalls++;
                return [Mended(Warned.Kept(global::Kerf.Construction.ShapeFactory.FromWires(wire(f.Outer), f.Holes.Select(wire), planarOnly: true, fix: true)).Value)];
            case RegionsOf r:
                kerf.KerfCalls++;
                return Regions(r, plan, cancellationToken);
            case United u:
                return Balanced([.. u.Parts.SelectMany(p => Made(p, plan, wire, kerf, cancellationToken))], cancellationToken, kerf);
            default:
                throw new ArgumentException("A recipe of an unknown kind.");
        }
    }

    // The regions of some loops' curves, each kept where its rule keeps it.
    private static IEnumerable<Shape> Regions(RegionsOf r, Planned plan, CancellationToken cancellationToken)
    {
        var made = Warned.Kept(Kerf.Modeling.Operations.FindRegions(r.Loops.SelectMany(i => plan.Loops[i].Select(EdgeOf))));
        if (!made.TryGetValue(out var sketch))
        {
            throw new InvalidOperationException("No regions.");
        }

        var faces = sketch.Faces();
        return [.. Kept(sketch, r, plan, cancellationToken).Select(k => (Shape)faces[k])];
    }

    /// <summary>Which of Kerf's regions of a recipe's loops are kept: each by a point inside it, painted by the fill rule
    /// (each loop counted as many times as it was drawn), or inside an odd number of levels.</summary>
    public static IReadOnlyList<int> Kept(Sketch regions, RegionsOf r, Planned plan, CancellationToken cancellationToken = default)
    {
        var evenOdd = plan.Rules[r.Loops[0]].EvenOdd;
        var faces = regions.Faces();
        var kept = new List<int>();
        for (var k = 0; k < faces.Count; k++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var inside = Inside(faces[k]);
            var keep = r.Keep == Keep.Every || r.Keep == Keep.Levels
                ? r.Keep == Keep.Every || r.Levels.Count(level => level.Any(i => Winding(plan.Rules[i].Outline, inside) != 0)) % 2 == 1
                : evenOdd
                    ? r.Loops.Sum(i => Crossed(plan.Rules[i].Outline, inside) * plan.Rules[i].Copies) % 2 == 1
                    : r.Loops.Sum(i => Winding(plan.Rules[i].Outline, inside) * plan.Rules[i].Turns) != 0;
            if (keep)
            {
                kept.Add(k);
            }
        }

        return kept;
    }

    // A point inside a face: the middle of its largest triangle, as Kerf meshes it.
    private static P2 Inside(Face face)
    {
        var mesh = Kerf.Swarf.Core.Export.SolidMesh.Triangulated((Kerf.Topology.Shape)face);
        var best = (Area: -1.0, P: new P2());
        foreach (var f in mesh.Faces)
        {
            var p = f.NodePositions.Span;
            var t = f.Triangles.Span;
            for (var i = 0; i + 2 < t.Length; i += 3)
            {
                var (a, b, c) = (new P2(p[3 * t[i]], p[(3 * t[i]) + 1]), new P2(p[3 * t[i + 1]], p[(3 * t[i + 1]) + 1]), new P2(p[3 * t[i + 2]], p[(3 * t[i + 2]) + 1]));
                var area = Math.Abs(((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X)));
                if (area > best.Area)
                {
                    best = (area, (1.0 / 3) * (a + b + c));
                }
            }
        }

        return best.P;
    }

    // A loop's wire: Kerf's polygon for straight lines alone (linear in their number), else its edges joined.
    private static Wire WireOfLoop(IReadOnlyList<Piece> pieces)
    {
        if (pieces.All(p => p is LinePiece))
        {
            return Warned.Kept(global::Kerf.Construction.ShapeFactory.Polygon([.. pieces.Select(p => p.Start.To3D())], closed: true)).Value;
        }

        var wire = Warned.Kept(global::Kerf.Construction.ShapeFactory.FromEdgesInAnyOrder(pieces.Select(EdgeOf))).Value;
        return wire.IsClosed ? wire : throw new InvalidOperationException("Its pieces don't meet.");
    }

    // A face as Kerf made it, or mended where Kerf finds it invalid (a hole touching its outline): the export's Mended too.
    private static Shape Mended(Face face) => ((Shape)face).IsValid ? face : ((Shape)face).Fix();

    /// <summary>The C# of a drawing's sketch, from the same plan, so the exported program builds what the node gives.</summary>
    public static string CSharp(DrawingData drawing, FacesFrom facesFrom = FacesFrom.Automatic)
    {
        // Built, not only planned: which open curves that branch became faces is known once Kerf has made them (AsCurves).
        var (_, plan, made) = Built(drawing, "the drawing", default, facesFrom);
        if (plan.Problem is { } problem)
        {
            throw new Export.ExportException(problem.Code, problem.Carrying.Message);
        }

        var code = new System.Text.StringBuilder("new Sketch(new Shape[] {");
        for (var k = 0; k < plan.Faces.Count; k++)
        {
            if (plan.Faces[k] is RegionsOf { Keep: Keep.Every } && made[k].Count == 0)
            {
                continue; // its curves are written below, as curves
            }

            code.Append("\n            ").Append(RecipeCode(plan.Faces[k], plan)).Append(',');
        }

        foreach (var piece in plan.Open.Concat(plan.Construction).Concat(CurvesLeft(plan, made)).SelectMany(p => p))
        {
            code.Append("\n            ").Append(EdgeCode(piece)).Append(',');
        }

        return code.Append(" })").ToString();
    }

    private static string RecipeCode(Recipe recipe, Planned plan) => recipe switch
    {
        FaceOf f => $"Mended(Warned.Kept(Kerf.Construction.ShapeFactory.FromWires({WireCode(plan.Loops[f.Outer])}, new Wire[] {{ {string.Join(", ", f.Holes.Select(h => WireCode(plan.Loops[h])))} }}, planarOnly: true, fix: true)).Value)",
        RegionsOf r => RegionsCode(r, plan),
        United u => $"DrawingUnited(new Shape[] {{ {string.Join(", ", u.Parts.Select(p => RecipeCode(p, plan)))} }})",
        _ => throw new Export.ExportException(Export.ExportException.Unwritten, "A drawing's face of a kind Swarf can't write."),
    };

    // Kerf's regions, the kept ones by their places, worked out now as the node works them out: its warnings kept as the
    // node's are (they are the node's, said on its value and in the export's header), and a failure the export's, never a
    // drawing written with none of its regions.
    private static string RegionsCode(RegionsOf r, Planned plan)
    {
        var made = Warned.Kept(Kerf.Modeling.Operations.FindRegions(r.Loops.SelectMany(i => plan.Loops[i].Select(EdgeOf))));
        var kept = made.TryGetValue(out var sketch) ? Kept(sketch, r, plan)
            : throw new Export.ExportException(Export.ExportException.Unwritten, "Kerf couldn't work out a drawing's regions again to write them, as the node did.");
        return $"DrawingRegions(new Edge[] {{ {string.Join(", ", r.Loops.SelectMany(i => plan.Loops[i]).Select(EdgeCode))} }}, new[] {{ {string.Join(", ", kept)} }})";
    }

    private static string WireCode(IReadOnlyList<Piece> pieces) => pieces.All(p => p is LinePiece)
        ? $"Warned.Kept(Kerf.Construction.ShapeFactory.Polygon(new[] {{ {string.Join(", ", pieces.Select(p => P(p.Start)))} }}, closed: true)).Value"
        : $"Warned.Kept(Kerf.Construction.ShapeFactory.FromEdgesInAnyOrder(new[] {{ {string.Join(", ", pieces.Select(EdgeCode))} }})).Value";

    private static string EdgeCode(Piece piece) => piece switch
    {
        LinePiece l => $"Warned.Kept(Kerf.Construction.ShapeFactory.Line({P(l.From)}, {P(l.To)})).Value",
        BezierPiece b => $"new Bezier(new[] {{ {string.Join(", ", b.Points.Select(P))} }}).Edge",
        ConicPiece c => ConicCode(c),
        SplinePiece s => $"new BSpline(new[] {{ {string.Join(", ", s.Control.Select(P))} }}, new[] {{ {string.Join(", ", s.Knots.Select(Operations.Results.CSharp))} }}, {s.Degree}" +
                         (s.Weights is null ? ").Edge" : $", new[] {{ {string.Join(", ", s.Weights.Select(Operations.Results.CSharp))} }}).Edge"),
        _ => throw new Export.ExportException(Export.ExportException.Unwritten, "A drawing's curve of a kind Swarf can't write."),
    };

    private static string ConicCode(ConicPiece c)
    {
        static string N(double x) => Operations.Results.CSharp(x);
        var plane = $"Frame3D.At({P(c.Centre)}, new Vector3D({N(c.Axis.X)}, {N(c.Axis.Y)}, 0.0), new Vector3D(0.0, 0.0, 1.0))";
        var (from, to) = ConicAngles(c);
        // As Conic makes it (Edge.MakeCircle and MakeEllipse went in Kerf 0.11.0).
        if (IsCircle(c))
        {
            var circle = $"new Circle3D({plane}, {N(c.Major)})";
            return from == to ? $"Warned.Kept(Kerf.Construction.ShapeFactory.Circle({circle})).Value"
                : $"Warned.Kept(Kerf.Construction.ShapeFactory.FromCurve(Warned.Kept(TrimmedCurve3D.Arc({circle}, Angle.FromDegrees({N(from)}), Angle.FromDegrees({N(to)}))).Value)).Value";
        }

        var ellipse = $"Ellipse3D.FromRadii({plane}, {N(c.Major)}, {N(c.Minor)})";
        if (from == to)
        {
            return $"Warned.Kept(Kerf.Construction.ShapeFactory.FromCurve(new EllipseCurve3D({ellipse}))).Value";
        }

        const double degree = Math.PI / 180;
        var turned = c.Minor > c.Major ? 90 * degree : 0;
        return $"Warned.Kept(Kerf.Construction.ShapeFactory.Arc({ellipse}, Angle.FromRadians({N(from * degree - turned)}), Angle.FromRadians({N(to * degree - turned)}))).Value";
    }

    private static string P(P2 p) => $"new Point3D({Operations.Results.CSharp(p.X)}, {Operations.Results.CSharp(p.Y)}, 0.0)";

    /// <summary>
    /// Open paths that meet end to end joined into one (a DXF's LINEs and ARCs, each its own entity, round one outline),
    /// turned round where they meet end to end the other way; closed paths, and every path of a filled shape (whose
    /// subpaths are its own), as they are. Ends meet within <see cref="Closes"/>, found by a grid of that size, so a large
    /// drawing costs no more than its pieces. Only ends that meet exactly two paths are joined: at a branch, each stays apart.
    /// </summary>
    public static IReadOnlyList<DrawnPath> Chained(IReadOnlyList<DrawnPath> paths, CancellationToken cancellationToken = default)
    {
        var result = new List<DrawnPath>();
        var open = new List<List<Piece>?>();
        foreach (var path in paths)
        {
            if (path.Closed || path.Filled || path.Pieces.Count == 0)
            {
                result.Add(path);
            }
            else
            {
                open.Add([.. path.Pieces]);
            }
        }

        (long, long) Key(P2 p) => ((long)Math.Round(p.X / Closes), (long)Math.Round(p.Y / Closes));
        var ends = new Dictionary<(long, long), List<int>>();
        void Note(P2 p, int i)
        {
            var k = Key(p);
            if (!ends.TryGetValue(k, out var list))
            {
                ends[k] = list = [];
            }

            list.Add(i);
        }

        for (var i = 0; i < open.Count; i++)
        {
            Note(open[i]![0].Start, i);
            Note(open[i]![^1].End, i);
        }

        // The one other path whose end is at a point, where exactly two paths end there.
        int? Other(P2 at, int self)
        {
            if (!ends.TryGetValue(Key(at), out var list))
            {
                return null;
            }

            var others = list.Where(j => j != self && open[j] is not null).Distinct().ToList();
            return list.Count == 2 && others.Count == 1 ? others[0] : null;
        }

        for (var i = 0; i < open.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (open[i] is not { } chain)
            {
                continue;
            }

            open[i] = null;
            for (var forward = 0; forward < 2; forward++)
            {
                while ((forward == 0 ? chain[^1].End : chain[0].Start) is var at && (at - (forward == 0 ? chain[0].Start : chain[^1].End)).Length > Closes &&
                       Other(at, i) is { } j && open[j] is { } next)
                {
                    open[j] = null;
                    var meetsAtStart = (next[0].Start - at).Length <= Closes;
                    if (forward == 0)
                    {
                        chain.AddRange(meetsAtStart ? next : Reversed(next));
                    }
                    else
                    {
                        chain.InsertRange(0, meetsAtStart ? Reversed(next) : next);
                    }

                    var far = Key(forward == 0 ? chain[^1].End : chain[0].Start);
                    ends[far] = [i, .. ends.GetValueOrDefault(far)?.Where(x => x != j) ?? []];
                }
            }

            result.Add(new DrawnPath(chain, (chain[^1].End - chain[0].Start).Length <= Closes && chain.Count > 1));
        }

        return result;
    }

    // A path's pieces run the other way.
    private static List<Piece> Reversed(IReadOnlyList<Piece> pieces) => [.. pieces.Reverse().Select(Reversed)];

    private static Piece Reversed(Piece piece) => piece switch
    {
        LinePiece l => new LinePiece(l.To, l.From),
        BezierPiece b => new BezierPiece([.. b.Points.Reverse()]),
        ConicPiece c => c with { Backwards = !c.Backwards },
        SplinePiece s => new SplinePiece([.. s.Control.Reverse()], [.. s.Knots.Reverse().Select(k => s.Knots[0] + s.Knots[^1] - k)], s.Degree,
                                         s.Weights is null ? null : [.. s.Weights.Reverse()]),
        _ => piece,
    };

    // The pieces of a path, closed where it is: a piece of no length dropped, and where its last end isn't its first start,
    // a closing line added (never the last line bent to the start, which would lose its corner). An arc too short for Kerf,
    // read as its chord, whose chord is shorter than a gap that closes a path (Closes) is dropped and counted as left out, as
    // an arc of no size is: it changes nothing a path's ends join by, and alone it would close on itself, enclosing nothing,
    // and vanish unsaid.
    private static IEnumerable<Piece> Joined(IReadOnlyList<Piece> pieces, bool closed, IDictionary<string, int> leftOut)
    {
        var kept = new List<Piece>();
        foreach (var piece in pieces)
        {
            var resolved = Resolvable(piece);
            if (piece is ConicPiece && resolved is LinePiece && (resolved.End - resolved.Start).Length < Closes)
            {
                leftOut["circles and arcs of no size"] = leftOut.TryGetValue("circles and arcs of no size", out var n) ? n + 1 : 1;
                continue;
            }

            if (resolved is LinePiece && (resolved.End - resolved.Start).Length < 1e-9)
            {
                continue;
            }

            kept.Add(resolved);
        }

        foreach (var piece in kept)
        {
            yield return piece;
        }

        if (closed && kept.Count > 0)
        {
            var gap = (kept[^1].End - kept[0].Start).Length;
            if (gap > Closes)
            {
                yield return new LinePiece(kept[^1].End, kept[0].Start);
            }
        }
    }

    /// <summary>The span of an arc's angle under which it is read as its chord: ten times the 1e-9 under which Kerf can't
    /// tell it from its whole curve (its <c>Tolerances.Parametric</c>, decision 12001). Swarf hands Kerf an arc's angles in
    /// degrees, and the round trip can leave a span just over 1e-9 just under it (3.14 to 3.140000001 rad), which Kerf
    /// refuses; at 1e-8 the chord is still within r·θ²/8 of the arc, 1.25e-11 mm at a kilometre.</summary>
    private const double ShortestArc = 1e-8;

    /// <summary>
    /// A piece Kerf can build: an arc spanning less of its angle than <see cref="ShortestArc"/>, as its chord. From Kerf
    /// 0.10.0-offline.13 (its decision 12001) such an arc is refused, <c>construction.piece-too-short</c>, which failed the
    /// whole drawing; before, Kerf made it the whole circle, unsaid, so a DXF arc of 1e-11° came in 4π long at a radius of 2.
    /// The chord is the arc to within r·θ²/8, 1.25e-11 mm even at the largest radius Swarf reads (<see cref="Far"/>), so
    /// nothing is lost that a drawing can show. One whose chord is shorter than <see cref="Closes"/> is dropped and said as left out (<c>Joined</c>).
    /// </summary>
    private static Piece Resolvable(Piece piece) =>
        piece is ConicPiece { Whole: false } c && c.To - c.From < ShortestArc ? new LinePiece(c.Start, c.End) : piece;

    /// <summary>A piece as Kerf's edge, of the same kind (an arc too short for Kerf to resolve, as its chord).</summary>
    public static Edge EdgeOf(Piece piece) => Resolvable(piece) switch
    {
        LinePiece l => Warned.Kept(global::Kerf.Construction.ShapeFactory.Line(l.From.To3D(), l.To.To3D())).Value,
        BezierPiece b => new Bezier([.. b.Points.Select(p => p.To3D())]).Edge,
        ConicPiece c => Conic(c),
        SplinePiece s => new BSpline(s.Control.Select(p => p.To3D()), s.Knots, s.Degree, s.Weights).Edge,
        _ => throw new ArgumentException("A piece of an unknown kind."),
    };

    private static bool IsCircle(ConicPiece c) => Math.Abs(c.Major - c.Minor) <= 1e-9 * c.Major;

    // Kerf's angles for an arc, in degrees: equal for a whole one.
    private static (double From, double To) ConicAngles(ConicPiece c) => c.Whole ? (360.0, 360.0) : (c.From * 180 / Math.PI, c.To * 180 / Math.PI);

    private static Edge Conic(ConicPiece c)
    {
        var plane = Frame3D.At(c.Centre.To3D(), new Vector3D(c.Axis.X, c.Axis.Y, 0), new Vector3D(0, 0, 1));
        var (from, to) = ConicAngles(c);
        // Kerf.Modeling's Edge.MakeCircle and MakeEllipse went in Kerf 0.11.0 (its decision 3039); written here as they made
        // them: a whole conic where the two angles are the same, else the arc counterclockwise from one to the other, an
        // ellipse whose y radius is the larger turned a quarter (Ellipse3D.FromRadii), its angles taken back by as much.
        if (IsCircle(c))
        {
            var circle = new Circle3D(plane, c.Major);
            return from == to ? Warned.Kept(global::Kerf.Construction.ShapeFactory.Circle(circle)).Value
                : Warned.Kept(global::Kerf.Construction.ShapeFactory.FromCurve(Warned.Kept(TrimmedCurve3D.Arc(circle, Angle.FromDegrees(from), Angle.FromDegrees(to))).Value)).Value;
        }

        var ellipse = Ellipse3D.FromRadii(plane, c.Major, c.Minor);
        if (from == to)
        {
            return Warned.Kept(global::Kerf.Construction.ShapeFactory.FromCurve(new EllipseCurve3D(ellipse))).Value;
        }

        const double degree = Math.PI / 180;
        var turned = c.Minor > c.Major ? 90 * degree : 0;
        return Warned.Kept(global::Kerf.Construction.ShapeFactory.Arc(ellipse, Angle.FromRadians(from * degree - turned), Angle.FromRadians(to * degree - turned))).Value;
    }

    // Points this far from the origin (a kilometre) aren't a drawing of a part.
    private const double Far = 1e6;

    private static bool NotFinite(Piece piece) => piece switch
    {
        LinePiece l => !Ok(l.From) || !Ok(l.To),
        BezierPiece b => b.Points.Count > 25 || b.Points.Any(p => !Ok(p)),
        ConicPiece c => !Ok(c.Centre) || !double.IsFinite(c.Major + c.Minor + c.From + c.To) || c.Major > Far,
        SplinePiece s => s.Control.Any(p => !Ok(p)) || s.Knots.Any(k => !double.IsFinite(k)) || s.Weights?.Any(w => !double.IsFinite(w) || w <= 0) == true,
        _ => true,
    };

    private static bool Ok(P2 p) => p.IsFinite && Math.Abs(p.X) < Far && Math.Abs(p.Y) < Far;

    // A polygon's area, positive counter-clockwise (the shoelace formula).
    private static double Area(IReadOnlyList<P2> points)
    {
        double sum = 0;
        for (var i = 0; i < points.Count; i++)
        {
            var (a, b) = (points[i], points[(i + 1) % points.Count]);
            sum += (a.X * b.Y) - (b.X * a.Y);
        }

        return sum / 2;
    }

    /// <summary>How many times a polygon winds round a point, counter-clockwise positive.</summary>
    public static int Winding(IReadOnlyList<P2> polygon, P2 p)
    {
        var w = 0;
        for (var i = 0; i < polygon.Count; i++)
        {
            var (a, b) = (polygon[i], polygon[(i + 1) % polygon.Count]);
            var side = ((b.X - a.X) * (p.Y - a.Y)) - ((p.X - a.X) * (b.Y - a.Y));
            if (a.Y <= p.Y)
            {
                if (b.Y > p.Y && side > 0)
                {
                    w++;
                }
            }
            else if (b.Y <= p.Y && side < 0)
            {
                w--;
            }
        }

        return w;
    }

    // How many times a ray to the right from a point crosses a polygon (even-odd).
    private static int Crossed(IReadOnlyList<P2> polygon, P2 p)
    {
        var n = 0;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var (a, b) = (polygon[i], polygon[j]);
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < ((b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y)) + a.X)
            {
                n++;
            }
        }

        return n;
    }

    /// <summary>A number in invariant culture, for messages.</summary>
    internal static string N(double x) => x.ToString("0.######", CultureInfo.InvariantCulture);

    // The same in a message: with its length, for the document's unit.
    private static string At(double x) => InWords.Figure(x, N(x), 6);
}
