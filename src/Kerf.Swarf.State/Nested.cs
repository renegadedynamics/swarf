using Kerf.Swarf.Core.Graphs;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// The arguments written inside an argument (C7): an inline call's own arguments (an expression's operands, a
/// vector's numbers, a moved plane's plane), and a selector's whole contents: its shape (D4 of docs/format-4.md) and
/// every argument its steps hold (D5: which group a step takes may be a number node or a loop's pass, and a made-by
/// step will name a node). Everything that follows references through a node's inputs (what uses what, the check
/// that a node uses only nodes before it, a rename, a move, a delete, a copy, a step taking another's place) goes
/// through here, so a reference written inside a call or a selector is found, and changed, exactly as one written
/// straight into an input is. A path's root isn't one of these: a path is a reference itself, and each reader says
/// what it means by one.
/// </summary>
public static class Nested
{
    /// <summary>The arguments written directly inside one: a call's, or a selector's shape and what its steps hold;
    /// none for anything else.</summary>
    public static IEnumerable<Argument> In(Argument argument) => argument switch
    {
        Call call => call.Arguments.Values,
        Selector selector => selector.Arguments,
        ArgumentList list => list.Items,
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

    /// <summary>
    /// An argument with each argument written directly inside it put through a function: the same object if none
    /// changes, so a caller can tell. A selector stays the same selector, its references followed: it keeps its rule,
    /// what it selected when made, and what it is owed (<see cref="Selector.Following"/>).
    /// </summary>
    /// <param name="argument">The argument.</param>
    /// <param name="map">What each argument inside it becomes.</param>
    /// <param name="takingPlace">Whether this is a step taking another's place (D2, rule 3): the one traversal that
    /// leaves alone a node a selector's step names for what it made (D5's made-by), which still means that maker.</param>
    public static Argument With(Argument argument, Func<Argument, Argument> map, bool takingPlace = false)
    {
        switch (argument)
        {
            case Selector selector:
                return selector.Following(map, takingPlace);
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
            case ArgumentList list:
                var items = list.Items;
                for (var i = 0; i < list.Items.Count; i++)
                {
                    var now = map(list.Items[i]);
                    if (!ReferenceEquals(now, list.Items[i]))
                    {
                        items = items.SetItem(i, now);
                    }
                }

                return ReferenceEquals(items, list.Items) ? list : new ArgumentList(items);
            default:
                return argument;
        }
    }
}
