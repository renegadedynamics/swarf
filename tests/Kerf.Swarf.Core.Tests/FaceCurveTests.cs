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
}
