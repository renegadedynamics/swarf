using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The commands and questions for the graph as a program (C8): nodes in blocks, functions, parameters, cases.</summary>
public sealed class ProgramStateTests
{
    private static readonly Registry Registry = Registry.Default;

    private static AppState Add(AppState s, params string[] operations) =>
        operations.Aggregate(s, (st, op) => Commands.AddNode(st, Registry, op));

    /// <summary>A box, then a repeat whose body has a cylinder and a cut.</summary>
    private static (AppState State, Node Box, Node Loop) Loop()
    {
        var s = Add(AppState.Empty, "part.box", "flow.repeat");
        var box = s.Graph.Nodes[0];
        var loop = s.Graph.Nodes[1];
        s = Commands.AddInto(s, Registry, "part.cylinder", loop.Id, "body");
        s = Commands.AddInto(s, Registry, "op.cut", loop.Id, "body");
        return (s, box, s.Graph[loop.Id]);
    }

    [Fact]
    public void A_flow_node_comes_with_its_blocks()
    {
        var s = Add(AppState.Empty, "part.box", "flow.while", "value.group");
        Assert.Equal(["condition", "body"], s.Graph.Nodes[1].Blocks.Select(b => b.Name));
        Assert.Equal(["nodes"], s.Graph.Nodes[2].Blocks.Select(b => b.Name));
    }

    [Fact]
    public void Nodes_are_added_into_blocks_and_after_the_selected_node_in_the_same_block()
    {
        var (s, _, loop) = Loop();
        var body = loop.Block("body")!.Nodes;
        Assert.Equal(["part.cylinder", "op.cut"], body.Select(r => r.Operation));
        Assert.Equal(body[1].Id, s.Selected);
        Assert.Equal(2, s.Graph.Nodes.Count); // nothing was added at the top level

        // The cut's tool is the node before it, by id: in the body, the cylinder. Its target is the nearest solid above
        // that: there is none in the body, so it is the loop itself, meaning its running result (D2 of
        // docs/format-4.md, rule 2; until F3b the cylinder was its target, and it had no tool). The loop was given
        // the box before it to work on: its From (D3).
        Assert.Equal(new NodeReference(body[0].Id), body[1].Arguments["tool"]);
        Assert.Equal(new NodeReference(loop.Id), body[1].Arguments["target"]);
        Assert.Equal(new NodeReference(s.Graph.Nodes[0].Id), loop.Arguments["from"]);

        s = Commands.Select(s, body[0].Id);
        s = Commands.AddNode(s, Registry, "op.move");
        Assert.Equal(["part.cylinder", "op.move", "op.cut"], s.Graph[loop.Id].Block("body")!.Nodes.Select(r => r.Operation));
    }

    [Fact]
    public void Deleting_and_moving_stay_within_the_block()
    {
        var (s, _, loop) = Loop();
        var body = loop.Block("body")!.Nodes;
        // Rewritten for F4 (the cut was moved up alone, re-linking): the cut uses the cylinder, so neither a plain move nor
        // a splice can put it above it, and the body stays as it was.
        Assert.False(Moves.Step(s, body[1].Id, -1, MoveMode.Carry).Moved);
        Assert.False(Moves.Step(s, body[1].Id, -1, MoveMode.Splice).Moved);
        Assert.Equal(["part.cylinder", "op.cut"], s.Graph[loop.Id].Block("body")!.Nodes.Select(r => r.Operation));
        Assert.False(Moves.Step(s, body[0].Id, -1, MoveMode.Carry).Moved); // already first in its block

        s = Commands.DeleteNode(s, body[1].Id);
        Assert.Equal(body[0].Id, s.Selected); // the next in the block
        s = Commands.DeleteNode(s, body[0].Id);
        Assert.Equal(loop.Id, s.Selected); // the block is empty: its owner
        Assert.Empty(s.Graph[loop.Id].Block("body")!.Nodes);
    }

    [Fact]
    public void A_node_moves_into_the_block_above_and_out_again()
    {
        var (s, box, loop) = Loop();
        s = Commands.Select(s, loop.Id);
        s = Commands.AddNode(s, Registry, "op.move"); // after the loop, at the top level
        var moved = s.Selected!.Value;
        Assert.False(Moves.Out(s, moved, MoveMode.Splice).Moved); // not in a block

        // The move works on the loop's result, and inside it couldn't: a plain move is refused. Spliced (rewritten for F4,
        // as re-linking is gone), it works on the cut before it there, and the loop's body gives it.
        Assert.False(Moves.In(s, moved, MoveMode.Carry).Moved);
        s = Moves.In(s, moved, MoveMode.Splice).State;
        Assert.Equal(["part.cylinder", "op.cut", "op.move"], s.Graph[loop.Id].Block("body")!.Nodes.Select(r => r.Operation));
        Assert.Equal(moved, s.Selected);
        Assert.Equal("node 2, body 3", Tree.Label(s.Graph, moved));

        s = Moves.Out(s, moved, MoveMode.Splice).State;
        Assert.Equal([box.Id, loop.Id, moved], s.Graph.Nodes.Select(r => r.Id));
        Assert.False(Moves.In(s, box.Id, MoveMode.Splice).Moved); // nothing above it with blocks
        Assert.Equal(3, Commands.Undo(s).Graph[loop.Id].Block("body")!.Nodes.Count); // each move is one undo step
    }

    [Fact]
    public void Moving_through_the_nodes_goes_into_blocks()
    {
        var (s, box, loop) = Loop();
        s = Commands.Select(s, box.Id);
        var order = new List<NodeId?> { s.Selected };
        for (var i = 0; i < 4; i++)
        {
            s = Commands.SelectBy(s, 1);
            order.Add(s.Selected);
        }

        var body = loop.Block("body")!.Nodes;
        Assert.Equal([box.Id, loop.Id, body[0].Id, body[1].Id, body[1].Id], order);
    }

    [Fact]
    public void Nodes_are_labelled_and_see_what_C7_says()
    {
        var (s, box, loop) = Loop();
        var cut = loop.Block("body")!.Nodes[1];
        Assert.Equal("node 2", Tree.Label(s.Graph, loop.Id));
        Assert.Equal("node 2, body 2", Tree.Label(s.Graph, cut.Id));

        var visible = Tree.Visible(s.Graph, cut.Id);
        Assert.Equal([(loop.Block("body")!.Nodes[0].Id, false), (loop.Id, true), (box.Id, false)], visible.Select(v => (v.Node.Id, v.Owner)));
        Assert.Equal(loop.Id, Tree.Before(s.Graph, loop.Block("body")!.Nodes[0].Id)); // a loop's first node has the loop before it: its running result
        Assert.Equal(box.Id, Tree.Before(s.Graph, loop.Id));
        Assert.Equal([loop.Id], Tree.Loops(s.Graph, cut.Id).Select(r => r.Id));
    }

    [Fact]
    public void A_node_with_blocks_depends_on_their_last_nodes_and_a_loop_variable_on_its_loop()
    {
        var (s, _, loop) = Loop();
        var cylinder = loop.Block("body")!.Nodes[0];
        var cut = loop.Block("body")!.Nodes[1];
        s = Commands.SetArgument(s, cylinder.Id, "height", new LoopVariable(loop.Id));
        var dependencies = new Dependencies(s.Graph);
        Assert.Contains(cut.Id, dependencies.Uses(loop.Id));
        Assert.Contains(loop.Id, dependencies.Uses(cylinder.Id));
        Assert.Contains(cylinder.Id, dependencies.Uses(cut.Id));
    }

    [Fact]
    public void A_new_function_is_edited_and_its_nodes_go_into_its_body()
    {
        var s = Add(AppState.Empty, "part.box");
        s = Commands.NewFunction(s, "Hole");
        var f = Assert.Single(s.Graph.Functions);
        Assert.StartsWith(Function.Prefix, f.Id, StringComparison.Ordinal); // never made from its name (C14): a function's
        Assert.NotEqual("fn.hole", f.Id);                                   // memory is its own, not its name's
        Assert.Equal(f.Id, s.Editing);

        s = Add(s, "part.cylinder", "op.cut");
        Assert.Single(s.Graph.Nodes);
        Assert.Equal(["part.cylinder", "op.cut"], s.Graph.Function(f.Id)!.Body.Select(r => r.Operation));
        Assert.Equal("Hole, node 2", Tree.Label(s.Graph, s.Selected!.Value));

        // A second function of the same name gets its own id; undoing it stops editing it.
        var before = Commands.EditFunction(s, null);
        var again = Commands.NewFunction(before, "Hole");
        Assert.NotEqual(f.Id, again.Editing);
        Assert.Null(Commands.Undo(again).Editing);
    }

    [Fact]
    public void A_function_is_called_like_an_operation_with_its_inputs_defaults()
    {
        var s = Commands.NewFunction(AppState.Empty, "Plate");
        var f = s.Graph.Function(s.Editing!)!;
        s = Commands.SetFunction(s, f with { Inputs = [new FunctionInput("size", ValueKind.Number, Dimension.Length, new Literal(new NumberValue(20, Dimension.Length)))] });
        s = Commands.EditFunction(s, null);
        s = Commands.AddNode(s, Registry, f.Id);
        var call = Assert.Single(s.Graph.Nodes);
        Assert.Equal(f.Id, call.Operation);
        Assert.Equal(new Literal(new NumberValue(20, Dimension.Length)), call.Arguments["size"]);
        Assert.Equal("Plate: 20 mm", NodeText.Describe(s.Graph, Registry, call));
    }

    [Fact]
    public void Renaming_or_removing_an_input_carries_its_calls_so_the_file_still_opens()
    {
        // A call giving an input its function hasn't got is refused on opening (review of #149): calls follow.
        var s = Commands.NewFunction(AppState.Empty, "Plate");
        var f = s.Graph.Function(s.Editing!)!;
        var size = new FunctionInput("size", ValueKind.Number, Dimension.Length, new Literal(new NumberValue(20, Dimension.Length)));
        var depth = new FunctionInput("depth", ValueKind.Number, Dimension.Length, new Literal(new NumberValue(2, Dimension.Length)));
        s = Commands.SetFunction(s, f with { Inputs = [size, depth] });
        s = Commands.AddNode(s, Registry, "part.box"); // into the body, being edited
        f = s.Graph.Function(f.Id)!;
        s = Commands.SetFunction(s, f with { Body = [f.Body[0].WithArgument("length", new Input("size"))] });
        s = Commands.EditFunction(s, null);
        s = Commands.AddNode(s, Registry, f.Id);
        var call = s.Graph.Nodes[^1].Id;

        f = s.Graph.Function(f.Id)!;
        s = Commands.SetFunction(s, f with { Inputs = [size with { Name = "width" }, depth] });
        Assert.Equal(["depth", "width"], s.Graph[call].Arguments.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(new Input("width"), s.Graph.Function(f.Id)!.Body[0].Arguments["length"]);

        f = s.Graph.Function(f.Id)!;
        s = Commands.SetFunction(s, f with { Inputs = [f.Inputs[0]] });
        Assert.Equal(["width"], s.Graph[call].Arguments.Keys);
        Assert.Equal(GraphFileText(s.Graph), GraphFileText(Core.Files.GraphFile.Read(GraphFileText(s.Graph))));

        // Two inputs of one name aren't made at all.
        f = s.Graph.Function(f.Id)!;
        Assert.Same(s, Commands.SetFunction(s, f with { Inputs = [f.Inputs[0], f.Inputs[0]] }));
    }

    private static string GraphFileText(Graph graph) => Core.Files.GraphFile.Write(graph);

    [Fact]
    public void Only_top_level_numbers_matter_as_parameters_and_the_flag_is_one_undo_step()
    {
        var s = Add(AppState.Empty, "value.number");
        var id = s.Graph.Nodes[0].Id;
        s = Commands.SetParameter(s, id, true);
        Assert.True(s.Graph[id].IsParameter);
        Assert.Same(s, Commands.SetParameter(s, id, true));
        Assert.False(Commands.Undo(s).Graph[id].IsParameter);
    }

    [Fact]
    public void Cases_are_added_before_the_default_and_removed()
    {
        var s = Add(AppState.Empty, "flow.switch");
        var id = s.Graph.Nodes[0].Id;
        s = Commands.AddCase(s, id, "round");
        s = Commands.AddCase(s, id, "square");
        Assert.Same(s, Commands.AddCase(s, id, "round"));
        Assert.Equal(["case round", "case square", "default"], s.Graph[id].Blocks.Select(b => b.Name));
        s = Commands.RemoveBlock(s, id, "case round");
        Assert.Equal(["case square", "default"], s.Graph[id].Blocks.Select(b => b.Name));
    }

    [Fact]
    public void A_reference_into_an_object_names_it_and_reads_as_a_path()
    {
        var s = Add(AppState.Empty, "value.group");
        var obj = s.Graph.Nodes[0].Id;
        s = Commands.AddInto(s, Registry, "value.number", obj, "nodes");
        var length = s.Selected!.Value;
        s = Commands.Rename(s, length, "length");
        s = Commands.Select(s, obj);
        s = Commands.AddNode(s, Registry, "part.box");
        var box = s.Selected!.Value;
        s = Commands.Reference(s, Registry, box, "length", obj, [new NameStep("length")]);
        Assert.Equal("group1", s.Graph[obj].Name);
        Assert.Equal("Box: group1.length × 10 mm × 10 mm", NodeText.Describe(s.Graph, Registry, s.Graph[box]));

        // A node can't point at one it can't see: a node inside the group, from below it.
        Assert.Same(s, Commands.Reference(s, Registry, box, "width", length));
    }

    [Fact]
    public void A_name_cant_reach_into_objects_or_clash_with_a_function_body_node()
    {
        var s = Add(AppState.Empty, "part.box");
        Assert.NotNull(Commands.CheckName(s.Graph, s.Graph.Nodes[0].Id, "a.b"));
        s = Commands.NewFunction(s, "Hole");
        s = Add(s, "part.cylinder");
        s = Commands.Rename(s, s.Selected!.Value, "pin");
        var message = Commands.CheckName(s.Graph, s.Graph.Nodes[0].Id, "pin");
        Assert.Equal("Hole, node 1 is already called \"pin\".", message);
    }

    [Fact]
    public async Task The_store_previews_a_functions_body_with_its_inputs_defaults()
    {
        var pumped = new PumpedStore();
        pumped.Dispatch(s => Commands.NewFunction(s, "Peg"));
        var f = pumped.State.Graph.Function(pumped.State.Editing!)!;
        pumped.Dispatch(s => Commands.SetFunction(s, f with
        {
            Inputs = [new FunctionInput("diameter", ValueKind.Number, Dimension.Length, new Literal(new NumberValue(4, Dimension.Length)))],
        }));
        pumped.Dispatch(s => Commands.AddNode(s, Registry, "part.cylinder"));
        var cylinder = pumped.State.Selected!.Value;
        pumped.Dispatch(s => Commands.SetArgument(s, cylinder, "diameter", new Input("diameter")));
        await pumped.Settle();
        var part = Assert.IsType<PartValue>(pumped.State.ResultOf(cylinder)).Part;
        Assert.Equal(Math.PI * 4 * 10, part.Volume, 3);
    }

    [Fact]
    public void A_name_inside_an_object_is_qualified_by_the_object_for_the_picker()
    {
        // C7: names don't leak out of groups, so the inspector's picker shows a lid's body as lid.body beside the body
        // at the top, and the two can't be mistaken.
        var s = Add(AppState.Empty, "part.box", Flow.Group);
        var body = s.Graph.Nodes[0];
        var lid = s.Graph.Nodes[1];
        s = Commands.Rename(s, body.Id, "body");
        s = Commands.Rename(s, lid.Id, "lid");
        s = Commands.AddInto(s, Registry, "part.box", lid.Id, "nodes");
        var inner = s.Graph[lid.Id].Block("nodes")!.Nodes[0];
        s = Commands.Rename(s, inner.Id, "body");

        Assert.Equal("body", Tree.QualifiedName(s.Graph, body.Id));
        Assert.Equal("lid.body", Tree.QualifiedName(s.Graph, inner.Id));
        Assert.Equal("lid", Tree.QualifiedName(s.Graph, lid.Id));
    }
}
