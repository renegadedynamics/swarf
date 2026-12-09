using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Sketching;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A sketch's pattern and offset copies in the solve (C20, Kerf request 36, draft 38): each copy an entity held to what it
/// copies by Kerf's Translated, Rotated or Offset, so a copy adds no freedom, what is held to a copy can move its original,
/// and a dimension on a copy sets a driven spacing. Every figure is worked by hand.
/// </summary>
public sealed class SketchCopiesInTheSolveTests
{
    private static async Task<Value> Of(Node sketch) =>
        (await new Evaluator().Evaluate(Linked(sketch), TestContext.Current.CancellationToken))[sketch.Id];

    private static SketchInput.Solving Solving(string text) => SketchInput.Of(Sketch(text)).Input!.Solve(new Dictionary<string, Value>());

    private static SketchSolution Solved(string text)
    {
        var solving = Solving(text);
        Assert.Null(solving.DerivedRefused);
        Assert.True(solving.Solved!.Value.TryGetValue(out var solution), solving.Solved.Value.Error?.Message);
        return solution;
    }

    // A hole held on a fixed line at y = 0, its x free (one freedom): the request's own sketch.
    private static string Free(params string[] more) => string.Join('\n', ["line base (-50, 0) (100, 0)", "fix base", "circle hole (5, 0) 2", "radius hole = 2 mm",
                                                                          "on hole.center base", .. more]);

    // A plate 100 × 40, its corner at the origin, held, with a hole of radius 3 on its middle line.
    private const string Plate = """
        line bottom (0, 0) (100, 0)
        line right (100, 0) (100, 40)
        line top (100, 40) (0, 40)
        line left (0, 40) (0, 0)
        coincident bottom.end right.start
        coincident right.end top.start
        coincident top.end left.start
        coincident left.end bottom.start
        fix bottom
        fix right
        fix top
        circle hole (12, 20) 3
        radius hole = 3 mm
        distance hole.center bottom = 20 mm
        """;

    [Fact]
    public void A_distance_from_a_hole_to_its_own_copy_is_always_true_so_one_freedom_is_left_and_it_is_said_to_repeat()
    {
        var solution = Solved(Free("pattern-line row of hole count 2 spacing 10 mm", "distance hole.center row[1]/hole.center = 10 mm"));
        Assert.Equal(1, solution.DegreesOfFreedom);
        Assert.Contains(solution.Diagnostics, i => i.Code == SketchingDiagnostics.Redundant);
    }

    [Fact]
    public void A_copy_held_on_a_fixed_line_places_its_original()
    {
        var solution = Solved(Free("pattern-line row of hole count 3 spacing 10 mm", "line post (25, -10) (25, 10)", "fix post", "on row[2]/hole.center post"));
        Assert.Equal(0, solution.DegreesOfFreedom);
        Assert.Equal(5, ((SketchCircle)solution.Entity("hole")).Center.X, 9);
        Assert.Equal(25, ((SketchCircle)solution.Entity("row[2]/hole")).Center.X, 9);
    }

    [Fact]
    public async Task A_row_of_holes_dimensioned_from_both_edges_solves_its_driven_spacing_in_one_go()
    {
        // The first 10 from the left, the last 10 from the right: 4 steps over 80 mm, 20 each.
        var text = Plate + "\ndistance hole.center left = 10 mm\npattern-line row of hole count 5\ndistance row[4]/hole.center right = 10 mm";
        var solving = Solving(text);
        Assert.True(solving.Solved!.Value.TryGetValue(out var solution));
        Assert.Equal(0, solution.DegreesOfFreedom);
        Assert.Equal(1, solving.Solves);
        var step = (SketchLine)solution.Entity(SketchDerived.StepOf("row"));
        Assert.Equal(20, step.End.X - step.Start.X, 9);
        Assert.Equal(90, ((SketchCircle)solution.Entity("row[4]/hole")).Center.X, 9);

        // The node's own result: the plate less five holes.
        var value = Assert.IsType<SketchValue>(await Of(Sketch(text)));
        Assert.Equal(4000 - 5 * Math.PI * 9, value.Sketch.Faces().Max(f => f.Area), 6);
        Assert.DoesNotContain(value.Warnings, w => w.Code == ConstrainedSketches.NotFullyConstrained);
    }

    [Fact]
    public async Task A_driven_spacing_with_nothing_holding_its_copies_is_one_freedom_named_as_the_spacing()
    {
        var solving = Solving(Plate.Replace("(12, 20)", "(10, 20)", StringComparison.Ordinal) + "\ndistance hole.center left = 10 mm\npattern-line row of hole count 3");
        Assert.True(solving.Solved!.Value.TryGetValue(out var solution));
        Assert.Equal(1, solution.DegreesOfFreedom);
        var free = Assert.Single(solution.FreeEntities, f => SketchDerived.IsStep(f.Id));
        Assert.Equal("row's spacing", Explain.Sketch(free.Id).Description);
        // Said in the maker's words: the spacing, never the step's id, nor each copy.
        var said = Assert.IsType<SketchValue>(await Of(Sketch(Plate.Replace("(12, 20)", "(10, 20)", StringComparison.Ordinal) +
                                                             "\ndistance hole.center left = 10 mm\npattern-line row of hole count 3"))).Warnings.Single(w => w.Code == ConstrainedSketches.NotFullyConstrained);
        Assert.Contains("Free: row's spacing; row's copies.", said.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("[step]", said.Message, StringComparison.Ordinal);
        // It starts, and stays where nothing moves it, 10 mm the pattern's way.
        Assert.Equal(30, ((SketchCircle)solution.Entity("row[2]/hole")).Center.X, 9);
    }

    [Fact]
    public void A_driven_spacing_starts_from_its_stored_step_and_the_snapshot_stores_where_it_solved()
    {
        var text = Plate.Replace("(12, 20)", "(10, 20)", StringComparison.Ordinal) + "\ndistance hole.center left = 10 mm\npattern-line row of hole count 3 step 17 mm";
        var solution = Solved(text);
        Assert.Equal(44, ((SketchCircle)solution.Entity("row[2]/hole")).Center.X, 9);
        // The text form keeps it, as entities' places are kept.
        Assert.Contains("pattern-line row of hole count 3 step 17 mm", SketchNodes.Text(Sketch(text)).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_given_spacing_a_dimension_on_a_copy_would_need_changed_is_a_conflict_naming_the_spacing_and_saying_it_can_be_driven()
    {
        var value = await Of(Sketch(Plate + "\nfix hole\npattern-line row of hole count 5 spacing 20 mm\ndistance row[4]/hole.center right = 15 mm"));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Contains("row's spacing", error.Message, StringComparison.Ordinal);
        Assert.Contains("driven", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_ring_whose_copy_is_dimensioned_where_its_angle_would_have_to_move_is_a_conflict_naming_the_ring_never_a_quiet_non_move()
    {
        // Four round the origin: copy 1 is a quarter turn on, √2·10 from the hole; held 20 from it would need a half turn.
        var value = await Of(Sketch("circle hole (10, 0) 1\nfix hole\npattern-circle ring of hole count 4\ndistance ring[1]/hole.center hole.center = 20 mm"));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Contains("ring's angle", error.Message, StringComparison.Ordinal);
        Assert.Contains("solve can't change", error.Message, StringComparison.Ordinal);
    }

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
        fix left
        horizontal top
        vertical right
        """;

    [Fact]
    public async Task An_offset_dimensioned_where_its_distance_would_have_to_move_is_a_conflict_naming_the_distance()
    {
        var value = await Of(Sketch(Box + "\nlength right = 20 mm\nlength bottom = 40 mm\noffset wall of bottom right top left distance 2 mm outside\ndistance wall/top.start top = 3 mm"));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Contains("wall's distance", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_offsets_curve_dimensioned_from_its_own_source_is_always_true_and_moves_nothing()
    {
        var solution = Solved(Box + "\noffset wall of bottom right top left distance 2 mm outside\ndistance wall/top.start top = 2 mm");
        Assert.Contains(solution.Diagnostics, i => i.Code == SketchingDiagnostics.Redundant);
        // The box is fully placed, and stays so: copies add no freedom.
        Assert.Equal(0, solution.DegreesOfFreedom);
    }

    [Fact]
    public void A_dimension_on_an_offsets_curve_sizes_what_it_offsets()
    {
        // The wall's top 30 mm from the bottom: the box's top 28, its height 28.
        // The box's height free (left upright, not fixed), set by the dimension on its offset.
        var solution = Solved(Box.Replace("fix left", "vertical left", StringComparison.Ordinal) +
                              "\noffset wall of bottom right top left distance 2 mm outside\ndistance wall/top.start bottom = 30 mm");
        Assert.Equal(0, solution.DegreesOfFreedom);
        Assert.Equal(28, ((SketchLine)solution.Entity("top")).Start.Y, 9);
        Assert.Equal(new Point2D(42, 30), ((SketchLine)solution.Entity("wall/top")).Start);
    }

    [Fact]
    public async Task An_arc_offset_past_its_centre_as_the_sketch_solves_is_said_naming_the_copy()
    {
        // Drawn with a radius of 5, the offset 3 inside fits; the radius dimension makes it 2, so the offset would pass the centre.
        var value = await Of(Sketch("circle c (0, 0) 5\nfix c.center\nradius c = 2 mm\noffset in of c distance 3 mm inside"));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Contains("in/c would pass through c's centre", error.Message, StringComparison.Ordinal);
        Assert.Contains("2 mm", error.Message, StringComparison.Ordinal);
    }

    // A 40 × 20 box with its top right corner chamfered, the chamfer drawn 3 mm on each side and dimensioned smaller.
    private static string Chamfered(string chamfer) => $"""
        line bottom (0, 0) (40, 0)
        line right (40, 0) (40, 17)
        line ch (40, 17) (37, 20)
        line top (37, 20) (0, 20)
        line left (0, 20) (0, 0)
        coincident bottom.end right.start
        coincident right.end ch.start
        coincident ch.end top.start
        coincident top.end left.start
        coincident left.end bottom.start
        fix bottom
        fix left
        vertical right
        horizontal top
        angle right ch = 45°
        length ch = {chamfer}
        offset wall of bottom right ch top left distance 2 mm inside
        """;

    [Fact]
    public void An_offset_whose_chamfer_shrinks_past_its_distance_as_the_sketch_solves_is_built_again_with_the_chamfer_dropped()
    {
        // Drawn, the chamfer is 4.24 long and keeps its piece; dimensioned 0.71, it drops out and the sides meet square: 36 × 16.
        var solving = Solving(Chamfered("0.71 mm"));
        Assert.Null(solving.DerivedRefused);
        Assert.True(solving.Solved!.Value.TryGetValue(out var solution));
        Assert.Equal(2, solving.Solves);
        Assert.DoesNotContain(solving.Derived, d => d.Id == "wall/ch");
        var right = (SketchLine)solution.Entity("wall/right");
        Assert.Equal(38, right.End.X, 9);
        Assert.Equal(18, right.End.Y, 9);
    }

    [Fact]
    public void A_drag_that_shrinks_a_chamfer_past_the_offsets_distance_builds_the_offset_again_with_the_chamfer_dropped()
    {
        // The chamfer's length free: its start dragged up the right side to 0.4 below the corner, so its legs are 0.4.
        var text = Chamfered("4.243 mm").Replace("length ch = 4.243 mm", "", StringComparison.Ordinal);
        var solving = Solving(text);
        Assert.True(solving.Solved!.Value.TryGetValue(out var start));
        Assert.Contains(start.Entities, e => e.Id == "wall/ch");
        var step = start.Sketch.Solve(new SketchSolveOptions { Drags = [new SketchDrag("ch.start", new Point2D(40, 19.6))] }, TestContext.Current.CancellationToken);
        Assert.True(step.TryGetValue(out var dragged));
        var again = SketchDerived.Again(dragged, start);
        Assert.NotNull(again);
        Assert.DoesNotContain(again.Entities, e => e.Id == "wall/ch");
        var right = (SketchLine)again.Entity("wall/right");
        Assert.Equal(38, right.End.X, 6);
        Assert.Equal(18, right.End.Y, 6);
    }

    [Fact]
    public void An_offset_whose_chamfer_stays_as_drawn_is_one_solve()
    {
        var solving = Solving(Chamfered("4.243 mm"));
        Assert.True(solving.Solved!.Value.TryGetValue(out _));
        Assert.Equal(1, solving.Solves);
        Assert.Contains(solving.Derived, d => d.Id == "wall/ch");
    }


    // ----- A driven spacing's stored step is one figure along the pattern's way (the review's ruling, draft 38)

    [Theory]
    [InlineData(0, 34, 0)]
    [InlineData(90, 0, 34)]
    [InlineData(180, -34, 0)]
    public void A_driven_rows_step_runs_the_way_its_angle_says_whatever_way_it_last_ran(double angle, double x, double y)
    {
        // The step stored as 17 mm along the way: turned to 90° or 180°, the copies run that way from there, never along X.
        var solution = Solved(FormattableString.Invariant($"circle hole (0, 0) 1\nfix hole\npattern-line row of hole count 3 angle {angle}° step 17 mm"));
        var copy = ((SketchCircle)solution.Entity("row[2]/hole")).Center;
        Assert.Equal(x, copy.X, 9);
        Assert.Equal(y, copy.Y, 9);
        Assert.Equal(1, solution.DegreesOfFreedom);
    }

    [Fact]
    public void A_driven_rows_step_less_than_nothing_runs_back_along_its_way()
    {
        var solution = Solved("circle hole (0, 0) 1\nfix hole\npattern-line row of hole count 3 step -10 mm");
        Assert.Equal(-20, ((SketchCircle)solution.Entity("row[2]/hole")).Center.X, 9);
    }

    [Fact]
    public void A_step_written_as_a_point_is_refused_saying_it_is_a_length()
    {
        var problem = Assert.Throws<ArgumentException>(() => Sketch("circle hole (0, 0) 1\nfix hole\npattern-line row of hole count 3 step (0, 17)")).Message;
        Assert.Contains("step needs a length", problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_given_spacing_conflict_is_said_in_exact_words()
    {
        var error = Assert.IsType<ErrorValue>(await Of(Sketch(Plate + "\nfix hole\npattern-line row of hole count 5 spacing 20 mm\ndistance row[4]/hole.center right = 15 mm")));
        Assert.Contains("can't hold with row's spacing (20 mm from one copy to the next, a value you set; leave it out, and it is driven: the solve sets it): " +
                        "a copy is held where its pattern or offset puts it.", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("holds row", error.Message, StringComparison.Ordinal);
    }

    // ----- Where the answer's offset isn't the one the sketch was built with (swarf.offset-changed and its neighbours)

    [Fact]
    public void A_closed_chain_whose_turning_reverses_as_it_solves_has_its_offset_built_again_on_the_inside()
    {
        // Drawn counter-clockwise, its third corner fixed below the first side: the loop now runs clockwise, so "inside" is
        // the other side of each side. Only where the copies are tells (the holds are the same, each signed the other way).
        var solving = Solving("line a (0, 0) (10, 0)\nline b (10, 0) (5, 5)\nline c (5, 5) (0, 0)\ncoincident a.end b.start\ncoincident b.end c.start\n" +
                              "coincident c.end a.start\nfix a\nfix b.end at (5, -5)\noffset t of a b c distance 1 mm inside");
        Assert.Null(solving.DerivedRefused);
        Assert.True(solving.Solved!.Value.TryGetValue(out var solution));
        Assert.Equal(2, solving.Solves);
        Assert.Equal(-1, ((SketchLine)solution.Entity("t/a")).Start.Y, 9);
    }

    [Fact]
    public void A_hold_on_a_piece_that_drops_out_as_the_sketch_solves_is_said_naming_the_hold()
    {
        var solving = Solving(Chamfered("0.71 mm") + "\npoint p (39, 19)\non p wall/ch");
        Assert.Equal(SketchDerived.Gone, solving.DerivedRefused?.Code);
        Assert.Contains("is held to wall/ch, which isn't made now", solving.DerivedRefused!.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void An_offset_with_no_answer_in_the_shape_it_solves_to_is_said_naming_what_dropped_out()
    {
        // A point held within wall/right's ends, 18.3 up: within them while the chamfer's piece is there (wall/right ends at
        // 18.67), past them once it drops out (it ends at 18).
        var solving = Solving(Chamfered("0.71 mm") + "\npoint p (38, 18.3)\nfix p\non p wall/right within");
        Assert.Equal(SketchDerived.Changed, solving.DerivedRefused?.Code);
        Assert.Contains("wall/ch drops out, and with that shape the sketch has no answer", solving.DerivedRefused!.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void An_offset_whose_shape_changes_back_after_it_is_built_again_is_said()
    {
        // No sketch found reaches this, so it is reached through a seam. The test's stand-in answer has the chamfer's piece back, so the shape it settles on isn't the one it was built with.
        static (ConstrainedSketch Sketch, SketchDerived.Derived Derived) Built(string chamfer)
        {
            var built = SketchInput.Of(Sketch(Chamfered(chamfer))).Input!.Build(new Dictionary<string, Value>()).Sketch!;
            var derived = SketchDerived.Derive(Rules, built);
            return (SketchDerived.Add(built, derived), derived);
        }

        var (shrunk, drawn) = Built("0.71 mm");
        Assert.True(shrunk.Solve().TryGetValue(out var first));
        var (kept, _) = Built("4.243 mm");
        Assert.True(kept.Solve().TryGetValue(out var other));
        var (solution, _, refused, _) = SketchDerived.CheckedWith(first, Rules, drawn, _ => other);
        Assert.Null(solution);
        Assert.Equal(SketchDerived.Changed, refused?.Code);
        Assert.Contains("and with that shape it changes back", refused!.Words, StringComparison.Ordinal);
    }

    [Fact]
    public void A_patterns_copies_the_solve_didnt_hold_where_its_rule_puts_them_are_said()
    {
        // No sketch found reaches this either, so through the seam: the row built as a count of 4 where its rule says 3 (so
        // it is built again), and the rebuilt answer standing in as a row 20 apart where its rule says 10.
        static (ConstrainedSketch Sketch, SketchDerived.Derived Derived) Row(SketchDerived.Rule rule)
        {
            var built = SketchInput.Of(Sketch("circle hole (0, 0) 1\nfix hole")).Input!.Build(new Dictionary<string, Value>()).Sketch!;
            var derived = SketchDerived.Derive([rule], built);
            return (SketchDerived.Add(built, derived), derived);
        }

        var rule = new SketchDerived.Line("row", ["hole"], 3, 10);
        var (sketch, _) = Row(rule);
        var (_, four) = Row(rule with { Count = 4 });
        var (wide, _) = Row(rule with { Spacing = 20 });
        Assert.True(sketch.Solve().TryGetValue(out var first));
        Assert.True(wide.Solve().TryGetValue(out var other));
        var (solution, _, refused, _) = SketchDerived.CheckedWith(first, [rule], four, _ => other);
        Assert.Null(solution);
        Assert.Equal(SketchDerived.NotHeld, refused?.Code);
        Assert.StartsWith("row's copies aren't where its rule puts them", refused!.Words, StringComparison.Ordinal);
    }

    [Fact]
    public void A_driven_rows_stored_step_of_nothing_starts_10_mm_the_patterns_way()
    {
        // A step of 0 typed or kept is no start (the copies would lie on what they copy before anything holds them): the
        // solve starts as with none, and the spacing stays free.
        var solution = Solved("circle hole (0, 0) 1\nfix hole\npattern-line row of hole count 3 angle 90° step 0 mm");
        Assert.Equal(20, ((SketchCircle)solution.Entity("row[2]/hole")).Center.Y, 9);
        Assert.Equal(1, solution.DegreesOfFreedom);
    }

    private static readonly SketchDerived.Rule[] Rules = [new SketchDerived.Offset("wall", ["bottom", "right", "ch", "top", "left"], 2, "inside")];

    [Fact]
    public void An_offset_built_again_is_asked_of_another_answer_near_as_the_first_solve_was()
    {
        // The chamfer drops out as the sketch solves, so it is solved twice; a hole 5.000001 from a fixed line's start and 5
        // from the line has another answer 0.006 mm away, which the second solve must still say (request 24).
        var text = Chamfered("0.71 mm") + "\nline edge (-30, -20) (-30, 20)\nfix edge\ncircle hole (-25, -19.99) 3\nradius hole = 3 mm\n" +
                   "distance hole.center edge.start = 5.000001 mm\ndistance hole.center edge = 5 mm";
        var built = SketchInput.Of(Sketch(text)).Input!.Build(new Dictionary<string, Value>()).Sketch!;
        var solved = SketchDerived.Solve(built, Rules, s => s, s => s.Solve(SketchFollow.Nearness), [], SketchFollow.Nearness);
        Assert.Null(solved.Refused);
        Assert.Equal(2, solved.Solves);
        Assert.True(solved.Result.TryGetValue(out var solution));
        Assert.Contains(solution.Diagnostics, i => i.Code == SketchingDiagnostics.OtherAnswerNear);
    }

    [Fact]
    public void The_step_line_is_never_drawn_and_its_ids_are_the_sketchs_own()
    {
        var solution = Solved(Plate + "\nfix hole\npattern-line row of hole count 3 spacing 20 mm");
        Assert.Contains(solution.Entities, e => e.Id == SketchDerived.StepOf("row"));
        Assert.DoesNotContain(SketchGeometry.Drawn(solution), e => SketchDerived.IsStep(e.Id));
        Assert.All(solution.Sketch.Constraints.Where(c => c.IsCopy), c => Assert.True(SketchDerived.IsOwn(c.Id)));
    }

    // Each a sketch that solves with its copies in it, with what is free counted by hand: copies add none.
    [Theory]
    // A ring of a free hole about the origin: the hole's 3.
    [InlineData(3, "circle hole (10, 0) 1\npattern-circle ring of hole count 6")]
    // A ring about a free point: the hole's 3 and the point's 2.
    [InlineData(5, "point p (0, 0)\ncircle hole (10, 0) 1\npattern-circle ring of hole count 6 about p")]
    // A line pattern of a line pattern (a grid) of a fixed hole: none.
    [InlineData(0, "circle hole (0, 0) 1\nfix hole\npattern-line row of hole count 3 spacing 5 mm\npattern-line grid of row count 3 spacing 5 mm angle 90°")]
    // A grid whose rows' spacing is driven: one.
    [InlineData(1, "circle hole (0, 0) 1\nfix hole\npattern-line row of hole count 3 spacing 5 mm\npattern-line grid of row count 3 angle 90°")]
    // A copy of an offset: an offset circle patterned, nothing free.
    [InlineData(0, "circle c (0, 0) 3\nfix c\noffset ring of c distance 1 mm outside\npattern-line row of ring count 3 spacing 10 mm")]
    // An offset of a copy.
    [InlineData(0, "circle c (0, 0) 3\nfix c\npattern-line row of c count 3 spacing 10 mm\noffset ring of row[2]/c distance 1 mm inside")]
    // A slot (a closed run of tangent lines and arcs) offset outside: the slot's freedoms only (a slot of two lines and two
    // arcs, centres fixed: each arc's radius, the tangencies holding the lines to both: 2).
    [InlineData(2, "line top (0, 5) (20, 5)\nline bottom (20, -5) (0, -5)\narc r (20, 0) (20, -5) (20, 5)\narc l (0, 0) (0, 5) (0, -5)\n" +
                   "coincident top.end r.end\ncoincident r.start bottom.start\ncoincident bottom.end l.end\ncoincident l.start top.start\n" +
                   "tangent top r\ntangent r bottom\ntangent bottom l\ntangent l top\nfix r.center\nfix l.center\noffset band of top r bottom l distance 2 mm outside")]
    // An open chain with a sharp corner, offset to its left: its ends meet the corner, nothing more free.
    [InlineData(0, "line a (0, 0) (10, 0)\nline b (10, 0) (10, 10)\ncoincident a.end b.start\nfix a\nfix b\noffset o of a b distance 1 mm left")]
    // The same rounded: the corner's arc adds none.
    [InlineData(0, "line a (0, 0) (10, 0)\nline b (10, 0) (10, 10)\ncoincident a.end b.start\nfix a\nfix b\noffset o of a b distance 1 mm right round")]
    // An ellipse in a row, and a spline in a ring: copied as any kind (Translated and Rotated take every kind).
    [InlineData(0, "ellipse e (0, 0) (5, 0) 2\nfix e\npattern-line row of e count 3 spacing 20 mm")]
    [InlineData(0, "spline s (10, 0) (15, 5) (20, 0)\nfix s.start\nfix s.p1\nfix s.end\npattern-circle ring of s count 3")]
    // An arc offset inside, its copies rounded at a closing corner: an open chain of an arc and a line.
    [InlineData(0, "arc a (0, 0) (10, 0) (0, 10)\nline l (0, 10) (-10, 10)\ncoincident a.end l.start\nfix a\nfix l\noffset o of a l distance 1 mm left round")]
    // A mirror beside a copy: a line held symmetric with a copy about a fixed axis.
    [InlineData(0, "line axis (0, -10) (0, 10)\nfix axis\ncircle hole (5, 0) 1\nfix hole\npattern-line row of hole count 2 spacing 5 mm\n" +
                   "circle m (-10, 0) 1\nsymmetric m.center row[1]/hole.center about axis\nequal m row[1]/hole")]
    public void A_sketch_with_copies_counts_only_what_the_maker_drew_as_free(int free, string text)
    {
        var solution = Solved(text);
        Assert.Equal(free, solution.DegreesOfFreedom);
        // And as many as the sketch has without its patterns and offsets, but where something of the maker's is held to a copy
        // or a spacing is driven (its one freedom the pattern's own).
        var drawn = string.Join('\n', text.Split('\n').Where(l => !l.StartsWith("pattern-", StringComparison.Ordinal) && !l.StartsWith("offset ", StringComparison.Ordinal) &&
                                                                    !l.Contains('/', StringComparison.Ordinal)));
        if (!text.Contains("row[1]/hole", StringComparison.Ordinal) && text.Split('\n').Where(l => l.StartsWith("pattern-line", StringComparison.Ordinal)).All(l => l.Contains(" spacing ", StringComparison.Ordinal)))
        {
            Assert.Equal(Solved(drawn).DegreesOfFreedom, solution.DegreesOfFreedom);
        }
    }
}
