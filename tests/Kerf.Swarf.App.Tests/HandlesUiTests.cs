using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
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
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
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

    // On the arrow's head, 15 pixels above its tip (the head runs up the screen from the tip, along +Z).
    private static (double X, double Y) OnTheHead(ViewerSession session)
    {
        var grip = Assert.Single(session.Grips);
        var tip = session.Camera.Project(grip.Tip, session.Width, session.Height)!.Value;
        return (tip.X, tip.Y - 15);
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
}
