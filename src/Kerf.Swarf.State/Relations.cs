using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

/// <summary>How a node is related to one being dragged (release-0.2.0.md, pushing; owner, 18 November 2026).</summary>
public enum Relation
{
    /// <summary>Joined to it, next to it: one works on the other as the node before it (<see cref="Tree.Joined"/>).</summary>
    JoinedDirect,

    /// <summary>Joined to it, further along the run.</summary>
    JoinedIndirect,

    /// <summary>What it uses by name.</summary>
    UsesDirect,

    /// <summary>What it uses, through other nodes.</summary>
    UsesIndirect,

    /// <summary>What uses it by name.</summary>
    UsedByDirect,

    /// <summary>What uses it, through other nodes.</summary>
    UsedByIndirect,
}

/// <summary>
/// The nodes related to one being dragged, for highlighting while it's pushed through the graph. Being joined in its run
/// (each node working on the one before) is shown first, as the list's rail shows it, and direct wins over indirect. A
/// run is a picture, not something that moves together (F4 of docs/format-4.md): what the node uses and what uses it are
/// counted for the node alone, as a plain move carries by them.
/// </summary>
public static class Relations
{
    public static IReadOnlyDictionary<NodeId, Relation> Of(Graph graph, NodeId id)
    {
        var result = new Dictionary<NodeId, Relation>();
        if (graph.Find(id) is not { } place)
        {
            return result;
        }

        // The run it is joined in, either side.
        var nodes = place.Nodes;
        var run = new HashSet<NodeId> { id };
        for (var j = place.Index; j > 0 && Moves.Joined(graph, nodes, j); j--)
        {
            result[nodes[j - 1].Id] = j == place.Index ? Relation.JoinedDirect : Relation.JoinedIndirect;
            run.Add(nodes[j - 1].Id);
        }

        for (var j = place.Index + 1; j < nodes.Count && Moves.Joined(graph, nodes, j); j++)
        {
            result[nodes[j].Id] = j == place.Index + 1 ? Relation.JoinedDirect : Relation.JoinedIndirect;
            run.Add(nodes[j].Id);
        }

        // What each node names (references followed through groups and lists), both ways.
        var names = new Dictionary<NodeId, HashSet<NodeId>>();
        var namedBy = new Dictionary<NodeId, HashSet<NodeId>>();
        foreach (var node in Tree.AllNodes(graph))
        {
            var set = new HashSet<NodeId>();
            foreach (var a in Flatten(node.Arguments.Values))
            {
                if (References.Resolve(graph, a) is { } r)
                {
                    set.Add(r.Target);
                }
            }

            names[node.Id] = set;
            foreach (var t in set)
            {
                (namedBy.TryGetValue(t, out var by) ? by : namedBy[t] = []).Add(node.Id);
            }
        }

        var dependencies = new Dependencies(graph);
        Spread(names.GetValueOrDefault(id) ?? [], n => [.. dependencies.Uses(n), .. names.GetValueOrDefault(n) ?? []],
            Relation.UsesDirect, Relation.UsesIndirect);
        Spread(namedBy.GetValueOrDefault(id) ?? [], n => [.. dependencies.UsedBy(n), .. namedBy.GetValueOrDefault(n) ?? []],
            Relation.UsedByDirect, Relation.UsedByIndirect);
        return result;

        void Spread(IEnumerable<NodeId> direct, Func<NodeId, IEnumerable<NodeId>> next, Relation near, Relation far)
        {
            var todo = new Queue<NodeId>();
            // The run's nodes keep their joined tint, but what goes through them is still followed.
            foreach (var d in direct.Where(d => d != id))
            {
                if (!run.Contains(d) && (result.TryAdd(d, near) || result[d] is Relation.UsesIndirect or Relation.UsedByIndirect))
                {
                    result[d] = near;
                }

                todo.Enqueue(d);
            }

            var seen = new HashSet<NodeId>(todo);
            while (todo.TryDequeue(out var n))
            {
                foreach (var m in next(n))
                {
                    if (m != id && seen.Add(m))
                    {
                        if (!run.Contains(m))
                        {
                            result.TryAdd(m, far);
                        }

                        todo.Enqueue(m);
                    }
                }
            }
        }
    }

    private static IEnumerable<Argument> Flatten(IEnumerable<Argument> arguments)
    {
        foreach (var a in arguments)
        {
            yield return a;
            if (a is Call c)
            {
                foreach (var inner in Flatten(c.Arguments.Values))
                {
                    yield return inner;
                }
            }
        }
    }
}
