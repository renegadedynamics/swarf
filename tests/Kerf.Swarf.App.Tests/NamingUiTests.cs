using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Naming nodes in place, in the graph panel (owner, 18 November 2026), rather than in the inspector.</summary>
public sealed class NamingUiTests
{
    private static async Task Settle(MainView view)
    {
        for (var i = 0; i < 100 && !view.Store.Idle.IsCompleted; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        for (var i = 0; i < 3; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private static T? Find<T>(Avalonia.Visual root, string name) where T : Control =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<T>().FirstOrDefault(c => c.Name == name);

    private static (MainView View, Window Window) Open()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (view, window);
    }

    private static void Type(Window window, TextBox box, string text)
    {
        box.Text = text;
        HeadlessWindowExtensions.KeyPress(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Double_clicking_a_name_edits_it_in_its_row_and_a_clash_is_refused_there()
    {
        var (view, window) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "value.number"));
        view.Store.Dispatch(s => Commands.Rename(s, s.Selected!.Value, "width"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "value.number"));
        await Settle(view);
        var second = view.Store.State.Graph.Nodes[1].Id;
        Assert.Null(Find<TextBox>(view, "Edit.name")); // not in the inspector any more

        // Double-click the second node's name column.
        var row = Find<Border>(view, "Node2")!;
        var point = Avalonia.VisualExtensions.TranslatePoint(row, new Avalonia.Point(80, row.Bounds.Height / 2), window)!.Value;
        HeadlessWindowExtensions.MouseDown(window, point, MouseButton.Left, RawInputModifiers.None);
        HeadlessWindowExtensions.MouseUp(window, point, MouseButton.Left, RawInputModifiers.None);
        await Settle(view);
        HeadlessWindowExtensions.MouseDown(window, point, MouseButton.Left, RawInputModifiers.None);
        HeadlessWindowExtensions.MouseUp(window, point, MouseButton.Left, RawInputModifiers.None);
        await Settle(view);
        var box = Find<TextBox>(view, "NameBox2");
        Assert.NotNull(box);

        // A name already taken: refused, saying why in the row, and the box stays open.
        Type(window, box, "Width");
        await Settle(view);
        Assert.Contains("already called", Find<TextBlock>(view, "NameError2")!.Text);
        Assert.Null(view.Store.State.Graph[second].Name);

        Type(window, Find<TextBox>(view, "NameBox2")!, "height");
        await Settle(view);
        Assert.Equal("height", view.Store.State.Graph[second].Name);
        Assert.Null(Find<TextBox>(view, "NameBox2"));
        Assert.Equal("height", Find<TextBlock>(view, "Name2")!.Text);
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task F2_names_the_selected_node_and_Esc_puts_it_back()
    {
        var (view, window) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "value.number"));
        view.Store.Dispatch(s => Commands.Rename(s, s.Selected!.Value, "width"));
        await Settle(view);
        var id = view.Store.State.Selected!.Value;

        HeadlessWindowExtensions.KeyPress(window, Key.F2, RawInputModifiers.None, PhysicalKey.F2, null);
        await Settle(view);
        var box = Find<TextBox>(view, "NameBox1")!;
        Assert.Equal("width", box.Text);
        box.Text = "other";
        box.Focus();
        HeadlessWindowExtensions.KeyPress(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(view);
        Assert.Null(Find<TextBox>(view, "NameBox1"));
        Assert.Equal("width", view.Store.State.Graph[id].Name);
        window.Close();
    }
}
