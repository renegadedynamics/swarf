using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.State;
using Kerf.Swarf.App.Theme;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The graph (vision.md): a grid of three columns, name, operation and output, a node per operation. Hovering or
/// selecting a node lights up the nodes it uses and the nodes that use it; nothing is drawn permanently. A node several
/// nodes use shows how many. The output column shows each result, or its error, loudly. A node with blocks (C8: an if,
/// a loop, a group) shows each block beneath it, indented, with a button to add a node to it, while it's expanded; an
/// arrow collapses it, and a collapsed node says what's inside that needs attention (C8, folding). While a function is
/// being edited, its body shows instead, under a header with its name and inputs.
/// </summary>
public sealed class GraphPanel : UserControl
{
    private const double NumberWidth = 40, NameWidth = 96, OutputWidth = 132, Indent = 14;

    private readonly AppStore _store;
    private readonly Action<(NodeId Owner, string Block)?> _addNode;
    private readonly StackPanel _nodes = new() { Spacing = 1 };
    private readonly StackPanel _function = new()
    {
        Spacing = Tokens.SpaceXs, Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS), Name = "FunctionHeader",
    };

    private readonly WrapPanel _parameters = new() { Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS), Name = "Parameters" };
    private readonly ScrollViewer _scroll;
    // Each node's mark, and the nodes a collapsed node hides, which it marks for them.
    private readonly List<(NodeId Id, Border Bar, IReadOnlyList<NodeId> Hidden)> _bars = [];
    private Dependencies _dependencies = new(Graph.Empty);

    // Dragging a node anywhere among the nodes shown (release-0.2.0.md): tracked here, by id, as pressing a node
    // selects it and so rebuilds the views. Each view as last built; and, in the order shown, each row a node could be
    // dropped before (a node, or a block's header, for its start), with the ends of blocks just above it.
    private readonly Dictionary<NodeId, Border> _views = [];
    private readonly List<DropRow> _rows = [];
    private readonly List<(Slot Slot, int Depth)> _ends = [];
    private (NodeId Node, Point Start)? _press;
    private bool _dragging;
    private (Slot Slot, int Row, bool Top)? _drop;

    private sealed record DropRow(Control View, NodeId? Node, Slot Before, int Depth, IReadOnlyList<(Slot Slot, int Depth)> Ends);

    /// <summary>A node dropped at a place (in any block shown), with the mode its modifiers chose: carrying, as plain;
    /// Shift moves it alone; Ctrl (Cmd on a Mac) re-links.</summary>
    public Action<NodeId, Slot, MoveMode>? Dropped { get; set; }

    /// <summary>Whether a node is being dragged.</summary>
    public bool Dragging => _dragging;
    private NodeId? _hovered;

    // Naming a node in place (owner, 18 November 2026): which node, what's typed so far and why it was refused, kept
    // here as the views are rebuilt while typing (results arriving, say).
    private NodeId? _naming;
    private string _namingText = "";
    private string? _namingError;
    private bool _rebuilding;
    private (NodeId Node, DateTime At)? _lastNamePress;

    /// <param name="store">The store.</param>
    /// <param name="addNode">Opens the palette to add a node: after the selected node, or (given) at the end of a block.</param>
    public GraphPanel(AppStore store, Action<(NodeId Owner, string Block)?> addNode)
    {
        _store = store;
        _addNode = addNode;
        var header = new Grid { ColumnDefinitions = Columns(), Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceXs) };
        AddCell(header, 1, Ui.Label("Name"));
        AddCell(header, 2, Ui.Label("Operation"));
        AddCell(header, 3, Ui.Label("Output"));

        var add = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS,
                Children = { Icons.Create(Icons.Plus, colour: Tokens.Muted), Ui.Text("Add a node", colour: Tokens.Muted), Ui.Text(Ui.Keys("Ctrl+K"), Tokens.TextSmall, Tokens.Muted) },
            },
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Margin = new Thickness(Tokens.SpaceXs, Tokens.SpaceXs),
            Name = "AddNode",
        };
        add.Click += (_, _) => addNode(null);

        _scroll = new ScrollViewer
        {
            Content = new StackPanel { Children = { _nodes, add } },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        var legend = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceM, Margin = new Thickness(Tokens.SpaceS, Tokens.SpaceXs),
            Children = { Swatch(Tokens.Uses, "used by this node"), Swatch(Tokens.UsedBy, "uses this node") },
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
            if (!ReferenceEquals(before.Graph, after.Graph) || !ReferenceEquals(before.Results, after.Results) || before.Selected != after.Selected ||
                before.Editing != after.Editing || before.PreviewWith != after.PreviewWith || !ReferenceEquals(before.Expanded, after.Expanded))
            {
                Rebuild();
            }
        };
        _nodes.PointerMoved += (_, e) => DragMoved(e);
        _nodes.PointerReleased += (_, e) => DragReleased(e);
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

    /// <summary>Builds the nodes again from the state. Graphs are small, so this is simple and quick enough.</summary>
    private void Rebuild()
    {
        _rebuilding = true;
        try
        {
            Build();
        }
        finally
        {
            _rebuilding = false;
        }
    }

    private void Build()
    {
        var s = _store.State;
        if (_naming is { } naming && !s.Graph.Contains(naming))
        {
            _naming = null;
        }

        _dependencies = new Dependencies(s.Graph);
        _nodes.Children.Clear();
        _bars.Clear();
        _views.Clear();
        _rows.Clear();
        _ends.Clear();
        _function.Children.Clear();
        var function = Tree.Editing(s);
        _function.IsVisible = function is not null;
        if (function is not null)
        {
            FunctionHeader(function);
        }

        Parameters(s, function is null);

        var top = Tree.Nodes(s);
        AddNodes(s, top, "", 0, null, null);
        _ends.Add((new Slot(null, null, top.Count), 0));
        Mark();
        ShowDrop();
    }

    /// <summary>Adds a block's nodes, each followed by its own blocks. <paramref name="path"/> names the controls (for
    /// tests): Node3 at the top, Node3.then.1 inside it.</summary>
    private void AddNodes(AppState s, IReadOnlyList<Node> nodes, string path, int depth, NodeId? owner, string? blockName)
    {
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            var at = path.Length == 0 ? $"{i + 1}" : $"{path}.{i + 1}";
            var view = NodeView(s, node, i, at, depth, _dependencies.UsedBy(node.Id).Count);
            _nodes.Children.Add(view);
            _views[node.Id] = (Border)view;
            AddRow(view, node.Id, new Slot(owner, blockName, i), depth);
            if (!s.Expanded.Contains(node.Id))
            {
                continue;
            }

            foreach (var block in node.Blocks)
            {
                var blockPath = $"{at}.{block.Name.Replace(' ', '-')}";
                var header = BlockHeader(node, block, blockPath, depth + 1);
                _nodes.Children.Add(header);
                AddRow(header, null, new Slot(node.Id, block.Name, 0), depth + 1);
                AddNodes(s, block.Nodes, blockPath, depth + 1, node.Id, block.Name);
                _ends.Add((new Slot(node.Id, block.Name, block.Nodes.Count), depth + 1));
            }
        }
    }

    /// <summary>A row a node could be dropped before, taking the ends of blocks that came just above it.</summary>
    private void AddRow(Control view, NodeId? node, Slot before, int depth)
    {
        _rows.Add(new DropRow(view, node, before, depth, [.. _ends]));
        _ends.Clear();
    }

    /// <summary>A block's name, and a button to add a node at its end.</summary>
    private Control BlockHeader(Node owner, Block block, string path, int depth)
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
        if (block.Nodes.Count == 0)
        {
            // An empty branch or loop passes what it starts from through (C8); an empty object or list is just empty.
            var hint = Ui.Text(owner.Operation is Flow.Object or Flow.List ? "empty" : "empty: passes the node above through", Tokens.TextSmall, Tokens.Muted);
            hint.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(hint);
        }

        var add = Ui.IconButton(Icons.Plus, $"Add a node to {block.Name}", () => _addNode((owner.Id, block.Name)), $"Add{path}");
        add.Padding = new Thickness(2);
        panel.Children.Add(add);
        return new Border { Child = panel }; // a border to mark a drop at the block's start
    }

    /// <summary>The graph's parameters together, for quick changes (C8): each number's name and value, typed in place.</summary>
    private void Parameters(AppState s, bool show)
    {
        _parameters.Children.Clear();
        var parameters = s.Graph.Nodes.Where(r => r.IsParameter).ToList();
        _parameters.IsVisible = show && parameters.Count > 0;
        if (!_parameters.IsVisible)
        {
            return;
        }

        var title = Icons.Create(Icons.SlidersHorizontal, 14, Tokens.Accent);
        title.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
        title.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(title, "The graph's parameters: the arguments of the exported method (C8)");
        _parameters.Children.Add(title);
        foreach (var node in parameters)
        {
            if (!node.Arguments.TryGetValue("value", out var a) || a is not Literal { Value: NumberValue n })
            {
                continue; // a parameter worked out from other nodes has no value to type here
            }

            var unit = n.Dimension switch { Dimension.Length => "mm", Dimension.Angle => "°", _ => "" };
            var box = new TextBox
            {
                Text = NumberValue.Format(n.Number), MinWidth = 64, Name = $"Parameter.{node.Name}",
                InnerLeftContent = Ui.Text(node.Name ?? "", Tokens.TextSmall, Tokens.Muted).Also(t => t.Margin = new Thickness(Tokens.SpaceS, 0, 0, 0)),
                InnerRightContent = Ui.Text(unit, Tokens.TextSmall, Tokens.Muted).Also(t => t.Margin = new Thickness(0, 0, Tokens.SpaceS, 0)),
                Margin = new Thickness(0, 0, Tokens.SpaceS, Tokens.SpaceXs),
            };
            var id = node.Id;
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

    /// <summary>Lights up what the hovered node (or else the selected one) uses and what uses it, without rebuilding.</summary>
    private void Mark()
    {
        var s = _store.State;
        var focus = _hovered is { } h && s.Graph.Find(h) is not null ? h : s.Selected;
        var uses = focus is { } f ? _dependencies.Uses(f) : new HashSet<NodeId>();
        var usedBy = focus is { } g ? _dependencies.UsedBy(g) : new HashSet<NodeId>();
        foreach (var (id, bar, hidden) in _bars)
        {
            // A collapsed node stands for the nodes inside it.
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

            bar.Tag = mark; // for tests: which mark the node shows
        }
    }

    private Control NodeView(AppState s, Node node, int index, string path, int depth, int useCount)
    {
        var op = Commands.OperationOf(s.Graph, _store.Registry, node.Operation);
        var grid = new Grid { ColumnDefinitions = Columns(), Margin = new Thickness(depth * Indent, 0, 0, 0) };
        var expanded = s.Expanded.Contains(node.Id);
        var number = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        if (node.Blocks.Count > 0)
        {
            var arrow = Ui.IconButton(expanded ? Icons.ChevronDown : Icons.ChevronRight, expanded ? "Collapse" : "Expand",
                () => _store.Dispatch(st => Commands.Toggle(st, node.Id)), $"Fold{path}");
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
        if (_naming == node.Id)
        {
            AddCell(grid, 1, NameBox(node, path));
        }
        else
        {
            var shown = Ui.Text(node.Name ?? (s.Selected == node.Id ? "name" : ""), Tokens.TextBody, node.Name is null ? Tokens.Muted : Tokens.Text,
                node.Name is null ? FontWeight.Normal : FontWeight.SemiBold);
            shown.Name = $"Name{path}";
            ToolTip.SetTip(shown, "Double-click, or press F2, to name it");
            name.Children.Add(shown);
        }

        if (node.IsParameter)
        {
            var mark = Icons.Create(Icons.SlidersHorizontal, 12, Tokens.Accent);
            ToolTip.SetTip(mark, "A parameter of the graph: exported as an argument, with this as its default (C8)");
            mark.Name = $"Parameter{path}";
            name.Children.Add(mark);
        }

        if (node.ByAssistant)
        {
            // An assistant added or changed this node, and the maker hasn't touched it yet (C21).
            var mark = Icons.Create(Icons.Sparkles, 12, Tokens.Accent);
            ToolTip.SetTip(mark, "Added or changed by an assistant. Edit it, or accept it in the inspector, to clear this.");
            mark.Name = $"Assistant{path}";
            name.Children.Add(mark);
        }

        if (useCount > 1)
        {
            var badge = Ui.Text($"×{useCount}", Tokens.TextSmall, Tokens.Muted);
            ToolTip.SetTip(badge, $"{useCount} nodes use this node");
            name.Children.Add(badge);
        }

        var hidden = node.Blocks.Count > 0 && !expanded ? Inside(node) : [];
        Folded(s, hidden, path, name);
        if (_naming != node.Id)
        {
            AddCell(grid, 1, name);
        }

        // A dock panel, not a stack, so long text is trimmed at the output column rather than running into it.
        var operation = new DockPanel { Margin = new Thickness(0, 0, Tokens.SpaceS, 0) };
        if (op is not null && Icons.Has(op.Icon))
        {
            var icon = Icons.Create(op.Icon, 14, Tokens.Muted);
            icon.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
            DockPanel.SetDock(icon, Dock.Left);
            operation.Children.Add(icon);
        }

        var text = NodeText.Describe(s.Graph, _store.Registry, node);
        operation.Children.Add(Ui.Text(text));
        ToolTip.SetTip(operation, text);
        AddCell(grid, 2, operation);
        AddCell(grid, 3, Output(s.ResultOf(node.Id)));

        var bar = new Border
        {
            Width = 3, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(-6, 2, 0, 2), Name = $"Mark{path}",
        };
        _bars.Add((node.Id, bar, hidden));

        var selected = s.Selected == node.Id;
        var border = new Border
        {
            Child = new Panel { Children = { grid, bar } },
            Padding = new Thickness(Tokens.SpaceS, 5),
            Margin = new Thickness(Tokens.SpaceXs, 0),
            CornerRadius = new CornerRadius(Tokens.RadiusM),
            Background = Brushes.Transparent,
            Name = $"Node{path}",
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

            SetHovered(node.Id);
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
                // A double-click on the name names it. Checked on the row, as the first click selects and rebuilds it.
                var x = e.GetPosition(grid).X;
                if (x >= NumberWidth && x < NumberWidth + NameWidth)
                {
                    var now = DateTime.UtcNow;
                    var within = Application.Current?.PlatformSettings?.GetDoubleTapTime(PointerType.Mouse) ?? TimeSpan.FromMilliseconds(500);
                    if (_lastNamePress is { } last && last.Node == node.Id && now - last.At <= within)
                    {
                        _lastNamePress = null;
                        _press = null;
                        EditName(node.Id);
                        e.Handled = true;
                        return;
                    }

                    _lastNamePress = (node.Id, now);
                }

                _press = (node.Id, e.GetPosition(_nodes));
                _dragging = false;
                _drop = null;
                _store.Dispatch(st => Commands.Select(st, node.Id));
            }
        };
        return border;
    }

    // ----- Naming in place

    /// <summary>Starts naming a node in place, in its row: Enter or leaving the box keeps the name, Esc puts it back.</summary>
    public void EditName(NodeId id)
    {
        if (_store.State.Graph.Find(id) is not { } place)
        {
            return;
        }

        (_naming, _namingText, _namingError) = (id, place.Node.Name ?? "", null);
        Rebuild();
    }

    /// <summary>Whether a node is being named.</summary>
    public bool Naming => _naming is not null;

    private Control NameBox(Node node, string path)
    {
        var box = new TextBox
        {
            Text = _namingText, PlaceholderText = "name", Name = $"NameBox{path}", MinWidth = NameWidth - Tokens.SpaceS,
            Padding = new Thickness(4, 1), MinHeight = 0, VerticalAlignment = VerticalAlignment.Center,
        };
        box.TextChanged += (_, _) => _namingText = box.Text ?? "";
        box.AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.CaretIndex = box.Text?.Length ?? 0;
        });
        box.KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Enter:
                    CommitName(node.Id);
                    e.Handled = true;
                    break;
                case Key.Escape:
                    (_naming, _namingError) = (null, null);
                    Rebuild();
                    e.Handled = true;
                    break;
            }
        };
        box.LostFocus += (_, _) =>
        {
            if (!_rebuilding && _naming == node.Id)
            {
                CommitName(node.Id);
            }
        };

        var panel = new StackPanel { Spacing = 2, Children = { box } };
        if (_namingError is { } error)
        {
            // Refused names say why in the row, and the box stays open to fix it (wrong must be loud).
            box.Token(TextBox.BorderBrushProperty, Tokens.Error);
            var why = Ui.Text(error, Tokens.TextSmall, Tokens.Error);
            why.TextWrapping = TextWrapping.Wrap;
            why.MaxWidth = 280;
            why.Name = $"NameError{path}";
            panel.Children.Add(why);
        }

        return panel;
    }

    private void CommitName(NodeId id)
    {
        var text = _namingText;
        if (Commands.CheckName(_store.State.Graph, id, text) is { } problem)
        {
            _namingError = problem;
            Rebuild();
            return;
        }

        (_naming, _namingError) = (null, null);
        _store.Dispatch(s => Commands.Rename(s, id, text));
        Rebuild(); // in case the name didn't change, so nothing else rebuilds
    }

    // ----- Dragging

    /// <summary>Follows a drag: past a few pixels it becomes one, and the place it would drop at is marked.</summary>
    private void DragMoved(PointerEventArgs e)
    {
        if (_press is not { } press || !e.GetCurrentPoint(_nodes).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var at = e.GetPosition(_nodes);
        if (!_dragging && Math.Abs(at.Y - press.Start.Y) < 4)
        {
            return;
        }

        _dragging = true;
        _drop = DropAt(press, at);
        ShowDrop();
    }

    /// <summary>Ends a drag, handing the node, its place and the mode to <see cref="Dropped"/>.</summary>
    private void DragReleased(PointerReleasedEventArgs e)
    {
        var (press, drop) = (_press, _drop);
        _press = null;
        _dragging = false;
        _drop = null;
        ShowDrop();
        if (press is not { } p || drop is not { } to)
        {
            return;
        }

        var command = Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;
        var mode = e.KeyModifiers.HasFlag(command) ? MoveMode.Relink : e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? MoveMode.Keep : MoveMode.Carry;
        Dropped?.Invoke(p.Node, to.Slot, mode);
    }

    /// <summary>
    /// Where a node dropped at a point would go: before the first row whose middle is below the pointer. Where blocks end
    /// just above that row, how far the pointer has moved sideways since the drag began chooses how deep: straight down
    /// keeps the depth the node started at, a step right goes into the block ending there, a step left out of it. Null
    /// for no move: its own place, or inside itself.
    /// </summary>
    private (Slot Slot, int Row, bool Top)? DropAt((NodeId Node, Point Start) press, Point at)
    {
        if (_rows.FirstOrDefault(r => r.Node == press.Node) is not { } mine)
        {
            return null;
        }

        var r = _rows.FindIndex(row => row.View.TranslatePoint(new Point(0, row.View.Bounds.Height / 2), _nodes) is { } middle && at.Y < middle.Y);
        var ends = r >= 0 ? _rows[r].Ends : _ends;
        var choices = new List<(Slot Slot, int Depth, bool Top)>();
        if (r >= 0)
        {
            choices.Add((_rows[r].Before, _rows[r].Depth, true));
        }

        choices.AddRange(ends.Select(e => (e.Slot, e.Depth, false)));
        var want = mine.Depth + (int)Math.Round((at.X - press.Start.X) / Indent);
        var pick = choices.Where(c => c.Depth <= want).OrderByDescending(c => c.Depth).ThenByDescending(c => c.Top).Cast<(Slot, int, bool)?>().FirstOrDefault()
                   ?? choices.MinBy(c => c.Depth);
        var (slot, _, top) = pick;
        var inside = _store.State.Graph.Find(press.Node) is { } place ? Inside(place.Node) : [];
        if (slot.Owner is { } o && (o == press.Node || inside.Contains(o)))
        {
            return null;
        }

        if (slot.Owner == mine.Before.Owner && slot.Block == mine.Before.Block && (slot.Index == mine.Before.Index || slot.Index == mine.Before.Index + 1))
        {
            return null; // where it is already
        }

        // Marked at the top of the row it goes before, or at the bottom of the row just above a block's end.
        var row = top ? r : (r >= 0 ? r : _rows.Count) - 1;
        return row < 0 ? null : (slot, row, top);
    }

    /// <summary>Marks where a dragged node would land: a line at the edge of the row it would go before, or after.</summary>
    private void ShowDrop()
    {
        foreach (var row in _rows)
        {
            if (row.View is Border view)
            {
                view.BorderThickness = new Thickness(0);
                view.Tag = null;
            }
            else
            {
                row.View.Tag = null;
            }
        }

        if (_press is null || _drop is not { } drop || drop.Row >= _rows.Count)
        {
            return;
        }

        var target = _rows[drop.Row].View;
        target.Tag = "drop"; // for tests: where it would land
        if (target is Border border)
        {
            border.Token(Border.BorderBrushProperty, Tokens.Accent);
            // A block's header marks its start below it, as the first node there will be.
            border.BorderThickness = drop.Top && _rows[drop.Row].Node is not null ? new Thickness(0, 2, 0, 0) : new Thickness(0, 0, 0, 2);
        }
    }

    /// <summary>Every node inside a node's blocks, at any depth.</summary>
    private static List<NodeId> Inside(Node node)
    {
        var ids = new List<NodeId>();
        foreach (var inner in node.Blocks.SelectMany(b => b.Nodes))
        {
            ids.Add(inner.Id);
            ids.AddRange(Inside(inner));
        }

        return ids;
    }

    /// <summary>What a collapsed node hides that needs attention, marked beside its name, so collapsing never hides
    /// trouble (wrong must be loud): nodes that failed or warned, nodes still being worked out, and an assistant's nodes.
    /// A branch not taken, or a node after a failure, isn't counted, as it isn't shown red either.</summary>
    private static void Folded(AppState s, IReadOnlyList<NodeId> hidden, string path, StackPanel name)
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

            if (s.Graph.Find(id)?.Node.ByAssistant == true)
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
            ToolTip.SetTip(mark, $"{count} node{(count == 1 ? "" : "s")} inside {what}. Expand to see {(count == 1 ? "it" : "them")}.");
            mark.Name = $"{kind}{path}";
            name.Children.Add(mark);
        }

        Add(Icons.CircleAlert, Tokens.Error, failed, "failed", "FailedInside");
        Add(Icons.CircleAlert, Tokens.Warning, warned, "warned", "WarnedInside");
        Add(Icons.LoaderCircle, Tokens.Muted, working, "still being worked out", "WorkingInside");
        Add(Icons.Sparkles, Tokens.Accent, assistant, "added or changed by an assistant", "AssistantInside");
    }

    private void SetHovered(NodeId? id)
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
                // A branch not taken, or a node after a failure, isn't wrong: muted, not red (C8).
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
                var warned = new DockPanel { Children = { mark, Ui.Text(NodeText.Output(value), Tokens.TextSmall, Tokens.Warning) }, Name = "Warned" };
                ToolTip.SetTip(warned, string.Join('\n', value.Warnings));
                return warned;
            default:
                var text = Ui.Text(NodeText.Output(value), Tokens.TextSmall, Tokens.Muted);
                ToolTip.SetTip(text, value.Summary);
                return text;
        }
    }
}
