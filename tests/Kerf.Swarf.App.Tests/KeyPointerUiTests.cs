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
/// The keyboard pointer in the app, by real key presses alone (pick by keys, piece B; C15, C26): K brings it out, the
/// arrows move it while every other arrow chord keeps its meaning, Enter clicks and B boxes, L lists, and each reaches the
/// state the mouse reaches at the same pixels, in a twin window driven by the mouse; Esc's order, Esc then Enter keeping
/// the choice, the status line's words, and what a screen reader hears of a hover moved by a key (and never by the mouse).
/// </summary>
public sealed class KeyPointerUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Window Window, MainView View) Open(string? keys = null, bool letters = true)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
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
    private static async Task<(Window Window, MainView View, Node Plate)> Plate(string? keys = null, bool letters = true, Node? same = null)
    {
        var (window, view) = Open(keys, letters);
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
        var (window, view, plate) = await Plate();
        var (window2, twin, _) = await Plate(same: plate);
        FocusView(view); // the twin's window, shown second, took the focus
        await Settle(view);
        await Press(window, view, Key.K);
        var item = view.Model.Session.Scene.Find(plate.Id.Value)!;
        var top = At(view, new Vector3(item.Bounds.Centre.X, item.Bounds.Centre.Y, item.Bounds.Max.Z));
        await Walk(window, view, top);
        var face = view.Model.Session.PointerAt!.Value;
        await Press(window, view, Key.Enter);
        await Click(twin, face);
        FocusView(view); // the twin's click took the keyboard's focus to its own view
        Assert.Single(Picks(view));
        Assert.Equal(Picks(twin), Picks(view));

        // An edge added with Shift+Enter, as with Shift and a click.
        var edge = At(view, new Vector3(item.Bounds.Centre.X, item.Bounds.Min.Y, item.Bounds.Max.Z));
        await Walk(window, view, edge);
        await Press(window, view, Key.J); // onto the nearest thing, an edge or a vertex there
        var there = view.Model.Session.PointerAt!.Value;
        await Press(window, view, Key.Enter, RawInputModifiers.Shift);
        await Click(twin, there, Modifiers.Shift);
        FocusView(view);
        Assert.Equal(2, Picks(view).Count());
        Assert.Equal(Picks(twin), Picks(view));

        // Two quick Enters are two clicks: the second takes the pick away, as a second click does, and never faces it.
        var pose = view.Model.Session.Destination;
        await Press(window, view, Key.Enter);
        await Press(window, view, Key.Enter);
        await Click(twin, there);
        await Click(twin, there);
        Assert.Equal(Picks(twin), Picks(view));
        Assert.Equal(pose, view.Model.Session.Destination);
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
        Assert.Contains(heard, h => h.StartsWith("Pointer on face", StringComparison.Ordinal));
        var count = heard.Count;
        await Press(window, view, Key.Right); // still on the same face: nothing new
        Assert.Equal(count, heard.Count);

        // A jump is heard once, for where it lands, never for the places it passed over.
        heard.Clear();
        await Press(window, view, Key.J);
        var landed = s.Hover.Top!.Value.Element;
        Assert.Equal($"Pointer on {landed.Kind.ToString().ToLowerInvariant()} {landed.Index}", Assert.Single(heard, h => h.StartsWith("Pointer", StringComparison.Ordinal)));
        window.Close();
    }

    [AvaloniaFact]
    public async Task With_single_letter_keys_off_K_B_and_J_do_nothing_and_the_palette_still_reaches_them()
    {
        var (window, view, _) = await Plate(letters: false);
        Assert.False(view.Keys.SingleLetters);
        await Press(window, view, Key.K);
        Assert.False(view.Model.Session.KeyPointer);
        view.PaletteCommands().Single(i => i.CommandId == "view.pointer").Run();
        await Settle(view);
        Assert.True(view.Model.Session.KeyPointer);
        await Press(window, view, Key.B);
        Assert.False(view.Model.Session.KeyBoxing);
        view.PaletteCommands().Single(i => i.CommandId == "view.pointer-box").Run();
        await Settle(view);
        Assert.True(view.Model.Session.KeyBoxing);
        await Press(window, view, Key.Escape);
        var at = view.Model.Session.PointerAt;
        await Press(window, view, Key.J);
        Assert.Equal(at, view.Model.Session.PointerAt);
        view.PaletteCommands().Single(i => i.CommandId == "view.pointer-jump").Run();
        await Settle(view);
        Assert.NotEqual(at, view.Model.Session.PointerAt);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_pointers_commands_say_why_not_while_it_is_away_and_its_keys_act_only_with_the_view_focused()
    {
        var (window, view, _) = await Plate();
        Assert.NotNull(view.PaletteCommands().Single(i => i.CommandId == "view.pointer-box").Unavailable);
        Assert.NotNull(view.PaletteCommands().Single(i => i.CommandId == "view.pointer-jump").Unavailable);
        await Press(window, view, Key.K);
        Assert.Null(view.PaletteCommands().Single(i => i.CommandId == "view.pointer-box").Unavailable);

        // The graph focused: its arrows are its own again (they select nodes), and the pointer stays where it was.
        var at = view.Model.Session.PointerAt;
        view.Graph.Focus();
        await Press(window, view, Key.Up);
        Assert.Equal(at, view.Model.Session.PointerAt);
        Assert.True(view.Model.Session.KeyPointer);
        window.Close();
    }

    [AvaloniaFact]
    public async Task As_in_Onshape_the_box_is_W_and_B_stays_Parallel_in_a_sketch()
    {
        var (window, view, _) = await Plate("onshape");
        Assert.Equal("onshape", view.Keys.KeySet.Name);
        Assert.DoesNotContain(view.Keys.Of("view.pointer-box"), r => r.Chord.Text == "B");
        await Press(window, view, Key.K);
        await Press(window, view, Key.B);
        Assert.False(view.Model.Session.KeyBoxing);
        await Press(window, view, Key.W);
        Assert.True(view.Model.Session.KeyBoxing);
        window.Close();
    }
}
