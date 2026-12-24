using System.Globalization;
using System.Text;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Check fit after its first review (24 November 2026): each case the reviewer found said right when it was wrong, now
/// said truly. Far from the origin the boxes never clear a pair closer than the least gap; a bolt of another size of the
/// same pitch is no thread's fit; a bolt's head over its plate is measured though its thread fits; a clamp round a plate
/// with a trap is no nut in it; an open mesh never says another isn't inside it; a gap of exactly the least gap is never
/// closer (and, from Kerf 0.10.0-offline.7, borderline, as Kerf proves a distance to a thousandth of it),
/// one just under it shows it is under; a tiny volume never reads nought; hiding one of two copies keeps the other; a
/// mesh in a list beside solids is checked against them; past the bound, one warning.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(42, "Bolts of other sizes in tapped holes, each threaded and checked: up to 42 s a case, 70 s in all, on a loaded machine (27 November 2026).")]
public sealed class FitCheckReviewTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Choice(string key) => new(new ChoiceValue(key));

    private static Node Op(string id, string name, params (string, Argument)[] args) => Node.Create(id, Registry.Default.Find(id)!.Version, args).WithName(name);

    private static Node Box(double x, double y, double z, string name) => Op("part.box", name, ("length", Mm(x)), ("width", Mm(y)), ("height", Mm(z)));

    private static Node Cyl(double d, double h, string name) => Op("part.cylinder", name, ("diameter", Mm(d)), ("height", Mm(h)));

    private static Node Moved(Node shape, double x, double y, double z, string name) => Op("op.move", name, ("shape", new NodeReference(shape.Id)), ("by", Literals.Vector(x, y, z)));

    private static Node Cut(Node target, Node tool, string name) => Op("op.cut", name, ("target", new NodeReference(target.Id)), ("tool", new NodeReference(tool.Id)));

    private static Node Join(Node target, Node tool, string name) => Op("op.join", name, ("target", new NodeReference(target.Id)), ("tool", new NodeReference(tool.Id)));

    private static Node List(params Node[] items) => Op(Flow.List, "parts").WithBlocks(Block.Of("items", items));

    private static async Task<AppState> Worked(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    private async Task<FitReport> Check(Graph graph, double gap = 0.2)
    {
        var report = FitChecks.Run(await Worked(graph), gap, cancellationToken: Token);
        output.WriteLine(FitChecks.Text(report, id => id.Value));
        return report;
    }

    [Theory]
    [InlineData(100000.0039, 100010.2)]
    [InlineData(1000000.03, 1000010.22)]
    public async Task Far_from_the_origin_a_gap_under_the_least_gap_is_never_cleared_by_the_boxes(double first, double second)
    {
        // A true gap of 0.1961 mm and 0.19 mm, 100 m and 1 km out: a float's box lost them, and said "clear".
        var a = Box(10, 10, 10, "a");
        var b = Box(10, 10, 10, "b");
        var report = await Check(Graph.Of(a, b, List(Moved(a, first + 5, 0, 0, "a_far"), Moved(b, second + 5, 0, 0, "b_far"))));
        Assert.Equal(0, report.Clear);
        Assert.Equal(FitKind.TooClose, Assert.Single(report.Pairs).Kind);
    }

    // A plate 10 thick tapped through with one size, and a bolt threaded with another on its axis.
    private static Graph Tapped(string holeSize, string boltSize, double rodDiameter)
    {
        var plate = Box(20, 20, 10, "plate");
        var hole = Op("op.hole", "tapped", ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)), ("kind", Choice("threaded")), ("thread", Choice(holeSize)));
        var rod = Cyl(rodDiameter, 20, "rod");
        var lowered = Moved(rod, 0, 0, -5, "lowered");
        var face = new Selector(Selects.Faces, new NodeReference(lowered.Id), SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null);
        var bolt = Op("op.thread", "bolt", ("face", face), ("thread", Choice(boltSize)), ("chamfer", new Literal(new BooleanValue(false))));
        return Graph.Of(plate, rod, lowered, List(hole, bolt)).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, holeSize)!)
            .WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, boltSize)!);
    }

    [Theory]
    [InlineData("M8x1", "M6", 6)]
    [InlineData("M5x0.5", "M3", 3)]
    public async Task A_bolt_of_another_size_of_the_same_pitch_is_never_its_threads_fit(string hole, string bolt, double rod)
    {
        // An M6 (pitch 1) in an M8 × 1 hole, an M3 (0.5) in an M5 × 0.5: one pitch, one helix, but no fit of theirs.
        var pair = Assert.Single((await Check(Tapped(hole, bolt, rod))).Pairs);
        Assert.NotEqual("swarf.fit-thread", pair.Code);
        Assert.Equal(FitKind.Apart, pair.Kind);
    }

    [Fact]
    public async Task A_bolts_head_0_15_off_its_plate_is_warned_though_its_thread_fits()
    {
        // An M5 bolt in step with its hole, a Ø9 head joined on whose underside is 0.15 mm above the plate's top: only the
        // thread is the allowance's; the head is measured against the least gap.
        var plate = Box(20, 20, 10, "plate");
        var hole = Op("op.hole", "tapped", ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)), ("kind", Choice("threaded")), ("thread", Choice("M5")));
        var rod = Cyl(5, 20, "rod");
        var lowered = Moved(rod, 0, 0, -5, "lowered");
        var face = new Selector(Selects.Faces, new NodeReference(lowered.Id), SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null);
        var threaded = Op("op.thread", "threaded", ("face", face), ("thread", Choice("M5")), ("chamfer", new Literal(new BooleanValue(false))));
        var head = Cyl(9, 4, "head");
        var headUp = Moved(head, 0, 0, 10.15, "head_up");
        var bolt = Join(threaded, headUp, "bolt");
        var graph = Graph.Of(plate, rod, lowered, threaded, head, headUp, List(hole, bolt)).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, "M5")!);
        var pair = Assert.Single((await Check(graph)).Pairs);
        Assert.Equal(FitKind.TooClose, pair.Kind);
        Assert.Equal(0.15, pair.Distance!.Value, 6);
        Assert.Contains("are 0.15 mm apart at the nearest outside their threads (though their M5 threads go together", pair.Message);
    }

    [Fact]
    public async Task A_reduced_shank_above_a_short_thread_is_warned_and_the_flanks_figure_is_the_flanks()
    {
        // An M5 thread engaging at the bottom of the hole, then a plain Ø4.2 shank up through it: the shank is 0.067 mm off
        // the hole's crests, which isn't the thread's fit, and warned; the flanks are still 0.1 mm apart, and said so (the
        // second review: the pair's 0.067 was quoted as the flanks').
        var plate = Box(20, 20, 10, "plate");
        var hole = Op("op.hole", "tapped", ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)), ("kind", Choice("threaded")), ("thread", Choice("M5")));
        var rod = Cyl(5, 9, "rod");
        var down = Moved(rod, 0, 0, -5, "down");
        var face = new Selector(Selects.Faces, new NodeReference(down.Id), SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null);
        var threaded = Op("op.thread", "threaded", ("face", face), ("thread", Choice("M5")), ("chamfer", new Literal(new BooleanValue(false))));
        var shank = Cyl(4.2, 11, "shank");
        var up = Moved(shank, 0, 0, 4, "shank_up");
        var bolt = Join(threaded, up, "bolt");
        var graph = Graph.Of(plate, rod, down, threaded, shank, up, List(hole, bolt)).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, "M5")!);
        var pair = Assert.Single((await Check(graph)).Pairs);
        // From Kerf 0.10.0-offline.9 the shank's distance to the hole's crests is proved (its decision 11401: a coaxial
        // cylinder against a thread's helicoids is one of the screw's strips), so the pair is too close, plainly. Offline.7
        // and .8 proved no least there (the crests were searched only so far), and the pair was not checked, "whether they
        // touch isn't known", though closer than the least gap either way.
        Assert.Equal(FitKind.TooClose, pair.Kind);
        Assert.Equal("swarf.fit-too-close", pair.Code);
        Assert.InRange(pair.Distance!.Value, 0.06, 0.07);
        Assert.Contains("are 0.067 mm apart at the nearest outside their threads (though their M5 threads go together, 0.0999 mm apart on their flanks at the nearest: " +
                        "the fit their allowances leave (0.4 mm on the diameter between them)): closer than the 0.2 mm you want between parts", pair.Message);
        Assert.DoesNotContain("isn't known", pair.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_clamp_round_a_plate_with_a_nut_trap_is_measured_as_any_pair()
    {
        // A plate 40 × 20 × 8 with an M3 trap from its top; a C-shaped clamp round it, 0.05 mm off its top and bottom, whose
        // box's middle lies in the trap's pocket: no nut, so warned at 0.05 mm.
        var plate = Box(40, 20, 8, "plate");
        var trap = Op("op.hole", "trap", ("at", Literals.Vector(0, 0, 8)), ("target", new NodeReference(plate.Id)), ("kind", Choice("nut")), ("nut", Choice("M3")));
        var outer = Box(50, 20, 23.5, "outer");
        var outerAt = Moved(outer, 0, 0, -5.05, "outer_at");
        var slot = Box(52, 30, 8.1, "slot");
        var slotAt = Moved(slot, -4, 0, -0.05, "slot_at");
        var clamp = Cut(outerAt, slotAt, "clamp");
        var graph = Graph.Of(plate, outer, outerAt, slot, slotAt, List(trap, clamp)).WithRow(TableKind.Nuts, TableLibrary.Swarf.Row(TableKind.Nuts, "M3")!);
        var pair = Assert.Single((await Check(graph)).Pairs);
        Assert.Equal(FitKind.TooClose, pair.Kind);
        Assert.Equal(0.05, pair.Distance!.Value, 6);
    }

    // An ASCII STL of a cube, size s, centred at (cx, 0, s/2), less its last triangle where open.
    private static byte[] Stl(double s, double cx, bool open)
    {
        var h = s / 2;
        (double, double, double) P(int x, int y, int z) => (cx + (x == 0 ? -h : h), y == 0 ? -h : h, z == 0 ? 0 : s);
        var quads = new[]
        {
            new[] { P(0, 0, 0), P(0, 1, 0), P(1, 1, 0), P(1, 0, 0) }, new[] { P(0, 0, 1), P(1, 0, 1), P(1, 1, 1), P(0, 1, 1) },
            new[] { P(0, 0, 0), P(1, 0, 0), P(1, 0, 1), P(0, 0, 1) }, new[] { P(0, 1, 0), P(0, 1, 1), P(1, 1, 1), P(1, 1, 0) },
            new[] { P(0, 0, 0), P(0, 0, 1), P(0, 1, 1), P(0, 1, 0) }, new[] { P(1, 0, 0), P(1, 1, 0), P(1, 1, 1), P(1, 0, 1) },
        };
        var text = new StringBuilder("solid c\n");
        var tris = quads.SelectMany(q => new[] { (q[0], q[1], q[2]), (q[0], q[2], q[3]) }).ToList();
        if (open)
        {
            tris.RemoveAt(tris.Count - 1);
        }

        string V((double X, double Y, double Z) p) => string.Create(CultureInfo.InvariantCulture, $"vertex {p.X} {p.Y} {p.Z}\n");
        foreach (var (a, b, c) in tris)
        {
            text.Append("facet normal 0 0 0\nouter loop\n").Append(V(a)).Append(V(b)).Append(V(c)).Append("endloop\nendfacet\n");
        }

        return Encoding.ASCII.GetBytes(text.Append("endsolid c\n").ToString());
    }

    // A 3MF of cube bodies, each (size, z of its bottom, open), centred on the Z axis.
    private static byte[] ThreeMf(params (double Size, double Bottom, bool Open)[] cubes)
    {
        var model = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<model unit=\"millimeter\" xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\"><resources>");
        for (var k = 0; k < cubes.Length; k++)
        {
            var (s, z0, open) = cubes[k];
            var h = s / 2;
            model.Append(CultureInfo.InvariantCulture, $"<object id=\"{k + 1}\" type=\"model\" name=\"cube{k}\"><mesh><vertices>");
            for (var i = 0; i < 8; i++)
            {
                model.Append(CultureInfo.InvariantCulture, $"<vertex x=\"{((i & 1) == 0 ? -h : h)}\" y=\"{((i & 2) == 0 ? -h : h)}\" z=\"{((i & 4) == 0 ? z0 : z0 + s)}\"/>");
            }

            model.Append("</vertices><triangles>");
            int[][] faces = [[0, 2, 3, 1], [4, 5, 7, 6], [0, 1, 5, 4], [2, 6, 7, 3], [0, 4, 6, 2], [1, 3, 7, 5]];
            var tris = faces.SelectMany(q => new[] { (q[0], q[1], q[2]), (q[0], q[2], q[3]) }).ToList();
            if (open)
            {
                tris.RemoveAt(tris.Count - 1);
            }

            foreach (var (a, b, c) in tris)
            {
                model.Append(CultureInfo.InvariantCulture, $"<triangle v1=\"{a}\" v2=\"{b}\" v3=\"{c}\"/>");
            }

            model.Append("</triangles></mesh></object>");
        }

        model.Append("</resources><build>");
        for (var k = 0; k < cubes.Length; k++)
        {
            model.Append(CultureInfo.InvariantCulture, $"<item objectid=\"{k + 1}\"/>");
        }

        model.Append("</build></model>");
        using var stream = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            using var w = new StreamWriter(zip.CreateEntry("3D/3dmodel.model").Open());
            w.Write(model.ToString());
        }

        return stream.ToArray();
    }

    private static Node Imported(string file, byte[] bytes, string name) =>
        Node.Create(BuiltIn.ImportMeshId, 1, [("file", new Literal(Core.Imports.ImportFiles.Embedded(file, bytes)))]).WithName(name);

    [Fact]
    public async Task A_cube_wholly_inside_an_open_mesh_body_is_never_said_apart()
    {
        // A 3MF of a 20 mm cube with a triangle missing, and a 4 mm cube in its middle: whether it is inside can't be told.
        var report = await Check(Graph.Of(Imported("pair.3mf", ThreeMf((20, 0, true), (4, 8, false)), "pair")));
        var pair = Assert.Single(report.Pairs);
        Assert.Equal(FitKind.Unchecked, pair.Kind);
        Assert.Equal("swarf.fit-mesh-open", pair.Code);
        Assert.Contains("isn't closed", pair.Message);
        Assert.DoesNotContain("nothing overlaps", report.Counted);

        // Closed, the same is wholly inside.
        Assert.Equal(FitKind.Overlap, Assert.Single((await Check(Graph.Of(Imported("pair.3mf", ThreeMf((20, 0, false), (4, 8, false)), "pair")))).Pairs).Kind);
    }

    [Fact]
    public async Task A_mesh_in_a_list_beside_solids_is_checked_against_them_never_left_out_quietly()
    {
        // The view and an export show a mesh among a list's solids, so Check fit measures it against them on its triangles:
        // the cubes inside the closed shell overlap it.
        var report = await Check(Graph.Of(List(Imported("shell.stl", Stl(20, 0, open: false), "shell"), Box(4, 4, 4, "inner"), Box(4, 4, 4, "other"))));
        Assert.Equal(3, report.Bodies.Count);
        Assert.Single(report.Bodies, b => b.Mesh && b.Name == "shell");
        Assert.Empty(report.Unchecked);
        Assert.Contains(report.Pairs, p => p.Kind == FitKind.Overlap && report.Bodies[p.A].Name == "shell");
        Assert.DoesNotContain("nothing overlaps", report.Counted);
    }

    [Theory]
    [InlineData(0, 10.2)]
    [InlineData(3, 13.2)]
    public async Task A_gap_of_exactly_the_least_gap_is_quiet_as_Kerf_proves_it_never_closer(double first, double second)
    {
        // Kerf reads these 0.1999999999999993 mm: not closer than the least gap by its figure. Kerf 0.10.0-offline.8 proves
        // it to within 1e-7 (its decision 11305: two planes, in closed form; offline.7 proved only a thousandth, 0.0002, and
        // the pair was borderline), inside the millionth at which a gap is at the line (FitChecks.AtTheGap): quiet.
        var a = Box(10, 10, 10, "a");
        var b = Box(10, 10, 10, "b");
        var pair = Assert.Single((await Check(Graph.Of(a, b, List(Moved(a, first, 0, 0, "a_at"), Moved(b, second, 0, 0, "b_at"))))).Pairs);
        Assert.Equal(FitKind.Apart, pair.Kind);
        Assert.Equal("swarf.fit-gap", pair.Code);
        Assert.Equal("A_at and b_at are 0.2 mm apart at the nearest.", pair.Message);

        // A ten-thousandth under it is closer, proved, and said with the places that show it.
        var under = Assert.Single((await Check(Graph.Of(a, b, List(Moved(a, first, 0, 0, "a_at"), Moved(b, second - 0.0001, 0, 0, "b_at"))))).Pairs);
        Assert.Equal(FitKind.TooClose, under.Kind);
        Assert.Contains("are 0.1999 mm apart at the nearest: closer than the 0.2 mm", under.Message);

        // 0.0003 further, clear of the allowance, its boxes clear it before Kerf is asked.
        var clear = await Check(Graph.Of(a, b, List(Moved(a, first, 0, 0, "a_at"), Moved(b, second + 0.0003, 0, 0, "b_at"))));
        Assert.Empty(clear.Pairs);
        Assert.Equal(1, clear.Clear);
    }

    [Fact]
    public async Task A_gap_just_under_the_least_gap_shows_it_is_under()
    {
        var b = Box(10, 10, 10, "b");
        var pair = Assert.Single((await Check(Graph.Of(b, List(Box(10, 10, 10, "a"), Moved(b, 10.1999, 0, 0, "b_at"))))).Pairs);
        Assert.Equal(FitKind.TooClose, pair.Kind);
        Assert.Contains("are 0.1999 mm apart at the nearest: closer than the 0.2 mm", pair.Message);
    }

    [Fact]
    public async Task A_tiny_volume_never_reads_nought()
    {
        // Two cubes sharing 0.004 × 0.0004 × 10 = 1.6e-5 mm³ along an edge.
        var b = Box(10, 10, 10, "b");
        var pair = Assert.Single((await Check(Graph.Of(b, List(Box(10, 10, 10, "a"), Moved(b, 10 - 0.004, 10 - 0.0004, 0, "b_at"))))).Pairs);
        Assert.Equal(FitKind.Overlap, pair.Kind);
        Assert.Contains("0.000016 mm³ shared", pair.Message);
        Assert.Equal("0.000016", InWords.Plain(FitChecks.Mm(1.6e-5)));
        Assert.Equal("0.0042", InWords.Plain(FitChecks.Mm(0.0042)));
    }

    [Fact]
    public async Task Hiding_one_of_two_copies_in_one_place_leaves_the_other_checked()
    {
        var a = Box(10, 10, 10, "a");
        var c = Box(10, 10, 10, "c");
        var s = await Worked(Graph.Of(a, c, List(Moved(a, 0, 0, 0, "first"), Moved(a, 0, 0, 0, "second"), Moved(c, 30, 0, 0, "third"))));
        var bodies = Bodies.Of(s, Shown.For(s)).Bodies;
        var report = FitChecks.Run(s with { View = s.View with { HiddenBodies = [bodies[1].Key] } }, 0.2, cancellationToken: Token);
        Assert.Equal(["first", "third"], report.Bodies.Select(b => b.Name));
        Assert.Contains(report.Unchecked, l => l.Code == "swarf.fit-left-out" && l.Said.StartsWith("1 body hidden in the view", StringComparison.Ordinal));
        Assert.Contains("(swarf.fit-left-out)", FitChecks.Text(report, id => id.Value));
    }

    [Fact]
    public async Task Past_the_bound_two_hundred_cubes_get_one_warning_with_its_own_code()
    {
        var outside = new List<Node>();
        var items = new List<Node>();
        for (var i = 0; i < 200; i++)
        {
            var cube = Box(1, 1, 1, $"cube{i}");
            outside.Add(cube);
            items.Add(Moved(cube, i, 0, 0, $"at{i}"));
        }

        var report = await Check(Graph.Of([.. outside, List([.. items])]));
        Assert.True(report.Stopped > 0);
        Assert.DoesNotContain(report.Pairs, p => p.Code == "swarf.fit-limit");
        var line = Assert.Single(report.Unchecked, l => l.Code == "swarf.fit-limit");
        Assert.Contains($"{report.Stopped} pairs weren't checked (", line.Said);
        Assert.Contains("more)", line.Said);
        Assert.Contains("not checked", report.Counted);
        Assert.DoesNotContain("nothing overlaps", report.Counted);
        var text = FitChecks.Text(report, id => id.Value);
        Assert.Contains("only their pairs are checked. (swarf.fit-limit)", text);
        Assert.DoesNotContain("(swarf.fit-unchecked)", text);
    }
}
