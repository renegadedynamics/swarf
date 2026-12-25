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
/// is made and a way of showing a reference, never part of the structure: so no node comes to use something else by
/// where it sits. What an added step takes over, what a delete hands on and asks, and duplicating (D2; pull request
/// F3b) change inputs on purpose, and say so: the tests here that F3b changed are rewritten for that, and the
/// document's worked cases are walked in <see cref="WorkedCaseTests"/>. Moves on dependencies and the splice are F4's.
/// </summary>
public sealed class InputsByIdTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(NodeId id) => new(id);

    // Each node added, and any selector it holds with no rule given the top ones at once, as a maker would choose (D7
    // chooses none for the maker).
    private static AppState Add(AppState s, params string[] operations) =>
        operations.Aggregate(s, (st, op) => Sel.Ruled(Commands.AddNode(st, Registry, op)));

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

    // Whether an argument refers to a node, plainly or in a selector written into it.
    private static bool Refers(Argument argument, NodeId id) => argument switch
    {
        NodeReference r => r.Node == id,
        Call or Selector => Nested.In(argument).Any(a => Refers(a, id)),
        _ => false,
    };

    // Every node's arguments, by id: what an edit must leave alone. Not what a selector remembers, which each edit brings up to date (C14).
    private static Dictionary<NodeId, string> Inputs(Graph graph) =>
        Tree.AllNodes(graph).ToDictionary(n => n.Id, n => string.Join("; ", n.Arguments.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => $"{a.Key}={(a.Value is Selector selector ? selector.Moved(null, CaseMap.Empty) : a.Value)}")));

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
        Assert.Equal(Ref(plate), Sel.Of(s.Graph[fillet]));

        // No longer directly after the plate: no rail, and the row names its input.
        Assert.False(Moves.Joined(s.Graph, s.Graph.Nodes, 2));
        Assert.Equal("Fillet: top edges of plate, 1 mm", Row(s, fillet));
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
        Assert.Equal("Fillet: top edges of box1, 1 mm", Row(s, fillet));
        // The cylinder: nothing refers to it, and that is said (D2, rule 4; F3b), so it is named, as the message names it.
        Assert.Equal("cylinder1", s.Graph.Nodes[1].Name);
        Assert.Equal("Nothing uses cylinder1.", Telling.Text(s.Graph, Registry, s.Told!));
        Assert.Same(graph, Commands.Undo(s).Graph);
    }

    // ----- Adding changes only what the new node takes the place of, and says each

    [Theory]
    [InlineData("value.number", false)]
    [InlineData("part.cylinder", false)]
    [InlineData("select.edges", false)]
    [InlineData("value.group", false)]
    [InlineData("op.fillet", true)]
    [InlineData("op.move", true)]
    [InlineData("op.cut", true)]
    [InlineData("flow.if", true)]
    [InlineData("flow.repeat", true)]
    public void A_node_added_anywhere_changes_no_other_nodes_input_but_those_it_says(string operation, bool carriesOn)
    {
        // Rewritten with D2's timeline (F3b). With inputs by id alone (F3a) nothing added changed any other node, whatever
        // it made. Now a node with no base still changes nothing, ever (rule 5); one that carries a shape on takes its
        // base's place below (rule 3), and every input it changes is one it says, and no other. The bracket, where six
        // inputs work on the node before them, and a node added after each of its nodes.
        var bracket = Examples.Bracket();
        var inputs = Inputs(bracket);
        var changedSomewhere = false;
        foreach (var after in bracket.Nodes)
        {
            var s = AddAfter(AppState.Empty with { Graph = bracket }, after.Id, operation);
            var added = s.Selected!.Value;
            Assert.Equal(bracket.Nodes.Count + 1, s.Graph.Nodes.Count);
            var said = (s.Told?.Changes ?? []).Select(c => c.Node).ToHashSet();
            foreach (var (id, was) in inputs)
            {
                Assert.True(was == Inputs(s.Graph)[id] != said.Contains(id), $"{operation} after {after.Operation}: {s.Graph[id].Operation} changed, or was said to, and not both.");
            }

            Assert.True(carriesOn || said.Count == 0, $"{operation} has no base: nothing below it changes.");
            changedSomewhere |= said.Count > 0;

            // What it says now uses it does: each changed input refers to the new node where it referred to its base.
            foreach (var change in s.Told?.Changes ?? [])
            {
                Assert.True(Refers(change.Now!, added));
                Assert.False(Refers(change.Was!, added));
            }

            // The new node's lead is the node it was added after, by id, where that gives what the lead takes.
            var lead = Commands.OperationOf(s.Graph, Registry, operation)!.Parameters.FirstOrDefault(p => p.Lead);
            if (lead is not null && s.Graph[added].Arguments.TryGetValue(lead.Name, out var given) && given is NodeReference r)
            {
                Assert.Equal(after.Id, r.Node);
            }
        }

        Assert.Equal(carriesOn, changedSomewhere);
    }

    [Fact]
    public async Task A_cylinder_added_under_a_plate_is_not_handed_to_the_plates_fillet()
    {
        // The first half of worked case 2: the cylinder has nothing to carry on, so nothing below it changes.
        var s = Add(AppState.Empty, "part.box", "op.fillet");
        var (plate, fillet) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        var before = Assert.IsType<PartValue>((await Settled(s)).ResultOf(fillet)).Part.Volume;
        s = AddAfter(s, plate, "part.cylinder");
        Assert.Equal(Ref(plate), Sel.Of(s.Graph[fillet]));
        Assert.Equal(before, Assert.IsType<PartValue>((await Settled(s)).ResultOf(fillet)).Part.Volume, 9);
    }

    // ----- Adding for a selection: the timeline, as any added step

    [Fact]
    public void A_step_added_for_picks_takes_the_place_of_the_solid_for_every_node_below_and_says_so()
    {
        // Rewritten with D2's timeline (F3b): it was the one node straight below, and no other, in silence.
        var s = Add(AppState.Empty, "part.box", "op.move", "op.move");
        var (box, first, second) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id, s.Graph.Nodes[2].Id);
        s = Commands.SetArgument(s, second, "shape", Ref(box)); // also the box, from further away
        var steps = SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
        s = Commands.AddForSelection(s, Registry, "op.fillet", Selects.Edges, steps, null, box);
        var fillet = s.Graph.Nodes[1];
        Assert.Equal("op.fillet", fillet.Operation);
        Assert.False(fillet.Arguments.ContainsKey("shape")); // no shape of its own (D4): its edges are the box's
        Assert.Equal(Ref(box), Sel.Of(fillet));
        Assert.Equal(Ref(fillet.Id), s.Graph[first].Arguments["shape"]);  // the node straight after: it works on the fillet now
        Assert.Equal(Ref(fillet.Id), s.Graph[second].Arguments["shape"]); // and so does every other below that used the box
        Assert.Equal("fillet1", s.Graph[fillet.Id].Name);
        Assert.Equal("2 inputs now use fillet1: node 3, node 4.", Telling.Text(s.Graph, Registry, s.Told!));
    }

    [Fact]
    public void A_selector_node_added_for_picks_is_never_handed_to_a_node_that_works_on_the_solid()
    {
        // Edges aren't a solid: the fillet below keeps the box, and its selector keeps selecting from the box.
        var s = Add(AppState.Empty, "part.box", "op.fillet");
        var (box, fillet) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        var inputs = Inputs(s.Graph)[fillet];
        s = Commands.AddForSelection(s, Registry, "select.edges", Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null, box);
        Assert.Equal("select.edges", s.Graph.Nodes[1].Operation);
        Assert.Equal(Ref(box), Sel.Of(s.Graph.Nodes[1], "select"));
        Assert.Equal(inputs, Inputs(s.Graph)[fillet]);
    }

    // ----- Deleting: a node's users are handed its base, by the references, never by where they sit

    [Fact]
    public async Task Deleting_a_node_hands_its_users_its_base_and_asks_first()
    {
        // Rewritten with D2's delete (F3b). With inputs by id alone (F3a) the join's tool was left missing; now the join
        // is handed what the deleted move worked on, its base, and the maker is asked first.
        // A plate, a boss moved, and a join of the two, as a new Join makes it; then the join moved. Delete the moved boss.
        var s = Add(AppState.Empty, "part.box", "part.cylinder", "op.move", "op.join", "op.move");
        var nodes = s.Graph.Nodes;
        var (plate, boss, moved, join, last) = (nodes[0].Id, nodes[1].Id, nodes[2].Id, nodes[3].Id, nodes[4].Id);
        Assert.Equal(Ref(plate), s.Graph[join].Arguments["target"]); // the nearest solid above the tool, off its chain
        Assert.Equal(Ref(moved), s.Graph[join].Arguments["tool"]);
        Assert.IsType<PartValue>((await Settled(s)).ResultOf(last));

        var plan = Deleting.Plan(s.Graph, Registry, moved)!;
        Assert.True(plan.Asks);
        Assert.Equal("Delete node 3? node 4's tool will be node 2 instead.", Deleting.Question(s.Graph, Registry, plan));

        var graph = s.Graph;
        s = Commands.DeleteNode(s, moved);
        Assert.Null(s.Graph.Find(moved));
        Assert.Equal(Ref(boss), s.Graph[join].Arguments["tool"]); // the move's base: the cylinder it moved
        Assert.Equal(Ref(plate), s.Graph[join].Arguments["target"]);
        Assert.Equal(Ref(join), s.Graph[last].Arguments["shape"]); // nothing else is touched
        Assert.Same(graph, Commands.Undo(s).Graph); // one step
        Assert.IsType<PartValue>((await Settled(s)).ResultOf(last));
    }

    [Fact]
    public async Task Deleting_a_node_with_no_base_leaves_the_inputs_that_used_it_missing_and_each_node_says_what_it_needs()
    {
        // The cylinder itself: a source, with nothing to hand on. The move that used it is left missing, loudly.
        var s = Add(AppState.Empty, "part.box", "part.cylinder", "op.move", "op.join");
        var nodes = s.Graph.Nodes;
        var (boss, moved, join) = (nodes[1].Id, nodes[2].Id, nodes[3].Id);
        var plan = Deleting.Plan(s.Graph, Registry, boss)!;
        Assert.Equal("Delete node 2? node 3 will have nothing to move.", Deleting.Question(s.Graph, Registry, plan));
        s = Commands.DeleteNode(s, boss);
        Assert.False(s.Graph[moved].Arguments.ContainsKey("shape")); // missing: not the box now before it, and not left pointing at nothing
        var after = await Settled(s);
        var error = Assert.IsType<ErrorValue>(after.ResultOf(moved));
        Assert.Equal("swarf.missing-argument", error.Code);
        Assert.Equal("Move needs Shape.", error.Message);
        Assert.Equal("swarf.not-run", Assert.IsType<ErrorValue>(after.ResultOf(join)).Code);
    }

    [Fact]
    public async Task Deleting_the_node_before_one_that_works_on_it_does_not_hand_it_the_node_before_that()
    {
        // Box, cylinder, fillet of the cylinder. With "the node above", deleting the cylinder gave the fillet the box.
        var s = Add(AppState.Empty, "part.box", "part.cylinder", "op.fillet");
        var (cylinder, fillet) = (s.Graph.Nodes[1].Id, s.Graph.Nodes[2].Id);
        s = Commands.DeleteNode(s, cylinder);
        var node = s.Graph[fillet];
        // Its edges were the cylinder's (D4): the selector keeps its rule, and its shape is a missing input saying what
        // went, never the box now before it.
        Assert.Equal(new Missing("the Cylinder it used", "the Cylinder it used"), Sel.Of(node));
        Assert.False(Moves.Joined(s.Graph, s.Graph.Nodes, 1)); // not joined to the box now before it
        var error = Assert.IsType<ErrorValue>((await Settled(s)).ResultOf(fillet));
        Assert.Equal("swarf.missing-input", error.Code);
        Assert.Equal("The selector's shape needs a solid or a sketch: the Cylinder it used was deleted.", error.Message);
    }

    [Fact]
    public async Task Deleting_what_an_if_or_a_loop_works_on_leaves_its_From_missing_and_the_loop_says_so()
    {
        // Rewritten with D2's delete (F3b): From may be left out, so taking it away was quiet unless something used it.
        // Now it is an explicit missing input, and the loop says what it worked on was deleted.
        var s = Add(AppState.Empty, "part.box", "flow.repeat");
        var (box, loop) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        s = Commands.AddInto(s, Registry, "op.move", loop, "body");
        var move = s.Graph[loop].Blocks[0].Nodes[0].Id;
        Assert.Equal(Ref(box), s.Graph[loop].Arguments["from"]);
        Assert.Equal(Ref(loop), s.Graph[move].Arguments["shape"]);

        s = Commands.DeleteNode(s, box);
        Assert.Equal(new Missing("the Box it used", "the Box it used"), s.Graph[loop].Arguments["from"]);
        Assert.Equal(Ref(loop), s.Graph[move].Arguments["shape"]); // still the running result, which now has nothing to start from
        var after = await Settled(s);
        var error = Assert.IsType<ErrorValue>(after.ResultOf(loop));
        Assert.Equal("From needs a value: the Box it used was deleted.", error.Message);
        Assert.True(Assert.IsType<ErrorValue>(after.ResultOf(move)).IsNotRun);
    }

    [Fact]
    public async Task An_input_with_a_default_becomes_a_missing_input_and_fails_loudly_rather_than_fall_back_to_the_default()
    {
        // Rewritten with D2's delete (F3b). A box whose length is a number node's. Taken away, the length would be the
        // default 10 mm without a word: a result quietly shown as right. With inputs by id alone (F3a) the input kept
        // its reference to the node that had gone; now it is an explicit missing input, which says what it was and never
        // works out to the default, and no reference to a node that isn't there is left in the graph.
        var s = Add(AppState.Empty, "value.number", "part.box");
        var (width, box) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        s = Commands.Rename(s, width, "width");
        s = Commands.SetArgument(s, box, "length", Ref(width));
        var plan = Deleting.Plan(s.Graph, Registry, width)!;
        Assert.Equal("Delete width? node 2's length will be missing.", Deleting.Question(s.Graph, Registry, plan));
        s = Commands.DeleteNode(s, width);
        Assert.Equal(new Missing("width", "width"), s.Graph[box].Arguments["length"]);
        Assert.Equal("Box: (missing: was width) × 10 mm × 10 mm", Row(s, box));
        Core.Files.GraphFile.Read(Core.Files.GraphFile.Write(s.Graph)); // it saves, and opens
        var error = Assert.IsType<ErrorValue>((await Settled(s)).ResultOf(box));
        Assert.Equal("swarf.missing-input", error.Code);
        Assert.Equal("Length needs a length: width was deleted.", error.Message);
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
        Assert.Equal(Ref(box), Sel.Of(fillet)); // through both groups, to the box before the outer one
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
        Assert.Equal(Ref(loop), Sel.Of(fillet)); // the running result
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
    public async Task Case_9_in_a_functions_body_the_first_node_takes_the_functions_first_input()
    {
        // Rewritten with D2's rule 1 (F3b): it was left missing, loudly, until the rule that gives it the function's
        // first input, where that fits. There is still no node before it: the input isn't a node.
        var s = Commands.NewFunction(AppState.Empty, "Round");
        s = Commands.AddNode(s, Registry, "op.fillet");
        var fillet = Tree.Nodes(s)[0];
        Assert.Equal(new Input("shape"), Sel.Of(fillet));
        Assert.Null(Tree.Before(s.Graph, fillet.Id));
        // The preview has no default for a solid to work on, and says so.
        var error = Assert.IsType<ErrorValue>((await Settled(s)).ResultOf(fillet.Id));
        Assert.Contains("no default to preview with", error.Message, StringComparison.Ordinal);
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
        var pitch = new Call("math.multiply", 1, Node.Args(("a", new LoopVariable(loop.Id)), ("b", Mm(10))));
        var x = Node.Create("value.vector", 1, ("x", pitch)).WithName("at");
        var tool = Node.Create("part.cylinder", 1, ("diameter", Mm(4)), ("height", Mm(20)));
        var placed = Node.Create("op.move", 1, ("shape", Ref(tool.Id)), ("by", Ref(x.Id)));
        var hole = Node.Create("op.cut", 1, ("target", Ref(loop.Id)), ("tool", Ref(placed.Id))).WithName("hole");
        var graph = Graph.Of(plate, loop.WithBlocks(Block.Of("body", x, tool, placed, hole)));

        var s = await Settled(AppState.Empty with { Graph = graph });
        Assert.Equal(6000 - 3 * Math.PI * 4 * 5, Assert.IsType<PartValue>(s.ResultOf(loop.Id)).Part.Volume, 3);
        Assert.Equal("Repeat: 3", Row(s, loop.Id)); // from the plate, the node before: joined by the rail
        Assert.Equal("Cut: target holes", Row(s, hole.Id)); // the running result, by the loop's name; its tool, the lead, is the node before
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
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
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
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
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
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Sel.Ruled(Commands.AddNode(s, registry, "op.fillet"))); // its top edges chosen (D7 chooses none)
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
        Assert.Contains("Fillet: top edges of box1, 1 mm", Text("Node3"), StringComparison.Ordinal);
        window.Close();
    }
}
