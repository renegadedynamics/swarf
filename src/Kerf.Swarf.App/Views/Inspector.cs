using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using static Kerf.Swarf.App.Views.Editors;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The inspector (vision.md): the selected node's parameters at the top, the properties of its result underneath, in
/// one panel, since selecting a node selects both. Every edit is a command, so it can be undone. An input that isn't a
/// number doesn't change anything and says why; a number out of range is applied and the node shows the error loudly.
/// </summary>
public sealed partial class Inspector : UserControl
{
    private readonly AppStore _store;
    private readonly StackPanel _parameters = new() { Spacing = Tokens.SpaceS };
    private readonly StackPanel _properties = new() { Spacing = Tokens.SpaceXs };

    /// <summary>Opens a page of the user guide, by its path under the guide (MainView.OpenGuideAsync).</summary>
    public Action<string>? OpenGuide { get; set; }

    /// <summary>
    /// Asks first where a removal changes what others use, then makes it (MainView.AskThenApplyAsync): given what it
    /// would do, from a state, and the removal. Without it (a view made alone), the removal is made at once, and what it
    /// changed is said afterwards.
    /// </summary>
    public Action<Func<AppState, Deletion?>, Func<AppState, AppState>>? AskFirst { get; set; }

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
            if (!ReferenceEquals(before.Graph, after.Graph) || before.Selected != after.Selected || before.Inspecting != after.Inspecting ||
                (before.Evaluating && !after.Evaluating))
            {
                BuildParameters();
            }

            if (!ReferenceEquals(before.Results, after.Results) || before.Selected != after.Selected || !ReferenceEquals(before.Graph, after.Graph))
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
        if (S.SelectedNode is not { } node)
        {
            _parameters.Children.Add(Ui.Text(Tree.Nodes(S).Count == 0 ? $"Add a node to start: {Ui.Keys("Ctrl+K")}, or the button above." : "Select a node to see its parameters.", colour: Tokens.Muted));
            return;
        }

        var op = Commands.OperationOf(S.Graph, Registry, node.Operation);
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS };
        if (op is not null && Icons.Has(op.Icon))
        {
            title.Children.Add(Icons.Create(op.Icon, 18));
        }

        title.Children.Add(Ui.Text($"{op?.DisplayName ?? node.Operation}", Tokens.TextTitle, weight: FontWeight.SemiBold));
        var label = Ui.Text(Tree.Label(S.Graph, node.Id), Tokens.TextSmall, Tokens.Muted);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Name = "NodeLabel";
        title.Children.Add(label);
        if (op is not null && OpenGuide is { } open)
        {
            // The operation's page in the user guide: everything about it, with a picture (F1 does the same).
            var help = Ui.IconButton(Icons.CircleHelp, $"{op.DisplayName} in the guide (F1)", () => open(Guide.OperationPage(op)), "OperationHelp");
            help.VerticalAlignment = VerticalAlignment.Center;
            title.Children.Add(help);
        }

        _parameters.Children.Add(title);
        if (op is null)
        {
            _parameters.Children.Add(Ui.Text($"Swarf doesn't know the operation \"{node.Operation}\".", colour: Tokens.Error));
            return;
        }

        if (op.Documentation.Length > 0)
        {
            var doc = Ui.Text(op.Documentation, Tokens.TextSmall, Tokens.Muted);
            doc.TextWrapping = TextWrapping.Wrap;
            _parameters.Children.Add(doc);
        }

        if (node.ByAssistant)
        {
            // The assistant's node, not yet looked over (C21): say so, with a way to accept it as it is.
            var note = Ui.Text("Added or changed by an assistant. Editing it accepts it too.", Tokens.TextSmall, Tokens.Accent);
            note.TextWrapping = TextWrapping.Wrap;
            note.VerticalAlignment = VerticalAlignment.Center;
            var accept = Ui.Button("Accept", () => _store.Dispatch(s => Commands.Accept(s, node.Id)));
            accept.Name = "Accept";
            DockPanel.SetDock(accept, Dock.Right);
            _parameters.Children.Add(new DockPanel { Children = { accept, note } });
        }

        if (op.Id == "value.number" && S.Graph.Find(node.Id) is { Owners.Count: 0, Function: null })
        {
            // Only a top-level number can be a parameter: it becomes an argument of the exported method (C8).
            var parameter = new CheckBox { IsChecked = node.IsParameter, Content = Ui.Text("A parameter of the graph"), Name = "Edit.parameter" };
            ToolTip.SetTip(parameter, "Exported as an argument of the C# method, with this value as its default.");
            parameter.IsCheckedChanged += (_, _) => _store.Dispatch(s => Commands.SetParameter(s, node.Id, parameter.IsChecked == true));
            _parameters.Children.Add(parameter);
        }

        if (op.Id == Flow.Switch)
        {
            _parameters.Children.Add(Field("Cases", CasesEditor(node), "The nodes of the case whose name matches the value run; else the default's."));
        }

        if (op.Id.StartsWith(Function.Prefix, StringComparison.Ordinal))
        {
            var edit = Ui.Button("Edit the function", () => _store.Dispatch(s => Commands.EditFunction(s, op.Id)));
            edit.Name = "EditFunction";
            edit.HorizontalAlignment = HorizontalAlignment.Left;
            _parameters.Children.Add(edit);
        }
        if (Commands.Swappable(op) is var (tool, target))
        {
            // A new Cut takes the node before as its tool and the solid before that as its target (D2 of
            // docs/format-4.md, rule 2): where that is the wrong way round, one press puts it right.
            var swap = Ui.Button($"Swap {op.Parameter(target)!.DisplayName.ToLowerInvariant()} and {op.Parameter(tool)!.DisplayName.ToLowerInvariant()}",
                                 () => _store.Dispatch(s => Commands.Swap(s, _store.Registry, node.Id)));
            swap.Name = "Swap";
            swap.HorizontalAlignment = HorizontalAlignment.Left;
            ToolTip.SetTip(swap, "Each takes what the other had. Only this node changes: what uses it still uses it.");
            _parameters.Children.Add(swap);
        }

        var selectorNode = Selectors.OfOperation(op.Id);
        foreach (var p in op.Parameters)
        {
            if (node.Arguments.GetValueOrDefault(p.Name) is Missing gone && op.Uses(p, node.Arguments))
            {
                // What this input used was deleted (D2): said here with what it was, beside the place to give it something else.
                var note = Ui.Text($"{p.DisplayName} is missing: {gone.Deleted} was deleted. It was {gone.Was}.", Tokens.TextSmall, Tokens.Error);
                note.TextWrapping = TextWrapping.Wrap;
                note.Name = $"Missing.{p.Name}";
                _parameters.Children.Add(note);
            }


            if (selectorNode is { } of && p.Name == "steps")
            {
                var input = node.Arguments.TryGetValue("shape", out var shape) ? Shown.SolidOf(S, node.Id, shape) : null;
                _parameters.Children.Add(Field("Steps", StepsEditor(node, null, node.Arguments, of, input), p.Documentation));
            }
            else if (selectorNode is not null && p.Name == "fingerprint")
            {
                continue; // kept by the steps editor and the "remember" button, not typed
            }
            else if (!op.Uses(p, node.Arguments))
            {
                continue; // not needed for this node's choice: a new solid has no target
            }
            else if (op.Id == "value.number" && p.Name == "kind")
            {
                continue; // beside the value's box, below
            }
            else if (op.Id == "value.number" && p.Name == "value" && op.Parameter("kind") is { } kindParameter)
            {
                // What a Number holds, beside its box (owner's ruling on #158): what a number typed there without a unit is.
                var kind = ChoiceEditor(kindParameter, node.Arguments.GetValueOrDefault("kind"),
                    choice => _store.Dispatch(s => Commands.SetArgument(s, node.Id, "kind", choice, _store.Registry)), "Edit.kind");
                kind.HorizontalAlignment = HorizontalAlignment.Left;
                kind.MinWidth = 96;
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = Tokens.SpaceXs };
                var value = ParameterEditor(node, p);
                row.Children.Add(value);
                Grid.SetColumn(kind, 1);
                kind.VerticalAlignment = VerticalAlignment.Top;
                row.Children.Add(kind);
                _parameters.Children.Add(Field(p.DisplayName, row, p.Documentation + " " + kindParameter.Documentation));
            }
            else
            {
                _parameters.Children.Add(Field(p.DisplayName, ParameterEditor(node, p), p.Documentation));
            }
        }

        // Sketch mode (part 3): drawing the sketch in the view, or finishing; from the sketch or any of its nodes. What's in
        // it, and how each part stands, is in the graph (docs/sketch-nodes.md), so the inspector lists none of it.
        if ((op.Id == Flow.Sketch ? node.Id : Tree.SketchOf(S.Graph, node.Id)) is { } sketchId)
        {
            var drawing = S.Sketching?.Node == sketchId;
            var draw = Ui.Button(drawing ? "Finish drawing" : "Draw in the view",
                                 () => _store.Dispatch(st => drawing ? SketchCommands.Exit(st) : SketchCommands.Enter(st, sketchId)), accent: !drawing);
            draw.Name = "SketchMode";
            draw.HorizontalAlignment = HorizontalAlignment.Left;
            _parameters.Children.Add(draw);
        }

        if (focused is not null && this.FindDescendantOfType<Control>(c => c.Name == focused) is { } again)
        {
            again.Focus();
        }
    }

    /// <summary>Runs <paramref name="commit"/> on Enter and when the box loses the focus.</summary>
    private Control ParameterEditor(Node node, Parameter p)
    {
        var argument = node.Arguments.TryGetValue(p.Name, out var a) ? a : null;
        switch (p.Kind)
        {
            case ValueKind.Choice:
                return ChoiceEditor(p, argument, choice => _store.Dispatch(s => Commands.SetArgument(s, node.Id, p.Name, choice, _store.Registry)), $"Edit.{p.Name}");
            case ValueKind.Number:
                return ExpressionEditor(node, p, argument);
            case ValueKind.Plane or ValueKind.Axis:
                return PlaneEditor(node, p, argument); // D10 of docs/format-4.md
            case ValueKind.Boolean when p.Condition:
                return ExpressionEditor(node, p, argument); // a condition: yes, no, or worked out (docs/expressions.md, part 2)
            case ValueKind.Number or ValueKind.Vector or ValueKind.Part or ValueKind.Sketch or ValueKind.Curve or ValueKind.Edges or ValueKind.Faces
                or ValueKind.Boolean or ValueKind.Any
                or ValueKind.List or ValueKind.Group:
                return SourcedEditor(node, p, argument);
            default:
            {
                var text = argument is Literal { Value: TextValue t } ? t.Text : (p.Default as TextValue)?.Text ?? "";
                var box = new TextBox { Text = text, Name = $"Edit.{p.Name}" };
                void Commit() => _store.Dispatch(s => Commands.SetArgument(s, node.Id, p.Name, new Literal(new TextValue(box.Text ?? ""))));
                if (p.Default is TextValue { Text: var usual } && usual.Contains('\n', StringComparison.Ordinal))
                {
                    // Text of many lines (a sketch's drawing): Enter is a new line; leaving the box, or
                    // Ctrl+Enter, keeps it.
                    (box.AcceptsReturn, box.TextWrapping, box.MinHeight, box.MaxHeight) = (true, TextWrapping.NoWrap, 120, 320);
                    box.FontFamily = new FontFamily("Cascadia Mono, Consolas, Menlo, monospace");
                    box.LostFocus += (_, _) => Commit();
                    box.AddHandler(KeyDownEvent, (_, e) =>
                    {
                        if (e.Key == Key.Enter && Ui.Ctrl(e))
                        {
                            Commit();
                            e.Handled = true;
                        }
                    }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
                }
                else
                {
                    Ui.OnCommit(box, Commit);
                }

                return box;
            }
        }
    }

    /// <summary>A switch's cases (C8): each with a button to remove it, and a box to add one. The default stays.</summary>
    private Control CasesEditor(Node node)
    {
        // Removing a case changes what the switch gives for its value, and takes away what used its nodes: asked first.
        void Remove(string block)
        {
            Func<AppState, AppState> apply = s => Commands.RemoveBlock(s, node.Id, block, _store.Registry);
            if (AskFirst is { } ask)
            {
                ask(s => Deleting.PlanCase(s.Graph, _store.Registry, node.Id, block), apply);
            }
            else
            {
                _store.Dispatch(apply);
            }
        }

        var panel = new StackPanel { Spacing = Tokens.SpaceXs };
        foreach (var block in node.Blocks.Where(b => b.Name.StartsWith(Flow.CasePrefix, StringComparison.Ordinal)))
        {
            var key = block.Name[Flow.CasePrefix.Length..];
            var line = new DockPanel();
            var remove = Ui.IconButton(Icons.X, $"Remove the case {key} and its nodes", () => Remove(block.Name), $"RemoveCase.{key}");
            DockPanel.SetDock(remove, Dock.Right);
            line.Children.Add(remove);
            line.Children.Add(Ui.Text(key).Also(t => t.VerticalAlignment = VerticalAlignment.Center));
            panel.Children.Add(line);
        }

        var box = new TextBox { PlaceholderText = "A new case's value", Name = "Edit.case" };
        void Add()
        {
            var key = box.Text?.Trim() ?? "";
            if (key.Length > 0)
            {
                _store.Dispatch(s => Commands.AddCase(s, node.Id, key));
            }
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Add();
                e.Handled = true;
            }
        };
        var add = Ui.Button("Add", Add);
        add.Name = "AddCase";
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = Tokens.SpaceXs };
        grid.Children.Add(box);
        Grid.SetColumn(add, 1);
        grid.Children.Add(add);
        panel.Children.Add(grid);
        return panel;
    }

    private static string Describe(ValueKind kind) => kind switch
    {
        ValueKind.Part => "a solid",
        ValueKind.Sketch => "a sketch",
        ValueKind.Curve => "a curve",
        ValueKind.Edges => "edges",
        ValueKind.Faces => "faces",
        ValueKind.Vector => "a vector",
        ValueKind.Boolean => "yes or no",
        ValueKind.List => "a list",
        ValueKind.Group => "a group",
        ValueKind.Any => "a value",
        _ => "a number",
    };

    /// <summary>
    /// A number parameter's one box (docs/expressions.md, decision 5): a number, a name, or an expression of them, typed as
    /// text; what it comes to shown beneath when it isn't a plain number; a mistake said there, in red, and nothing changed
    /// until it reads. A number keeps the unit it was typed in (D8 of docs/format-4.md); a bare number is given one as it is
    /// typed, by <see cref="Expressions.Parse"/>'s rule: in a length, the document's unit. A number on its own may have a
    /// decimal comma (2,5).
    /// </summary>
    private Control ExpressionEditor(Node node, Parameter p, Argument? argument)
    {
        var current = argument ?? (p.Default is { } d ? new Literal(d) : null);
        var plain = current is Literal { Value: NumberValue } literal ? literal : null;
        // What a bare number typed here is: the parameter's kind, or for a Number node, the kind it says it holds; for
        // a parameter of any kind, a plain number.
        var unit = FieldKind(node, p);
        // A number shows bare with its unit beside the box only when that unit is the one a bare number typed here would
        // get: of the field's kind, in the document's unit for a length. Anything else shows in full ("30°", "1.5 in"), so
        // typing over it, or leaving the box, can't change what it is unseen. Every figure is shown, so it reads back
        // the same.
        var bareUnit = unit switch { Dimension.Length => S.Graph.Settings.Length, Dimension.Angle => NumberUnit.Degree, _ => null };
        var beside = plain is not null && unit is { } field && ((NumberValue)plain.Value).Dimension == field && plain.Written.Unit == bareUnit;
        var shown = beside ? Expressions.Exact(plain!.Written.Number) : current is null ? "" : Expressions.Write(S.Graph, node.Id, current);
        var box = new TextBox
        {
            Text = shown, Name = $"Edit.{p.Name}", MinWidth = 80, PlaceholderText = "a number, a name, or a sum: width / 2",
        };
        if (beside)
        {
            var suffix = plain!.Written.Unit is { } its ? its.Written.Trim() : "";
            box.InnerRightContent = Ui.Text(suffix, Tokens.TextSmall, Tokens.Muted).Also(t => t.Margin = new Thickness(0, 0, Tokens.SpaceS, 0));
        }

        var message = Ui.Text("", Tokens.TextSmall, Tokens.Error);
        message.TextWrapping = TextWrapping.Wrap;
        message.Name = $"Problem.{p.Name}";
        var comes = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
        comes.Name = $"Comes.{p.Name}";
        void Show(string? problem)
        {
            message.Text = problem ?? "";
            message.IsVisible = problem is not null;
        }

        // What it comes to, when that isn't plain from the box: a name's value, a sum's.
        if (plain is null && current is not null and not Literal)
        {
            var value = Expressions.Value(S, current);
            comes.Text = value switch { null => "= … (worked out as it runs)", ErrorValue e => "", _ => $"= {S.Graph.Settings.Show(value)}" };
            Show(value is ErrorValue failed ? failed.Message : null);
        }
        else
        {
            comes.IsVisible = false;
            Show(plain is not null ? p.Check(plain.Value) : null);
        }

        Ui.OnCommit(box, () =>
        {
            // A box left as it was shown changes nothing: leaving it mustn't make an undo step, or read what's there anew.
            if ((box.Text ?? "") == shown)
            {
                return;
            }

            var parsed = Expressions.ParseField(S.Graph, node.Id, box.Text ?? "", unit);
            if (parsed.Argument is not { } typed)
            {
                var hint = node.Operation == "value.number" ? " Or change the Number's kind." : "";
                Show($"\"{box.Text}\" can't be read: {parsed.Problem} {p.DisplayName} is still {(current is null ? "unset" : Expressions.Write(S.Graph, node.Id, current))}.{hint}");
                return;
            }

            // Compared as a value, with its typed unit, never as text, which rounds: 0.0313 in isn't 0.03125 in.
            if (current is null || argument is null || !Literals.Same(typed, current))
            {
                _store.Dispatch(st => Commands.SetArgument(st, node.Id, p.Name, typed, _store.Registry));
            }
        });
        return new StackPanel { Spacing = 2, Children = { box, comes, message } };
    }

    /// <summary>The kind of number a box takes: the parameter's, or a Number node's own kind; null for any.</summary>
    private static Dimension? FieldKind(Node node, Parameter p) =>
        p.Dimension ?? (node.Operation == "value.number" && p.Name == "value"
            ? BuiltIn.KindOfNumber((node.Arguments.GetValueOrDefault("kind") as Literal)?.Value is ChoiceValue k ? k.Choice : null)
            : null);

    // ----- Properties of the result

    private void BuildProperties()
    {
        _properties.Children.Clear();
        if (S.SelectedNode is not { } node)
        {
            return;
        }

        _properties.Children.Add(Ui.Rule());
        _properties.Children.Add(Ui.Text("Result", Tokens.TextBody, weight: FontWeight.SemiBold));
        switch (S.ResultOf(node.Id))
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

                // What to try, where, and Kerf's own words under the message (D17); a "not run" names its cause.
                if (e.IsNotRun && e.Cause is { } cause && S.Graph.Find(cause) is { } failed)
                {
                    _properties.Children.Add(Property("Cause", failed.Node.Name ?? Tree.Label(S.Graph, cause)));
                }

                Explanation(e.Try, e.Where, e.Detail, e.DetailCountsGiven, "Result.error");
                _properties.Children.Add(Property("Code", e.Code));
                Warnings(node, e); // what Kerf warned before it failed
                break;
            }

            case PartValue part:
                PartProperties(part.Part);
                Warnings(node, part);
                break;
            case SketchValue sketch:
            {
                var k = sketch.Sketch;
                _properties.Children.Add(Property("Area", $"{S.Graph.Settings.Area(k.Area)}"));
                var b = k.Bounds();
                _properties.Children.Add(Property("Size", S.Graph.Settings.Size(b.Max.X - b.Min.X, b.Max.Y - b.Min.Y, b.Max.Z - b.Min.Z)));
                _properties.Children.Add(Property("Faces, edges", $"{k.Faces().Count}, {k.Edges().Count}"));
                Warnings(node, sketch);
                break;
            }

            case CurveValue curve:
            {
                string At(Kerf.Geometry.Point3D p) => S.Graph.Settings.Show(new VectorValue(p.X, p.Y, p.Z));
                _properties.Children.Add(Property("Segments", curve.Segments.Count.ToString(CultureInfo.InvariantCulture)));
                _properties.Children.Add(Property("Starts at", At(curve.Segments[0].PositionAt(0))));
                _properties.Children.Add(Property("Ends at", At(curve.End)));
                var closed = curve.End.IsEqual(curve.Segments[0].PositionAt(0), BuiltIn.ClosedTolerance);
                _properties.Children.Add(Property("Closed", closed ? "yes" : "no"));
                Warnings(node, curve);
                break;
            }

            case GroupValue o:
                // A group's shape (Flow.ShapeOf), then its named nodes (C8), one level: a nested one shows its summary.
                _properties.Children.Add(Property("Shape", o.Shape switch
                {
                    null => "none: nothing in it makes one",
                    PartValue op => NodeText.Output(op),
                    var shape => shape.Summary,
                }));
                foreach (var (name, v) in o.Named.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    _properties.Children.Add(Property($".{name}", S.Graph.Settings.Show(v)));
                }

                Warnings(node, o);
                break;
            case ListValue l:
                _properties.Children.Add(Property("Items", l.Summary));
                for (var i = 0; i < l.Items.Count && i < 50; i++)
                {
                    _properties.Children.Add(Property($"[{i}]", l.Items[i] is PartValue lp ? NodeText.Output(lp) : l.Items[i].Summary));
                }

                Warnings(node, l);
                break;
            case var value:
                _properties.Children.Add(Property(value.Kind.ToString(), S.Graph.Settings.Show(value)));
                Warnings(node, value);
                break;
        }
    }

    /// <summary>Under an error's or a warning's message (D17): what to try, the places it concerns, and Kerf's own words,
    /// smaller and muted, so they're there to read but the message is what reads first.</summary>
    private void Explanation(string? tryThis, IReadOnlyList<Place> where, string? detail, bool countsGiven, string name)
    {
        void Line(string text, string part)
        {
            var line = Ui.Text(text, Tokens.TextSmall, Tokens.Muted);
            line.TextWrapping = TextWrapping.Wrap;
            line.Name = $"{name}.{part}";
            _properties.Children.Add(line);
        }

        if (tryThis is not null)
        {
            Line($"Try: {tryThis}", "try");
        }

        if (where.Count > 0)
        {
            Line($"{NodeText.WhereLabel(where)}: {NodeText.Places(where)}.", "where");
        }

        if (!string.IsNullOrWhiteSpace(detail))
        {
            Line($"{NodeText.DetailLabel(countsGiven)}: {detail}", "detail");
        }
    }

    /// <summary>The result's warnings (loud, not wrong), and for a selection that has changed, a way to accept it.</summary>
    private void Warnings(Node node, Value value)
    {
        foreach (var warning in value.Warnings)
        {
            var text = Ui.Text(NodeText.Counted(warning.Message, warning.Count), Tokens.TextBody, Tokens.Warning);
            text.TextWrapping = TextWrapping.Wrap;
            text.Name = "Result.warning";
            var icon = Icons.Create(Icons.CircleAlert, 16, Tokens.Warning);
            icon.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
            DockPanel.SetDock(icon, Dock.Left);
            _properties.Children.Add(new DockPanel { Children = { icon, text } });
            Explanation(warning.Try, warning.Where, warning.Detail, false, "Result.warning");
        }

        if (value.Warnings.Any(w => w.Code == BuiltIn.SelectionChanged))
        {
            var remember = Ui.Button("Remember this selection", () => _store.Dispatch(s => Remember(s, node.Id)));
            remember.Name = "Remember";
            ToolTip.SetTip(remember, "Accept what the selector selects now, so it warns only if it changes again.");
            _properties.Children.Add(remember);
        }
    }

    /// <summary>Re-remembers the fingerprints of a node's selectors (its own, or those in its parameters), as one step.</summary>
    private AppState Remember(AppState s, NodeId id)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return s;
        }

        var node = place.Node;
        string Print(IReadOnlyDictionary<string, Argument> arguments, SelectorOf of) =>
            arguments.TryGetValue("shape", out var shape) && Shown.SolidOf(s, id, shape) is { } input && Selectors.StepsOf(arguments) is { } steps
                ? Selectors.FingerprintOf(input.Part, of, steps)
                : "";
        var changed = node;
        if (Selectors.OfOperation(node.Operation) is { } own)
        {
            changed = changed.WithArgument("fingerprint", new Literal(new TextValue(Print(node.Arguments, own))));
        }

        foreach (var (name, argument) in node.Arguments)
        {
            // An inline selector, or a face's a plane is moved along the normal of (D10).
            if (PlaneArguments.SelectorIn(argument) is { } call && Selectors.OfOperation(call.Operation) is { } of)
            {
                changed = changed.WithArgument(name, PlaneArguments.WithSelector(argument,
                    call with { Arguments = call.Arguments.SetItem("fingerprint", new Literal(new TextValue(Print(call.Arguments, of)))) }));
            }
        }

        return Commands.Edit(s, s.Graph.Replace(changed));
    }

    private void PartProperties(Part part)
    {
        _properties.Children.Add(Property("Volume", S.Graph.Settings.Volume(part.Volume)));
        _properties.Children.Add(Property("Surface area", S.Graph.Settings.Area(part.Area)));
        var b = part.Bounds();
        _properties.Children.Add(Property("Size", S.Graph.Settings.Size(b.Max.X - b.Min.X, b.Max.Y - b.Min.Y, b.Max.Z - b.Min.Z)));
        // How many separate solids (release-0.1.0.md, B8): a join of parts that don't touch is several pieces, which
        // looks like one part on screen but prints, and exports, as loose pieces.
        var solids = part.Solids().Count;
        _properties.Children.Add(Property("Solids", solids switch
        {
            1 => "1",
            0 => "0: no closed solid, only faces",
            _ => $"{solids}, separate pieces that don't touch",
        }));
        _properties.Children.Add(Property("Faces, edges, vertices", $"{part.Faces().Count}, {part.Edges().Count}, {part.Vertices().Count}"));
    }

    private static Control Property(string name, string value)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("140,*") };
        grid.Children.Add(Ui.Label(name));
        var v = Ui.Text(value, Tokens.TextBody);
        v.TextWrapping = TextWrapping.Wrap;
        v.Name = $"Property.{name}"; // for tests
        Grid.SetColumn(v, 1);
        grid.Children.Add(v);
        return grid;
    }
}
