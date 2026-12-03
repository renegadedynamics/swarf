using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

/// <summary>The rest of the model's two states (E3 as the owner amended it, 1 December 2026; C17): drawn faded behind
/// what's worked on, or not drawn. Never "Shown": geometry that looks like the part but can't be clicked would confuse.</summary>
public enum RestState
{
    Ghosted,
    Hidden,
}

/// <summary>
/// The rest of the model behind the selected nodes, and the model behind a sketch in sketch mode, each Ghosted or Hidden
/// (E3, C17): its words, and why it can't be toggled now, one reason for the palette, the view's menu, the keys and the
/// bars alike.
/// </summary>
public static class RestOfTheModel
{
    /// <summary>The state's name, as the bars and the status line say it: colour is never the only cue.</summary>
    public static string Said(RestState state) => state == RestState.Ghosted ? "Ghosted" : "Hidden";

    /// <summary>The state that applies where the maker is: the sketch's own in sketch mode, else the rest of the model's.</summary>
    public static RestState Of(AppState s) =>
        (s.Sketching is null ? s.View.ModelBehind : s.View.ModelBehindSketch) ? RestState.Ghosted : RestState.Hidden;

    /// <summary>The state toggled where the maker is (Shift+G in every mode, G outside sketch mode): the sketch's own in
    /// sketch mode, never the rest of the model's, which sketch mode doesn't show.</summary>
    public static AppState Toggle(AppState s) => Commands.View(s, v => s.Sketching is null ? v with { ModelBehind = !v.ModelBehind } : v with { ModelBehindSketch = !v.ModelBehindSketch });

    /// <summary>Why there is no rest of the model to ghost or hide now, in the maker's words, or null where there is.</summary>
    public const string WholeModel =
        "The selection is the whole model, so there's no rest of the model to ghost or hide: select an earlier step to see the model behind it.";

    /// <summary>Why the toggle can't be used now (null where it can): in sketch mode, when nothing of the model is behind
    /// the sketch; else when there is no model, no step gives a part, or the selection is the whole model (nothing
    /// selected, the end selected or among those selected, or the end's shape what the selection shows, worked out from
    /// the state where <paramref name="shown"/> isn't given).</summary>
    public static string? Unavailable(AppState s, Shown? shown = null)
    {
        if (s.Sketching is { } m)
        {
            return SketchCommands.Behind(s, m.Node).Count == 0
                ? "Nothing of the model is behind this sketch (it isn't on a solid's face and has no model edges), so there's nothing to ghost or hide."
                : null;
        }

        if (Tree.Nodes(s) is not { Count: > 0 } nodes)
        {
            return "There's no model yet, so there's no rest of the model to ghost or hide.";
        }

        if (Shown.End(s, nodes) is not { } end)
        {
            return "No step gives a part yet, so there's no rest of the model to ghost or hide.";
        }

        return s.Selected is null || IsWhole(s, end.Id, shown ?? Shown.For(s)) ? WholeModel : null;
    }

    /// <summary>Whether the selection is the whole model: the end selected, or among several selected (everything not
    /// among them is the rest), or the end's shape what's shown for the selection.</summary>
    internal static bool IsWhole(AppState s, NodeId end, Shown? shown) =>
        s.Selected == end || s.Selection.Contains(end) || shown?.Node == end;
}
