using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Graphs;

/// <summary>
/// An item of a List that is an earlier item's part again (C8, the owner's ruling of 24 November 2026). Every node of a
/// List is an item, so a later item that works on an earlier one (a Move of the bracket, a Fillet of it, a Cut from it)
/// puts the part in the model twice: as it was, and as changed. That is rarely what was meant (moving one part of a
/// two-part model left three bodies, with nothing said), so it is warned of, on the later item, naming the part and both
/// items; and it is sometimes meant (a second bracket, moved), so the maker can keep both as a copy, and the warning goes.
/// <para>
/// <b>The same part again</b> is an item whose <b>base</b> (<see cref="HandingOn.BaseOf"/>: the input whose shape its result
/// carries on, as a delete and a suppress read it) is a plain reference to an earlier item of the same List. Not the same
/// part again: an item that uses an earlier one any other way (a Cut's or a Join's tool, the face a Place against goes
/// against, a sketch on its face, a measurement or an expression of it), since what it makes is another part; an item
/// whose purpose is to copy (<see cref="Operation.Copies"/>: a Mirror, a Pattern); an item the maker kept as a copy
/// (<see cref="Node.Copy"/>, which Duplicate gives the copy it makes in a List); an item that is suppressed; and a path
/// into an earlier item (a group's named node), which needn't be the part the List shows.
/// </para>
/// <para>
/// A run of items each working on the one before (the bracket, rotated, then moved) is one part shown three times, so it
/// is said once, on the last of the run (its <b>tip</b>), naming every item of it, and edited in place as one.
/// </para>
/// </summary>
public static class PartAgain
{
    /// <summary>The warning's code.</summary>
    public const string Code = "swarf.part-again";

    /// <summary>One run of a List's items that are one part again: the List, and the items, the part as first given
    /// (the <b>root</b>) first and the item warned of (the <b>tip</b>) last, each working on the one before it.</summary>
    public sealed record Run(NodeId List, IReadOnlyList<NodeId> Items)
    {
        public NodeId Root => Items[0];

        public NodeId Tip => Items[^1];
    }

    /// <summary>Every run in the graph and its functions' bodies, by its tip. Worked out once for each graph.</summary>
    public static IReadOnlyDictionary<NodeId, Run> Of(Graph graph, Registry registry)
    {
        var found = Found.GetValue(graph, g => new Runs(registry, Find(g, registry)));
        return ReferenceEquals(found.Registry, registry) ? found.ByTip : Find(graph, registry);
    }

    private sealed record Runs(Registry Registry, IReadOnlyDictionary<NodeId, Run> ByTip);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Graph, Runs> Found = new();

    /// <summary>The run a node is part of, the tip's own or one it is an earlier item of; null where it is in none.</summary>
    public static Run? Holding(Graph graph, Registry registry, NodeId id) => Of(graph, registry).Values.FirstOrDefault(r => r.Items.Contains(id));

    /// <summary>The earlier item of its List whose part a node works on, by the rule above, leaving aside whether it is
    /// kept as a copy (what keeping it as one answers); null where it is none.</summary>
    public static NodeId? Takes(Graph graph, Registry registry, NodeId id) =>
        graph.Find(id) is { Owners: [.., (var owner, "items")] } place && owner.Operation == Flow.List &&
        Taken(graph, registry, [.. place.Nodes.Select(n => n.Id == id ? n with { Copy = false } : n)], place.Index) is { } at
            ? place.Nodes[at].Id
            : null;

    private static Dictionary<NodeId, Run> Find(Graph graph, Registry registry)
    {
        var runs = new Dictionary<NodeId, Run>();
        foreach (var list in graph.EveryNode().Where(n => n.Operation == Flow.List))
        {
            if (list.Block("items")?.Nodes is not { Count: > 1 } items)
            {
                continue;
            }

            // Which earlier item each item is the part of again, by place; then the tips, those no later item takes.
            var takes = new int?[items.Count];
            for (var j = 1; j < items.Count; j++)
            {
                takes[j] = Taken(graph, registry, items, j);
            }

            var taken = takes.OfType<int>().ToHashSet();
            for (var j = 1; j < items.Count; j++)
            {
                if (takes[j] is null || taken.Contains(j))
                {
                    continue;
                }

                var run = new List<NodeId>();
                for (int? at = j; at is { } k; at = takes[k])
                {
                    run.Insert(0, items[k].Id);
                }

                runs[items[j].Id] = new Run(list.Id, run);
            }
        }

        return runs;
    }

    // The place of the earlier item whose part the item at this place is again, or null.
    private static int? Taken(Graph graph, Registry registry, IReadOnlyList<Node> items, int index)
    {
        var item = items[index];
        if (item.Copy || item.Suppressed || HandingOn.OperationOf(graph, registry, item.Operation) is not { Copies: false } ||
            HandingOn.BaseOf(graph, registry, item) is not (_, NodeReference { Node: var taken }))
        {
            return null;
        }

        for (var i = 0; i < index; i++)
        {
            if (items[i].Id == taken)
            {
                // A reference image is never part of the model (D20), so nothing is shown twice by working on it.
                return HandingOn.HandsNothingOn(registry.Find, items[i], null) ? null : i;
            }
        }

        return null;
    }

    /// <summary>
    /// The warning on a run's tip: the part, how many times it appears in the List and as which items ("bracket appears
    /// twice in parts: as item 1, and as item 2, moved1, a Move of it."), why that is so, and the two answers. Items are
    /// numbered from 1, as the graph shows them ("node 3, items 2").
    /// </summary>
    public static Notice Warning(Graph graph, Registry registry, Run run)
    {
        var list = graph.Find(run.List)!.Node;
        var items = list.Block("items")!.Nodes;
        int Position(NodeId id)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Id == id)
                {
                    return i + 1;
                }
            }

            return 0;
        }

        string Kind(Node node) => HandingOn.OperationOf(graph, registry, node.Operation)?.DisplayName ?? "step";
        string A(string word) => "AEIOU".Contains(word[0], StringComparison.Ordinal) ? "an" : "a";
        string Called(Node node, string article) => node.Name ?? $"{article} {Kind(node)}";

        var root = graph[run.Root];
        var said = new List<string> { $"as item {Position(run.Root)}" };
        for (var k = 1; k < run.Items.Count; k++)
        {
            var node = graph[run.Items[k]];
            var of = k == 1 ? "it" : Called(graph[run.Items[k - 1]], "the");
            var kind = Kind(node);
            said.Add($"{(k == run.Items.Count - 1 ? "and " : "")}as item {Position(node.Id)}, {(node.Name is { } name ? $"{name}, " : "")}{A(kind)} {kind} of {of}");
        }

        var (part, tip) = (Called(root, "the"), Called(graph[run.Tip], "the"));
        var times = run.Items.Count == 2 ? "twice" : $"{run.Items.Count} times";
        return new Notice(Code, $"{Called(root, "The")} appears {times} in {list.Name ?? "the List"}: {string.Join(", ", said)}. " +
                                $"Every node of a List is an item, so the model has {(run.Items.Count == 2 ? "both" : "all of them")}.")
        {
            Try = $"Edit it in place, if {tip} is meant to change {part}: {part} then appears once, as changed. " +
                  $"Or keep both, if {tip} is meant to be another one: it is then kept as a copy.",
        };
    }
}
