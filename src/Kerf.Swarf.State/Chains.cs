using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>Where a new node goes: the nodes of its block, the index of the node it is added after there (−1 for the
/// start of the block), the nodes that hold the block, outermost first, and the function whose body it is in, if any.</summary>
public sealed record Spot(ISchematiqList<Node> Nodes, int After, IReadOnlyList<(Node Owner, string Block)> Owners, Function? Function)
{
    /// <summary>The place just after a node: where a node added after it goes.</summary>
    public static Spot AfterNode(NodePlace place) => new(place.Nodes, place.Index, place.Owners, place.Function);

    /// <summary>The place just before a node: what is above it.</summary>
    public static Spot Above(NodePlace place) => new(place.Nodes, place.Index - 1, place.Owners, place.Function);
}

/// <summary>
/// The chain's rules (D1 and D2 of docs/format-4.md), read from the graph and never stored: what a node gives, as far as
/// the graph says without running it; which node a new node's lead is given (rule 1); a Boolean's target (rule 2); the
/// plain reference in a node's base input, and its chain of bases; and a new step taking its base's place for
/// everything below it (rule 3).
/// </summary>
public static class Chains
{
    // ----- What a node gives

    /// <summary>
    /// The kind of value a node gives, as far as the graph says without running it: its operation's; a group's, its
    /// shape's (<see cref="Flow.ShapeOf"/>: a group counts as its shape); an if's or a loop's, its block's last node's,
    /// or what it is given; a call's, its function's last node's. <see cref="ValueKind.Any"/> where it can't be told.
    /// </summary>
    public static ValueKind Gives(Graph graph, Registry registry, Node node, int depth = 0)
    {
        if (depth > 16)
        {
            return ValueKind.Any;
        }

        if (node.Operation == Flow.Group)
        {
            return Flow.ShapeOf(node, registry.Find) is { } made ? Gives(graph, registry, made, depth + 1) : ValueKind.Group;
        }

        if (Flow.TakesFrom(node.Operation))
        {
            foreach (var block in node.Blocks.Where(b => b.Name != "condition" && b.Nodes.Count > 0))
            {
                if (Gives(graph, registry, block.Nodes[^1], depth + 1) is var last and not ValueKind.Any)
                {
                    return last;
                }
            }

            return WorksOn(graph, registry, node, depth + 1);
        }

        if (node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal))
        {
            return graph.Function(node.Operation) is { Body.Count: > 0 } f ? Gives(graph, registry, f.Body[^1], depth + 1) : ValueKind.Any;
        }

        // What the operation says it makes, following the input its result's kind follows (Operation.OutputFollows).
        return registry.Find(node.Operation)?.Gives(node.Arguments, argument => Gives(graph, registry, node.Id, argument, depth + 1)) ?? ValueKind.Any;
    }

    /// <summary>The kind of what an if, a switch or a loop works on: what its From gives, where that can be told.</summary>
    public static ValueKind WorksOn(Graph graph, Registry registry, Node owner, int depth = 0) =>
        owner.Arguments.GetValueOrDefault(Flow.From) is { } from ? Gives(graph, registry, owner.Id, from, depth + 1) : ValueKind.Any;

    /// <summary>The kind of value a reference gives, written at a node: a node's, an input's, or what a path reaches.</summary>
    public static ValueKind Gives(Graph graph, Registry registry, NodeId at, Argument reference, int depth = 0)
    {
        switch (reference)
        {
            case Input input:
                return Tree.FunctionOf(graph, at)?.Inputs.FirstOrDefault(i => i.Name == input.Name)?.Kind ?? ValueKind.Any;
            case NodeReference r when graph.Find(r.Node) is { } place:
                // From inside its blocks, an if or a loop means what it works on.
                return Flow.TakesFrom(place.Node.Operation) && References.Holds(graph, r.Node, at)
                    ? WorksOn(graph, registry, place.Node, depth + 1)
                    : Gives(graph, registry, place.Node, depth + 1);
            case PathReference path when References.Resolve(graph, path) is { Left.Count: 0 } reached && graph.Find(reached.Target) is { } target:
                return Gives(graph, registry, target.Node, depth + 1);
            default:
                return ValueKind.Any;
        }
    }

    // ----- Rule 1: the lead

    /// <summary>Something a new node could be given: the reference to it, the kind it gives, and the node it is (null
    /// for a function's input).</summary>
    public sealed record Candidate(Argument Reference, ValueKind Gives, NodeId? Node);

    /// <summary>
    /// What is above a place, nearest first, as D2's rule 1 walks it: the node there and the nodes above it in its
    /// block; then, from a group, a list or a sketch, whose nodes refer to the nodes outside directly, on outwards above
    /// the owner; from a branch or a loop's body, the owner, meaning what the block works on (D3), and no further; and
    /// from a function's body, the function's first input.
    /// </summary>
    public static IEnumerable<Candidate> Above(Graph graph, Registry registry, Spot spot)
    {
        var (nodes, from, owners) = (spot.Nodes, spot.After, spot.Owners);
        while (true)
        {
            for (var i = Math.Min(from, nodes.Count - 1); i >= 0; i--)
            {
                yield return new Candidate(new NodeReference(nodes[i].Id), Gives(graph, registry, nodes[i]), nodes[i].Id);
            }

            if (owners.Count == 0)
            {
                break;
            }

            var owner = owners[^1].Owner;
            if (Flow.TakesFrom(owner.Operation))
            {
                yield return new Candidate(new NodeReference(owner.Id), WorksOn(graph, registry, owner), owner.Id);
                yield break;
            }

            if (graph.Find(owner.Id) is not { } place)
            {
                yield break;
            }

            (nodes, from, owners) = (place.Nodes, place.Index - 1, place.Owners);
        }

        if (spot.Function is { Inputs.Count: > 0 } function)
        {
            yield return new Candidate(new Input(function.Inputs[0].Name), function.Inputs[0].Kind, null);
        }
    }

    /// <summary>
    /// Whether what a node gives is something an operation's lead takes. Edges and faces are taken from a selection or
    /// selected from a solid or a sketch (a fillet's lead is its edges: D4), but a selector node, which holds its own
    /// selector, selects only of a solid or a sketch: never a name for another node's selection. An operation that
    /// carries the selection's shape on (a fillet, a shell) reshapes a solid, so a sketch above it is stepped over, as
    /// it was when such an operation took the solid itself. What an if or a loop works on is a shape, never a number
    /// that happens to be above it; a kind that can't be told is taken, and says so on the node if it doesn't suit.
    /// </summary>
    public static bool Fits(Operation operation, Parameter lead, ValueKind gives) =>
        lead.Kind is ValueKind.Edges or ValueKind.Faces
            ? gives == lead.Kind && !BuiltIn.IsSelectorNode(operation.Id) || gives is ValueKind.Part or ValueKind.Any ||
              gives == ValueKind.Sketch && operation.Chain.Base != lead.Name
        : lead.Kind == ValueKind.Any ? !Flow.TakesFrom(operation.Id) || gives is ValueKind.Part or ValueKind.Sketch or ValueKind.Curve or ValueKind.List or ValueKind.Any
        : gives == ValueKind.Any || lead.Accepts(gives) || SelectsFaces(lead, gives);

    /// <summary>Whether a lead that takes faces besides its own kind (an Extrude's profile, a sketch or faces: D12) is given
    /// a solid, of which a new node selects faces, as it would for a lead of faces.</summary>
    public static bool SelectsFaces(Parameter lead, ValueKind gives) =>
        gives == ValueKind.Part && lead.Kind != ValueKind.Faces && lead.AlsoAccepts.Contains(ValueKind.Faces);

    /// <summary>
    /// A new node's lead (D2, rule 1): the nearest thing above its place that gives what the lead takes. Numbers and
    /// selector nodes are stepped over, so a Number in a chain doesn't break it. Null if nothing above fits: the lead is
    /// then left missing, and the node says what it needs.
    /// </summary>
    public static Candidate? Lead(Graph graph, Registry registry, Operation operation, Spot spot) =>
        operation.Lead is { } lead ? Above(graph, registry, spot).FirstOrDefault(c => Fits(operation, lead, c.Gives)) : null;

    /// <summary>
    /// Whether what a node gives can be an operation's base where the node is spliced in (rule 1, read for the base):
    /// what the base input takes; or, for a base that is a selection (D4), a solid for the selection to be of. Never
    /// another node's selection: a spliced fillet keeps its own selector, and its shape is the one thing that changes.
    /// </summary>
    public static bool CarriesOn(Operation operation, Parameter @base, ValueKind gives) =>
        Chain.IsSelection(@base.Kind) ? gives is ValueKind.Part or ValueKind.Any : Fits(operation, @base, gives);

    // ----- The base, and the chain of bases

    /// <summary>
    /// The plain reference to a node's base (D1): the node, the block's owner or the function's input whose shape its
    /// result carries on, with the base's parameter. For an operation whose base is a selection (a fillet's edges, a
    /// shell's openings: D4), that is the shape the selection is of: its selector's <c>of</c>, the one reference there
    /// is to it (<see cref="ShapeOf"/>). Null if the node has no base as it is set, or its base isn't a reference to a
    /// whole result.
    /// </summary>
    public static (Parameter Parameter, Argument Reference)? BaseOf(Graph graph, Registry registry, Node node)
    {
        if (Commands.OperationOf(graph, registry, node.Operation) is not { } operation || operation.Base(node.Arguments) is not { } parameter ||
            !node.Arguments.TryGetValue(parameter.Name, out var argument))
        {
            return null;
        }

        var reference = Chain.IsSelection(parameter.Kind) ? ShapeOf(graph, argument) : Plain(graph, argument);
        return reference is null ? null : (parameter, reference);
    }

    // A reference to a whole result: a node, a function's input, or a path that reaches a node through groups and lists.
    private static Argument? Plain(Graph graph, Argument argument) => argument switch
    {
        NodeReference or Input => argument,
        PathReference path when References.Resolve(graph, path) is { Left.Count: 0 } => argument,
        _ => null,
    };

    /// <summary>
    /// The shape a selection given for an input is of (D4), as the plain reference to it: a selector's own <c>of</c>;
    /// or, where the input refers to an Edges or a Faces node, that node's selector's. Null where it can't be told from
    /// the graph (a selection a function gives, or one whose shape was deleted).
    /// </summary>
    public static Argument? ShapeOf(Graph graph, Argument selection) => selection switch
    {
        Selector selector => Plain(graph, selector.Of),
        NodeReference or PathReference when References.Resolve(graph, selection) is { Left.Count: 0 } reached &&
                                            graph.Find(reached.Target)?.Node is { } node && Selectors.In(node, null) is { } named => Plain(graph, named.Of),
        _ => null,
    };

    /// <summary>
    /// A node with its base set to a reference (D1): the base input itself, or, where the base is a selection, its
    /// selector's <c>of</c>, keeping its steps and what it selected when made. Null where it can't be set on this node:
    /// it has no base as it is set, or its selection is a named one (an Edges or a Faces node's), whose shape is that
    /// node's to say.
    /// </summary>
    public static Node? WithBase(Graph graph, Registry registry, Node node, Argument reference)
    {
        if (Commands.OperationOf(graph, registry, node.Operation) is not { } operation || operation.Base(node.Arguments) is not { } parameter)
        {
            return null;
        }

        if (!Chain.IsSelection(parameter.Kind))
        {
            return node.WithArgument(parameter.Name, reference);
        }

        return node.Arguments.GetValueOrDefault(parameter.Name) is Selector selector ? node.WithArgument(parameter.Name, Rebased(selector, selector.Of, reference)) : null;
    }

    /// <summary>
    /// A selector given another shape by following its reference (a splice's base), with every selector written inside
    /// its steps that was of the same shape (an "of" step's faces, D5, as deep as they go) given it too: they select of
    /// one solid, and one left on the old shape would be the node's error.
    /// </summary>
    public static Selector Rebased(Selector selector, Argument was, Argument now) =>
        selector.Following(inner => ReferenceEquals(inner, selector.Of) ? now
            : inner is Selector nested && Core.Operations.Literals.Same(nested.Of, was) ? Rebased(nested, was, now)
            : inner);

    /// <summary>
    /// A reference's own chain (D2, rule 2): what it refers to, that node's base, that one's base, and so on: the nodes
    /// and the function's inputs it is a later version of. A group's chain runs on through its shape.
    /// </summary>
    public static (IReadOnlySet<NodeId> Nodes, IReadOnlySet<string> Inputs) ChainOf(Graph graph, Registry registry, Argument start)
    {
        var nodes = new HashSet<NodeId>();
        var inputs = new HashSet<string>(StringComparer.Ordinal);
        var next = start;
        for (var guard = 0; guard < 256 && next is not null; guard++)
        {
            switch (next)
            {
                case Input input:
                    inputs.Add(input.Name);
                    next = null;
                    break;
                case NodeReference or PathReference when References.Resolve(graph, next) is { Left.Count: 0 } reached && nodes.Add(reached.Target) &&
                                                          graph.Find(reached.Target)?.Node is { } node:
                    while (node.Operation == Flow.Group && Flow.ShapeOf(node, registry.Find) is { } made && nodes.Add(made.Id))
                    {
                        node = made;
                    }

                    next = BaseOf(graph, registry, node)?.Reference;
                    break;
                default:
                    next = null;
                    break;
            }
        }

        return (nodes, inputs);
    }

    // ----- Rule 2: a Boolean's target

    /// <summary>
    /// The target of a Join, Cut or Intersect at a place (D2, rule 2): the nearest thing above it that gives what the
    /// target takes, and is neither on the tool's own chain nor a later version of the tool (a node whose own chain runs
    /// back through it: a moved copy of the pin is never what the pin is cut from). Only those are left out: a solid the
    /// tool merely refers to (an extrusion of a sketch on the plate's face, a cylinder sized by the plate) is a fine
    /// target. With the tool the node before, as a new node's is, that is the nearest solid above the tool. With a tool
    /// given from further up (an assistant's), the walk still starts where the Cut is put, not at the tool: tools are
    /// often made first and the body after them, and from the tool the nearest sketch or solid is as likely another tool
    /// (a link's second hole would be cut from its first). Null if there is none: in a branch or a loop's body the walk
    /// ends at what the block works on, and if that is the tool, nothing is left.
    /// </summary>
    public static Argument? Target(Graph graph, Registry registry, Parameter target, Argument tool, Spot spot)
    {
        var (chain, inputsOf) = ChainOf(graph, registry, tool);
        var (nodes, inputs) = (new HashSet<NodeId>(chain), new HashSet<string>(inputsOf, StringComparer.Ordinal));
        var reached = References.Resolve(graph, tool) is { Left.Count: 0 } r ? r.Target : (NodeId?)null;
        var tools = reached is { } t0 ? new List<NodeId> { t0 } : [];

        // Of the tool's own kind (D12): a sketch is joined to a sketch, a solid to a solid. One whose kind can't be told
        // takes whatever the target takes.
        var like = reached is { } at && graph.Find(at) is { } place ? Gives(graph, registry, place.Node) : ValueKind.Any;

        // A list of tools (F10's review): each item's own chain is the tool's too, so the pin two moved copies of it were
        // made from is never what they are cut from; and the items' kind, where they share one, is the tool's.
        if (reached is { } listed && graph.Find(listed)?.Node is { Operation: Flow.List } list)
        {
            var kinds = new HashSet<ValueKind>();
            foreach (var item in list.Block(Flow.BlocksOf(Flow.List)[0])?.Nodes ?? [])
            {
                var (itemNodes, itemInputs) = ChainOf(graph, registry, new NodeReference(item.Id));
                nodes.UnionWith(itemNodes);
                inputs.UnionWith(itemInputs);
                tools.Add(item.Id);
                kinds.Add(Gives(graph, registry, item));
            }

            like = kinds.Count == 1 && kinds.Single() is ValueKind.Part or ValueKind.Sketch ? kinds.Single() : ValueKind.Any;
        }

        // A later version of the tool, or of one of its items: its own chain runs back through it.
        bool Later(NodeId node) => tools.Count > 0 && ChainOf(graph, registry, new NodeReference(node)).Nodes.Overlaps(tools);
        bool Suits(ValueKind gives) => like is ValueKind.Part or ValueKind.Sketch ? gives == like : target.Accepts(gives);
        return Above(graph, registry, spot)
            .FirstOrDefault(c => (c.Gives == ValueKind.Any || Suits(c.Gives)) &&
                                 (c.Node is { } node ? !nodes.Contains(node) && !Later(node) : c.Reference is Input input && !inputs.Contains(input.Name)))
            ?.Reference;
    }

    // ----- Rule 3: a new step takes its base's place

    /// <summary>
    /// A node with a base takes its base's place for everything below it (D2, rule 3): every plain reference to the
    /// base in the nodes after it in its block, and in whatever is nested in them, becomes a reference to it: targets,
    /// tools, leads, a selector's shape (and so the solid a fillet below works on), an if's or a loop's From. That is a timeline's meaning: a step put into the
    /// history changes what every later step sees. Never changed: a path into the base (<c>plate.length</c> is its
    /// named value, not its shape), and any reference from outside the node's block. The base may be a node, the
    /// block's owner or a function's input.
    /// </summary>
    /// <returns>The graph, and each input changed, in reading order.</returns>
    public static (Graph Graph, IReadOnlyList<InputChange> Changes) TakePlace(Graph graph, Registry registry, NodeId id)
    {
        if (graph.Find(id) is not { } place || BaseOf(graph, registry, place.Node) is not var (_, @base))
        {
            return (graph, []);
        }

        var changes = new List<InputChange>();
        var self = new NodeReference(id);
        for (var i = place.Index + 1; i < place.Nodes.Count; i++)
        {
            Walk(place.Nodes[i]);
        }

        return (graph, changes);

        // A node before the nodes in its blocks, so that replacing it never puts back a block changed since.
        void Walk(Node node)
        {
            var arguments = node.Arguments;
            foreach (var (name, argument) in node.Arguments)
            {
                var now = Replaced(argument);
                if (!ReferenceEquals(now, argument))
                {
                    arguments = arguments.SetItem(name, now);
                    changes.Add(new InputChange(node.Id, name, argument, now));
                }
            }

            if (!ReferenceEquals(arguments, node.Arguments))
            {
                graph = graph.Replace(node with { Arguments = arguments });
            }

            foreach (var inner in node.Blocks.SelectMany(b => b.Nodes))
            {
                Walk(inner);
            }
        }

        Argument Replaced(Argument argument)
        {
            // A reference written inside a call or a selector (its shape, a number a step takes) is a reference like any
            // other (Nested). The one thing left alone is a node a selector's step names for what it made (D2.3, D5).
            return argument.Equals(@base) ? self : Nested.With(argument, Replaced, takingPlace: true);
        }
    }

    // ----- What a block's owner gives

    /// <summary>
    /// What the owner of a node's block gives, where the node decides it (the review of F3a): the last node of an if's
    /// branch, a loop's body or condition, or a function; a group's shape; any item of a list. Null where the node
    /// doesn't decide it: a node at the top of the graph, in a sketch, or not the last of its block.
    /// </summary>
    public static OwnerChange? Decides(Graph graph, Registry registry, NodeId id)
    {
        if (graph.Find(id) is not { } place)
        {
            return null;
        }

        var last = place.Index == place.Nodes.Count - 1;
        if (place.Owners.Count == 0)
        {
            return place.Function is { } function && last ? new OwnerChange(null, function.Id, "", OwnerGives.Result, id) : null;
        }

        var (owner, block) = place.Owners[^1];
        return owner.Operation switch
        {
            Flow.List => new OwnerChange(owner.Id, null, block, OwnerGives.Items, id, place.Nodes.Count),
            Flow.Group => Flow.ShapeOf(owner, registry.Find)?.Id == id ? new OwnerChange(owner.Id, null, block, OwnerGives.Shape, id) : null,
            Flow.While or Flow.Until when block == "condition" => last ? new OwnerChange(owner.Id, null, block, OwnerGives.Condition, id) : null,
            var operation when Flow.TakesFrom(operation) => last ? new OwnerChange(owner.Id, null, block, OwnerGives.Result, id) : null,
            _ => null,
        };
    }

    /// <summary>What the owner of a node's block would give with the node gone, where the node decides it now
    /// (<see cref="Decides"/>): the node before it, a group's earlier shape, a list with one item fewer, or nothing.</summary>
    public static OwnerChange? Without(Graph graph, Registry registry, NodeId id)
    {
        if (Decides(graph, registry, id) is not { } now || graph.Find(id) is not { } place)
        {
            return null;
        }

        NodeId? before = place.Index > 0 ? place.Nodes[place.Index - 1].Id : null;
        return now.Gives switch
        {
            OwnerGives.Items => now with { Now = null, Items = place.Nodes.Count - 1 },
            OwnerGives.Shape => now with
            {
                Now = Flow.ShapeOf(place.Owners[^1].Owner.WithBlock(place.Owners[^1].Block, place.Nodes.RemoveAt(place.Index)), registry.Find)?.Id,
            },
            _ => now with { Now = before },
        };
    }
}
