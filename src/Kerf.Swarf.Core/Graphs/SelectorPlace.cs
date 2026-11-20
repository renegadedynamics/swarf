namespace Kerf.Swarf.Core.Graphs;

/// <summary>
/// Where a selector is written (C14): the node, and the way to it through the node's arguments, by each argument's
/// name. <c>edges</c> is the selector a Fillet's Edges holds; <c>select</c>, an Edges node's own; <c>plane/plane</c>,
/// the face a plane moved along its normal is taken from, written inside the node's <c>plane</c>. It names the same
/// selector before and after anything that keeps the selector there (what it remembers being filled in, its shape's
/// reference followed), which is what lets a result worked out for one graph be read against the next.
/// </summary>
public readonly record struct SelectorPlace(NodeId Node, string Path)
{
    /// <summary>The way to an argument written inside another: the outer one's way, then this one's name.</summary>
    public static string Within(string outer, string name) => outer.Length == 0 ? name : $"{outer}/{name}";

    /// <summary>Every selector a node holds, with the way to each: written straight into an input, or inside an inline
    /// call there, as deep as calls go. In the arguments' own order.</summary>
    public static IEnumerable<(string Path, Selector Selector)> In(Node node) => In(node.Arguments, "");

    private static IEnumerable<(string Path, Selector Selector)> In(IEnumerable<KeyValuePair<string, Argument>> arguments, string within)
    {
        foreach (var (name, argument) in arguments)
        {
            var path = Within(within, name);
            switch (argument)
            {
                case Selector selector:
                    yield return (path, selector);
                    break;
                case Call call:
                    foreach (var inner in In(call.Arguments, path))
                    {
                        yield return inner;
                    }

                    break;
            }
        }
    }

    /// <summary>A node with the selector at a way through its arguments put through a function; the same node if there
    /// is none there, or it gives back the same selector.</summary>
    public static Node With(Node node, string path, Func<Selector, Selector> change)
    {
        var arguments = With(node.Arguments, path.Split('/'), 0, change);
        return ReferenceEquals(arguments, node.Arguments) ? node : node with { Arguments = arguments };
    }

    private static Schematiq.Collections.ISchematiqDictionary<string, Argument> With(
        Schematiq.Collections.ISchematiqDictionary<string, Argument> arguments, string[] path, int at, Func<Selector, Selector> change)
    {
        if (!arguments.TryGetValue(path[at], out var argument))
        {
            return arguments;
        }

        Argument now = argument;
        if (at == path.Length - 1)
        {
            now = argument is Selector selector ? change(selector) : argument;
        }
        else if (argument is Call call && With(call.Arguments, path, at + 1, change) is var inner && !ReferenceEquals(inner, call.Arguments))
        {
            now = call with { Arguments = inner };
        }

        return ReferenceEquals(now, argument) ? arguments : arguments.SetItem(path[at], now);
    }
}
