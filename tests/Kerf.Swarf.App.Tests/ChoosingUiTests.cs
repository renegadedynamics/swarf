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
/// Measuring and sketch mode keep their own clicks. Every search for a rule in the background is held behind a gate the
/// test controls, so what happens between a click and its rule is fixed by the order of events, never by a clock; a rule
/// still being found when anything else happens is found on the spot first (D7), and the background answer is then
/// stale.
/// </summary>
public sealed class ChoosingUiTests
{
    // The search found on the spot (AppStore.Search) as the store makes it, or one a test gives (that fails, say).
    private delegate IReadOnlyList<SelectorSteps> Search(ModelShape part, Selects of, int[] picks);

    private static (Window Window, MainView View) Open(bool strict = true, Search? search = null)
    {
        // Strict, as every test's store is, unless a test is of what the app does when the store won't take a change.
        var store = search is null
            ? new AppStore(a => Dispatcher.UIThread.Post(a)) { Strict = strict }
            : new AppStore(a => Dispatcher.UIThread.Post(a)) { Strict = strict, Search = (part, of, picks) => search(part, of, picks) };
        var view = new MainView(store, new FakeFiles());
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
        // Rounds of the UI thread's work, not a clock: what the app does in the background (the evaluation, a search the
        // gate has let go) is given each round, and a test that never settles fails after very many, saying so.
        var finder = view.Model.Choosing.Finder;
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
    private static async Task<(Window Window, MainView View, Node Box, Part Part)> Box(bool strict = true, Search? search = null)
    {
        var (window, view) = Open(strict, search);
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
    /// (two that the view shows) and the undo count once the fillet is added. With <paramref name="above"/>, that
    /// operation is added first: a sketch, left empty, between the box and the fillet; an Edges node, left with nothing
    /// chosen, after the fillet (which is added after the box, so that its edges are the box's).</summary>
    private static async Task<(Window Window, MainView View, Node Box, Part Part, Gate Gate, NodeId Fillet, int[] Top, int Added)> Gated(
        bool strict = true, Search? search = null, string? above = null)
    {
        var (window, view, box, part) = await Box(strict, search);
        var gate = new Gate(view);
        if (above is not null)
        {
            Add(view, above);
            await Settle(view, gate: gate);
            view.Store.Dispatch(SketchCommands.Exit);
            view.Store.Dispatch(st => above == Core.Operations.BuiltIn.SelectEdges ? Commands.Select(st, box.Id) : st);
            await Settle(view, gate: gate);
        }

        Add(view, "op.fillet");
        await Settle(view, gate: gate);
        var top = Selected(part, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()");
        Assert.Equal(2, top.Length);
        return (window, view, box, part, gate, view.Store.State.Selected!.Value, top, view.Store.State.History.Undo.Count);
    }

    /// <summary><see cref="Gated"/>, then the first long top edge picked and its rule in, then the second picked, its rule
    /// still being found (search 1, held): the order of events every review of V1 began with.</summary>
    private static async Task<(Window Window, MainView View, Node Box, Part Part, Gate Gate, NodeId Fillet, int[] Top, int Added, SelectorSteps First)> Pending(
        bool strict = true, Search? search = null, string? above = null)
    {
        var (window, view, box, part, gate, fillet, top, added) = await Gated(strict, search, above);
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        var first = Selector(view.Store.State, fillet).Steps!;
        ClickEdge(view, part, top[1]);
        await Settle(view, gate: gate);
        Assert.True(Choose.Pending(view.Store.State));
        Assert.Equal("2 edges picked. Finding the rule they make…", Picked(view));
        Assert.Equal(added + 1, view.Store.State.History.Undo.Count);
        return (window, view, box, part, gate, fillet, top, added, first);
    }

    private static string Picked(MainView view) => Find<TextBlock>(view, "ChoosingPicked").Text ?? "";

    // What the bar last said beside the picks (a refusal, or its line said again), or nothing where it is hidden.
    private static string Said(MainView view) =>
        Find<StackPanel>(view, "ChoosingSaid").IsVisible ? Find<TextBlock>(view, "ChoosingSaidText").Text ?? "" : "";

    private static Selector SelectorOf(MainView view, NodeId fillet) => Selector(view.Store.State, fillet);

    private static int[] EdgesOf(Part part, Selector selector) => Selected(part, Core.Selection.Selects.Edges, Text(selector.Steps)).Order().ToArray();

    // What the message after an edit says, or nothing where it is hidden.
    private static string Message(MainView view) =>
        view.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "ToldText" && t.IsEffectivelyVisible)?.Text ?? "";

    // An edit as an assistant makes it, through the store from outside the maker's choice (MCP, or the chat).
    private static void Assistant(MainView view, Func<AppState, AppState> command) => new Assist.StoreWorkspace(view.Store, a => a()).Apply(command);

    [AvaloniaFact]
    public async Task A_rule_still_being_found_is_written_only_when_it_arrives_and_until_then_the_bar_says_so()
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
        Assert.True(Find<Button>(view, "ChoosingDone").IsEnabled); // Done finishes the choice, as Enter does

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

        // The first, late, is for picks no longer there: let go, and nothing changes.
        var graph = view.Store.State.Graph;
        gate.Release(0);
        await Settle(view, gate: gate);
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Equal(rule, Selector(view.Store.State, fillet).Steps);
        Assert.Equal(added + 1, view.Store.State.History.Undo.Count);
    }

    // ----- Settling: a rule still being found is found on the spot before anything else happens (D7)

    // Every state the store passes through from now, in order.
    private static List<AppState> Watch(MainView view)
    {
        var seen = new List<AppState>();
        view.Store.Changed += (_, after) => seen.Add(after);
        return seen;
    }

    /// <summary>
    /// The first change after <paramref name="pending"/> was the choice settled, and nothing else: still choosing the
    /// fillet, the rule for both picks in the graph (a rule, not their numbers), as the choice's own one step, nothing
    /// else changed. Returns that state.
    /// </summary>
    private static AppState AssertSettledFirst(IReadOnlyList<AppState> seen, AppState pending, NodeId fillet, Part part, int[] top, int added)
    {
        var settled = Assert.IsType<AppState>(seen.FirstOrDefault());
        Assert.Equal(fillet, settled.Choosing?.Node);
        Assert.False(Choose.Pending(settled));
        Assert.Same(pending.Picked, settled.Picked);
        var rule = Selector(settled, fillet);
        Assert.False(rule.Steps!.IsNumbered);
        Assert.Equal(top.Order(), EdgesOf(part, rule));
        Assert.Equal(SelectorSearch.Suggest(part, Selects.Edges, top.Order())[0].Bound(rule.Of), rule.Steps); // the first rule the search finds
        Assert.Equal(added + 1, settled.History.Undo.Count); // the choice's own step, the picks' rule now in it
        Assert.Same(pending.History.Undo[^1].Graph, settled.History.Undo[^1].Graph);
        Assert.Equal(pending.Selected, settled.Selected);
        Assert.Same(pending.Document, settled.Document);
        Assert.Same(pending.Library, settled.Library);
        Assert.Null(settled.Told?.Kept);
        return settled;
    }

    /// <summary>The background search's answer, let go now, is stale: it changes nothing, and says nothing.</summary>
    private static async Task AssertStale(MainView view, Gate gate, int search = 1)
    {
        var before = view.Store.State;
        var message = Message(view);
        var said = Said(view);
        gate.Release(search);
        await Settle(view, gate: gate);
        var after = view.Store.State;
        Assert.Same(before.Graph, after.Graph);
        Assert.Same(before.History, after.History);
        Assert.Same(before.Told, after.Told);
        Assert.Same(before.Choosing, after.Choosing);
        Assert.Equal(message, Message(view));
        Assert.Equal(said, Said(view));
    }

    private static double Number(AppState s, NodeId node, string parameter) => ((NumberValue)((Literal)s.Graph[node].Arguments[parameter]).Value).Number;

    /// <summary>Every way of leaving, and every kind of command, while the rule for the second pick is being found.</summary>
    public enum Doing
    {
        Enter,
        Done,
        ArrowKey,
        SelectingInTheGraph,
        Measuring,
        ShowingWhatItSelects,
        EditingAFunction,
        EditOfAnotherNode,
        EditOfItsRadius,
        DeletingIt,
        AddingFromThePalette,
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
    [InlineData(Doing.ArrowKey)]
    [InlineData(Doing.SelectingInTheGraph)]
    [InlineData(Doing.Measuring)]
    [InlineData(Doing.ShowingWhatItSelects)]
    [InlineData(Doing.EditingAFunction)]
    [InlineData(Doing.EditOfAnotherNode)]
    [InlineData(Doing.EditOfItsRadius)]
    [InlineData(Doing.DeletingIt)]
    [InlineData(Doing.AddingFromThePalette)]
    [InlineData(Doing.Undo)]
    [InlineData(Doing.Save)]
    [InlineData(Doing.SaveAs)]
    [InlineData(Doing.KeepingARow)]
    [InlineData(Doing.New)]
    [InlineData(Doing.Open)]
    [InlineData(Doing.Reload)]
    [InlineData(Doing.Assistant)]
    public async Task Anything_done_while_the_rule_is_being_found_finds_it_on_the_spot_first_then_does_what_it_always_does(Doing doing)
    {
        var (window, view, box, part, gate, fillet, top, added, _) = await Pending();
        var pending = view.Store.State;
        Assert.True(pending.Dirty); // picks whose rule is still being found are an unsaved change
        var files = (FakeFiles)view.Files;
        var seen = Watch(view);
        switch (doing)
        {
            case Doing.Enter:
                await Press(window, view, Key.Enter, PhysicalKey.Enter, gate: gate);
                break;
            case Doing.Done:
                Pointing.Click(window, Find<Button>(view, "ChoosingDone"), "Done");
                await Settle(view, gate: gate);
                break;
            case Doing.ArrowKey:
                await Press(window, view, Key.Up, PhysicalKey.ArrowUp, gate: gate); // the box, the node above
                break;
            case Doing.SelectingInTheGraph:
                view.Store.Dispatch(st => Commands.Select(st, box.Id)); // as a click on its row in the graph does
                await Settle(view, gate: gate);
                break;
            case Doing.Measuring:
                await Press(window, view, Key.M, PhysicalKey.M, gate: gate);
                break;
            case Doing.ShowingWhatItSelects:
                view.Store.Dispatch(st => Commands.Inspect(st, "edges"));
                await Settle(view, gate: gate);
                break;
            case Doing.EditingAFunction:
                view.PaletteCommands().Single(i => i.Title == "New function").Run();
                await Settle(view, gate: gate);
                break;
            case Doing.EditOfAnotherNode:
                view.Store.Dispatch(st => Commands.SetArgument(st, box.Id, "height", Mm(12)));
                await Settle(view, gate: gate);
                break;
            case Doing.EditOfItsRadius:
                view.Store.Dispatch(st => Commands.SetArgument(st, fillet, "radius", Mm(2)));
                await Settle(view, gate: gate);
                break;
            case Doing.DeletingIt:
                await view.DeleteAsync();
                await Settle(view, gate: gate);
                break;
            case Doing.AddingFromThePalette:
                Add(view, "part.box");
                await Settle(view, gate: gate);
                break;
            case Doing.Undo:
                await Press(window, view, Key.Z, PhysicalKey.Z, RawInputModifiers.Control, gate);
                break;
            case Doing.Save:
            case Doing.SaveAs:
                await view.SaveAsync(ask: doing == Doing.SaveAs);
                await Settle(view, gate: gate);
                break;
            case Doing.KeepingARow:
                // What keeping a row as the maker's own dispatches, once it has written the preferences: a library of
                // the app's, not the document's.
                view.Store.Dispatch(st => st with { Library = new TableLibrary(st.Library.Shipped, [.. st.Library.Makers]) });
                await Settle(view, gate: gate);
                break;
            case Doing.New:
            case Doing.Open:
                if (doing == Doing.Open)
                {
                    var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
                    files.ToOpen = ("plate.swarf", System.Text.Encoding.UTF8.GetBytes(Core.Files.GraphFile.Write(Graph.Of(plate))));
                }

                await Press(window, view, doing == Doing.New ? Key.N : Key.O, doing == Doing.New ? PhysicalKey.N : PhysicalKey.O, RawInputModifiers.Control, gate);
                Assert.Empty(seen); // asked first, as of any unsaved change: nothing yet
                Assert.Contains("has unsaved changes. Discard them and", view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "BannerText" && t.IsEffectivelyVisible).Text);
                Pointing.Click(window, view.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "Discard") && b.IsEffectivelyVisible), "Discard");
                await Settle(view, gate: gate);
                break;
            case Doing.Reload:
            {
                // As the Reload button does, with what the file on disk now holds: the box made taller elsewhere.
                var onDisk = pending.Graph.Replace(pending.Graph[box.Id].WithArgument("height", Mm(12)));
                view.Store.Dispatch(st => Commands.Reloaded(st, onDisk));
                await Settle(view, gate: gate);
                break;
            }

            case Doing.Assistant:
                Assistant(view, st => Commands.SetArgument(st, box.Id, "height", Mm(12)));
                await Settle(view, gate: gate);
                break;
        }

        var settled = AssertSettledFirst(seen, pending, fillet, part, top, added);
        var both = Selector(settled, fillet).Steps;
        var s = view.Store.State;

        // Then the command, on the settled state, doing what it does when no rule is being found.
        switch (doing)
        {
            case Doing.Enter or Doing.Done or Doing.Measuring:
                Assert.Null(s.Choosing);
                Assert.Same(settled.Graph, s.Graph);
                Assert.Equal(fillet, s.Selected);
                Assert.Empty(view.Model.Measures.Pinned);
                break;
            case Doing.ArrowKey or Doing.SelectingInTheGraph:
                Assert.Null(s.Choosing);
                Assert.Equal(box.Id, s.Selected);
                Assert.Same(settled.Graph, s.Graph);
                break;
            case Doing.ShowingWhatItSelects:
                Assert.Null(s.Choosing);
                Assert.Equal("edges", s.Inspecting);
                Assert.Same(settled.Graph, s.Graph);
                break;
            case Doing.EditingAFunction:
                Assert.Null(s.Choosing);
                Assert.NotNull(s.Editing);
                Assert.Equal(added + 2, s.History.Undo.Count);
                break;
            case Doing.EditOfAnotherNode or Doing.Assistant:
                Assert.Null(s.Choosing);
                Assert.Equal(12, Number(s, box.Id, "height"));
                Assert.Equal(both, SelectorOf(view, fillet).Steps);
                Assert.Equal(added + 2, s.History.Undo.Count); // the picks' rule, then the edit: two steps
                break;
            case Doing.EditOfItsRadius:
                // The node's other input: choosing goes on, its rule in, the radius a step of its own.
                Assert.Equal(fillet, s.Choosing?.Node);
                Assert.False(Choose.Pending(s));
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
                Assert.Equal(pending.Graph.Nodes.Count + 1, s.Graph.Nodes.Count);
                Assert.NotEqual(fillet, s.Selected);
                Assert.Equal(added + 2, s.History.Undo.Count);
                break;
            case Doing.Undo:
                // Undo takes back the last step, which is now the picks': the fillet as it was added.
                Assert.Null(s.Choosing);
                Assert.Null(SelectorOf(view, fillet).Steps);
                Assert.Equal(added, s.History.Undo.Count);
                Assert.True(s.CanRedo);
                break;
            case Doing.Save or Doing.SaveAs:
                // Saved, clean, under the name given, and the file holds the rule.
                Assert.Equal("saved.swarf", s.FileName);
                Assert.False(s.Dirty);
                Assert.Same(settled.Graph, s.Graph);
                var written = Core.Files.GraphFile.Read(files.Saved!);
                Assert.Equal(Text(both), Text(Assert.IsType<Selector>(written[fillet].Arguments["edges"]).Steps));
                Assert.Equal(fillet, s.Choosing?.Node); // choosing goes on: a save is no way out
                break;
            case Doing.KeepingARow:
                Assert.NotSame(pending.Library, s.Library);
                Assert.Same(settled.Graph, s.Graph);
                break;
            case Doing.New or Doing.Open:
                Assert.NotSame(pending.Document, s.Document);
                Assert.Null(s.Graph.Find(fillet));
                Assert.Null(s.Choosing);
                break;
            case Doing.Reload:
                Assert.Null(s.Choosing);
                Assert.Equal(12, Number(s, box.Id, "height"));
                Assert.Equal(added + 2, s.History.Undo.Count);
                Assert.Null(s.Told);
                break;
        }

        await AssertStale(view, gate);

        // Two steps, in order, where the command was an edit of its own: undo takes it back, then the choice.
        if (doing is Doing.EditOfAnotherNode or Doing.Assistant or Doing.Reload)
        {
            view.Store.Dispatch(Commands.Undo);
            await Settle(view, gate: gate);
            Assert.Equal(10, Number(view.Store.State, box.Id, "height"));
            Assert.Equal(both, SelectorOf(view, fillet).Steps);
            view.Store.Dispatch(Commands.Undo);
            await Settle(view, gate: gate);
            Assert.Null(SelectorOf(view, fillet).Steps);
        }
        else if (doing is Doing.Undo)
        {
            view.Store.Dispatch(Commands.Redo);
            await Settle(view, gate: gate);
            Assert.Equal(both, SelectorOf(view, fillet).Steps);
        }
    }

    [AvaloniaFact]
    public async Task Redo_while_the_rule_is_being_found_finds_it_first_and_that_edit_leaves_nothing_to_redo()
    {
        // The first edge's rule in, the radius typed and undone (so there is something to redo), then Choose in the view
        // again and a second edge picked, its rule still being found: the graph is as it was, the redo still there.
        var (window, view, _, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        await Press(window, view, Key.Enter, PhysicalKey.Enter, gate: gate);
        view.Store.Dispatch(st => Commands.SetArgument(st, fillet, "radius", Mm(2)));
        view.Store.Dispatch(Commands.Undo);
        await Settle(view, gate: gate);
        Pointing.Click(window, Find<Button>(view, "Choose.edges"), "Choose in the view");
        await Settle(view, gate: gate);
        ClickEdge(view, part, top[1]);
        await Settle(view, gate: gate);
        var pending = view.Store.State;
        Assert.True(Choose.Pending(pending));
        Assert.True(pending.CanRedo);

        // Redo: the rule for both found first and kept, an edit, which, as every edit does, leaves nothing to redo; so
        // redo then does what it does with nothing to redo, nothing, exactly as if the rule had been in all along.
        var seen = Watch(view);
        await Press(window, view, Key.Y, PhysicalKey.Y, RawInputModifiers.Control, gate);
        var settled = seen[0];
        Assert.Equal(top.Order(), EdgesOf(part, Selector(settled, fillet)));
        Assert.Equal(added + 2, settled.History.Undo.Count);
        Assert.False(settled.CanRedo);
        var s = view.Store.State;
        Assert.Same(settled.Graph, s.Graph);
        Assert.Equal(fillet, s.Choosing?.Node);
        Assert.NotEqual(2, ((NumberValue)((Literal)s.Graph[fillet].Arguments["radius"]).Value).Number);
        await AssertStale(view, gate);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sketch_mode_and_a_sketch_tool_from_the_palette_while_the_rule_is_being_found_find_it_first_then_begin(bool tool)
    {
        var (_, view, _, part, gate, fillet, top, added, _) = await Pending(above: Core.Operations.Flow.Sketch);
        var sketch = view.Store.State.Graph.Nodes.Single(n => n.Operation == Core.Operations.Flow.Sketch).Id;
        var pending = view.Store.State;
        var seen = Watch(view);
        view.PaletteCommands().Single(i => i.Title == (tool ? "Sketch: Line" : "Draw the selected sketch in the view")).Run();
        await Settle(view, gate: gate);

        AssertSettledFirst(seen, pending, fillet, part, top, added);
        var s = view.Store.State;
        Assert.Null(s.Choosing);
        Assert.Equal(sketch, s.Sketching?.Node);
        if (tool)
        {
            Assert.Equal(SketchTool.Line, s.Sketching!.Tool); // the tool chosen, in the sketch opened for it
        }

        await AssertStale(view, gate);
    }

    [AvaloniaFact]
    public async Task Choose_in_the_view_on_another_selector_while_the_rule_is_being_found_finds_it_first_then_begins()
    {
        var (_, view, _, part, gate, fillet, top, added, _) = await Pending(above: Core.Operations.BuiltIn.SelectEdges);
        var edges = view.Store.State.Graph.Nodes.Single(n => n.Operation == Core.Operations.BuiltIn.SelectEdges).Id;
        var pending = view.Store.State;
        var seen = Watch(view);
        view.Store.Dispatch(st => Choose.Start(st, view.Store.Registry, edges)); // as its Choose in the view does
        await Settle(view, gate: gate);

        AssertSettledFirst(seen, pending, fillet, part, top, added);
        var s = view.Store.State;
        Assert.Equal(edges, s.Choosing?.Node);
        Assert.Empty(s.Picked);
        Assert.Equal(edges, s.Selected);
        await AssertStale(view, gate);
    }

    [AvaloniaFact]
    public async Task A_move_while_the_rule_is_being_found_finds_it_first_then_moves_and_says_what_it_did()
    {
        var (_, view, box, part, gate, fillet, top, added, _) = await Pending(above: Core.Operations.Flow.Sketch);
        var pending = view.Store.State;
        var seen = Watch(view);
        await view.MoveAsync(-1, MoveMode.Carry);
        await Settle(view, gate: gate);

        AssertSettledFirst(seen, pending, fillet, part, top, added);
        var s = view.Store.State;
        Assert.Null(s.Choosing);
        Assert.Equal([box.Id, fillet], s.Graph.Nodes.Take(2).Select(n => n.Id)); // moved above the sketch
        Assert.Equal(added + 2, s.History.Undo.Count);
        await AssertStale(view, gate);
    }

    [AvaloniaFact]
    public async Task Two_picks_in_quick_succession_then_Enter_keep_one_answer_for_both()
    {
        var (window, view, _, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        ClickEdge(view, part, top[1]);
        await Settle(view, gate: gate);
        Assert.Equal(2, gate.Count); // each pick's search begun, neither answered
        await Press(window, view, Key.Enter, PhysicalKey.Enter, gate: gate);

        var s = view.Store.State;
        Assert.Null(s.Choosing);
        Assert.Equal(top.Order(), EdgesOf(part, SelectorOf(view, fillet)));
        Assert.False(SelectorOf(view, fillet).Steps!.IsNumbered);
        Assert.Equal(added + 1, s.History.Undo.Count);
        await AssertStale(view, gate, 0);
        await AssertStale(view, gate, 1);
    }

    [AvaloniaFact]
    public async Task Leaving_before_the_first_rule_arrives_finds_it_and_makes_the_choices_step()
    {
        var (window, view, box, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        Assert.Null(Selector(view.Store.State, fillet).Steps);
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp, gate: gate);
        Assert.Null(view.Store.State.Choosing);
        Assert.Equal(box.Id, view.Store.State.Selected);
        Assert.Equal([top[0]], Selected(part, Selects.Edges, Text(Selector(view.Store.State, fillet).Steps)));
        Assert.Equal(added + 1, view.Store.State.History.Undo.Count);
        await AssertStale(view, gate, 0);

        view.Store.Dispatch(Commands.Undo);
        await Settle(view, gate: gate);
        Assert.Null(Selector(view.Store.State, fillet).Steps);
        Assert.NotNull(view.Store.State.Graph.Find(fillet)); // the add is a step of its own
    }

    [AvaloniaFact]
    public async Task Escape_while_the_rule_is_being_found_puts_back_what_choosing_found_with_no_search()
    {
        var searched = 0;
        var (window, view, _, _, gate, fillet, _, added, first) = await Pending(search: (part, of, picks) =>
        {
            searched++;
            return SelectorSearch.Suggest(part, of, picks);
        });
        await Press(window, view, Key.Escape, PhysicalKey.Escape, gate: gate);
        var s = view.Store.State;
        Assert.Equal(0, searched); // nothing found on the spot: Esc lets the picks go
        Assert.Null(s.Choosing);
        Assert.Null(SelectorOf(view, fillet).Steps); // as choosing found it
        Assert.Equal(added, s.History.Undo.Count);
        await AssertStale(view, gate);
        Assert.DoesNotContain("kept by number", Message(view));

        // Redo brings back the rule last shown: the first edge's, never the picks whose rule was still being found.
        view.Store.Dispatch(Commands.Redo);
        await Settle(view, gate: gate);
        Assert.Equal(first, SelectorOf(view, fillet).Steps);
    }

    [AvaloniaFact]
    public async Task A_pick_made_while_the_unsaved_changes_question_is_open_is_found_and_kept_before_the_document_goes()
    {
        var (window, view, _, part, gate, fillet, top, added) = await Gated();
        ClickEdge(view, part, top[0]);
        await Settle(view, gate: gate);
        gate.Release(0);
        await Settle(view, gate: gate);
        var document = view.Store.State.Document;

        // New asks first; the maker picks another edge meanwhile, then discards.
        await Press(window, view, Key.N, PhysicalKey.N, RawInputModifiers.Control, gate);
        Assert.Contains("has unsaved changes", view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "BannerText" && t.IsEffectivelyVisible).Text);
        ClickEdge(view, part, top[1]);
        await Settle(view, gate: gate);
        var pending = view.Store.State;
        Assert.True(Choose.Pending(pending));
        var seen = Watch(view);
        Pointing.Click(window, view.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "Discard") && b.IsEffectivelyVisible), "Discard");
        await Settle(view, gate: gate);

        // The rule for both found and kept in the document as it was, then the new document, as asked: no fault, nothing
        // said of the choice.
        var settled = AssertSettledFirst(seen, pending, fillet, part, top, added);
        Assert.Same(document, settled.Document);
        var s = view.Store.State;
        Assert.NotSame(document, s.Document);
        Assert.Empty(s.Graph.Nodes);
        Assert.Null(s.Choosing);
        await AssertStale(view, gate);
    }

    [AvaloniaFact]
    public async Task A_search_that_fails_on_the_spot_keeps_the_picks_by_number_and_says_so_once()
    {
        var (window, view, box, part, gate, fillet, top, added, _) = await Pending(search: (_, _, _) => throw new InvalidCastException("something Swarf never expected"));
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp, gate: gate);

        // Kept by number, as one ordinary step, and the box selected, as asked; said in that step's message.
        var s = view.Store.State;
        Assert.Null(s.Choosing);
        Assert.Equal(box.Id, s.Selected);
        Assert.True(SelectorOf(view, fillet).Steps!.IsNumbered);
        Assert.Equal(top.Order(), EdgesOf(part, SelectorOf(view, fillet)));
        Assert.Equal(added + 1, s.History.Undo.Count);
        Assert.Equal("InvalidCastException: something Swarf never expected", s.Told?.Kept?.Fault);
        Assert.Contains("Swarf couldn't find the rule for the 2 edges you picked for node 2, which is a fault in Swarf", Message(view));
        Assert.Contains("They are kept by number, so node 2 warns", Message(view));
        Assert.Contains(s.ResultOf(fillet)!.Warnings, w => w.Code == Core.Operations.BuiltIn.PickedByNumber);
        await AssertStale(view, gate);

        // Said once: the next edit, which says nothing of its own, doesn't say it again, nor does a reload.
        view.Store.Dispatch(st => Commands.SetArgument(st, box.Id, "height", Mm(12)));
        await Settle(view, gate: gate);
        Assert.Null(view.Store.State.Told?.Kept);
        Assert.DoesNotContain("kept by number", Message(view));
        var graph = view.Store.State.Graph;
        view.Store.Dispatch(st => Commands.Reloaded(st, graph));
        await Settle(view, gate: gate);
        Assert.Null(view.Store.State.Told);
        Assert.DoesNotContain("kept by number", Message(view));

        // Undo back to the step that kept them says it again: it is that step's message, and no other's.
        view.Store.Dispatch(Commands.Undo);
        view.Store.Dispatch(Commands.Undo);
        await Settle(view, gate: gate);
        Assert.NotNull(view.Store.State.Told?.Kept);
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

    // ----- The orders of events the reviews of V1 used, as far as they still mean anything: a rule still being found
    // is found on the spot before anything else happens, so there is never anything pending by the time it can be
    // chosen again

    [AvaloniaTheory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Escape)]
    public async Task Choosing_the_same_node_again_after_leaving_while_its_rule_was_found_begins_from_what_was_kept(Key key)
    {
        var (window, view, box, part, gate, fillet, top, added, _) = await Pending();

        // Choosing the same node again while its rule is being found, as the inspector would ask (its button is off
        // then): nothing, the picks as they were.
        var pending = view.Store.State;
        view.Store.Dispatch(st => Choose.Start(st, view.Store.Registry, fillet, "edges"));
        Assert.Same(pending, view.Store.State);

        await Press(window, view, Key.Up, PhysicalKey.ArrowUp, gate: gate);
        Assert.Null(view.Store.State.Choosing);
        Assert.Equal(box.Id, view.Store.State.Selected);
        await AssertStale(view, gate);

        // Then back to the fillet, and Choose in the view: nothing is pending, and the picks shown are what is kept.
        await Press(window, view, Key.Down, PhysicalKey.ArrowDown, gate: gate);
        Assert.Equal(fillet, view.Store.State.Selected);
        Pointing.Click(window, Find<Button>(view, "Choose.edges"), "Choose in the view");
        await Settle(view, gate: gate);
        var s = view.Store.State;
        Assert.Equal(fillet, s.Choosing?.Node);
        Assert.Equal(top.Order(), s.Picked.Select(p => p.Index).Order());
        Assert.False(Choose.Pending(s));
        Assert.Equal("2 edges picked, kept as the rule:", Picked(view));
        Assert.Equal(Text(s.Choosing!.Rule), Text(SelectorOf(view, fillet).Steps));
        Assert.Equal(2, gate.Count); // none begun again

        // Enter keeps it, and Esc puts back what this choice found: the same rule. Either way nothing changes.
        var graph = s.Graph;
        await Press(window, view, key, key == Key.Enter ? PhysicalKey.Enter : PhysicalKey.Escape, gate: gate);
        Assert.Null(view.Store.State.Choosing);
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Equal(added + 1, view.Store.State.History.Undo.Count);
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

        // Cancelled on purpose: the rule, when it arrives, is for a choice that has ended, and is let go without a word.
        await Press(window, view, Key.Escape, PhysicalKey.Escape, gate: gate);
        Assert.Null(SelectorOf(view, fillet).Steps);
        var graph = view.Store.State.Graph;
        var told = view.Store.State.Told;
        gate.Release(1);
        await Settle(view, gate: gate);
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Same(told, view.Store.State.Told);
        Assert.DoesNotContain("kept by number", Message(view));
    }

    [AvaloniaFact]
    public async Task A_rule_the_store_wont_take_keeps_the_picks_by_number_saying_so_and_is_never_searched_for_again()
    {
        // A store as the app's is, which catches a fault in a command and says it, rather than throwing it on.
        var (window, view, _, part, gate, fillet, top, _, first) = await Pending(strict: false);
        var faults = 0;
        view.Store.Faulted += _ => faults++;
        view.Model.Choosing.Finder.Write = (_, _, _) => throw new InvalidOperationException("the store won't take it");

        gate.Release(1);
        await Settle(view, gate: gate);
        var s = view.Store.State;
        Assert.Equal(1, faults); // said, as any fault in a command is
        Assert.False(Choose.Pending(s)); // never left waiting: the picks kept by number, saying why
        Assert.True(SelectorOf(view, fillet).Steps!.IsNumbered);
        Assert.Equal(top.Order(), EdgesOf(part, SelectorOf(view, fillet)));
        Assert.Contains("couldn't be written into the node", s.Told?.Kept?.Fault);
        Assert.True(Find<StackPanel>(view, "ChoosingFault").IsVisible);

        // Never searched for again, however the state changes after.
        await Press(window, view, Key.Enter, PhysicalKey.Enter, gate: gate);
        Assert.Null(view.Store.State.Choosing);
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp, gate: gate);
        await Press(window, view, Key.Down, PhysicalKey.ArrowDown, gate: gate);
        Assert.Equal(2, gate.Count);
        Assert.Equal(1, faults);
    }

    [AvaloniaFact]
    public async Task Picks_kept_by_number_are_loud_when_a_change_above_makes_their_numbers_mean_other_edges()
    {
        // A box, a first fillet rounding its four upright edges, and a second fillet of the first's result.
        var (window, view, box, _) = await Box();
        var gate = new Gate(view);
        Add(view, "op.fillet");
        await Settle(view, gate: gate);
        var below = view.Store.State.Selected!.Value;
        view.Store.Dispatch(st => Commands.SetSteps(st, below, "edges", SelectorSteps.Parse(".ParallelTo(Axis.Z)")));
        await Settle(view, gate: gate);
        Assert.Null(view.Store.State.Choosing);
        Add(view, "op.fillet");
        await Settle(view, gate: gate);
        var fillet = view.Store.State.Selected!.Value;
        Assert.Equal(fillet, view.Store.State.Choosing?.Node);
        var rounded = ((PartValue)view.Store.State.ResultOf(below)!).Part;

        // Two of its top edges picked, then kept by number, the search for their rule having failed.
        var picks = Selected(rounded, Selects.Edges, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()");
        Assert.Equal(2, picks.Length);
        foreach (var edge in picks)
        {
            view.Store.Dispatch(st => Choose.Click(st, new ElementRef(below.Value, ElementKind.Edge, edge)));
        }

        await Settle(view, gate: gate);
        gate.Fail(gate.Count - 1, new InvalidOperationException("no"));
        await Settle(view, gate: gate);
        await Press(window, view, Key.Enter, PhysicalKey.Enter, gate: gate);
        Assert.Null(view.Store.State.Choosing);
        Assert.True(SelectorOf(view, fillet).Steps!.IsNumbered);
        Assert.NotNull(SelectorOf(view, fillet).Expect); // what they select remembered, as for any selector
        Assert.DoesNotContain(view.Store.State.ResultOf(fillet)!.Warnings, w => w.Code == Core.Operations.BuiltIn.SelectionChanged);

        // The first fillet changed to round only two upright edges: its result's edges are numbered otherwise, and the
        // second fillet says its selection changed, as any selector does, besides warning it is by number.
        view.Store.Dispatch(st => Commands.SetSteps(st, below, "edges", SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(Axis.X).Last()")));
        await Settle(view, gate: gate);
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
