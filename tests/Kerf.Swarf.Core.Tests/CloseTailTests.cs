using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Close with an outline that isn't one loop (C20): Kerf's MakeFace once left segments out quietly; since 0.7.0
/// it refuses them (Swarf's request 8), and that error is the node's, not a smaller face shown as right.</summary>
public sealed class CloseTailTests
{
    [Fact]
    public async Task An_outline_with_a_tail_is_an_error_not_a_smaller_face()
    {
        // A triangle that comes back to its start, then carries on: Kerf alone gives the triangle, 100 mm², and no word.
        var graph = Graph.Of(
            Node("outline.line", ("from", Vector(0, 0, 0)), ("to", Vector(20, 0, 0))),
            Node("outline.line-to", ("outline", Up), ("to", Vector(20, 10, 0))),
            Node("outline.line-to", ("outline", Up), ("to", Vector(0, 0, 0))),
            Node("outline.line-to", ("outline", Up), ("to", Vector(-5, 0, 0))),
            Node("outline.close", ("outline", Up)));
        var result = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
        var error = Assert.IsType<ErrorValue>(result);
        Assert.Equal("modeling.curves-left-out", error.Code);
    }
}
