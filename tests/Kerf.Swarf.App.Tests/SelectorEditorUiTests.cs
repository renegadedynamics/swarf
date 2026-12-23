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
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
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
        view.Store.Dispatch(s => Sel.Ruled(Commands.AddNode(s, registry, "op.fillet"))); // the top edges chosen (D7 chooses none)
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
        Assert.Equal(Sel.Remembered(10, 10, 10, ".GroupBy(Axis.Z).Last()"), edges.Expect);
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
        Assert.Equal("Its shape is missing: post was deleted. Choose another to select of.", Find<TextBlock>(view, "Missing.edges.shape").Text);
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
    public async Task Remember_is_offered_where_the_selection_changed_and_never_on_a_step_carrying_that_change()
    {
        // A fillet remembering eight top edges where it now selects four, and a chamfer of the fillet's lowest edges,
        // whose own selection is as made but carries the fillet's change with its shape (C14, C24): the chamfer's
        // selector offers nothing to remember, as what clears it is at the fillet; the fillet's does.
        var (_, view) = Open();
        var plate = Node.Create("part.box", 1, ("length", new Literal(new NumberValue(40, Dimension.Length))),
            ("width", new Literal(new NumberValue(30, Dimension.Length))), ("height", new Literal(new NumberValue(10, Dimension.Length)))).WithName("plate");
        var stale = Sel.Remembered(40, 30, 10, ".Numbered(0, 1, 2, 3, 4, 5, 6, 7)");
        var eased = Node.Create("op.fillet", 1, ("edges", State.Selectors.Make(Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), new NodeReference(plate.Id), stale)),
            ("radius", new Literal(new NumberValue(2, Dimension.Length)))).WithName("eased");
        var edged = Node.Create("op.chamfer", 1, ("edges", State.Selectors.Make(Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).First()"), new NodeReference(eased.Id))),
            ("length", new Literal(new NumberValue(0.5, Dimension.Length)))).WithName("edged");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, eased, edged), "carried.swarf"));
        await Settle(view);
        var selection = view.Store.State.Selections.Single(p => p.Key.Node == edged.Id).Value;
        Assert.Contains(selection.Warnings, w => w.RaisedAt == eased.Id); // the chamfer's selection carries the fillet's change

        view.Store.Dispatch(s => Commands.Select(s, edged.Id));
        await Settle(view);
        Assert.False(Has<TextBlock>(view, "Remembered.edges"));
        Assert.False(Has<Button>(view, "Remember.edges"));

        view.Store.Dispatch(s => Commands.Select(s, eased.Id));
        await Settle(view);
        Assert.True(Has<Button>(view, "Remember.edges"));
        Assert.StartsWith("This selector now selects 4 edges instead of 8", Find<TextBlock>(view, "Remembered.edges").Text, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task What_it_selected_when_made_is_said_where_it_differs_and_Remember_this_selection_accepts_what_it_selects_now()
    {
        var (_, view) = Open();
        var (plate, _, fillet) = await PlatePostFillet(view);
        // The plate's top edges, remembered as eight of them.
        var stale = Sel.Remembered(10, 10, 10, ".Numbered(0, 1, 2, 3, 4, 5, 6, 7)");
        view.Store.Dispatch(s => Commands.SetArgument(s, fillet, "edges", State.Selectors.Make(Selects.Edges, State.Selectors.Top, new NodeReference(plate), stale), view.Store.Registry));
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

        // With a box above, "A selector" is offered, and makes one of the box with no rule (D7); the first rule offered,
        // chosen, is remembered.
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
        Assert.Null(Sel.In(other.Store.State.Graph[second]).Steps);
        Click(Find<Button>(other, "Suggestion.edges.1"));
        await Settle(other);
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
        view.Store.Dispatch(s => Sel.Ruled(Commands.AddNode(s, registry, "select.edges"), "")); // all of them chosen (D7 chooses none)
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

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    [AvaloniaFact]
    public async Task Steps_typed_that_cant_be_read_stay_with_what_was_wrong_until_they_are_mended_or_given_up()
    {
        var (window, view) = Open();
        var (plate, _, fillet) = await PlatePostFillet(view);
        Type(window, Find<TextBox>(view, "StepsText.edges"), ".Sideways()");
        await Settle(view);
        var problem = Find<TextBlock>(view, "StepsText.edges.problem");
        Assert.True(problem.IsVisible);
        Assert.Equal("Can't read the selector from \".Sideways()\".", problem.Text);
        var before = Edges(view, fillet);

        // The inspector is built again (another node changed, results arrived): what was typed, and why it couldn't be
        // read, are still there. Before, both were lost to the next rebuild.
        view.Store.Dispatch(s => Commands.SetArgument(s, plate, "length", Mm(12)));
        await Settle(view);
        Assert.Equal(".Sideways()", Find<TextBox>(view, "StepsText.edges").Text);
        Assert.True(Find<TextBlock>(view, "StepsText.edges.problem").IsVisible);
        Assert.Equal("Can't read the selector from \".Sideways()\".", Find<TextBlock>(view, "StepsText.edges.problem").Text);
        Assert.Equal(before, Edges(view, fillet)); // and nothing was changed by text that couldn't be read

        // Mended, the steps are set and the problem goes.
        Type(window, Find<TextBox>(view, "StepsText.edges"), ".Where(GeomType.Circle)");
        await Settle(view);
        Assert.Equal(".Where(GeomType.Circle)", Sel.Steps(view.Store.State.Graph[fillet]));
        Assert.False(Find<TextBlock>(view, "StepsText.edges.problem").IsVisible);
        Assert.Equal(".Where(GeomType.Circle)", Find<TextBox>(view, "StepsText.edges").Text);

        // Given up (the steps as they are typed back), the problem goes and nothing changes.
        Type(window, Find<TextBox>(view, "StepsText.edges"), ".Nonsense(");
        await Settle(view);
        Assert.True(Find<TextBlock>(view, "StepsText.edges.problem").IsVisible);
        Type(window, Find<TextBox>(view, "StepsText.edges"), ".Where(GeomType.Circle)");
        await Settle(view);
        Assert.False(Find<TextBlock>(view, "StepsText.edges.problem").IsVisible);
        Assert.Equal(".Where(GeomType.Circle)", Sel.Steps(view.Store.State.Graph[fillet]));

        // "unset" is no rule in any case, by the rule the tools' text reads by.
        Type(window, Find<TextBox>(view, "StepsText.edges"), "Unset");
        await Settle(view);
        Assert.Null(Edges(view, fillet).Steps);
    }

    [AvaloniaFact]
    public async Task The_of_list_shows_a_selector_of_a_functions_input_and_of_the_loop_it_is_in()
    {
        // In a function's body, of the function's input.
        var (_, view) = Open();
        var round = Node.Create("op.fillet", 1, ("edges", new Selector(Selects.Edges, new Input("shape"), State.Selectors.Top, null)), ("radius", Mm(1)));
        var function = new Function("fn.ease", "Ease", [new FunctionInput("shape", ValueKind.Part)], [round]);
        var plate = Node.Create("part.box", 1).WithName("plate");
        var call = Node.Create("fn.ease", 1, ("shape", new NodeReference(plate.Id)));
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, call) with { Functions = [function] }, "ease.swarf"));
        view.Store.Dispatch(s => Commands.Select(Commands.EditFunction(s, function.Id), round.Id));
        await Settle(view);
        var of = Find<ComboBox>(view, "Source.edges.shape");
        Assert.NotNull(of.SelectedItem);
        Assert.Contains("shape", of.SelectedItem!.ToString(), StringComparison.Ordinal);
        Assert.Equal("Selects 4 edges.", Find<TextBlock>(view, "Count.edges").Text); // of the plate the call gives it
        Assert.Equal(4, Sel.In(view.Store.State.Graph.Functions[0].Body[0]).Cases[call.Id.Value]!.Expect.Count); // the call's own (C14)

        // In a loop's body, of the loop itself: its running result.
        var (_, looped) = Open();
        var block = Node.Create("part.box", 1).WithName("block");
        var loop = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(2, Dimension.None))), ("from", new NodeReference(block.Id))).WithName("stepped");
        var chamfer = Node.Create("op.chamfer", 1, ("edges", new Selector(Selects.Edges, new NodeReference(loop.Id), State.Selectors.Top, null)), ("length", Mm(1)));
        looped.Store.Dispatch(_ => Commands.Opened(Graph.Of(block, loop.WithBlocks(Block.Of("body", chamfer))), "stepped.swarf"));
        looped.Store.Dispatch(s => Commands.Select(s, chamfer.Id));
        await Settle(looped);
        var own = Find<ComboBox>(looped, "Source.edges.shape");
        Assert.Equal("↑ stepped: its running result (node 2)", own.SelectedItem!.ToString());
        Assert.Equal("Selects 4 edges.", Find<TextBlock>(looped, "Count.edges").Text);
        Assert.Equal([8, 8, 0], Sel.In(looped.Store.State.Graph[chamfer.Id]).Cases[Ways.Pass(null, loop.Id, 1)]!.Expect.Around.Size); // the last pass's: the top after one bevel
    }

    [AvaloniaFact]
    public async Task For_a_fillet_a_selector_is_of_the_nearest_solid_and_its_of_list_offers_solids_only()
    {
        // A box, then a sketch, then a Fillet with no edges: "A selector" must make one of the box, never of the sketch
        // (confirmed: it did, and the fillet failed, saying its edges were a sketch's).
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        var plate = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "sketch.drawn"));
        var sketch = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.AddNode(SketchCommands.Exit(s), registry, "op.fillet"));
        var fillet = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.SetArgument(s, fillet, "edges", null));
        await Settle(view);
        var source = Find<ComboBox>(view, "Source.edges");
        source.SelectedItem = source.Items.Cast<object>().Single(i => i.ToString() == "A selector");
        await Settle(view);
        Assert.Equal(new NodeReference(plate), Sel.Of(view.Store.State.Graph[fillet]));
        Assert.IsType<PartValue>(view.Store.State.ResultOf(fillet)); // it works, as the changelog says it always does

        var of = Find<ComboBox>(view, "Source.edges.shape");
        Assert.Equal("Choose a solid…", of.PlaceholderText);
        Assert.DoesNotContain(of.Items.Cast<object>(), i => i.ToString()!.Contains("Sketch", StringComparison.OrdinalIgnoreCase));
        Assert.Single(of.Items.Cast<object>());

        // An Extrude's profile may be faces of a sketch's regions: given a selector, the sketch is offered, and the list says so.
        view.Store.Dispatch(s => Commands.AddNode(Commands.Select(s, sketch), registry, "op.extrude"));
        await Settle(view);
        var profile = Find<ComboBox>(view, "Source.profile");
        profile.SelectedItem = profile.Items.Cast<object>().Single(i => i.ToString() == "A selector");
        await Settle(view);
        var faces = Find<ComboBox>(view, "Source.profile.shape");
        Assert.Equal("Choose a solid or a sketch…", faces.PlaceholderText);
        Assert.Equal(2, faces.Items.Count);
    }

    [AvaloniaFact]
    public async Task A_harmless_change_asks_nothing_of_the_maker_and_a_warning_has_one_button()
    {
        var (_, view) = Open();
        var (plate, _, fillet) = await PlatePostFillet(view);
        view.Store.Dispatch(s => Commands.SelectOf(s, view.Store.Registry, fillet, "edges", plate));
        await Settle(view);

        // The box made taller: its top edges are the same four, higher up. Before, every selector's editor then said
        // "Not exactly what it selected when it was made, though near enough not to warn." with a button to press.
        view.Store.Dispatch(s => Commands.SetArgument(Commands.Select(s, fillet), plate, "height", Mm(14)));
        await Settle(view);
        Assert.NotEqual(Sel.In(view.Store.State.Graph[fillet]).Expect, Assert.IsAssignableFrom<SelectionValue>(State.Selectors.Selection(view.Store.State, fillet, "edges")).Now);
        Assert.Empty(view.Store.State.ResultOf(fillet)!.Warnings);
        Assert.False(Has<TextBlock>(view, "Remembered.edges"));
        Assert.False(Has<Button>(view, "Remember.edges"));

        // A box made far taller is no change either (D6): the same top edges, where they were relative to the box.
        view.Store.Dispatch(s => Commands.SetArgument(s, plate, "height", Mm(200)));
        await Settle(view);
        Assert.Empty(view.Store.State.ResultOf(fillet)!.Warnings);

        // A real change warns, with one button to accept it: beside the selector, not a second under the result. Here,
        // a selector given that remembers the bottom edges where its rule selects the top ones.
        view.Store.Dispatch(s => Commands.SetArgument(s, fillet, "edges",
            State.Selectors.Make(Selects.Edges, State.Selectors.Top, new NodeReference(plate), Sel.Remembered(10, 10, 200, ".GroupBy(Axis.Z).First()")), view.Store.Registry));
        await Settle(view);
        Assert.Equal(BuiltIn.SelectionChanged, Assert.Single(view.Store.State.ResultOf(fillet)!.Warnings).Code);
        var buttons = view.GetVisualDescendants().OfType<Button>().Where(b => b.Name is { } name && name.StartsWith("Remember", StringComparison.Ordinal)).ToList();
        Assert.Equal("Remember.edges", Assert.Single(buttons).Name);
        Assert.True(buttons[0].IsEnabled);
        Click(buttons[0]);
        await Settle(view);
        Assert.Empty(view.Store.State.ResultOf(fillet)!.Warnings);
    }

    [AvaloniaFact]
    public async Task The_selector_editors_controls_have_names_for_assistive_technology()
    {
        var (_, view) = Open();
        var (plate, _, fillet) = await PlatePostFillet(view);
        view.Store.Dispatch(s => Commands.Rename(Commands.SelectOf(s, view.Store.Registry, fillet, "edges", plate), fillet, "rounded"));
        view.Store.Dispatch(s => Commands.SetSteps(s, fillet, "edges", SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(Axis.X).Last()")));
        await Settle(view);
        static string? Name(Control control) => Avalonia.Automation.AutomationProperties.GetName(control);

        Assert.Equal("rounded's edges: the solid it selects edges of", Name(Find<ComboBox>(view, "Source.edges.shape")));
        Assert.Equal("rounded's edges: its steps, as text", Name(Find<TextBox>(view, "StepsText.edges")));
        Assert.Equal("rounded's edges: add a step", Name(Find<ComboBox>(view, "AddStep.edges")));
        // Each Remove button says which step it removes.
        Assert.Equal("Remove step 1: parallel to Z", Name(Find<Button>(view, "Remove.edges.1")));
        Assert.Equal("Remove step 2: the last along X", Name(Find<Button>(view, "Remove.edges.2")));
    }

    [AvaloniaFact]
    public async Task A_fillet_of_a_named_selection_says_which_solid_it_works_on_and_where_to_change_it()
    {
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        var plate = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.Rename(s, plate, "plate"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "select.edges"));
        var edges = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.Rename(s, edges, "uprights"));
        // A Fillet added after an Edges node takes that node as its edges (D2, rule 1).
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.fillet"));
        var fillet = view.Store.State.Selected!.Value;
        await Settle(view);
        Assert.Equal(new NodeReference(edges), view.Store.State.Graph[fillet].Arguments["edges"]);
        Assert.Equal("It works on the solid uprights selects of: plate. To work on another solid, change uprights's Of.", Find<TextBlock>(view, "Via.edges").Text);

        // And it can't be spliced, which the refusal says in words a newcomer can follow, with what to do instead.
        var refused = Moves.Step(view.Store.State, fillet, -1, MoveMode.Splice).Refused;
        Assert.NotNull(refused);
        Assert.StartsWith("Node 3 can't be spliced: its edges come from uprights, and uprights says which solid they are of. To work on another solid, change uprights's Of.", refused, StringComparison.Ordinal);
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
