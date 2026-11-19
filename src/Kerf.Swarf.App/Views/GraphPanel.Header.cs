using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App.Views;

public sealed partial class GraphPanel
{
    // ----- A function being edited (C8): its name and inputs

    /// <summary>The kinds an input can be, as a maker would name them.</summary>
    private static readonly (string Name, ValueKind Kind, Dimension? Dimension)[] InputKinds =
    [
        ("solid", ValueKind.Part, null), ("sketch", ValueKind.Sketch, null), ("length", ValueKind.Number, Dimension.Length), ("angle", ValueKind.Number, Dimension.Angle),
        ("number", ValueKind.Number, Dimension.None), ("yes or no", ValueKind.Boolean, null), ("offset", ValueKind.Vector, null), ("text", ValueKind.Text, null),
        ("list", ValueKind.List, null), ("group", ValueKind.Object, null),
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
            _function.Children.Add(InputEditor(function, i, Set));
        }

        var addInput = Ui.Button("Add an input", () =>
        {
            var n = 1;
            while (function.Inputs.Any(x => x.Name == $"input{n}"))
            {
                n++;
            }

            Set(function with { Inputs = function.Inputs.Push(new FunctionInput($"input{n}", ValueKind.Number, Dimension.Length, new NumberValue(10, Dimension.Length))) });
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

    private static Control InputEditor(Function function, int index, Action<Function> set)
    {
        var input = function.Inputs[index];
        void SetInput(FunctionInput changed) => set(function with { Inputs = function.Inputs.SetItem(index, changed) });

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,96,80,Auto"), ColumnSpacing = Tokens.SpaceXs };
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
                // A default of another kind would be wrong, so it goes; a number keeps its value in the new unit.
                Value? keep = k.Kind == ValueKind.Number && input.Default is NumberValue n ? new NumberValue(n.Number, k.Dimension ?? Dimension.None) : null;
                SetInput(new FunctionInput(input.Name, k.Kind, k.Dimension, keep));
            }
        };
        Grid.SetColumn(kind, 1);
        grid.Children.Add(kind);

        if (input.Kind == ValueKind.Number)
        {
            var unit = input.Dimension switch { Dimension.Length => "mm", Dimension.Angle => "°", _ => "" };
            string Shown() => input.Default is NumberValue d ? NumberValue.Format(d.Number) : "";
            var value = new TextBox
            {
                Text = Shown(), PlaceholderText = "default", Name = $"InputDefault{index + 1}",
                InnerRightContent = Ui.Text(unit, Tokens.TextSmall, Tokens.Muted).Also(t => t.Margin = new Thickness(0, 0, Tokens.SpaceXs, 0)),
            };
            Ui.OnCommit(value, () =>
            {
                if (string.IsNullOrWhiteSpace(value.Text))
                {
                    if (input.Default is not null)
                    {
                        SetInput(input with { Default = null });
                    }
                }
                else if (double.TryParse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.IsFinite(x))
                {
                    var parsed = new NumberValue(x, input.Dimension ?? Dimension.None);
                    if (!Equals(parsed, input.Default))
                    {
                        SetInput(input with { Default = parsed });
                    }
                }
                else
                {
                    value.Text = Shown(); // not a number: put it back
                }
            });
            Grid.SetColumn(value, 2);
            grid.Children.Add(value);
        }

        var remove = Ui.IconButton(Icons.X, $"Remove the input {input.Name}", () => set(function with { Inputs = function.Inputs.RemoveAt(index) }), $"RemoveInput{index + 1}");
        Grid.SetColumn(remove, 3);
        grid.Children.Add(remove);
        return grid;
    }
}
