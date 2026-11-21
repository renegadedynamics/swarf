using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Topology;

namespace Kerf.Swarf.State;

/// <summary>
/// A sketch's references to the model's edges in sketch mode (D11 of docs/format-4.md, work item F11b), and the model shown
/// behind the sketch so the maker can see and pick them (the roadmap's "Drawing in context", as far as references need it).
/// </summary>
public static partial class SketchCommands
{
    /// <summary>What to do with Reference, for the bar.</summary>
    public const string ReferenceHint = "Click an edge of the model to refer to it, or a face to refer to each edge round it: the sketch's geometry can then be " +
                                        "held to it and dimensioned from it, and follows it when the model changes.";

    /// <summary>What the ids of the model's shapes shown behind a sketch end with, in the view's scene.</summary>
    public const string BehindSuffix = "/behind";

    /// <summary>
    /// The model shown behind a sketch in sketch mode: the solid its plane is a face of, the solids its references are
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
        foreach (var reference in SketchNodes.NodesOf(node).Where(SketchReferences.Is))
        {
            Of(reference.Arguments.GetValueOrDefault(SketchReferences.Of));
        }

        if (sources.Count == 0 && Tree.Visible(s.Graph, sketch).FirstOrDefault(v => !v.Owner && s.ResultOf(v.Node.Id) is PartValue) is { Node: { } above })
        {
            sources.Add(above.Id);
        }

        return [.. sources.Select(id => (Id: id, Shape: Shown.ShapeOf(s.ResultOf(id) is GroupValue { Shape: { } made } ? made : s.ResultOf(id))))
                          .Where(x => x.Shape is Part)
                          .Select(x => new ShownItem(x.Id.Value + BehindSuffix, x.Id, x.Shape!))];
    }

    /// <summary>
    /// A click with Reference on the model shown behind the sketch: on an edge, a reference to it; on a face, one to each
    /// edge round it that the sketch can hold. Each reference is a selector of the edge by the simplest rule that selects
    /// it alone (by number only if none does, which warns), remembering what it selected, made of the solid the maker
    /// clicked; one undo step, the references selected, and what was done said in the bar. An edge the sketch can't hold
    /// (seen end-on, a circle at an angle or edge-on) is refused saying why, and one already referred to isn't made twice.
    /// <paramref name="clicked"/> is the shape as the view shows it, whose numbering the click's is (C17), while an edit
    /// may still be being worked out.
    /// </summary>
    public static AppState Refer(AppState s, NodeId shape, ModelShape clicked, ElementKind kind, int index)
    {
        if (s.Sketching is not { } m || s.Graph.Find(m.Node) is not { } place || Frame(s, m.Node) is not { } frame)
        {
            return s;
        }

        if (clicked is not Part part || s.Graph.Find(shape) is null)
        {
            return Said(s, m, "Click an edge of the model shown behind the sketch: what was clicked isn't a solid's.", problem: true);
        }

        var edges = part.Edges();
        List<int> picked;
        switch (kind)
        {
            case ElementKind.Edge when index >= 0 && index < edges.Count:
                picked = [index];
                break;
            case ElementKind.Face when index >= 0 && index < part.Faces().Count:
                var round = part.Faces()[index].Edges();
                picked = [.. Enumerable.Range(0, edges.Count).Where(i => round.Any(e => e.IsSame(edges[i])))];
                break;
            default:
                return Said(s, m, "Click an edge of the model to refer to it, or a face to refer to each edge round it.", problem: true);
        }

        var name = Telling.Name(s.Graph, shape);
        var plane = new PlaneValue(frame);
        var existing = SketchNodes.NodesOf(place.Node).Where(SketchReferences.Is)
            .Select(n => (n.Name, Selector: n.Arguments.GetValueOrDefault(SketchReferences.Of) as Selector)).ToList();
        var selectors = new List<Selector>();
        var refused = new List<string>();
        var already = new List<string>();
        foreach (var i in picked)
        {
            // Whether the sketch can hold it, judged as the evaluator will (an edge end-on is a point; a circle at an angle
            // an ellipse): refused now, saying why, rather than made and failing.
            if (SketchReferences.Project(new EdgesValue(new ShapeList<Edge>([edges[i]]), part), plane) is ErrorValue cant)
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

            selectors.Add(Selectors.Make(Selects.Edges, steps.Bound(of), of, Selectors.Picked(part, Selects.Edges, steps)));
        }

        if (selectors.Count == 0)
        {
            return Said(s, m, already.Count > 0 ? $"The sketch already refers to {(picked.Count == 1 ? "that edge" : "those edges")}: {string.Join(", ", already)}."
                : refused.Count > 0 ? $"No reference made: {refused[0]}"
                : "That face has no edges the sketch can refer to.", problem: already.Count == 0);
        }

        var sketch = place.Node;
        var names = new List<string>();
        foreach (var selector in selectors)
        {
            var (with, reference) = SketchReferences.Add(sketch, selector);
            (sketch, names) = (with, [.. names, reference.Name!]);
        }

        var edited = Commands.Edit(s, s.Graph.Replace(sketch), s.Selected);
        if (edited.Sketching is not { } after)
        {
            return edited;
        }

        var words = names.Count == 1 ? $"{names[0]} refers to an edge of {name}, held where it is: hold your geometry to it, or dimension from it."
            : $"{names.Count} references to the edges round that face of {name}: {string.Join(", ", names)}.";
        if (refused.Count > 0)
        {
            words += $" {refused.Count} {(refused.Count == 1 ? "edge" : "edges")} the sketch can't hold left out: {refused[0]}";
        }

        if (already.Count > 0)
        {
            words += $" Already referred to: {string.Join(", ", already)}.";
        }

        return Selecting(edited with { Sketching = after with { Said = new SketchSaid(words, Problem: false) } }, after with { Said = new SketchSaid(words, Problem: false) }, names);
    }

    private static AppState Said(AppState s, SketchMode m, string words, bool problem) =>
        s with { Sketching = m with { Said = new SketchSaid(words, problem) } };
}
