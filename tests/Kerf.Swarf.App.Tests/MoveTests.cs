using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.App.Theme;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Reordering nodes within a block (release-0.2.0.md): no move leaves the graph invalid, and the mode says what
/// may change: nothing (Keep), nothing while carrying what must come (Carry), or "the node above" on purpose (Relink).</summary>
public sealed class MoveTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Make(string op, string? name, params (string, Argument)[] arguments)
    {
        var node = Node.Create(op, 1, arguments);
        return name is null ? node : node.WithName(name);
    }

    private static Node Box(string? name = null, Argument? length = null) => Make("part.box", name, ("length", length ?? Mm(20)), ("width", Mm(20)), ("height", Mm(5)));

    private static Node Cylinder(string? name = null) => Make("part.cylinder", name, ("radius", Mm(4)), ("height", Mm(10)));

    private static Node Fillet() => Make("op.fillet", null, ("shape", Above.Instance), ("radius", Mm(1)));

    private static Node Move() => Make("op.move", null, ("shape", Above.Instance));

    private static Node Number(string name) => Make("value.number", name, ("value", Mm(10)));

    private static AppState State(params Node[] nodes) => AppState.Empty with { Graph = Graph.Of(nodes) };

    private static string[] Order(AppState s) => [.. s.Graph.Nodes.Select(n => n.Name ?? n.Operation)];

    [Fact]
    public void On_its_own_it_swaps_nodes_that_dont_depend_on_each_other_with_nothing_to_ask()
    {
        var a = Number("a");
        var b = Number("b");
        var outcome = Moves.Step(State(a, b), b.Id, -1, MoveMode.Relink);
        Assert.True(outcome.Moved);
        Assert.Empty(outcome.Relinked);
        Assert.Equal(["b", "a"], Order(outcome.State));
        Assert.Equal(b.Id, outcome.State.Selected);
        Assert.True(outcome.State.CanUndo); // one undo step
    }

    [Fact]
    public void On_its_own_it_stops_above_a_node_it_uses_by_name()
    {
        var a = Number("a");
        var box = Box("plate", new NodeReference(a.Id));
        var outcome = Moves.Step(State(a, box), box.Id, -1, MoveMode.Relink);
        Assert.False(outcome.Moved);
        Assert.Contains("plate uses a", outcome.Refused);
    }

    [Fact]
    public void On_its_own_it_comes_between_a_node_and_the_one_taking_it_as_the_node_above_saying_so()
    {
        // The fillet takes the plate as the node above: with the boss between them, it takes the boss.
        var plate = Box("plate");
        var fillet = Fillet();
        var boss = Cylinder("boss");
        var outcome = Moves.Step(State(plate, fillet, boss), boss.Id, -1, MoveMode.Relink);
        Assert.True(outcome.Moved);
        Assert.Equal([fillet.Id], outcome.Relinked);
    }

    [Fact]
    public void Carry_moves_a_chain_joined_by_the_node_above_as_one_and_keeps_the_graph()
    {
        var plate = Box("plate");
        var fillet = Fillet();
        var boss = Cylinder("boss");
        var raised = Move();
        var s = State(plate, fillet, boss, raised);
        var outcome = Moves.Step(s, boss.Id, -1, MoveMode.Carry);
        Assert.True(outcome.Moved);
        Assert.Equal(["boss", "op.move", "plate", "op.fillet"], Order(outcome.State));
        Assert.Empty(Moves.Changed(s.Graph, outcome.State.Graph));

        // And back down, carried the same way.
        var back = Moves.Step(outcome.State, boss.Id, 1, MoveMode.Carry);
        Assert.Equal(["plate", "op.fillet", "boss", "op.move"], Order(back.State));
    }

    [Fact]
    public void Carry_up_brings_what_the_node_uses_and_passes_what_it_doesnt()
    {
        var x = Number("x");
        var y = Number("y");
        var box = Box("plate", new NodeReference(x.Id));
        var s = State(x, y, box);
        var outcome = Moves.Step(s, box.Id, -1, MoveMode.Carry);
        Assert.Equal(["x", "plate", "y"], Order(outcome.State)); // past y, which it doesn't use
        Assert.Empty(Moves.Changed(s.Graph, outcome.State.Graph));

        var again = Moves.Step(outcome.State, box.Id, -1, MoveMode.Carry);
        Assert.False(again.Moved); // only x is above, and it uses x
        Assert.Contains("as high as what it uses", again.Refused);
    }

    [Fact]
    public void Carry_down_brings_what_uses_the_node()
    {
        var x = Number("x");
        var box = Box("plate", new NodeReference(x.Id));
        var y = Number("y");
        var s = State(x, box, y);
        var outcome = Moves.Step(s, x.Id, 1, MoveMode.Carry);
        Assert.Equal(["y", "x", "plate"], Order(outcome.State)); // y comes up past x and the plate that uses it
        Assert.Empty(Moves.Changed(s.Graph, outcome.State.Graph));
    }

    [Fact]
    public void Relink_moves_the_node_alone_and_says_whose_input_changes()
    {
        var plate = Box("plate");
        var fillet = Fillet();
        var boss = Cylinder("boss");
        var raised = Move();
        var outcome = Moves.Step(State(plate, fillet, boss, raised), boss.Id, -1, MoveMode.Relink);
        Assert.True(outcome.Moved);
        Assert.Equal(["plate", "boss", "op.fillet", "op.move"], Order(outcome.State));
        Assert.Equal(new HashSet<NodeId> { fillet.Id, raised.Id }, outcome.Relinked.ToHashSet()); // each now takes another
    }

    [Fact]
    public void No_mode_lets_a_named_reference_end_up_below_what_it_names()
    {
        var a = Number("a");
        var box = Box("plate", new NodeReference(a.Id));
        var outcome = Moves.Step(State(a, box), box.Id, -1, MoveMode.Relink);
        Assert.False(outcome.Moved);
        Assert.Contains("which would be below it", outcome.Refused);
    }

    [Fact]
    public void A_first_node_that_takes_what_its_block_starts_from_stays_first()
    {
        // A loop's body: its first node cuts from what the loop starts with.
        var cut = Make("op.cut", null, ("shape", Above.Instance), ("tool", Mm(1)));
        var hole = Cylinder("hole");
        var loop = Node.Create(Flow.For, 1).WithName("drill").WithBlocks(Block.Of("body", cut, hole));
        var s = State(Box("plate"), loop);
        var outcome = Moves.Step(s, cut.Id, 1, MoveMode.Carry);
        Assert.False(outcome.Moved);
        Assert.Contains("stays first", outcome.Refused);
    }

    [Fact]
    public void A_drop_on_its_own_checks_where_the_node_ends_not_the_steps_between()
    {
        var a = Number("a");
        var b = Number("b");
        var c = Number("c");
        var s = State(a, b, c);
        var outcome = Moves.To(s, c.Id, 0, MoveMode.Relink);
        Assert.Equal(["c", "a", "b"], Order(outcome.State));
        Assert.Empty(outcome.Relinked);
        Assert.Single(outcome.State.History.Undo); // one undo step

        // Dropped first, the box would end above x, which it uses by name: never allowed.
        var x = Number("x");
        var box = Box("box", new NodeReference(x.Id));
        var refused = Moves.To(State(x, Number("y"), box), box.Id, 0, MoveMode.Relink);
        Assert.False(refused.Moved);
        Assert.Contains("can't go there", refused.Refused);
    }

    [Fact]
    public void A_carried_drop_goes_as_far_as_it_can_and_says_so()
    {
        var x = Number("x");
        var y = Number("y");
        var box = Box("plate", new NodeReference(x.Id));
        var s = State(x, y, box);
        var outcome = Moves.To(s, box.Id, 0, MoveMode.Carry); // dropped first: it needs x, so it stops after it
        Assert.True(outcome.Moved);
        Assert.Equal(["x", "plate", "y"], Order(outcome.State));
        Assert.Contains("as far as it could", outcome.Note);
        Assert.Single(outcome.State.History.Undo);
        Assert.Empty(Moves.Changed(s.Graph, outcome.State.Graph));
    }

    [Fact]
    public void A_re_linked_drop_says_whose_input_changes()
    {
        var plate = Box("plate");
        var fillet = Fillet();
        var boss = Cylinder("boss");
        var raised = Move();
        var outcome = Moves.To(State(plate, fillet, boss, raised), boss.Id, 0, MoveMode.Relink);
        Assert.Equal(["boss", "plate", "op.fillet", "op.move"], Order(outcome.State));
        Assert.Equal([raised.Id], outcome.Relinked); // the move now takes the fillet
    }

    [Fact]
    public void A_node_at_the_end_of_its_block_says_so()
    {
        var a = Number("a");
        var outcome = Moves.Step(State(a), a.Id, -1, MoveMode.Carry);
        Assert.Contains("already first", outcome.Refused);
    }

    [Fact]
    public void A_first_node_taking_what_the_block_starts_from_is_named_as_the_reason_not_what_the_mover_uses()
    {
        var fillet = Fillet();
        var group = Node.Create(Flow.Object, 1).WithName("g").WithBlocks(Block.Of("nodes"));
        var outcome = Moves.Step(State(fillet, group), group.Id, -1, MoveMode.Carry);
        Assert.False(outcome.Moved);
        Assert.Contains("stays first", outcome.Refused);
        Assert.DoesNotContain("what it uses", outcome.Refused);
    }
}

public sealed class MoveUiTests
{
    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }

    private static T Find<T>(Avalonia.Visual root, string name) where T : Avalonia.Controls.Control =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static void Press(Avalonia.Controls.Window window, Avalonia.Input.Key key, Avalonia.Input.RawInputModifiers modifiers) =>
        Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, key, modifiers, key == Avalonia.Input.Key.Up ? Avalonia.Input.PhysicalKey.ArrowUp : Avalonia.Input.PhysicalKey.ArrowDown, null);

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Alt_up_carries_and_Shift_moves_it_alone_asking_before_re_linking_unless_told_not_to()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.fillet")); // takes the box as the node above
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.cylinder"));
        await Settle(view);
        var cylinder = view.Store.State.Selected!.Value;
        var alt = Avalonia.Input.RawInputModifiers.Alt;
        var shift = alt | Avalonia.Input.RawInputModifiers.Shift;
        var ctrl = alt | (OperatingSystem.IsMacOS() ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control);

        // Plain Alt carries: it passes the box and its fillet together, and back again.
        Press(window, Avalonia.Input.Key.Up, alt);
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[0].Id);
        Press(window, Avalonia.Input.Key.Down, alt);
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[2].Id);

        // Ctrl (Cmd) no longer moves anything.
        Press(window, Avalonia.Input.Key.Up, ctrl);
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[2].Id);

        // Alone (Shift), coming between the box and the fillet re-links the fillet: asked first.
        Press(window, Avalonia.Input.Key.Up, shift);
        await Settle(view);
        Assert.Contains("Re-link?", Find<Avalonia.Controls.TextBlock>(view, "BannerText").Text);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[2].Id); // not until asked
        Find<Avalonia.Controls.CheckBox>(view, "BannerDontAsk").IsChecked = true;
        Find<Avalonia.Controls.Button>(view, "BannerYes").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[1].Id);

        // Not asked again: the next re-link happens straight away.
        Press(window, Avalonia.Input.Key.Down, shift);
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[2].Id);

        view.AskAgain();
        Press(window, Avalonia.Input.Key.Up, shift);
        await Settle(view);
        Assert.Contains("Re-link?", Find<Avalonia.Controls.TextBlock>(view, "BannerText").Text);
        window.Close();
    }
}

/// <summary>Pushing a node through the graph panel by dragging (spike D): the preview moves as it's dragged,
/// and the move is made on release.</summary>
public sealed class DragUiTests
{
    private static async Task Settle(MainView view)
    {
        for (var i = 0; i < 100 && !view.Store.Idle.IsCompleted; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        for (var i = 0; i < 5; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private static Avalonia.Controls.Control Named(Avalonia.Visual root, string name) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<Avalonia.Controls.Control>().First(b => b.Name == name);

    /// <summary>Drags from one point to another in small moves, as a hand would.</summary>
    private static async Task Drag(MainView view, Avalonia.Controls.Window window, Avalonia.Point from, Avalonia.Point to, bool release = true,
        Avalonia.Point? via = null)
    {
        var none = Avalonia.Input.RawInputModifiers.None;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, from, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        var start = from;
        foreach (var end in via is { } v ? [v, to] : new[] { to })
        {
            for (var k = 1; k <= 20; k++)
            {
                var at = start + (end - start) * (k / 20.0);
                Avalonia.Headless.HeadlessWindowExtensions.MouseMove(window, at, Avalonia.Input.RawInputModifiers.LeftMouseButton);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            }

            start = end;
        }

        await Settle(view);
        if (release)
        {
            Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, to, Avalonia.Input.MouseButton.Left, none);
            await Settle(view);
        }
    }

    private static Avalonia.Point At(Avalonia.Controls.Window window, Avalonia.Controls.Control c, double x, double y) =>
        Avalonia.VisualExtensions.TranslatePoint(c, new Avalonia.Point(x, y), window)!.Value;

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Pushing_a_node_up_moves_the_others_down_and_the_move_is_made_on_release()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var registry = view.Store.Registry;
        foreach (var name in new[] { "a", "b", "c" })
        {
            view.Store.Dispatch(s => Commands.AddNode(s, registry, "value.number"));
            view.Store.Dispatch(s => Commands.Rename(s, s.Selected!.Value, name));
        }

        await Settle(view);
        var c = Named(view, "Node3");
        var top = At(window, Named(view, "Node1"), 300, -20);
        await Drag(view, window, At(window, c, 300, c.Bounds.Height / 2), top, release: false);
        Assert.True(view.Graph.Dragging);
        Assert.Equal(["a", "b", "c"], view.Store.State.Graph.Nodes.Select(n => n.Name)); // nothing made yet

        var none = Avalonia.Input.RawInputModifiers.None;
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, top, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        Assert.False(view.Graph.Dragging);
        Assert.Equal(["c", "a", "b"], view.Store.State.Graph.Nodes.Select(n => n.Name));
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Pushed_up_on_the_right_into_a_group_it_takes_what_it_uses_in_with_it()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var group = Node.Create(Flow.Object, 1).WithName("parts").WithBlocks(Block.Of("nodes"));
        var size = Node.Create("value.number", 1, ("value", new Literal(new NumberValue(10, Dimension.Length)))).WithName("size");
        var plate = Node.Create("part.box", 1, ("length", new NodeReference(size.Id)), ("width", new NodeReference(size.Id)), ("height", new NodeReference(size.Id)))
            .WithName("plate");
        view.Store.Dispatch(s => Commands.Expand(s with { Graph = Graph.Of(group, size, plate) }, group.Id, true));
        await Settle(view);

        var row = Named(view, "Node3");
        var into = row.Bounds.Width - 40; // over the output column: into, not past
        // Right first (over the output column, so into rather than past), then up just past the give: in, and no
        // further (further up would push it out past the group's top).
        await Drag(view, window, At(window, row, 300, row.Bounds.Height / 2), At(window, row, into, row.Bounds.Height / 2 - 18),
            via: At(window, row, into, row.Bounds.Height / 2));
        var graph = view.Store.State.Graph;
        Assert.Equal([group.Id], graph.Nodes.Select(n => n.Id));
        Assert.Equal([size.Id, plate.Id], graph[group.Id].Blocks[0].Nodes.Select(n => n.Id));
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task An_open_group_is_pushed_into_at_its_bottom_wherever_the_pointer_is_and_a_collapsed_one_passed()
    {
        Node Number(string name) => Node.Create("value.number", 1, ("value", new Literal(new NumberValue(1, Dimension.Length)))).WithName(name);
        async Task<Graph> Push(bool open)
        {
            var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
            var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
            window.Show();
            var group = Node.Create(Flow.Object, 1).WithName("g").WithBlocks(Block.Of("nodes", Number("a"), Number("b")));
            view.Store.Dispatch(s => s with { Graph = Graph.Of(group, Number("c")), Expanded = open ? new HashSet<NodeId> { group.Id } : new HashSet<NodeId>() });
            await Settle(view);
            var row = Named(view, "Node2");
            var from = At(window, row, 300, row.Bounds.Height / 2);
            await Drag(view, window, from, from - new Avalonia.Point(0, open ? 20 : 40));
            var graph = view.Store.State.Graph;
            window.Close();
            return graph;
        }

        var opened = await Push(open: true);
        Assert.Equal(["a", "b", "c"], opened.Nodes[0].Blocks[0].Nodes.Select(n => n.Name)); // in, at the bottom
        var collapsed = await Push(open: false);
        Assert.Equal(["c", "g"], collapsed.Nodes.Select(n => n.Name)); // past it, on the left
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task While_dragging_what_it_uses_and_what_uses_it_are_highlighted()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var size = Number("size");
        var half = Node.Create("value.number", 1, ("value", new NodeReference(size.Id))).WithName("half");
        var other = Number("other");
        var plate = Node.Create("part.box", 1, ("length", new NodeReference(half.Id))).WithName("plate");
        var cut = Node.Create("op.cut", 1, ("shape", new NodeReference(plate.Id)), ("tool", new NodeReference(plate.Id))).WithName("cut");
        view.Store.Dispatch(s => s with { Graph = Graph.Of(size, half, other, plate, cut) });
        await Settle(view);
        Assert.Null(Named(view, "Node2").Tag);

        var row = Named(view, "Node4");
        var from = At(window, row, 300, row.Bounds.Height / 2);
        await Drag(view, window, from, from + new Avalonia.Point(0, 6), release: false);
        Assert.Equal(Tokens.Faint(Tokens.Uses), Named(view, "Node1").Tag); // through half
        Assert.Equal(Tokens.Tint(Tokens.Uses), Named(view, "Node2").Tag);
        Assert.Null(Named(view, "Node3").Tag);
        Assert.Equal(Tokens.Tint(Tokens.UsedBy), Named(view, "Node5").Tag);
        view.Graph.CancelDrag();
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, from, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.None);
        await Settle(view);
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task A_collapsed_group_opens_after_a_pause_on_the_right_stays_open_if_dropped_in_and_closes_again_if_not()
    {
        async Task<(Graph Graph, bool Open)> Push(bool backOut)
        {
            var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
            var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
            window.Show();
            var group = Node.Create(Flow.Object, 1).WithName("g").WithBlocks(Block.Of("nodes", Number("a")));
            view.Store.Dispatch(s => s with { Graph = Graph.Of(group, Number("c")) });
            await Settle(view);

            var row = Named(view, "Node2");
            var right = row.Bounds.Width - 40; // over the output column: into, not past
            var from = At(window, row, 300, row.Bounds.Height / 2);
            var side = At(window, row, right, row.Bounds.Height / 2);
            var none = Avalonia.Input.RawInputModifiers.None;
            Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, from, Avalonia.Input.MouseButton.Left, none);
            await Settle(view);
            await Move(view, window, from, side - new Avalonia.Point(0, 6));
            var up = side - new Avalonia.Point(0, 16);
            await Move(view, window, side - new Avalonia.Point(0, 6), up);
            for (var i = 0; i < 60 && !view.Graph.Dragging; i++)
            {
                await Settle(view);
            }

            await Task.Delay(500, TestContext.Current.CancellationToken); // the pause that opens it
            await Settle(view);
            Assert.Contains(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Avalonia.Controls.Control>(), c => c.Name == "Node1.nodes.1");

            var to = backOut ? side + new Avalonia.Point(0, 60) : up - new Avalonia.Point(0, 8);
            await Move(view, window, up, to);
            if (backOut)
            {
                // Closed again as soon as the push goes back past it, before letting go.
                Assert.DoesNotContain(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Avalonia.Controls.Control>(), c => c.Name == "Node1.nodes.1");
            }

            Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, to, Avalonia.Input.MouseButton.Left, none);
            await Settle(view);
            var result = (view.Store.State.Graph, view.Store.State.Expanded.Contains(group.Id));
            window.Close();
            return result;
        }

        var dropped = await Push(backOut: false);
        Assert.Equal(["a", "c"], dropped.Graph.Nodes[0].Blocks[0].Nodes.Select(n => n.Name));
        Assert.True(dropped.Open);
        var backed = await Push(backOut: true);
        Assert.Equal(["g", "c"], backed.Graph.Nodes.Select(n => n.Name));
        Assert.False(backed.Open);
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task A_graph_changed_while_dragging_isnt_overwritten_by_the_drop()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        view.Store.Dispatch(s => s with { Graph = Graph.Of(Number("a"), Number("b")) });
        await Settle(view);

        var b = Named(view, "Node2");
        var top = At(window, Named(view, "Node1"), 300, -20);
        await Drag(view, window, At(window, b, 300, b.Bounds.Height / 2), top, release: false);
        var first = view.Store.State.Graph.Nodes[0].Id;
        view.Store.Dispatch(s => Commands.Rename(s, first, "renamed")); // an assistant's edit, say
        await Settle(view);
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, top, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.None);
        await Settle(view);
        Assert.Equal(["renamed", "b"], view.Store.State.Graph.Nodes.Select(n => n.Name));
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Runs_show_a_rail_an_anchor_where_they_hang_from_the_start_and_fold_when_long_while_dragging()
    {
        Node Fillet() => Node.Create("op.fillet", 1, ("shape", Above.Instance), ("radius", new Literal(new NumberValue(1, Dimension.Length))));
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var first = Fillet(); // takes what the graph starts from: anchored
        var box = Node.Create("part.box", 1).WithName("box");
        view.Store.Dispatch(s => s with { Graph = Graph.Of(first, box, Fillet(), Fillet(), Fillet(), Fillet(), Fillet()) });
        await Settle(view);
        Assert.True(Has(view, "Anchor1"));
        Assert.True(Has(view, "Rail3"));
        Assert.False(Has(view, "More"));
        Assert.Contains("joined as the node above", LegendText(view));

        // Dragging the box: its run of six (the box and five fillets) folds to its first and last, around "4 more", and
        // the legend says what the tints mean while dragging.
        var row = Named(view, "Node2");
        var from = At(window, row, 300, row.Bounds.Height / 2);
        await Drag(view, window, from, from + new Avalonia.Point(0, 8), release: false);
        var more = Named(view, "More");
        Assert.Contains("4 more", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(more).OfType<Avalonia.Controls.TextBlock>().First().Text);
        Assert.Contains("in the way", LegendText(view));
        view.Graph.CancelDrag();
        await Settle(view);
        Assert.False(Has(view, "More"));
        Assert.DoesNotContain("in the way", LegendText(view));
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, from, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.None);
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task The_graph_scrolls_to_keep_two_free_rows_in_view_beyond_what_is_held()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 600, Content = view };
        window.Show();
        view.Store.Dispatch(s => s with { Graph = Graph.Of([.. Enumerable.Range(1, 40).Select(k => Number($"n{k}"))]) });
        await Settle(view);
        var scroll = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view.Graph).OfType<Avalonia.Controls.ScrollViewer>().First();
        scroll.Offset = new Avalonia.Vector(0, scroll.Extent.Height - scroll.Viewport.Height);
        await Settle(view);
        var offset = scroll.Offset.Y;

        // The first row wholly in view, below the band where the pointer alone would scroll: picked up and nudged up,
        // fewer than two rows above it are in view, so the graph scrolls.
        var row = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view.Graph).OfType<Avalonia.Controls.Border>()
            .Where(b => b.Name?.StartsWith("Node", StringComparison.Ordinal) == true)
            .First(b => Avalonia.VisualExtensions.TranslatePoint(b, default, scroll) is { Y: > 50 });
        var from = At(window, row, 300, row.Bounds.Height / 2);
        await Drag(view, window, from, from - new Avalonia.Point(0, 6), release: false);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        await Settle(view);
        Assert.True(scroll.Offset.Y < offset - 1, $"scrolled from {offset} to {scroll.Offset.Y}");
        view.Graph.CancelDrag();
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, from, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.None);
        await Settle(view);
        window.Close();
    }

    private static bool Has(Avalonia.Visual root, string name) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<Avalonia.Controls.Control>().Any(c => c.Name == name);

    private static string LegendText(Avalonia.Visual root) =>
        string.Join(" / ", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Named(root, "Legend")).OfType<Avalonia.Controls.TextBlock>().Select(t => t.Text));

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Shift_pressed_while_dragging_moves_it_alone_at_once_showing_what_would_change_and_asking_on_release()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var plate = Node.Create("part.box", 1).WithName("plate");
        var fillet = Node.Create("op.fillet", 1, ("shape", Above.Instance), ("radius", new Literal(new NumberValue(1, Dimension.Length))));
        var boss = Node.Create("part.cylinder", 1).WithName("boss");
        view.Store.Dispatch(s => s with { Graph = Graph.Of(plate, fillet, boss) });
        await Settle(view);

        var row = Named(view, "Node3");
        var from = At(window, row, 300, row.Bounds.Height / 2);
        var none = Avalonia.Input.RawInputModifiers.None;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, from, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        var up = from - new Avalonia.Point(0, 40);
        await Move(view, window, from, from - new Avalonia.Point(0, 6));

        // Shift down, without moving: alone from now on, and the legend says what amber means.
        Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Avalonia.Input.Key.LeftShift, Avalonia.Input.RawInputModifiers.Shift,
            Avalonia.Input.PhysicalKey.ShiftLeft, null);
        await Settle(view);
        Assert.Contains("will take a different input", LegendText(view));

        // Pushed up one place, alone: between the plate and its fillet, which now takes the boss (amber).
        for (var k = 1; k <= 20; k++)
        {
            var at = from - new Avalonia.Point(0, 6) + (up - from + new Avalonia.Point(0, 6)) * (k / 20.0);
            Avalonia.Headless.HeadlessWindowExtensions.MouseMove(window, at, Avalonia.Input.RawInputModifiers.LeftMouseButton | Avalonia.Input.RawInputModifiers.Shift);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        await Settle(view);
        var tinted = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view.Graph).OfType<Avalonia.Controls.Border>()
            .Where(b => Equals(b.Tag, Tokens.Tint(Tokens.Warning))).ToList();
        Assert.Single(tinted);
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, up, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.Shift);
        await Settle(view);
        Assert.Contains("Re-link?", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Avalonia.Controls.TextBlock>()
            .First(t => t.Name == "BannerText").Text);
        Assert.Equal(["plate", null, "boss"], view.Store.State.Graph.Nodes.Select(n => n.Name)); // not until asked
        Named(view, "BannerYes").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        await Settle(view);
        Assert.Equal(["plate", "boss", null], view.Store.State.Graph.Nodes.Select(n => n.Name));
        window.Close();
    }

    private static Node Number(string name) => Node.Create("value.number", 1, ("value", new Literal(new NumberValue(1, Dimension.Length)))).WithName(name);

    private static async Task Move(MainView view, Avalonia.Controls.Window window, Avalonia.Point from, Avalonia.Point to)
    {
        for (var k = 1; k <= 20; k++)
        {
            Avalonia.Headless.HeadlessWindowExtensions.MouseMove(window, from + (to - from) * (k / 20.0), Avalonia.Input.RawInputModifiers.LeftMouseButton);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        await Settle(view);
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Pushing_back_the_way_it_came_puts_what_it_collected_back_where_it_was()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var other = Number("other");
        var size = Number("size");
        var plate = Node.Create("part.box", 1, ("length", new NodeReference(size.Id))).WithName("plate");
        view.Store.Dispatch(s => s with { Graph = Graph.Of(other, size, plate) });
        await Settle(view);

        var row = Named(view, "Node3");
        var from = At(window, row, 300, row.Bounds.Height / 2);
        var none = Avalonia.Input.RawInputModifiers.None;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, from, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        var up = from - new Avalonia.Point(0, 40);
        await Move(view, window, from, up); // past other, collecting size: size, plate, other
        await Move(view, window, up, from + new Avalonia.Point(0, 4)); // and back
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, from + new Avalonia.Point(0, 4), Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        Assert.Equal("other size plate", string.Join(" ", view.Store.State.Graph.Nodes.Select(n => n.Name))); // size back where it was
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Letting_go_on_the_strip_at_the_left_edge_cancels()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        view.Store.Dispatch(s => s with { Graph = Graph.Of(Number("a"), Number("b"), Number("c")) });
        await Settle(view);

        var row = Named(view, "Node3");
        var from = At(window, row, 300, row.Bounds.Height / 2);
        var none = Avalonia.Input.RawInputModifiers.None;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, from, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        var up = from - new Avalonia.Point(0, 70);
        await Move(view, window, from, up);
        var strip = Named(view, "CancelStrip");
        Assert.True(strip.IsVisible);
        var edge = At(window, strip, 5, 0).WithY(up.Y);
        await Move(view, window, up, edge);
        Assert.Contains(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(strip).OfType<Avalonia.Controls.TextBlock>(),
            t => t.Text == "Release to cancel" && t.IsVisible);
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, edge, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        Assert.False(view.Graph.Dragging);
        Assert.False(strip.IsVisible);
        Assert.Equal(["a", "b", "c"], view.Store.State.Graph.Nodes.Select(n => n.Name));
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Esc_stops_a_push_and_nothing_moves()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        foreach (var name in new[] { "a", "b" })
        {
            view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "value.number"));
            view.Store.Dispatch(s => Commands.Rename(s, s.Selected!.Value, name));
        }

        await Settle(view);
        var b = Named(view, "Node2");
        var a = At(window, Named(view, "Node1"), 300, -20);
        await Drag(view, window, At(window, b, 300, b.Bounds.Height / 2), a, release: false);
        Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None,
            Avalonia.Input.PhysicalKey.Escape, null);
        await Settle(view);
        Assert.False(view.Graph.Dragging);
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, a, Avalonia.Input.MouseButton.Left,
            Avalonia.Input.RawInputModifiers.None);
        await Settle(view);
        Assert.Equal(["a", "b"], view.Store.State.Graph.Nodes.Select(n => n.Name));
        window.Close();
    }
}
