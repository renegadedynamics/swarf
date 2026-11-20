using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Inputs are references by id (docs/format-4.md, D1 and D3; pull request F3a). "The node above" is a default when a node
/// is made and a way of showing a reference, never part of the structure: so adding a node changes nothing else, and
/// deleting one never hands its users something else. The document's worked cases 1 and 9, and what F3a owns of 12,
/// are walked here. What an added step takes over, what a delete hands on and asks, and duplicating are F3b's; moves on
/// dependencies and the splice are F4's.
/// </summary>
public sealed class InputsByIdTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(NodeId id) => new(id);

    private static AppState Add(AppState s, params string[] operations) =>
        operations.Aggregate(s, (st, op) => Commands.AddNode(st, Registry, op));

    private static AppState AddAfter(AppState s, NodeId after, string operation) =>
        Commands.AddNode(Commands.Select(s, after), Registry, operation);

    private static async Task<AppState> Settled(AppState s)
    {
        var store = new PumpedStore();
        store.Dispatch(_ => s);
        await store.Settle();
        return store.State;
    }

    private static string Row(AppState s, NodeId id) => NodeText.Describe(s.Graph, Registry, s.Graph[id]);

    // Every node's arguments, by id: what an edit must leave alone.
    private static Dictionary<NodeId, string> Inputs(Graph graph) =>
        Tree.AllNodes(graph).ToDictionary(n => n.Id, n => string.Join("; ", n.Arguments.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => $"{a.Key}={a.Value}")));

    // ----- Worked case 1: a Number between a Box and its Fillet

    [Fact]
    public async Task Case_1_a_number_put_between_a_box_and_its_fillet_changes_nothing_and_the_fillets_row_names_its_input()
    {
        var s = Add(AppState.Empty, "part.box", "op.fillet");
        var (plate, fillet) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        s = Commands.Rename(s, plate, "plate");
        Assert.Equal("Fillet: top edges, 1 mm", Row(s, fillet)); // joined to the plate by the rail: the input isn't written
        Assert.True(Moves.Joined(s.Graph, s.Graph.Nodes, 1));
        var before = await Settled(s);
        var volume = Assert.IsType<PartValue>(before.ResultOf(fillet)).Part.Volume;

        var inputs = Inputs(s.Graph);
        s = AddAfter(s, plate, "value.number");
        Assert.Equal(["part.box", "value.number", "op.fillet"], s.Graph.Nodes.Select(n => n.Operation));
        Assert.Equal(inputs[fillet], Inputs(s.Graph)[fillet]); // still the plate: once it would have been handed the number
        Assert.Equal(Ref(plate), s.Graph[fillet].Arguments["shape"]);

        // No longer directly after the plate: no rail, and the row names its input.
        Assert.False(Moves.Joined(s.Graph, s.Graph.Nodes, 2));
        Assert.Equal("Fillet: plate, top edges of plate, 1 mm", Row(s, fillet));
        var after = await Settled(s);
        Assert.Equal(volume, Assert.IsType<PartValue>(after.ResultOf(fillet)).Part.Volume, 9);
    }

    [Fact]
    public void A_node_put_between_names_the_node_now_further_away_in_the_same_undo_step()
    {
        // The box has no name while its fillet comes straight after it. A node put between them leaves the fillet's row
        // needing one, so the box is named as the node is added: one step, and undo takes both away.
        var s = Add(AppState.Empty, "part.box", "op.fillet");
        var (box, fillet) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        Assert.Null(s.Graph[box].Name);
        var graph = s.Graph;

        s = AddAfter(s, box, "part.cylinder");
        Assert.Equal("box1", s.Graph[box].Name);
        Assert.Equal("Fillet: box1, top edges of box1, 1 mm", Row(s, fillet));
        Assert.Null(s.Graph.Nodes[1].Name); // the cylinder: nothing refers to it
        Assert.Same(graph, Commands.Undo(s).Graph);
    }

    // ----- Adding changes nothing but the new node (and the name a row then needs)

    [Theory]
    [InlineData("value.number")]
    [InlineData("part.cylinder")]
    [InlineData("op.fillet")]
    [InlineData("op.move")]
    [InlineData("op.cut")]
    [InlineData("select.edges")]
    [InlineData("flow.if")]
    [InlineData("flow.repeat")]
    [InlineData("value.group")]
    public void A_node_added_anywhere_changes_no_other_nodes_input(string operation)
    {
        // The bracket, where six inputs work on the node before them. Whatever is added after any node, every other
        // node's inputs are what they were, to the letter: nothing is re-linked, whatever the new node makes.
        var bracket = Examples.Bracket();
        var inputs = Inputs(bracket);
        foreach (var after in bracket.Nodes)
        {
            var s = AddAfter(AppState.Empty with { Graph = bracket }, after.Id, operation);
            var added = s.Selected!.Value;
            Assert.Equal(bracket.Nodes.Count + 1, s.Graph.Nodes.Count);
            foreach (var (id, was) in inputs)
            {
                Assert.Equal(was, Inputs(s.Graph)[id]);
            }

            // The new node's lead is the node it was added after, by id.
            var lead = Commands.OperationOf(s.Graph, Registry, operation)!.Parameters.FirstOrDefault(p => p.Lead);
            if (lead is not null && s.Graph[added].Arguments.TryGetValue(lead.Name, out var given) && given is NodeReference r)
            {
                Assert.Equal(after.Id, r.Node);
            }
        }
    }

    [Fact]
    public async Task A_cylinder_added_under_a_plate_is_not_handed_to_the_plates_fillet()
    {
        // The first half of worked case 2: the cylinder has nothing to carry on, so nothing below it changes.
        var s = Add(AppState.Empty, "part.box", "op.fillet");
        var (plate, fillet) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        var before = Assert.IsType<PartValue>((await Settled(s)).ResultOf(fillet)).Part.Volume;
        s = AddAfter(s, plate, "part.cylinder");
        Assert.Equal(Ref(plate), s.Graph[fillet].Arguments["shape"]);
        Assert.Equal(before, Assert.IsType<PartValue>((await Settled(s)).ResultOf(fillet)).Part.Volume, 9);
    }

    // ----- Adding for a selection: the one node below, on purpose

    [Fact]
    public void A_step_added_for_picks_takes_the_place_of_the_solid_for_the_one_node_below_and_no_other()
    {
        var s = Add(AppState.Empty, "part.box", "op.move", "op.move");
        var (box, first, second) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id, s.Graph.Nodes[2].Id);
        s = Commands.SetArgument(s, second, "shape", Ref(box)); // also the box, from further away
        var steps = SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
        s = Commands.AddForSelection(s, Registry, "op.fillet", SelectorOf.Edges, steps, "", box);
        var fillet = s.Graph.Nodes[1];
        Assert.Equal("op.fillet", fillet.Operation);
        Assert.Equal(Ref(box), fillet.Arguments["shape"]);
        Assert.Equal(Ref(box), Assert.IsType<Call>(fillet.Arguments["edges"]).Arguments["shape"]);
        Assert.Equal(Ref(fillet.Id), s.Graph[first].Arguments["shape"]);  // the node straight after: it works on the fillet now
        Assert.Equal(Ref(box), s.Graph[second].Arguments["shape"]);       // any other keeps the box
    }

    [Fact]
    public void A_selector_node_added_for_picks_is_never_handed_to_a_node_that_works_on_the_solid()
    {
        // Edges aren't a solid: the fillet below keeps the box, and its selector keeps selecting from the box.
        var s = Add(AppState.Empty, "part.box", "op.fillet");
        var (box, fillet) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        var inputs = Inputs(s.Graph)[fillet];
        s = Commands.AddForSelection(s, Registry, "select.edges", SelectorOf.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z)"), "", box);
        Assert.Equal("select.edges", s.Graph.Nodes[1].Operation);
        Assert.Equal(Ref(box), s.Graph.Nodes[1].Arguments["shape"]);
        Assert.Equal(inputs, Inputs(s.Graph)[fillet]);
    }

    // ----- Deleting: no node is handed something else

    [Fact]
    public async Task Deleting_a_node_leaves_the_inputs_that_used_it_missing_and_each_node_says_what_it_needs()
    {
        // A plate, a boss moved, and a join of the two; then the join moved (called fillet below, as any step after it). Delete the moved boss.
        var s = Add(AppState.Empty, "part.box", "part.cylinder", "op.move", "op.join", "op.move");
        var nodes = s.Graph.Nodes;
        var (plate, moved, join, fillet) = (nodes[0].Id, nodes[2].Id, nodes[3].Id, nodes[4].Id);
        s = Commands.SetArgument(s, join, "target", Ref(plate));
        s = Commands.SetArgument(s, join, "tool", Ref(moved));
        Assert.IsType<PartValue>((await Settled(s)).ResultOf(fillet));

        var graph = s.Graph;
        s = Commands.DeleteNode(s, moved);
        Assert.Null(s.Graph.Find(moved));
        Assert.False(s.Graph[join].Arguments.ContainsKey("tool")); // missing: not the cylinder now before it, and not left pointing at nothing
        Assert.Equal(Ref(plate), s.Graph[join].Arguments["target"]);
        Assert.Equal(Ref(join), s.Graph[fillet].Arguments["shape"]); // nothing else is touched
        Assert.Same(graph, Commands.Undo(s).Graph); // one step

        var after = await Settled(s);
        var error = Assert.IsType<ErrorValue>(after.ResultOf(join));
        Assert.Equal("swarf.missing-argument", error.Code);
        Assert.Equal("Join needs Tool.", error.Message);
        Assert.Equal("swarf.not-run", Assert.IsType<ErrorValue>(after.ResultOf(fillet)).Code);
    }

    [Fact]
    public async Task Deleting_the_node_before_one_that_works_on_it_does_not_hand_it_the_node_before_that()
    {
        // Box, cylinder, fillet of the cylinder. With "the node above", deleting the cylinder gave the fillet the box.
        var s = Add(AppState.Empty, "part.box", "part.cylinder", "op.fillet");
        var (cylinder, fillet) = (s.Graph.Nodes[1].Id, s.Graph.Nodes[2].Id);
        s = Commands.DeleteNode(s, cylinder);
        var node = s.Graph[fillet];
        Assert.False(node.Arguments.ContainsKey("shape"));
        Assert.False(Assert.IsType<Call>(node.Arguments["edges"]).Arguments.ContainsKey("shape")); // its selector's solid too
        Assert.False(Moves.Joined(s.Graph, s.Graph.Nodes, 1)); // not joined to the box now before it
        var error = Assert.IsType<ErrorValue>((await Settled(s)).ResultOf(fillet));
        Assert.Equal("Fillet needs Shape.", error.Message);
    }

    [Fact]
    public async Task Deleting_what_an_if_or_a_loop_works_on_takes_its_From_away_and_what_used_it_says_so()
    {
        var s = Add(AppState.Empty, "part.box", "flow.repeat");
        var (box, loop) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        s = Commands.AddInto(s, Registry, "op.move", loop, "body");
        var move = s.Graph[loop].Blocks[0].Nodes[0].Id;
        Assert.Equal(Ref(box), s.Graph[loop].Arguments["from"]);
        Assert.Equal(Ref(loop), s.Graph[move].Arguments["shape"]);

        s = Commands.DeleteNode(s, box);
        Assert.False(s.Graph[loop].Arguments.ContainsKey("from"));
        Assert.Equal(Ref(loop), s.Graph[move].Arguments["shape"]); // still the running result, which now has nothing to start from
        var after = await Settled(s);
        var error = Assert.IsType<ErrorValue>(after.ResultOf(loop));
        Assert.Contains("From", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_input_with_a_default_keeps_its_reference_and_fails_loudly_rather_than_fall_back_to_the_default()
    {
        // A box whose length is a number node's. Taken away, the length would be the default 10 mm without a word: a
        // result quietly shown as right. So that input is left as it is, and the box says what it used has gone.
        var s = Add(AppState.Empty, "value.number", "part.box");
        var (width, box) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        s = Commands.Rename(s, width, "width");
        s = Commands.SetArgument(s, box, "length", Ref(width));
        s = Commands.DeleteNode(s, width);
        Assert.Equal(Ref(width), s.Graph[box].Arguments["length"]);
        var error = Assert.IsType<ErrorValue>((await Settled(s)).ResultOf(box));
        Assert.Equal("swarf.missing-node", error.Code);
        Assert.Contains("Length", error.Message, StringComparison.Ordinal);
    }

    // ----- Worked case 9: the first node of a block

    [Fact]
    public void Case_9_in_an_empty_group_the_lead_is_the_node_before_the_group()
    {
        // The search for a lead walks outwards. (That it steps over what isn't a solid is D2's rule 1, with F3b.)
        var s = Add(AppState.Empty, "part.box", "value.group");
        var (box, outer) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        s = Commands.AddInto(s, Registry, "value.group", outer, "nodes");
        var inner = s.Graph[outer].Blocks[0].Nodes[0].Id;
        s = Commands.AddInto(s, Registry, "op.fillet", inner, "nodes");
        var fillet = s.Graph[inner].Blocks[0].Nodes[0];
        Assert.Equal(Ref(box), fillet.Arguments["shape"]); // through both groups, to the box before the outer one
        Assert.Equal(Ref(box), Assert.IsType<Call>(fillet.Arguments["edges"]).Arguments["shape"]);
        Assert.Equal(box, Tree.Before(s.Graph, fillet.Id));
        Assert.Null(s.Graph[box].Name); // still the node before it, so not named
        Assert.False(s.Graph[outer].Arguments.ContainsKey("from")); // a group has no From
    }

    [Fact]
    public async Task Case_9_in_a_loops_empty_body_the_lead_is_the_loop_itself_meaning_its_running_result()
    {
        var s = Add(AppState.Empty, "part.box", "flow.repeat");
        var (box, loop) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        Assert.Equal(Ref(box), s.Graph[loop].Arguments["from"]); // the loop's own lead: what its first pass works on
        s = Commands.AddInto(s, Registry, "op.fillet", loop, "body");
        var fillet = s.Graph[loop].Blocks[0].Nodes[0];
        Assert.Equal(Ref(loop), fillet.Arguments["shape"]); // the running result
        Assert.Equal(Ref(loop), Assert.IsType<Call>(fillet.Arguments["edges"]).Arguments["shape"]);
        Assert.Equal(loop, Tree.Before(s.Graph, fillet.Id));
        Assert.Null(s.Graph[loop].Name); // the node before, so no name is needed

        // The next node in the body works on the fillet, the node before it. (That a step added above nodes already
        // working on the running result should take its place for them is the timeline of D2, with F3b.)
        s = Commands.AddInto(s, Registry, "op.move", loop, "body");
        Assert.Equal(Ref(fillet.Id), s.Graph[loop].Blocks[0].Nodes[1].Arguments["shape"]);

        // One pass rounds the box's top edges; the loop runs three, each on the last's result, and the third finds
        // nothing sharp left to round, which is the loop's error, said by pass.
        s = Commands.SetArgument(s, loop, "count", new Literal(new NumberValue(1, Dimension.None)));
        var settled = await Settled(s);
        Assert.True(Assert.IsType<PartValue>(settled.ResultOf(loop)).Part.Volume < 1000);
    }

    [Theory]
    [InlineData("flow.if", "then")]
    [InlineData("flow.if", "else")]
    [InlineData("flow.switch", "default")]
    [InlineData("flow.while", "condition")]
    [InlineData("flow.until", "body")]
    public void Case_9_in_a_branch_or_a_condition_the_lead_is_the_block_s_owner(string flow, string block)
    {
        var s = Add(AppState.Empty, "part.box", flow);
        var (box, owner) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        Assert.Equal(Ref(box), s.Graph[owner].Arguments["from"]);
        s = Commands.AddInto(s, Registry, "op.move", owner, block);
        var move = s.Graph[owner].Block(block)!.Nodes[0];
        Assert.Equal(Ref(owner), move.Arguments["shape"]);
        Assert.True(Moves.Joined(s.Graph, s.Graph[owner].Block(block)!.Nodes, 0)); // anchored to the block's start
    }

    [Fact]
    public async Task Case_9_in_a_functions_body_the_first_node_has_no_node_before_it_and_says_what_it_needs()
    {
        // That it should take the function's first input, where that fits, is D2's rule 1 (F3b). Until then it is left
        // missing, loudly: never a guess.
        var s = Commands.NewFunction(AppState.Empty, "Round");
        s = Commands.AddNode(s, Registry, "op.fillet");
        var fillet = Tree.Nodes(s)[0];
        Assert.False(fillet.Arguments.ContainsKey("shape"));
        Assert.False(fillet.Arguments.ContainsKey("edges"));
        Assert.Null(Tree.Before(s.Graph, fillet.Id));
        var error = Assert.IsType<ErrorValue>((await Settled(s)).ResultOf(fillet.Id));
        Assert.Equal("Fillet needs Shape.", error.Message);
    }

    // ----- Worked case 12, as far as F3a goes: the loop a duplicate would copy

    [Fact]
    public async Task Case_12_a_loops_body_refers_to_the_loop_for_its_running_result_and_its_variable_and_its_From_is_an_input_like_any()
    {
        // A Repeat named holes whose body has hole, a Cut of the running result, placed by the loop's variable. Every
        // reference a copy would have to follow is by id: to the owner, to the variable's loop, and From. (Duplicating
        // it, with holes2 and hole2, is F3b's.)
        var plate = Node.Create("part.box", 1, ("length", Mm(60)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var loop = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(3, Dimension.None))), ("from", Ref(plate.Id))).WithName("holes");
        var pitch = new Call("math.multiply", 1, Node.Args(("a", new LoopVariable(loop.Id)), ("b", Mm(10)), ("bare", new Literal(new TextValue("")))));
        var x = Node.Create("value.vector", 1, ("x", pitch)).WithName("at");
        var tool = Node.Create("part.cylinder", 1, ("radius", Mm(2)), ("height", Mm(20)));
        var placed = Node.Create("op.move", 1, ("shape", Ref(tool.Id)), ("by", Ref(x.Id)));
        var hole = Node.Create("op.cut", 1, ("target", Ref(loop.Id)), ("tool", Ref(placed.Id))).WithName("hole");
        var graph = Graph.Of(plate, loop.WithBlocks(Block.Of("body", x, tool, placed, hole)));

        var s = await Settled(AppState.Empty with { Graph = graph });
        Assert.Equal(6000 - 3 * Math.PI * 4 * 5, Assert.IsType<PartValue>(s.ResultOf(loop.Id)).Part.Volume, 3);
        Assert.Equal("Repeat: 3", Row(s, loop.Id)); // from the plate, the node before: joined by the rail
        Assert.Equal("Cut: holes", Row(s, hole.Id)); // the running result, by the loop's name; the tool is the node before
        var read = Core.Files.GraphFile.Read(Core.Files.GraphFile.Write(graph));
        Assert.Equal(Ref(plate.Id), read[loop.Id].Arguments["from"]);
        Assert.Equal(Ref(loop.Id), read[hole.Id].Arguments["target"]);
        Assert.Equal(new LoopVariable(loop.Id), Assert.IsType<Call>(read[x.Id].Arguments["x"]).Arguments["a"]);
    }

    // ----- What the node before is, and what a reference to an owner means

    [Fact]
    public void The_node_before_is_the_one_before_it_or_what_its_block_starts_from()
    {
        var box = Node.Create("part.box", 1).WithName("box");
        var inList = Node.Create("part.sphere", 1);
        var list = Node.Create(Flow.List, 1).WithBlocks(Block.Of("items", inList));
        var inBranch = Node.Create("part.sphere", 1);
        var second = Node.Create("part.sphere", 1);
        var test = Node.Create(Flow.If, 1, ("from", Ref(box.Id))).WithBlocks(Block.Of("then", inBranch, second), Block.Of("else"));
        var inFunction = Node.Create("part.sphere", 1);
        var graph = Graph.Of(box, list, test) with { Functions = [new Function("fn.f", "F", [], [inFunction])] };

        Assert.Null(Tree.Before(graph, box.Id));
        Assert.Equal(box.Id, Tree.Before(graph, list.Id));
        Assert.Equal(box.Id, Tree.Before(graph, inList.Id));   // a list gives its items nothing: the node before the list
        Assert.Equal(test.Id, Tree.Before(graph, inBranch.Id)); // an if: what it works on
        Assert.Equal(inBranch.Id, Tree.Before(graph, second.Id));
        Assert.Null(Tree.Before(graph, inFunction.Id));

        // From inside, a reference to the if means its From, followed to the node behind it; from outside, the if.
        Assert.Equal(box.Id, Tree.Meant(graph, inBranch.Id, test.Id));
        Assert.Equal(test.Id, Tree.Meant(graph, list.Id, test.Id));
    }

    [Fact]
    public void Only_the_lead_and_solids_join_a_number_that_names_the_node_before_is_always_written()
    {
        // A box sized by the number straight before it. The number is named in the box's row, and the two aren't
        // joined: leaving a size out of "Box: width × 20 × 10" would show a different box.
        var width = Node.Create("value.number", 1, ("value", Mm(40))).WithName("width");
        var box = Node.Create("part.box", 1, ("length", Ref(width.Id)), ("width", Mm(20)), ("height", Mm(10)));
        var graph = Graph.Of(width, box);
        Assert.False(Moves.Joined(graph, graph.Nodes, 1));
        Assert.Equal("Box: width × 20 mm × 10 mm", NodeText.Describe(graph, Registry, box));

        // A path into the node before is one of its values, not the node: named, and not joined.
        var group = Node.Create(Flow.Group, 1).WithName("sizes").WithBlocks(Block.Of("nodes", width));
        var sized = Node.Create("part.box", 1, ("length", new PathReference(Ref(group.Id), [new NameStep("width")])), ("width", Mm(20)), ("height", Mm(10)));
        graph = Graph.Of(group, sized);
        Assert.False(Moves.Joined(graph, graph.Nodes, 1));
        Assert.Equal("Box: sizes.width × 20 mm × 10 mm", NodeText.Describe(graph, Registry, sized));
    }

    // ----- The inspector always names the input

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }

    private static ComboBox Source(MainView view, string parameter) =>
        view.GetVisualDescendants().OfType<ComboBox>().First(c => c.Name == $"Source.{parameter}");

    [AvaloniaFact]
    public async Task The_inspector_names_the_input_with_an_arrow_at_the_node_before_and_has_no_node_above_to_choose()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.Rename(s, s.Graph.Nodes[0].Id, "plate"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.cylinder"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.move"));
        await Settle(view);

        // The move works on the cylinder, the node before it: named, and marked with the arrow.
        var shape = Source(view, "shape");
        var labels = shape.Items.Select(i => i!.ToString()!).ToList();
        Assert.DoesNotContain(labels, l => l.Contains("node above", StringComparison.OrdinalIgnoreCase));
        Assert.StartsWith(Views.Inspector.BeforeMark + "Cylinder", shape.SelectedItem!.ToString(), StringComparison.Ordinal);
        Assert.Contains(labels, l => l.StartsWith("plate (", StringComparison.Ordinal));
        Assert.Single(labels, l => l.StartsWith(Views.Inspector.BeforeMark, StringComparison.Ordinal));

        // Choosing the plate, further up, names nothing new (it has a name) and the row then writes it.
        shape.SelectedItem = shape.Items.First(i => i!.ToString()!.StartsWith("plate (", StringComparison.Ordinal));
        await Settle(view);
        var move = view.Store.State.Graph.Nodes[2];
        Assert.Equal(new NodeReference(view.Store.State.Graph.Nodes[0].Id), move.Arguments["shape"]);
        Assert.StartsWith("plate (", Source(view, "shape").SelectedItem!.ToString(), StringComparison.Ordinal);
        Assert.StartsWith("Move: plate", NodeText.Describe(view.Store.State.Graph, registry, move), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task In_a_branch_the_inspector_offers_what_the_if_works_on_and_a_new_if_shows_its_From()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "flow.if"));
        await Settle(view);
        var test = view.Store.State.Graph.Nodes[1].Id;
        Assert.StartsWith(Views.Inspector.BeforeMark + "Box", Source(view, "from").SelectedItem!.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Source(view, "from").Items, i => i!.ToString() == "A value"); // From is never typed in

        view.Store.Dispatch(s => Commands.AddInto(s, registry, "op.move", test, "then"));
        await Settle(view);
        var chosen = Source(view, "shape").SelectedItem!.ToString()!;
        Assert.StartsWith(Views.Inspector.BeforeMark, chosen, StringComparison.Ordinal);
        Assert.Contains("what it works on", chosen, StringComparison.Ordinal);
        Assert.IsType<PartValue>(view.Store.State.ResultOf(view.Store.State.Selected!.Value));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_list_draws_the_rail_from_the_references_and_drops_it_when_a_node_comes_between()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.fillet"));
        await Settle(view);
        bool Has(string name) => view.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name);
        string Text(string node) => string.Concat(view.GetVisualDescendants().OfType<Control>().First(c => c.Name == node)
            .GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text + " "));
        Assert.True(Has("Rail2"));
        Assert.Contains("Fillet: top edges, 1 mm", Text("Node2"), StringComparison.Ordinal);

        var box = view.Store.State.Graph.Nodes[0].Id;
        view.Store.Dispatch(s => Commands.AddNode(Commands.Select(s, box), registry, "value.number"));
        await Settle(view);
        Assert.False(Has("Rail3")); // the fillet is third now, and isn't joined to the number before it
        Assert.False(Has("Rail2"));
        Assert.Contains("Fillet: box1, top edges of box1, 1 mm", Text("Node3"), StringComparison.Ordinal);
        window.Close();
    }
}
