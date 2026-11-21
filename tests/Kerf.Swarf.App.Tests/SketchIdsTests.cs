using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Every id in a sketch means one thing (C20, 21 November 2026): a constraint, a dimension, a removal, the assistants'
/// tools and a model edge find geometry by its id, so on every way geometry is added the id given is free among
/// everything the sketch has (its geometry, its constraints and its Numbers, ignoring case as the graph's names are), and a
/// file that already holds two of one name is loud, never solved as one of them.
/// </summary>
public sealed class SketchIdsTests
{
    private static Registry Registry => Registry.Default;

    private static async Task<(PumpedStore Store, NodeId Sketch)> Opened(Node sketch)
    {
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "sketch.swarf"));
        await store.Settle();
        return (store, sketch.Id);
    }

    private static string Text(AppState s, NodeId sketch) => SketchNodes.Text(s.Graph[sketch]).Text;

    private static async Task DrawCircle(PumpedStore store, NodeId sketch, double x)
    {
        store.Dispatch(s => SketchCommands.Enter(s, sketch));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Circle));
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, 0), tolerance: 1, snapping: false, adding: false));
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x + 3, 0), tolerance: 1, snapping: false, adding: false));
        await store.Settle();
    }

    [Fact]
    public async Task A_circle_from_the_palette_beside_a_drawn_circle1_never_takes_its_id_and_removing_circle1_removes_the_drawn_one()
    {
        var (store, sketch) = await Opened(SketchNodes.Create("circle circle1 (0, 0) 5\n"));
        store.Dispatch(s => Commands.AddInto(s, Registry, "geometry.circle", sketch, SketchNodes.Nodes));
        var palette = store.State.Selected!.Value;
        store.Dispatch(s => Commands.SetArgument(s, palette, "center", new Literal(new VectorValue(20, 0, 0))));
        await store.Settle();

        // The palette's circle has no name, so its drawing calls it by its node (circle_…): never circle1.
        var ids = SketchText.Ids(store.State.Graph, store.State.Graph[sketch]);
        Assert.Equal(2, ids.Count);
        Assert.NotEqual(ids["circle1"], palette);

        store.Dispatch(s => SketchCommands.Remove(s, sketch, "circle1"));
        var left = SketchNodes.NodesOf(store.State.Graph[sketch]).Single(SketchNodes.IsGeometry);
        Assert.Equal(palette, left.Id);
    }

    [Fact]
    public async Task A_drawn_circle_never_takes_the_name_of_a_number_in_the_sketch()
    {
        // A Number of the sketch called circle1 shares the sketch's names (C7): before, the text knew nothing of it, and the
        // circle drawn next was called circle1 too.
        var (store, sketch) = await Opened(SketchNodes.Create(""));
        store.Dispatch(s => Commands.AddInto(s, Registry, "value.number", sketch, SketchNodes.Nodes));
        var number = store.State.Selected!.Value;
        store.Dispatch(s => Commands.Rename(s, number, "circle1"));
        Assert.Equal("circle1", store.State.Graph[number].Name);

        await DrawCircle(store, sketch, 0);

        Assert.Contains("circle circle2 (0, 0) 3", Text(store.State, sketch));
        Assert.Null(store.State.ResultOf(sketch) as ErrorValue);
    }

    [Fact]
    public async Task A_drawn_circle_is_never_named_as_another_is_but_for_its_case()
    {
        var (store, sketch) = await Opened(SketchNodes.Create("circle Circle1 (0, 0) 5\n"));
        await DrawCircle(store, sketch, 20);
        Assert.Contains("circle circle2 (20, 0) 3", Text(store.State, sketch));
    }

    [Fact]
    public void Lines_added_to_a_sketch_are_refused_a_name_it_has_already_whatever_its_case_or_kind()
    {
        var sketch = SketchNodes.Create("circle Circle1 (0, 0) 5\n");
        Assert.Contains("already a point, line, circle or arc called Circle1", SketchNodes.Add(sketch, ["circle circle1 (9, 0) 2"]).Problem, StringComparison.Ordinal);

        // A Number of the sketch is called width: a line can't be too, since `length bottom = width` would mean either.
        var number = Node.Create("value.number", 1, ("value", new Literal(new NumberValue(40, Dimension.Length)))).WithName("width");
        var withNumber = sketch.WithBlocks(Block.Of(SketchNodes.Nodes, [number, .. SketchNodes.NodesOf(sketch)]));
        Assert.Contains("already something in the sketch called width", SketchNodes.Add(withNumber, ["line width (0, 0) (1, 0)"]).Problem, StringComparison.Ordinal);
        Assert.Contains("already something in the sketch called width", SketchNodes.WithText(withNumber, "line width (0, 0) (1, 0)").Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_node_cant_be_renamed_to_the_name_an_unnamed_one_goes_by_in_the_drawing()
    {
        var (store, sketch) = await Opened(SketchNodes.Create("circle circle1 (0, 0) 5\n"));
        store.Dispatch(s => Commands.AddInto(s, Registry, "geometry.circle", sketch, SketchNodes.Nodes));
        var palette = store.State.Selected!.Value;
        var drawn = SketchNodes.NodesOf(store.State.Graph[sketch]).Single(n => n.Name == "circle1").Id;
        var called = SketchNodes.Names(store.State.Graph[sketch])[palette];

        Assert.Contains("goes by in its drawing", Commands.CheckName(store.State.Graph, drawn, called), StringComparison.Ordinal);
        store.Dispatch(s => Commands.Rename(s, drawn, called.ToUpperInvariant()));
        Assert.Equal("circle1", store.State.Graph[drawn].Name);
    }

    [Fact]
    public async Task A_file_with_two_circles_of_one_name_is_the_sketchs_error_and_neither_is_removed_by_that_name()
    {
        // Swarf never gives two things one name, but a file can hold them (written by hand, or by another program).
        var made = SketchNodes.Create("circle a (0, 0) 5\ncircle b (20, 0) 5\n");
        var nodes = SketchNodes.NodesOf(made);
        var second = nodes[1].WithName("A");
        var sketch = made.WithBlocks(Block.Of(SketchNodes.Nodes, [nodes[0], second]));
        var (store, id) = await Opened(sketch);

        var error = Assert.IsType<ErrorValue>(store.State.ResultOf(id));
        Assert.Equal("swarf.drawing", error.Code);
        Assert.Contains("Two things in the sketch are called a and A", error.Message, StringComparison.Ordinal);
        Assert.Contains("rename one of them in the graph", error.Message, StringComparison.Ordinal);
        Assert.Equal(second.Id, Assert.IsType<ErrorValue>(store.State.ResultOf(second.Id)).Cause);

        string? refused = null;
        store.Store.Refused += said => refused = said;
        store.Dispatch(s => SketchCommands.Remove(s, id, "a"));
        Assert.Equal(2, SketchNodes.NodesOf(store.State.Graph[id]).Count);
        Assert.Contains("Nothing was removed: two things in the sketch are called a and A", refused, StringComparison.Ordinal);
    }
}
