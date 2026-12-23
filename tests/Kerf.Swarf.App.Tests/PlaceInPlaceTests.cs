using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using Dimension = Kerf.Swarf.Core.Values.Dimension;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A step added to an item of a List or a Group takes the item's place (<see cref="Commands.InItsPlace"/>): a part placed
/// with Put on that face, or dragged with Move in the view, is shown, exported and reached by place once, as it now is;
/// the part as drawn moves out to just before the List, where the step still sees it. Undo puts the file back byte for
/// byte. A part in the graph's own chain is placed after it as before.
/// </summary>
public sealed class PlaceInPlaceTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Box(string name, double l, double w, double h) =>
        Node.Create("part.box", 1, ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h))).WithName(name);

    private static Node List(string name, params Node[] nodes) => Node.Create(Flow.List, 1).WithName(name).WithBlocks(Block.Of("items", nodes));

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Group, 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    private static PlacedPick Face(Node of, string steps) => new(of.Id, SelectorSteps.Parse(steps), null);

    private static AppState Put(AppState s, Node lid, Node box) =>
        Commands.AddPlacement(s, Registry.Default, Face(lid, ".GroupBy(Axis.Z).First()"), Face(box, ".GroupBy(Axis.Z).Last()"), "on");

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    private static IReadOnlyList<Node> Items(Graph graph, NodeId list) => [.. graph[list].Blocks[^1].Nodes];

    // How many bodies the model's end shows with nothing selected, and an STL and a 3MF of it hold.
    private static async Task<(int Shown, int Stl, int ThreeMf)> Bodies(AppState s)
    {
        var results = await Run(s.Graph);
        var shown = Commands.WithResults(s with { Selected = null }, s.Graph, results, evaluating: false);
        var view = Shown.For(shown)!;
        // Exported as the view shows it (C8, 0.2.0: export what's shown): the list's shapes together.
        int Exported(ShapeFormat format) =>
            ShapeExport.Write(view.Shape, view.Node, "the parts", format, s.Graph.Settings.Export, TestContext.Current.CancellationToken).Bodies;
        return (view.IsWhole ? view.Items.Count : 1, Exported(ShapeFormat.Stl), Exported(ShapeFormat.ThreeMf));
    }

    [Fact]
    public async Task A_lid_in_a_list_is_placed_in_its_place_shown_and_exported_once_and_undone_byte_for_byte()
    {
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var parts = List("parts", box, lid);
        var s = AppState.Empty with { Graph = Graph.Of(parts) };
        var before = GraphFile.Write(s.Graph);

        var after = Put(s, lid, box);
        var items = Items(after.Graph, parts.Id);
        Assert.Equal(2, items.Count);
        Assert.Equal(box.Id, items[0].Id);
        Assert.Equal(BuiltIn.PlaceAgainst, items[1].Operation);
        Assert.Equal("lid", items[1].Name); // the item keeps its name: parts.lid, parts[1]
        // The lid as drawn sits just before the List, renamed, where the placement still sees it.
        Assert.Equal(lid.Id, after.Graph.Nodes[0].Id);
        Assert.Equal("lid_drawn", after.Graph.Nodes[0].Name);
        Assert.Equal(parts.Id, after.Graph.Nodes[1].Id);
        Assert.NotNull(after.Told?.InPlace);
        Assert.Contains("as drawn sits before parts", Telling.Text(after.Graph, Registry.Default, after.Told!));

        Assert.Equal((2, 2, 2), await Bodies(after));
        var results = await Run(after.Graph);
        var placed = Assert.IsType<PartValue>(Assert.IsType<ListValue>(results[parts.Id]).Items[1]);
        Assert.Equal(10, placed.Part.Shape.Bounds().Value.Minimum.Z, 6);

        var undone = Commands.Undo(after);
        Assert.Equal(before, GraphFile.Write(undone.Graph));
    }

    [Fact]
    public async Task A_reference_by_place_reaches_the_placed_part_and_one_by_id_the_part_as_drawn()
    {
        // parts[1] is the item, so it reaches the placed lid; the lid by its id is the lid as drawn, which the placement's
        // own Face selects of (the one rule: by id, that node; by place or name in the List, the item).
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var parts = List("parts", box, lid);
        var second = Node.Create("op.move", 1, ("shape", new PathReference(new NodeReference(parts.Id), [new IndexStep(1)])),
            ("by", Literals.Vector(0, 0, 0)));
        var s = AppState.Empty with { Graph = Graph.Of(parts, second) };
        var after = Put(s, lid, box);
        var results = await Run(after.Graph);
        Assert.Equal(10, Assert.IsType<PartValue>(results[second.Id]).Part.Shape.Bounds().Value.Minimum.Z, 6);
        Assert.Equal(0, Assert.IsType<PartValue>(results[lid.Id]).Part.Shape.Bounds().Value.Minimum.Z, 6);
    }

    [Fact]
    public async Task Later_items_using_the_lid_take_the_placed_lid_and_a_use_outside_keeps_the_lid_as_drawn()
    {
        // The one rule (D2, as for any step added): what uses the lid after the step, in its block, now uses the step,
        // said and each can be put back: a Move of the lid and a Cut by it, later in the List. What uses it outside the
        // List, after it (a copy of the lid as drawn), keeps that, as does the step's own Face.
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var lifted = Node.Create("op.move", 1, ("shape", new NodeReference(lid.Id)), ("by", Literals.Vector(0, 0, 1))).WithName("lifted");
        var block = Box("block", 50, 50, 50);
        var cut = Node.Create("op.cut", 1, ("target", new NodeReference(block.Id)), ("tool", new NodeReference(lid.Id))).WithName("cut");
        var parts = List("parts", box, lid, lifted, block, cut);
        var copy = Node.Create("op.move", 1, ("shape", new NodeReference(lid.Id)), ("by", Literals.Vector(100, 0, 0))).WithName("copy");
        var after = Put(AppState.Empty with { Graph = Graph.Of(parts, copy) }, lid, box);
        IReadOnlyList<Node> items(AppState st) => Items(st.Graph, parts.Id);
        var results = await Run(after.Graph);
        var step = new NodeReference(items(after)[1].Id);
        Assert.Equal(step, after.Graph[lifted.Id].Arguments["shape"]);
        Assert.Equal(step, after.Graph[cut.Id].Arguments["tool"]);
        Assert.Equal(2, after.Told!.Changes.Count);
        Assert.Equal(11, Assert.IsType<PartValue>(results[lifted.Id]).Part.Shape.Bounds().Value.Minimum.Z, 6);
        Assert.Equal(new NodeReference(lid.Id), after.Graph[copy.Id].Arguments["shape"]);
        Assert.Equal(0, Assert.IsType<PartValue>(results[copy.Id]).Part.Shape.Bounds().Value.Minimum.Z, 6);
    }

    [Fact]
    public async Task An_item_that_uses_another_item_is_placed_beside_itself_and_that_is_said()
    {
        // lid_raised turns lid, inside parts: taken out of the List it would lose sight of lid. So the step goes after it,
        // as any step does, and the edit says the List now holds both, why, and what to do; never a fault. (Dragged by its
        // arrows a Move is never moved by another: its own arrows edit it, and AddPlaced refuses one, tested below.)
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var raised = Node.Create("op.rotate", 1, ("shape", new NodeReference(lid.Id)), ("axis", new Literal(AxisValue.Named("Z")!)),
            ("angle", new Literal(new NumberValue(10, Dimension.Angle)))).WithName("lid_raised");
        var parts = List("parts", box, lid, raised);
        var s = AppState.Empty with { Graph = Graph.Of(parts) };
        Assert.Equal(["lid"], Commands.Holds(s.Graph, raised.Id));

        var moved = Commands.AddPlaced(s, Registry.Default, raised.Id, "op.move", "by", Literals.Vector(5, 0, 0, NumberUnit.Millimetre));
        Assert.Equal(4, Items(moved.Graph, parts.Id).Count);
        Assert.Contains("parts now holds both lid_raised as it was and lid_raised placed: lid_raised uses lid", moved.Told!.Said);

        var placed = Commands.AddPlacement(s, Registry.Default, Face(raised, ".GroupBy(Axis.Z).First()"), Face(box, ".GroupBy(Axis.Z).Last()"), "on");
        Assert.Equal(4, Items(placed.Graph, parts.Id).Count);
        Assert.Contains("Hide or suppress lid_raised as it was", Telling.Text(placed.Graph, Registry.Default, placed.Told!));
        Assert.IsType<PartValue>((await Run(placed.Graph))[Items(placed.Graph, parts.Id)[3].Id]);
    }

    [Fact]
    public async Task A_placed_part_placed_again_edits_its_placement_and_says_so()
    {
        // The lid on the box, then put on a shelf: the same Place against, its Against the shelf's top now, its turn and
        // slides set back; the List keeps its four items, nothing stacked.
        var box = Box("box", 40, 20, 10);
        var plank = Box("plank", 60, 30, 2);
        var raisedShelf = Node.Create("op.move", 1, ("shape", new NodeReference(plank.Id)), ("by", Literals.Vector(100, 0, 0))).WithName("shelf");
        var lid = Box("lid", 30, 16, 4);
        var parts = List("parts", box, plank, raisedShelf, lid);
        var first = Put(AppState.Empty with { Graph = Graph.Of(parts) }, lid, box);
        var step = Items(first.Graph, parts.Id)[3];
        Assert.Equal(BuiltIn.PlaceAgainst, step.Operation);
        var turned = Commands.SetArgument(first, step.Id, "turn", new Literal(new NumberValue(90, Dimension.Angle)), Registry.Default);

        var again = Commands.AddPlacement(turned, Registry.Default, Face(step, ".GroupBy(Axis.Z).First()"), Face(raisedShelf, ".GroupBy(Axis.Z).Last()"), "on");
        Assert.Equal(4, Items(again.Graph, parts.Id).Count);
        var edited = again.Graph[step.Id];
        Assert.Equal(new NodeReference(raisedShelf.Id), ((Selector)edited.Arguments["against"]).Of);
        Assert.False(edited.Arguments.ContainsKey("turn"));
        Assert.Equal("lid was on box; now on shelf (its turn, slides and gap set back).", again.Told!.Said);
        var bounds = Assert.IsType<PartValue>((await Run(again.Graph))[step.Id]).Part.Shape.Bounds().Value;
        Assert.Equal(2, bounds.Minimum.Z, 6); // on the plank's top, z = 2
        Assert.Equal(85, bounds.Minimum.X, 6); // centred on x = 100: 85 to 115
    }

    [Fact]
    public void A_Move_is_never_stacked_on_a_Move_by_its_arrows_and_a_lid_before_its_box_is_refused_in_true_words()
    {
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var moved = Node.Create("op.move", 1, ("shape", new NodeReference(box.Id)), ("by", Literals.Vector(1, 0, 0))).WithName("moved");
        var s = AppState.Empty with { Graph = Graph.Of(box, moved) };
        var refused = Commands.AddPlaced(s, Registry.Default, moved.Id, "op.move", "by", Literals.Vector(5, 0, 0, NumberUnit.Millimetre));
        Assert.Same(s.Graph, refused.Graph);
        Assert.Contains("is a Move already", refused.Refusal);

        var parts = List("parts", lid, box);
        var before = AppState.Empty with { Graph = Graph.Of(parts) };
        var (after, problem) = Commands.PlacementSpot(before.Graph, lid.Id, box.Id);
        Assert.Null(after);
        Assert.Equal("lid comes before box in parts, and is placed in its own place there, where it can't see box: move lid below box in the list, then put it on again.", problem);
        Assert.Same(before.Graph, Put(before, lid, box).Graph);
    }

    [Fact]
    public async Task Deleting_the_step_puts_the_lid_back_and_suppressing_it_shows_the_lid_once_unplaced()
    {
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var parts = List("parts", box, lid);
        var placed = Put(AppState.Empty with { Graph = Graph.Of(parts) }, lid, box);
        var step = Items(placed.Graph, parts.Id)[1];

        var plan = Deleting.Plan(placed.Graph, Registry.Default, step.Id)!;
        Assert.Contains("lid goes back into parts as it was drawn.", Deleting.Question(placed.Graph, Registry.Default, plan));
        Assert.Equal([box.Id, lid.Id], Items(plan.After, parts.Id).Select(n => n.Id));
        Assert.Equal("lid", plan.After[lid.Id].Name);
        Assert.Single(plan.After.Nodes);

        var off = Commands.Suppress(placed, step.Id, true);
        Assert.Equal(2, Items(off.Graph, parts.Id).Count);
        var results = await Run(off.Graph);
        var list = Assert.IsType<ListValue>(results[parts.Id]);
        Assert.Equal(2, list.Items.Count);
        Assert.Equal(0, Assert.IsType<PartValue>(OffValue.Shown(list.Items[1])).Part.Shape.Bounds().Value.Minimum.Z, 6);
        Assert.Equal((2, 2, 2), await Bodies(off));
    }

    [Fact]
    public async Task A_group_shows_what_its_own_rule_shows_before_and_after()
    {
        // A Group's shape is its last node that makes a shape (C8): before placing, a Group of box and lid shows the lid
        // alone with nothing selected, and after, the placed lid alone: the Group's rule, not the placement's.
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var parts = Group("parts", box, lid);
        var s = AppState.Empty with { Graph = Graph.Of(parts) };
        var before = await Bodies(s);
        var after = await Bodies(Put(s, lid, box));
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task A_later_items_pattern_and_mirror_of_the_lid_follow_the_placed_lid_and_say_so()
    {
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var row = Node.Create("op.pattern-line", 1, ("shape", new NodeReference(lid.Id)), ("direction", new Literal(AxisValue.Named("X")!)),
            ("spacing", Mm(35)), ("count", new Literal(new NumberValue(2, Dimension.None))), ("result", new Literal(new ChoiceValue("new")))).WithName("row");
        var mirrored = Node.Create("op.mirror", 1, ("shape", new NodeReference(lid.Id)), ("plane", new Literal(PlaneValue.Named("XY")!)),
            ("result", new Literal(new ChoiceValue("new")))).WithName("mirrored");
        var parts = List("parts", box, lid, row, mirrored);
        var after = Put(AppState.Empty with { Graph = Graph.Of(parts) }, lid, box);
        var said = Telling.Text(after.Graph, Registry.Default, after.Told!)!;
        Assert.Contains("row", said);
        Assert.Contains("mirrored", said);
        var results = await Run(after.Graph);
        Assert.Equal(10, Assert.IsType<PartValue>(results[row.Id]).Part.Shape.Bounds().Value.Minimum.Z, 6);
        Assert.Equal(-14, Assert.IsType<PartValue>(results[mirrored.Id]).Part.Shape.Bounds().Value.Minimum.Z, 6);
    }

    [Fact]
    public async Task The_middle_of_three_a_group_and_a_nested_list_are_placed_in_place()
    {
        // The middle of three.
        {
            var box = Box("box", 40, 20, 10);
            var lid = Box("lid", 30, 16, 4);
            var pin = Box("pin", 2, 2, 2);
            var parts = List("parts", box, lid, pin);
            var after = Put(AppState.Empty with { Graph = Graph.Of(parts) }, lid, box);
            Assert.Equal([box.Id, null, pin.Id], Items(after.Graph, parts.Id).Select(n => n.Operation == BuiltIn.PlaceAgainst ? (NodeId?)null : n.Id));
            Assert.Equal(3, (await Bodies(after)).Stl);
        }

        // A group.
        {
            var box = Box("box", 40, 20, 10);
            var lid = Box("lid", 30, 16, 4);
            var parts = Group("parts", box, lid);
            var after = Put(AppState.Empty with { Graph = Graph.Of(parts) }, lid, box);
            Assert.Equal(2, Items(after.Graph, parts.Id).Count);
            Assert.Equal(lid.Id, after.Graph.Nodes[0].Id);
        }

        // A list in a list: the lid as drawn goes out of both, so neither shows it.
        {
            var box = Box("box", 40, 20, 10);
            var lid = Box("lid", 30, 16, 4);
            var inner = List("inner", box, lid);
            var outer = List("outer", inner);
            var after = Put(AppState.Empty with { Graph = Graph.Of(outer) }, lid, box);
            Assert.Equal(lid.Id, after.Graph.Nodes[0].Id);
            Assert.Equal(2, Items(after.Graph, inner.Id).Count);
            Assert.Equal(2, (await Bodies(after)).Stl);
        }
    }

    [Fact]
    public async Task A_part_in_the_graphs_chain_is_placed_after_it_as_before()
    {
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var after = Put(AppState.Empty with { Graph = Graph.Of(box, lid) }, lid, box);
        Assert.Equal([box.Id, lid.Id], after.Graph.Nodes.Take(2).Select(n => n.Id));
        Assert.Equal(BuiltIn.PlaceAgainst, after.Graph.Nodes[2].Operation);
        Assert.Null(after.Told?.InPlace);
        Assert.IsType<PartValue>((await Run(after.Graph))[after.Graph.Nodes[2].Id]);
    }

    [Fact]
    public async Task Move_in_the_view_on_an_item_of_a_list_moves_it_in_its_place()
    {
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var parts = List("parts", box, lid);
        var s = AppState.Empty with { Graph = Graph.Of(parts) };
        var before = GraphFile.Write(s.Graph);
        var after = Commands.AddPlaced(s, Registry.Default, lid.Id, "op.move", "by", Literals.Vector(0, 0, 25, NumberUnit.Millimetre));
        var items = Items(after.Graph, parts.Id);
        Assert.Equal(2, items.Count);
        Assert.Equal("op.move", items[1].Operation);
        Assert.Equal((2, 2, 2), await Bodies(after));
        Assert.Equal(before, GraphFile.Write(Commands.Undo(after).Graph));
    }
}
