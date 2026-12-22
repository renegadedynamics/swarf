using System.Globalization;
using Kerf.Geometry;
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
/// Surfaces (step 13 of docs/kerf-features.md): what a Surface loft makes of curves, points and picked edges, by areas and
/// open edges worked out by hand; what Thicken and Split make of one, by volumes; what is refused, and how it is said; and all
/// of it the same in the graph, in the graph written and read again, and in the C# it exports.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(15, "Many cases, each built in the graph, from its file and in compiled C#: 1 min in all (22 December 2026).")]
public sealed class SurfaceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The last node's value, the same from its file read back, and the same from its exported code.
    private static async Task<Value> Last(params Node[] nodes)
    {
        var graph = Linked(nodes);
        var results = await new Evaluator().Evaluate(graph, Token);
        var value = results[graph.Nodes[^1].Id];
        var said = new List<IReadOnlyList<string>>();
        var built = ExportSweep.Build([CSharpExport.Export(graph)], said)[0];
        Assert.False(built is InvalidProgramException, $"The code doesn't compile: {built}");
        if (value is ErrorValue error)
        {
            Assert.True(built is Exception, $"The graph refuses, and the code makes something: {error.Code}: {error.Message}");
            Assert.False(string.IsNullOrEmpty(error.Try), $"{error.Code}: {error.Message} says nothing to try");
            return error;
        }

        Assert.True(ExportSweep.Same(value, built, out var why, ExportSweep.Warned(results)), why);
        // Kerf's own word that a solid was left whole is on the part, beside Swarf's of the same; the code says Swarf's.
        Assert.All(value.Warnings.Where(w => w.Code != "modeling.not-split" && !w.Code.StartsWith("swarf.select", StringComparison.Ordinal)), w => Assert.Contains(w.Code, said[0]));
        var again = GraphFile.Read(GraphFile.Write(graph));
        Assert.True(ExportSweep.Same((await new Evaluator().Evaluate(again, Token))[again.Nodes[^1].Id], built, out why), $"Read again: {why}");
        return value;
    }

    private static SurfaceValue SurfaceOf(Value v) => v as SurfaceValue ?? throw new Xunit.Sdk.XunitException(v is ErrorValue e ? $"{e.Code}: {e.Message} / {e.Try} / {e.Detail}" : $"Not a surface: {v}");

    private static Part PartOf(Value v) => v is PartValue { Part: { IsValid: true } part } ? part : throw new Xunit.Sdk.XunitException(v is ErrorValue e ? $"{e.Code}: {e.Message} / {e.Try} / {e.Detail}" : $"Not a solid: {v}");

    private static ErrorValue ErrorOf(Value v) => v as ErrorValue ?? throw new Xunit.Sdk.XunitException($"Not an error: {v}");

    private static double Open(SurfaceValue s) => s.Boundary.Sum(e => e.Length);

    private static Node At(Node sketch, double height, string plane = "XY") => Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneOf(plane, height)));

    private static Node Sections(params Node[] items) => Node("value.list").WithBlocks(Block.Of("items", items));

    private static Node Point(double x, double y, double z) => Node("value.vector", ("x", Mm(x)), ("y", Mm(y)), ("z", Mm(z)));

    private static Node Line(double x1, double y1, double z1, double x2, double y2, double z2) => Node("curve.line", ("start", Vector(x1, y1, z1)), ("end", Vector(x2, y2, z2)));

    private static Node Bent(double z, params (double X, double Y)[] at) =>
        Node("curve.polyline", ("points", new ArgumentList([.. at.Select(p => (Argument)Vector(p.X, p.Y, z))])), ("ends", Choice("open")));

    private static Node Lofted(params (string, Argument)[] given) => Node("op.surface-loft", [("sections", Up), .. given]);

    // A half circle of this radius over the X axis, drawn from +X round to -X.
    private static Node Arc(double radius) => Sketch(string.Create(CultureInfo.InvariantCulture, $"arc a (0, 0) ({radius}, 0) (-{radius}, 0)\nfix a"));

    // Half a tube of radius 10 and height 20.
    private static Node[] Half(params (string, Argument)[] given)
    {
        var arc = Arc(10);
        return [arc, Sections(At(arc, 0), At(arc, 20)), Lofted(given).Named("skin")];
    }

    // Two walls 10 wide and 20 tall, square to each other.
    private static Node[] Corner() => [Sections(Bent(0, (0, 0), (10, 0), (10, 10)), Bent(20, (0, 0), (10, 0), (10, 10))), Lofted(("between", Choice("straight"))).Named("skin")];

    private static Node Thicken(Node of, double thickness, string direction, params (string, Argument)[] given) =>
        Node("op.thicken", [("faces", Ref(of)), ("thickness", Mm(thickness)), ("direction", Choice(direction)), .. given]);

    // ----- What a Surface loft makes

    // What it was given and made without is said, in the graph and by its code, as a Loft says it.
    [Fact]
    public async Task A_section_that_is_off_and_a_name_lost_on_the_way_are_said()
    {
        async Task Says(string code, string words, params Node[] nodes)
        {
            var graph = Linked(nodes);
            var value = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
            SurfaceOf(value);
            Assert.Equal(words, Assert.Single(value.Warnings, w => w.Code == code).Message);
            var kept = new List<IReadOnlyList<string>>();
            ExportSweep.Build([CSharpExport.Export(graph)], null, words: kept);
            Assert.Contains(kept.Single(), w => w.Contains(words, StringComparison.Ordinal));
        }

        await Says(Lofts.ItemOff, "Item 2 of the list of sections is off, so the loft was made without it.",
            Sections(Line(0, 0, 0, 10, 0, 0), Line(0, 9, 10, 10, 9, 10) with { Suppressed = true }, Line(0, 0, 20, 10, 0, 20)), Lofted());

        const string bent = "line a (0, 0) (10, 0)\nline b (10, 0) (10, 10)\ncoincident a.end b.start\nfix a\nfix b\n";
        var one = Sketch(bent + "front: name a.end");
        var both = Sketch(bent + "front: name a.end\nback: name b.end");
        var wider = Node("op.scale", ("shape", Ref(both)), ("factor", Plain(1.5))).Named("Wider");
        var front = Node("sketch.name-point", ("sketch", Ref(wider)), ("corner", Select("select.edges", Ref(wider), ".Numbered(0, 1)")), ("name", new Literal(new TextValue("front"))));
        await Says(Lofts.NamesDropped, "Wider dropped the name back from the points of this loft's sections, so it joins them without it.",
            one, both, wider, front, Sections(At(one, 0), At(front, 20)), Lofted(("joins", Choice("named"))));
    }

    [Fact]
    public async Task Straight_lines_make_a_flat_sheet_measured_by_one_side_and_its_open_edges()
    {
        var sheet = SurfaceOf(await Last(Sections(Line(0, 0, 0, 10, 0, 0), Line(0, 0, 20, 10, 0, 20)), Lofted()));
        Assert.Equal(200, sheet.Area, 9);
        Assert.Equal(60, Open(sheet), 9);
        Assert.Equal(4, sheet.Boundary.Count);
        Assert.Equal("surface, 1 face, 200 mm²", sheet.Summary);
    }

    [Fact]
    public async Task Sketches_of_open_curves_and_of_closed_shapes_make_half_a_tube_and_a_tube()
    {
        var half = SurfaceOf(await Last(Half()));
        Assert.Equal(Math.PI * 10 * 20, half.Area, 6);
        Assert.Equal(40 + 2 * Math.PI * 10, Open(half), 6);

        var disc = Disc(10);
        var tube = SurfaceOf(await Last(disc, Sections(At(disc, 0), At(disc, 20)), Lofted()));
        Assert.Equal(2 * Math.PI * 10 * 20, tube.Area, 6);
        // Its seam is no opening: only the two rims are.
        Assert.Equal(2 * 2 * Math.PI * 10, Open(tube), 6);
    }

    [Theory]
    [InlineData("smooth")]
    [InlineData("no-bulge")]
    [InlineData("straight")]
    public async Task It_may_begin_or_end_at_a_point(string between)
    {
        var sail = SurfaceOf(await Last(Sections(Line(0, 0, 0, 10, 0, 0), Point(0, 0, 20)), Lofted(("between", Choice(between)))));
        Assert.Equal(100, sail.Area, 6);
        Assert.Equal(10 + 20 + Math.Sqrt(500), Open(sail), 6);
        Assert.Equal(100, SurfaceOf(await Last(Sections(Point(0, 0, 20), Line(0, 0, 0, 10, 0, 0)), Lofted(("between", Choice(between))))).Area, 6);
    }

    [Fact]
    public async Task Edges_picked_on_a_solid_are_sections_and_faces_beside_them_are_carried_on()
    {
        // From the top front edge of a box up to a line above it: straight, and then carrying the box's front face on.
        var box = Box(10, 10, 10);
        var picked = Node("select.edges", ("select", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()")));
        var over = Line(-5, 5, 25, 5, 5, 25);
        var bare = SurfaceOf(await Last(box, Sections(picked, over), Lofted()));
        Assert.Equal(10 * Math.Sqrt(100 + 400), bare.Area, 6);

        var front = Select("select.faces", Ref(box), ".GroupBy(Axis.Y).First()");
        var carried = SurfaceOf(await Last(box, Sections(picked, over), Lofted(("start", Choice("tangent")), ("start-faces", front))));
        // It leaves straight up, as the face does.
        var face = carried.Shell.Faces()[0];
        Assert.True(carried.Area > bare.Area + 1);
        var (_, normal) = Lowest(face);
        Assert.Equal(1, Math.Abs(normal.Y), 5);
    }

    private static (Point3D At, Vector3D Normal) Lowest(Kerf.Topology.Face face)
    {
        var at = (from u in new[] { 0.0, 0.5, 1.0 } from v in new[] { 0.0, 0.5, 1.0 } select (u, v)).MinBy(p => face.PositionAt(p.u, p.v).Z + (p.u == 0.5 || p.v == 0.5 ? 0 : 1e-9));
        return (face.PositionAt(at.u, at.v), face.NormalAt(at.u, at.v));
    }

    [Fact]
    public async Task By_shape_either_way_of_drawing_a_curve_makes_the_same_sheet_and_drawing_order_keeps_each_curves_way()
    {
        Node[] Nodes(string joins) => [Sections(Line(0, 0, 0, 10, 0, 0), Line(10, 0, 20, 0, 0, 20)), Lofted(("joins", Choice(joins)))];
        Assert.Equal(200, SurfaceOf(await Last(Nodes("shape"))).Area, 6);
        // Drawn opposite ways and joined as drawn, the sheet would cross itself: refused in a maker's words.
        var error = ErrorOf(await Last(Nodes("drawn")));
        Assert.DoesNotContain("Kerf", error.Message, StringComparison.Ordinal);

        // Turned a quarter: as drawn, whichever way is nearer.
        var turned = SurfaceOf(await Last(Sections(Line(-5, 0, 0, 5, 0, 0), Line(0, -5, 20, 0, 5, 20)), Lofted(("joins", Choice("drawn")))));
        Assert.InRange(turned.Area, 141, 200); // its middle is a line 7.07 mm long, half way round
        // By shape neither end is nearer, so it can't be told, and says so.
        var undecided = ErrorOf(await Last(Sections(Line(-5, 0, 0, 5, 0, 0), Line(0, -5, 20, 0, 5, 20)), Lofted()));
        Assert.Contains("In drawing order", undecided.Try, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task At_named_points_a_corner_is_joined_to_the_corner_of_its_name()
    {
        Node Drawn(double corner) => Sketch(string.Create(CultureInfo.InvariantCulture, $"line a (0, 0) ({corner}, 5)\nline b ({corner}, 5) (20, 0)\ncoincident a.end b.start\nfix a\nfix b\nk: name a.end"));
        var (low, high) = (Drawn(5), Drawn(15));
        var made = await Last(low, high, Sections(At(low, 0), At(high, 20)), Lofted(("joins", Choice("named")), ("between", Choice("straight"))));
        var surface = SurfaceOf(made);
        Assert.Equal(2, surface.Shell.Faces().Count);
        // One edge runs from corner to corner.
        Assert.Contains(surface.Shell.Edges(), e => Math.Abs(e.Length - Math.Sqrt(100 + 400)) < 1e-6);
        Assert.Equal("swarf.loft-no-names", ErrorOf(await Last(Half(("joins", Choice("named"))))).Code);
    }

    // ----- What isn't a surface

    [Fact]
    public async Task Each_way_the_sections_make_no_surface_is_refused_in_a_makers_words()
    {
        async Task Refused(string code, string says, params Node[] nodes)
        {
            var error = ErrorOf(await Last(nodes));
            Assert.Equal(code, error.Code);
            Assert.Contains(says, error.Message, StringComparison.Ordinal);
        }

        var disc = Disc(10);
        // A point, a circle and a point enclose a space: Kerf makes it, and calls it valid.
        await Refused(Surfaces.Closed, "encloses a space", disc, Sections(Point(0, 0, -10), At(disc, 0), Point(0, 0, 10)), Lofted());
        await Refused("swarf.loft", "at least two", Sections(Line(0, 0, 0, 1, 0, 0)), Lofted());
        await Refused("swarf.loft", "Both sections are points", Sections(Point(0, 0, 0), Point(0, 0, 10)), Lofted());
        await Refused("swarf.loft", "Section 2 is a point", Sections(Line(0, 0, 0, 1, 0, 0), Point(0, 0, 5), Line(0, 0, 9, 1, 0, 9)), Lofted());
        await Refused("swarf.wrong-argument", "Sections must all be curves", Sections(Box(1, 1, 1), Line(0, 0, 9, 1, 0, 9)), Lofted());
        var small = Disc(4);
        var holed = Node("op.cut", ("target", Ref(disc)), ("tool", Ref(small)));
        await Refused("swarf.loft", "has a hole in it", disc, small, holed, Sections(At(holed, 0), At(disc, 20)), Lofted());
        var two = Sketch("line a (0, 0) (5, 0)\nline b (10, 0) (15, 0)");
        await Refused("swarf.loft", "2 separate runs", two, Sections(At(two, 0), Line(0, 0, 9, 15, 0, 9)), Lofted());

        // Open to closed: Kerf's own refusal, in Swarf's words.
        var mixed = ErrorOf(await Last(disc, Sections(At(disc, 0), Line(-5, 0, 20, 5, 0, 20)), Lofted()));
        Assert.Contains("open", mixed.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("wire", mixed.Message, StringComparison.OrdinalIgnoreCase);
    }

    // ----- Thicken

    [Theory]
    [InlineData("out", 21)]
    [InlineData("in", 19)]
    [InlineData("each-side", 40)]
    public async Task Half_a_tube_is_thickened_to_either_side_or_both(string direction, double squares)
    {
        var half = Half();
        var made = PartOf(await Last([.. half, Thicken(half[^1], 1, direction)]));
        // The arcs' own way, +X round over +Y, faces the outside of the half or the inside, so the two may be swapped; both can't be.
        var (a, b) = (Math.PI / 2 * squares * 20, Math.PI / 2 * (40 - squares) * 20);
        Assert.True(Math.Abs(made.Volume - a) < 1e-4 || direction != "each-side" && Math.Abs(made.Volume - b) < 1e-4, $"{made.Volume}");
        Assert.Single(made.Solids());
    }

    [Fact]
    public async Task Out_and_in_are_the_two_sides_and_a_direction_picks_one_by_the_way_it_points()
    {
        var half = Half();
        var (outward, inward) = (PartOf(await Last([.. half, Thicken(half[^1], 1, "out")])).Volume, PartOf(await Last([.. half, Thicken(half[^1], 1, "in")])).Volume);
        Assert.Equal(Math.PI / 2 * 40 * 20, outward + inward, 4);

        var flat = new[] { Sections(Line(0, 0, 0, 10, 0, 0), Line(0, 20, 0, 10, 20, 0)), Lofted().Named("sheet") };
        var up = PartOf(await Last([.. flat, Thicken(flat[^1], 3, "one-side", ("towards", AxisOf("Z")))])).Bounds().Value;
        Assert.Equal((0, 3), (Math.Round(up.Minimum.Z, 6), Math.Round(up.Maximum.Z, 6)));
        var down = PartOf(await Last([.. flat, Thicken(flat[^1], 3, "other-side", ("towards", AxisOf("Z")))])).Bounds().Value;
        Assert.Equal((-3, 0), (Math.Round(down.Minimum.Z, 6), Math.Round(down.Maximum.Z, 6)));
    }

    [Fact]
    public async Task A_corner_is_exact_on_its_inside_and_says_the_gap_on_its_outside()
    {
        var corner = Corner();
        var made = new[] { await Last([.. corner, Thicken(corner[^1], 1, "out")]), await Last([.. corner, Thicken(corner[^1], 1, "in")]) };
        var solid = PartOf(Assert.Single(made, v => v.Warnings.Count == 0));
        Assert.Equal(2 * 10 * 20 - 20, solid.Volume, 6);
        Assert.Single(solid.Solids());
        var open = Assert.Single(made, v => v.Warnings.Count > 0);
        Assert.Equal((400.0, 2), (Math.Round(PartOf(open).Volume, 6), PartOf(open).Solids().Count));
        var said = Assert.Single(open.Warnings);
        Assert.Equal(ThickenedFaces.CornerOpen, said.Code);
        Assert.Contains("(10, 0, ", said.Message, StringComparison.Ordinal);
        Assert.Contains("the other way", said.Try, StringComparison.Ordinal);
        Assert.Equal(ThickenedFaces.CornerOpen, Assert.Single((await Last([.. corner, Thicken(corner[^1], 1, "each-side")])).Warnings).Code);
    }

    [Fact]
    public async Task A_thickness_that_folds_back_on_itself_is_refused_and_one_that_joins_two_walls_is_warned_of()
    {
        var half = Half();
        var folded = new[] { await Last([.. half, Thicken(half[^1], 12, "out")]), await Last([.. half, Thicken(half[^1], 12, "in")]) };
        Assert.Single(folded, v => v is PartValue);
        Assert.Single(folded, v => v is ErrorValue);

        // Two walls 3 mm apart, thickened 2 mm towards each other.
        (double, double)[] u = [(0, 10), (0, 0), (3, 0), (3, 10)];
        Node[] narrow = [Sections(Bent(0, u), Bent(20, u)), Lofted(("between", Choice("straight")))];
        var made = new[] { await Last([.. narrow, Thicken(narrow[^1], 2, "out")]), await Last([.. narrow, Thicken(narrow[^1], 2, "in")]) };
        Assert.Single(made, v => v.Warnings.Any(w => w.Code == ThickenedFaces.WallsMeet));
        var fits = new[] { await Last([.. narrow, Thicken(narrow[^1], 1, "out")]), await Last([.. narrow, Thicken(narrow[^1], 1, "in")]) };
        var room = Assert.Single(fits, v => v.Warnings.Count == 0);
        Assert.Equal(ThickenedFaces.CornerOpen, Assert.Single(Assert.Single(fits, v => v.Warnings.Count > 0).Warnings).Code);
        Assert.Equal((10 + 3 + 10 - 2) * 20, PartOf(room).Volume, 6);
    }

    // A wall's end that runs into another wall anywhere along it, by however little: seen by what the two thicknesses have in
    // common, never by asking at places along them. The volume is what the walls would make apart, less what is welded.
    [Theory]
    [InlineData(1, 2720, 2730, new double[] { 0, 0, 50, 0, 50, 30, 20, 30, 20, 0.5 })]
    [InlineData(1, 3100, 3110, new double[] { 0, 0, 60, 0, 60, 30.5, 22, 30.5, 22, 0.5 })]
    [InlineData(1.2, 5126.4, 5150.4, new double[] { 0, 0, 60, 0, 60, 60.2, 22, 60.2, 22, 0.2 })]
    [InlineData(3, 41184, 41352, new double[] { 0, 0, 60, 0, 60, 300.2, 22, 300.2, 22, 0.2 })]
    public async Task A_walls_end_that_runs_into_another_wall_is_warned_of(double thickness, double volume, double apart, double[] at)
    {
        var made = await Walls(thickness, "in", [.. at.Chunk(2).Select(p => (p[0], p[1]))]);
        Assert.Equal(volume, made.Made.Part.Volume, 4);
        Assert.True(volume < apart);
        Assert.Equal(ThickenedFaces.WallsMeet, made.Said);
        // With room for it, nothing is said.
        Assert.Equal("", (await Walls(0.09, "in", [.. at.Chunk(2).Select(p => (p[0], p[1]))])).Said);
    }

    // One curved wall that bends more tightly than its thickness: Kerf calls the solid valid, though its outside runs through
    // itself. With room for it, nothing is said.
    [Theory]
    [InlineData(3, true)]
    [InlineData(2, false)]
    public async Task A_curved_wall_whose_thickness_runs_into_itself_is_warned_of(double thickness, bool said)
    {
        static Node Hook(double z) => Node("curve.spline", ("points", new ArgumentList([Vector(0, 0, z), Vector(30, 0, z), Vector(42, 8, z), Vector(40, 25, z), Vector(25, 28, z), Vector(18, 15, z), Vector(16, 1, z)])));
        Node[] nodes = [Sections(Hook(0), Hook(20)), Lofted()];
        var warnings = (await Last([.. nodes, Thicken(nodes[^1], thickness, "in")])).Warnings;
        Assert.Equal(said ? [ThickenedFaces.WallsMeet] : [], warnings.Select(w => w.Code));
        Assert.All(warnings, w => Assert.Contains("runs into itself", w.Message, StringComparison.Ordinal));
    }

    // Walls that pass near each other at random, and what two of them share in plan worked out by clipping: none missed, none
    // warned of that keep apart.
    [Fact]
    public async Task Walls_that_pass_close_are_warned_of_exactly_where_they_meet()
    {
        var random = new Random(23);
        var (met, kept) = (0, 0);
        for (var k = 0; k < 3000 && met + kept < 80; k++)
        {
            var (at, turned, thickness) = (new List<(double X, double Y)> { (0, 0) }, random.NextDouble() * 6, 1 + random.NextDouble());
            for (var (i, count) = (0, random.Next(3, 6)); i < count; i++)
            {
                turned += i == 0 ? 0 : ((random.NextDouble() * 70) + 50) * Math.PI / 180;
                var length = 8 + (random.NextDouble() * 32);
                at.Add((at[^1].X + (length * Math.Cos(turned)), at[^1].Y + (length * Math.Sin(turned))));
            }

            var walls = at.Zip(at.Skip(1)).ToList();
            bool Crossed(double each) => Enumerable.Range(0, walls.Count).Any(a => Enumerable.Range(a + 2, Math.Max(0, walls.Count - a - 2)).Any(b => Area(Clip(Slab(walls[a], -each, each), Slab(walls[b], -each, each))) > 0));
            if (Crossed(0.05) || !Crossed(thickness))
            {
                continue; // through each other already, or nowhere near
            }

            // The turns are all to the left, so the inside is there.
            double shared = 0;
            for (var a = 0; a < walls.Count; a++)
            {
                for (var b = a + 2; b < walls.Count; b++)
                {
                    var both = Clip(Slab(walls[a], 0, thickness), Slab(walls[b], 0, thickness));
                    shared = Math.Max(shared, Area(both) - (b == a + 2 ? Area(Clip(both, Slab(walls[a + 1], 0, thickness))) : 0));
                }
            }

            if (shared is > 1e-9 and < 1e-3)
            {
                continue; // too near to touching to say
            }

            Node[] nodes = [Sections(Bent(0, [.. at]), Bent(20, [.. at])), Lofted(("between", Choice("straight")))];
            var values = new List<Value>();
            foreach (var direction in new[] { "out", "in" })
            {
                var graph = Linked([.. nodes, Thicken(nodes[^1], thickness, direction)]);
                values.Add((await new Evaluator().Evaluate(graph, Token))[graph.Nodes[^1].Id]);
            }

            if (values.FirstOrDefault(v => !v.Warnings.Any(w => w.Code == ThickenedFaces.CornerOpen)) is not PartValue inside)
            {
                continue;
            }

            Assert.True(shared > 0 == inside.Warnings.Any(w => w.Code == ThickenedFaces.WallsMeet),
                string.Create(CultureInfo.InvariantCulture, $"{shared} mm² shared, {thickness} thick, at {string.Join(" ", at)}: [{string.Join(", ", inside.Warnings.Select(w => w.Code))}]"));
            (met, kept) = shared > 0 ? (met + 1, kept) : (met, kept + 1);
        }

        Assert.True(met >= 15 && kept >= 15, $"{met} met, {kept} kept apart");
    }

    // A wall's thickness in plan, from one distance to its left to another, going round to the left.
    private static List<(double X, double Y)> Slab(((double X, double Y) From, (double X, double Y) To) wall, double low, double high)
    {
        var (dx, dy) = (wall.To.X - wall.From.X, wall.To.Y - wall.From.Y);
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        (double X, double Y) Beside((double X, double Y) p, double by) => (p.X - (dy / length * by), p.Y + (dx / length * by));
        return [Beside(wall.From, low), Beside(wall.To, low), Beside(wall.To, high), Beside(wall.From, high)];
    }

    // What two outlines that bend only outwards have in common.
    private static List<(double X, double Y)> Clip(List<(double X, double Y)> one, List<(double X, double Y)> other)
    {
        for (var i = 0; i < other.Count && one.Count > 0; i++)
        {
            var (a, b) = (other[i], other[(i + 1) % other.Count]);
            double Left((double X, double Y) p) => ((b.X - a.X) * (p.Y - a.Y)) - ((b.Y - a.Y) * (p.X - a.X));
            var cut = new List<(double X, double Y)>();
            for (var j = 0; j < one.Count; j++)
            {
                var (p, q) = (one[j], one[(j + 1) % one.Count]);
                var (from, to) = (Left(p), Left(q));
                if (from >= 0)
                {
                    cut.Add(p);
                }

                if (from >= 0 != to >= 0)
                {
                    cut.Add((p.X + ((q.X - p.X) * from / (from - to)), p.Y + ((q.Y - p.Y) * from / (from - to))));
                }
            }

            one = cut;
        }

        return one;
    }

    private static double Area(List<(double X, double Y)> p) => p.Count < 3 ? 0 : Math.Abs(p.Zip([.. p.Skip(1), p[0]], (a, b) => (a.X * b.Y) - (b.X * a.Y)).Sum()) / 2;

    // Walls joined end to end, 20 high, thickened to the side asked for, and the warnings' codes.
    private static async Task<(PartValue Made, string Said)> Walls(double thickness, string direction, params (double, double)[] at)
    {
        Node[] walls = [Sections(Bent(0, at), Bent(20, at)), Lofted(("between", Choice("straight"))).Named("walls")];
        var made = await Last([.. walls, Thicken(walls[^1], thickness, direction)]);
        PartOf(made);
        return ((PartValue)made, string.Join(" ", made.Warnings.Select(w => w.Code)));
    }

    private static (double, double) Turned(double length, double degrees) => (length * Math.Cos(degrees * Math.PI / 180), length * Math.Sin(degrees * Math.PI / 180));

    // Inside a corner sharper than a right angle each wall's thickness runs on out through the other wall: Kerf calls the solid
    // valid, and it holds more than two walls of that thickness do.
    [Theory]
    [InlineData(80, 379.691, true)]
    [InlineData(60, 376.906, true)]
    [InlineData(30, 360, true)]
    [InlineData(90, 380, false)]
    [InlineData(120, 388.453, false)]
    public async Task Inside_a_sharp_corner_a_wall_that_comes_out_through_the_other_is_warned_of(double angle, double volume, bool warned)
    {
        var made = new[] { await Walls(1, "out", (10, 0), (0, 0), Turned(10, angle)), await Walls(1, "in", (10, 0), (0, 0), Turned(10, angle)) };
        var inside = Assert.Single(made, m => !m.Said.Contains(ThickenedFaces.CornerOpen, StringComparison.Ordinal));
        Assert.Equal(volume, inside.Made.Part.Volume, 2);
        Assert.Equal(warned ? ThickenedFaces.CornerPast : "", inside.Said);
        Assert.Equal(ThickenedFaces.CornerOpen, Assert.Single(made, m => m.Said.Contains(ThickenedFaces.CornerOpen, StringComparison.Ordinal)).Said);
    }

    // Faces a hair off tangent: drawn to three decimals, a line doesn't quite run on into its arc, and Kerf makes two solids.
    [Theory]
    [InlineData(0.0005)]
    [InlineData(0.001)]
    [InlineData(0.002)]
    [InlineData(0)]
    public async Task A_wall_that_nearly_runs_on_into_the_next_is_warned_of_where_it_comes_apart(double off)
    {
        var drawn = Sketch(string.Create(CultureInfo.InvariantCulture, $"line l (-20, {off}) (0, 0)\narc a (0, 10) (0, 0) (10, 10)\nfix l\nfix a"));
        Node[] sheet = [drawn, Sections(At(drawn, 0), At(drawn, 20)), Lofted().Named("sheet")];
        foreach (var direction in new[] { "out", "in" })
        {
            var made = await Last([.. sheet, Thicken(sheet[^1], 2, direction)]);
            Assert.Equal(PartOf(made).Solids().Count > 1, made.Warnings.Any(w => w.Code == ThickenedFaces.CornerOpen));
            Assert.True(off != 0 || PartOf(made).Solids().Count == 1);
        }
    }

    [Theory]
    [InlineData(0.004)]
    [InlineData(0.0055)]
    public async Task So_are_flat_walls_that_turn_by_a_hair(double angle)
    {
        var apart = 0;
        foreach (var direction in new[] { "out", "in" })
        {
            var (made, said) = await Walls(2, direction, (-20, 0), (0, 0), Turned(20, angle));
            apart += made.Part.Solids().Count - 1;
            Assert.Equal(made.Part.Solids().Count > 1 ? ThickenedFaces.CornerOpen : "", said);
        }

        Assert.Equal(1, apart);
    }

    // Walls near each other whose thicknesses don't share a place are never said to: each volume is the walls' own.
    [Theory]
    [InlineData("half octagon", 2, 867.452)]
    [InlineData("spiral", 1, 3740)]
    [InlineData("spiral", 2, 7280)]
    [InlineData("tip", 1, 2710)]
    public async Task Walls_that_only_come_near_each_other_are_not_said_to_meet(string shape, double thickness, double volume)
    {
        (double, double)[] at = shape switch
        {
            "half octagon" => [.. Enumerable.Range(0, 6).Select(n => Turned(5 / (2 * Math.Sin(Math.PI / 8)), 45 * n))],
            "spiral" => [(0, 0), (40, 0), (40, 30), (3, 30), (3, 3), (37, 3), (37, 27)],
            _ => [(0, 0), (50, 0), (50, 30), (20, 30), (20, 1.5)],
        };
        var made = new[] { await Walls(thickness, "out", at), await Walls(thickness, "in", at) };
        var inside = Assert.Single(made, m => m.Said == "");
        Assert.Equal(volume, inside.Made.Part.Volume, 2);
    }

    // ----- Moved, turned and mirrored

    // The side the view shows plain and Thicken's Out goes to, kept through each: thickened and then placed is placed and then
    // thickened, by its volume and its box, on either side.
    [Theory]
    [InlineData("op.move")]
    [InlineData("op.rotate")]
    [InlineData("op.mirror")]
    [InlineData("op.mirror twice")]
    public async Task Placing_a_surface_keeps_which_side_is_out(string how)
    {
        foreach (var direction in new[] { "out", "in" })
        {
            foreach (var skin in new[] { Half(), Corner() })
            {
                Node[] Placed(Node of) => how switch
                {
                    "op.move" => [Node("op.move", ("shape", Ref(of)), ("by", Vector(5, -30, 7)))],
                    "op.rotate" => [Node("op.rotate", ("shape", Ref(of)), ("axis", AxisOf("X")), ("angle", new Literal(new NumberValue(37, Dimension.Angle))))],
                    _ => Mirrors(of, how.EndsWith("twice", StringComparison.Ordinal)),
                };
                static Node[] Mirrors(Node of, bool twice)
                {
                    var once = Node("op.mirror", ("shape", Ref(of)), ("plane", PlaneOf("YZ", 25)), ("result", Choice("new"))).Named("once");
                    return twice ? [once, Node("op.mirror", ("shape", Ref(once)), ("plane", PlaneOf("XZ", -4)), ("result", Choice("new")))] : [once];
                }

                var placed = Placed(skin[^1]);
                var surface = SurfaceOf(await Last([.. skin, .. placed]));
                Assert.Empty(surface.Warnings);
                var after = PartOf(await Last([.. skin, .. placed, Thicken(placed[^1], 1, direction)]));
                var solid = Thicken(skin[^1], 1, direction).Named("solid");
                var before = PartOf(await Last([.. skin, solid, .. Placed(solid)]));
                Assert.Equal(before.Volume, after.Volume, 6);
                Assert.Equal(before.Solids().Count, after.Solids().Count);
                Assert.True((before.Bounds().Value.Minimum - after.Bounds().Value.Minimum).Magnitude < 1e-5, $"{how} {direction}");
                Assert.True((before.Bounds().Value.Maximum - after.Bounds().Value.Maximum).Magnitude < 1e-5, $"{how} {direction}");
            }
        }
    }

    [Theory]
    [InlineData("join")]
    [InlineData("cut")]
    [InlineData("intersect")]
    public async Task A_mirrored_surface_is_joined_to_nothing(string result)
    {
        var box = Node("part.box").Named("box");
        var half = Half();
        var error = ErrorOf(await Last([box, .. half, Node("op.mirror", ("shape", Ref(half[^1])), ("plane", PlaneOf("YZ", 25)), ("result", Choice(result)), ("target", Ref(box)))]));
        Assert.Equal(Parameter.SurfaceNotTaken, error.Code);
        Assert.Contains("New solid", error.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_surface_mirrored_onto_itself_says_so()
    {
        var half = Half();
        Assert.Equal(BuiltIn.MirrorSame, Assert.Single((await Last([.. half, Node("op.mirror", ("shape", Ref(half[^1])), ("plane", PlaneOf("YZ", 0)), ("result", Choice("new")))])).Warnings).Code);
        Assert.Empty((await Last([.. half, Node("op.mirror", ("shape", Ref(half[^1])), ("plane", PlaneOf("XZ", 0)), ("result", Choice("new")))])).Warnings);
    }

    // In its own plane a flat surface stays where it is, but Out is the other side: never said to change nothing.
    [Fact]
    public async Task A_flat_surface_mirrored_in_its_own_plane_says_that_out_is_the_other_side()
    {
        Node[] sheet = [Sections(Line(0, 0, 0, 20, 0, 0), Line(0, 20, 0, 20, 20, 0)), Lofted()];
        Node Mirror(string plane, double at) => Node("op.mirror", ("shape", Ref(sheet[^1])), ("plane", PlaneOf(plane, at)), ("result", Choice("new")));
        var said = Assert.Single((await Last([.. sheet, Mirror("XY", 0)])).Warnings);
        Assert.Equal(BuiltIn.MirrorSame, said.Code);
        Assert.Contains("Out and In change places", said.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("changes nothing", said.Message, StringComparison.Ordinal);
        Assert.Contains("changes nothing", Assert.Single((await Last([.. sheet, Mirror("YZ", 10)])).Warnings).Message, StringComparison.Ordinal);

        var mirrored = Mirror("XY", 0);
        var (before, after) = (PartOf(await Last([.. sheet, Thicken(sheet[^1], 1, "out")])).Center().Z, PartOf(await Last([.. sheet, mirrored, Thicken(mirrored, 1, "out")])).Center().Z);
        Assert.Equal(-before, after, 6);
    }

    [Theory]
    [InlineData("op.move", "shape")]
    [InlineData("op.rotate", "shape")]
    [InlineData("op.mirror", "shape")]
    [InlineData("op.thicken", "faces")]
    public async Task A_list_with_a_surface_in_it_is_refused_where_one_surface_goes_saying_which_it_is(string operation, string input)
    {
        var sections = Sections(Line(0, 0, 0, 20, 0, 0), Line(0, 20, 0, 20, 20, 0));
        var list = Sections(Node("part.box"), Node("op.surface-loft", ("sections", Ref(sections))).Named("skin")).Named("things");
        // A Thicken of a list isn't written as C# (Swarf can't tell whose faces they are), so it is asked of the graph alone.
        Node[] nodes = [sections, list, Node(operation, (input, Ref(list)))];
        var error = ErrorOf(operation == "op.thicken" ? (await new Evaluator().Evaluate(Linked(nodes), Token))[nodes[^1].Id] : await Last(nodes));
        Assert.Equal(Parameter.SurfaceNotTaken, error.Code);
        Assert.Contains("item 2 of", error.Message, StringComparison.Ordinal);
        Assert.Contains("things", error.Message, StringComparison.Ordinal);
        Assert.Contains("the surface itself", error.Try, StringComparison.Ordinal);
    }

    // ----- Split

    [Theory]
    [InlineData("top")]
    [InlineData("bottom")]
    [InlineData("both")]
    public async Task A_solid_is_split_along_a_surface_that_reaches_through_it(string keep)
    {
        // A ridge over a 40 mm block, from z = 0 at x = -30 up to 6 at the middle and down again.
        var block = Box(40, 40, 20);
        Node Ridge(double y) => Node("curve.polyline", ("points", new ArgumentList([Vector(-30, y, 0), Vector(0, y, 6), Vector(30, y, 0)])), ("ends", Choice("open")));
        var sheet = Lofted(("between", Choice("straight"))).Named("ridge");
        var value = await Last(block, Sections(Ridge(-30), Ridge(30)), sheet, Node("op.split", ("shape", Ref(block)), ("plane", Ref(sheet)), ("keep", Choice(keep))));
        // Under it: 40 deep, and across from 2 at each side to 6 at the middle, on the 10 below z = 0.
        var under = 40 * (40 * 10 + 40 * (2 + 6) / 2.0);
        var made = PartOf(value);
        Assert.Equal(keep == "both" ? 2 : 1, made.Solids().Count);
        if (keep == "both")
        {
            Assert.Equal(32000, made.Volume, 6);
        }
        else
        {
            // Its top is the side it faces, which its first face says.
            var up = SurfaceOf((await new Evaluator().Evaluate(Linked(Sections(Ridge(-30), Ridge(30)), sheet), Token)).Values.Single(v => v is SurfaceValue)).Shell.Faces()[0].NormalAt(0.5, 0.5).Z > 0;
            Assert.Equal((keep == "top") == up ? 32000 - under : under, made.Volume, 6);
        }
    }

    [Fact]
    public async Task A_surface_that_stops_short_or_misses_is_never_taken_for_a_split()
    {
        var block = Box(40, 40, 20);
        async Task<Value> Split(double half, double z, string keep)
        {
            var sheet = Lofted();
            return await Last(block, Sections(Line(-half, -half, z, half, -half, z), Line(-half, half, z, half, half, z)), sheet, Node("op.split", ("shape", Ref(block)), ("plane", Ref(sheet)), ("keep", Choice(keep))));
        }

        foreach (var keep in new[] { "top", "bottom", "both" })
        {
            var small = ErrorOf(await Split(10, 0, keep));
            Assert.Contains("surface", small.Message, StringComparison.Ordinal);
            // Clear of it: nothing on the side kept is refused, and the whole of it is warned of.
            var clear = await Split(30, 15, keep);
            Assert.True(clear is ErrorValue { Code: "swarf.split-empty" } || clear is PartValue && clear.Warnings.Any(w => w.Code == BuiltIn.SplitNothing), $"{keep}: {clear}");
        }
    }

    // ----- Values that only the run can tell

    [Fact]
    public async Task A_surface_passed_on_by_an_if_or_a_group_is_thickened_and_split_with_the_same()
    {
        var half = Half();
        var plain = PartOf(await Last([.. half, Thicken(half[^1], 1, "out")])).Volume;
        Node If(Node from, params Node[] then) => Node("flow.if", ("condition", new Literal(new BooleanValue(true))), ("from", Ref(from))).WithBlocks(Block.Of("then", then), Block.Of("else"));
        var chosen = If(half[^1]);
        Assert.Equal(plain, PartOf(await Last([.. half, chosen, Thicken(chosen, 1, "out")])).Volume, 6);
        // Made inside the branch, where From is a solid.
        var other = Box(1, 1, 1);
        var made = Node("flow.if", ("condition", new Literal(new BooleanValue(true))), ("from", Ref(other))).WithBlocks(Block.Of("then", half), Block.Of("else", Half()));
        Assert.Equal(plain, PartOf(await Last(other, made, Thicken(made, 1, "out"))).Volume, 6);
        // And a group whose shape is a surface.
        var group = Node("value.group").WithBlocks(Block.Of("nodes", Half()));
        Assert.Equal(plain, PartOf(await Last(group, Thicken(group, 1, "out"))).Volume, 6);
        var block = Box(60, 60, 10);
        var disc = Disc(10);
        var tube = Lofted();
        var passed = If(tube);
        var split = PartOf(await Last(disc, Sections(At(disc, -20), At(disc, 20)), tube, passed, block, Node("op.split", ("shape", Ref(block)), ("plane", Ref(passed)), ("keep", Choice("both")))));
        Assert.Equal(36000, split.Volume, 4);
        Assert.Equal(2, split.Solids().Count);
    }

    // ----- Files

    [Fact]
    public async Task STEP_and_BREP_hold_a_surface_and_the_mesh_formats_refuse_it_by_name()
    {
        var graph = Linked(Half());
        var results = await new Evaluator().Evaluate(graph, Token);
        var step = Importers.ImportStep(new MemoryStream(ShapeExport.Write(graph, results, ShapeFormat.Step, Token).Data), cancellationToken: Token);
        Assert.True(step.IsSuccess, step.Error?.Message);
        Assert.Equal(Math.PI * 10 * 20, step.Value.Faces().Sum(f => f.Area), 6);
        Assert.Empty(step.Value.Solids());
        Assert.NotEmpty(ShapeExport.Write(graph, results, ShapeFormat.Brep, Token).Data);
        foreach (var format in new[] { ShapeFormat.Stl, ShapeFormat.ThreeMf, ShapeFormat.Gltf })
        {
            var refused = Assert.Throws<ShapeExportException>(() => ShapeExport.Write(graph, results, format, Token));
            Assert.Contains("surface", refused.Message, StringComparison.Ordinal);
            Assert.Contains("Thicken", refused.Try, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Read_as_a_selections_shape_it_is_refused_by_name()
    {
        var half = Half();
        var error = ErrorOf(await Last([.. half, Node("select.edges", ("select", Select("select.edges", Ref(half[^1]))))]));
        Assert.Equal(Parameter.SurfaceNotTaken, error.Code);
        Assert.Contains("not a surface", error.Message, StringComparison.Ordinal);
    }
}
