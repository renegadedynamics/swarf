namespace Kerf.Swarf.Core.Graphs;

/// <summary>
/// Where a selector is written (C14): the node, and the way to it through the node's arguments, by each argument's
/// name. <c>edges</c> is the selector a Fillet's Edges holds; <c>select</c>, an Edges node's own; <c>plane/plane</c>,
/// the face a plane moved along its normal is taken from, written inside the node's <c>plane</c>; and
/// <c>edges/steps/0/faces</c>, the faces an <c>of</c> step of that selector takes (D5), a selector of its own written
/// inside another's first step. It names the same selector before and after anything that keeps the selector there
/// (what it remembers being filled in, its shape's reference followed), which is what lets a result worked out for one
/// graph be read against the next. <see cref="Way"/> says which instance of its block it is, where it is inside a loop's
/// or a function's body (C14, 3 December 2026): each pass and each call has a selection of its own, and remembers it.
/// </summary>
/// <param name="Way">The instance (<see cref="Ways"/>): null outside every loop and function body.</param>
public readonly record struct SelectorPlace(NodeId Node, string Path, string? Way = null)
{
    /// <summary>The same place, outside any instance: where the selector is written, whichever instance.</summary>
    public SelectorPlace Written => Way is null ? this : this with { Way = null };

    // A record's text lists its properties, and Written is the place itself where it has no way: printed (in a test's
    // message, a debugger) it would print itself without end. It is left out; Node, Path and Way say it all.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Node = ").Append(Node).Append(", Path = ").Append(Path).Append(", Way = ").Append(Way);
        return true;
    }

    /// <summary>The way to an argument written inside another: the outer one's way, then this one's name.</summary>
    public static string Within(string outer, string name) => outer.Length == 0 ? name : $"{outer}/{name}";

    /// <summary>Whether this place is the other, or written inside it (a selector inside one of its steps).</summary>
    public bool IsIn(SelectorPlace other) => Node == other.Node && Way == other.Way && (Path == other.Path || Path.StartsWith(other.Path + "/", StringComparison.Ordinal));

    /// <summary>Every selector a node holds, with the way to each: written straight into an input, inside an inline
    /// call there, or inside another selector's steps, as deep as they go. In the arguments' own order, each selector
    /// before those inside it.</summary>
    public static IEnumerable<(string Path, Selector Selector)> In(Node node) =>
        node.Taken is { } taken ? In(node.Arguments, "").Append((Taken, taken)) : In(node.Arguments, "");

    /// <summary>The way to what a node remembers of its own rule (<see cref="Node.Taken"/>), which is none of its inputs: no
    /// operation may have an input of this name (the registry checks).</summary>
    public const string Taken = "taken";

    private static IEnumerable<(string Path, Selector Selector)> In(IEnumerable<KeyValuePair<string, Argument>> arguments, string within)
    {
        foreach (var (name, argument) in arguments)
        {
            foreach (var found in Inside(argument, Within(within, name)))
            {
                yield return found;
            }
        }
    }

    private static IEnumerable<(string Path, Selector Selector)> Inside(Argument argument, string path)
    {
        switch (argument)
        {
            case Selector selector:
                yield return (path, selector);
                var steps = selector.Steps?.Steps ?? [];
                for (var i = 0; i < steps.Count; i++)
                {
                    foreach (var inner in In(steps[i].Arguments, Within(path, $"steps/{i}")))
                    {
                        yield return inner;
                    }
                }

                break;
            case Call call:
                foreach (var inner in In(call.Arguments, path))
                {
                    yield return inner;
                }

                break;
        }
    }

    /// <summary>A node with the selector at a way through its arguments put through a function; the same node if there
    /// is none there, or it gives back the same selector. A selector inside another's step is changed within it, the
    /// outer one kept the same selector (<see cref="Selector.Following"/>): what it remembers and what it is owed.</summary>
    public static Node With(Node node, string path, Func<Selector, Selector> change)
    {
        if (path == Taken)
        {
            return node.Taken is { } taken && change(taken) is var now && !ReferenceEquals(now, taken) ? node with { Taken = now } : node;
        }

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

        var now = Into(argument, path, at + 1, change);
        return ReferenceEquals(now, argument) ? arguments : arguments.SetItem(path[at], now);
    }

    // The argument with what is at the rest of the way changed: itself, where the way ends here.
    private static Argument Into(Argument argument, string[] path, int at, Func<Selector, Selector> change)
    {
        if (at == path.Length)
        {
            return argument is Selector selector ? change(selector) : argument;
        }

        switch (argument)
        {
            case Call call:
            {
                var inner = With(call.Arguments, path, at, change);
                return ReferenceEquals(inner, call.Arguments) ? call : call with { Arguments = inner };
            }

            case Selector { Steps: { } steps } selector when path[at] == "steps" && at + 2 < path.Length &&
                                                            int.TryParse(path[at + 1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var i) &&
                                                            i < steps.Steps.Count:
            {
                var held = steps.Steps[i].Arguments.FirstOrDefault(a => a.Key == path[at + 2]).Value;
                if (held is null)
                {
                    return argument;
                }

                var changed = Into(held, path, at + 3, change);
                return ReferenceEquals(changed, held) ? argument : selector.Following(a => ReferenceEquals(a, held) ? changed : a);
            }

            default:
                return argument;
        }
    }
}
