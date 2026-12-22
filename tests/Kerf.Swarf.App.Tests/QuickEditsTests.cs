using System.Collections.Concurrent;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Edits made while a slow step works (C12): one elsewhere in the graph neither stops the step nor begins another copy of
/// it, however quickly they come; one that changes what the step is given stops it at once; and whatever is done, what is
/// shown in the end is what a fresh evaluation gives.
/// </summary>
public sealed class QuickEditsTests
{
    /// <summary>A step that gives twice its tag, slowly, by its tag: stopping when told (0 of 5), not stopping (1), not
    /// stopping and then giving an error as it was stopped, as a step that lost its way might (2), failing (3), or running
    /// out of time until <see cref="Quiet"/> (4). It counts how many copies of one tag's work run at once.</summary>
    private sealed class Step
    {
        private readonly ConcurrentDictionary<double, int> _now = new();

        public int Milliseconds { get; set; } = 20;
        public volatile bool Quiet = true;
        public ManualResetEventSlim? Gate { get; set; }
        public int Begun;
        public int Stopped;
        public int Most;

        /// <summary>How many are at work now.</summary>
        public int Working => _now.Values.Sum();

        public static Value Right(double tag) => (int)tag % 5 == 3
            ? new ErrorValue("test.fails", $"{tag} always fails.")
            : new NumberValue(2 * tag, Dimension.None);

        public Registry Registry => new(BuiltIn.All.Append(new Operation
        {
            Id = "test.step", DisplayName = "Step", Category = "Test", NameStem = "step",
            Parameters = [new Parameter("tag", "Tag", ValueKind.Number) { Default = new NumberValue(0, Dimension.None) }],
            Output = ValueKind.Number, Chain = Chain.None, Export = e => e["tag"],
            Evaluate = i => Work(i.Number("tag")),
        }));

        private Value Work(double tag)
        {
            Interlocked.Increment(ref Begun);
            var copies = _now.AddOrUpdate(tag, 1, (_, n) => n + 1);
            for (int seen; copies > (seen = Volatile.Read(ref Most)) && Interlocked.CompareExchange(ref Most, copies, seen) != seen;)
            {
            }

            try
            {
                var kind = (int)tag % 5;
                var hurried = kind == 4 && !Quiet;
                var token = Kerf.Cancellation.Current;
                if (Gate is { } gate)
                {
                    gate.Wait(TimeSpan.FromSeconds(60), kind == 0 ? token : CancellationToken.None);
                }

                for (var spent = 0; spent < Milliseconds; spent += 2)
                {
                    if (kind == 0)
                    {
                        token.ThrowIfCancellationRequested();
                    }

                    Thread.Sleep(2);
                }

                return kind == 2 && token.IsCancellationRequested ? new ErrorValue("test.half-done", "Stopped half way.")
                    : hurried ? ErrorValue.From(Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("modeling.loft-not-proved"), "Kerf's words.").WithValue("time-limit", 20))
                    : Right(tag);
            }
            catch (OperationCanceledException)
            {
                Interlocked.Increment(ref Stopped);
                throw;
            }
            finally
            {
                _now.AddOrUpdate(tag, 0, (_, n) => n - 1);
            }
        }
    }

    private static Argument Plain(double x) => new Literal(new NumberValue(x, Dimension.None));

    private static readonly NodeId A = NodeId.New(), B = NodeId.New(), Source = NodeId.New(), Other = NodeId.New();

    private static Node Number(NodeId id, double x) => Node.Create("value.number", 1, ("kind", new Literal(new ChoiceValue("number"))), ("value", Plain(x))) with { Id = id };

    private static Node StepOf(NodeId id, Argument tag) => Node.Create("test.step", 1, ("tag", tag)) with { Id = id };

    // Edits that a person makes: each an undo step of its own.
    private static void Edit(PumpedStore store, NodeId node, string parameter, Argument to) =>
        store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(s.Graph[node].WithArgument(parameter, to))));

    private static async Task Eventually(Func<bool> condition)
    {
        for (var n = 0; !condition(); n++)
        {
            Assert.True(n < 6_000, "It never came to pass.");
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(5)] // stops when told
    [InlineData(6)] // doesn't
    public async Task Quick_edits_elsewhere_work_a_slow_step_out_once(double tag)
    {
        var step = new Step { Gate = new ManualResetEventSlim() };
        var store = new PumpedStore(step.Registry);
        store.Dispatch(_ => Commands.Opened(Graph.Of(Number(Other, 0), StepOf(A, Plain(tag))), "quick.swarf"));
        await Eventually(() => step.Working == 1);
        for (var n = 1; n <= 10; n++)
        {
            Edit(store, Other, "value", Plain(n));
            await Task.Delay(n % 3 * 15, TestContext.Current.CancellationToken);
            store.Pump();
        }

        step.Gate.Set();
        await store.Settle();
        Assert.Equal(new NumberValue(2 * tag, Dimension.None), store.State.ResultOf(A));
        Assert.Equal((1, 1, 0), (step.Most, step.Begun, step.Stopped));
    }

    [Fact]
    public async Task Quick_edits_in_a_functions_body_work_its_slow_step_out_once()
    {
        // Worked out by the body's preview, which follows the graph's own run.
        var step = new Step { Gate = new ManualResetEventSlim() };
        var store = new PumpedStore(step.Registry);
        var function = new Function("fn.body", "Body", SchematiqList.Create<FunctionInput>(), SchematiqList.Create(Number(Other, 0), StepOf(A, Plain(5))));
        store.Dispatch(_ => Commands.Opened(Graph.Of(Number(B, 1)) with { Functions = SchematiqList.Create(function) }, "quick.swarf") with { Editing = "fn.body" });
        await Eventually(() => step.Working == 1);
        for (var n = 1; n <= 10; n++)
        {
            Edit(store, Other, "value", Plain(n));
            await Task.Delay(n % 3 * 15, TestContext.Current.CancellationToken);
            store.Pump();
        }

        step.Gate.Set();
        await store.Settle();
        Assert.Equal(new NumberValue(10, Dimension.None), store.State.ResultOf(A));
        Assert.Equal((1, 1, 0), (step.Most, step.Begun, step.Stopped));
    }

    [Fact]
    public async Task Each_step_of_a_drag_stops_the_work_for_the_one_before()
    {
        var step = new Step { Gate = new ManualResetEventSlim() };
        var store = new PumpedStore(step.Registry);
        store.Dispatch(_ => Commands.Opened(Graph.Of(StepOf(B, Plain(6)), StepOf(A, Plain(0))), "drag.swarf"));
        for (var n = 1; n <= 20; n++)
        {
            await Eventually(() => step.Working == 2); // the unchanged one, and this figure's alone
            Edit(store, A, "tag", Plain(5 * n));
            await Eventually(() => step.Stopped == n);
        }

        step.Gate.Set();
        await store.Settle();
        Assert.Equal(new NumberValue(200, Dimension.None), store.State.ResultOf(A));
        Assert.Equal((1, 22), (step.Most, step.Begun));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Any_edits_undos_and_tries_again_end_as_a_fresh_evaluation_does(int seed)
    {
        var random = new Random(seed);
        var step = new Step { Milliseconds = 6 };
        var store = new PumpedStore(step.Registry);
        store.Dispatch(_ => Commands.Opened(Graph.Of(Number(Source, 0), StepOf(A, new NodeReference(Source)), StepOf(B, Plain(1)), Number(Other, 0)), "soak.swarf"));
        for (var n = 1; n <= 1_500; n++)
        {
            switch (random.Next(9))
            {
                case 0: Edit(store, Source, "value", Plain(random.Next(15))); break;
                case 1: Edit(store, B, "tag", Plain(random.Next(15))); break;
                case 2: store.Dispatch(Commands.Undo); break;
                case 3: store.Dispatch(Commands.Redo); break;
                case 4: Assert.Null(store.Store.TryAgain()); break;
                case 5: step.Quiet = !step.Quiet; break;
                default: Edit(store, Other, "value", Plain(n)); break;
            }

            if (random.Next(3) == 0)
            {
                await Task.Delay(random.Next(12), TestContext.Current.CancellationToken);
                store.Pump();
            }

            if (n % 30 == 0)
            {
                step.Quiet = true;
                store.Store.TryAgain();
                await store.Settle();
                var fresh = await new Evaluator(new Step { Milliseconds = 0 }.Registry).Evaluate(store.State.Graph, TestContext.Current.CancellationToken);
                Assert.False(fresh[A] is ErrorValue { IsNotRun: true });
                Assert.Equal(fresh.OrderBy(r => r.Key.Value, StringComparer.Ordinal), store.State.Results.OrderBy(r => r.Key.Value, StringComparer.Ordinal));
            }
        }

        await Eventually(() => step.Working == 0);
        Assert.Equal(1, step.Most);
    }
}
