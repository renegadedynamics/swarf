using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A warning raised to travel (<see cref="Notice.RaisedAt"/>, C24) goes on with everything made from what carries it,
/// through a selection too: a Fillet's or a Chamfer's shape reaches it only through the selection of its edges, and what
/// the shape carried was once lost there (found by the early edits, 2 December 2026).
/// </summary>
public sealed class TravelTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly NodeId Above = new("above2test");

    // A box whose value carries a warning raised to travel at a node above it, as a grave one or a model edge's would be.
    private static async Task<Node> Warned(bool grave)
    {
        var box = Node("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
        var part = (PartValue)(await new Evaluator().Evaluate(Graph.Of(box), Token))[box.Id];
        var travelling = new Notice("swarf.test-travelling", "Raised above, to travel.") { RaisedAt = Above, Grave = grave };
        return Node("op.move", ("shape", new Literal(part with { Warnings = [travelling] })), ("by", Vector(0, 0, 0))).Named("moved");
    }

    private static void CarriesOnce(Value value, string what)
    {
        Assert.False(value is ErrorValue, $"{what}: {value}");
        var carried = value.Warnings.Where(w => w.RaisedAt == Above).ToList();
        Assert.True(carried.Count == 1, $"{what} carries {carried.Count}: {string.Join(" | ", value.Warnings.Select(w => w.Message))}");
        Assert.Equal("Raised above, to travel.", carried[0].Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_travelling_warning_goes_on_through_a_fillets_selection_and_a_chamfers(bool grave)
    {
        var moved = await Warned(grave);
        var round = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(moved), ".ParallelTo(Axis.Z)")), ("radius", Mm(2)));
        var chamfer = Node("op.chamfer", ("edges", Select(BuiltIn.SelectEdges, Ref(round), ".GroupBy(Axis.Z).Last()")), ("length", Mm(0.5)));
        var results = await new Evaluator().Evaluate(Graph.Of(moved, round, chamfer), Token);
        CarriesOnce(results[moved.Id], "the Move");
        CarriesOnce(results[round.Id], "the Fillet");
        CarriesOnce(results[chamfer.Id], "the Chamfer");
        Assert.Equal(grave, results[chamfer.Id].Warnings.Single(w => w.RaisedAt == Above).Grave);
    }

    [Fact]
    public async Task It_goes_on_through_a_selector_node_a_selection_with_no_rule_and_a_selection_of_faces_of_faces()
    {
        var moved = await Warned(grave: true);
        // A selector node: the selection, named, and the Fillet given it.
        var picked = Selecting(BuiltIn.SelectEdges, Ref(moved), ".ParallelTo(Axis.Z)");
        var fromNode = Node("op.fillet", ("edges", Ref(picked)), ("radius", Mm(2)));
        // No rule chosen yet (D7): the shape handed on unchanged, still carrying what it carried.
        var unchosen = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(moved), null)), ("radius", Mm(2)));
        var results = await new Evaluator().Evaluate(Graph.Of(moved, picked, fromNode, unchosen), Token);
        CarriesOnce(results[picked.Id], "the selector node");
        CarriesOnce(results[fromNode.Id], "the Fillet of the selector node");
        CarriesOnce(results[unchosen.Id], "the Fillet with no rule");
    }

    [Fact]
    public async Task A_selection_of_a_shape_carrying_nothing_says_nothing_new()
    {
        var box = Node("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
        var round = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(box), ".ParallelTo(Axis.Z)")), ("radius", Mm(2)));
        var results = await new Evaluator().Evaluate(Graph.Of(box, round), Token);
        Assert.DoesNotContain(results[round.Id].Warnings, w => w.RaisedAt is not null);
    }
}
