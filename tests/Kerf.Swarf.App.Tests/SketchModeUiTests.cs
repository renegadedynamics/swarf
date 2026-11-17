using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Sketch mode in the app (C20, part 3): in from the inspector, its bar, its keys, out with Finish.</summary>
public sealed class SketchModeUiTests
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

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [AvaloniaFact]
    public async Task In_from_the_inspector_the_bar_shows_keys_choose_tools_and_Delete_leaves_the_node_alone()
    {
        var (window, view) = Open();
        await view.OpenExampleAsync(Examples.ConstrainedLink(), "Constrained link example");
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[1].Id));
        await Settle(view);
        Click(Find<Button>(view, "SketchMode"));
        await Settle(view);

        Assert.NotNull(view.Store.State.Sketching);
        Assert.True(Find<Border>(view, "SketchBar").IsVisible);
        Assert.NotNull(view.Model.Session.DrawingPlane);
        Assert.Contains("Click lines, circles, arcs and points", Find<TextBlock>(view, "SketchHint").Text);

        window.KeyPress(Key.L, RawInputModifiers.None, PhysicalKey.L, "l");
        await Settle(view);
        Assert.Equal(SketchTool.Line, view.Store.State.Sketching!.Tool);
        Assert.True(Find<ToggleButton>(view, "SketchLine").IsChecked);

        var nodes = view.Store.State.Graph.Nodes.Count;
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await Settle(view);
        Assert.Equal(nodes, view.Store.State.Graph.Nodes.Count); // the node is still there

        Click(Find<Button>(view, "SketchFinish"));
        await Settle(view);
        Assert.Null(view.Store.State.Sketching);
        Assert.False(Find<Border>(view, "SketchBar").IsVisible);
        Assert.Null(view.Model.Session.DrawingPlane);
    }

    [AvaloniaFact]
    public async Task The_inspector_lists_every_constraint_with_a_cross_that_removes_it()
    {
        var (_, view) = Open();
        await view.OpenExampleAsync(Examples.ConstrainedLink(), "Constrained link example");
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[1].Id));
        await Settle(view);
        Click(Find<Button>(view, "Remove.horizontal1"));
        await Settle(view);
        var node = view.Store.State.Graph.Nodes[1];
        var text = ((Kerf.Swarf.Core.Values.TextValue)((Kerf.Swarf.Core.Graphs.Literal)node.Arguments["drawing"]).Value).Text;
        Assert.DoesNotContain("horizontal top", text);
        // Without it the slot can turn: said.
        Assert.Contains(view.Store.State.ResultOf(node.Id)!.Warnings, w => w.StartsWith("Not fully constrained", StringComparison.Ordinal));
    }
}
