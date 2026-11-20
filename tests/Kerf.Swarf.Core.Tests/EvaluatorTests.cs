using System.Diagnostics;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>The evaluator (C12): errors as values, the rules of references, caching, parallel nodes and cancellation.</summary>
public sealed class EvaluatorTests
{
    // ----- Errors are values (C10)

    [Fact]
    public async Task A_failed_node_shows_Kerfs_reason_and_the_nodes_using_it_say_not_run()
    {
        var box = Box(30, 20, 10).Named("block");
        var fillet = Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(50)));
        var moved = Node("op.move", ("shape", Up), ("by", Vector(1, 0, 0)));
        var results = await new Evaluator().Evaluate(Graph.Of(box, fillet, moved), TestContext.Current.CancellationToken);

        var error = Assert.IsType<ErrorValue>(results[fillet.Id]);
        Assert.Equal("modeling.fillet-failed", error.Code);
        // Swarf's words name the fillet and its edges; Kerf's, saying the most that fits, are the detail (D17).
        Assert.StartsWith("A fillet of radius 50 mm is too large for", error.Message);
        Assert.Contains("the most that fits is 10", error.Detail);
        Assert.DoesNotContain("the most that fits", error.Message);
        var notRun = Assert.IsType<ErrorValue>(results[moved.Id]);
        Assert.Equal("swarf.not-run", notRun.Code);
        Assert.Equal(fillet.Id, notRun.Cause);
        Assert.IsType<PartValue>(results[box.Id]);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public async Task A_number_out_of_range_is_an_error_saying_why(double length)
    {
        var results = await new Evaluator().Evaluate(Graph.Of(Box(length, 20, 10)), TestContext.Current.CancellationToken);
        var error = Assert.IsType<ErrorValue>(results.Values.Single());
        Assert.Equal("swarf.wrong-argument", error.Code);
        Assert.Contains("Length must be more than 0", error.Message);
    }

    [Fact]
    public async Task A_wrong_type_or_unit_is_an_error_saying_why()
    {
        var number = Node("value.number", ("kind", Choice("number")), ("value", Plain(3))).Named("count");
        var box = Node("part.box", ("length", Ref(number)));
        var results = await new Evaluator().Evaluate(Graph.Of(number, box), TestContext.Current.CancellationToken);
        Assert.Contains("needs a length, not a plain number", Assert.IsType<ErrorValue>(results[box.Id]).Message);
    }

    // ----- References (C7)

    [Fact]
    public async Task The_first_node_has_no_node_above()
    {
        var results = await new Evaluator().Evaluate(Graph.Of(Node("op.move", ("shape", Up))), TestContext.Current.CancellationToken);
        Assert.Equal("swarf.no-node-above", Assert.IsType<ErrorValue>(results.Values.Single()).Code);
    }

    [Fact]
    public async Task A_reference_to_a_node_below_is_an_error_which_rules_out_cycles()
    {
        var later = Box(10, 10, 10).Named("later");
        var early = Node("op.move", ("shape", Ref(later)));
        var results = await new Evaluator().Evaluate(Graph.Of(early, later), TestContext.Current.CancellationToken);
        var error = Assert.IsType<ErrorValue>(results[early.Id]);
        Assert.Equal("swarf.node-below", error.Code);
        Assert.Contains("\"later\"", error.Message);
    }

    [Fact]
    public async Task The_node_above_is_whatever_node_is_above_now()
    {
        // Inserting a node between makes the node that takes the node above take the new one (C7).
        var box = Box(10, 10, 10);
        var moved = Node("op.move", ("shape", Up), ("by", Vector(5, 0, 0)));
        var sphere = Node("part.sphere", ("radius", Mm(3)));
        var evaluator = new Evaluator();

        var before = (PartValue)(await evaluator.Evaluate(Graph.Of(box, moved), TestContext.Current.CancellationToken))[moved.Id];
        var after = (PartValue)(await evaluator.Evaluate(Graph.Of(box, sphere, moved), TestContext.Current.CancellationToken))[moved.Id];
        Assert.Equal(1000, before.Part.Volume, 6);
        Assert.Equal(4.0 / 3 * Math.PI * 27, after.Part.Volume, 3);
    }

    [Fact]
    public async Task Referring_to_an_unnamed_node_names_it_from_its_operation()
    {
        var a = Box(1, 1, 1);
        var b = Box(2, 2, 2).Named("box1");
        var graph = Graph.Of(b, a).EnsureNamed(a.Id, Registry.Default["part.box"].NameStem);
        Assert.Equal("box2", graph[a.Id].Name);
    }

    // ----- Caching (C12)

    [Fact]
    public async Task Evaluating_again_computes_nothing_and_an_edit_computes_only_what_it_changes()
    {
        var evaluator = new Evaluator();
        var box = Box(30, 20, 10);
        var fillet = Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)));
        var graph = Graph.Of(box, fillet);

        await evaluator.Evaluate(graph, TestContext.Current.CancellationToken);
        var first = evaluator.Computations; // box, the inline selector, the fillet
        Assert.Equal(3, first);

        var cached = new List<NodeResult>();
        await evaluator.Evaluate(graph, TestContext.Current.CancellationToken, cached.Add);
        Assert.Equal(first, evaluator.Computations);
        Assert.All(cached, r => Assert.True(r.FromCache));

        // A new radius: only the fillet is computed again; the box and its edges are the same objects.
        await evaluator.Evaluate(graph.Replace(fillet.WithArgument("radius", Mm(3))), TestContext.Current.CancellationToken);
        Assert.Equal(first + 1, evaluator.Computations);
    }

    [Fact]
    public async Task Results_no_recent_run_has_used_are_forgotten_and_the_rest_kept()
    {
        // Kept for two runs after their last use: the 30 mm box's, used by every run, stays; the 40 mm box's goes once
        // two runs have finished without it.
        var evaluator = new Evaluator { KeptForRuns = 2 };
        var token = TestContext.Current.CancellationToken;
        var kept = Box(30, 20, 10);
        var dropped = Box(40, 20, 10);
        await evaluator.Evaluate(Graph.Of(kept, dropped), token);
        Assert.Equal(2, evaluator.CachedResults);

        await evaluator.Evaluate(Graph.Of(kept), token);
        Assert.Equal(2, evaluator.CachedResults); // one run without it: still kept, so undoing is instant
        await evaluator.Evaluate(Graph.Of(kept), token);
        Assert.Equal(1, evaluator.CachedResults);

        var before = evaluator.Computations;
        await evaluator.Evaluate(Graph.Of(kept), token);
        Assert.Equal(before, evaluator.Computations); // the one in use is still served from the cache
        await evaluator.Evaluate(Graph.Of(kept, dropped), token);
        Assert.Equal(before + 1, evaluator.Computations); // the forgotten one is worked out again, the same
    }

    [Fact]
    public async Task Failures_are_cached_as_results_too()
    {
        var evaluator = new Evaluator();
        var graph = Graph.Of(Box(30, 20, 10), Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(50))));
        await evaluator.Evaluate(graph, TestContext.Current.CancellationToken);
        var n = evaluator.Computations;
        await evaluator.Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.Equal(n, evaluator.Computations);
    }

    // ----- Parallel nodes and cancellation (C12)

    /// <summary>
    /// A test operation that works for a while, as a long Kerf operation does, counting how many run at once, and
    /// stopping early when Kerf's ambient cancellation (which the evaluator sets for every node) says so.
    /// </summary>
    private sealed class Slow
    {
        private int _running;
        public int MostAtOnce;
        public int Cancelled;

        /// <summary>How many nodes are working now: started, not yet finished or cancelled.</summary>
        public int Running => Volatile.Read(ref _running);

        public int Finished;

        /// <param name="together">Nodes that wait (up to 5 s) until this many are running before they work: so nodes that can
        /// run at once are seen to, however slowly the thread pool adds threads on a busy machine (CI's).</param>
        public Operation Operation(int milliseconds, int together = 0) => new()
        {
            Id = "test.slow", DisplayName = "Slow", Category = "Test", NameStem = "slow",
            Parameters = [new Parameter("tag", "Tag", ValueKind.Number) { Default = new NumberValue(0, Dimension.None) }],
            Output = ValueKind.Number,
            Export = e => e["tag"],
            Evaluate = i =>
            {
                var now = Interlocked.Increment(ref _running);
                InterlockedMax(ref MostAtOnce, now);
                try
                {
                    var waiting = Stopwatch.StartNew();
                    while (Volatile.Read(ref _running) < together && waiting.ElapsedMilliseconds < 5000)
                    {
                        InterlockedMax(ref MostAtOnce, Volatile.Read(ref _running));
                        Thread.Sleep(5);
                    }

                    InterlockedMax(ref MostAtOnce, Volatile.Read(ref _running));

                    var clock = Stopwatch.StartNew();
                    while (clock.ElapsedMilliseconds < milliseconds)
                    {
                        if (Kerf.Cancellation.Current.IsCancellationRequested)
                        {
                            Interlocked.Increment(ref Cancelled);
                            Kerf.Cancellation.Current.ThrowIfCancellationRequested();
                        }

                        Thread.Sleep(5);
                    }

                    Interlocked.Increment(ref Finished);
                    return i["tag"];
                }
                finally
                {
                    Interlocked.Decrement(ref _running);
                }
            },
        };

        private static void InterlockedMax(ref int target, int value)
        {
            int seen;
            while (value > (seen = Volatile.Read(ref target)) && Interlocked.CompareExchange(ref target, value, seen) != seen)
            {
            }
        }
    }

    private static Node SlowNode(double tag) => Node("test.slow", ("tag", Plain(tag)));

    private static Evaluator With(Operation operation, Scheduler? scheduler = null) =>
        new(new Registry(BuiltIn.All.Append(operation)), scheduler);

    [Fact]
    public async Task Independent_nodes_run_at_the_same_time()
    {
        var slow = new Slow();
        var evaluator = With(slow.Operation(300, together: 3));
        await evaluator.Evaluate(Graph.Of(SlowNode(1), SlowNode(2), SlowNode(3)), TestContext.Current.CancellationToken);
        Assert.Equal(3, slow.MostAtOnce);
    }

    [Fact]
    public async Task Cancelling_a_run_stops_the_operation_inside_through_Kerfs_ambient_cancellation()
    {
        var slow = new Slow();
        var evaluator = With(slow.Operation(10_000));
        using var cts = new CancellationTokenSource();
        var clock = Stopwatch.StartNew();
        var run = evaluator.Evaluate(Graph.Of(SlowNode(1)), cts.Token);
        // Cancelled once it's working, not on a timer: on a busy machine (CI's) the node might not have started yet.
        await WaitUntil(() => slow.Running == 1);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

        // The operation saw the cancellation and stopped, well before its 10 s.
        await WaitUntil(() => slow.Cancelled == 1);
        Assert.Equal(0, slow.Finished);
        Assert.True(clock.ElapsedMilliseconds < 5_000, $"took {clock.ElapsedMilliseconds} ms");
        Assert.Equal(0, evaluator.CachedResults); // a cancelled result isn't cached
    }

    [Fact]
    public async Task An_edit_cancels_only_the_nodes_it_makes_stale()
    {
        // Two slow nodes; the edit changes the second. The first carries on into the new run, computed once.
        var slow = new Slow();
        // The two nodes wait for each other before working (together: 2), so they're seen running at once however
        // slowly a busy machine (CI's) starts the second: waiting for that by chance timed out on Linux.
        var evaluator = With(slow.Operation(600, together: 2));
        var a = SlowNode(1);
        var b = SlowNode(2);
        using var first = new CancellationTokenSource();
        var oldRun = evaluator.Evaluate(Graph.Of(a, b), first.Token);
        // Both nodes working, not just scheduled: on a busy machine (CI's) a scheduled node may not have started, and one
        // cancelled before it starts is never seen to be cancelled mid-work.
        await WaitUntil(() => evaluator.Computations == 2 && slow.Running == 2);

        var edited = Graph.Of(a, b.WithArgument("tag", Plain(3)));
        var newRun = evaluator.Evaluate(edited, TestContext.Current.CancellationToken);
        first.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => oldRun);
        var results = await newRun;

        Assert.Equal(new NumberValue(1, Dimension.None), results[a.Id]);
        Assert.Equal(new NumberValue(3, Dimension.None), results[b.Id]);
        Assert.Equal(1, slow.Cancelled); // the old second node
        Assert.Equal(2, slow.Finished);  // the first node once, the new second node
        Assert.Equal(3, evaluator.Computations);
    }

    [Fact]
    public async Task A_run_started_just_after_one_is_cancelled_computes_afresh_rather_than_joining_the_cancelled_work()
    {
        // The app does this on every quick edit: cancel the run before, start the next at once. The second run must
        // never inherit the first's cancellation. Repeated, because it was a race.
        var slow = new Slow();
        var evaluator = With(slow.Operation(100));
        for (var i = 0; i < 20; i++)
        {
            var graph = Graph.Of(SlowNode(100 + i));
            using var first = new CancellationTokenSource();
            var oldRun = evaluator.Evaluate(graph, first.Token);
            await Task.Delay(i % 4 * 10, TestContext.Current.CancellationToken); // before, or while, the work runs
            first.Cancel();
            var results = await evaluator.Evaluate(graph, TestContext.Current.CancellationToken);
            Assert.Equal(new NumberValue(100 + i, Dimension.None), results[graph.Nodes[0].Id]);

            // The first run is cancelled, or, where the delay overshot its work (a slow CI runner's timers), it finished
            // first: then its result must be right too. Either way the second run above computed for itself.
            try
            {
                var old = await oldRun;
                Assert.Equal(new NumberValue(100 + i, Dimension.None), old[graph.Nodes[0].Id]);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    [Fact]
    public async Task The_one_thread_scheduler_runs_nodes_one_after_another_with_the_same_results()
    {
        var slow = new Slow();
        var evaluator = With(slow.Operation(50), Evaluator.OneThread);
        var box = Box(30, 20, 10);
        var results = await evaluator.Evaluate(Graph.Of(SlowNode(1), SlowNode(2), box), TestContext.Current.CancellationToken);
        Assert.Equal(1, slow.MostAtOnce);
        Assert.Equal(6000, ((PartValue)results[box.Id]).Part.Volume, 6);
    }

    [Fact]
    public async Task Each_node_is_reported_as_it_arrives()
    {
        var nodes = new[] { Box(10, 10, 10), Node("op.move", ("shape", Up), ("by", Vector(1, 2, 3))) };
        var seen = new List<NodeResult>();
        await new Evaluator().Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken, r => { lock (seen) seen.Add(r); });
        Assert.Equal(nodes.Select(r => r.Id).ToHashSet(), seen.Select(r => r.Node).ToHashSet());
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.ElapsedMilliseconds > 10_000)
            {
                throw new TimeoutException("The condition wasn't met within 10 s.");
            }

            await Task.Delay(10);
        }
    }
}
