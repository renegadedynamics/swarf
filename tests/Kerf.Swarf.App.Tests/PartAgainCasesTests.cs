using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The review's cases for the same part twice in a List (C8, the owner's ruling of 24 November 2026, as narrowed on 25
/// November): only a List shown as the model is asked, never one given to an operation; only an item that carries an
/// earlier part on is the part again (a function or an if that reads it to make something else isn't), and a Group, a
/// List or an if holding such a step is; a copy mark names what it copies and lapses when that is no longer so; Edit it in
/// place takes the canonical cut, and moves out no further than it must; a List in a function's body is said on the call.
/// </summary>
public sealed class PartAgainCasesTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node n) => new(n.Id);

    private static Node Box(string name, double l = 40, double w = 20, double h = 10) =>
        Node.Create("part.box", 1, ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h))).WithName(name);

    private static Node Move(string name, Argument shape, double x, double z = 0) =>
        Node.Create("op.move", 1, ("shape", shape), ("by", Literals.Vector(x, 0, z))).WithName(name);

    private static Node List(string name, params Node[] nodes) => Node.Create(Flow.List, 1).WithName(name).WithBlocks(Block.Of("items", nodes));

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Group, 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    private static IReadOnlyList<Node> Items(Graph graph, NodeId list) => [.. graph[list].Block("items")!.Nodes];

    private static List<Notice> Again(IReadOnlyDictionary<NodeId, Value> results) =>
        [.. results.Values.SelectMany(v => v.Warnings).Where(w => w.Code == PartAgain.Code)];

    private static (Node Box, Node Lid, Node Moved, Node Parts, AppState State) TwoParts()
    {
        var box = Box("box");
        var lid = Box("lid", 30, 16, 4);
        var moved = Move("moved", Ref(lid), 50);
        var parts = List("parts", box, lid, moved);
        return (box, lid, moved, parts, AppState.Empty with { Graph = Graph.Of(parts) });
    }

    // ----- B1: a List that is data, given to an operation, is never asked

    [Fact]
    public async Task A_List_of_a_Lofts_sections_or_a_Cuts_tools_is_data_and_never_warned_of()
    {
        // An oval and the oval raised, as a Loft's sections: the Loft is the model, the List its input.
        var oval = SketchNodes.WithText(Node.Create(Flow.Sketch, 1).WithName("oval"), Core.Sketching.Drawing.Rectangle).Sketch!;
        var raised = Move("raised", Ref(oval), 0, 10);
        var sections = List("sections", oval, raised);
        var loft = Node.Create("op.loft", 1, ("sections", Ref(sections))).WithName("loft");
        var lofted = Graph.Of(sections, loft);
        Assert.Empty(PartAgain.Of(lofted, Registry));
        var results = await Run(lofted);
        Assert.IsType<PartValue>(results[loft.Id]);
        Assert.Empty(Again(results));

        // A peg and the peg moved, as a Cut's tools: two holes, not three bodies.
        var plate = Box("plate", 60, 30, 5);
        var peg = Node.Create("part.cylinder", 1, ("diameter", Mm(4)), ("height", Mm(20))).WithName("peg");
        var tools = List("tools", peg, Move("peg2", Ref(peg), 10));
        var cut = Node.Create("op.cut", 1, ("target", Ref(plate)), ("tool", Ref(tools))).WithName("holed");
        var drilled = Graph.Of(plate, tools, cut);
        Assert.Empty(PartAgain.Of(drilled, Registry));
        var drilledResults = await Run(drilled);
        Assert.IsType<PartValue>(drilledResults[cut.Id]);
        Assert.Empty(Again(drilledResults));

        // The same List as the model's end is asked: there both are bodies.
        Assert.Single(PartAgain.Of(Graph.Of(plate, tools), Registry));
    }

    [Fact]
    public async Task A_number_a_sketch_or_a_plane_after_the_List_and_a_number_after_a_Groups_shape_leave_it_the_model_and_warned_of()
    {
        // The model's end is found as the view finds it, past what gives no part, list or group (Gives.Of).
        var number = Node.Create("value.number", 1, ("value", Mm(3))).WithName("count");
        var sketch = SketchNodes.WithText(Node.Create(Flow.Sketch, 1).WithName("next"), Core.Sketching.Drawing.Rectangle).Sketch!;
        var plane = Node.Create("plane.offset", 1).WithName("raised");
        foreach (var after in new[] { number, sketch, plane })
        {
            var (_, _, moved, parts, _) = TwoParts();
            var graph = Graph.Of(parts, after);
            var run = Assert.Single(PartAgain.Of(graph, Registry).Values);
            Assert.Equal(moved.Id, run.Tip);
            Assert.Single(Again(await Run(graph)));
            // And the view agrees, worked out: the List is the model's end.
            Assert.Equal(parts.Id, await End(graph));
        }

        // In a Group, a number after the Move leaves the Move its shape: the List of which the Group is an item shows it.
        var @base = Box("base");
        var lid = Box("lid", 30, 16, 4);
        var held = Group("held", Move("moved", Ref(lid), 50), Node.Create("value.number", 1, ("value", Mm(1))).WithName("n"));
        var grouped = Graph.Of(List("parts", @base, lid, held));
        Assert.Equal([lid.Id, held.Id], Assert.Single(PartAgain.Of(grouped, Registry).Values).Items);

        // The Group itself at the model's end, a number last in it: its List, its shape, is shown.
        var (_, _, tip, inner, _) = TwoParts();
        var design = Group("design", inner, Node.Create("value.number", 1, ("value", Mm(1))).WithName("n2"));
        Assert.Equal(tip.Id, Assert.Single(PartAgain.Of(Graph.Of(design), Registry).Values).Tip);
    }

    // The model's end as the view finds it from results worked out (Shown.End), and as it finds it before (its static
    // rule, Gives.Part, which the warning reads): both asked, and asked to agree.
    private static async Task<NodeId?> End(Graph graph)
    {
        var worked = Commands.WithResults(AppState.Empty with { Graph = graph }, graph, await Run(graph), evaluating: false);
        var before = Shown.End(AppState.Empty with { Graph = graph }, graph.Nodes)?.Id;
        var after = Shown.End(worked, graph.Nodes)?.Id;
        Assert.Equal(after, before);
        return after;
    }

    private static Node Number(string name, double x = 1) => Node.Create("value.number", 1, ("value", Mm(x))).WithName(name);

    private static Node Drawn(string name) => SketchNodes.WithText(Node.Create(Flow.Sketch, 1).WithName(name), Core.Sketching.Drawing.Rectangle).Sketch!;

    private static Node[] PushedNumbers()
    {
        var counts = List("counts", Number("n"));
        return [counts, Node.Create("list.push", 1, ("list", Ref(counts)), ("item", new Literal(new NumberValue(5, Dimension.None)))).WithName("pushed")];
    }

    [Fact]
    public async Task A_List_or_Group_with_no_part_after_the_model_leaves_it_the_model_and_warned_of_and_the_view_agrees_worked_out()
    {
        // Each after parts[box, lid, Move(lid)]: none holds a part, so the List is the model's end, for the view (worked out
        // or not) and the warning alike.
        Func<Node[]>[] afters =
        [
            () => [List("vectors", Node.Create("value.vector", 1, ("x", Mm(1)), ("y", Mm(2)), ("z", Mm(3))).WithName("v"))],
            () => [List("numbers", Number("n"))],
            () => [Group("figures", Number("n"))],
            () => [Group("nothing")],
            () => [List("none")],
            PushedNumbers,
            () => [List("profiles", Drawn("sk"))],
            () => [Group("mixed", Drawn("sk"), Box("off") with { Suppressed = true })],
        ];
        foreach (var after in afters)
        {
            var (_, _, moved, parts, _) = TwoParts();
            var graph = Graph.Of([parts, .. after()]);
            Assert.Equal(parts.Id, await End(graph));
            Assert.Equal(moved.Id, Assert.Single(PartAgain.Of(graph, Registry).Values).Tip);
            Assert.Single(Again(await Run(graph)));
        }
    }

    [Fact]
    public async Task A_List_of_sketches_after_a_box_is_not_the_model_and_not_warned_of()
    {
        // The reverse: the box is what the view shows, so the profiles, a sketch and the sketch moved, are no bodies.
        var b = Box("b");
        var sk = Drawn("sk");
        var profiles = List("profiles", sk, Move("sk2", Ref(sk), 0, 10));
        var graph = Graph.Of(b, profiles);
        Assert.Equal(b.Id, await End(graph));
        Assert.Empty(PartAgain.Of(graph, Registry));
        Assert.Empty(Again(await Run(graph)));
    }

    // What the view shows as the model's end once the graph is worked out (Shown.End on an evaluated state), and whether
    // the run warns of the part twice: the two read one rule (ModelEnd), so they must agree.
    private static async Task<(NodeId? End, int Warned)> Seen(Graph graph)
    {
        var results = await Run(graph);
        var worked = Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
        return (Shown.End(worked, graph.Nodes)?.Id, Again(results).Count);
    }

    private static Function Body(string id, string name, params Node[] nodes) =>
        new($"fn.{id}", name, SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(nodes));

    private static Node If(string name, Argument? from, Node[] then, Node[] otherwise)
    {
        var node = Node.Create(Flow.If, 1, ("condition", new Literal(new BooleanValue(true)))).WithName(name)
                       .WithBlocks(Block.Of("then", then), Block.Of("else", otherwise));
        return from is null ? node : node.WithArgument("from", from);
    }

    [Fact]
    public async Task What_ran_decides_the_end_for_the_view_and_the_warning_alike()
    {
        // Each after parts[box, lid, Move(lid)], giving no part as it ran: the List is the end, the lid warned of.
        Func<(Node[] Nodes, Function[] Functions)>[] afters =
        [
            // A call whose body ends in a sketch and a suppressed box: it gives the sketch.
            () => ([Node.Create("fn.sketchy", 1).WithName("call")], [Body("sketchy", "Sketchy", Drawn("sk"), Box("gone") with { Suppressed = true })]),
            // An if that is true, giving a number, or a sketch, its else a box.
            () => ([If("pick", null, [Number("n")], [Box("b")])], []),
            () => ([If("pick", null, [Drawn("sk")], [Box("b")])], []),
            // The same if in a Group.
            () => ([Group("held", If("pick", null, [Number("n")], [Box("b")]))], []),
            // An if from a number, its then empty: it gives the number.
            () =>
            {
                var n = Number("n");
                return ([n, If("pick", Ref(n), [], [Box("b")])], []);
            },
            // A Repeat of no passes, from a number, its body a box: it gives the number.
            () =>
            {
                var n = Number("n");
                var repeat = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(0, Dimension.None))), ("from", Ref(n))).WithName("again")
                                 .WithBlocks(Block.Of("body", Box("b")));
                return ([n, repeat], []);
            },
        ];
        foreach (var after in afters)
        {
            var (_, _, moved, parts, _) = TwoParts();
            var (nodes, functions) = after();
            var graph = Graph.Of([parts, .. nodes]) with { Functions = SchematiqList.Create(functions) };
            var (end, warned) = await Seen(graph);
            Assert.Equal(parts.Id, end);
            Assert.Equal(1, warned);
            Assert.Contains(PartAgain.Code, (await Run(graph))[moved.Id].Warnings.Select(w => w.Code));
        }
    }

    [Fact]
    public async Task What_ran_decides_too_where_a_part_comes_after_the_List_and_nothing_warns()
    {
        // A call whose body gives a box (a suppressed number or a reference image after it hands nothing on), and a List
        // of a suppressed Move of a part outside, which hands that part on: each the end, the parts not shown, unwarned.
        Func<(Node[] Nodes, Function[] Functions)>[] afters =
        [
            () => ([Node.Create("fn.boxed", 1).WithName("call")], [Body("boxed", "Boxed", Box("b"), Number("n") with { Suppressed = true })]),
            () => ([Node.Create("fn.pictured", 1).WithName("call")], [Body("pictured", "Pictured", Box("b"), Node.Create(BuiltIn.ImportImageId, 1).WithName("picture"))]),
            () =>
            {
                var outside = Box("outside", 5, 5, 5);
                return ([outside, List("later", Move("shifted", Ref(outside), 80) with { Suppressed = true })], []);
            },
        ];
        foreach (var after in afters)
        {
            var (_, _, _, parts, _) = TwoParts();
            var (nodes, functions) = after();
            var graph = Graph.Of([parts, .. nodes]) with { Functions = SchematiqList.Create(functions) };
            var (end, warned) = await Seen(graph);
            Assert.Equal(nodes[^1].Id, end);
            Assert.Equal(0, warned);
        }
    }

    [Fact]
    public async Task A_suppressed_Push_of_numbers_after_the_model_is_not_the_views_end()
    {
        // Off, it hands on the list of numbers it was given, which holds no part: the parts List stays the end, warned of.
        var (_, _, _, parts, _) = TwoParts();
        var counts = List("counts", Number("n"));
        var push = Node.Create("list.push", 1, ("list", Ref(counts)), ("item", new Literal(new NumberValue(5, Dimension.None)))).WithName("pushed") with { Suppressed = true };
        var graph = Graph.Of(parts, counts, push);
        var (end, warned) = await Seen(graph);
        Assert.Equal(parts.Id, end);
        Assert.Equal(1, warned);
    }

    [Fact]
    public void An_empty_or_blank_copy_mark_in_a_file_is_refused()
    {
        var (_, _, moved, _, s) = TwoParts();
        foreach (var blank in new[] { "", " " })
        {
            var file = GraphFile.Write(s.Graph.Replace(s.Graph[moved.Id] with { CopyOf = new NodeId("x") }))
                                .Replace("\"copy\": \"x\"", $"\"copy\": \"{blank}\"", StringComparison.Ordinal);
            var refused = Assert.Throws<GraphFileException>(() => GraphFile.Read(file));
            Assert.Contains("\"copy\" must name the node it is a copy of", refused.Message, StringComparison.Ordinal);
        }
    }

    // ----- Also 1 and 5: carried on, not merely read

    private static Function LidFor() =>
        new("fn.lidfor", "LidFor", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)),
            SchematiqList.Create(Box("made", 30, 16, 4))); // reads nothing of it: a new lid

    private static Function Raise() =>
        new("fn.raise", "Raise", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)),
            SchematiqList.Create(Node.Create("op.move", 1, ("shape", new Input("shape")), ("by", Literals.Vector(0, 0, 10))).WithName("up")));

    [Fact]
    public async Task A_function_or_an_if_that_makes_something_else_is_silent_and_one_that_carries_the_part_on_is_named_for_what_it_is()
    {
        var box = Box("box");
        var made = Node.Create("fn.lidfor", 1, ("shape", Ref(box))).WithName("cover");
        var graph = Graph.Of(List("parts", box, made)) with { Functions = SchematiqList.Create(LidFor(), Raise()) };
        Assert.Empty(PartAgain.Of(graph, Registry));
        Assert.Empty(Again(await Run(graph)));

        // An if given the box, whose branch makes something else (and whose empty branch would give the box): not surely
        // the box again, so silent.
        var other = Box("other", 5, 5, 5);
        var choose = Node.Create(Flow.If, 1, ("from", Ref(box))).WithName("choose").WithBlocks(Block.Of("then", other), Block.Of("else"));
        Assert.Empty(PartAgain.Of(Graph.Of(List("parts", box, choose)), Registry));

        // A call whose body carries its input on is the box again, named as a call.
        var up = Node.Create("fn.raise", 1, ("shape", Ref(box))).WithName("up");
        var raised = Graph.Of(List("parts", box, up)) with { Functions = SchematiqList.Create(Raise()) };
        var warning = Assert.Single(Again(await Run(raised)));
        Assert.StartsWith("box appears twice in parts: as item 1, and as item 2, up, a call of Raise on it.", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_Group_a_List_and_an_if_holding_a_Move_of_an_earlier_part_are_the_part_again()
    {
        foreach (var wrap in new Func<Node, Node>[]
                 {
                     m => Group("held", m),
                     m => List("held", m),
                     m => Node.Create(Flow.If, 1).WithName("held").WithBlocks(Block.Of("then", m), Block.Of("else")),
                 })
        {
            var @base = Box("base");
            var lid = Box("lid", 30, 16, 4);
            var holder = wrap(Move("moved", Ref(lid), 50));
            var run = Assert.Single(PartAgain.Of(Graph.Of(List("parts", @base, lid, holder)), Registry).Values);
            Assert.Equal([lid.Id, holder.Id], run.Items);
        }
    }

    // ----- B2: a copy mark names what it copies, and lapses when that is no longer so

    [Fact]
    public async Task Duplicate_then_delete_the_original_and_the_copy_is_warned_of_again_in_the_same_words()
    {
        var (_, _, moved, parts, s) = TwoParts();
        var said = Assert.Single(Again(await Run(s.Graph))).Message;
        var duplicated = Commands.Duplicate(s, Registry, moved.Id);
        var copy = Items(duplicated.Graph, parts.Id)[3];
        Assert.Equal(moved.Id, copy.CopyOf);
        Assert.Single(Again(await Run(duplicated.Graph))); // moved only

        var deleted = Commands.DeleteNode(duplicated, moved.Id, Registry);
        Assert.Null(deleted.Graph.Find(moved.Id));
        Assert.Equal(moved.Id, deleted.Graph[copy.Id].CopyOf); // the mark is kept, and lapses
        Assert.False(PartAgain.MarkHolds(deleted.Graph, Registry, copy.Id));
        var again = Assert.Single(Again(await Run(deleted.Graph)));
        Assert.Equal(said.Replace("moved", copy.Name!, StringComparison.Ordinal), again.Message);
    }

    [Fact]
    public async Task Copy_paste_then_delete_the_original_and_the_pasted_one_is_warned_of_again()
    {
        var (_, _, moved, parts, s) = TwoParts();
        var (pasted, _) = Commands.Paste(s with { Selected = moved.Id }, Registry, Clip.Of(s.Graph, moved.Id)!);
        var copy = Items(pasted.Graph, parts.Id)[3];
        Assert.Equal(moved.Id, copy.CopyOf);
        var deleted = Commands.DeleteNode(pasted, moved.Id, Registry);
        Assert.Contains(Again(await Run(deleted.Graph)), w => w.Message.Contains(copy.Name!, StringComparison.Ordinal));

        // Pasted into another document, where its original isn't, it is no copy kept.
        var elsewhere = TwoParts().State;
        var lastThere = Items(elsewhere.Graph, elsewhere.Graph.Nodes[0].Id)[2].Id;
        var (there, _) = Commands.Paste(elsewhere with { Selected = lastThere }, Registry, Clip.Of(s.Graph, moved.Id)!);
        Assert.All(Items(there.Graph, there.Graph.Nodes[0].Id), n => Assert.False(n.Copy));
    }

    [Fact]
    public async Task A_kept_copy_whose_base_changes_to_another_part_is_warned_of_again()
    {
        var (box, _, moved, _, s) = TwoParts();
        var kept = Commands.KeepAsCopy(s, Registry, moved.Id, copy: true);
        Assert.Empty(Again(await Run(kept.Graph)));
        var rebased = Commands.SetArgument(kept, moved.Id, "shape", Ref(box), Registry);
        var warning = Assert.Single(Again(await Run(rebased.Graph)));
        Assert.StartsWith("box appears twice in parts", warning.Message, StringComparison.Ordinal);
        // Answered again, it names the box.
        var answered = Commands.KeepAsCopy(rebased, Registry, moved.Id, copy: true);
        Assert.Equal(box.Id, answered.Graph[moved.Id].CopyOf);
        Assert.Empty(Again(await Run(answered.Graph)));
    }

    [Fact]
    public async Task A_copy_mark_naming_a_node_the_file_hasnt_got_is_read_and_warns()
    {
        var (_, _, moved, _, s) = TwoParts();
        var file = GraphFile.Write(s.Graph.Replace(s.Graph[moved.Id] with { CopyOf = new NodeId("gone") }));
        Assert.Contains("\"copy\": \"gone\"", file);
        var opened = GraphFile.Read(file);
        Assert.Equal(new NodeId("gone"), opened[moved.Id].CopyOf);
        Assert.Single(Again(await Run(opened)));
        Assert.Equal(file, GraphFile.Write(opened));
    }

    // ----- Also 2: edit in place, the canonical cut, and no further out than it must

    [Fact]
    public async Task The_canonical_cut_is_edited_in_place_keeping_its_own_slot()
    {
        // [plate, peg, holed = Cut(plate, peg)]: from the plate's slot the cut couldn't see the peg, so it keeps its own.
        var plate = Box("plate", 40, 40, 5);
        var peg = Node.Create("part.cylinder", 1, ("diameter", Mm(6)), ("height", Mm(20))).WithName("peg");
        var holed = Node.Create("op.cut", 1, ("target", Ref(plate)), ("tool", Ref(peg))).WithName("holed");
        var parts = List("parts", plate, peg, holed);
        var s = AppState.Empty with { Graph = Graph.Of(parts) };
        var before = await Run(s.Graph);
        var after = Commands.EditInPlace(s, Registry, holed.Id);
        Assert.Null(after.Refusal);
        Assert.Equal([peg.Id, holed.Id], Items(after.Graph, parts.Id).Select(n => n.Id));
        Assert.Equal("plate", after.Graph[holed.Id].Name);
        Assert.Equal("plate_drawn", after.Graph.Nodes[0].Name);
        Assert.Contains("where holed was, as from plate's place it couldn't see what it uses", after.Told!.Said);
        Assert.Contains("Nothing else uses anything different.", after.Told!.Said);
        var now = await Run(after.Graph);
        Assert.Empty(Again(now));
        Assert.Equal(Assert.IsType<PartValue>(before[holed.Id]).Part.Volume, Assert.IsType<PartValue>(now[holed.Id]).Part.Volume, 6);
    }

    [Fact]
    public void A_part_using_a_member_of_the_Group_round_its_List_moves_out_only_to_before_the_List()
    {
        var slab = Box("slab", 40, 40, 5);
        var pin = Node.Create("part.cylinder", 1, ("diameter", Mm(6)), ("height", Mm(20))).WithName("pin");
        var plate = Node.Create("op.cut", 1, ("target", Ref(slab)), ("tool", Ref(pin))).WithName("plate");
        var moved = Move("moved", Ref(plate), 50);
        var parts = List("parts", plate, moved);
        var design = Group("design", pin, parts);
        var s = AppState.Empty with { Graph = Graph.Of(slab, design) };
        var after = Commands.EditInPlace(s, Registry, moved.Id);
        Assert.Null(after.Refusal);
        var drawn = after.Graph.Find(plate.Id)!;
        Assert.Equal(design.Id, drawn.Owners[^1].Owner.Id); // in design, before parts, where pin is seen
        Assert.Equal("plate_drawn", drawn.Node.Name);
        Assert.Equal([moved.Id], Items(after.Graph, parts.Id).Select(n => n.Id));
    }

    // ----- Also 4: a List in a function's body is said on the call

    [Fact]
    public async Task A_List_in_a_functions_body_is_said_on_the_call_in_the_problems_list()
    {
        var box = Box("box");
        var body = List("parts", box, Move("moved", Ref(box), 50));
        var f = new Function("fn.pair", "Pair", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(body));
        var call = Node.Create("fn.pair", 1).WithName("pair");
        var graph = Graph.Of(call) with { Functions = SchematiqList.Create(f) };
        var s = Commands.WithResults(AppState.Empty with { Graph = graph }, graph, await Run(graph), evaluating: false);
        var problem = Assert.Single(Problems.Of(s).Items, p => p.Code == PartAgain.Code);
        Assert.Equal(call.Id, problem.Node);
        Assert.StartsWith("In Pair's body: box appears twice in parts", problem.Message, StringComparison.Ordinal);
    }

    // ----- Also 3: the kept files hold the warning, and its answer

    [Fact]
    public async Task The_kept_files_hold_the_warning_and_the_copy_kept()
    {
        string Kept(string name)
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                var path = Path.Combine(dir.FullName, "tests", "files", "4", "problems", name);
                if (File.Exists(path))
                {
                    return path;
                }
            }

            throw new FileNotFoundException(name);
        }

        var warned = GraphFile.Read(await File.ReadAllTextAsync(Kept("part-again-in-a-list.swarf"), TestContext.Current.CancellationToken));
        Assert.StartsWith("lid appears twice in parts", Assert.Single(Again(await Run(warned))).Message, StringComparison.Ordinal);
        var kept = GraphFile.Read(await File.ReadAllTextAsync(Kept("part-kept-as-a-copy-in-a-list.swarf"), TestContext.Current.CancellationToken));
        Assert.Contains(kept.EveryNode(), n => n.Copy);
        Assert.Empty(Again(await Run(kept)));
    }
}
