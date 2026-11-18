using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.State;

/// <summary>
/// What the view shows (vision.md: the model at any node): the selected node's solid, sketch or outline (C20), or for a
/// selector node the solid it selects from with its selection marked, or else the nearest of those above, saying why.
/// A list, or a group showing all its shapes, shows several shapes at once, each where it is (<see cref="Items"/>);
/// a group showing its last shape shows that node's (C8, 0.2.0).
/// Edges and faces are marked by their index in the shape's own <c>Edges()</c> or <c>Faces()</c>, the numbering the
/// viewer uses (C17).
/// </summary>
public sealed record Shown(NodeId Node, ModelShape Shape, IReadOnlyList<int> Edges, IReadOnlyList<int> Faces, string? Note)
{
    // An outline's segments as one curve to show, made once per outline so the view sees the same shape each time and
    // doesn't mesh it again.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<OutlineValue, Curve> Outlines = new();

    /// <summary>The shape a value can be shown as: a solid, a sketch, or an outline's segments; else null.</summary>
    public static ModelShape? ShapeOf(Value? value) => value switch
    {
        PartValue p => p.Part,
        SketchValue k => k.Sketch,
        OutlineValue o => Outlines.GetValue(o, v => new Curve(v.Segments.SelectMany(c => c.Edges()))),
        _ => null,
    };

    /// <summary>What to show for a state, or null if there is no solid at or above the selected node yet.</summary>
    public static Shown? For(AppState s)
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
            case PartValue or SketchValue or OutlineValue:
                return new Shown(target.Id, ShapeOf(value)!, [], [], null);
            case ListValue or ObjectValue when Whole(s, target, value, label) is { } whole:
                return whole;
            case EdgesValue e when Source(s, target) is { } source:
                return new Shown(source.Node, source.Part, IndicesOf(e.Edges, source.Part.Edges()), [], null);
            case FacesValue f when Source(s, target) is { } source:
                return new Shown(source.Node, source.Part, [], IndicesOf(f.Faces, source.Part.Faces()), null);
        }

        // The nearest shape above (C7: the nodes it can see, nearest first), with the reason this node isn't shown.
        foreach (var (node, owner) in Tree.Visible(graph, target.Id))
        {
            if (!owner && ShapeOf(s.ResultOf(node.Id)) is { } above)
            {
                var why = value switch
                {
                    null => $"{label} is being worked out",
                    ErrorValue => $"{label} failed",
                    _ => $"{label} is {value.Summary}, not a shape",
                };
                return new Shown(node.Id, above, [], [], $"{why}; showing {Tree.Label(graph, node.Id)}.");
            }
        }

        return null;
    }

    /// <summary>The solid or sketch a selector node selects from: its "shape" argument's result.</summary>
    private static (NodeId Node, ModelShape Part)? Source(AppState s, Node node) =>
        node.Arguments.TryGetValue("shape", out var shape) ? SolidOf(s, node.Id, shape) : null;

    /// <summary>The solid an argument means, seen from a node, and the node that made it; null if it isn't a solid (yet).
    /// The node above of a block's first node is the node above its owner (C8: the first pass's).</summary>
    public static (NodeId Node, ModelShape Part)? SolidOf(AppState s, NodeId node, Argument argument)
    {
        NodeId? from = argument switch
        {
            Above => Tree.Above(s.Graph, node),
            NodeReference r => r.Node,
            _ => null,
        };
        // A solid or a sketch: what selectors select from (C14, C20). An outline has no faces to select.
        return from is { } id && s.Graph.Find(id) is not null && ShapeOf(s.ResultOf(id)) is Part or Sketch ? (id, ShapeOf(s.ResultOf(id))!) : null;
    }

    /// <summary>What an inline selector in one of a node's parameters selects, on the solid it selects from.</summary>
    private static Shown? Inspected(AppState s, Node node, string parameter)
    {
        if (!node.Arguments.TryGetValue(parameter, out var a) || a is not Call call || Selectors.OfOperation(call.Operation) is not { } of ||
            !call.Arguments.TryGetValue("shape", out var shape) || SolidOf(s, node.Id, shape) is not { } source ||
            Selectors.StepsOf(call.Arguments) is not { } steps)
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

    /// <summary>Whether several shapes are shown together (a list, or a group showing all of them).</summary>
    public bool IsWhole => Items.Count > 0;

    /// <summary>
    /// What a list or a group shows (C8, 0.2.0): a list all its items, each where it is (never spread out); a group,
    /// by its Shows setting, its last node that makes a shape (the default) or all of them. A group's last shape is
    /// shown as its node's own, so it can be picked on. Null when there's no shape in it.
    /// </summary>
    private static Shown? Whole(AppState s, Node target, Value value, string label)
    {
        if (target.Operation == Flow.Object && !ShowsAll(target))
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

        var what = target.Operation == Flow.Object ? "all its shapes" : $"{items.Count} shape{(items.Count == 1 ? "" : "s")}";
        var note = $"{label}: {what} together. Select one to pick on it";
        return Together(target.Id, items, failed > 0 ? $"{note}; {failed} failed and aren't shown" : note);
    }

    /// <summary>What a list or group node shows (and exports) as a whole, or its last shape; null for any other node, or
    /// one with no shape in it.</summary>
    public static Shown? WholeOf(AppState s, NodeId id)
    {
        if (s.Graph.Find(id)?.Node is not { } node || s.ResultOf(id) is not (ListValue or ObjectValue) || s.ResultOf(id) is not { } value)
        {
            return null;
        }

        var label = Tree.Label(s.Graph, id);
        return Whole(s, node, value, char.ToUpperInvariant(label[0]) + label[1..]);
    }

    private static Shown Together(NodeId node, IReadOnlyList<ShownItem> items, string note) =>
        new(node, Combined(items), [], [], note + ".") { Items = items };

    private static bool ShowsAll(Node group) =>
        group.Arguments.TryGetValue(Flow.Shows, out var a) && a is Literal { Value: ChoiceValue { Choice: Flow.ShowsAll } };

    /// <summary>A group's last node that has something to show, as items: one shape, or a list's or group's.</summary>
    private static IReadOnlyList<ShownItem>? LastShape(AppState s, Node group)
    {
        var nodes = group.Block("nodes")?.Nodes ?? [];
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            var failed = 0;
            if (ItemsOf(s, nodes[i], s.ResultOf(nodes[i].Id), ref failed) is { Count: > 0 } items)
            {
                return items;
            }
        }

        return null;
    }

    /// <summary>The shapes a node's value holds, in order. A list's or a group's nodes give their own (a group inside by
    /// its own setting); a list or group with no nodes behind it (a loop's, say) gives every shape in it. Failures are
    /// counted, not shown.</summary>
    private static List<ShownItem> ItemsOf(AppState s, Node node, Value? value, ref int failed)
    {
        var items = new List<ShownItem>();
        switch (value)
        {
            case PartValue or SketchValue or OutlineValue:
                items.Add(new ShownItem(node.Id.Value, node.Id, ShapeOf(value)!));
                break;
            case ErrorValue { Code: not ("swarf.not-run" or "swarf.not-taken") }:
                failed++;
                break;
            case ObjectValue when node.Operation == Flow.Object && !ShowsAll(node):
                items.AddRange(LastShape(s, node) ?? []);
                break;
            case ListValue or ObjectValue when node.Operation is Flow.Object or Flow.List:
                foreach (var inner in node.Block(node.Operation == Flow.Object ? "nodes" : "items")?.Nodes ?? [])
                {
                    items.AddRange(ItemsOf(s, inner, s.ResultOf(inner.Id), ref failed));
                }

                break;
            case ListValue or ObjectValue:
                Unrowed(node.Id.Value, value, items);
                break;
        }

        return items;
    }

    /// <summary>The shapes in a value no nodes stand behind: a list's in order, a group's by its properties' names.</summary>
    private static void Unrowed(string id, Value value, List<ShownItem> items)
    {
        switch (value)
        {
            case PartValue or SketchValue or OutlineValue:
                items.Add(new ShownItem(id, null, ShapeOf(value)!));
                break;
            case ListValue l:
                for (var i = 0; i < l.Items.Count; i++)
                {
                    Unrowed($"{id}[{i}]", l.Items[i], items);
                }

                break;
            case ObjectValue o:
                foreach (var key in o.Properties.Keys.Order(StringComparer.Ordinal))
                {
                    Unrowed($"{id}.{key}", o.Properties[key], items);
                }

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
