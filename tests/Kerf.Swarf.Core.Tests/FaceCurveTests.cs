using System.Globalization;
using Kerf.Geometry;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Openings, bridges and curves on faces (steps 25 to 27 of docs/kerf-features.md), each case built by the graph, from its file
/// read back and by its exported C#, which must agree. Each curve is held to where it must lie by plain geometry, never by what is said of it.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(20, "Many cases, each built in the graph, from its file and in compiled C# (24 December 2026).")]
public sealed class FaceCurveTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const string Top = ".GroupBy(Axis.Z).Last()", Bottom = ".GroupBy(Axis.Z).First()", Walls = ".GroupBy(Axis.Z)[1]", Round = ".Where(GeomType.Cylinder)";

    private static Node Listed(params Node[] items) => Node("value.list").WithBlocks(Block.Of("items", items));

    private static Selector Faces(Node of, string steps) => Select("select.faces", Ref(of), steps);

    private static Node PickFaces(Node of, string steps) => Node("select.faces", ("select", Faces(of, steps)));

    private static Selector Edges(Node of, string steps) => Select("select.edges", Ref(of), steps);

    private static Node Block20() => Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(20))).Named("box");

    private static Node Can(double diameter = 20, double height = 40) => Node("part.cylinder", ("diameter", Mm(diameter)), ("height", Mm(height)), ("align", Choice("centre"))).Named("can");

    private static Node Line(string name, double x1, double y1, double z1, double x2, double y2, double z2) =>
        Node("curve.line", ("start", Vector(x1, y1, z1)), ("end", Vector(x2, y2, z2))).Named(name);

    private static Node Arc(string name, double radius, double from, double to) =>
        Sketch(string.Create(CultureInfo.InvariantCulture, $"arc a (0, 0) ({radius * Cos(from)}, {radius * Sin(from)}) ({radius * Cos(to)}, {radius * Sin(to)})\nfix a")).Named(name);

    private static double Cos(double degrees) => Math.Round(Math.Cos(degrees * Math.PI / 180), 12);

    private static double Sin(double degrees) => Math.Round(Math.Sin(degrees * Math.PI / 180), 12);

    private static Node At(Node sketch, double height, string name) => Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneOf("XY", height))).Named(name);

    private static Node Opening(Argument faces, params (string, Argument)[] given) => Node("curve.opening", [("faces", faces), .. given]).Named("opening");

    private static Node Bridge(Node from, Node to, params (string, Argument)[] given) => Node("curve.bridge", [("from", Ref(from)), ("to", Ref(to)), .. given]).Named("bridge");

    private static Node Patch(params (string, Argument)[] given) => Node("op.patch", [("edges", Up), .. given]);

    private static Task<Value> Last(params Node[] nodes) => Of(Linked(nodes));

    // The last node's value, the same from its file read back, and the same from its exported code, with the same warnings and codes.
    private static async Task<Value> Of(Graph graph, bool again = true)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        var value = results[graph.Nodes[^1].Id];
        var said = new List<IReadOnlyList<string>>();
        var built = ExportSweep.Build([CSharpExport.Export(graph)], said)[0];
        Assert.False(built is InvalidProgramException, $"The code doesn't compile: {built}");
        Assert.True(ExportSweep.Same(value, built, out var why, ExportSweep.Warned(results)), why);
        if (value is ErrorValue error)
        {
            Assert.False(string.IsNullOrEmpty(error.Try), $"{error.Code}: {error.Message} says nothing to try");
            return error;
        }

        Assert.All(value.Warnings.Where(w => w.Code != BuiltIn.NotRemembered), w => Assert.Contains(w.Code, said[0]));
        if (!again)
        {
            return value;
        }

        var read = GraphFile.Read(GraphFile.Write(graph));
        Assert.True(ExportSweep.Same((await new Evaluator().Evaluate(read, Token))[read.Nodes[^1].Id], built, out why), $"Read again: {why}");
        return value;
    }

    private static string Words(Value v) => v is ErrorValue e ? $"{e.Code}: {e.Message} / {e.Try} / {e.Detail}" : v.Summary;

    private static CurveValue CurveOf(Value v) => v as CurveValue ?? throw new Xunit.Sdk.XunitException($"Not a curve: {Words(v)}");

    private static SurfaceValue SurfaceOf(Value v) => v as SurfaceValue ?? throw new Xunit.Sdk.XunitException($"Not a surface: {Words(v)}");

    private static ErrorValue ErrorOf(Value v, string code)
    {
        var error = v as ErrorValue ?? throw new Xunit.Sdk.XunitException($"Not an error: {Words(v)}");
        Assert.True(error.Code == code, Words(v));
        return error;
    }

    private static List<string> Said(Value v) => [.. v.Warnings.Select(w => w.Code).Where(c => c != BuiltIn.NotRemembered)];

    private static string Figure(CurveValue v, string name) => v.Figures.Single(f => f.Name == name).Text(Settings.Default);

    private static IEnumerable<Point3D> Places(CurveValue v, int each = 60) => v.Segments.SelectMany(s => Enumerable.Range(0, each + 1).Select(k => s.PositionAt(k / (double)each)));

    // ----- A Patch that bends as the faces do

    // Two strips of one tube of radius 10, with a strip missing between them: what bends as they do is the tube.
    private static Node[] Tube(params (string, Argument)[] given)
    {
        var (a, b, gap) = (Arc("a", 10, 0, 60), Arc("b", 10, 120, 180), Arc("g", 10, 60, 120));
        var one = Listed(At(a, 0, "a0"), At(a, 20, "a1")).Named("ones");
        var sheet = Node("op.surface-loft", ("sections", Ref(one))).Named("sheet");
        var two = Listed(At(b, 0, "b0"), At(b, 20, "b1")).Named("twos");
        var other = Node("op.surface-loft", ("sections", Ref(two))).Named("other");
        var beside = Node("list.push", ("list", Ref(Empty)), ("item", Ref(sheet))).Named("one-beside");
        var both = Node("list.push", ("list", Ref(beside)), ("item", Ref(other))).Named("beside");
        var loop = Listed(At(gap, 0, "low"), At(gap, 20, "high"), Line("left", 10 * Cos(60), 10 * Sin(60), 0, 10 * Cos(60), 10 * Sin(60), 20), Line("right", 10 * Cos(120), 10 * Sin(120), 0, 10 * Cos(120), 10 * Sin(120), 20)).Named("loop");
        return [a, b, gap, one, sheet, two, other, Empty, beside, both, loop, Patch([("beside", Choice("curvature")), ("faces", Ref(both)), .. given])];
    }

    private static readonly Node Empty = Node("value.list").Named("empty");

    [Fact]
    public async Task A_patch_between_two_strips_of_a_tube_bends_as_they_do_and_is_the_tube()
    {
        var made = SurfaceOf(await Of(Linked(Tube()), again: false));
        Assert.True(Math.Abs(made.Area - (20 * 10 * Math.PI / 3)) < 0.05, $"{made.Area} {string.Join("; ", made.Figures.Select(f => f.Name + " " + f.Text(Settings.Default)))} {string.Join(";", made.Warnings.Select(w => w.Message))}");
        // The nodes of a mesh of it are on it.
        var nodes = made.Shown.Shape.Mesh(new MeshOptions { LinearDeflection = 0.01 }, cancellationToken: Token).Value.NodePositions.ToArray();
        Assert.True(nodes.Length > 30);
        for (var k = 0; k < nodes.Length; k += 3)
        {
            Assert.Equal(10, Math.Sqrt((nodes[k] * nodes[k]) + (nodes[k + 1] * nodes[k + 1])), 0.01);
        }

        Assert.Contains(made.Figures, f => f.Name == "Bends as they do");
        Assert.All(Said(made), c => Assert.Equal("swarf.patch-bends-apart", c));
    }

    [Fact]
    public async Task A_ball_cut_level_is_carried_on_with_its_curvature_to_a_whole_ball()
    {
        var ball = Node("part.sphere", ("diameter", Mm(20)), ("align", Choice("centre"))).Named("ball");
        var half = Node("op.split", ("shape", Ref(ball)), ("plane", PlaneOf("XY")), ("keep", Choice("bottom"))).Named("half");
        var made = SurfaceOf(await Last(ball, half, Node("op.patch", ("edges", Edges(half, Top)), ("beside", Choice("curvature")), ("faces", Faces(half, ".Where(GeomType.Sphere)")))));
        Assert.Equal(200 * Math.PI, made.Area, 6);
        Assert.Empty(Said(made));
    }

    [Fact]
    public async Task Bending_as_faces_that_bend_different_ways_at_a_corner_is_refused_in_words()
    {
        var box = Block20();
        var soft = Node("op.fillet", ("edges", Edges(box, Top)), ("radius", Mm(4))).Named("soft");
        var error = ErrorOf(await Last(box, soft, Node("op.patch", ("edges", Edges(soft, Top)), ("beside", Choice("curvature")), ("faces", Faces(soft, Round)))), "modeling.patch-corner-overconstrained");
        Assert.Contains("bend different ways", error.Message, StringComparison.Ordinal);
    }

    // ----- Openings

    [Fact]
    public async Task The_one_opening_of_a_box_without_its_top_is_filled_by_a_patch()
    {
        var box = Block20();
        var faces = Listed(PickFaces(box, Bottom), PickFaces(box, Walls)).Named("open");
        var opening = CurveOf(await Last(box, faces, Opening(Up)));
        Assert.True(opening.Closed);
        Assert.Equal(80, opening.Length, 9);
        Assert.All(Places(opening), p => Assert.Equal(20, p.Z, 9));
        Assert.Empty(Said(opening));
        Assert.Equal("1, this one", Figure(opening, "Openings"));
        Assert.Equal(400, SurfaceOf(await Last(box, faces, Opening(Up), Patch())).Area, 9);
    }

    [Fact]
    public async Task Several_openings_are_listed_until_one_is_chosen()
    {
        var box = Block20();
        // Four walls: open at the top and the bottom, both 80 mm round.
        ErrorValue error = ErrorOf(await Last(box, Opening(Faces(box, Walls))), "swarf.opening-several");
        Assert.Contains("2 openings", error.Message, StringComparison.Ordinal);
        Assert.Contains("(0, 0, 20) mm", error.Message, StringComparison.Ordinal);
        ErrorOf(await Last(box, Opening(Faces(box, Walls), ("which", Choice("largest")))), "swarf.opening-either");
        var near = CurveOf(await Last(box, Opening(Faces(box, Walls), ("which", Choice("near")), ("near", Vector(3, 9, 21)))));
        Assert.All(Places(near), p => Assert.Equal(20, p.Z, 9));
        Assert.Empty(Said(near));
        ErrorOf(await Last(box, Opening(Faces(box, Walls), ("which", Choice("near")), ("near", Vector(0, 0, 10)))), "swarf.opening-either");
        Assert.Equal(["swarf.nearest-is-far"], Said(await Last(box, Opening(Faces(box, Walls), ("which", Choice("near")), ("near", Vector(0, 0, 90))))));
        // A sheet with a hole in it: its outer edge is the larger opening.
        var drill = Can(6, 60);
        var bored = Node("op.cut", ("target", Ref(box)), ("tool", Ref(drill))).Named("bored");
        var outer = CurveOf(await Last(box, drill, bored, Opening(Faces(bored, Top), ("which", Choice("largest")))));
        Assert.Equal(80, outer.Length, 9);
        var hole = CurveOf(await Last(box, drill, bored, Opening(Faces(bored, Top), ("which", Choice("near")), ("near", Vector(3, 0, 20)))));
        Assert.Equal(6 * Math.PI, hole.Length, 7);
        Assert.Equal("2, of which this is 2, counted from the largest", Figure(hole, "Openings"));
    }

    [Fact]
    public async Task What_closes_all_round_says_it_has_no_opening()
    {
        var box = Block20();
        Assert.Contains("closed all round", ErrorOf(await Last(box, Opening(Ref(box))), "swarf.opening-none").Message, StringComparison.Ordinal);
        ErrorOf(await Last(box, Opening(Faces(box, ""))), "swarf.opening-none");
    }

    [Fact]
    public async Task A_seam_left_open_is_said_to_be_one()
    {
        var box = Block20();
        var lid = Node("op.move", ("shape", Ref(box)), ("by", Vector(0, 0, 0.001))).Named("lid");
        var nearly = Listed(PickFaces(box, Bottom), PickFaces(box, Walls), PickFaces(lid, Top)).Named("nearly");
        var made = await Last(box, lid, nearly, Opening(Up, ("which", Choice("near")), ("near", Vector(10, 0, 20))));
        // The two sides of the seam are 0.001 mm apart: either the point can't tell them apart, or the one taken is said to be a seam.
        Assert.True(made is ErrorValue { Code: "swarf.opening-either" } || Said(made).Contains("swarf.opening-seam"), Words(made));
    }

    // ----- Bridges

    private static (Vector3D Way, Vector3D Bend) Leaving(CurveValue v, bool end)
    {
        // By steps along it, measured apart from Kerf's derivatives.
        const double h = 1e-3;
        var s = v.Segments[^1];
        var length = s.Length;
        Point3D At(double d) => s.PositionAt(end ? 1 - (d / length) : d / length);
        var (p, q, r) = (At(0), At(h), At(2 * h));
        var way = (q - p) * (1 / h);
        return (((r - p) * (-1.0 / (2 * h))) + (way * 2), ((r - q) - (q - p)) * (1 / (h * h)));
    }

    [Fact]
    public async Task A_bridge_leaves_one_line_and_joins_the_other_with_no_corner_and_no_bend_at_either()
    {
        var (a, b) = (Line("a", 0, 0, 0, 10, 0, 0), Line("b", 20, 5, 3, 30, 5, 3));
        var made = CurveOf(await Last(a, b, Bridge(a, b)));
        Assert.True(made.Start.DistanceTo(new Point3D(10, 0, 0)) < 1e-9 && made.End.DistanceTo(new Point3D(20, 5, 3)) < 1e-9);
        // Its two halves are the same turned over, so its middle is half way.
        Assert.True(made.Segments[0].PositionAt(0.5).DistanceTo(new Point3D(15, 2.5, 1.5)) < 1e-6);
        foreach (var end in new[] { false, true })
        {
            var (way, bend) = Leaving(made, end);
            Assert.True((way - new Vector3D(end ? -1 : 1, 0, 0)).Magnitude < 1e-4, $"{way}");
            Assert.True(bend.Magnitude < 0.01, $"{bend}");
        }

        Assert.Equal("the end of the first curve to the start of the second curve, with no corner, bending as each does", Figure(made, "Joins"));
        // Without the bend, it is a cubic, which bends at once.
        var smooth = CurveOf(await Last(a, b, Bridge(a, b, ("meets", Choice("smooth")))));
        Assert.True(Leaving(smooth, false).Bend.Magnitude > 0.05);
        var wide = CurveOf(await Last(a, b, Bridge(a, b, ("from-reach", Plain(2)), ("to-reach", Plain(2)))));
        Assert.True(wide.Length > made.Length + 1);
    }

    [Fact]
    public async Task A_bridge_from_an_arc_bends_as_the_arc_does()
    {
        var (arc, line) = (Arc("arc", 10, 0, 90), Line("line", -30, 20, 0, -40, 20, 0));
        var made = CurveOf(await Last(arc, line, Bridge(arc, line)));
        Assert.True(made.Start.DistanceTo(new Point3D(0, 10, 0)) < 1e-6);
        var (way, bend) = Leaving(made, false);
        Assert.True((way - new Vector3D(-1, 0, 0)).Magnitude < 1e-4, $"{way}");
        Assert.True((bend - new Vector3D(0, -0.1, 0)).Magnitude < 0.003, $"{bend}");
        // From part-way along it, either way.
        var on = CurveOf(await Last(arc, line, Bridge(arc, line, ("from-where", Choice("part")), ("from-part", Plain(0.5)))));
        Assert.True(on.Start.DistanceTo(new Point3D(10 * Cos(45), 10 * Sin(45), 0)) < 1e-6);
        Assert.True((Leaving(on, false).Way - new Vector3D(-Sin(45), Cos(45), 0)).Magnitude < 1e-4);
        var back = CurveOf(await Last(arc, line, Bridge(arc, line, ("from-where", Choice("part")), ("from-other-way", new Literal(new BooleanValue(true))))));
        Assert.True((Leaving(back, false).Way - new Vector3D(Sin(45), -Cos(45), 0)).Magnitude < 1e-4);
    }

    // From the joint of a polyline the bridge carries on the leg it leaves; arriving at one, it runs on into the next leg.
    [Theory]
    [InlineData(false, 1, 0)]
    [InlineData(true, 0, -1)]
    public async Task A_bridge_from_a_corner_carries_on_the_leg_it_leaves(bool otherWay, double x, double y)
    {
        var bent = Node("curve.polyline", ("points", new ArgumentList([Vector(0, 0, 0), Vector(10, 0, 0), Vector(10, 10, 0)]))).Named("bent");
        var far = Line("far", 40, -30, 9, 50, -30, 9);
        var made = CurveOf(await Last(bent, far, Bridge(bent, far, ("from-where", Choice("part")), ("from-other-way", new Literal(new BooleanValue(otherWay))))));
        Assert.True(made.Start.DistanceTo(new Point3D(10, 0, 0)) < 1e-9);
        Assert.True((Leaving(made, false).Way - new Vector3D(x, y, 0)).Magnitude < 1e-3, $"{Leaving(made, false).Way}");
    }

    [Fact]
    public async Task Bridges_that_cant_be_told_or_made_are_refused_in_words()
    {
        var a = Line("a", 0, 0, 0, 10, 0, 0);
        var beside = Line("beside", 0, 8, 0, 10, 8, 0);
        ErrorOf(await Last(a, beside, Bridge(a, beside)), "swarf.bridge-either-end");
        CurveOf(await Last(a, beside, Bridge(a, beside, ("from-where", Choice("end")), ("to-where", Choice("end")))));
        var on = Line("on", 20, 0, 0, 30, 0, 0);
        ErrorOf(await Last(a, on, Bridge(a, on, ("from-where", Choice("start")), ("to-where", Choice("end")))), "modeling.bridge-loops");
        var touching = Line("touching", 10, 0, 0, 10, 9, 0);
        ErrorOf(await Last(a, touching, Bridge(a, touching)), "swarf.points-together");
        var ring = Sketch("circle c (30, 20) 2.5\nfix c").Named("ring");
        ErrorOf(await Last(a, ring, Bridge(a, ring)), "swarf.bridge-closed");
        CurveOf(await Last(a, ring, Bridge(a, ring, ("to-where", Choice("part")), ("to-part", Plain(0.25)))));
    }

    // What the curves are for: a pipe along a bridge, and a patch with bridges for its free edges.
    [Fact]
    public async Task A_pipe_runs_along_a_bridge()
    {
        var (a, b) = (Line("a", 0, 0, 0, 0, 0, 10), Line("b", 20, 0, 40, 20, 0, 50));
        var ring = Sketch("circle c (0, 0) 2\nfix c").Named("ring");
        var bridge = Bridge(a, b);
        var pipe = await Last(a, b, bridge, ring, Node("op.sweep", ("path", Ref(bridge)), ("sketch", Ref(ring)), ("result", Choice("new"))));
        var solid = pipe as PartValue ?? throw new Xunit.Sdk.XunitException(Words(pipe));
        Assert.Equal(CurveOf(await Last(a, b, Bridge(a, b))).Length * 4 * Math.PI, solid.Part.Volume, 0.05);
    }
}
