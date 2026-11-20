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
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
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
        foreach (var (tool, _, key, shift, keys) in ModelView.SketchTools)
        {
            window.KeyPress(key, shift ? RawInputModifiers.Shift : RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyRelease(key, shift ? RawInputModifiers.Shift : RawInputModifiers.None, PhysicalKey.None, null);
            await Settle(view);
            // Mirror with nothing selected stays where it was, saying what to do.
            Assert.True(tool == SketchTool.Mirror ? view.Store.State.Sketching!.Said!.Problem : view.Store.State.Sketching!.Tool == tool, $"{keys} didn't choose {tool}");
        }

        // A fillet's radius typed: E, the corner, then a figure starts the radius, and letters are part of it.
        Type(window, Key.E, PhysicalKey.E, "e");
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(40, 0), 1, true, false));
        await Settle(view);
        Type(window, Key.D4, PhysicalKey.Digit4, "4");
        Type(window, Key.X, PhysicalKey.X, "x"); // part of the size, not Trim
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
        Type(window, Key.X, PhysicalKey.X, "x");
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
    [InlineData("sketch-centre-rectangle", SketchTool.CentreRectangle, 20, 10)]
    [InlineData("sketch-polygon", SketchTool.Polygon, 15, 4)]
    [InlineData("sketch-fillet", SketchTool.Fillet, 34, 0)]
    [InlineData("sketch-mirror", SketchTool.Select, 0, 0)]
    [InlineData("sketch-trim", SketchTool.Trim, 36, 0)]
    [InlineData("sketch-extend", SketchTool.Extend, 14, 0)]
    public async Task The_guides_pictures_of_the_tools_show_them_at_work(string scene, SketchTool tool, double x, double y)
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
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

        await run;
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
        var items = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles()).PaletteCommands();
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
}
