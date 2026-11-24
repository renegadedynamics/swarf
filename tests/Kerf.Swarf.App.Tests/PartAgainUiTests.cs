using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The two answers to a List's item that is an earlier item's part again (C8, the owner's ruling of 24 November 2026), as
/// the maker meets them: the warning in the problems list and on the node in the inspector, under it Edit it in place and
/// Keep both, it's a copy, each one undo step; an item kept as a copy says so, with the way back. On Avalonia's headless
/// platform (no window opens); a fresh window for each case.
/// </summary>
public sealed class PartAgainUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Window Window, MainView View, NodeId Moved) Open()
    {
        var box = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("box");
        var lid = Node.Create("part.box", 1, ("length", Mm(30)), ("width", Mm(16)), ("height", Mm(4))).WithName("lid");
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(lid.Id)), ("by", Literals.Vector(50, 0, 0))).WithName("moved");
        var graph = Graph.Of(Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", box, lid, moved)));
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        view.Store.Dispatch(_ => Commands.Opened(graph, "parts.swarf"));
        return (window, view, moved.Id);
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
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static bool Has<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Any(c => c.Name == name && c.IsEffectivelyVisible);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static async Task Select(MainView view, NodeId id)
    {
        view.Store.Dispatch(s => Commands.Select(s, id));
        await Settle(view);
    }

    [AvaloniaFact]
    public async Task Edit_it_in_place_from_the_inspector_leaves_the_part_once_and_undo_puts_it_back()
    {
        var (window, view, moved) = Open();
        await Settle(view);
        var before = GraphFile.Write(view.Store.State.Graph);
        Assert.Equal(1, view.Model.Problems.Current.Warnings);
        Assert.Equal(PartAgain.Code, Assert.Single(view.Model.Problems.Current.Items).Code);

        await Select(view, moved);
        Assert.StartsWith("lid appears twice in parts", Find<TextBlock>(view, "Result.warning").Text, StringComparison.Ordinal);
        Assert.Equal(Commands.EditInPlaceTitle, Find<Button>(view, "EditInPlace").Content);
        Click(Find<Button>(view, "EditInPlace"));
        await Settle(view);

        var graph = view.Store.State.Graph;
        Assert.Equal("lid_drawn", graph.Nodes[0].Name);
        Assert.Equal(2, graph.Nodes[1].Block("items")!.Nodes.Count);
        Assert.Equal(0, view.Model.Problems.Current.Warnings);
        Assert.False(Has<Button>(view, "EditInPlace"));

        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Equal(before, GraphFile.Write(view.Store.State.Graph));
        Assert.Equal(1, view.Model.Problems.Current.Warnings);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Keep_both_from_the_inspector_keeps_it_as_a_copy_said_there_with_the_way_back()
    {
        var (window, view, moved) = Open();
        await Settle(view);
        await Select(view, moved);
        Click(Find<Button>(view, "KeepBoth"));
        await Settle(view);

        Assert.True(view.Store.State.Graph[moved].Copy);
        Assert.Equal(0, view.Model.Problems.Current.Warnings);
        Assert.False(Has<Button>(view, "KeepBoth"));
        Assert.StartsWith("Kept as a copy", Find<TextBlock>(view, "Result.copy").Text, StringComparison.Ordinal);

        Click(Find<Button>(view, "NotACopy"));
        await Settle(view);
        Assert.False(view.Store.State.Graph[moved].Copy);
        Assert.Equal(1, view.Model.Problems.Current.Warnings);
        Assert.True(Has<Button>(view, "KeepBoth"));
        window.Close();
    }
}
