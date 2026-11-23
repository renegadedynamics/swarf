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
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The triad in the view, headless (the roadmap's phase 3; C15 and C17, proposed): a ring dragged adds a Rotate and the
/// next drag edits it; a square dragged adds a Move by two figures, and Tab types them in turn; a ring or a square seen
/// edge on takes no click, which reaches the face under it; a Box's size dragged past nought is refused as any figure is.
/// Every figure worked out by hand from the camera (orthographic, half the view's height 50 mm, 800 pixels high: 0.125 mm
/// a pixel).
/// </summary>
public sealed class TriadUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // The view's clock, standing still until the test moves it, so clicks in turn are never a double-click.
    private sealed class StillTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan by) => _ticks += by.Ticks;
    }

    private static (Window Window, MainView View) Open(TimeProvider? time = null)
    {
        var view = time is null ? new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles()) : new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles(), time);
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
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || !view.Model.HandlePreview.IsCompleted);
    }

    // A plate 40 × 20 × 10 standing on the origin, selected, looked at from straight above (+Y up the screen) or from the
    // front (along +Y, Z up), square on.
    private static async Task<(Node Plate, ViewerSession Session)> Plate(MainView view, bool fromAbove, bool triad = true)
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("plate");
        await view.OpenExampleAsync(Graph.Of(plate), "Example");
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        view.Store.Dispatch(s => Commands.View(s, v => v with { Orthographic = true }));
        await Settle(view);
        var session = view.Model.Session;
        session.Resize(1000, 800, 1);
        session.Camera.Pose = fromAbove ? new CameraPose(new Vector3(0, 0, 100), MathF.PI / 2, -MathF.PI / 2, 50) : new CameraPose(new Vector3(0, -200, 5), MathF.PI / 2, 0, 50);
        if (triad)
        {
            view.PaletteCommands().Single(c => c.Title == "Move in the view").Run();
            await Settle(view);
        }

        return (plate, session);
    }

    private static Vector2 Screen(ViewerSession session, Vector3 at) => session.Camera.Project(at, session.Width, session.Height)!.Value;

    // A point on a ring, degrees round from its nought, anticlockwise seen from its axis's tip.
    private static Vector3 OnRing(GripMark ring, float degrees) =>
        ring.From + (ring.Zero * MathF.Cos(degrees * MathF.PI / 180) + ring.Side * MathF.Sin(degrees * MathF.PI / 180)) * ring.Radius;

    private static async Task Drag(MainView view, ViewerSession session, Vector2 from, Vector2 to)
    {
        session.PointerDown(from.X, from.Y, PointerButton.Left);
        session.PointerMove((from.X + to.X) / 2, (from.Y + to.Y) / 2);
        session.PointerMove(to.X, to.Y);
        await Settle(view);
        session.PointerUp(to.X, to.Y, PointerButton.Left, Modifiers.None);
        await Settle(view);
    }

    [AvaloniaFact]
    public async Task A_ring_dragged_adds_a_rotate_in_one_step_and_the_next_drag_turns_that_rotate_never_a_second()
    {
        var (window, view) = Open();
        var (plate, session) = await Plate(view, fromAbove: true);
        // Seen from above only the ring about Z is legible: those about X and Y are edge on.
        var rings = session.Grips.Where(g => g.Shape == GripShape.Ring).ToList();
        var z = Assert.Single(rings, session.GripLegible);
        Assert.Equal(1, z.Way.Z, 6);
        var steps = view.Store.State.History.Undo.Count;

        // Pressed 30° short of its knob (the knob itself is the model's), dragged round to 60°: a turn of 90°. A pixel
        // round a ring of √2100 / 2 mm is 0.31°, so the snap is 5°, and 90° is a whole number of them.
        await Drag(view, session, Screen(session, OnRing(z, -30)), Screen(session, OnRing(z, 60)));
        var rotate = Assert.Single(view.Store.State.Graph.Nodes, n => n.Operation == "op.rotate");
        Assert.Equal(rotate.Id, view.Store.State.Selected);
        Assert.Equal(new NodeReference(plate.Id), rotate.Arguments["shape"]);
        Assert.Equal(Literal.Number(90, NumberUnit.Degree), rotate.Arguments["angle"]);
        Assert.Equal(steps + 1, view.Store.State.History.Undo.Count);
        // Turned a quarter about its middle: 20 wide along X now, 40 along Y.
        Assert.Equal(10, session.Scene.Bounds.Max.X, 3);
        Assert.Equal(20, session.Scene.Bounds.Max.Y, 3);

        // The triad stays up on the Rotate added: its own ring, where the one dragged was, its knob now at 90°.
        var own = Assert.Single(session.Grips, g => g.Shape == GripShape.Ring);
        Assert.Equal(90, own.Along, 3);
        Assert.Equal(z.Radius, own.Radius, 3);
        await Drag(view, session, Screen(session, OnRing(own, 60)), Screen(session, OnRing(own, 150)));
        var again = Assert.Single(view.Store.State.Graph.Nodes, n => n.Operation == "op.rotate");
        Assert.Equal(rotate.Id, again.Id);
        Assert.Equal(Literal.Number(180, NumberUnit.Degree), again.Arguments["angle"]);
        Assert.Equal(steps + 2, view.Store.State.History.Undo.Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_square_dragged_adds_a_move_by_two_figures_and_tab_types_them_in_turn()
    {
        var (window, view) = Open();
        var (plate, session) = await Plate(view, fromAbove: true);
        GripMark XY() => session.Grips.Single(g => g.Shape == GripShape.Square && g.Way.Z > 0.5f);
        Assert.True(session.GripLegible(XY()));
        // Its middle, 31 pixels out along X and Y from the plate's middle (it runs from 22 to 40).
        Vector2 Middle(GripMark square)
        {
            var per = session.WorldPerPixel(square.Tip) * (float)session.Scale;
            return Screen(session, square.Tip + (square.Zero + square.Side) * (31 * per));
        }

        var steps = view.Store.State.History.Undo.Count;
        var at = Middle(XY());
        // 80 pixels right and 40 up: 10 mm along X and 5 along Y, snapped to whole millimetres.
        await Drag(view, session, at, at + new Vector2(80, -40));
        var move = Assert.Single(view.Store.State.Graph.Nodes, n => n.Operation == "op.move");
        Assert.Equal(move.Id, view.Store.State.Selected);
        Assert.Equal(new VectorValue(10, 5, 0), Core.Operations.Literals.Value(move.Arguments["by"]));
        Assert.Equal(steps + 1, view.Store.State.History.Undo.Count);

        // A click on the Move's own square (the triad is still up) gives it the keys; Tab types X, Tab again Y, Enter both.
        at = Middle(XY());
        session.PointerDown(at.X, at.Y, PointerButton.Left);
        session.PointerUp(at.X, at.Y, PointerButton.Left, Modifiers.None);
        await Settle(view);
        Assert.Equal(move.Id, view.Model.ActiveHandle?.Node);
        Assert.Null(view.Model.ActiveHandle!.Adds);
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        Assert.True(view.Model.HandleEntryFocused);
        Assert.EndsWith(", X", session.Entry!.Label, StringComparison.Ordinal);
        window.KeyTextInput("3");
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        Assert.True(view.Model.HandleEntryFocused);
        Assert.EndsWith(", Y", session.Entry!.Label, StringComparison.Ordinal);
        Assert.Equal(steps + 1, view.Store.State.History.Undo.Count); // nothing written until both are typed
        window.KeyTextInput("4");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        var typed = Assert.Single(view.Store.State.Graph.Nodes, n => n.Operation == "op.move");
        Assert.Equal(new VectorValue(3, 4, 0), Core.Operations.Literals.Value(typed.Arguments["by"]));
        Assert.Equal(steps + 2, view.Store.State.History.Undo.Count); // one step for the two
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_click_where_a_ring_is_seen_edge_on_picks_the_face_under_it()
    {
        var time = new StillTime();
        var (window, view) = Open(time);
        var (plate, session) = await Plate(view, fromAbove: true);
        // From above the rings about X and Y are lines through the middle, along Y and X: not drawn, not taken. Out beyond
        // the arrows' heads (16 to 52 pixels, and 8 of reach), on those lines, the top face is under the pointer.
        var middle = Screen(session, new Vector3(0, 0, 10));
        foreach (var off in new[] { new Vector2(0, -68), new Vector2(68, 0), new Vector2(-100, 0), new Vector2(0, 72) })
        {
            var p = middle + off;
            view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef>()));
            await Settle(view);
            time.Advance(TimeSpan.FromSeconds(1));
            Assert.Null(session.GripAt(p.X, p.Y));
            var expected = session.PickAt(p.X, p.Y, session.Filter).Top?.Element;
            Assert.Equal(Scene.ElementKind.Face, expected?.Kind);
            session.PointerDown(p.X, p.Y, PointerButton.Left);
            session.PointerUp(p.X, p.Y, PointerButton.Left, Modifiers.None);
            await Settle(view);
            Assert.Equal([expected!.Value], view.Store.State.Picked);
        }

        Assert.DoesNotContain(view.Store.State.Graph.Nodes, n => n.Operation is "op.rotate" or "op.move");
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_boxs_length_dragged_past_nought_is_refused_at_the_handle_and_written_with_its_error_when_let_go()
    {
        var (window, view) = Open();
        var (plate, session) = await Plate(view, fromAbove: false, triad: false);
        // Its sizes, no triad: the length's arrow out along +X from the plate's middle, its tip on the +X face.
        var length = session.Grips.Single(g => g.Way.X > 0.5f);
        var tip = Screen(session, length.Tip);
        var on = tip + new Vector2(24, 0);
        Assert.Equal(length.Id, session.GripAt(on.X, on.Y));

        // 240 pixels left is 30 mm of tip, 60 mm of length (the box is centred across X): 40 − 60 = −20 mm.
        session.PointerDown(on.X, on.Y, PointerButton.Left);
        session.PointerMove(on.X - 120, on.Y);
        session.PointerMove(on.X - 240, on.Y);
        await Settle(view);
        Assert.True(session.Grips.Single(g => g.Id == length.Id).Refused);
        // The last shape that worked: the halfway figure, 40 − 30 = 10 mm long, its +X face at 5.
        Assert.Equal(5, session.Scene.Bounds.Max.X, 3);
        var status = view.Model.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ViewStatus").Text;
        Assert.Contains("is refused", status, StringComparison.Ordinal);
        Assert.Equal(Mm(40), view.Store.State.Graph[plate.Id].Arguments["length"]);

        session.PointerUp(on.X - 240, on.Y, PointerButton.Left, Modifiers.None);
        await Settle(view);
        Assert.Equal(Mm(-20), view.Store.State.Graph[plate.Id].Arguments["length"]);
        Assert.IsType<ErrorValue>(view.Store.State.ResultOf(plate.Id));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_boxs_sizes_seen_from_above_leave_its_top_to_the_click()
    {
        var time = new StillTime();
        var (window, view) = Open(time);
        var (plate, session) = await Plate(view, fromAbove: true, triad: false);
        // Its height's arrow is end on from above, so not drawn; a click at the top's middle and round it, and just inside
        // the +X edge where the length's arrow stands, is the top face's.
        var height = session.Grips.Single(g => g.Way.Z > 0.5f);
        Assert.False(session.GripLegible(height));
        var middle = Screen(session, new Vector3(0, 0, 10));
        var edge = Screen(session, new Vector3(20, 0, 10));
        foreach (var p in new[] { middle, middle + new Vector2(6, 0), middle + new Vector2(0, 6), edge - new Vector2(10, 0) })
        {
            view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef>()));
            await Settle(view);
            time.Advance(TimeSpan.FromSeconds(1));
            Assert.Null(session.GripAt(p.X, p.Y));
            var expected = session.PickAt(p.X, p.Y, session.Filter).Top?.Element;
            session.PointerDown(p.X, p.Y, PointerButton.Left);
            session.PointerUp(p.X, p.Y, PointerButton.Left, Modifiers.None);
            await Settle(view);
            Assert.Equal(expected is { } e ? [e] : [], view.Store.State.Picked);
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task Over_the_box_its_sizes_arrow_takes_a_press_only_on_its_drawn_head_and_the_face_beside_it_is_picked()
    {
        var time = new StillTime();
        var (window, view) = Open(time);
        var (plate, session) = await Plate(view, fromAbove: false, triad: false);
        // Looking along +Y, 45° down at the top's middle: the height's arrow is drawn whole, its head running up the screen
        // over the top face. On the head (8 pixels wide) a press is the arrow's; 6 pixels beside it, where the top shows,
        // the top's, though the arrow's reach would have taken it.
        var pitch = -MathF.PI / 4;
        var top = new Vector3(0, 0, 10);
        session.Camera.Pose = new CameraPose(top - Camera.ForwardOf(MathF.PI / 2, pitch) * 200, MathF.PI / 2, pitch, 50);
        var height = session.Grips.Single(g => g.Way.Z > 0.5f);
        Assert.True(session.GripLegible(height));
        var middle = Screen(session, top);
        foreach (var up in new[] { 24f, 40f })
        {
            var on = middle - new Vector2(0, up);
            Assert.NotNull(session.PickAt(on.X, on.Y, session.Filter).Top); // over the top face
            Assert.True(session.GripDrawnAt(height, on.X, on.Y));
            Assert.Equal(height.Id, session.GripAt(on.X, on.Y));

            var beside = on + new Vector2(6, 0);
            view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef>()));
            await Settle(view);
            time.Advance(TimeSpan.FromSeconds(1));
            Assert.False(session.GripDrawnAt(height, beside.X, beside.Y));
            Assert.Null(session.GripAt(beside.X, beside.Y));
            var expected = session.PickAt(beside.X, beside.Y, session.Filter).Top?.Element;
            Assert.Equal(Scene.ElementKind.Face, expected?.Kind);
            session.PointerDown(beside.X, beside.Y, PointerButton.Left);
            session.PointerUp(beside.X, beside.Y, PointerButton.Left, Modifiers.None);
            await Settle(view);
            Assert.Equal(expected is { } e ? [e] : [], view.Store.State.Picked);
        }

        // Seen from the front, square on, its head is beyond the top, over nothing, and taken with its reach.
        session.Camera.Pose = new CameraPose(new Vector3(0, -200, 5), MathF.PI / 2, 0, 50);
        height = session.Grips.Single(g => g.Way.Z > 0.5f);
        var tip = Screen(session, height.Tip);
        Assert.Equal(height.Id, session.GripAt(tip.X + 6, tip.Y - 24));
        Assert.Equal(Mm(10), view.Store.State.Graph[plate.Id].Arguments["height"]);
        window.Close();
    }

    // A handle clicked, so it has the keys.
    private static async Task Click(MainView view, ViewerSession session, Vector2 at)
    {
        session.PointerDown(at.X, at.Y, PointerButton.Left);
        session.PointerUp(at.X, at.Y, PointerButton.Left, Modifiers.None);
        await Settle(view);
    }

    // Inside a square seen square on: 31 pixels out along both its ways (it runs from 22 to 40).
    private static Vector2 SquareMiddle(ViewerSession session, GripMark square)
    {
        var per = session.WorldPerPixel(square.Tip) * (float)session.Scale;
        return Screen(session, square.Tip + (square.Zero + square.Side) * (31 * per));
    }

    [AvaloniaTheory]
    [InlineData("square")]
    [InlineData("arrow")]
    [InlineData("ring")]
    public async Task The_keys_go_with_a_triad_handle_to_the_node_it_added_so_each_press_changes_that_node(string kind)
    {
        var (window, view) = Open();
        var (plate, session) = await Plate(view, fromAbove: true);
        var steps = view.Store.State.History.Undo.Count;
        var grip = kind switch
        {
            "square" => session.Grips.Single(g => g.Shape == GripShape.Square && g.Way.Z > 0.5f),
            "arrow" => session.Grips.Single(g => g.Shape == GripShape.Arrow && g.Way.X > 0.5f),
            _ => session.Grips.Single(g => g.Shape == GripShape.Ring && session.GripLegible(g)),
        };
        var at = kind switch
        {
            "square" => SquareMiddle(session, grip),
            "arrow" => Screen(session, grip.Tip) + new Vector2(24, 0),
            _ => Screen(session, OnRing(grip, -30)),
        };
        await Click(view, session, at);
        Assert.NotNull(view.Model.ActiveHandle);

        // Right, Right, Up: each press one step (as the arrow keys always are), the first adding the node and the rest
        // changing it. A square: Right its X, Up its Y; an arrow along X: three more along X; a ring: three steps of 5°.
        foreach (var key in new[] { Key.Right, Key.Right, Key.Up })
        {
            window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
            await Settle(view);
        }

        Assert.Equal(steps + 3, view.Store.State.History.Undo.Count);
        var added = Assert.Single(view.Store.State.Graph.Nodes, n => n.Operation is "op.move" or "op.rotate");
        Assert.Equal(added.Id, view.Store.State.Selected); // never the graph's: the selection stayed on what was added
        Assert.Equal(added.Id, view.Model.ActiveHandle?.Node);
        switch (kind)
        {
            case "square":
                Assert.Equal(new VectorValue(2, 1, 0), Core.Operations.Literals.Value(added.Arguments["by"]));
                break;
            case "arrow":
                Assert.Equal(new VectorValue(3, 0, 0), Core.Operations.Literals.Value(added.Arguments["by"]));
                break;
            default:
                Assert.Equal(Literal.Number(15, NumberUnit.Degree), added.Arguments["angle"]);
                break;
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task Tab_goes_back_and_forth_between_a_squares_two_figures_and_leaving_with_them_typed_says_so()
    {
        var (window, view) = Open();
        var (_, session) = await Plate(view, fromAbove: true);
        await Click(view, session, SquareMiddle(session, session.Grips.Single(g => g.Shape == GripShape.Square && g.Way.Z > 0.5f)));
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        window.KeyTextInput("3");
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        window.KeyTextInput("4");
        // Tab in the second goes back to the first, as typed; Shift+Tab to the second again, as typed.
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        Assert.True(view.Model.HandleEntryFocused);
        Assert.EndsWith(", X", session.Entry!.Label, StringComparison.Ordinal);
        Assert.Equal("3", session.Entry.Text);
        window.KeyPress(Key.Tab, RawInputModifiers.Shift, PhysicalKey.None, null);
        await Settle(view);
        Assert.EndsWith(", Y", session.Entry!.Label, StringComparison.Ordinal);
        Assert.Equal("4", session.Entry.Text);
        Assert.DoesNotContain(view.Store.State.Graph.Nodes, n => n.Operation == "op.move");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        var move = Assert.Single(view.Store.State.Graph.Nodes, n => n.Operation == "op.move");
        Assert.Equal(new VectorValue(3, 4, 0), Core.Operations.Literals.Value(move.Arguments["by"]));

        // Typed into and left another way (the focus taken elsewhere): nothing written, and that is said.
        var edits = view.Store.State.Edits;
        await Click(view, session, SquareMiddle(session, session.Grips.Single(g => g.Shape == GripShape.Square && g.Way.Z > 0.5f)));
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        window.KeyTextInput("7");
        view.Graph.Focus();
        await Settle(view);
        Assert.False(view.Model.HandleEntryFocused);
        Assert.Equal(edits, view.Store.State.Edits);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("wasn't kept", StringComparison.Ordinal) == true);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(20.2f)]
    [InlineData(20.8f)]
    [InlineData(22f)]
    [InlineData(30f)]
    public async Task Near_edge_on_a_press_within_reach_of_an_arrows_head_is_the_arrows_never_the_squares(float down)
    {
        var (window, view) = Open();
        var (_, session) = await Plate(view, fromAbove: true);
        var pitch = -down * MathF.PI / 180;
        session.Camera.Pose = new CameraPose(new Vector3(0, 0, 5) - Camera.ForwardOf(MathF.PI / 2, pitch) * 400, MathF.PI / 2, pitch, 50);
        var x = session.Grips.Single(g => g.Shape == GripShape.Arrow && g.Way.X > 0.5f);
        var o = Screen(session, x.Tip);
        foreach (var along in new[] { 20f, 24f, 30f, 36f, 48f })
        {
            foreach (var off in new[] { 0f, -3f, -6f, -8f, 3f, 6f, 8f })
            {
                var at = session.GripAt(o.X + along, o.Y + off);
                Assert.True(at is null || at == x.Id, $"{along}, {off}: {at}");
            }
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task A_holes_depth_is_shown_only_when_asked_for_from_the_palette_the_menu_or_its_parameter_and_esc_puts_it_away()
    {
        var (window, view) = Open(new StillTime());
        var block = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(40)), ("height", Mm(20))).WithName("block");
        var hole = Node.Create("op.hole", 1, ("at", Core.Operations.Literals.Vector(0, 0, 20)), ("target", new NodeReference(block.Id)), ("size", new Literal(new ChoiceValue("custom"))),
            ("extent", new Literal(new ChoiceValue("to-depth"))), ("depth", Mm(8))).WithName("holes");
        await view.OpenExampleAsync(Graph.Of(block, hole), "Example");
        view.Store.Dispatch(s => Commands.Select(s, hole.Id));
        view.Store.Dispatch(s => Commands.View(s, v => v with { Orthographic = true }));
        await Settle(view);
        var session = view.Model.Session;
        session.Resize(1000, 800, 1);
        var pitch = -MathF.PI / 4;
        session.Camera.Pose = new CameraPose(new Vector3(0, 0, 10) - Camera.ForwardOf(MathF.PI / 2, pitch) * 400, MathF.PI / 2, pitch, 50);

        // Not asked for: no handle; the review's pixel, on the top 11 mm in front of the hole, and a drag from it, are the model's.
        Assert.Empty(session.Grips);
        var p = new Vector2(498, 406);
        Assert.Equal(Scene.ElementKind.Face, session.PickAt(p.X, p.Y, session.Filter).Top?.Element.Kind);
        session.PointerDown(p.X, p.Y, PointerButton.Left);
        session.PointerMove(p.X, p.Y + 30);
        session.PointerMove(p.X, p.Y + 60);
        session.PointerUp(p.X, p.Y + 60, PointerButton.Left, Modifiers.None);
        await Settle(view);
        Assert.Equal(Mm(8), view.Store.State.Graph[hole.Id].Arguments["depth"]);

        // Asked for, one command three ways (the palette, the node's menu, beside the parameter): shown, its box open;
        // Esc leaves the box, and Esc again puts the handle away.
        var palette = view.PaletteCommands().Single(c => c.Title == "Change Depth in the view");
        Assert.Null(palette.Unavailable);
        Assert.Contains(view.NodeMenuEntries(), e => e.Title == "Change Depth in the view");
        Assert.Single(view.GetVisualDescendants().OfType<Button>(), b => b.Name == "InTheView.depth");
        palette.Run();
        await Settle(view);
        Assert.Single(session.Grips);
        Assert.True(view.Model.HandleEntryFocused);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        Assert.Empty(session.Grips);
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_alt_drag_of_a_ring_writes_the_figure_the_label_shows_and_the_pivot_is_said()
    {
        var (window, view) = Open();
        var (_, session) = await Plate(view, fromAbove: true);
        var heard = new List<string>();
        view.Announcer.Announced += (words, _) => heard.Add(words);
        var z = session.Grips.Single(g => g.Shape == GripShape.Ring && session.GripLegible(g));
        var a = Screen(session, OnRing(z, -30));
        var b = Screen(session, OnRing(z, 7.3f));
        session.PointerDown(a.X, a.Y, PointerButton.Left);
        session.PointerMove(b.X, b.Y, Modifiers.Alt);
        await Settle(view);
        session.PointerUp(b.X, b.Y, PointerButton.Left, Modifiers.Alt);
        await Settle(view);
        var rotate = Assert.Single(view.Store.State.Graph.Nodes, n => n.Operation == "op.rotate");
        var angle = ((NumberValue)((Literal)rotate.Arguments["angle"]).Value).Number;
        Assert.Equal(Math.Round(angle, 4), angle); // never 37.299992
        Assert.InRange(angle, 37.2, 37.4);
        Assert.Contains(heard, w => w.Contains("about Z through (0 mm, 0 mm, 5 mm)", StringComparison.Ordinal));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_triad_on_a_mesh_turns_it_and_with_several_selected_there_is_none_and_the_palette_says_why()
    {
        var (window, view) = Open();
        var stl = new System.Text.StringBuilder("solid t\n");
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
        var mesh = Node.Create(Core.Operations.BuiltIn.ImportMeshId, 1, ("file", new Literal(Core.Imports.ImportFiles.Embedded("t.stl", System.Text.Encoding.ASCII.GetBytes(stl.ToString())))));
        var box = Node.Create("part.box", 1).WithName("box");
        await view.OpenExampleAsync(Graph.Of(mesh, box), "Mesh");
        view.Store.Dispatch(s => Commands.Select(s, mesh.Id));
        await Settle(view);
        Assert.IsType<MeshValue>(view.Store.State.ResultOf(mesh.Id));
        view.PaletteCommands().Single(c => c.Title == "Move in the view").Run();
        await Settle(view);
        var rings = view.Model.NodeHandles.Where(h => h.Angle).ToList();
        Assert.Equal(3, rings.Count);
        Assert.True(view.Model.TypeHandle(rings.Single(h => h.Name == "Turn about Z").Id));
        await Settle(view);
        window.KeyTextInput("90");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        var rotate = Assert.Single(view.Store.State.Graph.Nodes, n => n.Operation == "op.rotate");
        Assert.IsType<MeshValue>(view.Store.State.ResultOf(rotate.Id));
        Assert.Equal(new NodeReference(mesh.Id), rotate.Arguments["shape"]);

        // Two nodes selected: no handles, and Move in the view says why.
        view.Store.Dispatch(s => Selecting.ExtendBy(Commands.Select(s, box.Id), -1));
        await Settle(view);
        Assert.True(view.Store.State.Selection.Several);
        Assert.Empty(view.Model.Session.Grips);
        Assert.Equal("2 nodes are selected, and handles are one node's: select one.", view.PaletteCommands().Single(c => c.Title == "Move in the view").Unavailable);
        window.Close();
    }

    [AvaloniaFact]
    public async Task With_one_of_a_parts_bodies_hidden_the_triad_still_moves_the_whole_part_about_the_middle_of_both()
    {
        var (window, view) = Open();
        var left = Node.Create("part.box", 1).WithName("left");
        var right = Node.Create("part.box", 1).WithName("right");
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(right.Id)), ("by", Core.Operations.Literals.Vector(40, 0, 0)));
        var pair = Node.Create("op.join", 1, ("target", new NodeReference(left.Id)), ("tool", new NodeReference(moved.Id))).WithName("pair");
        await view.OpenExampleAsync(Graph.Of(left, right, moved, pair), "Pair");
        view.Store.Dispatch(s => Commands.Select(s, pair.Id));
        await Settle(view);
        var rightBody = view.Model.BodiesShown.Bodies.Single(b => b.Print.Centre.X > 20);
        view.Store.Dispatch(s => Bodies.Show(s, rightBody, shown: false));
        await Settle(view);
        Assert.NotEmpty(view.Store.State.View.HiddenBodies);
        view.PaletteCommands().Single(c => c.Title == "Move in the view").Run();
        await Settle(view);
        Assert.NotEmpty(view.Store.State.View.HiddenBodies); // asking for the triad shows nothing hidden
        // Hiding is only the view's: the part is both boxes, so the triad stands at the middle of both, x = 20.
        var ring = view.Model.NodeHandles.Single(h => h.Name == "Turn about Z");
        Assert.Equal(20, ring.Grip.From.X, 6);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task A_squares_figure_that_cant_be_read_keeps_the_box_open_on_it_with_its_problem_said(int bad)
    {
        var (window, view) = Open();
        var (_, session) = await Plate(view, fromAbove: true);
        await Click(view, session, SquareMiddle(session, session.Grips.Single(g => g.Shape == GripShape.Square && g.Way.Z > 0.5f)));
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        window.KeyTextInput(bad == 0 ? "nonsense" : "3");
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        window.KeyTextInput(bad == 1 ? "nonsense" : "2");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);

        // Nothing written; the box open on the figure that can't be read, its problem under it.
        Assert.DoesNotContain(view.Store.State.Graph.Nodes, n => n.Operation == "op.move");
        Assert.True(view.Model.HandleEntryFocused);
        Assert.EndsWith(bad == 0 ? ", X" : ", Y", session.Entry!.Label, StringComparison.Ordinal);
        Assert.Equal("nonsense", session.Entry.Text);
        Assert.Contains("can't be read", session.Entry.Problem, StringComparison.Ordinal);

        // Typed over, the problem goes, and Enter writes both.
        window.KeyTextInput("4");
        await Settle(view);
        Assert.Null(session.Entry!.Problem);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        var move = Assert.Single(view.Store.State.Graph.Nodes, n => n.Operation == "op.move");
        Assert.Equal(bad == 0 ? new VectorValue(4, 2, 0) : new VectorValue(3, 4, 0), Core.Operations.Literals.Value(move.Arguments["by"]));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Looked_down_on_at_45_degrees_from_the_front_a_moves_y_and_z_arrows_are_both_taken()
    {
        // From the front 45° down a Move's Y arrow (away) and Z arrow (up) are seen along one line, their heads on each
        // other: the one nearer the line of sight is drawn shorter and takes its own head, the other the rest of its own.
        var (window, view) = Open();
        var box = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("plate");
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(box.Id)), ("by", Core.Operations.Literals.Vector(0, 0, 0))).WithName("moved");
        await view.OpenExampleAsync(Graph.Of(box, moved), "Example");
        view.Store.Dispatch(s => Commands.Select(s, moved.Id));
        view.Store.Dispatch(s => Commands.View(s, v => v with { Orthographic = true }));
        await Settle(view);
        var session = view.Model.Session;
        session.Resize(1000, 800, 1);
        var pitch = -MathF.PI / 4;
        session.Camera.Pose = new CameraPose(new Vector3(0, 0, 5) - Camera.ForwardOf(MathF.PI / 2, pitch) * 400, MathF.PI / 2, pitch, 50);
        var (y, z) = (session.Grips.Single(g => g.Way.Y > 0.5f), session.Grips.Single(g => g.Way.Z > 0.5f));
        Assert.True(session.GripLegible(y) && session.GripLegible(z));
        var tip = Screen(session, z.Tip);
        var up = Vector2.Normalize(Screen(session, z.Tip + z.Way) - tip);
        var taken = new HashSet<string>();
        for (var along = 18f; along <= 52f; along += 2)
        {
            if (session.GripAt(tip.X + up.X * along, tip.Y + up.Y * along) is { } id)
            {
                taken.Add(id);
            }
        }

        Assert.Contains(y.Id, taken);
        Assert.Contains(z.Id, taken);
        window.Close();
    }
}
