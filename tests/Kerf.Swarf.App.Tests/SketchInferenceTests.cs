using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Inference while drawing (C20): as the pointer nears them, a click snaps to an end, a centre, a line's or an arc's
/// middle, the origin, or a point along a line or a curve, and a line drawn is made horizontal, vertical, perpendicular,
/// parallel or tangent to what's nearby. What will be added is shown before the click, a mark and a word, and the click
/// adds exactly that, so the relation holds afterwards; never what would over-constrain the sketch.
/// </summary>
public sealed class SketchInferenceTests
{
    private static async Task<PumpedStore> Drawing(SketchTool tool, string drawing)
    {
        var store = new PumpedStore();
        var node = SketchNodes.Create(drawing);
        store.Dispatch(_ => Commands.Opened(Graph.Of(node), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        store.Dispatch(s => SketchCommands.Tool(s, tool));
        await store.Settle();
        return store;
    }

    private static string Text(AppState s) => SketchNodes.Text(s.Graph.Nodes[0]).Text;

    private static IReadOnlyList<string> Words(PumpedStore store, double x, double y, bool snapping = true) =>
        [.. SketchCommands.Preview(store.State, new Point2D(x, y), 1, snapping).Notes.Select(n => n.Text)];

    private static async Task Click(PumpedStore store, double x, double y, bool snapping = true)
    {
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, y), tolerance: 1, snapping, adding: false));
        await store.Settle();
    }

    private static string State(PumpedStore store) => SketchView.Of(store.State, store.State.Graph.Nodes[0].Id)!.State;

    private const string Fixed45 = "line a (0, 0) (30, 30)\nfix a";

    [Fact]
    public async Task A_point_near_a_lines_middle_is_held_there_and_near_the_line_is_held_on_it()
    {
        var store = await Drawing(SketchTool.Point, "line a (0, 0) (40, 0)\nfix a");
        Assert.Contains("M Midpoint", Words(store, 20.3, 0.4));
        await Click(store, 20.3, 0.4);
        Assert.Contains("midpoint point1 a", Text(store.State));

        Assert.Contains("On", Words(store, 9, 0.5));
        await Click(store, 9, 0.5);
        Assert.Contains("on point2 a", Text(store.State));
    }

    [Fact]
    public async Task A_click_near_the_origin_holds_the_point_there()
    {
        var store = await Drawing(SketchTool.Line, "line a (20, 20) (40, 20)\nfix a");
        Assert.Contains("+ Origin", Words(store, 0.3, -0.2));
        await Click(store, 0.3, -0.2);
        await Click(store, 10, 30);
        Assert.Contains("coincident line1.start origin", Text(store.State));
    }

    [Fact]
    public async Task A_line_from_a_lines_end_at_right_angles_is_held_perpendicular_to_it()
    {
        var store = await Drawing(SketchTool.Line, Fixed45);
        await Click(store, 30.2, 29.9); // a's end
        Assert.Contains("⊥ Perpendicular", Words(store, 40, 20.3));
        await Click(store, 40, 20.3);
        var text = Text(store.State);
        Assert.Contains("coincident a.end line1.start", text);
        Assert.Contains("perpendicular line1 a", text);
    }

    [Fact]
    public async Task A_line_drawn_beside_another_and_nearly_along_it_is_held_parallel()
    {
        var store = await Drawing(SketchTool.Line, Fixed45);
        await Click(store, 10, 2);
        Assert.Contains("∥ Parallel", Words(store, 28, 21));
        await Click(store, 28, 21);
        Assert.Contains("parallel line1 a", Text(store.State));
    }

    [Fact]
    public async Task A_line_carrying_on_from_an_arcs_end_smoothly_is_held_tangent()
    {
        var store = await Drawing(SketchTool.Line, "arc d (0, 0) (10, 0) (7.071, 7.071)\nfix d");
        await Click(store, 7.071, 7.071); // the arc's end: it leaves at 135°
        Assert.Contains("T Tangent", Words(store, -2.929, 17.3));
        await Click(store, -2.929, 17.3);
        Assert.Contains("tangent d line1", Text(store.State));
    }

    [Fact]
    public async Task What_would_over_constrain_the_sketch_is_neither_offered_nor_added()
    {
        // From one held corner of the rectangle to the other along its bottom: joined at both ends, the line is already
        // level, so Horizontal would be redundant.
        var store = await Drawing(SketchTool.Line, Core.Sketching.Drawing.Rectangle);
        await Click(store, 0.1, 0.2);
        var words = Words(store, 39.9, 0.2);
        Assert.Contains("● End", words);
        Assert.DoesNotContain("H Horizontal", words);
        await Click(store, 39.9, 0.2);
        var text = Text(store.State);
        Assert.Contains("line line1", text);
        Assert.DoesNotContain("horizontal line1", text);
        Assert.Contains("coincident bottom.end line1.end", text);
        Assert.DoesNotContain("Not solved", State(store));
        Assert.DoesNotContain(store.State.ResultOf(store.State.Graph.Nodes[0].Id)!.Warnings, w => w.Code == "sketching.redundant");
    }

    [Fact]
    public async Task Holding_Alt_infers_nothing()
    {
        var store = await Drawing(SketchTool.Point, "line a (0, 0) (40, 0)\nfix a");
        Assert.Empty(Words(store, 20.3, 0.4, snapping: false));
        await Click(store, 20.3, 0.4, snapping: false);
        Assert.DoesNotContain("midpoint", Text(store.State));
    }

    /// <summary>A point dragged and let go on another is joined to it, as a click there would be, in the same undo step as
    /// the move; with Alt held, or where the join wouldn't add cleanly, it's only moved.</summary>
    [Fact]
    public async Task A_point_dragged_onto_another_and_let_go_is_joined_to_it()
    {
        var store = await Drawing(SketchTool.Select, "line a (0, 0) (10, 0)\nfix a\nline b (20, 5) (30, 5)\nfix b.end");
        var grab = Assert.IsType<SketchGrab>(SketchCommands.Grab(store.State, new Point2D(20.1, 5), tolerance: 1));
        Assert.Equal(["b.start"], grab.Points);
        grab = SketchCommands.DragTo(grab, new Point2D(10.3, 0.2));
        Assert.Equal([("● End", new Point2D(10, 0))], SketchCommands.DropWords(store.State, grab, new Point2D(10.3, 0.2), 1, snapping: true));
        Assert.Empty(SketchCommands.DropWords(store.State, grab, new Point2D(10.3, 0.2), 1, snapping: false));

        var undos = store.State.History.Undo.Count;
        store.Dispatch(s => SketchCommands.Drop(s, grab, new Point2D(10.3, 0.2), 1, snapping: true));
        await store.Settle();
        Assert.Contains("coincident a.end b.start", Text(store.State));
        Assert.Equal(undos + 1, store.State.History.Undo.Count);
        var b = Assert.IsType<Kerf.Sketching.SketchLine>(SketchView.Of(store.State, store.State.Graph.Nodes[0].Id)!.Solution.Entity("b"));
        Assert.Equal(10, b.Start.X, 6);
    }

    /// <summary>
    /// A line's free end, held level by Horizontal, dragged onto a fixed point at the same height: the join's height already
    /// holds, so it's partly redundant. What Swarf infers never takes anything away or adds a warning, so it isn't joined,
    /// only moved; and the preview says so before the drop, with what to do instead (it used to take the Horizontal away,
    /// unshown, as it joined).
    /// </summary>
    [Fact]
    public async Task A_drop_whose_join_is_partly_redundant_is_only_moved_and_the_preview_says_so()
    {
        var store = await Drawing(SketchTool.Select, "point r (20, 0)\nfix r\nline a (0, 0) (10, 0)\nfix a.start at (0, 0)\nhorizontal a");
        var grab = Assert.IsType<SketchGrab>(SketchCommands.Grab(store.State, new Point2D(10.1, 0), tolerance: 1));
        Assert.Equal(["a.end"], grab.Points);
        grab = SketchCommands.DragTo(grab, new Point2D(19.8, 0.3));
        Assert.Equal([("Moved, not joined: part of it holds already. Choose Coincident to add it", new Point2D(20, 0))],
                     SketchCommands.DropWords(store.State, grab, new Point2D(19.8, 0.3), 1, snapping: true));

        store.Dispatch(s => SketchCommands.Drop(s, grab, new Point2D(19.8, 0.3), 1, snapping: true));
        await store.Settle();
        var text = Text(store.State);
        Assert.DoesNotContain("coincident", text);
        Assert.Contains("horizontal a", text);
        var a = Assert.IsType<Kerf.Sketching.SketchLine>(SketchView.Of(store.State, store.State.Graph.Nodes[0].Id)!.Solution.Entity("a"));
        Assert.InRange(a.End.X, 19, 20); // moved, as near the pointer as Horizontal lets it
        Assert.Null(store.State.Sketching!.Said);
        Assert.DoesNotContain(store.State.ResultOf(store.State.Graph.Nodes[0].Id)!.Warnings, w => w.Code == "sketching.redundant");
    }

    /// <summary>
    /// An arc drawn round a fixed centre from one fixed point to another as far from it: joining its end too only partly
    /// takes a freedom away (its radius is held already by its start), so the click doesn't join it, and the preview never
    /// offered it. A click adds exactly what the preview showed, and leaves no warning behind.
    /// </summary>
    [Fact]
    public async Task A_click_whose_join_is_partly_redundant_offers_and_adds_nothing_for_it()
    {
        var store = await Drawing(SketchTool.Arc, "point c (0, 0)\nfix c\npoint p (10, 0)\nfix p\npoint q (0, 10)\nfix q");
        await Click(store, 0.1, 0.1);
        await Click(store, 10.1, 0.1);
        Assert.DoesNotContain("● Point", Words(store, 0.1, 10.1));
        await Click(store, 0.1, 10.1);
        var text = Text(store.State);
        Assert.Contains("coincident c arc1.center", text);
        Assert.Contains("coincident p arc1.start", text);
        Assert.DoesNotContain("arc1.end", text);
        Assert.DoesNotContain(store.State.ResultOf(store.State.Graph.Nodes[0].Id)!.Warnings, w => w.Code == "sketching.redundant");
    }

    /// <summary>Where Kerf can't count the freedoms for certain (a point where two fixed circles touch), nothing is inferred:
    /// a point clicked on it isn't offered a join, nor joined.</summary>
    [Fact]
    public async Task Where_Kerf_cant_count_the_freedoms_for_certain_nothing_is_inferred()
    {
        var store = await Drawing(SketchTool.Point, "circle a (0, 0) 10\nfix a\ncircle b (20, 0) 10\nfix b\npoint p (10, 0)\non p a\non p b");
        Assert.Empty(Words(store, 10.1, 0.1));
        await Click(store, 10.1, 0.1);
        var text = Text(store.State);
        Assert.Contains("point point1", text);
        Assert.DoesNotContain("point1 ", text.Split('\n').Where(l => !l.StartsWith("point ", StringComparison.Ordinal)).Aggregate("", (a, l) => a + l + "\n"));
    }

    /// <summary>A rectangle's corner is two lines' ends, joined: dragged onto a fixed point and let go, it's joined to that
    /// point, shown before the drop. Its partner end, always where it is, was the nearest thing to snap to, and joining it
    /// again was redundant, so nothing was ever joined.</summary>
    [Fact]
    public async Task A_corner_that_is_already_joined_joins_the_point_it_is_dropped_on()
    {
        const string free = """
            line bottom (0, 0) (40, 0)
            line right (40, 0) (40, 20)
            line top (40, 20) (0, 20)
            line left (0, 20) (0, 0)
            coincident bottom.end right.start
            coincident right.end top.start
            coincident top.end left.start
            coincident left.end bottom.start
            horizontal bottom
            horizontal top
            vertical left
            vertical right
            point f (60, 30)
            fix f
            """;
        var store = await Drawing(SketchTool.Select, free);
        var grab = Assert.IsType<SketchGrab>(SketchCommands.Grab(store.State, new Point2D(40.1, 20), tolerance: 1));
        var corner = Assert.Single(grab.Points);
        grab = SketchCommands.DragTo(grab, new Point2D(59.9, 29.8));
        Assert.Equal([("● Point", new Point2D(60, 30))], SketchCommands.DropWords(store.State, grab, new Point2D(59.9, 29.8), 1, snapping: true));

        store.Dispatch(s => SketchCommands.Drop(s, grab, new Point2D(59.9, 29.8), 1, snapping: true));
        await store.Settle();
        Assert.Contains($"coincident f {corner}", Text(store.State));
        Assert.DoesNotContain("Not solved", State(store));
    }

    [Fact]
    public async Task A_point_dragged_onto_another_it_cant_join_is_only_moved()
    {
        // b's start is held by its own fix: joining it to a's end too would clash, so it isn't offered or added.
        var store = await Drawing(SketchTool.Select, "line a (0, 0) (10, 0)\nfix a\nline b (20, 5) (30, 5)\nfix b.end\nhorizontal b");
        var grab = Assert.IsType<SketchGrab>(SketchCommands.Grab(store.State, new Point2D(20.1, 5), tolerance: 1));
        grab = SketchCommands.DragTo(grab, new Point2D(10.3, 0.2)); // b stays level, so its start stays at y = 5
        Assert.Equal([("Moved, not joined: it would clash with what holds it", new Point2D(10, 0))],
                     SketchCommands.DropWords(store.State, grab, new Point2D(10, 0.2), 6, snapping: true));
        store.Dispatch(s => SketchCommands.Drop(s, grab, new Point2D(10, 0.2), 6, snapping: true));
        await store.Settle();
        Assert.DoesNotContain("coincident", Text(store.State));
    }
}
