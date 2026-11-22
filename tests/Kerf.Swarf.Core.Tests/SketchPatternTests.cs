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
