using System.Diagnostics;
using System.Globalization;
using System.Text;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What an edit costs as a model grows: graphs of 100 to 1,600 nodes in a few shapes a maker could build, and each thing
/// an edit, an undo or a selection does timed on them, so that a cost growing faster than the model shows. Off unless
/// asked for, with <c>SWARF_COST=1</c>, as the soak is: it measures, it never judges by the clock (the guard that runs
/// always is <see cref="GraphLookupTests"/>, which counts). It writes its table to <c>SWARF_COST_OUT</c> (a folder; the
/// test's output folder if unset). <c>SWARF_COST_SIZES</c>, if set, is the sizes to build, comma-separated.
/// <para>
/// One thread, nearly: the commands run on the test's thread, and the store is given an evaluator whose every operation
/// answers at once (its run, on the thread pool, does no modelling), so evaluation's own cost is measured apart, on one
/// thread, warm, as an edit finds it.
/// </para>
/// </summary>
public sealed class EditCostTests
{
    public const string Switch = "SWARF_COST";
    public const string OutputSwitch = "SWARF_COST_OUT";
    public const string SizesSwitch = "SWARF_COST_SIZES";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // A run longer than this at one size isn't run at the next: the table says so, rather than the harness taking hours.
    private static readonly TimeSpan TooSlow = TimeSpan.FromSeconds(8);

    // ----- The shapes

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    private static Node Box(string? name = null) => N("part.box", ("length", Mm(10)), ("width", Mm(8)), ("height", Mm(4))).WithName(name);

    private static Node Move(Argument shape, int i, string? name = null) =>
        N("op.move", ("shape", shape), ("by", Literals.Vector(i % 7, i % 3, 0))).WithName(name);

    /// <summary>A shape of graph, made at a size: the graph, and the node an edit works on (a step in its middle).</summary>
    public sealed record Shape(string Name, Func<int, Graph> Make);

    public static IReadOnlyList<Shape> Shapes { get; } =
    [
        new("chain", Chain),
        new("branches", Branches),
        new("wide", Wide),
        new("deep", Deep),
        new("sketch", Sketched),
        new("function", Called),
        new("chain, a tenth suppressed", n => Suppressed(Chain(n))),
    ];

    /// <summary>A graph with every tenth node of its own list suppressed (D2, "Suppress"): an edit's cost with steps off
    /// must not grow beyond the same graph's with them on.</summary>
    private static Graph Suppressed(Graph graph) =>
        graph.Nodes.Where((_, i) => i % 10 == 5).Aggregate(graph, (g, n) => g.Replace(n with { Suppressed = true }));

    /// <summary>A long chain: a box, then steps each working on the one before.</summary>
    public static Graph Chain(int n)
    {
        var nodes = new List<Node> { Box("s0") };
        for (var i = 1; i < n; i++)
        {
            nodes.Add(Move(Ref(nodes[^1]), i, $"s{i}"));
        }

        return Graph.Of([.. nodes]);
    }

    /// <summary>A chain with a branch off every step that nothing uses: the most nodes an edit says nothing uses.</summary>
    public static Graph Branches(int n)
    {
        var main = Box("s0");
        var nodes = new List<Node> { main };
        for (var i = 1; nodes.Count < n; i++)
        {
            nodes.Add(Move(Ref(main), i, $"b{i}"));
            main = Move(Ref(main), i, $"s{i}");
            nodes.Add(main);
        }

        return Graph.Of([.. nodes]);
    }

    /// <summary>Many small independent parts, each a group of a box and a few steps on it.</summary>
    public static Graph Wide(int n)
    {
        var groups = new List<Node>();
        for (var g = 0; groups.Count * 5 < n; g++)
        {
            var box = Box($"box{g}");
            var a = Move(Ref(box), g, $"a{g}");
            var b = Move(Ref(a), g + 1, $"b{g}");
            var c = Move(Ref(b), g + 2, $"c{g}");
            groups.Add(N(Flow.Group).WithName($"part{g}").WithBlocks(Block.Of("nodes", box, a, b, c)));
        }

        return Graph.Of([.. groups]);
    }

    /// <summary>Groups nested ten deep, each holding a box, a chain of steps on it and the next group. (Not deeper: a
    /// file of groups nested sixteen deep is written, but can't be read back, its JSON nested past the reader's limit.)</summary>
    public static Graph Deep(int n)
    {
        const int depth = 10;
        var each = Math.Max(2, n / depth - 1);
        Node? inner = null;
        for (var d = depth - 1; d >= 0; d--)
        {
            var nodes = new List<Node> { Box($"box{d}") };
            for (var i = 1; i < each; i++)
            {
                nodes.Add(Move(Ref(nodes[^1]), i, $"m{d}_{i}"));
            }

            if (inner is not null)
            {
                nodes.Add(inner);
            }

            inner = N(Flow.Group).WithName($"level{d}").WithBlocks(new Block("nodes", Schematiq.Collections.SchematiqList.Create([.. nodes])));
        }

        return Graph.Of(inner!);
    }

    /// <summary>A sketch of about 200 nodes (a many-sided polygon), extruded, then steps on the solid to make up the size.</summary>
    public static Graph Sketched(int n)
    {
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Polygon(60, 40)).WithName("outline");
        var nodes = new List<Node> { sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(5))).WithName("solid") };
        var inSketch = Tree.AllNodes(Graph.Of(sketch)).Count;
        for (var i = 1; i < 4 || inSketch + nodes.Count < n; i++)
        {
            nodes.Add(Move(Ref(nodes[^1]), i, $"s{i}"));
        }

        return Graph.Of([.. nodes]);
    }

    /// <summary>A function with a large body (half the nodes), called four times one after another on a box.</summary>
    public static Graph Called(int n)
    {
        var body = new List<Node> { Move(new Input("shape"), 0, "f0") };
        for (var i = 1; i < n / 2; i++)
        {
            body.Add(Move(Ref(body[^1]), i, $"f{i}"));
        }

        var function = new Function("fn.shift", "Shift", [new FunctionInput("shape", ValueKind.Part)], Schematiq.Collections.SchematiqList.Create([.. body]));
        var nodes = new List<Node> { Box("s0") };
        for (var c = 0; c < 4; c++)
        {
            nodes.Add(N(function.Id, ("shape", Ref(nodes[^1]))).WithName($"call{c}"));
        }

        for (var i = 1; nodes.Count + body.Count < n; i++)
        {
            nodes.Add(Move(Ref(nodes[^1]), i, $"s{i}"));
        }

        return Graph.Of([.. nodes]) with { Functions = [function] };
    }

    /// <summary>The step an edit works on: the middle step of the graph's tree, in its order.</summary>
    public static Node Middle(Graph graph)
    {
        var moves = Tree.AllNodes(graph).Where(n => n.Operation == "op.move").ToList();
        return moves[moves.Count / 2];
    }

    // ----- Measuring

    // The median time of a piece of work, in milliseconds: run once, and again while that is quick, for a steady figure.
    private static double Time(Func<object?> work)
    {
        var times = new List<double>();
        var all = Stopwatch.StartNew();
        do
        {
            var clock = Stopwatch.StartNew();
            GC.KeepAlive(work());
            times.Add(clock.Elapsed.TotalMilliseconds);
        }
        while (times.Count < 25 && all.Elapsed.TotalMilliseconds < 300);

        times.Sort();
        return times[times.Count / 2];
    }

    // An evaluator whose every operation answers at once with a placeholder, and nothing posted back: the store's own
    // part in an edit is measured, its run finished before the next edit starts another, as a quick model's is.
    private static Evaluator Instant() => new(scheduler: (_, _) => Task.FromResult<Value>(new NumberValue(0, Dimension.None)));

    /// <summary>The commands measured on one graph, the file's reading, writing and check, the store's part in an edit
    /// and what the view works out: all done on the caller's thread (the store's evaluation, which answers at once, aside),
    /// so their work can be counted as well as timed (<see cref="GraphLookupTests"/>). The view works on
    /// <paramref name="viewed"/>, or on the edited state, with no results, if none is given.</summary>
    public static IReadOnlyList<(string Name, Func<object?> Work)> Edits(Graph graph, AppState? viewed = null)
    {
        var registry = Registry.Default;
        var target = Middle(graph);
        var last = Tree.AllNodes(graph).Last().Id;
        var other = Tree.AllNodes(graph).First().Id;
        var s0 = Commands.Select(Commands.Opened(graph, "cost.swarf"), target.Id);
        var edited = Commands.SetArgument(s0, target.Id, "by", Literals.Vector(1, 2, 3));
        var undone = Commands.Undo(edited);
        var text = GraphFile.Write(graph);
        var store = new AppStore(_ => { }, evaluator: Instant()) { Strict = true };
        store.Dispatch(_ => s0);
        var flip = 0;
        var view = viewed ?? edited;
        // A group as large as the graph, copied from a document of its own and pasted after the step in the middle: what
        // each pasted node can see is asked of every one of them.
        var copied = N(Flow.Group).WithName("pasted").WithBlocks(new Block("nodes", Chain(Tree.AllNodes(graph).Count).Nodes));
        var clip = new Clip(copied, Graph.Of(copied));
        // Several selected (D2, "Several selected"): every node at the middle step's level.
        var all = Selecting.All(s0);
        var level = all.SelectedInOrder;
        return
        [
            ("set an argument", () => Commands.SetArgument(s0, target.Id, "by", Literals.Vector(1, 2, 3))),
            ("rename", () => Commands.Rename(s0, target.Id, "renamed")),
            ("add at the end", () => Commands.AddNode(Commands.Select(s0, last), registry, "op.move")),
            ("add in the middle", () => Commands.AddNode(s0, registry, "op.move")),
            ("delete", () => Commands.DeleteNode(s0, target.Id, registry)),
            ("move", () => Moves.Step(s0, target.Id, -1, MoveMode.Carry)),
            ("paste a group of the graph's size", () => Commands.Paste(s0, registry, clip)),
            ("several: select all", () => Selecting.All(s0)),
            ("several: delete all selected", () => Commands.Delete(all, level, registry)),
            ("several: suppress all selected", () => Commands.Suppress(all, level, true)),
            ("several: move all selected (at the top already: refused)", () => Moves.Step(all, level[^1], -1, MoveMode.Carry, level)),
            ("undo", () => Commands.Undo(edited)),
            ("redo", () => Commands.Redo(undone)),
            ("select", () => Commands.Select(s0, other)),
            ("write the file", () => GraphFile.Write(graph)),
            ("read the file", () => GraphFile.Read(text)),
            ("check (GraphCheck)", () => GraphFile.Fault(graph)),
            ("store: edit, dispatched", () => store.Dispatch(s => Commands.SetArgument(s, target.Id, "by", Literals.Vector(++flip, 2, 3)))),
            ("view: Shown", () => Shown.For(view)),
            ("view: tree", () => TreeWork(view, registry)),
            ("view: problems", () => Problems.Of(view)),
        ];
    }

    /// <summary>Each thing measured on one graph, in the order the table gives them: the edits, then the store's part
    /// in one, what the view works out, and evaluation.</summary>
    public static IReadOnlyList<(string Name, Func<object?> Work)> Operations(Graph graph)
    {
        var registry = Registry.Default;
        var target = Middle(graph);
        var s0 = Commands.Select(Commands.Opened(graph, "cost.swarf"), target.Id);
        var edited = Commands.SetArgument(s0, target.Id, "by", Literals.Vector(1, 2, 3));
        var flip = 0;

        // The view's work is measured with the edited graph's results in, as it is once they arrive.
        var evaluator = new Evaluator(scheduler: Evaluator.OneThread);
        var editedGraph = edited.Graph;
        var viewed = Commands.WithResults(edited, editedGraph, evaluator.Evaluate(editedGraph).GetAwaiter().GetResult(), evaluating: false);
        // And the graph before the edit, so each run measured below starts warm, as an edit's does.
        evaluator.Evaluate(graph).GetAwaiter().GetResult();

        // Half the middle step's level duplicated, pasted and moved up, together: timed here, not counted by
        // GraphLookupTests, as what an edit says nothing uses (Deleting.LeftUnused) follows each branch's chain further
        // where one later step works on an earlier node (a copy, or the node a move passed), growing with the square of
        // the nodes between on the branches shape (a fault of LeftUnused's, older than several selected, which one node's
        // edit never reaches far; said in the roadmap).
        var level = Selecting.All(s0).SelectedInOrder;
        var half = level.Skip(level.Count / 4).Take(Math.Max(1, level.Count / 2)).ToList();
        var middle = Selecting.Nodes(s0, half);
        var several = Clip.Of(graph, half)!;
        return
        [
            .. Edits(graph, viewed),
            ("several: duplicate half", () => Commands.Duplicate(middle, registry, half)),
            ("several: paste half", () => Commands.Paste(middle, registry, several)),
            ("several: move half up", () => Moves.Step(middle, half[^1], -1, MoveMode.Carry, half)),
            ("several: delete half", () => Commands.Delete(middle, half, registry)),
            // Alternately the edited graph and the one before, each served from the cache but for what the edit changed.
            ("evaluate, warm, after the edit", () => evaluator.Evaluate((flip++ & 1) == 0 ? editedGraph : graph).GetAwaiter().GetResult()),
        ];
    }

    // What the node list works out from the state on every change (GraphPanel.Build), without the controls: what uses
    // each node, and for each row shown its rails and its text.
    private static object TreeWork(AppState s, Registry registry)
    {
        var uses = new Dependencies(s.Graph);
        var count = 0;
        Walk(Tree.Nodes(s));
        return count;

        void Walk(IReadOnlyList<Node> nodes)
        {
            for (var i = 0; i < nodes.Count; i++)
            {
                count += uses.UsedBy(nodes[i].Id).Count;
                count += Moves.Joined(s.Graph, nodes, i, registry) ? 1 : 0;
                count += NodeText.Describe(s.Graph, registry, nodes[i]).Length;
                if (s.Expanded.Contains(nodes[i].Id))
                {
                    foreach (var block in nodes[i].Blocks)
                    {
                        Walk(block.Nodes);
                    }
                }
            }
        }
    }

    [Fact]
    public void An_edits_cost_as_the_model_grows()
    {
        if (Environment.GetEnvironmentVariable(Switch) != "1")
        {
            return;
        }

        var sizes = Environment.GetEnvironmentVariable(SizesSwitch) is { Length: > 0 } given
            ? given.Split(',').Select(t => int.Parse(t, Invariant)).ToArray()
            : [100, 200, 400, 800, 1600];
        var output = Environment.GetEnvironmentVariable(OutputSwitch) is { Length: > 0 } o ? o : AppContext.BaseDirectory;
        Directory.CreateDirectory(output);

        // Warmed up first, so the first shape's figures aren't the compiler's.
        foreach (var (_, work) in Operations(Chain(100)))
        {
            work();
        }

        var report = new StringBuilder();
        report.Append("Milliseconds, median of up to 25 runs (one where a run is slow); '-' where the size before took over ")
              .Append(TooSlow.TotalSeconds.ToString(Invariant)).Append(" s.\n");
        foreach (var shape in Shapes)
        {
            var table = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var order = new List<string>();
            var slow = new HashSet<string>(StringComparer.Ordinal);
            var counts = new List<string>();
            foreach (var size in sizes)
            {
                var graph = shape.Make(size);
                Assert.Null(GraphFile.Fault(graph));
                counts.Add(graph.EveryNode().Count().ToString(Invariant));
                foreach (var (name, work) in Operations(graph))
                {
                    if (!table.TryGetValue(name, out var row))
                    {
                        table[name] = row = [];
                        order.Add(name);
                    }

                    if (slow.Contains(name))
                    {
                        row.Add("-");
                        continue;
                    }

                    var ms = Time(work);
                    row.Add(ms.ToString(ms < 10 ? "0.000" : "0.0", Invariant));
                    if (ms > TooSlow.TotalMilliseconds)
                    {
                        slow.Add(name);
                    }
                }
            }

            report.Append('\n').Append("## ").Append(shape.Name).Append('\n');
            report.Append("| | ").Append(string.Join(" | ", counts.Select(c => c + " nodes"))).Append(" |\n");
            report.Append("|---|").Append(string.Concat(counts.Select(_ => "---:|"))).Append('\n');
            foreach (var name in order)
            {
                report.Append("| ").Append(name).Append(" | ").Append(string.Join(" | ", table[name])).Append(" |\n");
            }

            File.WriteAllText(Path.Combine(output, "edit-cost.md"), report.ToString());
        }

        // What a session of edits keeps: the undo history's graphs, and whatever is kept beside them (a graph's lookup).
        report.Append("\n## Memory kept by edits, chain of 1,600 nodes\n");
        foreach (var edits in new[] { 10, 500 })
        {
            var graph = Chain(1600);
            var target = Middle(graph);
            var before = GC.GetTotalMemory(forceFullCollection: true);
            var state = Commands.Select(Commands.Opened(graph, "cost.swarf"), target.Id);
            for (var i = 0; i < edits; i++)
            {
                state = Commands.SetArgument(state, target.Id, "by", Literals.Vector(i, 2, 3));
            }

            var kept = GC.GetTotalMemory(forceFullCollection: true) - before;
            GC.KeepAlive(state);
            report.Append(string.Create(Invariant, $"- {edits} edits: {kept / 1024.0 / 1024.0:0.0} MB kept, {state.History.Undo.Count} undo steps\n"));
        }

        File.WriteAllText(Path.Combine(output, "edit-cost.md"), report.ToString());
        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
    }
}
