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
