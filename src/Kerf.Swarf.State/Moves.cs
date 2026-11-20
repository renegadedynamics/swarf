using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.State;

/// <summary>How a node is moved within its block (release-0.2.0.md, reordering; owner, 17 November 2026).</summary>
public enum MoveMode
{
    /// <summary>The graph never changes, and whatever must move with the node comes too: what it uses, moving up; what
    /// uses it, moving down; and the nodes joined to it, each working on the one before (<see cref="Moves.Joined"/>).</summary>
    Carry,

    /// <summary>The node moves on its own (Shift; owner, 18 November 2026, replacing a mode that refused instead, and
    /// Ctrl/Cmd to re-link): an input that works on the node before follows the new order, so nodes may take a different
    /// input, asked about first; other references still can't end up below what they name. F4 of docs/format-4.md
    /// replaces it with the splice.</summary>
    Relink,
}

/// <summary>What a move would do: the new state, or why it can't be made; and, re-linking, which nodes would take a
/// different input (to ask about first).</summary>
public sealed record MoveOutcome(AppState State, string? Refused, IReadOnlyList<NodeId> Relinked)
{
    public bool Moved => Refused is null;

    /// <summary>Something to say although it moved: what was carried with it, or a carry that stopped short of where it
    /// was dropped.</summary>
    public string? Note { get; init; }

    /// <summary>The other nodes that moved with it, carried.</summary>
    public IReadOnlyList<NodeId> Carried { get; init; } = [];
}

/// <summary>A place to move a node to: in an owner's block, or among the top nodes (no owner), before the node at an
/// index there now (the count for the end).</summary>
public readonly record struct Slot(NodeId? Owner, string? Block, int Index);

/// <summary>
/// Reordering nodes within a block. No move ever leaves the graph invalid (a named reference below what it names);
/// within that, the mode says what may change. Each step is one place; a refusal says why, and which modifier allows it.
/// </summary>
public static class Moves
{
    /// <summary>Moves a node one place up (−1) or down (+1) in its block, as the mode allows.</summary>
    public static MoveOutcome Step(AppState s, NodeId id, int by, MoveMode mode)
    {
        if (s.Graph.Find(id) is not { } place || by is not (-1 or 1))
        {
            return new MoveOutcome(s, "There's no such node to move.", []);
        }

        var siblings = place.Nodes;
        var to = place.Index + by;
        var name = Called(s.Graph, id);
        if (to < 0 || to >= siblings.Count)
        {
            return new MoveOutcome(s, $"{Capital(name)} is already {(by < 0 ? "first" : "last")} in its block.", []);
        }

        var before = new Dependencies(s.Graph);
        return mode switch
        {
            MoveMode.Carry => Carry(s, place, by, before),
            _ => Relink(s, place, to, before),
        };
    }

    /// <summary>
    /// Moves a node to a place in its block, as a drag drops it: <paramref name="to"/> is the index it should end at.
    /// Re-link checks where it ends, not the steps between. Carry steps until the node reaches the place,
    /// carrying as it goes; if it can't get all the way, it stops as near as it can and says why.
    /// </summary>
    public static MoveOutcome To(AppState s, NodeId id, int to, MoveMode mode)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return new MoveOutcome(s, "There's no such node to move.", []);
        }

        to = Math.Clamp(to, 0, place.Nodes.Count - 1);
        if (to == place.Index)
        {
            return new MoveOutcome(s, null, []);
        }

        var name = Capital(Called(s.Graph, id));
        switch (mode)
        {
            case MoveMode.Relink:
                var raised = Raise(s.Graph);
                var moved = Lower(References.Rewrite(raised, raised.Move(id, to - place.Index)).Graph);
                return Invalid(moved) is { } invalid
                    ? new MoveOutcome(s, $"{name} can't go there: {invalid}.", [])
                    : new MoveOutcome(Commands.Edit(s, Names.OnDemand(moved, Registry.Default), id), null, Changed(s.Graph, moved));

            default:
            {
                // Carried a step at a time towards the place, each step keeping the graph; one undo step for them all.
                var by = Math.Sign(to - place.Index);
                var at = s;
                string? stopped = null;
                while (at.Graph.Find(id) is { } now && (by < 0 ? now.Index > to : now.Index < to))
                {
                    var step = Step(at, id, by, MoveMode.Carry);
                    if (step.Refused is { } why)
                    {
                        stopped = why;
                        break;
                    }

                    at = step.State;
                }

                if (ReferenceEquals(at, s))
                {
                    return new MoveOutcome(s, stopped ?? $"{name} can't be carried there.", []);
                }

                var result = Commands.Edit(s, Names.OnDemand(at.Graph, Registry.Default), id);
                return new MoveOutcome(result, null, []) { Note = stopped is null ? null : $"Carried as far as it could go: {stopped}" };
            }
        }
    }

    // ----- Into and out of blocks, and to any place

    /// <summary>Moves a node into the last block of the node above it, at its end (Alt+Right). References to it, and
    /// its own, are written again to keep working (<see cref="References"/>): from outside a group it's reached as
    /// <c>group.node</c>, named if it wasn't; in a list, <c>list[3]</c>. Inside an if, a switch, a loop or a sketch there's
    /// no path to it, so a node outside using it is refused, or, re-linking, uses that node's output instead. Carrying,
    /// the nodes joined to it go in with it.</summary>
    public static MoveOutcome In(AppState s, NodeId id, MoveMode mode)
    {
        if (s.Graph.Find(id) is not { } place || place.Index == 0 || place.Nodes[place.Index - 1] is not { Blocks.Count: > 0 } owner)
        {
            return new MoveOutcome(s, "There's no block just above it to move it into.", []);
        }

        var block = owner.Blocks[^1];
        return Place(s, id, new Slot(owner.Id, block.Name, block.Nodes.Count), mode, $"into {Called(s.Graph, owner.Id)}");
    }

    /// <summary>Moves a node out of its block, to just after the node holding it (Alt+Left), its references written
    /// again to keep working, as <see cref="In"/>. Carrying, what uses it in the block comes out after it.</summary>
    public static MoveOutcome Out(AppState s, NodeId id, MoveMode mode)
    {
        if (s.Graph.Find(id) is not { Owners.Count: > 0 } place)
        {
            return new MoveOutcome(s, $"{Capital(Called(s.Graph, id))} isn't in a block.", []);
        }

        var owner = place.Owners[^1].Owner.Id;
        var outer = s.Graph.Find(owner)!;
        var slot = outer.Owners.Count > 0
            ? new Slot(outer.Owners[^1].Owner.Id, outer.Owners[^1].Block, outer.Index + 1)
            : new Slot(null, null, outer.Index + 1);
        return Place(s, id, slot, mode, $"out of {Called(s.Graph, owner)}");
    }

    /// <summary>
    /// Moves a node to a place anywhere among the nodes it's with (the graph's, or a function's), as a drag drops it:
    /// into a block, out of one, or within its own (<see cref="To"/>). Carrying (owner, 17 November 2026): moving up, it
    /// collects what it uses as it passes it; moving down, it pushes along what uses it; and the nodes joined to it,
    /// each working on the one before, come too. They all land together at the place, in their order, so into a group they
    /// all go in.
    /// </summary>
    public static MoveOutcome Into(AppState s, NodeId id, Slot slot, MoveMode mode)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return new MoveOutcome(s, "There's no such node to move.", []);
        }

        var owner = place.Owners.Count > 0 ? place.Owners[^1].Owner.Id : (NodeId?)null;
        var block = place.Owners.Count > 0 ? place.Owners[^1].Block : null;
        if (slot.Owner == owner && slot.Block == block)
        {
            return To(s, id, slot.Index > place.Index ? slot.Index - 1 : slot.Index, mode);
        }

        return Place(s, id, slot, mode, slot.Owner is { } o ? $"into {Called(s.Graph, o)}" : "there");
    }

    /// <summary>Moves a node, and carrying, what goes with it, to a slot; references written again, then checked.</summary>
    private static MoveOutcome Place(AppState s, NodeId id, Slot slot, MoveMode mode, string where)
    {
        // Moved alone, the inputs that follow the order are held apart until the move is done (Raise).
        var graph = mode == MoveMode.Relink ? Raise(s.Graph) : s.Graph;
        var name = Capital(Called(graph, id));
        if (graph.Find(id) is not { } place)
        {
            return new MoveOutcome(s, "There's no such node to move.", []);
        }

        var top = place.Function?.Body ?? graph.Nodes;
        IReadOnlyList<Node> there;
        if (slot.Owner is { } o)
        {
            if (graph.Find(o) is not { } at || at.Node.Block(slot.Block ?? "") is not { } b || (at.Function?.Id != place.Function?.Id))
            {
                return new MoveOutcome(s, "There's no such block to move it into.", []);
            }

            if (o == id || References.Holds(graph, id, o))
            {
                return new MoveOutcome(s, $"{name} can't go inside itself.", []);
            }

            there = b.Nodes;
        }
        else
        {
            there = top;
        }

        var moving = mode == MoveMode.Carry ? Carried(graph, top, place, slot, there) : [id];

        // A group's named nodes are what it holds: name what goes in, if anything uses it.
        if (slot.Owner is { } g && graph[g].Operation == Flow.Group)
        {
            var dependencies = new Dependencies(graph);
            foreach (var m in moving.Where(m => graph[m].Name is null && dependencies.UsedBy(m).Count > 0))
            {
                graph = graph.EnsureNamed(m, Registry.Default.Find(graph[m].Operation)?.NameStem ?? "node");
            }
        }

        // Taken out, then put in together just before the first node at the slot that isn't moving.
        var nodes = moving.Select(m => graph[m]).ToList();
        var anchor = there.Skip(slot.Index).FirstOrDefault(n => !moving.Contains(n.Id))?.Id;
        var moved = graph;
        foreach (var m in moving)
        {
            moved = moved.Remove(m);
        }

        var index = anchor is { } a ? moved.Find(a)!.Index : slot.Owner is { } so ? moved[so].Block(slot.Block!)!.Nodes.Count : (place.Function is { } f ? moved.Function(f.Id)!.Body.Count : moved.Nodes.Count);
        foreach (var node in nodes)
        {
            moved = slot.Owner is { } so2 ? moved.InsertInto(so2, slot.Block!, index, node)
                : place.Function is { } fn ? moved.InsertIntoFunction(fn.Id, index, node)
                : moved.Insert(index, node);
            index++;
        }

        var outcome = Settle(s, graph, moved, id, mode, where);
        var others = moving.Where(m => m != id).ToList();
        return outcome.Moved && others.Count > 0
            ? outcome with { Carried = others, Note = $"Moved with it: {string.Join(", ", others.Take(5).Select(c => Called(graph, c)))}{(others.Count > 5 ? ", …" : "")}." }
            : outcome;
    }

    /// <summary>
    /// What moves with a node carried to a slot, in reading order: the node and those joined to it;
    /// moving up, what they use among the nodes passed on the way; moving down, what uses them. A node passed is moved
    /// whole, with its blocks. Whether that keeps the graph is checked after (<see cref="Settle"/>), not assumed here.
    /// </summary>
    private static List<NodeId> Carried(Graph graph, IReadOnlyList<Node> top, NodePlace place, Slot slot, IReadOnlyList<Node> there)
    {
        // Reading order: each node, then its blocks' nodes; and where each node's subtree ends.
        var order = new Dictionary<NodeId, int>();
        var last = new Dictionary<NodeId, int>();
        var blockOf = new Dictionary<NodeId, IReadOnlyList<Node>>();
        var owners = new Dictionary<NodeId, NodeId?>();
        void Walk(IReadOnlyList<Node> nodes, NodeId? owner)
        {
            foreach (var n in nodes)
            {
                order[n.Id] = order.Count;
                blockOf[n.Id] = nodes;
                owners[n.Id] = owner;
                foreach (var b in n.Blocks)
                {
                    Walk(b.Nodes, n.Id);
                }

                last[n.Id] = order.Count - 1;
            }
        }

        Walk(top, null);
        var id = place.Node.Id;

        // Where the slot falls in reading order: just before the node at it, or after the end of its block.
        double at;
        if (slot.Index < there.Count)
        {
            at = order[there[slot.Index].Id] - 0.5;
        }
        else if (there.Count > 0)
        {
            at = last[there[^1].Id] + 0.5;
        }
        else if (slot.Owner is { } o)
        {
            // An empty block: after its owner and any blocks before it.
            var node = graph[o];
            at = order[o] + 0.5;
            foreach (var b in node.Blocks.TakeWhile(b => b.Name != slot.Block))
            {
                if (b.Nodes.Count > 0)
                {
                    at = last[b.Nodes[^1].Id] + 0.5;
                }
            }
        }
        else
        {
            at = order.Count - 0.5;
        }

        var up = at < order[id];
        var low = up ? at : last[id];
        var high = up ? order[id] : at;

        // Nodes holding the node or the slot stay where they are.
        var fixedIds = new HashSet<NodeId>(place.Owners.Select(w => w.Owner.Id));
        for (var w = slot.Owner; w is { } x; w = owners[x])
        {
            fixedIds.Add(x);
        }

        // The nodes passed: between the two in reading order, each counted whole (not those inside one passed).
        var passed = new HashSet<NodeId>();
        foreach (var (n, k) in order.OrderBy(e => e.Value))
        {
            if (k > low && k < high && !fixedIds.Contains(n) && !Within(n))
            {
                passed.Add(n);
            }
        }

        bool Within(NodeId n)
        {
            for (var w = owners[n]; w is { } x; w = owners[x])
            {
                if (passed.Contains(x))
                {
                    return true;
                }
            }

            return false;
        }

        // What each node uses, references followed through groups and lists to the node they reach.
        var dependencies = new Dependencies(graph);
        var reached = new Dictionary<NodeId, HashSet<NodeId>>();
        HashSet<NodeId> UsesOf(NodeId n)
        {
            if (!reached.TryGetValue(n, out var set))
            {
                set = [.. dependencies.Uses(n)];
                foreach (var a in Arguments(graph[n].Arguments.Values))
                {
                    if (References.Resolve(graph, a) is { } r)
                    {
                        set.Add(r.Target);
                    }
                }

                reached[n] = set;
            }

            return set;
        }

        IEnumerable<NodeId> Whole(NodeId n) => order.Where(e => e.Value >= order[n] && e.Value <= last[n]).Select(e => e.Key);
        bool UsesAny(NodeId from, NodeId to)
        {
            var targets = Whole(to).ToHashSet();
            return Whole(from).Any(f => UsesOf(f).Overlaps(targets));
        }

        // A node's run, each working on the one before, among those allowed to move.
        IEnumerable<NodeId> Run(NodeId n, Func<NodeId, bool> allowed)
        {
            var nodes = blockOf[n];
            var i = nodes.Select((x, k) => (x, k)).First(e => e.x.Id == n).k;
            var from = i;
            while (from > 0 && Joined(graph, nodes, from) && allowed(nodes[from - 1].Id))
            {
                from--;
            }

            var to = i;
            while (to + 1 < nodes.Count && Joined(graph, nodes, to + 1) && allowed(nodes[to + 1].Id))
            {
                to++;
            }

            return nodes.Skip(from).Take(to - from + 1).Select(x => x.Id);
        }

        var moving = Run(id, n => !fixedIds.Contains(n)).ToHashSet();
        bool More()
        {
            foreach (var p in passed.Where(p => !moving.Contains(p)))
            {
                if (moving.Any(m => up ? UsesAny(m, p) : UsesAny(p, m)))
                {
                    moving.UnionWith(Run(p, x => passed.Contains(x) || moving.Contains(x)));
                    return true;
                }
            }

            return false;
        }

        while (More())
        {
        }

        return [.. moving.OrderBy(m => order[m])];
    }

    private static IEnumerable<Argument> Arguments(IEnumerable<Argument> arguments)
    {
        foreach (var a in arguments)
        {
            yield return a;
            foreach (var inner in Arguments(Nested.In(a))) // a call's own arguments, a selector's shape
            {
                yield return inner;
            }
        }
    }

    /// <summary>A move across blocks finished: references written again, then checked as the mode says.</summary>
    private static MoveOutcome Settle(AppState s, Graph before, Graph moved, NodeId id, MoveMode mode, string where)
    {
        var name = Capital(Called(s.Graph, id));
        var relink = mode == MoveMode.Relink;
        var (graph, lost) = References.Rewrite(before, moved, through: relink);
        if (lost.Count > 0)
        {
            var (user, target) = lost[0];
            return new MoveOutcome(s, $"{name} can't move {where}: {Called(before, user)} uses {Called(before, target)}, and couldn't reach it there" +
                                      (relink ? "." : $". Hold Shift to move it on its own, and {Called(before, user)} will use the output of what holds it instead."), []);
        }

        graph = relink ? Lower(graph) : graph;
        if (Invalid(graph) is { } bad)
        {
            return new MoveOutcome(s, $"{name} can't move {where}: {bad}.", []);
        }

        var changed = References.Changed(s.Graph, graph);
        if (changed.Count > 0 && !relink)
        {
            var who = string.Join(", ", changed.Take(3).Select(c => Called(before, c)));
            return new MoveOutcome(s, $"{name} can't move {where} without changing what {who} {(changed.Count == 1 ? "uses" : "use")}. " +
                                      "Hold Shift to move it on its own, re-linking.", []);
        }

        return new MoveOutcome(Commands.Edit(s, Names.OnDemand(graph, Registry.Default), id), null, changed);
    }

    // ----- Carry: units of nodes each working on the one before move together, with what they use or what uses them.

    private static MoveOutcome Carry(AppState s, NodePlace place, int by, Dependencies before)
    {
        var nodes = place.Nodes;
        var units = Units(s.Graph, nodes);
        var unitOf = new int[nodes.Count];
        for (var u = 0; u < units.Count; u++)
        {
            foreach (var i in units[u])
            {
                unitOf[i] = u;
            }
        }

        // Which units each unit uses, among this block's.
        var subtrees = nodes.Select(Subtree).ToList();
        var uses = new HashSet<int>[units.Count];
        for (var u = 0; u < units.Count; u++)
        {
            uses[u] = [];
            for (var v = 0; v < units.Count; v++)
            {
                if (u != v && units[u].Any(i => units[v].Any(j => Uses(before, subtrees[i], subtrees[j]))))
                {
                    uses[u].Add(v);
                }
            }
        }

        var mine = unitOf[place.Index];
        var name = Capital(Called(s.Graph, place.Node.Id));
        var order = Enumerable.Range(0, units.Count).ToList();
        if (by < 0)
        {
            // Up: past the nearest unit above that it doesn't need; what it needs between comes too.
            var needed = Closure(mine, u => uses[u]);
            var past = Enumerable.Range(0, mine).Reverse().FirstOrDefault(u => !needed.Contains(u), -1);
            if (past == 0 && Pinned(s.Graph, nodes))
            {
                // Not what it uses: the first node works on what its block starts from, and is kept next to it.
                return new MoveOutcome(s, $"{name} can't go above {Called(s.Graph, nodes[0].Id)}: that works on what its block starts from, " +
                                          "so it stays first.", []);
            }

            if (past < 0)
            {
                return new MoveOutcome(s, $"{name} is as high as what it uses lets it go.", []);
            }

            order.Remove(past);
            order.Insert(mine, past);
        }
        else
        {
            // Down: past the nearest unit below that doesn't need it; what needs it between comes too. A first unit
            // that takes what the block starts from stays first.
            if (mine == 0 && Pinned(s.Graph, nodes))
            {
                return new MoveOutcome(s, $"{name} works on what its block starts from, so it stays first.", []);
            }

            var needing = Closure(mine, u => Enumerable.Range(0, units.Count).Where(v => uses[v].Contains(u)));
            var past = Enumerable.Range(mine + 1, units.Count - mine - 1).FirstOrDefault(u => !needing.Contains(u), -1);
            if (past < 0)
            {
                return new MoveOutcome(s, $"{name} is as low as what uses it lets it go.", []);
            }

            order.Remove(past);
            order.Insert(mine, past);
        }

        var moved = References.Rewrite(s.Graph, s.Graph.Arrange(place.Node.Id, [.. order.SelectMany(u => units[u]).Select(i => nodes[i].Id)])).Graph;
        if (Changed(s.Graph, moved, before) is { Count: > 0 } || Invalid(moved) is not null)
        {
            // Can't happen by the rules above; if it does, say so rather than change the graph.
            return new MoveOutcome(s, $"{name} couldn't be carried without changing what a node uses, so it wasn't moved.", []);
        }

        return new MoveOutcome(Commands.Edit(s, Names.OnDemand(moved, Registry.Default), place.Node.Id), null, []);
    }

    /// <summary>Runs of nodes each working on the one before: such a node is glued to the one before it.</summary>
    private static List<List<int>> Units(Graph graph, IReadOnlyList<Node> nodes)
    {
        var units = new List<List<int>>();
        for (var i = 0; i < nodes.Count; i++)
        {
            if (i > 0 && Joined(graph, nodes, i))
            {
                units[^1].Add(i);
            }
            else
            {
                units.Add([i]);
            }
        }

        return units;
    }

    /// <summary>Whether the block's first node works on what the block starts from, which holds it first.</summary>
    private static bool Pinned(Graph graph, IReadOnlyList<Node> nodes) => nodes.Count > 0 && Joined(graph, nodes, 0);

    // ----- Re-link: one place, named references permitting; reports the nodes whose input changes.

    private static MoveOutcome Relink(AppState s, NodePlace place, int to, Dependencies before)
    {
        var id = place.Node.Id;
        var raised = Raise(s.Graph);
        var moved = Lower(References.Rewrite(raised, raised.Move(id, to - place.Index)).Graph);
        if (Invalid(moved) is { } bad)
        {
            return new MoveOutcome(s, $"{Capital(Called(s.Graph, id))} can't move there: {bad}.", []);
        }

        return new MoveOutcome(Commands.Edit(s, Names.OnDemand(moved, Registry.Default), id), null, Changed(s.Graph, moved, before));
    }

    /// <summary>
    /// What an input that works on the node before becomes while a node is moved alone: "the node before, whichever it
    /// is when the move is done". Inputs are references by id (D1 of docs/format-4.md), so no move changes one by
    /// itself; but moving a node alone (Shift) has always meant that the rows joined by the rail work on whichever row
    /// is before them afterwards, asked about first, and it keeps that meaning until the splice of F4 replaces it.
    /// This is never in a graph a move returns: <see cref="Raise"/> puts it in and <see cref="Lower"/> takes it out.
    /// </summary>
    private sealed record WhicheverIsBefore : Argument
    {
        public static WhicheverIsBefore Instance { get; } = new();
    }

    /// <summary>The graph with each joining input that refers to the node before (<see cref="Tree.Joined"/>) held as
    /// <see cref="WhicheverIsBefore"/>, to be moved.</summary>
    private static Graph Raise(Graph graph)
    {
        var raised = graph;
        foreach (var node in Tree.AllNodes(graph))
        {
            if (Tree.Before(graph, node.Id) is not { } before)
            {
                continue;
            }

            var held = Tree.WithLeads(graph, Registry.Default, node, (r, _) => r.Node == before ? WhicheverIsBefore.Instance : r);
            if (!ReferenceEquals(held, node))
            {
                raised = raised.Replace(held);
            }
        }

        return raised;
    }

    /// <summary>The moved graph with each input held by <see cref="Raise"/> a reference to the node now before it; or,
    /// where nothing is before it now, taken away, so that the node says what it needs.</summary>
    private static Graph Lower(Graph graph)
    {
        var lowered = graph;
        foreach (var node in Tree.AllNodes(graph))
        {
            var before = Tree.Before(graph, node.Id);
            var arguments = Lowered(node.Arguments, before);
            if (!ReferenceEquals(arguments, node.Arguments))
            {
                lowered = lowered.Replace(node with { Arguments = arguments });
            }
        }

        return lowered;
    }

    private static Schematiq.Collections.ISchematiqDictionary<string, Argument> Lowered(Schematiq.Collections.ISchematiqDictionary<string, Argument> arguments, NodeId? before)
    {
        var result = arguments;
        foreach (var (name, argument) in arguments)
        {
            switch (argument)
            {
                case WhicheverIsBefore:
                    result = before is { } b ? result.SetItem(name, new NodeReference(b)) : result.Remove(name);
                    break;
                // A selector of the node before selects of whichever is before it now; with nothing before it, it has
                // nothing to select of, and the input that held it says what it needs.
                case Selector { Of: WhicheverIsBefore } selector:
                    result = before is { } shape ? result.SetItem(name, selector with { Of = new NodeReference(shape) }) : result.Remove(name);
                    break;
                case Call call:
                    var inner = Lowered(call.Arguments, before);
                    if (!ReferenceEquals(inner, call.Arguments))
                    {
                        result = result.SetItem(name, call with { Arguments = inner });
                    }

                    break;
            }
        }

        return result;
    }

    // ----- The graph's checks

    /// <summary>The nodes whose inputs differ between two graphs.</summary>
    public static IReadOnlyList<NodeId> Changed(Graph from, Graph to, Dependencies? before = null) => References.Changed(from, to);

    /// <summary>
    /// What's out of place in a sketch, if anything (docs/sketch-nodes.md): its geometry, constraints and dimensions stay in
    /// it, and nothing else goes there but Number nodes. So no move takes a line out of its sketch, or a
    /// box into one.
    /// </summary>
    public static string? SketchProblem(Graph graph)
    {
        foreach (var node in Tree.AllNodes(graph))
        {
            var place = graph.Find(node.Id)!;
            var inSketch = place.Owners.Count > 0 && place.Owners[^1].Owner.Operation == Flow.Sketch;
            if (Core.Sketching.SketchNodes.InSketchOnly(node.Operation) && !inSketch)
            {
                return $"{Called(graph, node.Id)} is part of a sketch, and can't be anywhere else";
            }

            if (inSketch && !Core.Sketching.SketchNodes.Allowed(node.Operation))
            {
                return $"only a sketch's own geometry, constraints and dimensions, and Number nodes, go in a sketch, not {Called(graph, node.Id)}";
            }
        }

        return null;
    }

    /// <summary>Why a graph is invalid (a named reference to a node it can't see, such as one below it), or null.</summary>
    public static string? Invalid(Graph graph)
    {
        if (SketchProblem(graph) is { } sketch)
        {
            return sketch;
        }

        foreach (var node in Tree.AllNodes(graph))
        {
            var visible = Tree.Visible(graph, node.Id).Select(v => v.Node.Id).ToHashSet();
            foreach (var target in Named(node.Arguments.Values))
            {
                if (!visible.Contains(target) && graph.Find(target) is not null)
                {
                    return $"{Called(graph, node.Id)} uses {Called(graph, target)}, which would be below it";
                }
            }
        }

        return null;
    }

    private static IEnumerable<NodeId> Named(IEnumerable<Argument> arguments)
    {
        foreach (var a in arguments)
        {
            switch (a)
            {
                case NodeReference r:
                    yield return r.Node;
                    break;
                case PathReference p:
                    foreach (var n in Named([p.Root]))
                    {
                        yield return n;
                    }

                    break;
                case Call or Selector:
                    foreach (var n in Named(Nested.In(a)))
                    {
                        yield return n;
                    }

                    break;
            }
        }
    }

    /// <summary>The run of nodes a node is in, each working on the one before (just the node, if none), in order.</summary>
    public static IReadOnlyList<NodeId> Run(Graph graph, NodeId id)
    {
        if (graph.Find(id) is not { } place)
        {
            return [];
        }

        var nodes = place.Nodes;
        var (from, to) = (place.Index, place.Index);
        while (from > 0 && Joined(graph, nodes, from))
        {
            from--;
        }

        while (to + 1 < nodes.Count && Joined(graph, nodes, to + 1))
        {
            to++;
        }

        return [.. nodes.Skip(from).Take(to - from + 1).Select(n => n.Id)];
    }

    /// <summary>
    /// Whether the node at a place in a block works on the node before it (<see cref="Tree.Joined"/>): the one before
    /// it in the block, or, for the block's first node, what the block starts from (<see cref="Tree.Before"/>). Such
    /// nodes make a run: the list joins them by its rail, and a run moves together.
    /// </summary>
    public static bool Joined(Graph graph, IReadOnlyList<Node> nodes, int index, Registry? registry = null) =>
        Tree.Joined(graph, registry ?? Registry.Default, nodes[index], index > 0 ? nodes[index - 1].Id : Tree.Before(graph, nodes[index].Id));

    private static HashSet<NodeId> Subtree(Node node)
    {
        var ids = new HashSet<NodeId> { node.Id };
        foreach (var inner in node.Blocks.SelectMany(b => b.Nodes))
        {
            ids.UnionWith(Subtree(inner));
        }

        return ids;
    }

    /// <summary>Whether any node in one subtree uses any in another.</summary>
    private static bool Uses(Dependencies d, HashSet<NodeId> from, HashSet<NodeId> to) => from.Any(f => d.Uses(f).Overlaps(to));

    private static HashSet<int> Closure(int start, Func<int, IEnumerable<int>> next)
    {
        var seen = new HashSet<int>();
        var todo = new Stack<int>(next(start));
        while (todo.TryPop(out var u))
        {
            if (seen.Add(u))
            {
                foreach (var v in next(u))
                {
                    todo.Push(v);
                }
            }
        }

        return seen;
    }

    /// <summary>A node as messages name it: by its name, or else by its place ("node 3").</summary>
    private static string Called(Graph graph, NodeId id) => graph.Find(id)?.Node.Name ?? Tree.Label(graph, id);

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
