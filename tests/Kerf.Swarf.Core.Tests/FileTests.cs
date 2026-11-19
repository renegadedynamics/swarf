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
    /// <summary>A graph with every kind of argument: numbers in each unit, choices, a vector, names, references, the
    /// node above and an inline call; a parameter and an assistant's mark.</summary>
    private static Graph Everything()
    {
        var width = Node("value.number", ("value", Mm(30))).Named("width") with { IsParameter = true };
        var turn = Node("value.number", ("value", Deg(15))).Named("turn");
        var box = Node("part.box", ("length", Ref(width)), ("width", Mm(20)), ("height", Mm(10))).Named("block") with { ByAssistant = true };
        var fillet = Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)));
        var rotated = Node("op.rotate", ("shape", Up), ("axis", Choice("z")), ("angle", Ref(turn)));
        var moved = Node("op.move", ("shape", Up), ("offset", Vector(1.5, -2, 0.25)));
        return Graph.Of(width, turn, box, fillet, rotated, moved);
    }

    /// <summary>A file of format 4 at this build's draft, holding these nodes (and anything else given).</summary>
    private static string File(string nodes, string more = "") =>
        $$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{more}} "nodes": [ {{nodes}} ] }""";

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
        var json = GraphFile.Write(Everything());
        Assert.Contains("\"format\": \"swarf\"", json);
        Assert.Contains("\"version\": 4", json);
        Assert.Contains($"\"draft\": {GraphFile.Draft}", json);
        Assert.Contains("\"settings\": {}", json);
        Assert.Contains("\"parameter\": {}", json);
        Assert.Contains("\"unit\": \"mm\"", json);
        Assert.Contains("\"unit\": \"deg\"", json);
        Assert.Contains("\"shape\": \"above\"", json);
        Assert.Contains("\"call\": \"select.edges\"", json);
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
        var hole = Node("op.hole", ("sketch", Up), ("ends", Choice("to-depth")), ("depth", Mm(3)), ("kind", Choice("countersunk")));
        var json = GraphFile.Write(Graph.Of(hole));
        Assert.Contains("\"choice\": \"to-depth\"", json);
        Assert.Contains("\"choice\": \"countersunk\"", json);
        Assert.DoesNotContain("To a depth", json);

        var read = GraphFile.Read(json).Nodes[0];
        Assert.Equal(new ChoiceValue("to-depth"), Assert.IsType<Literal>(read.Arguments["ends"]).Value);
        Assert.Equal(new ChoiceValue("countersunk"), Assert.IsType<Literal>(read.Arguments["kind"]).Value);
    }

    [Fact]
    public void A_function_with_its_inputs_and_a_call_round_trips()
    {
        var body = Node("part.box", ("length", new Input("size")), ("width", Mm(5)), ("height", Mm(5)));
        var input = new FunctionInput("size", ValueKind.Number, Dimension.Length, new NumberValue(4, Dimension.Length));
        var function = new Function("fn.cube", "Cube", SchematiqList.Create(input), SchematiqList.Create(body));
        var graph = Graph.Of(Node("fn.cube", ("size", Mm(6)))) with { Functions = SchematiqList.Create(function) };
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
    [InlineData(2)]
    [InlineData(17)]
    public void Another_draft_is_refused_as_a_development_builds(int draft)
    {
        var json = $$"""{ "format": "swarf", "version": 4, "draft": {{draft}}, "nodes": [] }""";
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
        Assert.Equal(
            $"This file was made by a development build of Swarf (format 4, draft {draft}); this build reads draft {GraphFile.Draft} only. " +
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
            File("""{ "id": "a", "operation": "value.object", "arguments": {}, "blocks": [ { "name": "nodes", "nodes": [], "open": true } ] }"""),
            "node 1, a block: unknown field \"open\"."
        },
        {
            File(Box, """ "functions": [ { "id": "fn.f", "name": "F", "inputs": [], "nodes": [], "pure": true } ], """),
            "function 1: unknown field \"pure\"."
        },
        {
            File(Box, """ "functions": [ { "id": "fn.f", "name": "F", "inputs": [ { "name": "w", "kind": "number", "hint": "x" } ], "nodes": [] } ], """),
            "function 1, input \"w\": unknown field \"hint\"."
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
            File("""{ "id": "a", "operation": "op.fillet", "arguments": { "edges": { "call": "select.edges", "arguments": { "pick": { "text": "" } } } } }"""),
            "node 1, argument \"edges\", argument \"pick\": Edges has no parameter \"pick\"."
        },
        // A choice's key, including the words a format 3 file stored.
        {
            File("""{ "id": "a", "operation": "op.rotate", "arguments": { "axis": { "choice": "W" } } }"""),
            "node 1, argument \"axis\": \"W\" isn't one of Axis's choices (x, y, z)."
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
        { File(Box, """ "settings": { "units": { "length": "mm" } }, """), "settings: unknown setting \"units\"." },
        {
            File("""{ "id": "a", "operation": "part.box", "version": 2, "arguments": {} }"""),
            "node 1: Box (part.box) is at version 2 in the file, but this Swarf has only version 1."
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
            File("""{ "id": "a", "operation": "value.object", "arguments": {}, "blocks": [ { "name": "nodes", "nodes": [ { "id": "b", "operation": "part.gear", "arguments": {} } ] } ] }"""),
            "node 1, nodes node 1: unknown operation \"part.gear\"."
        },
    };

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
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read($$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}} }"""));
        Assert.Contains("\"nodes\" is missing", e.Message);
    }

    [Fact]
    public void A_result_cant_be_written_as_a_literal()
    {
        // Shapes are results, recalculated on loading, never saved (C13).
        var node = Node("op.move", ("shape", new Literal(new PartValue(new Box(1, 1, 1)))));
        Assert.Throws<InvalidOperationException>(() => GraphFile.Write(Graph.Of(node)));
    }
}
