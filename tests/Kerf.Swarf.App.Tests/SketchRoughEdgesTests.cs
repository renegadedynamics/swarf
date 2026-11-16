using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Kerf.Swarf.Viewer.Drawing;
using Xunit;
using SketchDrawing = Kerf.Swarf.Core.Sketching.Drawing;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Sketch mode's rough edges (release 0.1.0, B10): a dimension's label placed by hand and kept in the drawing; a tangent
/// arc from a line's end; a line's end selected by itself; the faces keeping up with a drag; the notes drawn sharp. Each
/// through the app, with the pointer on the viewer as a maker's would be, and its commands on their own.
/// </summary>
public sealed class SketchRoughEdgesTests
{
    private static readonly Registry Registry = Registry.Default;

    // ----- The app, headless, with a constrained sketch in sketch mode, the view looking straight down at it.

    private static async Task<MainView> Sketching(string drawing)
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var row = Row.Create(Flow.ConstrainedSketch, 1, ("drawing", new Literal(new TextValue(drawing)))).WithBlocks(Block.Of("dimensions"));
        view.Store.Dispatch(_ => Commands.Opened(Sheet.Of(row), "sketch.swarf"));
        view.Store.Dispatch(s => SketchCommands.Enter(s, row.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.LookAlong(new Vector3(0, 0, -1), animate: false);
        return view;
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

    // Where a point of the sketch is on screen.
    private static Vector2 Screen(MainView view, double x, double y) =>
        view.Model.Session.Camera.Project(new Vector3((float)x, (float)y, 0), view.Model.Session.Width, view.Model.Session.Height)!.Value;

    private static void Click(MainView view, Vector2 at, Viewer.Modifiers modifiers = Viewer.Modifiers.None)
    {
        view.Model.Session.PointerDown(at.X, at.Y, Viewer.PointerButton.Left, modifiers);
        view.Model.Session.PointerUp(at.X, at.Y, Viewer.PointerButton.Left, modifiers);
    }

    private static string Text(AppState s) => ((TextValue)((Literal)s.Sheet.Rows[0].Arguments["drawing"]).Value).Text;

    private static SketchView View(AppState s) => SketchView.Of(s, s.Sheet.Rows[0].Id)!;

    // The new row's 40 × 20 rectangle, its corner fixed at the origin, with some of its lines taken out.
    private static string Rectangle(params string[] without) =>
        string.Join('\n', SketchDrawing.Rectangle.Split('\n').Where(l => !without.Contains(l.Trim())));

    // ----- 3. A line's end selected by itself

    [Fact]
    public async Task Near_a_lines_end_a_click_selects_the_end_and_it_can_be_constrained_by_itself()
    {
        var store = await StoreSketching(Rectangle("length left = 20 mm")); // its height free
        await Click(store, 40.3, 20.2); // near the top right corner: right.end and top.start meet there
        var corner = Assert.Single(store.State.Sketching!.Selected);
        Assert.Contains(corner, new[] { "right.end", "top.start" });
        var offers = SketchCommands.Offers(store.State).Select(o => o.Id).ToList();
        Assert.Contains("fix", offers);
        Assert.DoesNotContain("construction", offers); // that's for whole lines
        // Drawn selected: a small square round the corner, in the selection's colour.
        Assert.Contains(View(store.State).Lines, l => l.Kind == SketchMark.Selected && Vector3.Distance(l.From, new Vector3(40, 20, 0)) < 2);

        // With the bottom's start added, a distance between the two points: the height is held again.
        await Click(store, 0.2, -0.3, adding: true);
        Assert.Equal(2, store.State.Sketching!.Selected.Count);
        Assert.Contains("distance", SketchCommands.Offers(store.State).Select(o => o.Id));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "distance"));
        await store.Settle();
        Assert.Contains($"distance {corner} ", Text(store.State));
        Assert.Equal("Fully constrained.", View(store.State).State);

        // In the middle of the line, the line.
        await Click(store, 20, 0.2);
        Assert.Equal(["bottom"], store.State.Sketching!.Selected);
    }

    [Fact]
    public async Task Deleting_a_selected_end_deletes_its_line()
    {
        var store = await StoreSketching(Rectangle());
        await Click(store, 40.2, -0.2);
        var end = Assert.Single(store.State.Sketching!.Selected);
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "delete"));
        await store.Settle();
        Assert.DoesNotContain($"line {end.Split('.')[0]} ", Text(store.State));
    }

    [AvaloniaFact]
    public async Task Clicking_in_the_view_near_a_corner_selects_the_corner_and_its_toolbar_offers_fix()
    {
        var view = await Sketching(Rectangle());
        Click(view, Screen(view, 40, 0) + new Vector2(3, -2)); // three pixels off the corner
        await Settle(view);
        Assert.Contains(Assert.Single(view.Store.State.Sketching!.Selected), new[] { "bottom.end", "right.start" });
        Assert.NotNull(view.Model.Session.ToolbarLayout());
        Assert.Contains(SketchCommands.Offers(view.Store.State), o => o.Id == "fix");
    }

    // ----- 5. The notes drawn sharp

    [AvaloniaFact]
    public void A_note_is_drawn_on_whole_pixels_at_its_size_with_the_apps_small_text()
    {
        foreach (var scale in new[] { 1.0, 1.25, 2.0 })
        {
            foreach (var text in new[] { "H", "40", "width 40" })
            {
                // Its pill on whole pixels wherever its point falls, and its texture's cell exactly the pill's size.
                var rect = NoteLayout.Rect(new Vector2(101.37f, 57.81f), text, scale);
                Assert.Equal(Math.Round(rect.X), rect.X);
                Assert.Equal(Math.Round(rect.Y), rect.Y);
                var (w, h) = NoteLayout.Size(text, scale);
                Assert.Equal((w, h), ((int)rect.Width, (int)rect.Height));

                // The text drawn at the app's small size, not shrunk from a bigger cell: about a capital's height.
                var (rgba, width, height) = AvaloniaLabels.Draw([text], w, h, NoteLayout.TextSize * scale);
                Assert.Equal((w, h), (width, height));
                var ink = Enumerable.Range(0, height).Count(y => Enumerable.Range(0, width).Any(x => rgba[(y * width + x) * 4 + 3] > 64));
                Assert.InRange(ink, (int)(6 * scale), (int)Math.Ceiling(12 * scale));
            }
        }
    }

    // ----- Helpers for the commands on their own

    private static async Task<PumpedStore> StoreSketching(string drawing)
    {
        var store = new PumpedStore();
        var row = Row.Create(Flow.ConstrainedSketch, 1, ("drawing", new Literal(new TextValue(drawing)))).WithBlocks(Block.Of("dimensions"));
        store.Dispatch(_ => Commands.Opened(Sheet.Of(row), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, row.Id));
        await store.Settle();
        return store;
    }

    private static async Task Click(PumpedStore store, double x, double y, bool adding = false)
    {
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, y), tolerance: 1, snapping: true, adding));
        await store.Settle();
    }
}
