using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Sketching;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.State;

/// <summary>Sketch mode's commands (C15: pure, each edit one undo step) and what the view needs from it.</summary>
public static partial class SketchCommands
{
    // How near a line must be to horizontal or vertical to be made so, as it's drawn.
    private const double SquareWithin = 4;

    /// <summary>Starts sketch mode on a sketch node, selecting it. A sketch with nothing drawn in it yet (a new one, D11 of
    /// docs/format-4.md) says what to do first, as nothing is there to select.</summary>
    public static AppState Enter(AppState s, NodeId node)
    {
        if (s.Graph.Find(node) is not { Node: { Operation: Flow.Sketch } sketch })
        {
            return s;
        }

        // With the frame known now kept, so an edit made before the next results come in is still drawn where it is.
        return KeepingFrame(s with
        {
            Selected = node,
            Sketching = new SketchMode(node, SketchTool.Select, [], [], false)
            {
                Said = Core.Sketching.SketchNodes.NodesOf(sketch).Any(n => Core.Sketching.SketchNodes.InSketchOnly(n.Operation)) ? null : new SketchSaid(EmptyHint, false),
            },
            Picked = new HashSet<ElementRef>(), Inspecting = null, Choosing = null, // a sketch's clicks are its own
        });
    }

    /// <summary>
    /// Starts sketch mode on a sketch from a double-click on it in the view, or on its node's row (C17, C20): as
    /// <see cref="Enter"/> does, and what was double-clicked selected in it, as a click with the Select tool selects it: a
    /// point near where it was (a line's end, a centre), else the line, circle or arc under it. At a point of the model
    /// (where on the sketch, as drawn), within a tolerance (in millimetres of the model); with none, or nothing there, or
    /// its plane not known yet, nothing is selected in it. Given one of a sketch's own nodes (its row), that node is
    /// selected, as selecting its row in sketch mode does.
    /// </summary>
    public static AppState EnterAt(AppState s, NodeId node, System.Numerics.Vector3? at = null, double tolerance = 0)
    {
        var sketch = s.Graph.Find(node)?.Node.Operation == Flow.Sketch ? node : Tree.SketchOf(s.Graph, node);
        if (sketch is not { } drawn)
        {
            return s;
        }

        var entered = Enter(s, drawn);
        if (entered.Sketching is not { } m || m.Node != drawn)
        {
            return entered;
        }

        if (node != drawn)
        {
            return Commands.Select(entered, node);
        }

        if (at is not { } point || Frame(entered, drawn) is not { } frame || SketchView.Of(entered, drawn) is not { } view)
        {
            return entered;
        }

        var (dx, dy, dz) = (point.X - frame.Origin.X, point.Y - frame.Origin.Y, point.Z - frame.Origin.Z);
        var local = new Point2D(dx * frame.XDirection.X + dy * frame.XDirection.Y + dz * frame.XDirection.Z, dx * frame.YDirection.X + dy * frame.YDirection.Y + dz * frame.YDirection.Z);
        return (PointAt(view, local, tolerance) ?? EntityAt(view, local, tolerance)) is { } hit ? Selecting(entered, m, [hit]) : entered;
    }

    /// <summary>What sketch mode says on a sketch with nothing drawn in it yet: where to start, and what a starter chosen
    /// now does (<see cref="Starter"/>).</summary>
    public const string EmptyHint = "Nothing drawn yet. Choose a tool to draw with: Line{hint:sketch.line}, Rectangle{hint:sketch.rectangle}, " +
                                    "Circle{hint:sketch.circle}, Arc{hint:sketch.arc}, Point{hint:sketch.point} or another on the bar; click the origin to start from it. Or choose a starter shape (Rectangle, Circle, Polygon, Slot, " +
                                    "Rounded rectangle, Trapezoid) from the palette: it is drawn in this sketch, centred on its origin and sized by its dimensions.";

    /// <summary>
    /// A starter chosen from the palette while a sketch is open: its shape drawn into that sketch, on its plane, centred on
    /// its origin and sized by its named dimensions, exactly as a new starter sketch holds it, one undo step. Where the
    /// sketch already has something of a name the starter uses (bottom, width), its shape can't go in as it is, and the
    /// matching drawing tool is chosen instead, to draw one with clicks, and that is said.
    /// </summary>
    public static AppState Starter(AppState s, string kind, int sides = 6)
    {
        if (s.Sketching is not { } m || s.Graph.Find(m.Node)?.Node is not { } sketch)
        {
            return s;
        }

        var name = sketch.Name ?? Tree.Label(s.Graph, m.Node);
        var (drawn, refused) = Core.Sketching.SketchNodes.Add(sketch, Core.Sketching.Starters.Of(kind, sides).Split('\n'));
        if (drawn is not null)
        {
            // Through the one way a sketch is written, so its drawing and its model edges are stored of one moment.
            var (redrawn, cant) = Redrawn(s, m.Node, (current, _) => Core.Sketching.SketchNodes.Add(current, Core.Sketching.Starters.Of(kind, sides).Split('\n')).Sketch ?? current);
            if (redrawn is null)
            {
                return s with { Sketching = m with { Said = new SketchSaid(cant!, Problem: true) } };
            }

            var edited = Commands.Edit(s, s.Graph.Replace(redrawn), m.Node);
            var said = $"{kind} drawn in {name}, centred on its origin and sized by its dimensions: change them in the graph, or double-click one here.";
            return edited with { Sketching = m with { Tool = SketchTool.Select, Clicks = [], Editing = null, Size = null, Held = [], Chosen = [], Said = new SketchSaid(said, false) } };
        }

        if (kind == "Trapezoid")
        {
            // No tool draws one with clicks, and the rectangle's would draw something else: so only why, and what to do.
            return s with
            {
                Sketching = m with
                {
                    Said = new SketchSaid($"The Trapezoid starter couldn't go into {name} as it is ({refused?.TrimEnd('.')}). Rename what has the name, or draw it with Line.", Problem: true),
                },
            };
        }

        var tool = kind switch
        {
            "Circle" => SketchTool.Circle,
            "Polygon" => SketchTool.Polygon,
            "Slot" => SketchTool.Slot,
            "Rounded rectangle" => SketchTool.RoundedRectangle,
            _ => SketchTool.Rectangle,
        };
        var chosen = Sides(Tool(s, tool), sides);
        var why = $"The {kind} starter couldn't go into {name} as it is ({refused?.TrimEnd('.')}), so its tool is chosen: draw one with clicks.";
        return chosen with { Sketching = chosen.Sketching! with { Said = new SketchSaid(why, false) } };
    }

    /// <summary>
    /// The sketch to draw for the selected node: the node itself if it's a sketch, the sketch a node
    /// belongs to, else the nearest sketch above it (nodes it can see, nearest first); null if none.
    /// </summary>
    public static NodeId? SketchFor(AppState s)
    {
        if (s.Selected is not { } id || s.Graph.Find(id) is not { } place)
        {
            return null;
        }

        if (place.Node.Operation == Flow.Sketch)
        {
            return id;
        }

        if (place.Owners.LastOrDefault().Owner is { Operation: Flow.Sketch } owner)
        {
            return owner.Id;
        }

        return Tree.Visible(s.Graph, id).Select(v => v.Node).FirstOrDefault(r => r.Operation == Flow.Sketch)?.Id;
    }

    public static AppState Exit(AppState s) => s.Sketching is null ? s : s with { Sketching = null };

    /// <summary>
    /// The plane a sketch is drawn on (D11 of docs/format-4.md), where its own XY is in the model: what sketch mode draws
    /// on and looks square at, and where the view draws the sketch's marks; null while it isn't known. As its result puts
    /// it, where that is in; else from its plane argument as it stands (a standard plane, moved or not; a face, by its
    /// frame; a plane node), where that can be worked out now; else the frame sketch mode last knew, which it keeps while
    /// the results are of an older graph (after every edit, until they come back), or while the sketch's own result is no
    /// sketch (a solve in conflict); else as the sketch's last result put it. It never guesses: a plane taken to be XY
    /// that isn't would put every mark and every click in the wrong place without a word.
    /// </summary>
    public static global::Kerf.Geometry.Frame3D? Frame(AppState s, NodeId sketch) =>
        Known(s, sketch)
        ?? (s.Sketching is { Frame: { } kept } m && m.Node == sketch ? kept : (global::Kerf.Geometry.Frame3D?)null)
        ?? (s.Results.GetValueOrDefault(sketch) is Core.Values.SketchValue { Frame: { } last } ? last : null);

    /// <summary>What sketch mode says, and does, while its sketch's plane isn't known yet: entered before the model was
    /// first worked out. A click would be read on a plane that may not be the sketch's, so it is held back.</summary>
    public const string Working = "The model is being worked out: this sketch's plane isn't known yet. Click again in a moment.";

    // The plane as the state shows it now: the sketch's own result, or its plane argument worked out from what is in; null
    // if neither can be yet.
    private static global::Kerf.Geometry.Frame3D? Known(AppState s, NodeId sketch)
    {
        if (s.ResultOf(sketch) is Core.Values.SketchValue { Frame: { } frame })
        {
            return frame;
        }

        return s.Graph.Find(sketch)?.Node is { } node ? FrameOf(node.Arguments.GetValueOrDefault("plane")) : null;

        global::Kerf.Geometry.Frame3D? FrameOf(Core.Graphs.Argument? argument)
        {
            Core.Values.Value? value = argument switch
            {
                null => Core.Values.PlaneValue.Named("XY"),
                Core.Graphs.Literal { Value: var v } => v,
                Core.Graphs.Selector selector => Selectors.Selection(s, sketch, selector),
                Core.Graphs.NodeReference r => s.ResultOf(r.Node),
                Core.Graphs.Call { Operation: PlaneArguments.Offset } c when c.Arguments.GetValueOrDefault("plane") is var inner &&
                    FrameOf(inner) is { } start && c.Arguments.GetValueOrDefault("distance") is { } distance &&
                    Literals.Value(distance, Registry.Default) is Core.Values.NumberValue d =>
                    new Core.Values.PlaneValue(start.Offset(d.Number)),
                _ => null,
            };
            return value switch
            {
                Core.Values.PlaneValue p => p.Plane,
                Core.Values.FacesValue f => (Planes.PlaneOf(f.Faces, "Plane") as Core.Values.PlaneValue)?.Plane,
                _ => null,
            };
        }
    }

    /// <summary>Sketch mode with the frame it knows now kept (<see cref="Frame"/>), so it has it while the next results
    /// are worked out: called as results come in, and on entering.</summary>
    public static AppState KeepingFrame(AppState s) =>
        s.Sketching is { } m && Known(s, m.Node) is { } known && (m.Frame is not { } was || !SamePlane(was, known))
            ? s with { Sketching = m with { Frame = known } }
            : s;

    /// <summary>Whether two planes are the same, as far as drawing on them goes: their origins, X and normals.</summary>
    public static bool SamePlane(global::Kerf.Geometry.Frame3D a, global::Kerf.Geometry.Frame3D b) =>
        Math.Abs(a.Origin.X - b.Origin.X) + Math.Abs(a.Origin.Y - b.Origin.Y) + Math.Abs(a.Origin.Z - b.Origin.Z) < 1e-6 &&
        Math.Abs(a.XDirection.X - b.XDirection.X) + Math.Abs(a.XDirection.Y - b.XDirection.Y) + Math.Abs(a.XDirection.Z - b.XDirection.Z) < 1e-9 &&
        Math.Abs(a.ZDirection.X - b.ZDirection.X) + Math.Abs(a.ZDirection.Y - b.ZDirection.Y) + Math.Abs(a.ZDirection.Z - b.ZDirection.Z) < 1e-9;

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
        // Showing what's free is about what it selected: another selection lets go of it.
        var free = m.ShowingFree && selected.SequenceEqual(m.Selected);
        return s with { Sketching = m with { Selected = selected, ShowingFree = free }, Selected = chosen, Expanded = expanded };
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

    public static AppState Tool(AppState s, SketchTool tool)
    {
        if (s.Sketching is not { } m)
        {
            return s;
        }

        if (tool == SketchTool.Mirror)
        {
            return MirrorTool(s, m);
        }

        if (Copies(tool))
        {
            return CopyingTool(s, m, tool);
        }

        var chosen = m with { Tool = tool, Clicks = [], Editing = null, Said = null, Size = null, Held = [], Chosen = [] };
        return Selecting(s with { Sketching = chosen }, chosen, tool == SketchTool.Select ? m.Selected : []);
    }

    public static AppState Construction(AppState s, bool construction) =>
        s.Sketching is { } m ? s with { Sketching = m with { Construction = construction } } : s;

    /// <summary>Esc: a dimension being typed over (left as it was), else a refusal the bar says (why something wasn't
    /// done: dismissed, so it's been seen), else a size being typed, the clicks so far, the tool (back to selecting), the
    /// selection, then sketch mode. A passing notice in the bar ("Length added driven") goes with whichever step comes
    /// next, never costing a press of its own.</summary>
    public static AppState Escape(AppState s) => s.Sketching switch
    {
        null => s,
        { Editing: not null } m => s with { Sketching = m with { Editing = null } },
        { Said.Problem: true } m => s with { Sketching = m with { Said = null } },
        { Said: not null } m => Escape(s with { Sketching = m with { Said = null } }),
        { Size: not null } m => s with { Sketching = m with { Size = null } },
        { Clicks.Count: > 0 } or { Tool: SketchTool.Fillet, Chosen.Count: > 0 } => s with { Sketching = s.Sketching with { Clicks = [], Held = [], Chosen = [] } },
        { Tool: SketchTool.Mirror or SketchTool.PatternLine or SketchTool.PatternCircle or SketchTool.Offset } m => Selecting(s with { Sketching = m with { Tool = SketchTool.Select, Chosen = [] } }, m with { Tool = SketchTool.Select, Chosen = [] }, m.Chosen),
        { Tool: not SketchTool.Select } m => s with { Sketching = m with { Tool = SketchTool.Select } },
        { Selected.Count: > 0 } m => Selecting(s, m, []),
        _ => Exit(s),
    };

    // ----- Where things are

    /// <summary>
    /// The point a click lands on, and what it's inferred to be on (C20: inference while drawing): an existing point
    /// within the tolerance (an end, a centre, a point), to join; else a line's or an arc's middle; else the origin; else
    /// the nearest point on a line, circle or arc within the tolerance, to lie on it; else just where it was. None of it
    /// with <paramref name="snapping"/> false (a key held). <paramref name="except"/> is what not to snap to: entities (all
    /// of each) and points (bottom.end), those of a point being dragged.
    /// </summary>
    public static SketchClick Snap(SketchView? view, Point2D at, double tolerance, bool snapping, IReadOnlySet<string>? except = null)
    {
        if (!snapping || view is null)
        {
            return new SketchClick(at, null);
        }

        bool Other(string reference) => except is null || !except.Contains(reference) && !except.Contains(reference.Split('.')[0]);
        var nearest = Points(view).Where(p => Other(p.Reference)).Select(p => (p.Reference, p.At, Distance: Distance(p.At, at)))
                                  .Where(p => p.Distance <= tolerance).OrderBy(p => p.Distance).FirstOrDefault();
        if (nearest.Reference is not null)
        {
            return new SketchClick(nearest.At, nearest.Reference);
        }

        var middle = Core.Sketching.SketchGeometry.Drawn(view.Solution).Where(e => Other(e.Id)).Select(e => (e.Id, At: Core.Sketching.SketchGeometry.Middle(e)))
            .Where(x => x.At is { } p && Distance(p, at) <= tolerance).OrderBy(x => Distance(x.At!.Value, at)).FirstOrDefault();
        if (middle.At is { } mid)
        {
            return new SketchClick(mid, middle.Id) { Relation = "midpoint" };
        }

        if (Distance(at, new Point2D(0, 0)) <= tolerance)
        {
            return new SketchClick(new Point2D(0, 0), "origin") { Relation = "origin" };
        }

        // Along a line, a circle, an arc, an ellipse or a spline: on it, at the nearest point of it, and never a construction
        // helper's... it's as good a thing to lie on as any, so construction counts too. A box round each first, so a sketch
        // of many curves isn't searched point by point for one far from the pointer.
        var on = Core.Sketching.SketchGeometry.Drawn(view.Solution).Where(e => Other(e.Id) && e is not SketchPoint && InBox(Core.Sketching.SketchGeometry.Box(e), at, tolerance))
                     .Select(e => (e.Id, At: Core.Sketching.SketchGeometry.Nearest(e, at))).Where(x => x.At is { } p && Distance(p, at) <= tolerance)
                     .OrderBy(x => Distance(x.At!.Value, at)).FirstOrDefault();
        return on.At is { } point ? new SketchClick(point, on.Id) { Relation = "on" } : new SketchClick(at, null);
    }

    // Whether a point is within the tolerance of a box.
    private static bool InBox((Point2D Min, Point2D Max) box, Point2D p, double tolerance) =>
        p.X >= box.Min.X - tolerance && p.X <= box.Max.X + tolerance && p.Y >= box.Min.Y - tolerance && p.Y <= box.Max.Y + tolerance;

    /// <summary>The point a click lands on for a tangent arc's start: only an existing point (the end it carries on from).</summary>
    private static SketchClick SnapPoint(SketchView? view, Point2D at, double tolerance)
    {
        var nearest = view is null ? default : Points(view).Select(p => (p.Reference, p.At, Distance: Distance(p.At, at)))
                                                         .Where(p => p.Distance <= tolerance).OrderBy(p => p.Distance).FirstOrDefault();
        return nearest.Reference is null ? new SketchClick(at, null) : new SketchClick(nearest.At, nearest.Reference);
    }

    /// <summary>Every point of the solved sketch that can be joined, by its reference: each entity's, as Kerf names them
    /// (<see cref="Core.Sketching.SketchGeometry.Points"/>): a spline's control points and an ellipse's centre and major axis's end among
    /// them.</summary>
    public static IEnumerable<(string Reference, Point2D At)> Points(SketchView view) => Core.Sketching.SketchGeometry.Drawn(view.Solution).SelectMany(Core.Sketching.SketchGeometry.Points);

    /// <summary>The point nearest a point, within the tolerance (bottom.end, hole.center, point1), or null.</summary>
    public static string? PointAt(SketchView view, Point2D at, double tolerance) =>
        Points(view).Select(p => (p.Reference, Distance: Distance(p.At, at))).Where(p => p.Distance <= tolerance)
                    .OrderBy(p => p.Distance).Select(p => p.Reference).FirstOrDefault();

    /// <summary>The entity under a point, within the tolerance: the nearest line, circle, arc or point.</summary>
    public static string? EntityAt(SketchView view, Point2D at, double tolerance) =>
        Core.Sketching.SketchGeometry.Drawn(view.Solution).Where(e => InBox(Core.Sketching.SketchGeometry.Box(e), at, tolerance))
            .Select(e => (e.Id, Distance: Core.Sketching.SketchGeometry.DistanceTo(e, at)))
            .Where(x => x.Distance <= tolerance).OrderBy(x => x.Distance).Select(x => x.Id).FirstOrDefault();

    private static double Distance(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // How far a point is from a segment, its ends included.
    private static double ToSegment(Point2D p, Point2D a, Point2D b)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var length = dx * dx + dy * dy;
        var t = length == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / length, 0, 1);
        return Distance(p, new Point2D(a.X + t * dx, a.Y + t * dy));
    }

    // ----- Clicks

    /// <summary>
    /// A click on the sketch's plane: selects, or adds to what a tool is drawing, and when the tool has its clicks,
    /// adds the shape to the drawing with the constraints a maker would expect (joined where it snapped, horizontal or
    /// vertical when drawn nearly so). Snapping and those constraints are refused when <paramref name="snapping"/> is
    /// false (a key held).
    /// </summary>
    /// <param name="dimension">A dimension whose value the click was on (its label, as drawn), which it selects.</param>
    public static AppState Click(AppState s, Point2D at, double tolerance, bool snapping, bool adding, string? dimension = null)
    {
        if (s.Sketching is not { } sketching)
        {
            return s;
        }

        // A click is a point on the sketch's plane: with the plane not known yet, it can't be read, and is held back.
        if (Frame(s, sketching.Node) is null)
        {
            return s with { Sketching = sketching with { Said = new SketchSaid(Working, false) } };
        }

        // A click anywhere leaves a dimension being typed over as it was, what the bar said, and a size being typed: the
        // click is where the shape goes. What the press it began with said (closing the dimension's box) is kept, once.
        var said = sketching.Said is { OutlastsClick: true } kept ? kept with { OutlastsClick = false } : null;
        var m = sketching.Editing is null && sketching.Said is null && sketching.Size is null ? sketching
            : sketching with { Editing = null, Said = said, Size = null };
        s = ReferenceEquals(m, sketching) ? s : s with { Sketching = m };
        // Model edge picks the model's edges, not points on the plane (PickModelEdge): a click on the plane is said, saying
        // what to click, not taken.
        if (m.Tool == SketchTool.ModelEdge)
        {
            return s with { Sketching = m with { Said = new SketchSaid(ModelEdgeMissed, Problem: true) } };
        }

        var view = SketchView.Of(s, m.Node);
        if (m.Tool == SketchTool.Select)
        {
            if (view is null)
            {
                return s;
            }

            // A dimension's label first, as it's drawn over the geometry; then near a point (a line's end, a centre), the
            // point by itself, as a press there grabs it; else the entity.
            var hit = dimension ?? PointAt(view, at, tolerance) ?? EntityAt(view, at, tolerance);
            var selected = hit is null ? (adding ? m.Selected : [])
                : adding ? (m.Selected.Contains(hit) ? [.. m.Selected.Where(x => x != hit)] : [.. m.Selected, hit])
                : [hit];
            return Selecting(s, m, selected);
        }

        if (Edits(m.Tool))
        {
            // An editing tool's click picks what to change: a corner, the line to mirror about, the piece to trim.
            return view is null ? s : EditClick(s, m, view, at, tolerance);
        }

        var click = Snap(view, at, tolerance, snapping);
        if (m.Tool == SketchTool.TangentArc && m.Clicks.Count == 0)
        {
            // A tangent arc starts from the end of a line or an arc, or not at all: it needs a direction to carry on in.
            click = SnapPoint(view, at, tolerance);
            if (view is null || Leaving(view, click.Reference) is null)
            {
                return s;
            }
        }

        return Place(s, m, view, click, tolerance, snapping);
    }

    // A point given to the tool drawing (a click, or where a typed size puts it): added to its clicks, and when the tool
    // has them all, its shape added to the drawing, with the dimensions that hold any sizes typed for it. A size typed is
    // never "the same point twice", however small it is on screen: it was typed, so it's meant.
    private static AppState Place(AppState s, SketchMode m, SketchView? view, SketchClick click, double tolerance, bool snapping, bool typed = false)
    {
        if (m.Tool == SketchTool.Spline)
        {
            return SplineClick(s, m, click, tolerance, snapping);
        }

        if (!typed && m.Tool == SketchTool.Ellipse && m.Clicks.Count is var had and > 0 &&
            (had == 1 ? Distance(m.Clicks[0].At, click.At) <= tolerance : EllipseOf(m.Clicks[0].At, m.Clicks[1].At, click.At) is null))
        {
            return s; // the axis's end on the centre, or the other reach on the first axis's line: no ellipse, so the click waits
        }

        if (!typed && m is { Tool: SketchTool.Ellipse, Clicks.Count: 2 } && m.Held.Any(h => h.Kind == "major-radius@0") &&
            EllipseOf(m.Clicks[0].At, m.Clicks[1].At, click.At) is { } swapped && swapped.Major != m.Clicks[1].At)
        {
            // Its major radius was typed, so the other axis can't reach further: said, and the click waits.
            return s with
            {
                Sketching = m with
                {
                    Said = new SketchSaid($"The minor radius can't be more than the major radius typed, {s.Graph.Settings.ShowLength(Distance(m.Clicks[0].At, m.Clicks[1].At))}: " +
                                          "click nearer the centre, or type the minor radius.", Problem: true),
                },
            };
        }

        var clicks = m.Clicks.Append(click).ToList();
        var needed = Needed(m.Tool);
        if (!typed && m.Tool is SketchTool.Line or SketchTool.TangentArc && clicks.Count == 2 && Distance(clicks[0].At, clicks[1].At) <= tolerance)
        {
            return s with { Sketching = m with { Clicks = [] } }; // the same point twice: the chain ends
        }

        if (m.Tool == SketchTool.TangentArc && clicks.Count == 2 && (view is null || TangentArcTo(view, clicks[0], clicks[1].At) is null))
        {
            return s; // straight on from the line: no arc goes there, so the click waits for another
        }

        if (!typed && m.Tool == SketchTool.ThreePointArc && clicks.Count == 2 && Distance(clicks[0].At, clicks[1].At) <= tolerance)
        {
            return s; // the end on the start: no arc, so the click waits for another
        }

        if (m.Tool == SketchTool.ThreePointArc && clicks.Count == 3 && ThreePoint(clicks[0].At, clicks[1].At, clicks[2].At) is null)
        {
            return s; // in line with the ends (or on one): no arc passes through it, so the click waits for another
        }

        if (clicks.Count < needed)
        {
            return s with { Sketching = m with { Clicks = clicks } };
        }

        var (shaped, inferred, next, held) = Shape(s, m, clicks, snapping, tolerance);
        // What was inferred is added only where it adds cleanly, as the preview showed.
        var edited = AddHeld(s, m.Node, Admitted(s, m.Node, shaped, inferred), held);
        return edited with { Sketching = (edited.Sketching ?? m) with { Clicks = next, Held = [] } };
    }

    // The drawing's lines for a finished shape, those of them inferred (joins, and a line's direction), and the clicks to
    // carry on from (a line chain carries on from its end).
    private static (IReadOnlyList<string> Lines, IReadOnlySet<string> Inferred, IReadOnlyList<SketchClick> Next, IReadOnlyList<(string Kind, Argument Value)> Held) Shape(AppState s, SketchMode m, List<SketchClick> c, bool snapping, double tolerance)
    {
        // New ids, each free among everything the sketch has and every one given here already.
        var naming = DrawingOf(s, m.Node).Namer();
        string Id(string stem) => naming.Next(stem);

        var construction = m.Construction ? " construction" : "";
        var lines = new List<string>();
        var inferred = new HashSet<string>(StringComparer.Ordinal);
        void Infer(string line)
        {
            lines.Add(line);
            inferred.Add(line);
        }

        // The dimensions that hold the sizes typed for it, each's value as typed: those kept for its last click, and the X
        // and Y typed for its first point (Hold). A line's angle is made here, with the construction line it's measured from.
        var held = m.Held.Where(h => h.Kind != FromXAxis).ToList();

        // A point placed by a typed X and Y held there by them: each a distance from the origin, or, a plain 0, lined up
        // with it; both a plain 0, joined to it, as a click there would be. A rounded rectangle's corner is no point of its
        // own, so its X is held at its upright side's end and its Y at its level side's.
        void Hold(SketchClick click, string xAt, string yAt)
        {
            if (click.Typed is not { } t)
            {
                return;
            }

            var origin = Core.Sketching.SketchNodes.Origin;
            if (t is { X: not null, XZero: true, Y: not null, YZero: true } && xAt == yAt)
            {
                lines.Add($"coincident {xAt} {origin}");
                return;
            }

            if (t.X is { } x)
            {
                if (t.XZero)
                {
                    lines.Add($"vertical {origin} {xAt}");
                }
                else
                {
                    held.Add(($"hdistance {origin} {xAt}", x));
                }
            }

            if (t.Y is { } y)
            {
                if (t.YZero)
                {
                    lines.Add($"horizontal {origin} {yAt}");
                }
                else
                {
                    held.Add(($"vdistance {origin} {yAt}", y));
                }
            }
        }

        // A point held to what its click was inferred to be on: joined to a point, at a middle, on a curve, at the origin.
        void Join(SketchClick click, string point)
        {
            Hold(click, point, point);
            switch (click)
            {
                case { Relation: "midpoint", Reference: { } curve }:
                    Infer($"midpoint {point} {curve}");
                    break;
                case { Relation: "on", Reference: { } curve }:
                    Infer($"on {point} {curve}");
                    break;
                case { Relation: "origin" }:
                    // Held to the sketch's own origin (D11), as the starters are: one form for one idea, and it stays
                    // there whatever the origin is.
                    Infer($"coincident {point} {Core.Sketching.SketchNodes.Origin}");
                    break;
                case { Reference: { } joined }:
                    Infer($"coincident {joined} {point}");
                    break;
            }
        }

        switch (m.Tool)
        {
            case SketchTool.Slot or SketchTool.RoundedRectangle:
            {
                // A starter's shape where the clicks put it, held in shape; placing and sizing it is the maker's to do.
                var kind = m.Tool == SketchTool.Slot ? "Slot" : "Rounded rectangle";
                lines.AddRange(Core.Sketching.Starters.Lines(kind, [.. c.Select(x => x.At)], Id, construction));
                string IdOf(int line) => lines[line].Split(' ')[1];
                if (m.Tool == SketchTool.Slot)
                {
                    Hold(c[0], $"{IdOf(3)}.center", $"{IdOf(3)}.center"); // its first centre, the left arc's
                }
                else
                {
                    // Its sides in order: bottom, a corner, right, a corner, top, a corner, left.
                    var (a, b) = (c[0].At, c[1].At);
                    Hold(c[0], $"{IdOf(a.X <= b.X ? 6 : 2)}.start", $"{IdOf(a.Y <= b.Y ? 0 : 4)}.start");
                }

                return (lines, inferred, [], held);
            }

            case SketchTool.Polygon:
            {
                // Regular, held so by what the maker can see (equal sides, corners on a construction circle), joined where
                // its centre (and a corner) snapped; where it is, how big and which way round are the maker's to hold.
                lines.AddRange(Core.Sketching.Starters.Lines("Polygon", [c[0].At, c[1].At], Id, construction, m.Sides, m.Circumscribed));
                var rim = lines[0].Split(' ')[1];
                Join(c[0], $"{rim}.center");
                if (!m.Circumscribed)
                {
                    Join(c[1], $"{lines.First(l => l.StartsWith("line ", StringComparison.Ordinal)).Split(' ')[1]}.start");
                }

                return (lines, inferred, [], held);
            }

            case SketchTool.CentreRectangle:
            {
                // A rectangle about its centre: the corner clicked and the one opposite it through the centre held
                // symmetric about a construction point there, so a width or a height typed or dimensioned keeps it centred.
                var (o, b) = (c[0].At, c[1].At);
                var a = new Point2D(2 * o.X - b.X, 2 * o.Y - b.Y);
                var corners = new[] { a, new Point2D(b.X, a.Y), b, new Point2D(a.X, b.Y) };
                var sides = Enumerable.Range(0, 4).Select(_ => Id("line")).ToArray();
                for (var i = 0; i < 4; i++)
                {
                    lines.Add($"line {sides[i]} {P(corners[i])} {P(corners[(i + 1) % 4])}{construction}");
                }

                var centre = Id("point");
                lines.Add($"point {centre} {P(o)} construction");
                for (var i = 0; i < 4; i++)
                {
                    lines.Add($"coincident {sides[i]}.end {sides[(i + 1) % 4]}.start");
                }

                lines.AddRange([$"horizontal {sides[0]}", $"horizontal {sides[2]}", $"vertical {sides[1]}", $"vertical {sides[3]}"]);
                lines.Add($"symmetric {sides[0]}.start {sides[2]}.start about {centre}");
                Join(c[0], centre);
                Join(c[1], $"{sides[2]}.start");
                return (lines, inferred, [], held);
            }

            case SketchTool.ThreePointArc:
            {
                // The click checked there's an arc through the three: written counter-clockwise, as Kerf takes arcs, so
                // the first click is its end where it turns the other way.
                var arc = ThreePoint(c[0].At, c[1].At, c[2].At)!.Value;
                var id = Id("arc");
                lines.Add($"arc {id} {P(arc.Centre)} {P(arc.Start)} {P(arc.End)}{construction}");
                var (first, second) = arc.Reversed ? ($"{id}.end", $"{id}.start") : ($"{id}.start", $"{id}.end");
                Join(c[0], first);
                Join(c[1], second);
                if (c[2] is { Relation: null, Reference: { } through })
                {
                    Infer($"on {through} {id}"); // through a point already there: held through it
                }

                return (lines, inferred, [], held);
            }

            case SketchTool.Ellipse:
            {
                // Its centre and its major axis's end joined where they snapped; its axes construction lines whose ends are
                // its quadrant points. The click checked there's an ellipse.
                var (centre, major, minor) = EllipseOf(c[0].At, c[1].At, c[2].At)!.Value;
                var id = Id("ellipse");
                lines.AddRange(EllipseLines(id, centre, major, minor, construction, naming.Named));
                Join(c[0], $"{id}.center");
                if (major == c[1].At)
                {
                    Join(c[1], $"{id}.major");
                }

                return (lines, inferred, [], held);
            }

            case SketchTool.Spline:
            {
                // Its control points where they were clicked, each joined where it snapped. Closed (its last click on its
                // first), it runs from the middle of the leg back to the first point round to there again, held there by a
                // construction line along that leg, so it closes smoothly rather than with a corner (Kerf's splines are
                // open: a start joined to its end alone would close with one).
                var closed = c[^1].Relation == ClosingClick;
                var clicked = closed ? c.Take(c.Count - 1).ToList() : c;
                var id = Id("spline");
                if (!closed)
                {
                    lines.Add($"spline {id} {string.Join(' ', clicked.Select(k => P(k.At)))}{construction}");
                    for (var i = 0; i < clicked.Count; i++)
                    {
                        Join(clicked[i], $"{id}.{Core.Sketching.SketchGeometry.ControlPoint(i, clicked.Count)}");
                    }

                    return (lines, inferred, [], held);
                }

                var (first, last) = (clicked[0].At, clicked[^1].At);
                var middle = new Point2D((first.X + last.X) / 2, (first.Y + last.Y) / 2);
                var count = clicked.Count + 2;
                var leg = naming.Named($"{id}_closing");
                lines.Add($"spline {id} {P(middle)} {string.Join(' ', clicked.Select(k => P(k.At)))} {P(middle)}{construction}");
                lines.Add($"line {leg} {P(last)} {P(first)} construction");
                lines.Add($"coincident {leg}.start {id}.{Core.Sketching.SketchGeometry.ControlPoint(count - 2, count)}");
                lines.Add($"coincident {leg}.end {id}.p1");
                lines.Add($"midpoint {id}.start {leg}");
                lines.Add($"coincident {id}.end {id}.start");
                for (var i = 0; i < clicked.Count; i++)
                {
                    Join(clicked[i], $"{id}.{Core.Sketching.SketchGeometry.ControlPoint(i + 1, count)}");
                }

                return (lines, inferred, [], held);
            }

            case SketchTool.Point:
            {
                var id = Id("point");
                lines.Add($"point {id} {P(c[0].At)}{construction}");
                Join(c[0], id);
                return (lines, inferred, [], held);
            }

            case SketchTool.Line:
            {
                var (a, b) = (c[0], c[1]);
                var id = Id("line");
                lines.Add($"line {id} {P(a.At)} {P(b.At)}{construction}");
                Join(a, $"{id}.start");
                Join(b, $"{id}.end");
                if (m.Held.FirstOrDefault(h => h.Kind == FromXAxis) is { Value: { } angle })
                {
                    // Its angle typed: from the sketch's own X axis, counter-clockwise (draft 37); nothing else inferred of
                    // its direction.
                    held.Add(($"angle {Core.Sketching.SketchNodes.XAxis} {id}", angle));
                }
                else if (snapping && Aligned(SketchView.Of(s, m.Node), a, b.At, tolerance) is { } aligned)
                {
                    Infer(string.Format(CultureInfo.InvariantCulture, aligned, id));
                }

                // Carry on from the end, unless it joined a point already there: a closed loop, or a join, ends it.
                return (lines, inferred, b.Reference is null || b.Relation is not null ? [new SketchClick(b.At, $"{id}.end")] : [], held);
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
                Join(c[0], $"{sides[0]}.start");
                Join(c[1], $"{sides[2]}.start");
                return (lines, inferred, [], held);
            }

            case SketchTool.Circle:
            {
                var id = Id("circle");
                var radius = Math.Max(Distance(c[0].At, c[1].At), 1e-3);
                lines.Add($"circle {id} {P(c[0].At)} {N(radius)}{construction}");
                Join(c[0], $"{id}.center");
                return (lines, inferred, [], held);
            }

            case SketchTool.TangentArc:
            {
                // The click checked there's an arc from here to there.
                var arc = TangentArcTo(SketchView.Of(s, m.Node)!, c[0], c[1].At)!.Value;
                var id = Id("arc");
                var (from, to) = arc.Reversed ? ($"{id}.end", $"{id}.start") : ($"{id}.start", $"{id}.end");
                lines.Add($"arc {id} {P(arc.Centre)} {P(arc.Start)} {P(arc.End)}{construction}");
                Join(c[0], from);
                lines.Add($"tangent {c[0].Reference!.Split('.')[0]} {id}");
                Join(c[1], to);
                // Carry on from its far end, as a line chain does, unless that joined a point already there.
                return (lines, inferred, c[1].Reference is null || c[1].Relation is not null ? [new SketchClick(c[1].At, to)] : [], held);
            }

            default:
            {
                var id = Id("arc");
                lines.Add($"arc {id} {P(c[0].At)} {P(c[1].At)} {P(c[2].At)}{construction}");
                Join(c[0], $"{id}.center");
                Join(c[1], $"{id}.start");
                Join(c[2], $"{id}.end");
                return (lines, inferred, [], held);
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
            Core.Sketching.SketchGeometry.Drawn(view.Solution).FirstOrDefault(e => e.Id == id) is not { } entity)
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
}
