using Kerf.Booleans;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using Dimension = Kerf.Swarf.Core.Values.Dimension;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A Boolean a node only asks a question of (whether a hole's tool reaches behind its face, whether two copies overlap, a
/// nut trap's pockets meet, a mirror fills the solid's own space, a copy reaches its target, a placed part goes into the
/// other, which way Through goes) goes through <see cref="Checks.Ask"/>, so a warning Kerf gives with its answer is kept
/// as the node's and the question takes its safe side, said, never decided quietly by it. Each is shown with the warning
/// forced (<see cref="KerfSeam.Booleans"/>), as no ordinary case meets Kerf 0.10.0-offline.8's
/// <c>geometry.conversion-inexact</c> on a Boolean.
/// </summary>
public sealed class BooleansInNodesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Diagnostic Inexact() =>
        Diagnostic.Warning(Kerf.Geometry.GeometryDiagnostics.ConversionInexact, "Kerf's words: kept past it.").WithValue("largest", 0.002).WithValue("tolerance", 1e-7);

    // Every Boolean a node asks a question of, warned.
    private static IDisposable Warning() => KerfSeam.Booleans(null, Inexact());

    private static async Task<Value> Last(params Node[] nodes)
    {
        var graph = Linked(nodes) with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() };
        return (await new Evaluator().Evaluate(graph, Token))[nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    // Kerf's warning, kept on the node's value once.
    private static void KeptOnce(Value value) => Assert.Single(value.Warnings, w => w.Code == "geometry.conversion-inexact");

    [Fact]
    public void The_rule_of_doubt_is_Kerfs_codes_and_a_fuzzy_value_is_in_doubt()
    {
        // Checks names Kerf's codes as text, as the exported code has no Kerf.Booleans of its own to name: they must be Kerf's.
        static bool Doubts(DiagnosticCode code) => Checks.Doubts([Diagnostic.Warning(code, "Kerf's words.")]);
        Assert.False(Doubts(BooleanDiagnostics.EmptyResult));
        Assert.False(Doubts(BooleanDiagnostics.RetriedWithInputsSwapped));
        Assert.False(Doubts(BooleanDiagnostics.RetriedWithSeparateCrossingVertices));
        Assert.True(Doubts(BooleanDiagnostics.RetriedWithFuzzyTolerance));
        Assert.True(Doubts(Kerf.Geometry.GeometryDiagnostics.ConversionInexact));
        Assert.True(Doubts(new DiagnosticCode("boolean.something-new")));
        Assert.False(Checks.Doubts([]));
    }

    [Fact]
    public void A_Boolean_made_again_to_close_its_gaps_is_no_doubt_only_where_Kerf_says_every_one_is_exact()
    {
        // Kerf 0.11's decision 3088: boolean.made-again-closed carries exact, 1 where the result is as sure as a Boolean
        // never made again (its spheres turned too, where boolean.retried-with-spheres-turned says so); trust it only where
        // none says 0.
        static Diagnostic Closed(double? exact) =>
            exact is { } e ? Diagnostic.Warning(BooleanDiagnostics.MadeAgainClosed, "Made again.").WithValue("exact", e) : Diagnostic.Warning(BooleanDiagnostics.MadeAgainClosed, "Made again.");
        var turned = Diagnostic.Warning(BooleanDiagnostics.RetriedWithSpheresTurned, "Turned.");
        Assert.False(Checks.Doubts([Closed(1)]));
        Assert.False(Checks.Doubts([Closed(1), turned]));
        Assert.True(Checks.Doubts([Closed(0)]));
        Assert.True(Checks.Doubts([Closed(null)]));
        Assert.True(Checks.Doubts([Closed(1), Closed(0)]));
        Assert.True(Checks.Doubts([turned]));
        Assert.True(Checks.Doubts([Closed(1), Diagnostic.Warning(BooleanDiagnostics.RetriedWithFuzzyTolerance, "Fuzzy.")]));
    }

    [Fact]
    public void An_answer_Kerf_failed_or_warned_of_is_never_sure_and_its_warning_is_kept()
    {
        Part a = new Kerf.Modeling.Box(10, 10, 10);
        Part b = new Kerf.Modeling.Box(10, 10, 10).Translated(new Kerf.Geometry.Vector3D(5, 0, 0));
        var plain = Checks.Ask(a.Intersect(b), a.Shape, b.Shape);
        Assert.False(plain.Doubtful);
        Assert.Equal(500, plain.Sure?.Volume ?? 0, 6);
        using (Warning())
        {
            Kerf.Swarf.Core.Warned.Begin();
            var warned = Checks.Ask(a.Intersect(b), a.Shape, b.Shape);
            Assert.True(warned.Doubtful);
            Assert.Null(warned.Sure);
            // In the exported code, it is kept in Warned.Said, once however often it is asked.
            Checks.Ask(a.Intersect(b), a.Shape, b.Shape);
            Assert.Single(Kerf.Swarf.Core.Warned.Said, w => w.Code == "geometry.conversion-inexact");
        }

        var failed = Checks.Ask(Result<Part>.Failure(Diagnostic.Error(new DiagnosticCode("boolean.failed"), "Kerf's words.")), a.Shape, b.Shape);
        Assert.True(failed.Doubtful);
        Assert.Null(failed.Sure);
    }

    [Fact]
    public async Task A_hole_whose_reach_behind_Kerf_left_in_doubt_may_cut_behind_said()
    {
        // A U channel: a hole into the inside of its left wall cuts the right wall too, 45.3 mm³, said. Warned, how much
        // isn't measured, and that it may is said, never nothing.
        var outer = Node("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(20)));
        var inner = Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(20)));
        var raised = Node("op.move", ("shape", Ref(inner)), ("by", Vector(0, 0, 5)));
        var channel = Node("op.cut", ("target", Ref(outer)), ("tool", Ref(raised)));
        var hole = Node("op.hole", ("at", Vector(-10, 0, 12)), ("target", Ref(channel)));
        Assert.StartsWith("Hole 1 also cuts away 45.3", Assert.Single((await Last(outer, inner, raised, channel, hole)).Warnings, w => w.Code == BuiltIn.HoleCutsBehind).Message,
                          StringComparison.Ordinal);
        using (Warning())
        {
            var value = await Last(outer, inner, raised, channel, hole);
            var said = Assert.Single(value.Warnings, w => w.Code == BuiltIn.HoleCutsBehind);
            Assert.StartsWith("Hole 1 may also cut away material behind the face it starts on: this Swarf cuts a hole both ways", said.Message, StringComparison.Ordinal);
            Assert.EndsWith("Swarf couldn't measure it, as Kerf's Boolean that finds it failed or gave a warning that leaves it in doubt (Kerf's warning is shown with this node's).",
                            said.Message, StringComparison.Ordinal);
            KeptOnce(value);
        }
    }

    [Fact]
    public async Task A_hole_whose_sliver_Kerf_left_in_doubt_says_the_whole_as_the_most_it_cut()
    {
        // HoleTests' cross hole beside a shoulder: into a Ø20 shaft's side, so its start face is curved and the sliver
        // under it is taken off what is behind (6.72 mm³ left). Warned on that subtraction alone (the Boolean of what is
        // behind, a few mm³, less the sliver), the sliver isn't taken off: the whole is counted, more than was cut, so the
        // figure is said as the most it can be, never as exact.
        var shaft = Node("part.cylinder", ("diameter", Mm(20)), ("height", Mm(20)));
        var body = Node("part.cylinder", ("diameter", Mm(30)), ("height", Mm(10)));
        var raised = Node("op.move", ("shape", Ref(body)), ("by", Vector(0, 0, 20)));
        var joined = Node("op.join", ("target", Ref(shaft)), ("tool", Ref(raised)));
        var hole = Node("op.hole", ("at", Vector(10, 0, 19)), ("target", Ref(joined)));
        var plain = Assert.Single((await Last(shaft, body, raised, joined, hole)).Warnings, w => w.Code == BuiltIn.HoleCutsBehind);
        Assert.StartsWith("Hole 1 also cuts away 6.7", plain.Message, StringComparison.Ordinal);
        using (KerfSeam.Booleans((a, _) => new Part(a).Volume < 100, Inexact()))
        {
            var value = await Last(shaft, body, raised, joined, hole);
            var said = Assert.Single(value.Warnings, w => w.Code == BuiltIn.HoleCutsBehind);
            Assert.StartsWith("Hole 1 also cuts away up to ", said.Message, StringComparison.Ordinal);
            KeptOnce(value);
        }
    }

    [Fact]
    public async Task Copies_whose_join_Kerf_left_in_doubt_may_add_nothing_said_under_a_code_of_their_own()
    {
        // PatternTests' bosses sunk a Step of 2 into a 10 mm plate: the last 3 lie wholly inside it, said as adding nothing.
        // Warned, whether they do isn't known: said under its own code (swarf.join-unsure), never as the certain
        // swarf.join-nothing, which would claim what Kerf left in doubt.
        var thick = Box(40, 20, 10);
        var boss = Box(4, 4, 4);
        var high = Node("op.move", ("shape", Up), ("by", Vector(-15, 0, 4)));
        Node Row() => Node("op.pattern-line", ("shape", Ref(high)), Dir(10, 0, -2), Spacing(10, 0, -2), ("count", Plain(4)), ("result", Choice("join")), ("target", Ref(thick)));
        Assert.Contains((await Last(thick, boss, high, Row())).Warnings, w => w.Code == BuiltIn.JoinNothing);
        using (Warning())
        {
            var value = await Last(thick, boss, high, Row());
            var said = Assert.Single(value.Warnings, w => w.Code == BuiltIn.JoinMayAddNothing);
            Assert.Contains("may add nothing", said.Message, StringComparison.Ordinal);
            Assert.Contains("as the join Kerf uses to tell failed or gave a warning that leaves it in doubt", said.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(value.Warnings, w => w.Code == BuiltIn.JoinNothing);
        }
    }

    [Fact]
    public async Task Nut_traps_whose_meeting_Kerf_left_in_doubt_may_run_into_one_another_said()
    {
        // Two M3 traps 5 apart along X and 4.5 along Y: their boxes meet (corners 6.58 across along X, flats 5.7 along Y),
        // the pockets don't (6.58 apart across the slanting flats). Plain, nothing is said of it; warned, that they may.
        var plate = Box(30, 30, 10);
        var list = Node("value.list").WithBlocks(Block.Of("items", Node("value.vector", ("x", Mm(-2.5)), ("y", Mm(-2.25)), ("z", Mm(5))),
                                                          Node("value.vector", ("x", Mm(2.5)), ("y", Mm(2.25)), ("z", Mm(5)))));
        var trap = Node("op.hole", ("at", Ref(list)), ("target", Ref(plate)), ("kind", Choice("nut")));
        var plain = await Last(plate, list, trap);
        Assert.IsType<PartValue>(plain);
        Assert.DoesNotContain(plain.Warnings, w => w.Code == NutTraps.OverlapUnsure);
        using (Warning())
        {
            var value = await Last(plate, list, trap);
            Assert.IsType<PartValue>(value);
            var said = Assert.Single(value.Warnings, w => w.Code == NutTraps.OverlapUnsure);
            Assert.StartsWith("Swarf couldn't tell whether the pockets of holes 1 and 2 run into one another: Kerf's Boolean", said.Message, StringComparison.Ordinal);
            Assert.Contains("two M3 nuts can't both go in and be held", said.Message, StringComparison.Ordinal);
            KeptOnce(value);
        }
    }

    [Fact]
    public async Task Copies_whose_overlap_Kerf_left_in_doubt_may_overlap_said()
    {
        var cube = Box(10, 10, 10);
        var row = Node("op.pattern-line", ("shape", Ref(cube)), ("count", Plain(4)), ("spacing", Mm(5)), ("result", Choice("new")));
        using (Warning())
        {
            var value = await Last(cube, row);
            Assert.Equal(2500, PartOf(value).Volume, 6);
            var said = Assert.Single(value.Warnings, w => w.Code == BuiltIn.CopiesOverlap);
            // The joined copies' volume says some overlap; which, Kerf's Booleans left in doubt.
            Assert.Equal("Some of the pattern's copies overlap each other, so they are joined where they meet. Which of them do isn't known, as Kerf's Boolean that finds " +
                         "it failed or gave a warning that leaves it in doubt for numbers 1 and 2, 2 and 3, 3 and 4 (counting the solid itself as number 1).", said.Message);
            KeptOnce(value);
        }
    }

    [Fact]
    public async Task A_pair_of_copies_Kerf_left_in_doubt_is_said_beside_those_found()
    {
        // Cubes k = 1..4 span x = 5k - 10 to 5k: only the Boolean of copies 3 and 4 (both from x = 5 on) is warned. The pairs
        // found are said as before, and the doubted one beside them, never dropped nor counted as overlapping.
        var cube = Box(10, 10, 10);
        var row = Node("op.pattern-line", ("shape", Ref(cube)), ("count", Plain(4)), ("spacing", Mm(5)), ("result", Choice("new")));
        using (KerfSeam.Booleans((a, b) => Math.Min(a.Bounds().Value.Minimum.X, b.Bounds().Value.Minimum.X) > 4, Inexact()))
        {
            var value = await Last(cube, row);
            var said = Assert.Single(value.Warnings, w => w.Code == BuiltIn.CopiesOverlap);
            Assert.StartsWith("The pattern's copies overlap each other: numbers 1 and 2, 2 and 3 by 5 mm", said.Message, StringComparison.Ordinal);
            Assert.EndsWith("so they are joined where they meet. Whether numbers 3 and 4 overlap too isn't known, as Kerf's Boolean that finds it failed or gave a " +
                            "warning that leaves it in doubt.", said.Message, StringComparison.Ordinal);
            KeptOnce(value);
        }
    }

    [Fact]
    public async Task A_mirror_whose_sameness_Kerf_left_in_doubt_may_be_the_solid_itself_said()
    {
        var box = Box(10, 10, 10);
        var mirror = Node("op.mirror", ("shape", Ref(box)), ("plane", PlaneOf("YZ")), ("result", Choice("join")), ("target", Ref(box)));
        using (Warning())
        {
            var value = await Last(box, mirror);
            var said = Assert.Single(value.Warnings, w => w.Code == BuiltIn.MirrorSame);
            Assert.StartsWith("The mirror may be the solid itself: it has the solid's volume and box, and whether it fills the same space", said.Message, StringComparison.Ordinal);
            KeptOnce(value);
        }

        // About its side, its box differs, so no Boolean is asked and nothing is said.
        var aside = Node("op.mirror", ("shape", Ref(box)), ("plane", PlaneOf("YZ", 5)), ("result", Choice("join")), ("target", Ref(box)));
        using (Warning())
        {
            Assert.DoesNotContain((await Last(box, aside)).Warnings, w => w.Code == BuiltIn.MirrorSame);
        }
    }

    [Fact]
    public async Task A_copy_whose_meeting_its_target_Kerf_left_in_doubt_may_cut_nothing_said()
    {
        // The guide's row of 4 mm holes in an 80 mm plate, 17.8 apart from x = -30: the fifth, at x = 41.2, straddles the
        // plate's end, its centre off it, so what it shares with the plate decides. Plain, it cuts; warned, it may not.
        var plate = Box(80, 20, 4);
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(10)), ("align", Choice("centre")));
        var moved = Node("op.move", ("shape", Up), ("by", Vector(-30, 0, 0)));
        var row = Node("op.pattern-line", ("shape", Up), Dir(17.8, 0, 0), Spacing(17.8, 0, 0), ("count", Plain(5)), ("result", Choice("cut")), ("target", Ref(plate)));
        Assert.DoesNotContain((await Last(plate, pin, moved, row)).Warnings, w => w.Code == BuiltIn.CutMissed);
        using (Warning())
        {
            var value = await Last(plate, pin, moved, row);
            var said = Assert.Single(value.Warnings, w => w.Code == BuiltIn.CutMissed);
            Assert.StartsWith("1 of the pattern's 5 may cut nothing (counting the solid itself as number 1): the last, number 5. Whether it reaches the target isn't known",
                              said.Message, StringComparison.Ordinal);
            KeptOnce(value);
        }
    }

    [Fact]
    public async Task A_placed_part_whose_overlap_Kerf_left_in_doubt_may_overlap_said()
    {
        var box = Box(40, 20, 10);
        var lid = Box(30, 16, 4);
        var away = Node("op.move", ("shape", Ref(lid)), ("by", Vector(100, 50, 20)));
        var place = Node(BuiltIn.PlaceAgainst, ("face", Select("select.faces", Ref(away), ".GroupBy(Axis.Z).First()")),
                         ("against", Select("select.faces", Ref(box), ".GroupBy(Axis.Z).Last()")));
        Assert.DoesNotContain((await Last(box, lid, away, place)).Warnings, w => w.Code == Placing.Overlaps);
        using (Warning())
        {
            var value = await Last(box, lid, away, place);
            var said = Assert.Single(value.Warnings, w => w.Code == Placing.Overlaps);
            Assert.StartsWith("Whether the placed part goes into the part it is placed against isn't known", said.Message, StringComparison.Ordinal);
            KeptOnce(value);
        }
    }

    [Fact]
    public async Task A_through_judged_from_a_Boolean_Kerf_warned_of_is_cut_as_judged_and_said_unsure()
    {
        var box = Box(40, 40, 20);
        var square = Rect(10, 10).WithArgument("plane", PlaneOf("XY", 10));
        var through = Node("op.extrude", ("profile", Ref(square)), ("extent", Choice("through")), ("taper", Deg(0)), ("result", Choice("cut")), ("target", Ref(box)));
        Assert.DoesNotContain((await Last(box, square, through)).Warnings, w => w.Code == FeatureDepth.ThroughUnsure);
        using (Warning())
        {
            var value = await Last(box, square, through);
            Assert.Equal(32000 - 2000, PartOf(value).Volume, 6);
            var said = Assert.Single(value.Warnings, w => w.Code == FeatureDepth.ThroughUnsure);
            Assert.Equal(FeatureDepth.ThroughUnsureSaid, said.Message);
            // Kerf's warning once, and met once: the material in line is judged once, never asked again for what to say.
            Assert.Equal(1, Assert.Single(value.Warnings, w => w.Code == "geometry.conversion-inexact").Count);
        }
    }

    [Fact]
    public void The_exported_drawings_unions_and_regions_keep_Kerfs_warnings()
    {
        // The exported program's own helpers keep what Kerf warns of each union and of the regions (in Warned.Said), as the
        // node keeps them on its value.
        Assert.Contains("Warned.Kept(level[2 * i].Add(level[2 * i + 1])).Value", BuiltIn.ImportsExportedCode, StringComparison.Ordinal);
        Assert.Contains("Warned.Kept(FindRegions(", BuiltIn.ImportsExportedCode, StringComparison.Ordinal);
    }

    [Fact]
    public void Gathering_within_a_nodes_work_is_refused_as_it_would_say_each_warning_twice()
    {
        // Outside a node it gathers; within one, both of Kerf's scopes would capture what a shorthand raises.
        Assert.Equal(1, KerfWarnings.Gathered(() => 1).Value);
        var refused = Assert.Throws<InvalidOperationException>(() => KerfWarnings.Around(() =>
        {
            KerfWarnings.Gathered(() => 1);
            return new NumberValue(1, Dimension.None);
        }));
        Assert.Contains("said twice", refused.Message, StringComparison.Ordinal);

        // A node's work within another's (a sketch's solve in its node) still runs, and says each warning once.
        using (KerfSeam.Adding(Inexact()))
        {
            Part box = new Kerf.Modeling.Box(10, 10, 10);
            var value = KerfWarnings.Around(() => KerfWarnings.Around(() =>
            {
                Export.SolidMesh.Triangulated(box.Shape);
                return new PartValue(box);
            }));
            KeptOnce(value);
        }
    }
}
