using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

public sealed partial class Inspector
{
    /// <summary>Deletes every node selected, asking first where others use them (the head's delete).</summary>
    public Action? DeleteSelected { get; set; }

    /// <summary>Copies every node selected, to paste together (the head's copy).</summary>
    public Action? CopySelected { get; set; }

    /// <summary>Wraps every node selected in a group, asking first where it says to (the head's Group these).</summary>
    public Action? GroupSelected { get; set; }

    /// <summary>
    /// With several selected (C15; D2 of docs/format-4.md, "Several selected"): how many, and which, the values below
    /// being the primary's (the one the view shows), but for those they all share (<see cref="Sharing"/>), shown once and
    /// written to all of them; and the commands that act on them all.
    /// </summary>
    private Control SeveralSelected(Node primary, IReadOnlyCollection<SharedValue> shared)
    {
        var ids = S.SelectedInOrder;
        var names = string.Join(", ", ids.Take(6).Select(i => S.Graph.Find(i)?.Node.Name ?? Tree.Label(S.Graph, i))) + (ids.Count > 6 ? $" and {ids.Count - 6} more" : "");
        var called = primary.Name ?? Tree.Label(S.Graph, primary.Id);
        var sharing = shared.Count == 0
            ? $"Below are {called}'s values, the one the view shows; an edit here is of {called} alone."
            : $"{Words([.. shared.Select(v => v.Parameter.DisplayName)])} {(shared.Count == 1 ? "is" : "are")} shared by all {ids.Count}: shown once, \"mixed\" where they differ, and a figure " +
              $"written there is written to all of them. The rest are {called}'s, the one the view shows, and an edit of them is of {called} alone.";
        var text = Ui.Text($"{ids.Count} nodes selected: {names}. {sharing} " +
                           $"Delete, Suppress, Duplicate, Copy, Cut, Group and moving act on them all.", Tokens.TextSmall, Tokens.Accent);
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
        Add($"Group {ids.Count}", "SeveralGroup", () => GroupSelected?.Invoke(), "Ctrl+G");
        Add("Just this one", "SeveralOne", () => _store.Dispatch(Selecting.One), "Esc");
        return new StackPanel { Spacing = Tokens.SpaceXs, Children = { text, buttons } };
    }

    private static string Words(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];

    /// <summary>
    /// A value every selected node shares (<see cref="Sharing"/>): a figure's box or a choice, shown once, its value where
    /// all hold the same and "mixed" where they differ (said in words beneath, which is its help), and what is typed or
    /// chosen written to all of them in one undo step. Only a figure is written to all: an expression or a name typed here
    /// is refused, saying so, as each would then be worked out from where it is.
    /// </summary>
    private Control SharedEditor(Node primary, SharedValue shared)
    {
        var p = shared.Parameter;
        var ids = S.SelectedInOrder;
        var note = Ui.Text(shared.Mixed ? $"Mixed: the {ids.Count} selected hold {Held(p, ids)}." : $"All {ids.Count} selected hold this.", Tokens.TextSmall, Tokens.Muted);
        note.TextWrapping = TextWrapping.Wrap;
        note.Name = $"Shared.{p.Name}";
        note.Note(); // the control's help: what each holds, where they differ
        if (p.Kind == ValueKind.Choice)
        {
            // Mixed, there is no current option: whichever is chosen, its default too, is written to all of them.
            var current = shared.Value is { Value: ChoiceValue held } ? p.Option(held.Choice) : null;
            var combo = new ComboBox
            {
                ItemsSource = p.Choices ?? [], SelectedItem = current, HorizontalAlignment = HorizontalAlignment.Stretch, Name = $"Edit.{p.Name}",
                PlaceholderText = shared.Mixed ? "mixed" : null,
            };
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedItem is ChoiceOption chosen && chosen != current)
                {
                    _store.Dispatch(s => Sharing.Set(s, Registry, ids, p.Name, new Literal(new ChoiceValue(chosen.Key))));
                }
            };
            return new StackPanel { Spacing = 2, Children = { combo, note } };
        }

        var shown = shared.Value is { } value ? Expressions.Write(S.Graph, primary.Id, value) : "";
        var box = new TextBox { Text = shown, Name = $"Edit.{p.Name}", MinWidth = 80, PlaceholderText = shared.Mixed ? "mixed" : "a figure, written to all of them" };
        var message = Ui.Text("", Tokens.TextSmall, Tokens.Error);
        message.TextWrapping = TextWrapping.Wrap;
        message.Name = $"Problem.{p.Name}";
        Editors.About(message, box);
        Editors.Say(message, null);
        Ui.OnCommit(box, () =>
        {
            if ((box.Text ?? "") == shown)
            {
                return; // left as it was shown: nothing written, no undo step
            }

            var parsed = Typing.Read(S.Graph, primary, p, box.Text ?? "");
            if (parsed.Argument is not Literal { Value: NumberValue } figure)
            {
                Editors.Say(message, parsed.Argument is null
                    ? $"\"{box.Text}\" can't be read: {parsed.Problem} Nothing was changed."
                    : $"\"{box.Text}\" is worked out, not a figure: only a figure is written to all {ids.Count} at once. Type a figure, or select one node to give it an expression.");
                return;
            }

            _store.Dispatch(s => Sharing.Set(s, Registry, ids, p.Name, figure));
        });
        return new StackPanel { Spacing = 2, Children = { box, note, message } };
    }

    // What each selected node holds of a parameter, in words: "10 mm, 12 mm and 20 mm", each once, in the selection's order.
    private string Held(Parameter p, IReadOnlyList<NodeId> ids)
    {
        var each = ids.Select(i => S.Graph.Find(i)?.Node.Arguments.GetValueOrDefault(p.Name) is { } a ? Expressions.Write(S.Graph, i, a)
                                   : p.Default is { } d ? Expressions.Write(S.Graph, i, new Literal(d)) : "nothing").Distinct().ToList();
        return Words(each);
    }
}
