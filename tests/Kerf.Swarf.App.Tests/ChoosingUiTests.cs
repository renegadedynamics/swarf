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
/// events at a real size, adds one or takes it away; the rule the picks make is shown, with the others they could be,
/// and written into the node at once; Enter keeps it, Esc leaves nothing chosen, and the whole choice is one undo step.
/// Measuring and sketch mode keep their own clicks.
/// </summary>
public sealed class ChoosingUiTests
{
    private static (Window Window, MainView View) Open(bool strict = true)
    {
        // Strict, as every test's store is, unless a test is of what the app does when the store won't take a change.
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)) { Strict = strict }, new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    /// <summary>
    /// The app settled: the store idle, the view shown, and every search for a rule done; or, with a gate, every search
    /// the test hasn't let go of still held and every one it has delivered. Never waits for a held search to clear
    /// (which would hide what happens between a click and its rule).
    /// </summary>
    private static async Task Settle(MainView view, Func<bool>? until = null, Gate? gate = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        var finder = view.Model.Choosing.Finder;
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
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted ||
               (gate is null ? Choose.Pending(view.Store.State) || !finder.Idle.IsCompleted : finder.Running != gate.Held) ||
               (until is not null && !until()));
    }

    /// <summary>
    /// The search for a rule held behind a gate the test controls: each search waits until the test lets it go, and is
    /// then answered as the real search answers it. So a rule can be made to arrive late, out of order, or not at all.
    /// </summary>
    private sealed class Gate
    {
        private readonly List<(ModelShape Part, Selects Of, int[] Picks, TaskCompletionSource<IReadOnlyList<SelectorSteps>> Done)> _searches = [];

        public Gate(MainView view) => view.Model.Choosing.Finder.Suggest = (part, of, picks) =>
        {
            var done = new TaskCompletionSource<IReadOnlyList<SelectorSteps>>(TaskCreationOptions.RunContinuationsAsynchronously);
            _searches.Add((part, of, picks, done));
            return done.Task;
        };

        /// <summary>How many searches have been asked for.</summary>
        public int Count => _searches.Count;

        /// <summary>How many are still held.</summary>
        public int Held => _searches.Count(x => !x.Done.Task.IsCompleted);

        /// <summary>The picks, by number, a search is for.</summary>
        public int[] Picks(int i) => _searches[i].Picks;

        /// <summary>The shape a search was asked on.</summary>
        public ModelShape Part(int i) => _searches[i].Part;

        /// <summary>Lets a search go, answered as the real one answers.</summary>
        public void Release(int i)
        {
            var (part, of, picks, done) = _searches[i];
            done.SetResult(SelectorSearch.Suggest(part, of, picks));
        }

        /// <summary>Makes a search fail, as nothing expects.</summary>
        public void Fail(int i, Exception e) => _searches[i].Done.SetException(e);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    /// <summary>An operation added from the palette, as choosing it there does.</summary>
    private static void Add(MainView view, string operation) => view.PaletteCommands().Single(i => i.Id == operation).Run();

    private static async Task Press(Window window, MainView view, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None, Gate? gate = null)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        await Settle(view, gate: gate);
    }

    /// <summary>A 30 × 20 × 10 mm box, added from the palette, shown in a view of a real size, looked at whole.</summary>
    private static async Task<(Window Window, MainView View, Node Box, Part Part)> Box(bool strict = true)
    {
        var (window, view) = Open(strict);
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

        // M leaves choosing, keeping the rule, and pins nothing: the picks were the selector's, not a measurement.
        await Press(window, view, Key.M, PhysicalKey.M);
        Assert.Null(view.Store.State.Choosing);
        Assert.NotNull(Selector(view.Store.State, fillet).Steps);
        Assert.Empty(view.Model.Measures.Pinned);

        // Out of choosing, a click picks, with any filter, and what's picked is measured.
        Assert.Equal(ElementKinds.All, view.Model.Session.Filter);
        var filleted = ((PartValue)view.Store.State.ResultOf(fillet)!).Part;
        ClickFace(view, filleted, Selected(filleted, Selects.Faces, ".GroupBy(Axis.Z).Last()")[0]);
        await Settle(view, () => view.Model.Measures.Current is { Problem: null } m && !m.Headline.Contains('…'));
        Assert.Single(view.Store.State.Picked);
        await Press(window, view, Key.M, PhysicalKey.M);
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

    // ----- The review of V1: what happens between a click and its rule, held behind a gate the test controls

    /// <summary>A box, a gate on the search, and a fillet added after it, choosing; with the fillet, the long top edges
    /// (two that the view shows) and the undo count once the fillet is added.</summary>
    private static async Task<(Window Window, MainView View, Node Box, Part Part, Gate Gate, NodeId Fillet, int[] Top, int Added)> Gated(bool strict = true)
    {
        var (window, view, box, part) = await Box(strict);
        var gate = new Gate(view);
        Add(view, "op.fillet");
        await Settle(view, gate: gate);
        var top = Selected(part, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()");
        Assert.Equal(2, top.Length);
        return (window, view, box, part, gate, view.Store.State.Selected!.Value, top, view.Store.State.History.Undo.Count);
    }

    private static string Picked(MainView view) => Find<TextBlock>(view, "ChoosingPicked").Text ?? "";

    [AvaloniaFact]
    public async Task A_rule_that_arrives_late_is_written_only_when_it_arrives_and_until_then_the_bar_says_it_is_being_found()
    {
        var (_, view, _, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        Assert.Equal(1, gate.Count);
        Assert.Equal([top[0]], gate.Picks(0));
        Assert.True(Choose.Pending(view.Store.State));
        Assert.Equal("1 edge picked. Finding the rule they make…", Picked(view));
        Assert.Null(Selector(view.Store.State, fillet).Steps); // nothing kept that the maker hasn't seen
        Assert.False(Find<StackPanel>(view, "ChoosingRules").IsVisible);
        Assert.True(Find<Button>(view, "ChoosingDone").IsEnabled); // Done waits for it, as Enter does

        gate.Release(0);
        await Settle(view, gate: gate);
        var s = view.Store.State;
        Assert.False(Choose.Pending(s));
        Assert.Equal("1 edge picked, kept as the rule:", Picked(view));
        Assert.Equal([top[0]], Selected(part, Selects.Edges, Text(Selector(s, fillet).Steps)));
        Assert.Equal(added + 1, s.History.Undo.Count);
    }

    [AvaloniaFact]
    public async Task Two_rules_that_arrive_out_of_order_keep_the_one_for_the_picks_as_they_are()
    {
        var (_, view, _, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        ClickEdge(view, part, top[1]);
        await Settle(view, gate: gate);
        Assert.Equal(2, gate.Count);
        Assert.Equal(top.Order(), gate.Picks(1));

        // The second answered first: written, and shown.
        gate.Release(1);
        await Settle(view, gate: gate);
        var rule = Selector(view.Store.State, fillet).Steps;
        Assert.Equal(top.Order(), Selected(part, Selects.Edges, Text(rule)).Order());
        Assert.Equal("2 edges picked, kept as the rule:", Picked(view));

        // The first, late, is for picks no longer there: dropped, and nothing changes.
        var graph = view.Store.State.Graph;
        gate.Release(0);
        await Settle(view, gate: gate);
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Equal(rule, Selector(view.Store.State, fillet).Steps);
        Assert.Equal(added + 1, view.Store.State.History.Undo.Count);
    }

    /// <summary>How a maker leaves choosing while the rule for their second pick is still being found.</summary>
    public enum Leaving
    {
        SelectingAnotherNode,
        Measuring,
        EditingElsewhere,
    }

    [AvaloniaTheory]
    [InlineData(Leaving.SelectingAnotherNode)]
    [InlineData(Leaving.Measuring)]
    [InlineData(Leaving.EditingElsewhere)]
    public async Task Leaving_while_a_rule_is_being_found_keeps_every_pick_and_writes_their_rule_into_the_choices_own_step(Leaving how)
    {
        var (window, view, box, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        var first = Selector(view.Store.State, fillet).Steps;

        // The second edge clicked, and at once, while its rule is still being found, the maker goes on.
        ClickEdge(view, part, top[1]);
        await Settle(view, gate: gate);
        Assert.Equal("2 edges picked. Finding the rule they make…", Picked(view));
        switch (how)
        {
            case Leaving.SelectingAnotherNode:
                await Press(window, view, Key.Up, PhysicalKey.ArrowUp, gate: gate);
                Assert.Equal(box.Id, view.Store.State.Selected);
                break;
            case Leaving.Measuring:
                await Press(window, view, Key.M, PhysicalKey.M, gate: gate);
                break;
            case Leaving.EditingElsewhere:
                view.Store.Dispatch(st => Commands.SetArgument(st, box.Id, "height", new Literal(new NumberValue(12, Dimension.Length))));
                await Settle(view, gate: gate);
                break;
        }

        // Out of choosing at once, never made to wait; the rule for the first pick alone is all the node holds yet.
        Assert.Null(view.Store.State.Choosing);
        Assert.False(view.Model.Choosing.IsVisible);
        Assert.Equal(first, Selector(view.Store.State, fillet).Steps);
        Assert.Single(view.Store.State.Settling);

        // The rule arrives: written into the fillet, wherever the maker now is, for both picks.
        gate.Release(1);
        await Settle(view, gate: gate);
        var s = view.Store.State;
        Assert.Empty(s.Settling);
        var both = Selector(s, fillet).Steps;
        Assert.Equal(top.Order(), Selected(part, Selects.Edges, Text(both)).Order());
        Assert.Empty(s.Told?.Unkept ?? []);

        // And as part of the choice's own step: one undo after the edit elsewhere (if there was one) takes the whole
        // choice back, to the fillet as it was added.
        var steps = how == Leaving.EditingElsewhere ? 2 : 1;
        Assert.Equal(added + steps, s.History.Undo.Count);
        if (how == Leaving.EditingElsewhere)
        {
            view.Store.Dispatch(Commands.Undo);
            await Settle(view, gate: gate);
            Assert.Equal(both, Selector(view.Store.State, fillet).Steps); // the box's edit undone, the choice kept
        }

        view.Store.Dispatch(Commands.Undo);
        await Settle(view, gate: gate);
        Assert.Null(Selector(view.Store.State, fillet).Steps);
        view.Store.Dispatch(Commands.Redo);
        await Settle(view, gate: gate);
        Assert.Equal(both, Selector(view.Store.State, fillet).Steps);
    }

    [AvaloniaFact]
    public async Task Leaving_before_the_first_rule_arrives_makes_the_choices_step_when_it_does()
    {
        var (window, view, _, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp, gate: gate);
        Assert.Null(Selector(view.Store.State, fillet).Steps);
        Assert.Equal(added, view.Store.State.History.Undo.Count);

        gate.Release(0);
        await Settle(view, gate: gate);
        Assert.Equal([top[0]], Selected(part, Selects.Edges, Text(Selector(view.Store.State, fillet).Steps)));
        Assert.Equal(added + 1, view.Store.State.History.Undo.Count);
        view.Store.Dispatch(Commands.Undo);
        await Settle(view, gate: gate);
        Assert.Null(Selector(view.Store.State, fillet).Steps);
        Assert.NotNull(view.Store.State.Graph.Find(fillet)); // the add is a step of its own
    }

    [AvaloniaFact]
    public async Task A_rule_that_can_no_longer_be_written_is_said_in_the_message_after_an_edit()
    {
        var (window, view, box, part, gate, fillet, top, _) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        ClickEdge(view, part, top[1]);
        await Settle(view, gate: gate);
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp, gate: gate);

        // The fillet deleted before its rule arrives: nothing to write it into, and the maker is told what was left out.
        view.Store.Dispatch(st => Commands.DeleteNode(st, fillet, view.Store.Registry));
        await Settle(view, gate: gate);
        gate.Release(1);
        await Settle(view, gate: gate);
        Assert.Empty(view.Store.State.Settling);
        Assert.Equal(UnkeptWhy.Gone, Assert.Single(view.Store.State.Told!.Unkept).Why);
        Assert.Contains("wasn't kept", Find<TextBlock>(view, "ToldText").Text);
        Assert.Contains("has been deleted since", Find<TextBlock>(view, "ToldText").Text);
    }

    [AvaloniaFact]
    public async Task Enter_while_the_rule_is_being_found_finishes_as_soon_as_it_arrives_with_no_second_press()
    {
        var (window, view, _, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        await Press(window, view, Key.Enter, PhysicalKey.Enter, gate: gate);
        Assert.NotNull(view.Store.State.Choosing);
        Assert.StartsWith("1 edge picked. Finishing", Picked(view));
        Assert.False(Find<Button>(view, "ChoosingDone").IsEnabled);

        gate.Release(0);
        await Settle(view, gate: gate);
        var s = view.Store.State;
        Assert.Null(s.Choosing);
        Assert.False(view.Model.Choosing.IsVisible);
        Assert.Equal([top[0]], Selected(part, Selects.Edges, Text(Selector(s, fillet).Steps)));
        Assert.Equal(added + 1, s.History.Undo.Count);
        Assert.Equal(fillet, State.Shown.For(s)!.Node); // the fillet's result, as after any finish
    }

    [AvaloniaFact]
    public async Task Typing_the_radius_beside_the_picks_leaves_choosing_on_and_a_click_while_the_model_is_worked_out_again_counts()
    {
        var (_, view, box, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);

        // The radius typed: an edit of the same node's other input, which leaves choosing on, picks and all.
        view.Store.Dispatch(st => Commands.SetArgument(st, fillet, "radius", new Literal(new NumberValue(2, Dimension.Length))));
        Assert.True(view.Store.State.Evaluating);
        Assert.NotNull(view.Store.State.Choosing);
        Assert.Single(view.Store.State.Picked);

        // Clicked while the model is still being worked out again (nothing has run on the UI thread since): read against
        // the shape the view shows, which stays the box, never refused or lost on an empty view.
        ClickEdge(view, part, top[1]);
        Assert.True(view.Store.State.Evaluating);
        Assert.Null(view.Store.State.Choosing!.Said);
        Assert.Equal(2, view.Store.State.Picked.Count);
        Assert.All(view.Store.State.Picked, p => Assert.Equal(box.Id.Value, p.Item));
        await Settle(view, gate: gate);
        Assert.Equal(top.Order(), gate.Picks(1));
        Assert.Equal(part.Edges().Count, gate.Part(1).Edges().Count);
        gate.Release(1);
        await Settle(view, gate: gate);
        var s = view.Store.State;
        Assert.NotNull(s.Choosing);
        Assert.Equal(top.Order(), Selected(part, Selects.Edges, Text(Selector(s, fillet).Steps)).Order());
        Assert.Equal(2, ((NumberValue)((Literal)s.Graph[fillet].Arguments["radius"]).Value).Number);
        Assert.Equal(added + 3, s.History.Undo.Count); // the first edge's rule, the radius, then both edges' rule
    }

    [AvaloniaFact]
    public async Task Escape_with_the_list_of_what_is_under_the_pointer_open_closes_the_list_and_nothing_else()
    {
        var (window, view, _, part, gate, fillet, top, _) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        var rule = Selector(view.Store.State, fillet).Steps;

        await Press(window, view, Key.L, PhysicalKey.L, gate: gate); // the list of what is under the pointer
        Assert.True(view.Model.Session.StackOpen);
        await Press(window, view, Key.Escape, PhysicalKey.Escape, gate: gate);
        Assert.False(view.Model.Session.StackOpen);
        Assert.NotNull(view.Store.State.Choosing);
        Assert.Single(view.Store.State.Picked);
        Assert.Equal(rule, Selector(view.Store.State, fillet).Steps);

        // A second Esc is the choice's.
        await Press(window, view, Key.Escape, PhysicalKey.Escape, gate: gate);
        Assert.Null(view.Store.State.Choosing);
    }

    [AvaloniaFact]
    public async Task A_pick_taken_away_again_leaves_no_step_and_a_quick_second_click_never_turns_the_view()
    {
        var (_, view, _, part, gate, fillet, top, added) = await Gated();
        var camera = view.Model.Session.Camera.Pose;
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        Assert.Equal(added + 1, view.Store.State.History.Undo.Count);

        // The same edge again, straight away and with no key held: taken away, not a double-click.
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        var s = view.Store.State;
        Assert.Empty(s.Picked);
        Assert.Equal(1, gate.Count); // no picks: no rule to find
        Assert.Null(Selector(s, fillet).Steps);
        Assert.Equal(added, s.History.Undo.Count); // nothing changed, so no step
        Assert.Equal(camera, view.Model.Session.Camera.Pose);
        Assert.StartsWith("Nothing picked yet", Picked(view));
    }

    [AvaloniaFact]
    public async Task A_search_that_fails_says_so_in_the_bar_keeps_the_picks_by_number_and_can_still_be_finished()
    {
        var (window, view, _, part, gate, fillet, top, _) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Fail(0, new InvalidCastException("something Swarf never expected"));
        await Settle(view, gate: gate);

        var s = view.Store.State;
        Assert.False(Choose.Pending(s)); // never stuck finding it
        Assert.True(Find<StackPanel>(view, "ChoosingFault").IsVisible);
        var said = Find<TextBlock>(view, "ChoosingFaultText").Text!;
        Assert.Contains("fault in Swarf", said);
        Assert.Contains("InvalidCastException: something Swarf never expected", said);
        Assert.Single(s.Picked);
        Assert.Equal("1 edge picked, kept by number:", Picked(view));
        Assert.True(Find<StackPanel>(view, "ChoosingNumbered").IsVisible); // with the warning that carries
        Assert.True(Selector(s, fillet).Steps!.IsNumbered);

        await Press(window, view, Key.Enter, PhysicalKey.Enter, gate: gate);
        Assert.Null(view.Store.State.Choosing);
        Assert.True(Selector(view.Store.State, fillet).Steps!.IsNumbered);
    }

    [AvaloniaFact]
    public async Task A_search_that_fails_after_leaving_is_said_in_the_message_after_an_edit()
    {
        var (window, view, _, part, gate, fillet, top, _) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp, gate: gate);
        gate.Fail(0, new InvalidOperationException("no"));
        await Settle(view, gate: gate);
        Assert.Equal(UnkeptWhy.Fault, Assert.Single(view.Store.State.Told!.Unkept).Why);
        Assert.Contains("fault in Swarf", Find<TextBlock>(view, "ToldText").Text);
        Assert.True(Selector(view.Store.State, fillet).Steps!.IsNumbered); // kept, by number, and the node warns
    }

    [AvaloniaFact]
    public async Task The_nodes_own_failure_with_the_picks_is_said_in_the_bar()
    {
        var (_, view, _, part, gate, fillet, top, _) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        view.Store.Dispatch(st => Commands.SetArgument(st, fillet, "radius", new Literal(new NumberValue(40, Dimension.Length))));
        await Settle(view, gate: gate);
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
        var (window, view, _, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        await Press(window, view, Key.Enter, PhysicalKey.Enter, gate: gate);
        var graph = view.Store.State.Graph;
        var steps = view.Store.State.History.Undo.Count;

        // Asked again: the picks are what the rule selects now, and finishing with them unchanged changes nothing.
        var choose = Find<Button>(view, "Choose.edges");
        Assert.True(choose.IsEnabled);
        Pointing.Click(window, choose, "Choose in the view");
        await Settle(view, gate: gate);
        var s = view.Store.State;
        Assert.Equal(fillet, s.Choosing?.Node);
        Assert.Equal([top[0]], s.Picked.Select(p => p.Index));
        Assert.False(Choose.Pending(s));
        Assert.Equal("1 edge picked, kept as the rule:", Picked(view));
        await Press(window, view, Key.Enter, PhysicalKey.Enter, gate: gate);
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Equal(steps, view.Store.State.History.Undo.Count);

        // A forgotten edge added: the rule is found again for both, one step.
        Pointing.Click(window, Find<Button>(view, "Choose.edges"), "Choose in the view");
        await Settle(view, gate: gate);
        ClickEdge(view, part, top[1]);
        await Settle(view, gate: gate);
        gate.Release(1);
        await Settle(view, gate: gate);
        await Press(window, view, Key.Enter, PhysicalKey.Enter, gate: gate);
        Assert.Equal(top.Order(), Selected(part, Selects.Edges, Text(Selector(view.Store.State, fillet).Steps)).Order());
        Assert.Equal(steps + 1, view.Store.State.History.Undo.Count);
        Assert.Equal(added + 2, view.Store.State.History.Undo.Count);
    }

    // ----- The second review of V1: a late rule, written into the choice's own step and the graphs up to the one shown,
    // all or none, never the redo line, in the order the choices were left; and every way it can't be, said truly

    private static Selector SelectorOf(MainView view, NodeId fillet) => Selector(view.Store.State, fillet);

    private static int[] EdgesOf(Part part, Selector selector) => Selected(part, Core.Selection.Selects.Edges, Text(selector.Steps)).Order().ToArray();

    // What the message after an edit says, or nothing where it is hidden.
    private static string Message(MainView view) =>
        view.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "ToldText" && t.IsEffectivelyVisible)?.Text ?? "";

    /// <summary>What comes between leaving a choice whose rule is being found and choosing for the same node again.</summary>
    public enum Between
    {
        Nothing,
        AnEditElsewhere,
    }

    [AvaloniaTheory]
    [InlineData(Between.Nothing, Key.Enter)]
    [InlineData(Between.Nothing, Key.Escape)]
    [InlineData(Between.AnEditElsewhere, Key.Enter)]
    [InlineData(Between.AnEditElsewhere, Key.Escape)]
    public async Task Choosing_the_same_node_again_while_its_rule_is_being_found_takes_the_pending_picks_over(Between between, Key key)
    {
        var (window, view, box, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        ClickEdge(view, part, top[1]);
        await Settle(view, gate: gate);
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp, gate: gate);
        Assert.Equal(box.Id, view.Store.State.Selected);
        Assert.Single(view.Store.State.Settling);
        if (between == Between.AnEditElsewhere)
        {
            view.Store.Dispatch(st => Commands.SetArgument(st, box.Id, "height", Mm(12)));
            await Settle(view, gate: gate);
        }

        // Back to the fillet, and Choose in the view: both picks, the rule shown as being found, exactly as if the maker
        // had never left; nothing is waiting to be written behind the bar's back.
        await Press(window, view, Key.Down, PhysicalKey.ArrowDown, gate: gate);
        Assert.Equal(fillet, view.Store.State.Selected);
        Pointing.Click(window, Find<Button>(view, "Choose.edges"), "Choose in the view");
        await Settle(view, gate: gate);
        var s = view.Store.State;
        Assert.Equal(fillet, s.Choosing?.Node);
        Assert.Equal(top.Order(), s.Picked.Select(p => p.Index).Order());
        Assert.True(Choose.Pending(s));
        Assert.Empty(s.Settling);
        Assert.Equal("2 edges picked. Finding the rule they make…", Picked(view));
        Assert.Equal(2, gate.Count); // the search under way answers it: none begun again

        // The rule arrives into the choice in the ordinary way: the bar and the node say the same.
        gate.Release(1);
        await Settle(view, gate: gate);
        s = view.Store.State;
        Assert.Equal("2 edges picked, kept as the rule:", Picked(view));
        Assert.Equal(Text(s.Choosing!.Rule), Text(SelectorOf(view, fillet).Steps));
        Assert.Equal(top.Order(), EdgesOf(part, SelectorOf(view, fillet)));
        var edited = between == Between.AnEditElsewhere ? 2 : 0; // the height, and the rule for both as a step of its own

        if (key == Key.Enter)
        {
            await Press(window, view, Key.Enter, PhysicalKey.Enter, gate: gate);
            Assert.Null(view.Store.State.Choosing);
            Assert.Equal(top.Order(), EdgesOf(part, SelectorOf(view, fillet)));
            Assert.Equal(added + 1 + edited, view.Store.State.History.Undo.Count);
        }
        else
        {
            // Esc puts back what the selector held before the first of those picks changed it: nothing chosen.
            await Press(window, view, Key.Escape, PhysicalKey.Escape, gate: gate);
            Assert.Null(view.Store.State.Choosing);
            Assert.Null(SelectorOf(view, fillet).Steps);
            Assert.Equal(between == Between.AnEditElsewhere ? added + 4 : added, view.Store.State.History.Undo.Count);
        }
    }

    [AvaloniaFact]
    public async Task Escape_after_the_radius_was_typed_and_more_picks_followed_puts_the_selector_back_as_choosing_found_it()
    {
        var (window, view, _, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        view.Store.Dispatch(st => Commands.SetArgument(st, fillet, "radius", Mm(2)));
        await Settle(view, gate: gate);
        ClickEdge(view, part, top[1]);
        await Settle(view, gate: gate);
        gate.Release(1);
        await Settle(view, gate: gate);
        var both = SelectorOf(view, fillet);
        Assert.Equal(top.Order(), EdgesOf(part, both));

        await Press(window, view, Key.Escape, PhysicalKey.Escape, gate: gate);
        var s = view.Store.State;
        Assert.Null(s.Choosing);
        Assert.Null(SelectorOf(view, fillet).Steps); // as choosing found it, whatever came between
        Assert.Equal(2, ((NumberValue)((Literal)s.Graph[fillet].Arguments["radius"]).Value).Number); // what was typed stays
        // The first edge's rule, the radius and both edges' rule stay steps of the history; the cancel is one more.
        Assert.Equal(added + 4, s.History.Undo.Count);

        // Undo takes the cancel back, to both edges' rule; redo cancels again.
        view.Store.Dispatch(Commands.Undo);
        await Settle(view, gate: gate);
        Assert.Equal(both.Steps, SelectorOf(view, fillet).Steps);
        view.Store.Dispatch(Commands.Redo);
        await Settle(view, gate: gate);
        Assert.Null(SelectorOf(view, fillet).Steps);
        Assert.Equal(2, ((NumberValue)((Literal)view.Store.State.Graph[fillet].Arguments["radius"]).Value).Number);
    }

    [AvaloniaFact]
    public async Task Escape_while_a_rule_is_being_found_after_the_radius_was_typed_says_nothing_when_it_arrives()
    {
        var (window, view, _, part, gate, fillet, top, _) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        view.Store.Dispatch(st => Commands.SetArgument(st, fillet, "radius", Mm(2)));
        await Settle(view, gate: gate);
        ClickEdge(view, part, top[1]);
        await Settle(view, gate: gate);
        Assert.True(Choose.Pending(view.Store.State));

        // Cancelled on purpose: no choice is left to settle, so the rule, when it arrives, is let go without a word.
        await Press(window, view, Key.Escape, PhysicalKey.Escape, gate: gate);
        Assert.Null(SelectorOf(view, fillet).Steps);
        Assert.Empty(view.Store.State.Settling);
        var graph = view.Store.State.Graph;
        gate.Release(1);
        await Settle(view, gate: gate);
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Empty(view.Store.State.Told?.Unkept ?? []);
        Assert.DoesNotContain("wasn't kept", Message(view));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_late_rule_for_a_choice_undone_is_dropped_saying_it_was_undone(bool editedAfter)
    {
        var (_, view, box, part, gate, fillet, top, _) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        var first = SelectorOf(view, fillet).Steps;
        ClickEdge(view, part, top[1]);
        await Settle(view, gate: gate);
        view.Store.Dispatch(Commands.Undo);
        await Settle(view, gate: gate);
        Assert.Null(SelectorOf(view, fillet).Steps);
        if (editedAfter)
        {
            view.Store.Dispatch(st => Commands.SetArgument(st, box.Id, "height", Mm(12))); // which lets the redo line go
            await Settle(view, gate: gate);
        }

        gate.Release(1);
        await Settle(view, gate: gate);
        var s = view.Store.State;
        Assert.Empty(s.Settling);
        Assert.Null(SelectorOf(view, fillet).Steps);
        Assert.Equal(UnkeptWhy.Undone, Assert.Single(s.Told!.Unkept).Why);
        Assert.Contains("you undid that choice", Message(view));
        Assert.DoesNotContain("changed since", Message(view));
        Assert.Contains("press Choose in the view to pick them again", Message(view));
        if (!editedAfter)
        {
            // The redo line isn't written: redo brings back the choice as it stood, the first edge's rule.
            view.Store.Dispatch(Commands.Redo);
            await Settle(view, gate: gate);
            Assert.Equal(first, SelectorOf(view, fillet).Steps);
        }
    }

    [AvaloniaFact]
    public async Task Another_document_while_a_rule_is_being_found_says_what_was_lost()
    {
        var (_, view, _, part, gate, _, top, _) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        view.Store.Dispatch(_ => Commands.New());
        await Settle(view, gate: gate);
        var s = view.Store.State;
        Assert.Empty(s.Settling);
        Assert.Null(s.Choosing);
        var lost = Assert.Single(s.Told!.Unkept);
        Assert.Equal(UnkeptWhy.AnotherDocument, lost.Why);
        Assert.Contains("when you went to another document", Message(view));
        Assert.Contains("the edge you picked for", Message(view));

        // Its rule, arriving, is nothing to the new document.
        var graph = s.Graph;
        gate.Release(0);
        await Settle(view, gate: gate);
        Assert.Same(graph, view.Store.State.Graph);
    }

    [AvaloniaFact]
    public async Task Undoing_the_add_before_the_first_rule_arrives_drops_it_saying_so_and_redo_brings_the_fillet_back_with_nothing_chosen()
    {
        var (_, view, _, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        view.Store.Dispatch(Commands.Undo);
        await Settle(view, gate: gate);
        Assert.Null(view.Store.State.Graph.Find(fillet));

        gate.Release(0);
        await Settle(view, gate: gate);
        Assert.Equal(UnkeptWhy.Undone, Assert.Single(view.Store.State.Told!.Unkept).Why);
        view.Store.Dispatch(Commands.Redo);
        await Settle(view, gate: gate);
        Assert.Null(SelectorOf(view, fillet).Steps);
        Assert.Equal(added, view.Store.State.History.Undo.Count);
    }

    [AvaloniaFact]
    public async Task Undo_then_redo_before_the_rule_arrives_writes_it_into_the_choices_own_step()
    {
        var (_, view, _, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        view.Store.Dispatch(Commands.Undo);
        view.Store.Dispatch(Commands.Redo);
        await Settle(view, gate: gate);

        gate.Release(0);
        await Settle(view, gate: gate);
        var rule = SelectorOf(view, fillet).Steps;
        Assert.Equal([top[0]], EdgesOf(part, SelectorOf(view, fillet)));
        Assert.Empty(view.Store.State.Told?.Unkept ?? []);
        Assert.Equal(added + 1, view.Store.State.History.Undo.Count);
        view.Store.Dispatch(Commands.Undo);
        await Settle(view, gate: gate);
        Assert.Null(SelectorOf(view, fillet).Steps);
        view.Store.Dispatch(Commands.Redo);
        await Settle(view, gate: gate);
        Assert.Equal(rule, SelectorOf(view, fillet).Steps);
    }

    [AvaloniaFact]
    public async Task Two_choices_left_at_once_and_answered_in_the_other_order_are_written_in_the_order_they_were_left()
    {
        var (window, view, _, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);

        // A second box, which ends the first choice, keeping it; then a fillet of that box, one of its edges picked,
        // left too while its rule is found.
        Add(view, "part.box");
        await Settle(view, gate: gate);
        var other = view.Store.State.Selected!.Value;
        Add(view, "op.fillet");
        await Settle(view, gate: gate);
        var second = view.Store.State.Selected!.Value;
        Assert.Equal(second, view.Store.State.Choosing?.Node);
        view.Store.Dispatch(st => Choose.Click(st, new ElementRef(other.Value, ElementKind.Edge, 0)));
        await Settle(view, gate: gate);
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp, gate: gate);
        Assert.Equal(2, view.Store.State.Settling.Count);
        Assert.Equal(2, gate.Count);

        // The second's rule first: it waits for the first's, so nothing is written yet.
        var graph = view.Store.State.Graph;
        gate.Release(1);
        await Settle(view, gate: gate);
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Equal(2, view.Store.State.Settling.Count);
        Assert.Null(SelectorOf(view, second).Steps);

        // Then the first's: both written, each as a step of its own, in the order the maker made them.
        gate.Release(0);
        await Settle(view, gate: gate);
        var s = view.Store.State;
        Assert.Empty(s.Settling);
        Assert.Empty(s.Told?.Unkept ?? []);
        Assert.Equal([top[0]], EdgesOf(part, SelectorOf(view, fillet)));
        Assert.NotNull(SelectorOf(view, second).Steps);
        Assert.Equal(added + 4, s.History.Undo.Count); // the first's choice, the box, the second fillet, the second's choice

        view.Store.Dispatch(Commands.Undo); // the second's choice
        await Settle(view, gate: gate);
        Assert.Null(SelectorOf(view, second).Steps);
        Assert.NotNull(SelectorOf(view, fillet).Steps);
        view.Store.Dispatch(Commands.Undo); // the second fillet
        view.Store.Dispatch(Commands.Undo); // the second box
        await Settle(view, gate: gate);
        Assert.Null(view.Store.State.Graph.Find(other));
        Assert.Equal([top[0]], EdgesOf(part, SelectorOf(view, fillet)));
        view.Store.Dispatch(Commands.Undo); // the first's choice
        await Settle(view, gate: gate);
        Assert.Null(SelectorOf(view, fillet).Steps);
    }

    [AvaloniaFact]
    public async Task A_late_rule_the_store_wont_take_is_dropped_and_said_and_never_searched_for_again()
    {
        // A store as the app's is, which catches a fault in a command and says it, rather than throwing it on.
        var (window, view, _, part, gate, fillet, top, _) = await Gated(strict: false);
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        var first = SelectorOf(view, fillet).Steps;
        ClickEdge(view, part, top[1]);
        await Settle(view, gate: gate);
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp, gate: gate);
        var faults = 0;
        view.Store.Faulted += _ => faults++;
        view.Model.Choosing.Finder.Write = (_, _, _) => throw new InvalidOperationException("the store won't take it");

        gate.Release(1);
        await Settle(view, gate: gate);
        var s = view.Store.State;
        Assert.Equal(1, faults); // said, as any fault in a command is
        Assert.Empty(s.Settling);
        Assert.Equal(UnkeptWhy.Failed, Assert.Single(s.Told!.Unkept).Why);
        Assert.Contains("writing it into", Message(view));
        Assert.Equal(first, SelectorOf(view, fillet).Steps);

        // Never searched for again, however the state changes after.
        await Press(window, view, Key.Down, PhysicalKey.ArrowDown, gate: gate);
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp, gate: gate);
        Assert.Equal(2, gate.Count);
        Assert.Equal(1, faults);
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
    public async Task In_a_functions_body_previewed_with_another_call_the_rule_is_remembered_from_the_reference_case()
    {
        // D6: Ease's every input has a default, so the defaults are its reference case, though the preview shows its
        // call, 80 mm high. The picks are made on the call's shape; what the rule selects is remembered from the defaults'.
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
        Assert.False(Choose.Remembers(store.State, round.Id));
        Assert.Contains("with Ease's defaults", Choose.RememberedFrom(store.State, store.State.Choosing!));

        var shown = ((PartValue)store.State.ResultOf(body.Id)!).Part; // 80 mm high
        var uprights = Selected(shown, Selects.Edges, ".ParallelTo(Axis.Z)");
        foreach (var edge in uprights)
        {
            store.Dispatch(s => Choose.Click(s, new ElementRef(body.Id.Value, ElementKind.Edge, edge)));
        }

        var rules = SelectorSearch.Suggest(shown, Selects.Edges, uprights);
        store.Dispatch(s => Choose.Rule(s, s.Picked, rules[0], Selectors.Picked(shown, Selects.Edges, rules[0]), rules));
        await store.Settle();
        Assert.Equal(Sel.Remembered(40, 30, 10, Text(rules[0])), Sel.In(store.State.Graph.Functions[0].Body[1]).Expect);
    }
}
