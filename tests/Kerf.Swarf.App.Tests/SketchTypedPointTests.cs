using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A shape's first point typed as an X and a Y before it's placed (pick by keys, piece D; the owner's ruling of 4 December
/// 2026): placed exactly there, and held there by two dimensions from the origin, with every drawing tool; and a line's
/// angle typed after its length, held by an angle dimension.
/// </summary>
public sealed class SketchTypedPointTests
{
    private static async Task<PumpedStore> Drawing(SketchTool tool, string drawing = "point o (0, 0)\nfix o")
    {
        var store = new PumpedStore();
        var node = SketchNodes.Create(drawing);
        store.Dispatch(_ => Commands.Opened(Graph.Of(node), "sketch.swarf"));
        store.Dispatch(s => SketchCommands.Enter(s, node.Id));
        store.Dispatch(s => SketchCommands.Tool(s, tool));
        await store.Settle();
        return store;
    }

    private static string Text(AppState s) => SketchText.Of(s.Graph, s.Graph.Nodes[0]).Text;

    // What the sketch warns of beyond what's still free: nothing held twice, nothing in conflict.
    private static IEnumerable<string> Warned(AppState s) =>
        s.ResultOf(s.Graph.Nodes[0].Id)!.Warnings.Select(w => w.ToString()!).Where(w => !w.StartsWith("Not fully constrained", StringComparison.Ordinal));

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

    private static async Task Enter(PumpedStore store, double x = 50, double y = 50)
    {
        store.Dispatch(s => SketchCommands.SizeApply(s, new Point2D(x, y), tolerance: 1, snapping: true));
        await store.Settle();
    }

    private static async Task TypeXY(PumpedStore store, string x, string y)
    {
        Type(store, x);
        store.Dispatch(SketchCommands.SizeTab);
        Type(store, y);
        await Enter(store);
    }

    // The clicks after the first that finish each tool's shape, well away from its first point and the origin.
    public static TheoryData<SketchTool> Tools() =>
    [
        SketchTool.Line, SketchTool.Rectangle, SketchTool.CentreRectangle, SketchTool.Circle, SketchTool.Arc, SketchTool.ThreePointArc,
        SketchTool.Ellipse, SketchTool.Point, SketchTool.Polygon, SketchTool.Slot, SketchTool.RoundedRectangle, SketchTool.Spline,
    ];

    private static Point2D[] Rest(SketchTool tool) => tool switch
    {
        SketchTool.Point => [],
        SketchTool.Arc => [new(22, 7), new(12, 17)],
        SketchTool.ThreePointArc => [new(32, 7), new(22, 14)],
        SketchTool.Ellipse => [new(32, 7), new(12, 12)],
        SketchTool.Slot => [new(32, 7), new(32, 12)],
        SketchTool.Spline => [new(20, 15), new(30, 7), new(30, 7)], // the last again finishes it
        SketchTool.Circle or SketchTool.Polygon => [new(22, 7)],
        _ => [new(40, 30)],
    };

    private static async Task Finish(PumpedStore store, SketchTool tool)
    {
        foreach (var p in Rest(tool))
        {
            await Click(store, p.X, p.Y);
        }

        store.Dispatch(SketchCommands.Escape); // a line chain ended
        await store.Settle();
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task Every_tools_first_point_typed_is_placed_exactly_and_held_by_two_dimensions_from_the_origin(SketchTool tool)
    {
        // The same shape clicked, for its freedom to compare with: typed, its first point is held, two fewer.
        var clicked = await Drawing(tool);
        await Click(clicked, 12, 7);
        await Finish(clicked, tool);
        var clickedFree = View(clicked.State).Solution.DegreesOfFreedom;

        var store = await Drawing(tool);
        if (tool == SketchTool.Polygon)
        {
            store.Dispatch(s => SketchCommands.SizeType(s, "")); // Tab opens the box empty
            store.Dispatch(SketchCommands.SizeTab); // its sides left as the bar has them
        }

        Assert.True(SketchCommands.StartsSize(store.State.Sketching!, "1"));
        Assert.Equal("X", SketchCommands.SizeField(store.State.Sketching!));
        var undos = store.State.History.Undo.Count;
        await TypeXY(store, "12", "7");
        Assert.Null(store.State.Sketching!.Size);
        await Finish(store, tool);

        var text = Text(store.State);
        Assert.Contains("hdistance origin ", text);
        Assert.Contains("vdistance origin ", text);
        Assert.Contains("= 12 mm", text);
        Assert.Contains("= 7 mm", text);
        var view = View(store.State);
        Assert.False(view.Failed);
        Assert.Empty(Warned(store.State));
        Assert.Equal(clickedFree - 2, view.Solution.DegreesOfFreedom);
        if (tool == SketchTool.RoundedRectangle)
        {
            // Its corner is no point of its own: its sides are where it is.
            var ends = view.Solution.Entities.OfType<SketchLine>().SelectMany(l => new[] { l.Start, l.End }).ToList();
            Assert.Equal(12, ends.Min(p => p.X), 9);
            Assert.Equal(7, ends.Min(p => p.Y), 9);
        }
        else
        {
            Assert.Contains(SketchCommands.Points(view), p => Math.Abs(p.At.X - 12) < 1e-9 && Math.Abs(p.At.Y - 7) < 1e-9);
        }

        Assert.Equal(undos + 1, store.State.History.Undo.Count); // the shape and what holds it, one undo step
        store.Dispatch(Commands.Undo);
        await store.Settle();
        Assert.DoesNotContain("hdistance", Text(store.State));
    }

    [Fact]
    public async Task Left_of_and_below_the_origin_is_held_by_how_far_on_the_side_drawn()
    {
        var store = await Drawing(SketchTool.Point);
        Assert.True(SketchCommands.StartsSize(store.State.Sketching!, "-"));
        Assert.True(SketchCommands.StartsSize(store.State.Sketching!, "−"));
        await TypeXY(store, "−20", "-1 in");
        var text = Text(store.State);
        Assert.Contains("hdistance origin point1 = 20 mm", text);
        Assert.Contains("vdistance origin point1 = 1 in", text);
        var point = Assert.IsType<SketchPoint>(View(store.State).Solution.Entity("point1"));
        Assert.Equal(-20, point.Position.X, 9);
        Assert.Equal(-25.4, point.Position.Y, 9);
    }

    [Fact]
    public async Task An_expression_is_held_as_typed_and_one_less_than_nothing_as_its_negative()
    {
        var store = await Drawing(SketchTool.Point);
        await TypeXY(store, "5 + 10", "5 - 20");
        var text = Text(store.State);
        Assert.Contains("hdistance origin point1 = 5 mm + 10 mm", text);
        Assert.Contains("vdistance origin point1 = −(5 mm − 20 mm)", text);
        var point = Assert.IsType<SketchPoint>(View(store.State).Solution.Entity("point1"));
        Assert.Equal(15, point.Position.X, 9);
        Assert.Equal(-15, point.Position.Y, 9);
    }

    [Fact]
    public async Task A_plain_nought_lines_the_point_up_with_the_origin_and_both_join_it()
    {
        var store = await Drawing(SketchTool.Point, "point o (5, 5)\nfix o"); // nothing drawn at the origin itself
        await TypeXY(store, "0", "8");
        Assert.Contains("vertical origin point1", Text(store.State));
        Assert.Contains("vdistance origin point1 = 8 mm", Text(store.State));
        Assert.DoesNotContain("hdistance", Text(store.State));

        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Circle));
        await TypeXY(store, "0", "0");
        await Click(store, 30, 30);
        Assert.Contains("coincident circle1.center origin", Text(store.State));
        Assert.Empty(Warned(store.State));
    }

    [Fact]
    public async Task An_expression_that_comes_to_nought_is_held_as_a_distance_of_nought_not_lined_up()
    {
        // Only a plain 0 lines the point up with the origin: what an expression names may change, and its dimension keeps it.
        var store = await Drawing(SketchTool.Point);
        await TypeXY(store, "5 - 5", "8");
        var text = Text(store.State);
        Assert.Contains("hdistance origin point1 = 5 mm − 5 mm", text);
        Assert.DoesNotContain("vertical", text);
        var point = Assert.IsType<SketchPoint>(View(store.State).Solution.Entity("point1"));
        Assert.Equal(0, point.Position.X, 9);
        Assert.Empty(Warned(store.State));
    }

    [Fact]
    public async Task Typed_exactly_onto_a_point_already_drawn_it_is_joined_there_and_said()
    {
        var store = await Drawing(SketchTool.Line, "point o (0, 0)\nfix o\nline a (12, 7) (30, 7)");
        await TypeXY(store, "12", "7");
        var click = store.State.Sketching!.Clicks[0];
        Assert.Equal("a.start", click.Reference);
        Assert.Null(click.Typed);
        Assert.Contains("Joined to a's start", store.State.Sketching!.Said!.Text.ToString());
        await Click(store, 20, 30);
        var text = Text(store.State);
        Assert.Contains("coincident a.start line1.start", text);
        Assert.DoesNotContain("hdistance", text); // the join holds it: two dimensions as well would hold it twice
        Assert.Empty(Warned(store.State));
    }

    [Fact]
    public async Task Typed_onto_a_point_the_solver_placed_on_a_slant_it_is_joined_within_its_closeness()
    {
        // The review's case: r.end solves to (8.660254037844387, 4.999999999999999), never exactly 5.
        var store = await Drawing(SketchTool.Line, "line r (0, 0) (8.66, 5)\ncoincident r.start origin\nlength r = 10 mm\nangle x-axis r = 30°");
        var end = Assert.IsType<SketchLine>(View(store.State).Solution.Entity("r")).End;
        Assert.NotEqual(5, end.Y);
        Assert.Equal(5, end.Y, 9);
        await TypeXY(store, "8.660254037844387", "5");
        Assert.Equal("r.end", store.State.Sketching!.Clicks[0].Reference);
        Assert.StartsWith("Joined to r's end", store.State.Sketching!.Said!.Text.ToString());

        // A hundred-thousandth off it is beyond the solver's closeness: held where typed, and said not to be joined.
        var off = await Drawing(SketchTool.Line, "line r (0, 0) (8.66, 5)\ncoincident r.start origin\nlength r = 10 mm\nangle x-axis r = 30°");
        await TypeXY(off, "8.66026", "5");
        Assert.Null(off.State.Sketching!.Clicks[0].Reference);
        Assert.StartsWith("Near r's end, not joined", off.State.Sketching!.Said!.Text.ToString());
    }

    [Theory]
    [InlineData(SketchTool.Slot)]
    [InlineData(SketchTool.RoundedRectangle)]
    public async Task A_slots_or_rounded_rectangles_first_point_on_a_drawn_point_is_still_held_by_its_dimensions(SketchTool tool)
    {
        // Its first point is no point of its own to join (a centre held by the slot's arc, a corner by the rectangle's sides).
        var store = await Drawing(tool, "point o (0, 0)\nfix o\nline a (12, 7) (30, 7)");
        await TypeXY(store, "12", "7");
        Assert.Null(store.State.Sketching!.Clicks[0].Reference);
        await Finish(store, tool);
        Assert.Contains("hdistance origin ", Text(store.State));
        Assert.Contains("vdistance origin ", Text(store.State));
    }

    [Fact]
    public async Task Typed_near_a_point_but_not_on_it_is_held_by_its_dimensions_unjoined()
    {
        // Within a click's reach of a.start (the tolerance is 1), but off it: typed, so meant, and held where typed.
        var store = await Drawing(SketchTool.Line, "point o (0, 0)\nfix o\nline a (12, 7) (30, 7)");
        await TypeXY(store, "12.05", "7");
        Assert.Null(store.State.Sketching!.Clicks[0].Reference);
        Assert.StartsWith("Near a's start, not joined: 0.05 mm from it", store.State.Sketching!.Said!.Text.ToString());
        await Click(store, 20, 30);
        var text = Text(store.State);
        Assert.Contains("hdistance origin line1.start = 12.05 mm", text);
        Assert.Contains("vdistance origin line1.start = 7 mm", text);
        Assert.DoesNotContain("coincident a.start", text);
        var line = Assert.IsType<SketchLine>(View(store.State).Solution.Entity("line1"));
        Assert.Equal(12.05, line.Start.X, 9);
    }

    [Fact]
    public async Task One_left_empty_comes_from_the_pointer_unheld_and_both_empty_is_said()
    {
        var store = await Drawing(SketchTool.Point);
        store.Dispatch(s => SketchCommands.SizeType(s, "")); // Tab opens the box empty
        store.Dispatch(SketchCommands.SizeTab); // X left to the pointer
        Assert.Equal("X at the pointer · Y", SketchCommands.SizeLabel(store.State.Sketching!));
        await Enter(store, 3, 4);
        Assert.Contains("Type the X", store.State.Sketching!.Size!.Problem);
        Assert.DoesNotContain("point1", Text(store.State)); // nothing drawn

        Type(store, "9");
        await Enter(store, 3, 4);
        var point = Assert.IsType<SketchPoint>(View(store.State).Solution.Entity("point1"));
        Assert.Equal((3.0, 9.0), (point.Position.X, point.Position.Y));
        Assert.DoesNotContain("hdistance", Text(store.State));
        Assert.Contains("vdistance origin point1 = 9 mm", Text(store.State));
    }

    [Fact]
    public async Task What_cant_be_read_is_said_and_nothing_is_drawn()
    {
        var store = await Drawing(SketchTool.Line);
        await TypeXY(store, "12", "nowhere");
        Assert.StartsWith("Y: \"nowhere\" can't be read", store.State.Sketching!.Size!.Problem);
        Assert.Empty(store.State.Sketching!.Clicks);
    }

    [Fact]
    public async Task The_preview_puts_the_point_where_typed_before_Enter()
    {
        var store = await Drawing(SketchTool.Circle);
        Type(store, "12");
        store.Dispatch(SketchCommands.SizeTab);
        Assert.Equal("X 12 · Y", SketchCommands.SizeLabel(store.State.Sketching!));
        Type(store, "7");
        Assert.Equal(new Point2D(12, 7), SketchCommands.SizedPoint(store.State, store.State.Sketching!, new Point2D(50, 50), snapping: true));
    }

    [Fact]
    public async Task Minus_starts_only_an_X_and_a_tangent_arc_takes_none()
    {
        var store = await Drawing(SketchTool.Line);
        await Click(store, 10, 10);
        Assert.False(SketchCommands.StartsSize(store.State.Sketching!, "-")); // a length isn't less than nothing

        var polygon = await Drawing(SketchTool.Polygon);
        Assert.Equal("Sides", SketchCommands.SizeField(polygon.State.Sketching!));
        Assert.False(SketchCommands.StartsSize(polygon.State.Sketching!, "-")); // − steps its sides

        var tangent = await Drawing(SketchTool.TangentArc);
        Assert.Null(SketchCommands.SizeField(tangent.State.Sketching!));
    }

    [Fact]
    public async Task A_polygons_sides_then_its_centre_typed()
    {
        var store = await Drawing(SketchTool.Polygon);
        Type(store, "5");
        store.Dispatch(SketchCommands.SizeTab);
        Assert.Equal("Sides 5 · X", SketchCommands.SizeLabel(store.State.Sketching!));
        await TypeXY(store, "12", "7");
        Assert.Equal(5, store.State.Sketching!.Sides);
        await Click(store, 22, 7);
        Assert.Equal(5, System.Text.RegularExpressions.Regex.Matches(Text(store.State), "^line ", System.Text.RegularExpressions.RegexOptions.Multiline).Count);
        Assert.Contains("hdistance origin circle1.center = 12 mm", Text(store.State));
    }

    [Fact]
    public async Task A_lines_angle_after_its_length_is_held_by_an_angle_from_the_sketchs_X_axis()
    {
        var store = await Drawing(SketchTool.Line);
        await Click(store, 10, 10);
        Type(store, "30");
        store.Dispatch(SketchCommands.SizeTab);
        Assert.Equal("Angle", SketchCommands.SizeField(store.State.Sketching!));
        Assert.Equal("Length 30 · Angle", SketchCommands.SizeLabel(store.State.Sketching!));
        Assert.Equal("°", SketchCommands.SizeUnit(store.State, store.State.Sketching! with { Size = store.State.Sketching!.Size! with { Text = "45" } }));
        Type(store, "-60");
        var undos = store.State.History.Undo.Count;
        await Enter(store, 0, 50); // the pointer's side counts for nothing: the angle says which way
        Assert.Equal(undos + 1, store.State.History.Undo.Count);

        var text = Text(store.State);
        Assert.Contains("length line1 = 30 mm", text);
        Assert.Contains("angle x-axis line1 = -60°", text);
        Assert.DoesNotContain("construction", text); // nothing drawn to measure it from
        var line = Assert.IsType<SketchLine>(View(store.State).Solution.Entity("line1"));
        // To the solver's own closeness for an angle at a slant (its residual in radians, times the length).
        Assert.Equal(10 + 30 * Math.Cos(-Math.PI / 3), line.End.X, 3);
        Assert.Equal(10 + 30 * Math.Sin(-Math.PI / 3), line.End.Y, 3);
        Assert.Empty(Warned(store.State));
        // The sketch's axis is no line of the drawing's: not drawn, nothing to grab or select; the graph's row and the
        // inspector name it in words.
        Assert.DoesNotContain(View(store.State).Entities, e => e.Id is "x-axis" or "y-axis");
        var angle = SketchNodes.NodesOf(store.State.Graph.Nodes[0]).Single(n => n.Operation == "dimension.angle");
        Assert.Equal("the sketch's X axis", NodeText.Argument(store.State.Graph, Kerf.Swarf.Core.Operations.Registry.Default, angle.Id, angle.Arguments["a"]));
        Assert.Equal("x-axis", NodeText.Argument(store.State.Graph, Kerf.Swarf.Core.Operations.Registry.Default, angle.Id, angle.Arguments["a"], nameBefore: true));
    }

    [Theory]
    [InlineData("0", 1, 0)]
    [InlineData("90", 0, 1)]
    [InlineData("180", -1, 0)]
    [InlineData("270", 0, -1)]
    [InlineData("-90", 0, -1)]
    public async Task A_lines_angle_square_to_the_axes_solves_exactly_and_holds_two_freedoms(string angle, int dx, int dy)
    {
        var clicked = await Drawing(SketchTool.Line);
        await Click(clicked, 10, 10);
        await Click(clicked, 30, 25);
        var free = View(clicked.State).Solution.DegreesOfFreedom;

        var store = await Drawing(SketchTool.Line);
        await Click(store, 10, 10);
        Type(store, "20");
        store.Dispatch(SketchCommands.SizeTab);
        Type(store, angle);
        await Enter(store, 30, 25);
        Assert.Contains($"angle x-axis line1 = {angle}°", Text(store.State));
        var line = Assert.IsType<SketchLine>(View(store.State).Solution.Entity("line1"));
        Assert.Equal(10 + 20 * dx, line.End.X, 9);
        Assert.Equal(10 + 20 * dy, line.End.Y, 9);
        Assert.Empty(Warned(store.State));
        Assert.Equal(free - 2, View(store.State).Solution.DegreesOfFreedom);
    }

    [Fact]
    public async Task An_angle_that_isnt_one_is_said()
    {
        var store = await Drawing(SketchTool.Line);
        await Click(store, 10, 10);
        Type(store, "30");
        store.Dispatch(SketchCommands.SizeTab);
        Type(store, "5 mm");
        await Enter(store);
        Assert.StartsWith("Angle: \"5 mm\" can't be read", store.State.Sketching!.Size!.Problem);
    }
}
