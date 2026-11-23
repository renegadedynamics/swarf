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
    public static IReadOnlySet<(TableKind Kind, string Key)> Named(Graph graph, Registry registry) => Named(graph, registry, graph.EveryNode());

    /// <summary>The rows these nodes of the graph name, as <see cref="Named(Graph, Registry)"/> finds them.</summary>
    public static IReadOnlySet<(TableKind Kind, string Key)> Named(Graph graph, Registry registry, IEnumerable<Node> nodes)
    {
        var named = new HashSet<(TableKind, string)>();
        foreach (var node in nodes)
        {
            if (Commands.OperationOf(graph, registry, node.Operation) is not { } operation)
            {
                continue;
            }

            foreach (var p in operation.Parameters)
            {
                // A size the node doesn't use names nothing: a threaded Hole's screw size, a plain Hole's thread.
                if (!operation.Uses(p, node.Arguments) || Reached(graph, registry, node.Operation, p.Name) is not { Table: { } table } reads)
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

    /// <summary>
    /// Pasted nodes and the rows they name (D18, as the review of F12 found): what is copied carries the rows its nodes
    /// name, so a size means on paste what it meant where it was copied. Where this document hasn't the row, the copied
    /// document's comes with them, as it was. Where this document has a row of that key with other figures, this
    /// document's stands, since a size means one thing in a document, and the difference is returned to be said, with the
    /// Holes pasted with that size written in, which can keep the copied figures as typed sizes
    /// (<see cref="KeepCopied"/>). A row the copied document hadn't either is left to the edit, which copies the app's.
    /// </summary>
    public static (Graph Graph, IReadOnlyList<RowDiffers> Differ) Brought(Graph graph, Registry registry, IReadOnlyCollection<NodeId> pasted, Graph from)
    {
        var nodes = graph.EveryNode().Where(n => pasted.Contains(n.Id)).ToList();
        var differ = new List<RowDiffers>();
        foreach (var (kind, key) in Named(graph, registry, nodes).OrderBy(n => n.Key, StringComparer.Ordinal))
        {
            if (from.Row(kind, key) is not { } copied)
            {
                continue;
            }

            if (graph.Row(kind, key) is not { } here)
            {
                graph = graph.WithRow(kind, copied);
            }
            else if (!SameFigures(here, copied))
            {
                var holes = nodes.Where(n => Commands.OperationOf(graph, registry, n.Operation)?.Parameters
                                                 .Any(p => p.Table == kind && n.Arguments.GetValueOrDefault(p.Name) is Literal { Value: ChoiceValue c } && c.Choice == key) == true)
                                 .Select(n => n.Id).ToList();
                differ.Add(new RowDiffers(kind, key, copied, holes));
            }
        }

        return (graph, differ);
    }

    /// <summary>
    /// The figures in which two rows of a key differ, as a message says them: "its clearance hole is 3.4 mm here and 3.6 mm
    /// in the copy". Lengths in the document's unit.
    /// </summary>
    public static string Differences(Graph graph, TableKind kind, TableRow here, TableRow copied) =>
        Telling.Listed([.. kind.Columns.Where(c => here.Values.TryGetValue(c.Key, out var a) && copied.Values.TryGetValue(c.Key, out var b) && !Literals.Same(a, b))
            .Select(c => $"its {c.Name.ToLowerInvariant()} is {Expressions.Number(here.Values[c.Key])} here and {Expressions.Number(copied.Values[c.Key])} in the copy")])
            .Replace(" or ", " and ", StringComparison.Ordinal);

    /// <summary>
    /// Keeps the copied figures for the pasted Holes of a size whose row here differs (<see cref="Brought"/>): each is given
    /// them as typed sizes (Custom), its hole's and its head's for the kind and fit it has now, one undo step. The
    /// document's row is unchanged: other holes of the size keep it.
    /// </summary>
    public static AppState KeepCopied(AppState s, Registry registry, RowDiffers differs)
    {
        var graph = s.Graph;
        foreach (var id in differs.Holes)
        {
            if (graph.Find(id)?.Node is not { } node || Commands.OperationOf(graph, registry, node.Operation)?.Parameters.FirstOrDefault(p => p.Table == differs.Kind) is not { } size ||
                node.Arguments.GetValueOrDefault(size.Name) is not Literal { Value: ChoiceValue c } || c.Choice != differs.Key)
            {
                continue; // changed since: left as it is now
            }

            var row = differs.Copied;
            if (differs.Kind == TableKind.Threads)
            {
                // A thread's own figures, typed: its major diameter and pitch.
                graph = graph.Replace(node.WithArgument(size.Name, new Literal(new ChoiceValue(TableKind.Custom)))
                                          .WithArgument("major", row.Values["major"]).WithArgument("pitch", row.Values["pitch"]));
                continue;
            }

            if (differs.Kind != TableKind.Screws)
            {
                continue; // an insert has no figures of its own to type: the document's row stands
            }

            var kind = Now(s, registry, id, "kind");
            var fit = Now(s, registry, id, "fit");
            node = node.WithArgument(size.Name, new Literal(new ChoiceValue(TableKind.Custom)))
                       .WithArgument("diameter", row.Values[fit == "tap" ? "tap" : "clearance"])
                       .WithArgument("head", row.Values[kind == "countersunk" ? "countersink" : "counterbore"])
                       .WithArgument("bore", row.Values["counterbore-depth"])
                       .WithArgument("angle", row.Values["countersink-angle"]);
            graph = graph.Replace(node);
        }

        var left = s.Told is { } told ? told with { Rows = [.. told.Rows.Where(r => r != differs)] } : null;
        var edited = Commands.Edit(s, graph, s.Selected, left);
        return left is { Any: true } ? edited : edited with { Told = null };
    }

    /// <summary>
    /// A key as typed, spelled as one already offered where it is one regardless of case (D15, D18: keys are stored and
    /// compared exactly, and only typing matches without regard to case): <paramref name="offered"/>, where given; else
    /// the document's rows, the app's (the maker's and Swarf's), and every option of the operations' choices. So
    /// <c>m3 of m3, m4</c> writes M3 of M3, M4. A key offered nowhere is kept as typed.
    /// </summary>
    public static string Spelled(Graph graph, TableLibrary library, Registry registry, string typed, IEnumerable<string>? offered = null)
    {
        var keys = offered ?? graph.Tables.SelectMany(t => t.Rows.Select(r => r.Key))
            .Concat(TableKind.All.SelectMany(k => library.Rows(k).Select(r => r.Key)))
            .Concat(registry.All.SelectMany(o => o.Parameters).SelectMany(p => p.Choices ?? []).Select(o => o.Key));
        return keys.FirstOrDefault(k => k == typed) ?? keys.FirstOrDefault(k => string.Equals(k, typed, StringComparison.OrdinalIgnoreCase)) ?? typed;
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
    /// <paramref name="after"/> without the unedited rows that <paramref name="before"/> named and it names no longer (D18,
    /// as decided in the review of F12): the M3 every new Hole copied in, its size changed since, or the hole deleted.
    /// Unedited means the row is Swarf's own, figure for figure and source: one the edit would copy in again the same,
    /// so nothing is lost, and undo brings it back with the edit. An edited row, or one of the maker's own, is the
    /// maker's work, and stays until the maker removes it (<see cref="Commands.RemoveRow"/>).
    /// </summary>
    public static Graph Dropped(Graph before, Graph after, Registry registry)
    {
        if (after.Tables.Count == 0)
        {
            return after;
        }

        var was = Named(before, registry);
        var now = Named(after, registry);
        foreach (var (kind, key) in was.Where(n => !now.Contains(n)))
        {
            if (after.Row(kind, key) is { } row && Equals(TableLibrary.Swarf.Row(kind, key), row))
            {
                after = after.WithoutRow(kind, key);
            }
        }

        return after;
    }

    /// <summary>The size a new Hole is first given, to suit the document's unit (D18): M3 in a metric document; in one in
    /// inches or feet, #8-32, the inch screw a maker reaches for most.</summary>
    public static string FirstSize(Settings settings) =>
        settings.Length == NumberUnit.Inch || settings.Length == NumberUnit.Foot ? "#8-32" : BuiltIn.FirstScrew;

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

/// <summary>
/// A size pasted into a document whose row of that key has other figures than the copied document's (D18): the
/// document's row stands, and this is said, with the copied row, and the pasted Holes that have the size written in,
/// which can keep the copied figures as typed sizes.
/// </summary>
public sealed record RowDiffers(TableKind Kind, string Key, TableRow Copied, IReadOnlyList<NodeId> Holes);

