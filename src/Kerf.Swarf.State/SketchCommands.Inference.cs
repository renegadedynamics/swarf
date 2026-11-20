using System.Runtime.CompilerServices;
using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- Inference while drawing (C20): what a click is on, and a line's direction, offered before the click and
    // added with it, never where it would over-constrain the sketch.

    // How near a line's direction must be to another's (parallel, perpendicular) or to a curve's (tangent), in degrees,
    // to be inferred: the same as squaring.
    private const double AlignWithin = SquareWithin;

    // How far from the pointer, in tolerances (each a few pixels), another line counts as nearby for parallel or
    // perpendicular.
    private const double Nearby = 5;

    /// <summary>
    /// The direction a line drawn from a click to a point is inferred to have, as a line of the drawing with {0} for the
    /// new line's id: horizontal or vertical; else perpendicular, parallel or tangent to what it starts from (the line or
    /// arc whose end it joins); else perpendicular or parallel to a line nearby. Null if none is within a few degrees.
    /// </summary>
    private static string? Aligned(SketchView? view, SketchClick start, Point2D end, double? tolerance)
    {
        if (Square(start.At, end) is { } square)
        {
            return $"{square} {{0}}";
        }

        if (view is null || Distance(start.At, end) == 0)
        {
            return null;
        }

        var direction = Math.Atan2(end.Y - start.At.Y, end.X - start.At.X);
        static double Apart(double a, double b)
        {
            // The angle between two directions, as lines (0 to 90°): a line has no way round.
            var d = Math.Abs((a - b) * 180 / Math.PI) % 180;
            return Math.Min(d, 180 - d);
        }

        double Of(SketchLine l) => Math.Atan2(l.End.Y - l.Start.Y, l.End.X - l.Start.X);
        string? Relative(SketchLine l) =>
            Apart(direction, Of(l)) <= AlignWithin ? $"parallel {{0}} {l.Id}"
            : Math.Abs(Apart(direction, Of(l)) - 90) <= AlignWithin ? $"perpendicular {{0}} {l.Id}"
            : null;

        // What it starts from: the line whose end it joins, or the arc it would carry on from smoothly.
        if (start is { Relation: null, Reference: { } joined } && view.Solution.Entities.FirstOrDefault(e => e.Id == joined.Split('.')[0]) is { } from)
        {
            if (from is SketchLine line && Relative(line) is { } relative)
            {
                return relative;
            }

            if (from is SketchArc && Leaving(view, joined) is var (_, d) && Apart(direction, Math.Atan2(d.Y, d.X)) <= AlignWithin)
            {
                return $"tangent {from.Id} {{0}}";
            }
        }

        // A line nearby: the nearest to the end within a few tolerances.
        var near = (tolerance ?? double.PositiveInfinity) * Nearby;
        return view.Solution.Entities.OfType<SketchLine>()
                   .Where(l => start.Reference?.Split('.')[0] != l.Id && ToSegment(end, l.Start, l.End) <= near)
                   .OrderBy(l => ToSegment(end, l.Start, l.End))
                   .Select(Relative).FirstOrDefault(r => r is not null);
    }

    /// <summary>
    /// A shape's lines with only the inferred ones that hold without over-constraining the sketch, tried one by one in
    /// the order they were inferred: a join, then the direction, each judged as a constraint chosen from the toolbar is
    /// (<see cref="Judge"/>). One that would clash with what's there, or that already holds wholly, is left out, so
    /// inference never adds what Kerf would refuse; one that takes away a freedom, though part of it already holds, is
    /// added, with a constraint it makes wholly redundant taken away (said in the bar). What's left out isn't offered in
    /// the preview either, which asks the same.
    /// </summary>
    private static Admission Admitted(AppState s, NodeId node, IReadOnlyList<string> lines, IReadOnlySet<string> inferred)
    {
        if (inferred.Count == 0)
        {
            return new Admission(lines, [], null);
        }

        // Asked once for each graph and shape: where things are changes as the pointer moves, but whether a constraint
        // holds without over-constraining doesn't, so the preview doesn't solve the sketch again for every pixel.
        var key = string.Join('\n', lines.Select(Shapeless));
        var asked = Admissions.GetOrCreateValue(s.Graph);
        lock (asked)
        {
            if (asked.TryGetValue(key, out var known))
            {
                return new Admission([.. lines.Where(l => !inferred.Contains(l) || known.Lines.Contains(Shapeless(l)))], known.Removed, known.Said);
            }
        }

        var kept = lines.Where(l => !inferred.Contains(l)).ToList();
        var removed = new List<string>();
        var said = new List<string>();
        foreach (var line in lines.Where(inferred.Contains))
        {
            var judged = Judge(s, node, removed, kept, line);
            if (judged.Refused is null && judged.Lines is [var only] && only == line)
            {
                kept.Add(line);
                removed.AddRange(judged.Removed);
                if (judged.Said is { } words)
                {
                    said.Add($"{Called(line)} added{words}");
                }
            }
        }

        var admitted = kept.Where(inferred.Contains).Select(Shapeless).ToHashSet(StringComparer.Ordinal);
        var told = said.Count == 0 ? null : string.Join(' ', said);
        lock (asked)
        {
            asked[key] = (admitted, removed, told);
        }

        return new Admission([.. lines.Where(l => !inferred.Contains(l) || admitted.Contains(l))], removed, told);
    }

    /// <summary>A shape's lines as inference admits them, the constraints taken away because what it adds makes them
    /// wholly redundant (by Kerf's id), and what to say of that in the bar.</summary>
    private sealed record Admission(IReadOnlyList<string> Lines, IReadOnlyList<string> Removed, string? Said);

    // An inferred line's constraint, by name: "Coincident", "On".
    private static string Called(string line) => Relations.FirstOrDefault(r => r.Id == line.Split(' ')[0])?.Name ?? line.Split(' ')[0];

    // A line of the drawing without where its points are, for asking whether a shape's constraints hold.
    private static string Shapeless(string line) =>
        line.Split(' ') is [var kind, var id, ..] && Core.Sketching.Drawing.Entities.Contains(kind) ? $"{kind} {id}" : line;

    private static readonly ConditionalWeakTable<Graph, Dictionary<string, (HashSet<string> Lines, IReadOnlyList<string> Removed, string? Said)>> Admissions = new();

    /// <summary>
    /// What a click there would infer, as the preview shows it before the click: each a few words with its symbol
    /// ("● End", "M Midpoint", "_| Perpendicular") and where to show it; only those the click would add, since a shape that
    /// the click finishes is asked whether each holds without over-constraining, as the click asks.
    /// </summary>
    public static IReadOnlyList<(string Words, Point2D At)> Inferred(AppState s, Point2D pointer, double tolerance, bool snapping)
    {
        if (!snapping || s.Sketching is not { Tool: not SketchTool.Select } m || SketchView.Of(s, m.Node) is not { } view)
        {
            return [];
        }

        var click = m.Tool == SketchTool.TangentArc && m.Clicks.Count == 0 ? SnapPoint(view, pointer, tolerance) : Snap(view, pointer, tolerance, snapping);
        if (SizedPoint(s, m, pointer, snapping) is { } sized)
        {
            click = new SketchClick(sized, null);
        }

        var clicks = m.Clicks.Append(click).ToList();
        var needed = m.Tool switch
        {
            SketchTool.Point => 1,
            SketchTool.Line or SketchTool.Rectangle or SketchTool.Circle or SketchTool.TangentArc or SketchTool.Polygon or SketchTool.RoundedRectangle => 2,
            _ => 3,
        };
        var said = new List<(string, Point2D)>();
        if (clicks.Count < needed || m.Tool == SketchTool.TangentArc && (clicks.Count < 2 || TangentArcTo(view, clicks[0], clicks[1].At) is null))
        {
            // Not finished by this click: what it's on, to be asked when the shape is finished.
            if (Word(click) is { } word)
            {
                said.Add((word, click.At));
            }

            return said;
        }

        var (lines, inferred, _) = Shape(s, m, clicks, snapping, tolerance);
        var admitted = Admitted(s, m.Node, lines, inferred).Lines.Where(inferred.Contains).ToList();
        foreach (var line in admitted)
        {
            var words = line.Split(' ');
            var direction = words[0] switch
            {
                "horizontal" => "H Horizontal", "vertical" => "V Vertical", "perpendicular" => "_| Perpendicular",
                "parallel" => "// Parallel", "tangent" => "T Tangent", _ => null,
            };
            if (direction is not null)
            {
                // At the new line's middle, as its symbol will be.
                var (a, b) = (clicks[0].At, clicks[^1].At);
                said.Add((direction, new Point2D((a.X + b.X) / 2, (a.Y + b.Y) / 2)));
                continue;
            }

            // This click's join (the earlier clicks' were shown as they were made).
            if (Joins(line, click) && Word(click) is { } word)
            {
                said.Add((word, click.At));
            }
        }

        return said;
    }

    // Whether a join of the drawing is the one a click infers.
    private static bool Joins(string line, SketchClick c) => c.Relation switch
    {
        "origin" => line.StartsWith("fix ", StringComparison.Ordinal),
        "midpoint" => line.StartsWith("midpoint ", StringComparison.Ordinal) && line.EndsWith(" " + c.Reference, StringComparison.Ordinal),
        "on" => line.StartsWith("on ", StringComparison.Ordinal) && line.EndsWith(" " + c.Reference, StringComparison.Ordinal),
        _ => line.StartsWith($"coincident {c.Reference} ", StringComparison.Ordinal),
    };

    /// <summary>Every word the preview says of what a click will infer, for checking they can all be drawn.</summary>
    public static IReadOnlyList<string> InferenceWords { get; } =
        ["M Midpoint", "On", "+ Origin", "● Centre", "● End", "● Point", "H Horizontal", "V Vertical", "_| Perpendicular", "// Parallel", "T Tangent"];

    /// <summary>What a click is inferred to be on, in a few words with its symbol, or null if it's on nothing.</summary>
    private static string? Word(SketchClick c) => c switch
    {
        { Relation: "midpoint" } => "M Midpoint",
        { Relation: "on" } => "On",
        { Relation: "origin" } => "+ Origin",
        { Reference: { } r } when r.EndsWith(".center", StringComparison.Ordinal) => "● Centre",
        { Reference: { } r } when r.Contains('.', StringComparison.Ordinal) => "● End",
        { Reference: not null } => "● Point",
        _ => null,
    };
}
