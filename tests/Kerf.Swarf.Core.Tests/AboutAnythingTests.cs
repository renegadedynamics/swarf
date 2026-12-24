using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Patterns and mirrors about any plane or axis and along a path (phase 3's feature depth, 22 November 2026): a mirror
/// about a face, midway between two faces and about a sketch's plane; a ring about a bore's axis; a row along a face's
/// normal or a slanted direction, by step or first to last; copies along a path, keeping their orientation or turning
/// with it. Every figure is worked by hand here, never read back from Kerf: reflections and turns by their formulae, a
/// path's length by integrating its own curve.
/// </summary>
public sealed class AboutAnythingTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(params Node[] nodes) =>
        await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);

    private static async Task<Value> Last(params Node[] nodes) => (await Run(nodes))[nodes[^1].Id];

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    // Each solid's box centre, in order along X then Y then Z, to a millionth.
    private static List<(double X, double Y, double Z)> Centres(Part part) =>
        [.. part.Solids().Select(s => s.Bounds().Value).Select(b => (Round((b.Minimum.X + b.Maximum.X) / 2), Round((b.Minimum.Y + b.Maximum.Y) / 2), Round((b.Minimum.Z + b.Maximum.Z) / 2)))
                         .OrderBy(c => c.Item1).ThenBy(c => c.Item2).ThenBy(c => c.Item3)];

    private static double Round(double x) => Math.Round(x, 6) is var r && r == 0 ? 0 : Math.Round(x, 6);

    private static void Near(double expected, double actual, string what, double within = 1e-6) =>
        Assert.True(Math.Abs(expected - actual) <= within, $"{what}: {actual}, not {expected}");

    // ----- Mirror about any plane

    [Fact]
    public async Task A_mirror_about_a_face_follows_the_face_when_the_part_grows()
    {
        // A 10 × 4 × 4 box from x = 0 to 10, mirrored about its own right face (x = 10) and joined: 0 to 20, twice the volume.
        foreach (var (length, right) in new[] { (10.0, 10.0), (14.0, 14.0) })
        {
            var box = Box(length, 4, 4);
            var moved = Node("op.move", ("shape", Up), ("by", Vector(length / 2, 0, 0)));
            var face = Select("select.faces", Ref(moved), ".GroupBy(Axis.X).Last()");
            var whole = PartOf(await Last(box, moved, Node("op.mirror", ("shape", Ref(moved)), ("plane", face), ("result", Choice("join")), ("target", Ref(moved)))));
            Near(2 * length * 16, whole.Volume, "volume");
            Near(0, whole.Shape.Bounds().Value.Minimum.X, "from");
            Near(2 * right, whole.Shape.Bounds().Value.Maximum.X, "to");
        }
    }

    [Fact]
    public async Task A_plane_between_a_plates_top_and_bottom_lies_midway_and_mirrors_a_boss_under_it()
    {
        // A plate 20 × 10 × 6 from z = 0 to 6, a boss 2 × 2 × 2 on it from z = 6 to 8. Midway is z = 3; the boss reflected
        // about it runs from 2·3 − 8 = −2 to 2·3 − 6 = 0, under the plate, and joined to the plate adds its 8 mm³.
        var plate = Node("op.move", ("shape", Box(20, 10, 6) is var b ? Ref(b) : Up), ("by", Vector(0, 0, 3)));
        var boss = Box(2, 2, 2);
        var on = Node("op.move", ("shape", Ref(boss)), ("by", Vector(0, 0, 7)));
        var faces = Select("select.faces", Ref(plate), ".ParallelTo(Axis.Z)");
        var between = Node("plane.between", ("faces", faces));
        var mirror = Node("op.mirror", ("shape", Ref(on)), ("plane", Ref(between)), ("result", Choice("join")), ("target", Ref(plate)));
        var results = await Run(b, plate, boss, on, between, mirror);
        var plane = Assert.IsType<PlaneValue>(results[between.Id]).Plane;
        Near(3, Math.Abs(plane.Origin.Z), "midway");
        Near(1, Math.Abs(plane.ZDirection.Z), "level");
        var made = PartOf(results[mirror.Id]);
        Near(1200 + 8, made.Volume, "volume");
        Near(-2, made.Shape.Bounds().Value.Minimum.Z, "under the plate");
        Near(6, made.Shape.Bounds().Value.Maximum.Z, "the plate's top");
    }

    [Fact]
    public async Task Two_faces_that_arent_parallel_or_arent_two_are_refused_saying_so()
    {
        var box = Box(10, 10, 10);
        var top = Node("plane.between", ("faces", Select("select.faces", Ref(box), ".GroupBy(Axis.Z).Last()")));
        var one = Assert.IsType<ErrorValue>(await Last(box, top));
        Assert.Equal("swarf.not-a-plane", one.Code);
        Assert.Contains("it was given 1 face", one.Message);

        // A side and the front: a right angle apart.
        var two = Node("plane.between", ("faces", Select("select.faces", Ref(box), ".Numbered(0, 2)")));
        var e = Assert.IsType<ErrorValue>(await Last(box, two));
        Assert.Equal(Planes.FacesNotParallel, e.Code);
        Assert.Contains("90°", e.Message);
    }

    [Fact]
    public async Task A_mirror_about_a_sketchs_plane_follows_the_sketch()
    {
        // A sketch moved up to z = 10: its plane is XY + 10, and a 10 mm cube standing from 0 to 10 mirrors to 10 to 20.
        var cube = Node("op.move", ("shape", Box(10, 10, 10) is var b ? Ref(b) : Up), ("by", Vector(0, 0, 5)));
        var sketch = Rect(4, 4);
        var up = Node("op.move", ("shape", Ref(sketch)), ("by", Vector(0, 0, 10)));
        var plane = Node("plane.of-sketch", ("sketch", Ref(up)));
        var mirror = Node("op.mirror", ("shape", Ref(cube)), ("plane", Ref(plane)));
        var made = PartOf((await Run(b, cube, sketch, up, plane, mirror))[mirror.Id]);
        Near(10, made.Shape.Bounds().Value.Minimum.Z, "from");
        Near(20, made.Shape.Bounds().Value.Maximum.Z, "to");
    }

    // ----- Circular patterns about any axis

    [Fact]
    public async Task A_ring_of_pins_turns_about_a_bores_axis_and_follows_the_bore()
    {
        // A bore of diameter 6 at (cx, 0) through a plate; a 2 mm pin at (cx + 10, 0), four round the bore's axis: at
        // (cx ± 10, 0) and (cx, ± 10), each a quarter turn about the vertical line through (cx, 0).
        foreach (var cx in new[] { 20.0, 26.0 })
        {
            var plate = Box(80, 40, 4);
            var bore = Node("part.cylinder", ("diameter", Mm(6)), ("height", Mm(10)), ("align", Choice("centre")));
            var at = Node("op.move", ("shape", Ref(bore)), ("by", Vector(cx, 0, 0)));
            var drilled = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(at)));
            var pin = Box(2, 2, 2);
            var placed = Node("op.move", ("shape", Ref(pin)), ("by", Vector(cx + 10, 0, 10)));
            var axis = Pointing(Select("select.faces", Ref(drilled), ".Where(GeomType.Cylinder)"), "plus-z");
            var ring = Node("op.pattern-circle", ("shape", Ref(placed)), ("count", Plain(4)), ("axis", axis));
            var made = PartOf((await Run(plate, bore, at, drilled, pin, placed, ring))[ring.Id]);
            Near(32, made.Volume, "four pins");
            Assert.Equal([(cx - 10, 0, 10), (cx, -10, 10), (cx, 10, 10), (cx + 10, 0, 10)], Centres(made));
        }
    }

    [Fact]
    public async Task A_flat_face_given_as_an_axis_is_its_normal_through_its_centre_pointing_up()
    {
        // The top face of a box centred on the origin, 10 mm on a side: the line x = y = 0, pointing up (+Z); the bottom
        // face gives the same line, the same way (the way kept, +Z), though its normal is out of the solid, down.
        var box = Box(10, 10, 10);
        foreach (var steps in new[] { ".GroupBy(Axis.Z).Last()", ".GroupBy(Axis.Z).First()" })
        {
            var axis = Node("axis.of-face", ("face", Select("select.faces", Ref(box), steps)), ("points", Choice("plus-z")));
            var value = Assert.IsType<AxisValue>(await Last(box, axis));
            Near(1, value.Axis.Direction.Z, "up");
            Near(0, value.Axis.Origin.X, "x");
            Near(0, value.Axis.Origin.Y, "y");
        }
    }

    // ----- Line patterns along any direction

    [Fact]
    public async Task A_row_runs_along_a_faces_normal_and_first_to_last_divides_the_spacing()
    {
        // Three 10 mm cubes up the top face's normal, 10 apart: a 10 × 10 × 30 bar from z = −5 to 25, one solid of 3000 mm³.
        // First to last 20 mm is the same row: 20 / (3 − 1) = 10 between.
        foreach (var (spacing, spread) in new[] { (10.0, "between"), (20.0, "whole") })
        {
            var box = Box(10, 10, 10);
            var top = Pointing(Select("select.faces", Ref(box), ".GroupBy(Axis.Z).Last()"), "plus-z");
            var row = PartOf(await Last(box, Node("op.pattern-line", ("shape", Ref(box)), ("count", Plain(3)), ("direction", top), ("spacing", Mm(spacing)),
                ("spacing-is", Choice(spread)))));
            Near(3000, row.Volume, "volume");
            Near(-5, row.Shape.Bounds().Value.Minimum.Z, "from");
            Near(25, row.Shape.Bounds().Value.Maximum.Z, "to");
        }
    }

    [Fact]
    public async Task A_row_along_a_slanted_direction_steps_by_the_spacing_along_its_unit()
    {
        // Along (3, 4, 0), 5 mm apart: each copy moved by (3, 4, 0), a 3-4-5 triangle; negative spacing runs back.
        foreach (var (spacing, x, y) in new[] { (5.0, 3.0, 4.0), (-5.0, -3.0, -4.0) })
        {
            var pin = Box(1, 1, 1);
            var along = Call("axis.along", ("point", Vector(0, 0, 0)), ("direction", Vector(3, 4, 0)));
            var row = PartOf(await Last(pin, Node("op.pattern-line", ("shape", Ref(pin)), ("count", Plain(2)), ("direction", along), ("spacing", Mm(spacing)))));
            Assert.Equal(x < 0 ? [(x, y, 0), (0, 0, 0)] : [(0, 0, 0), (x, y, 0)], Centres(row));
        }
    }

    [Fact]
    public async Task A_line_patterns_step_is_refused_naming_what_it_is_now()
    {
        // Said as a file holding it is read (GraphCheck), naming the parameters that say it now.
        var pin = Box(1, 1, 1);
        var e = Assert.IsType<ErrorValue>(await Last(pin, Node("op.pattern-line", ("shape", Ref(pin)), ("step", Vector(10, 0, 0)))));
        Assert.Contains("has no parameter \"step\"", e.Message);
        Assert.StartsWith("step is now direction", BuiltIn.RenamedParameter("op.pattern-line", "step"), StringComparison.Ordinal);
    }

    // ----- Along a path

    // A path from (0, 0) along X to (20, 0), then a quarter arc of radius 10 about (20, 10) up to (30, 10): tangent where
    // they meet, 20 + 5π long.
    private static Node LineAndArc() => Sketch(string.Join('\n', "line a (0, 0) (20, 0)", "arc r (20, 10) (20, 0) (30, 10)", "fix a", "fix r"));

    // The path's point a length along it, from its own definition (never Kerf's): on the line, then round the arc.
    private static (double X, double Y) OnLineAndArc(double s) =>
        s <= 20 ? (s, 0) : ((s - 20) / 10 is var phi ? (20 + 10 * Math.Sin(phi), 10 - 10 * Math.Cos(phi)) : default);

    // The same path's length by summing a million chords of its own definition.
    private static double LineAndArcLength()
    {
        const int n = 1_000_000;
        var total = 0.0;
        var (px, py) = (0.0, 0.0);
        for (var k = 1; k <= n; k++)
        {
            // Walk the curve by its own parameter: the line over the first half, the arc's angle over the second.
            var u = (double)k / n;
            var (x, y) = u <= 0.5 ? (40 * u, 0.0) : ((u - 0.5) * Math.PI is var phi ? (20 + 10 * Math.Sin(phi), 10 - 10 * Math.Cos(phi)) : default);
            total += Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
            (px, py) = (x, y);
        }

        return total;
    }

    [Fact]
    public async Task Copies_spread_along_the_whole_path_by_its_true_length_keeping_their_orientation()
    {
        var length = LineAndArcLength();
        Near(20 + 5 * Math.PI, length, "the path's length", 1e-6);
        // Five evenly from start to end: a quarter of the length apart. A 2 × 2 × 2 pin centred on the origin, the path's
        // start, so each copy's centre is the path's point there.
        var path = LineAndArc();
        var pin = Box(2, 2, 2);
        var pattern = Node("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(path)), ("count", Plain(5)));
        var made = PartOf((await Run(path, pin, pattern))[pattern.Id]);
        var expected = Enumerable.Range(0, 5).Select(k => OnLineAndArc(k * length / 4)).Select(p => (Round(p.X), Round(p.Y), 0.0)).OrderBy(c => c.Item1).ThenBy(c => c.Item2).ToList();
        Assert.Equal(expected, Centres(made));
        Near(5 * 8, made.Volume, "five pins");
    }

    [Fact]
    public async Task Copies_turned_with_the_path_turn_as_its_tangent_does()
    {
        // A 4 × 2 × 2 bar along X at the start; at the end of the quarter arc the path runs along +Y, so the last copy is
        // turned a quarter: 2 wide in X, 4 in Y, centred on (30, 10). Kept, it is 4 wide in X there.
        foreach (var turn in new[] { false, true })
        {
            var path = LineAndArc();
            var bar = Box(4, 2, 2);
            var pattern = Node("op.pattern-path", ("shape", Ref(bar)), ("path", Ref(path)), ("count", Plain(2)), ("turn", new Literal(new BooleanValue(turn))));
            var made = PartOf((await Run(path, bar, pattern))[pattern.Id]);
            var last = made.Solids().Select(s => s.Bounds().Value).OrderBy(b => b.Minimum.X).Last();
            Near(30, (last.Minimum.X + last.Maximum.X) / 2, "x");
            Near(10, (last.Minimum.Y + last.Maximum.Y) / 2, "y");
            Near(turn ? 2 : 4, last.Maximum.X - last.Minimum.X, "across X");
            Near(turn ? 4 : 2, last.Maximum.Y - last.Minimum.Y, "across Y");
        }
    }

    [Fact]
    public async Task On_a_closed_path_the_whole_path_spreads_them_evenly_round_the_last_short_of_the_first()
    {
        // A circle of radius 20 about the origin; a pin on it at its start, (20, 0). Three round it, 120° apart: at
        // 20 (cos 120°, ± sin 120°) = (−10, ± 17.320508), never a fourth back on the first.
        var circle = Sketch("circle c (0, 0) 20\nfix c");
        var pin = Box(2, 2, 2);
        var placed = Node("op.move", ("shape", Ref(pin)), ("by", Vector(20, 0, 0)));
        var pattern = Node("op.pattern-path", ("shape", Ref(placed)), ("path", Ref(circle)), ("count", Plain(3)));
        var made = PartOf((await Run(circle, pin, placed, pattern))[pattern.Id]);
        var y = Round(20 * Math.Sin(2 * Math.PI / 3));
        Assert.Equal([(-10, -y, 0), (-10, y, 0), (20, 0, 0)], Centres(made));
    }

    [Fact]
    public async Task A_spacing_too_long_for_the_path_a_closed_path_wrapped_and_turning_at_a_corner_are_refused()
    {
        var pin = Box(1, 1, 1);
        // 20 + 5π ≈ 35.71 mm of path: four copies 12 mm apart need 36.
        var path = LineAndArc();
        var e = Assert.IsType<ErrorValue>(await Last(path, pin, Node("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(path)), ("count", Plain(4)),
            ("spacing-is", Choice("between")), ("spacing", Mm(12)))));
        Assert.Equal("swarf.path-too-short", e.Code);
        Assert.Contains("need 36 mm of path", e.Message);

        // Round a circle 2π·10 ≈ 62.83 mm: eleven 6.3 mm apart need 63 mm, past the first.
        var circle = Sketch("circle c (0, 0) 10\nfix c");
        e = Assert.IsType<ErrorValue>(await Last(circle, pin, Node("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(circle)), ("count", Plain(11)),
            ("spacing-is", Choice("between")), ("spacing", Mm(6.3)))));
        Assert.Equal("swarf.path-wraps", e.Code);

        // A square's outline has corners: kept orientation is fine, turning is refused naming a corner.
        var square = Rect(20, 20);
        var kept = await Last(square, pin, Node("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(square)), ("count", Plain(4))));
        Assert.IsType<PartValue>(kept);
        e = Assert.IsType<ErrorValue>(await Last(square, pin, Node("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(square)), ("count", Plain(4)),
            ("turn", new Literal(new BooleanValue(true))))));
        Assert.Equal("swarf.path-corner", e.Code);
    }

    [Fact]
    public async Task As_many_as_fit_counts_them_from_the_spacing_and_copies_that_cross_warn()
    {
        // 20 + 5π ≈ 35.71: 0, 10, 20 and 30 mm along, four.
        var path = LineAndArc();
        var pin = Box(1, 1, 1);
        var fit = PartOf(await Last(path, pin, Node("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(path)), ("spacing-is", Choice("fit")), ("spacing", Mm(10)))));
        Assert.Equal(4, fit.Solids().Count);

        // 3 mm bars 1 mm apart along the line cross their neighbours, and the first the third (−1.5 to 1.5 against 0.5 to 3.5).
        var bar = Box(3, 1, 1);
        var crossing = await Last(path, bar, Node("op.pattern-path", ("shape", Ref(bar)), ("path", Ref(path)), ("count", Plain(3)), ("spacing-is", Choice("between")),
            ("spacing", Mm(1))));
        Assert.Contains(crossing.Warnings, w => w.Code == BuiltIn.CopiesOverlap && w.Message.Contains("numbers 1 and 2, 1 and 3, 2 and 3", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_path_patterns_count_of_one_and_copies_that_cut_nothing_say_so()
    {
        var path = LineAndArc();
        var pin = Box(1, 1, 1);
        var one = await Last(path, pin, Node("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(path)), ("count", Plain(1))));
        Assert.Contains(one.Warnings, w => w.Code == BuiltIn.PatternOne);

        // A plate under the line only: the copies along the arc (x > 21) cut nothing, and say which.
        var plate = Node("op.move", ("shape", Box(20, 4, 4) is var b ? Ref(b) : Up), ("by", Vector(10, 0, 0)));
        var cut = await Last(path, pin, b, plate, Node("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(path)), ("count", Plain(5)), ("result", Choice("cut")),
            ("target", Ref(plate))));
        Assert.Contains(cut.Warnings, w => w.Code == BuiltIn.CutMissed);
    }

    [Fact]
    public async Task A_pick_on_the_last_copy_follows_the_last_and_one_on_the_fifth_fails_when_there_are_four_and_made_by_names_the_copies()
    {
        // Pins 10 apart along a 40 mm line, five, the fifth at x = 40. A pick is a rule (C14): "the top edge furthest along
        // X" is the last copy's, whatever the count, so with four it is the fourth's, at x = 30 + 1, which was
        // there before and wasn't chosen, so it is said (C14, as the owner asked, 24 December 2026; D6 once took it for the same). "The fifteenth group of top edges
        // along X" (each pin has three: its two sides and its middle) is the fifth pin's, and with four there is none: the
        // fillet fails, saying so, never quietly rounding another pin.
        var path = Sketch("line a (0, 0) (40, 0)\nfix a");
        var pin = Node("op.move", ("shape", Box(2, 2, 2) is var b ? Ref(b) : Up), ("by", Vector(0, 0, 1)));
        var row = Node("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(path)), ("count", Plain(5)), ("spacing-is", Choice("between")), ("spacing", Mm(10)));
        var last = Selecting("select.edges", Ref(row), ".GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()");
        var fifth = Node("op.fillet", ("edges", Select("select.edges", Ref(row), ".GroupBy(Axis.Z).Last().GroupBy(Axis.X)[14]")), ("radius", Mm(0.2)));
        var graph = await Filled(Linked(path, b, pin, row, last, fifth));
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Near(41, Assert.IsType<EdgesValue>(results[last.Id]).Edges.Single().Center().X, "the fifth's edge");
        Assert.IsType<PartValue>(results[fifth.Id]);

        var fewer = graph.Replace(graph[row.Id].WithArgument("count", Plain(4)));
        results = await new Evaluator().Evaluate(fewer, TestContext.Current.CancellationToken);
        var now = Assert.IsType<EdgesValue>(results[last.Id]);
        Near(31, now.Edges.Single().Center().X, "the fourth's edge");
        Assert.Contains("where another like it was", Assert.Single(now.Warnings, w => w.Code == BuiltIn.SelectionChanged).Message, StringComparison.Ordinal);
        Assert.IsType<ErrorValue>(results[fifth.Id]);

        // What the pattern made, as every pattern's: the copies it brought in, not the solid it was given (Kerf's record of
        // the join), so a made-by step names four pins' faces of the five, 24.
        var made = Node("select.faces", ("select", new Selector(Selection.Selects.Faces, Ref(row), Selection.SelectorSteps.Of([new Selection.MadeByStep(Ref(row))]), null)));
        var faces = (await new Evaluator().Evaluate(Linked(path, b, pin, row, made), TestContext.Current.CancellationToken))[made.Id];
        Assert.Equal(24, Assert.IsType<FacesValue>(faces).Count);
    }

    [Fact]
    public async Task A_suppressed_path_pattern_hands_on_its_solid_and_a_mirror_whose_plane_is_off_is_off_with_it()
    {
        // HandingOn's rule, unchanged: a pattern joined to its solid hands that solid on; a plane node has no base, so a
        // Mirror about it, suppressed, is off with it, never mirrored about some other plane.
        var path = LineAndArc();
        var pin = Box(2, 2, 2);
        var row = Node("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(path)), ("count", Plain(5)), ("result", Choice("join")), ("target", Ref(pin))) with { Suppressed = true };
        var results = await Run(path, pin, row);
        var handed = Assert.IsType<OffValue>(results[row.Id]);
        Assert.Same(results[pin.Id], handed.Passed);

        var plate = Box(20, 10, 6);
        var between = Node("plane.between", ("faces", Select("select.faces", Ref(plate), ".ParallelTo(Axis.Z)"))) with { Suppressed = true };
        var mirror = Node("op.mirror", ("shape", Ref(plate)), ("plane", Ref(between)));
        results = await Run(plate, between, mirror);
        Assert.IsType<OffValue>(results[mirror.Id]);
    }

    // The graph's last result, and its exported C# compiled and run: the same solid.
    private static async Task Same(params Node[] nodes)
    {
        var graph = Linked(nodes);
        var made = PartOf((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[nodes[^1].Id]);
        var code = CSharpExport.Export(graph);
        var run = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
        Near(made.Volume, run.Volume, "volume", 1e-6 * made.Volume);
        var (a, b) = (made.Shape.Bounds().Value, run.Shape.Bounds().Value);
        foreach (var (x, y, what) in new[] { (a.Minimum.X, b.Minimum.X, "min x"), (a.Minimum.Y, b.Minimum.Y, "min y"), (a.Minimum.Z, b.Minimum.Z, "min z"), (a.Maximum.X, b.Maximum.X, "max x"),
                                             (a.Maximum.Y, b.Maximum.Y, "max y"), (a.Maximum.Z, b.Maximum.Z, "max z") })
        {
            Near(x, y, what);
        }
    }

    [Fact]
    public async Task The_exported_code_gives_the_same_solids()
    {
        // Along the path, turned and kept, spread and a spacing apart.
        foreach (var (turn, spread) in new[] { (true, "whole"), (false, "between"), (false, "fit") })
        {
            var path = LineAndArc();
            var bar = Box(4, 2, 2);
            await Same(path, bar, Node("op.pattern-path", ("shape", Ref(bar)), ("path", Ref(path)), ("count", Plain(4)), ("spacing-is", Choice(spread)),
                ("spacing", Mm(8)), ("turn", new Literal(new BooleanValue(turn)))));
        }

        // Mirrored midway between a plate's top and bottom; a row along a slanted axis, first to last; a ring about a face's normal.
        var plate = Box(20, 10, 6);
        var boss = Node("op.move", ("shape", Box(2, 2, 2) is var b ? Ref(b) : Up), ("by", Vector(0, 0, 4)));
        var between = Node("plane.between", ("faces", Select("select.faces", Ref(plate), ".ParallelTo(Axis.Z)")));
        await Same(plate, b, boss, between, Node("op.mirror", ("shape", Ref(boss)), ("plane", Ref(between)), ("result", Choice("join")), ("target", Ref(plate))));

        var pin = Box(1, 1, 1);
        await Same(pin, Node("op.pattern-line", ("shape", Ref(pin)), ("count", Plain(4)),
            ("direction", Call("axis.along", ("point", Vector(1, 2, 3)), ("direction", Vector(1, 1, 1)))), ("spacing", Mm(9)),
            ("spacing-is", Choice("whole"))));

        var disc = Node("part.cylinder", ("diameter", Mm(30)), ("height", Mm(4)), ("align", Choice("centre")));
        var peg = Node("op.move", ("shape", Box(2, 2, 2) is var p ? Ref(p) : Up), ("by", Vector(10, 0, 3)));
        await Same(disc, p, peg, Node("op.pattern-circle", ("shape", Ref(peg)), ("count", Plain(5)), ("axis", Pointing(Select("select.faces", Ref(disc), ".GroupBy(Axis.Z).Last()"), "plus-z"))));
    }
}
