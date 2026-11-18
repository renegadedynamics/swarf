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

    // Each node's view as last built, by id: pressing a node selects it and so rebuilds the views.
    private readonly Dictionary<NodeId, Border> _views = [];
    private (NodeId Node, Point Start)? _press;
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
        var legend = _legend;
        Legend();
        var dock = new DockPanel { Margin = new Thickness(0, Tokens.SpaceS, 0, 0) };
        DockPanel.SetDock(_function, Dock.Top);
        dock.Children.Add(_function);
        DockPanel.SetDock(_parameters, Dock.Top);
        dock.Children.Add(_parameters);
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(legend, Dock.Bottom);
        dock.Children.Add(header);
        dock.Children.Add(legend);
        dock.Children.Add(new Panel { Children = { _scroll, _cancel, _hint } });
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

    // What the colours mean: for the node hovered or selected, or, while dragging, for the node held (owner, 18 November
    // 2026), when the tints say more.
    private readonly WrapPanel _legend = new() { Margin = new Thickness(Tokens.SpaceS, Tokens.SpaceXs), Name = "Legend" };

    private void Legend()
    {
        _legend.Children.Clear();
        (string Colour, string Text)[] items = _push is null
            ? [(Tokens.Uses, "used by this node"), (Tokens.UsedBy, "uses this node"), (Tokens.Joined, "joined as the node above")]
            : [
                (Tokens.Joined, "joined as the node above"), (Tokens.Uses, "it uses"), (Tokens.UsedBy, "uses it"),
                .. _push.Mode == MoveMode.Relink ? [(Tokens.Warning, "will take a different input")] : Array.Empty<(string, string)>(),
                (Tokens.Error, "in the way"),
            ];
        foreach (var (colour, text) in items)
        {
            var swatch = Swatch(colour, text);
            swatch.Margin = new Thickness(0, 0, Tokens.SpaceM, 0);
            _legend.Children.Add(swatch);
        }
    }

    private static Control Swatch(string colour, string text) => new StackPanel
    {
        Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs,
        Children = { new Border { Width = 3, Height = 12, CornerRadius = new CornerRadius(1.5) }.Token(Border.BackgroundProperty, colour), Ui.Label(text) },
    };

    /// <summary>Builds the nodes again from the state. Graphs are small, so this is simple and quick enough.</summary>
    private void Rebuild()
    {
        // Where each row was drawn, to slide the rows from there to their new places (pushing).
        var before = _animate ? _views.ToDictionary(v => v.Key, v => Top(v.Value)) : null;
        _animate = false;
        var compensate = _compensate && _push is { } held && _views.TryGetValue(held.Node, out var was0) ? was0.Bounds.Y : (double?)null;
        _compensate = false;
        _rebuilding = true;
        try
        {
            Build();
        }
        finally
        {
            _rebuilding = false;
        }

        if (before is null && _push is null)
        {
            return;
        }

        UpdateLayout();
        if (before is not null)
        {
            foreach (var (id, view) in _views)
            {
                if (!_dragRun.Contains(id) && before.TryGetValue(id, out var was) && Math.Abs(was - view.Bounds.Y) > 0.5)
                {
                    Slide(view, was - view.Bounds.Y);
                }
            }
        }

        // Folding or opening moved the held row without a push: scroll to keep it under the pointer, and what
        // scrolling can't take up is remembered, so it isn't taken for a push.
        if (compensate is { } old && _push is { } p && _views.TryGetValue(p.Node, out var row) && Math.Abs(row.Bounds.Y - old) > 0.5)
        {
            var delta = row.Bounds.Y - old;
            var max = Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height);
            var target = Math.Clamp(_scroll.Offset.Y + delta, 0, max);
            var scrolled = target - _scroll.Offset.Y;
            _scroll.Offset = new Vector(_scroll.Offset.X, target);
            _scroll.UpdateLayout();
            p.Pointer += new Point(0, scrolled);
            p.Bias += delta - scrolled;
        }

        PlaceDragged();
    }

    private void Build()
    {
        var s = Shown;
        if (_naming is { } naming && !s.Graph.Contains(naming))
        {
            _naming = null;
        }

        _dependencies = new Dependencies(s.Graph);
        // What's held: the node's run, which moves with it; on its own (Shift), just the node, and a node that now takes
        // it as the node above shows as changed, not carried.
        _dragRun = _push is { } dragging ? dragging.Mode == MoveMode.Relink ? [dragging.Node] : [.. Moves.Run(s.Graph, dragging.Node)] : [];
        _wallRun = _push?.Wall is { } wall ? [.. Moves.Run(s.Graph, wall)] : [];
        _carried.Clear();
        _rails.Clear();
        _nodes.Children.Clear();
        _bars.Clear();
        _views.Clear();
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
        Mark();
    }

    /// <summary>Adds a block's nodes, each followed by its own blocks. <paramref name="path"/> names the controls (for
    /// tests): Node3 at the top, Node3.then.1 inside it.</summary>
    private void AddNodes(AppState s, IReadOnlyList<Node> nodes, string path, int depth, NodeId? owner, string? blockName)
    {
        var folded = Folded(nodes);
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            var joinsAbove = i > 0 && Moves.TakesAbove(node);
            var joinsBelow = i + 1 < nodes.Count && Moves.TakesAbove(nodes[i + 1]);
            if (folded.Contains(i))
            {
                // A long run folded while dragging: one row for the hidden stretch, so what's being pushed stays in view.
                if (!folded.Contains(i - 1))
                {
                    var count = Enumerable.Range(i, nodes.Count - i).TakeWhile(folded.Contains).Count();
                    _nodes.Children.Add(MoreRow(node.Id, count, depth));
                }

                continue;
            }

            var at = path.Length == 0 ? $"{i + 1}" : $"{path}.{i + 1}";
            var view = NodeView(s, node, i, at, depth, _dependencies.UsedBy(node.Id).Count);
            Join((Border)view, node, depth, joinsAbove, joinsBelow, i == 0 && Moves.TakesAbove(node));
            _nodes.Children.Add(view);
            _views[node.Id] = (Border)view;
            if (!s.Expanded.Contains(node.Id))
            {
                continue;
            }

            foreach (var block in node.Blocks)
            {
                var blockPath = $"{at}.{block.Name.Replace(' ', '-')}";
                var header = BlockHeader(node, block, blockPath, depth + 1);
                _nodes.Children.Add(header);
                AddNodes(s, block.Nodes, blockPath, depth + 1, node.Id, block.Name);
            }
        }
    }

    // ----- Runs joined by "the node above" (owner, 18 November 2026)

    /// <summary>
    /// Shows a row's place in a run joined by "the node above": a rail in the gutter to the row above and below, and a
    /// cap where the run hangs from its block's start (a first node taking what the block starts from, which keeps it
    /// first). While dragging, the run's rows also join into one outlined card.
    /// </summary>
    private void Join(Border view, Node node, int depth, bool up, bool down, bool anchored)
    {
        if (!(up || down || anchored))
        {
            return;
        }

        var x = depth * Indent + 8;
        var top = new Border { Width = 2, IsVisible = up || anchored };
        var bottom = new Border { Width = 2, IsVisible = down };
        Grid.SetRow(bottom, 1);
        var rail = new Grid
        {
            RowDefinitions = new RowDefinitions("*,*"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(x, -6, 0, -6),
            Name = "Rail" + view.Name?["Node".Length..], // for tests: Rail2 joins node 2
        };
        rail.Children.Add(top);
        rail.Children.Add(bottom);
        var parts = new List<Control> { top, bottom };
        var panel = (Panel)view.Child!;
        panel.Children.Insert(0, rail);
        if (anchored)
        {
            var cap = new Border { Width = 8, Height = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(x - 3, -6, 0, 0) };
            ToolTip.SetTip(cap, "Takes what its block starts from as the node above, so it stays first");
            cap.Name = "Anchor" + view.Name?["Node".Length..];
            panel.Children.Insert(0, cap);
            parts.Add(cap);
        }

        if (node.Blocks.Count == 0)
        {
            var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(x - 2, 0, 0, 0) };
            panel.Children.Insert(0, dot);
            parts.Add(dot);
        }

        foreach (var part in parts)
        {
            part.Token(Border.BackgroundProperty, Tokens.Border);
        }

        _rails.Add((node.Id, [.. parts]));
        Card(view, up, down, node.Id);
    }

    /// <summary>While dragging, joins a run's rows into one outlined card: no gap or rounding between them.</summary>
    private void Card(Border view, bool up, bool down, NodeId id)
    {
        if (_push is null || !(up || down))
        {
            return;
        }

        var r = Tokens.RadiusM;
        view.BorderThickness = new Thickness(1, up ? 0 : 1, 1, down ? 0 : 1);
        view.CornerRadius = new CornerRadius(up ? 0 : r, up ? 0 : r, down ? 0 : r, down ? 0 : r);
        view.Margin = new Thickness(view.Margin.Left, 0, view.Margin.Right, down ? -1 : 0);
        view.Token(Border.BorderBrushProperty, _wallRun.Contains(id) ? Tokens.Error : _dragRun.Contains(id) ? Tokens.Joined : Tokens.Border);
    }

    /// <summary>Which of a block's nodes to fold while dragging: the middle of each run longer than four, keeping its
    /// first and last, and the node held.</summary>
    private HashSet<int> Folded(IReadOnlyList<Node> nodes)
    {
        var folded = new HashSet<int>();
        if (_push is not { } p)
        {
            return folded;
        }

        for (var i = 0; i < nodes.Count;)
        {
            var j = i;
            while (j + 1 < nodes.Count && Moves.TakesAbove(nodes[j + 1]))
            {
                j++;
            }

            if (j - i + 1 > 4)
            {
                folded.UnionWith(Enumerable.Range(i + 1, j - i - 1).Where(k => nodes[k].Id != p.Node));
            }

            i = j + 1;
        }

        return folded;
    }

    /// <summary>The row standing for a folded stretch of a run.</summary>
    private Control MoreRow(NodeId first, int count, int depth)
    {
        var x = depth * Indent + 8;
        var rail = new Border { Width = 2, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(x, -4, 0, -4) };
        rail.Token(Border.BackgroundProperty, _dragRun.Contains(first) ? Tokens.Joined : Tokens.Border);
        var text = Ui.Text($"⋯ {count} more, joined as the node above", Tokens.TextSmall, Tokens.Muted);
        text.Margin = new Thickness(depth * Indent + NumberWidth, 0, 0, 0);
        var row = new Border
        {
            Child = new Panel { Children = { rail, text } },
            Padding = new Thickness(Tokens.SpaceS, 3),
            Margin = new Thickness(Tokens.SpaceXs, 0),
            Name = "More",
        };
        if (_dragRun.Contains(first))
        {
            row.Token(Border.BackgroundProperty, Tokens.Selected);
            row.ZIndex = 10;
            _carried.Add(row);
        }

        Card(row, true, true, first);
        return row;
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
        var s = Shown;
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

        // The run the focus is in (or the run held, while dragging) shows its rail in colour.
        var run = _push is not null ? _dragRun : focus is { } r ? Moves.Run(s.Graph, r).ToHashSet() : [];
        foreach (var (id, parts) in _rails)
        {
            foreach (var part in parts)
            {
                part.Token(Border.BackgroundProperty, run.Count > 1 && run.Contains(id) ? Tokens.Joined : Tokens.Border);
            }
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
        AddCell(grid, 3, Output(s.ResultOf(node.Id), node.Operation));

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

        Highlight(border, node.Id);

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

    // ----- Pushing (release-0.2.0.md and spike D, docs/spikes/d-push-drag.md; owner, 18 November 2026)
    //
    // A drag pushes the node through the graph. The graph shown while dragging is a preview: each step is a real move
    // (Moves.Step within a block, Moves.Into across one), in the mode the keys held choose, so it's valid at
    // every step. The rows slide from where they were drawn to their new places, and the dragged row follows the pointer
    // with some give: it has to be pushed past the middle of the run in the way, and a little further, before that run
    // gives way.

    // The feel, together so it can be tuned.
    private const double StartDrag = 4, ResistBase = 10, ResistPerRow = 3, EdgeBand = 40, EdgeSpeed = 14, CancelWidth = 20;
    private static readonly TimeSpan OpenAfter = TimeSpan.FromMilliseconds(400);

    /// <summary>The next step one way: the preview it would give, how far the rows passed reach (pixels, rows), or why
    /// it can't go (and the row in the way), or a collapsed node to open first.</summary>
    private sealed record Candidate(AppState? To, double Run, int Rows, string? Refused, NodeId? Wall, NodeId? Open, bool Back = false);

    private sealed class Push
    {
        public required NodeId Node { get; init; }
        public required AppState Start { get; init; }
        public required AppState Preview { get; set; }
        public required double Grab { get; init; }
        public required IReadOnlyDictionary<NodeId, Relation> Related { get; init; }
        public MoveMode Mode { get; set; } = MoveMode.Carry;
        public Point Pointer { get; set; }

        // Which way the pointer last moved (−1 up, +1 down), from where it last turned, so a slow hand still counts:
        // the graph scrolls only that way to keep rows in view.
        public int Heading { get; set; }

        public double HeadingFrom { get; set; }
        public Point Viewport { get; set; }
        public bool? Into { get; set; }
        public Candidate? Up { get; set; }
        public Candidate? Down { get; set; }
        public NodeId? Opening { get; set; }
        public DateTime OpeningSince { get; set; }
        public HashSet<NodeId> Opened { get; } = [];
        public NodeId? Wall { get; set; }
        public IReadOnlySet<NodeId> Changed { get; set; } = new HashSet<NodeId>();

        // The steps taken, each with its direction: pushing back the other way retraces them, so what was collected or
        // pushed along goes back where it came from (owner, 18 November 2026).
        public List<(AppState Before, int By)> Steps { get; } = [];

        // On the strip at the left edge: shown as it was, and let go there, nothing moves.
        public bool Cancelling { get; set; }

        // How far the row was moved by things other than steps (folding, opening) that scrolling couldn't take up, so
        // a fold doesn't count as a push.
        public double Bias { get; set; }
    }

    private Push? _push;
    private HashSet<NodeId> _dragRun = [];
    private HashSet<NodeId> _wallRun = [];
    private readonly List<Control> _carried = [];
    private readonly List<(NodeId Id, Control[] Parts)> _rails = [];
    private bool _compensate;
    private AppState? _holding; // the preview, still shown while the drop is asked about
    private bool _animate;
    private Border? _marker;
    private Avalonia.Threading.DispatcherTimer? _tick;

    /// <summary>A push finished: the move to make. The head asks first if what any node uses changed.</summary>
    public Func<Func<AppState, MoveOutcome>, Task>? Pushed { get; set; }

    /// <summary>Whether a node is being dragged.</summary>
    public bool Dragging => _push is not null;

    private AppState Shown => _push is { } p ? (p.Cancelling ? p.Start with { Expanded = Opened(p) } : p.Preview) : _holding ?? _store.State;

    // The strip at the graph's left edge while dragging: let go on it to cancel (owner, 18 November 2026).
    private readonly Border _cancel = CancelStrip();

    // Resting, the strip says "Cancel" down its length: an icon there read as part of the nearest node's row (owner,
    // 18 November 2026). Under the pointer it widens and says what letting go does.
    private static Border CancelStrip()
    {
        var resting = new LayoutTransformControl
        {
            LayoutTransform = new RotateTransform(-90), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Text("Cancel", Tokens.TextSmall, Tokens.Error, FontWeight.SemiBold),
        };
        var active = Ui.Text("Release to cancel", Tokens.TextSmall, Tokens.Error, FontWeight.SemiBold);
        active.IsVisible = false;
        active.HorizontalAlignment = HorizontalAlignment.Center;
        active.VerticalAlignment = VerticalAlignment.Center;
        return new Border
        {
            Width = CancelWidth, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Stretch, IsVisible = false,
            CornerRadius = new CornerRadius(0, Tokens.RadiusM, Tokens.RadiusM, 0), IsHitTestVisible = false, Name = "CancelStrip",
            Child = new Panel { Children = { resting, active } },
        };
    }

    // Why a push won't go further, over the bottom of the graph: a banner would move the graph under the pointer.
    private readonly Border _hint = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(Tokens.SpaceS),
        Padding = new Thickness(Tokens.SpaceS, Tokens.SpaceXs), CornerRadius = new CornerRadius(Tokens.RadiusM), BorderThickness = new Thickness(1),
        IsVisible = false, IsHitTestVisible = false, MaxWidth = 380, Name = "PushHint",
        Child = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = Tokens.TextSmall },
    };

    private void Hint(string? text)
    {
        _hint.IsVisible = text is not null;
        if (text is not null)
        {
            ((TextBlock)_hint.Child!).Text = text;
            _hint.Token(Border.BackgroundProperty, Tokens.Surface);
            _hint.Token(Border.BorderBrushProperty, Tokens.Error);
            ((TextBlock)_hint.Child!).Token(TextBlock.ForegroundProperty, Tokens.Text);
        }
    }

    private void ShowCancel()
    {
        var active = _push?.Cancelling == true;
        _cancel.IsVisible = _push is not null;
        _cancel.Width = active ? 150 : CancelWidth;
        var parts = ((Panel)_cancel.Child!).Children;
        parts[0].IsVisible = !active;
        parts[1].IsVisible = active;
        _cancel.Token(Border.BackgroundProperty, active ? Tokens.Tint(Tokens.Error) : Tokens.Faint(Tokens.Error));
    }

    /// <summary>Where a row is drawn: its place, moved by any slide still running.</summary>
    private static double Top(Control view) => view.Bounds.Y + ((view.RenderTransform as TranslateTransform)?.Y ?? 0);

    private static void Slide(Control view, double from)
    {
        var t = new TranslateTransform(0, from);
        view.RenderTransform = t;
        t.Transitions =
        [
            new Avalonia.Animation.DoubleTransition
            {
                Property = TranslateTransform.YProperty,
                Duration = TimeSpan.FromMilliseconds(Math.Min(260, 110 + Math.Abs(from) * 0.4)),
                Easing = new Avalonia.Animation.Easings.CubicEaseOut(),
            },
        ];
        t.Y = 0;
    }

    /// <summary>The highlight for a row while pushing, if any: red for the row in the way, amber for a node whose input
    /// would change, else how it's related to the node pushed.</summary>
    private void Highlight(Border border, NodeId id)
    {
        if (_push is not { } p)
        {
            return;
        }

        if (_dragRun.Contains(id))
        {
            // The run held lifts as one card: what's joined as the node above goes where it goes.
            border.Token(Border.BackgroundProperty, Tokens.Selected);
            border.ZIndex = 10;
            _carried.Add(border);
            if (id == p.Node)
            {
                border.BoxShadow = BoxShadows.Parse("0 4 12 0 #40000000");
                _marker = new Border { Width = 2, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0), CornerRadius = new CornerRadius(1) };
                ((Panel)border.Child!).Children.Add(_marker);
            }

            return;
        }

        var tint =
            _wallRun.Contains(id) ? Tokens.Tint(Tokens.Error)
            : p.Opening == id ? Tokens.Tint(Tokens.Joined)
            : p.Changed.Contains(id) ? Tokens.Tint(Tokens.Warning)
            : p.Related.TryGetValue(id, out var r) ? r switch
            {
                Relation.AboveDirect => Tokens.Tint(Tokens.Joined),
                Relation.AboveIndirect => Tokens.Faint(Tokens.Joined),
                Relation.UsesDirect => Tokens.Tint(Tokens.Uses),
                Relation.UsesIndirect => Tokens.Faint(Tokens.Uses),
                Relation.UsedByDirect => Tokens.Tint(Tokens.UsedBy),
                _ => Tokens.Faint(Tokens.UsedBy),
            }
            : null;
        if (tint is not null)
        {
            border.Token(Border.BackgroundProperty, tint);
            border.Tag = tint; // for tests: which highlight the row shows
        }
    }

    private void DragMoved(PointerEventArgs e)
    {
        if (_press is not { } press || !e.GetCurrentPoint(_nodes).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var at = e.GetPosition(_nodes);
        if (_push is null)
        {
            if (Math.Abs(at.Y - press.Start.Y) < StartDrag || !_views.TryGetValue(press.Node, out var view))
            {
                return;
            }

            var s = _store.State;
            _push = new Push
            {
                Node = press.Node, Start = s, Preview = s, HeadingFrom = press.Start.Y, Grab = press.Start.Y - view.Bounds.Y, Related = Relations.Of(s.Graph, press.Node),
            };
            e.Pointer.Capture(_nodes);
            _tick = new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(16), Avalonia.Threading.DispatcherPriority.Normal, (_, _) => Tick());
            _tick.Start();
            _compensate = true; // long runs fold as the drag starts
            Legend();
            Rebuild();
        }

        var p = _push;
        if (Math.Abs(at.Y - p.HeadingFrom) >= 2)
        {
            (p.Heading, p.HeadingFrom) = (Math.Sign(at.Y - p.HeadingFrom), at.Y);
        }

        p.Pointer = at;
        p.Viewport = e.GetPosition(_scroll);
        Alone(e.KeyModifiers.HasFlag(KeyModifiers.Shift), evaluate: false);

        var cancelling = at.X < CancelWidth;
        if (cancelling != p.Cancelling)
        {
            // Onto the strip, everything slides back to where it was; off it, back to where the push had got to.
            (p.Cancelling, p.Opening, p.Wall, p.Up, p.Down) = (cancelling, null, null, null, null);
            _animate = true;
            Rebuild();
        }

        ShowCancel();
        Evaluate();
    }

    /// <summary>
    /// Shift held or let go while dragging (owner, 18 November 2026): held, the node moves on its own, re-linking, what
    /// would take a different input shown amber and asked about on release; what can't be (a name below what it names)
    /// stops it, red. Called by the head as the key changes too, so it shows at once, not at the next movement.
    /// </summary>
    public void Alone(bool alone, bool evaluate = true)
    {
        var mode = alone ? MoveMode.Relink : MoveMode.Carry;
        if (_push is not { } p || mode == p.Mode)
        {
            return;
        }

        (p.Mode, p.Up, p.Down, p.Wall) = (mode, null, null, null);
        Legend();
        if (evaluate)
        {
            Rebuild();
            Evaluate();
        }
    }

    /// <summary>Takes a step if the pointer has pushed far enough, then puts the dragged row under the pointer.</summary>
    private void Evaluate(int depth = 0)
    {
        if (_push is not { } p || !_views.TryGetValue(p.Node, out var view))
        {
            return;
        }

        if (p.Cancelling)
        {
            Hint(null);
            PlaceDragged();
            return;
        }

        var into = p.Pointer.X >= _nodes.Bounds.Width - OutputWidth;
        if (p.Into != into || p.Up is null || p.Down is null)
        {
            (p.Into, p.Up, p.Down) = (into, Next(p, -1, into, p.Mode), Next(p, 1, into, p.Mode));
        }

        var shift = p.Pointer.Y - p.Grab - view.Bounds.Y + p.Bias;
        var c = shift < 0 ? p.Up : p.Down;
        var far = Math.Abs(shift) > Threshold(c);

        // Spring-loaded: pushing into a collapsed node opens it after a pause.
        var opening = c.Open is { } o && Math.Abs(shift) > ResistBase ? o : (NodeId?)null;
        if (opening != p.Opening)
        {
            (p.Opening, p.OpeningSince) = (opening, DateTime.UtcNow);
            Rebuild();
            return;
        }

        if (far && c.To is { } next && depth < 20)
        {
            if (c.Back)
            {
                p.Steps.RemoveAt(p.Steps.Count - 1);
            }
            else
            {
                p.Steps.Add((p.Preview, shift < 0 ? -1 : 1));
            }

            Step(p, next);
            CloseBehind(p);
            Evaluate(depth + 1);
            return;
        }

        var wall = far ? c.Wall : null;
        if (wall != p.Wall)
        {
            p.Wall = wall;
            Rebuild();
        }

        Hint(far ? c.Refused : null);

        PlaceDragged();
    }

    private void Step(Push p, AppState next)
    {
        // Whatever the node is inside stays open (retracing can take it back into a node closed behind it).
        p.Opened.UnionWith(Owners(next.Graph, p.Node).Where(o => !p.Start.Expanded.Contains(o)));
        p.Preview = next with { Expanded = Opened(p), Selected = p.Node };
        (p.Up, p.Down, p.Wall) = (null, null, null);
        p.Changed = Moves.Changed(p.Start.Graph, p.Preview.Graph).ToHashSet();
        _animate = true;
        Rebuild();
    }

    private static HashSet<NodeId> Opened(Push p) => [.. p.Start.Expanded, .. p.Opened];

    private static IEnumerable<NodeId> Owners(Graph graph, NodeId id) => graph.Find(id)?.Owners.Select(o => o.Owner.Id) ?? [];

    /// <summary>Closes again a node the push opened, once the push has gone past it rather than in (release-0.2.0.md).
    /// The rows it hid go, so the held row is kept under the pointer.</summary>
    private void CloseBehind(Push p)
    {
        var owners = Owners(p.Preview.Graph, p.Node).ToHashSet();
        if (p.Opened.RemoveWhere(o => !owners.Contains(o)) > 0)
        {
            _compensate = true;
            Step(p, p.Preview);
        }
    }

    private static double Threshold(Candidate? c) => c is null ? ResistBase : c.Run / 2 + ResistBase + ResistPerRow * c.Rows;

    /// <summary>Puts the dragged row under the pointer: freely at first, then with a little give as it pushes against
    /// the run in the way; and the pointer's place from left to right marked in it.</summary>
    private void PlaceDragged()
    {
        if (_push is not { } p || !_views.TryGetValue(p.Node, out var view))
        {
            return;
        }

        var shift = p.Pointer.Y - p.Grab - view.Bounds.Y + p.Bias;
        var half = Threshold(shift < 0 ? p.Up : p.Down) / 2;
        var shown = Math.Abs(shift) <= half ? shift : Math.Sign(shift) * (half + half * Math.Tanh((Math.Abs(shift) - half) / half));
        foreach (var carried in _carried)
        {
            carried.RenderTransform = new TranslateTransform(0, shown);
        }
        if (_marker is not null)
        {
            var into = p.Pointer.X >= _nodes.Bounds.Width - OutputWidth;
            _marker.Margin = new Thickness(Math.Clamp(p.Pointer.X - view.Bounds.X - view.Padding.Left, 0, Math.Max(0, view.Bounds.Width - 12)), 0, 0, 0);
            _marker.Token(Border.BackgroundProperty, into ? Tokens.Accent : Tokens.Muted);
        }
    }

    /// <summary>The next step up (−1) or down (+1) from the preview: past the nearest run in the way (carrying or alone),
    /// into a node with blocks if the pointer is on the right, or out of the block at its end.</summary>
    private Candidate Next(Push p, int by, bool into, MoveMode mode)
    {
        var s = p.Preview;
        var id = p.Node;
        if (s.Graph.Find(id) is not { } place)
        {
            return new Candidate(null, 0, 0, null, null, null);
        }

        // Pushing back the way it came retraces the last step, putting back what it collected or pushed along.
        if (p.Steps.Count > 0 && p.Steps[^1].By == -by)
        {
            return Make(s, p.Steps[^1].Before, id) with { Back = true };
        }

        var step = Moves.Step(s, id, by, mode);
        if (step.Moved && step.State.Graph.Find(id) is { } after)
        {
            // The nearest sibling passed: into it if it has blocks and is open, its contents in view (owner, 18 November
            // 2026); a collapsed one only if the pointer is on the right, opening it after a pause.
            var index = after.Nodes.Select((n, i) => (n.Id, i)).ToDictionary(e => e.Id, e => e.i);
            var passed = place.Nodes.Select((n, i) => (n, i))
                .Where(e => e.n.Id != id && (by < 0 ? e.i < place.Index && index[e.n.Id] > after.Index : e.i > place.Index && index[e.n.Id] < after.Index))
                .Select(e => e.n).ToList();
            var near = by < 0 ? passed[^1] : passed[0];
            if (near.Blocks.Count > 0 && (into || s.Expanded.Contains(near.Id)))
            {
                if (!s.Expanded.Contains(near.Id))
                {
                    return new Candidate(null, 0, 0, null, null, near.Id);
                }

                var block = by < 0 ? near.Blocks[^1] : near.Blocks[0];
                var inside = Moves.Into(s, id, new Slot(near.Id, block.Name, by < 0 ? block.Nodes.Count : 0), mode);
                return inside.Moved ? Make(s, inside.State, id) : new Candidate(null, 0, 0, inside.Refused, near.Id, null);
            }

            return Make(s, step.State, id);
        }

        // At the end of its block (or stopped by what it can't leave behind): out of the block, past the node holding it.
        var edge = by < 0 ? place.Index == 0 : place.Index == place.Nodes.Count - 1;
        if (place.Owners.Count > 0)
        {
            var outer = s.Graph.Find(place.Owners[^1].Owner.Id)!;
            var at = outer.Index + (by > 0 ? 1 : 0);
            var slot = outer.Owners.Count > 0 ? new Slot(outer.Owners[^1].Owner.Id, outer.Owners[^1].Block, at) : new Slot(null, null, at);
            var exit = Moves.Into(s, id, slot, mode);
            if (exit.Moved)
            {
                return Make(s, exit.State, id);
            }

            return new Candidate(null, 0, 0, edge ? exit.Refused : step.Refused, Neighbour(s, id, by), null);
        }

        return edge ? new Candidate(null, 0, 0, null, null, null) : new Candidate(null, 0, 0, step.Refused, Neighbour(s, id, by), null);
    }

    /// <summary>A step's preview, with how far the rows it passes reach, as drawn now.</summary>
    private Candidate Make(AppState from, AppState to, NodeId id)
    {
        to = to with { Expanded = from.Expanded };
        var was = Tree.Showing(from).Select(n => n.Id).ToList();
        var now = Tree.Showing(to).Select(n => n.Id).ToList();
        var (i, j) = (was.IndexOf(id), now.IndexOf(id));
        var passed = was.Where((n, k) => n != id && now.IndexOf(n) is var m && m >= 0 && (k < i) != (m < j)).ToList();
        var run = passed.Sum(n => _views.TryGetValue(n, out var v) ? v.Bounds.Height + 1 : 0);
        return new Candidate(to, run, passed.Count, null, null, null);
    }

    private static NodeId? Neighbour(AppState s, NodeId id, int by)
    {
        var shown = Tree.Showing(s).Select(n => n.Id).ToList();
        var k = shown.IndexOf(id) + by;
        return k >= 0 && k < shown.Count ? shown[k] : null;
    }

    /// <summary>Scrolls while the pointer is near the top or bottom, and opens a collapsed node pushed into long enough.</summary>
    private void Tick()
    {
        if (_push is not { } p)
        {
            return;
        }

        // Scrolls when the pointer nears the top or bottom, or when what's held does, with fewer than two free rows
        // beyond it in view (release-0.2.0.md), so there's always something in sight to push past. The second only the
        // way the pointer is going, or picking up a node near the top would set the graph scrolling.
        var vp = p.Viewport;
        var height = _scroll.Bounds.Height;
        var (top, bottom) = (vp.Y, vp.Y);
        if (Held() is { } held)
        {
            var lead = 2 * (held.Row + 1);
            top = Math.Min(top, p.Heading < 0 ? held.Top - lead : top);
            bottom = Math.Max(bottom, p.Heading > 0 ? held.Bottom + lead : bottom);
        }

        var speed = top < EdgeBand ? -(EdgeBand - top) / EdgeBand : bottom > height - EdgeBand ? (bottom - (height - EdgeBand)) / EdgeBand : 0;
        var max = Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height);
        if (speed != 0 && (speed < 0 ? _scroll.Offset.Y > 0 : _scroll.Offset.Y < max))
        {
            _scroll.Offset = new Vector(_scroll.Offset.X, Math.Clamp(_scroll.Offset.Y + Math.Clamp(speed, -1, 1) * EdgeSpeed, 0, max));
            _scroll.UpdateLayout();
            if (_scroll.TranslatePoint(vp, _nodes) is { } content)
            {
                p.Pointer = content;
            }

            Evaluate();
        }

        if (p.Opening is { } open && DateTime.UtcNow - p.OpeningSince >= OpenAfter)
        {
            p.Opened.Add(open);
            p.Opening = null;
            _compensate = true; // what opens above mustn't count as a push
            Step(p, p.Preview);
            Evaluate();
        }
    }

    /// <summary>Where the rows held are drawn, in the scroll viewer, and the height of a row.</summary>
    private (double Top, double Bottom, double Row)? Held()
    {
        if (_push is not { } p || !_views.TryGetValue(p.Node, out var view))
        {
            return null;
        }

        var (top, bottom) = (double.MaxValue, double.MinValue);
        foreach (var row in _carried)
        {
            if (row.TranslatePoint(default, _scroll) is { } at)
            {
                (top, bottom) = (Math.Min(top, at.Y), Math.Max(bottom, at.Y + row.Bounds.Height));
            }
        }

        return top <= bottom ? (top, bottom, view.Bounds.Height) : null;
    }

    private void DragReleased(PointerReleasedEventArgs e)
    {
        _press = null;
        if (_push is not { } p)
        {
            return;
        }

        EndPush();
        e.Pointer.Capture(null);
        var graph = p.Cancelling ? p.Start.Graph : p.Preview.Graph;
        _animate = true;
        if (ReferenceEquals(graph, p.Start.Graph))
        {
            Rebuild();
            return;
        }

        // Shown as dropped while the head asks (if it must), then from the store.
        _holding = p.Preview;
        Rebuild();
        if (Pushed is { } pushed)
        {
            _ = Finish(pushed(Drop));
        }

        // A node it was pushed into stays open, so it's seen where it went; any other opened while pushing closes. The
        // drop is the preview's graph, so if the graph changed while dragging (an assistant's edit, say), dropping would
        // undo that change: that's refused, saying so (wrong must be loud).
        MoveOutcome Drop(AppState s)
        {
            if (!ReferenceEquals(s.Graph, p.Start.Graph))
            {
                return new MoveOutcome(s, "The graph changed while you were dragging, so nothing moved. Drag it again.", []);
            }

            var after = Commands.Edit(s, graph, p.Node);
            var opened = Owners(graph, p.Node).Where(p.Opened.Contains).ToList();
            return new MoveOutcome(opened.Count > 0 ? after with { Expanded = new HashSet<NodeId>([.. after.Expanded, .. opened]) } : after,
                null, Moves.Changed(p.Start.Graph, graph));
        }
    }

    private async Task Finish(Task done)
    {
        await done;
        _holding = null;
        _animate = true;
        Rebuild();
    }

    /// <summary>Stops a drag (Esc), everything sliding back to where it was.</summary>
    public void CancelDrag()
    {
        if (_push is null)
        {
            return;
        }

        EndPush();
        _press = null;
        _animate = true;
        Rebuild();
    }

    private void EndPush()
    {
        _tick?.Stop();
        _tick = null;
        _push = null;
        _marker = null;
        ShowCancel();
        Legend();
        Hint(null);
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

    private static Control Output(Value? value, string? operation = null)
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
                var warned = new DockPanel { Children = { mark, Ui.Text(NodeText.Output(value, operation), Tokens.TextSmall, Tokens.Warning) }, Name = "Warned" };
                ToolTip.SetTip(warned, string.Join('\n', value.Warnings));
                return warned;
            default:
                var text = Ui.Text(NodeText.Output(value, operation), Tokens.TextSmall, Tokens.Muted);
                ToolTip.SetTip(text, value.Summary);
                return text;
        }
    }
}
