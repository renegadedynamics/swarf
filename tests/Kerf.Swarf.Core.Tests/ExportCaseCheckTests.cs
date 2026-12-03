using System.Collections.Concurrent;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The exported code checks each call's and each pass's selection against the case Swarf remembers for it (C9, C14),
/// as a selection outside every block is checked against its expect: the program keeps which call and pass it is in
/// (Instance) by the ways Swarf keys cases by, and warns where Swarf warns, naming the instance. Each test runs the graph
/// in Swarf and the exported program, and holds that both say the same warnings for the same instances.
/// </summary>
public sealed class ExportCaseCheckTests
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private static readonly string[] Codes = [BuiltIn.SelectionChanged, BuiltIn.NotRemembered, BuiltIn.CasesFull];

    /// <summary>What Swarf and the exported program each say of the selections, as "code: words", the program's words
    /// naming the instance as Swarf names it; and the program's text.</summary>
    internal static async Task<(List<string> Swarf, List<string> Code, string Program)> Said(Graph graph)
    {
        var told = new ConcurrentBag<SelectorResult>();
        var results = await new Evaluator().Evaluate(graph, Token, onSelection: told.Add);
        // Every instance of every selector, each warning once: sorted, so two selectors warning alike in one pass are two.
        var swarf = told.SelectMany(r => r.Value.Warnings.Where(w => Codes.Contains(w.Code)).Select(w => Expected(graph, r.Place.Way, w))).Order(StringComparer.Ordinal).ToList();
        var program = CSharpExport.Export(graph, results: results);
        var kept = new List<IReadOnlyList<string>>();
        var words = new List<IReadOnlyList<string>>();
        var built = ExportSweep.Build([program], kept, words: words);
        Assert.False(built[0] is Exception, built[0]?.ToString() + "\n" + program);
        return (swarf, [.. words[0].Where(w => Codes.Any(c => w.StartsWith(c + ": ", StringComparison.Ordinal))).Order(StringComparer.Ordinal)], program);
    }

    // Swarf's warning as the program words it: the instance named first, where it is in one (a cases-full warning names it
    // in its own words).
    private static string Expected(Graph graph, string? way, Notice w) =>
        $"{w.Code}: " + (way is null || w.Code == BuiltIn.CasesFull ? w.Message : $"{Capital(Ways.Named(graph, way))}: {w.Message}");

    private static string Capital(string s) => char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>Swarf and the program agree, and what they say is <paramref name="count"/> warnings.</summary>
    internal static async Task<string> Agreeing(Graph graph, int count)
    {
        var (swarf, code, program) = await Said(graph);
        var said = $"Swarf: [{string.Join(" | ", swarf)}]\nCode: [{string.Join(" | ", code)}]";
        Assert.True(swarf.SequenceEqual(code), said);
        Assert.True(count == swarf.Count, $"{count} expected; {said}");
        return program;
    }

    /// <summary>The graph with every selector of a node given other cases.</summary>
    internal static Graph Recased(Graph graph, NodeId node, Func<CaseMap, CaseMap> change)
    {
        var now = graph.Find(node)!.Node;
        foreach (var (path, _) in SelectorPlace.In(now).ToList())
        {
            now = SelectorPlace.With(now, path, s => s.WithCases(change(s.Cases)));
        }

        return graph.Replace(now);
    }

    // A case unlike any these graphs select: every edge of a small cube.
    private static CaseEntry Other(bool asMade = false) => new(S.Expected(new Kerf.Modeling.Box(10, 10, 10), BuiltIn.SelectEdges, "")!, asMade);

    private static CaseMap Cases(Graph graph, NodeId node) => SelectorPlace.In(graph.Find(node)!.Node).Single().Selector.Cases;

    // ----- The variants

    private static Function Round(out Node body)
    {
        body = Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, new Input("shape"), ".ParallelTo(Axis.Z)")), ("radius", Mm(1))).Named("rounded");
        return new Function("fn.round", "Round", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(body));
    }

    // Round called on a small box and a big one.
    private static (Graph Graph, Node Body, Node Small, Node Big) RoundTwice()
    {
        var function = Round(out var body);
        var a = Box(30, 20, 10).Named("a");
        var b = Box(60, 40, 10).Named("b");
        var small = Graphs.Node.Create("fn.round", 1, ("shape", Ref(a))).Named("small");
        var big = Graphs.Node.Create("fn.round", 1, ("shape", Ref(b))).Named("big");
        return (Graph.Of(a, b, small, big) with { Functions = SchematiqList.Create(function) }, body, small, big);
    }

    [Fact]
    public async Task A_function_called_twice_is_checked_call_by_call_and_names_the_call_that_changed()
    {
        var (graph, body, small, big) = RoundTwice();
        graph = await Filled(graph);
        var program = await Agreeing(graph, 0);
        Assert.Contains($"Instance.Call(\"{small.Id.Value}\", \"small\", () => Round(", program, StringComparison.Ordinal);
        Assert.Contains("Instance.Checked(", program, StringComparison.Ordinal);
        Assert.DoesNotContain("It doesn't check", program, StringComparison.Ordinal);
        Assert.Contains("Instance (at the end) keeps which call and pass the code is in", program, StringComparison.Ordinal);

        // big's case given small's: Swarf warns for big alone, and so does the code, naming big.
        var cases = Cases(graph, body.Id);
        var changed = Recased(graph, body.Id, c => c.With(big.Id.Value, Other()));
        var (swarf, code, _) = await Said(changed);
        Assert.True(swarf.SequenceEqual(code), string.Join(" | ", swarf) + " ≠ " + string.Join(" | ", code));
        var one = Assert.Single(code);
        Assert.StartsWith($"{BuiltIn.SelectionChanged}: As big calls it: ", one, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nested_calls_are_checked_by_their_whole_way()
    {
        // Outer calls Round; the graph calls Outer twice, so Round's body has the ways outer1/inner and outer2/inner.
        var round = Round(out var body);
        var inner = Graphs.Node.Create("fn.round", 1, ("shape", new Input("shape"))).Named("inner");
        var outer = new Function("fn.outer", "Outer", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(inner));
        var a = Box(30, 20, 10).Named("a");
        var b = Box(60, 40, 10).Named("b");
        var first = Graphs.Node.Create("fn.outer", 1, ("shape", Ref(a))).Named("first");
        var second = Graphs.Node.Create("fn.outer", 1, ("shape", Ref(b))).Named("second");
        var graph = await Filled(Graph.Of(a, b, first, second) with { Functions = SchematiqList.Create(round, outer) });
        var cases = Cases(graph, body.Id);
        Assert.Equal(new[] { $"{first.Id.Value}/{inner.Id.Value}", $"{second.Id.Value}/{inner.Id.Value}" }.Order(StringComparer.Ordinal), cases.Ways.Order(StringComparer.Ordinal));
        await Agreeing(graph, 0);
        // The second call's inner case given the first's: one warning, naming both calls, innermost first.
        var changed = Recased(graph, body.Id, c => c.With($"{second.Id.Value}/{inner.Id.Value}", Other()));
        var program = await Agreeing(changed, 1);
        Assert.Contains("Instance.Call(", program, StringComparison.Ordinal);
        var (_, code, _) = await Said(changed);
        Assert.StartsWith($"{BuiltIn.SelectionChanged}: As inner calls it as second calls it: ", Assert.Single(code), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Recursion_is_checked_at_every_level()
    {
        var tower = await Filled(PerCaseTests.TowerOf(3, out var rounded));
        await Agreeing(tower, 0);
        // Every level's case forgotten: each level warns that nothing is remembered, in Swarf and the code alike.
        await Agreeing(Recased(tower, rounded.Id, _ => CaseMap.Empty), 4);
    }

    [Fact]
    public async Task A_Repeat_is_checked_pass_by_pass_and_names_the_pass_that_changed()
    {
        var (graph, loop, picked, _) = PerCaseTests.Rounding(3);
        graph = await Filled(graph);
        Assert.Equal(3, Cases(graph, picked.Id).Count);
        var program = await Agreeing(graph, 0);
        Assert.Contains($"Instance.Pass(\"{loop.Id.Value}\", \"again\", i);", program, StringComparison.Ordinal);
        // Pass 2's case unlike what it selects: one warning, naming pass 2.
        var (_, code, _) = await Said(Recased(graph, picked.Id, c => c.With(Ways.Pass(null, loop.Id, 1), Other())));
        Assert.StartsWith($"{BuiltIn.SelectionChanged}: In pass 2 of again: ", Assert.Single(code), StringComparison.Ordinal);
        await Agreeing(Recased(graph, picked.Id, c => c.With(Ways.Pass(null, loop.Id, 1), Other())), 1);
        // The last pass's case alone forgotten: it alone warns, so the code's passes are counted as Swarf's, from 0.
        var (_, last, _) = await Said(Recased(graph, picked.Id, c => c.Without(w => w == Ways.Pass(null, loop.Id, 2))));
        Assert.StartsWith($"{BuiltIn.NotRemembered}: In pass 3 of again: ", Assert.Single(last), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Flow.While)]
    [InlineData(Flow.Until)]
    public async Task While_and_Until_check_their_body_and_their_condition_by_pass(string operation)
    {
        // The running block chamfered each pass, and its top edges selected in the condition too, until pass 3.
        var block = Box(40, 30, 20).Named("block");
        var loop = Node(operation, ("limit", Plain(10)), ("from", Ref(block))).Named("again");
        var eased = Node("op.chamfer", ("edges", Select(BuiltIn.SelectEdges, Ref(loop), ".GroupBy(Axis.Z).Last()")), ("length", Mm(0.5))).Named("eased");
        var looked = Selecting(BuiltIn.SelectEdges, Ref(loop), ".GroupBy(Axis.Z).Last()").Named("looked");
        var test = Compare(new LoopVariable(loop.Id), operation == Flow.While ? "<" : "≥", Plain(operation == Flow.While ? 3 : 2)).Named("test");
        loop = loop.WithBlocks(Block.Of("condition", looked, test), Block.Of("body", eased));
        var graph = await Filled(Graph.Of(block, loop));
        // A While's condition is worked out once more than its body (the last, false), each at its own pass.
        Assert.Equal(operation == Flow.While ? 4 : 3, Cases(graph, looked.Id).Count);
        Assert.Equal(3, Cases(graph, eased.Id).Count);
        await Agreeing(graph, 0);
        // Every case of both forgotten: every pass of each warns, the same instances in Swarf and the code.
        var forgotten = Recased(Recased(graph, looked.Id, _ => CaseMap.Empty), eased.Id, _ => CaseMap.Empty);
        await Agreeing(forgotten, operation == Flow.While ? 7 : 6);
        // The condition's last pass alone forgotten: only it warns.
        var last = Ways.Pass(null, loop.Id, operation == Flow.While ? 3 : 2);
        var (_, code, _) = await Said(Recased(graph, looked.Id, c => c.Without(w => w == last)));
        Assert.StartsWith($"{BuiltIn.NotRemembered}: In pass {(operation == Flow.While ? 4 : 3)} of again: ", Assert.Single(code), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_loop_in_a_function_called_twice_and_a_call_in_a_loop_have_their_own_cases()
    {
        // A Repeat in Round's body, Round called twice.
        var loop = Node(Flow.Repeat, ("count", Plain(2)), ("from", new Input("shape"))).Named("again");
        var eased = Node("op.chamfer", ("edges", Select(BuiltIn.SelectEdges, Ref(loop), ".GroupBy(Axis.Z).Last()")), ("length", Mm(0.5))).Named("eased");
        loop = loop.WithBlocks(Block.Of("body", eased));
        var function = new Function("fn.ease", "Ease", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(loop));
        var a = Box(30, 20, 10).Named("a");
        var b = Box(60, 40, 10).Named("b");
        var first = Graphs.Node.Create("fn.ease", 1, ("shape", Ref(a))).Named("first");
        var second = Graphs.Node.Create("fn.ease", 1, ("shape", Ref(b))).Named("second");
        var graph = await Filled(Graph.Of(a, b, first, second) with { Functions = SchematiqList.Create(function) });
        Assert.Equal(4, Cases(graph, eased.Id).Count);
        await Agreeing(graph, 0);
        var cases = Cases(graph, eased.Id);
        var into = $"{second.Id.Value}/{loop.Id.Value}#1";
        var changed = Recased(graph, eased.Id, c => c.With(into, Other()));
        var (_, code, _) = await Said(changed);
        Assert.StartsWith($"{BuiltIn.SelectionChanged}: In pass 2 of again as second calls it: ", Assert.Single(code), StringComparison.Ordinal);
        await Agreeing(changed, 1);

        // Ease called in a Repeat, on what the loop runs on: L#k/call.
        var easing = Node("op.chamfer", ("edges", Select(BuiltIn.SelectEdges, new Input("shape"), ".GroupBy(Axis.Z).Last()")), ("length", Mm(0.5))).Named("eased");
        var ease = new Function("fn.ease", "Ease", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(easing));
        var block = Box(40, 30, 20).Named("block");
        var outer = Node(Flow.Repeat, ("count", Plain(3)), ("from", Ref(block))).Named("again");
        var call = Graphs.Node.Create("fn.ease", 1, ("shape", Ref(outer))).Named("each");
        outer = outer.WithBlocks(Block.Of("body", call));
        var inLoop = await Filled(Graph.Of(block, outer) with { Functions = SchematiqList.Create(ease) });
        Assert.Equal(new[] { 0, 1, 2 }.Select(p => $"{outer.Id.Value}#{p}/{call.Id.Value}"), Cases(inLoop, easing.Id).Ways);
        await Agreeing(inLoop, 0);
        var (_, inCode, _) = await Said(Recased(inLoop, easing.Id, c => c.With($"{outer.Id.Value}#2/{call.Id.Value}", Other())));
        Assert.StartsWith($"{BuiltIn.SelectionChanged}: As each calls it in pass 3 of again: ", Assert.Single(inCode), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_selector_with_no_case_says_so_beside_it_and_warns_each_instance()
    {
        var (graph, body, small, big) = RoundTwice();
        var program = await Agreeing(graph, 2);
        Assert.Contains("// Swarf remembers nothing for what this selects in any call or pass, so it can't check it", program, StringComparison.Ordinal);
        // One call remembered, the other not: only the other warns.
        graph = await Filled(graph);
        await Agreeing(Recased(graph, body.Id, c => c.Without(w => w == big.Id.Value)), 1);
        _ = small;
    }

    [Fact]
    public async Task A_selection_outside_every_block_that_remembers_nothing_warns_as_Swarf_does()
    {
        var plate = Box(30, 20, 10);
        var unremembered = Graph.Of(plate, Node("op.fillet", ("edges", Select(BuiltIn.SelectEdges, Ref(plate), ".ParallelTo(Axis.Z)")), ("radius", Mm(1))));
        var program = await Agreeing(unremembered, 1);
        Assert.Contains("Instance.NothingRemembered(", program, StringComparison.Ordinal);
        Assert.Contains("// Swarf remembers nothing for what this selects, so it can't check it", program, StringComparison.Ordinal);
        Assert.DoesNotContain("None of its selections", program, StringComparison.Ordinal);
        Assert.DoesNotContain("Some of its selections", program, StringComparison.Ordinal);
        // Remembered: no Instance at all, and the program is as before.
        var flat = await Agreeing(await Filled(unremembered), 0);
        Assert.DoesNotContain("class Instance", flat, StringComparison.Ordinal);
        Assert.Contains("It checks that each selection still selects what it did when it was made", flat, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_as_made_case_is_checked_and_said_as_not_checked_yet()
    {
        var (graph, body, small, big) = RoundTwice();
        graph = await Filled(graph);
        var cases = Cases(graph, body.Id);
        var asMade = Recased(graph, body.Id, c => c.With(big.Id.Value, cases.Entries.First(e => e.Key == big.Id.Value).Value with { AsMade = true }));
        var program = await Agreeing(asMade, 0);
        Assert.Contains("One case it checks against was kept as its call or pass was made, and Swarf", program, StringComparison.Ordinal);
        Assert.Contains("as big calls it", program[..program.IndexOf("using System;", StringComparison.Ordinal)], StringComparison.Ordinal);
        Assert.Contains("// as big calls it; kept as it was made, which Swarf notes \"Not checked yet\"", program, StringComparison.Ordinal);
        // Changed, it warns all the same, as in Swarf.
        var changed = Recased(asMade, body.Id, c => c.With(big.Id.Value, Other(asMade: true)));
        await Agreeing(changed, 1);
    }

    // ----- The sweep of record: every kept model with a function or a loop

    [Fact]
    public async Task Every_kept_model_with_a_function_or_a_loop_checks_the_same_instances_as_Swarf()
    {
        // As kept, and with every case of a selector in a block forgotten, so every instance either side reaches warns:
        // the same warnings for the same instances, call by call and pass by pass, in Swarf and the exported program.
        var root = ExportSweep.Root();
        var graphs = new List<(string Name, Graph Graph, List<string> Swarf)>();
        var programs = new List<string>();
        foreach (var file in ExportSweep.KeptFiles(root).Where(f => !ExportSweep.Threaded(root, f)))
        {
            var kept = Files.GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            if (kept.Functions.Count == 0 && !kept.EveryNode().Any(n => Ways.IsLoop(n.Operation)))
            {
                continue;
            }

            var forgotten = kept;
            foreach (var node in kept.EveryNode().Where(n => Ways.Container(kept, n.Id) is not null && SelectorPlace.In(n).Any()))
            {
                forgotten = Recased(forgotten, node.Id, _ => CaseMap.Empty);
            }

            foreach (var (label, graph) in new[] { ("as kept", kept), ("forgotten", forgotten) })
            {
                var told = new ConcurrentBag<SelectorResult>();
                var results = await new Evaluator().Evaluate(graph, Token, onSelection: told.Add);
                string program;
                try
                {
                    program = CSharpExport.Export(graph, results: results);
                }
                catch (ExportException)
                {
                    continue; // refused by the export, as the sweep holds elsewhere
                }

                graphs.Add(($"{file}, {label}", graph, told.SelectMany(r => r.Value.Warnings.Where(w => Codes.Contains(w.Code)).Select(w => Expected(graph, r.Place.Way, w)))
                    .Order(StringComparer.Ordinal).ToList()));
                programs.Add(program);
            }
        }

        Assert.True(graphs.Count >= 6, $"Only {graphs.Count} kept models with a function or a loop were swept.");
        var words = new List<IReadOnlyList<string>>();
        var built = ExportSweep.Build(programs, new List<IReadOnlyList<string>>(), words: words);
        var faults = new List<string>();
        var warned = 0;
        for (var i = 0; i < graphs.Count; i++)
        {
            // A program that fails where Swarf's graph fails is the sweep's business; its warnings up to there still agree.
            var code = words[i].Where(w => Codes.Any(c => w.StartsWith(c + ": ", StringComparison.Ordinal))).Order(StringComparer.Ordinal).ToList();
            if (built[i] is InvalidProgramException notBuilt)
            {
                faults.Add($"{graphs[i].Name}: {notBuilt.Message}");
            }
            else if (!(built[i] is Exception ? code.ToHashSet(StringComparer.Ordinal).IsSubsetOf(graphs[i].Swarf) : code.SequenceEqual(graphs[i].Swarf)))
            {
                faults.Add($"{graphs[i].Name}: Swarf [{string.Join(" | ", graphs[i].Swarf)}], code [{string.Join(" | ", code)}]");
            }

            warned += code.Count;
        }

        Assert.True(faults.Count == 0, string.Join("\n", faults));
        Assert.True(warned > 0, "Nothing was forgotten in any kept model, so nothing was compared.");
    }

    // ----- Instance itself (Swarf's own code, run here as the program runs it)

    private static IReadOnlyList<Warning> Warnings(Action run)
    {
        Warned.Begin();
        run();
        return [.. Warned.Said];
    }

    private static (ShapeList<Edge> Edges, ModelShape Shape, Expectation Expect) Plate()
    {
        Kerf.Modeling.Part part = new Kerf.Modeling.Box(10, 10, 10);
        var edges = part.Edges();
        return (edges, part, Expectation.Of(edges, part));
    }

    [Fact]
    public void A_check_outside_every_call_warns_never_checks_against_another_case()
    {
        var (edges, shape, expect) = Plate();
        var cases = new Instance.Cases("edges") { ["c1"] = expect };
        // Run from outside the model's own calls: no way, so no case, however right a case would be.
        var said = Assert.Single(Warnings(() => Instance.Checked(edges, shape, cases)));
        Assert.Equal(BuiltIn.NotRemembered, said.Code);
        Assert.StartsWith("Outside the model's own calls and passes", said.Said, StringComparison.Ordinal);
        Assert.Empty(Warnings(() => Instance.Call("c1", "c", () => Instance.Checked(edges, shape, cases))));
    }

    [Fact]
    public void The_way_follows_a_body_run_on_another_thread()
    {
        // AsyncLocal: a thread started in a call's pass keeps that way (a [ThreadStatic] or ThreadLocal way would be lost
        // there, and the body checked as outside every call). A thread of its own, never a pool task a wait could run inline.
        var (edges, shape, expect) = Plate();
        var cases = new Instance.Cases("edges") { ["c1/L#0"] = expect };
        var caller = Environment.CurrentManagedThreadId;
        var (ran, count) = (caller, -1);
        Instance.Call("c1", "c", () =>
        {
            using var pass = Instance.Pass("L", "loop", 0);
            var other = new Thread(() =>
            {
                ran = Environment.CurrentManagedThreadId;
                // Warned keeps a thread's own warnings: begun here so this thread's are seen.
                Warned.Begin();
                Instance.Checked(edges, shape, cases);
                count = Warned.Said.Count;
            });
            other.Start();
            other.Join();
            return 0;
        });
        Assert.NotEqual(caller, ran);
        Assert.Equal(0, count);
        // And the way is let go after: outside again, it warns.
        Assert.Single(Warnings(() => Instance.Checked(edges, shape, cases)));
    }

    [Fact]
    public void A_selection_of_nothing_is_left_to_Swarfs_error_and_warns_nothing_here()
    {
        // Swarf says swarf.selects-nothing, an error, never these warnings (problems/model-edge-gone found it).
        var (_, shape, expect) = Plate();
        var none = new ShapeList<Edge>([]);
        var cases = new Instance.Cases("edges") { ["c1"] = expect };
        Assert.Empty(Warnings(() => Instance.Checked(none, shape, cases)));
        Assert.Empty(Warnings(() => Instance.Call("c2", "c", () => Instance.Checked(none, shape, cases))));
        Assert.Empty(Warnings(() => Instance.NothingRemembered(none, "edges")));
    }

    [Fact]
    public void An_instance_beyond_a_full_table_says_it_cant_be_checked_as_Swarf_does()
    {
        var (edges, shape, expect) = Plate();
        var cases = new Instance.Cases("edges", "L#9") { ["L#9"] = expect };
        var beyond = Assert.Single(Warnings(() => { using var p = Instance.Pass("L", "loop", 10); Instance.Checked(edges, shape, cases); }));
        Assert.Equal(BuiltIn.CasesFull, beyond.Code);
        Assert.Contains("(in pass 11 of loop)", beyond.Said, StringComparison.Ordinal);
        // Before the last kept, and missing: not remembered, as Swarf (owed, not beyond).
        var before = Assert.Single(Warnings(() => { using var p = Instance.Pass("L", "loop", 2); Instance.Checked(edges, shape, cases); }));
        Assert.Equal(BuiltIn.NotRemembered, before.Code);
        // Ordered by pass number, not text: pass 10 is after pass 9.
        Assert.True(Instance.Compare("L#10", "L#9") > 0);
        Assert.Equal(Math.Sign(CaseMap.WayOrder.Instance.Compare("a#2/b", "a#10")), Math.Sign(Instance.Compare("a#2/b", "a#10")));
    }
}
