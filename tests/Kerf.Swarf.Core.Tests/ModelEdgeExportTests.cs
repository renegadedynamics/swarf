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
        // A sketch with nothing stored says so (D11: its snapshot is owed, and nothing was followed); the exported code
        // solves it once, as the app does, and has nothing to say it with.
        var owed = Snapshot.Owes(graph.Nodes[^1]);
        Assert.Equal(owed, app.Warnings.Any(w => w.Code == Snapshot.NotRemembered));
        Assert.True(app.Warnings.All(w => w.Code == ConstrainedSketches.NotFullyConstrained || owed && w.Code == Snapshot.NotRemembered),
            $"{name}: {string.Join(" | ", app.Warnings.Select(w => w.Message))}");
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
        Assert.Equal("Refused", thrown.InnerException!.GetType().Name); // Swarf's one refusal, written into the code
        Assert.Contains("swarf.sketch-side-changed: hole is now on the other side of left from where it was drawn: one went across the other as the sketch followed its model edges", thrown.InnerException!.Message, StringComparison.Ordinal);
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
        Assert.Equal("Refused", thrown.InnerException!.GetType().Name); // Swarf's one refusal, written into the code
        Assert.Contains("swarf.sketch-not-followed: The sketch couldn't follow its model edges to where they now are: it had no answer as soon as left and front began to move.",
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
        Assert.Contains("swarf.sketch-side-changed", thrown.InnerException!.Message, StringComparison.Ordinal);
    }

    // ----- The fifth review's cases, compiled and run: the exported code is the app's to the last digit

    [Fact]
    public async Task A_hole_whose_two_answers_lie_1_265_mm_apart_is_where_the_app_puts_it_on_the_answer_it_was_drawn_on()
    {
        // Radius 10, 20 mm from left.start and 19.99 from left: drawn and stored at (−10.01, −19.368), 0.632 mm above the
        // corner. The plate moved 5 along y: (−10.01, −15 + √(20² − 19.99²)) = (−10.01, −14.368), in both, to the last digit;
        // the mirror answer below the corner, (−10.01, −15.632), in neither.
        var graph = await OnAPlate("circle h (-10.01, -19.368) 10", "distance h.center left.start = 20 mm", "distance h.center left = 19.99 mm", "radius h = 10 mm");
        var code = CSharpExport.Export(graph);
        var at = await Exactly(graph, code, new Dictionary<string, double> { ["dy"] = 5 });
        Assert.True(Math.Abs(at.X + 10.01) < 1e-6 && Math.Abs(at.Y - (-15 + Math.Sqrt(400 - 19.99 * 19.99))) < 1e-6, $"({at.X}, {at.Y})");
    }

    [Fact]
    public async Task An_arc_whose_sweep_passes_a_half_turn_is_where_the_app_puts_it()
    {
        // About a centre fixed at (0, −25), radius 10, its start level with the centre at (10, −25), its end on the front edge
        // (y = −20 + dy), 5 above the centre, closed by a chord: the plate moved by −10 along y, the end 5 below it, at
        // (−√75, −30), the sweep from 150° to 210°, past a half turn on an unbroken path. Nothing said; the same in both.
        var graph = await OnAPlate("arc a (0, -25) (10, -25) (-8.66, -20)", "line c (-8.66, -20) (10, -25)", "coincident c.start a.end", "coincident c.end a.start",
            "fix a.center at (0, -25)", "radius a = 10 mm", "horizontal a.start a.center", "on a.end front");
        var code = CSharpExport.Export(graph);
        var values = new Dictionary<string, double> { ["dy"] = -10 };
        var app = Assert.IsType<SketchValue>((await Results(At(graph, values)))[graph.Nodes[^1].Id]);
        Assert.True(app.Warnings.All(w => w.Code == ConstrainedSketches.NotFullyConstrained), string.Join(" | ", app.Warnings.Select(w => w.Message)));
        var end = Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(app.Parts["a"]).Named["end"]);
        Assert.True(Math.Abs(end.X + Math.Sqrt(75)) < 1e-6 && Math.Abs(end.Y + 30) < 1e-6, $"({end.X}, {end.Y})");
        await Exactly(graph, code, values);
    }

    [Fact]
    public async Task A_rib_whose_length_is_the_plates_less_20_follows_the_plate_as_the_app_does_to_the_last_digit()
    {
        // From (−20, 0) to (20, 0), 10 mm in from the left and right edges, and L − 20 long: the plate made 100 long, from
        // (−40, 0) to (40, 0), the value following with the edges in both.
        var (length, width, dx, dy, dz) = (Number("length", 60), Number("width", 40), Number("dx", 0), Number("dy", 0), Number("dz", 0));
        var box = Node("part.box", ("length", Ref(length)), ("width", Ref(width)), ("height", Mm(10)));
        var plate = Node("op.move", ("shape", Ref(box)), ("by", Literals.Vector(Ref(dx), Ref(dy), Ref(dz)))).Named("plate");
        var span = Calc(Ref(length), "−", Mm(20)).Named("span");
        var sketch = Node(Flow.Sketch, ("plane", TopOf(BuiltIn.SelectFaces, Ref(plate)))).WithBlocks(Block.Of(SketchNodes.Nodes));
        sketch = ModelEdges.Add(sketch, Select(BuiltIn.SelectEdges, Ref(plate), ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"), "left").Sketch;
        sketch = ModelEdges.Add(sketch, Select(BuiltIn.SelectEdges, Ref(plate), ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()"), "right").Sketch;
        sketch = SketchNodes.Add(sketch, ["line rib (-20, 0) (20, 0)", "distance rib.start left = 10 mm", "distance rib.end right = 10 mm", "horizontal rib",
            "horizontal rib.start origin", "length rib = span"], (name, _) => name == "span" ? Ref(span) : null).Sketch!.Named("ribs");
        var graph = await Filled(Linked(length, width, dx, dy, dz, box, plate, span, sketch));
        var results = await Results(graph);
        var drawn = graph.Nodes[^1];
        string? Named(Node _, Argument a) => a is NodeReference r && r.Node == span.Id ? "span" : null;
        var solved = SketchInput.Of(drawn, Named, results.GetValueOrDefault).Input!.Solve(new Dictionary<string, Value> { ["span"] = results[span.Id] });
        Assert.True(solved.Solved!.Value.TryGetValue(out var solution));
        graph = graph with { Nodes = graph.Nodes.SetItem(graph.Nodes.Count - 1, SketchNodes.WithPositions(drawn, solution!, SketchNodes.Names(drawn).ToDictionary(kv => kv.Value, kv => kv.Key))) };
        var code = CSharpExport.Export(graph);

        var values = new Dictionary<string, double> { ["length"] = 100 };
        var app = Assert.IsType<SketchValue>((await Results(At(graph, values)))[graph.Nodes[^1].Id]);
        var ends = Ends(app.Sketch);
        Assert.Equal([(-40.0, 0.0), (40.0, 0.0)], ends.Select(p => (Math.Round(p.X, 9) + 0.0, Math.Round(p.Y, 9) + 0.0)));
        Assert.Equal(ends, Ends(Assert.IsType<Kerf.Modeling.Sketch>(Run(code, values))));
    }

    // A sketch's vertices in the sketch's x and y, left to right.
    private static List<(double X, double Y)> Ends(Kerf.Modeling.Sketch sketch) =>
        [.. sketch.Vertices().Select(v => v.Center()).Select(c => (c.X, c.Y)).OrderBy(p => p.X).ThenBy(p => p.Y)];

    [Fact]
    public async Task A_rib_run_the_other_way_throws_in_exported_code_where_the_app_warns()
    {
        // The rib 10 mm in from the left and right edges, the plate made 15 long: the rib runs the other way, from (2.5, 0) to
        // (−2.5, 0), on an unbroken path. The app warns; the exported code, with no warnings to show, throws, saying the same.
        var (length, width, dx, dy, dz) = (Number("length", 60), Number("width", 40), Number("dx", 0), Number("dy", 0), Number("dz", 0));
        var box = Node("part.box", ("length", Ref(length)), ("width", Ref(width)), ("height", Mm(10)));
        var plate = Node("op.move", ("shape", Ref(box)), ("by", Literals.Vector(Ref(dx), Ref(dy), Ref(dz)))).Named("plate");
        var sketch = Node(Flow.Sketch, ("plane", TopOf(BuiltIn.SelectFaces, Ref(plate)))).WithBlocks(Block.Of(SketchNodes.Nodes));
        sketch = ModelEdges.Add(sketch, Select(BuiltIn.SelectEdges, Ref(plate), ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"), "left").Sketch;
        sketch = ModelEdges.Add(sketch, Select(BuiltIn.SelectEdges, Ref(plate), ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()"), "right").Sketch;
        sketch = SketchNodes.Add(sketch, ["line rib (-20, 0) (20, 0)", "distance rib.start left = 10 mm", "distance rib.end right = 10 mm", "horizontal rib",
            "horizontal rib.start origin"]).Sketch!.Named("ribs");
        var graph = await Filled(Linked(length, width, dx, dy, dz, box, plate, sketch));
        var results = await Results(graph);
        var drawn = graph.Nodes[^1];
        var solved = SketchInput.Of(drawn, null, results.GetValueOrDefault).Input!.Solve(new Dictionary<string, Value>());
        Assert.True(solved.Solved!.Value.TryGetValue(out var solution));
        graph = graph with { Nodes = graph.Nodes.SetItem(graph.Nodes.Count - 1, SketchNodes.WithPositions(drawn, solution!, SketchNodes.Names(drawn).ToDictionary(kv => kv.Value, kv => kv.Key))) };
        var code = CSharpExport.Export(graph);

        var values = new Dictionary<string, double> { ["length"] = 15 };
        var warned = Assert.Single((await Results(At(graph, values)))[graph.Nodes[^1].Id].Warnings);
        Assert.Equal(ConstrainedSketches.FollowFlipped, warned.Code);
        var thrown = Assert.Throws<TargetInvocationException>(() => Run(code, values));
        Assert.Equal("Refused", thrown.InnerException!.GetType().Name); // Swarf's one refusal, written into the code
        Assert.Equal("swarf.sketch-follow-flipped: rib now runs the other way from how it was drawn, its start, at (2.5, 0) mm, to the right of its end, at (-2.5, 0) mm: " +
                     "its length went through nothing as the sketch followed its model edges.", thrown.InnerException!.Message);
    }
}
