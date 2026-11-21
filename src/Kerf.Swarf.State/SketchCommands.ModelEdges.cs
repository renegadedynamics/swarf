using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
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

        var names = new List<string>();
        // Stored where it is now, beside the drawing brought up to date as the view shows it (Redrawn), so a change to the
        // model from here on is followed from one moment.
        var (sketch, unstorable) = Redrawn(s, m.Node, (drawn, _) =>
        {
            names = [];
            foreach (var (selector, at) in selectors)
            {
                var (with, made) = ModelEdges.Add(drawn, selector);
                with = at is null ? with : SketchNodes.With(with, made.Id, n => at.Arguments().Aggregate(n, (e, a) => e.WithArgument(a.Name, a.Value)));
                (drawn, names) = (with, [.. names, made.Name!]);
            }

            return drawn;
        });
        if (sketch is null)
        {
            return Said(s, m, unstorable!, problem: true);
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
    /// <b>The one way an edit writes a sketch's stored positions</b> (D11, C20): the sketch's snapshot (every geometry's
    /// position and every model edge's place, the sketch as it was last drawn, solved against the model as it then was) is
    /// first brought up to date whole, from the solve the view shows (<see cref="Snapshot"/>), and then
    /// <paramref name="change"/> is made to it, given Kerf's id for each node. So no edit can leave the snapshot half new and
    /// half old: sketch mode's, the assistants', the inspector's, all come through here.
    /// <para>
    /// A change that writes no stored position (taking a node away, a dimension's value, a label, construction) is made as
    /// it is. One that writes some, where that solve isn't there to bring the snapshot up to date (the model still being
    /// worked out; the sketch not solving), is made only if the snapshot as stored is already of the model as it is now
    /// (every model edge with a place stored is where the model now puts it); else nothing is written and why is given. A
    /// sketch with no model edge has no snapshot to keep in step: its edits are made as they are.
    /// </para>
    /// </summary>
    public static (Node? Sketch, string? Problem) Redrawn(AppState s, NodeId sketch, Func<Node, IReadOnlyDictionary<string, NodeId>, Node> change)
    {
        if (s.Graph.Find(sketch) is not { Node: var node })
        {
            return (null, "That sketch is no longer in the graph.");
        }

        var edited = change(node, SketchText.Ids(s.Graph, node));
        if (!SketchNodes.NodesOf(node).Any(ModelEdges.Is) || !WritesPositions(node, edited))
        {
            return (edited, null);
        }

        if (Snapshot(s, sketch) is { } current)
        {
            return (change(current, SketchText.Ids(s.Graph, current)), null);
        }

        if (InStep(s, node))
        {
            return (edited, null);
        }

        var waiting = !ReferenceEquals(s.ResultsOf, s.Graph) || SketchNodes.NodesOf(node).Where(ModelEdges.Is).Any(e => !s.Results.ContainsKey(e.Id));
        return (null, waiting
            ? "Nothing was changed: the model is still being worked out, so where the sketch's model edges are now isn't known yet, and the drawing " +
              "can't be stored beside them. Try again in a moment."
            : "Nothing was changed: the sketch doesn't solve against the model as it now is, so its drawing can't be brought up to date with its model " +
              "edges, and a change stored beside an old drawing would be followed wrongly. Take away what is in conflict first, then draw.");
    }

    /// <summary>
    /// The sketch with its snapshot brought up to date: every entity where the solve the view shows puts it, and every model
    /// edge where that solve had it (<see cref="SketchNodes.WithPositions"/>, the one writer of either); null where that
    /// solve isn't there: a model edge whose result isn't known yet, or a sketch that can't be built or doesn't solve. The
    /// view's solve is of the results the view has, which may be of the graph before the last edit: what the maker sees
    /// and clicks on, and one moment, model edges and drawing alike. A model edge just made, whose result isn't known yet,
    /// keeps the place it was made with, which is of that same moment (the shape the view showed), so long as nothing is held
    /// to it yet.
    /// </summary>
    public static Node? Snapshot(AppState s, NodeId sketch)
    {
        if (s.Graph.Find(sketch) is not { Node: var node })
        {
            return null;
        }

        var ids = SketchText.Ids(s.Graph, node);
        var input = SketchInput.Of(node).Input;
        var pending = SketchNodes.NodesOf(node).Where(e => ModelEdges.Is(e) && !s.Results.ContainsKey(e.Id)).ToList();
        if (input is null || pending.Any(e => ModelEdges.Projection.Stored(e) is null || ids.FirstOrDefault(kv => kv.Value == e.Id).Key is not { } id || SketchInput.HeldTo(input.Items, id)) ||
            SketchView.Of(s, sketch) is not { Failed: false } view)
        {
            return null;
        }

        var current = SketchNodes.WithPositions(node, view.Solution, ids);
        return pending.Aggregate(current, (k, made) => SketchNodes.With(k, made.Id, _ => made));
    }

    /// <summary>Why an edit to one of a sketch's nodes' arguments can't be made, outside sketch mode (the inspector, the
    /// assistants' <c>set</c>): a model edge's stored place, which is Swarf's, or a position that can't be stored now beside
    /// its model edges (<see cref="Redrawn"/>); null if it can.</summary>
    public static string? ArgumentRefused(AppState s, NodeId id, string parameter, Argument? argument)
    {
        if (s.Graph.Find(id) is not { Node: var node, Owners: [.., (var owner, SketchNodes.Nodes)] } || owner.Operation != Flow.Sketch || !SketchNodes.IsGeometry(node))
        {
            return null;
        }

        if (ModelEdges.Is(node) && ModelEdges.StoredArguments.Contains(parameter))
        {
            return $"{node.Name ?? "A model edge"}'s {parameter} is where the edge was when the sketch was last drawn, which Swarf stores with the drawing and " +
                   "keeps in step with it: it isn't typed. Change the drawing, or the model, instead.";
        }

        return Redrawn(s, owner.Id, (sketch, _) => SketchNodes.With(sketch, id, n => argument is null ? n with { Arguments = n.Arguments.Remove(parameter) } : n.WithArgument(parameter, argument))).Problem;
    }

    /// <summary>
    /// <b>The safety net under every edit</b> (<see cref="Commands.Edit"/>): a graph whose edit wrote a stored position into a
    /// sketch with model edges without bringing its snapshot up to date first (a node of a sketch added from the palette,
    /// duplicated, pasted or moved into it: any way but <see cref="Redrawn"/>) has it done as Redrawn would: the sketch
    /// brought up to date as the view shows it, and what the edit changed (each node it added or changed) laid over that.
    /// Where it can't be brought up to date, and the snapshot as stored isn't of the model as it is now, null: the edit
    /// would store a drawing half new and half old, and isn't made.
    /// </summary>
    public static Graph? InStep(AppState s, Graph graph)
    {
        var before = s.Graph.EveryNode().Where(n => n.Operation == Flow.Sketch).ToDictionary(n => n.Id);
        foreach (var after in graph.EveryNode().Where(n => n.Operation == Flow.Sketch).ToList())
        {
            if (!before.TryGetValue(after.Id, out var was) || ReferenceEquals(was, after) || !SketchNodes.NodesOf(was).Any(ModelEdges.Is) ||
                !WritesPositions(was, after) || Refreshed(was, after))
            {
                continue;
            }

            if (Snapshot(s, was.Id) is not { } current)
            {
                if (InStep(s, was))
                {
                    continue;
                }

                return null;
            }

            // What the edit changed, over the snapshot brought up to date: each node of the sketch as the edit left it where
            // it differs from before, else as brought up to date.
            var old = SketchNodes.NodesOf(was).ToDictionary(n => n.Id);
            var fresh = SketchNodes.NodesOf(current).ToDictionary(n => n.Id);
            var merged = SketchNodes.NodesOf(after).Select(n => old.TryGetValue(n.Id, out var o) && Equals(o, n) && fresh.TryGetValue(n.Id, out var f) ? f : n);
            graph = graph.Replace(after.WithBlocks(Block.Of(SketchNodes.Nodes, [.. merged])));
        }

        return graph;
    }

    // Whether an edit's sketch was brought up to date already (through Redrawn): its model edges' places are each as the
    // edit stored them anew, or none had one to bring up to date.
    private static bool Refreshed(Node before, Node after)
    {
        var was = SketchNodes.NodesOf(before).Where(ModelEdges.Is).ToDictionary(n => n.Id);
        return SketchNodes.NodesOf(after).Where(ModelEdges.Is).Any(e => was.TryGetValue(e.Id, out var o) &&
            ModelEdges.StoredArguments.Any(a => !Equals(o.Arguments.GetValueOrDefault(a), e.Arguments.GetValueOrDefault(a))));
    }

    // Whether an edit writes a stored position: geometry added, or any of its positions changed, or a model edge's place.
    private static bool WritesPositions(Node before, Node after)
    {
        var was = SketchNodes.NodesOf(before).Where(SketchNodes.IsGeometry).ToDictionary(n => n.Id);
        return SketchNodes.NodesOf(after).Where(SketchNodes.IsGeometry).Any(n =>
            !was.TryGetValue(n.Id, out var old) ||
            n.Arguments.Where(a => a.Key is not ("construction" or ModelEdges.Of)).Any(a => !Equals(old.Arguments.GetValueOrDefault(a.Key), a.Value)) ||
            old.Arguments.Keys.Any(k => k is not ("construction" or ModelEdges.Of) && !n.Arguments.ContainsKey(k)));
    }

    // Whether the snapshot as stored is of the model as it is now: every model edge with a place stored is where the model
    // now puts it (the results of this very graph), to the thousandth of a millimetre it is stored to.
    private static bool InStep(AppState s, Node sketch) =>
        SketchNodes.NodesOf(sketch).Where(ModelEdges.Is).All(e => ModelEdges.Projection.Stored(e) is not { } then ||
            ModelEdges.Projection.From(s.ResultOf(e.Id)) is { } now && now.Shape == then.Shape &&
            now.Points.Zip(then.Points).All(p => Math.Abs(p.First.X - p.Second.X) <= 5e-4 && Math.Abs(p.First.Y - p.Second.Y) <= 5e-4) &&
            Math.Abs(now.Radius - then.Radius) <= 5e-4);

    private static AppState Said(AppState s, SketchMode m, string words, bool problem) =>
        s with { Sketching = m with { Said = new SketchSaid(words, problem) } };
}
