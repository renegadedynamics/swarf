using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App.Views;

public sealed partial class GraphPanel
{
    // ----- A function being edited (C8): its name and inputs

    /// <summary>The kinds an input can be, as a maker would name them.</summary>
    private static readonly (string Name, ValueKind Kind, Dimension? Dimension)[] InputKinds =
    [
        ("solid", ValueKind.Part, null), ("sketch", ValueKind.Sketch, null), ("length", ValueKind.Number, Dimension.Length), ("angle", ValueKind.Number, Dimension.Angle),
        ("number", ValueKind.Number, Dimension.None), ("yes or no", ValueKind.Boolean, null), ("vector", ValueKind.Vector, null), ("text", ValueKind.Text, null),
        ("list", ValueKind.List, null), ("group", ValueKind.Group, null),
    ];

    private void FunctionHeader(Function function)
    {
        void Set(Function changed) => _store.Dispatch(s => Commands.SetFunction(s, changed));

        var name = new TextBox { Text = function.Name, Name = "FunctionName", MinWidth = 120 };
        Ui.OnCommit(name, () =>
        {
            if (!string.IsNullOrWhiteSpace(name.Text) && name.Text.Trim() != function.Name)
            {
                Set(function with { Name = name.Text.Trim() });
            }
        });
        var title = new DockPanel();
        var back = Ui.IconButton(Icons.ArrowLeft, "Back to the graph", () => _store.Dispatch(s => Commands.EditFunction(s, null)), "BackToGraph");
        DockPanel.SetDock(back, Dock.Left);
        var label = Ui.Text("Function", Tokens.TextSmall, Tokens.Muted);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new Thickness(Tokens.SpaceXs, 0, Tokens.SpaceS, 0);
        DockPanel.SetDock(label, Dock.Left);
        title.Children.Add(back);
        title.Children.Add(label);
        title.Children.Add(name);
        _function.Children.Add(title);
        var about = Ui.Label("Inputs: nodes use them by name; each call gives them, or their defaults are used.");
        about.TextWrapping = TextWrapping.Wrap;
        _function.Children.Add(about);
        _function.Children.Add(PreviewChoice(function));

        for (var i = 0; i < function.Inputs.Count; i++)
        {
            _function.Children.Add(InputEditor(_store.State.Graph, function, i, Set));
        }

        var addInput = Ui.Button("Add an input", () =>
        {
            var n = 1;
            while (function.Inputs.Any(x => x.Name == $"input{n}"))
            {
                n++;
            }

            Set(function with { Inputs = function.Inputs.Push(new FunctionInput($"input{n}", ValueKind.Number, Dimension.Length, Literal.Number(10, _store.State.Graph.Settings.Length))) });
        });
        addInput.Name = "AddInput";
        addInput.HorizontalAlignment = HorizontalAlignment.Left;
        _function.Children.Add(addInput);
        _function.Children.Add(Ui.Rule());
    }

    /// <summary>
    /// What the nodes below are previewed with: a call's inputs (the first call unless another is chosen) or the inputs'
    /// defaults. A call that didn't get its inputs (not taken, or an input failed) says so, and the defaults are used.
    /// </summary>
    private Control PreviewChoice(Function function)
    {
        var s = _store.State;
        var calls = Tree.CallsOf(s.Graph, function.Id);
        var options = new List<(string Label, NodeId Choice)> { ("its inputs' defaults", Tree.Defaults) };
        options.AddRange(calls.Select(c => ($"the call at {Tree.Label(s.Graph, c.Id)}{(c.Name is { } n ? $" ({n})" : "")}", c.Id)));
        var used = Tree.PreviewCall(s.Graph, function.Id, s.PreviewWith);
        var combo = new ComboBox
        {
            ItemsSource = options.Select(o => o.Label).ToList(), Name = "PreviewWith", HorizontalAlignment = HorizontalAlignment.Stretch,
            SelectedIndex = used is { } u ? options.FindIndex(o => o.Choice == u) : 0,
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0 && options[combo.SelectedIndex].Choice is var choice && choice != (used ?? Tree.Defaults))
            {
                _store.Dispatch(st => Commands.PreviewWith(st, choice));
            }
        };

        var panel = new StackPanel { Spacing = 2 };
        var line = new DockPanel();
        var label = Ui.Label("Preview with");
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
        DockPanel.SetDock(label, Dock.Left);
        line.Children.Add(label);
        line.Children.Add(combo);
        panel.Children.Add(line);

        // A call that errs before its body runs gave no inputs; one whose body failed did ("In Hole: …").
        if (used is { } call && s.ResultOf(call) is ErrorValue e && !e.Message.StartsWith($"In {function.Name}:", StringComparison.Ordinal))
        {
            var note = Ui.Text($"That call didn't run ({e.Message}), so the preview uses the defaults.", Tokens.TextSmall, Tokens.Warning);
            note.TextWrapping = TextWrapping.Wrap;
            note.Name = "PreviewNote";
            panel.Children.Add(note);
        }

        return panel;
    }

    private static Control InputEditor(Graph graph, Function function, int index, Action<Function> set)
    {
        var input = function.Inputs[index];
        void SetInput(FunctionInput changed) => set(function with { Inputs = function.Inputs.SetItem(index, changed) });

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,96,96,Auto"), ColumnSpacing = Tokens.SpaceXs };
        var inputName = new TextBox { Text = input.Name, Name = $"InputName{index + 1}" };
        Ui.OnCommit(inputName, () =>
        {
            // Names are how nodes use inputs, so they must be unique; a clash keeps the old name.
            var text = inputName.Text?.Trim() ?? "";
            if (text.Length > 0 && text != input.Name && function.Inputs.All(x => x.Name != text))
            {
                SetInput(input with { Name = text });
            }
            else
            {
                inputName.Text = input.Name;
            }
        });
        grid.Children.Add(inputName);

        var kind = new ComboBox { ItemsSource = InputKinds.Select(k => k.Name).ToList(), Name = $"InputKind{index + 1}", HorizontalAlignment = HorizontalAlignment.Stretch };
        kind.SelectedIndex = Array.FindIndex(InputKinds, k => k.Kind == input.Kind && (k.Dimension is null || k.Dimension == (input.Dimension ?? Dimension.None)));
        kind.SelectionChanged += (_, _) =>
        {
            if (kind.SelectedIndex >= 0 && InputKinds[kind.SelectedIndex] is var k && (k.Kind != input.Kind || k.Dimension != input.Dimension))
            {
                // A default of another kind would be wrong, so it goes; a number keeps its number in the new kind's unit
                // (a length in the document's).
                Argument? keep = k.Kind == ValueKind.Number && input.Default is Literal { Value: NumberValue } n
                    ? Literal.Number(n.Written.Number, k.Dimension switch { Dimension.Length => graph.Settings.Length, Dimension.Angle => NumberUnit.Degree, _ => null })
                    : null;
                SetInput(new FunctionInput(input.Name, k.Kind, k.Dimension, keep));
            }
        };
        Grid.SetColumn(kind, 1);
        grid.Children.Add(kind);

        var problem = Editors.Problem($"InputProblem{index + 1}");
        if (input.Kind is ValueKind.Number or ValueKind.Vector)
        {
            // A default is any argument that refers to nothing (D9 of docs/format-4.md): a number with its unit, an
            // expression of numbers, or for a vector three of them, (0, 0, 5 mm). Read as the inspector's boxes read
            // them, with nothing to name; what can't be read is said, and the default stays as it was.
            var shown = input.Default is null ? "" : Expressions.Write(graph, null, input.Default);
            var value = new TextBox
            {
                Text = shown, PlaceholderText = input.Kind == ValueKind.Vector ? "(0, 0, 0)" : "default", Name = $"InputDefault{index + 1}",
            };
            Ui.OnCommit(value, () =>
            {
                var text = value.Text?.Trim() ?? "";
                if (text.Length == 0)
                {
                    Editors.Say(problem, null);
                    if (input.Default is not null)
                    {
                        SetInput(input with { Default = null });
                    }

                    return;
                }

                var (read, why) = input.Kind == ValueKind.Vector ? VectorDefault(graph, text) : Number(graph, text, input.Dimension);
                if (read is null)
                {
                    Editors.Say(problem, $"\"{text}\" can't be read: {why} The default is still {(shown.Length == 0 ? "none" : shown)}.");
                    return;
                }

                Editors.Say(problem, null);
                if (Expressions.Write(graph, null, read) != shown)
                {
                    SetInput(input with { Default = read });
                }
            });
            Grid.SetColumn(value, 2);
            grid.Children.Add(value);
        }

        var remove = Ui.IconButton(Icons.X, $"Remove the input {input.Name}", () => set(function with { Inputs = function.Inputs.RemoveAt(index) }), $"RemoveInput{index + 1}");
        Grid.SetColumn(remove, 3);
        grid.Children.Add(remove);
        return new StackPanel { Spacing = 2, Children = { grid, problem } };
    }

    private static (Argument?, string?) Number(Graph graph, string text, Dimension? dimension) =>
        Expressions.ParseField(graph, null, text, dimension) is var parsed && parsed.Argument is { } read ? (read, null) : (null, parsed.Problem);

    // A vector's default: three numbers or expressions in brackets, each a length; in a list a comma separates.
    private static (Argument?, string?) VectorDefault(Graph graph, string text)
    {
        if (text.Length < 2 || text[0] != '(' || text[^1] != ')' || text[1..^1].Split(',') is not { Length: 3 } parts)
        {
            return (null, "a vector's default is three numbers in brackets, (0, 0, 5 mm); a decimal is written with a point here, since commas separate.");
        }

        var xyz = new List<Argument>();
        foreach (var (part, axis) in parts.Zip("xyz"))
        {
            var parsed = Expressions.Parse(graph, null, part.Trim(), Dimension.Length);
            if (parsed.Argument is not { } read)
            {
                return (null, $"{axis}: {parsed.Problem}");
            }

            xyz.Add(read);
        }

        return (Literals.Vector(xyz[0], xyz[1], xyz[2]), null);
    }
}
