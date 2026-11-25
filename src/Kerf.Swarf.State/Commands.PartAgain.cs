using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.State;

/// <summary>
/// The two answers to an item of a List that is an earlier item's part again (<see cref="PartAgain"/>; C8, the owner's
/// ruling of 24 November 2026): edit it in place, so the part appears once, as changed; or keep both, the later item kept
/// as a copy. Each one edit and one undo step.
/// </summary>
public static partial class Commands
{
    /// <summary>The first answer's name, as the warning's button gives it.</summary>
    public const string EditInPlaceTitle = "Edit it in place";

    /// <summary>The second answer's name.</summary>
    public const string KeepBothTitle = "Keep both, it's a copy";

    /// <summary>
    /// Edits a part in place: the run that ends at <paramref name="tip"/> (the part as first given, and each item carrying
    /// the one before on) becomes one item, the tip, named as the part was. The part as first given and the steps between
    /// move out of the List, the part named <c>bracket_drawn</c> as a step put in an item's place leaves it
    /// (<see cref="InItsPlace"/>). Where it can, the tip takes the part's slot, so the List keeps its order; where from
    /// there it couldn't see what it uses (a Cut by an item between them), it keeps its own slot. They go just before the
    /// innermost List or Group round the run from which everything still sees what it uses. Every reference is written
    /// again to reach what it reached before (C7), so nothing but the List, and what uses it whole, changes: a Cut by the
    /// bracket as drawn still cuts by it. One edit and one undo step, said. Refused, saying why, where the tip is no part
    /// again, or where no such place keeps every reference.
    /// </summary>
    public static AppState EditInPlace(AppState s, Registry registry, NodeId tip)
    {
        if (s.Graph.Find(tip) is null)
        {
            return s with { Refusal = "That node isn't in the graph." };
        }

        if (PartAgain.RunOf(s.Graph, registry, tip) is not { } run)
        {
            return s with { Refusal = InABody(s.Graph, tip) ?? $"{Handles.Called(s.Graph, tip)} isn't an earlier item's part again, so there is nothing to edit in place." };
        }

        var before = s.Graph;
        // Where the moved nodes may go: before the List itself, then before each List or Group holding it, inner first; but
        // never into a List's items, where every node is an item and the part would be shown again.
        var holders = new List<NodeId> { run.List };
        while (before.Find(holders[^1]) is { Owners: [.., (var owner, _)] } && owner.Operation is Flow.List or Flow.Group)
        {
            holders.Add(owner.Id);
        }

        var outsides = holders.Where(h => before.Find(h) is not { Owners: [.., (var owner, "items")] } || owner.Operation != Flow.List).ToList();

        IReadOnlyList<(NodeId Node, NodeId Target)> lost = [];
        foreach (var outside in outsides)
        {
            foreach (var inSlot in new[] { true, false })
            {
                var (graph, drawn, moved) = InPlace(before, run, outside, inSlot);
                (graph, lost) = References.Rewrite(before, graph);
                if (lost.Count == 0)
                {
                    return Edit(s, Names.OnDemand(graph, registry), tip, new Told { Said = InPlaceSaid(before, run, outside, inSlot, drawn, moved) }) with { Selected = tip };
                }
            }
        }

        var uses = lost.Select(l => Handles.Called(before, l.Target)).Distinct().ToList();
        var users = lost.Select(l => Handles.Called(before, l.Node)).Distinct().ToList();
        return s with
        {
            Refusal = $"{Handles.Called(before, tip)} can't be edited in place: {string.Join(", ", users)} {(users.Count == 1 ? "uses" : "use")} " +
                      $"{string.Join(", ", uses)}, which {(users.Count == 1 ? "it" : "they")} couldn't see from anywhere {(users.Count == 1 ? "it" : "they")} could go. " +
                      $"Keep both instead, or draw {Handles.Called(before, run.Root)} outside {Handles.Called(before, run.List)}.",
        };
    }

    // Why a call's warning is answered in its function's body, not on the call: the answer changes every call of it.
    private static string? InABody(Graph graph, NodeId id) =>
        graph.Find(id)?.Node is { } node && node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal) && graph.Function(node.Operation) is { } f
            ? $"{Handles.Called(graph, id)} is a call of {f.Name}: the part twice is in {f.Name}'s body. Open {f.Name} (edit the function) and answer it " +
              $"there, on the item it is said on, as the answer changes every call of {f.Name}."
            : null;

    // One way to edit a run in place: the run's earlier items out to just before `outside`, in their order, the part as
    // drawn renamed; the tip named as the part was, in the part's slot or its own.
    private static (Graph Graph, string? Drawn, IReadOnlyList<Node> Moved) InPlace(Graph before, PartAgain.Run run, NodeId outside, bool inSlot)
    {
        var root = before[run.Root];
        var moving = run.Items.Take(run.Items.Count - 1).ToList();
        var movingSet = run.Items.ToHashSet();
        // Names where the moved nodes now live (Lists hold no names of their own; a Group does), the tip taking the part's.
        var taken = before.NameNeighbours(outside).Where(n => !movingSet.Contains(n.Id)).Select(n => n.Name).OfType<string>()
                          .ToHashSet(StringComparer.OrdinalIgnoreCase);
        string? FreeName(string? name)
        {
            if (name is null)
            {
                return null;
            }

            var free = name;
            for (var n = 2; taken.Contains(free); n++)
            {
                free = $"{name}{n}";
            }

            taken.Add(free);
            return free;
        }

        var tipNode = before[run.Tip];
        if (root.Name is { } rootName)
        {
            tipNode = tipNode.WithName(rootName);
            taken.Add(rootName);
        }

        var drawn = root.Name is { } called ? FreeName($"{called}_drawn") : null;
        var moved = moving.Select(id => id == run.Root ? root.WithName(drawn) : before[id].WithName(FreeName(before[id].Name))).ToList();
        Graph graph;
        if (inSlot)
        {
            graph = before.RemoveAll(movingSet).InsertInto(run.List, "items", before.Find(run.Root)!.Index, tipNode);
        }
        else
        {
            graph = before.RemoveAll(moving).Replace(tipNode);
        }

        foreach (var node in moved)
        {
            var around = graph.Find(outside)!;
            graph = around.Owners is [.., var (owner, block)] ? graph.InsertInto(owner.Id, block, around.Index, node)
                : around.Function is { } function ? graph.InsertIntoFunction(function.Id, around.Index, node)
                : graph.Insert(around.Index, node);
        }

        return (graph, drawn, moved);
    }

    private static string InPlaceSaid(Graph before, PartAgain.Run run, NodeId outside, bool inSlot, string? drawn, IReadOnlyList<Node> moved)
    {
        var (listName, part, changer, there) = (Handles.Called(before, run.List), Handles.Called(before, run.Root), Handles.Called(before, run.Tip), Handles.Called(before, outside));
        var between = moved.Count > 1 ? $", with {string.Join(", ", moved.Skip(1).Select(n => n.Name ?? Handles.Called(before, n.Id)))} after it" : "";
        var where = inSlot ? "in its place" : $"where {changer} was, as from {part}'s place it couldn't see what it uses";
        var named = drawn is not null ? $", and that item is called {part}" : "";
        var first = drawn is not null ? $"{part} as first given is now {drawn}" : "The part as first given is now";
        return $"Edited in place: {listName} now holds {(drawn is null ? "the part" : part)} once, as {changer} changes it, {where}{named}. " +
               $"{first} just before {there}{between}. Nothing else uses anything different.";
    }

    /// <summary>
    /// Duplicate's and Paste's copies in a List, kept as copies of their originals (<see cref="Node.CopyOf"/>) where each
    /// carries on an earlier item's part and the original, an item of the same List, carries that same part on: a copy
    /// beside what it copies is never warned of as the part again (C8, the owner's ruling). The mark lapses, and the copy is
    /// warned of, once the original is no longer there or no longer carries that part on. A copy carrying another copy
    /// made with it on (a bracket and its Move, duplicated together) is that copy again, and is said as any item is.
    /// </summary>
    private static Graph KeptAsCopies(Graph graph, Registry registry, IReadOnlyDictionary<NodeId, NodeId> originalOf)
    {
        foreach (var (copy, original) in originalOf)
        {
            if (graph.Find(copy) is not null && PartAgain.Takes(graph, registry, copy) is { } taken && !originalOf.ContainsKey(taken))
            {
                var marked = graph.Replace(graph[copy] with { CopyOf = original });
                if (PartAgain.MarkHolds(marked, registry, copy))
                {
                    graph = marked;
                }
            }
        }

        return graph;
    }

    /// <summary>
    /// Keeps a List's item as a copy of the part it carries on (<see cref="Node.CopyOf"/>), or stops keeping it so: an item
    /// that is an earlier item's part again, meant to stand beside it (a second bracket, moved), so it is warned of no more
    /// while that is so. Nothing it computes changes, nor its C#. One edit and one undo step. Refused, saying why, for a
    /// node that is no such item (nothing to keep), or whose mark already holds; a mark that has lapsed is answered afresh.
    /// </summary>
    public static AppState KeepAsCopy(AppState s, Registry registry, NodeId id, bool copy)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return s with { Refusal = "That node isn't in the graph." };
        }

        var name = Handles.Called(s.Graph, id);
        if (!copy)
        {
            return place.Node.Copy ? Edit(s, s.Graph.Replace(place.Node with { CopyOf = null }), s.Selected) : s with { Refusal = $"{name} isn't kept as a copy." };
        }

        if (PartAgain.MarkHolds(s.Graph, registry, id))
        {
            return s with { Refusal = $"{name} is kept as a copy already." };
        }

        if (PartAgain.Takes(s.Graph, registry, id) is not { } taken)
        {
            if (InABody(s.Graph, id) is { } there)
            {
                return s with { Refusal = there };
            }

            return s with { Refusal = $"{name} isn't an item of a List carrying an earlier item's part on, so there is no copy to keep: only such an item is warned of." };
        }

        return Edit(s, s.Graph.Replace(place.Node with { CopyOf = taken }), s.Selected);
    }
}
