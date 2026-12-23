using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The review of patterns and mirrors about anything (22 November 2026): edges picked on a solid as a path, which were
/// always refused; where a run of edges starts and which way it goes, whatever order and way they were picked; as many as
/// fit round a loop, every gap at least the spacing; copies that cross copies other than their neighbours, in every
/// pattern; a sketch line drawn backwards; a picked face or edge a change above removed; and whether a turn or a row's
/// way flips when a change above rebuilds the edge it is about the other way round. Figures worked by hand.
/// </summary>
public sealed class AboutAnythingReviewTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(params Node[] nodes) =>
        await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);

    private static async Task<Value> Last(params Node[] nodes) => (await Run(nodes))[nodes[^1].Id];

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private static double R(double x) => Math.Round(x, 6) is var r && r == 0 ? 0 : r;

    // Each solid's box centre, in order along X, then Y, then Z.
    private static List<(double X, double Y, double Z)> Centres(Part part) =>
        [.. part.Solids().Select(s => s.Bounds().Value).Select(b => (R((b.Minimum.X + b.Maximum.X) / 2), R((b.Minimum.Y + b.Maximum.Y) / 2), R((b.Minimum.Z + b.Maximum.Z) / 2)))
                         .OrderBy(c => c.Item1).ThenBy(c => c.Item2).ThenBy(c => c.Item3)];

    // The numbers of a 40 × 20 × 4 box's top edges (centred on the origin, so its top at z = 2), by which side they are:
    // "front" (y = −10), "back" (y = 10), "left" (x = −20), "right" (x = 20); and "upright" the vertical edge at (−20, −10).
    private static async Task<Dictionary<string, int>> Numbers(Node box)
    {
        var edges = PartOf(await Last(box)).Edges();
        int Find(Func<Point3D, bool> where) => Enumerable.Range(0, edges.Count).Single(k => where(edges[k].Center()));
        return new()
        {
            ["front"] = Find(c => Near(c, 0, -10, 2)), ["back"] = Find(c => Near(c, 0, 10, 2)),
            ["left"] = Find(c => Near(c, -20, 0, 2)), ["right"] = Find(c => Near(c, 20, 0, 2)), ["upright"] = Find(c => Near(c, -20, -10, 0)),
        };
    }

    private static bool Near(Point3D p, double x, double y, double z) => Math.Abs(p.X - x) < 1e-6 && Math.Abs(p.Y - y) < 1e-6 && Math.Abs(p.Z - z) < 1e-6;

    private static Selector Edges(Node of, params int[] numbers) => Select("select.edges", Ref(of), $".Numbered({string.Join(", ", numbers)})");

    private static Node Along(Node shape, Argument path, double count, string spread = "whole", double spacing = 10, bool turn = false) =>
        Node("op.pattern-path", ("shape", Ref(shape)), ("path", path), ("count", Plain(count)), ("spacing-is", Choice(spread)), ("spacing", Mm(spacing)),
            ("turn", new Literal(new BooleanValue(turn))));

    // ----- 1. Edges picked on a solid as a path

    // A 1 mm cube on the plate's top loop (corners (±20, ±10, 2), 120 round), its middle at (x, y, 3), four spread round.
    private static async Task<Value> OnLoop(double x, double y, bool reverse = false, bool turn = false, double length = 1, bool rounded = false)
    {
        var box = Box(40, 20, 4);
        // Rounded: its upright edges filleted, radius 3, so the top loop is lines and arcs meeting tangent.
        var of = rounded ? Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".ParallelTo(Axis.Z)")), ("radius", Mm(3))) : null;
        var loopOf = of ?? box;
        var cube = Node("op.move", ("shape", Box(length, 1, 1) is var b ? Ref(b) : Up), ("by", Vector(x, y, 3)));
        var along = Node("op.pattern-path", ("shape", Ref(cube)), ("path", Select("select.edges", Ref(loopOf), ".GroupBy(Axis.Z).Last()")), ("count", Plain(4)),
            ("turn", new Literal(new BooleanValue(turn))), ("reverse", new Literal(new BooleanValue(reverse))));
        return of is null ? await Last(box, b, cube, along) : await Last(box, of, b, cube, along);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(0)]
    [InlineData(0.01)]
    public async Task A_loop_starts_at_its_point_nearest_the_solid_so_a_hair_of_a_move_moves_the_copies_a_hair(double x)
    {
        // The cube on the middle of the front edge, at (x, −10): the loop starts there, anticlockwise from above. 30 along:
        // 20 − x to the corner, 10 + x up the right side, (20, x). 60 along: (−x, 10). 90 along: (−20, −x). Every copy on
        // the loop, as the cube is, and 0.02 mm of move moves them 0.02 mm, never round the plate.
        var made = await OnLoop(x, -10);
        Assert.DoesNotContain(made.Warnings, w => w.Code == BuiltIn.PathStartUnclear);
        var expected = new[] { (x, -10.0, 3.0), (20, x, 3), (-x, 10, 3), (-20, -x, 3) }.Select(c => (R(c.Item1), R(c.Item2), R(c.Item3)))
            .OrderBy(c => c.Item1).ThenBy(c => c.Item2).ThenBy(c => c.Item3).ToList();
        Assert.Equal(expected, Centres(PartOf(made)));
    }

    [Fact]
    public async Task A_solid_off_the_loop_keeps_its_offset_and_the_other_way_runs_clockwise()
    {
        // 5 mm out from the front edge's middle, at (0, −15): the start is (0, −10), and each copy is the cube moved as far
        // as the loop goes: (20, 0) − (0, −10) + (0, −15) = (20, −5); then (0, 5); then (−20, −5).
        Assert.Equal([(-20, -5, 3), (0, -15, 3), (0, 5, 3), (20, -5, 3)], Centres(PartOf(await OnLoop(0, -15))));

        // The other way, clockwise from above, from (0, −10): 30 along, (−20, 0); 60, (0, 10); 90, (20, 0).
        Assert.Equal([(-20, 0, 3), (0, -10, 3), (0, 10, 3), (20, 0, 3)], Centres(PartOf(await OnLoop(0, -10, reverse: true))));
    }

    [Fact]
    public async Task A_solid_at_the_loops_middle_is_as_near_two_places_and_says_the_start_may_jump()
    {
        var made = await OnLoop(0, 0);
        var said = Assert.Single(made.Warnings, w => w.Code == BuiltIn.PathStartUnclear);
        Assert.Contains("(0, -10, 2) mm", said.Message, StringComparison.Ordinal);
        Assert.Contains("(0, 10, 2) mm", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Copies_turned_round_a_rounded_loop_start_square_to_it_at_the_solids_place()
    {
        // The loop's corners rounded (radius 3): a 4 mm bar along the front edge's middle, turned with the path. A quarter
        // of the way round (114.85 / 4: 17 along the front, the quarter arc, 7 up the right side) it is at (20, 0), turned a
        // quarter: 1 across X and 4 across Y; half way, at (0, 10), along X again.
        var made = PartOf(await OnLoop(0, -10, turn: true, length: 4, rounded: true));
        var boxes = made.Solids().Select(s => s.Bounds().Value).ToList();
        var side = boxes.Single(b => Math.Abs((b.Minimum.X + b.Maximum.X) / 2 - 20) < 1e-6);
        Assert.Equal(0, (side.Minimum.Y + side.Maximum.Y) / 2, 6);
        Assert.Equal(1, side.Maximum.X - side.Minimum.X, 6);
        Assert.Equal(4, side.Maximum.Y - side.Minimum.Y, 6);
        var back = boxes.Single(b => Math.Abs((b.Minimum.Y + b.Maximum.Y) / 2 - 10) < 1e-6);
        Assert.Equal(4, back.Maximum.X - back.Minimum.X, 6);
    }

    [Fact]
    public async Task The_exported_code_starts_a_loop_where_the_graph_does()
    {
        foreach (var (x, reverse) in new[] { (0.01, false), (-0.01, true) })
        {
            var box = Box(40, 20, 4);
            var cube = Node("op.move", ("shape", Box(1, 1, 1) is var b ? Ref(b) : Up), ("by", Vector(x, -10, 3)));
            var along = Node("op.pattern-path", ("shape", Ref(cube)), ("path", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()")), ("count", Plain(4)),
                ("reverse", new Literal(new BooleanValue(reverse))));
            var graph = Linked(box, b, cube, along);
            var made = PartOf((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[along.Id]);
            var run = Assert.IsAssignableFrom<Part>(ExportTests.Run(Export.CSharpExport.Export(graph)));
            Assert.Equal(Centres(made), Centres(run));
        }
    }

    [Fact]
    public async Task An_open_run_of_edges_starts_at_its_end_nearest_the_solid_whatever_order_and_way_they_were_picked()
    {
        // Two top edges, front then right: an L from (−20, −10) to (20, 10), 60 long. The pin beside the front-left end, at
        // (−25, −10, 2), starts it there: three spread over it at 0, 30 and 60, (−20, −10), (10, −10), (20, 10), so the
        // copies sit at (−25 + 30, −10) and (−25 + 40, 10). Picked in either order, the same; and on a box turned a half
        // turn about the line x = 0, y = −10 (its front edges rebuilt running the other way), the same where they overlap.
        var box = Box(40, 20, 4);
        var n = await Numbers(box);
        foreach (var order in new[] { new[] { n["front"], n["right"] }, [n["right"], n["front"]] })
        {
            var pin = Node("op.move", ("shape", Box(1, 1, 1) is var p ? Ref(p) : Up), ("by", Vector(-25, -10, 2)));
            var made = PartOf(await Last(box, p, pin, Along(pin, Edges(box, order), 3)));
            Assert.Equal([(-25, -10, 2), (5, -10, 2), (15, 10, 2)], Centres(made));
        }

        // Three edges, front, right and back: a U from (−20, −10) round to (−20, 10), 100 long; the pin nearer the front
        // end, so it starts there: at 0, 50 and 100, (−20, −10), (20, 0) and (−20, 10).
        var at = Node("op.move", ("shape", Box(1, 1, 1) is var q ? Ref(q) : Up), ("by", Vector(-25, -12, 2)));
        var three = Along(at, Edges(box, n["front"], n["right"], n["back"]), 3);
        var u = PartOf(await Last(box, q, at, three));
        Assert.Equal([(-25, -12, 2), (-25, 8, 2), (15, -2, 2)], Centres(u));
    }

    [Fact]
    public async Task Edges_that_dont_join_or_that_branch_are_refused_saying_so()
    {
        var box = Box(40, 20, 4);
        var n = await Numbers(box);
        var pin = Box(1, 1, 1);
        var apart = Assert.IsType<ErrorValue>(await Last(box, pin, Along(pin, Edges(box, n["front"], n["back"]), 3)));
        Assert.Equal("swarf.pattern-path", apart.Code);
        Assert.Equal("The path must join end to end into one; its edges make 2 separate pieces.", apart.Message);

        var branch = Assert.IsType<ErrorValue>(await Last(box, pin, Along(pin, Edges(box, n["front"], n["left"], n["upright"]), 3)));
        Assert.Equal("swarf.pattern-path", branch.Code);
        Assert.Equal("The path branches at (-20, -10, 2) mm: three or more of its edges meet there, so it isn't one path.", branch.Message);
    }

    [Fact]
    public async Task A_run_of_edges_with_corners_refuses_turning_and_one_with_tangent_joins_turns()
    {
        var box = Box(40, 20, 4);
        var pin = Box(1, 1, 1);
        var corner = Assert.IsType<ErrorValue>(await Last(box, pin, Along(pin, Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()"), 4, turn: true)));
        Assert.Equal("swarf.path-corner", corner.Code);
        var kept = await Last(box, pin, Along(pin, Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()"), 4));
        Assert.IsType<PartValue>(kept);

        // Its upright edges rounded, the top loop is lines and arcs meeting tangent: turned with it, four copies.
        var round = Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".ParallelTo(Axis.Z)")), ("radius", Mm(3)));
        // The pin off the loop's middle, so no turned copy comes round onto it (half way round a loop symmetric about its
        // middle, a copy of a solid at the middle, turned a half turn, lands on the solid itself).
        var off = Node("op.move", ("shape", Ref(pin)), ("by", Vector(-12, -5, 2)));
        var turned = PartOf(await Last(box, round, pin, off, Along(off, Select("select.edges", Ref(round), ".GroupBy(Axis.Z).Last()"), 4, turn: true)));
        Assert.Equal(4, turned.Solids().Count);
    }

    [Fact]
    public async Task An_edge_path_follows_its_solid_and_one_a_change_above_removed_is_its_selectors_loud_failure()
    {
        // The hole's rim, a circle of radius 3 at the top of a drilled plate, as the path: six pins round it. With the cut
        // switched off the plate has no hole, the rim selects nothing, and the pattern says so, never another path.
        var plate = Box(40, 20, 4);
        var bore = Node("part.cylinder", ("diameter", Mm(6)), ("height", Mm(10)), ("align", Choice("centre")));
        var cut = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(bore)));
        var pin = Node("op.move", ("shape", Box(1, 1, 1) is var b ? Ref(b) : Up), ("by", Vector(3, 0, 2)));
        var rim = Select("select.edges", Ref(cut), ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()");
        var ring = Along(pin, rim, 6);
        Assert.Equal(6, PartOf(await Last(plate, bore, cut, b, pin, ring)).Solids().Count);

        var results = await Run(plate, bore, cut with { Suppressed = true }, b, pin, ring);
        var gone = Assert.IsType<ErrorValue>(results[ring.Id]);
        Assert.Contains("nothing", gone.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_exported_code_runs_an_edge_path_as_the_graph_does()
    {
        // The open L of two top edges and the closed top loop, kept and turned on the rounded loop: the C# gives the same
        // solids, as the run's start and way are the same rule's.
        var box = Box(40, 20, 4);
        var n = await Numbers(box);
        var round = Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".ParallelTo(Axis.Z)")), ("radius", Mm(3)));
        var pin = Node("op.move", ("shape", Box(1, 1, 1) is var b ? Ref(b) : Up), ("by", Vector(-25, -10, 2)));
        foreach (var (path, turn) in new[] { (Edges(box, n["right"], n["front"]), false), (Select("select.edges", Ref(round), ".GroupBy(Axis.Z).Last()"), true) })
        {
            var along = Along(pin, path, 4, turn: turn);
            var graph = Linked(box, round, b, pin, along);
            var made = PartOf((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[along.Id]);
            var run = Assert.IsAssignableFrom<Part>(ExportTests.Run(Export.CSharpExport.Export(graph)));
            Assert.Equal(made.Volume, ((Shape)run).Volume, 6);
            Assert.Equal(Centres(made), Centres(run));
        }
    }

    // ----- 2. As many as fit round a loop

    [Theory]
    [InlineData(7.01, 7)]
    [InlineData(7.5, 7)]
    [InlineData(6.999, 6)]
    [InlineData(7, 7)]
    [InlineData(8, 8)]
    public async Task As_many_as_fit_round_a_loop_leave_every_gap_at_least_the_spacing(double share, int expected)
    {
        // A circle of radius 10, 20π round, the spacing 20π / share: every gap, the last back to the first too, at least it.
        var circle = Sketch("circle c (0, 0) 10\nfix c");
        var pin = Node("op.move", ("shape", Box(0.1, 0.1, 0.1) is var b ? Ref(b) : Up), ("by", Vector(10, 0, 0)));
        var made = PartOf(await Last(circle, b, pin, Along(pin, Ref(circle), 1, "fit", 2 * Math.PI * 10 / share)));
        Assert.Equal(expected, made.Solids().Count);
    }

    // ----- 3. Copies along a path that cross copies other than their neighbours

    [Fact]
    public async Task Copies_across_a_hairpin_warn_and_so_do_a_rows_or_a_rings_that_overlap()
    {
        // Out 30, round a half circle of radius 0.75, back 30: 2 mm cubes 5.2 apart cross the copies across the bend,
        // which aren't their neighbours: twelve of them, 57.2 of the path's 60 + 0.75π. Said, joined or cut.
        var hairpin = Sketch(string.Join('\n', "line a (0, 0) (30, 0)", "arc r (30, 0.75) (30, 0) (30, 1.5)", "line b (30, 1.5) (0, 1.5)", "fix a", "fix r", "fix b"));
        var cube = Box(2, 2, 2);
        var row = await Last(hairpin, cube, Along(cube, Ref(hairpin), 12, "between", 5.2));
        Assert.IsType<PartValue>(row);
        Assert.Contains(row.Warnings, w => w.Code == BuiltIn.CopiesOverlap);
        var plate = Box(80, 20, 1);
        var cut = await Last(hairpin, cube, plate,
            Node("op.pattern-path", ("shape", Ref(cube)), ("path", Ref(hairpin)), ("count", Plain(12)), ("spacing-is", Choice("between")), ("spacing", Mm(5.2)),
                ("result", Choice("cut")), ("target", Ref(plate))));
        Assert.Contains(cut.Warnings, w => w.Code == BuiltIn.CopiesOverlap);

        // A row of 10 mm boxes 5 apart, each crossing the next; eight 2 mm boxes turned about Z 2 mm from it: a row's and a
        // ring's overlapping copies are joined, and said, as a path's are (the owner's ruling, 24 November 2026, which
        // replaced the settled line that they say nothing; PatternOverlapTests has the rest).
        var box = Box(10, 10, 10);
        var line = await Last(box, Node("op.pattern-line", ("shape", Ref(box)), ("count", Plain(3)), ("spacing", Mm(5))));
        Assert.Contains(line.Warnings, w => w.Code == BuiltIn.CopiesOverlap);
        Assert.Equal(2000, PartOf(line).Volume, 6);
        var small = Node("op.move", ("shape", Box(2, 2, 2) is var s ? Ref(s) : Up), ("by", Vector(2, 0, 0)));
        var ring = await Last(s, small, Node("op.pattern-circle", ("shape", Ref(small)), ("count", Plain(8))));
        Assert.Contains(ring.Warnings, w => w.Code == BuiltIn.CopiesOverlap);

        // Along a path, touching is not crossing: three 2 mm cubes 2 apart along a line make a bar, and say nothing.
        var straight = Sketch("line a (0, 0) (40, 0)\nfix a");
        var bar = await Last(straight, cube, Along(cube, Ref(straight), 3, "between", 2));
        Assert.DoesNotContain(bar.Warnings, w => w.Code == BuiltIn.CopiesOverlap);
    }

    // ----- 4. Which way: a sketch's line, a path drawn backwards, an edge rebuilt the other way round

    [Fact]
    public async Task A_sketch_line_as_a_direction_points_by_D10s_rule_and_a_path_runs_as_it_was_drawn()
    {
        // As a Direction, a line drawn from (40, 0) to (0, 0) points +X as one drawn the other way does: the copies run +X.
        foreach (var drawn in new[] { "line a (0, 0) (40, 0)", "line a (40, 0) (0, 0)" })
        {
            var sketch = Sketch(drawn + "\nfix a");
            var pin = Box(1, 1, 1);
            var row = PartOf(await Last(sketch, pin, Node("op.pattern-line", ("shape", Ref(pin)), ("count", Plain(2)),
                ("direction", Pointing(Select("select.edges", Ref(sketch), ""), "plus-x")), ("spacing", Mm(10)))));
            Assert.Equal([(0, 0, 0), (10, 0, 0)], Centres(row));
        }

        // As a path, it runs from where it was drawn from: from (40, 0) back to (0, 0), the copies moved by −20 and −40.
        var backwards = Sketch("line a (40, 0) (0, 0)\nfix a");
        var at = Node("op.move", ("shape", Box(1, 1, 1) is var b ? Ref(b) : Up), ("by", Vector(40, 0, 0)));
        var made = PartOf(await Last(backwards, b, at, Along(at, Ref(backwards), 3)));
        Assert.Equal([(0, 0, 0), (20, 0, 0), (40, 0, 0)], Centres(made));
    }

    [Fact]
    public async Task A_turn_about_an_edge_rebuilt_the_other_way_round_goes_the_same_way()
    {
        // A 40 × 20 × 4 box, and the same box turned a half turn about the vertical line through (0, −10): its top front
        // edge is the same line, rebuilt running the other way. Three pins over 90° about it, and a row along it, land in
        // the same places from either, as an axis from geometry points the way kept for it, not by how the edge was built.
        var pin = Node("op.move", ("shape", Box(1, 1, 1) is var b ? Ref(b) : Up), ("by", Vector(0, -10, 8)));
        List<(double, double, double)>? first = null;
        List<(double, double, double)>? row = null;
        foreach (var turned in new[] { false, true })
        {
            var box = Box(40, 20, 4);
            var base_ = turned
                ? Node("op.rotate", ("shape", Ref(box)), ("axis", Call("axis.through", ("axis", AxisOf("Z")), ("point", Vector(0, -10, 0)))), ("angle", Deg(180)))
                : Node("op.move", ("shape", Ref(box)), ("by", Vector(0, 0, 0)));
            var edge = Pointing(Select("select.edges", Ref(base_), ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y)." + (turned ? "Last()" : "First()")), "plus-x");
            var ring = PartOf(await Last(box, base_, b, pin, Node("op.pattern-circle", ("shape", Ref(pin)), ("count", Plain(3)), ("axis", edge), ("angle", Deg(90)))));
            var line = PartOf(await Last(box, base_, b, pin, Node("op.pattern-line", ("shape", Ref(pin)), ("count", Plain(2)), ("direction", edge), ("spacing", Mm(5)))));
            Assert.Equal(first ??= Centres(ring), Centres(ring));
            Assert.Equal(row ??= Centres(line), Centres(line));
        }
    }
}
