using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.App;

/// <summary>
/// The window's content (vision.md): a sidebar with the graph at the top and the inspector below it, and the view
/// beside it. The command palette sits at the top of the sidebar. Keyboard shortcuts act unless a text box has the
/// focus. Every change goes through the store's commands (C15).
/// </summary>
public sealed partial class MainView : UserControl
{
    private readonly Palette _palette;

    // The window's clock: the view's, a test's own where it gives one, for telling a held key's repeat from a fresh press.
    private readonly TimeProvider _clock;
    private readonly GraphPanel _graph;
    private readonly Inspector _inspector;

    /// <summary>The graph panel (for tests).</summary>
    public GraphPanel Graph => _graph;
    private readonly TextBlock _title;
    private readonly Border _banner;
    private readonly Border _told;
    private readonly Border _assistants;
    private readonly Border _welcome;
    private readonly Border _recovery;
    private readonly Grid _layout, _panels;
    private readonly Button _undo, _redo;

    public MainView() : this(PostingHere(), null)
    {
    }

    // A store whose results, worked out on the thread pool, are posted to the UI thread the view is made on: that thread's
    // dispatcher, taken now. Looked up as Dispatcher.UIThread from the pool when each result arrives, it is whichever
    // dispatcher is current then, and in the headless tests, between two tests, a pool thread that looks first makes the
    // next test's dispatcher its own, so the next test can't start (24 November 2026).
    private static AppStore PostingHere()
    {
        var ui = Dispatcher.UIThread;
        return new AppStore(a => ui.Post(a));
    }

    // The view's clock is the system's but in tests, where a double-click's timing is the test's to move (ModelView).
    public MainView(AppStore store, IDocumentFiles? files, TimeProvider? time = null)
    {
        Store = store;
        Files = files ?? new StorageFiles(() => TopLevel.GetTopLevel(this));
        Model = new ModelView(store, time);
        _names = new KeyNames(() => _keys, _labels);
        Model.Keys = _names;
        // What Enter would do were the keyboard pointer not out, for its status line's "Esc, then Enter, …" (C15).
        Model.EnterWithoutPointer = EnterWithoutPointer;
        _clock = time ?? TimeProvider.System;
        _palette = new Palette(PaletteItems, () => Preferences);
        Model.OwnerOf = e => _palette.IsOpen && _palette.Owns(e) ? _palette.Opener : null;
        Model.IsMac = () => Platform == KeyPlatform.Mac;
        ShowToolKeys(); // the sketch tools' buttons name Swarf's own keys until the maker's are read
        // The focus back where it was as the palette opened, as a dialog gives it back to its opener (the keyboard pointer's
        // view among them), unless the command chosen moved it on purpose; the graph where the opener has gone.
        _palette.Done += () =>
        {
            if (!_palette.MovedFocus)
            {
                // The opener gone, hidden or disabled meanwhile, or refusing the focus: the graph, as before.
                if (!(_palette.Opener is Visual { IsEffectivelyVisible: true } opener && TopLevel.GetTopLevel(opener) is not null &&
                      opener is InputElement { Focusable: true, IsEffectivelyEnabled: true } input && input.Focus()))
                {
                    _graph!.Focus();
                }
            }
        };
        _palette.Closed += () => _into = null;
        _graph = new GraphPanel(store, into =>
        {
            _palette.Show();
            _into = into;
        }) { Focusable = true };
        // The graph is about the node: the node's keys are its (Ui.Keeps).
        _graph.AboutTheNode();
        _graph.Keys = _names;
        _graph.Pushed = ApplyMoveAsync;
        _graph.AskFirst = (plan, apply) => Ui.Observe(AskThenApplyAsync(plan, apply));
        var inspector = _inspector = new Inspector(store, Model.Measures, Model.SidebarPanels)
        {
            OpenGuide = page => Ui.Observe(OpenGuideAsync(page)), AskFirst = (plan, apply) => Ui.Observe(AskThenApplyAsync(plan, apply)), FrameProblem = Model.FrameProblem,
            HoverPlace = Model.HoverPlace, KeepRow = KeepRow, ForgetRow = ForgetRow, AskHandle = (node, parameter) => Model.AskHandle(node, parameter),
            ChooseFile = id => Ui.Observe(ChooseFileAgainAsync(id)), ReportProblem = ReportAProblem,
            ReadOutside = id => Ui.Observe(ReadOutsideAsync(id)),
            MakeEditable = () => PaletteItems().First(i => i.Title == Editable.Command).Invoke(Say),
            DeleteSelected = () => Ui.Observe(DeleteAsync()), CopySelected = () => Copy(Store.State.SelectedInOrder),
            GroupSelected = () => Ui.Observe(GroupAsync()),
        };
        inspector.Keys = _names;
        inspector.LookMenu = button => {
            var palette = PaletteItems();
            ShowMenu("How the inspector looks", [Named(palette, ExplanationsTitle), Named(palette, CompactTitle)], button);
        };
        // A place hovered in the view shows its mention in the inspector, and the reverse (HoverPlace above).
        Model.PlaceHovered += inspector.HighlightPlace;
        // A fault in showing a measurement is told in the message bar, as any unexpected failure is.
        Model.Measures.Failed += message => ShowMessage(message);
        Model.Problems.ReportProblem = ReportAProblem;
        Model.Choosing.ReportProblem = ReportAProblem;
        Model.Print.ReportProblem = ReportAProblem;
        Model.Fit.ReportProblem = ReportAProblem;
        Model.Problems.Home = () => _graph.Focus();
        // The bar's Delete in sketch mode deletes as the key does, asking where something uses what goes.
        Model.SketchDelete = () => Ui.Observe(SketchDeleteAsync());
        // Menus where a maker points (C15, proposed), every entry a command of the palette's or an action after a pick, and
        // what can't be done now said, wherever it was chosen.
        _palette.Say = Say;
        _graph.MenuAsked = id => ShowMenu(MenuName(), NodeMenuEntries(), _graph.RowOf(id) ?? _graph);
        Model.MenuAsked += ShowViewMenu;
        Model.Problems.MenuAsked = row => ShowMenu("Menu for the problem's node", ProblemMenuEntries(), row);
        Model.BodyMenuAsked += (body, eye) => ShowMenu($"Menu for {body.Name}", BodyMenuEntries(body), eye);
        Model.Said += Say;
        // Two points picked on a reference image: the true distance between them is typed next, in its Distance.
        Model.PointsPicked += _ => inspector.FocusParameter("distance");
        Model.HoleMade = HoleMade;
        inspector.Picks.ClickedAt = Model.ClickedAt;
        inspector.Picks.HoleMade = HoleMade;
        inspector.Picks.Say = Say;
        Chat = Chats?.Invoke(this);
        // A file dropped on the window: a graph opened, or a STEP, STL, SVG or DXF imported (D19).
        TakeDrops();

        _title = Ui.Text("", Tokens.TextTitle, weight: FontWeight.SemiBold);
        _title.Name = "Title";
        _undo = Ui.IconButton(Icons.Undo2, "Undo", () => store.Dispatch(Commands.Undo), "Undo");
        _redo = Ui.IconButton(Icons.Redo2, "Redo", () => store.Dispatch(Commands.Redo), "Redo");
        var newButton = Ui.IconButton(Icons.FilePlus, "New", () => Ui.Observe(NewAsync()));
        var openButton = Ui.IconButton(Icons.FolderOpen, "Open", () => Ui.Observe(OpenAsync()));
        var saveButton = Ui.IconButton(Icons.Save, "Save", () => Ui.Observe(SaveAsync(false)));
        // Each names its command's keys as the key table has them now (KeyNames), named again whenever they change.
        _toolbarKeys = [(newButton, "New", "file.new"), (openButton, "Open", "file.open"), (saveButton, "Save", "file.save"), (_undo, "Undo", "edit.undo"), (_redo, "Redo", "edit.redo")];
        _names.Changed += ShowWindowKeys;
        ShowWindowKeys();
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                newButton, openButton, saveButton,
                _undo, _redo,
            },
        };
        if (Chat is not null)
        {
            buttons.Children.Add(Ui.IconButton(Icons.Sparkles, "Chat with Claude", ToggleChat, "ChatToggle"));
        }

        var top = new DockPanel { Margin = new Thickness(Tokens.SpaceM, Tokens.SpaceS, Tokens.SpaceS, Tokens.SpaceS) };
        DockPanel.SetDock(buttons, Dock.Right);
        top.Children.Add(buttons);
        top.Children.Add(_title);

        _banner = new Border
        {
            IsVisible = false, Padding = new Thickness(Tokens.SpaceM, Tokens.SpaceS), Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS),
            CornerRadius = new CornerRadius(Tokens.RadiusM), BorderThickness = new Thickness(1), Name = "Banner",
        }.Token(Border.BackgroundProperty, Tokens.Background).Token(Border.BorderBrushProperty, Tokens.Border).Banner(); // the node's keys do nothing in it (Ui.Kinds)
        // The focus come into the banner, by any way, for the question shown: its one Tab to the answers is spent (C26).
        _banner.AddHandler(GotFocusEvent, (_, _) => _armed = false, handledEventsToo: true);

        // What the last edit changed besides its own node (D2 of docs/format-4.md): its own place, so it never takes
        // the place of an error or a question, nor they its.
        _told = new Border
        {
            IsVisible = false, Padding = new Thickness(Tokens.SpaceM, Tokens.SpaceS), Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS),
            CornerRadius = new CornerRadius(Tokens.RadiusM), BorderThickness = new Thickness(1), Name = "Told",
        }.Token(Border.BackgroundProperty, Tokens.Background).Token(Border.BorderBrushProperty, Tokens.Accent).Banner();

        _welcome = new Border
        {
            IsVisible = false, Padding = new Thickness(Tokens.SpaceM), Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS),
            CornerRadius = new CornerRadius(Tokens.RadiusM), BorderThickness = new Thickness(1), Name = "Welcome",
        }.Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Accent);

        _recovery = new Border
        {
            IsVisible = false, Padding = new Thickness(Tokens.SpaceM), Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS),
            CornerRadius = new CornerRadius(Tokens.RadiusM), BorderThickness = new Thickness(1), Name = "Recovery",
        }.Token(Border.BackgroundProperty, Tokens.Background).Token(Border.BorderBrushProperty, Tokens.Warning).Banner();

        _assistants = new Border
        {
            IsVisible = false, Padding = new Thickness(Tokens.SpaceM, Tokens.SpaceS), Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS),
            CornerRadius = new CornerRadius(Tokens.RadiusM), BorderThickness = new Thickness(1), Name = "Assistants",
        }.Token(Border.BackgroundProperty, Tokens.Background).Token(Border.BorderBrushProperty, Tokens.Accent).Banner();

        // The graph and the inspector share the sidebar's height, with a splitter between; the palette's results
        // drop down over the graph.
        var panels = _panels = new Grid { RowDefinitions = new RowDefinitions("3*,Auto,2*") };
        panels.Children.Add(_graph);
        var split = new GridSplitter { Height = 5, ResizeDirection = GridResizeDirection.Rows, Background = Brushes.Transparent }
            .Named("The divider between the graph and the inspector");
        split.DragCompleted += (_, _) => RememberPanels();
        GivesBackTheFocus(split);
        Grid.SetRow(split, 1);
        panels.Children.Add(new Border { Height = 1, VerticalAlignment = VerticalAlignment.Center }.Token(Border.BackgroundProperty, Tokens.Border).Also(b => Grid.SetRow(b, 1)));
        panels.Children.Add(split);
        Grid.SetRow(inspector, 2);
        panels.Children.Add(inspector);
        var results = _palette.Results;
        results.VerticalAlignment = VerticalAlignment.Top;
        results.Margin = new Thickness(Tokens.SpaceS, 0);
        Grid.SetRowSpan(results, 3);
        panels.Children.Add(results);

        var sidebar = new DockPanel();
        var paletteBox = new Border { Child = _palette, Padding = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS) };
        foreach (var c in new Control[] { top, paletteBox, _recovery, _welcome, KeysBorder(), _banner, _told, _assistants })
        {
            DockPanel.SetDock(c, Dock.Top);
            sidebar.Children.Add(c);
        }

        sidebar.Children.Add(panels);
        // The panes, named, so a screen reader's list of landmarks moves from one to the next (C26).
        inspector.Pane("The inspector", AutomationLandmarkType.Region);
        Model.Pane("The view's pane", AutomationLandmarkType.Main);
        var sidebarBorder = new Border { Child = sidebar, BorderThickness = new Thickness(0, 0, 1, 0), Name = "Sidebar" }.Pane("The sidebar", AutomationLandmarkType.Navigation)
            .Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);

        var layout = _layout = new Grid { ColumnDefinitions = new ColumnDefinitions("480,Auto,*,Auto") };
        layout.Children.Add(sidebarBorder);
        var sideSplit = new GridSplitter { Width = 4, ResizeDirection = GridResizeDirection.Columns, Background = Brushes.Transparent }
            .Named("The divider between the sidebar and the view");
        sideSplit.DragCompleted += (_, _) => RememberPanels();
        GivesBackTheFocus(sideSplit);
        Grid.SetColumn(sideSplit, 1);
        layout.Children.Add(sideSplit);
        Grid.SetColumn(Model, 2);
        layout.Children.Add(Model);
        if (Chat is not null)
        {
            Grid.SetColumn(Chat, 3);
            layout.Children.Add(Chat);
        }

        // The one place what a maker must hear is said from (C26): of no size, so the layout is as it was.
        layout.Children.Add(Announcer);
        _ = new Announcements(Announcer, store, Model);
        // A pick's action that makes or edits, from the panel, the toolbar or the menu, is what Repeat starts again (D7).
        PickActions.WhenRun(store, Made);
        Model.Made += Made;
        Content = layout;
        this.Token(BackgroundProperty, Tokens.Background);

        store.Changed += (before, after) =>
        {
            ShowState();
            ShowTaken(before, after);
            ShowLost(before, after);
            // A question about the document kept true: worked out again whenever the graph, the document or its being saved
            // changes under it.
            if (!ReferenceEquals(before.Graph, after.Graph) || !ReferenceEquals(before.Document, after.Document) || before.Dirty != after.Dirty)
            {
                KeepQuestionsTrue(after);
            }

            // The shape a choice was picking on changed under it as it was worked out: choosing ended, and that is said.
            if (Choose.Moved(before, after) is { } moved)
            {
                ShowMessage(moved, error: false, warning: true, waits: true);
            }

            // A fold hid selected nodes, and selected the node holding them in their place (C15): said once, plainly, as
            // Delete would now take the whole of it (and asks first).
            if (after.Selection.Hid > 0 && before.Selection != after.Selection && after.SelectedNode is { } holder)
            {
                var had = after.Selection.Hid == 1 ? "the node you had selected" : $"the {after.Selection.Hid} you had selected";
                ShowMessage($"The selection is now {holder.Name ?? Tree.Label(after.Graph, holder.Id)}, which holds {had}: Delete would delete all of it, and asks first. " +
                            "Open it again to select them.", error: false, warning: true);
            }
        };
        // An edit that would leave a graph Swarf can't save is refused, and said: loud, as any fault.
        store.Refused += said => ShowMessage(said);
        // What the store did without being asked that the maker should look at (sketches given the snapshot they owed,
        // D11): said as a choice ended under the maker is, a warning that waits to be read, once, never on the node.
        store.Noticed += said => ShowMessage(said, error: false, warning: true, waits: true);
        // A fault in Swarf's own code, caught at the store's boundary: said, and written to the log (C23).
        store.Faulted += fault => SayFault(fault);
        ShowState();
    }

    public AppStore Store { get; }

    private IReadOnlySet<NodeId>? _folded;

    // Keeps which nodes are expanded in the preferences whenever it changes (Folding), so a graph opens as it was left.
    private void RememberFolding(AppState s)
    {
        if (ReferenceEquals(s.Expanded, _folded))
        {
            return;
        }

        var first = _folded is null;
        _folded = s.Expanded;
        if (!first && Preferences is { } preferences)
        {
            preferences.Set(Folding.Key, Folding.Remember(preferences.Get(Folding.Key), s.Graph, s.Expanded));
        }
    }

    /// <summary>
    /// Makes the chat panel, for a head that has one: <see cref="ChatPanels.Enable"/> sets it (the desktop, and the
    /// tests). Without it there's no panel, button or palette item, and nothing in the app reaches the Anthropic SDK, so
    /// the browser build's trimming drops it (the web app's plan: the chat comes to the browser after the first beta).
    /// </summary>
    public static Func<MainView, ChatPanel>? Chats { get; set; }

    /// <summary>Claude, beside the view, with the maker's own key (C21); null where the head has no chat.</summary>
    public ChatPanel? Chat { get; }

    /// <summary>Where the maker's API key is kept: the desktop head sets the system's credential store; null keeps it in
    /// memory.</summary>
    public global::Kerf.Swarf.Chat.IKeyStore? KeyStore { get; set; }

    /// <summary>Makes the API client for a key; tests point it at a stand-in server. Null: the real API.</summary>
    public Func<string, Anthropic.AnthropicClient>? ChatClient { get; set; }

    /// <summary>The key from the environment, used when no key is stored; tests give none. Null: ANTHROPIC_API_KEY.</summary>
    public Func<string?>? EnvironmentKey { get; set; }

    /// <summary>The showcase: a new graph, the chat panel open, and a recorded conversation played on it.</summary>
    public async Task ShowcaseAsync(TimeSpan? pause = null)
    {
        if (!await ConfirmDiscardAsync("watch the showcase"))
        {
            return;
        }

        if (Chat is null)
        {
            return;
        }

        Files.Forget();
        Store.Dispatch(s => Commands.New(s.Library));
        Chat.IsVisible = true;
        await Chat.PlayShowcase(pause ?? TimeSpan.FromMilliseconds(900));
        Model.FitAll();
    }

    /// <summary>Shows or hides the chat panel.</summary>
    public void ToggleChat()
    {
        if (Chat is not null)
        {
            Chat.IsVisible = !Chat.IsVisible;
        }
    }
    /// <summary>What the window says to assistive technology without the focus moving (C26).</summary>
    public Announcer Announcer { get; } = new() { Name = "Announcer" };

    public IDocumentFiles Files { get; }
    public ModelView Model { get; }

    private void ShowState()
    {
        var s = Store.State;
        RememberFolding(s);
        ShowTold(s);
        _title.Text = (s.Dirty ? "• " : "") + (s.FileName ?? "Untitled");
        _undo.IsEnabled = s.CanUndo;
        _redo.IsEnabled = s.CanRedo;
        // A button that can't be pressed says why (C26).
        Avalonia.Automation.AutomationProperties.SetHelpText(_undo, s.CanUndo ? null : "Nothing to undo");
        Avalonia.Automation.AutomationProperties.SetHelpText(_redo, s.CanRedo ? null : "Nothing to redo");
        if (TopLevel.GetTopLevel(this) is Window window)
        {
            window.Title = s.Title;
        }
    }

    private TopLevel? _top;

    // The window losing the focus with a key held (Alt+Tab) never sees its release: no key counts as held after.
    /// <summary>A divider dragged gives the keyboard's focus back to where it was before the press took it, so the keys
    /// after a resize go where they went before it (a divider keeps only the arrows, Ui.Kinds).</summary>
    private static void GivesBackTheFocus(GridSplitter split)
    {
        IInputElement? before = null;
        split.AddHandler(PointerPressedEvent, (_, _) => before = TopLevel.GetTopLevel(split)?.FocusManager?.GetFocusedElement(),
            Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        split.DragCompleted += (_, _) =>
        {
            var back = before;
            before = null;
            if (!ReferenceEquals(back, split) && back is Visual { } visual && TopLevel.GetTopLevel(visual) is not null && back.Focusable)
            {
                back.Focus();
            }
            else if (back is null)
            {
                TopLevel.GetTopLevel(split)?.FocusManager?.Focus(null); // the focus was nowhere: put it back there
            }
        };
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        Model.LetGoOfKeys();
        Model.Session.CancelPointer(); // a drag whose release went to another window isn't left held
    }

    // Coming back to this window, the keys and the mouse as another Swarf window kept them meanwhile are taken up (C15). A
    // browser's tab has no such event, so there they are taken up as the keys page opens and as a change of keys is kept.
    private void OnActivated(object? sender, EventArgs e) => Ui.Run(TakeUpKeys);

    private void OnKeyUp(object? sender, KeyEventArgs e) => Ui.Run(() =>
    {
        _held.Remove(e.Key);
        Model.KeyHeld(e, down: false);
        DragKeys(e, down: false);
    });

    // Shift or Ctrl (Cmd) pressed or let go while dragging a node changes how it moves, shown at once. The key itself is
    // counted as held or not from the event, not from the modifiers it reports, which some platforms give as they were
    // before the key.
    private void DragKeys(KeyEventArgs e, bool down)
    {
        var key = e.Key switch
        {
            Key.LeftShift or Key.RightShift => KeyModifiers.Shift,
            Key.LeftCtrl or Key.RightCtrl => KeyModifiers.Control,
            Key.LWin or Key.RWin => KeyModifiers.Meta,
            _ => KeyModifiers.None,
        };
        if (_graph.Dragging && key != KeyModifiers.None)
        {
            _graph.Hold(down ? e.KeyModifiers | key : e.KeyModifiers & ~key);
        }
    }

    // Shortcuts are handled at the window, so they work whatever has the focus, or when nothing has.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _top?.AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _top?.AddHandler(KeyUpEvent, OnKeyUp, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        if (_top is WindowBase window)
        {
            window.Deactivated += OnDeactivated;
            window.Activated += OnActivated;
        }

        ShowState();
        _graph.Focus();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _top?.RemoveHandler(KeyDownEvent, OnKey);
        _top?.RemoveHandler(KeyUpEvent, OnKeyUp);
        if (_top is WindowBase window)
        {
            window.Deactivated -= OnDeactivated;
            window.Activated -= OnActivated;
        }

        _top = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Where the user guide is, as an address ending in a slash: the desktop head points it at the copy it carries,
    /// served on this machine; otherwise the published guide.
    /// </summary>
    public Func<Task<Uri>> GuideAddress { get; set; } = () => Task.FromResult(new Uri(Guide.Site));

    /// <summary>Opens a page of the user guide in the browser, by its path under the guide
    /// (<see cref="Guide.Start"/> for where it starts).</summary>
    public async Task OpenGuideAsync(string page)
    {
        Uri? address = null;
        try
        {
            address = new Uri(await GuideAddress(), page);
            if (TopLevel.GetTopLevel(this)?.Launcher is not { } launcher || !await launcher.LaunchUriAsync(address))
            {
                ShowMessage($"The guide couldn't be opened in a browser; it's at {address}", error: false, warning: true);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or System.Net.HttpListenerException)
        {
            ShowMessage($"The guide couldn't be opened: {e.Message} It's also at {new Uri(new Uri(Guide.Site), page)}", error: false, warning: true);
        }
    }

    /// <summary>F1: the selected node's operation in the guide, or where the guide starts.</summary>
    private Task HelpAsync() =>
        OpenGuideAsync(Store.State.SelectedNode is { } node && Store.Registry.Find(node.Operation) is { } op ? Guide.OperationPage(op) : Guide.Start);

    /// <summary>The maker's preferences, set by the head; without them (the tests) there's no welcome.</summary>
    public IPreferences? Preferences { get; private set; }

    private const string WelcomeSeen = "welcome-seen";

    /// <summary>
    /// The maker's own rows, from the preferences, added to Swarf's for every document (D18): what a size chosen copies
    /// in, read as the command line and the tools read them (<see cref="MakersRows"/>). Rows that can't be read are said,
    /// and Swarf's alone are used: never some of them quietly.
    /// </summary>
    private void RestoreRows()
    {
        var (library, problem) = MakersRows.Read(Preferences);
        Store.Dispatch(s => s with { Library = library });
        if (problem is not null)
        {
            ShowMessage(problem, error: false, warning: true);
        }
    }

    /// <summary>Keeps a row of the document's as one of the maker's own (the inspector's "Keep as my own row"): in the
    /// preferences, and offered from now on. The document is unchanged.</summary>
    private void KeepRow(Core.Graphs.TableKind kind, Core.Graphs.TableRow row)
    {
        if (Preferences is not { } preferences)
        {
            return;
        }

        var library = MakersRows.Keep(preferences, Store.State.Library, kind, row);
        Store.Dispatch(s => s with { Library = library });
        ShowMessage($"{row.Key} is kept as your own row: a new hole of that size in another document takes it in place of Swarf's.", error: false);
    }

    /// <summary>Forgets one of the maker's own rows (the inspector's "Forget my own row"): later documents are offered
    /// Swarf's again. Documents that hold the row already keep it, this one too.</summary>
    private void ForgetRow(Core.Graphs.TableKind kind, string key)
    {
        if (Preferences is not { } preferences)
        {
            return;
        }

        var library = MakersRows.Forget(preferences, Store.State.Library, kind, key);
        Store.Dispatch(s => s with { Library = library });
        ShowMessage($"Your own {key} is forgotten: a new hole of that size in another document takes " +
                    $"{(library.Row(kind, key) is null ? "no row, until you add one" : "Swarf's")}. Documents that hold your {key} already, this one too, keep it.", error: false);
    }

    /// <summary>Keeps preferences, puts back the theme and the panels' sizes as the maker left them, and shows the
    /// welcome if this is the first run.</summary>
    public void UsePreferences(IPreferences preferences)
    {
        // Every edit this window makes goes through its own preferences, which save its keys that couldn't be saved with
        // it, and say whether all is saved (C15).
        var ui = Dispatcher; // taken here, on the UI thread: an edit from another thread mustn't look it up there (C4)
        Preferences = preferences = new WindowPreferences(preferences, this, action => ui.Invoke(action));
        // Only where files have paths to open again by: the browser's have none (RecentFiles).
        Recent = OperatingSystem.IsBrowser() ? null : new RecentFiles(preferences);
        RestoreTheme();
        RestorePanels();
        RestoreLook();
        RestoreRows();
        Model.UsePreferences(preferences);
        RestoreKeys();
        if (preferences.Get(WelcomeSeen) != "yes")
        {
            ShowWelcome();
        }
    }

    /// <summary>
    /// The welcome (docs/user-guide.md, decided: on first run, and from the palette after): what Swarf is, and four
    /// ways to begin. In the sidebar, not over the view: in the browser the view's canvas covers anything drawn on it.
    /// </summary>
    public void ShowWelcome()
    {
        var heading = Ui.Text("Welcome to Swarf", Tokens.TextTitle, weight: FontWeight.SemiBold);
        heading.VerticalAlignment = VerticalAlignment.Center;
        var about = Ui.Text("A model is a graph of nodes, each a step with its result. Change a size and everything after it follows.",
            Tokens.TextSmall, Tokens.Muted);
        about.TextWrapping = TextWrapping.Wrap;
        Button Choice(string text, string icon, string name, Action run)
        {
            var b = new Button
            {
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { Icons.Create(icon, 14), Ui.Text(text) } },
                HorizontalAlignment = HorizontalAlignment.Stretch, Name = name,
            };
            b.Click += (_, _) => run();
            return b;
        }

        var close = Ui.IconButton(Icons.X, "Close the welcome", CloseWelcome, "WelcomeClose");
        DockPanel.SetDock(close, Dock.Right);
        var head = new DockPanel { Children = { close, heading } };
        var welcome = new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children =
            {
                head, about,
                Choice("Open an example: a bracket", Icons.FolderOpen, "WelcomeExample", () =>
                {
                    CloseWelcome();
                    Ui.Observe(OpenExampleAsync());
                }),
                Choice("Start the first tutorial", Icons.BookOpen, "WelcomeTutorial", () => Ui.Observe(OpenGuideAsync("tutorials/a-bracket/"))),
                Choice("Read the guide", Icons.BookOpen, "WelcomeGuide", () => Ui.Observe(OpenGuideAsync(Guide.Start))),
                Choice("Design with Claude", Icons.Sparkles, "WelcomeClaude", () => Ui.Observe(OpenGuideAsync("claude/the-chat-panel/"))),
            },
        };
        if (RecentSection() is { } recent)
        {
            welcome.Children.Add(recent);
        }

        _welcome.Child = welcome;
        _welcome.IsVisible = true;
    }

    /// <summary>About Swarf (release-0.1.0.md, B1): the version and Kerf's, with the guide and a way to report a problem;
    /// in the banner, so it can be copied into a report. And the source it was built from, Kerf's at its tag, and the
    /// licences (C2): the browser build has Kerf.Kernel compiled in, so a changed Kerf goes in by rebuilding Swarf.</summary>
    public void ShowAbout() => ShowAbout(About.Current);

    /// <summary>About for a given build's facts (tests show a build with a commit and one without).</summary>
    public void ShowAbout(AboutInfo about)
    {
        var text = new SelectableTextBlock { Text = about.Text, TextWrapping = TextWrapping.Wrap, Name = "AboutText" };
        var kernel = new SelectableTextBlock
        {
            Text = string.Join(' ', new[] { about.KernelText, about.NoCommitText, about.ChangedKerfText }.OfType<string>()),
            TextWrapping = TextWrapping.Wrap, Name = "AboutLicence",
        };
        var guide = Ui.Button("The guide", () => Ui.Observe(OpenGuideAsync(Guide.Start)));
        var report = Ui.Button(ReportTitle, ReportAProblem);
        report.Name = "AboutReport";
        Button Link(string label, Uri address, string name)
        {
            var button = Ui.Button(label, () => Ui.Observe(OpenAddressAsync(address.AbsoluteUri)));
            button.Name = name;
            ToolTip.SetTip(button, address.AbsoluteUri);
            return button;
        }

        var links = new WrapPanel { Name = "AboutLinks" };
        if (about.Source is { } source)
        {
            links.Children.Add(Link($"Swarf's source ({about.Version})", source, "AboutSource"));
        }

        if (about.KerfSource is { } kerfSource)
        {
            links.Children.Add(Link($"Kerf {about.KerfVersion}'s source", kerfSource, "AboutKerfSource"));
        }

        links.Children.Add(Link("Rebuilding with a changed Kerf", about.Rebuilding, "AboutRebuilding"));
        foreach (var (name, address) in about.Licences)
        {
            links.Children.Add(Link(name, address, "AboutLicence" + name.Replace(" ", "", StringComparison.Ordinal).Replace("'", "", StringComparison.Ordinal)));
        }

        foreach (var child in links.Children.OfType<Control>())
        {
            child.Margin = new Thickness(0, 0, Tokens.SpaceS, Tokens.SpaceS);
        }

        BannerMessage? shown = null;
        var close = Ui.IconButton(Icons.X, "Close about Swarf", () => Dealt(shown));
        DockPanel.SetDock(close, Dock.Right);
        // A passing notice: asked for, and asked for again whenever the maker likes.
        shown = Say(new BannerMessage(text.Text ?? "About Swarf", new DockPanel
        {
            Children =
            {
                close,
                new StackPanel
                {
                    Spacing = Tokens.SpaceS,
                    Children = { text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { guide, report } }, kernel, links },
                },
            },
        }, Waits: false));
    }

    private async Task OpenAddressAsync(string address)
    {
        if (TopLevel.GetTopLevel(this)?.Launcher is not { } launcher || !await launcher.LaunchUriAsync(new Uri(address)))
        {
            ShowMessage($"It couldn't be opened in a browser; it's at {address}", error: false, warning: true);
        }
    }

    private void CloseWelcome()
    {
        _welcome.IsVisible = false;
        Preferences?.Set(WelcomeSeen, "yes");
    }
}
