using System.Reflection;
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
/// A sketch's own axes (F9b of docs/format-4.md, D10; 21 November 2026): an axis may be the sketch's vertical or its
/// horizontal, <c>{"sketch": "y"}</c> or <c>{"sketch": "x"}</c>, the Y or X of the plane of the sketch the node takes,
/// through its origin, worked out when the node runs, so it follows the sketch onto any plane. It is a Revolve's
/// default. It goes only where an operation takes a sketch as well as the axis, and is refused anywhere else by the
/// check, never resolved to another axis. The C# export works it out from the sketch's plane, at any values.
/// </summary>
public sealed class SketchAxisTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Results(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    // A 10 mm square in the sketch's own coordinates, x from 10 to 20 and y from 5 to 15: beside its Y, above its X.
    private const string Square = """
        line bottom (10, 5) (20, 5)
        line right (20, 5) (20, 15)
        line top (20, 15) (10, 15)
        line left (10, 15) (10, 5)
        coincident bottom.end right.start
        coincident right.end top.start
        coincident top.end left.start
        coincident left.end bottom.start
        """;

    // The square turned about the sketch's vertical, and about its horizontal, worked by hand: a ring each.
    private static readonly double AboutVertical = Math.PI * (20 * 20 - 10 * 10) * 10;
    private static readonly double AboutHorizontal = Math.PI * (15 * 15 - 5 * 5) * 10;

    private static Node Revolve(Argument sketch, Argument? axis) =>
        axis is null
            ? Node("op.revolve", ("sketch", sketch), ("result", Choice("new")))
            : Node("op.revolve", ("sketch", sketch), ("axis", axis), ("result", Choice("new")));

    [Fact]
    public void The_form_is_read_written_and_read_again()
    {
        foreach (var frame in new[] { SketchFrame.Vertical, SketchFrame.Horizontal })
        {
            var sketch = Sketch(Square);
            var graph = Linked(sketch, Revolve(Ref(sketch), frame));
            var json = GraphFile.Write(graph);
            Assert.Contains($"\"sketch\": \"{frame.Part}\"", json, StringComparison.Ordinal);
            var read = GraphFile.Read(json);
            Assert.Same(frame, read.Nodes[^1].Arguments["axis"]);
            Assert.Equal(json, GraphFile.Write(read));
        }
    }

    [Fact]
    public void A_part_of_the_sketchs_frame_it_hasnt_is_refused_naming_those_it_has()
    {
        var sketch = Sketch(Square);
        var json = GraphFile.Write(Linked(sketch, Revolve(Ref(sketch), SketchFrame.Vertical))).Replace("\"sketch\": \"y\"", "\"sketch\": \"z\"", StringComparison.Ordinal);
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
        Assert.Contains("\"origin\", \"y\" (its vertical) or \"x\" (its horizontal), not \"z\"", refused.Message, StringComparison.Ordinal);
    }

    public static TheoryData<string> NoSketchHere => ["a Rotate's axis", "an axis through a point", "a selector step's axis", "a Pattern round a circle's axis"];

    [Theory]
    [MemberData(nameof(NoSketchHere))]
    public void Where_no_sketch_is_taken_the_form_is_refused_by_the_check_and_the_reader(string where)
    {
        var box = Box(10, 10, 10);
        var node = where switch
        {
            "a Rotate's axis" => Node("op.rotate", ("shape", Ref(box)), ("axis", SketchFrame.Vertical)),
            "an axis through a point" => Node("op.rotate", ("shape", Ref(box)), ("axis", Call("axis.through", ("axis", SketchFrame.Vertical), ("point", Vector(1, 0, 0))))),
            "a Pattern round a circle's axis" => Node("op.pattern-circle", ("shape", Ref(box)), ("axis", SketchFrame.Horizontal)),
            _ => Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(box), ".ParallelTo(Axis.Z)")), ("radius", Mm(1))),
        };
        var graph = Linked(box, node);
        if (where == "a selector step's axis")
        {
            // The step's axis written as the sketch's vertical in the file, where only X, Y, Z or an axis node can go.
            var json = GraphFile.Write(graph).Replace("\"axis\": \"Z\"", "\"sketch\": \"y\"", StringComparison.Ordinal);
            Assert.Contains("\"sketch\": \"y\"", json, StringComparison.Ordinal);
            Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
            return;
        }

        // Written as any graph is, and refused as the file is read: the check runs on every read.
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Read(GraphFile.Write(graph)));
        Assert.Contains("which only an axis of an operation that takes a sketch (a Revolve's Axis), or a constraint or dimension in the sketch, can: " +
                        "there is no sketch here to take it from.", refused.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Where_the_check_is_passed_by_the_evaluator_is_still_loud_never_another_axis()
    {
        // A graph made in code, never checked: the Rotate has no sketch to take a vertical of, and says so.
        var box = Box(10, 10, 10);
        var graph = Linked(box, Node("op.rotate", ("shape", Ref(box)), ("axis", SketchFrame.Vertical)));
        var error = Assert.IsType<ErrorValue>((await Results(graph))[graph.Nodes[^1].Id]);
        Assert.Equal("swarf.sketch-axis", error.Code);
        Assert.Contains("the sketch's vertical", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_function_inputs_default_cant_be_one()
    {
        var function = new Function("fn.turn", "turn", [new FunctionInput("axis", ValueKind.Axis, null, SketchFrame.Vertical)], Body(Box(1, 1, 1)));
        var graph = Linked(Box(1, 1, 1)) with { Functions = Schematiq.Collections.SchematiqList.Create(function) };
        Assert.Throws<GraphFileException>(() => GraphFile.Read(GraphFile.Write(graph)));
    }

    [Fact]
    public void Inside_a_sketch_a_constraint_may_name_it_but_its_geometry_never()
    {
        // Draft 37: a sketch's constraints and dimensions may name its own axes (x-axis, y-axis), as they name its origin
        // (SketchAxesTests); its geometry takes no axis, so a point drawn at one is refused.
        var sketch = Sketching.SketchNodes.Create("point p (1, 2)\ncoincident p origin");
        var json = GraphFile.Write(Linked(sketch)).Replace("\"sketch\": \"origin\"", "\"sketch\": \"y\"", StringComparison.Ordinal);
        Assert.Contains("\"sketch\": \"y\"", json, StringComparison.Ordinal);
        GraphFile.Read(json);

        var drawn = GraphFile.Write(Linked(Sketching.SketchNodes.Create("point p (1, 2)\nfix p")));
        var at = System.Text.RegularExpressions.Regex.Match(drawn, "\"at\": (\\{[^}]*\\}|\\[[^\\]]*\\])").Groups[1].Value;
        Assert.NotEmpty(at);
        Assert.Throws<GraphFileException>(() => GraphFile.Read(drawn.Replace(at, "{\"sketch\": \"y\"}", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_revolve_with_no_axis_turns_about_its_sketchs_vertical_on_XZ_too()
    {
        // The default (what a file without the argument means): the sketch's vertical, on any plane; on XZ that is Z.
        var sketch = Sketch(Square).WithArgument("plane", PlaneOf("XZ"));
        var graph = Linked(sketch, Revolve(Ref(sketch), null));
        var part = Assert.IsType<PartValue>((await Results(graph))[graph.Nodes[^1].Id]);
        Assert.Equal(AboutVertical, part.Part.Volume, 6);
        var box = part.Part.Bounds().Value;
        Assert.Equal(5, box.Minimum.Z, 6); // along the axis, Z: the square's own y from 5 to 15
        Assert.Equal(15, box.Maximum.Z, 6);
        Assert.Equal(-20, box.Minimum.X, 3);
    }

    [Fact]
    public async Task A_sketch_moved_takes_its_plane_with_it()
    {
        // The review of F9b: a sketch's plane travels with it wherever that is exact; moved, its vertical moves too.
        var sketch = Sketch(Square);
        var moved = Node("op.move", ("shape", Ref(sketch)), ("by", Vector(5, 0, 0)));
        var graph = Linked(sketch, moved, Revolve(Ref(moved), null));
        Assert.Equal(AboutVertical, Assert.IsType<PartValue>((await Results(graph))[graph.Nodes[^1].Id]).Part.Volume, 6);
    }

    [Fact]
    public async Task Placed_offset_or_rounded_the_sketch_keeps_its_plane_and_its_axes()
    {
        // Place on XZ: the sketch's own XY goes onto XZ, so its vertical is Z. Offset and Round corners keep it where it is.
        var sketch = Sketch(Square);
        var placed = Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneOf("XZ")));
        var graph = Linked(sketch, placed, Revolve(Ref(placed), null));
        var part = Assert.IsType<PartValue>((await Results(graph))[graph.Nodes[^1].Id]);
        Assert.Equal(AboutVertical, part.Part.Volume, 6);
        Assert.Equal(15, part.Part.Bounds().Value.Maximum.Z, 6);

        var offset = Node("op.offset", ("shape", Ref(sketch)), ("distance", Mm(-1)));
        var shrunk = Linked(sketch, offset, Revolve(Ref(offset), SketchFrame.Horizontal));
        var ring = Assert.IsType<PartValue>((await Results(shrunk))[shrunk.Nodes[^1].Id]);
        Assert.Equal(Math.PI * (14 * 14 - 6 * 6) * 8, ring.Part.Volume, 6); // 8 mm square from y 6 to 14, about X

        var rounded = Node("sketch.round-corners", ("sketch", Ref(sketch)), ("radius", Mm(1)));
        var corners = Linked(sketch, rounded, Revolve(Ref(rounded), null));
        Assert.IsType<PartValue>((await Results(corners))[corners.Nodes[^1].Id]);
    }

    // ----- The C# export: worked out from the sketch's plane where the code runs, so it is the app's axis at any values

    // A wedge whose height is a parameter, so its ramp tilts as it changes; a sketch on the ramp, by the face's frame; and a
    // Revolve with no axis given (its sketch's vertical), or the sketch's horizontal.
    private static async Task<Graph> OnARamp(Argument? axis)
    {
        var height = Node("value.number", ("value", Mm(30))).Named("height") with { IsParameter = true };
        var wedge = Node("part.wedge", ("length", Mm(20)), ("width", Mm(20)), ("height", Ref(height)));
        var ramp = Select(BuiltIn.SelectFaces, Ref(wedge), ".Where(GeomType.Plane).GroupBy(ShapeKey.Area).Last()");
        var sketch = Sketch(Square).WithArgument("plane", ramp);
        return await Filled(Linked(height, wedge, sketch, Revolve(Ref(sketch), axis)));
    }

    private static Graph At(Graph graph, double height) =>
        graph with { Nodes = Schematiq.Collections.SchematiqList.Create<Node>([.. graph.Nodes.Select(n => n.Name == "height" ? n.WithArgument("value", Mm(height)) : n)]) };

    private static object Run(string code, double height)
    {
        var build = ExportTests.Compile(code).GetType("Model")!.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;
        return build.Invoke(null, BindingFlags.OptionalParamBinding, null, [.. build.GetParameters().Select(p => p.Name == "height" ? height : Type.Missing)], null)!;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("x")]
    public async Task The_exported_code_works_the_axis_out_from_the_sketchs_plane_at_any_values(string? part)
    {
        var graph = await OnARamp(part is null ? null : new SketchFrame(part));
        var code = CSharpExport.Export(graph);
        Assert.Contains($"SketchAxis(", code, StringComparison.Ordinal);
        Assert.Contains("public static Axis3D SketchAxis(Frame3D plane, bool vertical)", code, StringComparison.Ordinal);
        // The ramp nearer upright and nearer flat, by either rule of the face's frame: at a slant every time.
        foreach (var tilt in new[] { 30.0, 10.0, 24.0, 6.0 })
        {
            var app = Assert.IsType<PartValue>((await Results(At(graph, tilt)))[graph.Nodes[^1].Id]);
            Assert.Equal(part is null ? AboutVertical : AboutHorizontal, app.Part.Volume, 6);
            var exported = Assert.IsAssignableFrom<Part>(Run(code, tilt));
            Assert.Equal(app.Part.Volume, exported.Volume, 9);
            var (a, b) = (app.Part.Bounds().Value, exported.Bounds().Value);
            Assert.True(Math.Abs(a.Minimum.Y - b.Minimum.Y) < 1e-6 && Math.Abs(a.Maximum.Z - b.Maximum.Z) < 1e-6 && Math.Abs(a.Minimum.X - b.Minimum.X) < 1e-6,
                $"At a height of {tilt} mm: the app's bounds {a.Minimum}–{a.Maximum}, the export's {b.Minimum}–{b.Maximum}");
        }
    }

    [Fact]
    public void A_sketch_the_export_cant_follow_the_plane_of_is_refused_saying_so()
    {
        // A sketch out of a function's call: the app has its plane, the export can't follow it there, and says so, never
        // writing another axis.
        var function = new Function("fn.same", "Same", Schematiq.Collections.SchematiqList.Create(new FunctionInput("profile", ValueKind.Sketch)),
            Body(Node("op.move", ("shape", new Input("profile")), ("by", Vector(0, 0, 0)))));
        var sketch = Sketch(Square);
        var called = Graphs.Node.Create("fn.same", 1, ("profile", Ref(sketch)));
        var graph = Linked(sketch, called, Revolve(Ref(called), null)) with { Functions = Schematiq.Collections.SchematiqList.Create(function) };
        var refused = Assert.Throws<ExportException>(() => CSharpExport.Export(graph));
        Assert.Contains("its axis is the sketch's vertical, and the C# export can't follow its Sketch's plane here", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Placed_on_XZ_the_export_follows_the_plane_too()
    {
        var sketch = Sketch(Square);
        var placed = Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneOf("XZ", 4)));
        var graph = Linked(sketch, placed, Revolve(Ref(placed), null));
        var app = Assert.IsType<PartValue>((await Results(graph))[graph.Nodes[^1].Id]);
        var exported = Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph)));
        Assert.Equal(app.Part.Volume, exported.Volume, 9);
        Assert.Equal(app.Part.Bounds().Value.Minimum.Y, exported.Bounds().Value.Minimum.Y, 6);
    }
}
