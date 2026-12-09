using System.Reflection;
using System.Runtime.Loader;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// C# export (C9): the code compiles, and running it gives the graph's result, to the last digit. Each graph is
/// exported, compiled in memory with Roslyn against the same Kerf.Modeling, run, and compared with the evaluator.
/// </summary>
public sealed class ExportTests
{
    public static TheoryData<string> Graphs => new()
    {
        "primitives and Booleans", "features and selectors", "placing", "everything named", "picked by number", "planes and axes", "a sketch on a tilted face",
        "a chamfer's face and a hole drilled down", "a sketch drawn on a face, held to its origin", "an empty sketch and text on planes",
        "a hole held to the plate's edges", "a ring held round a boss's rim",
        "a boss up to a slanted face", "a pocket up to a face", "a cut through, tapered", "faces cut through", "a tapered boss, symmetric",
        "a chamfer of two lengths", "a chamfer of a length and an angle", "a solid scaled about a point", "a sketch scaled and extruded",
    };

    private static Graph Build(string name)
    {
        switch (name)
        {
            case "primitives and Booleans":
            {
                var tool = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(40)), ("align", Choice("centre")));
                var ball = Node("part.sphere", ("diameter", Mm(18)));
                return Linked(tool, ball, Box(30, 20, 10), Node("op.cut", ("target", Up), ("tool", Ref(tool))),
                                Node("op.join", ("target", Up), ("tool", Ref(ball))), Node("op.intersect", ("target", Up), ("tool", Ref(ball))));
            }

            case "features and selectors":
                return Linked(Box(30, 20, 10),
                    Node("op.fillet", ("edges", TopOf("select.edges", Up)), ("radius", Mm(2))),
                    Node("op.chamfer", ("edges", Select("select.edges", Up, ".GroupBy(Axis.Z).First()")), ("length", Mm(1))),
                    Node("select.faces", ("select", Select("select.faces", Up, ".Where(GeomType.Plane).GroupBy(Axis.Z).First()"))),
                    Node("op.extrude", ("profile", Up), ("distance", Mm(4))));

            case "placing":
                return Linked(Box(30, 20, 10), Node("op.rotate", ("shape", Up), ("axis", AxisOf("Y")), ("angle", Deg(30))),
                                Node("op.move", ("shape", Up), ("by", Vector(1.25, -3, 7))));

            case "everything named":
            {
                var width = Node("value.number", ("value", Mm(40))).Named("width");
                var box = Node("part.box", ("length", Ref(width)), ("width", Mm(20)), ("height", Mm(10))).Named("base plate");
                var edges = Node("select.edges", ("select", Select("select.edges", Up, ".GroupBy(Axis.Z).Last()"))).Named("top edges");
                var fillet = Node("op.fillet", ("edges", Ref(edges)), ("radius", Mm(2))).Named("class");
                return Linked(width, box, edges, fillet);
            }

            case "picked by number":
                return Linked(Box(30, 20, 10),
                    Node("op.chamfer", ("edges", Select("select.edges", Up, ".Numbered(0, 5)")), ("length", Mm(1))));

            case "planes and axes":
            {
                // D10: mirrored about its own side face, turned about a hole's axis, split by a work plane at a face's
                // centre moved along its normal, and turned about an axis moved through a point: each a helper in the C#.
                var plate = Box(30, 20, 10).Named("plate");
                var hole = Node("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30)), ("align", Choice("centre")));
                var placed = Node("op.move", ("shape", Up), ("by", Vector(8, 0, 0)));
                var bored = Node("op.cut", ("target", Ref(plate)), ("tool", Up)).Named("bored");
                var side = Select("select.faces", Up, ".GroupBy(Axis.X).Last()");
                var mirrored = Node("op.mirror", ("shape", Up), ("plane", side), ("result", Choice("join")), ("target", Ref(bored)));
                var bore = Select("select.faces", Ref(bored), ".Where(GeomType.Cylinder)");
                var turned = Node("op.rotate", ("shape", Up), ("axis", bore), ("angle", Deg(90)));
                var work = Node("plane.of-face", ("face", TopOf("select.faces", Ref(bored))), ("origin", Choice("centre"))).Named("work");
                var lower = Node("plane.offset", ("plane", Ref(work)), ("distance", Mm(-3))).Named("lower");
                var split = Node("op.split", ("shape", Ref(turned)), ("plane", Ref(lower)), ("keep", Choice("bottom")));
                var pivot = Node("axis.through", ("axis", AxisOf("Z")), ("point", Vector(40, 0, 0)));
                return Linked(plate, hole, placed, bored, mirrored, turned, work, lower, split, pivot,
                              Node("op.rotate", ("shape", Ref(split)), ("axis", Ref(pivot)), ("angle", Deg(45))));
            }

            case "a sketch on a tilted face":
            {
                // A wedge's ramp, nearer upright than flat: the sketch lands by the frame's second rule, as the C# does.
                var wedge = Node("part.wedge", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(30)));
                var ramp = Select("select.faces", Up, ".Where(GeomType.Plane).GroupBy(ShapeKey.Area).Last()");
                var disc = Disc(3);
                var placed = Node("sketch.place", ("sketch", Up), ("plane", ramp with { Of = Ref(wedge) }));
                return Linked(wedge, disc, placed,
                              Node("op.extrude", ("profile", Up), ("distance", Mm(2)), ("result", Choice("join")), ("target", Ref(wedge))));
            }

            case "a chamfer's face and a hole drilled down":
            {
                // D10's two knife-edges, as the C# meets them: a slot on a 45° chamfer's face, whose frame is the flat rule's
                // at every size (3.7 mm fell the other way by rounding once), and a turn about a hole drilled downward,
                // whose axis is pointed up as the graph's is.
                var block = Box(30, 20, 10).Named("block");
                var edge = Select("select.edges", Up, ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()");
                var chamfered = Node("op.chamfer", ("edges", edge), ("length", Mm(3.7))).Named("chamfered");
                var slope = Select("select.faces", Ref(chamfered), ".Where(GeomType.Plane).GroupBy(Axis.X)[^2]");
                var slot = Rect(6, 2);
                var placed = Node("sketch.place", ("sketch", Up), ("plane", slope));
                var raised = Node("op.extrude", ("profile", Up), ("distance", Mm(1)), ("result", Choice("join")), ("target", Ref(chamfered))).Named("raised");
                var drill = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(30)), ("align", Choice("centre")));
                var down = Node("op.rotate", ("shape", Up), ("axis", AxisOf("X")), ("angle", Deg(180)));
                var off = Node("op.move", ("shape", Up), ("by", Vector(-6, 3, 0)));
                var bored = Node("op.cut", ("target", Ref(raised)), ("tool", Up)).Named("bored");
                var bore = Select("select.faces", Up, ".Where(GeomType.Cylinder)");
                return Linked(block, chamfered, slot, placed, raised, drill, down, off, bored, Node("op.rotate", ("shape", Up), ("axis", bore), ("angle", Deg(30))));
            }

            case "a sketch drawn on a face, held to its origin":
            {
                // D11: the sketch's plane is the wedge's ramp, by the face's frame, and its circle is held to the sketch's own
                // origin by name; the C# draws it in its XY with the origin as Kerf's reference point, and puts it on the
                // face's frame.
                var wedge = Node("part.wedge", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(30)));
                var ramp = Select("select.faces", Up, ".Where(GeomType.Plane).GroupBy(ShapeKey.Area).Last()");
                var disc = Sketch("circle c (1, 2) 3\ncoincident c.center origin\nradius c = 3 mm").WithArgument("plane", ramp with { Of = Ref(wedge) });
                return Linked(wedge, disc,
                              Node("op.extrude", ("profile", Up), ("distance", Mm(2)), ("result", Choice("join")), ("target", Ref(wedge))));
            }

            case "an empty sketch and text on planes":
            {
                // An empty sketch on XZ moved along its normal (nothing drawn: an empty sketch), and Text on a box's top face.
                var box = Box(40, 20, 10).Named("box");
                var empty = Node(Operations.Flow.Sketch, ("plane", PlaneOf("XZ", 5))).WithBlocks(Block.Of(Sketching.SketchNodes.Nodes));
                var text = Node("sketch.text", ("text", new Literal(new TextValue("F11"))), ("size", Mm(6)), ("plane", TopOf("select.faces", Ref(box))));
                return Linked(box, empty, text,
                              Node("op.extrude", ("profile", Up), ("distance", Mm(1)), ("result", Choice("join")), ("target", Ref(box))));
            }

            case "a sketch's point used outside it":
            {
                // D11, decision a of F11's review: a sketch's point read from outside it is where it is in the model. A pin
                // moved by the centre of a circle drawn on the box's front face lands on that face, and cuts a hole there.
                var box = Box(40, 20, 30).Named("box");
                var marks = Sketch("circle c (6, 9) 2\nfix c.center\nradius c = 2 mm").WithArgument("plane", Select("select.faces", Ref(box), ".GroupBy(Axis.Y).First()")).Named("marks");
                var pin = Node("part.sphere", ("diameter", Mm(8)), ("align", Choice("centre")));
                var placed = Node("op.move", ("shape", Up), ("by", new PathReference(Ref(marks), Schematiq.Collections.SchematiqList.Create<PathStep>(new NameStep("c"), new NameStep("center")))));
                return Linked(box, marks, pin, placed, Node("op.cut", ("target", Ref(box)), ("tool", Up)));
            }

            case "a hole held to the plate's edges":
            {
                // F11b: a sketch on the plate's top face, its hole 10 mm in from the plate's left and front edges, each a
                // reference projected by Kerf's Project in the sketch's own coordinates; the hole cut through.
                var plate = Node("part.box", ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(10))).Named("plate");
                var sketch = Node(Operations.Flow.Sketch, ("plane", TopOf("select.faces", Ref(plate)))).WithBlocks(Block.Of(Sketching.SketchNodes.Nodes));
                sketch = Sketching.ModelEdges.Add(sketch, Select("select.edges", Ref(plate), ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"), "left").Sketch;
                sketch = Sketching.ModelEdges.Add(sketch, Select("select.edges", Ref(plate), ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()"), "front").Sketch;
                sketch = Sketching.SketchNodes.Add(sketch, ["circle hole (-18, -12) 3", "distance hole.center left = 10 mm", "distance hole.center front = 10 mm",
                                                           "radius hole = 3 mm"]).Sketch!.Named("holes");
                return Linked(plate, sketch, Node("op.extrude", ("profile", Up), ("distance", Mm(30)), ("extent", Choice("symmetric")),
                                                  ("result", Choice("cut")), ("target", Ref(plate))));
            }

            case "a ring held round a boss's rim":
            {
                // On XY written in: the edge as it is, its rim a circle about the boss's axis, the ring concentric with it.
                var boss = Node("part.cylinder", ("diameter", Mm(12)), ("height", Mm(20)));
                var moved = Node("op.move", ("shape", Ref(boss)), ("by", Vector(5, 3, 0))).Named("boss");
                var sketch = Node(Operations.Flow.Sketch).WithBlocks(Block.Of(Sketching.SketchNodes.Nodes));
                sketch = Sketching.ModelEdges.Add(sketch, Select("select.edges", Ref(moved), ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()"), "rim").Sketch;
                sketch = Sketching.SketchNodes.Add(sketch, ["circle ring (4, 4) 9", "concentric ring rim", "diameter ring = 20 mm"]).Sketch!;
                return Linked(boss, moved, sketch, Node("op.extrude", ("profile", Up), ("distance", Mm(2))));
            }

            // How far an Extrude goes, and its taper (phase 3's feature depth), at values other than the kept files'.
            case "a boss up to a slanted face":
            {
                var box = Box(50, 50, 3);
                var tilted = Node("op.rotate", ("shape", Ref(box)), ("axis", AxisOf("Y")), ("angle", Deg(25)));
                var slab = Node("op.move", ("shape", Ref(tilted)), ("by", Vector(2, 1, 24)));
                var square = Rect(12, 8);
                return Linked(box, tilted, slab, square, Node("op.extrude", ("profile", Ref(square)), ("extent", Choice("up-to-face")),
                    ("face", Select("select.faces", Ref(slab), ".Near(0, 0, 10)")), ("result", Choice("join")), ("target", Ref(slab))));
            }

            case "a pocket up to a face":
            {
                var block = Box(40, 30, 16).Named("block");
                var square = Rect(10, 6).WithArgument("plane", PlaneOf("XY", 8));
                return Linked(block, square, Node("op.extrude", ("profile", Ref(square)), ("extent", Choice("up-to-face")),
                    ("face", Select("select.faces", Ref(block), ".GroupBy(Axis.Z).First()")), ("result", Choice("cut")), ("target", Ref(block))));
            }

            case "a cut through, tapered":
            {
                var block = Box(40, 30, 16).Named("block");
                var disc = Disc(6).WithArgument("plane", PlaneOf("XY", 8));
                return Linked(block, disc, Node("op.extrude", ("profile", Ref(disc)), ("extent", Choice("through")), ("taper", Deg(4)),
                    ("result", Choice("cut")), ("target", Ref(block))));
            }

            case "faces cut through":
            {
                var block = Box(40, 30, 16).Named("block");
                var pin = Node("part.box", ("length", Mm(6)), ("width", Mm(6)), ("height", Mm(30)), ("align", Choice("centre")));
                var top = Node("select.faces", ("select", Select("select.faces", Ref(pin), ".GroupBy(Axis.Z).Last()")));
                return Linked(block, pin, top, Node("op.extrude", ("profile", Ref(top)), ("extent", Choice("through")),
                    ("result", Choice("cut")), ("target", Ref(block))));
            }

            case "a tapered boss, symmetric":
            {
                var square = Rect(20, 14);
                return Linked(square, Node("op.extrude", ("profile", Ref(square)), ("distance", Mm(12)), ("extent", Choice("symmetric")), ("taper", Deg(-6))));
            }

            // A Chamfer's two lengths and Scale (phase 3's feature depth), at values other than the kept files'.
            case "a chamfer of two lengths":
            {
                var block = Box(30, 24, 12);
                return Linked(block, Node("op.chamfer", ("edges", Select("select.edges", Ref(block), ".GroupBy(Axis.Z).Last()")), ("kind", Choice("two-lengths")),
                    ("length", Mm(1.5)), ("second", Mm(3.5)), ("face", Select("select.faces", Ref(block), ".GroupBy(Axis.Z).Last()"))));
            }

            case "a chamfer of a length and an angle":
            {
                var block = Box(30, 24, 12);
                return Linked(block, Node("op.chamfer", ("edges", Select("select.edges", Ref(block), ".GroupBy(Axis.X).First()")), ("kind", Choice("angle")),
                    ("length", Mm(2)), ("angle", Deg(35)), ("face", Select("select.faces", Ref(block), ".GroupBy(Axis.X).First()"))));
            }

            case "a solid scaled about a point":
            {
                var block = Box(30, 24, 12);
                var pin = Node("part.cylinder", ("diameter", Mm(5)), ("height", Mm(30)), ("align", Choice("centre")));
                var drilled = Node("op.cut", ("target", Ref(block)), ("tool", Ref(pin)));
                return Linked(block, pin, drilled, Node("op.scale", ("shape", Ref(drilled)), ("factor", Plain(1.75)), ("about", Vector(-15, -12, -6))));
            }

            case "a sketch scaled and extruded":
            {
                var square = Rect(10, 6).WithArgument("plane", PlaneOf("XY", 3));
                var scaled = Node("op.scale", ("shape", Ref(square)), ("factor", Plain(0.6)), ("about", Vector(2, 1, 0)));
                return Linked(square, scaled, Node("op.extrude", ("profile", Ref(scaled)), ("distance", Mm(4))));
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(name));
        }
    }

    [Theory]
    [MemberData(nameof(Graphs))]
    public async Task The_exported_code_compiles_and_gives_the_graphs_result(string name)
    {
        var graph = Build(name);
        var expected = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
        var code = CSharpExport.Export(graph);
        var actual = Run(code);

        switch (expected)
        {
            case PartValue p:
                var part = Assert.IsAssignableFrom<Part>(actual);
                Assert.Equal(p.Part.Volume, part.Volume);
                Assert.Equal(p.Part.Faces().Count, part.Faces().Count);
                break;
            default:
                throw new Xunit.Sdk.XunitException($"{name}: the graph's result is {expected}, which this test doesn't compare.\n{code}");
        }
    }

    [Fact]
    public void A_sketchs_named_value_used_outside_it_is_refused_saying_so()
    {
        // The graph gives it, put on the sketch's plane (D11); the C# has no way to yet, and says so rather than writing code
        // that fails where it runs.
        var refused = Assert.Throws<ExportException>(() => CSharpExport.Export(Build("a sketch's point used outside it")));
        Assert.Contains("one of a sketch's named values (.c.center)", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_node_that_fails_in_the_graph_fails_the_same_way_in_the_exported_code()
    {
        // Loud in both: the graph shows Kerf's error; the code throws it at .Value.
        var graph = Linked(Box(30, 20, 10), Node("op.fillet", ("edges", TopOf("select.edges", Up)), ("radius", Mm(50))));
        var error = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
        var thrown = Assert.Throws<TargetInvocationException>(() => Run(CSharpExport.Export(graph)));
        Assert.Contains(error.Code, thrown.InnerException!.Message);
    }

    [Fact]
    public void One_node_is_one_statement_named_as_the_node_is()
    {
        var code = CSharpExport.Export(Build("everything named"));
        Assert.Contains("double width = 40.0;", code);
        Assert.Contains("Part basePlate = new Box(Checks.Number(width, \"Length\", moreThan: 0, unit: \" mm\"), 20.0, 10.0, align: new Alignment(Align.Center, Align.Center, Align.Minimum));", code);
        // It remembers nothing, so it warns as it runs, as Swarf does (C9): Kerf's call is inside that.
        Assert.Contains("ShapeList<Edge> topEdges = Instance.NothingRemembered(basePlate.Edges().GroupBy(Axis3D.ZAxis).Last(), \"edges\");", code);
        Assert.Contains("Part @class = Warned.Kept(Fillet(basePlate, topEdges, 2.0)).Value;", code);
        Assert.Contains("return @class;", code);
    }

    [Fact]
    public void Unnamed_nodes_are_named_from_their_operations()
    {
        var code = CSharpExport.Export(Build("primitives and Booleans"));
        Assert.Contains("Part cylinder1 = new Cylinder(4.0, 40.0, align: new Alignment(Align.Center, Align.Center, Align.Center));", code);
        Assert.Contains("Part box1 = new Box(30.0, 20.0, 10.0, align: new Alignment(Align.Center, Align.Center, Align.Center));", code);
        Assert.Contains("Part cut1 = Booleans.Cut(box1, cylinder1);", code);
    }

    [Theory]
    [InlineData("top edges", "topEdges")]
    [InlineData("Width", "width")]
    [InlineData("2nd hole", "_2ndHole")]
    [InlineData("class", "@class")]
    [InlineData("--", "node")]
    public void A_name_becomes_a_CSharp_identifier(string name, string identifier) =>
        Assert.Equal(identifier, CSharpExport.Identifier(name, "node"));

    [Fact]
    public void A_graph_that_cant_be_exported_says_why()
    {
        var later = Box(1, 1, 1);
        var e = Assert.Throws<ExportException>(() => CSharpExport.Export(Linked(Node("op.move", ("shape", Ref(later))), later)));
        Assert.Contains("isn't above it", e.Message);
        Assert.Throws<ExportException>(() => CSharpExport.Export(Graph.Empty));
    }

    /// <summary>Compiles exported code against this process's assemblies (Kerf.Modeling among them) and runs Build().</summary>
    internal static object Run(string code)
    {
        var build = Compile(code).GetType("Model")!.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;
        // Parameters (C8) take their defaults: the graph's own values.
        return build.Invoke(null, BindingFlags.OptionalParamBinding, null, [.. build.GetParameters().Select(_ => Type.Missing)], null)!;
    }

    /// <summary>Compiles exported code against this process's assemblies (Kerf.Modeling among them), loaded.</summary>
    internal static System.Reflection.Assembly Compile(string code)
    {
        var tree = CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.Latest));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create($"Exported{Guid.NewGuid():N}", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var stream = new MemoryStream();
        var emitted = compilation.Emit(stream);
        if (!emitted.Success)
        {
            var errors = string.Join("\n", emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
            throw new Xunit.Sdk.XunitException($"The exported code doesn't compile:\n{errors}\n\n{code}");
        }

        stream.Position = 0;
        return AssemblyLoadContext.Default.LoadFromStream(stream);
    }
}
