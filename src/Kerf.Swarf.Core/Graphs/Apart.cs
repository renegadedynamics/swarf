using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Graphs;

/// <summary>
/// A selection whose shape may not be made from another's (<see cref="Parameter.Apart"/>: Place against's Against, apart
/// from its Face), checked against the graph, which alone knows what a shape was made from: by the evaluator before the
/// node runs, and by the C# export before it writes the node, so the two refuse it in the same words.
/// </summary>
public static class Apart
{
    /// <summary>The refusal of a node whose selections break <see cref="Parameter.Apart"/>, or null: the node the one is
    /// of is walked back through everything it uses, and through the blocks of what holds others (a list, a group).</summary>
    public static ErrorValue? Refusal(Graph graph, Operation operation, IReadOnlyDictionary<string, Argument> arguments)
    {
        foreach (var p in operation.Parameters)
        {
            if (p.Apart is not { } other || arguments.GetValueOrDefault(p.Name) is not Selector { Of: NodeReference target } ||
                arguments.GetValueOrDefault(other) is not Selector { Of: NodeReference placed } || target.Node == placed.Node)
            {
                continue;
            }

            var seen = new HashSet<NodeId>();
            var next = new Stack<NodeId>([target.Node]);
            NodeId? through = null;
            while (next.TryPop(out var id))
            {
                if (!seen.Add(id) || graph.Find(id)?.Node is not { } node)
                {
                    continue;
                }

                if (id == placed.Node)
                {
                    var (them, it) = (Named(target.Node), Named(placed.Node));
                    var via = through is { } t && t != target.Node ? $", through {Named(t)}" : "";
                    return new ErrorValue(BuiltIn.PlaceCycle,
                        $"{operation.Parameter(other)?.DisplayName ?? other} is of {it}, and {p.DisplayName} of {them}, " +
                        $"which is made from {it}{via}: each would be placed against the other.")
                    {
                        Input = p.Name,
                        Try = $"Place {it} against a part that isn't made from it: pick the face it goes against on the part as it was before {it} was used.",
                    };
                }

                if (node.Operation == operation.Id && through is null)
                {
                    through = id;
                }

                foreach (var used in Uses(node.Arguments.Values))
                {
                    next.Push(used);
                }

                foreach (var inner in node.Blocks.SelectMany(b => b.Nodes))
                {
                    next.Push(inner.Id);
                }
            }
        }

        return null;

        string Named(NodeId id) => graph.Find(id)?.Node.Name ?? Label(graph, id);
    }

    /// <summary>An unnamed node as the graph's rows call it everywhere ("node 5", "node 2, items 3"): by its place.</summary>
    public static string Label(Graph graph, NodeId id)
    {
        if (graph.Find(id) is not { } place)
        {
            return "a deleted node";
        }

        if (place.Owners.Count == 0)
        {
            return $"node {place.Index + 1}";
        }

        var parts = new List<string> { $"node {graph.Find(place.Owners[0].Owner.Id)!.Index + 1}" };
        for (var o = 0; o < place.Owners.Count; o++)
        {
            var (owner, block) = place.Owners[o];
            var nodes = owner.Block(block)!.Nodes;
            var next = o + 1 < place.Owners.Count ? place.Owners[o + 1].Owner.Id : id;
            parts.Add($"{block} {Enumerable.Range(0, nodes.Count).First(i => nodes[i].Id == next) + 1}");
        }

        return string.Join(", ", parts);
    }

    /// <summary>The nodes some arguments refer to by id: directly, through a path, a call, a selector or a list.</summary>
    public static IEnumerable<NodeId> Uses(IEnumerable<Argument> given) => given.SelectMany(argument => argument switch
    {
        NodeReference r => [r.Node],
        PathReference p => Uses([p.Root]),
        Call c => Uses(c.Arguments.Values),
        Selector s => Uses(s.Arguments),
        ArgumentList l => Uses(l.Items),
        _ => [],
    });
}
