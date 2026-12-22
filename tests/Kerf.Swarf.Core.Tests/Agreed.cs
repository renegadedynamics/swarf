using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The last node of a graph, worked out by the graph and by the C# it exports, which must agree (C9): the same volume and
/// place where it makes a solid, the same code and words where it refuses. So each test of a feature is of both.
/// </summary>
internal static class Agreed
{
    public static async Task<Value> Last(params Node[] nodes)
    {
        var graph = Linked(nodes);
        var value = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
        var said = new List<IReadOnlyList<string>>();
        var made = ExportSweep.Build([CSharpExport.Export(graph)], said)[0];
        Assert.False(made is InvalidProgramException, $"The code doesn't compile: {made}");
        if (value is ErrorValue error)
        {
            Assert.True(made is Exception, $"The graph refuses, and the code makes a part: {error.Code}: {error.Message}");
            var thrown = Assert.IsAssignableFrom<Exception>(made);
            // Kerf's own refusals are thrown with Kerf's words, which the graph explains; Swarf's are the same in both.
            if (thrown.GetType().Name == "Refused")
            {
                Assert.Equal(error.Code, ExportSweep.CodeOf(thrown));
                Assert.Equal(error.Message, thrown.GetType().GetProperty("Said")!.GetValue(thrown));
            }

            return value;
        }

        var part = Assert.IsAssignableFrom<Part>(made is Exception e ? throw new Xunit.Sdk.XunitException($"The code threw: {e}") : made);
        var expected = Assert.IsType<PartValue>(value).Part;
        Assert.True(expected.IsValid);
        Assert.Equal(expected.Volume, part.Volume, 9);
        Assert.Equal(expected.Solids().Count, part.Solids().Count);
        if (expected.Solids().Count > 0)
        {
            var (a, b) = (expected.Center(), part.Center());
            Assert.True((a - b).Magnitude < 1e-9, $"{a} in the graph, {b} in the code.");
        }

        // What the node warns of, the code warns of too: a selection's memory apart, which only the graph has, and a
        // taper's choices that changed nothing, which are said of the node's choices, and the code has none.
        Assert.All(value.Warnings.Where(w => w.Code is not (Operations.BuiltIn.TaperRoundsNothing or Operations.BuiltIn.TaperNoHoles) && !w.Code.StartsWith("swarf.select", StringComparison.Ordinal)), w => Assert.Contains(w.Code, said[0]));
        return value;
    }

    public static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    public static ErrorValue ErrorOf(Value v) => v as ErrorValue ?? throw new Xunit.Sdk.XunitException($"Not an error: {v}");
}
