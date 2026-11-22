using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

public sealed partial class Inspector
{
    /// <summary>Deletes every node selected, asking first where others use them (the head's delete).</summary>
    public Action? DeleteSelected { get; set; }

    /// <summary>Copies every node selected, to paste together (the head's copy).</summary>
    public Action? CopySelected { get; set; }

    /// <summary>
    /// With several selected (C15; D2 of docs/format-4.md, "Several selected"): how many, and which, the values below
    /// being the primary's (the one the view shows), and the commands that act on them all. The values the selected
    /// nodes have in common aren't edited all at once: an edit here is of the primary alone, as the line says.
    /// </summary>
    private Control SeveralSelected(Node primary)
    {
        var ids = S.SelectedInOrder;
        var names = string.Join(", ", ids.Take(6).Select(i => S.Graph.Find(i)?.Node.Name ?? Tree.Label(S.Graph, i))) + (ids.Count > 6 ? $" and {ids.Count - 6} more" : "");
        var called = primary.Name ?? Tree.Label(S.Graph, primary.Id);
        var text = Ui.Text($"{ids.Count} nodes selected: {names}. Below are {called}'s values, the one the view shows; an edit here is of {called} alone. " +
                           $"Delete, Suppress, Duplicate, Copy, Cut and moving act on them all.", Tokens.TextSmall, Tokens.Accent);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "SeveralSelected";
        var anyOn = ids.Any(i => S.Graph.Find(i)?.Node.Suppressed == false);
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
        void Add(string label, string name, Action act, string? keys)
        {
            var button = Ui.Button(label, act);
            button.Name = name;
            button.Margin = new Avalonia.Thickness(0, 0, Tokens.SpaceS, Tokens.SpaceXs);
            if (keys is not null)
            {
                ToolTip.SetTip(button, Ui.Keys(keys));
            }

            buttons.Children.Add(button);
        }

        Add($"Delete {ids.Count}", "SeveralDelete", () => DeleteSelected?.Invoke(), "Delete");
        if (ids.All(i => HandingOn.CanSuppress(S.Graph, i)))
        {
            Add(anyOn ? $"Suppress {ids.Count}" : $"Switch {ids.Count} back on", "SeveralSuppress", () => _store.Dispatch(s => Commands.Suppress(s, s.SelectedInOrder, anyOn)), "Ctrl+E");
        }

        Add($"Duplicate {ids.Count}", "SeveralDuplicate", () => _store.Dispatch(s => Commands.Duplicate(s, Registry, s.SelectedInOrder)), "Ctrl+D");
        Add($"Copy {ids.Count}", "SeveralCopy", () => CopySelected?.Invoke(), "Ctrl+C");
        Add("Just this one", "SeveralOne", () => _store.Dispatch(Selecting.One), "Esc");
        return new StackPanel { Spacing = Tokens.SpaceXs, Children = { text, buttons } };
    }
}
