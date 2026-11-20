using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The model's problems in one list (the roadmap's "Legible failure"), under the view, opened from the count on the
/// view's status line: every error and warning, the root cause of each failure first, with what to try and, folded
/// under it, the nodes waiting on it ("3 nodes wait on this"); errors before warnings. Choosing one selects its node,
/// shows its places in the view and frames them. It reads the results as they are, so a fixed problem goes at once, and
/// while the model is still being worked out it says so quietly rather than counting what isn't known yet. "Check the
/// model" (the palette) adds what the assistants' check says beside the problems: the graph's result, and the nodes an
/// assistant marked. Not a dialogue: the model stays in reach while it's open.
/// </summary>
public sealed class ProblemsPanel : UserControl
{
    private readonly AppStore _store;
    private readonly Action _frame;
    private readonly StackPanel _list = new() { Spacing = 2, Name = "ProblemsList" };
    private readonly TextBlock _summary = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
    private readonly SelectableTextBlock _checked = new() { FontSize = Tokens.TextSmall, TextWrapping = TextWrapping.Wrap, IsVisible = false, Name = "ProblemsChecked" };
    private readonly ScrollViewer _scroll;
    private readonly HashSet<NodeId> _open = []; // roots whose waiting nodes are unfolded
    private ProblemList _problems = ProblemList.None;
    private bool _checking;

    /// <param name="store">The store.</param>
    /// <param name="frame">Frames the view on the selected node's places, once they're drawn (ModelView.FrameProblem).</param>
    public ProblemsPanel(AppStore store, Action frame)
    {
        _store = store;
        _frame = frame;
        IsVisible = false;
        Name = "Problems";
        _summary.Name = "ProblemsSummary";
        _checked.Token(TextBlock.ForegroundProperty, Tokens.Muted);

        var title = Ui.Text("Problems", Tokens.TextBody, weight: FontWeight.SemiBold);
        var previous = Ui.IconButton(Icons.ArrowUp, "The previous problem (Shift+F8)", () => Step(-1), "PreviousProblem");
        var next = Ui.IconButton(Icons.ArrowDown, "The next problem (F8)", () => Step(1), "NextProblem");
        var check = Ui.IconButton(Icons.Search, "Check the model: what the assistants' check says, here", () => _ = CheckAsync(), "CheckModel");
        var close = Ui.IconButton(Icons.X, "Close the problems list", () => IsVisible = false, "CloseProblems");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { previous, next, check, close } };
        var header = new DockPanel { Margin = new Thickness(Tokens.SpaceM, 2, Tokens.SpaceXs, 2) };
        DockPanel.SetDock(buttons, Dock.Right);
        header.Children.Add(buttons);
        header.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { title, _summary } });

        _scroll = new ScrollViewer
        {
            Content = new StackPanel { Spacing = Tokens.SpaceXs, Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS), Children = { _checked, _list } },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(_scroll);
        Content = new Border { Child = dock, Height = 210, BorderThickness = new Thickness(0, 1, 0, 0) }
            .Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);

        store.Changed += (before, after) =>
        {
            if (!ReferenceEquals(before.Results, after.Results) || !ReferenceEquals(before.Graph, after.Graph) || before.Evaluating != after.Evaluating ||
                before.Selected != after.Selected)
            {
                Refresh();
            }
        };
        Refresh();
    }

    /// <summary>The problems as last read (for the count on the status line, and tests).</summary>
    public ProblemList Current => _problems;

    /// <summary>Raised when the problems change, so the count on the status line follows.</summary>
    public event Action? Changed;

    /// <summary>Shows or hides the list.</summary>
    public void Toggle() => IsVisible = !IsVisible;

    /// <summary>
    /// The state with a node selected wherever it is: in a function's body, that function opened for editing; in the
    /// graph, the graph shown again. The store reveals it in a collapsed block (Commands.Reveal).
    /// </summary>
    public static AppState Go(AppState s, NodeId id)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return s;
        }

        var function = place.Function?.Id;
        var there = s.Editing == function ? s : Commands.EditFunction(s, function);
        return Commands.Select(there, id);
    }

    /// <summary>Selects a problem's node, and frames its places in the view once they're drawn.</summary>
    public void Choose(Problem problem)
    {
        _store.Dispatch(s => Go(s, problem.Node));
        _frame();
    }

    /// <summary>
    /// The next problem after the selected node's (or the previous, by -1), round to the first: F8 and Shift+F8. With the
    /// selected node among the nodes waiting on a failure, the next is that failure. False when there are none.
    /// </summary>
    public bool Step(int by)
    {
        var items = _problems.Items;
        if (items.Count == 0)
        {
            return false;
        }

        var selected = _store.State.Selected;
        var at = -1;
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Node == selected || (selected is { } id && items[i].Waiting.Contains(id)))
            {
                at = i;
                break;
            }
        }

        // From a node waiting on a failure, "next" is the failure itself: the thing to fix.
        var waiting = at >= 0 && items[at].Node != selected;
        var next = at < 0 ? (by > 0 ? 0 : items.Count - 1) : waiting && by > 0 ? at : ((at + by) % items.Count + items.Count) % items.Count;
        Choose(items[next]);
        return true;
    }

    /// <summary>
    /// What the assistants' check does, in the app: waits until the model is worked out, then lists every problem here,
    /// with what check says besides them (the graph's result; nodes an assistant marked, not yet looked over).
    /// </summary>
    public async Task CheckAsync()
    {
        IsVisible = true;
        _checking = true;
        Refresh();
        try
        {
            await _store.Idle;
        }
        finally
        {
            _checking = false;
        }

        Refresh();
        var p = _problems;
        var lines = new List<string> { $"Checked: {(p.Items.Count == 0 ? "no errors or warnings" : p.Counted)}." };
        var last = Tree.Nodes(_store.State).Count > 0 && _store.State.Graph.Nodes.Count > 0 ? _store.State.Graph.Nodes[^1] : null;
        if (last is not null && p.Result is { } result)
        {
            lines.Add($"The graph's result ({Tree.Label(_store.State.Graph, last.Id)}) is {result}.");
        }
        else if (last is null)
        {
            lines.Add("The graph has no nodes yet.");
        }

        if (p.Marked > 0)
        {
            lines.Add(p.Marked == 1
                ? "1 node is an assistant's, not yet looked over: accept it in the inspector, or with Accept the assistant's changes."
                : $"{p.Marked} nodes are an assistant's, not yet looked over: accept them in the inspector, or with Accept the assistant's changes.");
        }

        _checked.Text = string.Join(' ', lines);
        _checked.IsVisible = true;
    }

    private void Refresh()
    {
        var s = _store.State;
        _problems = Problems.Of(s);
        var p = _problems;
        _summary.Text = _checking ? "checking…"
            : p.Items.Count == 0 && p.Working ? "working it out…"
            : p.Items.Count == 0 ? "none: every node worked"
            : p.Working ? $"{p.Counted} so far; still working out the rest"
            : p.Counted;
        _summary.Token(TextBlock.ForegroundProperty, p.Errors > 0 ? Tokens.Error : p.Warnings > 0 ? Tokens.Warning : Tokens.Muted);
        if (!ReferenceEquals(s.Graph, _checkedGraph))
        {
            _checked.IsVisible = false; // what was checked was another graph
        }

        _checkedGraph = s.Graph;
        _list.Children.Clear();
        if (p.Items.Count == 0)
        {
            var none = Ui.Text(p.Working || _checking ? "Still being worked out: nothing has failed so far." : "No problems: every node worked, with no warnings.",
                               Tokens.TextSmall, Tokens.Muted);
            none.Name = "ProblemsNone";
            none.Margin = new Thickness(Tokens.SpaceXs, Tokens.SpaceXs);
            _list.Children.Add(none);
        }

        for (var i = 0; i < p.Items.Count; i++)
        {
            _list.Children.Add(Entry(s, p.Items[i], i));
        }

        Changed?.Invoke();
    }

    private Graph? _checkedGraph;

    /// <summary>One problem: its mark and node, its message and what to try; under a failure, the nodes waiting on it,
    /// folded until asked for.</summary>
    private Control Entry(AppState s, Problem problem, int index)
    {
        var colour = problem.Kind == ProblemKind.Error ? (problem.Orphan ? Tokens.Muted : Tokens.Error) : Tokens.Warning;
        var icon = Icons.Create(Icons.CircleAlert, 14, colour);
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, Tokens.SpaceS, 0);
        DockPanel.SetDock(icon, Dock.Left);
        var node = Ui.Text(ProblemText.NodeName(s.Graph, problem.Node), Tokens.TextSmall, Tokens.Text, FontWeight.SemiBold);
        var message = new TextBlock { Text = NodeText.Counted(problem.Message, problem.Count), FontSize = Tokens.TextSmall, TextWrapping = TextWrapping.Wrap, Name = $"ProblemMessage.{index}" }
            .Token(TextBlock.ForegroundProperty, colour);
        var body = new StackPanel { Spacing = 1, Children = { node, message } };
        if (problem.Try is { } tryThis)
        {
            var line = new TextBlock { Text = $"Try: {tryThis}", FontSize = Tokens.TextSmall, TextWrapping = TextWrapping.Wrap }.Token(TextBlock.ForegroundProperty, Tokens.Muted);
            body.Children.Add(line);
        }

        if (problem.Where.Count > 0)
        {
            var named = problem.Where.Count(w => w.Source == Core.Values.PlaceSource.Named);
            var given = problem.Where.Count - named;
            var where = string.Join("; ", new[]
            {
                named > 0 ? $"{named} place{(named == 1 ? "" : "s")} Kerf named" : null,
                given > 0 ? $"{given} it was given (Kerf didn't say which)" : null,
            }.OfType<string>());
            body.Children.Add(Ui.Text($"{where}: drawn on the model when chosen", Tokens.TextSmall, Tokens.Muted));
        }

        var selected = s.Selected == problem.Node;
        var row = new Border
        {
            Child = new DockPanel { Children = { icon, body } }, Padding = new Thickness(Tokens.SpaceS, Tokens.SpaceXs), CornerRadius = new CornerRadius(Tokens.RadiusM),
            Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Name = $"Problem.{index}",
        };
        if (selected)
        {
            row.Token(Border.BackgroundProperty, Tokens.Selected);
        }

        row.PointerEntered += (_, _) =>
        {
            if (!selected)
            {
                row.Token(Border.BackgroundProperty, Tokens.Hover);
            }
        };
        row.PointerExited += (_, _) =>
        {
            if (!selected)
            {
                row.Background = Brushes.Transparent;
            }
        };
        row.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
            {
                Choose(problem);
                e.Handled = true;
            }
        };
        ToolTip.SetTip(row, "Select the node, and show its places on the model");

        if (problem.Waiting.Count == 0)
        {
            return row;
        }

        // What waits on it, folded: one failure reads as one problem, not as every node after it.
        var open = _open.Contains(problem.Node);
        var fold = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs,
                Children = { Icons.Create(open ? Icons.ChevronDown : Icons.ChevronRight, 12, Tokens.Muted), Ui.Text(Problems.WaitingText(problem.Waiting.Count), Tokens.TextSmall, Tokens.Muted) },
            },
            Padding = new Thickness(2), Margin = new Thickness(26, 0, 0, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Classes = { "flat" }, Name = $"ProblemWaiting.{index}",
        };
        ToolTip.SetTip(fold, "The nodes not run, or failed only because of it: fixing it runs them again");
        fold.Click += (_, _) =>
        {
            if (!_open.Remove(problem.Node))
            {
                _open.Add(problem.Node);
            }

            Refresh();
        };
        var entry = new StackPanel { Children = { row, fold } };
        if (open)
        {
            foreach (var id in problem.Waiting)
            {
                var waiting = new Button
                {
                    Content = Ui.Text(ProblemText.NodeName(s.Graph, id), Tokens.TextSmall, Tokens.Muted), Padding = new Thickness(4, 1),
                    Margin = new Thickness(44, 0, 0, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Classes = { "flat" },
                    HorizontalAlignment = HorizontalAlignment.Left, Name = $"WaitingNode.{index}.{problem.Waiting.ToList().IndexOf(id)}",
                };
                ToolTip.SetTip(waiting, "Select it");
                waiting.Click += (_, _) => _store.Dispatch(st => Go(st, id));
                entry.Children.Add(waiting);
            }
        }

        return entry;
    }
}
