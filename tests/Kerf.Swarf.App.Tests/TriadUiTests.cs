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
    public async Task A_boxs_size_whose_head_would_lie_over_the_box_is_not_taken_and_the_face_under_it_is_picked()
    {
        var time = new StillTime();
        var (window, view) = Open(time);
        var (plate, session) = await Plate(view, fromAbove: false, triad: false);
        // Looking along +Y, 45° down at the top's middle: the height's arrow is 45° from the line of sight (legible by its
        // angle), but its head runs up the screen over the top face, which a maker clicks far more often.
        var pitch = -MathF.PI / 4;
        var top = new Vector3(0, 0, 10);
        session.Camera.Pose = new CameraPose(top - Camera.ForwardOf(MathF.PI / 2, pitch) * 200, MathF.PI / 2, pitch, 50);
        var height = session.Grips.Single(g => g.Way.Z > 0.5f);
        Assert.False(session.GripLegible(height));
        var middle = Screen(session, top);
        foreach (var p in new[] { middle - new Vector2(0, 24), middle - new Vector2(0, 40) })
        {
            view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef>()));
            await Settle(view);
            time.Advance(TimeSpan.FromSeconds(1));
            Assert.Null(session.GripAt(p.X, p.Y));
            var expected = session.PickAt(p.X, p.Y, session.Filter).Top?.Element;
            Assert.Equal(Scene.ElementKind.Face, expected?.Kind);
            session.PointerDown(p.X, p.Y, PointerButton.Left);
            session.PointerUp(p.X, p.Y, PointerButton.Left, Modifiers.None);
            await Settle(view);
            Assert.Equal(expected is { } e ? [e] : [], view.Store.State.Picked);
        }

        // Seen from the front, square on, its head is beyond the top, clear of the box, and taken.
        session.Camera.Pose = new CameraPose(new Vector3(0, -200, 5), MathF.PI / 2, 0, 50);
        height = session.Grips.Single(g => g.Way.Z > 0.5f);
        Assert.True(session.GripLegible(height));
        var tip = Screen(session, height.Tip);
        Assert.Equal(height.Id, session.GripAt(tip.X, tip.Y - 24));
        Assert.Equal(Mm(10), view.Store.State.Graph[plate.Id].Arguments["height"]);
        window.Close();
    }
}
