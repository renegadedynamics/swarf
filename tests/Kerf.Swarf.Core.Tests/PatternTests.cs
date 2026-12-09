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

/// <summary>Mirror and patterns (owner's order, 16 November 2026): copies joined to the solid, on their own, or cutting
/// a target (C22), checked against volumes worked by hand and exported as the same Kerf calls.</summary>
public sealed class PatternTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    // A 10 × 4 × 4 box from x = 0 to 10 (or further out), half a part to mirror across YZ.
    private static Node[] Half(double from = 0)
    {
        var box = Box(10, 4, 4);
        var moved = Node("op.move", ("shape", Up), ("by", Vector(from + 5, 0, 0)));
        return [box, moved];
    }

    private static Node MirrorNode(string result, Node target) =>
        Node("op.mirror", ("shape", Up), ("plane", PlaneOf("YZ")), ("result", Choice(result)), ("target", Ref(target)));

    [Fact]
    public async Task Mirroring_half_a_part_and_joining_it_makes_the_whole()
    {
        var half = Half();
        var whole = PartOf(await Last([.. half, MirrorNode("join", half[1])]));
        Assert.Equal(320, whole.Volume, 6);
        Assert.Equal(-10, whole.Shape.Bounds().Value.Minimum.X, 6);
        Assert.Single(whole.Solids());

        var mirror = PartOf(await Last([.. half, MirrorNode("new", half[1])]));
        Assert.Equal(160, mirror.Volume, 6);
        Assert.Equal(0, mirror.Shape.Bounds().Value.Maximum.X, 6);
    }

    [Fact]
    public async Task A_mirror_that_doesnt_touch_what_it_joins_says_so()
    {
        var half = Half(from: 3);
        var value = await Last([.. half, MirrorNode("join", half[1])]);
        Assert.Contains("The mirror doesn't touch the target: the result is 2 separate solids", Assert.Single(value.Warnings).Message);
    }

    [Fact]
    public async Task A_line_of_bosses_and_a_line_of_holes_cut_from_a_plate()
    {
        var boss = Box(4, 4, 4);
        var bosses = PartOf(await Last(boss, Node("op.pattern-line", ("shape", Up), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(3)),
            ("result", Choice("join")), ("target", Ref(boss)))));
        Assert.Equal(3 * 64, bosses.Volume, 6);
        Assert.Equal(22, bosses.Shape.Bounds().Value.Maximum.X, 6);

        // Three 2 mm holes at x = 0, 8 and 16, through a 40 × 10 × 2 plate from x = -20 to 20 (at 20, a hole would be half off it).
        var plate = Box(40, 10, 2);
        var hole = Node("part.cylinder", ("diameter", Mm(2)), ("height", Mm(10)), ("align", Choice("centre")));
        var holes = PartOf(await Last(plate, hole, Node("op.pattern-line", ("shape", Up), Dir(8, 0, 0), Spacing(8, 0, 0), ("count", Plain(3)),
            ("result", Choice("cut")), ("target", Ref(plate)))));
        Assert.Equal(40 * 10 * 2 - 3 * Math.PI * 2, holes.Volume, 6);
    }

    [Fact]
    public async Task Round_a_circle_all_the_way_or_over_an_angle()
    {
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(4)), ("align", Choice("centre")));
        var placed = Node("op.move", ("shape", Up), ("by", Vector(20, 0, 0)));
        var ring = PartOf(await Last(pin, placed, Node("op.pattern-circle", ("shape", Up), ("count", Plain(6)), ("axis", AxisOf("Z")),
            ("result", Choice("new")), ("target", Ref(placed)))));
        Assert.Equal(6 * Math.PI * 16, ring.Volume, 6);
        Assert.Equal(6, ring.Solids().Count);
        Assert.Equal(-22, ring.Shape.Bounds().Value.Minimum.X, 6); // one at 180°

        // Four over 90°: at 0°, 30°, 60° and 90°, the last on the Y axis.
        var quarter = PartOf(await Last(pin, placed, Node("op.pattern-circle", ("shape", Up), ("count", Plain(4)), ("angle", Deg(90)),
            ("result", Choice("new")), ("target", Ref(placed)))));
        Assert.Equal(4 * Math.PI * 16, quarter.Volume, 6);
        Assert.Equal(22, quarter.Shape.Bounds().Value.Maximum.Y, 6);
        Assert.Equal(-2, quarter.Shape.Bounds().Value.Minimum.Y, 6);
    }

    [Theory]
    [InlineData("op.pattern-line")]
    [InlineData("op.pattern-circle")]
    public async Task A_count_that_isnt_whole_is_an_error_and_one_is_the_shape_itself_said(string operation)
    {
        // A box off the Z axis, so the round pattern's copies don't land on it.
        var box = Box(4, 4, 4);
        var moved = Node("op.move", ("shape", Up), ("by", Vector(10, 0, 0)));
        Node Pattern(double count) => Node(operation, ("shape", Up), ("count", Plain(count)), ("result", Choice("new")));

        var half = Assert.IsType<ErrorValue>(await Last(box, moved, Pattern(2.5)));
        Assert.Equal("swarf.whole-number", half.Code);
        Assert.Equal("Count must be a whole number; it is 2.5.", half.Message);
        Assert.NotNull(half.Try);

        // Nothing, or less: refused before the node runs, in the inspector's word.
        foreach (var none in new[] { 0.0, -2.0 })
        {
            var refused = Assert.IsType<ErrorValue>(await Last(box, moved, Pattern(none)));
            Assert.Equal("swarf.wrong-argument", refused.Code);
            Assert.StartsWith("Count must be at least 1; it is", refused.Message, StringComparison.Ordinal);
        }

        // One is the solid alone: given, since a count driven by a number may be 1 on purpose, but never in silence
        // (proposed, 21 November 2026).
        var one = Assert.IsType<PartValue>(await Last(box, moved, Pattern(1)));
        Assert.Equal(64, one.Part.Volume, 6);
        var said = Assert.Single(one.Warnings);
        Assert.Equal(BuiltIn.PatternOne, said.Code);
        Assert.Equal("A count of 1 makes no copies: the pattern is the solid alone.", said.Message);
        Assert.Contains("Count 2 or more", said.Try, StringComparison.Ordinal);

        // Two or more copy, and say nothing.
        Assert.Empty(Assert.IsType<PartValue>(await Last(box, moved, Pattern(2))).Warnings);
    }

    [Fact]
    public async Task Copies_that_all_land_on_the_solid_say_so()
    {
        // A cylinder on the Z axis turned about Z stays where it is: six copies in one place, a pattern that adds nothing.
        var pin = Node("part.cylinder");
        var round = Assert.IsType<PartValue>(await Last(pin, Node("op.pattern-circle", ("shape", Up), ("count", Plain(6)), ("axis", AxisOf("Z")),
            ("result", Choice("join")), ("target", Ref(pin)))));
        Assert.Equal(BuiltIn.PatternSame, Assert.Single(round.Warnings).Code);
        Assert.Contains("choose another Axis", Assert.Single(round.Warnings).Try, StringComparison.Ordinal);

        // A step of nothing leaves every copy where the solid is.
        var box = Box(4, 4, 4);
        var still = Assert.IsType<PartValue>(await Last(box, Node("op.pattern-line", ("shape", Up), Dir(0, 0, 0), Spacing(0, 0, 0), ("count", Plain(3)),
            ("result", Choice("new")))));
        Assert.Equal(BuiltIn.PatternSame, Assert.Single(still.Warnings).Code);

        // A square box in quarter turns about its middle, and a step a thousand times finer than anything modelled: each
        // copy is the solid where it is.
        var quarters = Assert.IsType<PartValue>(await Last(box, Node("op.pattern-circle", ("shape", Up), ("count", Plain(4)), ("axis", AxisOf("Z")),
            ("result", Choice("new")))));
        Assert.Equal(BuiltIn.PatternSame, Assert.Single(quarters.Warnings).Code);
        var hair = Assert.IsType<PartValue>(await Last(box, Node("op.pattern-line", ("shape", Up), Dir(1e-9, 0, 0), Spacing(1e-9, 0, 0), ("count", Plain(3)),
            ("result", Choice("new")))));
        Assert.Equal(BuiltIn.PatternSame, Assert.Single(hair.Warnings).Code);
    }

    [Theory]
    // A metre-square plate with a 1 mm pin near its edge, and a 200 mm plate with a 0.4 mm nub: four round Z add three
    // pins (or nubs), a speck beside the plate's volume, which the review found told "the pattern adds nothing to it".
    [InlineData(1000, 10, 1, 400)]
    [InlineData(200, 5, 0.4, 80)]
    public async Task A_big_solid_with_a_small_feature_is_copied_without_a_false_warning(double side, double thick, double feature, double at)
    {
        var plate = Box(side, side, thick);
        var pin = Node("part.box", ("length", Mm(feature)), ("width", Mm(feature)), ("height", Mm(feature)), ("align", Choice("centre")));
        var placed = Node("op.move", ("shape", Up), ("by", Vector(at, 0, thick / 2 + feature / 2)));
        var joined = Node("op.join", ("target", Ref(plate)), ("tool", Ref(placed)));
        // The plate's four copies lie on each other, which is said (the owner's ruling, 24 November 2026) and isn't what this
        // is about: they are meant to here, so the switch says nothing of it, and nothing else may be said.
        var pattern = Node("op.pattern-circle", ("shape", Ref(joined)), ("count", Plain(4)), ("axis", AxisOf("Z")), ("result", Choice("new")),
            (BuiltIn.MeantToOverlapName, new Literal(new BooleanValue(true))));
        var result = Assert.IsType<PartValue>(await Last(plate, pin, placed, joined, pattern));
        Assert.Equal(side * side * thick + 4 * Math.Pow(feature, 3), result.Part.Volume, 4);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public async Task Each_exports_as_Kerfs_calls_and_gives_the_graphs_result()
    {
        var half = Half();
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(4)), ("align", Choice("centre")));
        var placed = Node("op.move", ("shape", Up), ("by", Vector(20, 0, 0)));
        var boss = Box(4, 4, 4);
        var graphs = new[]
        {
            Linked([.. half, MirrorNode("join", half[1])]),
            Linked(boss, Node("op.pattern-line", ("shape", Up), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(3)), ("result", Choice("join")), ("target", Ref(boss)))),
            Linked(pin, placed, Node("op.pattern-circle", ("shape", Up), ("count", Plain(4)), ("angle", Deg(90)), ("result", Choice("new")))),
            Linked(pin, placed, Node("op.pattern-circle", ("shape", Up), ("count", Plain(6)), ("result", Choice("new")))),
        };
        foreach (var graph in graphs)
        {
            var expected = PartOf((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
            var code = CSharpExport.Export(graph);
            var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
            Assert.Equal(expected.Volume, part.Volume, 9);
        }
    }

    // ----- Copies that do nothing to the target (the soak, 21 November 2026)

    // The guide's row of holes: an 80 × 20 × 4 plate, a 4 mm pin moved to x = -30, and holes a Step apart.
    private static async Task<Value> Row(double count, double step, double length = 80)
    {
        var plate = Box(length, 20, 4);
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(10)), ("align", Choice("centre")));
        var moved = Node("op.move", ("shape", Up), ("by", Vector(-30, 0, 0)));
        return await Last(plate, pin, moved, Node("op.pattern-line", ("shape", Up), Dir(step, 0, 0), Spacing(step, 0, 0), ("count", Plain(count)),
            ("result", Choice("cut")), ("target", Ref(plate))));
    }

    [Fact]
    public async Task Copies_that_fall_off_the_target_and_cut_nothing_are_said_by_number()
    {
        // Count 4 → 5: the fifth hole lands at x = 50, off the plate, which ends at 40. Four holes were cut, said nowhere.
        Assert.Empty((await Row(4, 20)).Warnings);
        var five = await Row(5, 20);
        Assert.Equal(80 * 20 * 4 - 4 * Math.PI * 4 * 4, PartOf(five).Volume, 6);
        var warning = Assert.Single(five.Warnings);
        Assert.Equal(BuiltIn.CutMissed, warning.Code);
        Assert.Equal("1 of the pattern's 5 cuts nothing (counting the solid itself as number 1): the last, number 5, clear of the target.", warning.Message);
        Assert.StartsWith("Check Count, Direction and Spacing against the target", warning.Try, StringComparison.Ordinal);

        // The step doubled; and the plate halved, which leaves the solid itself, at x = -30, off its end too.
        Assert.Equal("2 of the pattern's 4 cut nothing (counting the solid itself as number 1): the last 2, numbers 3 and 4, clear of the target.",
            Assert.Single((await Row(4, 40)).Warnings).Message);
        Assert.Equal("2 of the pattern's 4 cut nothing: numbers 1 and 4, clear of the target.", Assert.Single((await Row(4, 20, 40)).Warnings).Message);

        // Round a circle: a ring of six on a 40 × 20 plate meets it only at 0° and 180°.
        var plate = Box(40, 20, 4);
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(10)), ("align", Choice("centre")));
        var moved = Node("op.move", ("shape", Up), ("by", Vector(15, 0, 0)));
        var ring = await Last(plate, pin, moved, Node("op.pattern-circle", ("shape", Up), ("count", Plain(6)), ("result", Choice("cut")), ("target", Ref(plate))));
        var round = Assert.Single(ring.Warnings);
        Assert.Equal("4 of the pattern's 6 cut nothing (counting the solid itself as number 1): numbers 2, 3, 5 and 6, clear of the target.", round.Message);
        Assert.StartsWith("Check Count, Angle and Axis", round.Try, StringComparison.Ordinal);

        // Long runs are ranges: 400 pins, a step apart, on a plate that holds the first 200.
        var long_ = Box(400, 10, 4);
        var tiny = Node("part.cylinder", ("diameter", Mm(0.5)), ("height", Mm(10)), ("align", Choice("centre")));
        var start = Node("op.move", ("shape", Up), ("by", Vector(-199.5, 0, 0)));
        var many = await Last(long_, tiny, start, Node("op.pattern-line", ("shape", Up), Dir(2, 0, 0), Spacing(2, 0, 0), ("count", Plain(400)),
            ("result", Choice("cut")), ("target", Ref(long_))));
        Assert.Equal("200 of the pattern's 400 cut nothing (counting the solid itself as number 1): the last 200, numbers 201 to 400, clear of the target.",
            Assert.Single(many.Warnings).Message);
    }

    [Fact]
    public async Task A_copy_that_only_touches_the_target_cuts_nothing_and_is_said()
    {
        // Each settled by its own intersection with the target, as no centre is inside it: a box stepped so that copy 2
        // sits on the plate's top; a pin tangent to the plate's end; a bar lying against the plate's side.
        var plate = Box(40, 20, 4); // x ±20, y ±10, z ±2
        async Task<Notice> Said(Node shape, Node placed, (double X, double Y, double Z) step)
        {
            // The cube's copies overlap by 1 mm, which is said (the owner's ruling, 24 November 2026) and isn't what this is
            // about: meant here, so only what the copy cut is said.
            var value = await Last(plate, shape, placed, Node("op.pattern-line", ("shape", Up), Dir(step.X, step.Y, step.Z), Spacing(step.X, step.Y, step.Z), ("count", Plain(2)),
                ("result", Choice("cut")), ("target", Ref(plate)), (BuiltIn.MeantToOverlapName, new Literal(new BooleanValue(true)))));
            return Assert.Single(value.Warnings);
        }

        var cube = Box(4, 4, 4);
        var onTop = await Said(cube, Node("op.move", ("shape", Up), ("by", Vector(0, 0, 1))), (0, 0, 3));
        Assert.Equal("1 of the pattern's 2 cuts nothing (counting the solid itself as number 1): the last, number 2, clear of the target.", onTop.Message);

        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(10)), ("align", Choice("centre")));
        Assert.Equal(BuiltIn.CutMissed, (await Said(pin, Node("op.move", ("shape", Up), ("by", Vector(18, 0, 0))), (4, 0, 0))).Code);

        var bar = Box(10, 2, 2);
        Assert.Equal(BuiltIn.CutMissed, (await Said(bar, Node("op.move", ("shape", Up), ("by", Vector(0, 9, 0))), (0, 2, 0))).Code);
    }

    [Fact]
    public async Task Each_solid_of_a_copy_is_judged_in_a_pattern_of_a_pattern()
    {
        // Ten by ten 3 mm holes 10 mm apart, from (-45, -45): a row patterned, then the row patterned again with Result
        // Cut, on a plate 70 wide, from x = -35 to 35. The first and last of each row are off it: 20 holes cut nothing,
        // though every row meets the plate.
        var plate = Box(70, 120, 5);
        var pin = Node("part.cylinder", ("diameter", Mm(3)), ("height", Mm(20)), ("align", Choice("centre")));
        var corner = Node("op.move", ("shape", Up), ("by", Vector(-45, -45, 0)));
        var row = Node("op.pattern-line", ("shape", Up), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(10)), ("result", Choice("new")));
        var grid = Node("op.pattern-line", ("shape", Up), Dir(0, 10, 0), Spacing(0, 10, 0), ("count", Plain(10)), ("result", Choice("cut")), ("target", Ref(plate)));
        var value = await Last(plate, pin, corner, row, grid);
        var warning = Assert.Single(value.Warnings);
        Assert.Equal(BuiltIn.CutMissed, warning.Code);
        Assert.Equal("20 of the 100 solids the pattern's 10 make (10 in each) cut nothing (counting the solid itself as number 1): in numbers 1 to 10, " +
                     "solids 1 and 10 of each, clear of the target.", warning.Message);
    }

    [Fact]
    public async Task Copies_intersected_with_a_target_that_share_nothing_with_it_are_said_apart_from_an_intersection_that_changes_nothing()
    {
        // A row of three 10 mm cubes, side by side from x = -10, intersected with a plate from x = -10 to 10: the third, from
        // 10 to 20, only touches its end. Its code is the missed one: intersect-nothing is only ever an intersection that
        // changed nothing.
        var plate = Box(20, 20, 4);
        var cube = Box(10, 10, 10);
        var first = Node("op.move", ("shape", Up), ("by", Vector(-5, 0, 0)));
        var kept = await Last(plate, cube, first, Node("op.pattern-line", ("shape", Up), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(3)),
            ("result", Choice("intersect")), ("target", Ref(plate))));
        var missed = Assert.Single(kept.Warnings);
        Assert.Equal(BuiltIn.IntersectMissed, missed.Code);
        Assert.Equal("1 of the pattern's 3 shares nothing with the target, so adds nothing to what is kept (counting the solid itself as number 1): " +
                     "the last, number 3.", missed.Message);
    }

    [Fact]
    public async Task Copies_joined_to_a_target_that_add_nothing_or_dont_touch_it_are_said()
    {
        // Bosses on a 40 × 20 × 4 plate, from x = -15 a Step of 10 apart: the fifth, at 25, is off its end and floats.
        var plate = Box(40, 20, 4);
        var boss = Box(4, 4, 4);
        var on = Node("op.move", ("shape", Up), ("by", Vector(-15, 0, 4)));
        var bosses = await Last(plate, boss, on, Node("op.pattern-line", ("shape", Up), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(5)),
            ("result", Choice("join")), ("target", Ref(plate))));
        var apart = Assert.Single(bosses.Warnings);
        Assert.Equal(BuiltIn.JoinApart, apart.Code);
        Assert.Equal("1 of the pattern's 5 doesn't touch the target (counting the solid itself as number 1): the last, number 5, so the result is 2 " +
                     "separate solids.", apart.Message);

        // Sinking a Step of 2 into a 10 mm plate: the first sticks out, the other three lie wholly inside it.
        var thick = Box(40, 20, 10);
        var high = Node("op.move", ("shape", Up), ("by", Vector(-15, 0, 4)));
        var sunk = await Last(thick, boss, high, Node("op.pattern-line", ("shape", Up), Dir(10, 0, -2), Spacing(10, 0, -2), ("count", Plain(4)),
            ("result", Choice("join")), ("target", Ref(thick))));
        Assert.Equal(40 * 20 * 10 + 4 * 4 * 1, PartOf(sunk).Volume, 6);
        var inside = Assert.Single(sunk.Warnings);
        Assert.Equal(BuiltIn.JoinNothing, inside.Code);
        Assert.Equal("3 of the pattern's 4 add nothing (counting the solid itself as number 1): the last 3, numbers 2 to 4, wholly inside the target.", inside.Message);

        // All inside: the whole says it, once.
        var deep = Node("op.move", ("shape", Up), ("by", Vector(-15, 0, 0)));
        var buried = await Last(thick, boss, deep, Node("op.pattern-line", ("shape", Up), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(3)),
            ("result", Choice("join")), ("target", Ref(thick))));
        Assert.Equal("The pattern lies wholly inside the target: joining it adds nothing.", Assert.Single(buried.Warnings).Message);

        // Touching is meeting, for a join: a boss standing on the plate's end face, outside it, is joined to it.
        var end = Node("op.move", ("shape", Up), ("by", Vector(22, 0, 0)));
        Assert.Empty((await Last(plate, boss, end, Node("op.pattern-line", ("shape", Up), Dir(0, 6, 0), Spacing(0, 6, 0), ("count", Plain(2)),
            ("result", Choice("join")), ("target", Ref(plate))))).Warnings);
    }

    [Fact]
    public async Task A_plate_of_a_hundred_holes_all_on_it_says_nothing()
    {
        // Ten by ten 3 mm holes, 10 mm apart, through a 120 × 120 × 5 plate: a pattern of a pattern, each hole judged by its
        // centre alone. None misses, so nothing is said. (What that costs is measured outside the tests: see C22.)
        var plate = Box(120, 120, 5);
        var pin = Node("part.cylinder", ("diameter", Mm(3)), ("height", Mm(20)), ("align", Choice("centre")));
        var corner = Node("op.move", ("shape", Up), ("by", Vector(-45, -45, 0)));
        var row = Node("op.pattern-line", ("shape", Up), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(10)), ("result", Choice("new")));
        var grid = Node("op.pattern-line", ("shape", Up), Dir(0, 10, 0), Spacing(0, 10, 0), ("count", Plain(10)), ("result", Choice("cut")), ("target", Ref(plate)));
        var value = await Last(plate, pin, corner, row, grid);
        Assert.Equal(120 * 120 * 5 - 100 * Math.PI * 1.5 * 1.5 * 5, PartOf(value).Volume, 4);
        Assert.Empty(value.Warnings);
    }

    // The re-review of kerf/offline-7: a copy Kerf can't prove apart (a gap within its allowance of Holes.OnFace, 1e-5)
    // is judged by the notice's own exact test, never taken as apart or as meeting by default. A pin of r 1 whose axis is
    // 6 + g from a target cylinder's of r 5, at 45°, is g from it; at g = 1.00005e-5 Kerf proves it only to 1e-7, so
    // doesn't settle it; at 1.1e-5 it is proved apart. Either way the pin cuts nothing and doesn't join the target.
    [Theory]
    [InlineData(1.00005e-5, false)]
    [InlineData(1.1e-5, true)]
    public async Task A_copy_Kerf_cant_prove_apart_is_judged_by_what_it_shares_or_where_the_result_holds_it(double g, bool settles)
    {
        var o = (6 + g) / Math.Sqrt(2);
        Assert.Equal(settles, Checks.Measured(new Cylinder(5, 10).Shape, new Cylinder(1, 10).Translated(new Kerf.Geometry.Vector3D(o, o, 0)).Shape).Settles(Holes.OnFace));
        var target = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(10)), ("align", Choice("centre")));
        var pin = Node("part.cylinder", ("diameter", Mm(2)), ("height", Mm(10)), ("align", Choice("centre")));
        var moved = Node("op.move", ("shape", Up), ("by", Vector(o, o, 0)));
        Node Row(string result) => Node("op.pattern-line", ("shape", Up), Dir(-o, -o, 0), Spacing(-o, -o, 0), ("count", Plain(2)), ("result", Choice(result)), ("target", Ref(target)));

        // Cut: the second copy, at the target's middle, cuts; the first cuts nothing, by what it shares with the target.
        var cut = await Last(target, pin, moved, Row("cut"));
        Assert.StartsWith("1 of the pattern's 2 cuts nothing: the first, the solid it",
                          Assert.Single(cut.Warnings, w => w.Code == BuiltIn.CutMissed).Message, StringComparison.Ordinal);

        // Join: the first stands apart, by which solid of the result holds it.
        var join = await Last(target, pin, moved, Row("join"));
        Assert.Equal(2, PartOf(join).Solids().Count);
        Assert.StartsWith("1 of the pattern's 2 doesn't touch the target", Assert.Single(join.Warnings, w => w.Code == BuiltIn.JoinApart).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1.00005e-5, "don't touch the solid itself or a copy joined to it, or meet it only along an edge or at a point")]
    [InlineData(1.1e-5, "don't touch the solid itself or a copy joined to it (")]
    public async Task Copies_of_their_own_solid_Kerf_cant_prove_apart_are_said_as_maybe_meeting_it(double g, string said)
    {
        // Three r 1 pins 2 + g apart, joined to the solid they copy: the second is g from the first, which Kerf settles
        // only at the larger g, so at the smaller the words allow that it may meet it along an edge or at a point.
        var pin = Node("part.cylinder", ("diameter", Mm(2)), ("height", Mm(4)), ("align", Choice("centre")));
        var row = await Last(pin, Node("op.pattern-line", ("shape", Up), Dir(2 + g, 0, 0), Spacing(2 + g, 0, 0), ("count", Plain(3)),
            ("result", Choice("join")), ("target", Ref(pin))));
        Assert.Contains(said, Assert.Single(row.Warnings, w => w.Code == BuiltIn.JoinApart).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Copies_joined_to_their_own_solid_that_stand_apart_are_said()
    {
        // Three 4 mm bosses 10 mm apart, joined to the solid they copy (a new pattern's default): three solids where one
        // was meant. It said nothing (the roadmap's known faults, 21 November 2026); now each copy apart is named.
        var boss = Box(4, 4, 4);
        var row = await Last(boss, Node("op.pattern-line", ("shape", Up), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(3)),
            ("result", Choice("join")), ("target", Ref(boss))));
        Assert.Equal(3, PartOf(row).Solids().Count);
        var apart = Assert.Single(row.Warnings);
        Assert.Equal(BuiltIn.JoinApart, apart.Code);
        Assert.Equal("2 of the pattern's 3 don't touch the solid itself or a copy joined to it (counting the solid itself as number 1): the last 2, " +
                     "numbers 2 and 3, so the result is 3 separate solids.", apart.Message);
        Assert.Contains("New solid", apart.Try, StringComparison.Ordinal);

        // A pattern of a pattern: the solid copied is two solids already, and the second copy of both stands apart.
        var pair = Node("op.pattern-line", ("shape", Up), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(2)), ("result", Choice("new")));
        var four = await Last(boss, pair, Node("op.pattern-line", ("shape", Up), Dir(0, 10, 0), Spacing(0, 10, 0), ("count", Plain(2)),
            ("result", Choice("join")), ("target", Ref(pair))));
        Assert.Equal(4, PartOf(four).Solids().Count);
        Assert.Equal("2 of the 4 solids the pattern's 2 make (2 in each) don't touch the solid itself or a copy joined to it (counting the solid itself " +
                     "as number 1): in number 2, solids 1 and 2, so the result is 4 separate solids.", Assert.Single(four.Warnings).Message);

        // Round a circle, off its axis: six pins apart.
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(4)));
        var placed = Node("op.move", ("shape", Up), ("by", Vector(20, 0, 0)));
        var ring = await Last(pin, placed, Node("op.pattern-circle", ("shape", Up), ("count", Plain(6)), ("axis", AxisOf("Z")),
            ("result", Choice("join")), ("target", Ref(placed))));
        Assert.Equal(BuiltIn.JoinApart, Assert.Single(ring.Warnings).Code);

        // Copies meeting only along an edge (a diagonal step of one box) aren't joined, and the words say how they meet.
        var diagonal = await Last(boss, Node("op.pattern-line", ("shape", Up), Dir(4, 4, 0), Spacing(4, 4, 0), ("count", Plain(2)),
            ("result", Choice("join")), ("target", Ref(boss))));
        Assert.Equal(2, PartOf(diagonal).Solids().Count);
        Assert.Equal("1 of the pattern's 2 meets the solid itself or a copy joined to it only along an edge or at a point, which doesn't join them (counting the solid itself as number 1): " +
                     "the last, number 2, so the result is 2 separate solids.", Assert.Single(diagonal.Warnings).Message);

        // As a new solid, separate solids are what was asked for, and nothing is said; touching copies are one solid.
        Assert.Empty((await Last(boss, Node("op.pattern-line", ("shape", Up), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(3)),
            ("result", Choice("new"))))).Warnings);
        var touching = await Last(boss, Node("op.pattern-line", ("shape", Up), Dir(4, 0, 0), Spacing(4, 0, 0), ("count", Plain(3)),
            ("result", Choice("join")), ("target", Ref(boss))));
        Assert.Single(PartOf(touching).Solids());
        Assert.Empty(touching.Warnings);
    }

    [Theory]
    [InlineData("op.pattern-line")]
    [InlineData("op.pattern-circle")]
    public async Task A_row_or_a_rings_overlapping_copies_are_one_lump_and_the_node_says_so_in_its_words(string operation)
    {
        // The owner ruled (24 November 2026): a row's or a ring's overlapping copies warn, as a path's do. They are still
        // joined into one solid, and now said, and the node's own words say so: four 10 mm cubes 5 mm apart are one 2,500
        // mm³ lump, warned (PatternOverlapTests has the words).
        var cube = Box(10, 10, 10);
        var lump = await Last(cube, Node("op.pattern-line", ("shape", Up), Dir(5, 0, 0), Spacing(5, 0, 0), ("count", Plain(4)),
            ("result", Choice("join")), ("target", Ref(cube))));
        Assert.Equal(2500, PartOf(lump).Volume, 6);
        Assert.Single(PartOf(lump).Solids());
        Assert.Equal(BuiltIn.CopiesOverlap, Assert.Single(lump.Warnings).Code);

        var documentation = Registry.Default.Find(operation)!.Documentation;
        Assert.Contains("Copies that overlap each other are joined where they meet, and said", documentation, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pins_that_no_longer_go_through_a_thicker_plate_say_they_cut_blind_holes_from_below()
    {
        // A plate standing on the bed 5 mm thick, three 3 mm pins 6 mm tall on the bed beside it, copied 10 mm apart and cut
        // from it: holes through. The plate made 8 mm thick, the pins stop inside it and cut blind holes up from below,
        // which said nothing (the roadmap's known faults, 21 November 2026).
        Node Plate(double thick) => Node("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(thick)));
        var pin = Node("part.cylinder", ("diameter", Mm(3)), ("height", Mm(6)));
        var corner = Node("op.move", ("shape", Up), ("by", Vector(-10, 0, 0)));
        Node Holes(Node plate) => Node("op.pattern-line", ("shape", Up), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(3)),
            ("result", Choice("cut")), ("target", Ref(plate)));

        var thin = Plate(5);
        var through = await Last(thin, pin, corner, Holes(thin));
        Assert.Equal(40 * 20 * 5 - 3 * Math.PI * 1.5 * 1.5 * 5, PartOf(through).Volume, 4);
        Assert.Empty(through.Warnings);

        var thick = Plate(8);
        var blind = await Last(thick, pin, corner, Holes(thick));
        Assert.Equal(40 * 20 * 8 - 3 * Math.PI * 1.5 * 1.5 * 6, PartOf(blind).Volume, 4);
        var said = Assert.Single(blind.Warnings);
        Assert.Equal(BuiltIn.CutBlind, said.Code);
        Assert.Equal("Every one of the pattern's 3 stops inside the target, cutting a blind hole up from its underside, not through it.", said.Message);

        // Only some of them: 20 mm apart, the third is off the plate's end and cuts nothing, which is said too.
        var some = await Last(thick, pin, corner, Node("op.pattern-line", ("shape", Up), Dir(20, 0, 0), Spacing(20, 0, 0), ("count", Plain(3)),
            ("result", Choice("cut")), ("target", Ref(thick))));
        Assert.Contains(some.Warnings, w => w.Code == BuiltIn.CutMissed);
        Assert.Contains(some.Warnings, w => w.Code == BuiltIn.CutBlind &&
                                            w.Message == "2 of the pattern's 3 stop inside the target: the first 2, numbers 1 and 2, the solid itself the first, " +
                                                         "cutting blind holes up from its underside, not through it.");
        Assert.Contains("Extent Through", said.Try, StringComparison.Ordinal);
        Assert.Contains("To a depth", said.Try, StringComparison.Ordinal);

        // Pockets meant from below, as its advice says: the pattern a New solid, cut by a Cut after it, says nothing.
        var copies = Node("op.pattern-line", ("shape", Up), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(3)), ("result", Choice("new")));
        Assert.DoesNotContain((await Last(thick, pin, corner, copies, Node("op.cut", ("target", Ref(thick)), ("tool", Up)))).Warnings, w => w.Code == BuiltIn.CutBlind);
        Assert.Contains("choose New solid for the pattern's Result", said.Try, StringComparison.Ordinal);

        // A Cut node's tool is cut where the maker put it, from below too, and says nothing of it (the review: an
        // open-bottomed enclosure, a magnet's recess in an underside and a slot across one are ordinary work).
        var one = await Last(thick, pin, Node("op.cut", ("target", Ref(thick)), ("tool", Up)));
        Assert.DoesNotContain(one.Warnings, w => w.Code == BuiltIn.CutBlind);

        // A pocket cut down from the top, and a pin buried wholly inside, are no hole from below either.
        var high = Node("op.move", ("shape", Up), ("by", Vector(0, 0, 4)));
        Assert.DoesNotContain((await Last(thick, pin, high, Node("op.cut", ("target", Ref(thick)), ("tool", Up)))).Warnings, w => w.Code == BuiltIn.CutBlind);
        var small = Node("part.cylinder", ("diameter", Mm(3)), ("height", Mm(2)));
        var buried = Node("op.move", ("shape", Up), ("by", Vector(0, 0, 3)));
        Assert.DoesNotContain((await Last(thick, small, buried, Node("op.cut", ("target", Ref(thick)), ("tool", Up)))).Warnings, w => w.Code == BuiltIn.CutBlind);
    }

    [Fact]
    public async Task A_cut_meant_from_below_says_nothing()
    {
        // The review's three: an open-bottomed enclosure (50 × 50 × 30 less 46 × 46 × 28, both on the bed), a 10 mm magnet's
        // recess 3 mm deep in an 8 mm plate's underside, and a 4 × 30 × 2 slot right across a plate's underside.
        Node Standing(double l, double w, double h) => Node("part.box", ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h)));
        var shell = Standing(50, 50, 30);
        var hollow = Standing(46, 46, 28);
        var enclosure = await Last(shell, hollow, Node("op.cut", ("target", Ref(shell)), ("tool", Up)));
        Assert.Equal(50 * 50 * 30 - 46 * 46 * 28, PartOf(enclosure).Volume, 4);
        Assert.DoesNotContain(enclosure.Warnings, w => w.Code == BuiltIn.CutBlind);

        var plate = Standing(40, 30, 8);
        var magnet = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(3)));
        var recess = await Last(plate, magnet, Node("op.cut", ("target", Ref(plate)), ("tool", Up)));
        Assert.Equal(40 * 30 * 8 - Math.PI * 25 * 3, PartOf(recess).Volume, 4);
        Assert.DoesNotContain(recess.Warnings, w => w.Code == BuiltIn.CutBlind);

        var slot = Standing(4, 30, 2);
        var slotted = await Last(plate, slot, Node("op.cut", ("target", Ref(plate)), ("tool", Up)));
        Assert.Equal(40 * 30 * 8 - 4 * 30 * 2, PartOf(slotted).Volume, 4);
        Assert.DoesNotContain(slotted.Warnings, w => w.Code == BuiltIn.CutBlind);
    }

    [Fact]
    public async Task Copies_cut_from_the_solid_they_copy_are_an_error_not_an_empty_solid()
    {
        // A new pattern starts joined to the solid it copies; set to Cut, its target is still that solid, and the cut
        // leaves nothing. That was silent (an empty solid); it's the node's error, saying what to change.
        var cylinder = Node("part.cylinder", ("diameter", Mm(6)), ("height", Mm(20)), ("align", Choice("centre")));
        var pattern = Node("op.pattern-line", ("shape", Up), Dir(10, 0, 0), Spacing(10, 0, 0), ("count", Plain(3)),
                          ("result", Choice("cut")), ("target", Ref(cylinder)));
        var results = await new Evaluator().Evaluate(Linked(cylinder, pattern), TestContext.Current.CancellationToken);
        var error = Assert.IsType<ErrorValue>(results[pattern.Id]);
        Assert.Equal("swarf.empty-cut", error.Code);
        Assert.Contains("not the one the pattern copies", error.Try, StringComparison.Ordinal);
    }
}
