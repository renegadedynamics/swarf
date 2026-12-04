using Kerf.Modeling;
using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Sketch mode's Pattern in a line, Pattern round a circle and Offset (C20, 22 November 2026): chosen with something
/// selected, placed by one click, previewed first, one undo step, Esc leaving nothing behind; the copies follow a drag of
/// what they copy, and a copy grabbed is dragged itself, in the solve (request 36): what is free moves with it, its original,
/// or a driven spacing.
/// </summary>
public sealed class SketchPatternToolsTests
{
    private const string Hole = """
        circle hole (10, 10) 3
        radius hole = 3 mm
        """;

    private const string Box = """
        line bottom (0, 0) (40, 0)
        line right (40, 0) (40, 20)
        line top (40, 20) (0, 20)
        line left (0, 20) (0, 0)
        coincident bottom.end right.start
        coincident right.end top.start
        coincident top.end left.start
        coincident left.end bottom.start
        fix bottom
        fix top
        fix left
        """;

    private static async Task<PumpedStore> Sketching(string drawing)
    {
        var store = new PumpedStore();
        var node = SketchNodes.Create(drawing);
        store.Dispatch(_ => Commands.Opened(Graph.Of(node), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        await store.Settle();
        return store;
    }

    private static string Text(AppState s) => SketchNodes.Text(s.Graph.Nodes[0]).Text;

    private static async Task Click(PumpedStore store, double x, double y)
    {
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, y), tolerance: 1, snapping: true, adding: false));
        await store.Settle();
    }

    [Fact]
    public async Task Pattern_in_a_line_with_nothing_selected_says_what_to_do()
    {
        var store = await Sketching(Hole);
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.PatternLine));
        Assert.True(store.State.Sketching!.Said!.Problem);
        Assert.Contains("select", store.State.Sketching.Said.Text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_line_pattern_is_previewed_placed_by_one_click_and_undone_in_one_step()
    {
        var store = await Sketching(Hole);
        var before = store.State.Graph;
        store.Dispatch(s => SketchCommands.Tool(SketchCommands.Selecting(s, s.Sketching!, ["hole"]), SketchTool.PatternLine));
        store.Dispatch(s => SketchCommands.Count(s, 4));
        // The preview: four copies' worth of circles less the original, drawn towards the pointer.
        var (strokes, _) = SketchCommands.Preview(store.State, new Point2D(25, 10), 1, true);
        Assert.Contains(strokes, st => st.Kind == SketchMark.Preview && Math.Abs(st.From.X - 25) < 4);
        await Click(store, 25, 10);
        Assert.Contains("pattern-line pattern1 of hole count 4 spacing 15 mm", Text(store.State), StringComparison.Ordinal);
        var value = Assert.IsType<SketchValue>(store.State.Results[store.State.Graph.Nodes[0].Id]);
        Assert.Equal(4, value.Sketch.Faces().Count);
        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.Same(before.Nodes[0], store.State.Graph.Nodes[0]);
    }

    [Fact]
    public async Task Esc_leaves_nothing_behind()
    {
        var store = await Sketching(Hole);
        var before = store.State.Graph;
        store.Dispatch(s => SketchCommands.Tool(SketchCommands.Selecting(s, s.Sketching!, ["hole"]), SketchTool.PatternCircle));
        store.Dispatch(SketchCommands.Escape);
        Assert.Equal(SketchTool.Select, store.State.Sketching!.Tool);
        Assert.Same(before, store.State.Graph);
    }

    [Fact]
    public async Task A_count_typed_before_the_click_is_the_patterns_count()
    {
        var store = await Sketching(Hole);
        store.Dispatch(s => SketchCommands.Tool(SketchCommands.Selecting(s, s.Sketching!, ["hole"]), SketchTool.PatternCircle));
        store.Dispatch(s => SketchCommands.SizeType(s, "8"));
        store.Dispatch(s => SketchCommands.SizeApply(s, new Point2D(0, 0), 1, snapping: true));
        Assert.Equal(8, store.State.Sketching!.Count);
        await Click(store, 0, 0);
        Assert.Contains("pattern-circle pattern1 of hole count 8", Text(store.State), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_offset_takes_its_side_and_distance_from_the_click()
    {
        var store = await Sketching(Box);
        store.Dispatch(s => SketchCommands.Tool(SketchCommands.Selecting(s, s.Sketching!, ["bottom", "right", "top", "left"]), SketchTool.Offset));
        await Click(store, 20, -2.5);
        Assert.Contains("offset offset1 of bottom right top left distance 2.5 mm outside", Text(store.State), StringComparison.Ordinal);
        var value = Assert.IsType<SketchValue>(store.State.Results[store.State.Graph.Nodes[0].Id]);
        Assert.Equal(45 * 25, value.Sketch.Faces().Sum(f => f.Area), 6);
    }

    [Fact]
    public async Task An_offset_too_far_in_is_refused_in_the_bar_saying_how_far_would_work()
    {
        var store = await Sketching(Box);
        var before = store.State.Graph;
        store.Dispatch(s => SketchCommands.Tool(SketchCommands.Selecting(s, s.Sketching!, ["bottom", "right", "top", "left"]), SketchTool.Offset));
        store.Dispatch(s => SketchCommands.OffsetDistance(s, 12));
        await Click(store, 20, 5);
        Assert.Same(before, store.State.Graph);
        Assert.True(store.State.Sketching!.Said!.Problem);
        Assert.Contains("at most", store.State.Sketching.Said.Text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_copy_selected_can_be_patterned_and_deleting_it_says_how_to_have_fewer()
    {
        var store = await Sketching("circle hole (10, 10) 3\nradius hole = 3 mm\npattern-line row of hole count 3 spacing 10 mm");
        store.Dispatch(s => SketchCommands.Tool(SketchCommands.Selecting(s, s.Sketching!, ["row[2]/hole"]), SketchTool.PatternLine));
        Assert.Null(store.State.Sketching!.Said);
        await Click(store, 30, 25);
        Assert.Contains("pattern-line pattern1 of row[2]/hole count 3", Text(store.State), StringComparison.Ordinal);

        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["row[1]/hole"]));
        store.Dispatch(s => SketchCommands.Delete(s, Kerf.Swarf.Core.Operations.Registry.Default));
        Assert.Contains("can't be deleted on its own: it is made by row", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deleting_what_a_pattern_copies_asks_first_and_the_text_form_keeps_the_pattern()
    {
        var store = await Sketching("circle hole (10, 10) 3\nradius hole = 3 mm\npattern-line row of hole count 3 spacing 10 mm");
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["hole"]));
        var plan = SketchCommands.DeletionOf(store.State, Kerf.Swarf.Core.Operations.Registry.Default);
        Assert.NotNull(plan);
        Assert.True(plan.Asks, "deleting what a pattern copies is asked first");
        store.Dispatch(s => SketchCommands.Delete(s, Kerf.Swarf.Core.Operations.Registry.Default));
        await store.Settle();
        Assert.Contains("pattern-line row of missing:", Text(store.State), StringComparison.Ordinal);
        Assert.Equal(SketchDerived.Source, Assert.IsType<ErrorValue>(store.State.Results[store.State.Graph.Nodes[0].Id]).Code);
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("r[1]")]
    public async Task A_name_that_would_read_as_a_copy_is_refused_at_the_rename_saying_why(string name)
    {
        var store = await Sketching(Hole);
        var hole = SketchNodes.NodesOf(store.State.Graph.Nodes[0]).First(SketchNodes.IsGeometry);
        var before = store.State.Graph;
        store.Dispatch(s => Commands.Rename(s, hole.Id, name));
        Assert.Same(before, store.State.Graph);
        Assert.Contains("can't be a name", Commands.CheckName(store.State.Graph, hole.Id, name), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_copy_grabbed_is_dragged_itself_its_original_following_where_the_spacing_is_given()
    {
        var store = await Sketching("circle hole (10, 10) 3\nradius hole = 3 mm\npattern-line row of hole count 3 spacing 10 mm");
        var grab = SketchCommands.Grab(store.State, new Point2D(30, 10), 0.5);
        Assert.NotNull(grab);
        var dragged = SketchCommands.DragTo(grab, new Point2D(30, 15));
        var hole = Assert.IsType<Kerf.Sketching.SketchCircle>(dragged.Solution.Entity("hole"));
        Assert.Equal(15, hole.Center.Y, 6);
        var copy = Assert.IsType<Kerf.Sketching.SketchCircle>(dragged.Solution.Entity("row[2]/hole"));
        Assert.Equal((30, 15), (Math.Round(copy.Center.X, 6), Math.Round(copy.Center.Y, 6)));
    }

    [Fact]
    public async Task A_copy_of_a_row_whose_spacing_is_driven_drags_the_spacing_and_letting_go_keeps_it_in_one_undo_step()
    {
        var store = await Sketching("circle hole (10, 10) 3\nfix hole\npattern-line row of hole count 3 step (10, 0)");
        var grab = SketchCommands.Grab(store.State, new Point2D(30, 10), 0.5);
        Assert.NotNull(grab);
        var dragged = SketchCommands.DragTo(grab, new Point2D(40, 10));
        Assert.Equal(10, Assert.IsType<Kerf.Sketching.SketchCircle>(dragged.Solution.Entity("hole")).Center.X, 6);
        Assert.Equal(40, Assert.IsType<Kerf.Sketching.SketchCircle>(dragged.Solution.Entity("row[2]/hole")).Center.X, 6);
        Assert.Equal(25, Assert.IsType<Kerf.Sketching.SketchCircle>(dragged.Solution.Entity("row[1]/hole")).Center.X, 6);

        store.Dispatch(s => SketchCommands.Drop(s, dragged));
        await store.Settle();
        Assert.Contains("pattern-line row of hole count 3 step (15, 0)", Text(store.State), StringComparison.Ordinal);
        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.Contains("pattern-line row of hole count 3 step (10, 0)", Text(store.State), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_step_of_a_row_is_never_grabbed_nor_snapped_to()
    {
        // The step line runs from the origin to (10, 0): a press there finds nothing of it.
        var store = await Sketching("circle hole (30, 30) 3\nradius hole = 3 mm\npattern-line row of hole count 3 step (10, 0)");
        Assert.Null(SketchCommands.Grab(store.State, new Point2D(5, 0), 0.5));
        var view = SketchView.Of(store.State, store.State.Sketching!.Node)!;
        Assert.DoesNotContain(SketchCommands.Points(view), p => p.Reference.Contains("[step]", StringComparison.Ordinal));
        // Nor is anything Swarf adds to hold the copies marked or listed as a constraint of the maker's.
        Assert.DoesNotContain(view.Constraints, c => SketchDerived.IsOwn(c.Id));
        Assert.DoesNotContain(view.Notes, n => n.Text is "Fix" or "On");
    }
}
