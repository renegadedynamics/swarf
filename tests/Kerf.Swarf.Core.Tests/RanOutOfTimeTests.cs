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
/// is 20 seconds), so a loft's refusal is given by an operation of the tests' own, as Kerf gives it.
/// </summary>
public sealed class RanOutOfTimeTests
{
    /// <summary>An operation that runs out of time until <see cref="Quiet"/> (but for a tag under 1), then gives its tag, counting its tries.</summary>
    private sealed class Hurried
    {
        public bool Quiet { get; set; }
        public List<double> Tries { get; } = [];
        /// <summary>Called as each try begins, on the thread that works it out.</summary>
        public Action? Began { get; set; }

        public Evaluator Evaluator() => new(new Registry(BuiltIn.All.Append(new Operation
        {
            Id = "test.hurried", DisplayName = "Hurried", Category = "Test", NameStem = "hurried",
            Parameters = [new Parameter("tag", "Tag", ValueKind.Number) { Default = new NumberValue(0, Dimension.None) }],
            Output = ValueKind.Number, Chain = Chain.None, Export = e => e["tag"],
            Evaluate = i =>
            {
                lock (Tries)
                {
                    Tries.Add(i.Number("tag"));
                }

                Began?.Invoke();

                return Quiet || i.Number("tag") < 1 ? i["tag"] : ErrorValue.From(Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("modeling.loft-not-proved"), "Kerf's words.").WithValue("time-limit", 20));
            },
        })));
    }

    private static readonly NodeId A = NodeId.New(), B = NodeId.New(), Other = NodeId.New();

    private static Node Tagged(NodeId id, double tag) => Node("test.hurried", ("tag", Plain(tag))) with { Id = id };

    private static Node Elsewhere(double x) => Node("value.number", ("value", Plain(x))) with { Id = Other };

    private static async Task<Value> Run(Evaluator evaluator, params Node[] nodes) =>
        (await evaluator.Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken))[nodes[0].Id];

    [Fact]
    public async Task An_edit_elsewhere_doesnt_spend_the_time_again()
    {
        var hurried = new Hurried();
        var evaluator = hurried.Evaluator();
        for (var n = 0; n < 40; n++)
        {
            Assert.True(Assert.IsType<ErrorValue>(await Run(evaluator, Tagged(A, 1), Elsewhere(n))).RanOutOfTime);
        }

        Assert.Equal([1], hurried.Tries);
    }

    [Fact]
    public async Task Changed_and_changed_back_it_is_tried_again()
    {
        var hurried = new Hurried();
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
        var evaluator = hurried.Evaluator();
        await Run(evaluator, Tagged(A, 10));
        using var stopped = new CancellationTokenSource();
        using var over = new ManualResetEventSlim();
        hurried.Began = () =>
        {
            stopped.Cancel();
            over.Wait(TimeSpan.FromSeconds(30), CancellationToken.None); // still at work when its run is stopped, however the threads fall
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => evaluator.Evaluate(Graph.Of(Tagged(A, 2)), stopped.Token));
        hurried.Began = null;
        hurried.Quiet = true;
        over.Set();
        await Run(evaluator, Tagged(A, 2));
        Assert.IsType<NumberValue>(await Run(evaluator, Tagged(A, 10)));
    }

    [Fact]
    public async Task Asked_for_again_it_is_tried_again_and_nothing_else_is()
    {
        var hurried = new Hurried();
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
    public async Task A_calls_body_that_ran_out_says_so_on_the_call()
    {
        var hurried = new Hurried();
        var evaluator = hurried.Evaluator();
        var function = new Function("fn.slowly", "Slowly", SchematiqList.Create(new FunctionInput("tag", ValueKind.Number, Dimension.None)),
            SchematiqList.Create(Node("test.hurried", ("tag", new Input("tag")))));
        var call = Node(function.Id, ("tag", Plain(4)));
        var graph = Graph.Of(call) with { Functions = SchematiqList.Create(function) };
        Assert.True(Assert.IsType<ErrorValue>((await evaluator.Evaluate(graph, TestContext.Current.CancellationToken))[call.Id]).RanOutOfTime);
    }
}
