using System.Reflection;
using Schematiq.Collections;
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
/// A sweep through several sections, and turned to face a rail (step 15 of docs/kerf-features.md): its volumes and places
/// against figures worked out by hand, what can't be made or would be made wrong refused or warned of in a maker's words, and
/// the exported C# compiled and compared.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(120, "Thin-walled sweeps, each made in the graph and in compiled C#, and cut across to be measured: 2 min in all (22 December 2026).")]
public sealed class SweepSectionsTests
{
    private static async Task<(Graph Graph, IReadOnlyDictionary<NodeId, Value> Results)> Run(params Node[] nodes)
    {
        var graph = Linked(nodes);
        return (graph, await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken));
    }

    // The last node's solid, held to a hand-worked volume; and its exported C#'s, with the same warnings.
    private static async Task<PartValue> Made(double volume, params Node[] nodes)
    {
        var (graph, results) = await Run(nodes);
        var value = results[graph.Nodes[^1].Id];
        var part = value as PartValue ?? throw new Xunit.Sdk.XunitException(value is ErrorValue e ? $"{e.Code}: {e.Message} / {e.Try} / {e.Detail}" : $"Not a solid: {value}");
        Assert.True(part.Part.IsValid);
        Assert.Single(part.Part.Solids());
        if (!double.IsNaN(volume))
        {
            Assert.Equal(1, part.Part.Volume / volume, 4);
        }

        var code = ExportTests.Compile(CSharpExport.Export(graph));
        var build = code.GetType("Model")!.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;
        var exported = Assert.IsAssignableFrom<Part>(build.Invoke(null, BindingFlags.OptionalParamBinding, null, [.. build.GetParameters().Select(_ => Type.Missing)], null));
        Assert.Equal(part.Part.Volume, exported.Volume, 9);
        // The sweep's own warnings, word for word.
        var said = code.GetTypes().FirstOrDefault(t => t.Name == "Warned")?.GetProperty("Said")!.GetValue(null) as System.Collections.IEnumerable;
        var words = said?.Cast<object>().Select(w => $"{w.GetType().GetProperty("Code")!.GetValue(w)}: {w.GetType().GetProperty("Said")!.GetValue(w)}") ?? [];
        Assert.Equal(part.Warnings.Where(w => w.Code.StartsWith("swarf.sweep", StringComparison.Ordinal)).Select(w => $"{w.Code}: {w.Message}"), words.Where(w => w.StartsWith("swarf.sweep", StringComparison.Ordinal)));
        return part;
    }

    private static async Task<ErrorValue> Refused(string code, params Node[] nodes)
    {
        var (graph, results) = await Run(nodes);
        var error = Assert.IsType<ErrorValue>(results[graph.Nodes[^1].Id]);
        Assert.Equal(code, error.Code);
        Assert.False(string.IsNullOrEmpty(error.Try), $"{error.Code}: {error.Message} says nothing to try");
        var thrown = Assert.ThrowsAny<Exception>(() => ExportTests.Run(CSharpExport.Export(graph)));
        Assert.Contains(code, thrown.ToString(), StringComparison.Ordinal);
        return error;
    }

    private static Node Straight(double height = 30) => Node("curve.line", ("start", Vector(0, 0, 0)), ("end", Vector(0, 0, height)));

    // A quarter circle of radius 20 on XY: 10π long.
    private static Node Bend() => Sketch("""
        arc round (0, 20) (0, 0) (20, 20)
        fix round.start
        fix round.end
        fix round.center
        """);

    private static Node Listed(params Node[] items) => Node("value.list").WithBlocks(Block.Of("items", items));

    private static Node Holed(Node outside, Node hole) => Node("op.cut", ("target", Ref(outside)), ("tool", Ref(hole)));

    private static Node At(Node sketch, double height, string plane = "XY") => Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneOf(plane, height)));

    private static Node Swept(Node path, Node sketch, params (string, Argument)[] given) =>
        Node("op.sweep", [("path", Ref(path)), ("sketch", Ref(sketch)), .. given]);

    // A solid narrowing evenly round a circle on its path is a cone's volume, whatever way the path bends (Pappus).
    private static double Cone(double length, double from, double to) => Math.PI * length / 3 * (from * from + from * to + to * to);

    [Fact]
    public async Task Two_discs_make_a_cone_along_any_path()
    {
        foreach (var (path, length) in new[]
                 {
                     (Straight(), 30), (Bend(), 10 * Math.PI),
                     (Node("curve.helix", ("pitch", Mm(15)), ("height", Mm(30)), ("diameter", Mm(40))), 2 * Math.Sqrt(1600 * Math.PI * Math.PI + 225)),
                 })
        {
            var (wide, list) = (Disc(5), Listed(Disc(2)));
            var made = await Made(Cone(length, 5, 2), wide, path, list, Swept(path, wide, ("sections", Ref(list))));
            Assert.Empty(made.Warnings);
        }
    }

    private static Node Turned(Node sketch, double degrees) => Node("op.rotate", ("shape", Ref(sketch)), ("axis", AxisOf("Z")), ("angle", new Literal(new NumberValue(degrees, Dimension.Angle))));

    [Theory]
    [InlineData(20, 4, 80, 20, 4, "80°", "78% larger")] // through a square, for a bar of 4 by 20
    [InlineData(20, 4, 80, 30, 6, "80°", "larger")] // and grown on the way
    [InlineData(20, 4, 90, 20, 4, "90°", "80% larger")]
    [InlineData(20, 4, -80, 20, 4, "80°", "78% larger")]
    [InlineData(10, 10, 45, 10, 10, "45°", "15% smaller")] // drawn in, as a straight blend of a turn is
    [InlineData(10, 8, 30, 10, 8, "30°", "7% smaller")]
    [InlineData(20, 4, 20, 20, 4, null, null)] // 3%, within what a sweep may stray unsaid
    [InlineData(10, 10, 90, 10, 10, null, null)] // the same square
    [InlineData(10, 10, 0, 30, 2, null, null)] // another shape, not a turn: larger between, as any blend of the two is
    [InlineData(20, 4, 0, 24, 6, null, null)]
    public async Task A_section_turned_far_in_one_step_says_the_sweep_doesnt_turn_with_it(double w, double h, double turned, double w2, double h2, string? by, string? swells)
    {
        var (one, flat, path) = (Rect(w, h), Rect(w2, h2), Straight(60));
        var two = Turned(flat, turned);
        var end = At(two, 60);
        var (put, left) = (Listed(two), Listed(end));
        foreach (var nodes in new Node[][]
                 {
                     [one, flat, path, put, Swept(path, one, ("sections", Ref(put)))],
                     [one, flat, two, path, left, Swept(path, one, ("sections", Ref(left)), ("profile", Choice("where-it-is")))],
                 })
        {
            var said = (await Made(double.NaN, nodes)).Warnings;
            if (by is null)
            {
                Assert.Empty(said);
                continue;
            }

            var warned = Assert.Single(said);
            Assert.Equal("swarf.sweep-strays", warned.Code);
            Assert.Contains($"Section 2 is turned about {by} from section 1", warned.Message, StringComparison.Ordinal);
            Assert.Contains(swells!, warned.Message, StringComparison.Ordinal);
            Assert.Contains("15°", warned.Try, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Each_step_of_a_twist_is_judged_and_a_twist_in_small_steps_says_nothing()
    {
        var (bar, path) = (Rect(20, 4), Straight(60));
        async Task<IReadOnlyList<string>> Said(params double[] turns)
        {
            var items = turns.Select(t => Turned(bar, t)).ToArray();
            var list = Listed(items);
            return [.. (await Made(double.NaN, bar, path, list, Swept(path, bar, ("sections", Ref(list))))).Warnings.Select(w => w.Message)];
        }

        Assert.Empty(await Said(15, 30, 45, 60, 75));
        Assert.Collection(await Said(80, 160), m => Assert.StartsWith("Section 2 is turned", m, StringComparison.Ordinal), m => Assert.StartsWith("Section 3 is turned", m, StringComparison.Ordinal));
        Assert.StartsWith("Section 3 is turned about 80° from section 2", Assert.Single(await Said(0, 80)), StringComparison.Ordinal);

        // Drawn wide and then tall, it is the same as turned a quarter, and swells through the same square: said, as either may be meant.
        var tall = Listed(Rect(4, 20));
        Assert.StartsWith("Section 2 is turned about 90° from section 1",
            Assert.Single((await Made(double.NaN, bar, path, tall, Swept(path, bar, ("sections", Ref(tall))))).Warnings).Message, StringComparison.Ordinal);

        // A slot through a round bar, turned: the outside is the same all the way, and the hole isn't.
        var (disc, slot) = (Disc(15), Rect(20, 4));
        var holed = Holed(disc, slot);
        var turned = Turned(holed, 80);
        var last = Listed(turned);
        var said = Assert.Single((await Made(double.NaN, disc, slot, holed, path, last, Swept(path, holed, ("sections", Ref(last))))).Warnings);
        Assert.StartsWith("A hole in section 2 is turned about 80°", said.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sections_are_in_the_lists_order_evenly_along_the_path_and_the_last_at_its_end()
    {
        var (first, path, list) = (Disc(5), Straight(), Listed(Disc(4), Disc(3), Disc(2)));
        var made = await Made(Cone(30, 5, 2), first, path, list, Swept(path, first, ("sections", Ref(list))));
        Assert.Equal("4, at 0 mm, 10 mm, 20 mm, 30 mm along the path", made.Figures.Single(f => f.Name == "Sections").Text(Settings.Default));
        var ends = made.Part.Faces().Where(f => f.GeometryKind == GeometryKind.Plane).OrderBy(f => f.Center().Z).ToList();
        Assert.Equal(2, ends.Count);
        Assert.Equal((Math.PI * 25, Math.PI * 4), (ends[0].Area, ends[1].Area), Near);
        Assert.Equal((0, 30), (ends[0].Center().Z, ends[1].Center().Z), Near);
    }

    private static bool Near((double, double) a, (double, double) b) => Math.Abs(a.Item1 - b.Item1) < 1e-6 && Math.Abs(a.Item2 - b.Item2) < 1e-6;

    [Fact]
    public async Task Sections_alike_make_the_same_solid_as_one()
    {
        var (first, path, list) = (Rect(6, 4), Bend(), Listed(Rect(6, 4), Rect(6, 4)));
        var many = await Made(24 * 10 * Math.PI, first, path, list, Swept(path, first, ("sections", Ref(list))));
        var one = await Made(24 * 10 * Math.PI, first, path, Swept(path, first));
        Assert.InRange(one.Part.Bounds().Value.Maximum.DistanceTo(many.Part.Bounds().Value.Maximum), 0, 1e-6);
        Assert.InRange(one.Part.Bounds().Value.Minimum.DistanceTo(many.Part.Bounds().Value.Minimum), 0, 1e-6);
        Assert.Empty(one.Figures); // a sweep of one says what it always has
        Assert.NotEmpty(many.Figures);
    }

    [Fact]
    public async Task Sections_alike_kept_facing_an_axis_make_the_same_solid_as_one()
    {
        // The path's slope changes, so the one profile leans, and the further ones must lean with it.
        var up = ("up", (Argument)new Literal(AxisValue.Named("Z")!));
        var path = Node("curve.spline", ("points", new ArgumentList([Vector(0, 0, 0), Vector(40, 10, 5), Vector(70, -10, 30), Vector(100, 0, 40)])));
        var (first, list) = (Rect(6, 4), Listed(Rect(6, 4), Rect(6, 4), Rect(6, 4)));
        var one = await Made(double.NaN, first, path, Swept(path, first, up));
        var many = await Made(one.Part.Volume, first, path, list, Swept(path, first, up, ("sections", Ref(list))));
        Assert.InRange(one.Part.Bounds().Value.Maximum.DistanceTo(many.Part.Bounds().Value.Maximum), 0, 1e-4);
        Assert.InRange(one.Part.Bounds().Value.Minimum.DistanceTo(many.Part.Bounds().Value.Minimum), 0, 1e-4);
    }

    [Fact]
    public void An_off_centre_hole_round_a_circle_is_not_said_to_pinch()
    {
        // A disc of 4 with a hole of 1 beside its middle, round a circle of 20, its X held at a rail above, so the hole goes round
        // at 20 too (Pappus): alike all the way, and nothing to warn of. The points measured on it are in rows, and one row alone
        // once said it pinched to half.
        static CenterArc Round(double z) => new(new Point3D(0, 0, z), 20, Angle.FromDegrees(0), Angle.FromDegrees(360));
        var hole = Kerf.Topology.Placement.Translation(new Vector3D(2, 0, 0)) * new Sketch(new Circle(1).Faces());
        var section = new Sketch(new Circle(4).Faces()).Subtract(hole).Value;
        var swept = Sweeping.Through(SpaceCurves.Path(new Curve[] { Round(0) }).Single(), section, new object[] { section }, true, new Curve[] { Round(9) }, null, SweepCorners.Round);
        Assert.Equal(1, swept.Part.Volume / (15 * Math.PI * 40 * Math.PI), 4);
        Assert.Empty(swept.Doubts);
    }

    [Fact]
    public async Task Holes_go_through_every_section()
    {
        // Kerf's own sweep through sections drops them without a word.
        var (outside, inside, path, end, hole) = (Disc(5), Disc(3), Bend(), Disc(3), Disc(1));
        var (first, ending) = (Holed(outside, inside), Holed(end, hole));
        var list = Listed(At(ending, 0));
        await Made(Cone(10 * Math.PI, 5, 3) - Cone(10 * Math.PI, 3, 1), outside, inside, first, path, end, hole, ending, list, Swept(path, first, ("sections", Ref(list))));

        var solid = Listed(Disc(3));
        var error = await Refused("swarf.sweep-holes", outside, inside, first, path, solid, Swept(path, first, ("sections", Ref(solid))));
        Assert.StartsWith("Section 1 has one hole and section 2 has no hole", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Where_it_is_each_section_stays_and_must_be_in_order_from_end_to_end()
    {
        var path = Straight();
        Node[] With(params (double Radius, double Height)[] places)
        {
            var discs = places.Select(p => Disc(p.Radius)).ToArray();
            var first = At(discs[0], places[0].Height);
            var list = Listed([.. discs.Skip(1).Select((d, k) => At(d, places[k + 1].Height))]);
            return [path, .. discs, first, list, Swept(path, first, ("sections", Ref(list)), ("profile", Choice("where-it-is")))];
        }

        // Not evenly spaced: a cone still, as each is on it.
        var made = await Made(Cone(30, 5, 2), With((5, 0), (4.5, 5), (2, 30)));
        Assert.Equal("3, at 0 mm, 5 mm, 30 mm along the path", made.Figures.Single(f => f.Name == "Sections").Text(Settings.Default));

        var order = await Refused("swarf.sweep-sections-order", With((5, 0), (2, 30), (4, 10)));
        Assert.Contains("section 2 is 30 mm along it, and section 3 is 10 mm along it", order.Message, StringComparison.Ordinal);
        Assert.Contains("the other way about", (await Refused("swarf.sweep-sections-order", With((5, 30), (2, 0)))).Try, StringComparison.Ordinal);
        Assert.Contains("at one place", (await Refused("swarf.sweep-sections-order", With((5, 0), (4, 10), (3, 10), (2, 30)))).Message, StringComparison.Ordinal);
        // Kerf runs on past the first and the last without a word.
        Assert.Contains("starts 6 mm before the first section", (await Refused("swarf.sweep-sections-ends", With((5, 6), (2, 30)))).Message, StringComparison.Ordinal);
        Assert.Contains("runs on 6 mm past the last section", (await Refused("swarf.sweep-sections-ends", With((5, 0), (2, 24)))).Message, StringComparison.Ordinal);
        Assert.StartsWith("Section 2 isn't on the path", (await Refused("swarf.sweep-section-off-path", With((5, 0), (2, 50)))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_section_lying_along_the_path_is_refused_and_one_off_to_the_side_is_warned_of()
    {
        var (path, wide, narrow) = (Straight(), Disc(5), Disc(2));
        var along = Listed(At(narrow, 0, "XZ"));
        Assert.StartsWith("Section 2", (await Refused("swarf.sweep-section-off-path", path, wide, narrow, along,
            Swept(path, wide, ("sections", Ref(along)), ("profile", Choice("where-it-is"))))).Message, StringComparison.Ordinal);

        var up = At(narrow, 30);
        var aside = Listed(Node("op.move", ("shape", Ref(up)), ("by", Vector(20, 0, 0))));
        var made = await Made(double.NaN, path, wide, narrow, up, aside, Swept(path, wide, ("sections", Ref(aside)), ("profile", Choice("where-it-is"))));
        Assert.Contains("18 mm outside section 2", Assert.Single(made.Warnings, w => w.Code == "swarf.sweep-section-off-path").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_sections_cant_be_is_refused_in_a_makers_words()
    {
        var (path, disc) = (Straight(), Disc(2));
        foreach (var empty in new[] { Listed(), Listed(Disc(1) with { Suppressed = true }) })
        {
            Assert.Contains("suppressed", (await Refused("swarf.sweep-sections", path, disc, empty, Swept(path, disc, ("sections", Ref(empty))))).Message, StringComparison.Ordinal);
        }

        // The node refuses with the code its exported C# does: curves that enclose nothing, as a section and as the Sketch; a list in the list.
        var (open, within) = (Bend(), Listed(Listed(Disc(1))));
        var loose = Listed(At(open, 0));
        Assert.StartsWith("Section 2 encloses nothing", (await Refused("swarf.no-faces", path, disc, open, loose, Swept(path, disc, ("sections", Ref(loose))))).Message, StringComparison.Ordinal);
        await Refused("swarf.no-faces", path, open, Swept(path, open, ("rail", Ref(open))));
        Assert.StartsWith("Section 2 isn't a sketch", (await Refused("swarf.sweep-sections", path, disc, within, Swept(path, disc, ("sections", Ref(within))))).Message, StringComparison.Ordinal);

        var corner = Sketch("""
            line a (0, 0) (30, 0)
            line b (30, 0) (30, 30)
            coincident a.end b.start
            fix a.start
            fix a.end
            fix b.end
            """);
        var list = Listed(Disc(1));
        Assert.Contains("(30, 0, 0) mm", (await Refused("swarf.sweep-sections-corner", disc, corner, list, Swept(corner, disc, ("sections", Ref(list))))).Message, StringComparison.Ordinal);
        var solid = Listed(Box(1, 1, 1));
        var (graph, results) = await Run(path, disc, solid, Swept(path, disc, ("sections", Ref(solid))));
        Assert.Equal("swarf.sweep-sections", Assert.IsType<ErrorValue>(results[graph.Nodes[^1].Id]).Code);
    }

    // How much metal there is along a straight way through a solid, by a rod 0.002 thick laid along it.
    private static double Metal(Part part, (double X, double Y) from, (double X, double Y) to, double z)
    {
        const double thick = 0.002;
        var (dx, dy) = (to.X - from.X, to.Y - from.Y);
        var at = Kerf.Topology.Placement.Translation(new Vector3D((from.X + to.X) / 2, (from.Y + to.Y) / 2, z)) * Kerf.Topology.Placement.Rotation(Axis3D.ZAxis, Angle.FromRadians(Math.Atan2(dy, dx)));
        return part.Intersect(at * new Part(new Box(Math.Sqrt(dx * dx + dy * dy), thick, thick).Solids())).Value.Volume / (thick * thick);
    }

    private static Node Moved(Node sketch, double x, double y) => Node("op.move", ("shape", Ref(sketch)), ("by", Vector(x, y, 0)));

    private static Node Shape(params (double X, double Y)[] corners) => Sketch(string.Join("\n", corners.Select((c, k) =>
        FormattableString.Invariant($"line l{k} ({c.X}, {c.Y}) ({corners[(k + 1) % corners.Length].X}, {corners[(k + 1) % corners.Length].Y})"))));

    private static Node Beam(double web) => Shape((-20, -20), (20, -20), (20, -16), (web / 2, -16), (web / 2, 16), (20, 16), (20, 20), (-20, 20), (-20, 16), (-web / 2, 16), (-web / 2, -16), (-20, -16));

    // Kerf's own curve through the sections swings past every one of these, to as little as a seventh of what was drawn (0.07 for
    // 0.5): each here is measured half-way along each stretch, and a quarter, in the solid, and is never past the two sections it is
    // between. As the node makes it, and the exported C#.
    [Theory]
    [InlineData("disc")]
    [InlineData("strip")]
    [InlineData("tube beside the path")]
    [InlineData("slab with a slot")]
    [InlineData("beam")]
    [InlineData("wide beam")]
    [InlineData("wall beside a hole")]
    [InlineData("neck between two corners")]
    [InlineData("two holes corner to corner")]
    [InlineData("round slot in a long plate")]
    [InlineData("round slots from both sides")]
    [InlineData("slim ellipse's length")]
    [InlineData("slim ellipse's depth")]
    public async Task No_sweep_goes_past_its_sections(string which)
    {
        // Each: what is drawn before the sections, a section of a size, the sizes, and the way across it that is measured.
        var before = new List<Node>();
        Node Kept(Node node)
        {
            before.Add(node);
            return node;
        }

        Node Slot(double length, double bottom, int side) => Kept(Shape((-1, side * (bottom + 1)), (1, side * (bottom + 1)), (1, side * 6), (-1, side * 6)));
        Node Slotted(double length, double web, bool both)
        {
            var plate = Kept(Rect(length, 10));
            foreach (var side in both ? new[] { 1, -1 } : [1])
            {
                var bottom = both ? web / 2 : web - 5;
                plate = Kept(Holed(Kept(Holed(plate, Slot(length, bottom, side))), Kept(Moved(Kept(Disc(1)), 0, side * (bottom + 1)))));
            }

            return plate;
        }

        Node Corners(double wall)
        {
            var e = wall / Math.Sqrt(8);
            var plate = Kept(Rect(60, 30));
            return Kept(Holed(Kept(Holed(plate, Kept(Moved(Kept(Rect(8, 8)), 4 + e, 4 + e)))), Kept(Moved(Kept(Rect(8, 8)), -4 - e, -4 - e))));
        }

        Node Neck(double wall)
        {
            var e = wall / Math.Sqrt(8);
            return Shape((-10, -10), (e, -10), (e, -e), (10, -e), (10, 10), (-e, 10), (-e, e), (-10, e));
        }

        double[] thin = [3, 3, 0.5, 0.5, 3];
        (Func<double, Node> Of, double[] Sizes, (double, double) From, (double, double) To, Func<double, double> Metal) it = which switch
        {
            "disc" => (Disc, [5, 5, 5, 1, 5, 5], (-9, 0), (9, 0), r => 2 * r),
            "strip" => (w => Rect(40, w), [6, 6, 1, 1, 6], (0, -9), (0, 9), w => w),
            "tube beside the path" => (r => Kept(Moved(Kept(Disc(r)), 30, 0)), [5, 5, 3, 5, 5], (20, 0), (40, 0), r => 2 * r),
            "slab with a slot" => (h => Kept(Holed(Kept(Rect(40, 20)), Kept(Rect(30, h)))), [8, 8, 2, 8, 8], (0, 0), (0, 12), h => 10 - h / 2),
            "beam" => (Beam, thin, (-9, 1), (9, 1), w => w),
            "wide beam" => (Beam, [6, 6, 1, 1, 6], (-9, 1), (9, 1), w => w),
            "wall beside a hole" => (x => Kept(Holed(Kept(Rect(40, 40)), Kept(Moved(Kept(Rect(30, 30)), x, 0)))), [4, 4, 2.5, 4, 4], (17, 0), (22, 0), x => 5 - x),
            "neck between two corners" => (Neck, thin, (-3, 3), (3, -3), w => w),
            "two holes corner to corner" => (Corners, thin, (-3, -3), (3, 3), w => w),
            "round slot in a long plate" => (w => Slotted(200, w, false), thin, (0, -6), (0, 6), w => w),
            "round slots from both sides" => (w => Slotted(100, w, true), thin, (0, -6), (0, 6), w => w),
            "slim ellipse's length" => (w => Sketch(FormattableString.Invariant($"ellipse e (0, 0) ({40 * w}, 0) 0.5")), [1, 1, 0.6, 0.6, 1], (-45, 0), (45, 0), w => 80 * w),
            "slim ellipse's depth" => (w => Sketch(FormattableString.Invariant($"ellipse e (0, 0) (10, 0) {w}")), [4, 4, 0.7, 0.7, 4], (0, -9), (0, 9), w => 2 * w),
            _ => throw new ArgumentOutOfRangeException(nameof(which)),
        };
        var sections = it.Sizes.Select(it.Of).ToArray();
        var (path, list) = (Straight(), Listed(sections[1..]));
        var made = await Made(double.NaN, [path, .. before.Except(sections), sections[0], list, Swept(path, sections[0], ("sections", Ref(list)))]);
        Assert.Empty(made.Warnings);
        for (var k = 0; k + 1 < sections.Length; k++)
        {
            var (one, other) = (it.Metal(it.Sizes[k]), it.Metal(it.Sizes[k + 1]));
            foreach (var part in new[] { 0.25, 0.5, 0.75 })
            {
                Assert.InRange(Metal(made.Part, it.From, it.To, 30.0 * (k + part) / (sections.Length - 1)), 0.985 * Math.Min(one, other) - 0.002, 1.015 * Math.Max(one, other) + 0.002);
            }
        }
    }

    // Unlike shapes blended draw in or fill out half-way, and that is what was asked for; and what is steady stays as it was drawn.
    [Fact]
    public async Task Sections_unlike_or_steady_are_made_with_nothing_said()
    {
        async Task<Part> Quiet(Node first, params Node[] further)
        {
            var (path, list) = (Straight(), Listed(further));
            var made = await Made(double.NaN, path, first, list, Swept(path, first, ("sections", Ref(list))));
            Assert.Empty(made.Warnings);
            return made.Part;
        }

        await Quiet(Rect(20, 20), Disc(10), Rect(20, 20));
        Assert.Equal(1, (await Quiet(Beam(0.5), Beam(0.5), Beam(0.5), Beam(0.5))).Volume / (30 * (320 + 32 * 0.5)), 6);
        Assert.Equal(1, (await Quiet(Beam(0.5), Beam(1), Beam(1.5))).Volume / (30 * (320 + 32)), 6);
    }

    // Two found by random thin sections: a corner marked both 0 and 1 round the outline, whose next side was read off the plate and
    // warned of where nothing was wrong; and a thin wedge whose stretches' volumes come to theirs joined only within 2 parts in a million.
    [Fact]
    public void A_way_that_holds_is_made_and_nothing_said_wherever_the_sections_are()
    {
        static Sketch Drawn(params (double X, double Y)[] corners) => new(new Polygon([.. corners.Select(c => new Point3D(c.X, c.Y, 0))]).Faces());
        static Sketch Moved(Sketch sketch, double x, double y, double z) => Kerf.Topology.Placement.Translation(new Vector3D(x, y, z)) * sketch;
        static Sketch Slot(double round, double web) =>
            new Sketch(new Rectangle(120, 10).Faces()).Subtract(Moved(new Sketch(new Rectangle(2 * round, 10).Faces()), 0, web + round, 0)).Value
                .Subtract(Moved(new Sketch(new Circle(round).Faces()), 0, web + round - 5, 0)).Value;
        static Sketch Wedge(double far, double step, double thin) => Drawn((-20, 0), (far, 0), (far + 3, step), (0, thin + 2), (-15, thin));

        void Quiet(double[] at, params Sketch[] sections)
        {
            var path = SpaceCurves.Path(new Curve[] { new Line(new Point3D(0, 0, 0), new Point3D(0, 0, at[^1])) }).Single();
            var made = Sweeping.Through(path, sections[0], [.. sections.Skip(1).Select((s, k) => (object)Moved(s, 0, 0, at[k + 1]))], false, null, null, SweepCorners.Round);
            Assert.True(made.Part.IsValid);
            Assert.Empty(made.Doubts);
        }

        Quiet([0, 10.09, 11.46, 20.42, 34.42], Slot(1.2512, 1.7312), Slot(1.2512, 1.7312), Slot(1, 1.2314), Slot(1, 1.7818), Slot(1.1144, 1.5385));
        Quiet([0, 10.374, 12.564, 23.271, 37.861, 44.672], Wedge(16.1505, 1.3553, 1.2871), Wedge(16.1505, 1.3553, 1.2871), Wedge(16.1505, 1.3553, 1.2871),
            Wedge(10.7261, 3.1198, 3.033), Wedge(10.974, 1.6834, 1.3714), Wedge(13.2872, 1.6278, 1.6616));
    }

    // Round and flared, where they are along a straight path: Kerf can't make a cone along a piece trimmed from a longer line if, run
    // back to where that line starts, it would have come to a point. Each way round is the same solid, and never past its sections.
    [Theory]
    [InlineData("stem and base", new[] { 3.0, 3, 10, 10 }, new[] { 0.0, 50, 55, 60 })]
    [InlineData("nozzle", new[] { 5.0, 5, 1, 1, 5 }, new[] { 0.0, 10, 12, 20, 25 })]
    [InlineData("knob", new[] { 3.0, 3, 8, 10, 6 }, new[] { 0.0, 20, 22, 30, 36 })]
    [InlineData("flared at once", new[] { 2.0, 2, 6 }, new[] { 0.0, 30, 32 })]
    public async Task Flared_round_shapes_are_made_either_way_round(string which, double[] radii, double[] at)
    {
        async Task<double> Along(double[] radii, double[] at)
        {
            var discs = radii.Select(Disc).ToArray();
            var (path, list) = (Straight(at[^1]), Listed([.. discs.Skip(1).Select((d, k) => At(d, at[k + 1]))]));
            var made = await Made(double.NaN, [path, .. discs, list, Swept(path, discs[0], ("sections", Ref(list)), ("profile", Choice("where-it-is")))]);
            Assert.Empty(made.Warnings);
            return made.Part.Volume;
        }

        var one = await Along(radii, at);
        var other = await Along([.. radii.Reverse()], [.. at.Reverse().Select(z => at[^1] - z)]);
        Assert.True(Math.Abs(one / other - 1) < 1e-6, $"{which}: {one} and {other}");
        // Between cones to each stretch's thinner end and to its thicker one.
        double Of(Func<double, double, double> end) => Enumerable.Range(1, at.Length - 1).Sum(k => (at[k] - at[k - 1]) * Math.PI * Math.Pow(end(radii[k - 1], radii[k]), 2));
        Assert.InRange(one, 0.98 * Of(Math.Min), 1.02 * Of(Math.Max));
    }

    [Fact]
    public async Task Flared_tubes_are_made()
    {
        async Task Tube((double Outer, double Inner, double Aside)[] sections, double[] at, double outside, double inside)
        {
            var before = new List<Node>();
            var tubes = sections.Select(s =>
            {
                var (outer, inner) = (Disc(s.Outer), Disc(s.Inner));
                var aside = Moved(inner, s.Aside, 0);
                before.AddRange([outer, inner, aside]);
                return Holed(outer, aside);
            }).ToArray();
            before.AddRange(tubes);
            var (path, list) = (Straight(at[^1]), Listed([.. tubes.Skip(1).Select((d, k) => At(d, at[k + 1]))]));
            var made = await Made(double.NaN, [path, .. before, list, Swept(path, tubes[0], ("sections", Ref(list)), ("profile", Choice("where-it-is")))]);
            Assert.Empty(made.Warnings);
            Assert.InRange(made.Part.Volume, inside, outside);
        }

        await Tube([(3, 2, 0), (3, 2, 0), (10, 9, 0), (10, 9, 0)], [0, 50, 55, 60], Math.PI * 5 * (50 + 19 + 60), Math.PI * 5 * (50 + 5 + 19));
        // Found by random thin sections: a tube whose bore is to one side.
        (double, double, double) Of(double radius, double left, double right) => (radius, radius - (left + right) / 2, (left - right) / 2);
        await Tube([Of(7.0724, 2.0077, 1.9504), Of(6.7196, 2.0651, 0.5093), Of(8.6715, 0.6403, 0.7922), Of(6.7222, 1.4632, 1.9338), Of(10.3308, 2.1575, 1.2311)],
            [0, 6.863, 8.717, 13.76, 20.44], 2500, 500);
    }

    // Turned too far from one section to the next: said so, with the way out, and no bend blamed on a path that has none.
    [Fact]
    public async Task Sections_turned_too_far_are_refused_in_words_that_say_so()
    {
        async Task<(PartValue? Made, ErrorValue? Error)> Turning(Node path, params double[] turns)
        {
            var bar = Rect(20, 4);
            var turned = turns.Select(t => t == 0 ? bar : Node("op.rotate", ("shape", Ref(bar)), ("axis", AxisOf("Z")), ("angle", Deg(t)))).ToArray();
            var list = Listed(turned[1..]);
            var (graph, results) = await Run([path, bar, list, Swept(path, bar, ("sections", Ref(list)))]);
            var value = results[graph.Nodes[^1].Id];
            return (value as PartValue, value as ErrorValue);
        }

        foreach (var turns in new[] { new double[] { 0, 40 }, [0, 30, 60] })
        {
            var error = (await Turning(Straight(), turns)).Error!;
            Assert.Contains("turned too far from the one before", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("bend", error.Message + error.Try, StringComparison.Ordinal);
            Assert.StartsWith("Add a section between them, turned", error.Try, StringComparison.Ordinal);
        }

        Assert.NotNull((await Turning(Straight(), 0, 15, 30, 45, 60)).Made);
    }

    // A loop that starts where the maker says: the first section there and the rest evenly on from it, at a corner of a rounded frame's
    // sides or part-way along one, which cuts that side in two, or part-way round a circle; and closed again.
    [Theory]
    [InlineData("part-way along a side", 5, -10, 1, 0)]
    [InlineData("where a side meets a bend", 20, -10, 1, 0)]
    [InlineData("part-way round a bend", 30, 0, 0, 1)]
    public async Task A_loop_given_its_start_has_its_first_section_there(string which, double x, double y, double alongX, double alongY)
    {
        var frame = Sketch("""
            line near (-20, -10) (20, -10)
            arc right (20, 0) (20, -10) (20, 10)
            line far (20, 10) (-20, 10)
            arc left (-20, 0) (-20, 10) (-20, -10)
            """);
        var given = Vector(x, y, 0);
        var curve = Node("curve.of-edges", ("edges", Ref(frame)), ("start", given));
        var (thin, others) = (Disc(2), Listed(Disc(3), Disc(4)));
        var made = await Made(double.NaN, frame, curve, thin, others, Swept(curve, thin, ("sections", Ref(others))));
        Assert.DoesNotContain(made.Warnings, w => w.Code.StartsWith("swarf.sweep", StringComparison.Ordinal));

        // Up through it, across the path, at the start, and just as far before the start as after it: thinnest at the start.
        double Tall(double px, double py)
        {
            var post = new Part((Kerf.Topology.Placement.Translation(new Vector3D(px, py, 0)) * new Box(0.02, 0.02, 40)).Solids());
            return made.Part.Intersect(post).Value.Volume / 0.0004;
        }

        Assert.Equal(4, Tall(x, y), 2);
        // The next section, a third of the way round, is by its radius of 3 and nowhere else before it.
        var run = SpaceCurves.CourseOf(((CurveValue)(await Run(frame, curve)).Results[curve.Id]).Segments);
        Assert.True((run.At(0.01) - new Point3D(x, y, 0)).Dot(new Vector3D(alongX, alongY, 0)) > 0.0099, which);
        var (second, third) = (run.At(run.Length / 3), run.At(run.Length * 2 / 3));
        Assert.Equal((6, 8), (Tall(second.X, second.Y), Tall(third.X, third.Y)), (a, b) => Math.Abs(a.Item1 - b.Item1) < 0.01 && Math.Abs(a.Item2 - b.Item2) < 0.01);
    }

    // Kerf's one curve through these crosses itself in the web, and it makes nothing; a stretch at a time, there is nothing to cross.
    [Fact]
    public async Task What_Kerf_folds_through_itself_is_made_a_stretch_at_a_time()
    {
        var (path, first, list) = (Straight(), Beam(5), Listed(Beam(5), Beam(0.3), Beam(0.3), Beam(5)));
        var made = await Made(double.NaN, path, first, list, Swept(path, first, ("sections", Ref(list))));
        Assert.Empty(made.Warnings);
        Assert.InRange(Metal(made.Part, (-9, 1), (9, 1), 18.75), 0.295, 0.305);
    }

    // Kerf joins circles where each starts, and a circle left where it is starts where it was drawn: turned to where the sweep has it, a
    // bore or a bar is drawn in no more than it is with none.
    [Theory]
    [InlineData(20)]
    [InlineData(30)]
    [InlineData(35)]
    [InlineData(90)]
    public async Task Circles_left_where_they_are_keep_their_size_as_a_rail_turns(double turn)
    {
        var (path, rail) = (Straight(), Node("curve.helix", ("pitch", Mm(30 * 360 / turn)), ("height", Mm(30)), ("diameter", Mm(40))));
        Node Turned(Node sketch) => Node("op.rotate", ("shape", Ref(sketch)), ("axis", AxisOf("Z")), ("angle", Deg(turn)));
        async Task Exact(double area, Node[] before, Node first, Node last)
        {
            var end = At(last, 30);
            var list = Listed(end);
            var made = await Made(30 * area, [path, rail, .. before, list, Swept(path, first, ("sections", Ref(list)), ("rail", Ref(rail)), ("profile", Choice("where-it-is")))]);
            Assert.Empty(made.Warnings);
        }

        var (square, bore) = (Rect(20, 20), Disc(5));
        var other = Turned(square);
        var (bored, end) = (Holed(square, bore), Holed(other, bore));
        await Exact(400 - 25 * Math.PI, [square, bore, other, bored, end], bored, end);

        // Beside the path, at its turned place but its own start as drawn.
        var (cos, sin) = (Math.Cos(turn * Math.PI / 180), Math.Sin(turn * Math.PI / 180));
        foreach (var aside in new[] { 3, 0.001 })
        {
            var (bar, beside) = (Moved(bore, aside, 0), Moved(bore, aside * cos, aside * sin));
            await Exact(25 * Math.PI, [bore, bar, beside], bar, beside);
        }

        var (wide, narrow) = (Disc(10), Disc(6));
        var (off, there) = (Moved(narrow, 2, 0), Moved(narrow, 2 * cos, 2 * sin));
        var (tube, ending) = (Holed(wide, off), Holed(wide, there));
        await Exact(64 * Math.PI, [wide, narrow, off, there, tube, ending], tube, ending);
    }

    // Round is round however it is turned: a pipe left where it is isn't drawn in as the rail turns.
    [Theory]
    [InlineData(30)]
    [InlineData(45)]
    [InlineData(100)]
    public void A_round_section_left_where_it_is_isnt_twisted_by_a_rail(double rail)
    {
        var path = SpaceCurves.Path(new Curve[] { new Line(new Point3D(0, 0, 0), new Point3D(0, 0, 30)) }).Single();
        var pipe = new Sketch(new Circle(5).Faces()).Subtract(new Sketch(new Circle(3).Faces())).Value;
        object[] rest = [.. new[] { 15, 30 }.Select(z => (object)(Kerf.Topology.Placement.Translation(new Vector3D(0, 0, z)) * pipe))];
        foreach (var further in new[] { rest, rest[1..] })
        {
            var made = Sweeping.Through(path, pipe, further, false, new Curve[] { new Helix(30 * 360 / rail, 30, 10) }, null, SweepCorners.Round);
            Assert.Empty(made.Doubts);
            Assert.Equal(1, made.Part.Volume / (30 * 16 * Math.PI), 4);
        }
    }

    // Where it is, with a rail that turns the profile: a section drawn unturned is twisted back to, its holes to one another's places.
    [Theory]
    [InlineData(90, false, true)]
    [InlineData(90, true, false)]
    [InlineData(360, false, false)]
    public void A_section_left_where_it_is_and_not_turned_as_the_rail_turns_is_warned_of(double rail, bool turned, bool said)
    {
        var plate = new[] { (R: 3.0, X: 5.0, Y: 5.0), (2, -6, 6), (1, 6, -6), (1.5, -6, -6) }.Aggregate(new Sketch(new Rectangle(20, 20).Faces()), (s, h) =>
            s.Subtract(Kerf.Topology.Placement.Translation(new Vector3D(h.X, h.Y, 0)) * new Sketch(new Circle(h.R).Faces())).Value);
        var path = SpaceCurves.Path(new Curve[] { new Line(new Point3D(0, 0, 0), new Point3D(0, 0, 30)) }).Single();
        foreach (var (profile, unlike) in new[] { (plate, true), (new Sketch(new Rectangle(6, 4).Faces()), true), (new Sketch(new Circle(5).Faces()), false) })
        {
            var last = Kerf.Topology.Placement.Translation(new Vector3D(0, 0, 30)) *
                       (Kerf.Topology.Placement.Rotation(Axis3D.ZAxis, Angle.FromDegrees(turned ? rail : 0)) * profile);
            var made = Sweeping.Through(path, profile, new object[] { last }, false, new Curve[] { new Helix(30 * 360 / rail, 30, 10) }, null, SweepCorners.Round);
            var doubt = made.Doubts.FirstOrDefault(d => d.Code == "swarf.sweep-section-unturned");
            Assert.Equal(said && unlike, doubt is not null);
            Assert.True(doubt is null || Values.InWords.Plain(doubt.Said).Contains("90° between them", StringComparison.Ordinal) && doubt.Said.Contains("hole", StringComparison.Ordinal) == (profile == plate));
        }
    }

    [Fact]
    public void Round_a_loop_the_thickness_goes_smoothly_through_where_it_closes()
    {
        static CenterArc Round() => new(new Point3D(0, 0, 0), 30, Angle.FromDegrees(0), Angle.FromDegrees(360));
        var (thin, thick) = (new Sketch(new Rectangle(2, 40).Faces()), new Sketch(new Rectangle(12, 40).Faces()));
        var swept = Sweeping.Through(SpaceCurves.Path(new Curve[] { Round() }).Single(), thin, new object[] { thick }, true, null, null, SweepCorners.Round);
        // Kerf's own curve left the first section at a slope of 6 degrees and came back to it at one: a crease of 12.
        Assert.Empty(swept.Doubts);
        Assert.True(swept.Part.IsValid);
        foreach (var degrees in new[] { -2, 2 })
        {
            var (cos, sin) = (Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));
            Assert.InRange(Metal(swept.Part, (25 * cos, 25 * sin), (35 * cos, 35 * sin), 0), 2, 2.05); // 2.17 with the crease
        }
    }

    [Theory]
    [InlineData(90, 2)]
    [InlineData(120, 3)]
    public void Each_hole_is_its_own_all_the_way_as_a_rail_turns_the_profile(double turned, int count)
    {
        // A plate with four unlike holes, turned to a rail that winds round the path. Half-way each is where the plate turned half as
        // far has it, so the way from its middle to the metal is its radius (Kerf's own sweep of the one plate, and no less).
        (double R, double X, double Y)[] holes = [(3, 5, 5), (2, -6, 6), (1, 6, -6), (1.5, -6, -6)];
        var plate = holes.Aggregate(new Sketch(new Rectangle(20, 20).Faces()), (s, h) =>
            s.Subtract(Kerf.Topology.Placement.Translation(new Vector3D(h.X, h.Y, 0)) * new Sketch(new Circle(h.R).Faces())).Value);
        var path = SpaceCurves.Path(new Curve[] { new Line(new Point3D(0, 0, 0), new Point3D(0, 0, 30)) }).Single();
        var rail = new Curve[] { new Helix(30 * 360 / turned, 30, 10) };
        Sweeping.Swept Of(object[]? further) => Sweeping.Through(path, plate, further, true, rail, null, SweepCorners.Round);
        var (one, many) = (Of(null), Of([.. Enumerable.Repeat((object)plate, count - 1)]));
        Assert.Empty(many.Doubts);
        Assert.Equal(1, many.Part.Volume / one.Part.Volume, 5);
        foreach (var part in new[] { 0.25, 0.5, 0.75 })
        {
            var (cos, sin) = (Math.Cos(turned * part * Math.PI / 180), Math.Sin(turned * part * Math.PI / 180));
            foreach (var (r, x, y) in holes)
            {
                Assert.InRange(ToMetal(many.Part, new Point3D(x * cos - y * sin, x * sin + y * cos, 30 * part)), r * 0.85, r * 1.001); // less than its radius, as it leans past the point
            }
        }
    }

    [Fact]
    public void Each_hole_is_its_own_all_the_way_as_the_profile_keeps_facing_an_axis()
    {
        // Along a steep helix the least twist and keeping to its axis part by half a turn, so holes matched in the one go wrong in the other.
        var bar = new[] { (1.0, 2.5, 2.5), (0.5, -2.5, 2.5), (1.0, -2.5, -2.5), (0.7, 2.5, -2.5) }.Aggregate(new Sketch(new Rectangle(8, 8).Faces()), (s, h) =>
            s.Subtract(Kerf.Topology.Placement.Translation(new Vector3D(h.Item2, h.Item3, 0)) * new Sketch(new Circle(h.Item1).Faces())).Value);
        var path = SpaceCurves.Path(new Curve[] { new Helix(60, 60, 15) }).Single();
        Sweeping.Swept Of(object[]? further) => Sweeping.Through(path, bar, further, true, null, new Vector3D(0, 0, 1), SweepCorners.Round);
        var (one, many) = (Of(null), Of([bar]));
        Assert.Equal(1, many.Part.Volume / one.Part.Volume, 5);
        var random = new Random(1);
        for (var k = 0; k < 40; k++)
        {
            var near = path.PlacementAt(0.05 + 0.9 * random.NextDouble()).Origin + new Vector3D(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5) * 8;
            Assert.Equal(ToMetal(one.Part, near), ToMetal(many.Part, near), 2);
        }
    }

    // How far a point is from a solid's metal; 0 in it.
    private static double ToMetal(Part part, Point3D from) =>
        Kerf.Measurement.MeasureOperations.Distance(Kerf.Construction.ShapeFactory.VertexAt(from), part.Solids()[0]).Value.Value;

    [Fact]
    public async Task At_the_start_a_section_is_as_drawn_on_XY_or_refused()
    {
        var (path, wide, narrow) = (Straight(), Disc(5), Disc(2));
        Node[] With(Node first, Node second)
        {
            var list = Listed(second);
            return [path, wide, narrow, first, list, Swept(path, first, ("sections", Ref(list)))];
        }

        // One height for all of them says nothing, and changes nothing: r5 to r2 it is.
        var level = await Made(Cone(30, 5, 2), With(At(wide, 10), At(narrow, 10)));
        Assert.Empty(level.Warnings);
        // It was a cone from 6.5, without a word.
        var up = await Refused("swarf.sweep-section-plane", With(At(wide, 10), At(narrow, 0)));
        Assert.Contains("section 1 at 10 mm and section 2 at 0 mm", up.Message, StringComparison.Ordinal);
        Assert.Contains("choose Where it is", up.Try, StringComparison.Ordinal);
        await Refused("swarf.sweep-section-plane", With(At(wide, 0), At(narrow, 30)));
        Assert.StartsWith("Section 2 is drawn on a plane 90° from level", (await Refused("swarf.sweep-section-plane", With(At(wide, 0), At(narrow, 0, "XZ")))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Corners_isnt_used_with_further_sections()
    {
        var sweep = Registry.Default["op.sweep"];
        var corners = sweep.Parameter("corners")!;
        var list = Listed(Disc(1));
        Assert.True(sweep.Uses(corners, Node("op.sweep").Arguments));
        Assert.False(sweep.Uses(corners, Node("op.sweep", ("sections", Ref(list))).Arguments));
        Assert.Equal("Further sections is not given", sweep.Describe(corners.OnlyWhen!));
    }

    // ----- Rails

    [Fact]
    public async Task A_rail_turns_the_profile_to_face_it_and_never_stretches_it()
    {
        // A quarter of a turn about the path, 30 mm up it.
        var (path, bar) = (Straight(), Rect(6, 4));
        var rail = Node("curve.helix", ("pitch", Mm(120)), ("height", Mm(30)), ("diameter", Mm(20)));
        var made = await Made(24 * 30, path, bar, rail, Swept(path, bar, ("rail", Ref(rail))));
        Assert.Empty(made.Warnings);
        // 6 mm along X at the start, and along Y at the end.
        foreach (var (z, x, y) in new[] { (0.0, 6.0, 4.0), (30.0, 4.0, 6.0) })
        {
            var end = made.Part.Faces().Single(f => f.GeometryKind == GeometryKind.Plane && Math.Abs(f.Center().Z - z) < 1e-6);
            var points = end.Edges().Select(e => e.StartPoint()).ToList();
            Assert.Equal((x, y), (points.Max(p => p.X) - points.Min(p => p.X), points.Max(p => p.Y) - points.Min(p => p.Y)), Near);
        }

        Assert.Equal("as much as 90° about the path", made.Figures.Single(f => f.Name == "Turn").Text(Settings.Default));
        Assert.Equal("10 mm from the path all the way", made.Figures.Single(f => f.Name == "Rail").Text(Settings.Default));
    }

    [Theory]
    [InlineData(10, 10, 0, 30)] // beside it
    [InlineData(10, 10, 30, 0)] // beside it, drawn the other way
    [InlineData(0.05, 0.05, 0, 30)] // very near
    [InlineData(2000, 2000, 0, 30)] // far
    [InlineData(10, 40, 0, 30)] // leaning away
    public async Task A_rail_beside_the_path_turns_nothing(double from, double to, double start, double end)
    {
        var (path, bar) = (Straight(), Rect(6, 4));
        var rail = Node("curve.line", ("start", Vector(from, 0, start)), ("end", Vector(to, 0, end)));
        var made = await Made(24 * 30, path, bar, rail, Swept(path, bar, ("rail", Ref(rail))));
        Assert.Empty(made.Warnings);
        Assert.Equal("none about the path", made.Figures.Single(f => f.Name == "Turn").Said);
        Assert.Equal(3, made.Part.Bounds().Value.Maximum.X, 6);
    }

    [Fact]
    public async Task A_rail_that_cant_be_faced_is_refused_or_warned_of()
    {
        var (path, bar) = (Straight(), Rect(6, 4));
        Task<ErrorValue> Bad(string code, Node rail, params (string, Argument)[] given) =>
            Refused(code, path, bar, rail, Swept(path, bar, [("rail", Ref(rail)), .. given]));
        Node Line((double X, double Y, double Z) a, (double X, double Y, double Z) b) => Node("curve.line", ("start", Vector(a.X, a.Y, a.Z)), ("end", Vector(b.X, b.Y, b.Z)));

        // Kerf makes the first of these leaning 68°, a third short of its volume, without a word.
        Assert.Contains("its end is 15 mm short of the path's end", (await Bad("swarf.sweep-rail-short", Line((10, 0, 0), (10, 0, 15)))).Message, StringComparison.Ordinal);
        Assert.Contains("past the path's end", (await Bad("swarf.sweep-rail-short", Line((10, 0, 0), (10, 0, 60)))).Message, StringComparison.Ordinal);
        Assert.Contains("(0, 0, 15) mm", (await Bad("swarf.sweep-rail-meets-path", Line((-10, 0, 0), (10, 0, 30)))).Message, StringComparison.Ordinal);
        Assert.Contains("(0, 0, 0) mm", (await Bad("swarf.sweep-rail-meets-path", Line((0, 0, 0), (10, 0, 30)))).Message, StringComparison.Ordinal);
        await Bad("swarf.sweep-rail-meets-path", Line((0, 0, 0), (0, 0, 30)));
        await Bad("swarf.sweep-rail-short", Disc(30));
        await Bad("swarf.sweep-rail-and-facing", Line((10, 0, 0), (10, 0, 30)), ("up", new Literal(AxisValue.Named("X")!)));

        var near = Line((-10, 0.005, 0), (10, 0.005, 30));
        var spun = await Made(double.NaN, path, bar, near, Swept(path, bar, ("rail", Ref(near))));
        Assert.Contains(spun.Warnings, w => w.Code == "swarf.sweep-rail-spins");
        // Wound evenly round the path it turns the profile as fast as was asked, far off or near, and there is nothing to say.
        foreach (var wide in new[] { 40, 1 })
        {
            var (blade, auger) = (Rect(20, 3), Node("curve.helix", ("pitch", Mm(30)), ("height", Mm(30)), ("diameter", Mm(wide))));
            Assert.Empty((await Made(60 * 30, path, blade, auger, Swept(path, blade, ("rail", Ref(auger))))).Warnings);
        }

        // An arc's copy moved along its own end is beside it nowhere near there, and never meets it.
        var arc = Bend();
        var copy = Node("op.move", ("shape", Ref(arc)), ("by", Vector(-10, 0, 0)));
        Assert.Contains("10 mm", (await Refused("swarf.sweep-rail-short", arc, bar, copy, Swept(arc, bar, ("rail", Ref(copy))))).Message, StringComparison.Ordinal);

        var late = Line((10, 0, 0), (10, 0, 29));
        var leaning = await Made(double.NaN, path, bar, late, Swept(path, bar, ("rail", Ref(late))));
        Assert.Contains("lean", Assert.Single(leaning.Warnings, w => w.Code == "swarf.sweep-rail-leans").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sections_are_turned_to_the_rail_too()
    {
        // 24 mm² narrowing evenly to 6: 30 / 3 (24 + 6 + 12), a quarter turned as it goes.
        var (path, bar, list) = (Straight(), Rect(6, 4), Listed(Rect(3, 2)));
        var rail = Node("curve.helix", ("pitch", Mm(120)), ("height", Mm(30)), ("diameter", Mm(20)));
        var made = await Made(double.NaN, path, bar, rail, list, Swept(path, bar, ("rail", Ref(rail)), ("sections", Ref(list))));
        Assert.InRange(made.Part.Volume, 420 * 0.98, 420 * 1.02);
        var end = made.Part.Faces().Single(f => f.GeometryKind == GeometryKind.Plane && Math.Abs(f.Center().Z - 30) < 1e-6).Edges().Select(e => e.StartPoint()).ToList();
        Assert.Equal((2, 3), (end.Max(p => p.X) - end.Min(p => p.X), end.Max(p => p.Y) - end.Min(p => p.Y)), Near);
    }

    [Fact]
    public async Task A_rail_or_path_can_be_edges_of_a_solid_and_moved_inputs_carry_the_sweep_with_them()
    {
        // Two upright edges of a box: one the path, the other its rail.
        var (block, bar) = (Box(20, 20, 30), Rect(3, 2));
        Selector Upright(int n) => Select("select.edges", Ref(block), $".ParallelTo(Axis.Z).GroupBy(Axis.X)[{n}].GroupBy(Axis.Y)[0]");
        var made = await Made(6 * 30, block, bar, Node("op.sweep", ("path", Upright(0)), ("sketch", Ref(bar)), ("rail", Upright(1))));
        Assert.DoesNotContain(made.Warnings, w => w.Code.StartsWith("swarf.sweep", StringComparison.Ordinal));

        // A plain sweep along an edge exports too: its C# cast the edges to curves, which failed as it ran.
        await Made(6 * 30, block, bar, Node("op.sweep", ("path", Upright(0)), ("sketch", Ref(bar))));

        var (wide, bend, list) = (Disc(5), Bend(), Listed(Disc(2)));
        var turned = Node("sketch.place", ("sketch", Ref(bend)), ("plane", PlaneOf("YZ", 100)));
        await Made(Cone(10 * Math.PI, 5, 2), wide, bend, turned, list, Swept(turned, wide, ("sections", Ref(list))));
    }

    [Fact]
    public async Task Round_a_loop_the_sections_are_evenly_spaced_and_nothing_creases()
    {
        var (path, first, alike) = (Node("curve.spline", ("points", new ArgumentList([Vector(20, 0, 0), Vector(0, 20, 6), Vector(-20, 0, 0), Vector(0, -20, 6)])), ("ends", Choice("closed"))),
            Rect(4, 2), Listed(Rect(4, 2), Rect(4, 2)));
        var one = await Made(double.NaN, path, first, Swept(path, first));
        var made = await Made(one.Part.Volume, path, first, alike, Swept(path, first, ("sections", Ref(alike))));
        Assert.DoesNotContain(made.Warnings, w => w.Code.StartsWith("swarf.sweep", StringComparison.Ordinal));

        var other = Listed(Rect(10, 5));
        var creased = await Made(double.NaN, path, first, other, Swept(path, first, ("sections", Ref(other))));
        Assert.DoesNotContain(creased.Warnings, w => w.Code.StartsWith("swarf.sweep", StringComparison.Ordinal));
    }

    [Fact]
    public async Task It_is_saved_and_read_back_and_joins_and_cuts()
    {
        var (path, bar, list, block) = (Straight(), Rect(6, 4), Listed(Rect(6, 4)), Box(20, 20, 10));
        var rail = Node("curve.line", ("start", Vector(10, 0, 0)), ("end", Vector(10, 0, 30)));
        Node[] nodes = [path, bar, rail, list, block, Swept(path, bar, ("rail", Ref(rail)), ("sections", Ref(list)), ("result", Choice("join")), ("target", Ref(block)))];
        // The box stands from -5 to 5: 25 mm of the bar are outside it.
        var joined = await Made(4000 + 24 * 25, nodes);
        Assert.NotEmpty(joined.Figures);
        var graph = Linked(nodes);
        var read = GraphFile.Read(GraphFile.Write(graph));
        var again = await new Evaluator().Evaluate(read, TestContext.Current.CancellationToken);
        Assert.Equal(joined.Part.Volume, Assert.IsType<PartValue>(again[read.Nodes[^1].Id]).Part.Volume, 9);
        nodes[^1] = Swept(path, bar, ("rail", Ref(rail)), ("result", Choice("cut")), ("target", Ref(block)));
        await Made(4000 - 24 * 5, nodes);
    }

    [Fact]
    public async Task It_works_in_a_function_and_a_loop_and_with_its_rail_or_a_section_suppressed()
    {
        // A function given the sketch, its section and its rail inside it.
        var (path, tapers) = (Straight(), Listed(Disc(2)));
        var beside = Node("curve.line", ("start", Vector(10, 0, 0)), ("end", Vector(10, 0, 30)));
        var inside = Swept(path, Disc(5), ("sections", Ref(tapers)), ("rail", Ref(beside))).WithArgument("sketch", new Input("profile"));
        var function = new Function("fn.spike", "Spike", SchematiqList.Create(new FunctionInput("profile", ValueKind.Sketch)), Body(path, tapers, beside, inside));
        var disc = Disc(5);
        var call = Graphs.Node.Create("fn.spike", 1, ("profile", Ref(disc)));
        var alone = Linked(disc, call) with { Functions = SchematiqList.Create(function) };
        var results = await new Evaluator().Evaluate(alone, TestContext.Current.CancellationToken);
        Assert.Equal(1, Assert.IsType<PartValue>(results[call.Id]).Part.Volume / Cone(30, 5, 2), 5);
        Assert.Equal(1, Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(alone))).Volume / Cone(30, 5, 2), 5);

        // In a loop, from a sketch made at each pass.
        var loop = Node("flow.repeat", ("count", Plain(3)));
        var sized = Node("sketch.place", ("sketch", Ref(disc)), ("plane", PlaneOf("XY")));
        var body = Swept(path, disc, ("sections", Ref(tapers)));
        var repeated = loop.WithBlocks(Block.Of("body", sized, body.WithArgument("sketch", Ref(sized))));
        Assert.IsNotType<ErrorValue>((await Run(path, tapers, disc, repeated)).Results[loop.Id]);

        // Suppressed, a rail or a list is not there to follow: the sweep is off with it and says so, never made without it.
        foreach (var off in new[] { "rail", "sections" })
        {
            var (list, rail, first) = (Listed(Disc(2)), Node("curve.line", ("start", Vector(10, 0, 0)), ("end", Vector(10, 0, 30))), Disc(5));
            (list, rail) = (list with { Suppressed = off == "sections" }, rail with { Suppressed = off == "rail" });
            var sweep = Swept(path, first, ("sections", Ref(list)), ("rail", Ref(rail)));
            var (_, found) = await Run(path, list, rail, first, sweep);
            Assert.IsType<OffValue>(found[sweep.Id]);
        }

        // A section suppressed in its list is left out of it.
        var two = Listed(Disc(1) with { Suppressed = true }, Disc(2));
        var made = await Made(Cone(30, 5, 2), path, disc, two, Swept(path, disc, ("sections", Ref(two))));
        Assert.StartsWith("2, at", made.Figures.Single(f => f.Name == "Sections").Text(Settings.Default), StringComparison.Ordinal);
    }

    // Up, round a bend of 20 mm, across, round one of 60 mm, and up.
    private static Node Winding() => Sketch("""
        line up (0, 0) (0, 20)
        arc tight (20, 20) (20, 40) (0, 20)
        line across (20, 40) (40, 40)
        arc wide (40, 100) (40, 40) (100, 100)
        line on (100, 100) (100, 120)
        """);

    [Fact]
    public async Task The_bend_nearest_to_folding_is_said_to_be_judged_by_the_largest_section()
    {
        // The solid reaches no more than 6.4 mm there, as the sweep is still small: never said to be what the profile does.
        var (path, first, list) = (Winding(), Rect(4, 4), Listed(Rect(36, 36)));
        var made = await Made(double.NaN, path, first, list, Swept(path, first, ("sections", Ref(list))));
        Assert.Equal("by its largest section: the path's radius there is 20 mm, and that section would reach 18 mm towards the inside",
            made.Figures.Single(f => f.Name == LoftFound.NearestToFolding).Text(Settings.Default));
    }

    [Fact]
    public async Task Made_a_stretch_at_a_time_it_says_what_all_of_them_did_and_not_the_first_alone()
    {
        // Kerf refuses it whole, as 60 mm couldn't go round the first bend, where it is far smaller; each stretch it makes.
        var (path, first, list) = (Winding(), Rect(4, 4), Listed(Rect(8, 8), Rect(60, 60)));
        var made = await Made(double.NaN, path, first, list, Swept(path, first, ("sections", Ref(list))));
        Assert.Equal("by the larger of the sections either side: the path's radius there is 60 mm, and that section would reach 30 mm towards the inside",
            made.Figures.Single(f => f.Name == LoftFound.NearestToFolding).Text(Settings.Default));
        Assert.Equal("none about the path", made.Figures.Single(f => f.Name == "Turn").Text(Settings.Default));
    }

    [Fact]
    public async Task The_guides_duct_and_twisted_bar_are_made_as_it_says()
    {
        var (square, bend, round) = (Rect(20, 20), Sketch("""
            arc round (0, 40) (0, 0) (40, 40)
            fix round.start
            fix round.end
            fix round.center
            """), Listed(Disc(8)));
        var duct = await Made(double.NaN, square, bend, round, Swept(bend, square, ("sections", Ref(round))));
        Assert.Empty(duct.Warnings);
        var ends = duct.Part.Faces().Where(f => f.GeometryKind == GeometryKind.Plane).Select(f => f.Area).Order().ToList();
        Assert.Contains(ends, a => Math.Abs(a - 400) < 1e-6);
        Assert.Contains(ends, a => Math.Abs(a - Math.PI * 64) < 1e-6);

        var (bar, path) = (Rect(12, 6), Straight(60));
        var rail = Node("curve.helix", ("pitch", Mm(240)), ("height", Mm(60)), ("diameter", Mm(30)));
        var twisted = await Made(72 * 60, bar, path, rail, Swept(path, bar, ("rail", Ref(rail))));
        Assert.Empty(twisted.Warnings);
        Assert.Equal("as much as 90° about the path", twisted.Figures.Single(f => f.Name == "Turn").Text(Settings.Default));
    }

    [Fact]
    public async Task A_sweep_with_neither_exports_as_it_always_did()
    {
        var (path, bar) = (Straight(), Rect(6, 4));
        var graph = Linked(path, bar, Swept(path, bar));
        Assert.DoesNotContain("Sweeping", CSharpExport.Export(graph), StringComparison.Ordinal);
        await Made(24 * 30, path, bar, Swept(path, bar));
    }
}
