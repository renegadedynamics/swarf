using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App.Views;

/// <summary>The inspector's editors that need nothing of it: a field, a choice, a number and a vector.</summary>
internal static class Editors
{
    /// <summary>
    /// A parameter: its name, what it means in small text under the name, and its editor. The meaning is in view,
    /// rather than only in a tooltip on the name, which is hard to find and doesn't exist on touch (owner, 16 November
    /// 2026: the documentation in view when changing a parameter).
    /// </summary>
    internal static Control Field(string label, Control editor, string? tip)
    {
        // Under the name, before the editor: an editor can be tall (a selector's own fields), and help below it would
        // land far from the name it explains.
        var field = new StackPanel { Spacing = 2, Children = { Ui.Label(label) } };
        if (!string.IsNullOrEmpty(tip))
        {
            var help = Ui.Text(tip, Tokens.TextSmall, Tokens.Muted);
            help.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            help.Classes.Add("ParameterHelp");
            field.Children.Add(help);
        }

        field.Children.Add(editor);
        return field;
    }

    internal static ComboBox ChoiceEditor(Parameter p, Argument? argument, Action<Argument> set, string name)
    {
        var choices = p.Choices ?? [];
        var current = p.Option(argument is Literal { Value: ChoiceValue c } ? c.Choice : (p.Default as ChoiceValue)?.Choice);
        var combo = new ComboBox { ItemsSource = choices, SelectedItem = current, HorizontalAlignment = HorizontalAlignment.Stretch, Name = name };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is ChoiceOption chosen && chosen != current)
            {
                set(new Literal(new ChoiceValue(chosen.Key)));
            }
        };
        return combo;
    }

    internal static Control NumberEditor(Parameter p, NumberValue n, Action<NumberValue> set, string name)
    {
        var box = new TextBox { Text = NumberValue.Format(n.Number), Name = name, MinWidth = 80 };
        var unit = n.Dimension switch { Dimension.Length => "mm", Dimension.Angle => "°", _ => "" };
        box.InnerRightContent = Ui.Text(unit, Tokens.TextSmall, Tokens.Muted).Also(t => t.Margin = new Thickness(0, 0, Tokens.SpaceS, 0));
        var message = Ui.Text("", Tokens.TextSmall, Tokens.Error);
        message.TextWrapping = TextWrapping.Wrap;
        void Show(string? problem)
        {
            message.Text = problem ?? "";
            message.IsVisible = problem is not null;
        }

        Show(p.Check(n));
        Ui.OnCommit(box, () =>
        {
            if (!double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || !double.IsFinite(x))
            {
                Show($"\"{box.Text}\" isn't a number; {p.DisplayName} is still {n.Summary}.");
                return;
            }

            if (x != n.Number)
            {
                set(n with { Number = x });
            }
        });
        return new StackPanel { Spacing = 2, Children = { box, message } };
    }

    internal static Control VectorEditor(VectorValue v, Action<VectorValue> set, string name)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), ColumnSpacing = Tokens.SpaceXs };
        var boxes = new[] { v.X, v.Y, v.Z }.Select((c, i) => new TextBox
        {
            Text = NumberValue.Format(c), Name = $"Edit.{name}.{"xyz"[i]}",
            InnerLeftContent = Ui.Text("xyz"[i].ToString(), Tokens.TextSmall, Tokens.Muted).Also(t => t.Margin = new Thickness(Tokens.SpaceS, 0, 0, 0)),
        }).ToArray();
        for (var i = 0; i < 3; i++)
        {
            Grid.SetColumn(boxes[i], i);
            grid.Children.Add(boxes[i]);
            Ui.OnCommit(boxes[i], () =>
            {
                var values = boxes.Select(b => double.TryParse(b.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.IsFinite(x) ? x : (double?)null).ToArray();
                if (values.All(x => x is not null) && (values[0], values[1], values[2]) != (v.X, v.Y, v.Z))
                {
                    set(new VectorValue(values[0]!.Value, values[1]!.Value, values[2]!.Value));
                }
            });
        }

        return grid;
    }
}
