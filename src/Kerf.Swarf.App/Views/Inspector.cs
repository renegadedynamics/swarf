using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.State;
using Kerf.Swarf.App.Theme;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The inspector (vision.md): the selected row's parameters at the top, the properties of its result underneath, in
/// one panel, since selecting a row selects both. Every edit is a command, so it can be undone. An input that isn't a
/// number doesn't change anything and says why; a number out of range is applied and the row shows the error loudly.
/// </summary>
public sealed class Inspector : UserControl
{
    private readonly AppStore _store;
    private readonly StackPanel _parameters = new() { Spacing = Tokens.SpaceS };
    private readonly StackPanel _properties = new() { Spacing = Tokens.SpaceXs };

    public Inspector(AppStore store)
    {
        _store = store;
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(Tokens.SpaceM),
                Spacing = Tokens.SpaceL,
                Children = { new PicksPanel(store), _parameters, _properties },
            },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        store.Changed += (before, after) =>
        {
            // Again when an evaluation finishes too: the steps editor's counts depend on the solid above.
            if (!ReferenceEquals(before.Sheet, after.Sheet) || before.Selected != after.Selected || before.Inspecting != after.Inspecting ||
                (before.Evaluating && !after.Evaluating))
            {
                BuildParameters();
            }

            if (!ReferenceEquals(before.Results, after.Results) || before.Selected != after.Selected || !ReferenceEquals(before.Sheet, after.Sheet))
            {
                BuildProperties();
            }
        };
        BuildParameters();
        BuildProperties();
    }

    private AppState S => _store.State;
    private Registry Registry => _store.Registry;

    // ----- Parameters

    private void BuildParameters()
    {
        // Rebuilding replaces the editors; if one had the focus, give it to its replacement so Tab keeps working.
        var focused = (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control)?.Name;
        _parameters.Children.Clear();
        if (S.SelectedRow is not { } row)
        {
            _parameters.Children.Add(Ui.Text(S.Sheet.Rows.Count == 0 ? "Add a row to start: Ctrl+K, or the button above." : "Select a row to see its parameters.", colour: Tokens.Muted));
            return;
        }

        var op = Registry.Find(row.Operation);
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS };
        if (op is not null && Icons.Has(op.Icon))
        {
            title.Children.Add(Icons.Create(op.Icon, 18));
        }

        title.Children.Add(Ui.Text($"{op?.DisplayName ?? row.Operation}", Tokens.TextTitle, weight: FontWeight.SemiBold));
        title.Children.Add(Ui.Text($"row {S.Sheet.IndexOf(row.Id) + 1}", Tokens.TextSmall, Tokens.Muted));
        _parameters.Children.Add(title);
        if (op is null)
        {
            _parameters.Children.Add(Ui.Text($"Swarf doesn't know the operation \"{row.Operation}\".", colour: Tokens.Error));
            return;
        }

        if (op.Documentation.Length > 0)
        {
            var doc = Ui.Text(op.Documentation, Tokens.TextSmall, Tokens.Muted);
            doc.TextWrapping = TextWrapping.Wrap;
            _parameters.Children.Add(doc);
        }

        _parameters.Children.Add(Field("Name", NameEditor(row), null));
        var selectorRow = Selectors.OfOperation(op.Id);
        foreach (var p in op.Parameters)
        {
            if (selectorRow is { } of && p.Name == "steps")
            {
                var input = row.Arguments.TryGetValue("shape", out var shape) ? Shown.SolidOf(S, S.Sheet.IndexOf(row.Id), shape) : null;
                _parameters.Children.Add(Field("Steps", StepsEditor(row, null, row.Arguments, of, input), p.Documentation));
            }
            else if (selectorRow is not null && p.Name == "fingerprint")
            {
                continue; // kept by the steps editor and the "remember" button, not typed
            }
            else
            {
                _parameters.Children.Add(Field(p.DisplayName, ParameterEditor(row, p), p.Documentation));
            }
        }

        if (focused is not null && this.FindDescendantOfType<Control>(c => c.Name == focused) is { } again)
        {
            again.Focus();
        }
    }

    private static Control Field(string label, Control editor, string? tip)
    {
        var name = Ui.Label(label);
        if (!string.IsNullOrEmpty(tip))
        {
            ToolTip.SetTip(name, tip);
        }

        return new StackPanel { Spacing = 2, Children = { name, editor } };
    }

    private Control NameEditor(Row row)
    {
        var box = new TextBox { Text = row.Name ?? "", PlaceholderText = "No name (optional)", Name = "Edit.name" };
        var error = Ui.Text("", Tokens.TextSmall, Tokens.Error);
        error.IsVisible = false;
        void Commit()
        {
            var problem = Commands.CheckName(S.Sheet, row.Id, box.Text);
            error.Text = problem ?? "";
            error.IsVisible = problem is not null;
            if (problem is null)
            {
                _store.Dispatch(s => Commands.Rename(s, row.Id, box.Text));
            }
        }

        OnCommit(box, Commit);
        return new StackPanel { Children = { box, error } };
    }

    /// <summary>Runs <paramref name="commit"/> on Enter and when the box loses the focus.</summary>
    private static void OnCommit(TextBox box, Action commit)
    {
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                commit();
                e.Handled = true;
            }
        };
        box.LostFocus += (_, _) => commit();
    }

    private Control ParameterEditor(Row row, Parameter p)
    {
        var argument = row.Arguments.TryGetValue(p.Name, out var a) ? a : null;
        switch (p.Kind)
        {
            case ValueKind.Choice:
                return ChoiceEditor(p, argument, choice => _store.Dispatch(s => Commands.SetArgument(s, row.Id, p.Name, choice)), $"Edit.{p.Name}");
            case ValueKind.Number or ValueKind.Vector or ValueKind.Part or ValueKind.Edges or ValueKind.Faces:
                return SourcedEditor(row, p, argument);
            case ValueKind.Boolean:
            {
                var check = new CheckBox { IsChecked = argument is Literal { Value: BooleanValue { Boolean: true } }, Name = $"Edit.{p.Name}" };
                check.IsCheckedChanged += (_, _) => _store.Dispatch(s => Commands.SetArgument(s, row.Id, p.Name, new Literal(new BooleanValue(check.IsChecked == true))));
                return check;
            }

            default:
            {
                var box = new TextBox { Text = argument is Literal { Value: TextValue t } ? t.Text : "", Name = $"Edit.{p.Name}" };
                OnCommit(box, () => _store.Dispatch(s => Commands.SetArgument(s, row.Id, p.Name, new Literal(new TextValue(box.Text ?? "")))));
                return box;
            }
        }
    }

    private static ComboBox ChoiceEditor(Parameter p, Argument? argument, Action<Argument> set, string name)
    {
        var choices = p.Choices ?? [];
        var current = argument is Literal { Value: ChoiceValue c } ? c.Choice : (p.Default as ChoiceValue)?.Choice;
        var combo = new ComboBox { ItemsSource = choices, SelectedItem = current, HorizontalAlignment = HorizontalAlignment.Stretch, Name = name };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is string chosen && chosen != current)
            {
                set(new Literal(new ChoiceValue(chosen)));
            }
        };
        return combo;
    }

    /// <summary>Where an input comes from: a value typed here, an inline selector, the row above, or a row above by
    /// name. Rows are offered only if their operation gives the right kind of result.</summary>
    private sealed record Source(string Label, Func<Argument?>? Make, RowId? Row)
    {
        public override string ToString() => Label;
    }

    private Control SourcedEditor(Row row, Parameter p, Argument? argument)
    {
        var index = S.Sheet.IndexOf(row.Id);
        var sources = new List<Source>();
        var literal = p.Kind is ValueKind.Number or ValueKind.Vector;
        var selector = p.Kind is ValueKind.Edges or ValueKind.Faces;
        if (literal)
        {
            sources.Add(new Source("A value", () => new Literal(p.Default ?? (p.Kind == ValueKind.Vector ? new VectorValue(0, 0, 0) : new NumberValue(0, p.Dimension ?? Dimension.None))), null));
        }

        if (selector)
        {
            sources.Add(new Source("A selector", () => new Call(p.Kind == ValueKind.Edges ? "select.edges" : "select.faces", 1,
                Core.Sheets.Row.Args(("shape", Above.Instance), ("group", new Literal(new ChoiceValue("Z"))), ("pick", new Literal(new ChoiceValue("last"))))), null));
        }

        if (index > 0)
        {
            sources.Add(new Source("The row above", () => Above.Instance, null));
        }

        for (var i = 0; i < index; i++)
        {
            var r = S.Sheet.Rows[i];
            if (Registry.Find(r.Operation)?.Output == p.Kind)
            {
                sources.Add(new Source($"{r.Name ?? RowText.Describe(S.Sheet, Registry, r)} (row {i + 1})", null, r.Id));
            }
        }

        var current = argument switch
        {
            Literal => sources.FirstOrDefault(x => x.Label == "A value"),
            Call => sources.FirstOrDefault(x => x.Label == "A selector"),
            Above => sources.FirstOrDefault(x => x.Label == "The row above"),
            RowReference r => sources.FirstOrDefault(x => x.Row == r.Row),
            _ => null,
        };
        var panel = new StackPanel { Spacing = Tokens.SpaceXs };
        if (sources.Count > 1 || current is null)
        {
            var combo = new ComboBox
            {
                ItemsSource = sources, SelectedItem = current, HorizontalAlignment = HorizontalAlignment.Stretch,
                PlaceholderText = $"Choose {Describe(p.Kind)}…", Name = $"Source.{p.Name}",
            };
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedItem is Source chosen && chosen != current)
                {
                    _store.Dispatch(s => chosen.Row is { } target
                        ? Commands.Reference(s, Registry, row.Id, p.Name, target)
                        : Commands.SetArgument(s, row.Id, p.Name, chosen.Make!()));
                }
            };
            panel.Children.Add(combo);
        }

        switch (argument)
        {
            case Literal { Value: NumberValue n }:
                panel.Children.Add(NumberEditor(p, n, v => _store.Dispatch(s => Commands.SetArgument(s, row.Id, p.Name, new Literal(v))), $"Edit.{p.Name}"));
                break;
            case Literal { Value: VectorValue v }:
                panel.Children.Add(VectorEditor(v, value => _store.Dispatch(s => Commands.SetArgument(s, row.Id, p.Name, new Literal(value))), p.Name));
                break;
            case Call call:
                panel.Children.Add(SelectorEditor(row, p, call));
                break;
            case null when p.Default is null:
                panel.Children.Add(Ui.Text($"Needs {Describe(p.Kind)}.", Tokens.TextSmall, Tokens.Error));
                break;
        }

        return panel;
    }

    private static string Describe(ValueKind kind) => kind switch
    {
        ValueKind.Part => "a solid",
        ValueKind.Edges => "edges",
        ValueKind.Faces => "faces",
        ValueKind.Vector => "an offset",
        _ => "a number",
    };

    private static Control NumberEditor(Parameter p, NumberValue n, Action<NumberValue> set, string name)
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
        OnCommit(box, () =>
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

    private static Control VectorEditor(VectorValue v, Action<VectorValue> set, string name)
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
            OnCommit(boxes[i], () =>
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

    /// <summary>An inline selector's own inputs (C14): which solid it selects from, and its steps.</summary>
    private Control SelectorEditor(Row row, Parameter p, Call call)
    {
        var panel = new StackPanel { Spacing = Tokens.SpaceXs, Margin = new Thickness(Tokens.SpaceM, Tokens.SpaceXs, 0, 0) };
        if (Selectors.OfOperation(call.Operation) is not { } of)
        {
            panel.Children.Add(Ui.Text($"Unknown selector \"{call.Operation}\".", Tokens.TextSmall, Tokens.Error));
            return panel;
        }

        var index = S.Sheet.IndexOf(row.Id);
        var options = new List<Source>();
        if (index > 0)
        {
            options.Add(new Source("The row above", () => Above.Instance, null));
        }

        for (var i = 0; i < index; i++)
        {
            var r = S.Sheet.Rows[i];
            if (Registry.Find(r.Operation)?.Output == ValueKind.Part)
            {
                options.Add(new Source($"{r.Name ?? RowText.Describe(S.Sheet, Registry, r)} (row {i + 1})", null, r.Id));
            }
        }

        var current = call.Arguments.TryGetValue("shape", out var a) ? a : null;
        var selected = current switch
        {
            Above => options.FirstOrDefault(o => o.Make is not null),
            RowReference rr => options.FirstOrDefault(o => o.Row == rr.Row),
            _ => null,
        };
        var combo = new ComboBox { ItemsSource = options, SelectedItem = selected, HorizontalAlignment = HorizontalAlignment.Stretch, Name = $"Source.{p.Name}.shape" };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is not Source chosen || chosen == selected)
            {
                return;
            }

            // Name a row first if it needs a name (C7), then point the selector at it, as one undo step.
            _store.Dispatch(s =>
            {
                var sheet = chosen.Row is { } target ? s.Sheet.EnsureNamed(target, Registry.Find(s.Sheet[target].Operation)?.NameStem ?? "row") : s.Sheet;
                Argument shape = chosen.Row is { } t ? new RowReference(t) : chosen.Make!()!;
                var changed = sheet[row.Id].WithArgument(p.Name, call with { Arguments = call.Arguments.SetItem("shape", shape) });
                return Commands.Edit(s, sheet.Replace(changed));
            });
        };
        panel.Children.Add(Field("Of", combo, "The solid it selects from."));

        var input = current is null ? null : Shown.SolidOf(S, index, current);
        panel.Children.Add(StepsEditor(row, p.Name, call.Arguments, of, input));

        var inspecting = S.Inspecting == p.Name;
        var show = new ToggleButton
        {
            IsChecked = inspecting, Name = $"Show.{p.Name}", Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(Tokens.RadiusS),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs,
                Children = { Icons.Create(Icons.Search, 14), Ui.Text(inspecting ? "Showing what it selects" : "Show what it selects") },
            },
        };
        show.IsCheckedChanged += (_, _) => _store.Dispatch(s => Commands.Inspect(s, show.IsChecked == true ? p.Name : null));
        panel.Children.Add(show);

        var border = new Border { Child = panel, BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(Tokens.SpaceS, 0, 0, 0) };
        return border.Token(Border.BorderBrushProperty, Tokens.Border);
    }

    /// <summary>
    /// A selector's steps, edited step by step with a live count (C14: the wizard): each step in words with a button
    /// to remove it, a list of steps to add, each with what it would leave, and the steps' text for typing them.
    /// Every edit re-remembers the fingerprint, since the user meant the new selection.
    /// </summary>
    private Control StepsEditor(Row row, string? parameter, IReadOnlyDictionary<string, Argument> arguments, SelectorOf of, (RowId Row, Part Part)? input)
    {
        var what = of == SelectorOf.Edges ? "edges" : "faces";
        var name = parameter ?? "steps";
        var steps = Selectors.StepsOf(arguments);
        var text = arguments.TryGetValue("steps", out var a) && a is Literal { Value: TextValue t } ? t.Text : "";
        var panel = new StackPanel { Spacing = Tokens.SpaceXs };

        void Set(SelectorSteps changed) => _store.Dispatch(s =>
            Commands.SetSteps(s, row.Id, parameter, changed, input is { } i ? Selectors.FingerprintOf(i.Part, of, changed) : ""));

        int? Count(SelectorSteps candidate)
        {
            if (input is not { } i)
            {
                return null;
            }

            try
            {
                return SelectorSearch.Selected(i.Part, of, candidate).Length;
            }
            catch (SelectorException)
            {
                return null;
            }
        }

        // The live count.
        string summary;
        var colour = Tokens.Text;
        if (steps is null)
        {
            (summary, colour) = ("These steps can't be read; see the text below.", Tokens.Error);
        }
        else if (input is null)
        {
            (summary, colour) = ("The solid it selects from isn't worked out yet.", Tokens.Muted);
        }
        else
        {
            (summary, colour) = Count(steps) switch
            {
                null => ("These steps can't be applied to the solid.", Tokens.Error),
                0 => ($"Selects no {what}.", Tokens.Error),
                1 => ($"Selects 1 {what[..^1]}.", Tokens.Text),
                var n => ($"Selects {n} {what}.", Tokens.Text),
            };
        }

        var count = Ui.Text(summary, Tokens.TextBody, colour, FontWeight.SemiBold);
        count.Name = $"Count.{name}";
        panel.Children.Add(count);

        // The steps, each removable.
        if (steps is { Numbers: { } numbers })
        {
            var by = Ui.Text($"By number: {what} {string.Join(", ", numbers)}. After a change above, the numbers can mean other {what}.", Tokens.TextSmall, Tokens.Warning);
            by.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(by);
        }
        else if (steps is not null)
        {
            if (steps.Steps.Count == 0)
            {
                panel.Children.Add(Ui.Text($"No steps: all {what}.", Tokens.TextSmall, Tokens.Muted));
            }

            for (var i = 0; i < steps.Steps.Count; i++)
            {
                var at = i;
                var line = new DockPanel();
                var remove = Ui.IconButton(Icons.X, "Remove this step", () => Set(SelectorSteps.Of(steps.Steps.Where((_, j) => j != at))), $"Remove.{name}.{i + 1}");
                DockPanel.SetDock(remove, Dock.Right);
                line.Children.Add(remove);
                line.Children.Add(Ui.Text($"{i + 1}. {Selectors.Describe(steps.Steps[i])}"));
                ToolTip.SetTip(line, steps.Steps[i].ToString());
                panel.Children.Add(line);
            }

            // Steps to add, with how many each would leave; none that would leave nothing.
            var candidates = Candidates(of).Select(c => new StepChoice(c, Count(steps.Then(c)))).Where(c => c.Count is null or > 0).ToList();
            var add = new ComboBox
            {
                ItemsSource = candidates, PlaceholderText = "Add a step…", HorizontalAlignment = HorizontalAlignment.Stretch, Name = $"AddStep.{name}",
            };
            add.SelectionChanged += (_, _) =>
            {
                if (add.SelectedItem is StepChoice chosen)
                {
                    Set(steps.Then(chosen.Step));
                }
            };
            panel.Children.Add(add);
        }

        // The steps' text: Kerf's selector language, as the C# reads.
        var box = new TextBox
        {
            Text = text, FontFamily = new FontFamily("Consolas, Menlo, monospace"), FontSize = Tokens.TextSmall, Name = $"StepsText.{name}",
            PlaceholderText = $"(all {what})",
        };
        var problem = Ui.Text("", Tokens.TextSmall, Tokens.Error);
        problem.TextWrapping = TextWrapping.Wrap;
        problem.IsVisible = false;
        OnCommit(box, () =>
        {
            try
            {
                var parsed = SelectorSteps.Parse(box.Text);
                problem.IsVisible = false;
                if (parsed.ToString() != text)
                {
                    Set(parsed);
                }
            }
            catch (SelectorException e)
            {
                problem.Text = e.Message;
                problem.IsVisible = true;
            }
        });
        panel.Children.Add(box);
        panel.Children.Add(problem);
        return panel;
    }

    /// <summary>A step the wizard offers, with how many it would leave.</summary>
    private sealed record StepChoice(Selector.Step Step, int? Count)
    {
        public override string ToString() => Count is { } n ? $"{Selectors.Describe(Step)}  (→ {n})" : Selectors.Describe(Step);
    }

    private static IEnumerable<Selector.Step> Candidates(SelectorOf of)
    {
        if (of == SelectorOf.Edges)
        {
            yield return new Selector.OfGeomType(GeomType.Line);
            yield return new Selector.OfGeomType(GeomType.Circle);
        }
        else
        {
            yield return new Selector.OfGeomType(GeomType.Plane);
            yield return new Selector.OfGeomType(GeomType.Cylinder);
        }

        foreach (var axis in new[] { Axis.Z, Axis.X, Axis.Y })
        {
            yield return new Selector.ParallelTo(axis);
        }

        foreach (var axis in new[] { Axis.Z, Axis.X, Axis.Y })
        {
            yield return new Selector.GroupByAxis(axis, -1);
            yield return new Selector.GroupByAxis(axis, 0);
        }

        var size = of == SelectorOf.Edges ? ShapeKey.Length : ShapeKey.Area;
        yield return new Selector.GroupByKey(size, -1);
        yield return new Selector.GroupByKey(size, 0);
        yield return new Selector.GroupByKey(ShapeKey.Radius, -1);
        yield return new Selector.GroupByKey(ShapeKey.Radius, 0);
    }

    // ----- Properties of the result

    private void BuildProperties()
    {
        _properties.Children.Clear();
        if (S.SelectedRow is not { } row)
        {
            return;
        }

        _properties.Children.Add(Ui.Rule());
        _properties.Children.Add(Ui.Text("Result", Tokens.TextBody, weight: FontWeight.SemiBold));
        switch (S.ResultOf(row.Id))
        {
            case null:
                _properties.Children.Add(Ui.Text("Working it out…", colour: Tokens.Muted));
                break;
            case ErrorValue e:
            {
                var message = Ui.Text(e.Message, colour: e.Code == "swarf.not-run" ? Tokens.Muted : Tokens.Error);
                message.TextWrapping = TextWrapping.Wrap;
                message.Name = "Result.error";
                _properties.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS,
                    Children = { Icons.Create(Icons.CircleAlert, 16, Tokens.Error), message },
                });
                _properties.Children.Add(Property("Code", e.Code));
                break;
            }

            case PartValue part:
                PartProperties(part.Part);
                Warnings(row, part);
                break;
            case var value:
                _properties.Children.Add(Property(value.Kind.ToString(), value.Summary));
                Warnings(row, value);
                break;
        }
    }

    /// <summary>The result's warnings (loud, not wrong), and for a selection that has changed, a way to accept it.</summary>
    private void Warnings(Row row, Value value)
    {
        foreach (var warning in value.Warnings)
        {
            var text = Ui.Text(warning, Tokens.TextBody, Tokens.Warning);
            text.TextWrapping = TextWrapping.Wrap;
            text.Name = "Result.warning";
            var icon = Icons.Create(Icons.CircleAlert, 16, Tokens.Warning);
            icon.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
            DockPanel.SetDock(icon, Dock.Left);
            _properties.Children.Add(new DockPanel { Children = { icon, text } });
        }

        if (value.Warnings.Any(w => w.Contains("unlike when it was made", StringComparison.Ordinal)))
        {
            var remember = Ui.Button("Remember this selection", () => _store.Dispatch(s => Remember(s, row.Id)));
            remember.Name = "Remember";
            ToolTip.SetTip(remember, "Accept what the selector selects now, so it warns only if it changes again.");
            _properties.Children.Add(remember);
        }
    }

    /// <summary>Re-remembers the fingerprints of a row's selectors (its own, or those in its parameters), as one step.</summary>
    private AppState Remember(AppState s, RowId id)
    {
        if (s.Sheet.IndexOf(id) < 0)
        {
            return s;
        }

        var row = s.Sheet[id];
        var index = s.Sheet.IndexOf(id);
        string Print(IReadOnlyDictionary<string, Argument> arguments, SelectorOf of) =>
            arguments.TryGetValue("shape", out var shape) && Shown.SolidOf(s, index, shape) is { } input && Selectors.StepsOf(arguments) is { } steps
                ? Selectors.FingerprintOf(input.Part, of, steps)
                : "";
        var changed = row;
        if (Selectors.OfOperation(row.Operation) is { } own)
        {
            changed = changed.WithArgument("fingerprint", new Literal(new TextValue(Print(row.Arguments, own))));
        }

        foreach (var (name, argument) in row.Arguments)
        {
            if (argument is Call call && Selectors.OfOperation(call.Operation) is { } of)
            {
                changed = changed.WithArgument(name, call with { Arguments = call.Arguments.SetItem("fingerprint", new Literal(new TextValue(Print(call.Arguments, of)))) });
            }
        }

        return Commands.Edit(s, s.Sheet.Replace(changed));
    }

    private void PartProperties(Part part)
    {
        _properties.Children.Add(Property("Volume", $"{NumberValue.Format(part.Volume)} mm³"));
        _properties.Children.Add(Property("Surface area", $"{NumberValue.Format(part.Area)} mm²"));
        var b = part.Bounds();
        _properties.Children.Add(Property("Size", $"{NumberValue.Format(b.Max.X - b.Min.X)} × {NumberValue.Format(b.Max.Y - b.Min.Y)} × {NumberValue.Format(b.Max.Z - b.Min.Z)} mm"));
        _properties.Children.Add(Property("Faces, edges, vertices", $"{part.Faces().Count}, {part.Edges().Count}, {part.Vertices().Count}"));
    }

    private static Control Property(string name, string value)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("140,*") };
        grid.Children.Add(Ui.Label(name));
        var v = Ui.Text(value, Tokens.TextBody);
        v.TextWrapping = TextWrapping.Wrap;
        Grid.SetColumn(v, 1);
        grid.Children.Add(v);
        return grid;
    }
}

internal static class Fluent
{
    /// <summary>Does something to an object and returns it, for building controls in one expression.</summary>
    public static T Also<T>(this T value, Action<T> action)
    {
        action(value);
        return value;
    }

    public static T? FindDescendantOfType<T>(this Visual root, Func<T, bool> match) where T : Visual
    {
        foreach (var child in root.GetVisualChildren())
        {
            if (child is T t && match(t))
            {
                return t;
            }

            if (child.FindDescendantOfType(match) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
