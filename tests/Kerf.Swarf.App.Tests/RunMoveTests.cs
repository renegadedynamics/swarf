using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A run moves whole (owner, 20 November 2026; D2 of docs/format-4.md): a plain move of a node in a run, the nodes each
/// working on the one before that the list joins by its rail, takes the whole run, head and tail, as one block in its
/// order. Still no input changes; what the order requires is carried up or pushed down as for one node. Shift splices the
/// one node out on its own, as before; the assistants' move stays a move of the one node it names.
/// </summary>
public sealed class RunMoveTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Make(string op, string? name, params (string, Argument)[] arguments)
    {
        var node = Node.Create(op, 1, arguments);
        return name is null ? node : node.WithName(name);
    }

    private static Node Box(string name, Argument? length = null) => Make("part.box", name, ("length", length ?? Mm(20)), ("width", Mm(20)), ("height", Mm(5)));

    private static Node Fillet(string name, Node of) => Make("op.fillet", name, ("edges", Sel.Edges(new NodeReference(of.Id), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(1)));

    private static Node Number(string name) => Make("value.number", name, ("value", Mm(10)));

    private static Node Cut(string name, Node target) => Make("op.cut", name, ("target", new NodeReference(target.Id)), ("tool", Mm(1)));

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Group, 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    private static AppState State(params Node[] nodes) => AppState.Empty with { Graph = Graph.Of(nodes) };

    private static string Order(IEnumerable<Node> nodes) => string.Join(" ", nodes.Select(n => n.Name ?? n.Operation));

    private static string Order(AppState s) => Order(s.Graph.Nodes);

    /// <summary>A plate, rounded, then rounded again: a run of three, and a box after it that has nothing to do with it.</summary>
    private static (Node Plate, Node Eased, Node Softened, Node Boss) Run3()
    {
        var plate = Box("plate");
        var eased = Fillet("eased", plate);
        var softened = Fillet("softened", eased);
        return (plate, eased, softened, Box("boss"));
    }

    [Fact]
    public void Moved_by_its_middle_its_head_or_its_tail_a_run_goes_down_whole_and_comes_back_up_whole()
    {
        var (plate, eased, softened, boss) = Run3();
        var s = State(plate, eased, softened, boss);
        Assert.Equal([plate.Id, eased.Id, softened.Id], Moves.Run(s.Graph, eased.Id));

        foreach (var held in new[] { plate, eased, softened })
        {
            var down = Moves.Step(s, held.Id, 1, MoveMode.Run);
            Assert.True(down.Moved, down.Refused);
            Assert.Equal("boss plate eased softened", Order(down.State));
            Assert.Empty(References.InputsChanged(s.Graph, down.State.Graph));
            Assert.Equal(held.Id, down.State.Selected);
            Assert.Single(down.State.History.Undo); // one undo step
            Assert.Same(s.Graph, Commands.Undo(down.State).Graph);
            Assert.Same(down.State.Graph, Commands.Redo(Commands.Undo(down.State)).Graph);

            var up = Moves.Step(down.State, held.Id, -1, MoveMode.Run);
            Assert.True(up.Moved, up.Refused);
            Assert.Equal("plate eased softened boss", Order(up.State));
        }
    }

    [Fact]
    public void After_a_run_moves_it_says_how_many_nodes_moved_and_how_to_move_one_alone()
    {
        var (plate, eased, softened, boss) = Run3();
        var s = State(plate, eased, softened, boss);
        var down = Moves.Step(s, eased.Id, 1, MoveMode.Run);
        Assert.Equal("Moved 3 nodes, the whole run eased is in: plate, eased, softened. To move eased without its run: " +
                     "Ctrl+Shift with the arrows or as you drag moves it as it is; Shift splices it.", down.Note);
        Assert.Equal([plate.Id, softened.Id], down.Carried);

        // A box can't be spliced, so that isn't offered for it, though it can go as it is; and one node alone says nothing.
        Assert.Equal("Moved 3 nodes, the whole run plate is in: plate, eased, softened. To move plate without its run: " +
                     "Ctrl+Shift with the arrows or as you drag moves it as it is.", Moves.Step(s, plate.Id, 1, MoveMode.Run).Note);
        Assert.Null(Moves.Step(down.State, boss.Id, 1, MoveMode.Run).Note);
    }

    [Fact]
    public void A_run_dropped_at_a_place_lands_whole_with_the_node_held_where_it_was_let_go()
    {
        var (plate, eased, softened, boss) = Run3();
        var other = Box("other");
        var s = State(boss, other, plate, eased, softened);

        // The fillet held, dropped first: the run goes up whole, its head at the top.
        var outcome = Moves.To(s, eased.Id, 0, MoveMode.Run);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal("plate eased softened boss other", Order(outcome.State));

        // Dropped among the others by a slot, as a drag lets go: the run lands before the node at the slot.
        var slotted = Moves.Into(s, softened.Id, new Slot(null, null, 1), MoveMode.Run);
        Assert.True(slotted.Moved, slotted.Refused);
        Assert.Equal("boss plate eased softened other", Order(slotted.State));
        Assert.Empty(References.InputsChanged(s.Graph, slotted.State.Graph));
    }

    [Fact]
    public void A_run_carries_up_what_it_uses_and_pushes_down_what_uses_it()
    {
        // Up past other, which it doesn't use, carrying size, which its head does.
        var other = Number("other");
        var size = Number("size");
        var plate = Box("plate", new NodeReference(size.Id));
        var eased = Fillet("eased", plate);
        var s = State(other, size, plate, eased);
        var up = Moves.Step(s, eased.Id, -1, MoveMode.Run);
        Assert.True(up.Moved, up.Refused);
        Assert.Equal("size plate eased other", Order(up.State));
        Assert.Contains(size.Id, up.Carried);
        Assert.StartsWith("Moved 3 nodes: the run eased is in (plate, eased) and, with it, size.", up.Note);
        Assert.Empty(References.InputsChanged(s.Graph, up.State.Graph));

        // Down past boss, pushing the cut that uses its head, though the cut isn't in the run.
        var p = Box("plate");
        var e = Fillet("eased", p);
        var cut = Cut("cut", p); // uses the plate, not the fillet before it: not joined, so not in the run
        var boss = Box("boss");
        var t = State(p, e, cut, boss);
        Assert.Equal([p.Id, e.Id], Moves.Run(t.Graph, e.Id));
        var down = Moves.Step(t, p.Id, 1, MoveMode.Run);
        Assert.True(down.Moved, down.Refused);
        Assert.Equal("boss plate eased cut", Order(down.State));
        Assert.Empty(References.InputsChanged(t.Graph, down.State.Graph));
    }

    [Fact]
    public void A_run_that_cant_go_further_says_so_naming_its_run()
    {
        var (plate, eased, softened, _) = Run3();
        var s = State(plate, eased, softened);
        Assert.Equal("Eased and its run are already first in their block.", Moves.Step(s, eased.Id, -1, MoveMode.Run).Refused);
        Assert.Equal("Eased and its run are already last in their block.", Moves.Step(s, eased.Id, 1, MoveMode.Run).Refused);

        var size = Number("size");
        var sized = Box("sized", new NodeReference(size.Id));
        var round = Fillet("round", sized);
        var refused = Moves.Step(State(size, sized, round), round.Id, -1, MoveMode.Run);
        Assert.Equal("Round and its run are as high as what they use lets them go.", refused.Refused);
    }

    [Fact]
    public void A_run_is_what_the_rail_joins_so_a_number_between_breaks_it_and_a_second_user_further_down_isnt_in_it()
    {
        // A number between the plate and its fillet: the rail stops there, so the fillet is a run of its own.
        var plate = Box("plate");
        var gap = Number("gap");
        var eased = Fillet("eased", plate);
        var boss = Box("boss");
        var s = State(plate, gap, eased, boss);
        Assert.Equal([eased.Id], Moves.Run(s.Graph, eased.Id));
        var down = Moves.Step(s, eased.Id, 1, MoveMode.Run);
        Assert.Equal("plate gap boss eased", Order(down.State));
        Assert.Null(down.Note);

        // Two nodes using the plate: the first joined to it, the second not (it works on the plate, not the node before).
        var p = Box("plate");
        var first = Fillet("first", p);
        var second = Fillet("second", p);
        var forked = State(p, first, second);
        Assert.Equal([p.Id, first.Id], Moves.Run(forked.Graph, first.Id));
        Assert.Equal([second.Id], Moves.Run(forked.Graph, second.Id));

        // An Edges node of the plate, and a fillet of those edges: joined by the rail, so one run, and it moves whole.
        var q = Box("plate");
        var top = Make(BuiltIn.SelectEdges, "top", ("select", Sel.Edges(new NodeReference(q.Id), ".GroupBy(Axis.Z).Last()")));
        var rounded = Make("op.fillet", "rounded", ("edges", new NodeReference(top.Id)), ("radius", Mm(1)));
        var named = State(q, top, rounded, Box("boss"));
        Assert.Equal([q.Id, top.Id, rounded.Id], Moves.Run(named.Graph, top.Id));
        Assert.Equal("boss plate top rounded", Order(Moves.Step(named, top.Id, 1, MoveMode.Run).State));
    }

    [Fact]
    public void A_run_goes_into_a_group_whole_and_out_again_whole()
    {
        var (plate, eased, softened, _) = Run3();
        var group = Group("parts");
        var s = State(group, plate, eased, softened);

        var inside = Moves.Into(s, eased.Id, new Slot(group.Id, "nodes", 0), MoveMode.Run);
        Assert.True(inside.Moved, inside.Refused);
        Assert.Equal("plate eased softened", Order(inside.State.Graph[group.Id].Blocks[0].Nodes));
        Assert.Equal("parts", Order(inside.State));
        Assert.Empty(References.InputsChanged(s.Graph, inside.State.Graph));
        Assert.NotNull(inside.Question); // the group's shape changes: asked

        // The whole of the group's block, out again whole, by its tail.
        Assert.Equal([plate.Id, eased.Id, softened.Id], Moves.Run(inside.State.Graph, softened.Id));
        var outside = Moves.Out(inside.State, softened.Id, MoveMode.Run);
        Assert.True(outside.Moved, outside.Refused);
        Assert.Equal("parts plate eased softened", Order(outside.State));
        Assert.Empty(outside.State.Graph[group.Id].Blocks[0].Nodes);

        // Alt+Right takes it into the block above its head, not above the node held.
        var again = Moves.In(outside.State, softened.Id, MoveMode.Run);
        Assert.True(again.Moved, again.Refused);
        Assert.Equal("plate eased softened", Order(again.State.Graph[group.Id].Blocks[0].Nodes));
    }

    [Fact]
    public void A_run_goes_into_a_loop_and_an_if_whole_and_out_again()
    {
        var plate = Box("plate");
        var loop = Node.Create(Flow.Repeat, 1, ("from", new NodeReference(plate.Id))).WithName("drill").WithBlocks(Block.Of("body"));
        var test = Node.Create(Flow.If, 1, ("from", new NodeReference(plate.Id))).WithName("test").WithBlocks(Block.Of("then"), Block.Of("else"));
        var boss = Box("boss");
        var eased = Fillet("eased", boss);
        var s = State(plate, loop, test, boss, eased);

        foreach (var (owner, block) in new[] { (loop.Id, "body"), (test.Id, "then") })
        {
            var inside = Moves.Into(s, eased.Id, new Slot(owner, block, 0), MoveMode.Run);
            Assert.True(inside.Moved, inside.Refused);
            Assert.Equal("boss eased", Order(inside.State.Graph[owner].Block(block)!.Nodes));
            Assert.Empty(References.InputsChanged(s.Graph, inside.State.Graph));
            Assert.NotNull(inside.Question); // what the block gives changes: asked

            // Out by its head: the whole block's run comes out after its owner.
            var outside = Moves.Out(inside.State, boss.Id, MoveMode.Run);
            Assert.True(outside.Moved, outside.Refused);
            Assert.Empty(outside.State.Graph[owner].Block(block)!.Nodes);
            var order = outside.State.Graph.Nodes.Select(n => n.Id).ToList();
            Assert.Equal(order.IndexOf(owner) + 1, order.IndexOf(boss.Id));
            Assert.Equal(order.IndexOf(boss.Id) + 1, order.IndexOf(eased.Id));
        }
    }

    [Fact]
    public void A_run_inside_a_block_is_the_blocks_own_and_never_takes_the_node_holding_it()
    {
        // The fillet in the if's branch works on what the if works on: anchored to the block's start, but the if is not in
        // its run, and the run is the branch's whole block.
        var plate = Box("plate");
        var test = Node.Create(Flow.If, 1, ("from", new NodeReference(plate.Id))).WithName("test");
        var eased = Fillet("eased", test);
        var softened = Fillet("softened", eased);
        var other = Number("other");
        test = test.WithBlocks(Block.Of("then", eased, softened, other), Block.Of("else"));
        var s = State(plate, test);
        Assert.Equal([eased.Id, softened.Id], Moves.Run(s.Graph, softened.Id));
        var down = Moves.Step(s, eased.Id, 1, MoveMode.Run);
        Assert.True(down.Moved, down.Refused);
        Assert.Equal("other eased softened", Order(down.State.Graph[test.Id].Block("then")!.Nodes));
        Assert.Equal("plate test", Order(down.State));
        Assert.Empty(References.InputsChanged(s.Graph, down.State.Graph));
    }

    [Fact]
    public void Spliced_one_node_comes_out_of_its_run_on_its_own_and_the_rest_stays()
    {
        var (plate, eased, softened, boss) = Run3();
        var s = State(plate, eased, softened, boss);
        var spliced = Moves.Step(s, eased.Id, 1, MoveMode.Splice);
        Assert.True(spliced.Moved, spliced.Refused);
        Assert.Equal("plate softened eased boss", Order(spliced.State));
        Assert.Equal("Splice eased? eased will round softened; softened will round plate.", spliced.Question);
    }

    [Fact]
    public void A_drop_of_a_run_is_checked_and_said_as_a_step_is()
    {
        var (plate, eased, softened, boss) = Run3();
        var s = State(plate, eased, softened, boss);
        var preview = Moves.Step(s, eased.Id, 1, MoveMode.Run).State.Graph;
        var dropped = Moves.Dropped(s, eased.Id, preview, MoveMode.Run, [plate.Id, eased.Id, softened.Id]);
        Assert.True(dropped.Moved, dropped.Refused);
        Assert.Same(preview, dropped.State.Graph);
        Assert.StartsWith("Moved 3 nodes, the whole run eased is in", dropped.Note);
    }

    /// <summary>Two runs, a plate rounded and a boss rounded twice: <c>a a1 b b1 b2</c>.</summary>
    private static (Node A, Node A1, Node B, Node B1, Node B2) TwoRuns()
    {
        var a = Box("a");
        var a1 = Fillet("a1", a);
        var b = Box("b");
        var b1 = Fillet("b1", b);
        return (a, a1, b, b1, Fillet("b2", b1));
    }

    [Fact]
    public void One_step_passes_the_whole_of_a_run_in_the_way_so_no_step_leaves_it_split()
    {
        // The review of #186: one Alt+Down on a gave b a a1 b1 b2, b's rail broken until the next step.
        var (a, a1, b, b1, b2) = TwoRuns();
        var s = State(a, a1, b, b1, b2);
        var down = Moves.Step(s, a.Id, 1, MoveMode.Run);
        Assert.True(down.Moved, down.Refused);
        Assert.Equal("b b1 b2 a a1", Order(down.State));
        Assert.Empty(References.InputsChanged(s.Graph, down.State.Graph));
        Assert.Equal([b.Id, b1.Id, b2.Id], Moves.Run(down.State.Graph, b1.Id));

        var up = Moves.Step(down.State, a1.Id, -1, MoveMode.Run);
        Assert.True(up.Moved, up.Refused);
        Assert.Equal("a a1 b b1 b2", Order(up.State));
    }

    [Fact]
    public void A_run_of_one_passes_a_whole_run_too()
    {
        // Alt+Up on the boss gave plate eased boss softened: the boss alone split the run above it.
        var (plate, eased, softened, boss) = Run3();
        var s = State(plate, eased, softened, boss);
        var up = Moves.Step(s, boss.Id, -1, MoveMode.Run);
        Assert.True(up.Moved, up.Refused);
        Assert.Equal("boss plate eased softened", Order(up.State));
        Assert.Null(up.Note); // only the boss was held, and nothing came with it
        Assert.Empty(References.InputsChanged(s.Graph, up.State.Graph));

        // The assistants' move, the node alone as it is, still goes one node at a time.
        Assert.Equal("plate eased boss softened", Order(Moves.Step(s, boss.Id, -1, MoveMode.Carry).State));
    }

    [Fact]
    public void Dropped_in_the_middle_of_another_run_a_run_goes_past_the_whole_of_it()
    {
        var (a, a1, b, b1, b2) = TwoRuns();
        var s = State(a, a1, b, b1, b2);
        // Let go between b and b1: no place in b's run is a place to land, so a's run goes past it.
        var dropped = Moves.Into(s, a.Id, new Slot(null, null, 3), MoveMode.Run);
        Assert.True(dropped.Moved, dropped.Refused);
        Assert.Equal("b b1 b2 a a1", Order(dropped.State));
        Assert.Empty(References.InputsChanged(s.Graph, dropped.State.Graph));
    }

    [Fact]
    public void A_run_passing_a_run_it_partly_depends_on_passes_only_what_it_doesnt_need()
    {
        // The cut's target is the plate, its tool the cutter: cutter, cut is a run, and it needs the plate above it, so
        // it can't pass the plate's run whole. It passes the one step it doesn't need, as a node alone would.
        var plate = Box("plate");
        var eased = Fillet("eased", plate);
        var cutter = Box("cutter");
        var cut = Make("op.cut", "cut", ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(cutter.Id)));
        var s = State(plate, eased, cutter, cut);
        Assert.Equal([plate.Id, eased.Id], Moves.Run(s.Graph, plate.Id));
        Assert.Equal([cutter.Id, cut.Id], Moves.Run(s.Graph, cut.Id));

        var up = Moves.Step(s, cut.Id, -1, MoveMode.Run);
        Assert.True(up.Moved, up.Refused);
        Assert.Equal("plate cutter cut eased", Order(up.State));
        Assert.Empty(References.InputsChanged(s.Graph, up.State.Graph));
        Assert.Equal("Cut and its run are as high as what they use lets them go.", Moves.Step(up.State, cut.Id, -1, MoveMode.Run).Refused);
    }

    [Fact]
    public void A_drop_names_what_it_carried_as_a_step_does()
    {
        // The cut works on the plate, a fork: not in the run, but pushed down with it.
        var plate = Box("plate");
        var eased = Fillet("eased", plate);
        var cut = Cut("cut", plate);
        var boss = Box("boss");
        var s = State(plate, eased, cut, boss);
        var step = Moves.Step(s, eased.Id, 1, MoveMode.Run);
        Assert.StartsWith("Moved 3 nodes: the run eased is in (plate, eased) and, with it, cut.", step.Note);

        var dropped = Moves.Dropped(s, eased.Id, step.State.Graph, MoveMode.Run, [plate.Id, eased.Id]);
        Assert.True(dropped.Moved, dropped.Refused);
        Assert.Equal(step.Note, dropped.Note);
        Assert.Equal(step.Carried, dropped.Carried);
    }

    [Fact]
    public void The_question_before_a_run_moves_names_the_run_and_how_many_nodes_it_is()
    {
        var plate = Box("plate");
        var eased = Fillet("eased", plate);
        var group = Group("parts");
        var s = State(group, plate, eased);
        var inside = Moves.In(s, eased.Id, MoveMode.Run);
        Assert.True(inside.Moved, inside.Refused);
        Assert.Equal("Move 2 nodes, the whole run eased is in (plate, eased)? parts's shape will be eased instead.", inside.Question);

        // The node alone is still asked about as itself.
        var boss = Box("boss");
        Assert.Equal("Move boss? parts's shape will be boss instead.", Moves.In(State(group, boss), boss.Id, MoveMode.Run).Question);
    }

    [Fact]
    public async Task The_assistants_move_moves_the_one_node_it_names_and_says_what_came_with_it()
    {
        var (plate, eased, softened, boss) = Run3();
        var w = new Assist.FileWorkspace(Graph.Of(plate, eased, softened, boss));
        var tools = new Assist.AssistantTools(w);
        var reply = await tools.Move("eased", "down", TestContext.Current.CancellationToken);

        // Down, the fillet pushes what uses it; the plate it works on stays: the one node it named, and what the order needs.
        Assert.Equal("plate boss eased softened", Order(w.State));
        var said = reply.Split('\n').Single(l => l.StartsWith("No input changed.", StringComparison.Ordinal));
        Assert.Contains("Moved with it: ", said);
        Assert.Contains("(softened)", said);
        Assert.DoesNotContain("(plate)", said);
    }
}

/// <summary>A run held by the keys and by a drag in the app (owner, 20 November 2026): Alt+arrows and a drag take the
/// whole run, the drag lifting every row of it; Shift lifts the one row, to splice it.</summary>
public sealed class RunMoveUiTests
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

    private static Avalonia.Point At(Avalonia.Controls.Window window, Avalonia.Controls.Control c, double x, double y) =>
        Avalonia.VisualExtensions.TranslatePoint(c, new Avalonia.Point(x, y), window)!.Value;

    private static async Task Move(MainView view, Avalonia.Controls.Window window, Avalonia.Point from, Avalonia.Point to,
        Avalonia.Input.RawInputModifiers keys = Avalonia.Input.RawInputModifiers.None)
    {
        for (var k = 1; k <= 20; k++)
        {
            Avalonia.Headless.HeadlessWindowExtensions.MouseMove(window, from + (to - from) * (k / 20.0), Avalonia.Input.RawInputModifiers.LeftMouseButton | keys);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        await Settle(view);
    }

    private static string LegendText(Avalonia.Visual root) =>
        string.Join(" / ", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Named(root, "Legend")).OfType<Avalonia.Controls.TextBlock>().Select(t => t.Text));

    // The rows lifted while dragging: those drawn above the rest.
    private static string[] Lifted(MainView view) =>
    [
        .. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view.Graph).OfType<Avalonia.Controls.Border>()
            .Where(b => b.Name?.StartsWith("Node", StringComparison.Ordinal) == true && b.ZIndex == 10).Select(b => b.Name!).Order(),
    ];

    private static Node Fillet(string name, Node of) =>
        Node.Create("op.fillet", 1, ("edges", Sel.Edges(new NodeReference(of.Id), ".GroupBy(Axis.Z).Last()")), ("radius", new Literal(new NumberValue(1, Dimension.Length)))).WithName(name);

    private static (MainView View, Avalonia.Controls.Window Window) Open(params Node[] nodes)
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        view.Store.Dispatch(s => s with { Graph = Graph.Of(nodes) });
        return (view, window);
    }

    private static string Order(MainView view) => string.Join(" ", view.Store.State.Graph.Nodes.Select(n => n.Name));

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Alt_down_and_up_take_the_whole_run_saying_how_many_moved_and_undo_is_one_step()
    {
        var plate = Node.Create("part.box", 1).WithName("plate");
        var eased = Fillet("eased", plate);
        var softened = Fillet("softened", eased);
        var boss = Node.Create("part.box", 1).WithName("boss");
        var (view, window) = Open(plate, eased, softened, boss);
        view.Store.Dispatch(s => Commands.Select(s, eased.Id));
        await Settle(view);
        var alt = Avalonia.Input.RawInputModifiers.Alt;

        Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Avalonia.Input.Key.Down, alt, Avalonia.Input.PhysicalKey.ArrowDown, null);
        await Settle(view);
        Assert.Equal("boss plate eased softened", Order(view));
        Assert.StartsWith("Moved 3 nodes, the whole run eased is in", ((Avalonia.Controls.TextBlock)Named(view, "BannerText")).Text);

        Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Avalonia.Input.Key.Up, alt, Avalonia.Input.PhysicalKey.ArrowUp, null);
        await Settle(view);
        Assert.Equal("plate eased softened boss", Order(view));

        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Equal("boss plate eased softened", Order(view));
        view.Store.Dispatch(Commands.Redo);
        await Settle(view);
        Assert.Equal("plate eased softened boss", Order(view));
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Dragged_by_its_middle_the_whole_run_lifts_and_goes_and_Shift_lifts_the_one_row_to_splice_it()
    {
        var plate = Node.Create("part.box", 1).WithName("plate");
        var eased = Fillet("eased", plate);
        var softened = Fillet("softened", eased);
        var boss = Node.Create("part.box", 1).WithName("boss");
        var (view, window) = Open(plate, eased, softened, boss);
        await Settle(view);

        var row = Named(view, "Node2");
        var from = At(window, row, 300, row.Bounds.Height / 2);
        var none = Avalonia.Input.RawInputModifiers.None;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, from, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        await Move(view, window, from, from + new Avalonia.Point(0, 6));

        // Held by its middle: the whole run is lifted, and the legend says so and how to take the one row.
        Assert.Equal(["Node1", "Node2", "Node3"], Lifted(view));
        Assert.Contains(Ui.Keys("holding the whole run of 3: Ctrl+Shift for this node alone, as it is; Shift for it alone, spliced"), LegendText(view));

        // Shift: only the row held is lifted.
        Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Avalonia.Input.Key.LeftShift, Avalonia.Input.RawInputModifiers.Shift, Avalonia.Input.PhysicalKey.ShiftLeft, null);
        await Settle(view);
        Assert.Equal(["Node2"], Lifted(view));
        Assert.Contains("holding this node alone, spliced", LegendText(view));

        // Let go of Shift, and push it down past the boss: the whole run goes.
        Avalonia.Headless.HeadlessWindowExtensions.KeyRelease(window, Avalonia.Input.Key.LeftShift, none, Avalonia.Input.PhysicalKey.ShiftLeft, null);
        await Settle(view);
        Assert.Equal(["Node1", "Node2", "Node3"], Lifted(view));
        var down = from + new Avalonia.Point(0, 45);
        await Move(view, window, from + new Avalonia.Point(0, 6), down);
        Assert.Equal(["Node2", "Node3", "Node4"], Lifted(view)); // the preview: the run below the boss
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, down, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        Assert.Equal("boss plate eased softened", Order(view));
        Assert.Empty(References.InputsChanged(Graph.Of(plate, eased, softened, boss), view.Store.State.Graph));
        Assert.StartsWith("Moved 3 nodes", ((Avalonia.Controls.TextBlock)Named(view, "BannerText")).Text);

        // One undo step for the drop.
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Equal("plate eased softened boss", Order(view));
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Dragged_across_another_run_a_run_passes_the_whole_of_it_and_never_shows_it_split()
    {
        var a = Node.Create("part.box", 1).WithName("a");
        var a1 = Fillet("a1", a);
        var b = Node.Create("part.box", 1).WithName("b");
        var b1 = Fillet("b1", b);
        var b2 = Fillet("b2", b1);
        var (view, window) = Open(a, a1, b, b1, b2);
        await Settle(view);

        var row = Named(view, "Node1");
        var from = At(window, row, 300, row.Bounds.Height / 2);
        var none = Avalonia.Input.RawInputModifiers.None;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, from, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);

        // Down a little at a time: every preview on the way keeps b's run whole.
        var orders = new HashSet<string>();
        for (var k = 1; k <= 12; k++)
        {
            await Move(view, window, from + new Avalonia.Point(0, 10 * (k - 1)), from + new Avalonia.Point(0, 10 * k));
            orders.Add(Order(view.Graph.Previewing!));
        }

        Assert.Contains("b b1 b2 a a1", orders);
        Assert.All(orders, o => Assert.Contains(o, new[] { "a a1 b b1 b2", "b b1 b2 a a1" }));
        var down = from + new Avalonia.Point(0, 120);
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, down, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        Assert.Equal("b b1 b2 a a1", Order(view));
        Assert.Empty(References.InputsChanged(Graph.Of(a, a1, b, b1, b2), view.Store.State.Graph));
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Held_by_its_tail_and_refused_what_turns_red_is_what_is_in_the_way_not_the_runs_own_head()
    {
        // The plate's length is size: the run plate, eased can't go above it. Dragged up by eased, size is in the way.
        var size = Node.Create("value.number", 1, ("value", new Literal(new NumberValue(10, Dimension.Length)))).WithName("size");
        var plate = Node.Create("part.box", 1, ("length", new NodeReference(size.Id))).WithName("plate");
        var eased = Fillet("eased", plate);
        var (view, window) = Open(size, plate, eased);
        await Settle(view);

        var row = Named(view, "Node3");
        var from = At(window, row, 300, row.Bounds.Height / 2);
        var none = Avalonia.Input.RawInputModifiers.None;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, from, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        await Move(view, window, from, from - new Avalonia.Point(0, 20));

        Assert.Equal(["Node2", "Node3"], Lifted(view));
        Assert.Equal(Tokens.Tint(Tokens.Error), Named(view, "Node1").Tag);
        Assert.True(Named(view, "PushHint").IsVisible);
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, from - new Avalonia.Point(0, 20), Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        Assert.Equal("size plate eased", Order(view));
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Ctrl_Shift_and_the_arrows_move_the_one_node_as_it_is_leaving_its_run()
    {
        var plate = Node.Create("part.box", 1).WithName("plate");
        var eased = Fillet("eased", plate);
        var softened = Fillet("softened", eased);
        var boss = Node.Create("part.box", 1).WithName("boss");
        var (view, window) = Open(plate, eased, softened, boss);
        view.Store.Dispatch(s => Commands.Select(s, eased.Id));
        await Settle(view);
        var keys = Avalonia.Input.RawInputModifiers.Control | Avalonia.Input.RawInputModifiers.Shift;

        // Down: the fillet alone, pushing what uses it; the plate it works on stays. No input changes.
        Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Avalonia.Input.Key.Down, keys, Avalonia.Input.PhysicalKey.ArrowDown, null);
        await Settle(view);
        Assert.Equal("plate boss eased softened", Order(view));
        Assert.Empty(References.InputsChanged(Graph.Of(plate, eased, softened, boss), view.Store.State.Graph));

        // Up again: the fillet alone, past the boss, leaving softened where it is.
        Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Avalonia.Input.Key.Up, keys, Avalonia.Input.PhysicalKey.ArrowUp, null);
        await Settle(view);
        Assert.Equal("plate eased boss softened", Order(view));
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Ctrl_Shift_and_Right_take_the_one_node_into_the_block_above_as_it_is()
    {
        var group = Node.Create(Flow.Group, 1).WithName("parts").WithBlocks(Block.Of("nodes"));
        var plate = Node.Create("part.box", 1).WithName("plate");
        var eased = Fillet("eased", plate);
        var (view, window) = Open(group, plate, eased);
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);

        var keys = Avalonia.Input.RawInputModifiers.Control | Avalonia.Input.RawInputModifiers.Shift;
        Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Avalonia.Input.Key.Right, keys, Avalonia.Input.PhysicalKey.ArrowRight, null);
        await Settle(view);
        // Asked as the one node, not its run.
        Assert.StartsWith("Move plate?", ((Avalonia.Controls.TextBlock)Named(view, "BannerText")).Text);
        Named(view, "BannerYes").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        await Settle(view);
        Assert.Equal([plate.Id], view.Store.State.Graph[group.Id].Blocks[0].Nodes.Select(n => n.Id));
        Assert.Equal("parts eased", Order(view));
        window.Close();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Dragged_with_Ctrl_Shift_the_one_row_lifts_and_goes_as_it_is()
    {
        var plate = Node.Create("part.box", 1).WithName("plate");
        var eased = Fillet("eased", plate);
        var softened = Fillet("softened", eased);
        var boss = Node.Create("part.box", 1).WithName("boss");
        var (view, window) = Open(plate, eased, softened, boss);
        await Settle(view);

        var row = Named(view, "Node2");
        var from = At(window, row, 300, row.Bounds.Height / 2);
        var none = Avalonia.Input.RawInputModifiers.None;
        var shift = Avalonia.Input.RawInputModifiers.Shift;
        var keys = Avalonia.Input.RawInputModifiers.Control | shift;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, from, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        await Move(view, window, from, from + new Avalonia.Point(0, 6));
        Assert.Equal(["Node1", "Node2", "Node3"], Lifted(view));

        // Shift, then Ctrl beside it: the one row, as it is.
        Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Avalonia.Input.Key.LeftShift, shift, Avalonia.Input.PhysicalKey.ShiftLeft, null);
        await Settle(view);
        Assert.Contains("holding this node alone, spliced", LegendText(view));
        Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Avalonia.Input.Key.LeftCtrl, keys, Avalonia.Input.PhysicalKey.ControlLeft, null);
        await Settle(view);
        Assert.Equal(["Node2"], Lifted(view));
        Assert.Contains("holding this node alone, as it is", LegendText(view));

        var down = from + new Avalonia.Point(0, 45);
        await Move(view, window, from + new Avalonia.Point(0, 6), down, keys);
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, down, Avalonia.Input.MouseButton.Left, keys);
        await Settle(view);
        // The fillet went alone past the boss, pushing softened, which uses it; the plate stayed. No input changed.
        Assert.Equal("plate boss eased softened", Order(view));
        Assert.Empty(References.InputsChanged(Graph.Of(plate, eased, softened, boss), view.Store.State.Graph));
        window.Close();
    }

    private static string Order(Graph graph) => string.Join(" ", graph.Nodes.Select(n => n.Name));

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Dragged_by_its_head_up_into_an_open_group_the_whole_run_goes_in()
    {
        var group = Node.Create(Flow.Group, 1).WithName("parts").WithBlocks(Block.Of("nodes"));
        var plate = Node.Create("part.box", 1).WithName("plate");
        var eased = Fillet("eased", plate);
        var (view, window) = Open(group, plate, eased);
        view.Store.Dispatch(s => Commands.Expand(s, group.Id, true));
        await Settle(view);

        var row = Named(view, "Node2");
        var from = At(window, row, 300, row.Bounds.Height / 2);
        var none = Avalonia.Input.RawInputModifiers.None;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, from, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        var up = from - new Avalonia.Point(0, 22);
        await Move(view, window, from, up);
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, up, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);

        // The group's shape changes: asked first.
        Assert.StartsWith("Move 2 nodes, the whole run plate is in (plate, eased)?", ((Avalonia.Controls.TextBlock)Named(view, "BannerText")).Text);
        Named(view, "BannerYes").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        await Settle(view);
        var graph = view.Store.State.Graph;
        Assert.Equal([group.Id], graph.Nodes.Select(n => n.Id));
        Assert.Equal([plate.Id, eased.Id], graph[group.Id].Blocks[0].Nodes.Select(n => n.Id));
        window.Close();
    }
}
