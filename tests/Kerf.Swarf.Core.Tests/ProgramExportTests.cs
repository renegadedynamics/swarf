using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>The sheet as a program, exported (C8, C9): each sheet's C# compiles, runs and gives the sheet's solid; and
/// each survives the file (C13).</summary>
public sealed class ProgramExportTests
{
    private static Literal Bool(bool b) => new(new BooleanValue(b));
    private static Literal Text(string t) => new(new TextValue(t));
    private static Row Calc(Argument a, string op, Argument b) => Row("math.calculate", ("a", a), ("operator", Choice(op)), ("b", b));

    private static PathReference Path(Argument root, params object[] steps) =>
        new(root, steps.Select(st => st is string name ? (PathStep)new PropertyStep(name) : new IndexStep((int)st)).ToSchematiqList());

    public static TheoryData<string> Sheets => new()
    {
        "an if", "a switch", "a loop of holes", "a list cut all at once", "while", "until", "a function", "a parameter", "is error",
        "objects and lists", "names repeated in objects",
    };

    private static Sheet Build(string name)
    {
        switch (name)
        {
            case "an if":
            {
                var width = Row("value.number", ("value", Mm(40))).Named("width");
                var wide = Row("math.compare", ("a", Ref(width)), ("comparison", Choice(">")), ("b", Mm(30)));
                var box = Box(30, 20, 10);
                var fillet = Row("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)));
                var test = Row("flow.if", ("condition", Ref(wide))).WithBlocks(Block.Of("then", fillet), Block.Of("else"));
                return Sheet.Of(width, wide, box, test);
            }

            case "a switch":
            {
                var box = Box(30, 20, 10);
                var round = Row("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)));
                var bevel = Row("op.chamfer", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("length", Mm(2)));
                var pick = Row("flow.switch", ("value", Text("square")))
                    .WithBlocks(Block.Of(Flow.CasePrefix + "round", round), Block.Of(Flow.Default, bevel));
                return Sheet.Of(box, pick);
            }

            case "a loop of holes":
            {
                var plate = Row("part.box", ("length", Mm(80)), ("width", Mm(20)), ("height", Mm(5)));
                var loop = Row("flow.for", ("count", Plain(4)));
                var x = Calc(new LoopVariable(loop.Id), "×", Mm(15));
                var minus = Calc(Up, "−", Mm(22.5));
                var offset = Row("value.vector", ("x", Up));
                var hole = Row("part.cylinder", ("radius", Mm(2)), ("height", Mm(20)));
                var placed = Row("op.move", ("shape", Up), ("offset", Ref(offset)));
                var cut = Row("op.cut", ("shape", Ref(loop)), ("tool", Up));
                return Sheet.Of(plate, loop.WithBlocks(Block.Of("body", x, minus, offset, hole, placed, cut)));
            }

            case "a list cut all at once":
            {
                var empty = Row("value.list");
                var loop = Row("flow.for", ("count", Plain(3)));
                var x = Calc(new LoopVariable(loop.Id), "×", Mm(10));
                var offset = Row("value.vector", ("x", Up));
                var hole = Row("part.cylinder", ("radius", Mm(1)), ("height", Mm(20)));
                var placed = Row("op.move", ("shape", Up), ("offset", Ref(offset)));
                var push = Row("list.push", ("list", Ref(loop)), ("item", Up));
                var plate = Row("part.box", ("length", Mm(60)), ("width", Mm(20)), ("height", Mm(5)));
                var cut = Row("op.cut-all", ("shape", Up), ("tools", Ref(loop)));
                return Sheet.Of(empty, loop.WithBlocks(Block.Of("body", x, offset, hole, placed, push)), plate, cut);
            }

            case "while" or "until":
            {
                // Grow a box's length by doubling until it is at least 100 mm, then make a box that long.
                var start = Row("value.number", ("value", Mm(5)));
                var loop = Row(name == "while" ? "flow.while" : "flow.until", ("limit", Plain(50)));
                var test = Row("math.compare", ("a", Up), ("comparison", Choice(name == "while" ? "<" : "≥")), ("b", Mm(100)));
                var doubled = Calc(Up, "×", Plain(2));
                loop = loop.WithBlocks(Block.Of("condition", test), Block.Of("body", doubled));
                var box = Row("part.box", ("length", Up), ("width", Mm(10)), ("height", Mm(10)));
                return Sheet.Of(start, loop, box);
            }

            case "a function":
            {
                var hole = Row("part.cylinder", ("radius", new Input("radius")), ("height", Mm(30)));
                var cut = Row("op.cut", ("shape", new Input("shape")), ("tool", Up));
                var function = new Function("fn.hole", "Hole",
                    SchematiqList.Create(new FunctionInput("shape", ValueKind.Part), new FunctionInput("radius", ValueKind.Number, Dimension.Length, new NumberValue(3, Dimension.Length))),
                    SchematiqList.Create(hole, cut));
                var box = Box(30, 20, 10);
                var first = Kerf.Swarf.Core.Sheets.Row.Create("fn.hole", 1, ("shape", Up), ("radius", Mm(2)));
                var second = Kerf.Swarf.Core.Sheets.Row.Create("fn.hole", 1, ("shape", Up));
                return Sheet.Of(box, first, second) with { Functions = SchematiqList.Create(function) };
            }

            case "a parameter":
            {
                var width = Row("value.number", ("value", Mm(35))).Named("width") with { IsParameter = true };
                return Sheet.Of(width, Row("part.box", ("length", Ref(width)), ("width", Mm(20)), ("height", Mm(10))));
            }

            case "is error":
            {
                var box = Box(30, 20, 10).Named("block");
                var fillet = Row("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(50)));
                var failed = Row("value.is-error", ("value", Up));
                var smaller = Row("op.fillet", ("shape", Ref(box)), ("edges", TopOf("select.edges", Ref(box))), ("radius", Mm(2)));
                var keep = Row("op.move", ("shape", Ref(fillet)), ("offset", Vector(0, 0, 0)));
                return Sheet.Of(box, fillet, failed, Row("flow.if", ("condition", Up)).WithBlocks(Block.Of("then", smaller), Block.Of("else", keep)));
            }

            case "objects and lists":
            {
                var plate = Row("value.object").Named("plate").WithBlocks(Block.Of("properties",
                    Row("value.number", ("value", Mm(40))).Named("length"), Row("value.number", ("value", Mm(6))).Named("thickness")));
                var radii = Row("value.list").Named("radii").WithBlocks(Block.Of("items",
                    Row("value.number", ("value", Mm(2))), Row("value.number", ("value", Mm(3)))));
                var design = Row("value.object").Named("design").WithBlocks(Block.Of("properties", plate, radii));
                var box = Row("part.box", ("length", Path(Ref(design), "plate", "length")), ("width", Mm(20)), ("height", Path(Ref(design), "plate", "thickness")));
                var hole = Row("part.cylinder", ("radius", Path(Ref(design), "radii", 1)), ("height", Mm(20)));
                return Sheet.Of(design, box, hole, Row("op.cut", ("shape", Ref(box)), ("tool", Up)));
            }

            case "names repeated in objects":
            {
                // A base and a lid, each with a row called body (C7, scoped names): two locals in C#, body and lidBody.
                var base1 = Row("value.object").Named("base").WithBlocks(Block.Of("properties", Box(40, 40, 10).Named("body")));
                var lidBody = Box(20, 20, 10).Named("body");
                var lid = Row("value.object").Named("lid").WithBlocks(Block.Of("properties", lidBody,
                    Row("op.move", ("shape", Ref(lidBody)), ("offset", Vector(0, 0, 10))).Named("raised")));
                return Sheet.Of(base1, lid, Row("op.union", ("shape", Path(Ref(base1), "body")), ("tool", Path(Ref(lid), "raised"))));
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(name));
        }
    }

    [Theory]
    [MemberData(nameof(Sheets))]
    public async Task The_exported_program_compiles_and_gives_the_sheets_solid(string name)
    {
        var sheet = Build(name);
        var expected = Assert.IsType<PartValue>((await new Evaluator().Evaluate(sheet, TestContext.Current.CancellationToken))[sheet.Rows[^1].Id]);
        var code = CSharpExport.Export(sheet);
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
    [MemberData(nameof(Sheets))]
    public void A_program_survives_the_file(string name)
    {
        var sheet = Build(name);
        var json = SheetFile.Write(sheet);
        var read = SheetFile.Read(json);
        Assert.Equal(json, SheetFile.Write(read));
        Assert.Equal(sheet.AllRows().Select(r => r.Id), read.AllRows().Select(r => r.Id));
        Assert.Equal(sheet.Functions.Count, read.Functions.Count);
    }

    [Fact]
    public void Control_flow_reads_as_CSharp_does()
    {
        var code = CSharpExport.Export(Build("a loop of holes"));
        Assert.Contains("Part forOf", code.Replace("repeat1", "forOf")); // the loop's running variable, declared from the row above
        Assert.Contains("for (var i = 0; i < 4.0; i++)", code);
        var parameter = CSharpExport.Export(Build("a parameter"));
        Assert.Contains("public static Part Build(double width = 35.0)", parameter);
        var function = CSharpExport.Export(Build("a function"));
        Assert.Contains("public static Part Hole(Part shape, double radius = 3.0)", function);
    }
}
