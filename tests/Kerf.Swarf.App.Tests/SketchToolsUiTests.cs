using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The new sketch tools in the app (C15, C20): their keys, never taken while a size is typed; the polygon's
/// sides in the bar; the palette's names for them; and what Trim took away said in the banner, with a way to undo it.</summary>
public sealed class SketchToolsUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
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

    private static void Type(Window window, Key key, PhysicalKey physical, string text, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physical, text);
        window.KeyTextInput(text);
        window.KeyRelease(key, modifiers, physical, text);
    }

    private static async Task<(Window Window, MainView View, Core.Graphs.NodeId Sketch)> Sketch(string drawing)
    {
        var (window, view) = Open();
        var sketch = Core.Sketching.SketchNodes.Create(drawing);
        await view.OpenExampleAsync(Core.Graphs.Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(view);
        return (window, view, sketch.Id);
    }

    [AvaloniaFact]
    public async Task Each_new_tool_has_its_key_and_a_figure_typed_is_a_size_never_a_tool()
    {
        var (window, view, _) = await Sketch(Core.Sketching.Drawing.Rectangle);
        // Each tool's key is its row in the key table's sketching context.
        foreach (var (tool, _) in ModelView.SketchTools)
        {
            // The three-point arc and the slot have no key of Swarf's own (the common core gave theirs to the tangent arc and Offset).
            if (KeyTable.Defaults.Of(SwarfKeys.Tool(tool)) is [])
            {
                Assert.Contains(tool, new[] { SketchTool.ThreePointArc, SketchTool.Slot });
                continue;
            }

            var row = Assert.Single(KeyTable.Defaults.Of(SwarfKeys.Tool(tool)));
            Assert.Equal(KeyContext.Sketching, row.Context);
            var (key, shift, keys) = (row.Chord.Key, row.Chord.Shift, row.Chord.Text);
            window.KeyPress(key, shift ? RawInputModifiers.Shift : RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyRelease(key, shift ? RawInputModifiers.Shift : RawInputModifiers.None, PhysicalKey.None, null);
            await Settle(view);
            // Mirror with nothing selected stays where it was, saying what to do.
            Assert.True(tool == SketchTool.Mirror ? view.Store.State.Sketching!.Said!.Problem : view.Store.State.Sketching!.Tool == tool, $"{keys} didn't choose {tool}");
        }

        // A fillet's radius typed: Shift+F, the corner, then a figure starts the radius, and letters are part of it.
        Type(window, Key.F, PhysicalKey.F, "F", RawInputModifiers.Shift);
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(40, 0), 1, true, false));
        await Settle(view);
        Type(window, Key.D4, PhysicalKey.Digit4, "4");
        Type(window, Key.X, PhysicalKey.X, "x"); // part of the size, not Extend
        await Settle(view);
        Assert.Equal(SketchTool.Fillet, view.Store.State.Sketching!.Tool);
        Assert.Equal(("4x", "Radius"), (view.Model.Session.Entry!.Text, view.Model.Session.Entry.Label));
        window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.Contains("radius arc1 = 4 mm", Core.Sketching.SketchNodes.Text(view.Store.State.Graph.Nodes[0]).Text);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_polygons_sides_are_typed_or_stepped_and_shown_in_the_bar()
    {
        var (window, view, _) = await Sketch("");
        Type(window, Key.G, PhysicalKey.G, "g");
        await Settle(view);
        Assert.True(Find<NumericUpDown>(view, "SketchSides").IsEffectivelyVisible);
        Assert.False(Find<Button>(view, "SketchMirrorX").IsEffectivelyVisible);
        Type(window, Key.D8, PhysicalKey.Digit8, "8");
        await Settle(view);
        Assert.Equal(("8", "Sides"), (view.Model.Session.Entry!.Text, view.Model.Session.Entry.Label));
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        Assert.Equal(8, view.Store.State.Sketching!.Sides);
        Assert.Equal(8, (int)Find<NumericUpDown>(view, "SketchSides").Value!.Value);
        Type(window, Key.OemPlus, PhysicalKey.Equal, "+");
        await Settle(view);
        Assert.Equal(9, view.Store.State.Sketching!.Sides);
        Assert.Contains("9 sides", Find<TextBlock>(view, "SketchHint").Text, StringComparison.Ordinal);
        Find<ToggleButton>(view, "SketchCircumscribed").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        window.Close();
    }

    [AvaloniaFact]
    public async Task What_trim_took_away_waits_in_the_banner_with_a_way_to_undo_it()
    {
        var (window, view, sketch) = await Sketch("line h (0, 0) (40, 0)\nline v (30, -10) (30, 10)\nlength h = 40 mm\nfix v");
        var before = Core.Sketching.SketchNodes.Text(view.Store.State.Graph[sketch]).Text;
        Type(window, Key.T, PhysicalKey.T, "t"); // Trim (the common core's T; it was X)
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(35, 0), 1, true, false));
        await Settle(view);
        var banner = view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "BannerText" && t.IsEffectivelyVisible).Text;
        Assert.Contains("Trim took away what no longer meant anything: Length: h = 40 mm", banner, StringComparison.Ordinal);
        // A click elsewhere (which clears the bar's words) leaves it waiting.
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(100, 100), 1, true, false));
        await Settle(view);
        Find<Button>(view, "SketchUndoEdit").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Equal(before, Core.Sketching.SketchNodes.Text(view.Store.State.Graph[sketch]).Text);
        window.Close();
    }

    /// <summary>The guide's pictures of the tools (concepts/sketches) show each tool in sketch mode on a sketch that solved,
    /// with what its next click will do; the mirror's, the copies made.</summary>
    [AvaloniaTheory]
    [InlineData("sketch-three-point-arc", SketchTool.ThreePointArc, 26, 13)]
    [InlineData("sketch-ellipse", SketchTool.Ellipse, 6, 9)]
    [InlineData("sketch-spline", SketchTool.Spline, 40, 20)]
    [InlineData("sketch-centre-rectangle", SketchTool.CentreRectangle, 20, 10)]
    [InlineData("sketch-polygon", SketchTool.Polygon, 15, 4)]
    [InlineData("sketch-fillet", SketchTool.Fillet, 34, 0)]
    [InlineData("sketch-mirror", SketchTool.Select, 0, 0)]
    [InlineData("sketch-trim", SketchTool.Trim, 36, 0)]
    [InlineData("sketch-extend", SketchTool.Extend, 14, 0)]
    public async Task The_guides_pictures_of_the_tools_show_them_at_work(string scene, SketchTool tool, double x, double y)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var run = DocScenes.Run(view, scene);
        var deadline = DateTime.UtcNow.AddSeconds(120);
        while (!run.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(DateTime.UtcNow < deadline, $"The scene {scene} didn't finish.");
        }

        Assert.Null(await run); // the scene's own failure, if it failed, rather than what is then missing
        var m = view.Store.State.Sketching!;
        Assert.Equal(tool, m.Tool);
        Assert.Null(m.Said is { Problem: true } said ? said.Text : null);
        Assert.DoesNotContain("Not solved", SketchView.Of(view.Store.State, m.Node)!.State, StringComparison.Ordinal);
        if (tool == SketchTool.Select)
        {
            Assert.Contains("symmetric h.center circle1.center about axis", Core.Sketching.SketchNodes.Text(view.Store.State.Graph.Nodes[0]).Text, StringComparison.Ordinal);
        }
        else
        {
            // What the next click there will do (the headless view has no size, so it's asked at a few pixels' reach).
            Assert.NotEmpty(SketchCommands.Preview(view.Store.State, new Kerf.Geometry.Point2D(x, y), 0.5, snapping: true).Strokes);
        }

        window.Close();
    }

    [AvaloniaFact]
    public void The_palette_finds_each_tool_by_the_words_other_programs_use()
    {
        var items = new MainView(new AppStore(OnUi.Post()), new FakeFiles()).PaletteCommands();
        foreach (var (query, title) in new[]
                 {
                     ("trim", "Sketch: Trim"), ("power trim", "Sketch: Trim"), ("3 point arc", "Sketch: Three-point arc"),
                     ("center rectangle", "Sketch: Centre rectangle"), ("sketch fillet", "Sketch: Fillet"), ("extend", "Sketch: Extend"),
                     ("regular polygon", "Sketch: Polygon"), ("sketch mirror", "Sketch: Mirror"),
                 })
        {
            Assert.Equal(title, PaletteSearch.Find(items, query).Found[0].Item.Title);
        }
    }

    // ----- Each tool clicked through the view, as a maker's pointer would, at the view's own snapping reach

    // The headless view at a real size, looking straight down, framed on a box of the sketch: a pixel is then a known
    // length, so the snapping reach (8 pixels) is a real one, not the infinite reach of a view of no size.
    private static async Task<(Window Window, MainView View)> Framed(string drawing, Vector3 from, Vector3 to)
    {
        var (window, view, _) = await Sketch(drawing);
        var session = view.Model.Session;
        session.Resize(1000, 800, 1);
        session.LookAlong(new Vector3(0, 0, -1), animate: false);
        session.Fit(new Kerf.Swarf.Scene.Bounds(from, to), animate: false);
        await Settle(view);
        var perPixel = session.WorldPerPixel(Vector3.Zero);
        Assert.InRange(perPixel, 0.01f, 0.2f); // a real, finite reach: 8 pixels are well under a millimetre
        return (window, view);
    }

    private static Vector2 Screen(MainView view, double x, double y) =>
        view.Model.Session.Camera.Project(new Vector3((float)x, (float)y, 0), view.Model.Session.Width, view.Model.Session.Height)!.Value;

    // A click through the session's pointer events, some pixels off the point given (a maker's hand is never exact).
    private static async Task Press(MainView view, double x, double y, float dx = 3, float dy = -2)
    {
        var at = Screen(view, x, y) + new Vector2(dx, dy);
        view.Model.Session.PointerMove(at.X, at.Y);
        view.Model.Session.PointerDown(at.X, at.Y, Viewer.PointerButton.Left);
        view.Model.Session.PointerUp(at.X, at.Y, Viewer.PointerButton.Left, Viewer.Modifiers.None);
        await Settle(view);
    }

    private static string Text(MainView view) => Core.Sketching.SketchNodes.Text(view.Store.State.Graph.Nodes[0]).Text;

    private static SketchView ViewOf(MainView view) => SketchView.Of(view.Store.State, view.Store.State.Graph.Nodes[0].Id)!;

    private static void Clean(MainView view)
    {
        var v = ViewOf(view);
        Assert.DoesNotContain("Not solved", v.State, StringComparison.Ordinal);
        Assert.True(v.Solution.Diagnostics.Length == 0, string.Join("\n", v.Solution.Diagnostics.Select(i => i.Message)));
    }

    private static async Task Choose(MainView view, SketchTool tool)
    {
        view.Store.Dispatch(s => SketchCommands.Tool(s, tool));
        await Settle(view);
    }

    [AvaloniaFact]
    public async Task A_three_point_arc_is_drawn_through_the_view_its_start_snapped_to_the_origin()
    {
        var (window, view) = await Framed("", new(-5, -5, 0), new(25, 15, 0));
        await Choose(view, SketchTool.ThreePointArc);
        await Press(view, 0, 0); // three pixels off the origin: snapped to it
        await Press(view, 20, 0, 0, 0);
        await Press(view, 10, 10, 0, 0);
        var arc = Assert.Single(ViewOf(view).Solution.Entities.OfType<Kerf.Sketching.SketchArc>());
        Assert.Equal(10, arc.Radius, 1);
        Assert.Contains($"coincident {arc.Id}.end origin", Text(view)); // its first click, the end it turns back to
        Clean(view);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_centre_rectangle_is_drawn_through_the_view_centred_on_the_origin()
    {
        var (window, view) = await Framed("", new(-20, -10, 0), new(20, 10, 0));
        await Choose(view, SketchTool.CentreRectangle);
        await Press(view, 0, 0);
        await Press(view, 15, 5, 0, 0);
        var text = Text(view);
        Assert.Contains("coincident point1 origin", text);
        Assert.Equal(4, ViewOf(view).Solution.Entities.OfType<Kerf.Sketching.SketchLine>().Count());
        Clean(view);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_polygon_is_drawn_through_the_view_its_centre_snapped_to_the_origin()
    {
        var (window, view) = await Framed("", new(-12, -12, 0), new(12, 12, 0));
        await Choose(view, SketchTool.Polygon);
        view.Store.Dispatch(s => SketchCommands.Sides(s, 5));
        await Press(view, 0, 0);
        await Press(view, 10, 0, 0, 0);
        Assert.Contains("coincident circle1.center origin", Text(view));
        Assert.Equal(5, ViewOf(view).Solution.Entities.OfType<Kerf.Sketching.SketchLine>().Count());
        Clean(view);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_corner_is_filleted_through_the_view_and_a_click_well_off_it_rounds_nothing()
    {
        var (window, view) = await Framed(Core.Sketching.Drawing.Rectangle, new(-5, -5, 0), new(45, 25, 0));
        await Choose(view, SketchTool.Fillet);
        await Press(view, 40, 4, 20, 0); // twenty pixels off the right side, in the open: beyond the reach
        Assert.Empty(view.Store.State.Sketching!.Chosen);
        Assert.Empty(view.Store.State.Sketching!.Clicks);
        await Press(view, 40, 0); // three pixels off the corner
        Assert.Equal(["bottom", "right"], view.Store.State.Sketching!.Chosen);
        await Press(view, 44, 0, 0, 0); // 4 from the corner at a right angle: radius 4
        var arc = Assert.Single(ViewOf(view).Solution.Entities.OfType<Kerf.Sketching.SketchArc>());
        Assert.Equal(4, arc.Radius, 1);
        Assert.Equal(0, ViewOf(view).Solution.DegreesOfFreedom);
        Clean(view);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Whats_selected_is_mirrored_through_the_view_about_the_line_clicked()
    {
        var (window, view) = await Framed("line axis (0, -20) (0, 20) construction\nfix axis\nline a (5, 0) (15, 5)", new(-20, -20, 0), new(20, 20, 0));
        await Press(view, 10, 2.5); // a, with Select
        Assert.Equal(["a"], view.Store.State.Sketching!.Selected);
        await Choose(view, SketchTool.Mirror);
        await Press(view, 0, 15); // three pixels off the axis
        Assert.Contains("symmetric a.start line1.start about axis", Text(view));
        Clean(view);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_piece_is_trimmed_through_the_view()
    {
        var (window, view) = await Framed("line h (0, 0) (40, 0)\nline v (30, -10) (30, 10)\nfix v\nfix h.start\nhorizontal h", new(-5, -12, 0), new(45, 12, 0));
        await Choose(view, SketchTool.Trim);
        await Press(view, 35, 0);
        Assert.Contains("line h (0, 0) (30, 0)", Text(view));
        Clean(view);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_line_is_extended_through_the_view()
    {
        var (window, view) = await Framed("line a (0, 0) (10, 0)\nline wall (30, -10) (30, 10)\nfix wall\nfix a.start\nhorizontal a", new(-5, -12, 0), new(35, 12, 0));
        await Choose(view, SketchTool.Extend);
        await Press(view, 9, 0);
        Assert.Contains("line a (0, 0) (30, 0)", Text(view));
        Assert.Contains("on a.end wall", Text(view));
        Clean(view);
        window.Close();
    }
}
