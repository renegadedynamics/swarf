using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Wrong must be loud: after any add, delete or duplicate, no node may use something different without the maker
/// having been told or asked (D2 of docs/format-4.md; pull request F3b). Proved the way the review of F3a found the
/// faults it found: every built-in example, and a graph with an if, a group, a loop, a list and a function, and for
/// each node in them it is deleted, duplicated, and has each of ten kinds of node added after it and into each of its
/// blocks. After every one of those edits:
/// <list type="number">
/// <item>the graph saves and opens again: nothing refers to a node, an input or a loop that isn't there;</item>
/// <item>every node that now uses something different (<see cref="References.Uses"/>: its inputs, resolved through
/// paths, and for a node with blocks what makes its result) is one the edit reported by name: an input changed or left
/// missing, or an owner whose result changed;</item>
/// <item>every node whose result changed is one the edit reported, or follows from one: it uses one, holds one, or
/// calls a function the edit reported.</item>
/// </list>
/// What is reported is what the app says after an add or a duplicate and asks before a delete, and what the assistants'
/// tools reply: one record, <see cref="Told"/>.
/// </summary>
public sealed class EditSweepTests
{
    private static readonly Registry Registry = Registry.Default;

    /// <summary>The kinds of node added after every node and into every block: a value, a source, steps that carry a
    /// shape on, a Boolean, a feature that joins, a selector node, flow, and a group.</summary>
    private static readonly string[] Kinds =
        ["value.number", "part.cylinder", "op.fillet", "op.move", "op.cut", "op.extrude", "select.edges", "flow.if", "flow.repeat", "value.group"];

    public static TheoryData<string> Graphs => ["bracket", "sketched-link", "constrained-link", "hole-plate", "spacer", "program"];

    private static Graph GraphOf(string name) => name switch
    {
        "bracket" => Examples.Bracket(),
        "sketched-link" => Examples.SketchedLink(),
        "constrained-link" => Examples.ConstrainedLink(),
        "hole-plate" => Examples.HolePlate(),
        "spacer" => Examples.Spacer(),
        _ => Program(),
    };

    /// <summary>
    /// A graph with an if, a group, a loop, a list and a function, each used by what follows it, and each block's last
    /// node deciding something: the if's branch rounds the plate; the loop bores it twice, by its variable; the function
    /// bores what it is given; the group's shape is a rounded lid, also reached by name; the list holds two solids, one
    /// reached by its place.
    /// </summary>
    public static Graph Program()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);
        static Call Edges(Argument of, string steps) =>
            Selectors.Inline(Core.Selection.SelectorOf.Edges, Core.Selection.SelectorSteps.Parse(steps), of);
        static Argument Path(Node root, PathStep step) => new PathReference(Ref(root), [step]);

        // The function: bore a hole of a radius through a shape.
        var drill = N("part.cylinder", ("radius", new Input("radius")), ("height", Mm(40)));
        var bore = N("op.cut", ("target", new Input("shape")), ("tool", Ref(drill)));
        var hole = new Function("fn.hole", "Hole",
            [new FunctionInput("shape", ValueKind.Part), new FunctionInput("radius", ValueKind.Number, Dimension.Length, Mm(2))], [drill, bore]);

        var size = N("value.number", ("value", Mm(8))).WithName("size");
        var plate = N("part.box", ("length", Mm(60)), ("width", Mm(40)), ("height", Ref(size))).WithName("plate");

        var choice = N(Flow.If, ("condition", new Literal(new BooleanValue(true))), ("from", Ref(plate))).WithName("eased");
        var ease = N("op.fillet", ("shape", Ref(choice)), ("edges", Edges(Ref(choice), ".ParallelTo(Axis.Z)")), ("radius", Mm(3)));
        choice = choice.WithBlocks(Block.Of("then", ease), Block.Of("else"));

        var loop = N(Flow.Repeat, ("count", Plain(2)), ("from", Ref(choice))).WithName("drilled");
        var at = N("value.vector", ("x", new Call("math.multiply", 1, Node.Args(("a", new LoopVariable(loop.Id)), ("b", Mm(12)))))).WithName("at");
        var pin = N("part.cylinder", ("radius", Mm(2)), ("height", Mm(40)));
        var placed = N("op.move", ("shape", Ref(pin)), ("by", Ref(at)));
        var pass = N("op.cut", ("target", Ref(loop)), ("tool", Ref(placed))).WithName("pass");
        loop = loop.WithBlocks(Block.Of("body", at, pin, placed, pass));

        var bored = N("fn.hole", ("shape", Ref(loop)), ("radius", Mm(3))).WithName("bored");

        var blank = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(4))).WithName("blank");
        var rounded = N("op.fillet", ("shape", Ref(blank)), ("edges", Edges(Ref(blank), ".ParallelTo(Axis.Z)")), ("radius", Mm(2)));
        var lid = N(Flow.Group).WithName("lid").WithBlocks(Block.Of("nodes", blank, rounded));

        var raised = N("op.move", ("shape", Ref(lid)), ("by", Literals.Vector(0, 0, 6))).WithName("raised");
        var post = N("part.cylinder", ("radius", Mm(1.5)), ("height", Mm(30)));
        var spare = N("op.move", ("shape", Path(lid, new NameStep("blank"))), ("by", Literals.Vector(0, 30, 0)));
        var parts = N(Flow.List).WithName("parts").WithBlocks(Block.Of("items", post, spare));

        var body = N("op.join", ("target", Ref(bored)), ("tool", Ref(raised))).WithName("body");
        var pegged = N("op.join", ("target", Ref(body)), ("tool", Path(parts, new IndexStep(0)))).WithName("pegged");
        var last = N("op.move", ("shape", Ref(pegged)), ("by", Literals.Vector(0, 0, 1)));
        return Graph.Of(size, plate, choice, loop, bored, lid, raised, parts, body, pegged, last) with { Functions = [hole] };
    }

    [Fact]
    public async Task The_program_graph_works_and_has_an_if_a_group_a_loop_a_list_and_a_function()
    {
        var graph = Program();
        GraphFile.Read(GraphFile.Write(graph));
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.All(graph.Nodes, n => Assert.False(results[n.Id] is ErrorValue, $"{n.Name ?? n.Operation}: {results[n.Id].Summary}"));
        var operations = graph.EveryNode().Select(n => n.Operation).ToHashSet();
        Assert.Subset(operations, new HashSet<string> { Flow.If, Flow.Group, Flow.Repeat, Flow.List, "fn.hole" });
    }

    [Theory]
    [MemberData(nameof(Graphs))]
    public async Task After_any_add_delete_or_duplicate_no_node_uses_something_different_unsaid(string name)
    {
        var graph = GraphOf(name);
        var evaluator = new Evaluator();
        var before = await evaluator.Evaluate(graph, TestContext.Current.CancellationToken);
        var start = AppState.Empty with { Graph = graph };
        var (edits, compared) = (0, 0);
        var failures = new List<string>();

        // Every node, in the graph and its functions' bodies; what is inside a sketch is its drawing, edited in sketch mode.
        foreach (var node in Tree.AllNodes(graph).Where(n => Tree.SketchOf(graph, n.Id) is null))
        {
            var place = graph.Find(node.Id)!;
            var at = start with { Selected = node.Id, Editing = place.Function?.Id };
            var label = $"{name}, {node.Name ?? Tree.Label(graph, node.Id)} ({node.Operation})";

            // A delete is asked about first, when it changes anything else: the question is where it is said.
            var plan = Deleting.Plan(graph, Registry, node.Id)!;
            await Check($"delete {label}", Commands.DeleteNode(at, node.Id, Registry), deleted: node.Id,
                        question: plan.Asks ? Deleting.Question(graph, Registry, plan) : "");
            await Check($"duplicate {label}", Commands.Duplicate(at, Registry, node.Id));
            foreach (var kind in Kinds)
            {
                await Check($"add {kind} after {label}", Commands.AddNode(at, Registry, kind));
                if (node.Operation != Flow.Sketch)
                {
                    foreach (var block in node.Blocks)
                    {
                        await Check($"add {kind} into {block.Name} of {label}", Commands.AddInto(at, Registry, kind, node.Id, block.Name));
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {edits} edits changed something unsaid:\n{string.Join("\n", failures.Take(40))}");
        Assert.True(edits > 30 && compared > edits, $"{name}: only {edits} edits, {compared} nodes compared.");
        // How much was covered, in the test's output (dotnet test --logger "console;verbosity=detailed").
        TestContext.Current.TestOutputHelper?.WriteLine($"{name}: {edits} edits, {compared} node results compared.");

        async Task Check(string edit, AppState after, NodeId? deleted = null, string? question = null)
        {
            edits++;
            Assert.NotSame(graph, after.Graph);
            var (problems, nodes) = await Problems(graph, before, evaluator, after, deleted, question);
            compared += nodes;
            failures.AddRange(problems.Select(p => $"{edit}: {p}"));
        }
    }

    [Fact]
    public async Task The_checks_catch_an_edit_that_changes_something_and_says_nothing()
    {
        // The same checks, turned on edits that are wrong on purpose. Each must be caught, or the sweep proves nothing.
        var graph = Examples.Bracket();
        var evaluator = new Evaluator();
        var before = await evaluator.Evaluate(graph, TestContext.Current.CancellationToken);
        var (plate, corners) = (graph.Nodes[0], graph.Nodes[1]);
        var at = AppState.Empty with { Graph = graph, Selected = plate.Id };
        async Task<List<string>> Of(AppState after, NodeId? deleted = null, string? question = null) =>
            (await Problems(graph, before, evaluator, after, deleted, question)).Problems;

        // A step added under the plate takes its place for the corners' fillet: said, it passes; unsaid, it is caught twice
        // over, by what the fillet uses and by every result that changed down the chain.
        var added = Commands.AddNode(at, Registry, "op.chamfer");
        Assert.Empty(await Of(added));
        var unsaid = await Of(added with { Told = null });
        Assert.Contains(unsaid, p => p.EndsWith("uses something different, and it wasn't said.", StringComparison.Ordinal));
        Assert.Contains(unsaid, p => p.EndsWith("and nothing said so.", StringComparison.Ordinal));

        // "The node above", as it once was: a node put between two others hands the one below something else, in silence.
        var cylinder = Node.Create("part.cylinder", 1);
        var arguments = corners.Arguments.SetItem("shape", new NodeReference(cylinder.Id));
        var relinked = graph.InsertAfter(plate.Id, cylinder).Replace(corners with { Arguments = arguments });
        Assert.Contains(await Of(at with { Graph = relinked }), p => p.EndsWith("uses something different, and it wasn't said.", StringComparison.Ordinal));

        // The last node of a block changed in silence: the review's find. A hole plate's loop given another last node.
        var program = Program();
        var programBefore = await evaluator.Evaluate(program, TestContext.Current.CancellationToken);
        var loop = program.Nodes[3];
        var grown = program.InsertInto(loop.Id, "body", loop.Blocks[0].Nodes.Count, Node.Create("part.box", 1));
        var silent = (await Problems(program, programBefore, evaluator, AppState.Empty with { Graph = grown }, null, null)).Problems;
        Assert.Contains(silent, p => p.StartsWith("drilled uses something different", StringComparison.Ordinal));
        Assert.Contains(silent, p => p.StartsWith("drilled changed from", StringComparison.Ordinal));

        // A delete that leaves a reference to what it deleted: such a graph can't be saved.
        Assert.Contains(await Of(at with { Graph = graph.Remove(plate.Id) }, plate.Id, ""), p => p.StartsWith("the graph can't be saved", StringComparison.Ordinal));

        // A delete that hands its users on without a question.
        var deleted = Commands.DeleteNode(at with { Selected = corners.Id }, corners.Id, Registry);
        Assert.Contains(await Of(deleted, corners.Id, ""), p => p.StartsWith("not asked, though it changes something", StringComparison.Ordinal));
        // And a question that names none of them.
        Assert.Contains(await Of(deleted, corners.Id, "Delete it?"), p => p.Contains("doesn't name it", StringComparison.Ordinal));
    }

    /// <summary>
    /// What an edit changed without saying, and how many nodes' results were compared: the three checks of this class.
    /// </summary>
    /// <param name="graph">The graph before the edit.</param>
    /// <param name="before">Its results.</param>
    /// <param name="evaluator">What works the results out (kept across edits, for its cache).</param>
    /// <param name="after">The state after the edit, with what it reported.</param>
    /// <param name="deleted">The node deleted, if the edit was a delete.</param>
    /// <param name="question">For a delete: the question asked first, or "" if none was.</param>
    private static async Task<(List<string> Problems, int Compared)> Problems(Graph graph, IReadOnlyDictionary<NodeId, Value> before, Evaluator evaluator, AppState after,
                                                                              NodeId? deleted, string? question)
    {
        var failures = new List<string>();

        // 1. It saves, and opens again.
        try
        {
            GraphFile.Read(GraphFile.Write(after.Graph));
        }
        catch (GraphFileException e)
        {
            return ([$"the graph can't be saved: {e.Message}"], 0);
        }

        // What the edit reported by name: an input changed or left missing, an owner whose result changed.
        var told = after.Told;
        var reported = new HashSet<NodeId>();
        foreach (var change in (told?.Changes ?? []).Concat(told?.Missing ?? []))
        {
            reported.Add(change.Node);
        }

        if (told?.Owner?.Owner is { } owner)
        {
            reported.Add(owner);
        }

        // Reported in words: each is named in what the maker reads, the question before a delete or the message after an
        // add or a duplicate. (A node with no name is called by its place, as it was before a delete.)
        var words = question ?? (told is null ? "" : Telling.Text(after.Graph, Registry, told) ?? "");
        foreach (var said in reported)
        {
            var called = Called(question is null ? after.Graph : graph, said);
            if (!words.Contains(called, StringComparison.Ordinal))
            {
                failures.Add($"{called} is changed, and \"{words}\" doesn't name it.");
            }
        }

        // A function isn't a node: one whose result changed is reported by its name.
        if (told?.Owner?.Function is { } function && !words.Contains(graph.Function(function)!.Name, StringComparison.Ordinal))
        {
            failures.Add($"the function {function} gives something else, and \"{words}\" doesn't name it.");
        }

        if (question is not null && (question.Length > 0) != (reported.Count > 0 || told?.Owner is not null))
        {
            failures.Add($"{(question.Length > 0 ? "asked, with nothing to ask about" : "not asked, though it changes something")}: \"{question}\".");
        }

        // 2. Every node that uses something different is one of those.
        foreach (var changed in References.Changed(graph, after.Graph))
        {
            if (!reported.Contains(changed))
            {
                failures.Add($"{Called(after.Graph, changed)} uses something different, and it wasn't said.");
            }
        }

        // 3. Every node whose result changed is one of those, or follows from one.
        var follows = Follows(after.Graph, reported, told?.Node, told?.Owner?.Function);
        var results = await evaluator.Evaluate(after.Graph, TestContext.Current.CancellationToken);
        var compared = 0;
        foreach (var (id, was) in before)
        {
            if (id == deleted || !results.TryGetValue(id, out var now) || graph.Find(id) is not { Function: null })
            {
                continue; // gone with the delete (a node inside it), or not a node of the graph itself
            }

            compared++;
            if (Measure(was) != Measure(now) && !follows.Contains(id))
            {
                failures.Add($"{Called(after.Graph, id)} changed from {Measure(was)} to {Measure(now)}, and nothing said so.");
            }
        }

        return (failures, compared);
    }
    private static string Called(Graph graph, NodeId id) => graph.Find(id)?.Node.Name ?? Tree.Label(graph, id);

    /// <summary>
    /// The nodes whose results may follow from what an edit reported: the nodes reported and the node made, every node
    /// that uses one of those (so on down the chain), every node that holds one in its blocks, every node of a sketch
    /// that does (a sketch is solved as one), and every call of a function the edit reported or whose body holds one.
    /// </summary>
    private static HashSet<NodeId> Follows(Graph graph, HashSet<NodeId> reported, NodeId? made, string? function)
    {
        var follows = new HashSet<NodeId>(reported);
        if (made is { } node && graph.Find(node) is { } place)
        {
            follows.UnionWith(Deleting.Inside(place.Node));
        }

        var uses = new Dependencies(graph);
        var functions = new HashSet<string>(StringComparer.Ordinal);
        if (function is not null)
        {
            functions.Add(function);
        }

        var all = Tree.AllNodes(graph);
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var f in graph.Functions.Where(f => !functions.Contains(f.Id) && new Graph(f.Body).AllNodes().Any(n => follows.Contains(n.Id))))
            {
                grew |= functions.Add(f.Id);
            }

            foreach (var n in all.Where(n => !follows.Contains(n.Id)))
            {
                // A sketch is solved as one: what changes it changes every node drawn in it.
                if (uses.Uses(n.Id).Any(follows.Contains) || functions.Contains(n.Operation) ||
                    n.Blocks.SelectMany(b => b.Nodes).Any(inner => follows.Contains(inner.Id)) ||
                    (Tree.SketchOf(graph, n.Id) is { } sketch && follows.Contains(sketch)))
                {
                    grew |= follows.Add(n.Id);
                }
            }
        }

        return follows;
    }

    /// <summary>A result as what it measures (D16's "the same model"): a solid's or a sketch's counts, volume, area and
    /// bounds; a number; a list's items; a group's shape (its named nodes are reached by name, which is a use); an
    /// error's code and the node that is its cause (its words name nodes by their places, which an edit moves); and
    /// every warning's code.</summary>
    private static string Measure(Value value)
    {
        static string F(double x) => Math.Round(x, 4).ToString("0.####", CultureInfo.InvariantCulture);
        static string Shape(ModelShape shape) => shape.Faces().Count == 0 && shape.Edges().Count == 0 ? "empty"
            : $"{shape.Faces().Count}f {shape.Edges().Count}e area {F(shape.Area)} from {F(shape.Bounds().Min.X)},{F(shape.Bounds().Min.Y)},{F(shape.Bounds().Min.Z)} " +
              $"to {F(shape.Bounds().Max.X)},{F(shape.Bounds().Max.Y)},{F(shape.Bounds().Max.Z)}";
        var said = value switch
        {
            PartValue p => $"solid {p.Part.Solids().Count}s volume {F(p.Part.Volume)} {Shape(p.Part)}",
            SketchValue k => $"sketch {Shape(k.Sketch)}",
            NumberValue n => $"{F(n.Number)} {n.Dimension}",
            ListValue l => $"list [{string.Join("; ", l.Items.Select(Measure))}]",
            GroupValue g => $"group {(g.Shape is null ? "with no shape" : Measure(g.Shape))}",
            EdgesValue e => $"{e.Edges.Count} edges",
            FacesValue f => $"{f.Faces.Count} faces",
            ErrorValue e => $"error {e.Code} caused by {e.Cause?.Value ?? "nothing"}",
            _ => value.Summary,
        };
        return value.Warnings.Count == 0 ? said : $"{said} warning {string.Join(",", value.Warnings.Select(w => w.Code))}";
    }
}
