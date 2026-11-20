using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The inspector's selector editor on the selector argument (D4 to D7 of docs/format-4.md; pull request F5): the shape
/// it selects of, shown and changed; its steps as rows, with the count; a selector with no rule yet, and choosing one; a
/// shape that was deleted; what it selected when made, and remembering it; the "A selector" source only where there is a
/// shape to select of; and no Shape row on a Fillet, whose solid is its edges'. Headless; screenshots in both themes.
/// </summary>
public sealed class SelectorEditorUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 1200, Content = view };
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

    private static bool Has<T>(Visual root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().Any(c => c.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Type(Window window, TextBox box, string text)
    {
        box.Focus();
        box.Text = text;
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    }

    /// <summary>A box named plate, a cylinder named post, and a fillet of the post's top edges, selected.</summary>
    private static async Task<(NodeId Plate, NodeId Post, NodeId Fillet)> PlatePostFillet(MainView view)
    {
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        var plate = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.Rename(s, plate, "plate"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.cylinder"));
        var post = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.Rename(s, post, "post"));
        await Settle(view);
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.fillet"));
        var fillet = view.Store.State.Selected!.Value;
        await Settle(view);
        return (plate, post, fillet);
    }

    private static Selector Edges(MainView view, NodeId fillet) => Sel.In(view.Store.State.Graph[fillet]);

    [AvaloniaFact]
    public async Task A_fillet_has_no_shape_row_its_selector_says_what_it_is_of_and_the_shape_can_be_changed_there()
    {
        var (_, view) = Open();
        var (plate, post, fillet) = await PlatePostFillet(view);

        // No Shape of its own (D4): the selector's Of is where the solid is said. It is the post, the node before.
        Assert.False(Has<ComboBox>(view, "Source.shape"));
        var of = Find<ComboBox>(view, "Source.edges.shape");
        Assert.Equal("↑ post (node 2)", of.SelectedItem!.ToString()); // with the arrow: the node before
        Assert.Equal(new NodeReference(post), Edges(view, fillet).Of);
        Assert.Equal("Selects 1 edge.", Find<TextBlock>(view, "Count.edges").Text); // a cylinder's top rim
        Assert.False(Has<TextBlock>(view, "Remembered.edges")); // it remembers what it selects: nothing to say

        // Changed to the plate: the fillet rounds the plate's top edges, and remembers those.
        of.SelectedItem = of.Items.Cast<object>().Single(i => i.ToString()!.Contains("plate", StringComparison.Ordinal));
        await Settle(view);
        var edges = Edges(view, fillet);
        Assert.Equal(new NodeReference(plate), edges.Of);
        Assert.Equal(new Expectation(4, ["line"], [0, 0, 5], [10, 10, 0]), edges.Expect);
        Assert.Equal("Selects 4 edges.", Find<TextBlock>(view, "Count.edges").Text);
        Assert.Empty(Assert.IsType<PartValue>(view.Store.State.ResultOf(fillet)).Warnings);
        Assert.Equal("Fillet: top edges of plate, 1 mm", NodeText.Describe(view.Store.State.Graph, view.Store.Registry, view.Store.State.Graph[fillet]));
    }

    [AvaloniaFact]
    public async Task The_steps_are_rows_that_can_be_removed_and_added_and_typed_and_are_stored_as_steps()
    {
        var (window, view) = Open();
        var (_, _, fillet) = await PlatePostFillet(view);
        view.Store.Dispatch(s => Commands.SelectOf(s, view.Store.Registry, fillet, "edges", s.Graph.Nodes[0].Id));
        await Settle(view);

        // One step, the top group along Z: removed, the rule is every edge.
        Assert.True(Has<Button>(view, "Remove.edges.1"));
        Click(Find<Button>(view, "Remove.edges.1"));
        await Settle(view);
        Assert.Equal(SelectorSteps.All, Edges(view, fillet).Steps);
        Assert.Equal("Selects 12 edges.", Find<TextBlock>(view, "Count.edges").Text);
        Assert.Equal(12, Edges(view, fillet).Expect!.Count); // every edit remembers the new selection

        // A step added from the list, which says what it would leave.
        var add = Find<ComboBox>(view, "AddStep.edges");
        add.SelectedItem = add.Items.Cast<object>().Single(i => i.ToString()!.StartsWith("parallel to Z", StringComparison.Ordinal));
        await Settle(view);
        Assert.Equal([new ParallelStep(SelectorStep.Axis("Z"))], Edges(view, fillet).Steps!.Steps);
        Assert.Equal("Selects 4 edges.", Find<TextBlock>(view, "Count.edges").Text);

        // Typed, as the tools and the export write them: read into steps, which are what is stored.
        Type(window, Find<TextBox>(view, "StepsText.edges"), ".ParallelTo(Axis.Z).GroupBy(Axis.X)[1]");
        await Settle(view);
        var typed = Edges(view, fillet).Steps!.Steps;
        Assert.Equal(GroupStep.AlongAxis(SelectorStep.Axis("X"), 1), typed[1]);
        Assert.Equal("Selects 2 edges.", Find<TextBlock>(view, "Count.edges").Text);
        Assert.True(Has<Button>(view, "Remove.edges.2"));
    }

    [AvaloniaFact]
    public async Task A_selector_with_no_rule_says_so_in_the_editor_and_on_the_node_and_a_rule_can_be_chosen()
    {
        var (window, view) = Open();
        var (_, post, fillet) = await PlatePostFillet(view);

        // Typed "unset": no rule (D7). The fillet gives the post unchanged, and says so on the node and in the editor.
        Type(window, Find<TextBox>(view, "StepsText.edges"), "unset");
        await Settle(view);
        var edges = Edges(view, fillet);
        Assert.Null(edges.Steps);
        Assert.Null(edges.Expect);
        Assert.Equal("No edges chosen yet: pick them in the view, or choose a rule here.", Find<TextBlock>(view, "Count.edges").Text);
        var result = Assert.IsType<PartValue>(view.Store.State.ResultOf(fillet));
        Assert.Same(Assert.IsType<PartValue>(view.Store.State.ResultOf(post)).Part, result.Part);
        Assert.Equal(BuiltIn.NothingChosen, Assert.Single(result.Warnings).Code);
        Assert.Contains("No edges chosen yet: nothing is rounded.", Find<TextBlock>(view, "Result.warning").Text);
        Assert.False(Has<TextBlock>(view, "Remembered.edges")); // nothing selected, so nothing to remember
        Assert.Equal("", Find<TextBox>(view, "StepsText.edges").Text); // an empty box under no rule is no rule, not "all"

        // "All edges" chooses a rule to narrow from; a first step chosen from the list does too.
        Click(Find<Button>(view, "All.edges"));
        await Settle(view);
        Assert.Equal(SelectorSteps.All, Edges(view, fillet).Steps);
        Assert.Equal("Selects 3 edges.", Find<TextBlock>(view, "Count.edges").Text); // a cylinder's two rims and its seam
        Assert.False(Has<Button>(view, "All.edges"));
        Assert.NotNull(Edges(view, fillet).Expect);
    }

    [AvaloniaFact]
    public async Task A_selector_whose_shape_was_deleted_says_what_it_was_and_another_can_be_chosen()
    {
        var (_, view) = Open();
        var (plate, post, fillet) = await PlatePostFillet(view);
        view.Store.Dispatch(s => Commands.Select(Commands.DeleteNode(s, post, view.Store.Registry), fillet));
        await Settle(view);

        Assert.IsType<Missing>(Edges(view, fillet).Of);
        Assert.Equal("Its shape is missing: post was deleted. It was post. Choose another to select of.", Find<TextBlock>(view, "Missing.edges.shape").Text);
        Assert.Equal("It has no shape to select of.", Find<TextBlock>(view, "Count.edges").Text);
        Assert.Equal("swarf.missing-input", Assert.IsType<ErrorValue>(view.Store.State.ResultOf(fillet)).Code);

        var of = Find<ComboBox>(view, "Source.edges.shape");
        Assert.Null(of.SelectedItem);
        of.SelectedItem = of.Items.Cast<object>().Single(i => i.ToString()!.Contains("plate", StringComparison.Ordinal));
        await Settle(view);
        Assert.Equal(new NodeReference(plate), Edges(view, fillet).Of);
        Assert.False(Has<TextBlock>(view, "Missing.edges.shape"));
        Assert.IsType<PartValue>(view.Store.State.ResultOf(fillet));
    }

    [AvaloniaFact]
    public async Task What_it_selected_when_made_is_said_where_it_differs_and_Remember_this_selection_accepts_what_it_selects_now()
    {
        var (_, view) = Open();
        var (plate, _, fillet) = await PlatePostFillet(view);
        // The plate's top edges, remembered as eight of them.
        var stale = new Expectation(8, ["line"], [0, 0, 5], [10, 10, 0]);
        view.Store.Dispatch(s => Commands.SetArgument(s, fillet, "edges", State.Selectors.Make(SelectorOf.Edges, State.Selectors.Top, new NodeReference(plate), stale), view.Store.Registry));
        await Settle(view);

        Assert.Equal(stale, Edges(view, fillet).Expect); // given, so kept: neither the command nor the fill overwrites it
        Assert.Equal("This selector now selects 4 edges instead of 8, unlike when it was made.", Find<TextBlock>(view, "Remembered.edges").Text);
        Assert.Equal(BuiltIn.SelectionChanged, Assert.Single(view.Store.State.ResultOf(fillet)!.Warnings).Code);

        Click(Find<Button>(view, "Remember.edges"));
        await Settle(view);
        Assert.Equal(4, Edges(view, fillet).Expect!.Count);
        Assert.False(Has<TextBlock>(view, "Remembered.edges"));
        Assert.False(Has<Button>(view, "Remember.edges"));
        Assert.Empty(view.Store.State.ResultOf(fillet)!.Warnings);
    }

    [AvaloniaFact]
    public async Task A_selector_is_offered_as_a_source_only_where_there_is_a_shape_to_select_of()
    {
        // A Fillet with nothing above it: no selector can be made, so none is offered, and the node says what it needs.
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.fillet"));
        await Settle(view);
        var fillet = view.Store.State.Selected!.Value;
        Assert.False(view.Store.State.Graph[fillet].Arguments.ContainsKey("edges"));
        Assert.DoesNotContain(Find<ComboBox>(view, "Source.edges").Items.Cast<object>(), i => i.ToString() == "A selector");
        Assert.Equal("Fillet needs Edges.", Assert.IsType<ErrorValue>(view.Store.State.ResultOf(fillet)).Message);

        // An Edges node with nothing above it holds no selector, and says so.
        var (_, alone) = Open();
        alone.Store.Dispatch(s => Commands.AddNode(s, registry, "select.edges"));
        await Settle(alone);
        Assert.False(alone.Store.State.Graph.Nodes[0].Arguments.ContainsKey("select"));
        Assert.Equal("Needs a solid or a sketch to select edges of.", Find<TextBlock>(alone, "Count.steps").Text);

        // With a box above, "A selector" is offered, and makes one of the box's top edges, remembering them.
        var (_, other) = Open();
        other.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        other.Store.Dispatch(s => Commands.AddNode(s, registry, "op.fillet"));
        var second = other.Store.State.Selected!.Value;
        other.Store.Dispatch(s => Commands.SetArgument(s, second, "edges", null));
        await Settle(other);
        var source = Find<ComboBox>(other, "Source.edges");
        source.SelectedItem = source.Items.Cast<object>().Single(i => i.ToString() == "A selector");
        await Settle(other);
        Assert.Equal(new NodeReference(other.Store.State.Graph.Nodes[0].Id), Sel.Of(other.Store.State.Graph[second]));
        Assert.NotNull(Sel.In(other.Store.State.Graph[second]).Expect);
    }

    [AvaloniaFact]
    public async Task An_edges_nodes_own_selector_is_edited_the_same_way()
    {
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.cylinder"));
        await Settle(view);
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "select.edges"));
        var node = view.Store.State.Selected!.Value;
        await Settle(view);

        var of = Find<ComboBox>(view, "Source.select.shape");
        Assert.Equal(new NodeReference(view.Store.State.Graph.Nodes[1].Id), Sel.Of(view.Store.State.Graph[node], "select"));
        Assert.Equal("Selects 3 edges.", Find<TextBlock>(view, "Count.steps").Text);
        of.SelectedItem = of.Items.Cast<object>().First(i => !ReferenceEquals(i, of.SelectedItem));
        await Settle(view);
        Assert.Equal(new NodeReference(view.Store.State.Graph.Nodes[0].Id), Sel.Of(view.Store.State.Graph[node], "select"));
        Assert.Equal("Selects 12 edges.", Find<TextBlock>(view, "Count.steps").Text);
        Assert.Equal(12, Assert.IsType<EdgesValue>(view.Store.State.ResultOf(node)).Edges.Count);
        Assert.Empty(view.Store.State.ResultOf(node)!.Warnings);
    }

    /// <summary>Screenshots of the selector editor, light and dark: a fillet's edges with their shape, steps and count;
    /// and the same selector with no rule yet, saying so.</summary>
    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Screenshots(string theme)
    {
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var (window, view) = Open();
            var (plate, _, fillet) = await PlatePostFillet(view);
            view.Store.Dispatch(s => Commands.SelectOf(s, view.Store.Registry, fillet, "edges", plate));
            view.Store.Dispatch(s => Commands.SetSteps(s, fillet, "edges", SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(Axis.X).Last()")));
            await Settle(view);
            Assert.Equal("Selects 2 edges.", Find<TextBlock>(view, "Count.edges").Text);
            Save(window, view, "Show.edges", $"selector-editor-{theme}.png");

            view.Store.Dispatch(s => Commands.SetSteps(s, fillet, "edges", null));
            await Settle(view);
            Assert.True(Has<Button>(view, "All.edges"));
            Save(window, view, "Show.edges", $"selector-no-rule-{theme}.png");
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    // The inspector scrolled to the editor's last control, so the editor shows, and the window saved as a picture.
    private static void Save(Window window, MainView view, string last, string name)
    {
        Dispatcher.UIThread.RunJobs();
        Find<Control>(view, last).BringIntoView();
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame()!;
        var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(folder);
        frame.Save(Path.Combine(folder, name), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}
