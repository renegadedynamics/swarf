using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A threaded hole and a pocket for a heat-set insert, as kinds of the Hole (proposed, 22 November 2026): cut at every
/// way a Hole is placed (a sketch's points, a point, a list, a sketch's pattern of points), their volumes checked against
/// Pappus worked by hand, every limit an error or a warning with its code, and exported as code that gives the graph's
/// result.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(14, "Threaded holes placed every way, each exported and run: over a minute in all (26 December 2026).")]
public sealed class ThreadedHoleTests
{
    private static Node Sketch(string drawing) => Core.Sketching.SketchNodes.Create(drawing);

    private const string TwoPoints = "point a (-10, 0)\npoint b (10, 0)\nfix a\nfix b";

    /// <summary>A graph whose document holds every row of Swarf's tables.</summary>
    private static Graph Tabled(Graph graph) => graph with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() };

    private static async Task<Value> Last(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        return results[graph.Nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    /// <summary>A plate centred on the origin, points on its top face, and a threaded hole there.</summary>
    private static Graph Drilled(double thick, string drawing, params (string, Argument)[] hole)
    {
        var plate = Box(40, 20, thick);
        var points = Sketch(drawing);
        var placed = Node("sketch.place", ("sketch", Up), ("plane", TopOf("select.faces", Ref(plate))));
        return Tabled(Linked(plate, points, placed, Node("op.hole", [("at", Up), ("target", Ref(plate)), ("kind", Choice("threaded")), .. hole])));
    }

    // The volume a threaded hole takes from a slab L thick, through, with no lead-in: its cross-section over one pitch is
    // the form from the axis out (the polygon of the form's side closed at r = 0), so Pappus gives 2π times its first
    // moment a pitch, and L / P pitches. M5 with 0.2: major 5.2, minor 5 − 1.082532 × 0.8 + 0.2 = 4.333975.
    private static double Removed(double major, double pitch, double allowance, double length)
    {
        var side = Threads.Side((major + allowance) / 2, (Threads.MinorOf(major, pitch) + allowance) / 2, pitch);
        var polygon = new List<(double R, double Z)> { (0, -pitch / 2) };
        polygon.AddRange(side);
        polygon.Add((0, pitch / 2));
        return 2 * Math.PI * Threads.FirstMoment(polygon) * length / pitch;
    }

    [Fact]
    public async Task An_M5_threaded_hole_through_a_plate_takes_the_volume_of_its_form()
    {
        var graph = Drilled(5, TwoPoints, ("thread", Choice("M5")), ("lead-in", new Literal(new BooleanValue(false))));
        var result = await Last(graph);
        var part = PartOf(result);
        Assert.Empty(((PartValue)result).Warnings);
        // With no lead-in the mouth is opened to a hair over the major radius (2.6 + 0.005) for P / 16 = 0.05 mm: that
        // cylinder less what the form already takes of it (Pappus over 0.05 mm); and so at the far face, through.
        var mouth = Math.PI * 2.605 * 2.605 * 0.05 - Removed(5, 0.8, 0.2, 0.05);
        Assert.Equal(40 * 20 * 5 - 2 * (Removed(5, 0.8, 0.2, 5) + 2 * mouth), part.Volume, 4);
        Assert.Single(part.Solids());
    }

    [Fact]
    public async Task A_threaded_hole_needs_no_screw_row_and_names_only_its_thread()
    {
        // The document holds the thread table alone: no screw row is read, so none is missing.
        var graph = Drilled(5, TwoPoints, ("thread", Choice("M4"))) with
        {
            Tables = TableLibrary.Swarf.Shipped.Where(t => t.Kind == TableKind.Threads).ToSchematiqList(),
        };
        Assert.IsType<PartValue>(await Last(graph));
    }

    [Fact]
    public async Task A_thread_size_the_document_hasnt_is_its_error()
    {
        var graph = Drilled(5, TwoPoints, ("thread", Choice("M5"))) with { Tables = SchematiqList.Empty<Table>() };
        var error = Assert.IsType<ErrorValue>(await Last(graph));
        Assert.Equal(BuiltIn.NoRow, error.Code);
        Assert.Contains("thread table", error.Message);
    }

    [Fact]
    public async Task A_blind_threaded_hole_leaves_the_plates_far_side_whole()
    {
        var graph = Drilled(10, TwoPoints, ("thread", Choice("M5")), ("extent", Choice("to-depth")), ("depth", Mm(8)));
        var part = PartOf(await Last(graph));
        // The bottom face is still one whole rectangle.
        var bottom = part.Faces().OrderBy(f => f.Center().Z).First();
        Assert.Equal(40 * 20, bottom.Area, 6);
        Assert.True(part.Volume < 40 * 20 * 10);
    }

    [Fact]
    public async Task A_thread_to_a_depth_stops_there_and_the_hole_goes_on_plain()
    {
        var whole = PartOf(await Last(Drilled(10, TwoPoints, ("thread", Choice("M5")), ("extent", Choice("to-depth")), ("depth", Mm(8)), ("lead-in", new Literal(new BooleanValue(false))))));
        var part = PartOf(await Last(Drilled(10, TwoPoints, ("thread", Choice("M5")), ("extent", Choice("to-depth")), ("depth", Mm(8)),
            ("thread-extent", Choice("to-depth")), ("thread-depth", Mm(4)), ("lead-in", new Literal(new BooleanValue(false))))));
        // Less is cut: below 4 mm the hole is the minor diameter, not the thread.
        Assert.True(part.Volume > whole.Volume + 1);
    }

    [Fact]
    public async Task A_thread_deeper_than_its_hole_is_refused()
    {
        var error = Assert.IsType<ErrorValue>(await Last(Drilled(10, TwoPoints, ("thread", Choice("M5")), ("extent", Choice("to-depth")), ("depth", Mm(6)),
            ("thread-extent", Choice("to-depth")), ("thread-depth", Mm(8)))));
        Assert.Equal("swarf.thread-length", error.Code);
        Assert.Contains("at most 4.8 mm", error.Try);
    }

    [Fact]
    public async Task A_thread_of_fewer_than_three_turns_is_refused()
    {
        var error = Assert.IsType<ErrorValue>(await Last(Drilled(10, TwoPoints, ("thread", Choice("M5")), ("thread-extent", Choice("to-depth")), ("thread-depth", Mm(2)))));
        Assert.Equal("swarf.thread-length", error.Code);
        Assert.Contains("2.4 mm", error.Try);
    }

    [Fact]
    public async Task An_allowance_that_takes_the_thread_away_is_refused_and_one_that_takes_half_is_warned()
    {
        // M5's thread: major and minor differ by 1.082532 × 0.8 = 0.866 mm.
        var error = Assert.IsType<ErrorValue>(await Last(Drilled(5, TwoPoints, ("thread", Choice("M5")), ("allowance", Mm(0.9)))));
        Assert.Equal("swarf.thread-allowance", error.Code);
        var warned = Assert.IsType<PartValue>(await Last(Drilled(5, TwoPoints, ("thread", Choice("M5")), ("allowance", Mm(0.5)))));
        Assert.Contains(warned.Warnings, w => w.Code == "swarf.thread-shallow");
    }

    [Fact]
    public async Task A_thread_near_the_plates_side_warns_of_its_wall()
    {
        // At x = 17.5 an M5 thread (major 5.2) ends 2.5 − 2.6 short of the plate's side at x = 20: no wall at all.
        var warned = Assert.IsType<PartValue>(await Last(Drilled(5, "point a (17, 0)\nfix a", ("thread", Choice("M5")))));
        Assert.Contains(warned.Warnings, w => w.Code == "swarf.thread-wall");
    }

    [Fact]
    public async Task A_narrow_slot_beside_a_thread_is_its_thin_wall_however_narrow()
    {
        // A slot 0.4 mm wide, its end 0.4 mm from an M5 thread's major radius (2.6): between two of 16 probes, it was missed.
        var plate = Box(40, 20, 5);
        var slot = Node("part.box", ("length", Mm(5)), ("width", Mm(0.4)), ("height", Mm(10)), ("align", Choice("centre")));
        var placed = Node("op.move", ("shape", Ref(slot)), ("by", Vector(3 + 2.5, 0, 0)));
        var slotted = Node("op.cut", ("target", Ref(plate)), ("tool", Ref(placed)));
        var tapped = Node("op.hole", ("at", Vector(0, 0, 2.5)), ("target", Ref(slotted)), ("kind", Choice("threaded")), ("thread", Choice("M5")));
        var warned = Assert.IsType<PartValue>(await Last(Tabled(Linked(plate, slot, placed, slotted, tapped))));
        Assert.Contains(warned.Warnings, w => w.Code == "swarf.thread-wall");
    }

    // The review of kerf/offline-7: a wall at or just past the least wall (1 mm beyond M5's major radius of 2.6) is within
    // Kerf's allowance of it (a thousandth of 3.6 mm), so which side it is isn't proved. The wall check only warns, so such a
    // wall is never the hole refused (each built in offline.6 and failed in offline.7's first round), and never said to be
    // thin as fact: only a wall Kerf proves under 1 mm is. Where the face is a plane or a cylinder along the axis, its
    // surface's own distance from the axis settles it exactly, so a wall of 1 mm or more is quiet; elsewhere it would be
    // said to be what it may be, with Kerf's figure (MayBeThin, below, and DistanceProofTests' Figures).
    private const string Thin = "The part leaves less than 1 mm round the thread of hole 1";

    private const string MayBeThin = "The part may leave less than 1 mm round the thread of hole 1: Kerf measured the wall as ";

    [Fact]
    public void A_wall_Kerf_cant_settle_is_said_as_what_it_may_be_with_Kerfs_figure()
    {
        // The words a wall gets where neither Kerf nor its surface settles it: 3.6 found, proved to within 0.0036, the major
        // radius 2.6 taken off.
        var wall = new Checks.Apart(3.6, 3.6 - 0.0036, true, 0.0036);
        Assert.Equal("Kerf measured the wall as 1 mm, proved only to within 0.0036 mm", InWords.Plain(wall.Figures("the wall", 2.6)));
        Assert.StartsWith("The part may leave less than 1 mm", MayBeThin, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(16.4, null)] // wall 1, the least wall exactly: the plate's side, a plane, 3.6 from the axis
    [InlineData(16.402, Thin)] // wall 0.998, proved thin
    [InlineData(16.99, Thin)] // wall 0.41
    [InlineData(16.0, null)] // wall 1.4, proved thick enough
    public async Task A_thread_by_the_plates_side_at_about_the_least_wall_says_what_Kerf_proves_never_refuses(double x, string? said)
    {
        var made = Assert.IsType<PartValue>(await Last(Drilled(5, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"point a ({x}, 0)\nfix a"), ("thread", Choice("M5")))));
        Wall(made, said);
    }

    [Theory]
    [InlineData(7.2, null)] // wall 1: the boss's side, a cylinder on the axis, 3.6 from it
    [InlineData(7.204, null)] // within Kerf's allowance of the least wall, settled by the cylinder's radius
    [InlineData(7.207, null)]
    [InlineData(7.0, Thin)] // wall 0.9
    [InlineData(7.3, null)] // wall 1.05
    [InlineData(8.0, null)] // wall 1.4
    public async Task A_thread_down_a_boss_at_about_the_least_wall_says_what_Kerf_proves_never_refuses(double diameter, string? said)
    {
        var boss = Node("part.cylinder", ("diameter", Mm(diameter)), ("height", Mm(10)));
        var tapped = Node("op.hole", ("at", Vector(0, 0, 10)), ("target", Ref(boss)), ("kind", Choice("threaded")), ("thread", Choice("M5")));
        Wall(Assert.IsType<PartValue>(await Last(Tabled(Linked(boss, tapped)))), said);
    }

    // The wall's warning, as it begins, or none.
    private static void Wall(PartValue made, string? said)
    {
        var walls = made.Warnings.Where(w => w.Code == "swarf.thread-wall").ToList();
        if (said is null)
        {
            Assert.Empty(walls);
            return;
        }

        Assert.StartsWith(said, Assert.Single(walls).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_blind_thread_deeper_than_its_part_isnt_said_to_have_a_thin_wall()
    {
        // An M5 hole 9 deep in a 6 mm plate, the plate 40 × 20: the wall is 7 mm, and the hole simply goes through, as a
        // plain Hole deeper than its part does, saying nothing.
        var warned = Assert.IsType<PartValue>(await Last(Drilled(6, "point a (0, 0)\nfix a", ("thread", Choice("M5")), ("extent", Choice("to-depth")), ("depth", Mm(9)))));
        Assert.DoesNotContain(warned.Warnings, w => w.Code == "swarf.thread-wall");
    }

    [Fact]
    public async Task A_bolts_face_too_narrow_says_the_rule_with_its_figures()
    {
        // M10 with 0.2: root 8.376202 − 0.2 = 8.1762, and a quarter of the 1.5 pitch, 0.375: 8.5512 at least.
        var plate = Box(30, 30, 10);
        var rod = Node("part.cylinder", ("diameter", Mm(8.5)), ("height", Mm(20)));
        var face = Select("select.faces", Ref(rod), ".Where(GeomType.Cylinder)");
        var error = Assert.IsType<ErrorValue>(await Last(Tabled(Linked(plate, rod, Node("op.thread", ("face", face), ("thread", Choice("M10")))))));
        Assert.Equal("swarf.thread-face", error.Code);
        Assert.Contains("8.1762 mm across with its allowance, and a quarter of its pitch, 0.375 mm", error.Message);
        Assert.Contains("(8.5512 mm)", error.Message);
    }

    [Fact]
    public async Task An_allowance_near_a_fine_pitchs_limit_is_cut_and_the_advice_is_true()
    {
        // M3×0.35: major and minor differ by 1.082532 × 0.35 = 0.3789. At 0.36 it is cut (and warned shallow); at 0.38 refused,
        // with the true limit, and 0.2 not offered, as it is more than half.
        var cut = Assert.IsType<PartValue>(await Last(Drilled(5, "point a (0, 0)\nfix a", ("thread", Choice("M3x0.35")), ("allowance", Mm(0.36)))));
        Assert.Contains(cut.Warnings, w => w.Code == "swarf.thread-shallow");
        var refused = Assert.IsType<ErrorValue>(await Last(Drilled(5, "point a (0, 0)\nfix a", ("thread", Choice("M3x0.35")), ("allowance", Mm(0.38)))));
        Assert.Equal("swarf.thread-allowance", refused.Code);
        Assert.Contains("less than 0.3789 mm", refused.Try);
        Assert.Contains("0.18 mm or less", refused.Try);
        Assert.Contains("0.2 mm is too much here", refused.Try);
    }

    [Fact]
    public async Task A_pitch_too_fine_for_any_allowance_says_to_use_a_coarser_one()
    {
        // Custom 3 × 0.01: a thread 0.0054 mm deep, which no printer's allowance fits.
        var refused = Assert.IsType<ErrorValue>(await Last(Drilled(5, "point a (0, 0)\nfix a", ("thread", Choice("custom")), ("major", Mm(3)), ("pitch", Mm(0.01)))));
        Assert.Equal("swarf.thread-allowance", refused.Code);
        Assert.Contains("use a coarser pitch", refused.Try);
        Assert.DoesNotContain("0 mm or less", refused.Try);
    }

    [Fact]
    public async Task A_custom_thread_is_cut_from_the_figures_typed()
    {
        var custom = PartOf(await Last(Drilled(5, TwoPoints, ("thread", Choice("custom")), ("major", Mm(5)), ("pitch", Mm(0.8)), ("lead-in", new Literal(new BooleanValue(false))))));
        var row = PartOf(await Last(Drilled(5, TwoPoints, ("thread", Choice("M5")), ("lead-in", new Literal(new BooleanValue(false))))));
        Assert.Equal(row.Volume, custom.Volume, 6);
    }

    [Fact]
    public async Task A_point_and_a_list_of_points_each_take_a_threaded_hole()
    {
        var plate = Box(40, 20, 5);
        var one = Tabled(Linked(plate, Node("op.hole", ("at", Vector(0, 0, 2.5)), ("target", Ref(plate)), ("kind", Choice("threaded")), ("thread", Choice("M3")))));
        var single = PartOf(await Last(one));
        var list = Node("value.list").WithBlocks(Block.Of("items", Node("value.vector", ("x", Mm(-8)), ("z", Mm(2.5))), Node("value.vector", ("x", Mm(8)), ("z", Mm(2.5)))));
        var two = Tabled(Linked(plate, list, Node("op.hole", ("at", Ref(list)), ("target", Ref(plate)), ("kind", Choice("threaded")), ("thread", Choice("M3")))));
        var both = PartOf(await Last(two));
        Assert.Equal(40 * 20 * 5 - 2 * (40 * 20 * 5 - single.Volume), both.Volume, 4);
    }

    [Fact]
    public async Task A_threaded_hole_exports_as_code_that_gives_the_graphs_result()
    {
        var graph = Drilled(5, TwoPoints, ("thread", Choice("M5")));
        var expected = PartOf(await Last(graph));
        var code = CSharpExport.Export(graph);
        Assert.Contains("Threads.Tapped(", code);
        Assert.Contains("/* M5 */", code);
        Assert.Contains(CSharpExport.HelpersHeading, code);
        var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
        Assert.Equal(expected.Volume, part.Volume, 6);
    }

    [Fact]
    public async Task A_mirror_of_a_threaded_part_says_it_turns_the_threads_hand()
    {
        // A right-hand thread mirrored is left-hand: no ordinary screw goes into the copy, and the solid can't tell.
        var plate = Box(20, 20, 5);
        var hole = Node("op.hole", ("at", Vector(5, 0, 2.5)), ("target", Ref(plate)), ("kind", Choice("threaded")), ("thread", Choice("M3"))).Named("tapped");
        var mirrored = Node("op.mirror", ("shape", Ref(hole)), ("plane", PlaneOf("YZ", 10)));
        var result = Assert.IsType<PartValue>(await Last(Tabled(Linked(plate, hole, mirrored))));
        var said = Assert.Single(result.Warnings, w => w.Code == BuiltIn.MirrorThread);
        Assert.Contains("tapped", said.Message);
        // A mirror of a plain hole says nothing of threads.
        var plain = Node("op.hole", ("at", Vector(5, 0, 2.5)), ("target", Ref(plate)), ("size", Choice("M3")));
        var quiet = Assert.IsType<PartValue>(await Last(Tabled(Linked(plate, plain, Node("op.mirror", ("shape", Ref(plain)), ("plane", PlaneOf("YZ", 10)))))));
        Assert.DoesNotContain(quiet.Warnings, w => w.Code == BuiltIn.MirrorThread);
    }

    // A boss Ø10 × 8 with an M4 thread tapped down its middle, moved out to x = 20.
    private static (Node[] Nodes, Node Boss) TappedBoss()
    {
        var boss = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(8)));
        var tapped = Node("op.hole", ("at", Vector(0, 0, 8)), ("target", Ref(boss)), ("kind", Choice("threaded")), ("thread", Choice("M4")),
            ("extent", Choice("to-depth")), ("depth", Mm(6)));
        var moved = Node("op.move", ("shape", Ref(tapped)), ("by", Vector(20, 0, 0)));
        return ([boss, tapped, moved], moved);
    }

    [Fact]
    public async Task A_ring_of_tapped_bosses_about_an_axis_keeps_each_thread()
    {
        // Turned about Z, each copy is the boss turned, its thread right-handed still (a turn is no mirror): four of it.
        var (nodes, moved) = TappedBoss();
        var one = PartOf(await Last(Tabled(Linked(nodes))));
        var ring = Node("op.pattern-circle", ("shape", Ref(moved)), ("count", Plain(4)));
        var result = Assert.IsType<PartValue>(await Last(Tabled(Linked([.. nodes, ring]))));
        Assert.Equal(4 * one.Volume, result.Part.Volume, 3);
        Assert.Equal(4, result.Part.Solids().Count);
        Assert.DoesNotContain(result.Warnings, w => w.Code == BuiltIn.MirrorThread);
    }

    [Fact]
    public async Task Tapped_bosses_along_a_path_keep_each_thread()
    {
        var (nodes, moved) = TappedBoss();
        var one = PartOf(await Last(Tabled(Linked(nodes))));
        var path = Sketch("line a (20, 0) (20, 60)\nfix a");
        var along = Node("op.pattern-path", ("shape", Ref(moved)), ("path", Ref(path)), ("spacing-is", Choice("fit")), ("spacing", Mm(20)));
        var result = Assert.IsType<PartValue>(await Last(Tabled(Linked([.. nodes, path, along]))));
        Assert.Equal(result.Part.Solids().Count * one.Volume, result.Part.Volume, 3);
        Assert.True(result.Part.Solids().Count >= 3);
    }

    // ----- Pockets for heat-set inserts

    private static Graph Pocketed(double thick, string drawing, params (string, Argument)[] hole) => Pocketed(40, 20, thick, drawing, hole);

    private static Graph Pocketed(double length, double width, double thick, string drawing, params (string, Argument)[] hole)
    {
        var plate = Box(length, width, thick);
        var placed = Node("sketch.place", ("sketch", Up), ("plane", TopOf("select.faces", Ref(plate))));
        return Tabled(Linked(plate, Sketch(drawing), placed, Node("op.hole", [("at", Up), ("target", Ref(plate)), ("kind", Choice("insert")), .. hole])));
    }

    [Fact]
    public async Task An_M3_insert_pocket_is_its_rows_diameter_to_the_depth()
    {
        // Ø4.0 × 6.7, twice, in a 10 mm plate.
        var part = PartOf(await Last(Pocketed(10, TwoPoints, ("insert", Choice("M3")), ("extent", Choice("to-depth")), ("depth", Mm(6.7)))));
        Assert.Equal(40 * 20 * 10 - 2 * Math.PI * 2 * 2 * 6.7, part.Volume, 4);
    }

    [Fact]
    public async Task A_pocket_shallower_than_its_insert_and_one_near_the_side_warn()
    {
        var shallow = Assert.IsType<PartValue>(await Last(Pocketed(10, TwoPoints, ("insert", Choice("M3")), ("extent", Choice("to-depth")), ("depth", Mm(4)))));
        Assert.Contains(shallow.Warnings, w => w.Code == BuiltIn.InsertShallow);
        Assert.DoesNotContain(shallow.Warnings, w => w.Code == BuiltIn.InsertWall);
        // 3 mm from the side: the pocket's 2 mm radius and CNC Kitchen's 1.6 mm wall need 3.6.
        var near = Assert.IsType<PartValue>(await Last(Pocketed(10, "point a (17, 0)\nfix a", ("insert", Choice("M3")), ("extent", Choice("to-depth")), ("depth", Mm(6.7)))));
        Assert.Contains(near.Warnings, w => w.Code == BuiltIn.InsertWall);
    }

    /// <summary>One pocket at x, its centre that far from the side at x = 20 of the 40 mm plate (x = 40 of the 80 mm one).</summary>
    private static string OnePointAt(double x) => $"point a ({x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}, 0)\nfix a";

    [Theory]
    [MemberData(nameof(ThreadTableTests.CncKitchensInserts), MemberType = typeof(ThreadTableTests))]
    public async Task A_pocket_at_each_size_is_cnc_kitchens_hole_to_its_depth_and_says_nothing(string key, double length, double diameter, double wall)
    {
        // Two pockets of the row's diameter, blind to the insert's length and 1 mm, in a plate thick enough and wide enough
        // round them for the row's wall (80 × 40, as 40 × 20 is too narrow for M10's 6 mm): the volume of two cylinders
        // goes, and nothing is warned.
        var result = Assert.IsType<PartValue>(await Last(Pocketed(80, 40, 20, TwoPoints, ("insert", Choice(key)), ("extent", Choice("to-depth")), ("depth", Mm(length + 1)))));
        Assert.Empty(result.Warnings);
        Assert.Equal(80 * 40 * 20 - 2 * Math.PI * diameter * diameter / 4 * (length + 1), result.Part.Volume, 4);
        Assert.True(20 - diameter / 2 > wall, "The plate is too narrow for the row's wall.");
        Assert.True(20 - diameter > wall, "The two pockets are too close for the row's wall.");
    }

    [Theory]
    [MemberData(nameof(ThreadTableTests.CncKitchensInserts), MemberType = typeof(ThreadTableTests))]
    public async Task The_wall_warning_is_at_cnc_kitchens_least_wall(string key, double length, double diameter, double wall)
    {
        // The pocket moved towards the side until the part round it is a tenth of a millimetre either side of the row's
        // least wall: a tenth more says nothing, a tenth less warns, so the warning is at CNC Kitchen's W and not Swarf's own.
        var reach = diameter / 2 + wall;
        (string, Argument)[] pocket = [("insert", Choice(key)), ("extent", Choice("to-depth")), ("depth", Mm(length + 1))];
        var clear = Assert.IsType<PartValue>(await Last(Pocketed(80, 40, 20, OnePointAt(40 - reach - 0.1), pocket)));
        Assert.DoesNotContain(clear.Warnings, w => w.Code == BuiltIn.InsertWall);
        var thin = Assert.IsType<PartValue>(await Last(Pocketed(80, 40, 20, OnePointAt(40 - reach + 0.1), pocket)));
        Assert.Contains(thin.Warnings, w => w.Code == BuiltIn.InsertWall);
    }

    [Fact]
    public async Task A_document_saved_with_the_old_m3_row_keeps_its_wall()
    {
        // Before 24 November 2026 Swarf's M3 row asked for a 2 mm wall (half the hole, its own rule of thumb); CNC Kitchen's
        // asks for 1.6. A document reads only its own rows, so one saved with the old row still warns at 2 mm, and the
        // new figure reaches it only by an edit to the row: a pocket 3.8 mm from the side is thin by the old row alone.
        (string, Argument)[] pocket = [("insert", Choice("M3")), ("extent", Choice("to-depth")), ("depth", Mm(6.7))];
        var now = Assert.IsType<PartValue>(await Last(Pocketed(20, OnePointAt(16.2), pocket)));
        Assert.DoesNotContain(now.Warnings, w => w.Code == BuiltIn.InsertWall);
        var oldRow = TableLibrary.Swarf.Row(TableKind.Inserts, "M3")!.With("wall", Mm(2.0));
        var saved = Assert.IsType<PartValue>(await Last(Pocketed(20, OnePointAt(16.2), pocket).WithRow(TableKind.Inserts, oldRow)));
        Assert.Contains(saved.Warnings, w => w.Code == BuiltIn.InsertWall);
    }

    [Fact]
    public async Task An_insert_pocket_exports_as_code_that_gives_the_graphs_result()
    {
        var graph = Pocketed(10, TwoPoints, ("insert", Choice("M4")), ("extent", Choice("to-depth")), ("depth", Mm(9.1)));
        var expected = PartOf(await Last(graph));
        var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph)));
        Assert.Equal(expected.Volume, part.Volume, 6);
    }

    [Fact]
    public async Task A_thread_through_two_walls_meets_each_wall_in_one_face()
    {
        // Round 5 of the review: a hole through two walls (no sleeve fits, so it is cut) had a mouth at the top alone, and the
        // faces between and below each carried a sliver of the crest. Each wall's entry and exit now has its mouth.
        var block = Node("part.box", ("length", Mm(30)), ("width", Mm(30)), ("height", Mm(12)), ("align", Choice("centre")));
        var lifted = Node("op.move", ("shape", Ref(block)), ("by", Vector(0, 0, 6)));
        var slot = Node("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(6)), ("align", Choice("centre")));
        var gap = Node("op.move", ("shape", Ref(slot)), ("by", Vector(0, 0, 6)));
        var walls = Node("op.cut", ("target", Ref(lifted)), ("tool", Ref(gap)));
        var hole = Node("op.hole", ("at", Vector(0, 0, 12)), ("target", Ref(walls)), ("kind", Choice("threaded")), ("thread", Choice("M5")));
        var part = PartOf(await Last(Tabled(Linked(block, lifted, slot, gap, walls, hole))));
        // Each wall's face is one face, its outline and the mouth's circle alone (it had 10 edges), and no sliver lies on it;
        // the crest's short end where it meets a mouth's floor, P/16 inside the wall, is a face of its own, as at the top.
        foreach (var z in new[] { 12.0, 9, 3, 0 })
        {
            var flat = part.Faces().Where(f => f.GeometryKind == GeometryKind.Plane && Math.Abs(f.Center().Z - z) < 1e-6 && f.Area > 100).ToList();
            Assert.True(flat.Count == 1, $"{flat.Count} faces at z = {z}");
            Assert.True(flat[0].Edges().Count <= 5, $"{flat[0].Edges().Count} edges on the face at z = {z}");
            var on = part.Faces().Where(f => f.Area < 0.05 && Math.Abs(f.Center().Z - z) < 1e-3).ToList();
            Assert.True(on.Count == 0, $"{on.Count} slivers on the face at z = {z}");
        }
    }
}
