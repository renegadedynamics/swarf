using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Several nodes selected at once (the roadmap's phase 3; D2 of docs/format-4.md, "Several selected"; C15): what may be
/// selected together, the primary, the selection kept through edits, and the commands on several, each one edit and one
/// undo step, held to what doing them one at a time gives where the definition says they agree.
/// </summary>
public sealed class SeveralSelectedTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Box(string name) => Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(10)), ("height", Mm(5))).WithName(name);

    private static Node Move(string name, NodeId of, double x = 1) => Node.Create("op.move", 1, ("shape", new NodeReference(of)), ("by", Literals.Vector(x, 0, 0))).WithName(name);

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Group, 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    // plate, then a chain of three steps on it, then a second box in a group.
    private static (AppState State, Node Plate, Node A, Node B, Node C, Node Parts, Node Inner) Chain()
    {
        var plate = Box("plate");
        var a = Move("a", plate.Id);
        var b = Move("b", a.Id, 2);
        var c = Move("c", b.Id, 3);
        var inner = Box("inner");
        var parts = Group("parts", inner);
        return (Commands.Opened(Graph.Of(plate, a, b, c, parts), "several.swarf"), plate, a, b, c, parts, inner);
    }

    // ----- Selecting

    [Fact]
    public void Ctrl_click_adds_and_takes_away_and_a_node_in_another_block_starts_a_new_selection()
    {
        var (s, plate, a, b, _, parts, inner) = Chain();
        s = Commands.Select(s, plate.Id);
        s = Selecting.Toggle(s, b.Id);
        Assert.Equal([plate.Id, b.Id], s.SelectedInOrder);
        Assert.Equal(b.Id, s.Selected); // the last clicked is the primary
        s = Selecting.Toggle(s, a.Id);
        Assert.Equal([plate.Id, a.Id, b.Id], s.SelectedInOrder);

        // Taken out, the primary moves to the nearest still selected.
        s = Selecting.Toggle(s, a.Id);
        Assert.Equal([plate.Id, b.Id], s.SelectedInOrder);
        Assert.Contains(s.Selected!.Value, new[] { plate.Id, b.Id });

        // The only one selected stays so.
        var one = Selecting.Toggle(Commands.Select(s, plate.Id), plate.Id);
        Assert.Equal([plate.Id], one.SelectedInOrder);

        // A node inside the group is at another level: a new selection, of it alone.
        var elsewhere = Selecting.Toggle(s, inner.Id);
        Assert.Equal([inner.Id], elsewhere.SelectedInOrder);
        Assert.False(elsewhere.Selection.Several);

        // A plain click on any of them selects it alone.
        Assert.Equal([parts.Id], Commands.Select(Selecting.Toggle(s, parts.Id), parts.Id).SelectedInOrder);
    }

    [Fact]
    public void Shift_extends_from_the_anchor_by_click_or_arrow_and_select_all_takes_the_level()
    {
        var (s, plate, a, b, c, parts, inner) = Chain();
        s = Commands.Select(s, a.Id);
        s = Selecting.Extend(s, c.Id);
        Assert.Equal([a.Id, b.Id, c.Id], s.SelectedInOrder);
        Assert.Equal(c.Id, s.Selected);
        // Again from the same anchor, the other way: only those between.
        s = Selecting.Extend(s, plate.Id);
        Assert.Equal([plate.Id, a.Id], s.SelectedInOrder);

        // Shift+Down from there: the primary steps down, the range from the anchor follows it.
        s = Selecting.ExtendBy(Commands.Select(s, b.Id), 1);
        Assert.Equal([b.Id, c.Id], s.SelectedInOrder);
        s = Selecting.ExtendBy(s, 1);
        Assert.Equal([b.Id, c.Id, parts.Id], s.SelectedInOrder);
        Assert.Same(s, Selecting.ExtendBy(s, 1)); // the last of its block: nothing more

        var all = Selecting.All(s);
        Assert.Equal([plate.Id, a.Id, b.Id, c.Id, parts.Id], all.SelectedInOrder);
        Assert.Equal(parts.Id, all.Selected);
        Assert.Equal([parts.Id], Selecting.One(all).SelectedInOrder);

        // Inside the group, select all is the group's nodes.
        Assert.Equal([inner.Id], Selecting.All(Commands.Select(s, inner.Id)).SelectedInOrder);
    }

    [Fact]
    public void An_edit_undo_and_redo_keep_the_selection_and_drop_what_is_gone()
    {
        var (s, plate, a, b, c, _, _) = Chain();
        s = Selecting.Nodes(s, [a.Id, b.Id, c.Id]);
        Assert.Equal(c.Id, s.Selected);

        // An edit of one of them keeps them all.
        var edited = Commands.SetArgument(s, b.Id, "by", Literals.Vector(5, 0, 0));
        Assert.Equal([a.Id, b.Id, c.Id], edited.SelectedInOrder);

        // An edit that takes the primary away (an assistant's delete, say) keeps the rest, the last of them primary.
        var deleted = Commands.DeleteNode(s with { Selection = s.Selection }, c.Id, Registry) with { Selection = s.Selection };
        var kept = Commands.SetArgument(deleted, a.Id, "by", Literals.Vector(1, 1, 0));
        Assert.Equal([a.Id, b.Id], kept.SelectedInOrder);
        Assert.Equal(b.Id, kept.Selected);

        // Undo brings the graph back; the selection keeps what it can of itself.
        var undone = Commands.Undo(edited);
        Assert.Equal([a.Id, b.Id, c.Id], undone.SelectedInOrder);
        Assert.Equal([a.Id, b.Id, c.Id], Commands.Redo(undone).SelectedInOrder);

        // A file reloaded from outside without b: it is let go of.
        var reloaded = Commands.Reloaded(s, s.Graph.Remove(b.Id));
        Assert.Equal([a.Id, c.Id], reloaded.SelectedInOrder);
        Assert.Equal(c.Id, reloaded.Selected);
        Assert.Equal([plate.Id, a.Id], Selecting.Nodes(s, [plate.Id, a.Id]).SelectedInOrder);
        Assert.NotNull(Selecting.Nodes(s, [plate.Id, Chain().Inner.Id]).Refusal); // another level, or another graph's
    }

    [Fact]
    public void One_node_selected_is_exactly_as_it_always_was()
    {
        var (s, _, a, _, _, _, _) = Chain();
        s = Commands.Select(s, a.Id);
        Assert.Equal(NodeSelection.Of(a.Id), s.Selection);
        Assert.Equal([a.Id], s.SelectedInOrder);
        // Setting the primary selects it alone, whatever was selected.
        var several = Selecting.All(s);
        Assert.Equal([a.Id], (several with { Selected = a.Id }).SelectedInOrder);
        Assert.Equal(several.Selection, Selecting.All(several).Selection);
    }

    // ----- Delete

    [Fact]
    public void Deleting_several_hands_on_past_what_goes_too_in_one_step_and_one_question()
    {
        var (s, plate, a, b, c, _, _) = Chain();
        s = Selecting.Nodes(s, [a.Id, b.Id]);
        var plan = Deleting.Plan(s.Graph, Registry, s.SelectedInOrder)!;
        // c used b, which worked on a, which worked on the plate: c is handed the plate, never a.
        Assert.Equal(new NodeReference(plate.Id), plan.After[c.Id].Arguments["shape"]);
        Assert.Single(plan.Told.Changes);
        var question = Deleting.Question(s.Graph, Registry, plan);
        Assert.StartsWith("Delete 2 nodes (a, b)? c will ", question, StringComparison.Ordinal);
        Assert.EndsWith(" plate instead.", question, StringComparison.Ordinal);

        var after = Commands.Delete(s, s.SelectedInOrder, Registry);
        Assert.Equal(["plate", "c", "parts"], after.Graph.Nodes.Select(n => n.Name));
        Assert.Single(after.History.Undo);
        Assert.Equal([c.Id], after.SelectedInOrder);
        Assert.Same(s.Graph, Commands.Undo(after).Graph);
    }

    [Fact]
    public void Deleting_what_has_no_base_leaves_its_users_missing_naming_the_node_lost()
    {
        var (s, plate, a, b, _, _, _) = Chain();
        var plan = Deleting.Plan(s.Graph, Registry, [plate.Id, a.Id])!;
        // b used a, which worked on the plate, a box with no base: b's shape is taken away, and b says it needs one.
        Assert.False(plan.After.Nodes[0].Arguments.ContainsKey("shape"));
        Assert.Equal((b.Id, "shape"), (plan.Told.Missing.Single().Node, plan.Told.Missing.Single().Parameter));
        Assert.Contains("as plate, a were deleted", Telling.Text(plan.After, Registry, plan.Told), StringComparison.Ordinal);
    }

    /// <summary>
    /// For every kept file, at every level, for pairs and triples of siblings: deleting them at once gives, byte for byte,
    /// the file deleting them one at a time from the last up gives (D2: the order that is defined), and the same graph
    /// suppressing them all at once as one at a time.
    /// </summary>
    [Fact]
    public void Deleting_or_suppressing_several_at_once_is_doing_them_one_at_a_time_on_every_kept_file()
    {
        var compared = 0;
        foreach (var (name, graph) in KeptFiles())
        {
            foreach (var set in SiblingSets(graph))
            {
                // What a delete does (Deleting.Plan), byte for byte. (The command then names, once, any node a row must
                // now name, D1; one at a time, each step names one, and a node named and then deleted leaves its name in
                // what a missing input says it was, where all at once says what it is, "the Box it used".)
                // Each through the one structural pass every edit makes (Cases.Kept, C14), as the commands put it: a way into
                // a call deleted goes there.
                var written = GraphFile.Write(Cases.Kept(Deleting.Plan(graph, Registry, set)!.After));
                var writtenApart = GraphFile.Write(set.Reverse().Aggregate(graph, (g, id) => Cases.Kept(Deleting.Plan(g, Registry, id)!.After)));
                if (written != writtenApart && Environment.GetEnvironmentVariable("SEVERAL_DIFF") is { } diff)
                {
                    File.WriteAllText(diff + ".apart", writtenApart);
                    File.WriteAllText(diff + ".together", written);
                }

                Assert.True(writtenApart == written, $"{name}: deleting {string.Join(", ", set.Select(i => Tree.Label(graph, i)))}");

                // The command: one undo step, and a graph that saves, the same but for names made on demand.
                var s = Commands.Opened(graph, "kept.swarf");
                var together = Commands.Delete(s, set, Registry);
                var apart = set.Reverse().Aggregate(s, (st, id) => Commands.DeleteNode(st, id, Registry));
                Assert.Single(together.History.Undo);
                Assert.Null(GraphFile.Problem(together.Graph, Registry));
                Assert.Equal(Tree.AllNodes(apart.Graph).Select(n => n.Id), Tree.AllNodes(together.Graph).Select(n => n.Id));

                if (set.All(i => HandingOn.CanSuppress(graph, i)))
                {
                    var off = Commands.Suppress(s, set, true);
                    var offApart = set.Aggregate(s, (st, id) => st.Graph[id].Suppressed ? st : Commands.Suppress(st, id, true));
                    Assert.True(GraphFile.Write(offApart.Graph) == GraphFile.Write(off.Graph), $"{name}: suppressing {string.Join(", ", set)}");
                }

                compared++;
            }
        }

        Assert.True(compared > 200, $"Only {compared} sets compared.");
    }

    // ----- Suppress

    [Fact]
    public void Suppressing_several_suppresses_all_if_any_is_on_else_switches_all_back_on()
    {
        var (s, _, a, b, c, _, _) = Chain();
        var ids = new[] { a.Id, b.Id, c.Id };
        s = Commands.Suppress(s, b.Id, true);
        var off = Commands.Suppress(s, ids);
        Assert.All(ids, i => Assert.True(off.Graph[i].Suppressed));
        Assert.Single(off.History.Undo.Skip(1)); // one step for the three
        var on = Commands.Suppress(off, ids);
        Assert.All(ids, i => Assert.False(on.Graph[i].Suppressed));
        Assert.Equal("All 3 nodes are already on.", Commands.Suppress(on, ids, false).Refusal);
    }

    // ----- Duplicate, copy and paste

    [Fact]
    public void Duplicating_several_copies_them_together_below_the_last_references_among_them_kept_among_the_copies()
    {
        var (s, plate, a, b, c, parts, _) = Chain();
        s = Selecting.Nodes(s, [a.Id, b.Id]);
        var after = Commands.Duplicate(s, Registry, s.SelectedInOrder);
        Assert.Equal(["plate", "a", "b", "a2", "b2", "c", "parts"], after.Graph.Nodes.Select(n => n.Name));
        var (a2, b2) = (after.Graph.Nodes[3], after.Graph.Nodes[4]);
        Assert.Equal(new NodeReference(plate.Id), a2.Arguments["shape"]); // outside: still the plate
        Assert.Equal(new NodeReference(a2.Id), b2.Arguments["shape"]); // among them: the copy
        Assert.Equal(new NodeReference(b.Id), after.Graph[c.Id].Arguments["shape"]); // nothing takes the copies
        Assert.Equal([a2.Id, b2.Id], after.SelectedInOrder);
        Assert.Equal(b2.Id, after.Selected);
        Assert.Single(after.History.Undo);
        Assert.Null(GraphFile.Problem(after.Graph, Registry));
        _ = parts;
    }

    [Fact]
    public void Copies_of_several_take_the_next_free_numbers_as_one_at_a_time_would()
    {
        // s1 to s9 but s7: s2's copy is the first free after it, s7; then s3's, s4's and s5's the next free, s10 to s12.
        var nodes = new List<Node> { Box("s1") };
        for (var i = 2; i <= 9; i++)
        {
            nodes.Add(Move(i == 7 ? "t7" : $"s{i}", nodes[^1].Id));
        }

        var s = Commands.Opened(Graph.Of([.. nodes]), "names.swarf");
        var ids = nodes.Skip(1).Take(4).Select(n => n.Id).ToList();
        var after = Commands.Duplicate(s, Registry, ids);
        Assert.Equal(["s7", "s10", "s11", "s12"], after.SelectedInOrder.Select(i => after.Graph[i].Name));
        var (pasted, _) = Commands.Paste(Selecting.Nodes(s, ids), Registry, Clip.Of(s.Graph, ids)!);
        Assert.Equal(["s7", "s10", "s11", "s12"], pasted.SelectedInOrder.Select(i => pasted.Graph[i].Name));
    }

    [Fact]
    public void Several_copied_paste_into_another_document_together_after_the_last_selected()
    {
        var (s, _, a, b, _, _, _) = Chain();
        var clip = Clip.Of(s.Graph, [a.Id, b.Id])!;
        // Into an empty document: a's plate can't be seen there, so it is taken away, and said; b still works on a's copy.
        var (elsewhere, refused) = Commands.Paste(Commands.New(), Registry, clip);
        Assert.Null(refused);
        Assert.Equal(["a", "b"], elsewhere.Graph.Nodes.Select(n => n.Name));
        Assert.False(elsewhere.Graph.Nodes[0].Arguments.ContainsKey("shape"));
        Assert.Equal(new NodeReference(elsewhere.Graph.Nodes[0].Id), elsewhere.Graph.Nodes[1].Arguments["shape"]);
        Assert.Equal(2, elsewhere.SelectedInOrder.Count);
        Assert.True(elsewhere.Told!.Pasted);

        // Here, with two selected: after the last of them.
        var (here, _) = Commands.Paste(Selecting.Nodes(s, [a.Id, b.Id]), Registry, clip);
        Assert.Equal(["plate", "a", "b", "a2", "b2", "c", "parts"], here.Graph.Nodes.Select(n => n.Name));
    }

    [Fact]
    public void A_node_added_with_several_selected_goes_below_the_last_of_them()
    {
        var (s, _, a, b, _, _, _) = Chain();
        var added = Commands.AddNode(Selecting.Nodes(s, [b.Id, a.Id]), Registry, "op.move");
        Assert.Equal(added.Graph.Nodes[3].Id, added.Selected);
        Assert.Equal(new NodeReference(b.Id), added.Graph.Nodes[3].Arguments["shape"]);
    }

    [Fact]
    public void A_list_arguments_references_are_followed_by_delete_duplicate_and_paste_of_several()
    {
        var graph = GraphFile.Read(File.ReadAllText(Path.Combine(FilesRoot(), "4", "forms", "sketch-with-a-line-pattern-extruded.swarf")));
        var pattern = Tree.AllNodes(graph).First(n => n.Arguments.Values.Any(a => a is ArgumentList));
        var (parameter, list) = pattern.Arguments.First(a => a.Value is ArgumentList) is var e ? (e.Key, (ArgumentList)e.Value) : default;
        var copied = list.Items.OfType<NodeReference>().Select(r => r.Node).ToList();
        Assert.NotEmpty(copied);
        var block = graph.Find(pattern.Id)!.Nodes;
        var set = block.Select(n => n.Id).Where(i => copied.Contains(i) || i == pattern.Id).ToList();
        var s = Selecting.Nodes(Commands.Opened(graph, "pattern.swarf"), set);

        // Duplicated together: the copy of the pattern copies the copies, not the originals.
        var after = Commands.Duplicate(s, Registry, set);
        Assert.Null(after.Refusal);
        {
            var copies = after.SelectedInOrder;
            var copy = after.Graph[copies[set.IndexOf(pattern.Id)]];
            var items = Assert.IsType<ArgumentList>(copy.Arguments[parameter]).Items.OfType<NodeReference>().Select(r => r.Node).ToList();
            Assert.All(items, i => Assert.Contains(i, copies));
            Assert.Null(GraphFile.Problem(after.Graph, Registry));
        }

        // Pasted together, the same.
        var (pasted, refused) = Commands.Paste(s, Registry, Clip.Of(graph, set)!);
        Assert.Null(refused);
        {
            var copies = pasted.SelectedInOrder;
            var items = Assert.IsType<ArgumentList>(pasted.Graph[copies[set.IndexOf(pattern.Id)]].Arguments[parameter]).Items.OfType<NodeReference>().Select(r => r.Node);
            Assert.All(items, i => Assert.Contains(i, copies));
        }

        // Deleted with one of what it copies: the same graph as one at a time, from the last up.
        var two = new List<NodeId> { copied[0], pattern.Id }.OrderBy(i => block.Select(n => n.Id).ToList().IndexOf(i)).ToList();
        Assert.Equal(GraphFile.Write(two.AsEnumerable().Reverse().Aggregate(graph, (g, id) => Deleting.Plan(g, Registry, id)!.After)),
                     GraphFile.Write(Deleting.Plan(graph, Registry, two)!.After));
        // And the pattern's list loses only what went, as one at a time.
        var one = Deleting.Plan(graph, Registry, [copied[0]])!.After;
        Assert.DoesNotContain(Tree.AllNodes(one).SelectMany(n => n.Arguments.Values).OfType<ArgumentList>().SelectMany(l => l.Items).OfType<NodeReference>(), r => r.Node == copied[0]);
    }

    // ----- Move

    [Fact]
    public void Several_side_by_side_move_together_and_a_scattered_selection_is_gathered_first()
    {
        var size = Node.Create("value.number", 1, ("value", Mm(3))).WithName("size");
        var plate = Box("plate");
        var other = Box("other");
        var a = Move("a", plate.Id);
        var spacer = Node.Create("value.number", 1, ("value", Mm(7))).WithName("spacer");
        var b = Node.Create("op.move", 1, ("shape", new NodeReference(a.Id)), ("by", Literals.Vector(new NodeReference(size.Id), Mm(0), Mm(0)))).WithName("b");
        var s = Commands.Opened(Graph.Of(size, plate, other, a, spacer, b), "move.swarf");

        // other and a, side by side, as they are, up one: a uses plate, so plate comes up with them, past size.
        var held = new[] { other.Id, a.Id };
        var up = Moves.Step(s, a.Id, -1, MoveMode.Carry, held);
        Assert.True(up.Moved, up.Refused);
        Assert.Equal(["plate", "other", "a", "size", "spacer", "b"], up.State.Graph.Nodes.Select(n => n.Name));
        Assert.StartsWith("Moved 3 nodes: the 2 held (other, a) and, with them, plate", up.Note, StringComparison.Ordinal);
        Assert.Empty(References.InputsChanged(s.Graph, up.State.Graph));

        // Down one, together: past spacer.
        var down = Moves.Step(s, a.Id, 1, MoveMode.Carry, held);
        Assert.True(down.Moved, down.Refused);
        Assert.Equal(["size", "plate", "spacer", "other", "a", "b"], down.State.Graph.Nodes.Select(n => n.Name));
        Assert.Empty(References.InputsChanged(s.Graph, down.State.Graph));

        // plate and b are scattered: gathered round b, plate comes down with what uses it (a) between them.
        var gathered = Moves.Gather(s, b.Id, [plate.Id, b.Id]);
        Assert.True(gathered.Moved, gathered.Refused);
        var order = gathered.State.Graph.Nodes.Select(n => n.Name).ToList();
        Assert.Equal(["size", "other", "spacer", "plate", "a", "b"], order);
        Assert.Equal([a.Id], gathered.Carried);
        Assert.Empty(References.InputsChanged(s.Graph, gathered.State.Graph));
        Assert.Null(Moves.Invalid(gathered.State.Graph));
    }

    // A graph as written, every name a node didn't have in the original taken away again.
    private static string WithoutNewNames(Graph original, Graph graph)
    {
        foreach (var node in Tree.AllNodes(graph))
        {
            if (node.Name is not null && original.Find(node.Id)?.Node.Name is null)
            {
                graph = graph.Replace(graph[node.Id] with { Name = null });
            }
        }

        return GraphFile.Write(graph);
    }

    [Fact]
    public void A_gather_that_moves_nothing_says_so_and_holds_what_has_to_come_between()
    {
        // a, b, and j joining them (j's target a, its tool b): a and j round a: b, which j uses, comes up with j, and
        // nothing moves; what is held is a, b and j.
        var a = Box("a");
        var b = Box("b");
        var j = Node.Create("op.join", 1, ("target", new NodeReference(a.Id)), ("tool", new NodeReference(b.Id))).WithName("j");
        var s = Commands.Opened(Graph.Of(a, b, j), "join.swarf");
        var gathered = Moves.Gather(s, a.Id, [a.Id, j.Id]);
        Assert.Null(gathered.Refused);
        Assert.False(gathered.Moved);
        Assert.Same(s, gathered.State);
        Assert.Equal([a.Id, b.Id, j.Id], gathered.Gathered);
        Assert.Equal([b.Id], gathered.Carried);

        // p, z, r (of z) and q (of r): z and q round z: r comes up with q; again nothing moves.
        var p = Box("p");
        var z = Box("z");
        var r = Move("r", z.Id);
        var q = Move("q", r.Id);
        var t = Commands.Opened(Graph.Of(p, z, r, q), "zrq.swarf");
        var round = Moves.Gather(t, z.Id, [z.Id, q.Id]);
        Assert.False(round.Moved);
        Assert.Equal([z.Id, r.Id, q.Id], round.Gathered);

        // And a drop where the drag began moves nothing, and says so, whatever is held.
        var dropped = Moves.Dropped(t, z.Id, t.Graph, MoveMode.Carry, [z.Id, r.Id, q.Id]);
        Assert.False(dropped.Moved);
        Assert.Null(dropped.Refused);
        Assert.Same(t, dropped.State);
        Assert.False(Moves.Dropped(t, z.Id, t.Graph.Replace(t.Graph[p.Id] with { Name = "p" }), MoveMode.Run).Moved);
    }

    [Fact]
    public void A_fold_that_hides_selected_nodes_selects_their_holder_saying_how_many_and_commands_refuse_other_than_siblings()
    {
        var inner = Box("inner");
        var lid = Box("lid");
        var parts = Group("parts", inner, lid);
        var plate = Box("plate");
        var s = Commands.Opened(Graph.Of(plate, parts), "fold.swarf");
        s = Commands.Expand(s, parts.Id, true);
        s = Selecting.Nodes(s, [inner.Id, lid.Id]);
        var folded = Commands.Expand(s, parts.Id, false);
        Assert.Equal(parts.Id, folded.Selected);
        Assert.Equal(2, folded.Selection.Hid);
        Assert.Equal(0, Commands.Select(folded, plate.Id).Selection.Hid); // any other selection forgets it
        Assert.Equal(1, Commands.Expand(Commands.Select(Commands.Expand(s, parts.Id, true), lid.Id), parts.Id, false).Selection.Hid);

        // The commands themselves refuse what isn't siblings, whoever calls them.
        var refused = Commands.Delete(s, [plate.Id, inner.Id], Registry);
        Assert.Same(s.Graph, refused.Graph);
        Assert.Contains("aren't side by side in one block", refused.Refusal, StringComparison.Ordinal);
        Assert.Contains("aren't side by side in one block", Commands.Suppress(s, [plate.Id, inner.Id], true).Refusal, StringComparison.Ordinal);
        Assert.NotNull(Commands.Delete(s, [parts.Id, inner.Id], Registry).Refusal); // a node and one inside it are two levels
    }

    // ----- Kept files and their sibling sets

    private static IEnumerable<(string Name, Graph Graph)> KeptFiles()
    {
        var root = FilesRoot();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root, "4"), "*.swarf", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            yield return (Path.GetRelativePath(root, path).Replace('\\', '/'), GraphFile.Read(File.ReadAllText(path)));
        }
    }

    // Pairs and triples of siblings in every block (side by side and one apart), and each block's first and last.
    private static IEnumerable<IReadOnlyList<NodeId>> SiblingSets(Graph graph)
    {
        var blocks = new List<IReadOnlyList<Node>> { graph.Nodes };
        blocks.AddRange(graph.Functions.Select(f => (IReadOnlyList<Node>)f.Body));
        blocks.AddRange(graph.EveryNode().SelectMany(n => n.Blocks).Select(b => (IReadOnlyList<Node>)b.Nodes));
        foreach (var nodes in blocks.Where(b => b.Count >= 2))
        {
            for (var i = 0; i + 1 < nodes.Count; i++)
            {
                yield return [nodes[i].Id, nodes[i + 1].Id];
                if (i + 2 < nodes.Count)
                {
                    yield return [nodes[i].Id, nodes[i + 2].Id];
                    yield return [nodes[i].Id, nodes[i + 1].Id, nodes[i + 2].Id];
                }
            }

            if (nodes.Count > 3)
            {
                yield return [nodes[0].Id, nodes[^1].Id];
            }
        }
    }

    private static string FilesRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "files");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("No tests/files folder above the tests.");
    }
}
