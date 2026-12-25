using System.Globalization;
using Kerf.Geometry;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Openings, bridges and curves on faces (steps 25 to 27 of docs/kerf-features.md), each case built by the graph, from its file
/// read back and by its exported C#, which must agree. Each curve is held to where it must lie by plain geometry, never by what is said of it.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(20, "Many cases, each built in the graph, from its file and in compiled C# (24 December 2026).")]
public sealed class FaceCurveTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const string Top = ".GroupBy(Axis.Z).Last()", Bottom = ".GroupBy(Axis.Z).First()", Walls = ".GroupBy(Axis.Z)[1]", Round = ".Where(GeomType.Cylinder)";

    private static Node Listed(params Node[] items) => Node("value.list").WithBlocks(Block.Of("items", items));

    private static Selector Faces(Node of, string steps) => Select("select.faces", Ref(of), steps);

    private static Node PickFaces(Node of, string steps) => Node("select.faces", ("select", Faces(of, steps)));

    private static Selector Edges(Node of, string steps) => Select("select.edges", Ref(of), steps);

    private static Node Block20() => Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(20))).Named("box");

    private static Node Can(double diameter = 20, double height = 40) => Node("part.cylinder", ("diameter", Mm(diameter)), ("height", Mm(height)), ("align", Choice("centre"))).Named("can");

    private static Node Line(string name, double x1, double y1, double z1, double x2, double y2, double z2) =>
        Node("curve.line", ("start", Vector(x1, y1, z1)), ("end", Vector(x2, y2, z2))).Named(name);

    private static Node Arc(string name, double radius, double from, double to) =>
        Sketch(string.Create(CultureInfo.InvariantCulture, $"arc a (0, 0) ({radius * Cos(from)}, {radius * Sin(from)}) ({radius * Cos(to)}, {radius * Sin(to)})\nfix a")).Named(name);

    private static double Cos(double degrees) => Math.Round(Math.Cos(degrees * Math.PI / 180), 12);

    private static double Sin(double degrees) => Math.Round(Math.Sin(degrees * Math.PI / 180), 12);

    private static Node At(Node sketch, double height, string name) => Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneOf("XY", height))).Named(name);

    private static Node Opening(Argument faces, params (string, Argument)[] given) => Node("curve.opening", [("faces", faces), .. given]).Named("opening");

    private static Node Bridge(Node from, Node to, params (string, Argument)[] given) => Node("curve.bridge", [("from", Ref(from)), ("to", Ref(to)), .. given]).Named("bridge");

    private static Node Patch(params (string, Argument)[] given) => Node("op.patch", [("edges", Up), .. given]);

    private static Task<Value> Last(params Node[] nodes) => Of(Linked(nodes));

    // The last node's value, the same from its file read back, and the same from its exported code, with the same warnings and codes.
    private static async Task<Value> Of(Graph graph, bool again = true)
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

        Assert.All(value.Warnings.Where(w => w.Code is not (BuiltIn.NotRemembered or BuiltIn.MadeFromChangedSelection)), w => Assert.Contains(w.Code, said[0]));
        if (!again)
        {
            return value;
        }

        var read = GraphFile.Read(GraphFile.Write(graph));
        Assert.True(ExportSweep.Same((await new Evaluator().Evaluate(read, Token))[read.Nodes[^1].Id], built, out why), $"Read again: {why}");
        return value;
    }

    private static string Words(Value v) => v is ErrorValue e ? $"{e.Code}: {e.Message} / {e.Try} / {e.Detail}" : v.Summary;

    private static CurveValue CurveOf(Value v) => v as CurveValue ?? throw new Xunit.Sdk.XunitException($"Not a curve: {Words(v)}");

    private static SurfaceValue SurfaceOf(Value v) => v as SurfaceValue ?? throw new Xunit.Sdk.XunitException($"Not a surface: {Words(v)}");

    private static ErrorValue ErrorOf(Value v, string code)
    {
        var error = v as ErrorValue ?? throw new Xunit.Sdk.XunitException($"Not an error: {Words(v)}");
        Assert.True(error.Code == code, Words(v));
        return error;
    }

    private static List<string> Said(Value v) => [.. v.Warnings.Select(w => w.Code).Where(c => c != BuiltIn.NotRemembered)];

    private static string Figure(CurveValue v, string name) => v.Figures.Single(f => f.Name == name).Text(Settings.Default);

    private static IEnumerable<Point3D> Places(CurveValue v, int each = 60) => v.Segments.SelectMany(s => Enumerable.Range(0, each + 1).Select(k => s.PositionAt(k / (double)each)));

    // ----- A Patch that bends as the faces do

    // Two strips of one tube of radius 10, with a strip missing between them: what bends as they do is the tube.
    private static Node[] Tube(params (string, Argument)[] given)
    {
        var (a, b, gap) = (Arc("a", 10, 0, 60), Arc("b", 10, 120, 180), Arc("g", 10, 60, 120));
        var one = Listed(At(a, 0, "a0"), At(a, 20, "a1")).Named("ones");
        var sheet = Node("op.surface-loft", ("sections", Ref(one))).Named("sheet");
        var two = Listed(At(b, 0, "b0"), At(b, 20, "b1")).Named("twos");
        var other = Node("op.surface-loft", ("sections", Ref(two))).Named("other");
        var beside = Node("list.push", ("list", Ref(Empty)), ("item", Ref(sheet))).Named("one-beside");
        var both = Node("list.push", ("list", Ref(beside)), ("item", Ref(other))).Named("beside");
        var loop = Listed(At(gap, 0, "low"), At(gap, 20, "high"), Line("left", 10 * Cos(60), 10 * Sin(60), 0, 10 * Cos(60), 10 * Sin(60), 20), Line("right", 10 * Cos(120), 10 * Sin(120), 0, 10 * Cos(120), 10 * Sin(120), 20)).Named("loop");
        return [a, b, gap, one, sheet, two, other, Empty, beside, both, loop, Patch([("beside", Choice("curvature")), ("faces", Ref(both)), .. given])];
    }

    private static readonly Node Empty = Node("value.list").Named("empty");

    [Fact]
    public async Task A_patch_between_two_strips_of_a_tube_bends_as_they_do_and_is_the_tube()
    {
        var made = SurfaceOf(await Of(Linked(Tube()), again: false));
        Assert.True(Math.Abs(made.Area - (20 * 10 * Math.PI / 3)) < 0.05, $"{made.Area} {string.Join("; ", made.Figures.Select(f => f.Name + " " + f.Text(Settings.Default)))} {string.Join(";", made.Warnings.Select(w => w.Message))}");
        // The nodes of a mesh of it are on it.
        var nodes = made.Shown.Shape.Mesh(new MeshOptions { LinearDeflection = 0.01 }, cancellationToken: Token).Value.NodePositions.ToArray();
        Assert.True(nodes.Length > 30);
        for (var k = 0; k < nodes.Length; k += 3)
        {
            Assert.Equal(10, Math.Sqrt((nodes[k] * nodes[k]) + (nodes[k + 1] * nodes[k + 1])), 0.01);
        }

        Assert.Contains(made.Figures, f => f.Name == "Bends as they do");
        Assert.All(Said(made), c => Assert.Equal("swarf.patch-bends-apart", c));
    }

    [Fact]
    public async Task A_ball_cut_level_is_carried_on_with_its_curvature_to_a_whole_ball()
    {
        var ball = Node("part.sphere", ("diameter", Mm(20)), ("align", Choice("centre"))).Named("ball");
        var half = Node("op.split", ("shape", Ref(ball)), ("plane", PlaneOf("XY")), ("keep", Choice("bottom"))).Named("half");
        var made = SurfaceOf(await Last(ball, half, Node("op.patch", ("edges", Edges(half, Top)), ("beside", Choice("curvature")), ("faces", Faces(half, ".Where(GeomType.Sphere)")))));
        Assert.Equal(200 * Math.PI, made.Area, 6);
        Assert.Empty(Said(made));
    }

    // Through points is hidden while a patch bends as the faces do, so what to do about a swell doesn't name it: and what it says to do works.
    [Fact]
    public async Task A_swell_that_bends_as_the_faces_do_says_a_way_out_that_is_there()
    {
        var ball = Node("part.sphere", ("diameter", Mm(20)), ("align", Choice("centre"))).Named("ball");
        var cap = Node("op.split", ("shape", Ref(ball)), ("plane", PlaneOf("XY", -6)), ("keep", Choice("bottom"))).Named("cap");
        Node On(string beside) => beside == "free" ? Node("op.patch", ("edges", Edges(cap, Top))) :
            Node("op.patch", ("edges", Edges(cap, Top)), ("beside", Choice(beside)), ("faces", Faces(cap, ".Where(GeomType.Sphere)")));
        var swells = SurfaceOf(await Last(ball, cap, On("curvature"))).Warnings.Single(w => w.Code == "swarf.patch-swells");
        Assert.DoesNotContain("Through points", swells.Try, StringComparison.Ordinal);
        Assert.Contains("set Beside the loop to Free", swells.Try, StringComparison.Ordinal);
        Assert.Empty(Said(SurfaceOf(await Last(ball, cap, On("free")))));
    }

    [Fact]
    public async Task Bending_as_faces_that_bend_different_ways_at_a_corner_is_refused_in_words()
    {
        var box = Block20();
        var soft = Node("op.fillet", ("edges", Edges(box, Top)), ("radius", Mm(4))).Named("soft");
        var error = ErrorOf(await Last(box, soft, Node("op.patch", ("edges", Edges(soft, Top)), ("beside", Choice("curvature")), ("faces", Faces(soft, Round)))), "modeling.patch-corner-overconstrained");
        Assert.Contains("bend different ways", error.Message, StringComparison.Ordinal);
    }

    // ----- Openings

    [Fact]
    public async Task The_one_opening_of_a_box_without_its_top_is_filled_by_a_patch()
    {
        var box = Block20();
        var faces = Listed(PickFaces(box, Bottom), PickFaces(box, Walls)).Named("open");
        var opening = CurveOf(await Last(box, faces, Opening(Up)));
        Assert.True(opening.Closed);
        Assert.Equal(80, opening.Length, 9);
        Assert.All(Places(opening), p => Assert.Equal(20, p.Z, 9));
        Assert.Empty(Said(opening));
        Assert.Equal("1, this one", Figure(opening, "Openings"));
        Assert.Equal(400, SurfaceOf(await Last(box, faces, Opening(Up), Patch())).Area, 9);
    }

    [Fact]
    public async Task Several_openings_are_listed_until_one_is_chosen()
    {
        var box = Block20();
        // Four walls: open at the top and the bottom, both 80 mm round.
        ErrorValue error = ErrorOf(await Last(box, Opening(Faces(box, Walls))), "swarf.opening-several");
        Assert.Contains("2 openings", error.Message, StringComparison.Ordinal);
        Assert.Contains("(0, 0, 20) mm", error.Message, StringComparison.Ordinal);
        ErrorOf(await Last(box, Opening(Faces(box, Walls), ("which", Choice("largest")))), "swarf.opening-either");
        var near = CurveOf(await Last(box, Opening(Faces(box, Walls), ("which", Choice("near")), ("near", Vector(3, 9, 21)))));
        Assert.All(Places(near), p => Assert.Equal(20, p.Z, 9));
        Assert.Empty(Said(near));
        ErrorOf(await Last(box, Opening(Faces(box, Walls), ("which", Choice("near")), ("near", Vector(0, 0, 10)))), "swarf.opening-either");
        Assert.Equal(["swarf.nearest-is-far"], Said(await Last(box, Opening(Faces(box, Walls), ("which", Choice("near")), ("near", Vector(0, 0, 90))))));
        // A sheet with a hole in it: its outer edge is the larger opening.
        var drill = Can(6, 60);
        var bored = Node("op.cut", ("target", Ref(box)), ("tool", Ref(drill))).Named("bored");
        var outer = CurveOf(await Last(box, drill, bored, Opening(Faces(bored, Top), ("which", Choice("largest")))));
        Assert.Equal(80, outer.Length, 9);
        var hole = CurveOf(await Last(box, drill, bored, Opening(Faces(bored, Top), ("which", Choice("near")), ("near", Vector(3, 0, 20)))));
        Assert.Equal(6 * Math.PI, hole.Length, 7);
        Assert.Equal("2, of which this is 2, counted from the largest", Figure(hole, "Openings"));
    }

    // Sixteen tiles with two missing, touching at a corner: the two are one opening that comes to the corner twice, and no loop.
    [Fact]
    public async Task Two_holes_that_touch_at_a_corner_say_so()
    {
        async Task<Value> Tiles(double at, params (string, Argument)[] given)
        {
            var tiles = new List<Node>();
            var tops = new List<Node>();
            double[] sizes = [10, at, 20 - at, 10];
            for (var x = 0; x < 4; x++)
            {
                for (var y = 0; y < 4; y++)
                {
                    if ((x, y) is not ((1, 1) or (2, 2)))
                    {
                        var tile = Node("part.box", ("length", Mm(sizes[x])), ("width", Mm(10)), ("height", Mm(5))).Named($"t{x}{y}");
                        var placed = Node("op.move", ("shape", Ref(tile)), ("by", Vector(sizes.Take(x).Sum() + (sizes[x] / 2), (10 * y) + 5, 0))).Named($"p{x}{y}");
                        tiles.AddRange([tile, placed]);
                        tops.Add(PickFaces(placed, Top));
                    }
                }
            }

            return await Last([.. tiles, Listed([.. tops]).Named("tops"), Opening(Up, given)]);
        }

        var error = ErrorOf(await Tiles(10, ("which", Choice("near")), ("near", Vector(10, 15, 5))), "swarf.opening-touches");
        Assert.Contains("comes twice to one place, (20, 20, 5) mm", error.Message, StringComparison.Ordinal);
        Assert.Equal("faces", error.Input);
    }

    [Fact]
    public async Task What_closes_all_round_says_it_has_no_opening()
    {
        var box = Block20();
        Assert.Contains("closed all round", ErrorOf(await Last(box, Opening(Ref(box))), "swarf.opening-none").Message, StringComparison.Ordinal);
        ErrorOf(await Last(box, Opening(Faces(box, ""))), "swarf.opening-none");
    }

    [Fact]
    public async Task A_seam_left_open_is_said_to_be_one()
    {
        var box = Block20();
        var lid = Node("op.move", ("shape", Ref(box)), ("by", Vector(0, 0, 0.001))).Named("lid");
        var nearly = Listed(PickFaces(box, Bottom), PickFaces(box, Walls), PickFaces(lid, Top)).Named("nearly");
        var made = await Last(box, lid, nearly, Opening(Up, ("which", Choice("near")), ("near", Vector(10, 0, 20))));
        // The two sides of the seam are 0.001 mm apart: either the point can't tell them apart, or the one taken is said to be a seam.
        Assert.True(made is ErrorValue { Code: "swarf.opening-either" } || Said(made).Contains("swarf.opening-seam"), Words(made));
    }

    // ----- Which of several, remembered

    // A model that has settled, remembering what it took, and then has one input changed: its last node's value, the same three ways.
    private static async Task<Value> Edited(Node[] made, Node node, string input, Argument to)
    {
        var settled = await Filled(Linked(made));
        var was = (await new Evaluator().Evaluate(settled, Token))[settled.Nodes[^1].Id];
        Assert.False(was is ErrorValue, Words(was));
        Assert.All(was.Warnings, w => Assert.Contains(w.Code, new[] { "swarf.nearest-is-far" }));
        return await Of(settled.Replace(settled[node.Id].WithArgument(input, to)));
    }

    private static string? Changed(Value v)
    {
        Assert.False(v is ErrorValue, Words(v));
        return v.Warnings.SingleOrDefault(w => w.Code == BuiltIn.SelectionChanged) is { } said ? $"{said.Message} {said.Try}" : null;
    }

    private static Node Plate(double length, double width, double height) => Node("part.box", ("length", Mm(length)), ("width", Mm(width)), ("height", Mm(height))).Named("plate");

    private static (Node[] Made, Node Plate, Node Drill, Node Placed, Node Bored) Bored(double x = 0)
    {
        var (plate, drill) = (Plate(40, 40, 5), Can(6, 60));
        var placed = Node("op.move", ("shape", Ref(drill)), ("by", Vector(x, 0, 0))).Named("placed");
        var bored = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(placed))).Named("bored");
        return ([plate, drill, placed, bored], plate, drill, placed, bored);
    }

    // The hole a point chose has gone, or been moved right away: the outer edge is all there is, and a Patch of it is 57 times the size.
    [Fact]
    public async Task Another_opening_taken_after_an_edit_is_said()
    {
        var (made, _, _, placed, bored) = Bored();
        var opening = Opening(Faces(bored, Top), ("which", Choice("near")), ("near", Vector(3, 0, 5)));
        var gone = await Edited([.. made, opening], placed, "by", Vector(100, 0, 0));
        Assert.Contains("Another one is taken than when this was made: it is now the one about (0, 0, 5) mm, 160 mm long, and was the one about (0, 0, 5) mm, 18.85 mm long.", Changed(gone), StringComparison.Ordinal);
        Assert.Contains("put the Nearest point on the one you mean", Changed(gone), StringComparison.Ordinal);
        var patched = SurfaceOf(await Edited([.. made, opening, Patch()], placed, "by", Vector(100, 0, 0)));
        Assert.Equal(1600, patched.Area, 6);
        Assert.Contains(BuiltIn.MadeFromChangedSelection, Said(patched));
    }

    [Fact]
    public async Task Another_mouth_or_side_taken_after_an_edit_is_said()
    {
        var box = Block20();
        var tall = await Edited([box, Opening(Faces(box, Walls), ("which", Choice("near")), ("near", Vector(10, 0, 20)))], box, "height", Mm(45));
        Assert.Contains("it is now the one about (0, 0, 0) mm, 80 mm long, and was the one about (0, 0, 20) mm", Changed(tall), StringComparison.Ordinal);
        // The point by itself says too that it is no longer plain which it means.
        Assert.Contains("swarf.nearest-is-far", Said(tall));
        // A line laid on both sides of a plate.
        var (plate, line) = (Plate(40, 40, 5), Line("line", -10, 0, 30, 10, 0, 30));
        var sides = Listed(PickFaces(plate, Top), PickFaces(plate, Bottom)).Named("sides");
        var under = await Edited([plate, line, sides, OnFaces(line, Ref(sides), ("which", Choice("near")), ("near", Vector(0, 0, 5)))], plate, "height", Mm(12));
        Assert.Contains("it is now the one about (0, 0, 0) mm, 20 mm long, and was the one about (0, 0, 5) mm", Changed(under), StringComparison.Ordinal);
        Assert.Contains("swarf.nearest-is-far", Said(under));
    }

    [Fact]
    public async Task The_largest_opening_becoming_another_is_said()
    {
        var (small, large) = (Plate(10, 10, 5).Named("small"), Plate(12, 12, 5).Named("large"));
        var aside = Node("op.move", ("shape", Ref(large)), ("by", Vector(40, 0, 0))).Named("aside");
        var sheets = Listed(PickFaces(small, Top), PickFaces(aside, Top)).Named("sheets");
        Node[] made = [small, large, aside, sheets, Opening(Up, ("which", Choice("largest")))];
        Assert.Contains("it is now the one about (0, 0, 5) mm, 60 mm long, and was the one about (40, 0, 5) mm", Changed(await Edited(made, small, "length", Mm(20))), StringComparison.Ordinal);
        Assert.Null(Changed(await Edited(made, small, "length", Mm(11))));
        Assert.Null(Changed(await Edited(made, large, "length", Mm(30))));
        Assert.Null(Changed(await Edited(made, aside, "by", Vector(60, 20, 0))));
    }

    // The same one, grown, moved a little, or carried with its part, is followed with nothing said.
    [Fact]
    public async Task The_same_one_changed_is_followed_quietly()
    {
        var (made, plate, drill, placed, bored) = Bored();
        Node[] near = [.. made, Opening(Faces(bored, Top), ("which", Choice("near")), ("near", Vector(3, 0, 5)))];
        foreach (var (node, input, to, round) in new (Node, string, Argument, double)[]
        {
            (drill, "diameter", Mm(12), 12 * Math.PI), (drill, "diameter", Mm(2), 2 * Math.PI),
            (placed, "by", Vector(2, 1, 0), 6 * Math.PI), (plate, "length", Mm(90), 6 * Math.PI), (plate, "height", Mm(6), 6 * Math.PI),
        })
        {
            var now = CurveOf(await Edited(near, node, input, to));
            Assert.Equal(round, now.Length, 6);
            Assert.True(Said(now).Count == 0, $"{input} {round}: {string.Join("; ", now.Warnings.Select(w => w.Message))}");
        }

        // Grown till the point is about as near the outer edge, that is said of the point, and not that it is another.
        var wide = await Edited(near, drill, "diameter", Mm(30));
        Assert.Equal(["swarf.nearest-is-far"], Said(wide));
        // A point made from the part goes with it: the top mouth of four walls, however tall, wherever they are moved to and however they are turned.
        var box = Block20();
        var moved = Node("op.move", ("shape", Ref(box)), ("by", Vector(0, 0, 0))).Named("moved");
        var turned = Node("op.rotate", ("shape", Ref(moved)), ("axis", AxisOf("Z")), ("angle", Deg(0))).Named("turned");
        var corner = Node("point.along", ("curve", Edges(turned, ".GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()")), ("measured", Choice("part")), ("part", Plain(0.5))).Named("corner");
        Node[] walls = [box, moved, turned, corner, Opening(Faces(turned, Walls), ("which", Choice("near")), ("near", Ref(corner)))];
        foreach (var (node, input, to) in new (Node, string, Argument)[] { (box, "height", Mm(45)), (box, "height", Mm(3)), (moved, "by", Vector(30, -500, 70)), (turned, "angle", Deg(20)) })
        {
            var now = await Edited(walls, node, input, to);
            Assert.True(Changed(now) is null, $"{input}: {Changed(now)}");
        }
    }

    // Where a point was put about midway, or nothing plainly answers to what was there, that is said, not guessed.
    [Fact]
    public async Task A_choice_that_cant_be_told_is_said()
    {
        var box = Block20();
        Assert.Equal(["swarf.nearest-is-far"], Said(await Last(box, Opening(Faces(box, Walls), ("which", Choice("near")), ("near", Vector(10, 0, 13))))));
        // One sheet, and then another somewhere else.
        var (one, other) = (Plate(10, 10, 5).Named("one"), Plate(8, 6, 5).Named("other"));
        var away = Node("op.move", ("shape", Ref(other)), ("by", Vector(100, 0, 0))).Named("away");
        Node[] made = [one, other, away, Opening(Faces(one, Top), ("which", Choice("largest")))];
        Assert.Contains("can't be told", Changed(await Edited(made, made[^1], "faces", Faces(away, Top))), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Where_faces_meet_remembers_which_too()
    {
        var (can, ball) = (Can(), Node("part.sphere", ("diameter", Mm(40)), ("align", Choice("centre"))).Named("ball"));
        var within = Node("op.move", ("shape", Ref(can)), ("by", Vector(5, 0, 0))).Named("within");
        var lift = Node("op.move", ("shape", Ref(ball)), ("by", Vector(0, 0, 0))).Named("lift");
        Node[] made = [can, ball, within, lift, Meet(Faces(within, Round), Faces(lift, ".Where(GeomType.Sphere)"), ("which", Choice("near")), ("near", Vector(5, 10, 16)))];
        Assert.Null(Changed(await Edited(made, lift, "by", Vector(0, 0, 1))));
        Assert.Contains("Another one is taken", Changed(await Edited(made, lift, "by", Vector(0, 0, -31))), StringComparison.Ordinal);
    }

    // In a function, which is taken is remembered for each call; and a curve of picked edges laid down remembers where it starts beside it.
    [Fact]
    public async Task Each_call_remembers_which_it_took_beside_where_its_curve_starts()
    {
        var high = new FunctionInput("high", ValueKind.Number, Dimension.Length);
        var plate = Node("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", new Input("high"))).Named("plate");
        var bar = Node("op.move", ("shape", Ref(Bar)), ("by", Vector(0, 0, 60))).Named("bar");
        var sides = Listed(PickFaces(plate, Top), PickFaces(plate, Bottom)).Named("sides");
        var laid = Node("curve.on-faces", ("curve", Edges(bar, ".ParallelTo(Axis.X).GroupBy(Axis.Z).First().GroupBy(Axis.Y).First()")), ("faces", Ref(sides)), ("which", Choice("near")), ("near", Vector(0, -5, 10)));
        var function = new Function("fn.laid", "Laid", [high], Body(plate, Bar, bar, sides, laid));
        var (one, two) = (Node("fn.laid", ("high", Mm(10))), Node("fn.laid", ("high", Mm(11))));
        var settled = await Filled(new Graph(Body(one, two)) { Functions = [function] });
        var taken = settled.EveryNode().Single(n => n.Operation == "curve.on-faces").Taken!;
        Assert.Equal(2, taken.Cases.Count);
        Assert.All(taken.Cases.Entries, c => Assert.True(c.Value.Expect is { Types: ["open"], Places.Count: 5, Among.Count: 2, AmongNear: not null }, c.Value.Expect.ToString()));
        Assert.Empty((await Of(settled)).Warnings);
        var results = await new Evaluator().Evaluate(settled.Replace(settled[two.Id].WithArgument("high", Mm(24))), Token);
        Assert.DoesNotContain(results[one.Id].Warnings, w => w.Code is BuiltIn.SelectionChanged or BuiltIn.MadeFromChangedSelection);
        Assert.Contains(results[two.Id].Warnings, w => w.Code is BuiltIn.SelectionChanged or BuiltIn.MadeFromChangedSelection);
        var said = new List<IReadOnlyList<string>>();
        ExportSweep.Build([CSharpExport.Export(settled.Replace(settled[two.Id].WithArgument("high", Mm(24))))], said);
        Assert.Contains(BuiltIn.SelectionChanged, said[0]);
    }

    private static readonly Node Bar = Node("part.box", ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(4))).Named("raw-bar");

    [Fact]
    public async Task What_was_taken_is_kept_in_the_file_which_refuses_what_it_couldnt_be()
    {
        var box = Block20();
        Node[] made = [box, Opening(Faces(box, Walls), ("which", Choice("near")), ("near", Vector(10, 0, 20)))];
        // Remembering nothing, it says so, by the node and by the code: one of several was chosen.
        var bare = Linked(made);
        bare = bare.Replace(bare.Nodes[^1] with { Taken = Selector.OfPlaces() });
        Assert.Contains((await Of(bare)).Warnings, w => w.Code == BuiltIn.NotRemembered && w.Try!.Contains("the one you mean", StringComparison.Ordinal));
        var graph = await Filled(Linked(made));
        var text = GraphFile.Write(graph);
        Assert.Equal(graph.Nodes[^1].Taken!.Expect, GraphFile.Read(text).Nodes[^1].Taken!.Expect);
        void Refuses(string from, string to, string why)
        {
            Assert.Contains(from, text, StringComparison.Ordinal);
            Assert.Contains(why, Assert.Throws<GraphFileException>(() => GraphFile.Read(text.Replace(from, to, StringComparison.Ordinal))).Message, StringComparison.Ordinal);
        }

        Refuses("[-10, -10, 0, 10, 10, 0, 80]", "[-10, -10, 0, 10, 10, 0]", "each seven numbers");
        Refuses("[-10, -10, 0, 10, 10, 0, 80]", "[10, -10, 0, -10, 10, 0, 80]", "the least corner of the box");
        var chosen = graph.Nodes[^1].Taken!.Expect!.AmongChosen;
        Refuses($"\"among-chosen\": {chosen}", "\"among-chosen\": 2", "which was taken, from 0");
        // The largest needs no point; the only one is no choice, and nothing of it is missed.
        var tile = Plate(9, 9, 9);
        Assert.True((await Filled(Linked(tile, Opening(Faces(tile, Top), ("which", Choice("largest")))))).Nodes[^1].Taken?.Expect is { AmongNear: null, Among.Count: 1 });
        var only = await Filled(Linked(tile, Opening(Faces(tile, Top))));
        Assert.True(only.Nodes[^1].Taken?.Expect is { NothingChosen: true });
        Assert.Empty((await Of(only.Replace(only.Nodes[^1] with { Taken = Selector.OfPlaces() }))).Warnings);
    }

    // ----- Bridges

    private static (Vector3D Way, Vector3D Bend) Leaving(CurveValue v, bool end)
    {
        // By steps along it, measured apart from Kerf's derivatives.
        const double h = 1e-3;
        var s = v.Segments[^1];
        var length = s.Length;
        Point3D At(double d) => s.PositionAt(end ? 1 - (d / length) : d / length);
        var (p, q, r) = (At(0), At(h), At(2 * h));
        var way = (q - p) * (1 / h);
        return (((r - p) * (-1.0 / (2 * h))) + (way * 2), ((r - q) - (q - p)) * (1 / (h * h)));
    }

    [Fact]
    public async Task A_bridge_leaves_one_line_and_joins_the_other_with_no_corner_and_no_bend_at_either()
    {
        var (a, b) = (Line("a", 0, 0, 0, 10, 0, 0), Line("b", 20, 5, 3, 30, 5, 3));
        var made = CurveOf(await Last(a, b, Bridge(a, b)));
        Assert.True(made.Start.DistanceTo(new Point3D(10, 0, 0)) < 1e-9 && made.End.DistanceTo(new Point3D(20, 5, 3)) < 1e-9);
        // Its two halves are the same turned over, so its middle is half way.
        Assert.True(made.Segments[0].PositionAt(0.5).DistanceTo(new Point3D(15, 2.5, 1.5)) < 1e-6);
        foreach (var end in new[] { false, true })
        {
            var (way, bend) = Leaving(made, end);
            Assert.True((way - new Vector3D(end ? -1 : 1, 0, 0)).Magnitude < 1e-4, $"{way}");
            Assert.True(bend.Magnitude < 0.01, $"{bend}");
        }

        Assert.Equal("the end of the first curve to the start of the second curve, with no corner, bending as each does", Figure(made, "Joins"));
        // Without the bend, it is a cubic, which bends at once.
        var smooth = CurveOf(await Last(a, b, Bridge(a, b, ("meets", Choice("smooth")))));
        Assert.True(Leaving(smooth, false).Bend.Magnitude > 0.05);
        var wide = CurveOf(await Last(a, b, Bridge(a, b, ("from-reach", Plain(2)), ("to-reach", Plain(2)))));
        Assert.True(wide.Length > made.Length + 1);
    }

    [Fact]
    public async Task A_bridge_from_an_arc_bends_as_the_arc_does()
    {
        var (arc, line) = (Arc("arc", 10, 0, 90), Line("line", -30, 20, 0, -40, 20, 0));
        var made = CurveOf(await Last(arc, line, Bridge(arc, line)));
        Assert.True(made.Start.DistanceTo(new Point3D(0, 10, 0)) < 1e-6);
        var (way, bend) = Leaving(made, false);
        Assert.True((way - new Vector3D(-1, 0, 0)).Magnitude < 1e-4, $"{way}");
        Assert.True((bend - new Vector3D(0, -0.1, 0)).Magnitude < 0.003, $"{bend}");
        // From part-way along it, either way.
        var on = CurveOf(await Last(arc, line, Bridge(arc, line, ("from-where", Choice("part")), ("from-part", Plain(0.5)))));
        Assert.True(on.Start.DistanceTo(new Point3D(10 * Cos(45), 10 * Sin(45), 0)) < 1e-6);
        Assert.True((Leaving(on, false).Way - new Vector3D(-Sin(45), Cos(45), 0)).Magnitude < 1e-4);
        var back = CurveOf(await Last(arc, line, Bridge(arc, line, ("from-where", Choice("part")), ("from-other-way", new Literal(new BooleanValue(true))))));
        Assert.True((Leaving(back, false).Way - new Vector3D(Sin(45), -Cos(45), 0)).Magnitude < 1e-4);
    }

    // From the joint of a polyline the bridge carries on the leg it leaves; arriving at one, it runs on into the next leg.
    [Theory]
    [InlineData(false, 1, 0)]
    [InlineData(true, 0, -1)]
    public async Task A_bridge_from_a_corner_carries_on_the_leg_it_leaves(bool otherWay, double x, double y)
    {
        var bent = Node("curve.polyline", ("points", new ArgumentList([Vector(0, 0, 0), Vector(10, 0, 0), Vector(10, 10, 0)]))).Named("bent");
        var far = Line("far", 40, -30, 9, 50, -30, 9);
        var made = CurveOf(await Last(bent, far, Bridge(bent, far, ("from-where", Choice("part")), ("from-other-way", new Literal(new BooleanValue(otherWay))))));
        Assert.True(made.Start.DistanceTo(new Point3D(10, 0, 0)) < 1e-9);
        Assert.True((Leaving(made, false).Way - new Vector3D(x, y, 0)).Magnitude < 1e-3, $"{Leaving(made, false).Way}");
    }

    [Fact]
    public async Task Bridges_that_cant_be_told_or_made_are_refused_in_words()
    {
        var a = Line("a", 0, 0, 0, 10, 0, 0);
        var beside = Line("beside", 0, 8, 0, 10, 8, 0);
        ErrorOf(await Last(a, beside, Bridge(a, beside)), "swarf.bridge-either-end");
        CurveOf(await Last(a, beside, Bridge(a, beside, ("from-where", Choice("end")), ("to-where", Choice("end")))));
        var on = Line("on", 20, 0, 0, 30, 0, 0);
        ErrorOf(await Last(a, on, Bridge(a, on, ("from-where", Choice("start")), ("to-where", Choice("end")))), "modeling.bridge-loops");
        var touching = Line("touching", 10, 0, 0, 10, 9, 0);
        ErrorOf(await Last(a, touching, Bridge(a, touching)), "swarf.points-together");
        // All but touching, it is made, too small to see, and that is said.
        foreach (var (gap, said) in new (double, string[])[] { (0.0002, ["swarf.bridge-short"]), (0.02, []) })
        {
            var nearly = Line("nearly", 10 + gap, 0, 0, 10 + gap, 9, 0);
            Assert.Equal(said, Said(await Last(a, nearly, Bridge(a, nearly))));
        }

        var ring = Sketch("circle c (30, 20) 2.5\nfix c").Named("ring");
        ErrorOf(await Last(a, ring, Bridge(a, ring)), "swarf.bridge-closed");
        CurveOf(await Last(a, ring, Bridge(a, ring, ("to-where", Choice("part")), ("to-part", Plain(0.25)))));
    }

    // ----- On faces

    private static Node OnFaces(Node curve, Argument faces, params (string, Argument)[] given) => Node("curve.on-faces", [("curve", Ref(curve)), ("faces", faces), .. given]);

    [Fact]
    public async Task A_line_laid_on_a_can_lies_on_it_and_looks_like_the_line()
    {
        var (can, line) = (Can(), Line("line", -8, -20, -5, 8, -20, 5));
        var way = ("direction", (Argument)Vector(0, 1, 0));
        var several = ErrorOf(await Last(can, line, OnFaces(line, Faces(can, Round), way)), "swarf.several-curves");
        Assert.True(several.Message.Contains("2 separate curves", StringComparison.Ordinal), several.Message);
        Assert.Equal("which", several.Input);
        var made = CurveOf(await Last(can, line, OnFaces(line, Faces(can, Round), way, ("which", Choice("near")), ("near", Vector(0, -10, 0)))));
        Assert.All(Places(made), p =>
        {
            Assert.Equal(100, (p.X * p.X) + (p.Y * p.Y), 0.002);
            Assert.Equal(p.X * 5 / 8, p.Z, 0.0001);
            Assert.True(p.Y < 0);
        });
        Assert.True(made.Start.DistanceTo(new Point3D(-8, -6, -5)) < 1e-4 && made.End.DistanceTo(new Point3D(8, -6, 5)) < 1e-4);
        Assert.Empty(Said(made));
        Assert.Contains("0.0001 mm", Figure(made, "Off the faces"), StringComparison.Ordinal);
        // A longer line falls past the can's sides, and that is said.
        var wide = Line("wide", -30, -20, 0, 30, -20, 0);
        var part = CurveOf(await Last(can, wide, OnFaces(wide, Faces(can, Round), way, ("which", Choice("near")), ("near", Vector(0, -10, 0)))));
        Assert.Equal(["swarf.curve-part-missed"], Said(part));
        Assert.Equal(10 * Math.PI, part.Length, 0.001);
        // Square to it: a line beside it, up its axis, goes straight in.
        var up = Line("up", 14, 0, -9, 14, 0, 9);
        var square = CurveOf(await Last(can, up, OnFaces(up, Faces(can, Round), ("way", Choice("square")))));
        Assert.All(Places(square), p => Assert.True(Math.Abs(p.X - 10) < 1e-5 && Math.Abs(p.Y) < 1e-5));
        ErrorOf(await Last(can, up, OnFaces(up, Faces(can, Round), ("direction", Vector(0, 1, 0)))), "modeling.projection-misses");
        // One of its faces switched off is said, by the node and by the code it exports.
        var both = Listed(PickFaces(can, Round), PickFaces(can, Top) with { Suppressed = true }).Named("both");
        Assert.Equal(["swarf.curve-item-off"], Said(await Last(can, up, both, OnFaces(up, Ref(both), ("way", Choice("square"))))));
        ErrorOf(await Last(can, up, OnFaces(up, Faces(can, Round), ("direction", Vector(0, 0, 0)))), "swarf.no-direction");
    }

    // A path with corners keeps them where it is laid, as places a sweep turns.
    [Fact]
    public async Task A_path_with_corners_laid_on_faces_keeps_its_corners()
    {
        var disc = Can(100, 20);
        var bent = Node("curve.polyline", ("points", new ArgumentList([Vector(-20, 0, 40), Vector(0, 5, 40), Vector(20, 0, 40)]))).Named("bent");
        var laid = CurveOf(await Last(disc, bent, OnFaces(bent, Faces(disc, Top))));
        Assert.Equal(2, laid.Segments.Count);
        Assert.True(laid.Segments[0].PositionAt(1).DistanceTo(new Point3D(0, 5, 10)) < 1e-5);
        Assert.True(laid.Start.DistanceTo(new Point3D(-20, 0, 10)) < 1e-6);
        var thin = Sketch("circle c (0, 0) 1\nfix c").Named("thin");
        var path = OnFaces(bent, Faces(disc, Top)).Named("laid");
        var pipe = await Last(disc, bent, path, thin, Node("op.sweep", ("path", Ref(path)), ("sketch", Ref(thin)), ("result", Choice("new"))));
        Assert.Equal(129.5245, (pipe as PartValue ?? throw new Xunit.Sdk.XunitException(Words(pipe))).Part.Volume, 0.001);
        // Round a corner of a box, and on a curved wall.
        var box = Block20();
        var rim = Node("curve.of-edges", ("edges", Edges(box, Top))).Named("rim");
        var round = CurveOf(await Last(box, rim, OnFaces(rim, Faces(box, Bottom))));
        Assert.True(round.Closed);
        Assert.Equal(4, round.Segments.Count);
        Assert.Equal(80, round.Length, 6);
        // All that takes a curve finds them: a patch across it, and a bead round it as round the edges themselves.
        var under = OnFaces(rim, Faces(box, Bottom)).Named("under");
        Assert.Equal(400, SurfaceOf(await Last(box, rim, under, Patch())).Area, 6);
        var bit = Sketch("circle c (0, 0) 1\nfix c").Named("bit");
        double Bead(Value v) => (v as PartValue ?? throw new Xunit.Sdk.XunitException(Words(v))).Part.Volume;
        var about = Bead(await Last(box, rim, under, bit, Node("op.sweep", ("path", Ref(under)), ("sketch", Ref(bit)), ("result", Choice("new")))));
        Assert.Equal(Bead(await Last(box, bit, Node("op.sweep", ("path", Edges(box, Bottom)), ("sketch", Ref(bit)), ("result", Choice("new"))))), about, 4);
        var can = Can();
        var zig = Node("curve.polyline", ("points", new ArgumentList([Vector(-6, -20, 0), Vector(0, -20, 5), Vector(6, -20, 0)]))).Named("zig");
        var on = CurveOf(await Last(can, zig, OnFaces(zig, Faces(can, Round), ("direction", Vector(0, 1, 0)), ("which", Choice("near")), ("near", Vector(0, -10, 5)))));
        Assert.Equal(2, on.Segments.Count);
        Assert.True(on.Segments[0].PositionAt(1).DistanceTo(new Point3D(0, -10, 5)) < 1e-4);
    }

    // Corners closer together than any sampling would look for: every one is kept, and every leg between them is a line.
    [Fact]
    public async Task Corners_close_together_on_a_long_path_are_all_kept()
    {
        var plate = Node("part.box", ("length", Mm(1100)), ("width", Mm(40)), ("height", Mm(5))).Named("plate");
        (double X, double Y)[] places = [(-500, 0), (1, 0), (4, 3), (4, 3.01), (4.01, 3.01), (500, -3)];
        var jog = Node("curve.polyline", ("points", new ArgumentList([.. places.Select(p => Vector(p.X, p.Y, 30))]))).Named("jog");
        var laid = CurveOf(await Last(plate, jog, OnFaces(jog, Faces(plate, Top))));
        Assert.Equal(places.Length - 1, laid.Segments.Count);
        for (var k = 1; k < places.Length; k++)
        {
            Assert.True(laid.Segments[k - 1].PositionAt(1).DistanceTo(new Point3D(places[k].X, places[k].Y, 5)) < 1e-9, $"{k}: {laid.Segments[k - 1].PositionAt(1)}");
        }

        // And one of a single degree, from a line to an arc.
        var bend = Sketch(string.Create(CultureInfo.InvariantCulture, $"line l (-30, 0) (0, 0)\narc a ({-20 * Sin(1)}, {20 * Cos(1)}) (0, 0) ({20 - (20 * Sin(1))}, {20 * Cos(1)})\nfix l\nfix a")).Named("bend");
        var high = At(bend, 30, "high");
        Assert.Equal(2, CurveOf(await Last(plate, bend, high, OnFaces(high, Faces(plate, Top)))).Segments.Count);
    }

    // A line over two plates 5 mm apart, whose middle falls just on the first one's edge: Kerf's fault, said in words, and the way out they give works.
    [Fact]
    public async Task A_line_whose_middle_is_on_an_edge_of_a_face_says_what_to_change()
    {
        var plate = Node("part.box", ("length", Mm(100)), ("width", Mm(40)), ("height", Mm(5))).Named("plate");
        var other = Node("op.move", ("shape", Ref(plate)), ("by", Vector(105, 0, 0))).Named("other");
        var tops = Listed(PickFaces(plate, Top), PickFaces(other, Top)).Named("tops");
        Task<Value> Laid(double to)
        {
            var line = Line("line", -30, 0, 20, to, 0, 20);
            return Last(plate, other, tops, line, OnFaces(line, Ref(tops), ("which", Choice("near")), ("near", Vector(0, 0, 5))));
        }

        var error = ErrorOf(await Laid(130), "modeling.curve-inexact");
        Assert.Contains("middle falls just on the edge", error.Message, StringComparison.Ordinal);
        Assert.Contains("a little longer or shorter at one end", error.Try, StringComparison.Ordinal);
        foreach (var to in new[] { 130.5, 129.5 })
        {
            Assert.Equal(80, CurveOf(await Laid(to)).Length, 6);
        }

        // In Kerf alone: once it gives the two pieces, or the nearer, the words of the middle can go from Explain.
        static Kerf.Topology.Face Of(double x) => ((Part)(Kerf.Topology.Placement.Translation(new Vector3D(x, 0, 0)) * (Part)new Box(100, 40, 5))).Faces().OrderByDescending(f => f.PositionAt(0.5, 0.5).Z).First();
        var made = ProjectedCurve.Make(new Kerf.Modeling.Line(new Point3D(-30, 0, 20), new Point3D(130, 0, 20)), [Of(0), Of(105)], new ProjectionOptions { Direction = new Vector3D(0, 0, -1), Near = new Point3D(0, 0, 2.5) });
        Assert.True(made.Error is { Code.Value: "modeling.curve-inexact" }, "Kerf now lays a line whose middle is on a face's edge: take the words of the middle out of Explain.");
    }

    // What a Kerf fit leaves where a smooth curve closes, or runs on from one edge to the next, is taken out: a sweep follows it all the way round.
    [Theory]
    [InlineData("a circle on a plate")]
    [InlineData("a rounded rectangle on a plate")]
    [InlineData("a ring square on a can")]
    [InlineData("a circle on a ball")]
    [InlineData("a circle off the middle of a ball")]
    [InlineData("a circle turned on a plate")]
    [InlineData("two views")]
    public async Task A_smooth_closed_curve_is_smooth_where_it_closes_and_is_swept(string which)
    {
        var plate = Node("part.box", ("length", Mm(80)), ("width", Mm(60)), ("height", Mm(5))).Named("plate");
        var ball = Node("part.sphere", ("diameter", Mm(60)), ("align", Choice("centre"))).Named("ball");
        var disc = Sketch("circle c (0, 0) 10\nfix c").Named("disc");
        var rounded = Sketch("line a (-16, -10) (16, -10)\narc b (16, -6) (16, -10) (20, -6)\nline c (20, -6) (20, 6)\narc d (16, 6) (20, 6) (16, 10)\nline e (16, 10) (-16, 10)\n" +
                             "arc f (-16, 6) (-16, 10) (-20, 6)\nline g (-20, 6) (-20, -6)\narc h (-16, -6) (-20, -6) (-16, -10)\n" + string.Join("\n", "abcdefgh".Select(c => $"fix {c}"))).Named("rounded");
        var tilted = Line("tilted", -12, 0, 0, 12, 0, 6);
        const string skin = ".Where(GeomType.Sphere)";
        var (high, can, ring) = (At(disc, 50, "high"), Can(), Sketch("circle c (0, 0) 15\nfix c").Named("ring"));
        var aside = Node("op.move", ("shape", Ref(disc)), ("by", Vector(8, 3, 50))).Named("aside");
        var turned = Node("op.rotate", ("shape", Ref(disc)), ("axis", AxisOf("Z")), ("angle", Deg(37))).Named("turned");
        (string, Argument)[] Near(double x, double y, double z) => [("which", Choice("near")), ("near", Vector(x, y, z))];
        // How far off a place is, by plain geometry.
        double Round10(Point3D p, double x = 0, double y = 0) => Math.Abs(Math.Sqrt(((p.X - x) * (p.X - x)) + ((p.Y - y) * (p.Y - y))) - 10);
        (Node[] made, Func<Point3D, double>? off) = which switch
        {
            "a circle on a plate" => (new[] { plate, disc, high, OnFaces(high, Faces(plate, Top)) }, p => Math.Max(Round10(p), Math.Abs(p.Z - 5))),
            "a rounded rectangle on a plate" => ([plate, rounded, OnFaces(rounded, Faces(plate, Top))], p => Math.Abs(p.Z - 5)),
            "a ring square on a can" => ([can, ring, OnFaces(ring, Faces(can, Round), ("way", Choice("square")))], p => Math.Max(Round10(p), Math.Abs(p.Z))),
            "a circle on a ball" => ([ball, disc, high, OnFaces(high, Faces(ball, skin), Near(10, 0, 28))], p => Math.Max(Round10(p), Math.Abs(p.Z - Math.Sqrt(800)))),
            "a circle off the middle of a ball" => ([ball, disc, aside, OnFaces(aside, Faces(ball, skin), Near(18, 3, 23))], p => Math.Max(Round10(p, 8, 3), Math.Abs((p - new Point3D(0, 0, 0)).Magnitude - 30))),
            "a circle turned on a plate" => ([plate, disc, turned, OnFaces(turned, Faces(plate, Top))], p => Math.Max(Round10(p), Math.Abs(p.Z - 5))),
            _ => (new[] { disc, tilted, Views(disc, tilted) }, (Func<Point3D, double>)(p => Math.Max(Round10(p), Math.Abs(p.Z - ((p.X + 12) / 4))))),
        };
        var laid = CurveOf(await Last(made));
        Assert.True(laid.Closed);
        Assert.Empty(Said(laid));
        // No sliver, no turn from one piece to the next, and no further off than the node says.
        Assert.All(laid.Segments, s => Assert.True(s.Length > 0.5, $"a piece {s.Length} long of {laid.Length}"));
        for (var k = 0; k < laid.Segments.Count; k++)
        {
            var (a, b) = (laid.Segments[k].TangentAt(1), laid.Segments[(k + 1) % laid.Segments.Count].TangentAt(0));
            Assert.True(a.Cross(b).Magnitude < 1e-7 && a.Dot(b) > 0, $"turns {a.Cross(b).Magnitude} at {k}");
        }

        var figure = laid.Figures.First(f => f.Name.StartsWith("Off the", StringComparison.Ordinal));
        var most = figure.Numbers is [var given] ? given.Number : 1e-6;
        Assert.All(Places(laid, 400), p => Assert.True(off(p) <= most + 1e-6, $"{off(p)} off at {p}, said to be {most}"));
        var thin = Sketch("circle c (0, 0) 1\nfix c").Named("thin");
        made[^1] = made[^1].Named("laid");
        var bead = await Last([.. made, thin, Node("op.sweep", ("path", Ref(made[^1])), ("sketch", Ref(thin)), ("result", Choice("new")))]);
        var solid = bead as PartValue ?? throw new Xunit.Sdk.XunitException(Words(bead));
        Assert.True(solid.Part.IsValid);
        Assert.Equal(Math.PI * laid.Length, solid.Part.Volume, 0.002);
    }

    // Kerf's fault that FaceCurves.Smooth covers for (C37), in Kerf alone: this fails once Kerf closes a smooth curve smoothly, and Smooth's own
    // mending of turns can go then. (Issue to be filed: "ProjectedCurve leaves a kink where a smooth closed curve closes".)
    [Fact]
    public void Kerf_still_leaves_a_turn_where_a_smooth_closed_curve_closes()
    {
        var top = new Box(80, 60, 5).Faces().OrderByDescending(f => f.PositionAt(0.5, 0.5).Z).First();
        var laid = ProjectedCurve.Make(new CenterArc(new Point3D(0, 0, 20), 10, Angle.FromDegrees(0), Angle.FromDegrees(360)), [top], new ProjectionOptions { Direction = new Vector3D(0, 0, -1) }).Value;
        var turn = Math.Asin(laid.TangentAt(1).Cross(laid.TangentAt(0)).Magnitude) * 180 / Math.PI;
        Assert.True(turn > 0.001, $"Kerf's projected circle now closes to within {turn} degrees: take the mending of turns out of FaceCurves.Smooth.");
    }

    private static Node Meet(Argument first, Argument second, params (string, Argument)[] given) => Node("curve.where-faces-meet", [("first", first), ("second", second), .. given]);

    [Fact]
    public async Task Where_two_faces_meet_lies_on_both()
    {
        var can = Can();
        var ball = Node("part.sphere", ("diameter", Mm(40)), ("align", Choice("centre"))).Named("ball");
        var aside = Node("op.move", ("shape", Ref(can)), ("by", Vector(10, 0, 0))).Named("aside");
        const string skin = ".Where(GeomType.Sphere)";
        ErrorOf(await Last(can, ball, aside, Meet(Faces(aside, Round), Faces(ball, skin))), "swarf.several-curves");
        var made = CurveOf(await Last(can, ball, aside, Meet(Faces(aside, Round), Faces(ball, skin), ("which", Choice("near")), ("near", Vector(0, 0, 20)))));
        Assert.All(Places(made, 20), p =>
        {
            Assert.Equal(20, (p - new Point3D(0, 0, 0)).Magnitude, 5);
            Assert.Equal(10, Math.Sqrt(((p.X - 10) * (p.X - 10)) + (p.Y * p.Y)), 5);
            Assert.True(p.Z > -1e-4);
        });
        var plate = Node("part.box", ("length", Mm(60)), ("width", Mm(60)), ("height", Mm(5))).Named("plate");
        var round = CurveOf(await Last(can, plate, Meet(Faces(can, Round), Faces(plate, Bottom))));
        Assert.True(round.Closed);
        Assert.Equal(20 * Math.PI, round.Length, 6);
        Assert.True(round.Start.DistanceTo(new Point3D(10, 0, 0)) < 1e-6);
        Assert.Equal("nothing: it lies on them", Figure(round, "Off both faces"));
        ErrorOf(await Last(can, plate, Meet(Faces(can, Round), Faces(can, Round))), "modeling.intersection-tangent");
        ErrorOf(await Last(can, plate, Meet(Faces(can, Top), Faces(plate, Top))), "modeling.intersection-count");
        ErrorOf(await Last(can, plate, Meet(Faces(can, Round), Faces(plate, ""))), "swarf.one-face");
        // Two apart, and a point as near one as the other, and nearly so: neither is taken.
        var within = Node("op.move", ("shape", Ref(can)), ("by", Vector(5, 0, 0))).Named("within");
        foreach (var z in new[] { 0, 0.5 })
        {
            Assert.Equal("near", ErrorOf(await Last(can, ball, within, Meet(Faces(within, Round), Faces(ball, skin), ("which", Choice("near")), ("near", Vector(0, 0, z)))), "swarf.curve-either").Input);
        }

        Assert.Equal(["swarf.nearest-is-far"], Said(await Last(can, ball, within, Meet(Faces(within, Round), Faces(ball, skin), ("which", Choice("near")), ("near", Vector(0, 0, 200))))));
    }

    private static Node Views(Node first, Node second, params (string, Argument)[] given) => Node("curve.from-views", [("first", Ref(first)), ("second", Ref(second)), .. given]);

    [Fact]
    public async Task A_curve_from_a_plan_and_an_elevation_looks_like_each()
    {
        // A plan that is part of a circle of radius 25 about (20, -15), and an elevation that rises evenly.
        var plan = Sketch("arc a (20, -15) (40, 0) (0, 0)\nfix a").Named("plan");
        var side = Line("side", 0, 0, 0, 40, 0, 10);
        var made = CurveOf(await Last(plan, side, Views(plan, side)));
        Assert.All(Places(made), p =>
        {
            Assert.Equal(25, Math.Sqrt(((p.X - 20) * (p.X - 20)) + ((p.Y + 15) * (p.Y + 15))), 0.001);
            Assert.Equal(p.X / 4, p.Z, 0.001);
        });
        Assert.Empty(Said(made));
        var shorter = Line("shorter", 10, 0, 0, 60, 0, 10);
        Assert.Equal(["swarf.curve-part-missed"], Said(await Last(plan, shorter, Views(plan, shorter))));
        var apart = Line("apart", 50, 0, 0, 60, 0, 10);
        ErrorOf(await Last(plan, apart, Views(plan, apart)), "modeling.projection-misses");
        ErrorOf(await Last(plan, side, Views(plan, side, ("second-along", Vector(0, 0, 2)))), "swarf.views-one-way");
        // A second view that turns back is several curves, or a part of one, until the two are swapped, as both say.
        var level = Line("level", 0, 0, 0, 30, 0, 0);
        var hook = Node("curve.polyline", ("points", new ArgumentList([Vector(0, 0, 0), Vector(20, 0, 3), Vector(12, 0, 8), Vector(30, 0, 12)]))).Named("hook");
        Assert.Contains("swap them", ErrorOf(await Last(level, hook, Views(level, hook)), "swarf.several-curves").Try, StringComparison.Ordinal);
        var piece = CurveOf(await Last(level, hook, Views(level, hook, ("which", Choice("near")), ("near", Vector(0, 0, 0)))));
        Assert.Contains("swap them", piece.Warnings.Single(w => w.Code == "swarf.curve-part-missed").Try, StringComparison.Ordinal);
        var whole = CurveOf(await Last(level, hook, Views(hook, level, ("first-along", Vector(0, 1, 0)), ("second-along", Vector(0, 0, 1)))));
        Assert.Equal(Math.Sqrt(409) + Math.Sqrt(89) + Math.Sqrt(340), whole.Length, 5);
        Assert.Equal(3, whole.Segments.Count);
        ErrorOf(await Last(plan, side, Views(plan, side, ("first-along", Vector(1, 0, 0)))), "swarf.view-end-on");
    }

    [Fact]
    public void A_curve_that_runs_out_of_time_is_refused_as_that()
    {
        var wall = new Cylinder(10, 40).Faces().OrderByDescending(f => f.Area).Take(1).ToList();
        System.Collections.Immutable.ImmutableList<Curve> line = [new Line(new Point3D(-8, -20, -5), new Point3D(8, -20, 5))];
        var refused = Assert.Throws<Refused>(() => FaceCurves.OnFaces(line, wall, new Vector3D(0, 1, 0), null, 0));
        Assert.Equal(FaceCurves.OutOfTime, refused.Code);
        Assert.True(refused.RanOutOfTime);
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        using (Kerf.Cancellation.Use(stop.Token))
        {
            // Stopped from outside, it is stopped, and never said to be out of time.
            Assert.ThrowsAny<OperationCanceledException>(() => FaceCurves.OnFaces(line, wall, new Vector3D(0, 1, 0), null, 60));
        }
    }

    // What the curves are for: a pipe along a bridge, and a patch with bridges for its free edges.
    [Fact]
    public async Task A_pipe_runs_along_a_bridge()
    {
        var (a, b) = (Line("a", 0, 0, 0, 0, 0, 10), Line("b", 20, 0, 40, 20, 0, 50));
        var ring = Sketch("circle c (0, 0) 2\nfix c").Named("ring");
        var bridge = Bridge(a, b);
        var pipe = await Last(a, b, bridge, ring, Node("op.sweep", ("path", Ref(bridge)), ("sketch", Ref(ring)), ("result", Choice("new"))));
        var solid = pipe as PartValue ?? throw new Xunit.Sdk.XunitException(Words(pipe));
        Assert.Equal(CurveOf(await Last(a, b, Bridge(a, b))).Length * 4 * Math.PI, solid.Part.Volume, 0.05);
    }
}
