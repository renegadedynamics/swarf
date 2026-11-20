using Kerf.Swarf.Core.Graphs;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// The arguments written inside an argument (C7): an inline call's own arguments (an expression's operands, a
/// vector's numbers, a moved plane's plane), and a selector's shape, the one thing it refers to (D4 of
/// docs/format-4.md). Everything that follows references through a node's inputs (what uses what, a move, a delete, a
/// copy, a step taking another's place) goes through here, so a reference written inside a call or a selector is
/// found, and changed, exactly as one written straight into an input is. A path's root isn't one of these: a path is a
/// reference itself, and each reader says what it means by one.
/// </summary>
public static class Nested
{
    /// <summary>The arguments written directly inside one: a call's, or a selector's shape; none for anything else.</summary>
    public static IEnumerable<Argument> In(Argument argument) => argument switch
    {
        Call call => call.Arguments.Values,
        Selector selector => [selector.Of],
        _ => [],
    };

    /// <summary>Every argument of some, each before those written inside it, as deep as they go.</summary>
    public static IEnumerable<Argument> All(IEnumerable<Argument> arguments)
    {
        foreach (var argument in arguments)
        {
            yield return argument;
            foreach (var inner in All(In(argument)))
            {
                yield return inner;
            }
        }
    }

    /// <summary>An argument with each argument written directly inside it put through a function: the same object if
    /// none changes, so a caller can tell. A selector keeps its steps and what it selected when made.</summary>
    public static Argument With(Argument argument, Func<Argument, Argument> map)
    {
        switch (argument)
        {
            case Selector selector:
                var of = map(selector.Of);
                return ReferenceEquals(of, selector.Of) ? selector : selector with { Of = of };
            case Call call:
                var arguments = call.Arguments;
                foreach (var (name, inner) in call.Arguments)
                {
                    var now = map(inner);
                    if (!ReferenceEquals(now, inner))
                    {
                        arguments = arguments.SetItem(name, now);
                    }
                }

                return ReferenceEquals(arguments, call.Arguments) ? call : call with { Arguments = arguments };
            default:
                return argument;
        }
    }
}
