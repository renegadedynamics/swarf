using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The app says a sketch's snapshot filled (D11, C20): once, in its message bar, for a file whose sketch owed it, and
/// never for one that didn't (the guide's model-edge pictures are filled before they are opened, so they show nothing).
/// Through the app's own view, on Avalonia's headless platform.
/// </summary>
public sealed class SnapshotNoticeUiTests
{
    private static async Task<(Window Window, MainView View)> Open(Graph graph)
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        await view.OpenExampleAsync(graph, "Model edges");
        await Settle(window, view);
        return (window, view);
    }

    private static async Task Settle(Window window, MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            Assert.True(DateTime.UtcNow < deadline, "The app didn't settle.");
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static int Notices(MainView view) => view.GetVisualDescendants().OfType<TextBlock>()
        .Count(t => t.Name == "BannerText" && t.IsEffectivelyVisible && t.Text?.Contains("had model edges with no remembered place", StringComparison.Ordinal) == true);

    private static Graph Unfilled() => FileCompatibilityTests.Forms().Single(f => f.Name == "sketch-with-model-edges").Graph;

    [AvaloniaFact]
    public async Task An_owing_file_shows_the_notice_once_and_a_filled_one_shows_none()
    {
        var (window, view) = await Open(Unfilled());
        Assert.Equal(1, Notices(view));
        // A change made after: worked out again, the sketch already filled, nothing said again.
        view.Store.Dispatch(s => Commands.SetArgument(s, s.Graph.Nodes[0].Id, "length", new Literal(new NumberValue(50, Dimension.Length))));
        await Settle(window, view);
        Assert.Equal(1, Notices(view));
        window.Close();

        var (filledWindow, filled) = await Open(await Sel.Filled(Unfilled()));
        Assert.Equal(0, Notices(filled));
        filledWindow.Close();
    }

    [AvaloniaFact]
    public async Task The_guides_model_edge_pictures_show_no_notice()
    {
        // DocScenes builds its sketch with no places, and fills it before opening, as the examples and kept files are.
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        await DocScenes.Run(view, "model-edge-boss");
        await Settle(window, view);
        Assert.Equal(0, Notices(view));
        window.Close();
    }
}
