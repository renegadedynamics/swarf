using System.Globalization;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Assist;

/// <summary>
/// How the tools name a node: by its name if it has one (C7), or by where it is: <c>3</c> is the graph's third node,
/// <c>6.body.2</c> the second node of node 6's block "body" (spaces in a block's name written as hyphens:
/// <c>4.case-round.1</c>), and <c>hole:2</c> the second node of the function <c>fn.hole</c>'s body. A name inside an object
/// is qualified by the object's (<c>lid.body</c>): names don't reach out of their objects (C7, scoped names).
/// </summary>
public static class Addresses
{
    // A node by name: the nearest one the node it's written from can see; else one whose name lives in the graph, not in
    // an object; else, qualified, a name inside objects (base.body, design.lid.body).
    private static NodeId? Named(Graph graph, string text, NodeId? from, bool qualified)
    {
        static bool Is(Node r, string name) => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase);
        if (from is { } at && graph.Find(at) is not null && Tree.Visible(graph, at).FirstOrDefault(v => Is(v.Node, text)).Node is { } seen)
        {
            return seen.Id;
        }

        if (graph.EveryNode().FirstOrDefault(r => Is(r, text) && graph.NameScope(r.Id) is null) is { } outside)
        {
            return outside.Id;
        }

        if (!qualified || !text.Contains('.', StringComparison.Ordinal))
        {
            return null;
        }

        var names = text.Split('.', StringSplitOptions.TrimEntries);
        var node = graph.EveryNode().FirstOrDefault(r => Is(r, names[0]) && graph.NameScope(r.Id) is null);
        foreach (var name in names.Skip(1))
        {
            if (node is null)
            {
                return null;
            }

            var owner = node.Id;
            node = graph.EveryNode().FirstOrDefault(r => Is(r, name) && graph.NameScope(r.Id) == owner);
        }

        return node?.Id;
    }

    // A name inside objects, qualified by theirs: base.body.
    private static string Qualified(Graph graph, NodeId id) =>
        string.Join('.', (graph.Find(id)?.Owners ?? []).Where(o => o.Owner.Operation == Kerf.Swarf.Core.Operations.Flow.Object)
                                                       .Select(o => o.Owner.Name ?? Of(graph, o.Owner.Id)).Append(graph[id].Name));

    /// <summary>A node's address: where it is, whatever its name.</summary>
    public static string Of(Graph graph, NodeId id)
    {
        var place = graph.Find(id) ?? throw new AssistException($"There is no node {id}.");
        var parts = new List<string>();
        if (place.Owners.Count > 0)
        {
            var top = graph.Find(place.Owners[0].Owner.Id)!;
            parts.Add((top.Index + 1).ToString(CultureInfo.InvariantCulture));
            for (var o = 0; o < place.Owners.Count; o++)
            {
                var (owner, block) = place.Owners[o];
                var nodes = owner.Block(block)!.Nodes;
                var next = o + 1 < place.Owners.Count ? place.Owners[o + 1].Owner.Id : id;
                var position = Enumerable.Range(0, nodes.Count).First(i => nodes[i].Id == next);
                parts.Add(block.Replace(' ', '-'));
                parts.Add((position + 1).ToString(CultureInfo.InvariantCulture));
            }
        }
        else
        {
            parts.Add((place.Index + 1).ToString(CultureInfo.InvariantCulture));
        }

        var address = string.Join('.', parts);
        return place.Function is { } f ? $"{f.Id[Function.Prefix.Length..]}:{address}" : address;
    }

    /// <summary>
    /// A node by its name or its address; an error saying what there is if neither finds one. A plain name is one outside
    /// objects, or (given the node it's written from) the nearest that node can see; <c>lid.body</c> reaches into the
    /// object lid, unless <paramref name="qualified"/> is false, as for a reference, which reaches into an object
    /// through a path from the object's own node.
    /// </summary>
    public static NodeId Find(Graph graph, string text, NodeId? from = null, bool qualified = true)
    {
        text = text.Trim().TrimStart('@');
        if (text.Length == 0)
        {
            throw new AssistException("Which node? Give its name, or its place: 3, 6.body.2, hole:1.");
        }

        if (Named(graph, text, from, qualified) is { } named)
        {
            return named;
        }

        // A name only inside objects: say how to reach it, rather than that it isn't a place.
        var inside = graph.EveryNode().Where(r => string.Equals(r.Name, text, StringComparison.OrdinalIgnoreCase) && graph.NameScope(r.Id) is not null)
                          .Select(r => Qualified(graph, r.Id)).ToList();
        if (inside.Count > 0)
        {
            throw new AssistException($"\"{text}\" is inside {(inside.Count == 1 ? "a group" : "groups")}, and names don't reach out of them: " +
                                      $"write {string.Join(" or ", inside)}.");
        }

        var nodes = graph.Nodes;
        var rest = text;
        var colon = text.IndexOf(':', StringComparison.Ordinal);
        if (colon >= 0)
        {
            var function = graph.Function(Function.Prefix + text[..colon].Trim()) ??
                           throw new AssistException($"There is no function \"{text[..colon]}\". The functions are: {Functions(graph)}.");
            nodes = function.Body;
            rest = text[(colon + 1)..];
        }

        var parts = rest.Split('.', StringSplitOptions.TrimEntries);
        Node? node = null;
        for (var k = 0; k < parts.Length; k += 2)
        {
            if (!int.TryParse(parts[k], NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1 || n > nodes.Count)
            {
                throw new AssistException(nodes.Count == 0
                    ? $"\"{text}\" isn't a node: there are no nodes there."
                    : $"\"{text}\" isn't a node: {parts[k]} isn't a node number from 1 to {nodes.Count}, nor a name.");
            }

            node = nodes[n - 1];
            if (k + 1 < parts.Length)
            {
                var name = parts[k + 1];
                var block = node.Blocks.FirstOrDefault(b => string.Equals(b.Name.Replace(' ', '-'), name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new AssistException($"Node {Of(graph, node.Id)} has no block \"{name}\"" +
                                                 (node.Blocks.Count == 0 ? "." : $"; its blocks are {string.Join(", ", node.Blocks.Select(b => b.Name.Replace(' ', '-')))}."));
                nodes = block.Nodes;
                if (k + 2 >= parts.Length)
                {
                    throw new AssistException($"\"{text}\" names a block, not a node: add the node's number, as {text}.1.");
                }
            }
        }

        return node!.Id;
    }

    /// <summary>A block, written <c>6.body</c>: its owner and its name.</summary>
    public static (NodeId Owner, string Block) FindBlock(Graph graph, string text)
    {
        var dot = text.LastIndexOf('.');
        if (dot <= 0)
        {
            throw new AssistException($"\"{text}\" isn't a block: write the node and the block's name, as 6.body.");
        }

        var owner = Find(graph, text[..dot]);
        var name = text[(dot + 1)..].Trim();
        var block = graph[owner].Blocks.FirstOrDefault(b => string.Equals(b.Name.Replace(' ', '-'), name, StringComparison.OrdinalIgnoreCase))
            ?? throw new AssistException($"Node {Of(graph, owner)} has no block \"{name}\"" +
                                         (graph[owner].Blocks.Count == 0 ? "." : $"; its blocks are {string.Join(", ", graph[owner].Blocks.Select(b => b.Name.Replace(' ', '-')))}."));
        return (owner, block.Name);
    }

    private static string Functions(Graph graph) =>
        graph.Functions.Count == 0 ? "none" : string.Join(", ", graph.Functions.Select(f => f.Id[Function.Prefix.Length..]));
}

/// <summary>A tool couldn't do what was asked; the message says why, and what would work.</summary>
public sealed class AssistException(string message) : Exception(message);
