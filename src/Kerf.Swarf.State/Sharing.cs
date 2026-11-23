using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// A value every selected node has (C15, several selected): a parameter of the same name and kind on each, a plain figure
/// or a choice, shown once by the inspector and written to all of them at once.
/// </summary>
/// <param name="Parameter">The primary's parameter.</param>
/// <param name="Value">What all of them hold, where they hold the same (a figure as typed, or a choice); null where they
/// differ ("mixed").</param>
public sealed record SharedValue(Parameter Parameter, Literal? Value)
{
    /// <summary>Whether the nodes hold different values.</summary>
    public bool Mixed => Value is null;
}

/// <summary>
/// The values several selected nodes share (C15, proposed 23 November 2026): a parameter every one of them has, by the
/// same name and of the same kind (a number of the same dimension, or a choice of the same options), that each uses as it
/// is set, and that each holds as a plain figure or a choice, written in or left at its default. Three Boxes' Height, two
/// Extrudes' Distance, a Hole's and a Fillet's nothing. Left out, on purpose: a value worked out (an expression, a name, a
/// node's result), which a figure written over would quietly take away; a choice driven by a Choice node or read from a
/// table (a Hole's Size), whose rows differ by kind; a vector, a plane, a selection, a file and text; and a sketch's own
/// geometry, written only through its drawing.
/// </summary>
public static class Sharing
{
    /// <summary>The values the selected nodes share, in the primary's order of parameters; none with one selected.</summary>
    public static IReadOnlyList<SharedValue> Of(AppState s, Registry registry)
    {
        var ids = s.SelectedInOrder;
        if (ids.Count < 2 || s.SelectedNode is not { } primary || ids.Any(i => s.Graph.Find(i) is not { } place || InSketch(place)))
        {
            return [];
        }

        var nodes = ids.Select(i => s.Graph[i]).ToList();
        var operations = nodes.Select(n => Commands.OperationOf(s.Graph, registry, n.Operation)).ToList();
        if (Commands.OperationOf(s.Graph, registry, primary.Operation) is not { } own || operations.Any(o => o is null))
        {
            return [];
        }

        var shared = new List<SharedValue>();
        foreach (var p in own.Parameters)
        {
            var each = nodes.Select((n, k) => (Node: n, Parameter: operations[k]!.Parameter(p.Name), Operation: operations[k]!)).ToList();
            if (!Shareable(p) || each.Any(e => e.Parameter is not { } q || !Alike(p, q) || !e.Operation.Uses(q, e.Node.Arguments)))
            {
                continue;
            }

            var values = each.Select(e => Plain(e.Parameter!, e.Node.Arguments.GetValueOrDefault(p.Name))).ToList();
            if (values.Any(v => v is null))
            {
                continue; // one of them worked out (an expression, a name): not a plain figure to write over
            }

            // Alike by value, not by how each was typed: 1 in and 25.4 mm are one length, shown as the first holds it.
            shared.Add(new SharedValue(p, values.Skip(1).All(v => Equals(v!.Value, values[0]!.Value)) ? values[0] : null));
        }

        return shared;
    }

    /// <summary>
    /// Writes one value to a parameter of every node given (a value they share, <see cref="Of"/>), as one undo step. Refused
    /// whole, saying why, where one of them hasn't that parameter as a plain figure or choice of the same kind.
    /// </summary>
    public static AppState Set(AppState s, Registry registry, IReadOnlyList<NodeId> ids, string parameter, Literal value)
    {
        var changed = new List<Node>();
        foreach (var id in ids)
        {
            if (s.Graph.Find(id) is not { } place || InSketch(place) || Commands.OperationOf(s.Graph, registry, place.Node.Operation)?.Parameter(parameter) is not { } p ||
                !Shareable(p) || Plain(p, place.Node.Arguments.GetValueOrDefault(parameter)) is null || p.Kind == ValueKind.Choice && p.Check(value.Value) is not null)
            {
                var name = s.Graph.Find(id) is null ? "a node no longer in the graph" : Telling.Name(s.Graph, id);
                return s with { Refusal = $"Nothing was changed: {name} hasn't {parameter} as a figure or a choice to write over, so the {ids.Count} nodes can't all be given it." };
            }

            if (!Literals.Same(Plain(p, place.Node.Arguments.GetValueOrDefault(parameter))!, value))
            {
                changed.Add(place.Node.WithArgument(parameter, value));
            }
        }

        return changed.Count == 0 ? s : Commands.Shared(s, registry, changed);
    }

    private static bool InSketch(NodePlace place) => place.Owners.Any(o => o.Owner.Operation == Flow.Sketch);

    // A figure or a choice of a fixed set: what can be written over.
    private static bool Shareable(Parameter p) =>
        p.Kind == ValueKind.Number && !p.Condition || p.Kind == ValueKind.Choice && p.Table is null && p.Choices is { Count: > 0 };

    // The same name, kind and dimension, and for a choice the same options.
    private static bool Alike(Parameter a, Parameter b) =>
        a.Kind == b.Kind && Shareable(b) && (a.Kind != ValueKind.Number || a.Dimension == b.Dimension) &&
        (a.Kind != ValueKind.Choice || (a.Choices ?? []).Select(c => c.Key).SequenceEqual((b.Choices ?? []).Select(c => c.Key)));

    // What a parameter holds as a literal: the figure or choice written in, or its default; null where it is worked out.
    private static Literal? Plain(Parameter p, Argument? argument) => argument switch
    {
        null => p.Default is { } d ? new Literal(d) : null,
        Literal { Value: NumberValue or ChoiceValue } literal => literal,
        _ => null,
    };
}
