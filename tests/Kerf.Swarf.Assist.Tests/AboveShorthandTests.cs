using Kerf.Modeling;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// <c>above</c> in the tools' argument text (docs/format-4.md, D1 and D19): a shorthand for the node before the one the
/// argument is for, read at the time of the call and stored as a reference to that node. It isn't a kind of input: the
/// file holds the node's id, a node added between later changes nothing, and what the tools print names the node.
/// </summary>
public sealed class AboveShorthandTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    private static (FileWorkspace Workspace, AssistantTools Tools) Empty()
    {
        var w = new FileWorkspace(Graph.Empty);
        return (w, new AssistantTools(w));
    }

    [Fact]
    public async Task Above_is_read_as_the_node_before_and_stored_by_its_id()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "40"), ("width", "20"), ("height", "10")), name: "plate", cancellationToken: Token);
        await tools.Add("Cylinder", Args(("diameter", "6"), ("height", "30")), cancellationToken: Token);
        var cut = await tools.Add("Cut", Args(("target", "@plate"), ("tool", "above")), cancellationToken: Token);
        var graph = w.State.Graph;
        Assert.Equal(new NodeReference(graph.Nodes[1].Id), graph.Nodes[2].Arguments["tool"]);
        Assert.Null(graph.Nodes[1].Name); // the node before, in an input that joins: no name is needed
        Assert.DoesNotContain("above", GraphFile.Write(graph), StringComparison.Ordinal);

        // What the tools print names the node: by its place, as it has no name.
        Assert.Contains("Cut: target plate, tool node 2", cut, StringComparison.Ordinal);
        Assert.DoesNotContain("the node above", await tools.Show(Token), StringComparison.Ordinal);
        var described = await tools.Describe("3", Token);
        Assert.Contains("tool = node 2", described, StringComparison.Ordinal);
        Assert.Contains("target = plate", described, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_node_added_between_later_changes_nothing_as_the_reference_is_to_the_node_not_the_place()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "40"), ("width", "20"), ("height", "10")), cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "above"), ("by", "(5, 0, 0)")), name: "moved", cancellationToken: Token);
        var box = w.State.Graph.Nodes[0].Id;
        var volume = Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[1].Id)).Part.Volume;

        var added = await tools.Add("Sphere", Args(("diameter", "4")), after: "1", cancellationToken: Token);
        var moved = w.State.Graph.Nodes[2];
        Assert.Equal("moved", moved.Name);
        Assert.Equal(new NodeReference(box), moved.Arguments["shape"]); // still the box: once it would have been the sphere
        Assert.Equal(volume, Assert.IsType<PartValue>(w.ResultOf(moved.Id)).Part.Volume, 9);
        Assert.Equal("box1", w.State.Graph.Nodes[0].Name); // named in the same step, as the move's row must now name it
        Assert.Contains("No errors or warnings", added, StringComparison.Ordinal);
        Assert.Contains("Move: box1,", await tools.Show(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Above_in_a_number_names_the_node_before_as_any_reference_does()
    {
        var (w, tools) = Empty();
        await tools.Add("value.number", Args(("value", "25 mm")), cancellationToken: Token);
        var box = await tools.Add("Box", Args(("length", "above"), ("width", "20"), ("height", "10")), cancellationToken: Token);
        Assert.Equal("number1", w.State.Graph.Nodes[0].Name); // a size is always written in the row, so it needs a name
        Assert.Contains("Note: node 1 was named number1, so 2 can refer to it.", box, StringComparison.Ordinal);
        Assert.Contains("Box: number1 × 20 mm × 10 mm", box, StringComparison.Ordinal);
        Assert.Equal(25 * 20 * 10, Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[1].Id)).Part.Volume, 6);
    }

    [Fact]
    public async Task Above_with_no_node_before_is_refused_saying_so_and_changes_nothing()
    {
        var (w, tools) = Empty();
        var first = await Assert.ThrowsAsync<AssistException>(() => tools.Add("op.move", Args(("shape", "above")), cancellationToken: Token));
        Assert.Contains("there is none", first.Message, StringComparison.Ordinal);
        Assert.Contains("@plate", first.Message, StringComparison.Ordinal);
        Assert.Empty(w.State.Graph.Nodes);

        var selector = await Assert.ThrowsAsync<AssistException>(() =>
            tools.Add("op.fillet", Args(("edges", "edges(.GroupBy(Axis.Z).Last())"), ("radius", "1")), cancellationToken: Token));
        Assert.Contains("names no solid", selector.Message, StringComparison.Ordinal);
        Assert.Empty(w.State.Graph.Nodes);
    }

    [Fact]
    public async Task A_selector_that_names_no_solid_selects_from_the_node_before_by_its_id()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "40"), ("width", "20"), ("height", "10")), cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(.ParallelTo(Axis.Z))"), ("radius", "2")), cancellationToken: Token);
        var (box, fillet) = (w.State.Graph.Nodes[0], w.State.Graph.Nodes[1]);
        var edges = Assert.IsType<Selector>(fillet.Arguments["edges"]);
        Assert.Equal(new NodeReference(box.Id), edges.Of); // the fillet's one reference to its solid (D4)
        Assert.False(fillet.Arguments.ContainsKey("shape"));
        Assert.IsType<PartValue>(w.ResultOf(fillet.Id));

        // What the tools print says which shape, though none was named: the node before, by "above" as it has no name.
        Assert.Contains("Fillet: edges(above: .ParallelTo(Axis.Z)), 2 mm", await tools.Show(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Above_in_a_selector_is_the_node_before_stored_by_its_id()
    {
        // The shorthand, where a Fillet's solid now is: in its selector (D4). A node put between later changes nothing.
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "40"), ("width", "20"), ("height", "10")), cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges(above: .ParallelTo(Axis.Z))"), ("radius", "2")), name: "rounded", cancellationToken: Token);
        var box = w.State.Graph.Nodes[0].Id;
        Assert.Equal(new NodeReference(box), Assert.IsType<Selector>(w.State.Graph.Nodes[1].Arguments["edges"]).Of);
        Assert.DoesNotContain("above", GraphFile.Write(w.State.Graph), StringComparison.Ordinal);

        await tools.Add("Sphere", Args(("diameter", "4")), after: "1", cancellationToken: Token);
        var rounded = w.State.Graph.Nodes[2];
        Assert.Equal(new NodeReference(box), Assert.IsType<Selector>(rounded.Arguments["edges"]).Of); // still the box
        Assert.Equal("box1", w.State.Graph.Nodes[0].Name); // named in the same step, as the fillet's row must now name it
        Assert.Contains("Fillet: edges(@box1: .ParallelTo(Axis.Z)), 2 mm", await tools.Show(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task In_a_loops_body_above_for_the_first_node_is_the_loop_meaning_its_running_result()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "40"), ("width", "20"), ("height", "10")), name: "plate", cancellationToken: Token);
        var loop = await tools.Add("Repeat", Args(("count", "3")), name: "stepped", cancellationToken: Token);
        Assert.Contains("Repeat: 3, from plate", loop, StringComparison.Ordinal); // a new loop is given the node before it, and says so
        await tools.Add("op.move", Args(("shape", "above"), ("by", "(5, 0, 0)")), into: "2.body", cancellationToken: Token);

        var graph = w.State.Graph;
        var stepped = graph.Nodes[1];
        Assert.Equal(new NodeReference(graph.Nodes[0].Id), stepped.Arguments["from"]);
        Assert.Equal(new NodeReference(stepped.Id), stepped.Blocks[0].Nodes[0].Arguments["shape"]);
        var part = Assert.IsType<PartValue>(w.ResultOf(stepped.Id)).Part;
        Assert.Equal(-20 + 15, part.Bounds().Value.Minimum.X, 6); // three passes, each from the last
        Assert.Contains("Move: stepped,", await tools.Show(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deleting_a_node_says_loudly_which_nodes_now_lack_an_input_and_hands_none_of_them_another()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "40"), ("width", "20"), ("height", "10")), name: "plate", cancellationToken: Token);
        await tools.Add("Cylinder", Args(("diameter", "6"), ("height", "30")), name: "bore", cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "above"), ("by", "(5, 0, 0)")), name: "placed", cancellationToken: Token);
        var deleted = await tools.Delete("bore", Token);
        Assert.Contains("Deleted 2 bore", deleted, StringComparison.Ordinal);
        Assert.Contains("1 error", deleted, StringComparison.Ordinal);
        Assert.False(w.State.Graph.Nodes[1].Arguments.ContainsKey("shape")); // not the plate now before it
        var check = await tools.Check(Token);
        Assert.Contains("ERROR at 2 (placed): Move needs Shape. (swarf.missing-argument)", check, StringComparison.Ordinal);
    }
}
