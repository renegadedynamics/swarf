using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Folding remembered between runs (C8): one list of expanded nodes' ids for every graph.</summary>
public sealed class RememberedFoldingTests
{
    private static Node Group(string name, params Node[] nodes) => Node.Create("value.object", 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    private static Node Box() => Node.Create("part.box", 1);

    [Fact]
    public void Each_graph_gets_back_only_its_own_expanded_nodes_and_others_are_kept()
    {
        var inner = Group("inner", Box());
        var outer = Group("outer", inner);
        var mine = Graph.Of(outer, Group("other", Box()));
        var theirs = Graph.Of(Group("theirs", Box()));

        var stored = Folding.Remember(null, theirs, new HashSet<NodeId> { theirs.Nodes[0].Id });
        stored = Folding.Remember(stored, mine, new HashSet<NodeId> { outer.Id, inner.Id });

        Assert.Equal(new HashSet<NodeId> { outer.Id, inner.Id }, Folding.Remembered(stored, mine));
        Assert.Equal(new HashSet<NodeId> { theirs.Nodes[0].Id }, Folding.Remembered(stored, theirs));

        // Collapsing one drops it; a graph's own come first, so the oldest go when the list is full.
        stored = Folding.Remember(stored, mine, new HashSet<NodeId> { outer.Id });
        Assert.Equal(new HashSet<NodeId> { outer.Id }, Folding.Remembered(stored, mine));
        Assert.StartsWith(outer.Id.Value, stored, StringComparison.Ordinal);
    }

    [Fact]
    public void The_list_is_kept_short_and_ids_of_nodes_without_blocks_arent_restored()
    {
        var many = Enumerable.Range(0, Folding.Kept + 50).Select(_ => Group("g", Box())).ToArray();
        var graph = Graph.Of(many);
        var stored = Folding.Remember(null, graph, many.Select(n => n.Id).ToHashSet());
        Assert.Equal(Folding.Kept, stored.Split(' ').Length);

        var box = Box();
        Assert.Empty(Folding.Remembered(box.Id.Value, Graph.Of(box))); // a box has no blocks to expand
        Assert.Empty(Folding.Remembered("", graph));
    }
}
