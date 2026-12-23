using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A warning raised to travel (<see cref="Notice.RaisedAt"/>, C24) goes on with everything made from what carries it,
/// through a selection too: a Fillet's or a Chamfer's shape reaches it only through the selection of its edges, and what
/// the shape carried was once lost there (found by the early edits, 2 December 2026).
/// </summary>
public sealed class TravelTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly NodeId Above = new("above2test");

    // A box whose value carries a warning raised to travel at a node above it, as a grave one or a model edge's would be.
    private static async Task<Node> Warned(bool grave)
    {
        var box = Node("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
        var part = (PartValue)(await new Evaluator().Evaluate(Graph.Of(box), Token))[box.Id];
        var travelling = new Notice("swarf.test-travelling", "Raised above, to travel.") { RaisedAt = Above, Grave = grave };
        return Node("op.move", ("shape", new Literal(part with { Warnings = [travelling] })), ("by", Vector(0, 0, 0))).Named("moved");
    }

    private static void CarriesOnce(Value value, string what)
    {
        Assert.False(value is ErrorValue, $"{what}: {value}");
        var carried = value.Warnings.Where(w => w.RaisedAt == Above).ToList();
        Assert.True(carried.Count == 1, $"{what} carries {carried.Count}: {string.Join(" | ", value.Warnings.Select(w => w.Message))}");
        Assert.Equal("Raised above, to travel.", carried[0].Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_travelling_warning_goes_on_through_a_fillets_selection_and_a_chamfers(bool grave)
    {
        var moved = await Warned(grave);
        var round = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(moved), ".ParallelTo(Axis.Z)")), ("radius", Mm(2)));
        var chamfer = Node("op.chamfer", ("edges", Select(BuiltIn.SelectEdges, Ref(round), ".GroupBy(Axis.Z).Last()")), ("length", Mm(0.5)));
        var results = await new Evaluator().Evaluate(Graph.Of(moved, round, chamfer), Token);
        CarriesOnce(results[moved.Id], "the Move");
        CarriesOnce(results[round.Id], "the Fillet");
        CarriesOnce(results[chamfer.Id], "the Chamfer");
        Assert.Equal(grave, results[chamfer.Id].Warnings.Single(w => w.RaisedAt == Above).Grave);
    }

    [Fact]
    public async Task It_goes_on_through_a_selector_node_a_selection_with_no_rule_and_a_selection_of_faces_of_faces()
    {
        var moved = await Warned(grave: true);
        // A selector node: the selection, named, and the Fillet given it.
        var picked = Selecting(BuiltIn.SelectEdges, Ref(moved), ".ParallelTo(Axis.Z)");
        var fromNode = Node("op.fillet", ("edges", Ref(picked)), ("radius", Mm(2)));
        // No rule chosen yet (D7): the shape handed on unchanged, still carrying what it carried.
        var unchosen = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(moved), null)), ("radius", Mm(2)));
        var results = await new Evaluator().Evaluate(Graph.Of(moved, picked, fromNode, unchosen), Token);
        CarriesOnce(results[picked.Id], "the selector node");
        CarriesOnce(results[fromNode.Id], "the Fillet of the selector node");
        CarriesOnce(results[unchosen.Id], "the Fillet with no rule");
    }

    [Fact]
    public async Task A_selection_of_a_shape_carrying_nothing_says_nothing_new()
    {
        var box = Node("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
        var round = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(box), ".ParallelTo(Axis.Z)")), ("radius", Mm(2)));
        var results = await new Evaluator().Evaluate(Graph.Of(box, round), Token);
        Assert.DoesNotContain(results[round.Id].Warnings, w => w.RaisedAt is not null);
    }

    // ----- A changed selection travels (C14, C24, 2 December 2026)

    // The upright edges of a 30 × 20 × 10 box: four now. Remembered as the left pair alone, so each run says they changed.
    private const string Uprights = ".ParallelTo(Axis.Z)";

    private static Expectation LeftPair() => Expected(new Kerf.Modeling.Box(30, 20, 10), Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(Axis.X).First()"))!;

    private static string MadeFrom(string name) => $"Made from {name}, whose selection changed: check it there, and remember the selection if it's what you meant.";

    [Theory]
    [InlineData("round")]
    [InlineData(null)]
    public async Task A_changed_selection_is_said_on_every_step_made_from_its_step_as_made_from_it(string? name)
    {
        var box = Box(30, 20, 10);
        var round = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(box), Uprights, LeftPair())), ("radius", Mm(2)));
        round = name is null ? round : round.Named(name);
        var chamfer = Node("op.chamfer", ("edges", Select(BuiltIn.SelectEdges, Ref(round), ".GroupBy(Axis.Z).Last()")), ("length", Mm(0.5)));
        var moved = Node("op.move", ("shape", Ref(chamfer)), ("by", Vector(5, 0, 0)));
        var list = Node("value.list").WithBlocks(Block.Of("items", Node("op.move", ("shape", Ref(moved)), ("by", Vector(0, 0, 50)))));
        var graph = await Filled(Graph.Of(box, round, chamfer, moved, list));
        var results = await new Evaluator().Evaluate(graph, Token);

        // Said where it changed, in the selector's words, raised there.
        var own = Assert.Single(results[round.Id].Warnings, w => w.Code == BuiltIn.SelectionChanged);
        Assert.Equal(round.Id, own.RaisedAt);
        Assert.StartsWith("Edges: This selector now selects 4 edges instead of 2", own.Message, StringComparison.Ordinal);
        Assert.False(own.IsCarried);

        // Each step made from it carries it once, saying where it came from and what clears it, never as its own fault.
        foreach (var node in new[] { chamfer, moved, list })
        {
            var value = results[node.Id];
            var carried = Assert.Single(value.Warnings, w => w.RaisedAt == round.Id);
            Assert.True(carried.IsCarried);
            Assert.Equal(MadeFrom(name ?? "node 2"), carried.Message);
            Assert.Equal(BuiltIn.MadeFromChangedSelection, carried.Code);
            Assert.Equal(BuiltIn.SelectionChanged, carried.OwnCode);
            Assert.Contains("Remember this selection there", carried.Try, StringComparison.Ordinal);
            Assert.Empty(carried.Where);
            Assert.Equal(own.Own, carried.Own);
            Assert.DoesNotContain(value.Warnings, w => w.Code == BuiltIn.SelectionChanged && !w.IsCarried);
        }
    }

    [Fact]
    public async Task A_selection_as_it_was_made_raises_nothing()
    {
        var box = Box(30, 20, 10);
        var round = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(box), Uprights)), ("radius", Mm(2))).Named("round");
        var moved = Node("op.move", ("shape", Ref(round)), ("by", Vector(5, 0, 0)));
        var graph = await Filled(Graph.Of(box, round, moved));
        var results = await new Evaluator().Evaluate(graph, Token);
        Assert.Empty(results[round.Id].Warnings);
        Assert.Empty(results[moved.Id].Warnings);
    }

    [Fact]
    public async Task In_a_loop_a_changed_selection_said_at_a_pass_is_carried_once()
    {
        // Each pass rounds one end's uprights of the running result, the pass made from the last, and each pass remembers
        // its own (C14): both as the right pair. Pass 1 takes the left, so it changed; pass 2 takes the right, as it
        // remembered, and is made from pass 1's result, which carries it. The loop, and what is made from it, say it once.
        var box = Box(30, 20, 10).Named("plate");
        var loop = Node("flow.repeat", ("from", Ref(box)), ("count", Plain(2))).Named("rounded");
        var take = Call("math.subtract", ("a", Plain(0)), ("b", new LoopVariable(loop.Id)));
        var steps = SelectorSteps.Of([new ParallelStep(SelectorStep.Axis("Z")), GroupStep.AlongAxis(SelectorStep.Axis("X"), take)]);
        var right = Expected(new Kerf.Modeling.Box(30, 20, 10), Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(Axis.X).Last()"))!;
        var cases = CaseMap.Of([new(Ways.Pass(null, loop.Id, 0), new CaseEntry(right)), new(Ways.Pass(null, loop.Id, 1), new CaseEntry(right))]);
        var fillet = Node("op.fillet", ("edges", new Selector(Selects.Edges, Ref(loop), steps, null, cases)), ("radius", Mm(2))).Named("ends");
        loop = loop.WithBlocks(Block.Of("body", fillet));
        var after = Node("op.move", ("shape", Ref(loop)), ("by", Vector(0, 0, 0)));
        var results = await new Evaluator().Evaluate(Graph.Of(box, loop, after), Token);

        Assert.IsType<PartValue>(results[loop.Id]);
        Assert.Single(results[fillet.Id].Warnings, w => w.RaisedAt == fillet.Id); // the last pass, made from the first
        Assert.True(Assert.Single(results[loop.Id].Warnings, w => w.RaisedAt == fillet.Id).IsCarried); // the loop holds it, never at fault
        var carried = Assert.Single(results[after.Id].Warnings, w => w.RaisedAt == fillet.Id);
        Assert.Equal(MadeFrom("ends"), carried.Message);
        Assert.Equal(loop.Id.Value, carried.RaisedIn); // the pass taken out: one loop's passes raise one
    }

    // A function Round whose body rounds the uprights of its input: each call remembers its own (C14), the first, rounded,
    // as the left pair alone of a 30 × 20 × 10 box, so it changed; the second, big, as all four uprights of a 60 × 20 × 10
    // box, which it still selects.
    private static (Graph Graph, Node Body, Function Function, Node First, Node Second, Node AfterFirst, Node AfterSecond) Rounding()
    {
        var small = Box(30, 20, 10);
        var large = Box(60, 20, 10);
        var first = Graphs.Node.Create("fn.round", 1, ("shape", Ref(small))).WithName("rounded");
        var second = Graphs.Node.Create("fn.round", 1, ("shape", Ref(large))).WithName("big");
        var all = Expected(new Kerf.Modeling.Box(60, 20, 10), Selects.Edges, SelectorSteps.Parse(Uprights))!;
        var selector = new Selector(Selects.Edges, new Input("shape"), SelectorSteps.Parse(Uprights), null,
            CaseMap.Of([new(first.Id.Value, new CaseEntry(LeftPair())), new(second.Id.Value, new CaseEntry(all))]));
        var body = Node("op.fillet", ("edges", selector), ("radius", Mm(2)));
        var function = new Function("fn.round", "Round", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(body));
        var afterFirst = Node("op.move", ("shape", Ref(first)), ("by", Vector(0, 0, 0)));
        var afterSecond = Node("op.move", ("shape", Ref(second)), ("by", Vector(0, 0, 0)));
        var graph = Graph.Of(small, large, first, second, afterFirst, afterSecond) with { Functions = SchematiqList.Create(function) };
        return (graph, body, function, first, second, afterFirst, afterSecond);
    }

    [Fact]
    public async Task Each_call_is_checked_against_its_own_case_and_its_carriers_name_the_call()
    {
        // The first call's fillet really changed for its own input, so what is made from the call says so, naming the call;
        // the second selects what it remembered for its own, and says nothing (C14: no reference case).
        var (graph, body, _, first, second, afterFirst, afterSecond) = Rounding();
        var results = await new Evaluator().Evaluate(graph, Token);
        foreach (var node in new[] { first, afterFirst })
        {
            var carried = Assert.Single(results[node.Id].Warnings, w => w.RaisedAt == body.Id);
            Assert.True(carried.IsCarried);
            Assert.Equal(MadeFrom("a Fillet in Round, as rounded calls it"), carried.Message);
            Assert.Equal(first.Id.Value, carried.RaisedIn);
        }

        foreach (var node in new[] { second, afterSecond })
        {
            Assert.IsType<PartValue>(results[node.Id]);
            Assert.DoesNotContain(results[node.Id].Warnings, w => w.RaisedAt is not null);
        }

        // The second's changed too, for its own input: each carried apart, each naming its call.
        var (g2, b2, f2, _, s2, _, as2) = Rounding();
        var wrong = ((Selector)b2.Arguments["edges"]) is var sel ? sel with { Cases = sel.Cases.With(s2.Id.Value, new CaseEntry(LeftPair())) } : null!;
        f2 = f2 with { Body = SchematiqList.Create(b2.WithArgument("edges", wrong)) };
        g2 = g2 with { Functions = SchematiqList.Create(f2) };
        var both = await new Evaluator().Evaluate(g2, Token);
        Assert.Equal(MadeFrom("a Fillet in Round, as big calls it"), Assert.Single(both[as2.Id].Warnings, w => w.RaisedAt == b2.Id).Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_bodys_preview_checks_and_raises_for_the_case_it_previews(bool first)
    {
        // The store previews a body with the call chosen, the first or the defaults (C8): each preview checks against, and
        // raises from, the case it previews (C14). The first call's fillet changed; the second's didn't.
        var (graph, body, function, rounded, big, _, _) = Rounding();
        var moved = Node("op.move", ("shape", Ref(body)), ("by", Vector(0, 0, 1)));
        function = function with { Body = SchematiqList.Create(body, moved) };
        graph = graph with { Functions = SchematiqList.Create(function) };
        var evaluator = new Evaluator();
        var shapes = await evaluator.Evaluate(graph, Token);
        var given = (PartValue)shapes[graph.Nodes[first ? 0 : 1].Id];
        var results = await evaluator.Preview(graph, function, new Dictionary<string, Value>(StringComparer.Ordinal) { ["shape"] = given }, Token,
                                              way: (first ? rounded : big).Id.Value);
        if (first)
        {
            Assert.Contains(results[body.Id].Warnings, w => w.Code == BuiltIn.SelectionChanged);
            Assert.Equal(MadeFrom("a Fillet in Round, as rounded calls it"), Assert.Single(results[moved.Id].Warnings, w => w.RaisedAt == body.Id).Message);
        }
        else
        {
            Assert.Empty(results[body.Id].Warnings);
            Assert.Empty(results[moved.Id].Warnings);
        }
    }

    [Fact]
    public async Task A_changed_selection_reaches_through_a_diamond_an_if_a_group_and_a_selector_node_once_each()
    {
        // The variants of what holds or joins what is made from the changed step: two Moves of it joined (it reaches the
        // Join by both inputs), an If whose branch moves it, a Group holding a Move of it, and a selector node whose own
        // selection changed, given to a Fillet by reference.
        var box = Box(30, 20, 10);
        var round = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(box), Uprights, LeftPair())), ("radius", Mm(2))).Named("round");
        var left = Node("op.move", ("shape", Ref(round)), ("by", Vector(0, 0, 0)));
        var right = Node("op.move", ("shape", Ref(round)), ("by", Vector(5, 0, 0)));
        var joined = Node("op.join", ("target", Ref(left)), ("tool", Ref(right)));
        var test = Node("flow.if", ("condition", new Literal(new BooleanValue(true))), ("from", Ref(round)));
        test = test.WithBlocks(Block.Of("then", Node("op.move", ("shape", Ref(test)), ("by", Vector(0, 0, 1)))), Block.Of("else"));
        var group = Node("value.group").WithBlocks(Block.Of("nodes", Node("op.move", ("shape", Ref(round)), ("by", Vector(0, 9, 0))).Named("m")));
        var afterGroup = Node("op.move", ("shape", Ref(group)), ("by", Vector(0, 0, 0)));
        var picked = Selecting(BuiltIn.SelectEdges, Ref(box), Uprights, LeftPair()).Named("uprights");
        var fromPicked = Node("op.fillet", ("edges", Ref(picked)), ("radius", Mm(1)));
        var graph = await Filled(Graph.Of(box, round, left, right, joined, test, group, afterGroup, picked, fromPicked));
        var results = await new Evaluator().Evaluate(graph, Token);

        foreach (var (node, what) in new[] { (joined, "the Join"), (test, "the If"), (group, "the Group"), (afterGroup, "a Move of the Group") })
        {
            Assert.False(results[node.Id] is ErrorValue, what);
            var carried = Assert.Single(results[node.Id].Warnings, w => w.RaisedAt == round.Id);
            Assert.Equal(MadeFrom("round"), carried.Message);
        }

        Assert.False(Assert.Single(results[picked.Id].Warnings, w => w.RaisedAt == picked.Id).IsCarried);
        Assert.Equal(MadeFrom("uprights"), Assert.Single(results[fromPicked.Id].Warnings, w => w.RaisedAt == picked.Id).Message);
    }

    [Fact]
    public async Task A_step_made_from_two_changed_steps_carries_each_and_its_own_change_raised_at_itself()
    {
        var box = Box(30, 20, 10);
        var a = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(box), Uprights, LeftPair())), ("radius", Mm(2))).Named("a");
        var other = Box(30, 20, 10);
        var b = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(other), Uprights, LeftPair())), ("radius", Mm(1))).Named("b");
        var moved = Node("op.move", ("shape", Ref(b)), ("by", Vector(40, 0, 0)));
        var joined = Node("op.join", ("target", Ref(a)), ("tool", Ref(moved)));
        var own = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(joined), Uprights, LeftPair())), ("radius", Mm(0.5))).Named("c");
        var results = await new Evaluator().Evaluate(await Filled(Graph.Of(box, a, other, b, moved, joined, own)), Token);
        var said = results[own.Id].Warnings.Where(w => (w.OwnCode ?? w.Code) == BuiltIn.SelectionChanged).ToList();
        Assert.Equal(3, said.Count);
        Assert.Equal(MadeFrom("a"), said.Single(w => w.RaisedAt == a.Id).Message);
        Assert.Equal(MadeFrom("b"), said.Single(w => w.RaisedAt == b.Id).Message);
        Assert.False(said.Single(w => w.RaisedAt == own.Id).IsCarried);
    }

    [Fact]
    public async Task A_list_holding_its_own_changed_selection_says_it_once_and_never_as_made_from_itself()
    {
        // A Push whose item is a selection that changed: the Push raises it, and its list's own carrying (C24) must not add
        // "Made from" itself (the review of round 1).
        var box = Box(30, 20, 10);
        var list = Node("value.list").WithBlocks(Block.Of("items"));
        var push = Node("list.push", ("list", Ref(list)), ("item", Select(BuiltIn.SelectEdges, Ref(box), Uprights, LeftPair()))).Named("pushed");
        var after = Node("list.count", ("list", Ref(push)));
        var results = await new Evaluator().Evaluate(await Filled(Graph.Of(box, list, push, after)), Token);
        Assert.False(results[push.Id] is ErrorValue, results[push.Id].ToString());
        var said = results[push.Id].Warnings.Where(w => (w.OwnCode ?? w.Code) == BuiltIn.SelectionChanged).ToList();
        Assert.False(Assert.Single(said).IsCarried);
        Assert.Equal(push.Id, said[0].RaisedAt);
        Assert.Equal(MadeFrom("pushed"), Assert.Single(results[after.Id].Warnings, w => w.RaisedAt == push.Id).Message);
    }

    [Fact]
    public async Task Two_changed_selections_at_one_step_are_carried_as_two_each_saying_which()
    {
        // A two-lengths chamfer whose edges and first face both changed: two warnings raised there, carried as two (Notice
        // equality holds their own words), each naming its input.
        var box = Box(30, 20, 10);
        var bottom = Expected(new Kerf.Modeling.Box(30, 20, 10), Selects.Faces, SelectorSteps.Parse(".GroupBy(Axis.Z).First()"))!;
        var top = Expected(new Kerf.Modeling.Box(30, 20, 10), Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"))!;
        var chamfer = Node("op.chamfer", ("edges", Select(BuiltIn.SelectEdges, Ref(box), ".GroupBy(Axis.Z).Last()", top)), ("kind", Choice("two-lengths")),
            ("length", Mm(1)), ("second", Mm(3)), ("face", Select(BuiltIn.SelectFaces, Ref(box), ".GroupBy(Axis.Z).Last()", bottom))).Named("bevel");
        var moved = Node("op.move", ("shape", Ref(chamfer)), ("by", Vector(0, 0, 1)));
        var results = await new Evaluator().Evaluate(Graph.Of(box, chamfer, moved), Token);
        Assert.False(results[chamfer.Id] is ErrorValue, results[chamfer.Id].ToString());
        Assert.Equal(2, results[chamfer.Id].Warnings.Count(w => w.Code == BuiltIn.SelectionChanged && w.RaisedAt == chamfer.Id));
        var carried = results[moved.Id].Warnings.Where(w => w.RaisedAt == chamfer.Id).Select(w => w.Message).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(
        [
            "Made from bevel, whose selection changed (Edges): check it there, and remember the selection if it's what you meant.",
            "Made from bevel, whose selection changed (First face): check it there, and remember the selection if it's what you meant.",
        ], carried);
    }
}
