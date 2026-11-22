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
    public override P2 Start => Control[0];
    public override P2 End => Control[^1];
    public override IEnumerable<P2> Sample(int n) => Control;
}

/// <summary>One path of a drawing: pieces end to end, closed or not.</summary>
public sealed record DrawnPath(IReadOnlyList<Piece> Pieces, bool Closed);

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
/// A drawing made a sketch (the roadmap's "SVG and DXF into sketches"): its closed paths faces, a path inside another a hole
/// in it, one inside that a face again (the even-odd rule, as SVG fills and a laser cuts), each piece the kind of curve it
/// was (lines, arcs, ellipses, Béziers, B-splines, all exact in Kerf); its open paths open curves. A path whose ends almost
/// meet is left open and said, with the gap, never closed quietly. The node's sketch and its exported C# are both made from
/// one plan of it (<see cref="Plan"/>), so the two can't differ.
/// </summary>
public static class DrawingSketch
{
    /// <summary>The most pieces a drawing may have: a logo of 2,000 Béziers is a hundredth of it.</summary>
    public const int MaxPieces = 200_000;

    /// <summary>Two ends this close are one point: a path ending there is closed.</summary>
    public const double Closes = 1e-6;

    /// <summary>Ends further apart than <see cref="Closes"/> but closer than this are a gap a maker likely meant closed:
    /// said, with the gap, and left open.</summary>
    public const double NearlyCloses = 0.05;

    /// <summary>
    /// What a drawing makes: its closed loops, each face an outer loop and its holes by number, its open paths, the
    /// warnings, or why nothing can be made. Each loop's Kerf wire is kept, so the sketch isn't built twice.
    /// </summary>
    public sealed record Planned(IReadOnlyList<IReadOnlyList<Piece>> Loops, IReadOnlyList<Wire> Wires, IReadOnlyList<(int Outer, IReadOnlyList<int> Holes)> Faces,
                                 IReadOnlyList<IReadOnlyList<Piece>> Open, IReadOnlyList<Notice> Warnings, ErrorValue? Problem);

    /// <summary>The plan of a drawing's sketch (see <see cref="Planned"/>).</summary>
    public static Planned Plan(DrawingData drawing, string name, CancellationToken cancellationToken = default)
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
        var loops = new List<(IReadOnlyList<Piece> Pieces, Wire Wire, IReadOnlyList<P2> Outline, double Area)>();
        var open = new List<IReadOnlyList<Piece>>();
        var gaps = new List<double>();
        var failed = 0;
        foreach (var path in Chained(drawing.Paths, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (path.Pieces.Count == 0)
            {
                continue;
            }

            var gap = (path.Pieces[^1].End - path.Pieces[0].Start).Length;
            var isClosed = path.Closed || gap <= Closes;
            if (!isClosed && gap < NearlyCloses)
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

            try
            {
                var wire = Wire.Make(pieces.Select(EdgeOf));
                if (!wire.IsClosed)
                {
                    failed++;
                    continue;
                }

                var outline = pieces.SelectMany(p => p.Sample(p is LinePiece ? 1 : 16)).ToList();
                var area = Area(outline);
                if (Math.Abs(area) < 1e-12)
                {
                    open.Add(pieces); // a closed path round no area (a line drawn there and back) encloses nothing
                    continue;
                }

                loops.Add((pieces, wire, outline, Math.Abs(area)));
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or ModelingException)
            {
                failed++;
            }
        }

        // Even-odd: a loop's depth is how many others hold it; an even depth is a face, its holes the loops one deeper that
        // it holds directly.
        var boxes = loops.Select(c => (MinX: c.Outline.Min(q => q.X), MinY: c.Outline.Min(q => q.Y), MaxX: c.Outline.Max(q => q.X), MaxY: c.Outline.Max(q => q.Y))).ToList();
        var depth = new int[loops.Count];
        var parent = new int[loops.Count];
        for (var i = 0; i < loops.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            parent[i] = -1;
            var inside = loops[i].Outline[0];
            for (var j = 0; j < loops.Count; j++)
            {
                var box = boxes[j];
                if (i != j && loops[j].Area > loops[i].Area && inside.X >= box.MinX && inside.X <= box.MaxX && inside.Y >= box.MinY && inside.Y <= box.MaxY &&
                    Contains(loops[j].Outline, inside))
                {
                    depth[i]++;
                    if (parent[i] < 0 || loops[j].Area < loops[parent[i]].Area)
                    {
                        parent[i] = j;
                    }
                }
            }
        }

        var faces = new List<(int, IReadOnlyList<int>)>();
        for (var i = 0; i < loops.Count; i++)
        {
            if (depth[i] % 2 == 0)
            {
                faces.Add((i, [.. Enumerable.Range(0, loops.Count).Where(j => parent[j] == i && depth[j] == depth[i] + 1)]));
            }
        }

        if (failed > 0)
        {
            warnings.Add(new Notice("swarf.import-drawing-path-failed",
                $"{(failed == 1 ? "A closed path" : $"{failed} closed paths")} of {name} couldn't be made into a loop Kerf can build a face on (its pieces don't meet), so {(failed == 1 ? "it is" : "they are")} left out.")
            {
                Try = "Check the drawing in the program that made it.",
            });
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

        if (loops.Count == 0 && open.Count == 0)
        {
            return Fails(new ErrorValue("swarf.import-drawing-empty",
                $"{name} holds no curves Swarf can import{(drawing.LeftOut.Count > 0 ? $" (only {string.Join(", ", drawing.LeftOut.Keys)})" : "")}.")
            {
                Try = "A drawing is imported as its paths, lines, arcs and curves; text is better converted to paths (outlines) in the program that made it.",
            });
        }

        return new Planned([.. loops.Select(l => l.Pieces)], [.. loops.Select(l => l.Wire)], faces, open, warnings, null);
    }

    /// <summary>A sketch of a drawing, with its warnings; or why it can't be made.</summary>
    public static Value Build(DrawingData drawing, string name, CancellationToken cancellationToken = default)
    {
        var plan = Plan(drawing, name, cancellationToken);
        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var shapes = new List<Shape>();
        foreach (var (outer, holes) in plan.Faces)
        {
            cancellationToken.ThrowIfCancellationRequested();
            shapes.Add(Mended(Face.Make(plan.Wires[outer], holes.Select(h => plan.Wires[h]))));
        }

        shapes.AddRange(plan.Open.SelectMany(p => p.Select(EdgeOf)).Select(e => (Shape)e));
        return new SketchValue(new Sketch(shapes)) { Warnings = plan.Warnings };
    }

    // A face as Kerf made it, or mended where Kerf finds it invalid (a hole touching its outline): the export's Mended too.
    private static Shape Mended(Face face) => ((Shape)face).IsValid ? face : ((Shape)face).Fix();

    /// <summary>The C# of a drawing's sketch, from the same plan, so the exported program builds what the node gives.</summary>
    public static string CSharp(DrawingData drawing)
    {
        var plan = Plan(drawing, "the drawing");
        if (plan.Problem is { } problem)
        {
            throw new Export.ExportException(problem.Message);
        }

        var code = new System.Text.StringBuilder("new Sketch(new Shape[] {");
        foreach (var (outer, holes) in plan.Faces)
        {
            code.Append("\n            Mended(Face.Make(").Append(WireCode(plan.Loops[outer])).Append(", new Wire[] {");
            code.Append(string.Join(", ", holes.Select(h => WireCode(plan.Loops[h])))).Append(" })),");
        }

        foreach (var piece in plan.Open.SelectMany(p => p))
        {
            code.Append("\n            ").Append(EdgeCode(piece)).Append(',');
        }

        return code.Append(" })").ToString();
    }

    private static string WireCode(IReadOnlyList<Piece> pieces) => $"Wire.Make(new[] {{ {string.Join(", ", pieces.Select(EdgeCode))} }})";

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
        var circle = IsCircle(c);
        return circle
            ? $"Edge.MakeCircle({Operations.Results.CSharp(c.Major)}, {plane}, {Operations.Results.CSharp(from)}, {Operations.Results.CSharp(to)})"
            : $"Edge.MakeEllipse({Operations.Results.CSharp(c.Major)}, {Operations.Results.CSharp(c.Minor)}, {plane}, {Operations.Results.CSharp(from)}, {Operations.Results.CSharp(to)})";
    }

    private static string P(P2 p) => $"new Point3D({Operations.Results.CSharp(p.X)}, {Operations.Results.CSharp(p.Y)}, 0.0)";

    /// <summary>
    /// Open paths that meet end to end joined into one (a DXF's LINEs and ARCs, each its own entity, round one outline;
    /// SVG's separate lines too), turned round where they meet end to end the other way; closed paths as they are. Ends
    /// meet where they are within <see cref="Closes"/>, found by a grid of that size, so a large drawing costs no more
    /// than its pieces. Only ends that meet exactly two paths are joined: at a branch (three or more), each stays apart.
    /// </summary>
    public static IReadOnlyList<DrawnPath> Chained(IReadOnlyList<DrawnPath> paths, CancellationToken cancellationToken = default)
    {
        var result = new List<DrawnPath>();
        var open = new List<List<Piece>?>();
        foreach (var path in paths)
        {
            if (path.Closed || path.Pieces.Count == 0)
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
            // Forward from its end, then back from its start.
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

                    // The joined path now ends where the other did: its far end is this path's, for the next step.
                    ends[Key(forward == 0 ? chain[^1].End : chain[0].Start)] = [i, .. ends.GetValueOrDefault(Key(forward == 0 ? chain[^1].End : chain[0].Start))?.Where(x => x != j) ?? []];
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

    // The pieces of a path with its ends made one point, where it is closed: the last piece ends where the first starts.
    private static IEnumerable<Piece> Joined(IReadOnlyList<Piece> pieces, bool closed)
    {
        for (var i = 0; i < pieces.Count; i++)
        {
            var piece = pieces[i];
            if ((piece.End - piece.Start).Length < 1e-9 && piece is LinePiece)
            {
                continue; // a line of no length (a move drawn to where it was)
            }

            if (closed && i == pieces.Count - 1 && piece is LinePiece line && (line.To - pieces[0].Start).Length > 0)
            {
                yield return line with { To = pieces[0].Start };
                continue;
            }

            yield return piece;
        }

        // A path closed by its file (SVG's Z) whose ends are apart where it ends in a curve: the closing line.
        if (closed && pieces.Count > 0 && pieces[^1] is not LinePiece && (pieces[^1].End - pieces[0].Start).Length > Closes)
        {
            yield return new LinePiece(pieces[^1].End, pieces[0].Start);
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

    // Whether a point is inside a polygon (crossings of a ray to the right).
    private static bool Contains(IReadOnlyList<P2> polygon, P2 p)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var (a, b) = (polygon[i], polygon[j]);
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < ((b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y)) + a.X)
            {
                inside = !inside;
            }
        }

        return inside;
    }
}
