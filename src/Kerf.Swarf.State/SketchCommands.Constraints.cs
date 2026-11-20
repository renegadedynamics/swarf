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

    /// <summary>
    /// A constraint or dimension Kerf's solver takes, as sketch mode offers it (C20): its word in the drawing (the id the
    /// toolbar and the palette hear back), its name, the symbol the view marks it with (so the toolbar's button looks as
    /// the constraint does on the sketch), whether it's a dimension, what it can be put on, as selections of kinds
    /// ("point", "line", "curve" for a circle or an arc, "arc"), and that in words, for saying why it can't be.
    /// </summary>
    public sealed record SketchRelation(string Id, string Name, string Symbol, bool IsDimension, string[][] Fits, string Needs)
    {
        /// <summary>Its label on the toolbar and in the palette: its symbol, then its name; just its name where the symbol is
        /// a word of it (On, Fix), which the view shows on the sketch.</summary>
        public string Label => Symbol == "·" ? Name : $"{Symbol} {Name}";
    }

    /// <summary>
    /// Every constraint and dimension the solver supports that a sketch's drawing can say, in the order the toolbar offers
    /// them: each with every selection it applies to, so none is reachable only by typing the drawing. (Kerf's ellipse
    /// radii and its references to a face aren't here, as a drawing has no ellipses or faces.)
    /// </summary>
    public static IReadOnlyList<SketchRelation> Relations { get; } =
    [
        new("coincident", "Coincident", "●", false, [["point", "point"]], "two points"),
        new("horizontal", "Horizontal", "H", false, [["line"], ["point", "point"]], "a line, or two points to put level"),
        new("vertical", "Vertical", "V", false, [["line"], ["point", "point"]], "a line, or two points to put one above the other"),
        new("parallel", "Parallel", "//", false, [["line", "line"]], "two lines"),
        new("perpendicular", "Perpendicular", "_|", false, [["line", "line"]], "two lines"),
        new("collinear", "Collinear", "—", false, [["line", "line"]], "two lines"),
        new("equal", "Equal", "=", false, [["line", "line"], ["curve", "curve"]], "two lines, or two circles or arcs"),
        new("tangent", "Tangent", "T", false, [["line", "curve"], ["curve", "curve"]], "a line and a circle or an arc, or two circles or arcs"),
        new("concentric", "Concentric", "○", false, [["curve", "curve"]], "two circles or arcs"),
        new("on", "On", "·", false, [["point", "line"], ["point", "curve"]], "a point and a line, a circle or an arc"),
        new("midpoint", "Midpoint", "M", false, [["point", "line"], ["point", "arc"]], "a point and a line or an arc"),
        new("symmetric", "Symmetric", "S", false, [["point", "point", "line"], ["point", "point", "point"]],
            "two points, then the line or the point to mirror them about"),
        new("fix", "Fix", "·", false, [["point"], ["line"], ["curve"]], "one point, line, circle or arc"),
        new("length", "Length", "↔", true, [["line"]], "a line"),
        new("distance", "Distance", "↔", true, [["point", "point"], ["point", "line"]], "two points, or a point and a line"),
        new("hdistance", "Horizontal distance", "↔", true, [["point", "point"]], "two points"),
        new("vdistance", "Vertical distance", "↕", true, [["point", "point"]], "two points"),
        new("radius", "Radius", "R", true, [["curve"]], "a circle or an arc"),
        new("diameter", "Diameter", "Ø", true, [["curve"]], "a circle or an arc"),
        new("angle", "Angle", "°", true, [["line", "line"]], "two lines"),
        new("arc-angle", "Arc angle", "°", true, [["arc"]], "an arc"),
    ];

    // Whether a kind of thing selected is what a selection asks for: a circle or an arc is a curve.
    private static bool Is(string kind, string wanted) => kind == wanted || wanted == "curve" && kind is "circle" or "arc";

    /// <summary>The selected things put in the order a relation takes them (a point before what it's on, the axis of a
    /// symmetry last), if they're a selection it fits; null if they aren't.</summary>
    private static IReadOnlyList<string>? Ordered(SketchRelation relation, IReadOnlyList<string> selected, IReadOnlyList<string> kinds)
    {
        foreach (var fit in relation.Fits.Where(f => f.Length == selected.Count))
        {
            if (fit.Length == 3)
            {
                // Two points and what they mirror about: a line wherever it was picked, else the last point picked.
                var axis = kinds.Select((k, i) => (k, i)).Where(x => x.k == "line").Select(x => x.i).DefaultIfEmpty(2).First();
                var rest = Enumerable.Range(0, 3).Where(i => i != axis).ToList();
                if (rest.All(i => kinds[i] == "point") && Is(kinds[axis], fit[2]))
                {
                    return [selected[rest[0]], selected[rest[1]], selected[axis]];
                }

                continue;
            }

            if (fit.Length == 1 ? Is(kinds[0], fit[0]) : Is(kinds[0], fit[0]) && Is(kinds[1], fit[1]))
            {
                return selected;
            }

            if (fit.Length == 2 && Is(kinds[1], fit[0]) && Is(kinds[0], fit[1]))
            {
                return [selected[1], selected[0]];
            }
        }

        return null;
    }

    /// <summary>
    /// What can be done to what's selected: the constraints and dimensions that apply to it (each with its symbol and name),
    /// then construction, and delete; for a dimension selected, changing its value and delete. An id the view's toolbar
    /// hears back, and its label.
    /// </summary>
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

        var offers = Relations.Where(r => Ordered(r, m.Selected, kinds) is not null).Select(r => (r.Id, r.Label)).ToList();

        // A point entity can be construction (a helper, not a point of the sketch where a hole goes); a line's end can't.
        if (kinds.Count == 1 && (kinds[0] != "point" || !m.Selected[0].Contains('.', StringComparison.Ordinal)))
        {
            offers.Add(("construction", view.Drawing.IsConstruction(m.Selected[0]) ? "Not construction" : "Construction"));
        }

        offers.Add(("delete", "Delete"));
        return offers;
    }

    /// <summary>
    /// Why a constraint or dimension can't be put on what's selected now, in words for the bar (null if it can): for the
    /// palette, which lists every one, so choosing one that doesn't fit says what it needs rather than doing nothing.
    /// </summary>
    public static string? WhyNot(AppState s, string relation)
    {
        if (Relations.FirstOrDefault(r => r.Id == relation) is not { } r)
        {
            return null;
        }

        if (s.Sketching is not { } m)
        {
            return $"{r.Name} is for a sketch: draw one in the view first.";
        }

        if (SketchView.Of(s, m.Node) is not { } view)
        {
            return $"{r.Name} can't be added while the sketch can't be read: its node says why.";
        }

        var kinds = m.Selected.Select(id => KindOf(view, id)).ToList();
        if (Ordered(r, m.Selected, kinds) is not null)
        {
            return null;
        }

        var had = m.Selected.Count == 0 ? "nothing is selected" : $"{Said(kinds)} {(m.Selected.Count == 1 ? "is" : "are")} selected";
        return $"{r.Name} needs {r.Needs} selected, and {had}. Click them with Select; Shift adds to the selection.";
    }

    // What's selected, in words: "a line", "a line and a point", "3 points".
    private static string Said(IReadOnlyList<string> kinds)
    {
        static string A(string kind) => kind switch { "arc" => "an arc", "constraint" => "a constraint", "other" => "a number", _ => "a " + kind };
        if (kinds.Count > 3)
        {
            return $"{kinds.Count} things";
        }

        var words = kinds.Select(A).ToList();
        return words.Count == 1 ? words[0] : $"{string.Join(", ", words.Take(words.Count - 1))} and {words[^1]}";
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
        if (s.Sketching is not { } m || SketchView.Of(s, m.Node) is not { } view)
        {
            return s;
        }

        if (m.Selected.Count == 0)
        {
            // Nothing to put it on (the palette lists every constraint): said, so choosing it doesn't quietly do nothing.
            return WhyNot(s, offer) is { } nothing ? s with { Sketching = m with { Said = new SketchSaid(nothing, Problem: true) } } : s;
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

        if (Relations.FirstOrDefault(r => r.Id == offer) is not { } relation)
        {
            return s;
        }

        if (WhyNot(s, offer) is { } why)
        {
            return s with { Sketching = m with { Said = new SketchSaid(why, Problem: true) } };
        }

        var ordered = Ordered(relation, selected, [.. selected.Select(id => KindOf(view, id))])!;
        if (relation.IsDimension)
        {
            return Dimension(s, registry, m.Node, view, relation, ordered);
        }

        var line = relation.Id == "symmetric" ? $"symmetric {ordered[0]} {ordered[1]} about {ordered[2]}" : $"{offer} {string.Join(' ', ordered)}";
        if (Refusal(s, m.Node, [line]) is { } refused)
        {
            return s with { Sketching = m with { Said = new SketchSaid($"{relation.Name} wasn't added: {refused}", Problem: true) } };
        }

        var added = Add(s, m.Node, [line]);
        return added.Sketching is { } after ? added with { Sketching = after with { Said = null } } : added;
    }

    /// <summary>
    /// What adding lines to a sketch would do wrong, in words, or null if nothing: a sketch that solved and then wouldn't
    /// (the constraints that can't all hold, as Kerf names them), or a constraint that follows from those already there
    /// (redundant, as Kerf says), which would only add a warning. A sketch whose solve can't be tried (it refers to what
    /// isn't worked out yet) is let be: its node says what's wrong once it's worked out.
    /// </summary>
    private static string? Refusal(AppState s, NodeId node, IReadOnlyList<string> lines)
    {
        if (SketchView.Of(s, node) is not { } before)
        {
            return null;
        }

        var edited = Add(s, node, lines);
        if (ReferenceEquals(edited, s))
        {
            return "it couldn't be written into the sketch.";
        }

        var trial = edited with { Results = s.Results, ResultsOf = edited.Graph };
        if (SketchView.Of(trial, node) is not { } after)
        {
            return null;
        }

        var solved = !before.State.StartsWith(NotSolved, StringComparison.Ordinal);
        if (solved && after.State.StartsWith(NotSolved, StringComparison.Ordinal))
        {
            return $"the sketch couldn't be solved with it. {after.State[NotSolved.Length..].Trim()}";
        }

        static int Redundant(SketchView v) => v.Solution.Issues.Count(i => i.Code.Value == "sketching.redundant");
        if (solved && Redundant(after) > Redundant(before))
        {
            var issue = after.Solution.Issues.Last(i => i.Code.Value == "sketching.redundant");
            return $"it already holds, as what's there holds it, so it would only be redundant. Kerf: {issue.Message}";
        }

        return null;
    }

    // A dimension of what's selected, at what it measures now (so nothing moves), as a new dimension at the end of the
    // sketch: the maker changes its value there, or makes it refer to a node. One that the sketch already holds is added
    // driven (it measures, shown in brackets), said, rather than as a second, redundant hold on the same size.
    private static AppState Dimension(AppState s, Registry registry, NodeId node, SketchView view, SketchRelation relation, IReadOnlyList<string> r)
    {
        Point2D At(string id) => view.Solution.Position(id); // a point entity, or an entity's point (bottom.end)
        var (a, b) = (r[0], r.Count > 1 ? r[1] : null);
        double value;
        switch (relation.Id)
        {
            case "length" when view.Solution.Entity(a) is SketchLine l:
                value = Distance(l.Start, l.End);
                break;
            case "radius" or "diameter":
                var radius = view.Solution.Entity(a) switch { SketchCircle c => c.Radius, SketchArc arc => arc.Radius, _ => 0 };
                value = relation.Id == "radius" ? radius : 2 * radius;
                break;
            case "distance" when b is not null:
                // Between two points, or from a point to a line's infinite line.
                value = KindOf(view, b) == "line" && view.Solution.Entity(b) is SketchLine ln
                    ? Math.Abs(((ln.End.X - ln.Start.X) * (ln.Start.Y - At(a).Y)) - ((ln.Start.X - At(a).X) * (ln.End.Y - ln.Start.Y))) / Math.Max(Distance(ln.Start, ln.End), 1e-12)
                    : Distance(At(a), At(b));
                break;
            case "hdistance" when b is not null:
                value = Math.Abs(At(b).X - At(a).X);
                break;
            case "vdistance" when b is not null:
                value = Math.Abs(At(b).Y - At(a).Y);
                break;
            case "angle" when b is not null && view.Solution.Entity(a) is SketchLine l1 && view.Solution.Entity(b) is SketchLine l2:
                var u = new Vector2((float)(l1.End.X - l1.Start.X), (float)(l1.End.Y - l1.Start.Y));
                var v = new Vector2((float)(l2.End.X - l2.Start.X), (float)(l2.End.Y - l2.Start.Y));
                value = Math.Atan2(u.X * v.Y - u.Y * v.X, Vector2.Dot(u, v)) * 180 / Math.PI;
                break;
            case "arc-angle" when view.Solution.Entity(a) is SketchArc arc:
                value = arc.SweepAngle;
                break;
            default:
                return s;
        }

        // A size of nothing can't be held as one: two points level have no vertical distance to keep, so say what instead.
        if (Math.Abs(value) < 1e-6 && relation.Id is not "angle")
        {
            return s with
            {
                Sketching = s.Sketching! with
                {
                    Said = new SketchSaid($"{relation.Name} wasn't added: it measures nothing now, as what's selected is in one place " +
                                          "that way. Coincident, Horizontal or Vertical holds that.", Problem: true),
                },
            };
        }

        // Typed into the new dimension at what it measures now, unnamed: the maker names it, to use it elsewhere, in the
        // graph (docs/sketch-nodes.md: a sketch's sizes are its named dimensions).
        var angle = relation.Id is "angle" or "arc-angle";
        var measured = $"{Math.Round(value, 3).ToString(CultureInfo.InvariantCulture)}{(angle ? "°" : " mm")}";
        var what = string.Join(' ', r);
        var driving = $"{relation.Id} {what} = {measured}";
        if (Refusal(s, node, [driving]) is null)
        {
            var added = Add(s, node, [driving]);
            return added.Sketching is { } after ? added with { Sketching = after with { Said = null } } : added;
        }

        var driven = Add(s, node, [$"{relation.Id} {what}"]);
        return driven.Sketching is { } m
            ? driven with
            {
                Sketching = m with
                {
                    Said = new SketchSaid($"{relation.Name} added driven, in brackets: it measures what the sketch already holds, " +
                                          "so a value would only hold it twice. Type a value into it once you've taken away what holds it now.", Problem: false),
                },
            }
            : driven;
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
