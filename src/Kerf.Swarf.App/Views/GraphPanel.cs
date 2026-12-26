using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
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
public sealed partial class GraphPanel : UserControl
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
    private NodeUses _nodeUses = new(Graph.Empty);

    // Each node's view as last built, by id: pressing a node selects it and so rebuilds the views.
    private readonly Dictionary<NodeId, Border> _views = [];
    private (NodeId Node, Point Start)? _press;
    private NodeId? _hovered;

    /// <param name="store">The store.</param>
    /// <param name="addNode">Opens the palette to add a node: after the selected node, or (given) at the end of a block.</param>
    /// <summary>The window's keys as the maker reads them, for the tooltips here that name a key: the rows built again
    /// whenever they change.</summary>
    public KeyNames Keys
    {
        get => _keyNames;
        set
        {
            _keyNames.Changed -= ShowKeys;
            _keyNames = value;
            value.Changed += ShowKeys;
            ShowKeys();
        }
    }

    private KeyNames _keyNames = KeyNames.Swarfs;

    // The suppressed tags shown now, whose tooltips name a key: named again when the keys change, the rows never rebuilt
    // for it (that would take a name being typed away from under the maker).
    private readonly List<Control> _suppressedTags = [];

    private string SuppressedTip() =>
        $"Suppressed: the model is worked out without it, as if it were deleted, and every value it has is kept. Switch it back on in the inspector{(Keys.Of("node.suppress-toggle") is { } toggle ? $", or {toggle}" : "")}.";

    private void ShowKeys()
    {
        foreach (var tag in _suppressedTags)
        {
            ToolTip.SetTip(tag, SuppressedTip());
        }
    }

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
            if (!ReferenceEquals(before.Graph, after.Graph) || !ReferenceEquals(before.Results, after.Results) || before.Selection != after.Selection ||
                before.VolumesLanded != after.VolumesLanded ||
                !ReferenceEquals(before.Told, after.Told) ||
                before.Editing != after.Editing || before.PreviewWith != after.PreviewWith || !ReferenceEquals(before.Expanded, after.Expanded))
            {
                Rebuild();
            }

            // A node selected from elsewhere (a problem chosen, "Go to" its cause, the view) is scrolled into sight.
            if (before.Selected != after.Selected && after.Selected is { } selected && _views.TryGetValue(selected, out var row))
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() => row.BringIntoView(), Avalonia.Threading.DispatcherPriority.Background);
            }

            SaySelection(before, after);
        };
        _nodes.PointerMoved += (_, e) => DragMoved(e);
        _nodes.PointerReleased += (_, e) => DragReleased(e);
        this.Named("The graph");
        Rebuild();
    }

    // The selected nodes' rows, the graph's selection to assistive technology (ListPeer): what a screen reader is told
    // of as the arrows move the selection, the keyboard's focus staying on the graph. Several, with several selected.
    private readonly List<ListRow> _selectedRows = [];

    // Each node's shell for assistive technology, kept from build to build round its row as drawn anew (NodeView).
    private readonly Dictionary<NodeId, ListRow> _rows = [];

    // Where a row as drawn is in the list of rows: its shell's place, as the row itself sits at the top of its shell.
    private static double Y(Control view) => view.Bounds.Y + (view.Parent is ListRow shell ? shell.Bounds.Y : 0);

    protected override AutomationPeer OnCreateAutomationPeer() => new ListPeer(this, () => _selectedRows, multiple: true);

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
            ? [(Tokens.Uses, "used by this node"), (Tokens.UsedBy, "uses this node"), (Tokens.Joined, "joined: works on the node before")]
            : [
                (Tokens.Joined, "joined: works on the node before"), (Tokens.Uses, "it uses"), (Tokens.UsedBy, "uses it"),
                (Tokens.Warning, _push.Mode == MoveMode.Splice ? "will take a different input: asked" : "will give something else: asked"),
                (Tokens.Error, "in the way"),
            ];
        // What's held, and how to hold the other: a newcomer finds Shift here, at the moment the run lifts whole.
        if (_push is { } p)
        {
            items =
            [
                (Tokens.Selected, Ui.Keys(p.Mode switch
                {
                    MoveMode.Carry when p.Several => $"holding the {p.SelectedAlone.Count} nodes selected, as they are{Between(p.Alone, p.SelectedAlone)}: let go of both for them with their runs",
                    MoveMode.Splice => "holding this node alone, spliced: Ctrl+Shift for it as it is; let go for its run",
                    MoveMode.Carry => "holding this node alone, as it is: let go of Ctrl for it spliced; of both for its run",
                    _ when p.Several => $"holding the {p.SelectedAlone.Count} nodes selected with their runs ({p.Held.Count} nodes{Between(p.Held, p.SelectedRuns)}): Ctrl+Shift for them as they are; a splice takes one node, so select it alone",
                    _ when p.Held.Count > 1 => $"holding the whole run of {p.Held.Count}: Ctrl+Shift for this node alone, as it is; Shift for it alone, spliced",
                    _ => "holding this node: Ctrl+Shift to pass one node at a time, as it is; Shift to splice it",
                })),
                .. items,
            ];
        }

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
        _suppressedTags.Clear();
        // Where each row was drawn, to slide the rows from there to their new places (pushing).
        var before = _animate ? _views.ToDictionary(v => v.Key, v => Top(v.Value)) : null;
        _animate = false;
        var compensate = _compensate && _push is { } held && _views.TryGetValue(held.Node, out var was0) ? Y(was0) : (double?)null;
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
                if (!_dragRun.Contains(id) && before.TryGetValue(id, out var was) && Math.Abs(was - Y(view)) > 0.5)
                {
                    Slide(view, was - Y(view));
                }
            }
        }

        // Folding or opening moved the held row without a push: scroll to keep it under the pointer, and what
        // scrolling can't take up is remembered, so it isn't taken for a push.
        if (compensate is { } old && _push is { } p && _views.TryGetValue(p.Node, out var row) && Math.Abs(Y(row) - old) > 0.5)
        {
            var delta = Y(row) - old;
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
        // Rows told quietly while several are, or were, selected: their change is the list's, told once.
        _quietly = s.Selection.Several || _wasSeveral;
        _wasSeveral = s.Selection.Several;
        if (_naming is { } naming && s.Graph.Find(naming) is null)
        {
            _naming = null;
        }

        _nodeUses = new NodeUses(s.Graph);
        // What's held: the whole run the node is in, lifted as one (owner, 20 November 2026), or with Shift the node
        // alone, to splice it, so the preview shows which is about to move. What else comes (what it uses, going up, and
        // what uses it, going down) slides with the rest as the steps carry it.
        _dragRun = _push is { } dragging ? [.. dragging.HeldFor(dragging.Mode)] : [];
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
        _selectedRows.Clear();
        AddNodes(s, top, "", 0, null, null);
        // The rows of nodes no longer shown go.
        foreach (var gone in _rows.Keys.Where(k => !_views.ContainsKey(k)).ToList())
        {
            _rows.Remove(gone);
        }

        Mark();
        // A node selected but not drawn (inside a node folded) has no row to select: the list has no selection then.
        (ControlAutomationPeer.FromElement(this) as ListPeer)?.Changed();
    }

    /// <summary>Adds a block's nodes, each followed by its own blocks. <paramref name="path"/> names the controls (for
    /// tests): Node3 at the top, Node3.then.1 inside it.</summary>
    private void AddNodes(AppState s, IReadOnlyList<Node> nodes, string path, int depth, NodeId? owner, string? blockName)
    {
        var folded = Folded(s.Graph, nodes);
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            var joinsAbove = i > 0 && Moves.Joined(s.Graph, nodes, i, _store.Registry);
            var joinsBelow = i + 1 < nodes.Count && Moves.Joined(s.Graph, nodes, i + 1, _store.Registry);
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
            // Within a block, a row says whose block it is in, so "1. x" in a body isn't heard as the graph's own first node.
            var within = owner is { } holder && s.Graph.Find(holder) is { } of ? $"in {of.Node.Name ?? Tree.Label(s.Graph, holder)}'s {blockName}" : null;
            var (shell, view) = NodeView(s, node, i, at, depth, _nodeUses.UsedBy(node.Id).Count, within, nodes.Count);
            Join(view, node, depth, joinsAbove, joinsBelow, i == 0 && Moves.Joined(s.Graph, nodes, 0, _store.Registry));
            _nodes.Children.Add(shell);
            _views[node.Id] = view;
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
            // An empty branch gives what its if or switch works on, its From (D3 of docs/format-4.md), and with none
            // it is an error, said here too; a loop's empty block, a group's or a list's is just empty.
            var hint = Ui.Text(
                owner.Operation is not (Flow.If or Flow.Switch) ? "empty"
                : owner.Arguments.ContainsKey(Flow.From) ? "empty: gives what it works on" : "empty, with no From to give",
                Tokens.TextSmall, Tokens.Muted);
            hint.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(hint);
        }

        var add = Ui.IconButton(Icons.Plus, $"Add a node to {owner.Name ?? Tree.Label(Shown.Graph, owner.Id)}'s {block.Name}", () => _addNode((owner.Id, block.Name)), $"Add{path}");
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
        // A graph's parameters are its exported method's arguments (C8).
        ToolTip.SetTip(title, "The graph's parameters: the arguments of the exported method");
        _parameters.Children.Add(title);
        foreach (var node in parameters)
        {
            // A choice (D15): its options in a list, which a customiser offers as the exported method's argument.
            if (node.Operation == BuiltIn.ChoiceNode && node.Arguments.GetValueOrDefault("value") is Literal { Value: ChoiceValue { Of: { } of } held })
            {
                var choice = new ComboBox { ItemsSource = of, SelectedItem = held.Choice, MinWidth = 64, Name = $"Parameter.{node.Name}" }
                    .Named($"The parameter {node.Name}");
                ToolTip.SetTip(choice, node.Name);
                var chosenBy = node.Id;
                choice.SelectionChanged += (_, _) =>
                {
                    if (choice.SelectedItem is string picked && picked != held.Choice)
                    {
                        _store.Dispatch(st => Commands.SetArgument(st, chosenBy, "value", new Literal(held with { Choice = picked })));
                    }
                };
                _parameters.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, Margin = new Thickness(0, 0, Tokens.SpaceS, Tokens.SpaceXs),
                    Children = { Ui.Text(node.Name ?? "", Tokens.TextSmall, Tokens.Muted).Also(t => t.VerticalAlignment = VerticalAlignment.Center), choice },
                });
                continue;
            }

            if (!node.Arguments.TryGetValue("value", out var a) || a is not Literal { Value: NumberValue n } literal)
            {
                continue; // a parameter worked out from other nodes has no value to type here
            }

            // As typed, in its own unit (D8 of docs/format-4.md). A length in the document's unit, an angle or a plain
            // number shows its unit beside the box, since a bare number typed over it gets that same unit; a length in
            // another unit shows it in the box, so typing over it can't change its unit unseen.
            // The kind is the Number's own (owner's ruling on #158); a unit shows beside the box only when it's the one a
            // bare number typed there would get, and every figure is shown, so the box reads back as it is.
            var (typed, unit) = literal.Written;
            var kind = BuiltIn.KindOfNumber((node.Arguments.GetValueOrDefault("kind") as Literal)?.Value is ChoiceValue k ? k.Choice : null);
            var bareUnit = kind switch { Dimension.Length => Shown.Graph.Settings.Length, Dimension.Angle => NumberUnit.Degree, _ => null };
            var beside = n.Dimension == kind && unit == bareUnit;
            var shown = beside ? Expressions.Exact(typed) : Expressions.Number(literal);
            var box = new TextBox
            {
                Text = shown, MinWidth = 64, Name = $"Parameter.{node.Name}",
                InnerLeftContent = Ui.Text(node.Name ?? "", Tokens.TextSmall, Tokens.Muted).Also(t => t.Margin = new Thickness(Tokens.SpaceS, 0, 0, 0)),
                InnerRightContent = Ui.Text(beside ? unit?.Written.Trim() ?? "" : "", Tokens.TextSmall, Tokens.Muted).Also(t => t.Margin = new Thickness(0, 0, Tokens.SpaceS, 0)),
            }.Named($"The parameter {node.Name}");
            var problem = Editors.About(Editors.Problem($"ParameterProblem.{node.Name}"), box);
            problem.MaxWidth = 240;
            var id = node.Id;
            Ui.OnCommit(box, () =>
            {
                var text = box.Text ?? "";
                if (text == shown)
                {
                    return; // left as shown: nothing changes
                }

                var parsed = Expressions.ParseField(Shown.Graph, id, text, kind);
                if (parsed.Argument is not { } given)
                {
                    Editors.Say(problem, $"\"{text}\" can't be read: {parsed.Problem} {node.Name} is still {Expressions.Number(literal)}.");
                    return;
                }

                Editors.Say(problem, null);
                if (!Literals.Same(given, literal))
                {
                    _store.Dispatch(st => Commands.SetArgument(st, id, "value", given));
                }
            });
            _parameters.Children.Add(new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, Tokens.SpaceS, Tokens.SpaceXs), Children = { box, problem } });
        }
    }

    /// <summary>Lights up what the hovered node (or else the selected one) uses and what uses it, without rebuilding. A node
    /// inside a group is marked itself while its row is shown, and by the group's while the group is folded.</summary>
    private void Mark()
    {
        var s = Shown;
        var focus = _hovered is { } h && s.Graph.Find(h) is not null ? h : s.Selected;
        var uses = focus is { } f ? _nodeUses.Uses(f) : new HashSet<NodeId>();
        var usedBy = focus is { } g ? _nodeUses.UsedBy(g) : new HashSet<NodeId>();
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

    private (ListRow Shell, Border Drawn) NodeView(AppState s, Node node, int index, string path, int depth, int useCount, string? within, int count)
    {
        var op = Commands.OperationOf(s.Graph, _store.Registry, node.Operation);
        var grid = new Grid { ColumnDefinitions = Columns(), Margin = new Thickness(depth * Indent, 0, 0, 0) };
        var expanded = s.Expanded.Contains(node.Id);
        var number = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        if (node.Blocks.Count > 0)
        {
            var arrow = Ui.IconButton(expanded ? Icons.ChevronDown : Icons.ChevronRight, $"{(expanded ? "Collapse" : "Expand")} {node.Name ?? Tree.Label(s.Graph, node.Id)}",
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
            ToolTip.SetTip(mark, "A parameter of the graph: exported as an argument, with this as its default");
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

        if (s.Told is { } told && told.Marked.Contains(node.Id))
        {
            // The last edit changed what this node uses (D2 of docs/format-4.md): marked here until the next edit, so
            // the inputs the message named can be found in the list.
            var mark = Icons.Create(Icons.CornerUpRight, 12, Tokens.Accent);
            var inputs = string.Join(", ", Telling.Labels(s.Graph, _store.Registry, [.. told.Changes.Concat(told.Missing).Where(c => c.Node == node.Id)]).Select(l => l.Label));
            ToolTip.SetTip(mark, told.Missing.Any(c => c.Node == node.Id)
                ? $"The last edit left an input missing here: {inputs}."
                : $"The last edit changed what this uses: {inputs}. The message above can put it back.");
            mark.Name = $"Changed{path}";
            name.Children.Add(mark);
        }

        // Suppressed, or off with a node that is (D2, "Suppress"): plainly so, by a mark and the word, never by colour
        // alone, and the row dimmed; a node off with another names the one that was suppressed, the root of it.
        var off = Suppressing.State(s, node.Id);
        if (off is not null)
        {
            var suppressed = node.Suppressed;
            var mark = Icons.Create(suppressed ? Icons.ToggleLeft : Icons.SquareDashed, 12, Tokens.Muted);
            var word = Ui.Text(off, Tokens.TextSmall, Tokens.Muted, suppressed ? FontWeight.SemiBold : FontWeight.Normal);
            word.VerticalAlignment = VerticalAlignment.Center;
            var tag = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { mark, word }, Name = $"{(suppressed ? "Suppressed" : "OffWith")}{path}" };
            if (suppressed)
            {
                _suppressedTags.Add(tag);
            }

            ToolTip.SetTip(tag, suppressed
                ? SuppressedTip()
                : $"Off with {off["off with ".Length..]}: it needs what that suppressed node gave, so it is left out too, handing on what it worked on. It comes back when that node is switched back on.");
            name.Children.Add(tag);
            grid.Opacity = suppressed ? 0.5 : 0.7;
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
        AddCell(grid, 3, Output(s, node.Id, s.ResultOf(node.Id), node.Operation, s.Graph.Settings));

        var bar = new Border
        {
            Width = 3, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(-6, 2, 0, 2), Name = $"Mark{path}",
        };
        _bars.Add((node.Id, bar, hidden));

        // Every node selected looks selected; with several, the primary (what the view shows and the inspector edits) is
        // outlined too, a shape and not a colour alone (C26 asks no colour alone).
        var selected = s.Selection.Contains(node.Id);
        var primary = s.Selection.Several && s.Selected == node.Id;
        // The row as it is drawn: made anew on every build, with its handlers, exactly as a row always was, so nothing of
        // an earlier build can be left on it.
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

        if (primary)
        {
            border.BorderThickness = new Thickness(1.5);
            border.Token(Border.BorderBrushProperty, Tokens.Accent);
            ToolTip.SetTip(border, "The node the view shows and the inspector edits, of those selected");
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
                // Ctrl+click (Cmd+click) adds or takes away, Shift+click extends from the anchor: on release, so a drag begun
                // with Shift or Ctrl held moves as it always did (spliced, or as it is). A plain press on one of several
                // selected waits too: let go without dragging, it selects that one alone; dragged, they all move.
                Hint(null);
                var keys = e.KeyModifiers;
                var adding = keys.HasFlag(KeyModifiers.Control) || keys.HasFlag(KeyModifiers.Meta);
                var extending = keys.HasFlag(KeyModifiers.Shift);
                if (adding || extending || (_store.State.Selection.Several && _store.State.Selection.Contains(node.Id)))
                {
                    _lastNamePress = null;
                    _press = (node.Id, e.GetPosition(_nodes));
                    _pending = (node.Id, adding ? Click.Toggle : extending ? Click.Extend : Click.Alone);
                    return;
                }

                // A double-click on the name names it; anywhere else on a sketch's row, or one of its nodes', it enters sketch
                // mode on the sketch, as the inspector's Draw does, that node selected in it (C20). Checked on the row, as
                // the first click selects and rebuilds it.
                var x = e.GetPosition(grid).X;
                var onName = x >= NumberWidth && x < NumberWidth + NameWidth;
                var now = DateTime.UtcNow;
                var within = Application.Current?.PlatformSettings?.GetDoubleTapTime(PointerType.Mouse) ?? TimeSpan.FromMilliseconds(500);
                if (_lastNamePress is { } last && last.Node == node.Id && now - last.At <= within && last.OnName == onName &&
                    (onName || Sketches(node.Id)))
                {
                    _lastNamePress = null;
                    _press = null;
                    if (onName)
                    {
                        EditName(node.Id);
                    }
                    else
                    {
                        _store.Dispatch(st => SketchCommands.EnterAt(st, node.Id));
                    }

                    e.Handled = true;
                    return;
                }

                _lastNamePress = (node.Id, now, onName);

                _press = (node.Id, e.GetPosition(_nodes));
                _pending = null;
                _store.Dispatch(st => Commands.Select(st, node.Id));
            }
        };

        // A right-click (Ctrl+click on a Mac) asks for the node's menu: on a row not selected it selects that row alone
        // first, as Explorer and Finder do; on one of several selected it keeps them all, for the menu to act on (C15).
        MenuClicks.Attach(border, () =>
        {
            if (!_store.State.Selection.Contains(node.Id))
            {
                _store.Dispatch(st => st.Graph.Find(node.Id) is null ? st : Commands.Select(st, node.Id));
            }

            if (_store.State.Graph.Find(node.Id) is not null)
            {
                MenuAsked?.Invoke(node.Id);
            }
        });

        // The list's item assistive technology holds: a thin shell round the drawn row, kept from build to build by the
        // node's id, so the row a screen reader is on, and its peer, survive an edit. It draws nothing and handles nothing:
        // all it holds is the item's identity, words, selection and fold, and what it does when assistive technology
        // selects or folds it (C26).
        if (!_rows.TryGetValue(node.Id, out var shell))
        {
            var id = node.Id;
            shell = new ListRow
            {
                Key = id,
                // Through assistive technology: only a node still in the graph is selected or folded. Added to the selection,
                // or taken out of it, as Ctrl+click does.
                Choose = () => _store.Dispatch(st => st.Graph.Find(id) is null ? st : Commands.Select(st, id)),
                Add = () => _store.Dispatch(st => st.Graph.Find(id) is null || st.Selection.Contains(id) ? st : Selecting.Toggle(st, id)),
                Remove = () => _store.Dispatch(st => st.Selection.Contains(id) ? Selecting.Toggle(st, id) : st),
                Fold = () => _store.Dispatch(st => st.Graph.Find(id) is null ? st : Commands.Toggle(st, id)),
            };
            _rows[id] = shell;
        }

        if (shell.Parent is Panel holding)
        {
            holding.Children.Remove(shell); // still in the panel of a build this one replaces
        }

        shell.Child = border;
        shell.IsExpanded = node.Blocks.Count > 0 ? expanded : null;
        // Its words, told only once settled (never "still being worked out"), then its selection, told only as it changes.
        shell.Words(RowWords(s, node, index, text, useCount, hidden, within), settled: s.ResultOf(node.Id) is not null);
        // Several selected at once are told as one change of the list's selection, and said once (SaySelection).
        shell.Selected(selected, quietly: _quietly);
        Avalonia.Automation.AutomationProperties.SetPositionInSet(shell, index + 1);
        Avalonia.Automation.AutomationProperties.SetSizeOfSet(shell, count);
        if (selected)
        {
            _selectedRows.Add(shell);
        }

        return (shell, border);
    }

    /// <summary>A node's row asked for its menu (a right-click, or Ctrl+click on a Mac), the row selected first.</summary>
    public Action<NodeId>? MenuAsked { get; set; }

    /// <summary>A node's row as assistive technology holds it, kept from build to build: where its menu opens.</summary>
    public Control? RowOf(NodeId id) => _rows.TryGetValue(id, out var row) && row.Parent is not null ? row : null;

    // Whether a double-click on a node's row (not its name) enters sketch mode: a Sketch's row, or one of its own nodes',
    // where that sketch isn't the one being drawn in already (there, the click selects, as any does).
    private bool Sketches(NodeId id)
    {
        var s = _store.State;
        var sketch = s.Graph.Find(id)?.Node.Operation == Flow.Sketch ? id : Tree.SketchOf(s.Graph, id);
        return sketch is { } k && s.Sketching?.Node != k;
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

        int failed = 0, grave = 0, warned = 0, working = 0, assistant = 0, suppressed = 0;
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
                case { Warnings.Count: > 0 } graveOrNot when graveOrNot.Warnings.Any(w => w.Grave):
                    // A grave warning (a check that met a bug in Kerf) is marked in the error's colour, counted apart: its
                    // node kept its result, so it didn't fail.
                    grave++;
                    break;
                case { Warnings.Count: > 0 }:
                    warned++;
                    break;
            }

            if (s.Graph.Find(id)?.Node.ByAssistant == true)
            {
                assistant++;
            }

            if (s.Graph.Find(id)?.Node.Suppressed == true && HandingOn.CanSuppress(s.Graph, id))
            {
                suppressed++;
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
        Add(Icons.CircleAlert, Tokens.Error, grave, "warned as seriously as an error (a check that met a bug in Kerf; the result kept)", "GraveInside");
        Add(Icons.CircleAlert, Tokens.Warning, warned, "warned", "WarnedInside");
        Add(Icons.LoaderCircle, Tokens.Muted, working, "still being worked out", "WorkingInside");
        Add(Icons.Sparkles, Tokens.Accent, assistant, "added or changed by an assistant", "AssistantInside");
        Add(Icons.ToggleLeft, Tokens.Muted, suppressed, "suppressed", "SuppressedInside");
    }

    private void SetHovered(NodeId? id)
    {
        if (_hovered != id)
        {
            _hovered = id;
            Mark();
        }
    }

    /// <summary>
    /// A node's row in words, for assistive technology: its number, its name, its operation as the row describes it,
    /// what it gave (or its error, or that it is still worked out) where that isn't what the description already says,
    /// whose block it is in, and what the row shows only as a colour or a mark: a parameter, an assistant's, changed by
    /// the last edit, how many use it, and what a folded node hides that needs attention. A maker who can't see the red
    /// mark is told. Whether it is selected or folded is the row's state (<see cref="ListRow"/>), never a word here.
    /// </summary>
    internal static string RowWords(AppState s, Node node, int index, string described, int useCount, IReadOnlyList<NodeId> hidden, string? within = null)
    {
        // A node with no name shows none: its number and operation say which it is, as the row does.
        var words = new List<string> { $"{index + 1}. {(node.Name is { } name ? $"{name}: " : "")}{described}" };
        var value = s.ResultOf(node.Id);
        var off = Suppressing.State(s, node.Id);
        var gave = value switch
        {
            null => "still being worked out",
            // Off: its state in words ("suppressed", "off with plate"), then what it hands on; "off" alone, as the row
            // shows it, would be heard as a state the platform says (a toggle's), and then said again.
            OffValue o => off is null ? NodeText.HandingOn(o, s.Graph.Settings) : $"{off}, {NodeText.HandingOn(o, s.Graph.Settings)}",
            ErrorValue { Code: "swarf.not-run" or "swarf.not-taken" } e => ProblemText.WaitingOn(s, node.Id) is { } cause ? $"not run: waits on {cause}" : e.Message,
            ErrorValue e => $"error: {e.Message}",
            { Warnings.Count: > 0 } warned => $"{(warned.Warnings.Count == 1 ? "a warning" : $"{warned.Warnings.Count} warnings")}: {NodeText.Output(warned, node.Operation, s.Graph.Settings)}",
            _ => NodeText.Output(value, node.Operation, s.Graph.Settings),
        };
        // A Number's description is its value ("Number: 90 mm"): its result again would be said twice.
        if (!described.EndsWith(gave, StringComparison.Ordinal))
        {
            words.Add(gave);
        }

        if (within is not null)
        {
            words.Add(within);
        }

        if (node.IsParameter)
        {
            words.Add("a parameter of the graph");
        }

        if (node.ByAssistant)
        {
            words.Add("added or changed by an assistant");
        }

        // Said with what it gave, unless its result isn't in yet.
        if (off is not null && value is not OffValue)
        {
            words.Add(off);
        }

        if (s.Told is { } told && told.Marked.Contains(node.Id))
        {
            words.Add(told.Missing.Any(c => c.Node == node.Id) ? "the last edit left an input missing here" : "the last edit changed what this uses");
        }

        if (useCount > 1)
        {
            words.Add($"{useCount} nodes use it");
        }

        var failed = hidden.Count(id => s.ResultOf(id) is ErrorValue { Code: not ("swarf.not-run" or "swarf.not-taken") });
        var graveInside = hidden.Count(id => s.ResultOf(id) is not ErrorValue and { Warnings.Count: > 0 } v && v.Warnings.Any(w => w.Grave));
        var warnedInside = hidden.Count(id => s.ResultOf(id) is not ErrorValue and { Warnings.Count: > 0 }) - graveInside;
        if (failed > 0)
        {
            words.Add($"{failed} node{(failed == 1 ? "" : "s")} inside failed");
        }

        if (graveInside > 0)
        {
            words.Add($"{graveInside} node{(graveInside == 1 ? "" : "s")} inside warned as seriously as an error");
        }

        if (warnedInside > 0)
        {
            words.Add($"{warnedInside} node{(warnedInside == 1 ? "" : "s")} inside warned");
        }

        var suppressedInside = hidden.Count(id => s.Graph.Find(id)?.Node.Suppressed == true && HandingOn.CanSuppress(s.Graph, id));
        if (suppressedInside > 0)
        {
            words.Add($"{suppressedInside} node{(suppressedInside == 1 ? "" : "s")} inside suppressed");
        }

        return string.Join(", ", words);
    }

    // What Kerf warned in measuring the volume a solid's row shows, in Swarf's words; none while it isn't measured yet.
    internal static IReadOnlyList<Notice> VolumeWarned(PartValue part) =>
        Core.Operations.Volumes.Shown(part.Part) is { Warnings.Count: > 0 } figure ? KerfWarnings.Said(figure.Warnings, "measure", "volume") : [];

    /// <summary>A tooltip's text that wraps at a readable width, however long the message is.</summary>
    private static TextBlock Tip(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 440 };

    private static Control Output(AppState s, NodeId id, Value? value, string? operation, Settings settings)
    {
        switch (value)
        {
            case null:
                return Ui.Text("…", colour: Tokens.Muted);
            case ErrorValue e:
                // A branch not taken, or a node after a failure, isn't wrong: muted, not red (C8). A node after a failure
                // says by name what it waits on, so one failure reads as one, and the node to fix can be found.
                var quiet = e.Code is "swarf.not-run" or "swarf.not-taken";
                var icon = Icons.Create(Icons.CircleAlert, 14, quiet ? Tokens.Muted : Tokens.Error);
                icon.Margin = new Thickness(0, 0, Tokens.SpaceXs, 0);
                DockPanel.SetDock(icon, Dock.Left);
                var said = ProblemText.WaitingOn(s, id) is { } cause ? $"Not run: waits on {cause}" : e.Message;
                var panel = new DockPanel { Children = { icon, Ui.Text(said, Tokens.TextSmall, quiet ? Tokens.Muted : Tokens.Error) } };
                ToolTip.SetTip(panel, Tip(ProblemText.Of(s, id, e)));
                return panel;
            case { Warnings.Count: > 0 }:
                // Loud, not wrong: the result, marked, with the warnings on hover and in the inspector. A grave warning (a
                // check that met a bug in Kerf) is marked in the error's colour, as the owner ruled (1 December 2026).
                var grave = value.Warnings.Any(w => w.Grave);
                var mark = Icons.Create(Icons.CircleAlert, 14, grave ? Tokens.Error : Tokens.Warning);
                mark.Margin = new Thickness(0, 0, Tokens.SpaceXs, 0);
                DockPanel.SetDock(mark, Dock.Left);
                var warned = new DockPanel
                {
                    Children = { mark, Ui.Text(NodeText.Output(value, operation, settings), Tokens.TextSmall, grave ? Tokens.Error : Tokens.Warning) },
                    Name = grave ? "WarnedGravely" : "Warned",
                };
                ToolTip.SetTip(warned, Tip(string.Join("\n\n", value.Warnings.Select(ProblemText.Of))));
                return warned;
            case PartValue part when VolumeWarned(part) is { Count: > 0 } volumeSaid:
                // The volume shown was measured with a warning of Kerf's (a shell's, kept with its figure): the figure is
                // marked, with Kerf's words on hover, though the node itself warned of nothing (a Move after a shell).
                var marked = Icons.Create(Icons.CircleAlert, 14, Tokens.Warning);
                marked.Margin = new Thickness(0, 0, Tokens.SpaceXs, 0);
                DockPanel.SetDock(marked, Dock.Left);
                var figure = new DockPanel { Children = { marked, Ui.Text(NodeText.Output(value, operation, settings), Tokens.TextSmall, Tokens.Muted) }, Name = "VolumeWarned" };
                ToolTip.SetTip(figure, Tip($"Kerf warned in measuring its volume:\n\n{string.Join("\n\n", volumeSaid.Select(n => n.In(settings.Length).Line))}"));
                return figure;
            default:
                var text = Ui.Text(NodeText.Output(value, operation, settings), Tokens.TextSmall, Tokens.Muted);
                ToolTip.SetTip(text, settings.Show(value));
                return text;
        }
    }
}
