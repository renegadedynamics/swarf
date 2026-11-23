using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Tests;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Group these and Ungroup (C15, proposed 23 November 2026; <see cref="Grouping"/>): the rule for what refers to a wrapped
/// node, case by case, each held to the model it was (every node outside the group worked out the same, and the graph's
/// result the same), and each undone by Ungroup to the file as it was, byte for byte (but for a name given on the way);
/// and what is refused, saying why.
/// </summary>
public sealed class GroupTheseTests
{
    private static readonly Registry Registry = Registry.Default;
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Box(string? name, double length = 20) => Node.Create("part.box", 1, ("length", Mm(length)), ("width", Mm(10)), ("height", Mm(5))).WithName(name);

    private static Node Pin(string? name) => Node.Create("part.cylinder", 1, ("diameter", Mm(3)), ("height", Mm(20))).WithName(name);

    private static Node Move(string? name, NodeId of, double x = 1) => Node.Create("op.move", 1, ("shape", new NodeReference(of)), ("by", Literals.Vector(x, 0, 0))).WithName(name);

    private static Node Cut(string? name, Argument target, Argument tool) => Node.Create("op.cut", 1, ("target", target), ("tool", tool)).WithName(name);

    private static Node Number(string? name, Argument value) => Node.Create("value.number", 1, ("value", value)).WithName(name);

    private static Node List(string name, params Node[] nodes) => Node.Create(Flow.List, 1).WithName(name).WithBlocks(Block.Of("items", nodes));

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Group, 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static PathReference Path(Node root, params PathStep[] steps) => new(Ref(root), SchematiqList.Create(steps));

    private static AppState Open(Graph graph) => Commands.Opened(graph, "group.swarf");

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph) => await new Evaluator().Evaluate(graph, Token);

    // The state with its graph worked out, as the app has it: the group is written for its shape where that is a solid.
    private static async Task<AppState> Known(AppState s) => s with { Results = await Run(s.Graph), ResultsOf = s.Graph };

    /// <summary>
    /// Group these on <paramref name="ids"/>: made, and held to the model it was (every node that was there and is outside
    /// the group gives the same, the graph's result the same shape), undone by Ungroup to the file as it was (with only
    /// the names given on the way), and undone by undo to the same graph object.
    /// </summary>
    private static async Task<(AppState Grouped, Node Group)> GroupAndBack(AppState s, params NodeId[] ids)
    {
        s = await Known(s);
        var plan = Commands.PlanGroup(s, Registry, ids);
        Assert.Null(plan.Refused);
        var grouped = Commands.ApplyGroup(s, plan);
        Assert.Null(grouped.Refusal);
        var group = grouped.Graph[plan.Group!.Value];
        Assert.Equal(Flow.Group, group.Operation);
        Assert.Equal([group.Id], grouped.SelectedInOrder);
        Assert.Contains(group.Id, grouped.Expanded);
        Assert.Equal(ids, group.Block("nodes")!.Nodes.Select(n => n.Id));
        // One undo step.
        Assert.Same(s.Graph, Commands.Undo(grouped).Graph);

        // The model as it was: each node outside the group, and the graph's result (as its shape, where it is the group).
        var before = await Run(s.Graph);
        var after = await Run(grouped.Graph);
        // (What holds them changes, as it holds a group in their place: a List's items, a group's named nodes.)
        var holders = s.Graph.Find(ids[0])!.Owners.Select(o => o.Owner.Id).ToHashSet();
        foreach (var node in s.Graph.AllNodes().Where(n => !ids.Contains(n.Id) && !holders.Contains(n.Id) && !ids.Any(i => References.Holds(s.Graph, i, n.Id))))
        {
            Assert.True(ExportSweep.SameValue(before[node.Id], after[node.Id], out var why), $"{node.Name ?? node.Operation}: {why}");
        }

        var last = s.Graph.Nodes[^1].Id;
        var result = grouped.Graph.Nodes[^1].Id;
        Assert.True(ExportSweep.SameValue(before[last], after[result] is GroupValue { Shape: { } shape } && result == group.Id ? shape : after[result], out var whyResult), whyResult);

        // Ungroup: the file as it was, but for names given.
        var named = plan.Named.Select(n => n.Node).ToHashSet();
        var expected = s.Graph;
        foreach (var id in named)
        {
            expected = expected.Replace(expected[id].WithName(grouped.Graph[id].Name));
        }

        var ungrouped = Commands.ApplyUngroup(grouped, Commands.PlanUngroup(Selecting.Nodes(grouped, [group.Id]), Registry));
        Assert.Null(ungrouped.Refusal);
        Assert.Equal(GraphFile.Write(expected), GraphFile.Write(ungrouped.Graph));
        Assert.Equal(ids, ungrouped.SelectedInOrder);
        return (grouped, group);
    }

    // ----- What refers to them

    [Fact]
    public async Task A_later_node_using_the_last_wrapped_node_uses_the_group_which_hands_on_its_shape()
    {
        var plate = Box("plate");
        var pin = Pin("pin");
        var cut = Cut("cut1", Ref(plate), Ref(pin));
        var moved = Move("moved", cut.Id);
        var s = Open(Graph.Of(plate, pin, cut, moved));
        var (grouped, group) = await GroupAndBack(s, plate.Id, pin.Id, cut.Id);
        Assert.Equal("group1", group.Name);
        Assert.Equal(new NodeReference(group.Id), grouped.Graph[moved.Id].Arguments["shape"]);
        // Inside, nothing changed: the cut still cuts the pin from the plate, by id.
        Assert.Equal(cut, grouped.Graph[cut.Id]);
        var plan = Commands.PlanGroup(await Known(s), Registry, [plate.Id, pin.Id, cut.Id]);
        Assert.Equal("Grouped 3 nodes in group1. 1 input reaches the same node from where it now is: moved's shape is group1.", plan.Note);
    }

    [Fact]
    public async Task A_later_node_using_one_in_the_middle_reaches_it_by_a_path()
    {
        var plate = Box("plate");
        var a = Move("a", plate.Id);
        var b = Move("b", a.Id, 2);
        var fork = Move("fork", a.Id, 5);
        var s = Open(Graph.Of(plate, a, b, fork));
        var (grouped, group) = await GroupAndBack(s, a.Id, b.Id);
        Assert.Equal(Path(group, new NameStep("a")), grouped.Graph[fork.Id].Arguments["shape"]);
        // The wrapped nodes still use what they used outside: a works on plate.
        Assert.Equal(Ref(plate), grouped.Graph[a.Id].Arguments["shape"]);
    }

    [Fact]
    public async Task A_later_node_using_two_of_them_takes_the_group_for_the_last_and_a_path_for_the_other()
    {
        var plate = Box("plate");
        var pin = Pin("pin");
        var spare = Box("spare", 5);
        var cut = Cut("cut1", Ref(plate), Ref(pin));
        var s = Open(Graph.Of(plate, pin, spare, cut));
        var (grouped, group) = await GroupAndBack(s, plate.Id, pin.Id);
        Assert.Equal(Path(group, new NameStep("plate")), grouped.Graph[cut.Id].Arguments["target"]);
        Assert.Equal(new NodeReference(group.Id), grouped.Graph[cut.Id].Arguments["tool"]);
    }

    [Fact]
    public async Task A_wrapped_node_used_by_another_wrapped_node_is_left_as_it_was()
    {
        var width = Number("width", Mm(30));
        var plate = Node.Create("part.box", 1, ("length", Ref(width)), ("width", Mm(10)), ("height", Mm(5))).WithName("plate");
        var after = Move("after", plate.Id);
        var s = Open(Graph.Of(width, plate, after));
        var (grouped, _) = await GroupAndBack(s, width.Id, plate.Id);
        Assert.Equal(plate, grouped.Graph[plate.Id]);
    }

    [Fact]
    public async Task An_unnamed_node_a_path_must_reach_is_named_and_said()
    {
        // An unnamed Number last among them, used by the node after: its group's shape is the plate, so it is reached by a
        // path, and needs a name. Ungroup leaves the name (it can't tell it from the maker's), and nothing else.
        var plate = Box("plate");
        var count = Number(null, Mm(4));
        var twice = Number("twice", new Call("math.multiply", 1, Node.Args(("a", Ref(count)), ("b", new Literal(new NumberValue(2, Dimension.None))))));
        var s = Open(Graph.Of(plate, count, twice));
        var plan = Commands.PlanGroup(await Known(s), Registry, [plate.Id, count.Id]);
        Assert.Null(plan.Refused);
        Assert.Equal([(count.Id, (string?)null)], plan.Named);
        Assert.Contains("Named number1, so it can be reached in the group by name.", plan.Note);
        var (grouped, group) = await GroupAndBack(s, plate.Id, count.Id);
        Assert.Equal("number1", grouped.Graph[count.Id].Name);
        var operand = ((Call)grouped.Graph[twice.Id].Arguments["value"]).Arguments["a"];
        Assert.Equal(Path(group, new NameStep("number1")), operand);
    }

    [Fact]
    public async Task A_path_into_a_wrapped_node_goes_on_through_the_group()
    {
        var inner = Box("body");
        var lid = Group("lid", inner);
        var plate = Box("plate");
        var on = Move("on", inner.Id); // written below as lid.body
        var s = Open(Graph.Of(lid, plate, on.WithArgument("shape", Path(lid, new NameStep("body")))));
        var (grouped, group) = await GroupAndBack(s, lid.Id, plate.Id);
        Assert.Equal(Path(group, new NameStep("lid"), new NameStep("body")), grouped.Graph[on.Id].Arguments["shape"]);
    }

    // ----- What is refused, and why

    [Fact]
    public void Nodes_not_side_by_side_are_refused_naming_what_is_between()
    {
        var plate = Box("plate");
        var boss = Box("boss", 4);
        var pin = Pin("pin");
        var s = Open(Graph.Of(plate, boss, pin, Move("moved", pin.Id)));
        var refused = Commands.GroupThese(s, Registry, [plate.Id, pin.Id]);
        Assert.Same(s.Graph, refused.Graph);
        Assert.Equal("A group wraps nodes side by side, and boss is between those selected. Select it too, or drag the nodes together first (a drag gathers them), then group them.", refused.Refusal);
    }

    [Fact]
    public void Nodes_of_two_blocks_are_refused()
    {
        var inner = Box("inner");
        var parts = Group("parts", inner);
        var plate = Box("plate");
        var s = Open(Graph.Of(parts, plate, Move("m", plate.Id)));
        Assert.StartsWith("Nothing was grouped: those nodes aren't in one block", Commands.GroupThese(s, Registry, [inner.Id, plate.Id]).Refusal);
    }

    [Fact]
    public async Task The_graphs_last_node_is_grouped_and_the_group_gives_its_shape_as_the_result_still()
    {
        var plate = Box("plate");
        var pin = Pin("pin");
        var cut = Cut("cut1", Ref(plate), Ref(pin));
        var s = Open(Graph.Of(plate, pin, cut));
        var plan = Commands.PlanGroup(await Known(s), Registry, [pin.Id, cut.Id]);
        Assert.Null(plan.Refused);
        var (grouped, group) = await GroupAndBack(s, pin.Id, cut.Id);
        // The cut's target, plate, is outside: a reference out of the group, which it sees as before.
        Assert.Equal(Ref(plate), grouped.Graph[cut.Id].Arguments["target"]);
        Assert.Equal(group.Id, grouped.Graph.Nodes[^1].Id);
        // The exported C# of the grouped graph gives the group's shape, the cut, as it gave the cut.
        Assert.Contains("return cut1;", Core.Export.CSharpExport.Export(grouped.Graph));
    }

    [Fact]
    public void The_graphs_last_node_that_isnt_the_groups_shape_is_refused()
    {
        var plate = Box("plate");
        var size = Number("size", Mm(4));
        var s = Open(Graph.Of(plate, size));
        var refused = Commands.GroupThese(s, Registry, [plate.Id, size.Id]);
        Assert.Equal("The graph's result is its last node, size: in a group, the result would be the group, whose shape is plate, so the model would change. " +
                     "Leave size out, or group nodes above it.", refused.Refusal);
    }

    [Fact]
    public async Task A_branchs_last_node_is_refused_as_the_if_gives_it()
    {
        var plate = Box("plate");
        var a = Move("a", plate.Id);
        var b = Move("b", a.Id);
        var choose = Node.Create(Flow.If, 1, ("from", Ref(plate))).WithName("choose").WithBlocks(Block.Of("then", a, b), Block.Of("else"));
        var s = Open(Graph.Of(plate, choose, Move("after", choose.Id)));
        Assert.Equal("choose gives the last node of its block, b: in a group, it would give the group instead, and what uses it could change. Leave b out, or group nodes above it.",
                     Commands.GroupThese(s, Registry, [a.Id, b.Id]).Refusal);
        // Above the last, it is grouped.
        Assert.Null(Commands.GroupThese(await Known(s), Registry, [a.Id]).Refusal);
    }

    [Fact]
    public async Task In_a_functions_body_the_group_is_made_and_the_body_s_last_is_refused()
    {
        var a = Node.Create("op.move", 1, ("shape", new Input("part")), ("by", Literals.Vector(1, 0, 0))).WithName("a");
        var b = Move("b", a.Id, 2);
        var c = Move("c", b.Id, 3);
        var function = new Function("fn.shift", "Shift", SchematiqList.Create(new FunctionInput("part", ValueKind.Part)), SchematiqList.Create(a, b, c));
        var plate = Box("plate");
        var call = Node.Create("fn.shift", 1, ("part", Ref(plate))).WithName("shifted");
        var s = Open(Graph.Of(plate, call, Move("after", call.Id)) with { Functions = SchematiqList.Create(function) });
        Assert.StartsWith("The function Shift gives its body's last node, c", Commands.GroupThese(s, Registry, [b.Id, c.Id]).Refusal);

        var (grouped, group) = await GroupAndBack(s, a.Id, b.Id);
        // The body's last now works on the group, whose shape is b, and the call gives what it gave.
        Assert.Equal(new NodeReference(group.Id), grouped.Graph[c.Id].Arguments["shape"]);
        Assert.Equal(new Input("part"), grouped.Graph[a.Id].Arguments["shape"]);
    }

    [Fact]
    public async Task In_a_list_the_group_is_one_item_and_paths_by_number_follow()
    {
        // parts holds four items; a group of the middle two is one item, so three, as a group drawn there by hand is. Nothing
        // uses parts whole, so the paths by number to its items are written again: parts[1] is parts[1].b, parts[2]
        // parts[1] (the group, whose shape c is), parts[3] parts[2].
        var a = Box("a", 4);
        var b = Box("b", 5);
        var c = Box("c", 6);
        var d = Box("d", 7);
        var parts = List("parts", a, b, c, d);
        var second = Node.Create("op.move", 1, ("shape", Path(parts, new IndexStep(1))), ("by", Literals.Vector(1, 0, 0))).WithName("second");
        var third = Node.Create("op.move", 1, ("shape", Path(parts, new IndexStep(2))), ("by", Literals.Vector(1, 0, 0))).WithName("third");
        var fourth = Node.Create("op.move", 1, ("shape", Path(parts, new IndexStep(3))), ("by", Literals.Vector(1, 0, 0))).WithName("fourth");
        var s = Open(Graph.Of(parts, second, third, fourth, Box("last")));
        var (grouped, group) = await GroupAndBack(s, b.Id, c.Id);
        Assert.Equal(3, grouped.Graph[parts.Id].Block("items")!.Nodes.Count);
        Assert.Equal(Path(parts, new IndexStep(1), new NameStep("b")), grouped.Graph[second.Id].Arguments["shape"]);
        // c is the group's shape: the item that is the group stands for it.
        Assert.Equal(Path(parts, new IndexStep(1)), grouped.Graph[third.Id].Arguments["shape"]);
        Assert.Equal(Path(parts, new IndexStep(2)), grouped.Graph[fourth.Id].Arguments["shape"]);
        Assert.Equal("group1", group.Name);
    }

    [Fact]
    public void In_a_list_used_whole_it_is_refused_saying_how_many_items_it_would_hold()
    {
        var a = Box("a", 4);
        var b = Box("b", 5);
        var c = Box("c", 6);
        var parts = List("parts", a, b, c);
        var bottom = Box("base");
        var joined = Node.Create("op.join", 1, ("target", Ref(bottom)), ("tool", Ref(parts))).WithName("joined");
        var s = Open(Graph.Of(bottom, parts, joined, Box("last")));
        Assert.Equal("In a List a group is one item, so parts would hold 2 items where it holds 3, and joined uses it whole. Group them outside the List, or group nodes of a List nothing uses whole.",
                     Commands.GroupThese(s, Registry, [a.Id, b.Id]).Refusal);
        // As the graph's result, the same.
        var last = Open(Graph.Of(bottom, parts));
        Assert.EndsWith("and it is the graph's result. Group them outside the List, or group nodes of a List nothing uses whole.", Commands.GroupThese(last, Registry, [a.Id, b.Id]).Refusal);
    }

    [Fact]
    public async Task Suppressed_nodes_among_them_stay_suppressed_and_hand_on_as_before()
    {
        // b is suppressed: c works on what b hands on, a. Grouped with c last, the later node uses the group, whose shape is c.
        var plate = Box("plate");
        var a = Move("a", plate.Id);
        var b = Move("b", a.Id, 2) with { Suppressed = true };
        var c = Move("c", b.Id, 3);
        var after = Move("after", c.Id);
        var s = Open(Graph.Of(plate, a, b, c, after));
        var (grouped, group) = await GroupAndBack(s, a.Id, b.Id, c.Id);
        Assert.True(grouped.Graph[b.Id].Suppressed);
        Assert.Equal(new NodeReference(group.Id), grouped.Graph[after.Id].Arguments["shape"]);

        // The shape node itself suppressed: the later node reaches it by a path, so it is handed on exactly as before.
        var cOff = c with { Suppressed = true };
        var off = Open(Graph.Of(plate, a, b with { Suppressed = false }, cOff, after));
        var (offGrouped, offGroup) = await GroupAndBack(off, a.Id, b.Id, c.Id);
        Assert.Equal(Path(offGroup, new NameStep("c")), offGrouped.Graph[after.Id].Arguments["shape"]);
    }

    [Fact]
    public void Every_shape_among_them_off_is_refused()
    {
        var plate = Box("plate");
        var boss = Box("boss", 4) with { Suppressed = true };
        var s = Open(Graph.Of(plate, boss, Box("next")));
        Assert.StartsWith("Every node among them that makes a shape is off (boss)", Commands.GroupThese(s, Registry, [boss.Id]).Refusal);
    }

    [Fact]
    public async Task A_named_node_that_fails_is_refused_as_the_group_would_fail_with_it()
    {
        var plate = Box("plate");
        var bad = Node.Create("part.box", 1, ("length", Mm(-5)), ("width", Mm(10)), ("height", Mm(5))).WithName("bad");
        var after = Move("after", plate.Id);
        var s = Open(Graph.Of(plate, bad, after));
        var results = await Run(s.Graph);
        s = s with { Results = results, ResultsOf = s.Graph };
        Assert.IsType<ErrorValue>(results[bad.Id]);
        var refused = Commands.GroupThese(s, Registry, [plate.Id, bad.Id]);
        Assert.StartsWith("bad fails (", refused.Refusal);
        Assert.Contains("a group fails with any node it holds by name, and with its shape", refused.Refusal);
    }

    [Fact]
    public void A_parameter_of_the_graph_is_refused_as_only_a_top_node_can_be_one()
    {
        var length = Number("length", Mm(40)) with { IsParameter = true };
        var plate = Node.Create("part.box", 1, ("length", Ref(length)), ("width", Mm(10)), ("height", Mm(5))).WithName("plate");
        var s = Open(Graph.Of(length, plate, Move("moved", plate.Id)));
        Assert.StartsWith("length is a parameter of the graph, which only a node at the top can be", Commands.GroupThese(s, Registry, [length.Id, plate.Id]).Refusal);
    }

    [Fact]
    public void A_sketchs_own_nodes_are_refused()
    {
        var plate = Box("plate");
        var s = Open(Examples.SketchedLink());
        var sketch = s.Graph.AllNodes().First(n => n.Operation == Flow.Sketch);
        var lines = sketch.Blocks[0].Nodes.Take(2).Select(n => n.Id).ToList();
        Assert.StartsWith("A sketch's lines, points, constraints and dimensions are its drawing", Commands.GroupThese(s, Registry, lines).Refusal);
        _ = plate;
    }

    // ----- Ungroup

    [Fact]
    public void Ungroup_refuses_where_the_group_is_used_whole()
    {
        var inner = Box("body");
        var lid = Group("lid", inner);
        var choose = Node.Create(Flow.If, 1, ("from", Ref(lid))).WithName("choose").WithBlocks(Block.Of("then"), Block.Of("else"));
        var s = Commands.Select(Open(Graph.Of(lid, choose, Box("last"))), lid.Id);
        Assert.Equal("choose takes lid as a whole (lid), so it can't be ungrouped: that use would have nothing to take. Give that input something else first.",
                     Commands.Ungroup(s, Registry).Refusal);
    }

    [Fact]
    public void Ungroup_gives_a_name_taken_outside_its_next_number_and_says_so()
    {
        var body = Box("body");
        var other = Box("body");
        var lid = Group("lid", other);
        var on = Node.Create("op.move", 1, ("shape", Path(lid, new NameStep("body"))), ("by", Literals.Vector(1, 0, 0))).WithName("on");
        var s = Commands.Select(Open(Graph.Of(body, lid, on, Box("last"))), lid.Id);
        var plan = Commands.PlanUngroup(s, Registry);
        Assert.Null(plan.Refused);
        Assert.Equal("body2", plan.Graph![other.Id].Name);
        Assert.Equal(new NodeReference(other.Id), plan.Graph[on.Id].Arguments["shape"]);
        Assert.EndsWith("Renamed, as its name was taken outside the group: body is body2.", plan.Note);
    }

    /// <summary>Review round 2: Ungroup never leaves the face on the bed naming the group taken away: it names the node the
    /// face is found on now, the group's shape, an earlier one where the last is off with nothing; with no shape at all,
    /// it is refused, saying so.</summary>
    [Fact]
    public void Ungroup_points_the_face_on_the_bed_at_the_node_it_is_found_on_or_refuses()
    {
        var a = Box("a");
        var b = Box("b", 30) with { Suppressed = true };
        var g = Group("part", a, b);
        Graph WithFace(Graph graph, Node on) => graph with
        {
            Settings = graph.Settings with
            {
                Print = PrintSettings.AsDrawn with { Face = new Selector(Core.Selection.Selects.Faces, Ref(on), Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).First()"), null) },
            },
        };

        var s = Commands.Select(Open(WithFace(Graph.Of(g, Box("last")), g)), g.Id);
        var plan = Commands.PlanUngroup(s, Registry);
        Assert.Null(plan.Refused);
        Assert.Equal(new NodeReference(a.Id), plan.Graph!.Settings.Print.Face!.Of); // b is off with nothing: a is the shape

        var empty = Group("empty", b);
        var none = Commands.Select(Open(WithFace(Graph.Of(empty, Box("last")), empty)), empty.Id);
        Assert.StartsWith("The face on the bed was picked on empty, which has no shape to find it on now", Commands.PlanUngroup(none, Registry).Refused);
    }

    [Fact]
    public void Ungroup_of_a_suppressed_group_or_not_a_group_is_refused()
    {
        var lid = Group("lid", Box("body")) with { Suppressed = true };
        var plate = Box("plate");
        var s = Open(Graph.Of(lid, plate, Box("last")));
        Assert.StartsWith("lid is suppressed", Commands.Ungroup(Commands.Select(s, lid.Id), Registry).Refusal);
        Assert.Equal("plate isn't a group, so there is nothing to ungroup: select a group.", Commands.Ungroup(Commands.Select(s, plate.Id), Registry).Refusal);
        Assert.StartsWith("Ungroup lets out one group, and 2 nodes are selected", Commands.Ungroup(Selecting.Nodes(s, [lid.Id, plate.Id]), Registry).Refusal);
    }

    // ----- A value they share

    [Fact]
    public void A_value_the_selected_nodes_share_is_shown_once_mixed_where_they_differ_and_written_to_all_in_one_step()
    {
        var a = Box("a");
        var b = Box("b") with { Arguments = Box("b").Arguments.SetItem("height", Mm(8)) };
        var pin = Pin("pin");
        var size = Number("size", Mm(3));
        var c = Node.Create("part.box", 1, ("length", Ref(size)), ("width", Mm(10)), ("height", Mm(5))).WithName("c");
        var s = Selecting.Nodes(Open(Graph.Of(size, a, b, pin, c)), [a.Id, b.Id, pin.Id]);
        var shared = Sharing.Of(s, Registry);
        // Height is a Box's and a Cylinder's, a length on each; Length and Width the boxes' alone.
        var height = Assert.Single(shared, v => v.Parameter.Name == "height");
        Assert.True(height.Mixed);
        Assert.DoesNotContain(shared, v => v.Parameter.Name == "length");

        var two = Selecting.Nodes(s, [a.Id, b.Id]);
        var both = Sharing.Of(two, Registry);
        Assert.False(Assert.Single(both, v => v.Parameter.Name == "length").Mixed);
        Assert.True(Assert.Single(both, v => v.Parameter.Name == "height").Mixed);

        var written = Sharing.Set(s, Registry, s.SelectedInOrder, "height", Mm(12));
        Assert.Null(written.Refusal);
        Assert.All([a.Id, b.Id, pin.Id], id => Assert.Equal(Mm(12), written.Graph[id].Arguments["height"]));
        Assert.Same(s.Graph, Commands.Undo(written).Graph);

        // A value worked out (c's length is size) is left out: a figure written over it would quietly take size away.
        var withC = Selecting.Nodes(s, [a.Id, c.Id]);
        Assert.DoesNotContain(Sharing.Of(withC, Registry), v => v.Parameter.Name == "length");
        Assert.StartsWith("Nothing was changed: c hasn't length as a figure", Sharing.Set(withC, Registry, withC.SelectedInOrder, "length", Mm(9)).Refusal);
    }
}
