using System.Collections.Concurrent;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Every pass and every call remembers its own case and is checked against it (C14, the owner's decisions of 3 December
/// 2026): the evaluator's half, by way (<see cref="Ways"/>), and the file's.
/// </summary>
public sealed class PerCaseTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A failed assertion prints the places it compares: Written, the place itself when it has no way, must not be
    // printed inside it, or the text never ends and the test run dies of a stack overflow.
    [Fact]
    public void A_place_prints_its_node_path_and_way()
    {
        var outside = new SelectorPlace(new NodeId("n1"), "edges").ToString();
        var inside = new SelectorPlace(new NodeId("n1"), "edges", "L#2").ToString();
        Assert.Contains("n1", outside);
        Assert.Contains("edges", outside);
        Assert.Contains("L#2", inside);
        Assert.DoesNotContain("Written", inside);
    }

    // A graph evaluated, with what each selector gave told by place and way.
    private static async Task<(IReadOnlyDictionary<NodeId, Value> Results, IReadOnlyDictionary<SelectorPlace, Value> Told)> Run(Graph graph, Evaluator? evaluator = null)
    {
        var told = new ConcurrentDictionary<SelectorPlace, Value>();
        var results = await (evaluator ?? new Evaluator()).Evaluate(graph, Token, onSelection: r => told[r.Place] = r.Value);
        return (results, told);
    }

    // A Repeat of `count` passes, each rounding the top edges of the running result a little (so each pass's selection
    // differs from the last's, as a loop's are meant to), and a chamfer after it.
    private static (Graph Graph, Node Loop, Node Fillet, Node After) Rounding(double count)
    {
        var box = Box(40, 30, 20).Named("block");
        var loop = Node("flow.repeat", ("from", Ref(box)), ("count", Plain(count))).Named("again");
        var fillet = Node("op.chamfer", ("edges", Select(BuiltIn.SelectEdges, Ref(loop), ".GroupBy(Axis.Z).Last()")), ("length", Mm(0.5))).Named("eased");
        loop = loop.WithBlocks(Block.Of("body", fillet));
        var after = Node("op.move", ("shape", Ref(loop)), ("by", Vector(0, 0, 1))).Named("after");
        return (Graph.Of(box, loop, after), loop, fillet, after);
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(3, 2)]
    [InlineData(3, 1)]
    public async Task A_healthy_loop_says_nothing_at_any_pass_given_fewer_passes_too(int filledAt, int count)
    {
        // M1 of the second review: a loop whose every pass selects what it remembered for itself says nothing, at any pass,
        // cached or not; and given fewer passes, nothing either (swarf.selection-pass-not-run is gone with per-pass memory).
        var (graph, loop, fillet, after) = Rounding(filledAt);
        graph = await Filled(graph);
        Assert.Equal(filledAt, ((Selector)graph.Find(fillet.Id)!.Node.Arguments["edges"]).Cases.Count);
        graph = graph.Replace(graph.Find(loop.Id)!.Node.WithArgument("count", Plain(count)));
        foreach (var evaluator in new[] { new Evaluator(), new Evaluator { Caches = false } })
        {
            var (results, told) = await Run(graph, evaluator);
            Assert.All(new[] { loop.Id, fillet.Id, after.Id }, id => Assert.Empty(results[id].Warnings));
            Assert.All(told.Where(t => t.Key.Node == fillet.Id), t => Assert.Empty(t.Value.Warnings));
            Assert.Equal(count, told.Keys.Count(k => k.Node == fillet.Id && k.Way is not null));
        }
    }

    [Fact]
    public async Task A_pass_the_loop_gains_is_owed_never_compared_with_another_pass()
    {
        // One more pass, the commonest edit a loop has: the new pass remembers nothing yet (the store fills it), and is never
        // compared with another pass's selection, which differs by design.
        var (graph, loop, fillet, _) = Rounding(2);
        graph = await Filled(graph);
        graph = graph.Replace(graph.Find(loop.Id)!.Node.WithArgument("count", Plain(3)));
        var (_, told) = await Run(graph);
        Assert.Empty(told[new SelectorPlace(fillet.Id, "edges", Ways.Pass(null, loop.Id, 1))].Warnings);
        Assert.Equal(BuiltIn.NotRemembered, Assert.Single(told[new SelectorPlace(fillet.Id, "edges", Ways.Pass(null, loop.Id, 2))].Warnings).Code);
    }

    [Fact]
    public async Task A_pass_whose_own_selection_changed_says_so_there_and_what_follows_carries_it_once()
    {
        var (graph, loop, fillet, after) = Rounding(3);
        graph = await Filled(graph);
        // Pass 2 remembered as pass 1 selected: it changed there, and only there.
        var selector = (Selector)graph.Find(fillet.Id)!.Node.Arguments["edges"];
        var wrong = selector.WithCases(selector.Cases.With(Ways.Pass(null, loop.Id, 1), selector.Cases[Ways.Pass(null, loop.Id, 0)]!));
        graph = graph.Replace(graph.Find(fillet.Id)!.Node.WithArgument("edges", wrong));
        var (results, told) = await Run(graph);
        Assert.Empty(told[new SelectorPlace(fillet.Id, "edges", Ways.Pass(null, loop.Id, 0))].Warnings);
        Assert.Contains(told[new SelectorPlace(fillet.Id, "edges", Ways.Pass(null, loop.Id, 1))].Warnings, w => w.Code == BuiltIn.SelectionChanged);
        // Pass 3 selects what it remembered, though it is made from pass 2's result, whose change it carries.
        Assert.DoesNotContain(told[new SelectorPlace(fillet.Id, "edges", Ways.Pass(null, loop.Id, 2))].Warnings, w => w.Code == BuiltIn.SelectionChanged);
        var carried = Assert.Single(results[after.Id].Warnings);
        Assert.Equal(BuiltIn.MadeFromChangedSelection, carried.Code);
        Assert.Equal(loop.Id.Value, carried.RaisedIn);
    }

    // Round(shape) rounds its input's uprights; called in a Repeat of three passes, each pass's box a little longer.
    private static (Graph Graph, Node Loop, Node Call, Node Body, Function Function) RoundInARepeat()
    {
        var body = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, new Input("shape"), ".ParallelTo(Axis.Z)")), ("radius", Mm(1))).Named("rounded");
        var function = new Function("fn.round", "Round", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(body));
        var loop = Node("flow.repeat", ("count", Plain(3))).Named("again");
        var length = Call("math.add", ("a", Mm(30)), ("b", Call("math.multiply", ("a", Mm(10)), ("b", new LoopVariable(loop.Id)))));
        var box = Node("part.box", ("length", length), ("width", Mm(20)), ("height", Mm(10))).Named("piece");
        var call = Graphs.Node.Create("fn.round", 1, ("shape", Ref(box))).Named("round");
        loop = loop.WithBlocks(Block.Of("body", box, call));
        var after = Node("op.move", ("shape", Ref(loop)), ("by", Vector(0, 0, 1))).Named("after");
        return (Graph.Of(loop, after) with { Functions = SchematiqList.Create(function) }, loop, call, body, function);
    }

    [Fact]
    public async Task Round_called_in_a_Repeat_remembers_and_checks_each_pass_of_the_call_as_its_own()
    {
        // M2 of the second review: a call in a loop is a call in each pass, each with its own case (again#n/round).
        var (graph, loop, call, body, _) = RoundInARepeat();
        graph = await Filled(graph);
        var cases = ((Selector)graph.Function("fn.round")!.Body[0].Arguments["edges"]).Cases;
        Assert.Equal(new[] { 0, 1, 2 }.Select(p => $"{Ways.Pass(null, loop.Id, p)}/{call.Id.Value}"), cases.Ways);
        Assert.NotEqual(cases.Entries.First().Value.Expect, cases.Entries.Last().Value.Expect); // a box a pass longer each time
        var (results, told) = await Run(graph);
        Assert.All(results.Values, v => Assert.DoesNotContain(v.Warnings, w => w.Code is BuiltIn.SelectionChanged or BuiltIn.NotRemembered));

        // The last pass's call remembered as the left pair alone: said there, and carried out of the call and the loop (whose
        // result is its last pass's) once, naming the call; pass 2's, its own, says nothing. (Another pass's four uprights would not warn: a box made longer keeps its uprights, D6.)
        var selector = (Selector)graph.Function("fn.round")!.Body[0].Arguments["edges"];
        var second = $"{Ways.Pass(null, loop.Id, 2)}/{call.Id.Value}";
        var left = Expected(new Kerf.Modeling.Box(50, 20, 10), BuiltIn.SelectEdges, ".ParallelTo(Axis.Z).GroupBy(Axis.X).First()")!;
        var wrong = selector.WithCases(selector.Cases.With(second, new CaseEntry(left)));
        graph = graph with { Functions = SchematiqList.Create(graph.Function("fn.round")! with { Body = SchematiqList.Create(body.WithArgument("edges", wrong)) }) };
        (results, told) = await Run(graph);
        Assert.Contains(told[new SelectorPlace(body.Id, "edges", second)].Warnings, w => w.Code == BuiltIn.SelectionChanged);
        Assert.DoesNotContain(told[new SelectorPlace(body.Id, "edges", $"{Ways.Pass(null, loop.Id, 1)}/{call.Id.Value}")].Warnings, w => w.Code == BuiltIn.SelectionChanged);
        var carried = Assert.Single(results[graph.Named("after")!.Id].Warnings, w => w.Code == BuiltIn.MadeFromChangedSelection);
        Assert.Contains("as round calls it", carried.Message, StringComparison.Ordinal);
        Assert.Equal($"{loop.Id.Value}/{call.Id.Value}", carried.RaisedIn);
    }

    [Fact]
    public async Task Nested_calls_have_a_way_each_and_two_calls_carry_two()
    {
        // Outer(shape) calls Inner(shape), whose body rounds the uprights; Outer called twice, each with its own box.
        var inner = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, new Input("shape"), ".ParallelTo(Axis.Z)")), ("radius", Mm(1))).Named("rounded");
        var innerFn = new Function("fn.inner", "Inner", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(inner));
        var nested = Graphs.Node.Create("fn.inner", 1, ("shape", new Input("shape"))).Named("in");
        var outerFn = new Function("fn.outer", "Outer", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(nested));
        var a = Box(30, 20, 10).Named("a");
        var b = Box(60, 20, 10).Named("b");
        var first = Graphs.Node.Create("fn.outer", 1, ("shape", Ref(a))).Named("one");
        var second = Graphs.Node.Create("fn.outer", 1, ("shape", Ref(b))).Named("two");
        var join = Node("op.join", ("target", Ref(first)), ("tool", Ref(second))).Named("both");
        var graph = Graph.Of(a, b, first, second, join) with { Functions = SchematiqList.Create(innerFn, outerFn) };
        graph = await Filled(graph);
        var cases = ((Selector)graph.Function("fn.inner")!.Body[0].Arguments["edges"]).Cases;
        Assert.Equal(new[] { $"{first.Id.Value}/{nested.Id.Value}", $"{second.Id.Value}/{nested.Id.Value}" }.Order(CaseMap.WayOrder.Instance), cases.Ways);

        // Both calls' cases remembered as the left pair alone: two warnings carried to the join, one a call.
        var left = Expected(new Kerf.Modeling.Box(30, 20, 10), BuiltIn.SelectEdges, ".ParallelTo(Axis.Z).GroupBy(Axis.X).First()")!;
        var swapped = CaseMap.Of(cases.Ways.Select(w => new KeyValuePair<string, CaseEntry>(w, new CaseEntry(left))));
        var selector = (Selector)graph.Function("fn.inner")!.Body[0].Arguments["edges"];
        graph = graph with { Functions = SchematiqList.Create(innerFn with { Body = SchematiqList.Create(inner.WithArgument("edges", selector.WithCases(swapped))) }, outerFn) };
        var (results, _) = await Run(graph);
        Assert.Equal(2, results[join.Id].Warnings.Count(w => w.Code == BuiltIn.MadeFromChangedSelection));
    }

    [Fact]
    public async Task A_loop_in_a_body_called_twice_and_an_Until_each_pass_of_each_call_its_own()
    {
        // The variant sweep: a Repeat inside a function's body, the function called twice (each call's passes apart), and
        // an Until in the graph, whose passes only its run knows.
        var inner = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, new Input("shape"), ".ParallelTo(Axis.Z)")), ("radius", Mm(1))).Named("rounded");
        var loop = Node("flow.repeat", ("count", Plain(2))).Named("twice").WithBlocks(Block.Of("body", inner));
        var function = new Function("fn.twice", "Twice", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(loop));
        var a = Box(30, 20, 10).Named("a");
        var first = Graphs.Node.Create("fn.twice", 1, ("shape", Ref(a))).Named("one");
        var second = Graphs.Node.Create("fn.twice", 1, ("shape", Ref(a))).Named("two");
        var until = Node(Flow.Until, ("limit", Plain(10))).Named("until");
        var u = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(a), ".ParallelTo(Axis.Z)")), ("radius", Mm(1))).Named("u");
        var done = Node("value.boolean", ("value", Expression(new LoopVariable(until.Id), ">=", Plain(2)))).Named("done");
        until = until.WithBlocks(Block.Of("body", u), Block.Of("condition", done));
        var graph = await Filled(Graph.Of(a, first, second, until) with { Functions = SchematiqList.Create(function) });
        var cases = ((Selector)graph.Function("fn.twice")!.Body[0].Blocks[0].Nodes[0].Arguments["edges"]).Cases;
        Assert.Equal(4, cases.Count);
        Assert.Contains($"{first.Id.Value}/{loop.Id.Value}#1", cases.Ways);
        Assert.Contains($"{second.Id.Value}/{loop.Id.Value}#0", cases.Ways);
        var untilCases = ((Selector)graph.Find(u.Id)!.Node.Arguments["edges"]).Cases;
        Assert.True(untilCases.Count >= 3, $"{untilCases.Count}"); // as many as its run made, which only the run knows
        Assert.All(untilCases.Ways, w => Assert.Equal(until.Id, Ways.AsPass(w)!.Value.Loop));
        var (results, _) = await Run(graph);
        Assert.All(results.Values, v => Assert.DoesNotContain(v.Warnings, w => w.Code is BuiltIn.SelectionChanged or BuiltIn.NotRemembered));
        Assert.Equal(GraphFile.Write(graph), GraphFile.Write(GraphFile.Read(GraphFile.Write(graph))));
    }

    [Fact]
    public async Task Recursion_ten_deep_has_ten_ways_and_no_more()
    {
        // M4: only the ways a run reaches exist; a function calling itself to depth 10 reaches ten.
        var tower = TowerOf(10, out var body);
        var graph = await Filled(tower);
        var cases = ((Selector)graph.Function("fn.tower")!.Body.First(n => n.Id == body.Id).Arguments["edges"]).Cases;
        Assert.Equal(11, cases.Count); // the call, and each of ten levels below it
        Assert.All(cases.Ways, w => Assert.Null(Ways.Problem(graph, w, body.Id)));
    }

    /// <summary>Tower(n): a box rounded, and, while n is above 0, Tower(n − 1) on top of it, joined; called once with n.</summary>
    internal static Graph TowerOf(int depth, out Node rounded)
    {
        var box = Node("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(5))).Named("level");
        rounded = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(box), ".ParallelTo(Axis.Z)")), ("radius", Mm(1))).Named("rounded");
        var less = Call("math.subtract", ("a", new Input("n")), ("b", Plain(1)));
        var again = Graphs.Node.Create("fn.tower", 1, ("n", less)).Named("again");
        var up = Node("op.move", ("shape", Ref(again)), ("by", Vector(0, 0, 5))).Named("up");
        var joined = Node("op.join", ("target", Ref(rounded)), ("tool", Ref(up))).Named("joined");
        var more = Node(Flow.If, ("condition", Expression(new Input("n"), ">", Plain(0))), ("from", Ref(rounded))).Named("more")
            .WithBlocks(Block.Of("then", again, up, joined), Block.Of("else"));
        var function = new Function("fn.tower", "Tower", SchematiqList.Create(new FunctionInput("n", ValueKind.Number, Dimension.None)), SchematiqList.Create(box, rounded, more));
        var call = Graphs.Node.Create("fn.tower", 1, ("n", Plain(depth))).Named("tower");
        return Graph.Of(call) with { Functions = SchematiqList.Create(function) };
    }

    /// <summary>A Repeat of <paramref name="passes"/>, each pass selecting the uprights of one block and rounding it, every
    /// pass remembering the left pair alone, so each says its selection changed; and a step made from the loop.</summary>
    internal static (Graph Graph, Node Loop, Node Picked, Node After) Passes(int passes)
    {
        var block = Box(40, 30, 20).Named("block");
        var loop = Node("flow.repeat", ("count", Plain(passes))).Named("again");
        var picked = Selecting(BuiltIn.SelectEdges, Ref(block), ".ParallelTo(Axis.Z)").Named("uprights");
        var rounded = Node("op.fillet", ("edges", Ref(picked)), ("radius", Mm(1))).Named("rounded");
        loop = loop.WithBlocks(Block.Of("body", picked, rounded));
        var left = Expected(new Kerf.Modeling.Box(40, 30, 20), BuiltIn.SelectEdges, ".ParallelTo(Axis.Z).GroupBy(Axis.X).First()")!;
        var cases = CaseMap.Of(Enumerable.Range(0, passes).Select(p => new KeyValuePair<string, CaseEntry>(Ways.Pass(null, loop.Id, p), new CaseEntry(left))));
        var selector = ((Selector)picked.Arguments["select"]).WithCases(cases);
        loop = loop.WithBlocks(Block.Of("body", picked.WithArgument("select", selector), rounded));
        var after = Node("op.move", ("shape", Ref(loop)), ("by", Vector(0, 0, 1))).Named("after");
        return (Graph.Of(block, loop, after), loop, picked, after);
    }

    [Fact]
    public async Task A_thousand_passes_carry_one_notice_not_a_thousand()
    {
        // The second review's cost: carried notices are keyed by where and in which instance (passes taken out), so a loop
        // whose every pass changed carries one.
        var (graph, loop, picked, after) = Passes(1000);
        var (results, told) = await Run(graph);
        Assert.Equal(1000, told.Keys.Count(k => k.Node == picked.Id && k.Way is not null));
        Assert.Single(results[after.Id].Warnings, w => w.Code == BuiltIn.MadeFromChangedSelection);
        Assert.Single(results[loop.Id].Warnings, w => w.Code == BuiltIn.MadeFromChangedSelection);
    }

    [Fact]
    public void Ways_are_ordered_a_pass_by_its_number()
    {
        var order = CaseMap.WayOrder.Instance;
        Assert.True(order.Compare("a#9", "a#10") < 0);
        Assert.True(order.Compare("a#2/c", "a#10/c") < 0);
        Assert.True(order.Compare("a#2", "a#2/c") < 0);
        Assert.Equal(["a#0", "a#2", "a#10"], CaseMap.Of([new("a#10", new CaseEntry(Exp())), new("a#0", new CaseEntry(Exp())), new("a#2", new CaseEntry(Exp()))]).Ways);
    }

    private static Expectation Exp() => Expected(new Kerf.Modeling.Box(10, 10, 10), BuiltIn.SelectEdges, ".ParallelTo(Axis.Z)")!;

    [Fact]
    public void Two_selectors_keeping_one_case_map_compare_without_walking_it()
    {
        var map = CaseMap.Of(Enumerable.Range(0, 2000).Select(p => new KeyValuePair<string, CaseEntry>($"a#{p}", new CaseEntry(Exp()))));
        var a = new Selector(Selects.Edges, Plain(1), SelectorSteps.All, null, map);
        var b = a.Following(x => x);
        Assert.Equal(a, b);
        Assert.Same(a.Cases, b.Cases);
        Assert.NotEqual(a, a.WithCases(map.Without(w => w == "a#7")));
    }

    // ----- The C# export's header (design section 6, the code review's SHOULD 5)

    [Fact]
    public async Task The_export_says_plainly_what_it_doesnt_check()
    {
        const string inside = "It doesn't check what a selector in a function or a loop selects against what Swarf remembers for each call and";
        // Round called twice: inside a function, said.
        var body = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, new Input("shape"), ".ParallelTo(Axis.Z)")), ("radius", Mm(1)));
        var function = new Function("fn.round", "Round", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(body));
        var a = Box(30, 20, 10);
        var round = Graph.Of(a, Graphs.Node.Create("fn.round", 1, ("shape", Ref(a))), Graphs.Node.Create("fn.round", 1, ("shape", Ref(a)))) with { Functions = SchematiqList.Create(function) };
        Assert.Contains(inside, Export.CSharpExport.Export(await Filled(round)), StringComparison.Ordinal);
        // A Repeat holding a fillet: inside a loop, said.
        var (looped, _, _, _) = Rounding(3);
        Assert.Contains(inside, Export.CSharpExport.Export(await Filled(looped)), StringComparison.Ordinal);
        // Neither, every selection remembered: not said, and it checks them.
        var plate = Box(30, 20, 10);
        var flat = await Filled(Graph.Of(plate, Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(plate), ".ParallelTo(Axis.Z)")), ("radius", Mm(1)))));
        var code = Export.CSharpExport.Export(flat);
        Assert.DoesNotContain(inside, code, StringComparison.Ordinal);
        Assert.Contains("It checks that each selection still selects what it did when it was made", code, StringComparison.Ordinal);
        // A selection outside every block remembering nothing: said, whether or not others are checked.
        var unremembered = Graph.Of(plate, Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(plate), ".ParallelTo(Axis.Z)")), ("radius", Mm(1))));
        Assert.Contains("None of its selections remembers what it selected when it was made", Export.CSharpExport.Export(unremembered), StringComparison.Ordinal);
        var mixed = flat with { Nodes = flat.Nodes.Push(Node("op.chamfer", ("edges", Select(BuiltIn.SelectEdges, Ref(plate), ".GroupBy(Axis.Z).Last()")), ("length", Mm(0.5)))) };
        Assert.Contains("Some of its selections remember nothing in Swarf", Export.CSharpExport.Export(mixed), StringComparison.Ordinal);
    }

    // ----- The file

    private static string Written(Graph graph) => GraphFile.Write(graph);

    [Fact]
    public async Task Cases_round_trip_through_the_file_in_pass_order_with_the_note()
    {
        var (graph, loop, fillet, _) = RoundInARepeat() is var r ? (r.Graph, r.Loop, r.Body, r.Call) : default;
        graph = await Filled(graph);
        var selector = (Selector)graph.Function("fn.round")!.Body[0].Arguments["edges"];
        var made = selector.WithCases(selector.Cases.With(selector.Cases.Ways.First(), selector.Cases.Entries.First().Value with { AsMade = true }));
        graph = graph with { Functions = SchematiqList.Create(graph.Function("fn.round")! with { Body = SchematiqList.Create(fillet.WithArgument("edges", made)) }) };
        var text = Written(graph);
        Assert.Contains("\"cases\": {", text, StringComparison.Ordinal);
        Assert.Contains("\"as-made\": true", text, StringComparison.Ordinal);
        var back = GraphFile.Read(text);
        Assert.Equal(made.Cases, ((Selector)back.Function("fn.round")!.Body[0].Arguments["edges"]).Cases);
        Assert.Equal(text, Written(back));
        Assert.Contains($"\"{loop.Id.Value}#0/", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_file_refuses_what_would_hide_a_change_of_meaning_and_never_drops_a_case()
    {
        // M8 of the second review: refused, never dropped or filled again.
        var (graph, loop, call, body, _) = RoundInARepeat();
        graph = await Filled(graph);
        var selector = (Selector)graph.Function("fn.round")!.Body[0].Arguments["edges"];
        string With(Selector s) => Written(graph with { Functions = SchematiqList.Create(graph.Function("fn.round")! with { Body = SchematiqList.Create(body.WithArgument("edges", s)) }) });
        var good = With(selector);

        // An expect inside a function's body (draft 34's reference case, which meant another thing).
        var expect = good.Replace("\"expect\": \"unset\"", "\"expect\": " + System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonDocument.Parse(good).RootElement
            .GetProperty("functions")[0].GetProperty("nodes")[0].GetProperty("arguments").GetProperty("edges").GetProperty("cases").EnumerateObject().First().Value), StringComparison.Ordinal);
        Assert.Contains("\"expect\" is only for one outside them", Assert.Throws<GraphFileException>(() => GraphFile.Read(expect)).Message, StringComparison.Ordinal);

        // A way that doesn't lead where the selector is written: refused, naming it.
        var stray = good.Replace($"\"{loop.Id.Value}#0/{call.Id.Value}\"", $"\"{loop.Id.Value}#0/nosuchcall\"", StringComparison.Ordinal);
        Assert.Contains("nosuchcall", Assert.Throws<GraphFileException>(() => GraphFile.Read(stray)).Message, StringComparison.Ordinal);

        // A case checked as expect is: a count of nothing.
        var nothing = good.Replace("\"count\": 4", "\"count\": 0", StringComparison.Ordinal);
        Assert.Contains("its count must be 1 or more", Assert.Throws<GraphFileException>(() => GraphFile.Read(nothing)).Message, StringComparison.Ordinal);

        // A way given twice, and "pass", gone.
        Assert.Throws<GraphFileException>(() => GraphFile.Read(good.Replace("\"count\": 4,", "\"count\": 4, \"pass\": 1,", StringComparison.Ordinal)));

        // Cases outside every loop and function.
        var outside = new Selector(Selects.Edges, Ref(Box(1, 1, 1)), SelectorSteps.All, null, selector.Cases);
        var plain = Box(10, 10, 10);
        var flat = Graph.Of(plain, Node("op.fillet", ("edges", new Selector(Selects.Edges, Ref(plain), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null, CaseMap.Of([new("x#0", new CaseEntry(Exp()))]))), ("radius", Mm(1))));
        Assert.Throws<GraphFileException>(() => Written(flat));
        _ = outside;
    }

    private static Graph Kept(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "tests", "files", "4", name);
            if (File.Exists(path))
            {
                return GraphFile.Read(File.ReadAllText(path));
            }
        }

        throw new FileNotFoundException(name);
    }

    private static Selector OnlySelector(Graph graph, string loopOperation = Flow.Repeat) =>
        graph.EveryNode().SelectMany(n => SelectorPlace.In(n).Select(f => (n, f.Selector))).Single(p => Ways.Container(graph, p.n.Id) is not null && p.Selector.Steps is not null).Selector;

    [Fact]
    public void The_kept_loop_files_hold_a_case_for_each_pass_reached_each_its_own()
    {
        // group-by-a-loops-pass: each pass takes its own pair, pass 1 the pair at −15, pass 2 the pair at +15.
        var graph = Kept("selectors/group-by-a-loops-pass.swarf");
        var cases = OnlySelector(graph).Cases;
        Assert.Equal(2, cases.Count);
        Assert.Null(OnlySelector(graph).Expect);
        var (first, second) = (cases.Entries.First().Value.Expect, cases.Entries.Last().Value.Expect);
        Assert.Equal([-15.0, -15.0], first.Elements!.Select(e => e.At[0]));
        Assert.Equal([15.0, 15.0], second.Elements!.Select(e => e.At[0]));

        // failure-in-a-loop: its second pass fails, so only the pass reached with a selection is remembered.
        var failing = Kept("problems/failure-in-a-loop.swarf");
        Assert.Equal([0], OnlySelector(failing).Cases.Ways.Select(w => Ways.AsPass(w)!.Value.Pass));
    }

    [Fact]
    public void A_draft_34_file_is_refused()
    {
        var text = GraphFile.Write(Graph.Of(Box(1, 1, 1))).Replace($"\"draft\": {GraphFile.Draft}", "\"draft\": 34", StringComparison.Ordinal);
        Assert.Contains("draft 34", Assert.Throws<GraphFileException>(() => GraphFile.Read(text)).Message, StringComparison.Ordinal);
    }
}

