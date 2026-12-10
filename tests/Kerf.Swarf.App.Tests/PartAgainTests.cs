using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using Dimension = Kerf.Swarf.Core.Values.Dimension;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A List's item that is an earlier item's part again (<see cref="PartAgain"/>; C8, the owner's ruling of 24 November
/// 2026): every node of a List stays an item, but a later item carrying an earlier one's part on is warned of,
/// naming the part and both items, with two answers. Edit it in place: one item, the part once, everything else as it was,
/// one undo step. Keep both: the item kept as a copy, in the file, and not warned of. A copy from the start (a Mirror, a
/// Pattern, Duplicate's copy) never is, nor is an item that uses an earlier one as a tool.
/// </summary>
public sealed class PartAgainTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Box(string name, double l, double w, double h) =>
        Node.Create("part.box", 1, ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h))).WithName(name);

    private static Node Move(string name, NodeId shape, double x) =>
        Node.Create("op.move", 1, ("shape", new NodeReference(shape)), ("by", Literals.Vector(x, 0, 0))).WithName(name);

    private static Node List(string name, params Node[] nodes) => Node.Create(Flow.List, 1).WithName(name).WithBlocks(Block.Of("items", nodes));

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    private static IReadOnlyList<Node> Items(Graph graph, NodeId list) => [.. graph[list].Block("items")!.Nodes];

    private static async Task<AppState> Worked(AppState s) => Commands.WithResults(s, s.Graph, await Run(s.Graph), evaluating: false);

    // How many bodies the model's end shows with nothing selected, and an STL of it holds.
    private static async Task<(int Shown, int Stl)> Bodies(AppState s)
    {
        var shown = await Worked(s with { Selected = null });
        var view = Shown.For(shown)!;
        var stl = ShapeExport.Write(view.Shape, view.Node, "the parts", ShapeFormat.Stl, s.Graph.Settings.Export, TestContext.Current.CancellationToken).Bodies;
        return (view.IsWhole ? view.Items.Count : 1, stl);
    }

    private static IEnumerable<Notice> Again(IReadOnlyDictionary<NodeId, Value> results) =>
        results.Values.SelectMany(v => v.Warnings).Where(w => w.Code == PartAgain.Code);

    // The owner's case: a two-part model, and one part moved, in the List.
    private static (Node Box, Node Lid, Node Moved, Node Parts, AppState State) TwoParts()
    {
        var box = Box("box", 40, 20, 10);
        var lid = Box("lid", 30, 16, 4);
        var moved = Move("moved", lid.Id, 50);
        var parts = List("parts", box, lid, moved);
        return (box, lid, moved, parts, AppState.Empty with { Graph = Graph.Of(parts) });
    }

    [Fact]
    public async Task A_part_moved_in_its_List_is_warned_of_by_name_and_edited_in_place_leaves_two_bodies_and_undo_restores()
    {
        var (box, lid, moved, parts, s) = TwoParts();
        var before = GraphFile.Write(s.Graph);
        var results = await Run(s.Graph);
        var warning = Assert.Single(Again(results));
        Assert.Contains(warning, results[moved.Id].Warnings);
        Assert.Equal("lid appears twice in parts: as item 2, and as item 3, moved, a Move of it. Every node of a List is an item, so the model has both.",
                     warning.Message);
        Assert.StartsWith("Edit it in place, if moved is meant to change lid", warning.Try, StringComparison.Ordinal);
        Assert.Equal((3, 3), await Bodies(s));

        // In the problems list, as check and the inspector say it.
        var problem = Assert.Single(Problems.Of(await Worked(s)).Items);
        Assert.Equal((moved.Id, ProblemKind.Warning, PartAgain.Code), (problem.Node, problem.Kind, problem.Code));

        var after = Commands.EditInPlace(s, Registry.Default, moved.Id);
        Assert.Null(after.Refusal);
        var items = Items(after.Graph, parts.Id);
        Assert.Equal([box.Id, moved.Id], items.Select(n => n.Id));
        Assert.Equal("lid", items[1].Name); // the item is the lid now, moved
        Assert.Equal(lid.Id, after.Graph.Nodes[0].Id);
        Assert.Equal("lid_drawn", after.Graph.Nodes[0].Name);
        Assert.Equal(moved.Id, after.Selected);
        Assert.Contains("parts now holds lid once, as moved changes it", after.Told!.Said);
        Assert.Contains("lid as first given is now lid_drawn just before parts", after.Told!.Said);
        Assert.Empty(Again(await Run(after.Graph)));
        Assert.Equal((2, 2), await Bodies(after));
        var shownMoved = Assert.IsType<PartValue>(Assert.IsType<ListValue>((await Run(after.Graph))[parts.Id]).Items[1]);
        Assert.Equal(35, shownMoved.Part.Shape.Bounds().Value.Minimum.X, 6); // 50 along, 30 long: the lid moved, as before

        var undone = Commands.Undo(after);
        Assert.Equal(before, GraphFile.Write(undone.Graph));
    }

    [Fact]
    public async Task Keep_both_keeps_the_item_as_a_copy_with_three_bodies_and_no_warning_saved_and_opened_again()
    {
        var (_, lid, moved, _, s) = TwoParts();
        var kept = Commands.KeepAsCopy(s, Registry.Default, moved.Id, copy: true);
        Assert.Null(kept.Refusal);
        Assert.True(kept.Graph[moved.Id].Copy);
        Assert.Empty(Again(await Run(kept.Graph)));
        Assert.Equal((3, 3), await Bodies(kept));

        var file = GraphFile.Write(kept.Graph);
        Assert.Contains($"\"copy\": \"{lid.Id.Value}\"", file); // a copy of the lid, the part it was answered for
        Assert.Contains($"\"draft\": {GraphFile.Draft}", file);
        var opened = GraphFile.Read(file);
        Assert.True(opened[moved.Id].Copy);
        Assert.Equal(file, GraphFile.Write(opened));
        var reopened = Commands.Opened(opened, "kept.swarf");
        Assert.Empty(Again(await Run(reopened.Graph)));
        Assert.Equal((3, 3), await Bodies(reopened));

        // Asked twice, it says so; and the way back warns again, one undo step either way.
        Assert.Equal("moved is kept as a copy already.", Commands.KeepAsCopy(kept, Registry.Default, moved.Id, copy: true).Refusal);
        var back = Commands.KeepAsCopy(kept, Registry.Default, moved.Id, copy: false);
        Assert.Single(Again(await Run(back.Graph)));
        Assert.Equal(GraphFile.Write(s.Graph), GraphFile.Write(Commands.Undo(kept).Graph));
        // A node that is no earlier item's part again has no copy to keep.
        Assert.Contains("there is no copy to keep", Commands.KeepAsCopy(s, Registry.Default, s.Graph.Nodes[0].Block("items")!.Nodes[0].Id, copy: true).Refusal);
    }

    [Fact]
    public async Task A_Mirror_a_Pattern_and_Duplicates_copy_are_copies_from_the_start_and_never_warned_of()
    {
        var drawn = Box("drawn", 10, 10, 10);
        var side = Move("side", drawn.Id, 20); // off the middle, so the mirror isn't the solid itself
        var mirrored = Node.Create("op.mirror", 1, ("shape", new NodeReference(side.Id))).WithName("mirrored");
        var pattern = Node.Create("op.pattern-line", 1, ("shape", new NodeReference(side.Id))).WithName("pattern");
        var parts = List("parts", side, mirrored, pattern);
        var graph = Graph.Of(drawn, parts);
        Assert.Empty(PartAgain.Of(graph, Registry.Default));
        var results = await Run(graph);
        Assert.IsType<PartValue>(results[mirrored.Id]);
        Assert.IsType<PartValue>(results[pattern.Id]);
        Assert.Empty(Again(results));

        // Duplicate's copy of a moved part in its List is a copy, kept so in the file, never warned of; the original Move
        // is still the part again, and still said.
        var (_, _, moved, twoParts, s) = TwoParts();
        var duplicated = Commands.Duplicate(s, Registry.Default, moved.Id);
        var copy = Items(duplicated.Graph, twoParts.Id)[3];
        Assert.True(copy.Copy);
        Assert.False(duplicated.Graph[moved.Id].Copy);
        var after = await Run(duplicated.Graph);
        Assert.DoesNotContain(after[copy.Id].Warnings, w => w.Code == PartAgain.Code);
        Assert.Single(Again(after));

        // A copy of the lid itself, the part as drawn, works on nothing: not a copy kept, as nothing would warn.
        var lidCopy = Items(Commands.Duplicate(s, Registry.Default, Items(s.Graph, twoParts.Id)[1].Id).Graph, twoParts.Id)[2];
        Assert.False(lidCopy.Copy);
    }

    [Fact]
    public async Task A_copy_pasted_into_a_List_is_kept_as_a_copy_but_what_was_cut_and_pasted_is_the_node_moved()
    {
        // Copied and pasted below itself, the moved lid is a second one, as Duplicate's copy is: kept so, not warned of.
        var (_, _, moved, parts, s) = TwoParts();
        var clip = Clip.Of(s.Graph, moved.Id)!;
        var (pasted, refused) = Commands.Paste(s with { Selected = moved.Id }, Registry.Default, clip);
        Assert.Null(refused);
        var copy = Items(pasted.Graph, parts.Id)[3];
        Assert.True(copy.Copy);
        Assert.Single(Again(await Run(pasted.Graph))); // moved itself still is the lid again

        // Cut, it is the node moved: pasted back, it is the lid again as it was, and said.
        var (moving, _) = Commands.Paste(s with { Selected = moved.Id }, Registry.Default, clip with { Cut = true });
        Assert.False(Items(moving.Graph, parts.Id)[3].Copy);
        Assert.Equal(2, Again(await Run(moving.Graph)).Count());
    }

    [Fact]
    public async Task An_item_that_cuts_with_an_earlier_items_part_is_not_warned_of_but_one_cut_from_it_is()
    {
        // A peg in the List, and the plate (drawn outside it) cut by it: the cut is another part, the peg its tool.
        var plate = Box("plate", 40, 40, 5);
        var peg = Node.Create("part.cylinder", 1, ("diameter", Mm(6)), ("height", Mm(20))).WithName("peg");
        var holed = Node.Create("op.cut", 1, ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(peg.Id))).WithName("holed");
        var graph = Graph.Of(plate, List("parts", peg, holed));
        Assert.Empty(PartAgain.Of(graph, Registry.Default));
        Assert.Empty(Again(await Run(graph)));

        // The plate in the List too, and cut there: the plate appears twice, uncut and cut, and that is said.
        var inside = Box("plate", 40, 40, 5);
        var cut = Node.Create("op.cut", 1, ("target", new NodeReference(inside.Id)), ("tool", new NodeReference(peg.Id))).WithName("holed");
        var both = Graph.Of(List("parts", inside, peg, cut));
        var warning = Assert.Single(Again(await Run(both)));
        Assert.StartsWith("plate appears twice in parts: as item 1, and as item 3, holed, a Cut of it.", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_of_steps_is_said_once_on_its_last_and_edited_in_place_as_one_keeping_what_else_used_them()
    {
        // The bracket turned, then moved, all in the List: one warning, on the Move, naming all three. A Cut later in the
        // List by the turned bracket (of a block drawn before it), and a Join beside it in the model's List of the first and the last item by place: each still gets
        // what it got before, but for the List, which now holds the bracket once.
        var bracket = Box("bracket", 10, 4, 2);
        var turned = Node.Create("op.rotate", 1, ("shape", new NodeReference(bracket.Id)), ("axis", new Literal(AxisValue.Named("Z")!)),
            ("angle", new Literal(new NumberValue(90, Dimension.Angle)))).WithName("turned");
        var moved = Move("moved", turned.Id, 30);
        var block = Box("block", 50, 50, 50);
        var notched = Node.Create("op.cut", 1, ("target", new NodeReference(block.Id)), ("tool", new NodeReference(turned.Id))).WithName("notched");
        var parts = List("parts", bracket, turned, moved, notched);
        PathReference At(int i) => new(new NodeReference(parts.Id), [new IndexStep(i)]);
        var joined = Node.Create("op.join", 1, ("target", At(0)), ("tool", At(2))).WithName("joined");
        var model = List("model", parts, joined); // the List shown, with the Join beside it as data
        var s = AppState.Empty with { Graph = Graph.Of(block, model) };
        var results = await Run(s.Graph);
        var warning = Assert.Single(Again(results));
        Assert.Contains(warning, results[moved.Id].Warnings);
        Assert.StartsWith("bracket appears 3 times in parts: as item 1, as item 2, turned, a Rotate of it, and as item 3, moved, a Move of turned.",
                          warning.Message, StringComparison.Ordinal);

        var after = Commands.EditInPlace(s, Registry.Default, moved.Id);
        Assert.Null(after.Refusal);
        Assert.Equal([moved.Id, notched.Id], Items(after.Graph, parts.Id).Select(n => n.Id));
        // Out to just before model, not into its items, where they would be bodies of the model again.
        Assert.Equal([block.Id, bracket.Id, turned.Id, model.Id], after.Graph.Nodes.Select(n => n.Id));
        Assert.Equal([parts.Id, joined.Id], Items(after.Graph, model.Id).Select(n => n.Id));
        Assert.Equal("bracket_drawn", after.Graph[bracket.Id].Name);
        Assert.Equal("turned", after.Graph[turned.Id].Name);
        // parts[0] was the bracket as drawn, so it is that by id now; parts[2], the moved bracket, is parts[0].
        Assert.Equal(new NodeReference(bracket.Id), after.Graph[joined.Id].Arguments["target"]);
        Assert.Equal(At(0), after.Graph[joined.Id].Arguments["tool"]);
        var now = await Run(after.Graph);
        Assert.Empty(Again(now));
        foreach (var id in new[] { joined.Id, notched.Id, moved.Id, turned.Id })
        {
            Assert.Equal(Assert.IsType<PartValue>(results[id]).Part.Volume, Assert.IsType<PartValue>(now[id]).Part.Volume, 6);
            Assert.Equal(Assert.IsType<PartValue>(results[id]).Part.Bounds().Value.Minimum.X, Assert.IsType<PartValue>(now[id]).Part.Bounds().Value.Minimum.X, 6);
        }
    }

    [Fact]
    public void A_part_that_uses_another_item_can_t_leave_its_List_so_edit_in_place_is_refused_in_true_words()
    {
        // The plate is a cut of a slab by a hole that is an item of the List too: taken out of the List it would lose
        // sight of the hole. Nothing changes; the refusal says why and what to do.
        var slab = Box("slab", 40, 40, 5);
        var hole = Node.Create("part.cylinder", 1, ("diameter", Mm(6)), ("height", Mm(20))).WithName("hole");
        var plate = Node.Create("op.cut", 1, ("target", new NodeReference(slab.Id)), ("tool", new NodeReference(hole.Id))).WithName("plate");
        var moved = Move("moved", plate.Id, 50);
        var s = AppState.Empty with { Graph = Graph.Of(slab, List("parts", hole, plate, moved)) };
        Assert.True(PartAgain.Of(s.Graph, Registry.Default).ContainsKey(moved.Id));
        var refused = Commands.EditInPlace(s, Registry.Default, moved.Id);
        Assert.Same(s.Graph, refused.Graph);
        Assert.Equal("moved can't be edited in place: plate uses hole, which it couldn't see from anywhere it could go. " +
                     "Keep both instead, or draw plate outside parts.", refused.Refusal);
        Assert.Contains("isn't an earlier item's part again", Commands.EditInPlace(s, Registry.Default, plate.Id).Refusal);
    }
}
