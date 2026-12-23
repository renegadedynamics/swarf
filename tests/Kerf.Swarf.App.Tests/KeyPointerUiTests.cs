using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The keyboard pointer in the app, by real key presses alone (pick by keys, piece B; C15, C26): K brings it out, the
/// arrows move it while every other arrow chord keeps its meaning, Enter clicks and B boxes, L lists, and each reaches the
/// state the mouse reaches at the same pixels, in a twin window driven by the mouse; Esc's order, Esc then Enter keeping
/// the choice, the status line's words, and what a screen reader hears of a hover moved by a key (and never by the mouse).
/// </summary>
public sealed class KeyPointerUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // A clock that moves only when the test moves it: a double-click's timing, and a held key's, are the test's.
    private sealed class StillTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan by) => _ticks += by.Ticks;
    }

    private static (Window Window, MainView View) Open(string? keys = null, bool letters = true, TimeProvider? time = null, KeyPlatform? platform = null)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles(), time) { Platform = platform ?? KeyPlatform.Windows };
        var kept = new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        if (keys is not null)
        {
            kept.Set(KeyTable.SetPreference, keys);
        }

        if (!letters)
        {
            kept.Set(KeyTable.SingleLettersPreference, "off");
        }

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

    // A plate, 40 by 20 by 5, selected and shown in a view of a real size, the 3D view focused.
    // The twin is opened on the same node, so the two windows' picks name the same item.
    private static async Task<(Window Window, MainView View, Node Plate)> Plate(string? keys = null, bool letters = true, Node? same = null,
        TimeProvider? time = null, KeyPlatform? platform = null)
    {
        var (window, view) = Open(keys, letters, time, platform);
        var plate = same ?? Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        await view.OpenExampleAsync(Graph.Of(plate), "Example");
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        FocusView(view);
        await Settle(view);
        return (window, view, plate);
    }

    private static void FocusView(MainView view) => view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single().Focus();

    private static PhysicalKey Physical(Key key) => key switch
    {
        Key.Left => PhysicalKey.ArrowLeft, Key.Right => PhysicalKey.ArrowRight, Key.Up => PhysicalKey.ArrowUp, Key.Down => PhysicalKey.ArrowDown,
        Key.Enter => PhysicalKey.Enter, Key.Escape => PhysicalKey.Escape, Key.Home => PhysicalKey.Home, Key.End => PhysicalKey.End,
        >= Key.A and <= Key.Z => PhysicalKey.A + (key - Key.A),
        _ => PhysicalKey.None,
    };

    // A key pressed and let go, as a hand does it.
    private static async Task Press(Window window, MainView view, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var symbol = key is >= Key.A and <= Key.Z ? ((char)('a' + (key - Key.A))).ToString() : null;
        window.KeyPress(key, modifiers, Physical(key), symbol);
        window.KeyRelease(key, modifiers, Physical(key), symbol);
        await Settle(view);
    }

    // The keyboard pointer walked by the arrows, one press at a time, to within a step of a pixel.
    private static async Task Walk(Window window, MainView view, Vector2 to)
    {
        var s = view.Model.Session;
        for (var guard = 0; guard < 300; guard++)
        {
            var at = s.PointerAt!.Value;
            var (dx, dy) = (to.X - at.X, to.Y - at.Y);
            if (Math.Abs(dx) < ViewerSession.PointerStep && Math.Abs(dy) < ViewerSession.PointerStep)
            {
                return;
            }

            await Press(window, view, Math.Abs(dx) >= Math.Abs(dy) ? dx < 0 ? Key.Left : Key.Right : dy < 0 ? Key.Up : Key.Down);
        }

        Assert.Fail($"The pointer never got there: at {s.PointerAt}, for {to}; focus on {TopLevel.GetTopLevel(view)?.FocusManager?.GetFocusedElement()?.GetType().Name}, handle {view.Model.HasActiveHandle}, out {s.KeyPointer}, stack {s.StackOpen}, size {s.Width}x{s.Height}, last {view.LastKeyCommand}, boxing {s.KeyBoxing}.");
    }

    private static Vector2 At(MainView view, Vector3 p) => view.Model.Session.Camera.Project(p, view.Model.Session.Width, view.Model.Session.Height)!.Value;

    private static string Status(MainView view) => view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").First(t => t.Contains(" · lengths in", StringComparison.Ordinal));

    // The mouse's click at a pixel of the twin's view, with keys held.
    private static async Task Click(MainView view, (double X, double Y) at, Modifiers keys = Modifiers.None)
    {
        var s = view.Model.Session;
        s.PointerMove(at.X, at.Y, keys);
        s.PointerDown(at.X, at.Y, PointerButton.Left, keys);
        s.PointerUp(at.X, at.Y, PointerButton.Left, keys);
        await Settle(view);
    }

    private static IEnumerable<ElementRef> Picks(MainView view) => PickList.Ordered(view.Store.State.Picked) ?? [.. view.Store.State.Picked];

    [AvaloniaFact]
    public async Task K_brings_the_pointer_out_and_the_arrows_move_it_where_they_turned_the_view_and_Esc_puts_it_away()
    {
        var (window, view, _) = await Plate();
        var s = view.Model.Session;
        await Press(window, view, Key.K);
        Assert.True(s.KeyPointer);
        Assert.StartsWith("Keyboard pointer: the arrows move it", Status(view), StringComparison.Ordinal);
        Assert.Contains("B draws a box", Status(view), StringComparison.Ordinal);

        var pose = s.Destination;
        var at = s.PointerAt!.Value;
        await Press(window, view, Key.Right);
        Assert.Equal(pose, s.Destination);
        Assert.Equal(at.X + ViewerSession.PointerStep, s.PointerAt!.Value.X);

        // A key held: its repeats (a key-down with no key-up between) speed it up.
        var before = s.PointerAt!.Value.X;
        for (var i = 0; i < 9; i++)
        {
            window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        }

        window.KeyRelease(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        await Settle(view);
        Assert.Equal(before - (4 * 8 + 4 * 16 + 32), s.PointerAt!.Value.X);

        // Every other arrow chord keeps its settled meaning, the pointer keeping its pixel.
        var pixel = s.PointerAt!.Value;
        await Press(window, view, Key.Right, RawInputModifiers.Shift);
        Assert.NotEqual(pose, s.Destination); // turned 90°
        pose = s.Destination;
        await Press(window, view, Key.Right, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.NotEqual(pose.Eye, s.Destination.Eye); // panned
        pose = s.Destination;
        await Press(window, view, Key.Right, RawInputModifiers.Alt);
        Assert.NotEqual(pose.Roll, s.Destination.Roll); // rolled
        Assert.Equal(pixel, s.PointerAt);

        // Esc puts it away, and the arrows turn the view again; K, too, toggles it.
        await Press(window, view, Key.Escape);
        Assert.False(s.KeyPointer);
        Assert.DoesNotContain("Keyboard pointer", Status(view), StringComparison.Ordinal);
        pose = s.Destination;
        await Press(window, view, Key.Right);
        Assert.NotEqual(pose, s.Destination);
        await Press(window, view, Key.K);
        await Press(window, view, Key.K);
        Assert.False(s.KeyPointer);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Enter_and_Shift_Enter_pick_what_the_mouses_click_and_Shift_click_pick_at_the_same_pixels()
    {
        // Every key first, in the window with the pointer, each pick's state kept; then the twin, by the mouse at the same
        // pixels, each click checked against what its key did. (A click in the twin takes the keyboard's focus to it, which
        // would put the pointer away, so the twin goes second.)
        var (window, view, plate) = await Plate();
        var clock = new StillTime();
        var (window2, twin, _) = await Plate(same: plate, time: clock);
        FocusView(view); // the twin's window, shown second, took the focus
        await Settle(view);
        await Press(window, view, Key.K);
        var item = view.Model.Session.Scene.Find(plate.Id.Value)!;
        await Walk(window, view, At(view, new Vector3(item.Bounds.Centre.X, item.Bounds.Centre.Y, item.Bounds.Max.Z)));
        var face = view.Model.Session.PointerAt!.Value;
        var byKeys = new List<ElementRef[]>();
        await Press(window, view, Key.Enter);
        byKeys.Add([.. Picks(view)]);

        // An edge added with Shift+Enter, as with Shift and a click.
        await Walk(window, view, At(view, new Vector3(item.Bounds.Centre.X, item.Bounds.Min.Y, item.Bounds.Max.Z)));
        await Press(window, view, Key.J); // onto the nearest thing there
        var there = view.Model.Session.PointerAt!.Value;
        await Press(window, view, Key.Enter, RawInputModifiers.Shift);
        byKeys.Add([.. Picks(view)]);

        // Two quick Enters are two clicks, never a double-click: the view never turns to face what's under the pointer.
        var pose = view.Model.Session.Destination;
        await Press(window, view, Key.Enter);
        byKeys.Add([.. Picks(view)]);
        await Press(window, view, Key.Enter);
        byKeys.Add([.. Picks(view)]);
        Assert.Equal(pose, view.Model.Session.Destination);
        Assert.Single(byKeys[0]);
        Assert.Equal(2, byKeys[1].Length);

        // The mouse, a second apart on the twin's own clock, so no two clicks are a double-click either.
        var byMouse = new List<ElementRef[]>();
        foreach (var (at, keys) in new[] { (face, Modifiers.None), (there, Modifiers.Shift), (there, Modifiers.None), (there, Modifiers.None) })
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            await Click(twin, at, keys);
            byMouse.Add([.. Picks(twin)]);
        }

        Assert.Equal(byMouse, byKeys);
        window.Close();
        window2.Close();
    }

    [AvaloniaTheory]
    [InlineData(RawInputModifiers.None, Modifiers.None, true)]
    [InlineData(RawInputModifiers.None, Modifiers.None, false)]
    [InlineData(RawInputModifiers.Shift, Modifiers.Shift, true)]
    [InlineData(RawInputModifiers.Control, Modifiers.Control, false)]
    public async Task A_box_by_keys_picks_what_the_mouses_box_picks_from_the_same_corners(RawInputModifiers held, Modifiers mouse, bool rightwards)
    {
        var (window, view, plate) = await Plate();
        var (window2, twin, _) = await Plate(same: plate);
        FocusView(view); // the twin's window, shown second, took the focus
        await Settle(view);
        // A face picked first, so adding, toggling and replacing differ.
        var item = view.Model.Session.Scene.Find(plate.Id.Value)!;
        var top = new ElementRef(item.Id, ElementKind.Face, Enumerable.Range(0, item.FaceCount).First(f => item.BoundsOf(ElementKind.Face, f).Min.Z > item.Bounds.Max.Z - 1e-4f));
        foreach (var v in new[] { view, twin })
        {
            v.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef> { top }));
        }

        await Settle(view);
        await Settle(twin);
        var corner = At(view, item.Bounds.Min with { Z = item.Bounds.Max.Z });
        var start = rightwards ? new Vector2(corner.X - 30, corner.Y - 120) : new Vector2(corner.X + 400, corner.Y - 120);
        view.Model.Session.PointerMove(start.X, start.Y);
        await Press(window, view, Key.K);
        var from = view.Model.Session.PointerAt!.Value;
        await Press(window, view, Key.B);
        Assert.True(view.Model.Session.KeyBoxing);
        Assert.Contains("Box from the keyboard pointer", Status(view), StringComparison.Ordinal);
        await Walk(window, view, rightwards ? new Vector2(start.X + 300, start.Y + 200) : new Vector2(start.X - 300, start.Y + 200));
        var to = view.Model.Session.PointerAt!.Value;
        await Press(window, view, Key.Enter, held);
        Assert.False(view.Model.Session.KeyBoxing);

        var t = twin.Model.Session;
        t.PointerMove(from.X, from.Y, mouse);
        t.PointerDown(from.X, from.Y, PointerButton.Left, mouse);
        t.PointerMove(to.X, to.Y, mouse);
        t.PointerUp(to.X, to.Y, PointerButton.Left, mouse);
        await Settle(twin);
        Assert.Equal(Picks(twin), Picks(view));
        Assert.NotEqual([top], Picks(view));
        window.Close();
        window2.Close();
    }

    [AvaloniaFact]
    public async Task L_lists_what_is_under_the_pointer_and_Down_and_Enter_pick_as_the_mouse_on_its_second_row()
    {
        var (window, view, plate) = await Plate();
        var (window2, twin, _) = await Plate(same: plate);
        FocusView(view); // the twin's window, shown second, took the focus
        await Settle(view);
        await Press(window, view, Key.K);
        var item = view.Model.Session.Scene.Find(plate.Id.Value)!;
        await Walk(window, view, At(view, new Vector3(item.Bounds.Centre.X, item.Bounds.Centre.Y, item.Bounds.Max.Z)));
        var at = view.Model.Session.PointerAt!.Value;
        await Press(window, view, Key.L);
        Assert.True(view.Model.Session.StackOpen);
        var pose = view.Model.Session.Destination;
        await Press(window, view, Key.Down);
        await Press(window, view, Key.Home); // the list's, not the isometric view
        await Press(window, view, Key.Down);
        Assert.Equal(pose, view.Model.Session.Destination);
        Assert.Equal(1, view.Model.Session.StackStepped);
        await Press(window, view, Key.Enter);
        Assert.False(view.Model.Session.StackOpen);

        // The mouse: Alt and the wheel open it there and step to the second entry, and a click on that row picks it.
        var t = twin.Model.Session;
        t.PointerMove(at.X, at.Y);
        t.Wheel(at.X, at.Y, 1, Modifiers.Alt);
        t.Wheel(at.X, at.Y, -1, Modifiers.Alt);
        var row = t.StackLayout()!.Value.Rows[1];
        t.PointerDown(row.X + row.Width / 2, row.Y + row.Height / 2, PointerButton.Left);
        t.PointerUp(row.X + row.Width / 2, row.Y + row.Height / 2, PointerButton.Left, Modifiers.None);
        await Settle(twin);
        Assert.Single(Picks(view));
        Assert.Equal(Picks(twin), Picks(view));
        window.Close();
        window2.Close();
    }

    [AvaloniaFact]
    public async Task While_choosing_Enter_clicks_at_the_pointer_and_Esc_then_Enter_keeps_the_choice_as_the_status_line_says()
    {
        var (window, view, plate) = await Plate();
        view.PaletteCommands().Single(i => i.Id == "op.fillet").Run();
        await Settle(view);
        Assert.NotNull(view.Store.State.Choosing);
        FocusView(view);
        await Press(window, view, Key.K);
        Assert.Contains("Enter clicks at the pointer; Esc, then Enter, keeps the choice", Status(view), StringComparison.Ordinal);

        // An edge chosen by the pointer: J onto the nearest edge (the filter while choosing edges is edges), Enter.
        await Press(window, view, Key.J);
        await Press(window, view, Key.Enter);
        Assert.NotNull(view.Store.State.Choosing); // Enter clicked; the choice goes on
        Assert.Single(view.Store.State.Picked);

        // Esc puts the pointer away (choosing kept), then Enter keeps the choice.
        await Press(window, view, Key.Escape);
        Assert.False(view.Model.Session.KeyPointer);
        Assert.NotNull(view.Store.State.Choosing);
        await Press(window, view, Key.Enter);
        Assert.Null(view.Store.State.Choosing);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Esc_drops_a_box_first_then_puts_the_pointer_away_then_lets_go_of_the_picks()
    {
        var (window, view, _) = await Plate();
        await Press(window, view, Key.K);
        await Press(window, view, Key.Enter); // a face picked, at the middle
        Assert.NotEmpty(view.Store.State.Picked);
        await Walk(window, view, new System.Numerics.Vector2(60, 400)); // off the toolbar beside the pick, onto empty space
        await Press(window, view, Key.B);
        Assert.True(view.Model.Session.KeyBoxing);
        await Press(window, view, Key.Escape);
        Assert.False(view.Model.Session.KeyBoxing);
        Assert.True(view.Model.Session.KeyPointer);
        await Press(window, view, Key.Escape);
        Assert.False(view.Model.Session.KeyPointer);
        Assert.NotEmpty(view.Store.State.Picked);
        await Press(window, view, Key.Escape);
        Assert.Empty(view.Store.State.Picked);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_hover_moved_by_a_key_is_heard_once_where_it_lands_and_one_moved_by_the_mouse_never()
    {
        var (window, view, plate) = await Plate();
        var heard = new List<string>();
        view.Announcer.Announced += (words, _) => heard.Add(words);
        var s = view.Model.Session;

        // The mouse passing over the model: nothing heard.
        s.PointerMove(500, 400);
        s.PointerMove(10, 10);
        s.PointerMove(500, 400);
        await Settle(view);
        Assert.DoesNotContain(heard, h => h.StartsWith("Pointer", StringComparison.Ordinal));

        await Press(window, view, Key.K);
        Assert.Contains(heard, h => h.StartsWith("Keyboard pointer out, on face", StringComparison.Ordinal));
        var count = heard.Count;
        await Press(window, view, Key.Right); // still on the same face: nothing new
        Assert.Equal(count, heard.Count);

        // A jump is heard once, for where it lands, never for the places it passed over.
        heard.Clear();
        await Press(window, view, Key.J);
        var landed = s.Hover.Top!.Value.Element;
        Assert.StartsWith($"Pointer on {landed.Kind.ToString().ToLowerInvariant()} {landed.Index}: ", Assert.Single(heard, h => h.StartsWith("Pointer", StringComparison.Ordinal)), StringComparison.Ordinal);
        window.Close();
    }

    // The palette opened by a key, a search typed, Enter: the way a maker reaches a command.
    private static async Task Palette(Window window, MainView view, string search)
    {
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, "k");
        window.KeyRelease(Key.K, RawInputModifiers.Control, PhysicalKey.K, "k");
        await Settle(view);
        Assert.True(view.GetVisualDescendants().OfType<Palette>().Single().IsOpen);
        window.KeyTextInput(search);
        await Settle(view);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
    }

    private static IInputElement? Focused(MainView view) => TopLevel.GetTopLevel(view)?.FocusManager?.GetFocusedElement();

    [AvaloniaFact]
    public async Task With_single_letter_keys_off_the_real_palette_brings_the_pointer_out_with_its_keys_alive_and_boxes_and_jumps()
    {
        var (window, view, _) = await Plate(letters: false);
        var s = view.Model.Session;
        await Press(window, view, Key.K);
        Assert.False(s.KeyPointer); // one character, off

        await Palette(window, view, "Pick with the keyboard");
        Assert.True(s.KeyPointer);
        Assert.True(view.Model.IsSurface(Focused(view)), $"focus on {Focused(view)?.GetType().Name}");
        var at = s.PointerAt;
        await Press(window, view, Key.Down);
        Assert.NotEqual(at, s.PointerAt); // the arrows move it, as the status line says

        // The box and the jump by the palette, opened over the view: the pointer stays out, and its keys still act.
        await Press(window, view, Key.B);
        Assert.False(s.KeyBoxing);
        await Palette(window, view, "Box from the keyboard pointer");
        Assert.True(s.KeyPointer);
        Assert.True(s.KeyBoxing);
        at = s.PointerAt;
        await Press(window, view, Key.Left);
        Assert.NotEqual(at, s.PointerAt);
        await Press(window, view, Key.Escape);
        Assert.False(s.KeyBoxing);
        at = s.PointerAt;
        await Palette(window, view, "Jump the keyboard pointer");
        Assert.True(s.KeyPointer);
        Assert.NotEqual(at, s.PointerAt);
        Assert.True(view.Model.IsSurface(Focused(view)));

        // The palette closed by Escape gives the focus back to the view it was opened over, the pointer still out.
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, "k");
        await Settle(view);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(view);
        Assert.True(view.Model.IsSurface(Focused(view)));
        Assert.True(s.KeyPointer);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_palette_command_gives_the_focus_back_to_where_it_was_unless_it_moved_it_itself()
    {
        var (window, view, _) = await Plate();
        view.Graph.Focus();
        await Settle(view);
        await Palette(window, view, "Fit the model in the view");
        Assert.Same(view.Graph, Focused(view)); // back to the graph it was opened from

        FocusView(view);
        await Palette(window, view, "Fit the model in the view");
        Assert.True(view.Model.IsSurface(Focused(view))); // back to the view, which it was opened over
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_pointer_goes_away_as_the_focus_leaves_the_views_surface_and_its_commands_say_why_not_then()
    {
        var (window, view, _) = await Plate();
        var heard = new List<string>();
        view.Announcer.Announced += (words, _) => heard.Add(words);
        Assert.NotNull(view.PaletteCommands().Single(i => i.CommandId == "view.pointer-box").Unavailable);
        await Press(window, view, Key.K);
        Assert.Contains(heard, h => h.StartsWith("Keyboard pointer out, on ", StringComparison.Ordinal));
        Assert.Null(view.PaletteCommands().Single(i => i.CommandId == "view.pointer-box").Unavailable);

        // To the graph: away, said, and the graph's arrows its own.
        view.Graph.Focus();
        await Settle(view);
        Assert.False(view.Model.Session.KeyPointer);
        Assert.Contains("Keyboard pointer away", heard);

        // To one of the view's own buttons: the view's still, so the pointer stays out, but its keys act only on the surface
        // (Enter presses the button, never a click at the pointer), and the status line says so.
        FocusView(view);
        await Press(window, view, Key.K);
        var button = view.Model.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Focusable && b.IsEffectivelyEnabled);
        button.Focus();
        await Settle(view);
        await Settle(view);
        Assert.True(view.Model.Session.KeyPointer);
        Assert.Contains("its keys act with the view itself focused", Status(view), StringComparison.Ordinal);
        var picks = view.Store.State.Picked.Count;
        var at = view.Model.Session.PointerAt;
        await Press(window, view, Key.Enter, RawInputModifiers.Control);
        await Press(window, view, Key.Down);
        Assert.Equal(picks, view.Store.State.Picked.Count);
        Assert.Equal(at, view.Model.Session.PointerAt);
        window.Close();
    }

    [AvaloniaFact]
    public async Task With_the_list_open_and_nothing_stepped_to_Enter_is_the_lists_and_never_repeats()
    {
        var (window, view, _) = await Plate();
        var s = view.Model.Session;
        s.PointerMove(500, 400);
        s.Wheel(500, 400, 1, Modifiers.Alt);
        await Settle(view);
        Assert.True(s.StackOpen);
        s.PointerMove(5, 5); // the mouse off the list's rows: nothing stepped to
        await Settle(view);
        Assert.Null(s.StackStepped);
        FocusView(view);
        view.LastKeyCommand = null;
        await Press(window, view, Key.Enter);
        Assert.Null(view.LastKeyCommand);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Over_the_toolbar_the_words_say_what_Enter_would_press_never_nothing()
    {
        var (window, view, plate) = await Plate();
        var heard = new List<string>();
        view.Announcer.Announced += (words, _) => heard.Add(words);
        await Press(window, view, Key.K);
        await Press(window, view, Key.Enter); // a face picked: its toolbar shows beside it
        var bar = view.Model.Session.ToolbarLayout();
        Assert.NotNull(bar);
        var first = bar!.Value.Buttons[0];
        await Walk(window, view, new Vector2(first.X + first.Width / 2, first.Y + first.Height / 2));
        var (x, y) = view.Model.Session.PointerAt!.Value;
        if (view.Model.Session.ToolbarItemAt(x, y) is { } item)
        {
            Assert.Contains(heard, h => h.StartsWith($"Pointer on {item.Label}", StringComparison.Ordinal));
            Assert.Contains($"Pointer on {item.Label}", Status(view), StringComparison.Ordinal);
        }
        else
        {
            Assert.Fail($"The walk ended off the toolbar's first button, at {x}, {y}.");
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task With_a_handle_taken_its_arrows_are_its_own_and_never_the_pointers()
    {
        var (window, view) = Open();
        var sketch = Core.Sketching.SketchNodes.Create(Starters.Rectangle(40, 20)).WithName("outline");
        var extrusion = Node.Create("op.extrude", 1, ("profile", new NodeReference(sketch.Id)), ("distance", Mm(10))).WithName("extrusion1");
        await view.OpenExampleAsync(Graph.Of(sketch, extrusion), "Example");
        view.Store.Dispatch(st => Commands.Select(st, extrusion.Id));
        view.Store.Dispatch(st => Commands.View(st, v => v with { Orthographic = true }));
        await Settle(view);
        var s = view.Model.Session;
        s.Resize(1000, 800, 1);
        s.Camera.Pose = new CameraPose(new Vector3(0, -200, 5), MathF.PI / 2, 0, 50);
        var grip = Assert.Single(s.Grips);
        var tip = s.Camera.Project(grip.Tip, s.Width, s.Height)!.Value;
        s.PointerMove(tip.X, tip.Y - 20); // on the arrow's head
        FocusView(view);
        await Press(window, view, Key.K);
        await Press(window, view, Key.Enter); // a click on the handle takes it
        Assert.NotNull(view.Model.ActiveHandle);
        var at = s.PointerAt;
        await Press(window, view, Key.Up);
        Assert.Equal(at, s.PointerAt);
        Assert.Equal(Mm(11), view.Store.State.Graph[extrusion.Id].Arguments.GetValueOrDefault("distance"));

        // Tab: its value typed in a box at the handle, the view's own: the pointer stays out.
        await Press(window, view, Key.Tab);
        await Settle(view);
        Assert.True(view.Model.HandleEntryFocused);
        Assert.True(s.KeyPointer);
        window.Close();
    }

    [AvaloniaFact]
    public async Task On_a_Mac_Cmd_Enter_toggles_a_boxs_catch_as_Cmd_with_a_drag_and_Ctrl_Enter_opens_the_menu_as_Ctrl_click()
    {
        var (window, view, plate) = await Plate(platform: KeyPlatform.Mac);
        var (window2, twin, _) = await Plate(same: plate, platform: KeyPlatform.Mac);
        var item = view.Model.Session.Scene.Find(plate.Id.Value)!;
        var top = new ElementRef(item.Id, ElementKind.Face, Enumerable.Range(0, item.FaceCount).First(f => item.BoundsOf(ElementKind.Face, f).Min.Z > item.Bounds.Max.Z - 1e-4f));
        foreach (var v in new[] { view, twin })
        {
            v.Store.Dispatch(st => Commands.Pick(st, new HashSet<ElementRef> { top }));
        }

        FocusView(view);
        await Settle(view);
        view.Model.Session.PointerMove(60, 60);
        await Press(window, view, Key.K);
        var from = view.Model.Session.PointerAt!.Value;
        await Press(window, view, Key.B);
        await Walk(window, view, new Vector2(900, 700));
        var to = view.Model.Session.PointerAt!.Value;
        await Press(window, view, Key.Enter, RawInputModifiers.Meta);
        var byKeys = Picks(view).ToList();
        Assert.DoesNotContain(top, byKeys); // toggled out

        // Ctrl+Enter: the menu, as a Ctrl+click is on a Mac; nothing picked. (Before the twin's mouse, whose click takes the
        // keyboard's focus to its own window, putting this pointer away.)
        var menus = 0;
        view.Model.Session.MenuRequested += (_, _, _) => menus++;
        await Press(window, view, Key.Enter, RawInputModifiers.Control);
        Assert.Equal(1, menus);
        Assert.Equal(byKeys, Picks(view));

        var t = twin.Model.Session;
        t.PointerMove(from.X, from.Y, Modifiers.Control);
        t.PointerDown(from.X, from.Y, PointerButton.Left, Modifiers.Control);
        t.PointerMove(to.X, to.Y, Modifiers.Control);
        t.PointerUp(to.X, to.Y, PointerButton.Left, Modifiers.Control);
        await Settle(twin);
        Assert.Equal(Picks(twin), byKeys);
        window.Close();
        window2.Close();
    }

    [AvaloniaFact]
    public async Task Esc_drops_a_box_before_it_closes_the_list_under_the_pointer()
    {
        var (window, view, _) = await Plate();
        var s = view.Model.Session;
        s.PointerMove(60, 60);
        await Press(window, view, Key.K);
        await Press(window, view, Key.B);
        await Walk(window, view, new Vector2(500, 400));
        await Press(window, view, Key.L);
        Assert.True(s.KeyBoxing);
        Assert.True(s.StackOpen);
        await Press(window, view, Key.Escape);
        Assert.False(s.KeyBoxing);
        Assert.True(s.StackOpen);
        await Press(window, view, Key.Escape);
        Assert.False(s.StackOpen);
        Assert.True(s.KeyPointer);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_key_held_speeds_up_but_one_pressed_long_after_its_last_is_a_fresh_press_whatever_key_ups_were_missed()
    {
        var clock = new StillTime();
        var (window, view, _) = await Plate(time: clock);
        await Press(window, view, Key.K);
        var s = view.Model.Session;
        double Step()
        {
            var before = s.PointerAt!.Value.X;
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null); // never let go
            Dispatcher.UIThread.RunJobs();
            return s.PointerAt!.Value.X - before;
        }

        var steps = new List<double>();
        for (var i = 0; i < 6; i++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(30));
            steps.Add(Step());
        }

        Assert.Equal([8, 8, 8, 8, 16, 16], steps);
        clock.Advance(TimeSpan.FromSeconds(1.9));
        Assert.Equal(16, Step());
        // Its key-up never seen (let go in another window, say): a press longer after than any platform's repeat is a fresh
        // one. A slow repeat (macOS's slowest, nearly two seconds) is still a repeat.
        clock.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(8, Step());
        window.Close();
    }

    [AvaloniaFact]
    public async Task As_in_Onshape_in_a_sketch_the_box_is_W_and_B_stays_Parallel()
    {
        var (window, view) = Open("onshape");
        var sketch = Core.Sketching.SketchNodes.Create(Starters.Rectangle(40, 20)).WithName("outline");
        await view.OpenExampleAsync(Graph.Of(sketch), "Example");
        view.Store.Dispatch(st => SketchCommands.Enter(Commands.Select(st, sketch.Id), sketch.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.PointerMove(30, 30);
        FocusView(view);
        Assert.Equal("onshape", view.Keys.KeySet.Name);
        Assert.DoesNotContain(view.Keys.Of("view.pointer-box"), r => r.Chord.Text == "B");
        await Press(window, view, Key.K);
        Assert.True(view.Model.Session.KeyPointer);
        view.LastKeyCommand = null;
        await Press(window, view, Key.B);
        Assert.Equal("sketch.relation-parallel", view.LastKeyCommand);
        Assert.False(view.Model.Session.KeyBoxing);
        await Press(window, view, Key.W);
        Assert.Equal("view.pointer-box", view.LastKeyCommand);
        Assert.True(view.Model.Session.KeyBoxing);
        window.Close();
    }

    // ----- Every way out of the palette (re-review: the pointer follows the window's focus by construction)

    public static TheoryData<string> WaysOut => ["choice", "esc", "tab", "shift-tab", "click", "failed"];

    [AvaloniaTheory]
    [MemberData(nameof(WaysOut))]
    public async Task Every_way_out_of_the_palette_leaves_the_pointer_out_only_with_the_focus_back_on_the_views_surface(string way)
    {
        var (window, view, _) = await Plate();
        var s = view.Model.Session;
        await Press(window, view, Key.K);
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, "k");
        window.KeyRelease(Key.K, RawInputModifiers.Control, PhysicalKey.K, "k");
        await Settle(view);
        Assert.True(s.KeyPointer); // the focus in the palette opened over the view keeps it out
        switch (way)
        {
            case "choice":
            case "failed":
                // A command that moves no focus gives it back to the view: Fit, or Look square with nothing picked, which says why not.
                window.KeyTextInput(way == "choice" ? "Fit the model in the view" : "Look square at the picked face");
                await Settle(view);
                await Press(window, view, Key.Enter);
                break;
            case "esc":
                await Press(window, view, Key.Escape);
                break;
            case "tab":
                await Press(window, view, Key.Tab);
                break;
            case "shift-tab":
                window.KeyPress(Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null);
                window.KeyRelease(Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null);
                await Settle(view);
                break;
            case "click":
                // The graph's foot: the palette's results lie over its top.
                Pointing.Click(window, view.Graph, "the graph's foot", new Avalonia.Point(20, view.Graph.Bounds.Height - 6));
                break;
        }

        await Settle(view);
        await Settle(view);
        Assert.False(view.GetVisualDescendants().OfType<Palette>().Single().IsOpen);
        var onSurface = view.Model.IsSurface(Focused(view));
        Assert.Equal(onSurface, s.KeyPointer);
        Assert.Equal(way is "choice" or "esc" or "failed", onSurface);
        if (!s.KeyPointer)
        {
            Assert.DoesNotContain("Keyboard pointer:", Status(view), StringComparison.Ordinal);
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task The_palettes_opener_is_what_had_the_focus_as_its_box_got_it_by_any_route_never_an_earlier_one()
    {
        var (window, view, _) = await Plate();
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, "k");
        await Settle(view);
        await Press(window, view, Key.Escape);
        Assert.True(view.Model.IsSurface(Focused(view))); // back to the view it was opened over

        // The graph focused, then the palette's box clicked into rather than Ctrl+K: the opener is the graph.
        view.Graph.Focus();
        await Settle(view);
        var search = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "PaletteSearch");
        Pointing.Click(window, search, "the palette's box");
        await Settle(view);
        window.KeyTextInput("Fit the model in the view");
        await Settle(view);
        await Press(window, view, Key.Enter);
        Assert.Same(view.Graph, Focused(view));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Name_the_node_from_the_palette_keeps_the_focus_in_its_box_and_the_pointer_goes()
    {
        var (window, view, _) = await Plate();
        await Press(window, view, Key.K);
        await Palette(window, view, "Name the node");
        var focused = Focused(view);
        Assert.IsType<TextBox>(focused);
        Assert.NotEqual("PaletteSearch", ((TextBox)focused!).Name);
        await Settle(view);
        Assert.False(view.Model.Session.KeyPointer);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Drawing_a_sketch_from_the_palette_opened_over_the_view_gives_the_focus_back_to_it_the_pointer_still_out()
    {
        var (window, view) = Open();
        var sketch = SketchNodes.Create(Starters.Rectangle(40, 20)).WithName("outline");
        await view.OpenExampleAsync(Graph.Of(sketch), "Example");
        view.Store.Dispatch(st => Commands.Select(st, sketch.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        FocusView(view);
        await Press(window, view, Key.K);
        await Palette(window, view, "Draw the selected sketch in the view");
        Assert.NotNull(view.Store.State.Sketching);
        Assert.True(view.Model.IsSurface(Focused(view)));
        Assert.True(view.Model.Session.KeyPointer);
        window.Close();
    }

    [AvaloniaFact]
    public async Task On_a_Mac_a_box_takes_no_Ctrl_Enter_which_is_the_menu_and_its_words_name_Cmd_Enter()
    {
        var (window, view, plate) = await Plate(platform: KeyPlatform.Mac);
        var item = view.Model.Session.Scene.Find(plate.Id.Value)!;
        var top = new ElementRef(item.Id, ElementKind.Face, Enumerable.Range(0, item.FaceCount).First(f => item.BoundsOf(ElementKind.Face, f).Min.Z > item.Bounds.Max.Z - 1e-4f));
        view.Store.Dispatch(st => Commands.Pick(st, new HashSet<ElementRef> { top }));
        await Settle(view);
        FocusView(view);
        view.Model.Session.PointerMove(60, 60);
        await Press(window, view, Key.K);
        await Press(window, view, Key.B);
        await Walk(window, view, new Vector2(900, 700));
        Assert.Contains("Cmd+Enter toggles", Status(view), StringComparison.Ordinal);
        Assert.DoesNotContain("Ctrl+Enter toggles", Status(view), StringComparison.Ordinal);
        await Press(window, view, Key.Enter, RawInputModifiers.Control);
        Assert.True(view.Model.Session.KeyBoxing); // kept
        Assert.Equal([top], Picks(view)); // never replaced
        Assert.Contains("opens the menu on a Mac", Status(view), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_command_that_moves_the_focus_itself_keeps_it_there_rather_than_the_palettes_opener()
    {
        // Opened from the graph, Pick with the keyboard takes the focus to the view at once (synchronously): it stays there,
        // never handed back to the graph, so the pointer stays out.
        var (window, view, _) = await Plate();
        view.Graph.Focus();
        await Settle(view);
        await Palette(window, view, "Pick with the keyboard");
        await Settle(view);
        Assert.True(view.Model.IsSurface(Focused(view)), $"focus on {Focused(view)?.GetType().Name}");
        Assert.True(view.Model.Session.KeyPointer);
        window.Close();
    }

    // ----- The one rule: the pointer stays out while the focus belongs to the view (its own menu, boxes, the palette over it)

    [AvaloniaFact]
    public async Task The_menu_key_opens_the_views_menu_at_the_pointer_for_what_is_under_it_and_the_pointer_stays_out()
    {
        var (window, view, plate) = await Plate();
        var s = view.Model.Session;
        await Press(window, view, Key.K);
        var item = s.Scene.Find(plate.Id.Value)!;
        await Walk(window, view, At(view, new Vector3(item.Bounds.Centre.X, item.Bounds.Centre.Y, item.Bounds.Max.Z)));
        var at = s.PointerAt!.Value;
        var under = s.PickAt(at.X, at.Y, s.Filter).Top!.Value.Element;
        window.KeyPress(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
        window.KeyRelease(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
        await Settle(view);
        await Settle(view);
        Assert.True(view.OpenMenu?.IsOpen);
        Assert.Equal([under], Picks(view)); // what's under the pointer, picked first, as a right-click there does
        Assert.True(s.KeyPointer);
        view.OpenMenu!.Close();
        await Settle(view);
        await Settle(view);
        Assert.True(view.Model.IsSurface(Focused(view)));
        Assert.True(s.KeyPointer);
        Assert.Equal(at, s.PointerAt);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_size_typed_while_drawing_with_the_pointer_keeps_it_out()
    {
        var (window, view) = Open();
        var sketch = SketchNodes.Create("");
        await view.OpenExampleAsync(Graph.Of(sketch), "Example");
        view.Store.Dispatch(st => SketchCommands.Enter(st, sketch.Id));
        await Settle(view);
        var s = view.Model.Session;
        s.Resize(1000, 800, 1);
        s.LookAlong(new Vector3(0, 0, -1), animate: false);
        s.Fit(new Bounds(new(-5, -15, 0), new(35, 15, 0)), animate: false);
        view.Store.Dispatch(st => SketchCommands.Tool(st, SketchTool.Line));
        await Settle(view);
        FocusView(view);
        await Press(window, view, Key.K);
        await Press(window, view, Key.Enter); // the line's first point
        Assert.Single(view.Store.State.Sketching!.Clicks);
        window.KeyPress(Key.D5, RawInputModifiers.None, PhysicalKey.Digit5, "5");
        window.KeyTextInput("5");
        window.KeyRelease(Key.D5, RawInputModifiers.None, PhysicalKey.Digit5, "5");
        await Settle(view);
        await Settle(view);
        Assert.True(view.Model.EntryFocused);
        Assert.True(s.KeyPointer);
        await Press(window, view, Key.Enter); // the size kept: the line drawn, and the next begun from its end
        await Settle(view);
        Assert.Contains("line ", SketchNodes.Text(view.Store.State.Graph.Nodes[0]).Text, StringComparison.Ordinal);
        Assert.True(s.KeyPointer);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Another_window_taking_over_and_giving_back_leaves_the_pointer_out()
    {
        var (window, view, plate) = await Plate();
        var s = view.Model.Session;
        await Press(window, view, Key.K);
        var (window2, _, _) = await Plate(same: plate); // shown, it is the active window now
        await Settle(view);
        await Settle(view);
        Assert.True(s.KeyPointer);
        window.Activate();
        await Settle(view);
        await Settle(view);
        Assert.True(s.KeyPointer);
        Assert.True(view.Model.IsSurface(Focused(view)));

        // A hop to a control outside the view still puts it away.
        view.Graph.Focus();
        await Settle(view);
        await Settle(view);
        Assert.False(s.KeyPointer);
        window2.Close();
        window.Close();
    }

    [AvaloniaFact]
    public async Task What_belongs_to_the_view_is_found_by_ownership()
    {
        var (window, view, _) = await Plate();
        var m = view.Model;
        Assert.True(m.BelongsToView(view.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single()));
        Assert.True(m.BelongsToView(m.GetVisualDescendants().OfType<Button>().First()));
        Assert.False(m.BelongsToView(view.Graph));
        Assert.False(m.BelongsToView(null));
        var search = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "PaletteSearch");
        Assert.False(m.BelongsToView(search)); // the palette closed: no one's opener
        window.Close();
    }
}
