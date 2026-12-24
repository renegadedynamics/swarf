using System.Globalization;
using System.Numerics;
using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Sketching;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- Pattern and offset (C20, 22 November 2026): what's selected copied in a line or round a point, or offset, as a
    // node of its own whose geometry is worked out each time the sketch is solved. Chosen with something selected, as Mirror
    // is; one click places it (where the first copy goes; the point to turn about; the side and distance), the preview
    // showing what it will make; the count is the bar's (typed, or + and −), kept from one pattern to the next.

    /// <summary>Whether a tool makes a pattern or an offset of what was selected.</summary>
    public static bool Copies(SketchTool tool) => tool is SketchTool.PatternLine or SketchTool.PatternCircle or SketchTool.Offset;

    // Chosen: what's selected (a point of an entity stands for it) is what it copies. Nothing selected says what to do.
    private static AppState CopyingTool(AppState s, SketchMode m, SketchTool tool)
    {
        var view = SketchView.Of(s, m.Node);
        var entities = view is null ? [] : m.Selected.Select(id => id.Split('.')[0]).Distinct(StringComparer.Ordinal)
                                               .Where(id => Core.Sketching.SketchGeometry.Drawn(view.Solution).Any(e => e.Id == id && (!e.IsReference || id.Contains('/', StringComparison.Ordinal)))).ToList();
        if (entities.Count == 0)
        {
            return s with
            {
                Sketching = m with
                {
                    Said = new SketchSaid($"{ToolName(tool)} works on what's selected: select the {(tool == SketchTool.Offset ? "chain of lines and arcs to offset (or a circle)" : "lines, circles, arcs and points to copy")} " +
                                          $"with Select{KeyText.Hint("sketch.select")}, Shift adding to the selection, then choose {ToolName(tool)}.", Problem: true),
                },
            };
        }

        var chosen = m with { Tool = tool, Clicks = [], Editing = null, Said = null, Size = null, Held = [], Chosen = entities };
        return Selecting(s with { Sketching = chosen }, chosen, entities);
    }

    /// <summary>The pattern's count in the bar, 1 to 1000, kept from one pattern to the next.</summary>
    public static AppState Count(AppState s, int count) =>
        s.Sketching is { } m ? s with { Sketching = m with { Count = Math.Clamp(count, 1, SketchDerived.Most) } } : s;

    /// <summary>Whether the Offset tool rounds the corners the offset opens.</summary>
    public static AppState RoundCorners(AppState s, bool round) =>
        s.Sketching is { } m ? s with { Sketching = m with { RoundCorners = round } } : s;

    /// <summary>The offset's distance in the bar, in millimetres; none (null) takes it from where the click is.</summary>
    public static AppState OffsetDistance(AppState s, double? distance) =>
        s.Sketching is { } m ? s with { Sketching = m with { Distance = distance is > 0 ? distance : null } } : s;

    // What the click would make: its line of the text form, and its rule, to preview and to add.
    private static (string Line, SketchDerived.Rule Rule)? Placed(AppState s, SketchMode m, SketchView view, Point2D at, double tolerance)
    {
        var chosen = m.Chosen.Where(id => Core.Sketching.SketchGeometry.Drawn(view.Solution).Any(e => e.Id == id)).ToList();
        if (chosen.Count == 0)
        {
            return null;
        }

        var id = DrawingOf(s, m.Node).NewId(m.Tool == SketchTool.Offset ? "offset" : "pattern");
        var of = string.Join(' ', chosen);
        switch (m.Tool)
        {
            case SketchTool.PatternLine:
            {
                // From the first thing chosen's first point to the click: the spacing and the way the copies run, made
                // level or upright within 4° as a line drawn is.
                var start = SketchGeometry.Points(view.Solution.Entity(chosen[0])).Select(p => p.At).FirstOrDefault();
                var (dx, dy) = (at.X - start.X, at.Y - start.Y);
                var spacing = Math.Round(Math.Sqrt(dx * dx + dy * dy), 1);
                if (spacing <= 0)
                {
                    return null;
                }

                var angle = Math.Round(Math.Atan2(dy, dx) * 180 / Math.PI, 1);
                foreach (var square in new[] { -180.0, -90, 0, 90, 180 })
                {
                    angle = Math.Abs(angle - square) <= 4 ? square : angle;
                }

                angle = angle == -180 ? 180 : angle;
                var line = $"pattern-line {id} of {of} count {m.Count} spacing {N(spacing)} mm{(angle == 0 ? "" : $" angle {N(angle)}°")}";
                return (line, new SketchDerived.Line(id, [.. chosen], m.Count, spacing, angle));
            }

            case SketchTool.PatternCircle:
            {
                // About the point clicked: one there (an end, a centre, a point), else the sketch's origin where it's near.
                var centre = Points(view).Where(p => Distance(p.At, at) <= tolerance).OrderBy(p => Distance(p.At, at)).Select(p => p.Reference).FirstOrDefault()
                             ?? (Distance(at, new Point2D(0, 0)) <= tolerance ? SketchNodes.Origin : null);
                if (centre is null)
                {
                    return null;
                }

                var line = $"pattern-circle {id} of {of} count {m.Count}{(centre == SketchNodes.Origin ? "" : $" about {centre}")}";
                return (line, new SketchDerived.Circle(id, [.. chosen], m.Count, centre));
            }

            default:
            {
                // The side the click is on, and (unless one is typed in the bar) how far: the side whose offset passes nearer.
                var distance = m.Distance ?? Math.Max(0.01, Math.Round(chosen.Min(c => SketchGeometry.DistanceTo(view.Solution.Entity(c), at)), 2));
                (string Line, SketchDerived.Rule Rule)? best = null;
                var nearest = double.MaxValue;
                // The side by a hair's offset to each (so a distance too large for one side is still that side, and refused,
                // not quietly put on the other): the one the click is nearer, by which way it lies from the chain.
                var probe = Math.Min(distance, 1e-3);
                foreach (var side in new[] { "outside", "inside", "left", "right" })
                {
                    var made = SketchDerived.Derive([new SketchDerived.Offset(id, [.. chosen], probe, side)], view.Solution);
                    if (made.Refused is not null || made.Shapes.Length == 0)
                    {
                        continue;
                    }

                    var near = made.Shapes.Min(sh => Math.Abs(SketchGeometry.DistanceTo(Shape(sh), at)));
                    if (near < nearest)
                    {
                        (nearest, best) = (near, ($"offset {id} of {of} distance {N(distance)} mm {side}{(m.RoundCorners ? " round" : "")}",
                                                  new SketchDerived.Offset(id, [.. chosen], distance, side, m.RoundCorners)));
                    }
                }

                return best;
            }
        }
    }

    // A derived shape as an entity, for measuring and drawing it.
    private static SketchEntity Shape(SketchDerived.Shape shape) => SketchDerived.Add(new ConstrainedSketch(), shape).Entity(shape.Id);

    // The click: the pattern or offset added, one undo step, what it made selected; refused, saying why, where it can't be made.
    private static AppState CopyingClick(AppState s, SketchMode m, SketchView view, Point2D at, double tolerance)
    {
        if (Placed(s, m, view, at, tolerance) is not var (line, rule))
        {
            return Refuse(s, m, m.Tool switch
            {
                SketchTool.PatternLine => "Click where the first copy goes: the distance from what's copied is the spacing, the way to it the way they run.",
                SketchTool.PatternCircle => "Click the point the copies turn about: a point, an end, a centre, or the sketch's origin.",
                _ => "Click on the side to offset to: the offset is made that far from what's chosen. A chain that branches, or isn't joined, can't be offset.",
            });
        }

        var made = SketchDerived.Derive([rule], view.Solution);
        if (made.Refused is { } refused)
        {
            return Refuse(s, m, refused.Words + ".");
        }

        var done = Edit(s, m.Node, (sketch, _) => SketchNodes.Add(sketch, [line], SketchText.Reader(s.Graph, m.Node), s.Graph.Settings.Length).Sketch ?? sketch);
        if (ReferenceEquals(done.Graph, s.Graph) || done.Sketching is not { } after)
        {
            return Refuse(s, m, $"{ToolName(m.Tool)} couldn't be added to the sketch.");
        }

        var count = made.Shapes.Length;
        var said = m.Tool == SketchTool.Offset
            ? $"Offset {string.Join(", ", rule.Of)} as {rule.Id}: {count} curve{(count == 1 ? "" : "s")}, held {Core.Values.InWords.In($"{Core.Values.InWords.Figure(((SketchDerived.Offset)rule).Distance, N(((SketchDerived.Offset)rule).Distance))} mm", s.Graph.Settings)} from {(rule.Of.Length == 1 ? "it" : "them")}. Change its distance in the inspector, and it follows."
            : $"Patterned {string.Join(", ", rule.Of)} as {rule.Id}: {m.Count} in all. Its count, spacing and angle are values to change in the inspector; the copies follow what they copy.";
        return done with { Sketching = after with { Tool = SketchTool.Select, Chosen = [], Clicks = [], Said = new SketchSaid(said, Problem: false) } };
    }

    // The preview: what a click where the pointer is would make, drawn as the copies or curves will be.
    private static IEnumerable<SketchStroke> CopyingPreview(AppState s, SketchMode m, SketchView view, Point2D pointer, double tolerance)
    {
        if (Placed(s, m, view, pointer, tolerance) is not var (_, rule) || SketchDerived.Derive([rule], view.Solution) is not { Refused: null } made)
        {
            yield break;
        }

        foreach (var shape in made.Shapes)
        {
            var path = shape.Kind == "point" ? [shape.Points[0], shape.Points[0]] : SketchGeometry.Path(Shape(shape));
            for (var i = 0; i + 1 < path.Count; i++)
            {
                yield return new SketchStroke(new Vector3((float)path[i].X, (float)path[i].Y, 0), new Vector3((float)path[i + 1].X, (float)path[i + 1].Y, 0), SketchMark.Preview);
            }
        }
    }
}
