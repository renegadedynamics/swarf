using System.Reflection;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The C# export of a sketch's patterns and offsets (C9, C20): the exported code works the copies out by Swarf's own code
/// (SketchDerived, written in), so it gives the app's solid at any value of the count, which is a parameter here; and
/// throws where the app refuses. Every volume is worked by hand.
/// </summary>
public sealed class SketchPatternExportTests
{
    private static object Run(string code, IReadOnlyDictionary<string, double> values)
    {
        var build = ExportTests.Compile(code).GetType("Model")!.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;
        return build.Invoke(null, BindingFlags.OptionalParamBinding, null,
            [.. build.GetParameters().Select(p => values.TryGetValue(p.Name!, out var v) ? v : Type.Missing)], null)!;
    }

    // A plate 100 × 40 × 5 (centred over the origin and through it) with a hole of radius 3 at (−40, 0) cut n times, 15 apart,
    // the count the graph's parameter n.
    private static Graph Plate(double count)
    {
        var n = Node("value.number", ("value", Plain(count)), ("kind", Choice("number"))).Named("n") with { IsParameter = true };
        var plate = Box(100, 40, 5);
        var sketch = Sketch(string.Join('\n', "circle hole (-40, 0) 3", "fix hole", "pattern-line row of hole count 3 spacing 15 mm"));
        var row = Sketching.SketchNodes.NodesOf(sketch).First(Sketching.SketchNodes.IsDerived);
        sketch = Sketching.SketchNodes.With(sketch, row.Id, r => r.WithArgument("count", Ref(n)));
        var cut = Node("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(5)), ("extent", Choice("symmetric")), ("result", Choice("cut")), ("target", Ref(plate)));
        return Linked(n, plate, sketch, cut);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    public async Task A_line_pattern_whose_count_is_a_parameter_exports_to_the_apps_solid(double count)
    {
        var code = CSharpExport.Export(Plate(3));
        Assert.Contains("private static class SketchDerived", code, StringComparison.Ordinal);
        Assert.Contains("new SketchDerived.Line(\"row\"", code, StringComparison.Ordinal);
        var counted = Plate(count);
        var result = (await new Evaluator().Evaluate(counted, TestContext.Current.CancellationToken))[counted.Nodes[^1].Id];
        Assert.True(result is PartValue, (result as ErrorValue)?.Message);
        var app = (PartValue)result;
        var exported = Assert.IsType<Part>(Run(code, new Dictionary<string, double> { ["n"] = count }));
        // The plate less n holes, 5 deep: (4000 − n·9π) · 5.
        Assert.Equal((4000 - count * 9 * Math.PI) * 5, app.Part.Volume, 4);
        Assert.Equal(app.Part.Volume, exported.Volume, 6);
    }

    [Fact]
    public async Task An_offset_exports_to_the_apps_solid()
    {
        // A 40 × 20 rectangle offset 2 outside, rounded, all its faces extruded 5: the outer loop's area by Steiner,
        // 800 + 120 · 2 + 4π, times 5.
        var sketch = Sketch(string.Join('\n',
            "line bottom (0, 0) (40, 0)", "line right (40, 0) (40, 20)", "line top (40, 20) (0, 20)", "line left (0, 20) (0, 0)",
            "coincident bottom.end right.start", "coincident right.end top.start", "coincident top.end left.start", "coincident left.end bottom.start",
            "fix bottom", "fix top", "fix left", "offset wall of bottom right top left distance 2 mm outside round"));
        var graph = Linked(sketch, Node("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(5))));
        var app = Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
        var exported = Assert.IsType<Part>(Run(CSharpExport.Export(graph), new Dictionary<string, double>()));
        Assert.Equal((800 + 240 + 4 * Math.PI) * 5, app.Part.Volume, 4);
        Assert.Equal(app.Part.Volume, exported.Volume, 6);
    }

    [Fact]
    public async Task A_count_that_drops_a_held_copy_throws_the_apps_words_in_the_exported_code()
    {
        var n = Node("value.number", ("value", Plain(3)), ("kind", Choice("number"))).Named("n") with { IsParameter = true };
        var sketch = Sketch("circle hole (-40, 0) 3\nfix hole\npattern-line row of hole count 3 spacing 15 mm\npoint p (-10, 2)\ncoincident p row[2]/hole.center");
        var row = Sketching.SketchNodes.NodesOf(sketch).First(Sketching.SketchNodes.IsDerived);
        sketch = Sketching.SketchNodes.With(sketch, row.Id, r => r.WithArgument("count", Ref(n)));
        var graph = Linked(n, sketch);
        var code = CSharpExport.Export(graph);
        Assert.IsType<Sketch>(Run(code, new Dictionary<string, double>()));
        var thrown = Assert.Throws<TargetInvocationException>(() => Run(code, new Dictionary<string, double> { ["n"] = 2 }));
        Assert.Contains("row[2]/hole, which isn't made now: row's count is 2", thrown.InnerException!.Message, StringComparison.Ordinal);
        var app = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(graph with { Nodes = graph.Nodes.SetItem(0, n.WithArgument("value", Plain(2))) },
            TestContext.Current.CancellationToken))[sketch.Id]);
        Assert.Contains("row[2]/hole, which isn't made now: row's count is 2", app.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_count_the_app_refuses_throws_in_the_exported_code()
    {
        var code = CSharpExport.Export(Plate(3));
        var thrown = Assert.Throws<TargetInvocationException>(() => Run(code, new Dictionary<string, double> { ["n"] = 2.5 }));
        Assert.Contains("count must be a whole number", thrown.InnerException!.Message, StringComparison.Ordinal);
    }
}
