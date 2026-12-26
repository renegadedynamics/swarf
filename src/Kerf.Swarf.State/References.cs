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
    public static (NodeId Target, IReadOnlyList<PathStep> Left)? Resolve(Graph graph, Argument argument) => HandingOn.Resolve(graph, argument);

    /// <summary>The node whose shape a path means whole, where one node makes it: what <see cref="Resolve"/> reaches with nothing left, or the part inside the
    /// assembly another part places ("left hinge.pin", C36), which that doesn't go into, as a reference moved with a part is still by that part.</summary>
    public static NodeId? Whole(Graph graph, PathReference path) =>
        Resolve(graph, path) is { Left.Count: 0 } reached ? reached.Target
        : AssemblyShapes.Through(graph, path) is { Count: > 0 } through && through.Count == path.Steps.Count ? through[^1].Id : null;

    /// <summary>
    /// How a node writes a reference to a target from where it is: plainly if it can see the target, else as a path
    /// from the nearest group or list holding it that it can see. Null if there's no way: the target is inside an if, a
    /// switch, a loop or a sketch it isn't in, or a group's unnamed node, or the node's own owner.
    /// </summary>
    public static Argument? Express(Graph graph, NodeId from, NodeId target, IReadOnlyList<PathStep> rest) =>
        Express(new Tree.Sight(graph), from, target, rest);

    /// <summary><see cref="Express(Graph, NodeId, NodeId, IReadOnlyList{PathStep})"/>, seeing by a <see cref="Tree.Sight"/>
    /// of the graph, shared by every reference written again in it.</summary>
    public static Argument? Express(Tree.Sight sight, NodeId from, NodeId target, IReadOnlyList<PathStep> rest)
    {
        var graph = sight.Graph;
        var steps = new List<PathStep>();
        var current = target;
        while (true)
        {
            if (sight.Sees(from, current, owners: false))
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
                Flow.Group or Flow.Assembly => place.Node.Name is { } name ? new NameStep(name) : null,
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
        var sight = new Tree.Sight(after);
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

                    if (Express(sight, from, reached.Target, reached.Left) is { } written)
                    {
                        return written;
                    }

                    lost.Add((from, reached.Target));
                    return argument;
                // A reference written inside a call, or a selector's shape, is written again as any other is.
                case Call or Selector or ArgumentList:
                    return Nested.With(argument, inner => Again(inner, from));
                default:
                    return argument;
            }
        }
    }

    /// <summary>
    /// A node renamed, and every path that reached it by its name written again with the new one, so that no rename
    /// breaks a model (C7, C11). A reference to a node is by id and doesn't change; but a path steps into a group's or a
    /// sketch's <b>value</b>, whose parts are its named nodes (<c>feature.drilled</c>, <c>outline.width</c>), and a value
    /// is known by its names wherever it goes (through an if, a function's input, a list), so a path names what it
    /// steps to, and the rename rewrites it. Walked as the graph was before the rename, every argument at any depth
    /// (a selector's shape, a made-by step's maker, an expression's operands), in the graph and in functions' bodies.
    /// </summary>
    /// <param name="graph">The graph before the rename.</param>
    /// <param name="id">The node renamed.</param>
    /// <param name="name">Its new name, or null to take its name away.</param>
    /// <returns>The renamed graph; the inputs rewritten; and those that may name the node through something Swarf
    /// can't follow to it (a function's input, or what an if, a switch, a loop or a call gives), which are left as
    /// they are and must be said.</returns>
    public static (Graph Graph, IReadOnlyList<InputChange> Rewritten, IReadOnlyList<InputChange> Unfollowed) Renaming(Graph graph, NodeId id, string? name)
    {
        var old = graph[id].Name;
        var renamed = graph.Replace(graph[id].WithName(name));
        // Only a node whose name lives in a group or a sketch is ever a path's step; one whose name lives in the graph,
        // or around an if, is reached by id alone. A name taken away rewrites nothing (a path that reached it by name
        // refuses that first, Commands.CheckName), but what may have named it unseen is still said.
        if (old is null || old == name || graph.NameScope(id) is null)
        {
            return (renamed, [], []);
        }

        var rewritten = new List<InputChange>();
        var unfollowed = new List<InputChange>();
        foreach (var node in Tree.AllNodes(graph))
        {
            var function = graph.Find(node.Id)?.Function;
            var arguments = renamed[node.Id].Arguments;
            foreach (var (parameter, argument) in node.Arguments)
            {
                var lost = false;
                var again = Again(argument);
                if (!ReferenceEquals(again, argument))
                {
                    arguments = arguments.SetItem(parameter, again);
                    rewritten.Add(new InputChange(node.Id, parameter, argument, again));
                }

                if (lost)
                {
                    unfollowed.Add(new InputChange(node.Id, parameter, argument, again));
                }

                Argument Again(Argument a)
                {
                    switch (a)
                    {
                        case PathReference p:
                            var (steps, _, unknown) = Follow(graph, p, id, old, name);
                            lost |= unknown || p.Root is Input input && function is not null && p.Steps.Any(s => s is NameStep n && n.Name == old) &&
                                MayReach(graph, function, p, input, id, old);
                            return ReferenceEquals(steps, p.Steps) ? p : p with { Steps = steps };
                        case Call or Selector or ArgumentList:
                            return Nested.With(a, Again);
                        default:
                            return a;
                    }
                }
            }

            if (!ReferenceEquals(arguments, renamed[node.Id].Arguments))
            {
                renamed = renamed.Replace(renamed[node.Id] with { Arguments = arguments });
            }
        }

        return (renamed, rewritten, unfollowed);
    }

    /// <summary>The inputs whose paths reach a node by its name (a node inside a group or a sketch, reached from
    /// outside it): what a rename rewrites, and why a node so reached can't lose its name.</summary>
    public static IReadOnlyList<(NodeId Node, string Parameter, PathReference Path)> ByName(Graph graph, NodeId id)
    {
        var found = new List<(NodeId, string, PathReference)>();
        if (graph.Find(id)?.Node.Name is not { } name || graph.NameScope(id) is null)
        {
            return found;
        }

        foreach (var node in Tree.AllNodes(graph))
        {
            foreach (var (parameter, argument) in node.Arguments)
            {
                foreach (var path in Nested.All([argument]).OfType<PathReference>())
                {
                    if (Follow(graph, path, id, name, null).Reaches)
                    {
                        found.Add((node.Id, parameter, path));
                    }
                }
            }
        }

        return found;
    }

    /// <summary>
    /// A path's steps with each one that reaches the node <paramref name="id"/> (by its name, <paramref name="old"/>)
    /// given its new name, <paramref name="name"/> (none: the steps as they are); and whether any does. And whether, past
    /// where the steps can be followed to nodes, a step still says the old name where the value comes from something
    /// Swarf can't follow before it runs: a function's input (the path is in its body), or what an if, a switch, a loop
    /// or a call gives, which may be the group.
    /// </summary>
    private static (ISchematiqList<PathStep> Steps, bool Reaches, bool Unknown) Follow(Graph graph, PathReference path, NodeId id, string old, string? name)
    {
        var steps = path.Steps;
        var (reached, stop) = Walked(graph, path);
        // Only a step that is a name reaches the node by its name: a list's item reached by its number (kit.pins[1]) is
        // the same item whatever it is called, and its step is never touched.
        var at = reached.FindIndex(n => n.Id == id);
        var byName = at >= 0 && steps[at] is NameStep;
        if (byName && name is not null)
        {
            steps = steps.SetItem(at, new NameStep(name));
        }

        var k = reached.Count;
        var opaque = stop is not null && k < path.Steps.Count &&
                     (Flow.TakesFrom(stop.Operation) || stop.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal));
        return (steps, byName, opaque && path.Steps.Skip(k).Any(s => s is NameStep n && n.Name == old));
    }

    /// <summary>
    /// Whether a path in a function's body that starts from one of its inputs may reach the node <paramref name="id"/> by
    /// its old name: some call of the function gives that input something that, followed by the path's steps, reaches
    /// the node by name; or some call gives what can't be followed before the model runs (another function's input, what
    /// an if or a call gives). Where every call's input can be followed and none reaches it, the path can't mean it.
    /// </summary>
    private static bool MayReach(Graph graph, Function function, PathReference path, Input input, NodeId id, string old)
    {
        foreach (var call in graph.EveryNode().Where(n => n.Operation == function.Id))
        {
            if (call.Arguments.GetValueOrDefault(input.Name) is not { } given)
            {
                continue; // nothing given: its default, a value no path into reaches a node
            }

            var start = given switch
            {
                NodeReference r => new PathReference(r, path.Steps),
                PathReference p when p.Root is NodeReference => p with { Steps = SchematiqList.Create([.. p.Steps, .. path.Steps]) },
                _ => null,
            };
            if (start is null)
            {
                return true;
            }

            var (_, reaches, unknown) = Follow(graph, start, id, old, null);
            // A given value the walk can't follow into before it reaches the steps the body adds: unknown too.
            var (reached, _) = Walked(graph, start);
            if (reaches || unknown || reached.Count < start.Steps.Count - path.Steps.Count)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The nodes a path's steps reach past its root, in order, as far as they can be followed.</summary>
    internal static IReadOnlyList<Node> Reached(Graph graph, PathReference path) => Walked(graph, path).Reached;

    /// <summary>
    /// The nodes a path's steps reach, one for each step from the first that can be followed to a node: into a group by
    /// its named nodes, into a sketch by its named geometry and dimensions, into a list by its items. And the node the
    /// walk stopped at (the root where no step could be followed; null where the root is no node).
    /// </summary>
    private static (List<Node> Reached, Node? Stop) Walked(Graph graph, PathReference path)
    {
        var reached = new List<Node>();
        var current = path.Root is NodeReference r ? graph.Find(r.Node)?.Node : null;
        for (var k = 0; k < path.Steps.Count && current is not null; k++)
        {
            // Through a part into the assembly it places, by that one's names (C36).
            current = AssemblyShapes.Inner(graph, current) ?? current;
            Node? next = (current.Operation, path.Steps[k]) switch
            {
                // A group's value is its named nodes, and a sketch's parts its named geometry and dimensions.
                (Flow.Assembly, NameStep p) => AssemblyShapes.Step(current, p.Name).Node,
                (Flow.Group or Flow.Sketch, NameStep p) => current.Block(Core.Sketching.SketchNodes.Nodes)?.Nodes.FirstOrDefault(n => n.Name == p.Name),
                (Flow.List, IndexStep i) when current.Block("items")?.Nodes is { } items && i.Position >= 0 && i.Position < items.Count => items[i.Position],
                // A pattern's copy by its number is the pattern still (C20); a name after it, or after an offset, is what it
                // copies by that name, so a rename of what it copies rewrites the step.
                (_, IndexStep) when Core.Sketching.SketchNodes.IsDerived(current) => current,
                (_, NameStep p) when Core.Sketching.SketchNodes.IsDerived(current) => Copied(graph, current, p.Name),
                _ => null,
            };
            if (next is null)
            {
                break;
            }

            reached.Add(next);
            current = next;
        }

        return (reached, current);

        static Node? Copied(Graph graph, Node rule, string name) =>
            (rule.Arguments.GetValueOrDefault("geometry") as ArgumentList)?.Items
                .Select(a => a switch { NodeReference r => r.Node, PathReference { Root: NodeReference r } => r.Node, _ => (NodeId?)null })
                .OfType<NodeId>().Select(id => graph.Find(id)?.Node).OfType<Node>().FirstOrDefault(n => n.Name == name);
    }

    /// <summary>
    /// A path written in one graph, its names brought up to date in another that holds the same nodes (a paste of what
    /// was copied before a rename, F4): each step that reached a node by name in <paramref name="from"/> says the name
    /// that node has in <paramref name="now"/>, so the copy reaches what the original did. The same path where nothing
    /// was renamed, or where the nodes it reached aren't in <paramref name="now"/> (another document's).
    /// </summary>
    public static PathReference NamedAsNow(Graph from, Graph now, PathReference path) => (PathReference)NamedAsNow(from, now, (Argument)path);

    /// <summary>An argument with every path in it, at any depth, its names brought up to date as
    /// <see cref="NamedAsNow(Graph, Graph, PathReference)"/> does: the same object where none changes.</summary>
    public static Argument NamedAsNow(Graph from, Graph now, Argument argument) => argument switch
    {
        PathReference path => PathNamedAsNow(from, now, path),
        Call or Selector or ArgumentList => Nested.With(argument, a => NamedAsNow(from, now, a)),
        _ => argument,
    };

    private static PathReference PathNamedAsNow(Graph from, Graph now, PathReference path)
    {
        var steps = path.Steps;
        var (reached, _) = Walked(from, path);
        for (var k = 0; k < reached.Count; k++)
        {
            if (steps[k] is NameStep step && now.Find(reached[k].Id)?.Node.Name is { } name && name != step.Name)
            {
                steps = steps.SetItem(k, new NameStep(name));
            }
        }

        return ReferenceEquals(steps, path.Steps) ? path : path with { Steps = steps };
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
                    else if (node.Operation is not (Flow.Group or Flow.Sketch or Flow.Assembly) && block.Nodes.Count > 0)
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
                    case Call or Selector or ArgumentList:
                        Collect(Nested.In(a), from, into); // a selector uses the shape it selects of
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
