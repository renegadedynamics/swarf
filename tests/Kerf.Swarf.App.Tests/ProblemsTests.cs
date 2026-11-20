using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The model's problems as one list (Problems): root causes first, what waits on each under it, through loops, ifs,
/// groups and functions; never a problem that has gone, never one hidden; and the same as the assistants' check.
/// </summary>
public sealed class ProblemsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static IReadOnlyDictionary<string, string> Args(params (string Key, string Value)[] pairs) =>
        pairs.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);

    private static (FileWorkspace Workspace, AssistantTools Tools) Empty()
    {
        var w = new FileWorkspace(Graph.Empty);
        return (w, new AssistantTools(w));
    }

    private static Node Named(FileWorkspace w, string name) => Tree.AllNodes(w.State.Graph).Single(n => n.Name == name);

    /// <summary>A box, a fillet too large for its upright edges, and three nodes after it.</summary>
    private static async Task<(FileWorkspace W, AssistantTools Tools)> Chain()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "30"), ("width", "20"), ("height", "10")), name: "block", cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(.ParallelTo(Axis.Z))"), ("radius", "50 mm")), name: "round", cancellationToken: Token);
        await tools.Add("op.move", Args(("by", "(0, 0, 5)")), name: "lifted", cancellationToken: Token);
        await tools.Add("op.rotate", Args(("angle", "90°")), name: "turned", cancellationToken: Token);
        await tools.Add("op.move", Args(("by", "(1, 0, 0)")), name: "nudged", cancellationToken: Token);
        await w.Settle(Token);
        return (w, tools);
    }

    [Fact]
    public async Task One_failure_is_one_problem_with_the_nodes_waiting_on_it_under_it()
    {
        var (w, _) = await Chain();
        var list = Problems.Of(w.State);
        var problem = Assert.Single(list.Items);
        Assert.Equal(ProblemKind.Error, problem.Kind);
        Assert.Equal(Named(w, "round").Id, problem.Node);
        Assert.Equal([Named(w, "lifted").Id, Named(w, "turned").Id, Named(w, "nudged").Id], problem.Waiting);
        Assert.Equal("3 nodes wait on this", Problems.WaitingText(problem.Waiting.Count));
        Assert.NotNull(problem.Try);
        Assert.NotEmpty(problem.Where);
        Assert.False(list.Working);
        Assert.Equal("1 error", list.Counted);
    }

    [Fact]
    public async Task A_problem_fixed_is_gone_at_once_and_one_being_worked_out_isnt_shown()
    {
        var (w, tools) = await Chain();
        Assert.Single(Problems.Of(w.State).Items);

        // The fix, before it's worked out: the old failure belongs to the old graph, so it's gone already, and the list
        // says it's still working rather than "no problems".
        await tools.Set("round", Args(("radius", "2 mm")), Token);
        w.Apply(s => Commands.SetArgument(s, Named(w, "round").Id, "radius", new Literal(new NumberValue(3, Dimension.Length))));
        var working = Problems.Of(w.State);
        Assert.Empty(working.Items);
        Assert.True(working.Working);

        await w.Settle(Token);
        var settled = Problems.Of(w.State);
        Assert.Empty(settled.Items);
        Assert.False(settled.Working);
        Assert.Equal("no problems", settled.Counted);
    }

    [Fact]
    public async Task Two_independent_failures_are_two_problems_errors_before_warnings()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "30"), ("width", "20"), ("height", "10")), name: "a", cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(.ParallelTo(Axis.Z))"), ("radius", "50 mm")), name: "first", cancellationToken: Token);
        await tools.Add("Box", Args(("length", "30"), ("width", "20"), ("height", "10")), name: "b", cancellationToken: Token);
        await tools.Add("op.shell", Args(("thickness", "40 mm")), name: "second", cancellationToken: Token);
        // A cut that misses: a warning, not an error.
        await tools.Add("Cylinder", Args(("radius", "2"), ("height", "4")), name: "far", cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "above"), ("by", "(80, 0, 0)")), cancellationToken: Token);
        await tools.Add("Cut", Args(("target", "@b"), ("tool", "above")), name: "missed", cancellationToken: Token);
        await w.Settle(Token);

        var list = Problems.Of(w.State);
        Assert.Equal([ProblemKind.Error, ProblemKind.Error, ProblemKind.Warning], list.Items.Select(p => p.Kind));
        Assert.Equal([Named(w, "first").Id, Named(w, "second").Id, Named(w, "missed").Id], list.Items.Select(p => p.Node));
        Assert.All(list.Items, p => Assert.Empty(p.Waiting));
        Assert.Equal("2 errors and 1 warning", list.Counted);
    }

    [Fact]
    public async Task A_not_run_names_its_cause_through_a_loop()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "30"), ("width", "20"), ("height", "10")), cancellationToken: Token);
        await tools.Add("flow.repeat", Args(("count", "2")), name: "loop", cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(.ParallelTo(Axis.Z))"), ("radius", "50 mm")), name: "inner", into: "2.body", cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "@loop"), ("by", "(0, 0, 5)")), name: "after", after: "2", cancellationToken: Token);
        await w.Settle(Token);
        AssertRootWithWaiting(w, "inner", "loop", "after");
    }

    [Fact]
    public async Task A_not_run_names_its_cause_through_an_if()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "30"), ("width", "20"), ("height", "10")), cancellationToken: Token);
        await tools.Add("flow.if", Args(("condition", "yes")), name: "choice", cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(.ParallelTo(Axis.Z))"), ("radius", "50 mm")), name: "inner", into: "2.then", cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "@choice"), ("by", "(0, 0, 5)")), name: "after", after: "2", cancellationToken: Token);
        await w.Settle(Token);
        AssertRootWithWaiting(w, "inner", "choice", "after");
    }

    [Fact]
    public async Task A_not_run_names_its_cause_through_a_group()
    {
        var (w, tools) = Empty();
        await tools.Add("value.group", name: "part", cancellationToken: Token);
        await tools.Add("Box", Args(("length", "30"), ("width", "20"), ("height", "10")), into: "1.nodes", cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(.ParallelTo(Axis.Z))"), ("radius", "50 mm")), name: "inner", into: "1.nodes", cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "@part"), ("by", "(0, 0, 5)")), name: "after", after: "1", cancellationToken: Token);
        await w.Settle(Token);
        var list = Problems.Of(w.State);
        var problem = Assert.Single(list.Items, p => p.Kind == ProblemKind.Error);
        Assert.Equal(Named(w, "inner").Id, problem.Node);
        Assert.Contains(Named(w, "after").Id, problem.Waiting);
        Assert.Equal(Named(w, "inner").Id, Problems.RootOf(w.State, Named(w, "after").Id));
    }

    [Fact]
    public async Task A_not_run_names_its_cause_through_a_function()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "30"), ("width", "20"), ("height", "10")), cancellationToken: Token);
        tools.NewFunction("Round", ["shape:solid"]);
        await tools.Add("op.move", Args(("shape", "input(shape)"), ("by", "(0, 0, 0)")), into: "round:", cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(.ParallelTo(Axis.Z))"), ("radius", "50 mm")), into: "round:", cancellationToken: Token);
        await tools.Add("Round", Args(("shape", "@1")), name: "call", cancellationToken: Token);
        await tools.Add("op.move", Args(("by", "(0, 0, 5)")), name: "after", cancellationToken: Token);
        await w.Settle(Token);

        // The call is the failure the maker can see in the graph (the body's nodes aren't the graph's), and what's after
        // it waits on it. The body's own preview fails too, and is a problem of its own, in the function.
        var after = Named(w, "after").Id;
        Assert.Equal(Named(w, "call").Id, Problems.RootOf(w.State, after));
        var list = Problems.Of(w.State);
        var call = Assert.Single(list.Items, p => p.Node == Named(w, "call").Id);
        Assert.Equal([after], call.Waiting);
        Assert.All(list.Items, p => Assert.False(p.Orphan));
    }

    // The failure inside is the one problem; its owner and the node after the owner both wait on it.
    private static void AssertRootWithWaiting(FileWorkspace w, string root, params string[] waiting)
    {
        var list = Problems.Of(w.State);
        var problem = Assert.Single(list.Items, p => p.Kind == ProblemKind.Error);
        Assert.Equal(Named(w, root).Id, problem.Node);
        foreach (var name in waiting)
        {
            Assert.Contains(Named(w, name).Id, problem.Waiting);
            Assert.Equal(Named(w, root).Id, Problems.RootOf(w.State, Named(w, name).Id));
        }
    }

    [Fact]
    public async Task The_list_counts_what_check_counts()
    {
        var (w, tools) = await Chain();
        await tools.Add("Box", cancellationToken: Token);
        await tools.Add("op.shell", Args(("thickness", "40 mm")), cancellationToken: Token);
        await w.Settle(Token);
        var list = Problems.Of(w.State);
        var check = await tools.Check(Token);
        Assert.Equal(check.Split('\n').Count(l => l.StartsWith("ERROR at", StringComparison.Ordinal)), list.Errors);
        Assert.Equal(check.Split('\n').Count(l => l.StartsWith("WARNING at", StringComparison.Ordinal)), list.Warnings);
        Assert.Contains($"{list.Errors} errors", check);
        Assert.StartsWith("a failure: The shell couldn't be made", list.Result, StringComparison.Ordinal);
        Assert.Contains("The graph's result (7) is ERROR The shell couldn't be made", check, StringComparison.Ordinal);
    }
}
