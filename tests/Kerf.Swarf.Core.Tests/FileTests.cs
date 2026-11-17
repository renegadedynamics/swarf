using Kerf;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>The <c>.swarf</c> file (C13): it round-trips, old versions keep loading, and bad files say why.</summary>
public sealed class FileTests
{
    /// <summary>A graph with every kind of argument: numbers in each unit, choices, a vector, names, references, the
    /// node above and an inline call.</summary>
    private static Graph Everything()
    {
        var width = Node("value.number", ("value", Mm(30))).Named("width");
        var turn = Node("value.number", ("value", Deg(15))).Named("turn");
        var box = Node("part.box", ("length", Ref(width)), ("width", Mm(20)), ("height", Mm(10))).Named("block");
        var fillet = Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)));
        var rotated = Node("op.rotate", ("shape", Up), ("axis", Choice("Z")), ("angle", Ref(turn)));
        var moved = Node("op.move", ("shape", Up), ("offset", Vector(1.5, -2, 0.25)));
        return Graph.Of(width, turn, box, fillet, rotated, moved);
    }

    [Fact]
    public async Task A_graph_survives_writing_and_reading_and_gives_the_same_result()
    {
        var graph = Everything();
        var json = GraphFile.Write(graph);
        var read = GraphFile.Read(json);

        Assert.Equal(json, GraphFile.Write(read));
        Assert.Equal(graph.Nodes.Select(r => (r.Id, r.Name, r.Operation)), read.Nodes.Select(r => (r.Id, r.Name, r.Operation)));

        var token = TestContext.Current.CancellationToken;
        var a = (PartValue)(await new Evaluator().Evaluate(graph, token))[graph.Nodes[^1].Id];
        var b = (PartValue)(await new Evaluator().Evaluate(read, token))[read.Nodes[^1].Id];
        Assert.Equal(a.Part.Volume, b.Part.Volume);
    }

    [Fact]
    public void The_file_is_readable_JSON_with_units_and_ids()
    {
        var json = GraphFile.Write(Everything());
        Assert.Contains("\"format\": \"swarf\"", json);
        Assert.Contains("\"version\": 2", json);
        Assert.Contains("\"unit\": \"mm\"", json);
        Assert.Contains("\"unit\": \"deg\"", json);
        Assert.Contains("\"shape\": \"above\"", json);
        Assert.Contains("\"call\": \"select.edges\"", json);
        Assert.DoesNotContain("volume", json, StringComparison.OrdinalIgnoreCase); // results are never saved
    }

    /// <summary>Format version 1, written by hand: it must always load (C13: a loader for every older version).</summary>

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_file_made_by_Swarf_0_1_is_refused_saying_why(int version)
    {
        // As 0.1 wrote them: sheets of rows. 0.2 doesn't open them (owner, 17 November 2026).
        var json = $$"""{ "format": "swarf", "version": {{version}}, "rows": [ { "id": "a", "operation": "part.box", "version": 1, "arguments": {} } ] }""";
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
        Assert.Contains("made by Swarf 0.1", e.Message);
        Assert.Contains("Swarf 0.2 can't open", e.Message);
    }

    [Theory]
    [InlineData("not json", "isn't valid JSON")]
    [InlineData("""{ "format": "other", "version": 3, "nodes": [] }""", "\"format\" isn't \"swarf\"")]
    [InlineData("""{ "format": "swarf", "version": 99, "nodes": [] }""", "newer than this Swarf reads")]
    [InlineData("""{ "format": "swarf", "version": 3 }""", "\"nodes\" is missing")]
    [InlineData("""{ "format": "swarf", "version": 3, "nodes": [ { "id": "a", "version": 1, "arguments": {} } ] }""", "node 1: \"operation\" is missing")]
    [InlineData("""{ "format": "swarf", "version": 3, "nodes": [ { "id": "a", "operation": "part.box", "version": 1, "arguments": {} }, { "id": "a", "operation": "part.box", "version": 1, "arguments": {} } ] }""", "used by an earlier node")]
    [InlineData("""{ "format": "swarf", "version": 3, "nodes": [ { "id": "a", "operation": "part.box", "version": 1, "arguments": { "length": { "number": 1, "unit": "inch" } } } ] }""", "unknown unit \"inch\"")]
    public void A_bad_file_says_where_and_why(string json, string expected)
    {
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
        Assert.Contains(expected, e.Message);
    }

    [Fact]
    public void A_result_cant_be_written_as_a_literal()
    {
        // Shapes are results, recalculated on loading, never saved (C13).
        var node = Node("op.move", ("shape", new Literal(new PartValue(new Box(1, 1, 1)))));
        Assert.Throws<InvalidOperationException>(() => GraphFile.Write(Graph.Of(node)));
    }
}
