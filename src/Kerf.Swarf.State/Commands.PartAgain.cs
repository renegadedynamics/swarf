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
    /// <summary>The first answer's name, as the warning's button and the palette give it.</summary>
    public const string EditInPlaceTitle = "Edit it in place";

    /// <summary>The second answer's name.</summary>
    public const string KeepBothTitle = "Keep both, it's a copy";

    /// <summary>
    /// Edits a part in place: the run that ends at <paramref name="tip"/> (the part as first given, and each item working
    /// on the one before) becomes one item. The tip takes the part's slot in the List, and its name, so the List shows
    /// the part once, as changed, and a place in the List (<c>parts[1]</c>) or a name reaches it; the part as first given
    /// and the steps between move out to just before the outermost List or Group, the part named <c>bracket_drawn</c> as a
    /// step put in an item's place leaves it (<see cref="InItsPlace"/>), where the tip and anything else that used them by
    /// id still see them. Every reference is written again to reach what it reached before (C7), so nothing but the List,
    /// and what uses it whole, changes: a Cut by the bracket as drawn still cuts by it. One edit and one undo step, said.
    /// Refused, saying why, where the tip is no part again, or where something would lose sight of what it uses.
    /// </summary>
    public static AppState EditInPlace(AppState s, Registry registry, NodeId tip)
    {
        if (s.Graph.Find(tip) is null)
        {
            return s with { Refusal = "That node isn't in the graph." };
        }

        if (!PartAgain.Of(s.Graph, registry).TryGetValue(tip, out var run))
        {
            return s with { Refusal = $"{Handles.Called(s.Graph, tip)} isn't an earlier item's part again, so there is nothing to edit in place." };
        }

        var before = s.Graph;
        var list = before[run.List];
        var listName = Handles.Called(before, run.List);
        var outside = ItemOf(before, run.Root)!.Value;
        var root = before[run.Root];
        var part = Handles.Called(before, run.Root);
        var moving = run.Items.Take(run.Items.Count - 1).ToList();
        var movingSet = moving.Append(tip).ToHashSet();

        // Names where the moved nodes now live: the part as drawn is part_drawn, as InItsPlace names it, and the tip takes
        // the part's name; any step between keeps its own, where that is free there. Lists don't hold names of their own,
        // but a Group the List is in does, so a name is checked where it goes.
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

        var tipNode = before[tip];
        if (root.Name is { } rootName)
        {
            tipNode = tipNode.WithName(rootName);
            taken.Add(rootName);
        }

        var drawn = root.Name is { } called ? FreeName($"{called}_drawn") : null;
        var moved = moving.Select(id => id == run.Root ? root.WithName(drawn) : before[id].WithName(FreeName(before[id].Name))).ToList();

        // The run out of the List; the tip into the part's slot (every other item of the run comes after it there); then
        // the rest, in their order, just before the outermost List or Group.
        var slot = before.Find(run.Root)!.Index;
        var graph = before.RemoveAll(movingSet).InsertInto(list.Id, "items", slot, tipNode);
        foreach (var node in moved)
        {
            var around = graph.Find(outside)!;
            graph = around.Owners is [.., var (owner, block)] ? graph.InsertInto(owner.Id, block, around.Index, node)
                : around.Function is { } function ? graph.InsertIntoFunction(function.Id, around.Index, node)
                : graph.Insert(around.Index, node);
        }

        var (rewritten, lost) = References.Rewrite(before, graph);
        if (lost.Count > 0)
        {
            var uses = lost.Select(l => Handles.Called(before, l.Target)).Distinct().ToList();
            var users = lost.Select(l => Handles.Called(before, l.Node)).Distinct().ToList();
            return s with
            {
                Refusal = $"{Handles.Called(before, tip)} can't be edited in place: {string.Join(", ", users)} {(users.Count == 1 ? "uses" : "use")} " +
                          $"{string.Join(", ", uses)}, which {(users.Count == 1 ? "it" : "they")} couldn't see from where {(users.Count == 1 ? "it" : "they")} would go. " +
                          $"Keep both instead, or draw {part} outside {listName}.",
            };
        }

        var (changer, there) = (Handles.Called(before, tip), Handles.Called(before, outside));
        var between = moved.Count > 1 ? $", with {string.Join(", ", moved.Skip(1).Select(n => n.Name ?? Handles.Called(before, n.Id)))} after it" : "";
        var said = drawn is not null
            ? $"Edited in place: {listName} now holds {part} once, as {changer} changes it, and that item is called {part}. " +
              $"{part} as first given is now {drawn}, just before {there}{between}, and what used it still does."
            : $"Edited in place: {listName} now holds the part once, as {changer} changes it. " +
              $"As first given, it is now just before {there}{between}, and what used it still does.";
        return Edit(s, Names.OnDemand(rewritten, registry), tip, new Told { Said = said }) with { Selected = tip };
    }

    /// <summary>
    /// Duplicate's copies in a List, kept as copies where they work on an earlier item's part that wasn't copied with them
    /// (a copy of moved1, the bracket moved, beside it): a copy is what Duplicate makes, so it is never warned of as the part
    /// again (C8, the owner's ruling). A copy working on another copy made with it (a bracket and its Move, duplicated
    /// together) is that copy again, and is said as any item is.
    /// </summary>
    private static Graph KeptAsCopies(Graph graph, Registry registry, IReadOnlyCollection<NodeId> copies)
    {
        foreach (var id in copies)
        {
            if (PartAgain.Takes(graph, registry, id) is { } taken && !copies.Contains(taken))
            {
                graph = graph.Replace(graph[id] with { Copy = true });
            }
        }

        return graph;
    }

    /// <summary>
    /// Keeps a List's item as a copy (<see cref="Core.Graphs.Node.Copy"/>), or stops keeping it so: an item that is an
    /// earlier item's part again, meant to stand beside it (a second bracket, moved), so it is warned of no more. Nothing it
    /// computes changes, nor its C#. One edit and one undo step. Refused, saying why, for a node that is no item working on
    /// an earlier one's part (nothing to keep), or that is already so.
    /// </summary>
    public static AppState KeepAsCopy(AppState s, Registry registry, NodeId id, bool copy)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return s with { Refusal = "That node isn't in the graph." };
        }

        var name = Handles.Called(s.Graph, id);
        if (place.Node.Copy == copy)
        {
            return s with { Refusal = copy ? $"{name} is kept as a copy already." : $"{name} isn't kept as a copy." };
        }

        if (copy && PartAgain.Takes(s.Graph, registry, id) is null)
        {
            return s with { Refusal = $"{name} isn't an item of a List working on an earlier item's part, so there is no copy to keep: only such an item is warned of." };
        }

        return Edit(s, s.Graph.Replace(place.Node with { Copy = copy }), s.Selected);
    }
}
