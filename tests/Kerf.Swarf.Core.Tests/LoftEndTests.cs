using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// How a loft leaves its first section and arrives at its last (step 12a of docs/kerf-features.md): each end measured on
/// the solid made, beside the section, never by Kerf's report alone; what can't be made refused in a maker's words; and the
/// exported C# compiled and compared.
/// </summary>
public sealed class LoftEndTests
{
    private static async Task<(Graph Graph, IReadOnlyDictionary<NodeId, Value> Results)> Run(params Node[] nodes)
    {
        var graph = Linked(nodes);
        return (graph, await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken));
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part
        : throw new Xunit.Sdk.XunitException(v is ErrorValue e ? $"{e.Code}: {e.Message} / {e.Try} / {e.Detail}" : $"Not a solid: {v}");

    // The last node's solid, and the same from its exported C#: every case here is held to both.
    private static async Task<(Part Part, Value Value)> Made(params Node[] nodes)
    {
        var (graph, results) = await Run(nodes);
        var value = results[graph.Nodes[^1].Id];
        var part = PartOf(value);
        Assert.True(part.IsValid);
        var exported = Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph)));
        Assert.Equal(part.Volume, exported.Volume, 9);
        return (part, value);
    }

    private static async Task<ErrorValue> Refused(params Node[] nodes)
    {
        var (graph, results) = await Run(nodes);
        var error = Assert.IsType<ErrorValue>(results[graph.Nodes[^1].Id]);
        Assert.False(string.IsNullOrEmpty(error.Try), $"{error.Code}: {error.Message} says nothing to try");
        // The exported code refuses too: whatever it throws, it gives no solid.
        Assert.ThrowsAny<Exception>(() => ExportTests.Run(CSharpExport.Export(graph)));
        return error;
    }

    private static Node At(Node sketch, double height, string plane = "XY") =>
        Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneOf(plane, height)));

    private static Node Sections(params Node[] items) => Node("value.list").WithBlocks(Block.Of("items", items));

    private static Node Point(double x, double y, double z) => Node("value.vector", ("x", Mm(x)), ("y", Mm(y)), ("z", Mm(z)));

    private static Node Loft(params (string, Argument)[] given) => Node("op.loft", [("sections", Up), .. given]);

    // Every place on the solid's faces beside the section at this height, that aren't the flat face closing it: the
    // surface's own normal there, out of the solid.
    private static List<(Point3D At, Vector3D Normal, Face Face, double U, double V, double Along)> Beside(Part part, double height)
    {
        var found = new List<(Point3D, Vector3D, Face, double, double, double)>();
        foreach (var face in part.Faces())
        {
            foreach (var across in new[] { 0.13, 0.5, 0.81 })
            {
                foreach (var (u, v, along) in new[] { (across, 0.0, 1.0), (across, 1.0, -1.0) })
                {
                    if (Math.Abs(face.PositionAt(u, v).Z - height) < 1e-6 && Math.Abs(face.PositionAt(u, 0.5).Z - height) > 1e-3)
                    {
                        found.Add((face.PositionAt(u, v), face.NormalAt(u, v), face, u, v, along));
                    }
                }
            }
        }

        Assert.NotEmpty(found);
        return found;
    }

    private static double Dot(Vector3D a, Vector3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    [Fact]
    public async Task Dont_bulge_keeps_between_the_sections_where_smooth_bulges_past_them()
    {
        // Two like discs and then a small one, close above: smooth swings past the first two.
        Node[] Nodes(string between)
        {
            var (wide, narrow) = (Disc(10), Disc(3));
            return [wide, narrow, Sections(At(wide, 0), At(wide, 20), At(narrow, 24)), Loft(("between", Choice(between)))];
        }

        var (smooth, warned) = await Made(Nodes("smooth"));
        Assert.True(smooth.Bounds().Value.Maximum.X > 10.5);
        var notice = Assert.Single(warned.Warnings, w => w.Code == "modeling.loft-overshoot");
        Assert.StartsWith("The loft strays past its sections between sections ", notice.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("%", notice.Message, StringComparison.Ordinal);
        Assert.Contains("Don't bulge", notice.Try, StringComparison.Ordinal);

        var (kept, quiet) = await Made(Nodes("no-bulge"));
        Assert.Equal(10, kept.Bounds().Value.Maximum.X, 6);
        Assert.DoesNotContain(quiet.Warnings, w => w.Code == "modeling.loft-overshoot");
        var (straight, _) = await Made(Nodes("straight"));
        Assert.Equal(Math.PI * (100 * 20 + 4.0 / 3 * (100 + 30 + 9)), straight.Volume, 6);
    }

    [Theory]
    [InlineData("start", 0)]
    [InlineData("start", 20)]
    [InlineData("start", -20)]
    [InlineData("end", 0)]
    [InlineData("end", 20)]
    [InlineData("end", -20)]
    public async Task Square_leaves_the_section_square_or_leaning_by_its_taper_the_same_way_at_both_ends(string end, double taper)
    {
        var square = Rect(20, 20);
        var (part, _) = await Made(square, Sections(At(square, 0), At(square, 30)), Loft((end, Choice("square")), ($"{end}-taper", Deg(taper))));
        // Leaning in, a side's outward normal tips away from the loft's middle: up at the bottom, down at the top.
        var away = end == "start" ? 1 : -1;
        foreach (var (_, normal, _, _, _, _) in Beside(part, end == "start" ? 0 : 30))
        {
            Assert.Equal(away * Math.Sin(taper * Math.PI / 180), normal.Z, 7);
        }
    }

    [Fact]
    public async Task A_taper_leans_a_holes_sides_the_other_way()
    {
        var (square, hole) = (Rect(30, 30), Disc(6));
        var holed = Node("op.cut", ("target", Ref(square)), ("tool", Ref(hole)));
        var (part, _) = await Made(square, hole, holed, Sections(At(holed, 0), At(holed, 30)), Loft(("start", Choice("square")), ("start-taper", Deg(10))));
        // The solid narrows: outside in, and the hole wider.
        var beside = Beside(part, 0);
        Assert.Contains(beside, b => Math.Abs(b.At.X) < 7 && Math.Abs(b.At.Y) < 7);
        Assert.All(beside, b => Assert.Equal(Math.Sin(10 * Math.PI / 180), b.Normal.Z, 7));
    }

    [Theory]
    [InlineData("start", 1)]
    [InlineData("start", -1)]
    [InlineData("end", 1)]
    [InlineData("end", -1)]
    public async Task Along_a_direction_runs_that_way_whichever_way_the_line_points(string end, int way)
    {
        var disc = Disc(5);
        var axis = Node("axis.along", ("point", Vector(0, 0, 0)), ("direction", Vector(way * 1, 0, way * 2)));
        var (graph, results) = await Run(disc, axis, Sections(At(disc, 0), At(disc, 20)), Node("op.loft", ("sections", Up), (end, Choice("along")), ($"{end}-direction", Ref(axis))));
        var part = PartOf(results[graph.Nodes[^1].Id]);
        Assert.Equal(part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph))).Volume, 9);
        var along = new Vector3D(1 / Math.Sqrt(5), 0, 2 / Math.Sqrt(5));
        // The surface holds the direction everywhere on the section, and goes the loft's way: to +X leaving, from -X arriving.
        Assert.All(Beside(part, end == "start" ? 0 : 20), b => Assert.Equal(0, Dot(b.Normal, along), 7));
        var box = part.Bounds().Value;
        Assert.True(end == "start" ? box.Maximum.X > 5.5 && box.Minimum.X > -5.001 : box.Minimum.X < -5.5 && box.Maximum.X < 5.001);
    }

    [Fact]
    public async Task A_direction_in_the_sections_plane_is_refused()
    {
        var disc = Disc(5);
        var error = await Refused(disc, Sections(At(disc, 0), At(disc, 20)), Loft(("start", Choice("along")), ("start-direction", AxisOf("X"))));
        Assert.Equal("modeling.loft-direction-not-along", error.Code);
        Assert.Contains("at the first section runs along the section, not out of it", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("smooth")]
    [InlineData("no-bulge")]
    public async Task Carrying_on_a_boxs_sides_leaves_no_crease_and_joins_to_the_box(string between)
    {
        var (box, square, disc) = (Box(20, 20, 10), Rect(20, 20), Disc(5));
        Node[] Nodes(string result) => [box, square, disc, Sections(At(square, 5), At(disc, 25)),
            Loft(("between", Choice(between)), ("start", Choice("tangent")), ("start-faces", Select("faces", Ref(box), ".GroupBy(Axis.Z)[1]")),
                 ("result", Choice(result)), ("target", Ref(box)))];
        var (part, _) = await Made(Nodes("new"));
        Assert.All(Beside(part, 5), b => Assert.Equal(0, b.Normal.Z, 7));
        var (joined, _) = await Made(Nodes("join"));
        Assert.Equal(part.Volume + 4000, joined.Volume, 5);
        Assert.Single(joined.Solids());
    }

    [Fact]
    public async Task Carrying_on_works_where_the_solid_is_turned_and_moved_and_at_the_last_section()
    {
        var (box, square, disc) = (Box(20, 20, 10), Rect(20, 20), Disc(5));
        var turned = Node("op.rotate", ("shape", Ref(box)), ("axis", AxisOf("Z")), ("angle", Deg(30)));
        var moved = Node("op.move", ("shape", Ref(turned)), ("by", Vector(7, 3, 40)));
        var place = Node("sketch.place", ("sketch", Up), ("plane", PlaneOf("XY", 35)));
        var turnedSquare = Node("op.rotate", ("shape", Ref(square)), ("axis", AxisOf("Z")), ("angle", Deg(30)));
        var movedSquare = Node("op.move", ("shape", Ref(turnedSquare)), ("by", Vector(7, 3, 35)));
        // From a disc up to the box's bottom: the last section on the box, carried on down.
        var (part, _) = await Made(box, turned, moved, square, turnedSquare, movedSquare, disc,
            Sections(At(disc, 0), Node("op.move", ("shape", Ref(movedSquare)), ("by", Vector(0, 0, 0)))),
            Loft(("end", Choice("tangent")), ("end-faces", Select("faces", Ref(moved), ".GroupBy(Axis.Z)[1]"))));
        Assert.All(Beside(part, 35), b => Assert.Equal(0, b.Normal.Z, 7));
        Assert.Equal("sketch.place", place.Operation);
    }

    // A ball of radius 10 and the circle of radius 8 it has at z = 6.
    private static Node[] FromABall(string start, params (string, Argument)[] more)
    {
        var (ball, ring, disc) = (Node("part.sphere", ("diameter", Mm(20)), ("align", Choice("centre"))), Disc(8), Disc(5));
        return [ball, ring, disc, Sections(At(ring, 6), At(disc, 20)), Loft([("start", Choice(start)), ("start-faces", Select("faces", Ref(ball))), .. more])];
    }

    // How sharply the loft bends as it leaves the section, measured from its own normals a little way up: the angle the normal
    // turns over the way gone, taken to nothing by halving.
    private static double Bending((Point3D At, Vector3D Normal, Face Face, double U, double V, double Along) b)
    {
        double Over(double h)
        {
            var (p, n) = (b.Face.PositionAt(b.U, b.V + b.Along * h), b.Face.NormalAt(b.U, b.V + b.Along * h));
            var way = new Vector3D(p.X - b.At.X, p.Y - b.At.Y, p.Z - b.At.Z);
            var turned = new Vector3D(n.X - b.Normal.X, n.Y - b.Normal.Y, n.Z - b.Normal.Z);
            return Dot(turned, way) / Dot(way, way);
        }

        var (one, two, four) = (Over(4e-3), Over(2e-3), Over(1e-3));
        var (a, c) = (2 * two - one, 2 * four - two);
        return (4 * c - a) / 3;
    }

    [Theory]
    [InlineData("smooth")]
    [InlineData("no-bulge")]
    public async Task Carrying_on_a_balls_curvature_bends_as_the_ball_does_and_by_direction_alone_doesnt(string between)
    {
        var (part, _) = await Made(FromABall("curvature", ("between", Choice(between))));
        foreach (var b in Beside(part, 6))
        {
            // The ball's own normal is its radius, and it bends by 1/10 in every direction.
            Assert.Equal(1, Dot(b.Normal, new Vector3D(b.At.X / 10, b.At.Y / 10, b.At.Z / 10)), 10);
            Assert.Equal(0.1, Bending(b), 4);
        }

        var (tangent, _) = await Made(FromABall("tangent", ("between", Choice(between))));
        foreach (var b in Beside(tangent, 6))
        {
            Assert.Equal(1, Dot(b.Normal, new Vector3D(b.At.X / 10, b.At.Y / 10, b.At.Z / 10)), 10);
            Assert.True(Math.Abs(Bending(b) - 0.1) > 1e-3, $"bends by {Bending(b)}");
        }
    }

    [Fact]
    public async Task A_weight_carries_it_further_and_too_much_is_refused_with_the_most_that_builds()
    {
        var square = Rect(20, 20);
        Node[] Nodes(double weight) => [square, Sections(At(square, 0), At(square, 20)),
            Loft(("start", Choice("square")), ("start-taper", Deg(60)), ("start-weight", Plain(weight)))];
        var error = await Refused(Nodes(10));
        var most = double.Parse(System.Text.RegularExpressions.Regex.Match(error.Try!, @"^Make the Start weight ([\d.]+) or less\.$").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var (heavy, _) = await Made(Nodes(most));
        var (light, _) = await Made(Nodes(0.5));
        Assert.True(heavy.Volume < light.Volume);
    }

    [Fact]
    public async Task A_section_off_the_faces_or_partly_on_them_or_on_the_face_it_is_drawn_on_is_refused()
    {
        async Task<ErrorValue> With(double width, double depth, string steps)
        {
            var (box, square, disc) = (Box(20, 20, 10), Rect(width, depth), Disc(5));
            return await Refused(box, square, disc, Sections(At(square, 5), At(disc, 25)), Loft(("start", Choice("tangent")), ("start-faces", Select("faces", Ref(box), steps))));
        }

        var off = await With(20, 24, ".GroupBy(Axis.Z)[1]");
        Assert.Equal("modeling.loft-face-off-section", off.Code);
        Assert.Contains("at the first section", off.Message, StringComparison.Ordinal);
        // One side chosen of the four the section lies along.
        Assert.Equal("modeling.loft-face-off-section", (await With(20, 20, ".GroupBy(Axis.X).Last()")).Code);
        Assert.Equal("modeling.loft-face-in-section", (await With(20, 20, ".GroupBy(Axis.Z).Last()")).Code);
        Assert.Equal("modeling.loft-face-in-section", (await With(18, 18, "")).Code);
    }

    [Fact]
    public async Task Faces_not_chosen_yet_or_none_found_are_an_error_never_a_free_end()
    {
        var (box, square, disc) = (Box(20, 20, 10), Rect(20, 20), Disc(5));
        foreach (var faces in new[] { Select("faces", Ref(box), null), Select("faces", Ref(box), ".Where(GeomType.Sphere)") })
        {
            var (graph, results) = await Run(box, square, disc, Sections(At(square, 5), At(disc, 25)), Loft(("start", Choice("curvature")), ("start-faces", faces)));
            Assert.IsType<ErrorValue>(results[graph.Nodes[^1].Id]);
        }

        var (missing, given) = await Run(square, disc, Sections(At(square, 5), At(disc, 25)), Loft(("start", Choice("tangent"))));
        Assert.Contains("Loft needs Start faces", Assert.IsType<ErrorValue>(given[missing.Nodes[^1].Id]).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_selection_that_changed_since_it_was_made_is_said_on_the_loft()
    {
        // The sides remembered of a box alone; a hole then cut down through it adds a fifth, and the loft says so.
        var (box, square, disc) = (Box(20, 20, 10), Rect(20, 20), Disc(5));
        var before = PartOf((await Run(box)).Results[box.Id]);
        var remembered = Expected(before, "faces", ".GroupBy(Axis.Z)[1]");
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(20)), ("align", Choice("centre")));
        var bored = Node("op.cut", ("target", Ref(box)), ("tool", Ref(pin)));
        var (_, value) = await Made(box, pin, bored, square, disc, Sections(At(square, 5), At(disc, 25)),
            Loft(("start", Choice("tangent")), ("start-faces", Select("faces", Ref(bored), ".GroupBy(Axis.Z)[1]", remembered))));
        Assert.Contains(value.Warnings, w => w.Code == BuiltIn.SelectionChanged);
    }

    [Fact]
    public async Task Running_back_over_the_faces_is_warned_of_once()
    {
        var (box, square, disc) = (Box(20, 20, 10), Rect(20, 20), Disc(5));
        var (_, value) = await Made(box, square, disc, Sections(At(square, -5), At(disc, 25)),
            Loft(("start", Choice("tangent")), ("start-faces", Select("faces", Ref(box), ".GroupBy(Axis.Z)[1]"))));
        var notice = Assert.Single(value.Warnings, w => w.Code == "modeling.loft-face-under-loft");
        Assert.Contains("runs back over the faces", notice.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("smooth", true)]
    [InlineData("no-bulge", true)]
    [InlineData("straight", true)]
    [InlineData("smooth", false)]
    public async Task A_point_first_or_last_closes_the_loft_to_a_tip(string between, bool last)
    {
        var disc = Disc(10);
        Node[] items = last ? [At(disc, 0), Point(0, 0, 20)] : [Point(0, 0, -20), At(disc, 0)];
        var (cone, _) = await Made(disc, Sections(items), Loft(("between", Choice(between))));
        Assert.Equal(Math.PI * 100 * 20 / 3, cone.Volume, 6);
    }

    [Fact]
    public async Task A_sketch_of_one_point_is_a_point_and_so_is_a_vector_from_another_node()
    {
        var (disc, dot, tip) = (Disc(10), Sketch("point p (0, 0)"), Point(0, 0, 20));
        var (drawn, _) = await Made(disc, dot, Sections(At(disc, 0), At(dot, 20)), Loft());
        Assert.Equal(Math.PI * 2000 / 3, drawn.Volume, 6);
        var (both, _) = await Made(disc, Sections(Point(0, 0, -20), At(disc, 0), Point(0, 0, 20)), Loft(("between", Choice("straight"))));
        Assert.Equal(2 * Math.PI * 2000 / 3, both.Volume, 6);
        Assert.Equal("value.vector", tip.Operation);
    }

    [Fact]
    public async Task Square_or_along_a_direction_rounds_the_nose()
    {
        var disc = Disc(10);
        var (round, _) = await Made(disc, Sections(At(disc, 0), Point(0, 0, 20)), Loft(("end", Choice("square"))));
        Assert.Equal(Math.PI * 1000, round.Volume, 5); // a paraboloid: half its cylinder
        var (along, _) = await Made(disc, Sections(At(disc, 0), Point(0, 0, 20)), Loft(("end", Choice("along"))));
        Assert.Equal(round.Volume, along.Volume, 6);
        var off = await Refused(disc, Sections(At(disc, 0), Point(30, 0, 20)), Loft(("end", Choice("along"))));
        Assert.Equal("modeling.loft-nose-off-axis", off.Code);
    }

    [Fact]
    public async Task What_a_point_cant_do_is_refused_in_words_about_the_point()
    {
        var (disc, box) = (Disc(10), Box(20, 20, 10));
        var faces = Select("faces", Ref(box));
        async Task<ErrorValue> With(Node[] items, params (string, Argument)[] given) => await Refused([box, disc, Sections(items), Loft(given)]);
        foreach (var end in new[] { "tangent", "curvature" })
        {
            var error = await With([At(disc, 0), Point(0, 0, 20)], ("end", Choice(end)), ("end-faces", faces));
            Assert.Equal(Lofts.PointEnd, error.Code);
            Assert.Contains("last section is a point, so there are no faces", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(Lofts.PointEnd, (await With([Point(0, 0, -20), At(disc, 0)], ("start", Choice("square")), ("start-taper", Deg(5)))).Code);
        Assert.Contains("Section 2 is a point", (await With([At(disc, 0), Point(0, 0, 10), At(disc, 20)])).Message, StringComparison.Ordinal);
        Assert.Contains("Both sections are points", (await With([Point(0, 0, 0), Point(0, 0, 10)])).Message, StringComparison.Ordinal);
        Assert.Equal("modeling.loft-section-edge-on", (await With([At(disc, 0), Point(0, 0, 0)])).Code);
    }

    [Fact]
    public async Task A_holed_section_cant_close_to_a_point()
    {
        var (square, hole) = (Rect(20, 20), Disc(3));
        var holed = Node("op.cut", ("target", Ref(square)), ("tool", Ref(hole)));
        var error = await Refused(square, hole, holed, Sections(At(holed, 0), Point(0, 0, 20)), Loft());
        Assert.Contains("different numbers of holes (a point has none)", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Straight_hides_both_ends_and_all_they_need_and_curvature_alone_shows_the_time()
    {
        var op = Registry.Default["op.loft"];
        bool Uses(string name, params (string, Argument)[] given) => op.Uses(op.Parameter(name)!, Graphs.Node.Args(given));
        foreach (var name in new[] { "start", "start-taper", "start-direction", "start-faces", "start-weight", "end", "end-faces", "end-weight", "try-for" })
        {
            Assert.False(Uses(name, ("between", Choice("straight")), ("start", Choice("curvature")), ("end", Choice("curvature"))), name);
        }

        Assert.True(Uses("start", ("between", Choice("no-bulge"))));
        Assert.False(Uses("start-weight"));
        Assert.True(Uses("start-weight", ("start", Choice("square"))));
        Assert.False(Uses("try-for", ("start", Choice("tangent"))));
        Assert.True(Uses("try-for", ("start", Choice("curvature"))));
        Assert.True(Uses("try-for", ("end", Choice("curvature"))));
        Assert.Equal("Start is Carry on faces, curvature too, or End is Carry on faces, curvature too", op.Describe(op.Parameter("try-for")!.OnlyWhen!));
    }

    [Fact]
    public async Task Running_out_of_time_is_refused_and_names_trying_for_longer()
    {
        // The clock is the computer's own, so the limit is set here too short for any computer; a maker's least is 20 s.
        var ball = PartOf((await Run(FromABall("curvature"))).Results.Values.OfType<PartValue>().First());
        var sketch = new Circle(8);
        var sections = Lofts.SectionsOf([Placement.Translation(new Vector3D(0, 0, 6)) * (Sketch)sketch, Placement.Translation(new Vector3D(0, 0, 20)) * (Sketch)new Circle(5)]);
        var options = new ModelLoftOptions { Start = new SectionCondition.Curvature(ball.Faces()) };
        var error = ErrorValue.Of(Assert.Throws<Refused>(() => Lofts.InTime(options, 1e-6, o => Lofts.Lofted(sections, o))));
        Assert.Equal(Lofts.OutOfTime, error.Code);
        Assert.StartsWith("The time ran out", error.Message, StringComparison.Ordinal);
        Assert.Contains("Choose a longer Try for", error.Try, StringComparison.Ordinal);
        Assert.DoesNotContain("inspector", error.Try, StringComparison.Ordinal); // read by assistants and the command line too, which have none
        Assert.True(error.RanOutOfTime); // so it is never remembered as the loft's result (RanOutOfTimeTests)
        Assert.True(Lofts.InTime(options, 20, o => Lofts.Lofted(sections, o)).IsSuccess);
        // Stopped by whoever asked for it, it is stopped, not out of time; and a loft with nothing to prove is given no limit.
        using (Kerf.Cancellation.Use(new CancellationToken(true)))
        {
            Assert.ThrowsAny<OperationCanceledException>(() => Lofts.InTime(options, 20, o => Lofts.Lofted(sections, o)));
        }

        Assert.True(Lofts.InTime(new ModelLoftOptions(), 1e-6, o => Lofts.Lofted(sections, o)).IsSuccess);
        var (longer, _) = await Made(FromABall("curvature", ("try-for", Choice("10-minutes"))));
        var (usual, _) = await Made(FromABall("curvature"));
        Assert.Equal(usual.Volume, longer.Volume, 9);
    }

    [Fact]
    public async Task What_Kerf_says_of_an_end_it_shortened_or_couldnt_prove_is_said_in_a_makers_words()
    {
        // No loft of a maker's shapes was found that Kerf shortens rather than refuses, so its words are asked of its warning.
        var said = Explain.Value("op.loft", null, null, new NumberValue(0, Dimension.None)
        {
            Warnings = Notice.Of([Diagnostic.Warning(new DiagnosticCode("modeling.loft-end-shortened"), "Kerf's words.").WithValue("section", 1).WithValue("weight", 0.257)]),
        });
        Assert.Contains("at the last section, so it turns sooner there, with a weight of 0.25", Assert.Single(said.Warnings).Message, StringComparison.Ordinal);

        // An ellipse's side extruded: Kerf measures the curvature it carries on and can't prove it everywhere.
        var (oval, disc) = (Sketch("ellipse e (0, 0) (10, 0) 6"), Disc(5));
        var prism = Node("op.extrude", ("profile", Ref(oval)), ("distance", Mm(5)));
        var (_, value) = await Made(oval, prism, disc, Sections(At(oval, 5), At(disc, 20)),
            Loft(("start", Choice("curvature")), ("start-faces", Select("faces", Ref(prism)))));
        Assert.Contains("can't prove it everywhere", Assert.Single(value.Warnings, w => w.Code == Lofts.EndUnproved).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_section_of_two_separate_faces_or_of_none_is_refused()
    {
        var (two, disc, line) = (Sketch("circle a (0, 0) 3\ncircle b (20, 0) 3"), Disc(5), Sketch("line a (0, 0) (10, 0)"));
        Assert.Contains("Section 2 has 2 separate faces", (await Refused(two, disc, Sections(At(disc, 0), At(two, 10)), Loft())).Message, StringComparison.Ordinal);
        var (graph, results) = await Run(line, disc, Sections(At(disc, 0), At(line, 10)), Loft());
        Assert.Contains("loft through (section 2)", Assert.IsType<ErrorValue>(results[graph.Nodes[^1].Id]).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("join")]
    [InlineData("cut")]
    [InlineData("intersect")]
    public async Task Ends_work_with_each_result_and_off_parallel_and_through_three_sections(string result)
    {
        var (block, square, disc) = (Box(60, 60, 60), Rect(20, 20), Disc(6));
        var leaning = Node("op.rotate", ("shape", Ref(disc)), ("axis", AxisOf("Y")), ("angle", Deg(25)));
        var (part, _) = await Made(block, square, disc, leaning,
            Sections(At(square, -10), At(disc, 10), Node("op.move", ("shape", Ref(leaning)), ("by", Vector(6, 0, 45)))),
            Loft(("start", Choice("square")), ("end", Choice("square")), ("between", Choice("no-bulge")), ("result", Choice(result)), ("target", Ref(block))));
        Assert.InRange(part.Volume, result == "join" ? 216000 : result == "cut" ? 200000 : 1000, result == "join" ? 225000 : result == "cut" ? 216000 : 20000);
    }

    [Fact]
    public async Task A_driven_choice_and_a_loops_height_reach_the_ends()
    {
        var disc = Disc(5);
        var how = Node(BuiltIn.ChoiceNode, ("value", new Literal(new ChoiceValue("square") { Of = ["free", "square"] }))).Named("how");
        var (driven, _) = await Made(disc, how, Sections(At(disc, 0), Point(0, 0, 20)), Loft(("end", Ref(how))));
        Assert.Equal(Math.PI * 250, driven.Volume, 5);
    }

    [Theory]
    [InlineData(0.02)]
    [InlineData(2)]
    [InlineData(2000)]
    public async Task Carrying_on_works_tiny_and_huge(double size)
    {
        var (box, square, disc) = (Box(size, size, size), Rect(size, size), Disc(size / 4));
        var (part, _) = await Made(box, square, disc, Sections(At(square, size / 2), At(disc, 1.5 * size)),
            Loft(("start", Choice("tangent")), ("start-faces", Select("faces", Ref(box), ".GroupBy(Axis.Z)[1]")), ("result", Choice("join")), ("target", Ref(box))));
        Assert.Single(part.Solids());
        Assert.InRange(part.Volume / (size * size * size), 1.2, 2);
    }

    [Fact]
    public async Task Carrying_on_one_of_two_separate_bodies_passes_over_the_others_faces()
    {
        var (near, far, square, disc) = (Box(20, 20, 10), Box(5, 5, 10), Rect(20, 20), Disc(5));
        var moved = Node("op.move", ("shape", Ref(far)), ("by", Vector(40, 0, 0)));
        var both = Node("op.join", ("target", Ref(near)), ("tool", Ref(moved)));
        Assert.Equal(2, PartOf((await Run(near, far, moved, both)).Results[both.Id]).Solids().Count);
        var (part, value) = await Made(near, far, moved, both, square, disc, Sections(At(square, 5), At(disc, 25)),
            Loft(("start", Choice("tangent")), ("start-faces", Select("faces", Ref(both), ".GroupBy(Axis.Z)[1]"))));
        Assert.All(Beside(part, 5), b => Assert.Equal(0, b.Normal.Z, 7));
        Assert.All(value.Warnings, w => Assert.Equal(BuiltIn.NotRemembered, w.Code)); // a test's selector records nothing
    }

    [Fact]
    public async Task An_empty_list_is_refused_and_a_suppressed_point_is_left_out()
    {
        Assert.Contains("at least two sections", (await Refused(Sections(), Loft())).Message, StringComparison.Ordinal);
        var disc = Disc(5);
        var tip = Point(0, 0, 40) with { Suppressed = true };
        var (part, _) = await Made(disc, Sections(At(disc, 0), At(disc, 20), tip), Loft());
        Assert.Equal(Math.PI * 25 * 20, part.Volume, 6);
    }

    [Fact]
    public async Task Ends_work_inside_a_group_and_a_loop_and_are_the_same_saved_and_reopened()
    {
        // A spire on a box, its weight from the loop's pass, in a loop in a group.
        var (box, square) = (Box(20, 20, 10), Rect(20, 20));
        var loop = Node(Flow.Repeat, ("count", Plain(3))).Named("spikes");
        var sections = Sections(At(square, 5), Point(0, 0, 25)).Named("through");
        var loft = Node("op.loft", ("sections", Ref(sections)), ("start", Choice("tangent")), ("start-faces", Select("faces", Ref(box), ".GroupBy(Axis.Z)[1]")),
            ("start-weight", Expression(new LoopVariable(loop.Id), "+", Plain(0.5))), ("result", Choice("new")));
        var group = Node(Flow.Group).WithBlocks(Block.Of("nodes", box, square, loop.WithBlocks(Block.Of("body", sections, loft))));
        var graph = Graph.Of(group);
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.False(results[group.Id] is ErrorValue, (results[group.Id] as ErrorValue)?.Message);

        var read = Files.GraphFile.Read(Files.GraphFile.Write(graph));
        Assert.Equal(Files.GraphFile.Write(graph), Files.GraphFile.Write(read));
        var again = await new Evaluator().Evaluate(read, TestContext.Current.CancellationToken);
        var (one, two) = (((GroupValue)results[group.Id]).Shape, ((GroupValue)again[group.Id]).Shape);
        Assert.Equal(PartOf(one!).Volume, PartOf(two!).Volume, 12);

        // The group hands on its loop's last pass, whose weight was 2.5: the same loft with that written in.
        var (last, _) = await Made(box, square, Sections(At(square, 5), Point(0, 0, 25)),
            Loft(("start", Choice("tangent")), ("start-faces", Select("faces", Ref(box), ".GroupBy(Axis.Z)[1]")), ("start-weight", Plain(2.5))));
        Assert.Equal(last.Volume, PartOf(one!).Volume, 9);
    }

    [Theory]
    [InlineData("start", 15)]
    [InlineData("end", 15)]
    [InlineData("start", -15)]
    [InlineData("end", -15)]
    public async Task The_tapers_handle_points_the_way_the_sides_lean(string end, double taper)
    {
        var square = Rect(20, 20);
        var (graph, results) = await Run(square, Sections(At(square, 0), At(square, 30)), Loft((end, Choice("square")), ($"{end}-taper", Deg(taper))));
        var sections = results[graph.Nodes[1].Id];
        var grip = Assert.Single(Registry.Default["op.loft"].Parameter($"{end}-taper")!.Grips!(new GripInputs(name => name == "sections" ? sections : null)));
        Assert.Equal(end == "start" ? 0 : 30, grip.From.Z, 6);
        // Nought stands straight into the loft; the knob leans the way the side does: in for a positive angle.
        Assert.Equal(end == "start" ? 1 : -1, grip.Zero.Z, 6);
        var knob = grip.At(taper);
        double Out(Point3D p) => Math.Max(Math.Abs(p.X), Math.Abs(p.Y));
        Assert.Equal(10 - grip.Radius * Math.Sin(taper * Math.PI / 180), Out(knob), 6);
    }

    // How far a loft's side leans off square a hundredth of the way up it, over how far it leans half way up: near 1, all of
    // the turn is made at once, which looks like a crease.
    private static double TurnedAtOnce(Part part, double from, double height)
    {
        double Lean(double z)
        {
            var face = part.Faces().First(f => Math.Abs(f.NormalAt(0.4, 0.5).Z) < 0.99);
            var up = face.PositionAt(0.4, 1).Z > face.PositionAt(0.4, 0).Z;
            var (low, high) = (0.0, 1.0);
            for (var n = 0; n < 60; n++)
            {
                var middle = (low + high) / 2;
                (low, high) = face.PositionAt(0.4, up ? middle : 1 - middle).Z < z ? (middle, high) : (low, middle);
            }

            return Math.Asin(Math.Abs(face.NormalAt(0.4, up ? low : 1 - low).Z));
        }

        return Lean(from + height / 100) / Lean(from + height / 2);
    }

    [Theory]
    [InlineData("square", "smooth")]
    [InlineData("square", "no-bulge")]
    [InlineData("tangent", "smooth")]
    public async Task A_weight_too_small_to_see_is_said_to_look_like_a_crease(string kind, string between)
    {
        var (box, square, disc) = (Box(20, 20, 10), Rect(20, 20), Disc(6));
        Node[] Nodes(double weight) => [box, square, disc, Sections(At(square, 5), At(disc, 30)), Loft([("between", Choice(between)), ("start", Choice(kind)), ("start-weight", Plain(weight)),
            .. kind == "tangent" ? new (string, Argument)[] { ("start-faces", Select("faces", Ref(box), ".GroupBy(Axis.Z)[1]")) } : []])];
        foreach (var weight in new[] { 1e-6, 0.001, 0.01 })
        {
            var (part, value) = await Made(Nodes(weight));
            Assert.True(TurnedAtOnce(part, 5, 25) > 0.9);
            var said = Assert.Single(value.Warnings, w => w.Code == Lofts.EndAbrupt);
            Assert.False(said.Unexplained);
            Assert.StartsWith($"With a weight of {NumberFormat(weight)}, the loft runs as asked at the first section for so short a way that any turn", said.Message, StringComparison.Ordinal);
        }

        foreach (var weight in new[] { 0.1, 0.5, 1 })
        {
            var (part, value) = await Made(Nodes(weight));
            Assert.True(TurnedAtOnce(part, 5, 25) < 0.8);
            Assert.DoesNotContain(value.Warnings, w => w.Code == Lofts.EndAbrupt);
        }
    }

    private static string NumberFormat(double x) => x.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task A_nose_of_too_small_a_weight_is_said_to_be_as_good_as_sharp()
    {
        var disc = Disc(10);
        var (_, value) = await Made(disc, Sections(At(disc, 0), Point(0, 0, 20)), Loft(("end", Choice("square")), ("end-weight", Plain(0.01))));
        var said = Assert.Single(value.Warnings, w => w.Code == Lofts.EndAbrupt);
        Assert.Contains("at the last section for so short a way that its nose is as good as sharp", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_weight_too_small_to_see_is_never_told_a_figure_Kerf_would_refuse()
    {
        // So far apart and leaning so hard that the most that builds is itself too small to see.
        var square = Rect(20, 20);
        Node[] Nodes(double weight, double taper) => [square, Sections(At(square, 0), At(square, 500)),
            Loft(("start", Choice("square")), ("start-taper", Deg(taper)), ("start-weight", Plain(weight)))];
        var said = Assert.Single((await Made(Nodes(0.05, 60))).Value.Warnings, w => w.Code == Lofts.EndAbrupt);
        await Refused(Nodes(0.1, 60));
        Assert.DoesNotMatch(@"\d", said.Try!);
        Assert.Contains("a larger weight, if it builds", said.Try, StringComparison.Ordinal);

        // What it says to do then does it.
        Assert.Contains("lean that end less", said.Try, StringComparison.Ordinal);
        Assert.DoesNotContain((await Made(Nodes(0.1, 15))).Value.Warnings, w => w.Code == Lofts.EndAbrupt);
    }

    private static Notice Bulging(Value value) => Assert.Single(value.Warnings, w => w.Code == "modeling.loft-overshoot");

    [Fact]
    public async Task A_loft_that_doesnt_bulge_and_strays_all_the_same_isnt_told_to_choose_that()
    {
        // The last two discs moved aside while the loft grows: Don't bulge strays, by Kerf's measure 26%.
        var (small, wide) = (Disc(3), Disc(10));
        var (up, top) = (At(wide, 10), At(wide, 30));
        Node Aside(Node sketch) => Node("op.move", ("shape", Ref(sketch)), ("by", Vector(15, 0, 0)));
        var (_, shifted) = await Made(small, wide, up, top, Sections(At(small, 0), Aside(up), Aside(top)), Loft(("between", Choice("no-bulge"))));
        var said = Bulging(shifted).Try!;
        Assert.DoesNotContain("choose Don't bulge", said, StringComparison.Ordinal);
        Assert.Contains("Don't bulge can't always hold it", said, StringComparison.Ordinal);
        Assert.DoesNotContain("Start", said, StringComparison.Ordinal); // both ends are Free

        // Leaning out by a negative taper, where the lean is what carries it out.
        var square = Rect(20, 20);
        var (_, leaning) = await Made(square, small, Sections(At(square, 0), At(small, 25)), Loft(("between", Choice("no-bulge")), ("start", Choice("square")), ("start-taper", Deg(-30))));
        said = Bulging(leaning).Try!;
        Assert.DoesNotContain("choose Don't bulge", said, StringComparison.Ordinal);
        Assert.Contains("if Start is what makes it stray", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_smaller_weight_is_advised_only_where_it_is_smaller_and_where_the_loft_strays_beside_that_end()
    {
        // What strays most is between the first two sections, for their shapes: not the nose at the point, whether its weight
        // is under Kerf's figure for it (2.99) or over, nor the start, while its weight is under its own figure (2.88).
        var (big, small) = (Sketch(Sketching.Starters.RoundedRectangle(20, 20, 4)), Sketch(Sketching.Starters.RoundedRectangle(12, 12, 2)));
        async Task<string> Advice(string end, double? weight) => Bulging((await Made(big, small, Sections(At(big, 0), At(small, 15), Point(0, 0, 20)),
            Loft([("between", Choice("no-bulge")), (end, Choice("square")), .. weight is { } w ? new (string, Argument)[] { ($"{end}-weight", Plain(w)) } : []]))).Value).Try!;
        foreach (var (end, weight) in new (string, double?)[] { ("end", null), ("end", 2.99), ("end", 3.6), ("start", null), ("start", 2) })
        {
            Assert.DoesNotContain("a weight of", await Advice(end, weight), StringComparison.Ordinal);
        }

        // Past its figure the start carries it out too, and less would leave the sections' own straying: nothing is promised.
        var past = await Advice("start", 3);
        Assert.StartsWith("Give Start a weight of 2.88 or less: with more, that end alone makes it stray. If it still strays", past, StringComparison.Ordinal);

        // Where the weight is what does it, the figure is given, and it works.
        var (square, disc) = (Rect(20, 20), Disc(6));
        Node[] Nodes(double weight) => [square, disc, Sections(At(square, 0), At(disc, 25)), Loft(("between", Choice("no-bulge")), ("start", Choice("square")), ("start-weight", Plain(weight)))];
        var figure = System.Text.RegularExpressions.Regex.Match(Bulging((await Made(Nodes(5))).Value).Try!, @"^Give Start a weight of ([\d.]+) or less");
        Assert.True(figure.Success);
        var (_, quiet) = await Made(Nodes(double.Parse(figure.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)));
        Assert.DoesNotContain(quiet.Warnings, w => w.Code == "modeling.loft-overshoot");
    }

    [Fact]
    public async Task Square_at_a_point_off_the_middle_leans_and_along_Z_doesnt_as_the_guide_says()
    {
        var disc = Disc(10);
        async Task<Vector3D> Nose(string end)
        {
            var (part, _) = await Made(disc, Sections(At(disc, 0), Point(9, 0, 20)), Loft(("end", Choice(end))));
            foreach (var face in part.Faces())
            {
                foreach (var v in new[] { 0.0, 1 })
                {
                    if (face.PositionAt(0.4, v) is var p && Math.Abs(p.X - 9) + Math.Abs(p.Y) + Math.Abs(p.Z - 20) < 1e-7)
                    {
                        return face.NormalAt(0.4, v == 0 ? 1e-6 : 1 - 1e-6);
                    }
                }
            }

            throw new Xunit.Sdk.XunitException("no nose");
        }

        // Along the line from the disc's middle to the point: (9, 0, 20) made one long.
        var square = await Nose("square");
        Assert.Equal(9 / Math.Sqrt(481), square.X, 3);
        Assert.Equal(1, (await Nose("along")).Z, 5);
        Assert.Contains("Along a direction, such as Z", Registry.Default["op.loft"].Parameter("end")!.Documentation, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_curvature_end_not_proved_for_a_reason_other_than_time_isnt_said_to_fold()
    {
        // A spline with three of its points crowded together, lofted up and then carried on from that very section: Kerf
        // finds nothing wrong at any point it measures, but can't prove the curvature between them, however long it has.
        Node[] Nodes(string spline, string start)
        {
            var (wave, disc) = (Sketch($"spline w {spline}\nline l (-10, 0) (10, 0)"), Disc(4));
            var block = Sections(At(wave, 0), At(wave, 10));
            var below = Node("op.loft", ("sections", Ref(block)), ("between", Choice("straight")));
            return [wave, disc, block, below, Sections(At(wave, 10), Node("op.move", ("shape", Ref(disc)), ("by", Vector(0, 4, 20)))),
                Loft(("start", Choice(start)), ("start-faces", Select("faces", Ref(below))))];
        }

        const string crowded = "(-10, 0) (-9.7, 7) (-9.6, 10) (-9.57, 4) (4, 7) (8, 5) (10, 0)";
        var error = await Refused(Nodes(crowded, "curvature"));
        Assert.Equal("modeling.loft-not-proved", error.Code);
        Assert.DoesNotContain("fold", error.Message, StringComparison.Ordinal);
        Assert.StartsWith("Kerf couldn't prove that the loft bends as the faces do at the first section", error.Message, StringComparison.Ordinal);
        Assert.False(error.RanOutOfTime);

        // And both ways out it names build.
        Assert.StartsWith("Make that end Carry on faces, without their curvature", error.Try, StringComparison.Ordinal);
        await Made(Nodes(crowded, "tangent"));
        Assert.Contains("points crowded together, space them out", error.Try, StringComparison.Ordinal);
        await Made(Nodes("(-10, 0) (-9, 8) (0, 6) (9, 8) (10, 0)", "curvature"));
    }

    [Fact]
    public async Task A_huge_weight_or_a_direction_all_but_in_the_plane_is_blamed_before_the_sections()
    {
        var (square, disc) = (Rect(20, 20), Disc(6));
        var heavy = await Refused(square, disc, Sections(At(square, 0), At(disc, 25)), Loft(("start", Choice("square")), ("start-weight", Plain(1e6))));
        Assert.Matches("^The Start weight of 1,?000,?000 carries the loft a long way before it turns, so it may fold", heavy.Message);
        Assert.Contains("Make the Start weight much less", heavy.Try, StringComparison.Ordinal);

        var angle = 0.08 * Math.PI / 180;
        var flat = await Refused(disc, Sections(At(disc, 0), At(disc, 30)),
            Loft(("end", Choice("along")), ("end-direction", Call("axis.along", ("point", Vector(0, 0, 0)), ("direction", Vector(Math.Cos(angle), 0, Math.Sin(angle))))), ("end-weight", Plain(0.5))));
        Assert.StartsWith("The End direction is only 0.08° off the section's own plane", flat.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_outline_partly_off_the_sides_is_told_to_check_the_outline()
    {
        // Flush with the box on three sides, the fourth across its top.
        var (box, half, disc) = (Box(20, 20, 10), Rect(10, 20), Disc(4));
        var up = At(half, 5);
        var error = await Refused(box, half, disc, up, Sections(Node("op.move", ("shape", Ref(up)), ("by", Vector(5, 0, 0))), At(disc, 25)),
            Loft(("start", Choice("tangent")), ("start-faces", Select("faces", Ref(box)))));
        Assert.Equal("modeling.loft-face-in-section", error.Code);
        Assert.StartsWith("Part of the section's outline at the first section lies on none of the faces chosen but one in the section's own plane", error.Message, StringComparison.Ordinal);
        Assert.Contains("check the whole outline runs along that face's edges", error.Try, StringComparison.Ordinal);
    }
}
