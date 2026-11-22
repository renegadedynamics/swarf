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
        new(root, steps.Select(st => st is string name ? (PathStep)new NameStep(name) : new IndexStep((int)st)).ToSchematiqList());

    public static TheoryData<string> Graphs => new()
    {
        "an if", "a switch", "a loop of holes", "a list cut all at once", "while", "until", "a function", "a parameter", "is error",
        "groups and lists", "names repeated in groups", "groups used as solids", "a list given to a function, taken by place",
        "a group given to a function, taken by name",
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
                var fillet = Node("op.fillet", ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)));
                var test = Node("flow.if", ("condition", Ref(wide))).WithBlocks(Block.Of("then", fillet), Block.Of("else"));
                return Linked(width, wide, box, test);
            }

            case "a switch":
            {
                var box = Box(30, 20, 10);
                var round = Node("op.fillet", ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)));
                var bevel = Node("op.chamfer", ("edges", TopOf("select.edges", Up)), ("length", Mm(2)));
                var pick = Node("flow.switch", ("value", Text("square")))
                    .WithBlocks(Block.Of(Flow.CasePrefix + "round", round), Block.Of(Flow.Default, bevel));
                return Linked(box, pick);
            }

            case "a loop of holes":
            {
                var plate = Node("part.box", ("length", Mm(80)), ("width", Mm(20)), ("height", Mm(5)));
                var loop = Node("flow.repeat", ("count", Plain(4)));
                var x = Calc(new LoopVariable(loop.Id), "×", Mm(15));
                var minus = Calc(Up, "−", Mm(22.5));
                var vector = Node("value.vector", ("x", Up));
                var hole = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(20)), ("align", Choice("centre")));
                var placed = Node("op.move", ("shape", Up), ("by", Ref(vector)));
                var cut = Node("op.cut", ("target", Ref(loop)), ("tool", Up));
                return Linked(plate, loop.WithBlocks(Block.Of("body", x, minus, vector, hole, placed, cut)));
            }

            case "a list cut all at once":
            {
                var empty = Node("value.list");
                var loop = Node("flow.repeat", ("count", Plain(3)));
                var x = Calc(new LoopVariable(loop.Id), "×", Mm(10));
                var vector = Node("value.vector", ("x", Up));
                var hole = Node("part.cylinder", ("diameter", Mm(2)), ("height", Mm(20)), ("align", Choice("centre")));
                var placed = Node("op.move", ("shape", Up), ("by", Ref(vector)));
                var push = Node("list.push", ("list", Ref(loop)), ("item", Up));
                var plate = Node("part.box", ("length", Mm(60)), ("width", Mm(20)), ("height", Mm(5)));
                var cut = Node("op.cut", ("target", Up), ("tool", Ref(loop)));
                return Linked(empty, loop.WithBlocks(Block.Of("body", x, vector, hole, placed, push)), plate, cut);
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
                return Linked(start, loop, box);
            }

            case "a function":
            {
                var hole = Node("part.cylinder", ("diameter", new Input("diameter")), ("height", Mm(30)), ("align", Choice("centre")));
                var cut = Node("op.cut", ("target", new Input("shape")), ("tool", Up));
                var function = new Function("fn.hole", "Hole",
                    SchematiqList.Create(new FunctionInput("shape", ValueKind.Part), new FunctionInput("diameter", ValueKind.Number, Dimension.Length, new Literal(new NumberValue(6, Dimension.Length)))),
                    Body(hole, cut));
                var box = Box(30, 20, 10);
                var first = Kerf.Swarf.Core.Graphs.Node.Create("fn.hole", 1, ("shape", Up), ("diameter", Mm(4)));
                var second = Kerf.Swarf.Core.Graphs.Node.Create("fn.hole", 1, ("shape", Up));
                return Linked(box, first, second) with { Functions = SchematiqList.Create(function) };
            }

            case "a parameter":
            {
                var width = Node("value.number", ("value", Mm(35))).Named("width") with { IsParameter = true };
                return Linked(width, Node("part.box", ("length", Ref(width)), ("width", Mm(20)), ("height", Mm(10))));
            }

            case "is error":
            {
                var box = Box(30, 20, 10).Named("block");
                var fillet = Node("op.fillet", ("edges", TopOf("select.edges", Up)), ("radius", Mm(50)));
                var failed = Node("value.is-error", ("value", Up));
                var smaller = Node("op.fillet", ("edges", TopOf("select.edges", Ref(box))), ("radius", Mm(2)));
                var keep = Node("op.move", ("shape", Ref(fillet)), ("by", Vector(0, 0, 0)));
                return Linked(box, fillet, failed, Node("flow.if", ("condition", Up)).WithBlocks(Block.Of("then", smaller), Block.Of("else", keep)));
            }

            case "groups and lists":
            {
                var plate = Node("value.group").Named("plate").WithBlocks(Block.Of("nodes",
                    Node("value.number", ("value", Mm(40))).Named("length"), Node("value.number", ("value", Mm(6))).Named("thickness")));
                var radii = Node("value.list").Named("radii").WithBlocks(Block.Of("items",
                    Node("value.number", ("value", Mm(2))), Node("value.number", ("value", Mm(3)))));
                var design = Node("value.group").Named("design").WithBlocks(Block.Of("nodes", plate, radii));
                var box = Node("part.box", ("length", Path(Ref(design), "plate", "length")), ("width", Mm(20)), ("height", Path(Ref(design), "plate", "thickness")));
                var hole = Node("part.cylinder", ("diameter", Path(Ref(design), "radii", 1)), ("height", Mm(20)), ("align", Choice("centre")));
                return Linked(design, box, hole, Node("op.cut", ("target", Ref(box)), ("tool", Up)));
            }

            case "names repeated in groups":
            {
                // A base and a lid, each with a node called body (C7, scoped names): two locals in C#, body and lidBody.
                var base1 = Node("value.group").Named("base").WithBlocks(Block.Of("nodes", Box(40, 40, 10).Named("body")));
                var lidBody = Box(20, 20, 10).Named("body");
                var lid = Node("value.group").Named("lid").WithBlocks(Block.Of("nodes", lidBody,
                    Node("op.move", ("shape", Ref(lidBody)), ("by", Vector(0, 0, 10))).Named("raised")));
                return Linked(base1, lid, Node("op.join", ("target", Path(Ref(base1), "body")), ("tool", Path(Ref(lid), "raised"))));
            }

            case "groups used as solids":
            {
                // A group's shape is its last node that makes one (owner, 18 November 2026): the base, by name, and the
                // lid, as the node before the join, each its finished part; the lid's last node, a number, isn't its shape.
                var base1 = Node("value.group").Named("base").WithBlocks(Block.Of("nodes", Box(40, 40, 10).Named("body")));
                var lid = Node("value.group").Named("lid").WithBlocks(Block.Of("nodes", Box(20, 20, 10),
                    Node("op.move", ("shape", Up), ("by", Vector(0, 0, 10))), Node("value.number", ("value", Mm(2))).Named("wall")));
                return Linked(base1, lid, Node("op.join", ("target", Up), ("tool", Ref(base1))));
            }

            case "a list given to a function, taken by place":
            case "a group given to a function, taken by name":
            {
                // The review's case: a list given whole to a function whose body takes input[1] (and a solid from it), with
                // nothing off; and a group's member likewise. Its C# must be typed, never bound only where it runs.
                var listed = name.StartsWith("a list", StringComparison.Ordinal);
                var sizes = listed
                    ? Node("value.list").Named("sizes").WithBlocks(Block.Of("items", Node("value.number", ("value", Mm(10))), Node("value.number", ("value", Mm(25)))))
                    : Node("value.group").Named("sizes").WithBlocks(Block.Of("nodes", Node("value.number", ("value", Mm(10))).Named("small"),
                        Node("value.number", ("value", Mm(25))).Named("large")));
                var parts = Node("value.list").Named("parts").WithBlocks(Block.Of("items", Box(10, 10, 10), Box(20, 5, 5)));
                var length = Node("part.box", ("length", listed ? Path(new Input("sizes"), 1) : Path(new Input("sizes"), "large")), ("width", Mm(10)), ("height", Mm(10)));
                var moved = Node("op.move", ("shape", Path(new Input("parts"), 1)), ("by", Vector(0, 0, 5)));
                var turned = Node("op.rotate", ("shape", Path(new Input("parts"), 0)), ("angle", Deg(30)));
                var joined = Node("op.join", ("target", Ref(length)), ("tool", Ref(moved)));
                var both = Node("op.join", ("target", Up), ("tool", Ref(turned)));
                var function = new Function("fn.bar", "Bar",
                    SchematiqList.Create(new FunctionInput("sizes", listed ? ValueKind.List : ValueKind.Group), new FunctionInput("parts", ValueKind.List)),
                    Body(length, moved, turned, joined, both));
                var call = Kerf.Swarf.Core.Graphs.Node.Create("fn.bar", 1, ("sizes", Ref(sizes)), ("parts", Ref(parts)));
                return Linked(sizes, parts, call) with { Functions = SchematiqList.Create(function) };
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
        Assert.Contains("Part forOf = box1;", code.Replace("repeat1", "forOf")); // the loop's running variable, starting as its From
        Assert.Contains("for (var i = 0; i < 4.0; i++)", code);
        var parameter = CSharpExport.Export(Build("a parameter"));
        Assert.Contains("public static Part Build(double width = 35.0)", parameter);
        var function = CSharpExport.Export(Build("a function"));
        Assert.Contains("public static Part Hole(Part shape, double diameter = 6.0)", function);
    }
}
