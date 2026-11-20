using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// References kept working as nodes move (release-0.2.0.md, owner, 17 November 2026). A reference is stored by id, but
/// what it may say depends on where it's written from (C7: nothing outside sees in except by a path). So after a move,
/// every reference is resolved to the node it really reaches, through groups' named nodes and lists' items, and written
/// again from where it now is: plainly, or as a path such as <c>base.body</c> or <c>parts[2]</c>.
/// </summary>
public static class References
{
    /// <summary>What a reference reaches: a node (through groups' named nodes and lists' items) and any steps left over
    /// (into a value no node stands behind). Null for an argument that isn't a reference.</summary>
    public static (NodeId Target, IReadOnlyList<PathStep> Left)? Resolve(Graph graph, Argument argument)
    {
        (NodeId Root, IReadOnlyList<PathStep> Steps)? start = argument switch
        {
            NodeReference r => (r.Node, []),
            PathReference { Root: NodeReference r } p => (r.Node, [.. p.Steps]),
            _ => null,
        };
        if (start is not { } s)
        {
            return null;
        }

        var current = s.Root;
        var k = 0;
        for (; k < s.Steps.Count; k++)
        {
            if (graph.Find(current)?.Node is not { } node)
            {
                break;
            }

            Node? next = (node.Operation, s.Steps[k]) switch
            {
                (Flow.Group, NameStep p) => node.Block("nodes")?.Nodes.FirstOrDefault(n => n.Name == p.Name),
                (Flow.List, IndexStep i) when node.Block("items")?.Nodes is { } items && i.Position >= 0 && i.Position < items.Count => items[i.Position],
                _ => null,
            };
            if (next is null)
            {
                break;
            }

            current = next.Id;
        }

        return (current, [.. s.Steps.Skip(k)]);
    }

    /// <summary>
    /// How a node writes a reference to a target from where it is: plainly if it can see the target, else as a path
    /// from the nearest group or list holding it that it can see. Null if there's no way: the target is inside an if, a
    /// switch, a loop or a sketch it isn't in, or a group's unnamed node, or the node's own owner.
    /// </summary>
    public static Argument? Express(Graph graph, NodeId from, NodeId target, IReadOnlyList<PathStep> rest)
    {
        var visible = Tree.Visible(graph, from).Where(v => !v.Owner).Select(v => v.Node.Id).ToHashSet();
        var steps = new List<PathStep>();
        var current = target;
        while (true)
        {
            if (visible.Contains(current))
            {
                PathStep[] all = [.. steps, .. rest];
                return all.Length == 0 ? new NodeReference(current) : new PathReference(new NodeReference(current), SchematiqList.Create(all));
            }

            if (graph.Find(current) is not { Owners.Count: > 0 } place)
            {
                return null;
            }

            var owner = place.Owners[^1].Owner;
            PathStep? step = owner.Operation switch
            {
                Flow.Group => place.Node.Name is { } name ? new NameStep(name) : null,
                Flow.List => new IndexStep(place.Index),
                _ => null,
            };
            if (step is null)
            {
                return null;
            }

            steps.Insert(0, step);

            current = owner.Id;
        }
    }

    /// <summary>Whether one node holds another in its blocks, at any depth.</summary>
    public static bool Holds(Graph graph, NodeId owner, NodeId node) =>
        graph.Find(node) is { } place && place.Owners.Any(o => o.Owner.Id == owner);

    /// <summary>
    /// A moved graph with every reference written again to reach what it reached before the move. A reference from a
    /// node to one of its own owners (a block's running result, C8) is left as it is. Returns the nodes whose reference
    /// couldn't be kept, with what they reached.
    /// </summary>
    public static (Graph Graph, IReadOnlyList<(NodeId Node, NodeId Target)> Lost) Rewrite(Graph before, Graph after)
    {
        var lost = new List<(NodeId, NodeId)>();
        var graph = after;
        foreach (var node in Tree.AllNodes(after))
        {
            var changed = false;
            var arguments = node.Arguments;
            foreach (var (name, argument) in node.Arguments)
            {
                var again = Again(argument, node.Id);
                if (!ReferenceEquals(again, argument) && again != argument)
                {
                    arguments = arguments.SetItem(name, again);
                    changed = true;
                }
            }

            if (changed)
            {
                graph = graph.Replace(node with { Arguments = arguments });
            }
        }

        return (graph, lost);

        Argument Again(Argument argument, NodeId from)
        {
            switch (argument)
            {
                case NodeReference or PathReference when Resolve(before, argument) is { } reached:
                    if (Holds(before, reached.Target, from))
                    {
                        return argument; // its own owner: the running result, which moving doesn't rewrite
                    }

                    if (Express(after, from, reached.Target, reached.Left) is { } written)
                    {
                        return written;
                    }

                    lost.Add((from, reached.Target));
                    return argument;
                case Call call:
                    var arguments = call.Arguments;
                    foreach (var (name, inner) in call.Arguments)
                    {
                        var again = Again(inner, from);
                        if (again != inner)
                        {
                            arguments = arguments.SetItem(name, again);
                        }
                    }

                    return arguments == call.Arguments ? call : call with { Arguments = arguments };
                default:
                    return argument;
            }
        }
    }

    /// <summary>
    /// What each node really uses, references resolved through paths: the nodes it reaches (with any steps left
    /// over), what its own owners work on (a loop's running result), its loops' variables, and, for a node with blocks, what makes
    /// its result: a list's items in order, or another's last node of each block. A group's value is its named nodes,
    /// reached by name, and a sketch is solved as one, so what's in them isn't counted. Two graphs with the same uses for every node work the same.
    /// </summary>
    public static IReadOnlyDictionary<NodeId, IReadOnlySet<string>> Uses(Graph graph)
    {
        var uses = new Dictionary<NodeId, IReadOnlySet<string>>();
        Walk(graph.Nodes);
        foreach (var f in graph.Functions)
        {
            Walk(f.Body);
        }

        return uses;

        void Walk(IReadOnlyList<Node> nodes)
        {
            foreach (var node in nodes)
            {
                var set = new HashSet<string>(StringComparer.Ordinal);
                Collect(node.Arguments.Values, node.Id, set);
                foreach (var block in node.Blocks)
                {
                    if (node.Operation == Flow.List)
                    {
                        // A list's value is its items in order.
                        set.Add("items:" + string.Join(",", block.Nodes.Select(n => n.Id.Value)));
                    }
                    // A group's value is its named nodes, and a sketch is solved as one, whatever its order: neither
                    // gives its last node.
                    else if (node.Operation is not (Flow.Group or Flow.Sketch) && block.Nodes.Count > 0)
                    {
                        set.Add("last:" + block.Name + ":" + block.Nodes[^1].Id.Value);
                    }

                    Walk(block.Nodes);
                }

                uses[node.Id] = set;
            }
        }

        void Collect(IEnumerable<Argument> arguments, NodeId from, HashSet<string> into)
        {
            foreach (var a in arguments)
            {
                switch (a)
                {
                    case NodeReference or PathReference when Resolve(graph, a) is { } reached:
                        var rest = string.Concat(reached.Left.Select(r => r.ToString()));
                        into.Add((Holds(graph, reached.Target, from) ? "owner:" : "node:") + reached.Target.Value + rest);
                        break;
                    case LoopVariable v:
                        into.Add("loop:" + v.Loop.Value);
                        break;
                    case Call c:
                        Collect(c.Arguments.Values, from, into);
                        break;
                }
            }
        }
    }

    /// <summary>The nodes whose uses differ between two graphs (nodes in both).</summary>
    public static IReadOnlyList<NodeId> Changed(Graph from, Graph to)
    {
        var before = Uses(from);
        var after = Uses(to);
        return [.. before.Where(b => after.TryGetValue(b.Key, out var a) && !a.SetEquals(b.Value)).Select(b => b.Key)];
    }

    /// <summary>The nodes whose inputs differ between two graphs (nodes in both), leaving aside what makes a node's
    /// result from its blocks: a plain move may change that, and asks first, but never an input (F4 of
    /// docs/format-4.md).</summary>
    public static IReadOnlyList<NodeId> InputsChanged(Graph from, Graph to)
    {
        static HashSet<string> Inputs(IReadOnlySet<string> uses) =>
            [.. uses.Where(u => !u.StartsWith("last:", StringComparison.Ordinal) && !u.StartsWith("items:", StringComparison.Ordinal))];
        var before = Uses(from);
        var after = Uses(to);
        return [.. before.Where(b => after.TryGetValue(b.Key, out var a) && !Inputs(a).SetEquals(Inputs(b.Value))).Select(b => b.Key)];
    }
}
