using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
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
    public void Keep_swaps_nodes_that_dont_depend_on_each_other()
    {
        var a = Number("a");
        var b = Number("b");
        var outcome = Moves.Step(State(a, b), b.Id, -1, MoveMode.Keep);
        Assert.True(outcome.Moved);
        Assert.Equal(["b", "a"], Order(outcome.State));
        Assert.Equal(b.Id, outcome.State.Selected);
        Assert.True(outcome.State.CanUndo); // one undo step
    }

    [Fact]
    public void Keep_stops_at_a_node_it_uses_saying_why_and_what_would_allow_it()
    {
        var a = Number("a");
        var box = Box("plate", new NodeReference(a.Id));
        var outcome = Moves.Step(State(a, box), box.Id, -1, MoveMode.Keep);
        Assert.False(outcome.Moved);
        Assert.Contains("uses a", outcome.Refused);
        Assert.Contains("Let go of Shift", outcome.Refused);
    }

    [Fact]
    public void Keep_stops_where_the_node_above_would_change()
    {
        // The fillet takes the plate as the node above: the boss can't come between them.
        var plate = Box("plate");
        var fillet = Fillet();
        var boss = Cylinder("boss");
        var outcome = Moves.Step(State(plate, fillet, boss), boss.Id, -1, MoveMode.Keep);
        Assert.False(outcome.Moved);
        Assert.Contains("takes the node above", outcome.Refused);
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
    public void A_drop_with_Keep_checks_where_the_node_ends_not_the_steps_between()
    {
        var a = Number("a");
        var b = Number("b");
        var c = Number("c");
        var s = State(a, b, c);
        var outcome = Moves.To(s, c.Id, 0, MoveMode.Keep);
        Assert.Equal(["c", "a", "b"], Order(outcome.State));
        Assert.Single(outcome.State.History.Undo); // one undo step

        // Dropped first, the boss leaves its move behind, which would take the fillet as the node above instead.
        var plate = Box("plate");
        var fillet = Fillet();
        var boss = Cylinder("boss");
        var raised = Move();
        var refused = Moves.To(State(plate, fillet, boss, raised), boss.Id, 0, MoveMode.Keep);
        Assert.False(refused.Moved);
        Assert.Contains("without changing what node 4 uses", refused.Refused);

        // Without anything joined to it, the same drop keeps the graph and is allowed.
        Assert.True(Moves.To(State(plate, fillet, boss), boss.Id, 0, MoveMode.Keep).Moved);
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
        var outcome = Moves.Step(State(a), a.Id, -1, MoveMode.Keep);
        Assert.Contains("already first", outcome.Refused);
    }
}

/// <summary>Moving nodes through the keys: a refusal shown, re-linking asked about first, "Don't ask again" kept.</summary>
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
    public async Task Alt_up_carries_Shift_refuses_saying_why_and_Ctrl_asks_before_re_linking_unless_told_not_to()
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
        var ctrl = Avalonia.Input.RawInputModifiers.Control;
        if (OperatingSystem.IsMacOS())
        {
            ctrl = Avalonia.Input.RawInputModifiers.Meta; // Cmd, as the platform's command key
        }

        // Alone (Shift), it can't pass the fillet, which would take it as the node above.
        Press(window, Avalonia.Input.Key.Up, Avalonia.Input.RawInputModifiers.Alt | Avalonia.Input.RawInputModifiers.Shift);
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[2].Id); // not moved
        Assert.Contains("takes the node above", Find<Avalonia.Controls.TextBlock>(view, "BannerText").Text);

        // Plain Alt carries: it passes the box and its fillet together, and back again.
        Press(window, Avalonia.Input.Key.Up, Avalonia.Input.RawInputModifiers.Alt);
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[0].Id);
        Press(window, Avalonia.Input.Key.Down, Avalonia.Input.RawInputModifiers.Alt);
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[2].Id);

        Press(window, Avalonia.Input.Key.Up, Avalonia.Input.RawInputModifiers.Alt | ctrl);
        await Settle(view);
        Assert.Contains("Re-link?", Find<Avalonia.Controls.TextBlock>(view, "BannerText").Text);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[2].Id); // not until asked
        Find<Avalonia.Controls.CheckBox>(view, "BannerDontAsk").IsChecked = true;
        Find<Avalonia.Controls.Button>(view, "BannerYes").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[1].Id);

        // Not asked again: the next re-link happens straight away.
        Press(window, Avalonia.Input.Key.Down, Avalonia.Input.RawInputModifiers.Alt | ctrl);
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[2].Id);

        view.AskAgain();
        Press(window, Avalonia.Input.Key.Up, Avalonia.Input.RawInputModifiers.Alt | ctrl);
        await Settle(view);
        Assert.Contains("Re-link?", Find<Avalonia.Controls.TextBlock>(view, "BannerText").Text);
        window.Close();
    }
}

/// <summary>Dragging a node in the graph panel: the place marked while dragging, the move made on release.</summary>
public sealed class DragUiTests
{
    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Dragging_a_node_marks_where_it_will_land_and_moves_it_there()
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

        for (var i = 0; i < 50 && !view.Store.Idle.IsCompleted; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Avalonia.Controls.Border Node(string name) =>
            Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Avalonia.Controls.Border>().First(b => b.Name == name);
        Avalonia.Point Middle(string name)
        {
            var b = Node(name);
            return Avalonia.VisualExtensions.TranslatePoint(b, new Avalonia.Point(b.Bounds.Width / 2, b.Bounds.Height / 2), window)!.Value;
        }

        var from = Middle("Node3");
        var to = Middle("Node1") - new Avalonia.Point(0, Node("Node1").Bounds.Height / 2 - 2); // just inside its top
        var none = Avalonia.Input.RawInputModifiers.None;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, from, Avalonia.Input.MouseButton.Left, none);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Avalonia.Headless.HeadlessWindowExtensions.MouseMove(window, to, Avalonia.Input.RawInputModifiers.LeftMouseButton);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("drop", Node("Node1").Tag); // marked: it would take node 1's place

        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, to, Avalonia.Input.MouseButton.Left, none);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(["c", "a", "b"], view.Store.State.Graph.Nodes.Select(n => n.Name));
        Assert.Null(Node("Node1").Tag); // the mark is gone
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Dragged_onto_a_groups_start_a_node_goes_in_carrying_what_it_uses()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var group = Node.Create(Flow.Object, 1).WithName("parts").WithBlocks(Block.Of("properties"));
        var size = Node.Create("value.number", 1, ("value", new Literal(new NumberValue(10, Dimension.Length))))
            .WithName("size");
        var plate = Node.Create("part.box", 1, ("length", new NodeReference(size.Id)), ("width", new NodeReference(size.Id)), ("height", new NodeReference(size.Id)))
            .WithName("plate");
        view.Store.Dispatch(s => Commands.Expand(s with { Graph = Graph.Of(group, size, plate) }, group.Id, true));
        for (var i = 0; i < 50 && !view.Store.Idle.IsCompleted; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Avalonia.Controls.Control Named(string name) =>
            Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Avalonia.Controls.Control>().First(b => b.Name == name);
        Avalonia.Point At(Avalonia.Controls.Control c, double y) => Avalonia.VisualExtensions.TranslatePoint(c, new Avalonia.Point(c.Bounds.Width / 2, y), window)!.Value;

        var from = At(Named("Node3"), Named("Node3").Bounds.Height / 2);
        var to = At(Named("Block1.properties"), 1); // the top of the group's block: its start
        var none = Avalonia.Input.RawInputModifiers.None;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, from, Avalonia.Input.MouseButton.Left, none);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Avalonia.Headless.HeadlessWindowExtensions.MouseMove(window, new Avalonia.Point(from.X, to.Y), Avalonia.Input.RawInputModifiers.LeftMouseButton);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, new Avalonia.Point(from.X, to.Y), Avalonia.Input.MouseButton.Left, none);
        for (var i = 0; i < 20; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        var graph = view.Store.State.Graph;
        Assert.Equal([group.Id], graph.Nodes.Select(n => n.Id));
        Assert.Equal([size.Id, plate.Id], graph[group.Id].Blocks[0].Nodes.Select(n => n.Id)); // size came too
        window.Close();
    }
}
