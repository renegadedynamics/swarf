using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The keys that delete the selected node. A Mac's delete key arrives as Backspace, so on a Mac Backspace deletes the
/// node as Delete does (fn+delete); on other platforms Backspace never deletes a node, as in their own apps. Neither key
/// is the node's while the maker is typing: in a text box, with text selected, or with the focus in the palette, the
/// chat panel or an inspector field. Through the app's controls, on Avalonia's headless platform, which has a PC's keys,
/// so the Mac's are asked for.
/// </summary>
public sealed class DeleteKeyUiTests
{
    private static async Task<(Window Window, MainView View)> Open(bool mac)
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles()) { BackspaceDeletesNode = mac };
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        // block, then round, which fails and which nothing uses; round selected.
        await DocScenes.Failure(view, "failure-named");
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

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name} is showing.");

    private static async Task Press(Window window, MainView view, Key key)
    {
        window.KeyPress(key, RawInputModifiers.None, key == Key.Back ? PhysicalKey.Backspace : PhysicalKey.Delete, null);
        window.KeyRelease(key, RawInputModifiers.None, key == Key.Back ? PhysicalKey.Backspace : PhysicalKey.Delete, null);
        await Settle(window, view);
    }

    private static int Count(MainView view) => Tree.AllNodes(view.Store.State.Graph).Count;

    private static void FocusGraph(MainView view) => view.GetVisualDescendants().OfType<GraphPanel>().Single().Focus();

    [AvaloniaFact]
    public async Task On_a_Mac_Backspace_deletes_the_selected_node_from_the_node_list()
    {
        var (window, view) = await Open(mac: true);
        FocusGraph(view);
        var count = Count(view);
        await Press(window, view, Key.Back);
        Assert.Equal(count - 1, Count(view));
        Assert.DoesNotContain(Tree.AllNodes(view.Store.State.Graph), n => n.Name == "round");
        window.Close();
    }

    [AvaloniaFact]
    public async Task On_a_Mac_Backspace_on_a_node_others_use_asks_first_as_Delete_does()
    {
        var (window, view) = await Open(mac: true);
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[0].Id));
        FocusGraph(view);
        await Settle(window, view);
        var count = Count(view);
        await Press(window, view, Key.Back);
        Assert.StartsWith("Delete block?", Find<TextBlock>(view, "BannerText").Text, StringComparison.Ordinal);
        Assert.Equal(count, Count(view));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Elsewhere_Backspace_leaves_the_node_and_Delete_deletes_it()
    {
        var (window, view) = await Open(mac: false);
        FocusGraph(view);
        var count = Count(view);
        await Press(window, view, Key.Back);
        Assert.Equal(count, Count(view));
        await Press(window, view, Key.Delete);
        Assert.Equal(count - 1, Count(view));
        window.Close();
    }

    [AvaloniaFact]
    public async Task On_a_Mac_Backspace_in_the_problems_list_deletes_the_problems_node()
    {
        var (window, view) = await Open(mac: true);
        view.Model.Problems.IsVisible = true;
        await Settle(window, view);
        view.Model.Problems.FocusCurrent();
        await Settle(window, view);
        Assert.True(view.Model.Problems.IsKeyboardFocusWithin);
        var count = Count(view);
        await Press(window, view, Key.Back);
        Assert.Equal(count - 1, Count(view));
        window.Close();
    }

    /// <summary>Neither key deletes the node while the focus is where the maker types or selects text.</summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Neither_key_deletes_the_node_while_typing_selecting_text_or_in_a_field(bool mac)
    {
        var (window, view) = await Open(mac);
        var count = Count(view);

        async Task Neither(string where)
        {
            await Press(window, view, Key.Back);
            await Press(window, view, Key.Delete);
            Assert.True(count == Count(view), $"A delete key deleted the node with the focus {where}.");
        }

        // The palette's search box.
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
        await Settle(window, view);
        Assert.IsAssignableFrom<TextBox>(TopLevel.GetTopLevel(window)!.FocusManager!.GetFocusedElement());
        await Neither("in the palette");
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(window, view);

        // The inspector's error, its text selected for a bug report.
        var error = Find<SelectableTextBlock>(view, "Result.error");
        error.Focus();
        error.SelectAll();
        await Neither("on selected text");

        // The chat panel's box.
        var chat = view.Chat!;
        chat.IsVisible = true;
        await Settle(window, view);
        chat.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible).Focus();
        await Neither("in the chat panel");
        chat.IsVisible = false;

        // An inspector field that isn't a text box, such as a drop-down: its keys are its own.
        var inspector = view.GetVisualDescendants().OfType<Inspector>().Single();
        inspector.GetVisualDescendants().OfType<InputElement>()
            .First(c => c.Focusable && c.IsEffectivelyVisible && c is not TextBox and not SelectableTextBlock and not Button)
            .Focus();
        await Neither("in an inspector field");
        window.Close();
    }

    /// <summary>In sketch mode both keys delete what's selected in the sketch, never the node, on every platform, even with
    /// the focus still on the inspector's button that started sketch mode.</summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task In_sketch_mode_Backspace_deletes_the_sketchs_selection_not_the_node(bool mac)
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles()) { BackspaceDeletesNode = mac };
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        await view.OpenExampleAsync(Examples.ConstrainedLink(), "Constrained link example");
        var sketch = view.Store.State.Graph.Nodes[1];
        var top = Core.Sketching.SketchNodes.NodesOf(sketch).Single(n => n.Name == "top");
        view.Store.Dispatch(s => Commands.Select(s, sketch.Id));
        await Settle(window, view);
        var start = Find<Button>(view, "SketchMode");
        start.Focus();
        start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Settle(window, view);
        Assert.NotNull(view.Store.State.Sketching);
        view.Store.Dispatch(s => Commands.Select(s, top.Id));
        await Settle(window, view);
        Assert.NotEmpty(view.Store.State.Sketching!.Selected);
        start.Focus();

        var nodes = view.Store.State.Graph.Nodes.Count;
        await Press(window, view, Key.Back);
        Assert.Equal(nodes, view.Store.State.Graph.Nodes.Count);
        Assert.DoesNotContain(Core.Sketching.SketchNodes.NodesOf(view.Store.State.Graph.Nodes[1]), n => n.Id == top.Id);
        window.Close();
    }
}
