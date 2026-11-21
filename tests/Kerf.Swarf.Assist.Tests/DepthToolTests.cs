using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>An assistant's tool meets the same limit on blocks inside each other as the app's edits (C13): refused,
/// plainly, with nothing changed.</summary>
public sealed class DepthToolTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_group_added_inside_blocks_as_deep_as_Swarf_works_out_is_refused_plainly()
    {
        // Groups as deep as the evaluator works out, the innermost named.
        var deepest = Node.Create(Flow.Group, 1).WithName("deepest").WithBlocks(Block.Of("nodes"));
        var inner = deepest;
        for (var i = 1; i < Evaluator.MaxBlocks; i++)
        {
            inner = Node.Create(Flow.Group, 1).WithBlocks(Block.Of("nodes", inner));
        }

        var workspace = new FileWorkspace(Graph.Of(inner));
        var tools = new AssistantTools(workspace);
        var before = workspace.State.Graph;
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Add("value.group", into: $"{Addresses.Of(workspace.State.Graph, deepest.Id)}.nodes", cancellationToken: Token));
        Assert.True(refused.Message.StartsWith("Nothing was changed: node 1, at node 1 inside it: this would put blocks", StringComparison.Ordinal), refused.Message);
        Assert.DoesNotContain("couldn't save", refused.Message, StringComparison.Ordinal);
        Assert.Same(before, workspace.State.Graph);
    }
}
