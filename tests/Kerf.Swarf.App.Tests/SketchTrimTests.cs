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
        Assert.True(view.Solution.Diagnostics.Length == 0, string.Join("\n", view.Solution.Diagnostics.Select(i => $"{i.Code.Value}: {i.Message}")));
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
        Assert.Contains("is now the join", free.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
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
        Assert.Contains("Length: a = 10 mm", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        await Click(store, 9, 20); // b carried on meets nothing
        Assert.True(store.State.Sketching!.Said!.Problem);
        Assert.Contains("meets nothing", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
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

    // ----- What depends on a curve's extent (its ends), not its line or circle: Kerf's equations (equations.md) for a
    // Midpoint, a Length, Equal lengths, an arc's angle, a Fix of the whole, and a Distance between lines measured from
    // the first one's start. Extend refuses each, naming it by what it holds; Trim takes each away and says so.

    [Fact]
    public async Task Extend_refuses_a_line_whose_midpoint_holds_a_point_as_it_would_move_what_hangs_on_it()
    {
        // h from (0, 0) to (10, 0), p its midpoint, a circle centred on p. Carried on to the wall at x = 20, h's middle
        // would be (10, 0), and p and the circle would jump 5 mm with nothing said.
        var store = await Sketching("""
            line h (0, 0) (10, 0)
            point p (5, 0)
            midpoint p h
            circle c (5, 0) 2
            coincident c.center p
            line wall (20, -10) (20, 10)
            fix wall
            fix h.start
            horizontal h
            """);
        var before = Text(store.State);
        await Using(store, SketchTool.Extend, 9, 0);
        var said = store.State.Sketching!.Said!;
        Assert.True(said.Problem);
        Assert.Contains("Midpoint: p at the middle of h", said.Text.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("midpoint1", said.Text.ToString(), StringComparison.Ordinal);
        Assert.Equal(before, Text(store.State));
        Assert.Equal(5, ((Kerf.Sketching.SketchPoint)View(store.State).Solution.Entity("p")).Position.X, 9);
    }

    [Fact]
    public async Task Extend_refuses_an_arc_whose_midpoint_holds_a_point()
    {
        // A quarter arc from (10, 0) to (0, 10) about the origin, its middle held by p; a wall along y = -5 to its left.
        var store = await Sketching("arc r (0, 0) (10, 0) (0, 10)\npoint p (7.071, 7.071)\nmidpoint p r\nline wall (-20, -5) (0, -5)\nfix wall");
        var before = Text(store.State);
        await Using(store, SketchTool.Extend, 0.5, 9.9);
        Assert.True(store.State.Sketching!.Said!.Problem);
        Assert.Contains("Midpoint: p at the middle of r", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Equal(before, Text(store.State));
    }

    // Two lines that aren't parallel, a held 4.789 mm (to the thousandth) from b's line by its start: Kerf's
    // Distance(a, b) is a's start from b's line, so moving that start along a changes it.
    private const string Leaning = """
        line a (0, 0) (10, 0)
        line b (0, 5) (10, 8)
        distance a b = 4.789 mm
        """;

    [Fact]
    public async Task Extend_refuses_a_lines_start_that_a_distance_between_lines_is_measured_from_unless_they_are_parallel()
    {
        var store = await Sketching(Leaning + "\nline wall (-10, -10) (-10, 10)\nfix wall\nline far (20, -10) (20, 10)\nfix far");
        var before = Text(store.State);
        await Using(store, SketchTool.Extend, 0.5, 0); // a's start, carried on to the wall
        Assert.True(store.State.Sketching!.Said!.Problem);
        Assert.Contains("Distance: a and b = 4.789 mm", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Equal(before, Text(store.State));

        await Click(store, 9.5, 0); // a's end: the distance isn't measured from it, so on it goes, to far
        Assert.False(store.State.Sketching!.Said!.Problem, store.State.Sketching!.Said!.Text.ToString());

        // Parallel lines: the distance between them is the same from anywhere along a, so a's start carries on.
        var parallel = await Sketching("line a (0, 0) (10, 0)\nline b (0, 5) (10, 5)\ndistance a b = 5 mm\nline wall (-10, -10) (-10, 10)\nfix wall");
        await Using(parallel, SketchTool.Extend, 0.5, 0);
        Assert.False(parallel.State.Sketching!.Said!.Problem, parallel.State.Sketching!.Said!.Text.ToString());
        Assert.Contains("line a (-10, 0) (10, 0)", Text(parallel.State));
        Clean(parallel.State);
    }

    [Fact]
    public async Task Trimming_a_lines_start_takes_away_a_distance_measured_from_it_and_says_so()
    {
        var store = await Sketching(Leaning + "\nline v (3, -5) (3, 5)\nfix v");
        await Using(store, SketchTool.Trim, 1, 0); // the piece of a before v, its start
        var text = Text(store.State);
        Assert.Contains("line a (3, 0) (10, 0)", text);
        Assert.DoesNotContain("distance a b", text);
        Assert.Contains("Distance: a and b = 4.789 mm", store.State.Sketching!.Said!.Lost!.Held);
        Clean(store.State);
    }

    // ----- A tangency at the far end of a piece split off goes with that end

    /// <summary>
    /// Each side of a rounded rectangle (40 × 20 about the origin, its corners of radius 4) and each straight side of a slot
    /// (centres 40 apart, radius 8) crossed by two fixed lines 10 mm apart about its middle, and the piece between them
    /// trimmed: the side is in two, and the tangency to the arc at its far end goes to the part that has that end, so
    /// nothing is held twice and the sketch stays as held as it was. Before, it stayed on the first part, which no longer
    /// meets that arc, and the trim was refused naming a constraint the maker had never seen.
    /// </summary>
    [Theory]
    [InlineData("Rounded rectangle", "bottom", "corner1", 0, -10)]
    [InlineData("Rounded rectangle", "right", "corner2", 20, 0)]
    [InlineData("Rounded rectangle", "top", "corner3", 0, 10)]
    [InlineData("Rounded rectangle", "left", "corner4", -20, 0)]
    [InlineData("Slot", "top", "right", 0, 8)]
    [InlineData("Slot", "bottom", "left", 0, -8)]
    public async Task Trimming_the_middle_of_a_side_with_tangent_arcs_at_both_ends_keeps_each_tangency_where_it_meets(string starter, string side, string farArc, double x, double y)
    {
        // Two short fixed lines across the side, 5 either side of its middle.
        var across = x == 0
            ? $"line cut1 (-5, {N(y - 2)}) (-5, {N(y + 2)})\nline cut2 (5, {N(y - 2)}) (5, {N(y + 2)})"
            : $"line cut1 ({N(x - 2)}, -5) ({N(x + 2)}, -5)\nline cut2 ({N(x - 2)}, 5) ({N(x + 2)}, 5)";
        var store = await Sketching(Core.Sketching.Starters.Of(starter) + "\n" + across + "\nfix cut1\nfix cut2");
        Clean(store.State);
        var free = Free(store.State);
        await Using(store, SketchTool.Trim, x, y);
        var said = store.State.Sketching!.Said!;
        Assert.False(said.Problem, said.Text.ToString());
        var text = Text(store.State);
        Assert.Contains($"collinear line1 {side}", text);
        Assert.Contains($"tangent line1 {farArc}", text);
        Assert.DoesNotContain($"tangent {side} {farArc}", text);
        Assert.Equal(free, Free(store.State));
        Clean(store.State);
        Assert.Null(said.Lost); // nothing taken away
    }

    private static string N(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Extends_preview_shows_where_it_will_stop_a_construction_line_being_a_wall_too()
    {
        // A centreline at x = 20, construction, short of the edge at x = 30: extend stops at the first, and says so first.
        var store = await Sketching("line a (0, 0) (10, 0)\nline centre (20, -10) (20, 10) construction\nline edge (30, -10) (30, 10)\nfix centre\nfix edge");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Extend));
        var (strokes, notes) = SketchCommands.Preview(store.State, new Point2D(9, 0), 1, snapping: true);
        var stroke = Assert.Single(strokes);
        Assert.Equal(20, stroke.To.X, 6); // the extension drawn as far as the centreline
        var note = Assert.Single(notes);
        Assert.Equal("Stops at centre (construction)", note.Text);
        Assert.Equal(20, note.At.X, 6);
        await Click(store, 9, 0);
        Assert.Contains("line a (0, 0) (20, 0)", Text(store.State));
    }
}
