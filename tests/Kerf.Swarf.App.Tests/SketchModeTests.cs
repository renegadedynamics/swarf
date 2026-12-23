using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Sketch mode's commands (C20, docs/constrained-sketches.md part 3): every tool, snapping and the
/// constraints a maker expects, selecting, constraining and dimensioning, deleting; each edit one undo step, and the
/// drawing's text the source.</summary>
public sealed class SketchModeTests
{
    private static readonly Registry Registry = Registry.Default;

    // A sketch with the given drawing (or the new node's rectangle), evaluated, in sketch mode.
    private static async Task<PumpedStore> Sketching(string? drawing = null)
    {
        var store = new PumpedStore();
        var node = Core.Sketching.SketchNodes.Create(drawing ?? Core.Sketching.Drawing.Rectangle);
        store.Dispatch(_ => Commands.Opened(Graph.Of(node), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        await store.Settle();
        return store;
    }

    private static string Text(AppState s) => Core.Sketching.SketchNodes.Text(s.Graph.Nodes[0]).Text;

    private static NodeId Node0(AppState s) => s.Graph.Nodes[0].Id;

    private static async Task Click(PumpedStore store, double x, double y, bool snapping = true, bool adding = false)
    {
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, y), tolerance: 1, snapping, adding));
        await store.Settle();
    }

    [Fact]
    public async Task Entering_selects_the_sketch_and_selecting_another_node_leaves_it()
    {
        var store = await Sketching();
        Assert.Equal(Node0(store.State), store.State.Sketching?.Node);
        Assert.Equal(Node0(store.State), store.State.Selected);
        store.Dispatch(s => Commands.Select(s, null));
        Assert.Null(store.State.Sketching);
        Assert.Same(store.State, SketchCommands.Enter(store.State, NodeId.New())); // not a sketch node: nothing
    }

    [Fact]
    public async Task A_line_chain_joins_its_lines_and_squares_the_nearly_square_ones()
    {
        var store = await Sketching("point o (0, 0)\nfix o");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
        await Click(store, 0.2, 0.1); // snaps to the origin
        await Click(store, 30, 0.8); // nearly horizontal
        await Click(store, 30.5, 20); // nearly vertical
        await Click(store, 30.5, 20); // the same point again: the chain ends
        var text = Text(store.State);
        Assert.Contains("line line1 (0, 0) (30, 0.8)", text);
        Assert.Contains("coincident o line1.start", text);
        Assert.Contains("horizontal line1", text);
        Assert.Contains("coincident line1.end line2.start", text);
        Assert.Contains("vertical line2", text);
        Assert.Empty(store.State.Sketching!.Clicks);
    }

    [Fact]
    public async Task Holding_the_key_that_refuses_snapping_draws_exactly_where_clicked()
    {
        var store = await Sketching("point o (0, 0)\nfix o");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
        await Click(store, 0.2, 0.1, snapping: false);
        await Click(store, 30, 0.8, snapping: false);
        var text = Text(store.State);
        Assert.Contains("line line1 (0.2, 0.1) (30, 0.8)", text);
        Assert.DoesNotContain("coincident o ", text);
        Assert.DoesNotContain("horizontal line1", text);
    }

    [Fact]
    public async Task A_rectangle_a_circle_and_a_line_drawn_from_an_existing_corner()
    {
        var store = await Sketching(); // the 40 × 20 rectangle
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Circle));
        await Click(store, 20, 10);
        await Click(store, 25, 10);
        Assert.Contains("circle circle1 (20, 10) 5", Text(store.State));
        // The rectangle with a hole: the outer region and the disc are both faces.
        var area = ((SketchValue)store.State.ResultOf(Node0(store.State))!).Sketch.Area;
        Assert.Equal(800, area, 6);

        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
        await Click(store, 40.3, 0.2); // snaps to bottom.end
        await Click(store, 60, 0);
        Assert.Contains("coincident bottom.end line1.start", Text(store.State));
    }

    [Fact]
    public async Task The_starters_shapes_are_tools_too_drawn_where_clicked_and_held_in_shape()
    {
        var store = await Sketching(""); // an empty sketch

        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Slot));
        await Click(store, 0, 0);
        await Click(store, 30, 0);
        await Click(store, 30, 5); // ends of radius 5
        var slot = (SketchValue)store.State.ResultOf(Node0(store.State))!;
        Assert.Equal(30 * 10 + Math.PI * 25, slot.Sketch.Area, 6);

        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Polygon));
        await Click(store, 0, 50);
        await Click(store, 10, 50); // six sides, corners 10 from the centre
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.RoundedRectangle));
        await Click(store, 50, 0);
        await Click(store, 70, 10);
        var text = Text(store.State);
        Assert.Equal(2 + 6 + 4, text.Split('\n').Count(l => l.StartsWith("line ", StringComparison.Ordinal))); // slot, hexagon, rounded rectangle
        Assert.Contains("equal arc", text); // the rounded rectangle's corners equal

        var all = (SketchValue)store.State.ResultOf(Node0(store.State))!;
        Assert.Equal(3, all.Sketch.Faces().Count);
    }

    [Fact]
    public async Task Selecting_one_of_the_sketchs_nodes_in_the_graph_selects_it_in_the_view_and_stays_in_sketch_mode()
    {
        var store = await Sketching();
        var sketch = store.State.Graph.Nodes[0];
        var left = Core.Sketching.SketchNodes.NodesOf(sketch).Single(n => n.Name == "left");
        store.Dispatch(s => Commands.Select(s, left.Id));
        Assert.Equal(["left"], store.State.Sketching!.Selected);

        store.Dispatch(s => Commands.Select(s, sketch.Id)); // the sketch itself: nothing selected in the view
        Assert.Empty(store.State.Sketching!.Selected);
    }

    [Fact]
    public async Task Selecting_offers_what_fits_and_a_dimension_becomes_a_node_at_what_it_measures()
    {
        // The rectangle with its width free, so a length on the bottom holds it (one already held is added driven:
        // SketchConstraintTests).
        var store = await Sketching(Drawings.Without(Core.Sketching.Drawing.Rectangle, "length bottom"));
        await Click(store, 20, 0.3); // the bottom line
        Assert.Equal(["bottom"], store.State.Sketching!.Selected);

        // Selected in the view, so in the graph too, the sketch opened to show it (docs/sketch-nodes.md).
        var bottom = Core.Sketching.SketchNodes.NodesOf(store.State.Graph.Nodes[0]).Single(n => n.Name == "bottom");
        Assert.Equal(bottom.Id, store.State.Selected);
        Assert.Contains(store.State.Graph.Nodes[0].Id, store.State.Expanded);
        var offers = SketchCommands.Offers(store.State).Select(o => o.Id).ToList();
        Assert.Contains("length", offers);
        Assert.Contains("horizontal", offers);

        var undos = store.State.History.Undo.Count;
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "length"));
        await store.Settle();
        var sketch = store.State.Graph.Nodes[0];
        var added = Core.Sketching.SketchNodes.NodesOf(sketch)[^1]; // a dimension typed at what it measures, to name if wanted
        Assert.Equal("dimension.length", added.Operation);
        Assert.Equal(new NumberValue(40, Dimension.Length), ((Literal)added.Arguments["value"]).Value);
        Assert.EndsWith("length bottom = 40 mm", Text(store.State));
        Assert.Equal(undos + 1, store.State.History.Undo.Count);
        Assert.Empty(store.State.ResultOf(sketch.Id)!.Warnings); // finished again
    }

    [Fact]
    public async Task Two_lines_selected_offer_parallel_and_the_rest_and_shift_adds_to_the_selection()
    {
        var store = await Sketching();
        await Click(store, 20, 0.3);
        await Click(store, 20, 19.8, adding: true);
        Assert.Equal(["bottom", "top"], store.State.Sketching!.Selected);
        Assert.Contains("parallel", SketchCommands.Offers(store.State).Select(o => o.Id));
        await Click(store, 20, 19.8, adding: true); // again: out of the selection
        Assert.Equal(["bottom"], store.State.Sketching!.Selected);
    }

    [Fact]
    public async Task Deleting_an_entity_takes_what_refers_to_it_and_construction_can_be_toggled()
    {
        var store = await Sketching();
        await Click(store, 0.2, 10); // the left line
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "construction"));
        Assert.Contains("line left (0, 20) (0, 0) construction", Text(store.State));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "delete"));
        var text = Text(store.State);
        Assert.DoesNotContain("left", text);
        Assert.Contains("line bottom", text);
        Assert.Empty(store.State.Sketching!.Selected);
    }

    [Fact]
    public async Task Deleting_one_constraint_selected_by_its_id_takes_only_it()
    {
        var store = await Sketching();
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["horizontal1"]));
        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        var text = Text(store.State);
        Assert.DoesNotContain("horizontal bottom", text);
        Assert.Contains("horizontal top", text);
    }

    [Fact]
    public void The_sketch_to_draw_is_the_selected_one_a_dimension_nodes_or_the_nearest_above()
    {
        var graph = Examples.ConstrainedLink();
        var s = Commands.Opened(graph, "link.swarf");
        var sketch = graph.Nodes[1].Id;
        Assert.Equal(sketch, SketchCommands.SketchFor(Commands.Select(s, sketch)));
        Assert.Equal(sketch, SketchCommands.SketchFor(Commands.Select(s, graph.Nodes[1].Blocks[0].Nodes[1].Id))); // its radius
        Assert.Equal(sketch, SketchCommands.SketchFor(Commands.Select(s, graph.Nodes[2].Id))); // the extrusion below it
        Assert.Null(SketchCommands.SketchFor(Commands.Select(s, graph.Nodes[0].Id))); // nothing above the first node
    }

    [Fact]
    public async Task Escape_steps_back_clicks_then_tool_then_selection_then_sketch_mode()
    {
        var store = await Sketching();
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
        await Click(store, 50, 50);
        store.Dispatch(SketchCommands.Escape);
        Assert.Empty(store.State.Sketching!.Clicks);
        store.Dispatch(SketchCommands.Escape);
        Assert.Equal(SketchTool.Select, store.State.Sketching!.Tool);
        store.Dispatch(SketchCommands.Escape);
        Assert.Null(store.State.Sketching);
    }

    [Fact]
    public async Task The_preview_shows_the_line_to_come_its_snap_and_whether_it_will_be_square()
    {
        var store = await Sketching();
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
        await Click(store, 40, 20); // the top right corner
        var (strokes, notes) = SketchCommands.Preview(store.State, new Point2D(60.2, 20.5), 1, snapping: true);
        Assert.Single(strokes);
        Assert.Contains(notes, n => n.Text == "H Horizontal");
        (_, notes) = SketchCommands.Preview(store.State, new Point2D(0.3, 0.2), 1, snapping: true);
        Assert.Contains(notes, n => n.Text == "● End"); // over the origin corner: it would join it
    }
}
