using System.IO.Compression;
using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>A graph's result written as STL, 3MF and STEP: each read back and checked by number, and each refusal
/// saying why.</summary>
public sealed class ShapeExportTests
{
    private static async Task<(Graph Graph, IReadOnlyDictionary<NodeId, Value> Results)> Evaluated(params Node[] nodes)
    {
        var graph = Linked(nodes);
        return (graph, await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken));
    }

    /// <summary>The volume a binary STL's triangles enclose (the divergence theorem over the triangles).</summary>
    private static double StlVolume(byte[] data)
    {
        var count = BitConverter.ToUInt32(data, 80);
        Assert.Equal(84 + 50 * count, (uint)data.Length);
        double volume = 0;
        for (var t = 0; t < count; t++)
        {
            var at = 84 + 50 * t + 12; // after the normal
            Vector3 V(int i) => new(BitConverter.ToSingle(data, at + 12 * i), BitConverter.ToSingle(data, at + 12 * i + 4), BitConverter.ToSingle(data, at + 12 * i + 8));
            volume += Vector3.Dot(V(0), Vector3.Cross(V(1), V(2))) / 6.0;
        }

        return volume;
    }

    [Fact]
    public async Task A_solid_is_written_as_STL_3MF_and_STEP_and_reads_back_the_same()
    {
        var (graph, results) = await Evaluated(Box(30, 20, 10).Named("block"));
        var token = TestContext.Current.CancellationToken;

        var stl = ShapeExport.Write(graph, results, ShapeFormat.Stl, token);
        Assert.Equal(6000, StlVolume(stl.Data), 3);
        Assert.Equal(graph.Nodes[0].Id, stl.Node);

        var step = ShapeExport.Write(graph, results, ShapeFormat.Step, token);
        var read = Importers.ImportStep(new MemoryStream(step.Data), cancellationToken: token);
        Assert.True(read.IsSuccess, read.Error?.Message);
        Assert.Equal(6000, Assert.IsType<Part>(read.Value, exactMatch: false).Volume, 6);

        var threeMf = ShapeExport.Write(graph, results, ShapeFormat.ThreeMf, token);
        using var zip = new ZipArchive(new MemoryStream(threeMf.Data));
        var model = zip.Entries.Single(e => e.FullName.EndsWith(".model", StringComparison.Ordinal));
        using var reader = new StreamReader(model.Open());
        var xml = await reader.ReadToEndAsync(token);
        Assert.Contains("unit=\"millimeter\"", xml);
        Assert.Contains("<triangle", xml);
    }

    [Fact]
    public async Task A_chosen_node_is_written_rather_than_the_graphs_result()
    {
        var token = TestContext.Current.CancellationToken;
        var (graph, results) = await Evaluated(Box(30, 20, 10).Named("block"), Box(10, 10, 10), Disc(5));

        var first = ShapeExport.Write(graph, results, ShapeFormat.Stl, graph.Nodes[0].Id, token);
        Assert.Equal(graph.Nodes[0].Id, first.Node);
        Assert.Equal(6000, StlVolume(first.Data), 3);
        Assert.Equal(1000, StlVolume(ShapeExport.Write(graph, results, ShapeFormat.Stl, graph.Nodes[1].Id, token).Data), 3);

        // The graph's result is a sketch: STL refuses it, naming it as the graph's result; a middle node is named by number.
        Assert.Contains("The graph's result, node 3,", Assert.Throws<ShapeExportException>(() => ShapeExport.Write(graph, results, ShapeFormat.Stl, token)).Message);
        var gone = Assert.Throws<ShapeExportException>(() => ShapeExport.Write(graph, results, ShapeFormat.Stl, NodeId.New(), token));
        Assert.Contains("isn't in the graph", gone.Message);
    }

    [Fact]
    public async Task What_cant_be_written_says_why()
    {
        var token = TestContext.Current.CancellationToken;
        var empty = Graph.Empty;
        Assert.Contains("no nodes", Assert.Throws<ShapeExportException>(() => ShapeExport.Write(empty, new Dictionary<NodeId, Value>(), ShapeFormat.Stl, token)).Message);

        var (sketch, sketchResults) = await Evaluated(Disc(5));
        Assert.Contains("needs a solid", Assert.Throws<ShapeExportException>(() => ShapeExport.Write(sketch, sketchResults, ShapeFormat.Stl, token)).Message);
        Assert.NotEmpty(ShapeExport.Write(sketch, sketchResults, ShapeFormat.Step, token).Data); // STEP takes a sketch's faces

        // An empty sketch is refused in Swarf's words, not Kerf's.
        var (blank, blankResults) = await Evaluated(Sketch(""));
        var nothing = Assert.Throws<ShapeExportException>(() => ShapeExport.Write(blank, blankResults, ShapeFormat.Step, token));
        Assert.Equal("swarf.export-nothing", nothing.Code);
        Assert.Contains("is empty", nothing.Message);

        var (failed, failedResults) = await Evaluated(Box(10, 10, 10), Node("op.fillet", ("edges", TopOf("select.edges", Up)), ("radius", Mm(50))));
        Assert.Contains("failed", Assert.Throws<ShapeExportException>(() => ShapeExport.Write(failed, failedResults, ShapeFormat.Step, token)).Message);

        var notYet = Linked(Box(10, 10, 10));
        Assert.Contains("still being worked out", Assert.Throws<ShapeExportException>(() => ShapeExport.Write(notYet, new Dictionary<NodeId, Value>(), ShapeFormat.Stl, token)).Message);
    }
}
