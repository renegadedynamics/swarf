using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Graphs;

/// <summary>
/// The kind of value a node gives, as far as the graph says without running it (D1): what the chain's rules, the model's
/// end and the warning of a part twice in a List (<see cref="PartAgain"/>) all read, so they can't disagree.
/// </summary>
public static class Gives
{
    /// <summary>
    /// The kind of value a node gives: its operation's; a group's, its shape's (<see cref="Flow.ShapeOf"/>: a group counts
    /// as its shape); an if's or a loop's, its block's last node's, or what it is given; a call's, its function's last
    /// node's. <see cref="ValueKind.Any"/> where it can't be told.
    /// </summary>
    public static ValueKind Of(Graph graph, Registry registry, Node node, int depth = 0)
    {
        if (depth > 16)
        {
            return ValueKind.Any;
        }

        if (node.Operation == Flow.Group)
        {
            return Flow.ShapeOf(node, registry.Find) is { } made ? Of(graph, registry, made, depth + 1) : ValueKind.Group;
        }

        if (Flow.TakesFrom(node.Operation))
        {
            foreach (var block in node.Blocks.Where(b => b.Name != "condition" && b.Nodes.Count > 0))
            {
                if (Of(graph, registry, block.Nodes[^1], depth + 1) is var last and not ValueKind.Any)
                {
                    return last;
                }
            }

            return WorksOn(graph, registry, node, depth + 1);
        }

        if (node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal))
        {
            return graph.Function(node.Operation) is { Body.Count: > 0 } f ? Of(graph, registry, f.Body[^1], depth + 1) : ValueKind.Any;
        }

        // What the operation says it makes, following the input its result's kind follows (Operation.OutputFollows).
        return registry.Find(node.Operation)?.Gives(node.Arguments, argument => Of(graph, registry, node.Id, argument, depth + 1)) ?? ValueKind.Any;
    }

    /// <summary>The kind of what an if, a switch or a loop works on: what its From gives, where that can be told.</summary>
    public static ValueKind WorksOn(Graph graph, Registry registry, Node owner, int depth = 0) =>
        owner.Arguments.GetValueOrDefault(Flow.From) is { } from ? Of(graph, registry, owner.Id, from, depth + 1) : ValueKind.Any;

    /// <summary>The kind of value a reference gives, written at a node: a node's, an input's, or what a path reaches.</summary>
    public static ValueKind Of(Graph graph, Registry registry, NodeId at, Argument reference, int depth = 0)
    {
        switch (reference)
        {
            case Input input:
                return graph.Find(at)?.Function?.Inputs.FirstOrDefault(i => i.Name == input.Name)?.Kind ?? ValueKind.Any;
            case NodeReference r when graph.Find(r.Node) is { } place:
                // From inside its blocks, an if or a loop means what it works on.
                return Flow.TakesFrom(place.Node.Operation) && graph.Find(at) is { } here && here.Owners.Any(o => o.Owner.Id == r.Node)
                    ? WorksOn(graph, registry, place.Node, depth + 1)
                    : Of(graph, registry, place.Node, depth + 1);
            case PathReference path when HandingOn.Resolve(graph, path) is { Left.Count: 0 } reached && graph.Find(reached.Target) is { } target:
                return Of(graph, registry, target.Node, depth + 1);
            default:
                return ValueKind.Any;
        }
    }
}
