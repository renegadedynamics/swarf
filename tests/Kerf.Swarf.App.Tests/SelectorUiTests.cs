using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.State;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Selectors from picks in the app (C14): suggestions, the actions, numbers as a last resort, the toolbar
/// near the selection, the wizard, and showing what an inline selector selects.</summary>
public sealed class SelectorUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static async Task Settle(MainView view, Func<bool>? until = null)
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
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || (until is not null && !until()));
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static bool Has<T>(Visual root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().Any(c => c.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>A box (node 1) in the graph, evaluated and shown.</summary>
    private static async Task<(Node Box, Kerf.Modeling.Part Part)> Box(MainView view)
    {
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        await Settle(view);
        var box = view.Store.State.Graph.Nodes[0];
        return (box, ((PartValue)view.Store.State.ResultOf(box.Id)!).Part);
    }

    private static void Pick(MainView view, Node node, ElementKind kind, IEnumerable<int> numbers) =>
        view.Store.Dispatch(s => Commands.Pick(s, numbers.Select(n => new ElementRef(node.Id.Value, kind, n)).ToHashSet()));

    [AvaloniaFact]
    public async Task Picking_the_top_edges_suggests_their_selector_and_fillet_uses_it()
    {
        var (_, view) = Open();
        var (box, part) = await Box(view);
        var top = SelectorSearch.Selected(part, Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"));
        Pick(view, box, ElementKind.Edge, top);
        await Settle(view, () => Has<RadioButton>(view, "Suggestion1"));

        // Swarf's own rule first (D5): the top face's outer edges; then Kerf's, the top group.
        Assert.Equal("outer edges of the top faces", Find<RadioButton>(view, "Suggestion1").Content);
        Assert.Equal("top edges", Find<RadioButton>(view, "Suggestion2").Content);
        Find<RadioButton>(view, "Suggestion2").IsChecked = true;
        Click(Find<Button>(view, "Action.Fillet"));
        await Settle(view);

        var fillet = view.Store.State.Graph.Nodes[1];
        Assert.Equal("op.fillet", fillet.Operation);
        var edges = Sel.In(fillet);
        Assert.Equal(new NodeReference(box.Id), edges.Of); // the solid the picks were made on: the fillet's own solid
        Assert.Equal(".GroupBy(Axis.Z).Last()", Selectors.Text(Graph.Empty, null, edges.Steps));
        // What it selected when made, worked out from the picks' solid as the selector is made (D6): never left out.
        Assert.Equal(Sel.Remembered(10, 10, 10, ".GroupBy(Axis.Z).Last()"), edges.Expect);
        var result = Assert.IsType<PartValue>(view.Store.State.ResultOf(fillet.Id));
        Assert.Empty(result.Warnings);
        Assert.Equal(fillet.Id, view.Store.State.Selected);
    }

    [AvaloniaFact]
    public async Task Picks_no_selector_fits_are_picked_by_number_and_the_node_warns()
    {
        var (_, view) = Open();
        var (box, part) = await Box(view);
        // Three edges no selector of up to three steps selects alone, found by trying.
        var awkward = Enumerable.Range(0, 12).SelectMany(a => Enumerable.Range(a + 1, 11 - a).SelectMany(b => Enumerable.Range(b + 1, 11 - b).Select(c => new[] { a, b, c })))
            .First(set => SelectorSearch.Suggest(part, Selects.Edges, set, count: 1).Count == 0);
        Pick(view, box, ElementKind.Edge, awkward);
        await Settle(view, () => Has<RadioButton>(view, "Suggestion1"));

        Assert.Contains("(by number)", (string)Find<RadioButton>(view, "Suggestion1").Content!);
        Click(Find<Button>(view, "Action.Selector node"));
        await Settle(view);

        var selector = view.Store.State.Graph.Nodes[1];
        Assert.Equal($".Numbered({string.Join(", ", awkward)})", Sel.Steps(selector, "select"));
        var edges = Assert.IsType<EdgesValue>(view.Store.State.ResultOf(selector.Id));
        Assert.Contains("Picked by number", Assert.Single(edges.Warnings).Message);
        Assert.True(Has<DockPanel>(view, "Warned")); // marked in the graph's output column
        Assert.Contains("Picked by number", Find<TextBlock>(view, "Result.warning").Text);
    }

    [AvaloniaFact]
    public async Task The_toolbar_near_the_picks_adds_a_chamfer()
    {
        var (_, view) = Open();
        var (box, part) = await Box(view);
        view.Model.Session.Resize(950, 860, 1);
        view.Model.Session.FitAll(animate: false);
        var vertical = SelectorSearch.Selected(part, Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z)"));
        Pick(view, box, ElementKind.Edge, vertical);
        await Settle(view);

        var layout = Assert.NotNull(view.Model.Session.ToolbarLayout());
        Assert.Equal(4, layout.Buttons.Length); // fillet, chamfer, selector, similar
        var chamfer = layout.Buttons[1];
        var (x, y) = (chamfer.X + chamfer.Width / 2, chamfer.Y + chamfer.Height / 2);
        view.Model.Session.PointerDown(x, y, Viewer.PointerButton.Left);
        view.Model.Session.PointerUp(x, y, Viewer.PointerButton.Left, Viewer.Modifiers.None);
        await Settle(view);

        var node = view.Store.State.Graph.Nodes[1];
        Assert.Equal("op.chamfer", node.Operation);
        Assert.Equal(".ParallelTo(Axis.Z)", Sel.Steps(node));
        Assert.Null(view.Model.Session.ToolbarLayout()); // the picks went with the edit
    }

    [AvaloniaFact]
    public async Task Select_similar_picks_every_edge_like_the_picked_one()
    {
        var (_, view) = Open();
        var (box, part) = await Box(view);
        var vertical = SelectorSearch.Selected(part, Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z)"));
        Pick(view, box, ElementKind.Edge, [vertical[0]]);
        await Settle(view, () => Has<Button>(view, "Action.Select similar"));
        Click(Find<Button>(view, "Action.Select similar"));
        Assert.Equal(vertical, view.Store.State.Picked.Select(p => p.Index).Order());
    }

    [AvaloniaFact]
    public async Task The_wizard_adds_a_step_and_counts_what_it_selects()
    {
        var (_, view) = Open();
        await Box(view);
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "select.edges"));
        await Settle(view);
        Assert.Equal("No edges chosen yet: pick them in the view, or choose a rule here.", Find<TextBlock>(view, "Count.steps").Text); // none chosen for the maker (D7)

        var add = Find<ComboBox>(view, "AddStep.steps");
        var parallel = add.Items.Cast<object>().Single(i => i.ToString()!.StartsWith("parallel to Z", StringComparison.Ordinal));
        Assert.EndsWith("(→ 4)", parallel.ToString());
        add.SelectedItem = parallel;
        await Settle(view);

        Assert.Equal(".ParallelTo(Axis.Z)", Sel.Steps(view.Store.State.Graph.Nodes[1], "select"));
        Assert.Equal("Selects 4 edges.", Find<TextBlock>(view, "Count.steps").Text);
        Assert.Equal(4, Assert.IsType<EdgesValue>(view.Store.State.ResultOf(view.Store.State.Graph.Nodes[1].Id)).Edges.Count);
    }

    [AvaloniaFact]
    public async Task An_inline_selector_can_be_shown_on_the_solid_it_selects_from()
    {
        var (_, view) = Open();
        var (box, _) = await Box(view);
        view.Store.Dispatch(s => Sel.Ruled(Commands.AddNode(s, view.Store.Registry, "op.fillet"))); // the top edges chosen
        await Settle(view);

        Find<Avalonia.Controls.Primitives.ToggleButton>(view, "Show.edges").IsChecked = true;
        await Settle(view);
        var shown = Shown.For(view.Store.State)!;
        Assert.Equal(box.Id, shown.Node);  // the box, not the fillet
        Assert.Equal(4, shown.Edges.Count); // its top edges, marked
        Assert.Contains("What node 2's Edges selects, on node 1", Find<TextBlock>(view, "ViewStatus").Text);
    }
}
