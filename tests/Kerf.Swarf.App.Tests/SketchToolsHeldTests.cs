using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a sketch tool holds between clicks (the things Mirror copies, the corner Fillet rounds, a drawing tool's first
/// clicks) checked against the sketch whenever the sketch changes under it: undo, redo, or an edit from elsewhere. What's
/// no longer there is dropped, the bar saying the tool started again, and the next click works on the sketch as it now is,
/// never asking Kerf for something that has gone (which throws).
/// </summary>
public sealed class SketchToolsHeldTests
{
    private const string Axis = "line axis (0, -20) (0, 20) construction\nfix axis";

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

    private static async Task Click(PumpedStore store, double x, double y, bool snapping = true)
    {
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, y), tolerance: 1, snapping, adding: false));
        await store.Settle();
    }

    private static async Task Run(PumpedStore store, Func<AppState, AppState> command)
    {
        store.Dispatch(command);
        await store.Settle();
    }

    // A line drawn with the Line tool, from (5, 0) to (15, 5), its chain ended: one undo step to take it away.
    private static async Task DrawLine(PumpedStore store, double x1 = 5, double y1 = 0, double x2 = 15, double y2 = 5)
    {
        await Run(store, s => SketchCommands.Tool(s, SketchTool.Line));
        await Click(store, x1, y1, snapping: false);
        await Click(store, x2, y2, snapping: false);
        await Run(store, s => SketchCommands.Tool(s, SketchTool.Select));
    }

    [Fact]
    public async Task Mirror_after_an_undo_took_away_what_it_was_to_copy_says_so_and_never_throws()
    {
        var store = await Sketching(Axis);
        await DrawLine(store);
        Assert.Contains("line line1", Text(store.State));
        await Run(store, s => SketchCommands.Selecting(s, s.Sketching!, ["line1"]));
        await Run(store, s => SketchCommands.Tool(s, SketchTool.Mirror));
        Assert.Equal(["line1"], store.State.Sketching!.Chosen);

        await Run(store, Commands.Undo);
        var m = store.State.Sketching!;
        Assert.Empty(m.Chosen);
        Assert.Equal(SketchTool.Select, m.Tool); // nothing left to mirror
        Assert.Contains("line1", m.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Contains("no longer in the sketch", m.Said.Text.ToString(), StringComparison.Ordinal);

        await Click(store, 0, 15); // the axis: before, Kerf threw "The sketch has no entity 'line1'"
        Assert.DoesNotContain("line1", Text(store.State));

        // Redo brings the line back; it isn't chosen again behind the maker's back.
        await Run(store, Commands.Redo);
        Assert.Contains("line line1", Text(store.State));
        Assert.Empty(store.State.Sketching!.Chosen);
    }

    [Fact]
    public async Task Mirror_keeps_what_is_still_there_when_only_part_of_its_choice_went()
    {
        var store = await Sketching(Axis + "\npoint p (5, 10)");
        await DrawLine(store);
        await Run(store, s => SketchCommands.Selecting(s, s.Sketching!, ["p", "line1"]));
        await Run(store, s => SketchCommands.Tool(s, SketchTool.Mirror));
        await Run(store, Commands.Undo);
        Assert.Equal(["p"], store.State.Sketching!.Chosen);
        Assert.Equal(SketchTool.Mirror, store.State.Sketching!.Tool);
        Assert.Contains("line1", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        await Click(store, 0, 15);
        Assert.Contains("symmetric p point1 about axis", Text(store.State));
    }

    [Fact]
    public async Task Fillet_after_an_undo_took_away_a_line_of_its_corner_starts_again()
    {
        var store = await Sketching("");
        await Run(store, s => SketchCommands.Tool(s, SketchTool.Line));
        await Click(store, 0, 0, snapping: false);
        await Click(store, 20, 0, snapping: false);
        await Click(store, 20, 20); // joined to the first line's end, the chain going on
        await Run(store, s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(store, 10, 0, snapping: false);
        await Click(store, 20, 10, snapping: false);
        Assert.Equal(["line1", "line2"], store.State.Sketching!.Chosen);

        await Run(store, Commands.Undo); // line2 goes
        var m = store.State.Sketching!;
        Assert.Empty(m.Chosen);
        Assert.Equal(SketchTool.Fillet, m.Tool);
        Assert.Contains("Fillet started again", m.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Contains("line2", m.Said.Text.ToString(), StringComparison.Ordinal);

        await Click(store, 21, 1); // where the radius would have been set: now only a click on nothing
        Assert.DoesNotContain("arc", Text(store.State));
    }

    [Fact]
    public async Task Fillet_with_its_first_line_clicked_starts_again_when_an_edit_from_elsewhere_takes_it_away()
    {
        var store = await Sketching("line a (0, 0) (20, 0)\nline b (20, 0) (20, 20)\ncoincident a.end b.start");
        await Run(store, s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(store, 10, 0, snapping: false);
        Assert.Equal("a", store.State.Sketching!.Clicks.Single().Reference);

        // As the inspector or an assistant would: the sketch's node changed through Commands.Edit, a taken away.
        await Run(store, s =>
        {
            var sketch = s.Graph.Nodes[0];
            var ids = SketchText.Ids(s.Graph, sketch);
            return Commands.Edit(s, s.Graph.Replace(Core.Sketching.SketchNodes.Without(sketch, ids["a"])));
        });
        Assert.Empty(store.State.Sketching!.Clicks);
        Assert.Contains("Fillet started again", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        await Click(store, 20, 10, snapping: false);
        Assert.Equal("b", store.State.Sketching!.Clicks.Single().Reference);
    }

    [Theory]
    [InlineData(SketchTool.Trim, 10, 0)]
    [InlineData(SketchTool.Extend, 19, 0)]
    public async Task Trim_and_extend_after_an_undo_work_on_the_sketch_as_it_now_is(SketchTool tool, double x, double y)
    {
        var store = await Sketching("line a (0, 0) (20, 0)\nline wall (30, -10) (30, 10)\nfix wall");
        await DrawLine(store, 10, -10, 10, 10); // crosses a at (10, 0)
        await Run(store, s => SketchCommands.Tool(s, tool));
        await Run(store, Commands.Undo);
        Assert.Null(store.State.Sketching!.Said); // nothing held, so nothing started again
        await Click(store, x, y);
        var text = Text(store.State);
        Assert.False(store.State.Sketching!.Said!.Problem, store.State.Sketching!.Said!.Text.ToString());
        Assert.Contains(tool == SketchTool.Trim ? "Trimmed" : "Extended", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("line1", text);

        await Run(store, Commands.Undo);
        Assert.Contains("line a (0, 0) (20, 0)", Text(store.State));
        await Run(store, Commands.Redo);
        Assert.Equal(text, Text(store.State));
    }

    /// <summary>Each drawing tool part-way through, its first click joined to a line's end, when an undo takes the line
    /// away: started again, said, and the next clicks draw on the sketch as it now is.</summary>
    [Theory]
    [InlineData(SketchTool.Line)]
    [InlineData(SketchTool.Rectangle)]
    [InlineData(SketchTool.Circle)]
    [InlineData(SketchTool.Arc)]
    [InlineData(SketchTool.TangentArc)]
    [InlineData(SketchTool.Polygon)]
    [InlineData(SketchTool.Slot)]
    [InlineData(SketchTool.RoundedRectangle)]
    [InlineData(SketchTool.ThreePointArc)]
    [InlineData(SketchTool.CentreRectangle)]
    public async Task A_drawing_tool_part_way_through_starts_again_when_what_its_click_joined_goes(SketchTool tool)
    {
        var store = await Sketching("");
        await DrawLine(store, 0, 0, 20, 0);
        await Run(store, s => SketchCommands.Tool(s, tool));
        await Click(store, 20, 0); // on line1's end
        Assert.Equal("line1.end", store.State.Sketching!.Clicks.Single().Reference);
        await Run(store, s => SketchCommands.SizeType(s, "3"));

        await Run(store, Commands.Undo);
        var m = store.State.Sketching!;
        Assert.Equal(tool, m.Tool);
        Assert.Empty(m.Clicks);
        Assert.Null(m.Size); // a size typed for the shape that was started goes with it
        Assert.Contains("started again", m.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Contains("line1", m.Said.Text.ToString(), StringComparison.Ordinal);
        Assert.Equal("", Text(store.State).Trim());

        // The tool goes on from scratch: a tangent arc needs an end to start from, and there's none; the rest start.
        await Click(store, 40, 40, snapping: false);
        Assert.Equal(tool == SketchTool.TangentArc ? 0 : 1, store.State.Sketching!.Clicks.Count);
    }

    [Fact]
    public async Task A_selection_and_a_dimension_being_typed_over_lose_only_what_has_gone()
    {
        var store = await Sketching("line a (0, 0) (20, 0)\nlength a = 20 mm");
        await DrawLine(store);
        await Run(store, s => SketchCommands.Selecting(s, s.Sketching!, ["a", "line1.end"]));
        await Run(store, Commands.Undo);
        Assert.Equal(["a"], store.State.Sketching!.Selected);
        Assert.Null(store.State.Sketching!.Said); // a selection isn't a tool's work: nothing to say

        // A point of a line that has gone, asked for as a dimension: never thrown, said.
        await Run(store, Commands.Redo);
        await Run(store, s => SketchCommands.Selecting(s, s.Sketching!, ["line1.end", "a.start"]));
        await Run(store, Commands.Undo);
        await Run(store, s => SketchCommands.Apply(s, store.Store.Registry, "distance"));
        Assert.DoesNotContain("line1", Text(store.State));
    }
}
