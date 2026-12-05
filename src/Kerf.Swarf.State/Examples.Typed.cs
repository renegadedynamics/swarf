using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

public static partial class Examples
{
    // What marks a typed expression's text in a literal until the graph is whole (Read, below): no text a maker can type
    // starts with it, so no example's real text is ever taken for one.
    private const string TypedMark = "\u0001typed:";

    /// <summary>
    /// An expression as a maker types it in the inspector (<c>gridfinity.pitch * units_wide - gridfinity.clearance</c>),
    /// held as text until the whole graph is made, then read by <see cref="Expressions.Parse"/> from the node it is for, as
    /// the app reads what is typed: so an example's sums are the very trees typing them gives, and its code reads as the
    /// graph does. The unit is what the parameter takes (a length, unless said); null for a Number node's value or a
    /// condition, which take any.
    /// </summary>
    private static Literal Typed(string text, Dimension? unit = Dimension.Length) =>
        new(new TextValue(TypedMark + (unit is { } u ? ((int)u).ToString(System.Globalization.CultureInfo.InvariantCulture) : "*") + ":" + text));

    /// <summary>A plain number typed: a count.</summary>
    private static Literal Count(string text) => Typed(text, Dimension.None);

    /// <summary>
    /// Every typed expression in a graph, in its nodes and its functions' bodies and inside what they write (a vector's
    /// parts, a plane's distance), read from its own node. One that doesn't read is Swarf's own mistake in the example, so
    /// it throws, saying which and why: an example never opens with text where a number should be.
    /// </summary>
    private static Graph Read(Graph graph)
    {
        var read = graph;
        foreach (var node in graph.EveryNode().ToList())
        {
            var arguments = node.Arguments;
            foreach (var (name, argument) in node.Arguments)
            {
                var now = Reading(argument);
                if (!ReferenceEquals(now, argument))
                {
                    arguments = arguments.SetItem(name, now);
                }
            }

            if (!ReferenceEquals(arguments, node.Arguments))
            {
                read = read.Replace(read.EveryNode().First(n => n.Id == node.Id) with { Arguments = arguments });
            }

            Argument Reading(Argument argument)
            {
                if (argument is Literal { Value: TextValue { Text: var text } } && text.StartsWith(TypedMark, StringComparison.Ordinal))
                {
                    var rest = text[TypedMark.Length..];
                    var colon = rest.IndexOf(':', StringComparison.Ordinal);
                    Dimension? unit = rest[..colon] == "*" ? null : (Dimension)int.Parse(rest[..colon], System.Globalization.CultureInfo.InvariantCulture);
                    var typed = rest[(colon + 1)..];
                    var parsed = Expressions.Parse(read, node.Id, typed, unit);
                    return parsed.Argument ?? throw new InvalidOperationException(
                        $"The example's \"{typed}\" (node {node.Name ?? node.Operation}) doesn't read: {parsed.Problem}");
                }

                return Nested.With(argument, Reading);
            }
        }

        return read;
    }
}
