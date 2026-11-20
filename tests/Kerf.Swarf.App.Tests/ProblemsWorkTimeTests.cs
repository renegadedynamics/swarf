using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a failure costs every change to the app's state while it's selected, on the largest example with a fillet that
/// fails on all its edges: working out what the view shows (Shown.For, on every change), and a result arriving while the
/// problems list is closed. Written to problems-work-time.txt in the test output for the pull request; the test fails only
/// if the work is grossly slow, not on the noise of a busy machine.
/// </summary>
public sealed class ProblemsWorkTimeTests
{
    [AvaloniaFact]
    public async Task A_selected_failure_costs_a_state_change_little_on_the_largest_example()
    {
        // The bracket, and a fillet after it too large for every edge: Kerf names many places.
        var w = new FileWorkspace(Examples.Bracket());
        var tools = new AssistantTools(w);
        await tools.Add("op.fillet", new Dictionary<string, string> { ["edges"] = "edges()", ["radius"] = "50 mm" }, name: "round",
                        cancellationToken: TestContext.Current.CancellationToken);
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1280, Height = 800, Content = view };
        window.Show();
        await view.OpenExampleAsync(w.State.Graph, "Bracket");
        await Settle(view);
        var round = view.Store.State.Graph.Nodes[^1].Id;
        view.Store.Dispatch(s => Commands.Select(s, round));
        await Settle(view);
        var places = view.Store.State.ResultOf(round) is Core.Values.ErrorValue e ? e.Where.Count : -1;
        view.Model.Problems.IsVisible = false;

        // What the view shows, worked out as it is on every change to the state.
        const int times = 200;
        var state = view.Store.State;
        Shown.For(state);
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < times; i++)
        {
            Shown.For(state);
        }

        var shown = clock.Elapsed.TotalMilliseconds / times;

        // A result arriving (the same results, anew) with the list closed: everything the app does about it.
        const int arrivals = 50;
        clock.Restart();
        for (var i = 0; i < arrivals; i++)
        {
            view.Store.Dispatch(s => s with { Results = s.Results.ToDictionary(r => r.Key, r => r.Value) });
            Dispatcher.UIThread.RunJobs();
        }

        var arrived = clock.Elapsed.TotalMilliseconds / arrivals;
        var report = $"The bracket with a fillet failing on {places} places, the fillet selected, the problems list closed:\n" +
                     $"  working out what the view shows (each state change): {shown:F3} ms, mean of {times}\n" +
                     $"  a result arriving, all the app does about it: {arrived:F3} ms, mean of {arrivals}\n";
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "problems-work-time.txt"), report);
        TestContext.Current.TestOutputHelper?.WriteLine(report);
        Assert.True(places > 0, report);
        Assert.True(shown < 50 && arrived < 500, report);
        window.Close();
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
}
