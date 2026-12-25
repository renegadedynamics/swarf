using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Patch and Enclose (step 14 of docs/kerf-features.md), each case built by the graph, from its file read back and by its
/// exported C#, which must agree. Sizes are held to exact ones where there are any, and closeness is measured apart from what is said of it.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(20, "Many cases, each built in the graph, from its file and in compiled C# (23 December 2026).")]
public sealed class PatchTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const string Highest = ".GroupBy(Axis.Z).Last()", Lowest = ".GroupBy(Axis.Z).First()", Middle = ".GroupBy(Axis.Z)[1]", Round = ".Where(GeomType.Cylinder)", Slope = ".Where(GeomType.Cone)";

    private static Node Listed(params Node[] items) => Node("value.list").WithBlocks(Block.Of("items", items));

    private static Selector Edges(Node of, string steps) => Select("select.edges", Ref(of), steps);

    private static Selector Faces(Node of, string steps) => Select("select.faces", Ref(of), steps);

    private static Node PickEdges(Node of, string steps) => Node("select.edges", ("select", Edges(of, steps)));

    private static Node PickFaces(Node of, string steps) => Node("select.faces", ("select", Faces(of, steps)));

    // Each stands on XY, so its top is at its height.
    private static Node Block20(string name = "box") => Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(20))).Named(name);

    private static Node Can() => Node("part.cylinder", ("diameter", Mm(20)), ("height", Mm(20))).Named("can");

    private static Node Cone(double foot = 20) => Node("part.cone", ("diameter", Mm(foot)), ("tip", Mm(10)), ("height", Mm(10))).Named("cone");

    private static Node Patch(Argument edges, params (string, Argument)[] given) => Node("op.patch", [("edges", edges), .. given]).Named("patch");

    private static Node CarryOn(Node solid, string faces, params (string, Argument)[] given) =>
        Patch(Edges(solid, Highest), [("beside", Choice("tangent")), ("faces", Faces(solid, faces)), .. given]);

    private static (string, Argument) Through(params (double X, double Y, double Z)[] at) => ("points", new ArgumentList([.. at.Select(p => (Argument)Vector(p.X, p.Y, p.Z))]));

    private static Node Enclose(params (string, Argument)[] given) => Node("op.enclose", [("faces", Up), .. given]);

    private static Node Moved(Node of, double x, double y, double z) => Node("op.move", ("shape", Ref(of)), ("by", Vector(x, y, z)));

    private static Node Push(Node item) => Node("list.push", ("list", Up), ("item", Ref(item)));

    private static Node Loop(params (double X, double Y, double Z)[] at) =>
        Node("curve.polyline", ("points", new ArgumentList([.. at.Select(p => (Argument)Vector(p.X, p.Y, p.Z))])), ("ends", Choice("closed")));

    // The last node's value, the same from its file read back, and the same from its exported code, with the same warnings and codes.
    private static Task<Value> Last(params Node[] nodes) => Of(Linked(nodes));

    private static async Task<Value> Of(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        var value = results[graph.Nodes[^1].Id];
        var said = new List<IReadOnlyList<string>>();
        var built = ExportSweep.Build([CSharpExport.Export(graph)], said)[0];
        Assert.False(built is InvalidProgramException, $"The code doesn't compile: {built}");
        Assert.True(ExportSweep.Same(value, built, out var why, ExportSweep.Warned(results)), why);
        if (value is ErrorValue error)
        {
            // An input out of its range says what it must be, and that is what to try.
            Assert.False(string.IsNullOrEmpty(error.Try) && error.Code != "swarf.wrong-argument", $"{error.Code}: {error.Message} says nothing to try");
            return error;
        }

        Assert.All(value.Warnings.Where(w => w.Code != BuiltIn.NotRemembered), w => Assert.Contains(w.Code, said[0]));
        var again = GraphFile.Read(GraphFile.Write(graph));
        Assert.True(ExportSweep.Same((await new Evaluator().Evaluate(again, Token))[again.Nodes[^1].Id], built, out why), $"Read again: {why}");
        return value;
    }

    private static string Words(Value v) => v is ErrorValue e ? $"{e.Code}: {e.Message} / {e.Try} / {e.Detail}" : v.Summary;

    private static SurfaceValue SurfaceOf(Value v) => v as SurfaceValue ?? throw new Xunit.Sdk.XunitException($"Not a surface: {Words(v)}");

    private static Part PartOf(Value v) => v is PartValue { Part: { IsValid: true } part } ? part : throw new Xunit.Sdk.XunitException($"Not a solid: {Words(v)}");

    private static ErrorValue ErrorOf(Value v) => v as ErrorValue ?? throw new Xunit.Sdk.XunitException($"Not an error: {Words(v)}");

    private static List<string> Said(Value v) => [.. v.Warnings.Select(w => w.Code).Where(c => c != BuiltIn.NotRemembered)];

    private static string Figure(Value v, string name) => SurfaceOf(v).Figures.Single(f => f.Name == name).Text(Settings.Default);

    private static Vector3D Facing(Value v) => SurfaceOf(v).Shown.Faces()[0].NormalAt();

    // ----- Patch

    [Fact]
    public async Task One_pick_of_a_boxs_top_edges_covers_it_and_thickens_upwards()
    {
        var box = Block20();
        var made = await Last(box, Patch(Edges(box, Highest)));
        Assert.Equal(400, SurfaceOf(made).Area, 9);
        Assert.Equal(1, Facing(made).Z, 9);
        Assert.Equal("flat", Figure(made, "Shape"));
        Assert.Empty(Said(made));
        var lid = PartOf(await Last(box, Patch(Edges(box, Highest)), Node("op.thicken", ("faces", Up), ("thickness", Mm(2)), ("direction", Choice("out")))));
        Assert.Equal(800, lid.Volume, 6);
        Assert.Equal(22, lid.Bounds().Value.Maximum.Z, 6);
    }

    // The thin plate through a point over a circle's middle is known exactly: w = h(1 - r² + r² ln r²/2), so it holds 3/8 π R² h.
    [Fact]
    public async Task A_dome_through_a_point_closes_a_can_at_its_exact_volume()
    {
        var can = Can();
        const double cap = 0.375 * Math.PI * 100 * 5, whole = Math.PI * 100 * 20;
        Node Dome(double z) => Patch(Edges(can, Highest), Through((0, 0, z)));
        var dome = await Last(can, Dome(25));
        Assert.Equal("curved, rising about 5 mm past its edges", Figure(dome, "Shape"));
        Assert.Empty(Said(dome));
        var face = (Kerf.Topology.Shape)SurfaceOf(dome).Shown.Faces()[0];
        Assert.True(face.DistanceTo(new Point3D(0, 0, 25)) < 1e-4);
        Assert.All(Enumerable.Range(0, 90), k => Assert.True(face.DistanceTo(new Point3D(10 * Math.Cos(k * Math.PI / 45), 10 * Math.Sin(k * Math.PI / 45), 20)) < 2e-4));
        Assert.Equal(whole + cap, PartOf(await Last(can, Listed(Dome(25), PickFaces(can, Round), PickFaces(can, Lowest)), Enclose())).Volume, 0.01);
        Assert.Equal(whole + cap, PartOf(await Last(can, Listed(Dome(25), PickFaces(can, Highest)), Enclose(("result", Choice("join")), ("target", Ref(can))))).Volume, 0.01);
        Assert.Equal(whole - cap, PartOf(await Last(can, Listed(Dome(15), PickFaces(can, Highest)), Enclose(("result", Choice("cut")), ("target", Ref(can))))).Volume, 0.01);
    }

    // A square lid domed by 5 mm: its corners keep every patch about 0.0006 mm off, twice what Kerf allows by itself (24 December 2026).
    [Fact]
    public async Task A_patch_refused_as_not_near_enough_says_what_tolerance_lets_it_through_and_that_one_does()
    {
        var box = Block20();
        Node Dome(params (string, Argument)[] given) => Patch(Edges(box, Highest), [Through((0, 0, 25)), .. given]);
        var refused = ErrorOf(await Last(box, Dome()));
        Assert.Contains("a hundred-thousandth of the loop's size", refused.Message, StringComparison.Ordinal);
        Assert.Contains("0.005 mm off is near enough, give that as its Tolerance", InWords.Plain(refused.Try), StringComparison.Ordinal);

        var dome = await Last(box, Dome(("tolerance", Mm(0.005))));
        Assert.Equal(["swarf.patch-off"], Said(dome));
        Assert.Contains("within the Tolerance given", dome.Warnings.Single(w => w.Code == "swarf.patch-off").Try, StringComparison.Ordinal);
        // As near as it says, measured apart from what Kerf says of it: every edge of the square, all along.
        var face = (Kerf.Topology.Shape)SurfaceOf(dome).Shown.Faces()[0];
        Assert.All(Enumerable.Range(0, 81), k => Assert.All(new[] { new Point3D((k / 4.0) - 10, 10, 20), new Point3D((k / 4.0) - 10, -10, 20), new Point3D(10, (k / 4.0) - 10, 20), new Point3D(-10, (k / 4.0) - 10, 20) },
                                                                    p => Assert.InRange(face.DistanceTo(p), 0, 0.005)));
        Assert.InRange(face.DistanceTo(new Point3D(0, 0, 25)), 0, 0.005);
        // It still closes. By Kerf's own bound on a circle the same plate is exact (the test above); here a looser and a tighter agree to what they allow over the lid.
        double Whole(Value v) => PartOf(v).Volume;
        Node[] Closed(double tolerance) => [box, Listed(Dome(("tolerance", Mm(tolerance))), PickFaces(box, Lowest), PickFaces(box, ".GroupBy(Axis.Z)[1]")), Enclose()];
        Assert.Equal(Whole(await Last(Closed(0.005))), Whole(await Last(Closed(0.02))), 400 * 0.02);
    }

    [Fact]
    public async Task A_tolerance_given_too_tight_is_the_one_said_and_one_too_loose_or_of_nothing_is_refused_at_its_input()
    {
        var can = Can();
        Node Dome(double tolerance) => Patch(Edges(can, Highest), Through((0, 0, 25)), ("tolerance", Mm(tolerance)));
        var tight = ErrorOf(await Last(can, Dome(1e-7)));
        Assert.Contains("the Tolerance given", tight.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hundred-thousandth", tight.Message, StringComparison.Ordinal);
        var loose = ErrorOf(await Last(can, Dome(5)));
        Assert.Equal("swarf.patch-tolerance-loose", loose.Code);
        Assert.Contains("loop's size (28.28 mm)", InWords.Plain(loose.Message), StringComparison.Ordinal); // the circle's box, corner to corner
        Assert.IsType<ErrorValue>(await Last(can, Dome(0)));
        Assert.IsType<ErrorValue>(await Last(can, Dome(-0.01)));
        // One looser than is needed changes nothing where the patch is exact: a flat one.
        var flat = await Last(can, Patch(Edges(can, Highest), ("tolerance", Mm(0.01))));
        Assert.Equal(Math.PI * 100, SurfaceOf(flat).Area, 6);
        Assert.Empty(Said(flat));
    }

    [Fact]
    public async Task Carrying_on_half_a_ball_gives_the_other_half_and_a_whole_ball()
    {
        var ball = Node("part.sphere", ("diameter", Mm(20)), ("align", Choice("centre"))).Named("ball");
        var half = Node("op.split", ("shape", Ref(ball)), ("plane", PlaneOf("XY")), ("keep", Choice("bottom"))).Named("half");
        var other = CarryOn(half, ".Where(GeomType.Sphere)");
        var made = await Last(ball, half, other);
        Assert.Equal(2 * Math.PI * 100, SurfaceOf(made).Area, 6);
        Assert.Equal("the faces beside it, all round", Figure(made, "Carries on"));
        Assert.Empty(Said(made));
        Assert.Equal(4000 * Math.PI / 3, PartOf(await Last(ball, half, Listed(PickFaces(half, ".Where(GeomType.Sphere)"), other), Enclose())).Volume, 5);
    }

    [Fact]
    public async Task A_cone_carried_on_meets_it_with_no_crease_and_says_how_far_it_swells()
    {
        var cone = Cone();
        var made = await Last(cone, CarryOn(cone, Slope));
        Assert.Equal(["swarf.patch-swells"], Said(made));
        Assert.Contains("10 mm past its loop, which is 10 mm across", made.Warnings.Single(w => w.Code == "swarf.patch-swells").Message, StringComparison.Ordinal);
        var held = await Last(cone, CarryOn(cone, Slope, Through((0, 0, 12))));
        Assert.Empty(Said(held));
        // Measured apart from Kerf's word: a step in from the rim goes on up at the cone's own slope, two up for one in.
        foreach (var v in new[] { made, held })
        {
            var face = (Kerf.Topology.Shape)SurfaceOf(v).Shown.Faces()[0];
            Assert.All(Enumerable.Range(0, 12), k =>
            {
                var (x, y) = (Math.Cos(k * Math.PI / 6), Math.Sin(k * Math.PI / 6));
                Assert.True(face.DistanceTo(new Point3D((5 - 0.001) * x, (5 - 0.001) * y, 10.002)) < 1e-5);
            });
            Assert.True(Facing(v).Z > 0);
        }
    }

    // Faces that can't be carried on: square to the loop, inside it, and nowhere near it.
    [Theory]
    [InlineData("can", Round, "modeling.patch-not-tangent", "stand square")]
    [InlineData("can", Highest, "modeling.patch-not-tangent", "fold back")]
    [InlineData("cone", Lowest, "modeling.patch-tangent-face", "none of the loop's edges")]
    public async Task Faces_that_cant_be_carried_on_are_refused_in_words(string of, string faces, string code, string words)
    {
        var solid = of == "can" ? Can() : Cone();
        var error = ErrorOf(await Last(solid, CarryOn(solid, faces)));
        Assert.Equal(code, error.Code);
        Assert.Contains(words, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_loop_may_be_a_sketch_a_curve_a_surfaces_edge_or_a_list_across_two_solids()
    {
        Assert.Equal(600, SurfaceOf(await Last(Rect(30, 20), Patch(Up))).Area, 6);
        Assert.Equal(400, SurfaceOf(await Last(Loop((0, 0, 0), (20, 0, 0), (20, 0, 20), (0, 0, 20)), Patch(Up))).Area, 6);
        // The bowl's open edge.
        var ball = Node("part.sphere", ("diameter", Mm(20)), ("align", Choice("centre"))).Named("ball");
        var half = Node("op.split", ("shape", Ref(ball)), ("plane", PlaneOf("XY")), ("keep", Choice("bottom"))).Named("half");
        var bowl = CarryOn(half, ".Where(GeomType.Sphere)").Named("bowl");
        var lid = Patch(Ref(bowl));
        Assert.Equal(100 * Math.PI, SurfaceOf(await Last(ball, half, bowl, lid)).Area, 5);
        Assert.Equal(2000 * Math.PI / 3, PartOf(await Last(ball, half, bowl, Listed(lid), Push(bowl), Enclose())).Volume, 4);
        var (box, next) = (Block20(), Moved(Block20(), 20, 0, 0).Named("next"));
        next = next with { Arguments = Moved(box, 20, 0, 0).Arguments };
        string Side(string axis, string end) => $"{Highest}.GroupBy(Axis.{axis}).{end}()";
        var across = SurfaceOf(await Last(box, next, Listed(PickEdges(box, Side("Y", "First")), PickEdges(box, Side("X", "First")), PickEdges(box, Side("Y", "Last")),
            PickEdges(next, Side("Y", "First")), PickEdges(next, Side("X", "Last")), PickEdges(next, Side("Y", "Last"))), Patch(Up)));
        Assert.Equal(800, across.Area, 6);
    }

    [Fact]
    public async Task Which_side_it_faces_doesnt_hang_on_how_the_loop_was_drawn()
    {
        (double, double, double)[] level = [(0, 0, 5), (20, 0, 5), (20, 20, 5), (0, 20, 5)], wall = [(0, 0, 0), (20, 0, 0), (20, 0, 20), (0, 0, 20)], end = [(0, 0, 0), (0, 20, 0), (0, 20, 20), (0, 0, 20)],
            saddle = [(0, 0, 0), (20, 0, 5), (20, 20, 0), (0, 20, 5)];
        foreach (var (loop, way) in new[] { (level, new Vector3D(0, 0, 1)), (wall, new Vector3D(0, 1, 0)), (end, new Vector3D(1, 0, 0)), (saddle, new Vector3D(0, 0, 1)) })
        {
            Assert.True(Facing(await Last(Loop(loop), Patch(Up))).Dot(way) > 0.9);
            Assert.True(Facing(await Last(Loop([.. loop.Reverse()]), Patch(Up))).Dot(way) > 0.9);
        }
    }

    // Kerf 0.13.0, as 0.12.1, makes this one with a fold in it, calls it valid and exact, and says nothing.
    [Fact]
    public async Task A_patch_that_folds_back_is_said_to_and_a_flat_one_of_the_same_outline_isnt()
    {
        Assert.Equal(["swarf.patch-folds"], Said(await Last(Loop((0, 0, 0), (20, 0, 0), (5, 5, 1), (0, 20, 0)), Patch(Up))));
        // Further off flat it only bends round, with no crease, and meets itself nowhere.
        Assert.Empty(Said(await Last(Loop((0, 0, 0), (20, 0, 0), (5, 5, 6), (0, 20, 0)), Patch(Up))));
        // A long strip leaning over is no fold, however thin.
        Assert.Empty(Said(await Last(Loop((0, 0, 0), (100, 0, 0), (150, 2, 3), (50, 2, 0)), Patch(Up))));
        var flat = await Last(Loop((0, 0, 0), (20, 0, 0), (5, 5, 0), (0, 20, 0)), Patch(Up));
        Assert.Empty(Said(flat));
        Assert.Equal(100, SurfaceOf(flat).Area, 6);
    }

    [Theory]
    [InlineData(0.001)]
    [InlineData(1)]
    [InlineData(1000)]
    public async Task A_patch_scales_from_a_hair_to_metres(double by)
    {
        var made = await Last(Loop((0, 0, 0), (20 * by, 0, 5 * by), (30 * by, 10 * by, 0), (20 * by, 20 * by, 0), (0, 20 * by, 5 * by)), Patch(Up));
        Assert.Equal(513.16, SurfaceOf(made).Area / (by * by), 1);
        Assert.DoesNotContain("swarf.patch-folds", Said(made));
    }

    [Fact]
    public async Task A_loop_or_points_a_patch_cant_have_are_refused_with_the_place()
    {
        var (box, can) = (Block20(), Can());
        async Task Refuses(string code, string words, params Node[] nodes)
        {
            var error = ErrorOf(await Last(nodes));
            Assert.True(error.Code == code && $"{error.Message} {error.Try}".Contains(words, StringComparison.Ordinal), Words(error));
        }

        await Refuses("swarf.patch-open", "is 20 mm away", box, Listed(PickEdges(box, Highest + ".GroupBy(Axis.Y).First()"), PickEdges(box, Highest + ".GroupBy(Axis.Y).Last()"), PickEdges(box, Highest + ".GroupBy(Axis.X).Last()")), Patch(Up));
        await Refuses("swarf.patch-open", "is 10 mm away", Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(10, 0, 0))), Patch(Up));
        await Refuses("modeling.patch-not-one-loop", "Pick only the edges round one gap", box, Patch(Edges(box, "")));
        await Refuses("modeling.patch-not-one-loop", "left over", box, Listed(PickEdges(box, Highest), PickEdges(box, Lowest)), Patch(Up));
        await Refuses("modeling.patch-loop-crosses", "crosses or touches itself", Loop((0, 0, 0), (20, 20, 0), (20, 0, 0), (0, 20, 0)), Patch(Up));
        await Refuses("swarf.patch-point-twice", "Points 1 and 2 are the same place, (0, 0, 25)", can, Patch(Edges(can, Highest), Through((0, 0, 25), (0, 0, 25))));
        await Refuses("modeling.patch-point-outside", "Point 1 is outside the loop", can, Patch(Edges(can, Highest), Through((40, 0, 20))));
        await Refuses("modeling.patch-inexact", "round its corners", box, Patch(Edges(box, Highest), Through((0, 0, 30))));
        await Refuses("swarf.wrong-argument", "item 1 of the list is none of them", box, Listed(PickFaces(box, Highest)), Patch(Up));
        await Refuses("swarf.patch-no-edges", "no edges to fill", Listed(), Patch(Up));
    }

    [Fact]
    public async Task A_part_or_an_item_that_is_off_is_said()
    {
        var box = Block20();
        var off = await Last(box, Listed(PickEdges(box, Highest), PickEdges(box, Lowest) with { Suppressed = true }), Patch(Up));
        Assert.Equal(["swarf.patch-item-off"], Said(off));
        Assert.Contains("Item 2 of the list of edges is off", off.Warnings.Single(w => w.Code == "swarf.patch-item-off").Message, StringComparison.Ordinal);
        var solid = await Last(box, Listed(PickFaces(box, ""), PickFaces(box, Highest) with { Suppressed = true }), Enclose());
        Assert.Equal(8000, PartOf(solid).Volume, 6);
        Assert.Equal(["swarf.enclose-item-off"], Said(solid));
    }

    // Wherever a list is taken: the points, and a list inside a list; each item by the place it has in its own list.
    [Fact]
    public async Task An_item_that_is_off_is_said_of_the_points_and_of_a_list_in_a_list()
    {
        var (box, can) = (Block20(), Can());
        static Node Point(double x, double z, bool on = true) => Node("value.vector", ("x", Mm(x)), ("y", Mm(0)), ("z", Mm(z))) with { Suppressed = !on };
        Node Over(params Node[] points) => Listed(points).Named("over");
        async Task Says(string code, string words, params Node[] nodes)
        {
            var made = await Last(nodes);
            Assert.True(Said(made).SequenceEqual([code]), $"{Words(made)}: {string.Join(", ", Said(made))}");
            Assert.Contains(words, made.Warnings.Single(w => w.Code == code).Message, StringComparison.Ordinal);
        }

        var one = Over(Point(3, 25, on: false), Point(0, 22));
        await Says("swarf.patch-item-off", "Item 1 of the list of points is off, so the patch was made without it.", can, one, Patch(Edges(can, Highest), ("points", Ref(one))));
        // An empty list can't say what it was made without, so the patch says it goes through none.
        var none = Over(Point(0, 25, on: false));
        await Says("swarf.patch-no-points", "goes through none", can, none, Patch(Edges(can, Highest), ("points", Ref(none))));
        await Says("swarf.patch-item-off", "Item 2 of the list of edges (the list that is its item 1) is off", box,
            Listed(Listed(PickEdges(box, Highest), PickEdges(box, Lowest) with { Suppressed = true })), Patch(Up));
        await Says("swarf.enclose-item-off", "Item 1 of the list of faces (the list that is its item 2) is off", box,
            Listed(PickFaces(box, Lowest), Listed(PickFaces(box, Highest) with { Suppressed = true }, PickFaces(box, Highest), PickFaces(box, Middle))), Enclose());
        await Says("swarf.enclose-item-off", "Item 2 of the list of faces is a list with nothing in it", box,
            Listed(PickFaces(box, ""), Listed(PickFaces(box, Highest) with { Suppressed = true })), Enclose());
        // What is wrong with an item is said by the place it has with those that are off counted.
        var wrong = ErrorOf(await Last(box, Listed(PickEdges(box, Highest) with { Suppressed = true }, PickFaces(box, Highest)), Patch(Up)));
        Assert.Contains("item 2 of the list", wrong.Message, StringComparison.Ordinal);
        var outside = Over(Point(3, 25, on: false), Point(40, 20));
        Assert.StartsWith("Point 2 is outside the loop", ErrorOf(await Last(can, outside, Patch(Edges(can, Highest), ("points", Ref(outside))))).Message, StringComparison.Ordinal);
    }

    // An edit that changes which faces a patch carries on, or which edges it fills, reaches the node as a warning.
    [Fact]
    public async Task A_changed_selection_warns_at_the_patch_and_the_enclose()
    {
        var cone = Cone();
        var rounded = Node("op.fillet", ("edges", Edges(cone, Highest)), ("radius", Mm(1))).Named("rounded");
        var patch = CarryOn(cone, Slope);
        var graph = await Filled(Linked(cone, patch));
        Assert.DoesNotContain((await Of(graph)).Warnings, w => w.Code is BuiltIn.SelectionChanged or BuiltIn.NotRemembered);
        // The same picks, now of the cone with its rim rounded: a different edge, and the same slope cut shorter.
        var changed = Graph.Of([cone, rounded, .. graph.Nodes.Skip(1).Select(n => n with
        {
            Arguments = n.Arguments.ToSchematiqDictionary(a => a.Key, a => a.Value is Selector s ? s with { Of = Ref(rounded) } : a.Value, StringComparer.Ordinal),
        })]);
        var now = (await new Evaluator().Evaluate(changed, Token))[patch.Id];
        Assert.True(now is ErrorValue || now.Warnings.Any(w => w.Code == BuiltIn.SelectionChanged), $"{Words(now)} {string.Join(", ", now.Warnings.Select(w => w.Message))}");

        // The faces alone changed: a plate's sides, four and then five as a corner is cut.
        var box = Block20();
        var solid = Node("op.enclose", ("faces", Faces(box, ""))).Named("solid");
        var whole = await Filled(Linked(box, solid));
        var cut = Node("op.chamfer", ("edges", Edges(box, ".ParallelTo(Axis.Z).GroupBy(Axis.X).First().GroupBy(Axis.Y).First()")), ("length", Mm(2))).Named("cut");
        var after = Graph.Of([box, cut, whole.Nodes[^1].WithArgument("faces", ((Selector)whole.Nodes[^1].Arguments["faces"]) with { Of = Ref(cut) })]);
        var value = await Of(after);
        Assert.Contains(value.Warnings, w => w.Code == BuiltIn.SelectionChanged);
        Assert.Equal(7960, PartOf(value).Volume, 6);
    }

    [Fact]
    public async Task In_a_loop_a_branch_and_a_function_each_makes_what_it_makes_alone()
    {
        var can = Can();
        const double cap = 0.375 * Math.PI * 100 * 5;
        Node[] Body(Argument on)
        {
            var dome = Node("op.patch", ("edges", Select("select.edges", on, Highest)), Through((0, 0, 25))).Named("dome");
            var list = Listed(PickFlat(on), dome);
            return [list, Node("op.enclose", ("faces", Ref(list)), ("result", Choice("join")), ("target", on))];
        }

        Node PickFlat(Argument on) => Node("select.faces", ("select", Select("select.faces", on, Highest)));
        var branch = Node("flow.if", ("condition", new Literal(new BooleanValue(true))), ("from", Ref(can)));
        branch = branch.WithBlocks(Block.Of("then", Body(Ref(branch))), Block.Of("else"));
        Assert.Equal((2000 * Math.PI) + cap, PartOf(await Of(Graph.Of(can, branch))).Volume, 0.01);
        var repeat = Node("flow.repeat", ("count", Plain(1)), ("from", Ref(can)));
        repeat = repeat.WithBlocks(Block.Of("body", Body(Ref(repeat))));
        Assert.Equal((2000 * Math.PI) + cap, PartOf(await Of(Graph.Of(can, repeat))).Volume, 0.01);
        var function = new Function("fn.dome", "Dome", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), [.. Body(new Input("shape"))]);
        var call = Graphs.Node.Create("fn.dome", 1, ("shape", Ref(can)));
        Assert.Equal((2000 * Math.PI) + cap, PartOf(await Of(Graph.Of(can, call) with { Functions = SchematiqList.Create(function) })).Volume, 0.01);
    }

    [Fact]
    public void Out_of_time_is_said_to_be_that_so_it_can_be_tried_again()
    {
        var box = new Kerf.Modeling.Box(20, 20, 20);
        var refused = Assert.Throws<Refused>(() => Patches.Filled(box.Edges().Where(e => e.Center().Z > 9.99).ToList(), null, new[] { new Point3D(0, 0, 11) }, 1e-6));
        Assert.Equal(Patches.OutOfTime, refused.Code);
        Assert.True(refused.RanOutOfTime);
    }

    // ----- What a patch is looked over for. These loops are of Kerf's own edges, as no node draws them in one.

    private static Edge Through(Func<double, Point3D> at, double from, double to, int places = 65) =>
        Spline.Make([.. Enumerable.Range(0, places).Select(k => new SplinePoint(at(from + ((to - from) * k / (places - 1)))))], false).Value.Edges()[0];

    private static Edge Straight(Point3D a, Point3D b) => new Line(a, b).Edges()[0];

    // A wall standing round the Z axis for so many degrees, its radius growing or shrinking, its rims rippled; drawn either way round.
    private static List<Edge> Wall(double degrees, double grows = 0, double shrinks = 0, double ripple = 0, int ripples = 0, bool back = false)
    {
        var all = degrees * Math.PI / 180;
        Point3D At(double t, double radius, double z) => new(radius * Math.Cos(t), radius * Math.Sin(t), z + (ripple * Math.Sin(ripples * t / all * 2 * Math.PI)));
        Point3D Low(double t) => At(t, 20 + (grows * t / all), 0);
        Point3D High(double t) => At(t, 20 + shrinks - (shrinks * t / all), 20);
        var places = Math.Max(65, (ripples * 16) + 1);
        List<Edge> loop = back ? [Through(t => High(all - t), 0, all, places), Straight(Low(0), High(0)), Through(t => Low(all - t), 0, all, places), Straight(High(all), Low(all))]
            : [Through(Low, 0, all, places), Straight(Low(all), High(all)), Through(High, 0, all, places), Straight(High(0), Low(0))];
        return loop;
    }

    private static Patches.Patched Fill(IEnumerable<Edge> loop, double seconds = 600) => Patches.Filled(loop.ToList(), null, null, seconds * Machine.Slower);

    // Wound past a full turn, its rims leaning across each other, so that it passes through itself; rippled so finely that a mesh near enough
    // to print has 461,351 triangles, more than are looked over.
    [Theory]
    [InlineData(2, 40)]
    [InlineData(3, 60)]
    public void A_patch_that_passes_through_itself_is_refused_however_fine_its_shape(double ripple, int ripples) =>
        Assert.Equal("swarf.patch-crosses", Assert.Throws<Refused>(() => Fill(Wall(390, 4, 4, ripple, ripples))).Code);

    [Fact]
    public void A_rippled_wall_that_passes_through_nothing_is_said_nothing_of() => Assert.Empty(Fill(Wall(330, ripple: 2, ripples: 40)).Said);

    // A wall that wraps has some of it facing against any one way: that is no fold; and its outside is the side away from its middle.
    [Theory]
    [InlineData(90)]
    [InlineData(170)]
    [InlineData(190)]
    [InlineData(270)]
    [InlineData(330)]
    [InlineData(344)]
    [InlineData(350)]
    [InlineData(358)]
    public void A_wall_that_bends_round_doesnt_fold_and_faces_out_whichever_way_it_was_drawn(double degrees)
    {
        foreach (var back in new[] { false, true })
        {
            var made = Fill(Wall(degrees, back: back));
            Assert.Empty(made.Said);
            Assert.Equal(degrees > 180, made.Wraps);
            var t = degrees * Math.PI / 360;
            // The wall's middle, and where it faces: out where it wraps; else up, or towards +X or +Y.
            var (x, y) = (Math.Cos(t), Math.Sin(t));
            var faces = made.Shell.Faces()[0].NormalAt(new Point3D(20 * x, 20 * y, 10));
            Assert.True((faces.X * x) + (faces.Y * y) > 0.99, $"{degrees} {back}: {faces}");
        }
    }

    // A wall bent into a U, 20 mm high and 10 mm between its legs, whose one end has a bump 2.4 mm wide, half way up, towards the other leg: by so
    // much more than that is away. It goes through it by a few hundredths of a millimetre, or a tenth or two, or stays as far short.
    [Theory]
    [InlineData(12, 1.2, false)]
    [InlineData(12, 1.35, false)]
    [InlineData(12, 1.45, true)]
    [InlineData(12, 1.7, true)]
    [InlineData(20, 0.6, false)]
    [InlineData(20, 0.75, false)]
    [InlineData(20, 0.9, true)]
    [InlineData(20, 1.2, true)]
    public void A_narrow_place_that_goes_through_another_is_never_missed(double leg, double past, bool crosses)
    {
        static Point3D P(double x, double y, double z) => new(x, y, z);
        Edge Bend(double z) => new ThreePointArc(P(leg, 0, z), P(leg + 5, 5, z), P(leg, 10, z)).Edges()[0];
        var foot = (10 + past) * Math.Exp(-50);
        List<Edge> loop = [Straight(P(0, 0, 0), P(leg, 0, 0)), Bend(0), Straight(P(leg, 10, 0), P(6, 10, 0)), Through(t => P(6, 10 - ((10 + past) * Math.Exp(-(t - 10) * (t - 10) / 2)) + foot, t), 0, 20),
            Straight(P(6, 10, 20), P(leg, 10, 20)), Bend(20), Straight(P(leg, 0, 20), P(0, 0, 20)), Straight(P(0, 0, 20), P(0, 0, 0))];
        if (crosses)
        {
            Assert.Equal("swarf.patch-crosses", Assert.Throws<Refused>(() => Fill(loop)).Code);
        }
        else
        {
            Assert.Empty(Fill(loop).Said);
        }
    }

    // A scroll whose turns lie a hair apart passes through nothing.
    [Theory]
    [InlineData(20, 0.02, 380)]
    [InlineData(20, 0.02, 720)]
    [InlineData(200, 0.2, 720)]
    [InlineData(20, 1, 1440)]
    public void A_scroll_whose_turns_are_near_is_never_said_to_cross(double radius, double apart, double degrees)
    {
        Point3D At(double t, double up) => new((radius + (apart * t / 2 / Math.PI)) * Math.Cos(t), (radius + (apart * t / 2 / Math.PI)) * Math.Sin(t), radius * up);
        var all = degrees * Math.PI / 180;
        Assert.Empty(Fill([Through(t => At(t, 0), 0, all, 257), Straight(At(all, 0), At(all, 1)), Through(t => At(t, 1), 0, all, 257), Straight(At(0, 1), At(0, 0))]).Said);
    }

    // A wall round a cone, for so many degrees, so much wider for each step up, either way up, upright, leaning and lying, drawn both ways round:
    // it faces out, away from the cone's axis.
    [Theory]
    [InlineData(190)]
    [InlineData(240)]
    [InlineData(300)]
    [InlineData(340)]
    [InlineData(359)]
    public void A_flared_wall_faces_out_whatever_its_flare_lean_or_order(double degrees)
    {
        var all = degrees * Math.PI / 180;
        foreach (var flare in new[] { 0.3, 0.4, 1, 3 })
        {
            foreach (var (wider, lean, back) in from wider in new[] { true, false } from lean in new[] { 0.0, 35, 90 } from back in new[] { false, true } select (wider, lean, back))
            {
                const double height = 10;
                Point3D At(double t, double up)
                {
                    var radius = 10 + (flare * height * (wider ? up : 1 - up));
                    var (x, y, z) = (radius * Math.Cos(t), radius * Math.Sin(t), height * up);
                    var (c, s) = (Math.Cos(lean * Math.PI / 180), Math.Sin(lean * Math.PI / 180));
                    return new Point3D(x, (y * c) - (z * s), (y * s) + (z * c));
                }

                double T(double t) => back ? all - t : t;
                var made = Fill([Through(t => At(T(t), 0), 0, all, 97), Straight(At(T(all), 0), At(T(all), 1)), Through(t => At(T(t), 1), 0, all, 97), Straight(At(T(0), 1), At(T(0), 0))]);
                var middle = At(all / 2, 0.5);
                var centre = At(0, 0.5) + ((At(Math.PI, 0.5) - At(0, 0.5)) * 0.5);
                Assert.True(made.Shell.Faces()[0].NormalAt(middle).Dot(middle - centre) > 0, $"{degrees} flare {flare} wider {wider} lean {lean} back {back}: {string.Join(", ", made.Said)}");
                Assert.True(made.Wraps && made.Said.Count == 0, $"{degrees} flare {flare} wider {wider} lean {lean} back {back}: {string.Join(", ", made.Said)}");
            }
        }
    }

    // Small steps from a cover to a wall: a trough bent further round, a cone opened flat, and a bowl slit to its middle and past it. Which way it
    // faces may turn over somewhere, but never between two that say nothing.
    [Fact]
    public void No_small_change_turns_a_patch_over_unsaid()
    {
        List<Edge> Cone(double degrees, double foot, double top, double height)
        {
            var all = degrees * Math.PI / 180;
            Point3D At(double t, double radius, double z) => new(radius * Math.Cos(t), radius * Math.Sin(t), z);
            return [Through(t => At(t, foot, 0), 0, all, 97), Straight(At(all, foot, 0), At(all, top, height)), Through(t => At(t, top, height), 0, all, 97), Straight(At(0, top, height), At(0, foot, 0))];
        }

        var steps = new Dictionary<string, IEnumerable<(double At, List<Edge> Loop)>>
        {
            ["a trough bent further"] = Enumerable.Range(0, 21).Select(k => (170.0 + k, Cone(170 + k, 10, 13, 20))),
            ["a cone opened flat"] = Enumerable.Range(0, 16).Select(k => (10 - (0.6 * k), Cone(300, 10, 20, 10 - (0.6 * k)))),
            ["a cone's foot drawn in"] = Enumerable.Range(0, 12).Select(k => (6 - (0.5 * k), Cone(300, 6 - (0.5 * k), 20, 20))),
        };
        foreach (var (name, series) in steps)
        {
            (double At, bool Out, bool Said)? last = null;
            foreach (var (at, loop) in series)
            {
                var made = Fill(loop);
                var middle = loop[0].PositionAt(0.5) + ((loop[2].PositionAt(0.5) - loop[0].PositionAt(0.5)) * 0.5);
                var now = (at, made.Shell.Faces()[0].NormalAt(middle).Dot(new Vector3D(middle.X, middle.Y, 0)) > 0, made.Said.Any(s => s.Code == "swarf.patch-side-unsure"));
                Assert.True(last is not { } was || was.Out == now.Item2 || was.Said || now.Item3, $"{name}: turned over between {last?.At} and {at}");
                last = now;
            }
        }
    }

    // Leaning by a hair, a flat patch turns over as it passes upright: said, on the side of upright where it differs.
    [Theory]
    [InlineData(0, false, 1)]
    [InlineData(0.1, true, -1)]
    [InlineData(-0.1, false, 1)]
    [InlineData(2, false, -1)]
    public void A_patch_all_but_upright_says_its_side_hangs_on_a_hair(double lean, bool said, int way)
    {
        var made = Fill([Straight(new(0, 0, 0), new(20, 0, 0)), Straight(new(20, 0, 0), new(20, lean, 20)), Straight(new(20, lean, 20), new(0, lean, 20)), Straight(new(0, lean, 20), new(0, 0, 0))]);
        Assert.Equal(said ? ["swarf.patch-side-unsure"] : [], made.Said.Select(s => s.Code));
        Assert.Equal(way, Math.Sign(made.Shell.Faces()[0].NormalAt().Y));
    }

    // A channel whose foot turns a little more than half way round and whose rim a little less: it folds nowhere.
    private static Point3D OnBall(double down, double round, double push = 0) =>
        new(20 * (1 + push) * Math.Sin(down * Math.PI / 180) * Math.Cos(round * Math.PI / 180), 20 * (1 + push) * Math.Sin(down * Math.PI / 180) * Math.Sin(round * Math.PI / 180), -20 * Math.Cos(down * Math.PI / 180));

    // A belt of a ball 40 mm across, from so many degrees from its bottom to so many, but for a slit; its two short sides pushed out by a share.
    private static List<Edge> Belt(double from, double to, double slit, double push)
    {
        Edge Rim(double at) => new ThreePointArc(OnBall(at, slit / 2), OnBall(at, 180), OnBall(at, 360 - (slit / 2))).Edges()[0];
        Edge Side(double round) => new ThreePointArc(OnBall(from, round), OnBall((from + to) / 2, round, push), OnBall(to, round)).Edges()[0];
        return [Rim(from), Side(slit / 2), Rim(to), Side(-slit / 2)];
    }

    // Kerf makes a belt of a ball as the ball itself, and one a hair off it another way: both face out alike where they go more than half way
    // round, as walls, and up where they go less, as covers.
    [Theory]
    [InlineData(60, 110, 10, true)]
    [InlineData(60, 110, 60, true)]
    [InlineData(60, 110, 120, true)]
    [InlineData(60, 110, 170, true)]
    [InlineData(20, 80, 10, true)]
    [InlineData(20, 80, 60, true)]
    [InlineData(20, 80, 120, true)]
    [InlineData(20, 80, 170, true)]
    [InlineData(5, 80, 10, true)]
    [InlineData(5, 80, 60, true)]
    [InlineData(5, 80, 120, true)]
    [InlineData(5, 80, 170, true)]
    [InlineData(40, 120, 120, true)]
    [InlineData(40, 120, 170, true)]
    [InlineData(60, 110, 200, false)]
    [InlineData(20, 80, 200, false)]
    [InlineData(5, 80, 200, false)]
    [InlineData(40, 120, 200, false)]
    public void A_belt_of_a_ball_faces_alike_whether_or_not_it_is_exactly_one(double from, double to, double slit, bool wall)
    {
        foreach (var push in new[] { 0, 1e-6, 1e-4, -1e-4 })
        {
            var made = Fill(Belt(from, to, slit, push));
            Assert.Equal(Math.Abs(push) < 1e-5 ? PatchConstruction.Quadric : PatchConstruction.Coons, made.Report.Construction);
            var middle = OnBall((from + to) / 2, 180);
            Assert.True(made.Shell.Faces()[0].NormalAt(middle).Dot(middle - new Point3D(0, 0, middle.Z)) > 0 == wall, $"pushed {push}, it faces {(wall ? "in" : "out")}");
        }
    }

    // What half a ball holds is a cover: it faces up, and nothing is said of the rest of the ball.
    [Theory]
    [InlineData(3, 50, 1)]
    [InlineData(3, 80, 1)]
    [InlineData(5, 50, 0.5)]
    [InlineData(5, 80, 0.5)]
    public void A_cap_or_a_star_of_a_ball_faces_up_and_is_said_nothing_of(int corners, double down, double notch)
    {
        var at = Enumerable.Range(0, 2 * corners).Select(k => OnBall(k % 2 == 0 ? down : down * notch, k * 180.0 / corners)).ToList();
        Edge Side(Point3D a, Point3D b)
        {
            var middle = (a - new Point3D(0, 0, 0)) + (b - new Point3D(0, 0, 0));
            middle *= 20 / middle.Magnitude;
            return new ThreePointArc(a, new Point3D(middle.X, middle.Y, middle.Z), b).Edges()[0];
        }

        var made = Fill(at.Select((p, k) => Side(p, at[(k + 1) % at.Count])));
        Assert.Equal(PatchConstruction.Quadric, made.Report.Construction);
        Assert.True(made.Shell.Faces()[0].NormalAt().Z > 0);
        Assert.Empty(made.Said);
    }

    // The loop parts the ball in two, and Kerf takes the smaller: here the two caps and the slit, where the belt is the more likely.
    [Theory]
    [InlineData(40, 120, 10, "1933 mm²; the other is 3093.5 mm²")]
    [InlineData(40, 120, 60, "2375 mm²; the other is 2651.6 mm²")]
    [InlineData(10, 170, 10, "213.9 mm²; the other is 4812.7 mm²")]
    public void Which_part_of_a_ball_was_taken_is_said_where_either_could_be_meant(double from, double to, double slit, string words) =>
        Assert.Contains(words, InWords.Plain(Fill(Belt(from, to, slit, 0)).Said.Single(s => s.Code == "swarf.patch-smaller-part").Said), StringComparison.Ordinal);

    // The points are off the middle, where Kerf's control points swing millions of millimetres off so plain a dome: it is proved sound all the same.
    [Theory]
    [InlineData(5, 5)]
    [InlineData(7, 1)]
    public void A_dome_through_a_point_off_its_middle_is_proved_sound(double x, double up)
    {
        Edge Half(int way) => new ThreePointArc(new Point3D(10 * way, 0, 0), new Point3D(0, 10 * way, 0), new Point3D(-10 * way, 0, 0)).Edges()[0];
        Assert.Empty(Patches.Filled(new List<Edge> { Half(1), Half(-1) }, null, new[] { new Point3D(x, 0, up) }, 600 * Machine.Slower).Said);
    }

    // A corner that turns inwards, raised: past the crease of a fold, it still bulges outside its edges, until it is steep enough not to.
    [Theory]
    [InlineData(2, "swarf.patch-folds")]
    [InlineData(3, "swarf.patch-past-outline")]
    [InlineData(4, "swarf.patch-past-outline")]
    [InlineData(10, null)]
    public void A_patch_that_reaches_outside_its_edges_is_said_to(double up, string? code)
    {
        Point3D[] at = [new(0, 0, 0), new(20, 0, 0), new(5, 5, up), new(0, 20, 0)];
        Assert.Equal(code is null ? [] : [code], Fill(at.Select((p, k) => Straight(p, at[(k + 1) % 4]))).Said.Select(s => s.Code));
    }

    [Theory]
    [InlineData(188, 172)]
    [InlineData(172, 188)]
    [InlineData(184, 180)]
    public void A_channel_that_opens_as_it_rises_is_no_fold(double foot, double rim)
    {
        List<Edge> Run(double turn, double z, out Point3D end)
        {
            // Along 30 mm, round, and back 30 mm.
            var all = turn * Math.PI / 180;
            Point3D Round(double t) => new(30 + (5 * Math.Sin(t)), 5 - (5 * Math.Cos(t)), z);
            var bent = Round(all);
            end = new Point3D(bent.X + (30 * Math.Cos(all)), bent.Y + (30 * Math.Sin(all)), z);
            return [Straight(new Point3D(0, 0, z), new Point3D(30, 0, z)), new ThreePointArc(Round(0), Round(all / 2), bent).Edges()[0], Straight(bent, end)];
        }

        var (low, high) = (Run(foot, 0, out var from), Run(rim, 20, out var to));
        var made = Fill([.. low, Straight(from, to), .. high, Straight(new Point3D(0, 0, 20), new Point3D(0, 0, 0))]);
        Assert.Empty(made.Said);
        Assert.True(made.Shell.Faces()[0].NormalAt(new Point3D(35, 5, 10)).X > 0.9);
    }

    // A saddle and a rippled ribbon lie between their edges: a crest of an edge is the edge's, not a rise.
    [Fact]
    public async Task What_it_rises_is_the_surfaces_never_a_wave_of_its_edges()
    {
        Assert.Equal("curved, not rising past its edges", Figure(await Last(Loop((0, 0, 0), (20, 0, 5), (20, 20, 0), (0, 20, 5)), Patch(Up)), "Shape"));
        foreach (var by in new[] { 0.1, 1, 100 })
        {
            // One side a row of waves 5 mm high.
            Point3D At(double x, double y, double z = 0) => new(x * by, y * by, z * by);
            Assert.Equal(0, Fill([Through(x => At(x, 0, 5 * Math.Pow(Math.Sin(x * Math.PI * 16 / 40), 2)), 0, 40, 257), Straight(At(40, 0), At(40, 20)), Straight(At(40, 20), At(0, 20)), Straight(At(0, 20), At(0, 0))]).Rise);
            // A ring that rises and falls as it goes round.
            Assert.Equal(0, Fill([Through(t => At(10 * Math.Cos(t), 10 * Math.Sin(t), 4 * Math.Cos(2 * t)), 0, 2 * Math.PI)]).Rise);
        }

        // And a rise there is, however slight, is as high as the point it goes through.
        var can = Can();
        Assert.Equal("curved, rising about 0.01 mm past its edges", Figure(await Last(can, Patch(Edges(can, Highest), Through((0, 0, 20.01)))), "Shape"));
    }

    // The time is for the whole of it: making, looking over, all.
    [Fact]
    public void The_time_given_bounds_the_whole_of_it()
    {
        var loop = Wall(390, 4, 4, 3, 60);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.True(Assert.Throws<Refused>(() => Patches.Filled(loop, null, null, 1)).RanOutOfTime);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(6 * Machine.Slower), $"{clock.Elapsed}");
        // Stopped by whoever asked for it, it is stopped, not out of time.
        using var stop = new CancellationTokenSource(200);
        using (global::Kerf.Cancellation.Use(stop.Token))
        {
            Assert.ThrowsAny<OperationCanceledException>(() => Patches.Filled(loop, null, null, 600));
        }
    }

    // Whenever it runs out, in Kerf or in any of the looking over, a patch that comes back came in time.
    [Fact]
    public void A_patch_that_comes_back_came_in_the_time_it_was_given()
    {
        var loop = Wall(330, ripple: 2, ripples: 20);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Fill(loop);
        var whole = clock.Elapsed.TotalSeconds;
        for (var k = 1; k <= 12; k++)
        {
            clock.Restart();
            var given = whole * k / 10;
            var refused = Record.Exception(() => Patches.Filled(loop, null, null, given));
            Assert.True(refused is null or Refused { RanOutOfTime: true }, $"{refused}");
            Assert.True(refused is not null || clock.Elapsed.TotalSeconds < given + (0.05 * Machine.Slower), $"given {given}, took {clock.Elapsed.TotalSeconds}");
        }
    }

    // ----- Loops across several solids

    // Between two blocks, over a step from one to the other, and round a corner of three.
    [Fact]
    public async Task A_loop_across_several_solids_is_filled_in_a_list_a_function_and_a_repeat()
    {
        const string top = Highest, last = ".GroupBy(Axis.X).Last()", first = ".GroupBy(Axis.X).First()";
        var (left, based) = (Block20("left"), Block20("base"));
        var right = Moved(based, 30, 0, 5).Named("right");
        Node Join(double y) => Node("curve.line", ("start", Vector(10, y, 20)), ("end", Vector(20, y, 25)));
        Node Bridge(Argument from, Argument to) => Listed(Node("select.edges", ("select", Select("select.edges", from, top + last))), Node("select.edges", ("select", Select("select.edges", to, top + first))), Join(-10), Join(10));
        var area = 20 * Math.Sqrt(125);
        Assert.Equal(area, SurfaceOf(await Last(left, based, right, Bridge(Ref(left), Ref(right)), Patch(Up))).Area, 6);

        // In a function, the solids its inputs.
        var bridge = Bridge(new Input("from"), new Input("to")).Named("round");
        var function = new Function("fn.bridge", "Bridge", SchematiqList.Create(new FunctionInput("from", ValueKind.Part), new FunctionInput("to", ValueKind.Part)), [bridge, Patch(Ref(bridge))]);
        var call = Graphs.Node.Create("fn.bridge", 1, ("from", Ref(left)), ("to", Ref(right)));
        Assert.Equal(area, SurfaceOf(await Of(Graph.Of(left, based, right, call) with { Functions = SchematiqList.Create(function) })).Area, 6);

        // Three times over, each turn's the same.
        var kept = Listed().Named("kept");
        var repeat = Node("flow.repeat", ("count", Plain(3)), ("from", Ref(kept)));
        var again = Bridge(Ref(left), Ref(right)).Named("round");
        var fill = Patch(Ref(again));
        repeat = repeat.WithBlocks(Block.Of("body", again, fill, Node("list.push", ("list", Ref(repeat)), ("item", Ref(fill)))));
        var list = Assert.IsType<ListValue>(await Of(Graph.Of(left, based, right, kept, repeat)));
        Assert.All(list.Items, x => Assert.Equal(area, SurfaceOf(x).Area, 6));
        Assert.Equal(3, list.Items.Count);

        // Three blocks round a corner, their tops a flat L with six sides.
        var side = Moved(based, 20, 0, 0).Named("side");
        var back = Moved(based, 0, 20, 0).Named("back");
        string Side(string axis, string end) => $"{top}.GroupBy(Axis.{axis}).{end}()";
        var l = SurfaceOf(await Last(based, side, back, Listed(PickEdges(based, Side("Y", "First")), PickEdges(based, Side("X", "First")), PickEdges(side, Side("Y", "First")), PickEdges(side, Side("X", "Last")),
            PickEdges(side, Side("Y", "Last")), PickEdges(back, Side("X", "Last")), PickEdges(back, Side("Y", "Last")), PickEdges(back, Side("X", "First"))), Patch(Up)));
        Assert.Equal(1200, l.Area, 6);
    }

    // ----- Enclose

    [Fact]
    public async Task Faces_that_close_make_a_solid_whatever_order_side_or_place_they_are_in()
    {
        var box = Block20();
        var lid = Patch(Edges(box, Highest)).Named("lid");
        async Task Is(double volume, params Node[] nodes)
        {
            var made = await Last(nodes);
            Assert.Equal(volume, PartOf(made).Volume, 5);
            Assert.Empty(Said(made));
        }

        await Is(8000, box, Node("op.enclose", ("faces", Faces(box, ""))));
        await Is(8000, box, Listed(PickFaces(box, Lowest), lid, PickFaces(box, Middle)), Enclose());
        await Is(8000, box, Listed(Listed(PickFaces(box, Lowest)), Listed(PickFaces(box, Middle), lid)), Enclose());
        // Sketches for both ends, the bottom one facing in.
        await Is(8000, box, Listed(PickFaces(box, Middle), Rect(20, 20), Node("sketch.place", ("sketch", Up), ("plane", PlaneOf("XY", 20)))), Enclose());
        await Is(8000, box, Node("op.rotate", ("shape", Up), ("axis", AxisOf("X")), ("angle", Deg(33))).Named("tilted"), Node("op.enclose", ("faces", Select("select.faces", Up, ""))));
        var pin = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(30))).Named("pin");
        // Closed with one face, with a hole through it, and all of it seen in a mirror.
        await Is(4000 * Math.PI / 3, Node("part.sphere", ("diameter", Mm(20))), Node("op.enclose", ("faces", Select("select.faces", Up, ""))));
        await Is(8000 - (500 * Math.PI), box, pin, Node("op.cut", ("target", Ref(box)), ("tool", Ref(pin))), Node("op.enclose", ("faces", Select("select.faces", Up, ""))));
        await Is(8000, box, Node("op.mirror", ("shape", Ref(box)), ("plane", PlaneOf("YZ", 30)), ("result", Choice("new"))), Node("op.enclose", ("faces", Select("select.faces", Up, ""))));
        // One face given twice is one.
        await Is(8000, box, lid, Listed(PickFaces(box, Lowest), PickFaces(box, Middle), PickFaces(box, Lowest)), Push(lid), Push(lid), Enclose());
        await Is(0.008, Node("part.box", ("length", Mm(0.2)), ("width", Mm(0.2)), ("height", Mm(0.2))), Node("op.enclose", ("faces", Select("select.faces", Up, ""))));
    }

    // Two domes on one rim, up and down: of one area, one rim and one outline, and not one face given twice.
    [Fact]
    public async Task Two_domes_on_one_rim_make_a_lens()
    {
        var can = Can();
        var lens = PartOf(await Last(can, Listed(Patch(Edges(can, Highest), Through((0, 0, 22))), Patch(Edges(can, Highest), Through((0, 0, 18))).Named("under")), Enclose()));
        Assert.Equal(2 * 0.375 * Math.PI * 100 * 2, lens.Volume, 0.01);
    }

    // Along some edges it carries on, and the rest are free: the rounded side of a block's top, and the three sharp ones.
    [Fact]
    public async Task It_carries_on_along_the_edges_whose_faces_are_picked_and_is_free_along_the_rest()
    {
        var box = Block20();
        var round = Node("op.fillet", ("edges", Edges(box, Highest + ".GroupBy(Axis.X).Last()")), ("radius", Mm(4))).Named("round");
        var made = await Last(box, round, Patch(Edges(round, Highest), ("beside", Choice("tangent")), ("faces", Faces(round, Round))));
        Assert.Equal("the faces beside it, along 1 of its 4 edges", Figure(made, "Carries on"));
        Assert.Equal(16 * 20, SurfaceOf(made).Area, 4);
    }

    // A lid lifted off its walls: said to be a gap, as wide as it is, at the top of the walls, however narrow; and once it is far off, a face missing.
    [Theory]
    [InlineData(0.000002, "a gap between two of them up to 0.000002 mm wide, near (")]
    [InlineData(0.0001, "a gap between two of them up to 0.0001 mm wide, near (")]
    [InlineData(0.3, "a gap between two of them up to 0.3 mm wide, near (")]
    [InlineData(12, "an opening 28.2843 mm across, round (0, 0, 20) mm. The face round (0, 0, 32) mm (item 2 of the list) joins no other.")]
    public async Task A_gap_is_an_error_saying_where_and_how_wide(double up, string words)
    {
        var box = Block20();
        var lid = Patch(Edges(box, Highest)).Named("lid");
        var error = ErrorOf(await Last(box, lid, Listed(PickFaces(box, Lowest), Moved(lid, 0, 0, up), PickFaces(box, Middle)), Enclose()));
        Assert.Equal("swarf.enclose-open", error.Code);
        Assert.Contains(words, error.Message, StringComparison.Ordinal);
        if (up < 1)
        {
            // Hardly apart, it can only be a gap; further, it could be a face left out.
            Assert.Matches(@"near \(-?[\d.]+, -?[\d.]+, 20(\.\d+)?\) mm" + (up < 0.01 ? "" : ", or a narrow face is missing there") + @"\.$", error.Message);
        }
    }

    // A step round a pin, its ring face left out: the edges either side of it run beside each other as those of a gap do, so both are said; and
    // the true opening, though narrower than three of the ring, is still said.
    [Fact]
    public void A_missing_narrow_face_isnt_said_to_be_a_gap_alone_and_hides_no_opening()
    {
        var stepped = (Part)new Cylinder(14, 10) + ((Part)new Cylinder(10, 10)).Moved(Placement.Translation(new Vector3D(0, 0, 10))) - ((Part)new Cylinder(4, 40));
        var faces = stepped.Faces().ToList();
        Face Ring() => faces.Single(f => Math.Abs(f.Area - (96 * Math.PI)) < 1e-6);
        string Without(params Face[] gone)
        {
            var refused = Assert.Throws<Refused>(() => Patches.Enclosed(faces.Where(f => !gone.Any(g => g.IsSame(f))).ToList()));
            Assert.Equal("swarf.enclose-open", refused.Code);
            return $"{refused.Message} {refused.Try}";
        }

        var step = Without(Ring());
        Assert.Contains("a gap between two of them up to 4 mm wide, near (", step, StringComparison.Ordinal);
        Assert.Contains("or a narrow face is missing there", step, StringComparison.Ordinal);
        Assert.Contains("If a face is missing between them, add it", step, StringComparison.Ordinal);
        Assert.DoesNotContain("opening", step, StringComparison.Ordinal);
        // With a slot's side out too, 8 mm across.
        var pocket = stepped - ((Part)new Box(3, 40, 3)).Moved(Placement.Translation(new Vector3D(0, 0, 0)));
        faces = [.. pocket.Faces()];
        var side = faces.Where(f => Math.Abs(f.Center().Z - 1.5) < 1e-6).ToList();
        Assert.NotEmpty(side);
        var both = Without(Ring(), side[0]);
        Assert.True(both.Contains("or a narrow face is missing there", StringComparison.Ordinal), both);
        Assert.Contains("There is an opening", both, StringComparison.Ordinal);
    }

    // A pipe with neither end: two rings are missing, each named.
    [Fact]
    public void Each_gap_is_named()
    {
        var pipe = (Part)new Cylinder(14, 60) - (Part)new Cylinder(10, 80);
        var open = Assert.Throws<Refused>(() => Patches.Enclosed(pipe.Faces().Where(f => f.Area > 1000).ToList()));
        Assert.Contains("There are 2 gaps, each between two of them: up to 4 mm wide, near (", open.Message, StringComparison.Ordinal);
        Assert.Contains(", 30)", open.Message, StringComparison.Ordinal);
        Assert.Contains(", -30)", open.Message, StringComparison.Ordinal);
        Assert.Contains("a narrow face is missing at each", open.Message, StringComparison.Ordinal);
        Assert.Contains("add it, at each of them", open.Try, StringComparison.Ordinal);
    }

    // Swarf's own checks of many faces take no longer than Kerf's joining them, whether they close or not.
    [Fact]
    public void Many_faces_are_checked_in_about_the_time_Kerf_takes_to_join_them()
    {
        var plate = Holed(16, 16);
        var faces = plate.Faces().ToList();
        Assert.Equal(262, faces.Count);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.True(Kerf.Modeling.Operations.Enclose(faces.Select(f => (IShape)f)).IsSuccess);
        var kerf = clock.Elapsed;
        clock.Restart();
        Assert.Equal(plate.Volume, Patches.Enclosed(faces).Value.Volume, 4);
        var closed = clock.Elapsed;
        clock.Restart();
        Assert.Contains("opening", Assert.Throws<Refused>(() => Patches.Enclosed(faces.Take(faces.Count - 1).ToList())).Message, StringComparison.Ordinal);
        var refused = clock.Elapsed;
        // Its lid out, which has a row of holes along each edge: the holes run beside no edge, so there is no gap.
        var lid = faces.MaxBy(f => f.Center().Z)!;
        var open = Assert.Throws<Refused>(() => Patches.Enclosed(faces.Where(f => !f.IsSame(lid)).ToList())).Message;
        Assert.DoesNotContain("gap", open, StringComparison.Ordinal);
        Assert.Contains("113.1371 mm across", open, StringComparison.Ordinal);
        var most = (2 * kerf) + TimeSpan.FromSeconds(3 * Machine.Slower);
        Assert.True(closed < most && refused < most, $"Kerf {kerf}, closed {closed}, refused {refused}");
        TestContext.Current.TestOutputHelper?.WriteLine($"Kerf {kerf}, closed {closed}, refused {refused}");
    }

    // A plate with rows of round holes through it.
    private static Part Holed(int across, int up)
    {
        var plate = (Part)new Box(5 * across, 5 * up, 4);
        return plate - (from x in Enumerable.Range(0, across) from y in Enumerable.Range(0, up) select ((Part)new Cylinder(1, 10)).Moved(Placement.Translation(new Vector3D((5 * x) - (2.5 * (across - 1)), (5 * y) - (2.5 * (up - 1)), 0)))).ToArray();
    }

    [Fact]
    public async Task Faces_that_make_no_one_solid_are_refused_in_words()
    {
        var (box, can) = (Block20(), Can());
        var lid = Patch(Edges(box, Highest)).Named("lid");
        var far = Moved(box, 50, 0, 0).Named("far");
        var next = Moved(box, 20, 0, 0).Named("next");
        var small = Node("part.box", ("length", Mm(6)), ("width", Mm(6)), ("height", Mm(6)), ("align", Choice("centre"))).Named("small");
        var inside = Moved(small, 0, 0, 10).Named("inside");
        async Task Refuses(string code, string words, params Node[] nodes)
        {
            var error = ErrorOf(await Last(nodes));
            Assert.True(error.Code == code && $"{error.Message} {error.Try}".Contains(words, StringComparison.Ordinal), Words(error));
        }

        await Refuses("swarf.enclose-open", "There is an opening 28.2843 mm across, round (0, 0, 20) mm.", box, Listed(PickFaces(box, Lowest), PickFaces(box, Middle)), Enclose());
        await Refuses("swarf.enclose-open", "There are 2 openings, the widest 20 mm across, round (0, 0, 20) mm.", can, Node("op.enclose", ("faces", Faces(can, Round))));
        await Refuses("swarf.enclose-open", "up to 0.02 mm wide", box, lid, Listed(PickFaces(box, Lowest), Moved(lid, 0.02, 0, 0), PickFaces(box, Middle)), Enclose());
        await Refuses("swarf.enclose-open", "(item 2 of the list) joins no other", box, lid, Listed(PickFaces(box, ""), Moved(lid, 50, 0, 0)), Enclose());
        await Refuses("swarf.enclose-twice", "(items 1 and 2 of the list)", box, Listed(PickFaces(box, ""), lid), Enclose());
        await Refuses("swarf.enclose-twice", "(items 1 and 2 of the list)", box, next, Listed(PickFaces(box, ""), PickFaces(next, "")), Enclose());
        await Refuses("modeling.enclose-invalid", "more than one closed shape", box, far, Listed(PickFaces(box, ""), PickFaces(far, "")), Enclose());
        await Refuses("modeling.enclose-invalid", "Cut the inside from the outside", box, small, inside, Listed(PickFaces(box, ""), PickFaces(inside, "")), Enclose());
        await Refuses("swarf.enclose-no-faces", "no faces", Listed(), Enclose());
        await Refuses("swarf.wrong-argument", "item 1 of the list is none of them", box, Listed(PickEdges(box, "")), Enclose());
        await Refuses("swarf.wrong-argument", "not the solid itself", box, Listed(), Push(box), Enclose());
        await Refuses("swarf.empty-cut", "leaves nothing", box, Node("op.enclose", ("faces", Faces(box, "")), ("result", Choice("cut")), ("target", Ref(box))));
    }

    [Fact]
    public void A_cut_of_something_loose_names_the_tolerance_as_what_may_have_made_it_so()
    {
        var said = Assert.Single(Explain.Notices("op.cut", "Cut", null,
            [Notice.From(Kerf.Diagnostic.Warning(new Kerf.DiagnosticCode("boolean.loose-input"), "Kerf's words.").WithValue("tolerance", 0.05).WithValue("size", 20))]));
        Assert.Equal("A shape this cut was given is loosely held together for its size, its edges only to 0.05 mm, so the cut may be wrong within 0.5 mm of the shapes' surfaces, and Kerf's check of it can't see that near.", said.Message);
        Assert.StartsWith("If one of them is made from a Patch with a Tolerance (under More options), give a smaller one", said.Try, StringComparison.Ordinal);
    }
}
