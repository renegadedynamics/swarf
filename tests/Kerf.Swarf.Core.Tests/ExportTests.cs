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
        "a chamfer's face and a hole drilled down",
    };

    private static Graph Build(string name)
    {
        switch (name)
        {
            case "primitives and Booleans":
            {
                var tool = Node("part.cylinder", ("radius", Mm(4)), ("height", Mm(40)));
                var ball = Node("part.sphere", ("radius", Mm(9)));
                return Linked(tool, ball, Box(30, 20, 10), Node("op.cut", ("target", Up), ("tool", Ref(tool))),
                                Node("op.join", ("target", Up), ("tool", Ref(ball))), Node("op.intersect", ("target", Up), ("tool", Ref(ball))));
            }

            case "features and selectors":
                return Linked(Box(30, 20, 10),
                    Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(2))),
                    Node("op.chamfer", ("shape", Up), ("edges", Call("select.edges", ("shape", Up), ("steps", Steps(".GroupBy(Axis.Z).First()")))), ("length", Mm(1))),
                    Node("select.faces", ("shape", Up), ("steps", Steps(".Where(GeomType.Plane).GroupBy(Axis.Z).First()"))),
                    Node("op.extrude", ("faces", Up), ("distance", Mm(4))));

            case "placing":
                return Linked(Box(30, 20, 10), Node("op.rotate", ("shape", Up), ("axis", AxisOf("Y")), ("angle", Deg(30))),
                                Node("op.move", ("shape", Up), ("by", Vector(1.25, -3, 7))));

            case "everything named":
            {
                var width = Node("value.number", ("value", Mm(40))).Named("width");
                var box = Node("part.box", ("length", Ref(width)), ("width", Mm(20)), ("height", Mm(10))).Named("base plate");
                var edges = Node("select.edges", ("shape", Up), ("steps", Steps(".GroupBy(Axis.Z).Last()"))).Named("top edges");
                var fillet = Node("op.fillet", ("shape", Ref(box)), ("edges", Ref(edges)), ("radius", Mm(2))).Named("class");
                return Linked(width, box, edges, fillet);
            }

            case "picked by number":
                return Linked(Box(30, 20, 10),
                    Node("op.chamfer", ("shape", Up), ("edges", Call("select.edges", ("shape", Up), ("steps", Steps(".Numbered(0, 5)")))), ("length", Mm(1))));

            case "planes and axes":
            {
                // D10: mirrored about its own side face, turned about a hole's axis, split by a work plane at a face's
                // centre moved along its normal, and turned about an axis moved through a point: each a helper in the C#.
                var plate = Box(30, 20, 10).Named("plate");
                var hole = Node("part.cylinder", ("radius", Mm(3)), ("height", Mm(30)));
                var placed = Node("op.move", ("shape", Up), ("by", Vector(8, 0, 0)));
                var bored = Node("op.cut", ("target", Ref(plate)), ("tool", Up)).Named("bored");
                var side = Call("select.faces", ("shape", Up), ("steps", Steps(".GroupBy(Axis.X).Last()")));
                var mirrored = Node("op.mirror", ("shape", Up), ("plane", side), ("result", Choice("join")), ("target", Ref(bored)));
                var bore = Call("select.faces", ("shape", Ref(bored)), ("steps", Steps(".Where(GeomType.Cylinder)")));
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
                var ramp = Call("select.faces", ("shape", Up), ("steps", Steps(".Where(GeomType.Plane).GroupBy(ShapeKey.Area).Last()")));
                var disc = Disc(3);
                var placed = Node("sketch.place", ("sketch", Up), ("plane", ramp with { Arguments = ramp.Arguments.SetItem("shape", Ref(wedge)) }));
                return Linked(wedge, disc, placed,
                              Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(2)), ("result", Choice("join")), ("target", Ref(wedge))));
            }

            case "a chamfer's face and a hole drilled down":
            {
                // D10's two knife-edges, as the C# meets them: a slot on a 45° chamfer's face, whose frame is the flat rule's
                // at every size (3.7 mm fell the other way by rounding once), and a turn about a hole drilled downward,
                // whose axis is pointed up as the graph's is.
                var block = Box(30, 20, 10).Named("block");
                var edge = Call("select.edges", ("shape", Up), ("steps", Steps(".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()")));
                var chamfered = Node("op.chamfer", ("shape", Up), ("edges", edge), ("length", Mm(3.7))).Named("chamfered");
                var slope = Call("select.faces", ("shape", Ref(chamfered)), ("steps", Steps(".Where(GeomType.Plane).GroupBy(Axis.X)[^2]")));
                var slot = Rect(6, 2);
                var placed = Node("sketch.place", ("sketch", Up), ("plane", slope));
                var raised = Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(1)), ("result", Choice("join")), ("target", Ref(chamfered))).Named("raised");
                var drill = Node("part.cylinder", ("radius", Mm(2)), ("height", Mm(30)));
                var down = Node("op.rotate", ("shape", Up), ("axis", AxisOf("X")), ("angle", Deg(180)));
                var off = Node("op.move", ("shape", Up), ("by", Vector(-6, 3, 0)));
                var bored = Node("op.cut", ("target", Ref(raised)), ("tool", Up)).Named("bored");
                var bore = Call("select.faces", ("shape", Up), ("steps", Steps(".Where(GeomType.Cylinder)")));
                return Linked(block, chamfered, slot, placed, raised, drill, down, off, bored, Node("op.rotate", ("shape", Up), ("axis", bore), ("angle", Deg(30))));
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
    public async Task A_node_that_fails_in_the_graph_fails_the_same_way_in_the_exported_code()
    {
        // Loud in both: the graph shows Kerf's error; the code throws it at .Value.
        var graph = Linked(Box(30, 20, 10), Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(50))));
        var error = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
        var thrown = Assert.Throws<TargetInvocationException>(() => Run(CSharpExport.Export(graph)));
        Assert.Contains(error.Code, thrown.InnerException!.Message);
    }

    [Fact]
    public void One_node_is_one_statement_named_as_the_node_is()
    {
        var code = CSharpExport.Export(Build("everything named"));
        Assert.Contains("double width = 40.0;", code);
        Assert.Contains("Part basePlate = new Box(width, 20.0, 10.0);", code);
        Assert.Contains("ShapeList<Edge> topEdges = basePlate.Edges().GroupBy(Axis.Z).Last();", code);
        Assert.Contains("Part @class = Fillet(basePlate, topEdges, 2.0).Value;", code);
        Assert.Contains("return @class;", code);
    }

    [Fact]
    public void Unnamed_nodes_are_named_from_their_operations()
    {
        var code = CSharpExport.Export(Build("primitives and Booleans"));
        Assert.Contains("Part cylinder1 = new Cylinder(4.0, 40.0);", code);
        Assert.Contains("Part box1 = new Box(30.0, 20.0, 10.0);", code);
        Assert.Contains("Part cut1 = box1.Subtract(cylinder1).Value;", code);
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
        var assembly = AssemblyLoadContext.Default.LoadFromStream(stream);
        var build = assembly.GetType("Model")!.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;
        // Parameters (C8) take their defaults: the graph's own values.
        return build.Invoke(null, BindingFlags.OptionalParamBinding, null, [.. build.GetParameters().Select(_ => Type.Missing)], null)!;
    }
}
