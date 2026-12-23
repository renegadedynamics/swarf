using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A fault in Swarf's own code in a sketch's solve goes where faults go (C23): it reaches the store's fault boundary, is
/// said there as a fault and logged with its stack, every node says Swarf couldn't work it out (never the maker's
/// mistake), and nothing of it is kept, so the next run tries again.
/// </summary>
public sealed class SolveFaultTests
{
    [Fact]
    public async Task A_fault_in_a_solve_is_said_once_as_a_fault_and_the_next_run_tries_again()
    {
        var faults = 0;
        var evaluator = new Evaluator { SolveFault = _ => Interlocked.Increment(ref faults) == 1 ? new InvalidOperationException("A fault made for the test.") : null };
        var store = new PumpedStore(evaluator: evaluator);
        var said = new List<SwarfFault>();
        store.Store.Faulted += said.Add;
        var sketch = SketchNodes.Create(Starters.Rectangle(20, 10)).WithName("outline");
        var extrude = Node.Create("op.extrude", 1, ("profile", new NodeReference(sketch.Id)), ("distance", new Literal(new NumberValue(5, Dimension.Length))));
        store.Dispatch(_ => Commands.Opened(Graph.Of(sketch, extrude), "fault.swarf"));
        // As it becomes idle, not a moment after: whoever waits on Idle (an assistant's call) asks then whether anything failed.
        var saidByIdle = store.Store.Idle.ContinueWith(_ => said.Count, TestContext.Current.CancellationToken, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        await store.Settle();

        Assert.Equal(1, await saidByIdle);
        var fault = Assert.Single(said);
        Assert.Equal(FaultDuring.Results, fault.During);
        Assert.Contains("A fault made for the test.", fault.Detail, StringComparison.Ordinal);
        Assert.Contains("Kerf.Swarf.Core.Evaluation.Evaluator", fault.Exception.StackTrace ?? "", StringComparison.Ordinal); // its stack, to log
        var shown = Assert.IsType<ErrorValue>(store.State.ResultOf(extrude.Id));
        Assert.Equal("swarf.evaluator-failed", shown.Code);
        Assert.Contains("fault in Swarf", shown.Try, StringComparison.Ordinal);

        // The next run solves it afresh: the fault wasn't kept.
        store.Dispatch(s => Commands.SetArgument(s, extrude.Id, "distance", new Literal(new NumberValue(6, Dimension.Length))));
        await store.Settle();
        Assert.IsType<PartValue>(store.State.ResultOf(extrude.Id));
        Assert.Single(said);
        Assert.Equal(2, faults);
    }
}
