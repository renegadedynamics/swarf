using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Collapsing and expanding nodes' blocks (C8, folding): a graph opens collapsed, and the selected node is always
/// in sight.</summary>
public sealed class FoldingTests
{
    private static readonly Registry Registry = Registry.Default;

    /// <summary>The spacer example, opened: two groups (inputs and derived) and four nodes after them. Each call makes
    /// new node ids.</summary>
    private static AppState Spacer() => Commands.Opened(Examples.Spacer(), "spacer.swarf");

    private static Node Inputs(AppState s) => s.Graph.Nodes[0];

    private static Node Length(AppState s) => Inputs(s).Block("nodes")!.Nodes[0];

    [Fact]
    public void A_graph_opens_with_every_node_collapsed()
    {
        var s = Spacer();
        Assert.Empty(s.Expanded);
        Assert.Equal(s.Graph.Nodes.Select(r => r.Id), Tree.Showing(s).Select(r => r.Id)); // only the top level
        Assert.Empty(Commands.New().Expanded);
    }

    [Fact]
    public void A_node_added_with_blocks_starts_expanded_to_be_filled()
    {
        var s = Commands.AddNode(Spacer(), Registry, Flow.Repeat);
        Assert.Contains(s.Selected!.Value, s.Expanded);

        var plain = Commands.AddNode(s, Registry, "part.box");
        Assert.DoesNotContain(plain.Selected!.Value, plain.Expanded);
    }

    [Fact]
    public void Selecting_a_node_inside_a_collapsed_block_expands_what_holds_it()
    {
        var s = Spacer();
        var length = Length(s).Id;
        Assert.Contains(Inputs(s).Id, Commands.Reveal(Commands.Select(s, length)).Expanded);
        Assert.Same(s, Commands.Reveal(s)); // nothing hidden is selected: nothing changes

        // The store does it after every command, however the node was selected.
        var store = new AppStore(a => a());
        store.Dispatch(_ => s);
        store.Dispatch(st => Commands.Select(st, length));
        Assert.Contains(Inputs(s).Id, store.State.Expanded);
    }

    [Fact]
    public void Collapsing_the_node_holding_the_selection_selects_it()
    {
        var spacer = Spacer();
        var s = Commands.Reveal(Commands.Select(spacer, Length(spacer).Id));
        var folded = Commands.Expand(s, Inputs(s).Id, false);
        Assert.DoesNotContain(Inputs(s).Id, folded.Expanded);
        Assert.Equal(Inputs(s).Id, folded.Selected);

        // A node elsewhere keeps its selection.
        var other = Commands.Expand(Commands.Select(s, s.Graph.Nodes[2].Id), Inputs(s).Id, false);
        Assert.Equal(s.Graph.Nodes[2].Id, other.Selected);
    }

    [Fact]
    public void Expand_and_collapse_every_node()
    {
        var s = Spacer();
        var all = Commands.ExpandAll(s);
        Assert.Equal(new HashSet<NodeId> { Inputs(s).Id, s.Graph.Nodes[1].Id }, all.Expanded);

        var selected = Commands.Select(all, Length(s).Id);
        var folded = Commands.CollapseAll(selected);
        Assert.Empty(folded.Expanded);
        Assert.Equal(Inputs(s).Id, folded.Selected); // the outermost node holding it
    }

    [Fact]
    public void Up_and_down_skip_a_collapsed_nodes_blocks()
    {
        var spacer = Spacer();
        var s = Commands.Select(spacer, Inputs(spacer).Id);
        Assert.Equal(s.Graph.Nodes[1].Id, Commands.SelectBy(s, 1).Selected);

        var open = Commands.Expand(s, Inputs(s).Id, true);
        Assert.Equal(Length(s).Id, Commands.SelectBy(open, 1).Selected);
    }

    [Fact]
    public void Left_collapses_the_node_then_goes_up_to_the_node_holding_it()
    {
        var spacer = Spacer();
        var s = Commands.Reveal(Commands.Select(spacer, Length(spacer).Id));
        var up = Commands.CollapseOrUp(s);
        Assert.Equal(Inputs(s).Id, up.Selected); // a plain node: up to its owner, still expanded
        Assert.Contains(Inputs(s).Id, up.Expanded);

        var folded = Commands.CollapseOrUp(up);
        Assert.Equal(Inputs(s).Id, folded.Selected);
        Assert.DoesNotContain(Inputs(s).Id, folded.Expanded);
        Assert.Same(folded, Commands.CollapseOrUp(folded)); // collapsed, at the top: nowhere to go
    }

    [Fact]
    public void A_node_moved_into_a_collapsed_block_stays_in_sight()
    {
        var store = new AppStore(a => a());
        store.Dispatch(_ => Spacer());
        var derived = store.State.Graph.Nodes[1].Id;
        store.Dispatch(st => Commands.Select(st, st.Graph.Nodes[2].Id)); // the plate, after derived
        store.Dispatch(st => Moves.In(st, st.Selected!.Value, MoveMode.Carry).State); // rewritten for F4: carried, as Relink is gone
        Assert.True(store.State.Graph.Find(store.State.Selected!.Value)!.Owners.Count > 0);
        Assert.Contains(derived, store.State.Expanded);
    }

    [Fact]
    public void Folding_is_how_the_maker_is_looking_not_an_edit()
    {
        var s = Spacer();
        var open = Commands.ExpandAll(s);
        Assert.Same(s.Graph, open.Graph);
        Assert.False(open.Dirty);
        Assert.False(open.CanUndo);
    }
}
