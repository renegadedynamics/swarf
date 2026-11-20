using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// A value typed into a number's box, read and kept as the inspector reads and keeps it (docs/expressions.md, decision 5;
/// D8 of docs/format-4.md): one path, so a dimension typed into its box in the view (C20) is read exactly as the
/// inspector reads the same text, keeping its unit as typed. Not a second parser: <see cref="Expressions.ParseField"/>.
/// </summary>
public static class Typing
{
    /// <summary>The kind of number a box takes: the parameter's, or a Number node's own kind; null for any.</summary>
    public static Dimension? FieldKind(Node node, Parameter p) =>
        p.Dimension ?? (node.Operation == "value.number" && p.Name == "value"
            ? BuiltIn.KindOfNumber((node.Arguments.GetValueOrDefault("kind") as Literal)?.Value is ChoiceValue k ? k.Choice : null)
            : null);

    /// <summary>What text typed into a node's number box reads as, seen from the node: a number with or without its unit
    /// (a bare length in the document's unit), a name it can see, or an expression; or why it can't be read.</summary>
    public static Expressions.Parsed Read(Graph graph, Node node, Parameter p, string text) =>
        Expressions.ParseField(graph, node.Id, text, FieldKind(node, p));

    /// <summary>What text typed for a number of a kind reads as, seen from a node: as a node's box of that kind reads it
    /// (sketch mode's sizes typed while drawing, for the dimensions that will hold them).</summary>
    public static Expressions.Parsed Read(Graph graph, NodeId from, Dimension kind, string text) =>
        Expressions.ParseField(graph, from, text, kind);

    /// <summary>Text typed into a parameter's box, kept: one undo step, or the state as it was if it reads as what's
    /// there already (compared as a value with its typed unit, never as text, which rounds: 0.0313 in isn't 0.03125 in).
    /// The problem, and the state unchanged, if it can't be read.</summary>
    public static (AppState State, string? Problem) Set(AppState s, Registry registry, NodeId id, string parameter, string text)
    {
        if (s.Graph.Find(id)?.Node is not { } node || registry.Find(node.Operation)?.Parameter(parameter) is not { } p)
        {
            return (s, "There's nothing there to type into: it may have been deleted.");
        }

        var parsed = Read(s.Graph, node, p, text);
        if (parsed.Argument is not { } typed)
        {
            return (s, parsed.Problem);
        }

        var current = node.Arguments.GetValueOrDefault(parameter);
        return (current is not null && Literals.Same(typed, current) ? s : Commands.SetArgument(s, id, parameter, typed, registry), null);
    }
}
