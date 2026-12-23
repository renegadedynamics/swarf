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
            return ShapeOf(node, registry) is { } made ? Of(graph, registry, made, depth + 1) : ValueKind.Group;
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

    /// <summary>A group's shape (<see cref="Flow.ShapeOf(Node, Func{string, Operation?}, Func{NodeId, bool})"/>), passing over its
    /// nodes that are suppressed, as a delete would take them away.</summary>
    public static Node? ShapeOf(Node group, Registry registry)
    {
        var suppressed = group.Block("nodes")?.Nodes.Where(n => n.Suppressed).Select(n => n.Id).ToHashSet() ?? [];
        return Flow.ShapeOf(group, registry.Find, suppressed.Contains);
    }

    /// <summary>
    /// A block's result, as far as the graph says without running it: its last node that hands anything on, a suppressed
    /// one standing for its base (what it hands on) and passed over where it has none, as the evaluator's block does.
    /// </summary>
    public static Node? Result(Graph graph, Registry registry, IReadOnlyList<Node> nodes)
    {
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            var node = nodes[i];
            if (HandingOn.HandsNothingOn(registry.Find, node, null))
            {
                continue;
            }

            if (!node.Suppressed)
            {
                return node;
            }

            if (HandingOn.BaseOf(graph, registry, node) is (_, NodeReference r) && graph.Find(r.Node) is { } b)
            {
                return b.Node;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a node gives a part, as far as the graph says without running it: the model's end before a result is in,
    /// for the view (Shown.End, <see cref="ModelEnd"/>) and for the warning of a part twice in a List
    /// (<see cref="PartAgain"/>). A node that gives a part, or an imported mesh (the owner's ruling of 6 December 2026); a List one of whose items does, and so on in; a Group whose
    /// shape does (its suppressed nodes passed over); a call whose body's result does; a Push onto a list that does, or of
    /// an item that does; an if, a switch or a loop every one of whose blocks that gives anything gives one, its From
    /// standing for an empty block (and, for a loop, which may run no passes, for itself). Not a sketch, a number, a plane,
    /// or a List or Group of only such things, or none. What can't be told is <paramref name="unsure"/>: a part for the
    /// view, so an earlier part is never shown in the place of one being worked out; not one for the warning, which then
    /// stays on the List, so a mistake is a loud false alarm, never silence.
    /// </summary>
    public static bool Part(Graph graph, Registry registry, Node node, bool unsure, int depth = 0)
    {
        if (depth > 16)
        {
            return unsure;
        }

        switch (node.Operation)
        {
            case Flow.List:
                return (node.Block("items")?.Nodes ?? []).Any(n => !n.Suppressed && !HandingOn.HandsNothingOn(registry.Find, n, null) && Part(graph, registry, n, unsure, depth + 1));
            case Flow.Assembly:
                return (node.Block("nodes")?.Nodes ?? []).Any(n => !n.Suppressed && n.Operation == Flow.Part);
            case Flow.Group:
                return ShapeOf(node, registry) is { } shape && Part(graph, registry, shape, unsure, depth + 1);
            case "list.push":
                return node.Arguments.Values.Any(a => Referenced(graph, registry, node.Id, a, unsure, depth + 1));
            case var call when call.StartsWith(Function.Prefix, StringComparison.Ordinal):
                return graph.Function(call) is not { } f ? unsure : Result(graph, registry, f.Body) is { } last && Part(graph, registry, last, unsure, depth + 1);
            case var op when Flow.TakesFrom(op):
            {
                var from = node.Arguments.GetValueOrDefault(Flow.From);
                var gives = new List<bool>();
                foreach (var block in node.Blocks.Where(b => b.Name != "condition"))
                {
                    if (Result(graph, registry, block.Nodes) is { } given)
                    {
                        gives.Add(Part(graph, registry, given, unsure, depth + 1));
                    }
                    else if (from is not null)
                    {
                        gives.Add(Referenced(graph, registry, node.Id, from, unsure, depth + 1));
                    }
                }

                // A loop may run no passes, and then gives its From.
                if (op is not (Flow.If or Flow.Switch) && from is not null)
                {
                    gives.Add(Referenced(graph, registry, node.Id, from, unsure, depth + 1));
                }

                return gives.Count > 0 && gives.All(g => g);
            }
        }

        return Of(graph, registry, node, depth + 1) switch
        {
            // An imported mesh is a part of the model, as the view shows it (the owner's ruling of 6 December 2026).
            ValueKind.Part or ValueKind.Mesh => true,
            ValueKind.Any => unsure,
            _ => false,
        };
    }

    // Whether what a reference reaches gives a part, as above; a value written in place (a number) gives none.
    private static bool Referenced(Graph graph, Registry registry, NodeId at, Argument reference, bool unsure, int depth) => reference switch
    {
        NodeReference r when graph.Find(r.Node) is { } place => Part(graph, registry, place.Node, unsure, depth),
        PathReference p when HandingOn.Resolve(graph, p) is { Left.Count: 0 } reached && graph.Find(reached.Target) is { } target => Part(graph, registry, target.Node, unsure, depth),
        NodeReference or PathReference or Input => Of(graph, registry, at, reference, depth) switch { ValueKind.Part or ValueKind.Mesh => true, ValueKind.Any => unsure, _ => false },
        _ => false,
    };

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
