using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Carrying across blocks (owner, 17 November 2026): moving up, a node collects what it uses as it passes it;
/// moving down, it pushes along what uses it; and nodes joined to it by "the node above" come too. Into a group, they
/// all go in. Nothing any node uses changes.</summary>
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

    private static Node Fillet() => Make("op.fillet", null, ("shape", Above.Instance), ("radius", Mm(1)));

    private static Node Cut(Argument shape, Argument? tool = null) => Make("op.cut", "result", ("shape", shape), ("tool", tool ?? Mm(1)));

    private static Node Hole() => Make("part.cylinder", "hole", ("radius", Mm(2)), ("height", Mm(50)));

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Object, 1).WithName(name).WithBlocks(Block.Of("properties", nodes));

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
        var s = State(hole, group, size, plate, cut);
        var before = await Results(s.Graph);

        var outcome = Moves.Into(s, plate.Id, new Slot(group.Id, "properties", 0), MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal([size.Id, plate.Id], Inside(outcome.State.Graph, group.Id));
        Assert.Equal([size.Id], outcome.Carried);
        Assert.Equal(new PathReference(new NodeReference(group.Id), [new PropertyStep("plate")]), outcome.State.Graph[cut.Id].Arguments["shape"]);
        Assert.Equal(new NodeReference(size.Id), outcome.State.Graph[plate.Id].Arguments["width"]);
        var after = await Results(outcome.State.Graph);
        Assert.Equal(((PartValue)before[cut.Id]).Part.Volume, ((PartValue)after[cut.Id]).Part.Volume);
    }

    [Fact]
    public void Kept_alone_it_cant_reach_what_it_uses_from_inside()
    {
        var group = Group("parts");
        var size = Number("size", 10);
        var plate = Box("plate", new NodeReference(size.Id));
        var outcome = Moves.Into(State(group, size, plate), plate.Id, new Slot(group.Id, "properties", 0), MoveMode.Keep);
        Assert.False(outcome.Moved);
        Assert.Contains("plate uses size", outcome.Refused);
    }

    [Fact]
    public void Nodes_taking_it_as_the_node_above_go_in_with_it()
    {
        var group = Group("parts");
        var plate = Box("plate", Mm(10));
        var fillet = Fillet();
        var outcome = Moves.Into(State(group, plate, fillet), plate.Id, new Slot(group.Id, "properties", 0), MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal([plate.Id, fillet.Id], Inside(outcome.State.Graph, group.Id));
    }

    [Fact]
    public void Dragged_down_into_a_group_it_pushes_what_uses_it_in_after_it()
    {
        var plate = Box("plate", Mm(10));
        var cut = Cut(new NodeReference(plate.Id));
        var group = Group("parts");
        var s = State(plate, cut, group);
        Assert.False(Moves.Into(s, plate.Id, new Slot(group.Id, "properties", 0), MoveMode.Keep).Moved);

        var outcome = Moves.Into(s, plate.Id, new Slot(group.Id, "properties", 0), MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal([plate.Id, cut.Id], Inside(outcome.State.Graph, group.Id));
        Assert.Equal([group.Id], outcome.State.Graph.Nodes.Select(n => n.Id));
    }

    [Fact]
    public void Dragged_down_it_brings_the_node_above_it_takes()
    {
        var plate = Box("plate", Mm(10));
        var fillet = Fillet();
        var group = Group("parts");
        var outcome = Moves.Into(State(plate, fillet, group), fillet.Id, new Slot(group.Id, "properties", 0), MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal([plate.Id, fillet.Id], Inside(outcome.State.Graph, group.Id));
    }

    [Fact]
    public void Out_of_a_group_what_uses_it_there_comes_out_after_it()
    {
        var plate = Box("plate", Mm(10));
        var cut = Cut(new NodeReference(plate.Id));
        var keep = Number("thickness", 2);
        var group = Group("parts", plate, keep, cut);
        var s = State(group);
        Assert.False(Moves.Out(s, plate.Id, MoveMode.Keep).Moved);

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

    [Fact]
    public void A_carry_that_would_change_what_a_node_uses_is_refused()
    {
        // Into a list, the list gains items: its value changes, which carrying never does.
        var list = List("parts");
        var plate = Box("plate", Mm(10));
        var outcome = Moves.Into(State(list, plate), plate.Id, new Slot(list.Id, "items", 0), MoveMode.Carry);
        Assert.False(outcome.Moved);
        Assert.Contains("Hold Ctrl", outcome.Refused);
    }

    [Fact]
    public void A_node_cant_go_inside_itself()
    {
        var inner = Number("a", 1);
        var group = Group("parts", inner);
        var outcome = Moves.Into(State(group), group.Id, new Slot(group.Id, "properties", 0), MoveMode.Carry);
        Assert.False(outcome.Moved);
        Assert.Contains("inside itself", outcome.Refused);
    }
}

/// <summary>How nodes are related to one being dragged, for highlighting (spike/push-drag).</summary>
public sealed class RelationTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    [Fact]
    public void The_node_above_wins_then_direct_names_then_indirect_ones()
    {
        var size = Node.Create("value.number", 1, ("value", Mm(10))).WithName("size");
        var half = Node.Create("value.number", 1, ("value", new NodeReference(size.Id))).WithName("half");
        var box = Node.Create("part.box", 1, ("length", new NodeReference(half.Id)), ("width", Mm(5)), ("height", Mm(5))).WithName("box");
        var fillet = Node.Create("op.fillet", 1, ("shape", Above.Instance), ("radius", Mm(1)));
        var cut = Node.Create("op.cut", 1, ("shape", new NodeReference(fillet.Id)), ("tool", Mm(1)));
        var after = Node.Create("op.fillet", 1, ("shape", Above.Instance), ("radius", Mm(1)));
        var r = Relations.Of(Graph.Of(size, half, box, fillet, cut, after), box.Id);
        Assert.Equal(Relation.UsesDirect, r[half.Id]);
        Assert.Equal(Relation.UsesIndirect, r[size.Id]);
        Assert.Equal(Relation.AboveDirect, r[fillet.Id]);
        Assert.Equal(Relation.UsedByDirect, r[cut.Id]); // uses the fillet, in the box's run
        Assert.Equal(Relation.UsedByIndirect, r[after.Id]); // takes the cut as the node above
    }
}
