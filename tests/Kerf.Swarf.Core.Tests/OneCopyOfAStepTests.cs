using System.Collections.Concurrent;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The same work is never done twice at once (C12), whatever is cancelled and asked for again: a run that takes another's
/// place joins what it still wants, what nobody wants is stopped, and what was told to stop and can't stop at once is let
/// end before it is begun again.
/// </summary>
public sealed class OneCopyOfAStepTests
{
    /// <summary>A step that gives twice its tag, by its tag: stopping when told (0 of 5), not stopping (1), not stopping and
    /// then giving an error as it was stopped (2), failing (3), or running out of time until <see cref="Quiet"/> (4). It
    /// waits for <see cref="Gate"/>, if there is one, and then works for <see cref="Milliseconds"/>.</summary>
    private sealed class Step
    {
        private readonly ConcurrentDictionary<double, int> _now = new();
        public int Milliseconds { get; set; }
        public volatile bool Quiet = true;
        public ManualResetEventSlim? Gate { get; set; }
        public ConcurrentQueue<double> Begun { get; } = new();
        public ConcurrentQueue<double> Told { get; } = new();
        public int Most;
        public int Working => _now.Values.Sum();

        public static Value Right(double tag) => Kind(tag) == 3 ? new ErrorValue("test.fails", $"{tag} always fails.") : new NumberValue(2 * tag, Dimension.None);

        public static int Kind(double tag) => (int)tag % 5;

        public Evaluator Evaluator(bool oneThread = false) => new(new Registry(BuiltIn.All.Append(new Operation
        {
            Id = "test.step", DisplayName = "Step", Category = "Test", NameStem = "step",
            Parameters = [new Parameter("tag", "Tag", ValueKind.Number) { Default = new NumberValue(0, Dimension.None) }],
            Output = ValueKind.Number, Chain = Chain.None, Export = e => e["tag"],
            Evaluate = i => Work(i.Number("tag")),
        })), oneThread ? Core.Evaluation.Evaluator.OneThread : null);

        private Value Work(double tag)
        {
            Begun.Enqueue(tag);
            var copies = _now.AddOrUpdate(tag, 1, (_, n) => n + 1);
            for (int seen; copies > (seen = Volatile.Read(ref Most)) && Interlocked.CompareExchange(ref Most, copies, seen) != seen;)
            {
            }

            var hurried = Kind(tag) == 4 && !Quiet;
            var token = Kerf.Cancellation.Current;
            using var told = token.Register(() => Told.Enqueue(tag));
            try
            {
                Gate?.Wait(TimeSpan.FromSeconds(60), Kind(tag) == 0 ? token : CancellationToken.None);
                for (var spent = 0; spent < Milliseconds; spent++)
                {
                    if (Kind(tag) == 0)
                    {
                        token.ThrowIfCancellationRequested();
                    }

                    Thread.Sleep(1);
                }

                return Kind(tag) == 2 && token.IsCancellationRequested ? new ErrorValue("test.half-done", "Stopped half way.")
                    : hurried ? ErrorValue.From(Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("modeling.loft-not-proved"), "Kerf's words.").WithValue("time-limit", 20))
                    : Right(tag);
            }
            finally
            {
                _now.AddOrUpdate(tag, 0, (_, n) => n - 1);
            }
        }
    }

    private static readonly NodeId A = NodeId.New(), Other = NodeId.New(), Length = NodeId.New();

    private static Node StepOf(NodeId id, double tag) => Node("test.step", ("tag", Plain(tag))) with { Id = id };

    private static Node Number(NodeId id, double x) => Node("value.number", ("kind", Choice("number")), ("value", Plain(x))) with { Id = id };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task Eventually(Func<bool> condition)
    {
        for (var n = 0; !condition(); n++)
        {
            Assert.True(n < 6_000, "It never came to pass.");
            await Task.Delay(5, Token);
        }
    }

    // As its node says it: an error says whose it is.
    private static Value Of(Value value, NodeId node) => value is ErrorValue error ? error with { Cause = node } : value;

    private static async Task Over(Task run)
    {
        try
        {
            await run;
        }
        catch (OperationCanceledException)
        {
        }
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    public async Task A_run_that_takes_anothers_place_joins_the_work_it_still_wants(double tag)
    {
        var step = new Step { Gate = new ManualResetEventSlim() };
        var evaluator = step.Evaluator();
        using var stop = new CancellationTokenSource();
        var old = evaluator.Evaluate(Graph.Of(StepOf(A, tag), Number(Other, 1)), stop.Token);
        await Eventually(() => step.Working == 1);
        var handover = evaluator.Handover();
        await stop.CancelAsync();
        await Over(old);
        var run = evaluator.Evaluate(Graph.Of(StepOf(A, tag), Number(Other, 2)), Token);
        handover.Dispose();
        Assert.Empty(step.Told);
        step.Gate.Set();
        Assert.Equal(Step.Right(tag), (await run)[A]);
        Assert.Equal([tag], step.Begun);
    }

    [Fact]
    public async Task What_the_new_run_doesnt_want_is_told_to_stop_as_soon_as_it_has_asked_for_what_it_does()
    {
        var step = new Step { Gate = new ManualResetEventSlim() };
        var evaluator = step.Evaluator();
        using var stop = new CancellationTokenSource();
        var old = evaluator.Evaluate(Graph.Of(StepOf(A, 6)), stop.Token);
        await Eventually(() => step.Working == 1);
        var handover = evaluator.Handover();
        await stop.CancelAsync();
        await Over(old);
        // The step is deleted, so no place asks for anything else: only the end of the handover says nobody wants it.
        var run = evaluator.Evaluate(Graph.Of(Number(Other, 2)), Token);
        Assert.Empty(step.Told);
        handover.Dispose();
        Assert.Equal([6], step.Told);
        handover.Dispose(); // again does nothing
        await run;
        step.Gate.Set();
    }

    [Fact]
    public async Task A_dragged_value_stops_the_work_for_the_last_one_though_handovers_never_stop_coming()
    {
        // As edits faster than a large graph is walked through: one handover is always open.
        var step = new Step { Gate = new ManualResetEventSlim() };
        var evaluator = step.Evaluator();
        using var open = evaluator.Handover();
        var stop = new CancellationTokenSource();
        var runs = new List<Task>();
        for (var n = 0; n < 10; n++)
        {
            runs.Add(evaluator.Evaluate(Graph.Of(StepOf(A, 5 * n)), stop.Token));
            await Eventually(() => step.Begun.Count == n + 1);
            await stop.CancelAsync();
            stop = new CancellationTokenSource();
            await Eventually(() => step.Working == 1); // the one before has stopped
        }

        Assert.Equal(Enumerable.Range(0, 9).Select(n => 5.0 * n), step.Told);
        step.Gate.Set();
        foreach (var run in runs)
        {
            await Over(run);
        }
    }

    [Theory]
    [InlineData(6, 1)] // finished whole although told to stop: that is the answer
    [InlineData(7, 2)] // it gave an error as it was stopped: never the answer
    [InlineData(8, 2)] // a failure of its own can't be told from that
    public async Task What_was_told_to_stop_is_let_end_before_it_is_begun_again(double tag, int begun)
    {
        var step = new Step { Gate = new ManualResetEventSlim() };
        var evaluator = step.Evaluator();
        for (var n = 0; n < 10; n++)
        {
            using var stop = new CancellationTokenSource();
            var run = evaluator.Evaluate(Graph.Of(StepOf(A, tag)), stop.Token);
            await Eventually(() => step.Working == 1);
            await stop.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run); // at once, though the work goes on
        }

        var wanted = new[] { evaluator.Evaluate(Graph.Of(StepOf(A, tag)), Token), evaluator.Evaluate(Graph.Of(StepOf(Other, tag)), Token) };
        Assert.Equal([tag], step.Begun);
        step.Gate.Set();
        Assert.Equal(Of(Step.Right(tag), A), (await wanted[0])[A]);
        Assert.Equal(Of(Step.Right(tag), Other), (await wanted[1])[Other]);
        Assert.Equal((begun, 1), (step.Begun.Count, step.Most));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public async Task Any_edits_stops_and_overlaps_give_what_a_fresh_evaluation_does(int seed, bool oneThread)
    {
        var random = new Random(seed);
        var step = new Step { Milliseconds = oneThread ? 0 : 4 };
        var evaluator = step.Evaluator(oneThread);
        var (tag, other, copy) = (0, 0, 0);
        var stop = new CancellationTokenSource();
        var runs = new List<Task>();
        Graph Now() => Graph.Of(Number(Length, tag), Node("test.step", ("tag", new NodeReference(Length))) with { Id = A }, StepOf(Other, copy), Number(NodeId.New(), other));
        async Task<IReadOnlyDictionary<NodeId, Value>> Start(CancellationToken token, IDisposable? handover)
        {
            // Beside whoever edits, as the store's runs are.
            var running = evaluator.Evaluate(Now(), token);
            handover?.Dispose();
            return await running;
        }

        for (var n = 0; n < 2_500; n++)
        {
            switch (random.Next(6))
            {
                case 0: tag = random.Next(15); break;
                case 1: copy = random.Next(15); break;
                case 2: step.Quiet = !step.Quiet; break;
                case 3 when random.Next(4) == 0: evaluator.ForgetRanOut(); break;
                default: other++; break;
            }

            // Mostly as the store does, sometimes stopped with nothing after it, sometimes with an older run left going.
            var handover = random.Next(5) > 0 ? evaluator.Handover() : null;
            if (random.Next(8) > 0)
            {
                _ = stop.CancelAsync();
            }

            stop = new CancellationTokenSource();
            var latest = Start(stop.Token, handover);
            runs.Add(latest);
            if (random.Next(3) == 0)
            {
                await Task.Delay(random.Next(8), Token);
            }

            if (n % 25 == 0)
            {
                step.Quiet = true;
                evaluator.ForgetRanOut();
                // The run going may have been refused before; the next asks again.
                await latest;
                var settled = await evaluator.Evaluate(Now(), Token);
                Assert.Equal(Of(Step.Right(tag), A), settled[A]);
                Assert.Equal(Of(Step.Right(copy), Other), settled[Other]);
            }
        }

        foreach (var run in runs)
        {
            await Over(run);
        }

        await Eventually(() => step.Working == 0);
        Assert.Equal(1, step.Most);
    }
}
