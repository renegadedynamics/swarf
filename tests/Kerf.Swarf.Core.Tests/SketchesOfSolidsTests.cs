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
/// Section and Project (docs/kerf-features.md, step 9): the sketch a plane cuts from a solid, and a solid, its faces or its
/// edges drawn on a plane. Areas and lengths worked by hand; every refusal and warning; the export run and compared.
/// </summary>
public sealed class SketchesOfSolidsTests
{
    private static Node Cylinder(double diameter, double height) => Node("part.cylinder", ("diameter", Mm(diameter)), ("height", Mm(height)), ("align", Choice("centre")));

    private static Node Moved(Node shape, double x, double y, double z) => Node("op.move", ("shape", Ref(shape)), ("by", Vector(x, y, z)));

    private static Node Turned(Node shape, string axis, double angle) => Node("op.rotate", ("shape", Ref(shape)), ("axis", AxisOf(axis)), ("angle", Deg(angle)));

    private static Node Join(Node target, Node tool) => Node("op.join", ("tool", Ref(tool)), ("target", Ref(target)));

    private static Node Cut(Node target, Node tool) => Node("op.cut", ("tool", Ref(tool)), ("target", Ref(target)));

    private static Node Section(Node shape, Argument plane) => Node("sketch.section", ("shape", Ref(shape)), ("plane", plane));

    private static Node Project(Node shape, Argument plane, string gives = "filled") =>
        Node("sketch.project", ("of", Choice("shape")), ("shape", Ref(shape)), ("plane", plane), ("gives", Choice(gives)));

    private static Node ProjectFaces(Node shape, string steps, Argument plane, string gives = "filled") =>
        Node("sketch.project", ("of", Choice("faces")), ("faces", Select("select.faces", Ref(shape), steps)), ("plane", plane), ("gives", Choice(gives)));

    private static Node ProjectEdges(Node shape, string steps, Argument plane, string gives = "filled") =>
        Node("sketch.project", ("of", Choice("edges")), ("edges", Select("select.edges", Ref(shape), steps)), ("plane", plane), ("gives", Choice(gives)));

    private static async Task<Value> Last(params Node[] nodes)
    {
        var graph = Linked(nodes);
        return (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[nodes[^1].Id];
    }

    // The sketch the last node gives: on its frame, its faces facing the frame's way, and the exported program's the same.
    private static async Task<SketchValue> Made(params Node[] nodes)
    {
        var made = await Last(nodes) as SketchValue ?? throw new Xunit.Sdk.XunitException($"Not a sketch: {await Last(nodes)}");
        var plane = Assert.NotNull(made.Frame);
        foreach (var v in made.Sketch.Vertices().Select(v => v.Point))
        {
            Assert.Equal(0, Above(plane, v), 6);
        }

        Assert.All(made.Sketch.Faces(), f =>
        {
            var (n, z) = (f.NormalAt(), plane.ZDirection);
            Assert.Equal(1, (n.X * z.X) + (n.Y * z.Y) + (n.Z * z.Z), 9);
        });

        var exported = Assert.IsAssignableFrom<Sketch>(ExportTests.Run(CSharpExport.Export(Linked(nodes))));
        Assert.Equal(made.Sketch.Area, exported.Area, 9);
        Assert.Equal(made.Sketch.Faces().Count, exported.Faces().Count);
        Assert.Equal(made.Sketch.Edges().Sum(e => e.Length), exported.Edges().Sum(e => e.Length), 9);
        return made;
    }

    // What the last node refuses, by its code, the exported program throwing the same.
    private static async Task<ErrorValue> Refuses(string code, params Node[] nodes)
    {
        var error = Assert.IsType<ErrorValue>(await Last(nodes));
        Assert.Equal(code, error.Code);
        Assert.False(string.IsNullOrEmpty(error.Try));
        var thrown = Assert.ThrowsAny<Exception>(() => ExportTests.Run(CSharpExport.Export(Linked(nodes))));
        Assert.Contains(code, thrown.ToString(), StringComparison.Ordinal);
        return error;
    }

    private static double Above(Frame3D plane, Point3D p) =>
        ((p.X - plane.Origin.X) * plane.ZDirection.X) + ((p.Y - plane.Origin.Y) * plane.ZDirection.Y) + ((p.Z - plane.Origin.Z) * plane.ZDirection.Z);

    private static double Volume(Value v) => v is PartValue p ? p.Part.Volume : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    // ----- Section

    [Theory]
    [InlineData("XY", 0, (30.0 * 20) - (Math.PI * 9))]
    [InlineData("XY", 4.999, (30.0 * 20) - (Math.PI * 9))]
    [InlineData("XZ", 0, (30.0 * 10) - (6 * 10))] // through the hole: two pieces
    [InlineData("XZ", 5, 30.0 * 10)]
    [InlineData("YZ", 14, 20.0 * 10)]
    public async Task A_section_is_what_the_plane_cuts_a_hole_left_out(string plane, double offset, double area)
    {
        var (box, hole) = (Box(30, 20, 10), Cylinder(6, 30));
        var cut = Cut(box, hole);
        var made = await Made(box, hole, cut, Section(cut, PlaneOf(plane, offset)));
        Assert.Equal(area, made.Sketch.Area, 6);
        Assert.Empty(made.Warnings);
    }

    [Fact]
    public async Task A_section_extrudes_its_planes_way_and_is_drawn_on()
    {
        var box = Box(30, 20, 10);
        var section = Section(box, PlaneOf("XZ", 5)); // at y = -5, facing -Y
        var raised = Node("op.extrude", ("profile", Ref(section)), ("distance", Mm(20)), ("result", Choice("new")));
        var part = Assert.IsType<PartValue>(await Last(box, section, raised));
        Assert.Equal(6000, part.Part.Volume, 6);
        var bounds = part.Part.Shape.Bounds().Value;
        Assert.Equal(-25, bounds.Minimum.Y, 6);
        Assert.Equal(-5, bounds.Maximum.Y, 6);
    }

    [Fact]
    public async Task A_tilted_plane_cuts_a_cylinder_in_an_ellipse()
    {
        // At 45° across a cylinder of radius 5: half-axes 5 and 5√2.
        var rod = Cylinder(10, 60);
        var turned = Turned(rod, "X", 45);
        var made = await Made(rod, turned, Section(turned, PlaneOf("XY")));
        Assert.Equal(Math.PI * 25 * Math.Sqrt(2), made.Sketch.Area, 6);
    }

    [Fact]
    public async Task A_plane_that_misses_or_only_touches_is_refused_saying_which()
    {
        var box = Box(20, 20, 10);
        var above = await Refuses(Sections.Misses, box, Section(box, PlaneOf("XY", 8)));
        Assert.Contains("3 mm behind", above.Message, StringComparison.Ordinal);
        Assert.Equal("plane", above.Input);
        Assert.Contains("2.5 mm in front of", (await Refuses(Sections.Misses, box, Section(box, PlaneOf("XY", -7.5)))).Message, StringComparison.Ordinal);

        var rod = Cylinder(10, 20);
        await Refuses(Sections.OnlyTouches, rod, Section(rod, PlaneOf("YZ", 5)));
        var ball = Node("part.sphere", ("diameter", Mm(10)), ("align", Choice("centre")));
        await Refuses(Sections.OnlyTouches, ball, Section(ball, PlaneOf("YZ", 5)));

        // Between two bodies of one part.
        var far = Moved(box, 0, 0, 40);
        var both = Join(box, far);
        Assert.Contains("between", (await Refuses(Sections.Misses, box, far, both, Section(both, PlaneOf("XY", 20)))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_plane_along_a_face_gives_the_face_and_at_a_step_warns()
    {
        // The bottom face: nothing on the other side of it, so the face is the only answer there is.
        var box = Box(20, 20, 10);
        var bottom = await Made(box, Section(box, PlaneOf("XY", -5)));
        Assert.Equal(400, bottom.Sketch.Area, 6);
        Assert.Empty(bottom.Warnings);

        // At a step the section changes: the wider side is given, and said.
        var boss = Cylinder(6, 20);
        var raised = Moved(boss, 0, 0, 5);
        var joined = Join(box, raised);
        var step = await Made(box, boss, raised, joined, Section(joined, PlaneOf("XY", 5)));
        Assert.Equal(400, step.Sketch.Area, 6);
        Assert.Equal(Sections.AlongAFace, Assert.Single(step.Warnings).Code);
    }

    [Fact]
    public async Task Several_bodies_are_a_face_each_and_a_turned_body_is_cut_where_it_is()
    {
        var box = Box(20, 20, 10);
        var beside = Moved(box, 30, 0, 0);
        var both = Join(box, beside);
        var made = await Made(box, beside, both, Section(both, PlaneOf("XY")));
        Assert.Equal(2, made.Sketch.Faces().Count);
        Assert.Equal(800, made.Sketch.Area, 6);
    }

    // The rules' own section, from an origin moved about in the plane.
    private static double AreaFrom(Part part, Frame3D plane, double along, double up)
    {
        var at = plane.Origin + (along * plane.XDirection.ToVector()) + (up * plane.YDirection.ToVector());
        var (sketch, warning) = Sections.Across(part, Frame3D.At(at, plane.XDirection.ToVector(), plane.ZDirection.ToVector()));
        Assert.Null(warning);
        return sketch.Area;
    }

    public static TheoryData<string, double> Cuttable() => new()
    {
        { "rod", 40 }, { "ball", 25 * Math.PI }, { "box", 600 }, { "leaning rod", 4 * Math.PI * Math.Sqrt(2) }, { "tiny rod", 0.001 }, { "huge rod", 6e6 },
    };

    [Theory]
    [MemberData(nameof(Cuttable))]
    public async Task Where_in_its_plane_the_origin_is_makes_no_difference_to_a_section(string of, double area)
    {
        // Kerf's own section stops short, or is empty, from an origin off to one side (Kerf 0.12.1): 5.957 of the rod's 40 from 20 mm.
        var lean = Frame3D.At(new Point3D(0, 0, 0), new Vector3D(1, 0, 0), new Vector3D(0, 1, 1));
        var (node, plane) = of switch
        {
            "rod" => (Cylinder(4, 10), Frame3D.XZ),
            "ball" => (Node("part.sphere", ("diameter", Mm(10)), ("align", Choice("centre"))), Frame3D.YZ),
            "box" => (Box(30, 20, 10), Frame3D.XY),
            "leaning rod" => (Cylinder(4, 60), lean),
            "tiny rod" => (Cylinder(0.02, 0.05), Frame3D.XZ),
            _ => (Cylinder(2000, 3000), Frame3D.XZ),
        };
        var part = Assert.IsType<PartValue>(await Last(node)).Part;
        foreach (var along in new[] { 0, 7, 20, 65, 300, 5000, 10000, -10000 })
        {
            foreach (var up in new[] { 0, 20, -300, 10000 })
            {
                Assert.Equal(1, AreaFrom(part, plane, along, up) / area, 9);
            }
        }
    }

    [Theory]
    [InlineData(20)]
    [InlineData(300)]
    [InlineData(-10000)]
    public async Task Bodies_far_apart_are_each_cut_whole_by_every_kind_of_plane(double apart)
    {
        // A rod of radius 2 at the origin and a 10 × 10 × 10 block far along X, cut across by a plane whose origin is by neither, by the
        // rod or by the block.
        var (rod, block) = (Cylinder(4, 10), Node("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)), ("align", Choice("centre"))));
        var far = Moved(block, apart, 0, 0);
        var both = Join(rod, far);
        var area = 100 + (4 * Math.PI);
        async Task Cut(Argument plane, params Node[] with)
        {
            var made = await Made([rod, block, far, both, .. with, Section(both, plane)]);
            Assert.Equal(area, made.Sketch.Area, 6);
            Assert.Equal(2, made.Sketch.Faces().Count);
        }

        await Cut(PlaneOf("XY"));
        await Cut(PlaneOf("XY", 3));
        // A node's plane: moved, of a face (the block's top, turned down into it), of a sketch moved by the block.
        var offset = Node("plane.offset", ("plane", PlaneOf("XY")), ("distance", Mm(-2)));
        await Cut(Ref(offset), offset);
        var sketch = Disc(1);
        var moved = Moved(sketch, apart, 0, 0);
        var own = Node("plane.of-sketch", ("sketch", Ref(moved)));
        await Cut(Ref(own), sketch, moved, own);

        // And the plane of the block's own top face, moved into it.
        var top = new Call("plane.offset", 1, Graphs.Node.Args(("plane", Select("select.faces", Ref(far), ".GroupBy(Axis.Z).Last()")), ("distance", Mm(-5))));
        await Cut(top);
        var ofFace = Node("plane.of-face", ("face", Select("select.faces", Ref(far), ".GroupBy(Axis.X).Last()")));
        var side = Section(both, Ref(ofFace));
        var end = await Made(rod, block, far, both, ofFace, side);
        Assert.Equal(100, end.Sketch.Area, 6);

        // Half way between the block's two sides.
        var between = Node("plane.between", ("faces", Select("select.faces", Ref(far), ".ParallelTo(Axis.X)")));
        Assert.Equal(100, (await Made(rod, block, far, both, between, Section(both, Ref(between)))).Sketch.Area, 6);
    }

    [Fact]
    public async Task A_body_that_ends_at_the_plane_beside_one_that_goes_through_it_is_a_step()
    {
        // 30 × 20 whose top is on the plane, beside 10 × 10 through it: 700 there, and 100 a hair higher.
        var (plate, block) = (Box(30, 20, 10), Box(10, 10, 10));
        async Task<SketchValue> With(double up)
        {
            var moved = Moved(block, 40, 0, up);
            var both = Join(plate, moved);
            return await Made(plate, block, moved, both, Section(both, PlaneOf("XY", 5)));
        }

        foreach (var up in new[] { 5.0, 10 }) // through the plane; and all of it above
        {
            var step = await With(up);
            Assert.Equal(700, step.Sketch.Area, 6);
            Assert.Equal(Sections.AlongAFace, Assert.Single(step.Warnings).Code);
        }

        // Both ending there, with nothing above: no other answer, and nothing said.
        Assert.Empty((await With(0)).Warnings);
    }

    // ----- Project

    [Fact]
    public async Task A_solids_outline_shows_a_hole_only_where_it_goes_right_through()
    {
        var (box, hole) = (Box(30, 20, 10), Cylinder(6, 30));
        var cut = Cut(box, hole);
        var above = await Made(box, hole, cut, Project(cut, PlaneOf("XY", 50)));
        Assert.Equal(600 - (Math.PI * 9), above.Sketch.Area, 6);
        Assert.Single(above.Sketch.Faces());
        Assert.Equal(300, (await Made(box, hole, cut, Project(cut, PlaneOf("XZ")))).Sketch.Area, 6);

        // A pocket that stops short is filled.
        var pocket = Moved(hole, 0, 0, 15);
        var blind = Cut(box, pocket);
        Assert.Equal(600, (await Made(box, hole, pocket, blind, Project(blind, PlaneOf("XY")))).Sketch.Area, 6);
    }

    [Fact]
    public async Task Curved_solids_are_seen_to_where_they_turn_out_of_sight()
    {
        var rod = Cylinder(10, 20);
        Assert.Equal(200, (await Made(rod, Project(rod, PlaneOf("XZ")))).Sketch.Area, 6);
        Assert.Equal(Math.PI * 25, (await Made(rod, Project(rod, PlaneOf("XY")))).Sketch.Area, 6);
        var ball = Node("part.sphere", ("diameter", Mm(10)), ("align", Choice("centre")));
        Assert.Equal(Math.PI * 25, (await Made(ball, Project(ball, PlaneOf("YZ")))).Sketch.Area, 6);

        // Leaning over by 45°: a rectangle 10 wide and 20 cos 45° long with half an ellipse at each end.
        var leaning = Turned(rod, "X", 45);
        Assert.Equal((200 * Math.Sqrt(0.5)) + (Math.PI * 25 * Math.Sqrt(0.5)), (await Made(rod, leaning, Project(leaning, PlaneOf("XY")))).Sketch.Area, 5);

        var ring = Node("part.torus", ("diameter", Mm(20)), ("tube", Mm(4)), ("align", Choice("centre")));
        // 20 across, so its middle goes round at 8; where a ring turns out of sight Kerf draws as a spline, near its circle.
        Assert.Equal(Math.PI * ((10 * 10) - (6 * 6)), (await Made(ring, Project(ring, PlaneOf("XY")))).Sketch.Area, 2);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(17, 41)]
    [InlineData(90, 30)]
    [InlineData(-35.3, 45)]
    [InlineData(0.01, 0)]
    [InlineData(123, -77)]
    public async Task Turned_any_way_a_shadow_has_the_area_worked_by_hand(double x, double y)
    {
        // A convex solid's shadow is each face's area times how squarely it faces the plane, halved for front and back.
        var (cx, sx, cy, sy) = (Math.Cos(x * Math.PI / 180), Math.Sin(x * Math.PI / 180), Math.Cos(y * Math.PI / 180), Math.Sin(y * Math.PI / 180));
        // The box's own X, Y and Z, turned about X and then about Y: how far each points up.
        var (ux, uy, uz) = (-sy, sx * cy, cx * cy);
        var box = Box(30, 20, 10);
        var (one, two) = (Turned(box, "X", x), Node("op.rotate", ("shape", Up), ("axis", AxisOf("Y")), ("angle", Deg(y))));
        Assert.Equal((200 * Math.Abs(ux)) + (300 * Math.Abs(uy)) + (600 * Math.Abs(uz)), (await Made(box, one, two, Project(two, PlaneOf("XY", 4)))).Sketch.Area, 5);

        var rod = Cylinder(10, 24);
        (one, two) = (Turned(rod, "X", x), Node("op.rotate", ("shape", Up), ("axis", AxisOf("Y")), ("angle", Deg(y))));
        Assert.Equal((240 * Math.Sqrt(Math.Max(0, 1 - (uz * uz)))) + (Math.PI * 25 * Math.Abs(uz)), (await Made(rod, one, two, Project(two, PlaneOf("XY", 4)))).Sketch.Area, 4);
    }

    [Fact]
    public async Task Lines_are_each_drawn_once_those_behind_too()
    {
        // A box seen from above: its top's four edges lie over its bottom's, and its uprights are points.
        var box = Box(30, 20, 10);
        var seen = await Made(box, Project(box, PlaneOf("XY"), "lines"));
        Assert.Empty(seen.Sketch.Faces());
        Assert.Equal(4, seen.Sketch.Edges().Count);
        Assert.Equal(100, seen.Sketch.Edges().Sum(e => e.Length), 6);

        var hole = Cylinder(6, 30);
        var cut = Cut(box, hole);
        Assert.Equal(100 + (Math.PI * 6), (await Made(box, hole, cut, Project(cut, PlaneOf("XY"), "lines"))).Sketch.Edges().Sum(e => e.Length), 6);
        // From the side: the outline, and the hole's two sides behind it.
        Assert.Equal(80 + 20, (await Made(box, hole, cut, Project(cut, PlaneOf("XZ"), "lines"))).Sketch.Edges().Sum(e => e.Length), 6);
    }

    [Fact]
    public async Task Picked_faces_and_edges_are_drawn_alone()
    {
        var (box, hole) = (Box(30, 20, 10), Cylinder(6, 30));
        var cut = Cut(box, hole);
        Assert.Equal(600 - (Math.PI * 9), (await Made(box, hole, cut, ProjectFaces(cut, ".GroupBy(Axis.Z).Last()", PlaneOf("XY", -20)))).Sketch.Area, 6);
        // The top's edges, the hole's among them, enclose the same.
        Assert.Equal(600 - (Math.PI * 9), (await Made(box, hole, cut, ProjectEdges(cut, ".GroupBy(Axis.Z).Last()", PlaneOf("XY", -20)))).Sketch.Area, 6);
        // The top face from the side has no area; its edges are lines all the same.
        await Refuses(Projections.NoArea, box, ProjectFaces(box, ".GroupBy(Axis.Z).Last()", PlaneOf("XZ")));
        Assert.Equal(30, (await Made(box, ProjectFaces(box, ".GroupBy(Axis.Z).Last()", PlaneOf("XZ"), "lines"))).Sketch.Edges().Sum(e => e.Length), 6);
    }

    [Fact]
    public async Task Edges_seen_end_on_are_left_out_and_said()
    {
        var box = Box(30, 20, 10);
        const string uprights = ".ParallelTo(Axis.Z)";
        await Refuses(Projections.EndOn, box, ProjectEdges(box, uprights, PlaneOf("XY"), "lines"));
        var all = await Made(box, ProjectEdges(box, "", PlaneOf("XY"), "lines"));
        Assert.Equal(100, all.Sketch.Edges().Sum(e => e.Length), 6);
        var said = Assert.Single(all.Warnings, w => w.Code == Projections.SomeEndOn);
        Assert.StartsWith("4 of the 12 edges run", said.Message, StringComparison.Ordinal);
        // Edges that enclose nothing.
        await Refuses(Projections.NoArea, box, ProjectEdges(box, uprights, PlaneOf("XZ")));
    }

    [Fact]
    public async Task A_projection_is_cut_from_and_extruded_as_a_sketch_is()
    {
        // A tray for a part: the part's outline, let out by a hair, cut into a block.
        var part = Cylinder(10, 20);
        var outline = Project(part, PlaneOf("XZ", 30));
        var block = Node("op.extrude", ("profile", Ref(outline)), ("distance", Mm(5)), ("result", Choice("new")));
        Assert.Equal(1000, Volume(await Last(part, outline, block)), 6);
    }

    [Fact]
    public async Task A_curve_seen_edge_on_is_the_whole_line_it_covers()
    {
        // Three quarters of a circle, upright: its shadow is as wide as the circle, though neither end is there.
        var disc = Disc(10);
        var plate = Node("op.extrude", ("profile", Ref(disc)), ("distance", Mm(2)), ("result", Choice("new")));
        var made = await Made(disc, plate, ProjectEdges(plate, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()", PlaneOf("XZ"), "lines"));
        Assert.Equal(20, Assert.Single(made.Sketch.Edges()).Length, 6);
    }

    // The lines of a drawing, checked to be drawn once each: no point along one lies on another.
    private static async Task<double> Drawn(params Node[] nodes)
    {
        var edges = (await Made(nodes)).Sketch.Edges().ToList();
        for (var i = 0; i < edges.Count; i++)
        {
            for (var k = 0; k < 24; k++)
            {
                var p = edges[i].PositionAt((k + 0.5) / 24);
                Assert.DoesNotContain(edges.Where((_, j) => j != i), o => ((Kerf.Topology.Shape)o).DistanceTo(p) < 1e-6);
            }
        }

        return edges.Sum(e => e.Length);
    }

    [Fact]
    public async Task Curves_that_partly_overlap_are_drawn_once_over_all_they_cover()
    {
        // A rod 20 across with a flat cut 3 from the middle of its top half: from above the circle whole, and the flat's chord.
        var (rod, block) = (Cylinder(20, 20), Box(30, 30, 20));
        var bite = Moved(block, 18, 0, 10);
        var shaft = Cut(rod, bite);
        Assert.Equal((20 * Math.PI) + (2 * Math.Sqrt(91)), await Drawn(rod, block, bite, shaft, Project(shaft, PlaneOf("XY"), "lines")), 5);

        // Two flats, one each way at two heights: arcs that overlap at both their ends make the whole circle.
        var other = Moved(block, -18, 0, -10);
        var twice = Cut(shaft, other);
        Assert.Equal((20 * Math.PI) + (4 * Math.Sqrt(91)), await Drawn(rod, block, bite, shaft, other, twice, Project(twice, PlaneOf("XY"), "lines")), 5);

        // Leaning, its circles are ellipses.
        var lean = Turned(shaft, "X", 40);
        await Drawn(rod, block, bite, shaft, lean, Project(lean, PlaneOf("XY"), "lines"));

        // Crossed rods, straight sides over straight sides.
        var one = Cylinder(8, 40);
        var across = Turned(one, "Y", 90);
        var crossed = Join(one, across);
        foreach (var plane in new[] { "XY", "XZ", "YZ" })
        {
            await Drawn(one, across, crossed, Project(crossed, PlaneOf(plane), "lines"));
        }
    }

    [Fact]
    public void Arcs_that_only_meet_stay_two_and_those_that_overlap_are_one()
    {
        // Straight at the rules: what is drawn of edges given as they are.
        static Sketch Lines(params string[] drawings) => Projections.Seen(new Kerf.Modeling.ShapeList<Kerf.Topology.Edge>(drawings.SelectMany(d =>
            ((SketchValue)new Evaluator().Evaluate(Linked(Sketch(d)), default).GetAwaiter().GetResult().Values.Last(v => v is SketchValue)).Sketch.Edges())), Frame3D.XY, false).Sketch;
        const string first = "arc a (0, 0) (10, 0) (0, 10)\nfix a", next = "arc a (0, 0) (0, 10) (-10, 0)\nfix a", over = "arc a (0, 0) (6, 8) (-6, 8)\nfix a";
        Assert.Equal(2, Lines(first, next).Edges().Count);
        Assert.Single(Lines(first, first).Edges());
        var one = Lines(first, over, next);
        Assert.Equal(10 * Math.PI, Assert.Single(one.Edges()).Length, 9);
    }

    [Theory]
    [InlineData("section")]
    [InlineData("project")]
    public async Task In_a_loop_each_turn_draws_its_own_solid(string kind)
    {
        // Four pegs' holes, each cut by the sketch of that turn's peg: 80 × 20 × 5 less four holes 4 across.
        var plate = Node("part.box", ("length", Mm(80)), ("width", Mm(20)), ("height", Mm(5)));
        var loop = Node("flow.repeat", ("count", Plain(4)));
        var x = Calc(new LoopVariable(loop.Id), "×", Mm(15));
        var minus = Calc(Ref(x), "−", Mm(22.5));
        var vector = Node("value.vector", ("x", Ref(minus)));
        var peg = Cylinder(4, 20);
        var placed = Node("op.move", ("shape", Ref(peg)), ("by", Ref(vector)));
        var drawn = kind == "section" ? Section(placed, PlaneOf("XY", -5)) : Project(placed, PlaneOf("XY", -5));
        var pin = Node("op.extrude", ("profile", Ref(drawn)), ("distance", Mm(20)), ("result", Choice("new")));
        var graph = Linked(plate, loop.WithBlocks(Block.Of("body", x, minus, vector, peg, placed, drawn, pin, Cut(loop, pin))));
        var made = Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[loop.Id]);
        Assert.Equal(8000 - (4 * Math.PI * 4 * 5), made.Part.Volume, 6);
        Assert.Equal(made.Part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph))).Volume, 9);
    }

    [Fact]
    public async Task Turned_off_there_is_no_sketch_and_what_stands_on_it_says_so()
    {
        var box = Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(10)));
        var drawn = Section(box, PlaneOf("XY", 5)) with { Suppressed = true };
        var pin = Node("op.extrude", ("profile", Ref(drawn)), ("distance", Mm(20)), ("result", Choice("new")));
        Assert.IsNotType<PartValue>(await Last(box, drawn, pin));
    }

    [Theory]
    [InlineData(0.05, 0.1)]
    [InlineData(4000, 5000)]
    public async Task The_size_of_the_solid_makes_no_difference(double diameter, double height)
    {
        var rod = Cylinder(diameter, height);
        var made = await Made(rod, Project(rod, PlaneOf("XZ")));
        Assert.Equal(1, made.Sketch.Area / (diameter * height), 9);
        // Drawn again as lines and closed: the point tried inside each region was one Kerf couldn't finish on a face metres across.
        Assert.NotEmpty(Sketching.SketchFaces.WellInside(made.Sketch.Faces()[0]).ToString()!);
    }
}
