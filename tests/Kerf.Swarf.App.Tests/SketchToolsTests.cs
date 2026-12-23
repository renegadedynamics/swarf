using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The sketch tools every rival has (C20, 20 November 2026): a three-point arc, a rectangle from its centre, a polygon of
/// any number of sides, a fillet, mirror, trim and extend. For each: the geometry it makes (worked by hand), what it
/// leaves holding it (the sketch's freedoms before and after, never held twice), what it does to the constraints and
/// dimensions already there, one undo step, and its refusals.
/// </summary>
public sealed class SketchToolsTests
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

    // Nothing held twice, no warning, solved.
    private static void Clean(AppState s)
    {
        var view = View(s);
        Assert.DoesNotContain("Not solved", view.State, StringComparison.Ordinal);
        Assert.True(view.Solution.Diagnostics.Length == 0, string.Join("\n", view.Solution.Diagnostics.Select(i => $"{i.Code.Value}: {i.Message}")));
    }

    private static async Task Click(PumpedStore store, double x, double y, bool snapping = true)
    {
        store.Dispatch(s => SketchCommands.Click(s, new Point2D(x, y), tolerance: 1, snapping, adding: false));
        await store.Settle();
    }

    private static async Task Type(PumpedStore store, string text, double x, double y)
    {
        store.Dispatch(s => SketchCommands.SizeType(s, text));
        store.Dispatch(s => SketchCommands.SizeApply(s, new Point2D(x, y), 1, snapping: true));
        await store.Settle();
    }

    private static async Task Undo(PumpedStore store)
    {
        store.Dispatch(Commands.Undo);
        await store.Settle();
    }

    // ----- A three-point arc

    [Fact]
    public async Task A_three_point_arc_runs_from_its_start_to_its_end_through_the_third_point()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.ThreePointArc));
        await Click(store, 0, 0, snapping: false);
        await Click(store, 20, 0, snapping: false);
        await Click(store, 10, 0, snapping: false); // in line with the ends: no arc, the click waits
        Assert.Equal(2, store.State.Sketching!.Clicks.Count);
        await Click(store, 10, 10, snapping: false); // over the top: centre (10, 0), radius 10, counter-clockwise from (20, 0)
        Assert.Contains("arc arc1 (10, 0) (20, 0) (0, 0)", Text(store.State));
        Assert.Equal(5, Free(store.State));
        Clean(store.State);

        await Undo(store);
        Assert.DoesNotContain("arc1", Text(store.State));
    }

    [Fact]
    public async Task A_three_point_arc_below_its_chord_turns_the_other_way_and_its_typed_radius_holds()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.ThreePointArc));
        await Click(store, 0, 0, snapping: false);
        await Click(store, 20, 0, snapping: false);
        await Type(store, "5", 10, -3); // less than half the chord: refused, beside the pointer
        Assert.Contains("at least half", store.State.Sketching!.Size!.Problem, StringComparison.Ordinal);
        store.Dispatch(s => SketchCommands.SizeDrop(s));
        await Type(store, "10", 10, -3); // below the chord: counter-clockwise from (0, 0) to (20, 0), through (10, -10)
        var text = Text(store.State);
        Assert.Contains("arc arc1 (10, 0) (0, 0) (20, 0)", text);
        Assert.Contains("radius arc1 = 10", text);
        Assert.Equal(4, Free(store.State));
        Clean(store.State);
    }

    [Fact]
    public async Task A_three_point_arcs_radius_too_large_for_its_ends_is_said_beside_the_pointer()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.ThreePointArc));
        await Click(store, 0, 0, snapping: false);
        await Click(store, 20, 0, snapping: false);
        // 3000 over a chord of 20: its middle 20²/(8 × 3000) ≈ 0.017 off the chord, in line with the ends as a click is checked.
        await Type(store, "3000", 10, 3);
        var m = store.State.Sketching!;
        Assert.Contains("too large for ends 20 mm apart", m.Size!.Problem, StringComparison.Ordinal);
        Assert.Equal(2, m.Clicks.Count);
        Assert.Empty(m.Held); // the size typed isn't kept to hold an arc drawn later
        Assert.Equal("", Text(store.State).Trim());

        store.Dispatch(s => SketchCommands.SizeDrop(s));
        await Type(store, "2000", 10, 3); // 100 times the chord: drawn
        Assert.Contains("radius arc1 = 2000", Text(store.State));
        Clean(store.State);
    }

    // ----- A rectangle from its centre

    [Fact]
    public async Task A_centre_rectangle_is_held_symmetric_about_its_centre_so_its_sizes_keep_it_centred()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.CentreRectangle));
        await Click(store, 0.2, 0.1); // snaps to the origin
        store.Dispatch(s => SketchCommands.SizeType(s, "30"));
        store.Dispatch(SketchCommands.SizeTab);
        store.Dispatch(s => SketchCommands.SizeType(s, "10"));
        store.Dispatch(s => SketchCommands.SizeApply(s, new Point2D(20, 20), 1, snapping: true));
        await store.Settle();
        var text = Text(store.State);
        Assert.Contains("line line1 (-15, -5) (15, -5)", text);
        Assert.Contains("point point1 (0, 0) construction", text);
        Assert.Contains("coincident point1 origin", text);
        Assert.Contains("symmetric line1.start line3.start about point1", text);
        Assert.Contains("length line1 = 30", text);
        Assert.Contains("length line2 = 10", text);
        Assert.Equal(0, Free(store.State));
        Clean(store.State);
        Assert.Equal(300, ((SketchValue)store.State.ResultOf(store.State.Graph.Nodes[0].Id)!).Sketch.Area, 6);

        await Undo(store);
        Assert.Equal("", Text(store.State).Trim());
    }

    [Fact]
    public async Task A_centre_rectangle_clicked_has_four_freedoms_where_it_is_and_its_size()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.CentreRectangle));
        await Click(store, 10, 10, snapping: false);
        await Click(store, 14, 13, snapping: false);
        Assert.Contains("line line1 (6, 7) (14, 7)", Text(store.State));
        Assert.Equal(4, Free(store.State));
        Clean(store.State);
    }

    // ----- A polygon of any number of sides

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(8)]
    public async Task A_polygon_of_any_number_of_sides_is_regular_and_held_so_in_its_circle_or_round_it(int sides)
    {
        foreach (var round in new[] { false, true })
        {
            var store = await Sketching("");
            store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Polygon));
            await Type(store, sides.ToString(System.Globalization.CultureInfo.InvariantCulture), 0, 0); // typed before the centre
            Assert.Equal(sides, store.State.Sketching!.Sides);
            store.Dispatch(s => SketchCommands.Circumscribe(s, round));
            await Click(store, 50, 50, snapping: false);
            await Click(store, 60, 50, snapping: false);
            var view = View(store.State);
            var lines = view.Solution.Entities.OfType<Kerf.Sketching.SketchLine>().ToList();
            Assert.Equal(sides, lines.Count);
            // Regular: every side the same, every corner the same distance from the centre.
            var side = 2 * (round ? 10 / Math.Cos(Math.PI / sides) : 10) * Math.Sin(Math.PI / sides);
            // (Its size is free, so it settles within the thousandth of a millimetre its corners are written to.)
            var first = Distance(lines[0].Start, lines[0].End);
            Assert.Equal(side, first, 2);
            Assert.All(lines, l => Assert.Equal(first, Distance(l.Start, l.End), 6));
            // Where it is (2), how big (1) and which way round (1): nothing else free, nothing held twice.
            Assert.Equal(4, view.Solution.DegreesOfFreedom);
            Clean(store.State);
            Assert.Equal(round ? 2 : 1, view.Solution.Entities.OfType<Kerf.Sketching.SketchCircle>().Count());
        }
    }

    [Fact]
    public async Task A_polygons_sides_step_within_bounds_and_its_typed_diameter_is_held()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Polygon));
        store.Dispatch(s => SketchCommands.StepSides(s, -5));
        Assert.Equal(3, store.State.Sketching!.Sides);
        store.Dispatch(s => SketchCommands.Sides(s, 100));
        Assert.Equal(64, store.State.Sketching!.Sides);
        await Type(store, "2.5", 0, 0);
        Assert.Contains("whole number", store.State.Sketching!.Size!.Problem, StringComparison.Ordinal);
        store.Dispatch(s => SketchCommands.SizeDrop(s));
        store.Dispatch(s => SketchCommands.Sides(s, 6));
        store.Dispatch(s => SketchCommands.Circumscribe(s, true));
        await Click(store, 0, 0, snapping: false);
        await Type(store, "13", 10, 0); // a nut 13 mm across the flats
        var text = Text(store.State);
        Assert.Contains("diameter circle2 = 13", text);
        Assert.Equal(3, Free(store.State));
        Clean(store.State);
        var flats = View(store.State).Solution.Entities.OfType<Kerf.Sketching.SketchCircle>().Single(c => c.Id == "circle2");
        Assert.Equal(6.5, flats.Radius, 6);
    }

    /// <summary>Polygons of many sides, odd and even, round their circle and in it, sized by a typed diameter: the corners'
    /// circle worked by hand, R = d/2 across the corners, R = (d/2)/cos(π/n) across the flats, each side 2R·sin(π/n).</summary>
    [Theory]
    [InlineData(17, false)]
    [InlineData(17, true)]
    [InlineData(64, false)]
    [InlineData(64, true)]
    public async Task A_polygon_of_many_sides_is_regular_at_its_typed_size(int sides, bool round)
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Polygon));
        store.Dispatch(s => SketchCommands.Sides(s, sides));
        store.Dispatch(s => SketchCommands.Circumscribe(s, round));
        await Click(store, 0, 0, snapping: false);
        await Type(store, "40", 30, 0);
        var view = View(store.State);
        var lines = view.Solution.Entities.OfType<Kerf.Sketching.SketchLine>().ToList();
        Assert.Equal(sides, lines.Count);
        // 17 across the corners: R = 20. Across the flats: 20/cos(π/17) = 20/0.982973 = 20.3464. 64: 20/0.998795 = 20.0241.
        var r = round ? 20 / Math.Cos(Math.PI / sides) : 20;
        Assert.Equal(round ? (sides == 17 ? 20.3464 : 20.0241) : 20, r, 4);
        // Within the thousandth of a millimetre the drawing is written to.
        Assert.All(lines, l => Assert.Equal(r, Distance(l.Start, new Point2D(0, 0)), 1e-3));
        Assert.All(lines, l => Assert.Equal(2 * r * Math.Sin(Math.PI / sides), Distance(l.Start, l.End), 1e-3));
        if (round)
        {
            // Each side touches the circle of the flats: its middle 20 from the centre.
            Assert.All(lines, l => Assert.Equal(20, Distance(new Point2D((l.Start.X + l.End.X) / 2, (l.Start.Y + l.End.Y) / 2), new Point2D(0, 0)), 1e-3));
        }

        Assert.Equal(3, view.Solution.DegreesOfFreedom); // where it is (2) and which way round (1); its size held
        Clean(store.State);
    }

    /// <summary>Each tool's change is one undo step, and redo makes it again, exactly.</summary>
    [Fact]
    public async Task Each_tools_change_is_one_undo_step_and_redo_makes_it_again()
    {
        var cases = new (string Drawing, Func<PumpedStore, Task> Act)[]
        {
            ("", async st => { st.Dispatch(s => SketchCommands.Tool(s, SketchTool.ThreePointArc)); await Click(st, 0, 0, false); await Click(st, 20, 0, false); await Click(st, 10, 10, false); }),
            ("", async st => { st.Dispatch(s => SketchCommands.Tool(s, SketchTool.CentreRectangle)); await Click(st, 10, 10, false); await Click(st, 14, 13, false); }),
            ("", async st => { st.Dispatch(s => SketchCommands.Tool(s, SketchTool.Polygon)); await Click(st, 0, 0, false); await Click(st, 10, 0, false); }),
            (Core.Sketching.Drawing.Rectangle, async st => { st.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet)); await Click(st, 40, 0); await Type(st, "5", 38, 2); }),
            (ToMirror, async st => { st.Dispatch(s => SketchCommands.Tool(SketchCommands.Selecting(s, s.Sketching!, ["a", "c"]), SketchTool.Mirror)); await Click(st, 0, 15); }),
            ("line h (0, 0) (40, 0)\nline v (30, -10) (30, 10)\nfix v", async st => { st.Dispatch(s => SketchCommands.Tool(s, SketchTool.Trim)); await Click(st, 35, 0); }),
            ("line a (0, 0) (10, 0)\nline wall (30, -10) (30, 10)\nfix wall", async st => { st.Dispatch(s => SketchCommands.Tool(s, SketchTool.Extend)); await Click(st, 9, 0); }),
        };
        foreach (var (drawing, act) in cases)
        {
            var store = await Sketching(drawing);
            var before = Text(store.State);
            await act(store);
            var after = Text(store.State);
            Assert.NotEqual(before, after);
            await Undo(store);
            Assert.Equal(before, Text(store.State));
            store.Dispatch(Commands.Redo);
            await store.Settle();
            Assert.Equal(after, Text(store.State));
            Clean(store.State);
        }
    }

    // ----- Fillet

    [Fact]
    public async Task A_fillet_rounds_a_corner_keeping_the_sketch_as_held_as_it_was()
    {
        var store = await Sketching(Core.Sketching.Drawing.Rectangle); // fully held: 40 × 20 from the origin
        Assert.Equal(0, Free(store.State));
        var before = Text(store.State);
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(store, 40.2, 0.1); // the corner where bottom and right meet
        Assert.Equal(["bottom", "right"], store.State.Sketching!.Chosen);
        await Type(store, "5", 38, 2);
        var text = Text(store.State);
        Assert.Contains("arc arc1 (35, 5) (35, 0) (40, 5)", text);
        Assert.Contains("line bottom (0, 0) (35, 0)", text);
        Assert.Contains("line right (40, 5) (40, 20)", text);
        Assert.Contains("tangent bottom arc1", text);
        Assert.Contains("tangent right arc1", text);
        Assert.Contains("radius arc1 = 5", text);
        Assert.DoesNotContain("coincident bottom.end right.start", text);
        // bottom's length meant all of it: kept on bottom as it was, construction, which still measures 40.
        Assert.Contains("line bottom_as_was (0, 0) (40, 0) construction", text);
        Assert.Contains("length bottom_as_was = 40", text);
        Assert.Equal(0, Free(store.State));
        Clean(store.State);
        Assert.Equal(800 - (25 - Math.PI * 25 / 4), ((SketchValue)store.State.ResultOf(store.State.Graph.Nodes[0].Id)!).Sketch.Area, 4);
        // What moved onto what the fillet added waits in the banner, by what it held, until it's dismissed.
        Assert.Contains("what held the whole of bottom now holds bottom_as_was, a construction line that is bottom as it was: Length: bottom = 40 mm",
                        store.State.Sketching!.Said!.Lost!.Text, StringComparison.Ordinal);

        await Undo(store);
        Assert.Equal(before, Text(store.State));
    }

    [Fact]
    public async Task A_dimension_to_the_corner_stays_on_a_construction_point_where_the_lines_meet()
    {
        // An L of two lines, its ends fixed, its corner held 20 across from a fixed point: one freedom left, the corner's
        // height.
        var store = await Sketching("""
            line a (0, 0) (40, 0)
            line b (40, 0) (40, 20)
            coincident a.end b.start
            fix a.start
            fix b.end
            point p (60, 0)
            fix p
            hdistance a.end p = 20 mm
            """);
        Assert.Equal(1, Free(store.State));
        Clean(store.State);
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(store, 20, 0.1, snapping: false); // a line, then the other
        await Click(store, 40, 10, snapping: false);
        Assert.Equal(["a", "b"], store.State.Sketching!.Chosen);
        await Click(store, 44, 0, snapping: false); // 4 from the corner, at a right angle: radius 4
        var text = Text(store.State);
        Assert.True(text.Contains("radius arc1 = 4", StringComparison.Ordinal), store.State.Sketching!.Said?.Text + "\n" + text);
        // The dimension to the corner, which has gone, is on a construction point where the lines' extensions meet.
        Assert.Contains("point a_b_corner (40, 0) construction", text);
        Assert.Contains("hdistance a_b_corner p = 20", text);
        Assert.Contains("on a_b_corner a", text);
        Assert.Contains("on a_b_corner b", text);
        Assert.Equal(1, Free(store.State));
        Clean(store.State);
        Assert.Contains("a_b_corner, a construction point where a and b met: Horizontal distance: a.end and p = 20 mm", store.State.Sketching!.Said!.Lost!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_dimension_to_a_corner_whose_line_keeps_its_length_goes_to_that_lines_corner_end()
    {
        var store = await Sketching(Core.Sketching.Drawing.Rectangle.Replace("fix bottom.start", "point p (-20, 0)\nfix p\nhdistance p bottom.end = 60 mm\nvdistance p bottom.start = 0 mm", StringComparison.Ordinal));
        Assert.Equal(0, Free(store.State));
        Clean(store.State);
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(store, 40, 0);
        await Type(store, "5", 38, 2);
        var text = Text(store.State);
        Assert.Contains("hdistance p bottom_as_was.end = 60", text);
        Assert.Equal(0, Free(store.State));
        Clean(store.State);
    }

    [Fact]
    public async Task A_fillet_too_big_for_its_corner_or_off_a_corner_is_refused_saying_why()
    {
        var store = await Sketching(Core.Sketching.Drawing.Rectangle);
        var before = Text(store.State);
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(store, 20, 10, snapping: false); // nothing there
        Assert.True(store.State.Sketching!.Said!.Problem);
        await Click(store, 40, 0);
        await Type(store, "25", 38, 2); // right is only 20 long
        Assert.True(store.State.Sketching!.Said!.Problem);
        Assert.Contains("doesn't fit", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Equal(before, Text(store.State));
    }

    [Fact]
    public async Task A_fillet_too_big_says_a_figure_under_which_every_radius_fits()
    {
        // A 60° corner whose shorter line reaches 7: the largest radius that fits is 7 tan 30° = 4.04145188 mm, which to its
        // nearest is "4.0415". Said so, 4.04149 reads as under it and is refused; the figure is cut down, "4.0414", and a
        // radius just under the figure said is never refused as not fitting.
        const string corner = """
            line a (0, 0) (7, 0)
            line b (0, 0) (5, 8.660254037844386)
            coincident a.start b.start
            """;
        var store = await Sketching(corner);
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(store, 0, 0);
        Assert.Equal(["a", "b"], store.State.Sketching!.Chosen);
        await Type(store, "5", 2, 1);
        var said = store.State.Sketching!.Said!;
        Assert.True(said.Problem, said.Text.ToString());
        var figure = System.Text.RegularExpressions.Regex.Match(said.Text.ToString(), @"so a radius under ([0-9.]+) mm fits\.").Groups[1].Value;
        Assert.Equal("4.0414", figure);
        Assert.True(double.Parse(figure, System.Globalization.CultureInfo.InvariantCulture) <= 7 * Math.Tan(Math.PI / 6), said.Text.ToString());

        // A radius a hair under the figure said is within what the corner's lines reach: never refused as not fitting.
        // (So near the limit the line left is a ten-thousandth long, and the sketch may not solve: said as such, a
        // different refusal, never "doesn't fit".)
        var under = (double.Parse(figure, System.Globalization.CultureInfo.InvariantCulture) - 0.00001).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var again = await Sketching(corner);
        again.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(again, 0, 0);
        await Type(again, under, 2, 1);
        Assert.DoesNotContain("doesn't fit this corner", again.State.Sketching?.Said?.Text.ToString() ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void A_limit_is_said_cut_down_in_inches_too()
    {
        // 0.15916 in to its nearest is "0.1592 in", over itself; a limit is said "0.1591 in", as in millimetres.
        var inches = new Core.Values.Settings(Core.Values.NumberUnit.Inch);
        Assert.StartsWith("0.1592", inches.ShowLength(25.4 * 0.15916), StringComparison.Ordinal);
        Assert.StartsWith("0.1591", inches.ShowLengthUnder(25.4 * 0.15916), StringComparison.Ordinal);
        Assert.StartsWith("4.0414", Core.Values.Settings.Default.ShowLengthUnder(7 * Math.Tan(Math.PI / 6)), StringComparison.Ordinal);
    }

    // Each corner clicked with Fillet and its radius typed, one after another: every corner rounded, the sketch as held as
    // it was (the radii held by their dimensions), nothing held twice and no warning. What each fillet adds at a corner it
    // rounded (a construction point, the line as it was, as construction) doesn't count as a line ending at the next.
    private static async Task FilletEach(PumpedStore store, IEnumerable<Point2D> corners, string radius = "3")
    {
        var free = Free(store.State);
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet));
        var arcs = 0;
        foreach (var corner in corners)
        {
            await Click(store, corner.X, corner.Y);
            Assert.True(store.State.Sketching!.Chosen.Count == 2, $"The corner at {corner} wasn't chosen: {store.State.Sketching!.Said?.Text}");
            await Type(store, radius, corner.X, corner.Y);
            var said = store.State.Sketching!.Said!;
            Assert.False(said.Problem, said.Text.ToString());
            Assert.Equal(++arcs, View(store.State).Solution.Entities.OfType<Kerf.Sketching.SketchArc>().Count());
            Assert.Equal(free, Free(store.State));
            Clean(store.State);
        }
    }

    [Fact]
    public async Task Every_corner_of_the_starter_rectangle_is_filleted_by_clicking_it()
    {
        var store = await Sketching(Core.Sketching.Starters.Rectangle()); // 40 × 20 about the origin, fully held
        Assert.Equal(0, Free(store.State));
        await FilletEach(store, [new(20, -10), new(20, 10), new(-20, 10), new(-20, -10)]);
        Assert.Equal(0, Free(store.State));
    }

    [Fact]
    public async Task Every_corner_of_a_centre_rectangle_is_filleted_by_clicking_it()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.CentreRectangle));
        await Click(store, 0.2, 0.1); // the origin
        store.Dispatch(s => SketchCommands.SizeType(s, "30"));
        store.Dispatch(SketchCommands.SizeTab);
        store.Dispatch(s => SketchCommands.SizeType(s, "10"));
        store.Dispatch(s => SketchCommands.SizeApply(s, new Point2D(20, 20), 1, snapping: true));
        await store.Settle();
        Assert.Equal(0, Free(store.State));
        await FilletEach(store, [new(-15, -5), new(15, -5), new(15, 5), new(-15, 5)], "2");
    }

    [Fact]
    public async Task Every_corner_of_the_starter_hexagon_is_filleted_by_clicking_it()
    {
        var store = await Sketching(Core.Sketching.Starters.Polygon(6)); // corners 20 from the origin, the bottom side level
        Assert.Equal(0, Free(store.State));
        // The corners at −120°, −60°, 0°, 60°, 120° and 180° round the origin.
        await FilletEach(store, Enumerable.Range(0, 6).Select(k => (-120 + 60 * k) * Math.PI / 180).Select(a => new Point2D(20 * Math.Cos(a), 20 * Math.Sin(a))));
    }

    [Fact]
    public async Task A_corner_where_three_lines_end_is_refused_in_words_that_read()
    {
        var store = await Sketching("line a (0, 0) (10, 0)\nline b (0, 0) (0, 10)\nline c (0, 0) (10, 10)");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(store, 0, 0);
        var said = store.State.Sketching!.Said!;
        Assert.True(said.Problem);
        Assert.Contains("three lines end here: a, b and c", said.Text.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("a line, a line", said.Text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_corner_already_rounded_says_to_change_its_fillets_radius_instead()
    {
        var store = await Sketching(Core.Sketching.Drawing.Rectangle);
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(store, 40, 0);
        await Type(store, "5", 38, 2);
        var text = Text(store.State);
        foreach (var (x, y) in new[] { (40.0, 0.0), (38.536, 1.464) }) // where the corner was, and on the arc (its middle, 5 from (35, 5))
        {
            await Click(store, x, y);
            Assert.True(store.State.Sketching!.Said!.Problem);
            Assert.Contains("already rounded, by arc1", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
            Assert.Contains("change arc1's radius", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        }

        await Click(store, 20, 0); // its two lines, one then the other
        await Click(store, 40, 12);
        Assert.Contains("already rounded, by arc1", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Empty(store.State.Sketching!.Chosen);
        Assert.Equal(text, Text(store.State));
    }

    [Fact]
    public async Task A_corner_joined_by_on_is_filleted_the_on_going_as_the_arc_joins_them_now()
    {
        // b's start held on a's line; a's end free along it. Rounded, the lines are joined through the arc, which holds a's
        // end too: one freedom fewer than before, as the guide says of lines that weren't joined end to end.
        var store = await Sketching("line a (0, 0) (40, 0)\nline b (40, 0) (40, 20)\non b.start a\nfix a.start\nhorizontal a\nfix b.end");
        Assert.Equal(2, Free(store.State));
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(store, 40, 0);
        await Type(store, "5", 38, 2);
        var said = store.State.Sketching!.Said!;
        Assert.False(said.Problem, said.Text.ToString());
        Assert.Contains("On: b.start on a joined them at the corner, and arc1 joins them now", said.Text.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("on b.start a", Text(store.State));
        Assert.Equal(1, Free(store.State));
        Clean(store.State);
    }

    [Fact]
    public async Task A_corner_joined_through_a_point_is_filleted_the_point_kept_where_the_corner_was()
    {
        var store = await Sketching("""
            line a (0, 0) (40, 0)
            line b (40, 0) (40, 20)
            point p (40, 0)
            coincident a.end p
            coincident b.start p
            fix a.start
            horizontal a
            fix b.end
            vertical b
            """);
        Assert.Equal(0, Free(store.State));
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(store, 40, 0);
        await Type(store, "5", 38, 2);
        var said = store.State.Sketching!.Said!;
        Assert.False(said.Problem, said.Text.ToString());
        var text = Text(store.State);
        Assert.Contains("point a_b_corner (40, 0) construction", text);
        Assert.Single(text.Split('\n'), l => l.StartsWith("coincident a_b_corner p", StringComparison.Ordinal) || l.StartsWith("coincident p a_b_corner", StringComparison.Ordinal));
        Assert.Equal(0, Free(store.State));
        Clean(store.State);
    }

    [Fact]
    public async Task What_a_fillet_moves_onto_a_line_it_added_waits_in_the_banner_by_what_it_held()
    {
        var store = await Sketching(Core.Sketching.Starters.Polygon(6));
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Fillet));
        await Click(store, 10, -17.3205); // where side1 meets side2
        await Type(store, "3", 10, -17);
        var lost = store.State.Sketching!.Said!.Lost!;
        Assert.Contains("now holds side1_as_was, a construction line that is side1 as it was: Equal: side1 and side2", lost.Text, StringComparison.Ordinal);
        Assert.Contains("Undo puts the corner back", lost.Text, StringComparison.Ordinal);
        Assert.Contains("line side1_as_was", Text(store.State));
    }

    [Fact]
    public async Task A_refusal_names_what_holds_twice_by_what_it_holds_with_kerfs_words_as_the_detail()
    {
        var before = await Sketching("line h (0, 0) (10, 0)\nhorizontal h");
        var after = await Sketching("line h (0, 0) (10, 0)\nhorizontal h\nhorizontal h");
        var said = SketchCommands.EditRefused("Trim", View(before.State), View(after.State))!;
        Assert.True(said.Problem);
        Assert.StartsWith("Trim wasn't done: with it, ", said.Text.ToString(), StringComparison.Ordinal);
        Assert.Contains("Horizontal: h", said.Text.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("horizontal1", said.Text.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("horizontal2", said.Text.ToString(), StringComparison.Ordinal);
        Assert.StartsWith("Kerf: ", said.Detail, StringComparison.Ordinal);
        Assert.Null(SketchCommands.EditRefused("Trim", View(before.State), View(before.State)));
    }

    [Fact]
    public async Task An_edit_whose_sketch_cant_be_built_is_refused_never_kept_unjudged()
    {
        // No input reaches it today (the editing tools only write what can be built), so it's asked directly: an edit
        // whose sketch Swarf couldn't build (no view after it) is refused, with the sketch left as it was.
        var store = await Sketching(Core.Sketching.Drawing.Rectangle);
        var said = SketchCommands.EditRefused("Fillet", View(store.State), null)!;
        Assert.True(said.Problem);
        Assert.StartsWith("Fillet wasn't done:", said.Text.ToString(), StringComparison.Ordinal);
        Assert.Contains("left as it was", said.Text.ToString(), StringComparison.Ordinal);
    }

    // ----- Mirror

    private const string ToMirror = """
        line axis (0, -20) (0, 20) construction
        fix axis
        line a (5, 0) (15, 5)
        circle c (10, 10) 3
        arc r (10, -10) (13, -10) (10, -7)
        """;

    [Fact]
    public async Task Mirror_copies_whats_selected_about_a_line_each_copy_held_to_its_original()
    {
        var store = await Sketching(ToMirror);
        var free = Free(store.State);
        Assert.Equal(12, free);
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["a", "c", "r"]));
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Mirror));
        Assert.Equal(["a", "c", "r"], store.State.Sketching!.Chosen);
        await Click(store, 0, 15); // on the axis
        var text = Text(store.State);
        Assert.Contains("line line1 (-5, 0) (-15, 5)", text);
        Assert.Contains("circle circle1 (-10, 10) 3", text);
        Assert.Contains("arc arc1 (-10, -10) (-10, -7) (-13, -10)", text);
        Assert.Contains("symmetric a.start line1.start about axis", text);
        Assert.Contains("equal c circle1", text);
        Assert.DoesNotContain("radius", text); // nothing dimensioned, nothing copied
        Assert.Equal(free, Free(store.State)); // the copies add no freedom
        Clean(store.State);
        Assert.Equal(SketchTool.Select, store.State.Sketching!.Tool);
        Assert.Equal(["line1", "circle1", "arc1"], store.State.Sketching!.Selected);

        await Undo(store);
        Assert.DoesNotContain("line1", Text(store.State));
    }

    [Fact]
    public async Task Mirror_with_nothing_selected_says_what_to_do_and_about_an_axis_draws_it()
    {
        var store = await Sketching("line a (5, 0) (15, 5)");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Mirror));
        Assert.Equal(SketchTool.Select, store.State.Sketching!.Tool);
        Assert.True(store.State.Sketching!.Said!.Problem);

        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["a"]));
        store.Dispatch(s => SketchCommands.MirrorAboutAxis(s, horizontal: true));
        await store.Settle();
        var text = Text(store.State);
        Assert.Contains("fix xaxis1", text);
        Assert.Contains("line line1 (5, 0) (15, -5)", text);
        Assert.Equal(4, Free(store.State));
        Clean(store.State);
    }

    [Fact]
    public async Task A_half_circles_copy_is_held_as_far_as_kerf_can_hold_it_cleanly_and_said()
    {
        var store = await Sketching("line axis (0, -20) (0, 20) construction\nfix axis\narc r (10, 0) (10, -5) (10, 5)");
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["r"]));
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Mirror));
        await Click(store, 0, 15);
        Clean(store.State);
        var text = Text(store.State);
        Assert.Contains("arc arc1 (-10, 0) (-10, 5) (-10, -5)", text);
        Assert.False(store.State.Sketching!.Said!.Problem);
        // Held whole if Kerf can hold it cleanly, else by its centre and one end, which is said.
        if (text.Contains("symmetric r.center arc1.center", StringComparison.Ordinal))
        {
            Assert.Contains("held by the centre and one end only", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        }
    }

    private static double Distance(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
