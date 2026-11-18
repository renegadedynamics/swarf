using System.Globalization;
using System.Numerics;
using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Schematiq.Collections;
using SketchDrawing = Kerf.Swarf.Core.Sketching.Drawing;

namespace Kerf.Swarf.State;

/// <summary>What a click does in sketch mode.</summary>
public enum SketchTool
{
    /// <summary>Selects entities, for constraining, dimensioning or deleting.</summary>
    Select,

    /// <summary>A chain of lines, click by click, each starting where the last ended.</summary>
    Line,

    /// <summary>Two corners: four lines, joined, horizontal and vertical.</summary>
    Rectangle,

    /// <summary>The centre, then a point on the rim.</summary>
    Circle,

    /// <summary>The centre, the start, then the end, counter-clockwise.</summary>
    Arc,

    /// <summary>From a line's end (or an arc's), an arc carrying on in its direction, joined and tangent, then its end.</summary>
    TangentArc,

    /// <summary>A point.</summary>
    Point,

    /// <summary>The centre, then a corner: six equal sides, corners on a construction circle (part 3, a starter's shape).</summary>
    Polygon,

    /// <summary>One end's centre, the other's, then how wide: two lines and two tangent arcs.</summary>
    Slot,

    /// <summary>Two corners: four sides and four equal arcs at the corners, tangent.</summary>
    RoundedRectangle,
}

/// <summary>
/// A drag under way in sketch mode (part 4): the sketch node, its drawing, the points grabbed and where they started, where
/// the pointer pressed, the sketch the drag started from, and the last step's sketch and solution (each step starts
/// from the last, as Kerf's drag is meant to be used).
/// </summary>
public sealed record SketchGrab(NodeId Node, SketchDrawing Drawing, IReadOnlyList<string> Points, IReadOnlyList<Point2D> Starts, Point2D At,
                                ConstrainedSketch Start, SketchSolution Solution)
{
    public ConstrainedSketch Last { get; init; } = Start;

    /// <summary>The solution the grab started from, to tell on letting go whether anything moved.</summary>
    public SketchSolution First { get; init; } = Solution;
}

/// <summary>
/// A dimension's label being dragged to a place of its own: the sketch node, the dimension's id, where its label was, the
/// middle of what it measures (a placed label is kept relative to that, so it follows the geometry), and where the
/// pointer pressed.
/// </summary>
public sealed record SketchLabelGrab(NodeId Node, string Dimension, Point2D From, Point2D Anchor, Point2D At)
{
    /// <summary>How far the label is from the middle of what it measures with the pointer at a point.</summary>
    public Point2D OffsetAt(Point2D pointer) => new(From.X + pointer.X - At.X - Anchor.X, From.Y + pointer.Y - At.Y - Anchor.Y);
}

/// <summary>A click in sketch mode: where, and the existing point it snapped to (bottom.end), if it did.</summary>
public sealed record SketchClick(Point2D At, string? Reference);

/// <summary>
/// Sketch mode (C20, docs/constrained-sketches.md part 3): drawing a constrained sketch in the view. The drawing's text
/// stays the source: every tool, constraint, dimension and deletion is an edit to it, one undo step, so what's drawn
/// here reads and saves as text, and an assistant can do the same.
/// </summary>
public sealed record SketchMode(NodeId Node, SketchTool Tool, IReadOnlyList<SketchClick> Clicks, IReadOnlyList<string> Selected, bool Construction)
{
    /// <summary>What to do next, in words, for the view's hint.</summary>
    public string Hint => (Tool, Clicks.Count) switch
    {
        (SketchTool.Select, _) when Selected.Count > 0 => "Choose a constraint or dimension for what's selected, or press Delete. Shift adds to the selection.",
        (SketchTool.Select, _) => "Click lines, circles, arcs and points to select them; near a line's end selects the end.",
        (SketchTool.Line, 0) => "Click where the line starts.",
        (SketchTool.Line, _) => "Click where it ends; click the same point again, or a point already there, to finish the chain.",
        (SketchTool.Rectangle, 0) => "Click one corner.",
        (SketchTool.Rectangle, _) => "Click the opposite corner.",
        (SketchTool.Circle, 0) => "Click the centre.",
        (SketchTool.Circle, _) => "Click a point on the rim.",
        (SketchTool.Arc, 0) => "Click the centre.",
        (SketchTool.Arc, 1) => "Click where the arc starts.",
        (SketchTool.Arc, _) => "Click where it ends, counter-clockwise from the start.",
        (SketchTool.TangentArc, 0) => "Click the end of a line or an arc to carry on from.",
        (SketchTool.TangentArc, _) => "Click where the arc ends: it leaves tangent to what it starts from. Click the same point again to finish.",
        (SketchTool.Polygon, 0) => "Click the centre.",
        (SketchTool.Polygon, _) => "Click a corner: six equal sides. (Add a Polygon from the palette for another number of sides.)",
        (SketchTool.Slot, 0) => "Click the centre of one end.",
        (SketchTool.Slot, 1) => "Click the centre of the other end.",
        (SketchTool.Slot, _) => "Click how wide: the distance from the second centre is the ends' radius.",
        (SketchTool.RoundedRectangle, 0) => "Click one corner.",
        (SketchTool.RoundedRectangle, _) => "Click the opposite corner; the corners are rounded a fifth of the short side.",
        _ => "Click where the point goes.",
    } + " Esc steps back.";
}

/// <summary>Sketch mode's commands (C15: pure, each edit one undo step) and what the view needs from it.</summary>
public static class SketchCommands
{
    // How near a line must be to horizontal or vertical to be made so, as it's drawn.
    private const double SquareWithin = 4;

    /// <summary>Starts sketch mode on a constrained sketch node, selecting it.</summary>
    public static AppState Enter(AppState s, NodeId node) =>
        s.Graph.Find(node) is { Node.Operation: Flow.ConstrainedSketch }
            ? s with { Selected = node, Sketching = new SketchMode(node, SketchTool.Select, [], [], false), Picked = new HashSet<ElementRef>(), Inspecting = null }
            : s;

    /// <summary>
    /// The sketch to draw for the selected node: the node itself if it's a constrained sketch, the sketch a node
    /// belongs to, else the nearest constrained sketch above it (nodes it can see, nearest first); null if none.
    /// </summary>
    public static NodeId? SketchFor(AppState s)
    {
        if (s.Selected is not { } id || s.Graph.Find(id) is not { } place)
        {
            return null;
        }

        if (place.Node.Operation == Flow.ConstrainedSketch)
        {
            return id;
        }

        if (place.Owners.LastOrDefault().Owner is { Operation: Flow.ConstrainedSketch } owner)
        {
            return owner.Id;
        }

        return Tree.Visible(s.Graph, id).Select(v => v.Node).FirstOrDefault(r => r.Operation == Flow.ConstrainedSketch)?.Id;
    }

    public static AppState Exit(AppState s) => s.Sketching is null ? s : s with { Sketching = null };

    /// <summary>
    /// What's selected in the view, and so in the graph (docs/sketch-nodes.md: two ways into the same thing): the node of
    /// the last thing selected (a point's entity), the sketch opened to show it; or, with nothing selected, the sketch.
    /// </summary>
    public static AppState Selecting(AppState s, SketchMode m, IReadOnlyList<string> selected)
    {
        var chosen = m.Node;
        if (selected.Count > 0 && s.Graph.Find(m.Node) is { } place &&
            SketchText.Ids(s.Graph, place.Node).TryGetValue(selected[^1].Split('.')[0], out var node))
        {
            chosen = node;
        }

        var expanded = chosen != m.Node && !s.Expanded.Contains(m.Node) ? new HashSet<NodeId>(s.Expanded) { m.Node } : s.Expanded;
        return s with { Sketching = m with { Selected = selected }, Selected = chosen, Expanded = expanded };
    }

    /// <summary>Sketch mode as it goes on when a node is selected in the graph: the sketch itself, nothing selected in
    /// the view; one of its nodes, that selected in the view; anything else, sketch mode ends.</summary>
    public static SketchMode? Selected(AppState s, NodeId? id)
    {
        if (s.Sketching is not { } m || id is not { } chosen)
        {
            return null;
        }

        if (chosen == m.Node)
        {
            return m with { Selected = [] };
        }

        if (s.Graph.Find(chosen)?.Owners.LastOrDefault().Owner?.Id != m.Node)
        {
            return null;
        }

        var kerf = SketchText.Ids(s.Graph, s.Graph[m.Node]).FirstOrDefault(kv => kv.Value == chosen).Key;
        return m with { Selected = kerf is null ? [] : [kerf], Clicks = [] };
    }

    public static AppState Tool(AppState s, SketchTool tool) =>
        s.Sketching is { } m ? Selecting(s with { Sketching = m with { Tool = tool, Clicks = [] } }, m with { Tool = tool, Clicks = [] }, tool == SketchTool.Select ? m.Selected : []) : s;

    public static AppState Construction(AppState s, bool construction) =>
        s.Sketching is { } m ? s with { Sketching = m with { Construction = construction } } : s;

    /// <summary>Esc: the clicks so far, else the tool (back to selecting), else the selection, else sketch mode.</summary>
    public static AppState Escape(AppState s) => s.Sketching switch
    {
        null => s,
        { Clicks.Count: > 0 } m => s with { Sketching = m with { Clicks = [] } },
        { Tool: not SketchTool.Select } m => s with { Sketching = m with { Tool = SketchTool.Select } },
        { Selected.Count: > 0 } m => Selecting(s, m, []),
        _ => Exit(s),
    };

    // ----- Where things are

    /// <summary>The point a click lands on: an existing point within the tolerance (to join it), or where it was.</summary>
    public static SketchClick Snap(SketchView? view, Point2D at, double tolerance, bool snapping)
    {
        if (!snapping || view is null)
        {
            return new SketchClick(at, null);
        }

        var nearest = Points(view).Select(p => (p.Reference, p.At, Distance: Distance(p.At, at)))
                                  .Where(p => p.Distance <= tolerance).OrderBy(p => p.Distance).FirstOrDefault();
        return nearest.Reference is null ? new SketchClick(at, null) : new SketchClick(nearest.At, nearest.Reference);
    }

    /// <summary>Every point of the solved sketch that can be joined, by its reference.</summary>
    public static IEnumerable<(string Reference, Point2D At)> Points(SketchView view)
    {
        foreach (var e in view.Solution.Entities)
        {
            switch (e)
            {
                case SketchLine l:
                    yield return ($"{l.Id}.start", l.Start);
                    yield return ($"{l.Id}.end", l.End);
                    break;
                case SketchArc a:
                    yield return ($"{a.Id}.start", a.Start);
                    yield return ($"{a.Id}.end", a.End);
                    yield return ($"{a.Id}.center", a.Center);
                    break;
                case SketchCircle c:
                    yield return ($"{c.Id}.center", c.Center);
                    break;
                case SketchPoint p:
                    yield return (p.Id, p.Position);
                    break;
            }
        }
    }

    /// <summary>The point nearest a point, within the tolerance (bottom.end, hole.center, point1), or null.</summary>
    public static string? PointAt(SketchView view, Point2D at, double tolerance) =>
        Points(view).Select(p => (p.Reference, Distance: Distance(p.At, at))).Where(p => p.Distance <= tolerance)
                    .OrderBy(p => p.Distance).Select(p => p.Reference).FirstOrDefault();

    /// <summary>The entity under a point, within the tolerance: the nearest line, circle, arc or point.</summary>
    public static string? EntityAt(SketchView view, Point2D at, double tolerance) =>
        view.Solution.Entities.Select(e => (e.Id, Distance: e switch
            {
                SketchLine l => ToSegment(at, l.Start, l.End),
                SketchCircle c => Math.Abs(Distance(at, c.Center) - c.Radius),
                SketchArc a => OnArc(a, at) ? Math.Abs(Distance(at, a.Center) - a.Radius) : Math.Min(Distance(at, a.Start), Distance(at, a.End)),
                SketchPoint p => Distance(at, p.Position),
                _ => double.MaxValue,
            }))
            .Where(x => x.Distance <= tolerance).OrderBy(x => x.Distance).Select(x => x.Id).FirstOrDefault();

    private static double Distance(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static double ToSegment(Point2D p, Point2D a, Point2D b)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var length = dx * dx + dy * dy;
        var t = length == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / length, 0, 1);
        return Distance(p, new Point2D(a.X + t * dx, a.Y + t * dy));
    }

    private static bool OnArc(SketchArc a, Point2D p)
    {
        var start = Math.Atan2(a.Start.Y - a.Center.Y, a.Start.X - a.Center.X);
        var angle = Math.Atan2(p.Y - a.Center.Y, p.X - a.Center.X) - start;
        while (angle < 0)
        {
            angle += 2 * Math.PI;
        }

        return angle * 180 / Math.PI <= a.SweepAngle;
    }

    // ----- Clicks

    /// <summary>
    /// A click on the sketch's plane: selects, or adds to what a tool is drawing, and when the tool has its clicks,
    /// adds the shape to the drawing with the constraints a maker would expect (joined where it snapped, horizontal or
    /// vertical when drawn nearly so). Snapping and those constraints are refused when <paramref name="snapping"/> is
    /// false (a key held).
    /// </summary>
    public static AppState Click(AppState s, Point2D at, double tolerance, bool snapping, bool adding)
    {
        if (s.Sketching is not { } m)
        {
            return s;
        }

        var view = SketchView.Of(s, m.Node);
        if (m.Tool == SketchTool.Select)
        {
            if (view is null)
            {
                return s;
            }

            // Near a point (a line's end, a centre), the point by itself, as a press there grabs it; else the entity.
            var hit = PointAt(view, at, tolerance) ?? EntityAt(view, at, tolerance);
            var selected = hit is null ? (adding ? m.Selected : [])
                : adding ? (m.Selected.Contains(hit) ? [.. m.Selected.Where(x => x != hit)] : [.. m.Selected, hit])
                : [hit];
            return Selecting(s, m, selected);
        }

        var click = Snap(view, at, tolerance, snapping);
        if (m.Tool == SketchTool.TangentArc && m.Clicks.Count == 0)
        {
            // A tangent arc starts from the end of a line or an arc, or not at all: it needs a direction to carry on in.
            click = Snap(view, at, tolerance, snapping: true);
            if (view is null || Leaving(view, click.Reference) is null)
            {
                return s;
            }
        }

        var clicks = m.Clicks.Append(click).ToList();
        var needed = m.Tool switch
        {
            SketchTool.Point => 1,
            SketchTool.Line or SketchTool.Rectangle or SketchTool.Circle or SketchTool.TangentArc or SketchTool.Polygon or SketchTool.RoundedRectangle => 2,
            _ => 3,
        };
        if (m.Tool is SketchTool.Line or SketchTool.TangentArc && clicks.Count == 2 && Distance(clicks[0].At, clicks[1].At) <= tolerance)
        {
            return s with { Sketching = m with { Clicks = [] } }; // the same point twice: the chain ends
        }

        if (m.Tool == SketchTool.TangentArc && clicks.Count == 2 && (view is null || TangentArcTo(view, clicks[0], clicks[1].At) is null))
        {
            return s; // straight on from the line: no arc goes there, so the click waits for another
        }

        if (clicks.Count < needed)
        {
            return s with { Sketching = m with { Clicks = clicks } };
        }

        var (lines, next) = Shape(s, m, clicks, snapping);
        var edited = Add(s, m.Node, lines);
        return edited with { Sketching = (edited.Sketching ?? m) with { Clicks = next } };
    }

    // The drawing's lines for a finished shape, and the clicks to carry on from (a line chain carries on from its end).
    private static (IReadOnlyList<string> Lines, IReadOnlyList<SketchClick> Next) Shape(AppState s, SketchMode m, List<SketchClick> c, bool snapping)
    {
        var drawing = DrawingOf(s, m.Node);
        var ids = new Queue<string>();
        string Id(string stem)
        {
            // New ids, none taken: the drawing's own next, then counting on past any given here already.
            var id = drawing.NewId(stem);
            var n = int.Parse(id[stem.Length..], CultureInfo.InvariantCulture);
            while (ids.Contains(id))
            {
                id = $"{stem}{++n}";
            }

            ids.Enqueue(id);
            return id;
        }

        var construction = m.Construction ? " construction" : "";
        var lines = new List<string>();
        void Join(string? reference, string point)
        {
            if (reference is not null)
            {
                lines.Add($"coincident {reference} {point}");
            }
        }

        switch (m.Tool)
        {
            case SketchTool.Polygon or SketchTool.Slot or SketchTool.RoundedRectangle:
            {
                // A starter's shape where the clicks put it, held in shape; placing and sizing it is the maker's to do.
                var kind = m.Tool switch { SketchTool.Polygon => "Polygon", SketchTool.Slot => "Slot", _ => "Rounded rectangle" };
                return (Core.Sketching.Starters.Lines(kind, [.. c.Select(x => x.At)], Id, construction), []);
            }

            case SketchTool.Point:
            {
                var id = Id("point");
                lines.Add($"point {id} {P(c[0].At)}{construction}");
                Join(c[0].Reference, id);
                return (lines, []);
            }

            case SketchTool.Line:
            {
                var (a, b) = (c[0], c[1]);
                var id = Id("line");
                lines.Add($"line {id} {P(a.At)} {P(b.At)}{construction}");
                Join(a.Reference, $"{id}.start");
                Join(b.Reference, $"{id}.end");
                if (snapping && Square(a.At, b.At) is { } square)
                {
                    lines.Add($"{square} {id}");
                }

                // Carry on from the end, unless it joined a point already there: a closed loop, or a join, ends it.
                return (lines, b.Reference is null ? [new SketchClick(b.At, $"{id}.end")] : []);
            }

            case SketchTool.Rectangle:
            {
                var (a, b) = (c[0].At, c[1].At);
                var corners = new[] { a, new Point2D(b.X, a.Y), b, new Point2D(a.X, b.Y) };
                var sides = Enumerable.Range(0, 4).Select(_ => Id("line")).ToArray();
                for (var i = 0; i < 4; i++)
                {
                    lines.Add($"line {sides[i]} {P(corners[i])} {P(corners[(i + 1) % 4])}{construction}");
                }

                for (var i = 0; i < 4; i++)
                {
                    lines.Add($"coincident {sides[i]}.end {sides[(i + 1) % 4]}.start");
                }

                lines.Add($"horizontal {sides[0]}");
                lines.Add($"horizontal {sides[2]}");
                lines.Add($"vertical {sides[1]}");
                lines.Add($"vertical {sides[3]}");
                Join(c[0].Reference, $"{sides[0]}.start");
                Join(c[1].Reference, $"{sides[2]}.start");
                return (lines, []);
            }

            case SketchTool.Circle:
            {
                var id = Id("circle");
                var radius = Math.Max(Distance(c[0].At, c[1].At), 1e-3);
                lines.Add($"circle {id} {P(c[0].At)} {N(radius)}{construction}");
                Join(c[0].Reference, $"{id}.center");
                return (lines, []);
            }

            case SketchTool.TangentArc:
            {
                // The click checked there's an arc from here to there.
                var arc = TangentArcTo(SketchView.Of(s, m.Node)!, c[0], c[1].At)!.Value;
                var id = Id("arc");
                var (from, to) = arc.Reversed ? ($"{id}.end", $"{id}.start") : ($"{id}.start", $"{id}.end");
                lines.Add($"arc {id} {P(arc.Centre)} {P(arc.Start)} {P(arc.End)}{construction}");
                Join(c[0].Reference, from);
                lines.Add($"tangent {c[0].Reference!.Split('.')[0]} {id}");
                Join(c[1].Reference, to);
                // Carry on from its far end, as a line chain does, unless that joined a point already there.
                return (lines, c[1].Reference is null ? [new SketchClick(c[1].At, to)] : []);
            }

            default:
            {
                var id = Id("arc");
                lines.Add($"arc {id} {P(c[0].At)} {P(c[1].At)} {P(c[2].At)}{construction}");
                Join(c[0].Reference, $"{id}.center");
                Join(c[1].Reference, $"{id}.start");
                Join(c[2].Reference, $"{id}.end");
                return (lines, []);
            }
        }
    }

    /// <summary>
    /// Where a curve leaves from at one of its ends, and in which direction (a unit vector), for a tangent arc to carry on
    /// from: a line's end going on along it, its start going back the other way; an arc's end going on round it
    /// (counter-clockwise), its start going back. Null for anything else: a centre, a point, nothing.
    /// </summary>
    public static (Point2D At, Point2D Direction)? Leaving(SketchView view, string? reference)
    {
        if (reference?.Split('.') is not [var id, var end and ("start" or "end")] ||
            view.Solution.Entities.FirstOrDefault(e => e.Id == id) is not { } entity)
        {
            return null;
        }

        static Point2D Unit(double x, double y) => Math.Sqrt(x * x + y * y) is var l && l > 0 ? new Point2D(x / l, y / l) : new Point2D(0, 0);
        var atEnd = end == "end";
        (Point2D, Point2D)? leaving = entity switch
        {
            SketchLine l when atEnd => (l.End, Unit(l.End.X - l.Start.X, l.End.Y - l.Start.Y)),
            SketchLine l => (l.Start, Unit(l.Start.X - l.End.X, l.Start.Y - l.End.Y)),
            // Counter-clockwise round an arc is its radius turned a quarter left; back from its start, a quarter right.
            SketchArc a when atEnd => (a.End, Unit(-(a.End.Y - a.Center.Y), a.End.X - a.Center.X)),
            SketchArc a => (a.Start, Unit(a.Start.Y - a.Center.Y, -(a.Start.X - a.Center.X))),
            _ => null,
        };
        return leaving is { Item2: { X: 0, Y: 0 } } ? null : leaving; // a line of no length goes nowhere
    }

    /// <summary>
    /// The arc that leaves the click's end tangent to its curve and ends at a point: its centre, start and end,
    /// counter-clockwise as Kerf takes them, and whether that's reversed (an arc turning right, clockwise from the line,
    /// is the counter-clockwise one from its far end back). Null if there's none: the point straight on along the line,
    /// or straight behind it, where the arc would be a line.
    /// </summary>
    public static (Point2D Centre, Point2D Start, Point2D End, bool Reversed)? TangentArcTo(SketchView view, SketchClick from, Point2D to)
    {
        if (Leaving(view, from.Reference) is not var (p, d))
        {
            return null;
        }

        // The centre is on the line through the start square to the direction, as far along it as puts it as far from the
        // end as from the start: t = |v|² / (2 v·n), with v from the start to the end and n the direction turned left.
        var (vx, vy) = (to.X - p.X, to.Y - p.Y);
        var (nx, ny) = (-d.Y, d.X);
        var across = vx * nx + vy * ny;
        var squared = vx * vx + vy * vy;
        if (squared == 0 || Math.Abs(across) <= Math.Sqrt(squared) * 1e-3) // across is |v| sin θ: within about 0.06° of straight on
        {
            return null;
        }

        var t = squared / (2 * across);
        var centre = new Point2D(p.X + nx * t, p.Y + ny * t);
        return t > 0 ? (centre, p, to, false) : (centre, to, p, true);
    }

    /// <summary>"horizontal" or "vertical" for a line drawn within a few degrees of it, else null.</summary>
    public static string? Square(Point2D a, Point2D b)
    {
        var angle = Math.Abs(Math.Atan2(b.Y - a.Y, b.X - a.X) * 180 / Math.PI);
        return Distance(a, b) == 0 ? null
            : angle <= SquareWithin || angle >= 180 - SquareWithin ? "horizontal"
            : Math.Abs(angle - 90) <= SquareWithin ? "vertical"
            : null;
    }

    private static string N(double x) => (Math.Round(x, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture); // + 0.0: never "-0"

    private static string P(Point2D p) => $"({N(p.X)}, {N(p.Y)})";

    // ----- Constraints and dimensions for what's selected

    /// <summary>What can be done to the selected entities: an id the view's toolbar hears back, and its label.</summary>
    public static IReadOnlyList<(string Id, string Label)> Offers(AppState s)
    {
        if (s.Sketching is not { Selected.Count: > 0 } m || SketchView.Of(s, m.Node) is not { } view)
        {
            return [];
        }

        var kinds = m.Selected.Select(id => KindOf(view, id)).ToList();
        var offers = new List<(string, string)>();
        void Offer(string id, string label) => offers.Add((id, label));
        switch (kinds)
        {
            case ["line"]:
                Offer("horizontal", "Horizontal");
                Offer("vertical", "Vertical");
                Offer("length", "Length");
                break;
            case ["line", "line"]:
                Offer("parallel", "Parallel");
                Offer("perpendicular", "Perpendicular");
                Offer("equal", "Equal");
                Offer("collinear", "Collinear");
                Offer("angle", "Angle");
                break;
            case ["circle" or "arc"]:
                Offer("radius", "Radius");
                Offer("diameter", "Diameter");
                break;
            case ["circle" or "arc", "circle" or "arc"]:
                Offer("equal", "Equal");
                Offer("concentric", "Concentric");
                Offer("tangent", "Tangent");
                break;
            case ["line", "circle" or "arc"] or ["circle" or "arc", "line"]:
                Offer("tangent", "Tangent");
                break;
            case ["point", "point"]:
                Offer("coincident", "Coincident");
                Offer("horizontal", "Horizontal");
                Offer("vertical", "Vertical");
                Offer("distance", "Distance");
                break;
            case ["point", "line"] or ["line", "point"]:
                Offer("on", "On");
                Offer("midpoint", "Midpoint");
                Offer("distance", "Distance");
                break;
            case ["point", "circle" or "arc"] or ["circle" or "arc", "point"]:
                Offer("on", "On");
                break;
        }

        // A point entity can be construction (a helper, not a point of the sketch where a hole goes); a line's end can't.
        if (kinds.Count == 1 && (kinds[0] != "point" || !m.Selected[0].Contains('.', StringComparison.Ordinal)))
        {
            Offer("construction", view.Drawing.IsConstruction(m.Selected[0]) ? "Not construction" : "Construction");
        }

        if (kinds.Count == 1)
        {
            Offer("fix", "Fix");
        }

        Offer("delete", "Delete");
        return offers;
    }

    // An entity's point (bottom.end) is a point; Kerf knows it only by its entity.
    private static string KindOf(SketchView view, string id) => id.Contains('.', StringComparison.Ordinal) ? "point" : view.Solution.Entity(id) switch
    {
        SketchLine => "line",
        SketchCircle => "circle",
        SketchArc => "arc",
        _ => "point",
    };

    /// <summary>Does what an offer says to the selected entities, one undo step; the selection is kept to go on with.</summary>
    public static AppState Apply(AppState s, Registry registry, string offer)
    {
        if (s.Sketching is not { Selected.Count: > 0 } m || SketchView.Of(s, m.Node) is not { } view)
        {
            return s;
        }

        var selected = m.Selected;
        if (offer == "delete")
        {
            // An entity's point can't go by itself, so its entity goes, as in other CAD programs. Taking away only the
            // constraints on the point would quietly unjoin it, with nothing to see.
            var entities = selected.Select(id => id.Split('.')[0]).Distinct(StringComparer.Ordinal).ToList();
            var deleted = Edit(s, m.Node, (sketch, ids) => entities.Aggregate(sketch, (k, id) => ids.TryGetValue(id, out var gone) ? SketchNodes.Without(k, gone) : k));
            return Selecting(deleted, deleted.Sketching ?? m, []);
        }

        if (offer == "construction")
        {
            var construction = !view.Drawing.IsConstruction(selected[0]);
            return Edit(s, m.Node, (sketch, ids) => ids.TryGetValue(selected[0], out var entity)
                ? SketchNodes.With(sketch, entity, n => n.WithArgument("construction", new Literal(new BooleanValue(construction))))
                : sketch);
        }

        // A point entity is its own point; for the rest, the entity.
        var (a, b) = (selected[0], selected.Count > 1 ? selected[1] : null);
        if (offer is "length" or "angle" or "radius" or "diameter" or "distance")
        {
            return Dimension(s, registry, m.Node, view, offer, a, b);
        }

        // Points and curves the right way round: on and midpoint take the point first.
        if (offer is "on" or "midpoint" && b is not null && KindOf(view, a) != "point")
        {
            (a, b) = (b, a);
        }

        var line = b is null ? $"{offer} {a}" : $"{offer} {a} {b}";
        return Add(s, m.Node, [line]);
    }

    // A dimension of what's selected, at what it measures now (so nothing moves), as a new dimension at the end of the
    // sketch, named d1, d2: the maker changes its value there, or makes it refer to a node.
    private static AppState Dimension(AppState s, Registry registry, NodeId node, SketchView view, string kind, string a, string? b)
    {
        Point2D At(string id) => view.Solution.Position(id); // a point entity, or an entity's point (bottom.end)
        double value;
        switch (kind)
        {
            case "length" when view.Solution.Entity(a) is SketchLine l:
                value = Distance(l.Start, l.End);
                break;
            case "radius" or "diameter":
                var radius = view.Solution.Entity(a) switch { SketchCircle c => c.Radius, SketchArc arc => arc.Radius, _ => 0 };
                value = kind == "radius" ? radius : 2 * radius;
                break;
            case "distance" when b is not null:
                // Between two points, or from a point to a line's infinite line.
                var (point, other) = KindOf(view, a) == "point" ? (a, b) : (b, a);
                value = KindOf(view, other) == "line" && view.Solution.Entity(other) is SketchLine ln
                    ? Math.Abs(((ln.End.X - ln.Start.X) * (ln.Start.Y - At(point).Y)) - ((ln.Start.X - At(point).X) * (ln.End.Y - ln.Start.Y))) / Math.Max(Distance(ln.Start, ln.End), 1e-12)
                    : Distance(At(a), At(b));
                (a, b) = (point, other);
                break;
            case "angle" when b is not null && view.Solution.Entity(a) is SketchLine l1 && view.Solution.Entity(b) is SketchLine l2:
                var u = new Vector2((float)(l1.End.X - l1.Start.X), (float)(l1.End.Y - l1.Start.Y));
                var v = new Vector2((float)(l2.End.X - l2.Start.X), (float)(l2.End.Y - l2.Start.Y));
                value = Math.Atan2(u.X * v.Y - u.Y * v.X, Vector2.Dot(u, v)) * 180 / Math.PI;
                break;
            default:
                return s;
        }

        // Typed into the new dimension at what it measures now, unnamed: the maker names it, to use it elsewhere, in the
        // graph (docs/sketch-nodes.md: a sketch's sizes are its named dimensions).
        var measured = $"{Math.Round(value, 3).ToString(CultureInfo.InvariantCulture)}{(kind == "angle" ? "°" : " mm")}";
        return Add(s, node, [b is null ? $"{kind} {a} = {measured}" : $"{kind} {a} {b} = {measured}"]);
    }

    /// <summary>Removes a constraint or dimension (by its id) or an entity (with what refers to it): the inspector's ×.</summary>
    public static AppState Remove(AppState s, NodeId node, string id) =>
        Edit(s, node, (sketch, ids) => ids.TryGetValue(id, out var gone) ? SketchNodes.Without(sketch, gone) : sketch);

    // ----- Edits to the sketch's nodes (docs/sketch-nodes.md, part 2): made to the nodes directly, each one undo step.

    private static SketchDrawing DrawingOf(AppState s, NodeId node) =>
        SketchDrawing.Read(SketchText.Of(s.Graph, s.Graph[node]).Text).Drawing ?? SketchDrawing.Read("").Drawing!;

    // An edit to a sketch's nodes, given Kerf's ids for them: one undo step.
    private static AppState Edit(AppState s, NodeId node, Func<Node, IReadOnlyDictionary<string, NodeId>, Node> change)
    {
        if (s.Graph.Find(node) is not { } place)
        {
            return s;
        }

        var edited = change(place.Node, SketchText.Ids(s.Graph, place.Node));
        return ReferenceEquals(edited, place.Node) ? s : Commands.Edit(s, s.Graph.Replace(edited), s.Selected);
    }

    // New geometry, constraints or dimensions, in the text form, added at the end of the sketch.
    private static AppState Add(AppState s, NodeId node, IReadOnlyList<string> lines) =>
        Edit(s, node, (sketch, _) => SketchNodes.Add(sketch, lines, SketchText.Reader(s.Graph, node)).Sketch ?? sketch);

    // ----- Dragging (part 4): a point or an entity pulled, the sketch following, written back when let go.

    /// <summary>
    /// What a press at a point grabs, in sketch mode with the select tool: the nearest point within the tolerance (a
    /// line's end, a centre, a point), else the nearest entity's points (a line's two ends; a circle's centre; an
    /// arc's centre and ends), which move together. Null if there's nothing there.
    /// </summary>
    public static SketchGrab? Grab(AppState s, Point2D at, double tolerance)
    {
        if (s.Sketching is not { Tool: SketchTool.Select } m || SketchView.Of(s, m.Node) is not { } view || view.State.StartsWith("Not solved", StringComparison.Ordinal))
        {
            return null;
        }

        var point = Points(view).Where(p => Distance(p.At, at) <= tolerance).OrderBy(p => Distance(p.At, at)).Select(p => p.Reference).FirstOrDefault();
        IReadOnlyList<string> points = point is not null ? [point]
            : EntityAt(view, at, tolerance) is { } entity ? view.Solution.Entity(entity) switch
            {
                SketchLine => [$"{entity}.start", $"{entity}.end"],
                SketchCircle => [$"{entity}.center"],
                SketchArc => [$"{entity}.center", $"{entity}.start", $"{entity}.end"],
                _ => [entity],
            }
            : [];
        return points.Count == 0
            ? null
            : new SketchGrab(m.Node, view.Drawing, points, [.. points.Select(view.Solution.Position)], at, view.Solution.Sketch, view.Solution);
    }

    /// <summary>
    /// One step of a drag: the grabbed points pulled after the pointer, from the last step's solution (as Kerf's drag is
    /// meant to be used), each as near its target as the constraints allow and the rest moving as little as it can. A
    /// step the solve refuses keeps the last one: the sketch stops where it can't go.
    /// </summary>
    public static SketchGrab DragTo(SketchGrab grab, Point2D to)
    {
        var (dx, dy) = (to.X - grab.At.X, to.Y - grab.At.Y);
        var drags = grab.Points.Select((p, i) => new SketchDrag(p, new Point2D(grab.Starts[i].X + dx, grab.Starts[i].Y + dy))).ToList();
        var solved = grab.Last.Solve(new SketchSolveOptions { Drag = [.. drags] });
        return solved.TryGetValue(out var solution) ? grab with { Last = solution.Sketch, Solution = solution } : grab;
    }

    /// <summary>Lets go: the drawing written with where the drag left everything, one undo step. Nothing if it didn't move.</summary>
    public static AppState Drop(AppState s, SketchGrab grab) =>
        Unmoved(grab.First, grab.Solution) ? s : Edit(s, grab.Node, (sketch, ids) => SketchNodes.WithPositions(sketch, grab.Solution, ids));

    /// <summary>
    /// Whether every entity is where it was, to a millionth of a millimetre (the drawing is written to a thousandth). By
    /// position, not by identity: Kerf's drag gives a new sketch even where the constraints hold everything still.
    /// </summary>
    private static bool Unmoved(SketchSolution before, SketchSolution after)
    {
        const double tolerance = 1e-6;
        static bool Near(Point2D a, Point2D b) => Math.Abs(a.X - b.X) <= tolerance && Math.Abs(a.Y - b.Y) <= tolerance;
        var was = before.Entities.ToDictionary(e => e.Id, StringComparer.Ordinal);
        return after.Entities.All(e => was.TryGetValue(e.Id, out var w) && (e, w) switch
        {
            (SketchPoint a, SketchPoint b) => Near(a.Position, b.Position),
            (SketchLine a, SketchLine b) => Near(a.Start, b.Start) && Near(a.End, b.End),
            (SketchCircle a, SketchCircle b) => Near(a.Center, b.Center) && Math.Abs(a.Radius - b.Radius) <= tolerance,
            (SketchArc a, SketchArc b) => Near(a.Center, b.Center) && Near(a.Start, b.Start) && Near(a.End, b.End),
            _ => false,
        });
    }

    // ----- Placing a dimension's label by hand: dragged with the select tool, kept in the drawing as "label (dx, dy)".

    /// <summary>
    /// Grabs a dimension's label (a note of the sketch's view that has a dimension) where the pointer pressed, with the
    /// select tool; null for any other note, another tool, or a sketch that didn't solve (its labels aren't where they
    /// belong).
    /// </summary>
    public static SketchLabelGrab? GrabLabel(AppState s, SketchNote note, Point2D at) =>
        s.Sketching is { Tool: SketchTool.Select } m && note.Dimension is { } id &&
        SketchView.Of(s, m.Node) is { } view && !view.State.StartsWith("Not solved", StringComparison.Ordinal)
            ? new SketchLabelGrab(m.Node, id, new Point2D(note.At.X, note.At.Y), new Point2D(note.Anchor.X, note.Anchor.Y), at)
            : null;

    /// <summary>The sketch's view with a label dragged to the pointer, before it's written back; null if the sketch has
    /// gone.</summary>
    public static SketchView? DraggingLabel(AppState s, SketchLabelGrab grab, Point2D pointer)
    {
        if (SketchView.Of(s, grab.Node) is not { } view || SketchDrawing.Read(view.Drawing.WithLabel(grab.Dimension, grab.OffsetAt(pointer))).Drawing is not { } drawing)
        {
            return null;
        }

        var selected = s.Sketching?.Selected.ToHashSet(StringComparer.Ordinal) ?? [];
        return SketchView.OfDrag(drawing, view.Solution, selected);
    }

    /// <summary>Lets a dragged label go: its place written into the dimension's line of the drawing, one undo step.</summary>
    public static AppState PlaceLabel(AppState s, SketchLabelGrab grab, Point2D pointer) =>
        Edit(s, grab.Node, (sketch, ids) => ids.TryGetValue(grab.Dimension, out var dimension) && grab.OffsetAt(pointer) is var o
            ? SketchNodes.With(sketch, dimension, n => n.WithArgument("label", new Literal(new VectorValue(Math.Round(o.X, 3) + 0.0, Math.Round(o.Y, 3) + 0.0, 0))))
            : sketch);

    // ----- The preview, for the view: what the next click will make, drawn from the clicks so far to the pointer.

    /// <summary>The preview's strokes and notes: where the pointer would snap (a dot), whether a line would be made
    /// horizontal or vertical (H, V), and the shape the next click would finish or extend.</summary>
    public static (IReadOnlyList<SketchStroke> Strokes, IReadOnlyList<SketchNote> Notes) Preview(AppState s, Point2D pointer, double tolerance, bool snapping)
    {
        if (s.Sketching is not { Tool: not SketchTool.Select } m)
        {
            return ([], []);
        }

        var view = SketchView.Of(s, m.Node);
        var at = Snap(view, pointer, tolerance, snapping);
        var strokes = new List<SketchStroke>();
        var notes = new List<SketchNote>();
        static Vector3 V(Point2D p) => new((float)p.X, (float)p.Y, 0);
        if (at.Reference is not null)
        {
            notes.Add(new SketchNote(V(at.At), "●", SketchMark.Preview));
        }

        var c = m.Clicks;
        switch (m.Tool)
        {
            case SketchTool.Line when c.Count == 1:
                strokes.Add(new(V(c[0].At), V(at.At), SketchMark.Preview));
                if (snapping && Square(c[0].At, at.At) is { } square)
                {
                    notes.Add(new SketchNote((V(c[0].At) + V(at.At)) / 2, square == "horizontal" ? "H" : "V", SketchMark.Preview));
                }

                break;
            case SketchTool.Rectangle when c.Count == 1:
            {
                var (a, b) = (c[0].At, at.At);
                var corners = new[] { a, new Point2D(b.X, a.Y), b, new Point2D(a.X, b.Y) };
                for (var i = 0; i < 4; i++)
                {
                    strokes.Add(new(V(corners[i]), V(corners[(i + 1) % 4]), SketchMark.Preview));
                }

                break;
            }

            case SketchTool.Circle when c.Count == 1:
                strokes.AddRange(Ring(c[0].At, Distance(c[0].At, at.At), 0, 360));
                break;
            case SketchTool.Polygon when c.Count == 1:
            {
                var r = Distance(c[0].At, at.At);
                var start = Math.Atan2(at.At.Y - c[0].At.Y, at.At.X - c[0].At.X);
                Point2D Corner(int k) => new(c[0].At.X + r * Math.Cos(start + Math.PI * k / 3), c[0].At.Y + r * Math.Sin(start + Math.PI * k / 3));
                for (var k = 0; k < 6; k++)
                {
                    strokes.Add(new(V(Corner(k)), V(Corner(k + 1)), SketchMark.Preview));
                }

                break;
            }

            case SketchTool.Slot when c.Count == 1:
                strokes.Add(new(V(c[0].At), V(at.At), SketchMark.Preview));
                break;
            case SketchTool.Slot when c.Count == 2:
            {
                var r = Distance(c[1].At, at.At);
                strokes.AddRange(Ring(c[0].At, r, 0, 360));
                strokes.AddRange(Ring(c[1].At, r, 0, 360));
                break;
            }

            case SketchTool.RoundedRectangle when c.Count == 1:
            {
                var (a, b) = (c[0].At, at.At);
                var corners = new[] { a, new Point2D(b.X, a.Y), b, new Point2D(a.X, b.Y) };
                for (var i = 0; i < 4; i++)
                {
                    strokes.Add(new(V(corners[i]), V(corners[(i + 1) % 4]), SketchMark.Preview));
                }

                break;
            }
            case SketchTool.Arc when c.Count == 1:
                strokes.Add(new(V(c[0].At), V(at.At), SketchMark.Preview));
                break;
            case SketchTool.TangentArc when c.Count == 1 && view is not null && TangentArcTo(view, c[0], at.At) is var (centre, start, end, _):
            {
                var from = Math.Atan2(start.Y - centre.Y, start.X - centre.X) * 180 / Math.PI;
                var sweep = Math.Atan2(end.Y - centre.Y, end.X - centre.X) * 180 / Math.PI - from;
                while (sweep <= 0)
                {
                    sweep += 360;
                }

                strokes.AddRange(Ring(centre, Distance(centre, start), from, sweep));
                break;
            }

            case SketchTool.Arc when c.Count == 2:
            {
                var start = Math.Atan2(c[1].At.Y - c[0].At.Y, c[1].At.X - c[0].At.X) * 180 / Math.PI;
                var end = Math.Atan2(at.At.Y - c[0].At.Y, at.At.X - c[0].At.X) * 180 / Math.PI;
                var sweep = end - start;
                while (sweep <= 0)
                {
                    sweep += 360;
                }

                strokes.AddRange(Ring(c[0].At, Distance(c[0].At, c[1].At), start, sweep));
                break;
            }
        }

        return (strokes, notes);
    }

    private static IEnumerable<SketchStroke> Ring(Point2D centre, double radius, double start, double sweep)
    {
        var segments = Math.Max(8, (int)Math.Ceiling(Math.Abs(sweep) / 6));
        Vector3 At(int i)
        {
            var a = (start + sweep * i / segments) * Math.PI / 180;
            return new Vector3((float)(centre.X + radius * Math.Cos(a)), (float)(centre.Y + radius * Math.Sin(a)), 0);
        }

        for (var i = 0; i < segments; i++)
        {
            yield return new SketchStroke(At(i), At(i + 1), SketchMark.Preview);
        }
    }
}
