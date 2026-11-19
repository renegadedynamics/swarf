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
    public static TheoryData<string> Graphs => new() { "primitives and Booleans", "features and selectors", "placing", "everything named", "picked by number" };

    private static Graph Build(string name)
    {
        switch (name)
        {
            case "primitives and Booleans":
            {
                var tool = Node("part.cylinder", ("radius", Mm(4)), ("height", Mm(40)));
                var ball = Node("part.sphere", ("radius", Mm(9)));
                return Graph.Of(tool, ball, Box(30, 20, 10), Node("op.cut", ("target", Up), ("tool", Ref(tool))),
                                Node("op.join", ("target", Up), ("tool", Ref(ball))), Node("op.intersect", ("target", Up), ("tool", Ref(ball))));
            }

            case "features and selectors":
                return Graph.Of(Box(30, 20, 10),
                    Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(2))),
                    Node("op.chamfer", ("shape", Up), ("edges", Call("select.edges", ("shape", Up), ("steps", Steps(".GroupBy(Axis.Z).First()")))), ("length", Mm(1))),
                    Node("select.faces", ("shape", Up), ("steps", Steps(".Where(GeomType.Plane).GroupBy(Axis.Z).First()"))),
                    Node("op.extrude", ("faces", Up), ("distance", Mm(4))));

            case "placing":
                return Graph.Of(Box(30, 20, 10), Node("op.rotate", ("shape", Up), ("axis", Choice("y")), ("angle", Deg(30))),
                                Node("op.move", ("shape", Up), ("offset", Vector(1.25, -3, 7))));

            case "everything named":
            {
                var width = Node("value.number", ("value", Mm(40))).Named("width");
                var box = Node("part.box", ("length", Ref(width)), ("width", Mm(20)), ("height", Mm(10))).Named("base plate");
                var edges = Node("select.edges", ("shape", Up), ("steps", Steps(".GroupBy(Axis.Z).Last()"))).Named("top edges");
                var fillet = Node("op.fillet", ("shape", Ref(box)), ("edges", Ref(edges)), ("radius", Mm(2))).Named("class");
                return Graph.Of(width, box, edges, fillet);
            }

            case "picked by number":
                return Graph.Of(Box(30, 20, 10),
                    Node("op.chamfer", ("shape", Up), ("edges", Call("select.edges", ("shape", Up), ("steps", Steps(".Numbered(0, 5)")))), ("length", Mm(1))));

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
        var graph = Graph.Of(Box(30, 20, 10), Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(50))));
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
        var e = Assert.Throws<ExportException>(() => CSharpExport.Export(Graph.Of(Node("op.move", ("shape", Ref(later))), later)));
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
