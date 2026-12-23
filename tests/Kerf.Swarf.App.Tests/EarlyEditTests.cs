using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Tests;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// "Edit an early step" (roadmap, "The tests a reviewer would run"): a reviewer's first move with parametric CAD is to
/// change an early sketch or feature of a model of many steps and see what follows. Each model of the suite is built
/// and filled as the app holds it, then edited early in each of several ways (a dimension, a sketch's segments, a
/// reorder, a suppress, a delete, a sketch's face, an extrusion flipped), and every step from the edit on is judged
/// against an oracle that doesn't use Swarf's selection code (<see cref="EarlyEdits"/>): (a) still right, (b) said,
/// as broken or ambiguous, on the step itself, or (c) silently wrong. Wrong must be loud: any (c) fails the suite,
/// except those listed in <see cref="Known"/>, each with a skipped test of its own naming it for its own lane. The (a)
/// and (b) counts are written to the test's output and, with <c>SWARF_EARLY_OUT</c>, to a folder, so the trend shows.
/// </summary>
public abstract class EarlyEditTests
{
    public const string OutputSwitch = "SWARF_EARLY_OUT";

    /// <summary>Silently wrong steps found and not yet fixed, by "model | edit | step", each with a skipped test below
    /// naming it. A known one no longer seen fails the suite too, so the list is kept true.</summary>
    internal static readonly Dictionary<string, string> Known = new(StringComparer.Ordinal)
    {
    };

    private protected abstract EarlyModel Model { get; }

    [Fact]
    public async Task Every_step_after_an_early_edit_is_right_or_says_it_isnt()
    {
        var report = await EarlyEdits.Run(Model, TestContext.Current.CancellationToken);
        var written = EarlyEdits.Written(report);
        TestContext.Current.TestOutputHelper?.WriteLine(written);
        if (Environment.GetEnvironmentVariable(OutputSwitch) is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(Path.Combine(folder, $"early-{report.Model}.md"), written, TestContext.Current.CancellationToken);
        }

        Assert.True(report.Problems.Count == 0, $"{report.Model}: the suite can't judge it: {string.Join(" | ", report.Problems)}\n{written}");
        var uncovered = report.Edits.SelectMany(e => e.Steps.Where(s => s.Class == "uncovered").Select(s => $"{e.Edit.Label}: {s.Step}: {s.Detail}")).ToList();
        Assert.True(uncovered.Count == 0, $"{report.Model}: selectors with no intent: {string.Join(" | ", uncovered)}");
        var silent = report.Edits.SelectMany(e => e.Steps.Where(s => s.Class.StartsWith(EarlyEdits.Silent, StringComparison.Ordinal))
            .Select(s => (Key: $"{report.Model} | {e.Edit.Label} | {s.Step}", Said: $"{e.Edit.Label}: {s.Step} ({s.Class}{(s.Route.Length > 0 ? ", " + s.Route : "")}): {s.Detail}"))).ToList();
        var unknown = silent.Where(s => !Known.ContainsKey(s.Key)).Select(s => s.Said).ToList();
        Assert.True(unknown.Count == 0, $"{report.Model}: silently wrong after an early edit:\n- {string.Join("\n- ", unknown)}");
        var gone = Known.Keys.Where(k => k.StartsWith(report.Model + " | ", StringComparison.Ordinal) && silent.All(s => s.Key != k)).ToList();
        Assert.True(gone.Count == 0, $"{report.Model}: known silent steps no longer silent (take them off the list, and their skipped tests): {string.Join(" | ", gone)}");
    }
}

[RunsLong(60, "a model of many steps rebuilt after each of nine early edits, and built afresh at each edit's numbers")]
public sealed class EarlyEditPocketedPlateTests : EarlyEditTests
{
    private protected override EarlyModel Model { get; } = new PocketedPlate();
}

[RunsLong(60, "the bracket example carried on, rebuilt after each of six early edits")]
public sealed class EarlyEditBracketTests : EarlyEditTests
{
    private protected override EarlyModel Model { get; } = new Bracket();
}

[RunsLong(60, "a shelled enclosure, rebuilt after each of six early edits")]
public sealed class EarlyEditEnclosureTests : EarlyEditTests
{
    private protected override EarlyModel Model { get; } = new Enclosure();
}

[RunsLong(60, "a flange, rebuilt after each of five early edits")]
public sealed class EarlyEditFlangeTests : EarlyEditTests
{
    private protected override EarlyModel Model { get; } = new Flange();
}

[RunsLong(60, "a threaded knob, whose thread costs seconds at each of three edits")]
public sealed class EarlyEditKnobTests : EarlyEditTests
{
    private protected override EarlyModel Model { get; } = new Knob();
}

[RunsLong(60, "the soak's held plate carried on, rebuilt after each of five early edits")]
public sealed class EarlyEditHeldPlateTests : EarlyEditTests
{
    private protected override EarlyModel Model { get; } = new HeldPlate();
}

[RunsLong(120, "an organiser bin of 103 steps, rebuilt after each of three early edits")]
public sealed class EarlyEditBinTests : EarlyEditTests
{
    private protected override EarlyModel Model { get; } = new Bin(5, 5);
}

[RunsLong(120, "the organiser bin with each compartment a call of a function, judged per call, rebuilt after each of four early edits")]
public sealed class EarlyEditFunctionBinTests : EarlyEditTests
{
    private protected override EarlyModel Model { get; } = new FunctionBin(3, 3);
}

[RunsLong(60, "a plate with a loop of pockets, judged per pass, rebuilt after each of four early edits")]
public sealed class EarlyEditLoopedPlateTests : EarlyEditTests
{
    private protected override EarlyModel Model { get; } = new LoopedPlate();
}

/// <summary>The oracle itself: it must be able to disagree with Swarf, or a suite of (a)s proves nothing.</summary>
public sealed class EarlyEditOracleTests
{
    /// <summary>A step handed a selection other than its intent's, with nothing said, is judged silently wrong; the same
    /// with a warning of its own is judged said; and its own selection is judged right.</summary>
    [Fact]
    public async Task A_wrong_selection_said_nothing_of_is_silently_wrong()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new HeldPlate();
        var evaluator = new Core.Evaluation.Evaluator(scheduler: Core.Evaluation.Evaluator.OneThread);
        var graph = await Selectors.Filled(model.Build(model.Start), evaluator, token);
        var outcome = await SoakHarness.Evaluate(evaluator, graph, []);
        var (fresh, problems) = await EarlyEdits.Fresh(model, model.Start, new Core.Evaluation.Evaluator(scheduler: Core.Evaluation.Evaluator.OneThread), token);
        Assert.Empty(problems);
        var corners = graph.Named("corners")!;
        Judged Corners(SoakHarness.Outcome o) => EarlyEdits.Judge(model, model.Start, graph, o, fresh).Single(j => j.Step == "corners");

        // Every step is judged, the first too, and the model as built is right throughout.
        var all = EarlyEdits.Judge(model, model.Start, graph, outcome, fresh);
        Assert.Equal(graph.Nodes.Select(n => n.Name), all.Select(j => j.Step));
        Assert.All(all, j => Assert.Equal(EarlyEdits.A, j.Class));

        // The right end's corners in place of the left's: the same count, the same kind, another place.
        var place = new SelectorPlace(corners.Id, "edges");
        var right = (Core.Values.EdgesValue)outcome.Raw[place];
        var swapped = right with { Edges = new Kerf.Modeling.ShapeList<Kerf.Topology.Edge>(right.Of.Edges().Where(e => El.Of(e).Type == Kerf.Modeling.GeometryKind.Line &&
            El.Of(e).Along(2) && El.Of(e).FlatAt(0, 40) && El.Of(e).Spans(2, 0, 6))) };
        Assert.Equal(2, swapped.Edges.Count);
        var wrong = outcome with { Raw = new Dictionary<SelectorPlace, Value>(outcome.Raw) { [place] = swapped } };
        var silent = Corners(wrong);
        Assert.Equal(EarlyEdits.Silent, silent.Class);
        Assert.Contains("the left end's upright corners", silent.Detail, StringComparison.Ordinal);

        // The same, with the step saying so: said, as needed.
        var value = outcome.Values[corners.Id];
        var warned = wrong with { Values = new Dictionary<NodeId, Value>(outcome.Values) { [corners.Id] = value with { Warnings = [new Notice("swarf.selection-changed", "changed")] } } };
        Assert.Equal(EarlyEdits.Needed, Corners(warned).Class);

        // Wrong, carrying a warning raised to travel above, ordinary or grave: said, as made from something that may be
        // wrong (since 2 December 2026, when a changed selection began to travel; before, only a grave one counted).
        var plate = graph.Named("plate")!.Id;
        Notice Carried(bool grave) => new("swarf.selection-changed", "changed above") { RaisedAt = plate, Grave = grave };
        foreach (var grave in new[] { false, true })
        {
            var carrying = wrong with { Values = new Dictionary<NodeId, Value>(outcome.Values) { [corners.Id] = value with { Warnings = [Carried(grave)] } } };
            Assert.Equal(EarlyEdits.Travelling, Corners(carrying).Class);
        }

        // Wrong, with a warning said above that isn't raised to travel, and nothing carried here: silent, below a warning.
        var above = wrong with
        {
            Values = new Dictionary<NodeId, Value>(outcome.Values)
            {
                [plate] = outcome.Values[plate] with { Warnings = [new Notice("swarf.selection-changed", "changed above")] },
            },
        };
        Assert.Equal(EarlyEdits.SilentBelowAWarning, Corners(above).Class);

        // A result unlike the fresh build's, though the selection is right, is wrong too.
        var other = new Dictionary<string, Value>(fresh) { ["corners"] = fresh["plate"] };
        Assert.Equal(EarlyEdits.Silent, EarlyEdits.Judge(model, model.Start, graph, outcome, other).Single(j => j.Step == "corners").Class);
    }

    /// <summary>
    /// A step wrong for a reason of its own, said only by a harmless change carried to it, is silently wrong: once the
    /// maker remembers the change (right, so Remember is what they do), the step says nothing (the review of round 1). The
    /// pocketed plate with a fourth pocket drawn: the pockets' walls, floors and openings now select more, rightly, and
    /// the holes carry it; the holes judged against another step's fresh result are wrong, and travelling only, until the
    /// oracle remembers those right selections as the maker would, and then silent.
    /// </summary>
    [Fact]
    public async Task A_wrong_step_said_only_by_a_right_change_carried_to_it_is_silent_once_the_maker_remembers_it()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new PocketedPlate();
        var evaluator = new Core.Evaluation.Evaluator(scheduler: Core.Evaluation.Evaluator.OneThread);
        var start = await Selectors.Filled(model.Build(model.Start), evaluator, token);
        var edit = model.Edits().Single(e => e.Label == "a fourth pocket drawn");
        var edited = await Selectors.Filled(edit.Apply(start), evaluator, token);
        var now = await SoakHarness.Evaluate(evaluator, edited, []);
        var (meant, problems) = await EarlyEdits.Fresh(model, edit.After, new Core.Evaluation.Evaluator(scheduler: Core.Evaluation.Evaluator.OneThread), token);
        Assert.Empty(problems);

        // As the suite runs it: the holes right, carrying the walls' change.
        var right = EarlyEdits.Judge(model, edit.After, edited, now, meant);
        Assert.Equal(EarlyEdits.Unneeded, right.Single(j => j.Step == "holes").Class);
        Assert.Equal(right, await EarlyEdits.AsTheMakerRemembers(model, edit, edited, now, meant, right, evaluator, [], []));

        // The holes held to the rim's result: wrong, said only by what they carry, until the right changes are remembered.
        var wrong = new Dictionary<string, Value>(meant, StringComparer.Ordinal) { ["holes"] = meant["rim"] };
        var judged = EarlyEdits.Judge(model, edit.After, edited, now, wrong);
        Assert.Equal(EarlyEdits.Travelling, judged.Single(j => j.Step == "holes").Class);
        var remembered = await EarlyEdits.AsTheMakerRemembers(model, edit, edited, now, wrong, judged, evaluator, [], []);
        var holes = remembered.Single(j => j.Step == "holes");
        Assert.StartsWith(EarlyEdits.Silent, holes.Class, StringComparison.Ordinal);
        Assert.StartsWith("silent once the right selections above are remembered", holes.Route, StringComparison.Ordinal);
    }

    /// <summary>
    /// A feature moved inside a part, its counts, volume and overall box unchanged, is wrong: the review's probe, the
    /// pocketed plate's holes 8 mm in from the edges judged against the model built afresh with them 10 mm in. The
    /// counterbored holes and the softened openings round them are 2 mm out of place and must be judged silent.
    /// </summary>
    [Fact]
    public async Task A_feature_moved_inside_the_part_is_silently_wrong()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new PocketedPlate();
        var evaluator = new Core.Evaluation.Evaluator(scheduler: Core.Evaluation.Evaluator.OneThread);
        var graph = await Selectors.Filled(model.Build(model.Start), evaluator, token);
        var outcome = await SoakHarness.Evaluate(evaluator, graph, []);
        var at10 = model.Start.With("hi", 10);
        var (fresh, problems) = await EarlyEdits.Fresh(model, at10, new Core.Evaluation.Evaluator(scheduler: Core.Evaluation.Evaluator.OneThread), token);
        Assert.Empty(problems);
        var judged = EarlyEdits.Judge(model, at10, graph, outcome, fresh).ToDictionary(j => j.Step, j => j);
        Assert.Equal(EarlyEdits.Silent, judged["holes"].Class);
        Assert.Equal(EarlyEdits.Silent, judged["soft"].Class);
        Assert.Contains("as the fresh build's in counts and size", judged["holes"].Detail, StringComparison.Ordinal);
        Assert.All(judged.Values.Where(j => j.Step is not ("holes" or "soft" or "marks")), j => Assert.Equal(EarlyEdits.A, j.Class));
    }

    /// <summary>A selector whose shape the fresh build can't choose from, and which isn't a failure above it, is the
    /// oracle's problem, never left to the selector's own rule.</summary>
    [Fact]
    public async Task A_shape_the_fresh_build_cant_choose_from_is_the_oracles_problem()
    {
        var (_, problems) = await EarlyEdits.Fresh(new EdgesOfAFaceSelection(), P.Of(), new Core.Evaluation.Evaluator(scheduler: Core.Evaluation.Evaluator.OneThread),
            TestContext.Current.CancellationToken);
        Assert.Contains(problems, p => p.StartsWith("ORACLE: round:edges", StringComparison.Ordinal));
    }

    /// <summary>A fillet whose edges are selected of a Faces node: a selection, not a solid, so nothing to number.</summary>
    private sealed class EdgesOfAFaceSelection : EarlyModel
    {
        public override string Name => "edges-of-a-face-selection";

        public override P Start => P.Of();

        public override Graph Build(P p)
        {
            var box = Make.N("box", "part.box", ("length", Make.Mm(20)), ("width", Make.Mm(20)), ("height", Make.Mm(10)));
            var top = Make.N("top", Core.Operations.BuiltIn.SelectFaces, ("select", Make.Faces(box, ".GroupBy(Axis.Z).Last()")));
            var round = Make.N("round", "op.fillet", ("edges", Make.Edges(top, "")), ("radius", Make.Mm(1)));
            return Make.Graph(box, top, round);
        }

        public override IReadOnlyDictionary<string, Intent> Intents(P p) => new Dictionary<string, Intent>(StringComparer.Ordinal)
        {
            ["top:select"] = new(1, e => e.FlatAt(2, 10), "the top"),
            ["round:edges"] = new(4, e => e.FlatAt(2, 10), "the top's edges"),
        };

        public override IEnumerable<Edit> Edits() => [];
    }

    /// <summary>
    /// A hole moved inside a plate, its counts, volume and box unchanged, against the same plate unmoved: moved further
    /// than 10⁻³ mm it is another result, however far the plate is from the origin or however small it is; moved less, it
    /// is the same. The review's self-attack: with a tolerance that grew with the coordinate, half a millimetre a metre
    /// out passed.
    /// </summary>
    [Theory]
    [InlineData(1000, 60, 4, 0.5, true)]     // a large offset: half a millimetre a metre out
    [InlineData(120, 60, 4, 0.5, true)]      // the review's face centre at x = 120
    [InlineData(0, 2, 0.5, 0.01, true)]      // a small part: a 2 mm plate, its 0.5 mm hole moved 0.01 mm
    [InlineData(120, 60, 4, 0.0015, true)]   // just over the tolerance
    [InlineData(120, 60, 4, 0.0005, false)]  // just under it
    [InlineData(1000, 60, 4, 0.0005, false)] // just under it, far out
    public async Task A_hole_moved_is_found_at_any_distance_from_the_origin(double offset, double size, double hole, double moved, bool found)
    {
        var meant = await Plate(offset, size, hole, 0);
        var now = await Plate(offset, size, hole, moved);
        // Counts, volume and box can't tell the two apart: only where the faces are can.
        Assert.Equal(EarlyEdits.Result(meant), EarlyEdits.Result(now));
        var said = EarlyEdits.Placed(now, meant);
        Assert.True(found == said is not null, found ? $"moved {moved} mm at {offset} mm and not found" : $"moved {moved} mm and found: {said}");
    }

    private static async Task<Value> Plate(double offset, double size, double hole, double moved)
    {
        var plate = Make.N("plate", "part.box", ("length", Make.Mm(size)), ("width", Make.Mm(size)), ("height", Make.Mm(size / 10)));
        var placed = Make.N("placed", "op.move", ("shape", Make.Ref(plate)), ("by", Core.Operations.Literals.Vector(offset, offset, 0)));
        var bore = Make.N("bore", "part.cylinder", ("diameter", Make.Mm(hole)), ("height", Make.Mm(size)), ("align", Make.Choice(Core.Operations.BuiltIn.Centre)));
        var at = Make.N("at", "op.move", ("shape", Make.Ref(bore)), ("by", Core.Operations.Literals.Vector(offset + size / 4 + moved, offset, 0)));
        var cut = Make.N("cut", "op.cut", ("target", Make.Ref(placed)), ("tool", Make.Ref(at)));
        var values = await new Core.Evaluation.Evaluator(scheduler: Core.Evaluation.Evaluator.OneThread).Evaluate(Make.Graph(plate, placed, bore, at, cut),
            TestContext.Current.CancellationToken);
        return values[cut.Id];
    }

    /// <summary>An axis's direction is made one way round by its largest component, so noise in another never turns it.</summary>
    [Theory]
    [InlineData(1e-7, 0, 1)]     // Z up, with noise in X either way: the old rule took the noise's sign
    [InlineData(-1e-7, 0, 1)]
    [InlineData(-1e-7, 0, -1)]
    [InlineData(0, -1, 1e-7)]
    [InlineData(-1, 1e-7, -1e-7)]
    public void An_axis_is_made_one_way_round_by_its_largest_component(double x, double y, double z)
    {
        var (a, b, c) = EarlyEdits.OneWayRound(x, y, z);
        Assert.True(new[] { a, b, c }.MaxBy(Math.Abs) > 0, $"({a}, {b}, {c})");
        // The same axis given the other way round comes out the same.
        Assert.Equal((a, b, c), EarlyEdits.OneWayRound(-x, -y, -z));
    }

    /// <summary>The two axes the old rule turned over: Z with noise of 10⁻⁷ in X one way and the other.</summary>
    [Fact]
    public void Noise_in_a_small_component_doesnt_turn_an_axis_over() =>
        Assert.Equal(EarlyEdits.OneWayRound(1e-7, 0, 1).Z, EarlyEdits.OneWayRound(-1e-7, 0, 1).Z);

    /// <summary>The early edits' limit on one evaluation: ten minutes unless the variable gives a number of seconds.</summary>
    [Theory]
    [InlineData(null, 600)]
    [InlineData("", 600)]
    [InlineData("not a number", 600)]
    [InlineData("-5", 600)]
    [InlineData("45", 45)]
    [InlineData("1.5", 1.5)]
    public void The_limit_is_generous_and_can_be_set(string? seconds, double expected) =>
        Assert.Equal(TimeSpan.FromSeconds(expected), EarlyEdits.LimitFrom(seconds));
}

/// <summary>Silently wrong steps the suite has found, one test for each cause: listed in <see cref="EarlyEditTests.Known"/> by
/// model, edit and step while not yet fixed, so the suite runs on round them, and each kept here once fixed, so it stays so.</summary>
public sealed class EarlyEditFindingsTests
{
    /// <summary>
    /// A step whose selection changed after an early edit warns (<c>swarf.selection-changed</c>), and until 2 December 2026
    /// the warning wasn't raised to travel (only a model edge's was, C24's <c>Notice.RaisedAt</c>), so every step made from
    /// that step's result was wrong and showed nothing: the flange's bolt holes suppressed make the hub's root fillet round
    /// the disc's rim instead (warned), and the bore's chamfer and the keyway said nothing (and the enclosure's pilots'
    /// sketch, put on the front wall or the rim, likewise). Now each says it is made from the root, whose selection changed.
    /// </summary>
    [Fact]
    public async Task A_changed_selections_warning_reaches_the_steps_made_from_it()
    {
        var report = await EarlyEdits.Run(new Flange(), TestContext.Current.CancellationToken);
        var suppressed = report.Edits.Single(e => e.Edit.Kind == "suppress");
        var below = suppressed.Steps.Where(s => s.Step is "mouth" or "keyed").ToList();
        Assert.Equal(2, below.Count);
        Assert.All(below, s => Assert.True(s.Class == EarlyEdits.Travelling && s.Route.Contains(BuiltIn.MadeFromChangedSelection, StringComparison.Ordinal), $"{s.Step} is {s.Class} ({s.Route})"));
    }
}

[RunsLong(60, "a row of holes, rebuilt after two early edits")]
public sealed class EarlyEditHoleRowTests : EarlyEditTests
{
    private protected override EarlyModel Model { get; } = new HoleRow();
}
