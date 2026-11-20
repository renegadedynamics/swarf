using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Trim and extend (C20, 20 November 2026): the geometry they leave (worked by hand), what becomes of the constraints and
/// dimensions on what they change (kept where they still mean something, moved to the part that has the end now, or
/// taken away and said by what they held, never left pointing at an end that's gone), the sketch's freedoms, one undo
/// step, and their refusals.
/// </summary>
public sealed class SketchTrimTests
{
    private static async Task<PumpedStore> Sketching(string drawing)
    {
        var store = new PumpedStore();
        var node = Core.Sketching.SketchNodes.Create(drawing);
        store.Dispatch(_ => Commands.Opened(Graph.Of(node), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        await store.Settle();
        return store;
    }

    private static string Text(AppState s) => Core.Sketching.SketchNodes.Text(s.Graph.Nodes[0]).Text;

    private static SketchView View(AppState s) => SketchView.Of(s, s.Graph.Nodes[0].Id)!;

    private static int Free(AppState s) => View(s).Solution.DegreesOfFreedom;

    private static void Clean(AppState s)
    {
        var view = View(s);
        Assert.DoesNotContain("Not solved", view.State, StringComparison.Ordinal);
        Assert.True(view.Solution.Issues.Length == 0, string.Join("\n", view.Solution.Issues.Select(i => $"{i.Code.Value}: {i.Message}")));
    }

    private static async Task Click(PumpedStore store, double x, double y)
    {
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, y), tolerance: 1, snapping: true, adding: false));
        await store.Settle();
    }

    private static async Task Using(PumpedStore store, SketchTool tool, double x, double y)
    {
        store.Dispatch(s => SketchCommands.Tool(s, tool));
        await Click(store, x, y);
    }

    [Fact]
    public async Task Trimming_a_lines_end_piece_keeps_what_still_means_something_and_says_what_went()
    {
        var store = await Sketching("""
            line h (0, 0) (40, 0)
            line v (30, -10) (30, 10)
            line tail (40, 0) (50, 10)
            coincident h.end tail.start
            fix h.start
            horizontal h
            length h = 40 mm
            fix v
            """);
        Assert.Equal(2, Free(store.State));
        var before = Text(store.State);
        await Using(store, SketchTool.Trim, 35, 0); // between v and h's end
        var text = Text(store.State);
        Assert.Contains("line h (0, 0) (30, 0)", text);
        Assert.Contains("on h.end v", text);
        Assert.Contains("horizontal h", text); // still means what it did
        Assert.DoesNotContain("length h", text); // the whole length: gone, and said
        Assert.DoesNotContain("coincident h.end tail.start", text); // on the end that's gone: gone, and said
        // h is held as before (by its start, its direction, and now v); tail, no longer joined, has its two freedoms more.
        Assert.Equal(4, Free(store.State));
        Clean(store.State);
        var lost = store.State.Sketching!.Said!.Lost!;
        Assert.Equal("Trim", lost.Tool);
        Assert.Contains("Coincident: h.end and tail.start", lost.Held);
        Assert.Contains("Length: h = 40 mm", lost.Held);
        Assert.Contains("Undo puts them back", lost.Text, StringComparison.Ordinal);

        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.Equal(before, Text(store.State));
    }

    [Fact]
    public async Task Trimming_a_lines_middle_splits_it_the_part_after_held_in_line_and_keeping_its_end()
    {
        var store = await Sketching("""
            line h (0, 0) (40, 0)
            line a (10, -5) (10, 5)
            line b (30, -5) (30, 5)
            point q (50, 0)
            fix h.start
            horizontal h
            fix a
            fix b
            fix q
            distance h.end q = 10 mm
            """);
        Assert.Equal(0, Free(store.State));
        await Using(store, SketchTool.Trim, 20, 0);
        var text = Text(store.State);
        Assert.Contains("line h (0, 0) (10, 0)", text);
        Assert.Contains("line line1 (30, 0) (40, 0)", text);
        Assert.Contains("collinear line1 h", text);
        Assert.Contains("on h.end a", text);
        Assert.Contains("on line1.start b", text);
        Assert.Contains("distance line1.end q = 10", text); // the end is line1's now, and so is its dimension
        Assert.Equal(0, Free(store.State));
        Clean(store.State);
        Assert.Null(store.State.Sketching!.Said!.Lost);
    }

    [Fact]
    public async Task Trimming_a_circle_leaves_the_arc_keeping_its_name_and_what_held_it()
    {
        var store = await Sketching("""
            circle c (0, 0) 10
            line l (-20, 0) (20, 0)
            fix l
            fix c.center
            radius c = 10 mm
            """);
        Assert.Equal(0, Free(store.State));
        await Using(store, SketchTool.Trim, 0, 10); // the top half
        var text = Text(store.State);
        Assert.Contains("arc c (0, 0) (-10, 0) (10, 0)", text);
        Assert.Contains("radius c = 10", text);
        Assert.Contains("on c.start l", text);
        Assert.Contains("on c.end l", text);
        Assert.Equal(0, Free(store.State));
        Clean(store.State);
    }

    [Fact]
    public async Task Trimming_at_another_lines_end_joins_it_there_and_the_on_it_had_becomes_the_join()
    {
        var store = await Sketching("""
            line top (0, 10) (40, 10)
            line stem (20, 10) (20, -10)
            on stem.start top
            fix top
            fix stem.end
            """);
        await Using(store, SketchTool.Trim, 30, 10);
        var text = Text(store.State);
        Assert.Contains("line top (0, 10) (20, 10)", text);
        // top is fixed, so its new end is held where it is, not joined (a join would hold it twice).
        Assert.DoesNotContain("coincident top.end", text);
        Clean(store.State);

        var free = await Sketching("""
            line top (0, 10) (40, 10)
            line stem (20, 10) (20, -10)
            on stem.start top
            fix top.start
            horizontal top
            fix stem.end
            vertical stem
            """);
        await Using(free, SketchTool.Trim, 30, 10);
        var joined = Text(free.State);
        Assert.Contains("coincident top.end stem.start", joined);
        Assert.DoesNotContain("on stem.start top", joined);
        Clean(free.State);
        Assert.Contains("is now the join", free.State.Sketching!.Said!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Trimming_what_crosses_nothing_takes_it_all_and_a_circle_crossed_once_is_refused()
    {
        var store = await Sketching("line l (0, 0) (10, 0)\nlength l = 10 mm\ncircle c (30, 0) 5\nline m (30, 0) (40, 0)");
        await Using(store, SketchTool.Trim, 5, 0);
        Assert.DoesNotContain("line l", Text(store.State));
        Assert.Contains("Length: l = 10 mm", store.State.Sketching!.Said!.Lost!.Held);

        await Click(store, 30, 5); // c is crossed only by m, at one place
        Assert.True(store.State.Sketching!.Said!.Problem);
        Assert.Contains("circle c", Text(store.State));

        await Click(store, 100, 100); // nothing there
        Assert.True(store.State.Sketching!.Said!.Problem);
    }

    [Fact]
    public async Task Extend_carries_a_line_on_to_what_it_meets_and_joins_it_there()
    {
        var store = await Sketching("line a (0, 0) (10, 0)\nline wall (30, -10) (30, 10)\nfix wall\nfix a.start\nhorizontal a");
        Assert.Equal(1, Free(store.State));
        await Using(store, SketchTool.Extend, 9, 0);
        var text = Text(store.State);
        Assert.Contains("line a (0, 0) (30, 0)", text);
        Assert.Contains("on a.end wall", text);
        Assert.Equal(0, Free(store.State));
        Clean(store.State);

        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.Contains("line a (0, 0) (10, 0)", Text(store.State));
    }

    [Fact]
    public async Task Extend_refuses_an_end_something_holds_and_one_that_meets_nothing()
    {
        var store = await Sketching("line a (0, 0) (10, 0)\nline wall (30, -10) (30, 10)\nlength a = 10 mm\nline b (0, 20) (10, 20)");
        var before = Text(store.State);
        await Using(store, SketchTool.Extend, 9, 0);
        Assert.True(store.State.Sketching!.Said!.Problem);
        Assert.Contains("Length: a = 10 mm", store.State.Sketching!.Said!.Text, StringComparison.Ordinal);
        await Click(store, 9, 20); // b carried on meets nothing
        Assert.True(store.State.Sketching!.Said!.Problem);
        Assert.Contains("meets nothing", store.State.Sketching!.Said!.Text, StringComparison.Ordinal);
        Assert.Equal(before, Text(store.State));
    }

    [Fact]
    public async Task Extend_carries_an_arc_on_round_its_circle()
    {
        // A quarter arc from (10, 0) to (0, 10) about the origin, and a wall along y = -5 to the left of it.
        var store = await Sketching("arc r (0, 0) (10, 0) (0, 10)\nline wall (-20, -5) (0, -5)\nfix wall");
        await Using(store, SketchTool.Extend, 0.5, 9.9); // near its end: on round, counter-clockwise, to meet the wall
        var text = Text(store.State);
        var x = -Math.Sqrt(100 - 25);
        Assert.Contains($"arc r (0, 0) (10, 0) ({Math.Round(x, 3).ToString(System.Globalization.CultureInfo.InvariantCulture)}, -5)", text);
        Assert.Contains("on r.end wall", text);
        Clean(store.State);
    }
}
