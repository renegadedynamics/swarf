using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.Agreed;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Up to the next and the last face, point by point (C9): each point of the profile goes until it first meets the solid (or
/// first leaves it, from inside), or to where its line leaves it for good, whatever stands in the way of only some of them.
/// Every volume is worked out by hand, or from the boxes' own figures, and made in the graph and in the C# it exports.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(80, "One case runs a 20 s limit out, and each other is cut in the graph and again in its code: 1 min in all, more on a loaded machine (22 December 2026).")]
public sealed class ExtrudeNextTests
{
    private const string Next = BuiltIn.UpToNextFace, LastFace = BuiltIn.UpToLastFace;

    private static Node Square(double z, double size = 10) => Rect(size, size).WithArgument("plane", PlaneOf("XY", z));

    private static Node Moved(Node shape, double x, double y, double z) => Node("op.move", ("shape", Ref(shape)), ("by", Vector(x, y, z)));

    private static Node Turned(Node shape, string axis, double angle) => Node("op.rotate", ("shape", Ref(shape)), ("axis", AxisOf(axis)), ("angle", Deg(angle)));

    private static Node Joined(Node a, Node b) => Node("op.join", ("target", Ref(a)), ("tool", Ref(b)));

    private static Node Cut(Node a, Node b) => Node("op.cut", ("target", Ref(a)), ("tool", Ref(b)));

    private static Node Rod(double diameter) => Node("part.cylinder", ("diameter", Mm(diameter)), ("height", Mm(100)), ("align", Choice("centre")));

    private static Node Ball(double diameter) => Node("part.sphere", ("diameter", Mm(diameter)), ("align", Choice("centre")));

    // Up to the solid that is the last of the nodes: a new solid of it, or combined with it.
    private static Node[] To(string extent, Node profile, string result, Node[] solid, Argument? along = null)
    {
        var node = Node("op.extrude", ("profile", Ref(profile)), ("extent", Choice(extent)), ("result", Choice(result)), (result == "new" ? "of" : "target", Ref(solid[^1])));
        return [.. solid, profile, along is null ? node : node.WithArgument("direction", Choice(BuiltIn.Slanted)).WithArgument("along", along)];
    }

    private static async Task Is(double volume, string extent, Node profile, Node[] solid, string result = "new", Argument? along = null) =>
        Assert.Equal(volume, PartOf(await Last(To(extent, profile, result, solid, along))).Volume, 4);

    // A plate 60 × 60 × 4, z from 38 to 42, and what is below it.
    private static Node[] Under(params Node[] below)
    {
        var plate = Box(60, 60, 4);
        var up = Moved(plate, 0, 0, 40);
        return [plate, up, .. below, Joined(up, below[^1])];
    }

    // A 40 × 40 plate, z 18 to 22, and a shelf over x 0 to 20, z 8 to 10, held to it by a wall at x 15 to 20, past the path.
    private static Node[] Shelf()
    {
        var (plate, shelf, wall) = (Box(40, 40, 4), Box(20, 40, 2), Box(5, 40, 12));
        var (up, out1, held) = (Moved(plate, 0, 0, 20), Moved(shelf, 10, 0, 9), Moved(wall, 17.5, 0, 14));
        var both = Joined(up, out1);
        return [plate, up, shelf, out1, wall, held, both, Joined(both, held)];
    }

    [Fact]
    public async Task What_an_overhang_hides_is_left_out()
    {
        await Is(50 * 8 + 50 * 18, Next, Square(0), Shelf());
        await Is(9600 + 1300, Next, Square(0), Shelf(), "join");
        await Is(2200, LastFace, Square(0), Shelf());
        // Down from above: half the path ends under the plate, half under the shelf.
        await Is(50 * 22 + 50 * 32, LastFace, Square(40), Shelf());
        await Is(9600 - 50 * 4 - 50 * 6, LastFace, Square(40), Shelf(), "cut");
        await Is(50 * 4 + 50 * 6, LastFace, Square(40), Shelf(), "intersect");
    }

    [Theory]
    // The lower over x > 0 and the upper over x < 0, meeting in plan at x = 0; and overlapping by 6 mm.
    [InlineData(20, 50 * 8 + 50 * 14, 50 * 12 + 50 * 18)]
    [InlineData(17, 80 * 8 + 20 * 14, 20 * 12 + 80 * 18)]
    public async Task Two_solids_that_cover_the_path_between_them_do(double aside, double next, double last)
    {
        var plate = Box(40, 40, 4);
        var (low, high) = (Moved(plate, aside, 0, 0), Moved(plate, -aside, 0, 6));
        Node[] both = [plate, low, high, Joined(low, high)];
        await Is(next, Next, Square(-10), both);
        await Is(last, LastFace, Square(-10), both);
    }

    [Theory]
    // Half a millimetre between them in plan, or a bar across the path alone: some of the profile meets nothing.
    [InlineData(20.25, 40)]
    [InlineData(100, 4)]
    public async Task A_point_that_meets_nothing_is_refused(double aside, double wide)
    {
        var plate = Box(aside == 100 ? wide : 40, 40, 4);
        Node[] solid = [plate, Moved(plate, aside == 100 ? 0 : aside, 0, 0)];
        if (aside != 100)
        {
            var other = Moved(plate, -aside, 0, 6);
            solid = [.. solid, other, Joined(solid[^1], other)];
        }

        foreach (var extent in new[] { Next, LastFace })
        {
            Assert.Equal(BuiltIn.UpToPastTheFace, ErrorOf(await Last(To(extent, Square(-10), "new", solid))).Code);
        }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(10)]
    [InlineData(12)]
    public async Task From_inside_it_stops_at_a_hole_narrower_or_wider_than_the_profile(double diameter)
    {
        // A 40 mm cube with a hole along Y through its middle, cut into from its top: over the hole, down to the hole; past
        // its sides, right through.
        var (cube, rod) = (Box(40, 40, 40), Rod(diameter));
        var lying = Turned(rod, "X", 90);
        Node[] solid = [cube, rod, lying, Cut(cube, lying)];
        var (r, half) = (diameter / 2, Math.Min(diameter / 2, 5));
        var above = half * Math.Sqrt(Math.Max(0, r * r - half * half)) + r * r * Math.Asin(half / r);
        var left = 64000 - Math.PI * r * r * 40;
        var made = 10 * (400 - 2 * half * 20 - above);
        await Is(left - made, Next, Square(20), solid, "cut");
        await Is(made, Next, Square(20), solid, "intersect");
        await Is(left - 4000 + 20 * above, LastFace, Square(20), solid, "cut");
    }

    [Fact]
    public async Task From_inside_it_stops_at_a_hollow_wholly_in_its_path()
    {
        var cube = Box(40, 40, 40);
        var (square, round) = (Box(4, 4, 30), Ball(6));
        await Is(84 * 40 + 16 * 5, Next, Square(20), [cube, square, Cut(cube, square)], "intersect");
        await Is(4000 - Math.PI * 9 * 20 - 18 * Math.PI, Next, Square(20), [cube, round, Cut(cube, round)], "intersect");
    }

    [Fact]
    public async Task It_goes_round_what_floats_in_its_path_at_any_height()
    {
        // Two bars at two heights, one partly over the other; and a small block wholly in the path.
        var bar = Box(4, 100, 2);
        var (low, high) = (Moved(bar, 0, 0, 11), Moved(bar, 1, 0, 21));
        await Is(40 * 10 + 10 * 20 + 50 * 38, Next, Square(0), Under(bar, low, high, Joined(low, high)));
        await Is(4200, LastFace, Square(0), Under(bar, low, high, Joined(low, high)));
        var block = Box(4, 4, 2);
        await Is(16 * 10 + 84 * 38, Next, Square(0), Under(block, Moved(block, 0, 0, 11)));
        // The last over the bars, from under a plate below them both.
        var plate = Box(40, 40, 4);
        var one = Joined(plate, low);
        await Is(50 * 10 + 10 * 20 + 40 * 30, LastFace, Square(-8), [plate, bar, low, high, one, Joined(one, high)]);
    }

    [Fact]
    public async Task It_goes_round_balls_rods_and_cones()
    {
        // Each about z = 15 under the plate, whose underside is z = 38: what is over its middle, and half of it, left out.
        var ball = Ball(6);
        await Is(3800 - Math.PI * 9 * 23 - 18 * Math.PI, Next, Square(0), Under(ball, Moved(ball, 0, 0, 15)));
        var rod = Rod(4);
        var lying = Turned(rod, "X", 90);
        await Is(3800 - 10 * (4 * 23 + 2 * Math.PI), Next, Square(0), Under(rod, lying, Moved(lying, 0, 0, 15)));
        // Ending 7 mm into the path.
        await Is(3800 - 7 * (4 * 23 + 2 * Math.PI), Next, Square(0), Under(rod, lying, Moved(lying, 0, 48, 15)));
        // Leaning 30° up along the path, its middle at z = 18: its half depth over any point is 1 / cos 30° of a level one's.
        var leaning = Turned(rod, "X", 60);
        await Is(3800 - 10 * (4 * 20 + 2 * Math.PI / Math.Cos(Math.PI / 6)), Next, Square(0), Under(rod, leaning, Moved(leaning, 0, 0, 18)));
        // A cone on its side: a triangle of 18 mm² seen from below.
        var cone = Node("part.cone", ("diameter", Mm(6)), ("tip", Mm(0)), ("height", Mm(6)), ("align", Choice("centre")));
        var side = Turned(cone, "X", 90);
        await Is(3800 - 18 * 23 - 9 * Math.PI, Next, Square(0), Under(cone, side, Moved(side, 0, 0, 15)));
        // A flat ring, round a middle circle of 3.5 mm.
        var ring = Node("part.torus", ("diameter", Mm(9)), ("tube", Mm(2)), ("align", Choice("centre")));
        await Is(3800 - 14 * Math.PI * 23 - 3.5 * Math.PI * Math.PI, Next, Square(0), Under(ring, Moved(ring, 0, 0, 15)));
    }

    [Fact]
    public async Task An_outline_Swarf_cant_follow_is_refused_never_guessed()
    {
        var ring = Node("part.torus", ("diameter", Mm(9)), ("tube", Mm(2)), ("align", Choice("centre")));
        var upright = Turned(ring, "X", 90);
        var error = ErrorOf(await Last(To(Next, Square(0), "new", Under(ring, upright, Moved(upright, 0, 0, 15)))));
        Assert.Equal(FeatureDepth.NextNotJudged, error.Code);
        Assert.Contains("overhangs what is behind it", error.Message, StringComparison.Ordinal);
        Assert.Contains("choose Up to the last face", error.Try, StringComparison.Ordinal);
        // Which the ring, part way along, doesn't trouble.
        await Is(4200, LastFace, Square(0), Under(ring, upright, Moved(upright, 0, 0, 15)));
        // Where it is the last that can't be judged, the last isn't the way out: the ring on top of the plate.
        var last = ErrorOf(await Last(To(LastFace, Square(0), "new", Under(ring, upright, Moved(upright, 0, 0, 60)))));
        Assert.Equal(FeatureDepth.NextNotJudged, last.Code);
        Assert.DoesNotContain("Up to the last face", last.Try, StringComparison.Ordinal);
    }

    // A plate with a ball under it, as Kerf's own parts, and a square to go up to it from.
    private static (IReadOnlyList<Face> Profile, Part Solid) PastABall() =>
        ([new Kerf.Modeling.Rectangle(10, 10).Faces().Single()],
            new Part(Placement.Translation(0, 0, 40) * new Kerf.Modeling.Box(60, 60, 4)).Add(new Part(Placement.Translation(0, 0, 15) * new Kerf.Modeling.Sphere(3))).Value);

    [Fact]
    public void Out_of_time_it_is_refused_saying_so_and_cancelled_it_is_cancelled()
    {
        var (profile, solid) = PastABall();
        var refused = Assert.Throws<Refused>(() => FeatureDepth.UpToNext(profile, solid, false, false, out _, seconds: 0));
        Assert.Equal(FeatureDepth.NextOutOfTime, refused.Code);
        Assert.Contains("Choose a longer Try for", refused.Try, StringComparison.Ordinal);
        Assert.True(refused.RanOutOfTime && ErrorValue.Of(refused).RanOutOfTime); // so it is never remembered as the node's result (RanOutOfTimeTests)
        // With time to spare, the time is no part of the answer.
        var (some, more) = (FeatureDepth.UpToNext(profile, solid, false, false, out _, seconds: 60), FeatureDepth.UpToNext(profile, solid, false, false, out _, seconds: 600));
        Assert.Equal(some.Volume, more.Volume);
        // Nothing overhangs on the way to the last, so there is nothing to time.
        Assert.Equal(4200, FeatureDepth.UpToNext(profile, solid, true, false, out _, seconds: 600).Volume, 5);

        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        using (Kerf.Cancellation.Use(stopped.Token))
        {
            Assert.ThrowsAny<OperationCanceledException>(() => FeatureDepth.UpToNext(profile, solid, false, false, out _, seconds: 0));
        }
    }

    // Three thin tubes crossing: Kerf took over four minutes to cut what they hide, so 20 seconds is too short on any computer.
    private static Part CrossedTubes()
    {
        static Part Tube(double radius, double height, Vector3D about, double turn, double x, double y, double z) =>
            (new Part(new Kerf.Modeling.Cylinder(radius + 1, height)) - new Part(new Kerf.Modeling.Cylinder(radius, height)))
                .Rotated(new Axis3D(Point3D.Origin, new Direction3D(about)), Angle.FromDegrees(turn)).Moved(Placement.Translation(x, y, z));
        return Tube(5.4258625020393465, 13.420969178630491, new(-0.6864058658796485, 0.43537997796349365, -0.5824871346858383), 90, -2.3292928609667776, 5.398062958101772, 27.058566007324757)
            + Tube(3.026460228500171, 5.426499859162839, new(0.8546216102138192, -0.43912713839810086, 0.27710875063381507), 231.298034913511, 1.981055435715735, 7.814140900882958, 21.88299958123034)
            + Tube(6.163580387441246, 9.660554019576196, new(0.48558864066957996, 0.8002925783809031, 0.3517605166034355), 90, 5.053952118872642, -4.683070002441793, 20.569790659737677);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_profile_that_goes_past_the_solid_is_told_so_before_any_time_is_spent_on_overhangs(bool last)
    {
        // The tubes alone, with nothing across the profile's middle: longer would never help, so it isn't what is offered.
        var ring = (new Part(new Kerf.Modeling.Cylinder(7, 1)) - new Part(new Kerf.Modeling.Cylinder(3, 1))).Moved(Placement.Translation(0, 0, 60.5));
        var refused = Assert.Throws<Refused>(() => FeatureDepth.UpToNext([.. ring.Faces().Where(f => f.Center().Z > 60.9)], CrossedTubes(), last, true, out _));
        Assert.Equal("swarf.up-to-past-the-face", refused.Code);
        Assert.False(refused.RanOutOfTime);
    }

    [Fact]
    public async Task An_extrude_that_runs_out_isnt_worked_out_again_for_an_edit_elsewhere()
    {
        // The node itself, at the shortest a maker can give it: past the tubes to a plate that lies across the whole profile.
        var solid = new PartValue(CrossedTubes() + new Part(new Kerf.Modeling.Box(60, 60, 4)).Moved(Placement.Translation(0, 0, 5)));
        var registry = new Registry(BuiltIn.All.Append(new Operation
        {
            Id = "test.tubes", DisplayName = "Tubes", Category = "Test", NameStem = "tubes", Parameters = [],
            Output = ValueKind.Part, Chain = Chain.None, Export = _ => "null", Evaluate = _ => solid,
        }));
        var evaluator = new Evaluation.Evaluator(registry);
        var (outer, inner, tubes) = (Disc(7), Disc(3), Node("test.tubes"));
        var ring = Node("op.cut", ("target", Ref(outer)), ("tool", Ref(inner)));
        var above = Node("sketch.place", ("sketch", Ref(ring)), ("plane", PlaneOf("XY", 60)));
        var up = Node("op.extrude", ("profile", Ref(above)), ("extent", Choice(Next)), ("result", Choice("cut")), ("target", Ref(tubes)));
        var elsewhere = Node("value.number", ("value", Plain(1)));
        async Task<ErrorValue> Run(double n) => Assert.IsType<ErrorValue>((await evaluator.Evaluate(
            Graph.Of(outer, inner, ring, above, tubes, up, elsewhere.WithArgument("value", Plain(n))), TestContext.Current.CancellationToken))[up.Id]);

        var error = await Run(1);
        Assert.Equal(FeatureDepth.NextOutOfTime, error.Code);
        Assert.True(error.RanOutOfTime);
        var worked = evaluator.Computations;
        Assert.Equal(error, await Run(2));
        Assert.Equal(worked + 1, evaluator.Computations); // the number alone
    }

    [Fact]
    public async Task How_long_to_try_for_is_a_choice_the_code_keeps()
    {
        var ball = Ball(6);
        var nodes = To(Next, Square(0), "new", Under(ball, Moved(ball, 0, 0, 15)));
        // One definition, a Loft's and an Extrude's.
        var (extrude, loft) = (Registry.Default["op.extrude"].Parameter("try-for")!, Registry.Default["op.loft"].Parameter("try-for")!);
        Assert.Equal(loft.Choices!.Select(c => (c.Key, c.Name)), extrude.Choices!.Select(c => (c.Key, c.Name)));
        Assert.Equal((loft.DisplayName, loft.Default, loft.Tucked), (extrude.DisplayName, extrude.Default, extrude.Tucked));
        Assert.DoesNotContain("seconds:", Export.CSharpExport.Export(Linked(nodes)), StringComparison.Ordinal);
        nodes[^1] = nodes[^1].WithArgument("try-for", Choice("2-minutes"));
        Assert.Contains(", seconds: 120", Export.CSharpExport.Export(Linked(nodes)), StringComparison.Ordinal);
        Assert.Equal(3800 - Math.PI * 9 * 23 - 18 * Math.PI, PartOf(await Last(nodes)).Volume, 4);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_path_whose_far_end_isnt_where_it_should_be_is_refused(bool last)
    {
        // A way that isn't one long puts the end looked at past the path's: a line that meets nothing would go unseen there.
        var (profile, solid) = PastABall();
        var refused = Assert.Throws<Refused>(() => FeatureDepth.UpToNext(profile, solid, last, false, out _, new Vector3D(0, 0, 2)));
        Assert.Equal(FeatureDepth.NextNotJudged, refused.Code);
    }

    [Fact]
    public async Task A_free_form_side_is_met_where_it_is_and_surely()
    {
        // A waisted body, smooth through three circles, met from the side at its waist.
        var (wide, narrow) = (Disc(10), Disc(5));
        Node At(Node sketch, double height) => Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneOf("XY", height)));
        var sections = Node("value.list").WithBlocks(Block.Of("items", [At(wide, 0), At(narrow, 10), At(wide, 20)]));
        var body = Node("op.loft", ("sections", Ref(sections)), ("result", Choice("new")));
        Node[] made = [wide, narrow, sections, body];
        var profile = Rect(4, 4).WithArgument("plane", PlaneOf("YZ", 30));
        // The profile's middle is at z = 0, so the body is brought down to it.
        var lowered = Moved(body, 0, 0, -10);
        Node[] solid = [.. made, lowered];
        var next = await Last(To(Next, profile, "new", solid));
        Assert.DoesNotContain(next.Warnings, w => w.Code == FeatureDepth.UpToUnsure);
        // About 30 - (5 + z² / 20 - y² / 10) long, over the square: 25.07 mm.
        Assert.InRange(PartOf(next).Volume, 16 * 25.0, 16 * 25.15);
        // To the last, right through and out of the far side: a mirror image, so the two together are the whole 60 mm across.
        Assert.Equal(16 * 60, PartOf(next).Volume + PartOf(await Last(To(LastFace, profile, "new", solid))).Volume, 3);
    }

    [Fact]
    public async Task Slanted_it_is_judged_along_the_slant()
    {
        static Argument Way(double x, double z) => new Call("axis.along", 1, Graphs.Node.Args(("point", Vector(0, 0, 0)), ("direction", Vector(x, 0, z))));

        // At 45° in X, a bar x 10 to 14, z 10 to 12, under a plate: lines from x 0 to 4 meet its underside at z = 10, those
        // from -2 to 0 its side, at z = 10 - x, and the rest the plate at z = 38.
        var (plate, bar) = (Box(200, 200, 4), Box(4, 100, 2));
        var (up, aside) = (Moved(plate, 0, 0, 40), Moved(bar, 12, 0, 11));
        Node[] solid = [plate, up, bar, aside, Joined(up, aside)];
        await Is(10 * (4 * 10 + 2 * 11 + 4 * 38), Next, Square(0), solid, along: Way(1, 1));
        await Is(4200, LastFace, Square(0), solid, along: Way(1, 1));
        // Past a ball, which hides a round of its own size square to the way.
        var ball = Ball(6);
        var from = Square(0);
        Node[] under = Under(ball, Moved(ball, 5, 0, 15));
        await Is(3800 - Math.PI * 9 * 23 * Math.Sqrt(10) / 3 - 18 * Math.PI, Next, from, under, along: Way(1, 3));
    }

    [Fact]
    public async Task Faces_at_two_heights_are_each_judged_from_their_own()
    {
        // The tops of two posts, z = 5 and z = 7, under a plate at z = 28; and a step over the first, its underside z = 7.
        var (a, b, plate, step) = (Box(10, 10, 10), Box(10, 10, 14), Box(100, 100, 4), Box(24, 100, 4));
        var (aside, up, over) = (Moved(b, 20, 0, 0), Moved(plate, 0, 0, 30), Moved(step, 0, 0, 9));
        var (posts, both) = (Joined(a, aside), Joined(up, over));
        Node Tops(string extent) => Node("op.extrude", ("profile", Select("select.faces", Ref(posts), ".Where(GeomType.Plane).ParallelTo(Axis.Z).Near(10, 0, 100, 2)")),
            ("extent", Choice(extent)), ("of", Ref(both)), ("result", Choice("new")));
        Node[] made = [a, b, plate, step, aside, up, over, posts, both];
        Assert.Equal(100 * 2 + 100 * 21, PartOf(await Last([.. made, Tops(Next)])).Volume, 5);
        Assert.Equal(100 * 27 + 100 * 25, PartOf(await Last([.. made, Tops(LastFace)])).Volume, 5);
    }

    [Fact]
    public void Any_boxes_in_any_places_are_met_point_by_point()
    {
        // Boxes on a 1 mm grid, so each square millimetre of an 8 × 8 profile is one line, worked out from their figures.
        var (made, past) = (0, 0);
        for (var seed = 0; seed < 40; seed++)
        {
            var random = new Random(seed);
            var boxes = Enumerable.Range(0, random.Next(2, 6)).Select(_ => (X: random.Next(-6, 7), Y: random.Next(-6, 7), Z: random.Next(0, 30),
                A: random.Next(1, 9), B: random.Next(1, 9), C: random.Next(1, 6))).ToList();
            if (seed % 3 > 0)
            {
                boxes.Add((0, 0, 40, 30, 30, 3));
            }

            Part Of((int X, int Y, int Z, int A, int B, int C) b) => new(new Kerf.Modeling.Box(2 * b.A, 2 * b.B, 2 * b.C).Shape is var s
                ? new ShapeList<Shape>([Frame3D.At(new Point3D(-b.X, -b.Y, -b.Z)).ToLocalCoordinates(s)]).Solids() : null!);
            var solid = boxes.Skip(1).Aggregate(Of(boxes[0]), (whole, b) => whole.Add(Of(b)).Value);
            var profile = Of((0, 0, -11, 4, 4, 1)).Faces().OrderBy(f => f.Center().Z).Last();
            foreach (var last in new[] { false, true })
            {
                double? volume = 0;
                for (var n = 0; n < 64; n++)
                {
                    var (x, y) = (n / 8 - 3.5, n % 8 - 3.5);
                    var over = boxes.Where(b => Math.Abs(x - b.X) < b.A && Math.Abs(y - b.Y) < b.B).ToList();
                    volume = over.Count == 0 ? null : volume + 10 + (last ? over.Max(b => b.Z + b.C) : over.Min(b => b.Z - b.C));
                }

                if (volume is { } expected)
                {
                    Assert.Equal(expected, FeatureDepth.UpToNext([profile], solid, last, false, out _).Volume, 5);
                    made++;
                }
                else
                {
                    var refused = Assert.Throws<Refused>(() => FeatureDepth.UpToNext([profile], solid, last, false, out _));
                    Assert.Contains(refused.Code, new[] { BuiltIn.UpToPastTheFace, BuiltIn.UpToNotReached });
                    past++;
                }
            }
        }

        Assert.True(made > 40 && past > 10, $"{made} made, {past} refused.");
    }
}
