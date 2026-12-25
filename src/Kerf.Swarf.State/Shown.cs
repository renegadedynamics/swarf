using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.State;

/// <summary>
/// What the view shows (vision.md: the model at any node): the selected node's solid, sketch or curve (C10), or for a
/// selector node the solid it selects from with its selection marked, or else the nearest of those above, saying why.
/// A list shows several shapes at once, each where it is (<see cref="Items"/>); a group shows its shape, its last node
/// that makes one (C8; Flow.ShapeOf), as that node's.
/// Edges and faces are marked by their index in the shape's own <c>Edges()</c> or <c>Faces()</c>, the numbering the
/// viewer uses (C17).
/// </summary>
public sealed record Shown(NodeId Node, ModelShape Shape, IReadOnlyList<int> Edges, IReadOnlyList<int> Faces, Words? Note)
{
    // A curve's segments as one Kerf curve to show, made once per value so the view sees the same shape each time and
    // doesn't mesh it again.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CurveValue, Curve> Joined = new();

    /// <summary>The shape a value can be shown as: a solid, a sketch, or a curve's segments; else null.</summary>
    public static ModelShape? ShapeOf(Value? value) => value switch
    {
        PartValue p => p.Part,
        SketchValue k => k.Sketch,
        CurveValue o => Joined.GetValue(o, v => Figured.Noted(new Curve(v.Segments.SelectMany(c => c.Edges())), [Figured.Of(v)])),
        // A mesh is drawn as its triangles, a shape that is neither a solid nor a sketch (D19), and said to be a mesh.
        MeshValue m => m.Shown,
        // Neither a solid nor a sketch either, and said to be a surface.
        SurfaceValue f => f.Shown,
        // A part of an assembly, in its place there.
        PlacedValue p => p.Shown,
        _ => null,
    };

    /// <summary>What to show for a state, or null if there is no solid at or above the selected node yet. While focused
    /// (<see cref="ViewOptions.Focus"/>), with the other shapes of the list or group it's focused among.</summary>
    public static Shown? For(AppState s) => InContext(s, Behind(s, Focused(s, Plain(s))));

    /// <summary>What the ids of the rest of the model's shapes end with, in the view's scene (<see cref="Context"/>).</summary>
    public const string ContextSuffix = "/model";

    /// <summary>
    /// The rest of the model behind what's shown (the roadmap's "Measure and context"): the model as it finally is, the
    /// result of its end (<see cref="End"/>), ghosted behind the selected nodes' own shape, or hidden, as the maker chose
    /// (<see cref="ViewOptions.ModelBehind"/>; E3, C17). Not while sketching (sketch mode has the model behind the sketch),
    /// choosing, showing a selector's selection, or focused (focus ghosts the shapes it's among); nor where the selection
    /// is the whole model (<see cref="RestOfTheModel.Unavailable"/>). Only a result that is current is ghosted: one being
    /// worked out, or failed, isn't, and the note says why; nor while the selected node failed (its marks are the point),
    /// which the note says too. A shape that is drawn solid already isn't drawn again. <see cref="Rest"/> says which state
    /// applies, hidden too, so it is always said in words.
    /// </summary>
    private static Shown? InContext(AppState s, Shown? shown)
    {
        if (shown is null || s.Sketching is not null || shown.Choosing is not null || shown.Inspecting is not null ||
            shown.FocusedAmong is not null || Tree.Nodes(s) is not { Count: > 0 } nodes || End(s, nodes) is not { } end)
        {
            return shown;
        }

        // Nothing selected, the view shows the last node (Plain), which may be a sketch begun after the end: the rest of
        // the model is behind it then, as for any step that isn't the end.
        var selected = s.Selected ?? nodes[^1].Id;
        if (RestOfTheModel.IsWhole(s, end.Id, shown))
        {
            return shown; // the model itself (the simple case, as the view always was)
        }

        var state = s.View.ModelBehind ? RestState.Ghosted : RestState.Hidden;
        var label = Telling.Name(s.Graph, end.Id);
        if (s.ResultOf(selected) is ErrorValue)
        {
            // A failure's marks are what's looked at, and the end after it hasn't run: nothing ghosted, and said, so the
            // bar's Ghosted is never left unexplained.
            return state == RestState.Hidden
                ? shown with { Rest = state, ContextOf = end.Id }
                : shown with { Rest = state, ContextOf = end.Id, ContextNote = $"the rest of the model isn't ghosted while {Telling.Name(s.Graph, selected)} has failed: its marks are what's looked at" };
        }

        var value = s.Stale ? null : OffValue.Shown(s.ResultOf(end.Id)); // an end that is off: what it hands on
        string? note = value switch
        {
            null => $"the rest of the model ({label}) is being worked out",
            ErrorValue { IsNotRun: true } => $"the rest of the model isn't shown: {label}, the model, didn't run, as an input failed",
            ErrorValue => $"the rest of the model isn't shown: {label}, the model, failed",
            _ => null,
        };
        if (note is not null)
        {
            // Hidden, there is nothing to explain: the maker hid it.
            return state == RestState.Hidden ? shown with { Rest = state, ContextOf = end.Id } : shown with { ContextNote = note, ContextOf = end.Id, Rest = state };
        }

        IReadOnlyList<ShownItem> items = value is ListValue or GroupValue or AssemblyValue
            ? WholeOf(s, end.Id) is { } whole ? Bodies.Drawn(whole) : []
            : ShapeOf(value) is { } one ? [new ShownItem(end.Id.Value, end.Id, one)] : [];

        // Drawn solid already (the selected node's own shape is the model's, or one of a list's): not drawn twice.
        var solid = shown.IsWhole ? shown.Items.Select(i => i.Shape).ToList() : [shown.Shape];
        var rest = items.Where(i => !solid.Any(d => ReferenceEquals(d, i.Shape)))
                        .Select(i => i with { Id = i.Id + ContextSuffix })
                        .ToList();
        if (rest.Count == 0)
        {
            return shown;
        }

        // Said where the selected node comes before the end and the end doesn't use it: a node after it (a sketch begun
        // for the next feature) can't be used by it, which goes without saying.
        var before = nodes.TakeWhile(n => n.Id != end.Id).Any(n => n.Id == TopOf(s, selected));
        var leads = !before || LeadsTo(s.Graph, selected, end.Id) || LeadsTo(s.Graph, shown.Node, end.Id);
        return shown with
        {
            Context = state == RestState.Ghosted ? rest : [],
            Rest = state,
            ContextOf = end.Id,
            ContextNote = leads ? null : $"{Telling.Name(s.Graph, selected)} isn't used by {label}, the model, {(state == RestState.Ghosted ? "ghosted behind it" : "hidden")}",
        };
    }

    /// <summary>The node of the graph's (or the function's) own list that holds a node, or the node itself.</summary>
    private static NodeId TopOf(AppState s, NodeId id) =>
        s.Graph.Find(id) is { Owners.Count: > 0 } place ? place.Owners[0].Owner.Id : id;

    /// <summary>
    /// The model's end: the last node of the graph (of the function's body, while one is edited) that gives a part, or a
    /// list or a group with a part in it, going back from the last node past those that give something else (a sketch
    /// begun for the next feature, a number, a plane). A node not yet worked out, or failed, counts if what it gives can't
    /// be told to be something else (<see cref="Chains.Gives"/>), so an earlier part is never shown as the model in the
    /// place of one being worked out. Null where no node gives a part.
    /// </summary>
    public static Node? End(AppState s, IReadOnlyList<Node> nodes) => EndOf(s, nodes);

    // The one rule, ModelEnd.Of, which the warning of a part twice in a List reads too: by each node's result where it
    // has one (a List or a Group holding a part, one off handing on such, a part), else by what the graph says it gives.
    private static Node? EndOf(AppState s, IReadOnlyList<Node> nodes) =>
        ModelEnd.Of(s.Graph, Registry.Default, nodes, id => s.Stale ? null : s.ResultOf(id));

    /// <summary>Whether the model's end uses a node, however indirectly: a node with blocks uses each block's last; a list
    /// each of its items; a group each of its named nodes and its shape; a sketch every node in it.</summary>
    private static bool LeadsTo(Core.Graphs.Graph graph, NodeId node, NodeId end)
    {
        var known = s_leads;
        if (known is null || !ReferenceEquals(known.Graph, graph) || known.End != end)
        {
            var dependencies = new Dependencies(graph);
            var reached = new HashSet<NodeId>();
            var next = new Stack<NodeId>([end]);
            while (next.TryPop(out var id))
            {
                if (!reached.Add(id))
                {
                    continue;
                }

                foreach (var used in dependencies.Uses(id))
                {
                    next.Push(used);
                }

                // What a list, a group or a sketch gives is more than its block's last node (Dependencies counts that one).
                var inside = graph.Find(id)?.Node switch
                {
                    { Operation: Flow.List } list => list.Blocks.SelectMany(b => b.Nodes),
                    // A part left out of what it is made of (suppressed, or its shape is) is still one of its parts.
                    { Operation: Flow.Assembly } assembly => assembly.Blocks.SelectMany(b => b.Nodes),
                    { Operation: Flow.Group } group => group.Blocks.SelectMany(b => b.Nodes).Where(n => n.Name is not null),
                    { Operation: Flow.Sketch } sketch => Core.Sketching.SketchNodes.NodesOf(sketch),
                    _ => [],
                };
                foreach (var n in inside)
                {
                    next.Push(n.Id);
                }
            }

            s_leads = known = new Leads(graph, end, reached);
        }

        return known.Reached.Contains(node);
    }

    // What the last graph's result was found to use, so moving the selection doesn't walk the graph again.
    // (A record, so a read on another thread sees all of one or of another, never half of each.)
    private sealed record Leads(Core.Graphs.Graph Graph, NodeId End, HashSet<NodeId> Reached);

    private static Leads? s_leads;

    /// <summary>The rest of the model (<see cref="InContext"/>): the graph's result, ghosted behind the shape shown,
    /// never picked or measured; each its own item, with <see cref="ContextSuffix"/> on its id. Empty where there is none.</summary>
    public IReadOnlyList<ShownItem> Context { get; init; } = [];

    /// <summary>Why the rest of the model isn't shown behind (being worked out, failed), or that the selected node isn't
    /// used by it; null otherwise.</summary>
    public string? ContextNote { get; init; }

    /// <summary>The model's end whose result <see cref="Context"/> is (<see cref="End"/>), where it is shown or said.</summary>
    public NodeId? ContextOf { get; init; }

    /// <summary>The rest of the model's state where it applies (E3, C17): Ghosted, or Hidden, which is said as plainly as
    /// Ghosted is; null where there is no rest of the model behind what's shown.</summary>
    public RestState? Rest { get; init; }

    /// <summary>In sketch mode, the model behind the sketch's own state (E3, C17), where anything is behind it; null
    /// otherwise.</summary>
    public RestState? BehindSketch { get; init; }

    /// <summary>In sketch mode, the sketch with the model behind it (F11b), unless the maker hid it: the solid it is drawn
    /// on and those its model edges are of, ghosted, as the others are shown round a focused shape.</summary>
    private static Shown? Behind(AppState s, Shown? shown) =>
        s.Sketching is { } m && shown is { IsWhole: false, FocusedAmong: null } && shown.Node == m.Node &&
        SketchCommands.Behind(s, m.Node) is { Count: > 0 } behind
            ? s.View.ModelBehindSketch ? shown with { Others = behind, BehindSketch = RestState.Ghosted } : shown with { BehindSketch = RestState.Hidden }
            : shown;

    /// <summary>The list or group a node's shape is one of several in, shown together: the nearest that holds it, for
    /// focusing on it among the rest; null if there is none, so nothing else to ghost.</summary>
    public static NodeId? FocusAmong(AppState s, NodeId node)
    {
        foreach (var (owner, _) in s.Graph.Find(node)?.Owners.Reverse() ?? [])
        {
            if (WholeOf(s, owner.Id) is { Items.Count: > 1 } whole && whole.Items.Any(i => i.Node == node))
            {
                return owner.Id;
            }
        }

        return null;
    }

    /// <summary>One shape, with the others it's focused among; as it is when not focused, or the focus doesn't hold it.</summary>
    private static Shown? Focused(AppState s, Shown? shown)
    {
        // One shape; or an assembly that is one part of the rest (C36).
        if (s.View.Focus is not { } among || shown is null || shown.IsWhole && !(s.Selected == shown.Node && PartPicks.IsPart(s, shown.Node)) || WholeOf(s, among) is not { Items.Count: > 1 } whole ||
            !whole.Items.Any(i => i.Node == shown.Node))
        {
            return shown;
        }

        return shown with { Others = [.. whole.Items.Where(i => i.Node != shown.Node)], FocusedAmong = among };
    }

    private static Shown? Plain(AppState s)
    {
        var graph = s.Graph;
        var nodes = Tree.Nodes(s);
        if (s.SelectedNode is null && nodes.Count == 0)
        {
            return null;
        }

        var target = s.SelectedNode ?? nodes[^1];
        if (Tree.SketchOf(graph, target.Id) is { } sketch)
        {
            target = graph[sketch]; // a sketch's node shows the sketch, the node marked in it
        }

        var label = Tree.Label(graph, target.Id);
        label = char.ToUpperInvariant(label[0]) + label[1..];
        if (s.Choosing is { } choosing && s.SelectedNode is { } chooser && chooser.Id == choosing.Node && Chosen(s, chooser, choosing) is { } chosen)
        {
            return chosen;
        }

        if (s.Inspecting is { } parameter && s.SelectedNode is { } selected && Inspected(s, selected, parameter) is { } inspected)
        {
            return inspected;
        }

        var value = s.ResultOf(target.Id);
        // A node that is off shows the model as it is without it: what it hands on, said to be that (D2, "Suppress").
        if (value is OffValue off)
        {
            var why = Suppressing.Words(graph, target.Id, off);
            if (ShapeOf(off.Passed) is { } passed)
            {
                return new Shown(target.Id, passed, [], [], $"{why}; showing the model without it.");
            }

            value = off; // nothing handed on: the nearest shape above, below, says why
        }

        switch (value)
        {
            case PartValue or SketchValue or CurveValue:
                return new Shown(target.Id, ShapeOf(value)!, [], [], null);
            case MeshValue mesh:
                // Never shown as a solid (D19): the note says what it is, every time it is shown.
                return new Shown(target.Id, mesh.Shown, [], [], $"{label} is a mesh{(mesh.Bodies.Count > 1 ? $" of {mesh.Bodies.Count} bodies ({string.Join(", ", mesh.Bodies.Select(b => b.Name))})" : "")}, not a solid: {mesh.Health.SaidIn(graph.Settings.Length)}.");
            case SurfaceValue surface:
                // Said every time it is shown, as nothing about its look alone says it is no solid.
                return new Shown(target.Id, surface.Shown, [], [], $"{label} is a surface, not a solid: it has no thickness and encloses nothing.");
            case PlacedValue { Inner: { } inner } when ShapesOf(s, target.Id) is { Count: > 0 } parts:
                // An assembly in its place in another (C36): its parts, each still its own.
                return Together(target.Id, parts, $"{label} is an assembly of {AssemblyValue.Count(inner.Every.Count)}, in its place as one. Select one of them to go on into it");
            case PlacedValue { Placed: not AssemblyValue } placed:
                return new Shown(target.Id, placed.Shown, [], [], null) { Placed = PartOf(s, target.Id) };
            case JointFrameValue { Part: { } of, PartName: { } called } when s.ResultOf(of) is PlacedValue { Inner: not null } && ShapesOf(s, of) is { Count: > 0 } parts:
                return Together(of, parts, $"{label} is a joint's frame on {called}, marked in the view; showing {Tree.Label(graph, of)}");
            case JointFrameValue { Part: { } on } when s.ResultOf(on) is PlacedValue { } held && s.Graph.Find(on) is not null:
                // Marked on its part, where that is (Guides.Mark).
                return new Shown(on, held.Shown, [], [], $"{label} is a joint's frame, marked in the view; showing {Tree.Label(graph, on)}, the part it is on.") { Placed = PartOf(s, on) };
            // Its two parts, each in its place, with the joint marked between them (Guides.Mark); the rest of the assembly is ghosted behind.
            case JointValue { Move.Part: { } moves, Against.Part: { } against } when PartOf(s, moves) is { } one && PartOf(s, against) is { } other:
                return Together(target.Id, [.. new[] { other, one }.SelectMany(p => ShapesOf(s, p.Node))],
                    $"{label} is a joint, marked in the view; showing {one.Name} and {other.Name}, the parts it is between");
            case ListValue or GroupValue or AssemblyValue when Whole(s, target, value, label) is { } whole:
                return whole;
            case EdgesValue e when Source(s, target) is { } source:
                return new Shown(source.Node, source.Part, IndicesOf(e.Edges, source.Part.Edges()), [], NoNode(s, source.Node, label));
            case FacesValue f when Source(s, target) is { } source:
                return new Shown(source.Node, source.Part, [], IndicesOf(f.Faces, source.Part.Faces()), NoNode(s, source.Node, label));
        }

        // A failure with places (D17): drawn where they are, on what the node had to work with (the failed node has no
        // result of its own).
        if (value is ErrorValue { Where.Count: > 0, IsNotRun: false } failed && Failed(s, target, failed, label) is { } holding)
        {
            return holding;
        }

        // The nearest shape above (C7: the nodes it can see, nearest first), with the reason this node isn't shown.
        foreach (var (node, owner) in Tree.Visible(graph, target.Id))
        {
            if (!owner && ShapeOf(s.ResultOf(node.Id)) is { } above)
            {
                var why = value switch
                {
                    OffValue off2 => $"{Suppressing.Words(graph, target.Id, off2)}, and hands nothing on",
                    null => $"{label} is being worked out",
                    ErrorValue { IsNotRun: true } => $"{label} didn't run, as an input failed", // it didn't fail itself
                    ErrorValue => $"{label} failed",
                    AssemblyValue => $"{label} has no parts yet",
                    VectorValue point when Core.Operations.BuiltIn.IsPoint(target.Operation) => $"{label} is the point {s.Graph.Settings.Show(point)}, marked in the view",
                    _ => $"{label} is {graph.Settings.Summary(value)}, not a shape",
                };
                return new Shown(node.Id, above, [], [], $"{why}; showing {Tree.Label(graph, node.Id)}.");
            }
        }

        return null;
    }

    /// <summary>
    /// What a failed node with places shows: the input it was given that its message numbers the places in, so the marks'
    /// numbers are the message's; failing that (the input isn't a shape that can be shown, or hasn't the places), the
    /// nearest shape above that holds them, said to be only that, with the places it holds not numbered as the message
    /// numbers them (<see cref="Renumbered"/>). Null if no shape holds them. Kept for the graph, the node, its failure and
    /// the results it looked at, so a change elsewhere (the view, the selection, another node's result) doesn't search the
    /// shapes' edges again.
    /// </summary>
    private static Shown? Failed(AppState s, Node target, ErrorValue failed, string label)
    {
        var graph = s.Graph;
        var inputs = target.Arguments.OrderBy(a => a.Key == "shape" ? 0 : 1).ThenBy(a => a.Key, StringComparer.Ordinal)
                                     .Select(a => (a.Key, Solid: SolidOf(s, target.Id, a.Value))).Where(a => a.Solid is not null).ToList();
        var above = Tree.Visible(graph, target.Id).Where(v => !v.Owner).Select(v => v.Node.Id).ToList();
        IReadOnlyList<object?> looked = [.. inputs.Select(i => (object)i.Solid!.Value.Part), .. above.Select(s.ResultOf)];
        if (s_failed is { } known && ReferenceEquals(known.Graph, graph) && known.Node == target.Id && ReferenceEquals(known.Failure, failed) &&
            known.Looked.Count == looked.Count && known.Looked.Zip(looked).All(p => ReferenceEquals(p.First, p.Second)))
        {
            return known.Shown;
        }

        Shown? shown = null;
        // The input the message's numbers count in: the one each numbered place is at its number in (or the input a place
        // names, a Boolean's tool); with no numbered place, the first input that has any of them.
        var numbered = failed.Where.Where(p => p.Number is not null && p.Input is null).ToList();
        var input = inputs.FirstOrDefault(i => numbered.Count > 0
            ? numbered.All(p => IndexIn(i.Solid!.Value.Part, p) == p.Number)
            : Holds(i.Solid!.Value.Part, failed.Where));
        if (input.Solid is { } given)
        {
            // The shape it was given may be no one node's result (a function's input, a path): then it is just that.
            shown = new Shown(given.Node, given.Part, [], [],
                graph.Find(given.Node) is null ? $"{label} failed; showing the shape it was given." : $"{label} failed; showing {Tree.Label(graph, given.Node)}, the shape it was given.");
        }
        else
        {
            foreach (var id in above)
            {
                if (ShapeOf(s.ResultOf(id)) is { } holds && Holds(holds, failed.Where))
                {
                    shown = new Shown(id, holds, [], [], $"{label} failed; showing {Tree.Label(graph, id)}, which holds these {Kinds(failed.Where)}.")
                    {
                        Renumbered = true,
                    };
                    break;
                }
            }
        }

        s_failed = new FailedShown(graph, target.Id, failed, looked, shown);
        return shown;
    }

    /// <summary>"edges", "faces", "corners", or "places" for a mixture.</summary>
    private static string Kinds(IReadOnlyList<Place> places) =>
        places.Select(p => p.Kind).Distinct().ToList() switch
        {
            ["edge"] => "edges",
            ["face"] => "faces",
            ["vertex"] => "corners",
            _ => "places",
        };

    // The last failed node's shape, and what it was worked out from.
    private sealed record FailedShown(Graph Graph, NodeId Node, ErrorValue Failure, IReadOnlyList<object?> Looked, Shown? Shown);

    private static FailedShown? s_failed;

    /// <summary>
    /// Whether the shape shown isn't the one a failure's message numbers its places in (a failed node's input wasn't a shape
    /// that could be shown, so another that holds the places is): its places' numbers aren't the message's here, so they
    /// aren't shown as if they were.
    /// </summary>
    public bool Renumbered { get; init; }

    /// <summary>The solid or sketch a selector node selects of, as its own evaluation was given it.</summary>
    private static (NodeId Node, ModelShape Part)? Source(AppState s, Node node) =>
        Selectors.In(node, null) is { } selector ? Given(s, node, selector) : null;

    /// <summary>
    /// The shape a selector written in a node was given when the graph was last worked out, with the node that stands
    /// for it in the view; null while it isn't worked out, or where its shape failed. It is the shape the evaluation
    /// really gave it (<see cref="Selectors.Selection(AppState, NodeId, Selector)"/>), so it is right whatever the
    /// selector selects of: a node, a path into a group or a list (<c>design.plate</c>), a function's input as the
    /// function was previewed, or, in a loop's body, the running result its last pass worked on.
    /// <para>
    /// The node that stands for it is the node the selector's shape refers to, where that node's own result is this
    /// very shape, so that picking on it picks on that node's solid. Where no node's result is it (an input, the
    /// running result of a later pass), it is shown under a name of its own that is no node's: it can be looked at,
    /// and a pick on it is refused, saying the picks aren't on a solid in the graph, never taken for another node's.
    /// </para>
    /// </summary>
    private static (NodeId Node, ModelShape Part)? Given(AppState s, Node node, Selector selector)
    {
        if (Selectors.Selection(s, node.Id, selector) is not SelectionValue { Of: var shape })
        {
            return null;
        }

        NodeId? refers = selector.Of switch
        {
            NodeReference r => Tree.Meant(s.Graph, node.Id, r.Node),
            PathReference path => References.Whole(s.Graph, path),
            _ => null,
        };
        if (refers is { } id && s.Graph.Find(id) is not null && Same(s.ResultOf(id), shape))
        {
            return (id, shape);
        }

        var at = SelectorPlace.In(node).FirstOrDefault(found => ReferenceEquals(found.Selector, selector)).Path ?? "";
        return (new NodeId($"{node.Id.Value}:{at}:given"), shape);
    }

    // What to say of a shape shown that is no one node's result (see Given): whose it is, since no node's name says.
    private static string? NoNode(AppState s, NodeId shown, string label) =>
        s.Graph.Find(shown) is null ? $"Showing what {label} selects of, as it was given: no one node's result, so it can't be picked on." : null;

    // Whether a node's result is this very shape (a group stands for its shape, as wherever a shape goes).
    private static bool Same(Value? value, ModelShape shape) =>
        ReferenceEquals(ShapeOf(value is GroupValue { Shape: { } made } ? made : value), shape) ||
        // A Joint frame's faces are of its part's shape as that is drawn, and picked there.
        value is PlacedValue placed && ReferenceEquals(ShapeOf(placed.Shape), shape);

    /// <summary>The solid an argument means, seen from a node, and the node that made it; null if it isn't a solid (yet).
    /// A selection is shown on the shape it is of (D4): a selector's, as it was given it; or a selector node's that an
    /// input refers to. From inside an if or a loop, a plain reference to it means what it works on (D3 of
    /// docs/format-4.md): the node its From refers to.</summary>
    public static (NodeId Node, ModelShape Part)? SolidOf(AppState s, NodeId node, Argument argument)
    {
        if (argument is Selector selector)
        {
            return s.Graph.Find(node) is { } place ? Given(s, place.Node, selector) : null;
        }

        if (argument is NodeReference or PathReference && References.Resolve(s.Graph, argument) is { Left.Count: 0 } reached &&
            s.Graph.Find(reached.Target)?.Node is { } selecting && Selectors.In(selecting, null) is not null)
        {
            return Source(s, selecting);
        }

        NodeId? from = argument switch
        {
            NodeReference r => Tree.Meant(s.Graph, node, r.Node),
            PathReference path when References.Resolve(s.Graph, path) is { Left.Count: 0 } whole => whole.Target,
            _ => null,
        };
        // A solid or a sketch: what selectors select from (C14, C20). A curve has no faces to select.
        return from is { } id && s.Graph.Find(id) is not null && ShapeOf(s.ResultOf(id)) is Part or Sketch ? (id, ShapeOf(s.ResultOf(id))!) : null;
    }

    /// <summary>What a selector written into one of a node's parameters selects (directly, or as a plane moved along
    /// its normal), on the shape it selects of: what the graph's own evaluation said it gave, never worked out again
    /// here. Nothing for one with no rule yet (it selects nothing), or while it isn't worked out, or where it failed:
    /// then the view shows the node as it would otherwise, and the editor's own line says why.</summary>
    private static Shown? Inspected(AppState s, Node node, string parameter)
    {
        if (Selectors.In(node, parameter) is not { } selector || Selectors.Selection(s, node.Id, selector) is not SelectionValue { NoRule: false } selection ||
            Given(s, node, selector) is not { } source)
        {
            return null;
        }

        return selection switch
        {
            EdgesValue e => new Shown(source.Node, source.Part, IndicesOf(e.Edges, source.Part.Edges()), [], NoNode(s, source.Node, Tree.Label(s.Graph, node.Id))) { Inspecting = parameter },
            FacesValue f => new Shown(source.Node, source.Part, [], IndicesOf(f.Faces, source.Part.Faces()), NoNode(s, source.Node, Tree.Label(s.Graph, node.Id))) { Inspecting = parameter },
            _ => null,
        };
    }

    /// <summary>
    /// What the view shows while choosing for a selector (D7 of docs/format-4.md): the shape the selector is of, as it
    /// was given it, to pick on, with what the rule chosen so far selects marked (the picks are marked besides). Until
    /// the evaluation has answered for it in current results (straight after adding the node, or while the graph is
    /// worked out again after the node's own change), the shape the picks are on as the view showed it
    /// (<see cref="Choosing.On"/>), so a click counts at once; once it has answered, its answer, never the shape carried.
    /// Null while neither is known, or where the answer is no shape; the view then shows the node as it would
    /// otherwise, and the bar says why there is nothing to pick on.
    /// </summary>
    private static Shown? Chosen(AppState s, Node node, Choosing choosing)
    {
        if (Selectors.In(node, choosing.Parameter) is not { } selector)
        {
            return null;
        }

        var label = Tree.Label(s.Graph, node.Id);
        if (!Answered(s, node.Id, selector))
        {
            return choosing.On is { } on && Choose.Source(s, choosing) is { } of && s.Graph.Find(of) is not null
                ? new Shown(of, on, [], [], NoNode(s, of, label)) { Choosing = choosing }
                : null;
        }

        if (Given(s, node, selector) is not { } source)
        {
            return null;
        }

        return Selectors.Selection(s, node.Id, selector) switch
        {
            EdgesValue { NoRule: false } e => new Shown(source.Node, source.Part, IndicesOf(e.Edges, source.Part.Edges()), [], NoNode(s, source.Node, label)) { Choosing = choosing },
            FacesValue { NoRule: false } f => new Shown(source.Node, source.Part, [], IndicesOf(f.Faces, source.Part.Faces()), NoNode(s, source.Node, label)) { Choosing = choosing },
            _ => new Shown(source.Node, source.Part, [], [], NoNode(s, source.Node, label)) { Choosing = choosing },
        };
    }

    /// <summary>
    /// What a selector with a rule selects now, as picks on the shape it is of, by that node's id (C17), with the shape:
    /// what choosing in the view begins with for it (<see cref="Choose.Start"/>). Null while it isn't worked out, where
    /// it failed, or where its shape is no node's result.
    /// </summary>
    internal static (ModelShape Part, IReadOnlySet<Scene.ElementRef> Picks)? Picks(AppState s, Node node, Selector selector)
    {
        if (s.Stale || Given(s, node, selector) is not { } source || s.Graph.Find(source.Node) is null)
        {
            return null;
        }

        static IReadOnlySet<Scene.ElementRef> Refs(NodeId of, Scene.ElementKind kind, int[] indices) =>
            indices.Select(i => new Scene.ElementRef(of.Value, kind, i)).ToHashSet();
        return Selectors.Selection(s, node.Id, selector) switch
        {
            EdgesValue { NoRule: false } e => (source.Part, Refs(source.Node, Scene.ElementKind.Edge, IndicesOf(e.Edges, source.Part.Edges()))),
            FacesValue { NoRule: false } f => (source.Part, Refs(source.Node, Scene.ElementKind.Face, IndicesOf(f.Faces, source.Part.Faces()))),
            _ => null,
        };
    }

    /// <summary>Whether the evaluation has answered what a selector selects (a selection, or an error), for this very
    /// selector, in results that are current (<see cref="AppState.Stale"/>): from then its answer, not a shape carried,
    /// is what a choice picks on.</summary>
    internal static bool Answered(AppState s, NodeId node, Selector selector) => !s.Stale && Selectors.Selection(s, node, selector) is not null;

    /// <summary>What the view is choosing for, while this is the shape it picks on.</summary>
    public Choosing? Choosing { get; init; }

    /// <summary>The parameter whose inline selector this shows, if it shows one.</summary>
    public string? Inspecting { get; init; }

    /// <summary>The shapes shown together, when a list or a group is shown whole: each its own item in the view, with the
    /// node it came from where it has one. Empty for one shape. <see cref="Shape"/> is then all of them as one, for
    /// exporting and pictures. Picking works on one node's shape, so it's off while several are shown.</summary>
    public IReadOnlyList<ShownItem> Items { get; init; } = [];

    /// <summary>While focused (docs/picking-and-seeing.md), the other shapes of the list or group it's among, ghosted
    /// round this one and not picked; else empty.</summary>
    public IReadOnlyList<ShownItem> Others { get; init; } = [];

    /// <summary>The part of an assembly this shows by itself, in its place, where that is what is selected.</summary>
    public AssemblyPart? Placed { get; init; }

    /// <summary>The part of an assembly a node is, as the assembly holds it (its name, its colour); null for any other node, and while
    /// its assembly isn't made.</summary>
    public static AssemblyPart? PartOf(AppState s, NodeId id) =>
        s.Graph.Find(id) is { Owners: [.., var (owner, _)] } && owner.Operation == Flow.Assembly && s.ResultOf(owner.Id) is AssemblyValue assembly
            ? assembly.Parts.FirstOrDefault(p => p.Node == id) : null;

    /// <summary>What a part of an assembly shows: its shape, or each of the shapes of the assembly it places, where they are.</summary>
    internal static IReadOnlyList<ShownItem> ShapesOf(AppState s, NodeId part) =>
        s.Graph.Find(part) is { Owners: [.., var (owner, _)] } && owner.Operation == Flow.Assembly && s.ResultOf(owner.Id) is AssemblyValue assembly
            ? [.. assembly.Every.Where(l => l.Top == part).Select(l => Item(l, l.Id, l.Way.Count > 1 ? l.Way[1] : l.Top))] : [];

    private static ShownItem Item(AssemblyLeaf leaf, string id, NodeId? node) => new(id, node, leaf.Part.Placed.Shown) { Part = leaf.Part, Top = leaf.Top };

    /// <summary>The list or group this shape is focused among, while focused.</summary>
    public NodeId? FocusedAmong { get; init; }

    /// <summary>Whether several shapes are shown together (a list, or a group showing all of them).</summary>
    public bool IsWhole => Items.Count > 0;

    /// <summary>
    /// What a list or a group shows (C8, 0.2.0): a list all its items, each where it is (never spread out); a group its
    /// shape, its last node that makes one, shown as that node's own, so it can be picked on. Null when there's no
    /// shape in it.
    /// </summary>
    private static Shown? Whole(AppState s, Node target, Value value, string label)
    {
        if (target.Operation == Flow.Group)
        {
            if (LastShape(s, target) is not { } last)
            {
                return null;
            }

            return last.Count == 1 && last[0].Node is { } node
                ? new Shown(node, last[0].Shape, [], [], $"{label} shows its last shape, {Tree.Label(s.Graph, node)}.") { Placed = last[0].Part }
                : Together(target.Id, last, $"{label} shows its last shape, {Tree.Label(s.Graph, last[0].Node ?? target.Id)}");
        }

        var failed = 0;
        var items = ItemsOf(s, target, value, ref failed);
        if (items.Count == 0)
        {
            return null;
        }

        if (value is AssemblyValue assembly)
        {
            var left = assembly.LeftOut.Count == 0 ? "" : $"; {AssemblyValue.Listed(assembly.LeftOut)} {(assembly.LeftOut.Count == 1 ? "is" : "are")} left out";
            return Together(target.Id, items, $"{label}: {AssemblyValue.Count(assembly.Every.Count)}, each in its place{left}. Shift+click a face or an edge on each of two parts to join them. Select a part to see it by itself, or point at one and {KeyText.Press("view.focus")} to focus on it among the rest");
        }

        var note = $"{label}: {items.Count} shape{(items.Count == 1 ? "" : "s")} together. Select one to pick on it, or point at one and {KeyText.Press("view.focus")} to focus on it among the rest";
        return Together(target.Id, items, failed > 0 ? $"{note}; {failed} failed and aren't shown" : note);
    }

    /// <summary>What a list or group node shows (and exports) as a whole, or its last shape; null for any other node, or
    /// one with no shape in it.</summary>
    public static Shown? WholeOf(AppState s, NodeId id)
    {
        // A node that is off handing on a list or a group (D2, "Suppress"): what its base shows, as what is exported.
        if (s.ResultOf(id) is OffValue { Passed: ListValue or GroupValue or AssemblyValue } && s.Graph.Find(id)?.Node is { } off &&
            HandingOn.BaseOf(s.Graph, Registry.Default, off) is { } @base && HandingOn.Resolve(s.Graph, @base.Reference) is { Left.Count: 0 } reached &&
            reached.Target != id)
        {
            return WholeOf(s, reached.Target);
        }

        if (s.Graph.Find(id)?.Node is not { } node || s.ResultOf(id) is not (ListValue or GroupValue or AssemblyValue) || s.ResultOf(id) is not { } value)
        {
            return null;
        }

        var label = Tree.Label(s.Graph, id);
        return Whole(s, node, value, char.ToUpperInvariant(label[0]) + label[1..]);
    }

    private static Shown Together(NodeId node, IReadOnlyList<ShownItem> items, string note) =>
        new(node, Combined(items), [], [], note + ".") { Items = items };

    /// <summary>A group's shape (Flow.ShapeOf) as items: one shape, or a list's or a group's. Null when it has none, or
    /// its shape failed or has nothing to show (the group's node says why).</summary>
    private static IReadOnlyList<ShownItem>? LastShape(AppState s, Node group)
    {
        // Passing over a node off with nothing to hand on, as the evaluator's group does (D2, "Suppress").
        if (Flow.ShapeOf(group, Registry.Default.Find, id => s.Graph.Find(id)?.Node is { } n && HandingOn.HandsNothingOn(n, s.ResultOf(id))) is not { } made)
        {
            return null;
        }

        var failed = 0;
        return ItemsOf(s, made, s.ResultOf(made.Id), ref failed) is { Count: > 0 } items ? items : null;
    }

    /// <summary>The shapes a node's value holds, in order. A list's or a group's nodes give their own (a group inside by
    /// its own setting); a list or group with no nodes behind it (a loop's, say) gives every shape in it. Failures are
    /// counted, not shown.</summary>
    private static List<ShownItem> ItemsOf(AppState s, Node node, Value? value, ref int failed)
    {
        var items = new List<ShownItem>();
        switch (value)
        {
            // A mesh among them too, drawn as its triangles as it is shown alone (D19): never left out without a word.
            case PartValue or SketchValue or CurveValue or MeshValue or SurfaceValue:
                items.Add(new ShownItem(node.Id.Value, node.Id, ShapeOf(value)!));
                break;
            // Off (D2, "Suppress"): what it hands on, under its own name; with nothing to hand on, nothing.
            case OffValue { Passed: PartValue or SketchValue or CurveValue or MeshValue or SurfaceValue } off:
                items.Add(new ShownItem(node.Id.Value, node.Id, ShapeOf(off.Passed)!));
                break;
            case ErrorValue { Code: not ("swarf.not-run" or "swarf.not-taken") }:
                failed++;
                break;
            case GroupValue when node.Operation == Flow.Group:
                items.AddRange(LastShape(s, node) ?? []);
                break;
            case ListValue when node.Operation == Flow.List:
                foreach (var inner in node.Block("items")?.Nodes ?? [])
                {
                    items.AddRange(ItemsOf(s, inner, s.ResultOf(inner.Id), ref failed));
                }

                break;
            // Its parts under their own nodes, as a list's items are; made by a call or a loop, under the name of what made it.
            case AssemblyValue assembly when node.Operation == Flow.Assembly:
                // Every shape in it, one in an inner assembly under the part that places that: a click takes that one, whole.
                items.AddRange(assembly.Every.Select(l => Item(l, l.Id, l.Top)));
                break;
            case ListValue or GroupValue or AssemblyValue:
                Unrowed(node.Id.Value, value, items);
                break;
        }

        return items;
    }

    /// <summary>The shapes in a value no nodes stand behind: a list's in order, a group's shape.</summary>
    private static void Unrowed(string id, Value value, List<ShownItem> items)
    {
        switch (value)
        {
            case PartValue or SketchValue or CurveValue or MeshValue or SurfaceValue:
                items.Add(new ShownItem(id, null, ShapeOf(value)!));
                break;
            case ListValue l:
                for (var i = 0; i < l.Items.Count; i++)
                {
                    Unrowed($"{id}[{i}]", l.Items[i], items);
                }

                break;
            case GroupValue { Shape: { } shape }:
                Unrowed(id, shape, items);
                break;
            case AssemblyValue assembly:
                items.AddRange(assembly.Every.Select(l => Item(l, $"{id}/{l.Id}", null)));
                break;
        }
    }

    /// <summary>Several shapes as one, for exporting and pictures: a part of the solids, a sketch of the sketches, or,
    /// mixed, a part of them all. With a mesh, a surface or an assembly's part among them, an assembly of them all: drawn and measured as a whole, but
    /// neither a solid nor a sketch, so nothing reads a mesh's triangles or a surface as a solid's faces (D19); an export takes the
    /// solids, the meshes and the surfaces each as they are (Exports.Items).</summary>
    private static ModelShape Combined(IReadOnlyList<ShownItem> items) =>
        // What it is of, for how sure what is measured on it is: a part of an assembly by the shape it places, as the assembly's is said.
        Figured.Noted(PutTogether(items), items.Select(i => i.Part is { } part ? Figured.Of(part.Placed.Shape) : Figured.Of(i.Shape)));

    private static ModelShape PutTogether(IReadOnlyList<ShownItem> items)
    {
        if (items.All(i => i.Shape is Sketch))
        {
            return new Sketch(items.Select(i => i.Shape.Shape));
        }

        if (items.Any(i => i.Part is not null || MeshValue.IsMesh(i.Shape) || SurfaceValue.IsSurface(i.Shape)))
        {
            return new Assembly(items.Select(i => i.Shape));
        }

        return new Part(items.Select(i => i.Shape.Shape));
    }

    /// <summary>Whether a shape has any of the places' own edges, faces or corners.</summary>
    public static bool Holds(ModelShape shape, IReadOnlyList<Place> places) => places.Any(p => IndexIn(shape, p) is not null);

    /// <summary>A place's number in a shape's own edges, faces or vertices (the viewer's numbering, C17), found by Kerf's
    /// shape, not by the number the message gives, which counts in whichever input holds it; null if the shape hasn't it.</summary>
    public static int? IndexIn(ModelShape shape, Place place)
    {
        if (place.Shape is not { } wanted)
        {
            return null;
        }

        IEnumerable<Kerf.Topology.Shape> all = place.Kind switch
        {
            "edge" => shape.Edges().Select(e => e.AsShape()),
            "face" => shape.Faces().Select(f => f.AsShape()),
            "vertex" => shape.Vertices().Select(v => v.AsShape()),
            _ => [],
        };
        var i = 0;
        foreach (var one in all)
        {
            if (one.IsSame(wanted))
            {
                return i;
            }

            i++;
        }

        return null;
    }

    /// <summary>Where each selected subshape is in the solid's list (the same subshape, whatever its orientation).</summary>
    private static int[] IndicesOf<T>(ShapeList<T> selected, ShapeList<T> all) where T : IShape
    {
        var indices = new List<int>();
        foreach (var e in selected)
        {
            for (var i = 0; i < all.Count; i++)
            {
                if (all[i].AsShape().IsSame(e.AsShape()))
                {
                    indices.Add(i);
                    break;
                }
            }
        }

        return [.. indices];
    }
}

/// <summary>One of several shapes shown together: its id in the view, the node it came from (null for a value no node
/// stands behind, such as a loop's list), and the shape. Several may come from one node: the shapes of an assembly another part places.</summary>
public sealed record ShownItem(string Id, NodeId? Node, ModelShape Shape)
{
    /// <summary>The part of an assembly it is, for its name and its colour; null for any other shape.</summary>
    public AssemblyPart? Part { get; init; }

    /// <summary>The Part node of the assembly shown that it is, or is in: what a joint moves and an exploded view takes out whole (C36).</summary>
    public NodeId? Top { get; init; }
}
