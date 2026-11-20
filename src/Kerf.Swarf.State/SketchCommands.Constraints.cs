using System.Globalization;
using System.Numerics;
using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using SketchDrawing = Kerf.Swarf.Core.Sketching.Drawing;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- Constraints and dimensions for what's selected

    /// <summary>What can be done to the selected entities: an id the view's toolbar hears back, and its label.</summary>
    public static IReadOnlyList<(string Id, string Label)> Offers(AppState s)
    {
        if (s.Sketching is not { Selected.Count: > 0 } m || SketchView.Of(s, m.Node) is not { } view)
        {
            return [];
        }

        var kinds = m.Selected.Select(id => KindOf(view, id)).ToList();
        if (kinds.Any(k => k is "constraint" or "other"))
        {
            // A constraint or a dimension, selected in the graph (each is a node; the view shows its symbol selected):
            // what holds the drawing can be deleted, as Delete does, but nothing fits it as it fits a line or a point.
            // One dimension can have its value typed over, in its box where it's drawn.
            var dimension = kinds is ["constraint"] && view.Solution.Sketch.Constraints.First(c => c.Id == m.Selected[0]).IsDimension;
            return kinds.All(k => k == "constraint") ? dimension ? [("edit", "Change value"), ("delete", "Delete")] : [("delete", "Delete")] : [];
        }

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

    // An entity's point (bottom.end) is a point; Kerf knows it only by its entity. What's selected can also be a constraint
    // or a dimension, selected in the graph, which isn't an entity at all (asking Kerf for one as an entity throws), or
    // another of the sketch's nodes, such as a Number.
    private static string KindOf(SketchView view, string id) =>
        id.Contains('.', StringComparison.Ordinal) ? "point" : view.Solution.Entities.FirstOrDefault(e => e.Id == id) switch
        {
            SketchLine => "line",
            SketchCircle => "circle",
            SketchArc => "arc",
            null => view.Solution.Sketch.Constraints.Any(c => c.Id == id) ? "constraint" : "other",
            _ => "point",
        };

    /// <summary>The entities and points whose places put the toolbar beside what's selected: each entity or point itself,
    /// and for a constraint or a dimension, what it holds.</summary>
    public static IEnumerable<string> Beside(SketchView view, IEnumerable<string> selected) =>
        selected.SelectMany(id => view.Solution.Sketch.Constraints.FirstOrDefault(c => c.Id == id) is { } c ? c.References : [id]);

    /// <summary>Does what an offer says to the selected entities, one undo step; the selection is kept to go on with.</summary>
    public static AppState Apply(AppState s, Registry registry, string offer)
    {
        if (s.Sketching is not { Selected.Count: > 0 } m || SketchView.Of(s, m.Node) is not { } view)
        {
            return s;
        }

        var selected = m.Selected;
        if (offer == "edit")
        {
            return EditDimension(s, registry, selected[0]);
        }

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
        Edit(s, node, (sketch, _) => SketchNodes.Add(sketch, lines, SketchText.Reader(s.Graph, node), s.Graph.Settings.Length).Sketch ?? sketch);
}
