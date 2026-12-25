using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a loft joins to what (step 12c of docs/kerf-features.md): points named in a drawn sketch and on any other, read back
/// from the solid's own edges, never from Kerf's report; a name lost on the way refused in a maker's words; and the exported
/// C# compiled and compared.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(11, "Many lofts, each built in the graph and in compiled C#: up to 11 s a case, 94 s in all on a loaded machine (25 December 2026).")]
public sealed class LoftJoinTests
{
    private static async Task<(Graph Graph, IReadOnlyDictionary<NodeId, Value> Results)> Run(params Node[] nodes)
    {
        var graph = Linked(nodes);
        return (graph, await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken));
    }

    // The last node's solid, and the same from its exported C#, warnings and all: every case here is held to both.
    private static async Task<(Part Part, Value Value)> Made(params Node[] nodes)
    {
        var (graph, results) = await Run(nodes);
        var value = results[graph.Nodes[^1].Id];
        var part = value is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException(value is ErrorValue e ? $"{e.Code}: {e.Message} / {e.Try} / {e.Detail}" : $"Not a solid: {value}");
        Assert.True(part.IsValid);
        var exported = Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph)));
        Assert.Equal(part.Volume, exported.Volume, 9);
        Assert.Equal(part.Edges().Count, exported.Edges().Count);
        return (part, value);
    }

    private static async Task<ErrorValue> Refused(params Node[] nodes)
    {
        var (graph, results) = await Run(nodes);
        var error = Assert.IsType<ErrorValue>(results[graph.Nodes[^1].Id]);
        Assert.False(string.IsNullOrEmpty(error.Try), $"{error.Code}: {error.Message} says nothing to try");
        var thrown = Record.Exception(() => ExportTests.Run(CSharpExport.Export(graph)));
        Assert.NotNull(thrown);
        while (thrown is System.Reflection.TargetInvocationException { InnerException: { } inner })
        {
            thrown = inner;
        }

        // Refused by Swarf, the code refuses with the node's own code, never as a failure nobody expects.
        if (error.Code.StartsWith("swarf.", StringComparison.Ordinal))
        {
            Assert.Equal(error.Code, thrown.GetType().GetProperty("Code")?.GetValue(thrown) as string ?? thrown.ToString());
        }

        return error;
    }

    // The warnings the exported code keeps as it runs, by code.
    private static IReadOnlyList<string> SaidByTheCode(Graph graph)
    {
        var assembly = ExportTests.Compile(CSharpExport.Export(graph));
        var build = assembly.GetType("Model")!.GetMethod("Build", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)!;
        build.Invoke(null, System.Reflection.BindingFlags.OptionalParamBinding, null, [.. build.GetParameters().Select(_ => Type.Missing)], null);
        var said = (System.Collections.IEnumerable)assembly.GetTypes().Single(t => t.Name == "Warned").GetProperty("Said")!.GetValue(null)!;
        return [.. said.Cast<object>().Select(w => (string)w.GetType().GetProperty("Code")!.GetValue(w)!)];
    }

    // Whether an edge of a solid runs through both of two points: a join, through however many sections it goes on.
    private static bool Runs(Part part, Point3D a, Point3D b) => part.Edges().Any(e => ((Shape)e).DistanceTo(a) < 1e-5 && ((Shape)e).DistanceTo(b) < 1e-5);

    private static Node At(Node sketch, double height, string plane = "XY") => Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneOf(plane, height)));

    private static Node List(params Node[] items) => Node("value.list").WithBlocks(Block.Of("items", items));

    private static Node Loft(string joins = "named", params (string, Argument)[] given) => Node("op.loft", [("sections", Up), ("joins", Choice(joins)), .. given]);

    private static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    // A polygon drawn line by line, l0 from its first point, with a name on each corner asked for.
    private static string Polygon(IReadOnlyList<(double X, double Y)> points, params (string Name, int Corner)[] names) =>
        string.Join('\n', points.Select((p, i) => (P: p, Q: points[(i + 1) % points.Count], I: i)).Select(e => $"line l{e.I} ({N(e.P.X)}, {N(e.P.Y)}) ({N(e.Q.X)}, {N(e.Q.Y)})")
            .Concat(names.Select(n => $"{n.Name}: name l{n.Corner}.start")));

    private static string Rectangle(double width, params (string Name, int Corner)[] names) => Polygon([(0, 0), (width, 0), (width, 10), (0, 10)], names);

    // The straight ways up the solid from one height to another: each of its edges with an end on each.
    private static List<(Point3D From, Point3D To)> Joins(Part part, double low, double high)
    {
        var joins = new List<(Point3D, Point3D)>();
        foreach (var edge in part.Edges())
        {
            var (a, b) = (edge.PositionAt(0), edge.PositionAt(1));
            (a, b) = a.Z < b.Z ? (a, b) : (b, a);
            if (Math.Abs(a.Z - low) < 1e-6 && Math.Abs(b.Z - high) < 1e-6)
            {
                joins.Add((a, b));
            }
        }

        return joins;
    }

    private static void AssertJoined(Part part, (double X, double Y, double Z) from, (double X, double Y, double Z) to) =>
        Assert.True(Joins(part, from.Z, to.Z).Any(j => j.From.DistanceTo(new Point3D(from.X, from.Y, from.Z)) < 1e-6 && j.To.DistanceTo(new Point3D(to.X, to.Y, to.Z)) < 1e-6),
            $"no edge from {from} to {to}; there are {string.Join("; ", Joins(part, from.Z, to.Z))}");

    [Fact]
    public async Task One_name_on_each_section_starts_the_loft_there_and_the_corners_follow_in_order()
    {
        // Named at the corner opposite, on the second: every corner follows round from it, not only the named one.
        var (below, above) = (Sketch(Rectangle(20, ("a", 0))), Sketch(Rectangle(30, ("a", 0))));
        var (part, value) = await Made(below, above, List(At(below, 0), At(above, 20)), Loft());
        Assert.Equal(5000, part.Volume, 6);
        Assert.Equal(6, part.Faces().Count);
        Assert.Empty(value.Warnings);
        AssertJoined(part, (20, 10, 0), (30, 10, 20));

        // The same corner named wherever the section was drawn from, and whichever way round.
        var backwards = Sketch(Polygon([(30, 10), (30, 0), (0, 0), (0, 10)], ("a", 2)));
        var (again, _) = await Made(below, backwards, List(At(below, 0), At(backwards, 20)), Loft());
        Assert.Equal(5000, again.Volume, 6);
        Assert.Equal(6, again.Faces().Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Random_sections_join_as_named_whatever_they_were_drawn_from(int seed)
    {
        var random = new Random(seed);
        var (built, tried) = (0, 0);
        for (var n = 0; n < 14; n++)
        {
            var corners = random.Next(3, 8);
            // Corner k of the one is to run to corner k of the other, turned round by a part of a step.
            var turn = (random.NextDouble() - 0.5) * 1.6 * 2 * Math.PI / corners;
            List<(double X, double Y)> Round(double off) => [.. Enumerable.Range(0, corners).Select(k =>
            {
                var angle = 2 * Math.PI * (k + 0.3 * (random.NextDouble() - 0.5)) / corners + off;
                var r = 10 + 4 * random.NextDouble();
                return (Math.Round(r * Math.Cos(angle), 3), Math.Round(r * Math.Sin(angle), 3));
            })];
            var (low, high) = (Round(0), Round(turn));
            var named = Enumerable.Range(0, corners).OrderBy(_ => random.Next()).Take(random.Next(1, corners + 1)).ToList();
            Node Drawn(List<(double X, double Y)> points)
            {
                // From any corner, either way round.
                var (start, way) = (random.Next(corners), random.Next(2) == 0 ? 1 : -1);
                int Corner(int i) => (((start + way * i) % corners) + corners) % corners;
                return Sketch(Polygon([.. Enumerable.Range(0, corners).Select(i => points[Corner(i)])],
                    [.. named.Select((k, m) => ($"p{m}", Enumerable.Range(0, corners).First(i => Corner(i) == k)))]));
            }

            var (below, above) = (Drawn(low), Drawn(high));
            var nodes = new[] { below, above, List(At(below, 0), At(above, 25)), Loft("named", ("between", Choice(random.Next(2) == 0 ? "smooth" : "straight"))) };
            tried++;
            var (graph, results) = await Run(nodes);
            if (results[graph.Nodes[^1].Id] is ErrorValue refused)
            {
                // Two far apart may twist too far to be proved sound; never for the names.
                Assert.True(refused.Code is "modeling.loft-not-proved" or "construction.loft-folds", $"{refused.Code}: {refused.Message} / {refused.Detail}");
                continue;
            }

            built++;
            var (part, _) = await Made(nodes);
            Assert.Equal(corners, Joins(part, 0, 25).Count);
            for (var k = 0; k < corners; k++)
            {
                AssertJoined(part, (low[k].X, low[k].Y, 0), (high[k].X, high[k].Y, 25));
            }
        }

        Assert.True(built >= tried * 2 / 3, $"only {built} of {tried} built");
    }

    [Fact]
    public async Task Where_the_corners_differ_the_names_hold_and_the_rest_go_by_how_far_round()
    {
        // A square to a triangle: two corners named, one between them on each side or none.
        var (square, triangle) = (Sketch(Polygon([(-10, -10), (10, -10), (10, 10), (-10, 10)], ("a", 0), ("b", 1))),
                                  Sketch(Polygon([(-8, -8), (8, -8), (0, 8)], ("a", 0), ("b", 1))));
        var (part, _) = await Made(square, triangle, List(At(square, 0), At(triangle, 20)), Loft());
        AssertJoined(part, (-10, -10, 0), (-8, -8, 20));
        AssertJoined(part, (10, -10, 0), (8, -8, 20));

        // One corner opening to two: both names on the triangle's top, a third saying where the loft starts.
        var (open, top) = (Sketch(Polygon([(-10, -10), (10, -10), (10, 10), (-10, 10)], ("a", 2), ("b", 3), ("c", 0))),
                           Sketch(Polygon([(-8, -8), (8, -8), (0, 8)], ("a", 2), ("c", 0)) + "\nb: name l1.end"));
        var (opened, _) = await Made(open, top, List(At(open, 0), At(top, 20)), Loft());
        AssertJoined(opened, (10, 10, 0), (0, 8, 20));
        AssertJoined(opened, (-10, 10, 0), (0, 8, 20));

        // Without the third, where to start can't be told.
        var (two, both) = (Sketch(Polygon([(-10, -10), (10, -10), (10, 10), (-10, 10)], ("a", 2), ("b", 3))), Sketch(Polygon([(-8, -8), (8, -8), (0, 8)], ("a", 2)) + "\nb: name l1.end"));
        Assert.Equal(Lofts.NamesShare, (await Refused(two, both, List(At(two, 0), At(both, 20)), Loft())).Code);
    }

    [Fact]
    public async Task A_point_on_a_circle_is_named_by_a_construction_point_held_there()
    {
        var disc = Sketch("circle c (0, 0) 8\npoint p (0, 8) construction\non p c\nvertical p c.center\na: name p");
        var square = Sketch(Polygon([(-10, -10), (10, -10), (10, 10), (-10, 10)], ("a", 3)));
        var (part, _) = await Made(disc, square, List(At(disc, 0), At(square, 20)), Loft());
        AssertJoined(part, (0, 8, 0), (-10, 10, 20));
    }

    [Fact]
    public async Task Names_go_with_a_sketch_that_is_placed_moved_and_turned_and_through_three_sections_and_a_tip()
    {
        var (one, two, three) = (Sketch(Rectangle(20, ("a", 1))), Sketch(Rectangle(24, ("a", 1))), Sketch(Rectangle(20, ("a", 1))));
        var tip = Node("value.vector", ("x", Mm(10)), ("y", Mm(5)), ("z", Mm(60)));
        var up = At(two, 20);
        var over = At(three, 40);
        var turned = Node("op.rotate", ("shape", Ref(over)), ("axis", AxisOf("Z")), ("angle", Deg(5)));
        var (part, _) = await Made(one, two, three, up, over, turned, List(At(one, 0), Node("op.move", ("shape", Ref(up)), ("by", Vector(1, 0, 0))), Node("op.move", ("shape", Ref(turned)), ("by", Vector(0, 0, 0))), tip), Loft("named", ("between", Choice("straight"))));
        AssertJoined(part, (20, 0, 0), (25, 0, 20));
        var (c, s) = (Math.Cos(Math.PI / 36), Math.Sin(Math.PI / 36));
        AssertJoined(part, (25, 0, 20), (20 * c, 20 * s, 40));
    }

    [Fact]
    public async Task A_bend_joins_each_section_the_right_way_round()
    {
        // A quarter bend, XY to YZ: which way each section turns is seen along the loft, not from its own plane.
        var (one, two) = (Sketch(Polygon([(-5, -5), (5, -5), (5, 5), (-5, 5)], ("a", 0))), Sketch(Polygon([(-5, -5), (5, -5), (5, 5), (-5, 5)], ("a", 3))));
        var placed = At(two, 30, "YZ");
        var (part, _) = await Made(one, two, placed, List(one with { Id = NodeId.New() }, Node("op.move", ("shape", Ref(placed)), ("by", Vector(0, 0, 30)))), Loft("named", ("between", Choice("straight"))));
        Assert.Equal(6, part.Faces().Count);
        Assert.Equal(12, part.Edges().Count);
    }

    [Fact]
    public async Task A_hole_joins_by_its_own_names_and_the_outline_by_shape()
    {
        string Holed(double size, int corner) => Polygon([(-20, -20), (20, -20), (20, 20), (-20, 20)]) + $"""

            line h0 (-{N(size)}, -{N(size)}) ({N(size)}, -{N(size)})
            line h1 ({N(size)}, -{N(size)}) ({N(size)}, {N(size)})
            line h2 ({N(size)}, {N(size)}) (-{N(size)}, {N(size)})
            line h3 (-{N(size)}, {N(size)}) (-{N(size)}, -{N(size)})
            a: name h{corner}.start
            """;
        var (one, two) = (EveryPath(Sketch(Holed(5, 0))), EveryPath(Sketch(Holed(4, 0))));
        var (part, _) = await Made(one, two, List(At(one, 0), At(two, 20)), Loft());
        AssertJoined(part, (-5, -5, 0), (-4, -4, 20));
        AssertJoined(part, (-20, -20, 0), (-20, -20, 20));
        Assert.Equal(8, Joins(part, 0, 20).Count);

        // On the outline of one and the hole of the other: said as that.
        var outline = EveryPath(Sketch(Holed(4, 0).Replace("name h0.start", "name l0.start", StringComparison.Ordinal)));
        Assert.Equal("modeling.loft-tag-loops-differ", (await Refused(one, outline, List(At(one, 0), At(outline, 20)), Loft())).Code);
    }

    private static Node EveryPath(Node sketch)
    {
        var p = Registry.Default[Flow.Sketch].Parameters.First(x => x.Choices?.Any(c => c.Name == "Every closed path") == true);
        return sketch.WithArgument(p.Name, Choice(p.Choices!.First(c => c.Name == "Every closed path").Key));
    }

    [Fact]
    public async Task A_name_lost_on_the_way_is_refused_saying_where()
    {
        var (one, two, none) = (Sketch(Rectangle(20, ("a", 0))), Sketch(Rectangle(30, ("a", 0))), Sketch(Rectangle(30)));
        var missing = await Refused(one, none, List(At(one, 0), At(none, 20)), Loft());
        Assert.Equal(Lofts.NameMissing, missing.Code);
        Assert.Contains("Section 2 has no point named a, which section 1 has", missing.Message, StringComparison.Ordinal);

        Assert.Equal(Lofts.NoNames, (await Refused(none, List(At(none, 0), At(none, 20)), Loft())).Code);

        // A scaled sketch is a new one, which Kerf gives no names: said as that, with what puts them back.
        var scaled = Node("op.scale", ("shape", Ref(two)), ("factor", Plain(2)));
        var lost = await Refused(one, two, scaled, List(At(one, 0), At(scaled, 20)), Loft());
        Assert.Equal(Lofts.NameMissing, lost.Code);
        Assert.Contains("which it dropped", lost.Try, StringComparison.Ordinal);
        Assert.Contains("Name a point", lost.Try, StringComparison.Ordinal);

        // A name each way round that crosses.
        var (forth, back) = (Sketch(Rectangle(20, ("a", 0), ("b", 1), ("c", 2))), Sketch(Rectangle(30, ("a", 0), ("b", 2), ("c", 1))));
        Assert.Equal("modeling.loft-connectors-cross", (await Refused(forth, back, List(At(forth, 0), At(back, 20)), Loft())).Code);
    }

    [Fact]
    public async Task Name_a_point_names_the_corner_where_picked_edges_meet_on_any_sketch()
    {
        // Twice its size, the 30 by 10 rectangle runs to (60, 20).
        var (one, two) = (Sketch(Rectangle(20, ("a", 0))), Sketch(Rectangle(30)));
        var scaled = Node("op.scale", ("shape", Ref(two)), ("factor", Plain(2)));
        var (_, results) = await Run(two, scaled);
        var edges = ((SketchValue)results[scaled.Id]).Sketch.Edges();
        int[] At0(double x, double y) => [.. Enumerable.Range(0, edges.Count).Where(i => new[] { 0.0, 1.0 }.Any(t => edges[i].PositionAt(t).DistanceTo(new Point3D(x, y, 0)) < 1e-6))];
        Node NamePoint(params int[] picked) => Node("sketch.name-point", ("sketch", Ref(scaled)), ("corner", Select("select.edges", Ref(scaled), $".Numbered({string.Join(", ", picked)})")), ("name", new Literal(new TextValue("a"))));
        var named = NamePoint(At0(0, 0));
        var (part, _) = await Made(one, two, scaled, named, List(At(one, 0), At(named, 20)), Loft());
        AssertJoined(part, (0, 0, 0), (0, 0, 20));
        Assert.Equal(6, part.Faces().Count);

        // One edge, two that don't meet, a name that isn't one, and one there already.
        async Task<string> Wrong(Node name, params Node[] after)
        {
            var (g, r) = await Run([two, scaled, name, .. after]);
            return Assert.IsType<ErrorValue>(r[g.Nodes[^1].Id]).Code;
        }

        Assert.Equal(PointNames.NoCorner, await Wrong(NamePoint(At0(0, 0)[0])));
        Assert.Equal(PointNames.NoCorner, await Wrong(NamePoint([.. At0(0, 0), .. At0(60, 20)])));
        Assert.Equal(PointNames.NotAName, await Wrong(named.WithArgument("name", new Literal(new TextValue("1st corner")))));
        var twice = Node("sketch.name-point", ("sketch", Ref(named)), ("corner", Select("select.edges", Ref(named), $".Numbered({string.Join(", ", At0(60, 0))})")), ("name", new Literal(new TextValue("a"))));
        Assert.Equal(PointNames.Twice, await Wrong(named, twice));
        // Edges of another sketch than the one named.
        var other = Sketch(Rectangle(30));
        Assert.Equal(PointNames.NoCorner, await Wrong(other, Node("sketch.name-point", ("sketch", Ref(other)), ("corner", Select("select.edges", Ref(scaled), ".Numbered(0, 1)")))));
    }

    [Fact]
    public async Task An_edit_keeps_a_name_on_its_point_or_says_it_is_gone()
    {
        var below = Sketch(Rectangle(20, ("a", 0)));
        async Task<Value> With(Node above) => await Run(below, above, List(At(below, 0), At(above, 20)), Loft()) is var (g, r) ? r[g.Nodes[^1].Id] : null!;

        // The lines in another order, one drawn the other way, and the corner dragged: the same point still.
        var text = "line l2 (30, 10) (0, 10)\nline l0 (-5, 0) (30, 0)\nline l3 (-5, 0) (0, 10)\nline l1 (30, 0) (30, 10)\na: name l0.start";
        AssertJoined(((PartValue)await With(Sketch(text))).Part, (0, 0, 0), (-5, 0, 20));

        // A corner put into the side after it: the name keeps to its point, and the others go by how far round.
        var added = Sketch(Polygon([(0, 0), (15, -3), (30, 0), (30, 10), (0, 10)], ("a", 0)));
        AssertJoined(((PartValue)await With(added)).Part, (0, 0, 0), (0, 0, 20));

        // Its line deleted takes its name with it, and the loft says so.
        var above = Sketch(Rectangle(30, ("a", 0)));
        var gone = SketchNodes.Without(above, SketchNodes.NodesOf(above).First(n => n.Name == "l0").Id);
        Assert.DoesNotContain(SketchNodes.NodesOf(gone), n => n.Name == "a");
        var (closed, problem) = SketchNodes.Add(gone, ["line again (0, 0) (30, 0)"]);
        Assert.Null(problem);
        Assert.Equal(Lofts.NameMissing, Assert.IsType<ErrorValue>(await With(closed!)).Code);

        // Two names on two sections, and one taken off.
        Assert.Equal(Lofts.NameMissing, Assert.IsType<ErrorValue>(await With(Sketch(Rectangle(30, ("b", 0))))).Code);
    }

    [Theory]
    [InlineData("a: name mid", PointNames.OffSketch)] // a construction point off the outline
    [InlineData("a: name l0", "swarf.drawing")] // a line isn't a point
    [InlineData("name l0.start", "swarf.drawing")] // no name
    [InlineData("a b: name l0.start", "swarf.drawing")]
    [InlineData("_a: name l0.start", "swarf.drawing")]
    [InlineData("a: name x-axis", "swarf.drawing")]
    public async Task A_name_with_nowhere_to_go_is_its_nodes_error_and_the_sketchs(string line, string code)
    {
        var sketch = Sketch(Rectangle(20) + "\npoint mid (10, 5) construction\n" + line);
        var (_, results) = await Run(sketch);
        var name = SketchNodes.NodesOf(sketch)[^1];
        Assert.Equal(code, Assert.IsType<ErrorValue>(results[sketch.Id]).Code);
        Assert.Equal(code, Assert.IsType<ErrorValue>(results[name.Id]).Code);
        Assert.IsNotType<ErrorValue>(results[SketchNodes.NodesOf(sketch)[0].Id] is ErrorValue { IsNotRun: true } ? new BooleanValue(true) : results[SketchNodes.NodesOf(sketch)[0].Id]);
    }

    [Fact]
    public async Task A_name_changes_nothing_else_of_the_sketch_and_survives_the_text_form()
    {
        var text = Sketching.Drawing.Rectangle + "\na: name bottom.end\n";
        var (plain, named) = (Sketch(Sketching.Drawing.Rectangle), Sketch(text));
        var (_, results) = await Run(plain, named);
        var (p, n) = ((SketchValue)results[plain.Id], (SketchValue)results[named.Id]);
        Assert.Equal(p.Sketch.Area, n.Sketch.Area);
        Assert.Equal(p.Summary, n.Summary);
        Assert.Empty(n.Warnings);
        Assert.Equal(["a"], n.Sketch.Tags);
        Assert.Contains("a: name bottom.end", SketchNodes.Text(named).Text, StringComparison.Ordinal);
        // Read back over itself, every node keeps its id.
        var (again, problem) = SketchNodes.WithText(named, SketchNodes.Text(named).Text);
        Assert.Null(problem);
        Assert.Equal(SketchNodes.NodesOf(named).Select(x => x.Id), SketchNodes.NodesOf(again!).Select(x => x.Id));
        // Two of one name are refused, as any two names in a sketch are.
        Assert.NotNull(SketchNodes.WithText(named, text + "a: name bottom.start").Problem);
    }

    [Fact]
    public async Task Names_a_loft_does_not_join_by_are_said_and_a_loft_with_none_says_nothing()
    {
        var (one, two, plain) = (Sketch(Rectangle(20, ("a", 0))), Sketch(Rectangle(30, ("a", 0))), Sketch(Rectangle(30)));
        var (_, value) = await Made(one, two, List(At(one, 0), At(two, 20)), Loft("shape"));
        Assert.Equal(Lofts.NamesUnused, Assert.Single(value.Warnings).Code);
        Assert.Contains("At named points", value.Warnings[0].Try, StringComparison.Ordinal);
        var (_, quiet) = await Made(one, plain, List(At(one, 0), At(plain, 20)), Loft("drawn"));
        Assert.Empty(quiet.Warnings);
    }

    [Fact]
    public async Task Names_hold_inside_a_group_a_loop_and_a_function_and_saved_and_reopened()
    {
        // A group's own sketches.
        var (one, two) = (Sketch(Rectangle(20, ("a", 0))), Sketch(Rectangle(30, ("a", 0))));
        var grouped = Node(Flow.Group).WithBlocks(Block.Of("nodes", one, two, List(At(one, 0), At(two, 20)), Loft()));
        var (inside, made) = await Run(grouped);
        Assert.Equal(5000, ((PartValue)((GroupValue)made[inside.Nodes[^1].Id]).Shape!).Part.Volume, 6);

        // Section 2 handed on through a loop that moves it up a step at a time, and through a function's input.
        var loop = Node(Flow.Repeat, ("count", Plain(4)), ("from", Ref(two)));
        loop = loop.WithBlocks(Block.Of("body", Node("op.move", ("shape", Ref(loop)), ("by", Vector(0, 0, 5)))));
        Assert.Equal(5000, (await Made(one, two, loop, List(At(one, 0), Node("op.move", ("shape", Ref(loop)), ("by", Vector(0, 0, 0)))), Loft())).Part.Volume, 6);

        var lift = new Function("fn.lift", "Lift", SchematiqList.Create(new FunctionInput("profile", ValueKind.Sketch)),
            Body(Node("op.move", ("shape", new Input("profile")), ("by", Vector(0, 0, 20)))));
        var called = Graphs.Node.Create("fn.lift", 1, ("profile", Ref(two)));
        var graph = Linked(one, two, called, List(At(one, 0), Node("op.move", ("shape", Ref(called)), ("by", Vector(0, 0, 0)))), Loft()) with { Functions = SchematiqList.Create(lift) };
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.Equal(5000, Assert.IsType<PartValue>(results[graph.Nodes[^1].Id]).Part.Volume, 6);
        Assert.Equal(5000, Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph))).Volume, 6);

        var written = Files.GraphFile.Write(graph);
        var read = Files.GraphFile.Read(written);
        Assert.Equal(written, Files.GraphFile.Write(read));
        var again = await new Evaluator().Evaluate(read, TestContext.Current.CancellationToken);
        Assert.Equal(5000, Assert.IsType<PartValue>(again[read.Nodes[^1].Id]).Part.Volume, 6);
    }

    // The edges of a node's sketch that end nearest a place, as a corner to name.
    private static async Task<Node> NamedNear(Node sketch, string name, double x, double y)
    {
        var (_, results) = await Run(sketch);
        var edges = ((SketchValue)results[sketch.Id]).Sketch.Edges();
        var ends = edges.SelectMany(e => new[] { e.PositionAt(0), e.PositionAt(1) }).ToList();
        var nearest = ends.MinBy(p => p.DistanceTo(new Point3D(x, y, 0)));
        var picked = Enumerable.Range(0, edges.Count).Where(i => new[] { 0.0, 1.0 }.Any(t => edges[i].PositionAt(t).DistanceTo(nearest) < 1e-6));
        return Node("sketch.name-point", ("sketch", Ref(sketch)), ("corner", Select("select.edges", Ref(sketch), $".Numbered({string.Join(", ", picked)})")), ("name", new Literal(new TextValue(name))));
    }

    [Fact]
    public async Task Text_joins_at_a_corner_named_after_it_and_an_edit_that_moves_it_is_said()
    {
        Node Letter(string text, double size) => Node("sketch.text", ("text", new Literal(new TextValue(text))), ("size", Mm(size)));
        var (small, large) = (Letter("L", 10), Letter("L", 16));
        var (a, b) = (await NamedNear(small, "a", -50, -50), await NamedNear(large, "a", -50, -50));
        var (part, _) = await Made(small, large, a, b, List(At(a, 0), At(b, 20)), Loft());
        Assert.Equal(6, Joins(part, 0, 20).Count);
        Assert.Equal(8, part.Faces().Count);

        // The letter changed: the edges remembered by number are others now, so it is a warning or an error, never quiet.
        var changed = large.WithArgument("text", new Literal(new TextValue("E")));
        var (graph, results) = await Run(small, changed, a, b, List(At(a, 0), At(b, 20)), Loft());
        Assert.True(results[b.Id] is ErrorValue || results[b.Id].Warnings.Count > 0, "an edit under a pick by number was quiet");
    }

    [Fact]
    public async Task An_imported_drawing_joins_at_a_corner_named_after_it()
    {
        var drawing = Node(BuiltIn.ImportDrawingId, ("file", new Literal(ImportFiles.Embedded("r.svg", System.Text.Encoding.UTF8.GetBytes(
            """<svg xmlns="http://www.w3.org/2000/svg" width="100mm" height="50mm" viewBox="0 0 100 50"><rect x="0" y="0" width="30" height="10"/></svg>""")))));
        // SVG's Y runs down: the rectangle is from (0, -10) to (30, 0).
        var (below, named) = (Sketch(Polygon([(0, -10), (20, -10), (20, 0), (0, 0)], ("a", 0))), await NamedNear(drawing, "a", 0, -10));
        var nodes = new[] { below, drawing, named, List(At(below, 0), At(named, 20)), Loft() };
        var (graph, results) = await Run(nodes);
        var part = Assert.IsType<PartValue>(results[graph.Nodes[^1].Id]).Part;
        Assert.Equal(5000, part.Volume, 6);
        AssertJoined(part, (0, -10, 0), (0, -10, 20));
    }

    [Fact]
    public async Task A_section_suppressed_is_left_out_and_the_rest_still_join()
    {
        var (one, two, three) = (Sketch(Rectangle(20, ("a", 0))), Sketch(Rectangle(24)) with { Suppressed = true }, Sketch(Rectangle(30, ("a", 0))));
        var (part, _) = await Made(one, three, List(At(one, 0), two, At(three, 20)), Loft());
        Assert.Equal(5000, part.Volume, 6);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    public async Task Random_sections_with_different_corners_keep_every_named_pair_in_the_solid(int seed)
    {
        var random = new Random(seed);
        var built = 0;
        for (var n = 0; n < 12; n++)
        {
            List<(double X, double Y)> Round(int corners) => [.. Enumerable.Range(0, corners).Select(k =>
            {
                var angle = 2 * Math.PI * (k + 0.2 * random.NextDouble()) / corners;
                var r = 10 + 2 * random.NextDouble();
                return (Math.Round(r * Math.Cos(angle), 3), Math.Round(r * Math.Sin(angle), 3));
            })];
            var (low, high) = (Round(random.Next(3, 8)), Round(random.Next(3, 8)));
            // As many names as either allows, in order round both.
            var count = random.Next(1, Math.Min(low.Count, high.Count) + 1);
            int[] Some(int of) => [.. Enumerable.Range(0, of).OrderBy(_ => random.Next()).Take(count).Order()];
            var (from, to) = (Some(low.Count), Some(high.Count));
            var (below, above) = (Sketch(Polygon(low, [.. from.Select((c, m) => ($"p{m}", c))])), Sketch(Polygon(high, [.. to.Select((c, m) => ($"p{m}", c))])));
            var nodes = new[] { below, above, List(At(below, 0), At(above, 40)), Loft() };
            var (graph, results) = await Run(nodes);
            if (results[graph.Nodes[^1].Id] is ErrorValue refused)
            {
                Assert.True(refused.Code is "modeling.loft-not-proved" or "construction.loft-folds", $"{refused.Code}: {refused.Message} / {refused.Detail}");
                continue;
            }

            built++;
            var (part, _) = await Made(nodes);
            for (var m = 0; m < count; m++)
            {
                AssertJoined(part, (low[from[m]].X, low[from[m]].Y, 0), (high[to[m]].X, high[to[m]].Y, 40));
            }
        }

        Assert.True(built >= 6, $"only {built} of 12 built");
    }

    // ----- Bends of three sections and more

    private static readonly (double X, double Y)[] Low = [(-3, -3), (0, -3.2), (3, -3), (3.2, 2.8), (0, 3.3), (-3.2, 2.5)];
    private static readonly (double X, double Y)[] High = [(-3, -3), (2.4, -3.2), (3, -3), (3.2, -2), (0, 3.3), (-1, 2.9)];

    // A section turned about Y and moved, and where a corner of it then is.
    private static (Node[] Nodes, Node Item, Func<(double X, double Y), Point3D> At) Bent(Node sketch, double x, double z, double degrees)
    {
        var turned = Node("op.rotate", ("shape", Ref(sketch)), ("axis", AxisOf("Y")), ("angle", Deg(degrees)));
        var angle = degrees * Math.PI / 180;
        return ([turned], Node("op.move", ("shape", Ref(turned)), ("by", Vector(x, 0, z))), c => new(c.X * Math.Cos(angle) + x, c.Y, -c.X * Math.Sin(angle) + z));
    }

    [Theory]
    [InlineData(10, 60, 20)]
    [InlineData(40, 28, 90)] // an elbow: section 2 faces away from the straight line to section 3
    [InlineData(40, 35, 80)]
    [InlineData(-40, 28, -90)]
    public async Task Round_an_elbow_every_corner_between_names_joins_its_own(double x, double z, double degrees)
    {
        foreach (var names in new (string, int)[][] { [("a", 0)], [("a", 0), ("b", 2)], [("a", 0), ("b", 3)], [("a", 0), ("b", 2), ("c", 4)] })
        {
            var (one, three) = (Sketch(Polygon(Low, names)), Sketch(Polygon(High, names)));
            var (nodes, item, at) = Bent(three, x, z, degrees);
            var (part, _) = await Made([one, three, .. nodes, List(At(one, 0), At(one, 30), item), Loft()]);
            // Each of Kerf's warnings kept once by the code, however the loft was come by.
            var codes = SaidByTheCode(Linked([one, three, .. nodes, List(At(one, 0), At(one, 30), item), Loft()])).Where(c => c.StartsWith("modeling.", StringComparison.Ordinal)).ToList();
            Assert.Equal(codes.Distinct().Count(), codes.Count);
            for (var k = 0; k < 6; k++)
            {
                Assert.True(Runs(part, new(Low[k].X, Low[k].Y, 0), new(Low[k].X, Low[k].Y, 30)), $"{names.Length} names: corner {k} of 1 to 2");
                Assert.True(Runs(part, new(Low[k].X, Low[k].Y, 30), at(High[k])), $"{names.Length} names: corner {k} of 2 to 3");
            }
        }
    }

    [Fact]
    public async Task Bends_of_quadrilaterals_with_one_name_join_all_four_corners_or_are_refused_for_their_shape()
    {
        (double X, double Y)[] quad = [(-2, -2), (2.2, -1.8), (1.9, 2.1), (-1.7, 2)];
        var (built, crossed) = (0, new List<string>());
        foreach (var (x, z) in new (double, double)[] { (40, 28), (40, 31), (20, 32), (30, 45), (25, 60), (-30, 40), (45, 25), (15, 50) })
        {
            foreach (var degrees in new double[] { 30, 60, 90, 110 })
            {
                foreach (var between in new[] { "smooth", "straight" })
                {
                    var sketch = Sketch(Polygon(quad, ("a", 0)));
                    var (nodes, item, at) = Bent(sketch, x, z, x < 0 ? -degrees : degrees);
                    Node[] all = [sketch, .. nodes, List(At(sketch, 0), At(sketch, 30), item), Loft("named", ("between", Choice(between)))];
                    var (graph, results) = await Run(all);
                    if (results[graph.Nodes[^1].Id] is ErrorValue error)
                    {
                        if (error.Code is "modeling.loft-connectors-cross" or Lofts.NamesMissed)
                        {
                            crossed.Add($"({x}, {z}) {degrees} {between}: {error.Code}");
                        }

                        continue;
                    }

                    built++;
                    var part = ((PartValue)results[graph.Nodes[^1].Id]).Part;
                    Assert.All(quad, c => Assert.True(Runs(part, new(c.X, c.Y, 30), at(c)), $"({x}, {z}) {degrees} {between}: {c}"));
                }
            }
        }

        Assert.True(crossed.Count == 0, string.Join("\n", crossed));
        Assert.True(built >= 30, $"only {built} built");
    }

    [Fact]
    public async Task Where_a_path_turns_back_on_itself_the_corners_are_right_or_the_loft_is_refused()
    {
        // The neighbours of the middle section at one place but for a little, or level with it: which way is along the loft
        // there is as good as nothing, so nothing of Swarf's may settle it.
        (double X, double Y)[] quad = [(-2, -2), (2.2, -1.8), (1.9, 2.1), (-1.7, 2)];
        foreach (var (x, z, degrees) in new (double, double, double)[] { (0.01, 0.01, 180), (12, 0, 180), (12, 0.5, 175), (30, 30, 180), (30, 1, 0), (30, 30, 1), (0, 1, 5) })
        {
            foreach (var names in new (string, int)[][] { [("a", 0)], [("a", 0), ("b", 2)] })
            {
                var sketch = Sketch(Polygon(quad, names));
                var (nodes, item, at) = Bent(sketch, x, z, degrees);
                var (graph, results) = await Run([sketch, .. nodes, List(At(sketch, 0), At(sketch, 30), item), Loft()]);
                if (results[graph.Nodes[^1].Id] is PartValue { Part: var part })
                {
                    // In order one way round or the other, as Kerf ran it; never one corner this way and one that.
                    var straight = quad.All(c => Runs(part, new(c.X, c.Y, 30), at(c)));
                    var round = Enumerable.Range(0, 4).All(k => Runs(part, new(quad[k].X, quad[k].Y, 30), at(quad[(4 - k) % 4])));
                    Assert.True(straight || round, $"({x}, {z}) {degrees}, {names.Length} names");
                }
            }
        }
    }

    // ----- What a step drops, and what else is at a corner

    [Theory]
    [InlineData("scale")]
    [InlineData("round")]
    [InlineData("offset")]
    [InlineData("cut")]
    [InlineData("join")]
    [InlineData("intersect")]
    [InlineData("regions")]
    [InlineData("move")]
    [InlineData("place")]
    public async Task A_step_that_makes_a_new_sketch_notes_which_names_it_dropped_and_one_that_places_it_says_nothing(string step)
    {
        var sketch = Sketch(Rectangle(20, ("front", 0), ("back", 2)));
        var other = Sketch("circle c (10, 5) 2");
        var made = step switch
        {
            "scale" => Node("op.scale", ("shape", Ref(sketch)), ("factor", Plain(1.5))),
            "round" => Node("sketch.round-corners", ("sketch", Ref(sketch)), ("radius", Mm(1))),
            "offset" => Node("op.offset", ("shape", Ref(sketch)), ("distance", Mm(1))),
            "regions" => Node("sketch.regions", ("curves", Ref(sketch))),
            "move" => Node("op.move", ("shape", Ref(sketch)), ("by", Vector(1, 2, 3))),
            "place" => At(sketch, 5),
            _ => Node($"op.{step}", ("target", Ref(sketch)), ("tool", Ref(other))),
        };
        var (graph, results) = await Run(sketch, other, made);
        var value = Assert.IsType<SketchValue>(results[made.Id]);
        var dropped = value.Warnings.Where(w => w.Code == PointNames.Dropped).ToList();
        if (step is "move" or "place")
        {
            Assert.Empty(dropped);
            Assert.Equal(["back", "front"], value.Sketch.Tags.Order());
        }
        else
        {
            var note = Assert.Single(dropped);
            Assert.Contains("back, front", note.Message, StringComparison.Ordinal);
            Assert.True(note.Note);
        }

        // The code keeps warnings, never notes.
        Assert.DoesNotContain(PointNames.Dropped, SaidByTheCode(graph));

        // A sketch with no names says nothing of them.
        var plain = Sketch(Rectangle(20));
        Assert.DoesNotContain((await Run(plain, Node("op.scale", ("shape", Ref(plain)), ("factor", Plain(1.5))))).Results.Values, v => v.Warnings.Any(w => w.Code == PointNames.Dropped));
    }

    private const string BackGone = "Wider dropped the name back from the points of this loft's sections, so it joins them without it.";

    [Fact]
    public async Task A_loft_at_named_points_says_which_names_its_sections_lost_on_the_way_and_where()
    {
        async Task<IReadOnlyList<Notice>> Says(params Node[] nodes)
        {
            var (graph, results) = await Run(nodes);
            var value = Assert.IsType<PartValue>(results[graph.Nodes[^1].Id]);
            var said = value.Warnings.Where(w => w.Code == Lofts.NamesDropped).ToList();
            Assert.All(said, w => Assert.False(w.Note));
            // The code says the same words, or as little.
            var kept = new List<IReadOnlyList<string>>();
            ExportSweep.Build([CSharpExport.Export(graph)], null, words: kept);
            Assert.Equal(said.Count, kept.Single().Count(w => w.Contains(Lofts.NamesDropped, StringComparison.Ordinal)));
            Assert.All(said, w => Assert.Contains(kept.Single(), k => k.Contains(w.Message, StringComparison.Ordinal)));
            return said;
        }

        Node Named(Node of, string name) => Node("sketch.name-point", ("sketch", Ref(of)), ("corner", Select("select.edges", Ref(of), ".Numbered(0, 1)")), ("name", new Literal(new TextValue(name))));
        var one = Sketch(Rectangle(20, ("front", 0)));
        var both = Sketch(Rectangle(20, ("front", 0), ("back", 2)));
        var wider = Node("op.scale", ("shape", Ref(both)), ("factor", Plain(1.5))).Named("Wider");

        // Named again with one of its two names, moved and placed on the way: the other is told of, by the step that dropped it.
        var front = Named(wider, "front");
        var moved = Node("op.move", ("shape", Ref(front)), ("by", Vector(1, 0, 0)));
        // The corner named again need not be the same one: which names there are is what is asked here.
        Assert.Equal(BackGone, Assert.Single(await Says(one, both, wider, front, moved, List(At(one, 0), At(moved, 20)), Loft())).Message);

        // Every name given again: nothing. The step's own note stays with the step.
        var back = Node("sketch.name-point", ("sketch", Ref(front)), ("corner", Select("select.edges", Ref(front), ".Numbered(2, 3)")), ("name", new Literal(new TextValue("back"))));
        var whole = await Run(both, wider, front, back, List(At(both, 0), At(back, 20)), Loft());
        Assert.DoesNotContain(whole.Results[whole.Graph.Nodes[^1].Id].Warnings, w => w.Code == Lofts.NamesDropped);

        // A loft that joins by shape has no use for them; and one only of sections named before the step isn't told.
        Assert.Empty(await Says(one, both, wider, List(At(one, 0), At(wider, 20)), Loft("shape")));
        Assert.Empty(await Says(one, both, wider, List(At(one, 0), At(one, 20)), Loft()));

        // Dropped from one section and still on another is refused, as before; and so is no name left at all.
        Assert.Equal("swarf.loft-name-missing", (await Refused(one, both, wider, front, List(At(both, 0), At(front, 20)), Loft())).Code);
        Assert.Equal("swarf.loft-no-names", (await Refused(both, wider, List(At(wider, 0), At(wider, 20)), Loft())).Code);

        // A step given an edge of a sketch, and not the sketch, makes a new sketch of it all the same: its own names go, and those
        // lost before it are still told of.
        foreach (var on in new[] { both, wider })
        {
            var round = Node("sketch.full-round", ("edge", Select("select.edges", Ref(on), ".GroupBy(Axis.X).Last()")), ("hollow", new Literal(new BooleanValue(false)))).Named("Rounded");
            var given = Named(round, "front");
            Assert.Equal(on == both ? BackGone.Replace("Wider", "Rounded", StringComparison.Ordinal) : BackGone,
                Assert.Single(await Says(both, wider, round, given, List(At(given, 0), At(given, 20)), Loft())).Message);
        }

        // A step with no name of its own is said by what it does, and the same step twice once.
        var bare = Node("op.scale", ("shape", Ref(both)), ("factor", Plain(1.5)));
        var again = Named(bare, "front");
        Assert.StartsWith("The Scale dropped the name back from", Assert.Single(await Says(both, bare, again, List(At(again, 0), At(again, 20)), Loft())).Message);
    }

    [Fact]
    public async Task A_loft_told_of_a_dropped_name_is_told_afresh_when_the_step_is_renamed_or_the_name_given_back()
    {
        var both = Sketch(Rectangle(20, ("front", 0), ("back", 2)));
        var wider = Node("op.scale", ("shape", Ref(both)), ("factor", Plain(1.5))).Named("Wider");
        var front = Node("sketch.name-point", ("sketch", Ref(wider)), ("corner", Select("select.edges", Ref(wider), ".Numbered(0, 1)")), ("name", new Literal(new TextValue("front"))));
        var loft = Loft();
        var graph = Linked(both, wider, front, List(At(front, 0), At(front, 20)), loft);
        var evaluator = new Evaluator();
        var token = TestContext.Current.CancellationToken;
        async Task<string> Said(Graph g) => Assert.Single((await evaluator.Evaluate(g, token))[loft.Id].Warnings, w => w.Code == Lofts.NamesDropped).Message;
        Assert.Equal(BackGone, await Said(graph));
        Assert.Equal(BackGone.Replace("Wider", "Bigger", StringComparison.Ordinal), await Said(graph.Replace(wider.Named("Bigger"))));
    }

    [Fact]
    public async Task An_open_curve_that_starts_at_a_named_corner_is_no_second_point()
    {
        foreach (var open in new[] { "line t (0, 0) (-5, -5)", "line t (-5, -5) (0, 0)" })
        {
            foreach (var first in new[] { true, false })
            {
                var text = Rectangle(20, ("a", 0));
                var one = Sketch(first ? open + "\n" + text : text + "\n" + open);
                var two = Sketch(Rectangle(30, ("a", 0)));
                var (part, _) = await Made(one, two, List(At(one, 0), At(two, 20)), Loft());
                Assert.Equal(5000, part.Volume, 6);
                AssertJoined(part, (0, 0, 0), (0, 0, 20));
            }
        }
    }

    [Theory]
    [InlineData("line l0 (0, 0) (10, 0)\na: name l0.start")]
    [InlineData("")]
    [InlineData("point p (0, 0)\npoint q (5, 5)")]
    public async Task A_section_with_no_face_is_refused_alike_by_the_node_and_the_code(string text)
    {
        var (one, none) = (Sketch(Rectangle(20, ("a", 0))), Sketch(text));
        Assert.Equal("swarf.no-faces", (await RefusedAnyhow(one, none, List(At(one, 0), At(none, 20)), Loft())).Code);
        Assert.Equal("swarf.no-faces", (await RefusedAnyhow(one, none, List(At(one, 0), At(none, 20)), Loft("shape"))).Code);
    }

    // As Refused, for an error whose words say what to do themselves.
    private static async Task<ErrorValue> RefusedAnyhow(params Node[] nodes)
    {
        var (graph, results) = await Run(nodes);
        var error = Assert.IsType<ErrorValue>(results[graph.Nodes[^1].Id]);
        var thrown = Record.Exception(() => ExportTests.Run(CSharpExport.Export(graph)));
        while (thrown is System.Reflection.TargetInvocationException { InnerException: { } inner })
        {
            thrown = inner;
        }

        Assert.Equal(error.Code, thrown?.GetType().GetProperty("Code")?.GetValue(thrown) as string ?? $"{thrown}");
        return error;
    }

    [Fact]
    public async Task A_name_on_a_patterns_copy_no_longer_made_is_refused_alike_by_the_node_and_the_code()
    {
        string Row(int count) => $"line a1 (0, 0) (5, 0)\nline a2 (5, 0) (5, 5)\nline a3 (5, 5) (0, 0)\npattern-line pp of a1 a2 a3 count {count} spacing 10\nn: name pp[2]/a1.end";
        var (_, made) = await Run(Sketch(Row(3)));
        Assert.Equal(["n"], Assert.IsType<SketchValue>(made.Values.First(v => v is SketchValue or ErrorValue)).Sketch.Tags);
        Assert.Equal("swarf.copy-gone", (await RefusedAnyhow(Sketch(Row(2)))).Code);
    }

    [Fact]
    public async Task A_name_is_one_whatever_its_letters_case_and_of_the_same_characters_everywhere()
    {
        Assert.Null(PointNames.Problem("a_1"));
        Assert.NotNull(PointNames.Problem("a-b"));
        var sketch = Sketch(Rectangle(20, ("a", 0)));
        var named = Node("sketch.name-point", ("sketch", Ref(sketch)), ("corner", Select("select.edges", Ref(sketch), ".Numbered(0, 1)")), ("name", new Literal(new TextValue("A"))));
        Assert.Equal(PointNames.Twice, (await Refused(sketch, named)).Code);

        // Two sections whose names differ only so: said as that.
        var other = Sketch(Rectangle(30, ("A", 0)));
        var refused = await Refused(sketch, other, List(At(sketch, 0), At(other, 20)), Loft());
        Assert.Equal(Lofts.NameMissing, refused.Code);
        Assert.Contains("written the same", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_loft_that_twists_suggests_naming_its_corners_only_where_it_has_some()
    {
        // The quarter bend with its corners a quarter round: it folds, and at names the advice is to check them.
        var (one, two) = (Sketch(Polygon([(-5, -5), (5, -5), (5, 5), (-5, 5)], ("a", 0))), Sketch(Polygon([(-5, -5), (5, -5), (5, 5), (-5, 5)], ("a", 1))));
        var placed = At(two, 30, "YZ");
        var list = List(At(one, 0), Node("op.move", ("shape", Ref(placed)), ("by", Vector(0, 0, 30))));
        Assert.Contains("each name is on the corner you mean", (await Refused(one, two, placed, list, Loft("named", ("between", Choice("straight"))))).Try, StringComparison.Ordinal);

        // The same drawn from a corner a quarter round, joined in drawing order: naming them is what would mend it.
        var from = Sketch(Polygon([(5, -5), (5, 5), (-5, 5), (-5, -5)]));
        var plain = Sketch(Polygon([(-5, -5), (5, -5), (5, 5), (-5, 5)]));
        var over = At(from, 30, "YZ");
        var drawn = await Refused(plain, from, over, List(At(plain, 0), Node("op.move", ("shape", Ref(over)), ("by", Vector(0, 0, 30)))), Loft("drawn", ("between", Choice("straight"))));
        Assert.Contains("set Join corners to At named points", drawn.Try, StringComparison.Ordinal);
    }
}
