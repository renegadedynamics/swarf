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
        if (start is { Relation: null, Reference: { } joined } && Core.Sketching.SketchGeometry.Drawn(view.Solution).FirstOrDefault(e => e.Id == joined.Split('.')[0]) is { } from)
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
        return Core.Sketching.SketchGeometry.Drawn(view.Solution).OfType<SketchLine>()
                   .Where(l => start.Reference?.Split('.')[0] != l.Id && ToSegment(end, l.Start, l.End) <= near)
                   .OrderBy(l => ToSegment(end, l.Start, l.End))
                   .Select(Relative).FirstOrDefault(r => r is not null);
    }

    /// <summary>
    /// A shape's lines with only the inferred ones that can be added leaving no warning behind, tried one by one in the order
    /// they were inferred: a join, then the direction, each judged as inferred (<see cref="Judge"/>). One that would clash
    /// with what's there, that already holds, or that only partly holds already (Kerf would warn it's partly redundant), or
    /// that would leave any other warning, is left out; nothing is ever substituted for it or taken away for it, so the
    /// click adds exactly what the preview showed, which asks the same.
    /// </summary>
    private static IReadOnlyList<string> Admitted(AppState s, NodeId node, IReadOnlyList<string> lines, IReadOnlySet<string> inferred)
    {
        if (inferred.Count == 0)
        {
            return lines;
        }

        // Asked once for each graph and shape: where things are changes as the pointer moves, but whether a constraint
        // adds cleanly doesn't, so the preview doesn't solve the sketch again for every pixel.
        var key = string.Join('\n', lines.Select(Shapeless));
        var asked = Admissions.GetOrCreateValue(s.Graph);
        lock (asked)
        {
            if (asked.TryGetValue(key, out var known))
            {
                return [.. lines.Where(l => !inferred.Contains(l) || known.Lines.Contains(Shapeless(l)))];
            }
        }

        var kept = lines.Where(l => !inferred.Contains(l)).ToList();
        foreach (var line in lines.Where(inferred.Contains))
        {
            if (Judge(s, node, kept, line, chosen: false).Refused is null)
            {
                kept.Add(line);
            }
        }

        var admitted = kept.Where(inferred.Contains).Select(Shapeless).ToHashSet(StringComparer.Ordinal);
        lock (asked)
        {
            asked[key] = (admitted, null);
        }

        return [.. lines.Where(l => !inferred.Contains(l) || admitted.Contains(l))];
    }

    // An inferred line's constraint, by name: "Coincident", "On".
    private static string Called(string line) => Relations.FirstOrDefault(r => r.Id == line.Split(' ')[0])?.Name ?? line.Split(' ')[0];

    // A line of the drawing without where its points are, for asking whether a shape's constraints hold.
    private static string Shapeless(string line) =>
        line.Split(' ') is [var kind, var id, ..] && Core.Sketching.Drawing.Entities.Contains(kind) ? $"{kind} {id}" : line;

    // What's been asked, for each graph: a shape's inferred lines that add cleanly; or a drop's join, if it does, and what
    // the preview says if it doesn't.
    private static readonly ConditionalWeakTable<Graph, Dictionary<string, (HashSet<string> Lines, string? Note)>> Admissions = new();

    /// <summary>
    /// What a click there would infer, as the preview shows it before the click: each a few words with its symbol
    /// ("● End", "M Midpoint", "⊥ Perpendicular") and where to show it; only those the click would add, since a shape that
    /// the click finishes is asked whether each holds without over-constraining, as the click asks.
    /// </summary>
    public static IReadOnlyList<(string Words, Point2D At)> Inferred(AppState s, Point2D pointer, double tolerance, bool snapping)
    {
        if (!snapping || s.Sketching is not { Tool: not SketchTool.Select } m || Edits(m.Tool) || SketchView.Of(s, m.Node) is not { } view)
        {
            return [];
        }

        var click = m.Tool == SketchTool.TangentArc && m.Clicks.Count == 0 ? SnapPoint(view, pointer, tolerance) : Snap(view, pointer, tolerance, snapping);
        if (SizedPoint(s, m, pointer, snapping) is { } sized)
        {
            click = new SketchClick(sized, null);
        }

        var clicks = m.Clicks.Append(click).ToList();
        var needed = Needed(m.Tool);
        var said = new List<(string, Point2D)>();
        if (clicks.Count < needed || m.Tool == SketchTool.TangentArc && (clicks.Count < 2 || TangentArcTo(view, clicks[0], clicks[1].At) is null) ||
            m.Tool == SketchTool.ThreePointArc && ThreePoint(clicks[0].At, clicks[1].At, clicks[2].At) is null ||
            m.Tool == SketchTool.Ellipse && EllipseOf(clicks[0].At, clicks[1].At, clicks[2].At) is null)
        {
            // Not finished by this click: what it's on, to be asked when the shape is finished.
            if (Word(click) is { } word)
            {
                said.Add((word, click.At));
            }

            return said;
        }

        var (lines, inferred, _, _) = Shape(s, m, clicks, snapping, tolerance);
        var admitted = Admitted(s, m.Node, lines, inferred).Where(inferred.Contains).ToList();
        foreach (var line in admitted)
        {
            var words = line.Split(' ');
            var direction = words[0] switch
            {
                "horizontal" => "H Horizontal", "vertical" => "V Vertical", "perpendicular" => "⊥ Perpendicular",
                "parallel" => "∥ Parallel", "tangent" => "T Tangent", _ => null,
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
        "origin" => line.StartsWith("coincident ", StringComparison.Ordinal) && line.EndsWith(" " + Core.Sketching.SketchNodes.Origin, StringComparison.Ordinal),
        "midpoint" => line.StartsWith("midpoint ", StringComparison.Ordinal) && line.EndsWith(" " + c.Reference, StringComparison.Ordinal),
        "on" => line.StartsWith("on ", StringComparison.Ordinal) && line.EndsWith(" " + c.Reference, StringComparison.Ordinal),
        _ => line.StartsWith($"coincident {c.Reference} ", StringComparison.Ordinal),
    };

    /// <summary>Every word the preview says of what a click will infer, for checking they can all be drawn.</summary>
    public static IReadOnlyList<string> InferenceWords { get; } =
    [
        "M Midpoint", "On", "+ Origin", "● Centre", "● End", "● Point", "H Horizontal", "V Vertical", "⊥ Perpendicular", "∥ Parallel", "T Tangent",
        .. new[] { "Coincident", "On", "Midpoint", "Fix" }.SelectMany(name => new[] { CantSolve, PartlyHolds, LeavesWarning, CantCount }.Select(why => Unclean(why, name)!)).Distinct(),
    ];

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
