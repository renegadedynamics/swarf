using System.Reflection;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The C# export of a sketch with model edges (C9, C20): the exported code gives the same sketch as the app at any values
/// of the graph's parameters, or throws where the app warns. It writes in where each model edge was when the sketch was
/// last drawn, beside the drawing, and solves as the app does, by the same code (SketchSides): the same start, the same
/// ends, the same check. Each case is exported once, compiled, and run at the parameters' defaults and at changed values,
/// against the graph evaluated at those values.
/// </summary>
public sealed class ModelEdgeExportTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Results(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    private static Node Number(string name, double mm) => Node("value.number", ("value", Mm(mm))).Named(name) with { IsParameter = true };

    /// <summary>
    /// A 60 × 40 × 10 plate whose length, width and move (dx, dy, dz) are the graph's parameters, and a sketch on its top
    /// holding its top left and front edges and these lines, the last node, stored as sketch mode stores it after one solve.
    /// </summary>
    private static async Task<Graph> OnAPlate(params string[] lines)
    {
        var (length, width, dx, dy, dz) = (Number("length", 60), Number("width", 40), Number("dx", 0), Number("dy", 0), Number("dz", 0));
        var box = Node("part.box", ("length", Ref(length)), ("width", Ref(width)), ("height", Mm(10)));
        var plate = Node("op.move", ("shape", Ref(box)), ("by", Literals.Vector(Ref(dx), Ref(dy), Ref(dz)))).Named("plate");
        var sketch = Node(Flow.Sketch, ("plane", TopOf(BuiltIn.SelectFaces, Ref(plate)))).WithBlocks(Block.Of(SketchNodes.Nodes));
        sketch = ModelEdges.Add(sketch, Select(BuiltIn.SelectEdges, Ref(plate), ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"), "left").Sketch;
        sketch = ModelEdges.Add(sketch, Select(BuiltIn.SelectEdges, Ref(plate), ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()"), "front").Sketch;
        sketch = SketchNodes.Add(sketch, lines).Sketch!.Named("holes");
        var graph = await Filled(Linked(length, width, dx, dy, dz, box, plate, sketch));
        var results = await Results(graph);
        var drawn = graph.Nodes[^1];
        var solved = SketchInput.Of(drawn, null, results.GetValueOrDefault).Input!.Solve(new Dictionary<string, Value>());
        Assert.True(solved.Solved!.Value.TryGetValue(out var solution));
        var stored = SketchNodes.WithPositions(drawn, solution!, SketchNodes.Names(drawn).ToDictionary(kv => kv.Value, kv => kv.Key));
        return graph with { Nodes = graph.Nodes.SetItem(graph.Nodes.Count - 1, stored) };
    }

    // The graph at changed values of its parameters.
    private static Graph At(Graph graph, IReadOnlyDictionary<string, double> values) =>
        graph with { Nodes = Schematiq.Collections.SchematiqList.Create<Node>([.. graph.Nodes.Select(n => n.Name is { } name && values.TryGetValue(name, out var v) ? n.WithArgument("value", Mm(v)) : n)]) };

    // The exported code compiled and its Build run at these values (the rest at their defaults).
    private static object Run(string code, IReadOnlyDictionary<string, double> values)
    {
        var build = ExportTests.Compile(code).GetType("Model")!.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;
        return build.Invoke(null, BindingFlags.OptionalParamBinding, null,
            [.. build.GetParameters().Select(p => values.TryGetValue(p.Name!, out var v) ? v : Type.Missing)], null)!;
    }

    public static TheoryData<string, double, double, double, double, double, double, double, double> Values => new()
    {
        // name, length, width, dx, dy, dz, and the hole's centre worked by hand: 10 mm in from the plate's left and front.
        { "the defaults", 60, 40, 0, 0, 0, -20, -10, 10 },
        { "grown", 100, 80, 0, 0, 0, -40, -30, 10 },
        { "shrunk past the drawing", 30, 16, 0, 0, 0, -5, 2, 10 },
        { "moved", 60, 40, 15, -7, 3, -5, -17, 13 },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public async Task A_hole_held_to_two_edges_is_where_the_app_puts_it_at_any_values(string name, double length, double width, double dx, double dy, double dz,
        double x, double y, double z)
    {
        var graph = await OnAPlate("circle hole (-18, -12) 3", "distance hole.center left = 10 mm", "distance hole.center front = 10 mm", "radius hole = 3 mm");
        var code = CSharpExport.Export(graph);
        // The snapshot is written in, beside the drawing: where each edge was on the 60 × 40 plate.
        Assert.Contains("new SketchSides.Was(\"left\", Start: new Point2D(-30.0, -20.0), End: new Point2D(-30.0, 20.0))", code, StringComparison.Ordinal);
        Assert.Contains("private static class SketchSides", code, StringComparison.Ordinal);

        var values = new Dictionary<string, double> { ["length"] = length, ["width"] = width, ["dx"] = dx, ["dy"] = dy, ["dz"] = dz };
        var app = Assert.IsType<SketchValue>((await Results(At(graph, values)))[graph.Nodes[^1].Id]).Sketch;
        var exported = Assert.IsType<Kerf.Modeling.Sketch>(Run(code, values));
        var (a, b) = (Assert.Single(app.Faces()).Center(), Assert.Single(exported.Faces()).Center());
        Assert.True(Math.Abs(a.X - x) < 1e-6 && Math.Abs(a.Y - y) < 1e-6 && Math.Abs(a.Z - z) < 1e-6, $"{name}: the app's hole at ({a.X}, {a.Y}, {a.Z})");
        Assert.True(Math.Abs(b.X - a.X) < 1e-9 && Math.Abs(b.Y - a.Y) < 1e-9 && Math.Abs(b.Z - a.Z) < 1e-9, $"{name}: the exported hole at ({b.X}, {b.Y}, {b.Z})");
    }

    [Fact]
    public async Task Where_a_side_cant_be_kept_the_exported_code_throws_naming_the_geometry_and_the_edge_where_the_app_warns()
    {
        // A hole fixed where it was drawn, (−20, −10), measured from the left edge. The plate made 30 long: its left edge at
        // −15, past the hole. The app warns; the exported code has no warnings to show, so it throws, saying the same.
        var graph = await OnAPlate("circle hole (-20, -10) 3", "fix hole.center", "distance hole.center left", "radius hole = 3 mm");
        var code = CSharpExport.Export(graph);
        var values = new Dictionary<string, double> { ["length"] = 30 };
        var warned = Assert.Single((await Results(At(graph, values)))[graph.Nodes[^1].Id].Warnings, w => w.Code == ConstrainedSketches.SideChanged);
        Assert.StartsWith("hole is now on the other side of left", warned.Message, StringComparison.Ordinal);

        Assert.IsType<Kerf.Modeling.Sketch>(Run(code, new Dictionary<string, double>()));
        var thrown = Assert.Throws<TargetInvocationException>(() => Run(code, values));
        Assert.IsType<InvalidOperationException>(thrown.InnerException);
        Assert.Contains("hole is now on the other side of left from where it was drawn (swarf.sketch-side-changed)", thrown.InnerException!.Message, StringComparison.Ordinal);
    }
}
