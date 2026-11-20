using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// Questions about nodes in the graph's tree (C7, C8), asked by the views: which nodes are being edited (the graph's, or
/// a function's body), what the node before a node is and whether it works on it, which nodes a node can see, what to
/// call a node in a message, and which loops and function a node is in.
/// </summary>
public static class Tree
{
    /// <summary>The nodes being edited: the graph's, or the body of the function being edited.</summary>
    public static ISchematiqList<Node> Nodes(AppState s) =>
        s.Editing is { } id && s.Graph.Function(id) is { } f ? f.Body : s.Graph.Nodes;

    /// <summary>The function being edited, if any.</summary>
    public static Function? Editing(AppState s) => s.Editing is { } id ? s.Graph.Function(id) : null;

    /// <summary>
    /// The node before a node (D1 of docs/format-4.md): the one a new node's lead is filled from, and the one a row is
    /// joined to by the list's rail when it works on it. It is the node before it in its block; for a block's first
    /// node, the block's owner where that says what its blocks work on (an if, a switch or a loop, whose nodes refer to
    /// it to mean that: D3), and otherwise the node before the owner, since the nodes of a group, a list or a sketch
    /// refer to the nodes outside directly. Null where there is none: the first node of the graph or of a function.
    /// </summary>
    public static NodeId? Before(Graph graph, NodeId id)
    {
        if (graph.Find(id) is not { } place)
        {
            return null;
        }

        if (place.Index > 0)
        {
            return place.Nodes[place.Index - 1].Id;
        }

        return place.Owners.Count > 0 ? Start(graph, place.Owners[^1].Owner) : null;
    }

    /// <summary>The node before the first node of one of a node's blocks (see <see cref="Before"/>): the node itself,
    /// for an if, a switch or a loop; else the node before it.</summary>
    public static NodeId? Start(Graph graph, Node owner) => Flow.TakesFrom(owner.Operation) ? owner.Id : Before(graph, owner.Id);

    /// <summary>
    /// Whether an input is one the list's rail shows (D1): the operation's lead, or another solid or sketch it works on
    /// (a cut's tool, a feature's target). When such an input refers plainly to the node before, the row is joined to
    /// that node and leaves the input out of its text; every other input is named. A path into the node before
    /// (<c>plate.length</c>) is a value of it, not the node, and never joins.
    /// </summary>
    public static bool Joins(Parameter parameter) => parameter.Lead || parameter.Kind is ValueKind.Part or ValueKind.Sketch;

    /// <summary>The nodes a node's joining inputs refer to plainly (<see cref="Joins"/>): its own, and the shape a
    /// selector written into one of its arguments selects of (D4 of docs/format-4.md: a fillet's solid).</summary>
    public static IEnumerable<NodeId> Leads(Graph graph, Registry registry, Node node) =>
        Leads(Commands.OperationOf(graph, registry, node.Operation), node.Arguments, registry);

    private static IEnumerable<NodeId> Leads(Operation? operation, IReadOnlyDictionary<string, Argument> arguments, Registry registry)
    {
        foreach (var (name, argument) in arguments)
        {
            switch (argument)
            {
                case NodeReference r when operation?.Parameter(name) is { } p && Joins(p):
                    yield return r.Node;
                    break;
                case Selector { Of: NodeReference of }:
                    yield return of.Node;
                    break;
                case Call call:
                    foreach (var inner in Leads(registry.Find(call.Operation), call.Arguments, registry))
                    {
                        yield return inner;
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Whether a node works on a node, given as the node before it: one of its joining inputs refers to it; or, for a
    /// group, a list or a sketch, whose nodes have the same node before them, its first node does. This is what the
    /// list's rail draws and what holds a run of nodes together when one is moved; it is read from the references, and
    /// stores nothing.
    /// </summary>
    public static bool Joined(Graph graph, Registry registry, Node node, NodeId? before) =>
        before is { } b &&
        (Leads(graph, registry, node).Contains(b) ||
         !Flow.TakesFrom(node.Operation) && node.Blocks.Any(block => block.Nodes.Count > 0 && Joined(graph, registry, block.Nodes[0], b)));

    /// <summary>
    /// A node with each plain reference in its joining inputs (<see cref="Leads"/>) put through a function: what it
    /// gives takes the reference's place, and null takes the input away, so that it shows as missing. A selector's
    /// shape is never left out, so null for one takes away the input that holds the selector.
    /// </summary>
    public static Node WithLeads(Graph graph, Registry registry, Node node, Func<NodeReference, Parameter, Argument?> map)
    {
        var arguments = WithLeads(Commands.OperationOf(graph, registry, node.Operation), node.Arguments, registry, map);
        return ReferenceEquals(arguments, node.Arguments) ? node : node with { Arguments = arguments };
    }

    private static ISchematiqDictionary<string, Argument> WithLeads(Operation? operation, ISchematiqDictionary<string, Argument> arguments, Registry registry,
                                                                   Func<NodeReference, Parameter, Argument?> map)
    {
        var result = arguments;
        foreach (var (name, argument) in arguments)
        {
            switch (argument)
            {
                case NodeReference r when operation?.Parameter(name) is { } p && Joins(p):
                    var mapped = map(r, p);
                    result = mapped is null ? result.Remove(name) : Equals(mapped, r) ? result : result.SetItem(name, mapped);
                    break;
                case Selector { Of: NodeReference of } selector:
                    var shape = map(of, Selectors.Shape);
                    result = shape is null ? result.Remove(name) : Equals(shape, of) ? result : result.SetItem(name, selector with { Of = shape });
                    break;
                case Call call:
                    var inner = WithLeads(registry.Find(call.Operation), call.Arguments, registry, map);
                    if (!ReferenceEquals(inner, call.Arguments))
                    {
                        result = result.SetItem(name, call with { Arguments = inner });
                    }

                    break;
            }
        }

        return result;
    }

    /// <summary>
    /// The node whose result a plain reference means, where the app needs one shape to show, pick on or follow back to
    /// a solid. It is the node referred to; but from inside the blocks of an if, a switch or a loop, a reference to that
    /// node means what it works on (D3), so its From is followed, as far as it goes: for a loop, that is the first
    /// pass's (later passes work on the pass before). Null where a From isn't a plain reference, or there is none, or
    /// where a node reached isn't in the graph (a file may hold such a reference; its node says so). It is never what a
    /// new reference should be made to: that is the owner, whose meaning follows its From (D3).
    /// </summary>
    public static NodeId? Meant(Graph graph, NodeId from, NodeId target)
    {
        for (var depth = 0; depth < 64; depth++)
        {
            if (graph.Find(target) is not { } place)
            {
                return null;
            }

            if (!Flow.TakesFrom(place.Node.Operation) || !References.Holds(graph, target, from))
            {
                return target;
            }

            if (place.Node.Arguments.GetValueOrDefault(Flow.From) is not NodeReference given)
            {
                return null;
            }

            (from, target) = (target, given.Node);
        }

        return null;
    }

    /// <summary>
    /// The nodes a node can see (C7), each with how it is named: nodes above it in its block, then nodes above each block
    /// around it, and the blocks' owners themselves (meaning what their block works on). Nearest first.
    /// </summary>
    public static IReadOnlyList<(Node Node, bool Owner)> Visible(Graph graph, NodeId id)
    {
        var result = new List<(Node, bool)>();
        var place = graph.Find(id);
        while (place is not null)
        {
            for (var i = place.Index - 1; i >= 0; i--)
            {
                result.Add((place.Nodes[i], false));
            }

            if (place.Owners.Count == 0)
            {
                break;
            }

            var owner = place.Owners[^1].Owner;
            result.Add((owner, true));
            place = graph.Find(owner.Id);
        }

        return result;
    }

    /// <summary>The sketch a node is part of (its geometry, a constraint, a number in it), if any; for showing the sketch
    /// with that node marked (docs/sketch-nodes.md).</summary>
    public static NodeId? SketchOf(Graph graph, NodeId id) =>
        graph.Find(id)?.Owners.LastOrDefault().Owner is { Operation: Flow.Sketch } sketch ? sketch.Id : null;

    /// <summary>The loops a node is in, innermost first (their variables are visible to it).</summary>
    public static IReadOnlyList<Node> Loops(Graph graph, NodeId id) =>
        graph.Find(id) is { } place
            ? [.. place.Owners.Select(o => o.Owner).Where(o => o.Operation is Flow.Repeat or Flow.While or Flow.Until).Reverse()]
            : [];

    /// <summary>The function whose body a node is in, if any (its inputs are visible to the node).</summary>
    public static Function? FunctionOf(Graph graph, NodeId id) => graph.Find(id)?.Function;

    /// <summary>
    /// What to call a node in a message: "node 3" at the top level; "node 3, then 2" in a block (block names and positions
    /// from the outermost owner in); in a function, "Hole, node 2".
    /// </summary>
    /// <summary>
    /// A node's name as it reads from outside the groups it's in (C7, scoped names): <c>lid.body</c>, so a lid's body and
    /// a base's, or a body at the top, can't be mistaken for each other. Null for a node with no name.
    /// </summary>
    public static string? QualifiedName(Graph graph, NodeId id)
    {
        if (graph.Find(id) is not { } place || place.Node.Name is not { } name)
        {
            return null;
        }

        var groups = place.Owners.Where(o => o.Owner.Operation == Flow.Group).Select(o => o.Owner.Name ?? "group");
        return string.Join('.', groups.Append(name));
    }

    /// <summary>
    /// A node's address, as the assistants' tools write a place: <c>3</c> is the graph's third node, <c>6.body.2</c> the
    /// second node of node 6's block "body" (spaces in a block's name written as hyphens), and <c>hole:2</c> the second
    /// node of the function <c>fn.hole</c>'s body. Null for a node that isn't in the graph.
    /// </summary>
    public static string? Address(Graph graph, NodeId id)
    {
        if (graph.Find(id) is not { } place)
        {
            return null;
        }

        var parts = new List<string>();
        if (place.Owners.Count > 0)
        {
            var top = graph.Find(place.Owners[0].Owner.Id)!;
            parts.Add((top.Index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            for (var o = 0; o < place.Owners.Count; o++)
            {
                var (owner, block) = place.Owners[o];
                var nodes = owner.Block(block)!.Nodes;
                var next = o + 1 < place.Owners.Count ? place.Owners[o + 1].Owner.Id : id;
                var position = Enumerable.Range(0, nodes.Count).First(i => nodes[i].Id == next);
                parts.Add(block.Replace(' ', '-'));
                parts.Add((position + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }
        else
        {
            parts.Add((place.Index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        var address = string.Join('.', parts);
        return place.Function is { } f ? $"{f.Id[Function.Prefix.Length..]}:{address}" : address;
    }

    public static string Label(Graph graph, NodeId id)
    {
        if (graph.Find(id) is not { } place)
        {
            return "a deleted node";
        }

        var parts = new List<string>();
        if (place.Owners.Count > 0)
        {
            var top = graph.Find(place.Owners[0].Owner.Id)!;
            parts.Add($"node {top.Index + 1}");
            for (var o = 0; o < place.Owners.Count; o++)
            {
                var (owner, block) = place.Owners[o];
                var nodes = owner.Block(block)!.Nodes;
                var next = o + 1 < place.Owners.Count ? place.Owners[o + 1].Owner.Id : id;
                var position = Enumerable.Range(0, nodes.Count).First(i => nodes[i].Id == next);
                parts.Add($"{block} {position + 1}");
            }
        }
        else
        {
            parts.Add($"node {place.Index + 1}");
        }

        var label = string.Join(", ", parts);
        return place.Function is { } f ? $"{f.Name}, {label}" : label;
    }

    /// <summary>The choice of previewing a function with its inputs' defaults, not a call's inputs.</summary>
    public static NodeId Defaults { get; } = new("(defaults)");

    /// <summary>The graph's calls of a function, in reading order (not those inside other functions).</summary>
    public static IReadOnlyList<Node> CallsOf(Graph graph, string function) => [.. Flatten(graph.Nodes).Where(r => r.Operation == function)];

    /// <summary>The call a function is previewed with: the one chosen if it still exists, else the first; null for the
    /// defaults (chosen, or no calls).</summary>
    public static NodeId? PreviewCall(Graph graph, string function, NodeId? choice)
    {
        if (choice == Defaults)
        {
            return null;
        }

        var calls = CallsOf(graph, function);
        return calls.FirstOrDefault(c => c.Id == choice)?.Id ?? (calls.Count > 0 ? calls[0].Id : null);
    }

    /// <summary>Every node being edited, in reading order (each before its blocks' nodes), for moving up and down.</summary>
    public static IReadOnlyList<Node> Flat(AppState s) => [.. Flatten(Nodes(s))];

    /// <summary>Every node in the graph, functions' bodies included, each before its blocks' nodes.</summary>
    public static IReadOnlyList<Node> AllNodes(Graph graph) => [.. Flatten(graph.Nodes), .. graph.Functions.SelectMany(f => Flatten(f.Body))];

    /// <summary>The nodes the graph shows, in reading order: a collapsed node's blocks left out (C8, folding).</summary>
    public static IReadOnlyList<Node> Showing(AppState s) => [.. Flatten(Nodes(s), r => s.Expanded.Contains(r.Id))];

    private static IEnumerable<Node> Flatten(IEnumerable<Node> nodes, Func<Node, bool>? open = null)
    {
        foreach (var node in nodes)
        {
            yield return node;
            if (open is null || open(node))
            {
                foreach (var inner in node.Blocks.SelectMany(b => Flatten(b.Nodes, open)))
                {
                    yield return inner;
                }
            }
        }
    }
}
