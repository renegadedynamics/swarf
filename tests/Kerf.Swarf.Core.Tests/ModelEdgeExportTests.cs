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
/// last drawn, beside the drawing, and follows them from there as the app does, by the same code (SketchFollow): the same
/// ends, the same steps. Each case is exported once, compiled, and run at the parameters' defaults and at changed values,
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
    private static Task<Graph> OnAPlate(params string[] lines) => OnAPlate(true, lines);

    private static async Task<Graph> OnAPlate(bool store, params string[] lines)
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
        if (!store)
        {
            return graph; // as a sketch is before sketch mode first stores it: nothing to follow from
        }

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
        Assert.Contains("new SketchFollow.Was(\"left\", Start: new Point2D(-30.0, -20.0), End: new Point2D(-30.0, 20.0))", code, StringComparison.Ordinal);
        Assert.Contains("private static class SketchFollow", code, StringComparison.Ordinal);

        var values = new Dictionary<string, double> { ["length"] = length, ["width"] = width, ["dx"] = dx, ["dy"] = dy, ["dz"] = dz };
        var app = Assert.IsType<SketchValue>((await Results(At(graph, values)))[graph.Nodes[^1].Id]).Sketch;
        var exported = Assert.IsType<Kerf.Modeling.Sketch>(Run(code, values));
        var (a, b) = (Assert.Single(app.Faces()).Center(), Assert.Single(exported.Faces()).Center());
        Assert.True(Math.Abs(a.X - x) < 1e-6 && Math.Abs(a.Y - y) < 1e-6 && Math.Abs(a.Z - z) < 1e-6, $"{name}: the app's hole at ({a.X}, {a.Y}, {a.Z})");
        Assert.True(Math.Abs(b.X - a.X) < 1e-9 && Math.Abs(b.Y - a.Y) < 1e-9 && Math.Abs(b.Z - a.Z) < 1e-9, $"{name}: the exported hole at ({b.X}, {b.Y}, {b.Z})");
    }

    // The app's sketch and the exported one at these values: each one face, whose centres are compared, the app's with the
    // centre worked by hand.
    private static async Task Same(Graph graph, string code, string name, IReadOnlyDictionary<string, double> values, double x, double y, double z)
    {
        var app = Assert.IsType<SketchValue>((await Results(At(graph, values)))[graph.Nodes[^1].Id]);
        Assert.True(app.Warnings.All(w => w.Code == ConstrainedSketches.NotFullyConstrained), $"{name}: {string.Join(" | ", app.Warnings.Select(w => w.Message))}");
        var exported = Assert.IsType<Kerf.Modeling.Sketch>(Run(code, values));
        var (a, b) = (Assert.Single(app.Sketch.Faces()).Center(), Assert.Single(exported.Faces()).Center());
        Assert.True(Math.Abs(a.X - x) < 1e-6 && Math.Abs(a.Y - y) < 1e-6 && Math.Abs(a.Z - z) < 1e-6, $"{name}: the app's at ({a.X}, {a.Y}, {a.Z})");
        Assert.True(Math.Abs(b.X - a.X) < 1e-9 && Math.Abs(b.Y - a.Y) < 1e-9 && Math.Abs(b.Z - a.Z) < 1e-9, $"{name}: the exported at ({b.X}, {b.Y}, {b.Z})");
    }

    [Fact]
    public async Task A_hole_held_level_with_and_10_mm_from_an_edges_end_is_where_the_app_puts_it_at_any_values()
    {
        // The third review's fault 1: at the defaults (−20, −20); moved by (15, −7, 3), (−5, −27) on the face 13 up; shrunk to
        // 30 × 16, (−5, −8).
        var graph = await OnAPlate("circle hole (-20, -20) 2", "distance hole.center left.start = 10 mm", "horizontal hole.center left.start", "radius hole = 2 mm");
        var code = CSharpExport.Export(graph);
        await Same(graph, code, "the defaults", new Dictionary<string, double>(), -20, -20, 10);
        await Same(graph, code, "moved", new Dictionary<string, double> { ["dx"] = 15, ["dy"] = -7, ["dz"] = 3 }, -5, -27, 13);
        await Same(graph, code, "shrunk", new Dictionary<string, double> { ["length"] = 30, ["width"] = 16 }, -5, -8, 10);
    }

    [Fact]
    public async Task A_line_at_30_degrees_held_by_its_start_is_where_the_app_puts_it_at_any_values()
    {
        // The line from 10 in from the left and front, 10 long at 30° to the front, a ring held on its end: at the defaults
        // the end at (−11.340, −5); grown to 100 × 80, (−31.340, −25); shrunk to 30 × 16, (3.660, 7).
        var graph = await OnAPlate("line s (-20, -10) (-11.34, -5) construction", "distance s.start left = 10 mm", "distance s.start front = 10 mm",
            "angle front s = 30°", "length s = 10 mm", "circle ring (-11.34, -5) 1", "coincident ring.center s.end", "radius ring = 1 mm");
        var code = CSharpExport.Export(graph);
        var end = (double x) => Math.Round(x, 3);
        await Same(graph, code, "the defaults", new Dictionary<string, double>(), -20 + 10 * Math.Cos(Math.PI / 6), -5, 10);
        await Same(graph, code, "grown", new Dictionary<string, double> { ["length"] = 100, ["width"] = 80 }, -40 + 10 * Math.Cos(Math.PI / 6), -25, 10);
        await Same(graph, code, "shrunk", new Dictionary<string, double> { ["length"] = 30, ["width"] = 16 }, -5 + 10 * Math.Cos(Math.PI / 6), 7, 10);
        Assert.Equal(3.660, end(-5 + 10 * Math.Cos(Math.PI / 6)));
    }

    [Fact]
    public async Task A_sketch_with_nothing_stored_is_the_same_in_the_app_and_the_export_and_neither_follows_nor_throws()
    {
        // Before sketch mode first stores it, nothing is followed: both solve once from the drawing, as any sketch. Drawn at
        // (−18, −12), 10 mm in from each edge solves to (−20, −10) at the defaults; at 30 × 16 the edges are at −15 and −8,
        // and the drawing is on the far side of each, which a distance from a line keeps: (−25, −18), in both.
        var graph = await OnAPlate(false, "circle hole (-18, -12) 3", "distance hole.center left = 10 mm", "distance hole.center front = 10 mm", "radius hole = 3 mm");
        var code = CSharpExport.Export(graph);
        Assert.Contains("new SketchFollow.Was(\"left\")", code, StringComparison.Ordinal);
        await Same(graph, code, "the defaults", new Dictionary<string, double>(), -20, -10, 10);
        await Same(graph, code, "shrunk", new Dictionary<string, double> { ["length"] = 30, ["width"] = 16 }, -25, -18, 10);
    }

    [Fact]
    public async Task Where_an_edge_moves_past_a_fixed_hole_the_exported_code_throws_naming_the_hole_and_the_edge_where_the_app_warns()
    {
        // A hole fixed where it was drawn, (−20, −10), measured from the left edge. The plate made 30 long: its left edge at
        // −15, gone past the hole on the way. The app warns; the exported code has no warnings to show, so it throws, saying
        // the same.
        var graph = await OnAPlate("circle hole (-20, -10) 3", "fix hole.center", "distance hole.center left", "radius hole = 3 mm");
        var code = CSharpExport.Export(graph);
        var values = new Dictionary<string, double> { ["length"] = 30 };
        var warned = Assert.Single((await Results(At(graph, values)))[graph.Nodes[^1].Id].Warnings, w => w.Code == ConstrainedSketches.SideChanged);
        Assert.StartsWith("hole is now on the other side of left", warned.Message, StringComparison.Ordinal);

        Assert.IsType<Kerf.Modeling.Sketch>(Run(code, new Dictionary<string, double>()));
        var thrown = Assert.Throws<TargetInvocationException>(() => Run(code, values));
        Assert.IsType<InvalidOperationException>(thrown.InnerException);
        Assert.Contains("hole is now on the other side of left from where it was drawn: one went across the other as the sketch followed its model edges (swarf.sketch-side-changed)", thrown.InnerException!.Message, StringComparison.Ordinal);
    }

    // The app's sketch and the exported one at these values, each one face, whose centres are the same to the last digit.
    private static async Task<Kerf.Geometry.Point3D> Exactly(Graph graph, string code, IReadOnlyDictionary<string, double> values)
    {
        var app = Assert.IsType<SketchValue>((await Results(At(graph, values)))[graph.Nodes[^1].Id]);
        var exported = Assert.IsType<Kerf.Modeling.Sketch>(Run(code, values));
        var (a, b) = (Assert.Single(app.Sketch.Faces()).Center(), Assert.Single(exported.Faces()).Center());
        Assert.Equal((a.X, a.Y, a.Z), (b.X, b.Y, b.Z));
        return a;
    }

    [Fact]
    public async Task An_ordinary_case_at_changed_values_is_the_same_as_the_app_to_the_last_digit()
    {
        // The hole held to two edges, the plate grown, shrunk past the drawing and moved: the exported code follows by the same
        // code, step for step, so its hole is the app's to the last digit, not merely near it.
        var graph = await OnAPlate("circle hole (-18, -12) 3", "distance hole.center left = 10 mm", "distance hole.center front = 10 mm", "radius hole = 3 mm");
        var code = CSharpExport.Export(graph);
        var grown = await Exactly(graph, code, new Dictionary<string, double> { ["length"] = 100, ["width"] = 80 });
        Assert.True(Math.Abs(grown.X + 40) < 1e-6 && Math.Abs(grown.Y + 30) < 1e-6, $"({grown.X}, {grown.Y})");
        await Exactly(graph, code, new Dictionary<string, double> { ["length"] = 30, ["width"] = 16 });
        await Exactly(graph, code, new Dictionary<string, double> { ["dx"] = 15, ["dy"] = -7, ["dz"] = 3 });
    }

    [Fact]
    public async Task Where_following_cant_be_finished_the_exported_code_throws_as_the_app_has_no_answer()
    {
        // The hole fixed at (−20, −10) and held 10 mm from the left edge: the plate made 140, it has no answer from the moment
        // the edges move (the front one grows with the plate). The app's sketch is that error; the exported code throws,
        // saying the same, and never solves the rest in one go.
        var graph = await OnAPlate("circle hole (-20, -10) 3", "fix hole.center at (-20, -10)", "distance hole.center left = 10 mm", "radius hole = 3 mm");
        var code = CSharpExport.Export(graph);
        var values = new Dictionary<string, double> { ["length"] = 140 };
        var error = Assert.IsType<ErrorValue>((await Results(At(graph, values)))[graph.Nodes[^1].Id]);
        Assert.Equal(ConstrainedSketches.NotFollowed, error.Code);
        Assert.IsType<Kerf.Modeling.Sketch>(Run(code, new Dictionary<string, double>()));
        var thrown = Assert.Throws<TargetInvocationException>(() => Run(code, values));
        Assert.IsType<InvalidOperationException>(thrown.InnerException);
        Assert.Contains("The sketch couldn't follow its model edges to where they now are: it had no answer as soon as left and front began to move (swarf.sketch-not-followed).",
            thrown.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_circle_tangent_inside_a_rim_is_where_the_app_puts_it_and_throws_where_the_app_warns()
    {
        // A boss whose diameter is the graph's parameter, its top rim a model edge; ti of radius 3 tangent inside it, level
        // with its centre. Made 24 across, ti is at (9, 0) in both, to the last digit; made 4 across, ti can no longer be
        // inside it: the app warns, and the exported code throws, saying the same.
        var diameter = Number("diameter", 12);
        var boss = Node("part.cylinder", ("diameter", Ref(diameter)), ("height", Mm(20))).Named("boss");
        var sketch = ModelEdges.Add(Node(Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes)),
            Select(BuiltIn.SelectEdges, Ref(boss), ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()"), "rim").Sketch;
        sketch = SketchNodes.Add(sketch, ["circle ti (3, 0) 3", "tangent ti rim", "radius ti = 3 mm", "horizontal ti.center rim.center"]).Sketch!.Named("rings");
        var graph = await Filled(Linked(diameter, boss, sketch));
        var results = await Results(graph);
        var solved = SketchInput.Of(graph.Nodes[^1], null, results.GetValueOrDefault).Input!.Solve(new Dictionary<string, Value>());
        Assert.True(solved.Solved!.Value.TryGetValue(out var solution));
        var stored = SketchNodes.WithPositions(graph.Nodes[^1], solution!, SketchNodes.Names(graph.Nodes[^1]).ToDictionary(kv => kv.Value, kv => kv.Key));
        graph = graph with { Nodes = graph.Nodes.SetItem(graph.Nodes.Count - 1, stored) };
        var code = CSharpExport.Export(graph);

        var large = await Exactly(graph, code, new Dictionary<string, double> { ["diameter"] = 24 });
        Assert.True(Math.Abs(large.X - 9) < 1e-6 && Math.Abs(large.Y) < 1e-6, $"({large.X}, {large.Y})");

        var small = new Dictionary<string, double> { ["diameter"] = 4 };
        Assert.Contains((await Results(At(graph, small)))[graph.Nodes[^1].Id].Warnings, w => w.Code == ConstrainedSketches.SideChanged);
        var thrown = Assert.Throws<TargetInvocationException>(() => Run(code, small));
        Assert.Contains("ti is now round rim, where it was drawn inside it", thrown.InnerException!.Message, StringComparison.Ordinal);
        Assert.Contains("(swarf.sketch-side-changed)", thrown.InnerException!.Message, StringComparison.Ordinal);
    }
}
