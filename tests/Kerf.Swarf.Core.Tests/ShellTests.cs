using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Shell (roadmap Later, owner's order, 16 November 2026): a solid hollowed to a wall, faces left open, checked
/// against volumes worked by hand, exported as the same Offset call.</summary>
public sealed class ShellTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    // A 40 × 30 × 20 box, shelled open at the top.
    private static Node[] Box(string side, double thickness = 2) =>
    [
        S.Box(40, 30, 20),
        Node("op.shell", ("shape", Up), ("openings", TopOf("select.faces", Up)), ("thickness", Mm(thickness)), ("side", Choice(side))),
    ];

    [Fact]
    public async Task Inside_keeps_the_outside_and_takes_the_walls_in()
    {
        var part = Assert.IsType<PartValue>(await Last(Box("Inside"))).Part;
        // The box, less a 36 × 26 × 18 cavity open at the top.
        Assert.Equal(40 * 30 * 20 - 36 * 26 * 18, part.Volume, 6);
        Assert.Equal(40, part.Shape.Bounds().Max.X - part.Shape.Bounds().Min.X, 6);
    }

    [Fact]
    public async Task Outside_keeps_the_inside_and_puts_the_walls_round_it()
    {
        var part = Assert.IsType<PartValue>(await Last(Box("Outside"))).Part;
        // Walls 2 mm round the box and under it, their outer edges rounded: wider than the box, the cavity the box itself.
        Assert.Equal(44, part.Shape.Bounds().Max.X - part.Shape.Bounds().Min.X, 6);
        Assert.InRange(part.Volume, 44 * 34 * 22 - 40 * 30 * 20 - 300, 44 * 34 * 22 - 40 * 30 * 20);
        Assert.True(part.IsValid);
    }

    [Fact]
    public async Task Walls_too_thick_for_the_shape_are_Kerfs_error()
    {
        var value = await Last(Box("Inside", thickness: 16));
        Assert.IsType<ErrorValue>(value);
    }

    [Fact]
    public async Task It_exports_as_Kerfs_Offset_and_gives_the_graphs_result()
    {
        foreach (var side in new[] { "Inside", "Outside" })
        {
            var graph = Graph.Of(Box(side));
            var expected = (PartValue)(await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
            var code = CSharpExport.Export(graph);
            Assert.Contains("Offset(", code);
            var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
            Assert.Equal(expected.Part.Volume, part.Volume);
        }
    }
}
