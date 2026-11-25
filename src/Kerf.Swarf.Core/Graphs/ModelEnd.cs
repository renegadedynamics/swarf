using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Graphs;

/// <summary>
/// The model's end, the one rule the view (Shown.End) and the warning of a part twice in a List (<see cref="PartAgain"/>)
/// both read: the last node of a block that gives a part, or a List or a Group holding one, going back past those that
/// give something else (a number, a sketch begun for the next feature, a plane, a List of sketches). Decided by what each
/// node gave where it has been worked out, and only where it hasn't (or failed) by what the graph says it gives
/// (<see cref="Gives.Part"/>), so what is shown and what is warned of can't disagree once the model has run.
/// </summary>
public static class ModelEnd
{
    /// <summary>Whether a value holds a part, as the view shows it: a part; a List one of whose items does; a Group whose
    /// shape does; a node that is off, what it hands on.</summary>
    public static bool HoldsPart(Value? value) => value switch
    {
        PartValue => true,
        OffValue { Passed: { } passed } => HoldsPart(passed),
        ListValue list => list.Items.Any(HoldsPart),
        GroupValue group => HoldsPart(group.Shape),
        _ => false,
    };

    /// <summary>
    /// The model's end among <paramref name="nodes"/>, by their results (<paramref name="result"/>; null where not yet
    /// worked out). A node that is off counts where what it hands on holds a part, or failed; one that failed, or isn't
    /// worked out, where the graph says it gives a part, a node whose kind can't be told counting
    /// (<paramref name="unsure"/>) for the view, so an earlier part is never shown in the place of one being worked out.
    /// </summary>
    public static Node? Of(Graph graph, Registry registry, IReadOnlyList<Node> nodes, Func<NodeId, Value?> result, bool unsure = true)
    {
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            var node = nodes[i];
            switch (result(node.Id))
            {
                case OffValue { Passed: ErrorValue }:
                    return node;
                case OffValue { Passed: { } passed } when HoldsPart(passed):
                    return node;
                case OffValue:
                    continue;
                case ErrorValue or null when Gives.Part(graph, registry, node, unsure):
                    return node;
                case ErrorValue or null:
                    continue;
                case var value when HoldsPart(value):
                    return node;
            }
        }

        return null;
    }

    /// <summary>
    /// The Lists shown as the model, by the results of a run: its end; each List or Group's shape that is an item of one,
    /// and so on in; the taken block's result of an if, a switch or a loop that is one; and in a function's body, the
    /// body's result, for each of the graph's calls that is one, walked as that call's run went (<paramref name="ran"/>:
    /// the body's nodes that ran for it), or from the graph where that isn't known, every block then walked, so a mistake
    /// is a false alarm. With each List, the graph's calls through which it is shown (none for one of the graph's own).
    /// </summary>
    public static IReadOnlyDictionary<NodeId, IReadOnlyList<NodeId>> Shown(Graph graph, Registry registry, Func<NodeId, Value?> result,
                                                                            Func<NodeId, IReadOnlySet<NodeId>?>? ran = null, bool unsure = true)
    {
        var lists = new Dictionary<NodeId, List<NodeId>>();
        var seen = new HashSet<(NodeId? Call, NodeId Node)>();
        // In: null for the graph's own nodes, walked by their results; else the graph's call a body is walked for, and the
        // body's nodes that ran for it (null where not known).
        void Walk(Node? node, NodeId? call, IReadOnlySet<NodeId>? done)
        {
            if (node is null || !seen.Add((call, node.Id)))
            {
                return;
            }

            Value? Of(NodeId id) => call is null ? result(id) : null;
            if (node.Suppressed || Of(node.Id) is OffValue)
            {
                // Off: what it hands on is shown, as its base.
                if (HandingOn.BaseOf(graph, registry, node) is (_, NodeReference r) && graph.Find(r.Node) is { } b)
                {
                    Walk(b.Node, call, done);
                }

                return;
            }

            if (node.Operation == Flow.List)
            {
                var by = lists.TryGetValue(node.Id, out var known) ? known : lists[node.Id] = [];
                if (call is { } c && !by.Contains(c))
                {
                    by.Add(c);
                }

                foreach (var item in node.Block("items")?.Nodes ?? [])
                {
                    Walk(item, call, done);
                }
            }
            else if (node.Operation == Flow.Group)
            {
                Walk(call is null ? Flow.ShapeOf(node, registry.Find, id => graph.Find(id)?.Node is { } n && HandingOn.HandsNothingOn(registry.Find, n, Of(id)))
                         : Gives.ShapeOf(node, registry), call, done);
            }
            else if (node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal))
            {
                // A body is walked for each of the graph's calls that shows it; one in a body, for the call round it.
                if (graph.Function(node.Operation) is { } f)
                {
                    var outer = call ?? node.Id;
                    Walk(Gives.Result(graph, registry, f.Body), outer, call is null ? ran?.Invoke(node.Id) : done);
                }
            }
            else if (registry.Find(node.Operation) is { } op && Flow.HasBlocks(op) && op.Id != Flow.Sketch)
            {
                foreach (var block in node.Blocks.Where(b => b.Name != "condition"))
                {
                    // Only the block taken: by the graph's results, a block not taken gives its nodes "not taken"; in a
                    // body, by which of its nodes ran for the call, every block where that isn't known.
                    if (Gives.Result(graph, registry, block.Nodes) is not { } last ||
                        (call is null ? Of(last.Id) is ErrorValue { Code: "swarf.not-taken" } : done is not null && !done.Contains(last.Id)))
                    {
                        continue;
                    }

                    Walk(last, call, done);
                }
            }
        }

        Walk(Of(graph, registry, graph.Nodes, result, unsure), null, null);
        return lists.ToDictionary(l => l.Key, l => (IReadOnlyList<NodeId>)l.Value);
    }
}
