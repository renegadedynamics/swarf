using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Carrying across blocks (owner, 17 November 2026): moving up, a node collects what it uses as it passes it;
/// moving down, it pushes along what uses it; and the nodes joined to it, each working on the one before
/// (docs/format-4.md, D1), come too. Into a group, they all go in. Nothing any node uses changes.</summary>
public sealed class CarryTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Make(string op, string? name, params (string, Argument)[] arguments)
    {
        var node = Node.Create(op, 1, arguments);
        return name is null ? node : node.WithName(name);
    }

    private static Node Number(string name, double x) => Make("value.number", name, ("value", Mm(x)));

    private static Node Box(string? name, Argument size) => Make("part.box", name, ("length", size), ("width", size), ("height", size));

    private static Node Fillet(Node of) => Make("op.fillet", null, ("edges", Sel.Edges(new NodeReference(of.Id), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(1)));

    // A node that uses nothing and that nothing uses, to stand between a node and one that uses it from further away.
    private static Node Between() => Make("value.number", "between", ("value", Mm(1)));

    private static Node Cut(Argument target, Argument? tool = null) => Make("op.cut", "result", ("target", target), ("tool", tool ?? Mm(1)));

    private static Node Hole() => Make("part.cylinder", "hole", ("diameter", Mm(4)), ("height", Mm(50)));

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Group, 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    private static Node List(string name, params Node[] nodes) => Node.Create(Flow.List, 1).WithName(name).WithBlocks(Block.Of("items", nodes));

    private static AppState State(params Node[] nodes) => AppState.Empty with { Graph = Graph.Of(nodes) };

    private static IReadOnlyList<NodeId> Inside(Graph graph, NodeId owner) => [.. graph[owner].Blocks[^1].Nodes.Select(n => n.Id)];

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Results(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Dragged_up_into_a_group_a_node_collects_what_it_uses_on_the_way()
    {
        var hole = Hole();
        var group = Group("parts");
        var size = Number("size", 10);
        var plate = Box("plate", new NodeReference(size.Id));
        var cut = Cut(new NodeReference(plate.Id), new NodeReference(hole.Id));
        var s = State(hole, group, size, plate, Between(), cut);
        var before = await Results(s.Graph);

        var outcome = Moves.Into(s, plate.Id, new Slot(group.Id, "nodes", 0), MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal([size.Id, plate.Id], Inside(outcome.State.Graph, group.Id));
        Assert.Equal([size.Id], outcome.Carried);
        Assert.Equal(new PathReference(new NodeReference(group.Id), [new NameStep("plate")]), outcome.State.Graph[cut.Id].Arguments["target"]);
        Assert.Equal(new NodeReference(size.Id), outcome.State.Graph[plate.Id].Arguments["width"]);
        var after = await Results(outcome.State.Graph);
        Assert.Equal(((PartValue)before[cut.Id]).Part.Volume, ((PartValue)after[cut.Id]).Part.Volume);
    }

    // Rewritten for F4 (was On_its_own_it_cant_reach_what_it_uses_from_inside, moved alone): a box has no base, so it
    // can't be spliced, and is told to move without Shift.
    [Fact]
    public void A_node_with_no_base_cant_be_spliced_into_a_group()
    {
        var group = Group("parts");
        var size = Number("size", 10);
        var plate = Box("plate", new NodeReference(size.Id));
        var outcome = Moves.Into(State(group, size, plate), plate.Id, new Slot(group.Id, "nodes", 0), MoveMode.Splice);
        Assert.False(outcome.Moved);
        Assert.Contains("can't be spliced", outcome.Refused);
    }

    // Rewritten for F4 (was Nodes_working_on_it_as_the_node_before_go_in_with_it): a run doesn't move as one. Going up,
    // the plate brings what it uses, not what uses it; the fillet reaches it in the group by its path.
    [Fact]
    public void Going_up_into_a_group_what_uses_it_stays_and_reaches_it_by_its_path()
    {
        var group = Group("parts");
        var plate = Box("plate", Mm(10));
        var fillet = Fillet(plate);
        var s = State(group, plate, fillet);
        var outcome = Moves.Into(s, plate.Id, new Slot(group.Id, "nodes", 0), MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal([plate.Id], Inside(outcome.State.Graph, group.Id));
        Assert.Equal(new PathReference(new NodeReference(group.Id), [new NameStep("plate")]), Sel.Of(outcome.State.Graph[fillet.Id]));
        Assert.Empty(References.InputsChanged(s.Graph, outcome.State.Graph));
    }

    [Fact]
    public void Dragged_down_into_a_group_it_pushes_what_uses_it_in_after_it()
    {
        var plate = Box("plate", Mm(10));
        var between = Between();
        var cut = Cut(new NodeReference(plate.Id));
        var group = Group("parts");
        var s = State(plate, between, cut, group);
        Assert.False(Moves.Into(s, plate.Id, new Slot(group.Id, "nodes", 0), MoveMode.Splice).Moved);

        var outcome = Moves.Into(s, plate.Id, new Slot(group.Id, "nodes", 0), MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal([plate.Id, cut.Id], Inside(outcome.State.Graph, group.Id));
        Assert.Equal([between.Id, group.Id], outcome.State.Graph.Nodes.Select(n => n.Id));
    }

    // Rewritten for F4 (was Dragged_down_it_brings_the_node_before_that_it_works_on): going down, the fillet pushes what
    // uses it, and the plate it works on stays above, where it still sees it.
    [Fact]
    public void Dragged_down_it_leaves_the_node_before_that_it_works_on()
    {
        var plate = Box("plate", Mm(10));
        var fillet = Fillet(plate);
        var group = Group("parts");
        var outcome = Moves.Into(State(plate, fillet, group), fillet.Id, new Slot(group.Id, "nodes", 0), MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal([fillet.Id], Inside(outcome.State.Graph, group.Id));
        Assert.Equal(new NodeReference(plate.Id), Sel.Of(outcome.State.Graph[fillet.Id]));
    }

    [Fact]
    public void Out_of_a_group_what_uses_it_there_comes_out_after_it()
    {
        var plate = Box("plate", Mm(10));
        var cut = Cut(new NodeReference(plate.Id));
        var keep = Number("thickness", 2);
        var group = Group("parts", plate, keep, cut);
        var s = State(group);
        Assert.False(Moves.Out(s, plate.Id, MoveMode.Splice).Moved);

        var outcome = Moves.Out(s, plate.Id, MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal([group.Id, plate.Id, cut.Id], outcome.State.Graph.Nodes.Select(n => n.Id));
        Assert.Equal([keep.Id], Inside(outcome.State.Graph, group.Id));
    }

    [Fact]
    public void Dragged_up_out_of_a_group_it_collects_what_it_uses_there()
    {
        var size = Number("size", 10);
        var other = Number("other", 3);
        var plate = Box("plate", new NodeReference(size.Id));
        var group = Group("parts", size, other, plate);
        var outcome = Moves.Into(State(group), plate.Id, new Slot(null, null, 0), MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal([size.Id, plate.Id, group.Id], outcome.State.Graph.Nodes.Select(n => n.Id));
        Assert.Equal([other.Id], Inside(outcome.State.Graph, group.Id));
    }

    // Rewritten for F4 (was A_carry_that_would_change_what_a_node_uses_is_refused): into a list, the list gains an item.
    // No input changes, so it moves, and what the list gives is asked first.
    [Fact]
    public void A_carry_that_changes_what_a_block_gives_is_asked()
    {
        var list = List("parts");
        var plate = Box("plate", Mm(10));
        var outcome = Moves.Into(State(list, plate), plate.Id, new Slot(list.Id, "items", 0), MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal("Move plate? parts will have 1 item.", outcome.Question);
        Assert.Equal([list.Id], outcome.Changed);
    }

    [Fact]
    public void A_node_cant_go_inside_itself()
    {
        var inner = Number("a", 1);
        var group = Group("parts", inner);
        var outcome = Moves.Into(State(group), group.Id, new Slot(group.Id, "nodes", 0), MoveMode.Carry);
        Assert.False(outcome.Moved);
        Assert.Contains("inside itself", outcome.Refused);
    }
}

/// <summary>How nodes are related to one being dragged, for highlighting while dragging.</summary>
public sealed class RelationTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    [Fact]
    public void Working_on_the_node_before_wins_then_direct_names_then_indirect_ones()
    {
        var size = Node.Create("value.number", 1, ("value", Mm(10))).WithName("size");
        var half = Node.Create("value.number", 1, ("value", new NodeReference(size.Id))).WithName("half");
        var box = Node.Create("part.box", 1, ("length", new NodeReference(half.Id)), ("width", Mm(5)), ("height", Mm(5))).WithName("box");
        var fillet = Node.Create("op.fillet", 1, ("edges", Sel.Edges(new NodeReference(box.Id), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(1))).WithName("rounded");
        var again = Node.Create("op.fillet", 1, ("edges", Sel.Edges(new NodeReference(fillet.Id), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(1)));
        var between = Node.Create("value.number", 1, ("value", Mm(1))).WithName("between");
        var cut = Node.Create("op.cut", 1, ("target", new NodeReference(fillet.Id)), ("tool", Mm(1)));
        var after = Node.Create("op.fillet", 1, ("edges", Sel.Edges(new NodeReference(cut.Id), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(1)));
        var r = Relations.Of(Graph.Of(size, half, box, fillet, again, between, cut, after), box.Id);
        Assert.Equal(Relation.UsesDirect, r[half.Id]);
        Assert.Equal(Relation.UsesIndirect, r[size.Id]);
        Assert.Equal(Relation.JoinedDirect, r[fillet.Id]);  // works on the box, straight after it
        Assert.Equal(Relation.JoinedIndirect, r[again.Id]); // further along the run
        Assert.False(r.ContainsKey(between.Id));
        // Rewritten for F4 (was UsedByDirect: links were counted for the whole run, which moved as one): the cut uses
        // the box through the fillet, so indirectly, as what follows it.
        Assert.Equal(Relation.UsedByIndirect, r[cut.Id]);
        Assert.Equal(Relation.UsedByIndirect, r[after.Id]);
    }
}
