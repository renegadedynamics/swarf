using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Naming a sketch's points in the view, for a loft to join at (step 12c of docs/kerf-features.md): in sketch mode, and
/// by the edges picked that meet at a corner.</summary>
public sealed class SketchNameTests
{
    private static readonly Registry Registry = Registry.Default;

    private static async Task<PumpedStore> Open(bool sketching, params Node[] nodes)
    {
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(nodes), "sketch.swarf"));
        if (sketching)
        {
            store.Dispatch(s => SketchCommands.Enter(s, nodes[0].Id));
        }

        await store.Settle();
        return store;
    }

    private static string Text(AppState s, int node = 0) => SketchNodes.Text(s.Graph.Nodes[node]).Text;

    [Fact]
    public async Task A_selected_point_is_named_shown_selected_and_deleted_and_undone()
    {
        var store = await Open(true, SketchNodes.Create(Core.Sketching.Drawing.Rectangle));
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom"]));
        Assert.DoesNotContain(SketchCommands.Offers(store.State), o => o.Id == SketchCommands.NameOffer);
        store.Dispatch(s => SketchCommands.Apply(s, Registry, SketchCommands.NameOffer));
        Assert.True(store.State.Sketching!.Said!.Problem);

        var before = store.State.Graph;
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom.end"]));
        Assert.Contains((SketchCommands.NameOffer, "Name"), SketchCommands.Offers(store.State));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, SketchCommands.NameOffer));
        await store.Settle();
        Assert.Contains("a: name bottom.end", Text(store.State));
        var sketch = store.State.Graph.Nodes[0];
        Assert.Equal(["a"], Assert.IsType<SketchValue>(store.State.Results[sketch.Id]).Sketch.Tags);
        var view = SketchView.Of(store.State, sketch.Id)!;
        Assert.Contains(view.Notes, n => n.Text == "a");
        Assert.Contains(view.Constraints, c => c.Id == "a" && c.Line == "name bottom.end");
        Assert.StartsWith("Fully constrained", view.State, StringComparison.Ordinal);

        // Named already; the next point is b.
        Assert.Contains("named a already", SketchCommands.NameWhyNot(store.State));
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["top.end"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, SketchCommands.NameOffer));
        await store.Settle();
        Assert.Contains("b: name top.end", Text(store.State));

        // Selected by its node in the graph, it can be deleted, and nothing else goes.
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["b"]));
        Assert.Equal([("delete", "Delete")], SketchCommands.Offers(store.State));
        Assert.Equal(["top.end"], SketchCommands.Beside(SketchView.Of(store.State, sketch.Id)!, ["b"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "delete"));
        await store.Settle();
        Assert.DoesNotContain("b: name", Text(store.State));
        Assert.Contains("a: name bottom.end", Text(store.State));
        while (!ReferenceEquals(store.State.Graph, before) && store.State.CanUndo)
        {
            store.Dispatch(Commands.Undo);
        }

        Assert.DoesNotContain("name", Text(store.State));
    }

    [Fact]
    public async Task A_line_deleted_takes_its_points_name_and_undo_brings_it_back()
    {
        var store = await Open(true, SketchNodes.Create(Core.Sketching.Drawing.Rectangle + "\na: name bottom.end"));
        var sketch = store.State.Graph.Nodes[0];
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "delete"));
        await store.Settle();
        Assert.DoesNotContain("name", Text(store.State));
        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.Contains("a: name bottom.end", Text(store.State));
        Assert.Equal(["a"], Assert.IsType<SketchValue>(store.State.Results[sketch.Id]).Sketch.Tags);
    }

    private static async Task Click(PumpedStore store, double x, double y)
    {
        store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(x, y), tolerance: 1, snapping: true, adding: false));
        await store.Settle();
    }

    [Fact]
    public async Task A_named_corner_rounded_in_the_sketch_is_an_error_saying_so()
    {
        var store = await Open(true, SketchNodes.Create(Core.Sketching.Drawing.Rectangle + "\na: name bottom.end"));
        var sketch = store.State.Graph.Nodes[0].Id;
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(store, 40.2, 0.1);
        store.Dispatch(s => SketchCommands.SizeType(s, "5"));
        store.Dispatch(s => SketchCommands.SizeApply(s, new Kerf.Geometry.Point2D(38, 2), 1, snapping: true));
        await store.Settle();
        Assert.Contains("arc arc1", Text(store.State));
        var error = Assert.IsType<ErrorValue>(store.State.Results[sketch]);
        Assert.Equal(PointNames.OffSketch, error.Code);
        Assert.Contains("a", error.Message, StringComparison.Ordinal);
        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.Equal(["a"], Assert.IsType<SketchValue>(store.State.Results[sketch]).Sketch.Tags);
    }

    [Fact]
    public async Task Trim_says_the_name_it_takes_and_extend_carries_one_on()
    {
        var store = await Open(true, SketchNodes.Create("line h (0, 0) (40, 0)\nline v (30, -10) (30, 10)\nfix v\na: name h.end\nb: name h.start"));
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Trim));
        await Click(store, 35, 0);
        Assert.DoesNotContain("a: name", Text(store.State));
        Assert.Contains("b: name h.start", Text(store.State));
        Assert.Contains(store.State.Sketching!.Said!.Lost!.Held, h => h == "Name: a, on h.end");

        var other = await Open(true, SketchNodes.Create("line a (0, 0) (10, 0)\nline wall (30, -10) (30, 10)\nfix wall\ntip: name a.end"));
        other.Dispatch(s => SketchCommands.Tool(s, SketchTool.Extend));
        await Click(other, 9, 0);
        Assert.Contains("on a.end wall", Text(other.State));
        Assert.Contains("tip: name a.end", Text(other.State));
    }

    // A rectangle 40 by 20 from the origin, line by line, and held nowhere, so what else is at its corner isn't joined to it.
    private static string Loose(double width) => $"line bottom (0, 0) ({width}, 0)\nline right ({width}, 0) ({width}, 20)\nline top ({width}, 20) (0, 20)\nline left (0, 20) (0, 0)";

    [Theory]
    [InlineData("line mid (40, 0) (40, 60) construction", "mid.start")]
    [InlineData("circle guide (40, 0) 5 construction", "guide.center")]
    [InlineData("point hole (40, 0)", "hole")]
    public async Task A_corner_is_named_by_its_own_line_and_not_by_what_else_lies_there(string first, string other)
    {
        // By its two edges in the view.
        var sketch = SketchNodes.Create(first + "\n" + Loose(40));
        var store = await Open(false, sketch);
        Name(store, Corner(store, sketch, 40, 0)).Invoke(_ => { });
        await store.Settle();
        Assert.Matches("a: name (bottom.end|right.start)", Text(store.State));

        // And in sketch mode, with the other point the one selected.
        var drawing = await Open(true, SketchNodes.Create(first + "\n" + Loose(40)));
        drawing.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, [other]));
        drawing.Dispatch(s => SketchCommands.Apply(s, Registry, SketchCommands.NameOffer));
        await drawing.Settle();
        Assert.Matches("a: name (bottom.end|right.start)", Text(drawing.State));

        // Where nothing of the sketch ends, the point selected is the one.
        var alone = await Open(true, SketchNodes.Create("circle c (0, 0) 8\npoint p (0, 8) construction\non p c"));
        alone.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["p"]));
        alone.Dispatch(s => SketchCommands.Apply(s, Registry, SketchCommands.NameOffer));
        await alone.Settle();
        Assert.Contains("a: name p", Text(alone.State));
    }

    [Fact]
    public async Task A_corner_named_already_isnt_named_again_unasked_by_its_other_line_nor_after_a_name_a_point()
    {
        var store = await Open(true, SketchNodes.Create(Loose(40) + "\na: name bottom.end"));
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["right.start"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, SketchCommands.NameOffer));
        Assert.True(store.State.Sketching!.Said!.Problem);
        Assert.Contains("named a already", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("b: name", Text(store.State));

        // Duplicating the name is how to ask for a second there: one corner that opens to two.
        store.Dispatch(s => Commands.Duplicate(s, Registry, SketchNodes.NodesOf(s.Graph.Nodes[0]).First(n => n.Name == "a").Id));
        await store.Settle();
        Assert.Equal(2, Assert.IsType<SketchValue>(store.State.Results[store.State.Graph.Nodes[0].Id]).Sketch.Tags.Count);

        var drawn = SketchNodes.Create(Loose(40));
        var scaled = Node.Create("op.scale", 1, ("shape", new NodeReference(drawn.Id)), ("factor", new Literal(new NumberValue(2, Dimension.None))));
        var after = await Open(false, drawn, scaled);
        string? refused = null;
        after.Store.Refused += said => refused = said;
        Name(after, Corner(after, scaled, 80, 0)).Invoke(_ => { });
        await after.Settle();
        Name(after, Corner(after, after.State.Graph.Nodes[2], 80, 0)).Invoke(_ => { });
        Assert.Contains("named a already", refused);
        Assert.Equal(3, after.State.Graph.Nodes.Count);
    }

    [Fact]
    public async Task A_sketch_copied_or_pasted_keeps_its_points_names_so_the_copy_still_joins()
    {
        var store = await Open(false, SketchNodes.Create(Core.Sketching.Drawing.Rectangle + "\na: name bottom.end"));
        store.Dispatch(s => Commands.Duplicate(s, Registry, s.Graph.Nodes[0].Id));
        store.Dispatch(s => Commands.Paste(s, Registry, Clip.Of(s.Graph, s.Graph.Nodes[0].Id)!).State);
        await store.Settle();
        Assert.Equal(3, store.State.Graph.Nodes.Count);
        for (var n = 0; n < 3; n++)
        {
            Assert.Contains("a: name bottom.end", Text(store.State, n));
            Assert.Equal(["a"], Assert.IsType<SketchValue>(store.State.Results[store.State.Graph.Nodes[n].Id]).Sketch.Tags);
        }
    }

    // The edges of a node's sketch that end at a place, as picks.
    private static PicksPanel.Picks Corner(PumpedStore store, Node node, double x, double y)
    {
        var sketch = ((SketchValue)store.State.Results[node.Id]).Sketch;
        var edges = sketch.Edges();
        return new(node.Id, sketch, Selects.Edges, [.. Enumerable.Range(0, edges.Count).Where(i => new[] { 0.0, 1.0 }.Any(t => Math.Abs(edges[i].PositionAt(t).X - x) + Math.Abs(edges[i].PositionAt(t).Y - y) < 1e-6))]);
    }

    private static PickAction Name(PumpedStore store, PicksPanel.Picks picks) =>
        PickActions.For(store.Store, picks, () => PicksPanel.Simplest(store.Store, picks)).Single(a => a.Id == "name-corner");

    [Fact]
    public async Task Picked_edges_name_a_drawn_sketchs_own_point_and_a_node_names_any_others()
    {
        var drawn = SketchNodes.Create(Core.Sketching.Drawing.Rectangle);
        var scaled = Node.Create("op.scale", 1, ("shape", new NodeReference(drawn.Id)), ("factor", new Literal(new NumberValue(2, Dimension.None))));
        var store = await Open(false, drawn, scaled);
        string? refused = null;
        store.Store.Refused += said => refused = said;

        // One edge isn't a corner: offered, saying what to pick.
        var one = Corner(store, drawn, 40, 20);
        Assert.Contains("two edges", Name(store, one with { Numbers = [one.Numbers[0]] }).Unavailable);

        Name(store, one).Invoke(_ => { });
        await store.Settle();
        Assert.Matches("a: name (right.end|top.start)", Text(store.State));
        Assert.Equal(2, store.State.Graph.Nodes.Count);
        Name(store, Corner(store, drawn, 40, 20)).Invoke(_ => { });
        Assert.Contains("named a already", refused);

        Name(store, Corner(store, scaled, 80, 0)).Invoke(_ => { });
        await store.Settle();
        var node = store.State.Graph.Nodes[2];
        Assert.Equal("sketch.name-point", node.Operation);
        Assert.Equal(["a"], Assert.IsType<SketchValue>(store.State.Results[node.Id]).Sketch.Tags);
        // No rule says those two edges of four, so the pick is by number, and says so, as every pick by number does (C14).
        Assert.All(store.State.Results[node.Id].Warnings, w => Assert.Contains("Picked by number", w.Message));
    }
}
