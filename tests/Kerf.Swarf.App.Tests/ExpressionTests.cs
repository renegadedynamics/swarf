using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Expressions (docs/expressions.md, part 1): read from text into a tree of calls, written back the same,
/// worked out with their units checked.</summary>
public sealed class ExpressionTests
{
    private static Node Number(string name, double value, Dimension unit = Dimension.Length) =>
        Node.Create("value.number", 1, ("value", new Literal(new NumberValue(value, unit))), ("kind", new Literal(new ChoiceValue(BuiltIn.NumberKindOf(unit))))).WithName(name);

    // inputs (length 60, width 30), wall 2 mm, count 4, then the node the expression is for.
    private static (Graph Graph, NodeId At) Graph()
    {
        var inputs = Node.Create(Flow.Group, 1).WithName("inputs").WithBlocks(Block.Of("nodes", Number("length", 60), Number("width", 30)));
        var at = Node.Create("value.number", 1).WithName("result");
        return (Core.Graphs.Graph.Of(inputs, Number("wall", 2), Number("count", 4, Dimension.None), Number("plate width", 50), at), at.Id);
    }

    // Worked out in a Number node of the kind given (a Yes or no node for a condition), as the inspector reads it there.
    private static async Task<Value> Worked(string text, Dimension? unit = Dimension.Length, string operation = "value.number")
    {
        var (graph, at) = Graph();
        var parsed = Expressions.Parse(graph, at, text, unit);
        Assert.True(parsed.Problem is null, parsed.Problem);
        var node = (graph[at] with { Operation = operation }).WithArgument("value", parsed.Argument!);
        graph = graph.Replace(operation == "value.number" && unit is { } kind ? node.WithArgument("kind", new Literal(new ChoiceValue(BuiltIn.NumberKindOf(kind)))) : node);
        return (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[at];
    }

    [Theory]
    [InlineData("inputs.length - 2 * wall", "inputs.length − 2 × wall")]
    [InlineData("wall + 2", "wall + 2 mm")] // a bare number beside a length is given the document's unit as it's read
    [InlineData("(wall + 1 mm) * count", "(wall + 1 mm) × count")]
    [InlineData("wall - (count - 1) * 2 mm", "wall − (count − 1) × 2 mm")]
    [InlineData("inputs.length - wall - wall", "inputs.length − wall − wall")]
    [InlineData("inputs.length - (wall - wall)", "inputs.length − (wall − wall)")]
    [InlineData("floor(inputs.length / 15 mm)", "floor(inputs.length ÷ 15 mm)")]
    [InlineData("max(wall, 3 mm) ÷ 2", "max(wall, 3 mm) ÷ 2")]
    [InlineData("plate width / 2", "plate width ÷ 2")]
    [InlineData("-wall * 2", "−wall × 2")]
    [InlineData("sin(30°) * pi", "sin(30°) × pi")]
    [InlineData("@wall * 3", "wall × 3")]
    [InlineData("wall > 1 and count < 5", "wall > 1 mm and count < 5")]
    [InlineData("not (wall = 2 or count >= 4)", "not (wall = 2 mm or count ≥ 4)")]
    [InlineData("wall <= 3 mm or not yes", "wall ≤ 3 mm or not yes")]
    [InlineData("(wall > 1 or count > 1) and wall != 2", "(wall > 1 mm or count > 1) and wall ≠ 2 mm")]
    [InlineData("wall + 1 > count * 1 mm", "wall + 1 mm > count × 1 mm")]
    [InlineData("2 in + 3 mm", "2 in + 3 mm")]
    [InlineData("1 ft - 2 cm + 0.5 m", "1 ft − 2 cm + 0.5 m")]
    public void Read_and_written_back_as_the_graph_shows_it(string typed, string written)
    {
        var (graph, at) = Graph();
        // Read for a box that takes any number: what each is, and that it reads back the same.
        var parsed = Expressions.Parse(graph, at, typed);
        Assert.True(parsed.Problem is null, parsed.Problem);
        Assert.Equal(written, Expressions.Write(graph, at, parsed.Argument!));
        Assert.Equal(written, Expressions.Write(graph, at, Expressions.Parse(graph, at, written).Argument!)); // and back again
    }

    [Fact]
    public void A_plain_number_or_one_name_stays_a_literal_or_a_reference()
    {
        var (graph, at) = Graph();
        Assert.Equal(new Literal(new NumberValue(40, Dimension.Length)), Expressions.Parse(graph, at, "40", Dimension.Length).Argument);
        Assert.Equal(new Literal(new NumberValue(30, Dimension.Angle)), Expressions.Parse(graph, at, "30°", Dimension.Angle).Argument);
        Assert.IsType<NodeReference>(Expressions.Parse(graph, at, "wall").Argument);
        Assert.IsType<PathReference>(Expressions.Parse(graph, at, "inputs.width").Argument);
    }

    [Theory]
    [InlineData("inputs.length - 2 * wall", 56, Dimension.Length)]
    [InlineData("wall + 2", 4, Dimension.Length)] // a bare number beside a length is in the document's unit, here mm
    [InlineData("2 in + 3 mm", 53.8, Dimension.Length)]
    [InlineData("floor(inputs.length / 15 mm)", 4, Dimension.None)]
    [InlineData("sin(30°)", 0.5, Dimension.None)]
    [InlineData("atan2(1, 1)", 45, Dimension.Angle)]
    [InlineData("round(inputs.width / 4 mm) * 1 mm", 8, Dimension.Length)] // 7.5 rounds away from zero; a length is rounded in a unit said
    [InlineData("count * pi", 4 * Math.PI, Dimension.None)]
    public async Task Worked_out_with_their_units(string text, double number, Dimension unit)
    {
        var value = Assert.IsType<NumberValue>(await Worked(text, unit));
        Assert.Equal(number, value.Number, 9);
        Assert.Equal(unit, value.Dimension);
    }

    [Theory]
    [InlineData("wall > 1", true)] // the bare 1 is in the document's unit, beside a length
    [InlineData("count != 4", false)]
    [InlineData("inputs.width / 3 = 10", true)]
    [InlineData("0.1 + 0.2 = 0.3", true)] // equal to within a billionth, so a sum's last bits don't matter
    [InlineData("wall >= 2 and not (count < 4)", true)]
    [InlineData("no or wall < 1", false)]
    public async Task Yes_or_no_worked_out(string text, bool expected)
    {
        Assert.Equal(new BooleanValue(expected), await Worked(text, null, "value.boolean"));
    }

    [Theory]
    [InlineData("wall + 30°", "wall + 30° mixes a length and an angle, which can't go together: give them one kind.")]
    [InlineData("count + wall", "count + wall mixes a plain number and a length")] // a plain number from a node isn't made millimetres
    [InlineData("sqrt(wall)", "sqrt takes a plain number, and wall is a length.")]
    [InlineData("min(wall, count)", "min(wall, count) mixes a length and a plain number")]
    [InlineData("wall > 30°", "wall > 30° mixes a length and an angle")]
    public void Units_that_dont_go_together_are_refused_as_theyre_typed(string text, string said)
    {
        // What can only fail when worked out is refused when typed (owner's ruling on #158), saying why.
        var (graph, at) = Graph();
        var parsed = Expressions.Parse(graph, at, text);
        Assert.Null(parsed.Argument);
        Assert.StartsWith(said, parsed.Problem);
    }

    [Fact]
    public async Task What_only_working_out_can_tell_is_the_nodes_error()
    {
        Assert.Contains("Can't divide by zero", Assert.IsType<ErrorValue>(await Worked("wall / 0")).Message);
    }

    [Theory]
    [InlineData("wall +", "ends too soon")]
    [InlineData("wall * (2 + 1", "closing bracket")]
    [InlineData("height * 2", "no node called height")]
    [InlineData("max(wall)", "max takes 2 numbers, not 1")]
    [InlineData("wall $ 2", "\"$\" isn't part of an expression")]
    [InlineData("pass * 2", "isn't in a loop")]
    [InlineData("", "nothing to work out")]
    public void What_cant_be_read_says_why_and_where(string text, string said)
    {
        var (graph, at) = Graph();
        var parsed = Expressions.Parse(graph, at, text);
        Assert.Null(parsed.Argument);
        Assert.Contains(said, parsed.Problem);
    }
}
