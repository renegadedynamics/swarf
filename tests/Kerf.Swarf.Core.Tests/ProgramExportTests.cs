using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>The graph as a program, exported (C8, C9): each graph's C# compiles, runs and gives the graph's solid; and
/// each survives the file (C13).</summary>
public sealed class ProgramExportTests
{
    private static Literal Bool(bool b) => new(new BooleanValue(b));
    private static Literal Text(string t) => new(new TextValue(t));

    private static PathReference Path(Argument root, params object[] steps) =>
        new(root, steps.Select(st => st is string name ? (PathStep)new PropertyStep(name) : new IndexStep((int)st)).ToSchematiqList());

    public static TheoryData<string> Graphs => new()
    {
        "an if", "a switch", "a loop of holes", "a list cut all at once", "while", "until", "a function", "a parameter", "is error",
        "objects and lists", "names repeated in objects", "groups used as solids",
    };

    private static Graph Build(string name)
    {
        switch (name)
        {
            case "an if":
            {
                var width = Node("value.number", ("value", Mm(40))).Named("width");
                var wide = Compare(Ref(width), ">", Mm(30));
                var box = Box(30, 20, 10);
                var fillet = Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)));
                var test = Node("flow.if", ("condition", Ref(wide))).WithBlocks(Block.Of("then", fillet), Block.Of("else"));
                return Graph.Of(width, wide, box, test);
            }

            case "a switch":
            {
                var box = Box(30, 20, 10);
                var round = Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)));
                var bevel = Node("op.chamfer", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("length", Mm(2)));
                var pick = Node("flow.switch", ("value", Text("square")))
                    .WithBlocks(Block.Of(Flow.CasePrefix + "round", round), Block.Of(Flow.Default, bevel));
                return Graph.Of(box, pick);
            }

            case "a loop of holes":
            {
                var plate = Node("part.box", ("length", Mm(80)), ("width", Mm(20)), ("height", Mm(5)));
                var loop = Node("flow.for", ("count", Plain(4)));
                var x = Calc(new LoopVariable(loop.Id), "×", Mm(15));
                var minus = Calc(Up, "−", Mm(22.5));
                var offset = Node("value.vector", ("x", Up));
                var hole = Node("part.cylinder", ("radius", Mm(2)), ("height", Mm(20)));
                var placed = Node("op.move", ("shape", Up), ("offset", Ref(offset)));
                var cut = Node("op.cut", ("shape", Ref(loop)), ("tool", Up));
                return Graph.Of(plate, loop.WithBlocks(Block.Of("body", x, minus, offset, hole, placed, cut)));
            }

            case "a list cut all at once":
            {
                var empty = Node("value.list");
                var loop = Node("flow.for", ("count", Plain(3)));
                var x = Calc(new LoopVariable(loop.Id), "×", Mm(10));
                var offset = Node("value.vector", ("x", Up));
                var hole = Node("part.cylinder", ("radius", Mm(1)), ("height", Mm(20)));
                var placed = Node("op.move", ("shape", Up), ("offset", Ref(offset)));
                var push = Node("list.push", ("list", Ref(loop)), ("item", Up));
                var plate = Node("part.box", ("length", Mm(60)), ("width", Mm(20)), ("height", Mm(5)));
                var cut = Node("op.cut-all", ("shape", Up), ("tools", Ref(loop)));
                return Graph.Of(empty, loop.WithBlocks(Block.Of("body", x, offset, hole, placed, push)), plate, cut);
            }

            case "while" or "until":
            {
                // Grow a box's length by doubling until it is at least 100 mm, then make a box that long.
                var start = Node("value.number", ("value", Mm(5)));
                var loop = Node(name == "while" ? "flow.while" : "flow.until", ("limit", Plain(50)));
                var test = Compare(Up, name == "while" ? "<" : "≥", Mm(100));
                var doubled = Calc(Up, "×", Plain(2));
                loop = loop.WithBlocks(Block.Of("condition", test), Block.Of("body", doubled));
                var box = Node("part.box", ("length", Up), ("width", Mm(10)), ("height", Mm(10)));
                return Graph.Of(start, loop, box);
            }

            case "a function":
            {
                var hole = Node("part.cylinder", ("radius", new Input("radius")), ("height", Mm(30)));
                var cut = Node("op.cut", ("shape", new Input("shape")), ("tool", Up));
                var function = new Function("fn.hole", "Hole",
                    SchematiqList.Create(new FunctionInput("shape", ValueKind.Part), new FunctionInput("radius", ValueKind.Number, Dimension.Length, new NumberValue(3, Dimension.Length))),
                    SchematiqList.Create(hole, cut));
                var box = Box(30, 20, 10);
                var first = Kerf.Swarf.Core.Graphs.Node.Create("fn.hole", 1, ("shape", Up), ("radius", Mm(2)));
                var second = Kerf.Swarf.Core.Graphs.Node.Create("fn.hole", 1, ("shape", Up));
                return Graph.Of(box, first, second) with { Functions = SchematiqList.Create(function) };
            }

            case "a parameter":
            {
                var width = Node("value.number", ("value", Mm(35))).Named("width") with { IsParameter = true };
                return Graph.Of(width, Node("part.box", ("length", Ref(width)), ("width", Mm(20)), ("height", Mm(10))));
            }

            case "is error":
            {
                var box = Box(30, 20, 10).Named("block");
                var fillet = Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(50)));
                var failed = Node("value.is-error", ("value", Up));
                var smaller = Node("op.fillet", ("shape", Ref(box)), ("edges", TopOf("select.edges", Ref(box))), ("radius", Mm(2)));
                var keep = Node("op.move", ("shape", Ref(fillet)), ("offset", Vector(0, 0, 0)));
                return Graph.Of(box, fillet, failed, Node("flow.if", ("condition", Up)).WithBlocks(Block.Of("then", smaller), Block.Of("else", keep)));
            }

            case "objects and lists":
            {
                var plate = Node("value.object").Named("plate").WithBlocks(Block.Of("nodes",
                    Node("value.number", ("value", Mm(40))).Named("length"), Node("value.number", ("value", Mm(6))).Named("thickness")));
                var radii = Node("value.list").Named("radii").WithBlocks(Block.Of("items",
                    Node("value.number", ("value", Mm(2))), Node("value.number", ("value", Mm(3)))));
                var design = Node("value.object").Named("design").WithBlocks(Block.Of("nodes", plate, radii));
                var box = Node("part.box", ("length", Path(Ref(design), "plate", "length")), ("width", Mm(20)), ("height", Path(Ref(design), "plate", "thickness")));
                var hole = Node("part.cylinder", ("radius", Path(Ref(design), "radii", 1)), ("height", Mm(20)));
                return Graph.Of(design, box, hole, Node("op.cut", ("shape", Ref(box)), ("tool", Up)));
            }

            case "names repeated in objects":
            {
                // A base and a lid, each with a node called body (C7, scoped names): two locals in C#, body and lidBody.
                var base1 = Node("value.object").Named("base").WithBlocks(Block.Of("nodes", Box(40, 40, 10).Named("body")));
                var lidBody = Box(20, 20, 10).Named("body");
                var lid = Node("value.object").Named("lid").WithBlocks(Block.Of("nodes", lidBody,
                    Node("op.move", ("shape", Ref(lidBody)), ("offset", Vector(0, 0, 10))).Named("raised")));
                return Graph.Of(base1, lid, Node("op.union", ("shape", Path(Ref(base1), "body")), ("tool", Path(Ref(lid), "raised"))));
            }

            case "groups used as solids":
            {
                // A group's shape is its last node that makes one (owner, 18 November 2026): the base, by name, and the
                // lid, as the node above, each its finished part; the lid's last node, a number, isn't its shape.
                var base1 = Node("value.object").Named("base").WithBlocks(Block.Of("nodes", Box(40, 40, 10).Named("body")));
                var lid = Node("value.object").Named("lid").WithBlocks(Block.Of("nodes", Box(20, 20, 10),
                    Node("op.move", ("shape", Up), ("offset", Vector(0, 0, 10))), Node("value.number", ("value", Mm(2))).Named("wall")));
                return Graph.Of(base1, lid, Node("op.union", ("shape", Up), ("tool", Ref(base1))));
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(name));
        }
    }

    [Theory]
    [MemberData(nameof(Graphs))]
    public async Task The_exported_program_compiles_and_gives_the_graphs_solid(string name)
    {
        var graph = Build(name);
        var expected = Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
        var code = CSharpExport.Export(graph);
        object actual;
        try
        {
            actual = ExportTests.Run(code);
        }
        catch (Exception e) when (e is not Xunit.Sdk.XunitException)
        {
            throw new Xunit.Sdk.XunitException($"{name}: the exported code threw {e}\n{code}");
        }

        var part = Assert.IsAssignableFrom<Part>(actual);
        Assert.True(Math.Abs(expected.Part.Volume - part.Volume) < 1e-6 * Math.Max(1, expected.Part.Volume), $"{name}: {expected.Part.Volume} vs {part.Volume}\n{code}");
    }

    [Theory]
    [MemberData(nameof(Graphs))]
    public void A_program_survives_the_file(string name)
    {
        var graph = Build(name);
        var json = GraphFile.Write(graph);
        var read = GraphFile.Read(json);
        Assert.Equal(json, GraphFile.Write(read));
        Assert.Equal(graph.AllNodes().Select(r => r.Id), read.AllNodes().Select(r => r.Id));
        Assert.Equal(graph.Functions.Count, read.Functions.Count);
    }

    [Fact]
    public void Control_flow_reads_as_CSharp_does()
    {
        var code = CSharpExport.Export(Build("a loop of holes"));
        Assert.Contains("Part forOf", code.Replace("repeat1", "forOf")); // the loop's running variable, declared from the node above
        Assert.Contains("for (var i = 0; i < 4.0; i++)", code);
        var parameter = CSharpExport.Export(Build("a parameter"));
        Assert.Contains("public static Part Build(double width = 35.0)", parameter);
        var function = CSharpExport.Export(Build("a function"));
        Assert.Contains("public static Part Hole(Part shape, double radius = 3.0)", function);
    }
}
