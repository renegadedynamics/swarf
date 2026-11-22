using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

/// <summary>
/// The assistant's marks (C21): nodes an assistant adds or changes are marked until the maker touches them. A node is
/// touched when what it says changes (its name, operation, arguments or parameter flag); a change inside its blocks
/// touches the nodes changed there, not it. Moving a node or selecting it doesn't touch it.
/// </summary>
public static class Marks
{
    /// <summary>The nodes, anywhere in the graph or its functions, that are new or say something different.</summary>
    public static IReadOnlySet<NodeId> Changed(Graph before, Graph after)
    {
        var old = All(before).ToDictionary(r => r.Id);
        var changed = new HashSet<NodeId>();
        foreach (var node in All(after))
        {
            if (!old.TryGetValue(node.Id, out var was) || !SaysTheSame(was, node, before, after))
            {
                changed.Add(node.Id);
            }
        }

        return changed;
    }

    /// <summary>The graph with the given nodes marked as the assistant's, or not.</summary>
    public static Graph Set(Graph graph, IEnumerable<NodeId> nodes, bool byAssistant)
    {
        foreach (var id in nodes)
        {
            if (graph.Find(id) is { } place && place.Node.ByAssistant != byAssistant)
            {
                graph = graph.Replace(place.Node with { ByAssistant = byAssistant });
            }
        }

        return graph;
    }

    /// <summary>A maker's edit: the nodes it changed lose their marks.</summary>
    public static Graph Touched(Graph before, Graph after) => Set(after, Changed(before, after), byAssistant: false);

    /// <summary>An assistant's edit: the nodes it changed are marked.</summary>
    public static Graph ByAssistant(Graph before, Graph after) => Set(after, Changed(before, after), byAssistant: true);

    /// <summary>Every marked node, in the graph and its functions.</summary>
    public static IReadOnlyList<NodeId> Marked(Graph graph) => [.. All(graph).Where(r => r.ByAssistant).Select(r => r.Id)];

    private static IEnumerable<Node> All(Graph graph) => graph.AllNodes().Concat(graph.Functions.SelectMany(f => new Graph(f.Body).AllNodes()));

    // What a node says, leaving out its blocks' nodes (each is compared for itself) and the mark itself. Field by field,
    // since the collections' own equality isn't relied on: an unchanged argument is the same object, a changed one a new
    // one that compares as a record. A path that only follows a rename elsewhere (feature.drilled written again as
    // feature.bored) says the same: the rename is of the node renamed, not of every node that reaches it by name.
    private static bool SaysTheSame(Node a, Node b, Graph before, Graph after) =>
        a.Name == b.Name && a.Operation == b.Operation && a.Version == b.Version && a.IsParameter == b.IsParameter && a.Suppressed == b.Suppressed &&
        a.Blocks.Select(x => x.Name).SequenceEqual(b.Blocks.Select(x => x.Name)) &&
        a.Arguments.Count == b.Arguments.Count &&
        a.Arguments.All(kv => b.Arguments.TryGetValue(kv.Key, out var other) &&
                              (Equals(kv.Value, other) || Equals(References.NamedAsNow(before, after, kv.Value), other)));
}
