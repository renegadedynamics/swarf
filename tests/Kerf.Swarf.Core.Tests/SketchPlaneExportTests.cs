using Schematiq.Collections;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.BothWays;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The plane a sketch is on, where the exported C# can only tell as it runs: a path for text, or lines to widen, that come out of an If,
/// a loop or a function, or into one. Each is made in the graph and by its C#, and compared (<see cref="BothWays.Last(Graph)"/>).
/// </summary>
[Kerf.Swarf.Tests.RunsLong(5, "Text along paths, each made, exported and compared: a few seconds a case (23 December 2026).")]
public sealed class SketchPlaneExportTests
{
    private const string Plane = "SketchPlanes.";

    // A bent line on a plane of its own, so text on the wrong plane, or the wrong way up, is somewhere else.
    private static Node Bent(string plane, double off = 0) => Node("sketch.place", ("sketch", new Input("")), ("plane", PlaneOf(plane, off)));

    private static Node Line(double rise) => Sketch($"line a (0, 0) (60, {rise})\nfix a");

    private static Node Words(Argument path) =>
        Node("sketch.text", ("text", new Literal(new TextValue("Hi"))), ("size", Mm(8)), ("lies", Choice("path")), ("path", path));

    private static Node If(bool then, params (Node[] Then, Node[] Else)[] blocks) =>
        Node("flow.if", ("condition", new Literal(new BooleanValue(then)))).WithBlocks(Block.Of("then", blocks[0].Then), Block.Of("else", blocks[0].Else));

    private static async Task<Value> Kept(Graph graph)
    {
        Assert.Contains(Plane, CSharpExport.Export(graph), StringComparison.Ordinal);
        return await Last(graph);
    }

    private static Graph With(Function function, params Node[] nodes) => Linked(nodes) with { Functions = SchematiqList.Create(function) };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Text_along_a_path_from_an_If_is_on_the_plane_of_the_branch_taken(bool then)
    {
        var (a, b) = (Line(20), Line(-10));
        var (up, across) = (Bent("XZ", 7).WithArgument("sketch", Ref(a)), Bent("XY", 3).WithArgument("sketch", Ref(b)));
        var choice = If(then, ([a, up], [b, across]));
        var made = Assert.IsType<SketchValue>(await Kept(Linked(choice, Words(Ref(choice)))));
        var box = made.Sketch.Bounds().Value;
        Assert.Equal(then ? -7 : 3, then ? box.Center.Y : box.Center.Z, 6);
    }

    [Fact]
    public async Task Text_along_a_curve_from_edges_taken_in_an_If_is_on_its_sketchs_plane()
    {
        var a = Line(20);
        var up = Bent("YZ", 4).WithArgument("sketch", Ref(a));
        var (one, other) = (Node("curve.of-edges", ("edges", Ref(up))), Node("curve.of-edges", ("edges", Ref(up)), ("reverse", new Literal(new BooleanValue(true)))));
        foreach (var then in new[] { true, false })
        {
            var choice = If(then, ([one], [other]));
            var made = Assert.IsType<SketchValue>(await Kept(Linked(a, up, choice, Words(Ref(choice)))));
            Assert.Equal(4, made.Sketch.Bounds().Value.Center.X, 6);
        }
    }

    [Theory]
    [InlineData("as given")]
    [InlineData("moved")]
    [InlineData("turned")]
    [InlineData("placed")]
    [InlineData("offset curve")]
    public async Task Text_along_a_functions_input_is_on_the_plane_of_what_it_is_given(string how)
    {
        var given = new Input("path");
        Node[] steps = how switch
        {
            "moved" => [Node("op.move", ("shape", given), ("by", Vector(1, 2, 3)))],
            "turned" => [Node("op.rotate", ("shape", given), ("axis", AxisOf("X")), ("angle", Deg(35)))],
            "placed" => [Node("sketch.place", ("sketch", given), ("plane", PlaneOf("YZ", 5)))],
            "offset curve" => [Node("curve.of-edges", ("edges", given), ("reverse", new Literal(new BooleanValue(true))))],
            _ => [],
        };
        var words = Words(steps.Length == 0 ? given : Ref(steps[^1]));
        var function = new Function("fn.label", "Label", SchematiqList.Create(new FunctionInput("path", ValueKind.Sketch)), SchematiqList.Create([.. steps, words]));
        var line = Line(20);
        var up = how == "placed" ? line : Bent("XZ", 7).WithArgument("sketch", Ref(line));
        Node[] made = how == "placed" ? [line] : [line, up];
        Assert.IsType<SketchValue>(await Kept(With(function, [.. made, Graphs.Node.Create("fn.label", 1, ("path", Ref(up)))])));
    }

    [Fact]
    public async Task Text_along_what_a_function_gives_is_on_its_plane()
    {
        var line = Line(20);
        var up = Bent("XZ", 7).WithArgument("sketch", Ref(line));
        var function = new Function("fn.path", "Path", SchematiqList.Create(new FunctionInput("rise", ValueKind.Number, Values.Dimension.Length)), SchematiqList.Create(line, up));
        var call = Graphs.Node.Create("fn.path", 1, ("rise", Mm(1)));
        Assert.Equal(-7, Assert.IsType<SketchValue>(await Kept(With(function, call, Words(Ref(call))))).Sketch.Bounds().Value.Center.Y, 6);
    }

    [Fact]
    public async Task Text_along_a_loops_path_is_on_the_plane_each_pass_left_it_on()
    {
        var line = Line(20);
        var loop = Node("flow.repeat", ("count", Plain(3)), ("from", Ref(line)));
        loop = loop.WithBlocks(Block.Of("body", Node("op.rotate", ("shape", Ref(loop)), ("axis", AxisOf("X")), ("angle", Deg(30)))));
        var box = Assert.IsType<SketchValue>(await Kept(Linked(line, loop, Words(Ref(loop))))).Sketch.Bounds().Value;
        Assert.Equal(0, box.Center.Y, 6); // three thirds of a quarter turn: upright
    }

    [Theory]
    [InlineData("sketch.hull")]
    [InlineData("sketch.line-to-shape")]
    public async Task Lines_out_of_an_If_are_gone_round_and_widened_on_their_plane(string operation)
    {
        var (a, b) = (Sketch("line a (0, 0) (60, 0)\nline b (60, 0) (60, 20)\nfix a\nfix b"), Line(5));
        var up = Bent("XZ", 7).WithArgument("sketch", Ref(a));
        var choice = If(true, ([a, up], [b]));
        var made = Node(operation, ("sketch", Ref(choice)));
        Assert.Equal(-7, Assert.IsType<SketchValue>(await Kept(Linked(choice, operation == "sketch.hull" ? made : made.WithArgument("width", Mm(3))))).Sketch.Bounds().Value.Center.Y, 6);
    }

    [Fact]
    public async Task Sketches_joined_on_two_planes_still_export_beside_such_a_text_and_text_on_no_plane_is_refused_both_ways()
    {
        // The Join is on no one plane, which only what needs one minds.
        var (one, two) = (Disc(5), Disc(4));
        var high = Node("sketch.place", ("sketch", Ref(two)), ("plane", PlaneOf("XY", 9)));
        var both = Node("op.join", ("target", Ref(one)), ("tool", Ref(high)));
        var moved = Node("op.move", ("shape", Ref(both)), ("by", Vector(1, 0, 0)));
        var line = Line(20);
        var choice = If(true, ([line], [Line(5)]));
        Assert.IsType<SketchValue>(await Kept(Linked(one, two, high, both, moved, choice, Words(Ref(choice)))));

        var rim = Node("curve.polyline", ("points", new ArgumentList([Vector(0, 0, 0), Vector(60, 0, 0)])), ("ends", Choice("open")));
        choice = If(true, ([rim], [Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(50, 0, 0)))]));
        Assert.Equal(Lettering.NoPath, ErrorOf(await Last(Linked(choice, Words(Ref(choice))))).Code);
    }

    [Fact]
    public void A_path_the_export_can_follow_is_written_as_it_was()
    {
        var line = Line(20);
        Assert.DoesNotContain(Plane, CSharpExport.Export(Linked(line, Words(Ref(line)))), StringComparison.Ordinal);
    }
}
