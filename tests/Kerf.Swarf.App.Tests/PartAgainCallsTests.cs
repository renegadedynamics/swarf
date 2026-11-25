using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A List in a function's body, shown through calls that take different branches (C8): each of the graph's calls is
/// walked by its own run, so a call whose branch gives the List twice warns, after "In Pick's body:", and one whose branch
/// gives something else doesn't, whatever their order; a call in a body is walked for the call round it; and every call
/// that shows the List says it.
/// </summary>
public sealed class PartAgainCallsTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Box(string name) => Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName(name);

    private static Literal Yes(bool flag) => new(new BooleanValue(flag));

    // Pick(flag): if flag, a box; else a pair, a box and the box moved, in a List: the part twice.
    private static Function Pick()
    {
        var drawn = Box("drawn");
        var pair = Node.Create(Flow.List, 1).WithName("pair").WithBlocks(Block.Of("items", drawn,
            Node.Create("op.move", 1, ("shape", new NodeReference(drawn.Id)), ("by", Literals.Vector(50, 0, 0))).WithName("moved")));
        var choose = Node.Create(Flow.If, 1, ("condition", new Input("flag"))).WithName("choose")
                         .WithBlocks(Block.Of("then", Box("plain")), Block.Of("else", pair));
        return new Function("fn.pick", "Pick", SchematiqList.Create(new FunctionInput("flag", ValueKind.Boolean)), SchematiqList.Create(choose));
    }

    // Outer(flag): a call of Pick with its own flag.
    private static Function Outer() =>
        new("fn.outer", "Outer", SchematiqList.Create(new FunctionInput("flag", ValueKind.Boolean)),
            SchematiqList.Create(Node.Create("fn.pick", 1, ("flag", new Input("flag"))).WithName("inner")));

    private static Node Call(string function, string name, bool flag) => Node.Create(function, 1, ("flag", Yes(flag))).WithName(name);

    // Which of the calls warn of the part twice in Pick's body.
    private static async Task<List<string>> Warned(params Node[] calls)
    {
        var graph = Graph.Of(Node.Create(Flow.List, 1).WithName("calls").WithBlocks(Block.Of("items", calls))) with { Functions = SchematiqList.Create(Pick(), Outer()) };
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        foreach (var call in calls)
        {
            Assert.IsNotType<ErrorValue>(results[call.Id]);
        }

        return [.. calls.Where(c => results[c.Id].Warnings.Any(w => w.Code == PartAgain.Code && w.Message.StartsWith("In Pick's body: drawn appears twice in pair", StringComparison.Ordinal)))
                        .Select(c => c.Name!)];
    }

    [Fact]
    public async Task Two_calls_taking_different_branches_warn_on_the_one_that_shows_the_pair_in_either_order()
    {
        Assert.Equal(["c1"], await Warned(Call("fn.pick", "c0", true), Call("fn.pick", "c1", false)));
        Assert.Equal(["c0"], await Warned(Call("fn.pick", "c0", false), Call("fn.pick", "c1", true)));
    }

    [Fact]
    public async Task Three_calls_warn_on_each_that_shows_the_pair()
    {
        Assert.Equal(["c1", "c2"], await Warned(Call("fn.pick", "c0", true), Call("fn.pick", "c1", false), Call("fn.pick", "c2", false)));
    }

    [Fact]
    public async Task A_call_in_a_body_is_walked_for_the_call_round_it_and_named_where_the_List_is()
    {
        var graph = Graph.Of(Node.Create(Flow.List, 1).WithName("calls").WithBlocks(Block.Of("items", Call("fn.outer", "o0", true), Call("fn.outer", "o1", false))))
                    with { Functions = SchematiqList.Create(Pick(), Outer()) };
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var calls = graph.Nodes[0].Block("items")!.Nodes;
        Assert.DoesNotContain(results[calls[0].Id].Warnings, w => w.Code == PartAgain.Code);
        var said = Assert.Single(results[calls[1].Id].Warnings, w => w.Code == PartAgain.Code);
        // The function whose body holds the List, and the way there.
        Assert.StartsWith("In Pick's body (through Outer): drawn appears twice in pair", said.Message, StringComparison.Ordinal);
        Assert.StartsWith("Open Pick (edit the function) and answer it there, on moved", said.Try, StringComparison.Ordinal);
    }

    // Sw(n): case 0, the pair; else a box.
    private static Function Sw()
    {
        var drawn = Box("drawn");
        var pair = Node.Create(Flow.List, 1).WithName("pair").WithBlocks(Block.Of("items", drawn,
            Node.Create("op.move", 1, ("shape", new NodeReference(drawn.Id)), ("by", Literals.Vector(50, 0, 0))).WithName("moved")));
        var choose = Node.Create(Flow.Switch, 1, ("value", new Input("n"))).WithName("choose")
                         .WithBlocks(Block.Of(Flow.CasePrefix + "0", pair), Block.Of(Flow.Default, Box("plain")));
        return new Function("fn.sw", "Sw", SchematiqList.Create(new FunctionInput("n", ValueKind.Number, Dimension.None)), SchematiqList.Create(choose));
    }

    // A Repeat of two passes over Sw(pass): the first gives the pair, the last, which the Repeat gives, a box.
    private static Node Twice(string name)
    {
        var repeat = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(2, Dimension.None)))).WithName(name);
        return repeat.WithBlocks(Block.Of("body", Node.Create("fn.sw", 1, ("n", new LoopVariable(repeat.Id))).WithName("pick")));
    }

    [Fact]
    public async Task A_call_in_a_loop_counts_its_last_pass_alone_in_the_graph_and_in_a_body()
    {
        var sw = Sw();
        var top = Graph.Of(Twice("again")) with { Functions = SchematiqList.Create(sw) };
        var results = await new Evaluator().Evaluate(top, TestContext.Current.CancellationToken);
        Assert.IsType<PartValue>(results[top.Nodes[0].Id]);
        Assert.DoesNotContain(results.Values.SelectMany(v => v.Warnings), w => w.Code == PartAgain.Code);

        // The same Repeat in a function's body, its call the model.
        var many = new Function("fn.many", "Many", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(Twice("again")));
        var inBody = Graph.Of(Node.Create("fn.many", 1).WithName("call")) with { Functions = SchematiqList.Create(sw, many) };
        var bodyResults = await new Evaluator().Evaluate(inBody, TestContext.Current.CancellationToken);
        Assert.IsType<PartValue>(bodyResults[inBody.Nodes[0].Id]);
        Assert.DoesNotContain(bodyResults.Values.SelectMany(v => v.Warnings), w => w.Code == PartAgain.Code);

        // And where its last pass gives the pair (one pass), it is said.
        var once = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(1, Dimension.None)))).WithName("once");
        once = once.WithBlocks(Block.Of("body", Node.Create("fn.sw", 1, ("n", new LoopVariable(once.Id))).WithName("pick")));
        var shown = Graph.Of(once) with { Functions = SchematiqList.Create(sw) };
        var shownResults = await new Evaluator().Evaluate(shown, TestContext.Current.CancellationToken);
        Assert.Contains(shownResults[once.Block("body")!.Nodes[0].Id].Warnings, w => w.Code == PartAgain.Code); // on the call, as it ran last
    }

    [Fact]
    public async Task A_calls_warning_is_answered_in_the_functions_body_never_on_the_call()
    {
        var pick = Pick();
        var call = Call("fn.pick", "c0", false);
        var graph = Graph.Of(call) with { Functions = SchematiqList.Create(pick) };
        var s = AppState.Empty with { Graph = graph };
        Assert.Contains((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[call.Id].Warnings, w => w.Code == PartAgain.Code);

        // On the call, both answers are refused, saying where to answer it; the inspector shows them only on an item.
        Assert.Null(PartAgain.RunOf(graph, Registry.Default, call.Id));
        Assert.StartsWith("c0 is a call of Pick: the part twice is in Pick's body. Open Pick", Commands.EditInPlace(s, Registry.Default, call.Id).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("c0 is a call of Pick", Commands.KeepAsCopy(s, Registry.Default, call.Id, copy: true).Refusal, StringComparison.Ordinal);

        // In the body, previewed as the function is edited, the item says it, and is edited in place there.
        var moved = pick.Body[0].Block("else")!.Nodes[0].Block("items")!.Nodes[1];
        var preview = await new Evaluator().Preview(graph, pick, new Dictionary<string, Value> { ["flag"] = new BooleanValue(false) }, TestContext.Current.CancellationToken);
        Assert.Contains(preview[moved.Id].Warnings, w => w.Code == PartAgain.Code && w.Message.StartsWith("drawn appears twice in pair", StringComparison.Ordinal));
        var edited = Commands.EditInPlace(s, Registry.Default, moved.Id);
        Assert.Null(edited.Refusal);
        var after = await new Evaluator().Evaluate(edited.Graph, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(after[call.Id].Warnings, w => w.Code == PartAgain.Code);
    }

    [Fact]
    public async Task Every_call_that_shows_the_pair_says_it()
    {
        Assert.Equal(["c0", "c1"], await Warned(Call("fn.pick", "c0", false), Call("fn.pick", "c1", false)));
    }

    // A Repeat of two passes over Sw(pass), each pushing what the call gave onto the loop's running list (from an empty
    // List): the list holds the first pass's pair and the last's box, so the pair is shown. With a box pushed before the
    // call's result, two pushes a pass, where asked.
    private static (Node Start, Node Loop) Pushing(string name, bool twoPushes = false)
    {
        var start = Node.Create(Flow.List, 1).WithName(name + "-start");
        var repeat = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(2, Dimension.None))), (Flow.From, new NodeReference(start.Id))).WithName(name);
        var pick = Node.Create("fn.sw", 1, ("n", new LoopVariable(repeat.Id))).WithName("pick");
        if (!twoPushes)
        {
            var push = Node.Create("list.push", 1, ("list", new NodeReference(repeat.Id)), ("item", new NodeReference(pick.Id))).WithName("pushed");
            return (start, repeat.WithBlocks(Block.Of("body", pick, push)));
        }

        var plain = Box("plain");
        var first = Node.Create("list.push", 1, ("list", new NodeReference(repeat.Id)), ("item", new NodeReference(plain.Id))).WithName("first");
        var second = Node.Create("list.push", 1, ("list", new NodeReference(first.Id)), ("item", new NodeReference(pick.Id))).WithName("second");
        return (start, repeat.WithBlocks(Block.Of("body", pick, plain, first, second)));
    }

    private static bool SaysSwsPair(Value value) =>
        value.Warnings.Any(w => w.Code == PartAgain.Code && w.Message.StartsWith("In Sw's body", StringComparison.Ordinal) && w.Message.Contains("drawn appears twice in pair", StringComparison.Ordinal));

    [Fact]
    public async Task A_loop_pushing_each_passs_call_shows_every_pass_and_warns_of_an_earlier_one_where_a_plain_loop_counts_its_last()
    {
        var sw = Sw();

        // Pushed: the first pass's pair is in the running list the model shows, so the call says it, though its last pass
        // gave a box.
        var (start, loop) = Pushing("again");
        var pushed = Graph.Of(start, loop) with { Functions = SchematiqList.Create(sw) };
        var results = await new Evaluator().Evaluate(pushed, TestContext.Current.CancellationToken);
        Assert.Equal(2, Assert.IsType<ListValue>(results[loop.Id]).Items.Count);
        Assert.True(SaysSwsPair(results[loop.Block("body")!.Nodes[0].Id]), "The pushing loop's call doesn't say the first pass's pair.");

        // Two pushes a pass: the same.
        var (start2, loop2) = Pushing("again", twoPushes: true);
        var twice = Graph.Of(start2, loop2) with { Functions = SchematiqList.Create(sw) };
        var twiceResults = await new Evaluator().Evaluate(twice, TestContext.Current.CancellationToken);
        Assert.Equal(4, Assert.IsType<ListValue>(twiceResults[loop2.Id]).Items.Count);
        Assert.True(SaysSwsPair(twiceResults[loop2.Block("body")!.Nodes[0].Id]), "The loop pushing twice a pass doesn't say the first pass's pair.");

        // The plain loop over the same calls gives its last pass's box alone: nothing said (as before).
        var plain = Graph.Of(Twice("again")) with { Functions = SchematiqList.Create(sw) };
        var plainResults = await new Evaluator().Evaluate(plain, TestContext.Current.CancellationToken);
        Assert.IsType<PartValue>(plainResults[plain.Nodes[0].Id]);
        Assert.DoesNotContain(plainResults.Values.SelectMany(v => v.Warnings), w => w.Code == PartAgain.Code);
    }

    // A Repeat of two passes whose body is the graph's own Switch on the pass, not a call: case 0, the pair; else a box.
    // Pushed onto the running list, or not.
    private static (Node Start, Node Loop, Node Moved) Switching(bool pushed)
    {
        var start = Node.Create(Flow.List, 1).WithName("start");
        var repeat = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(2, Dimension.None))), (Flow.From, new NodeReference(start.Id))).WithName("again");
        var drawn = Box("drawn");
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(drawn.Id)), ("by", Literals.Vector(50, 0, 0))).WithName("moved");
        var pair = Node.Create(Flow.List, 1).WithName("pair").WithBlocks(Block.Of("items", drawn, moved));
        var choose = Node.Create(Flow.Switch, 1, ("value", new LoopVariable(repeat.Id))).WithName("choose")
                         .WithBlocks(Block.Of(Flow.CasePrefix + "0", pair), Block.Of(Flow.Default, Box("plain")));
        var body = pushed ? Block.Of("body", choose, Node.Create("list.push", 1, ("list", new NodeReference(repeat.Id)), ("item", new NodeReference(choose.Id))))
            : Block.Of("body", choose);
        return (start, repeat.WithBlocks(body), moved);
    }

    [Fact]
    public async Task A_loop_whose_body_leads_back_to_the_loop_is_walked_once()
    {
        // An off last node hands on its base, here the loop's running result, which leads the walk back to the loop it is
        // walking: walked once, not again for ever (the full run's stack overflow, 25 November 2026). Also in a body, and in
        // a loop that pushes.
        var box = Box("box");
        var loop = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(3, Dimension.None))), (Flow.From, new NodeReference(box.Id))).WithName("again");
        loop = loop.WithBlocks(Block.Of("body", Node.Create("op.move", 1, ("shape", new NodeReference(loop.Id)), ("by", Literals.Vector(5, 0, 0))) with { Suppressed = true }));
        var graph = Graph.Of(box, loop);
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.IsType<PartValue>(results[loop.Id]);
        Assert.DoesNotContain(results.Values.SelectMany(v => v.Warnings), w => w.Code == PartAgain.Code);
        Assert.Empty(PartAgain.Of(graph, Registry.Default));

        var held = new Function("fn.held", "Held", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(box, loop));
        var called = Graph.Of(Node.Create("fn.held", 1).WithName("call")) with { Functions = SchematiqList.Create(held) };
        Assert.IsType<PartValue>((await new Evaluator().Evaluate(called, TestContext.Current.CancellationToken))[called.Nodes[0].Id]);

        var start = Node.Create(Flow.List, 1).WithName("start");
        var gather = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(2, Dimension.None))), (Flow.From, new NodeReference(start.Id))).WithName("gather");
        var push = Node.Create("list.push", 1, ("list", new NodeReference(gather.Id)), ("item", new NodeReference(box.Id)));
        var off = Node.Create("op.move", 1, ("shape", new NodeReference(gather.Id)), ("by", Literals.Vector(5, 0, 0))) with { Suppressed = true };
        gather = gather.WithBlocks(Block.Of("body", push, off));
        var pushed = Graph.Of(start, box, gather);
        await new Evaluator().Evaluate(pushed, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_List_of_the_graphs_own_shown_only_in_an_earlier_pass_is_said_on_the_loop()
    {
        // The pair's items are "not taken" in the last pass, which their results are, so the loop says it, naming the pass
        // and where to answer it; the commands answer it on the item, as anywhere.
        var (start, loop, moved) = Switching(pushed: true);
        var graph = Graph.Of(start, loop);
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var said = Assert.Single(results[loop.Id].Warnings, w => w.Code == PartAgain.Code);
        Assert.StartsWith("In an earlier pass of again: drawn appears twice in pair", said.Message, StringComparison.Ordinal);
        Assert.Contains("Answer it on moved", said.Try, StringComparison.Ordinal);
        Assert.Null(Commands.KeepAsCopy(AppState.Empty with { Graph = graph }, Registry.Default, moved.Id, copy: true).Refusal);

        // Not pushed, the loop shows its last pass's box: nothing said.
        var (start2, plainLoop, _) = Switching(pushed: false);
        var plain = await new Evaluator().Evaluate(Graph.Of(start2, plainLoop), TestContext.Current.CancellationToken);
        Assert.DoesNotContain(plain.Values.SelectMany(v => v.Warnings), w => w.Code == PartAgain.Code);
    }

    [Fact]
    public async Task Each_pass_is_walked_as_it_ran_through_loops_inside_calls_and_calls_inside_loops()
    {
        var sw = Sw();

        // The pushing loop in a function's body, its call the model: said on the graph's call, after "In Sw's body".
        var (start, loop) = Pushing("again");
        var pushes = new Function("fn.pushes", "Pushes", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(start, loop));
        var inBody = Graph.Of(Node.Create("fn.pushes", 1).WithName("call")) with { Functions = SchematiqList.Create(sw, pushes) };
        var bodyResults = await new Evaluator().Evaluate(inBody, TestContext.Current.CancellationToken);
        Assert.True(SaysSwsPair(bodyResults[inBody.Nodes[0].Id]), "A call of a body with a pushing loop doesn't say the first pass's pair.");

        // A plain loop of two passes, each over a call of that body: its last pass shows that call's running list whole,
        // the pair in it, so it is said.
        var outer = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(2, Dimension.None)))).WithName("outer");
        outer = outer.WithBlocks(Block.Of("body", Node.Create("fn.pushes", 1).WithName("each")));
        var plainOverPushing = Graph.Of(outer) with { Functions = SchematiqList.Create(sw, pushes) };
        var plainOverResults = await new Evaluator().Evaluate(plainOverPushing, TestContext.Current.CancellationToken);
        Assert.True(SaysSwsPair(plainOverResults[outer.Block("body")!.Nodes[0].Id]), "A plain loop over a pushing one doesn't say its pair.");

        // A pushing loop of two passes, each over a call of a body whose plain loop ends in a box: every pass is shown, but
        // each of those calls shows its own loop's last pass alone, a box, so nothing is said.
        var many = new Function("fn.many", "Many", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(Twice("inner")));
        var from = Node.Create(Flow.List, 1).WithName("none");
        var gather = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(2, Dimension.None))), (Flow.From, new NodeReference(from.Id))).WithName("gather");
        var call = Node.Create("fn.many", 1).WithName("each");
        gather = gather.WithBlocks(Block.Of("body", call, Node.Create("list.push", 1, ("list", new NodeReference(gather.Id)), ("item", new NodeReference(call.Id)))));
        var pushingOverPlain = Graph.Of(from, gather) with { Functions = SchematiqList.Create(sw, many) };
        var pushingOverResults = await new Evaluator().Evaluate(pushingOverPlain, TestContext.Current.CancellationToken);
        Assert.Equal(2, Assert.IsType<ListValue>(pushingOverResults[gather.Id]).Items.Count);
        Assert.DoesNotContain(pushingOverResults.Values.SelectMany(v => v.Warnings), w => w.Code == PartAgain.Code);
    }
}
