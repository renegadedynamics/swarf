using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Sizes typed while drawing (C20): a line's length, a rectangle's width then height, a circle's diameter, an arc's
/// radius, typed as the shape is drawn; Enter places it at that size, towards the pointer, with the dimension that holds
/// it, its value as typed, so what was typed stays true.
/// </summary>
public sealed class SketchSizeTests
{
    private static async Task<PumpedStore> Drawing(SketchTool tool, string drawing = "point origin (0, 0)\nfix origin")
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

    private static SketchView View(AppState s) => SketchView.Of(s, s.Graph.Nodes[0].Id)!;

    private static void Type(PumpedStore store, string text)
    {
        foreach (var c in text)
        {
            store.Dispatch(s => SketchCommands.SizeType(s, c.ToString()));
        }
    }

    private static async Task Click(PumpedStore store, double x, double y)
    {
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, y), tolerance: 1, snapping: true, adding: false));
        await store.Settle();
    }

    private static async Task Enter(PumpedStore store, double x, double y)
    {
        store.Dispatch(s => SketchCommands.SizeApply(s, new Point2D(x, y), tolerance: 1, snapping: true));
        await store.Settle();
    }

    [Fact]
    public async Task A_lines_length_typed_places_its_end_towards_the_pointer_and_a_dimension_holds_it()
    {
        var store = await Drawing(SketchTool.Line);
        await Click(store, 0.2, 0.1); // the origin
        Assert.Equal("Length", SketchCommands.SizeField(store.State.Sketching!));
        Assert.True(SketchCommands.StartsSize(store.State.Sketching!, "2"));
        Assert.False(SketchCommands.StartsSize(store.State.Sketching!, "l")); // a letter is still a tool
        Type(store, "25");
        var pointer = new Point2D(10, 10);
        // The preview at that size, towards the pointer, before Enter.
        Assert.Equal(25 / Math.Sqrt(2), SketchCommands.SizedPoint(store.State, store.State.Sketching!, pointer, snapping: true)!.Value.X, 9);

        var undos = store.State.History.Undo.Count;
        await Enter(store, pointer.X, pointer.Y);
        Assert.Equal(undos + 1, store.State.History.Undo.Count); // the line and its dimension, one undo step
        Assert.Contains("length line1 = 25 mm", Text(store.State));
        var line = Assert.IsType<SketchLine>(View(store.State).Solution.Entity("line1"));
        Assert.Equal(25, Math.Sqrt(Math.Pow(line.End.X - line.Start.X, 2) + Math.Pow(line.End.Y - line.Start.Y, 2)), 6);
        Assert.Null(store.State.Sketching!.Size);
        Assert.Single(store.State.Sketching.Clicks); // the chain carries on from its end
    }

    /// <summary>A length typed that's smaller than the pointer's few pixels of tolerance (the view zoomed out) is still a
    /// line of that length: it was typed, so it's never taken for the same point clicked twice, which ends the chain.</summary>
    [Fact]
    public async Task A_length_typed_smaller_than_the_snapping_tolerance_is_still_drawn()
    {
        var store = await Drawing(SketchTool.Line);
        await Click(store, 0.2, 0.1);
        Type(store, "3");
        store.Dispatch(s => SketchCommands.SizeApply(s, new Point2D(50, 0), tolerance: 60, snapping: true));
        await store.Settle();
        Assert.Contains("length line1 = 3 mm", Text(store.State));
    }

    [Fact]
    public async Task A_nearly_level_line_typed_is_made_level_as_a_click_would_be()
    {
        var store = await Drawing(SketchTool.Line);
        await Click(store, 0, 0);
        Type(store, "30");
        await Enter(store, 20, 0.5);
        Assert.Contains("horizontal line1", Text(store.State));
        var line = Assert.IsType<SketchLine>(View(store.State).Solution.Entity("line1"));
        Assert.Equal(30, line.End.X, 6);
    }

    [Fact]
    public async Task A_rectangles_width_then_height_with_Tab_and_both_are_held()
    {
        var store = await Drawing(SketchTool.Rectangle);
        await Click(store, 0, 0);
        Type(store, "40");
        store.Dispatch(SketchCommands.SizeTab);
        Assert.Equal("Width 40 · Height", SketchCommands.SizeLabel(store.State.Sketching!));
        Type(store, "1 in");
        await Enter(store, -5, 5); // up and to the left
        var text = Text(store.State);
        Assert.Contains("length line1 = 40 mm", text);
        Assert.Contains("length line2 = 1 in", text);
        var bounds = View(store.State).Solution.Entities.OfType<SketchLine>().SelectMany(l => new[] { l.Start, l.End }).ToList();
        Assert.Equal(-40, bounds.Min(p => p.X), 6);
        Assert.Equal(25.4, bounds.Max(p => p.Y), 6);
    }

    [Fact]
    public async Task A_rectangles_width_alone_takes_its_height_from_the_pointer()
    {
        var store = await Drawing(SketchTool.Rectangle);
        await Click(store, 0, 0);
        Type(store, "40");
        await Enter(store, 10, 15);
        var text = Text(store.State);
        Assert.Contains("length line1 = 40 mm", text);
        Assert.DoesNotContain("length line2", text);
    }

    [Fact]
    public async Task A_circles_diameter_and_an_arcs_radius()
    {
        var store = await Drawing(SketchTool.Circle);
        await Click(store, 0, 0);
        Assert.Equal("Diameter", SketchCommands.SizeField(store.State.Sketching!));
        Type(store, "12");
        await Enter(store, 5, 0);
        Assert.Contains("diameter circle1 = 12 mm", Text(store.State));
        Assert.Equal(6, Assert.IsType<SketchCircle>(View(store.State).Solution.Entity("circle1")).Radius, 6);

        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Arc));
        await Click(store, 30, 0);
        Assert.Equal("Radius", SketchCommands.SizeField(store.State.Sketching!));
        Type(store, "5");
        await Enter(store, 40, 0); // the start, 5 mm towards the pointer
        Assert.Equal(2, store.State.Sketching!.Clicks.Count);
        Assert.DoesNotContain("arc arc1", Text(store.State)); // waits for its end
        await Click(store, 30, 5);
        Assert.Contains("radius arc1 = 5 mm", Text(store.State));
        Assert.Equal(5, Assert.IsType<SketchArc>(View(store.State).Solution.Entity("arc1")).Radius, 6);
    }

    [Fact]
    public async Task What_cant_be_read_is_said_and_Esc_lets_go_of_the_size_then_the_shape()
    {
        var store = await Drawing(SketchTool.Line);
        await Click(store, 0, 0);
        var text = Text(store.State);
        Type(store, "2x");
        await Enter(store, 10, 0);
        Assert.StartsWith("Length: \"2x\" can't be read:", store.State.Sketching!.Size!.Problem);
        Assert.Equal(text, Text(store.State));
        Type(store, "0"); // typing again takes the problem away
        Assert.Null(store.State.Sketching!.Size!.Problem);

        store.Dispatch(SketchCommands.Escape);
        Assert.Null(store.State.Sketching!.Size);
        Assert.Single(store.State.Sketching.Clicks); // the shape is still being drawn
        store.Dispatch(SketchCommands.Escape);
        Assert.Empty(store.State.Sketching!.Clicks);

        // Nothing, or less, isn't a size.
        await Click(store, 0, 0);
        Type(store, "0");
        await Enter(store, 10, 0);
        Assert.Equal("Length must be more than nothing: 0 isn't.", store.State.Sketching!.Size!.Problem);
    }

    [Fact]
    public async Task A_size_can_be_a_numbers_name_and_its_dimension_refers_to_it()
    {
        var store = new PumpedStore();
        var width = Node.Create("value.number", 1, ("value", Literal.Number(30, NumberUnit.Millimetre))).WithName("width");
        var node = SketchNodes.Create("point origin (0, 0)\nfix origin");
        store.Dispatch(_ => Commands.Opened(Graph.Of(width, node), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
        await store.Settle();
        await Click(store, 0, 0);
        Type(store, "1"); // a size starts on a figure; then letters are part of it
        store.Dispatch(SketchCommands.SizeBack);
        Assert.Null(store.State.Sketching!.Size);
        store.Dispatch(s => s with { Sketching = s.Sketching! with { Size = new SketchSize("width", []) } });
        await Enter(store, 10, 0);
        var dimension = SketchNodes.NodesOf(store.State.Graph.Nodes[1])[^1];
        Assert.Equal(width.Id, Assert.IsType<NodeReference>(dimension.Arguments["value"]).Node);
    }
}
