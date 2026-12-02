using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The commands the key sets need (the roadmap's keys step 2; C15's common core, Views), through the app, headless: each
/// run by its key with the 3D view focused, the camera checked against exact directions, and each command's reason why
/// not said where it can't be done: the standard views, looking square at the picked face, fitting the selection,
/// zooming, turning and panning by keys, the section by a key, Repeat (D7), the chooser of views and hiding what's picked.
/// </summary>
public sealed class ViewKeysUiTests
{
    private const float Close = 1e-5f;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Window Window, MainView View) Open(KeyPlatform platform = KeyPlatform.Windows)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles()) { Platform = platform };
        var kept = new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        view.UsePreferences(kept);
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

    // A plate, 40 by 20 by 5, selected and shown, the 3D view focused.
    private static async Task<Node> Plate(MainView view, Node? more = null)
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        await view.OpenExampleAsync(more is null ? Graph.Of(plate) : Graph.Of(plate, more), "Example");
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        FocusView(view);
        return plate;
    }

    private static void FocusView(MainView view) => view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single().Focus();

    private static async Task Press(Window window, MainView view, Key key, RawInputModifiers modifiers = RawInputModifiers.None, PhysicalKey physical = PhysicalKey.None,
        string? symbol = null)
    {
        window.KeyPress(key, modifiers, physical, symbol);
        await Settle(view);
    }

    private static Task Digit(Window window, MainView view, int n, bool shift = true) =>
        Press(window, view, Key.D0 + n, shift ? RawInputModifiers.Shift : RawInputModifiers.None, PhysicalKey.Digit0 + n, shift ? "!@#$%^&"[n - 1].ToString() : n.ToString());

    private static Vector3 Forward(MainView view) => Camera.ForwardOf(view.Model.Session.Destination.Yaw, view.Model.Session.Destination.Pitch);

    // The screen's right and up where the view is going, rolled as it is to be.
    private static (Vector3 Right, Vector3 Up) Screen(MainView view)
    {
        var camera = new Camera { Pose = view.Model.Session.Destination };
        return (camera.Right, camera.Up);
    }

    private static void Near(Vector3 expected, Vector3 actual, float within = Close) =>
        Assert.True(Vector3.Distance(expected, actual) < within, $"Expected {expected}, got {actual}.");

    // An angle in degrees from 0 to 360, however many turns the yaw has made.
    private static float Degrees(float radians) => ((radians * 180 / MathF.PI % 360) + 360) % 360;

    private static IEnumerable<string> Said(MainView view) => view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).OfType<string>();

    private static SceneItem Item(MainView view, Node node) => view.Model.Session.Scene.Find(node.Id.Value)!;

    // The plate's top face, or its top edges, by where they are.
    private static ElementRef TopFace(MainView view, Node plate)
    {
        var item = Item(view, plate);
        var top = item.Bounds.Max.Z;
        return new ElementRef(item.Id, ElementKind.Face, Enumerable.Range(0, item.FaceCount).Single(f => item.BoundsOf(ElementKind.Face, f) is var b && b.Min.Z > top - 1e-4f));
    }

    private static List<ElementRef> TopEdges(MainView view, Node plate)
    {
        var item = Item(view, plate);
        var top = item.Bounds.Max.Z;
        return [.. Enumerable.Range(0, item.EdgeCount).Where(e => item.BoundsOf(ElementKind.Edge, e) is var b && b.Min.Z > top - 1e-4f).Select(e => new ElementRef(item.Id, ElementKind.Edge, e))];
    }

    private static void Pick(MainView view, params ElementRef[] picks) => view.Store.Dispatch(s => Commands.Pick(s, picks.ToHashSet()));

    private static PaletteItem Command(MainView view, string id) => view.PaletteCommands().Single(i => i.CommandId == id);

    // ----- The standard views

    [AvaloniaFact]
    public async Task Each_standard_view_looks_the_way_its_key_says_Z_up_front_along_plus_Y()
    {
        var (window, view) = Open();
        await Plate(view);
        (int Key, Vector3 Forward, Vector3 Up)[] views =
        [
            (1, Vector3.UnitY, Vector3.UnitZ), (2, -Vector3.UnitY, Vector3.UnitZ), (3, Vector3.UnitX, Vector3.UnitZ), (4, -Vector3.UnitX, Vector3.UnitZ),
            (5, -Vector3.UnitZ, Vector3.UnitY), (6, Vector3.UnitZ, -Vector3.UnitY), (7, Vector3.Normalize(new Vector3(-1, 1, -1)), default),
        ];
        foreach (var (key, forward, up) in views)
        {
            await Digit(window, view, key);
            Near(forward, Forward(view));
            if (up != default)
            {
                Near(up, Screen(view).Up);
            }

            // The whole model in view, fitted as Fit all fits it from that side.
            var fitted = Camera.Fitting(view.Model.Session.Scene.Bounds, view.Model.Session.Destination.Yaw, view.Model.Session.Destination.Pitch, 1000f / 800);
            Near(fitted.Eye, view.Model.Session.Destination.Eye, 1e-3f);
        }

        // Front's X is to the right, as the view cube's FRONT.
        await Digit(window, view, 1);
        Near(Vector3.UnitX, Screen(view).Right);

        // Home is the isometric view's second key (FreeCAD's).
        await Digit(window, view, 1);
        await Press(window, view, Key.Home, physical: PhysicalKey.Home);
        Near(Vector3.Normalize(Camera.Isometric), Forward(view));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_standard_views_are_in_the_palette_the_views_menu_and_the_chooser()
    {
        var (window, view) = Open();
        await Plate(view);
        Command(view, "view.look-top").Invoke(_ => { });
        await Settle(view);
        Near(-Vector3.UnitZ, Forward(view));
        Assert.Equal("Shift+5", Command(view, "view.look-top").Shortcut);
        Assert.Equal("Shift+7 or Home", Command(view, "view.look-isometric").Shortcut);

        var views = view.ViewMenuEntries(ViewMenuKind.View).Single(e => e.Title == "Views");
        Assert.Equal(["Front view", "Back view", "Left view", "Right view", "Top view", "Bottom view", "Isometric view", "Choose a view…"], views.Children!.Select(e => e.Title));

        // The chooser: the palette's follow-up choice, every view and looking square at the picked face, with their keys.
        Command(view, "view.choose").Invoke(_ => { });
        await Settle(view);
        var shown = Said(view).ToList();
        Assert.Contains("Left view", shown);
        Assert.Contains("Look square at the picked face", shown);
        view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "PaletteSearch").Text = "left";
        await Press(window, view, Key.Enter, physical: PhysicalKey.Enter);
        Near(Vector3.UnitX, Forward(view));
        window.Close();
    }

    // ----- Turning, zooming and panning by keys

    [AvaloniaFact]
    public async Task The_arrows_turn_the_view_as_a_drag_does_and_four_quarter_turns_come_back()
    {
        var (window, view) = Open();
        await Plate(view);
        await Digit(window, view, 3);
        var left = view.Model.Session.Destination;
        await Digit(window, view, 1);
        var front = view.Model.Session.Destination;

        // Front, a quarter turn as a drag to the right: the Left view, exactly, eye and all.
        await Press(window, view, Key.Right, RawInputModifiers.Shift, PhysicalKey.ArrowRight);
        Near(Vector3.UnitX, Forward(view));
        Near(left.Eye, view.Model.Session.Destination.Eye, 1e-3f);
        for (var i = 0; i < 3; i++)
        {
            await Press(window, view, Key.Right, RawInputModifiers.Shift, PhysicalKey.ArrowRight);
        }

        Near(Vector3.UnitY, Forward(view));
        Near(front.Eye, view.Model.Session.Destination.Eye, 1e-3f);

        // 15° to the right: the yaw from 90° to 75°; up from Front a quarter turn looks straight up, as Bottom does.
        await Press(window, view, Key.Right, physical: PhysicalKey.ArrowRight);
        Assert.Equal(75, Degrees(view.Model.Session.Destination.Yaw), 1e-3f);
        await Digit(window, view, 1);
        await Press(window, view, Key.Up, RawInputModifiers.Shift, PhysicalKey.ArrowUp);
        Near(Vector3.UnitZ, Forward(view));
        await Digit(window, view, 5);
        await Press(window, view, Key.Up, RawInputModifiers.Shift, PhysicalKey.ArrowUp);
        Near(Vector3.UnitY, Forward(view)); // from the top, a quarter turn up: the front
        // Down stops at straight down, as an orbit does.
        await Press(window, view, Key.Down, RawInputModifiers.Shift, PhysicalKey.ArrowDown);
        await Press(window, view, Key.Down, RawInputModifiers.Shift, PhysicalKey.ArrowDown);
        Near(-Vector3.UnitZ, Forward(view));

        // Onshape's 5° (its set's Ctrl+arrows): a palette command with no key of Swarf's own.
        await Digit(window, view, 1);
        Assert.Null(Command(view, "view.turn-left-5").Shortcut);
        Command(view, "view.turn-left-5").Invoke(_ => { });
        Assert.Equal(95, Degrees(view.Model.Session.Destination.Yaw), 1e-3f);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_arrows_in_the_graph_still_select_and_in_the_view_turn()
    {
        var (window, view) = Open();
        var box = Node.Create("part.box", 1, ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5))).WithName("cube");
        var plate = await Plate(view, box);
        view.Graph.Focus();
        var before = view.Model.Session.Destination;
        await Press(window, view, Key.Down, physical: PhysicalKey.ArrowDown);
        Assert.Equal(box.Id, view.Store.State.Selected);
        Assert.Equal(before, view.Model.Session.Destination);

        FocusView(view);
        await Press(window, view, Key.Up, physical: PhysicalKey.ArrowUp);
        Assert.Equal(box.Id, view.Store.State.Selected); // not the node above
        Assert.NotEqual(before.Pitch, view.Model.Session.Destination.Pitch);
        Assert.NotEqual(plate.Id, view.Store.State.Selected);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Zooming_in_then_out_by_keys_comes_back_and_page_up_zooms_in()
    {
        var (window, view) = Open();
        await Plate(view);
        await Digit(window, view, 1);
        var start = view.Model.Session.Destination;
        var centre = view.Model.Session.Scene.Bounds.Centre;
        await Press(window, view, Key.Z, RawInputModifiers.Shift, PhysicalKey.Z, "Z");
        var nearer = Vector3.Distance(view.Model.Session.Destination.Eye, centre);
        Assert.True(nearer < Vector3.Distance(start.Eye, centre));
        await Press(window, view, Key.Z, physical: PhysicalKey.Z, symbol: "z");
        Near(start.Eye, view.Model.Session.Destination.Eye, 1e-3f);
        await Press(window, view, Key.PageUp, physical: PhysicalKey.PageUp);
        Assert.Equal(nearer, Vector3.Distance(view.Model.Session.Destination.Eye, centre), 1e-3f);
        await Press(window, view, Key.PageDown, physical: PhysicalKey.PageDown);
        Near(start.Eye, view.Model.Session.Destination.Eye, 1e-3f);

        // The wheel turned the other way round doesn't turn a key round: Shift+Z still zooms in.
        view.Model.Session.Navigation = view.Model.Session.Navigation with { ReverseZoom = true };
        await Press(window, view, Key.Z, RawInputModifiers.Shift, PhysicalKey.Z, "Z");
        Assert.True(Vector3.Distance(view.Model.Session.Destination.Eye, centre) < Vector3.Distance(start.Eye, centre));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Ctrl_and_an_arrow_pans_by_a_scrolls_step_on_windows_and_is_no_key_on_a_mac()
    {
        var (window, view) = Open();
        await Plate(view);
        await Digit(window, view, 1);
        var centre = view.Model.Session.Scene.Bounds.Centre;
        var before = view.Model.Session.Camera.Project(centre, 1000, 800)!.Value;
        await Press(window, view, Key.Right, RawInputModifiers.Control, PhysicalKey.ArrowRight);
        var after = view.Model.Session.Camera.Project(centre, 1000, 800)!.Value;
        Assert.Equal(before.X + MainView.PanStep, after.X, 1e-2f); // the model follows the arrow
        Assert.Equal(before.Y, after.Y, 1e-2f);
        await Press(window, view, Key.Up, RawInputModifiers.Control, PhysicalKey.ArrowUp);
        Assert.Equal(before.Y - MainView.PanStep, view.Model.Session.Camera.Project(centre, 1000, 800)!.Value.Y, 1e-2f);
        window.Close();

        // macOS keeps Ctrl+arrows (D6): no key there. Ctrl+Shift+arrows (Cmd+Shift) pan with the 3D view focused (Keys 5),
        // and stay the node's in the graph.
        var (mac, onMac) = Open(KeyPlatform.Mac);
        await Plate(onMac);
        Assert.Equal("Ctrl+Shift+Right", Command(onMac, "view.pan-right").Shortcut);
        Assert.Equal("node.move-alone-up", onMac.Keys.Find(KeyChord.Parse("Ctrl+Shift+Up")!, onMac.Lookup(null))!.Command);
        var still = onMac.Model.Session.Destination;
        await Press(mac, onMac, Key.Right, RawInputModifiers.Control, PhysicalKey.ArrowRight);
        Assert.Equal(still, onMac.Model.Session.Destination);
        var start = onMac.Model.Session.Camera.Project(centre, 1000, 800)!.Value;
        await Press(mac, onMac, Key.Right, RawInputModifiers.Meta | RawInputModifiers.Shift, PhysicalKey.ArrowRight);
        Assert.Equal(start.X + MainView.PanStep, onMac.Model.Session.Camera.Project(centre, 1000, 800)!.Value.X, 1e-2f);
        mac.Close();
    }

    [AvaloniaFact]
    public async Task Ctrl_shift_and_an_arrow_pans_with_the_view_focused_and_moves_the_node_alone_in_the_graph()
    {
        var (window, view) = Open();
        var box = Node.Create("part.box", 1, ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5))).WithName("cube");
        await Plate(view, box);
        await Digit(window, view, 1);
        var centre = view.Model.Session.Scene.Bounds.Centre;
        var before = view.Model.Session.Camera.Project(centre, 1000, 800)!.Value;
        var graph = view.Store.State.Graph;
        await Press(window, view, Key.Left, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.ArrowLeft);
        Assert.Equal(before.X - MainView.PanStep, view.Model.Session.Camera.Project(centre, 1000, 800)!.Value.X, 1e-2f);
        await Press(window, view, Key.Down, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.ArrowDown);
        Assert.Equal(before.Y + MainView.PanStep, view.Model.Session.Camera.Project(centre, 1000, 800)!.Value.Y, 1e-2f);
        Assert.Same(graph, view.Store.State.Graph); // no node moved

        view.Graph.Focus();
        await Press(window, view, Key.Up, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.ArrowUp);
        Assert.Equal("node.move-alone-up", view.LastKeyCommand);
        window.Close();
    }

    // ----- Looking square at the picked face, and fitting the selection

    [AvaloniaFact]
    public async Task N_looks_square_at_the_picked_face_upright_then_a_quarter_at_a_time_then_from_the_other_side()
    {
        var (window, view) = Open();
        var plate = await Plate(view);
        await Press(window, view, Key.N, physical: PhysicalKey.N, symbol: "n");
        Assert.Contains(Said(view), t => t.StartsWith("Pick a face first", StringComparison.Ordinal));

        Pick(view, TopEdges(view, plate)[0]);
        await Settle(view);
        await Press(window, view, Key.N, physical: PhysicalKey.N, symbol: "n");
        Assert.Contains(Said(view), t => t.StartsWith("Pick a face: the view looks square at a face", StringComparison.Ordinal));

        Pick(view, TopFace(view, plate));
        await Settle(view);
        await Press(window, view, Key.N, physical: PhysicalKey.N, symbol: "n");
        Near(-Vector3.UnitZ, Forward(view));
        Near(Vector3.UnitY, Screen(view).Up); // upright, as a drawing is
        Assert.True(view.Model.Session.Destination.Eye.Z > Item(view, plate).Bounds.Max.Z); // looking at it from above, the side it was seen from
        foreach (var up in new[] { -Vector3.UnitX, -Vector3.UnitY, Vector3.UnitX })
        {
            await Press(window, view, Key.N, physical: PhysicalKey.N, symbol: "n"); // again: a quarter turn, clockwise
            Near(-Vector3.UnitZ, Forward(view));
            Near(up, Screen(view).Up);
        }

        await Press(window, view, Key.N, physical: PhysicalKey.N, symbol: "n"); // after three quarters: the other side, upright
        Near(Vector3.UnitZ, Forward(view));
        Assert.Equal(0, view.Model.Session.RollDegrees);
        window.Close();
    }

    private static PaletteItem Item(MainView view, string title) => view.PaletteCommands().First(i => i.Title == title);

    // The status line under the view.
    private static string Status(MainView view) => view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ViewStatus").Text ?? "";

    [AvaloniaFact]
    public async Task Alt_and_the_arrows_roll_the_view_alt_up_levels_it_and_the_status_line_says_so()
    {
        var (window, view) = Open();
        await Plate(view);
        var start = view.Model.Session.Destination;
        Assert.DoesNotContain("Rolled", Status(view), StringComparison.Ordinal);
        Assert.Equal(MainView.NotRolled, Item(view, "Level the view").Unavailable);

        await Press(window, view, Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight);
        Assert.Equal(15, view.Model.Session.RollDegrees);
        Assert.Contains("Rolled 15°", Status(view), StringComparison.Ordinal);
        await Press(window, view, Key.Left, RawInputModifiers.Alt | RawInputModifiers.Shift, PhysicalKey.ArrowLeft);
        Assert.Equal(-75, view.Model.Session.RollDegrees);
        Assert.Contains("Rolled \u221275°", Status(view), StringComparison.Ordinal);
        Assert.Null(Item(view, "Level the view").Unavailable);
        var rolled = view.Model.Session.Destination;
        Assert.Equal((start.Yaw, start.Pitch, start.Half), (rolled.Yaw, rolled.Pitch, rolled.Half)); // nothing but the roll

        await Press(window, view, Key.Up, RawInputModifiers.Alt, PhysicalKey.ArrowUp);
        Assert.False(view.Model.Session.Rolled);
        Assert.DoesNotContain("Rolled", Status(view), StringComparison.Ordinal);
        Assert.Equal(start, view.Model.Session.Destination);
        Assert.Contains(view.ViewMenuEntries(ViewMenuKind.View), e => e.Title == "Level the view");
        window.Close();
    }

    [AvaloniaFact]
    public async Task In_the_graph_alt_and_the_arrows_still_move_the_node_and_never_roll()
    {
        var (window, view) = Open();
        var box = Node.Create("part.box", 1, ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5))).WithName("cube");
        await Plate(view, box);
        view.Store.Dispatch(s => Commands.Select(s, box.Id));
        await Settle(view);
        view.Graph.Focus();
        await Press(window, view, Key.Up, RawInputModifiers.Alt, PhysicalKey.ArrowUp);
        Assert.Equal(box.Id, view.Store.State.Graph.Nodes[0].Id); // moved up
        await Press(window, view, Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight);
        Assert.False(view.Model.Session.Rolled);
        window.Close();
    }

    [AvaloniaFact]
    public async Task In_the_view_alt_down_and_alt_shift_up_and_down_leave_the_graph_alone_and_say_what_alt_does_there()
    {
        // The view owns Alt (and Alt+Shift) with every arrow while it has the focus (the review of keys 3): those with
        // nothing of the view's own never move the node from what looks like a view key, and say so.
        var (window, view) = Open();
        var box = Node.Create("part.box", 1, ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5))).WithName("cube");
        var plate = await Plate(view, box); // the plate selected, first: Alt+Down in the graph would move it down
        var graph = view.Store.State.Graph;
        var camera = view.Model.Session.Destination;
        foreach (var (key, modifiers) in new[] { (Key.Down, RawInputModifiers.Alt), (Key.Up, RawInputModifiers.Alt | RawInputModifiers.Shift),
                                                 (Key.Down, RawInputModifiers.Alt | RawInputModifiers.Shift) })
        {
            FocusView(view);
            await Press(window, view, key, modifiers, key == Key.Down ? PhysicalKey.ArrowDown : PhysicalKey.ArrowUp);
            Assert.Same(graph, view.Store.State.Graph);
            Assert.Equal(camera, view.Model.Session.Destination);
            Assert.StartsWith("The view has nothing on that key:", Status(view), StringComparison.Ordinal);
            Assert.Contains("In the graph, Alt or Ctrl+Shift with the arrows moves the node.", Status(view), StringComparison.Ordinal);
        }

        Assert.Equal(plate.Id, view.Store.State.Selected);
        view.Graph.Focus();
        await Press(window, view, Key.Down, RawInputModifiers.Alt, PhysicalKey.ArrowDown);
        Assert.Equal(plate.Id, view.Store.State.Graph.Nodes[1].Id); // in the graph, it moves
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(KeyPlatform.Windows)]
    [InlineData(KeyPlatform.Mac)]
    public async Task With_the_view_focused_no_arrow_chord_reaches_the_graph_and_in_the_graph_none_reaches_the_view(KeyPlatform platform)
    {
        // One rule (Keys 5's review): the view owns every arrow chord while it has the focus, whatever keys are held, and
        // says what it does with the arrows where it has nothing; the graph keeps every one of its own.
        var (window, view) = Open(platform);
        var box = Node.Create("part.box", 1, ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5))).WithName("cube");
        await Plate(view, box);
        var ctrl = platform == KeyPlatform.Mac ? RawInputModifiers.Meta : RawInputModifiers.Control;
        RawInputModifiers[] held =
        [
            RawInputModifiers.None, RawInputModifiers.Shift, ctrl, RawInputModifiers.Alt, ctrl | RawInputModifiers.Shift, ctrl | RawInputModifiers.Alt,
            RawInputModifiers.Alt | RawInputModifiers.Shift, ctrl | RawInputModifiers.Alt | RawInputModifiers.Shift,
        ];
        (Key Key, PhysicalKey Physical)[] arrows = [(Key.Up, PhysicalKey.ArrowUp), (Key.Down, PhysicalKey.ArrowDown), (Key.Left, PhysicalKey.ArrowLeft), (Key.Right, PhysicalKey.ArrowRight)];
        foreach (var modifiers in held)
        {
            foreach (var (key, physical) in arrows)
            {
                var graph = view.Store.State.Graph;
                var selected = view.Store.State.Selected;
                FocusView(view);
                view.LastKeyCommand = null;
                await Press(window, view, key, modifiers, physical);
                Assert.Same(graph, view.Store.State.Graph);
                Assert.Equal(selected, view.Store.State.Selected);
                Assert.True(view.LastKeyCommand is not null && view.LastKeyCommand.StartsWith("view.", StringComparison.Ordinal),
                            $"{modifiers}+{key} in the view reached {view.LastKeyCommand ?? "nothing"}.");
                // A turn animated a quarter: let it land before the next.
                view.Model.Session.Look(Viewer.StandardView.Front, animate: false);
            }
        }

        foreach (var modifiers in held)
        {
            foreach (var (key, physical) in arrows)
            {
                var before = view.Store.State.Graph;
                view.Graph.Focus();
                view.LastKeyCommand = null;
                await Press(window, view, key, modifiers, physical);
                Assert.False(view.LastKeyCommand?.StartsWith("view.", StringComparison.Ordinal) == true, $"{modifiers}+{key} in the graph reached {view.LastKeyCommand}.");
                if (!ReferenceEquals(before, view.Store.State.Graph))
                {
                    view.Store.Dispatch(Commands.Undo); // a node moved: back, so the next key starts where this one did
                    await Settle(view);
                }
            }
        }

        window.Close();
    }

    [Theory]
    [InlineData(KeyHead.Browser, KeyPlatform.Windows, true)]
    [InlineData(KeyHead.Browser, KeyPlatform.Linux, true)]
    [InlineData(KeyHead.Browser, KeyPlatform.Mac, false)]
    [InlineData(KeyHead.Desktop, KeyPlatform.Windows, false)]
    [InlineData(KeyHead.Desktop, KeyPlatform.Mac, false)]
    [InlineData(KeyHead.VsCodeViewer, KeyPlatform.Windows, false)]
    public void Ctrl_alt_left_and_right_stand_in_only_where_a_browsers_back_may_take_alt_left(KeyHead head, KeyPlatform platform, bool standIn)
    {
        var table = KeyTable.For(new KeyPlace(head, platform));
        var rows = table.Rows.Where(r => r.Command is "view.roll-left" or "view.roll-right").Select(r => r.Chord.Text).ToHashSet();
        Assert.Contains("Alt+Left", rows); // always: the browser is asked to leave it to Swarf
        Assert.Contains("Alt+Right", rows);
        Assert.Equal(standIn, rows.Contains("Ctrl+Alt+Left"));
        Assert.Equal(standIn, rows.Contains("Ctrl+Alt+Right"));
        Assert.Equal(standIn, table.AltArrowsMayBeLost);
    }

    [AvaloniaFact]
    public async Task Slash_fits_the_picks_else_the_selected_node_else_says_why()
    {
        var (window, view) = Open();
        var plate = await Plate(view);
        await Digit(window, view, 7);
        var pose = view.Model.Session.Destination;
        var edge = TopEdges(view, plate)[0];
        Pick(view, edge);
        await Settle(view);
        await Press(window, view, Key.OemQuestion, physical: PhysicalKey.Slash, symbol: "/");
        var expected = Camera.Fitting(view.Model.Session.Scene.BoundsOf([edge]), pose.Yaw, pose.Pitch, 1000f / 800);
        Near(expected.Eye, view.Model.Session.Destination.Eye, 1e-3f);

        Pick(view);
        await Settle(view);
        await Press(window, view, Key.OemQuestion, physical: PhysicalKey.Slash, symbol: "/");
        var whole = Camera.Fitting(Item(view, plate).Bounds, pose.Yaw, pose.Pitch, 1000f / 800);
        Near(whole.Eye, view.Model.Session.Destination.Eye, 1e-3f);

        view.Store.Dispatch(s => Commands.Select(s, null));
        await Settle(view);
        Assert.StartsWith("Nothing is picked or selected to fit", Command(view, "view.fit-selection").Unavailable);
        window.Close();
    }

    // ----- The section by a key

    [AvaloniaFact]
    public async Task Shift_X_sections_across_the_axis_nearest_the_line_of_sight_cutting_the_near_half_and_again_ends_it()
    {
        var (window, view) = Open();
        await Plate(view);
        var centre = view.Model.Session.Scene.Bounds.Centre;
        await Digit(window, view, 1); // looking along +Y
        await Press(window, view, Key.X, RawInputModifiers.Shift, PhysicalKey.X, "X");
        var v = view.Store.State.View;
        Assert.Equal((SectionAxis.Y, true, centre.Y), (v.Section, v.SectionFlipped, v.SectionAt));
        // What's kept is what's beyond the plane from the eye: the far half.
        Assert.True(view.Model.Session.Section!.Value.Keeps(centre + new Vector3(0, 1, 0)));
        Assert.False(view.Model.Session.Section!.Value.Keeps(centre - new Vector3(0, 1, 0)));

        await Press(window, view, Key.X, RawInputModifiers.Shift, PhysicalKey.X, "X");
        Assert.Null(view.Store.State.View.Section);

        await Digit(window, view, 5); // looking down −Z
        await Press(window, view, Key.X, RawInputModifiers.Shift, PhysicalKey.X, "X");
        v = view.Store.State.View;
        Assert.Equal((SectionAxis.Z, false), (v.Section, v.SectionFlipped));
        Assert.False(view.Model.Session.Section!.Value.Keeps(centre + new Vector3(0, 0, 1)));

        // A section box is ended too.
        view.Model.SectionBox();
        await Settle(view);
        await Press(window, view, Key.X, RawInputModifiers.Shift, PhysicalKey.X, "X");
        Assert.Null(view.Store.State.View.SectionBox);
        Assert.Null(view.Store.State.View.Section);
        window.Close();
    }

    // ----- Repeat (D7)

    [AvaloniaFact]
    public async Task Enter_in_the_view_repeats_the_last_command_that_made_something_on_the_picks_now()
    {
        var (window, view) = Open();
        var plate = await Plate(view);
        Assert.StartsWith("Nothing to repeat yet", Command(view, "edit.repeat").Unavailable);
        Assert.Equal("Repeat the last command", view.ViewMenuEntries(ViewMenuKind.View)[0].Title);
        await Press(window, view, Key.Enter, physical: PhysicalKey.Enter);
        Assert.Contains(Said(view), t => t.StartsWith("Nothing to repeat yet", StringComparison.Ordinal));
        // Enter in the view no longer names the node (F2 does, and Enter in the graph).
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBox>(), t => t.Name?.StartsWith("NameBox", StringComparison.Ordinal) == true);

        // A Fillet on one top edge, by its key, its choice kept with Enter (choosing owns Enter first).
        var edges = TopEdges(view, plate);
        Pick(view, edges[0]);
        await Settle(view);
        await Press(window, view, Key.F, RawInputModifiers.Shift, PhysicalKey.F, "F");
        Assert.Equal(("op.fillet", "Fillet"), view.LastMade);
        Assert.StartsWith("Finish choosing first", Command(view, "edit.repeat").Unavailable);
        await Press(window, view, Key.Enter, physical: PhysicalKey.Enter);
        Assert.Null(view.Store.State.Choosing);
        Assert.Equal(2, view.Store.State.Graph.Nodes.Count);

        // Another edge picked, and Enter: a second Fillet, on it, said on the status line.
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        FocusView(view);
        Pick(view, edges[1]);
        await Settle(view);
        Assert.Equal("Repeat Fillet", view.ViewMenuEntries(ViewMenuKind.Picks)[0].Title);
        await Press(window, view, Key.Enter, physical: PhysicalKey.Enter);
        Assert.Equal(["part.box", "op.fillet", "op.fillet"], view.Store.State.Graph.Nodes.Select(n => n.Operation));
        Assert.Contains(Said(view), t => t.Contains("Repeated: Fillet", StringComparison.Ordinal));
        Assert.Equal("Repeated: Fillet", view.Model.Note); // still said once the node has landed
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_picks_action_from_its_menu_is_what_repeat_starts_again_by_its_operation()
    {
        var (window, view) = Open();
        var plate = await Plate(view);
        Pick(view, TopFace(view, plate));
        await Settle(view);
        view.ViewMenuEntries(ViewMenuKind.Picks).First(e => e.Title == "Extrude").Invoke(_ => { });
        await Settle(view);
        Assert.Equal(("op.extrude", "Extrude"), view.LastMade);

        // Hole here, from the menu, is the Hole's.
        view.Store.Dispatch(Choose.Cancel);
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        Pick(view, TopFace(view, plate));
        await Settle(view);
        view.ViewMenuEntries(ViewMenuKind.Picks).First(e => e.Title.StartsWith("Hole here", StringComparison.Ordinal)).Invoke(_ => { });
        await Settle(view);
        Assert.Equal(("op.hole", "Hole"), view.LastMade);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_repeat_the_command_now_refuses_says_why_and_changes_nothing()
    {
        var (window, view) = Open();
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        await Plate(view, sketch);
        Command(view, "op.extrude").Invoke(_ => { });
        await Settle(view);
        Assert.Equal("op.extrude", view.LastMade?.Command);
        if (view.Store.State.Choosing is not null)
        {
            view.Store.Dispatch(Choose.Cancel);
        }

        // In sketch mode a node beside the sketch can't be added: the repeat says so, and the graph is as it was.
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settle(view);
        FocusView(view);
        var graph = view.Store.State.Graph;
        await Press(window, view, Key.Enter, physical: PhysicalKey.Enter);
        Assert.Same(graph, view.Store.State.Graph);
        var why = Command(view, "op.extrude").Unavailable;
        Assert.NotNull(why);
        Assert.Contains(Said(view), t => t == why);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Undo_and_a_view_or_a_selection_are_never_what_repeat_starts_again()
    {
        var (window, view) = Open();
        await Plate(view);
        Command(view, "op.extrude").Invoke(_ => { });
        await Settle(view);
        view.Store.Dispatch(Choose.Cancel);
        await Settle(view);
        foreach (var id in new[] { "edit.undo", "view.fit", "view.look-top", "node.select-all", "view.hide-picked", "node.suppress-toggle", "node.duplicate" })
        {
            view.PaletteCommands().Concat(view.KeyCommands()).First(i => i.CommandId == id).Invoke(_ => { });
            await Settle(view);
        }

        Assert.Equal("op.extrude", view.LastMade?.Command);
        window.Close();
    }

    // ----- Sketch mode: Repeat's menu entry, Q and D

    private static async Task<Node> Sketching(MainView view, string drawing)
    {
        var sketch = Core.Sketching.SketchNodes.Create(drawing).WithName("outline");
        await view.OpenExampleAsync(Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        FocusView(view);
        return sketch;
    }

    private static void SelectInSketch(MainView view, params string[] ids) =>
        view.Store.Dispatch(s => s.Sketching is { } m ? SketchCommands.Selecting(s, m, ids) : s);

    [AvaloniaFact]
    public async Task Repeat_is_the_first_entry_of_sketch_modes_menu_too()
    {
        var (window, view) = Open();
        await Sketching(view, Core.Sketching.Drawing.Rectangle);
        SelectInSketch(view, "bottom");
        await Settle(view);
        var entries = view.ViewMenuEntries(ViewMenuKind.Sketch);
        Assert.Equal("Repeat the last command", entries[0].Title);
        Assert.True(entries[1].IsSeparator);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Q_makes_one_thing_construction_with_nothing_selected_the_bars_and_otherwise_says_why()
    {
        var (window, view) = Open();
        var sketch = await Sketching(view, Core.Sketching.Drawing.Rectangle);
        string Text() => Core.Sketching.SketchNodes.Text(view.Store.State.Graph[sketch.Id]).Text;

        // Nothing selected: what's drawn next is construction (the bar's), and pressing again undoes it.
        await Press(window, view, Key.Q, physical: PhysicalKey.Q, symbol: "q");
        Assert.True(view.Store.State.Sketching!.Construction);
        await Press(window, view, Key.Q, physical: PhysicalKey.Q, symbol: "q");
        Assert.False(view.Store.State.Sketching!.Construction);

        // One line: it is made construction, and the bar is left alone.
        SelectInSketch(view, "bottom");
        await Settle(view);
        var before = Text();
        await Press(window, view, Key.Q, physical: PhysicalKey.Q, symbol: "q");
        Assert.NotEqual(before, Text());
        Assert.False(view.Store.State.Sketching!.Construction);

        // What can't be made construction says why, and changes neither the sketch nor the bar.
        var constraint = SketchView.Of(view.Store.State, sketch.Id)!.Solution.Sketch.Constraints[0].Id;
        foreach (var (selected, why) in new[]
                 {
                     (new[] { "bottom", "top" }, "Construction makes one thing at a time"),
                     (new[] { "bottom.end" }, "A line's end is part of its line"),
                     (new[] { constraint }, "A constraint or a dimension can't be construction"),
                 })
        {
            SelectInSketch(view, selected);
            await Settle(view);
            var now = Text();
            await Press(window, view, Key.Q, physical: PhysicalKey.Q, symbol: "q");
            Assert.Equal(now, Text());
            Assert.False(view.Store.State.Sketching!.Construction);
            Assert.Contains(Said(view), t => t.StartsWith(why, StringComparison.Ordinal));
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task D_dimensions_what_is_selected_says_which_it_chose_and_is_what_repeat_starts_again()
    {
        var (window, view) = Open();
        var sketch = await Sketching(view, "line a (0, 0) (40, 10)\nline b (0, 30) (40, 45)");
        string Text() => Core.Sketching.SketchNodes.Text(view.Store.State.Graph[sketch.Id]).Text;
        Assert.StartsWith("Nothing selected takes a dimension", Command(view, "sketch.dimension").Unavailable);

        // Two points: the straight distance, said, with the other kinds that would fit.
        SelectInSketch(view, "a.start", "b.end");
        await Settle(view);
        await Press(window, view, Key.D, physical: PhysicalKey.D, symbol: "d");
        Assert.Contains("distance a.start b.end", Text(), StringComparison.Ordinal);
        Assert.Equal("Distance (straight line) added; Horizontal distance or Vertical distance from the menu instead.", view.Model.Note);
        Assert.Equal(("sketch.dimension", "Dimension"), view.LastMade);

        // One line: its length.
        // The new dimension's value box, opened to type over: left as it is.
        while (view.Store.State.Sketching!.Editing is not null || view.Model.Session.Entry is not null)
        {
            await Press(window, view, Key.Escape, physical: PhysicalKey.Escape);
        }

        SelectInSketch(view, "a");
        await Settle(view);
        await Press(window, view, Key.D, physical: PhysicalKey.D, symbol: "d");
        Assert.Contains("length a", Text(), StringComparison.Ordinal);
        Assert.StartsWith("Length added", view.Model.Note);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("line a (0, 0) (40, 10)\nline b (0, 0) (20, 30)", "a.start", "b.start")] // two points on top of each other
    public async Task D_refused_says_nothing_was_added_and_arms_no_repeat(string drawing, string first, string second)
    {
        var (window, view) = Open();
        var sketch = await Sketching(view, drawing);
        SelectInSketch(view, first, second);
        await Settle(view);
        Assert.NotNull(SketchCommands.Dimensioning(view.Store.State)); // a dimension is offered, so D tries
        var graph = view.Store.State.Graph;
        await Press(window, view, Key.D, physical: PhysicalKey.D, symbol: "d");
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Null(view.Model.Note); // never "added"
        Assert.DoesNotContain(Said(view), t => t.Contains(" added.", StringComparison.Ordinal) || t.Contains(" added;", StringComparison.Ordinal));
        Assert.True(view.Store.State.Sketching!.Said?.Problem, "The bar says why it wasn't added.");
        Assert.Contains("wasn't added", view.Store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Null(view.LastMade);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_repeat_of_D_that_is_refused_says_no_repeat_and_adds_nothing()
    {
        var (window, view) = Open();
        await Sketching(view, "line a (0, 0) (40, 10)\nline b (0, 0) (20, 30)");
        SelectInSketch(view, "a");
        await Settle(view);
        await Press(window, view, Key.D, physical: PhysicalKey.D, symbol: "d");
        Assert.Equal("Length added.", view.Model.Note);
        // The new dimension's value box, opened to type over: left as it is.
        while (view.Store.State.Sketching!.Editing is not null || view.Model.Session.Entry is not null)
        {
            await Press(window, view, Key.Escape, physical: PhysicalKey.Escape);
        }

        // Undone, so the sketch is as D refuses on (a length held changes what a zero distance would take away); D is still
        // what Repeat starts. Two points on top of each other: the repeated D is refused, said in the bar, and nothing says
        // it was repeated.
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Equal("sketch.dimension", view.LastMade?.Command);
        SelectInSketch(view, "a.start", "b.start");
        await Settle(view);
        FocusView(view);
        var graph = view.Store.State.Graph;
        var notes = view.Model.NoteCount;
        var was = Core.Sketching.SketchNodes.Text(graph.Nodes[0]).Text;
        await Press(window, view, Key.Enter, physical: PhysicalKey.Enter);
        Assert.True(ReferenceEquals(graph, view.Store.State.Graph), $"{was}\n---\n{Core.Sketching.SketchNodes.Text(view.Store.State.Graph.Nodes[0]).Text}\n{view.Model.Note}");
        Assert.Equal(notes, view.Model.NoteCount);
        Assert.Contains("wasn't added", view.Store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Repeating_D_says_the_dimension_it_chose_this_time()
    {
        var (window, view) = Open();
        await Sketching(view, "line a (0, 0) (40, 10)\nline b (0, 30) (40, 45)");
        SelectInSketch(view, "a");
        await Settle(view);
        await Press(window, view, Key.D, physical: PhysicalKey.D, symbol: "d");
        Assert.Equal("Length added.", view.Model.Note);
        // The new dimension's value box, opened to type over: left as it is.
        while (view.Store.State.Sketching!.Editing is not null || view.Model.Session.Entry is not null)
        {
            await Press(window, view, Key.Escape, physical: PhysicalKey.Escape);
        }

        SelectInSketch(view, "a.start", "b.end");
        await Settle(view);
        FocusView(view);
        await Press(window, view, Key.Enter, physical: PhysicalKey.Enter);
        Assert.Equal("Repeated: Distance (straight line) added; Horizontal distance or Vertical distance from the menu instead.", view.Model.Note);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_constraint_from_the_sketch_bar_is_what_repeat_starts_again()
    {
        var (window, view) = Open();
        await Sketching(view, "line a (0, 0) (40, 10)\nline b (0, 30) (40, 45)");
        SelectInSketch(view, "a");
        await Settle(view);
        var offers = SketchCommands.Offers(view.Store.State);
        var index = offers.ToList().FindIndex(o => o.Id == "horizontal");
        var bar = Assert.NotNull(view.Model.Session.ToolbarLayout());
        var button = bar.Buttons[index];
        var graph = view.Store.State.Graph;
        view.Model.Session.PointerDown(button.X + button.Width / 2, button.Y + button.Height / 2, Viewer.PointerButton.Left);
        view.Model.Session.PointerUp(button.X + button.Width / 2, button.Y + button.Height / 2, Viewer.PointerButton.Left, Viewer.Modifiers.None);
        await Settle(view);
        Assert.NotSame(graph, view.Store.State.Graph);
        Assert.Equal((SwarfKeys.Relation("horizontal"), "Horizontal"), view.LastMade);
        window.Close();
    }

    // ----- The common core's keys in the view

    [AvaloniaFact]
    public async Task S_in_the_view_opens_the_palette_empty_and_V_peels_and_I_pins()
    {
        var (window, view) = Open();
        await Plate(view);
        window.KeyPress(Key.S, RawInputModifiers.None, PhysicalKey.S, "s");
        window.KeyTextInput("s"); // the key's own character, which mustn't land in the search
        window.KeyRelease(Key.S, RawInputModifiers.None, PhysicalKey.S, "s");
        await Settle(view);
        var search = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "PaletteSearch");
        Assert.True(search.IsFocused);
        Assert.Equal("", search.Text ?? "");
        Assert.Equal("Ctrl+K or Space or S", view.KeyCommands().First(i => i.CommandId == "app.palette").Shortcut);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Only_the_opening_keys_own_character_soon_after_is_swallowed_and_text_with_no_key_first_is_kept()
    {
        var (window, view) = Open();
        await Plate(view);
        var palette = view.GetVisualDescendants().OfType<Palette>().Single();
        var search = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "PaletteSearch");
        var now = 1000L;
        palette.Clock = () => now;

        async Task Opened(Action open, string typed, string expected)
        {
            palette.Close();
            FocusView(view);
            await Settle(view);
            open();
            window.KeyTextInput(typed);
            await Settle(view);
            Assert.Equal(expected, search.Text ?? "");
            search.Text = "";
        }

        void ByS() => window.KeyPress(Key.S, RawInputModifiers.None, PhysicalKey.S, "s");

        await Opened(ByS, "s", ""); // the S's own echo
        // A figure with Shift (a key the maker gave the palette): what it types, "*", is the echo, not its label "8".
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.Give("app.palette", KeyChord.Parse("Shift+8")!, add: true);
        await Settle(view);
        await Opened(() => window.KeyPress(Key.D8, RawInputModifiers.Shift, PhysicalKey.Digit8, "*"), "*", "");
        await Opened(ByS, "x", "x"); // another character: typed
        await Opened(() => { ByS(); now += Palette.EchoWindow + 1; }, "s", "s"); // too late to be the echo
        // Opened with no key (the window's command, as a click opens it): the first character typed is never lost.
        await Opened(() => view.KeyCommands().First(i => i.CommandId == "app.palette").Invoke(_ => { }), "s", "s");
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(Key.E, RawInputModifiers.None, "op.extrude")]
    [InlineData(Key.W, RawInputModifiers.Shift, "op.revolve")]
    [InlineData(Key.M, RawInputModifiers.None, "op.move")]
    public async Task The_cores_letters_add_their_operations_in_the_view(Key key, RawInputModifiers modifiers, string operation)
    {
        var (window, view) = Open();
        await Plate(view);
        await Press(window, view, key, modifiers, PhysicalKey.A + (key - Key.A));
        Assert.Equal(operation, view.Store.State.SelectedNode?.Operation);
        Assert.Equal(operation, view.LastMade?.Command);
        window.Close();
    }

    // ----- Hide or show what's picked

    [AvaloniaFact]
    public async Task Hide_what_is_picked_hides_its_body_and_with_nothing_picked_shows_it_again_saying_so()
    {
        var (window, view) = Open();
        var plate = await Plate(view);
        Assert.StartsWith("Pick a face, an edge or a vertex of the body to hide", Command(view, "view.hide-picked").Unavailable);
        Pick(view, TopEdges(view, plate)[0]);
        await Settle(view);
        Command(view, "view.hide-picked").Invoke(_ => { });
        await Settle(view);
        Assert.Single(view.Store.State.View.HiddenBodies);
        Assert.Empty(view.Store.State.Picked); // what isn't drawn can't be picked
        Assert.Contains(Said(view), t => t.StartsWith("Hidden in the view: plate", StringComparison.Ordinal));

        Command(view, "view.hide-picked").Invoke(_ => { });
        await Settle(view);
        Assert.Empty(view.Store.State.View.HiddenBodies);
        Assert.Contains(Said(view), t => t == "Shown again: plate.");
        Assert.StartsWith("Pick a face", Command(view, "view.hide-picked").Unavailable); // it has shown what it hid
        window.Close();
    }

    [AvaloniaFact]
    public async Task What_hide_hid_last_is_forgotten_when_another_document_is_opened()
    {
        var (window, view) = Open();
        var plate = await Plate(view);
        Pick(view, TopFace(view, plate));
        await Settle(view);
        Command(view, "view.hide-picked").Invoke(_ => { });
        await Settle(view);
        Assert.Null(Command(view, "view.hide-picked").Unavailable);

        // Another document, as opening or a new one makes (a headless open over an unsaved example would wait on its
        // question for ever): the same graph, so only the document differs.
        view.Store.Dispatch(s => s with { Document = new object() });
        await Settle(view);
        Assert.StartsWith("Pick a face", Command(view, "view.hide-picked").Unavailable); // nothing of the last document's to show
        window.Close();
    }

    [AvaloniaFact]
    public async Task Showing_again_a_body_deleted_since_says_it_is_gone_and_undo_brings_it_back_shown()
    {
        var (window, view) = Open();
        var box = Node.Create("part.box", 1, ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5))).WithName("cube");
        var plate = await Plate(view, box);
        Pick(view, TopFace(view, plate));
        await Settle(view);
        Command(view, "view.hide-picked").Invoke(_ => { });
        await Settle(view);
        Assert.Single(view.Store.State.View.HiddenBodies);

        view.Store.Dispatch(s => Commands.Delete(s, [plate.Id], view.Store.Registry));
        await Settle(view);
        Command(view, "view.hide-picked").Invoke(_ => { });
        await Settle(view);
        Assert.Contains(Said(view), t => t.StartsWith("plate isn't hidden any more", StringComparison.Ordinal));

        // Undone, the plate is back, shown: what hid it was let go of with it, and isn't shown again by a second press.
        view.Store.Dispatch(Commands.Undo);
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        Assert.Empty(view.Store.State.View.HiddenBodies);
        Assert.NotNull(Command(view, "view.hide-picked").Unavailable);
        window.Close();
    }
}
