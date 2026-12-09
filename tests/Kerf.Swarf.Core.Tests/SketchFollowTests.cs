using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Sketching;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Following a sketch's model edges step by step (D11, C20; <see cref="SketchFollow"/>), as the solve is given the sketch:
/// the model edges where they now are, the drawing where it was stored, and where the model edges were then. The app and
/// the exported code both run this code, so these are what both give. Each answer is worked by hand in its test: where the
/// plate is turned or slid, the drawing is held to its edges alone, so the answer is the drawing as stored, exactly
/// solved, turned and slid with them.
/// </summary>
public sealed class SketchFollowTests
{
    // The 60 × 40 plate's top left and front edges, as stored: left from (−30, −20) to (−30, 20), front from (−30, −20) to
    // (30, −20).
    private static readonly SketchFollow.Was[] Plate =
    [
        new("left", Start: new(-30, -20), End: new(-30, 20)),
        new("front", Start: new(-30, -20), End: new(30, -20)),
    ];

    // A place on the plate grown by a scale and turned by degrees about a centre, then slid.
    private static Point2D Turned(Point2D p, double degrees, Point2D about, Point2D by, double scale = 1)
    {
        var (c, s) = (Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));
        var (x, y) = (scale * (p.X - about.X), scale * (p.Y - about.Y));
        return new Point2D(about.X + c * x - s * y + by.X, about.Y + s * x + c * y + by.Y);
    }

    // A direction on the plate turned by degrees.
    private static Point2D Turn(double x, double y, double degrees)
    {
        var (c, s) = (Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));
        return new Point2D(c * x - s * y, s * x + c * y);
    }

    // The sketch with the plate's edges grown, turned and slid so, the drawing as given: the origin, and the left, front and
    // right edges (the last stored only where the sketch is given the edges with it, as RightToo).
    private static ConstrainedSketch OnThePlate(double degrees, Point2D about, Point2D by, Func<ConstrainedSketch, ConstrainedSketch> drawing, double scale = 1)
    {
        Point2D T(double x, double y) => Turned(new Point2D(x, y), degrees, about, by, scale);
        return drawing(new ConstrainedSketch(Kerf.Modeling.Plane.XY)
            .Point("origin", new(0, 0)).Reference("origin")
            .Line("left", T(-30, -20), T(-30, 20)).Reference("left")
            .Line("front", T(-30, -20), T(30, -20)).Reference("front")
            .Line("right", T(30, -20), T(30, 20)).Reference("right"));
    }

    private static readonly SketchFollow.Was[] RightToo = [.. Plate, new("right", Start: new(30, -20), End: new(30, 20))];

    // Followed, with nothing said, and the solves written to the test's output and checked against the most stated.
    private static SketchSolution Quietly(ConstrainedSketch sketch, string what, int most, SketchFollow.Was[]? was = null)
    {
        var followed = SketchFollow.Follow(sketch, was ?? Plate);
        TestContext.Current.TestOutputHelper?.WriteLine($"{what}: {followed.Solves} solves");
        Assert.True(followed.Stopped is null, $"{what}: {followed.Stopped?.Words} ({followed.Stopped?.Detail})");
        Assert.True(followed.Troubles.Length == 0, $"{what}: {string.Join(" | ", followed.Troubles.Select(t => t.Words))}");
        Assert.True(followed.Solves <= most, $"{what}: {followed.Solves} solves, where at most {most} are expected");
        return followed.Solved.Value;
    }

    private static void Near(Point2D expected, Point2D actual, string what) =>
        Assert.True(Math.Abs(expected.X - actual.X) < 1e-6 && Math.Abs(expected.Y - actual.Y) < 1e-6,
            $"{what}: ({actual.X}, {actual.Y}), not ({expected.X}, {expected.Y})");

    // ----- Two answers close together (the fifth review's fault 1): the first step is tiny, and each step after it is
    // trusted by how well it was predicted, so neither lands on the other answer.

    [Fact]
    public void A_hole_whose_two_answers_are_1_264_mm_apart_follows_the_plate_slid_5_mm_on_the_answer_it_was_drawn_on()
    {
        // Radius 10, 20 mm from left.start and 19.99 mm from left: x = −30 + 19.99 = −10.01, and y = −20 ± √(20² − 19.99²)
        // = −20 ± 0.632377, the two answers 1.265 mm apart either side of the corner's level. Drawn and stored above it, at
        // (−10.01, −19.368). The plate slid 5 mm along y: left.start at (−30, −15), so the hole at (−10.01, −15 + 0.632377),
        // not the mirror answer below the corner, (−10.01, −15.632).
        var sketch = OnThePlate(0, new(0, 0), new(0, 5), s => s
            .Circle("h", new(-10.01, -19.368), 10)
            .Distance("d1", "h.center", "left.start", 20).Distance("d2", "h.center", "left", 19.99).Radius("r1", "h", 10));
        var solved = Quietly(sketch, "the near answers' hole slid 5", 20);
        Near(new(-10.01, -15 + Math.Sqrt(400 - 19.99 * 19.99)), solved.Position("h.center"), "the near answers' hole");
    }

    public static TheoryData<double, int> Slides => new() { { 5, 20 }, { 300, 26 } };

    [Theory]
    [MemberData(nameof(Slides))]
    public void A_hole_whose_two_answers_are_0_894_mm_apart_follows_the_plate_slid_along_its_edge(double by, int most)
    {
        // Radius 3, 10 mm from left.start and 9.99 from left: (−20.01, −20 ± √(100 − 99.8001)) = (−20.01, −20 ± 0.447102);
        // drawn above, at (−20.01, −19.553). Slid along the edge by 5 or 300: (−20.01, −20 + by + 0.447102).
        var sketch = OnThePlate(0, new(0, 0), new(0, by), s => s
            .Circle("h", new(-20.01, -19.553), 3)
            .Distance("d1", "h.center", "left.start", 10).Distance("d2", "h.center", "left", 9.99).Radius("r1", "h", 3));
        var solved = Quietly(sketch, $"the 0.894 mm hole slid {by}", most);
        Near(new(-20.01, -20 + by + Math.Sqrt(100 - 9.99 * 9.99)), solved.Position("h.center"), $"slid {by}");
    }

    public static TheoryData<double, double, double, double, double, int> Turns => new()
    {
        // degrees, the centre turned about, then a slide, and the most solves stated; the centres the plate's, its corner,
        // (500, 300), and (500, 0), 500 mm from it.
        { 30, 0, 0, 0, 0, 26 }, { -30, 0, 0, 0, 0, 26 }, { 60, 0, 0, 0, 0, 34 }, { 89, 0, 0, 0, 0, 47 },
        { 30, -30, -20, 0, 0, 27 }, { -30, -30, -20, 0, 0, 27 }, { 60, -30, -20, 0, 0, 35 }, { 89, -30, -20, 0, 0, 47 },
        { 30, 500, 300, 0, 0, 30 }, { -30, 500, 300, 0, 0, 30 }, { 60, 500, 300, 0, 0, 38 }, { 89, 500, 300, 0, 0, 51 },
        { 30, 500, 0, 0, 0, 30 }, { -30, 500, 0, 0, 0, 30 }, { 60, 500, 0, 0, 0, 38 }, { 89, 500, 0, 0, 0, 50 },
        { 0, 0, 0, 1000, 3000, 29 },
    };

    [Theory]
    [MemberData(nameof(Turns))]
    public void A_hole_whose_two_answers_are_0_2_mm_apart_follows_the_plate_turned_or_slid_far(double degrees, double cx, double cy, double dx, double dy, int most)
    {
        // Radius 3, 5.001 mm from left.start and 5 from left: (−25, −20 ± √(5.001² − 5²)) = (−25, −20 ± 0.1000005), 0.2 mm
        // apart; drawn above, at (−25, −19.9). Held to the left edge alone, it turns and slides with it: the drawing's answer
        // turned and slid as the plate is.
        var sketch = OnThePlate(degrees, new(cx, cy), new(dx, dy), s => s
            .Circle("h", new(-25, -19.9), 3)
            .Distance("d1", "h.center", "left.start", 5.001).Distance("d2", "h.center", "left", 5).Radius("r1", "h", 3));
        var what = $"the 0.2 mm hole turned {degrees}° about ({cx}, {cy}), slid ({dx}, {dy})";
        var solved = Quietly(sketch, what, most);
        Near(Turned(new(-25, -20 + Math.Sqrt(5.001 * 5.001 - 25)), degrees, new(cx, cy), new(dx, dy)), solved.Position("h.center"), what);
    }

    // ----- The review's large cases, each still exactly where its relations put it

    public static TheoryData<string, double, double, double, double, double, double, int> Large => new()
    {
        // name, degrees, the centre turned or grown about, the slide, the scale, and the most solves stated.
        { "moved 300", 0, 0, 0, 300, 0, 1, 26 },
        { "moved 3,000", 0, 0, 0, 3000, 0, 1, 29 },
        { "moved 30,000", 0, 0, 0, 30000, 0, 1, 33 },
        { "grown tenfold", 0, 0, 0, 0, 0, 10, 26 },
        { "grown a hundredfold", 0, 0, 0, 0, 0, 100, 30 },
        { "shrunk to a tenth", 0, 0, 0, 0, 0, 0.1, 23 },
        { "turned 30° about the centre", 30, 0, 0, 0, 0, 1, 26 },
        { "turned 60° about the centre", 60, 0, 0, 0, 0, 1, 34 },
        { "turned 89° about the centre", 89, 0, 0, 0, 0, 1, 47 },
        { "turned 30° about (500, 300)", 30, 500, 300, 0, 0, 1, 30 },
        { "turned 60° about (500, 300)", 60, 500, 300, 0, 0, 1, 38 },
        { "turned 89° about (500, 300)", 89, 500, 300, 0, 0, 1, 51 },
        // The check of the fifth round's fault 4: size must not matter.
        { "moved 84 m", 0, 0, 0, 84000, 0, 1, 34 },
        { "moved 1 km", 0, 0, 0, 1e6, 0, 1, 38 },
        { "made 170,000 long and wide", 0, 0, 0, 0, 0, 170000.0 / 60, 34 },
        { "made 500 m long and wide and turned 30°", 30, 0, 0, 0, 0, 500000.0 / 60, 94 },
        { "turned 30° about (500,000, 0)", 30, 500000, 0, 0, 0, 1, 40 },
    };

    [Theory]
    [MemberData(nameof(Large))]
    public void A_hole_held_10_mm_from_two_edges_is_10_mm_from_each_however_far_they_go(string name, double degrees, double cx, double cy, double dx, double dy,
        double scale, int most)
    {
        // Drawn at (−20, −10), 10 mm in from the left and front edges, stored so: wherever the corner (−30, −20) goes, the hole
        // is 10 mm in from each edge, the corner's place plus (10, 10) turned with the plate.
        var sketch = OnThePlate(degrees, new(cx, cy), new(dx, dy), s => s
            .Circle("h", new(-20, -10), 3).Distance("d1", "h.center", "left", 10).Distance("d2", "h.center", "front", 10).Radius("r1", "h", 3), scale);
        var solved = Quietly(sketch, $"two-edge hole {name}", most);
        var corner = Turned(new(-30, -20), degrees, new(cx, cy), new(dx, dy), scale);
        var inward = Turn(10, 10, degrees);
        Near(new(corner.X + inward.X, corner.Y + inward.Y), solved.Position("h.center"), name);
    }

    [Fact]
    public void A_hole_of_radius_0_05_held_to_two_edges_follows_them_3000_mm()
    {
        // 0.5 mm in from each edge, radius 0.05: at (−29.5, −19.5); the plate moved 3,000 along x, at (2970.5, −19.5).
        var sketch = OnThePlate(0, new(0, 0), new(3000, 0), s => s
            .Circle("h", new(-29.5, -19.5), 0.05).Distance("d1", "h.center", "left", 0.5).Distance("d2", "h.center", "front", 0.5).Radius("r1", "h", 0.05));
        Near(new(2970.5, -19.5), Quietly(sketch, "radius 0.05 moved 3,000", 29).Position("h.center"), "the small hole");
    }

    [Fact]
    public void A_circle_tangent_to_an_edge_follows_it_3000_mm_on_its_side()
    {
        // Radius 3, tangent to the left edge inside the plate and level with the origin: centre (−27, 0); moved 3,000 along x,
        // (2973, 0).
        var sketch = OnThePlate(0, new(0, 0), new(3000, 0), s => s
            .Circle("c", new(-27, 0), 3).Tangent("t1", "c", "left").Radius("r1", "c", 3).Horizontal("h1", "c.center", "origin"));
        Near(new(2973, 0), Quietly(sketch, "tangent circle moved 3,000", 29).Position("c.center"), "the tangent circle");
    }

    [Fact]
    public void Two_points_symmetric_about_a_turning_edge_turn_with_it_each_on_its_own_side()
    {
        // p 5 mm in from the left edge and 10 from the front, (−25, −10); q its mirror in the left edge, (−35, −10). The plate
        // turned 60° about its centre: each is its place turned so.
        var sketch = OnThePlate(60, new(0, 0), new(0, 0), s => s
            .Point("p", new(-25, -10)).Point("q", new(-35, -10))
            .Distance("d1", "p", "left", 5).Distance("d2", "p", "front", 10).Symmetric("s1", "p", "q", "left"));
        var solved = Quietly(sketch, "symmetric about a turning edge", 34);
        Near(Turned(new(-25, -10), 60, new(0, 0), new(0, 0)), solved.Position("p"), "p");
        Near(Turned(new(-35, -10), 60, new(0, 0), new(0, 0)), solved.Position("q"), "q");
    }

    [Fact]
    public void A_midpoint_between_two_edges_moving_opposite_ways_stays_between_them()
    {
        // A construction line from the left edge to the right, level, 10 mm from the front; p its middle: on the plate (0, −10).
        // Grown tenfold about the origin, the left edge at −300 and the right at 300, the front at −200: p at (0, −190).
        var sketch = OnThePlate(0, new(0, 0), new(0, 0), s => s
            .Line("m", new(-30, -10), new(30, -10)).Point("p", new(0, -10))
            .On("o1", "m.start", "left").On("o2", "m.end", "right").Horizontal("h1", "m").Distance("d1", "m.start", "front", 10).Midpoint("mp", "p", "m"), 10);
        Near(new(0, -190), Quietly(sketch, "midpoint between edges grown tenfold", 26, RightToo).Position("p"), "p");
    }

    [Fact]
    public void A_lever_whose_short_arm_is_held_to_an_edge_swings_its_long_arm_a_hundred_times_as_far()
    {
        // An arm 100 long from a pivot fixed at (−29.134, 0); a point a on it 1 mm from the pivot, held on the left edge: a at
        // (−30, 0.5), the arm's end at the pivot plus 100 × (a − pivot) = (−115.734, 50). The plate moved 0.5 along x: the left
        // edge at −29.5, a at (−29.5, √(1 − 0.366²)), and the end a hundred times as far from the pivot.
        var pivot = new Point2D(-29.134, 0);
        var sketch = OnThePlate(0, new(0, 0), new(0.5, 0), s => s
            .Line("arm", pivot, new(-115.734, 50)).Point("a", new(-30, 0.5))
            .Fix("f1", "arm.start", pivot).Length("l1", "arm", 100).On("o1", "a", "arm").Distance("d1", "a", "arm.start", 1).On("o2", "a", "left"));
        var solved = Quietly(sketch, "the lever", 34);
        var (ax, ay) = (-29.5 - pivot.X, Math.Sqrt(1 - (-29.5 - pivot.X) * (-29.5 - pivot.X)));
        Near(new(pivot.X + 100 * ax, 100 * ay), solved.Position("arm.end"), "the lever's end");
    }

    [Fact]
    public void A_line_tangent_to_a_rim_that_grows_tenfold_stays_tangent_on_its_side()
    {
        // A rim about the origin, radius 5 then 50; a line 80 long from a fixed point (100, 0), tangent to it above: at an angle
        // α from the x axis back towards the rim, sin α = r / 100, its end at (100 − 80 cos α, 80 sin α).
        static Point2D End(double r) => new(100 - 80 * Math.Sqrt(1 - r * r / 10000), 80 * r / 100);
        var sketch = new ConstrainedSketch(Kerf.Modeling.Plane.XY)
            .Circle("rim", new(0, 0), 50).Reference("rim")
            .Line("t", new(100, 0), End(5)).Fix("f1", "t.start", new(100, 0)).Tangent("t1", "t", "rim").Length("l1", "t", 80);
        var solved = Quietly(sketch, "the tangent line to a fast rim", 26, [new("rim", Center: new(0, 0), Radius: 5)]);
        Near(End(50), solved.Position("t.end"), "the tangent line's end");
    }

    // ----- Continuity decides whether there is an answer; a sign decides whether to say something (the fifth review's
    // fault 3)

    // A model line y = k, stored at k = 5 and now at k = −5, and the origin.
    private static ConstrainedSketch AcrossTheLevel(Func<ConstrainedSketch, ConstrainedSketch> drawing) =>
        drawing(new ConstrainedSketch(Kerf.Modeling.Plane.XY)
            .Point("origin", new(0, 0)).Reference("origin")
            .Line("edge", new(-50, -5), new(50, -5)).Reference("edge"));

    private static readonly SketchFollow.Was[] FromAbove = [new("edge", Start: new(-50, 5), End: new(50, 5))];

    [Fact]
    public void An_arc_whose_sweep_passes_a_half_turn_on_an_unbroken_path_is_followed_and_nothing_is_said()
    {
        // About a centre fixed at (0, 0), radius 10, its start held level with the centre at (10, 0), its end on the line y = k:
        // at (−√(100 − k²), k), one answer all the way, the sweep 150° at k = 5 and 210° at k = −5. Its bulge, a sign Kerf
        // keeps for a flip, changes at k = 0; the path is unbroken, so it is taken, and an arc grown past a half turn is the
        // same arc, longer: nothing is said.
        var sketch = AcrossTheLevel(s => s
            .Arc("a", new(0, 0), new(10, 0), new(-Math.Sqrt(75), 5))
            .Fix("f1", "a.center", new(0, 0)).Radius("r1", "a", 10).Horizontal("h1", "a.start", "a.center").On("o1", "a.end", "edge"));
        var solved = Quietly(sketch, "the arc past a half turn", 69, FromAbove);
        Near(new(-Math.Sqrt(75), -5), solved.Position("a.end"), "the arc's end");
        Near(new(10, 0), solved.Position("a.start"), "the arc's start");
    }

    [Fact]
    public void Two_lines_whose_joint_passes_level_with_their_far_ends_turn_their_corner_the_other_way_and_say_so()
    {
        // Far ends fixed at (−20, 0) and (20, 0), the joint on the line y = k and level with the origin: (0, k), one answer
        // all the way. At k = 0 the two are one straight line and their corner turns the other way: the path is unbroken, so
        // it is taken, and said, as the corner the maker drew now turns the other way.
        var sketch = AcrossTheLevel(s => s
            .Line("a", new(-20, 0), new(0, 5)).Line("b", new(0, 5), new(20, 0))
            .Fix("f1", "a.start", new(-20, 0)).Fix("f2", "b.end", new(20, 0)).Coincident("c1", "a.end", "b.start")
            .On("o1", "a.end", "edge").Vertical("v1", "a.end", "origin"));
        var followed = SketchFollow.Follow(sketch, FromAbove);
        TestContext.Current.TestOutputHelper?.WriteLine($"the joint past level: {followed.Solves} solves");
        Assert.Null(followed.Stopped);
        Near(new(0, -5), followed.Solved.Value.Position("a.end"), "the joint");
        var said = Assert.Single(followed.Troubles);
        Assert.Equal(SketchFollow.Flipped, said.Code);
        Assert.Equal("The corner where a and b meet, at (0, -5), now turns the other way from how it was drawn: the two went through a straight line as the " +
                     "sketch followed its model edges", said.Words);
        Assert.Equal(["a", "b"], said.Geometry);
        Assert.True(followed.Solves <= 68, $"{followed.Solves} solves");
    }

    // ----- The check of the fifth round (21 November 2026)

    [Fact]
    public void An_arc_whose_end_passes_over_its_start_is_followed_and_says_so()
    {
        // About a centre fixed at (0, 0), radius 10, its start held level at (10, 0), its end on the line y = k: drawn at k = −5
        // with a sweep of 330°, its end at (8.660, −5); at k = 6 its end is at (8, 6), the sweep 36.87°: on the way the end went
        // past the start, the sweep through a whole turn. Kerf's one-shot solve says it bulges the other way; following says
        // so too, in its own words, where an arc only passing a half turn says nothing.
        var sketch = new ConstrainedSketch(Kerf.Modeling.Plane.XY)
            .Line("edge", new(-50, 6), new(50, 6)).Reference("edge")
            .Arc("a", new(0, 0), new(10, 0), new(Math.Sqrt(75), -5))
            .Fix("f1", "a.center", new(0, 0)).Radius("r1", "a", 10).Horizontal("h1", "a.start", "a.center").On("o1", "a.end", "edge");
        var followed = SketchFollow.Follow(sketch, [new("edge", Start: new(-50, -5), End: new(50, -5))]);
        TestContext.Current.TestOutputHelper?.WriteLine($"the arc past its start: {followed.Solves} solves");
        Assert.Null(followed.Stopped);
        Near(new(8, 6), followed.Solved.Value.Position("a.end"), "the arc's end");
        var said = Assert.Single(followed.Troubles);
        Assert.Equal(SketchFollow.Flipped, said.Code);
        Assert.Equal("a now sweeps 36.87°, where it was drawn sweeping 330°: its end went past its start, its sweep through a whole turn, as the sketch " +
                     "followed its model edges", said.Words);
        Assert.Equal(["a"], said.Geometry);
        Assert.True(followed.Solves <= 93, $"{followed.Solves} solves");
    }

    [Fact]
    public void A_corner_that_turns_because_the_maker_typed_its_angles_sign_is_no_news_of_following()
    {
        // a horizontal, 5 right of and 20 above left.start, 20 long; b joined at a's end, 10 long, at 30° to a as drawn, typed
        // −30°; the left edge moved 0.01 mm. The corner turns the other way because the maker typed the angle's sign, as the
        // angle passes 0°: nothing is said, and b ends at a's end plus 10 (cos 30°, −sin 30°).
        var sketch = OnThePlate(0, new(0, 0), new(0.01, 0), s => s
            .Line("a", new(-25, 0), new(-5, 0)).Line("b", new(-5, 0), new(-5 + 10 * Math.Cos(Math.PI / 6), 5))
            .HorizontalDistance("hd", "left.start", "a.start", 5).VerticalDistance("vd", "left.start", "a.start", 20).Horizontal("h1", "a").Length("la", "a", 20)
            .Coincident("c1", "a.end", "b.start").Length("lb", "b", 10).Angle("an", "a", "b", Angle.FromDegrees(-30)));
        var solved = Quietly(sketch, "the corner typed the other way", 27);
        Near(new(-4.99 + 10 * Math.Cos(Math.PI / 6), -5), solved.Position("b.end"), "b's end");
    }

    [Fact]
    public void A_sketch_with_no_answer_of_its_own_where_its_edges_now_are_is_its_own_error_not_followings()
    {
        // A hole fixed at (−20, −10) and 10 mm from the left edge as drawn, its distance typed 12, while only the front edge
        // moves (3 mm): the fix and the distance conflict whatever following does. The error is Kerf's, the sketch's own.
        var sketch = OnThePlate(0, new(0, 0), new(0, 0), s => s
            .Circle("h", new(-20, -10), 3).Fix("f", "h.center", new(-20, -10)).Distance("d1", "h.center", "left", 12).Radius("r1", "h", 3));
        var front = sketch.Entities.Single(e => e.Id == "front");
        var followed = SketchFollow.Follow(sketch, [new("left", Start: new(-30, -20), End: new(-30, 20)), new("front", Start: new(-30, -23), End: new(30, -23))]);
        Assert.Null(followed.Stopped);
        Assert.False(followed.Solved.TryGetValue(out _));
        Assert.Contains("conflict", followed.Solved.Error!.Message, StringComparison.Ordinal);
        Assert.NotNull(front);

        // A drawing that doesn't solve as stored (a line both horizontal and vertical): its own error, Kerf's.
        var bad = OnThePlate(0, new(0, 0), new(5, 0), s => s.Line("l", new(-20, -10), new(-10, -5)).Horizontal("h1", "l").Vertical("v1", "l").Length("ll", "l", 10));
        var own = SketchFollow.Follow(bad, Plate);
        Assert.Null(own.Stopped);
        Assert.False(own.Solved.TryGetValue(out _));
    }

    [Fact]
    public void A_slot_Kerf_can_place_only_to_about_a_thousandth_follows_its_edges()
    {
        // Semicircular ends of radius 4, each arc's start held vertical over its centre, the top and bottom horizontal and
        // tangent, the centres 10 mm in from the left and right edges, level with the origin: on the 60 plate (−20, 0) and
        // (20, 0); Kerf places it only to within about 0.0013 mm (sketching.ambiguous). The plate made 30 long: (−5, 0) and
        // (5, 0); 40 long: (−10, 0) and (10, 0); moved 0.01: each 0.01 along. Each follows, its trust allowing for how loosely
        // Kerf places it, where every step was halved and none doubled until the bound.
        ConstrainedSketch Slot(double half, double by) => new ConstrainedSketch(Kerf.Modeling.Plane.XY)
            .Point("origin", new(0, 0)).Reference("origin")
            .Line("left", new(-half + by, -20), new(-half + by, 20)).Reference("left").Line("right", new(half + by, -20), new(half + by, 20)).Reference("right")
            .Line("top", new(-20, 4), new(20, 4)).Arc("e2", new(20, 0), new(20, -4), new(20, 4)).Line("bottom", new(20, -4), new(-20, -4)).Arc("e1", new(-20, 0), new(-20, 4), new(-20, -4))
            .Coincident("c1", "top.end", "e2.end").Coincident("c2", "e2.start", "bottom.start").Coincident("c3", "bottom.end", "e1.end").Coincident("c4", "e1.start", "top.start")
            .Tangent("t1", "top", "e2").Tangent("t2", "bottom", "e2").Tangent("t3", "bottom", "e1").Tangent("t4", "top", "e1")
            .Horizontal("h1", "top").Horizontal("h2", "bottom").Vertical("v1", "e1.start", "e1.center").Vertical("v2", "e2.start", "e2.center")
            .Radius("r1", "e1", 4).Radius("r2", "e2", 4).Distance("d1", "e1.center", "left", 10).Distance("d2", "e2.center", "right", 10).Horizontal("h3", "e1.center", "origin");
        SketchFollow.Was[] was = [new("left", Start: new(-30, -20), End: new(-30, 20)), new("right", Start: new(30, -20), End: new(30, 20))];
        foreach (var (half, by, x) in new[] { (15.0, 0.0, 5.0), (20, 0, 10), (30, 0.01, 20.01) })
        {
            var followed = SketchFollow.Follow(Slot(half, by), was);
            TestContext.Current.TestOutputHelper?.WriteLine($"the slot, half {half}, by {by}: {followed.Solves} solves");
            Assert.True(followed.Stopped is null, followed.Stopped?.Words);
            var c = followed.Solved.Value.Position("e2.center");
            Assert.True(Math.Abs(c.X - x) < 0.01 && Math.Abs(c.Y) < 0.01, $"({c.X}, {c.Y})");
            Assert.True(followed.Solves <= 22, $"{followed.Solves} solves");
        }
    }

    // ----- The check of the sixth round (21 November 2026): loose geometry left out of the trust test, and every step over
    // a collapse said

    // A slot with semicircular ends of radius 4, each arc's start held vertical over its centre, the top and bottom
    // horizontal, no tangents: Kerf places it only loosely (sketching.ambiguous). Its centres as the caller holds them.
    private static ConstrainedSketch LooseSlot(ConstrainedSketch s, double x1, double x2, Func<ConstrainedSketch, ConstrainedSketch> held) => held(s
        .Line("top", new(x1, 4), new(x2, 4)).Arc("e2", new(x2, 0), new(x2, -4), new(x2, 4)).Line("bottom", new(x2, -4), new(x1, -4)).Arc("e1", new(x1, 0), new(x1, 4), new(x1, -4))
        .Coincident("c1", "top.end", "e2.end").Coincident("c2", "e2.start", "bottom.start").Coincident("c3", "bottom.end", "e1.end").Coincident("c4", "e1.start", "top.start")
        .Horizontal("h1", "top").Horizontal("h2", "bottom").Vertical("v1", "e1.start", "e1.center").Vertical("v2", "e2.start", "e2.center")
        .Radius("r1", "e1", 4).Radius("r2", "e2", 4));

    public static TheoryData<double, double, double, int> BesideALooseSlot => new()
    {
        // degrees about the plate's centre, the slide, and the most solves stated.
        { 89, 0, 0, 47 }, { 60, 0, 0, 34 }, { 30, 0, 0, 26 }, { 0, 0, 5, 20 }, { 0, 0, 300, 26 },
    };

    [Theory]
    [MemberData(nameof(BesideALooseSlot))]
    public void The_02_mm_hole_beside_a_loosely_placed_slot_is_held_to_its_prediction_as_strictly_as_alone(double degrees, double dx, double dy, int most)
    {
        // The 0.2 mm hole (5.001 from left.start, 5 from left, drawn at (−25, −19.9)), and beside it, off the plate, a slot
        // whose centres are fixed at (80, 0) and (120, 0), which Kerf places only loosely. The slot is left out of the trust
        // test; the hole is judged as strictly as alone, and lands on its drawn answer turned and slid with the plate.
        var sketch = OnThePlate(degrees, new(0, 0), new(dx, dy), s => LooseSlot(s
            .Circle("h", new(-25, -19.9), 3).Distance("d1", "h.center", "left.start", 5.001).Distance("d2", "h.center", "left", 5).Radius("r3", "h", 3), 80, 120,
            l => l.Fix("f1", "e1.center", new(80, 0)).Fix("f2", "e2.center", new(120, 0))));
        var followed = SketchFollow.Follow(sketch, Plate);
        TestContext.Current.TestOutputHelper?.WriteLine($"beside a loose slot, {degrees}°, ({dx}, {dy}): {followed.Solves} solves");
        Assert.True(followed.Stopped is null, followed.Stopped?.Words);
        Near(Turned(new(-25, -20 + Math.Sqrt(5.001 * 5.001 - 25)), degrees, new(0, 0), new(dx, dy)), followed.Solved.Value.Position("h.center"), "the hole");
        // What was left out is named, every time any is.
        Assert.Equal(SketchFollow.Unchecked, Assert.Single(followed.Troubles).Code);
        Assert.True(followed.Solves <= most, $"{followed.Solves} solves");
    }

    [Fact]
    public void The_reviewers_loosely_placed_slot_follows_its_edges()
    {
        // The slot's centres 10 mm in from the left and right edges and level with the origin: on the 60 plate (−20, 0) and
        // (20, 0). The edges moved 0.01 mm: each centre 0.01 along; the plate made 30 long: (−5, 0) and (5, 0). Kerf names
        // the whole slot loose, so it is left out of the trust test, which then has nothing to judge: said.
        ConstrainedSketch On(double half, double by) => LooseSlot(new ConstrainedSketch(Kerf.Modeling.Plane.XY)
                .Point("origin", new(0, 0)).Reference("origin")
                .Line("left", new(-half + by, -20), new(-half + by, 20)).Reference("left").Line("right", new(half + by, -20), new(half + by, 20)).Reference("right"),
            -20, 20, l => l.Distance("d1", "e1.center", "left", 10).Distance("d2", "e2.center", "right", 10).Horizontal("h3", "e1.center", "origin").Horizontal("h4", "e2.center", "origin"));
        SketchFollow.Was[] was = [new("left", Start: new(-30, -20), End: new(-30, 20)), new("right", Start: new(30, -20), End: new(30, 20))];
        Assert.Contains(On(30, 0).Solve().Value.Diagnostics, i => i.Code.Value == "sketching.ambiguous");
        foreach (var (half, by, x) in new[] { (30.0, 0.01, 20.01), (15, 0, 5) })
        {
            var followed = SketchFollow.Follow(On(half, by), was);
            TestContext.Current.TestOutputHelper?.WriteLine($"the reviewer's slot, half {half}, by {by}: {followed.Solves} solves");
            Assert.True(followed.Stopped is null, followed.Stopped?.Words);
            var c = followed.Solved.Value.Position("e2.center");
            Assert.True(Math.Abs(c.X - x) < 1e-3 && Math.Abs(c.Y) < 1e-3, $"({c.X}, {c.Y})");
            Assert.True(followed.Solves <= 22, $"{followed.Solves} solves");
            // Kerf names all of it as placed only loosely, so nothing is left to judge it by: said, never quietly taken.
            Assert.Equal("e2, bottom, e1 and top couldn't be held to where following predicted them, as Kerf can place the whole sketch only loosely (its own " +
                         "warning says so): which of its answers it came to as the sketch followed its model edges wasn't checked; look at where it landed",
                Assert.Single(followed.Troubles, x => x.Code == SketchFollow.Unchecked).Words);
        }

        // Made 20 long, the centres meet at the origin: the slot's top and bottom are nothing long (to a hundred-thousandth),
        // and its two ends one circle of radius 4 there. That is what its dimensions say, and it is followed there, said as
        // every following of this slot is: Kerf names all of it loose, so nothing was left to judge.
        var met = SketchFollow.Follow(On(10, 0), was);
        TestContext.Current.TestOutputHelper?.WriteLine($"the reviewer's slot made 20 long: {met.Solves} solves");
        Assert.Null(met.Stopped);
        var at = met.Solved.Value;
        Assert.True(Apart(at.Position("e1.center"), new(0, 0)) < 1e-6 && Apart(at.Position("e2.center"), new(0, 0)) < 1e-6);
        Assert.True(Apart(at.Position("top.start"), at.Position("top.end")) < 1e-4);
        Assert.Equal(SketchFollow.Unchecked, Assert.Single(met.Troubles).Code);
    }

    private static double Apart(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // Followed, the one warning said, and its words.
    private static string SaidOnce(ConstrainedSketch sketch, SketchFollow.Was[] was, string what)
    {
        var followed = SketchFollow.Follow(sketch, was);
        TestContext.Current.TestOutputHelper?.WriteLine($"{what}: {followed.Solves} solves; {string.Join(" | ", followed.Troubles.Select(t => t.Words))}");
        Assert.True(followed.Stopped is null, followed.Stopped?.Words);
        return Assert.Single(followed.Troubles).Words;
    }

    private static readonly SketchFollow.Was[] LeftOnly = [new("left", Start: new(-30, -20), End: new(-30, 20))];

    // The left edge, as stored at x = −30 and now at x.
    private static ConstrainedSketch LeftAt(double x) => new ConstrainedSketch(Kerf.Modeling.Plane.XY)
        .Point("origin", new(0, 0)).Reference("origin").Line("left", new(x, -20), new(x, 20)).Reference("left");

    [Fact]
    public void A_rib_held_only_by_distances_whose_ends_pass_each_other_says_it_runs_the_other_way()
    {
        // Each end 10 mm from the left or right edge and 10 mm from the front, nothing on its direction: the plate made 15
        // long, from (2.5, −10) to (−2.5, −10), run the other way. Said.
        var sketch = new ConstrainedSketch(Kerf.Modeling.Plane.XY)
            .Line("left", new(-7.5, -20), new(-7.5, 20)).Reference("left").Line("right", new(7.5, -20), new(7.5, 20)).Reference("right")
            .Line("front", new(-7.5, -20), new(7.5, -20)).Reference("front")
            .Line("rib", new(-20, -10), new(20, -10)).Distance("d1", "rib.start", "left", 10).Distance("d2", "rib.end", "right", 10)
            .Distance("d3", "rib.start", "front", 10).Distance("d4", "rib.end", "front", 10);
        var words = SaidOnce(sketch, [new("left", Start: new(-30, -20), End: new(-30, 20)), new("right", Start: new(30, -20), End: new(30, 20)),
            new("front", Start: new(-30, -20), End: new(30, -20))], "the rib held by distances");
        Assert.Equal("rib went through no length as the sketch followed its model edges, and now runs the other way, from (2.5, -10) to (-2.5, -10)", words);
    }

    [Fact]
    public void A_line_from_a_fixed_point_to_an_edge_that_passes_it_says_it_runs_the_other_way()
    {
        // From (−20, 0), fixed, to a point on the left edge level with it: the edge moved from −30 to −10, the line from
        // (−20, 0) to (−10, 0), running right where it was drawn running left. Said.
        var sketch = LeftAt(-10).Line("l", new(-20, 0), new(-30, 0)).Fix("f1", "l.start", new(-20, 0)).On("o1", "l.end", "left").Horizontal("h1", "l.end", "l.start");
        Assert.Equal("l went through no length as the sketch followed its model edges, and now runs the other way, from (-20, 0) to (-10, 0)",
            SaidOnce(sketch, LeftOnly, "the line to a passing edge"));
    }

    [Fact]
    public void A_line_between_two_edges_that_pass_each_other_says_it_runs_the_other_way()
    {
        // From the left edge to the right, both ends level with the origin: the left edge from −30 to 10, the right from 30 to
        // −10, the line from (10, 0) to (−10, 0). Said.
        var sketch = new ConstrainedSketch(Kerf.Modeling.Plane.XY)
            .Point("origin", new(0, 0)).Reference("origin")
            .Line("left", new(10, -20), new(10, 20)).Reference("left").Line("right", new(-10, -20), new(-10, 20)).Reference("right")
            .Line("l", new(-30, 0), new(30, 0)).On("o1", "l.start", "left").On("o2", "l.end", "right").Horizontal("h1", "l.start", "origin").Horizontal("h2", "l.end", "origin");
        Assert.Equal("l went through no length as the sketch followed its model edges, and now runs the other way, from (10, 0) to (-10, 0)",
            SaidOnce(sketch, [new("left", Start: new(-30, -20), End: new(-30, 20)), new("right", Start: new(30, -20), End: new(30, 20))], "the line between passing edges"));
    }

    [Fact]
    public void An_arc_that_closes_to_nothing_and_opens_again_says_so()
    {
        // About a fixed centre (−20, 0), its start on the left edge and level with the centre, its end vertical over it: drawn
        // as the lower-left quarter, from (−20, −10) round to (−30, 0)... its start (−30, 0), its end (−20, −10). The edge moved
        // from −30 to −10: the radius went through nothing, and it is now the upper-right quarter, from (−10, 0) to (−20, 10).
        var sketch = LeftAt(-10).Arc("a", new(-20, 0), new(-30, 0), new(-20, -10)).Fix("f1", "a.center", new(-20, 0))
            .On("o1", "a.start", "left").Horizontal("h1", "a.start", "a.center").Vertical("v1", "a.end", "a.center");
        Assert.Equal("a closed to nothing as the sketch followed its model edges and has opened again, the other way round: it now runs from (-10, 0) to (-20, 10) " +
                     "about (-20, 0)", SaidOnce(sketch, LeftOnly, "the arc through nothing"));
    }

    [Fact]
    public void A_circle_whose_radius_goes_through_nothing_says_so()
    {
        // About a fixed centre (−20, 0), its rim point q on the left edge and level with the centre: the edge moved from −30 to
        // −10, the radius went through nothing, and q is now on the other side of the centre, at (−10, 0). Said.
        var sketch = LeftAt(-10).Circle("c", new(-20, 0), 10).Point("q", new(-30, 0)).Fix("f1", "c.center", new(-20, 0))
            .On("o1", "q", "c").On("o2", "q", "left").Horizontal("h1", "q", "c.center");
        Assert.Equal("c's radius went through nothing as the sketch followed its model edges: it is now 10 about (-20, 0)",
            SaidOnce(sketch, LeftOnly, "the circle through nothing"));
    }

    // ----- The check of the seventh round (21 November 2026): through no length only where a length went through nothing;
    // turned round judged against the drawing; what was left unchecked always named

    public static TheoryData<double> Closing => [9.9, 9.7, 9.5, 9.3, 9, 7.5, 5, 1];

    [Theory]
    [MemberData(nameof(Closing))]
    public void A_slanted_rib_that_swings_round_as_its_edges_close_in_says_it_turned_round_at_every_size(double half)
    {
        // Its ends 10 mm from the left and right edges and 10 and 11 mm from the front, drawn from (−20, −10) to (20, −9),
        // nothing on its direction. The edges at ±half: from (10 − half, −10) to (half − 10, −9), run the other way, its
        // length never below 1 mm on the way: it turned round, never went through no length, at every size alike.
        var sketch = new ConstrainedSketch(Kerf.Modeling.Plane.XY)
            .Line("left", new(-half, -20), new(-half, 20)).Reference("left").Line("right", new(half, -20), new(half, 20)).Reference("right")
            .Line("front", new(-half, -20), new(half, -20)).Reference("front")
            .Line("rib", new(-20, -10), new(20, -9)).Distance("d1", "rib.start", "left", 10).Distance("d2", "rib.end", "right", 10)
            .Distance("d3", "rib.start", "front", 10).Distance("d4", "rib.end", "front", 11);
        var words = SaidOnce(sketch, [new("left", Start: new(-30, -20), End: new(-30, 20)), new("right", Start: new(30, -20), End: new(30, 20)),
            new("front", Start: new(-30, -20), End: new(30, -20))], $"the slanted rib at ±{half}");
        Assert.Equal(FormattableString.Invariant($"rib has turned round as the sketch followed its model edges, and now runs from ({Math.Round(10 - half, 3)}, -10) to ({Math.Round(half - 10, 3)}, -9)"), words);
    }

    [Theory]
    [InlineData(-18.0, false)]
    [InlineData(-17.2, true)]
    public void An_arm_pivoting_about_a_fixed_end_as_an_edge_passes_close_by_says_only_what_is_true(double x, bool turnedRound)
    {
        // 3 mm long from a fixed end at (−20, 0), its other end on the left edge, above: drawn with the edge at −22, the arm
        // pointing up and left. The edge moved to x: the arm's end at (x, √(9 − (x + 20)²)). Its length never changes. To −18
        // it still runs less than a quarter turn from how it was drawn: nothing said. To −17.2, more: it turned round, said.
        var sketch = LeftAt(x).Line("arm", new(-20, 0), new(-22, Math.Sqrt(5))).Fix("f1", "arm.start", new(-20, 0)).Length("l1", "arm", 3).On("o1", "arm.end", "left");
        var followed = SketchFollow.Follow(sketch, [new("left", Start: new(-22, -20), End: new(-22, 20))]);
        Assert.Null(followed.Stopped);
        Near(new(x, Math.Sqrt(9 - (x + 20) * (x + 20))), followed.Solved.Value.Position("arm.end"), "the arm's end");
        if (turnedRound)
        {
            Assert.StartsWith("arm has turned round as the sketch followed its model edges, and now runs from (-20, 0) to", Assert.Single(followed.Troubles).Words,
                StringComparison.Ordinal);
        }
        else
        {
            Assert.Empty(followed.Troubles);
        }
    }

    [Fact]
    public void A_loosely_placed_slot_beside_a_well_placed_hole_is_named_as_left_unchecked_and_the_rest_as_checked()
    {
        // The reviewer's slot, its centres 10 mm in from the left and right edges, beside a hole 10 mm in from the left and
        // front edges: the plate made 30 long. The slot is left out of the judgement, the hole judged: the hole at (−5, −10),
        // and what was left unchecked named, saying the rest was checked.
        var sketch = LooseSlot(new ConstrainedSketch(Kerf.Modeling.Plane.XY)
                .Point("origin", new(0, 0)).Reference("origin")
                .Line("left", new(-15, -20), new(-15, 20)).Reference("left").Line("right", new(15, -20), new(15, 20)).Reference("right")
                .Line("front", new(-15, -20), new(15, -20)).Reference("front")
                .Circle("h", new(-20, -10), 1).Distance("dh1", "h.center", "left", 10).Distance("dh2", "h.center", "front", 10).Radius("rh", "h", 1),
            -20, 20, l => l.Distance("d1", "e1.center", "left", 10).Distance("d2", "e2.center", "right", 10).Horizontal("h3", "e1.center", "origin").Horizontal("h4", "e2.center", "origin"));
        var words = SaidOnce(sketch, [new("left", Start: new(-30, -20), End: new(-30, 20)), new("right", Start: new(30, -20), End: new(30, 20)),
            new("front", Start: new(-30, -20), End: new(30, -20))], "the loose slot beside a hole");
        Assert.Equal("e2, bottom, e1 and top couldn't be held to where following predicted them, as Kerf can place them only loosely (its own warning says " +
                     "so): which of their answers they came to as the sketch followed its model edges wasn't checked, though the rest of the sketch was; look at " +
                     "where they landed", words);
    }

    // ----- After the soak (21 November 2026): what is left out of the judgement is not predicted either. Geometry Kerf
    // reports free (SketchSolution.FreeEntities, by its coordinates) or places only loosely starts each step where the last
    // answer left it, so the small drift a free coordinate has isn't carried on, multiplied, by the prediction.

    // The guide's model-edges-boss picture as drawn: the block's top-left and top-front edges, seen on the plate's top, a
    // hole held 10 mm from each, and a free horizontal line, its start 25 mm from the left edge, all else of it free. The
    // block moved along X from 12 to x: both edges by x − 12.
    private static ConstrainedSketch Boss(double x) => new ConstrainedSketch(Kerf.Modeling.Plane.XY)
        .Line("left", new(x - 8, -4), new(x - 8, 12)).Reference("left").Line("front", new(x - 8, -4), new(x + 8, -4)).Reference("front")
        .Circle("hole", new(-6, -14), 4).Distance("d1", "hole.center", "left", 10).Distance("d2", "hole.center", "front", 10).Radius("r1", "hole", 4)
        .Line("slot", new(-21, 12), new(20, 12)).Horizontal("h1", "slot").Distance("d3", "slot.start", "left", 25);

    private static readonly SketchFollow.Was[] BossWas = [new("left", Start: new(4, -4), End: new(4, 12)), new("front", Start: new(4, -4), End: new(20, -4))];

    [Theory]
    [InlineData(24.0)]
    [InlineData(6.0)]
    public void The_boss_pictures_free_line_stays_where_one_solve_leaves_it_as_the_block_moves(double x)
    {
        // Kerf names the slot's start.y, end.x and end.y free (its start.x is held 25 mm from the left edge). Before, those
        // were carried on by the prediction from the last five answers, whose weights sum to thousands at doubling steps,
        // so a hair of drift in them became the line at y = −1027.8 (block moved to 24) or −53 (to 6). Now they are never
        // extrapolated: each step they start where the last answer left them, carried by that step's own motion of the left
        // edge, which the line's start is held to (changed after the review: before, left where the last answer left them).
        // So the line stays at y = 12, as one solve leaves it, its start 25 mm left of the edge, and its free end moves with
        // the edge it hangs from, by x − 12 (one solve would leave it at x = 20); the hole, held, 10 mm from both edges.
        var sketch = Boss(x);
        Assert.Contains(sketch.Solve().Value.FreeEntities, f => f.Id == "slot");
        var once = sketch.Solve().Value;
        var solved = Quietly(sketch, $"the boss picture, the block moved to {x}", 40, BossWas);
        Assert.Equal(once.Position("slot.end").Y, solved.Position("slot.end").Y, 6);
        Near(new(20 + x - 12, 12), solved.Position("slot.end"), "the slot's end");
        Near(new(x - 8 - 25, 12), solved.Position("slot.start"), "the slot's start");
        Near(new(x - 8 - 10, -14), solved.Position("hole.center"), "the hole");
    }

    public static TheoryData<double, double, double, int> FarMoves => new()
    {
        // degrees about the plate's centre, the slide, and the most solves stated.
        { 0, 300, 0, 40 }, { 0, 0, 300, 40 }, { 60, 0, 0, 40 }, { 60, 300, 0, 50 },
    };

    [Theory]
    [MemberData(nameof(FarMoves))]
    public void A_free_point_and_a_free_circle_beside_a_held_hole_stay_where_they_were_drawn(double degrees, double dx, double dy, int most)
    {
        // A hole held 10 mm from the left and front edges, and beside it a point and a circle that nothing holds: the plate
        // slid 300 along X or Y, or turned 60° about its centre (and slid 300 too). The hole turns and slides with the plate;
        // the point and the circle, which Kerf names free, stay exactly where they were drawn, as one solve leaves them.
        var sketch = OnThePlate(degrees, new(0, 0), new(dx, dy), s => s
            .Circle("h", new(-20, -10), 3).Distance("d1", "h.center", "left", 10).Distance("d2", "h.center", "front", 10).Radius("r1", "h", 3)
            .Point("p", new(12, 7)).Circle("c", new(5, 10), 2.5));
        var free = sketch.Solve().Value.FreeEntities.Select(f => f.Id).ToList();
        Assert.Contains("p", free);
        Assert.Contains("c", free);
        Assert.DoesNotContain("h", free);
        var solved = Quietly(sketch, $"a free point and circle beside a held hole, {degrees}°, ({dx}, {dy})", most);
        Near(Turned(new(-20, -10), degrees, new(0, 0), new(dx, dy)), solved.Position("h.center"), "the hole");
        Near(new(12, 7), solved.Position("p"), "the free point");
        Near(new(5, 10), solved.Position("c.center"), "the free circle's centre");
        Assert.Equal(2.5, solved.Sketch.Entity("c") is SketchCircle c ? c.Radius : double.NaN, 9);
    }

    // ----- After the review of the soak's fixes (21 November 2026): free geometry tied to a model edge is carried by that
    // edge's own motion over each step, and a side that changes in a step is first a reason to take a shorter one.

    public static TheoryData<double, double, double, double> OneEdgeMoves => new()
    {
        // the plate's turn as drawn, its turn now (both about its centre), and the slide.
        { 30, 30, 30, 0 }, { 30, 30, 50, 0 }, { 30, 30, 100, 0 }, { 30, 30, 0, 50 },
        { 0, 5, 30, 0 }, { 0, 15, 30, 0 }, { 0, 60, 30, 0 }, { 0, 5, 300, 0 }, { 0, 15, 300, 0 }, { 0, 60, 300, 0 },
        { 0, 0, 300, 0 }, { 0, 0, 0, 300 }, { 0, 60, 0, 0 },
    };

    // The plate's left edge as stored, the plate turned by degrees about its centre when the sketch was drawn.
    private static SketchFollow.Was[] LeftTurned(double degrees) =>
        [new("left", Start: Turned(new(-30, -20), degrees, new(0, 0), new(0, 0)), End: Turned(new(-30, 20), degrees, new(0, 0), new(0, 0)))];

    [Theory]
    [MemberData(nameof(OneEdgeMoves))]
    public void A_hole_held_only_from_the_left_edge_stays_10_mm_inside_it_with_nothing_said(double drawn, double degrees, double dx, double dy)
    {
        // A hole 10 mm from the left edge and held no other way, as a newcomer draws one: free along the edge, and where the
        // edge is slanted Kerf names both its coordinates free. It is carried each step by the edge's own motion, so it
        // starts each step beside the edge, and lands 10 mm inside it, nothing said. (Before: on the part slanted 30° and
        // slid 30, 50 or 100, the plate turned 5° or 15° and slid 30, or turned 60° and slid 300, it landed 10 mm outside,
        // said as gone across; turned 60° alone it took 146 solves to an answer far away along the edge.)
        var sketch = OnThePlate(degrees, new(0, 0), new(dx, dy), s => s
            .Circle("h", Turned(new(-20, -10), drawn, new(0, 0), new(0, 0)), 3).Distance("d1", "h.center", "left", 10).Radius("r1", "h", 3));
        var followed = SketchFollow.Follow(sketch, LeftTurned(drawn));
        TestContext.Current.TestOutputHelper?.WriteLine($"the hole held from the left alone, drawn at {drawn}°, now {degrees}°, ({dx}, {dy}): {followed.Solves} solves");
        Assert.Null(followed.Stopped);
        Assert.Empty(followed.Troubles);
        Assert.True(followed.Solves <= 60, $"{followed.Solves} solves");
        Assert.Equal(10, Inward(followed.Solved.Value.Position("h.center"), degrees, dx, dy), 6);
    }

    [Theory]
    [MemberData(nameof(OneEdgeMoves))]
    public void A_hole_held_only_from_the_left_edge_beside_a_two_edge_hole_stays_10_mm_inside_it(double drawn, double degrees, double dx, double dy)
    {
        // The same beside a hole held 10 mm from the left and front edges, which is judged and predicted: both right.
        Point2D D(double x, double y) => Turned(new(x, y), drawn, new(0, 0), new(0, 0));
        var sketch = OnThePlate(degrees, new(0, 0), new(dx, dy), s => s
            .Circle("h", D(-20, 0), 3).Distance("d1", "h.center", "left", 10).Radius("r1", "h", 3)
            .Circle("k", D(-20, -10), 2).Distance("d2", "k.center", "left", 10).Distance("d3", "k.center", "front", 10).Radius("r2", "k", 2));
        SketchFollow.Was[] was = [.. LeftTurned(drawn), new("front", Start: D(-30, -20), End: D(30, -20))];
        var followed = SketchFollow.Follow(sketch, was);
        TestContext.Current.TestOutputHelper?.WriteLine($"beside a two-edge hole, drawn at {drawn}°, now {degrees}°, ({dx}, {dy}): {followed.Solves} solves");
        Assert.Null(followed.Stopped);
        Assert.Empty(followed.Troubles);
        Assert.Equal(10, Inward(followed.Solved.Value.Position("h.center"), degrees, dx, dy), 6);
        Near(Turned(new(-20, -10), degrees, new(0, 0), new(dx, dy)), followed.Solved.Value.Position("k.center"), "the two-edge hole");
    }

    [Theory]
    [MemberData(nameof(OneEdgeMoves))]
    public void A_free_hole_joined_by_a_distance_to_a_hole_held_from_one_edge_is_carried_with_it(double drawn, double degrees, double dx, double dy)
    {
        // A hole held 10 mm from the left edge alone, and another 15 mm from its centre and held no other way: the second is
        // tied to the edge through the first, and carried by the edge's motion too. The first lands 10 mm inside the edge,
        // the second 15 mm from it, nothing said.
        Point2D D(double x, double y) => Turned(new(x, y), drawn, new(0, 0), new(0, 0));
        var sketch = OnThePlate(degrees, new(0, 0), new(dx, dy), s => s
            .Circle("h", D(-20, 0), 3).Distance("d1", "h.center", "left", 10).Radius("r1", "h", 3)
            .Circle("g", D(-5, 0), 2).Distance("d2", "g.center", "h.center", 15).Radius("r2", "g", 2));
        var followed = SketchFollow.Follow(sketch, LeftTurned(drawn));
        TestContext.Current.TestOutputHelper?.WriteLine($"a hole joined to a one-edge hole, drawn at {drawn}°, now {degrees}°, ({dx}, {dy}): {followed.Solves} solves");
        Assert.Null(followed.Stopped);
        Assert.Empty(followed.Troubles);
        var (h, g) = (followed.Solved.Value.Position("h.center"), followed.Solved.Value.Position("g.center"));
        Assert.Equal(10, Inward(h, degrees, dx, dy), 6);
        Assert.Equal(15, Apart(h, g), 6);
        // Where the edge carried the pair: the second still on the inward side of the first, as drawn.
        Assert.True(Inward(g, degrees, dx, dy) > 10, $"g at {Inward(g, degrees, dx, dy)} mm from the edge");
    }

    public static TheoryData<double, double, double> FreeKinds => new() { { 0, 300, 0 }, { 60, 0, 0 }, { 60, 300, 0 }, { 15, 30, 0 } };

    [Theory]
    [MemberData(nameof(FreeKinds))]
    public void Free_geometry_of_every_kind_lands_where_one_solve_puts_it_and_held_parts_where_they_are_held(double degrees, double dx, double dy)
    {
        // What the review found right stays right: a circle with a free radius, centred 10 mm in from the left and front
        // edges; a line with one end held there and the other free; a rectangle held by one corner there, its size free; a
        // free point and circle. Each held part where it is held, each free part where one solve of it leaves it.
        Point2D In(double x, double y) => Turned(new(x, y), degrees, new(0, 0), new(dx, dy));
        var sketch = OnThePlate(degrees, new(0, 0), new(dx, dy), s => s
            .Circle("c", new(-20, -10), 4).Distance("d1", "c.center", "left", 10).Distance("d2", "c.center", "front", 10)
            .Line("l", new(-20, 0), new(0, 5)).Distance("d3", "l.start", "left", 10).Distance("d4", "l.start", "front", 20)
            .Line("b", new(0, -10), new(10, -10)).Line("r", new(10, -10), new(10, 0)).Line("t", new(10, 0), new(0, 0)).Line("lf", new(0, 0), new(0, -10))
            .Coincident("k1", "b.end", "r.start").Coincident("k2", "r.end", "t.start").Coincident("k3", "t.end", "lf.start").Coincident("k4", "lf.end", "b.start")
            .Parallel("p1", "b", "front").Parallel("p2", "t", "front").Perpendicular("p3", "r", "b").Perpendicular("p4", "lf", "b")
            .Distance("d5", "b.start", "left", 30).Distance("d6", "b.start", "front", 10)
            .Point("p", new(12, 7)).Circle("f", new(5, 15), 2.5));
        var followed = SketchFollow.Follow(sketch, Plate);
        Assert.Null(followed.Stopped);
        Assert.True(followed.Troubles.Length == 0, string.Join(" | ", followed.Troubles.Select(t => t.Words)));
        var solved = followed.Solved.Value;
        Near(In(-20, -10), solved.Position("c.center"), "the circle with a free radius");
        Near(In(-20, 0), solved.Position("l.start"), "the line's held end");
        Near(In(0, -10), solved.Position("b.start"), "the rectangle's held corner");
        Near(new(12, 7), solved.Position("p"), "the free point");
        Near(new(5, 15), solved.Position("f.center"), "the free circle");
        // The rectangle keeps its corner's turn: its bottom runs along the front, its right side inward from it.
        var (b0, b1, r1) = (solved.Position("b.start"), solved.Position("b.end"), solved.Position("r.end"));
        var along = Turn(1, 0, degrees);
        Assert.True((b1.X - b0.X) * along.X + (b1.Y - b0.Y) * along.Y > 0, "the rectangle's bottom runs the way it was drawn");
        var up = Turn(0, 1, degrees);
        Assert.True((r1.X - b1.X) * up.X + (r1.Y - b1.Y) * up.Y > 0, "the rectangle's right side runs inward");
    }

    // ----- After the second review (21 November 2026): a driven dimension ties nothing, and a reference that doesn't move
    // isn't averaged in with one that does.

    [Theory]
    [InlineData(0.0, 0.0, 300.0)]
    [InlineData(30.0, 300.0, 0.0)]
    public void A_driven_distance_to_the_origin_doesnt_halve_the_carry_of_a_hole_held_to_one_edge(double degrees, double dx, double dy)
    {
        // A hole 10 mm from the left edge alone, and a driven (measuring) distance from it to the origin, which holds
        // nothing. Before, the origin counted as a tie and was averaged in, so the hole went half the way: slid 300 along
        // the edge it landed at y = 155, off the part though 10 mm inside the edge's line; on the part slanted 30° slid 300,
        // at (242.7, 59.3). Now it is carried rigidly with the edge: (−20, 305), and (280.2, −5.7), nothing said.
        var sketch = OnThePlate(degrees, new(0, 0), new(dx, dy), s => s
            .Circle("h", Turned(new(-20, 5), degrees, new(0, 0), new(0, 0)), 3).Distance("d1", "h.center", "left", 10).Radius("r1", "h", 3)
            .Distance("d2", "h.center", "origin"));
        var followed = SketchFollow.Follow(sketch, LeftTurned(degrees));
        Assert.Null(followed.Stopped);
        Assert.True(followed.Troubles.Length == 0, string.Join(" | ", followed.Troubles.Select(t => t.Words)));
        var c = followed.Solved.Value.Position("h.center");
        Near(Turned(new(-20, 5), degrees, new(0, 0), new(dx, dy)), c, "the hole");
        Assert.Equal(10, Inward(c, degrees, dx, dy), 6);
    }

    [Fact]
    public void A_free_point_held_only_by_driven_distances_stays_where_one_solve_leaves_it()
    {
        // A point measured from the origin and from the left edge, held by nothing: driven dimensions tie nothing, so it is
        // tied to nothing and stays where it was drawn, as one solve leaves it (before: carried half the edge's way, to
        // x = 162 after 87 solves, said as gone across). Slid 300 along the edge, nothing is said; slid 300 across it, the
        // edge really passes the point, and the driven distance's side changing is said, truly.
        foreach (var (dx, dy, crossed) in new[] { (0.0, 300.0, false), (300.0, 0.0, true) })
        {
            var sketch = OnThePlate(0, new(0, 0), new(dx, dy), s => s.Point("p", new(-10, 5)).Distance("d1", "p", "origin").Distance("d2", "p", "left"));
            var once = sketch.Solve().Value.Position("p");
            var followed = SketchFollow.Follow(sketch, Plate);
            Assert.Null(followed.Stopped);
            Near(once, followed.Solved.Value.Position("p"), "the free point");
            Near(new(-10, 5), followed.Solved.Value.Position("p"), "the free point");
            if (crossed)
            {
                Assert.StartsWith("p is now on the other side of left from where it was drawn: one went across the other", Assert.Single(followed.Troubles).Words,
                    StringComparison.Ordinal);
            }
            else
            {
                Assert.Empty(followed.Troubles);
            }

            Assert.True(followed.Solves <= 100, $"{followed.Solves} solves");
        }
    }

    [Fact]
    public void Geometry_tied_only_to_an_edge_that_doesnt_move_stays_and_what_is_tied_to_the_left_stays_when_only_the_right_moves()
    {
        // The right edge moved out by 140, the left and front where they were (the front, from −30 to 170, stored so, an edge
        // that doesn't move): a hole 10 mm from the front alone (free along it), and a hole 10 mm from the left alone, each
        // stays where it was drawn; one held to the right goes with it.
        var sketch = new ConstrainedSketch(Kerf.Modeling.Plane.XY)
            .Point("origin", new(0, 0)).Reference("origin")
            .Line("left", new(-30, -20), new(-30, 20)).Reference("left").Line("front", new(-30, -20), new(170, -20)).Reference("front")
            .Line("right", new(170, -20), new(170, 20)).Reference("right")
            .Circle("a", new(5, -10), 2).Distance("d1", "a.center", "front", 10).Radius("r1", "a", 2)
            .Circle("b", new(-20, 3), 2).Distance("d2", "b.center", "left", 10).Radius("r2", "b", 2)
            .Circle("k", new(20, 0), 2).Distance("d3", "k.center", "right", 10).Horizontal("h1", "k.center", "origin").Radius("r3", "k", 2);
        SketchFollow.Was[] was = [new("left", Start: new(-30, -20), End: new(-30, 20)), new("front", Start: new(-30, -20), End: new(170, -20)), new("right", Start: new(30, -20), End: new(30, 20))];
        var solved = Quietly(sketch, "only the right edge moved out by 140", 40, was);
        Near(new(5, -10), solved.Position("a.center"), "the hole tied to the front");
        Near(new(-20, 3), solved.Position("b.center"), "the hole tied to the left");
        Near(new(160, 0), solved.Position("k.center"), "the hole held to the right");
    }

    [Fact]
    public void A_chain_a_parallel_line_and_an_equal_line_are_carried_rigidly_with_the_edge()
    {
        // Slid 300 along the left edge: a hole held 10 mm from it, one 15 mm from that and one 8 mm from that (a chain of
        // three); a line parallel to the edge 10 mm in, free along it; and a free line equal in length to that one. Each
        // carried rigidly, 300 up, nothing said.
        var sketch = OnThePlate(0, new(0, 0), new(0, 300), s => s
            .Circle("h", new(-20, 0), 2).Distance("d1", "h.center", "left", 10).Radius("r1", "h", 2)
            .Circle("g", new(-5, 0), 2).Distance("d2", "g.center", "h.center", 15).Radius("r2", "g", 2)
            .Circle("k", new(3, 0), 2).Distance("d3", "k.center", "g.center", 8).Radius("r3", "k", 2)
            .Line("l", new(-20, -15), new(-20, -5)).Parallel("p1", "l", "left").Distance("d4", "l.start", "left", 10)
            .Line("m", new(0, 10), new(10, 10)).Equal("e1", "m", "l"));
        var solved = Quietly(sketch, "a chain, a parallel and an equal line slid 300", 40);
        Near(new(-20, 300), solved.Position("h.center"), "h");
        Near(new(-5, 300), solved.Position("g.center"), "g");
        Near(new(3, 300), solved.Position("k.center"), "k");
        Near(new(-20, 285), solved.Position("l.start"), "the parallel line's start");
        Near(new(0, 310), solved.Position("m.start"), "the equal line's start");
    }

    // A place's distance inward from the left edge as the plate now lies: the edge's inward normal is the plate's +X turned.
    private static double Inward(Point2D c, double degrees, double dx, double dy)
    {
        var start = Turned(new(-30, -20), degrees, new(0, 0), new(dx, dy));
        var inward = Turn(1, 0, degrees);
        return (c.X - start.X) * inward.X + (c.Y - start.Y) * inward.Y;
    }

    /// <summary>
    /// An ellipse and a spline follow the plate as a line and a circle do (C20, 22 November 2026): their guesses are their
    /// points and sizes of any count, so the spline's four control points and the ellipse's minor radius are predicted and
    /// judged as a line's ends are. Held wholly to the left and front edges, each is the drawing turned and slid with them.
    /// </summary>
    [Theory]
    [InlineData(30, 0, 0)]
    [InlineData(-50, 40, -25)]
    public void An_ellipse_and_a_spline_held_to_the_plate_are_turned_and_slid_with_it(double degrees, double byX, double byY)
    {
        var (about, by) = (new Point2D(-30, -20), new Point2D(byX, byY));
        var sketch = OnThePlate(degrees, about, by, s => s
            .Ellipse("e", new(-20, -10), new(-12, -10), 3)
            .Spline("w", [new(-25, 0), new(-20, 8), new(-10, -4), new(0, 4)])
            .HorizontalDistance("ex", "left.start", "e.center", 10).VerticalDistance("ey", "left.start", "e.center", 10)
            .Parallel("ea", "e", "front").MajorRadius("ea2", "e", 8).MinorRadius("eb", "e", 3)
            .HorizontalDistance("w0x", "left.start", "w.start", 5).VerticalDistance("w0y", "left.start", "w.start", 20)
            .HorizontalDistance("w1x", "left.start", "w.p1", 10).VerticalDistance("w1y", "left.start", "w.p1", 28)
            .HorizontalDistance("w2x", "left.start", "w.p2", 20).VerticalDistance("w2y", "left.start", "w.p2", 16)
            .HorizontalDistance("w3x", "left.start", "w.end", 30).VerticalDistance("w3y", "left.start", "w.end", 24));
        // The distances are along the sketch's X and Y, which don't turn with the plate: held so, the drawing keeps its
        // offsets from left.start in the sketch's own axes, the ellipse's axis parallel to the front edge.
        var solved = Quietly(sketch, $"turned {degrees}°", 200);
        var corner = Turned(new Point2D(-30, -20), degrees, about, by);
        var e = Assert.IsType<SketchEllipse>(solved.Entity("e"));
        Near(new Point2D(corner.X + 10, corner.Y + 10), e.Center, "the ellipse's centre");
        var axis = Turn(8, 0, degrees);
        Assert.True(Math.Abs(Math.Abs((e.MajorAxisEnd.X - e.Center.X) * axis.Y - (e.MajorAxisEnd.Y - e.Center.Y) * axis.X)) < 1e-6, "its axis along the front edge");
        Assert.Equal(3, e.MinorRadius, 6);
        var w = Assert.IsType<SketchSpline>(solved.Entity("w"));
        Near(new Point2D(corner.X + 20, corner.Y + 16), w.ControlPoints[2], "the spline's p2");
        Near(new Point2D(corner.X + 30, corner.Y + 24), w.End, "the spline's end");
    }
}
