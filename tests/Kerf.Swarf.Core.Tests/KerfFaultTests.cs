using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A bug in Kerf said as one (C10; Kerf 0.10.0-offline.14, its decision 12304): a failure holding <c>engine.fault</c> is
/// never put down to the maker's size, and where the fault came in a step after the size asked, the size asked's own
/// failure is said first, then the notice, then the fault, each once, in the detail every place that shows an error shows.
/// No input is known to make Kerf fault, so the faults here are Kerf's own diagnostic of a planted exception
/// (<c>Diagnostic.FromException</c>), and the words of the failures around them are Kerf's composer's.
/// </summary>
public sealed class KerfFaultTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Diagnostic Error(string code, string words) => Diagnostic.Error(new DiagnosticCode(code), words);

    // A fault as Swarf reads one Kerf let out unmarked: kerf.engine-fault, from an exception of a bug's kind (KerfMarks).
    private static Diagnostic Fault() => Kerf.Swarf.Core.KerfMarks.DiagnosticOf(new NullReferenceException("planted in a test"));

    private const string Own = "The corner at (10, 0, 0) can't be filleted with a radius of 1E-09: its arc would be 1.57E-09 long, shorter than the tolerance of 1E-06.";
    private const string Notice = "While trying a larger radius (2E-06) at the corner at (10, 0, 0), the kernel met a fault (a bug); its details follow.";

    private static int Count(string text, string part) => (text.Length - text.Replace(part, "", StringComparison.Ordinal).Length) / part.Length;

    [Fact]
    public void Kerfs_fault_is_its_code()
    {
        // The code Swarf reads is the one Kerf gives a bug's exception, so planting one here is what Kerf would send.
        Assert.Equal(KerfFaults.Fault, Fault().Code.Value);
        Assert.True(Kerf.Swarf.Core.KerfMarks.BugKind(new NullReferenceException()));
    }

    [Fact]
    public void A_fault_after_the_radius_asked_is_said_after_its_own_failure_in_order_and_once()
    {
        var fault = Fault();
        // Kerf's wire fillet names no shape on its notice (WireFillet.Composed), only its words.
        var kerf = ErrorValue.From([Error("modeling.fillet-failed", Own), Error("modeling.fillet-interrupted", Notice), fault]);

        // The size asked's own failure is the error: its code, and its words first.
        Assert.Equal("modeling.fillet-failed", kerf.Code);
        Assert.Equal($"{Own} {Notice} {fault.Message}", kerf.Detail);
        Assert.Equal(1, Count(kerf.Detail!, fault.Message));
        Assert.Empty(kerf.Where);

        var said = Explain.Error("sketch.round-corners", "Round corners", null, kerf);
        // Its own failure in a maker's words, then the fault; and what to try about each.
        Assert.StartsWith("A rounding of radius this is too large for some of the sketch's corners", said.Message, StringComparison.Ordinal);
        Assert.Contains(" While this was looked into further, Kerf met a fault of its own, a bug in Kerf", said.Message, StringComparison.Ordinal);
        Assert.StartsWith("Make the radius smaller", said.Try, StringComparison.Ordinal);
        Assert.Contains("report", said.Try, StringComparison.Ordinal);
        Assert.Equal(kerf.Detail, said.Detail);
    }

    [Fact]
    public void A_fault_in_the_size_asked_is_the_failure_and_never_says_to_try_a_smaller_size()
    {
        var fault = Fault();
        // Kerf.Modeling's 3D fillet words a kernel fault as any failure, advising a smaller radius (its Shape3D; K-39 sorted
        // only the 2D ones: request 63). Kept beneath as Kerf's, first, and answered in the message.
        var own = "The fillet with a radius of 2 failed; try a smaller radius, or MaxFillet to find the largest that works.";
        var kerf = ErrorValue.From([Error("modeling.fillet-failed", own), fault]);
        Assert.Equal($"{own} {fault.Message}", kerf.Detail);

        // A 3D fillet's row would say "try a smaller size"; a fault is said as Kerf's, for any operation.
        foreach (var (operation, display, noun) in new[] { ("op.fillet", "Fillet", "fillet"), ("op.chamfer", "Chamfer", "chamfer"), ("sketch.round-corners", "Round corners", "rounding"), ("op.shell", "Shell", "shell") })
        {
            var said = Explain.Error(operation, display, null, kerf);
            // The sentence answering Kerf's advice of a smaller size, where Kerf's words may give it (a 3D fillet's or
            // chamfer's code); Round corners' wire fillet says the fault plainly and advises none.
            var answered = noun == "rounding" ? "" : " No size Kerf's words below suggest is known to help.";
            Assert.Equal($"Kerf couldn't build this {noun}: it met a fault of its own, a bug in Kerf, not a problem with your model.{answered}", said.Message);
            Assert.StartsWith("Please report it, with the file", said.Try, StringComparison.Ordinal);
            Assert.DoesNotContain("smaller", said.Message + said.Try, StringComparison.OrdinalIgnoreCase);
        }

        // Kerf's fault alone, from any operation, the same.
        var bare = Explain.Error("op.loft", "Loft", null, ErrorValue.From(fault));
        Assert.StartsWith("Kerf couldn't build this loft: it met a fault of its own, a bug in Kerf, not a problem with your model.", bare.Message, StringComparison.Ordinal);
        Assert.Equal(fault.Message, bare.Detail);
    }

    [Fact]
    public void The_kernels_composed_failure_keeps_its_own_code_first_and_its_places_alone()
    {
        // The kernel's 2D fillet and chamfer compose theirs alike, with fillet.interrupted; Swarf meets them only through
        // Kerf.Modeling's 2D chamfer, which it doesn't call, so this is any way in.
        var fault = Fault();
        var corner = global::Kerf.Construction.ShapeFactory.VertexAt(new Point3D(0, 0, 0)).AsShape();
        var tried = global::Kerf.Construction.ShapeFactory.VertexAt(new Point3D(10, 0, 0)).AsShape();
        var own = "A fillet of radius 1E-09 couldn't be built at the corner at (0, 0, 0): the kernel's 2D fillet and chamfer builder failed there without saying why.";
        var kerf = ErrorValue.From([Error("fillet.failed", own).WithShapes([corner]),
                                    Error("fillet.interrupted-by-fault", "While trying a larger size (a fillet of radius 1E-07) at the corner at (10, 0, 0), the kernel met a fault (a bug); its details follow.").WithShapes([tried]),
                                    fault]);
        Assert.Equal("fillet.failed", kerf.Code);
        Assert.StartsWith(own + " While trying a larger size", kerf.Detail, StringComparison.Ordinal);
        Assert.EndsWith(fault.Message, kerf.Detail, StringComparison.Ordinal);
        Assert.Equal("a corner at (0, 0, 0) mm", Assert.Single(kerf.Where).Description);
    }

    [Fact]
    public void A_failure_with_no_fault_is_said_as_it_always_was()
    {
        // A 3D fillet too large: Kerf's entries after the first name its edges and carry its figure, said by the table.
        var kerf = ErrorValue.From([Error("modeling.fillet-failed", "The fillet failed."), Error("fillet.too-large", "Too large.")]);
        Assert.Equal("The fillet failed.", kerf.Detail);
        var said = Explain.Error("op.fillet", "Fillet", null, kerf);
        Assert.Contains("is too large for", said.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("bug", said.Message + said.Try, StringComparison.Ordinal);
    }

    // ----- Swarf's own search for a chamfer that fits

    // The top's four edges, whose corners refuse a chamfer too long (from Kerf 0.12 one edge's is built past the face's end).
    private static Node Chamfer(Node box, double length, double second) =>
        Node("op.chamfer", ("edges", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()")), ("kind", Choice("two-lengths")),
             ("length", Mm(length)), ("face", Select("select.faces", Ref(box), ".GroupBy(Axis.Z).Last()")), ("second", Mm(second)));

    // A Kerf result planted where Swarf reads it (KerfSeam.Faults), at one site, by how many that site has seen.
    private static async Task<(Value Value, int Seen)> Run(string site, Func<int, IReadOnlyList<Diagnostic>?> plant, params Node[] nodes)
    {
        var seen = 0;
        using (KerfSeam.Faults((at, n) => at == site ? plant(seen = n) : null))
        {
            var value = (await new Evaluator().Evaluate(Graph.Of(nodes), Token))[nodes[^1].Id];
            return (value, seen);
        }
    }

    private static async Task<(ErrorValue Error, int Builds)> Planted(Func<int, IReadOnlyList<Diagnostic>?> plant)
    {
        var box = Box(20, 20, 20);
        var (value, seen) = await Run("chamfer", plant, box, Chamfer(box, 2, 25));
        return (Assert.IsType<ErrorValue>(value), seen);
    }

    [Fact]
    public async Task A_chamfer_that_faults_is_never_searched_for_a_figure_that_fits()
    {
        // Without a fault, the Second length too long is said with the most that fits, found by trying.
        var (plain, tries) = await Planted(_ => null);
        Assert.StartsWith("The Second length, 25 mm, is too long", plain.Message, StringComparison.Ordinal);
        Assert.True(tries > 2);

        // The chamfer asked faulting is Kerf's bug, not a figure too long, and nothing is tried.
        var fault = Fault();
        var (faulted, builds) = await Planted(_ => [fault]);
        Assert.Equal(1, builds);
        Assert.Equal(KerfFaults.Fault, faulted.Code);
        Assert.StartsWith("Kerf couldn't build this chamfer: it met a fault of its own, a bug in Kerf, not a problem with your model.", faulted.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_fault_while_searching_ends_the_search_and_is_said_after_the_chamfers_own_failure()
    {
        var fault = Fault();
        var (error, builds) = await Planted(n => n == 3 ? [fault] : null);
        Assert.Equal(3, builds);
        // The chamfer asked's own failure first (Kerf's), then Swarf's notice of the trial, then the fault, once.
        Assert.Equal("modeling.chamfer-failed", error.Code);
        Assert.Contains(" While Swarf tried a chamfer of 2 and 0.01 mm, to find the most that fits, Kerf met a fault (a bug); its details follow. ", error.Detail, StringComparison.Ordinal);
        Assert.EndsWith(fault.Message, error.Detail, StringComparison.Ordinal);
        Assert.Equal(1, Count(error.Detail!, fault.Message));
        // Kerf's own failure of 2 and 25, said by both figures: Kerf's limit is of whichever length it found too large.
        // Kerf 0.12 refuses the top's four edges as a chamfer it couldn't make round them (fillet.no-starting-solution), not
        // as one too large for an edge.
        Assert.StartsWith("The chamfer couldn't be made on all 4 of its edges (edges 1, 5, 9 and 11) with lengths of 2 mm and 25 mm. While this was looked into further, Kerf met a fault of its own, a bug in Kerf",
                          error.Message, StringComparison.Ordinal);
        Assert.EndsWith("And report Kerf's fault, with the file.", error.Try, StringComparison.Ordinal);
        Assert.DoesNotContain("most that fits is", error.Message, StringComparison.Ordinal);
    }

    // ----- A taper's judgement and searches

    // Kerf.Modeling's failure of an extrusion that met a fault, as it gives it.
    private static Diagnostic[] ExtrudeFault(Diagnostic fault) => [Error("modeling.extrude-failed", "The extrusion failed: a fault."), fault];

    private static Node Tapered(Node profile, double distance, double taper) =>
        Node("op.extrude", ("profile", Ref(profile)), ("distance", Mm(distance)), ("taper", Deg(taper)), ("result", Choice("new")));

    [Fact]
    public async Task A_taper_asked_that_faults_is_Kerfs_bug_not_a_taper_to_make_smaller()
    {
        // The reviewer's case: a 20 by 10 rectangle 10 long at 5°, which builds; Kerf faulting on the taper asked.
        var fault = Fault();
        var rect = Rect(20, 10);
        var (value, seen) = await Run("taper", n => n == 1 ? ExtrudeFault(fault) : null, rect, Tapered(rect, 10, 5));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Equal(1, seen); // nothing searched
        Assert.Equal("modeling.extrude-failed", error.Code);
        Assert.StartsWith("Kerf couldn't build this extrusion: it met a fault of its own, a bug in Kerf, not a problem with your model.", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("smaller", error.Message + error.Try, StringComparison.OrdinalIgnoreCase);
        Assert.Equal($"The extrusion failed: a fault. {fault.Message}", error.Detail);
    }

    [Fact]
    public async Task A_fault_in_a_taper_trial_ends_the_search_after_the_tapers_own_failure()
    {
        // 20 by 10 leaning in 30° over 10 mm: the outline closes, in the plane; the search confirms its advice by building,
        // and Kerf faults on that build.
        var fault = Fault();
        var rect = Rect(20, 10);
        var (plain, _) = await Run("taper", _ => null, rect, Tapered(rect, 10, 30));
        Assert.StartsWith("A taper of 30° over a Distance of 10 mm can't be made", Assert.IsType<ErrorValue>(plain).Message, StringComparison.Ordinal);

        var (value, seen) = await Run("taper", n => n == 1 ? ExtrudeFault(fault) : null, rect, Tapered(rect, 10, 30));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Equal(1, seen);
        Assert.Equal("swarf.taper-closes", error.Code);
        Assert.StartsWith("A taper of 30° over a Distance of 10 mm can't be made: ", error.Message, StringComparison.Ordinal);
        Assert.EndsWith("While this was looked into further, Kerf met a fault of its own, a bug in Kerf; its words below say what was being tried.", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("at most", error.Message + error.Try, StringComparison.Ordinal); // no figure from a search cut short
        Assert.Equal("Please report it, with the file: Kerf's words below are for the report.", error.Try);
        Assert.Contains("While Swarf tried a taper of ", error.Detail, StringComparison.Ordinal);
        Assert.EndsWith(fault.Message, error.Detail, StringComparison.Ordinal);
        Assert.Equal(1, Count(error.Detail!, fault.Message));
    }

    [Fact]
    public async Task A_fault_in_a_face_tapered_alone_is_never_a_face_that_cant_be()
    {
        // Kerf failing the taper asked (OCCT's own failure, planted), and faulting on a face tapered alone to name it.
        var fault = Fault();
        var rect = Rect(20, 10);
        var notBuilt = new[] { Error("modeling.extrude-failed", "The extrusion failed.") };
        using (KerfSeam.Faults((site, n) => (site, n) switch { ("taper", 1) => notBuilt, ("taper-face", 1) => ExtrudeFault(fault), _ => null }))
        {
            var extrude = Tapered(rect, 10, 5);
            var error = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(Graph.Of(rect, extrude), Token))[extrude.Id]);
            Assert.Equal("swarf.taper-closes", error.Code);
            Assert.StartsWith("A taper of 5° over a Distance of 10 mm can't be made: Kerf couldn't build the tapered sides. While this was looked into further", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("free-form", error.Message, StringComparison.Ordinal);
            Assert.StartsWith("The extrusion failed. While Swarf tried a face of the profile tapered alone", error.Detail, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_fault_in_a_question_the_judgement_asks_ends_it()
    {
        // The offset of the outline the judgement of the taper asked asks first: no figure of its own, so the work is said
        // to be unfinished, with the step and the fault.
        var fault = Fault();
        var rect = Rect(20, 10);
        var (value, _) = await Run("question", n => n == 1 ? [Error("modeling.offset-failed", "The offset failed."), fault] : null, rect, Tapered(rect, 10, 5));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Equal(KerfFaults.Interrupted, error.Code);
        Assert.StartsWith("Swarf couldn't finish the extrusion: Kerf met a fault of its own, a bug in Kerf", error.Message, StringComparison.Ordinal);
        Assert.StartsWith("While Swarf tried an offset or other step it asked of Kerf, to judge the result, Kerf met a fault (a bug); its details follow. ", error.Detail, StringComparison.Ordinal);
    }

    // ----- A pattern's step that stands its copies apart

    private static Node Row(Node cube, double count, double spacing) =>
        Node("op.pattern-line", ("shape", Ref(cube)), ("count", Plain(count)), ("spacing", Mm(spacing)), ("spacing-is", Choice("between")), ("result", Choice("new")));

    // A check made after the node built that met a bug in Kerf: the part kept, the warning as serious as an error, under
    // Swarf's notice's code, with the fault's words beneath (the owner's ruling of 1 December 2026).
    private static Notice Grave(Value value, string message, Diagnostic fault)
    {
        Assert.True(value is PartValue, value is ErrorValue e ? $"{e.Code}: {e.Message} | {e.Detail}" : value.Summary);
        var grave = Assert.Single(value.Warnings, w => w.Grave);
        Assert.Equal(KerfFaults.Interrupted, grave.Code);
        Assert.Equal(message, grave.Message);
        Assert.StartsWith("While Swarf tried ", grave.Detail, StringComparison.Ordinal);
        Assert.EndsWith(fault.Message, grave.Detail, StringComparison.Ordinal);
        Assert.Equal(1, Count(grave.Detail!, fault.Message));
        return grave;
    }

    [Fact]
    public async Task A_fault_in_a_patterns_check_keeps_the_pattern_and_warns_as_seriously_as_an_error()
    {
        var cube = Box(10, 10, 10);
        var fault = Fault();
        var (value, _) = await Run("boolean", n => n == 1 ? [Error("boolean.failed", "The Boolean failed."), fault] : null, cube, Row(cube, 4, 5));
        Grave(value, "This pattern's copies overlap each other: their joined volume is less than theirs together. Which of them do, and what stands them apart, isn't known: a check on it met a bug in Kerf. Report Kerf's fault.", fault);
        // Nothing downstream is told they're clear: no overlap warning says a step that stands them apart.
        Assert.DoesNotContain(value.Warnings, w => w.Code == BuiltIn.CopiesOverlap);

        // A fault in the search for the step that stands them apart (its last Boolean, after the check that finds which
        // copies overlap): the same, and no step is given.
        var (_, booleans) = await Run("boolean", _ => null, cube, Row(cube, 4, 5));
        var (searched, _) = await Run("boolean", n => n == booleans ? [Error("boolean.failed", "The Boolean failed."), fault] : null, cube, Row(cube, 4, 5));
        var grave = Grave(searched, "This pattern's copies overlap each other: their joined volume is less than theirs together. Which of them do, and what stands them apart, isn't known: a check on it met a bug in Kerf. Report Kerf's fault.", fault);
        Assert.Contains(" apart overlap, to find a step that stands them apart, Kerf met a fault (a bug)", grave.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_doubtful_step_is_never_called_least()
    {
        // The Booleans of the search for a step that stands them apart left in doubt (a copy moved by other than the
        // Spacing's multiples): overlapping is taken, the safe side, so the step found, which Kerf surely clears, isn't
        // known to be the least, and is said so.
        var cube = Box(10, 10, 10);
        static bool Searched(Kerf.Topology.Shape a, Kerf.Topology.Shape b) => Math.Abs(Math.IEEERemainder(b.Bounds().Value.Minimum.X + 5, 5)) > 1e-6;
        using (KerfSeam.Booleans(Searched, Diagnostic.Warning(new DiagnosticCode("boolean.retried-with-fuzzy-tolerance"), "Kerf's words: made again.")))
        {
            var pattern = Row(cube, 4, 5);
            var row = (await new Evaluator().Evaluate(Graph.Of(cube, pattern), Token))[pattern.Id];
            var said = Assert.Single(row.Warnings, w => w.Code == BuiltIn.CopiesOverlap);
            Assert.StartsWith("A Spacing of 10 mm stands them apart (Kerf left some spacings Swarf tried on the way in doubt, so a smaller one may too).", said.Try, StringComparison.Ordinal);
            Assert.DoesNotContain("least", said.Try, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_fault_in_a_holes_check_of_what_it_cuts_behind_keeps_the_hole()
    {
        // A U channel: a hole into the inside of its left wall cuts the right wall too, which the check finds; Kerf faulting
        // on its first Boolean keeps the hole and says what isn't known.
        var fault = Fault();
        var outer = Node("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(20)));
        var inner = Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(20)));
        var raised = Node("op.move", ("shape", Ref(inner)), ("by", Vector(0, 0, 5)));
        var channel = Node("op.cut", ("target", Ref(outer)), ("tool", Ref(raised)));
        var hole = Node("op.hole", ("at", Vector(-10, 0, 12)), ("target", Ref(channel)));
        Value value;
        using (KerfSeam.Faults((site, n) => site == "boolean" && n == 1 ? [Error("boolean.failed", "The Boolean failed."), fault] : null))
        {
            var graph = Linked(outer, inner, raised, channel, hole) with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() };
            value = (await new Evaluator().Evaluate(graph, Token))[hole.Id];
        }

        Grave(value, "A check on this hole met a bug in Kerf, so what it cuts behind the face it starts on isn't known. Report Kerf's fault.", fault);
        Assert.DoesNotContain(value.Warnings, w => w.Code == BuiltIn.HoleCutsBehind);
    }

    [Fact]
    public async Task A_fault_in_a_nut_traps_check_of_its_pockets_keeps_the_traps()
    {
        // Two M3 traps 6.93 apart on a slant, whose pockets' boxes meet though the pockets don't (each reaches 3.05 towards the
        // other), so whether they do is asked of Kerf; Kerf faulting on it, so it isn't known, and the traps are cut all
        // the same.
        var fault = Fault();
        var plate = Box(30, 30, 10);
        var list = Node("value.list").WithBlocks(Block.Of("items", Node("value.vector", ("x", Mm(-2.5)), ("y", Mm(-2.4)), ("z", Mm(5))), Node("value.vector", ("x", Mm(2.5)), ("y", Mm(2.4)), ("z", Mm(5)))));
        var hole = Node("op.hole", ("at", Ref(list)), ("target", Ref(plate)), ("kind", Choice("nut")));
        var graph = Linked(plate, list, hole) with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() };
        using (KerfSeam.Faults((site, n) => site == "boolean" && n == 1 ? [Error("boolean.failed", "The Boolean failed."), fault] : null))
        {
            var value = (await new Evaluator().Evaluate(graph, Token))[hole.Id];
            Grave(value, "A check on this nut trap met a bug in Kerf, so whether the traps' pockets and slots run into one another isn't known. Report Kerf's fault.", fault);
        }
    }

    // ----- The rule itself

    [Fact]
    public void An_exception_of_a_bugs_kind_is_never_a_size()
    {
        // Of a bug's kind thrown inside Kerf (a type of the test's in Kerf's namespace stands in for Kerf's code), a bug in
        // Kerf; of the same kind thrown in Swarf's own code, or never thrown, Swarf's, never Kerf's (KerfFaults.Whose,
        // FaultOfTests); of no bug's kind, Kerf's refusal.
        static Exception Caught(Action thrower)
        {
            try
            {
                thrower();
            }
            catch (Exception e)
            {
                return e;
            }

            throw new InvalidOperationException("Nothing was thrown.");
        }

        Assert.True(KerfFaults.IsKerfBug(Caught(Kerf.Testing.Inside.Thrower.OutOfRange)));
        Assert.False(KerfFaults.IsKerfBug(Caught(() => throw new ArgumentOutOfRangeException("index"))));
        Assert.False(KerfFaults.IsKerfBug(new ArgumentOutOfRangeException("index")));
        Assert.False(KerfFaults.IsKerfBug(Caught(Kerf.Testing.Inside.Thrower.Refusal)));
        Assert.False(KerfFaults.IsKerfBug(new ArgumentException("a size")));
        var asked = KerfFaults.Of(new ArgumentOutOfRangeException("index"), "the thread's shape", asked: true);
        Assert.Equal(KerfFaults.Fault, Assert.Single(asked.Diagnostics).Code.Value);
        Assert.StartsWith("Kerf couldn't build this thread: it met a fault of its own", Explain.Error("op.thread", "Thread", null, ErrorValue.Of(asked)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_refusal_whose_search_met_a_fault_says_it_after_its_own_words()
    {
        var fault = Fault();
        var later = new KerfFaulted("a taper of 2° over 10 mm, to find what fits", [Error("modeling.extrude-failed", "x"), fault], asked: false);
        var refused = Assert.IsType<Refused>(later.After(new Refused("swarf.taper-closes", "A taper of 30° can't be made: it closes.", "Make it smaller.") { Detail = "Kerf's words." }));
        var error = ErrorValue.Of(refused);
        Assert.Equal("swarf.taper-closes", error.Code);
        Assert.Equal($"A taper of 30° can't be made: it closes. {Explain.Interrupted}", error.Message);
        Assert.Equal($"Make it smaller. {Explain.ReportAfter}", error.Try);
        Assert.Equal($"Kerf's words. {later.Notice.Message} {fault.Message}", error.Detail);
        // Without a fault, a refusal is as it was.
        Assert.Equal("A taper of 30° can't be made: it closes.", ErrorValue.Of(new Refused("swarf.taper-closes", "A taper of 30° can't be made: it closes.")).Message);
        // Where the figure asked met the fault, it is the fault itself, never a refusal.
        Assert.IsType<KerfFaulted>(new KerfFaulted("x", [fault], asked: true).After(new Refused("c", "s")));
    }

    // ----- Round corners of a sketch with a round hole (Kerf 0.10.0-offline.14, its decision 12304)

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task A_plate_with_a_round_hole_rounds_its_corners_and_keeps_the_hole(double radius)
    {
        // On offline.13 this failed ("Vertex must connect exactly two edges", the circle's seam); a seam is no corner, so the
        // square's four corners are rounded and the hole of 3 is left whole: 400 - 4r²(1 - π/4) - 9π.
        var plate = Sketch(Sketching.Starters.Rectangle(20, 20) + "\ncircle hole (0, 0) 3\nfix hole");
        var rounded = Node("sketch.round-corners", ("sketch", Ref(plate)), ("radius", Mm(radius)));
        var value = (await new Evaluator().Evaluate(Graph.Of(plate, rounded), Token))[rounded.Id];
        // The drawing gives two faces, the plate with its hole and the disc that fills it, each rounded where it has corners.
        var faces = Assert.IsType<SketchValue>(value).Sketch.Faces().OrderByDescending(f => f.Area).ToList();
        Assert.Equal(2, faces.Count);
        Assert.Single(faces[0].InnerWires());
        Assert.Equal(400 - 4 * radius * radius * (1 - Math.PI / 4) - 9 * Math.PI, faces[0].Area, 6);
        Assert.Equal(9 * Math.PI, faces[1].Area, 6);
    }

    [Fact]
    public void A_ring_left_in_doubt_says_so_and_never_blames_copies_further_apart()
    {
        // A ring whose solid spans half a turn or more has no proved turn; where Kerf left a Boolean in doubt, no turn is
        // given, and the doubt is the reason said, not copies meeting copies further apart.
        var doubted = new Checks.Overlapping("They overlap.", null, [(1, 2)], Unsure: true) { InDoubt = true };
        Assert.StartsWith("Kerf left a Boolean in doubt while Swarf looked for a turn that stands every pair of copies apart, and no turn is given",
                          BuiltIn.RingApart(doubted, 30, 4), StringComparison.Ordinal);
        Assert.StartsWith("The copies meet copies other than their neighbours", BuiltIn.RingApart(doubted with { InDoubt = false }, 30, 4), StringComparison.Ordinal);

        // A turn found is one that clears, never the least, and with no "as the solid spans" clause, doubt or none.
        var found = new Checks.Overlapping("They overlap.", new Checks.Clearing(40, true, (_, _) => true) { InDoubt = true }, [(1, 2)]) { InDoubt = true };
        var said = BuiltIn.RingApart(found, 30, 4);
        Assert.StartsWith("A turn of 40° between copies stands them apart", said, StringComparison.Ordinal);
        Assert.DoesNotContain("least", said, StringComparison.Ordinal);
        Assert.DoesNotContain("spans", said, StringComparison.Ordinal);

        // A row's step found in doubt: one that clears, not the least.
        var row = new Checks.Overlapping("They overlap.", new Checks.Clearing(10, true, (_, _) => true) { InDoubt = true }, [(1, 2)]);
        Assert.Equal("A Spacing of 10 mm stands them apart (Kerf left some spacings Swarf tried on the way in doubt, so a smaller one may too).", Values.InWords.Plain(BuiltIn.RowApart(row, 5, 4, false)));
        Assert.Equal("The least Spacing that stands them apart is 10 mm.", Values.InWords.Plain(BuiltIn.RowApart(row with { Clear = row.Clear! with { InDoubt = false } }, 5, 4, false)));
    }

    // ----- A thread's and a nut trap's cuts, and a thread's chamfer

    private static async Task<ErrorValue> Faulted(string site, Graph graph)
    {
        using (KerfSeam.Faults((at, n) => at == site && n == 1 ? [Error("modeling.cut-failed", "The cut failed: a fault."), Fault()] : null))
        {
            var value = (await new Evaluator().Evaluate(graph, Token))[graph.Nodes[^1].Id];
            return Assert.IsType<ErrorValue>(value);
        }
    }

    [Fact]
    public async Task A_fault_cutting_a_thread_or_a_nut_trap_or_making_a_threads_chamfer_is_Kerfs_bug()
    {
        // A bolt: a head of 16 and a shank of 8, threaded with its chamfered start, which the ring is cut for.
        Node[] Bolt()
        {
            var head = Node("part.cylinder", ("diameter", Mm(16)), ("height", Mm(5)));
            var body = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(20)));
            var moved = Node("op.move", ("shape", Ref(body)), ("by", Vector(0, 0, 5)));
            var bolt = Node("op.join", ("target", Ref(head)), ("tool", Ref(moved)));
            return [head, body, moved, bolt, Node("op.thread", ("face", Select("select.faces", Ref(bolt), ".Where(GeomType.Cylinder).GroupBy(Axis.Z).Last()")), ("thread", Choice("M8")))];
        }

        // A plate 30 × 30 × 10 with a nut trap in its middle.
        Node[] Plate()
        {
            var plate = Box(30, 30, 10);
            return [plate, Node("op.hole", ("at", Vector(0, 0, 5)), ("target", Ref(plate)), ("kind", Choice("nut")))];
        }

        foreach (var (site, nodes, noun) in new (string, Node[], string)[]
                 {
                     ("thread-cut", Bolt(), "thread"),
                     ("thread-chamfer", Bolt(), "thread"),
                     ("nut-cut", Plate(), "hole"),
                 })
        {
            var linked = Linked(nodes);
            var error = await Faulted(site, linked with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() });
            Assert.StartsWith($"Kerf couldn't build this {noun}: it met a fault of its own, a bug in Kerf, not a problem with your model.", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("Allowance", error.Message + error.Try, StringComparison.Ordinal);
            Assert.DoesNotContain("Leave the Chamfered start off", error.Try ?? "", StringComparison.Ordinal);
            Assert.EndsWith("planted in a test", error.Detail, StringComparison.Ordinal);
        }
    }

    // ----- A selector's steps

    [Fact]
    public async Task A_fault_applying_a_selector_is_Kerfs_bug_never_a_step_that_doesnt_suit()
    {
        var fault = Fault();
        var box = Box(20, 20, 20);
        Node Fillet() => Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".Where(GeomType.Line).GroupBy(Axis.Z).Last()")), ("radius", Mm(2)));

        // Kerf faulting as it applies the steps.
        var (asked, _) = await Run("selector", n => n == 1 ? [Error("modeling.selector-failed", "The selector failed."), fault] : null, box, Fillet());
        var error = Assert.IsType<ErrorValue>(asked);
        Assert.Contains("Kerf couldn't apply the selector's steps: it met a fault of its own, a bug in Kerf", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("can't be applied", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Choose steps", error.Try ?? "", StringComparison.Ordinal);
        Assert.EndsWith(fault.Message, error.Detail, StringComparison.Ordinal);

        // Kerf refusing the steps without saying which (OCCT's own failure, planted), and faulting as Swarf applies them one
        // more at a time to find which: the search ends at the fault, never naming a step that doesn't apply.
        var (searched, seen) = await Run("selector", n => n switch { 1 => [Error("modeling.selector-not-applicable", "Not applicable.")], 2 => [Error("x", "x"), fault], _ => null },
                                         box, Fillet());
        Assert.Equal(2, seen);
        var stopped = Assert.IsType<ErrorValue>(searched);
        Assert.Contains("Kerf couldn't apply the selector's steps: it met a fault of its own", stopped.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("can't be applied", stopped.Message, StringComparison.Ordinal);
    }
}
