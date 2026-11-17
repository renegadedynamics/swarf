using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Cone, torus and wedge (owner's order, 16 November 2026): volumes against their formulas, the wedge as a ramp
/// with Z up, the loud cases, and the export.</summary>
public sealed class PrimitiveTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private static Node Cone(double bottom, double top, double height) =>
        Node("part.cone", ("bottom", Mm(bottom)), ("top", Mm(top)), ("height", Mm(height)));

    private static Node Wedge(double top) => Node("part.wedge", ("length", Mm(40)), ("width", Mm(10)), ("height", Mm(20)), ("top", Mm(top)));

    [Fact]
    public async Task A_cone_and_a_frustum()
    {
        Assert.Equal(Math.PI * 100 * 20 / 3, PartOf(await Last(Cone(10, 0, 20))).Volume, 6);
        Assert.Equal(Math.PI * 20 / 3 * (100 + 50 + 25), PartOf(await Last(Cone(10, 5, 20))).Volume, 6);
        Assert.IsType<ErrorValue>(await Last(Cone(0, 0, 20)));
    }

    [Fact]
    public async Task A_torus_is_two_pi_squared_R_r_squared_and_a_tube_too_fat_is_an_error()
    {
        Assert.Equal(2 * Math.PI * Math.PI * 20 * 16, PartOf(await Last(Node("part.torus", ("major", Mm(20)), ("minor", Mm(4))))).Volume, 6);
        Assert.IsType<ErrorValue>(await Last(Node("part.torus", ("major", Mm(4)), ("minor", Mm(4)))));
    }

    [Fact]
    public async Task A_wedge_is_a_ramp_with_its_top_at_the_minus_X_end()
    {
        var ramp = PartOf(await Last(Wedge(10)));
        Assert.Equal((40 + 10) / 2.0 * 20 * 10, ramp.Volume, 6);
        var b = ramp.Shape.Bounds();
        Assert.Equal(-10, b.Min.Z, 6);
        Assert.Equal(10, b.Max.Z, 6);
        var top = ramp.Faces().OrderByDescending(f => f.Center().Z).First().Bounds();
        Assert.Equal(-20, top.Min.X, 6);
        Assert.Equal(-10, top.Max.X, 6);

        Assert.Equal(40 / 2.0 * 20 * 10, PartOf(await Last(Wedge(0))).Volume, 6); // sharp
        Assert.Equal(40 * 20 * 10, PartOf(await Last(Wedge(40))).Volume, 6); // a box
        Assert.IsType<ErrorValue>(await Last(Wedge(50)));
    }

    [Fact]
    public async Task Each_exports_as_Kerfs_object_and_gives_the_graphs_result()
    {
        foreach (var node in new[] { Cone(10, 5, 20), Node("part.torus", ("major", Mm(20)), ("minor", Mm(4))), Wedge(10) })
        {
            var graph = Graph.Of(node);
            var expected = PartOf((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
            var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph)));
            Assert.Equal(expected.Volume, part.Volume, 9);
        }
    }
}
