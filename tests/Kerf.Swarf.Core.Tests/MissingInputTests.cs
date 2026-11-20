using System.Text;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The missing input (D2 of docs/format-4.md): an argument that says what an input was before its source was deleted.
/// It always works out to its node's own error, never to the parameter's default; it is written to the file and read
/// back; and with it no edit leaves a reference to something that isn't there, so the reader and every save refuse a
/// reference to a node, an input or a loop's variable that doesn't exist. And the two faults found with it: a file that
/// begins with a byte-order mark opens, and Swarf never writes one.
/// </summary>
public sealed class MissingInputTests
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private static string File(string nodes, string more = "") =>
        $$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{more}} "nodes": [ {{nodes}} ] }""";

    [Fact]
    public async Task A_missing_input_is_its_nodes_error_and_never_the_default()
    {
        // A box whose length was plate.length, the plate since deleted: the default, 10 mm, must not stand in.
        var box = Node("part.box", ("length", new Missing("plate.length", "plate")), ("width", Mm(20)), ("height", Mm(10)));
        var results = await new Evaluator().Evaluate(Graph.Of(box), Token);
        var error = Assert.IsType<ErrorValue>(results[box.Id]);
        Assert.Equal(Evaluator.MissingInputCode, error.Code);
        Assert.Equal("Length needs a length: plate was deleted.", error.Message);
        Assert.Equal("It was plate.length. Give Length something else, or undo the delete.", error.Try);
        Assert.Equal(box.Id, error.Cause);
    }

    [Theory]
    [InlineData("flow.repeat", "count", "Count needs a plain number: holes was deleted.")]
    [InlineData("flow.if", "condition", "Condition needs a yes or no: holes was deleted.")]
    [InlineData("op.move", "shape", "Shape needs a solid: holes was deleted.")]
    [InlineData("list.count", "list", "List needs a list: holes was deleted.")]
    [InlineData("select.edges", "shape", "Shape needs a solid or a sketch: holes was deleted.")]
    public async Task It_says_what_the_input_needs(string operation, string parameter, string expected)
    {
        var node = Node(operation, (parameter, new Missing("holes", "holes")));
        var results = await new Evaluator().Evaluate(Graph.Of(node), Token);
        Assert.Equal(expected, Assert.IsType<ErrorValue>(results[node.Id]).Message);
    }

    [Fact]
    public async Task What_waits_on_it_names_it_as_the_cause()
    {
        var box = Node("part.box", ("length", new Missing("plate.length", "plate")));
        var moved = Node("op.move", ("shape", Ref(box)), ("by", Vector(1, 0, 0)));
        var results = await new Evaluator().Evaluate(Graph.Of(box, moved), Token);
        var waiting = Assert.IsType<ErrorValue>(results[moved.Id]);
        Assert.True(waiting.IsNotRun);
        Assert.Equal(box.Id, waiting.Cause);
    }

    [Fact]
    public async Task Is_error_doesnt_take_a_missing_input_for_a_failure_to_test()
    {
        // "Is error" accepts an error, to test it. A missing input is the node's own fault, not a value that failed:
        // it must not come out as "yes, it failed".
        var test = Node("value.is-error", ("value", new Missing("cut1", "cut1")));
        var results = await new Evaluator().Evaluate(Graph.Of(test), Token);
        Assert.Equal(Evaluator.MissingInputCode, Assert.IsType<ErrorValue>(results[test.Id]).Code);
    }

    [Fact]
    public async Task An_if_whose_From_is_missing_fails_itself_and_its_branches_wait_on_it()
    {
        // From may be left out, and an if does without it; one whose From was deleted is not the same thing, and says so
        // whether or not a branch uses what it worked on.
        var inside = Box(1, 1, 1);
        var choice = Node("flow.if", ("condition", new Literal(new BooleanValue(true))), ("from", new Missing("plate", "plate")))
            .WithBlocks(Block.Of("then", inside), Block.Of("else"));
        var results = await new Evaluator().Evaluate(Graph.Of(choice), Token);
        var error = Assert.IsType<ErrorValue>(results[choice.Id]);
        Assert.Equal("From needs a value: plate was deleted.", error.Message);
        var waiting = Assert.IsType<ErrorValue>(results[inside.Id]);
        Assert.True(waiting.IsNotRun);
        Assert.Equal(choice.Id, waiting.Cause);
    }

    [Fact]
    public async Task One_number_of_a_vector_can_be_missing()
    {
        var moved = Node("op.move", ("shape", Up), ("by", Operations.Literals.Vector(new Missing("gap", "gap"), Mm(0), Mm(0))));
        var graph = Linked(Box(1, 1, 1), moved);
        var results = await new Evaluator().Evaluate(graph, Token);
        Assert.Equal("X needs a length: gap was deleted.", Assert.IsType<ErrorValue>(results[graph.Nodes[1].Id]).Message);
    }

    [Fact]
    public void It_is_written_to_the_file_and_read_back()
    {
        var box = Node("part.box", ("length", new Missing("plate.length", "plate")));
        var json = GraphFile.Write(Graph.Of(box));
        Assert.Contains("\"missing\": {", json);
        Assert.Contains("\"was\": \"plate.length\"", json);
        Assert.Contains("\"deleted\": \"plate\"", json);
        var read = GraphFile.Read(json);
        Assert.Equal(new Missing("plate.length", "plate"), read.Nodes[0].Arguments["length"]);
        Assert.Equal(json, GraphFile.Write(read));
    }

    [Theory]
    [InlineData("""{ "missing": "plate" }""", "node 1, argument \"length\": \"missing\" must be an object, saying what the input was and what was deleted.")]
    [InlineData("""{ "missing": { "was": "plate.length" } }""", "node 1, argument \"length\", its missing input: \"deleted\" is missing.")]
    [InlineData("""{ "missing": { "was": "plate.length", "deleted": "plate", "why": "x" } }""", "node 1, argument \"length\", its missing input: unknown field \"why\".")]
    [InlineData("""{ "missing": { "was": "", "deleted": "plate" } }""", "node 1, argument \"length\": a missing input says what it was and what was deleted, and one of them is empty.")]
    public void A_missing_input_that_doesnt_say_both_things_is_refused(string argument, string expected)
    {
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(File($$"""{ "id": "a", "operation": "part.box", "arguments": { "length": {{argument}} } }""")));
        Assert.Equal(expected, e.Message);
    }

    [Fact]
    public void The_export_refuses_it_saying_what_went()
    {
        var box = Node("part.box", ("length", new Missing("plate.length", "plate")));
        var e = Assert.Throws<ExportException>(() => CSharpExport.Export(Graph.Of(box)));
        Assert.Contains("plate was deleted, and nothing was given in its place (it was plate.length)", e.Message);
    }

    // ----- A reference to what isn't there is refused, on opening and on saving

    [Theory]
    [InlineData("""{ "id": "a", "operation": "part.box", "arguments": { "length": { "node": "gone" } } }""",
        "node 1, argument \"length\": it refers to a node, \"gone\", that isn't in the file.")]
    [InlineData("""{ "id": "a", "operation": "part.box", "arguments": { "length": { "path": { "root": { "node": "gone" }, "steps": [ "length" ] } } } }""",
        "node 1, argument \"length\", the path's root: it refers to a node, \"gone\", that isn't in the file.")]
    [InlineData("""{ "id": "a", "operation": "op.fillet", "arguments": { "edges": { "call": "select.edges", "arguments": { "shape": { "node": "gone" } } } } }""",
        "node 1, argument \"edges\", argument \"shape\": it refers to a node, \"gone\", that isn't in the file.")]
    [InlineData("""{ "id": "a", "operation": "value.vector", "arguments": { "x": { "loop": "nowhere" } } }""",
        "node 1, argument \"x\": it takes the variable of a loop, \"nowhere\", that isn't in the file.")]
    [InlineData("""{ "id": "a", "operation": "part.box", "arguments": {} }, { "id": "b", "operation": "value.vector", "arguments": { "x": { "loop": "a" } } }""",
        "node 2, argument \"x\": it takes the variable of a loop, \"a\", but that node isn't a loop.")]
    [InlineData("""{ "id": "a", "operation": "part.box", "arguments": { "length": { "input": "size" } } }""",
        "node 1, argument \"length\": it takes a function's input, \"size\", and it isn't in a function.")]
    public void A_reference_to_a_node_an_input_or_a_loop_that_isnt_there_is_refused_on_opening(string nodes, string expected)
    {
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(File(nodes)));
        Assert.Equal(expected, e.Message);
    }

    // What became of a missing input's source is read as strictly as the rest of the file: only what the writer writes.
    [Theory]
    [InlineData("\"was lost\"", "node 1, argument \"length\", its missing input: \"gone\" must be \"can't be seen where this was pasted\", or left out where it was deleted, not \"was lost\".")]
    [InlineData("\"was deleted\"", "node 1, argument \"length\", its missing input: \"gone\" must be \"can't be seen where this was pasted\", or left out where it was deleted, not \"was deleted\".")]
    [InlineData("3", "node 1, argument \"length\", its missing input: \"gone\" must be \"can't be seen where this was pasted\", or left out where it was deleted, not 3.")]
    public void A_missing_inputs_gone_other_than_what_the_writer_writes_is_refused(string gone, string expected)
    {
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(File(
            $$"""{ "id": "a", "operation": "part.box", "arguments": { "length": { "missing": { "was": "size", "deleted": "size", "gone": {{gone}} } } } }""")));
        Assert.Equal(expected, e.Message);

        // What it does write reads back.
        var pasted = Node("part.box", ("length", new Missing("size", "size", Missing.NotWherePasted)));
        Assert.Equal(new Missing("size", "size", Missing.NotWherePasted), GraphFile.Read(GraphFile.Write(Graph.Of(pasted))).Nodes[0].Arguments["length"]);
    }

    [Fact]
    public void An_input_a_function_doesnt_have_is_refused_on_opening()
    {
        var json = File("", """
            "functions": [ { "id": "fn.hole", "name": "Hole", "inputs": [ { "name": "shape", "kind": "part" } ],
                             "nodes": [ { "id": "a", "operation": "part.cylinder", "arguments": { "radius": { "input": "radius" } } } ] } ],
            """);
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
        Assert.Equal("function \"Hole\", node 1, argument \"radius\": it takes the input \"radius\", which its function doesn't have.", e.Message);
    }

    [Fact]
    public void A_graph_holding_one_isnt_saved_and_the_save_says_which_node()
    {
        // No edit leaves one (D2), so a graph that holds one came from a fault in Swarf: it is refused before a byte is
        // written, where a maker's file would otherwise be overwritten with one that won't open.
        var moved = Node("op.move", ("shape", new NodeReference(new NodeId("gone")))).Named("moved");
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Write(Graph.Of(moved)));
        Assert.Contains("node \"moved\", argument \"shape\": it refers to a node, \"gone\", that isn't in the file.", e.Message);
    }

    // Rewritten for F4 (was A_reference_to_a_node_that_is_there_but_cant_be_seen_still_opens): no edit leaves a reference
    // its node can't see, so a file holding one, or a loop's count used outside the loop, is refused, naming where.
    [Fact]
    public void A_reference_to_a_node_that_is_there_but_cant_be_seen_is_refused()
    {
        var below = File("""
            { "id": "a", "name": "moved", "operation": "op.move", "arguments": { "shape": { "node": "b" } } },
            { "id": "b", "name": "plate", "operation": "part.box", "arguments": {} }
            """);
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(below));
        Assert.Contains("node \"moved\", argument \"shape\": it refers to \"plate\", which it can't see", e.Message);

        // Inside another node's block, out of sight; and a loop's count outside it.
        var inside = File("""
            { "id": "g", "name": "parts", "operation": "value.group", "arguments": {}, "blocks": [ { "name": "nodes", "nodes": [
              { "id": "b", "name": "plate", "operation": "part.box", "arguments": {} } ] } ] },
            { "id": "a", "name": "moved", "operation": "op.move", "arguments": { "shape": { "node": "b" } } }
            """);
        Assert.Contains("which it can't see", Assert.Throws<GraphFileException>(() => GraphFile.Read(inside)).Message);

        // Seen: above it, its own owner, and above the owner.
        var seen = File("""
            { "id": "b", "name": "plate", "operation": "part.box", "arguments": {} },
            { "id": "l", "name": "loop", "operation": "flow.repeat", "arguments": { "from": { "node": "b" } }, "blocks": [ { "name": "body", "nodes": [
              { "id": "a", "operation": "op.move", "arguments": { "shape": { "node": "l" } } },
              { "id": "c", "operation": "op.move", "arguments": { "shape": { "node": "b" } } } ] } ] }
            """);
        Assert.Equal(2, GraphFile.Read(seen).Nodes.Count);
    }

    [Fact]
    public async Task A_missing_input_left_by_a_paste_says_so_not_that_it_was_deleted_and_keeps_it_in_the_file()
    {
        // F4 of docs/format-4.md: a pasted node whose input used what can't be seen where it landed.
        var box = Node("part.box", ("length", new Missing("size", "size", Missing.NotWherePasted)), ("width", Mm(20)), ("height", Mm(10)));
        var error = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(Graph.Of(box), Token))[box.Id]);
        Assert.Equal("Length needs a length: size can't be seen where this was pasted.", error.Message);
        Assert.Contains("undo the paste", error.Try);
        var again = GraphFile.Read(GraphFile.Write(Graph.Of(box)));
        Assert.Equal(new Missing("size", "size", Missing.NotWherePasted), again.Nodes[0].Arguments["length"]);
        Assert.DoesNotContain("\"gone\"", GraphFile.Write(Graph.Of(Node("part.box", ("length", new Missing("size", "size"))))));
    }

    // ----- A byte-order mark

    [Fact]
    public void A_file_that_begins_with_a_byte_order_mark_opens()
    {
        // Some Windows editors write one at the start of a UTF-8 file. JSON's parser refuses it; the file is the same file.
        var json = File("""{ "id": "a", "operation": "part.box", "arguments": {} }""");
        byte[] marked = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(json)];
        Assert.Single(GraphFile.Read(marked).Nodes);
        Assert.Single(GraphFile.Read(new MemoryStream(marked)).Nodes);
        Assert.Single(GraphFile.Read('﻿' + json).Nodes);
        // Only at the start: one anywhere else isn't part of a file Swarf knows.
        Assert.Throws<GraphFileException>(() => GraphFile.Read(json.Replace("\"nodes\"", "﻿\"nodes\"", StringComparison.Ordinal)));
    }

    [Fact]
    public void Swarf_never_writes_a_byte_order_mark()
    {
        var graph = Graph.Of(Box(1, 2, 3));
        using var stream = new MemoryStream();
        GraphFile.Write(graph, stream);
        var bytes = stream.ToArray();
        Assert.Equal((byte)'{', bytes[0]);
        Assert.Equal('{', GraphFile.Write(graph)[0]);
        // And a file read with one is written back without it.
        byte[] marked = [0xEF, 0xBB, 0xBF, .. bytes];
        Assert.Equal('{', GraphFile.Write(GraphFile.Read(marked))[0]);
    }
}
