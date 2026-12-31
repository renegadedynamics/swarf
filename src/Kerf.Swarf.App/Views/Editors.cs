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
    /// 2026: the documentation in view when changing a parameter), unless the maker puts the explanations away once they
    /// know them (<see cref="PanelLook"/>; owner, 31 December 2026).
    /// </summary>
    internal static Control Field(string label, Control editor, string? tip)
    {
        // Under the name, before the editor: an editor can be tall (a selector's own fields), and help below it would
        // land far from the name it explains.
        var name = Ui.Label(label);
        TextBlock? help = null;
        if (!string.IsNullOrEmpty(tip))
        {
            help = Ui.Text(tip, Tokens.TextSmall, Tokens.Muted);
            help.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            help.Classes.Add("ParameterHelp");
        }

        var field = new FieldPanel(name, help, editor);
        // Its controls are called by the name above them (names for assistive technology): the one source of their words.
        Ui.Labelled(name, editor);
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

    // The controls each problem line is about (About), so what it says is theirs too.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock, Control[]> AboutOf = new();

    /// <summary>Ties a problem line to the controls it is about: while it shows, its words are their help, so coming back
    /// to one says it again (C26).</summary>
    internal static TextBlock About(TextBlock problem, params Control[] about)
    {
        AboutOf.AddOrUpdate(problem, about);
        return problem;
    }

    /// <summary>Says a problem under a box, or takes it away (null): shown in red, the help of the controls it is about
    /// (<see cref="About"/>), and announced at once, as a box that refused what was typed must be heard to have.</summary>
    internal static void Say(TextBlock problem, string? text)
    {
        problem.Text = text ?? "";
        problem.IsVisible = text is not null;
        if (AboutOf.TryGetValue(problem, out var about))
        {
            foreach (var control in about)
            {
                Avalonia.Automation.AutomationProperties.SetHelpText(control, text);
            }
        }

        if (text is not null)
        {
            Announcer.Say(problem, text, urgent: true);
        }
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
        var message = About(Problem($"Problem.{p.Name}"), box);
        Say(message, InWords.In(p.Check(n.Value), graph.Settings));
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

            Say(message, !Literals.Same(typed, n) && set(typed) is { } refused ? InWords.In(refused, graph.Settings) : null);
        });
        return new StackPanel { Spacing = 2, Children = { box, message } };
    }

    /// <summary>A number not given that can be (a reference image's Distance, before it is typed): an empty box saying so,
    /// which takes whatever a number's box takes.</summary>
    internal static Control MissingNumberEditor(Graph graph, NodeId node, Parameter p, Func<Argument, string?> set, string name)
    {
        var box = new TextBox { Text = "", Name = name, MinWidth = 80, PlaceholderText = $"Not given: type the {p.DisplayName.ToLowerInvariant()}" };
        var message = About(Problem($"Problem.{p.Name}"), box);
        Ui.OnCommit(box, () =>
        {
            if (string.IsNullOrWhiteSpace(box.Text))
            {
                return;
            }

            var parsed = Expressions.ParseField(graph, node, box.Text, p.Dimension ?? Dimension.None);
            if (parsed.Argument is not { } typed)
            {
                Say(message, $"\"{box.Text}\" can't be read: {parsed.Problem} {p.DisplayName} is still not given.");
                return;
            }

            Say(message, InWords.In(set(typed), graph.Settings));
        });
        return new StackPanel { Spacing = 2, Children = { box, message } };
    }

    /// <summary>
    /// A vector written in (D9 of docs/format-4.md): three boxes, x, y and z, each taking whatever a number's box takes
    /// (a length with its unit, a bare number in the document's unit, a decimal comma, a name, an expression). What a box
    /// can't read is said under them, naming the box, and nothing changes until all three read. A sketch's point, where
    /// it was drawn, has two, and takes numbers alone. Why it couldn't be set, if <paramref name="set"/> says, is said there too.
    /// </summary>
    internal static Control VectorEditor(Graph graph, NodeId node, Argument current, Func<Func<Argument?, Argument?>, string?> set, string name, string? which = null)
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
        }.Part(which is null ? axis : $"{which}, {axis}")).ToArray();
        About(message, boxes);
        var was = boxes.Select(b => b.Text ?? "").ToArray();
        for (var i = 0; i < boxes.Length; i++)
        {
            Grid.SetColumn(boxes[i], i);
            grid.Children.Add(boxes[i]);
            Ui.OnCommit(boxes[i], () =>
            {
                // Boxes left as shown change nothing; only what was typed is read again, and only that is written.
                var typed = new Dictionary<string, Argument>();
                for (var k = 0; k < boxes.Length; k++)
                {
                    if ((boxes[k].Text ?? "") == was[k])
                    {
                        continue;
                    }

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

                    typed[axes[k]] = argument;
                }

                if (typed.Count == 0)
                {
                    return;
                }

                // What was typed, onto the vector as the state the change is made to holds it: a figure changed meanwhile
                // in another box (by an assistant, a drag) stands. Where it is no longer a vector written in, onto what
                // these boxes showed.
                // Why it couldn't be set, if it couldn't, is said under the boxes.
                Say(message, set(now =>
                {
                    Argument made = (point, now) switch
                    {
                        (true, Literal { Value: VectorValue v }) => new Literal(new VectorValue(
                            typed.TryGetValue("x", out var x) ? Millimetres(x) : v.X, typed.TryGetValue("y", out var y) ? Millimetres(y) : v.Y, v.Z)),
                        (false, Call c) when Literals.IsVector(c) => Literals.Vector(Axis(c, "x"), Axis(c, "y"), Axis(c, "z")),
                        (true, _) => new Literal(new VectorValue(Millimetres(typed.GetValueOrDefault("x") ?? Read(0)), Millimetres(typed.GetValueOrDefault("y") ?? Read(1)), 0)),
                        _ => Literals.Vector(typed.GetValueOrDefault("x") ?? Read(0), typed.GetValueOrDefault("y") ?? Read(1), typed.GetValueOrDefault("z") ?? Read(2)),
                    };
                    // Compared as a value, each number with its typed unit, never as text, which rounds.
                    return Literals.Same(made, now) ? null : made;

                    Argument Axis(Call c, string axis) => typed.TryGetValue(axis, out var a) ? a : c.Arguments.TryGetValue(axis, out var held) ? held : Read(Array.IndexOf(axes, axis));
                }));
            });
        }

        // A box as it was shown, read: what an axis is where the state holds no vector to take it from.
        Argument Read(int k) => Expressions.ParseField(graph, node, was[k], Dimension.Length).Argument ?? Literal.Number(0, NumberUnit.Millimetre);
        static double Millimetres(Argument a) => ((NumberValue)((Literal)a).Value).Number;

        return new StackPanel { Spacing = 2, Children = { grid, message } };
    }
}
