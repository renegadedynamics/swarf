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
    public async Task A_corner_is_thickened_to_its_inside_and_refused_to_its_outside_where_it_would_leave_a_gap()
    {
        var corner = Corner();
        var made = new[] { await Last([.. corner, Thicken(corner[^1], 1, "out")]), await Last([.. corner, Thicken(corner[^1], 1, "in")]) };
        var solid = PartOf(Assert.Single(made, v => v is PartValue));
        Assert.Equal(2 * 10 * 20 - 20, solid.Volume, 6);
        Assert.Single(solid.Solids());
        var error = ErrorOf(Assert.Single(made, v => v is ErrorValue));
        Assert.Equal(Surfaces.CornerOpen, error.Code);
        Assert.Contains("(10, 0, ", error.Message, StringComparison.Ordinal);
        Assert.Equal(Surfaces.CornerOpen, ErrorOf(await Last([.. corner, Thicken(corner[^1], 1, "each-side")])).Code);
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
        var met = Assert.Single(made, v => v is PartValue);
        Assert.Contains(met.Warnings, w => w.Code == Surfaces.WallsMeet);
        var fits = new[] { await Last([.. narrow, Thicken(narrow[^1], 1, "out")]), await Last([.. narrow, Thicken(narrow[^1], 1, "in")]) };
        var room = Assert.Single(fits, v => v is PartValue);
        Assert.DoesNotContain(room.Warnings, w => w.Code == Surfaces.WallsMeet);
        Assert.Equal((10 + 3 + 10 - 2) * 20, PartOf(room).Volume, 6);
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
