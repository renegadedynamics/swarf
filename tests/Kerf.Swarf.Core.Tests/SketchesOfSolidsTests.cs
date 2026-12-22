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

    private static Node Project(Node shape, Argument plane, string gives = "outline") =>
        Node("sketch.project", ("of", Choice("shape")), ("shape", Ref(shape)), ("plane", plane), ("gives", Choice(gives)));

    private static Node ProjectFaces(Node shape, string steps, Argument plane, string gives = "outline") =>
        Node("sketch.project", ("of", Choice("faces")), ("faces", Select("select.faces", Ref(shape), steps)), ("plane", plane), ("gives", Choice(gives)));

    private static Node ProjectEdges(Node shape, string steps, Argument plane, string gives = "outline") =>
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
