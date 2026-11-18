using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Expressions in the C# export (docs/expressions.md): each call written as its C#, compiled and run to the
/// graph's own result.</summary>
public sealed class ExpressionExportTests
{
    private static Call C(string op, params (string, Argument)[] arguments) => Call(op, arguments);

    [Fact]
    public async Task A_box_sized_by_expressions_exports_as_the_same_sums()
    {
        // wall 2 mm; inner = 60 − 2 × wall; a box inner × floor(inner ÷ 7 mm) mm × (wall + 2) with the bare 2 in mm.
        var wall = Node("value.number", ("value", Mm(2))).Named("wall");
        var inner = Node("value.number", ("value", C("math.subtract", ("a", Mm(60)), ("b", C("math.multiply", ("a", Plain(2)), ("b", Ref(wall))))))).Named("inner");
        var box = Node("part.box",
            ("length", Ref(inner)),
            ("width", C("math.multiply", ("a", C("math.floor", ("a", C("math.divide", ("a", Ref(inner)), ("b", Mm(7)))))), ("b", Mm(1)))),
            ("height", C("math.add", ("a", Ref(wall)), ("b", Plain(2)), ("bare", Steps("b")))));
        var angled = Node("op.rotate", ("shape", Up), ("axis", Choice("Z")), ("angle", C("math.atan2", ("a", Plain(1)), ("b", Plain(1)))));
        var graph = Graph.Of(wall, inner, box, angled);
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var part = Assert.IsType<PartValue>(results[angled.Id]).Part;
        Assert.Equal(56 * 8 * 4, part.Volume, 6);
        var code = CSharpExport.Export(graph);
        Assert.Contains("Math.Floor(", code);
        Assert.Equal(part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 9);
    }
}
