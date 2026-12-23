using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Numbers, vectors and defaults in the file (D8 and D9 of docs/format-4.md): a number as typed with its unit, a plain one
/// with none; the document's length unit in its settings; a vector as an inline value.vector, never a literal; a sketch's
/// point as two numbers; a function input's default as any argument that refers to nothing.
/// </summary>
public sealed class NumberFileTests
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private static string File(string nodes, string more = "") =>
        $$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{FileSettings.Or(more)}} "nodes": [ {{nodes}} ] }""";

    [Theory]
    [InlineData("""{ "number": 2, "unit": "mm" }""", 2, Dimension.Length)]
    [InlineData("""{ "number": 2, "unit": "cm" }""", 20, Dimension.Length)]
    [InlineData("""{ "number": 0.5, "unit": "m" }""", 500, Dimension.Length)]
    [InlineData("""{ "number": 1.5, "unit": "in" }""", 38.1, Dimension.Length)]
    [InlineData("""{ "number": 1, "unit": "ft" }""", 304.8, Dimension.Length)]
    [InlineData("""{ "number": 30, "unit": "deg" }""", 30, Dimension.Angle)]
    [InlineData("""{ "number": 4 }""", 4, Dimension.None)]
    public void A_number_is_read_with_its_unit_and_written_back_as_it_was(string literal, double value, Dimension dimension)
    {
        var json = File($$"""{ "id": "a", "operation": "value.number", "arguments": { "value": {{literal}} } }""");
        var graph = GraphFile.Read(json);
        var read = Assert.IsType<Literal>(graph.Nodes[0].Arguments["value"]);
        var number = Assert.IsType<NumberValue>(read.Value);
        Assert.Equal(value, number.Number, 9);
        Assert.Equal(dimension, number.Dimension);
        // Written back exactly as typed: 1.5 in stays 1.5 in, never 38.1 mm.
        var again = GraphFile.Write(graph);
        Assert.Contains(literal.Replace("{ ", "", StringComparison.Ordinal).Replace(" }", "", StringComparison.Ordinal).Replace(", ", ",\n", StringComparison.Ordinal).Split('\n')[0].Trim(), again);
        Assert.Equal(again, GraphFile.Write(GraphFile.Read(again)));
        Assert.Equal(read, Assert.IsType<Literal>(GraphFile.Read(again).Nodes[0].Arguments["value"]));
    }

    [Fact]
    public void Every_literal_form_survives_the_file()
    {
        var sketch = Sketch(Sketching.Starters.Rectangle(40, 20));
        var thin = Node("value.number", ("value", Literal.Number(0.1, NumberUnit.Inch))).Named("thin");
        var nodes = new[]
        {
            thin,
            Node("value.number", ("value", Literal.Number(-2.5, NumberUnit.Centimetre))).Named("back"),
            Node("value.number", ("value", Literal.Number(3, null))).Named("count"),
            Node("value.boolean", ("value", new Literal(new BooleanValue(true)))).Named("on"),
            Node("sketch.text", ("text", new Literal(new TextValue("Swarf")))).Named("words"),
            Node("op.rotate", ("shape", Up), ("axis", AxisOf("Z")), ("angle", Literal.Number(15, NumberUnit.Degree))),
            Node("op.move", ("shape", Up), ("by", Literals.Vector(Literal.Number(1, NumberUnit.Inch), Ref(thin), Mm(0)))), // a reference must be to a node that is there
            sketch,
        };
        var graph = Linked(nodes) with { Settings = new Settings(NumberUnit.Inch) };
        var json = GraphFile.Write(graph);
        Assert.Contains("\"number\": 0.1,\n", json.Replace("\r", "", StringComparison.Ordinal));
        Assert.Contains("\"point\": [", json); // the sketch's corners, where they were drawn
        var read = GraphFile.Read(json);
        Assert.Equal(json, GraphFile.Write(read));
        Assert.Equal(NumberUnit.Inch, read.Settings.Length);
        Assert.Equal(graph.Nodes[0].Arguments["value"], read.Nodes[0].Arguments["value"]);
        Assert.Equal(graph.Nodes[1].Arguments["value"], read.Nodes[1].Arguments["value"]);
        Assert.Equal((0.1, NumberUnit.Inch), ((Literal)read.Nodes[0].Arguments["value"]).Written);
    }

    [Theory]
    // A vector is never one literal (D9); a point only in a sketch, on its plane.
    [InlineData("""{ "id": "a", "operation": "op.move", "arguments": { "by": { "vector": [ 1, 2, 3 ], "unit": "mm" } } }""",
        "node 1, argument \"by\": a vector is written as three numbers, an inline \"value.vector\" call, not as \"vector\".")]
    [InlineData("""{ "id": "a", "operation": "op.move", "arguments": { "by": { "point": [ 1, 2 ] } } }""",
        "node 1, argument \"by\": a vector is written as three numbers, an inline \"value.vector\" call, not as one value.")]
    [InlineData("""{ "id": "a", "operation": "op.move", "arguments": { "by": { "call": "value.vector", "arguments": { "x": { "point": [ 1, 2 ] } } } } }""",
        "node 1, argument \"by\", argument \"x\": a vector is written as three numbers, an inline \"value.vector\" call, not as one value.")]
    [InlineData("""{ "id": "a", "operation": "value.number", "arguments": { "value": { "number": 1, "unit": "inch" } } }""",
        "node 1, argument \"value\": unknown unit \"inch\" (a number's unit is mm, cm, m, in, ft, deg, or none for a plain number).")]
    [InlineData("""{ "id": "a", "operation": "value.number", "arguments": { "value": { "number": 1, "unit": "" } } }""",
        "node 1, argument \"value\": unknown unit \"\" (a number's unit is mm, cm, m, in, ft, deg, or none for a plain number).")]
    [InlineData("""{ "id": "a", "operation": "value.number", "arguments": { "value": { "call": "math.add", "arguments": { "a": { "number": 1 }, "b": { "number": 2 }, "bare": { "text": "ab" } } } } }""",
        "node 1, argument \"value\", argument \"bare\": + has no parameter \"bare\".")]
    public void A_number_or_a_vector_in_a_form_format_4_doesnt_hold_is_refused(string node, string expected)
    {
        Assert.Equal(expected, Assert.Throws<GraphFileException>(() => GraphFile.Read(File(node))).Message);
    }

    [Theory]
    [InlineData("""{ "units": { "length": "cm" } }""", "settings, units: a document's length unit is mm or in, not \"cm\".")]
    [InlineData("""{ "units": { "length": "in", "angle": "deg" } }""", "settings, units: unknown field \"angle\".")]
    [InlineData("""{ "units": "in" }""", "settings: \"units\" must be an object.")]
    public void A_documents_unit_is_mm_or_in(string settings, string expected)
    {
        var json = File("""{ "id": "a", "operation": "part.box", "arguments": {} }""", $"\"settings\": {settings},");
        Assert.Equal(expected, Assert.Throws<GraphFileException>(() => GraphFile.Read(json)).Message);
    }

    [Fact]
    public void A_file_with_no_settings_is_refused_rather_than_given_this_Swarfs_defaults()
    {
        // A later Swarf may have other defaults, so a file that left its settings to them would mean something else then
        // (D16, D18 of docs/format-4.md).
        var json = $$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, "nodes": [ { "id": "a", "operation": "part.box", "arguments": {} } ] }""";
        Assert.Equal("the file: \"settings\" is missing: a document says its length unit and what its exports are made to.",
                     Assert.Throws<GraphFileException>(() => GraphFile.Read(json)).Message);
    }

    // ----- A function input's default: any argument that refers to nothing (D9)

    private static Graph WithDefaults(Argument size, Argument at)
    {
        // A cube of a size, moved by a vector: both inputs with defaults, and a call that gives neither.
        var cube = Node("part.box", ("length", new Input("size")), ("width", new Input("size")), ("height", new Input("size")));
        var moved = Node("op.move", ("shape", Up), ("by", new Input("at")));
        var function = new Function("fn.cube", "Cube",
            SchematiqList.Create(new FunctionInput("size", ValueKind.Number, Dimension.Length, size), new FunctionInput("at", ValueKind.Vector, null, at)),
            Body(cube, moved));
        return Graph.Of(Node("fn.cube")) with { Functions = SchematiqList.Create(function) };
    }

    public static TheoryData<string, Argument, Argument, double, double> Defaults => new()
    {
        { "literals", Literal.Number(1, NumberUnit.Centimetre), Literals.Vector(0, 0, 0), 10, 0 },
        { "an expression", Call("math.multiply", ("a", Plain(2)), ("b", Mm(3))), Literals.Vector(5, 0, 0), 6, 5 },
        { "a vector of expressions", Mm(4), Literals.Vector(Call("math.add", ("a", Literal.Number(1, NumberUnit.Inch)), ("b", Mm(0.6))), Mm(0), Mm(0)), 4, 26 },
    };

    [Theory]
    [MemberData(nameof(Defaults))]
    public async Task A_default_of_each_kind_is_kept_in_the_file_used_by_a_call_and_exported(string kind, Argument size, Argument at, double side, double x)
    {
        var graph = WithDefaults(size, at);
        var json = GraphFile.Write(graph);
        var read = GraphFile.Read(json);
        Assert.Equal(json, GraphFile.Write(read));

        var part = Assert.IsType<PartValue>((await new Evaluator().Evaluate(read, Token))[read.Nodes[0].Id], exactMatch: true).Part;
        Assert.Equal(side * side * side, part.Volume, 6);
        Assert.Equal(x - side / 2, part.Bounds().Value.Minimum.X, 6);
        var preview = await new Evaluator().Preview(read, read.Functions[0], Token);
        Assert.Equal(side * side * side, Assert.IsType<PartValue>(preview[read.Functions[0].Body[^1].Id]).Part.Volume, 6);

        // The export works the default out, as the function is called without it.
        var exported = Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(read)));
        Assert.True(Math.Abs(exported.Volume - part.Volume) < 1e-6, kind);
    }

    [Fact]
    public async Task The_export_of_numbers_in_other_units_compiles_in_millimetres_and_gives_the_same_solid()
    {
        var length = Node("value.number", ("value", Literal.Number(2, NumberUnit.Inch))).Named("length") with { IsParameter = true };
        var box = Node("part.box", ("length", Ref(length)), ("width", Literal.Number(3, NumberUnit.Centimetre)),
            ("height", Call("math.add", ("a", Literal.Number(0.5, NumberUnit.Inch)), ("b", Mm(1.3)))));
        var graph = Graph.Of(length, box);
        var code = CSharpExport.Export(graph);
        Assert.Contains("double length = 50.8 /* 2 in */", code);
        Assert.Contains("30.0 /* 3 cm */", code);
        Assert.Contains("12.7 /* 0.5 in */", code);
        var part = Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, Token))[box.Id]).Part;
        Assert.Equal(50.8 * 30 * 14, part.Volume, 6);
        Assert.Equal(part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 6);
    }

    [Fact]
    public void A_default_that_refers_to_something_is_refused()
    {
        var json = File("""{ "id": "a", "operation": "part.box", "arguments": {} }""",
            """ "functions": [ { "id": "fn.f", "name": "F", "inputs": [ { "name": "w", "kind": "vector", "default": { "call": "value.vector", "arguments": { "x": { "input": "w" } } } } ], "nodes": [] } ], """);
        Assert.Equal(
            "function \"F\", input \"w\": a default must be written in (a number, an expression of numbers, a vector), not taken from a node, an input or a loop.",
            Assert.Throws<GraphFileException>(() => GraphFile.Read(json)).Message);
    }

    [Fact]
    public void A_bare_flag_is_gone_and_a_sum_of_two_lengths_is_one_length()
    {
        // The parser gives every number its unit as it reads it, so + takes two numbers as they are: no guessing.
        var sum = Literals.Value(Call("math.add", ("a", Literal.Number(1, NumberUnit.Inch)), ("b", Mm(1.6))));
        Assert.Equal(new NumberValue(27, Dimension.Length), sum);
        var mixed = Assert.IsType<ErrorValue>(Literals.Value(Call("math.add", ("a", Mm(1)), ("b", Plain(1)))));
        Assert.Contains("Can't add a length and a plain number", mixed.Message);
    }
}
