using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- What sketch mode holds across clicks, kept true of the sketch as it now is

    /// <summary>
    /// Sketch mode checked against its sketch after the graph changed under it (an undo or a redo, an edit from the
    /// inspector or an assistant): what it holds by Kerf's ids from before (what a tool has chosen, the points its clicks
    /// joined, what's selected, the dimension being typed over) is kept only where the same node is still there under that
    /// id, a point only where its entity still has it. A tool that loses what it was working on starts again, said in the
    /// bar, with the size typed for it; Mirror, left nothing to copy, goes back to selecting. Nothing is done when the
    /// sketch didn't change. Without this, the next click would ask Kerf for an entity that has gone, and Kerf throws.
    /// </summary>
    public static SketchMode? Kept(Graph before, Graph after, SketchMode? m)
    {
        if (m is null || ReferenceEquals(before, after) || before.Find(m.Node) is not { } was || after.Find(m.Node) is not { } now ||
            ReferenceEquals(was.Node, now.Node))
        {
            return m;
        }

        var had = SketchText.Ids(before, was.Node);
        var has = SketchText.Ids(after, now.Node);
        var kinds = SketchNodes.NodesOf(now.Node).ToDictionary(n => n.Id, n => SketchNodes.KindOf(n.Operation));

        // Whether an id (line1, a constraint's) or a point (line1.end) still names what it named.
        bool There(string reference)
        {
            var parts = reference.Split('.');
            if (!had.TryGetValue(parts[0], out var node) || !has.TryGetValue(parts[0], out var still) || node != still)
            {
                return false;
            }

            return parts.Length == 1 || (kinds.GetValueOrDefault(still), parts[1]) switch
            {
                ("line", "start" or "end") or ("arc", "start" or "end" or "center") or ("circle", "center") => true,
                _ => false,
            };
        }

        // A click's reference: the origin is always there; anything else as above.
        bool ClickThere(SketchClick c) => c.Reference is not { } r || c.Relation == "origin" || There(r);

        var gone = new List<string>();
        void Lost(string reference)
        {
            var entity = reference.Split('.')[0];
            if (!gone.Contains(entity, StringComparer.Ordinal))
            {
                gone.Add(entity);
            }
        }

        foreach (var c in m.Clicks.Where(c => !ClickThere(c)))
        {
            Lost(c.Reference!);
        }

        foreach (var id in m.Chosen.Where(id => !There(id)))
        {
            Lost(id);
        }

        var selected = m.Selected.Where(There).ToList();
        var editing = m.Editing is { } e && !There(e.Dimension) ? null : m.Editing;
        var kept = m with
        {
            Selected = selected.Count == m.Selected.Count ? m.Selected : selected,
            Editing = editing,
            ShowingFree = m.ShowingFree && selected.Count == m.Selected.Count,
        };
        if (gone.Count == 0)
        {
            return kept.Selected == m.Selected && kept.Editing == m.Editing ? m : kept;
        }

        var what = $"{And(gone)} {(gone.Count == 1 ? "is" : "are")} no longer in the sketch (undone, or changed elsewhere)";
        var chosen = m.Chosen.Where(There).ToList();
        if (m.Tool == SketchTool.Mirror && chosen.Count == 0)
        {
            return kept with
            {
                Tool = SketchTool.Select, Chosen = [], Clicks = [], Size = null, Held = [],
                Said = new SketchSaid($"Mirror stopped: {what}, and nothing else was chosen to mirror. Select what to mirror, then choose Mirror again.", Problem: false),
            };
        }

        if (m.Tool == SketchTool.Mirror)
        {
            return kept with
            {
                Chosen = chosen,
                Said = new SketchSaid($"Mirror goes on with the rest of what was chosen: {what}.", Problem: false),
            };
        }

        return kept with
        {
            Chosen = [], Clicks = [], Size = null, Held = [],
            Said = new SketchSaid($"{ToolName(m.Tool)} started again: {what}.", Problem: false),
        };
    }

    // A tool's name, as the bar and the palette call it.
    private static string ToolName(SketchTool tool) => tool switch
    {
        SketchTool.TangentArc => "Tangent arc",
        SketchTool.RoundedRectangle => "Rounded rectangle",
        SketchTool.ThreePointArc => "Three-point arc",
        SketchTool.CentreRectangle => "Centre rectangle",
        SketchTool.PatternLine => "Pattern in a line",
        SketchTool.PatternCircle => "Pattern round a circle",
        _ => tool.ToString(),
    };
}
