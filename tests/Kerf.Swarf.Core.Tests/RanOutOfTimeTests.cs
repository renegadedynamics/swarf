using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A refusal that came of running out of time says how busy the computer was, not what the inputs give (C12), so it is never
/// remembered as their result: tried again when the maker asks, or changes the node and changes it back; and not tried again,
/// at the whole limit each time, for every edit elsewhere. Kerf's own clock can't be run out in a test (a maker's least limit
/// is 20 seconds), so a loft's refusal, or an Extrude's to the next face, is given by an operation of the tests' own, as Kerf
/// or Swarf gives it.
/// </summary>
public sealed class RanOutOfTimeTests
{
    /// <summary>An operation that runs out of time until <see cref="Quiet"/> (but for a tag under 1), then gives its tag, counting its tries.</summary>
    private sealed class Hurried(bool extrude = false)
    {
        public bool Quiet { get; set; }
        public List<double> Tries { get; } = [];
        /// <summary>Called as each try begins, on the thread that works it out, with its tag; whether it is quiet was settled before.</summary>
        public Action<double>? Began { get; set; }

        public Evaluator Evaluator(Scheduler? scheduler = null) => new(new Registry(BuiltIn.All.Append(new Operation
        {
            Id = "test.hurried", DisplayName = "Hurried", Category = "Test", NameStem = "hurried",
            Parameters = [new Parameter("tag", "Tag", ValueKind.Number) { Default = new NumberValue(0, Dimension.None) }],
            Output = ValueKind.Number, Chain = Chain.None, Export = e => e["tag"],
            Evaluate = i =>
            {
                var quiet = Quiet;
                lock (Tries)
                {
                    Tries.Add(i.Number("tag"));
                }

                Began?.Invoke(i.Number("tag"));

                return quiet || i.Number("tag") < 1 ? i["tag"] : extrude ? ExtrudeOutOfTime.Value
                    : ErrorValue.From(Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("modeling.loft-not-proved"), "Kerf's words.").WithValue("time-limit", 20));
            },
        })), scheduler);
    }

    // Up to the next face past a ball, given no time at all: Swarf's own refusal, as the node makes an error of it.
    private static readonly Lazy<ErrorValue> ExtrudeOutOfTime = new(() =>
    {
        var plate = new Kerf.Modeling.Part(Kerf.Topology.Placement.Translation(0, 0, 40) * new Kerf.Modeling.Box(60, 60, 4));
        var solid = plate.Add(new Kerf.Modeling.Part(Kerf.Topology.Placement.Translation(0, 0, 15) * new Kerf.Modeling.Sphere(3))).Value;
        return ErrorValue.Of(Assert.Throws<Refused>(() => FeatureDepth.UpToNext([new Kerf.Modeling.Rectangle(10, 10).Faces().Single()], solid, false, false, out _, seconds: 0)));
    });

    /// <summary>A pool whose work's results are put away before it says it ended (<see cref="Last"/>), and that never stops
    /// work once begun, as Kerf's proof isn't stopped.</summary>
    private sealed class Pool
    {
        private Task _last = Task.CompletedTask;

        /// <summary>The work begun last: finished once its result has been put away.</summary>
        public Task Last => Volatile.Read(ref _last);

        public Task<Value> Run(Func<Value> work, CancellationToken token)
        {
            // What awaits this runs inside SetResult, so the evaluator has the result, or has dropped it, before this ends.
            var given = new TaskCompletionSource<Value>();
            Volatile.Write(ref _last, Task.Run(() =>
            {
                try
                {
                    given.SetResult(work());
                }
                catch (Exception e)
                {
                    given.SetException(e);
                }
            }, CancellationToken.None));
            return given.Task;
        }
    }

    // Starts a try and stops the run that wanted it while it is at work; what is given back lets the try end, refused.
    private static async Task<Func<Task>> Stopped(Hurried hurried, Evaluator evaluator, Pool pool, params Node[] nodes)
    {
        var stop = new CancellationTokenSource();
        var over = new ManualResetEventSlim();
        hurried.Began = tag =>
        {
            _ = stop.CancelAsync(); // on another thread: what waits for the run goes on at once, and would go on in this one
            over.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => evaluator.Evaluate(Graph.Of(nodes), stop.Token));
        hurried.Began = null;
        var going = pool.Last;
        return async () =>
        {
            over.Set();
            await going;
        };
    }

    private static readonly NodeId A = NodeId.New(), B = NodeId.New(), Other = NodeId.New();

    private static Node Tagged(NodeId id, double tag) => Node("test.hurried", ("tag", Plain(tag))) with { Id = id };

    private static Node Elsewhere(double x) => Node("value.number", ("value", Plain(x))) with { Id = Other };

    private static async Task<Value> Run(Evaluator evaluator, params Node[] nodes) =>
        (await evaluator.Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken))[nodes[0].Id];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_edit_elsewhere_doesnt_spend_the_time_again(bool extrude)
    {
        var hurried = new Hurried(extrude);
        var evaluator = hurried.Evaluator();
        for (var n = 0; n < 40; n++)
        {
            Assert.True(Assert.IsType<ErrorValue>(await Run(evaluator, Tagged(A, 1), Elsewhere(n))).RanOutOfTime);
        }

        Assert.Equal([1], hurried.Tries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Changed_and_changed_back_it_is_tried_again(bool extrude)
    {
        var hurried = new Hurried(extrude);
        var evaluator = hurried.Evaluator();
        await Run(evaluator, Tagged(A, 10));
        await Run(evaluator, Tagged(A, 2));
        hurried.Quiet = true;
        Assert.Equal(new NumberValue(10, Dimension.None), await Run(evaluator, Tagged(A, 10)));
        Assert.Equal([10, 2, 10], hurried.Tries);

        // What was worked out in time is remembered as any result is.
        await Run(evaluator, Tagged(A, 3));
        await Run(evaluator, Tagged(A, 10));
        Assert.Equal([10, 2, 10, 3], hurried.Tries);
    }

    [Fact]
    public async Task Changed_back_after_a_run_that_was_stopped_it_is_tried_again()
    {
        // The maker waits half of a shorter limit and goes back: the shorter one's run never finished.
        var hurried = new Hurried();
        var pool = new Pool();
        var evaluator = hurried.Evaluator(pool.Run);
        await Run(evaluator, Tagged(A, 10));
        var end = await Stopped(hurried, evaluator, pool, Tagged(A, 2));
        hurried.Quiet = true;
        await end();
        await Run(evaluator, Tagged(A, 2));
        Assert.IsType<NumberValue>(await Run(evaluator, Tagged(A, 10)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Asked_for_again_it_is_tried_again_and_nothing_else_is(bool extrude)
    {
        var hurried = new Hurried(extrude);
        var evaluator = hurried.Evaluator();
        await Run(evaluator, Tagged(A, 1), Elsewhere(1));
        var worked = evaluator.Computations;
        evaluator.ForgetRanOut();
        Assert.IsType<ErrorValue>(await Run(evaluator, Tagged(A, 1), Elsewhere(1))); // still too busy, and said again
        Assert.Equal(worked + 1, evaluator.Computations);
        hurried.Quiet = true;
        evaluator.ForgetRanOut();
        Assert.IsType<NumberValue>(await Run(evaluator, Tagged(A, 1), Elsewhere(1)));
        Assert.Equal([1, 1, 1], hurried.Tries);
    }

    [Fact]
    public async Task A_copy_changed_doesnt_spend_its_originals_time_again()
    {
        var hurried = new Hurried();
        var evaluator = hurried.Evaluator();
        await Run(evaluator, Tagged(A, 1), Tagged(B, 1));
        await Run(evaluator, Tagged(A, 1), Tagged(B, 2));
        await Run(evaluator, Tagged(A, 1), Tagged(B, 3));
        Assert.Equal([1, 2, 3], hurried.Tries);
    }

    [Fact]
    public async Task Each_pass_of_a_loop_and_a_call_in_an_input_keep_their_own_last_try()
    {
        var hurried = new Hurried();
        var evaluator = hurried.Evaluator();
        var inline = Node("value.number", ("value", Call("test.hurried", ("tag", Plain(7)))));
        var loop = Node(Flow.Repeat, ("count", Plain(3)));
        loop = loop.WithBlocks(Block.Of("body", Node("test.hurried", ("tag", new LoopVariable(loop.Id)))));
        for (var n = 0; n < 3; n++)
        {
            Assert.IsType<ErrorValue>(await Run(evaluator, inline, loop, Elsewhere(n)));
        }

        Assert.Equal([0, 1, 7], hurried.Tries.Order()); // the loop stops at the pass that failed
    }

    [Fact]
    public async Task A_stopped_try_that_runs_out_late_never_replaces_the_good_result_made_since()
    {
        var hurried = new Hurried();
        var pool = new Pool();
        var evaluator = hurried.Evaluator(pool.Run);
        var end = await Stopped(hurried, evaluator, pool, Tagged(A, 10));
        hurried.Quiet = true;
        var again = Run(evaluator, Tagged(A, 10)); // begun once the stopped one has ended, never beside it
        Assert.Equal([10], hurried.Tries);
        await end();
        Assert.IsType<NumberValue>(await again);
        Assert.IsType<NumberValue>(await Run(evaluator, Tagged(A, 10), Elsewhere(1)));
        Assert.Equal([10, 10], hurried.Tries);
    }

    [Fact]
    public async Task A_stopped_try_that_runs_out_while_it_is_tried_again_isnt_shown_for_the_new_one()
    {
        var hurried = new Hurried();
        var pool = new Pool();
        var evaluator = hurried.Evaluator(pool.Run);
        var end = await Stopped(hurried, evaluator, pool, Tagged(A, 10));
        evaluator.ForgetRanOut();
        hurried.Quiet = true;
        using var working = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        hurried.Began = _ =>
        {
            working.Set();
            go.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
        };
        var again = Run(evaluator, Tagged(A, 10));
        await end();
        Assert.True(working.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        var edited = Run(evaluator, Tagged(A, 10), Elsewhere(1));
        go.Set();
        Assert.IsType<NumberValue>(await edited);
        Assert.IsType<NumberValue>(await again);
        Assert.Equal([10, 10], hurried.Tries); // the edit's run waited for the new try, and began none of its own
    }

    [Fact]
    public async Task A_stopped_try_that_runs_out_late_doesnt_keep_either_from_being_tried_again()
    {
        var hurried = new Hurried();
        var pool = new Pool();
        var evaluator = hurried.Evaluator(pool.Run);
        var end = await Stopped(hurried, evaluator, pool, Tagged(A, 1));
        await Run(evaluator, Tagged(A, 2));
        await end();
        hurried.Quiet = true;
        Assert.IsType<NumberValue>(await Run(evaluator, Tagged(A, 1)));
        Assert.IsType<NumberValue>(await Run(evaluator, Tagged(A, 2)));
        Assert.Equal([1, 2, 1, 2], hurried.Tries);
    }

    [Fact]
    public async Task A_try_a_copy_still_waits_for_isnt_the_place_that_moved_ons()
    {
        // Two copies ask for 5; one moves on to 6, which runs out first. Then 5 runs out, for the other alone.
        var hurried = new Hurried();
        var evaluator = hurried.Evaluator();
        using var working = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        hurried.Began = tag =>
        {
            if (tag == 5)
            {
                working.Set();
                go.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
            }
        };
        var first = Run(evaluator, Tagged(A, 5), Tagged(B, 5));
        Assert.True(working.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        await Run(evaluator, Tagged(A, 6));
        go.Set();
        await first;
        await Run(evaluator, Tagged(A, 7), Tagged(B, 5));
        hurried.Quiet = true;
        Assert.IsType<NumberValue>(await Run(evaluator, Tagged(A, 6), Tagged(B, 5)));
    }

    [Fact]
    public async Task Tried_again_while_a_try_is_at_work_it_is_tried_once_more_if_that_one_runs_out()
    {
        var hurried = new Hurried();
        var evaluator = hurried.Evaluator();
        using var working = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        hurried.Began = _ =>
        {
            working.Set();
            go.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
        };
        var first = Run(evaluator, Tagged(A, 10));
        Assert.True(working.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        hurried.Quiet = true; // what the try at work gives was settled as it began
        for (var n = 0; n < 5; n++)
        {
            evaluator.ForgetRanOut();
        }

        var again = Run(evaluator, Tagged(A, 10));
        Assert.Equal([10], hurried.Tries);
        go.Set();
        Assert.IsType<NumberValue>(await again);
        Assert.IsType<NumberValue>(await first);
        Assert.Equal([10, 10], hurried.Tries);
    }

    [Fact]
    public async Task A_try_its_only_place_moved_on_from_keeps_no_refusal_though_an_older_run_waits_for_it()
    {
        var hurried = new Hurried();
        var evaluator = hurried.Evaluator();
        using var working = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        hurried.Began = tag =>
        {
            if (tag == 5)
            {
                working.Set();
                go.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
            }
        };
        var older = Run(evaluator, Tagged(A, 5));
        Assert.True(working.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        await Run(evaluator, Tagged(A, 6));
        go.Set();
        Assert.IsType<ErrorValue>(await older);
        hurried.Quiet = true;
        Assert.IsType<NumberValue>(await Run(evaluator, Tagged(A, 5)));
    }

    [Fact]
    public async Task On_one_thread_changed_and_changed_back_it_is_tried_again()
    {
        var hurried = new Hurried();
        var evaluator = hurried.Evaluator(Core.Evaluation.Evaluator.OneThread);
        await Run(evaluator, Tagged(A, 10));
        await Run(evaluator, Tagged(A, 2));
        hurried.Quiet = true;
        Assert.IsType<NumberValue>(await Run(evaluator, Tagged(A, 10)));
        Assert.Equal([10, 2, 10], hurried.Tries);
    }

    [Fact]
    public async Task A_deleted_copy_keeps_no_refusal()
    {
        var hurried = new Hurried();
        var evaluator = hurried.Evaluator();
        await Run(evaluator, Tagged(A, 5), Tagged(B, 5));
        await Run(evaluator, Tagged(A, 5)); // B deleted
        await Run(evaluator, Tagged(A, 6));
        hurried.Quiet = true;
        Assert.IsType<NumberValue>(await Run(evaluator, Tagged(A, 5)));
        Assert.Equal([5, 6, 5], hurried.Tries);
    }

    [Fact]
    public async Task A_function_edited_keeps_its_bodys_last_try_through_edits_elsewhere()
    {
        // A body's node is in the graph as much as any: a preview's place isn't taken for a deleted node's.
        var hurried = new Hurried();
        var evaluator = hurried.Evaluator();
        var function = new Function("fn.slowly", "Slowly", SchematiqList.Create<FunctionInput>(), SchematiqList.Create(Tagged(A, 4)));
        for (var n = 0; n < 3; n++)
        {
            var graph = Graph.Of(Elsewhere(n)) with { Functions = SchematiqList.Create(function) };
            Assert.IsType<ErrorValue>((await evaluator.Preview(graph, function, TestContext.Current.CancellationToken))[A]);
        }

        Assert.Equal([4], hurried.Tries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_calls_body_that_ran_out_says_so_on_the_call(bool extrude)
    {
        var hurried = new Hurried(extrude);
        var evaluator = hurried.Evaluator();
        var function = new Function("fn.slowly", "Slowly", SchematiqList.Create(new FunctionInput("tag", ValueKind.Number, Dimension.None)),
            SchematiqList.Create(Node("test.hurried", ("tag", new Input("tag")))));
        var call = Node(function.Id, ("tag", Plain(4)));
        var graph = Graph.Of(call) with { Functions = SchematiqList.Create(function) };
        Assert.True(Assert.IsType<ErrorValue>((await evaluator.Evaluate(graph, TestContext.Current.CancellationToken))[call.Id]).RanOutOfTime);
    }
}
