using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

public sealed partial class GraphPanel
{
    // ----- Several nodes selected at once (C15, D2 of docs/format-4.md, "Several selected"; C26 for what is heard)

    /// <summary>What a press on a row does once it is let go without a drag: Ctrl+click (Cmd+click) adds the node or takes
    /// it out, Shift+click extends from the anchor, and a plain click on one of several selected selects it alone.</summary>
    private enum Click
    {
        Toggle,
        Extend,
        Alone,
    }

    // A press waiting to be let go, to change the selection then (a drag begun from it changes nothing of it).
    private (NodeId Node, Click Click)? _pending;

    // Whether rows' selection is told quietly in this build (several selected, or were in the last build).
    private bool _quietly;
    private bool _wasSeveral;

    /// <summary>A press let go without a drag: the selection changed as it asked. A Ctrl or Shift click on a node at another
    /// level than the selection starts a new selection there, and that is said.</summary>
    private void Clicked()
    {
        if (_pending is not { } pending)
        {
            return;
        }

        _pending = null;
        var s = _store.State;
        var elsewhere = pending.Click != Click.Alone && s.Selected is { } p && Selecting.LevelOf(s.Graph, p) is { } here &&
                        Selecting.LevelOf(s.Graph, pending.Node) is { } there && here != there;
        _store.Dispatch(st => pending.Click switch
        {
            Click.Toggle => Selecting.Toggle(st, pending.Node),
            Click.Extend => Selecting.Extend(st, pending.Node),
            _ => Commands.Select(st, pending.Node),
        });
        if (elsewhere && _store.State.Selected == pending.Node)
        {
            Announcer.Say(this, $"{Called(_store.State.Graph, pending.Node)} selected, alone: nodes selected together are side by side in one block, so a node in another starts a new selection.");
        }
    }

    /// <summary>
    /// What is heard as the selection changes to several, or among several (C26): once, in words, "3 nodes selected:
    /// plate, boss, hole", the primary named last; never once a row. One node selected is heard as it always was, by its
    /// row's selection.
    /// </summary>
    private void SaySelection(AppState before, AppState after)
    {
        if (before.Selection == after.Selection || _push is not null)
        {
            return;
        }

        // A fold that hid selected nodes is said by the head's banner, once (MainView), never here as well.
        if (!after.Selection.Several)
        {
            return;
        }

        var ids = after.SelectedInOrder;
        var names = string.Join(", ", ids.Take(6).Select(i => Called(after.Graph, i)));
        var more = ids.Count > 6 ? $" and {ids.Count - 6} more" : "";
        var shown = after.Selected is { } primary ? $"; showing {Called(after.Graph, primary)}" : "";
        Announcer.Say(this, $"{ids.Count} nodes selected: {names}{more}{shown}.");
    }

    /// <summary>
    /// Several held, side by side for the drag (D2, "Several selected"): as they are where they are so; else gathered
    /// round the row grabbed (Moves.Gather), what had to come between them held with them from then on, so the drag holds
    /// what it says it holds (the legend counts it). Null where they can't be gathered, its hint saying why.
    /// </summary>
    private (AppState Start, IReadOnlyList<NodeId> Held)? Gathered(AppState origin, NodeId node, IReadOnlyList<NodeId> wanted, NodeSelection selection)
    {
        if (Moves.SideBySide(origin.Graph, wanted))
        {
            return (origin, wanted);
        }

        var gathered = Moves.Gather(origin, node, wanted);
        if (gathered.Refused is { } refused)
        {
            Hint(refused);
            return null;
        }

        return (gathered.Unmoved ? origin : gathered.State with { Selection = selection, Expanded = origin.Expanded }, gathered.Gathered);
    }

    // What a gather put between the nodes selected, as the legend says it: ", and between them b".
    private string Between(IReadOnlyList<NodeId> held, IReadOnlyList<NodeId> wanted)
    {
        var extra = held.Where(h => !wanted.Contains(h)).ToList();
        return extra.Count == 0 ? "" : $", and between them {string.Join(", ", extra.Select(e => Called(Shown.Graph, e)))}";
    }

    private static string Called(Graph graph, NodeId id) => graph.Find(id)?.Node.Name ?? Tree.Label(graph, id);

    /// <summary>What a drag of one of several selected holds: with their runs (the plain move), or as they are
    /// (Ctrl+Shift), in their block's order; or null where the row grabbed isn't one of several selected.</summary>
    private static (IReadOnlyList<NodeId> Runs, IReadOnlyList<NodeId> Alone)? SelectionHeld(AppState s, NodeId grabbed)
    {
        if (!s.Selection.Several || !s.Selection.Contains(grabbed))
        {
            return null;
        }

        var alone = s.SelectedInOrder;
        return (Moves.WithRuns(s.Graph, alone), alone);
    }
}
