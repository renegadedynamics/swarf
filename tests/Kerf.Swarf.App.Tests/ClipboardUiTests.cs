using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The node clipboard's keys (Ctrl+C, Ctrl+X and Ctrl+V; Cmd on a Mac; F4) never take copying from a control that
/// does it itself (the review of F4): error text is selectable so that people can copy it into a bug report, and a
/// text box, the palette, the chat panel and the inspector's fields cut, copy and paste their own. With the focus on
/// the node list, the keys are the node's. Through the app's controls, on Avalonia's headless platform.
/// </summary>
public sealed class ClipboardUiTests
{
    private static async Task<(Window Window, MainView View)> Failing()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        await DocScenes.Failure(view, "failure-named", open: true);
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(DateTime.UtcNow < deadline, "The app didn't settle.");
        }

        Layout(window);
        return (window, view);
    }

    private static void Layout(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name} is showing.");

    private static async Task Press(Window window, Key key, PhysicalKey physical)
    {
        // The platform's command key, as a text box's own copy matches it (Ctrl on the headless platform, wherever it runs).
        var command = Application.Current!.PlatformSettings!.HotkeyConfiguration.CommandModifiers == KeyModifiers.Meta ? RawInputModifiers.Meta : RawInputModifiers.Control;
        window.KeyPress(key, command, physical, null);
        window.KeyRelease(key, command, physical, null);
        // A control's own copy writes to the clipboard asynchronously.
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    private static async Task<string?> Clipboard(Window window) => await TopLevel.GetTopLevel(window)!.Clipboard!.TryGetTextAsync();

    /// <summary>Selects a text by dragging across it with the mouse, as a maker would.</summary>
    private static void Drag(Window window, SelectableTextBlock text)
    {
        text.BringIntoView();
        Layout(window);
        var y = Math.Min(text.Bounds.Height / 2, 6);
        var from = text.TranslatePoint(new Point(1, y), window)!.Value;
        var to = text.TranslatePoint(new Point(text.Bounds.Width - 1, y), window)!.Value;
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left);
        Layout(window);
    }

    /// <summary>Copies the selected text with the keys, and checks it reached the clipboard and no node was copied, cut
    /// or pasted.</summary>
    private static async Task CopiesTheText(Window window, MainView view, string expected)
    {
        await TopLevel.GetTopLevel(window)!.Clipboard!.SetTextAsync("before");
        var graph = view.Store.State.Graph;
        await Press(window, Key.C, PhysicalKey.C);
        Assert.Equal(expected, await Clipboard(window));
        Assert.Null(view.CopiedNode);
        await Press(window, Key.X, PhysicalKey.X);
        await Press(window, Key.V, PhysicalKey.V);
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Null(view.CopiedNode);
    }

    [AvaloniaFact]
    public async Task The_inspectors_error_text_selected_is_copied_as_text_not_the_node()
    {
        var (window, view) = await Failing();
        var error = Find<SelectableTextBlock>(view, "Result.error");
        Drag(window, error);
        Assert.False(string.IsNullOrEmpty(error.SelectedText));
        await CopiesTheText(window, view, error.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_problems_panels_text_selected_is_copied_as_text_not_the_node()
    {
        var (window, view) = await Failing();
        // Kerf's own words, unfolded: what people paste into a report.
        Find<Button>(view.Model.Problems, "ProblemKerf.0").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Layout(window);
        var text = Find<SelectableTextBlock>(view.Model.Problems, "ProblemDetail.0");
        Drag(window, text);
        Assert.False(string.IsNullOrEmpty(text.SelectedText));
        await CopiesTheText(window, view, text.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Abouts_text_selected_is_copied_as_text_not_the_node()
    {
        var (window, view) = await Failing();
        view.ShowAbout();
        Layout(window);
        var text = Find<SelectableTextBlock>(view, "AboutText");
        Drag(window, text);
        Assert.False(string.IsNullOrEmpty(text.SelectedText));
        await CopiesTheText(window, view, text.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_palettes_box_the_chat_panels_box_and_an_inspector_field_keep_their_own_copying()
    {
        var (window, view) = await Failing();

        // The palette's search box.
        await Press(window, Key.K, PhysicalKey.K);
        Layout(window);
        var search = Assert.IsAssignableFrom<TextBox>(TopLevel.GetTopLevel(window)!.FocusManager!.GetFocusedElement());
        search.Text = "fillet";
        search.SelectAll();
        await CopiesTheText(window, view, "fillet");
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Layout(window);

        // The chat panel's box for the maker's key, until one is kept: pasted into, never copied from (a password box).
        var chat = view.Chat!;
        chat.IsVisible = true;
        Layout(window);
        var key = chat.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible);
        key.Focus();
        await TopLevel.GetTopLevel(window)!.Clipboard!.SetTextAsync("sk-test");
        var graph = view.Store.State.Graph;
        await Press(window, Key.V, PhysicalKey.V);
        Assert.Equal("sk-test", key.Text);
        Assert.Same(graph, view.Store.State.Graph);
        await Press(window, Key.C, PhysicalKey.C);
        Assert.Null(view.CopiedNode);

        // A field of the inspector that isn't a text box: the keys aren't the node's while it has the focus.
        var inspector = view.GetVisualDescendants().OfType<Inspector>().Single();
        var field = inspector.GetVisualDescendants().OfType<InputElement>()
            .First(c => c.Focusable && c.IsEffectivelyVisible && c is not TextBox and not SelectableTextBlock && c is not Button);
        field.Focus();
        Layout(window);
        await CopiesTheText(window, view, "before");
        window.Close();
    }

    [AvaloniaFact]
    public async Task With_the_focus_on_the_node_list_the_keys_copy_the_node_and_leave_the_clipboard()
    {
        var (window, view) = await Failing();
        var selected = view.Store.State.Selected!.Value;
        await TopLevel.GetTopLevel(window)!.Clipboard!.SetTextAsync("before");
        view.GetVisualDescendants().OfType<GraphPanel>().Single().Focus();
        Layout(window);
        await Press(window, Key.C, PhysicalKey.C);
        Assert.Equal(selected, view.CopiedNode?.Node.Id);
        Assert.Equal("before", await Clipboard(window));
        var count = Tree.AllNodes(view.Store.State.Graph).Count;
        await Press(window, Key.V, PhysicalKey.V);
        Assert.Equal(count + 1, Tree.AllNodes(view.Store.State.Graph).Count);
        window.Close();
    }
}
