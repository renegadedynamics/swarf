using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The graph as a program (C8) through the app's controls: blocks, functions, parameters and cases.</summary>
public sealed class ProgramUiTests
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

    private static void Type(Window window, TextBox box, string text)
    {
        box.Focus();
        box.Text = text;
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    }

    /// <summary>Chooses a palette entry by typing into its search box, as a maker would.</summary>
    private static void Choose(Window window, MainView view, string search)
    {
        var box = Find<TextBox>(view, "PaletteSearch");
        Assert.True(box.IsFocused);
        box.Text = search;
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    }

    [AvaloniaFact]
    public async Task A_blocks_add_button_adds_a_node_into_that_block()
    {
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "flow.if"));
        await Settle(view);
        Assert.True(Has(view, "Block2.then"));
        Assert.True(Has(view, "Block2.else"));

        Click(Find<Button>(view, "Add2.else"));
        Choose(window, view, "fillet");
        await Settle(view);

        var test = view.Store.State.Graph.Nodes[1];
        var fillet = Assert.Single(test.Block("else")!.Nodes);
        Assert.Equal("op.fillet", fillet.Operation);
        Assert.Empty(test.Block("then")!.Nodes);
        Assert.True(Has(view, "Node2.else.1"));
        Assert.Equal("node 2, else 1", Find<TextBlock>(view, "NodeLabel").Text);

        // The condition is true, so the else branch isn't taken: its node says so, quietly, and the if passes the box through.
        Assert.Equal("swarf.not-taken", Assert.IsType<ErrorValue>(view.Store.State.ResultOf(fillet.Id)).Code);
        Assert.Equal(1000, Assert.IsType<PartValue>(view.Store.State.ResultOf(test.Id)).Part.Volume, 6);

        // The palette, opened again by its shortcut, adds after the selected node, not into the block it last added to.
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[0].Id));
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
        Choose(window, view, "sphere");
        await Settle(view);
        Assert.Equal(["part.box", "part.sphere", "flow.if"], view.Store.State.Graph.Nodes.Select(r => r.Operation));
    }

    [AvaloniaFact]
    public async Task Inside_a_loop_the_inspector_takes_its_pass_and_offers_its_running_result()
    {
        var (window, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "flow.repeat"));
        var loop = view.Store.State.Graph.Nodes[1].Id;
        view.Store.Dispatch(s => Commands.AddInto(s, registry, "value.number", loop, "body"));
        await Settle(view);

        // A number's box takes the loop's pass by name (docs/expressions.md).
        var number = view.Store.State.Selected!.Value;
        // A count, as the Number says: a plain sum where a length is wanted is refused (owner's ruling on #158).
        view.Store.Dispatch(s => Commands.SetArgument(s, number, "kind", new Kerf.Swarf.Core.Graphs.Literal(new ChoiceValue("number"))));
        await Settle(view);
        Type(window, Find<TextBox>(view, "Edit.value"), "pass * 2");
        await Settle(view);
        Assert.Equal("pass × 2", Expressions.Write(view.Store.State.Graph, number, view.Store.State.Graph[number].Arguments["value"]));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.cut"));
        await Settle(view);
        var targets = Find<ComboBox>(view, "Source.target").Items.Select(i => i!.ToString()).ToList();
        Assert.Contains(targets, x => x!.Contains("its running result", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task A_function_is_made_edited_and_called()
    {
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        await Settle(view);

        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
        Choose(window, view, "new function");
        await Settle(view);
        Assert.True(Find<StackPanel>(view, "FunctionHeader").IsVisible);
        Type(window, Find<TextBox>(view, "FunctionName"), "Peg");
        await Settle(view);
        var id = view.Store.State.Editing!;
        Assert.Equal("Peg", view.Store.State.Graph.Function(id)!.Name);

        // An input with a default, used by a node in the body: the body previews with the default.
        Click(Find<Button>(view, "AddInput"));
        await Settle(view);
        Type(window, Find<TextBox>(view, "InputName2"), "diameter");
        await Settle(view);
        Type(window, Find<TextBox>(view, "InputDefault2"), "8");
        await Settle(view);
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.cylinder"));
        var cylinder = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.SetArgument(s, cylinder, "diameter", new Input("diameter")));
        await Settle(view);
        Assert.Equal(Math.PI * 16 * 10, Assert.IsType<PartValue>(view.Store.State.ResultOf(cylinder)).Part.Volume, 3);
        Assert.Single(view.Store.State.Graph.Nodes); // the graph's own nodes are untouched

        Click(Find<Button>(view, "BackToGraph"));
        await Settle(view);
        Assert.False(Find<StackPanel>(view, "FunctionHeader").IsVisible);
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
        Choose(window, view, "peg");
        await Settle(view);
        var call = view.Store.State.Graph.Nodes[1];
        Assert.Equal(id, call.Operation);
        Assert.Equal(new NodeReference(view.Store.State.Graph.Nodes[0].Id), call.Arguments["shape"]); // its first input, its lead: the node before
        Assert.Equal(Math.PI * 16 * 10, Assert.IsType<PartValue>(view.Store.State.ResultOf(call.Id)).Part.Volume, 3);
        Assert.True(Has(view, "EditFunction"));
    }

    [AvaloniaFact]
    public async Task A_number_becomes_a_parameter_and_a_switch_gets_cases()
    {
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "value.number"));
        await Settle(view);
        Find<CheckBox>(view, "Edit.parameter").IsChecked = true;
        await Settle(view);
        Assert.True(view.Store.State.Graph.Nodes[0].IsParameter);
        Assert.True(Has(view, "Parameter1"));

        // The parameters strip, for quick changes: it needs a name, which a parameter shows as its label.
        view.Store.Dispatch(s => Commands.Rename(s, s.Graph.Nodes[0].Id, "width"));
        await Settle(view);
        Type(window, Find<TextBox>(view, "Parameter.width"), "42");
        await Settle(view);
        Assert.Equal(new Literal(new NumberValue(42, Dimension.Length)), view.Store.State.Graph.Nodes[0].Arguments["value"]);

        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "flow.switch"));
        await Settle(view);
        Type(window, Find<TextBox>(view, "Edit.case"), "round");
        await Settle(view);
        Assert.Equal(["case round", "default"], view.Store.State.Graph.Nodes[1].Blocks.Select(b => b.Name));
        Assert.True(Has(view, "Block2.case-round"));
        Click(Find<Button>(view, "RemoveCase.round"));
        await Settle(view);
        Assert.Equal(["default"], view.Store.State.Graph.Nodes[1].Blocks.Select(b => b.Name));
    }

    [AvaloniaFact]
    public async Task The_hole_plate_example_cuts_its_holes()
    {
        var (_, view) = Open();
        await view.OpenExampleAsync(Examples.HolePlate(), "Hole plate example");
        await Settle(view);
        var s = view.Store.State;
        var loop = s.Graph.Nodes[^1];
        var drilled = Assert.IsType<PartValue>(s.ResultOf(loop.Id)).Part;
        var expected = 90 * 24 * 6 - 5 * Math.PI * 9 * 6;
        Assert.Equal(expected, drilled.Volume, 3);
    }

    [AvaloniaFact]
    public async Task A_function_is_previewed_with_its_first_call_or_another_choice()
    {
        var (_, view) = Open();
        await view.OpenExampleAsync(Examples.HolePlate(), "Hole plate example");
        await Settle(view);
        view.Store.Dispatch(s => Commands.EditFunction(s, "fn.hole"));
        await Settle(view);

        // The call in the loop gives the shape (its last pass's running result), so the cut previews as a solid.
        var cut = view.Store.State.Graph.Function("fn.hole")!.Body[^1];
        var withCall = Assert.IsType<PartValue>(view.Store.State.ResultOf(cut.Id)).Part.Volume;
        Assert.Equal(90 * 24 * 6 - 5 * Math.PI * 9 * 6, withCall, 3);
        Assert.Equal(1, Find<ComboBox>(view, "PreviewWith").SelectedIndex); // the call, not the defaults

        // With the defaults, the shape has none: the nodes that use it say so.
        Find<ComboBox>(view, "PreviewWith").SelectedIndex = 0;
        await Settle(view);
        Assert.Equal("swarf.no-preview", Assert.IsType<ErrorValue>(view.Store.State.ResultOf(cut.Id)).Code);
        Assert.Equal(Tree.Defaults, view.Store.State.PreviewWith);
    }

    [AvaloniaFact]
    public async Task A_call_that_didnt_run_says_so_and_the_preview_uses_the_defaults()
    {
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.NewFunction(s, "Peg"));
        var id = view.Store.State.Editing!;
        view.Store.Dispatch(s => Commands.EditFunction(s, null));
        // A call in an if's else branch, which isn't taken.
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "flow.if"));
        var test = view.Store.State.Graph.Nodes[1].Id;
        view.Store.Dispatch(s => Commands.AddInto(s, registry, id, test, "else"));
        view.Store.Dispatch(s => Commands.EditFunction(s, id));
        await Settle(view);
        Assert.Contains("didn't run", Find<TextBlock>(view, "PreviewNote").Text);
    }

    /// <summary>Screenshots of a program in both themes: the hole plate with its loop selected, then its function being
    /// edited (they land in the test output's screenshots folder).</summary>
    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Screenshots(string theme)
    {
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var (window, view) = Open();
            await view.OpenExampleAsync(Examples.HolePlate(), "Hole plate example");
            await Settle(view);
            var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(folder);
            view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[^1].Block("body")!.Nodes[^1].Id));
            await Settle(view);
            using (var frame = window.CaptureRenderedFrame()!)
            {
                frame.Save(Path.Combine(folder, $"program-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }

            view.Store.Dispatch(s => Commands.EditFunction(s, "fn.hole"));
            await Settle(view);
            using var function = window.CaptureRenderedFrame()!;
            function.Save(Path.Combine(folder, $"program-{theme}-function.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }
}
