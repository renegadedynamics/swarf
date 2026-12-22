using Kerf.Geometry;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The last node of a graph, whatever it gives, worked out three ways that must agree (C9, C13): the graph, the graph saved
/// and opened again, and the C# it exports, with the same code and words where it refuses. So each test of a point or a
/// curve is of all three.
/// </summary>
internal static class BothWays
{
    public static async Task<Value> Last(params Node[] nodes) => await Last(Linked(nodes));

    public static async Task<Value> Last(Graph given)
    {
        var graph = await Filled(given); // each selector remembering what it selects, as the app keeps it
        var token = TestContext.Current.CancellationToken;
        var last = graph.Nodes[^1].Id;
        var value = (await new Evaluator().Evaluate(graph, token))[last];
        var text = GraphFile.Write(graph);
        var opened = GraphFile.Read(text);
        Assert.Equal(text, GraphFile.Write(opened));
        var again = (await new Evaluator().Evaluate(opened, token))[last];
        Assert.Equal((value.Kind, value.Summary), (again.Kind, again.Summary));

        var said = new List<IReadOnlyList<string>>();
        var made = ExportSweep.Build([CSharpExport.Export(graph)], said)[0];
        Assert.False(made is InvalidProgramException, $"The code doesn't compile: {made}");
        if (value is ErrorValue error)
        {
            Assert.True(made is Exception, $"The graph refuses, and the code doesn't: {error.Code}: {error.Message}");
            if (made!.GetType().Name == "Refused")
            {
                Assert.Equal(error.Code, ExportSweep.CodeOf((Exception)made));
                Assert.Equal(error.Message, made.GetType().GetProperty("Said")!.GetValue(made));
            }

            return value;
        }

        Assert.True(ExportSweep.Same(value, made, out var why), $"{why}: {(made as Exception)?.ToString()}");
        // A selection picked by number is warned of by its node alone, as the code's numbers can't change.
        Assert.All(value.Warnings.Where(w => w.Code != "swarf.picked-by-number"), w => Assert.Contains(w.Code, said[0]));
        return value;
    }

    public static ErrorValue ErrorOf(Value v) => v as ErrorValue ?? throw new Xunit.Sdk.XunitException($"Not an error: {v}");

    /// <summary>A point, to a hair.</summary>
    public static void At(double x, double y, double z, Value value)
    {
        var v = value as VectorValue ?? throw new Xunit.Sdk.XunitException($"Not a point: {value} {(value as ErrorValue)?.Message}");
        Near(new Point3D(x, y, z), new Point3D(v.X, v.Y, v.Z));
    }

    public static void Near(Point3D expected, Point3D actual, double within = 1e-6) =>
        Assert.True(expected.DistanceTo(actual) < within, $"({actual.X}, {actual.Y}, {actual.Z}), not ({expected.X}, {expected.Y}, {expected.Z})");
}
