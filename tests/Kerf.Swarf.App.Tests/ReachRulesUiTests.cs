using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The rules the review asked to hold (C15, proposed): a right drag is never a menu, wherever it starts; a built-in key that
/// can't apply says the palette's own reason; a command's reason is the command's own refusal; a toggle's key moves as
/// one; what would add a node beside the sketch being drawn says so; a closed menu's item does nothing; picks no rule takes
/// say why nothing can be done to them; a pinch zooms; every kind of key that can't be bound is refused when pressed; and a
/// letter given to a command is still a letter in every box.
/// </summary>
public sealed class ReachRulesUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var preferences = new MemoryPreferences();
        preferences.Set("welcome-seen", "yes");
        view.UsePreferences(preferences);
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

    private static async Task<(Window, MainView, Node Plate, Node Moved)> Plate()
    {
        var (window, view) = Open();
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(plate.Id)), ("by", Core.Operations.Literals.Vector(1, 0, 0))).WithName("moved");
        await view.OpenExampleAsync(Graph.Of(plate, moved), "Example");
        view.Store.Dispatch(s => Commands.Select(s, moved.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        view.Graph.Focus();
        return (window, view, plate, moved);
    }

    private static Border Row(MainView view, NodeId id) => (Border)((ListRow)view.Graph.RowOf(id)!).Child!;

    private static bool Says(MainView view, string words) =>
        view.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains(words, StringComparison.Ordinal) == true);

    private static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None, string? text = null) =>
        window.KeyPress(key, modifiers, PhysicalKey.None, text);

    [AvaloniaFact]
    public async Task A_right_drag_away_from_a_row_opens_no_menu_and_a_still_one_does()
    {
        var (window, view, plate, _) = await Plate();
        var row = Row(view, plate.Id);
        var at = Pointing.On(window, row, new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), "plate's row");
        window.MouseDown(at, MouseButton.Right);
        window.MouseMove(at + new Point(300, 0));
        window.MouseUp(at + new Point(300, 0), MouseButton.Right);
        await Settle(view);
        Assert.Null(view.OpenMenu);

        // Out past the slop and back is a drag too, as in the view.
        window.MouseDown(at, MouseButton.Right);
        window.MouseMove(at + new Point(Viewer.ViewerSession.ClickSlop + 3, 0));
        window.MouseMove(at);
        window.MouseUp(at, MouseButton.Right);
        await Settle(view);
        Assert.Null(view.OpenMenu);

        window.MouseDown(at, MouseButton.Right);
        window.MouseMove(at + new Point(2, 1));
        window.MouseUp(at + new Point(2, 1), MouseButton.Right);
        await Settle(view);
        Assert.NotNull(view.OpenMenu);
        view.OpenMenu!.Close();
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_built_in_key_that_cant_apply_says_the_palettes_own_reason_and_leaves_the_focus()
    {
        var (window, view, _, _) = await Plate();
        view.Store.Dispatch(s => Commands.Select(s, null));
        view.Graph.Focus();
        await Settle(view);
        foreach (var (key, title) in new[] { (Key.D, "Duplicate the node"), (Key.E, MainView.SuppressToggle), (Key.C, "Copy the node"), (Key.X, "Cut the node") })
        {
            var why = view.PaletteCommands().First(i => i.Title == title).Unavailable!;
            Press(window, key, RawInputModifiers.Control);
            await Settle(view);
            Assert.True(Says(view, why), $"Ctrl+{key} didn't say \"{why}\".");
            Assert.Same(view.Graph, TopLevel.GetTopLevel(view)!.FocusManager!.GetFocusedElement());
        }

        Press(window, Key.Delete);
        await Settle(view);
        Assert.True(Says(view, "Nothing is selected to delete: select a node first."));
        Press(window, Key.Up, RawInputModifiers.Alt);
        await Settle(view);
        Assert.True(Says(view, "Nothing is selected to move: select a node first."));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_sketchs_own_line_cant_be_suppressed_and_every_way_in_says_the_commands_own_refusal()
    {
        var (window, view) = Open();
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        await view.OpenExampleAsync(Graph.Of(sketch), "Example");
        var line = Core.Sketching.SketchNodes.NodesOf(sketch).First(Core.Sketching.SketchNodes.IsGeometry).Id;
        view.Store.Dispatch(s => Commands.Select(s, line));
        await Settle(view);
        var refusal = Commands.Suppress(view.Store.State, [line], true).Refusal!;
        foreach (var title in new[] { "Suppress the node", MainView.SuppressToggle })
        {
            Assert.Equal(refusal, view.PaletteCommands().First(i => i.Title == title).Unavailable);
        }

        Assert.Equal(refusal, view.NodeMenuEntries().First(e => e.Title == "Suppress the node").Unavailable);
        view.Graph.Focus();
        Press(window, Key.E, RawInputModifiers.Control);
        await Settle(view);
        Assert.True(Says(view, refusal));
        Assert.False(view.Store.State.Graph.Find(line)!.Node.Suppressed);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Every_reason_in_the_palette_is_what_the_command_itself_says_when_run()
    {
        // The table's rows the review found missing: the reason a command gives when chosen anyway is its Unavailable,
        // for nothing selected, a sketch's own line, and several not side by side.
        var (window, view, plate, moved) = await Plate();
        var other = Node.Create("part.cylinder", 1, ("diameter", Mm(10)), ("height", Mm(10))).WithName("post");
        view.Store.Dispatch(s => Commands.Edit(s, s.Graph.Append(other)));
        await Settle(view);
        // plate and post, not side by side: the keys can't move them as one, and the move itself says so.
        view.Store.Dispatch(s => Selecting.Toggle(Commands.Select(s, plate.Id), other.Id));
        await Settle(view);
        Assert.True(view.Store.State.Selection.Several);
        var refused = view.PaletteCommands().First(i => i.Title == "Move the node alone up").Unavailable;
        Assert.Contains("aren't side by side", refused, StringComparison.Ordinal);
        Assert.Equal(refused, view.NodeMenuEntries().Single(e => e.Title == "Move").Children!.First(e => e.Title == "Move the node alone up").Unavailable);
        // The key says the same words, as the move itself does.
        view.Graph.Focus();
        Press(window, Key.Up, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Settle(view);
        Assert.True(Says(view, refused!));
        Assert.NotNull(moved);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Ctrl_E_is_one_toggle_so_moving_suppresss_key_moves_unsuppresss_and_ctrl_E_falls_silent()
    {
        var (window, view, _, moved) = await Plate();
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.Give("node.suppress", KeyChord.Parse("Shift+X")!);
        await Settle(view);
        foreach (var title in new[] { "Suppress the node", "Unsuppress the node", MainView.SuppressToggle })
        {
            Assert.Equal("Shift+X", view.PaletteCommands().First(i => i.Title == title).Shortcut);
        }

        // The keys page shows it once, as the toggle.
        var rows = view.GetVisualDescendants().OfType<StackPanel>().Where(p => p.Name?.StartsWith("KeysRow.", StringComparison.Ordinal) == true).Select(p => p.Name).ToList();
        Assert.Contains("KeysRow.node.suppress-toggle", rows);
        Assert.DoesNotContain("KeysRow.node.suppress", rows);
        Assert.DoesNotContain("KeysRow.node.unsuppress", rows);

        view.Graph.Focus();
        Press(window, Key.E, RawInputModifiers.Control);
        await Settle(view);
        Assert.False(view.Store.State.Graph.Find(moved.Id)!.Node.Suppressed);
        Press(window, Key.X, RawInputModifiers.Shift);
        await Settle(view);
        Assert.True(view.Store.State.Graph.Find(moved.Id)!.Node.Suppressed);
        Press(window, Key.X, RawInputModifiers.Shift);
        await Settle(view);
        Assert.False(view.Store.State.Graph.Find(moved.Id)!.Node.Suppressed); // a toggle: back on
        window.Close();
    }

    [AvaloniaFact]
    public async Task No_two_commands_share_a_default_key_but_a_toggles_states()
    {
        var (window, view, _, _) = await Plate();
        // One key, one command, in each context (KeyTable.Clash; A is Arc in a sketch and Show all in the view, two
        // contexts); a toggle's states show its key, as the table's Follows has them.
        Assert.Null(view.Keys.Clash());
        Assert.All(view.PaletteCommands().Where(i => i.CommandId is not null), i => Assert.Equal(view.Keys.Shown(i.CommandId!, view.KeyLabels), i.Shortcut));

        window.Close();
    }

    [AvaloniaFact]
    public async Task In_sketch_mode_the_operations_keys_add_nothing_beside_the_sketch_and_say_why()
    {
        var (window, view) = Open();
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        await view.OpenExampleAsync(Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settle(view);
        view.Graph.Focus();
        var why = view.PaletteCommands().First(i => i.Id == "op.extrude").Unavailable;
        Assert.StartsWith("In sketch mode only the sketch's own geometry", why, StringComparison.Ordinal);
        foreach (var key in new[] { Key.S, Key.E, Key.F, Key.H, Key.V })
        {
            Press(window, key, RawInputModifiers.Shift);
            await Settle(view);
        }

        Assert.Single(view.Store.State.Graph.Nodes);
        Assert.NotNull(view.Store.State.Sketching);
        Assert.True(Says(view, why!));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_closed_menus_item_does_nothing()
    {
        var (window, view, plate, _) = await Plate();
        view.ShowMenu("Menu for plate", view.NodeMenuEntries(), Row(view, plate.Id));
        await Settle(view);
        var duplicate = view.OpenMenu!.GetLogicalDescendants().OfType<MenuItem>().First(i => AutomationProperties.GetName(i) == "Duplicate the node");
        view.OpenMenu!.Close();
        await Settle(view);
        var count = view.Store.State.Graph.Nodes.Count;
        duplicate.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        await Settle(view);
        Assert.Equal(count, view.Store.State.Graph.Nodes.Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Several_faces_say_why_hole_here_cant_be_done()
    {
        var (window, view, _, moved) = await Plate();
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef> { new(moved.Id.Value, Scene.ElementKind.Face, 0), new(moved.Id.Value, Scene.ElementKind.Face, 1) }));
        await Settle(view);
        var hole = view.ViewMenuEntries(ViewMenuKind.Picks).Single(e => e.Title == "Hole here");
        Assert.StartsWith("One hole goes on one flat face", hole.Unavailable, StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_meshs_triangles_say_why_fillet_and_hole_here_cant_be_done()
    {
        // A window of its own: a second document opened over the first would ask about discarding it, and headless no
        // one answers (the hang this test first had).
        var (window, view) = Open();

        // A mesh: a tetrahedron written as STL.
        var stl = new StringBuilder("solid t\n");
        double[][] p = [[0, 0, 0], [10, 0, 0], [0, 10, 0], [0, 0, 10]];
        foreach (var (a, b, c) in new[] { (0, 2, 1), (0, 1, 3), (0, 3, 2), (1, 2, 3) })
        {
            stl.Append(" facet normal 0 0 0\n  outer loop\n");
            foreach (var v in new[] { a, b, c })
            {
                stl.Append(System.Globalization.CultureInfo.InvariantCulture, $"   vertex {p[v][0]} {p[v][1]} {p[v][2]}\n");
            }

            stl.Append("  endloop\n endfacet\n");
        }

        stl.Append("endsolid t\n");
        var mesh = Node.Create(Core.Operations.BuiltIn.ImportMeshId, 1, ("file", new Literal(Core.Imports.ImportFiles.Embedded("t.stl", Encoding.ASCII.GetBytes(stl.ToString())))));
        await view.OpenExampleAsync(Graph.Of(mesh), "Mesh");
        view.Store.Dispatch(s => Commands.Pick(Commands.Select(s, mesh.Id), new HashSet<Scene.ElementRef> { new(mesh.Id.Value, Scene.ElementKind.Face, 0) }));
        await Settle(view);
        Assert.IsType<MeshValue>(view.Store.State.ResultOf(mesh.Id));
        var fillet = view.ViewMenuEntries(ViewMenuKind.Picks).Single(e => e.Title == "Fillet");
        Assert.StartsWith("A mesh is triangles", fillet.Unavailable, StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_macs_magnify_and_a_touch_screens_pinch_zoom_the_view()
    {
        var (window, view, _, _) = await Plate();
        var viewer = view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single();
        var session = view.Model.Session;
        float Distance() => System.Numerics.Vector3.Distance(session.Camera.Eye, session.Scene.Bounds.Centre);
        var before = Distance();
        viewer.Pinched(new PinchEventArgs(1.0, new Point(500, 400)));
        viewer.Pinched(new PinchEventArgs(1.5, new Point(500, 400)));
        Assert.True(Distance() < before);
        var pinched = Distance();
        var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
        viewer.Magnified(new PointerDeltaEventArgs(InputElement.PointerTouchPadGestureMagnifyEvent, viewer, pointer, viewer, new Point(500, 400), 0,
            new PointerPointProperties(), KeyModifiers.None, new Vector(-0.3, 0)));
        Assert.True(Distance() > pinched);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(Key.Tab, RawInputModifiers.None)]
    [InlineData(Key.Enter, RawInputModifiers.None)]
    [InlineData(Key.Space, RawInputModifiers.None)]
    [InlineData(Key.Up, RawInputModifiers.Alt)]
    [InlineData(Key.Home, RawInputModifiers.None)]
    [InlineData(Key.Delete, RawInputModifiers.None)]
    [InlineData(Key.F1, RawInputModifiers.None)]
    [InlineData(Key.F2, RawInputModifiers.None)]
    [InlineData(Key.Apps, RawInputModifiers.None)]
    [InlineData(Key.F10, RawInputModifiers.Shift)]
    [InlineData(Key.F11, RawInputModifiers.None)]
    [InlineData(Key.F4, RawInputModifiers.Alt)]
    [InlineData(Key.Z, RawInputModifiers.Control)]
    [InlineData(Key.S, RawInputModifiers.Control)]
    [InlineData(Key.W, RawInputModifiers.Control)]
    [InlineData(Key.D1, RawInputModifiers.Control)]
    [InlineData(Key.OemPlus, RawInputModifiers.None)]
    public async Task Each_kind_of_key_that_cant_be_bound_is_refused_when_pressed_on_the_keys_page(Key key, RawInputModifiers modifiers)
    {
        var (window, view, _, _) = await Plate();
        view.ShowKeys();
        await Settle(view);
        var undos = view.Store.State.History.Undo.Count;
        // A command of everywhere, where every one of these is fixed (in the view Enter, Space, the arrows and Home may be
        // given, D6: OneTableUiTests).
        view.KeysPage!.Change("node.duplicate");
        Press(window, key, modifiers);
        await Settle(view);
        Assert.False(view.KeysPage!.Capturing);
        Assert.StartsWith("Not given:", view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "KeysSaid").Text, StringComparison.Ordinal);
        Assert.Equal("Ctrl+D", view.PaletteCommands().First(i => i.CommandId == "node.duplicate").Shortcut);
        Assert.Equal(undos, view.Store.State.History.Undo.Count); // nothing else took the key
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_letter_given_to_a_command_is_still_a_letter_in_the_palette_a_dimensions_box_and_the_chat()
    {
        var (window, view, _, _) = await Plate();
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.Give("view.fit", KeyChord.Parse("J")!);
        view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "KeysClose").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        var session = view.Model.Session;
        session.PointerDown(500, 400, Viewer.PointerButton.Left);
        session.PointerMove(600, 450);
        session.PointerUp(600, 450, Viewer.PointerButton.Left, Viewer.Modifiers.None);
        var turned = session.Destination;

        async Task TypedInto(TextBox box, string what)
        {
            box.Focus();
            await Settle(view);
            Press(window, Key.J, RawInputModifiers.None, "j");
            window.KeyTextInput("j");
            await Settle(view);
            Assert.Contains("j", box.Text ?? "", StringComparison.Ordinal);
            Assert.Equal(turned, session.Destination); // not fitted: the box kept its letter ({what})
        }

        view.ShowPalette("");
        await Settle(view);
        await TypedInto(view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "PaletteSearch"), "the palette");
        Press(window, Key.Escape);

        view.ToggleChat();
        var keys = new Kerf.Swarf.Chat.MemoryKeyStore();
        keys.Save("sk-ant-test-key");
        view.KeyStore = keys;
        view.EnvironmentKey = () => null;
        view.ToggleChat();
        view.ToggleChat();
        await Settle(view);
        await TypedInto(view.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "ChatInput" && t.IsEffectivelyVisible), "the chat");
        view.ToggleChat();

        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "sketch.swarf"));
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settle(view);
        var dimension = SketchView.Of(view.Store.State, sketch.Id)!.Constraints.First(c => c.Line.StartsWith("length", StringComparison.Ordinal)).Id;
        view.Store.Dispatch(s => SketchCommands.EditDimension(s, view.Store.Registry, dimension));
        await Settle(view);
        turned = session.Destination;
        await TypedInto(view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "SketchEntry"), "a dimension's box");
        window.Close();
    }
}
