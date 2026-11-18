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
        Node.Create("value.number", 1, ("value", new Literal(new NumberValue(value, unit)))).WithName(name);

    // inputs (length 60, width 30), wall 2 mm, count 4, then the node the expression is for.
    private static (Graph Graph, NodeId At) Graph()
    {
        var inputs = Node.Create(Flow.Object, 1).WithName("inputs").WithBlocks(Block.Of("nodes", Number("length", 60), Number("width", 30)));
        var at = Node.Create("value.number", 1).WithName("result");
        return (Core.Graphs.Graph.Of(inputs, Number("wall", 2), Number("count", 4, Dimension.None), Number("plate width", 50), at), at.Id);
    }

    private static async Task<Value> Worked(string text, Dimension? unit = Dimension.Length)
    {
        var (graph, at) = Graph();
        var parsed = Expressions.Parse(graph, at, text, unit);
        Assert.True(parsed.Problem is null, parsed.Problem);
        graph = graph.Replace(graph[at].WithArgument("value", parsed.Argument!));
        return (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[at];
    }

    [Theory]
    [InlineData("inputs.length - 2 * wall", "inputs.length − 2 × wall")]
    [InlineData("wall + 2", "wall + 2")]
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
    public void Read_and_written_back_as_the_graph_shows_it(string typed, string written)
    {
        var (graph, at) = Graph();
        var parsed = Expressions.Parse(graph, at, typed, Dimension.Length);
        Assert.True(parsed.Problem is null, parsed.Problem);
        Assert.Equal(written, Expressions.Write(graph, at, parsed.Argument!));
        Assert.Equal(written, Expressions.Write(graph, at, Expressions.Parse(graph, at, written, Dimension.Length).Argument!)); // and back again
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
    [InlineData("wall + 2", 4, Dimension.Length)] // a bare number beside a length is millimetres
    [InlineData("floor(inputs.length / 15 mm)", 4, Dimension.None)]
    [InlineData("sin(30°)", 0.5, Dimension.None)]
    [InlineData("atan2(1, 1)", 45, Dimension.Angle)]
    [InlineData("round(inputs.width / 4)", 8, Dimension.Length)] // 7.5 rounds away from zero
    [InlineData("count * pi", 4 * Math.PI, Dimension.None)]
    public async Task Worked_out_with_their_units(string text, double number, Dimension unit)
    {
        var value = Assert.IsType<NumberValue>(await Worked(text, null));
        Assert.Equal(number, value.Number, 9);
        Assert.Equal(unit, value.Dimension);
    }

    [Theory]
    [InlineData("wall + 30°", "Can't add a length and an angle")]
    [InlineData("count + wall", "Can't add a plain number and a length")] // a plain number from a node isn't made millimetres
    [InlineData("sqrt(wall)", "sqrt takes a plain number, not a length")]
    [InlineData("wall / 0", "Can't divide by zero")]
    [InlineData("min(wall, count)", "min takes two of the same kind")]
    public async Task Units_that_dont_go_together_are_the_nodes_error(string text, string said)
    {
        Assert.Contains(said, Assert.IsType<ErrorValue>(await Worked(text, null)).Message);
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
