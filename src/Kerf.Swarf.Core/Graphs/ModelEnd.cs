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
    /// body's result, where a call of it is one, walked as its run left it (a branch marked not taken there passed over).
    /// With each, the calls through which a List in a function's body is shown, which say it.
    /// </summary>
    public static IReadOnlyDictionary<NodeId, IReadOnlyList<NodeId>> Shown(Graph graph, Registry registry, Func<NodeId, Value?> result, bool unsure = true)
    {
        var lists = new Dictionary<NodeId, IReadOnlyList<NodeId>>();
        var seen = new HashSet<NodeId>();
        var functions = new HashSet<string>();
        void Walk(Node? node, IReadOnlyList<NodeId> calls, bool run)
        {
            if (node is null || !seen.Add(node.Id))
            {
                return;
            }

            Value? Of(NodeId id) => run ? result(id) : null;
            if (node.Suppressed || Of(node.Id) is OffValue)
            {
                // Off: what it hands on is shown, as its base.
                if (HandingOn.BaseOf(graph, registry, node) is (_, NodeReference r) && graph.Find(r.Node) is { } b)
                {
                    Walk(b.Node, calls, run);
                }

                return;
            }

            if (node.Operation == Flow.List)
            {
                lists[node.Id] = calls;
                foreach (var item in node.Block("items")?.Nodes ?? [])
                {
                    Walk(item, calls, run);
                }
            }
            else if (node.Operation == Flow.Group)
            {
                Walk(run ? Flow.ShapeOf(node, registry.Find, id => graph.Find(id)?.Node is { } n && HandingOn.HandsNothingOn(registry.Find, n, Of(id)))
                         : Gives.ShapeOf(node, registry), calls, run);
            }
            else if (node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal))
            {
                if (graph.Function(node.Operation) is { } f && functions.Add(f.Id))
                {
                    // Its body's nodes give no kept results of their own but for what a run marks not taken in it: walked as
                    // the run left them, so an if's branch not taken there isn't taken for shown.
                    Walk(Gives.Result(graph, registry, f.Body), [.. calls, node.Id], run);
                }
            }
            else if (registry.Find(node.Operation) is { } op && Flow.HasBlocks(op) && op.Id != Flow.Sketch)
            {
                foreach (var block in node.Blocks.Where(b => b.Name != "condition"))
                {
                    // Worked out, only the block taken: one not taken gives its nodes "not taken".
                    if (Gives.Result(graph, registry, block.Nodes) is { } last && !(run && Of(last.Id) is ErrorValue { Code: "swarf.not-taken" }))
                    {
                        Walk(last, calls, run);
                    }
                }
            }
        }

        Walk(Of(graph, registry, graph.Nodes, result, unsure), [], run: true);
        return lists;
    }
}
