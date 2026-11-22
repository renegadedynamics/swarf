using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Collapsing and expanding nodes in the graph panel (C8, folding), through the app's controls.</summary>
public sealed class FoldingUiTests
{
    private readonly FakeFiles _files = new();

    private (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), _files);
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

    private static bool Has(Visual root, string name) => root.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [AvaloniaFact]
    public async Task An_opened_graph_is_collapsed_and_an_arrow_expands_a_node()
    {
        var (window, view) = Open();
        await view.OpenExampleAsync(Examples.Spacer(), "Spacer example");
        await Settle(view);

        // inputs and derived are groups: collapsed, what they hold hidden.
        Assert.True(Has(view, "Node1"));
        Assert.False(Has(view, "Node1.nodes.1"));
        Assert.False(Has(view, "Fold3")); // the plate has no blocks: no arrow
        var graph = view.Store.State.Graph;

        Click(Find<Button>(view, "Fold1"));
        await Settle(view);
        Assert.True(Has(view, "Node1.nodes.1"));
        Assert.False(Has(view, "Node2.nodes.1")); // only the one node

        Click(Find<Button>(view, "Fold1"));
        await Settle(view);
        Assert.False(Has(view, "Node1.nodes.1"));
        Assert.Same(graph, view.Store.State.Graph); // folding isn't an edit
        Assert.False(view.Store.State.CanUndo);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Right_expands_the_selected_node_and_Left_collapses_it()
    {
        var (window, view) = Open();
        await view.OpenExampleAsync(Examples.Spacer(), "Spacer example");
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[0].Id));
        await Settle(view);

        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        await Settle(view);
        Assert.True(Has(view, "Node1.nodes.1"));

        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        await Settle(view);
        Assert.Equal(view.Store.State.Graph.Nodes[0].Block("nodes")!.Nodes[0].Id, view.Store.State.Selected);

        // Left from a node inside goes up to its group; Left again collapses it.
        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        await Settle(view);
        Assert.Equal(view.Store.State.Graph.Nodes[0].Id, view.Store.State.Selected);
        Assert.False(Has(view, "Node1.nodes.1"));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_collapsed_node_marks_a_failure_inside_it()
    {
        var (window, view) = Open();
        // A group holding a cut with no tool, which fails.
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, Flow.Group));
        var owner = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.AddInto(s, view.Store.Registry, "op.cut", owner, "nodes"));
        await Settle(view);
        Assert.False(Has(view, "FailedInside2")); // expanded: the failure shows on its own node

        view.Store.Dispatch(Commands.CollapseAll);
        await Settle(view);
        Assert.False(Has(view, "Node2.nodes.1"));
        Assert.True(Has(view, "FailedInside2"));
        Assert.Contains("1 node inside failed", ToolTip.GetTip(Find<Control>(view, "FailedInside2"))?.ToString());
        window.Close();
    }

    [AvaloniaFact]
    public async Task Selecting_a_hidden_node_expands_what_holds_it()
    {
        var (window, view) = Open();
        await view.OpenExampleAsync(Examples.Spacer(), "Spacer example");
        await Settle(view);
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[1].Block("nodes")!.Nodes[0].Id)); // as a pick or Claude would
        await Settle(view);
        Assert.True(Has(view, "Node2.nodes.1"));
        Assert.False(Has(view, "Node1.nodes.1"));
        window.Close();
    }
}

/// <summary>A list or a group shown whole in the view, and exported as shown (C8, 0.2.0).</summary>
public sealed class GroupViewUiTests
{
    private readonly FakeFiles _files = new();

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

    [AvaloniaFact]
    public async Task A_list_shows_each_item_in_the_view_and_exports_them_together()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), _files);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, Flow.List));
        var list = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.AddInto(s, registry, "part.box", list, "items"));
        view.Store.Dispatch(s => Commands.AddInto(s, registry, "part.cylinder", list, "items"));
        view.Store.Dispatch(s => Commands.Select(s, list));
        await Settle(view);

        var items = view.Model.Session.Scene.Items;
        Assert.Equal(2, items.Count);
        Assert.Equal(view.Store.State.Graph[list].Block("items")!.Nodes.Select(r => r.Id.Value), items.Select(i => i.Id));
        Assert.Contains("2 shapes together. Select one to pick on it, or point at one and press Q to focus on it among the rest.", view.Model.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ViewStatus").Text);

        await view.ExportShapeAsync(Core.Export.ShapeFormat.Stl);
        Assert.NotNull(_files.Exported);
        Assert.StartsWith("Exported node 1's result as Model.stl: 2 bodies, ", view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "BannerText").Text);
        window.Close();
    }
}
