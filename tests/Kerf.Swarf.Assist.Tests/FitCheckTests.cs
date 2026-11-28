using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Check fit (23 November 2026): whether the bodies of a multi-part design overlap, touch or come closer than the least gap
/// wanted, from Kerf's exact solids, said the same by the panel, the command line and the assistants. Figures worked by
/// hand: two 10 mm cubes 5 mm into each other share 500 mm³; a lid placed on a box touches it over its own 480 mm²; a bolt in
/// a tapped hole, each 0.2 mm in allowance, meets it nowhere, its flanks about 0.1 mm off (the 0.2 mm radial shift between
/// the forms times the sine of the flank's 30°, to first order: Kerf proves 0.0998678 at M5, the truth tested); a nut 0.1 mm off every face of its trap's pocket, 0.1 mm.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(36, "Bolts in tapped holes, each threaded and checked: up to 36 s a case, 71 s in all, on a loaded machine (27 November 2026).")]
public sealed class FitCheckTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Choice(string key) => new(new ChoiceValue(key));

    private static Node Box(double x, double y, double z, string name) =>
        Node.Create("part.box", 1, ("length", Mm(x)), ("width", Mm(y)), ("height", Mm(z))).WithName(name);

    private static Node Moved(Node shape, double x, double y, double z, string name) =>
        Node.Create("op.move", 1, ("shape", new NodeReference(shape.Id)), ("by", Literals.Vector(x, y, z))).WithName(name);

    private static Node Turned(Node shape, double degrees, string name) =>
        Node.Create("op.rotate", Registry.Default.Find("op.rotate")!.Version, ("shape", new NodeReference(shape.Id)), ("axis", new Literal(AxisValue.Named("Z")!)),
                    ("angle", new Literal(new NumberValue(degrees, Dimension.Angle)))).WithName(name);

    // A list of the items given, which the check takes as the model's result: each item a body.
    private static Node List(params Node[] items) => Node.Create(Flow.List, Registry.Default.Find(Flow.List)!.Version).WithName("parts").WithBlocks(Block.Of("items", items));

    private static async Task<AppState> Worked(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    private FitReport Said(FitReport report)
    {
        output.WriteLine(FitChecks.Text(report, id => id.Value));
        return report;
    }

    private async Task<FitReport> Check(Graph graph, double gap = 0.2, NodeId? node = null, IReadOnlyList<string>? only = null, int mostBooleans = FitChecks.MostBooleans) =>
        Said(FitChecks.Run(await Worked(graph), gap, node, only, cancellationToken: Token, mostBooleans: mostBooleans));

    [Fact]
    public async Task Two_cubes_five_millimetres_into_each_other_share_500_cubic_millimetres_exactly()
    {
        var b = Box(10, 10, 10, "b");
        var report = await Check(Graph.Of(b, List(Box(10, 10, 10, "a"), Moved(b, 5, 0, 0, "b_moved"))));
        var pair = Assert.Single(report.Pairs);
        Assert.Equal(FitKind.Overlap, pair.Kind);
        Assert.Equal("swarf.fit-overlap", pair.Code);
        Assert.Equal(500, pair.Volume!.Value, 6);
        Assert.Equal(new System.Numerics.Vector3(0, -5, 0), pair.Box!.Value.Min);
        Assert.Equal(new System.Numerics.Vector3(5, 5, 10), pair.Box!.Value.Max);
        Assert.Contains("500 mm³ shared, in a box 5 × 10 × 10 mm", pair.Message);
        Assert.NotEmpty(pair.Lines);
        Assert.Equal("1 pair overlaps", report.Counted);
    }

    [Fact]
    public async Task A_cube_wholly_inside_another_is_said_so_with_all_its_volume()
    {
        var report = await Check(Graph.Of(List(Box(20, 20, 20, "big"), Box(4, 4, 4, "small"))));
        var pair = Assert.Single(report.Pairs);
        Assert.Equal(FitKind.Overlap, pair.Kind);
        Assert.Equal(64, pair.Volume!.Value, 6);
        Assert.Contains("Small is wholly inside big: all of its 64 mm³ is shared", pair.Message);
    }

    [Fact]
    public async Task A_lid_placed_on_a_box_touches_it_over_the_lids_face_and_nothing_overlaps()
    {
        // The placement lane's kept form: a lid 30 × 16 × 4 Placed against the top of a box 40 × 20 × 10, in a list.
        var graph = GraphFile.Read(await File.ReadAllBytesAsync(Path.Combine(Kept, "forms", "place-a-lid-in-a-list.swarf"), Token));
        var parts = graph.Nodes.Single(n => n.Name == "parts").Id;
        var report = await Check(graph, node: parts);
        var pair = Assert.Single(report.Pairs);
        Assert.Equal(FitKind.Touching, pair.Kind);
        Assert.Equal("swarf.fit-touching", pair.Code);
        Assert.Equal(480, pair.Contact!.Value, 6);
        Assert.Contains("Box and lid touch, face to face over 480 mm², with nothing shared", pair.Message);
        Assert.Equal(10, pair.Box!.Value.Min.Z, 5);
        Assert.Equal(10, pair.Box!.Value.Max.Z, 5);
        Assert.Equal("1 pair touches; nothing overlaps", report.Counted);
        Assert.Equal((2, 1), report.Work); // one intersection of the solids, one of the faces in contact; one distance
    }

    [Fact]
    public async Task A_gap_under_the_least_gap_is_warned_with_its_figure_and_one_over_it_is_a_note()
    {
        var b = Box(10, 10, 10, "b");
        var near = await Check(Graph.Of(b, List(Box(10, 10, 10, "a"), Moved(b, 10.1, 0, 0, "b_moved"))));
        var pair = Assert.Single(near.Pairs);
        Assert.Equal(FitKind.TooClose, pair.Kind);
        Assert.Equal(0.1, pair.Distance!.Value, 9);
        Assert.Contains("are 0.1 mm apart at the nearest: closer than the 0.2 mm you want between parts", pair.Message);
        Assert.Equal("1 pair is closer than 0.2 mm; nothing overlaps", near.Counted);

        // A ball Ø10 off a cube's corner edge, at (11, 11, 0): their boxes are √2 mm apart, within a least gap of 2 mm, so it
        // is measured, 6√2 − 5 = 3.4853 mm, over the gap, and said quietly.
        var ball = Node.Create("part.sphere", Registry.Default.Find("part.sphere")!.Version, ("diameter", Mm(10))).WithName("ball");
        var apart = await Check(Graph.Of(ball, List(Box(10, 10, 10, "a"), Moved(ball, 11, 11, 0, "ball_moved"))), gap: 2);
        var measured = Assert.Single(apart.Pairs);
        Assert.Equal(FitKind.Apart, measured.Kind);
        Assert.Equal(6 * Math.Sqrt(2) - 5, measured.Distance!.Value, 6);
        Assert.Equal("nothing overlaps, touches or comes closer than 2 mm", apart.Counted);
    }

    [Fact]
    public async Task Pairs_whose_boxes_are_farther_apart_than_the_least_gap_take_no_Kerf_call()
    {
        // Ten cubes 5 mm apart in a row: 45 pairs, every one cleared by the boxes alone.
        var items = new List<Node>();
        var outside = new List<Node>();
        for (var i = 0; i < 10; i++)
        {
            var cube = Box(10, 10, 10, $"cube{i}");
            outside.Add(cube);
            items.Add(Moved(cube, 15 * i, 0, 0, $"at{i}"));
        }

        var report = await Check(Graph.Of([.. outside, List([.. items])]));
        Assert.Equal(45, report.Looked);
        Assert.Equal(45, report.Clear);
        Assert.Empty(report.Pairs);
        Assert.Equal((0, 0), report.Work);
        Assert.Equal("nothing overlaps, touches or comes closer than 0.2 mm", report.Counted);
    }

    [Fact]
    public async Task Past_its_bound_the_check_stops_and_says_which_pairs_it_did_not_check_never_that_nothing_overlaps()
    {
        // Four cubes in a row, each touching the next: three pairs meet, and with one intersection allowed two aren't checked.
        var outside = new List<Node>();
        var items = new List<Node>();
        for (var i = 0; i < 4; i++)
        {
            var cube = Box(10, 10, 10, $"cube{i}");
            outside.Add(cube);
            items.Add(Moved(cube, 10 * i, 0, 0, $"at{i}"));
        }

        var report = await Check(Graph.Of([.. outside, List([.. items])]), mostBooleans: 1);
        Assert.DoesNotContain(report.Pairs, p => p.Code == "swarf.fit-limit"); // said once, by count, not pair by pair
        Assert.Equal(2, report.Stopped);
        var touching = Assert.Single(report.Pairs, p => p.Kind == FitKind.Touching);
        // The bound reached before its faces were looked at: where it touches isn't guessed.
        Assert.Contains("whether face to face wasn't looked at", touching.Message);
        Assert.Contains(report.Unchecked, u => u.Code == "swarf.fit-limit" && u.Said.Contains("2 pairs weren't checked (at1 and at2; at2 and at3)", StringComparison.Ordinal));
        Assert.DoesNotContain("nothing overlaps", report.Counted);
        Assert.Equal("1 pair touches; 2 pairs not checked; no overlap among the rest", report.Counted);
    }

    [Fact]
    public async Task Cancelled_it_says_not_finished_never_nothing_found()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        var s = await Worked(Graph.Of(List(Box(10, 10, 10, "a"), Box(10, 10, 10, "b"))));
        var report = FitChecks.Run(s, 0.2, cancellationToken: cancel.Token);
        Assert.False(report.Finished);
        Assert.Empty(report.Pairs);
        Assert.Contains("Not finished", FitChecks.Text(report, id => id.Value));
        Assert.DoesNotContain("nothing overlaps", report.Counted);
    }

    [Fact]
    public async Task The_bodies_asked_for_are_checked_alone_and_one_not_there_is_refused_naming_those_that_are()
    {
        var outside = new List<Node>();
        var items = new List<Node>();
        for (var i = 0; i < 3; i++)
        {
            var cube = Box(10, 10, 10, $"cube{i}");
            outside.Add(cube);
            items.Add(Moved(cube, 10 * i, 0, 0, $"at{i}"));
        }

        var graph = Graph.Of([.. outside, List([.. items])]);
        var one = await Check(graph, only: ["at1"]);
        Assert.Equal(2, one.Looked); // at1 with each other
        var two = await Check(graph, only: ["1", "3"]);
        Assert.Equal(1, two.Looked);
        Assert.Equal(1, two.Clear);
        var refused = await Assert.ThrowsAsync<FitCheckException>(() => Check(graph, only: ["lid"]));
        Assert.Equal("swarf.fit-no-body", refused.Code);
        Assert.Contains("1 (at0), 2 (at1), 3 (at2)", refused.Said);
    }

    [Fact]
    public async Task One_body_is_said_as_nothing_to_check_between()
    {
        var report = await Check(Graph.Of(Box(10, 10, 10, "plate")));
        Assert.Empty(report.Pairs);
        Assert.Equal("one body, so nothing to check between", report.Counted);
    }

    [Fact]
    public async Task A_bolt_in_a_tapped_hole_of_its_size_is_its_threads_fit_about_a_tenth_on_the_flanks_never_an_overlap()
    {
        // An M5 hole through a 10 mm plate, and an M5 bolt through it on the same axis, each with Swarf's 0.2 mm allowance: one
        // helix on one axis, so the flanks lie about 0.2 × sin 30° = 0.1 mm apart.
        var plate = Box(20, 20, 10, "plate");
        var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version, ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)),
            ("kind", Choice("threaded")), ("thread", Choice("M5"))).WithName("tapped");
        var rod = Node.Create("part.cylinder", 1, ("diameter", Mm(5)), ("height", Mm(20))).WithName("rod");
        var lowered = Moved(rod, 0, 0, -5, "lowered");
        var face = new Selector(Selects.Faces, new NodeReference(lowered.Id), SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null);
        var bolt = Node.Create("op.thread", 1, ("face", face), ("thread", Choice("M5")), ("chamfer", new Literal(new BooleanValue(false)))).WithName("bolt");
        var graph = Graph.Of(plate, rod, lowered, List(hole, bolt)).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, "M5")!);
        var report = await Check(graph);
        var pair = Assert.Single(report.Pairs);
        output.WriteLine(pair.Distance!.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(FitKind.Fit, pair.Kind);
        Assert.Equal("swarf.fit-thread", pair.Code);
        // Kerf 0.10.0-offline.9 proves the flanks' least to 2e-7 (its decision 11401): 0.0998678 for Swarf's M5, which Kerf's
        // own reference, worked out from the thread form alone, gives too. That is the truth here. The hand figure,
        // δz/√(1 + tan² 30° + (P/2πr)²) with δz = 0.2 tan 30°, takes the flanks for planes at one radius and is first order:
        // 0.099865 at the radius where the least is, 2.8e-6 under Kerf's, and 0.1 without the lead's term. Offline.7 and .8
        // proved no least of the helical faces, so this said "at most 0.0999 mm … by construction".
        Assert.Equal(KerfM5InStep, pair.Distance.Value, 1e-6);
        Assert.Contains("Tapped and bolt: their M5 threads go together, 0.0999 mm apart on their flanks at the nearest: the fit their allowances leave " +
                        "(0.4 mm on the diameter between them).", pair.Message);
        Assert.DoesNotContain("by construction", pair.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("at most", pair.Message, StringComparison.Ordinal);
        Assert.Equal("1 thread in its hole; nothing overlaps", report.Counted);
        Assert.Equal(0, report.Work.Booleans); // no intersection: the distance said they don't meet
    }

    /// <summary>Kerf's proved least between an M5 bolt's flanks and its tapped hole's, in step (Kerf 0.10.0-offline.9, its
    /// decision 11401, proved to 2e-7).</summary>
    private const double KerfM5InStep = 0.0998678;

    // The re-review of kerf/offline-7: the allowances' fit is the flanks' only where the threads are in step. An M5 bolt in
    // its hole moved along the axis: in step its flanks are the allowances' 0.0999 apart; moved 0.04 and 0.08 (out of step
    // with a pitch of 0.8), one side's flanks come nearer. The figures are Kerf's, proved to 2e-7 from offline.9 (its decision
    // 11401: 0.06527 and 0.03068 at M5). The reviewer's hand figures, 0.0654 and 0.0307, left out the lead's term (with it,
    // 0.0653 and 0.0307), and are first order either way, so they are not what is tested.
    [Theory]
    [InlineData(0.0, KerfM5InStep, true)]
    [InlineData(0.04, 0.06527, false)]
    [InlineData(0.08, 0.03068, false)]
    public async Task A_bolt_moved_along_its_tapped_hole_is_said_in_step_only_where_it_is(double dz, double flanks, bool inStep)
    {
        var plate = Box(20, 20, 10, "plate");
        var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version, ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)),
            ("kind", Choice("threaded")), ("thread", Choice("M5"))).WithName("tapped");
        var rod = Node.Create("part.cylinder", 1, ("diameter", Mm(5)), ("height", Mm(20))).WithName("rod");
        var lowered = Moved(rod, 0, 0, -5, "lowered");
        var face = new Selector(Selects.Faces, new NodeReference(lowered.Id), SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null);
        var bolt = Node.Create("op.thread", 1, ("face", face), ("thread", Choice("M5")), ("chamfer", new Literal(new BooleanValue(false)))).WithName("bolt");
        var graph = Graph.Of(plate, rod, lowered, bolt, List(hole, Moved(bolt, 0, 0, dz, "bolt_at"))).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, "M5")!);
        var pair = Assert.Single((await Check(graph)).Pairs);
        output.WriteLine(pair.Distance!.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        // Kerf's figures given to five places, so within 1e-5; proved, so never "at most".
        Assert.Equal(flanks, pair.Distance!.Value, 1e-5);
        Assert.DoesNotContain("at most", pair.Message, StringComparison.Ordinal);
        Assert.Equal(inStep, pair.Message.Contains(": the fit their allowances leave (", StringComparison.Ordinal));
        // Out of step is a warning, never a quiet note, though Kerf proves the flanks apart (27 November 2026).
        Assert.Equal(inStep, pair.Note);
        Assert.Equal(inStep ? (FitKind.Fit, "swarf.fit-thread") : (FitKind.OutOfStep, "swarf.fit-thread-out-of-step"), (pair.Kind, pair.Code));
        Assert.Equal(!inStep, pair.Message.Contains("aren't in step", StringComparison.Ordinal));
        Assert.DoesNotContain("to the last place", pair.Message, StringComparison.Ordinal);
    }

    // M8 to M12: Kerf 0.10.0-offline.8 found the flanks 0.0999 apart but proved no least above nought (the review of
    // kerf/offline-7), so the pair was warned as Kerf's limit for helical faces. Offline.9 proves them (its decision 11401),
    // so they are the threads' fit, a quiet note, settled by Kerf's proof and with no word of a limit. Kerf's M8 figure for
    // Swarf's construction is 0.0998717; M12 is the largest of Swarf's coarse rows Kerf measured. A bolt with its chamfered
    // tip (Swarf's default) is proved too, to about 5e-6: the least may lie on the Boolean's section edges at the chamfer,
    // which Kerf proves lie up to 4.6e-6 off the flank they are on.
    [Theory]
    [InlineData("M8", 8.0, false, 0.0998717)]
    [InlineData("M12", 12.0, false, double.NaN)]
    [InlineData("M8", 8.0, true, double.NaN)]
    public async Task A_coarse_bolt_in_step_is_proved_its_threads_fit_by_Kerf(string size, double diameter, bool chamfer, double kerf)
    {
        var plate = Box(24, 24, 10, "plate");
        var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version, ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)),
            ("kind", Choice("threaded")), ("thread", Choice(size))).WithName("tapped");
        var rod = Node.Create("part.cylinder", 1, ("diameter", Mm(diameter)), ("height", Mm(20))).WithName("rod");
        var lowered = Moved(rod, 0, 0, -5, "lowered");
        var face = new Selector(Selects.Faces, new NodeReference(lowered.Id), SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null);
        var bolt = Node.Create("op.thread", 1, ("face", face), ("thread", Choice(size)), ("chamfer", new Literal(new BooleanValue(chamfer)))).WithName("bolt");
        var graph = Graph.Of(plate, rod, lowered, List(hole, bolt)).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, size)!);
        var pair = Assert.Single((await Check(graph)).Pairs);
        output.WriteLine(pair.Distance!.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(pair.Note, pair.Message);
        Assert.Equal((FitKind.Fit, "swarf.fit-thread"), (pair.Kind, pair.Code));
        if (!double.IsNaN(kerf))
        {
            Assert.Equal(kerf, pair.Distance.Value, 1e-6);
        }

        Assert.StartsWith($"Tapped and bolt: their {size} threads go together, 0.0999 mm apart on their flanks at the nearest: the fit their allowances leave " +
                          "(0.4 mm on the diameter between them).", pair.Message, StringComparison.Ordinal);
        // No word of what Kerf can't prove of the threads (the chamfered bolt's rest outside the thread, its tip's cone,
        // is searched, and its least said: that is the rest's, not the thread's).
        Assert.DoesNotContain("can't", pair.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("couldn't", pair.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Kerf's limit", pair.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("by construction", pair.Message, StringComparison.Ordinal);
    }

    // An M5 bolt in its tapped hole, moved aside of the hole's axis or turned about X by a hair.
    private static Graph OffAxis(double aside, double tilt)
    {
        var plate = Box(20, 20, 10, "plate");
        var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version, ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)),
            ("kind", Choice("threaded")), ("thread", Choice("M5"))).WithName("tapped");
        var rod = Node.Create("part.cylinder", 1, ("diameter", Mm(5)), ("height", Mm(20))).WithName("rod");
        var lowered = Moved(rod, 0, 0, -5, "lowered");
        var face = new Selector(Selects.Faces, new NodeReference(lowered.Id), SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null);
        var bolt = Node.Create("op.thread", 1, ("face", face), ("thread", Choice("M5")), ("chamfer", new Literal(new BooleanValue(false)))).WithName("bolt");
        var placed = tilt == 0
            ? Moved(bolt, aside, 0, 0, "bolt_at")
            : Node.Create("op.rotate", Registry.Default.Find("op.rotate")!.Version, ("shape", new NodeReference(bolt.Id)), ("axis", new Literal(AxisValue.Named("X")!)),
                          ("angle", new Literal(new NumberValue(tilt, Dimension.Angle)))).WithName("bolt_at");
        return Graph.Of(plate, rod, lowered, bolt, List(hole, placed)).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, "M5")!);
    }

    // Where Kerf doesn't take the two as one screw, it searches them as before, and the fit is said with the cause. Swarf
    // takes threads as going together with axes up to 1e-4 mm apart, and up to 4.5e-5 rad out of line; Kerf's screw takes
    // one axis. A bolt 5e-5 mm aside of its hole's axis, and one turned 0.0005° (8.7e-6 rad) about X, which also moves its
    // axis 4.4e-5 mm aside where it starts, 5 mm below the X axis. Kerf proves them apart (at least 0.049 mm, measured), over
    // the touching line that applies to a thread's fit under the least gap of 0.2 mm, so the fit is still a note, but "at
    // most", rounded up (0.0998427 is "at most 0.0999", never "0.0998"), with the least rounded down and why it is no closer.
    [Theory]
    [InlineData(5e-5, 0.0, "their axes are 0.00005 mm apart, so it could only search them")]
    [InlineData(0.0, 0.0005, "their axes are 0.0000506 mm apart and 0.0005° out of line, so it could only search them")]
    public async Task A_bolt_a_little_off_its_holes_axis_is_said_with_the_cause_where_Kerf_only_searches_it(double aside, double tilt, string cause)
    {
        var pair = Assert.Single((await Check(OffAxis(aside, tilt))).Pairs);
        output.WriteLine($"{pair.Kind} {pair.Code} {pair.Distance:R}");
        output.WriteLine(pair.Message);
        Assert.Equal((FitKind.Fit, "swarf.fit-thread"), (pair.Kind, pair.Code));
        Assert.InRange(pair.Distance!.Value, 0.0998, 0.0999);
        Assert.StartsWith("Tapped and bolt_at: their M5 threads go together, at most 0.0999 mm apart on their flanks", pair.Message, StringComparison.Ordinal);
        Assert.Matches(@"Kerf proves at least 0\.049\d mm, but couldn't prove", pair.Message);
        Assert.Contains("but couldn't prove there is no nearer place: Kerf proves a thread's distance only where both turn about one axis with one pitch, and ", pair.Message, StringComparison.Ordinal);
        Assert.Contains(cause, pair.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_searched_bolt_whose_proved_least_is_under_the_least_gap_its_flanks_meet_is_warned_never_said_to_go_together()
    {
        // With a least gap of 0.06 mm, under the flanks' 0.0998, the maker wants them at least that far apart; Kerf, only
        // searching the pair 5e-5 mm aside, proves no more than 0.049. Saying they go together would rest on Swarf's argument
        // that the pair is within its tolerances of one screw, not on a proof: warned, swarf.fit-unproven, with both figures.
        var pair = Assert.Single((await Check(OffAxis(5e-5, 0), gap: 0.06)).Pairs);
        output.WriteLine(pair.Message);
        Assert.Equal((FitKind.Unchecked, FitChecks.Unproven), (pair.Kind, pair.Code));
        Assert.StartsWith("Tapped and bolt_at: their M5 threads go together, in step, at most 0.0999 mm apart on their flanks at the nearest, but couldn't be checked to the end: " +
                          "Kerf proves them only at least 0.049", pair.Message, StringComparison.Ordinal);
        Assert.Contains("mm apart, under the 0.06 mm you want between parts", pair.Message, StringComparison.Ordinal);
        Assert.Contains("their axes are 0.00005 mm apart, so it could only search them", pair.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.0998427, "0.0999", "0.0998")]
    [InlineData(0.0496, "0.0496", "0.0496")]
    [InlineData(0.04938, "0.0494", "0.0493")]
    [InlineData(0.1, "0.1", "0.1")]
    [InlineData(0.00123456, "0.00124", "0.00123")]
    [InlineData(12.34567, "12.3457", "12.3456")]
    public void A_bound_is_rounded_its_own_way_at_most_up_and_at_least_down(double figure, string most, string least)
    {
        Assert.Equal(most, FitChecks.AtMost(figure));
        Assert.Equal(least, FitChecks.AtLeast(figure));
        Assert.True(double.Parse(FitChecks.AtMost(figure), System.Globalization.CultureInfo.InvariantCulture) >= figure);
        Assert.True(double.Parse(FitChecks.AtLeast(figure), System.Globalization.CultureInfo.InvariantCulture) <= figure);
    }

    [Fact]
    public async Task A_bolt_out_of_step_with_its_tapped_hole_is_an_overlap_or_said_not_checked_never_its_fit_or_clear()
    {
        // The same bolt moved a quarter pitch (0.2 mm) along its axis: its flanks are 0.2 × cos 30° = 0.17 mm across a 0.1 mm
        // gap, so it meets the hole's. Kerf 0.9.0 may refuse that intersection (docs/kerf-requests.md, 43): then the pair is
        // said as not checked, naming the thread. Either way it is loud, never the thread's fit and never clear.
        var plate = Box(20, 20, 10, "plate");
        var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version, ("at", Literals.Vector(0, 0, 10)), ("target", new NodeReference(plate.Id)),
            ("kind", Choice("threaded")), ("thread", Choice("M5"))).WithName("tapped");
        var rod = Node.Create("part.cylinder", 1, ("diameter", Mm(5)), ("height", Mm(20))).WithName("rod");
        var lowered = Moved(rod, 0, 0, -5, "lowered");
        var face = new Selector(Selects.Faces, new NodeReference(lowered.Id), SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null);
        var bolt = Node.Create("op.thread", 1, ("face", face), ("thread", Choice("M5")), ("chamfer", new Literal(new BooleanValue(false)))).WithName("bolt");
        var graph = Graph.Of(plate, rod, lowered, bolt, List(hole, Moved(bolt, 0, 0, 0.2, "out_of_step"))).WithRow(TableKind.Threads, TableLibrary.Swarf.Row(TableKind.Threads, "M5")!);
        var pair = Assert.Single((await Check(graph)).Pairs);
        output.WriteLine($"{pair.Kind} {pair.Code}");
        Assert.True(pair is { Kind: FitKind.Overlap, Code: "swarf.fit-overlap" } or { Kind: FitKind.Unchecked, Code: "swarf.fit-thread-unchecked" }, pair.Message);
        if (pair.Kind == FitKind.Unchecked)
        {
            Assert.Contains("their M5 threads go together, but couldn't be checked further", pair.Message);
        }
    }

    [Fact]
    public async Task A_nut_in_a_nut_trap_is_the_traps_fit_its_allowance_on_every_side()
    {
        // An M3 trap from the top of a plate 8 thick: its pocket 5.7 mm across flats (5.5 and 0.2), 2.6 deep (2.4 and 0.2). A
        // nut 5.5 across and 2.4 thick, turned as the pocket is, 0.1 above its floor: 0.1 mm off every face.
        var plate = Box(40, 20, 8, "plate");
        var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version, ("at", Literals.Vector(0, 0, 8)), ("target", new NodeReference(plate.Id)),
            ("kind", Choice("nut")), ("nut", Choice("M3"))).WithName("trap");
        var probe = await Worked(Graph.Of(plate, hole).WithRow(TableKind.Nuts, TableLibrary.Swarf.Row(TableKind.Nuts, "M3")!));
        var place = Assert.Single(((PartValue)probe.ResultOf(hole.Id)!).NutTraps);
        var corner = Math.Atan2(place.Corner.Y, place.Corner.X) * 180 / Math.PI;
        // A hexagon of three bars 5.5 wide turned 0°, 60° and 120°: its corners at 0°, 60°, … then turned to the pocket's.
        var bars = Enumerable.Range(0, 3).Select(i => Box(20, 5.5, 2.4, $"bar{i}")).ToList();
        var turned = bars.Select((b, i) => Turned(b, 60 * i, $"bar{i}_turned")).ToList();
        var first = Node.Create("op.intersect", Registry.Default.Find("op.intersect")!.Version, ("target", new NodeReference(turned[0].Id)), ("tool", new NodeReference(turned[1].Id))).WithName("two");
        var hex = Node.Create("op.intersect", Registry.Default.Find("op.intersect")!.Version, ("target", new NodeReference(first.Id)), ("tool", new NodeReference(turned[2].Id))).WithName("hex");
        var nutTurned = Turned(hex, corner, "hex_turned");
        var nut = Moved(nutTurned, 0, 0, 8 - 2.6 + 0.1, "nut");
        var graph = Graph.Of([plate, .. bars, .. turned, first, hex, nutTurned, List(hole, nut)]).WithRow(TableKind.Nuts, TableLibrary.Swarf.Row(TableKind.Nuts, "M3")!);
        var report = await Check(graph);
        var pair = Assert.Single(report.Pairs);
        Assert.Equal(FitKind.Fit, pair.Kind);
        Assert.Equal("swarf.fit-trap", pair.Code);
        Assert.Equal(0.1, pair.Distance!.Value, 6);
        Assert.Contains("Nut sits in the nut trap of trap, 0.1 mm from its pocket at the nearest: the fit the trap's Allowance leaves.", pair.Message);
    }

    // A 3MF of two bodies, a cube 10 mm a side and another moved along X (or a small one in its middle), imported as a mesh.
    private static Graph Meshes(double at, double second = 10, double up = 0)
    {
        var a = new Kerf.Modeling.Box(10, 10, 10).Shape;
        var b = (new Location(new Kerf.Geometry.Point3D(at, up, 0.7 * up)) * new Kerf.Modeling.Box(second, second, second)).Shape;
        var pair = new Part([a, b]);
        var threeMf = ShapeExport.Write(new ExportTarget(new("p"), "p", pair, [new("left", pair.Solids()[0]), new("right", pair.Solids()[1])]), ShapeFormat.ThreeMf,
                                        ExportSettings.Default, cancellationToken: Token).Data;
        return Graph.Of(Node.Create(BuiltIn.ImportMeshId, 1, [("file", new Literal(Core.Imports.ImportFiles.Embedded("pair.3mf", threeMf)))]).WithName("pair"));
    }

    [Fact]
    public async Task A_solid_meshed_past_its_tolerance_to_check_it_against_a_mesh_says_so()
    {
        // The fit check measures a solid against an imported mesh on the solid's own 0.01 mm mesh, so Kerf's warning of it
        // (from Kerf 0.10.0-offline.6 every surface is measured) is said among what wasn't checked, once a solid, in the
        // export's words: the duct (PrintCheckTests.Duct) 25.05 mm along X from a 10 mm cube imported as a 3MF.
        var cube = new Part([new Kerf.Modeling.Box(10, 10, 10).Shape]);
        var threeMf = ShapeExport.Write(new ExportTarget(new("c"), "c", cube, [new("cube", cube.Solids()[0])]), ShapeFormat.ThreeMf, ExportSettings.Default, cancellationToken: Token).Data;
        var mesh = Node.Create(BuiltIn.ImportMeshId, 1, [("file", new Literal(Core.Imports.ImportFiles.Embedded("cube.3mf", threeMf)))]).WithName("mesh");
        var (nodes, loft) = PrintCheckTests.Duct();
        var report = await Check(Graph.Of([.. nodes, List(mesh, Moved(loft, 25.05, 5, 0, "duct_moved"))]), gap: 20);
        var said = Assert.Single(report.Unchecked, u => u.Code == "swarf.fit-mesh-off-tolerance");
        // Kerf 0.10.0-offline.8 proves a point of the duct's mesh past the tolerance (its value `proven`, decision 11301), so
        // it "is" off, with the least it is off and the most.
        Assert.StartsWith("Some of duct_moved's faces are meshed further off the true surface than the tolerance of 0.01 mm: a point of the mesh is at least ",
                          said.Said, StringComparison.Ordinal);
        Assert.EndsWith("Its gap to a mesh is measured on that mesh, so it is no closer than that.", said.Said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_meshs_bodies_are_checked_on_their_triangles_and_said_so()
    {
        var touching = Assert.Single((await Check(Meshes(10))).Pairs);
        Assert.Equal(FitKind.Touching, touching.Kind);
        Assert.True(touching.OnMeshes);
        Assert.Contains("Pair, left and pair, right touch, with nothing shared (on their meshes: pair, left is an imported mesh, so this is measured on triangles, not exact surfaces)", touching.Message);

        var near = Assert.Single((await Check(Meshes(10.1))).Pairs);
        Assert.Equal(FitKind.TooClose, near.Kind);
        Assert.Equal(0.1, near.Distance!.Value, 5);

        // Moved 5 along X, 3 across and 2.1 up, its faces cross the first's: an overlap, with no volume made up.
        var crossing = Assert.Single((await Check(Meshes(5, up: 3))).Pairs);
        Assert.Equal(FitKind.Overlap, crossing.Kind);
        Assert.Null(crossing.Volume); // a mesh is no solid: never a volume made up
        Assert.Contains("their surfaces cross", crossing.Message);

        // Moved 5 along X alone, no face crosses another strictly (they share their side planes), yet half of each is in
        // the other: an overlap, never "touching".
        var sharing = Assert.Single((await Check(Meshes(5))).Pairs);
        Assert.Equal(FitKind.Overlap, sharing.Kind);
        Assert.Contains("lies inside", sharing.Message);

        var inside = Assert.Single((await Check(Meshes(0, 4))).Pairs);
        Assert.Equal(FitKind.Overlap, inside.Kind);
        Assert.Contains("Pair, right is wholly inside pair, left", inside.Message);

        // A mesh's bodies are asked for by the mesh's own name, as the view lists it.
        Assert.Equal(1, (await Check(Meshes(10), only: ["pair"])).Looked);
    }

    [Fact]
    public async Task The_command_line_and_the_assistants_tool_say_what_the_check_says_word_for_word()
    {
        var folder = Directory.CreateTempSubdirectory("swarf-fit-").FullName;
        try
        {
            var b = Box(10, 10, 10, "b");
            var graph = Graph.Of(b, List(Box(10, 10, 10, "a"), Moved(b, 10.1, 0, 0, "b_moved")));
            var path = Path.Combine(folder, "pair.swarf");
            await File.WriteAllTextAsync(path, GraphFile.Write(graph), Token);
            var data = Path.Combine(folder, "data");
            var said = await Cli.Program.Run(["fit-check", path], data);
            var tools = new AssistantTools(new FileWorkspace(GraphFile.Read(await File.ReadAllBytesAsync(path, Token))));
            var replied = await tools.FitCheck(cancellationToken: Token);
            var read = GraphFile.Read(await File.ReadAllBytesAsync(path, Token));
            var report = FitChecks.Run(await Worked(read), Printer.DefaultGap, cancellationToken: Token, gapChosen: false);
            var expected = FitChecks.Text(report, id => $"{Addresses.Of(read, id)}{(read.Find(id)?.Node.Name is { } n ? $" ({n})" : "")}");
            Assert.Equal(expected.TrimEnd(), said.TrimEnd());
            Assert.Equal(expected, replied);
            Assert.Contains("WARNING A and b_moved are 0.1 mm apart at the nearest: closer than the 0.2 mm you want between parts", said);
            Assert.Contains("against a least gap of 0.2 mm (Swarf's: none chosen)", said);
            // One check with another gap, and the bodies asked for, by name.
            var wider = await tools.FitCheck(bodies: "a, b_moved", gap: "0.05 mm", cancellationToken: Token);
            Assert.Contains("Clear: 1 other pair is farther apart than 0.05 mm (by their boxes), so not measured exactly.", wider);
            Assert.Contains("against a least gap of 0.05 mm.", wider);
            var refused = await Assert.ThrowsAsync<AssistException>(() => tools.FitCheck(gap: "lots", cancellationToken: Token));
            Assert.Contains("gap is a length in millimetres", refused.Message);
            // It reads only: the file is as it was.
            Assert.Equal(GraphFile.Write(graph), await File.ReadAllTextAsync(path, Token));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Every_kept_file_is_checked_to_its_end_or_refused_in_words_and_its_cost_is_reported()
    {
        // Every kept file's model, as Check fit takes it: finished, or refused with a code (one with no solid). The work and
        // time are written out, a report and not a check (the files with most bodies: a pattern along a helix, 17).
        var files = Directory.GetFiles(Kept, "*.swarf", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var s = await Worked(GraphFile.Read(await File.ReadAllBytesAsync(file, Token)));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var report = FitChecks.Run(s, Printer.DefaultGap, cancellationToken: Token);
                Assert.True(report.Finished);
                if (report.Bodies.Count > 1)
                {
                    output.WriteLine($"{Path.GetRelativePath(Kept, file)}: {report.Bodies.Count} bodies, {report.Looked} pairs, {report.Clear} clear by boxes, " +
                                     $"{report.Work.Distances} distances, {report.Work.Booleans} intersections, {watch.ElapsedMilliseconds} ms: {report.Counted}");
                }
            }
            catch (Core.Export.ShapeExportException e)
            {
                Assert.StartsWith("swarf.export-", e.Code);
            }
        }
    }

    private static string Kept => Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "files", "4");
}
