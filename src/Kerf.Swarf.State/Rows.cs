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
    /// Every row the graph's nodes name: each Hole's size, written in or by default, and each option of a Choice node that
    /// drives one. Sizes typed by hand (<c>custom</c>) name none.
    /// </summary>
    public static IReadOnlySet<(TableKind Kind, string Key)> Named(Graph graph, Registry registry)
    {
        var named = new HashSet<(TableKind, string)>();
        foreach (var node in graph.EveryNode())
        {
            if (registry.Find(node.Operation) is not { } operation)
            {
                continue;
            }

            foreach (var p in operation.Parameters)
            {
                if (p.Table is not { } table)
                {
                    continue;
                }

                IEnumerable<string> keys = node.Arguments.GetValueOrDefault(p.Name) switch
                {
                    null => p.Default is ChoiceValue d ? [d.Choice] : [],
                    Literal { Value: ChoiceValue c } => [c.Choice],
                    NodeReference r when graph.Find(r.Node)?.Node is { Operation: BuiltIn.ChoiceNode } choice &&
                                         choice.Arguments.GetValueOrDefault("value") is Literal { Value: ChoiceValue { Of: { } of } } => of,
                    _ => [],
                };
                foreach (var key in keys.Where(k => p.Option(k) is null))
                {
                    named.Add((table, key));
                }
            }
        }

        return named;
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
