using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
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
    public async Task A_call_in_a_body_is_walked_for_the_call_round_it()
    {
        var warned = await WarnedOuter(Call("fn.outer", "o0", true), Call("fn.outer", "o1", false));
        Assert.Equal(["o1"], warned);
    }

    [Fact]
    public async Task Every_call_that_shows_the_pair_says_it()
    {
        Assert.Equal(["c0", "c1"], await Warned(Call("fn.pick", "c0", false), Call("fn.pick", "c1", false)));
    }

    // As Warned, for Outer's calls: the warning is said on the graph's own call, after the outermost function's name.
    private static async Task<List<string>> WarnedOuter(params Node[] calls)
    {
        var graph = Graph.Of(Node.Create(Flow.List, 1).WithName("calls").WithBlocks(Block.Of("items", calls))) with { Functions = SchematiqList.Create(Pick(), Outer()) };
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        return [.. calls.Where(c => results[c.Id].Warnings.Any(w => w.Code == PartAgain.Code)).Select(c => c.Name!)];
    }
}
