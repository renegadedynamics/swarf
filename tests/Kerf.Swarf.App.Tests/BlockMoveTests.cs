using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Moving nodes into and out of blocks (release-0.2.0.md; F4 of docs/format-4.md): references are written again
/// to keep reaching the same nodes, and a plain move that can't keep them, or would change what a node uses, is refused,
/// saying why. A splice hands what used the node its base first.</summary>
public sealed class BlockMoveTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Make(string op, string? name, params (string, Argument)[] arguments)
    {
        var node = Node.Create(op, 1, arguments);
        return name is null ? node : node.WithName(name);
    }

    private static Node Box(string? name, double size = 20) => Make("part.box", name, ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size)));

    private static Node Cylinder(string? name) => Make("part.cylinder", name, ("diameter", Mm(8)), ("height", Mm(50)));

    // A node that uses nothing and that nothing uses, to stand between a node and one that uses it.
    private static Node Between() => Make("value.number", "between", ("value", Mm(1)));

    private static Node Cut(Argument target, Argument tool) => Make("op.cut", "result", ("target", target), ("tool", tool));

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Group, 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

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
        Assert.Equal(new PathReference(new NodeReference(group.Id), [new NameStep("plate")]), inside.State.Graph[cut.Id].Arguments["target"]);
        Assert.Equal(volume, await Volume(inside.State.Graph, cut.Id));

        var outside = Moves.Out(inside.State, plate.Id, MoveMode.Carry);
        Assert.True(outside.Moved, outside.Refused);
        Assert.Equal(new NodeReference(plate.Id), outside.State.Graph[cut.Id].Arguments["target"]);
    }

    [Fact]
    public void An_unnamed_node_moved_into_a_group_is_named_so_it_can_be_reached()
    {
        var group = Group("parts");
        var plate = Box(null);
        var cut = Cut(new NodeReference(plate.Id), Mm(1));
        var outcome = Moves.In(State(group, plate, Between(), cut), plate.Id, MoveMode.Carry);
        var name = outcome.State.Graph[plate.Id].Name;
        Assert.NotNull(name);
        Assert.Equal(new PathReference(new NodeReference(group.Id), [new NameStep(name)]), outcome.State.Graph[cut.Id].Arguments["target"]);
    }

    // Rewritten for F4 (was A_node_using_a_group_it_moves_into_uses_the_node_inside_directly, where the cut went in with
    // the hole as its run): a run doesn't move as one, so the cut stays outside and reaches the hole by its path.
    [Fact]
    public void A_node_moved_into_a_group_is_reached_by_its_path_by_what_works_on_it()
    {
        var body = Box("body");
        var group = Group("base", body);
        var hole = Cylinder("hole");
        var cut = Cut(new PathReference(new NodeReference(group.Id), [new NameStep("body")]), new NodeReference(hole.Id));
        var s = State(group, hole, cut);

        var outcome = Moves.In(s, hole.Id, MoveMode.Carry);
        Assert.True(outcome.Moved, outcome.Refused);
        Assert.Empty(outcome.Carried);
        Assert.Equal([body.Id, hole.Id], outcome.State.Graph[group.Id].Blocks[0].Nodes.Select(n => n.Id));
        Assert.Equal(new PathReference(new NodeReference(group.Id), [new NameStep("hole")]), outcome.State.Graph[cut.Id].Arguments["tool"]);
        Assert.Empty(References.InputsChanged(s.Graph, outcome.State.Graph));
    }

    // Rewritten for F4 (was Into_a_list_the_list_changes_so_it_re_links_and_the_item_is_reached_by_index): no input
    // changes, so a plain move makes it, asking first, as the list gains an item.
    [Fact]
    public void Into_a_list_the_list_gains_an_item_asked_first_and_the_item_is_reached_by_index()
    {
        var list = List("parts", Box("a"));
        var b = Box("b", 10);
        var cut = Cut(new NodeReference(b.Id), Mm(1));
        var s = State(list, b, Between(), cut);
        var moved = Moves.In(s, b.Id, MoveMode.Carry);
        Assert.True(moved.Moved, moved.Refused);
        Assert.Equal("Move b? parts will have 2 items.", moved.Question);
        Assert.Equal(new PathReference(new NodeReference(list.Id), [new IndexStep(1)]), moved.State.Graph[cut.Id].Arguments["target"]);
        Assert.Equal([list.Id], moved.Changed);
    }

    // Rewritten for F4 (was Moved_alone_from_before_a_node_that_works_on_it_that_node_works_on_whatever_is_before_it_now):
    // spliced into an if's branch, what used the node is handed its base, so nothing outside needs to reach in.
    [Fact]
    public void Spliced_into_a_branch_what_used_it_is_handed_its_base_and_the_branch_gives_it()
    {
        var plate = Box("plate");
        var choose = Node.Create(Flow.If, 1, ("from", new NodeReference(plate.Id))).WithName("choose").WithBlocks(Block.Of("then"), Block.Of("else"));
        var eased = Make("op.fillet", "eased", ("edges", Sel.Edges(new NodeReference(plate.Id), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(1)));
        var raised = Make("op.move", "raised", ("shape", new NodeReference(eased.Id)));
        var spliced = Moves.In(State(plate, choose, eased, raised), eased.Id, MoveMode.Splice);
        Assert.True(spliced.Moved, spliced.Refused);
        var graph = spliced.State.Graph;
        Assert.Equal([eased.Id], graph[choose.Id].Block("else")!.Nodes.Select(n => n.Id));
        Assert.Equal(new NodeReference(choose.Id), Sel.Of(graph[eased.Id])); // what the if works on
        Assert.Equal(new NodeReference(plate.Id), graph[raised.Id].Arguments["shape"]);
        Assert.Contains("raised will move plate", spliced.Question);
        Assert.Contains("choose's else branch will give eased", spliced.Question);
    }

    // Rewritten for F4 (was Reordering_a_lists_items_keeps_its_index_references_on_the_same_items, re-linking): a plain
    // move reorders the items, asking first, and an index still reaches the same item.
    [Fact]
    public void Reordering_a_lists_items_is_asked_and_keeps_its_index_references_on_the_same_items()
    {
        var a = Box("a");
        var b = Box("b", 10);
        var list = List("parts", a, b);
        var cut = Cut(new PathReference(new NodeReference(list.Id), [new IndexStep(1)]), Mm(1));
        var s = State(list, cut);
        var moved = Moves.Step(s, b.Id, -1, MoveMode.Carry);
        Assert.Equal("Move b? parts's items will be in another order.", moved.Question);
        Assert.Equal(new PathReference(new NodeReference(list.Id), [new IndexStep(0)]), moved.State.Graph[cut.Id].Arguments["target"]); // still b
    }

    // Rewritten for F4 (was Into_an_if_a_node_used_outside_is_refused_or_re_linked_to_the_ifs_output): nothing outside
    // is ever re-linked to the if's output; a plain move is refused, saying why, and a box, having no base, can't be
    // spliced.
    [Fact]
    public void Into_an_if_a_node_used_outside_is_refused_saying_why()
    {
        var branch = Node.Create(Flow.If, 1).WithName("choose").WithBlocks(Block.Of("then"), Block.Of("else"));
        var plate = Box("plate");
        var cut = Cut(new NodeReference(plate.Id), Mm(1));
        var s = State(branch, plate, Between(), cut);
        var kept = Moves.In(s, plate.Id, MoveMode.Carry);
        Assert.False(kept.Moved);
        Assert.Contains("couldn't reach it there", kept.Refused);
        Assert.Contains("can't be spliced", Moves.In(s, plate.Id, MoveMode.Splice).Refused);
    }

    // Rewritten for F4 (was A_node_used_by_one_after_it_in_its_block_cant_move_out, moved alone): carried, what uses it
    // comes out after it; spliced, a box has no base and is refused.
    [Fact]
    public void A_node_used_by_one_after_it_in_its_block_brings_it_out_and_cant_be_spliced_out()
    {
        var plate = Box("plate");
        var cut = Cut(new NodeReference(plate.Id), Mm(1));
        var group = Group("part", plate, Between(), cut);
        var spliced = Moves.Out(State(group), plate.Id, MoveMode.Splice);
        Assert.False(spliced.Moved);
        Assert.Contains("can't be spliced", spliced.Refused);
        var carried = Moves.Out(State(group), plate.Id, MoveMode.Carry);
        Assert.True(carried.Moved, carried.Refused);
        Assert.Equal([cut.Id], carried.Carried);
    }
}
