using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// A problem in words, in the order a maker reads it wherever it's shown (the inspector, a node's tooltip, the problems
/// list, a copy for a bug report): the message, what to try, the places (named by Kerf, or only given, said so), Kerf's
/// own words under a "Kerf:" label, and for a "not run", what it waits on. The assistants' and the command line's
/// wording (NodeText, AssistantTools) is theirs and unchanged.
/// </summary>
public static class ProblemText
{
    /// <summary>How a node is called in a problem: its name, with where it is ("round, node 2"), or where it is alone.</summary>
    public static string NodeName(Graph graph, NodeId id) =>
        graph.Find(id) is { Node.Name: { } name } ? $"{name} ({Tree.Label(graph, id)})" : Tree.Label(graph, id);

    /// <summary>A node's name alone where it has one, else where it is: what a "not run" says it waits on.</summary>
    public static string Short(Graph graph, NodeId id) => graph.Find(id)?.Node.Name ?? Tree.Label(graph, id);

    /// <summary>
    /// The heading over a group of places: what Kerf named reads as where it failed (or what it warns of); what was only
    /// given reads as that, and that Kerf didn't say which, so a given edge is never taken for the one at fault.
    /// </summary>
    public static string Heading(PlaceSource source, ProblemKind kind) => (source, kind) switch
    {
        (PlaceSource.Named, ProblemKind.Error) => "Where Kerf says it failed",
        (PlaceSource.Named, _) => "What Kerf warns of",
        (_, ProblemKind.Error) => "What it was given (Kerf didn't say which of these failed)",
        _ => "What it was given (Kerf didn't say which)",
    };

    /// <summary>The node a failure waits on, by name, or null for anything but a "not run" whose cause is found.</summary>
    public static string? WaitingOn(AppState s, NodeId node) =>
        s.ResultOf(node) is ErrorValue { IsNotRun: true } && Problems.RootOf(s, node) is { } root && root != node ? Short(s.Graph, root) : null;

    /// <summary>A failure in full, as text: for a node's tooltip and for copying into a report.</summary>
    public static string Of(AppState s, NodeId node, ErrorValue e)
    {
        // A node not run says what it waits on by name: the input its message names may only have not run either.
        var cause = WaitingOn(s, node);
        var lines = new List<string> { cause is null ? e.Message : $"Not run: waits on {cause}." };
        Explain(lines, e.Try, e.Where, e.Detail, e.DetailCountsGiven, ProblemKind.Error);
        if (cause is not null)
        {
            lines.Add($"{cause} failed, and nothing after a failure runs until it's fixed.");
        }

        lines.Add($"({e.Code})");
        return string.Join('\n', lines.Concat(e.Warnings.Select(w => "\n" + Of(w))));
    }

    /// <summary>A warning in full, as text.</summary>
    public static string Of(Notice w)
    {
        var lines = new List<string> { (w.Grave ? NodeText.GraveLabel + ": " : "") + NodeText.Counted(w.Message, w.Count) };
        Explain(lines, w.Try, w.Where, w.Detail, false, ProblemKind.Warning);
        lines.Add($"({w.Code})");
        return string.Join('\n', lines);
    }

    private static void Explain(List<string> lines, string? tryThis, IReadOnlyList<Place> where, string? detail, bool countsGiven, ProblemKind kind)
    {
        if (tryThis is not null)
        {
            lines.Add($"Try: {tryThis}");
        }

        foreach (var group in Problems.Ordered(where).GroupBy(p => p.Source))
        {
            var places = group.ToList();
            lines.Add($"{Heading(group.Key, kind)}: {NodeText.Places(places)}.");
        }

        if (!string.IsNullOrWhiteSpace(detail))
        {
            lines.Add($"{NodeText.DetailLabel(countsGiven)}: {detail}");
        }
    }
}
