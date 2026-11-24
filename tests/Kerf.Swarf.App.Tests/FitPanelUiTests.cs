using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Check fit in the app: run from the palette or the view's menu, off the UI thread; the pair listed with its words, heard,
/// drawn over the model and framed when chosen; out of date and off the model after an edit; only the pairs among the
/// bodies picked on, where faces are picked on them; the least gap kept on the machine.
/// </summary>
public sealed class FitPanelUiTests
{
    private static (Window Window, MainView View, MemoryPreferences Preferences) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var preferences = new MemoryPreferences();
        view.UsePreferences(preferences);
        var window = new Window { Width = 1280, Height = 860, Content = view };
        window.Show();
        return (window, view, preferences);
    }

    private static Task Settle(Window window, MainView view) => FocusKeysUiTests.Settle(window, view);

    private static Node Made(MainView view, string op, params (string, Argument)[] arguments) => Node.Create(op, view.Store.Registry.Find(op)!.Version, arguments);

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // A list of cubes 10 mm a side, each moved along X by the figures given: the model's result, each cube a body.
    private static Graph Cubes(MainView view, params double[] at)
    {
        var outside = new List<Node>();
        var items = new List<Node>();
        for (var i = 0; i < at.Length; i++)
        {
            var cube = Made(view, "part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10))).WithName($"cube{i}");
            outside.Add(cube);
            items.Add(Made(view, "op.move", ("shape", new NodeReference(cube.Id)), ("by", Literals.Vector(at[i], 0, 0))).WithName($"part{i}"));
        }

        var list = Made(view, Flow.List).WithName("parts").WithBlocks(Block.Of("items", [.. items]));
        return Graph.Of([.. outside, list]);
    }

    // Runs Check fit as the palette does, and waits for it off the UI thread.
    private static async Task Run(Window window, MainView view)
    {
        var running = view.Model.Fit.OpenAndRunAsync();
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!running.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(DateTime.UtcNow < deadline, "Check fit didn't finish.");
        }

        await running;
        await Settle(window, view);
    }

    [AvaloniaFact]
    public async Task Two_parts_touching_are_listed_heard_drawn_framed_and_out_of_date_after_an_edit()
    {
        var (window, view, _) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Cubes(view, 0, 10), "cubes.swarf"));
        await Settle(window, view);
        string? heard = null;
        view.Model.Fit.Heard += said => heard = said;
        // From the palette, and the view's own menu, the same command.
        Assert.Contains(view.PaletteCommands(), c => c.Key == MainView.CheckFitTitle);
        Assert.Contains(MainView.ViewOwnMenu.SelectMany(g => g), k => k == MainView.CheckFitTitle);

        await Run(window, view);
        var fit = view.Model.Fit;
        Assert.True(fit.IsVisible);
        var report = Assert.IsType<FitReport>(fit.Report);
        var pair = Assert.Single(report.Pairs);
        Assert.Equal(FitKind.Touching, pair.Kind);
        Assert.Equal("Check fit: 1 pair touches; nothing overlaps.", heard);
        Assert.Equal("1 pair touches; nothing overlaps", FocusKeysUiTests.Find<TextBlock>(view, "FitChecksSummary").Text);
        var row = FocusKeysUiTests.Find<Button>(view, "FitPair0");
        Assert.StartsWith("Warning: Part0 and part1 touch, face to face over 100 mm²", AutomationProperties.GetName(row));
        // Over the model: the contact's edges, labelled.
        var mark = Assert.Single(view.Model.Session.Measures, m => m.Label == "touching");
        Assert.NotEmpty(mark.Lines);
        Assert.Equal(5, mark.LabelAt.X, 4);

        // Chosen: framed, and drawn as chosen.
        fit.Choose(0);
        await Settle(window, view);
        Assert.Contains(view.Model.Session.Measures, m => m.Label == "touching");

        // An edit: out of date, and off the model, as it may no longer be true.
        var parts = view.Store.State.Graph.Nodes[^1];
        view.Store.Dispatch(s => Commands.Rename(s, parts.Id, "pieces"));
        await Settle(window, view);
        Assert.True(fit.Stale);
        Assert.DoesNotContain(view.Model.Session.Measures, m => m.Label == "touching");
        Assert.Contains("out of date", FocusKeysUiTests.Find<TextBlock>(view, "FitChecksSummary").Text);
        window.Close();
    }

    [AvaloniaFact]
    public async Task With_faces_picked_on_two_parts_only_their_pair_is_checked()
    {
        var (window, view, _) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Cubes(view, 0, 10, 20), "cubes.swarf"));
        await Settle(window, view);
        var items = Bodies.Drawn(Shown.For(view.Store.State));
        Assert.Equal(3, items.Count);
        view.Store.Dispatch(s => s with
        {
            Picked = new HashSet<Scene.ElementRef> { new(items[0].Id, Scene.ElementKind.Face, 0), new(items[2].Id, Scene.ElementKind.Face, 0) },
        });
        Assert.Equal(["part0", "part2"], FitPanel.PickedBodies(view.Store.State));
        await Run(window, view);
        var report = Assert.IsType<FitReport>(view.Model.Fit.Report);
        Assert.Equal(1, report.Looked); // part0 and part2 alone: 10 mm apart, clear by their boxes
        Assert.Equal(1, report.Clear);
        Assert.Contains("the pairs among part0, part2", string.Join(" ", view.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text)));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_least_gap_is_kept_on_the_machine_and_the_check_runs_again_with_it()
    {
        var (window, view, preferences) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Cubes(view, 0, 10.3), "cubes.swarf"));
        await Settle(window, view);
        await Run(window, view);
        Assert.Equal("nothing overlaps, touches or comes closer than 0.2 mm", view.Model.Fit.Report!.Counted);
        var box = FocusKeysUiTests.Find<TextBox>(view, "FitFigureGap");
        Assert.Equal("Least gap between parts", Assert.IsType<TextBlock>(AutomationProperties.GetLabeledBy(box)).Text);
        box.Text = "0.5";
        box.Focus();
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (view.Model.Fit.Running || view.Model.Fit.Report?.Gap != 0.5)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(DateTime.UtcNow < deadline, "Check fit didn't run again.");
        }

        Assert.Equal("0.5", preferences.Get("fit.gap"));
        Assert.Equal(FitKind.TooClose, Assert.Single(view.Model.Fit.Report!.Pairs).Kind);
        Assert.Equal(0.5, Printer.Load(preferences).Gap);
        window.Close();
    }
}
