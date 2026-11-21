using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.State;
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

    /// <summary>A red line under a box, for what it can't read: shown only while there is something to say.</summary>
    internal static TextBlock Problem(string name)
    {
        var message = Ui.Text("", Tokens.TextSmall, Tokens.Error);
        message.TextWrapping = TextWrapping.Wrap;
        message.Name = name;
        message.IsVisible = false;
        return message;
    }

    internal static void Say(TextBlock problem, string? text)
    {
        problem.Text = text ?? "";
        problem.IsVisible = text is not null;
    }

    /// <summary>
    /// A number for a parameter that takes any value (a switch's): a number, with its unit or a decimal comma, or an
    /// expression, read as the inspector's number boxes read them (D8 of docs/format-4.md). What it can't read is said,
    /// with what it still is; nothing is changed until it reads. <paramref name="set"/> gives why it couldn't be set, if it
    /// couldn't (a sketch's geometry that can't be stored now beside its model edges), which is said the same way.
    /// </summary>
    internal static Control NumberEditor(Graph graph, NodeId node, Parameter p, Literal n, Func<Argument, string?> set, string name)
    {
        var shown = Expressions.Number(n);
        var box = new TextBox { Text = shown, Name = name, MinWidth = 80 };
        var message = Problem($"Problem.{p.Name}");
        Say(message, p.Check(n.Value));
        Ui.OnCommit(box, () =>
        {
            if ((box.Text ?? "") == shown)
            {
                return; // left as shown: nothing to read again
            }

            var parsed = Expressions.ParseField(graph, node, box.Text ?? "", ((NumberValue)n.Value).Dimension);
            if (parsed.Argument is not { } typed)
            {
                Say(message, $"\"{box.Text}\" can't be read: {parsed.Problem} {p.DisplayName} is still {Expressions.Number(n)}.");
                return;
            }

            Say(message, !Literals.Same(typed, n) && set(typed) is { } refused ? refused : null);
        });
        return new StackPanel { Spacing = 2, Children = { box, message } };
    }

    /// <summary>
    /// A vector written in (D9 of docs/format-4.md): three boxes, x, y and z, each taking whatever a number's box takes
    /// (a length with its unit, a bare number in the document's unit, a decimal comma, a name, an expression). What a box
    /// can't read is said under them, naming the box, and nothing changes until all three read. A sketch's point, where
    /// it was drawn, has two, and takes numbers alone. Why it couldn't be set, if <paramref name="set"/> says, is said there too.
    /// </summary>
    internal static Control VectorEditor(Graph graph, NodeId node, Argument current, Func<Argument, string?> set, string name)
    {
        var point = current is Literal { Value: VectorValue };
        string[] axes = point ? ["x", "y"] : ["x", "y", "z"];
        string Shown(string axis) => current switch
        {
            Literal { Value: VectorValue v } => Expressions.Exact(axis == "x" ? v.X : v.Y) + " mm",
            Call c when c.Arguments.TryGetValue(axis, out var a) => Expressions.Write(graph, node, a),
            _ => "0 mm",
        };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(',', axes.Select(_ => "*"))), ColumnSpacing = Tokens.SpaceXs };
        var message = Problem($"Problem.{name}");
        var boxes = axes.Select((axis, i) => new TextBox
        {
            Text = Shown(axis), Name = $"Edit.{name}.{axis}",
            InnerLeftContent = Ui.Text(axis, Tokens.TextSmall, Tokens.Muted).Also(t => t.Margin = new Thickness(Tokens.SpaceS, 0, 0, 0)),
        }).ToArray();
        var was = boxes.Select(b => b.Text ?? "").ToArray();
        for (var i = 0; i < boxes.Length; i++)
        {
            Grid.SetColumn(boxes[i], i);
            grid.Children.Add(boxes[i]);
            Ui.OnCommit(boxes[i], () =>
            {
                // Boxes left as shown change nothing; only what was typed is read again.
                if (boxes.Select(b => b.Text ?? "").SequenceEqual(was))
                {
                    return;
                }

                var read = new List<Argument>();
                for (var k = 0; k < boxes.Length; k++)
                {
                    var parsed = Expressions.ParseField(graph, node, boxes[k].Text ?? "", Dimension.Length);
                    var problem = parsed.Problem;
                    // A point is where the maker drew: a length (the reader has refused any other kind), kept in
                    // millimetres on the sketch's plane.
                    if (point && parsed.Argument is not null and not Literal)
                    {
                        problem = "a point is where it was drawn, so it takes a length, not an expression.";
                    }

                    if (parsed.Argument is not { } argument || problem is not null)
                    {
                        Say(message, $"{axes[k]}: \"{boxes[k].Text}\" can't be read: {problem} The vector is still as it was.");
                        return;
                    }

                    read.Add(argument);
                }

                Argument made = point
                    ? new Literal(new VectorValue(((NumberValue)((Literal)read[0]).Value).Number, ((NumberValue)((Literal)read[1]).Value).Number, 0))
                    : Literals.Vector(read[0], read[1], read[2]);
                // Compared as a value, each number with its typed unit, never as text, which rounds.
                Say(message, !Literals.Same(made, current) && set(made) is { } refused ? refused : null);
            });
        }

        return new StackPanel { Spacing = 2, Children = { grid, message } };
    }
}
