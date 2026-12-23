using System.Numerics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Menus where a maker points (C15, proposed; C26): on a node's row, on several, on a pick in the view, a vertex, empty
/// space, what's selected in sketch mode, a problem's row, a body's eye; opened by a right-click on release, or the Menu
/// key and Shift+F10 for what has the focus. Every entry is the palette's own command (or a pick's own action): the same
/// title, the same key shown, the same reason when it can't be done, and the same run. A menu is closed by whatever
/// changes what it was about, gives the focus back where it was, and in the browser is offered in the palette.
/// </summary>
public sealed class MenusUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }

    private static async Task<(Window Window, MainView View, Node Plate, Node Moved)> Plate()
    {
        var (window, view) = Open();
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(plate.Id)), ("by", Literals.Vector(1, 0, 0))).WithName("moved");
        await view.OpenExampleAsync(Graph.Of(plate, moved), "Example");
        view.Store.Dispatch(s => Commands.Select(s, moved.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        return (window, view, plate, moved);
    }

    // A right-click on a control, through the pointer, as a hand does.
    private static async Task RightClick(Window window, MainView view, Control control, string what)
    {
        var point = Pointing.On(window, control, new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), what);
        window.MouseDown(point, MouseButton.Right);
        window.MouseUp(point, MouseButton.Right);
        await Settle(view);
    }

    private static Border Row(MainView view, NodeId id) => (Border)((ListRow)view.Graph.RowOf(id)!).Child!;

    private static List<MenuItem> Items(ContextMenu menu) => [.. menu.GetLogicalDescendants().OfType<MenuItem>()];

    private static MenuItem Item(ContextMenu menu, string title) =>
        Items(menu).FirstOrDefault(i => AutomationProperties.GetName(i) == title) ?? throw new Xunit.Sdk.XunitException(
            $"The menu has no \"{title}\": it has {string.Join(", ", Items(menu).Select(AutomationProperties.GetName))}.");

    private static string? Keys(MenuItem item) =>
        item.Header is DockPanel header ? header.Children.OfType<TextBlock>().FirstOrDefault(t => t.Name == "MenuKeys")?.Text : null;

    // Every entry of a menu, by every way in: the palette has a command of that title (or it is a pick's action), with the
    // same key shown and the same reason, and the entry runs that command.
    private static void SameAsThePalette(MainView view, IReadOnlyList<MenuEntry> entries, IReadOnlySet<string>? actions = null)
    {
        var palette = view.PaletteCommands();
        foreach (var entry in entries.Where(e => !e.IsSeparator).SelectMany(e => e.Children ?? [e]))
        {
            if (actions?.Contains(entry.Title) == true || entry.Invoke.Target is PickAction)
            {
                continue;
            }

            var item = palette.FirstOrDefault(i => i.Title == entry.Title) ?? throw new Xunit.Sdk.XunitException($"\"{entry.Title}\" is in a menu and not in the palette.");
            Assert.Equal(item.Shortcut is { } k ? Ui.Keys(k) : null, entry.Keys);
            Assert.Equal(item.Unavailable, entry.Unavailable);
            // The same command: the menu runs the palette item's own Invoke.
            var target = Assert.IsType<PaletteItem>(entry.Invoke.Target);
            Assert.Equal(item.Key, target.Key);
            Assert.Equal(nameof(PaletteItem.Invoke), entry.Invoke.Method.Name);
        }
    }

    [AvaloniaFact]
    public async Task A_right_click_on_a_row_selects_it_and_opens_its_menu_of_the_palettes_own_commands_with_their_keys()
    {
        var (window, view, plate, _) = await Plate();
        await RightClick(window, view, Row(view, plate.Id), "plate's row");
        Assert.Equal(plate.Id, view.Store.State.Selected); // selected first, as Explorer and Finder do
        var menu = Assert.IsType<ContextMenu>(view.OpenMenu);
        Assert.Equal("Menu for plate", AutomationProperties.GetName(menu));
        var duplicate = Item(menu, "Duplicate the node");
        Assert.Equal("Ctrl+D", Keys(duplicate));
        Assert.Equal("Ctrl+D", AutomationProperties.GetAcceleratorKey(duplicate)); // the key is the accelerator, never in the name
        Assert.Equal("Delete", Keys(Item(menu, "Delete the node")));
        Assert.Equal("F2", Keys(Item(menu, "Name the node")));
        // Under Move, every way the keys move it.
        var move = view.NodeMenuEntries().Single(e => e.Title == "Move");
        Assert.Equal(MainView.MoveMenu, move.Children!.Select(c => c.Title));
        Assert.Equal("Alt+Up", move.Children![0].Keys);
        // Nothing has been copied yet: Paste is there, disabled, its help why.
        var paste = Item(menu, "Paste");
        Assert.False(paste.IsEnabled);
        Assert.Equal("Nothing has been copied to paste: select a node and copy it first.", AutomationProperties.GetHelpText(paste));
        SameAsThePalette(view, view.NodeMenuEntries());

        // Choosing an entry runs the command: one more node, one undo step.
        var undos = view.Store.State.History.Undo.Count;
        duplicate.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        await Settle(view);
        Assert.Equal(3, view.Store.State.Graph.Nodes.Count);
        Assert.Equal(undos + 1, view.Store.State.History.Undo.Count);
        Assert.Null(view.OpenMenu);
        window.Close();
    }

    [AvaloniaFact]
    public async Task With_several_selected_the_menu_keeps_them_and_a_splice_says_select_one()
    {
        var (window, view, plate, moved) = await Plate();
        view.Store.Dispatch(s => Selecting.Toggle(Commands.Select(s, plate.Id), moved.Id));
        await Settle(view);
        Assert.True(view.Store.State.Selection.Several);
        await RightClick(window, view, Row(view, plate.Id), "plate's row");
        Assert.True(view.Store.State.Selection.Several); // one of several: kept
        var menu = view.OpenMenu!;
        Assert.Equal("Menu for the 2 nodes selected", AutomationProperties.GetName(menu));
        var splice = view.NodeMenuEntries().Single(e => e.Title == "Move").Children!.Single(e => e.Title == "Splice the node up");
        Assert.StartsWith("A splice takes one node out of its chain, and 2 are selected", splice.Unavailable, StringComparison.Ordinal);
        // The submenu, opened, shows it disabled, saying why.
        var opened = Item(menu, "Move");
        opened.IsSubMenuOpen = true;
        await Settle(view);
        var shown = Item(menu, "Splice the node up");
        Assert.False(shown.IsEnabled);
        Assert.Equal(splice.Unavailable, AutomationProperties.GetHelpText(shown));
        Assert.True(Item(menu, "Delete the node").IsEnabled); // all of them, in one step
        SameAsThePalette(view, view.NodeMenuEntries());
        menu.Close();
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_edit_under_an_open_menu_closes_it_so_it_never_acts_on_something_else()
    {
        var (window, view, plate, _) = await Plate();
        await RightClick(window, view, Row(view, plate.Id), "plate's row");
        Assert.NotNull(view.OpenMenu);
        // An assistant's edit, or a reload: the graph changes under the menu.
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.cylinder"));
        await Settle(view);
        Assert.Null(view.OpenMenu);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Shift_F10_and_the_menu_key_open_the_selected_nodes_menu_from_the_graph_and_closing_it_gives_the_focus_back()
    {
        var (window, view, _, moved) = await Plate();
        view.Graph.Focus();
        await Settle(view);
        window.KeyPress(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
        await Settle(view);
        var menu = Assert.IsType<ContextMenu>(view.OpenMenu);
        Assert.Equal("Menu for moved", AutomationProperties.GetName(menu));
        menu.Close();
        await Settle(view);
        Assert.Same(view.Graph, TopLevel.GetTopLevel(view)!.FocusManager!.GetFocusedElement());

        window.KeyPress(Key.Apps, RawInputModifiers.None, PhysicalKey.ContextMenu, null);
        await Settle(view);
        Assert.NotNull(view.OpenMenu);
        view.OpenMenu!.Close();
        Assert.Equal(moved.Id, view.Store.State.Selected);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_menu_stays_open_and_in_place_when_a_volume_or_a_result_lands_behind_it()
    {
        // The graph's rows are drawn again as each lands, the row under the menu with them, a moment after the model is worked
        // out: later on a busy machine, which closed a menu just opened.
        var (window, view, plate, _) = await Plate();
        foreach (var pointer in new[] { false, true })
        {
            if (pointer)
            {
                await RightClick(window, view, Row(view, plate.Id), "plate's row");
            }
            else
            {
                view.Graph.Focus();
                window.KeyPress(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
                await Settle(view);
            }

            var menu = Assert.IsType<ContextMenu>(view.OpenMenu);
            var row = view.Graph.RowOf(view.Store.State.Selected!.Value)!;
            var (below, at) = (row.TranslatePoint(new Point(0, row.Bounds.Height), window)!.Value, menu.TranslatePoint(default, window) ?? menu.PointToScreen(default).ToPoint(1));
            Assert.True(Math.Abs(at.Y - below.Y) < 12, $"The menu is at {at}, and its row ends at {below}.");
            view.Store.Dispatch(s => s with { VolumesLanded = s.VolumesLanded + 1 });
            view.Store.Dispatch(s => s with { Results = new Dictionary<NodeId, Value>(s.Results) });
            await Settle(view);
            Assert.Same(menu, view.OpenMenu);
            Assert.True(menu.IsOpen);
            menu.Close();
            await Settle(view);
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task A_box_being_typed_in_keeps_shift_F10_for_itself()
    {
        var (window, view, _, _) = await Plate();
        view.ShowPalette("box");
        await Settle(view);
        window.KeyPress(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
        await Settle(view);
        Assert.Null(view.OpenMenu);
        window.Close();
    }

    private static Vector2 Pixel(MainView view, Vector3 point) =>
        view.Model.Session.Camera.Project(point, view.Model.Session.Width, view.Model.Session.Height) ?? throw new Xunit.Sdk.XunitException($"{point} isn't in the view.");

    private static async Task RightClickAt(MainView view, Vector2 at)
    {
        view.Model.Session.PointerMove(at.X, at.Y);
        view.Model.Session.PointerDown(at.X, at.Y, Viewer.PointerButton.Right);
        view.Model.Session.PointerUp(at.X, at.Y, Viewer.PointerButton.Right, Viewer.Modifiers.None);
        await Settle(view);
    }

    [AvaloniaFact]
    public async Task A_right_click_on_a_face_picks_it_and_offers_sketch_here_and_hole_here_which_makes_a_hole_and_opens_its_size()
    {
        var (window, view, _, moved) = await Plate();
        // The top face's middle: the plate is moved 1 mm along X.
        await RightClickAt(view, Pixel(view, new Vector3(1.2f, -0.1f, 5)));
        Assert.Single(view.Store.State.Picked);
        var menu = Assert.IsType<ContextMenu>(view.OpenMenu);
        Assert.Equal("Menu for what's picked", AutomationProperties.GetName(menu));
        Assert.True(Item(menu, "Sketch here").IsEnabled);
        Assert.True(Item(menu, "Extrude").IsEnabled);
        var hole = Item(menu, "Hole here, at the face's centre"); // the snap said before anything is made
        // Whatever the one place after-pick actions are declared offers (Mirror about it, from another lane, included),
        // the menu shows, with the same reason.
        var picks = PicksPanel.Read(view.Store.State).Picks!;
        foreach (var action in PickActions.For(view.Store, picks, () => PicksPanel.Simplest(view.Store, picks), view.Model.ClickedAt(picks)))
        {
            Assert.Equal(action.Unavailable is null, Item(menu, action.Label).IsEnabled);
        }

        SameAsThePalette(view, view.ViewMenuEntries(ViewMenuKind.Picks));

        var undos = view.Store.State.History.Undo.Count;
        hole.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        await Settle(view);
        var s = view.Store.State;
        Assert.Equal(undos + 1, s.History.Undo.Count);
        Assert.Equal("op.hole", s.SelectedNode!.Operation);
        Assert.IsType<PartValue>(s.ResultOf(s.Selected!.Value));
        Assert.Equal(moved.Id, s.Graph.Nodes[1].Id);
        // Its size, opened to choose.
        var size = view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "Edit.size");
        Assert.True(size.IsDropDownOpen);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Hole_here_away_from_the_centre_says_it_is_fixed_where_clicked()
    {
        var (window, view, _, _) = await Plate();
        await RightClickAt(view, Pixel(view, new Vector3(-12, 5, 5)));
        var menu = Assert.IsType<ContextMenu>(view.OpenMenu);
        Item(menu, "Hole here, where you clicked").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        await Settle(view);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("fixed where you clicked", StringComparison.Ordinal) == true);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Over_empty_space_the_menu_is_the_views_own()
    {
        var (window, view, _, _) = await Plate();
        await RightClickAt(view, new Vector2(3, 3));
        var menu = Assert.IsType<ContextMenu>(view.OpenMenu);
        Assert.Equal("Menu for the view", AutomationProperties.GetName(menu));
        Assert.Equal("F", Keys(Item(menu, "Fit the model in the view")));
        SameAsThePalette(view, view.ViewMenuEntries(ViewMenuKind.View));
        Assert.Empty(view.Store.State.Picked);
        menu.Close();
        window.Close();
    }

    [AvaloniaFact]
    public async Task On_a_vertex_hole_here_is_there_disabled_saying_to_click_the_face()
    {
        var (window, view, _, _) = await Plate();
        var entries = view.ViewMenuEntries(ViewMenuKind.Vertex);
        var hole = entries.First(e => e.Title == "Hole here");
        Assert.Equal(PickActions.HoleNeedsAFace, hole.Unavailable);
        SameAsThePalette(view, entries);
        window.Close();
    }

    [AvaloniaFact]
    public async Task In_sketch_mode_a_right_click_on_a_line_selects_it_and_offers_what_fits_it()
    {
        var (window, view) = Open();
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        await view.OpenExampleAsync(Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        await RightClickAt(view, Pixel(view, new Vector3(20, 0, 0))); // the middle of bottom
        Assert.Equal(["bottom"], view.Store.State.Sketching!.Selected);
        var menu = Assert.IsType<ContextMenu>(view.OpenMenu);
        Assert.Equal("Menu for what's selected in the sketch", AutomationProperties.GetName(menu));
        Assert.Contains(Items(menu), i => AutomationProperties.GetName(i)!.StartsWith("Dimension: ", StringComparison.Ordinal));
        Assert.True(Item(menu, "Delete what's selected in the sketch").IsEnabled);
        // The tools that copy what's selected, Pattern in a line with its key (Shift+I).
        Assert.True(Item(menu, "Sketch: Pattern in a line").IsEnabled);
        Assert.True(Item(menu, "Sketch: Mirror").IsEnabled);
        SameAsThePalette(view, view.ViewMenuEntries(ViewMenuKind.Sketch), actions: new HashSet<string> { "Construction", "Not construction" });
        menu.Close();
        window.Close();
    }

    [AvaloniaFact]
    public async Task In_the_browser_the_menus_entries_are_offered_in_the_palette()
    {
        var (window, view, plate, _) = await Plate();
        view.MenusInPalette = true;
        await RightClick(window, view, Row(view, plate.Id), "plate's row");
        Assert.Null(view.OpenMenu);
        await Settle(view);
        var titles = view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToHashSet();
        Assert.Contains("Duplicate the node", titles);
        Assert.Contains("Move the node up", titles); // a submenu's entries, in the list
        window.Close();
    }

    [AvaloniaFact]
    public async Task Every_palette_command_shows_one_key_everywhere_and_is_on_the_keys_page()
    {
        // Every command, whatever it is (an operation added by another lane included): the palette's key is the table's,
        // its row on the keys page shows the same, and any menu entry of it says the same key and reason (SameAsThePalette).
        var (window, view, _, _) = await Plate();
        view.ShowKeys();
        await Settle(view);
        var palette = view.PaletteCommands();
        var rows = view.GetVisualDescendants().OfType<StackPanel>().Where(p => p.Name?.StartsWith("KeysRow.", StringComparison.Ordinal) == true)
                       .ToDictionary(p => p.Name!["KeysRow.".Length..]);
        foreach (var item in palette.Where(i => i.CommandId is null))
        {
            Assert.Null(item.Shortcut); // a command that comes and goes with the document can't be given a key
        }

        foreach (var item in palette.Where(i => i.CommandId is { } id && !KeyTable.Follows.ContainsKey(id)).GroupBy(i => i.CommandId).Select(g => g.First()))
        {
            var id = item.CommandId!;
            Assert.Equal(view.Keys.Shown(id, view.KeyLabels), item.Shortcut);
            var row = Assert.Contains(id, (IDictionary<string, StackPanel>)rows);
            var shown = row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "KeysShown").Text!;
            var keys = view.Keys.Of(id).Where(r => (!r.WhereBackspaceDeletes || view.BackspaceDeletesNode) && !r.Quiet).ToList();
            if (keys.Count == 0)
            {
                Assert.Equal("No key", shown);
            }

            Assert.All(keys, r => Assert.Contains(Ui.Keys(r.Chord.Label(view.KeyLabels)), shown, StringComparison.Ordinal));
        }

        foreach (var kind in new[] { ViewMenuKind.View, ViewMenuKind.Vertex })
        {
            SameAsThePalette(view, view.ViewMenuEntries(kind));
        }

        SameAsThePalette(view, view.NodeMenuEntries());
        window.Close();
    }

    [AvaloniaFact]
    public async Task Every_menu_item_is_named_distinctly_with_no_key_in_its_name_and_a_disabled_one_says_why()
    {
        var (window, view, plate, _) = await Plate();
        await RightClick(window, view, Row(view, plate.Id), "plate's row");
        var menu = view.OpenMenu!;
        var items = Items(menu);
        Assert.Equal(items.Count, items.Select(AutomationProperties.GetName).Distinct().Count());
        foreach (var item in items)
        {
            var name = AutomationProperties.GetName(item);
            Assert.False(string.IsNullOrWhiteSpace(name));
            Assert.DoesNotContain("Ctrl+", name!, StringComparison.Ordinal);
            if (!item.IsEnabled)
            {
                Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetHelpText(item)), $"{name} is disabled and doesn't say why.");
            }
        }

        menu.Close();
        window.Close();
    }
}
