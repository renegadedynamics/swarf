using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Dragging in sketch mode (C20, docs/constrained-sketches.md part 4): what a press grabs, the sketch following
/// the pointer as its constraints allow, and letting go writing it back, one undo step.</summary>
public sealed class SketchDragTests
{
    // The new node's 40 × 20 rectangle, its corner fixed at the origin, with some of its lines taken out.
    private static async Task<PumpedStore> Rectangle(params string[] without)
    {
        var drawing = string.Join('\n', Core.Sketching.Drawing.Rectangle.Split('\n').Where(l => !without.Contains(l.Trim())));
        var store = new PumpedStore();
        var node = Node.Create(Flow.ConstrainedSketch, 1, ("drawing", new Literal(new TextValue(drawing)))).WithBlocks(Block.Of("dimensions"));
        store.Dispatch(_ => Commands.Opened(Graph.Of(node), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        await store.Settle();
        return store;
    }

    private static string Text(AppState s) => ((TextValue)((Literal)s.Graph.Nodes[0].Arguments["drawing"]).Value).Text;

    private static double Area(AppState s) => ((SketchValue)s.ResultOf(s.Graph.Nodes[0].Id)!).Sketch.Area;

    [Fact]
    public async Task A_free_corner_dragged_makes_the_rectangle_wider_and_letting_go_is_one_undo_step()
    {
        var store = await Rectangle("length bottom = 40 mm"); // its width free
        var grab = Assert.IsType<SketchGrab>(SketchCommands.Grab(store.State, new Point2D(40.2, 0.1), tolerance: 1));
        Assert.Equal(["bottom.end"], grab.Points);
        // Dragged in a few steps, each from the last, as the view does.
        foreach (var x in new[] { 45.0, 52.0, 60.0 })
        {
            grab = SketchCommands.DragTo(grab, new Point2D(x + 0.2, 0.1));
        }

        Assert.Equal(60, grab.Solution.Position("bottom.end").X, 6);
        Assert.Equal(0, grab.Solution.Position("bottom.end").Y, 6); // the bottom stays horizontal

        var undos = store.State.History.Undo.Count;
        store.Dispatch(s => SketchCommands.Drop(s, grab));
        await store.Settle();
        Assert.Contains("line bottom (0, 0) (60, 0)", Text(store.State));
        Assert.DoesNotContain("-0,", Text(store.State)); // a tiny negative rounds to 0, not "-0"
        Assert.Equal(60 * 20, Area(store.State), 6);
        Assert.Equal(undos + 1, store.State.History.Undo.Count);
    }

    [Fact]
    public async Task A_line_grabbed_in_the_middle_moves_both_its_ends()
    {
        var store = await Rectangle("length left = 20 mm"); // its height free
        var grab = Assert.IsType<SketchGrab>(SketchCommands.Grab(store.State, new Point2D(20, 20.2), tolerance: 1));
        Assert.Equal(["top.start", "top.end"], grab.Points);
        grab = SketchCommands.DragTo(grab, new Point2D(20, 30.2));
        store.Dispatch(s => SketchCommands.Drop(s, grab));
        await store.Settle();
        Assert.Equal(40 * 30, Area(store.State), 6);
    }

    [Fact]
    public async Task What_the_constraints_hold_doesnt_move_and_letting_go_changes_nothing()
    {
        var store = await Rectangle(); // fully constrained
        var grab = Assert.IsType<SketchGrab>(SketchCommands.Grab(store.State, new Point2D(40, 20), tolerance: 1));
        grab = SketchCommands.DragTo(grab, new Point2D(55, 33));
        Assert.Equal(40, grab.Solution.Position("right.end").X, 6);
        var before = store.State;
        store.Dispatch(s => SketchCommands.Drop(s, grab));
        Assert.Equal(Text(before), Text(store.State));
        Assert.Equal(before.History.Undo.Count, store.State.History.Undo.Count);
    }

    [Fact]
    public async Task There_is_nothing_to_grab_on_empty_space_or_with_a_drawing_tool()
    {
        var store = await Rectangle();
        Assert.Null(SketchCommands.Grab(store.State, new Point2D(20, 10), tolerance: 1)); // inside, away from the lines
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
        Assert.Null(SketchCommands.Grab(store.State, new Point2D(40, 20), tolerance: 1));
    }
}
