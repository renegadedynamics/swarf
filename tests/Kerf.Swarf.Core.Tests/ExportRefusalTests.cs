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
        // A failure in a function's body is said by the graph "In Drill: …", where the call is; the code throws it in the
        // body, its words the node's own.
        var words = graph.Within is not null && graph.Message.IndexOf(": ", StringComparison.Ordinal) is var colon and > 0 && graph.Message.StartsWith("In ", StringComparison.Ordinal)
            ? graph.Message[(colon + 2)..]
            : graph.Message;
        Assert.Equal(words, code.GetType().GetProperty("Said")!.GetValue(code));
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

    [Theory]
    [InlineData("problems/hole-kind-not-an-option.swarf")]
    [InlineData("problems/hole-kind-not-a-choice.swarf")]
    public async Task A_choice_that_isnt_one_compiles_and_throws_the_graphs_error(string file)
    {
        // A key no option has, given to a function's choice; a number given where a choice goes: the code compiles, and
        // throws where the node fails, with its code and words.
        var (graph, code) = await Both(Kept(file));
        Assert.Equal("swarf.wrong-argument", graph.Code);
        SameRefusal(graph, code);
    }

    [Theory]
    [InlineData("problems/hole-kind-not-an-option.swarf")]
    [InlineData("problems/hole-kind-not-a-choice.swarf")]
    public async Task With_any_step_off_a_choice_that_isnt_one_still_compiles(string file)
    {
        var kept = Kept(file);
        foreach (var node in kept.EveryNode().Where(n => HandingOn.CanSuppress(kept, n.Id)))
        {
            var off = kept.Replace(node with { Suppressed = true });
            var expected = ExportSweep.Expected(off, await new Evaluator().Evaluate(off, Token));
            string program;
            try
            {
                program = CSharpExport.Export(off);
            }
            catch (ExportException e) when (expected is null && e.Code == ExportException.Nothing)
            {
                continue; // every node off: nothing to export, as the graph gives nothing
            }

            Assert.True(ExportSweep.Same(expected, ExportSweep.Build([program])[0], out var why), $"{node.Name ?? node.Operation} off: {why}");
        }
    }
}
