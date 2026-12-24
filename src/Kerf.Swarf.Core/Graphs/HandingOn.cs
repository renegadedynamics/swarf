using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Graphs;

/// <summary>
/// What a node that is taken out of the model hands on to what used it (D2 of docs/format-4.md): the one rule that a
/// delete and a suppress both ask, so the two can't drift. A deleted node is gone; a suppressed one is kept but left out
/// as if it were gone, and what uses it is handed exactly what a delete would hand it.
/// <list type="bullet">
/// <item>Its <b>base</b> is handed on (<see cref="BaseOf"/>): the shape its result carries on, so a fillet, a chamfer, a
/// hole, a shell, a cut or join into a target, a pattern joined to its solid, pass their target through unchanged.</item>
/// <item>Only to a use that takes the node <b>whole</b>, plainly or by a path through a group or a list to it, and only
/// where that input takes what the base gives (<see cref="Takes"/>). A vector's numbers are each such a use
/// (<see cref="HandsInto"/>).</item>
/// <item>Every other use is <b>lost</b>: a path into the node, a made-by step naming it, an expression using it, a use
/// the base doesn't fit, and any use of a node with no base (a box, a sketch, a number, an extrusion as a new
/// solid). A delete leaves such an input missing; a suppress leaves the node using it off with it, which hands on its
/// own base by the same rule, and so on down.</item>
/// </list>
/// </summary>
public static class HandingOn
{
    /// <summary>
    /// The one rule for a node that hands nothing on (D2, D20): one off with nothing to hand on, by its result; or one whose
    /// kind never hands anything on, whatever it gives, a failure included (<see cref="Operation.HandsNothingOn"/>: a
    /// reference image). The evaluator, the graph's result, every export and the C# pass over such a node as a delete would
    /// take it away.
    /// </summary>
    public static bool HandsNothingOn(Func<string, Operation?> operation, Node node, Value? result) =>
        result?.HandsNothingOn == true || operation(node.Operation)?.HandsNothingOn == true;

    /// <summary>The same rule by the node's kind alone, with Swarf's own operations: for where its result isn't known.</summary>
    public static bool HandsNothingOn(Node node, Value? result) => HandsNothingOn(Registry.Default.Find, node, result);

    /// <summary>A node's operation: the registry's, or, for a call of one of the graph's functions, the function as one.</summary>
    public static Operation? OperationOf(Graph graph, Registry registry, string id) =>
        id.StartsWith(Function.Prefix, StringComparison.Ordinal) && graph.Function(id) is { } f ? Functions.AsOperation(f) : registry.Find(id);

    /// <summary>
    /// The plain reference to a node's base (D1): the node, the block's owner or the function's input whose shape its
    /// result carries on, with the base's parameter. For an operation whose base is a selection (a fillet's edges, a
    /// shell's openings: D4), that is the shape the selection is of: its selector's <c>of</c>, the one reference there
    /// is to it (<see cref="ShapeOf"/>). Null if the node has no base as it is set, or its base isn't a reference to a
    /// whole result: then it has nothing to hand on.
    /// </summary>
    public static (Parameter Parameter, Argument Reference)? BaseOf(Graph graph, Registry registry, Node node)
    {
        if (OperationOf(graph, registry, node.Operation) is not { } operation || operation.Base(node.Arguments) is not { } parameter ||
            !node.Arguments.TryGetValue(parameter.Name, out var argument))
        {
            return null;
        }

        var reference = Chain.IsSelection(parameter.Kind) ? ShapeOf(graph, argument) : Plain(graph, argument);
        return reference is null ? null : (parameter, reference);
    }

    /// <summary>
    /// The shape a selection given for an input is of (D4), as the plain reference to it: a selector's own <c>of</c>;
    /// or, where the input refers to an Edges or a Faces node, that node's selector's. Null where it can't be told from
    /// the graph (a selection a function gives, or one whose shape was deleted).
    /// </summary>
    public static Argument? ShapeOf(Graph graph, Argument selection) => selection switch
    {
        Selector selector => Plain(graph, selector.Of),
        NodeReference or PathReference when Resolve(graph, selection) is { Left.Count: 0 } reached &&
                                            graph.Find(reached.Target)?.Node is { } node && BuiltIn.IsSelectorNode(node.Operation) &&
                                            node.Arguments.GetValueOrDefault("select") is Selector named => Plain(graph, named.Of),
        _ => null,
    };

    // A reference to a whole result: a node, a function's input, or a path that reaches a node through groups and lists.
    private static Argument? Plain(Graph graph, Argument argument) => argument switch
    {
        NodeReference or Input => argument,
        PathReference path when Resolve(graph, path) is { Left.Count: 0 } => argument,
        _ => null,
    };

    /// <summary>The node a reference reaches, following a path's steps through groups and lists as far as they go, and
    /// the steps left beyond it (into a sketch's geometry, say). Null if it isn't a reference to a node.</summary>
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
                (Flow.Assembly, NameStep p) => AssemblyShapes.Step(node, p.Name).Node,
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
    /// Whether an input takes what a base gives, so it can be handed it: any input of no fixed kind, any base whose kind
    /// can't be told, or an input that accepts the kind. A delete asks it of what the graph says the base gives; the
    /// evaluator asks it of what the base gave.
    /// </summary>
    public static bool Takes(Parameter? parameter, ValueKind gives) =>
        parameter is null || parameter.Kind == ValueKind.Any || gives == ValueKind.Any || parameter.Accepts(gives);

    /// <summary>Whether the references inside an inline call are each a use of their own, handed on one by one: a
    /// vector's numbers are, and the edge or the face an axis is taken from, which keeps its rule and its way as one written
    /// straight in does. Any other call is an expression, used whole: half a sum means nothing, so it is lost.</summary>
    public static bool HandsInto(Call call) => Literals.IsVector(call) || BuiltIn.AxisFrom(call.Operation) is not null;

    /// <summary>
    /// Whether a node can be suppressed: a step of the model, at a level a delete hands on from (the graph, a group, a
    /// list, a branch, a loop's or a function's body). A sketch's own nodes can't: they are its drawing, solved whole,
    /// and a line taken out of a drawing is an edit of the drawing.
    /// </summary>
    public static bool CanSuppress(Graph graph, NodeId id) =>
        graph.Find(id) is { } place && !place.Owners.Any(o => o.Owner.Operation == Flow.Sketch);

    /// <summary>Every node of a graph that is suppressed and can be (<see cref="CanSuppress"/>), in the graph's order and then
    /// its functions' bodies'.</summary>
    public static IReadOnlyList<Node> Suppressed(Graph graph) => SuppressedOf.GetValue(graph, static g =>
        new Found([.. g.EveryNode().Where(n => n.Suppressed && CanSuppress(g, n.Id))])).Nodes;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Graph, Found> SuppressedOf = new();

    private sealed record Found(IReadOnlyList<Node> Nodes);

    /// <summary>
    /// Every node whose result may come, however indirectly, through a suppressed node, as far as the graph says without
    /// running it: the suppressed nodes, what refers to them (a reference, a path, a selector's shape or step, an
    /// expression), what holds them (a group, an if, a loop, a call's function), what is inside a node that is, and a
    /// function's body where any call of it is. Generous on purpose: it says what must never be remembered from this
    /// run (what a selector is owed, a sketch's snapshot), since that would remember the model without the step, and
    /// switching the step back on would then warn falsely, or pass with another pick. Empty when nothing is suppressed.
    /// </summary>
    public static IReadOnlySet<NodeId> Downstream(Graph graph) => DownstreamOf.GetValue(graph, static g => Reached.Of(Reach(g))).Nodes;

    /// <summary>The suppressed node a node's result may come through (<see cref="Downstream"/>), the first found up the
    /// way; null where none is. What a message names, where what is remembered would be of the model without it.</summary>
    public static NodeId? SuppressedAbove(Graph graph, NodeId id) =>
        DownstreamOf.GetValue(graph, static g => Reached.Of(Reach(g))).Roots.TryGetValue(id, out var root) ? root : null;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Graph, Reached> DownstreamOf = new();

    private sealed record Reached(IReadOnlySet<NodeId> Nodes, IReadOnlyDictionary<NodeId, NodeId> Roots)
    {
        public static Reached Of(Dictionary<NodeId, NodeId> roots) => new(roots.Keys.ToHashSet(), roots);
    }

    private static Dictionary<NodeId, NodeId> Reach(Graph graph)
    {
        var reached = Suppressed(graph).ToDictionary(n => n.Id, n => n.Id);
        if (reached.Count == 0)
        {
            return reached;
        }

        // What each node's result depends on: what its arguments refer to, the nodes inside it, and for a node inside a
        // block, its owner (what the block works on); a call, its function's body, and a body, every call of it.
        var uses = new Dictionary<NodeId, List<NodeId>>();
        void Walk(IEnumerable<Node> nodes, NodeId? owner)
        {
            foreach (var node in nodes)
            {
                var used = uses[node.Id] = [];
                foreach (var argument in node.Arguments.Values)
                {
                    Refers(argument, used);
                }

                if (owner is { } o)
                {
                    used.Add(o);
                    uses[o].Add(node.Id);
                }

                Walk(node.Blocks.SelectMany(b => b.Nodes), node.Id);
            }
        }

        Walk(graph.Nodes, null);
        foreach (var function in graph.Functions)
        {
            Walk(function.Body, null);
        }

        foreach (var function in graph.Functions)
        {
            var body = new Graph(function.Body).AllNodes().Select(n => n.Id).ToList();
            foreach (var call in graph.EveryNode().Where(n => n.Operation == function.Id))
            {
                uses[call.Id].AddRange(body);
                foreach (var inBody in body)
                {
                    uses[inBody].Add(call.Id);
                }
            }
        }

        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var (node, used) in uses)
            {
                if (!reached.ContainsKey(node) && used.FirstOrDefault(reached.ContainsKey) is var through && reached.ContainsKey(through))
                {
                    reached[node] = reached[through];
                    changed = true;
                }
            }
        }

        return reached;
    }

    // Every node an argument refers to, however deep: a reference, a path's root, a loop's variable, and what an
    // expression or a selector holds (its shape and its steps', the node a made-by step names among them).
    private static void Refers(Argument argument, List<NodeId> into)
    {
        switch (argument)
        {
            case NodeReference r:
                into.Add(r.Node);
                break;
            case PathReference p:
                Refers(p.Root, into);
                break;
            case LoopVariable v:
                into.Add(v.Loop);
                break;
            case Call c:
                foreach (var inner in c.Arguments.Values)
                {
                    Refers(inner, into);
                }

                break;
            case Selector s:
                foreach (var inner in s.Arguments)
                {
                    Refers(inner, into);
                }

                break;
            case ArgumentList list:
                foreach (var item in list.Items)
                {
                    Refers(item, into);
                }

                break;
        }
    }

    /// <summary>
    /// Every node of a graph that is off, with the suppressed node it is off because of and whether it hands anything
    /// on: the rule above, applied down the graph. Worked out from the graph alone, never stored, so the evaluator, the
    /// graph's rows, the exports and the tools all read the one answer, before the model has run and in a branch not
    /// taken. A node is off when:
    /// <list type="bullet">
    /// <item>it is suppressed (and can be: <see cref="CanSuppress"/>);</item>
    /// <item>it is inside a node that is off (its blocks are off with it);</item>
    /// <item>or a use it makes of a node that is off is lost: anything but a whole use of a node that hands something
    /// on (a sketch's own nodes are its uses, as it is solved whole).</item>
    /// </list>
    /// It then hands on what its base gives (<see cref="BaseOf"/>), where it has a base that isn't itself off with nothing;
    /// otherwise nothing, and is off with its base's root if that is why. Unlike a delete, which takes a use away where
    /// the base's kind can't be told to fit, a suppress hands it on and the node using it says, as its own error, that
    /// it is the wrong kind: so the rule needs nothing worked out. Empty when nothing is suppressed.
    /// </summary>
    public static IReadOnlyDictionary<NodeId, Off> Offs(Graph graph, Registry registry) =>
        OffsOf.GetValue(graph, g => new OffNodes(Work(g, registry))).Nodes;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Graph, OffNodes> OffsOf = new();

    private sealed record OffNodes(IReadOnlyDictionary<NodeId, Off> Nodes);

    private static Dictionary<NodeId, Off> Work(Graph graph, Registry registry)
    {
        var off = new Dictionary<NodeId, Off>();
        if (Suppressed(graph).Count == 0)
        {
            return off;
        }

        // The functions whose every node is off with nothing, by id, with the root of the first.
        var dead = new Dictionary<string, NodeId>(StringComparer.Ordinal);

        // What a reference to a block's owner from inside means (D3): what it works on, its From, lost where that is off
        // with nothing to hand on. By the owner.
        var seeds = new Dictionary<NodeId, NodeId?>();

        // The groups whose every shape is off with nothing (by the group), with the root of their last shape's.
        var shapeless = new Dictionary<NodeId, NodeId>();

        // The root of a use of what is off that is lost; null where nothing off is used, or what is used is handed on.
        // Where a shape is wanted of the reference (a solid's or a sketch's input), a group whose every shape is off with
        // nothing has none to give, and is lost as they are, off with the first one's root.
        NodeId? Lost(Argument argument, bool whole, bool wantsShape = false)
        {
            switch (argument)
            {
                case NodeReference r:
                    if (seeds.TryGetValue(r.Node, out var seed))
                    {
                        return seed;
                    }

                    if (wantsShape && whole && shapeless.TryGetValue(r.Node, out var gone))
                    {
                        return gone;
                    }

                    return off.TryGetValue(r.Node, out var o) && !(whole && o.Passes) ? o.Root : null;
                case PathReference p:
                {
                    // A path into a node that is off is lost; one through groups and lists to a node whole, by that node.
                    if (p.Root is NodeReference root && off.TryGetValue(root.Node, out var at))
                    {
                        return at.Root;
                    }

                    if (Resolve(graph, p) is { } reached && off.TryGetValue(reached.Target, out var target))
                    {
                        return whole && reached.Left.Count == 0 && target.Passes ? null : target.Root;
                    }

                    // On through a part into the assembly it places: a frame on a part in there that is off is off with it.
                    foreach (var inside in AssemblyShapes.Through(graph, p))
                    {
                        if (off.TryGetValue(inside.Id, out var there))
                        {
                            return there.Root;
                        }
                    }

                    return p.Root is NodeReference owner && seeds.TryGetValue(owner.Node, out var from) ? from : null;
                }

                case Selector selector:
                {
                    if (Lost(selector.Of, whole: true) is { } shape)
                    {
                        return shape;
                    }

                    foreach (var step in selector.Steps?.Steps ?? [])
                    {
                        foreach (var (_, inner) in step.Arguments)
                        {
                            // The node a made-by step names is never handed on: its base didn't make what it made.
                            if (Lost(inner, whole: step is not MadeByStep) is { } lost)
                            {
                                return lost;
                            }
                        }
                    }

                    return null;
                }

                case Call call:
                    // A vector's numbers are each a use; any other call is an expression, used whole.
                    foreach (var inner in call.Arguments.Values)
                    {
                        if (Lost(inner, whole && HandsInto(call)) is { } lost)
                        {
                            return lost;
                        }
                    }

                    return null;
                case ArgumentList list:
                    // A list written in item by item (a polyline's points): a curve with a point left out would be another curve.
                    foreach (var item in list.Items)
                    {
                        if (Lost(item, whole, wantsShape) is { } lost)
                        {
                            return lost;
                        }
                    }

                    return null;
                default:
                    return null;
            }
        }

        // What a node that is off hands on: its base, where it has one and that isn't off with nothing; else nothing, off
        // with the base's root where that is why.
        Off Passing(Node node, NodeId root)
        {
            if (BaseOf(graph, registry, node) is not { } @base)
            {
                return new Off(root, false);
            }

            return Lost(@base.Reference, whole: true, wantsShape: true) is { } before ? new Off(before, false) : new Off(root, true);
        }

        // The first use a node makes, in its parameters' order (only those it uses), that is lost; and for a sketch, its
        // own nodes' uses, as the sketch is solved whole.
        NodeId? Uses(Node node)
        {
            if (dead.TryGetValue(node.Operation, out var nothing))
            {
                return nothing; // a call of a function that gives nothing
            }

            var operation = OperationOf(graph, registry, node.Operation);
            var order = operation is null
                ? node.Arguments.Keys.Order(StringComparer.Ordinal).ToList()
                : [.. operation.Parameters.Where(p => operation.Uses(p, node.Arguments)).Select(p => p.Name)];
            foreach (var name in order)
            {
                var wants = operation?.Parameter(name) is { } p && p.Kind is not (ValueKind.Group or ValueKind.Any) && !p.AlsoAccepts.Contains(ValueKind.Group);
                if (node.Arguments.TryGetValue(name, out var argument) && Lost(argument, whole: true, wantsShape: wants) is { } root)
                {
                    return root;
                }
            }

            if (node.Operation == Flow.Sketch)
            {
                foreach (var inner in node.Blocks.SelectMany(b => b.Nodes))
                {
                    if (Uses(inner) is { } root)
                    {
                        return root;
                    }
                }
            }

            return null;
        }

        void Walk(IEnumerable<Node> nodes, NodeId? within)
        {
            foreach (var node in nodes)
            {
                var sketch = node.Operation == Flow.Sketch;
                Off? now = within is { } inside ? new Off(inside, false)
                    : node.Suppressed && CanSuppress(graph, node.Id) ? Passing(node, node.Id)
                    : Uses(node) is { } root ? Passing(node, root)
                    : null;
                if (now is not null)
                {
                    off[node.Id] = now;
                }

                if (now is null && Flow.TakesFrom(node.Operation))
                {
                    seeds[node.Id] = node.Arguments.TryGetValue(Flow.From, out var from) ? Lost(from, whole: true) : null;
                }

                // A sketch's own nodes are its drawing, judged with it; inside a node that is off, all is off with it.
                if (!sketch || now is not null)
                {
                    Walk(node.Blocks.SelectMany(b => b.Nodes), now?.Root);
                }

                // A group that has shapes, every one of them off with nothing to hand on, has no shape while they are off.
                if (now is null && node.Operation == Flow.Group && Flow.ShapeOf(node, registry.Find) is { } made &&
                    Flow.ShapeOf(node, registry.Find, id => off.TryGetValue(id, out var o) && !o.Passes) is null && off.TryGetValue(made.Id, out var first))
                {
                    shapeless[node.Id] = first.Root;
                }

                seeds.Remove(node.Id);
            }
        }

        // The functions' bodies first, as a call is judged by its function's: a body every node of which is off with nothing
        // to hand on gives nothing, so a call of it is off with that body's first root, and hands on its first input (its
        // base) by the same rule. Again while that finds more, as one function may call another.
        for (var pass = 0; pass <= graph.Functions.Count; pass++)
        {
            var before = dead.Count;
            foreach (var function in graph.Functions)
            {
                Walk(function.Body, null);
                // A node that never hands anything on (a reference image) is passed over, as it is in any block.
                if (!dead.ContainsKey(function.Id) && function.Body.FirstOrDefault(n => off.ContainsKey(n.Id)) is { } firstOff &&
                    function.Body.All(n => off.TryGetValue(n.Id, out var o) ? !o.Passes : registry.Find(n.Operation)?.HandsNothingOn == true))
                {
                    dead[function.Id] = off[firstOff.Id].Root;
                }
            }

            if (dead.Count == before)
            {
                break;
            }
        }

        Walk(graph.Nodes, null);
        return off;
    }

    /// <summary>The code of what an export, the C# export and <c>check</c> say of the suppressed nodes.</summary>
    public const string SuppressedCode = "swarf.suppressed";

    /// <summary>
    /// What is said wherever the model leaves Swarf (an export, the C# export, <c>check</c>): how many nodes are suppressed
    /// and which, so a model with steps off is never taken for the whole of it. Each by its name, or by
    /// <paramref name="name"/>, or else its operation; null where none is.
    /// </summary>
    public static Notice? Said(Graph graph, Func<NodeId, string>? name = null)
    {
        var off = Suppressed(graph);
        if (off.Count == 0)
        {
            return null;
        }

        var names = string.Join(", ", off.Select(n => name?.Invoke(n.Id) ?? n.Name ?? $"a {OperationOf(graph, Registry.Default, n.Operation)?.DisplayName ?? "node"} with no name"));
        return new Notice(SuppressedCode, off.Count == 1
            ? $"1 node is suppressed, and the model is as it is without it: {names}."
            : $"{off.Count} nodes are suppressed, and the model is as it is without them: {names}.")
        {
            Try = "Switch it back on in the inspector to have it in the model.",
        };
    }

    /// <summary>Why a node can't be suppressed, for a maker to read; null if it can.</summary>
    public static string? WhyNot(Graph graph, NodeId id) =>
        graph.Find(id) is null ? "That node isn't in the graph."
        : CanSuppress(graph, id) ? null
        : "Only a whole step of the model can be suppressed, and this is part of a sketch's drawing: suppress the sketch, or delete this from it.";
}

/// <summary>A node that is off (<see cref="HandingOn.Offs"/>): the suppressed node it is off because of (itself, if it is
/// suppressed), and whether it hands anything on, its base's value, or nothing.</summary>
public sealed record Off(NodeId Root, bool Passes);
