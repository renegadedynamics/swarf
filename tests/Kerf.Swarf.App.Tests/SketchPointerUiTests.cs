using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Geometry;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The sketch pointer and typed X and Y, through the app's own keys (pick by keys, piece D; C15, C20): K's pointer on a
/// sketch's plane moves over a grid whose step follows the zoom, Enter clicks at its exact point as the mouse's click
/// does there (snapping, joining and inferring alike), J goes to the sketch's points, and a shape's first point typed as
/// an X and a Y is placed there. Each tool drawn by keys is held against the mouse's clicks at the same pixels.
/// </summary>
public sealed class SketchPointerUiTests
{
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

    // A sketch in sketch mode, in a view of a real size looking straight down on it, the 3D view focused.
    private static async Task<(Window Window, MainView View)> Sketch(SketchTool tool, string drawing = "line a (0, -10) (10, -10)")
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles()) { Platform = KeyPlatform.Windows };
        var kept = new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        view.UsePreferences(kept);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var sketch = Core.Sketching.SketchNodes.Create(drawing);
        await view.OpenExampleAsync(Core.Graphs.Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(view);
        var session = view.Model.Session;
        session.Resize(1000, 800, 1);
        session.LookAlong(new Vector3(0, 0, -1), animate: false);
        session.Fit(new Kerf.Swarf.Scene.Bounds(new(-5, -15, 0), new(35, 15, 0)), animate: false);
        view.Store.Dispatch(s => SketchCommands.Tool(s, tool));
        FocusView(view);
        await Settle(view);
        return (window, view);
    }

    private static void FocusView(MainView view) => view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single().Focus();

    private static string Text(MainView view) => SketchText.Of(view.Store.State.Graph, view.Store.State.Graph.Nodes[0]).Text;

    private static PhysicalKey Physical(Key key) => key switch
    {
        Key.Left => PhysicalKey.ArrowLeft, Key.Right => PhysicalKey.ArrowRight, Key.Up => PhysicalKey.ArrowUp, Key.Down => PhysicalKey.ArrowDown,
        Key.Enter => PhysicalKey.Enter, Key.Escape => PhysicalKey.Escape, Key.Tab => PhysicalKey.Tab,
        >= Key.A and <= Key.Z => PhysicalKey.A + (key - Key.A),
        _ => PhysicalKey.None,
    };

    private static async Task Press(Window window, MainView view, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var symbol = key is >= Key.A and <= Key.Z ? ((char)('a' + (key - Key.A))).ToString() : null;
        window.KeyPress(key, modifiers, Physical(key), symbol);
        window.KeyRelease(key, modifiers, Physical(key), symbol);
        await Settle(view);
    }

    // Text typed as a hand types it: each character's key, and its text.
    private static async Task Type(Window window, MainView view, string text)
    {
        foreach (var c in text)
        {
            var (key, physical) = c switch
            {
                >= '0' and <= '9' => (Key.D0 + (c - '0'), PhysicalKey.Digit0 + (c - '0')),
                '-' => (Key.OemMinus, PhysicalKey.Minus),
                '.' => (Key.OemPeriod, PhysicalKey.Period),
                _ => (Key.None, PhysicalKey.None),
            };
            window.KeyPress(key, RawInputModifiers.None, physical, c.ToString());
            window.KeyTextInput(c.ToString());
            window.KeyRelease(key, RawInputModifiers.None, physical, c.ToString());
            await Settle(view);
        }
    }

    // The sketch pointer walked by the arrows, one press at a time, to a point of the grid.
    private static async Task WalkTo(Window window, MainView view, Point2D to)
    {
        for (var guard = 0; guard < 300; guard++)
        {
            var at = view.Model.SketchKeyPoint();
            if (at is { } here && Math.Abs(here.X - to.X) < 1e-9 && Math.Abs(here.Y - to.Y) < 1e-9)
            {
                return;
            }

            var (dx, dy) = at is { } p ? (to.X - p.X, to.Y - p.Y) : (1.0, 0.0);
            await Press(window, view, Math.Abs(dx) >= Math.Abs(dy) ? dx < 0 ? Key.Left : Key.Right : dy < 0 ? Key.Down : Key.Up);
        }

        Assert.Fail($"The sketch pointer never got to {to}: at {view.Model.SketchKeyPoint()}.");
    }

    [AvaloniaFact]
    public async Task The_arrows_move_over_the_grid_and_Enter_clicks_at_its_exact_point()
    {
        var (window, view) = await Sketch(SketchTool.Line);
        // The mouse leaves the pointer off the grid: K brings it out there, and the first arrow puts it on the grid.
        var off = view.Model.Session.Camera.Project(new Vector3(3.37f, 1.21f, 0), view.Model.Session.Width, view.Model.Session.Height)!.Value;
        view.Model.Session.PointerMove(off.X, off.Y);
        await Settle(view);
        await Press(window, view, Key.K);
        var step = Assert.NotNull(view.Model.SketchGridStep());
        // A round step of the document's unit, about a key step of the screen at this zoom.
        Assert.Contains(step / Math.Pow(10, Math.Floor(Math.Log10(step))), new[] { 1.0, 2.0, 5.0 }.Select(f => (double)f).ToList(), new Near());
        var perPixel = view.Model.Session.WorldPerPixel(Vector3.Zero);
        Assert.InRange(step, perPixel * Viewer.ViewerSession.PointerStep * 0.99, perPixel * Viewer.ViewerSession.PointerStep * 5.01);

        await Press(window, view, Key.Right);
        var first = Assert.NotNull(view.Model.SketchKeyPoint());
        Assert.Equal(Math.Round(first.X / step) * step, first.X, 9); // on the grid
        Assert.Equal(Math.Round(first.Y / step) * step, first.Y, 9);
        await Press(window, view, Key.Up);
        var up = view.Model.SketchKeyPoint()!.Value;
        Assert.Equal(first.X, up.X, 12);
        Assert.Equal(first.Y + step, up.Y, 9); // up the screen is up the sketch, as it's seen

        await Press(window, view, Key.Enter);
        Assert.Equal(up, view.Store.State.Sketching!.Clicks[0].At); // the exact point, not where its pixel's ray lands
        var target = new Point2D(up.X + 8 * step, up.Y);
        await WalkTo(window, view, target);
        await Press(window, view, Key.Enter);
        var line = Assert.IsType<Kerf.Sketching.SketchLine>(SketchView.Of(view.Store.State, view.Store.State.Graph.Nodes[0].Id)!.Solution.Entity("line1"));
        Assert.Equal(up.X, line.Start.X, 9);
        Assert.Equal(target.X, line.End.X, 9);
        Assert.Contains("horizontal line1", Text(view)); // inferred, as the mouse's click infers it
        window.Close();
    }

    private sealed class Near : IEqualityComparer<double>
    {
        public bool Equals(double a, double b) => Math.Abs(a - b) < 1e-9;

        public int GetHashCode(double obj) => 0;
    }

    [AvaloniaFact]
    public async Task Zooming_in_makes_the_step_finer_and_the_status_line_says_where_the_pointer_is()
    {
        var (window, view) = await Sketch(SketchTool.Line);
        var heard = new List<string>();
        view.Announcer.Announced += (words, _) => heard.Add(words);
        await Press(window, view, Key.K);
        await Press(window, view, Key.Right);
        var coarse = view.Model.SketchGridStep()!.Value;
        var at = view.Model.SketchKeyPoint()!.Value;
        Assert.Contains(heard, h => h.StartsWith($"Pointer at X {view.Store.State.Graph.Settings.ShowLength(at.X)}", StringComparison.Ordinal));
        var status = view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").First(t => t.Contains(" · lengths in", StringComparison.Ordinal));
        Assert.Contains($"the arrows move it on the sketch's grid, {view.Store.State.Graph.Settings.ShowLength(coarse)} a step", status, StringComparison.Ordinal);

        view.Model.Session.Fit(new Kerf.Swarf.Scene.Bounds(new(-1, -1, 0), new(1, 1, 0)), animate: false);
        await Settle(view);
        Assert.True(view.Model.SketchGridStep() < coarse / 5);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_turn_or_zoom_of_the_view_keeps_the_pointer_on_its_point()
    {
        var (window, view) = await Sketch(SketchTool.Line);
        await Press(window, view, Key.K);
        await Press(window, view, Key.Right);
        var at = view.Model.SketchKeyPoint()!.Value;
        var pixel = view.Model.Session.PointerAt!.Value;
        view.Model.Session.Fit(new Kerf.Swarf.Scene.Bounds(new(-8, -12, 0), new(30, 12, 0)), animate: false);
        await Settle(view);
        Assert.NotEqual(pixel, view.Model.Session.PointerAt!.Value); // its pixel moved with the view
        Assert.Equal(at, view.Model.SketchKeyPoint()); // still on its point, so Enter clicks there
        window.Close();
    }

    [AvaloniaFact]
    public async Task J_goes_to_the_sketchs_points_and_Enter_there_joins_one_as_the_mouses_click_does()
    {
        var (window, view) = await Sketch(SketchTool.Line);
        var heard = new List<string>();
        view.Announcer.Announced += (words, _) => heard.Add(words);
        await Press(window, view, Key.K);
        var seen = new List<Point2D>();
        for (var i = 0; i < 3; i++)
        {
            await Press(window, view, Key.J);
            seen.Add(view.Model.SketchKeyPoint()!.Value);
        }

        // Each said with what a click there joins.
        Assert.Contains(heard, h => h.Contains("at a's end: a click here joins it", StringComparison.Ordinal));
        Assert.Contains(heard, h => h.Contains("at the origin: a click here joins it", StringComparison.Ordinal));

        // The line's ends and the origin, each once, in the order nearest first.
        Assert.Equal(3, seen.Distinct().Count());
        Assert.Contains(new Point2D(0, -10), seen);
        Assert.Contains(new Point2D(10, -10), seen);
        Assert.Contains(new Point2D(0, 0), seen);
        await Press(window, view, Key.J);
        Assert.Equal(seen[0], view.Model.SketchKeyPoint()); // round again

        var pixel = view.Model.Session.PointerAt!.Value;
        await Press(window, view, Key.Enter);
        var byKeys = view.Store.State.Sketching!.Clicks[0];
        Assert.True(byKeys.Reference is not null || byKeys.Relation == "origin", "Enter on a point joins it.");
        window.Close();

        var (window2, mouse) = await Sketch(SketchTool.Line);
        var twin = mouse.Model.Session;
        twin.PointerMove(pixel.X, pixel.Y);
        twin.PointerDown(pixel.X, pixel.Y, Viewer.PointerButton.Left);
        twin.PointerUp(pixel.X, pixel.Y, Viewer.PointerButton.Left, Viewer.Modifiers.None);
        await Settle(mouse);
        Assert.Equal(byKeys, mouse.Store.State.Sketching!.Clicks[0]);
        window2.Close();
    }

    [AvaloniaFact]
    public async Task Alt_Enter_infers_nothing_as_Alt_with_a_click()
    {
        var (window, view) = await Sketch(SketchTool.Line);
        await Press(window, view, Key.K);
        await Press(window, view, Key.J); // onto a point
        await Press(window, view, Key.Enter, RawInputModifiers.Alt);
        var click = view.Store.State.Sketching!.Clicks[0];
        Assert.Null(click.Reference);
        Assert.Null(click.Relation);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_shapes_first_point_typed_by_keys_is_held_where_typed_and_its_end_by_the_pointer()
    {
        var (window, view) = await Sketch(SketchTool.Line, "point o (50, 50)");
        await Type(window, view, "-4");
        Assert.Equal("X", SketchCommands.SizeField(view.Store.State.Sketching!));
        await Press(window, view, Key.Tab);
        Assert.Equal("Y", SketchCommands.SizeField(view.Store.State.Sketching!));
        await Type(window, view, "2.5");
        await Press(window, view, Key.Enter);
        Assert.Equal(new Point2D(-4, 2.5), view.Store.State.Sketching!.Clicks[0].At);

        // Its length, then its angle, typed; Enter draws it.
        await Type(window, view, "10");
        await Press(window, view, Key.Tab);
        Assert.Equal("Angle", SketchCommands.SizeField(view.Store.State.Sketching!));
        await Type(window, view, "90");
        await Press(window, view, Key.Enter);
        var text = Text(view);
        Assert.Contains("hdistance origin line1.start = 4 mm", text);
        Assert.Contains("vdistance origin line1.start = 2.5 mm", text);
        Assert.Contains("length line1 = 10 mm", text);
        Assert.Contains("angle x-axis line1 = 90°", text);
        var line = Assert.IsType<Kerf.Sketching.SketchLine>(SketchView.Of(view.Store.State, view.Store.State.Graph.Nodes[0].Id)!.Solution.Entity("line1"));
        Assert.Equal(-4, line.End.X, 3);
        Assert.Equal(12.5, line.End.Y, 3);

        // One undo takes the line and all that holds it.
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.DoesNotContain("line1", Text(view));
        window.Close();
    }

    public static TheoryData<SketchTool> Tools() =>
    [
        SketchTool.Line, SketchTool.Rectangle, SketchTool.CentreRectangle, SketchTool.Circle, SketchTool.Arc, SketchTool.TangentArc,
        SketchTool.ThreePointArc, SketchTool.Ellipse, SketchTool.Point, SketchTool.Polygon, SketchTool.Slot, SketchTool.RoundedRectangle,
        SketchTool.Spline,
    ];

    // Each tool's clicks, in grid steps (the tangent arc's first on the line's end, for it starts there).
    private static (int X, int Y)[] Clicks(SketchTool tool, double step)
    {
        var end = ((int)Math.Round(10 / step), (int)Math.Round(-10 / step));
        return tool switch
        {
            SketchTool.Point => [(6, 4)],
            SketchTool.TangentArc => [end, (end.Item1 + 12, end.Item2 + 12)],
            SketchTool.Arc => [(6, 4), (18, 4), (6, 16)],
            SketchTool.ThreePointArc => [(6, 4), (30, 4), (18, 10)],
            SketchTool.Ellipse => [(6, 4), (30, 4), (6, 10)],
            SketchTool.Slot => [(6, 4), (30, 4), (30, 9)],
            SketchTool.Spline => [(6, 4), (14, 14), (24, 4), (24, 4)],
            SketchTool.Circle or SketchTool.Polygon => [(6, 4), (16, 4)],
            _ => [(6, 4), (30, 20)],
        };
    }

    [AvaloniaTheory]
    [MemberData(nameof(Tools))]
    public async Task Every_tool_drawn_by_the_sketch_pointer_is_the_mouses_drawing_at_the_same_pixels(SketchTool tool)
    {
        var (window, view) = await Sketch(tool);
        await Press(window, view, Key.K);
        var step = view.Model.SketchGridStep()!.Value;
        var pixels = new List<(double X, double Y)>();
        foreach (var (x, y) in Clicks(tool, step))
        {
            await WalkTo(window, view, new Point2D(x * step, y * step));
            pixels.Add(view.Model.Session.PointerAt!.Value);
            await Press(window, view, Key.Enter);
        }

        var byKeys = Text(view);
        var solvedByKeys = Solved(view);
        Assert.NotEqual("line a (0, -10) (10, -10)", byKeys); // something was drawn
        window.Close();

        var (window2, mouse) = await Sketch(tool);
        var twin = mouse.Model.Session;
        foreach (var (x, y) in pixels)
        {
            twin.PointerMove(x, y);
            twin.PointerDown(x, y, Viewer.PointerButton.Left);
            twin.PointerUp(x, y, Viewer.PointerButton.Left, Viewer.Modifiers.None);
            await Settle(mouse);
        }

        // The same constraints, and every point solved where the mouse's is, to 1e-9.
        static IEnumerable<string> Held(string text) => text.Split('\n').Where(l => !Core.Sketching.Drawing.Entities.Contains(l.Split(' ')[0]));
        Assert.Equal(Held(byKeys), Held(Text(mouse)));
        var solvedByMouse = Solved(mouse);
        Assert.Equal(solvedByKeys.Select(p => p.Reference), solvedByMouse.Select(p => p.Reference));
        foreach (var (k, m) in solvedByKeys.Zip(solvedByMouse))
        {
            Assert.Equal(m.At.X, k.At.X, 9);
            Assert.Equal(m.At.Y, k.At.Y, 9);
        }

        window2.Close();
    }

    private static List<(string Reference, Point2D At)> Solved(MainView view) =>
        [.. SketchCommands.Points(SketchView.Of(view.Store.State, view.Store.State.Graph.Nodes[0].Id)!)];

    [AvaloniaFact]
    public async Task At_the_views_edge_the_pointer_kept_inside_it_is_still_on_its_point()
    {
        // NIT 2: a point seen within the last pixel of the view, where the session keeps the pointer a pixel inside.
        var (window, view) = await Sketch(SketchTool.Line);
        await Press(window, view, Key.K);
        var session = view.Model.Session;
        var edge = Assert.NotNull(session.OnPlane(session.Width - 0.4, session.Height / 2.0));
        var local = new Point2D(edge.X, edge.Y); // the sketch is on XY
        Assert.True(view.Model.PlaceSketchPointer(local));
        Assert.NotEqual(view.Model.Session.PointerAt!.Value.X, session.Width - 0.4, 6); // kept inside
        Assert.Equal(local, view.Model.SketchKeyPoint());
        await Press(window, view, Key.Enter);
        Assert.Equal(local, view.Store.State.Sketching!.Clicks[0].At);
        window.Close();
    }
}
