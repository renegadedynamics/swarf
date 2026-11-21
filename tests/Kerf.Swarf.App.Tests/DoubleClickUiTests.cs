using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a double-click does (C15, C17, C20), headless: on a sketch's lines in the view, it enters sketch mode on the sketch,
/// what was double-clicked selected in it, as the graph's way in does; so does a double-click on a sketch's row, or one of
/// its nodes' rows, away from the name. Everything else keeps what it did: a solid's face (one made from a sketch
/// included) is faced; empty space and the ghosted rest of the model do nothing; a dimension in sketch mode opens; a
/// name is named; choosing keeps every click its own, and so does picking model edges.
/// </summary>
public sealed class DoubleClickUiTests
{
    // The view's clock, standing still until a test moves it: two clicks are a double-click however slow the machine.
    private sealed class StillTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan by) => _ticks += by.Ticks;
    }

    private static (Window Window, MainView View) Open(TimeProvider? time = null)
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles(), time);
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

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    // Two clicks at one pixel of the view, straight after each other, as a hand double-clicks: the first picks.
    private static async Task DoubleClickAt(MainView view, Vector2 at)
    {
        var session = view.Model.Session;
        session.PointerMove(at.X, at.Y);
        for (var i = 0; i < 2; i++)
        {
            session.PointerDown(at.X, at.Y, Viewer.PointerButton.Left);
            session.PointerUp(at.X, at.Y, Viewer.PointerButton.Left, Viewer.Modifiers.None);
        }

        await Settle(view);
    }

    // A view of a real size, looked at whole (headless, it has none of its own).
    private static void Sized(MainView view)
    {
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
    }

    private static Vector2 Pixel(MainView view, Vector3 point)
    {
        var session = view.Model.Session;
        return session.Camera.Project(point, session.Width, session.Height) ?? throw new Xunit.Sdk.XunitException($"{point} isn't in the view.");
    }

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // A 40 × 20 rectangle on XY, its corner at the origin; then, given, an Extrude of it 5 mm up.
    private static async Task<(Window Window, MainView View, Node Sketch, Node? Solid)> Sketched(bool extruded = false, TimeProvider? time = null)
    {
        var (window, view) = Open(time);
        var sketch = SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        var solid = extruded ? Node.Create("op.extrude", 1, ("profile", new NodeReference(sketch.Id)), ("distance", Mm(5))).WithName("solid") : null;
        await view.OpenExampleAsync(solid is null ? Graph.Of(sketch) : Graph.Of(sketch, solid), "Example");
        view.Store.Dispatch(s => Commands.Select(s, (solid ?? sketch).Id));
        await Settle(view);
        Sized(view);
        return (window, view, sketch, solid);
    }

    [AvaloniaFact]
    public async Task A_double_click_on_a_sketchs_line_enters_sketch_mode_with_that_line_selected()
    {
        var (window, view, sketch, _) = await Sketched();
        Assert.Null(view.Store.State.Sketching);
        var undos = view.Store.State.History.Undo.Count;

        await DoubleClickAt(view, Pixel(view, new Vector3(20, 0, 0))); // the middle of bottom
        var m = view.Store.State.Sketching;
        Assert.NotNull(m);
        Assert.Equal(sketch.Id, m.Node);
        Assert.Equal(["bottom"], m.Selected);
        Assert.Equal(SketchTool.Select, m.Tool);
        Assert.NotNull(view.Model.Session.DrawingPlane); // drawing, square on to it
        Assert.Equal(undos, view.Store.State.History.Undo.Count); // entering is no edit

        // Leaving is as it was: Esc with nothing to cancel ends sketch mode.
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(view);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(view);
        Assert.Null(view.Store.State.Sketching);
        window.Close();
    }

    // One click at a pixel, the app let settle (so the picks' toolbar shows beside what it picked).
    private static async Task ClickAt(MainView view, Vector2 at)
    {
        view.Model.Session.PointerMove(at.X, at.Y);
        view.Model.Session.PointerDown(at.X, at.Y, Viewer.PointerButton.Left);
        view.Model.Session.PointerUp(at.X, at.Y, Viewer.PointerButton.Left, Viewer.Modifiers.None);
        await Settle(view);
    }

    // Where the picks' toolbar's first button is once a click at a point of the model has picked it: on the model too.
    private static async Task<Vector2> FirstButtonAfterClicking(Window window, MainView view, StillTime time, Vector3 point)
    {
        await ClickAt(view, Pixel(view, point));
        Assert.True(view.Model.Session.ToolbarLayout() is not null, $"No toolbar: picked {string.Join(", ", view.Store.State.Picked)}, at {Pixel(view, point)}, {view.Model.Session.Width}x{view.Model.Session.Height}.");
        var button = Assert.NotNull(view.Model.Session.ToolbarLayout()).Buttons[0];
        var at = new Vector2(button.X + button.Width / 2, button.Y + button.Height / 2);
        Assert.NotNull(view.Model.Session.PickAt(at.X, at.Y, Scene.ElementKinds.Faces).Top);
        // Let go of the picks, so the toolbar goes, and let the double-click's time pass.
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(view);
        Assert.Null(view.Model.Session.ToolbarLayout());
        time.Advance(Viewer.ViewerSession.DoubleClick * 2);
        return at;
    }

    [AvaloniaFact]
    public async Task A_double_click_where_the_toolbar_then_appears_enters_the_sketch_and_adds_no_node()
    {
        // The review's first case: a sketch alone; a double-click where the picks' toolbar shows after its first click.
        var time = new StillTime();
        var (window, view, sketch, _) = await Sketched(time: time);
        var at = await FirstButtonAfterClicking(window, view, time, new Vector3(20, 10, 0));
        var count = Tree.AllNodes(view.Store.State.Graph).Count;

        await ClickAt(view, at);
        Assert.NotNull(view.Model.Session.ToolbarLayout()); // shown again, under the pointer
        await ClickAt(view, at);
        Assert.Equal(sketch.Id, view.Store.State.Sketching?.Node);
        Assert.Equal(count, Tree.AllNodes(view.Store.State.Graph).Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_double_click_on_a_plate_where_the_toolbar_then_appears_faces_it_and_a_later_click_presses_it_at_once()
    {
        // The review's second case: a plate's top face. Faced, no extrusion added; then, once the double-click's time has
        // passed, a click on the same button presses it straight away.
        var time = new StillTime();
        var (window, view) = Open(time);
        var plate = Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(5))).WithName("plate");
        await view.OpenExampleAsync(Graph.Of(plate), "Example");
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        Sized(view);
        var at = await FirstButtonAfterClicking(window, view, time, new Vector3(0, 0, 5));
        var before = view.Model.Session.Destination;

        await ClickAt(view, at);
        await ClickAt(view, at);
        Assert.Single(view.Store.State.Graph.Nodes); // no node added
        Assert.NotEqual(before, view.Model.Session.Destination); // faced

        time.Advance(Viewer.ViewerSession.DoubleClick + TimeSpan.FromMilliseconds(1));
        var button = Assert.NotNull(view.Model.Session.ToolbarLayout()).Buttons[0];
        await ClickAt(view, new Vector2(button.X + button.Width / 2, button.Y + button.Height / 2));
        Assert.Equal(2, view.Store.State.Graph.Nodes.Count); // the toolbar's first button, pressed
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_double_click_inside_a_sketchs_region_enters_it_with_nothing_selected()
    {
        var (window, view, sketch, _) = await Sketched();
        await DoubleClickAt(view, Pixel(view, new Vector3(20, 10, 0)));
        Assert.Equal(sketch.Id, view.Store.State.Sketching?.Node);
        Assert.Empty(view.Store.State.Sketching!.Selected);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_double_click_on_a_solids_face_faces_it_even_one_made_from_a_sketch()
    {
        // C17: a double-click on a face turns the view to face it, as it always has; it isn't taken from it.
        var (window, view, _, _) = await Sketched(extruded: true);
        var before = view.Model.Session.Destination;
        await DoubleClickAt(view, Pixel(view, new Vector3(20, 10, 5))); // the top of the extrusion
        Assert.Null(view.Store.State.Sketching);
        Assert.NotEqual(before, view.Model.Session.Destination);
        var looking = Viewer.Camera.ForwardOf(view.Model.Session.Destination.Yaw, view.Model.Session.Destination.Pitch);
        Assert.True(looking.Z < -0.99f, $"Looking along {looking}, not down at the face.");
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_double_click_on_empty_space_or_the_ghosted_rest_of_the_model_does_nothing()
    {
        // A plate, and the plate moved well to the side: with the plate selected, the moved one is the model ghosted
        // behind it, never picked; a double-click there, or on nothing at all, changes nothing.
        var (window, view) = Open();
        var plate = Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(5))).WithName("plate");
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(plate.Id)), ("by", Literals.Vector(30, 0, 0))).WithName("moved");
        await view.OpenExampleAsync(Graph.Of(plate, moved), "Example");
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        Sized(view);
        var session = view.Model.Session;
        Assert.Contains(session.Ghosts.Keys, k => k.EndsWith(Shown.ContextSuffix, StringComparison.Ordinal));

        var onGhost = Pixel(view, new Vector3(40, 5, 2.5f));
        Assert.True(onGhost.X is > 0 and < 1000 && onGhost.Y is > 0 and < 800, $"The ghost isn't in the view, at {onGhost}.");
        Assert.Null(session.PickAt(onGhost.X, onGhost.Y, Scene.ElementKinds.All).Top);
        var before = session.Destination;
        await DoubleClickAt(view, onGhost);
        Assert.Equal(before, session.Destination);
        Assert.Null(view.Store.State.Sketching);
        Assert.Equal(plate.Id, view.Store.State.Selected);

        var nowhere = new Vector2((float)session.Width * 0.5f, (float)session.Height * 0.97f);
        Assert.Null(session.PickAt(nowhere.X, nowhere.Y, Scene.ElementKinds.All).Top);
        await DoubleClickAt(view, nowhere);
        Assert.Equal(before, session.Destination);
        Assert.Null(view.Store.State.Sketching);
        window.Close();
    }

    [AvaloniaFact]
    public async Task In_sketch_mode_a_double_click_on_a_dimension_opens_it_as_before()
    {
        var (window, view, sketch, _) = await Sketched();
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(view);
        var note = view.Model.Session.Notes.First(n => n.Text == "40");
        await DoubleClickAt(view, Pixel(view, note.At));
        Assert.NotNull(view.Store.State.Sketching?.Editing);
        Assert.Equal(sketch.Id, view.Store.State.Sketching!.Node);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Picking_model_edges_keeps_every_click_its_own()
    {
        // As choosing does: a second click on the model straight after is a pick of its own, never a double-click that
        // would turn the view away from the sketch.
        var (window, view, sketch, _) = await Sketched();
        view.Store.Dispatch(s => SketchCommands.Tool(SketchCommands.Enter(s, sketch.Id), SketchTool.ModelEdge));
        await Settle(view);
        Assert.False(view.Model.Session.DoubleClickFaces);
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Select));
        await Settle(view);
        Assert.True(view.Model.Session.DoubleClickFaces);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_double_click_on_a_sketchs_row_enters_it_and_on_its_name_names_it()
    {
        var (window, view, sketch, solid) = await Sketched(extruded: true);
        async Task DoubleClickRow(string row, double x)
        {
            var border = Find<Border>(view, row);
            var point = Pointing.On(window, border, new Point(x, border.Bounds.Height / 2), $"row {row}");
            for (var i = 0; i < 2; i++)
            {
                window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
                window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
                await Settle(view);
            }
        }

        // Another node's row: selected, nothing more.
        await DoubleClickRow("Node2", 200);
        Assert.Null(view.Store.State.Sketching);
        Assert.Equal(solid!.Id, view.Store.State.Selected);

        // The sketch's row, away from its name: sketch mode on it, as the inspector's Draw does.
        await DoubleClickRow("Node1", 200);
        Assert.Equal(sketch.Id, view.Store.State.Sketching?.Node);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(view);
        Assert.Null(view.Store.State.Sketching);

        // Its name: named, as before.
        await DoubleClickRow("Node1", 80);
        Assert.NotNull(view.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => b.Name == "NameBox1"));
        Assert.Null(view.Store.State.Sketching);
        window.Close();
    }
}
