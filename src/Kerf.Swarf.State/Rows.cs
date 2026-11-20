using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// The rows of a document's tables (D18 of docs/format-4.md): which ones its nodes name, and copying a row in from the
/// app's table (Swarf's own and the maker's) when an edit first names it. A document reads only its own rows, so a file
/// means the same on every machine; the copy is made at the moment a size is chosen, and never again behind the maker's
/// back: a file opened with a row missing keeps its error until the maker adds the row or chooses again.
/// </summary>
public static class Rows
{
    /// <summary>
    /// Every row the graph's nodes name, followed to where each size is used: a Hole's size, written in or by default;
    /// each option of a Choice node that drives one; and a size given to a call of a function whose input reaches a
    /// Hole's size inside it (<c>fn.drill(size="M5")</c>), written in, by default, or by a Choice node. Sizes typed by
    /// hand (<c>custom</c>) name none.
    /// </summary>
    public static IReadOnlySet<(TableKind Kind, string Key)> Named(Graph graph, Registry registry)
    {
        var named = new HashSet<(TableKind, string)>();
        foreach (var node in graph.EveryNode())
        {
            if (Commands.OperationOf(graph, registry, node.Operation) is not { } operation)
            {
                continue;
            }

            foreach (var p in operation.Parameters)
            {
                if (Reached(graph, registry, node.Operation, p.Name) is not { Table: { } table } reads)
                {
                    continue;
                }

                IEnumerable<string> keys = node.Arguments.GetValueOrDefault(p.Name) switch
                {
                    null => p.Default is ChoiceValue d ? [d.Choice] : [],
                    Literal { Value: ChoiceValue c } => [c.Choice],
                    NodeReference r when graph.Find(r.Node)?.Node is { Operation: BuiltIn.ChoiceNode } choice &&
                                         choice.Arguments.GetValueOrDefault("value") is Literal { Value: ChoiceValue { Of: { } of } } => of,
                    // A function's own input: the calls name what it is given.
                    _ => [],
                };
                foreach (var key in keys.Where(k => reads.Option(k) is null))
                {
                    named.Add((table, key));
                }
            }
        }

        return named;
    }

    /// <summary>
    /// The parameter that reads a table which a node's parameter reaches (D18): the parameter itself where it reads one (a
    /// Hole's Size); for a call's input, the parameter inside the function that the input is given to, followed through
    /// calls within calls; null where none reads a table. Its <see cref="Parameter.Table"/> is the table, and its
    /// <see cref="Parameter.Choices"/> the options that aren't rows (<c>custom</c>).
    /// </summary>
    public static Parameter? Reached(Graph graph, Registry registry, string operation, string parameter) =>
        Reached(graph, registry, operation, parameter, []);

    private static Parameter? Reached(Graph graph, Registry registry, string operation, string parameter, HashSet<(string, string)> seen)
    {
        if (!seen.Add((operation, parameter)) || Commands.OperationOf(graph, registry, operation)?.Parameter(parameter) is not { } p)
        {
            return null;
        }

        if (p.Table is not null)
        {
            return p;
        }

        if (p.Kind != ValueKind.Choice || graph.Function(operation) is not { } function)
        {
            return null;
        }

        foreach (var node in Tree.Flatten(function.Body))
        {
            foreach (var (name, argument) in node.Arguments)
            {
                if (argument is Input input && input.Name == parameter && Reached(graph, registry, node.Operation, name, seen) is { } reached)
                {
                    return reached;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The key a node's choice has now, however it arrives (D15, D18): written in, by default, held by the Choice node it
    /// refers to, or, for a function's input inside the function, what the call the function is previewed with gives it
    /// (or the input's default, with no call); null where it can't be told (a node's output that isn't a Choice node's).
    /// So the inspector offers the row of the size a Hole has now, and adds the one it hasn't.
    /// </summary>
    public static string? Now(AppState s, Registry registry, NodeId id, string parameter) => Now(s, registry, id, parameter, 0);

    private static string? Now(AppState s, Registry registry, NodeId id, string parameter, int depth)
    {
        var graph = s.Graph;
        if (depth > 16 || graph.Find(id)?.Node is not { } node || Commands.OperationOf(graph, registry, node.Operation)?.Parameter(parameter) is not { } p)
        {
            return null;
        }

        switch (node.Arguments.GetValueOrDefault(parameter))
        {
            case null:
                return (p.Default as ChoiceValue)?.Choice;
            case Literal { Value: ChoiceValue c }:
                return c.Choice;
            case NodeReference r when graph.Find(r.Node)?.Node is { Operation: BuiltIn.ChoiceNode } choice:
                return Now(s, registry, choice.Id, "value", depth + 1);
            case Input input when Tree.FunctionOf(graph, id) is { } function:
                var call = Tree.PreviewCall(graph, function.Id, function.Id == s.Editing ? s.PreviewWith : null);
                return call is { } at ? Now(s, registry, at, input.Name, depth + 1)
                    : (function.Inputs.FirstOrDefault(i => i.Name == input.Name)?.DefaultValue as ChoiceValue)?.Choice;
            default:
                return null;
        }
    }

    /// <summary>What an edited row's source starts with (D18): "edited; was ISO 273 medium clearance; …".</summary>
    public const string Edited = "edited; was ";

    /// <summary>Whether two rows hold the same figures, whatever their sources say.</summary>
    public static bool SameFigures(TableRow a, TableRow b) =>
        a.Values.Count == b.Values.Count && a.Values.All(v => b.Values.TryGetValue(v.Key, out var o) && Literals.Same(v.Value, o));

    /// <summary>
    /// <paramref name="now"/>, a row edited from <paramref name="was"/>, with a source that is true of it (D18): where a
    /// figure changed and the source didn't, it says the row was edited and from what ("edited; was ISO 273 medium
    /// clearance; …"), so a standard is never claimed beside a figure that isn't the standard's. Said once: a row
    /// edited again keeps the first account. A source the edit gave anew is the maker's own words, and kept.
    /// </summary>
    public static TableRow Marked(TableRow was, TableRow now) =>
        now.Source != was.Source || SameFigures(was, now) ? now
        : now with { Source = was.Source.StartsWith(Edited, StringComparison.Ordinal) ? was.Source : Edited + was.Source };

    /// <summary>
    /// <paramref name="after"/> without the rows it has that <paramref name="before"/> hadn't and that nothing in it names:
    /// a row copied in on the way through several commands (a Hole made with its default size and then given another),
    /// which the document doesn't use. A row the document had stays, named or not: it may be the maker's own.
    /// </summary>
    public static Graph Unnamed(Graph before, Graph after, Registry registry)
    {
        var named = Named(after, registry);
        foreach (var table in after.Tables)
        {
            foreach (var row in table.Rows)
            {
                if (before.Row(table.Kind, row.Key) is null && !named.Contains((table.Kind, row.Key)))
                {
                    after = after.WithoutRow(table.Kind, row.Key);
                }
            }
        }

        return after;
    }

    /// <summary>
    /// <paramref name="after"/> with the rows it names that <paramref name="before"/> didn't copied in from the app's
    /// table, where the document hasn't a row of that key already and the app has one. A row the document has is never
    /// replaced: it may be the maker's own, changed on purpose.
    /// </summary>
    public static Graph CopiedIn(Graph before, Graph after, TableLibrary library, Registry registry)
    {
        var was = Named(before, registry);
        foreach (var (kind, key) in Named(after, registry).Where(n => !was.Contains(n)).OrderBy(n => n.Key, StringComparer.Ordinal))
        {
            if (after.Row(kind, key) is null && library.Row(kind, key) is { } row)
            {
                after = after.WithRow(kind, row);
            }
        }

        return after;
    }
}
