using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The inspector (vision.md): the selected node's parameters at the top, the properties of its result underneath, in
/// one panel, since selecting a node selects both. Every edit is a command, so it can be undone. An input that isn't a
/// number doesn't change anything and says why; a number out of range is applied and the node shows the error loudly.
/// </summary>
public sealed class Inspector : UserControl
{
    private readonly AppStore _store;
    private readonly StackPanel _parameters = new() { Spacing = Tokens.SpaceS };
    private readonly StackPanel _properties = new() { Spacing = Tokens.SpaceXs };

    /// <summary>Opens a page of the user guide, by its path under the guide (MainView.OpenGuideAsync).</summary>
    public Action<string>? OpenGuide { get; set; }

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
        var selectorNode = Selectors.OfOperation(op.Id);
        foreach (var p in op.Parameters)
        {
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
            else
            {
                _parameters.Children.Add(Field(p.DisplayName, ParameterEditor(node, p), p.Documentation));
            }
        }

        // Sketch mode (part 3): drawing the sketch in the view, or finishing; from the sketch or any of its nodes. What's in
        // it, and how each part stands, is in the graph (docs/sketch-nodes.md), so the inspector lists none of it.
        if ((op.Id == Flow.ConstrainedSketch ? node.Id : Tree.SketchOf(S.Graph, node.Id)) is { } sketchId)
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


    /// <summary>
    /// A parameter: its name, what it means in small text under the name, and its editor. The meaning is in view,
    /// rather than only in a tooltip on the name, which is hard to find and doesn't exist on touch (owner, 16 November
    /// 2026: the documentation in view when changing a parameter).
    /// </summary>
    private static Control Field(string label, Control editor, string? tip)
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

    /// <summary>Runs <paramref name="commit"/> on Enter and when the box loses the focus.</summary>
    private Control ParameterEditor(Node node, Parameter p)
    {
        var argument = node.Arguments.TryGetValue(p.Name, out var a) ? a : null;
        switch (p.Kind)
        {
            case ValueKind.Choice:
                return ChoiceEditor(p, argument, choice => _store.Dispatch(s => Commands.SetArgument(s, node.Id, p.Name, choice, _store.Registry)), $"Edit.{p.Name}");
            case ValueKind.Number when argument is not Above:
                return ExpressionEditor(node, p, argument);
            case ValueKind.Boolean when p.Condition && argument is not Above:
                return ExpressionEditor(node, p, argument); // a condition: yes, no, or worked out (docs/expressions.md, part 2)
            case ValueKind.Number or ValueKind.Vector or ValueKind.Part or ValueKind.Sketch or ValueKind.Outline or ValueKind.Edges or ValueKind.Faces
                or ValueKind.Boolean or ValueKind.Any
                or ValueKind.List or ValueKind.Object:
                return SourcedEditor(node, p, argument);
            default:
            {
                var text = argument is Literal { Value: TextValue t } ? t.Text : (p.Default as TextValue)?.Text ?? "";
                var box = new TextBox { Text = text, Name = $"Edit.{p.Name}" };
                void Commit() => _store.Dispatch(s => Commands.SetArgument(s, node.Id, p.Name, new Literal(new TextValue(box.Text ?? ""))));
                if (p.Default is TextValue { Text: var usual } && usual.Contains('\n', StringComparison.Ordinal))
                {
                    // Text of many lines (a constrained sketch's drawing): Enter is a new line; leaving the box, or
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

    private static ComboBox ChoiceEditor(Parameter p, Argument? argument, Action<Argument> set, string name)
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

    /// <summary>Where an input comes from: a value typed here, an inline selector, the node above, a node it can see by
    /// name (C7), a property or item of an object or list it can see, a loop's variable, or a function's input (C8).
    /// Nodes are offered only if their operation gives the right kind of result.</summary>
    private sealed record Source(string Label, Func<Argument?>? Make, NodeId? Node, IReadOnlyList<PathStep>? Path = null, Argument? Is = null)
    {
        public override string ToString() => Label;
    }

    private bool Gives(Node r, ValueKind kind, IReadOnlyList<ValueKind>? also = null) =>
        kind == ValueKind.Any || Commands.OperationOf(S.Graph, Registry, r.Operation)?.Output is { } output &&
        (output == kind || output == ValueKind.Any || also?.Contains(output) == true ||
         // A group with a shape gives it where a shape goes (Flow.ShapeOf).
         r.Operation == Flow.Object && Flow.ShapeOf(r, Registry.Find) is { } made && Gives(made, kind, also));

    /// <summary>What can feed a parameter of a kind (and any it also accepts: a selector takes a solid or a sketch), seen
    /// from a node.</summary>
    private List<Source> Sources(Node node, ValueKind kind, IReadOnlyList<ValueKind>? also = null)
    {
        var sources = new List<Source>();
        if (Tree.Above(S.Graph, node.Id) is not null)
        {
            sources.Add(new Source("The node above", () => Above.Instance, null));
        }

        foreach (var (r, owner) in Tree.Visible(S.Graph, node.Id))
        {
            // Named nodes as a reference from here writes them (parent.body where the group's own body hides it), with
            // their place, so two bodies can't be mistaken.
            var written = Scopes.Write(S.Graph, node.Id, r.Id);
            var name = written ?? NodeText.Describe(S.Graph, Registry, r);
            var where = Tree.Label(S.Graph, r.Id);
            if (owner)
            {
                // Inside a block, its owner means what the block works on: a loop's running result (C8).
                if (r.Operation is Flow.For or Flow.While or Flow.Until && Gives(r, kind, also))
                {
                    sources.Add(new Source($"{name}: its running result ({where})", null, r.Id));
                }

                continue;
            }

            if (Gives(r, kind, also))
            {
                sources.Add(new Source($"{name} ({where})", null, r.Id));
            }

            if (r.Operation is Flow.Object or Flow.List)
            {
                Paths(r, written ?? where, [], kind, also, sources, r.Id);
            }
        }

        if (kind is ValueKind.Number or ValueKind.Any)
        {
            foreach (var loop in Tree.Loops(S.Graph, node.Id))
            {
                var variable = new LoopVariable(loop.Id);
                sources.Add(new Source($"Pass of {loop.Name ?? Tree.Label(S.Graph, loop.Id)}, from 0", () => variable, null, null, variable));
            }
        }

        if (Tree.FunctionOf(S.Graph, node.Id) is { } function)
        {
            foreach (var input in function.Inputs.Where(i => kind == ValueKind.Any || i.Kind == kind || also?.Contains(i.Kind) == true))
            {
                var argument = new Input(input.Name);
                sources.Add(new Source($"Input {input.Name}", () => argument, null, null, argument));
            }
        }

        return sources;
    }

    /// <summary>The properties of an object node and the items of a list node, as deep as they go (C8), that give a kind.</summary>
    private void Paths(Node structure, string text, IReadOnlyList<PathStep> path, ValueKind kind, IReadOnlyList<ValueKind>? also, List<Source> into, NodeId root)
    {
        var nodes = structure.Blocks.SelectMany(b => b.Nodes).ToList();
        for (var i = 0; i < nodes.Count; i++)
        {
            var r = nodes[i];
            PathStep step = structure.Operation == Flow.Object ? new PropertyStep(r.Name ?? "") : new IndexStep(i);
            if (step is PropertyStep { Name: "" })
            {
                continue; // an unnamed node in an object isn't a property
            }

            var deeper = path.Append(step).ToList();
            var label = text + step;
            if (Gives(r, kind, also))
            {
                into.Add(new Source(label, null, root, deeper));
            }

            if (r.Operation is Flow.Object or Flow.List)
            {
                Paths(r, label, deeper, kind, also, into, root);
            }
        }
    }

    private Source? Current(List<Source> sources, Argument? argument) => argument switch
    {
        Literal => sources.FirstOrDefault(x => x.Label == "A value"),
        Call => sources.FirstOrDefault(x => x.Label == "A selector"),
        Above => sources.FirstOrDefault(x => x.Label == "The node above"),
        NodeReference r => sources.FirstOrDefault(x => x.Node == r.Node && x.Path is null),
        PathReference { Root: NodeReference r } p => sources.FirstOrDefault(x => x.Node == r.Node && x.Path is { } path && path.SequenceEqual(p.Steps)),
        LoopVariable or Input => sources.FirstOrDefault(x => Equals(x.Is, argument)),
        _ => null,
    };

    private Control SourcedEditor(Node node, Parameter p, Argument? argument)
    {
        var sources = new List<Source>();
        var literal = p.Kind is ValueKind.Number or ValueKind.Vector or ValueKind.Boolean or ValueKind.Any;
        var selector = p.Kind is ValueKind.Edges or ValueKind.Faces;
        if (literal)
        {
            sources.Add(new Source("A value", () => new Literal(p.Default ?? p.Kind switch
            {
                ValueKind.Vector => new VectorValue(0, 0, 0),
                ValueKind.Boolean => new BooleanValue(true),
                ValueKind.Any => new TextValue(""),
                _ => new NumberValue(0, p.Dimension ?? Dimension.None),
            }), null));
        }

        if (selector)
        {
            sources.Add(new Source("A selector", () => new Call(p.Kind == ValueKind.Edges ? "select.edges" : "select.faces", 1,
                Core.Graphs.Node.Args(("shape", Above.Instance), ("group", new Literal(new ChoiceValue("Z"))), ("pick", new Literal(new ChoiceValue("last"))))), null));
        }

        sources.AddRange(Sources(node, p.Kind, p.AlsoAccepts));
        var current = Current(sources, argument);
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
                    _store.Dispatch(s => chosen.Node is { } target
                        ? Commands.Reference(s, Registry, node.Id, p.Name, target, chosen.Path)
                        : Commands.SetArgument(s, node.Id, p.Name, chosen.Make!()));
                }
            };
            panel.Children.Add(combo);
        }

        void Set(Value v) => _store.Dispatch(s => Commands.SetArgument(s, node.Id, p.Name, new Literal(v)));
        switch (argument)
        {
            case Literal { Value: NumberValue n }:
                panel.Children.Add(NumberEditor(p, n, v => Set(v), $"Edit.{p.Name}"));
                break;
            case Literal { Value: VectorValue v }:
                panel.Children.Add(VectorEditor(v, value => Set(value), p.Name));
                break;
            case Literal { Value: BooleanValue b }:
            {
                var check = new CheckBox { IsChecked = b.Boolean, Content = Ui.Text(b.Boolean ? "Yes" : "No"), Name = $"Edit.{p.Name}" };
                check.IsCheckedChanged += (_, _) => Set(new BooleanValue(check.IsChecked == true));
                panel.Children.Add(check);
                break;
            }

            case Literal { Value: TextValue or ChoiceValue } l when p.Kind == ValueKind.Any:
            {
                // A switch's value: typed as text, which matches a case by name (C8).
                var box = new TextBox { Text = Flow.CaseKey(l.Value), Name = $"Edit.{p.Name}" };
                Ui.OnCommit(box, () =>
                {
                    var text = box.Text ?? "";
                    Value typed = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.IsFinite(x)
                        ? new NumberValue(x, Dimension.None) : new TextValue(text);
                    Set(typed);
                });
                panel.Children.Add(box);
                break;
            }

            case Call call:
                panel.Children.Add(SelectorEditor(node, p, call));
                break;
            case null when p.Default is null:
                panel.Children.Add(Ui.Text($"Needs {Describe(p.Kind)}.", Tokens.TextSmall, Tokens.Error));
                break;
            case null:
                panel.Children.Add(Ui.Text($"Not given: its default, {p.Default.Summary}, is used.", Tokens.TextSmall, Tokens.Muted).Also(t => t.Name = $"Default.{p.Name}"));
                break;
        }

        return panel;
    }

    /// <summary>A switch's cases (C8): each with a button to remove it, and a box to add one. The default stays.</summary>
    private Control CasesEditor(Node node)
    {
        var panel = new StackPanel { Spacing = Tokens.SpaceXs };
        foreach (var block in node.Blocks.Where(b => b.Name.StartsWith(Flow.CasePrefix, StringComparison.Ordinal)))
        {
            var key = block.Name[Flow.CasePrefix.Length..];
            var line = new DockPanel();
            var remove = Ui.IconButton(Icons.X, $"Remove the case {key} and its nodes", () => _store.Dispatch(s => Commands.RemoveBlock(s, node.Id, block.Name)), $"RemoveCase.{key}");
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
        ValueKind.Outline => "an outline",
        ValueKind.Edges => "edges",
        ValueKind.Faces => "faces",
        ValueKind.Vector => "an offset",
        ValueKind.Boolean => "yes or no",
        ValueKind.List => "a list",
        ValueKind.Object => "a group",
        ValueKind.Any => "a value",
        _ => "a number",
    };

    /// <summary>
    /// A number parameter's one box (docs/expressions.md, decision 5): a number, a name, or an expression of them, typed as
    /// text; what it comes to shown beneath when it isn't a plain number; a mistake said there, in red, and nothing changed
    /// until it reads. A bare number is in the parameter's unit (or the value's own, for a Number node), as typing a value
    /// always was.
    /// </summary>
    private Control ExpressionEditor(Node node, Parameter p, Argument? argument)
    {
        var current = argument ?? (p.Default is { } d ? new Literal(d) : null);
        var plain = current is Literal { Value: NumberValue literal } ? literal : null;
        var unit = p.Dimension ?? plain?.Dimension ?? Dimension.None;
        var box = new TextBox
        {
            Text = plain is not null ? NumberValue.Format(plain.Number) : current is null ? "" : Expressions.Write(S.Graph, node.Id, current),
            Name = $"Edit.{p.Name}", MinWidth = 80, PlaceholderText = "a number, a name, or a sum: width / 2",
        };
        if (plain is not null)
        {
            var suffix = plain.Dimension switch { Dimension.Length => "mm", Dimension.Angle => "°", _ => "" };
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
            comes.Text = value switch { null => "= … (worked out as it runs)", ErrorValue e => "", _ => $"= {value.Summary}" };
            Show(value is ErrorValue failed ? failed.Message : null);
        }
        else
        {
            comes.IsVisible = false;
            Show(plain is not null ? p.Check(plain) : null);
        }

        Ui.OnCommit(box, () =>
        {
            var parsed = Expressions.Parse(S.Graph, node.Id, box.Text ?? "", unit);
            if (parsed.Argument is not { } typed)
            {
                Show($"{parsed.Problem} {p.DisplayName} is still {(current is null ? "unset" : Expressions.Write(S.Graph, node.Id, current))}.");
                return;
            }

            // Changed only if it reads differently: calls don't compare by value, and leaving the box mustn't make an undo step.
            if (current is null || argument is null || Expressions.Write(S.Graph, node.Id, typed) != Expressions.Write(S.Graph, node.Id, current))
            {
                _store.Dispatch(st => Commands.SetArgument(st, node.Id, p.Name, typed, _store.Registry));
            }
        });
        return new StackPanel { Spacing = 2, Children = { box, comes, message } };
    }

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

    /// <summary>An inline selector's own inputs (C14): which solid it selects from, and its steps.</summary>
    private Control SelectorEditor(Node node, Parameter p, Call call)
    {
        var panel = new StackPanel { Spacing = Tokens.SpaceXs, Margin = new Thickness(Tokens.SpaceM, Tokens.SpaceXs, 0, 0) };
        if (Selectors.OfOperation(call.Operation) is not { } of)
        {
            panel.Children.Add(Ui.Text($"Unknown selector \"{call.Operation}\".", Tokens.TextSmall, Tokens.Error));
            return panel;
        }

        var options = Sources(node, ValueKind.Part, [ValueKind.Sketch]).Where(o => o.Path is null && o.Is is null).ToList();
        var current = call.Arguments.TryGetValue("shape", out var a) ? a : null;
        var selected = current switch
        {
            Above => options.FirstOrDefault(o => o.Make is not null),
            NodeReference rr => options.FirstOrDefault(o => o.Node == rr.Node),
            _ => null,
        };
        var combo = new ComboBox { ItemsSource = options, SelectedItem = selected, HorizontalAlignment = HorizontalAlignment.Stretch, Name = $"Source.{p.Name}.shape" };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is not Source chosen || chosen == selected)
            {
                return;
            }

            // Name a node first if it needs a name (C7), then point the selector at it, as one undo step.
            _store.Dispatch(s =>
            {
                var graph = chosen.Node is { } target ? s.Graph.EnsureNamed(target, Commands.OperationOf(s.Graph, Registry, s.Graph[target].Operation)?.NameStem ?? "node") : s.Graph;
                Argument shape = chosen.Node is { } t ? new NodeReference(t) : chosen.Make!()!;
                var changed = graph[node.Id].WithArgument(p.Name, call with { Arguments = call.Arguments.SetItem("shape", shape) });
                return Commands.Edit(s, graph.Replace(changed));
            });
        };
        panel.Children.Add(Field("Of", combo, "The solid it selects from."));

        var input = current is null ? null : Shown.SolidOf(S, node.Id, current);
        panel.Children.Add(StepsEditor(node, p.Name, call.Arguments, of, input));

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
    private Control StepsEditor(Node node, string? parameter, IReadOnlyDictionary<string, Argument> arguments, SelectorOf of, (NodeId Node, ModelShape Part)? input)
    {
        var what = of == SelectorOf.Edges ? "edges" : "faces";
        var name = parameter ?? "steps";
        var steps = Selectors.StepsOf(arguments);
        var text = arguments.TryGetValue("steps", out var a) && a is Literal { Value: TextValue t } ? t.Text : "";
        var panel = new StackPanel { Spacing = Tokens.SpaceXs };

        void Set(SelectorSteps changed) => _store.Dispatch(s =>
            Commands.SetSteps(s, node.Id, parameter, changed, input is { } i ? Selectors.FingerprintOf(i.Part, of, changed) : ""));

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
        Ui.OnCommit(box, () =>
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
                _properties.Children.Add(Property("Code", e.Code));
                break;
            }

            case PartValue part:
                PartProperties(part.Part);
                Warnings(node, part);
                break;
            case SketchValue sketch:
            {
                var k = sketch.Sketch;
                _properties.Children.Add(Property("Area", $"{NumberValue.Format(k.Area)} mm²"));
                var b = k.Bounds();
                _properties.Children.Add(Property("Size", $"{NumberValue.Format(b.Max.X - b.Min.X)} × {NumberValue.Format(b.Max.Y - b.Min.Y)} × {NumberValue.Format(b.Max.Z - b.Min.Z)} mm"));
                _properties.Children.Add(Property("Faces, edges", $"{k.Faces().Count}, {k.Edges().Count}"));
                Warnings(node, sketch);
                break;
            }

            case OutlineValue outline:
            {
                static string At(Kerf.Geometry.Point3D p) => new VectorValue(p.X, p.Y, p.Z).Summary;
                _properties.Children.Add(Property("Segments", outline.Segments.Count.ToString(CultureInfo.InvariantCulture)));
                _properties.Children.Add(Property("Starts at", At(outline.Segments[0].PositionAt(0))));
                _properties.Children.Add(Property("Ends at", At(outline.End)));
                var closed = outline.End.IsEqual(outline.Segments[0].PositionAt(0), BuiltIn.ClosedTolerance);
                _properties.Children.Add(Property("Closed", closed ? "yes" : "no"));
                Warnings(node, outline);
                break;
            }

            case ObjectValue o:
                // A group's shape (Flow.ShapeOf), then its properties (C8), one level: a nested one shows its summary.
                _properties.Children.Add(Property("Shape", o.Shape switch
                {
                    null => "none: nothing in it makes one",
                    PartValue op => NodeText.Output(op),
                    var shape => shape.Summary,
                }));
                foreach (var (name, v) in o.Properties.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    _properties.Children.Add(Property($".{name}", v.Summary));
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
                _properties.Children.Add(Property(value.Kind.ToString(), value.Summary));
                Warnings(node, value);
                break;
        }
    }

    /// <summary>The result's warnings (loud, not wrong), and for a selection that has changed, a way to accept it.</summary>
    private void Warnings(Node node, Value value)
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
            if (argument is Call call && Selectors.OfOperation(call.Operation) is { } of)
            {
                changed = changed.WithArgument(name, call with { Arguments = call.Arguments.SetItem("fingerprint", new Literal(new TextValue(Print(call.Arguments, of)))) });
            }
        }

        return Commands.Edit(s, s.Graph.Replace(changed));
    }

    private void PartProperties(Part part)
    {
        _properties.Children.Add(Property("Volume", $"{NumberValue.Format(part.Volume)} mm³"));
        _properties.Children.Add(Property("Surface area", $"{NumberValue.Format(part.Area)} mm²"));
        var b = part.Bounds();
        _properties.Children.Add(Property("Size", $"{NumberValue.Format(b.Max.X - b.Min.X)} × {NumberValue.Format(b.Max.Y - b.Min.Y)} × {NumberValue.Format(b.Max.Z - b.Min.Z)} mm"));
        // How many separate solids (release-0.1.0.md, B8): a union of parts that don't touch is several pieces, which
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
