using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer.Desktop;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Whose keys are whose (Ui.KeysOf, the one rule). The keys that act on the selected node (Delete, a Mac's Backspace,
/// cut, copy, paste and duplicate) are the node's only where the focus is about the node (the graph, the view, the
/// problems list), nowhere, or on a plain push button; on any control that holds a value of its own, in the inspector
/// or anywhere else in the window, they are that control's, and the node is left alone. Enter and Space press a
/// focused button, so they are the graph's only where the focus is about the node. Through the app's controls, on
/// Avalonia's headless platform, with a Mac's keys asked for (so Backspace is one of the node's).
/// </summary>
public sealed class FocusKeysUiTests
{
    /// <summary>Every key that acts on the selected node, with a Mac's Backspace among them.</summary>
    public static readonly (Key Key, RawInputModifiers Modifiers, PhysicalKey Physical, string Name)[] NodeKeys =
    [
        (Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, "Delete"),
        (Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, "Backspace"),
        (Key.X, RawInputModifiers.Control, PhysicalKey.X, "Ctrl+X"),
        (Key.C, RawInputModifiers.Control, PhysicalKey.C, "Ctrl+C"),
        (Key.V, RawInputModifiers.Control, PhysicalKey.V, "Ctrl+V"),
        (Key.D, RawInputModifiers.Control, PhysicalKey.D, "Ctrl+D"),
    ];

    /// <summary>A window holding the app, and beside it a strip of the window's own, outside every panel of the app.</summary>
    private static async Task<(Window Window, MainView View, StackPanel Beside)> Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles()) { BackspaceDeletesNode = true };
        view.UsePreferences(new MemoryPreferences());
        var beside = new StackPanel { Name = "Beside" };
        DockPanel.SetDock(beside, Dock.Top);
        var window = new Window { Width = 1440, Height = 900, Content = new DockPanel { Children = { beside, view } } };
        window.Show();
        // block, then round, which fails and which nothing uses; round selected.
        await DocScenes.Failure(view, "failure-named");
        await Settle(window, view);
        return (window, view, beside);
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

    private static IInputElement? Focused(Window window) => TopLevel.GetTopLevel(window)!.FocusManager!.GetFocusedElement();

    private static async Task Press(Window window, MainView view, Key key, RawInputModifiers modifiers, PhysicalKey physical)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        await Settle(window, view);
    }

    private static string Banners(MainView view) => string.Join(" | ", view.GetVisualDescendants().OfType<TextBlock>()
        .Where(t => t.Name == "BannerText" && t.IsEffectivelyVisible).Select(t => t.Text));

    /// <summary>Presses each of the node's keys with <paramref name="focus"/> focusing a control, and checks none of them
    /// touched the node: the graph, the selection, the node clipboard and the question asked are as they were.</summary>
    private static async Task LeavesTheNode(Window window, MainView view, Func<IInputElement> focus, string where)
    {
        foreach (var (key, modifiers, physical, name) in NodeKeys)
        {
            var target = focus();
            target.Focus();
            await Settle(window, view);
            Assert.True(ReferenceEquals(target, Focused(window)), $"{where} didn't take the focus.");
            var (graph, selected, clip, banners) = (view.Store.State.Graph, view.Store.State.Selected, view.CopiedNode, Banners(view));
            await Press(window, view, key, modifiers, physical);
            Assert.True(ReferenceEquals(graph, view.Store.State.Graph), $"{name} changed the graph with the focus on {where}.");
            Assert.True(selected == view.Store.State.Selected, $"{name} changed the selection with the focus on {where}.");
            Assert.True(ReferenceEquals(clip, view.CopiedNode), $"{name} copied the node with the focus on {where}.");
            Assert.True(banners == Banners(view), $"{name} asked about the node with the focus on {where}.");
        }
    }

    /// <summary>A control of each kind that holds a value of its own, made fresh, as a field or tool added later would be.</summary>
    private static Control Make(string kind) => kind switch
    {
        "checkbox" => new CheckBox { Content = "A checkbox" },
        "radio button" => new RadioButton { Content = "A radio button" },
        "toggle button" => new ToggleButton { Content = "A toggle" },
        "combo box" or "combo box's open list" => new ComboBox { ItemsSource = new[] { "One", "Two" }, SelectedIndex = 0, Width = 120 },
        "slider" => new Slider { Minimum = 0, Maximum = 1, Width = 120 },
        "text box" => new TextBox { Text = "some text", Width = 120 },
        "selectable text" => new SelectableTextBlock { Text = "An error, to copy into a bug report" },
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static Panel Host(MainView view, StackPanel beside, string place) => place switch
    {
        // The inspector's outer panel, which isn't built again when the selection or a result changes.
        "inspector" => view.GetVisualDescendants().OfType<Inspector>().Single().GetVisualDescendants().OfType<StackPanel>().First(),
        _ => beside,
    };

    [AvaloniaTheory]
    [InlineData("checkbox", "inspector")]
    [InlineData("checkbox", "window")]
    [InlineData("radio button", "inspector")]
    [InlineData("radio button", "window")]
    [InlineData("toggle button", "inspector")]
    [InlineData("toggle button", "window")]
    [InlineData("combo box", "inspector")]
    [InlineData("combo box", "window")]
    [InlineData("combo box's open list", "inspector")]
    [InlineData("combo box's open list", "window")]
    [InlineData("slider", "inspector")]
    [InlineData("slider", "window")]
    [InlineData("text box", "inspector")]
    [InlineData("text box", "window")]
    [InlineData("selectable text", "inspector")]
    [InlineData("selectable text", "window")]
    public async Task A_control_that_holds_a_value_keeps_the_nodes_keys(string kind, string place)
    {
        var (window, view, beside) = await Open();
        var control = Make(kind);
        Host(view, beside, place).Children.Insert(0, control);
        await Settle(window, view);
        // Something on the node clipboard, so that a paste taken from the control would show.
        view.Copy(view.Store.State.Selected!.Value);

        Func<IInputElement> focus = () => control;
        if (kind == "combo box's open list")
        {
            var combo = (ComboBox)control;
            combo.IsDropDownOpen = true;
            await Settle(window, view);
            focus = () => (IInputElement)combo.ContainerFromIndex(0)!;
        }

        if (control is SelectableTextBlock text)
        {
            text.SelectAll();
        }

        await LeavesTheNode(window, view, focus, $"a {kind} in the {place}");
        window.Close();
    }

    /// <summary>The maker's case from the review: a Number made a parameter by its checkbox, the focus left on the
    /// checkbox, and a Mac's delete key pressed.</summary>
    [AvaloniaFact]
    public async Task Ticking_a_Numbers_parameter_checkbox_and_pressing_delete_leaves_the_Number()
    {
        var (window, view, _) = await Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "value.number"));
        await Settle(window, view);
        var number = view.Store.State.Selected!.Value;
        var parameter = Find<CheckBox>(view, "Edit.parameter");
        parameter.BringIntoView();
        await Settle(window, view);
        var centre = parameter.TranslatePoint(new Point(8, parameter.Bounds.Height / 2), window)!.Value;
        window.MouseDown(centre, MouseButton.Left);
        window.MouseUp(centre, MouseButton.Left);
        await Settle(window, view);
        Assert.True(view.Store.State.Graph.Find(number)!.Node.IsParameter);
        await LeavesTheNode(window, view, () => Find<CheckBox>(view, "Edit.parameter"), "the Number's parameter checkbox");
        Assert.NotNull(view.Store.State.Graph.Find(number));
        window.Close();
    }

    /// <summary>The view's options, outside the inspector, which hold values of their own.</summary>
    [AvaloniaFact]
    public async Task The_views_options_keep_the_nodes_keys()
    {
        var (window, view, _) = await Open();
        await LeavesTheNode(window, view, () => Find<ComboBox>(view.Model, "Filter"), "the view's selection filter");
        await LeavesTheNode(window, view, () => Find<ToggleButton>(view.Model, "Orthographic"), "the view's orthographic toggle");
        // The explode slider shows for a list or a group of shapes; shown here as it would be for one.
        var explode = view.Model.GetVisualDescendants().OfType<Slider>().Single(s => s.Name == "Explode");
        ((Control)explode.Parent!).IsVisible = true;
        await Settle(window, view);
        await LeavesTheNode(window, view, () => explode, "the view's explode slider");
        window.Close();
    }

    /// <summary>The graph's header while a function is edited: its choices are the maker's, not the node's.</summary>
    [AvaloniaFact]
    public async Task The_function_headers_choices_keep_the_nodes_keys()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles()) { BackspaceDeletesNode = true };
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        await view.OpenExampleAsync(Examples.HolePlate(), "Hole plate example");
        await Settle(window, view);
        view.Store.Dispatch(s => Commands.EditFunction(s, "fn.hole"));
        await Settle(window, view);
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Function("fn.hole")!.Body[^1].Id));
        await Settle(window, view);
        await LeavesTheNode(window, view, () => Find<ComboBox>(view, "PreviewWith"), "the function's Preview with");
        await LeavesTheNode(window, view, () => Find<ComboBox>(view, "InputKind1"), "the function's first input's kind");
        window.Close();
    }

    /// <summary>The places where the node's keys are its own: each key acts on the node.</summary>
    [AvaloniaTheory]
    [InlineData("graph")]
    [InlineData("view")]
    [InlineData("problems list")]
    [InlineData("nothing")]
    [InlineData("push button in the inspector")]
    [InlineData("push button in the window")]
    public async Task About_the_node_or_on_a_push_button_the_nodes_keys_act(string place)
    {
        var (window, view, beside) = await Open();
        var round = view.Store.State.Selected!.Value;
        view.Model.Problems.IsVisible = true;
        var button = new Button { Content = "Press" };
        if (place.StartsWith("push button", StringComparison.Ordinal))
        {
            Host(view, beside, place.EndsWith("inspector", StringComparison.Ordinal) ? "inspector" : "window").Children.Insert(0, button);
        }

        await Settle(window, view);

        async Task<object?> FocusPlace()
        {
            view.Store.Dispatch(s => Commands.Select(s, round));
            await Settle(window, view);
            var fm = TopLevel.GetTopLevel(window)!.FocusManager!;
            switch (place)
            {
                case "graph": view.GetVisualDescendants().OfType<GraphPanel>().Single().Focus(); break;
                case "view": view.Model.GetVisualDescendants().OfType<DesktopViewer>().Single().Focus(); break;
                case "problems list": view.Model.Problems.FocusCurrent(); break;
                case "nothing": fm.Focus(null); break;
                default: button.Focus(); break;
            }

            await Settle(window, view);
            var focused = Focused(window);
            Assert.True(place == "nothing" ? focused is null : focused is not null, $"The {place} didn't take the focus ({focused}).");
            if (place == "problems list")
            {
                Assert.True(view.Model.Problems.IsKeyboardFocusWithin);
            }

            return focused;
        }

        int Count() => Tree.AllNodes(view.Store.State.Graph).Count;
        var count = Count();
        foreach (var (key, modifiers, physical, name) in NodeKeys)
        {
            await FocusPlace();
            var clip = view.CopiedNode;
            await Press(window, view, key, modifiers, physical);
            var expected = key switch
            {
                Key.Delete or Key.Back or Key.X => count - 1,
                Key.V or Key.D => count + 1,
                _ => count,
            };
            Assert.True(expected == Count(), $"{name} with the focus on the {place} left {Count()} nodes, not {expected}.");
            if (key is Key.C or Key.X)
            {
                Assert.True(!ReferenceEquals(clip, view.CopiedNode) && view.CopiedNode?.Node.Id == round, $"{name} with the focus on the {place} didn't copy the node.");
            }

            if (Count() != count)
            {
                view.Store.Dispatch(Commands.Undo);
                await Settle(window, view);
            }
        }

        window.Close();
    }

    /// <summary>Enter and Space press a focused button, as on every platform; they rename the node and open the palette
    /// only where the focus is about the node.</summary>
    [AvaloniaTheory]
    [InlineData("inspector")]
    [InlineData("window")]
    public async Task Enter_and_Space_press_a_focused_button_and_are_the_graphs_elsewhere(string place)
    {
        var (window, view, beside) = await Open();
        var pressed = 0;
        var button = new Button { Content = "Press" };
        button.Click += (_, _) => pressed++;
        Host(view, beside, place).Children.Insert(0, button);
        await Settle(window, view);
        var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        var palette = view.GetVisualDescendants().OfType<Palette>().Single();

        button.Focus();
        await Press(window, view, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
        Assert.False(graph.Naming, "Enter on a focused button renamed the node.");
        Assert.Equal(1, pressed);
        button.Focus();
        await Press(window, view, Key.Space, RawInputModifiers.None, PhysicalKey.Space);
        Assert.False(palette.IsOpen, "Space on a focused button opened the palette.");
        Assert.Equal(2, pressed);

        // A checkbox's Space ticks it.
        var check = new CheckBox { Content = "A checkbox" };
        Host(view, beside, place).Children.Insert(0, check);
        await Settle(window, view);
        check.Focus();
        await Press(window, view, Key.Space, RawInputModifiers.None, PhysicalKey.Space);
        Assert.False(palette.IsOpen, "Space on a focused checkbox opened the palette.");
        Assert.True(check.IsChecked);

        // In the graph, Enter names the node and Space opens the palette, as before.
        graph.Focus();
        await Press(window, view, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
        Assert.True(graph.Naming);
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        graph.Focus();
        await Press(window, view, Key.Space, RawInputModifiers.None, PhysicalKey.Space);
        Assert.True(palette.IsOpen);
        window.Close();
    }

    [AvaloniaFact]
    public void The_rule_fails_safe_for_a_kind_it_does_not_know()
    {
        Assert.Equal(FocusKeys.None, Ui.KeysOf(null));
        Assert.Equal(FocusKeys.Press, Ui.KeysOf(new Button()));
        Assert.Equal(FocusKeys.All, Ui.KeysOf(new CheckBox()));
        Assert.Equal(FocusKeys.All, Ui.KeysOf(new SplitButton()));
        Assert.Equal(FocusKeys.All, Ui.KeysOf(new NumericUpDown()));
        Assert.Equal(FocusKeys.All, Ui.KeysOf(new Border { Focusable = true }));
        Assert.Equal(FocusKeys.None, Ui.KeysOf(new Border { Focusable = true }.AboutTheNode()));
    }
}
