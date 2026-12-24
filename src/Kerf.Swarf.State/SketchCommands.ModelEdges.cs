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
                var round = part.Faces()[index].OuterWire().Value.Edges();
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
                refused.Add(cant.In(s.Graph.Settings.Length).Message);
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
    /// first brought up to date whole (<see cref="Snapshot"/>), and then <paramref name="change"/> is made to it, given
    /// Kerf's id for each node. So no edit can leave the snapshot half new and half old: sketch mode's, the assistants', the
    /// inspector's, all come through here.
    /// <para>
    /// A change that writes no stored position (taking a node away, a dimension's value, a label, construction) is made as
    /// it is. A sketch with no model edge has no snapshot to keep in step: its edits are made as they are. Otherwise the
    /// edit is refused only where where its model edges are isn't known: the model above the sketch is still being worked
    /// out (<see cref="StillWorkedOut"/>). A sketch that doesn't solve against the model as it now is never refuses an
    /// edit: its snapshot becomes what the maker is shown, the drawing as stored with the model edges where they now are.
    /// </para>
    /// </summary>
    public static (Node? Sketch, string? Problem) Redrawn(AppState s, NodeId sketch, Func<Node, IReadOnlyDictionary<string, NodeId>, Node> change)
    {
        if (s.Graph.Find(sketch) is not { Node: var node })
        {
            return (null, "Nothing was changed: that sketch is no longer in the graph.");
        }

        // A graph holding an id twice: its sketch's tables, keyed by id, can't be built soundly. Swarf's fault, said so.
        if (Commands.HeldTwice(s.Graph) is { } twice)
        {
            return (null, twice);
        }

        var edited = change(node, SketchText.Ids(s.Graph, node));
        if (!SketchNodes.NodesOf(node).Any(ModelEdges.Is) || !WritesPositions(node, edited))
        {
            return (edited, null);
        }

        return Snapshot(s, sketch) is { } current ? (change(current, SketchText.Ids(s.Graph, current)), null) : (null, StillWorkedOut);
    }

    /// <summary>Why an edit that writes a sketch's positions is refused, where it is: where its model edges are isn't known,
    /// because the model above the sketch is still being worked out after a change there.</summary>
    public const string StillWorkedOut = "Nothing was changed: the model above the sketch is still being worked out after a change there, so where the sketch's " +
                                         "model edges now are isn't known yet, and the drawing can't be stored beside them. Try again in a moment.";

    /// <summary>
    /// The sketch with its snapshot brought up to date: every model edge where the model now puts it (<see cref="Known"/>),
    /// and every entity where the sketch solves to against those, as the view shows it (<see cref="SketchNodes.WithPositions"/>,
    /// the one writer of either); where the sketch doesn't solve so, or can't be built, the drawing as stored, with the model
    /// edges where they now are, which is what the maker is shown: the moment they are editing. Null only where a model
    /// edge's place isn't known (<see cref="Known"/>).
    /// </summary>
    public static Node? Snapshot(AppState s, NodeId sketch)
    {
        if (s.Graph.Find(sketch) is not { Node: var node })
        {
            return null;
        }

        var edges = new Dictionary<NodeId, Value>();
        foreach (var edge in SketchNodes.NodesOf(node).Where(ModelEdges.Is))
        {
            if (Known(s, node, edge) is not { } known)
            {
                return null;
            }

            edges[edge.Id] = known;
        }

        var ids = SketchText.Ids(s.Graph, node);
        var seen = Seen(s);
        if (SketchInput.Of(node, SketchText.Writer(s.Graph), edges.GetValueOrDefault).Input is { } input &&
            input.Solve(SketchText.Values(seen, node)) is { Sketch: not null, Solved: { } solved } && solved.TryGetValue(out var solution))
        {
            return SketchNodes.WithPositions(node, solution, ids);
        }

        // Not solving against the model as it now is: the drawing as stored, the model edges where they now are.
        return SketchNodes.NodesOf(node).Where(ModelEdges.Is).Aggregate(node, (k, edge) => SketchNodes.With(k, edge.Id, e => Placed(e, edges[e.Id])));
    }

    // A model edge with its place stored as the model now has it (none, where the model can't give one).
    private static Node Placed(Node edge, Value now)
    {
        var cleared = edge with { Arguments = ModelEdges.StoredArguments.Aggregate(edge.Arguments, (a, name) => a.Remove(name)) };
        return ModelEdges.Projection.From(now) is { } place ? place.Arguments().Aggregate(cleared, (n, a) => n.WithArgument(a.Name, a.Value)) : cleared;
    }

    /// <summary>
    /// Where a model edge now is, as its result gives it: the results of this very graph; or, while they are being worked
    /// out, the last that were (<see cref="AppState.Settled"/>), where nothing its place depends on has changed since: its
    /// selector, the shape that is of and all that shape depends on, and the sketch's plane. Not the sketch's own nodes, so
    /// an edit to the sketch, which starts the model being worked out again, doesn't make its model edges unknown. A model
    /// edge made since those results (sketch mode's pick) is where its stored place says, which was taken from the shape the
    /// maker clicked. Null where it isn't known: the model above the sketch is truly still being worked out.
    /// </summary>
    public static Value? Known(AppState s, Node sketch, Node edge)
    {
        if (s.ResultOf(edge.Id) is { } now)
        {
            return now;
        }

        if (s.Settled is not { } settled)
        {
            // Nothing worked out yet to judge by: a model edge just made, that nothing is held to, is where it was made.
            return ModelEdges.Projection.Stored(edge) is { } made && SketchInput.Of(sketch).Input is { } input &&
                   SketchText.Ids(s.Graph, sketch).FirstOrDefault(kv => kv.Value == edge.Id).Key is { } id && !SketchInput.HeldTo(input.Items, id)
                ? made.Value() : null;
        }

        if (!Unchanged(settled.Graph, s.Graph, sketch, edge))
        {
            return null;
        }

        return settled.Results.TryGetValue(edge.Id, out var then) ? then
            : settled.Graph.Find(edge.Id) is null && ModelEdges.Projection.Stored(edge) is { } picked ? picked.Value()
            : null;
    }

    // Whether a model edge's place can't have changed between two graphs: its selector and the sketch's plane are as they
    // were, and so is every node they use, through and through, and the graph's settings, functions and tables.
    // What a selector remembers is no change: every edit brings it up to date (Followings), a sketch's own among them.
    private static bool Unchanged(Graph before, Graph after, Node sketch, Node edge)
    {
        if (before.Find(sketch.Id) is not { Node: var was } || !Selectors.SameButRemembered(sketch.Arguments.GetValueOrDefault("plane"), was.Arguments.GetValueOrDefault("plane")) ||
            before.Find(edge.Id) is { Node: var old } && !Selectors.SameButRemembered(edge.Arguments.GetValueOrDefault(ModelEdges.Of), old.Arguments.GetValueOrDefault(ModelEdges.Of)) ||
            !Equals(before.Settings, after.Settings) || !SameFunctions(before.Functions, after.Functions) || !Same(before.Tables, after.Tables))
        {
            return false;
        }

        var uses = new Dependencies(after);
        var seen = new HashSet<NodeId>();
        var next = new Stack<NodeId>();
        foreach (var argument in new[] { edge.Arguments.GetValueOrDefault(ModelEdges.Of), sketch.Arguments.GetValueOrDefault("plane") })
        {
            foreach (var id in Used(argument))
            {
                next.Push(id);
            }
        }

        while (next.Count > 0)
        {
            var id = next.Pop();
            if (!seen.Add(id))
            {
                continue;
            }

            if (after.Find(id) is not { Node: var now } || before.Find(id) is not { Node: var then } || !Selectors.SameButRemembered(now, then))
            {
                return false;
            }

            foreach (var used in uses.Uses(id))
            {
                next.Push(used);
            }
        }

        return true;

        static bool SameFunctions(IEnumerable<Function> a, IEnumerable<Function> b) => Same(a, b) || (a.Count() == b.Count() && a.Zip(b).All(p =>
            p.First.Id == p.Second.Id && p.First.Name == p.Second.Name && Same(p.First.Inputs, p.Second.Inputs) &&
            Selectors.SameButRemembered(p.Second.Body, p.First.Body)));

        static bool Same<T>(IEnumerable<T> a, IEnumerable<T> b) => ReferenceEquals(a, b) || a.SequenceEqual(b);
    }

    // The nodes an argument refers to, as a node's uses are counted (Dependencies).
    private static IEnumerable<NodeId> Used(Argument? argument) => argument switch
    {
        NodeReference r => [r.Node],
        LoopVariable v => [v.Loop],
        PathReference p => Used(p.Root),
        Call or Selector or ArgumentList => Nested.In(argument).SelectMany(Used),
        _ => [],
    };

    // The state as the view sees it for working out a sketch: its own results where they are of this graph; while they are
    // being worked out, the last that were, with what has come in since over them.
    private static AppState Seen(AppState s) =>
        s.Settled is { } settled && !(ReferenceEquals(s.ResultsOf, s.Graph) && !s.Evaluating)
            ? s with
            {
                Results = ReferenceEquals(s.ResultsOf, s.Graph) ? s.Results.Aggregate(new Dictionary<NodeId, Value>(settled.Results), (d, kv) => { d[kv.Key] = kv.Value; return d; }) : settled.Results,
                ResultsOf = s.Graph,
            }
            : s;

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
            return $"Nothing was changed: {node.Name ?? "a model edge"}'s {parameter} is where the edge was when the sketch was last drawn, which Swarf stores " +
                   "with the drawing and keeps in step with it: it isn't typed. Change the drawing, or the model, instead.";
        }

        return Redrawn(s, owner.Id, (sketch, _) => SketchNodes.With(sketch, id, n => argument is null ? n with { Arguments = n.Arguments.Remove(parameter) } : n.WithArgument(parameter, argument))).Problem;
    }

    /// <summary>
    /// <b>The safety net under every edit</b> (<see cref="Commands.Edit"/>): a graph whose edit wrote a stored position into a
    /// sketch with model edges without bringing its snapshot up to date first (a node of a sketch added from the palette,
    /// duplicated, pasted or moved into it: any way but <see cref="Redrawn"/>) has it done as Redrawn would: the sketch
    /// brought up to date (<see cref="Snapshot"/>), and what the edit changed (each node it added or changed) laid over
    /// that. Where where its model edges are isn't known (the model above it still being worked out), the edit isn't made,
    /// and why is given (<see cref="StillWorkedOut"/>), for the edit to say.
    /// </summary>
    public static (Graph? Graph, string? Refused) InStep(AppState s, Graph graph)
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
                return (null, StillWorkedOut);
            }

            // What the edit changed, over the snapshot brought up to date: each node of the sketch as the edit left it where
            // it differs from before, else as brought up to date.
            var old = SketchNodes.NodesOf(was).ToDictionary(n => n.Id);
            var fresh = SketchNodes.NodesOf(current).ToDictionary(n => n.Id);
            var merged = SketchNodes.NodesOf(after).Select(n => old.TryGetValue(n.Id, out var o) && Equals(o, n) && fresh.TryGetValue(n.Id, out var f) ? f : n);
            graph = graph.Replace(after.WithBlocks(Block.Of(SketchNodes.Nodes, [.. merged])));
        }

        return (graph, null);
    }

    /// <summary>
    /// The sketches an edit solved afresh against the model as it now is (D11, C20; <see cref="Told.Afresh"/>): each whose
    /// model edges' stored places the edit changed, where the sketch as it was before the edit didn't follow them to where
    /// the model now puts them (it doesn't solve against the model as it now is, <see cref="Snapshot"/>), so the edit stored
    /// the drawing as it was beside them. From there it is solved in one go, from a drawing made against another model.
    /// </summary>
    public static IReadOnlyList<NodeId> Afresh(AppState s, Graph graph)
    {
        var afresh = new List<NodeId>();
        var before = s.Graph.EveryNode().Where(n => n.Operation == Flow.Sketch).ToDictionary(n => n.Id);
        foreach (var after in graph.EveryNode().Where(n => n.Operation == Flow.Sketch))
        {
            if (!before.TryGetValue(after.Id, out var was) || ReferenceEquals(was, after) || !SketchNodes.NodesOf(was).Any(ModelEdges.Is) || !Replaced(was, after) ||
                Solves(s, was))
            {
                continue;
            }

            afresh.Add(after.Id);
        }

        return afresh;

        // Whether a model edge's stored place was written anew: moved from where it was stored before.
        static bool Replaced(Node before, Node after)
        {
            var was = SketchNodes.NodesOf(before).Where(ModelEdges.Is).ToDictionary(n => n.Id);
            return SketchNodes.NodesOf(after).Where(ModelEdges.Is).Any(e => was.TryGetValue(e.Id, out var o) &&
                ModelEdges.Projection.Stored(o) is not null &&
                ModelEdges.StoredArguments.Any(a => !Equals(o.Arguments.GetValueOrDefault(a), e.Arguments.GetValueOrDefault(a))));
        }
    }

    // Whether a sketch solves against the model as it now is, as its snapshot is brought up to date (Snapshot): its model
    // edges where they are known, and the sketch followed to them. The same follow Snapshot made, kept, not a second.
    private static bool Solves(AppState s, Node sketch)
    {
        var edges = new Dictionary<NodeId, Value>();
        foreach (var edge in SketchNodes.NodesOf(sketch).Where(ModelEdges.Is))
        {
            if (Known(s, sketch, edge) is not { } known)
            {
                return true; // not known: nothing was stored afresh
            }

            edges[edge.Id] = known;
        }

        return SketchInput.Of(sketch, SketchText.Writer(s.Graph), edges.GetValueOrDefault).Input is { } input &&
               input.Solve(SketchText.Values(Seen(s), sketch)) is { Sketch: not null, Solved: { } solved } && solved.TryGetValue(out _);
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

    private static AppState Said(AppState s, SketchMode m, string words, bool problem) =>
        s with { Sketching = m with { Said = new SketchSaid(words, problem) } };
}
