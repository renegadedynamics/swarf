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
/// tools reply: one record, <see cref="Told"/>. And what it says is true: each input it names is what it says it now is.
/// <para>
/// Since the review of F3b the sweep covers the other edits that can change what a node uses: a switch's case removed
/// and added; each function's input removed; a node deleted that a sketch's dimension or constraint uses (the switched
/// graph's sketch is driven by a number); Swap on every Boolean; each input an add said it changed, put back; the
/// assistants' add, delete, duplicate and set on every node; and every edit undone and redone, the graph returning
/// exactly, with what was said of it.
/// </para>
/// </summary>
public sealed class EditSweepTests
{
    private static readonly Registry Registry = Registry.Default;

    /// <summary>The kinds of node added after every node and into every block: a value, a source, steps that carry a
    /// shape on, a Boolean, a feature that joins, a selector node, flow, a group, a plane and an axis (D10), and steps
    /// that take one.</summary>
    private static readonly string[] Kinds =
    [
        "value.number", "part.cylinder", "op.fillet", "op.move", "op.cut", "op.extrude", "select.edges", "flow.if", "flow.repeat", "value.group",
        "plane.offset", "axis.of-face", "op.mirror", "op.rotate",
    ];

    public static TheoryData<string> Graphs => ["bracket", "sketched-link", "constrained-link", "hole-plate", "spacer", "program", "switched", "planed"];

    private static Graph GraphOf(string name) => name switch
    {
        "planed" => Planed(),
        "bracket" => Examples.Bracket(),
        "sketched-link" => Examples.SketchedLink(),
        "constrained-link" => Examples.ConstrainedLink(),
        "hole-plate" => Examples.HolePlate(),
        "spacer" => Examples.Spacer(),
        "switched" => Switched(),
        _ => Program(),
    };

    /// <summary>
    /// The program graph and two more things the review of F3b found edits could change in silence: a switch on a text
    /// whose case "a" holds a pin and a Cut, beside a default that lifts what it is given; and a sketch, a circle, whose
    /// radius dimension is driven by the plate's height number.
    /// </summary>
    public static Graph Switched()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        var s = AppState.Empty with { Graph = Program() };
        var size = s.Graph.Nodes[0].Id;
        var plate = s.Graph.Nodes[1].Id;
        s = Commands.AddNode(s with { Selected = s.Graph.Nodes[^1].Id }, Registry, Flow.Switch);
        var choice = s.Selected!.Value;
        s = Commands.Rename(Commands.SetArgument(s, choice, "value", new Literal(new TextValue("a"))), choice, "chosen");
        s = Commands.AddCase(s, choice, "a");
        s = Commands.AddInto(s, Registry, "part.cylinder", choice, Flow.CasePrefix + "a");
        s = Commands.SetArgument(Commands.SetArgument(s, s.Selected!.Value, "radius", Mm(2)), s.Selected!.Value, "height", Mm(60));
        s = Commands.AddInto(s, Registry, "op.cut", choice, Flow.CasePrefix + "a");
        s = Commands.AddInto(s, Registry, "op.move", choice, Flow.Default);
        s = Commands.SetArgument(s, s.Selected!.Value, "by", Literals.Vector(0, 0, 2));
        s = Commands.AddStarter(s with { Selected = plate }, Registry, "Circle");
        var dimension = s.Graph.EveryNode().Single(n => Core.Sketching.SketchNodes.IsDimension(n));
        s = Commands.SetArgument(s, dimension.Id, "value", new NodeReference(size));
        return s.Graph;
    }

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

    /// <summary>
    /// Planes and axes (D10; pull request F9): a bored plate; a work plane, its top face's, at the face's centre; a sketch
    /// placed on the work plane moved up, extruded and joined; the plate mirrored about its own side face; and the result
    /// turned about the bore's axis, an axis node. So deleting, duplicating and adding beside plane and axis nodes, and
    /// the faces they are made of, are swept too.
    /// </summary>
    public static Graph Planed()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static NodeReference Ref(Node node) => new(node.Id);
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);
        static Call Faces(Argument of, string steps) =>
            Selectors.Inline(Core.Selection.SelectorOf.Faces, Core.Selection.SelectorSteps.Parse(steps), of);

        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(6))).WithName("plate");
        var drill = N("part.cylinder", ("radius", Mm(3)), ("height", Mm(20)));
        var placed = N("op.move", ("shape", Ref(drill)), ("by", Literals.Vector(10, 0, 0)));
        var bored = N("op.cut", ("target", Ref(plate)), ("tool", Ref(placed))).WithName("bored");
        var work = N("plane.of-face", ("face", Faces(Ref(bored), ".GroupBy(Axis.Z).Last()")), ("origin", new Literal(new ChoiceValue("centre")))).WithName("work");
        var boss = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(6)).WithName("boss");
        var onTop = N("sketch.place", ("sketch", Ref(boss)),
            ("plane", new Call("plane.offset", 1, Node.Args(("plane", Ref(work)), ("distance", Mm(-1))))));
        var raised = N("op.extrude-sketch", ("sketch", Ref(onTop)), ("distance", Mm(4)), ("result", new Literal(new ChoiceValue("join"))), ("target", Ref(bored)));
        var mirrored = N("op.mirror", ("shape", Ref(raised)), ("plane", Faces(Ref(raised), ".GroupBy(Axis.X).First()")),
            ("result", new Literal(new ChoiceValue("join"))), ("target", Ref(raised))).WithName("doubled");
        var axis = N("axis.of-face", ("face", Faces(Ref(bored), ".Where(GeomType.Cylinder)"))).WithName("bore");
        var turned = N("op.rotate", ("shape", Ref(mirrored)), ("axis", Ref(axis)), ("angle", new Literal(new NumberValue(30, Dimension.Angle))));
        return Graph.Of(plate, drill, placed, bored, work, boss, onTop, raised, mirrored, axis, turned);
    }

    [Fact]
    public async Task The_planed_graph_works()
    {
        var graph = Planed();
        GraphFile.Read(GraphFile.Write(graph));
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        Assert.All(graph.Nodes, n => Assert.False(results[n.Id] is ErrorValue, $"{n.Name ?? n.Operation}: {results[n.Id].Summary}"));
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
        var (edits, compared, undos, putBacks, tooled) = (0, 0, 0, 0, 0);
        var failures = new List<string>();

        // Every node, in the graph and its functions' bodies. What is inside a sketch is its drawing, edited in sketch
        // mode: only what something else in it uses is deleted here (a point a constraint holds, a dimension another names).
        var uses = new Dependencies(graph);
        foreach (var node in Tree.AllNodes(graph))
        {
            var place = graph.Find(node.Id)!;
            var at = start with { Selected = node.Id, Editing = place.Function?.Id };
            var label = $"{name}, {node.Name ?? Tree.Label(graph, node.Id)} ({node.Operation})";
            var sketch = Tree.SketchOf(graph, node.Id);
            var inSketch = sketch is not null;
            if (inSketch && !uses.UsedBy(node.Id).Any(u => u != sketch))
            {
                continue;
            }

            // A delete is asked about first, when it changes anything else: the question is where it is said.
            var plan = Deleting.Plan(graph, Registry, node.Id)!;
            await Check($"delete {label}", Commands.DeleteNode(at, node.Id, Registry), deleted: node.Id,
                        question: plan.Asks ? Deleting.Question(graph, Registry, plan) : "");
            if (inSketch)
            {
                continue;
            }

            await Check($"duplicate {label}", Commands.Duplicate(at, Registry, node.Id));
            foreach (var kind in Kinds)
            {
                var added = Commands.AddNode(at, Registry, kind);
                await Check($"add {kind} after {label}", added);
                await PutBacks($"add {kind} after {label}", added);
                if (node.Operation != Flow.Sketch)
                {
                    foreach (var block in node.Blocks)
                    {
                        await Check($"add {kind} into {block.Name} of {label}", Commands.AddInto(at, Registry, kind, node.Id, block.Name));
                    }
                }
            }

            // A Boolean's Swap, from the graph as it is (what took the old target's place, if anything, is found by
            // rule 3's account; here there is none, so only the new target's place is taken).
            if (Commands.Swappable(Commands.OperationOf(graph, Registry, node.Operation)) is not null)
            {
                await Check($"swap {label}", Commands.Swap(at, Registry, node.Id), about: [node.Id]);
            }

            // A switch's cases, removed and added: removing is asked, adding said.
            if (node.Operation == Flow.Switch)
            {
                foreach (var block in node.Blocks.Where(b => b.Name.StartsWith(Flow.CasePrefix, StringComparison.Ordinal)))
                {
                    var removal = Deleting.PlanCase(graph, Registry, node.Id, block.Name)!;
                    await Check($"remove {block.Name} of {label}", Commands.RemoveBlock(at, node.Id, block.Name, Registry), gone: block.Nodes.SelectMany(Deleting.Inside).ToHashSet(),
                                question: removal.Asks ? Deleting.Question(graph, Registry, removal) : "");
                }

                await Check($"add a case to {label}", Commands.AddCase(at, node.Id, "new"));
            }

            // The assistants' tools, on a workspace of their own: what they reply is what is said.
            await Tools(label, node);
        }

        // Each function's inputs, removed one at a time: asked where a call gives it, said always.
        foreach (var function in graph.Functions)
        {
            foreach (var input in function.Inputs)
            {
                var without = function with { Inputs = [.. function.Inputs.Where(i => i != input)] };
                var removal = Commands.PlanFunction(graph, Registry, without)!;
                await Check($"remove {function.Name}'s input {input.Name}", Commands.SetFunction(start, without, Registry),
                            question: removal.Asks ? Deleting.Question(graph, Registry, removal) : null);
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {edits} edits changed something unsaid:\n{string.Join("\n", failures.Take(40))}");
        Assert.True(edits > 30 && compared > edits, $"{name}: only {edits} edits, {compared} nodes compared.");
        // How much was covered, in the test's output (dotnet test --logger "console;verbosity=detailed").
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{name}: {edits} edits ({tooled} by the assistants' tools), {compared} node results compared, {undos} undone and redone, {putBacks} put back.");

        async Task Check(string edit, AppState after, NodeId? deleted = null, string? question = null, string? words = null,
                         IReadOnlyCollection<NodeId>? about = null, IReadOnlySet<NodeId>? gone = null, AppState? from = null)
        {
            edits++;
            Assert.NotSame(graph, after.Graph);
            var (problems, nodes) = await Problems(graph, before, evaluator, after, deleted, question, words, about, gone);
            compared += nodes;
            failures.AddRange(problems.Select(p => $"{edit}: {p}"));

            // Undone, the graph is exactly as it was, with what was said of it; redone, exactly as the edit left it, and
            // what it said is said again.
            var undone = Commands.Undo(after);
            var origin = from ?? start;
            if (!ReferenceEquals(undone.Graph, origin.Graph) || !ReferenceEquals(undone.Told, origin.Told))
            {
                failures.Add($"{edit}: undo doesn't bring back the graph before, with what was said of it.");
            }

            var redone = Commands.Redo(undone);
            if (!ReferenceEquals(redone.Graph, after.Graph) || !ReferenceEquals(redone.Told, after.Told))
            {
                failures.Add($"{edit}: redo doesn't bring back the graph the edit made, with what it said.");
            }

            undos++;
        }

        // Each input an add said it changed, put back from what was said: only that input changes, and what is left said
        // is still true.
        async Task PutBacks(string edit, AppState added)
        {
            if (added.Told is not { Node: not null, Copy: false } told)
            {
                return;
            }

            foreach (var (label, changes) in Telling.Labels(added.Graph, Registry, told.Changes))
            {
                var back = Commands.PutBack(added, Registry, changes[0].Node, [.. changes.Select(c => c.Parameter)]);
                var wrong = changes.Where(c => !Equals(back.Graph[c.Node].Arguments.GetValueOrDefault(c.Parameter), c.Was)).ToList();
                if (wrong.Count > 0)
                {
                    failures.Add($"{edit}, put back {label}: {Called(back.Graph, wrong[0].Node)}'s {wrong[0].Parameter} isn't what it was.");
                }

                var others = References.Changed(added.Graph, back.Graph).Where(n => n != changes[0].Node).ToList();
                if (others.Count > 0)
                {
                    failures.Add($"{edit}, put back {label}: {Called(back.Graph, others[0])} changed too.");
                }

                failures.AddRange(Untrue(back).Select(p => $"{edit}, put back {label}: {p}"));
                if (!ReferenceEquals(Commands.Undo(back).Graph, added.Graph))
                {
                    failures.Add($"{edit}, put back {label}: undo doesn't bring back the graph before.");
                }

                putBacks++;
            }
        }

        // The assistants' add, delete, duplicate and set on a node, each on its own copy of the graph: no question is
        // asked, and the reply is where what changed is said.
        async Task Tools(string label, Node node)
        {
            if (graph.Find(node.Id)!.Owners.Any(o => o.Owner.Operation == Flow.Sketch))
            {
                return;
            }

            var address = Assist.Addresses.Of(graph, node.Id);
            async Task Call(string what, Func<Assist.AssistantTools, Task<string>> call, NodeId? deleted = null, IReadOnlyCollection<NodeId>? about = null)
            {
                var w = new Assist.FileWorkspace(graph);
                var tools = new Assist.AssistantTools(w);
                var at = w.State;
                string reply;
                try
                {
                    reply = await call(tools);
                }
                catch (Assist.AssistException)
                {
                    Assert.Same(graph, w.State.Graph); // refused: nothing changed
                    return;
                }

                if (!ReferenceEquals(graph, w.State.Graph))
                {
                    await Check($"the tools' {what} {label}", w.State, deleted, question: "", words: reply, about: about, from: at);
                    tooled++;
                }
            }

            await Call("delete", t => t.Delete(address, TestContext.Current.CancellationToken), deleted: node.Id);
            await Call("duplicate", t => t.Duplicate(address, TestContext.Current.CancellationToken));
            foreach (var kind in new[] { "op.fillet", "op.cut", "part.cylinder" })
            {
                await Call($"add {kind} after", t => t.Add(kind, after: address, cancellationToken: TestContext.Current.CancellationToken));
            }

            // set: an input of the node given the node before it, where it takes one (a plain reference: rule 3 doesn't run).
            var operation = Commands.OperationOf(graph, Registry, node.Operation);
            if (operation?.Lead is { } lead && Tree.Before(graph, node.Id) is { } before)
            {
                await Call($"set {lead.Name} of", t => t.Set(address, new Dictionary<string, string> { [lead.Name] = "@" + Assist.Addresses.Of(graph, before) }, TestContext.Current.CancellationToken),
                           about: [node.Id]);
            }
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

        // What is said must be true: an account naming the fillet as now using the chamfer, where it doesn't.
        var untrue = added with { Graph = added.Graph.Replace(added.Graph[corners.Id].WithArgument("shape", new NodeReference(plate.Id))) };
        Assert.Contains(await Of(untrue), p => p.StartsWith("it says corners's shape is now", StringComparison.Ordinal) || p.Contains("and it isn't.", StringComparison.Ordinal));

        // A switch's case removed in silence: the review of F3b's find.
        var switched = Switched();
        var switchedBefore = await evaluator.Evaluate(switched, TestContext.Current.CancellationToken);
        var choice = switched.EveryNode().Single(n => n.Name == "chosen");
        var removed = Commands.RemoveBlock(AppState.Empty with { Graph = switched }, choice.Id, Flow.CasePrefix + "a", Registry) with { Told = null };
        var quiet = (await Problems(switched, switchedBefore, evaluator, removed, null, null, gone: choice.Blocks[0].Nodes.SelectMany(Deleting.Inside).ToHashSet())).Problems;
        Assert.Contains(quiet, p => p.StartsWith("chosen changed from", StringComparison.Ordinal));
    }

    /// <summary>
    /// What an edit changed without saying, and how many nodes' results were compared: the three checks of this class,
    /// and that what was said is true of the graph the edit left.
    /// </summary>
    /// <param name="graph">The graph before the edit.</param>
    /// <param name="before">Its results.</param>
    /// <param name="evaluator">What works the results out (kept across edits, for its cache).</param>
    /// <param name="after">The state after the edit, with what it reported.</param>
    /// <param name="deleted">The node deleted, if the edit was a delete.</param>
    /// <param name="question">For a delete: the question asked first, or "" if none was; for an assistant's tool, "".</param>
    /// <param name="words">What the maker or the assistant reads afterwards, where it isn't what the app says (a tool's
    /// reply).</param>
    /// <param name="about">Nodes the edit was about, which may use something else unsaid (the node set, swapped or put
    /// back).</param>
    /// <param name="gone">Every node the edit removed (a case's nodes), as well as <paramref name="deleted"/>.</param>
    private static async Task<(List<string> Problems, int Compared)> Problems(Graph graph, IReadOnlyDictionary<NodeId, Value> before, Evaluator evaluator, AppState after,
                                                                              NodeId? deleted, string? question, string? words = null,
                                                                              IReadOnlyCollection<NodeId>? about = null, IReadOnlySet<NodeId>? gone = null)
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

        // What the edit reported by name: an input changed or left missing, an owner whose result changed, a switch
        // whose case was added or removed. An account kept from before the edit isn't this edit's.
        var told = after.Told;
        var reported = new HashSet<NodeId>();
        foreach (var change in told?.Inputs ?? [])
        {
            reported.Add(change.Node);
        }

        if (told?.Owner?.Owner is { } owner)
        {
            reported.Add(owner);
        }

        if (told?.Case?.Switch is { } @switch)
        {
            reported.Add(@switch);
        }

        // Reported in words: each is named in what the maker reads, the question before a delete or the message after an
        // add or a duplicate, or the tool's reply. (A node with no name is called by its place, as it was before a delete.)
        var said = words ?? (question is { Length: > 0 } ? question : told is null ? "" : Telling.Text(after.Graph, Registry, told) ?? "");
        foreach (var node in reported)
        {
            var called = Called(question is { Length: > 0 } ? graph : after.Graph, node);
            // A tool's reply names a node by its address, with its name ("4 (rounded)"), and may start a sentence with it.
            var address = words is null || after.Graph.Find(node) is null ? null : Assist.Addresses.Of(after.Graph, node);
            if (!said.Contains(called, StringComparison.Ordinal) && !(words is not null && (said.Contains(char.ToUpperInvariant(called[0]) + called[1..], StringComparison.Ordinal) ||
                                                                                          address is not null && said.Contains(address, StringComparison.Ordinal))))
            {
                failures.Add($"{called} is changed, and \"{said}\" doesn't name it.");
            }
        }

        // A function isn't a node: one whose result changed is reported by its name.
        if (told?.Owner?.Function is { } function && !said.Contains(graph.Function(function)!.Name, StringComparison.Ordinal))
        {
            failures.Add($"the function {function} gives something else, and \"{said}\" doesn't name it.");
        }

        if (question is not null && words is null && (question.Length > 0) != (reported.Count > 0 || told?.Owner is not null))
        {
            failures.Add($"{(question.Length > 0 ? "asked, with nothing to ask about" : "not asked, though it changes something")}: \"{question}\".");
        }

        // What was said is true: each input it names is what it says it now is.
        failures.AddRange(Untrue(after));

        // 2. Every node that uses something different is one of those, or one the edit was about.
        foreach (var changed in References.Changed(graph, after.Graph))
        {
            if (!reported.Contains(changed) && about?.Contains(changed) != true)
            {
                failures.Add($"{Called(after.Graph, changed)} uses something different, and it wasn't said.");
            }
        }

        // 3. Every node whose result changed is one of those, or follows from one.
        var follows = Follows(after.Graph, [.. reported, .. about ?? []], told?.Node, told?.Owner?.Function);
        var results = await evaluator.Evaluate(after.Graph, TestContext.Current.CancellationToken);
        var compared = 0;
        foreach (var (id, was) in before)
        {
            if (id == deleted || gone?.Contains(id) == true || !results.TryGetValue(id, out var now) || graph.Find(id) is not { Function: null })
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

    /// <summary>
    /// What an account says that isn't so in the graph it is of: an input it names that isn't what it says it now is
    /// ("fillet1 will round plate instead" where fillet1 doesn't), an added node's input that doesn't now use it, or a
    /// block's owner that doesn't give what it says.
    /// </summary>
    private static IEnumerable<string> Untrue(AppState s)
    {
        if (s.Told is not { } told)
        {
            yield break;
        }

        foreach (var change in told.Inputs.Where(c => !Commands.Applies(s.Graph, c)))
        {
            yield return $"it says {Called(s.Graph, change.Node)}'s {change.Parameter} is now {change.Now?.ToString() ?? "nothing"}, and it isn't.";
        }

        // After an add (not a swap's going back): each input said to use the new node does, plainly or by a selector of it.
        var added = told.Node ?? default;
        foreach (var change in told.Node is null ? [] : told.Changes)
        {
            var uses = change.Now switch
            {
                NodeReference r => r.Node == added,
                Call c => c.Arguments.GetValueOrDefault("shape") is NodeReference { } r && r.Node == added,
                _ => false,
            };
            if (!uses)
            {
                yield return $"it says {Called(s.Graph, change.Node)}'s {change.Parameter} now uses {Called(s.Graph, added)}, and it doesn't.";
            }
        }

        if (told.Owner is { Owner: { } owner, Now: var now, Gives: var gives, Block: var block } && s.Graph.Find(owner)?.Node.Block(block) is { } inside)
        {
            var gave = gives switch
            {
                OwnerGives.Items => (NodeId?)null,
                OwnerGives.Shape => Flow.ShapeOf(s.Graph[owner], Registry.Find)?.Id,
                _ => inside.Nodes.Count > 0 ? inside.Nodes[^1].Id : null,
            };
            if (gives == OwnerGives.Items ? inside.Nodes.Count != told.Owner.Items : gave != now)
            {
                yield return $"it says what {Called(s.Graph, owner)} gives, and it doesn't.";
            }
        }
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
