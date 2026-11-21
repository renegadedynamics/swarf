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
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || Choose.Pending(view.Store.State) || (until is not null && !until()));
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>An operation added from the palette, as choosing it there does.</summary>
    private static void Add(MainView view, string operation) => view.PaletteCommands().Single(i => i.Id == operation).Run();

    private static async Task Press(Window window, MainView view, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        await Settle(view);
    }

    /// <summary>A 30 × 20 × 10 mm box, added from the palette, shown in a view of a real size, looked at whole.</summary>
    private static async Task<(Window Window, MainView View, Node Box, Part Part)> Box()
    {
        var (window, view) = Open();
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
        session.PointerMove(at.X, at.Y);
        // Shift held from the press is a box selection; held as the click ends, a click with Shift (as the viewer's own
        // tests click), which is never taken for half of a double-click.
        session.PointerDown(at.X, at.Y, Viewer.PointerButton.Left);
        session.PointerUp(at.X, at.Y, Viewer.PointerButton.Left, modifiers);
    }

    private static void ClickEdge(MainView view, Part part, int edge, Viewer.Modifiers modifiers = Viewer.Modifiers.None) =>
        ClickAt(view, part.Edges()[edge].Center(), modifiers);

    private static void ClickFace(MainView view, Part part, int face) => ClickAt(view, part.Faces()[face].Center());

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
        var (_, view, _, part) = await Box();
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
        Find<RadioButton>(view, "Rule2").IsChecked = true;
        await Settle(view);
        Assert.Equal(other, view.Store.State.Choosing!.Rule);
        Assert.Equal(Text(other), Text(Selector(view.Store.State, fillet).Steps));

        // Clicked again (Shift held here only so the test's two quick clicks aren't a double-click): taken away.
        ClickEdge(view, part, top[1], Viewer.Modifiers.Shift);
        await Settle(view);
        Assert.Equal(3, view.Store.State.Picked.Count);
        Assert.Equal(Selected(part, Selects.Edges, Text(Selector(view.Store.State, fillet).Steps)).Order(), top.Where(e => e != top[1]).Order());
    }

    [AvaloniaFact]
    public async Task Escape_leaves_the_fillet_with_nothing_chosen_and_no_step_to_undo()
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
        Assert.False(s.CanRedo);
        Assert.Contains(s.ResultOf(fillet)!.Warnings, w => w.Code == Core.Operations.BuiltIn.NothingChosen); // still said

        // The inspector's rules stay, and "Choose in the view" starts choosing again.
        Click(Find<Button>(view, "Choose.edges"));
        await Settle(view);
        Assert.Equal(fillet, view.Store.State.Choosing?.Node);
    }

    [AvaloniaFact]
    public async Task With_nothing_picked_the_bar_offers_the_operations_rules_with_their_counts()
    {
        var (_, view, _, _) = await Box();
        Add(view, "op.fillet");
        await Settle(view);
        var fillet = view.Store.State.Selected!.Value;

        var first = Find<Button>(view, "Offer1");
        Assert.Equal("Outer edges of the top faces · 4", first.Content);
        Click(first); // choosing a rule there is choosing it, as in the inspector, and ends choosing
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
    public async Task Selecting_another_node_leaves_choosing_keeping_the_rule_and_coming_back_to_one_with_nothing_chosen_chooses_again()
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

        // A second fillet, left with nothing chosen by Esc, is chosen for again when it is selected again.
        await Press(window, view, Key.Down, PhysicalKey.ArrowDown);
        Assert.Null(view.Store.State.Choosing); // the first has its rule
        Add(view, "op.fillet");
        await Settle(view);
        var second = view.Store.State.Selected!.Value;
        await Press(window, view, Key.Escape, PhysicalKey.Escape);
        await Press(window, view, Key.Up, PhysicalKey.ArrowUp);
        await Press(window, view, Key.Down, PhysicalKey.ArrowDown);
        Assert.Equal((second, "edges"), (view.Store.State.Choosing?.Node, view.Store.State.Choosing?.Parameter));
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

        // A draft after the box (selected again): its faces to tilt, a side picked.
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[0].Id));
        Add(view, "op.draft");
        await Settle(view);
        var draft = view.Store.State.Selected!.Value;
        Assert.Equal("Click the faces to tilt.", Find<TextBlock>(view, "ChoosingPrompt").Text);
        var side = Selected(part, Selects.Faces, ".GroupBy(Axis.Y).First()")[0];
        ClickFace(view, part, side);
        await Settle(view);
        await Press(window, view, Key.Enter, PhysicalKey.Enter);
        var steps = Selector(view.Store.State, draft, "faces").Steps;
        Assert.Equal([side], Selected(part, Selects.Faces, Text(steps)));
        Assert.IsType<PartValue>(view.Store.State.ResultOf(draft));
    }
}
