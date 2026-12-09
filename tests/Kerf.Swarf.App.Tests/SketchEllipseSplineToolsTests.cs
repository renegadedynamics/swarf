using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The Ellipse and Spline tools in sketch mode (C20, 22 November 2026): the geometry each draws (worked by hand), what
/// holds it, the sketch's freedoms before and after (never held twice), sizes typed while drawing, the constraints offered
/// for them, and what every editing tool does with them: works, or refuses saying why.
/// </summary>
public sealed class SketchEllipseSplineToolsTests
{
    private static readonly Registry Registry = Registry.Default;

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

    private static async Task Using(PumpedStore store, SketchTool tool, double x, double y)
    {
        store.Dispatch(s => SketchCommands.Tool(s, tool));
        await Click(store, x, y);
    }

    private static Kerf.Modeling.Sketch Result(AppState s) => Assert.IsType<SketchValue>(s.Results[s.Graph.Nodes[0].Id]).Sketch;

    // ----- Ellipse

    [Fact]
    public async Task An_ellipse_is_its_centre_an_axis_and_the_others_reach_with_its_axes_as_construction_lines()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Ellipse));
        await Click(store, 0, 0, snapping: false);
        await Click(store, 0.5, 0, snapping: false); // on the centre, within the tolerance: no ellipse, the click waits
        Assert.Single(store.State.Sketching!.Clicks);
        await Click(store, 20, 0, snapping: false);
        await Click(store, 30, 0.000001, snapping: false); // on the line of the first axis: none, the click waits
        Assert.Equal(2, store.State.Sketching!.Clicks.Count);
        await Click(store, 5, 8, snapping: false); // 8 from the first axis: the minor radius
        var text = Text(store.State);
        Assert.Contains("ellipse ellipse1 (0, 0) (20, 0) 8", text);
        Assert.Contains("line ellipse1_major_axis (-20, 0) (20, 0) construction", text);
        Assert.Contains("line ellipse1_minor_axis (0, -8) (0, 8) construction", text);
        // An ellipse's five freedoms (its centre, its axis's end, its minor radius); its axes add none.
        Assert.Equal(5, Free(store.State));
        Clean(store.State);
        // π · 20 · 8
        Assert.Equal(Math.PI * 160, Result(store.State).Area, 6);
    }

    [Fact]
    public async Task An_ellipses_other_axis_reaching_further_is_its_major_so_its_major_radius_is_the_larger()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Ellipse));
        await Click(store, 0, 0, snapping: false);
        await Click(store, 10, 0, snapping: false);
        await Click(store, 3, 30, snapping: false);
        Assert.Contains("ellipse ellipse1 (0, 0) (0, 30) 10", Text(store.State));
        Clean(store.State);
    }

    [Fact]
    public async Task An_ellipses_radii_typed_while_drawing_are_held_by_its_dimensions()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Ellipse));
        await Click(store, 0, 0, snapping: false);
        Assert.Equal("Major radius", SketchCommands.SizeField(store.State.Sketching!));
        await Type(store, "15", 30, 0);
        Assert.Equal("Minor radius", SketchCommands.SizeField(store.State.Sketching!));
        await Type(store, "20", 0, 30); // more than the major: said, nothing drawn
        Assert.Contains("no more than the major radius", store.State.Sketching!.Size!.Problem, StringComparison.Ordinal);
        store.Dispatch(s => SketchCommands.SizeDrop(s));
        await Type(store, "6", 0, 30);
        var text = Text(store.State);
        Assert.Contains("ellipse ellipse1 (0, 0) (15, 0) 6", text);
        Assert.Contains("major-radius ellipse1 = 15", text);
        Assert.Contains("minor-radius ellipse1 = 6", text);
        Assert.Equal(3, Free(store.State)); // where it is, and which way it points
        Clean(store.State);
    }

    [Fact]
    public async Task An_ellipses_quadrant_points_are_its_axes_ends_snapped_to_and_joined()
    {
        var store = await Sketching("ellipse e (0, 0) (20, 0) 8\nfix e");
        // The axes, as the tool draws them, in a sketch written by hand: added through the tool's own lines.
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Ellipse));
        await Click(store, 40, 0, snapping: false);
        await Click(store, 60, 0, snapping: false);
        await Click(store, 40, 8, snapping: false);
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Point));
        await Click(store, 40.3, 7.8); // the minor axis's end, (40, 8): joined to it
        Assert.Contains("coincident ellipse1_minor_axis.end point1", Text(store.State));
        Clean(store.State);
    }

    [Fact]
    public async Task An_ellipse_is_offered_its_radii_its_axis_held_level_and_a_line_tangent_to_it()
    {
        var store = await Sketching("ellipse e (0, 0) (20, 3) 8\nline t (-30, 12) (30, 12)\nfix t");
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["e"]));
        var offers = SketchCommands.Offers(store.State).Select(o => o.Id).ToList();
        Assert.Contains("major-radius", offers);
        Assert.Contains("minor-radius", offers);
        Assert.Contains("horizontal", offers);
        Assert.DoesNotContain("radius", offers);
        Assert.DoesNotContain("equal", offers);
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "horizontal"));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["e", "t"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "tangent"));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["e"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "major-radius"));
        await store.Settle();
        var text = Text(store.State);
        Assert.Contains("horizontal e", text);
        Assert.True(text.Contains("tangent t e", StringComparison.Ordinal), $"{store.State.Sketching!.Said?.Text}\n{text}");
        Assert.Contains("major-radius e", text);
        Clean(store.State);
        var e = Assert.IsType<SketchEllipse>(View(store.State).Solution.Entity("e"));
        // Level, so its top is its minor radius above its centre: on the line y = 12.
        Assert.Equal(12, e.Center.Y + e.MinorRadius, 6);
    }

    // ----- Spline

    [Fact]
    public async Task A_spline_is_its_control_points_clicked_finished_by_clicking_the_last_again()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Spline));
        foreach (var (x, y) in new[] { (0.0, 0.0), (10.0, 10.0), (20.0, -10.0), (30.0, 0.0), (30.2, 0.1) })
        {
            await Click(store, x, y, snapping: false);
        }

        Assert.Contains("spline spline1 (0, 0) (10, 10) (20, -10) (30, 0)", Text(store.State));
        Assert.Empty(store.State.Sketching!.Clicks);
        Assert.Equal(8, Free(store.State)); // four control points, each free
        Clean(store.State);
        // A path: no face, nothing said.
        Assert.Empty(Result(store.State).Faces());
        Assert.DoesNotContain(store.State.Results[store.State.Graph.Nodes[0].Id].Warnings, w => w.Code != Core.Sketching.ConstrainedSketches.NotFullyConstrained);
    }

    [Fact]
    public async Task Enter_finishes_a_spline_and_too_few_points_are_said()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Spline));
        await Click(store, 0, 0, snapping: false);
        await Click(store, 10, 10, snapping: false);
        Assert.False(SketchCommands.CanFinish(store.State));
        store.Dispatch(s => SketchCommands.FinishSpline(s));
        Assert.Contains("needs 3 or more control points: click 1 more", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Equal(2, store.State.Sketching!.Clicks.Count);
        await Click(store, 20, 0, snapping: false);
        Assert.True(SketchCommands.CanFinish(store.State));
        store.Dispatch(s => SketchCommands.FinishSpline(s));
        await store.Settle();
        Assert.Contains("spline spline1 (0, 0) (10, 10) (20, 0)", Text(store.State));
        Assert.Equal(2, Assert.IsType<SketchSpline>(View(store.State).Solution.Entity("spline1")).Degree);
        Clean(store.State);
    }

    [Fact]
    public async Task A_spline_closed_on_its_first_point_closes_smoothly_held_by_its_closing_leg_and_is_a_face()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Spline));
        foreach (var (x, y) in new[] { (10.0, 10.0), (-10.0, 10.0), (-10.0, -10.0), (10.0, -10.0), (10.3, 9.8) })
        {
            await Click(store, x, y, snapping: false);
        }

        var text = Text(store.State);
        Assert.Contains("spline spline1 (10, 0) (10, 10) (-10, 10) (-10, -10) (10, -10) (10, 0)", text);
        Assert.Contains("line spline1_closing (10, -10) (10, 10) construction", text);
        Assert.Contains("midpoint spline1.start spline1_closing", text);
        Assert.Contains("coincident spline1.end spline1.start", text);
        // The four points clicked, each free: the closing holds what it adds.
        Assert.Equal(8, Free(store.State));
        Clean(store.State);
        var face = Assert.Single(Result(store.State).Faces());
        Assert.Equal(260, face.Area, 4); // as Kerf.Swarf.Core.Tests' integration of the same B-spline gives
    }

    [Fact]
    public async Task A_spline_starting_on_a_lines_end_is_joined_there_and_can_be_held_tangent_to_it()
    {
        var store = await Sketching("line l (-20, 0) (0, 0)\nfix l");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Spline));
        await Click(store, 0.2, 0.1); // snaps to l.end
        await Click(store, 10, 5, snapping: false);
        await Click(store, 20, -5, snapping: false);
        store.Dispatch(s => SketchCommands.FinishSpline(s));
        await store.Settle();
        Assert.Contains("coincident l.end spline1.start", Text(store.State));
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["spline1.start", "l.end"]));
        Assert.Contains(SketchCommands.Offers(store.State), o => o.Id == "tangent");
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "tangent"));
        await store.Settle();
        Assert.Contains("tangent spline1.start l.end", Text(store.State));
        Clean(store.State);
        var spline = Assert.IsType<SketchSpline>(View(store.State).Solution.Entity("spline1"));
        // Its first leg along the line: level.
        Assert.Equal(spline.ControlPoints[0].Y, spline.ControlPoints[1].Y, 6);
        // Two points that aren't a spline's end aren't offered Tangent.
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["spline1.p1", "l.start"]));
        Assert.DoesNotContain(SketchCommands.Offers(store.State), o => o.Id == "tangent");
    }

    [Fact]
    public async Task A_splines_control_point_dragged_moves_it_and_is_written_back()
    {
        var store = await Sketching("spline s (0, 0) (10, 10) (20, -10) (30, 0)\nfix s.start\nfix s.end");
        var grab = Assert.IsType<SketchGrab>(SketchCommands.Grab(store.State, new Point2D(10.2, 10.1), tolerance: 1));
        Assert.Equal(["s.p1"], grab.Points);
        grab = SketchCommands.DragTo(grab, new Point2D(10.2, 20.1));
        store.Dispatch(s => SketchCommands.Drop(s, grab));
        await store.Settle();
        Assert.Contains("spline s (0, 0) (10, 20) (20, -10) (30, 0)", Text(store.State));
    }

    // ----- What the editing tools do with them

    [Fact]
    public async Task Trim_cuts_a_line_where_an_ellipse_crosses_it_joining_the_new_ends_on_the_ellipse()
    {
        var store = await Sketching("ellipse e (0, 0) (20, 0) 8\nfix e\nline l (-30, 4) (30, 4)\nfix l.start\nhorizontal l");
        await Using(store, SketchTool.Trim, 0, 4); // the piece inside, between x = ±20√(1 − 16/64) = ±10√3
        var text = Text(store.State);
        Assert.Contains("on l.end e", text);
        Assert.Contains(" e", text.Split('\n').Last(l => l.StartsWith("on ", StringComparison.Ordinal)));
        var l = Assert.IsType<SketchLine>(View(store.State).Solution.Entity("l"));
        Assert.Equal(-10 * Math.Sqrt(3), l.End.X, 6);
        Clean(store.State);
    }

    [Fact]
    public async Task Trim_refuses_a_piece_of_an_ellipse_or_a_spline_that_something_crosses_saying_why()
    {
        var store = await Sketching("ellipse e (0, 0) (20, 0) 8\nfix e\nline l (-30, 4) (30, 4)\nfix l\nspline s (-30, -20) (0, 10) (30, -20)\nfix s");
        var before = Text(store.State);
        await Using(store, SketchTool.Trim, 0, -8);
        Assert.Contains("elliptical arc", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        await Click(store, -25, -15.4); // on the spline (at t = 1/12 it is at (-25, -15.42)), which crosses e
        Assert.Contains("a spline ends at its first and last control points", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Equal(before, Text(store.State));
    }

    [Fact]
    public async Task Extend_carries_a_line_on_to_a_spline_and_joins_it_there_and_refuses_to_extend_a_spline()
    {
        // The arch's top is at (20, 15) (Kerf.Swarf.Core.Tests): a line up from (20, 0) stops there.
        var store = await Sketching("spline arch (0, 0) (10, 20) (30, 20) (40, 0)\nfix arch\nline up (20, 0) (20, 5)\nfix up.start\nvertical up");
        await Using(store, SketchTool.Extend, 20, 4.5);
        Assert.Contains("on up.end arch", Text(store.State));
        var up = Assert.IsType<SketchLine>(View(store.State).Solution.Entity("up"));
        Assert.Equal(15, up.End.Y, 6);
        Clean(store.State);
        await Click(store, 39, 2);
        Assert.Contains("Extend can't carry arch on", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mirror_copies_a_spline_point_by_point_and_an_ellipse_by_its_centre_and_axis_saying_its_minor_radius_is_free()
    {
        var store = await Sketching("spline s (5, 0) (10, 10) (20, -10) (30, 0)\nfix s\nellipse e (40, 0) (50, 0) 3\nfix e");
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["s", "e"]));
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Mirror));
        store.Dispatch(s => SketchCommands.MirrorAboutAxis(s, horizontal: false));
        await store.Settle();
        var text = Text(store.State);
        Assert.Contains("spline spline1 (-5, 0) (-10, 10) (-20, -10) (-30, 0)", text);
        Assert.Contains("symmetric s.p2 spline1.p2 about", text);
        Assert.Contains("ellipse ellipse1 (-40, 0) (-50, 0) 3", text);
        Assert.Contains("minor radius is drawn as the original's but free", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Contains("minor", string.Join(' ', View(store.State).Entities.First(e => e.Id == "ellipse1").Free));
    }

    [Fact]
    public async Task Fillet_says_a_spline_and_a_line_end_at_a_corner_it_cant_round()
    {
        var store = await Sketching("line l (-20, 0) (0, 0)\nspline s (0, 0) (10, 10) (20, 0)\ncoincident l.end s.start\nfix l\nfix s");
        await Using(store, SketchTool.Fillet, 0, 0);
        Assert.Contains("a line and a spline end here: l and s", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_view_draws_a_splines_control_polygon_and_an_ellipse_along_its_curve()
    {
        var store = await Sketching("spline s (0, 0) (10, 10) (20, -10) (30, 0)\nellipse e (50, 0) (60, 0) 4");
        var view = View(store.State);
        Assert.Contains(view.Lines, l => l.Kind == SketchMark.ControlPolygon);
        Assert.Contains(view.Entities, e => e.Id == "s" && e.Kind == "spline");
        Assert.Contains(view.Entities, e => e.Id == "e" && e.Kind == "ellipse");
        // The ellipse's strokes reach its rim, four from its centre across its minor axis.
        Assert.Contains(view.Lines, l => l.Kind != SketchMark.ControlPolygon && Math.Abs(l.From.Y - 4) < 0.01 && Math.Abs(l.From.X - 50) < 0.6);
    }

    [Fact]
    public async Task Clicking_the_first_point_with_two_placed_adds_none_and_says_closing_needs_three()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Spline));
        await Click(store, 0, 0, snapping: false);
        await Click(store, 10, 10, snapping: false);
        await Click(store, 0.2, 0.1, snapping: false);
        Assert.Equal(2, store.State.Sketching!.Clicks.Count);
        Assert.StartsWith("Closing a spline needs 3 or more control points", store.State.Sketching.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Equal("", Text(store.State).Trim());
    }

    [Fact]
    public async Task Deleting_an_ellipse_takes_its_axes_with_it_and_one_held_by_something_else_stays_said()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Ellipse));
        await Click(store, 0, 0, snapping: false);
        await Click(store, 20, 0, snapping: false);
        await Click(store, 5, 8, snapping: false);
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Select));
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["ellipse1"]));
        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        await store.Settle();
        Assert.Equal("", Text(store.State).Trim()); // the ellipse, its two axes and all that held them, one step
        Assert.Contains("with its helpers ellipse1_major_axis and ellipse1_minor_axis", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);

        store.Dispatch(Commands.Undo);
        await store.Settle();
        // The minor axis given a length of its own: something else holds it now, so it stays, said.
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["ellipse1_minor_axis"]));
        store.Dispatch(s => SketchCommands.Apply(s, Registry, "length"));
        await store.Settle();
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["ellipse1"]));
        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        await store.Settle();
        var text = Text(store.State);
        Assert.Contains("line ellipse1_minor_axis", text);
        Assert.DoesNotContain("ellipse1_major_axis", text);
        Assert.Contains("ellipse1_minor_axis, drawn as its helper, stays", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deleting_a_closed_splines_closing_leg_says_it_then_closes_with_a_corner_and_deleting_the_spline_takes_it()
    {
        var store = await Sketching("");
        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Spline));
        foreach (var (x, y) in new[] { (10.0, 10.0), (-10.0, 10.0), (-10.0, -10.0), (10.0, -10.0), (10.3, 9.8) })
        {
            await Click(store, x, y, snapping: false);
        }

        store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Select));
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["spline1_closing"]));
        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        await store.Settle();
        Assert.Contains("spline1's closing leg: without it spline1 still closes, but with a corner where it began", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
        Assert.Equal(10, Free(store.State)); // its start's two freedoms back: it may bend there
        store.Dispatch(Commands.Undo);
        await store.Settle();
        store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["spline1"]));
        store.Dispatch(s => SketchCommands.Delete(s, Registry));
        await store.Settle();
        Assert.Equal("", Text(store.State).Trim());
    }

    [Fact]
    public async Task Trim_names_a_curve_once_where_it_cuts_both_ends_of_the_piece()
    {
        var store = await Sketching("ellipse e (0, 0) (20, 0) 8\nfix e\nline l (-30, 4) (30, 4)\nfix l.start\nhorizontal l");
        await Using(store, SketchTool.Trim, 0, 4);
        Assert.Contains("ending where e cuts it", store.State.Sketching!.Said!.Text.ToString(), StringComparison.Ordinal);
    }
}
