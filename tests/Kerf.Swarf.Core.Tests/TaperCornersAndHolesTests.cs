using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.Agreed;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// With a taper, an Extrude's corners sharp or rounded, and its holes leaning the other way or with the outside (step 2 of
/// docs/kerf-features.md): the volumes by hand, in the graph and in the C# it exports; how far each choice may go; and that
/// a taper without them is what it always was.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(25, "tapers of several choices each, built in the graph and in compiled C#, and every figure a refusal offers built as well (22 December 2026).")]
public sealed class TaperCornersAndHolesTests
{
    private const string Rounded = BuiltIn.RoundedCorners, Sharp = BuiltIn.SharpCorners, With = BuiltIn.HolesWithOutside, Other = BuiltIn.HolesOtherWay;

    private static double Tan(double degrees) => Math.Tan(degrees * Math.PI / 180);

    // A square of side a, each side moved out by x where the sides have gone that far: its corners sharp, or rounded where it grows.
    private static double SquareAt(double a, double x, bool rounded) => rounded && x > 0 ? a * a + 4 * a * x + Math.PI * x * x : (a + 2 * x) * (a + 2 * x);

    // The volume over a height of an area that is a quadratic of how far along it is: Simpson's rule, exact for one.
    private static double Over(double height, Func<double, double> area) => height / 6 * (area(0) + 4 * area(height / 2) + area(height));

    // A 20 mm square with a square hole of 8, leant by a taper for a height.
    private static double Holed(double height, double taper, bool rounded, bool with) => Over(height, z =>
        SquareAt(20, -z * Tan(taper), rounded) - SquareAt(8, z * Tan(taper) * (with ? -1 : 1), rounded));

    private static Node[] HoledSquare(double z = 0)
    {
        var (outer, inner) = (Rect(20, 20).WithArgument("plane", PlaneOf("XY", z)), Rect(8, 8).WithArgument("plane", PlaneOf("XY", z)));
        return [outer, inner, Node("op.cut", ("target", Ref(outer)), ("tool", Ref(inner))).Named("ring")];
    }

    private static Node Tapered(Node profile, double distance, double taper, string? corners = null, string? holes = null, string extent = "distance",
        string result = "new", Node? target = null)
    {
        var node = Node("op.extrude", ("profile", Ref(profile)), ("extent", Choice(extent)), ("taper", Deg(taper)), ("result", Choice(result)));
        node = extent == "through" ? node : node.WithArgument("distance", Mm(distance));
        node = corners is null ? node : node.WithArgument("corners", Choice(corners));
        node = holes is null ? node : node.WithArgument("holes", Choice(holes));
        return target is null ? node : node.WithArgument("target", Ref(target));
    }

    // The graph's own value, with no code compiled beside it.
    private static async Task<Value> Alone(params Node[] nodes)
    {
        var graph = Linked(nodes);
        return (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
    }

    public static TheoryData<double, string, string> Every()
    {
        var all = new TheoryData<double, string, string>();
        foreach (var taper in new[] { 10.0, -10 })
        {
            foreach (var corners in new[] { Sharp, Rounded })
            {
                foreach (var holes in new[] { Other, With })
                {
                    all.Add(taper, corners, holes);
                }
            }
        }

        return all;
    }

    [Theory]
    [MemberData(nameof(Every))]
    public async Task Each_choice_makes_the_solid_worked_out_by_hand(double taper, string corners, string holes)
    {
        var ring = HoledSquare();
        var (rounded, with) = (corners == Rounded, holes == With);
        var one = PartOf(await Last([.. ring, Tapered(ring[^1], 5, taper, corners, holes)]));
        Assert.Equal(Holed(5, taper, rounded, with), one.Volume, 6);

        // Below the profile, it leans the same way as it goes.
        var down = PartOf(await Last([.. ring, Tapered(ring[^1], -5, taper, corners, holes)]));
        Assert.Equal(one.Volume, down.Volume, 6);
        Assert.Equal(-5, down.Shape.Bounds().Value.Minimum.Z, 6);

        // Each half of a symmetric one leans away from the profile.
        Assert.Equal(2 * one.Volume, PartOf(await Last([.. ring, Tapered(ring[^1], 10, taper, corners, holes, "symmetric")])).Volume, 6);
    }

    [Theory]
    [MemberData(nameof(Every))]
    public async Task Each_choice_joins_cuts_and_intersects_and_goes_through(double taper, string corners, string holes)
    {
        var (rounded, with) = (corners == Rounded, holes == With);
        var box = Box(40, 40, 8);
        var ring = HoledSquare(4);
        async Task<double> Volume(double distance, string extent, string result) =>
            PartOf(await Last([box, .. ring, Tapered(ring[^1], distance, taper, corners, holes, extent, result, box)])).Volume;
        Assert.Equal(12800 + Holed(5, taper, rounded, with), await Volume(5, "distance", "join"), 5);
        Assert.Equal(12800 - Holed(5, taper, rounded, with), await Volume(5, "distance", "cut"), 5);
        Assert.Equal(Holed(5, taper, rounded, with), await Volume(5, "distance", "intersect"), 5);
        Assert.Equal(12800 - Holed(8, taper, rounded, with), await Volume(0, "through", "cut"), 5);
        Assert.Equal(Holed(8, taper, rounded, with), await Volume(0, "through", "intersect"), 5);
    }

    [Fact]
    public async Task The_crook_of_an_L_rounds_as_its_sides_lean_in()
    {
        // A 20 mm square less a 10 mm quarter: leaning in, the crook opens, and the corners round the outside close.
        var (whole, quarter) = (Rect(20, 20), Rect(10, 10).WithArgument("plane", PlaneOf("XY")));
        var aside = Node("op.move", ("shape", Ref(quarter)), ("by", Vector(5, 5, 0)));
        var crook = Node("op.cut", ("target", Ref(whole)), ("tool", Ref(aside)));
        double Area(double x, bool rounded) => (20 - 2 * x) * (20 - 2 * x) - 100 + (rounded ? (1 - Math.PI / 4) * x * x : 0);
        foreach (var corners in new[] { Sharp, Rounded })
        {
            var made = PartOf(await Last(whole, quarter, aside, crook, Tapered(crook, 6, 20, corners)));
            Assert.Equal(Over(6, z => Area(z * Tan(20), corners == Rounded)), made.Volume, 6);
        }
    }

    [Fact]
    public async Task Leaving_them_out_or_at_their_defaults_changes_nothing()
    {
        var ring = HoledSquare();
        Graph Of(string? corners, string? holes) => Linked([.. ring, Tapered(ring[^1], 5, 10, corners, holes)]);
        var plain = CSharpExport.Export(Of(null, null));
        Assert.DoesNotContain("rounded:", plain[plain.LastIndexOf("Tapered(", StringComparison.Ordinal)..], StringComparison.Ordinal);
        Assert.Equal(plain, CSharpExport.Export(Of(Sharp, Other)));
        Assert.Contains(", rounded: true, holesWith: true)", CSharpExport.Export(Of(Rounded, With)), StringComparison.Ordinal);
        var made = PartOf(await Last([.. ring, Tapered(ring[^1], 5, 10)]));
        Assert.Equal(Holed(5, 10, rounded: false, with: false), made.Volume, 6);
        Assert.Equal(global::Kerf.Modeling.Operations.Extrude(((SketchValue)await Alone(ring)).Sketch.Faces(), 5, new ModelExtrudeOptions { Taper = Angle.FromDegrees(10) }).Value.Volume, made.Volume);
    }

    [Fact]
    public async Task A_hole_that_closes_as_it_leans_with_the_outside_says_how_far_it_can_go()
    {
        // The 8 mm hole closes when each side has moved 4: at 45°, 4 mm along. The other way it would widen, and the walls
        // between, 6 mm thick, meet when each has moved 3.
        var ring = HoledSquare();
        var with = ErrorOf(await Last([.. ring, Tapered(ring[^1], 5, 45, holes: With)]));
        Assert.Equal(BuiltIn.TaperCloses, with.Code);
        Assert.Contains(" 4 mm along", with.Message, StringComparison.Ordinal);
        Assert.Contains("the Distance at most 3.99 mm", with.Try, StringComparison.Ordinal);
        Assert.Equal(Holed(3.99, 45, false, true), PartOf(await Last([.. ring, Tapered(ring[^1], 3.99, 45, holes: With)])).Volume, 6);

        var other = ErrorOf(await Last([.. ring, Tapered(ring[^1], 5, 45)]));
        Assert.Contains(" 3 mm along", other.Message, StringComparison.Ordinal);
        Assert.Contains("the Distance at most 2.99 mm", other.Try, StringComparison.Ordinal);

        // Leaning out with the hole the other way closes it too, as ever; with the outside, it widens and never meets it.
        Assert.Contains(" 4 mm along", ErrorOf(await Last([.. ring, Tapered(ring[^1], 5, -45)])).Message, StringComparison.Ordinal);
        Assert.Equal(Holed(30, -45, false, true), PartOf(await Last([.. ring, Tapered(ring[^1], 30, -45, holes: With)])).Volume, 4);
    }

    [Fact]
    public async Task Rounded_corners_go_further_where_a_sharp_one_would_meet_the_wall()
    {
        // A square hole turned 45° in a 20 mm square, its corners 2 mm from the walls' middles (a half-diagonal of 8). Leaning in at 45°, the
        // walls come in by x and a sharp corner goes out by √2 x, a rounded one by x: they meet at 2/(1 + √2) and at 1.
        const double side = 11.314; // 8 √2, as a sketch writes it
        var (outer, inner) = (Rect(20, 20), Rect(side, side));
        var turned = Node("op.rotate", ("shape", Ref(inner)), ("axis", AxisOf("Z")), ("angle", Deg(45)));
        var ring = Node("op.cut", ("target", Ref(outer)), ("tool", Ref(turned)));
        Node[] profile = [outer, inner, turned, ring];
        Assert.Contains(" 0.83 mm along", ErrorOf(await Last([.. profile, Tapered(ring, 5, 45)])).Message, StringComparison.Ordinal);
        Assert.Contains(" 1 mm along", ErrorOf(await Last([.. profile, Tapered(ring, 5, 45, Rounded)])).Message, StringComparison.Ordinal);
        Assert.Equal(BuiltIn.TaperCloses, ErrorOf(await Last([.. profile, Tapered(ring, 0.95, 45)])).Code);
        Assert.Equal(Over(0.95, z => SquareAt(20, -z, true) - SquareAt(side, z, true)), PartOf(await Last([.. profile, Tapered(ring, 0.95, 45, Rounded)])).Volume, 6);
    }

    [Fact]
    public async Task What_changes_nothing_is_said_as_a_note()
    {
        // A square leaning in opens no corner; and it has no hole.
        var square = Rect(20, 20);
        var both = Assert.IsType<PartValue>(await Alone(square, Tapered(square, 5, 10, Rounded, With)));
        Assert.Equal([BuiltIn.TaperRoundsNothing, BuiltIn.TaperNoHoles], both.Warnings.Select(w => w.Code));
        Assert.All(both.Warnings, w => Assert.True(w.Note));
        Assert.Contains("lean in", both.Warnings[0].Message, StringComparison.Ordinal);
        Assert.Equal(Over(5, z => SquareAt(20, -z * Tan(10), false)), both.Part.Volume, 6);

        // Leaning out it opens all four; and a disc has none whichever way.
        Assert.Empty((await Alone(square, Tapered(square, 5, -10, Rounded))).Warnings);
        var disc = Disc(10);
        Assert.Equal(BuiltIn.TaperRoundsNothing, Assert.Single((await Alone(disc, Tapered(disc, 5, -10, Rounded))).Warnings).Code);

        // A hole's corners open as it widens, so whether one does goes by Holes too.
        var ring = HoledSquare();
        Assert.Empty((await Alone([.. ring, Tapered(ring[^1], 5, 10, Rounded)])).Warnings);
        Assert.Equal(BuiltIn.TaperRoundsNothing, Assert.Single((await Alone([.. ring, Tapered(ring[^1], 5, 10, Rounded, With)])).Warnings).Code);
        Assert.Empty((await Alone([.. ring, Tapered(ring[^1], 5, 10, null, With)])).Warnings);
    }

    [Fact]
    public async Task They_are_hidden_where_there_is_no_taper()
    {
        var op = Registry.Default.Find("op.extrude")!;
        foreach (var name in new[] { "corners", "holes" })
        {
            var p = op.Parameter(name)!;
            Assert.True(p.Tucked);
            Assert.False(op.Uses(p, Graphs.Node.Args()));
            Assert.False(op.Uses(p, Graphs.Node.Args(("taper", Deg(0)))));
            Assert.False(op.Uses(p, Graphs.Node.Args(("taper", Deg(-0.0)))));
            Assert.True(op.Uses(p, Graphs.Node.Args(("taper", Deg(-3)))));
            // Up to the next face takes no taper, so nor these, whatever Taper it kept.
            Assert.False(op.Uses(p, Graphs.Node.Args(("taper", Deg(5)), ("extent", Choice(BuiltIn.UpToNextFace)))));
        }

        // Kept from when there was one, neither is used, and nothing is said of it: a straight solid.
        var square = Rect(20, 20);
        var straight = Assert.IsType<PartValue>(await Last(square, Tapered(square, 5, 0, Rounded, With)));
        Assert.Equal(2000, straight.Part.Volume, 6);
        Assert.Empty(straight.Warnings);
    }

    [Fact]
    public async Task A_taper_given_by_another_node_is_read_before_they_are()
    {
        var ring = HoledSquare();
        foreach (var degrees in new[] { 0.0, 10, -10 })
        {
            var angle = Node("value.number", ("value", Deg(degrees)), ("kind", Choice("angle"))).Named("lean");
            var made = Assert.IsType<PartValue>(await Last([angle, .. ring, Tapered(ring[^1], 5, 1, Rounded, With).WithArgument("taper", Ref(angle))]));
            Assert.Equal(Holed(5, degrees, true, true), made.Part.Volume, 6);
        }
    }

    [Fact]
    public async Task Driven_choices_are_followed_in_the_graph_and_the_code()
    {
        var ring = HoledSquare();
        foreach (var (corners, holes) in new[] { (Sharp, With), (Rounded, Other), (Rounded, With) })
        {
            var one = Node("value.choice", ("value", new Literal(new ChoiceValue(corners) { Of = [Sharp, Rounded] }))).Named("how");
            var two = Node("value.choice", ("value", new Literal(new ChoiceValue(holes) { Of = [Other, With] }))).Named("way");
            var node = Tapered(ring[^1], 5, -10).WithArgument("corners", Ref(one)).WithArgument("holes", Ref(two));
            Assert.Equal(Holed(5, -10, corners == Rounded, holes == With), PartOf(await Last([one, two, .. ring, node])).Volume, 6);
        }
    }

    [Fact]
    public async Task Slanted_and_up_to_a_face_refuse_a_taper_whatever_its_corners()
    {
        var ring = HoledSquare();
        var slanted = Tapered(ring[^1], 5, 10, Rounded, With).WithArgument("direction", Choice(BuiltIn.Slanted)).WithArgument("along", AxisOf("Z"));
        Assert.Equal("swarf.taper-slanted", ErrorOf(await Last([.. ring, slanted])).Code);
        var box = Box(40, 40, 4);
        var up = Node("op.move", ("shape", Ref(box)), ("by", Vector(0, 0, 20)));
        var to = Tapered(ring[^1], 5, 10, Rounded, With, BuiltIn.UpToFace).WithArgument("face", Select("select.faces", Ref(up), ".GroupBy(Axis.Z).First()"));
        Assert.Equal("swarf.taper-up-to-face", ErrorOf(await Last([box, up, .. ring, to])).Code);
    }

    [Fact]
    public async Task Turned_in_space_in_a_loop_a_group_and_off()
    {
        // On a plane of another way up, and turned: the same solid.
        var ring = HoledSquare();
        var turned = Node("op.rotate", ("shape", Ref(ring[^1])), ("axis", AxisOf("X")), ("angle", Deg(37)));
        Assert.Equal(Holed(5, -10, true, true), PartOf(await Last([.. ring, turned, Tapered(turned, 5, -10, Rounded, With)])).Volume, 6);

        // Each pass of a loop raises another on the last, and a group holds one.
        var box = Box(40, 40, 8);
        var loop = Node("flow.repeat", ("count", Plain(2)), ("from", Ref(box)));
        var on = HoledSquare(4);
        var raise = Tapered(on[^1], 5, 10, Rounded, With, result: "join", target: loop);
        loop = loop.WithBlocks(Block.Of("body", [.. on, raise]));
        // The second pass joins the same solid to it again, which adds nothing.
        Assert.Equal(12800 + Holed(5, 10, true, true), PartOf(await Alone(box, loop)).Volume, 5);
        var group = Node("value.group").WithBlocks(Block.Of("nodes", [.. ring, Tapered(ring[^1], 5, -10, Rounded, With)]));
        var from = Node("op.move", ("shape", Ref(group)), ("by", Vector(1, 0, 0)));
        Assert.Equal(Holed(5, -10, true, true), PartOf(await Last(group, from)).Volume, 6);

        // Off, it hands on the solid it would join.
        var off = Tapered(ring[^1], 5, 10, Rounded, With, result: "join", target: box) with { Suppressed = true };
        var after = Node("op.move", ("shape", Ref(off)), ("by", Vector(1, 0, 0)));
        Assert.Equal(12800, PartOf(await Last([box, .. ring, off, after])).Volume, 6);
    }

    [Fact]
    public async Task Several_faces_are_each_leant_with_their_own_holes()
    {
        var ring = HoledSquare();
        var small = Rect(6, 6);
        var aside = Node("op.move", ("shape", Ref(small)), ("by", Vector(40, 0, 0)));
        var both = Node("op.join", ("target", Ref(ring[^1])), ("tool", Ref(aside)));
        var made = PartOf(await Last([.. ring, small, aside, both, Tapered(both, 5, -10, Rounded, With)]));
        Assert.Equal(2, made.Solids().Count);
        Assert.Equal(Holed(5, -10, true, true) + Over(5, z => SquareAt(6, z * Tan(10), true)), made.Volume, 6);
    }

    [Fact]
    public async Task What_it_made_can_be_picked_its_rounded_corners_among_them()
    {
        // Four sides and four rounded corners round the outside, four sides of the hole, and an end.
        var ring = HoledSquare();
        var node = Tapered(ring[^1], 5, -10, Rounded).Named("flare");
        var made = Node("select.faces", ("select", new Selector(Selects.Faces, Ref(node), SelectorSteps.Of([new MadeByStep(Ref(node))]), null)));
        var plain = Tapered(ring[^1], 5, -10).Named("plain");
        var before = Node("select.faces", ("select", new Selector(Selects.Faces, Ref(plain), SelectorSteps.Of([new MadeByStep(Ref(plain))]), null)));
        var (rounded, sharp) = (await Alone([.. ring, node, made]), await Alone([.. ring, plain, before]));
        Assert.Equal(sharp.GetType(), rounded.GetType());
        if (rounded is FacesValue faces)
        {
            Assert.Equal(((FacesValue)sharp).Faces.Count + 4, faces.Faces.Count);
        }
    }

    [Fact]
    public async Task Saved_and_opened_again_they_are_as_they_were()
    {
        var ring = HoledSquare();
        var graph = Linked([.. ring, Tapered(ring[^1], 5, -10, Rounded, With)]);
        var text = GraphFile.Write(graph);
        var read = GraphFile.Read(text);
        Assert.Equal(text, GraphFile.Write(read));
        Assert.Equal(Holed(5, -10, true, true), PartOf((await new Evaluator().Evaluate(read, TestContext.Current.CancellationToken))[read.Nodes[^1].Id]).Volume, 6);
    }

    [Theory]
    [InlineData(1e-6, 5)]
    [InlineData(-1e-6, 5)]
    [InlineData(10, 0.001)]
    [InlineData(-10, 0.001)]
    [InlineData(-60, 500)]
    public async Task Tiny_and_large_ones_are_right(double taper, double height)
    {
        var ring = HoledSquare();
        foreach (var with in new[] { false, true })
        {
            if (!with && taper < -45)
            {
                continue; // the hole closes, as it leans the other way
            }

            var hand = Holed(height, taper, true, with);
            var made = PartOf(await Last([.. ring, Tapered(ring[^1], height, taper, Rounded, with ? With : Other)])).Volume;
            Assert.True(Math.Abs(hand - made) <= 1e-9 * hand + 1e-9, $"{made} for {hand}");
        }
    }

    [Fact]
    public async Task A_letter_a_sharp_taper_cant_go_round_is_offered_rounded_and_builds()
    {
        // The 4 of Liberation Sans, 1° over 1 mm: refused sharp, 0.0585 mm along (EllipseSplineTaperTests).
        var text = Node("sketch.text", ("text", new Literal(new TextValue("4"))), ("size", Mm(10)));
        var sharp = ErrorOf(await Last(text, Tapered(text, 1, 1)));
        Assert.Equal("swarf.taper-corner-unmet", sharp.Code);
        Assert.Contains("choose Rounded for the Corners (under More options)", sharp.Try, StringComparison.Ordinal);
        var made = Assert.IsType<PartValue>(await Last(text, Tapered(text, 1, 1, Rounded)));
        Assert.Empty(made.Warnings);
    }

    [Fact]
    public async Task A_shell_round_a_rounded_taper_that_fails_offers_square_corners_which_build()
    {
        // Kerf 0.12.1 can't round the corners outside a taper whose own corners are rounded, and can carry the walls on.
        var square = Rect(20, 20);
        var flared = Tapered(square, 10, -10, Rounded).Named("flared");
        Node Shell(string side, string corners) => Node("op.shell", ("openings", TopOf("select.faces", Ref(flared))), ("thickness", Mm(1)), ("side", Choice(side)), ("corners", Choice(corners)));
        var error = ErrorOf(await Alone(square, flared, Shell("outside", Rounded)));
        Assert.Contains("choose Sharp for the Corners", error.Try, StringComparison.Ordinal);
        Assert.True(PartOf(await Last(square, flared, Shell("outside", Sharp))).Volume > 0);
        Assert.True(PartOf(await Last(square, flared, Shell("inside", Rounded))).Volume > 0);
    }

    // A 40 mm square with two holes that touch: at a corner, or side by side, round.
    private static Node[] Touching(bool round)
    {
        var plate = Rect(40, 40);
        var (one, two) = round ? (Disc(4), Disc(4)) : (Rect(8, 8), Rect(8, 8));
        var (left, right) = (Node("op.move", ("shape", Ref(one)), ("by", round ? Vector(-4, 0, 0) : Vector(-4, -4, 0))), Node("op.move", ("shape", Ref(two)), ("by", round ? Vector(4, 0, 0) : Vector(4, 4, 0))));
        var first = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(left)));
        return [plate, one, two, left, right, first, Node("op.cut", ("target", Ref(first)), ("tool", Ref(right)))];
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Holes_that_touch_at_a_point_build_where_the_taper_draws_them_apart_and_not_where_it_draws_them_together(bool round)
    {
        var plate = Touching(round);
        double Hole(double x, bool rounded) => round ? Math.PI * (4 + x) * (4 + x) : SquareAt(8, x, rounded);
        foreach (var corners in new[] { Sharp, Rounded })
        {
            // Leaning in with the outside, or out the other way: each hole shrinks, and they part.
            foreach (var (taper, holes) in new[] { (5.0, With), (-5.0, Other) })
            {
                var made = PartOf(await Last([.. plate, Tapered(plate[^1], 5, taper, corners, holes)]));
                Assert.Equal(Over(5, z => SquareAt(40, -z * Tan(taper), corners == Rounded) - 2 * Hole(-z * Tan(5), false)), made.Volume, 5);
            }

            // The other two ways they grow into each other; and each way out offered is one that builds.
            foreach (var (taper, holes) in new[] { (-5.0, With), (5.0, Other) })
            {
                var refused = ErrorOf(await Last([.. plate, Tapered(plate[^1], 5, taper, corners, holes)]));
                Assert.Equal(BuiltIn.TaperCloses, refused.Code);
                Assert.StartsWith(taper < 0 ? "Lean it in (a positive Taper)" : "Lean it out (a negative Taper)", refused.Try!, StringComparison.Ordinal);
                Assert.True(PartOf(await Alone([.. plate, Tapered(plate[^1], 5, -taper, corners, holes)])).Volume > 0);
                Assert.Equal(holes == With, refused.Try!.Contains("choose Lean the other way for the Holes", StringComparison.Ordinal));
            }
        }
    }

    [Fact]
    public async Task A_hole_that_touches_the_edge_is_built_where_the_taper_draws_it_away_and_its_warning_says_so()
    {
        // A hole of radius 6 tangent inside a disc of 10: leaning out, the disc grows and the hole shrinks. The figures are
        // two cones', and Kerf warns that they touch at the start.
        var (disc, hole) = (Disc(10), Disc(6));
        var aside = Node("op.move", ("shape", Ref(hole)), ("by", Vector(4, 0, 0)));
        var crescent = Node("op.cut", ("target", Ref(disc)), ("tool", Ref(aside)));
        foreach (var corners in new[] { Sharp, Rounded })
        {
            var made = Assert.IsType<PartValue>(await Alone(disc, hole, aside, crescent, Tapered(crescent, 5, -5, corners)));
            Assert.Equal(Over(5, z => Math.PI * (Math.Pow(10 + z * Tan(5), 2) - Math.Pow(6 - z * Tan(5), 2))), made.Part.Volume, 5);
            var warned = Assert.Single(made.Warnings, w => w.Code == "modeling.taper-changes-shape");
            Assert.StartsWith("Two outlines of the profile touch", warned.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_way_out_that_kerf_cant_build_isnt_offered()
    {
        // A square hole turned 45°, its corner on the plate's edge: leaning out would draw it away, and Kerf can't build that.
        var (plate, hole) = (Rect(20, 20), Rect(Math.Round(4 * Math.Sqrt(2), 3), Math.Round(4 * Math.Sqrt(2), 3)));
        var turned = Node("op.rotate", ("shape", Ref(hole)), ("axis", AxisOf("Z")), ("angle", Deg(45)));
        var aside = Node("op.move", ("shape", Ref(turned)), ("by", Vector(6, 0, 0)));
        var ring = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(aside)));
        Node[] profile = [plate, hole, turned, aside, ring];
        foreach (var (taper, holes) in new[] { (5.0, Other), (5.0, With), (-5.0, With), (-5.0, Other) })
        {
            if (await Alone([.. profile, Tapered(ring, 5, taper, null, holes)]) is not ErrorValue refused)
            {
                continue;
            }

            if (refused.Try!.Contains("negative Taper", StringComparison.Ordinal))
            {
                Assert.True(PartOf(await Alone([.. profile, Tapered(ring, 5, -5)])).Volume > 0, refused.Try);
            }
        }
    }

    // What an Extrude of text comes to, and every figure its refusal offers tried in turn.
    private static async Task<Value> Offered(Node text, double distance, double taper, string? corners = null, string? holes = null)
    {
        var value = await Alone(text, Tapered(text, distance, taper, corners, holes));
        if (value is ErrorValue refused)
        {
            if (System.Text.RegularExpressions.Regex.Match(refused.Try!, @"Distance at most ([\d.]+) mm") is { Success: true } far)
            {
                Assert.True(await Alone(text, Tapered(text, double.Parse(far.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), taper, corners, holes)) is PartValue, refused.Try);
            }

            if (System.Text.RegularExpressions.Regex.Match(refused.Try!, @"taper at most (-?[\d.]+)°") is { Success: true } lean)
            {
                Assert.True(await Alone(text, Tapered(text, distance, double.Parse(lean.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), corners, holes)) is PartValue, refused.Try);
            }
        }

        return value;
    }

    private static Node Letters(string text, double size) => Node("sketch.text", ("text", new Literal(new TextValue(text))), ("size", Mm(size)));

    [Theory]
    [InlineData("4", 40, 2, -5)]
    [InlineData("8", 40, 0.85, -3)]
    [InlineData("8", 20, 0.4, -3)]
    public async Task A_letter_kerf_cant_offset_in_its_plane_is_built_where_kerfs_own_taper_builds_it_and_says_it_wasnt_checked(string letter, double size, double distance, double taper)
    {
        // Kerf's planar offset of these fails or is approximate at figures well inside their limit, which says nothing of the
        // taper: refused, before, as changing shape. The solid's area is worked out apart, by its slices.
        var text = Letters(letter, size);
        var made = Assert.IsType<PartValue>(await Alone(text, Tapered(text, distance, taper)));
        Assert.Contains(made.Warnings, w => w.Message.Contains("can't be offset in its plane", StringComparison.Ordinal));
        var start = ((SketchValue)await Alone(text)).Sketch.Faces().ToList();
        foreach (var part in new[] { 0.25, 0.5, 0.75 })
        {
            var cut = Slice(made.Part, distance * part);
            var length = start.Sum(f => f.Edges().Sum(e => e.Length));
            // Each side moved out by x (each hole's in): the outline's length times x, but for what the corners add, under 20 x².
            var x = distance * part * Tan(-taper);
            Assert.InRange(cut - start.Sum(f => f.Area) - length * x, -40 * x * x, 40 * x * x);
        }
    }

    private static double Slice(Part part, double z) =>
        global::Kerf.Modeling.Operations.Section(part.Shape, Frame3D.XY.Offset(z)).Value.Faces().Sum(f => f.Area);

    [Theory]
    [InlineData("a", 10, 1, -3, Sharp, With)]
    [InlineData("8", 10, 0.5, -3, null, null)]
    [InlineData("h", 10, 0.5, -3, null, null)]
    [InlineData("g", 10, 1, 3, Rounded, null)]
    [InlineData("q", 10, 1, -3, Rounded, null)]
    [InlineData("Hello 8h", 10, 0.2, -3, null, null)]
    public async Task A_figure_offered_is_one_that_builds(string text, double size, double distance, double taper, string? corners, string? holes) =>
        await Offered(Letters(text, size), distance, taper, corners, holes);

    [Fact]
    public async Task A_length_driven_into_the_taper_is_refused_in_the_code_as_in_the_graph()
    {
        // C#'s numbers are bare doubles, so 6 mm was built as 6°.
        var square = Rect(20, 20);
        var number = Node("value.number", ("value", Mm(6)), ("kind", Choice("length"))).Named("wide");
        foreach (var given in new Argument[]
        {
            Ref(number), new Call("math.multiply", 1, Graphs.Node.Args(("a", Ref(number)), ("b", new Literal(new NumberValue(2, Values.Dimension.None))))),
            new Call("math.negate", 1, Graphs.Node.Args(("a", Ref(number)))),
        })
        {
            var refused = ErrorOf(await Last(number, square, Tapered(square, 5, 1).WithArgument("taper", given))); // compiled and run beside it
            Assert.Equal("swarf.wrong-argument", refused.Code);
            Assert.Contains("needs an angle, not a length", refused.Message, StringComparison.Ordinal);
        }

        // A ratio of two lengths times an angle is an angle: taken.
        var ratio = new Call("math.multiply", 1, Graphs.Node.Args(("a", new Call("math.divide", 1, Graphs.Node.Args(("a", Ref(number)), ("b", new Literal(new NumberValue(3, Values.Dimension.Length)))))), ("b", Deg(5))));
        Assert.Equal(Over(5, z => SquareAt(20, -z * Tan(10), false)), PartOf(await Last(number, square, Tapered(square, 5, 1).WithArgument("taper", ratio))).Volume, 6);
    }
}
