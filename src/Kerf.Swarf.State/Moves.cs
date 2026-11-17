using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

/// <summary>How a node is moved within its block (release-0.2.0.md, reordering; owner, 17 November 2026).</summary>
public enum MoveMode
{
    /// <summary>The graph never changes: what every node uses stays the same. Stops at a node it uses or that uses
    /// it, by name or as "the node above".</summary>
    Keep,

    /// <summary>The graph never changes, and whatever must move with the node comes too: what it uses, moving up; what
    /// uses it, moving down; and the nodes joined to it by "the node above".</summary>
    Carry,

    /// <summary>"The node above" follows the new order on purpose, so nodes may take a different input; named
    /// references still can't end up below what they name. Asked first.</summary>
    Relink,
}

/// <summary>What a move would do: the new state, or why it can't be made; and, re-linking, which nodes would take a
/// different input (to ask about first).</summary>
public sealed record MoveOutcome(AppState State, string? Refused, IReadOnlyList<NodeId> Relinked)
{
    public bool Moved => Refused is null;

    /// <summary>Something to say although it moved: a carry that stopped short of where it was dropped.</summary>
    public string? Note { get; init; }
}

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
            MoveMode.Keep => Keep(s, place, to, before),
            MoveMode.Carry => Carry(s, place, by, before),
            _ => Relink(s, place, to, before),
        };
    }

    /// <summary>
    /// Moves a node to a place in its block, as a drag drops it: <paramref name="to"/> is the index it should end at.
    /// Keep and Re-link check where it ends, not the steps between. Carry steps until the node reaches the place,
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

        var before = new Dependencies(s.Graph);
        var name = Capital(Called(s.Graph, id));
        var moved = s.Graph.Move(id, to - place.Index);
        switch (mode)
        {
            case MoveMode.Keep:
            {
                if (Invalid(moved) is { } bad)
                {
                    return new MoveOutcome(s, $"{name} can't go there: {bad}.", []);
                }

                if (Changed(s.Graph, moved, before) is { Count: > 0 } changed)
                {
                    var who = string.Join(", ", changed.Take(3).Select(c => Called(s.Graph, c)));
                    return new MoveOutcome(s, $"{name} can't go there without changing what {who} {(changed.Count == 1 ? "uses" : "use")}. " +
                                              "Hold Shift to carry what it needs with it, or Ctrl (Cmd on a Mac) to re-link.", []);
                }

                return new MoveOutcome(Commands.Edit(s, moved, id), null, []);
            }

            case MoveMode.Relink:
                return Invalid(moved) is { } invalid
                    ? new MoveOutcome(s, $"{name} can't go there: {invalid}.", [])
                    : new MoveOutcome(Commands.Edit(s, moved, id), null, Changed(s.Graph, moved, before));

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

                var result = Commands.Edit(s, at.Graph, id);
                return new MoveOutcome(result, null, []) { Note = stopped is null ? null : $"Carried as far as it could go: {stopped}" };
            }
        }
    }

    // ----- Keep: one place, nothing any node uses may change.

    private static MoveOutcome Keep(AppState s, NodePlace place, int to, Dependencies before)
    {
        var id = place.Node.Id;
        var other = place.Nodes[to];
        var moved = s.Graph.Move(id, to - place.Index);
        if (Changed(s.Graph, moved, before) is not { Count: > 0 } changed && Invalid(moved) is null)
        {
            return new MoveOutcome(Commands.Edit(s, moved, id), null, []);
        }

        var name = Capital(Called(s.Graph, id));
        var otherName = Called(s.Graph, other.Id);
        var subtree = Subtree(place.Node);
        var otherTree = Subtree(other);
        var why =
            Uses(before, subtree, otherTree) ? $"it uses {otherName}"
            : Uses(before, otherTree, subtree) ? $"{otherName} uses it"
            : "a node that takes the node above would take a different one";
        return new MoveOutcome(s, $"{name} can't move {(to < place.Index ? "above" : "below")} {otherName}: {why}. " +
                                  "Hold Shift to carry what it needs with it, or Ctrl (Cmd on a Mac) to re-link.", []);
    }

    // ----- Carry: units of nodes joined by "the node above" move together, with what they use or what uses them.

    private static MoveOutcome Carry(AppState s, NodePlace place, int by, Dependencies before)
    {
        var nodes = place.Nodes;
        var units = Units(nodes);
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
            if (past < 0 || (past == 0 && Pinned(nodes)))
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
            if (mine == 0 && Pinned(nodes))
            {
                return new MoveOutcome(s, $"{name} takes what its block starts from, so it stays first.", []);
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

        var moved = s.Graph.Arrange(place.Node.Id, [.. order.SelectMany(u => units[u]).Select(i => nodes[i].Id)]);
        if (Changed(s.Graph, moved, before) is { Count: > 0 } || Invalid(moved) is not null)
        {
            // Can't happen by the rules above; if it does, say so rather than change the graph.
            return new MoveOutcome(s, $"{name} couldn't be carried without changing what a node uses, so it wasn't moved.", []);
        }

        return new MoveOutcome(Commands.Edit(s, moved, place.Node.Id), null, []);
    }

    /// <summary>Runs of nodes joined by "the node above": a node that takes it is glued to the one before.</summary>
    private static List<List<int>> Units(IReadOnlyList<Node> nodes)
    {
        var units = new List<List<int>>();
        for (var i = 0; i < nodes.Count; i++)
        {
            if (i > 0 && TakesAbove(nodes[i]))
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

    /// <summary>Whether the block's first node takes what the block starts from, which holds it first.</summary>
    private static bool Pinned(IReadOnlyList<Node> nodes) => nodes.Count > 0 && TakesAbove(nodes[0]);

    // ----- Re-link: one place, named references permitting; reports the nodes whose input changes.

    private static MoveOutcome Relink(AppState s, NodePlace place, int to, Dependencies before)
    {
        var id = place.Node.Id;
        var moved = s.Graph.Move(id, to - place.Index);
        if (Invalid(moved) is { } bad)
        {
            return new MoveOutcome(s, $"{Capital(Called(s.Graph, id))} can't move there: {bad}.", []);
        }

        return new MoveOutcome(Commands.Edit(s, moved, id), null, Changed(s.Graph, moved, before));
    }

    // ----- The graph's checks

    /// <summary>The nodes whose inputs differ between two graphs.</summary>
    public static IReadOnlyList<NodeId> Changed(Graph from, Graph to, Dependencies? before = null)
    {
        before ??= new Dependencies(from);
        var after = new Dependencies(to);
        return [.. Tree.AllNodes(from).Select(n => n.Id).Where(n => !before.Uses(n).SetEquals(after.Uses(n)))];
    }

    /// <summary>Why a graph is invalid (a named reference to a node it can't see, such as one below it), or null.</summary>
    public static string? Invalid(Graph graph)
    {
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
                case Call c:
                    foreach (var n in Named(c.Arguments.Values))
                    {
                        yield return n;
                    }

                    break;
            }
        }
    }

    /// <summary>Whether a node takes "the node above": an argument of its own, or, through a block's first node, what
    /// the block starts from, which is the node above its owner (C8).</summary>
    public static bool TakesAbove(Node node) =>
        HasAbove(node.Arguments.Values) || node.Blocks.Any(b => b.Nodes.Count > 0 && TakesAbove(b.Nodes[0]));

    private static bool HasAbove(IEnumerable<Argument> arguments) => arguments.Any(a => a switch
    {
        Above => true,
        PathReference p => HasAbove([p.Root]),
        Call c => HasAbove(c.Arguments.Values),
        _ => false,
    });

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
