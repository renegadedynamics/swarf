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
}
