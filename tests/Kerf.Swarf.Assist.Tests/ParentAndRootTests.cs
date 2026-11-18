using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// <c>parent</c> and <c>root</c> in written references (release-0.2.0.md, owner, 17 November 2026): inside a group, a
/// name the group's own node hides is reached from one group out, or from the top.
/// </summary>
public sealed class ParentAndRootTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    private static Task<string> Box(AssistantTools tools, double size, string? into = null) =>
        tools.Add("Box", Args(("length", $"{size} mm"), ("width", $"{size} mm"), ("height", "10 mm")), into: into, name: "body", cancellationToken: Token);

    [Fact]
    public async Task Inside_a_group_parent_reaches_the_body_its_own_body_hides_and_the_graph_writes_it_so()
    {
        // A 40 mm body at the top; a group with a 20 mm body of its own, then a union of the two.
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await Box(tools, 40);
        await tools.Add("value.object", name: "lid", cancellationToken: Token);
        await Box(tools, 20, into: "2.nodes");
        var added = await tools.Add("op.union", Args(("shape", "@body"), ("tool", "@parent.body")), into: "2.nodes", name: "both", cancellationToken: Token);
        Assert.Contains("No errors or warnings", added);

        var both = w.State.Graph.Nodes[1].Blocks[0].Nodes[1];
        Assert.Equal(40 * 40 * 10, Assert.IsType<PartValue>(w.ResultOf(both.Id)).Part.Volume, 6); // the big one, not the lid's twice
        var described = await tools.Describe("2.nodes.2", Token);
        Assert.Contains("shape = body", described);
        Assert.Contains("tool = parent.body", described);
        Assert.Contains("@parent.body", described); // what it can refer to, written the same way

        // Read back as written, it's the same node: root reaches it too.
        await tools.Set("2.nodes.2", Args(("tool", "@root.body")), Token);
        Assert.Equal(new NodeReference(w.State.Graph.Nodes[0].Id), w.State.Graph.Nodes[1].Blocks[0].Nodes[1].Arguments["tool"]);
    }

    [Fact]
    public async Task Root_reaches_the_top_from_two_groups_in_and_parent_one_group_out()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await Box(tools, 40); // 1: the top's body
        await tools.Add("value.object", name: "base", cancellationToken: Token);
        await Box(tools, 30, into: "2.nodes"); // base's body
        await tools.Add("value.object", into: "2.nodes", name: "lid", cancellationToken: Token);
        await Box(tools, 20, into: "2.nodes.2.nodes"); // lid's body
        await tools.Add("op.union", Args(("shape", "@parent.body"), ("tool", "@root.body")), into: "2.nodes.2.nodes", name: "both", cancellationToken: Token);

        var graph = w.State.Graph;
        var both = graph.Nodes[1].Blocks[0].Nodes[1].Blocks[0].Nodes[1];
        Assert.Equal(new NodeReference(graph.Nodes[1].Blocks[0].Nodes[0].Id), both.Arguments["shape"]); // base's
        Assert.Equal(new NodeReference(graph.Nodes[0].Id), both.Arguments["tool"]); // the top's
        Assert.Equal("parent.body", Scopes.Write(graph, both.Id, graph.Nodes[1].Blocks[0].Nodes[0].Id));
        Assert.Equal("root.body", Scopes.Write(graph, both.Id, graph.Nodes[0].Id));
        Assert.Equal("body", Scopes.Write(graph, both.Id, graph.Nodes[1].Blocks[0].Nodes[1].Blocks[0].Nodes[0].Id));
    }

    [Fact]
    public async Task Parent_outside_any_group_and_parent_or_root_as_a_name_are_refused_saying_why()
    {
        var w = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(w);
        await Box(tools, 40);
        var outside = await Assert.ThrowsAsync<AssistException>(() =>
            tools.Add("op.move", Args(("shape", "@parent.body"), ("offset", "(0, 0, 10)")), cancellationToken: Token));
        Assert.Contains("isn't in one", outside.Message);

        var named = await Assert.ThrowsAnyAsync<Exception>(() => tools.Add("value.object", name: "root", cancellationToken: Token));
        Assert.Contains("can't be a name", named.Message);
    }
}
