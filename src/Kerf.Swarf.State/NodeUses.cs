using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

/// <summary>
/// What uses what, as the graph shows it (owner, 26 December 2026): down to the node inside a group, a list or a sketch that
/// a path reaches, where <see cref="Dependencies"/>, which moves and deletes go by, stops at the group the path starts from.
/// <c>inputs.width</c> uses <c>width</c>, and not <c>inputs</c>, which it only goes through; and both are used by it, so a
/// group shows everything that uses it or a node in it.
/// </summary>
public sealed class NodeUses
{
    private static readonly IReadOnlySet<NodeId> None = new HashSet<NodeId>();
    private readonly Dictionary<NodeId, HashSet<NodeId>> _uses = [];
    private readonly Dictionary<NodeId, HashSet<NodeId>> _usedBy = [];

    public NodeUses(Graph graph)
    {
        foreach (var node in Tree.AllNodes(graph))
        {
            var uses = _uses[node.Id] = [];
            foreach (var argument in node.Arguments.Values)
            {
                Collect(graph, node.Id, argument, uses);
            }

            // Its result comes from each block's last node (C8), as Dependencies has it.
            foreach (var block in node.Blocks.Where(b => b.Nodes.Count > 0))
            {
                Use(graph, node.Id, block.Nodes[^1].Id, uses);
            }
        }
    }

    /// <summary>The nodes a node uses, each as far in as it reaches.</summary>
    public IReadOnlySet<NodeId> Uses(NodeId id) => _uses.GetValueOrDefault(id) ?? None;

    /// <summary>The nodes that use a node, or a node inside it by a path through it.</summary>
    public IReadOnlySet<NodeId> UsedBy(NodeId id) => _usedBy.GetValueOrDefault(id) ?? None;

    private void Collect(Graph graph, NodeId user, Argument argument, HashSet<NodeId> uses)
    {
        switch (argument)
        {
            case NodeReference r:
                Use(graph, user, r.Node, uses);
                break;
            case LoopVariable v:
                Use(graph, user, v.Loop, uses);
                break;
            case PathReference { Root: NodeReference root } path:
            {
                var at = graph.Find(root.Node)?.Node;
                foreach (var next in References.Reached(graph, path))
                {
                    // Gone through on the way to a node of its own, which is shown inside it; a node that leads to one
                    // elsewhere (a part, to the assembly it places) is used itself.
                    if (at is not null)
                    {
                        Use(graph, user, at.Id, at.Blocks.Any(b => b.Nodes.Any(n => n.Id == next.Id)) ? null : uses);
                    }

                    at = next;
                }

                if (at is not null)
                {
                    Use(graph, user, at.Id, uses);
                }

                break;
            }

            case PathReference path:
                Collect(graph, user, path.Root, uses);
                break;
            default:
                foreach (var inner in Nested.In(argument))
                {
                    Collect(graph, user, inner, uses);
                }

                break;
        }
    }

    // uses: null where the node is only gone through.
    private void Use(Graph graph, NodeId user, NodeId used, HashSet<NodeId>? uses)
    {
        if (graph.Find(used) is null)
        {
            return; // a reference to a node deleted
        }

        uses?.Add(used);
        if (!_usedBy.TryGetValue(used, out var by))
        {
            _usedBy[used] = by = [];
        }

        by.Add(user);
    }
}
