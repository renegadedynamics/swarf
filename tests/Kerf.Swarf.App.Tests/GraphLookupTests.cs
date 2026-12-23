using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A graph finds its nodes from a lookup built once for it (<see cref="Graph.Find"/>), and the commands ask what each
/// node can see (<see cref="Tree.Sight"/>) and what passes it over (<see cref="Deleting.LeftUnused"/>) from tables made
/// once for a graph, where they once walked the graph for every node. These tests hold each to what the walk it replaced
/// gives, through edits, undo and redo, where ids are reused between documents and where a node moves between blocks, so
/// that a lookup kept past its graph, or a table that answered for another graph, would fail here. And they check, by
/// count, never by the clock, that an edit's work grows with its graph and not faster.
/// </summary>
public sealed class GraphLookupTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Make(string op, string? name, params (string, Argument)[] arguments) => Node.Create(op, 1, arguments).WithName(name);

    private static Node Box(string name) => Make("part.box", name, ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(5)));

    private static Node Move(string name, NodeId of, double x = 1) => Make("op.move", name, ("shape", new NodeReference(of)), ("by", Literals.Vector(x, 0, 0)));

    private static Node Group(string name, params Node[] nodes) => Make(Flow.Group, name).WithBlocks(Block.Of("nodes", nodes));

    // ----- The walks the lookups replaced, written out plainly here

    // Every node's place as a walk finds it: the tree, each node before its blocks' nodes, then each function's body; the
    // first place of an id held twice.
    private static Dictionary<NodeId, (IReadOnlyList<Node> Nodes, int Index, string Owners, string? Function)> Walked(Graph graph)
    {
        var places = new Dictionary<NodeId, (IReadOnlyList<Node>, int, string, string?)>();
        void Walk(IReadOnlyList<Node> nodes, string owners, string? function)
        {
            for (var i = 0; i < nodes.Count; i++)
            {
                places.TryAdd(nodes[i].Id, (nodes, i, owners, function));
                foreach (var block in nodes[i].Blocks)
                {
                    Walk(block.Nodes, $"{owners}/{nodes[i].Id}:{block.Name}", function);
                }
            }
        }

        Walk(graph.Nodes, "", null);
        foreach (var f in graph.Functions)
        {
            Walk(f.Body, "", f.Id);
        }

        return places;
    }

    /// <summary>Holds a graph's lookup, and what is worked out from it, to the walks: every node's place, whether it is
    /// in the graph, and what each node sees and what it would see written from it.</summary>
    private static void AsWalked(Graph graph)
    {
        var walked = Walked(graph);
        // Asked twice over, so both the first answer (a walk) and the lookup built for the rest are checked.
        for (var round = 0; round < 2; round++)
        {
            foreach (var (id, (nodes, index, owners, function)) in walked)
            {
                var place = graph.Find(id);
                Assert.NotNull(place);
                Assert.Same(nodes, place.Nodes);
                Assert.Equal(index, place.Index);
                Assert.Equal(owners, string.Concat(place.Owners.Select(o => $"/{o.Owner.Id}:{o.Block}")));
                Assert.Equal(function, place.Function?.Id);
                Assert.Same(graph[id], place.Node);
                Assert.Equal(function is null, graph.Contains(id));
            }

            Assert.Null(graph.Find(NodeId.New()));
        }

        var sight = new Tree.Sight(graph);
        foreach (var from in walked.Keys)
        {
            var visible = Tree.Visible(graph, from);
            foreach (var target in walked.Keys)
            {
                Assert.Equal(visible.Any(v => v.Node.Id == target), sight.Sees(from, target, owners: true));
                Assert.Equal(visible.Any(v => v.Node.Id == target && !v.Owner), sight.Sees(from, target, owners: false));
            }

            Assert.Equal(visible, Tree.Seen(graph, from).ToList());
            foreach (var name in walked.Keys.Select(id => graph[id].Name).OfType<string>().Distinct())
            {
                Assert.Equal(visible.FirstOrDefault(v => string.Equals(v.Node.Name, name, StringComparison.OrdinalIgnoreCase)).Node?.Id,
                             Scopes.Nearest(graph, from, name));
            }
        }
    }

    // What LeftUnused said before it shared its tables between nodes: for each node an edit left unused, the steps that
    // pass it over before and after the edit, found one by one (Deleting.PassedOverBy asks the walk itself).
    private static Deleting.Left LeftUnusedWalked(Graph before, Graph after, Registry registry)
    {
        var was = new Dependencies(before);
        var (left, by) = (new List<NodeId>(), new List<NodeId>());
        var everyStep = Tree.AllNodes(after).Select(n => n.Id).Concat(Tree.AllNodes(before).Select(n => n.Id)).ToHashSet();
        foreach (var node in Tree.AllNodes(after))
        {
            if (before.Find(node.Id) is not { } old || !Deleting.Unused(after, registry, node.Id))
            {
                continue;
            }

            var earlier = new HashSet<NodeId>();
            var among = new HashSet<NodeId>(everyStep);
            while (Deleting.PassedOverBy(before, registry, node.Id, among) is { } found)
            {
                earlier.Add(found.Step);
                among.Remove(found.Step);
            }

            var passed = Deleting.PassedOverBy(after, registry, node.Id, everyStep.Except(earlier).ToList())?.Step;
            if (passed is { } step)
            {
                by.Add(step);
            }

            var owner = old.Owners.Count > 0 && old.Index == old.Nodes.Count - 1 ? old.Owners[^1].Owner.Id : (NodeId?)null;
            if (passed is not null || (!Deleting.Unused(before, registry, node.Id) && was.UsedBy(node.Id).Any(user => user != owner)))
            {
                left.Add(node.Id);
            }
        }

        return new Deleting.Left(left, [.. by.Distinct()]);
    }

    private static void SameLeft(Graph before, Graph after)
    {
        var (fast, walked) = (Deleting.LeftUnused(before, after, Registry.Default), LeftUnusedWalked(before, after, Registry.Default));
        Assert.Equal(walked.Unused, fast.Unused);
        Assert.Equal(walked.By, fast.By);
    }

    [Fact]
    public void Each_graph_finds_its_own_nodes_through_an_edit_undo_another_edit_undo_and_redo()
    {
        // A plate drilled, then the drilled plate moved; and an empty group the plate will be moved into.
        var parts = Group("parts");
        var plate = Box("plate");
        var drilled = Move("drilled", plate.Id);
        var final = Move("final", drilled.Id, 2);
        var s = Commands.Opened(Graph.Of(parts, plate, drilled, final), "lookup.swarf");
        AsWalked(s.Graph);

        // An edit: the last step now works on the plate itself, passing over the drilled plate, which is said.
        var edited = Commands.SetArgument(s, final.Id, "shape", new NodeReference(plate.Id));
        AsWalked(edited.Graph);
        SameLeft(s.Graph, edited.Graph);
        Assert.Equal([drilled.Id], edited.Told?.Unused);
        Assert.Equal([final.Id], edited.Told?.Passing);

        var undone = Commands.Undo(edited);
        Assert.Same(s.Graph, undone.Graph);
        AsWalked(undone.Graph);
        Assert.Equal(new NodeReference(drilled.Id), undone.Graph[final.Id].Arguments["shape"]);

        // Another edit: the plate moved up into the group, so it is found in the group's block, and what used it reaches
        // it by its path.
        var moved = Moves.Into(undone, plate.Id, new Slot(parts.Id, "nodes", 0), MoveMode.Carry);
        Assert.True(moved.Moved, moved.Refused);
        AsWalked(moved.State.Graph);
        SameLeft(undone.Graph, moved.State.Graph);
        Assert.Equal([(parts.Id, "nodes")], moved.State.Graph.Find(plate.Id)!.Owners.Select(o => (o.Owner.Id, o.Block)));
        Assert.Equal(new PathReference(new NodeReference(parts.Id), [new NameStep("plate")]), moved.State.Graph[drilled.Id].Arguments["shape"]);

        var back = Commands.Undo(moved.State);
        AsWalked(back.Graph);
        Assert.Empty(back.Graph.Find(plate.Id)!.Owners);

        var again = Commands.Redo(back);
        Assert.Same(moved.State.Graph, again.Graph);
        AsWalked(again.Graph);
        Assert.Equal(parts.Id, again.Graph.Find(plate.Id)!.Owners[^1].Owner.Id);
        // The graph before the move, asked again after the graphs since were asked, still answers for itself.
        AsWalked(back.Graph);
        Assert.Empty(back.Graph.Find(plate.Id)!.Owners);
    }

    [Fact]
    public void Documents_that_reuse_ids_each_find_their_own_nodes()
    {
        // One document as written, and the same file read twice: the same ids in each, the same values. Then one of the
        // reads changed so the plate is inside the group: the same ids, in other places.
        var parts = Group("parts");
        var plate = Box("plate");
        var drilled = Move("drilled", plate.Id);
        var original = Graph.Of(parts, plate, drilled);
        var text = Core.Files.GraphFile.Write(original);
        var (first, second) = (Core.Files.GraphFile.Read(text), Core.Files.GraphFile.Read(text));
        AsWalked(original);
        AsWalked(first);
        AsWalked(second);

        var store = Commands.Opened(second, "second.swarf");
        var moved = Moves.Into(store, plate.Id, new Slot(parts.Id, "nodes", 0), MoveMode.Carry);
        Assert.True(moved.Moved, moved.Refused);
        AsWalked(moved.State.Graph);

        // Each answers for itself, asked in turn, the ids the same in every one.
        foreach (var graph in new[] { original, first, second, moved.State.Graph, first, original })
        {
            AsWalked(graph);
        }

        Assert.Empty(first.Find(plate.Id)!.Owners);
        Assert.Equal(parts.Id, moved.State.Graph.Find(plate.Id)!.Owners[^1].Owner.Id);

        // A graph copied with nothing changed is another graph, with a lookup of its own: so is one made from it by an
        // edit of its functions, which hold nodes as the tree does.
        var copy = first with { };
        AsWalked(copy);
        var body = Graph.Of(Move("inside", plate.Id)).Nodes;
        var withFunction = first with { Functions = [new Function("fn.shift", "Shift", [new FunctionInput("shape", ValueKind.Part)], body)] };
        AsWalked(withFunction);
        Assert.Equal("fn.shift", withFunction.Find(body[0].Id)!.Function?.Id);
        Assert.Null(first.Find(body[0].Id));
    }

    [Fact]
    public void An_id_held_twice_is_found_where_a_walk_finds_it_first()
    {
        // No file holds one id twice, but a graph being put together can: the lookup answers as the walk did, the first
        // in the tree's order (a node before its blocks' nodes), then the functions'.
        var inner = Box("inner");
        var twice = inner with { Name = "twice" };
        var graph = Graph.Of(Group("outer", inner), twice) with { Functions = [new Function("fn.f", "F", [], Graph.Of(inner with { Name = "body" }).Nodes)] };
        AsWalked(graph);
        Assert.Equal("inner", graph[inner.Id].Name);
        Assert.True(graph.Contains(inner.Id));
    }

    [Fact]
    public void Leaving_nodes_unused_says_the_same_as_the_walk_on_each_shape()
    {
        // Every edit the cost harness makes, on each of its shapes at a small size: what LeftUnused says, worked out from
        // its shared tables, is what the walk node by node says.
        foreach (var shape in EditCostTests.Shapes)
        {
            var graph = shape.Make(60);
            var target = EditCostTests.Middle(graph);
            var s = Commands.Select(Commands.Opened(graph, "shape.swarf"), target.Id);
            var last = Tree.AllNodes(graph).Last().Id;
            var first = Tree.AllNodes(graph).First().Id;
            foreach (var after in new[]
            {
                Commands.SetArgument(s, target.Id, "shape", new NodeReference(first)).Graph,
                Commands.AddNode(s, Registry.Default, "op.move").Graph,
                Commands.AddNode(Commands.Select(s, last), Registry.Default, "op.move").Graph,
                Commands.DeleteNode(s, target.Id).Graph,
                Moves.Step(s, target.Id, -1, MoveMode.Carry).State.Graph,
            })
            {
                SameLeft(graph, after);
                SameLeft(after, graph);
            }
        }
    }

    [Fact]
    public void Leaving_nodes_unused_after_several_are_copied_or_moved_says_the_same_as_the_walk()
    {
        // Half a level duplicated, pasted, moved up and deleted, on each shape: each later step working on an earlier node,
        // where what is said nothing uses is found by a sweep of each block. And the branches shape again at a size whose
        // chains run past the 256 links a chain is followed for (Chains.ChainOf), so the sweep stops where the walk does.
        foreach (var (shape, size) in EditCostTests.Shapes.Select(shape => (shape, 60)).Append((EditCostTests.Shapes.Single(s => s.Name == "branches"), 700)))
        {
            var graph = shape.Make(size);
            var s = Commands.Select(Commands.Opened(graph, "shape.swarf"), EditCostTests.Middle(graph).Id);
            var level = Selecting.All(s).SelectedInOrder;
            var half = level.Skip(level.Count / 4).Take(Math.Max(1, level.Count / 2)).ToList();
            var middle = Selecting.Nodes(s, half);
            foreach (var after in new[]
            {
                Commands.Duplicate(middle, Registry.Default, half).Graph,
                Commands.Paste(middle, Registry.Default, Clip.Of(graph, half)!).State.Graph,
                Moves.Step(middle, half[^1], -1, MoveMode.Carry, half).State.Graph,
                Commands.Delete(middle, half, Registry.Default).Graph,
            })
            {
                SameLeft(graph, after);
                SameLeft(after, graph);
            }
        }
    }

    // ----- The guard: an edit's work, counted

    // The work one command does, by count, of every kind Work counts: done once first, so that what it asks of is among
    // the graphs whose lookups are kept, whichever size went before.
    private static long[] Counted(Func<object?> command)
    {
        GC.KeepAlive(command());
        var kinds = Enum.GetValues<WorkKind>();
        var before = kinds.Select(Work.Of).ToArray();
        GC.KeepAlive(command());
        return [.. kinds.Select((kind, k) => Work.Of(kind) - before[k])];
    }

    [Fact]
    public void An_edits_work_grows_with_its_graph_and_not_faster()
    {
        // Each command of the cost harness on each of its shapes, at a size and at four times it, and the store's part in
        // an edit and what the view works out: done in proportion to the graph, its work is about four times as much;
        // done for each node again for each node, sixteen. Counted, so a busy machine can't fail it, and it fails the day
        // a walk for every node comes back: nodes looked for, walked, listed as seen, chains followed, scopes checked.
        foreach (var shape in EditCostTests.Shapes)
        {
            // The sketch's shape holds 200 nodes in its sketch whatever its size, and about 45 more: what grows is the
            // rest, from 200 nodes to 1,100, as the whole grows threefold, so a square in either still shows.
            var (at, by) = shape.Name == "sketch" ? (445, 1345) : (100, 400);
            var small = EditCostTests.Edits(shape.Make(at));
            var large = EditCostTests.Edits(shape.Make(by));
            Assert.Equal(small.Count, large.Count);
            for (var k = 0; k < small.Count; k++)
            {
                var (name, work) = small[k];
                var (a, b) = (Counted(work), Counted(large[k].Work));
                foreach (var kind in Enum.GetValues<WorkKind>())
                {
                    var (at100, at400) = (a[(int)kind], b[(int)kind]);
                    Assert.True(at400 <= 6 * at100 + 64, $"{shape.Name}, {name}: {kind} {at100} at {at} nodes, {at400} at {by}.");
                }
            }
        }
    }

    [Fact]
    public void A_graph_whose_lookup_was_let_go_finds_its_nodes_as_the_walk_does()
    {
        // A graph asked of, then more graphs asked of than a thread keeps lookups for: its lookup is let go, and asked
        // again it builds one anew, which answers as the walk does.
        var parts = Group("parts", Box("inner"));
        var plate = Box("plate");
        var graph = Graph.Of(parts, plate, Move("drilled", plate.Id));
        AsWalked(graph);
        foreach (var other in Enumerable.Range(0, Graph.LookupsKept + 1).Select(i => Graph.Of(Box($"box{i}"), Box($"other{i}"))))
        {
            Assert.NotNull(other.Find(other.Nodes[0].Id));
            Assert.NotNull(other.Find(other.Nodes[1].Id));
        }

        var built = Work.Of(WorkKind.Lookups);
        AsWalked(graph);
        Assert.True(Work.Of(WorkKind.Lookups) > built, "The graph's lookup was kept past the graphs asked of since.");
        // And a graph equal to it in every value, but another object, has its own.
        var copy = graph with { };
        AsWalked(copy);
        Assert.NotSame(graph.Find(plate.Id), copy.Find(plate.Id));
    }

    [Fact]
    public void A_fault_in_the_stores_own_work_that_nothing_awaits_is_said()
    {
        // The cancelling of the run before an edit isn't awaited (AppStore.Watch): a fault in it is thrown again through
        // the store's boundary, as loud as when the cancelling was done in place. Cancellation is not a fault.
        var posted = new List<Action>();
        AppStore.Watch(Task.FromException(new InvalidOperationException("a callback threw")), posted.Add);
        AppStore.Watch(Task.FromCanceled(new CancellationToken(canceled: true)), posted.Add);
        AppStore.Watch(Task.CompletedTask, posted.Add);
        var said = Assert.Single(posted);
        Assert.Equal("a callback threw", Assert.Throws<InvalidOperationException>(said).Message);
    }
}
