using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Where the graph refuses, the exported code throws Swarf's own refusal with the graph's code and words (C9): the cases
/// the roadmap recorded, each said in full here, beside the sweep that checks every kept file by its code.
/// </summary>
public sealed class ExportRefusalTests
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private static Graph Kept(string file) => GraphFile.Read(File.ReadAllText(Path.Combine(ExportSweep.Root(), file)));

    // The graph's failure (its cause's, where it is "not run") and what the exported code threw.
    private static async Task<(ErrorValue Graph, Exception Code)> Both(Graph graph)
    {
        var failed = Assert.IsType<ErrorValue>(ExportSweep.Expected(graph, await new Evaluator().Evaluate(graph, Token)));
        var thrown = Assert.IsAssignableFrom<Exception>(ExportSweep.Build([CSharpExport.Export(graph)])[0]);
        return (failed, thrown);
    }

    private static void SameRefusal(ErrorValue graph, Exception code)
    {
        Assert.Equal("Refused", code.GetType().Name);
        Assert.Equal(graph.Code, ExportSweep.CodeOf(code));
        Assert.Equal(graph.Message, code.GetType().GetProperty("Said")!.GetValue(code));
        Assert.Equal(graph.Try ?? "", code.GetType().GetProperty("Try")!.GetValue(code));
    }

    [Fact]
    public async Task An_intersection_that_leaves_nothing_is_refused_in_the_code_as_in_the_graph()
    {
        var (graph, code) = await Both(Kept("problems/empty-intersection.swarf"));
        Assert.Equal(Operations.BuiltIn.EmptyIntersection, graph.Code);
        SameRefusal(graph, code);
    }

    [Fact]
    public async Task An_intersection_with_every_tool_off_is_refused_in_the_code_as_in_the_graph()
    {
        // The cylinder suppressed, and both moves of it in the list of tools off with it, handing nothing on: the tool is
        // an empty list, which the graph refuses, never the whole target passed through (the reviewer's 100,000 mm³).
        var kept = Kept("forms/intersect-a-list-of-tools.swarf");
        var cylinder = kept.Nodes.Single(n => n.Operation == "part.cylinder");
        var (graph, code) = await Both(kept.Replace(cylinder with { Suppressed = true }));
        Assert.Equal(Operations.BuiltIn.EmptyIntersection, graph.Code);
        SameRefusal(graph, code);
    }
}
