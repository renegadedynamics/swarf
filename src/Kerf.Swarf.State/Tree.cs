using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// Questions about nodes in the graph's tree (C7, C8), asked by the views: which nodes are being edited (the graph's, or
/// a function's body), what the node above a node is, which nodes a node can see, what to call a node in a message, and
/// which loops and function a node is in.
/// </summary>
public static class Tree
{
    /// <summary>The nodes being edited: the graph's, or the body of the function being edited.</summary>
    public static ISchematiqList<Node> Nodes(AppState s) =>
        s.Editing is { } id && s.Graph.Function(id) is { } f ? f.Body : s.Graph.Nodes;

    /// <summary>The function being edited, if any.</summary>
    public static Function? Editing(AppState s) => s.Editing is { } id ? s.Graph.Function(id) : null;

    /// <summary>
    /// The node a node's "node above" is: the node before it in its block; for a block's first node, what the block starts
    /// from, the node above its owner (on a loop's first pass; later passes take the previous pass's result).
    /// </summary>
    public static NodeId? Above(Graph graph, NodeId id)
    {
        if (graph.Find(id) is not { } place)
        {
            return null;
        }

        if (place.Index > 0)
        {
            return place.Nodes[place.Index - 1].Id;
        }

        return place.Owners.Count > 0 ? Above(graph, place.Owners[^1].Owner.Id) : null;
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

            var (owner, block) = place.Owners[^1];
            if (owner.Operation == Flow.ConstrainedSketch)
            {
                // A sketch's blocks follow one another (docs/sketch-nodes.md): its constraints see its geometry, and both
                // see its dimensions, nearest first.
                var at = owner.Blocks.Select((b, i) => (b, i)).First(x => x.b.Name == block).i;
                for (var k = at - 1; k >= 0; k--)
                {
                    var earlier = owner.Blocks[k].Nodes;
                    for (var i = earlier.Count - 1; i >= 0; i--)
                    {
                        result.Add((earlier[i], false));
                    }
                }
            }

            result.Add((owner, true));
            place = graph.Find(owner.Id);
        }

        return result;
    }

    /// <summary>The loops a node is in, innermost first (their variables are visible to it).</summary>
    public static IReadOnlyList<Node> Loops(Graph graph, NodeId id) =>
        graph.Find(id) is { } place
            ? [.. place.Owners.Select(o => o.Owner).Where(o => o.Operation is Flow.For or Flow.While or Flow.Until).Reverse()]
            : [];

    /// <summary>The function whose body a node is in, if any (its inputs are visible to the node).</summary>
    public static Function? FunctionOf(Graph graph, NodeId id) => graph.Find(id)?.Function;

    /// <summary>
    /// What to call a node in a message: "node 3" at the top level; "node 3, then 2" in a block (block names and positions
    /// from the outermost owner in); in a function, "Hole, node 2".
    /// </summary>
    /// <summary>
    /// A node's name as it reads from outside the objects it's in (C7, scoped names): <c>lid.body</c>, so a lid's body and
    /// a base's, or a body at the top, can't be mistaken for each other. Null for a node with no name.
    /// </summary>
    public static string? QualifiedName(Graph graph, NodeId id)
    {
        if (graph.Find(id) is not { } place || place.Node.Name is not { } name)
        {
            return null;
        }

        var objects = place.Owners.Where(o => o.Owner.Operation == Flow.Object).Select(o => o.Owner.Name ?? "group");
        return string.Join('.', objects.Append(name));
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
