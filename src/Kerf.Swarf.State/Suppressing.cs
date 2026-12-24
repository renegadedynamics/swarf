using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// Suppressing a node (D2 of docs/format-4.md, "Suppress"): switching one step of the model off without deleting it, and
/// back on, with everything as it was. The node keeps every value it has; the model is worked out as a delete of it would
/// leave it (<see cref="HandingOn"/>, the one rule the two share), and what a delete would leave with nothing is
/// <b>off with</b> it, worked out by the evaluator, never stored (<see cref="OffValue"/>). An ordinary edit of the graph,
/// undone and redone as any is; nothing is held or refused for it.
/// </summary>
public static class Suppressing
{
    /// <summary>What a node that is off is, in a few words: "fillet1 is suppressed", "boss is off with sketch1".</summary>
    public static string Words(Graph graph, NodeId id, OffValue off) =>
        off.Root == id || graph.Find(id)?.Node.Suppressed == true
            ? $"{Telling.Name(graph, id)} is suppressed"
            : $"{Telling.Name(graph, id)} is off with {Telling.Name(graph, off.Root)}";

    /// <summary>What a node that is off is, for its row's state and for assistive technology: "suppressed", "off with
    /// sketch1"; null where it isn't off.</summary>
    public static string? State(AppState s, NodeId id) => State(s.Graph, id);

    /// <inheritdoc cref="State(AppState, NodeId)"/>
    public static string? State(Graph graph, NodeId id) =>
        !HandingOn.Offs(graph, Core.Operations.Registry.Default).TryGetValue(id, out var off) ? null
        : off.Root == id ? "suppressed"
        : $"off with {Telling.Name(graph, off.Root)}";

    /// <summary>The nodes that are suppressed, in the graph's order and then its functions' bodies'.</summary>
    public static IReadOnlyList<NodeId> Suppressed(Graph graph) => [.. HandingOn.Suppressed(graph).Select(n => n.Id)];

    /// <summary>The steps off with a suppressed one (<see cref="HandingOn.Offs"/>), in the graph's order and then its
    /// functions' bodies': not suppressed themselves, but left out because what they need is. A sketch's own nodes, off
    /// with their sketch, are its drawing, not steps, and aren't counted.</summary>
    public static IReadOnlyList<NodeId> OffWith(Graph graph)
    {
        var offs = HandingOn.Offs(graph, Core.Operations.Registry.Default);
        return [.. graph.EveryNode().Where(n => offs.TryGetValue(n.Id, out var off) && off.Root != n.Id && HandingOn.CanSuppress(graph, n.Id)).Select(n => n.Id)];
    }

    /// <summary>
    /// What is said wherever the model leaves Swarf (an export, the C# export, <c>check</c>): how many nodes are
    /// suppressed and which, so a model with steps off is never taken for the whole of it. Null when none is.
    /// </summary>
    public static string? Said(Graph graph) => HandingOn.Said(graph, id => Telling.Name(graph, id))?.Message;

    /// <summary>The C# export of the model as Swarf shows it, each node that is off left out, saying in a comment at the
    /// top which were suppressed, by the names the graph shows.</summary>
    public static string CSharp(AppState s, string className, Core.Operations.Registry registry) =>
        Core.Export.CSharpExport.Export(s.Graph, className, registry, [.. Suppressed(s.Graph).Select(id => Telling.Name(s.Graph, id))],
            Worked(s));

    /// <summary>What is said with that where the model wasn't worked out, so its colours may not all be the model's; null where it was.</summary>
    public static string? Uncoloured(AppState s) =>
        Core.Export.CSharpExport.Uncoloured(s.Graph, Worked(s)) is { Count: > 0 } parts
            ? $"The model wasn't worked out when it was written, so the shapes in {Core.Values.AssemblyValue.Listed(parts)} have the colours of their own assemblies, which may not be those shown. Export again once it is." : null;

    private static IReadOnlyDictionary<NodeId, Value>? Worked(AppState s) => ReferenceEquals(s.ResultsOf, s.Graph) ? s.Results : null;
}
