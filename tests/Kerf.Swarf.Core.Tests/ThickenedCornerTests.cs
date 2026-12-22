using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Thicken of faces that meet at a corner: Kerf thickens each square to itself, which leaves a gap on the outside and runs
/// through the other face on the inside of a sharp one, and calls it valid. The solid is what it always was, its volume worked
/// by hand here; what is new is that the node says so, the exported code with it, and that an exact one stays silent.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(10, "Many cases, each built in the graph and in compiled C#: over 1 min in all (22 December 2026).")]
public sealed class ThickenedCornerTests(ITestOutputHelper output)
{
    private const string Open = ThickenedFaces.CornerOpen, Past = ThickenedFaces.CornerPast;

    private static Node Prism(double height, params (double X, double Y)[] p)
    {
        var s = new System.Text.StringBuilder();
        for (var i = 0; i < p.Length; i++)
        {
            var q = p[(i + 1) % p.Length];
            s.Append(CultureInfo.InvariantCulture, $"line l{i} ({p[i].X}, {p[i].Y}) ({q.X}, {q.Y})\n");
        }

        for (var i = 0; i < p.Length; i++)
        {
            s.Append(CultureInfo.InvariantCulture, $"fix l{i}\n");
        }

        return Sketch(s.ToString());
    }

    private static Node[] Extruded(double height, params (double X, double Y)[] p) =>
        Prism(height, p) is var sketch ? [sketch, Node("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(height)))] : [];

    // The faces picked, thickened: the volume, the solids and what is warned of (the warning of picking by number aside), the
    // exported code giving the same solid and warnings.
    private async Task<(Part Part, IReadOnlyList<Notice> Said)> Thicken(Node[] solid, Func<Face, bool> pick, double thickness, string direction, string result)
    {
        var token = TestContext.Current.CancellationToken;
        var first = Linked(solid);
        var part = Assert.IsType<PartValue>((await new Evaluator().Evaluate(first, token))[solid[^1].Id]).Part;
        var numbers = part.Faces().Select((f, i) => (f, i)).Where(x => pick(x.f)).Select(x => x.i);
        var faces = Select("select.faces", Ref(solid[^1]), $".Numbered({string.Join(", ", numbers)})");
        var arguments = new List<(string, Argument)> { ("faces", faces), ("thickness", Mm(thickness)), ("direction", Choice(direction)), ("result", Choice(result)) };
        if (result != "new")
        {
            arguments.Add(("target", Ref(solid[^1])));
        }

        var graph = await Filled(Linked([.. solid, Node("op.thicken", [.. arguments])]));
        var results = await new Evaluator().Evaluate(graph, token);
        var value = results[graph.Nodes[^1].Id];
        var made = Assert.IsType<PartValue>(value);
        var built = ExportSweep.Build([CSharpExport.Export(graph)])[0];
        Assert.True(ExportSweep.Same(value, built, out var why, ExportSweep.Warned(results)), why);
        var said = made.Warnings.Where(w => w.Code is Open or Past).ToList();
        output.WriteLine($"{direction} {result}: {made.Part.Volume:0.######} in {made.Part.Solids().Count} [{string.Join(" | ", made.Warnings.Select(w => $"{w.Code}: {w.Message} -> {w.Try}"))}]");
        return (made.Part, said);
    }

    private static bool Top(Face f) => Math.Abs(f.Center().Z - 10) < 1e-6;
    private static bool Side(Face f) => Math.Abs(f.Center().X - 10) < 1e-6;
    private static bool Front(Face f) => Math.Abs(f.Center().Y + 10) < 1e-6;
    private static bool Round(Face f) => !f.TryGetPlane(out _);

    // A 20 mm box: 400 mm² a face, 2 mm thick.
    [Theory]
    [InlineData(2, "out", "new", 1600, 2, Open)]
    [InlineData(2, "out", "join", 9600, 1, Open)]
    [InlineData(3, "out", "new", 2400, 3, Open)]
    [InlineData(6, "out", "new", 4800, 6, Open)]
    [InlineData(6, "out", "join", 12800, 1, Open)]
    [InlineData(2, "each-side", "new", 3120, 1, Open)]
    [InlineData(2, "in", "new", 1520, 1, null)]
    [InlineData(2, "in", "cut", 8000 - 1520, 1, null)]
    [InlineData(2, "in", "intersect", 1520, 1, null)]
    [InlineData(6, "in", "new", 8000 - 16 * 16 * 16, 1, null)]
    [InlineData(1, "out", "new", 800, 1, null)]
    [InlineData(1, "each-side", "join", 8800, 1, null)]
    public async Task A_boxs_faces_say_a_gap_on_the_outside_of_a_corner_and_nothing_inside(int faces, string direction, string result, double volume, int solids, string? code)
    {
        var (part, said) = await Thicken([Box(20, 20, 20)], f => faces == 6 || Top(f) || (faces > 1 && Side(f)) || (faces > 2 && Front(f)), 2, direction, result);
        Assert.Equal(volume, part.Volume, 6);
        Assert.Equal(solids, part.Solids().Count);
        Assert.Equal(code is null ? [] : [code], said.Select(w => w.Code));
        if (solids > 1)
        {
            Assert.Contains($"{solids} separate solids", said[0].Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_cylinders_top_and_round_side_say_so_too()
    {
        var (part, said) = await Thicken([Node("part.cylinder", ("diameter", Mm(20)), ("height", Mm(20)))], f => Round(f) || f.Center().Z > 19.9, 2, "out", "new");
        Assert.Equal(Math.PI * (44 * 20 + 200), part.Volume, 5);
        Assert.Equal(Open, Assert.Single(said).Code);
    }

    // An L with a 20 mm notch, whose two walls meet at a concave right angle.
    [Theory]
    [InlineData("in", "new", 1600, Open)]
    [InlineData("in", "cut", 24000 - 1600, Open)]
    [InlineData("in", "intersect", 1600, Open)]
    [InlineData("in", "join", 24000, null)]
    [InlineData("each-side", "new", 3120, Open)]
    [InlineData("out", "new", 1520, null)]
    [InlineData("out", "join", 24000 + 1520, null)]
    public async Task A_notchs_walls_say_the_rib_a_cut_leaves(string direction, string result, double volume, string? code)
    {
        var solid = Extruded(20, (0, 0), (40, 0), (40, 20), (20, 20), (20, 40), (0, 40));
        var (part, said) = await Thicken(solid, f => (Near(f, 30, 20) || Near(f, 20, 30)), 2, direction, result);
        Assert.Equal(volume, part.Volume, 5);
        Assert.Equal(code is null ? [] : [code], said.Select(w => w.Code));
        if (result == "cut")
        {
            Assert.Contains("a rib is left standing", said[0].Message, StringComparison.Ordinal);
        }
    }

    private static bool Near(Face f, double x, double y) => Math.Abs(f.Center().X - x) < 1e-4 && Math.Abs(f.Center().Y - y) < 1e-4;

    // Two sides 20 by 20 that turn by an angle, down to figures a hair off tangent: still two solids.
    [Theory]
    [InlineData(60)]
    [InlineData(5)]
    [InlineData(0.01)]
    [InlineData(0.003)]
    public async Task Sides_that_turn_however_little_say_so_on_the_outside_alone(double degrees)
    {
        var a = degrees * Math.PI / 180;
        var overlap = 4 * Math.Tan(a / 2) * 20;
        foreach (var convex in new[] { true, false })
        {
            var (x, y) = (20 * Math.Cos(a), (convex ? 1 : -1) * 20 * Math.Sin(a));
            var solid = Extruded(20, (-20, 0), (0, 0), (x, y), (x, 60), (-20, 60));
            foreach (var direction in new[] { "out", "in" })
            {
                var outside = convex == (direction == "out");
                var (part, said) = await Thicken(solid, f => Near(f, -10, 0) || Near(f, x / 2, y / 2), 2, direction, "new");
                Assert.Equal(outside ? 1600 : 1600 - overlap, part.Volume, 4);
                Assert.Equal(outside ? 2 : 1, part.Solids().Count);
                // Cos a from an exact right angle at x's end makes the second side's far corner sharp, inside, by the turn.
                Assert.Equal(outside, said.Any(w => w.Code == Open));
            }
        }
    }

    // A box with an edge rounded by 5: exactly tangent, so exact, and the way out the warning offers.
    [Theory]
    [InlineData("out", "new", 1200, 49, 25)]
    [InlineData("in", "new", 1200, 25, 9)]
    [InlineData("each-side", "new", 2400, 49, 9)]
    public async Task Tangent_faces_are_exact_and_silent(string direction, string result, double flat, double outer, double inner)
    {
        var (part, said) = await Thicken(Rounded(5), f => Top(f) || Side(f) || Round(f), 2, direction, result);
        Assert.Equal(flat + Math.PI / 4 * (outer - inner) * 20, part.Volume, 5);
        Assert.Single(part.Solids());
        Assert.Empty(said);
    }

    private static Node[] Rounded(double radius)
    {
        var box = Box(20, 20, 20);
        return [box, Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()")), ("radius", Mm(radius)))];
    }

    // The way out for every edge of a box, and for a cut into a notch.
    [Fact]
    public async Task Rounded_all_over_a_box_grows_with_no_gap()
    {
        var box = Box(20, 20, 20);
        var (part, said) = await Thicken([box, Node("op.fillet", ("edges", Select("select.edges", Ref(box), "")), ("radius", Mm(1)))], _ => true, 2, "out", "join");
        Assert.Empty(said);
        // A box 18 across grown by a ball of 3: 18³ + 6·18²·3 + 3π·3²·18 + 4/3·π·3³.
        Assert.Equal(5832 + 5832 + Math.PI * 486 + Math.PI * 36, part.Volume, 4);
    }

    [Fact]
    public async Task A_rounded_notch_cuts_with_no_rib()
    {
        var solid = Extruded(20, (0, 0), (40, 0), (40, 20), (20, 20), (20, 40), (0, 40));
        var rounded = Node("op.fillet", ("edges", Select("select.edges", Ref(solid[^1]), ".ParallelTo(Axis.Z).Near(20, 20, 10)")), ("radius", Mm(3)));
        var (part, said) = await Thicken([.. solid, rounded], f => Round(f) || (Math.Abs(f.NormalAt().Z) < 0.1 && f.Center().X > 19.9 && f.Center().Y > 19.9 && f.Center().X + f.Center().Y < 61.9), 2, "in", "cut");
        Assert.Empty(said);
        // The fillet adds (1 - π/4)·9 a mm; its rounding cut from 3 to 5 takes π/4·16, and each wall 17 by 2.
        Assert.Equal(20 * (1200 + (1 - Math.PI / 4) * 9 - Math.PI / 4 * 16 - 68), part.Volume, 4);
    }

    // A triangular prism, 20 a side and tall: 60 degree corners. One face alone comes out through its neighbours.
    [Theory]
    [InlineData(2, "in", "new", Past)]
    [InlineData(1, "in", "new", Past)]
    [InlineData(1, "in", "join", Past)]
    [InlineData(2, "in", "join", Past)]
    [InlineData(1, "in", "intersect", null)]
    [InlineData(2, "in", "intersect", null)]
    [InlineData(2, "in", "cut", null)]
    [InlineData(1, "out", "new", null)]
    [InlineData(2, "out", "new", Open)]
    public async Task A_corner_sharper_than_a_right_angle_says_what_comes_through_it(int faces, string direction, string result, string? code)
    {
        var solid = Extruded(20, (0, 0), (20, 0), (10, 10 * Math.Sqrt(3)));
        var (part, said) = await Thicken(solid, f => Near(f, 10, 0) || (faces == 2 && Near(f, 5, 5 * Math.Sqrt(3))), 2, direction, result);
        Assert.Equal(code is null ? [] : [code], said.Select(w => w.Code));
        const double sliver = 20 * 2 / 1.7320508075688772; // one end of one slab, outside: 2 high and 2/√3 out at its top
        var whole = 20 * 100 * Math.Sqrt(3);
        // In the solid, a wall's slab is a trapezium 20 long at the face; two share a rhomb at their corner.
        var one = 20 * (40 - 4 / Math.Sqrt(3));
        var inside = faces == 1 ? one : 2 * one - 20 * 4 / Math.Sin(Math.PI / 3);
        var expected = (direction, result) switch
        {
            ("in", "new") => inside + 2 * faces * sliver,
            ("in", "join") => whole + 2 * faces * sliver,
            ("in", "intersect") => inside,
            ("in", "cut") => whole - inside,
            _ => 800 * faces,
        };
        Assert.Equal(expected, part.Volume, 4);
    }

    // A groove in a block, its walls 60 degrees apart: thickened out into the groove, each wall's end runs into the other.
    [Theory]
    [InlineData("new", Past)]
    [InlineData("join", null)]
    [InlineData("cut", Past)]
    [InlineData("intersect", Past)]
    public async Task A_sharp_grooves_wall_thickened_out_runs_into_the_solid(string result, string? code)
    {
        var solid = Extruded(20, (-30, -10), (30, -10), (30, 10 * Math.Sqrt(3)), (10, 10 * Math.Sqrt(3)), (0, 0), (-10, 10 * Math.Sqrt(3)), (-30, 10 * Math.Sqrt(3)));
        var (_, said) = await Thicken(solid, f => Near(f, 5, 5 * Math.Sqrt(3)), 2, "out", result);
        Assert.Equal(code is null ? [] : [code], said.Select(w => w.Code));
    }

    // The side of a drop drawn as one curve is one face that meets itself at a corner. Kerf fills that corner straight across,
    // so there is no gap to speak of: its length is 73.908094, and it turns 253.74 degrees, the triangle across taking the rest.
    [Fact]
    public async Task One_face_that_meets_itself_at_a_corner_has_no_gap_there()
    {
        var drop = EditableDrawingTests.Import("t.svg", EditableDrawingTests.Svg("<path d=\"M10 10 C 40 50 -20 50 10 10 Z\"/>"));
        var (part, said) = await Thicken([drop, Node("op.extrude", ("profile", Ref(drop)), ("distance", Mm(10)))], Round, 1, "out", "new");
        Assert.Empty(said);
        var corner = Math.PI - 2 * Math.Atan2(3, 4);
        Assert.Equal(10 * (73.908094 + (2 * Math.PI - corner) / 2 + Math.Sin(corner) / 2), part.Volume, 3);
    }

    // A line and an arc drawn a micron off tangent, as figures typed to three places are: one of them open, on the inside of
    // the bulge, and three solids where the maker meant one.
    [Theory]
    [InlineData(10, "in", null)]
    [InlineData(10.001, "in", Open)]
    [InlineData(10.001, "out", null)]
    public async Task A_line_and_an_arc_a_micron_off_tangent_say_so_and_tangent_ones_dont(double centre, string direction, string? code)
    {
        var slot = Sketch(string.Create(CultureInfo.InvariantCulture, $"line a (-10, -5) (10, -5)\narc b ({centre}, 0) (10, -5) (10, 5)\nline c (10, 5) (-10, 5)\nline d (-10, 5) (-10, -5)\nfix a\nfix b\nfix c\nfix d"));
        var (part, said) = await Thicken([slot, Node("op.extrude", ("profile", Ref(slot)), ("distance", Mm(10)))], f => Math.Abs(f.NormalAt().Z) < 0.1 && f.Center().X > -9, 1, direction, "new");
        Assert.Equal(code is null ? [] : [code], said.Select(w => w.Code));
        Assert.Equal(code is null ? 1 : 3, part.Solids().Count);
    }

    // Thickened to each side, a thickness past a sharp corner lies within the other face's own where that is thickened too.
    [Theory]
    [InlineData(1, Past)]
    [InlineData(2, Open)]
    public async Task Each_side_of_a_sharp_corner_says_only_what_is_wrong(int faces, string code)
    {
        var solid = Extruded(20, (0, 0), (40, 0), (20, 20 * Math.Sqrt(3)));
        var (_, said) = await Thicken(solid, f => Near(f, 20, 0) || (faces == 2 && Near(f, 10, 10 * Math.Sqrt(3))) || (faces == 2 && Near(f, 30, 10 * Math.Sqrt(3))), 2, "each-side", "new");
        Assert.Equal([code], said.Select(w => w.Code));
        if (faces == 1)
        {
            Assert.Null(said[0].Try);
        }
    }

    // Faces a branch gives, which the exported code carries with their shape and tells what they are when it runs.
    [Theory]
    [InlineData("new")]
    [InlineData("join")]
    public async Task Faces_a_branch_gives_say_so_in_the_code_too(string result)
    {
        var box = Box(20, 20, 20);
        var branch = Node("flow.if", ("condition", new Literal(new BooleanValue(true)))).WithBlocks(Block.Of("then", Selecting("select.faces", Ref(box))), Block.Of("else", Selecting("select.faces", Ref(box), ".GroupBy(Axis.Z).Last()")));
        var arguments = new List<(string, Argument)> { ("faces", Ref(branch)), ("thickness", Mm(2)), ("result", Choice(result)) };
        if (result == "join")
        {
            arguments.Add(("target", Ref(box)));
        }

        var graph = await Filled(Linked(box, branch, Node("op.thicken", [.. arguments])));
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var value = results[graph.Nodes[^1].Id];
        Assert.Contains(value.Warnings, w => w.Code == Open);
        Assert.True(ExportSweep.Same(value, ExportSweep.Build([CSharpExport.Export(graph)])[0], out var why, ExportSweep.Warned(results)), why);
    }

    // An 8 mm hole through a plate, slanted: how sharp its corner is changes along the edge, and the worst is thickness x sin
    // of the slant, whichever way it leans and wherever the edge starts.
    [Theory]
    [InlineData("X", 10)]
    [InlineData("X", 30)]
    [InlineData("X", 45)]
    [InlineData("Y", 10)]
    [InlineData("Y", 30)]
    [InlineData("Y", 45)]
    public async Task A_slanted_hole_says_the_most_that_comes_through_whichever_way_it_leans(string axis, double slant)
    {
        var box = Box(40, 40, 10);
        var pin = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(60)), ("align", Choice("centre")));
        var tilted = Node("op.rotate", ("shape", Ref(pin)), ("axis", AxisOf(axis)), ("angle", Deg(slant)));
        Node[] plate = [box, pin, tilted, Node("op.cut", ("target", Ref(box)), ("tool", Ref(tilted)))];
        var worst = Math.Sin(slant * Math.PI / 180).ToString("0.####", CultureInfo.InvariantCulture);
        foreach (var pick in new Func<Face, bool>[] { Round, f => Math.Abs(f.Center().Z - 5) < 1e-6 && !Round(f) })
        {
            var (_, said) = await Thicken(plate, pick, 1, "in", "new");
            var past = Assert.Single(said);
            Assert.Equal(Past, past.Code);
            Assert.Contains($"by {worst} mm there", past.Message, StringComparison.Ordinal);
            Assert.Contains("may not work", past.Try, StringComparison.Ordinal);
        }
    }

    // The sharpest corner is the one named, not the first.
    [Fact]
    public async Task The_sharpest_corner_is_the_one_named()
    {
        // Corners of 80, 60 and 40 degrees: the base meets the 80 and the 40, and 2 mm x cos 40 comes through.
        const double degree = Math.PI / 180;
        var side = 20 * Math.Sin(40 * degree) / Math.Sin(60 * degree);
        var (x, y) = (side * Math.Cos(80 * degree), side * Math.Sin(80 * degree));
        foreach (var turned in new[] { false, true })
        {
            var solid = Extruded(20, (0, 0), (20, 0), (turned ? 20 - x : x, y));
            var (_, said) = await Thicken(solid, f => Near(f, 10, 0), 2, "in", "new");
            Assert.Contains($"by {(2 * Math.Cos(40 * degree)).ToString("0.####", CultureInfo.InvariantCulture)} mm there", Assert.Single(said).Message, StringComparison.Ordinal);
            Assert.DoesNotContain("may not work", said[0].Try, StringComparison.Ordinal);
        }
    }

    // The way into a face from its edge is told by which way the face walks it, which is checked here by measuring.
    [Fact]
    public async Task Each_face_walks_its_edges_with_itself_on_the_left()
    {
        var box = Box(40, 40, 10);
        var pin = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(60)), ("align", Choice("centre")));
        var tilted = Node("op.rotate", ("shape", Ref(pin)), ("axis", AxisOf("Y")), ("angle", Deg(30)));
        var plate = Node("op.cut", ("target", Ref(box)), ("tool", Ref(tilted)));
        var rounded = Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(3)));
        var mirrored = Node("op.mirror", ("shape", Ref(plate)), ("plane", PlaneOf("YZ", 30)), ("result", Choice("new")));
        var cone = Node("part.cone", ("diameter", Mm(20)), ("tip", Mm(8)), ("height", Mm(20)));
        var drop = EditableDrawingTests.Import("t.svg", EditableDrawingTests.Svg("<path d=\"M10 10 C 40 50 -20 50 10 10 Z\"/>"));
        var asked = 0;
        foreach (var nodes in new Node[][] { [box, pin, tilted, plate], [box, rounded], [box, pin, tilted, plate, mirrored], [cone], [drop, Node("op.extrude", ("profile", Ref(drop)), ("distance", Mm(10)))] })
        {
            var value = (await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken))[nodes[^1].Id];
            foreach (var face in Assert.IsType<PartValue>(value).Part.Faces())
            {
                foreach (var edge in face.Wires().SelectMany(w => w.Edges()).ToList() is var all ? all.Where(e => all.Count(x => x.IsSame(e)) == 1) : [])
                {
                    foreach (var t in new[] { 0.1, 0.5, 0.9 })
                    {
                        var at = edge.PositionAt(t);
                        var into = face.NormalAt(at).Cross(edge.TangentAt(t)) * 0.01;
                        Assert.True(((Shape)face).DistanceTo(at + into) < ((Shape)face).DistanceTo(at + into * -1), $"{nodes[^1].Operation} at {at}");
                        asked++;
                    }
                }
            }
        }

        Assert.True(asked > 100, $"{asked}");
    }

    // A shape known only when the code runs, which it holds as an object: a function's input of any kind, and an item of a
    // list of a solid and a sketch.
    [Theory]
    [InlineData("new")]
    [InlineData("join")]
    [InlineData("cut")]
    [InlineData("intersect")]
    public async Task Faces_of_a_shape_of_any_kind_are_thickened_in_the_code_too(string result)
    {
        var token = TestContext.Current.CancellationToken;
        var box = Box(20, 20, 20);
        Node Thickened(Argument of) => Node("op.thicken", [("faces", Select("select.faces", of, ".Numbered(1, 5)")), ("thickness", Mm(2)), ("result", Choice(result)), .. result == "new" ? Array.Empty<(string, Argument)>() : [("target", of)]]);
        var skin = new Function("fn.skin", "Skin", SchematiqList.Create(new FunctionInput("shape", ValueKind.Any)), SchematiqList.Create(Thickened(new Input("shape"))));
        var list = Node("value.list").WithBlocks(Block.Of("items", box, Rect(5, 5)));
        foreach (var graph in new[]
        {
            Linked(box, Graphs.Node.Create("fn.skin", 1, ("shape", Ref(box)))) with { Functions = SchematiqList.Create(skin) },
            Linked(list, Thickened(new PathReference(Ref(list), SchematiqList.Create<PathStep>(new IndexStep(0))))),
        })
        {
            var filled = await Filled(graph);
            var results = await new Evaluator().Evaluate(filled, token);
            var value = results[filled.Nodes[^1].Id];
            Assert.True(ExportSweep.Same(value, ExportSweep.Build([CSharpExport.Export(filled)])[0], out var why, ExportSweep.Warned(results)), why);
        }
    }
}
