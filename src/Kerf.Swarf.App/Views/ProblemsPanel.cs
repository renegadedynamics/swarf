using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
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
    private readonly StackPanel _list = new StackPanel { Spacing = 2, Name = "ProblemsList" }.ListOf("The problems"); // its rows' list
    private readonly TextBlock _summary = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
    private readonly SelectableTextBlock _checked = new() { FontSize = Tokens.TextSmall, TextWrapping = TextWrapping.Wrap, IsVisible = false, Name = "ProblemsChecked" };
    private readonly ScrollViewer _scroll;
    private readonly HashSet<NodeId> _open = []; // roots whose waiting nodes are unfolded
    private readonly HashSet<NodeId> _words = []; // problems whose Kerf's words are unfolded
    private Button _previous = null!, _next = null!;
    private KeyNames _keyNames = KeyNames.Swarfs;

    /// <summary>The window's keys as the maker reads them, which the stepping buttons name: set by the view, and named
    /// again whenever they change.</summary>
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

    // The stepping buttons' keys, as they are now: a key the maker took away is named no more.
    private void ShowKeys()
    {
        foreach (var (button, tip, command) in new[] { (_previous, "The previous problem", "problems.previous"), (_next, "The next problem", "problems.next") })
        {
            var keys = _keyNames.Of(command);
            button.Tip(tip, keys);
            if (keys is null)
            {
                button.ClearValue(Avalonia.Automation.AutomationProperties.AcceleratorKeyProperty);
            }
        }
    }

    private readonly List<Control> _keys = []; // what the keyboard moves between, in reading order
    private ProblemList _problems = ProblemList.None;
    private bool _checking;
    private bool _stale = true; // the list's controls are out of date, to be built again when it's next shown
    private IInputElement? _returnTo; // where the focus was before the list was opened by key, for Escape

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
        var previous = _previous = Ui.IconButton(Icons.ArrowUp, "The previous problem", () => Step(-1), "PreviousProblem");
        var next = _next = Ui.IconButton(Icons.ArrowDown, "The next problem", () => Step(1), "NextProblem");
        ShowKeys();
        var check = Ui.IconButton(Icons.Search, "Check the model", () => Ui.Observe(CheckAsync()), "CheckModel", help: "what the assistants' check says, here");
        var close = Ui.IconButton(Icons.X, "Close the problems list", Close, "CloseProblems");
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
            if (!ReferenceEquals(before.Results, after.Results) || !ReferenceEquals(before.Graph, after.Graph) || before.Evaluating != after.Evaluating)
            {
                Refresh();
            }
            else if (before.Selected != after.Selected)
            {
                Rebuild(); // the chosen entry is marked
            }
        };
        _list.AddHandler(KeyDownEvent, OnListKey);
        Refresh();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible && _stale)
        {
            Rebuild(); // built while hidden only when it's shown
        }
    }

    /// <summary>Gives the focus to where it rests when nothing else has it (MainView: the graph), for Escape when the
    /// list was opened with the focus nowhere.</summary>
    public Action? Home { get; set; }

    /// <summary>Report a problem… (MainView.ReportAProblem), offered on each fault's row (C23).</summary>
    public Action? ReportProblem { get; set; }

    /// <summary>The problems as last read (for the count on the status line, and tests).</summary>
    public ProblemList Current => _problems;

    /// <summary>Raised when the problems change, so the count on the status line follows.</summary>
    public event Action? Changed;

    /// <summary>Shows or hides the list. Shown, the keyboard's focus goes to the selected node's entry (or the first), and
    /// Escape takes it back to where it was.</summary>
    public void Toggle()
    {
        if (IsVisible)
        {
            Close();
            return;
        }

        IsVisible = true;
        // After whatever opened it has put the focus back where it goes (the palette, closing, gives it to the graph).
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _returnTo = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            FocusCurrent();
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>Hides the list, the focus going back to where it was if it was in the list.</summary>
    private void Close()
    {
        var hadFocus = IsKeyboardFocusWithin;
        IsVisible = false;
        if (hadFocus)
        {
            ReturnFocus();
        }
    }

    private void ReturnFocus()
    {
        if (_returnTo is Visual visual && TopLevel.GetTopLevel(visual) is not null && _returnTo.Focusable)
        {
            _returnTo.Focus();
        }
        else
        {
            Home?.Invoke(); // nothing had it: where the main view keeps it (the graph)
        }

        _returnTo = null;
    }

    /// <summary>The entry of the selected node (or of the failure it waits on), else the first, given the focus.</summary>
    public void FocusCurrent()
    {
        if (_stale)
        {
            Rebuild();
        }

        var rows = _keys.OfType<Border>().ToList();
        var at = IndexOf(_problems.Items, _store.State.Selected);
        (at >= 0 && at < rows.Count ? rows[at] : rows.FirstOrDefault())?.Focus(NavigationMethod.Directional);
    }

    /// <summary>Where the selected node is in the list: its own entry, or the failure it waits on; -1 if neither.</summary>
    private static int IndexOf(IReadOnlyList<Problem> items, NodeId? selected)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Node == selected || (selected is { } id && items[i].Waiting.Contains(id)))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The list's keys: Up and Down move between its entries and what's unfolded under them, Right unfolds the
    /// nodes waiting on a failure and Left folds them, Escape takes the focus back to where it was.</summary>
    private void OnListKey(object? sender, KeyEventArgs e)
    {
        var at = _keys.FindIndex(k => k.IsKeyboardFocusWithin);
        switch (e.Key)
        {
            case Key.Up or Key.Down when _keys.Count > 0:
                var next = at < 0 ? 0 : Math.Clamp(at + (e.Key == Key.Down ? 1 : -1), 0, _keys.Count - 1);
                _keys[next].Focus(NavigationMethod.Directional);
                _keys[next].BringIntoView();
                e.Handled = true;
                break;
            case Key.Right or Key.Left when at >= 0 && _keys[at].Tag is NodeId root && _problems.Items.Any(p => p.Node == root && p.Waiting.Count > 0):
                var open = e.Key == Key.Right;
                if (open ? _open.Add(root) : _open.Remove(root))
                {
                    Rebuild();
                }

                e.Handled = true;
                break;
            case Key.Escape:
                ReturnFocus();
                e.Handled = true;
                break;
        }
    }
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

    /// <summary>Selects a problem's node, and frames its places in the view once they're drawn; where it speaks of one
    /// instance of a loop's or a function's body (C14), shows that instance.</summary>
    public void Choose(Problem problem)
    {
        _store.Dispatch(s => Open(s, problem));
        _frame();
    }

    /// <summary>The state with a problem's node selected, and the instance it speaks of shown (a pass, a call: C14, the code
    /// review's MUST 1), so the warning there is the one seen, with its marks and its Remember.</summary>
    public static AppState Open(AppState s, Problem problem)
    {
        var there = Go(s, problem.Node);
        return (problem.Way ?? problem.Instances.FirstOrDefault()) is { } way ? Commands.Show(there, way) : there;
    }

    /// <summary>
    /// The next problem after the selected node's (or the previous, by -1), round to the first: F8 and Shift+F8. With the
    /// selected node among the nodes waiting on a failure, the next is that failure. False when there are none.
    /// </summary>
    /// <summary>A problem's row asked for its menu, its problem chosen first.</summary>
    public Action<Control>? MenuAsked { get; set; }

    public bool Step(int by)
    {
        var items = _problems.Items;
        if (items.Count == 0)
        {
            return false;
        }

        var selected = _store.State.Selected;
        var at = IndexOf(items, selected);

        // From a node waiting on a failure, either way goes to the failure itself: the thing to fix.
        var waiting = at >= 0 && items[at].Node != selected;
        var next = at < 0 ? (by > 0 ? 0 : items.Count - 1) : waiting ? at : ((at + by) % items.Count + items.Count) % items.Count;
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
        Rebuild();
        try
        {
            await _store.Idle;
        }
        finally
        {
            _checking = false;
        }

        Refresh();
        Rebuild(); // "still being worked out" said while checking is said no more
        var p = _problems;
        var lines = new List<string> { $"Checked: {(p.Items.Count == 0 ? "no errors or warnings" : p.Counted)}." };
        var last = p.ResultNode is { } model ? _store.State.Graph.Find(model)?.Node : null; // the graph's result (GraphResult)
        if (last is not null && p.Result is { } result)
        {
            lines.Add($"The graph's result ({Tree.Label(_store.State.Graph, last.Id)}) is {result}.");
        }
        else if (last is null)
        {
            lines.Add("The graph has no nodes yet.");
        }

        // The model an export takes with nothing selected, where it isn't the graph's result (the owner's ruling of 6
        // December 2026, C17): which node, said as check says it.
        if (p.Model is { } end && p.Taken is { } taken)
        {
            lines.Add($"The model ({Tree.Label(_store.State.Graph, end)}) is {p.ModelResult ?? "being worked out"}. {taken.Message} ({taken.Code})");
        }

        if (p.Off is { } off)
        {
            lines.Add($"{off}: the model is worked out without {(p.Suppressed.Count == 1 ? "it" : "them")}.");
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

    /// <summary>
    /// Reads the problems again (cheap), and only when they differ from those shown (a result arriving usually changes
    /// none) says so for the count and builds the list again; and that only while it's shown, or as it's next shown.
    /// </summary>
    private void Refresh()
    {
        var s = _store.State;
        var p = Problems.Of(s);
        var changed = !Same(p, _problems);
        _problems = p;
        _summary.Text = _checking ? "checking…"
            : p.Items.Count == 0 && p.Working ? "working it out…"
            : p.Items.Count == 0 ? "none: every node worked"
            : p.Working ? $"{p.Counted} so far; still working out the rest"
            : p.Counted;
        _summary.Token(TextBlock.ForegroundProperty, p.Errors + p.Grave > 0 ? Tokens.Error : p.Warnings > 0 ? Tokens.Warning : Tokens.Muted);
        if (!ReferenceEquals(s.Graph, _checkedGraph))
        {
            _checked.IsVisible = false; // what was checked was another graph
        }

        _checkedGraph = s.Graph;
        if (changed)
        {
            Rebuild();
            Changed?.Invoke();
        }
    }

    /// <summary>Whether two readings of the problems say the same: the same problems, in the same order, as shown.</summary>
    private static bool Same(ProblemList a, ProblemList b) =>
        a.Working == b.Working && a.Result == b.Result && a.Marked == b.Marked && a.Items.Count == b.Items.Count &&
        a.Suppressed.SequenceEqual(b.Suppressed) && a.OffWith.SequenceEqual(b.OffWith) &&
        a.Items.Zip(b.Items).All(p => p.First.Node == p.Second.Node && p.First.Kind == p.Second.Kind && p.First.Code == p.Second.Code &&
                                      p.First.Message == p.Second.Message && p.First.Try == p.Second.Try && p.First.Detail == p.Second.Detail &&
                                      p.First.Count == p.Second.Count && p.First.Orphan == p.Second.Orphan &&
                                      p.First.Where.SequenceEqual(p.Second.Where) && p.First.Waiting.SequenceEqual(p.Second.Waiting));

    /// <summary>The list's controls, built again from the problems as last read: now if it's shown, else when it's next
    /// shown. The focus stays on the entry it was on.</summary>
    private void Rebuild()
    {
        if (!IsVisible)
        {
            _stale = true;
            return;
        }

        _stale = false;
        var s = _store.State;
        var p = _problems;
        var focused = _keys.FirstOrDefault(k => k.IsKeyboardFocusWithin)?.Name;
        _keys.Clear();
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

        if (focused is not null && _keys.FirstOrDefault(k => k.Name == focused) is { } again)
        {
            again.Focus(NavigationMethod.Directional);
        }
    }

    private Graph? _checkedGraph;

    /// <summary>One problem: its mark and node, its message and what to try; under a failure, the nodes waiting on it,
    /// folded until asked for.</summary>
    // Remember, offered on a problem's line where it speaks of an instance: that instance's selectors, or, for a note on a
    // call's or a loop's node, every one under it (after saying what changed).
    private Control? Remembers(AppState s, Problem problem)
    {
        if ((problem.OwnCode ?? problem.Code) is not (BuiltIn.SelectionChanged or BuiltIn.SelectionNotChecked))
        {
            return null;
        }

        var node = problem.From ?? problem.Node;
        if (s.Graph.Find(node) is not { } place)
        {
            return null;
        }

        if (problem.Kind == ProblemKind.Note && problem.Instances.Count > 0 && (Core.Graphs.Ways.IsLoop(place.Node.Operation) || s.Graph.Function(place.Node.Operation) is not null))
        {
            var summary = Commands.RememberingUnder(s, node);
            var all = Ui.Button(summary.Changed.Count == 0 ? $"Remember all {summary.Instances}" : $"Remember all {summary.Instances}, the {summary.Changed.Count} changed too",
                () => _store.Dispatch(st => Commands.RememberUnder(st, node).State));
            all.Name = $"ProblemRememberAll.{node}";
            ToolTip.SetTip(all, summary.Words(s.Graph));
            return new StackPanel { Spacing = 1, Children = { Ui.Text(summary.Words(s.Graph), Tokens.TextSmall, Tokens.Muted), all } };
        }

        if (problem.Way is not { } way)
        {
            return null;
        }

        var places = SelectorPlace.In(place.Node).Select(f => new SelectorPlace(node, f.Path, way)).ToList();
        var one = Ui.Button($"{(places.All(p => p.Path == SelectorPlace.Taken) ? "Remember it as it is" : "Remember this selection")}, {Core.Graphs.Ways.Named(s.Graph, way)}", () => _store.Dispatch(st => Commands.Remember(st, places).State));
        one.Name = $"ProblemRemember.{node}";
        one.HorizontalAlignment = HorizontalAlignment.Left;
        return one;
    }

    private Control Entry(AppState s, Problem problem, int index)
    {
        // A grave warning (a check that met a bug in Kerf) is shown as an error is, though its node kept its result.
        var colour = problem.Kind == ProblemKind.Error ? (problem.Orphan ? Tokens.Muted : Tokens.Error) : problem.Kind == ProblemKind.Note ? Tokens.Muted : problem.Grave ? Tokens.Error : Tokens.Warning;
        var icon = Icons.Create(Icons.CircleAlert, 14, colour);
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, Tokens.SpaceS, 0);
        DockPanel.SetDock(icon, Dock.Left);
        var nodeName = ProblemText.NodeName(s.Graph, problem.Node);
        var node = Ui.Text(nodeName, Tokens.TextSmall, Tokens.Text, FontWeight.SemiBold);
        var message = new TextBlock { Text = NodeText.Counted(problem.Message, problem.Count), FontSize = Tokens.TextSmall, TextWrapping = TextWrapping.Wrap, Name = $"ProblemMessage.{index}" }
            .Token(TextBlock.ForegroundProperty, colour);
        var body = new StackPanel { Spacing = 1, Children = { node, message } };
        // One instance of a loop's or a function's body changed, or not checked yet (C14, the code review's MUST 1): opened
        // there, and remembered there, from this line; a note or a fold of several, remembered all from their call or loop
        // after saying what changed, as the inspector does.
        if (Remembers(s, problem) is { } remember)
        {
            body.Children.Add(remember);
        }

        if (problem.Try is { } tryThis)
        {
            var line = new TextBlock { Text = $"Try: {tryThis}", FontSize = Tokens.TextSmall, TextWrapping = TextWrapping.Wrap }.Token(TextBlock.ForegroundProperty, Tokens.Muted);
            body.Children.Add(line);
        }

        if (!string.IsNullOrWhiteSpace(problem.Detail))
        {
            // Kerf's own words, folded under a "Kerf" label as in the inspector: they can say more than Swarf's message,
            // so they're here to unfold, not only in the inspector.
            var unfolded = _words.Contains(problem.Node);
            // A fold: whether Kerf's words are open is its expand state, never a word in its name.
            var words = new FoldButton
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 2,
                    Children = { Icons.Create(unfolded ? Icons.ChevronDown : Icons.ChevronRight, 12, Tokens.Muted), Ui.Label(NodeText.DetailLabel(problem.DetailCountsGiven)) },
                },
                Padding = new Thickness(0, 1), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Classes = { "flat" }, Name = $"ProblemKerf.{index}",
                IsExpanded = unfolded,
            }.Named($"{NodeText.DetailLabel(problem.DetailCountsGiven)}: its words on {nodeName}");
            ToolTip.SetTip(words, "Kerf's own words (the geometry library's): they can say more, such as the largest size that fits");
            words.Click += (_, _) =>
            {
                if (!_words.Remove(problem.Node))
                {
                    _words.Add(problem.Node);
                }

                Rebuild();
            };
            body.Children.Add(words);
            if (unfolded)
            {
                var detail = new SelectableTextBlock { Text = problem.Detail, FontSize = Tokens.TextSmall, TextWrapping = TextWrapping.Wrap, Name = $"ProblemDetail.{index}" }
                    .Token(TextBlock.ForegroundProperty, Tokens.Muted);
                detail.Margin = new Thickness(Tokens.SpaceM, 0, 0, 0);
                body.Children.Add(detail);
            }
        }

        if (problem.Fault && ReportProblem is { } report)
        {
            // A fault, Swarf's or a bug in Kerf, is reported from its row; a refusal is the model's, so never there (C23).
            var reportButton = Ui.Button("Report a problem…", report);
            reportButton.Name = $"ProblemReport.{index}";
            reportButton.HorizontalAlignment = HorizontalAlignment.Left;
            body.Children.Add(reportButton);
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
        // A row the keyboard can reach: Enter or Space chooses it, as a click does (OnListKey moves between rows).
        // What the row shows, in its words; its colour and icon (error, warning, or not run because of another) in words
        // too; whether its node is the one selected, its selection.
        var row = new ListRow
        {
            Child = new DockPanel { Children = { icon, body } }, Padding = new Thickness(Tokens.SpaceS, Tokens.SpaceXs), CornerRadius = new CornerRadius(Tokens.RadiusM),
            Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Name = $"Problem.{index}", Focusable = true, IsTabStop = true,
            BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent, Tag = problem.Node,
            IsSelected = selected, Choose = () => Choose(problem),
        }.Named(string.Join(", ", new[]
        {
            $"{(problem.Kind == ProblemKind.Error ? problem.Orphan ? "Not run" : "Error" : problem.Kind == ProblemKind.Note ? "Note" : problem.Grave ? NodeText.GraveLabel : "Warning")} at {nodeName}: {NodeText.Counted(problem.Message, problem.Count)}",
            problem.Try is { } said ? $"Try: {said}" : null,
        }.OfType<string>()));
        if (selected)
        {
            row.Token(Border.BackgroundProperty, Tokens.Selected);
        }

        // A problem's row is about its node: the node's keys are its, so a Mac's delete key deletes it; and a row of a
        // list, which moves with the arrows, chooses with Enter or Space and gives the focus back with Esc (OnListKey), so
        // those are its own (Ui.Keeps).
        row.AboutTheNode(KeyUse.Moving | KeyUse.Press | KeyUse.Escape);
        row.GotFocus += (_, _) => row.Token(Border.BorderBrushProperty, Tokens.Accent);
        row.LostFocus += (_, _) => row.BorderBrush = Brushes.Transparent;
        row.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space)
            {
                Choose(problem);
                e.Handled = true;
            }
        };
        _keys.Add(row);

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
        // A right-click (Ctrl+click on a Mac) chooses the problem, as a click does, and asks for its node's menu.
        MenuClicks.Attach(row, () =>
        {
            Choose(problem);
            MenuAsked?.Invoke(row);
        });

        if (problem.Waiting.Count == 0)
        {
            return row;
        }

        // What waits on it, folded: one failure reads as one problem, not as every node after it.
        var open = _open.Contains(problem.Node);
        // A fold, whose being open is its expand state; named so it can't be read as if the node named were what waits.
        var fold = new FoldButton
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs,
                Children = { Icons.Create(open ? Icons.ChevronDown : Icons.ChevronRight, 12, Tokens.Muted), Ui.Text(Problems.WaitingText(problem), Tokens.TextSmall, Tokens.Muted) },
            },
            Padding = new Thickness(2), Margin = new Thickness(26, 0, 0, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Classes = { "flat" }, Name = $"ProblemWaiting.{index}", IsExpanded = open,
        }.Named(problem.Kind == ProblemKind.Error
            ? $"{(problem.Waiting.Count == 1 ? "1 node waits" : $"{problem.Waiting.Count} nodes wait")} on {nodeName}'s failure"
            : $"{(problem.Waiting.Count == 1 ? "1 node made with" : $"{problem.Waiting.Count} nodes made with")} {nodeName} {(problem.Waiting.Count == 1 ? "carries" : "carry")} its warning");
        ToolTip.SetTip(fold, problem.Kind == ProblemKind.Error ? "The nodes not run, or failed only because of it: fixing it runs them again"
            : "The nodes made with it, which carry this warning: what they make may be wrong too");
        fold.Tag = problem.Node;
        fold.Click += (_, _) =>
        {
            if (!_open.Remove(problem.Node))
            {
                _open.Add(problem.Node);
            }

            Rebuild();
        };
        // Every stop of the list is a row of it: the arrows move between them, and Enter, Space and Esc are the list's.
        fold.AboutTheNode(KeyUse.Moving | KeyUse.Press | KeyUse.Escape);
        _keys.Add(fold);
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
                waiting.AboutTheNode(KeyUse.Moving | KeyUse.Press | KeyUse.Escape);
                _keys.Add(waiting);
            }
        }

        return entry;
    }
}
