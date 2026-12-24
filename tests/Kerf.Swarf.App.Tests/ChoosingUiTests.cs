using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The view going straight to picking (D7 of docs/format-4.md, V1 of its work; <see cref="Choose"/>): a node added with
/// nothing chosen puts the view in choosing its edges or faces; each click on the solid, through the view's own pointer
/// events at a real size, adds one or takes it away; the rule the picks make is found as part of the pick, shown with
/// the others they could be, and written into the node by the same command; Enter keeps it, Esc leaves nothing chosen,
/// and the whole choice is one undo step. Measuring and sketch mode keep their own clicks. Nothing here waits on a
/// clock: a pick's rule is in when the pick returns.
/// </summary>
public sealed class ChoosingUiTests
{
    // The search for a pick's rule (AppStore.Search) as the store makes it, or one a test gives (that fails, say).
    private delegate IReadOnlyList<SelectorSteps> Search(ModelShape part, Selects of, int[] picks);

    private static (Window Window, MainView View) Open(bool strict = true, Search? search = null, Evaluator? evaluator = null)
    {
        // Strict, as every test's store is, unless a test is of what the app does when the store won't take a change.
        var store = search is null
            ? new AppStore(OnUi.Post(), evaluator: evaluator) { Strict = strict }
            : new AppStore(OnUi.Post(), evaluator: evaluator) { Strict = strict, Search = (part, of, picks) => search(part, of, picks) };
        var view = new MainView(store, new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    /// <summary>The app settled: the store idle and the view shown.</summary>
    private static async Task Settle(MainView view, Func<bool>? until = null)
    {
        // Rounds of the UI thread's work, not a clock: what the app does in the background (the evaluation) is given each
        // round, and a test that never settles fails after very many, saying so.
        var rounds = 0;
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            if (++rounds > 10_000)
            {
                throw new Xunit.Sdk.XunitException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || (until is not null && !until()));
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    /// <summary>An operation added from the palette, as choosing it there does.</summary>
    private static void Add(MainView view, string operation) => view.PaletteCommands().Single(i => i.Id == operation).Run();

    private static async Task Press(Window window, MainView view, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        await Settle(view);
    }

    /// <summary>A 30 × 20 × 10 mm box, added from the palette, shown in a view of a real size, looked at whole.</summary>
    private static async Task<(Window Window, MainView View, Node Box, Part Part)> Box(bool strict = true, Search? search = null, Evaluator? evaluator = null)
    {
        var (window, view) = Open(strict, search, evaluator);
        Add(view, "part.box");
        await Settle(view);
        var box = view.Store.State.Graph.Nodes[0];
        view.Store.Dispatch(s => Commands.SetArgument(Commands.SetArgument(s, box.Id, "length", new Literal(new NumberValue(30, Dimension.Length))),
                                                      box.Id, "width", new Literal(new NumberValue(20, Dimension.Length))));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        return (window, view, view.Store.State.Graph.Nodes[0], ((PartValue)view.Store.State.ResultOf(box.Id)!).Part);
    }

    // A click on the view, where a point of the model is drawn.
    private static void ClickAt(MainView view, Kerf.Geometry.Point3D point, Viewer.Modifiers modifiers = Viewer.Modifiers.None)
    {
        var session = view.Model.Session;
        var at = session.Camera.Project(new Vector3((float)point.X, (float)point.Y, (float)point.Z), session.Width, session.Height)!.Value;
        session.PointerMove(at.X, at.Y, modifiers);
        // As a hand does it: any key held goes down before the button, and is still held as it comes up. A Shift+click
        // that doesn't move is a click with Shift, not a box.
        session.PointerDown(at.X, at.Y, Viewer.PointerButton.Left, modifiers);
        session.PointerUp(at.X, at.Y, Viewer.PointerButton.Left, modifiers);
    }

    private static void ClickEdge(MainView view, Part part, int edge, Viewer.Modifiers modifiers = Viewer.Modifiers.None) =>
        ClickAt(view, part.Edges()[edge].Center(), modifiers);

    private static void ClickFace(MainView view, Part part, int face, Viewer.Modifiers modifiers = Viewer.Modifiers.None) =>
        ClickAt(view, part.Faces()[face].Center(), modifiers);

    // A small box drawn right to left over a point of the model, so it takes what crosses it, with the keys held as it began.
    private static void BoxOver(MainView view, Kerf.Geometry.Point3D point, Viewer.Modifiers modifiers)
    {
        var session = view.Model.Session;
        var at = session.Camera.Project(new Vector3((float)point.X, (float)point.Y, (float)point.Z), session.Width, session.Height)!.Value;
        session.PointerDown(at.X + 6, at.Y + 6, Viewer.PointerButton.Left, modifiers);
        session.PointerMove(at.X, at.Y, modifiers);
        session.PointerMove(at.X - 6, at.Y - 6, modifiers);
        session.PointerUp(at.X - 6, at.Y - 6, Viewer.PointerButton.Left, modifiers);
    }

    /// <summary>A box while choosing does as any box (Keys 3, the review): with no keys it replaces the picks, with Shift
    /// it adds, with Ctrl it toggles, by the keys held as it began.</summary>
    [AvaloniaFact]
    public async Task A_box_while_choosing_replaces_adds_or_toggles_by_its_keys()
    {
        var (window, view, _, part) = await Box();
        Add(view, "op.fillet");
        await Settle(view);
        var top = Selected(part, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()");
        int[] Picked() => [.. view.Store.State.Picked.Select(p => p.Index).Order()];
        ClickEdge(view, part, top[0]);
        await Settle(view);
        Assert.Equal([top[0]], Picked());

        BoxOver(view, part.Edges()[top[1]].Center(), Viewer.Modifiers.None);
        await Settle(view);
        Assert.Equal([top[1]], Picked()); // replaced

        BoxOver(view, part.Edges()[top[0]].Center(), Viewer.Modifiers.Shift);
        await Settle(view);
        Assert.Equal(top.Order(), Picked()); // added

        BoxOver(view, part.Edges()[top[1]].Center(), Viewer.Modifiers.Control);
        await Settle(view);
        Assert.Equal([top[0]], Picked()); // toggled off
        Assert.NotNull(view.Store.State.Choosing);
        window.Close();
    }

    private static int[] Selected(Part part, Selects of, string steps) => SelectorSearch.Selected(part, of, SelectorSteps.Parse(steps));

    private static Selector Selector(AppState s, NodeId node, string parameter = "edges") => Assert.IsType<Selector>(s.Graph[node].Arguments[parameter]);

    private static string Text(SelectorSteps? steps) => Selectors.Text(Graph.Empty, null, steps);

    [AvaloniaFact]
    public async Task A_fillet_added_with_nothing_picked_goes_straight_to_choosing_and_keeps_the_rule_the_clicks_make()
    {
        var (window, view, box, part) = await Box();
        var undo = view.Store.State.History.Undo.Count;
        Add(view, "op.fillet");
        await Settle(view);

        // Straight to choosing: the box shown to pick on, a line saying what to do in the fillet's own words, nothing chosen.
        var s = view.Store.State;
        var fillet = s.Selected!.Value;
        Assert.Equal("op.fillet", s.Graph[fillet].Operation);
        Assert.Equal((fillet, "edges", Selects.Edges), (s.Choosing!.Node, s.Choosing.Parameter, s.Choosing.Selects));
        Assert.Null(s.Choosing.Rule);
        Assert.True(view.Model.Choosing.IsVisible);
        Assert.Equal("Click the edges to round.", Find<TextBlock>(view, "ChoosingPrompt").Text);
        Assert.StartsWith("Nothing picked yet: nothing is rounded.", Find<TextBlock>(view, "ChoosingPicked").Text);
        Assert.Equal(box.Id, State.Shown.For(s)!.Node);
        Assert.Equal(ElementKinds.Edges, view.Model.Session.Filter); // only edges light up under the pointer
        Assert.Null(Selector(s, fillet).Steps);
        Assert.DoesNotContain(Find<Control>(view, "Sidebar").GetVisualDescendants().OfType<Button>(), b => b.Name == "Action.Fillet"); // the picks panel stays out of it

        // The two long top edges, clicked: the rule they make is found, shown and written into the fillet at once.
        var top = Selected(part, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()");
        Assert.Equal(2, top.Length);
        ClickEdge(view, part, top[0]);
        await Settle(view);
        Assert.Single(view.Store.State.Picked);
        ClickEdge(view, part, top[1]);
        await Settle(view);

        s = view.Store.State;
        Assert.Equal(top.Order(), s.Picked.Select(p => p.Index).Order());
        Assert.All(s.Picked, p => Assert.Equal(box.Id.Value, p.Item));
        var rule = Assert.IsType<SelectorSteps>(s.Choosing!.Rule);
        Assert.Equal(rule, s.Choosing.Offered[0]);
        Assert.Equal(Selected(part, Selects.Edges, Text(rule)).Order(), top.Order()); // exactly the picks
        var shown = Find<RadioButton>(view, "Rule1");
        Assert.Equal(Selectors.Describe(rule, Selects.Edges), shown.Content);
        Assert.True(shown.IsChecked);
        Assert.Equal("2 edges picked, kept as the rule:", Find<TextBlock>(view, "ChoosingPicked").Text);
        Assert.Equal(Text(rule), Text(Selector(s, fillet).Steps));
        var rounded = Assert.IsType<PartValue>(s.ResultOf(fillet));
        Assert.True(rounded.Part.Volume < part.Volume); // the result follows the choice as it grows
        Assert.DoesNotContain(rounded.Warnings, w => w.Code == Core.Operations.BuiltIn.NothingChosen);
        Assert.Null(view.Model.Measures.Current); // the clicks were the choice's, not picks to measure

        // Enter keeps the rule shown: the view shows the fillet's result again, the selector remembers what it selected.
        await Press(window, view, Key.Enter, PhysicalKey.Enter);
        s = view.Store.State;
        Assert.Null(s.Choosing);
        Assert.Empty(s.Picked);
        Assert.False(view.Model.Choosing.IsVisible);
        Assert.Equal(fillet, State.Shown.For(s)!.Node);
        Assert.Equal(Text(rule), Text(Selector(s, fillet).Steps));
        Assert.Equal(Selectors.Picked(part, Selects.Edges, rule), Selector(s, fillet).Expect);
        Assert.Empty(s.ResultOf(fillet)!.Warnings);

        // One undo step for the whole choice, after the one for adding the fillet.
        Assert.Equal(undo + 2, s.History.Undo.Count);
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Null(Selector(view.Store.State, fillet).Steps);
        Assert.Null(view.Store.State.Choosing); // undo doesn't go back to choosing
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Null(view.Store.State.Graph.Find(fillet));
        view.Store.Dispatch(Commands.Redo);
        view.Store.Dispatch(Commands.Redo);
        await Settle(view);
        Assert.Equal(Text(rule), Text(Selector(view.Store.State, fillet).Steps));
    }

    [AvaloniaFact]
    public async Task T_or_Smooth_run_takes_the_picks_on_along_the_whole_run_and_keeps_the_rule_that_follows_it()
    {
        var (window, view, box, _) = await Box();
        Add(view, "op.fillet");
        view.Store.Dispatch(s => Commands.SetArgument(s, s.Selected!.Value, "edges", new Selector(Selects.Edges, new NodeReference(box.Id), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)));
        await Settle(view);
        await Press(window, view, Key.Escape, PhysicalKey.Escape);
        var round = view.Store.State.Graph.Nodes[^1];
        var part = ((PartValue)view.Store.State.ResultOf(round.Id)!).Part;
        Add(view, "op.chamfer");
        await Settle(view);
        Assert.False(Find<Button>(view, "ChoosingSmoothRun").IsVisible); // nothing picked to take on
        await Press(window, view, Key.T, PhysicalKey.T);
        Assert.Equal(SmoothRuns.NothingPicked, view.Store.State.Choosing!.Said);

        var top = Selected(part, Selects.Edges, ".GroupBy(Axis.Z).Last()");
        Assert.Equal(8, top.Length);
        ClickEdge(view, part, Selected(part, Selects.Edges, ".GroupBy(Axis.Z).Last().Where(GeomType.Line).GroupBy(Axis.X).Last()")[0]);
        await Settle(view);
        Assert.True(Find<Button>(view, "ChoosingSmoothRun").IsVisible);
        var undo = view.Store.State.History.Undo.Count;
        await Press(window, view, Key.T, PhysicalKey.T);

        var s = view.Store.State;
        var chamfer = s.Selected!.Value;
        Assert.Equal(top.Order(), s.Picked.Select(p => p.Index).Order());
        Assert.IsType<ChainStep>(s.Choosing!.Rule!.Steps[^1]);
        Assert.IsType<ChainStep>(Selector(s, chamfer).Steps!.Steps[^1]);
        Assert.Equal("8 edges picked, kept as the rule:", Find<TextBlock>(view, "ChoosingPicked").Text);
        Assert.Null(s.Choosing.Said);
        Assert.Equal(undo, s.History.Undo.Count); // the choice is one step

        // Again: the run is whole already, so nothing more is taken, and it says so.
        Find<Button>(view, "ChoosingSmoothRun").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Equal(8, view.Store.State.Picked.Count);
        Assert.Equal("No other edge carries on smoothly from these.", view.Store.State.Choosing!.Said);

        // Kept, the rule follows an edit: the plate made longer, the whole outline is still bevelled.
        await Press(window, view, Key.Enter, PhysicalKey.Enter);
        view.Store.Dispatch(s => Commands.SetArgument(s, box.Id, "length", new Literal(new NumberValue(50, Dimension.Length))));
        await Settle(view);
        s = view.Store.State;
        Assert.Equal(8, Selector(s, chamfer).Steps!.Edges(((PartValue)s.ResultOf(round.Id)!).Part).Count);
        Assert.Empty(s.ResultOf(chamfer)!.Warnings);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Edges_picked_before_a_node_are_taken_on_along_their_run_by_the_picks_own_action()
    {
        var (window, view, _, part) = await Box();
        ClickEdge(view, part, Selected(part, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()")[0]);
        await Settle(view);
        var said = new List<string>();
        var picks = PicksPanel.Read(view.Store.State).Picks!;
        var action = Assert.Single(PickActions.For(view.Store, picks, () => PicksPanel.Simplest(view.Store, picks)), a => a.Id == "smooth-run");
        action.Invoke(said.Add);
        Assert.Equal(["No other edge carries on smoothly from this one."], said);
        Assert.Single(view.Store.State.Picked);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_second_click_on_a_picked_edge_takes_it_away_and_another_rule_can_be_chosen()
    {
        var (window, view, _, part) = await Box();
        Add(view, "op.fillet");
        await Settle(view);
        var fillet = view.Store.State.Selected!.Value;
        var top = Selected(part, Selects.Edges, ".GroupBy(Axis.Z).Last()");
        foreach (var edge in top)
        {
            ClickEdge(view, part, edge);
            await Settle(view);
        }

        Assert.Equal(4, view.Store.State.Picked.Count);

        // All four top edges: more than one rule selects exactly them, each offered, the simplest chosen.
        var c = view.Store.State.Choosing!;
        Assert.True(c.Offered.Count > 1);
        var other = c.Offered[1];
        Pointing.Click(window, Find<RadioButton>(view, "Rule2"), "the second rule");
        await Settle(view);
        Assert.Equal(other, view.Store.State.Choosing!.Rule);
        Assert.Equal(Text(other), Text(Selector(view.Store.State, fillet).Steps));

        // Clicked again, quickly and with no key held: taken away, never taken for half of a double-click.
        ClickEdge(view, part, top[1]);
        await Settle(view);
        Assert.Equal(3, view.Store.State.Picked.Count);
        Assert.Equal(Selected(part, Selects.Edges, Text(Selector(view.Store.State, fillet).Steps)).Order(), top.Where(e => e != top[1]).Order());
    }

    [AvaloniaFact]
    public async Task Escape_leaves_the_fillet_with_nothing_chosen_and_redo_takes_it_back()
    {
        var (window, view, _, part) = await Box();
        Add(view, "op.fillet");
        await Settle(view);
        var fillet = view.Store.State.Selected!.Value;
        var undo = view.Store.State.History.Undo.Count;
        var top = Selected(part, Selects.Edges, ".GroupBy(Axis.Z).Last()");
        ClickEdge(view, part, top[0]);
        await Settle(view);
        Assert.NotNull(Selector(view.Store.State, fillet).Steps);

        await Press(window, view, Key.Escape, PhysicalKey.Escape);
        var s = view.Store.State;
        Assert.Null(s.Choosing);
        Assert.Empty(s.Picked);
        Assert.Null(Selector(s, fillet).Steps);
        Assert.Equal(undo, s.History.Undo.Count);
        Assert.Contains(s.ResultOf(fillet)!.Warnings, w => w.Code == Core.Operations.BuiltIn.NothingChosen); // still said

        // Esc is a reflex: redo takes it back, the rule as it was.
        var kept = Assert.Single(s.History.Redo);
        Assert.True(s.CanRedo);
        view.Store.Dispatch(Commands.Redo);
        await Settle(view);
        Assert.NotNull(Selector(view.Store.State, fillet).Steps);
        Assert.Same(kept.Graph, view.Store.State.Graph);
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);

        // The inspector's rules stay, and "Choose in the view" starts choosing again.
        Pointing.Click(window, Find<Button>(view, "Choose.edges"), "Choose in the view");
        await Settle(view);
        Assert.Equal(fillet, view.Store.State.Choosing?.Node);
    }

    [AvaloniaFact]
    public async Task With_nothing_picked_the_bar_offers_the_operations_rules_with_their_counts()
    {
        var (window, view, _, _) = await Box();
        Add(view, "op.fillet");
        await Settle(view);
        var fillet = view.Store.State.Selected!.Value;

        var first = Find<Button>(view, "Offer1");
        Assert.Equal("Outer edges of the top faces · 4", first.Content);
        Pointing.Click(window, first, "the first rule offered"); // choosing a rule there is choosing it, as in the inspector, and ends choosing
        await Settle(view);
        Assert.Null(view.Store.State.Choosing);
        Assert.Equal("outer edges of the top faces", Selectors.Describe(Selector(view.Store.State, fillet).Steps, Selects.Edges));
        Assert.Empty(view.Store.State.ResultOf(fillet)!.Warnings);
    }

    [AvaloniaFact]
    public async Task Edges_picked_before_adding_are_the_first_picks()
    {
        var (_, view, box, part) = await Box();
        // Two the view shows (it looks along -1, 1, -1: the one at -X, +Y is behind the box).
        var upright = Selected(part, Selects.Edges, ".ParallelTo(Axis.Z)").Where(e => part.Edges()[e].Center() is var c && !(c.X < 0 && c.Y > 0)).ToArray();
        ClickEdge(view, part, upright[0]);
        ClickEdge(view, part, upright[1], Viewer.Modifiers.Shift);
        await Settle(view);
        Assert.Equal(2, view.Store.State.Picked.Count);

        Add(view, "op.chamfer");
        await Settle(view);
        var s = view.Store.State;
        var chamfer = s.Selected!.Value;
        Assert.Equal("Click the edges to bevel.", Find<TextBlock>(view, "ChoosingPrompt").Text);
        Assert.Equal(2, s.Picked.Count);
        Assert.All(s.Picked, p => Assert.Equal(box.Id.Value, p.Item));
        Assert.Equal(Selected(part, Selects.Edges, Text(Selector(s, chamfer).Steps)).Order(), upright.Take(2).Order());
    }

    [AvaloniaFact]
    public async Task Selecting_another_node_leaves_choosing_keeping_the_rule_and_selecting_a_node_never_starts_choosing()
    {
        var (window, view, box, part) = await Box();
        Add(view, "op.fillet");
        await Settle(view);
        var fillet = view.Store.State.Selected!.Value;
        ClickEdge(view, part, Selected(part, Selects.Edges, ".GroupBy(Axis.Z).Last()")[0]);
        await Settle(view);
        var kept = Selector(view.Store.State, fillet).Steps;

        view.Graph.Focus(); // the graph's arrows: in the 3D view itself they turn it (D6)
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp); // the box, the node above
        Assert.Equal(box.Id, view.Store.State.Selected);
        Assert.Null(view.Store.State.Choosing);
        Assert.Equal(kept, Selector(view.Store.State, fillet).Steps);

        // A second fillet, left with nothing chosen by Esc: walking the graph with the arrow keys passes over it without
        // the view jumping into choosing, and Enter renames it, as it renames any node. Choosing starts when a step is
        // added, or when the maker asks.
        await Press(window, view, Key.Down, PhysicalKey.ArrowDown);
        Add(view, "op.fillet");
        await Settle(view);
        var second = view.Store.State.Selected!.Value;
        await Press(window, view, Key.Escape, PhysicalKey.Escape);
        view.Graph.Focus(); // the graph's arrows: in the 3D view itself they turn it (D6)
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp);
        await Press(window, view, Key.Down, PhysicalKey.ArrowDown);
        Assert.Equal(second, view.Store.State.Selected);
        Assert.Null(view.Store.State.Choosing);
        Assert.False(view.Model.Choosing.IsVisible);
        await Press(window, view, Key.Enter, PhysicalKey.Enter);
        Assert.Null(view.Store.State.Choosing);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBox>(), b => b.Name?.StartsWith("NameBox", StringComparison.Ordinal) == true);
    }

    [AvaloniaFact]
    public async Task A_click_on_another_shape_is_refused_saying_why()
    {
        var (_, view, box, _) = await Box();
        Add(view, "part.cylinder");
        await Settle(view);
        var cylinder = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.Select(s, box.Id));
        Add(view, "op.fillet"); // after the box: its edges are the box's
        await Settle(view);
        Assert.NotNull(view.Store.State.Choosing);

        view.Store.Dispatch(s => Choose.Click(s, new ElementRef(cylinder.Value, ElementKind.Edge, 0)));
        await Settle(view);
        var said = Find<TextBlock>(view, "ChoosingSaidText").Text;
        Assert.Contains("is on", said);
        Assert.Contains("Click one of", said);
        Assert.True(Find<StackPanel>(view, "ChoosingSaid").IsVisible); // with its icon, not colour alone
        Assert.Empty(view.Store.State.Picked);

        view.Store.Dispatch(s => Choose.Click(s, new ElementRef(box.Id.Value, ElementKind.Face, 0)));
        Assert.Contains("click an edge, not a face", view.Store.State.Choosing!.Said);
    }

    [AvaloniaFact]
    public async Task Measuring_and_sketch_mode_keep_their_own_clicks()
    {
        var (window, view, _, part) = await Box();
        Add(view, "op.fillet");
        await Settle(view);
        var fillet = view.Store.State.Selected!.Value;
        var top = Selected(part, Selects.Edges, ".GroupBy(Axis.Z).Last()");
        ClickEdge(view, part, top[0]);
        await Settle(view);

        // I (pinning, the common core's; it was M) leaves choosing, keeping the rule, and pins nothing: the picks were the
        // selector's, not a measurement.
        await Press(window, view, Key.I, PhysicalKey.I);
        Assert.Null(view.Store.State.Choosing);
        Assert.NotNull(Selector(view.Store.State, fillet).Steps);
        Assert.Empty(view.Model.Measures.Pinned);

        // Out of choosing, a click picks, with any filter, and what's picked is measured.
        Assert.Equal(ElementKinds.All, view.Model.Session.Filter);
        var filleted = ((PartValue)view.Store.State.ResultOf(fillet)!).Part;
        ClickFace(view, filleted, Selected(filleted, Selects.Faces, ".GroupBy(Axis.Z).Last()")[0]);
        await Settle(view, () => view.Model.Measures.Current is { Problem: null } m && !m.Headline.Contains('…'));
        Assert.Single(view.Store.State.Picked);
        await Press(window, view, Key.I, PhysicalKey.I);
        Assert.Single(view.Model.Measures.Pinned);

        // Choosing again, then a sketch from the palette: sketch mode takes over and choosing ends.
        Add(view, "op.fillet");
        await Settle(view);
        Assert.NotNull(view.Store.State.Choosing);
        Add(view, Core.Operations.Flow.Sketch);
        await Settle(view);
        Assert.Null(view.Store.State.Choosing);
        Assert.NotNull(view.Store.State.Sketching);
        Assert.False(view.Model.Choosing.IsVisible);
    }

    [AvaloniaFact]
    public async Task A_shell_chooses_faces_and_a_draft_too()
    {
        var (window, view, _, part) = await Box();
        Add(view, "op.shell");
        await Settle(view);
        var shell = view.Store.State.Selected!.Value;
        Assert.Equal("Click the faces to leave open.", Find<TextBlock>(view, "ChoosingPrompt").Text);
        Assert.Equal(ElementKinds.Faces, view.Model.Session.Filter);
        var topFace = Selected(part, Selects.Faces, ".GroupBy(Axis.Z).Last()")[0];
        ClickFace(view, part, topFace);
        await Settle(view);
        Assert.Equal("top faces", Find<RadioButton>(view, "Rule1").Content);
        await Press(window, view, Key.Enter, PhysicalKey.Enter);
        Assert.Equal(".GroupBy(Axis.Z).Last()", Text(Selector(view.Store.State, shell, "openings").Steps));
        Assert.True(Assert.IsType<PartValue>(view.Store.State.ResultOf(shell)).Part.Volume < part.Volume / 2);

        // A draft after the box (selected again): its faces to draft, in the word the draft uses everywhere, a side picked.
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[0].Id));
        Add(view, "op.draft");
        await Settle(view);
        var draft = view.Store.State.Selected!.Value;
        Assert.Equal("Click the faces to draft.", Find<TextBlock>(view, "ChoosingPrompt").Text);
        var side = Selected(part, Selects.Faces, ".GroupBy(Axis.Y).First()")[0];
        ClickFace(view, part, side);
        await Settle(view);
        await Press(window, view, Key.Enter, PhysicalKey.Enter);
        var steps = Selector(view.Store.State, draft, "faces").Steps;
        Assert.Equal([side], Selected(part, Selects.Faces, Text(steps)));
        Assert.IsType<PartValue>(view.Store.State.ResultOf(draft));
    }

    // ----- After a pick: its rule is in when the pick returns (D7), so whatever comes next does what it always does

    /// <summary>A box and a fillet added after it, choosing; with the fillet, the long top edges (two that the view shows)
    /// and the undo count once the fillet is added. With <paramref name="above"/>, that operation is added first: a
    /// sketch, left empty, between the box and the fillet; an Edges node, left with nothing chosen, after the fillet
    /// (which is added after the box, so that its edges are the box's).</summary>
    private static async Task<(Window Window, MainView View, Node Box, Part Part, NodeId Fillet, int[] Top, int Added)> Fillet(
        bool strict = true, Search? search = null, string? above = null, Evaluator? evaluator = null)
    {
        var (window, view, box, part) = await Box(strict, search, evaluator);
        if (above is not null)
        {
            Add(view, above);
            await Settle(view);
            view.Store.Dispatch(SketchCommands.Exit);
            view.Store.Dispatch(st => above == Core.Operations.BuiltIn.SelectEdges ? Commands.Select(st, box.Id) : st);
            await Settle(view);
        }

        Add(view, "op.fillet");
        await Settle(view);
        var top = Selected(part, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()");
        Assert.Equal(2, top.Length);
        return (window, view, box, part, view.Store.State.Selected!.Value, top, view.Store.State.History.Undo.Count);
    }

    /// <summary><see cref="Fillet"/>, then both long top edges clicked, one after the other: the order of events every
    /// review of V1 began with. Their rule is in, as the choice's one step.</summary>
    private static async Task<(Window Window, MainView View, Node Box, Part Part, NodeId Fillet, int[] Top, int Added, SelectorSteps Both)> TwoPicked(
        bool strict = true, Search? search = null, string? above = null)
    {
        var (window, view, box, part, fillet, top, added) = await Fillet(strict, search, above);
        ClickEdge(view, part, top[0]);
        ClickEdge(view, part, top[1]);
        await Settle(view);
        var both = SelectorOf(view, fillet).Steps!;
        Assert.Equal(top.Order(), EdgesOf(part, SelectorOf(view, fillet)));
        Assert.Equal("2 edges picked, kept as the rule:", Picked(view));
        Assert.Equal(added + 1, view.Store.State.History.Undo.Count);
        return (window, view, box, part, fillet, top, added, both);
    }

    /// <summary>
    /// The evaluator's work behind a gate the test shuts and opens (as MeasureUiTests holds it): while shut, nothing the
    /// graph's evaluation works out afresh comes back, however fast or loaded the machine, so "before the evaluation has
    /// answered" is made so, never hoped for. What it has kept from before (the box, unchanged) still comes back at once.
    /// </summary>
    private sealed class Held
    {
        private TaskCompletionSource _gate = Opened();

        public Held() => Evaluator = new Evaluator(scheduler: async (work, token) =>
        {
            await Volatile.Read(ref _gate).Task.WaitAsync(token).ConfigureAwait(false);
            return await Task.Run(work, token).ConfigureAwait(false);
        });

        public Evaluator Evaluator { get; }

        public void Shut() => Volatile.Write(ref _gate, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

        public void Open() => Volatile.Read(ref _gate).TrySetResult();

        private static TaskCompletionSource Opened()
        {
            var open = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            open.SetResult();
            return open;
        }
    }

    private static string Picked(MainView view) => Find<TextBlock>(view, "ChoosingPicked").Text ?? "";

    private static Selector SelectorOf(MainView view, NodeId fillet) => Selector(view.Store.State, fillet);

    private static int[] EdgesOf(Part part, Selector selector) => Selected(part, Core.Selection.Selects.Edges, Text(selector.Steps)).Order().ToArray();

    // What the message after an edit says, or nothing where it is hidden.
    private static string Message(MainView view) =>
        view.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "ToldText" && t.IsEffectivelyVisible)?.Text ?? "";

    // An edit as an assistant makes it, through the store from outside the maker's choice (MCP, or the chat).
    private static void Assistant(MainView view, Func<AppState, AppState> command) => new Assist.StoreWorkspace(view.Store, a => a()).Apply(command);

    // Every state the store passes through from now, in order: the first is what the next command itself returned.
    private static List<AppState> Watch(MainView view)
    {
        var seen = new List<AppState>();
        view.Store.Changed += (_, after) => seen.Add(after);
        return seen;
    }

    private static double Number(AppState s, NodeId node, string parameter) => ((NumberValue)((Literal)s.Graph[node].Arguments[parameter]).Value).Number;

    /// <summary>
    /// The state a pick's own command returned holds the picks and their rule, both: the rule the search finds first
    /// for exactly those picks (not their numbers), written into the selector, as the choice's one step.
    /// </summary>
    private static void AssertRuleIn(AppState s, NodeId node, Part part, int[] picks, int steps)
    {
        Assert.Equal(picks.Order(), s.Picked.Select(p => p.Index).Order());
        var selector = Selector(s, node);
        Assert.False(selector.Steps!.IsNumbered);
        Assert.Equal(picks.Order(), EdgesOf(part, selector));
        Assert.Equal(SelectorSearch.Suggest(part, Selects.Edges, [.. picks.Order()])[0].Bound(selector.Of), selector.Steps);
        Assert.Equal(s.Choosing!.Rule!.Bound(selector.Of), selector.Steps);
        Assert.Equal(steps, s.History.Undo.Count);
        Assert.Null(s.Told?.Kept);
    }

    /// <summary>Every way of picking.</summary>
    public enum Picking
    {
        Click,
        ShiftClickToAdd,
        ShiftClickToTakeAway,
        Box,
        BeforeAdding,
    }

    [AvaloniaTheory]
    [InlineData(Picking.Click)]
    [InlineData(Picking.ShiftClickToAdd)]
    [InlineData(Picking.ShiftClickToTakeAway)]
    [InlineData(Picking.Box)]
    [InlineData(Picking.BeforeAdding)]
    public async Task Each_way_of_picking_returns_the_picks_and_their_rule_in_one_command(Picking way)
    {
        if (way == Picking.BeforeAdding)
        {
            // Two upright edges the view shows, picked before a chamfer is added: the add's step, then the choice's, both
            // made by the add's one command, the rule in.
            var (_, before, box, solid) = await Box();
            var upright = Selected(solid, Selects.Edges, ".ParallelTo(Axis.Z)").Where(e => solid.Edges()[e].Center() is var c && !(c.X < 0 && c.Y > 0)).Take(2).ToArray();
            ClickEdge(before, solid, upright[0]);
            ClickEdge(before, solid, upright[1], Viewer.Modifiers.Shift);
            await Settle(before);
            var undo = before.Store.State.History.Undo.Count;
            var watched = Watch(before);
            Add(before, "op.chamfer");
            var added = watched[0];
            Assert.Equal(box.Id.Value, Assert.Single(added.Picked.Select(p => p.Item).Distinct()));
            AssertRuleIn(added, added.Choosing!.Node, solid, upright, undo + 2);
            await Settle(before);
            Assert.Equal("2 edges picked, kept as the rule:", Picked(before));
            return;
        }

        var (_, view, _, part, fillet, top, steps) = await Fillet();
        if (way is Picking.ShiftClickToAdd or Picking.ShiftClickToTakeAway)
        {
            ClickEdge(view, part, top[0]);
            if (way == Picking.ShiftClickToTakeAway)
            {
                ClickEdge(view, part, top[1]);
            }

            await Settle(view);
        }

        var seen = Watch(view);
        int[] picks;
        switch (way)
        {
            case Picking.Click:
                ClickEdge(view, part, top[0]);
                picks = [top[0]];
                break;
            case Picking.ShiftClickToAdd:
                ClickEdge(view, part, top[1], Viewer.Modifiers.Shift);
                picks = top;
                break;
            case Picking.ShiftClickToTakeAway:
                ClickEdge(view, part, top[1], Viewer.Modifiers.Shift);
                picks = [top[0]];
                break;
            default:
            {
                // A box drawn over the whole view, left to right: every edge of the box, in one command.
                var session = view.Model.Session;
                session.PointerDown(10, 10, Viewer.PointerButton.Left, Viewer.Modifiers.Shift);
                session.PointerMove(session.Width - 10, session.Height - 10, Viewer.Modifiers.Shift);
                session.PointerUp(session.Width - 10, session.Height - 10, Viewer.PointerButton.Left, Viewer.Modifiers.Shift);
                picks = [.. Enumerable.Range(0, part.Edges().Count)];
                break;
            }
        }

        AssertRuleIn(Assert.IsType<AppState>(seen.FirstOrDefault()), fillet, part, picks, steps + 1);
        await Settle(view);
        var count = picks.Length;
        Assert.Equal($"{count} edge{(count == 1 ? "" : "s")} picked, kept as the rule:", Picked(view));
        Assert.True(Find<RadioButton>(view, "Rule1").IsChecked);
        Assert.Null(view.Model.Measures.Current); // the clicks were the choice's, not picks to measure
    }

    /// <summary>Every way of leaving, and every kind of command, straight after the picks.</summary>
    public enum Doing
    {
        Enter,
        Done,
        Escape,
        ArrowKey,
        SelectingInTheGraph,
        Measuring,
        ShowingWhatItSelects,
        EditingAFunction,
        SketchMode,
        SketchTool,
        ChoosingForAnotherSelector,
        EditOfAnotherNode,
        EditOfItsRadius,
        DeletingIt,
        AddingFromThePalette,
        Moving,
        Undo,
        Save,
        SaveAs,
        KeepingARow,
        New,
        Open,
        Reload,
        Assistant,
    }

    [AvaloniaTheory]
    [InlineData(Doing.Enter)]
    [InlineData(Doing.Done)]
    [InlineData(Doing.Escape)]
    [InlineData(Doing.ArrowKey)]
    [InlineData(Doing.SelectingInTheGraph)]
    [InlineData(Doing.Measuring)]
    [InlineData(Doing.ShowingWhatItSelects)]
    [InlineData(Doing.EditingAFunction)]
    [InlineData(Doing.SketchMode)]
    [InlineData(Doing.SketchTool)]
    [InlineData(Doing.ChoosingForAnotherSelector)]
    [InlineData(Doing.EditOfAnotherNode)]
    [InlineData(Doing.EditOfItsRadius)]
    [InlineData(Doing.DeletingIt)]
    [InlineData(Doing.AddingFromThePalette)]
    [InlineData(Doing.Moving)]
    [InlineData(Doing.Undo)]
    [InlineData(Doing.Save)]
    [InlineData(Doing.SaveAs)]
    [InlineData(Doing.KeepingARow)]
    [InlineData(Doing.New)]
    [InlineData(Doing.Open)]
    [InlineData(Doing.Reload)]
    [InlineData(Doing.Assistant)]
    public async Task Whatever_is_done_straight_after_the_picks_does_what_it_always_does(Doing doing)
    {
        var above = doing switch
        {
            Doing.SketchMode or Doing.SketchTool or Doing.Moving => Core.Operations.Flow.Sketch,
            Doing.ChoosingForAnotherSelector => Core.Operations.BuiltIn.SelectEdges,
            _ => null,
        };
        var (window, view, box, _, fillet, _, added, both) = await TwoPicked(above: above);
        var picked = view.Store.State;
        Assert.True(picked.Dirty); // the picks changed the graph
        var files = (FakeFiles)view.Files;
        var seen = Watch(view);
        switch (doing)
        {
            case Doing.Enter:
                await Press(window, view, Key.Enter, PhysicalKey.Enter);
                break;
            case Doing.Done:
                Pointing.Click(window, Find<Button>(view, "ChoosingDone"), "Done");
                await Settle(view);
                break;
            case Doing.Escape:
                await Press(window, view, Key.Escape, PhysicalKey.Escape);
                break;
            case Doing.ArrowKey:
                view.Graph.Focus(); // the graph's arrows (in the 3D view itself they turn it)
                await Press(window, view, Key.Up, PhysicalKey.ArrowUp); // the box, the node above
                break;
            case Doing.SelectingInTheGraph:
                view.Store.Dispatch(st => Commands.Select(st, box.Id)); // as a click on its row in the graph does
                await Settle(view);
                break;
            case Doing.Measuring:
                await Press(window, view, Key.I, PhysicalKey.I); // pinning (the common core's I; it was M)
                break;
            case Doing.ShowingWhatItSelects:
                view.Store.Dispatch(st => Commands.Inspect(st, "edges"));
                await Settle(view);
                break;
            case Doing.EditingAFunction:
                view.PaletteCommands().Single(i => i.Title == "New function").Run();
                await Settle(view);
                break;
            case Doing.SketchMode or Doing.SketchTool:
                view.PaletteCommands().Single(i => i.Title == (doing == Doing.SketchTool ? "Sketch: Line" : "Draw the selected sketch in the view")).Run();
                await Settle(view);
                break;
            case Doing.ChoosingForAnotherSelector:
            {
                var edges = picked.Graph.Nodes.Single(n => n.Operation == Core.Operations.BuiltIn.SelectEdges).Id;
                view.Store.Dispatch(st => Choose.Start(st, view.Store.Registry, edges)); // as its Choose in the view does
                await Settle(view);
                break;
            }

            case Doing.EditOfAnotherNode:
                view.Store.Dispatch(st => Commands.SetArgument(st, box.Id, "height", Mm(12)));
                await Settle(view);
                break;
            case Doing.EditOfItsRadius:
                view.Store.Dispatch(st => Commands.SetArgument(st, fillet, "radius", Mm(2)));
                await Settle(view);
                break;
            case Doing.DeletingIt:
                await view.DeleteAsync();
                await Settle(view);
                break;
            case Doing.AddingFromThePalette:
                Add(view, "part.box");
                await Settle(view);
                break;
            case Doing.Moving:
                await view.MoveAsync(-1, MoveMode.Carry);
                await Settle(view);
                break;
            case Doing.Undo:
                await Press(window, view, Key.Z, PhysicalKey.Z, RawInputModifiers.Control);
                break;
            case Doing.Save:
            case Doing.SaveAs:
                await view.SaveAsync(ask: doing == Doing.SaveAs);
                await Settle(view);
                break;
            case Doing.KeepingARow:
                // What keeping a row as the maker's own dispatches, once it has written the preferences: a library of
                // the app's, not the document's.
                view.Store.Dispatch(st => st with { Library = new TableLibrary(st.Library.Shipped, [.. st.Library.Makers]) });
                await Settle(view);
                break;
            case Doing.New:
            case Doing.Open:
                if (doing == Doing.Open)
                {
                    var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
                    files.ToOpen = ("plate.swarf", System.Text.Encoding.UTF8.GetBytes(Core.Files.GraphFile.Write(Graph.Of(plate))));
                }

                await Press(window, view, doing == Doing.New ? Key.N : Key.O, doing == Doing.New ? PhysicalKey.N : PhysicalKey.O, RawInputModifiers.Control);
                Assert.Empty(seen); // asked first, as of any unsaved change: nothing yet
                Assert.Contains("has unsaved changes. Discard them and", view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "BannerText" && t.IsEffectivelyVisible).Text);
                Pointing.Click(window, view.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "Discard") && b.IsEffectivelyVisible), "Discard");
                await Settle(view);
                break;
            case Doing.Reload:
            {
                // As the Reload button does, with what the file on disk now holds: the box made taller elsewhere.
                var onDisk = picked.Graph.Replace(picked.Graph[box.Id].WithArgument("height", Mm(12)));
                view.Store.Dispatch(st => Commands.Reloaded(st, onDisk));
                await Settle(view);
                break;
            }

            case Doing.Assistant:
                Assistant(view, st => Commands.SetArgument(st, box.Id, "height", Mm(12)));
                await Settle(view);
                break;
        }

        // The first change is the command's own, whole: nothing came before it, and nothing was left to come after.
        var s = view.Store.State;
        var first = Assert.IsType<AppState>(seen.FirstOrDefault());
        Assert.Equal(s.History.Undo.Count, first.History.Undo.Count);
        Assert.Equal(s.Choosing?.Node, first.Choosing?.Node);
        Assert.Equal(s.Document, first.Document);
        switch (doing)
        {
            case Doing.Enter or Doing.Done or Doing.Measuring:
                Assert.Null(s.Choosing);
                Assert.Same(picked.Graph, s.Graph);
                Assert.Equal(fillet, s.Selected);
                Assert.Empty(view.Model.Measures.Pinned);
                break;
            case Doing.Escape:
                // As choosing found it, taken back as undo takes a step back: redo brings back the rule last shown.
                Assert.Null(s.Choosing);
                Assert.Null(SelectorOf(view, fillet).Steps);
                Assert.Equal(added, s.History.Undo.Count);
                view.Store.Dispatch(Commands.Redo);
                await Settle(view);
                Assert.Equal(both, SelectorOf(view, fillet).Steps);
                break;
            case Doing.ArrowKey or Doing.SelectingInTheGraph:
                Assert.Null(s.Choosing);
                Assert.Equal(box.Id, s.Selected);
                Assert.Same(picked.Graph, s.Graph);
                break;
            case Doing.ShowingWhatItSelects:
                Assert.Null(s.Choosing);
                Assert.Equal("edges", s.Inspecting);
                Assert.Same(picked.Graph, s.Graph);
                break;
            case Doing.EditingAFunction:
                Assert.Null(s.Choosing);
                Assert.NotNull(s.Editing);
                Assert.Equal(added + 2, s.History.Undo.Count);
                break;
            case Doing.SketchMode or Doing.SketchTool:
                Assert.Null(s.Choosing);
                Assert.Equal(s.Graph.Nodes.Single(n => n.Operation == Core.Operations.Flow.Sketch).Id, s.Sketching?.Node);
                Assert.True(doing == Doing.SketchMode || s.Sketching!.Tool == SketchTool.Line); // the tool chosen, in the sketch opened for it
                Assert.Equal(both, SelectorOf(view, fillet).Steps);
                break;
            case Doing.ChoosingForAnotherSelector:
                Assert.Equal(Core.Operations.BuiltIn.SelectEdges, s.Graph[s.Choosing!.Node].Operation);
                Assert.Empty(s.Picked);
                Assert.Equal(both, SelectorOf(view, fillet).Steps);
                break;
            case Doing.EditOfAnotherNode or Doing.Assistant or Doing.Reload:
                // An edit elsewhere ends choosing, a step of its own after the choice's: undo takes it back, then the picks.
                Assert.Null(s.Choosing);
                Assert.Equal(12, Number(s, box.Id, "height"));
                Assert.Equal(both, SelectorOf(view, fillet).Steps);
                Assert.Equal(added + 2, s.History.Undo.Count);
                view.Store.Dispatch(Commands.Undo);
                await Settle(view);
                Assert.Equal(10, Number(view.Store.State, box.Id, "height"));
                Assert.Equal(both, SelectorOf(view, fillet).Steps);
                view.Store.Dispatch(Commands.Undo);
                await Settle(view);
                Assert.Null(SelectorOf(view, fillet).Steps);
                break;
            case Doing.EditOfItsRadius:
                // The node's other input: choosing goes on, the radius a step of its own.
                Assert.Equal(fillet, s.Choosing?.Node);
                Assert.Equal(2, Number(s, fillet, "radius"));
                Assert.Equal(both, SelectorOf(view, fillet).Steps);
                Assert.Equal(added + 2, s.History.Undo.Count);
                Assert.Equal("2 edges picked, kept as the rule:", Picked(view));
                break;
            case Doing.DeletingIt:
                Assert.Null(s.Choosing);
                Assert.Null(s.Graph.Find(fillet));
                Assert.Equal(added + 2, s.History.Undo.Count);
                break;
            case Doing.AddingFromThePalette:
                Assert.Null(s.Choosing);
                Assert.Equal(picked.Graph.Nodes.Count + 1, s.Graph.Nodes.Count);
                Assert.NotEqual(fillet, s.Selected);
                Assert.Equal(added + 2, s.History.Undo.Count);
                break;
            case Doing.Moving:
                Assert.Null(s.Choosing);
                Assert.Equal([box.Id, fillet], s.Graph.Nodes.Take(2).Select(n => n.Id)); // moved above the sketch
                Assert.Equal(added + 2, s.History.Undo.Count);
                break;
            case Doing.Undo:
                // Undo takes back the last step, the picks': the fillet as it was added. Redo brings them back.
                Assert.Null(s.Choosing);
                Assert.Null(SelectorOf(view, fillet).Steps);
                Assert.Equal(added, s.History.Undo.Count);
                view.Store.Dispatch(Commands.Redo);
                await Settle(view);
                Assert.Equal(both, SelectorOf(view, fillet).Steps);
                break;
            case Doing.Save or Doing.SaveAs:
                // Saved, clean, under the name given, and the file holds the rule.
                Assert.Equal("saved.swarf", s.FileName);
                Assert.False(s.Dirty);
                Assert.Same(picked.Graph, s.Graph);
                var written = Core.Files.GraphFile.Read(files.Saved!);
                Assert.Equal(Text(both), Text(Assert.IsType<Selector>(written[fillet].Arguments["edges"]).Steps));
                Assert.Equal(fillet, s.Choosing?.Node); // choosing goes on: a save is no way out
                break;
            case Doing.KeepingARow:
                Assert.NotSame(picked.Library, s.Library);
                Assert.Same(picked.Graph, s.Graph);
                Assert.Equal(fillet, s.Choosing?.Node);
                break;
            case Doing.New or Doing.Open:
                Assert.NotSame(picked.Document, first.Document); // the new document, straight away
                Assert.Null(s.Graph.Find(fillet));
                Assert.Null(s.Choosing);
                break;
        }

        Assert.DoesNotContain("kept by number", Message(view));
    }

    [AvaloniaFact]
    public async Task The_chat_assistants_edit_while_choosing_is_made_once_its_note_said_once_and_the_selection_follows_it()
    {
        var (_, view, _, _, fillet, _, added, both) = await TwoPicked();

        // As the chat panel makes its edits: the selection follows each one, and the reply carries its notes. A Move of
        // the box, given after the fillet: the box is named so that the move can refer to it, which is a note.
        var following = new Assist.FollowingWorkspace(new Assist.StoreWorkspace(view.Store, a => a()));
        var tools = new Assist.AssistantTools(following);
        var runs = 0;
        view.Store.Changed += (before, after) => runs += ReferenceEquals(before.Graph, after.Graph) ? 0 : 1;
        var reply = await tools.Add("op.move", new Dictionary<string, string> { ["shape"] = "@1" }, after: "2", cancellationToken: TestContext.Current.CancellationToken);
        await Settle(view);

        var s = view.Store.State;
        var moved = s.Graph.Nodes.Single(n => n.Operation == "op.move").Id;
        Assert.Equal(moved, s.Selected); // the selection followed the edit
        Assert.Null(s.Choosing); // an edit elsewhere ends choosing, keeping the rule
        Assert.Equal(both, SelectorOf(view, fillet).Steps);
        Assert.Equal(added + 2, s.History.Undo.Count);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(reply, " was named "));

        // The selection is still the assistant's to move: the maker hasn't taken over.
        following.Finish();
        await Settle(view);
        Assert.Equal(moved, view.Store.State.Selected);
        Assert.True(runs >= 1);
    }

    [AvaloniaFact]
    public async Task A_pick_after_an_undo_lets_the_redo_line_go_as_any_edit_does()
    {
        // The first edge's rule in and kept, the radius typed and undone (so there is something to redo), then Choose in
        // the view again and the second edge picked: an edit, so nothing is left to redo, and redo does nothing.
        var (window, view, _, part, fillet, top, added) = await Fillet();
        ClickEdge(view, part, top[0]);
        await Settle(view);
        await Press(window, view, Key.Enter, PhysicalKey.Enter);
        view.Store.Dispatch(st => Commands.SetArgument(st, fillet, "radius", Mm(2)));
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.True(view.Store.State.CanRedo);
        Pointing.Click(window, Find<Button>(view, "Choose.edges"), "Choose in the view");
        await Settle(view);
        ClickEdge(view, part, top[1]);
        await Settle(view);

        var picked = view.Store.State;
        Assert.False(picked.CanRedo);
        Assert.Equal(top.Order(), EdgesOf(part, Selector(picked, fillet)));
        Assert.Equal(added + 2, picked.History.Undo.Count);
        await Press(window, view, Key.Y, PhysicalKey.Y, RawInputModifiers.Control);
        Assert.Same(picked.Graph, view.Store.State.Graph);
        Assert.Equal(fillet, view.Store.State.Choosing?.Node);
        Assert.NotEqual(2, Number(view.Store.State, fillet, "radius"));
    }

    [AvaloniaFact]
    public async Task A_rule_typed_in_the_inspector_straight_after_a_pick_stands()
    {
        var (window, view, _, part, fillet, top, added) = await Fillet();
        ClickEdge(view, part, top[0]);
        await Settle(view);

        // The maker's own rule, typed beside the one the pick made: it is the rule kept, and choosing ends with it.
        var box = Find<TextBox>(view, "StepsText.edges");
        box.Focus();
        box.Text = ".GroupBy(Axis.Z).Last()";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);
        var s = view.Store.State;
        Assert.Equal(".GroupBy(Axis.Z).Last()", Text(Selector(s, fillet).Steps));
        Assert.Null(s.Choosing);
        Assert.Equal(added + 2, s.History.Undo.Count);
        Assert.Equal(Selected(part, Selects.Edges, ".GroupBy(Axis.Z).Last()").Order(), EdgesOf(part, Selector(s, fillet)));
    }

    [AvaloniaFact]
    public async Task A_node_in_a_function_being_edited_is_named_in_place()
    {
        var body = N("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10))).WithName("body");
        var function = new Function("fn.ease", "Ease", [], [body]);
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(N("fn.ease").WithName("called")) with { Functions = [function] }, "ease.swarf") with { Editing = function.Id });
        await Settle(view);
        var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        graph.EditName(body.Id);
        Assert.True(graph.Naming);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_functions_name_committed_while_choosing_in_its_body_keeps_the_picks_rule()
    {
        // A function whose body rounds a box, edited; its fillet chosen for in the view.
        var body = N("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10))).WithName("body");
        var round = N("op.fillet", ("edges", new Selector(Selects.Edges, new NodeReference(body.Id), null, null)), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [], [body, round]);
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(N("fn.ease").WithName("called")) with { Functions = [function] }, "ease.swarf") with { Editing = function.Id });
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Store.Dispatch(st => Choose.Start(st, view.Store.Registry, round.Id));
        await Settle(view);
        Assert.Equal(round.Id, view.Store.State.Choosing?.Node);

        // The name typed in the function's header; then an edge picked, before the name is committed.
        var name = Find<TextBox>(view, "FunctionName");
        name.Focus();
        name.Text = "Rounded";
        var part = ((PartValue)view.Store.State.ResultOf(body.Id)!).Part;
        var edge = Selected(part, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()")[0];
        view.Store.Dispatch(st => Choose.Click(st, new ElementRef(body.Id.Value, ElementKind.Edge, edge), search: view.Store.Search));
        var rule = Sel.In(view.Store.State.Graph.Functions[0].Body[1]).Steps;
        Assert.NotNull(rule);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);

        // Renamed, and the body as the pick left it: the header's change is to the name alone.
        var now = view.Store.State.Graph.Functions[0];
        Assert.Equal("Rounded", now.Name);
        Assert.Equal(rule, Sel.In(now.Body[1]).Steps);
    }

    [AvaloniaFact]
    public async Task Two_picks_in_quick_succession_then_Enter_keep_the_rule_for_both()
    {
        // In quick succession, made so rather than left to how fast the machine is: the evaluation each pick starts is held
        // until both picks and Enter are made, with the UI thread's own work run between them, as it is between a maker's
        // clicks. (Without the hold, how much of it had answered by Enter was the machine's to say.)
        var held = new Held();
        var (window, view, _, part, fillet, top, added) = await Fillet(evaluator: held.Evaluator);
        held.Shut();
        ClickEdge(view, part, top[0]);
        Pointing.Drawn(window);
        Assert.True(view.Store.State.Evaluating);
        Assert.Null(view.Store.State.ResultOf(fillet)); // the first pick not yet evaluated again
        ClickEdge(view, part, top[1]);
        Pointing.Drawn(window);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);

        // Both count, their rule kept and choosing over, before the evaluation has answered; and so still once it has.
        void Kept()
        {
            var s = view.Store.State;
            Assert.Null(s.Choosing);
            Assert.Equal(top.Order(), EdgesOf(part, SelectorOf(view, fillet)));
            Assert.False(SelectorOf(view, fillet).Steps!.IsNumbered);
            Assert.Equal(added + 1, s.History.Undo.Count);
        }

        Assert.Null(view.Store.State.ResultOf(fillet));
        Kept();
        held.Open();
        await Settle(view);
        Assert.IsType<PartValue>(view.Store.State.ResultOf(fillet));
        Kept();
    }

    [AvaloniaFact]
    public async Task Leaving_straight_after_the_first_pick_keeps_its_rule_as_the_choices_step()
    {
        // Straight after, made so: the pick's evaluation held until the key is pressed (as above).
        var held = new Held();
        var (window, view, box, part, fillet, top, added) = await Fillet(evaluator: held.Evaluator);
        held.Shut();
        ClickEdge(view, part, top[0]);
        view.Graph.Focus(); // the graph's arrows: in the 3D view itself they turn it (D6)
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        window.KeyRelease(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Assert.Null(view.Store.State.ResultOf(fillet)); // not yet evaluated again
        void Kept()
        {
            Assert.Null(view.Store.State.Choosing);
            Assert.Equal(box.Id, view.Store.State.Selected);
            Assert.Equal([top[0]], EdgesOf(part, SelectorOf(view, fillet)));
            Assert.Equal(added + 1, view.Store.State.History.Undo.Count);
        }

        Kept();
        held.Open();
        await Settle(view);
        Kept();

        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Null(SelectorOf(view, fillet).Steps);
        Assert.NotNull(view.Store.State.Graph.Find(fillet)); // the add is a step of its own
    }

    [AvaloniaFact]
    public async Task A_pick_made_while_the_unsaved_changes_question_is_open_is_in_the_document_until_it_goes()
    {
        var (window, view, _, part, fillet, top, added) = await Fillet();
        ClickEdge(view, part, top[0]);
        await Settle(view);
        var document = view.Store.State.Document;

        // New asks first; the maker picks another edge meanwhile, its rule in at once, then discards.
        await Press(window, view, Key.N, PhysicalKey.N, RawInputModifiers.Control);
        Assert.Contains("has unsaved changes", view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "BannerText" && t.IsEffectivelyVisible).Text);
        ClickEdge(view, part, top[1]);
        Assert.Equal(top.Order(), EdgesOf(part, SelectorOf(view, fillet)));
        Assert.Equal(added + 1, view.Store.State.History.Undo.Count);
        // The question beside it is still true (the document is still unsaved), so it stays as it was.
        await Settle(view);
        Assert.Contains("has unsaved changes", view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "BannerText" && t.IsEffectivelyVisible).Text);
        await Settle(view);
        var seen = Watch(view);
        Pointing.Click(window, view.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "Discard") && b.IsEffectivelyVisible), "Discard");
        await Settle(view);

        // The new document, as asked, straight away: nothing of the choice came first.
        Assert.NotSame(document, seen[0].Document);
        var s = view.Store.State;
        Assert.Empty(s.Graph.Nodes);
        Assert.Null(s.Choosing);
    }

    [AvaloniaFact]
    public async Task A_search_that_fails_keeps_the_picks_by_number_and_says_so_once_in_the_bar_and_in_that_steps_message()
    {
        var (window, view, box, part, fillet, top, added) = await Fillet(search: (_, _, _) => throw new InvalidCastException("something Swarf never expected"));
        ClickEdge(view, part, top[0]);
        ClickEdge(view, part, top[1]);
        await Settle(view);

        // Kept by number, as one ordinary step, the choice's; the bar says it is a fault in Swarf, with what went wrong.
        var s = view.Store.State;
        Assert.True(SelectorOf(view, fillet).Steps!.IsNumbered);
        Assert.Equal(top.Order(), EdgesOf(part, SelectorOf(view, fillet)));
        Assert.Equal(added + 1, s.History.Undo.Count);
        Assert.True(Find<StackPanel>(view, "ChoosingFault").IsVisible);
        var said = Find<TextBlock>(view, "ChoosingFaultText").Text!;
        Assert.Contains("fault in Swarf", said);
        Assert.Contains("InvalidCastException: something Swarf never expected", said);
        Assert.Equal("2 edges picked, kept by number:", Picked(view));
        // Never "no rule selects exactly these": with the search failed, whether one does isn't known. The fault's own
        // words say they are kept by number and that the node warns.
        Assert.False(Find<StackPanel>(view, "ChoosingNumbered").IsVisible);
        Assert.Contains("kept by number", said);
        Assert.Contains("warns", said);
        Assert.DoesNotContain("No rule selects", said);

        // Said once, in that step's message.
        Assert.Equal("InvalidCastException: something Swarf never expected", s.Told?.Kept?.Fault);
        Assert.Contains("Swarf couldn't find the rule for the 2 edges you picked for node 2, which is a fault in Swarf", Message(view));
        Assert.Contains("They are kept by number, so node 2 warns", Message(view));
        // A fault in Swarf: Report a problem… is offered where it is said, in the bar and in the step's message (C23).
        Assert.True(Find<Button>(view, "ChoosingFaultReport").IsEffectivelyVisible);
        Assert.True(Find<Button>(view, "ToldReport").IsEffectivelyVisible);
        Assert.Contains(s.ResultOf(fillet)!.Warnings, w => w.Code == Core.Operations.BuiltIn.PickedByNumber);
        await Press(window, view, Key.Enter, PhysicalKey.Enter);
        Assert.Null(view.Store.State.Choosing);
        Assert.True(SelectorOf(view, fillet).Steps!.IsNumbered);

        // Not said again by the next edit, which says nothing of its own, nor by a reload.
        view.Store.Dispatch(st => Commands.SetArgument(st, box.Id, "height", Mm(12)));
        await Settle(view);
        Assert.Null(view.Store.State.Told?.Kept);
        Assert.DoesNotContain("kept by number", Message(view));
        var graph = view.Store.State.Graph;
        view.Store.Dispatch(st => Commands.Reloaded(st, graph));
        await Settle(view);
        Assert.Null(view.Store.State.Told);
        Assert.DoesNotContain("kept by number", Message(view));

        // Undo back to the step that kept them says it again: it is that step's message, and no other's.
        view.Store.Dispatch(Commands.Undo);
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.NotNull(view.Store.State.Told?.Kept);
    }

    [AvaloniaFact]
    public async Task A_search_that_meets_a_bug_in_Kerf_says_it_as_Kerfs_and_Kerfs_refusal_in_Swarfs_words()
    {
        // The second review of kerf/offline-21 (S1): the search for a pick's rule reads boxes from Kerf, and a bug in Kerf
        // there ended the search as KerfFaulted, which the bar said as "a fault in Swarf", quoting the exception.
        var fault = Kerf.Diagnostic.Error(new Kerf.DiagnosticCode(Core.KerfFaults.Fault), "A planted fault.");
        var (_, view, _, part, _, top, _) = await Fillet(search: (_, _, _) => throw new Core.KerfFaulted("a pick's box, to find the nearest", [fault], asked: false));
        ClickEdge(view, part, top[0]);
        await Settle(view);

        var s = view.Store.State;
        Assert.Equal(Core.FaultOf.KerfBug, s.Choosing!.FaultWhose);
        var said = Find<TextBlock>(view, "ChoosingFaultText").Text!;
        Assert.Contains("because of a fault in Kerf, the modelling library Swarf is built on (a bug in Kerf), not in your picks; please report it", said, StringComparison.Ordinal);
        Assert.DoesNotContain("fault in Swarf", said, StringComparison.Ordinal);
        // Kerf's own code is the detail, never the exception's type and text, nor Kerf's words (D17).
        Assert.Contains("(kerf.engine-fault)", said, StringComparison.Ordinal);
        Assert.DoesNotContain("A planted fault", said, StringComparison.Ordinal);
        Assert.DoesNotContain("KerfFaulted", said, StringComparison.Ordinal);
        Assert.Contains("kept by number", said, StringComparison.Ordinal);
        Assert.True(Find<Button>(view, "ChoosingFaultReport").IsEffectivelyVisible);
        Assert.Contains("Swarf couldn't find the rule for the edge you picked for node 2, because of a fault in Kerf", Message(view), StringComparison.Ordinal);
        Assert.DoesNotContain("fault in Swarf", Message(view), StringComparison.Ordinal);
        Assert.True(Find<Button>(view, "ToldReport").IsEffectivelyVisible);

        // Kerf's refusal, as Kerf marks it (a direction of no length): Kerf refused, not a fault to report.
        var (_, refusing, _, part2, _, top2, _) = await Fillet(search: (_, _, _) =>
        {
            _ = new Kerf.Geometry.Direction3D(0, 0, 0);
            return [];
        });
        ClickEdge(refusing, part2, top2[0]);
        await Settle(refusing);
        Assert.Equal(Core.FaultOf.KerfRefused, refusing.Store.State.Choosing!.FaultWhose);
        var refused = Find<TextBlock>(refusing, "ChoosingFaultText").Text!;
        Assert.Contains("as Kerf refused something the search asked of it, so whether a rule selects exactly these isn't known", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("fault in", refused, StringComparison.Ordinal);
        Assert.Contains("kept by number", refused, StringComparison.Ordinal);
        Assert.False(Find<Button>(refusing, "ChoosingFaultReport").IsEffectivelyVisible);
        Assert.DoesNotContain(refusing.GetVisualDescendants().OfType<Button>(), b => b.Name == "ToldReport" && b.IsEffectivelyVisible);

        // Thrown inside Kerf but not marked by it (the third review, S1): Kerf's or Swarf's, to report, never "Kerf refused"
        // with Kerf's diagnostic of it (engine.fault) as the detail.
        var (_, unmarked, _, part3, _, top3, _) = await Fillet(search: (_, _, _) =>
        {
            Kerf.Testing.Inside.Thrower.Refusal();
            return [];
        });
        ClickEdge(unmarked, part3, top3[0]);
        await Settle(unmarked);
        Assert.Equal(Core.FaultOf.Unknown, unmarked.Store.State.Choosing!.FaultWhose);
        var either = Find<TextBlock>(unmarked, "ChoosingFaultText").Text!;
        Assert.Contains("which is a fault in Swarf or in Kerf (Swarf can't tell which here); please report it", either, StringComparison.Ordinal);
        Assert.DoesNotContain("refused", either, StringComparison.Ordinal);
        Assert.DoesNotContain("kerf.engine-fault", either, StringComparison.Ordinal);
        Assert.True(Find<Button>(unmarked, "ChoosingFaultReport").IsEffectivelyVisible);
        Assert.True(Find<Button>(unmarked, "ToldReport").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task The_unsaved_mark_is_on_after_a_pick_that_changes_the_graph_and_off_when_the_graph_is_the_saved_one_again()
    {
        var (window, view, _, part, _, top, _) = await Fillet();
        await view.SaveAsync(ask: false);
        await Settle(view);
        var title = Find<TextBlock>(view, "Title");
        Assert.False(view.Store.State.Dirty);
        Assert.DoesNotContain("•", title.Text);

        ClickEdge(view, part, top[0]);
        await Settle(view);
        Assert.True(view.Store.State.Dirty);
        Assert.StartsWith("• ", title.Text);

        // Esc puts the selector back as choosing found it: the saved graph again.
        await Press(window, view, Key.Escape, PhysicalKey.Escape);
        Assert.False(view.Store.State.Dirty);
        Assert.DoesNotContain("•", title.Text);

        // A pick, and the same edge taken away again: no change, so no mark.
        Pointing.Click(window, Find<Button>(view, "Choose.edges"), "Choose in the view");
        await Settle(view);
        ClickEdge(view, part, top[0]);
        await Settle(view);
        Assert.True(view.Store.State.Dirty);
        ClickEdge(view, part, top[0]);
        await Settle(view);
        Assert.False(view.Store.State.Dirty);
        Assert.DoesNotContain("•", title.Text);
    }

    [AvaloniaFact]
    public async Task Typing_the_radius_beside_the_picks_leaves_choosing_on_and_a_click_while_the_model_is_worked_out_again_counts()
    {
        var (_, view, box, part, fillet, top, added) = await Fillet();
        ClickEdge(view, part, top[0]);
        await Settle(view);

        // The radius typed: an edit of the same node's other input, which leaves choosing on, picks and all.
        view.Store.Dispatch(st => Commands.SetArgument(st, fillet, "radius", Mm(2)));
        Assert.True(view.Store.State.Evaluating);
        Assert.NotNull(view.Store.State.Choosing);
        Assert.Single(view.Store.State.Picked);

        // Clicked while the model is still being worked out again (nothing has run on the UI thread since): read against
        // the shape the view shows, which stays the box, and the rule found on it there and then.
        ClickEdge(view, part, top[1]);
        var s = view.Store.State;
        Assert.True(s.Evaluating);
        Assert.Null(s.Choosing!.Said);
        Assert.All(s.Picked, p => Assert.Equal(box.Id.Value, p.Item));
        Assert.Equal(top.Order(), EdgesOf(part, Selector(s, fillet)));
        await Settle(view);
        s = view.Store.State;
        Assert.NotNull(s.Choosing);
        Assert.Equal(2, Number(s, fillet, "radius"));
        Assert.Equal(added + 3, s.History.Undo.Count); // the first edge's rule, the radius, then both edges' rule
    }

    [AvaloniaFact]
    public async Task Escape_with_the_list_of_what_is_under_the_pointer_open_closes_the_list_and_nothing_else()
    {
        var (window, view, _, part, fillet, top, _) = await Fillet();
        ClickEdge(view, part, top[0]);
        await Settle(view);
        var rule = Selector(view.Store.State, fillet).Steps;

        await Press(window, view, Key.L, PhysicalKey.L); // the list of what is under the pointer
        Assert.True(view.Model.Session.StackOpen);
        await Press(window, view, Key.Escape, PhysicalKey.Escape);
        Assert.False(view.Model.Session.StackOpen);
        Assert.NotNull(view.Store.State.Choosing);
        Assert.Single(view.Store.State.Picked);
        Assert.Equal(rule, Selector(view.Store.State, fillet).Steps);

        // A second Esc is the choice's.
        await Press(window, view, Key.Escape, PhysicalKey.Escape);
        Assert.Null(view.Store.State.Choosing);
    }

    [AvaloniaFact]
    public async Task A_pick_taken_away_again_leaves_no_step_and_a_quick_second_click_never_turns_the_view()
    {
        var searched = 0;
        var (_, view, _, part, fillet, top, added) = await Fillet(search: (part, of, picks) =>
        {
            searched++;
            return SelectorSearch.Suggest(part, of, picks);
        });
        var camera = view.Model.Session.Camera.Pose;
        ClickEdge(view, part, top[0]);
        await Settle(view);
        Assert.Equal(added + 1, view.Store.State.History.Undo.Count);

        // The same edge again, straight away and with no key held: taken away, not a double-click.
        ClickEdge(view, part, top[0]);
        await Settle(view);
        var s = view.Store.State;
        Assert.Empty(s.Picked);
        Assert.Equal(1, searched); // no picks: no rule to find
        Assert.Null(Selector(s, fillet).Steps);
        Assert.Equal(added, s.History.Undo.Count); // nothing changed, so no step
        Assert.Equal(camera, view.Model.Session.Camera.Pose);
        Assert.StartsWith("Nothing picked yet", Picked(view));
    }

    [AvaloniaFact]
    public async Task The_nodes_own_failure_with_the_picks_is_said_in_the_bar()
    {
        var (_, view, _, part, fillet, top, _) = await Fillet();
        ClickEdge(view, part, top[0]);
        await Settle(view);
        view.Store.Dispatch(st => Commands.SetArgument(st, fillet, "radius", Mm(40)));
        await Settle(view);
        var error = Assert.IsType<ErrorValue>(view.Store.State.ResultOf(fillet));
        Assert.True(Find<StackPanel>(view, "ChoosingFails").IsVisible);
        var said = Find<TextBlock>(view, "ChoosingFailsText").Text!;
        Assert.Contains("fails with these edges", said);
        Assert.Contains(error.Message, said);
    }

    [AvaloniaFact]
    public async Task Picks_made_before_adding_that_dont_fit_are_named_and_the_rest_kept()
    {
        var (_, view, box, part) = await Box();
        var upright = Selected(part, Selects.Edges, ".ParallelTo(Axis.Z)").First(e => part.Edges()[e].Center() is var c && !(c.X < 0 && c.Y > 0));
        ClickEdge(view, part, upright);
        ClickFace(view, part, Selected(part, Selects.Faces, ".GroupBy(Axis.Z).Last()")[0], Viewer.Modifiers.Shift); // Shift+click adds
        await Settle(view);
        Assert.Equal(2, view.Store.State.Picked.Count);

        Add(view, "op.fillet");
        await Settle(view);
        var s = view.Store.State;
        var fillet = s.Selected!.Value;
        Assert.Equal([new ElementRef(box.Id.Value, ElementKind.Edge, upright)], s.Picked);
        Assert.Equal([upright], Selected(part, Selects.Edges, Text(Selector(s, fillet).Steps)));
        Assert.True(Find<StackPanel>(view, "ChoosingSaid").IsVisible);
        Assert.Contains("1 face, as", Find<TextBlock>(view, "ChoosingSaidText").Text);
    }

    [AvaloniaFact]
    public async Task Choose_in_the_view_on_a_selector_with_a_rule_begins_with_what_it_selects()
    {
        var (window, view, _, part, fillet, top, added) = await Fillet();
        ClickEdge(view, part, top[0]);
        await Settle(view);
        await Press(window, view, Key.Enter, PhysicalKey.Enter);
        var graph = view.Store.State.Graph;
        var steps = view.Store.State.History.Undo.Count;

        // Asked again: the picks are what the rule selects now, and Enter with them unchanged changes nothing.
        var choose = Find<Button>(view, "Choose.edges");
        Assert.True(choose.IsEnabled);
        Pointing.Click(window, choose, "Choose in the view");
        await Settle(view);
        var s = view.Store.State;
        Assert.Equal(fillet, s.Choosing?.Node);
        Assert.Equal([top[0]], s.Picked.Select(p => p.Index));
        Assert.Equal("1 edge picked, kept as the rule:", Picked(view));
        await Press(window, view, Key.Enter, PhysicalKey.Enter);
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Equal(steps, view.Store.State.History.Undo.Count);

        // A forgotten edge added: the rule is found again for both, one step.
        Pointing.Click(window, Find<Button>(view, "Choose.edges"), "Choose in the view");
        await Settle(view);
        ClickEdge(view, part, top[1]);
        await Press(window, view, Key.Enter, PhysicalKey.Enter);
        Assert.Equal(top.Order(), EdgesOf(part, SelectorOf(view, fillet)));
        Assert.Equal(steps + 1, view.Store.State.History.Undo.Count);
        Assert.Equal(added + 2, view.Store.State.History.Undo.Count);
    }

    [AvaloniaTheory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Escape)]
    public async Task Choosing_the_same_node_again_after_leaving_begins_from_what_was_kept(Key key)
    {
        var (window, view, box, _, fillet, top, added, both) = await TwoPicked();

        // Choosing the same node again while it is being chosen for, as the inspector would ask (its button is off then):
        // nothing, the picks as they were.
        var picked = view.Store.State;
        view.Store.Dispatch(st => Choose.Start(st, view.Store.Registry, fillet, "edges"));
        Assert.Same(picked, view.Store.State);

        view.Graph.Focus(); // the graph's arrows: in the 3D view itself they turn it (D6)
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp);
        Assert.Null(view.Store.State.Choosing);
        Assert.Equal(box.Id, view.Store.State.Selected);

        // Then back to the fillet, and Choose in the view: the picks shown are what is kept.
        await Press(window, view, Key.Down, PhysicalKey.ArrowDown);
        Assert.Equal(fillet, view.Store.State.Selected);
        Pointing.Click(window, Find<Button>(view, "Choose.edges"), "Choose in the view");
        await Settle(view);
        var s = view.Store.State;
        Assert.Equal(fillet, s.Choosing?.Node);
        Assert.Equal(top.Order(), s.Picked.Select(p => p.Index).Order());
        Assert.Equal("2 edges picked, kept as the rule:", Picked(view));
        Assert.Equal(both, SelectorOf(view, fillet).Steps);

        // Enter keeps it, and Esc puts back what this choice found: the same rule. Either way nothing changes.
        var graph = s.Graph;
        await Press(window, view, key, key == Key.Enter ? PhysicalKey.Enter : PhysicalKey.Escape);
        Assert.Null(view.Store.State.Choosing);
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Equal(added + 1, view.Store.State.History.Undo.Count);
    }

    [AvaloniaFact]
    public async Task Escape_after_the_radius_was_typed_and_more_picks_followed_puts_the_selector_back_as_choosing_found_it()
    {
        var (window, view, _, part, fillet, top, added) = await Fillet();
        ClickEdge(view, part, top[0]);
        await Settle(view);
        view.Store.Dispatch(st => Commands.SetArgument(st, fillet, "radius", Mm(2)));
        await Settle(view);
        ClickEdge(view, part, top[1]);
        await Settle(view);
        var both = SelectorOf(view, fillet);
        Assert.Equal(top.Order(), EdgesOf(part, both));

        await Press(window, view, Key.Escape, PhysicalKey.Escape);
        var s = view.Store.State;
        Assert.Null(s.Choosing);
        Assert.Null(SelectorOf(view, fillet).Steps); // as choosing found it, whatever came between
        Assert.Equal(2, Number(s, fillet, "radius")); // what was typed stays
        // The first edge's rule, the radius and both edges' rule stay steps of the history; the cancel is one more.
        Assert.Equal(added + 4, s.History.Undo.Count);
        Assert.DoesNotContain("kept by number", Message(view));

        // Undo takes the cancel back, to both edges' rule; redo cancels again.
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Equal(both.Steps, SelectorOf(view, fillet).Steps);
        view.Store.Dispatch(Commands.Redo);
        await Settle(view);
        Assert.Null(SelectorOf(view, fillet).Steps);
        Assert.Equal(2, Number(view.Store.State, fillet, "radius"));
    }

    [AvaloniaFact]
    public async Task Picks_kept_by_number_are_loud_when_a_change_above_makes_their_numbers_mean_other_edges()
    {
        // A box, a first fillet rounding its four upright edges, and a second fillet of the first's result, whose rule
        // can't be found (the search fails).
        var (window, view, box, _) = await Box(search: (_, _, _) => throw new InvalidOperationException("no"));
        Add(view, "op.fillet");
        await Settle(view);
        var below = view.Store.State.Selected!.Value;
        view.Store.Dispatch(st => Commands.SetSteps(st, below, "edges", SelectorSteps.Parse(".ParallelTo(Axis.Z)")));
        await Settle(view);
        Assert.Null(view.Store.State.Choosing);
        Add(view, "op.fillet");
        await Settle(view);
        var fillet = view.Store.State.Selected!.Value;
        Assert.Equal(fillet, view.Store.State.Choosing?.Node);
        var rounded = ((PartValue)view.Store.State.ResultOf(below)!).Part;

        // Two of its top edges picked, kept by number.
        var picks = Selected(rounded, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()");
        Assert.Equal(2, picks.Length);
        foreach (var edge in picks)
        {
            view.Store.Dispatch(st => Choose.Click(st, new ElementRef(below.Value, ElementKind.Edge, edge), search: view.Store.Search));
        }

        await Settle(view);
        await Press(window, view, Key.Enter, PhysicalKey.Enter);
        Assert.Null(view.Store.State.Choosing);
        Assert.True(SelectorOf(view, fillet).Steps!.IsNumbered);
        Assert.NotNull(SelectorOf(view, fillet).Expect); // what they select remembered, as for any selector
        Assert.DoesNotContain(view.Store.State.ResultOf(fillet)!.Warnings, w => w.Code == Core.Operations.BuiltIn.SelectionChanged);

        // The first fillet changed to round only two upright edges: its result's edges are numbered otherwise, and the
        // second fillet says its selection changed, as any selector does, besides warning it is by number.
        view.Store.Dispatch(st => Commands.SetSteps(st, below, "edges", SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(Axis.X).Last()")));
        await Settle(view);
        var warnings = view.Store.State.ResultOf(fillet)!.Warnings;
        Assert.Contains(warnings, w => w.Code == Core.Operations.BuiltIn.PickedByNumber);
        Assert.Contains(warnings, w => w.Code == Core.Operations.BuiltIn.SelectionChanged);
    }

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    [Fact]
    public async Task Choosing_doesnt_start_where_nothing_can_be_picked_and_says_why()
    {
        // A fillet in a function's body whose edges are of the function's input: a shape no node's result, so every
        // click would be refused. Choosing doesn't start; the inspector says why, and offers its rules as before.
        var round = N("op.fillet", ("edges", new Selector(Selects.Edges, new Input("shape"), null, null)), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("shape", ValueKind.Part)], [round]);
        var box = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
        var call = N("fn.ease", ("shape", new NodeReference(box.Id))).WithName("called");
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(box, call) with { Functions = [function] }, "ease.swarf") with { Editing = function.Id });
        await store.Settle();

        Assert.Contains("no one node's result", Choose.CannotStart(store.State, round.Id, "edges"));
        Assert.Same(store.State, Choose.Start(store.State, Core.Operations.Registry.Default, round.Id));
        Assert.Same(store.State, Choose.Start(store.State, Core.Operations.Registry.Default, round.Id, "edges"));
    }

    [Fact]
    public async Task In_a_functions_body_previewed_with_a_call_the_rule_is_remembered_for_that_call()
    {
        // C14 (3 December 2026): each call remembers its own. Ease's preview shows its call, 80 mm high; the picks are made on
        // the call's shape, and what the rule selects is remembered for that call, never for the defaults it isn't showing.
        var body = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", new Input("height"))).WithName("body");
        var round = N("op.fillet", ("edges", new Selector(Selects.Edges, new NodeReference(body.Id), null, null)), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("height", ValueKind.Number, Dimension.Length, Default: Mm(10))], [body, round]);
        var call = N("fn.ease", ("height", Mm(80))).WithName("called");
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(call) with { Functions = [function] }, "ease.swarf") with { Editing = function.Id, PreviewWith = call.Id });
        await store.Settle();
        var registry = Core.Operations.Registry.Default;
        store.Dispatch(s => Choose.Start(s, registry, round.Id));
        Assert.NotNull(store.State.Choosing);
        Assert.Contains("as called calls it", Choose.RememberedFrom(store.State, store.State.Choosing!));

        var shown = ((PartValue)store.State.ResultOf(body.Id)!).Part; // 80 mm high
        var uprights = Selected(shown, Selects.Edges, ".ParallelTo(Axis.Z)");
        foreach (var edge in uprights)
        {
            store.Dispatch(s => Choose.Click(s, new ElementRef(body.Id.Value, ElementKind.Edge, edge)));
        }

        var rules = SelectorSearch.Suggest(shown, Selects.Edges, uprights);
        Assert.Equal(rules[0], store.State.Choosing!.Rule); // found with the last pick
        await store.Settle();
        var selector = Sel.In(store.State.Graph.Functions[0].Body[1]);
        Assert.Null(selector.Expect); // inside a function, never expect
        var entry = Assert.Single(selector.Cases.Entries);
        Assert.Equal(call.Id.Value, entry.Key);
        Assert.Equal(Sel.Remembered(40, 30, 80, Text(rules[0])), entry.Value.Expect);
        Assert.False(entry.Value.AsMade); // picked, looked at: no note
    }

    // ----- The sixth review's faults

    [AvaloniaFact]
    public async Task Changing_the_functions_preview_while_choosing_in_its_body_ends_choosing_keeping_the_rule()
    {
        // Ease(shape): moved = Move(shape), eased = Fillet(edges of moved); called with a box (a) and a cylinder (b).
        var moved = N("op.move", ("shape", new Input("shape"))).WithName("moved");
        var eased = N("op.fillet", ("edges", new Selector(Selects.Edges, new NodeReference(moved.Id), null, null)), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("shape", ValueKind.Part)], [moved, eased]);
        var plate = N("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10))).WithName("plate");
        var rod = N("part.cylinder").WithName("rod");
        var a = N("fn.ease", ("shape", new NodeReference(plate.Id))).WithName("a");
        var b = N("fn.ease", ("shape", new NodeReference(rod.Id))).WithName("b");
        var (_, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, rod, a, b) with { Functions = [function] }, "ease.swarf") with { Editing = function.Id, PreviewWith = a.Id });
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);

        // Choosing for eased, previewed with a: the two long top edges of the box picked, their rule in.
        view.Store.Dispatch(st => Choose.Start(st, view.Store.Registry, eased.Id));
        await Settle(view);
        var part = ((PartValue)view.Store.State.ResultOf(moved.Id)!).Part;
        foreach (var edge in Selected(part, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()"))
        {
            view.Store.Dispatch(st => Choose.Click(st, new ElementRef(moved.Id.Value, ElementKind.Edge, edge), search: view.Store.Search));
        }

        await Settle(view);
        Assert.Equal("2 edges picked, kept as the rule:", Picked(view));
        var rule = Sel.In(view.Store.State.Graph.Functions[0].Body[1]).Steps;
        Assert.False(rule!.IsNumbered);

        // The header's preview switched to b, the cylinder: the shape picked on is no longer shown, so choosing ends, the
        // rule kept, as an edit elsewhere ends it.
        Find<ComboBox>(view, "PreviewWith").SelectedIndex = 2; // its inputs' defaults, a, b
        await Settle(view);
        var s = view.Store.State;
        Assert.Equal(b.Id, s.PreviewWith);
        Assert.Null(s.Choosing);
        Assert.Empty(s.Picked);
        Assert.False(view.Model.Choosing.IsVisible);
        Assert.Equal(rule, Sel.In(s.Graph.Functions[0].Body[1]).Steps);

        // A click meant for the choice now changes nothing: no edge of the cylinder is written in by number.
        var graph = s.Graph;
        view.Store.Dispatch(st => Choose.Click(st, new ElementRef(moved.Id.Value, ElementKind.Edge, 2), search: view.Store.Search));
        Assert.Same(graph, view.Store.State.Graph);
    }

    /// <summary>What else could change what a choice picks on without being an edit of its node.</summary>
    public enum Outside
    {
        LengthUnit,
        ExportSettings,
        TableRow,
        MakersRows,
    }

    [AvaloniaTheory]
    [InlineData(Outside.LengthUnit)]
    [InlineData(Outside.ExportSettings)]
    [InlineData(Outside.TableRow)]
    [InlineData(Outside.MakersRows)]
    public async Task The_documents_settings_and_tables_end_choosing_as_an_edit_elsewhere_does_and_the_makers_rows_change_nothing_picked_on(Outside what)
    {
        // The settings and the tables are the graph's, so a change to them is an edit elsewhere; the maker's own rows are
        // the app's, offered to new holes, and never worked into this document's shapes (nothing is worked out again).
        var (_, view, _, _, fillet, _, added, both) = await TwoPicked();
        var before = view.Store.State;
        var on = Choose.Part(before, before.Choosing!);
        view.Store.Dispatch(what switch
        {
            Outside.LengthUnit => st => Commands.SetLengthUnit(st, NumberUnit.Inch),
            Outside.ExportSettings => st => Commands.SetExport(st, st.Graph.Settings.Export with { Tolerance = Mm(0.5) }),
            Outside.TableRow => st => Commands.AddRow(st, TableKind.Screws, "M4"),
            _ => st => st with { Library = st.Library.WithMakers([]) },
        });
        var s = view.Store.State;
        Assert.Equal(both, SelectorOf(view, fillet).Steps);
        if (what == Outside.MakersRows)
        {
            Assert.Same(before.Graph, s.Graph);
            Assert.False(s.Evaluating);
            Assert.NotNull(s.Choosing);
            Assert.Same(on, Choose.Part(s, s.Choosing!));
            return;
        }

        Assert.Null(s.Choosing);
        Assert.Empty(s.Picked);
        Assert.Equal(added + 2, s.History.Undo.Count);
        await Settle(view);
        Assert.False(view.Model.Choosing.IsVisible);
    }

    [AvaloniaFact]
    public async Task A_click_or_a_box_on_the_wrong_kind_says_what_to_click()
    {
        var (_, view, _, part, fillet, _, added) = await Fillet();

        // The middle of the top face, clicked as a newcomer trying to round that face would: nothing is picked, and the bar
        // says why, in the words a click on a face always had.
        var top = Selected(part, Selects.Faces, ".GroupBy(Axis.Z).Last()")[0];
        ClickFace(view, part, top);
        await Settle(view);
        var s = view.Store.State;
        Assert.Empty(s.Picked);
        Assert.Equal(added, s.History.Undo.Count);
        Assert.Null(Selector(s, fillet).Steps);
        Assert.True(Find<StackPanel>(view, "ChoosingSaid").IsVisible);
        Assert.Contains("takes edges: click an edge, not a face", Find<TextBlock>(view, "ChoosingSaidText").Text);

        // A Shift+drag box round the face's middle, catching no edge: said too.
        view.Store.Dispatch(st => st.Choosing is { } c ? st with { Choosing = c with { Said = null } } : st);
        var session = view.Model.Session;
        var centre = part.Faces()[top].Center();
        var at = session.Camera.Project(new Vector3((float)centre.X, (float)centre.Y, (float)centre.Z), session.Width, session.Height)!.Value;
        session.PointerDown(at.X + 8, at.Y + 8, Viewer.PointerButton.Left, Viewer.Modifiers.Shift);
        session.PointerMove(at.X - 8, at.Y - 8, Viewer.Modifiers.Shift);
        session.PointerUp(at.X - 8, at.Y - 8, Viewer.PointerButton.Left, Viewer.Modifiers.Shift);
        await Settle(view);
        s = view.Store.State;
        Assert.Empty(s.Picked);
        Assert.Contains("takes edges: the box caught", s.Choosing!.Said);
        Assert.Contains("no edges", s.Choosing.Said);
        Assert.True(Find<StackPanel>(view, "ChoosingSaid").IsVisible);
    }

    [AvaloniaFact]
    public async Task Straight_after_adding_the_shape_the_view_showed_is_shown_to_pick_on_and_a_click_finds_its_rule_there()
    {
        var (_, view, box, part) = await Box();
        var top = Selected(part, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()");
        Add(view, "op.fillet");

        // Before the evaluation reports: the box, as the view showed it before the add, is what is shown to pick on.
        var s = view.Store.State;
        Assert.True(s.Evaluating);
        var fillet = s.Choosing!.Node;
        Assert.Equal(box.Id, State.Shown.For(s)?.Node);
        Assert.NotEmpty(view.Model.Session.Scene.Items);

        // A click at once picks, and its rule is found on that shape, as part of the click.
        ClickEdge(view, part, top[0]);
        s = view.Store.State;
        Assert.Single(s.Picked);
        Assert.Null(s.Choosing!.Fault);
        Assert.False(Selector(s, fillet).Steps!.IsNumbered);
        Assert.Equal([top[0]], EdgesOf(part, Selector(s, fillet)));
        await Settle(view);
        Assert.Equal("1 edge picked, kept as the rule:", Picked(view));
    }

    [AvaloniaFact]
    public async Task Where_there_is_nothing_yet_to_pick_on_the_bar_says_the_shape_is_still_being_worked_out()
    {
        var (window, view, box, _, fillet, _, _) = await Fillet();
        await Press(window, view, Key.Escape, PhysicalKey.Escape);

        // The box changed, and choosing asked for at once, before the evaluation has given the fillet's edges their shape:
        // there is nothing to show yet, and the bar says so, so a click meanwhile isn't silent.
        view.Store.Dispatch(st => Commands.SetArgument(st, box.Id, "height", Mm(12)));
        view.Store.Dispatch(st => Commands.Select(st, fillet));
        view.Store.Dispatch(st => Choose.Start(st, view.Store.Registry, fillet, "edges"));
        var s = view.Store.State;
        Assert.NotNull(s.Choosing);
        Assert.Null(Choose.Part(s, s.Choosing!));
        Assert.True(Find<TextBlock>(view, "ChoosingWaiting").IsVisible);
        Assert.Contains("still being worked out", Find<TextBlock>(view, "ChoosingWaiting").Text);

        await Settle(view);
        Assert.NotNull(Choose.Part(view.Store.State, view.Store.State.Choosing!));
        Assert.False(Find<TextBlock>(view, "ChoosingWaiting").IsVisible);
    }

    [AvaloniaFact]
    public async Task Where_no_rule_selects_exactly_the_picks_they_are_kept_by_number_with_the_warning_and_no_fault()
    {
        var (_, view, _, part, fillet, top, added) = await Fillet(search: (_, _, _) => []);
        ClickEdge(view, part, top[0]);
        await Settle(view);
        var s = view.Store.State;
        Assert.True(Selector(s, fillet).Steps!.IsNumbered);
        Assert.Null(s.Choosing!.Fault);
        Assert.Null(s.Told?.Kept); // not a fault, so nothing to report
        Assert.Equal("1 edge picked, kept by number:", Picked(view));
        Assert.True(Find<StackPanel>(view, "ChoosingNumbered").IsVisible);
        Assert.False(Find<StackPanel>(view, "ChoosingFault").IsVisible);
        Assert.Equal(added + 1, s.History.Undo.Count);
    }

    [AvaloniaFact]
    public async Task The_store_takes_as_an_edit_a_choices_own_later_change_and_not_a_fill_while_choosing()
    {
        var (_, view, box, part, _, top, _) = await Fillet();
        ClickEdge(view, part, top[0]);
        await Settle(view);
        var before = view.Store.State;
        Assert.True(before.Choosing!.Changed);

        // The choice's own later change, replacing its one step: an edit.
        var picked = Choose.Click(before, new ElementRef(box.Id.Value, ElementKind.Edge, top[1]), part, view.Store.Search);
        Assert.Same(before.History.Undo, picked.History.Undo);
        Assert.True(AppStore.IsEdit(before, picked));

        // What a fill does (Selectors.Filled): another graph, the history and the choice as they were. Not an edit.
        var filled = before with { Graph = before.Graph.Replace(before.Graph[box.Id].WithName("filled")) };
        Assert.False(AppStore.IsEdit(before, filled));
    }

    [AvaloniaFact]
    public async Task A_failed_search_keeps_the_adds_news_and_a_good_pick_after_it_takes_away_only_the_kept_by_number_sentence()
    {
        var fail = true;
        var (_, view, box, part) = await Box(search: (p, of, picks) => fail ? throw new InvalidCastException("no") : SelectorSearch.Suggest(p, of, picks));
        Add(view, "op.move");
        await Settle(view);
        view.Store.Dispatch(st => Commands.Select(st, box.Id));
        Add(view, "op.fillet"); // between the box and the move: the move now uses it, which is said
        await Settle(view);
        var news = view.Store.State.Told;
        Assert.True(news is { Changes.Count: > 0 });
        var said = Message(view);
        Assert.NotEqual("", said);
        var fillet = view.Store.State.Choosing!.Node;
        var top = Selected(part, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()");

        // The search fails: the step says so, and still says what the add said.
        ClickEdge(view, part, top[0]);
        await Settle(view);
        var s = view.Store.State;
        Assert.NotNull(s.Told?.Kept);
        Assert.Equal(news.Changes.Count, s.Told!.Changes.Count);
        Assert.Contains(said, Message(view));
        Assert.Contains("kept by number", Message(view));

        // A good pick replaces the same step: the rule found, the kept-by-number sentence gone, the add's news kept.
        fail = false;
        ClickEdge(view, part, top[1]);
        await Settle(view);
        s = view.Store.State;
        Assert.False(Selector(s, fillet).Steps!.IsNumbered);
        Assert.Null(s.Told?.Kept);
        Assert.Equal(news.Changes.Count, s.Told?.Changes.Count);
        Assert.Equal(said, Message(view));
    }

    // ----- The check of the sixth round: a carried shape, and a dismissed message

    /// <summary>Ease(shape): moved = Move(shape), eased = Fillet(edges of moved); called with a 30 × 20 × 10 box (a) and a
    /// cylinder (b); edited, previewed with a, worked out.</summary>
    private static async Task<(Window Window, MainView View, Node Moved, Node Eased, NodeId A, NodeId B)> Eased()
    {
        var moved = N("op.move", ("shape", new Input("shape"))).WithName("moved");
        var eased = N("op.fillet", ("edges", new Selector(Selects.Edges, new NodeReference(moved.Id), null, null)), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("shape", ValueKind.Part)], [moved, eased]);
        var plate = N("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10))).WithName("plate");
        var rod = N("part.cylinder").WithName("rod");
        var a = N("fn.ease", ("shape", new NodeReference(plate.Id))).WithName("a");
        var b = N("fn.ease", ("shape", new NodeReference(rod.Id))).WithName("b");
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, rod, a, b) with { Functions = [function] }, "ease.swarf") with { Editing = function.Id, PreviewWith = a.Id });
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        return (window, view, moved, eased, a.Id, b.Id);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Choosing_begun_while_another_preview_is_worked_out_carries_no_shape_and_waits_for_it(bool adding)
    {
        var (_, view, moved, eased, _, b) = await Eased();
        var box = ((PartValue)view.Store.State.ResultOf(moved.Id)!).Part;
        var top = Selected(box, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()");

        // The preview switched to b, the cylinder, and choosing begun before that is worked out: by Choose in the view on
        // eased, or by a Chamfer added after moved from the palette.
        view.Store.Dispatch(st => Commands.PreviewWith(st, b));
        if (adding)
        {
            view.Store.Dispatch(st => Commands.Select(st, moved.Id));
            Add(view, "op.chamfer");
        }
        else
        {
            view.Store.Dispatch(st => Choose.Start(st, view.Store.Registry, eased.Id));
        }

        // The box the old preview showed is never carried: nothing to pick on yet, and the bar says so.
        var s = view.Store.State;
        var chooser = s.Choosing!.Node;
        Assert.Null(Choose.Part(s, s.Choosing));
        Assert.Null(s.Choosing.On);
        // The bar's words, read before anything is laid out (that would let the evaluation's answer in).
        var waiting = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(view.Model.Choosing).OfType<TextBlock>().Single(t => t.Name == "ChoosingWaiting");
        Assert.True(waiting.IsVisible);
        Assert.Contains("still being worked out", waiting.Text);

        // The view doesn't show the box to pick on either; two of its top edges clicked meanwhile, as the view gives a
        // click on what it doesn't show as the choice's (with no shape): neither taken, each saying why, the graph as it was.
        Assert.NotEqual(moved.Id, State.Shown.For(s)?.Node);
        var graph = s.Graph;
        foreach (var edge in top)
        {
            view.Store.Dispatch(st => Choose.Click(st, new ElementRef(moved.Id.Value, ElementKind.Edge, edge), null, view.Store.Search));
        }

        Assert.Same(graph, view.Store.State.Graph);
        Assert.Empty(view.Store.State.Picked);
        Assert.True(waiting.IsVisible); // the bar's waiting line says why

        // Worked out: the cylinder is the shape to pick on, and nothing said of the wait is left behind.

        await Settle(view);
        s = view.Store.State;
        Assert.Null(s.Choosing!.Said);
        Assert.False(Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(view.Model.Choosing).OfType<StackPanel>().Single(p => p.Name == "ChoosingSaid").IsVisible);
        Assert.Equal(chooser, s.Choosing?.Node);
        var cylinder = Assert.IsAssignableFrom<Part>(Choose.Part(s, s.Choosing!));
        Assert.Equal(3, cylinder.Edges().Count);
        Assert.False(waiting.IsVisible);
        view.Store.Dispatch(st => Choose.Click(st, new ElementRef(moved.Id.Value, ElementKind.Edge, 2), cylinder, view.Store.Search));
        var steps = Sel.In(view.Store.State.Graph.Find(chooser)!.Node).Steps!;
        Assert.Equal([2], SelectorSearch.Selected(cylinder, Selects.Edges, steps));
    }

    [AvaloniaFact]
    public async Task An_assistants_edit_above_while_choosing_with_picks_ends_choosing_keeping_the_rule()
    {
        var (_, view, box, _, fillet, _, added, both) = await TwoPicked();
        Assistant(view, st => Commands.SetArgument(st, box.Id, "height", Mm(12)));
        Assert.Null(view.Store.State.Choosing);
        await Settle(view);
        var s = view.Store.State;
        Assert.Null(s.Choosing);
        Assert.Empty(s.Picked);
        Assert.Equal(both, SelectorOf(view, fillet).Steps);
        Assert.Equal(added + 2, s.History.Undo.Count);
    }

    [AvaloniaFact]
    public async Task Where_the_evaluation_answers_another_shape_than_the_picks_were_made_on_choosing_ends_and_says_so()
    {
        var (_, view, _, _, fillet, _, _, both) = await TwoPicked();

        // The picks made on another shape than the one the evaluation will answer (the fillet's own result, numbered
        // otherwise), then the radius typed, which leaves choosing on while the graph is worked out again.
        var other = ((PartValue)view.Store.State.ResultOf(fillet)!).Part;
        view.Store.Dispatch(st => st with { Choosing = st.Choosing! with { On = other } });
        view.Store.Dispatch(st => Commands.SetArgument(st, fillet, "radius", Mm(2)));
        Assert.NotNull(view.Store.State.Choosing);
        await Settle(view);

        // The answer is the box, not the shape the picks were made on: choosing ends, the rule kept, and that is said.
        var s = view.Store.State;
        Assert.Null(s.Choosing);
        Assert.Empty(s.Picked);
        Assert.Equal(both, SelectorOf(view, fillet).Steps);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "BannerText" && t.IsEffectivelyVisible &&
                                                                            t.Text!.Contains("changed while you were picking", StringComparison.Ordinal));
    }

    /// <summary>A box, a Move of it, and a Fillet added between them (which says that the move now uses it), whose search
    /// fails until <paramref name="fail"/> says otherwise.</summary>
    private static async Task<(Window Window, MainView View, Node Box, Part Part, NodeId Fillet, int[] Top, string Said)> Between(Func<bool> fail)
    {
        var (window, view, box, part) = await Box(search: (p, of, picks) => fail() ? throw new InvalidCastException("no") : SelectorSearch.Suggest(p, of, picks));
        Add(view, "op.move");
        await Settle(view);
        view.Store.Dispatch(st => Commands.Select(st, box.Id));
        Add(view, "op.fillet");
        await Settle(view);
        var said = Message(view);
        Assert.NotEqual("", said);
        return (window, view, box, part, view.Store.State.Choosing!.Node, Selected(part, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()"), said);
    }

    private static async Task Dismiss(Window window, MainView view)
    {
        Pointing.Click(window, Find<Button>(view, "ToldDismiss"), "the message's Dismiss");
        await Settle(view);
        Assert.Equal("", Message(view));
    }

    [AvaloniaFact]
    public async Task A_dismissed_message_stays_dismissed_when_a_good_pick_takes_away_only_the_kept_by_number_sentence()
    {
        var fail = true;
        var (window, view, _, part, _, top, _) = await Between(() => fail);
        await Dismiss(window, view);

        // A failed pick is news: said, with the add's sentence beside it.
        ClickEdge(view, part, top[0]);
        await Settle(view);
        Assert.Contains("kept by number", Message(view));
        await Dismiss(window, view);

        // A good pick takes the kept-by-number sentence away: what is left was dismissed already, and stays so.
        fail = false;
        ClickEdge(view, part, top[1]);
        await Settle(view);
        Assert.Null(view.Store.State.Told?.Kept);
        Assert.Equal("", Message(view));
    }

    [AvaloniaFact]
    public async Task An_edit_that_says_nothing_after_a_dismissed_failed_pick_brings_no_older_message_back()
    {
        var (window, view, box, part, _, top, _) = await Between(() => true);
        ClickEdge(view, part, top[0]);
        await Settle(view);
        Assert.Contains("kept by number", Message(view));
        await Dismiss(window, view);
        await Press(window, view, Key.Enter, PhysicalKey.Enter);

        // The box's height: an edit with nothing of its own to say. The add's message isn't its news.
        view.Store.Dispatch(st => Commands.SetArgument(st, box.Id, "height", Mm(12)));
        await Settle(view);
        Assert.Equal("", Message(view));
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Control>(), c => c.Name == "ToldPutBack" && c.IsEffectivelyVisible);
    }

    [Fact]
    public async Task Where_the_evaluator_itself_fails_while_another_preview_is_worked_out_no_old_shape_counts_as_current()
    {
        // A step in Ease's body that passes its shape on, and, once told to, makes the evaluator itself fail (a cancellation
        // no run asked for is the one way an operation can).
        var failing = false;
        var registry = new Core.Operations.Registry(Core.Operations.BuiltIn.All.Append(new Core.Operations.Operation
        {
            Id = "test.pass", DisplayName = "Pass", Category = "Test", NameStem = "passed",
            Parameters = [new Core.Operations.Parameter("shape", "Shape", ValueKind.Part)],
            Output = ValueKind.Part,
            Chain = Core.Operations.Chain.None,
            Export = e => e["shape"],
            Evaluate = i => failing ? throw new OperationCanceledException("The test's step failed, as it was asked to.") : i["shape"],
        }));
        var passed = N("test.pass", ("shape", new Input("shape"))).WithName("passed");
        var moved = N("op.move", ("shape", new NodeReference(passed.Id))).WithName("moved");
        var eased = N("op.fillet", ("edges", new Selector(Selects.Edges, new NodeReference(moved.Id), null, null)), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("shape", ValueKind.Part)], [passed, moved, eased]);
        var plate = N("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10))).WithName("plate");
        var rod = N("part.cylinder").WithName("rod");
        var a = N("fn.ease", ("shape", new NodeReference(plate.Id))).WithName("a");
        var b = N("fn.ease", ("shape", new NodeReference(rod.Id))).WithName("b");
        var evaluator = new Core.Evaluation.Evaluator(registry);
        var store = new PumpedStore(registry, evaluator: evaluator);
        store.Dispatch(_ => Commands.Opened(Graph.Of(plate, rod, a, b) with { Functions = [function] }, "ease.swarf") with { Editing = function.Id, PreviewWith = a.Id });
        await store.Settle();
        Assert.IsAssignableFrom<Part>(State.Shown.ShapeOf(store.State.ResultOf(moved.Id)));

        // The preview switched to b, and the evaluator fails working it out: finished, nothing stale, and nothing of a's.
        failing = true;
        evaluator.ClearCache(); // so the step runs again, and fails
        store.Dispatch(st => Commands.PreviewWith(st, b.Id));
        await store.Settle();
        Assert.False(store.State.Evaluating);
        Assert.False(store.State.Stale);
        Assert.IsType<ErrorValue>(store.State.ResultOf(moved.Id));

        // Choosing begun now carries no shape of the old preview's, and says there is none to pick on.
        store.Dispatch(st => Choose.Start(st, registry, eased.Id));
        var s = store.State;
        Assert.NotNull(s.Choosing);
        Assert.Null(Choose.Part(s, s.Choosing!));
        Assert.Contains("There is no shape to pick on", Choose.NoShape(s, s.Choosing!));
    }
}
