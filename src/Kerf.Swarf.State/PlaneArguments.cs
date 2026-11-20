using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// Plane and axis arguments in the app (D10 of docs/format-4.md): taken apart into what they start from and how far
/// along the normal they are moved, put together again, and said in words, for the inspector's editors, the graph's
/// text and the assistants' tools. A plane moved along its normal is an inline <c>plane.offset</c>; anything else is a
/// standard plane, a node, or a face's selector, as written.
/// </summary>
public static class PlaneArguments
{
    /// <summary>The operation that moves a plane along its normal.</summary>
    public const string Offset = "plane.offset";

    /// <summary>The input through which an operation's plane comes from a face, where it has one: a Place's plane, an
    /// offset plane's plane, a plane of a face's face. What a target is filled from follows it back to the solid (C22).</summary>
    public static string? Through(string operation) => operation switch
    {
        "sketch.place" or Offset => "plane",
        "plane.of-face" => "face",
        _ => null,
    };

    /// <summary>A plane argument as what it starts from and the distance it is moved along its normal (null for none).</summary>
    public static (Argument? Base, Argument? Distance) Split(Argument? argument) =>
        argument is Call { Operation: Offset } c && c.Arguments.TryGetValue("plane", out var start)
            ? (start, c.Arguments.GetValueOrDefault("distance"))
            : (argument, null);

    /// <summary>A plane argument from what it starts from and a distance: the start itself where the distance is none or
    /// nought, so a plane moved by nothing stays as it was written.</summary>
    public static Argument Join(Argument start, Argument? distance) =>
        distance is null || distance is Literal { Value: NumberValue { Number: 0 } }
            ? start
            : new Call(Offset, 1, Node.Args(("plane", start), ("distance", distance)));

    /// <summary>Whether an argument is a selector, directly or as a plane moved along its normal: where the inspector's
    /// steps and the picks change it.</summary>
    public static Call? SelectorIn(Argument? argument) =>
        Split(argument).Base is Call c && Selectors.OfOperation(c.Operation) is not null ? c : null;

    /// <summary>The argument with the selector in it replaced, keeping any distance it is moved by.</summary>
    public static Argument WithSelector(Argument? argument, Call selector) =>
        Split(argument) is ({ } start, var distance) && start is Call c && Selectors.OfOperation(c.Operation) is not null && distance is not null
            ? Join(selector, distance)
            : selector;

    /// <summary>
    /// A plane or an axis as the assistants' text and the graph's row write it (D19): <c>XY</c>, <c>XY + 5 mm</c>,
    /// <c>Z</c>, a node's name, or a selector in words; null for an argument that isn't one of these.
    /// </summary>
    public static string? Text(Graph graph, Registry registry, NodeId? from, Argument argument, bool nameBefore)
    {
        if (Split(argument) is not ({ } start, { } distance) || argument is not Call)
        {
            return argument is Literal { Value: PlaneValue { Key: { } plane } } ? plane
                : argument is Literal { Value: AxisValue { Key: { } axis } } ? axis
                : null;
        }

        var written = Expressions.Write(graph, from, distance);
        var (sign, size) = written.StartsWith('-') && distance is Literal ? ("-", written[1..].TrimStart()) : ("+", written);
        if (size.Contains(' ', StringComparison.Ordinal) && distance is not Literal)
        {
            size = $"({size})"; // a sum is bracketed, so XY + (width / 2) can't be read otherwise
        }

        return $"{NodeText.Argument(graph, registry, from, start, nameBefore: nameBefore)} {sign} {size}";
    }

    /// <summary>
    /// A plane or an axis argument in a maker's words, for the inspector: "XY", "XY, 5 mm up", "XZ, 5 mm towards −Y",
    /// "the top face of plate, 2 mm out", "the axis of the cylinder face of bore", "along the straight edge of plate",
    /// or a node's name.
    /// </summary>
    public static string Words(Graph graph, Registry registry, NodeId from, Argument? argument, Parameter parameter)
    {
        var (start, distance) = Split(argument ?? (parameter.Default is { } d ? new Literal(d) : null));
        if (start is null)
        {
            return "none yet";
        }

        var axis = parameter.Kind == ValueKind.Axis;
        var said = start switch
        {
            Literal { Value: PlaneValue { Key: { } key } } => key,
            Literal { Value: AxisValue { Key: { } key } } => key,
            Call c when Selectors.OfOperation(c.Operation) is { } of => One(NodeText.Selector(graph, registry, from, c, nameBefore: true)) is var face
                ? axis ? of == Core.Selection.SelectorOf.Edges ? $"along {face}" : $"the axis of {face}" : face
                : "",
            _ => NodeText.Argument(graph, registry, from, start, parameter, nameBefore: true),
        };
        if (distance is null)
        {
            return said;
        }

        var value = Literals.Value(distance, registry) as NumberValue;
        var amount = value is null ? Expressions.Write(graph, from, distance) : graph.Settings.Show(value with { Number = Math.Abs(value.Number) });
        var forward = value is null || value.Number >= 0;
        var way = start switch
        {
            Literal { Value: PlaneValue { Key: "XY" } } => forward ? "up" : "down",
            Literal { Value: PlaneValue { Key: "XZ" } } => forward ? "towards −Y" : "towards +Y",
            Literal { Value: PlaneValue { Key: "YZ" } } => forward ? "towards +X" : "towards −X",
            Call c when Selectors.OfOperation(c.Operation) is not null => forward ? "out" : "in",
            _ => forward ? "along its normal" : "against its normal",
        };
        return value is null ? $"{said}, moved {amount} along its normal" : $"{said}, {amount} {way}";
    }

    // A selector's words as one face or edge, since a plane or an axis is one: "top faces of plate" is "the top face of
    // plate", "faces › cylinder of bore" "the cylinder face of bore", and "faces › the last along X of plate" "the face
    // (the last along X) of plate".
    private static string One(string selector)
    {
        foreach (var (many, one) in new[] { ("faces", "face"), ("edges", "edge") })
        {
            var at = selector.IndexOf(many, StringComparison.Ordinal);
            if (at < 0)
            {
                continue;
            }

            var (before, after) = (selector[..at], selector[(at + many.Length)..]);
            if (!after.StartsWith(" › ", StringComparison.Ordinal))
            {
                return "the " + before + one + after;
            }

            var of = after.LastIndexOf(" of ", StringComparison.Ordinal);
            var (steps, shape) = of < 0 ? (after[3..], "") : (after[3..of], after[of..]);
            return steps.Split(" › ") is [var single] && !single.Contains(' ', StringComparison.Ordinal)
                ? $"the {before}{single} {one}{shape}"
                : $"the {before}{one} ({steps.Replace(" › ", ", ", StringComparison.Ordinal)}){shape}";
        }

        return selector;
    }
}
