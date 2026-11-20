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
public sealed record Shown(NodeId Node, ModelShape Shape, IReadOnlyList<int> Edges, IReadOnlyList<int> Faces, string? Note)
{
    // A curve's segments as one Kerf curve to show, made once per value so the view sees the same shape each time and
    // doesn't mesh it again.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CurveValue, Curve> Joined = new();

    /// <summary>The shape a value can be shown as: a solid, a sketch, or a curve's segments; else null.</summary>
    public static ModelShape? ShapeOf(Value? value) => value switch
    {
        PartValue p => p.Part,
        SketchValue k => k.Sketch,
        CurveValue o => Joined.GetValue(o, v => new Curve(v.Segments.SelectMany(c => c.Edges()))),
        _ => null,
    };

    /// <summary>What to show for a state, or null if there is no solid at or above the selected node yet. While focused
    /// (<see cref="ViewOptions.Focus"/>), with the other shapes of the list or group it's focused among.</summary>
    public static Shown? For(AppState s) => Focused(s, Plain(s));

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
        if (s.View.Focus is not { } among || shown is null || shown.IsWhole || WholeOf(s, among) is not { Items.Count: > 1 } whole ||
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
        if (s.Inspecting is { } parameter && s.SelectedNode is { } selected && Inspected(s, selected, parameter) is { } inspected)
        {
            return inspected;
        }

        var value = s.ResultOf(target.Id);
        switch (value)
        {
            case PartValue or SketchValue or CurveValue:
                return new Shown(target.Id, ShapeOf(value)!, [], [], null);
            case ListValue or GroupValue when Whole(s, target, value, label) is { } whole:
                return whole;
            case EdgesValue e when Source(s, target) is { } source:
                return new Shown(source.Node, source.Part, IndicesOf(e.Edges, source.Part.Edges()), [], null);
            case FacesValue f when Source(s, target) is { } source:
                return new Shown(source.Node, source.Part, [], IndicesOf(f.Faces, source.Part.Faces()), null);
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
                    null => $"{label} is being worked out",
                    ErrorValue { IsNotRun: true } => $"{label} didn't run, as an input failed", // it didn't fail itself
                    ErrorValue => $"{label} failed",
                    _ => $"{label} is {value.Summary}, not a shape",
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
        IReadOnlyList<Value?> looked = [.. inputs.Select(i => s.ResultOf(i.Solid!.Value.Node)), .. above.Select(s.ResultOf)];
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
            shown = new Shown(given.Node, given.Part, [], [], $"{label} failed; showing {Tree.Label(graph, given.Node)}, the shape it was given.");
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
    private sealed record FailedShown(Graph Graph, NodeId Node, ErrorValue Failure, IReadOnlyList<Value?> Looked, Shown? Shown);

    private static FailedShown? s_failed;

    /// <summary>
    /// Whether the shape shown isn't the one a failure's message numbers its places in (a failed node's input wasn't a shape
    /// that could be shown, so another that holds the places is): its places' numbers aren't the message's here, so they
    /// aren't shown as if they were.
    /// </summary>
    public bool Renumbered { get; init; }

    /// <summary>The solid or sketch a selector node selects of: its selector's shape's result.</summary>
    private static (NodeId Node, ModelShape Part)? Source(AppState s, Node node) =>
        Selectors.In(node, null) is { } selector ? SolidOf(s, node.Id, selector.Of) : null;

    /// <summary>The solid an argument means, seen from a node, and the node that made it; null if it isn't a solid (yet).
    /// From inside an if or a loop, a reference to it means what it works on (D3 of docs/format-4.md): the node its From
    /// refers to, which for a loop is the first pass's.</summary>
    public static (NodeId Node, ModelShape Part)? SolidOf(AppState s, NodeId node, Argument argument)
    {
        // A selection is shown on the shape it is of (D4): a selector's, or a selector node's that an input refers to.
        if (argument is Selector selector)
        {
            return SolidOf(s, node, selector.Of);
        }

        if (argument is NodeReference named && s.Graph.Find(named.Node)?.Node is { } selecting && Selectors.In(selecting, null) is not null)
        {
            return Source(s, selecting);
        }

        NodeId? from = argument switch
        {
            NodeReference r => Tree.Meant(s.Graph, node, r.Node),
            _ => null,
        };
        // A solid or a sketch: what selectors select from (C14, C20). A curve has no faces to select.
        return from is { } id && s.Graph.Find(id) is not null && ShapeOf(s.ResultOf(id)) is Part or Sketch ? (id, ShapeOf(s.ResultOf(id))!) : null;
    }

    /// <summary>What a selector written into one of a node's parameters selects (directly, or as a plane moved along
    /// its normal), on the shape it selects of. Nothing for one with no rule yet: it selects nothing.</summary>
    private static Shown? Inspected(AppState s, Node node, string parameter)
    {
        if (Selectors.In(node, parameter) is not { Steps: { } steps, Selects: var of } selector || SolidOf(s, node.Id, selector.Of) is not { } source)
        {
            return null;
        }

        try
        {
            var indices = Core.Selection.SelectorSearch.Selected(source.Part, of, steps);
            return of == Core.Selection.SelectorOf.Edges
                ? new Shown(source.Node, source.Part, indices, [], null) { Inspecting = parameter }
                : new Shown(source.Node, source.Part, [], indices, null) { Inspecting = parameter };
        }
        catch (Core.Selection.SelectorException)
        {
            return null;
        }
    }

    /// <summary>The parameter whose inline selector this shows, if it shows one.</summary>
    public string? Inspecting { get; init; }

    /// <summary>The shapes shown together, when a list or a group is shown whole: each its own item in the view, with the
    /// node it came from where it has one. Empty for one shape. <see cref="Shape"/> is then all of them as one, for
    /// exporting and pictures. Picking works on one node's shape, so it's off while several are shown.</summary>
    public IReadOnlyList<ShownItem> Items { get; init; } = [];

    /// <summary>While focused (docs/picking-and-seeing.md), the other shapes of the list or group it's among, ghosted
    /// round this one and not picked; else empty.</summary>
    public IReadOnlyList<ShownItem> Others { get; init; } = [];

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
                ? new Shown(node, last[0].Shape, [], [], $"{label} shows its last shape, {Tree.Label(s.Graph, node)}.")
                : Together(target.Id, last, $"{label} shows its last shape, {Tree.Label(s.Graph, last[0].Node ?? target.Id)}");
        }

        var failed = 0;
        var items = ItemsOf(s, target, value, ref failed);
        if (items.Count == 0)
        {
            return null;
        }

        var note = $"{label}: {items.Count} shape{(items.Count == 1 ? "" : "s")} together. Select one to pick on it, or point at one and press Q to focus on it among the rest";
        return Together(target.Id, items, failed > 0 ? $"{note}; {failed} failed and aren't shown" : note);
    }

    /// <summary>What a list or group node shows (and exports) as a whole, or its last shape; null for any other node, or
    /// one with no shape in it.</summary>
    public static Shown? WholeOf(AppState s, NodeId id)
    {
        if (s.Graph.Find(id)?.Node is not { } node || s.ResultOf(id) is not (ListValue or GroupValue) || s.ResultOf(id) is not { } value)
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
        if (Flow.ShapeOf(group, Registry.Default.Find) is not { } made)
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
            case PartValue or SketchValue or CurveValue:
                items.Add(new ShownItem(node.Id.Value, node.Id, ShapeOf(value)!));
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
            case ListValue or GroupValue:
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
            case PartValue or SketchValue or CurveValue:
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
        }
    }

    /// <summary>Several shapes as one, for exporting and pictures: a part of the solids, a sketch of the sketches, or,
    /// mixed, a part of them all.</summary>
    private static ModelShape Combined(IReadOnlyList<ShownItem> items)
    {
        if (items.All(i => i.Shape is Sketch))
        {
            return new Sketch(items.Select(i => (Kerf.Topology.Shape)i.Shape.Shape));
        }

        return new Part(items.Select(i => (Kerf.Topology.Shape)i.Shape.Shape));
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
/// stands behind, such as a loop's list), and the shape.</summary>
public sealed record ShownItem(string Id, NodeId? Node, ModelShape Shape);
