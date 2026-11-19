using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App;

/// <summary>
/// The window's content (vision.md): a sidebar with the graph at the top and the inspector below it, and the view
/// beside it. The command palette sits at the top of the sidebar. Keyboard shortcuts act unless a text box has the
/// focus. Every change goes through the store's commands (C15).
/// </summary>
public sealed class MainView : UserControl
{
    private readonly Palette _palette;
    private readonly GraphPanel _graph;

    /// <summary>The graph panel (for tests).</summary>
    public GraphPanel Graph => _graph;
    private readonly TextBlock _title;
    private readonly Border _banner;
    private readonly Border _assistants;
    private readonly Border _welcome;
    private readonly Button _undo, _redo;

    public MainView() : this(new AppStore(a => Dispatcher.UIThread.Post(a)), null)
    {
    }

    public MainView(AppStore store, IDocumentFiles? files)
    {
        Store = store;
        Files = files ?? new StorageFiles(() => TopLevel.GetTopLevel(this));
        Model = new ModelView(store);
        _palette = new Palette(PaletteItems);
        _palette.Done += () => _graph!.Focus();
        _palette.Closed += () => _into = null;
        _graph = new GraphPanel(store, into =>
        {
            _palette.Show();
            _into = into;
        }) { Focusable = true };
        _graph.Pushed = ApplyMoveAsync;
        var inspector = new Inspector(store) { OpenGuide = page => _ = OpenGuideAsync(page) };
        Chat = Chats?.Invoke(this);

        _title = Ui.Text("", Tokens.TextTitle, weight: FontWeight.SemiBold);
        _title.Name = "Title";
        _undo = Ui.IconButton(Icons.Undo2, $"Undo ({Ui.Keys("Ctrl+Z")})", () => store.Dispatch(Commands.Undo), "Undo");
        _redo = Ui.IconButton(Icons.Redo2, $"Redo ({Ui.Keys("Ctrl+Y", mac: "Cmd+Shift+Z")})", () => store.Dispatch(Commands.Redo), "Redo");
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                Ui.IconButton(Icons.FilePlus, $"New ({Ui.Keys("Ctrl+N")})", () => _ = NewAsync()),
                Ui.IconButton(Icons.FolderOpen, $"Open ({Ui.Keys("Ctrl+O")})", () => _ = OpenAsync()),
                Ui.IconButton(Icons.Save, $"Save ({Ui.Keys("Ctrl+S")})", () => _ = SaveAsync(false)),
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
        }.Token(Border.BackgroundProperty, Tokens.Background).Token(Border.BorderBrushProperty, Tokens.Border);

        _welcome = new Border
        {
            IsVisible = false, Padding = new Thickness(Tokens.SpaceM), Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS),
            CornerRadius = new CornerRadius(Tokens.RadiusM), BorderThickness = new Thickness(1), Name = "Welcome",
        }.Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Accent);

        _assistants = new Border
        {
            IsVisible = false, Padding = new Thickness(Tokens.SpaceM, Tokens.SpaceS), Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS),
            CornerRadius = new CornerRadius(Tokens.RadiusM), BorderThickness = new Thickness(1), Name = "Assistants",
        }.Token(Border.BackgroundProperty, Tokens.Background).Token(Border.BorderBrushProperty, Tokens.Accent);

        // The graph and the inspector share the sidebar's height, with a splitter between; the palette's results
        // drop down over the graph.
        var panels = new Grid { RowDefinitions = new RowDefinitions("3*,Auto,2*") };
        panels.Children.Add(_graph);
        var split = new GridSplitter { Height = 5, ResizeDirection = GridResizeDirection.Rows, Background = Brushes.Transparent };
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
        foreach (var c in new Control[] { top, paletteBox, _welcome, _banner, _assistants })
        {
            DockPanel.SetDock(c, Dock.Top);
            sidebar.Children.Add(c);
        }

        sidebar.Children.Add(panels);
        var sidebarBorder = new Border { Child = sidebar, BorderThickness = new Thickness(0, 0, 1, 0), Name = "Sidebar" }
            .Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);

        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("480,Auto,*,Auto") };
        layout.Children.Add(sidebarBorder);
        var sideSplit = new GridSplitter { Width = 4, ResizeDirection = GridResizeDirection.Columns, Background = Brushes.Transparent };
        Grid.SetColumn(sideSplit, 1);
        layout.Children.Add(sideSplit);
        Grid.SetColumn(Model, 2);
        layout.Children.Add(Model);
        if (Chat is not null)
        {
            Grid.SetColumn(Chat, 3);
            layout.Children.Add(Chat);
        }

        Content = layout;
        this.Token(BackgroundProperty, Tokens.Background);

        store.Changed += (_, _) => ShowState();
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
        Store.Dispatch(_ => Commands.New());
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
    public IDocumentFiles Files { get; }
    public ModelView Model { get; }

    private void ShowState()
    {
        var s = Store.State;
        RememberFolding(s);
        _title.Text = (s.Dirty ? "• " : "") + (s.FileName ?? "Untitled");
        _undo.IsEnabled = s.CanUndo;
        _redo.IsEnabled = s.CanRedo;
        if (TopLevel.GetTopLevel(this) is Window window)
        {
            window.Title = s.Title;
        }
    }

    private TopLevel? _top;

    // Shift pressed or let go while dragging a node changes how it moves, shown at once.
    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (_graph.Dragging && e.Key is Key.LeftShift or Key.RightShift)
        {
            _graph.Alone(false);
        }
    }

    // Shortcuts are handled at the window, so they work whatever has the focus, or when nothing has.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _top?.AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _top?.AddHandler(KeyUpEvent, OnKeyUp, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ShowState();
        _graph.Focus();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _top?.RemoveHandler(KeyDownEvent, OnKey);
        _top?.RemoveHandler(KeyUpEvent, OnKeyUp);
        _top = null;
        base.OnDetachedFromVisualTree(e);
    }

    // ----- The palette's contents: every operation, then the commands

    // The block the palette adds to, when opened from a block's add button; else after the selected node.
    private (Core.Graphs.NodeId Owner, string Block)? _into;

    private void Starter(string kind)
    {
        var into = _into;
        void Make(int sides) => Store.Dispatch(s => Commands.AddStarter(s, Store.Registry, kind, sides, into));
        if (kind != "Polygon")
        {
            Make(6);
            return;
        }

        int[] counts = [6, 3, 4, 5, 7, 8, 9, 10, 12];
        _palette.Choose([.. counts.Select(n => new PaletteItem($"{n} sides{(n switch { 3 => ", a triangle", 4 => ", a square", 6 => ", a hexagon", 8 => ", an octagon", _ => "" })}",
            "Polygon", Icons.PenLine, () => Make(n)))], "How many sides? 6 unless you choose…");
    }

    private void Add(string operation)
    {
        var into = _into;
        Store.Dispatch(s => into is { } b ? Commands.AddInto(s, Store.Registry, operation, b.Owner, b.Block) : Commands.AddNode(s, Store.Registry, operation));
    }

    /// <summary>
    /// Where the user guide is, as an address ending in a slash: the desktop head points it at the copy it carries,
    /// served on this machine; otherwise the published guide.
    /// </summary>
    public Func<Task<Uri>> GuideAddress { get; set; } = () => Task.FromResult(new Uri(Guide.Site));

    /// <summary>Opens a page of the user guide in the browser, by its path under the guide ("" for its front page).</summary>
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

    /// <summary>F1: the selected node's operation in the guide, or the guide's front page.</summary>
    private Task HelpAsync() =>
        OpenGuideAsync(Store.State.SelectedNode is { } node && Store.Registry.Find(node.Operation) is { } op ? Guide.OperationPage(op) : "");

    /// <summary>The maker's preferences, set by the head; without them (the tests) there's no welcome.</summary>
    public IPreferences? Preferences { get; private set; }

    private const string WelcomeSeen = "welcome-seen";

    /// <summary>Keeps preferences, and shows the welcome if this is the first run.</summary>
    public void UsePreferences(IPreferences preferences)
    {
        Preferences = preferences;
        Model.UsePreferences(preferences);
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
        _welcome.Child = new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children =
            {
                head, about,
                Choice("Open an example: a bracket", Icons.FolderOpen, "WelcomeExample", () =>
                {
                    CloseWelcome();
                    _ = OpenExampleAsync();
                }),
                Choice("Start the first tutorial", Icons.BookOpen, "WelcomeTutorial", () => _ = OpenGuideAsync("tutorials/a-bracket/")),
                Choice("Read the guide", Icons.BookOpen, "WelcomeGuide", () => _ = OpenGuideAsync("")),
                Choice("Design with Claude", Icons.Sparkles, "WelcomeClaude", () => _ = OpenGuideAsync("claude/the-chat-panel/")),
            },
        };
        _welcome.IsVisible = true;
    }

    /// <summary>About Swarf (release-0.1.0.md, B1): the version and Kerf's, with the guide and a way to report a problem;
    /// in the banner, so it can be copied into a report.</summary>
    public void ShowAbout()
    {
        var text = new SelectableTextBlock { Text = About.Text, TextWrapping = TextWrapping.Wrap, Name = "AboutText" };
        var guide = Ui.Button("The guide", () => _ = OpenGuideAsync(""));
        var report = Ui.Button("Report a problem", () => _ = OpenAddressAsync(About.Issues));
        var close = Ui.IconButton(Icons.X, "Close", () => _banner.IsVisible = false);
        DockPanel.SetDock(close, Dock.Right);
        _banner.Child = new DockPanel
        {
            Children =
            {
                close,
                new StackPanel
                {
                    Spacing = Tokens.SpaceS,
                    Children = { text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { guide, report } } },
                },
            },
        };
        _banner.IsVisible = true;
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

    /// <summary>Opens the palette with a search typed (the guide's screenshots).</summary>
    internal void ShowPalette(string text) => _palette.Show(text);

    /// <summary>Everything the palette offers now, as it would list it: the guide's reference takes the shortcuts from here.</summary>
    public IReadOnlyList<PaletteItem> PaletteCommands() => PaletteItems();

    private IReadOnlyList<PaletteItem> PaletteItems()
    {
        var items = new List<PaletteItem>();
        var state = Store.State;
        // Where a node would go: the block the palette was opened for, else the selected node's. A sketch takes only its
        // own kinds of node and numbers, and its geometry and constraints go nowhere else (docs/sketch-nodes.md).
        var (owner, block) = _into is { } into ? (state.Graph.Find(into.Owner)?.Node, into.Block)
            : state.Selected is { } current && state.Graph.Find(current) is { Owners.Count: > 0 } here ? (here.Owners[^1].Owner, here.Owners[^1].Block)
            : (null, (string?)null);
        var sketch = owner?.Operation == Core.Operations.Flow.ConstrainedSketch;
        foreach (var op in Store.Registry.All.Where(o => o.Category != Core.Operations.BuiltIn.ExpressionCategory)) // those are only in expressions
        {
            var fits = sketch ? Core.Sketching.SketchNodes.Allowed(op.Id) : !Core.Sketching.SketchNodes.InSketchOnly(op.Id);
            if (fits)
            {
                items.Add(new PaletteItem(op.DisplayName, op.Category, op.Icon, () => Add(op.Id), Description: op.Documentation));
            }
        }

        // Starter sketches (docs/sketch-nodes.md, part 3): a sketch holding the shape, fully constrained, sized by name.
        // A polygon asks how many sides first.
        if (!sketch)
        {
            foreach (var kind in Core.Sketching.Starters.Kinds)
            {
                var description = kind switch
                {
                    "Rectangle" => "A sketch of a rectangle, centred, sized by its width and height.",
                    "Circle" => "A sketch of a circle, centred, sized by its diameter.",
                    "Polygon" => "A sketch of a regular polygon (you choose how many sides), centred, sized by the radius to its corners.",
                    "Slot" => "A sketch of a slot, centred along X, sized by the distance between its ends' centres and their radius.",
                    _ => "A sketch of a rectangle with rounded corners, centred, sized by its width, height and corner radius.",
                };
                items.Add(new PaletteItem(kind, "Sketches", Icons.PenLine, () => Starter(kind), Description: description));
            }
        }

        // The graph's functions (C8): a call, and editing each. A function can't call itself.
        foreach (var f in state.Graph.Functions)
        {
            if (f.Id != state.Editing)
            {
                items.Add(new PaletteItem(f.Name, Core.Operations.Functions.Category, Icons.SquareFunction, () => Add(f.Id)));
            }

            items.Add(new PaletteItem($"Edit the function {f.Name}", "Functions", Icons.Pencil, () => Store.Dispatch(s => Commands.EditFunction(s, f.Id))));
        }

        items.Add(new PaletteItem("New function", "Functions", Icons.SquareFunction, () => Store.Dispatch(s => Commands.NewFunction(s, "Function"))));
        if (state.Editing is not null)
        {
            items.Add(new PaletteItem("Back to the graph", "Functions", Icons.ArrowLeft, () => Store.Dispatch(s => Commands.EditFunction(s, null))));
        }

        var selected = state.Selected;
        items.AddRange(
        [
            new("Undo", "Edit", Icons.Undo2, () => Store.Dispatch(Commands.Undo), "Ctrl+Z"),
            new("Accept the assistant's changes", "Edit", Icons.Sparkles, () => Store.Dispatch(Commands.AcceptAll)),
            .. ChatCommands(),
            new("Redo", "Edit", Icons.Redo2, () => Store.Dispatch(Commands.Redo), Ui.Keys("Ctrl+Y", mac: "Cmd+Shift+Z")),
            new("Delete the node", "Edit", Icons.Trash2, () => { if (selected is { } id) Store.Dispatch(s => Commands.DeleteNode(s, id)); }, "Delete"),
            new("Move the node up", "Edit", Icons.ArrowUp, () => _ = MoveAsync(-1, MoveMode.Carry), "Alt+Up",
                Description: "Up past the nearest node it doesn't need, taking what it uses, and anything joined to it by the node above, along."),
            new("Move the node down", "Edit", Icons.ArrowDown, () => _ = MoveAsync(1, MoveMode.Carry), "Alt+Down",
                Description: "Down past the nearest node that doesn't need it, pushing what uses it, and anything joined to it by the node above, along."),
            new("Move the node up on its own", "Edit", Icons.ArrowUp, () => _ = MoveAsync(-1, MoveMode.Relink), "Alt+Shift+Up",
                Description: "Up one place, alone: nodes that take the node above take whichever is above them now, asked first if any does."),
            new("Move the node down on its own", "Edit", Icons.ArrowDown, () => _ = MoveAsync(1, MoveMode.Relink), "Alt+Shift+Down",
                Description: "Down one place, alone: nodes that take the node above take whichever is above them now, asked first if any does."),
            new("Ask again before surprises", "Edit", Icons.CircleHelp, AskAgain,
                Description: "Turns back on every question you chose not to be asked again, such as before re-linking."),
            new("Move the node into the block above", "Edit", Icons.ArrowRight, () => _ = MoveAcrossAsync(Moves.In, MoveMode.Carry), "Alt+Right",
                Description: "Into the last block of the node above it, at its end, with anything joined to it by the node above; references kept working (group.node, list[2])."),
            new("Move the node out of its block", "Edit", Icons.ArrowLeft, () => _ = MoveAcrossAsync(Moves.Out, MoveMode.Carry), "Alt+Left",
                Description: "Out to just after the node holding it, with what uses it there; references kept working."),
            new("Move the node into the block above on its own", "Edit", Icons.ArrowRight, () => _ = MoveAcrossAsync(Moves.In, MoveMode.Relink), "Alt+Shift+Right",
                Description: "Into the block above, alone, even where what nodes use changes: into an if or a loop, nodes outside use its output instead. Asked first if anything changes."),
            new("Move the node out of its block on its own", "Edit", Icons.ArrowLeft, () => _ = MoveAcrossAsync(Moves.Out, MoveMode.Relink), "Alt+Shift+Left",
                Description: "Out of its block, alone, even where what nodes use changes. Asked first if anything changes."),
            new("New graph", "File", Icons.FilePlus, () => _ = NewAsync(), "Ctrl+N"),
            new("Open…", "File", Icons.FolderOpen, () => _ = OpenAsync(), "Ctrl+O"),
            new("Save", "File", Icons.Save, () => _ = SaveAsync(false), "Ctrl+S"),
            new("Save as…", "File", Icons.Save, () => _ = SaveAsync(true), "Ctrl+Shift+S"),
            new("Export as C#…", "File", Icons.FileCode, () => _ = ExportAsync()),
            new("Export as STL… (for 3D printing)", "File", Icons.FileCode, () => _ = ExportShapeAsync(ShapeFormat.Stl)),
            new("Export as 3MF… (for 3D printing)", "File", Icons.FileCode, () => _ = ExportShapeAsync(ShapeFormat.ThreeMf)),
            new("Export as STEP… (for other CAD programs)", "File", Icons.FileCode, () => _ = ExportShapeAsync(ShapeFormat.Step)),
            new("Example: a bracket", "File", Icons.FolderOpen, () => _ = OpenExampleAsync()),
            .. HeadCommands,
            new("Example: a link, sketched and extruded", "File", Icons.FolderOpen, () => _ = OpenExampleAsync(Examples.SketchedLink(), "Sketched link example")),
            new("Example: a constrained sketch, a link", "File", Icons.FolderOpen, () => _ = OpenExampleAsync(Examples.ConstrainedLink(), "Constrained link example")),
            new("Draw the selected sketch in the view", "Sketches", Icons.PenLine, () =>
            {
                if (SketchCommands.SketchFor(Store.State) is { } node)
                {
                    Store.Dispatch(s => SketchCommands.Enter(s, node));
                }
            }),
            new("Example: a plate of holes, made by a loop and a function", "File", Icons.FolderOpen, () => _ = OpenExampleAsync(Examples.HolePlate(), "Hole plate example")),
            new("Example: a parametric spacer, its sizes in an inputs group", "File", Icons.FolderOpen, () => _ = OpenExampleAsync(Examples.Spacer(), "Spacer example")),
            new("Fit the model in the view", "View", Icons.Maximize, Model.FitAll, "F"),
            new("Expand every node", "View", Icons.ChevronsUpDown, () => Store.Dispatch(Commands.ExpandAll),
                Description: "Shows every node's blocks: an if's branches, a loop's nodes, a group's or a list's."),
            new("Collapse every node", "View", Icons.ChevronsDownUp, () => Store.Dispatch(Commands.CollapseAll),
                Description: "Hides every node's blocks, as a graph opens. A collapsed node marks nodes inside that failed or are still being worked out."),
            new("Expand the node", "View", Icons.ChevronDown, () => { if (selected is { } id) Store.Dispatch(s => Commands.Expand(s, id, true)); }, "Right"),
            new("Collapse the node", "View", Icons.ChevronRight, () => { if (selected is { } id) Store.Dispatch(s => Commands.Expand(s, id, false)); }, "Left"),
            new("Open the guide", "Help", Icons.BookOpen, () => _ = HelpAsync(), "F1",
                Description: "The user guide: tutorials, how-to guides, and a page for every operation (the selected node's, if a node is selected)."),
            new("Welcome", "Help", Icons.BookOpen, ShowWelcome, Description: "The welcome panel, with ways to begin."),
            new("About Swarf", "Help", Icons.CircleHelp, ShowAbout, Description: "Swarf's version, Kerf's, and where to report a problem."),
            new("Section across X", "View", Icons.Search, () => Model.Section(SectionAxis.X)),
            new("Section across Y", "View", Icons.Search, () => Model.Section(SectionAxis.Y)),
            new("Section across Z", "View", Icons.Search, () => Model.Section(SectionAxis.Z)),
            new("Section box", "View", Icons.Search, () => Model.SectionBox(),
                Description: "A box round the model, cutting away what's outside it; drag the handles on its faces."),
            new("Section box round the picks", "View", Icons.Search, () =>
            {
                if (Store.State.Picked.Count == 0 || !Model.SectionBox(Store.State.Picked))
                {
                    ShowMessage("Pick some faces or edges first: the box goes round them.");
                }
            }, Description: "A section box round the picked faces and edges, a little larger, to look into one part of the model."),
            new("No section", "View", Icons.X, () => Model.Section(null)),
            .. Model.SurroundingsCommands(),
            new("Previous view", "View", Icons.Search, Model.Session.Back, "[",
                Description: "Back to the view before the last orbit, pan, zoom or fit; the mouse's back button does the same."),
            new("Next view", "View", Icons.Search, Model.Session.Forward, "]",
                Description: "Forward again to a view gone back from."),
            new("Orthographic or perspective", "View", Icons.Search, () => Store.Dispatch(s => Commands.View(s, v => v with { Orthographic = !v.Orthographic })), "5",
                Description: "Parallel lines stay parallel, as in a drawing; again for perspective."),
            new("Hidden edges dashed, or not", "View", Icons.Search, () => Store.Dispatch(s => Commands.View(s, v => v with { HiddenEdges = !v.HiddenEdges }))),
            new("Peel the face under the cursor", "View", Icons.Search, Model.PeelHovered, "H"),
            new("Isolate the picked faces", "View", Icons.Search, Model.IsolatePicked, "I"),
            new("Show all faces and shapes", "View", Icons.Search, () => Store.Dispatch(Commands.ShowAll), "A",
                Description: "Shows the faces peeled away, and the shapes ghosted round a focused one."),
            new("Focus on the selected shape", "View", Icons.Search, Focus, "Q",
                Description: "One shape of a list or group solid and picked on, the others ghosted round it; again to show them all. " +
                             "With a list shown, press Q over the shape to focus on."),
            new("List everything under the cursor", "Select", Icons.Search, Model.Session.OpenStack, "L or Alt+wheel"),
            new("Select similar", "Select", Icons.Search, () =>
            {
                if (PicksPanel.Read(Store.State).Picks is { } picks)
                {
                    PicksPanel.SelectSimilar(Store, picks);
                }
            }),
            new("Light theme", "View", Icons.SunMoon, () => SetTheme(ThemeVariant.Light)),
            new("Dark theme", "View", Icons.SunMoon, () => SetTheme(ThemeVariant.Dark)),
            new("Theme as the system's", "View", Icons.SunMoon, () => SetTheme(ThemeVariant.Default)),
        ]);
        return items;
    }

    /// <summary>Focuses on a shape among others (Q), or says why it can't.</summary>
    private void Focus()
    {
        if (Model.Focus() is { } problem)
        {
            ShowMessage(problem);
        }
    }

    internal static void SetTheme(ThemeVariant variant)
    {
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = variant;
        }
    }

    // ----- Keyboard

    private void OnKey(object? sender, KeyEventArgs e)
    {
        var typing = Ui.Typing(TopLevel.GetTopLevel(this));
        if (_graph.Dragging && e.Key is Key.LeftShift or Key.RightShift)
        {
            _graph.Alone(true);
        }

        var ctrl = Ui.Ctrl(e);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        var selected = Store.State.Selected;
        var sketching = Store.State.Sketching is not null;
        Action? action = (e.Key, ctrl, shift, alt, typing) switch
        {
            // Sketch mode (C20, part 3): Esc steps back, Delete deletes what's selected in the sketch (not the node), and
            // a letter picks a tool.
            (Key.Escape, false, _, _, false) when sketching => () => Store.Dispatch(SketchCommands.Escape),
            (Key.Delete or Key.Back, false, _, _, false) when sketching => () => Store.Dispatch(s => SketchCommands.Apply(s, Store.Registry, "delete")),
            (Key.S, false, false, false, false) when sketching => () => Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Select)),
            (Key.L, false, false, false, false) when sketching => () => Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line)),
            (Key.R, false, false, false, false) when sketching => () => Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Rectangle)),
            (Key.C, false, false, false, false) when sketching => () => Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Circle)),
            (Key.G, false, false, false, false) when sketching => () => Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Polygon)),
            (Key.O, false, false, false, false) when sketching => () => Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Slot)),
            (Key.U, false, false, false, false) when sketching => () => Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.RoundedRectangle)),
            (Key.A, false, false, false, false) when sketching => () => Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Arc)),
            (Key.T, false, false, false, false) when sketching => () => Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.TangentArc)),
            (Key.P, false, false, false, false) when sketching => () => Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Point)),
            (Key.K, true, _, _, _) => () => _palette.Show(),
            (Key.Space, false, false, false, false) => () => _palette.Show(),
            (Key.F1, _, _, _, _) => () => _ = HelpAsync(),
            (Key.Escape, _, _, _, _) when _graph.Dragging => _graph.CancelDrag,
            // Naming the selected node in place, in the graph (owner, 18 November 2026).
            (Key.F2 or Key.Enter, false, false, false, false) when selected is { } named && !sketching => () => _graph.EditName(named),
            (Key.N, true, _, _, _) => () => _ = NewAsync(),
            (Key.O, true, _, _, _) => () => _ = OpenAsync(),
            (Key.S, true, var s, _, _) => () => _ = SaveAsync(s),
            (Key.Z, true, false, _, false) => () => Store.Dispatch(Commands.Undo),
            (Key.Z, true, true, _, false) or (Key.Y, true, _, _, false) => () => Store.Dispatch(Commands.Redo),
            (Key.Delete, false, _, _, false) when selected is { } id => () => Store.Dispatch(s => Commands.DeleteNode(s, id)),
            // Moving (release-0.2.0.md): Alt carries what must come too; Shift moves the node alone, re-linking.
            (Key.Up or Key.Down, false, var sh, true, false) when selected is not null =>
                () => _ = MoveAsync(e.Key == Key.Up ? -1 : 1, sh ? MoveMode.Relink : MoveMode.Carry),
            (Key.Right or Key.Left, false, var sh, true, false) when selected is not null =>
                () => _ = MoveAcrossAsync(e.Key == Key.Right ? Moves.In : Moves.Out, sh ? MoveMode.Relink : MoveMode.Carry),
            (Key.Up, false, _, false, false) => () => Store.Dispatch(s => Commands.SelectBy(s, -1)),
            (Key.Down, false, _, false, false) => () => Store.Dispatch(s => Commands.SelectBy(s, 1)),
            // As in a tree: Right expands the selected node, Left collapses it or goes up to the node holding it (C8).
            (Key.Right, false, false, false, false) when selected is { } id => () => Store.Dispatch(s => Commands.Expand(s, id, true)),
            (Key.Left, false, false, false, false) => () => Store.Dispatch(Commands.CollapseOrUp),
            (Key.F, false, false, false, false) => Model.FitAll,
            (Key.H, false, false, false, false) => Model.PeelHovered,
            (Key.OemOpenBrackets, false, false, false, false) => Model.Session.Back,
            (Key.OemCloseBrackets, false, false, false, false) => Model.Session.Forward,
            (Key.D5 or Key.NumPad5, false, false, false, false) => () => Store.Dispatch(s => Commands.View(s, v => v with { Orthographic = !v.Orthographic })),
            (Key.I, false, false, false, false) => Model.IsolatePicked,
            (Key.A, false, false, false, false) => () => Store.Dispatch(Commands.ShowAll),
            (Key.Q, false, false, false, false) => Focus,
            (Key.L, false, false, false, false) => Model.Session.OpenStack,
            (Key.Escape, false, _, _, false) => () =>
            {
                Model.Session.CloseStack();
                // Esc lets go of the picks first, then leaves focus.
                Store.Dispatch(s => s.Picked.Count == 0 ? Commands.Unfocus(s) : Commands.Pick(s, new HashSet<Scene.ElementRef>()));
            },
            _ => null,
        };
        if (action is not null)
        {
            action();
            e.Handled = true;
        }
    }

    // ----- Files

    /// <summary>Asks whether to throw away unsaved changes; true straight away if there are none.</summary>
    public Task<bool> ConfirmDiscardAsync(string doing)
    {
        if (!Store.State.Dirty)
        {
            return Task.FromResult(true);
        }

        var answer = new TaskCompletionSource<bool>();
        void Answer(bool discard)
        {
            _banner.IsVisible = false;
            answer.TrySetResult(discard);
        }

        var text = Ui.Text($"{Store.State.FileName ?? "This graph"} has unsaved changes. Discard them and {doing}?");
        text.TextWrapping = TextWrapping.Wrap;
        _banner.Child = new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children =
            {
                text,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { Ui.Button("Discard", () => Answer(true), accent: true), Ui.Button("Cancel", () => Answer(false)) } },
            },
        };
        _banner.IsVisible = true;
        return answer.Task;
    }

    /// <summary>Shows a message in the banner (a failed open or save: loud, and it stays until dismissed).</summary>
    /// <summary>A message with an action to take or leave (an update to install): the action's button, and Later.</summary>
    public void ShowOffer(string message, string action, Action run, string name)
    {
        var text = Ui.Text(message);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var go = Ui.Button(action, () =>
        {
            _banner.IsVisible = false;
            run();
        }, accent: true);
        go.Name = $"Offer.{name}";
        var later = Ui.Button("Later", () => _banner.IsVisible = false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Margin = new Thickness(0, Tokens.SpaceS, 0, 0), Children = { go, later } };
        _banner.Child = new StackPanel { Children = { text, buttons } };
        _banner.IsVisible = true;
    }

    public void ShowMessage(string message, bool error = true, bool warning = false)
    {
        // Loud, in proportion: an error in red, a warning (it worked, but look) in the warning colour.
        var text = Ui.Text(message, colour: error ? Tokens.Error : warning ? Tokens.Warning : Tokens.Text);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        _banner.Child = new DockPanel
        {
            Children =
            {
                Ui.IconButton(Icons.X, "Dismiss", () => _banner.IsVisible = false).Also(b => DockPanel.SetDock(b, Dock.Right)),
                text,
            },
        };
        _banner.IsVisible = true;
    }

    // ----- The file changed on disk (C21: the swarf command line, or an assistant through it)

    private FileSystemWatcher? _watcher;
    private string? _onDisk; // the file's text as Swarf last read or wrote it, so its own saves aren't news

    /// <summary>Watches the current file, if it is on a disk, for changes made outside Swarf.</summary>
    private void Watch(string? text)
    {
        _watcher?.Dispose();
        _watcher = null;
        _onDisk = text;
        if (Files.CurrentPath is not { } path || !File.Exists(path))
        {
            return;
        }

        _watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            EnableRaisingEvents = true,
        };
        void Changed(object? sender, FileSystemEventArgs e) => Dispatcher.UIThread.Post(() => _ = CheckDiskAsync());
        _watcher.Changed += Changed;
        _watcher.Renamed += (s, e) => Changed(s, e); // the command line writes beside the file and moves it over
        _watcher.Created += Changed;
    }

    /// <summary>
    /// Looks at the current file on disk; if it isn't what Swarf last read or wrote, offers to reload it (warning that
    /// unsaved changes would go). Reloading is one undo step, and keeps the assistant's marks.
    /// </summary>
    public async Task CheckDiskAsync()
    {
        if (Files.CurrentPath is not { } path || !File.Exists(path))
        {
            return;
        }

        string text;
        try
        {
            text = await File.ReadAllTextAsync(path);
        }
        catch (IOException)
        {
            return; // still being written: the next change notice comes when it's done
        }

        if (text == _onDisk)
        {
            return;
        }

        var name = Path.GetFileName(path);
        var dirty = Store.State.Dirty;
        var message = Ui.Text(dirty
            ? $"{name} has changed on disk (by the swarf command line, perhaps). Reloading it discards your unsaved changes here."
            : $"{name} has changed on disk (by the swarf command line, perhaps). Reload it? Undo takes you back.",
            colour: dirty ? Tokens.Warning : Tokens.Text);
        message.TextWrapping = TextWrapping.Wrap;
        message.Name = "BannerText";
        var reload = Ui.Button("Reload", () =>
        {
            _banner.IsVisible = false;
            try
            {
                var graph = GraphFile.Read(Encoding.UTF8.GetBytes(text));
                _onDisk = text;
                Store.Dispatch(s => Commands.Reloaded(s, graph));
            }
            catch (GraphFileException e)
            {
                ShowMessage($"{name} couldn't be read: {e.Message}");
            }
        }, accent: true);
        reload.Name = "Reload";
        var keep = Ui.Button("Keep mine", () =>
        {
            _banner.IsVisible = false;
            _onDisk = text; // asked once for this change
        });
        _banner.Child = new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { message, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { reload, keep } } },
        };
        _banner.IsVisible = true;
    }

    public async Task NewAsync()
    {
        if (await ConfirmDiscardAsync("start a new graph"))
        {
            Files.Forget();
            Watch(null);
            Store.Dispatch(_ => Commands.New());
        }
    }

    public async Task OpenAsync()
    {
        if (!await ConfirmDiscardAsync("open another"))
        {
            return;
        }

        try
        {
            if (await Files.OpenAsync() is { } file)
            {
                var graph = GraphFile.Read(file.Data);
                Store.Dispatch(_ => Commands.Opened(graph, file.Name, Folding.Remembered(Preferences?.Get(Folding.Key), graph)));
                Watch(Encoding.UTF8.GetString(file.Data));
                Model.FitWhenShown();
            }
        }
        catch (Exception e)
        {
            ShowMessage(e is GraphFileException ? e.Message : $"The file couldn't be opened: {e.Message}");
        }
    }

    /// <summary>Opens a graph by its path, as the desktop does with a file on its command line (a double-click on a
    /// .swarf file). Nothing to discard: it happens as Swarf starts.</summary>
    public async Task OpenPathAsync(string path)
    {
        try
        {
            if (await Files.OpenPathAsync(path) is { } file)
            {
                var graph = GraphFile.Read(file.Data);
                Store.Dispatch(_ => Commands.Opened(graph, file.Name, Folding.Remembered(Preferences?.Get(Folding.Key), graph)));
                Watch(Encoding.UTF8.GetString(file.Data));
                Model.FitWhenShown();
            }
            else
            {
                ShowMessage($"There's no file at {path}.");
            }
        }
        catch (Exception e)
        {
            ShowMessage(e is GraphFileException ? e.Message : $"The file couldn't be opened: {e.Message}");
        }
    }

    /// <summary>Opens a graph the system hands Swarf while it may already have one open (Finder on a Mac): asks first
    /// if there are unsaved changes.</summary>
    public async Task OpenFromSystemAsync(string path)
    {
        if (await ConfirmDiscardAsync($"open {Path.GetFileName(path)}"))
        {
            await OpenPathAsync(path);
        }
    }

    /// <summary>Commands a head adds to the palette: the desktop's registering of .swarf files and setting up Claude.</summary>
    public List<PaletteItem> HeadCommands { get; } = [];

    /// <summary>The chat's palette items, where the head has a chat.</summary>
    private PaletteItem[] ChatCommands() => Chat is null ? [] :
    [
        new("Chat with Claude", "Assistants", Icons.Sparkles, ToggleChat),
        new("Showcase: watch Claude design a link (a recording)", "Assistants", Icons.Sparkles, () => _ = ShowcaseAsync()),
    ];

    /// <summary>Asks a question in the banner, with a button for yes and one for no.</summary>
    public Task<bool> AskAsync(string question, string yes)
    {
        var answer = new TaskCompletionSource<bool>();
        void Answer(bool said)
        {
            _banner.IsVisible = false;
            answer.TrySetResult(said);
        }

        var text = Ui.Text(question);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var ok = Ui.Button(yes, () => Answer(true), accent: true);
        ok.Name = "BannerYes";
        _banner.Child = new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { ok, Ui.Button("Cancel", () => Answer(false)) } } },
        };
        _banner.IsVisible = true;
        return answer.Task;
    }

    // ----- Moving nodes, and asking first

    /// <summary>The questions a maker can choose not to be asked again (C: what a maker mightn't expect is asked first).</summary>
    private const string AskRelink = "ask.relink";

    private static readonly string[] Questions = [AskRelink];

    /// <summary>Moves the selected node one place, as the mode allows: a refusal says why; re-linking asks first.</summary>
    public Task MoveAsync(int by, MoveMode mode) =>
        Store.State.Selected is { } id ? ApplyMoveAsync(s => Moves.Step(s, id, by, mode)) : Task.CompletedTask;

    /// <summary>Moves the selected node into or out of a block (<see cref="Moves.In"/>, <see cref="Moves.Out"/>).</summary>
    public Task MoveAcrossAsync(Func<AppState, NodeId, MoveMode, MoveOutcome> move, MoveMode mode) =>
        Store.State.Selected is { } id ? ApplyMoveAsync(s => move(s, id, mode)) : Task.CompletedTask;

    private async Task ApplyMoveAsync(Func<AppState, MoveOutcome> move)
    {
        var outcome = move(Store.State);
        if (outcome.Refused is { } refused)
        {
            ShowMessage(refused, error: false, warning: true);
            return;
        }

        if (outcome.Relinked.Count > 0)
        {
            var graph = Store.State.Graph;
            var names = string.Join(", ", outcome.Relinked.Select(n => graph.Find(n)?.Node.Name ?? Tree.Label(graph, n)));
            var question = $"Re-link? Moving it changes what {(outcome.Relinked.Count == 1 ? "this node uses" : "these nodes use")}: {names}. " +
                           "A node that takes the node above takes whichever is above it now, and one that used a node now inside an if or a loop uses its output; results may change. Undo puts it back.";
            if (!await AskOnceAsync(AskRelink, question, "Move and re-link"))
            {
                return;
            }
        }

        // Worked out again on the state when it's applied: the graph may have changed while asking.
        Store.Dispatch(s => move(s).State);
        if (outcome.Note is { } note)
        {
            // What came with it is news; a carry that stopped short is a warning.
            ShowMessage(note, error: false, warning: outcome.Carried.Count == 0);
        }
    }

    /// <summary>Asks first, unless the maker said not to ask this again: the banner, with "Don't ask again", kept in the
    /// preferences until <see cref="AskAgain"/>.</summary>
    public async Task<bool> AskOnceAsync(string key, string question, string yes)
    {
        if (Preferences?.Get(key) == "no")
        {
            return true;
        }

        var answer = new TaskCompletionSource<bool>();
        var again = new CheckBox { Content = Ui.Text("Don't ask again", Tokens.TextSmall), Name = "BannerDontAsk" };
        void Answer(bool said)
        {
            _banner.IsVisible = false;
            if (said && again.IsChecked == true)
            {
                Preferences?.Set(key, "no");
            }

            answer.TrySetResult(said);
        }

        var text = Ui.Text(question);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var ok = Ui.Button(yes, () => Answer(true), accent: true);
        ok.Name = "BannerYes";
        var cancel = Ui.Button("Cancel", () => Answer(false));
        cancel.Name = "BannerNo";
        _banner.Child = new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { ok, cancel, again } } },
        };
        _banner.IsVisible = true;
        return await answer.Task;
    }

    /// <summary>Every question the maker chose not to be asked again is asked again.</summary>
    public void AskAgain()
    {
        foreach (var key in Questions)
        {
            Preferences?.Set(key, "");
        }

        ShowMessage("Swarf will ask again before anything you'd chosen not to be asked about.", error: false);
    }

    /// <summary>Shows whether assistants are connected to this graph (C21), with a button to disconnect them.</summary>
    public void ShowAssistants(int connected, Action disconnect)
    {
        _assistants.IsVisible = connected > 0;
        if (connected == 0)
        {
            return;
        }

        var text = Ui.Text(connected == 1
            ? "An assistant is connected: its edits show here as it makes them, each one undoable, marked until you accept them."
            : $"{connected} assistants are connected: their edits show here as they make them, each one undoable, marked until you accept them.",
            Tokens.TextSmall);
        text.TextWrapping = TextWrapping.Wrap;
        text.VerticalAlignment = VerticalAlignment.Center;
        text.Name = "AssistantsText";
        var off = Ui.Button("Disconnect", disconnect);
        off.Name = "Disconnect";
        DockPanel.SetDock(off, Dock.Right);
        var mark = Icons.Create(Icons.Sparkles, 14, Tokens.Accent);
        mark.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
        DockPanel.SetDock(mark, Dock.Left);
        _assistants.Child = new DockPanel { Children = { off, mark, text } };
    }

    public Task OpenExampleAsync() => OpenExampleAsync(Examples.Bracket(), "Bracket example");

    public async Task OpenExampleAsync(Core.Graphs.Graph graph, string name)
    {
        if (await ConfirmDiscardAsync("open the example"))
        {
            Files.Forget();
            Watch(null);
            // A new document that starts as the example: saving asks where, and it counts as unsaved until then.
            Store.Dispatch(_ => Commands.Opened(graph, name) with { FileName = null, Saved = Core.Graphs.Graph.Empty });
            Model.FitWhenShown();
        }
    }

    public async Task SaveAsync(bool ask)
    {
        try
        {
            var s = Store.State;
            var data = Encoding.UTF8.GetBytes(GraphFile.Write(s.Graph, Store.Registry));
            if (await Files.SaveAsync(data, s.FileName ?? "Untitled.swarf", ask) is { } name)
            {
                // The graph saved is the one written, even if it changed while the dialog was open.
                Store.Dispatch(now => ReferenceEquals(now.Graph, s.Graph) ? Commands.Saved(now, name) : now with { FileName = name });
                Watch(Encoding.UTF8.GetString(data));
            }
        }
        catch (Exception e)
        {
            ShowMessage($"The graph couldn't be saved: {e.Message}");
        }
    }

    /// <summary>Writes the graph's result (its last node's, as the C# export's) as STL, 3MF or STEP, once the evaluation
    /// has finished. Kerf's warnings show in the banner with the file's name; a result that can't be written says why.</summary>
    public async Task ExportShapeAsync(ShapeFormat format)
    {
        try
        {
            await Store.Idle;
            var s = Store.State;
            // The selected node's shape when it has one the format takes (release-0.1.0.md, B7), else the graph's result;
            // the message says which node was written either way. A list or a group writes what the view shows for it
            // (C8, 0.2.0): its shapes together, or a group's last.
            var chosen = s.SelectedNode is { } selected && s.Results.GetValueOrDefault(selected.Id) switch
            {
                PartValue => true,
                SketchValue => format == ShapeFormat.Step,
                ListValue or ObjectValue => State.Shown.WholeOf(s, selected.Id) is not null,
                _ => false,
            }
                ? selected.Id
                : (NodeId?)null;

            var target = chosen ?? (s.Graph.Nodes.Count > 0 ? s.Graph.Nodes[^1].Id : (NodeId?)null);
            var whole = target is { } t ? State.Shown.WholeOf(s, t) : null;
            var file = await Task.Run(() =>
                whole is not null ? ShapeExport.Write(whole.Shape, whole.Node, $"What {Tree.Label(s.Graph, target!.Value)} shows", format)
                : chosen is { } node ? ShapeExport.Write(s.Graph, s.Results, format, node)
                : ShapeExport.Write(s.Graph, s.Results, format));
            var stem = Path.GetFileNameWithoutExtension(s.FileName ?? "Model");
            var extension = ShapeExport.Extension(format);
            if (await Files.ExportAsync(file.Data, $"{stem}.{extension}", ShapeExport.TypeName(format), extension) is { } name)
            {
                var label = Tree.Label(s.Graph, file.Node);
                var message = $"Exported {label}'s result as {name}.";
                ShowMessage(file.Warnings.Count == 0 ? message : $"{message} Kerf warns: {string.Join(" ", file.Warnings)}", error: false, warning: file.Warnings.Count > 0);
            }
        }
        catch (ShapeExportException e)
        {
            ShowMessage(e.Message);
        }
        catch (Exception e)
        {
            ShowMessage($"The graph's result couldn't be exported: {e.Message}");
        }
    }

    public async Task ExportAsync()
    {
        try
        {
            var s = Store.State;
            var stem = Path.GetFileNameWithoutExtension(s.FileName ?? "Model");
            var className = CSharpExport.Identifier(stem, "Model", pascal: true);
            var code = CSharpExport.Export(s.Graph, className, Store.Registry);
            if (await Files.ExportAsync(Encoding.UTF8.GetBytes(code), $"{className}.cs", "C# code", "cs") is { } name)
            {
                ShowMessage($"Exported as {name}.", error: false);
            }
        }
        catch (Exception e)
        {
            ShowMessage($"The graph couldn't be exported as C#: {e.Message}");
        }
    }
}
