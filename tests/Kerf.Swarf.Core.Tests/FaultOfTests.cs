using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Swarf's one answer to whose fault an exception is (<see cref="KerfFaults.Whose"/>, C10): where it was thrown, by the
/// innermost frame of Kerf's or Swarf's code. A null reference thrown in Swarf's own code was called a bug in Kerf by every
/// search and judgement over Kerf (Diagnostic.IsKernelBug names its kind, wherever it is thrown), while the volumes said it
/// was Swarf's: two answers, now one. Kerf's own code is stood in for by a type of the test's in Kerf's namespace
/// (<see cref="Kerf.Testing.Inside.Thrower"/>), as no input is known to make Kerf throw a null reference.
/// </summary>
public sealed class FaultOfTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Exception Caught(Action thrower)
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

    [Fact]
    public async Task Where_an_exception_was_thrown_says_whose_fault_it_is()
    {
        // A null reference thrown in Swarf's code is Swarf's; one thrown in Kerf's is Kerf's bug.
        Assert.Equal(FaultOf.Swarf, KerfFaults.Whose(Caught(() => throw new NullReferenceException("Swarf's own."))));
        Assert.False(KerfFaults.IsKerfBug(Caught(() => throw new NullReferenceException("Swarf's own."))));
        Assert.Equal(FaultOf.KerfBug, KerfFaults.Whose(Caught(Kerf.Testing.Inside.Thrower.Null)));
        Assert.True(KerfFaults.IsKerfBug(Caught(Kerf.Testing.Inside.Thrower.Null)));

        // Thrown in Kerf but of no bug's kind, it is Kerf's refusal; Kerf's failure is too, unless it holds a fault.
        Assert.Equal(FaultOf.KerfRefused, KerfFaults.Whose(Caught(Kerf.Testing.Inside.Thrower.Refusal)));

        // Rethrown across a task, it keeps its first frames: a bug in Kerf surfacing through work begun off a thread is
        // still Kerf's, and Swarf's still Swarf's.
        var across = await Assert.ThrowsAsync<NullReferenceException>(() => Task.Run(Kerf.Testing.Inside.Thrower.Null, Token));
        Assert.Equal(FaultOf.KerfBug, KerfFaults.Whose(across));
        var ours = await Assert.ThrowsAsync<NullReferenceException>(() => Task.Run(() => throw new NullReferenceException("Swarf's own."), Token));
        Assert.Equal(FaultOf.Swarf, KerfFaults.Whose(ours));

        // With no frame of either (never thrown, or a stack cut short), it is Swarf's: putting it on Kerf needs evidence.
        Assert.Equal(FaultOf.Swarf, KerfFaults.Whose(new NullReferenceException("Never thrown.")));
    }

    // Kerf's UnwatchedFitException, made as Kerf makes it (the type is internal, its constructor public; Kerf found no input
    // that reaches it through its public members): an approximation kept past its tolerance where nothing watched for it.
    private static Exception UnwatchedFit()
    {
        var type = Type.GetType("Kerf.Engine.Foundation.UnwatchedFitException, Kerf.Kernel.Foundation", throwOnError: true)!;
        var made = type.GetConstructor([typeof(Kerf.Diagnostic)])!;
        return Caught(() => throw (Exception)made.Invoke([Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("geometry.conversion-inexact"), "Planted.")
            .WithValue("largest", 0.002).WithValue("tolerance", 1e-4)]));
    }

    [Theory]
    [InlineData("kept")]
    [InlineData("unreadable")]
    [InlineData("dropped")]
    public void An_approximation_Kerf_refuses_to_keep_unwatched_is_Kerfs_refusal_in_every_build(string frames)
    {
        // Kerf 0.10.0-offline.21 (its decision 5002): an approximation kept past its tolerance where no operation watched for
        // it is thrown as an ArithmeticException Kerf marks as its own failure (geometry.conversion-inexact), where it was an
        // unmarked InvalidOperationException, told Kerf's only by its frames, and so not at all where a build drops them.
        // It is now Kerf's refusal by the exception alone: never Swarf's fault, never a bug, never "can't be told".
        using (frames == "kept" ? null : Reading(frames))
        {
            var e = UnwatchedFit();
            Assert.IsAssignableFrom<ArithmeticException>(e);
            Assert.Equal(FaultOf.KerfRefused, KerfFaults.Whose(e));
            Assert.False(KerfFaults.IsKerfBug(e));

            // A search reads it as a refusal: Sort returns, for the caller to take the trial as one that doesn't build.
            KerfFaults.Sort(e, "a trial");

            // Kerf's own diagnostic, with its figures, is what a measure for the app says.
            var said = Volumes.Failure(e);
            Assert.Equal(Volumes.KerfFailed, said.Code.Value);
            Assert.Contains("geometry.conversion-inexact", said.Message, StringComparison.Ordinal);
            Assert.False(Values.FaultCodes.IsFault(said.Code.Value));
        }
    }

    // How a build that can't say where an exception was thrown reads the frames: "unreadable", a trimmed build that keeps
    // no name for a frame's method (DiagnosticMethodInfo.Create giving null); "dropped", the web app compiled ahead of
    // time, which keeps only the frames that caught (tools/trim-check shows it: a null reference thrown inside Kerf had
    // Swarf's catch as its innermost frame).
    private static IDisposable Reading(string frames) =>
        frames == "dropped" ? KerfFaults.DroppingFrames() : KerfFaults.ReadingFrames(_ => null);

    [Theory]
    [InlineData("unreadable")]
    [InlineData("dropped")]
    public async Task Where_the_frames_cant_say_whose_fault_it_is_it_cant_be_told_never_guessed_as_Swarfs(string frames)
    {
        // Read with StackFrame.GetMethod, a frame it couldn't name was passed over, and an exception with none left was
        // Swarf's; compiled ahead of time, the innermost frame left was Swarf's catch. Read as such builds read them, each
        // exception Kerf doesn't mark can't be told, however it was thrown.
        using (Reading(frames))
        {
            foreach (var thrower in new Action[]
                     {
                         () => throw new NullReferenceException("Swarf's own."), Kerf.Testing.Inside.Thrower.Null,
                         Kerf.Testing.Inside.Thrower.OutOfRange, Kerf.Testing.Inside.Thrower.Refusal,
                     })
            {
                var e = Caught(thrower);
                Assert.Equal(FaultOf.Unknown, KerfFaults.Whose(e));
                Assert.False(KerfFaults.IsKerfBug(e));

                // Never read as Kerf's refusal (a size or a shape): it goes on, as it was thrown, to the safety net.
                Assert.Same(e, Assert.Throws(e.GetType(), () => KerfFaults.Sort(e, "a trial")));

                // A measure for the app says it can't tell, with what was thrown, and offers Report a problem…, as it may be
                // a fault.
                var said = Volumes.Failure(e);
                Assert.Equal(Volumes.UnknownFault, said.Code.Value);
                Assert.Contains(e.Message, said.Message, StringComparison.Ordinal);
                Assert.True(Values.FaultCodes.IsFault(said.Code.Value));
                Assert.False(Values.FaultCodes.IsSwarfs(said.Code.Value));
            }

            var across = await Assert.ThrowsAsync<NullReferenceException>(() => Task.Run(Kerf.Testing.Inside.Thrower.Null, Token));
            Assert.Equal(FaultOf.Unknown, KerfFaults.Whose(across));

            // What Kerf marks needs no frames: its fault already met, its own refusal of an argument (a direction of no
            // length, carrying its failure), and its argument error alone (a colour's component out of range), which is of
            // a bug's kind, so Kerf's own verdict (IsKernelBug, FromException's engine.fault) makes it Kerf's bug.
            Assert.Equal(FaultOf.KerfBug, KerfFaults.Whose(new KerfFaulted("a trial", [], asked: false)));
            Assert.Equal(FaultOf.KerfRefused, KerfFaults.Whose(Caught(() => _ = new Kerf.Geometry.Direction3D(0, 0, 0))));
            Assert.Equal(FaultOf.KerfBug, KerfFaults.Whose(Caught(() => _ = new Kerf.Color(2, 0, 0))));

            // Never thrown, it was made by whoever holds it: Swarf, where the frames are kept; where they are dropped, a
            // thrown exception looks the same, so it can't be told either.
            Assert.Equal(frames == "dropped" ? FaultOf.Unknown : FaultOf.Swarf, KerfFaults.Whose(new NullReferenceException("Never thrown.")));
        }

        // Read as a build that keeps every frame and its name, the same exceptions are each one's own again.
        Assert.Equal(FaultOf.Swarf, KerfFaults.Whose(Caught(() => throw new NullReferenceException("Swarf's own."))));
        Assert.Equal(FaultOf.KerfBug, KerfFaults.Whose(Caught(Kerf.Testing.Inside.Thrower.Null)));
        Assert.Equal(FaultOf.KerfRefused, KerfFaults.Whose(Caught(() => _ = new Kerf.Geometry.Direction3D(0, 0, 0))));
        Assert.Equal(FaultOf.KerfBug, KerfFaults.Whose(Caught(() => _ = new Kerf.Color(2, 0, 0))));
    }

    [Fact]
    public void A_frame_that_cant_be_named_is_never_passed_over_as_it_may_be_Kerfs()
    {
        // Kerf's frame alone unnamed, Swarf's catch named after it: read past, the answer would be Swarf's. Through the real
        // reading (DiagnosticMethodInfo's null), it can't be told.
        static System.Diagnostics.DiagnosticMethodInfo? KerfsUnnamed(System.Diagnostics.StackFrame frame) =>
            System.Diagnostics.DiagnosticMethodInfo.Create(frame) is { DeclaringTypeName: { } type } method && !type.StartsWith("Kerf.Testing.Inside.", StringComparison.Ordinal)
                ? method
                : null;

        var e = Caught(Kerf.Testing.Inside.Thrower.Null);
        using (KerfFaults.ReadingFrames(KerfsUnnamed))
        {
            Assert.Equal(FaultOf.Unknown, KerfFaults.Whose(e));
            Assert.Equal(FaultOf.Swarf, KerfFaults.Whose(Caught(() => throw new NullReferenceException("Swarf's own."))));
        }
    }

    [Fact]
    public void A_measure_that_cant_be_told_is_said_so_with_what_was_thrown_never_as_a_fault_alone()
    {
        // Where Swarf can't tell why a measure off the app's thread failed: the place's summary and the notice's words say it
        // may be Kerf refusing it, never "not a problem with your model", and keep what was thrown as the detail.
        using (KerfFaults.DroppingFrames())
        {
            var figure = Volumes.FailedWith(Volumes.Failure(Caught(Kerf.Testing.Inside.Thrower.Refusal)));
            Assert.True(figure.Faulted);
            Assert.Equal("not measured: a fault or Kerf's refusal", figure.Said("2000 mm³"));
            var notice = Assert.Single(KerfWarnings.Said(figure.Warnings, "measure", "volume"));
            Assert.Equal("Swarf couldn't measure this volume. Swarf can't tell whether this is a fault in Swarf or Kerf, or Kerf refusing it: the words below say what happened.",
                         notice.Message);
            Assert.DoesNotContain("your model", notice.Message, StringComparison.Ordinal);
            Assert.Contains("Refused inside Kerf.", notice.Detail, StringComparison.Ordinal);
            Assert.Equal("Please report it, with the file, unless the words below say what Kerf refused.", notice.Try);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Where_the_frames_cant_say_a_search_over_Kerf_says_a_fault_it_cant_place_never_a_step_nor_Kerfs(bool searching)
    {
        // A selector's steps applied (SelectorSteps): where the frames can't say, an exception there reaches the safety net,
        // said as a failure Swarf doesn't expect (a fault in Swarf or Kerf), never as a step that can't be applied, nor as a
        // bug in Kerf. Both places: the steps applied, and, where Kerf refused them without saying which step, the search
        // that applies them one more at a time (its first try planted as that refusal, the throw from its second).
        var box = Box(20, 20, 20);
        var fillet = Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".Where(GeomType.Line).GroupBy(Axis.Z).Last()")), ("radius", Mm(2)));
        var tries = 0;
        Kerf.Diagnostic[] notApplicable = [Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("modeling.selector-not-applicable"), "Not applicable.")];
        using (KerfFaults.DroppingFrames())
        using (KerfSeam.Faults((site, n) => searching && site == "selector" && n == 1 ? notApplicable : null))
        using (KerfSeam.Throwing("selector", () =>
               {
                   if (++tries > (searching ? 1 : 0))
                   {
                       Kerf.Testing.Inside.Thrower.Refusal();
                   }
               }))
        {
            var error = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(Graph.Of(box, fillet), Token))[fillet.Id]);
            Assert.Equal(searching ? 2 : 1, tries);
            Assert.Equal("swarf.operation-failed", error.Code);
            Assert.DoesNotContain("bug in Kerf", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("can't be applied", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_fault_in_Swarfs_code_at_a_search_over_Kerf_is_said_as_Swarfs_and_a_bug_in_Kerf_as_Kerfs()
    {
        // A selector's steps applied (one of the searches and judgements over Kerf, SelectorSteps): an exception of a bug's
        // kind thrown in Swarf's code there was called a bug in Kerf; it goes on to the safety net, said as a failure Swarf doesn't
        // expect, never as a step that can't be applied nor as Kerf's. Thrown inside Kerf, it is Kerf's bug, as before.
        var box = Box(20, 20, 20);
        var fillet = Node("op.fillet", ("edges", Select("select.edges", Ref(box), ".Where(GeomType.Line).GroupBy(Axis.Z).Last()")), ("radius", Mm(2)));

        async Task<ErrorValue> Run(Action thrower)
        {
            using (KerfSeam.Throwing("selector", thrower))
            {
                return Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(Graph.Of(box, fillet), Token))[fillet.Id]);
            }
        }

        // An index out of range (a kind Kerf calls a bug, and an argument exception, which the search catches).
        var swarfs = await Run(() => throw new ArgumentOutOfRangeException("index", "Swarf's own index."));
        Assert.Equal("swarf.operation-failed", swarfs.Code);
        Assert.Contains("Swarf's own index.", swarfs.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("bug in Kerf", swarfs.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("can't be applied", swarfs.Message, StringComparison.Ordinal);

        var kerfs = await Run(Kerf.Testing.Inside.Thrower.OutOfRange);
        Assert.Contains("Kerf couldn't apply the selector's steps: it met a fault of its own, a bug in Kerf", kerfs.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_bug_in_Kerf_surfacing_off_the_apps_thread_is_said_as_Kerfs()
    {
        // The app's area measured off its thread (Volumes.ShownArea): a null reference thrown inside Kerf is a bug in Kerf.
        Part box = new Box(3, 4, 5);
        Volumes.AreaStandIns.Add(box, () =>
        {
            Kerf.Testing.Inside.Thrower.Null();
            return 0;
        });

        Assert.Null(Volumes.ShownArea(box));
        var deadline = DateTime.UtcNow.AddSeconds(30);
        Volumes.Figure? figure;
        while ((figure = Volumes.ShownArea(box)) is null)
        {
            Assert.True(DateTime.UtcNow < deadline, "the area never landed");
            await Task.Delay(10, Token);
        }

        Assert.Equal("not measured: a bug in Kerf", figure.Value.Said("94 mm²"));
    }
}
