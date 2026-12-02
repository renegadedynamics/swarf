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
