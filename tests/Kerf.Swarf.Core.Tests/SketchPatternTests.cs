using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Patterns and offsets within a sketch (C20, 22 November 2026): nodes of their own whose geometry is worked out from what
/// they copy each time the sketch is solved. Every figure is worked by hand, not by Kerf: a plate less n holes of πr²; a
/// ring of holes' centres by trigonometry; a rectangle's offset by its sides (sharp corners) or by Steiner's formula
/// A + P·d + π·d² (rounded).
/// </summary>
public sealed class SketchPatternTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph, bool caches = true) =>
        await new Evaluator { Caches = caches }.Evaluate(graph, TestContext.Current.CancellationToken);

    private static async Task<Value> Of(Node sketch, bool caches = true) => (await Run(Linked(sketch), caches))[sketch.Id];

    // A plate 100 × 40, its corner at the origin, held there, with a hole of radius 3 at (10, 20), held there.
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
        circle hole (10, 20) 3
        fix hole
        """;

    private static double Area(Value value) => Assert.IsType<SketchValue>(value).Sketch.Faces().Sum(f => f.Area);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public async Task A_line_pattern_of_holes_takes_n_holes_from_the_plate(int count)
    {
        // The plate's face is the plate less every hole; each hole is a face of its own: so the largest face is 4000 − nπ·9.
        var sketch = Sketch(Plate + $"\npattern-line row of hole count {count} spacing 20 mm");
        var value = Assert.IsType<SketchValue>(await Of(sketch));
        var plate = value.Sketch.Faces().Max(f => f.Area);
        Assert.Equal(4000 - count * Math.PI * 9, plate, 6);
        Assert.Equal(count + 1, value.Sketch.Faces().Count);
        if (count == 1)
        {
            Assert.Contains(value.Warnings, w => w.Code == SketchDerived.One);
        }
    }

    [Fact]
    public async Task Each_copy_is_a_value_by_its_number_and_what_it_copies()
    {
        var sketch = Sketch(Plate + "\npattern-line row of hole count 5 spacing 20 mm");
        var value = Assert.IsType<SketchValue>(await Of(sketch));
        var row = Assert.IsType<ListValue>(value.Parts["row"]);
        Assert.Equal(5, row.Items.Count);
        for (var k = 0; k < 5; k++)
        {
            var hole = Assert.IsType<GroupValue>(Assert.IsType<GroupValue>(row.Items[k]).Named["hole"]);
            var centre = Assert.IsType<VectorValue>(hole.Named["center"]);
            Assert.Equal(10 + 20 * k, centre.X, 9);
            Assert.Equal(20, centre.Y, 9);
        }
    }

    [Fact]
    public async Task A_pattern_round_a_circle_puts_each_hole_where_trigonometry_says()
    {
        // Six holes of radius 2 on a circle of radius 20 about the origin, in a disc of radius 40: centres at
        // (20 cos 60k°, 20 sin 60k°), the disc's face π·1600 − 6·π·4.
        var sketch = Sketch("""
            circle rim (0, 0) 40
            coincident rim.center origin
            radius rim = 40 mm
            circle hole (20, 0) 2
            fix hole
            pattern-circle ring of hole count 6 about origin
            """);
        var value = Assert.IsType<SketchValue>(await Of(sketch));
        Assert.Equal(Math.PI * 1600 - 6 * Math.PI * 4, value.Sketch.Faces().Max(f => f.Area), 6);
        var ring = Assert.IsType<ListValue>(value.Parts["ring"]);
        for (var k = 0; k < 6; k++)
        {
            var centre = Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(Assert.IsType<GroupValue>(ring.Items[k]).Named["hole"]).Named["center"]);
            Assert.Equal(20 * Math.Cos(k * Math.PI / 3), centre.X, 9);
            Assert.Equal(20 * Math.Sin(k * Math.PI / 3), centre.Y, 9);
        }
    }

    // A rectangle 40 × 20, fully held.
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

    [Theory]
    // Sharp: the sides carried on until they meet, a rectangle (40 + 2d) × (20 + 2d); inside (40 − 2d) × (20 − 2d).
    [InlineData("outside", false, 2, 44 * 24)]
    [InlineData("inside", false, 2, 36 * 16)]
    [InlineData("outside", false, 5, 50 * 30)]
    // Rounded: Steiner's A + P·d + π·d², A = 800, P = 120.
    [InlineData("outside", true, 2, 800 + 120 * 2 + Math.PI * 4)]
    [InlineData("outside", true, 5, 800 + 120 * 5 + Math.PI * 25)]
    // Rounded inside: the corners close, cut where the sides meet, so sharp again.
    [InlineData("inside", true, 2, 36 * 16)]
    public async Task An_offset_of_a_rectangle_has_the_area_worked_by_hand(string side, bool round, double d, double area)
    {
        var sketch = Sketch(Box + FormattableString.Invariant($"\noffset wall of bottom right top left distance {d} mm {side}{(round ? " round" : "")}"));
        var value = Assert.IsType<SketchValue>(await Of(sketch));
        // Two closed loops: the faces are the inner one and the ring between; together, the outer one's area.
        var faces = value.Sketch.Faces().Select(f => f.Area).ToList();
        Assert.Equal(2, faces.Count);
        var outer = side == "outside" ? area : 800;
        Assert.Equal(outer, faces.Sum(), 6);
        Assert.Equal(Math.Abs(area - 800), faces.Min(), 6); // the ring between the two loops
    }

    [Fact]
    public async Task An_offset_follows_a_change_of_its_distance_and_of_what_it_offsets()
    {
        // The rectangle's top made free and its height held by a dimension: change it, and the offset follows.
        // Written line by line, so the drawing reads the same whatever line endings the source file has.
        var drawing = string.Join('\n',
            "line bottom (0, 0) (40, 0)", "line right (40, 0) (40, 20)", "line top (40, 20) (0, 20)", "line left (0, 20) (0, 0)",
            "coincident bottom.end right.start", "coincident right.end top.start", "coincident top.end left.start", "coincident left.end bottom.start",
            "fix bottom", "vertical left", "vertical right", "horizontal top", "length left = 30 mm",
            "offset wall of bottom right top left distance 3 mm outside");
        var value = Assert.IsType<SketchValue>(await Of(Sketch(drawing)));
        Assert.Equal(46 * 36, value.Sketch.Faces().Sum(f => f.Area), 6);
    }

    [Fact]
    public async Task An_offset_that_would_collapse_is_refused_saying_how_far_would_work()
    {
        // Inside a 40 × 20 rectangle, an offset of 10 leaves no height: refused, the most that works just under 10.
        var value = await Of(Sketch(Box + "\noffset wall of bottom right top left distance 10 mm inside"));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Equal(SketchDerived.Collapses, error.Code);
        Assert.Contains("at most 9.999 mm would work", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("count 2.5 spacing 20 mm", SketchDerived.Whole)]
    [InlineData("count 0 spacing 20 mm", SketchDerived.Whole)]
    [InlineData("count 3 spacing 0 mm", SketchDerived.Same)]
    public async Task A_pattern_that_cant_be_made_is_the_sketchs_error(string sizes, string code)
    {
        var value = await Of(Sketch(Plate + "\npattern-line row of hole " + sizes));
        Assert.Equal(code, Assert.IsType<ErrorValue>(value).Code);
    }

    [Fact]
    public async Task A_line_held_tangent_to_a_copy_stays_tangent_as_the_spacing_changes()
    {
        // A vertical line, its x free, held tangent to copy 3's right side: x = 10 + 3·s + 3.
        foreach (var spacing in new[] { 20.0, 15.0 })
        {
            var sketch = Sketch(Plate + FormattableString.Invariant($"""

                pattern-line row of hole count 5 spacing {spacing} mm
                line post (75, 5) (75, 35) construction
                vertical post
                vdistance post.start post.end = 30 mm
                vdistance bottom.start post.start = 5 mm
                tangent post row[3]/hole
                """));
            var value = Assert.IsType<SketchValue>(await Of(sketch));
            var post = Assert.IsType<GroupValue>(value.Parts["post"]);
            Assert.Equal(10 + 3 * spacing + 3, Assert.IsType<VectorValue>(post.Named["start"]).X, 6);
        }
    }

    [Fact]
    public async Task What_is_held_to_a_copy_the_count_no_longer_makes_is_an_error_naming_it()
    {
        var value = await Of(Sketch(Plate + """

            pattern-line row of hole count 4 spacing 20 mm
            point p (90, 30)
            coincident p row[4]/hole.center
            """));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Equal(SketchNodes.CopyGone, error.Code);
        Assert.Contains("row[4]/hole", error.Message, StringComparison.Ordinal);
        Assert.Contains("copies are 1 to 3", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Copies_add_no_freedom()
    {
        // A free circle has three freedoms; patterned, the sketch still has three.
        var value = await Of(Sketch("circle c (0, 0) 2\npattern-line row of c count 4 spacing 10 mm"));
        var free = Assert.Single(value.Warnings, w => w.Code == ConstrainedSketches.NotFullyConstrained);
        Assert.Contains("3 degrees of freedom", free.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_line_pattern_of_a_line_pattern_is_a_grid()
    {
        // Three across, two up: six holes, 4000 − 6π·9.
        var value = Assert.IsType<SketchValue>(await Of(Sketch(Plate + "\npattern-line row of hole count 3 spacing 20 mm\npattern-line grid of row count 2 spacing 10 mm angle 90°")));
        Assert.Equal(4000 - 6 * Math.PI * 9, value.Sketch.Faces().Max(f => f.Area), 6);
        var grid = Assert.IsType<ListValue>(value.Parts["grid"]);
        var copied = Assert.IsType<ListValue>(Assert.IsType<GroupValue>(grid.Items[1]).Named["row"]);
        var centre = Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(Assert.IsType<GroupValue>(copied.Items[2]).Named["hole"]).Named["center"]);
        Assert.Equal(50, centre.X, 9);
        Assert.Equal(30, centre.Y, 9);
    }

    [Fact]
    public async Task The_cache_gives_what_the_uncached_evaluator_gives_as_the_count_changes()
    {
        foreach (var count in new[] { 5, 6, 2, 12, 1, 5 })
        {
            var sketch = Sketch(Plate + $"\npattern-line row of hole count {count} spacing 7 mm");
            var cached = Area(await Of(sketch));
            var oracle = Area(await Of(sketch, caches: false));
            Assert.Equal(oracle, cached);
        }
    }

    [Fact]
    public async Task A_fillet_on_the_edge_extruded_from_copy_3_keeps_its_pick_as_the_count_grows_and_warns_when_the_copy_goes()
    {
        // A plate 100 × 40 × 5 centred on the origin, holes of radius 3 cut from x = −40, 20 apart: copy 3's is at x = 20,
        // its hole's top rim picked by a rule of the top edges' groups along X (the group whose edges are all copy 3's rim,
        // found at a count of 5), filleted 0.5.
        Graph At(int count, int group)
        {
            var box = Box(100, 40, 5);
            var sketch = Sketch($"circle hole (-40, 0) 3\nfix hole\npattern-line row of hole count {count} spacing 20 mm");
            var plate = Node("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(5)), ("extent", Choice("symmetric")), ("result", Choice("cut")), ("target", Ref(box)));
            var fillet = Node("op.fillet", ("edges", Select(Operations.BuiltIn.SelectEdges, Ref(plate), $".GroupBy(Axis.Z).Last().GroupBy(Axis.X)[{group}]")), ("radius", Mm(0.5)));
            return Linked(box, sketch, plate, fillet);
        }

        // Made at a count of 5, what it picked remembered as the app remembers a pick; then only the pattern's count changed,
        // as a maker changes it.
        Graph? first = null;
        PartValue? drilled = null;
        for (var g = 0; g < 12 && first is null; g++)
        {
            var trying = At(5, g);
            drilled = Assert.IsType<PartValue>((await Run(trying))[trying.Nodes[2].Id]);
            var trial = (Selector)trying.Nodes[3].Arguments["edges"];
            if (Operations.BuiltIn.Select(drilled.Part, trial.Selects, trial.Steps!) is EdgesValue { Edges.Count: > 0 } rim &&
                rim.Edges.All(e => Math.Abs(e.Center().X - 20) < 3.01 && Math.Abs(e.Center().Y) < 3.01))
            {
                first = trying;
            }
        }

        Assert.NotNull(first);
        var picking = (Selector)first.Nodes[3].Arguments["edges"];
        var expect = Expected(drilled!.Part, picking.Selects, picking.Steps!);
        Assert.NotNull(expect);
        var made = first.Replace(first.Nodes[3].WithArgument("edges", picking with { Expect = expect }));
        var sketch = made.Nodes[1];
        var row = SketchNodes.NodesOf(sketch).First(SketchNodes.IsDerived);
        Graph With(int count) => made.Replace(SketchNodes.With(sketch, row.Id, r => r.WithArgument("count", Plain(count))));

        var six = With(6);
        var grown = (await Run(six))[six.Nodes[^1].Id];
        Assert.True(grown is PartValue, (grown as ErrorValue)?.Message);
        Assert.DoesNotContain(grown.Warnings, w => w.Code == Operations.BuiltIn.SelectionChanged);
        // Count 3: copies 1 and 2 only, and what is nearest that point is another edge, or none: said, never quiet.
        var three = With(3);
        var shrunk = (await Run(three))[three.Nodes[^1].Id];
        Assert.True(shrunk is ErrorValue || shrunk.Warnings.Any(w => w.Code == Operations.BuiltIn.SelectionChanged), shrunk.Summary);
    }

    // A hole held on a fixed line at y = 0, its x free (one freedom).
    private static string Free(params string[] more) => string.Join('\n', ["line base (-50, 0) (100, 0)", "fix base", "circle hole (5, 0) 2", "radius hole = 2 mm",
                                                                          "on hole.center base", .. more]);

    [Theory]
    // A distance from the hole to its own first copy: always true, and it would pin the hole by itself.
    [InlineData("pattern-line row of hole count 2 spacing 10 mm", "distance hole.center row[1]/hole.center = 10 mm")]
    // Copy 2 on a fixed line at x = 25: it would hold the hole at x = 5 through its own copy.
    [InlineData("pattern-line row of hole count 3 spacing 10 mm", "line post (25, -10) (25, 10)\nfix post\non row[2]/hole.center post")]
    // A hole symmetric with its own copy, tangent to its own copy, and an offset's curve dimensioned from its own source.
    [InlineData("pattern-line row of hole count 3 spacing 10 mm", "symmetric hole.center row[1]/hole.center about base")]
    [InlineData("pattern-line row of hole count 3 spacing 10 mm", "line t (0, 5) (40, 5) construction\ntangent t row[1]/hole\ntangent t hole")]
    public async Task A_copy_held_to_what_moves_its_own_original_is_refused_saying_so(string pattern, string held)
    {
        var value = await Of(Sketch(Free(pattern, held)));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Equal(SketchDerived.HeldToItsSource, error.Code);
        Assert.Contains("follows", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("conflict", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_offsets_curve_dimensioned_from_its_own_source_is_refused()
    {
        var drawing = string.Join('\n',
            "line bottom (0, 0) (40, 0)", "line right (40, 0) (40, 20)", "line top (40, 20) (0, 20)", "line left (0, 20) (0, 0)",
            "coincident bottom.end right.start", "coincident right.end top.start", "coincident top.end left.start", "coincident left.end bottom.start",
            "fix bottom", "fix left", "horizontal top", "vertical right", "offset wall of bottom right top left distance 2 mm outside",
            "distance wall/top.start top = 2 mm");
        Assert.Equal(SketchDerived.HeldToItsSource, Assert.IsType<ErrorValue>(await Of(Sketch(drawing))).Code);
    }

    [Theory]
    // Each a sketch whose freedoms are counted by hand, with what is held to a copy free of what the copy follows.
    // The free hole (1) patterned: 1.
    [InlineData(1, "pattern-line row of hole count 4 spacing 10 mm")]
    // A point held on copy 3's centre, nothing else on it: the point follows, adding none: 1.
    [InlineData(1, "pattern-line row of hole count 4 spacing 10 mm", "point p (40, 3)", "coincident p row[3]/hole.center")]
    // A free line tangent to copy 2 (4 freedoms less 1): 1 + 3.
    [InlineData(4, "pattern-line row of hole count 4 spacing 10 mm", "line t (20, 5) (40, 5)", "tangent t row[2]/hole")]
    // A fixed point and a free point at 6 mm from copy 1, on a fixed vertical line: 1 + 0.
    [InlineData(1, "pattern-line row of hole count 4 spacing 10 mm", "line v (-20, -10) (-20, 10)", "fix v", "point q (-20, 3)", "on q v", "distance q row[1]/hole.center = 40 mm")]
    // A grid of the row (a line pattern of a line pattern): still the hole's one freedom.
    [InlineData(1, "pattern-line row of hole count 3 spacing 10 mm", "pattern-line grid of row count 2 spacing 10 mm angle 90°")]
    // A circle pattern about a fixed point, and a free point held to copy 2: 1.
    [InlineData(1, "pattern-circle ring of hole count 4 about base.start", "point r (0, 50)", "coincident r ring[2]/hole.center")]
    public async Task What_is_free_is_counted_exactly_where_copies_are_held_only_to_free_geometry(int free, params string[] more)
    {
        var value = Assert.IsType<SketchValue>(await Of(Sketch(Free(more))));
        var notice = Assert.Single(value.Warnings, w => w.Code == ConstrainedSketches.NotFullyConstrained);
        Assert.Contains($"{free} degree{(free == 1 ? "" : "s")} of freedom", notice.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_fixed_source_patterned_with_what_is_held_to_its_copies_is_fully_constrained()
    {
        var value = Assert.IsType<SketchValue>(await Of(Sketch(Plate + "\npattern-line row of hole count 4 spacing 20 mm\npoint p (49, 21)\ncoincident p row[2]/hole.center")));
        Assert.DoesNotContain(value.Warnings, w => w.Code == ConstrainedSketches.NotFullyConstrained);
        var p = Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(value.Parts["p"]).Named["at"]);
        Assert.Equal((50.0, 20.0), (Math.Round(p.X, 9), Math.Round(p.Y, 9)));
    }

    [Theory]
    // A 40 × 20 rectangle with a 0.71 mm chamfer at one corner, 2 inside: the chamfer drops out, the sides meet: 36 × 16.
    [InlineData("chamfer", 2, 36 * 16)]
    // A rounded rectangle 40 × 20, corners of radius 2, offset 3 inside: each arc drops out, sharp corners: (40 − 6)(20 − 6).
    [InlineData("rounded", 3, 34 * 14)]
    public async Task An_offset_past_a_small_corner_drops_it_and_the_neighbours_meet(string kind, double d, double area)
    {
        var drawing = kind == "chamfer"
            ? string.Join('\n', "line bottom (0, 0) (39.29, 0)", "line cut (39.29, 0) (40, 0.71)", "line right (40, 0.71) (40, 20)", "line top (40, 20) (0, 20)",
                "line left (0, 20) (0, 0)", "fix bottom", "fix cut", "fix right", "fix top", "fix left",
                FormattableString.Invariant($"offset wall of bottom cut right top left distance {d} mm inside"))
            : string.Join('\n', "line bottom (2, 0) (38, 0)", "arc br (38, 2) (38, 0) (40, 2)", "line right (40, 2) (40, 18)", "arc tr (38, 18) (40, 18) (38, 20)",
                "line top (38, 20) (2, 20)", "arc tl (2, 18) (2, 20) (0, 18)", "line left (0, 18) (0, 2)", "arc bl (2, 2) (0, 2) (2, 0)",
                "fix bottom", "fix right", "fix top", "fix left", "fix br", "fix tr", "fix tl", "fix bl",
                FormattableString.Invariant($"offset wall of bottom br right tr top tl left bl distance {d} mm inside"));
        var value = Assert.IsType<SketchValue>(await Of(Sketch(drawing)));
        Assert.Contains(value.Sketch.Faces(), f => Math.Abs(f.Area - area) < 1e-6);
        var wall = Assert.IsType<GroupValue>(value.Parts["wall"]);
        Assert.True(wall.Named.ContainsKey("bottom") && wall.Named.ContainsKey("top"));
        Assert.False(wall.Named.ContainsKey(kind == "chamfer" ? "cut" : "br"));
    }

    [Fact]
    public async Task Outward_offsets_are_as_they_were_and_a_whole_loop_gone_is_still_refused()
    {
        var value = Assert.IsType<SketchValue>(await Of(Sketch(Box + "\noffset wall of bottom right top left distance 2 mm outside")));
        Assert.Equal(44 * 24, value.Sketch.Faces().Sum(f => f.Area), 6);
        var gone = Assert.IsType<ErrorValue>(await Of(Sketch(Box + "\noffset wall of bottom right top left distance 12 mm inside")));
        Assert.Equal(SketchDerived.Collapses, gone.Code);
    }

    [Fact]
    public async Task A_pattern_held_to_a_model_edge_whose_shape_is_suppressed_is_off_with_it_not_an_error()
    {
        var box = Box(60, 40, 10) with { Suppressed = true };
        var sketch = Node(Operations.Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes));
        sketch = ModelEdges.Add(sketch, Select(Operations.BuiltIn.SelectEdges, Ref(box), ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"), "left").Sketch;
        sketch = SketchNodes.Add(sketch, ["circle hole (-20, 0) 2", "radius hole = 2 mm", "distance hole.center left = 10 mm", "fix hole.center",
                                          "pattern-line row of hole count 3 spacing 8 mm"]).Sketch!;
        var results = await Run(Linked(box, sketch));
        Assert.Equal(new OffValue(box.Id, null), results[sketch.Id]);
    }

    [Fact]
    public async Task The_order_of_its_nodes_and_a_warm_or_cold_cache_give_the_same_answer()
    {
        // The same sketch, its constraints in two orders, each worked out by the caching evaluator twice and the one that
        // caches nothing once: the post held tangent to copy 3 lands at x = 10 + 3·20 + 3 every time.
        var a = Plate + "\npattern-line row of hole count 5 spacing 20 mm\nline post (75, 5) (75, 35) construction\nvertical post\n" +
                "vdistance post.start post.end = 30 mm\nvdistance bottom.start post.start = 5 mm\ntangent post row[3]/hole";
        var lines = Plate.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        var b = string.Join('\n', [.. lines.Where(l => l.StartsWith("line", StringComparison.Ordinal) || l.StartsWith("circle", StringComparison.Ordinal)),
                                   .. lines.Where(l => !l.StartsWith("line", StringComparison.Ordinal) && !l.StartsWith("circle", StringComparison.Ordinal)).Reverse()]) +
                "\npattern-line row of hole count 5 spacing 20 mm\nline post (75, 5) (75, 35) construction\n" +
                "tangent post row[3]/hole\nvdistance bottom.start post.start = 5 mm\nvdistance post.start post.end = 30 mm\nvertical post";
        foreach (var text in new[] { a, b })
        {
            foreach (var caches in new[] { true, true, false })
            {
                var value = Assert.IsType<SketchValue>(await Of(Sketch(text.Replace("\r", "", StringComparison.Ordinal)), caches));
                Assert.Equal(73, Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(value.Parts["post"]).Named["start"]).X, 6);
                Assert.Equal(4000 - 5 * Math.PI * 9, value.Sketch.Faces().Max(f => f.Area), 6);
            }
        }
    }

    [Fact]
    public async Task A_copy_gone_names_the_pattern_whose_count_leaves_it_out()
    {
        // grid[1]/row[2]/hole with row's count cut to 2: row leaves it out, not grid.
        var value = await Of(Sketch(Plate + "\npattern-line row of hole count 2 spacing 20 mm\npattern-line grid of row count 3 spacing 5 mm angle 90°\npoint p (50, 25)\ncoincident p grid[1]/row[2]/hole.center"));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Equal(SketchNodes.CopyGone, error.Code);
        Assert.Contains("row's count is 2, so its copies are 1 to 1", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("pattern-circle ring of hole count 4 angle 400°", SketchDerived.Angle)]
    [InlineData("pattern-line row of hole count 3 spacing 0.000001 mm", SketchDerived.Same)]
    public async Task An_angle_past_a_turn_and_a_spacing_within_the_drawings_precision_are_said_by_their_own_codes(string pattern, string code)
    {
        Assert.Equal(code, Assert.IsType<ErrorValue>(await Of(Sketch(Plate + "\n" + pattern))).Code);
    }

    [Fact]
    public async Task An_open_chains_left_is_the_same_whatever_order_its_curves_are_listed_in()
    {
        var chain = "line a (0, 0) (10, 0)\nline b (10, 0) (10, 10)\ncoincident a.end b.start\nfix a\nfix b\n";
        var one = Assert.IsType<SketchValue>(await Of(Sketch(chain + "offset w of a b distance 1 mm left")));
        var two = Assert.IsType<SketchValue>(await Of(Sketch(chain + "offset w of b a distance 1 mm left")));
        static double Y(SketchValue v) => Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(Assert.IsType<GroupValue>(v.Parts["w"]).Named["a"]).Named["start"]).Y;
        Assert.Equal(Y(one), Y(two), 9);
        Assert.Equal(1, Y(one), 9); // from a's free end, going along a: its left is up
    }

    [Fact]
    public void The_text_form_reads_back_to_the_same_nodes()
    {
        var text = Plate + "\npattern-line row of hole count 5 spacing 20 mm whole angle 30°\npattern-circle ring of hole count 6 about hole.center\n" +
                   "offset wall of bottom right top left distance 2 mm inside round";
        var sketch = Sketch(text);
        var written = SketchNodes.Text(sketch);
        Assert.Null(written.Problem);
        var again = SketchNodes.WithText(sketch, written.Text).Sketch!;
        Assert.Equal(SketchNodes.Text(again).Text, written.Text);
        Assert.Contains("pattern-line row of hole count 5 spacing 20 mm angle 30° whole", written.Text, StringComparison.Ordinal);
        Assert.Contains("pattern-circle ring of hole count 6 about hole.center", written.Text, StringComparison.Ordinal);
        Assert.Contains("offset wall of bottom right top left distance 2 mm inside round", written.Text, StringComparison.Ordinal);
    }
}
