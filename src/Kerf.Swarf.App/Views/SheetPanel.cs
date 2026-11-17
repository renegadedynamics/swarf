using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.State;
using Kerf.Swarf.App.Theme;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The sheet (vision.md): a grid of three columns, name, operation and output, a row per operation. Hovering or
/// selecting a row lights up the rows it uses and the rows that use it; nothing is drawn permanently. A row several
/// rows use shows how many. The output column shows each result, or its error, loudly. A row with blocks (C8: an if,
/// a loop, an object) shows each block beneath it, indented, with a button to add a row to it, while it's expanded; an
/// arrow collapses it, and a collapsed row says what's inside that needs attention (C8, folding). While a function is
/// being edited, its body shows instead, under a header with its name and inputs.
/// </summary>
public sealed class SheetPanel : UserControl
{
    private const double NumberWidth = 40, NameWidth = 96, OutputWidth = 132, Indent = 14;

    private readonly AppStore _store;
    private readonly Action<(RowId Owner, string Block)?> _addRow;
    private readonly StackPanel _rows = new() { Spacing = 1 };
    private readonly StackPanel _function = new()
    {
        Spacing = Tokens.SpaceXs, Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS), Name = "FunctionHeader",
    };

    private readonly WrapPanel _parameters = new() { Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS), Name = "Parameters" };
    private readonly ScrollViewer _scroll;
    // Each row's mark, and the rows a collapsed row hides, which it marks for them.
    private readonly List<(RowId Id, Border Bar, IReadOnlyList<RowId> Hidden)> _bars = [];
    private Dependencies _dependencies = new(Sheet.Empty);
    private RowId? _hovered;

    /// <param name="store">The store.</param>
    /// <param name="addRow">Opens the palette to add a row: after the selected row, or (given) at the end of a block.</param>
    public SheetPanel(AppStore store, Action<(RowId Owner, string Block)?> addRow)
    {
        _store = store;
        _addRow = addRow;
        var header = new Grid { ColumnDefinitions = Columns(), Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceXs) };
        AddCell(header, 1, Ui.Label("Name"));
        AddCell(header, 2, Ui.Label("Operation"));
        AddCell(header, 3, Ui.Label("Output"));

        var add = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS,
                Children = { Icons.Create(Icons.Plus, colour: Tokens.Muted), Ui.Text("Add a row", colour: Tokens.Muted), Ui.Text(Ui.Keys("Ctrl+K"), Tokens.TextSmall, Tokens.Muted) },
            },
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Margin = new Thickness(Tokens.SpaceXs, Tokens.SpaceXs),
            Name = "AddRow",
        };
        add.Click += (_, _) => addRow(null);

        _scroll = new ScrollViewer
        {
            Content = new StackPanel { Children = { _rows, add } },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        var legend = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceM, Margin = new Thickness(Tokens.SpaceS, Tokens.SpaceXs),
            Children = { Swatch(Tokens.Uses, "used by this row"), Swatch(Tokens.UsedBy, "uses this row") },
        };
        var dock = new DockPanel { Margin = new Thickness(0, Tokens.SpaceS, 0, 0) };
        DockPanel.SetDock(_function, Dock.Top);
        dock.Children.Add(_function);
        DockPanel.SetDock(_parameters, Dock.Top);
        dock.Children.Add(_parameters);
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(legend, Dock.Bottom);
        dock.Children.Add(header);
        dock.Children.Add(legend);
        dock.Children.Add(_scroll);
        Content = dock;

        store.Changed += (before, after) =>
        {
            if (!ReferenceEquals(before.Sheet, after.Sheet) || !ReferenceEquals(before.Results, after.Results) || before.Selected != after.Selected ||
                before.Editing != after.Editing || before.PreviewWith != after.PreviewWith || !ReferenceEquals(before.Expanded, after.Expanded))
            {
                Rebuild();
            }
        };
        Rebuild();
    }

    private static ColumnDefinitions Columns() => new($"{NumberWidth},{NameWidth},*,{OutputWidth}");

    private static void AddCell(Grid grid, int column, Control control)
    {
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private static Control Swatch(string colour, string text) => new StackPanel
    {
        Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs,
        Children = { new Border { Width = 3, Height = 12, CornerRadius = new CornerRadius(1.5) }.Token(Border.BackgroundProperty, colour), Ui.Label(text) },
    };

    /// <summary>Builds the rows again from the state. Sheets are small, so this is simple and quick enough.</summary>
    private void Rebuild()
    {
        var s = _store.State;
        _dependencies = new Dependencies(s.Sheet);
        _rows.Children.Clear();
        _bars.Clear();
        _function.Children.Clear();
        var function = Tree.Editing(s);
        _function.IsVisible = function is not null;
        if (function is not null)
        {
            FunctionHeader(function);
        }

        Parameters(s, function is null);

        AddRows(s, Tree.Rows(s), "", 0);
        Mark();
    }

    /// <summary>Adds a block's rows, each followed by its own blocks. <paramref name="path"/> names the controls (for
    /// tests): Row3 at the top, Row3.then.1 inside it.</summary>
    private void AddRows(AppState s, IReadOnlyList<Row> rows, string path, int depth)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var at = path.Length == 0 ? $"{i + 1}" : $"{path}.{i + 1}";
            _rows.Children.Add(RowView(s, row, i, at, depth, _dependencies.UsedBy(row.Id).Count));
            if (!s.Expanded.Contains(row.Id))
            {
                continue;
            }

            foreach (var block in row.Blocks)
            {
                var blockPath = $"{at}.{block.Name.Replace(' ', '-')}";
                _rows.Children.Add(BlockHeader(row, block, blockPath, depth + 1));
                AddRows(s, block.Rows, blockPath, depth + 1);
            }
        }
    }

    /// <summary>A block's name, and a button to add a row at its end.</summary>
    private Control BlockHeader(Row owner, Block block, string path, int depth)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs,
            Margin = new Thickness(Tokens.SpaceS + NumberWidth + (depth - 0.5) * Indent, 2, 0, 0),
            Name = $"Block{path}",
        };
        var title = Ui.Text(block.Name, Tokens.TextSmall, Tokens.Muted, FontWeight.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        panel.Children.Add(title);
        if (block.Rows.Count == 0)
        {
            // An empty branch or loop passes what it starts from through (C8); an empty object or list is just empty.
            var hint = Ui.Text(owner.Operation is Flow.Object or Flow.List ? "empty" : "empty: passes the row above through", Tokens.TextSmall, Tokens.Muted);
            hint.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(hint);
        }

        var add = Ui.IconButton(Icons.Plus, $"Add a row to {block.Name}", () => _addRow((owner.Id, block.Name)), $"Add{path}");
        add.Padding = new Thickness(2);
        panel.Children.Add(add);
        return panel;
    }

    /// <summary>The sheet's parameters together, for quick changes (C8): each number's name and value, typed in place.</summary>
    private void Parameters(AppState s, bool show)
    {
        _parameters.Children.Clear();
        var parameters = s.Sheet.Rows.Where(r => r.IsParameter).ToList();
        _parameters.IsVisible = show && parameters.Count > 0;
        if (!_parameters.IsVisible)
        {
            return;
        }

        var title = Icons.Create(Icons.SlidersHorizontal, 14, Tokens.Accent);
        title.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
        title.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(title, "The sheet's parameters: the arguments of the exported method (C8)");
        _parameters.Children.Add(title);
        foreach (var row in parameters)
        {
            if (!row.Arguments.TryGetValue("value", out var a) || a is not Literal { Value: NumberValue n })
            {
                continue; // a parameter worked out from other rows has no value to type here
            }

            var unit = n.Dimension switch { Dimension.Length => "mm", Dimension.Angle => "°", _ => "" };
            var box = new TextBox
            {
                Text = NumberValue.Format(n.Number), MinWidth = 64, Name = $"Parameter.{row.Name}",
                InnerLeftContent = Ui.Text(row.Name ?? "", Tokens.TextSmall, Tokens.Muted).Also(t => t.Margin = new Thickness(Tokens.SpaceS, 0, 0, 0)),
                InnerRightContent = Ui.Text(unit, Tokens.TextSmall, Tokens.Muted).Also(t => t.Margin = new Thickness(0, 0, Tokens.SpaceS, 0)),
                Margin = new Thickness(0, 0, Tokens.SpaceS, Tokens.SpaceXs),
            };
            var id = row.Id;
            Ui.OnCommit(box, () =>
            {
                if (double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.IsFinite(x))
                {
                    if (x != n.Number)
                    {
                        _store.Dispatch(st => Commands.SetArgument(st, id, "value", new Literal(n with { Number = x })));
                    }
                }
                else
                {
                    box.Text = NumberValue.Format(n.Number); // not a number: put it back, changing nothing
                }
            });
            _parameters.Children.Add(box);
        }
    }

    // ----- A function being edited (C8): its name and inputs

    /// <summary>The kinds an input can be, as a maker would name them.</summary>
    private static readonly (string Name, ValueKind Kind, Dimension? Dimension)[] InputKinds =
    [
        ("solid", ValueKind.Part, null), ("sketch", ValueKind.Sketch, null), ("length", ValueKind.Number, Dimension.Length), ("angle", ValueKind.Number, Dimension.Angle),
        ("number", ValueKind.Number, Dimension.None), ("yes or no", ValueKind.Boolean, null), ("offset", ValueKind.Vector, null), ("text", ValueKind.Text, null),
        ("list", ValueKind.List, null), ("object", ValueKind.Object, null),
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
        var back = Ui.IconButton(Icons.ArrowLeft, "Back to the sheet", () => _store.Dispatch(s => Commands.EditFunction(s, null)), "BackToSheet");
        DockPanel.SetDock(back, Dock.Left);
        var label = Ui.Text("Function", Tokens.TextSmall, Tokens.Muted);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new Thickness(Tokens.SpaceXs, 0, Tokens.SpaceS, 0);
        DockPanel.SetDock(label, Dock.Left);
        title.Children.Add(back);
        title.Children.Add(label);
        title.Children.Add(name);
        _function.Children.Add(title);
        var about = Ui.Label("Inputs: rows use them by name; each call gives them, or their defaults are used.");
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
    /// What the rows below are previewed with: a call's inputs (the first call unless another is chosen) or the inputs'
    /// defaults. A call that didn't get its inputs (not taken, or an input failed) says so, and the defaults are used.
    /// </summary>
    private Control PreviewChoice(Function function)
    {
        var s = _store.State;
        var calls = Tree.CallsOf(s.Sheet, function.Id);
        var options = new List<(string Label, RowId Choice)> { ("its inputs' defaults", Tree.Defaults) };
        options.AddRange(calls.Select(c => ($"the call at {Tree.Label(s.Sheet, c.Id)}{(c.Name is { } n ? $" ({n})" : "")}", c.Id)));
        var used = Tree.PreviewCall(s.Sheet, function.Id, s.PreviewWith);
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
            // Names are how rows use inputs, so they must be unique; a clash keeps the old name.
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

    /// <summary>Lights up what the hovered row (or else the selected one) uses and what uses it, without rebuilding.</summary>
    private void Mark()
    {
        var s = _store.State;
        var focus = _hovered is { } h && s.Sheet.Find(h) is not null ? h : s.Selected;
        var uses = focus is { } f ? _dependencies.Uses(f) : new HashSet<RowId>();
        var usedBy = focus is { } g ? _dependencies.UsedBy(g) : new HashSet<RowId>();
        foreach (var (id, bar, hidden) in _bars)
        {
            // A collapsed row stands for the rows inside it.
            var mark = uses.Contains(id) || hidden.Any(uses.Contains) ? Tokens.Uses
                : usedBy.Contains(id) || hidden.Any(usedBy.Contains) ? Tokens.UsedBy
                : null;
            if (mark is null)
            {
                bar.Background = Brushes.Transparent;
            }
            else
            {
                bar.Token(Border.BackgroundProperty, mark);
            }

            bar.Tag = mark; // for tests: which mark the row shows
        }
    }

    private Control RowView(AppState s, Row row, int index, string path, int depth, int useCount)
    {
        var op = Commands.OperationOf(s.Sheet, _store.Registry, row.Operation);
        var grid = new Grid { ColumnDefinitions = Columns(), Margin = new Thickness(depth * Indent, 0, 0, 0) };
        var expanded = s.Expanded.Contains(row.Id);
        var number = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        if (row.Blocks.Count > 0)
        {
            var arrow = Ui.IconButton(expanded ? Icons.ChevronDown : Icons.ChevronRight, expanded ? "Collapse" : "Expand",
                () => _store.Dispatch(st => Commands.Toggle(st, row.Id)), $"Fold{path}");
            arrow.Padding = new Thickness(1);
            number.Children.Add(arrow);
        }
        else
        {
            number.Margin = new Thickness(18, 0, 0, 0); // where the arrow would be, so the numbers line up
        }

        var numberText = Ui.Text($"{index + 1}", Tokens.TextSmall, Tokens.Muted);
        numberText.VerticalAlignment = VerticalAlignment.Center;
        number.Children.Add(numberText);
        AddCell(grid, 0, number);

        var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs };
        name.Children.Add(Ui.Text(row.Name ?? "", weight: FontWeight.SemiBold));
        if (row.IsParameter)
        {
            var mark = Icons.Create(Icons.SlidersHorizontal, 12, Tokens.Accent);
            ToolTip.SetTip(mark, "A parameter of the sheet: exported as an argument, with this as its default (C8)");
            mark.Name = $"Parameter{path}";
            name.Children.Add(mark);
        }

        if (row.ByAssistant)
        {
            // An assistant added or changed this row, and the maker hasn't touched it yet (C21).
            var mark = Icons.Create(Icons.Sparkles, 12, Tokens.Accent);
            ToolTip.SetTip(mark, "Added or changed by an assistant. Edit it, or accept it in the inspector, to clear this.");
            mark.Name = $"Assistant{path}";
            name.Children.Add(mark);
        }

        if (useCount > 1)
        {
            var badge = Ui.Text($"×{useCount}", Tokens.TextSmall, Tokens.Muted);
            ToolTip.SetTip(badge, $"{useCount} rows use this row");
            name.Children.Add(badge);
        }

        var hidden = row.Blocks.Count > 0 && !expanded ? Inside(row) : [];
        Folded(s, hidden, path, name);
        AddCell(grid, 1, name);
        // A dock panel, not a stack, so long text is trimmed at the output column rather than running into it.
        var operation = new DockPanel { Margin = new Thickness(0, 0, Tokens.SpaceS, 0) };
        if (op is not null && Icons.Has(op.Icon))
        {
            var icon = Icons.Create(op.Icon, 14, Tokens.Muted);
            icon.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
            DockPanel.SetDock(icon, Dock.Left);
            operation.Children.Add(icon);
        }

        var text = RowText.Describe(s.Sheet, _store.Registry, row);
        operation.Children.Add(Ui.Text(text));
        ToolTip.SetTip(operation, text);
        AddCell(grid, 2, operation);
        AddCell(grid, 3, Output(s.ResultOf(row.Id)));

        var bar = new Border
        {
            Width = 3, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(-6, 2, 0, 2), Name = $"Mark{path}",
        };
        _bars.Add((row.Id, bar, hidden));

        var selected = s.Selected == row.Id;
        var border = new Border
        {
            Child = new Panel { Children = { grid, bar } },
            Padding = new Thickness(Tokens.SpaceS, 5),
            Margin = new Thickness(Tokens.SpaceXs, 0),
            CornerRadius = new CornerRadius(Tokens.RadiusM),
            Background = Brushes.Transparent,
            Name = $"Row{path}",
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        if (selected)
        {
            border.Token(Border.BackgroundProperty, Tokens.Selected);
        }

        border.PointerEntered += (_, _) =>
        {
            if (!selected)
            {
                border.Token(Border.BackgroundProperty, Tokens.Hover);
            }

            SetHovered(row.Id);
        };
        border.PointerExited += (_, _) =>
        {
            if (!selected)
            {
                border.Background = Brushes.Transparent;
            }

            SetHovered(null);
        };
        border.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(border).Properties.IsLeftButtonPressed)
            {
                _store.Dispatch(st => Commands.Select(st, row.Id));
            }
        };
        return border;
    }

    /// <summary>Every row inside a row's blocks, at any depth.</summary>
    private static List<RowId> Inside(Row row)
    {
        var ids = new List<RowId>();
        foreach (var inner in row.Blocks.SelectMany(b => b.Rows))
        {
            ids.Add(inner.Id);
            ids.AddRange(Inside(inner));
        }

        return ids;
    }

    /// <summary>What a collapsed row hides that needs attention, marked beside its name, so collapsing never hides
    /// trouble (wrong must be loud): rows that failed or warned, rows still being worked out, and an assistant's rows.
    /// A branch not taken, or a row after a failure, isn't counted, as it isn't shown red either.</summary>
    private static void Folded(AppState s, IReadOnlyList<RowId> hidden, string path, StackPanel name)
    {
        if (hidden.Count == 0)
        {
            return;
        }

        int failed = 0, warned = 0, working = 0, assistant = 0;
        foreach (var id in hidden)
        {
            switch (s.ResultOf(id))
            {
                case null:
                    working++;
                    break;
                case ErrorValue { Code: not ("swarf.not-run" or "swarf.not-taken") }:
                    failed++;
                    break;
                case { Warnings.Count: > 0 }:
                    warned++;
                    break;
            }

            if (s.Sheet.Find(id)?.Row.ByAssistant == true)
            {
                assistant++;
            }
        }

        void Add(string icon, string colour, int count, string what, string kind)
        {
            if (count == 0)
            {
                return;
            }

            var mark = Icons.Create(icon, 12, colour);
            ToolTip.SetTip(mark, $"{count} row{(count == 1 ? "" : "s")} inside {what}. Expand to see {(count == 1 ? "it" : "them")}.");
            mark.Name = $"{kind}{path}";
            name.Children.Add(mark);
        }

        Add(Icons.CircleAlert, Tokens.Error, failed, "failed", "FailedInside");
        Add(Icons.CircleAlert, Tokens.Warning, warned, "warned", "WarnedInside");
        Add(Icons.LoaderCircle, Tokens.Muted, working, "still being worked out", "WorkingInside");
        Add(Icons.Sparkles, Tokens.Accent, assistant, "added or changed by an assistant", "AssistantInside");
    }

    private void SetHovered(RowId? id)
    {
        if (_hovered != id)
        {
            _hovered = id;
            Mark();
        }
    }

    private static Control Output(Value? value)
    {
        switch (value)
        {
            case null:
                return Ui.Text("…", colour: Tokens.Muted);
            case ErrorValue e:
                // A branch not taken, or a row after a failure, isn't wrong: muted, not red (C8).
                var quiet = e.Code is "swarf.not-run" or "swarf.not-taken";
                var icon = Icons.Create(Icons.CircleAlert, 14, quiet ? Tokens.Muted : Tokens.Error);
                icon.Margin = new Thickness(0, 0, Tokens.SpaceXs, 0);
                DockPanel.SetDock(icon, Dock.Left);
                var panel = new DockPanel { Children = { icon, Ui.Text(e.Message, Tokens.TextSmall, quiet ? Tokens.Muted : Tokens.Error) } };
                ToolTip.SetTip(panel, $"{e.Message}\n({e.Code})");
                return panel;
            case { Warnings.Count: > 0 }:
                // Loud, not wrong: the result, marked, with the warnings on hover and in the inspector.
                var mark = Icons.Create(Icons.CircleAlert, 14, Tokens.Warning);
                mark.Margin = new Thickness(0, 0, Tokens.SpaceXs, 0);
                DockPanel.SetDock(mark, Dock.Left);
                var warned = new DockPanel { Children = { mark, Ui.Text(RowText.Output(value), Tokens.TextSmall, Tokens.Warning) }, Name = "Warned" };
                ToolTip.SetTip(warned, string.Join('\n', value.Warnings));
                return warned;
            default:
                var text = Ui.Text(RowText.Output(value), Tokens.TextSmall, Tokens.Muted);
                ToolTip.SetTip(text, value.Summary);
                return text;
        }
    }
}
