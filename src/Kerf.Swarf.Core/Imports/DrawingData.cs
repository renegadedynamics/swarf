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
}

public sealed record LinePiece(P2 From, P2 To) : Piece
{
    public override P2 Start => From;
    public override P2 End => To;
    public override IEnumerable<P2> Sample(int n) => [From];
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
public static class DrawingSketch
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

    /// <summary>The most faces united into one: each union is one of Kerf's Booleans (measured: 20 overlapping discs 0.16 s,
    /// 50 0.34 s, 100 1.2 s).</summary>
    public const int MaxUnited = 100;

    /// <summary>The most faces united in the whole drawing, every group together.</summary>
    public const int MaxDrawingUnited = 200;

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

    /// <summary>The faces Kerf's regions of some loops' curves give, by their places in its list.</summary>
    public sealed record RegionsOf(IReadOnlyList<int> Loops) : Recipe;

    /// <summary>Faces united into one.</summary>
    public sealed record United(IReadOnlyList<Recipe> Parts) : Recipe;

    /// <summary>
    /// What a drawing makes: its loops (each a closed run of pieces), how each face is made of them, its open curves, the
    /// warnings, or why nothing can be made.
    /// </summary>
    public sealed record Planned(IReadOnlyList<IReadOnlyList<Piece>> Loops, IReadOnlyList<Recipe> Faces, IReadOnlyList<IReadOnlyList<Piece>> Open,
                                 IReadOnlyList<IReadOnlyList<Piece>> Construction, IReadOnlyList<Notice> Warnings, ErrorValue? Problem)
    {
        /// <summary>Each loop's meaning: whether its shape is filled, by which rule, and its outline as sampled.</summary>
        public IReadOnlyList<(bool Filled, bool EvenOdd, IReadOnlyList<P2> Outline)> Rules { get; init; } = [];
    }

    private sealed record Loop(IReadOnlyList<Piece> Pieces, IReadOnlyList<P2> Outline, double SignedArea, Box Box, int Shape, bool Filled, bool EvenOdd)
    {
        public bool LinesOnly => Pieces.All(p => p is LinePiece);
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
    public static Planned Plan(DrawingData drawing, string name, CancellationToken cancellationToken = default, FacesFrom facesFrom = FacesFrom.Automatic)
    {
        try
        {
            return Planning(drawing, name, cancellationToken, facesFrom);
        }
        catch (TooMuch e)
        {
            return new Planned([], [], [], [], [], new ErrorValue("swarf.import-drawing-too-tangled", $"{name}: {e.Said}.")
            {
                Try = "Simplify the drawing in the program that made it (unite overlapping shapes, remove where a shape crosses itself), or choose Faces from Every closed path, and import it again.",
            });
        }
    }

    private static Planned Planning(DrawingData drawing, string name, CancellationToken cancellationToken, FacesFrom facesFrom)
    {
        static Planned Fails(ErrorValue e) => new([], [], [], [], [], e);
        var work = new Work(cancellationToken);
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
                construction.Add([.. Joined(path.Pieces, path.Closed)]);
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

            var pieces = Joined(path.Pieces, isClosed).ToList();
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

            loops.Add(new Loop(pieces, outline, area, Box.Of(outline), path.Shape, path.Filled, path.EvenOdd));
        }

        // Which loops cross which, and which cross themselves: their outlines' segments in a grid, the crossings Kerf's regions
        // would face counted as they are found and refused past their limits before anything is handed to Kerf.
        var (crossPairs, selfCrossing, byGroup) = Crossings(loops, work, name);

        // A closed path of no signed area: a line drawn there and back encloses nothing, but a bow tie, crossing itself,
        // paints its two halves; so only one that doesn't cross itself is set aside (as an open curve, or for a filled
        // shape, as painting nothing).
        foreach (var flat in Enumerable.Range(0, loops.Count).Where(i => Math.Abs(loops[i].SignedArea) < 1e-12 && !selfCrossing.Contains(i)).Reverse().ToList())
        {
            if (!loops[flat].Filled)
            {
                open.Add(loops[flat].Pieces);
            }

            loops[flat] = loops[flat] with { Pieces = [] };
        }

        var live = Enumerable.Range(0, loops.Count).Where(i => loops[i].Pieces.Count > 0).ToHashSet();
        var faces = new List<Recipe>();
        var crossedOutlines = 0;
        var splitOutlines = 0;

        // ----- What a cutter reads: the loops of shapes with no fill, nesting even-odd.
        var outlineLoops = Enumerable.Range(0, loops.Count).Where(i => live.Contains(i) && !loops[i].Filled).ToList();
        var crossingOthers = new HashSet<int>(crossPairs.Where(p => !loops[p.A].Filled && !loops[p.B].Filled).SelectMany(p => new[] { p.A, p.B }));
        var nestable = new List<int>();
        foreach (var i in outlineLoops)
        {
            if (selfCrossing.Contains(i))
            {
                if (loops[i].Pieces.Count > MaxRegionPieces)
                {
                    return Fails(TooManyForRegions(name, loops[i].Pieces.Count));
                }

                if (byGroup.GetValueOrDefault(Group(loops, i)) > MaxRegionCrossings)
                {
                    return Fails(TooManyCrossings(name, byGroup[Group(loops, i)]));
                }

                splitOutlines++;
                faces.Add(new RegionsOf([i]));
            }
            else if (crossingOthers.Contains(i))
            {
                crossedOutlines++;
                faces.Add(new FaceOf(i, []));
            }
            else
            {
                nestable.Add(i);
            }
        }

        var (depth, parent) = Nesting(loops, nestable, work);
        foreach (var i in nestable.Where(i => depth[i] % 2 == 0))
        {
            faces.Add(new FaceOf(i, [.. nestable.Where(j => parent[j] == i && depth[j] == depth[i] + 1)]));
        }

        // ----- What an SVG paints: each filled shape by its fill rule, then the painted faces united where they meet.
        var painted = new List<Recipe>();
        foreach (var shape in Enumerable.Range(0, loops.Count).Where(i => live.Contains(i) && loops[i].Filled).GroupBy(i => loops[i].Shape))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var own = shape.ToList();
            var evenOdd = loops[own[0]].EvenOdd;
            var tangled = own.Any(selfCrossing.Contains) || crossPairs.Any(p => own.Contains(p.A) && own.Contains(p.B));
            if (tangled)
            {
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
                continue;
            }

            var (d, up) = Nesting(loops, own, work);
            foreach (var i in own)
            {
                // The region inside i and outside its children: its winding the sum of the turns of i and every loop round it.
                var winding = 0;
                var depthHere = 0;
                for (var j = i; j >= 0; j = up[j])
                {
                    winding += Math.Sign(loops[j].SignedArea);
                    depthHere++;
                }

                var paints = evenOdd ? depthHere % 2 == 1 : winding != 0;
                if (paints)
                {
                    painted.Add(new FaceOf(i, [.. own.Where(j => up[j] == i)]));
                }
            }
        }

        var united = UnitedWhereTheyMeet(loops, painted, crossPairs, work, out var tooMany, out var unitedAll);
        if (tooMany > MaxUnited || unitedAll > MaxDrawingUnited)
        {
            return Fails(new ErrorValue("swarf.import-drawing-too-many-overlapping",
                tooMany > MaxUnited
                    ? Invariant($"{name} has {tooMany:N0} filled shapes overlapping one another, more than the {MaxUnited:N0} Swarf unites in good time.")
                    : Invariant($"{name} has {unitedAll:N0} filled shapes overlapping others, more than the {MaxDrawingUnited:N0} Swarf unites in one drawing in good time."))
            {
                Try = "Unite the shapes in the program that made the file (Path, Union), or choose Faces from Every closed path, and import it again.",
            });
        }

        faces.AddRange(united);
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
                Invariant($"{crossedOutlines:N0} outlines of {name} cross one another, so which is inside which can't be told: each is a face of its own, and they overlap."))
            {
                Try = "Check the drawing: a cutter reading it may cut the overlap twice. Join the outlines in a sketch to make one face.",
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
                Invariant($"{(gaps.Count == 1 ? "A path" : $"{gaps.Count} paths")} of {name} almost close{(gaps.Count == 1 ? "s" : "")}, with a gap of {gaps.Max():0.######} mm{(gaps.Count == 1 ? "" : " at most")}, and {(gaps.Count == 1 ? "is" : "are")} left open, so {(gaps.Count == 1 ? "it makes" : "they make")} no face."))
            {
                Try = "Close the path in the program that made it, or join its ends in a sketch.",
            });
        }

        if (drawing.LeftOut.Count > 0)
        {
            var kinds = string.Join(", ", drawing.LeftOut.Select(k => Invariant($"{k.Value} {k.Key}")));
            warnings.Add(new Notice("swarf.import-drawing-left-out", $"{name}: left out, as Swarf imports only its curves: {kinds}."));
        }

        if (live.Count == 0 && open.Count == 0 && construction.Count == 0)
        {
            return Fails(new ErrorValue("swarf.import-drawing-empty",
                $"{name} holds no curves Swarf can import{(drawing.LeftOut.Count > 0 ? $" (only {string.Join(", ", drawing.LeftOut.Keys)})" : "")}.")
            {
                Try = "A drawing is imported as its paths, lines, arcs and curves; text is better converted to paths (outlines) in the program that made it.",
            });
        }

        return new Planned([.. loops.Select(l => l.Pieces)], faces, open, construction, warnings, null) { Rules = [.. loops.Select(l => (l.Filled, l.EvenOdd, l.Outline))] };
    }

    // The group a loop's crossings count towards for Kerf's regions: its filled shape's, or an outline's own.
    private static (bool Filled, int Key) Group(List<Loop> loops, int i) => loops[i].Filled ? (true, loops[i].Shape) : (false, i);

    private static ErrorValue TooManyCrossings(string name, int count) =>
        new("swarf.import-drawing-too-tangled",
            Invariant($"{name} has a shape whose curves cross {count:N0} times or more, more than the {MaxRegionCrossings:N0} Kerf finds the regions of in good time."))
        {
            Try = "Simplify the shape in the program that made it, or remove where it crosses itself, and import it again.",
        };

    private static ErrorValue TooManyForRegions(string name, int count) =>
        new("swarf.import-drawing-outline-too-large",
            Invariant($"{name} has a shape crossing itself of {count:N0} pieces, more than the {MaxRegionPieces:N0} Kerf finds the regions of in good time."))
        {
            Try = "Simplify the shape in the program that made it, or remove where it crosses itself, and import it again.",
        };

    // How deep each of some loops is among the others (how many hold it), and the smallest that holds it, by a grid of
    // their boxes so a drawing of many loops costs about as many tests as it has loops.
    private static (Dictionary<int, int> Depth, Dictionary<int, int> Parent) Nesting(List<Loop> loops, IReadOnlyList<int> among, Work work)
    {
        var depth = among.ToDictionary(i => i, _ => 0);
        var parent = among.ToDictionary(i => i, _ => -1);
        if (among.Count < 2)
        {
            return (depth, parent);
        }

        var grid = new Grid<int>([.. among.Select(i => loops[i].Box)], among, work);
        foreach (var i in among)
        {
            var inside = loops[i].Outline[0];
            foreach (var j in grid.At(inside))
            {
                work.Add();
                if (i != j && Math.Abs(loops[j].SignedArea) > Math.Abs(loops[i].SignedArea) && loops[j].Box.Holds(inside) && Counted(work, loops[j].Outline) && Winding(loops[j].Outline, inside) != 0)
                {
                    depth[i]++;
                    if (parent[i] < 0 || Math.Abs(loops[j].SignedArea) < Math.Abs(loops[parent[i]].SignedArea))
                    {
                        parent[i] = j;
                    }
                }
            }
        }

        return (depth, parent);
    }

    // A winding test's cost counted: one comparison a segment.
    private static bool Counted(Work work, IReadOnlyList<P2> outline)
    {
        work.Add(outline.Count);
        return true;
    }

    // The painted faces united where they overlap or touch: faces whose outlines cross, or one of which holds a point of
    // the other, grouped; each group of more than one a union. Out: how many faces a group too large to unite had.
    private static List<Recipe> UnitedWhereTheyMeet(List<Loop> loops, List<Recipe> painted, IReadOnlySet<(int A, int B)> crossing, Work work, out int tooMany, out int unitedAll)
    {
        (tooMany, unitedAll) = (0, 0);
        if (painted.Count < 2)
        {
            return painted;
        }

        // A face's outer loops (a region recipe's loops), by which it meets another.
        IReadOnlyList<int> Outers(Recipe r) => r switch { FaceOf f => [f.Outer], RegionsOf g => g.Loops, _ => [] };
        var boxes = painted.Select(r => Outers(r).Select(i => loops[i].Box).Aggregate((a, b) => new Box(Math.Min(a.MinX, b.MinX), Math.Min(a.MinY, b.MinY), Math.Max(a.MaxX, b.MaxX), Math.Max(a.MaxY, b.MaxY)))).ToList();
        var groups = Enumerable.Range(0, painted.Count).ToArray();
        int Find(int x)
        {
            while (groups[x] != x)
            {
                groups[x] = groups[groups[x]];
                x = groups[x];
            }

            return x;
        }

        var grid = new Grid<int>(boxes, Enumerable.Range(0, painted.Count), work);
        var points = new Dictionary<int, HashSet<(long, long)>>();
        HashSet<(long, long)> PointsOf(int i) => points.TryGetValue(i, out var set) ? set
            : points[i] = [.. loops[i].Outline.Select(p => ((long)Math.Round(p.X / 1e-9), (long)Math.Round(p.Y / 1e-9)))];
        for (var a = 0; a < painted.Count; a++)
        {
            foreach (var b in grid.Near(boxes[a]).Where(b => b > a && boxes[a].Meets(boxes[b])))
            {
                work.Add();
                var (oa, ob) = (Outers(painted[a]), Outers(painted[b]));
                var meet = oa.Any(i => ob.Any(j => crossing.Contains((Math.Min(i, j), Math.Max(i, j))) || i == j)) ||
                           oa.Any(i => ob.Any(j => Counted(work, loops[j].Outline) && Winding(loops[j].Outline, loops[i].Outline[0]) != 0 ||
                                                   Counted(work, loops[i].Outline) && Winding(loops[i].Outline, loops[j].Outline[0]) != 0)) ||
                           oa.Any(i => ob.Any(j => Counted(work, loops[i].Outline) && PointsOf(j).Overlaps(PointsOf(i))));
                if (meet)
                {
                    groups[Find(a)] = Find(b);
                }
            }
        }

        var result = new List<Recipe>();
        foreach (var group in Enumerable.Range(0, painted.Count).GroupBy(Find))
        {
            var parts = group.Select(i => painted[i]).ToList();
            tooMany = Math.Max(tooMany, parts.Count);
            unitedAll += parts.Count > 1 ? parts.Count : 0;

            result.Add(parts.Count == 1 ? parts[0] : new United(parts));
        }

        return result;
    }

    // Pairs of loops whose outlines cross (by their sampled segments, in a grid), and loops that cross themselves.
    private static (IReadOnlySet<(int A, int B)> Pairs, IReadOnlySet<int> Self, Dictionary<(bool, int), int> ByGroup) Crossings(List<Loop> loops, Work work, string name)
    {
        var byGroup = new Dictionary<(bool, int), int>();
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
            return (pairs, self, byGroup);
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
                    pairs.Add((Math.Min(s.Loop, t.Loop), Math.Max(s.Loop, t.Loop)));
                }

                // A crossing Kerf's regions would face: within one loop, or between loops of one filled shape. Counted, and
                // refused past the drawing's limit as soon as it is reached, before anything is handed to Kerf.
                if (++all > MaxAllCrossings)
                {
                    throw new TooMuch(Invariant($"its shapes' curves cross one another more than {MaxAllCrossings:N0} times, more than Kerf unites or finds the regions of in good time"));
                }

                var (gs, gt) = (Group(loops, s.Loop), Group(loops, t.Loop));
                if (gs == gt)
                {
                    byGroup[gs] = byGroup.GetValueOrDefault(gs) + 1;
                    if (++counted > MaxDrawingCrossings)
                    {
                        throw new TooMuch(Invariant($"its shapes' curves cross themselves more than {MaxDrawingCrossings:N0} times, more than Kerf finds the regions of in good time"));
                    }
                }
            }
        }

        return (pairs, self, byGroup);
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
    public static Value Build(DrawingData drawing, string name, CancellationToken cancellationToken = default, FacesFrom facesFrom = FacesFrom.Automatic)
    {
        var plan = Plan(drawing, name, cancellationToken, facesFrom);
        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var wires = new Dictionary<int, Wire>();
        Wire WireOf(int i) => wires.TryGetValue(i, out var w) ? w : wires[i] = WireOfLoop(plan.Loops[i]);
        var shapes = new List<Shape>();
        var failed = 0;
        foreach (var recipe in plan.Faces)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                shapes.AddRange(Made(recipe, plan, WireOf, cancellationToken));
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or ModelingException)
            {
                failed++;
            }
        }

        // Open curves, and the construction lines (outlines with no fill where the file fills others): edges of the sketch,
        // never faces.
        shapes.AddRange(plan.Open.Concat(plan.Construction).SelectMany(p => p.Select(EdgeOf)).Select(e => (Shape)e));
        var warnings = plan.Warnings.ToList();
        if (failed > 0)
        {
            warnings.Add(new Notice("swarf.import-drawing-path-failed",
                $"{(failed == 1 ? "A face" : $"{failed} faces")} of {name} couldn't be made by Kerf (pieces that don't meet, or a hole touching its outline), so {(failed == 1 ? "it is" : "they are")} left out.")
            {
                Try = "Check the drawing in the program that made it.",
            });
        }

        return new SketchValue(new Sketch(shapes)) { Warnings = warnings };
    }

    // The faces a recipe makes, by Kerf.
    private static IEnumerable<Shape> Made(Recipe recipe, Planned plan, Func<int, Wire> wire, CancellationToken cancellationToken) => recipe switch
    {
        FaceOf f => [Mended(Face.Make(wire(f.Outer), f.Holes.Select(wire)))],
        RegionsOf r => Regions(r, plan, cancellationToken),
        United u => [Unite(u.Parts.SelectMany(p => Made(p, plan, wire, cancellationToken)).ToList(), cancellationToken)],
        _ => throw new ArgumentException("A recipe of an unknown kind."),
    };

    // The regions of some loops' curves, each kept where its rule keeps it: painted by the fill rule, for a filled shape;
    // every region, for an outline split where it crosses itself.
    private static IEnumerable<Shape> Regions(RegionsOf r, Planned plan, CancellationToken cancellationToken)
    {
        var made = Kerf.Modeling.Operations.MakeRegions(r.Loops.SelectMany(i => plan.Loops[i].Select(EdgeOf)).Select(e => (IShape)e));
        if (!made.TryGetValue(out var sketch))
        {
            throw new InvalidOperationException("No regions.");
        }

        var faces = sketch.Faces();
        return Kept(sketch, r, plan, cancellationToken).Select(k => (Shape)faces[k]);
    }

    /// <summary>Which of Kerf's regions of a recipe's loops are kept: each painted region's place, by a point inside it.</summary>
    public static IReadOnlyList<int> Kept(Sketch regions, RegionsOf r, Planned plan, CancellationToken cancellationToken = default)
    {
        var (filled, evenOdd, _) = plan.Rules[r.Loops[0]];
        var faces = regions.Faces();
        var kept = new List<int>();
        for (var k = 0; k < faces.Count; k++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!filled)
            {
                kept.Add(k);
                continue;
            }

            var inside = Inside(faces[k]);
            var winding = r.Loops.Sum(i => Winding(plan.Rules[i].Outline, inside));
            if (evenOdd ? CrossingCount(r, plan, inside) % 2 == 1 : winding != 0)
            {
                kept.Add(k);
            }
        }

        return kept;
    }

    private static int CrossingCount(RegionsOf r, Planned plan, P2 p) => r.Loops.Sum(i => Crossed(plan.Rules[i].Outline, p));

    // A point inside a face: the middle of its largest triangle, as Kerf meshes it.
    private static P2 Inside(Face face)
    {
        var mesh = ((Shape)face).Triangulate();
        var best = (Area: -1.0, P: new P2());
        foreach (var f in mesh.Faces)
        {
            var p = f.Positions.Span;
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

    private static Shape Unite(List<Shape> faces, CancellationToken cancellationToken)
    {
        var sketch = new Sketch([faces[0]]);
        foreach (var face in faces.Skip(1))
        {
            cancellationToken.ThrowIfCancellationRequested();
            sketch = sketch.Add(new Sketch([face])).Value;
        }

        return sketch.Shape;
    }

    // A loop's wire: Kerf's polygon for straight lines alone (linear in their number), else its edges joined.
    private static Wire WireOfLoop(IReadOnlyList<Piece> pieces)
    {
        if (pieces.All(p => p is LinePiece))
        {
            return Wire.MakePolygon(pieces.Select(p => p.Start.To3D()));
        }

        var wire = Wire.Make(pieces.Select(EdgeOf));
        return wire.IsClosed ? wire : throw new InvalidOperationException("Its pieces don't meet.");
    }

    // A face as Kerf made it, or mended where Kerf finds it invalid (a hole touching its outline): the export's Mended too.
    private static Shape Mended(Face face) => ((Shape)face).IsValid ? face : ((Shape)face).Fix();

    /// <summary>The C# of a drawing's sketch, from the same plan, so the exported program builds what the node gives.</summary>
    public static string CSharp(DrawingData drawing, FacesFrom facesFrom = FacesFrom.Automatic)
    {
        var plan = Plan(drawing, "the drawing", default, facesFrom);
        if (plan.Problem is { } problem)
        {
            throw new Export.ExportException(problem.Message);
        }

        var code = new System.Text.StringBuilder("new Sketch(new Shape[] {");
        foreach (var recipe in plan.Faces)
        {
            code.Append("\n            ").Append(RecipeCode(recipe, plan)).Append(',');
        }

        foreach (var piece in plan.Open.Concat(plan.Construction).SelectMany(p => p))
        {
            code.Append("\n            ").Append(EdgeCode(piece)).Append(',');
        }

        return code.Append(" })").ToString();
    }

    private static string RecipeCode(Recipe recipe, Planned plan) => recipe switch
    {
        FaceOf f => $"Mended(Face.Make({WireCode(plan.Loops[f.Outer])}, new Wire[] {{ {string.Join(", ", f.Holes.Select(h => WireCode(plan.Loops[h])))} }}))",
        RegionsOf r => RegionsCode(r, plan),
        United u => $"DrawingUnited(new Shape[] {{ {string.Join(", ", u.Parts.Select(p => RecipeCode(p, plan)))} }})",
        _ => throw new Export.ExportException("A drawing's face of a kind Swarf can't write."),
    };

    // Kerf's regions, the kept ones by their places, worked out now as the node works them out.
    private static string RegionsCode(RegionsOf r, Planned plan)
    {
        var made = Kerf.Modeling.Operations.MakeRegions(r.Loops.SelectMany(i => plan.Loops[i].Select(EdgeOf)).Select(e => (IShape)e));
        var kept = made.TryGetValue(out var sketch) ? Kept(sketch, r, plan) : [];
        return $"DrawingRegions(new Edge[] {{ {string.Join(", ", r.Loops.SelectMany(i => plan.Loops[i]).Select(EdgeCode))} }}, new[] {{ {string.Join(", ", kept)} }})";
    }

    private static string WireCode(IReadOnlyList<Piece> pieces) => pieces.All(p => p is LinePiece)
        ? $"Wire.MakePolygon(new[] {{ {string.Join(", ", pieces.Select(p => P(p.Start)))} }})"
        : $"Wire.Make(new[] {{ {string.Join(", ", pieces.Select(EdgeCode))} }})";

    private static string EdgeCode(Piece piece) => piece switch
    {
        LinePiece l => $"Edge.MakeLine({P(l.From)}, {P(l.To)})",
        BezierPiece b => $"Edge.MakeBezier(new[] {{ {string.Join(", ", b.Points.Select(P))} }})",
        ConicPiece c => ConicCode(c),
        SplinePiece s => $"Edge.MakeBSpline(new[] {{ {string.Join(", ", s.Control.Select(P))} }}, new[] {{ {string.Join(", ", s.Knots.Select(Operations.Results.CSharp))} }}, {s.Degree}" +
                         (s.Weights is null ? ")" : $", new[] {{ {string.Join(", ", s.Weights.Select(Operations.Results.CSharp))} }})"),
        _ => throw new Export.ExportException("A drawing's curve of a kind Swarf can't write."),
    };

    private static string ConicCode(ConicPiece c)
    {
        var plane = $"new Plane({P(c.Centre)}, new Vector3D({Operations.Results.CSharp(c.Axis.X)}, {Operations.Results.CSharp(c.Axis.Y)}, 0.0), new Vector3D(0.0, 0.0, 1.0))";
        var (from, to) = ConicAngles(c);
        return IsCircle(c)
            ? $"Edge.MakeCircle({Operations.Results.CSharp(c.Major)}, {plane}, {Operations.Results.CSharp(from)}, {Operations.Results.CSharp(to)})"
            : $"Edge.MakeEllipse({Operations.Results.CSharp(c.Major)}, {Operations.Results.CSharp(c.Minor)}, {plane}, {Operations.Results.CSharp(from)}, {Operations.Results.CSharp(to)})";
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
    // a closing line added (never the last line bent to the start, which would lose its corner).
    private static IEnumerable<Piece> Joined(IReadOnlyList<Piece> pieces, bool closed)
    {
        var kept = pieces.Where(p => !(p is LinePiece && (p.End - p.Start).Length < 1e-9)).ToList();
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

    /// <summary>A piece as Kerf's edge, of the same kind.</summary>
    public static Edge EdgeOf(Piece piece) => piece switch
    {
        LinePiece l => Edge.MakeLine(l.From.To3D(), l.To.To3D()),
        BezierPiece b => Edge.MakeBezier([.. b.Points.Select(p => p.To3D())]),
        ConicPiece c => Conic(c),
        SplinePiece s => Edge.MakeBSpline(s.Control.Select(p => p.To3D()), s.Knots, s.Degree, s.Weights),
        _ => throw new ArgumentException("A piece of an unknown kind."),
    };

    private static bool IsCircle(ConicPiece c) => Math.Abs(c.Major - c.Minor) <= 1e-9 * c.Major;

    // Kerf's angles for an arc, in degrees: equal for a whole one.
    private static (double From, double To) ConicAngles(ConicPiece c) => c.Whole ? (360.0, 360.0) : (c.From * 180 / Math.PI, c.To * 180 / Math.PI);

    private static Edge Conic(ConicPiece c)
    {
        var plane = new Plane(c.Centre.To3D(), new Vector3D(c.Axis.X, c.Axis.Y, 0), new Vector3D(0, 0, 1));
        var (from, to) = ConicAngles(c);
        return IsCircle(c) ? Edge.MakeCircle(c.Major, plane, from, to) : Edge.MakeEllipse(c.Major, c.Minor, plane, from, to);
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
}
