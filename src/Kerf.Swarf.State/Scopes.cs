using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

/// <summary>
/// How a reference is written, and read back, from the node that makes it (C7, scoped names; release-0.2.0.md, owner,
/// 17 November 2026). A plain name is the nearest node of that name the node can see. Inside a group a name can be
/// hidden by one of the group's own, so a reference can start from <c>parent</c>, one group out (seen from the group's
/// own place), or from <c>root</c>, the top of the graph (seen from the outermost group's place). Both words are reserved
/// as names. References are stored by id, so this is only how they read: written in the shortest form that can't be
/// mistaken, and read back the same way, so the two never disagree.
/// </summary>
public static class Scopes
{
    public const string Parent = "parent", Root = "root";

    /// <summary>Whether a name is one of the words a reference starts from, so can't be a node's.</summary>
    public static bool Reserved(string name) =>
        string.Equals(name, Parent, StringComparison.OrdinalIgnoreCase) || string.Equals(name, Root, StringComparison.OrdinalIgnoreCase);

    /// <summary>The nearest node called <paramref name="name"/> that a node can see, if any.</summary>
    public static NodeId? Nearest(Graph graph, NodeId from, string name) =>
        Tree.Visible(graph, from).FirstOrDefault(v => string.Equals(v.Node.Name, name, StringComparison.OrdinalIgnoreCase)).Node?.Id;

    /// <summary>
    /// Where names are looked up from, after the leading <c>parent</c> and <c>root</c> words of a reference written at
    /// <paramref name="from"/>: the place itself, the group around it for each <c>parent</c>, the outermost for
    /// <c>root</c>. How many words were used, or why they can't be followed.
    /// </summary>
    public static (NodeId? At, int Used, string? Problem) Start(Graph graph, NodeId from, IReadOnlyList<string> words)
    {
        var at = from;
        var used = 0;
        while (used < words.Count && Reserved(words[used]))
        {
            if (string.Equals(words[used], Root, StringComparison.OrdinalIgnoreCase))
            {
                while (graph.NameScope(at) is { } outer)
                {
                    at = outer;
                }
            }
            else if (graph.NameScope(at) is { } group)
            {
                at = group;
            }
            else
            {
                return (null, used, used == 0
                    ? "parent means the group around this node, and it isn't in one"
                    : "there's no group further out for another parent");
            }

            used++;
        }

        return (at, used, null);
    }

    /// <summary>
    /// A node as a reference from <paramref name="from"/> writes it: its name, or <c>parent.name</c>, <c>root.name</c>,
    /// <c>parent.parent.name</c> and so on, the fewest words that reach it. Null if no written form does (it has no name,
    /// its name is reserved, or it can't be seen from there).
    /// </summary>
    public static string? Write(Graph graph, NodeId from, NodeId target)
    {
        if (graph.Find(target)?.Node.Name is not { } name || Reserved(name) || graph.Find(from) is null)
        {
            return null;
        }

        if (Nearest(graph, from, name) == target)
        {
            return name;
        }

        // One group out, then the top, then further out a group at a time: the fewest words first.
        var depth = 0;
        for (var at = graph.NameScope(from); at is { } group; at = graph.NameScope(group))
        {
            depth++;
        }

        for (var parents = 1; parents <= depth; parents++)
        {
            if (parents == 2 && Reach([Root]) is { } top)
            {
                return top;
            }

            if (Reach([.. Enumerable.Repeat(Parent, parents)]) is { } written)
            {
                return written;
            }
        }

        return null;

        string? Reach(string[] words) =>
            Start(graph, from, words) is ({ } at, _, null) && Nearest(graph, at, name) == target ? string.Join('.', words.Append(name)) : null;
    }
}
