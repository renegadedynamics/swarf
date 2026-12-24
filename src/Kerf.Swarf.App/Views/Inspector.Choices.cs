using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using static Kerf.Swarf.App.Views.Editors;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// Choices that can be driven (D15 of docs/format-4.md), the document's screw table and its export settings (D18): a
/// choice's list offers its options and the Choice nodes that can drive it; a Choice node edits the options it offers; a
/// Hole's size shows the document's row with its figures, each an edit to the document; and with nothing selected, what
/// the document's exports are made to.
/// </summary>
public sealed partial class Inspector
{
    /// <summary>Keeps a row of the document's as one of the maker's own, in the preferences (MainView): offered to every
    /// later document. Without it (a view made alone) the button isn't shown.</summary>
    public Action<TableKind, TableRow>? KeepRow { get; set; }

    /// <summary>Forgets one of the maker's own rows, in the preferences (MainView): the way back from
    /// <see cref="KeepRow"/>. Documents holding the row keep it.</summary>
    public Action<TableKind, string>? ForgetRow { get; set; }

    /// <summary>One entry of a choice's list: an option, by its key; a Choice node that can drive it; or no argument, for one that
    /// may be left out.</summary>
    private sealed record ChoiceItem(string Text, Argument? Argument)
    {
        public override string ToString() => Text;
    }

    /// <summary>
    /// A node's choice: its options, the rows of the document's table and of Swarf's where the choice is a screw size,
    /// and every Choice node above that can drive it (each of whose options is one of the parameter's), "From screw".
    /// Choosing one sets the choice, written in or by reference.
    /// </summary>
    private Control DrivenChoiceEditor(Node node, Parameter p, Argument? argument)
    {
        // A call's input that reaches a Hole's size inside the function is a size too (D18): its options are the rows.
        var reads = Rows.Reached(S.Graph, _store.Registry, node.Operation, p.Name);
        var items = new List<ChoiceItem>();
        if (p.Optional && argument is not null)
        {
            items.Add(new ChoiceItem(NotGivenChoice, null)); // one given can be left out again (an STL's Unit)
        }

        foreach (var option in p.Choices ?? reads?.Choices ?? [])
        {
            items.Add(new ChoiceItem(option.Name, new Literal(new ChoiceValue(option.Key))));
        }

        if (reads?.Table is { } table)
        {
            // The document's rows first: what it holds. Then Swarf's and the maker's it hasn't, copied in when chosen (D18).
            var held = S.Graph.Table(table)?.Rows.Select(r => r.Key).ToList() ?? [];
            items.InsertRange(items.FindIndex(i => i.Argument is not null) is var first and >= 0 ? first : items.Count, held.Select(k => new ChoiceItem(k, new Literal(new ChoiceValue(k)))));
            items.AddRange(S.Library.Rows(table).Where(r => !held.Contains(r.Key))
                .Select(r => new ChoiceItem($"{r.Key} (from {(S.Library.IsMakers(table, r.Key) ? "your" : "Swarf's")} table)", new Literal(new ChoiceValue(r.Key)))));
        }

        foreach (var (visible, owner) in Tree.Visible(S.Graph, node.Id))
        {
            if (!owner && visible.Operation == BuiltIn.ChoiceNode && visible.Name is { } name &&
                visible.Arguments.GetValueOrDefault("value") is Literal { Value: ChoiceValue { Of: { } of } } &&
                (reads?.Table is not null || p.Choices is null || of.All(k => p.Option(k) is not null)))
            {
                items.Add(new ChoiceItem($"From {name} ({string.Join(", ", of.Select(k => p.Option(k)?.Name ?? k))})", new NodeReference(visible.Id)));
            }
        }

        // Inside a function, its choice inputs: the call gives the choice (C8).
        if (Tree.FunctionOf(S.Graph, node.Id) is { } function)
        {
            items.AddRange(function.Inputs.Where(i => i.Kind == ValueKind.Choice).Select(i => new ChoiceItem($"Input {i.Name}", new Input(i.Name))));
        }

        var given = argument ?? (p.Default is { } d ? new Literal(d) : null);
        var current = items.FirstOrDefault(i => i.Argument is { } offered && given is not null && (given is Input ? Equals(offered, given) : Literals.Same(offered, given)));
        if (current is null && given is Literal { Value: ChoiceValue missing })
        {
            // A key the list doesn't hold (a row the document hasn't): shown as it is, so the box never claims another.
            current = new ChoiceItem(reads?.Table is null ? missing.Choice : $"{missing.Choice} (no row)", given);
            items.Insert(0, current);
        }

        var combo = new ComboBox { ItemsSource = items, SelectedItem = current, HorizontalAlignment = HorizontalAlignment.Stretch, Name = $"Edit.{p.Name}" };
        if (current is null && p.Optional)
        {
            // A choice that may be left out, and is (an STL's unit not given): the box says so, never claiming an option.
            combo.PlaceholderText = "Not given";
        }

        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is ChoiceItem chosen && chosen != current)
            {
                _store.Dispatch(s => Commands.SetArgument(s, node.Id, p.Name, chosen.Argument, _store.Registry));
            }
        };

        // The row of the size it has now, however it arrives: written in, from a Choice node, or through the call the
        // function is previewed with; and where the document hasn't that row, the button that adds it.
        if (reads?.Table is not { } rows || Rows.Now(S, _store.Registry, node.Id, p.Name) is not { } key || reads.Option(key) is not null)
        {
            return combo;
        }

        return new StackPanel { Spacing = Tokens.SpaceXs, Children = { combo, RowEditor(rows, key) } };
    }

    /// <summary>
    /// The document's row for a size (D18): each figure in a box, as the document holds it, with its unit; changing one
    /// is an edit to the document, undoable, that changes every node reading the row. Where the document has no row, a
    /// button copies the app's, if it has one. And a way to keep the row as the maker's own, for later documents.
    /// </summary>
    private Control RowEditor(TableKind table, string key)
    {
        var panel = new StackPanel { Spacing = 2 };
        if (S.Graph.Row(table, key) is not { } row)
        {
            if (S.Library.Row(table, key) is not null)
            {
                var add = Ui.Button($"Add {key} from {(S.Library.IsMakers(table, key) ? "your" : "Swarf's")} table", () => _store.Dispatch(s => Commands.AddRow(s, table, key)));
                add.Name = "AddRow";
                add.HorizontalAlignment = HorizontalAlignment.Left;
                panel.Children.Add(add);
            }
            else
            {
                panel.Children.Add(Ui.Text($"Neither this document's {table.Name} nor Swarf's has {key}.", Tokens.TextSmall, Tokens.Error));
            }

            return panel;
        }

        var note = Ui.Text($"This document's {key}. Its source: {row.Source}. A change here changes every hole of this size.", Tokens.TextSmall, Tokens.Muted);
        note.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        panel.Children.Add(note);
        foreach (var column in table.Columns)
        {
            var literal = row.Values[column.Key];
            var shown = Expressions.Number(literal);
            var box = new TextBox { Text = shown, Name = $"Row.{column.Key}", MinWidth = 80 };
            var problem = Editors.About(Editors.Problem($"RowProblem.{column.Key}"), box);
            Ui.OnCommit(box, () =>
            {
                var text = box.Text ?? "";
                if (text == shown)
                {
                    return;
                }

                var parsed = Expressions.ParseField(S.Graph, null, text, column.Dimension);
                if (parsed.Argument is not Literal { Value: NumberValue n } typed || n.Dimension != column.Dimension || !(n.Number > 0))
                {
                    Say(problem, $"\"{text}\" can't be the {column.Name.ToLowerInvariant()}: {parsed.Problem ?? $"it is {Parameter.Describe(column.Dimension)} more than nothing"}. It is still {shown}.");
                    return;
                }

                Say(problem, null);
                _store.Dispatch(s => s.Graph.Row(table, key) is { } now ? Commands.SetRow(s, table, now.With(column.Key, typed)) : s);
            });
            panel.Children.Add(Field(column.Name, new StackPanel { Spacing = 2, Children = { box, problem } }, null));
        }

        // Figures that give away a slip (34 typed for 3.4) are said here, where they are mended, as the hole says them.
        foreach (var doubt in table.Doubts(row, S.Graph.Tables))
        {
            var said = Ui.Text(InWords.In(doubt, S.Graph.Settings), Tokens.TextSmall, Tokens.Warning);
            said.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            said.Name = "RowDoubt";
            panel.Children.Add(said);
        }

        if (KeepRow is { } keep)
        {
            var mine = Ui.Button("Keep as my own row", () => keep(table, row));
            mine.Name = "KeepRow";
            mine.HorizontalAlignment = HorizontalAlignment.Left;
            ToolTip.SetTip(mine, $"Offer this {key} to every new hole in later documents, in place of Swarf's. This document is unchanged.");
            panel.Children.Add(mine);
        }

        if (ForgetRow is { } forget && S.Library.IsMakers(table, key))
        {
            var back = Ui.Button("Forget my own row", () => forget(table, key));
            back.Name = "ForgetRow";
            back.HorizontalAlignment = HorizontalAlignment.Left;
            ToolTip.SetTip(back, $"Later documents are offered Swarf's {key} again. Documents that hold your {key} already, this one too, keep it.");
            panel.Children.Add(back);
        }

        return panel;
    }

    /// <summary>The buttons that add, from the app's table, each size the node has now that the document has no row for:
    /// what the error <c>swarf.no-row</c> says to do, under it.</summary>
    private void AddMissingRows(Node node)
    {
        if (Commands.OperationOf(S.Graph, _store.Registry, node.Operation) is not { } op)
        {
            return;
        }

        foreach (var p in op.Parameters)
        {
            if (Rows.Reached(S.Graph, _store.Registry, node.Operation, p.Name) is { Table: { } table } reads &&
                Rows.Now(S, _store.Registry, node.Id, p.Name) is { } key && reads.Option(key) is null && S.Graph.Row(table, key) is null &&
                S.Library.Row(table, key) is not null)
            {
                var add = Ui.Button($"Add {key} from {(S.Library.IsMakers(table, key) ? "your" : "Swarf's")} table", () => _store.Dispatch(s => Commands.AddRow(s, table, key)));
                add.Name = "ErrorAddRow";
                add.HorizontalAlignment = HorizontalAlignment.Left;
                _properties.Children.Add(add);
            }
        }
    }

    /// <summary>
    /// A Choice node's value (D15): which of its options it holds, and the options themselves, typed with commas between.
    /// Taking away the option it holds gives it the first left.
    /// </summary>
    private Control ChoiceNodeEditor(Node node, Parameter p, Argument? argument)
    {
        var held = argument is Literal { Value: ChoiceValue { Of: not null } c } ? c : (ChoiceValue)p.Default!;
        // What it holds as a state holds it: each change is made to that, never to the value this editor was built with,
        // so what was changed meanwhile (an assistant's choice, its options) stands.
        ChoiceValue Now(AppState s) =>
            s.Graph.Find(node.Id)?.Node.Arguments.GetValueOrDefault(p.Name) is Literal { Value: ChoiceValue { Of: not null } now } ? now : (ChoiceValue)p.Default!;
        var combo = new ComboBox { ItemsSource = held.Of, SelectedItem = held.Choice, HorizontalAlignment = HorizontalAlignment.Stretch, Name = $"Edit.{p.Name}" };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is string chosen && chosen != held.Choice)
            {
                _store.Dispatch(s => Commands.SetArgument(s, node.Id, p.Name, new Literal(Now(s) with { Choice = chosen }), _store.Registry));
            }
        };

        var shown = string.Join(", ", held.Of!);
        var options = new TextBox { Text = shown, Name = "Edit.options", PlaceholderText = "M3, M4" };
        var problem = Editors.About(Editors.Problem("Problem.options"), options);
        Ui.OnCommit(options, () =>
        {
            var text = options.Text ?? "";
            if (text == shown)
            {
                return;
            }

            // Each spelled as a key already offered where it is one in another case: m3 is M3 (D15, D18).
            IReadOnlyList<string> of = [.. text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                                              .Select(k => Rows.Spelled(S.Graph, S.Library, _store.Registry, k))];
            var next = new ChoiceValue(of.Contains(held.Choice) ? held.Choice : of.FirstOrDefault() ?? "") { Of = of };
            if (BuiltIn.ChoiceProblem(next) is { } wrong)
            {
                Say(problem, $"\"{text}\" can't be its options: {wrong}. They are still {shown}.");
                return;
            }

            Say(problem, null);
            // The options typed, with the choice as the state holds it now where they still offer it.
            _store.Dispatch(s => Now(s).Choice is var choice && of.Contains(choice) && choice != next.Choice
                ? Commands.SetArgument(s, node.Id, p.Name, new Literal(next with { Choice = choice }), _store.Registry)
                : Commands.SetArgument(s, node.Id, p.Name, new Literal(next), _store.Registry));
        });
        return new StackPanel
        {
            Spacing = Tokens.SpaceXs,
            Children = { combo, Field("Options", new StackPanel { Spacing = 2, Children = { options, problem } }, "What it can hold, with commas between: M3, M4.") },
        };
    }

    /// <summary>
    /// What the document's exports are made to (D18), shown when no node is selected: the tolerance, how far a facet may
    /// stand off the true surface, and the angle between facets along a curve. Each an edit to the document, undoable,
    /// and never changed by exporting.
    /// </summary>
    private Control DocumentSettings()
    {
        var panel = new StackPanel { Spacing = Tokens.SpaceXs, Name = "DocumentSettings" };
        panel.Children.Add(Ui.Text("This document", Tokens.TextBody, weight: Avalonia.Media.FontWeight.SemiBold));
        var export = S.Graph.Settings.Export;
        foreach (var (name, label, tip, value, dimension) in new[]
                 {
                     ("tolerance", "Export tolerance", "How far an STL's, a 3MF's or a glTF's facets may stand off the true surface. Smaller is smoother and larger.",
                      export.Tolerance, Dimension.Length),
                     ("angle", "Export angle", "The most the facets turn from one to the next along a curve.", export.Angle, Dimension.Angle),
                 })
        {
            var shown = Expressions.Number(value);
            var box = new TextBox { Text = shown, Name = $"Export.{name}", MinWidth = 80 };
            var problem = Editors.About(Editors.Problem($"ExportProblem.{name}"), box);
            Ui.OnCommit(box, () =>
            {
                var text = box.Text ?? "";
                if (text == shown)
                {
                    return;
                }

                var parsed = Expressions.ParseField(S.Graph, null, text, dimension);
                var why = parsed.Argument is Literal typed ? InWords.In(ExportSettings.Problem(name, typed), S.Graph.Settings) : parsed.Problem ?? "write a number with its unit";
                if (why is not null || parsed.Argument is not Literal given)
                {
                    Say(problem, $"\"{text}\" can't be the {label.ToLowerInvariant()}: {why}. It is still {shown}.");
                    return;
                }

                Say(problem, null);
                _store.Dispatch(s => Commands.SetExport(s, name == "tolerance" ? s.Graph.Settings.Export with { Tolerance = given }
                                                                              : s.Graph.Settings.Export with { Angle = given }));
            });
            // A tolerance read from an earlier file that Swarf won't mesh to: said where it is set, until it is changed.
            if (name == "tolerance" && export.Unmet is { } unmet)
            {
                Say(problem, InWords.In(unmet, S.Graph.Settings));
            }

            panel.Children.Add(Field(label, new StackPanel { Spacing = 2, Children = { box, problem } }, tip));
        }

        if (S.Graph.Tables.Count > 0)
        {
            var named = Rows.Named(S.Graph, _store.Registry);
            foreach (var table in S.Graph.Tables)
            {
                var rows = Ui.Text($"Its {table.Kind.Name}: {string.Join(", ", table.Rows.Select(r => r.Key))}. Select a Hole of a size to change its figures.",
                                   Tokens.TextSmall, Tokens.Muted);
                rows.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
                rows.Name = $"Table.{table.Kind.Key}";
                panel.Children.Add(rows);

                // A row nothing names can be taken out: an edited one stays until the maker does (D18), as an unedited
                // one goes by itself once nothing names it.
                var unused = new WrapPanel();
                foreach (var row in table.Rows.Where(r => !named.Contains((table.Kind, r.Key))))
                {
                    var kind = table.Kind;
                    var key = row.Key;
                    var remove = Ui.Button($"Remove {key}", () => _store.Dispatch(s => Commands.RemoveRow(s, kind, key)));
                    remove.Name = $"RemoveRow.{key}";
                    remove.Margin = new Thickness(0, 0, Tokens.SpaceS, Tokens.SpaceXs);
                    ToolTip.SetTip(remove, $"Nothing in this document uses {key}: take it out of the document's {kind.Name}.");
                    unused.Children.Add(remove);
                }

                if (unused.Children.Count > 0)
                {
                    panel.Children.Add(unused);
                }
            }
        }

        return panel;
    }
}
