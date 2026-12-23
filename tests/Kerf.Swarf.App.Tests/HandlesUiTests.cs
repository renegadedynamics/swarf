using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// An Extrude's Distance dragged in the view, headless (the roadmap's phase 3; C15 and C17, proposed): a press on its
/// arrow and a drag of known pixels, in a front view seen square, give the distance worked out by hand from the camera;
/// the model follows before it is let go; letting go is one undo step; Esc leaves the document byte for byte as it was;
/// Tab types the value at the handle; the arrows nudge it.
/// </summary>
public sealed class HandlesUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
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

    // A 40 × 20 rectangle on XY extruded 10 mm, selected, seen from the front, square on (orthographic, looking along +Y
    // with Z up, half the view's height 50 mm): a pixel up the screen is 100 / height millimetres up Z.
    private static async Task<(Node Extrusion, ViewerSession Session)> Extrusion(MainView view)
    {
        var sketch = SketchNodes.Create(Starters.Rectangle(40, 20)).WithName("outline");
        var extrusion = Node.Create("op.extrude", 1, ("profile", new NodeReference(sketch.Id)), ("distance", Mm(10))).WithName("extrusion1");
        await view.OpenExampleAsync(Graph.Of(sketch, extrusion), "Example");
        view.Store.Dispatch(s => Commands.Select(s, extrusion.Id));
        view.Store.Dispatch(s => Commands.View(s, v => v with { Orthographic = true }));
        await Settle(view);
        var session = view.Model.Session;
        session.Resize(1000, 800, 1);
        session.Camera.Pose = new CameraPose(new System.Numerics.Vector3(0, -200, 5), MathF.PI / 2, 0, 50);
        return (extrusion, session);
    }

    // On the arrow's head, 20 pixels above its tip (the head runs up the screen from 12 to 48 pixels beyond the tip, along +Z).
    private static (double X, double Y) OnTheHead(ViewerSession session)
    {
        var grip = Assert.Single(session.Grips);
        var tip = session.Camera.Project(grip.Tip, session.Width, session.Height)!.Value;
        return (tip.X, tip.Y - 20);
    }

    private static Argument? Distance(MainView view, Node extrusion) => view.Store.State.Graph[extrusion.Id].Arguments.GetValueOrDefault("distance");

    [AvaloniaFact]
    public async Task A_drag_of_the_distances_arrow_follows_the_pointer_snaps_and_is_one_step_when_let_go()
    {
        var (window, view) = Open();
        var (extrusion, session) = await Extrusion(view);
        var (x, y) = OnTheHead(session);
        Assert.Equal(session.Grips[0].Id, session.GripAt(x, y));
        var steps = view.Store.State.History.Undo.Count;

        session.PointerDown(x, y, PointerButton.Left);
        session.PointerMove(x, y - 40);
        session.PointerMove(x, y - 80);
        await Settle(view);

        // By hand: 80 pixels up is 80 × 2 × 50 / height millimetres up Z, from 10 mm; a pixel is 0.125 mm or more, so the
        // snap is 1 mm (6 pixels at least 0.75 mm), and the figure is rounded to a whole millimetre.
        var expected = Math.Round(10 + 80.0 * 100 / session.Height);
        Assert.Equal(20, expected); // at 800 pixels high
        // The model follows before it is let go: the solid now reaches the dragged height; nothing is in the document yet.
        Assert.Equal(expected, session.Scene.Bounds.Max.Z, 3);
        Assert.Equal(Mm(10), Distance(view, extrusion));
        Assert.Equal(steps, view.Store.State.History.Undo.Count);

        session.PointerUp(x, y - 80, PointerButton.Left, Modifiers.None);
        await Settle(view);
        Assert.Equal(Mm(expected), Distance(view, extrusion));
        Assert.Equal(steps + 1, view.Store.State.History.Undo.Count);
        Assert.Equal(expected, session.Scene.Bounds.Max.Z, 3);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Esc_during_a_drag_leaves_the_document_byte_for_byte_as_it_was()
    {
        var (window, view) = Open();
        var (extrusion, session) = await Extrusion(view);
        var before = GraphFile.Write(view.Store.State.Graph);
        var steps = view.Store.State.History.Undo.Count;
        var (x, y) = OnTheHead(session);

        session.PointerDown(x, y, PointerButton.Left);
        session.PointerMove(x, y - 80);
        await Settle(view);
        view.Model.Focus();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
        session.PointerMove(x, y - 120);
        session.PointerUp(x, y - 120, PointerButton.Left, Modifiers.None);
        await Settle(view);

        Assert.Equal(before, GraphFile.Write(view.Store.State.Graph));
        Assert.Equal(steps, view.Store.State.History.Undo.Count);
        Assert.Equal(10, session.Scene.Bounds.Max.Z, 3); // shown as it was
        Assert.False(view.Model.DraggingHandle);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_click_on_the_handle_gives_it_the_keys_tab_types_its_value_and_the_arrows_nudge_it()
    {
        var (window, view) = Open();
        var (extrusion, session) = await Extrusion(view);
        var (x, y) = OnTheHead(session);
        session.PointerDown(x, y, PointerButton.Left);
        session.PointerUp(x, y, PointerButton.Left, Modifiers.None);
        await Settle(view);
        Assert.NotNull(view.Model.ActiveHandle);

        // Up: one snap step more, one edit.
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        Assert.Equal(Mm(11), Distance(view, extrusion));

        // Tab: the box at the handle, its value all selected; typed over, Enter keeps it, read as the inspector reads it.
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        Assert.True(view.Model.HandleEntryFocused);
        Assert.NotNull(session.Entry);
        window.KeyTextInput("1 in");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        Assert.Equal(Literal.Number(1, NumberUnit.Inch), Distance(view, extrusion));
        Assert.False(view.Model.HandleEntryFocused);

        // Esc lets the handle go; then Up is the graph's again (the selection moves up), as it always was.
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        Assert.Null(view.Model.ActiveHandle);
        window.Close();
    }
    [AvaloniaFact]
    public async Task A_figure_the_node_refuses_is_said_at_the_handle_the_last_good_shape_kept_and_letting_go_writes_it_as_typing_would()
    {
        var (window, view) = Open();
        var (extrusion, session) = await Extrusion(view);
        var (x, y) = OnTheHead(session);
        session.PointerDown(x, y, PointerButton.Left);
        // 80 pixels down is 10 mm down: a distance of 0, which an Extrude refuses.
        session.PointerMove(x, y + 80);
        await Settle(view);
        Assert.True(Assert.Single(session.Grips).Refused);
        Assert.Equal(10, session.Scene.Bounds.Max.Z, 3); // the last shape that worked
        var status = view.Model.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ViewStatus").Text;
        Assert.Contains("Distance 0 mm is refused", status, StringComparison.Ordinal);
        Assert.Contains("the last shape that worked, at 10 mm", status, StringComparison.Ordinal);

        session.PointerUp(x, y + 80, PointerButton.Left, Modifiers.None);
        await Settle(view);
        Assert.Equal(Mm(0), Distance(view, extrusion));
        Assert.IsType<ErrorValue>(view.Store.State.ResultOf(extrusion.Id)); // its error, as typing 0 gives
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_edit_to_the_document_while_a_handle_is_held_ends_the_drag_and_says_so()
    {
        var (window, view) = Open();
        var (extrusion, session) = await Extrusion(view);
        var (x, y) = OnTheHead(session);
        session.PointerDown(x, y, PointerButton.Left);
        session.PointerMove(x, y - 80);
        await Settle(view);
        Assert.True(view.Model.DraggingHandle);

        // An assistant's edit, say: the drag ends, said, and letting go then writes nothing.
        view.Store.Dispatch(s => Commands.Rename(s, extrusion.Id, "peg"));
        await Settle(view);
        Assert.False(view.Model.DraggingHandle);
        Assert.Null(session.GripHeld);
        session.PointerMove(x, y - 100);
        session.PointerUp(x, y - 100, PointerButton.Left, Modifiers.None);
        await Settle(view);
        Assert.Equal(Mm(10), Distance(view, extrusion));
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("The drag on Distance ended", StringComparison.Ordinal) == true);
        window.Close();
    }
    [AvaloniaFact]
    public async Task Move_in_the_view_adds_a_move_by_the_drag_and_the_next_drag_changes_that_move()
    {
        var (window, view) = Open();
        var cube = Node.Create("part.box", 1, ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10))).WithName("cube");
        await view.OpenExampleAsync(Graph.Of(cube), "Example");
        view.Store.Dispatch(s => Commands.Select(s, cube.Id));
        view.Store.Dispatch(s => Commands.View(s, v => v with { Orthographic = true }));
        await Settle(view);
        var session = view.Model.Session;
        session.Resize(1000, 800, 1);
        session.Camera.Pose = new CameraPose(new System.Numerics.Vector3(0, -200, 5), MathF.PI / 2, 0, 50);
        Assert.All(session.Grips, g => Assert.Equal(GripShape.Arrow, g.Shape)); // its sizes only: nothing over its middle until asked for
        view.PaletteCommands().Single(c => c.Title == "Move in the view").Run();
        await Settle(view);
        // The triad: three arrows, three squares and three rings, its sizes put away.
        Assert.Equal(9, session.Grips.Count);
        Assert.Equal(3, session.Grips.Count(g => g.Shape == GripShape.Arrow));

        // The X arrow, pressed 20 pixels right of its tip, dragged 80 pixels right: 80 × 100 / height = 10 mm along X.
        async Task DragX(double pixels)
        {
            var x = session.Grips.Single(g => g.Shape == GripShape.Arrow && g.Way.X > 0.5f);
            var tip = session.Camera.Project(x.Tip, session.Width, session.Height)!.Value;
            session.PointerDown(tip.X + 20, tip.Y, PointerButton.Left);
            session.PointerMove(tip.X + 20 + pixels, tip.Y);
            await Settle(view);
            session.PointerUp(tip.X + 20 + pixels, tip.Y, PointerButton.Left, Modifiers.None);
            await Settle(view);
        }

        var steps = view.Store.State.History.Undo.Count;
        await DragX(80);
        Assert.Equal(new CameraPose(new System.Numerics.Vector3(0, -200, 5), MathF.PI / 2, 0, 50), session.Camera.Pose); // not turned away as it was added
        var move = Assert.Single(view.Store.State.Graph.Nodes, n => n.Operation == "op.move");
        Assert.Equal(move.Id, view.Store.State.Selected);
        Assert.Equal(new VectorValue(Math.Round(80.0 * 100 / session.Height), 0, 0), Core.Operations.Literals.Value(move.Arguments["by"]));
        Assert.Equal(steps + 1, view.Store.State.History.Undo.Count);

        // Again, on the Move selected: that Move changes; no second one.
        var camera = session.Camera.Pose;
        await DragX(40);
        Assert.Equal(camera, session.Camera.Pose); // the view never turned away as the Move was added
        var again = Assert.Single(view.Store.State.Graph.Nodes, n => n.Operation == "op.move");
        Assert.Equal(move.Id, again.Id);
        Assert.Equal(new VectorValue(Math.Round(120.0 * 100 / session.Height), 0, 0), Core.Operations.Literals.Value(again.Arguments["by"]));
        Assert.Equal(steps + 2, view.Store.State.History.Undo.Count);
        window.Close();
    }
    // The view's clock, standing still until the test moves it, so clicks in turn are never a double-click.
    private sealed class StillTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan by) => _ticks += by.Ticks;
    }

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(50)]
    [InlineData(80)]
    [InlineData(89)]
    [InlineData(90)]
    public async Task At_any_angle_down_the_face_under_the_arrow_is_the_faces_and_the_arrow_is_taken_only_where_it_is_legible(int down)
    {
        var time = new StillTime();
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles(), time);
        var kept = new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        view.UsePreferences(kept);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var (extrusion, session) = await Extrusion(view);
        // Looking along +Y tilted down by the angle, at the top face's middle, (0, 0, 10).
        var pitch = -down * MathF.PI / 180;
        var forward = Camera.ForwardOf(MathF.PI / 2, pitch);
        var top = new System.Numerics.Vector3(0, 0, 10);
        session.Camera.Pose = new CameraPose(top - forward * 200, MathF.PI / 2, pitch, 50);
        var steps = view.Store.State.History.Undo.Count;
        var middle = session.Camera.Project(top, session.Width, session.Height)!.Value;

        // A click at the face's middle, and 6 pixels round it, picks what the model has there, as with no handle at all.
        foreach (var (dx, dy) in new[] { (0, 0), (6, 0), (-6, 0), (0, 6), (0, -6) })
        {
            var (x, y) = (middle.X + dx, middle.Y + dy);
            view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef>()));
            await Settle(view);
            time.Advance(TimeSpan.FromSeconds(1));
            var expected = session.PickAt(x, y, session.Filter).Top?.Element;
            Assert.Null(session.GripAt(x, y));
            session.PointerDown(x, y, PointerButton.Left);
            session.PointerUp(x, y, PointerButton.Left, Modifiers.None);
            await Settle(view);
            Assert.Equal(expected is { } e ? [e] : [], view.Store.State.Picked);
        }

        // A left drag from the middle is the model's: it draws a box (Keys 3), the handle untouched.
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef>()));
        await Settle(view);
        time.Advance(TimeSpan.FromSeconds(1));
        var pose = session.Camera.Pose;
        session.PointerDown(middle.X, middle.Y, PointerButton.Left);
        session.PointerMove(middle.X + 30, middle.Y + 30);
        session.PointerUp(middle.X + 30, middle.Y + 30, PointerButton.Left, Modifiers.None);
        await Settle(view);
        Assert.Equal(pose, session.Camera.Pose);
        Assert.NotNull(session.LastBox);
        Assert.Equal(Mm(10), Distance(view, extrusion));
        Assert.Equal(steps, view.Store.State.History.Undo.Count);

        // The arrow up Z is legible only 20° or more from the line of sight: up to 70° down.
        session.Camera.Pose = pose;
        var grip = Assert.Single(session.Grips);
        Assert.Equal(90 - down >= ViewerSession.GripLegibleDegrees, session.GripLegible(grip));
        if (!session.GripLegible(grip))
        {
            window.Close();
            return;
        }

        // Where it is: taken on its head, and a 200-pixel drag along it moves the value at most 200 pixels' worth at the
        // most a pixel can move it (a pixel square on, over the sine of 20°).
        var tip = session.Camera.Project(grip.Tip, session.Width, session.Height)!.Value;
        var way = System.Numerics.Vector2.Normalize(session.Camera.Project(grip.Tip + grip.Way, session.Width, session.Height)!.Value - tip);
        var on = tip + way * 24;
        Assert.Equal(grip.Id, session.GripAt(on.X, on.Y));
        session.PointerDown(on.X, on.Y, PointerButton.Left);
        session.PointerMove(on.X + way.X * 200, on.Y + way.Y * 200);
        session.PointerUp(on.X + way.X * 200, on.Y + way.Y * 200, PointerButton.Left, Modifiers.None);
        await Settle(view);
        var written = ((NumberValue)((Literal)Distance(view, extrusion)!).Value).Number;
        var most = 200 * session.WorldPerPixel(grip.Tip) / Math.Sin(ViewerSession.GripLegibleDegrees * Math.PI / 180);
        Assert.InRange(written - 10, 1, most + 1);
        window.Close();
    }
}
