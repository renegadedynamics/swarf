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
using Schematiq.Collections;

namespace Kerf.Swarf.App.Views;

public sealed partial class GraphPanel
{
    // ----- A function being edited (C8): its name and inputs

    /// <summary>The kinds an input can be, as a maker would name them.</summary>
    private static readonly (string Name, ValueKind Kind, Dimension? Dimension)[] InputKinds =
    [
        ("solid", ValueKind.Part, null), ("sketch", ValueKind.Sketch, null), ("length", ValueKind.Number, Dimension.Length), ("angle", ValueKind.Number, Dimension.Angle),
        ("number", ValueKind.Number, Dimension.None), ("yes or no", ValueKind.Boolean, null), ("vector", ValueKind.Vector, null), ("text", ValueKind.Text, null),
        ("list", ValueKind.List, null), ("group", ValueKind.Group, null), ("surface", ValueKind.Surface, null),
    ];

    private void FunctionHeader(Function function)
    {
        // Any change to the function puts away what the last one said. Removing an input that calls give is asked first.
        // The change is made to the function as the state it is dispatched to holds it, never to the one this header was
        // built from: only its name or inputs change, so a change made to its body since (a choice in the view, an
        // assistant's edit) is never written back over.
        // A change that finds what it was for gone (an input renamed or removed meanwhile, by an assistant or an undo)
        // gives null: nothing is made, and that is said under the header, never dropped quietly.
        void Set(Func<Function, Function?> change, string? gone = null)
        {
            _inputNote = null;
            if (_store.State.Graph.Function(function.Id) is { } held && change(held) is null)
            {
                _inputNote = gone;
                if (!_rebuilding)
                {
                    Rebuild(); // else the header being built says it
                }

                return;
            }

            Function? Changed(AppState s) => s.Graph.Function(function.Id) is { } now ? change(now) : null;
            Func<AppState, AppState> apply = s => Changed(s) is { } changed ? Commands.SetFunction(s, changed, _store.Registry) : s;
            if (AskFirst is { } ask)
            {
                ask(s => Changed(s) is { } changed ? Commands.PlanFunction(s.Graph, _store.Registry, changed) : null, apply);
            }
            else
            {
                _store.Dispatch(apply);
            }
        }

        var name = new TextBox { Text = function.Name, Name = "FunctionName", MinWidth = 120 };
        Ui.OnCommit(name, () =>
        {
            if (!string.IsNullOrWhiteSpace(name.Text) && name.Text.Trim() != function.Name)
            {
                var named = name.Text.Trim();
                Set(f => f with { Name = named });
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
        Avalonia.Automation.AutomationProperties.SetLabeledBy(name, label); // the function's name box, called by its label
        _function.Children.Add(title);
        var about = Ui.Label("Inputs: nodes use them by name; each call gives them, or their defaults are used.");
        about.TextWrapping = TextWrapping.Wrap;
        _function.Children.Add(about);
        _function.Children.Add(PreviewChoice(function));

        // What changing an input's kind did to its default, said once, after the header is built again.
        if (_inputNote is { } note)
        {
            var said = Ui.Text(note, Tokens.TextSmall, Tokens.Warning);
            said.TextWrapping = TextWrapping.Wrap;
            said.Name = "InputNote";
            _function.Children.Add(said);
        }

        for (var i = 0; i < function.Inputs.Count; i++)
        {
            _function.Children.Add(InputEditor(_store.State.Graph, function, i, Set, said => _inputNote = said));
        }

        var addInput = Ui.Button("Add an input", () =>
        {
            var length = _store.State.Graph.Settings.Length;
            Set(f =>
            {
                var n = 1;
                while (f.Inputs.Any(x => x.Name == $"input{n}"))
                {
                    n++;
                }

                return f with { Inputs = f.Inputs.Push(new FunctionInput($"input{n}", ValueKind.Number, Dimension.Length, Literal.Number(10, length))) };
            });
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
        var used = Tree.PreviewCall(s, function.Id); // as the store previewed it (Tree.PreviewWay)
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
        Avalonia.Automation.AutomationProperties.SetLabeledBy(combo, label);
        panel.Children.Add(line);

        // A call that errs before its body runs gave no inputs; one whose body failed did ("In Hole: …").
        if (used is { } call && s.ResultOf(call) is ErrorValue e && e.Within != function.Id)
        {
            var note = Ui.Text($"That call didn't run ({e.Message}), so the preview uses the defaults.", Tokens.TextSmall, Tokens.Warning);
            note.TextWrapping = TextWrapping.Wrap;
            note.Name = "PreviewNote";
            panel.Children.Add(note);
        }

        return panel;
    }

    private string? _inputNote;

    private static Control InputEditor(Graph graph, Function function, int index, Action<Func<Function, Function?>, string?> set, Action<string> say)
    {
        var input = function.Inputs[index];
        // An input's change is made to that input as the function holds it now, found by its name: if it has gone or been
        // renamed since the header was built, the change is no longer to anything, so nothing changes, and that is said.
        Function? Changing(Function f, Func<ISchematiqList<FunctionInput>, int, ISchematiqList<FunctionInput>> change) =>
            f.Inputs.ToList().FindIndex(x => x.Name == input.Name) is var at and >= 0 ? f with { Inputs = change(f.Inputs, at) } : null;
        string Gone(string what) =>
            $"{function.Name} has no input {input.Name} now (it was renamed or removed while you were changing it), so {what} wasn't made: make it on the input as it is now.";
        void SetInput(FunctionInput changed, string what) => set(f => Changing(f, (inputs, at) => inputs.SetItem(at, changed)), Gone(what));

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,96,96,Auto"), ColumnSpacing = Tokens.SpaceXs };
        // An input's boxes have no label beside them (the header says what the inputs are): called by which input and what of it.
        var inputName = new TextBox { Text = input.Name, Name = $"InputName{index + 1}" }.Named($"Input {index + 1}: name");
        Ui.OnCommit(inputName, () =>
        {
            // Names are how nodes use inputs, so they must be unique; a clash keeps the old name.
            var text = inputName.Text?.Trim() ?? "";
            if (text.Length > 0 && text != input.Name && function.Inputs.All(x => x.Name != text))
            {
                SetInput(input with { Name = text }, $"the new name {text}");
            }
            else
            {
                inputName.Text = input.Name;
            }
        });
        grid.Children.Add(inputName);

        var kind = new ComboBox { ItemsSource = InputKinds.Select(k => k.Name).ToList(), Name = $"InputKind{index + 1}", HorizontalAlignment = HorizontalAlignment.Stretch }
            .Named($"Input {index + 1}: kind");
        kind.SelectedIndex = Array.FindIndex(InputKinds, k => k.Kind == input.Kind && (k.Dimension is null || k.Dimension == (input.Dimension ?? Dimension.None)));
        kind.SelectionChanged += (_, _) =>
        {
            if (kind.SelectedIndex >= 0 && InputKinds[kind.SelectedIndex] is var k && (k.Kind != input.Kind || k.Dimension != input.Dimension))
            {
                // A default that still fits the new kind stays as it is; one that doesn't goes, and that is said. Nothing
                // is read again as another kind: 25.4 mm never becomes 25.4 in (owner's ruling on #158).
                var fits = input.Default is { } given && input.DefaultValue is { } value && value.Kind == k.Kind &&
                           (value is not NumberValue number || number.Dimension == (k.Dimension ?? Dimension.None));
                SetInput(new FunctionInput(input.Name, k.Kind, k.Dimension, fits ? input.Default : null), $"the change to a {k.Name}");
                if (input.Default is { } gone && !fits)
                {
                    say($"{input.Name}'s default, {Expressions.Write(graph, null, gone)}, doesn't fit a {k.Name} input, so it was removed: give it a new one.");
                }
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
            }.Named($"Input {index + 1}: default");
            Editors.About(problem, value);
            Ui.OnCommit(value, () =>
            {
                var text = value.Text?.Trim() ?? "";
                if (text == shown)
                {
                    return; // left as shown: nothing changes
                }

                if (text.Length == 0)
                {
                    Editors.Say(problem, null);
                    if (input.Default is not null)
                    {
                        SetInput(input with { Default = null }, "taking its default away");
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
                if (!Literals.Same(read, input.Default))
                {
                    SetInput(input with { Default = read }, $"the default {text}");
                }
            });
            Grid.SetColumn(value, 2);
            grid.Children.Add(value);
        }

        var remove = Ui.IconButton(Icons.X, $"Remove the input {input.Name}", () => set(f => Changing(f, (inputs, at) => inputs.RemoveAt(at)), Gone("removing it")), $"RemoveInput{index + 1}");
        Grid.SetColumn(remove, 3);
        grid.Children.Add(remove);
        return new StackPanel { Spacing = 2, Children = { grid, problem } };
    }

    private static (Argument?, string?) Number(Graph graph, string text, Dimension? dimension) =>
        Expressions.ParseField(graph, null, text, dimension) is var parsed && parsed.Argument is { } read ? (read, null) : (null, parsed.Problem);

    // A vector's default: three numbers or expressions in brackets, each a length, split where the expression reader
    // finds the list's commas, so min(1 mm, 2 mm) is one; in a list a comma separates.
    private static (Argument?, string?) VectorDefault(Graph graph, string text)
    {
        if (Expressions.Items(text) is not { Count: 3 } parts)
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
