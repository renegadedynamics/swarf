using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

/// <summary>
/// Which nodes were expanded, remembered between runs (C8, folding; 0.2.0's later list). Not in the file, which holds
/// the program, not how it's looked at: in the maker's preferences, as one list of expanded nodes' ids, the most recent
/// first. Node ids are random and never shared between graphs, so one list serves every graph without knowing which
/// file is which, on the desktop and in the browser alike; a graph opens with those of its nodes that are in it.
/// </summary>
public static class Folding
{
    /// <summary>The preference it's kept under.</summary>
    public const string Key = "expanded";

    /// <summary>How many ids are kept: enough for many graphs' worth, small enough to be a preference.</summary>
    public const int Kept = 500;

    /// <summary>The nodes of this graph (its functions' too) that were expanded when it was last looked at.</summary>
    public static IReadOnlySet<NodeId> Remembered(string? stored, Graph graph)
    {
        if (string.IsNullOrEmpty(stored))
        {
            return new HashSet<NodeId>();
        }

        var withBlocks = graph.EveryNode().Where(n => n.Blocks.Count > 0).Select(n => n.Id.Value).ToHashSet(StringComparer.Ordinal);
        return Ids(stored).Where(withBlocks.Contains).Select(id => new NodeId(id)).ToHashSet();
    }

    /// <summary>The list again, with this graph's expanded nodes first and its collapsed ones gone; other graphs' ids
    /// are kept, after, up to <see cref="Kept"/>.</summary>
    public static string Remember(string? stored, Graph graph, IReadOnlySet<NodeId> expanded)
    {
        var mine = graph.EveryNode().Select(n => n.Id.Value).ToHashSet(StringComparer.Ordinal);
        var open = graph.EveryNode().Where(n => expanded.Contains(n.Id)).Select(n => n.Id.Value);
        var others = Ids(stored).Where(id => !mine.Contains(id));
        return string.Join(' ', open.Concat(others).Distinct(StringComparer.Ordinal).Take(Kept));
    }

    private static IEnumerable<string> Ids(string? stored) => (stored ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
