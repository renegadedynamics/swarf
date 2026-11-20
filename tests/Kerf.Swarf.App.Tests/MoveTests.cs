using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Theme;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Reordering nodes within a block (release-0.2.0.md; F4 of docs/format-4.md): no move leaves a reference a node
/// can't see. A plain move (Carry) never changes what a node uses, carrying by real dependencies alone; a splice (Shift)
/// is a delete's hand-on and an add's lead and timeline, asked first.</summary>
public sealed class MoveTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Make(string op, string? name, params (string, Argument)[] arguments)
    {
        var node = Node.Create(op, 1, arguments);
        return name is null ? node : node.WithName(name);
    }

    private static Node Box(string? name = null, Argument? length = null) => Make("part.box", name, ("length", length ?? Mm(20)), ("width", Mm(20)), ("height", Mm(5)));

    private static Node Cylinder(string? name = null) => Make("part.cylinder", name, ("diameter", Mm(8)), ("height", Mm(10)));

    private static Node Fillet(Node of) => Make("op.fillet", null, ("edges", Sel.Edges(new NodeReference(of.Id), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(1)));

    private static Node Move(Node of) => Make("op.move", null, ("shape", new NodeReference(of.Id)));

    private static Node Number(string name) => Make("value.number", name, ("value", Mm(10)));

    private static AppState State(params Node[] nodes) => AppState.Empty with { Graph = Graph.Of(nodes) };

    private static string[] Order(AppState s) => [.. s.Graph.Nodes.Select(n => n.Name ?? n.Operation)];

    private static Node Named(Node node, string name) => node.WithName(name);

    // Rewritten for F4 (was On_its_own_it_swaps_nodes_that_dont_depend_on_each_other_with_nothing_to_ask): moved alone
    // is now a plain move.
    [Fact]
    public void A_plain_move_swaps_nodes_that_dont_depend_on_each_other_with_nothing_to_ask()
    {
        var a = Number("a");
        var b = Number("b");
        var outcome = Moves.Step(State(a, b), b.Id, -1, MoveMode.Carry);
        Assert.True(outcome.Moved);
        Assert.Null(outcome.Question);
        Assert.Equal(["b", "a"], Order(outcome.State));
        Assert.Equal(b.Id, outcome.State.Selected);
        Assert.True(outcome.State.CanUndo); // one undo step
    }

    // Rewritten for F4 (was On_its_own_it_stops_above_a_node_it_uses_by_name and
    // No_mode_lets_a_named_reference_end_up_below_what_it_names): neither way of moving puts a node above what it uses.
    [Fact]
    public void No_move_lets_a_reference_end_up_below_what_it_names()
    {
        var a = Number("a");
        var box = Box("plate", new NodeReference(a.Id));
        var carried = Moves.Step(State(a, box), box.Id, -1, MoveMode.Carry);
        Assert.False(carried.Moved);
        Assert.Contains("as high as what it uses", carried.Refused);

        // Spliced above its tool, a cut would use the tool from above it: refused, saying so.
        var plate = Box("plate");
        var hole = Cylinder("hole");
        var cut = Make("op.cut", "cut", ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(hole.Id)));
        var spliced = Moves.Step(State(plate, hole, cut), cut.Id, -1, MoveMode.Splice);
        Assert.False(spliced.Moved);
        Assert.Contains("cut uses hole, which would be below it", spliced.Refused);
    }

    // Rewritten for F4 (was On_its_own_it_comes_between_a_node_and_the_one_working_on_it_saying_so, which re-linked the
    // fillet onto the boss): a plain move changes nothing; the rail goes and the fillet's row names the plate.
    [Fact]
    public void A_node_moved_between_a_node_and_the_one_working_on_it_changes_neither()
    {
        var plate = Box("plate");
        var fillet = Fillet(plate);
        var boss = Cylinder("boss");
        var s = State(plate, fillet, boss);
        var outcome = Moves.Step(s, boss.Id, -1, MoveMode.Carry);
        Assert.True(outcome.Moved);
        Assert.Equal(["plate", "boss", "op.fillet"], Order(outcome.State));
        Assert.Empty(Moves.Changed(s.Graph, outcome.State.Graph));
        Assert.Equal(new NodeReference(plate.Id), Sel.Of(outcome.State.Graph[fillet.Id]));
        Assert.Equal([plate.Id], Moves.Run(outcome.State.Graph, plate.Id)); // the rail is a picture: it goes
    }

    // Rewritten for F4 (was On_its_own_a_node_left_first_with_nothing_before_it_has_its_input_taken_away_and_says_what_it_needs):
    // the question F4 closes, an input taken away in silence, now can't arise: a splice with nothing to work on is refused.
    [Fact]
    public void A_splice_with_nothing_above_that_fits_its_base_is_refused_saying_why()
    {
        var plate = Box("plate");
        var fillet = Fillet(plate);
        var outcome = Moves.Step(State(plate, fillet), fillet.Id, -1, MoveMode.Splice);
        Assert.False(outcome.Moved);
        // Rewritten for F5: a fillet's base is the solid its edges are of (D4), so that is what must be above it.
        Assert.Contains("nothing above it there gives a solid for its edges to be of", outcome.Refused);
    }

    [Fact]
    public void A_node_with_no_base_cant_be_spliced_and_is_told_to_move_without_Shift()
    {
        var boss = Cylinder("boss");
        var outcome = Moves.Step(State(Box("plate"), boss), boss.Id, -1, MoveMode.Splice);
        Assert.False(outcome.Moved);
        Assert.Contains("can't be spliced", outcome.Refused);
        Assert.Contains("without Shift", outcome.Refused);
    }

    // Rewritten for F4 (was Carry_moves_a_chain_of_nodes_each_working_on_the_one_before_as_one_and_keeps_the_graph): a
    // run no longer moves as one; what moves with a node is what it uses (up) or what uses it (down).
    [Fact]
    public void A_plain_move_carries_by_what_is_used_not_by_runs()
    {
        var plate = Box("plate");
        var fillet = Fillet(plate);
        var boss = Cylinder("boss");
        var raised = Move(boss);
        var s = State(plate, fillet, boss, raised);

        // The boss needs nothing: up past the fillet alone, its move staying where it was.
        var outcome = Moves.Step(s, boss.Id, -1, MoveMode.Carry);
        Assert.Equal(["plate", "boss", "op.fillet", "op.move"], Order(outcome.State));
        // The move needs the boss, which is above it: up past the fillet.
        var again = Moves.Step(outcome.State, raised.Id, -1, MoveMode.Carry);
        Assert.Equal(["plate", "boss", "op.move", "op.fillet"], Order(again.State));
        // The fillet down: nothing needs it, so it goes alone, and the plate stays.
        var down = Moves.Step(s, fillet.Id, 1, MoveMode.Carry);
        Assert.Equal(["plate", "boss", "op.fillet", "op.move"], Order(down.State));
        // The plate down: the fillet needs it, so the fillet is pushed down with it.
        var pushed = Moves.Step(s, plate.Id, 1, MoveMode.Carry);
        Assert.Equal(["boss", "plate", "op.fillet", "op.move"], Order(pushed.State));

        foreach (var after in new[] { outcome, again, down, pushed })
        {
            Assert.Empty(Moves.Changed(s.Graph, after.State.Graph));
            Assert.All(after.State.Graph.Nodes, n => Assert.True(n.Arguments.SequenceEqual(s.Graph[n.Id].Arguments)));
        }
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

    // Rewritten for F4 (was Relink_moves_the_node_alone_and_says_whose_input_changes): worked case 10 of
    // docs/format-4.md, in its words.
    [Fact]
    public void Case_10_a_splice_hands_on_what_used_it_and_takes_the_place_of_what_is_before_it_asking_first()
    {
        var cylinder = Cylinder("cylinder1");
        var plate = Box("plate");
        var cut = Make("op.cut", "cut1", ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(cylinder.Id)));
        var fillet = Named(Fillet(cut), "fillet1");
        var s = State(cylinder, plate, cut, fillet);
        var outcome = Moves.Step(s, fillet.Id, -1, MoveMode.Splice);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal(["cylinder1", "plate", "fillet1", "cut1"], Order(outcome.State));
        var graph = outcome.State.Graph;
        Assert.Equal(new NodeReference(plate.Id), Sel.Of(graph[fillet.Id]));
        Assert.Equal(new NodeReference(fillet.Id), graph[cut.Id].Arguments["target"]);
        Assert.Equal(new NodeReference(cylinder.Id), graph[cut.Id].Arguments["tool"]);
        Assert.True(outcome.Spliced);
        Assert.Equal("Splice fillet1? fillet1 will round plate; cut1 will cut from fillet1.", outcome.Question);
        Assert.Equal(new HashSet<NodeId> { fillet.Id, cut.Id }, outcome.Changed.ToHashSet());
        Assert.Single(outcome.State.History.Undo);
        // Said, where it isn't asked ("Don't ask again"), in the question's words (since the review of F4: it said "1 input
        // now uses plate: fillet1. 1 input now uses fillet1: cut1's target.", which could disagree with the question).
        Assert.Equal("Spliced fillet1: fillet1 now rounds plate; cut1 now cuts from fillet1.", Telling.Text(graph, Registry.Default, outcome.State.Told!));
    }

    [Fact]
    public void A_node_with_no_base_used_outside_cant_go_into_an_if_and_is_told_what_to_do_instead()
    {
        // No gesture moves it in (the plan: a splice needs a base), so the refusal says what to do instead (the review).
        var test = Node.Create(Flow.If, 1, ("condition", new Literal(new BooleanValue(true)))).WithName("test").WithBlocks(Block.Of("then"), Block.Of("else"));
        var plate = Box("plate");
        var user = Named(Move(plate), "user");
        var s = State(test, plate, user);
        foreach (var mode in new[] { MoveMode.Carry, MoveMode.Splice })
        {
            var refused = Moves.In(s, plate.Id, mode);
            Assert.False(refused.Moved);
            Assert.Contains("To have one inside, copy it and paste the copy there; or first change what uses it.", refused.Refused, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_moves_words_never_mix_places_from_before_and_after_it()
    {
        // The review of F4's find: "Node 3, then 1 can't move there: node 1 uses eased", the first numbered before the
        // move and the second after it; and "Carried as far as it could go: Node 10 …" for what was node 8.
        var s = AppState.Empty with { Graph = EditSweepTests.Program() };
        var ease = s.Graph.Nodes.Single(n => n.Name == "eased").Blocks[0].Nodes[0];
        var refused = Moves.Into(s, ease.Id, new Slot(null, null, 0), MoveMode.Carry);
        Assert.Equal("Node 3, then 1 can't move there: node 3, then 1 uses eased, which would be below it.", refused.Refused);

        // Carried up as far as it goes, then stopped: the note says why of "it", the node moved, by no place at all.
        var plate = Box("plate");
        var fillet = Fillet(plate);
        var carried = Moves.To(State(plate, Cylinder(), fillet), fillet.Id, 0, MoveMode.Carry);
        Assert.True(carried.Moved, carried.Refused);
        Assert.Equal(fillet.Id, carried.State.Graph.Nodes[1].Id);
        Assert.Equal("Carried as far as it could go: it is as high as what it uses lets it go.", carried.Note);

        // A question asked before a move names the nodes it is about, never by a place they are about to leave.
        var question = Moves.Out(s, ease.Id, MoveMode.Splice).Question;
        Assert.NotNull(question);
        Assert.DoesNotContain("node ", question, StringComparison.Ordinal);
    }

    [Fact]
    public void A_move_that_reorders_the_parameters_says_the_exported_methods_arguments_are_now_in_another_order()
    {
        // The review of F4's find: the C# export's method takes the parameters in the graph's order, so moving holes
        // above length turned Build(double length, double holes) into Build(double holes, double length), unsaid.
        var s = AppState.Empty with { Graph = Examples.HolePlate() };
        var holes = s.Graph.Nodes.Single(n => n.Name == "holes");
        var outcome = Moves.Step(s, holes.Id, -1, MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal(["holes", "length"], outcome.State.Graph.Nodes.Where(n => n.IsParameter).Select(n => n.Name));
        Assert.Contains("The exported method's arguments are now holes, length.", Telling.Text(outcome.State.Graph, Registry.Default, outcome.State.Told!), StringComparison.Ordinal);

        // A move that leaves their order alone says nothing of them.
        var plate = s.Graph.Nodes.Single(n => n.Name == "plate");
        var still = Moves.Step(s, plate.Id, -1, MoveMode.Carry);
        Assert.True(still.Moved, still.Refused);
        Assert.DoesNotContain("arguments", Telling.Text(still.State.Graph, Registry.Default, still.State.Told ?? new Told()) ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void A_splice_names_an_ifs_output_and_what_it_works_on_apart_and_says_afterwards_what_it_asked()
    {
        // The review of F4's find: "e1 will round test; e2 will bevel test" named one owner for two things. Inside the
        // branch, test means what it works on (the plate); outside it, its output.
        var plate = Box("plate");
        var test = Node.Create(Flow.If, 1, ("condition", new Literal(new BooleanValue(true))), ("from", new NodeReference(plate.Id))).WithName("test");
        var e1 = Make("op.fillet", "e1", ("edges", Sel.Edges(new NodeReference(test.Id), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(1)));
        var e2 = Make("op.chamfer", "e2", ("edges", Sel.Edges(new NodeReference(e1.Id), ".GroupBy(Axis.Z).Last()")), ("distance", Mm(1)));
        test = test.WithBlocks(Block.Of("then", e1, e2), Block.Of("else"));
        var after = Make("op.move", "after", ("shape", new NodeReference(test.Id)));
        var outcome = Moves.Out(State(plate, test, after), e1.Id, MoveMode.Splice);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal("Splice e1? e1 will round test; e2 will bevel what test works on (plate); after will move e1.", outcome.Question);
        // Said, where it isn't asked ("Don't ask again"), in the question's words, so the two can't disagree.
        Assert.Equal("Spliced e1: e1 now rounds test; e2 now bevels what test works on (plate); after now moves e1.",
            Telling.Text(outcome.State.Graph, Registry.Default, outcome.State.Told!));
    }

    // Rewritten for F4 (was A_first_node_that_works_on_what_its_block_starts_from_stays_first): what the block works on is
    // a reference to its owner, kept wherever the node is, so nothing pins it first. That the loop's body then gives
    // another node is asked.
    [Fact]
    public void A_first_node_that_works_on_what_its_block_starts_from_moves_and_its_block_giving_another_is_asked()
    {
        var plate = Box("plate");
        var loop = Node.Create(Flow.Repeat, 1, ("from", new NodeReference(plate.Id))).WithName("drill");
        var cut = Make("op.cut", "pass", ("target", new NodeReference(loop.Id)), ("tool", Mm(1)));
        var hole = Cylinder("hole");
        loop = loop.WithBlocks(Block.Of("body", cut, hole));
        var s = State(plate, loop);
        var outcome = Moves.Step(s, cut.Id, 1, MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal(new NodeReference(loop.Id), outcome.State.Graph[cut.Id].Arguments["target"]);
        Assert.Empty(References.InputsChanged(s.Graph, outcome.State.Graph));
        Assert.Equal("Move pass? each pass of drill will give pass instead.", outcome.Question);
        Assert.Equal([loop.Id], outcome.Changed);
    }

    // Rewritten for F4 (was A_drop_on_its_own_checks_where_the_node_ends_not_the_steps_between): a spliced drop goes
    // straight where it is let go; with nothing changed, nothing is asked.
    [Fact]
    public void A_spliced_drop_goes_straight_there_and_asks_nothing_where_nothing_changes()
    {
        var plate = Box("plate");
        var a = Number("a");
        var b = Number("b");
        var fillet = Named(Fillet(plate), "eased");
        var s = State(plate, a, b, fillet);
        var outcome = Moves.To(s, fillet.Id, 1, MoveMode.Splice);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal(["plate", "eased", "a", "b"], Order(outcome.State));
        Assert.Null(outcome.Question); // its base is still the plate, by rule 1, which steps over numbers
        Assert.Empty(Moves.Changed(s.Graph, outcome.State.Graph));
        Assert.Single(outcome.State.History.Undo);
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

    // Rewritten for F4 (was A_re_linked_drop_says_whose_input_changes): a splice to the end hands its user its base and
    // works on what is before it there.
    [Fact]
    public void A_spliced_drop_hands_its_users_its_base_and_works_on_the_node_before_it()
    {
        var plate = Box("plate");
        var fillet = Named(Fillet(plate), "eased");
        var raised = Named(Move(fillet), "raised");
        var outcome = Moves.To(State(plate, fillet, raised), fillet.Id, 2, MoveMode.Splice);
        Assert.Equal(["plate", "raised", "eased"], Order(outcome.State));
        Assert.Equal(new NodeReference(plate.Id), outcome.State.Graph[raised.Id].Arguments["shape"]);
        Assert.Equal(new NodeReference(raised.Id), Sel.Of(outcome.State.Graph[fillet.Id]));
        Assert.Equal("Splice eased? eased will round raised; raised will move plate.", outcome.Question);
    }

    [Fact]
    public void A_node_at_the_end_of_its_block_says_so()
    {
        var a = Number("a");
        var outcome = Moves.Step(State(a), a.Id, -1, MoveMode.Carry);
        Assert.Contains("already first", outcome.Refused);
    }

    // Rewritten for F4 (was A_first_node_working_on_what_the_block_starts_from_is_named_as_the_reason_not_what_the_mover_uses):
    // nothing is pinned first; the branch giving another node is asked.
    [Fact]
    public void In_a_branch_a_node_goes_above_the_first_and_the_branch_giving_another_node_is_asked()
    {
        var plate = Box("plate");
        var test = Node.Create(Flow.If, 1, ("from", new NodeReference(plate.Id))).WithName("test");
        var fillet = Named(Fillet(test), "eased");
        var group = Node.Create(Flow.Group, 1).WithName("g").WithBlocks(Block.Of("nodes"));
        var outcome = Moves.Step(State(plate, test.WithBlocks(Block.Of("then", fillet, group), Block.Of("else"))), group.Id, -1, MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal("Move g? test's then branch will give eased instead.", outcome.Question);
    }

    // Rewritten for F4 (was A_named_reference_to_the_node_before_joins_as_any_does_and_one_further_away_never_follows_the_order):
    // no input follows the order at all.
    [Fact]
    public void A_node_moved_between_a_node_and_its_users_changes_none_of_them()
    {
        var plate = Box("plate");
        var first = Make("op.cut", "first", ("target", new NodeReference(plate.Id)), ("tool", Mm(1)));
        var second = Make("op.cut", "second", ("target", new NodeReference(plate.Id)), ("tool", Mm(1)));
        var hole = Cylinder("hole");
        var s = State(plate, first, second, hole);
        Assert.Equal([plate.Id, first.Id], Moves.Run(s.Graph, plate.Id));
        var outcome = Moves.To(s, hole.Id, 1, MoveMode.Carry);
        Assert.Equal(["plate", "hole", "first", "second"], Order(outcome.State));
        Assert.Empty(Moves.Changed(s.Graph, outcome.State.Graph));
        Assert.Equal(new NodeReference(plate.Id), outcome.State.Graph[first.Id].Arguments["target"]);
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

    // Rewritten for F4 (was Alt_up_carries_and_Shift_moves_it_alone_asking_before_re_linking_unless_told_not_to): Alt
    // carries by what is used, a step at a time; Shift splices, asked first unless told not to.
    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Alt_up_carries_and_Shift_splices_asking_first_unless_told_not_to()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.fillet")); // works on the box, the node before it
        var fillet = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.cylinder"));
        await Settle(view);
        var cylinder = view.Store.State.Selected!.Value;
        var alt = Avalonia.Input.RawInputModifiers.Alt;
        var shift = alt | Avalonia.Input.RawInputModifiers.Shift;
        var ctrl = alt | (OperatingSystem.IsMacOS() ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control);

        // Plain Alt carries: the cylinder needs nothing, so it passes the box and its fillet, a run, whole in one step
        // (the review of #186); and back down.
        Press(window, Avalonia.Input.Key.Up, alt);
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[0].Id);
        Press(window, Avalonia.Input.Key.Down, alt);
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[2].Id);

        // Ctrl+Shift (Cmd+Shift) moves it as it is, one node at a time, so it can stand between the two.
        var alone = (OperatingSystem.IsMacOS() ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control) | Avalonia.Input.RawInputModifiers.Shift;
        Press(window, Avalonia.Input.Key.Up, alone);
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[1].Id);
        Press(window, Avalonia.Input.Key.Down, alone);
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[2].Id);

        // Ctrl (Cmd) no longer moves anything.
        Press(window, Avalonia.Input.Key.Up, ctrl);
        await Settle(view);
        Assert.Equal(cylinder, view.Store.State.Graph.Nodes[2].Id);

        // The fillet spliced down past the cylinder would round the cylinder: asked first.
        view.Store.Dispatch(s => Commands.Select(s, fillet));
        await Settle(view);
        Press(window, Avalonia.Input.Key.Down, shift);
        await Settle(view);
        var question = Find<Avalonia.Controls.TextBlock>(view, "BannerText").Text;
        Assert.StartsWith("Splice ", question);
        Assert.Contains("will round", question);
        Assert.Equal(fillet, view.Store.State.Graph.Nodes[1].Id); // not until asked
        Find<Avalonia.Controls.CheckBox>(view, "BannerDontAsk").IsChecked = true;
        Find<Avalonia.Controls.Button>(view, "BannerYes").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        await Settle(view);
        Assert.Equal(fillet, view.Store.State.Graph.Nodes[2].Id);
        Assert.Equal(new NodeReference(cylinder), Sel.Of(view.Store.State.Graph[fillet]));

        // Not asked again: the next splice happens straight away, and what it changed is said instead, in the question's
        // words (since the review of F4).
        Press(window, Avalonia.Input.Key.Up, shift);
        await Settle(view);
        Assert.Equal(fillet, view.Store.State.Graph.Nodes[1].Id);
        Assert.StartsWith("Spliced ", Find<Avalonia.Controls.TextBlock>(view, "ToldText").Text);
        Assert.Contains("now rounds", Find<Avalonia.Controls.TextBlock>(view, "ToldText").Text);

        view.AskAgain();
        Press(window, Avalonia.Input.Key.Down, shift);
        await Settle(view);
        Assert.StartsWith("Splice ", Find<Avalonia.Controls.TextBlock>(view, "BannerText").Text);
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
        var group = Node.Create(Flow.Group, 1).WithName("parts").WithBlocks(Block.Of("nodes"));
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
        // Rewritten for F4: the plate becomes the group's shape, which until F4 changed in silence; now it is asked.
        Assert.Equal("Move plate? parts's shape will be plate instead.",
            Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Avalonia.Controls.TextBlock>().First(t => t.Name == "BannerText").Text);
        Named(view, "BannerYes").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        await Settle(view);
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
            var group = Node.Create(Flow.Group, 1).WithName("g").WithBlocks(Block.Of("nodes", Number("a"), Number("b")));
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
        var between = Number("between");
        var cut = Node.Create("op.cut", 1, ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(plate.Id))).WithName("cut");
        view.Store.Dispatch(s => s with { Graph = Graph.Of(size, half, other, plate, between, cut) });
        await Settle(view);
        Assert.Null(Named(view, "Node2").Tag);

        var row = Named(view, "Node4");
        var from = At(window, row, 300, row.Bounds.Height / 2);
        await Drag(view, window, from, from + new Avalonia.Point(0, 6), release: false);
        Assert.Equal(Tokens.Faint(Tokens.Uses), Named(view, "Node1").Tag); // through half
        Assert.Equal(Tokens.Tint(Tokens.Uses), Named(view, "Node2").Tag);
        Assert.Null(Named(view, "Node3").Tag);
        Assert.Null(Named(view, "Node5").Tag);
        Assert.Equal(Tokens.Tint(Tokens.UsedBy), Named(view, "Node6").Tag); // by name, from further down: not joined to it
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
            var group = Node.Create(Flow.Group, 1).WithName("g").WithBlocks(Block.Of("nodes", Number("a")));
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
        Node Fillet(Node of) => Node.Create("op.fillet", 1, ("edges", Sel.Edges(new NodeReference(of.Id), ".GroupBy(Axis.Z).Last()")), ("radius", new Literal(new NumberValue(1, Dimension.Length))));
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();

        // A loop whose body's first node works on its running result: anchored to the block's start. Then a box and
        // five fillets, each of the one before: a run, joined by the rail.
        var loop = Node.Create(Flow.Repeat, 1).WithName("loop");
        loop = loop.WithBlocks(Block.Of("body", Fillet(loop)));
        var box = Node.Create("part.box", 1).WithName("box");
        var run = new List<Node> { box };
        for (var k = 0; k < 5; k++)
        {
            run.Add(Fillet(run[^1]));
        }

        view.Store.Dispatch(s => s with { Graph = Graph.Of([loop, .. run]), Expanded = new HashSet<NodeId> { loop.Id } });
        await Settle(view);
        Assert.True(Has(view, "Anchor1.body.1"));
        Assert.False(Has(view, "Anchor1")); // the loop itself has nothing before it
        Assert.True(Has(view, "Rail3"));
        Assert.False(Has(view, "More"));
        Assert.Contains("joined: works on the node before", LegendText(view));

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

    // Rewritten for F4 (was Shift_pressed_while_dragging_moves_it_alone_at_once_showing_what_would_change_and_asking_on_release,
    // which re-linked): held, Shift splices, showing what would change and asking on release.
    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Shift_pressed_while_dragging_splices_at_once_showing_what_would_change_and_asking_on_release()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var plate = Node.Create("part.box", 1).WithName("plate");
        var fillet = Node.Create("op.fillet", 1, ("edges", Sel.Edges(new NodeReference(plate.Id), ".GroupBy(Axis.Z).Last()")), ("radius", new Literal(new NumberValue(1, Dimension.Length)))).WithName("eased");
        var raised = Node.Create("op.move", 1, ("shape", new NodeReference(fillet.Id))).WithName("raised");
        view.Store.Dispatch(s => s with { Graph = Graph.Of(plate, fillet, raised) });
        await Settle(view);

        var row = Named(view, "Node2");
        var from = At(window, row, 300, row.Bounds.Height / 2);
        var none = Avalonia.Input.RawInputModifiers.None;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, from, Avalonia.Input.MouseButton.Left, none);
        await Settle(view);
        var down = from + new Avalonia.Point(0, 40);
        await Move(view, window, from, from + new Avalonia.Point(0, 6));

        // Shift down, without moving: spliced from now on, and the legend says what amber means.
        Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Avalonia.Input.Key.LeftShift, Avalonia.Input.RawInputModifiers.Shift,
            Avalonia.Input.PhysicalKey.ShiftLeft, null);
        await Settle(view);
        Assert.Contains("will take a different input", LegendText(view));

        // Pushed down one place, spliced: past the move, which would be handed the plate (amber).
        for (var k = 1; k <= 20; k++)
        {
            var at = from + new Avalonia.Point(0, 6) + (down - from - new Avalonia.Point(0, 6)) * (k / 20.0);
            Avalonia.Headless.HeadlessWindowExtensions.MouseMove(window, at, Avalonia.Input.RawInputModifiers.LeftMouseButton | Avalonia.Input.RawInputModifiers.Shift);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        await Settle(view);
        var tinted = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view.Graph).OfType<Avalonia.Controls.Border>()
            .Where(b => Equals(b.Tag, Tokens.Tint(Tokens.Warning))).ToList();
        Assert.Single(tinted);
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, down, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.Shift);
        await Settle(view);
        Assert.Equal("Splice eased? eased will round raised; raised will move plate.", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view)
            .OfType<Avalonia.Controls.TextBlock>().First(t => t.Name == "BannerText").Text);
        Assert.Equal(["plate", "eased", "raised"], view.Store.State.Graph.Nodes.Select(n => n.Name)); // not until asked
        Named(view, "BannerYes").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        await Settle(view);
        Assert.Equal(["plate", "raised", "eased"], view.Store.State.Graph.Nodes.Select(n => n.Name));
        Assert.Equal(new NodeReference(plate.Id), view.Store.State.Graph[raised.Id].Arguments["shape"]);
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
