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
        Assert.Equal(10, placed.Part.Shape.Bounds().Min.Z, 6);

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
        Assert.Equal(10, Assert.IsType<PartValue>(results[second.Id]).Part.Shape.Bounds().Min.Z, 6);
        Assert.Equal(0, Assert.IsType<PartValue>(results[lid.Id]).Part.Shape.Bounds().Min.Z, 6);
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
        Assert.Equal(11, Assert.IsType<PartValue>(results[lifted.Id]).Part.Shape.Bounds().Min.Z, 6);
        Assert.Equal(new NodeReference(lid.Id), after.Graph[copy.Id].Arguments["shape"]);
        Assert.Equal(0, Assert.IsType<PartValue>(results[copy.Id]).Part.Shape.Bounds().Min.Z, 6);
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
