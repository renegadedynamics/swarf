namespace Kerf.Swarf.Core.Graphs;

/// <summary>The kinds of work an edit does in walking a graph, counted by <see cref="Work"/>.</summary>
public enum WorkKind
{
    /// <summary>A node looked for (<see cref="Graph.Find"/>, and so <see cref="Graph.Contains"/> and the indexer).</summary>
    Finds,

    /// <summary>A node visited walking the tree to find one, or to build a graph's lookup.</summary>
    Walked,

    /// <summary>A graph's lookup built.</summary>
    Lookups,

    /// <summary>A node listed as one another can see (what a node sees, one at a time), or a block looked into to tell.</summary>
    Listed,

    /// <summary>A link of a chain followed, or a step looked at, asking what passes a node over.</summary>
    Followed,

    /// <summary>A block round a node looked into by the file's check, to tell what the node can see.</summary>
    Checked,
}

/// <summary>
/// The work the walks of a graph do, counted on each thread: for the tests that check an edit does work in proportion
/// to its graph, by count rather than by the clock, so that a walk for every node, made for every node, fails them the
/// day it comes back. Counted by thread, so that work elsewhere (the evaluator's, another test's) doesn't count. A count
/// costs an add to a number of the thread's own.
/// </summary>
public static class Work
{
    [ThreadStatic]
    private static long[]? s_counts;

    /// <summary>How much of a kind of work has been done on this thread.</summary>
    public static long Of(WorkKind kind) => s_counts?[(int)kind] ?? 0;

    /// <summary>Counts work done on this thread.</summary>
    public static void Add(WorkKind kind, long count = 1) => (s_counts ??= new long[Enum.GetValues<WorkKind>().Length])[(int)kind] += count;
}
