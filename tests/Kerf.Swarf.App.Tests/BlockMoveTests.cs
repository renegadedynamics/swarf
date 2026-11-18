using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Moving nodes into and out of blocks (release-0.2.0.md): references are written again to keep reaching the
/// same nodes, and a move that can't keep them, or would change what a node uses, is refused unless re-linking.</summary>
public sealed class BlockMoveTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Make(string op, string? name, params (string, Argument)[] arguments)
    {
        var node = Node.Create(op, 1, arguments);
        return name is null ? node : node.WithName(name);
    }

    private static Node Box(string? name, double size = 20) => Make("part.box", name, ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size)));

    private static Node Cylinder(string? name) => Make("part.cylinder", name, ("radius", Mm(4)), ("height", Mm(50)));

    private static Node Cut(Argument shape, Argument tool) => Make("op.cut", "result", ("shape", shape), ("tool", tool));

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Object, 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    private static Node List(string name, params Node[] nodes) => Node.Create(Flow.List, 1).WithName(name).WithBlocks(Block.Of("items", nodes));

    private static AppState State(params Node[] nodes) => AppState.Empty with { Graph = Graph.Of(nodes) };

    private static async Task<double> Volume(Graph graph, NodeId id) =>
        Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[id]).Part.Volume;

    [Fact]
    public async Task Moved_into_a_group_a_node_is_reached_from_outside_through_it_and_back_out_again()
    {
        var group = Group("parts", Make("value.number", "size", ("value", Mm(5))));
        var plate = Box("plate");
        var hole = Cylinder("hole");
        var cut = Cut(new NodeReference(plate.Id), new NodeReference(hole.Id));
        var s = State(group, plate, hole, cut);
        var volume = await Volume(s.Graph, cut.Id);

        var inside = Moves.In(s, plate.Id, MoveMode.Carry);
        Assert.True(inside.Moved, inside.Refused);
        Assert.Equal(new PathReference(new NodeReference(group.Id), [new PropertyStep("plate")]), inside.State.Graph[cut.Id].Arguments["shape"]);
        Assert.Equal(volume, await Volume(inside.State.Graph, cut.Id));

        var outside = Moves.Out(inside.State, plate.Id, MoveMode.Carry);
        Assert.True(outside.Moved, outside.Refused);
        Assert.Equal(new NodeReference(plate.Id), outside.State.Graph[cut.Id].Arguments["shape"]);
    }

    [Fact]
    public void An_unnamed_node_moved_into_a_group_is_named_so_it_can_be_reached()
    {
        var group = Group("parts");
        var plate = Box(null);
        var cut = Cut(new NodeReference(plate.Id), Mm(1));
        var outcome = Moves.In(State(group, plate, cut), plate.Id, MoveMode.Carry);
        var name = outcome.State.Graph[plate.Id].Name;
        Assert.NotNull(name);
        Assert.Equal(new PathReference(new NodeReference(group.Id), [new PropertyStep(name)]), outcome.State.Graph[cut.Id].Arguments["shape"]);
    }

    [Fact]
    public void A_node_using_a_group_it_moves_into_uses_the_node_inside_directly()
    {
        // From inside, the group's own name means what the group works on (C8), so the path is written afresh.
        var body = Box("body");
        var group = Group("base", body);
        var hole = Cylinder("hole");
        var cut = Cut(new PathReference(new NodeReference(group.Id), [new PropertyStep("body")]), new NodeReference(hole.Id));
        var s = State(group, hole, cut);
        var outcome = Moves.In(Moves.In(s, hole.Id, MoveMode.Carry).State, cut.Id, MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Equal(new NodeReference(body.Id), outcome.State.Graph[cut.Id].Arguments["shape"]);
    }

    [Fact]
    public void Into_a_list_the_list_changes_so_it_re_links_and_the_item_is_reached_by_index()
    {
        var list = List("parts", Box("a"));
        var b = Box("b", 10);
        var cut = Cut(new NodeReference(b.Id), Mm(1));
        var s = State(list, b, cut);
        var kept = Moves.In(s, b.Id, MoveMode.Carry);
        Assert.False(kept.Moved); // the list gains an item
        Assert.Contains("Hold Shift", kept.Refused);

        var relinked = Moves.In(s, b.Id, MoveMode.Relink);
        Assert.Equal(new PathReference(new NodeReference(list.Id), [new IndexStep(1)]), relinked.State.Graph[cut.Id].Arguments["shape"]);
        Assert.Contains(list.Id, relinked.Relinked);
    }

    [Fact]
    public void Reordering_a_lists_items_keeps_its_index_references_on_the_same_items()
    {
        var a = Box("a");
        var b = Box("b", 10);
        var list = List("parts", a, b);
        var cut = Cut(new PathReference(new NodeReference(list.Id), [new IndexStep(1)]), Mm(1));
        var s = State(list, cut);
        Assert.False(Moves.Step(s, b.Id, -1, MoveMode.Carry).Moved); // the list's order is its value

        var moved = Moves.Step(s, b.Id, -1, MoveMode.Relink);
        Assert.Equal(new PathReference(new NodeReference(list.Id), [new IndexStep(0)]), moved.State.Graph[cut.Id].Arguments["shape"]); // still b
    }

    [Fact]
    public void Into_an_if_a_node_used_outside_is_refused_or_re_linked_to_the_ifs_output()
    {
        var branch = Node.Create(Flow.If, 1).WithName("choose").WithBlocks(Block.Of("then"), Block.Of("else"));
        var plate = Box("plate");
        var cut = Cut(new NodeReference(plate.Id), Mm(1));
        var s = State(branch, plate, cut);
        var kept = Moves.In(s, plate.Id, MoveMode.Carry);
        Assert.False(kept.Moved);
        Assert.Contains("couldn't reach it there", kept.Refused);
        Assert.Contains("use the output", kept.Refused);

        var relinked = Moves.In(s, plate.Id, MoveMode.Relink);
        Assert.True(relinked.Moved, relinked.Refused);
        Assert.Equal(new NodeReference(branch.Id), relinked.State.Graph[cut.Id].Arguments["shape"]);
        Assert.Contains(cut.Id, relinked.Relinked);
    }

    [Fact]
    public void A_node_used_by_one_after_it_in_its_block_cant_move_out()
    {
        var plate = Box("plate");
        var cut = Cut(new NodeReference(plate.Id), Mm(1));
        var group = Group("part", plate, cut);
        var outcome = Moves.Out(State(group), plate.Id, MoveMode.Relink);
        Assert.False(outcome.Moved);
        Assert.Contains("can't move out of part", outcome.Refused);
    }
}
