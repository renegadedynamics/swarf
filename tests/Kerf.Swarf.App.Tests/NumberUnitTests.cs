using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Numbers keep their units (D8 of docs/format-4.md): every unit, mixed in one expression; what a bare number becomes in
/// a millimetre and an inch document, in lengths, angles, counts and factors; what is refused, and why; the decimal
/// comma in the app's fields; and a document's unit changing what is shown, never the model.
/// </summary>
public sealed class NumberUnitTests
{
    private static Node Number(string name, double value, Dimension unit = Dimension.Length) =>
        Node.Create("value.number", 1, ("value", new Literal(new NumberValue(value, unit)))).WithName(name);

    // inputs (length 60, width 30), wall 2 mm, count 4, tilt 30°, made (a call of a function: what it gives can't be told
    // before it runs), sizes (a list), then the node the expression is for; in a document of the given unit.
    private static (Graph Graph, NodeId At) Graph(NumberUnit? unit = null)
    {
        var inputs = Node.Create(Flow.Group, 1).WithName("inputs").WithBlocks(Block.Of("nodes", Number("length", 60), Number("width", 30)));
        var made = Node.Create("fn.f", 1).WithName("made");
        var sizes = Node.Create(Flow.List, 1).WithName("sizes").WithBlocks(Block.Of("items", Number("first", 5)));
        var at = Node.Create("value.number", 1).WithName("result");
        var f = new Function("fn.f", "F", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(Number("ten", 10)));
        var graph = Core.Graphs.Graph.Of(inputs, Number("wall", 2), Number("count", 4, Dimension.None), Number("tilt", 30, Dimension.Angle), made, sizes, at)
            with { Functions = [f], Settings = new Settings(unit ?? NumberUnit.Millimetre) };
        return (graph, at.Id);
    }

    private static NumberUnit Unit(string key) => NumberUnit.Find(key)!;

    // ----- Every unit, and units mixed

    [Theory]
    [InlineData("1 mm", 1, "mm", "1 mm")]
    [InlineData("1 cm", 10, "cm", "1 cm")]
    [InlineData("1.5 m", 1500, "m", "1.5 m")]
    [InlineData("1 in", 25.4, "in", "1 in")]
    [InlineData("2 ft", 609.6, "ft", "2 ft")]
    [InlineData("45°", 45, "deg", "45°")]
    [InlineData("45 deg", 45, "deg", "45°")]
    [InlineData("45 degrees", 45, "deg", "45°")]
    [InlineData("0.25in", 6.35, "in", "0.25 in")]
    [InlineData("-3 CM", -30, "cm", "−3 cm")]
    public void Every_unit_is_read_kept_and_shown_as_typed(string typed, double value, string unit, string shown)
    {
        var (graph, at) = Graph();
        var literal = Assert.IsType<Literal>(Expressions.Parse(graph, at, typed).Argument);
        Assert.Equal(value, ((NumberValue)literal.Value).Number, 9);
        Assert.Equal(unit, literal.Written.Unit!.Key);
        Assert.Equal(shown.Replace('−', '-'), Expressions.Number(literal));
        Assert.Equal(shown.Replace('−', '-'), Expressions.Write(graph, at, literal));
    }

    [Theory]
    [InlineData("2 in + 3 mm", 53.8, "2 in + 3 mm")]
    [InlineData("1 ft - 1 in", 279.4, "1 ft − 1 in")]
    [InlineData("wall + 1 cm", 12, "wall + 1 cm")]
    [InlineData("max(1 in, 20 mm)", 25.4, "max(1 in, 20 mm)")]
    [InlineData("2 * 1 in", 50.8, "2 × 1 in")]
    [InlineData("inputs.length / 1 in", 60 / 25.4, "inputs.length ÷ 1 in")]
    public async Task Units_mix_in_one_expression_and_each_keeps_its_own(string typed, double value, string written)
    {
        var (graph, at) = Graph();
        var parsed = Expressions.Parse(graph, at, typed, Dimension.Length);
        Assert.True(parsed.Problem is null, parsed.Problem);
        Assert.Equal(written, Expressions.Write(graph, at, parsed.Argument!));
        graph = graph.Replace(graph[at].WithArgument("value", parsed.Argument!));
        Assert.Equal(value, Assert.IsType<NumberValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[at]).Number, 9);
    }

    // ----- Bare numbers: given a unit as they're read, by the rule in Expressions.Parse

    [Theory]
    // A length's field: the document's unit.
    [InlineData("2", "length", "mm", "2 mm")]
    [InlineData("2", "length", "in", "2 in")]
    [InlineData("2 + 3", "length", "in", "2 in + 3 in")]
    [InlineData("-0.5", "length", "in", "-0.5 in")] // a negative number stays a number, written with a hyphen
    [InlineData("abs(-2)", "length", "in", "abs(-2 in)")]
    // Beside a length: the document's unit (worked case 13: width + 0.5 in an inch document).
    [InlineData("wall + 0.5", "length", "in", "wall + 0.5 in")]
    [InlineData("wall + 0.5", "length", "mm", "wall + 0.5 mm")]
    [InlineData("0.5 + wall", "length", "in", "0.5 in + wall")]
    [InlineData("inputs.width - 2", "length", "in", "inputs.width − 2 in")]
    [InlineData("min(wall, 3)", "length", "in", "min(wall, 3 in)")]
    [InlineData("(wall + 1) * 2", "length", "in", "(wall + 1 in) × 2")]
    [InlineData("wall > 1", "condition", "in", "wall > 1 in")]
    // An angle's field, or beside an angle: degrees, whatever the document's unit.
    [InlineData("45", "angle", "in", "45°")]
    [InlineData("45", "angle", "mm", "45°")]
    [InlineData("tilt + 15", "angle", "in", "tilt + 15°")]
    [InlineData("sin(30)", "count", "in", "sin(30°)")]
    // A count's field, beside a count, beside × and ÷: plain.
    [InlineData("3", "count", "in", "3")]
    [InlineData("count + 1", "count", "in", "count + 1")]
    [InlineData("3 * wall", "length", "in", "3 × wall")]
    [InlineData("wall * 3", "length", "mm", "wall × 3")]
    [InlineData("inputs.length / 2", "length", "in", "inputs.length ÷ 2")]
    [InlineData("count * 2 > 7", "condition", "in", "count × 2 > 7")]
    [InlineData("atan2(1, 1)", "angle", "in", "atan2(1, 1)")]
    [InlineData("sqrt(2) * wall", "length", "in", "sqrt(2) × wall")]
    public void A_bare_number_is_given_its_unit_as_its_read(string typed, string field, string document, string written)
    {
        var (graph, at) = Graph(Unit(document));
        Dimension? unit = field switch { "length" => Dimension.Length, "angle" => Dimension.Angle, "count" => Dimension.None, _ => null };
        var parsed = Expressions.Parse(graph, at, typed, unit);
        Assert.True(parsed.Problem is null, parsed.Problem);
        Assert.Equal(written, Expressions.Write(graph, at, parsed.Argument!));
        // What it was given is stored, so reading it back as written gives the same: no bare number is ever kept.
        Assert.Equal(written, Expressions.Write(graph, at, Expressions.Parse(graph, at, written, unit).Argument!));
    }

    [Fact]
    public async Task Worked_case_13_an_inch_document()
    {
        // Typing 2 into a Box's length stores 2 in; typing width + 0.5 stores width + 0.5 in.
        var width = Node.Create("value.number", 1, ("value", Literal.Number(1, NumberUnit.Inch))).WithName("width");
        var box = Node.Create("part.box", 1);
        var graph = Core.Graphs.Graph.Of(width, box) with { Settings = new Settings(NumberUnit.Inch) };
        var length = Expressions.ParseField(graph, box.Id, "2", Dimension.Length).Argument!;
        var height = Expressions.ParseField(graph, box.Id, "width + 0.5", Dimension.Length).Argument!;
        graph = graph.Replace(box.WithArgument("length", length).WithArgument("width", Literal.Number(1, NumberUnit.Inch)).WithArgument("height", height));
        Assert.Equal("2 in", Expressions.Write(graph, box.Id, length));
        Assert.Equal("width + 0.5 in", Expressions.Write(graph, box.Id, height));
        var json = GraphFile.Write(graph);
        Assert.Contains("\"length\": \"in\"", json);
        Assert.Contains("\"unit\": \"in\"", json);
        Assert.DoesNotContain("\"unit\": \"mm\"", json); // every number was typed in inches, and is kept so
        var volume = Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[box.Id]).Part.Volume;
        Assert.Equal(2 * 1 * 1.5 * Math.Pow(25.4, 3), volume, 6);

        // Switching the document to mm changes the labels and what the next bare number means; both numbers stay in inches.
        var metric = graph with { Settings = new Settings(NumberUnit.Millimetre) };
        Assert.Equal("2 in", Expressions.Write(metric, box.Id, metric[box.Id].Arguments["length"]));
        Assert.Equal("width + 0.5 in", Expressions.Write(metric, box.Id, metric[box.Id].Arguments["height"]));
        Assert.Equal("2 mm", Expressions.Write(metric, box.Id, Expressions.ParseField(metric, box.Id, "2", Dimension.Length).Argument!));
        var again = Assert.IsType<PartValue>((await new Evaluator().Evaluate(metric, TestContext.Current.CancellationToken))[box.Id]).Part.Volume;
        Assert.Equal(volume, again);
    }

    [Fact]
    public async Task Switching_the_documents_unit_changes_what_is_shown_and_never_the_model()
    {
        var state = AppState.Empty with { Graph = Examples.Bracket() };
        var before = await new Evaluator().Evaluate(state.Graph, TestContext.Current.CancellationToken);
        var inches = Commands.SetLengthUnit(state, NumberUnit.Inch);
        Assert.Equal(NumberUnit.Inch, inches.Graph.Settings.Length);
        Assert.Equal(state.Graph.Nodes, inches.Graph.Nodes); // every node, every number, as it was
        var after = await new Evaluator().Evaluate(inches.Graph, TestContext.Current.CancellationToken);
        foreach (var node in state.Graph.Nodes)
        {
            Assert.Equal(((PartValue)before[node.Id]).Part.Volume, ((PartValue)after[node.Id]).Part.Volume);
        }

        // The labels follow the document: the plate, 80 × 50 × 8 mm, is 32000 mm³, or about 1.9528 in³.
        var plate = (PartValue)after[state.Graph.Nodes[0].Id];
        Assert.Equal("solid, 32,000 mm³", NodeText.Output(plate, "part.box", state.Graph.Settings));
        Assert.Equal("solid, 1.95 in³", NodeText.Output(plate, "part.box", inches.Graph.Settings));
        Assert.Equal("2 in", new Settings(NumberUnit.Inch).Show(new NumberValue(50.8, Dimension.Length)));
        Assert.Equal("50.8 mm", Settings.Default.Show(new NumberValue(50.8, Dimension.Length)));
        Assert.Equal("30°", new Settings(NumberUnit.Inch).Show(new NumberValue(30, Dimension.Angle)));
        // What a node says it was given doesn't change: the plate was typed in millimetres.
        Assert.Equal("Box: 80 × 50 × 8 mm", NodeText.Describe(inches.Graph, Registry.Default, inches.Graph.Nodes[0]));

        // An edit, undone as any is; and setting the same unit again changes nothing.
        Assert.Same(inches, Commands.SetLengthUnit(inches, NumberUnit.Inch));
        Assert.Equal(NumberUnit.Millimetre, Commands.Undo(inches).Graph.Settings.Length);
        Assert.Equal("in", GraphFile.Read(GraphFile.Write(inches.Graph)).Settings.Length.Key);
    }

    // ----- What is refused, and why

    [Theory]
    [InlineData("made + 0.5", "0.5 of what? Swarf can't tell from the graph whether made is a length, an angle or a plain number, so it won't guess: write 0.5 mm, 0.5 in or 0.5°.")]
    [InlineData("0.5 + made", "0.5 of what? Swarf can't tell from the graph whether made is a length, an angle or a plain number")]
    [InlineData("sizes[0] > 2", "2 of what? Swarf can't tell from the graph whether sizes[0] is a length")]
    [InlineData("min(made, 1)", "1 of what?")]
    [InlineData("10 / 2", "This comes to a plain number, and a length is wanted: give a number its unit, as 10 in.")]
    [InlineData("2 * pi", "This comes to a plain number, and a length is wanted: give a number its unit, as 2 in.")]
    public void A_bare_number_that_cant_be_read_one_way_is_refused_saying_why(string typed, string said)
    {
        var (graph, at) = Graph(NumberUnit.Inch);
        var parsed = Expressions.Parse(graph, at, typed, Dimension.Length);
        Assert.Null(parsed.Argument);
        Assert.StartsWith(said, parsed.Problem);
    }

    [Fact]
    public void A_bare_number_beside_a_function_input_takes_its_declared_unit()
    {
        var body = Node.Create("value.number", 1).WithName("deeper");
        var f = new Function("fn.hole", "Hole", [new FunctionInput("depth", ValueKind.Number, Dimension.Length), new FunctionInput("copies", ValueKind.Number, Dimension.None)], [body]);
        var graph = Core.Graphs.Graph.Empty with { Functions = [f], Settings = new Settings(NumberUnit.Inch) };
        Assert.Equal("depth + 0.1 in", Expressions.Write(graph, body.Id, Expressions.Parse(graph, body.Id, "depth + 0.1").Argument!));
        Assert.Equal("copies − 1", Expressions.Write(graph, body.Id, Expressions.Parse(graph, body.Id, "copies - 1").Argument!));
    }

    [Fact]
    public void A_bare_number_beside_a_sketchs_number_or_a_groups_takes_its_unit()
    {
        // The constrained link: outline's centres refers to the length at the top, 50 mm.
        var graph = Examples.ConstrainedLink() with { Settings = new Settings(NumberUnit.Inch) };
        var link = graph.Nodes[^1].Id;
        Assert.Equal("outline.centres + 1 in", Expressions.Write(graph, link, Expressions.Parse(graph, link, "outline.centres + 1").Argument!));
        Assert.Equal("outline.radius × 2", Expressions.Write(graph, link, Expressions.Parse(graph, link, "outline.radius * 2").Argument!));
    }

    // ----- The decimal comma: in the app's fields of one number, nowhere else

    [Theory]
    [InlineData("2,5", "2.5 mm")]
    [InlineData("2,5 mm", "2.5 mm")]
    [InlineData("2,5 in", "2.5 in")]
    [InlineData(" -0,75 cm ", "-0.75 cm")]
    [InlineData("12,5°", "12.5°")]
    [InlineData("1,2345", "1.2345 mm")] // four places: only a decimal comma reads so
    [InlineData("1234,5", "1234.5 mm")] // four figures before it: no thousands separator writes so
    [InlineData("min(2,5)", "min(2 mm, 5 mm)")] // between brackets, a function's comma
    [InlineData("2.5", "2.5 mm")]
    public void A_decimal_comma_is_read_in_a_field_of_one_number(string typed, string written)
    {
        var (graph, at) = Graph();
        var parsed = Expressions.ParseField(graph, at, typed, typed.Contains('°', StringComparison.Ordinal) ? Dimension.Angle : Dimension.Length);
        Assert.True(parsed.Problem is null, parsed.Problem);
        Assert.Equal(written, Expressions.Write(graph, at, parsed.Argument!));
    }

    [Theory]
    [InlineData("1,234", "\"1,234\" could be 1.234 (a decimal comma) or 1234 (a thousands separator): write it with a point, or without the comma.")]
    [InlineData("12,500 mm", "\"12,500\" could be 12.500 (a decimal comma) or 12500 (a thousands separator)")]
    [InlineData("2,5 + 1", "A decimal comma is read only in a number on its own (2,5 or 2,5 mm); in an expression, write the decimal with a point: 2.5.")]
    [InlineData("wall * 1,5", "A decimal comma is read only in a number on its own")]
    [InlineData("1.234,5", "A decimal comma is read only in a number on its own")]
    public void A_field_that_could_be_read_two_ways_is_refused_saying_why(string typed, string said)
    {
        var (graph, at) = Graph();
        var parsed = Expressions.ParseField(graph, at, typed, Dimension.Length);
        Assert.Null(parsed.Argument);
        Assert.StartsWith(said, parsed.Problem);
    }

    [Fact]
    public void The_assistants_text_never_reads_a_decimal_comma()
    {
        var (graph, at) = Graph();
        var parsed = Expressions.Parse(graph, at, "2,5", Dimension.Length);
        Assert.Null(parsed.Argument);
        Assert.StartsWith("A comma separates what a function takes", parsed.Problem);
        // Numbers are always shown with a point.
        Assert.Equal("2.5 in", Expressions.Number(Literal.Number(2.5, NumberUnit.Inch)));
    }

    // ----- Vectors (D9): three expressions

    [Fact]
    public async Task A_vector_of_expressions_is_worked_out_kept_in_the_file_and_exported_in_millimetres()
    {
        var (graph, at) = Graph(NumberUnit.Inch);
        var box = Node.Create("part.box", 1, ("length", Literal.Number(1, NumberUnit.Inch)), ("width", new Literal(new NumberValue(10, Dimension.Length))), ("height", new Literal(new NumberValue(10, Dimension.Length))));
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(box.Id)));
        graph = graph.Append(box).Append(moved);
        var x = Expressions.Parse(graph, moved.Id, "wall * 2", Dimension.Length).Argument!;
        var y = Expressions.ParseField(graph, moved.Id, "0,5", Dimension.Length).Argument!;
        var z = Expressions.Parse(graph, moved.Id, "inputs.length - 1", Dimension.Length).Argument!;
        graph = graph.Replace(moved.WithArgument("by", Literals.Vector(x, y, z)));
        Assert.Equal("(wall × 2, 0.5 in, inputs.length − 1 in)", Expressions.Write(graph, moved.Id, graph[moved.Id].Arguments["by"]));

        var part = Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[moved.Id]).Part;
        var bounds = part.Bounds();
        Assert.Equal(4 - 12.7, bounds.Min.X, 6); // centred on the origin, then moved by 4 mm
        Assert.Equal(12.7 - 5, bounds.Min.Y, 6);

        var json = GraphFile.Write(graph);
        Assert.Contains("\"call\": \"value.vector\"", json);
        Assert.DoesNotContain("\"vector\":", json);
        var read = GraphFile.Read(json);
        Assert.Equal(json, GraphFile.Write(read));
        Assert.Equal("(wall × 2, 0.5 in, inputs.length − 1 in)", Expressions.Write(read, moved.Id, read[moved.Id].Arguments["by"]));
    }

    [Fact]
    public void The_CSharp_export_writes_millimetres_with_what_was_typed_beside_it()
    {
        var box = Node.Create("part.box", 1, ("length", Literal.Number(2, NumberUnit.Inch)), ("width", Literal.Number(3, NumberUnit.Centimetre)),
            ("height", new Literal(new NumberValue(10, Dimension.Length))));
        var code = CSharpExport.Export(Core.Graphs.Graph.Of(box));
        Assert.Contains("50.8 /* 2 in */", code);
        Assert.Contains("30.0 /* 3 cm */", code);
        Assert.Contains("10.0)", code); // where what was typed is millimetres, the number says it all
        Assert.DoesNotContain("/* 10 mm */", code);
    }
}
