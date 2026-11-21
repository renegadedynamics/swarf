using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Topology;

namespace Kerf.Swarf.State;

/// <summary>
/// A sketch's model edges in sketch mode (D11 of docs/format-4.md, work item F11b), and the model shown behind the sketch so
/// the maker can see and pick them (the roadmap's "Drawing in context", as far as model edges need it).
/// </summary>
public static partial class SketchCommands
{
    /// <summary>What to do with Model edge, for the bar.</summary>
    public const string ModelEdgeHint = "Click an edge of the model to make it a model edge, or a face for each edge round its outside: the sketch's geometry " +
                                        "can then be held to it and dimensioned from it, and follows it when the model changes.";

    /// <summary>What the ids of the model's shapes shown behind a sketch end with, in the view's scene.</summary>
    public const string BehindSuffix = "/behind";

    /// <summary>
    /// The model shown behind a sketch in sketch mode: the solid its plane is a face of, the solids its model edges are
    /// edges of, and, if it has neither, the nearest solid above it (the model as it stands where the sketch is drawn).
    /// Each once, by the node it is the result of. Empty where none has a result yet.
    /// </summary>
    public static IReadOnlyList<ShownItem> Behind(AppState s, NodeId sketch)
    {
        if (s.Graph.Find(sketch) is not { Node: var node })
        {
            return [];
        }

        var sources = new List<NodeId>();
        void Of(Argument? argument)
        {
            if (argument is Selector { Of: NodeReference r } && !sources.Contains(r.Node))
            {
                sources.Add(r.Node);
            }
        }

        Of(node.Arguments.GetValueOrDefault("plane"));
        foreach (var edge in SketchNodes.NodesOf(node).Where(ModelEdges.Is))
        {
            Of(edge.Arguments.GetValueOrDefault(ModelEdges.Of));
        }

        if (sources.Count == 0 && Tree.Visible(s.Graph, sketch).FirstOrDefault(v => !v.Owner && s.ResultOf(v.Node.Id) is PartValue) is { Node: { } above })
        {
            sources.Add(above.Id);
        }

        return [.. sources.Select(id => (Id: id, Shape: Shown.ShapeOf(s.ResultOf(id) is GroupValue { Shape: { } made } ? made : s.ResultOf(id))))
                          .Where(x => x.Shape is Part)
                          .Select(x => new ShownItem(x.Id.Value + BehindSuffix, x.Id, x.Shape!))];
    }

    /// <summary>What the bar says when the click with Model edge wasn't on the model behind the sketch.</summary>
    public const string ModelEdgeMissed = "Click an edge or a face of the model shown behind the sketch, drawn solid while Model edge is chosen: an edge makes " +
                                          "a model edge of it; a face, one for each edge round its outside.";

    /// <summary>
    /// A click with Model edge that hit nothing of the model behind the sketch (empty space, the sketch's own marks, a shape
    /// that isn't shown behind it): said, saying what to click, never nothing.
    /// </summary>
    public static AppState MissedModelEdge(AppState s) =>
        s.Sketching is { } m ? Said(s, m, ModelEdgeMissed, problem: true) : s;

    /// <summary>
    /// A click with Model edge on the model shown behind the sketch: on an edge, a model edge of it; on a face, one for
    /// each edge round its outside that the sketch can hold (a hole's rim is taken by clicking the rim). Each is a selector
    /// of the edge by the simplest rule that selects it alone (by number only if none does, which warns, and the bar says
    /// so), remembering what it selected, made of the solid the maker clicked; one undo step, the new model edges
    /// selected, and what was done said in the bar. An edge the sketch can't hold (seen end-on, a circle at an angle or
    /// edge-on) is refused saying why, and one already a model edge isn't made twice. <paramref name="clicked"/> is the
    /// shape as the view shows it, whose numbering the click's is (C17), while an edit may still be being worked out.
    /// </summary>
    public static AppState PickModelEdge(AppState s, NodeId shape, ModelShape clicked, ElementKind kind, int index)
    {
        if (s.Sketching is not { } m || s.Graph.Find(m.Node) is not { } place || Frame(s, m.Node) is not { } frame)
        {
            return s;
        }

        if (clicked is not Part part || s.Graph.Find(shape) is null)
        {
            return Said(s, m, ModelEdgeMissed, problem: true);
        }

        var edges = part.Edges();
        List<int> picked;
        switch (kind)
        {
            case ElementKind.Edge when index >= 0 && index < edges.Count:
                picked = [index];
                break;
            case ElementKind.Face when index >= 0 && index < part.Faces().Count:
                // Its outside only: a face's holes' rims are taken one by one, by clicking each, so a plate with twenty holes
                // clicked whole makes four model edges, not twenty-four, and a hole taken out later stops nothing.
                var round = part.Faces()[index].OuterWire().Edges();
                picked = [.. Enumerable.Range(0, edges.Count).Where(i => round.Any(e => e.IsSame(edges[i])))];
                break;
            default:
                return Said(s, m, ModelEdgeMissed, problem: true);
        }

        var name = Telling.Name(s.Graph, shape);
        var plane = new PlaneValue(frame);
        var existing = SketchNodes.NodesOf(place.Node).Where(ModelEdges.Is)
            .Select(n => (n.Name, Selector: n.Arguments.GetValueOrDefault(ModelEdges.Of) as Selector)).ToList();
        var selectors = new List<(Selector Selector, ModelEdges.Projection? At)>();
        var refused = new List<string>();
        var already = new List<string>();
        var numbered = 0;
        foreach (var i in picked)
        {
            // Whether the sketch can hold it, judged as the evaluator will (an edge end-on is a point; a circle at an angle
            // an ellipse): refused now, saying why, rather than made and failing.
            var projected = ModelEdges.Project(new EdgesValue(new ShapeList<Edge>([edges[i]]), part), plane);
            if (projected is ErrorValue cant)
            {
                refused.Add(cant.Message);
                continue;
            }

            var found = SelectorSearch.Suggest(part, Selects.Edges, [i], count: 1);
            var steps = found.Count > 0 ? found[0] : SelectorSteps.Numbered([i]);
            var of = new NodeReference(shape);
            if (existing.FirstOrDefault(x => x.Selector is { Of: NodeReference r, Steps: { } had } && r.Node == shape &&
                                             SelectorSearch.Selected(part, Selects.Edges, had) is [var same] && same == i) is { Name: { } name1 })
            {
                already.Add(name1);
                continue;
            }

            numbered += found.Count == 0 ? 1 : 0;
            selectors.Add((Selectors.Make(Selects.Edges, steps.Bound(of), of, Selectors.Picked(part, Selects.Edges, steps)), ModelEdges.Projection.From(projected)));
        }

        if (selectors.Count == 0)
        {
            return Said(s, m, already.Count > 0 ? $"The sketch already has {(picked.Count == 1 ? "that edge" : "those edges")} as {(already.Count == 1 ? "a model edge" : "model edges")}: {string.Join(", ", already)}."
                : refused.Count > 0 ? $"No model edge made: {refused[0]}"
                : "That face has no edges round its outside the sketch can hold.", problem: already.Count == 0);
        }

        var sketch = place.Node;
        var names = new List<string>();
        foreach (var (selector, at) in selectors)
        {
            // Stored where it is now, as the drawing's positions are, so a change to the model from here on is followed.
            var (with, made) = ModelEdges.Add(sketch, selector);
            with = at is null ? with : SketchNodes.With(with, made.Id, n => at.Arguments().Aggregate(n, (e, a) => e.WithArgument(a.Name, a.Value)));
            (sketch, names) = (with, [.. names, made.Name!]);
        }

        var edited = Commands.Edit(s, s.Graph.Replace(sketch), s.Selected);
        if (edited.Sketching is not { } after)
        {
            return edited;
        }

        var words = names.Count == 1 ? $"{names[0]} is an edge of {name}, held where the model puts it: hold your geometry to it, or dimension from it."
            : $"{names.Count} model edges round the outside of that face of {name}: {string.Join(", ", names)}.";
        if (refused.Count > 0)
        {
            words += $" {refused.Count} {(refused.Count == 1 ? "edge" : "edges")} the sketch can't hold left out: {refused[0]}";
        }

        if (already.Count > 0)
        {
            words += $" Already model edges: {string.Join(", ", already)}.";
        }

        // As the picks panel says it (C14): no rule selects it alone, so it is picked by number, which its node warns of.
        if (numbered > 0)
        {
            words += $" No rule selects {(numbered == 1 ? "that edge" : $"{numbered} of them")} alone, so {(numbered == 1 ? "it is" : "they are")} picked by " +
                     "number, which the model edge warns about: after a change above, the number can mean another edge.";
        }

        var said = new SketchSaid(words, Problem: numbered > 0);
        return Selecting(edited with { Sketching = after with { Said = said } }, after with { Said = said }, names);
    }

    /// <summary>
    /// A sketch with each model edge that stores nowhere it was stored where the model puts it now (its result), as an
    /// edit in sketch mode stores where the drawing is: so from this edit on, the sketch can follow it (C20). One that
    /// stores a place keeps it until the drawing is next stored whole (<see cref="SketchNodes.WithPositions"/>).
    /// </summary>
    public static Node WithModelEdgesStored(AppState s, Node sketch)
    {
        foreach (var edge in SketchNodes.NodesOf(sketch).Where(n => ModelEdges.Is(n) && ModelEdges.Projection.Stored(n) is null))
        {
            if (ModelEdges.Projection.From(s.ResultOf(edge.Id)) is { } now)
            {
                sketch = SketchNodes.With(sketch, edge.Id, n => now.Arguments().Aggregate(n, (e, a) => e.WithArgument(a.Name, a.Value)));
            }
        }

        return sketch;
    }

    private static AppState Said(AppState s, SketchMode m, string words, bool problem) =>
        s with { Sketching = m with { Said = new SketchSaid(words, problem) } };
}
