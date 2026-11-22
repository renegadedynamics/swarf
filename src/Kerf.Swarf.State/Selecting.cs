using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

/// <summary>
/// Selecting several nodes at once (C15; the roadmap's phase 3, "several nodes selected at once"; D2 of
/// docs/format-4.md, "Several selected"). The selection is the state's <see cref="AppState.Selection"/>: siblings, all
/// in one block (or all among the top nodes, or one function's body), because every command on several (delete,
/// suppress, duplicate, copy, move) is defined on siblings; one of them the primary, which the view shows and the
/// inspector edits. A click in another level starts a new selection there. These are the only commands that make a
/// selection of more than one; every other command that selects selects one node (<see cref="Commands.Select"/>), and
/// an edit keeps the selection, dropping what is gone (<see cref="Kept"/>).
/// </summary>
public static class Selecting
{
    /// <summary>Where a node is, as far as selecting together goes: the function it is in, and the block that holds it
    /// (none at the top). Two nodes may be selected together only where these are the same.</summary>
    public readonly record struct Level(string? Function, NodeId? Owner, string? Block);

    /// <summary>The level of a node in a graph, or null if it isn't there.</summary>
    public static Level? LevelOf(Graph graph, NodeId id) => graph.Find(id) is { } place ? LevelOf(place) : null;

    private static Level LevelOf(NodePlace place) =>
        place.Owners.Count > 0 ? new Level(place.Function?.Id, place.Owners[^1].Owner.Id, place.Owners[^1].Block) : new Level(place.Function?.Id, null, null);

    /// <summary>The nodes selected, in their block's order (an empty list with nothing selected).</summary>
    public static IReadOnlyList<NodeId> InOrder(AppState s)
    {
        if (s.Selected is not { } primary || s.Graph.Find(primary) is not { } place)
        {
            return [];
        }

        if (!s.Selection.Several)
        {
            return [primary];
        }

        var set = s.Selection.Nodes;
        return [.. place.Nodes.Select(n => n.Id).Where(set.Contains)];
    }

    /// <summary>
    /// A selection kept through a change of graph (an edit, undo, redo, a reload, an assistant's edit): the nodes that
    /// are still there, at the primary's level and in the function being edited. The primary is kept if it is still
    /// there; else the last that is, in their block's order; else <paramref name="fallback"/> alone, as one node always
    /// was. One node selected keeps exactly the rule it always had.
    /// </summary>
    public static NodeSelection Kept(Graph graph, NodeSelection selection, string? editing, Func<NodeId?> fallback)
    {
        if (!selection.Several)
        {
            return NodeSelection.Of(selection.Primary is { } p && graph.Find(p) is { } at && at.Function?.Id == editing ? p : fallback());
        }

        var primary = selection.Primary is { } q && graph.Find(q) is { } found && found.Function?.Id == editing ? found : null;
        if (primary is null)
        {
            // The last of those still there, in its block's order: what the maker sees at the bottom of the selection.
            var survivors = selection.Nodes.Select(n => graph.Find(n)).OfType<NodePlace>().Where(p => p.Function?.Id == editing).ToList();
            if (survivors.Count == 0)
            {
                return NodeSelection.Of(fallback());
            }

            // Grouped by level, the level with most kept wins; within it the last.
            primary = survivors.GroupBy(LevelOf).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.ToString(), StringComparer.Ordinal).First().MaxBy(p => p.Index)!;
        }

        var level = LevelOf(primary);
        var kept = selection.Nodes.Where(n => graph.Find(n) is { } p && p.Function?.Id == editing && LevelOf(p) == level).ToList();
        var anchor = selection.Anchor is { } a && graph.Find(a) is { } ap && LevelOf(ap) == level ? a : primary.Node.Id;
        return NodeSelection.Of(primary.Node.Id, anchor, kept);
    }

    /// <summary>
    /// Ctrl+click (Cmd+click on a Mac): adds a node to the selection, or takes it out. Added, it becomes the primary and
    /// the anchor. Taken out, the primary moves to the nearest node still selected; the only node selected stays so (a
    /// selection is emptied by selecting another, never by Ctrl). A node at another level than the selection starts a new
    /// selection, of it alone.
    /// </summary>
    public static AppState Toggle(AppState s, NodeId id)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return s;
        }

        if (!SameLevel(s, place))
        {
            return Commands.Select(s, id);
        }

        if (!s.Selection.Contains(id))
        {
            return Apply(s, NodeSelection.Of(id, id, s.Selection.Nodes.Append(id)));
        }

        if (!s.Selection.Several)
        {
            return s;
        }

        var left = s.Selection.Nodes.Where(n => n != id).ToList();
        var primary = s.Selected == id ? Nearest(place, left) : s.Selected!.Value;
        return Apply(s, NodeSelection.Of(primary, id, left));
    }

    /// <summary>
    /// Shift+click: every node from the anchor to this one, in their block, selected, and only those; this one the
    /// primary, the anchor kept, so another Shift+click extends from the same place. A node at another level starts a new
    /// selection, of it alone.
    /// </summary>
    public static AppState Extend(AppState s, NodeId id)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return s;
        }

        if (!SameLevel(s, place) || s.Selection.Anchor is not { } anchor || s.Graph.Find(anchor) is not { } from || LevelOf(from) != LevelOf(place))
        {
            return Commands.Select(s, id);
        }

        var (low, high) = (Math.Min(from.Index, place.Index), Math.Max(from.Index, place.Index));
        return Apply(s, NodeSelection.Of(id, anchor, place.Nodes.Skip(low).Take(high - low + 1).Select(n => n.Id)));
    }

    /// <summary>
    /// Shift+Up and Shift+Down: the selection extended from the anchor to the node above or below the primary among its
    /// siblings (not into a block, nor out of one: a selection is of siblings), as Shift+click on that node would. At
    /// the first or last of its block, nothing changes. With nothing selected, as Up or Down.
    /// </summary>
    public static AppState ExtendBy(AppState s, int by)
    {
        if (s.Selected is not { } primary || s.Graph.Find(primary) is not { } place)
        {
            return Commands.SelectBy(s, by);
        }

        var to = place.Index + Math.Sign(by);
        return to < 0 || to >= place.Nodes.Count ? s : Extend(s, place.Nodes[to].Id);
    }

    /// <summary>
    /// Ctrl+A (Cmd+A) in the graph: every node at the selection's level (the block the primary is in; the top nodes, or
    /// the function being edited, with nothing selected), the primary kept. A box being typed in keeps Ctrl+A for its
    /// own text (<c>Ui.Keeps</c>).
    /// </summary>
    public static AppState All(AppState s)
    {
        var nodes = s.Selected is { } p && s.Graph.Find(p) is { } place ? place.Nodes : Tree.Nodes(s);
        if (nodes.Count == 0)
        {
            return s;
        }

        var primary = s.Selected is { } q && s.Graph.Find(q) is not null ? q : nodes[^1].Id;
        return Apply(s, NodeSelection.Of(primary, s.Selection.Anchor ?? primary, nodes.Select(n => n.Id)));
    }

    /// <summary>Esc with several selected: the primary alone, as before the others were added. Nothing with one.</summary>
    public static AppState One(AppState s) => s.Selection.Several ? s with { Selection = NodeSelection.Of(s.Selected) } : s;

    /// <summary>Several nodes selected at once, by id (the assistants' and tests' way in): siblings only, refused,
    /// saying why, where they aren't, or where one isn't in the graph. The primary is the last given.</summary>
    public static AppState Nodes(AppState s, IReadOnlyList<NodeId> ids)
    {
        if (ids.Count == 0)
        {
            return s;
        }

        if (ids.Any(i => s.Graph.Find(i) is null))
        {
            return s with { Refusal = "Those nodes can't be selected together: one of them isn't in the graph." };
        }

        var levels = ids.Select(i => LevelOf(s.Graph, i)).Distinct().Count();
        if (levels > 1)
        {
            return s with { Refusal = "Those nodes can't be selected together: nodes selected together are side by side in one block (or all at the top), since every command on several works on siblings." };
        }

        var primary = ids[^1];
        return ids.Count == 1 ? Commands.Select(s, primary) : Apply(s, NodeSelection.Of(primary, ids[0], ids));
    }

    // Whether a node is at the selection's level (or nothing is selected).
    private static bool SameLevel(AppState s, NodePlace place) =>
        s.Selected is not { } p || s.Graph.Find(p) is not { } at || LevelOf(at) == LevelOf(place);

    // Of the nodes left, the one nearest to where a node is in its block; the one above it on a tie.
    private static NodeId Nearest(NodePlace place, IReadOnlyCollection<NodeId> left)
    {
        var set = left.ToHashSet();
        for (var d = 1; d < place.Nodes.Count; d++)
        {
            if (place.Index - d >= 0 && set.Contains(place.Nodes[place.Index - d].Id))
            {
                return place.Nodes[place.Index - d].Id;
            }

            if (place.Index + d < place.Nodes.Count && set.Contains(place.Nodes[place.Index + d].Id))
            {
                return place.Nodes[place.Index + d].Id;
            }
        }

        return left.First();
    }

    /// <summary>A selection made the state's: where the primary changes, as selecting it would change the rest (picks
    /// let go, choosing left, sketch mode kept only for its sketch, focus kept only round it), then the set.</summary>
    private static AppState Apply(AppState s, NodeSelection next)
    {
        if (next == s.Selection)
        {
            return s;
        }

        var moved = next.Primary != s.Selected ? Commands.Select(s with { Selection = NodeSelection.Of(s.Selected) }, next.Primary) : s;
        return moved with { Selection = next };
    }
}
