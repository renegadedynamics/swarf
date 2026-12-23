using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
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
            Assert.False(string.IsNullOrEmpty(error.Try), $"{error.Code}: {error.Message} says nothing to try");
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

    private static string Figure(Value v, string name) => SurfaceOf(v).Figures.Single(f => f.Name == name).Text(x => x.Summary);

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

    // Kerf 0.12.1 makes this one with a fold in it, calls it valid and exact, and says nothing.
    [Fact]
    public async Task A_patch_that_folds_back_is_said_to_and_a_flat_one_of_the_same_outline_isnt()
    {
        Assert.Equal(["swarf.patch-folds"], Said(await Last(Loop((0, 0, 0), (20, 0, 0), (5, 5, 1), (0, 20, 0)), Patch(Up))));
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
        var refused = Assert.Throws<KerfRefused>(() => Patches.Filled(box.Edges().Where(e => e.Center().Z > 9.99).ToList(), null, new[] { new Point3D(0, 0, 11) }, 1e-6));
        Assert.Equal("modeling.patch-timed-out", refused.Diagnostics[0].Code.Value);
        Assert.True(ErrorValue.From(refused.Diagnostics).RanOutOfTime);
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
    [InlineData(12, "an opening 28.2843 mm across, round (0, 0, 20). The face round (0, 0, 32) (item 2 of the list) joins no other.")]
    public async Task A_gap_is_an_error_saying_where_and_how_wide(double up, string words)
    {
        var box = Block20();
        var lid = Patch(Edges(box, Highest)).Named("lid");
        var error = ErrorOf(await Last(box, lid, Listed(PickFaces(box, Lowest), Moved(lid, 0, 0, up), PickFaces(box, Middle)), Enclose()));
        Assert.Equal("swarf.enclose-open", error.Code);
        Assert.Contains(words, error.Message, StringComparison.Ordinal);
        if (up < 1)
        {
            Assert.Matches(@"near \(-?[\d.]+, -?[\d.]+, 20(\.\d+)?\)\.$", error.Message);
        }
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

        await Refuses("swarf.enclose-open", "There is an opening 28.2843 mm across, round (0, 0, 20).", box, Listed(PickFaces(box, Lowest), PickFaces(box, Middle)), Enclose());
        await Refuses("swarf.enclose-open", "There are 2 openings, the widest 20 mm across, round (0, 0, 20).", can, Node("op.enclose", ("faces", Faces(can, Round))));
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
}
