using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A deleted input is missing, and says so, whatever default the parameter has (the review of F9b, 21 November 2026): a
/// Revolve's Axis, whose default is the sketch's own vertical, given an axis node that is then deleted, is a missing
/// input with its error, never quietly turned about the sketch's vertical; the same where a function's input that fed it
/// is removed, and in a vector's number.
/// </summary>
public sealed class DeletedAxisTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private const string Square = "line a (10, 5) (20, 5)\nline b (20, 5) (20, 15)\nline c (20, 15) (10, 15)\nline d (10, 15) (10, 5)\n" +
                                  "coincident a.end b.start\ncoincident b.end c.start\ncoincident c.end d.start\ncoincident d.end a.start";

    [Fact]
    public async Task Deleting_the_axis_node_a_revolve_uses_leaves_its_axis_missing_and_said()
    {
        var sketch = Core.Sketching.SketchNodes.WithText(Node.Create(Flow.Sketch, 1, ("plane", new Literal(PlaneValue.Named("XZ")!)))
            .WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes)), Square).Sketch!;
        var pivot = Node.Create("axis.through", 1, ("axis", new Literal(AxisValue.Named("Z")!)), ("point", Literals.Vector(30, 0, 0))).WithName("pivot");
        var revolve = Node.Create("op.revolve", 1, ("sketch", new NodeReference(sketch.Id)), ("axis", new NodeReference(pivot.Id)), ("result", new Literal(new ChoiceValue("new"))));
        var s = AppState.Empty with { Graph = Graph.Of(sketch, pivot, revolve) };

        var plan = Deleting.Plan(s.Graph, Registry, pivot.Id)!;
        Assert.True(plan.Asks);
        var deleted = Commands.DeleteNode(s, pivot.Id, Registry);
        var axis = Assert.IsType<Missing>(deleted.Graph[revolve.Id].Arguments["axis"]);
        Assert.Equal("pivot", axis.Deleted);
        var error = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(deleted.Graph, TestContext.Current.CancellationToken))[revolve.Id]);
        Assert.Contains("pivot was deleted", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Removing_a_functions_input_that_fed_a_revolves_axis_leaves_it_missing()
    {
        var sketch = Core.Sketching.SketchNodes.WithText(Node.Create(Flow.Sketch, 1).WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes)), Square).Sketch!;
        var revolve = Node.Create("op.revolve", 1, ("sketch", new NodeReference(sketch.Id)), ("axis", new Input("pivot")));
        var function = new Function("fn.turn", "Turn", SchematiqList.Create(new FunctionInput("pivot", ValueKind.Axis)), SchematiqList.Create(sketch, revolve));
        var graph = Graph.Of(Node.Create("part.box", 1, ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)))) with { Functions = SchematiqList.Create(function) };
        var plan = Commands.PlanFunction(graph, Registry, function with { Inputs = SchematiqList.Create<FunctionInput>() })!;
        var after = plan.After.Function("fn.turn")!.Body[^1];
        Assert.IsType<Missing>(after.Arguments["axis"]);
    }
}
