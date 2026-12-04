using System.Text.RegularExpressions;
using Kerf;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>The <c>.swarf</c> file (C13): format 4, read strictly (docs/format-4.md, D16). It round-trips, older formats
/// and other drafts are refused saying why, and anything it doesn't know is refused naming it and where.</summary>
public sealed class FileTests
{
    /// <summary>A graph with every kind of argument: numbers in each unit, choices, a vector, names, references to
    /// nodes and an inline call; a parameter and an assistant's mark.</summary>
    private static Graph Everything()
    {
        var width = Node("value.number", ("value", Mm(30))).Named("width") with { IsParameter = true };
        var turn = Node("value.number", ("kind", Choice("angle")), ("value", Deg(15))).Named("turn");
        var box = Node("part.box", ("length", Ref(width)), ("width", Mm(20)), ("height", Mm(10))).Named("block") with { ByAssistant = true };
        var fillet = Node("op.fillet", ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)));
        var rotated = Node("op.rotate", ("shape", Up), ("axis", AxisOf("Z")), ("angle", Ref(turn)));
        var moved = Node("op.move", ("shape", Up), ("by", Vector(1.5, -2, 0.25)));
        return Linked(width, turn, box, fillet, rotated, moved);
    }

    /// <summary>A file of format 4 at this build's draft, holding these nodes (and anything else given).</summary>
    private static string File(string nodes, string more = "") =>
        $$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{FileSettings.Or(more)}} "nodes": [ {{nodes}} ] }""";

    private const string Box = """{ "id": "a", "operation": "part.box", "arguments": {} }""";

    [Fact]
    public async Task A_graph_survives_writing_and_reading_and_gives_the_same_result()
    {
        var graph = Everything();
        var json = GraphFile.Write(graph);
        var read = GraphFile.Read(json);

        Assert.Equal(json, GraphFile.Write(read));
        Assert.Equal(graph.Nodes.Select(r => (r.Id, r.Name, r.Operation, r.IsParameter, r.ByAssistant)),
                     read.Nodes.Select(r => (r.Id, r.Name, r.Operation, r.IsParameter, r.ByAssistant)));

        var token = TestContext.Current.CancellationToken;
        var a = (PartValue)(await new Evaluator().Evaluate(graph, token))[graph.Nodes[^1].Id];
        var b = (PartValue)(await new Evaluator().Evaluate(read, token))[read.Nodes[^1].Id];
        Assert.Equal(a.Part.Volume, b.Part.Volume);
    }

    [Fact]
    public void The_file_is_readable_JSON_with_units_ids_and_settings()
    {
        var graph = Everything();
        var json = GraphFile.Write(graph);
        Assert.Contains("\"format\": \"swarf\"", json);
        Assert.Contains("\"version\": 4", json);
        Assert.Contains($"\"draft\": {GraphFile.Draft}", json);
        Assert.Matches("\"settings\": \\{\\s*\"units\": \\{\\s*\"length\": \"mm\"\\s*\\},\\s*\"export\": \\{\\s*\"tolerance\": \\{\\s*\"number\": 0.01,\\s*\"unit\": \"mm\"\\s*\\},\\s*\"angle\": \\{\\s*\"number\": 15,\\s*\"unit\": \"deg\"\\s*\\}\\s*\\}\\s*\\}", json);
        Assert.Contains("\"parameter\": {}", json);
        Assert.Contains("\"unit\": \"mm\"", json);
        Assert.Contains("\"unit\": \"deg\"", json);
        // Every input that is another node's result is a reference by its id (D1): the shape the fillet's selector
        // selects of, the box.
        Assert.Matches($"\"of\": \\{{\\s*\"node\": \"{graph.Nodes[2].Id}\"", json);
        Assert.DoesNotContain("above", json, StringComparison.Ordinal);
        // A selector is an argument of its own kind (D4), with its four fields, never a call.
        Assert.Contains("\"select\": \"edges\"", json);
        Assert.Contains("\"step\": \"group\"", json);
        Assert.Contains("\"expect\": \"unset\"", json);
        Assert.DoesNotContain("\"call\": \"select.edges\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("volume", json, StringComparison.OrdinalIgnoreCase); // results are never saved
    }

    [Fact]
    public void A_version_is_written_only_when_it_isnt_1()
    {
        // Every operation is at 1 in format 4, so no node of a new file names a version; the file's own does.
        Assert.Single(Regex.Matches(GraphFile.Write(Everything()), "\"version\""));
    }

    [Fact]
    public void Every_operation_is_at_version_1()
    {
        // Format 4 starts every operation again at 1 (D16); a version rises, with a migration, only from 1.0.
        Assert.All(Operations.Registry.Default.All, op => Assert.Equal(1, op.Version));
    }

    [Fact]
    public void A_choice_is_stored_by_its_key_and_read_back_by_it()
    {
        // The words shown can change; the key can't (D15). "To a depth" is written to-depth, and comes back as it went.
        var hole = Node("op.hole", ("extent", Choice("to-depth")), ("depth", Mm(3)), ("kind", Choice("countersunk")));
        var json = GraphFile.Write(Linked(hole));
        Assert.Contains("\"choice\": \"to-depth\"", json);
        Assert.Contains("\"choice\": \"countersunk\"", json);
        Assert.DoesNotContain("To a depth", json);

        var read = GraphFile.Read(json).Nodes[0];
        Assert.Equal(new ChoiceValue("to-depth"), Assert.IsType<Literal>(read.Arguments["extent"]).Value);
        Assert.Equal(new ChoiceValue("countersunk"), Assert.IsType<Literal>(read.Arguments["kind"]).Value);
    }

    [Fact]
    public void A_function_with_its_inputs_and_a_call_round_trips()
    {
        var body = Node("part.box", ("length", new Input("size")), ("width", Mm(5)), ("height", Mm(5)));
        var input = new FunctionInput("size", ValueKind.Number, Dimension.Length, new Literal(new NumberValue(4, Dimension.Length)));
        var function = new Function("fn.cube", "Cube", SchematiqList.Create(input), SchematiqList.Create(body));
        var graph = Linked(Node("fn.cube", ("size", Mm(6)))) with { Functions = SchematiqList.Create(function) };
        var json = GraphFile.Write(graph);
        Assert.Equal(json, GraphFile.Write(GraphFile.Read(json)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void An_older_format_is_refused_with_one_plain_message(int version)
    {
        // As Swarf 0.1 (1, 2) and 0.2's development builds (3) wrote them; none is converted (owner, 19 November 2026).
        var json = $$"""{ "format": "swarf", "version": {{version}}, "rows": [ { "id": "a", "operation": "part.box", "version": 1, "arguments": {} } ] }""";
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
        Assert.Equal(
            $"This file is in format {version}, made by an earlier Swarf. This Swarf reads format 4 only, and doesn't convert older files: " +
            "open it in the Swarf that made it.",
            e.Message);
    }

    [Fact]
    public void A_format_3_file_as_0_2s_builds_saved_it_is_refused()
    {
        const string json = """
            { "format": "swarf", "version": 3,
              "nodes": [ { "id": "mcqe73p2a6", "operation": "part.box", "version": 1, "arguments": { "length": { "number": 80, "unit": "mm" } } } ] }
            """;
        Assert.Contains("format 3, made by an earlier Swarf", Assert.Throws<GraphFileException>(() => GraphFile.Read(json)).Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(34)]
    [InlineData(99)]
    public void Another_draft_is_refused_as_a_development_builds(int draft)
    {
        var json = $$"""{ "format": "swarf", "version": 4, "draft": {{draft}}, {{FileSettings.Json}} "nodes": [] }""";
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
        Assert.Equal(
            $"This file was made by a development build of Swarf (format 4, draft {draft}); this build reads drafts {GraphFile.EarlierDraft} and {GraphFile.Draft} only. " +
            "Open it in the build that made it.",
            e.Message);
    }

    [Fact]
    public void Format_4_with_no_draft_is_refused_as_newer()
    {
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read("""{ "format": "swarf", "version": 4, "nodes": [] }"""));
        Assert.Contains("format 4 as released, newer than this development build", e.Message);
    }

    [Theory]
    [InlineData("not json", "isn't valid JSON")]
    [InlineData("""{ "format": "other", "version": 4, "nodes": [] }""", "\"format\" isn't \"swarf\"")]
    [InlineData("""{ "format": "swarf", "version": 99, "nodes": [] }""", "newer than this Swarf reads")]
    [InlineData("""{ "format": "swarf", "version": 0, "nodes": [] }""", "Unknown format version 0.")]
    public void A_file_that_isnt_this_format_says_why(string json, string expected)
    {
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
        Assert.Contains(expected, e.Message);
    }

    public static TheoryData<string, string> Unknowns => new()
    {
        // A field of the file, of a node, of an argument, of a block, of a function and of an input.
        { File(Box, """ "colour": "red", """), "the file: unknown field \"colour\"." },
        { File("""{ "id": "a", "operation": "part.box", "arguments": {}, "locked": true }"""), "node 1: unknown field \"locked\"." },
        {
            File("""{ "id": "a", "operation": "part.box", "arguments": { "length": { "number": 3, "unit": "mm", "tolerance": 0.1 } } }"""),
            "node 1, argument \"length\": unknown field \"tolerance\"."
        },
        {
            File("""{ "id": "a", "operation": "value.group", "arguments": {}, "blocks": [ { "name": "nodes", "nodes": [], "open": true } ] }"""),
            "node 1, block \"nodes\": unknown field \"open\"."
        },
        {
            File(Box, """ "functions": [ { "id": "fn.f", "name": "F", "inputs": [], "nodes": [], "pure": true } ], """),
            "function \"F\": unknown field \"pure\"."
        },
        {
            File(Box, """ "functions": [ { "id": "fn.f", "name": "F", "inputs": [ { "name": "w", "kind": "number", "hint": "x" } ], "nodes": [] } ], """),
            "function \"F\", input \"w\": unknown field \"hint\"."
        },
        // An operation, in a node and in an inline call.
        { File("""{ "id": "a", "operation": "part.gear", "arguments": {} }"""), "node 1: unknown operation \"part.gear\"." },
        {
            File("""{ "id": "a", "operation": "op.fillet", "arguments": { "edges": { "call": "select.loops", "arguments": {} } } }"""),
            "node 1, argument \"edges\": unknown operation \"select.loops\"."
        },
        // A parameter, of a node and of a call.
        {
            File("""{ "id": "a", "operation": "part.box", "arguments": { "depth": { "number": 3, "unit": "mm" } } }"""),
            "node 1, argument \"depth\": Box has no parameter \"depth\"."
        },
        {
            File("""{ "id": "a", "operation": "op.move", "arguments": { "by": { "call": "value.vector", "arguments": { "w": { "number": 1, "unit": "mm" } } } } }"""),
            "node 1, argument \"by\", argument \"w\": Vector has no parameter \"w\"."
        },
        // A choice's key, including the words a format 3 file stored.
        {
            File("""{ "id": "a", "operation": "op.split", "arguments": { "keep": { "choice": "W" } } }"""),
            "node 1, argument \"keep\": \"W\" isn't one of Keep's choices (top, bottom, both)."
        },
        // A plane or an axis written in is a standard one, by its key (D10); a choice is no longer one.
        {
            File("""{ "id": "a", "operation": "op.rotate", "arguments": { "axis": { "axis": "W" } } }"""),
            "node 1, argument \"axis\": \"W\" isn't a standard axis (X, Y or Z); any other axis is made by a call, such as axis.through."
        },
        {
            File("""{ "id": "a", "operation": "op.mirror", "arguments": { "plane": { "plane": "xy" } } }"""),
            "node 1, argument \"plane\": \"xy\" isn't a standard plane (XY, XZ or YZ); any other plane is made by a call, such as plane.offset."
        },
        {
            File("""{ "id": "a", "operation": "op.rotate", "arguments": { "axis": { "choice": "z" } } }"""),
            "node 1, argument \"axis\": Axis takes an axis, not a choice."
        },
        {
            File("""{ "id": "a", "operation": "op.extrude", "arguments": { "result": { "choice": "New solid" } } }"""),
            "node 1, argument \"result\": \"New solid\" isn't one of Result's choices (new, join, cut, intersect)."
        },
        // A block, a setting, a version and what a parameter holds.
        {
            File("""{ "id": "a", "operation": "flow.if", "arguments": {}, "blocks": [ { "name": "otherwise", "nodes": [] } ] }"""),
            "node 1: If has no block \"otherwise\"."
        },
        { File(Box, """ "settings": { "colour": "red" }, """), "settings: unknown setting \"colour\"." },
        { File(Box, """ "settings": { "units": { "length": "mm", "angle": "rad" } }, """), "settings, units: unknown field \"angle\"." },
        {
            File("""{ "id": "a", "operation": "part.box", "version": 2, "arguments": {} }"""),
            "node 1: Box (part.box) is at version 2 here, but this Swarf has only version 1."
        },
        {
            File("""{ "id": "a", "parameter": { "range": [0, 1] }, "operation": "value.number", "arguments": {} }"""),
            "node 1, its parameter: unknown field \"range\"."
        },
        // An argument of no kind Swarf knows, and something unknown nested in a block.
        {
            File("""{ "id": "a", "operation": "part.box", "arguments": { "length": { "expression": "2 * 3" } } }"""),
            "node 1, argument \"length\": not an argument Swarf knows (it has \"expression\")."
        },
        {
            File("""{ "id": "a", "operation": "value.group", "arguments": {}, "blocks": [ { "name": "nodes", "nodes": [ { "id": "b", "operation": "part.gear", "arguments": {} } ] } ] }"""),
            "node 1, block \"nodes\", node 1: unknown operation \"part.gear\"."
        },
    };

    public static TheoryData<string, string> Faults => new()
    {
        // A field given twice: JSON's parser keeps the last, unseen, so each is refused by name (review of #149).
        {
            File("""{ "id": "a", "operation": "part.box", "arguments": { "length": { "number": 5, "number": 50, "unit": "mm" } } }"""),
            "node 1, argument \"length\": the field \"number\" is given twice."
        },
        { File("""{ "id": "a", "operation": "part.box", "operation": "part.sphere", "arguments": {} }"""), "node 1: the field \"operation\" is given twice." },
        {
            File("""{ "id": "a", "operation": "part.box", "arguments": { "length": { "number": 5, "unit": "mm" }, "length": { "number": 6, "unit": "mm" } } }"""),
            "node 1, argument \"length\": given twice."
        },
        { $$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{FileSettings.Json}} "nodes": [], "nodes": [] }""", "the file: the field \"nodes\" is given twice." },
        { $$"""{ "format": "swarf", "version": 4, "version": 4, "draft": {{GraphFile.Draft}}, {{FileSettings.Json}} "nodes": [] }""", "the file: the field \"version\" is given twice." },
        // Something other than an object where a list holds objects.
        { $$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{FileSettings.Json}} "nodes": [ 5 ] }""", "the file: node 1 in \"nodes\" must be an object." },
        { File(Box, """ "functions": [ 5 ], """), "the file: function 1 in \"functions\" must be an object." },
        { File(Box, """ "functions": [ { "id": "fn.f", "name": "F", "inputs": [ 5 ], "nodes": [] } ], """), "function \"F\": input 1 in \"inputs\" must be an object." },
        { File("""{ "id": "a", "operation": "value.group", "arguments": {}, "blocks": [ 5 ] }"""), "node 1: block 1 in \"blocks\" must be an object." },
        // Ids and inputs.
        { File("""{ "id": "", "operation": "part.box", "arguments": {} }"""), "node 1: its id is empty." },
        {
            File(Box, """ "functions": [ { "id": "fn.f", "name": "F", "inputs": [ { "name": "w", "kind": "number" }, { "name": "w", "kind": "text" } ], "nodes": [] } ], """),
            "function \"F\": two inputs are called \"w\"."
        },
        { File(Box, """ "functions": [ { "id": "f", "name": "F", "inputs": [], "nodes": [] } ], """), "function \"F\": its id \"f\" doesn't start with \"fn.\" and a name." },
        {
            File(Box, """ "functions": [ { "id": "fn.f", "name": "F", "inputs": [], "nodes": [] }, { "id": "fn.f", "name": "G", "inputs": [], "nodes": [] } ], """),
            "function \"G\": the id \"fn.f\" is used by an earlier function too."
        },
        {
            File(Box, """ "functions": [ { "id": "fn.f", "name": "F", "inputs": [ { "name": "w", "kind": "colour" } ], "nodes": [] } ], """),
            "function \"F\", input \"w\": unknown kind \"colour\"."
        },
        {
            File(Box, """ "functions": [ { "id": "fn.f", "name": "F", "inputs": [ { "name": "w", "kind": "number", "default": { "node": "a" } } ], "nodes": [] } ], """),
            "function \"F\", input \"w\": a default must be written in (a number, an expression of numbers, a vector), not taken from a node, an input or a loop."
        },
        // Blocks, paths, vectors, calls and what an argument is.
        {
            File("""{ "id": "a", "operation": "value.group", "arguments": {}, "blocks": [ { "name": "nodes", "nodes": [] }, { "name": "nodes", "nodes": [] } ] }"""),
            "node 1: the block \"nodes\" is there twice."
        },
        {
            File("""{ "id": "a", "operation": "part.box", "arguments": { "length": { "path": { "root": { "node": "b" }, "steps": [ -1 ] } } } }"""),
            "node 1, argument \"length\": a path's step is a name or an index from 0."
        },
        {
            File("""{ "id": "a", "operation": "part.box", "arguments": { "length": { "path": { "steps": [ "width" ] } } } }"""),
            "node 1, argument \"length\": a path needs a root."
        },
        {
            File("""{ "id": "a", "operation": "op.move", "arguments": { "by": { "vector": [ 1, 2, 3 ], "unit": "mm" } } }"""),
            "node 1, argument \"by\": a vector is written as three numbers, an inline \"value.vector\" call, not as \"vector\"."
        },
        {
            File("""{ "id": "a", "operation": "op.move", "arguments": { "by": { "point": [ 1, 2 ] } } }"""),
            "node 1, argument \"by\": a vector is written as three numbers, an inline \"value.vector\" call, not as one value."
        },
        {
            File("""{ "id": "a", "operation": "op.move", "arguments": { "by": { "call": "value.vector", "version": 2, "arguments": {} } } }"""),
            "node 1, argument \"by\": Vector (value.vector) is at version 2 here, but this Swarf has only version 1."
        },
        { $$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{FileSettings.Json}} "nodes": 5 }""", "the file: \"nodes\" must be a list (an array)." },
        {
            File("""{ "id": "a", "operation": "part.box", "arguments": { "length": 5 } }"""),
            "node 1, argument \"length\": not an argument Swarf knows (5): an argument is an object, such as {\"node\": \"…\"} for another node's result."
        },
        // "The node above" has left the file (D1 of docs/format-4.md): refused like anything unknown, naming the place.
        {
            File("""{ "id": "a", "operation": "part.box", "arguments": {} }, { "id": "b", "name": "moved", "operation": "op.move", "arguments": { "shape": "above" } }"""),
            "node \"moved\", argument \"shape\": not an argument Swarf knows (\"above\"): an argument is an object, such as {\"node\": \"…\"} for another node's result."
        },
        {
            File("""{ "id": "a", "operation": "part.box", "arguments": {} }, { "id": "b", "operation": "op.fillet", "arguments": { "edges": { "select": "edges", "of": "above", "steps": [], "expect": "unset" } } }"""),
            "node 2, argument \"edges\", the selector's shape: not an argument Swarf knows (\"above\"): an argument is an object, such as {\"node\": \"…\"} for another node's result."
        },
        // From is an if's, a switch's and a loop's: a group has none (D3).
        {
            File("""{ "id": "a", "operation": "part.box", "arguments": {} }, { "id": "b", "operation": "value.group", "arguments": { "from": { "node": "a" } }, "blocks": [ { "name": "nodes", "nodes": [] } ] }"""),
            "node 2, argument \"from\": Group has no parameter \"from\"."
        },
        // Refused as it's read, where it was once found only as the node ran.
        {
            File("""{ "id": "a", "operation": "part.box", "arguments": { "length": { "number": 1e999, "unit": "mm" } } }"""),
            "node 1, argument \"length\": the number 1e999 is too large to hold."
        },
        { File("""{ "id": "a", "parameter": {}, "operation": "part.box", "arguments": {} }"""), "node 1: only a Number or a Choice node can be a parameter, not Box." },
        {
            File("""{ "id": "a", "operation": "geometry.line", "arguments": {} }"""),
            $"node 1: {Operations.Registry.Default["geometry.line"].DisplayName} (geometry.line) goes only in a sketch."
        },
        {
            File("""{ "id": "a", "operation": "part.box", "arguments": { "length": { "choice": "z" } } }"""),
            "node 1, argument \"length\": Length takes a number, not a choice."
        },
        // A node is named by its name where it has one, and a nested one by where it is.
        { File("""{ "id": "a", "name": "plate", "operation": "part.gear", "arguments": {} }"""), "node \"plate\": unknown operation \"part.gear\"." },
        {
            File("""{ "id": "a", "name": "lid", "operation": "value.group", "arguments": {}, "blocks": [ { "name": "nodes", "nodes": [ { "id": "b", "name": "body", "operation": "part.box", "arguments": { "depth": { "number": 1, "unit": "mm" } } } ] } ] }"""),
            "node \"lid\", block \"nodes\", node \"body\", argument \"depth\": Box has no parameter \"depth\"."
        },
    };

    [Theory]
    [MemberData(nameof(Faults))]
    public void A_fault_is_refused_saying_what_and_where(string json, string expected)
    {
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
        Assert.Equal(expected, e.Message);
    }

    [Fact]
    public async Task A_reference_to_a_node_that_isnt_there_is_refused_on_reading_and_on_saving()
    {
        // Rewritten with D2's delete (docs/format-4.md; pull request F3b). With inputs by id (F3a) such a file was read
        // and saved, since deleting a node could still leave a reference in an input with a default. Now a delete hands
        // the node's users its base or leaves an explicit missing input, so no edit leaves a reference to a node that
        // isn't there: a file holding one was made some other way, and is refused, naming the place, as anything else
        // a file can't mean is. A graph built in code that holds one is still its node's error, never a guess.
        foreach (var (node, expected) in new[]
                 {
                     ("""{ "id": "a", "operation": "part.box", "arguments": { "length": { "node": "gone" } } }""",
                      "node 1, argument \"length\": it refers to a node, \"gone\", that isn't in the file."),
                     ("""{ "id": "b", "operation": "op.move", "arguments": { "shape": { "node": "missing" } } }""",
                      "node 1, argument \"shape\": it refers to a node, \"missing\", that isn't in the file."),
                     ("""{ "id": "c", "operation": "value.vector", "arguments": { "x": { "loop": "nowhere" } } }""",
                      "node 1, argument \"x\": it takes the variable of a loop, \"nowhere\", that isn't in the file."),
                 })
        {
            Assert.Equal(expected, Assert.Throws<GraphFileException>(() => GraphFile.Read(File(node, FileSettings.Json))).Message);
        }

        var box = Node("part.box", ("length", new NodeReference(new NodeId("gone"))));
        var graph = Graph.Of(box);
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Write(graph));
        Assert.StartsWith("The graph wasn't saved, as Swarf would refuse the file on opening it: node 1, argument \"length\": it refers to a node, \"gone\"", refused.Message);

        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var error = Assert.IsType<ErrorValue>(results[box.Id]);
        Assert.Equal("swarf.missing-node", error.Code);
        Assert.Equal("Length refers to a node that isn't in the graph.", error.Message);
    }

    [Fact]
    public void A_sketch_only_node_inside_a_sketch_is_read()
    {
        var line = """{ "id": "b", "operation": "geometry.line", "arguments": {} }""";
        var graph = GraphFile.Read(File($$"""{ "id": "a", "operation": "sketch.drawn", "arguments": {}, "blocks": [ { "name": "nodes", "nodes": [ {{line}} ] } ] }"""));
        Assert.Equal("geometry.line", graph.Nodes[0].Blocks[0].Nodes[0].Operation);
    }

    [Fact]
    public void A_graph_the_reader_would_refuse_is_never_written()
    {
        // Saving checks as reading does, so a fault in Swarf can't save a file that then won't open: the save fails,
        // naming the node and the fault, and nothing is written (review of #149: the inspector's old selector did this).
        // That selector was an inline call, a form a selector no longer has (D4): it is the fault named here.
        var old = new Call("select.edges", 1, Graphs.Node.Args(("shape", Up), ("group", Choice("z"))));
        var graph = Linked(Node("part.box"), Node("op.fillet", ("edges", old)).Named("rounded"));
        using var stream = new MemoryStream();
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Write(graph, stream));
        Assert.StartsWith("The graph wasn't saved, as Swarf would refuse the file on opening it: ", e.Message);
        Assert.Contains("node \"rounded\", argument \"edges\": a selector is written as a selector", e.Message);
        Assert.Contains("not as a call of select.edges.", e.Message);
        Assert.Equal(0, stream.Length);
    }

    /// <summary>The kept files' folder, found from the tests' own.</summary>
    private static string KeptFiles()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "files", GraphFile.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("No tests/files folder above the tests.");
    }

    [Fact]
    public void Whatever_a_file_holds_reading_gives_a_graph_or_a_GraphFileException()
    {
        // Every kept file cut short and changed, a byte at a time, at many places: the app catches only
        // GraphFileException where it opens a file, so nothing else may escape (review of #149).
        var replacements = new[] { "", "5", "[", "]", "{", "}", "\"", ",", "-1", "null", "true", "1e999", "\"x\"" };
        var tried = 0;
        foreach (var path in Directory.EnumerateFiles(KeptFiles(), "*.swarf", SearchOption.AllDirectories))
        {
            var text = System.IO.File.ReadAllText(path);
            for (var at = 0; at < text.Length; at += Math.Max(1, text.Length / 60))
            {
                foreach (var candidate in replacements.Select(r => text[..at] + r + text[Math.Min(text.Length, at + 1)..]).Prepend(text[..at]))
                {
                    tried++;
                    try
                    {
                        GraphFile.Read(candidate);
                    }
                    catch (GraphFileException)
                    {
                        // refused, saying why: as it should be
                    }
                }
            }
        }

        Assert.True(tried > 10_000, $"Only {tried} variations were tried.");
    }

    [Theory]
    [MemberData(nameof(Unknowns))]
    public void Anything_unknown_is_refused_naming_it_and_where(string json, string expected)
    {
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
        Assert.Equal(expected, e.Message);
    }

    [Theory]
    [InlineData("""{ "id": "a", "operation": "part.box", "arguments": {} }, { "id": "a", "operation": "part.box", "arguments": {} }""", "used by an earlier node")]
    [InlineData("""{ "id": "a", "operation": "part.box", "arguments": { "length": { "number": 1, "unit": "inch" } } }""", "unknown unit \"inch\"")]
    [InlineData("""{ "id": "a", "arguments": {} }""", "node 1: \"operation\" is missing")]
    [InlineData("""{ "id": "a", "parameter": true, "operation": "value.number", "arguments": {} }""", "node 1: \"parameter\" must be an object, {}.")]
    [InlineData("""{ "id": "a", "operation": "value.boolean", "arguments": { "value": { "boolean": "yes" } } }""", "\"boolean\" must be true or false")]
    public void A_bad_node_says_where_and_why(string nodes, string expected)
    {
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(File(nodes)));
        Assert.Contains(expected, e.Message);
    }

    [Fact]
    public void A_file_with_no_nodes_says_so()
    {
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read($$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{FileSettings.Json.TrimEnd().TrimEnd(',')}} }"""));
        Assert.Contains("\"nodes\" is missing", e.Message);
    }

    [Fact]
    public void A_result_cant_be_written_as_a_literal()
    {
        // Shapes are results, recalculated on loading, never saved (C13).
        var node = Node("op.move", ("shape", new Literal(new PartValue(new Box(1, 1, 1)))));
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Write(Linked(node)));
        Assert.Contains("node 1, argument \"shape\": a solid is a result, which a file never holds.", e.Message);
    }
}
