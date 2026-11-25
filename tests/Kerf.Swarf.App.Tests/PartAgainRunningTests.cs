using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A loop's running result, followed back (C8, the same part twice in a List): inside a pass, a reference to the loop is
/// the pass before's result, and before the first, its From. So whatever a loop's result leads back through (a Push onto
/// it, an off node handing it on, an empty body) is walked pass by pass to the From, each pass as it ran, and a part twice
/// shown in any of them is said: on its item, or on its call, or, where that has the last pass's "not taken", on the loop.
/// The review of fix/review-follow-ups (25 November 2026) gave these cases.
/// </summary>
public sealed class PartAgainRunningTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal N(double x) => new(new NumberValue(x, Dimension.None));

    private static Node Box(string name) => Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName(name);

    private static Node Pair(string name = "pair")
    {
        var drawn = Box("drawn");
        return Node.Create(Flow.List, 1).WithName(name).WithBlocks(Block.Of("items", drawn,
            Node.Create("op.move", 1, ("shape", new NodeReference(drawn.Id)), ("by", Literals.Vector(50, 0, 0))).WithName("moved")));
    }

    // Sw(n): case 0, the pair; else a box.
    private static Function Sw()
    {
        var choose = Node.Create(Flow.Switch, 1, ("value", new Input("n"))).WithName("choose")
                         .WithBlocks(Block.Of(Flow.CasePrefix + "0", Pair()), Block.Of(Flow.Default, Box("plain")));
        return new Function("fn.sw", "Sw", SchematiqList.Create(new FunctionInput("n", ValueKind.Number, Dimension.None)), SchematiqList.Create(choose));
    }

    private static Node Off(Node of) => Node.Create("op.move", 1, ("shape", new NodeReference(of.Id)), ("by", Literals.Vector(5, 0, 0))).WithName("off") with { Suppressed = true };

    private static Node PushOnto(Node loop, Node item) => Node.Create("list.push", 1, ("list", new NodeReference(loop.Id)), ("item", new NodeReference(item.Id)));

    private static Node Loop(string name, double count, Node? from = null) =>
        from is null ? Node.Create(Flow.Repeat, 1, ("count", N(count))).WithName(name)
            : Node.Create(Flow.Repeat, 1, ("count", N(count)), (Flow.From, new NodeReference(from.Id))).WithName(name);

    // Each part-again warning, as "node: message".
    private static async Task<List<string>> Said(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        return [.. results.SelectMany(r => r.Value.Warnings.Where(w => w.Code == PartAgain.Code).Select(w => $"{graph.Find(r.Key)?.Node.Name}: {w.Message}"))];
    }

    private static void Once(List<string> said, string starts) =>
        Assert.True(said.Count == 1 && said[0].StartsWith(starts, StringComparison.Ordinal), $"Expected one warning \"{starts}…\", said: {string.Join(" | ", said)}");

    [Fact]
    public async Task A_plain_loop_whose_last_pass_hands_on_the_running_result_says_the_pass_before()
    {
        // A2: pass 0 gives the pair; pass 1 hands on the running result (pass 0's pair) through an off node, so the loop
        // gives the pair. The pair's items are "not taken" in the last pass: said on the loop.
        var loop = Loop("again", 2);
        var choose = Node.Create(Flow.Switch, 1, ("value", new LoopVariable(loop.Id))).WithName("choose")
                         .WithBlocks(Block.Of(Flow.CasePrefix + "0", Pair()), Block.Of(Flow.Default, Off(loop)));
        Once(await Said(Graph.Of(loop.WithBlocks(Block.Of("body", choose)))), "again: In an earlier pass of again: drawn appears twice in pair");

        // A2b: the same, pass 0 a call of Sw(0), which is "not taken" in the last pass: said on the loop, in Sw's words.
        var loop2 = Loop("again", 2);
        var choose2 = Node.Create(Flow.Switch, 1, ("value", new LoopVariable(loop2.Id))).WithName("choose")
                          .WithBlocks(Block.Of(Flow.CasePrefix + "0", Node.Create("fn.sw", 1, ("n", N(0))).WithName("pick")), Block.Of(Flow.Default, Off(loop2)));
        Once(await Said(Graph.Of(loop2.WithBlocks(Block.Of("body", choose2))) with { Functions = SchematiqList.Create(Sw()) }),
             "again: In an earlier pass of again: In Sw's body: drawn appears twice in pair");
    }

    [Theory]
    [InlineData(3)]
    [InlineData(10)]
    [InlineData(1000)]
    public async Task A_plain_loop_of_many_passes_handing_on_its_running_result_says_the_first_pass(int passes)
    {
        // The review's C5/C7: every pass after the first hands on the running result through an off node, back to pass
        // 0's pair. The block a pass took is told by its own node that ran (the off node), never by what that hands on (the
        // loop, which no pass's record holds), so each pass leads to the one before, back to the first.
        var loop = Loop("again", passes);
        var choose = Node.Create(Flow.Switch, 1, ("value", new LoopVariable(loop.Id))).WithName("choose")
                         .WithBlocks(Block.Of(Flow.CasePrefix + "0", Pair()), Block.Of(Flow.Default, Off(loop)));
        Once(await Said(Graph.Of(loop.WithBlocks(Block.Of("body", choose)))), "again: In an earlier pass of again: drawn appears twice in pair");
    }

    [Fact]
    public async Task An_earlier_pass_handing_on_a_node_outside_its_block_walks_that_node_where_it_stands()
    {
        // In a loop of three passes, pass 1 alone takes a branch whose off node hands on a node outside the branch: the
        // graph's own pair (outside the loop), or a pair made in the body each pass. Pushed, so pass 1 is shown; the pair is
        // said on its item, whose result is real (the graph's, or the last pass's of a node every pass makes).
        foreach (var inBody in new[] { false, true })
        {
            var pair = Pair(inBody ? "made" : "outside");
            var start = Node.Create(Flow.List, 1).WithName("start");
            var loop = Loop("again", 3, start);
            var choose = Node.Create(Flow.Switch, 1, ("value", new LoopVariable(loop.Id))).WithName("choose")
                             .WithBlocks(Block.Of(Flow.CasePrefix + "1", Off(pair)), Block.Of(Flow.Default, Box("plain")));
            var body = inBody ? Block.Of("body", pair, choose, PushOnto(loop, choose)) : Block.Of("body", choose, PushOnto(loop, choose));
            var graph = inBody ? Graph.Of(start, loop.WithBlocks(body)) : Graph.Of(pair, start, loop.WithBlocks(body));
            Once(await Said(graph), $"moved: drawn appears twice in {pair.Name}");
        }
    }

    [Fact]
    public async Task A_pushing_loops_From_is_shown_with_its_passes_and_without_any()
    {
        // A5: the From, a pair, is the start of the running list every pass pushes onto; A5b: with no passes, the loop gives it.
        foreach (var count in new[] { 2.0, 0.0 })
        {
            var pair = Pair("frompair");
            var loop = Loop("again", count, pair);
            var box = Box("each");
            Once(await Said(Graph.Of(pair, loop.WithBlocks(Block.Of("body", box, PushOnto(loop, box))))), "moved: drawn appears twice in frompair");
        }

        // A5c: no passes from an empty List, over a call that would give the pair: nothing shown, nothing said.
        var start = Node.Create(Flow.List, 1).WithName("start");
        var none = Loop("again", 0, start);
        var pick = Node.Create("fn.sw", 1, ("n", new LoopVariable(none.Id))).WithName("pick");
        Assert.Empty(await Said(Graph.Of(start, none.WithBlocks(Block.Of("body", pick, PushOnto(none, pick)))) with { Functions = SchematiqList.Create(Sw()) }));
    }

    [Fact]
    public async Task What_an_earlier_pass_reaches_outside_the_loop_is_walked_where_it_stands()
    {
        // A1: the pushing loop's pass 0 hands on, through an off node, a graph If outside the loop whose taken branch is the
        // pair: walked by the graph's results, where it stands, so said on the item. A1c: the same with the pair itself.
        // A1d: every pass hands it on.
        static Node If() => Node.Create(Flow.If, 1, ("condition", new Literal(new BooleanValue(true)))).WithName("x").WithBlocks(Block.Of("then", Pair()), Block.Of("else", Box("xelse")));
        foreach (var (outside, everyPass) in new[] { (If(), false), (Pair("xpair"), false), (If(), true) })
        {
            var start = Node.Create(Flow.List, 1).WithName("start");
            var loop = Loop("again", 2, start);
            var off = Off(outside);
            var given = everyPass ? off
                : Node.Create(Flow.Switch, 1, ("value", new LoopVariable(loop.Id))).WithName("choose").WithBlocks(Block.Of(Flow.CasePrefix + "0", off), Block.Of(Flow.Default, Box("plain")));
            Once(await Said(Graph.Of(outside, start, loop.WithBlocks(Block.Of("body", given, PushOnto(loop, given))))), "moved: drawn appears twice in");
        }
    }

    [Fact]
    public async Task Nested_loops_and_calls_are_walked_pass_by_pass()
    {
        var sw = Sw();

        // A3: a pushing outer loop over a pushing inner one over Sw(the outer pass): the outer's first pass gives the pair.
        var oStart = Node.Create(Flow.List, 1).WithName("ostart");
        var outer = Loop("outer", 2, oStart);
        var iStart = Node.Create(Flow.List, 1).WithName("istart");
        var inner = Loop("inner", 2, iStart);
        var pick = Node.Create("fn.sw", 1, ("n", new LoopVariable(outer.Id))).WithName("pick");
        inner = inner.WithBlocks(Block.Of("body", pick, PushOnto(inner, pick)));
        outer = outer.WithBlocks(Block.Of("body", iStart, inner, PushOnto(outer, inner)));
        Once(await Said(Graph.Of(oStart, outer) with { Functions = SchematiqList.Create(sw) }), "pick: In Sw's body: drawn appears twice in pair");

        // A3b: a plain outer over a pushing inner over Sw(the inner pass): the outer's last pass shows every inner pass.
        var outer2 = Loop("outer", 2);
        var iStart2 = Node.Create(Flow.List, 1).WithName("istart");
        var inner2 = Loop("inner", 2, iStart2);
        var pick2 = Node.Create("fn.sw", 1, ("n", new LoopVariable(inner2.Id))).WithName("pick");
        inner2 = inner2.WithBlocks(Block.Of("body", pick2, PushOnto(inner2, pick2)));
        Once(await Said(Graph.Of(outer2.WithBlocks(Block.Of("body", iStart2, inner2))) with { Functions = SchematiqList.Create(sw) }), "pick: In Sw's body: drawn appears twice in pair");

        // A4: a pushing loop over calls of Pushes, whose body pushes Sw(its pass); A4b: the graph's call of Wrap, whose
        // body is a pushing loop over Pushes.
        var fStart = Node.Create(Flow.List, 1).WithName("fstart");
        var fInner = Loop("finner", 2, fStart);
        var fPick = Node.Create("fn.sw", 1, ("n", new LoopVariable(fInner.Id))).WithName("pick");
        fInner = fInner.WithBlocks(Block.Of("body", fPick, PushOnto(fInner, fPick)));
        var pushes = new Function("fn.pushes", "Pushes", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(fStart, fInner));

        var gStart = Node.Create(Flow.List, 1).WithName("gstart");
        var gather = Loop("gather", 2, gStart);
        var each = Node.Create("fn.pushes", 1).WithName("each");
        gather = gather.WithBlocks(Block.Of("body", each, PushOnto(gather, each)));
        Once(await Said(Graph.Of(gStart, gather) with { Functions = SchematiqList.Create(sw, pushes) }), "each: In Sw's body (through Pushes): drawn appears twice in pair");

        var wStart = Node.Create(Flow.List, 1).WithName("wstart");
        var wLoop = Loop("wloop", 2, wStart);
        var callPushes = Node.Create("fn.pushes", 1).WithName("callpushes");
        wLoop = wLoop.WithBlocks(Block.Of("body", callPushes, PushOnto(wLoop, callPushes)));
        var wrap = new Function("fn.wrap", "Wrap", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(wStart, wLoop));
        Once(await Said(Graph.Of(Node.Create("fn.wrap", 1).WithName("w")) with { Functions = SchematiqList.Create(sw, pushes, wrap) }),
             "w: In Sw's body (through Wrap, then Pushes): drawn appears twice in pair");
    }

    [Fact]
    public async Task Functions_calling_each_other_in_loops_end_and_a_thousand_pushed_passes_are_walked_without_the_stack()
    {
        // Ping and Pong call each other, each in a pushing loop beside the pair, with nothing to stop them: the run fails
        // too deep, and the walk of it, and of the graph alone, ends (each call is a function deeper).
        Function Calling(string id, string name, string other)
        {
            var start = Node.Create(Flow.List, 1).WithName("start");
            var loop = Loop("again", 1, start);
            var call = Node.Create(other, 1).WithName("call");
            var pair = Pair();
            var first = PushOnto(loop, call);
            loop = loop.WithBlocks(Block.Of("body", call, pair, first, Node.Create("list.push", 1, ("list", new NodeReference(first.Id)), ("item", new NodeReference(pair.Id)))));
            return new Function(id, name, SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(start, loop));
        }

        var mutual = Graph.Of(Node.Create("fn.ping", 1).WithName("top")) with
        {
            Functions = SchematiqList.Create(Calling("fn.ping", "Ping", "fn.pong"), Calling("fn.pong", "Pong", "fn.ping")),
        };
        var failed = await new Evaluator().Evaluate(mutual, TestContext.Current.CancellationToken);
        Assert.IsType<ErrorValue>(failed[mutual.Nodes[0].Id]);
        _ = PartAgain.Of(mutual, Registry.Default);
        _ = ModelEnd.Shown(mutual, Registry.Default, _ => null, unsure: false);

        // A thousand passes pushing a List each, and the same in a loop of a thousand passes' last: no stack overflow, and
        // the walk is quick beside the run.
        var thousandStart = Node.Create(Flow.List, 1).WithName("start");
        var thousand = Loop("again", 1000, thousandStart);
        var pair = Pair();
        thousand = thousand.WithBlocks(Block.Of("body", pair, PushOnto(thousand, pair)));
        var big = Graph.Of(thousandStart, thousand);
        var results = await new Evaluator().Evaluate(big, TestContext.Current.CancellationToken);
        Assert.Equal(1000, Assert.IsType<ListValue>(results[thousand.Id]).Items.Count);
        Assert.Contains(results[pair.Block("items")!.Nodes[1].Id].Warnings, w => w.Code == PartAgain.Code);
        var shown = ModelEnd.Shown(big, Registry.Default, results.GetValueOrDefault, passes: _ => 1000);
        Assert.Contains(pair.Id, shown.Keys);
    }
}
