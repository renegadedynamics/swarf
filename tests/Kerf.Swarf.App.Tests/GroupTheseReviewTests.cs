using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Tests;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.App.Tests.GroupCheck;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The independent review's cases of Group these and Ungroup (23 November 2026), kept: each grouped run held by
/// <see cref="GroupCheck"/> to everything a maker sees, and Ungroup back to the file. The cases that found faults (B1, B2,
/// N1, N4, N5, N6, N7) assert what is now so.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(40, "Every run of each kept file grouped, exported and print checked, threads worked out again for each: 10 minutes in all (24 November 2026).")]
public sealed class GroupTheseReviewTests(ITestOutputHelper output)
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private async Task Expect(string label, Graph g, params NodeId[] ids)
    {
        var (plan, problems) = await Check(g, ids);
        output.WriteLine($"== {label}: {(plan.Refused ?? plan.Note)}");
        if (plan.Graph is { } after)
        {
            foreach (var c in plan.Rewritten)
            {
                output.WriteLine($"   {Telling.Name(after, c.Node)}.{c.Parameter}: {Expressions.Write(g, c.Node, c.Was!)} -> {Expressions.Write(after, c.Node, c.Now!)}");
            }
        }

        foreach (var p in problems)
        {
            output.WriteLine("   PROBLEM " + p);
        }

        Assert.True(problems.Count == 0, label + ": " + string.Join("\n", problems));
    }

    // Group these planned from the graph's own results.
    private static async Task<Grouped> Plan(Graph g, IReadOnlyList<NodeId> ids) => Grouping.These(g, R, ids, (await Known(g)).Results);

    // Problems written out and failed on.
    private void None(string label, IEnumerable<string> problems)
    {
        var list = problems.Where(p => !p.StartsWith("(C# before", StringComparison.Ordinal)).ToList();
        foreach (var p in list)
        {
            output.WriteLine("   PROBLEM " + label + ": " + p);
        }

        Assert.True(list.Count == 0, label + ": " + string.Join("\n", list));
    }

    private static Node Number(string? name, Argument value) => Node.Create("value.number", 1, ("value", value)).WithName(name);

    private static Call Times(Argument a, Argument b) => new("math.multiply", 1, Node.Args(("a", a), ("b", b)));

    private static Node Cut(string? name, Argument target, Argument tool) => Node.Create("op.cut", 1, ("target", target), ("tool", tool)).WithName(name);

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Group, 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    private static Node List(string name, params Node[] nodes) => Node.Create(Flow.List, 1).WithName(name).WithBlocks(Block.Of("items", nodes));

    private static Selector Faces(Argument of, string steps) => new(Selects.Faces, of, SelectorSteps.Parse(steps), null);

    private static Selector Edges(Argument of, string steps) => new(Selects.Edges, of, SelectorSteps.Parse(steps), null);

    private static Node Fillet(string? name, Selector edges, double r = 1) => Node.Create("op.fillet", 1, ("edges", edges), ("radius", Mm(r))).WithName(name);

    // ----- 1. References after grouping

    [Fact]
    public async Task A_property_a_face_selector_an_edge_and_a_plane_of_a_wrapped_node()
    {
        var plate = Box("plate", 30, 20, 6);
        var pin = Node.Create("part.cylinder", 1, ("diameter", Mm(3)), ("height", Mm(20))).WithName("pin");
        var cut = Cut("cut1", Ref(plate), Ref(pin));
        var top = Node.Create("select.faces", 1, ("select", Faces(Ref(cut), ".GroupBy(Axis.Z).Last()"))).WithName("top");
        var plane = Node.Create("plane.of-face", 1, ("face", Faces(Ref(plate), ".GroupBy(Axis.Z).Last()"))).WithName("plane1");
        var eased = Fillet("eased", Edges(Ref(cut), ".GroupBy(Axis.Z).Last()"), 0.5);
        var g = Graph.Of(plate, pin, cut, top, plane, eased);
        await Expect("selector of the shape node, of a middle node, fillet after", g, plate.Id, pin.Id, cut.Id);
    }

    [Fact]
    public async Task A_made_by_step_reaching_into_the_group()
    {
        var plate = Box("plate", 30, 20, 6);
        var pin = Node.Create("part.cylinder", 1, ("diameter", Mm(3)), ("height", Mm(20))).WithName("pin");
        var cut = Cut("cut1", Ref(plate), Ref(pin));
        var moved = Move("moved", Ref(cut), 2);
        var madeBy = new Selector(Selects.Edges, Ref(moved), SelectorSteps.Of([new MadeByStep(Ref(cut))]), null);
        var eased = Fillet("eased", madeBy, 0.5);
        var g = Graph.Of(plate, pin, cut, moved, eased);
        await Expect("made-by of the shape node (cut1), selector of moved", g, plate.Id, pin.Id, cut.Id);
        await Expect("made-by of a node in the middle (plate)", Graph.Of(plate, pin, cut, moved,
            Fillet("eased", new Selector(Selects.Edges, Ref(moved), SelectorSteps.Of([new MadeByStep(Ref(plate))]), null), 0.5)), plate.Id, pin.Id);
        // The selector's Of the group's shape and its maker the same node.
        var same = new Selector(Selects.Edges, Ref(cut), SelectorSteps.Of([new MadeByStep(Ref(cut))]), null);
        await Expect("made-by and Of both the shape node", Graph.Of(plate, pin, cut, Fillet("eased", same, 0.5)), plate.Id, pin.Id, cut.Id);
    }

    [Fact]
    public async Task A_number_and_a_choice_inside_used_by_an_expression_outside()
    {
        var width = Number("width", Mm(30));
        var plate = Node.Create("part.box", 1, ("length", Ref(width)), ("width", Mm(10)), ("height", Mm(5))).WithName("plate");
        var twice = Number("twice", Times(Ref(width), Plain(2)));
        var other = Node.Create("part.box", 1, ("length", Times(Ref(width), Plain(0.5))), ("width", Mm(10)), ("height", Mm(5))).WithName("other");
        var g = Graph.Of(width, plate, twice, other);
        await Expect("width*2 outside", g, width.Id, plate.Id);
        // An unnamed number used in an expression, then grouped alone with a shape.
        var n = Number(null, Mm(7));
        var box = Box("box", 10);
        var user = Node.Create("part.box", 1, ("length", Times(Ref(n), Plain(3))), ("width", Mm(10)), ("height", Mm(5))).WithName("user");
        await Expect("unnamed number in expression", Graph.Of(n, box, user), n.Id, box.Id);
    }

    [Fact]
    public async Task A_function_whose_body_is_grouped_called_from_several_places()
    {
        var a = Node.Create("op.move", 1, ("shape", new Input("part")), ("by", Literals.Vector(1, 0, 0))).WithName("a");
        var b = Move("b", Ref(a), 0, 2);
        var c = Move("c", Ref(b), 0, 0, 3);
        var function = new Function("fn.shift", "Shift", SchematiqList.Create(new FunctionInput("part", ValueKind.Part)), SchematiqList.Create(a, b, c));
        var plate = Box("plate");
        var pin = Node.Create("part.cylinder", 1, ("diameter", Mm(3)), ("height", Mm(20))).WithName("pin");
        var one = Node.Create("fn.shift", 1, ("part", Ref(plate))).WithName("one");
        var two = Node.Create("fn.shift", 1, ("part", Ref(pin))).WithName("two");
        var three = Node.Create("fn.shift", 1, ("part", Ref(one))).WithName("three");
        var joined = Node.Create("op.join", 1, ("target", Ref(three)), ("tool", Ref(two))).WithName("joined");
        var g = Graph.Of(plate, pin, one, two, three, joined) with { Functions = SchematiqList.Create(function) };
        await Expect("function body [a, b]", g, a.Id, b.Id);
        await Expect("function body [a]", g, a.Id);
        // A call's input given the group (its Part input takes the group's shape).
        await Expect("top [plate] used by a call's Part input", g, plate.Id);
        await Expect("top [plate, pin, one] where one is a call, the shape", g, plate.Id, pin.Id, one.Id);
    }

    [Fact]
    public async Task A_loop_whose_body_is_grouped()
    {
        var plate = Box("plate", 30, 20, 6);
        var loop = Node.Create(Flow.Repeat, 1, ("count", Plain(3)), ("from", Ref(plate))).WithName("loop");
        var x = Number("x", Times(new LoopVariable(loop.Id), Mm(5)));
        var m1 = Node.Create("op.move", 1, ("shape", Ref(loop)), ("by", new Call("value.vector", 1, Node.Args(("x", Ref(x)), ("y", Mm(0)), ("z", Mm(0)))))).WithName("m1");
        var m2 = Move("m2", Ref(m1), 0, 1);
        var m3 = Move("m3", Ref(m2), 0, 0, 1);
        loop = loop.WithBlocks(Block.Of("body", x, m1, m2, m3));
        var after = Move("after", Ref(loop), 5);
        var g = Graph.Of(plate, loop, after);
        await Expect("loop body [x]", g, x.Id);
        await Expect("loop body [x, m1]", g, x.Id, m1.Id);
        await Expect("loop body [m1, m2] (m1 uses the loop's running result)", g, m1.Id, m2.Id);
        await Expect("loop body [x, m1, m2]", g, x.Id, m1.Id, m2.Id);
    }

    [Fact]
    public async Task An_ifs_branch_grouped_its_from_used_inside()
    {
        var plate = Box("plate", 30, 20, 6);
        var yes = Node.Create("value.boolean", 1, ("value", new Literal(new BooleanValue(true)))).WithName("yes");
        var choose = Node.Create(Flow.If, 1, ("condition", Ref(yes)), ("from", Ref(plate))).WithName("choose");
        var a = Move("a", Ref(choose), 2);
        var b = Move("b", Ref(a), 0, 3);
        var c = Move("c", Ref(b), 0, 0, 1);
        choose = choose.WithBlocks(Block.Of("then", a, b, c), Block.Of("else"));
        var g = Graph.Of(plate, yes, choose, Move("after", Ref(choose)));
        await Expect("if branch [a, b]", g, a.Id, b.Id);
    }

    [Fact]
    public async Task Nested_group_these_and_inside_a_group_and_back()
    {
        var plate = Box("plate");
        var boss = Box("boss", 4);
        var pin = Node.Create("part.cylinder", 1, ("diameter", Mm(3)), ("height", Mm(20))).WithName("pin");
        var cut = Cut("cut1", Ref(plate), Ref(pin));
        var moved = Move("moved", Ref(cut));
        var useBoss = Move("useBoss", Ref(boss));
        var g = Graph.Of(plate, boss, pin, cut, moved, useBoss);
        var first = await Plan(g, [plate.Id, boss.Id]);
        Assert.Null(first.Refused);
        // group1 then group that group with its neighbour.
        var g1 = first.Graph!;
        await Expect("[group1, pin] after [plate, boss]", g1, first.Group!.Value, pin.Id);
        var second = await Plan(g1, [first.Group!.Value, pin.Id]);
        var g2 = second.Graph!;
        output.WriteLine(GraphFile.Write(g2).Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        // Against the original graph, the twice-grouped graph.
        None("twice", await Differences(g, g2, new HashSet<NodeId>()));
        None("twice, C#", Code(g, g2, (await Known(g)).Results));

        // Back: ungroup the outer, then the inner.
        var u1 = Grouping.Ungroup(g2, R, second.Group!.Value);
        Assert.Null(u1.Refused);
        var u2 = Grouping.Ungroup(u1.Graph!, R, first.Group!.Value);
        Assert.Null(u2.Refused);
        Assert.Equal(GraphFile.Write(g), GraphFile.Write(u2.Graph!));
        // Ungroup the inner first (it is now inside group2), then the outer.
        var v1 = Grouping.Ungroup(g2, R, first.Group!.Value);
        output.WriteLine("inner first: " + (v1.Refused ?? v1.Note));
        if (v1.Graph is { } vg)
        {
            var v2 = Grouping.Ungroup(vg, R, second.Group!.Value);
            output.WriteLine("then outer: " + (v2.Refused ?? v2.Note));
            if (v2.Graph is { } wg)
            {
                Assert.Equal(GraphFile.Write(g), GraphFile.Write(wg));
            }
        }

        // Inside a group drawn by hand, used from outside by its shape and by a path.
        var lid = Group("lid", Box("body"), Box("knob", 3), Cut("shaped", Ref(plate), Ref(pin)));
        var bodyId = lid.Blocks[0].Nodes[0].Id;
        var knobId = lid.Blocks[0].Nodes[1].Id;
        var h = Graph.Of(plate, pin, lid, Move("onlid", Ref(lid)), Move("onknob", Path(lid, new NameStep("knob"))), Move("onbody", Path(lid, new NameStep("body"))));
        await Expect("inside lid [body, knob]", h, bodyId, knobId);
    }

    [Fact]
    public async Task Name_clashes()
    {
        // A node outside already called group1.
        var taken = Box("group1", 7);
        var plate = Box("plate");
        var boss = Box("boss", 4);
        var g = Graph.Of(taken, plate, boss, Move("m", Ref(boss)), Move("p", Ref(plate)));
        var (plan, _) = await Check(g, [plate.Id, boss.Id]);
        output.WriteLine("named: " + plan.Graph![plan.Group!.Value].Name);
        Assert.NotEqual("group1", plan.Graph![plan.Group!.Value].Name);
        await Expect("outside already group1", g, plate.Id, boss.Id);

        // An unnamed node named on the way with a name an outer node has, while a node inside uses that outer node.
        var box1 = Box("box1", 9);
        var u = Box(null, 3);
        var cut = Cut("cut1", Ref(box1), Ref(u));
        var after = Move("after", Ref(u));
        var h = Graph.Of(box1, u, cut, after);
        var (p2, problems) = await Check(h, [u.Id, cut.Id]);
        None("clash", problems);
        var grouped = p2.Graph!;
        // N4: the name given on the way is free outside too, so Ungroup renames nothing.
        Assert.NotEqual("box1", grouped[u.Id].Name);
        Assert.DoesNotContain("Renamed", Grouping.Ungroup(grouped, R, p2.Group!.Value).Note ?? "");
        output.WriteLine($"named on the way: {grouped[u.Id].Name}; cut1's target reads \"{Expressions.Write(grouped, cut.Id, grouped[cut.Id].Arguments["target"])}\"; tool \"{Expressions.Write(grouped, cut.Id, grouped[cut.Id].Arguments["tool"])}\"");
        // What the inspector shows for the cut's target, typed back in, is what it was.
        var target = grouped[cut.Id].Arguments["target"];
        var text = Expressions.Write(grouped, cut.Id, target);
        var parameter = R.Find("op.cut")!.Parameter("target")!;
        var read = Typing.Read(grouped, grouped[cut.Id], parameter, text);
        output.WriteLine($"read back: {read.Argument} ({read.Problem})");
        Assert.Equal(target, read.Argument);
    }

    [Fact]
    public async Task Grouping_then_renaming_the_group_then_ungroup()
    {
        var plate = Box("plate");
        var boss = Box("boss", 4);
        var g = Graph.Of(plate, boss, Move("m", Ref(boss)), Move("p", Ref(plate)));
        var plan = await Plan(g, [plate.Id, boss.Id]);
        var renamed = plan.Graph!.Replace(plan.Graph![plan.Group!.Value].WithName("housing"));
        var back = Grouping.Ungroup(renamed, R, plan.Group!.Value);
        Assert.Null(back.Refused);
        Assert.Equal(GraphFile.Write(g), GraphFile.Write(back.Graph!));
        // Rename a node inside, then ungroup: the path by its old name?
        var inside = plan.Graph!.Replace(plan.Graph![plate.Id].WithName("slab"));
        output.WriteLine("p's shape after renaming plate inside: " + Expressions.Write(inside, g.Nodes[3].Id, inside[g.Nodes[3].Id].Arguments["shape"]));
        var back2 = Grouping.Ungroup(inside, R, plan.Group!.Value);
        output.WriteLine("ungroup after renaming inside: " + (back2.Refused ?? back2.Note));
    }

    [Fact]
    public async Task Edit_inside_then_ungroup_and_undo_redo_then_ungroup()
    {
        var plate = Box("plate");
        var boss = Box("boss", 4);
        var m = Move("m", Ref(boss));
        var p = Move("p", Ref(plate));
        var g = Graph.Of(plate, boss, m, p);
        var s = await Known(g);
        var grouped = Commands.GroupThese(Selecting.Nodes(s, [plate.Id, boss.Id]), R, [plate.Id, boss.Id]);
        var group = grouped.Selected!.Value;
        // Edit inside: boss's length.
        var edited = Commands.SetArgument(grouped, boss.Id, "length", Mm(11), R);
        var back = Commands.Ungroup(Commands.Select(edited, group), R);
        Assert.Null(back.Refusal);
        var expected = g.Replace(g[boss.Id].WithArgument("length", Mm(11)));
        Assert.Equal(GraphFile.Write(expected), GraphFile.Write(back.Graph));
        // Undo, redo, ungroup.
        var undone = Commands.Undo(grouped);
        var redone = Commands.Redo(undone);
        var back2 = Commands.Ungroup(Commands.Select(redone, group), R);
        Assert.Null(back2.Refusal);
        Assert.Equal(GraphFile.Write(g), GraphFile.Write(back2.Graph));
    }

    [Fact]
    public async Task Ungroup_of_a_group_drawn_by_hand_with_paths_and_a_function_input()
    {
        var body = Box("body");
        var knob = Box("knob", 3);
        var lid = Group("lid", body, knob);
        var plate = Box("plate");
        var g = Graph.Of(plate, lid, Move("onknob", Path(lid, new NameStep("knob"))), Move("onbody", Path(lid, new NameStep("body"))), Move("onlid", Ref(lid)), Box("last"));
        var s = Commands.Select(await Known(g), lid.Id);
        var plan = Commands.PlanUngroup(s, R);
        output.WriteLine("by hand: " + (plan.Refused ?? plan.Note));
        Assert.Null(plan.Refused);
        None("by hand", await Differences(g, plan.Graph!, new HashSet<NodeId>([lid.Id])));
        None("by hand, C#", Code(g, plan.Graph!, s.Results));

        // A group used as a function's group input: refused.
        var use = Node.Create("op.move", 1, ("shape", new PathReference(new Input("g"), SchematiqList.Create<PathStep>(new NameStep("knob")))), ("by", Literals.Vector(1, 0, 0))).WithName("use");
        var function = new Function("fn.knobbed", "Knobbed", SchematiqList.Create(new FunctionInput("g", ValueKind.Group)), SchematiqList.Create(use));
        var call = Node.Create("fn.knobbed", 1, ("g", Ref(lid))).WithName("called");
        var h = Graph.Of(plate, lid, call, Box("last")) with { Functions = SchematiqList.Create(function) };
        var refused = Commands.PlanUngroup(Commands.Select(await Known(h), lid.Id), R);
        output.WriteLine("function input: " + (refused.Refused ?? refused.Note));
        Assert.NotNull(refused.Refused);
        // Group these on [lid, plate]: the call's group input.
        await Expect("group [plate, lid] where lid is a function's group input", h, plate.Id, lid.Id);
    }

    [Fact]
    public async Task Ungroup_where_inner_names_clash_with_outer_ones()
    {
        var body = Box("body");
        var other = Box("body", 6);
        var inner = Group("inner", Box("body", 2));
        var nested = inner.Blocks[0].Nodes[0];
        var lid = Group("lid", other, inner);
        var on = Move("on", Path(lid, new NameStep("inner"), new NameStep("body")));
        var on2 = Move("on2", Path(lid, new NameStep("body")));
        // Inside lid, a node uses the outer body.
        var g = Graph.Of(body, lid, on, on2, Box("last"));
        var plan = Grouping.Ungroup(g, R, lid.Id);
        output.WriteLine("clash: " + (plan.Refused ?? plan.Note));
        None("ungroup's clash", await Differences(g, plan.Graph!, new HashSet<NodeId>([lid.Id])));

        // Group the outer body back in with the inner? Group [body] alone while a name body2 exists.
        Assert.NotNull(nested);
    }

    // ----- 2. Place against and threads, a reference image

    private const string EveryRun = "every run";

    /// <summary>The threaded kept files whose runs are the slow suite's (<see cref="SlowSuite"/>) but for the last node
    /// alone: the M8 bolt's thirteen took 6 minutes of the whole run's 15, 19 to 43 s each on a loaded machine (25 November
    /// 2026). Its Thread grouped on its own stays, exported and print checked as the graph's result; and the other threaded
    /// files keep every run (operations/op.thread, an external thread too, and the threaded holes: an M5, an M4 blind and a
    /// left-hand custom one), so each check made of a grouped thread is made in the ordinary run, of fewer runs.</summary>
    private static readonly HashSet<string> SlowLater = new(StringComparer.Ordinal) { "holes/thread-an-m8-bolt.swarf" };

    /// <summary>
    /// The cases: each kept file picked, every run of it in one; but a threaded file's each run a case of its own, as each
    /// run works the thread out again several times over, and all of an M8 bolt's runs in one case took six and a half
    /// minutes (24 November 2026), past the run's two-minute hang limit. A run is named by its nodes' ids. The M8 bolt keeps
    /// only its Thread alone in the ordinary run (<see cref="SlowLater"/>).
    /// </summary>
    public static TheoryData<string, string> KeptFiles()
    {
        var root = ExportSweep.Root();
        var pick = Environment.GetEnvironmentVariable("ZZ_FILES") is { Length: > 0 } f ? f.Split(',') : ["holes/", "place", "imports/", "operations/import.image", "operations/op.thread", "suppressed/", "selectors/made-by", "print/"];
        var data = new TheoryData<string, string>();
        foreach (var x in ExportSweep.KeptFiles(root).Where(x => pick.Any(p => x.Contains(p, StringComparison.Ordinal))))
        {
            if (!ExportSweep.Threaded(root, x))
            {
                data.Add(x, EveryRun);
                continue;
            }

            var graph = GraphFile.Read(File.ReadAllText(System.IO.Path.Combine(root, x)));
            var runs = Runs(graph);
            foreach (var run in SlowSuite.On || !SlowLater.Contains(x) ? runs : runs.Where(r => r.SequenceEqual([graph.Nodes[^1].Id])))
            {
                data.Add(x, string.Join(" ", run.Select(id => id.Value)));
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(KeptFiles))]
    public async Task Kept_files_every_run_exports_and_print_checks(string file, string which)
    {
        var root = ExportSweep.Root();
        var problems = new List<string>();
        int runs = 0, grouped = 0;
        var graph = GraphFile.Read(await File.ReadAllTextAsync(System.IO.Path.Combine(root, file), Token));
        foreach (var run in Runs(graph).Where(r => which == EveryRun || string.Join(" ", r.Select(id => id.Value)) == which))
        {
            runs++;
            var top = graph.Nodes.Any(n => n.Id == run[0]);
            var last = top && run.Contains(graph.Nodes[^1].Id);
            var (plan, found) = await Check(graph, run, exports: last, print: last && run.Length == 1);
            if (plan.Refused is not null)
            {
                continue;
            }

            grouped++;
            foreach (var p in found.Where(p => !p.StartsWith("(C# before", StringComparison.Ordinal)))
            {
                problems.Add($"{file} [{string.Join(" ", run.Select(id => graph.Find(id)!.Node.Name ?? graph.Find(id)!.Node.Operation))}]: {p}");
            }
        }

        output.WriteLine($"{file}, {which}: {runs} runs, {grouped} grouped, {problems.Count} problems");
        Assert.True(runs > 0, $"No run of {file} is {which}.");
        foreach (var p in problems)
        {
            output.WriteLine("KEPT " + p.Replace("\n", " ", StringComparison.Ordinal));
        }

        Assert.Empty(problems);
    }

    private static IEnumerable<NodeId[]> Runs(Graph graph)
    {
        var blocks = new List<IReadOnlyList<Node>> { graph.Nodes };
        blocks.AddRange(graph.Functions.Select(f => (IReadOnlyList<Node>)f.Body));
        foreach (var node in graph.EveryNode().Where(n => n.Operation != Flow.Sketch))
        {
            blocks.AddRange(node.Blocks.Select(b => (IReadOnlyList<Node>)b.Nodes));
        }

        foreach (var nodes in blocks.Where(b => b.Count > 0))
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var length in new[] { 1, 2, 3, nodes.Count })
            {
                for (var i = 0; i + length <= nodes.Count; i++)
                {
                    var run = nodes.Skip(i).Take(length).Select(n => n.Id).ToArray();
                    if (seen.Add(string.Join(",", run.Select(r => r.Value))))
                    {
                        yield return run;
                    }
                }
            }
        }
    }

    [Fact]
    public async Task The_face_on_the_bed_picked_on_a_node_before_the_last()
    {
        var plate = Box("plate", 30, 20, 6);
        var turned = Node.Create("op.rotate", 1, ("shape", Ref(plate)), ("angle", new Literal(new NumberValue(90, Dimension.Angle)))).WithName("turned");
        var s = await Known(Graph.Of(plate, turned));
        var printed = PrintFace.Printed(s)!.Value.Shape;
        // The face facing −Y on the turned plate.
        var faces = printed.Faces();
        var index = Enumerable.Range(0, faces.Count).First(i => faces[i].TryGetPlane is not null && faces[i].NormalAt() is var n && n.Y < -0.9);
        var put = PrintFace.PutOnBed(s, printed, index);
        Assert.Null(put.Refusal);
        // Then a later step, rigid: turned again about X.
        var again = Node.Create("op.rotate", 1, ("shape", Ref(turned)), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", new Literal(new NumberValue(90, Dimension.Angle)))).WithName("again");
        var g = put.Graph with { Nodes = put.Graph.Nodes.Push(again) };
        var k = await Known(g);
        output.WriteLine("before: " + PrintFace.Of(k).Said + " " + PrintFace.Of(k).Doubt);
        await Expect("face on the bed picked on turned; group [again]", g, again.Id);
        await Expect("face on the bed picked on turned; group [turned, again]", g, turned.Id, again.Id);
        await Expect("face on the bed picked on turned; group [plate, turned]", g, plate.Id, turned.Id);
    }

    // ----- 3. Lists

    [Fact]
    public async Task List_numbers_in_expressions_and_selectors()
    {
        var a = Box("a", 4);
        var b = Box("b", 5);
        var c = Box("c", 6);
        var n = Number("n", Mm(2));
        var d = Box("d", 7);
        var parts = List("parts", a, b, c, n, d);
        var expr = Number("expr", Times(Path(parts, new IndexStep(3)), Plain(2)));
        var sel = Node.Create("select.faces", 1, ("select", Faces(Path(parts, new IndexStep(4)), ".GroupBy(Axis.Z).Last()"))).WithName("sel");
        var made = Fillet("made", new Selector(Selects.Edges, Path(parts, new IndexStep(4)), SelectorSteps.Of([new MadeByStep(Path(parts, new IndexStep(4)))]), null), 0.5);
        var third = Move("third", Path(parts, new IndexStep(2)));
        var g = Graph.Of(parts, expr, sel, made, third, Box("last"));
        var (plan, problems) = await Check(g, [b.Id, c.Id]);
        foreach (var p in problems)
        {
            output.WriteLine("   PROBLEM list: " + p);
        }

        var after = plan.Graph!;
        output.WriteLine("expr: " + Expressions.Write(after, expr.Id, after[expr.Id].Arguments["value"]));
        output.WriteLine("sel: " + Expressions.Write(after, sel.Id, after[sel.Id].Arguments["select"]));
        output.WriteLine("made: " + Expressions.Write(after, made.Id, after[made.Id].Arguments["edges"]));
        output.WriteLine("third: " + Expressions.Write(after, third.Id, after[third.Id].Arguments["shape"]));
        Assert.DoesNotContain(problems, p => !p.StartsWith("(C# before", StringComparison.Ordinal));

        // Used whole in an expression (count of parts), and through a function's list input.
        var count = Node.Create("list.count", 1, ("list", Ref(parts))).WithName("count");
        var h = Graph.Of(parts, count, Box("last"));
        var refused = await Plan(h, [a.Id, b.Id]);
        output.WriteLine("count: " + refused.Refused);
        Assert.NotNull(refused.Refused);
        var inExpr = Number("k", Times(new Call("list.count", 1, Node.Args(("list", Ref(parts)))), Plain(2)));
        var refused2 = await Plan(Graph.Of(parts, inExpr, Box("last")), [a.Id, b.Id]);
        output.WriteLine("count in expr: " + refused2.Refused);
        Assert.NotNull(refused2.Refused);
        // A List as the From of a loop: whole.
        var loop = Node.Create(Flow.Repeat, 1, ("count", Plain(2)), ("from", Ref(parts))).WithName("loop").WithBlocks(Block.Of("body"));
        var refused3 = await Plan(Graph.Of(parts, loop, Box("last")), [a.Id, b.Id]);
        output.WriteLine("loop from: " + refused3.Refused);
        Assert.NotNull(refused3.Refused);
        // An item used by path whose value is a group: a group counts as one item, as one drawn by hand.
        var byHand = List("parts", a, Group("g", b, c), n, d);
        var byHandValue = (ListValue)(await Known(Graph.Of(byHand, Box("last")))).Results[byHand.Id];
        output.WriteLine("by hand value kinds: " + string.Join(", ", byHandValue.Items.Select(i => i.Kind)));
        var grouped = (ListValue)(await Known((await Plan(Graph.Of(parts, Box("last")), [b.Id, c.Id])).Graph!)).Results[parts.Id];
        output.WriteLine($"by hand {byHandValue.Items.Count} items ({string.Join(", ", byHandValue.Items.Select(i => i.Kind))}); grouped {grouped.Items.Count} ({string.Join(", ", grouped.Items.Select(i => i.Kind))})");
        Assert.Equal(byHandValue.Items.Count, grouped.Items.Count);
    }

    // ----- 4. The exceptions, and the same file twice

    [Fact]
    public async Task A_failing_named_node_is_refused_at_open_and_straight_after_an_edit_as_the_plan_waits_for_this_graphs_results()
    {
        var plate = Box("plate");
        var bad = Node.Create("part.box", 1, ("length", Mm(-5)), ("width", Mm(10)), ("height", Mm(5))).WithName("bad");
        var after = Move("after", Ref(plate));
        var g = Graph.Of(plate, bad, after, Box("last"));
        // B1: as the app has it straight after opening, no results for this graph yet: never planned from none.
        var stale = Commands.Opened(g, "r.swarf");
        Assert.True(Commands.PlanGroup(stale, R, [plate.Id, bad.Id]).Waiting);
        Assert.Same(stale.Graph, Commands.GroupThese(stale, R, [plate.Id, bad.Id]).Graph);

        // Through the store, at open: the graph is worked out first, and the plan refused as with results known.
        var store = new AppStore(_ => { }); // results never posted back: the state's are never this graph's
        store.Dispatch(_ => stale);
        var opened = await Grouping.RunAsync(store, (s, r) => Grouping.These(s.Graph, R, [plate.Id, bad.Id], r), Commands.ApplyGroup, Token);
        Assert.StartsWith("bad fails (", opened.Refused);
        Assert.Same(g, store.State.Graph);

        // Straight after an edit: planned from the edited graph's own results.
        store.Dispatch(s => Commands.SetArgument(s, after.Id, "by", Literals.Vector(2, 0, 0)));
        var edited = store.State.Graph;
        var afterEdit = await Grouping.RunAsync(store, (s, r) => Grouping.These(s.Graph, R, [plate.Id, bad.Id], r), Commands.ApplyGroup, Token);
        Assert.StartsWith("bad fails (", afterEdit.Refused);
        Assert.Same(edited, store.State.Graph);
    }

    [Fact]
    public async Task A_change_to_the_graph_between_plan_and_dispatch_is_planned_again_in_either_order_steadily()
    {
        // The order set by the test, never by timing: the graph is worked out only when the test opens the gate. Twenty
        // times each way in one process, to show it is steady.
        var plate = Box("plate");
        var boss = Box("boss", 4);
        var g = Graph.Of(plate, boss, Move("m", Ref(boss)), Box("last"));
        for (var round = 0; round < 20; round++)
        {
            foreach (var editFirst in new[] { true, false })
            {
                var store = new AppStore(_ => { });
                store.Dispatch(_ => Commands.Opened(g, "r.swarf"));
                var planned = new List<Graph>();
                var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var running = Grouping.RunAsync(store, (s, r) =>
                {
                    planned.Add(s.Graph);
                    return Grouping.These(s.Graph, R, [plate.Id, boss.Id], r);
                }, Commands.ApplyGroup, Token, async (graph, token) =>
                {
                    await gate.Task;
                    return await new Evaluator().Evaluate(graph, token);
                });
                if (editFirst)
                {
                    // An edit while the graph is worked out (an assistant's, say): the plan of the graph before is never
                    // made on it; it is planned again on the edited graph.
                    store.Dispatch(s => Commands.SetArgument(s, boss.Id, "length", Mm(6)));
                    var edited = store.State.Graph;
                    gate.SetResult();
                    var outcome = await running;
                    Assert.Null(outcome.Refused);
                    Assert.Equal([g, edited], planned);
                    Assert.Equal(Mm(6), store.State.Graph[boss.Id].Arguments["length"]);
                    Assert.Same(edited, Commands.Undo(store.State).Graph);
                }
                else
                {
                    // Worked out first, then grouped, then the edit: one plan, made on the graph it was of; the edit after.
                    gate.SetResult();
                    var outcome = await running;
                    Assert.Null(outcome.Refused);
                    Assert.Equal([g], planned);
                    var grouped = store.State.Graph;
                    store.Dispatch(s => Commands.SetArgument(s, boss.Id, "length", Mm(6)));
                    Assert.Same(g, Commands.Undo(Commands.Undo(store.State)).Graph);
                    Assert.Same(grouped, Commands.Undo(store.State).Graph);
                }
            }
        }
    }

    [Fact]
    public async Task A_function_call_as_the_groups_shape_gives_one_file_whether_or_not_results_were_known()
    {
        var a = Node.Create("op.move", 1, ("shape", new Input("part")), ("by", Literals.Vector(1, 0, 0))).WithName("a");
        var function = new Function("fn.shift", "Shift", SchematiqList.Create(new FunctionInput("part", ValueKind.Part)), SchematiqList.Create(a));
        var plate = Box("plate");
        var call = Node.Create("fn.shift", 1, ("part", Ref(plate))).WithName("shifted");
        var after = Move("after", Ref(call));
        var g = Graph.Of(plate, call, after, Box("last")) with { Functions = SchematiqList.Create(function) };
        var known = await Plan(g, [plate.Id, call.Id]);
        await Expect("call as shape", g, plate.Id, call.Id);

        // N1: straight after opening, through the store, which works the graph out first: the same file.
        var store = new AppStore(_ => { });
        store.Dispatch(_ => Commands.Opened(g, "r.swarf"));
        var opened = await Grouping.RunAsync(store, (s, r) => Grouping.These(s.Graph, R, [plate.Id, call.Id], r), Commands.ApplyGroup, Token);
        Assert.Null(opened.Refused);
        Assert.Equal(GraphFile.Write(known.Graph!).Replace(known.Group!.Value.Value, "G", StringComparison.Ordinal),
                     GraphFile.Write(store.State.Graph).Replace(opened.Group!.Value.Value, "G", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_shape_that_is_a_list_or_an_off_referrer_by_path_and_by_group()
    {
        // The shape node a List of shapes; a later Join takes it as a tool.
        var a = Box("a", 4);
        var b = Box("b", 5);
        var parts = List("parts", a, b);
        var plate = Box("plate", 30, 20, 6);
        var joined = Node.Create("op.join", 1, ("target", Ref(plate)), ("tool", Ref(parts))).WithName("joined");
        await Expect("list as shape, joined", Graph.Of(plate, parts, joined), plate.Id, parts.Id);
        // With an item of the List suppressed.
        var bOff = b with { Suppressed = true };
        var partsOff = List("parts", a, bOff);
        await Expect("list as shape, an item off", Graph.Of(plate, partsOff, Node.Create("op.join", 1, ("target", Ref(plate)), ("tool", Ref(partsOff))).WithName("joined")), plate.Id, partsOff.Id);
        // An off referring node, then switched on after grouping.
        var boss = Box("boss", 4);
        var mv = Move("mv", Ref(boss)) with { Suppressed = true };
        var next = Move("next", Ref(mv), 0, 1);
        var g = Graph.Of(plate, boss, mv, next);
        var (plan, problems) = await Check(g, [plate.Id, boss.Id]);
        Assert.Empty(problems);
        var on = plan.Graph!.Replace(plan.Graph![mv.Id] with { Suppressed = false });
        var onBefore = g.Replace(g[mv.Id] with { Suppressed = false });
        None("switched on after", await Differences(onBefore, on, new HashSet<NodeId>()));

        output.WriteLine("mv's shape: " + Expressions.Write(on, mv.Id, on[mv.Id].Arguments["shape"]));
        // The reverse: switched off after grouping, with the group as its shape.
        var mv2 = Move("mv", Ref(boss));
        var g2 = Graph.Of(plate, boss, mv2, Move("next", Ref(mv2), 0, 1));
        var mvId = g2.Nodes[2].Id;
        var p2 = await Plan(g2, [plate.Id, boss.Id]);
        Assert.Equal(new NodeReference(p2.Group!.Value), p2.Graph![mvId].Arguments["shape"]); // the group, for boss
        var offAfter = p2.Graph!.Replace(p2.Graph![mvId] with { Suppressed = true });
        var offBefore = g2.Replace(g2[mvId] with { Suppressed = true });
        // Switched off after grouping, it hands on its input unchanged, the group, as a delete would leave it (D2): its own
        // value is the group where it was boss's solid, and what uses it takes the group as its shape, so nothing after it,
        // nor any export, changes.
        Assert.IsType<GroupValue>(OffValue.Shown((await Known(offAfter)).Results[mvId]));
        None("switched off after", await Differences(offBefore, offAfter, new HashSet<NodeId>([mvId])));
        None("switched off after, C#", Code(offBefore, offAfter, (await Known(offBefore)).Results));
    }

    // ----- 7. The export mends

    [Fact]
    public async Task A_group_result_whose_shape_is_a_mesh_a_sketch_a_list_or_a_call()
    {
        var root = ExportSweep.Root();
        foreach (var file in new[] { "operations/import.mesh.swarf", "sketched-link.swarf", "operations/sketch.drawn.swarf", "operations/mesh.solid.swarf" })
        {
            if (!File.Exists(System.IO.Path.Combine(root, file)))
            {
                output.WriteLine("no " + file);
                continue;
            }

            var graph = GraphFile.Read(await File.ReadAllTextAsync(System.IO.Path.Combine(root, file), Token));
            var (plan, problems) = await Check(graph, [graph.Nodes[^1].Id]);
            output.WriteLine($"== {file} [last]: {plan.Refused ?? plan.Note}");
            None(file + " [last]", problems.Where(p => !p.StartsWith("refused", StringComparison.Ordinal)));
            var whole = await Check(graph, [.. graph.Nodes.Select(n => n.Id)]);
            output.WriteLine($"== {file} [all]: {whole.Plan.Refused ?? whole.Plan.Note}");
            None(file + " [all]", whole.Problems.Where(p => !p.StartsWith("refused", StringComparison.Ordinal)));
        }

        var x = Box("x", 4);
        var y = Box("y", 5);
        var list = List("both", x, y);
        await Expect("a list as the group's shape, the result", Graph.Of(Box("plate"), list), list.Id);
        var a = Node.Create("op.move", 1, ("shape", new Input("part")), ("by", Literals.Vector(1, 0, 0))).WithName("a");
        var function = new Function("fn.shift", "Shift", SchematiqList.Create(new FunctionInput("part", ValueKind.Part)), SchematiqList.Create(a));
        var plate = Box("plate");
        var call = Node.Create("fn.shift", 1, ("part", Ref(plate))).WithName("shifted");
        await Expect("a call as the group's shape, the result", Graph.Of(plate, call) with { Functions = SchematiqList.Create(function) }, plate.Id, call.Id);
    }

    // ----- 5. Shared values

    [Fact]
    public async Task Shared_values_mixed_units_expressions_references_suppressed()
    {
        Node B(string name, Argument height) => Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(10)), ("height", height)).WithName(name);
        var n = Number("n", Mm(4));
        var a = B("a", Mm(5));
        var b = B("b", Mm(5));
        var c = B("c", Mm(8)) with { Suppressed = true };
        var inch = B("inch", Literal.Number(1, NumberUnit.Inch));
        var mmInch = B("mmInch", Mm(25.4));
        var expr = B("expr", Times(Ref(n), Plain(2)));
        var refd = B("refd", Ref(n));
        var cyl = Node.Create("part.cylinder", 1, ("diameter", Mm(3)), ("height", Mm(5))).WithName("cyl");
        var ext = Node.Create("op.extrude", 1, ("distance", Mm(5))).WithName("ext");
        var g = Graph.Of(n, a, b, c, inch, mmInch, expr, refd, cyl, ext);
        var s = await Known(g);
        void Show(string label, params NodeId[] ids)
        {
            var sel = Selecting.Nodes(s, ids);
            var shared = Sharing.Of(sel, R);
            output.WriteLine($"{label}: " + string.Join("; ", shared.Select(v => $"{v.Parameter.Name}={(v.Mixed ? "mixed" : Expressions.Write(sel.Graph, sel.SelectedInOrder[0], v.Value!))}")));
        }

        Show("a b c(off)", a.Id, b.Id, c.Id);
        Show("inch mmInch", inch.Id, mmInch.Id);
        // N6: 1 in and 25.4 mm are one length, not mixed, shown as the first holds it.
        var inches = Sharing.Of(Selecting.Nodes(s, [inch.Id, mmInch.Id]), R).Single(v => v.Parameter.Name == "height");
        Assert.False(inches.Mixed);
        Assert.Equal(Literal.Number(1, NumberUnit.Inch), inches.Value);
        Show("a expr", a.Id, expr.Id);
        Show("a refd", a.Id, refd.Id);
        Show("a cyl", a.Id, cyl.Id);
        Show("a ext", a.Id, ext.Id);
        Show("a n", a.Id, n.Id);
        var three = Selecting.Nodes(s, [a.Id, b.Id, c.Id]);
        var set = Sharing.Set(three, R, three.SelectedInOrder, "height", Mm(10));
        output.WriteLine("set: " + (set.Refusal ?? "ok") + "; undo steps " + (set.History.Undo.Count - three.History.Undo.Count));
        Assert.All([a.Id, b.Id, c.Id], id => Assert.Equal(Mm(10), set.Graph[id].Arguments["height"]));
        Assert.True(set.Graph[c.Id].Suppressed);
        Assert.Same(three.Graph, Commands.Undo(set).Graph);
        // Written over a worked-out value? expr and refd with a.
        var withExpr = Selecting.Nodes(s, [a.Id, expr.Id]);
        output.WriteLine("set over expr: " + Sharing.Set(withExpr, R, withExpr.SelectedInOrder, "height", Mm(10)).Refusal);
        Assert.Equal(expr.Arguments["height"], Sharing.Set(withExpr, R, withExpr.SelectedInOrder, "height", Mm(10)).Graph[expr.Id].Arguments["height"]);
    }

    // ----- Review round 2: an off node hands its input on unchanged (D2), with no Group these anywhere

    // A graph's exported C#, built: it compiles and gives what the graph gives.
    private static async Task Builds(string label, Graph g)
    {
        var s = await Known(g);
        var built = ExportSweep.Build([CSharpExport.Export(g)]);
        Assert.True(ExportSweep.Same(ExportSweep.Expected(g, s.Results), built[0], out var why, ExportSweep.Warned(s.Results)), $"{label}: {why}");
    }

    /// <summary>
    /// The review's round-2 graphs: a node switched off whose input is a group, a List or a call that gives a group. Each
    /// gives what it gave at bec2d74c, before an off node was ever made to hand a group on as its shape (withdrawn): the
    /// off node hands its input on unchanged, and what uses it takes that as its own input takes it, as a delete would
    /// leave it (D2, "Suppress").
    /// </summary>
    [Fact]
    public async Task An_off_node_whose_input_is_a_group_a_list_or_a_call_hands_it_on_unchanged()
    {
        var lid = Group("lid", Box("body"), Box("knob", 3));
        var mv = Move("mv", Ref(lid)) with { Suppressed = true };

        // A function's group input given the off Move: it is given the group, and works, as with mv deleted.
        var use = Node.Create("op.move", 1, ("shape", new PathReference(new Input("g"), SchematiqList.Create<PathStep>(new NameStep("knob")))), ("by", Literals.Vector(1, 0, 0))).WithName("use");
        var knobbed = new Function("fn.knobbed", "Knobbed", SchematiqList.Create(new FunctionInput("g", ValueKind.Group)), SchematiqList.Create(use));
        var called = Node.Create("fn.knobbed", 1, ("g", Ref(mv))).WithName("called");
        var withFunction = Graph.Of(lid, mv, called) with { Functions = SchematiqList.Create(knobbed) };
        var calledValue = (await Known(withFunction)).Results[called.Id];
        Assert.True(calledValue is PartValue { Part.Volume: var v } && Math.Abs(v - 150) < 1e-6, Say(calledValue));
        await Builds("a function's group input", withFunction);

        // An if's From: the group, as a delete leaves it.
        var choose = Node.Create(Flow.If, 1, ("condition", new Literal(new BooleanValue(true))), ("from", Ref(mv))).WithName("choose").WithBlocks(Block.Of("then"), Block.Of("else"));
        Assert.IsType<GroupValue>((await Known(Graph.Of(lid, mv, choose))).Results[choose.Id]);

        // A path into the off node: off with nothing, as the path's node hands nothing by name.
        var bypath = Move("bypath", Path(mv, new NameStep("knob")));
        Assert.IsType<OffValue>((await Known(Graph.Of(lid, mv, bypath))).Results[bypath.Id]);
        Assert.Null(((OffValue)(await Known(Graph.Of(lid, mv, bypath))).Results[bypath.Id]).Passed);

        // The graph ending at the off node: the group handed on, exported as the group's shape, its body knob.
        var ending = await Known(Graph.Of(lid, mv));
        Assert.IsType<GroupValue>(OffValue.Shown(ending.Results[mv.Id]));
        Assert.Equal(["knob"], Exports.Target(ending, ShapeFormat.ThreeMf).Bodies.Select(b => b.Name ?? "(unnamed)"));

        // A Move of it: the group's shape, moved.
        var next = Move("next", Ref(mv), 0, 1);
        Assert.IsType<PartValue>((await Known(Graph.Of(lid, mv, next))).Results[next.Id]);
        await Builds("a Move of the off node", Graph.Of(lid, mv, next));

        // A List given to an off Join, and an off Move of a List counted.
        var a = Box("a", 4);
        var b = Box("b", 5);
        var parts = List("parts", a, b);
        var plate = Box("plate", 30, 20, 6);
        var joinOff = Node.Create("op.join", 1, ("target", Ref(plate)), ("tool", Ref(parts))).WithName("joined") with { Suppressed = true };
        var after = Move("after", Ref(joinOff));
        Assert.True((await Known(Graph.Of(plate, parts, joinOff, after))).Results[after.Id] is PartValue { Part.Volume: var joined } && Math.Abs(joined - 3600) < 1e-6);
        var mvList = Move("mvList", Ref(parts)) with { Suppressed = true };
        var count = Node.Create("list.count", 1, ("list", Ref(mvList))).WithName("count");
        Assert.Equal(2, ((NumberValue)(await Known(Graph.Of(parts, mvList, count))).Results[count.Id]).Number);

        // A call that gives a group, given to an off Move: a Move of it, and a path into it, export and build.
        var made = Group("made", Box("piece", 6), Box("cap", 2));
        var maker = new Function("fn.make", "Make", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(made));
        var call = Node.Create("fn.make", 1).WithName("call");
        var mvCall = Move("mvCall", Ref(call)) with { Suppressed = true };
        await Builds("a Move of an off Move of a call's group", Graph.Of(call, mvCall, Move("next", Ref(mvCall))) with { Functions = SchematiqList.Create(maker) });
        await Builds("a path into an off Move of a call's group", Graph.Of(call, mvCall, Move("bypath", Path(mvCall, new NameStep("cap")))) with { Functions = SchematiqList.Create(maker) });
    }

    private static string Say(Value? v) => v is null ? "none" : $"{v.Kind} {v.Summary}";
}
