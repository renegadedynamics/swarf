using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The keyboard pointer in sketch mode, through the app's own view (pick by keys, piece A; C15's "Enter, while the
/// pointer is out"): a spline's control points clicked by keys, finished by a click by a key on its last point again, as
/// the mouse's click there finishes it, and the same drawing as the mouse makes at the same pixels. Piece B gives the
/// clicks their key (Enter); here the session's own click by a key is called, which Enter will call.
/// </summary>
public sealed class KeyPointerSketchUiTests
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

    // The headless view at a real size, looking straight down on the sketch, with the Spline tool chosen.
    private static async Task<(Window Window, MainView View)> Spline()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var sketch = Core.Sketching.SketchNodes.Create("");
        await view.OpenExampleAsync(Core.Graphs.Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(view);
        var session = view.Model.Session;
        session.Resize(1000, 800, 1);
        session.LookAlong(new Vector3(0, 0, -1), animate: false);
        session.Fit(new Kerf.Swarf.Scene.Bounds(new(-5, -15, 0), new(35, 15, 0)), animate: false);
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Spline));
        await Settle(view);
        return (window, view);
    }

    private static string Text(MainView view) => Core.Sketching.SketchNodes.Text(view.Store.State.Graph.Nodes[0]).Text;

    private static void Walk(Viewer.ViewerSession s, Vector2 to)
    {
        for (var guard = 0; guard < 400; guard++)
        {
            var at = s.PointerAt!.Value;
            var (dx, dy) = (to.X - at.X, to.Y - at.Y);
            if (Math.Abs(dx) < Viewer.ViewerSession.PointerStep && Math.Abs(dy) < Viewer.ViewerSession.PointerStep)
            {
                return;
            }

            s.MoveKeyPointer(Math.Abs(dx) >= Math.Abs(dy) ? dx < 0 ? Viewer.PointerWay.Left : Viewer.PointerWay.Right
                                 : dy < 0 ? Viewer.PointerWay.Up : Viewer.PointerWay.Down);
        }

        Assert.Fail("The pointer never got there.");
    }

    [AvaloniaFact]
    public async Task A_spline_clicked_by_keys_is_finished_by_a_click_on_its_last_point_again_as_the_mouses_is()
    {
        var (window, view) = await Spline();
        var session = view.Model.Session;
        Vector2 Screen(double x, double y) => session.Camera.Project(new Vector3((float)x, (float)y, 0), session.Width, session.Height)!.Value;

        Assert.True(session.ShowKeyPointer());
        var pixels = new List<(double X, double Y)>();
        foreach (var (x, y) in new[] { (0.0, 0.0), (10.0, 10.0), (20.0, -10.0), (30.0, 0.0) })
        {
            Walk(session, Screen(x, y));
            pixels.Add(session.PointerAt!.Value);
            Assert.True(session.KeyClick(Viewer.Modifiers.Alt)); // placed where the pointer is, nothing inferred
            await Settle(view);
        }

        Assert.Equal(4, view.Store.State.Sketching!.Clicks.Count);
        // The last point again, at once: a click on it finishes the spline, never taken for half of a double-click.
        Assert.True(session.KeyClick(Viewer.Modifiers.Alt));
        await Settle(view);
        Assert.Empty(view.Store.State.Sketching!.Clicks);
        var byKeys = Text(view);
        Assert.Contains("spline spline1", byKeys, StringComparison.Ordinal);
        window.Close();

        // The mouse at the same pixels, its last click on the last point again, makes the same drawing.
        var (window2, mouse) = await Spline();
        var twin = mouse.Model.Session;
        foreach (var (x, y) in pixels.Append(pixels[^1]))
        {
            twin.PointerMove(x, y, Viewer.Modifiers.Alt);
            twin.PointerDown(x, y, Viewer.PointerButton.Left, Viewer.Modifiers.Alt);
            twin.PointerUp(x, y, Viewer.PointerButton.Left, Viewer.Modifiers.Alt);
            await Settle(mouse);
        }

        Assert.Equal(byKeys, Text(mouse));
        window2.Close();
    }
}
