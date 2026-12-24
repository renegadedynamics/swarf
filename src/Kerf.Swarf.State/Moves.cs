using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>How a node is moved (release-0.2.0.md, reordering; owner, 17 and 18 November 2026; F4 of docs/format-4.md;
/// the run, owner, 20 November 2026).</summary>
public enum MoveMode
{
    /// <summary>A plain move of the one node (the assistants' move; in the app, Ctrl+Shift with a drag or the arrows, Cmd+Shift
    /// on a Mac, to move a node without its run): the node moves and every reference stays, so no move
    /// changes what any node uses. A node can't sit above what it uses, so what it uses is carried up with it and what
    /// uses it is pushed down, worked out from the real dependencies alone.</summary>
    Carry,

    /// <summary>A plain move of the run the node is in (drag, Alt+arrows; owner, 20 November 2026): the nodes each
    /// working on the one before that the list joins by its rail (<see cref="Moves.Run"/>) move as one block, in their
    /// order, carried as <see cref="Carry"/> carries one node. What the maker sees as one thing moves as one thing; no
    /// reference changes.</summary>
    Run,

    /// <summary>A splice (Shift): the node is taken out of its chain as a delete would take it (its users are handed its
    /// base) and put in where it lands as an add would put it (its base becomes the node before its new place, and it
    /// takes that node's place for everything below). Asked first, naming every input that changes. Only a node with a
    /// base can be spliced.</summary>
    Splice,
}

/// <summary>What a move would do: the new state, or why it can't be made. What it would change, if anything, is in the
/// state's <see cref="AppState.Told"/>, and <see cref="Question"/> is what is asked before it is made.</summary>
/// <param name="State">The state after the move, or the state given if it was refused.</param>
/// <param name="Refused">Why it can't be made; null if it can.</param>
/// <param name="Changed">The nodes that would use something different, or whose result comes from elsewhere: a splice's,
/// and the owners of blocks whose result a move changes. Shown amber while dragging.</param>
public sealed record MoveOutcome(AppState State, string? Refused, IReadOnlyList<NodeId> Changed)
{
    /// <summary>Whether it moved: not refused, and something did move (a drop where the drag began, or nodes already
    /// gathered, move nothing, and say so).</summary>
    public bool Moved => Refused is null && !Unmoved;

    /// <summary>Whether nothing moved, though nothing was refused: <see cref="State"/> is the state given.</summary>
    public bool Unmoved { get; init; }

    /// <summary>After a gather (<see cref="Moves.Gather"/>): the nodes now side by side, in their order, those held and
    /// what had to come between them; what a drag then holds.</summary>
    public IReadOnlyList<NodeId> Gathered { get; init; } = [];

    /// <summary>Something to say although it moved: what was carried with it, or a carry that stopped short of where it
    /// was dropped.</summary>
    public string? Note { get; init; }

    /// <summary>The other nodes that moved with it: its run, where the whole run moved, and what was carried.</summary>
    public IReadOnlyList<NodeId> Carried { get; init; } = [];

    /// <summary>Whether it stopped short of where it was dropped: its <see cref="Note"/> is then a warning, not news.</summary>
    public bool Stopped { get; init; }

    /// <summary>What is asked before the move is made, or null where it changes nothing anyone uses: a splice that
    /// changes inputs, or a move that changes what a block's owner gives.</summary>
    public string? Question { get; init; }

    /// <summary>Whether it is a splice: its question is a splice's ("Splice"), remembered apart from a move's.</summary>
    public bool Spliced { get; init; }
}

/// <summary>A place to move a node to: in an owner's block, or among the top nodes (no owner), before the node at an
/// index there now (the count for the end).</summary>
public readonly record struct Slot(NodeId? Owner, string? Block, int Index);

/// <summary>
/// Moving nodes (F4 of docs/format-4.md). A plain move never changes what a node uses: inputs are references by id, and
/// a node can't sit above what it uses, so what it uses comes up with it and what uses it goes down with it, from the
/// real dependencies alone. Runs of nodes each working on the one before are a picture the list draws, and what the
/// maker sees as one thing moves as one thing: the app's plain move takes the whole run (<see cref="MoveMode.Run"/>),
/// carried as one node is, and still changes no reference. A splice changes inputs on purpose, as a delete followed by an add, and says which. No move leaves a reference a node
/// can't see; one that would is refused, saying why.
/// </summary>
public static class Moves
{
    private static Registry Registry => Registry.Default;

    /// <summary>Moves a node one place up (−1) or down (+1) in its block, as the mode says. Moving its run, the run goes
    /// as one past the nearest node it can: <paramref name="held"/> is the run as it was picked up (a drag's), else the
    /// run the node is in now.</summary>
    public static MoveOutcome Step(AppState s, NodeId id, int by, MoveMode mode, IReadOnlyList<NodeId>? held = null)
    {
        if (Commands.HeldTwice(s.Graph) is { } twice)
        {
            return new MoveOutcome(s, twice, []);
        }

        if (s.Graph.Find(id) is not { } place || by is not (-1 or 1))
        {
            return new MoveOutcome(s, "There's no such node to move.", []);
        }

        if (mode == MoveMode.Splice)
        {
            var to = place.Index + by;
            if (to < 0 || to >= place.Nodes.Count)
            {
                return new MoveOutcome(s, $"{Capital(Called(s.Graph, id))} is already {(by < 0 ? "first" : "last")} in its block.", []);
            }

            return To(s, id, to, mode);
        }

        held = Holding(s.Graph, id, mode, held);
        if (Span(place, held) is not (int from, int last))
        {
            return new MoveOutcome(s, $"{Who(s.Graph, id, held)} can't be moved as one.", []);
        }

        if (by < 0 ? from == 0 : last == place.Nodes.Count - 1)
        {
            var (are, its) = held.Count > 1 ? ("are", "their") : ("is", "its");
            return new MoveOutcome(s, $"{Who(s.Graph, id, held)} {are} already {(by < 0 ? "first" : "last")} in {its} block.", []);
        }

        var (moved, refused, carried) = CarryStep(s.Graph, place, from, last, by, held.Count > 1, mode == MoveMode.Run);
        return moved is null
            ? new MoveOutcome(s, $"{Who(s.Graph, id, held)} {refused}.", [])
            : Said(Finish(s, moved, id, "there", held), id, held, mode == MoveMode.Run || held.Count > 1 ? carried : [], s.Graph);
    }

    /// <summary>
    /// Moves a node to a place in its block, as a drag drops it: <paramref name="to"/> is the index it should end at.
    /// Carried, it steps until it reaches the place, carrying as it goes, and if it can't get all the way, it stops as
    /// near as it can and says why. Its run, moved, goes with it as one, the node held at the place. Spliced, it goes
    /// straight there.
    /// </summary>
    public static MoveOutcome To(AppState s, NodeId id, int to, MoveMode mode, IReadOnlyList<NodeId>? held = null)
    {
        if (Commands.HeldTwice(s.Graph) is { } twice)
        {
            return new MoveOutcome(s, twice, []);
        }

        if (s.Graph.Find(id) is not { } place)
        {
            return new MoveOutcome(s, "There's no such node to move.", []);
        }

        if (mode == MoveMode.Splice)
        {
            to = Math.Clamp(to, 0, place.Nodes.Count - 1);
            if (to == place.Index)
            {
                return new MoveOutcome(s, null, []);
            }

            // The node it ends before, among the others: where it goes once taken out.
            var others = place.Nodes.Where(n => n.Id != id).ToList();
            var owner = place.Owners.Count > 0 ? place.Owners[^1] : default;
            return Splice(s, id, place.Owners.Count > 0 ? owner.Owner.Id : null, place.Owners.Count > 0 ? owner.Block : null,
                to < others.Count ? others[to].Id : null, "there");
        }

        held = Holding(s.Graph, id, mode, held);
        if (Span(place, held) is not (int first, _))
        {
            return new MoveOutcome(s, $"{Who(s.Graph, id, held)} can't be moved as one.", []);
        }

        // The node held keeps its place in its run: the run as a whole must fit in the block.
        var within = place.Index - first;
        to = Math.Clamp(to, within, place.Nodes.Count - held.Count + within);
        if (to == place.Index)
        {
            return new MoveOutcome(s, null, []);
        }

        // Carried a step at a time towards the place, each step keeping the graph; one undo step for them all.
        var by = Math.Sign(to - place.Index);
        var graph = s.Graph;
        string? stopped = null;
        var carried = new List<NodeId>();
        while (graph.Find(id) is { } now && (by < 0 ? now.Index > to : now.Index < to))
        {
            if (Span(now, held) is not (int from, int last))
            {
                stopped = "couldn't be moved as one";
                break;
            }

            var (next, refused, with) = CarryStep(graph, now, from, last, by, held.Count > 1, mode == MoveMode.Run);
            if (next is null)
            {
                stopped = refused;
                break;
            }

            // Each step must take it a place nearer: one that doesn't (a fault, as a graph holding its id twice would make
            // it, Find answering with the copy that didn't move) would step for ever. Refused, saying so.
            if (next.Find(id) is not { } then || then.Index == now.Index)
            {
                return new MoveOutcome(s, $"{Who(s.Graph, id, held)} couldn't be carried there: a step of the move didn't move it. This is a fault in Swarf; please report it. ({Core.Values.FaultCodes.MoveStuck})", []);
            }

            carried.AddRange(with.Where(c => !carried.Contains(c)));
            graph = next;
        }

        if (ReferenceEquals(graph, s.Graph))
        {
            return new MoveOutcome(s, $"{Who(s.Graph, id, held)} {stopped ?? "can't be carried there"}.", []);
        }

        // Said of "it", the node moved: by its place, a note would number it where it stopped, not where the maker
        // took it from (the review of F4).
        var outcome = Said(Finish(s, graph, id, "there", held), id, held, mode == MoveMode.Run || held.Count > 1 ? carried : [], s.Graph);
        if (stopped is null || !outcome.Moved)
        {
            return outcome;
        }

        var stop = held.Count > 1 ? $"Carried as far as they could go: they {stopped}." : $"Carried as far as it could go: it {stopped}.";
        return outcome with { Note = outcome.Note is { } note ? $"{note} {stop}" : stop, Stopped = true };
    }

    /// <summary>
    /// A drag let go (the graph panel's pushing): the move from where it started to where the preview has the node, as
    /// one move with one account. Carried, the preview's graph is the move itself, checked again and its owners' changes
    /// found against the start; spliced, the splice is worked out from the start to the node's place in the preview, so
    /// the steps a drag passed through are never spliced one on another. A run held (<paramref name="held"/>, as it
    /// was picked up) is said as a step's is.
    /// </summary>
    public static MoveOutcome Dropped(AppState start, NodeId id, Graph preview, MoveMode mode, IReadOnlyList<NodeId>? held = null)
    {
        if ((Commands.HeldTwice(start.Graph) ?? Commands.HeldTwice(preview)) is { } twice)
        {
            return new MoveOutcome(start, twice, []);
        }

        if (preview.Find(id) is null)
        {
            return new MoveOutcome(start, "There's no such node to move.", []);
        }

        if (mode == MoveMode.Splice)
        {
            return Into(start, id, SlotOf(start.Graph, id, preview), mode);
        }

        // Let go where it began: nothing moved, and that is what is said.
        if (ReferenceEquals(preview, start.Graph) || Arrangement(preview) == Arrangement(start.Graph))
        {
            return new MoveOutcome(start, null, []) { Unmoved = true };
        }

        held = Holding(start.Graph, id, mode, held);
        return Said(Finish(start, preview, id, "there", held), id, held, mode == MoveMode.Run || held.Count > 1 ? CarriedBetween(start.Graph, preview, held) : [], start.Graph);
    }

    /// <summary>
    /// What came along with the nodes held, from one graph to the other (a drag's start and its drop), as the steps
    /// that made it would have said: the nodes they passed are those now on the other side of them; what came with them
    /// is what is now on the other side of a node they passed, or in another block, though they themselves didn't pass
    /// it. Each is named once, as a whole: not what is inside a node that came, or inside those held.
    /// </summary>
    private static List<NodeId> CarriedBetween(Graph before, Graph after, IReadOnlyList<NodeId> held)
    {
        var was = Places(before);
        var now = Places(after);
        var heldSet = held.ToHashSet();
        bool Inside(Graph graph, NodeId n, IReadOnlySet<NodeId> set) => graph.Find(n)?.Owners.Any(o => set.Contains(o.Owner.Id)) == true;
        bool Flipped(NodeId x, NodeId y) => was[x].Order < was[y].Order != now[x].Order < now[y].Order;

        var others = was.Keys.Where(n => now.ContainsKey(n) && !heldSet.Contains(n) && !Inside(before, n, heldSet)).ToList();
        var passed = others.Where(n => Flipped(n, held[0])).ToHashSet();
        var with = others.Where(n => !passed.Contains(n) && (was[n].Parent != now[n].Parent || passed.Any(p => Flipped(n, p)))).ToHashSet();
        var outer = new HashSet<NodeId>([.. with, .. heldSet]);
        return [.. with.Where(n => !Inside(after, n, outer)).OrderBy(n => now[n].Order)];

        // Each node's place in reading order, and the block it is in.
        static Dictionary<NodeId, (int Order, (NodeId?, string?, string?) Parent)> Places(Graph graph)
        {
            var places = new Dictionary<NodeId, (int, (NodeId?, string?, string?))>();
            foreach (var node in Tree.AllNodes(graph))
            {
                var place = graph.Find(node.Id)!;
                var parent = place.Owners.Count > 0 ? ((NodeId?)place.Owners[^1].Owner.Id, place.Owners[^1].Block, place.Function?.Id) : (null, null, place.Function?.Id);
                places[node.Id] = (places.Count, parent);
            }

            return places;
        }
    }

    /// <summary>Where a node is in a graph shaped as another but for where the node is (a drag's preview), as a slot in
    /// the other: the block it is in, before the node that follows it there (or at the block's end), passing over any of
    /// <paramref name="skip"/> (the rest of a run held with it, when it is to go alone).</summary>
    public static Slot SlotOf(Graph start, NodeId id, Graph at, IReadOnlyCollection<NodeId>? skip = null)
    {
        var place = at.Find(id)!;
        NodeId? owner = place.Owners.Count > 0 ? place.Owners[^1].Owner.Id : null;
        var block = place.Owners.Count > 0 ? place.Owners[^1].Block : null;
        IReadOnlyList<Node> there = owner is { } o ? start.Find(o)?.Node.Block(block!)?.Nodes ?? []
            : place.Function is { } f ? start.Function(f.Id)?.Body ?? [] : start.Nodes;
        var next = place.Nodes.Skip(place.Index + 1).FirstOrDefault(n => skip?.Contains(n.Id) != true)?.Id;
        var index = there.Count;
        for (var i = 0; i < there.Count; i++)
        {
            if (there[i].Id == next)
            {
                index = i;
                break;
            }
        }

        return new Slot(owner, block, index);
    }

    /// <summary>
    /// Several nodes held that aren't side by side, gathered round one of them (D2, "Several selected"): what a drag of a
    /// scattered selection starts from, so the rest of the drag moves them as one, as it moves a run. Those above the
    /// node move down to just above it, and those below it up to just below it, in their order; what uses one moving
    /// down, between it and the node, comes down with it, and what one moving up uses comes up with it, so no reference
    /// changes and none is left below what it uses. Refused, saying why, where that can't be done.
    /// </summary>
    public static MoveOutcome Gather(AppState s, NodeId id, IReadOnlyList<NodeId> held)
    {
        if (Commands.HeldTwice(s.Graph) is { } twice)
        {
            return new MoveOutcome(s, twice, []);
        }

        if (s.Graph.Find(id) is not { } place || !held.Contains(id) || held.Any(h => s.Graph.Find(h) is not { } p || !ReferenceEquals(p.Nodes, place.Nodes)))
        {
            return new MoveOutcome(s, "Those nodes can't be gathered: they aren't all in one block.", []);
        }

        if (Span(place, held) is not null)
        {
            return new MoveOutcome(s, null, []) { Unmoved = true, Gathered = held }; // side by side already
        }

        var nodes = place.Nodes;
        var index = nodes.Select((n, i) => (n.Id, i)).ToDictionary(e => e.Id, e => e.i);
        var dependencies = new Dependencies(s.Graph);
        // Which of the block's nodes each uses, a node counted with everything in its blocks (as CarryStep counts it).
        var positions = new Dictionary<NodeId, int>();
        for (var v = 0; v < nodes.Count; v++)
        {
            foreach (var inner in Subtree(nodes[v]))
            {
                positions.TryAdd(inner, v);
            }
        }

        var uses = new HashSet<int>[nodes.Count];
        var usedBy = new List<int>[nodes.Count];
        for (var u = 0; u < nodes.Count; u++)
        {
            usedBy[u] = [];
        }

        for (var u = 0; u < nodes.Count; u++)
        {
            uses[u] = [.. Subtree(nodes[u]).SelectMany(dependencies.Uses).Select(g => positions.TryGetValue(g, out var v) ? v : -1).Where(v => v >= 0 && v != u)];
            foreach (var v in uses[u])
            {
                usedBy[v].Add(u);
            }
        }

        var at = index[id];
        var heldAt = held.Select(h => index[h]).ToHashSet();
        var moving = new HashSet<int>(heldAt);
        // Down to the node: between the first above it and it, what uses something moving down moves down too.
        for (var v = heldAt.Min() + 1; v < at; v++)
        {
            if (!moving.Contains(v) && uses[v].Any(u => u < at && moving.Contains(u)))
            {
                moving.Add(v);
            }
        }

        // Up to it: between it and the last below it, what something moving up uses moves up too.
        for (var v = heldAt.Max() - 1; v > at; v--)
        {
            if (!moving.Contains(v) && usedBy[v].Any(u => u > at && moving.Contains(u)))
            {
                moving.Add(v);
            }
        }

        var order = Enumerable.Range(0, nodes.Count).Where(v => v < heldAt.Min() || (v < at && !moving.Contains(v)))
            .Concat(Enumerable.Range(0, nodes.Count).Where(moving.Contains))
            .Concat(Enumerable.Range(0, nodes.Count).Where(v => v > heldAt.Max() || (v > at && !moving.Contains(v))))
            .ToList();
        // What comes between them is carried with them, and held with them from now on: they are side by side with it.
        var gathered = moving.Order().Select(v => nodes[v].Id).ToList();
        var carried = moving.Where(v => !heldAt.Contains(v)).Order().Select(v => nodes[v].Id).ToList();
        if (order.SequenceEqual(Enumerable.Range(0, nodes.Count)))
        {
            // Nothing to move: what lies between them has to (it uses one above or is used by one below), so they are as
            // gathered as they can be, with it.
            return new MoveOutcome(s, null, []) { Unmoved = true, Gathered = gathered, Carried = carried };
        }

        var moved = References.Rewrite(s.Graph, s.Graph.Arrange(id, [.. order.Select(v => nodes[v].Id)])).Graph;
        var outcome = Finish(s, moved, id, "together", held);
        return outcome.Moved ? outcome with { Carried = carried, Gathered = gathered } : outcome;
    }

    // ----- Into and out of blocks, and to any place

    /// <summary>Moves a node into the last block of the node above it, at its end (Alt+Right). References to it, and
    /// its own, are written again to keep working (<see cref="References"/>): from outside a group it's reached as
    /// <c>group.node</c>, named if it wasn't; in a list, <c>list[3]</c>. Inside an if, a switch, a loop or a sketch there's
    /// no path to it, so a node outside using it is refused, saying why; spliced, what uses it is handed its base.</summary>
    public static MoveOutcome In(AppState s, NodeId id, MoveMode mode, IReadOnlyList<NodeId>? held = null)
    {
        if (Commands.HeldTwice(s.Graph) is { } twice)
        {
            return new MoveOutcome(s, twice, []);
        }

        // Its run moved, the block is the one above the run's head, not above the node held.
        var head = s.Graph.Find(id) is { } at && mode != MoveMode.Splice && Span(at, Holding(s.Graph, id, mode, held)) is (int first, _) ? first : (int?)null;
        if (s.Graph.Find(id) is not { } place || (head ?? place.Index) == 0 || place.Nodes[(head ?? place.Index) - 1] is not { Blocks.Count: > 0 } owner)
        {
            return new MoveOutcome(s, "There's no block just above it to move it into.", []);
        }

        var block = owner.Blocks[^1];
        return Place(s, id, new Slot(owner.Id, block.Name, block.Nodes.Count), mode, $"into {Called(s.Graph, owner.Id)}", held);
    }

    /// <summary>Moves a node out of its block, to just after the node holding it (Alt+Left), its references written
    /// again to keep working, as <see cref="In"/>. Carried, what uses it in the block comes out after it.</summary>
    public static MoveOutcome Out(AppState s, NodeId id, MoveMode mode, IReadOnlyList<NodeId>? held = null)
    {
        if (Commands.HeldTwice(s.Graph) is { } twice)
        {
            return new MoveOutcome(s, twice, []);
        }

        if (s.Graph.Find(id) is not { Owners.Count: > 0 } place)
        {
            return new MoveOutcome(s, $"{Capital(Called(s.Graph, id))} isn't in a block.", []);
        }

        var owner = place.Owners[^1].Owner.Id;
        var outer = s.Graph.Find(owner)!;
        var slot = outer.Owners.Count > 0
            ? new Slot(outer.Owners[^1].Owner.Id, outer.Owners[^1].Block, outer.Index + 1)
            : new Slot(null, null, outer.Index + 1);
        return Place(s, id, slot, mode, $"out of {Called(s.Graph, owner)}", held);
    }

    /// <summary>
    /// Moves a node to a place anywhere among the nodes it's with (the graph's, or a function's), as a drag drops it:
    /// into a block, out of one, or within its own (<see cref="To"/>). Carried (owner, 17 November 2026): moving up, it
    /// collects what it uses as it passes it; moving down, it pushes along what uses it. They all land together at the
    /// place, in their order, so into a group they all go in. Its run, moved, lands whole before the node at the slot.
    /// </summary>
    public static MoveOutcome Into(AppState s, NodeId id, Slot slot, MoveMode mode, IReadOnlyList<NodeId>? held = null)
    {
        if (Commands.HeldTwice(s.Graph) is { } twice)
        {
            return new MoveOutcome(s, twice, []);
        }

        if (s.Graph.Find(id) is not { } place)
        {
            return new MoveOutcome(s, "There's no such node to move.", []);
        }

        var owner = place.Owners.Count > 0 ? place.Owners[^1].Owner.Id : (NodeId?)null;
        var block = place.Owners.Count > 0 ? place.Owners[^1].Block : null;
        if (slot.Owner == owner && slot.Block == block)
        {
            if (mode == MoveMode.Splice)
            {
                return To(s, id, slot.Index > place.Index ? slot.Index - 1 : slot.Index, mode);
            }

            // Where the run's head lands, as the slot is among the nodes there now, the run among them; the node held
            // keeps its place in the run. A slot within the run is where it is already.
            held = Holding(s.Graph, id, mode, held);
            if (Span(place, held) is not (int from, int last))
            {
                return new MoveOutcome(s, $"{Who(s.Graph, id, held)} can't be moved as one.", []);
            }

            var head = slot.Index <= from ? slot.Index : slot.Index > last + 1 ? slot.Index - held.Count : from;
            return To(s, id, head + place.Index - from, mode, held);
        }

        return Place(s, id, slot, mode, slot.Owner is { } o ? $"into {Called(s.Graph, o)}" : "there", held);
    }

    /// <summary>Moves a node, and carrying, what goes with it, to a slot; references written again, then checked.</summary>
    private static MoveOutcome Place(AppState s, NodeId id, Slot slot, MoveMode mode, string where, IReadOnlyList<NodeId>? held = null)
    {
        var graph = s.Graph;
        var name = Capital(Called(graph, id));
        if (graph.Find(id) is not { } place)
        {
            return new MoveOutcome(s, "There's no such node to move.", []);
        }

        held = mode == MoveMode.Splice ? [id] : Holding(graph, id, mode, held);
        if (Span(place, held) is null)
        {
            return new MoveOutcome(s, $"{Who(graph, id, held)} can't be moved as one.", []);
        }

        var top = place.Function?.Body ?? graph.Nodes;
        IReadOnlyList<Node> there;
        if (slot.Owner is { } o)
        {
            if (graph.Find(o) is not { } at || at.Node.Block(slot.Block ?? "") is not { } b || (at.Function?.Id != place.Function?.Id))
            {
                return new MoveOutcome(s, "There's no such block to move it into.", []);
            }

            if (held.Any(h => o == h || References.Holds(graph, h, o)))
            {
                return new MoveOutcome(s, held.Count > 1 ? $"{name} and its run can't go inside their own nodes." : $"{name} can't go inside itself.", []);
            }

            there = b.Nodes;
        }
        else
        {
            there = top;
        }

        if (mode == MoveMode.Splice)
        {
            return Splice(s, id, slot.Owner, slot.Block, there.Skip(slot.Index).FirstOrDefault(n => n.Id != id)?.Id, where);
        }

        var moving = Carried(graph, top, held, slot, there);

        // A group's named nodes are what it holds: name what goes in, if anything uses it.
        if (slot.Owner is { } g && graph[g].Operation == Flow.Group)
        {
            var dependencies = new Dependencies(graph);
            foreach (var m in moving.Where(m => graph[m].Name is null && dependencies.UsedBy(m).Count > 0))
            {
                graph = graph.EnsureNamed(m, Registry.Find(graph[m].Operation)?.NameStem ?? "node");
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

        moved = Put(moved, nodes, slot.Owner, slot.Block, anchor, place.Function?.Id);
        var (rewritten, lost) = References.Rewrite(graph, moved);
        if (lost.Count > 0)
        {
            var (user, target) = lost[0];
            return new MoveOutcome(s, $"{name} can't move {where}: {Called(graph, user)} uses {Called(graph, target)}, {Lost(moved, user, target)}." +
                                      (target == id ? Hint(graph, id, moved) : ""), []);
        }

        return Said(Finish(s, rewritten, id, where, held), id, held, [.. moving.Where(m => !held.Contains(m))], s.Graph);
    }

    /// <summary>
    /// What a plain move says it moved, beside the move: where only the node held moved, nothing; what was carried with
    /// it ("Moved with it: size."); and where its whole run went, how many nodes moved and which, and how to move the node
    /// without its run, as it is or spliced (owner, 20 November 2026: the app says what an edit changed).
    /// </summary>
    private static MoveOutcome Said(MoveOutcome outcome, NodeId id, IReadOnlyList<NodeId> held, IReadOnlyList<NodeId> carried, Graph? before = null)
    {
        var run = held.Count > 1 ? held : [];
        var rest = carried.Where(c => !held.Contains(c)).ToList();
        List<NodeId> others = [.. run.Where(m => m != id), .. rest];
        if (!outcome.Moved || others.Count == 0)
        {
            return outcome;
        }

        // Read after the move, beside the list as it is now: a node with no name is numbered where it now is, and says so.
        var now = outcome.State.Graph;
        string Names(IReadOnlyList<NodeId> ids) => $"{string.Join(", ", ids.Take(5).Select(c => Called(now, c)))}{(ids.Count > 5 ? ", …" : "")}";
        var numbered = run.Take(5).Concat(rest.Take(5)).Any(c => now.Find(c)?.Node.Name is null) ? " (numbered where they are now)" : "";
        if (run.Count == 0)
        {
            return outcome with { Carried = others, Note = $"Moved with it: {Names(others)}{numbered}." };
        }

        var it = Called(now, id);
        if (before is not null && !IsRun(before, id, held))
        {
            // Several selected, moved together (D2, "Several selected"): said as them, with what came along.
            var together = rest.Count == 0
                ? $"Moved {run.Count} nodes together: {Names(run)}{numbered}."
                : $"Moved {run.Count + rest.Count} nodes: the {run.Count} held ({Names(run)}) and, with them, {Names(rest)}{numbered}.";
            return outcome with { Carried = others, Note = together };
        }

        var note = rest.Count == 0
            ? $"Moved {run.Count} nodes, the whole run {it} is in: {Names(run)}{numbered}."
            : $"Moved {run.Count + rest.Count} nodes: the run {it} is in ({Names(run)}) and, with it, {Names(rest)}{numbered}.";
        // How to move the one node without its run: said here, as this is when a maker finds the run came too. As it is
        // always; spliced where it can be. Written with Ctrl, which the app reads as Cmd on a Mac (Ui.Keys).
        note += $" To move {it} without its run: Ctrl+Shift with the arrows or as you drag moves it as it is{(CanSplice(now, id) ? "; Shift splices it" : "")}.";

        return outcome with { Carried = others, Note = note };
    }

    /// <summary>Whether a node has a base of its own to hand on and be given, so can be spliced.</summary>
    private static bool CanSplice(Graph graph, NodeId id) =>
        graph.Find(id) is { } place && Chains.BaseOf(graph, Registry, place.Node) is var (_, @base) && Chains.WithBase(graph, Registry, place.Node, @base) is not null;

    /// <summary>What a plain move holds: the nodes given, if still all there (the run as picked up; several selected,
    /// with their runs or, as they are, alone: D2, "Several selected"); else, moving its run, the run the node is in;
    /// else the node alone. A splice is always of the node alone.</summary>
    private static IReadOnlyList<NodeId> Holding(Graph graph, NodeId id, MoveMode mode, IReadOnlyList<NodeId>? held) =>
        mode == MoveMode.Splice ? [id]
        : held is { Count: > 0 } h && h.Contains(id) && h.All(n => graph.Find(n) is not null) ? h
        : mode == MoveMode.Run ? Run(graph, id)
        : [id];

    /// <summary>Whether what is held is the run the node is in, as messages name it ("the whole run eased is in"), rather
    /// than nodes selected together ("the 3 nodes held").</summary>
    private static bool IsRun(Graph graph, NodeId id, IReadOnlyList<NodeId> held) => held.Count > 1 && Run(graph, id).SequenceEqual(held);

    /// <summary>Where the nodes held are in their block, first to last, or null if they aren't side by side there in
    /// that order (as a run picked up stays, being moved as one).</summary>
    private static (int From, int Last)? Span(NodePlace place, IReadOnlyList<NodeId> held)
    {
        var from = -1;
        for (var i = 0; i < place.Nodes.Count; i++)
        {
            if (place.Nodes[i].Id == held[0])
            {
                from = i;
                break;
            }
        }

        if (from < 0 || from + held.Count > place.Nodes.Count)
        {
            return null;
        }

        for (var k = 0; k < held.Count; k++)
        {
            if (place.Nodes[from + k].Id != held[k])
            {
                return null;
            }
        }

        return (from, from + held.Count - 1);
    }

    /// <summary>The node held, as a refusal names it: with its run, where the run moves; the nodes, where several
    /// selected move together.</summary>
    private static string Who(Graph graph, NodeId id, IReadOnlyList<NodeId> held) =>
        held.Count <= 1 ? Capital(Called(graph, id))
        : IsRun(graph, id, held) ? $"{Capital(Called(graph, id))} and its run"
        : $"The {held.Count} nodes held ({string.Join(", ", held.Take(5).Select(h => Called(graph, h)))}{(held.Count > 5 ? ", …" : "")})";

    /// <summary>Nodes put in a block, or among the top nodes or a function's, just before a node there (or at the end).</summary>
    private static Graph Put(Graph graph, IReadOnlyList<Node> nodes, NodeId? owner, string? block, NodeId? before, string? function)
    {
        var index = before is { } a ? graph.Find(a)!.Index
            : owner is { } o ? graph[o].Block(block!)!.Nodes.Count
            : function is { } f ? graph.Function(f)!.Body.Count
            : graph.Nodes.Count;
        foreach (var node in nodes)
        {
            graph = owner is { } so ? graph.InsertInto(so, block!, index, node)
                : function is { } fn ? graph.InsertIntoFunction(fn, index, node)
                : graph.Insert(index, node);
            index++;
        }

        return graph;
    }

    /// <summary>
    /// What moves with a node carried to a slot, in reading order: the nodes held (the node, or its run); moving up,
    /// what they use among the nodes passed on the way; moving down, what uses them; and so on for what comes with them.
    /// A node passed is moved whole, with its blocks. Whether that keeps the graph is checked after
    /// (<see cref="Finish"/>), not assumed here.
    /// </summary>
    private static List<NodeId> Carried(Graph graph, IReadOnlyList<Node> top, IReadOnlyList<NodeId> held, Slot slot, IReadOnlyList<Node> there)
    {
        // Reading order: each node, then its blocks' nodes; and where each node's subtree ends.
        var order = new Dictionary<NodeId, int>();
        var last = new Dictionary<NodeId, int>();
        var owners = new Dictionary<NodeId, NodeId?>();
        void Walk(IReadOnlyList<Node> nodes, NodeId? owner)
        {
            foreach (var n in nodes)
            {
                order[n.Id] = order.Count;
                owners[n.Id] = owner;
                foreach (var b in n.Blocks)
                {
                    Walk(b.Nodes, n.Id);
                }

                last[n.Id] = order.Count - 1;
            }
        }

        Walk(top, null);
        var place = graph.Find(held[0])!;
        var (head, tail) = (held[0], held[^1]);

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

        var up = at < order[head];
        var low = up ? at : last[tail];
        var high = up ? order[head] : at;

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

        var moving = new HashSet<NodeId>(held);
        bool More()
        {
            foreach (var p in passed.Where(p => !moving.Contains(p)))
            {
                if (moving.Any(m => up ? UsesAny(m, p) : UsesAny(p, m)))
                {
                    moving.Add(p);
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

    /// <summary>
    /// A plain move finished, its references written again: refused if a node would use something it can't see, or use
    /// something different; else made, one undo step. What a block's owner gives can change (a branch's last node, a
    /// list's items, a group's shape), and that is asked first, naming each (F4: no move changes a result unsaid), and
    /// naming the run where a run moves (<paramref name="held"/>).
    /// </summary>
    private static MoveOutcome Finish(AppState s, Graph moved, NodeId id, string where, IReadOnlyList<NodeId>? held = null)
    {
        var name = Capital(Called(s.Graph, id));
        if (Invalid(moved, s.Graph) is { } bad)
        {
            return new MoveOutcome(s, $"{name} can't move {where}: {bad}.", []);
        }

        var changed = References.InputsChanged(s.Graph, moved);
        if (changed.Count > 0)
        {
            var who = string.Join(", ", changed.Take(3).Select(c => Called(s.Graph, c)));
            return new MoveOutcome(s, $"{name} can't move {where} without changing what {who} {(changed.Count == 1 ? "uses" : "use")}." + Hint(s.Graph, id, moved), []);
        }

        var owners = Owners(s.Graph, moved, Registry);
        var told = owners.Count > 0 ? new Told { Moved = id, Owners = owners } : null;
        var graph = Mentioned(Names.OnDemand(moved, Registry), told);
        var state = Commands.Edit(s, graph, id, told);
        return new MoveOutcome(state, null, [.. owners.Select(o => o.Owner).OfType<NodeId>()])
        {
            // A run moving is asked about as the run, how many nodes go and which, as the maker is answering for them all.
            Question = told is null ? null
                : $"Move {(held is { Count: > 1 } ? $"{held.Count} nodes, {(IsRun(s.Graph, id, held) ? $"the whole run {Called(graph, id)} is in" : "those held")} ({string.Join(", ", held.Take(5).Select(h => Called(graph, h)))}{(held.Count > 5 ? ", …" : "")})" : Called(graph, id))}? " +
                  $"{string.Join("; ", Telling.Will(graph, Registry, told, instead: false))}.",
        };
    }

    /// <summary>
    /// The graph with every node a move's question or account is about named, where it has no name, as a reference to
    /// it would name it (<see cref="Graph.EnsureNamed"/>): a place would number it where it is after the move, which a
    /// question, asked before, would get wrong, and which the list it was asked beside doesn't show (the review of F4).
    /// In the move's own undo step.
    /// </summary>
    private static Graph Mentioned(Graph graph, Told? told)
    {
        if (told is null)
        {
            return graph;
        }

        IEnumerable<NodeId> Targets(Argument? argument) => argument is null ? [] : Named([argument]);
        var ids = new List<NodeId>();
        ids.AddRange(told.Moved is { } m ? [m] : []);
        ids.AddRange(told.Inputs.SelectMany(c => (IEnumerable<NodeId>)[c.Node, .. Targets(c.Now), .. Targets(c.Was)]));
        ids.AddRange(told.Owners.SelectMany(o => new[] { o.Owner, o.Now }.OfType<NodeId>()));
        ids.AddRange(told.Unused);
        foreach (var id in ids.Distinct())
        {
            if (graph.Find(id) is { Node: { Name: null } node })
            {
                graph = graph.EnsureNamed(id, Commands.OperationOf(graph, Registry, node.Operation)?.NameStem ?? "node");
            }
        }

        return graph;
    }

    /// <summary>
    /// What to try where a plain move is refused for what uses the node: a splice, where it can be spliced; where it
    /// can't (it has no base: a Box, a Number), no gesture takes it into a block whose nodes can't be seen from where
    /// its users are, so what to do instead (the review of F4). The assistants' move says the same in their tools' words.
    /// </summary>
    /// <param name="graph">The graph before the move.</param>
    /// <param name="id">The node moved.</param>
    /// <param name="moved">The graph the move would have made.</param>
    private static string Hint(Graph graph, NodeId id, Graph moved) =>
        graph.Find(id) is { } place && Chains.BaseOf(graph, Registry, place.Node) is var (_, @base) && Chains.WithBase(graph, Registry, place.Node, @base) is not null
            ? " Hold Shift to splice it: what uses it is handed what it works on, and it works on what is before it there."
            : moved.Find(id) is { } now && now.Owners.Any(o => !References.Holds(graph, o.Owner.Id, id)) ? Instead : "";

    /// <summary>What to do instead, where a node with no base can't be moved into a block for what uses it.</summary>
    public const string Instead = " To have one inside, copy it and paste the copy there; or first change what uses it.";

    // ----- Carry, within a block: the node, or its run, past the nearest node it doesn't need (up) or that doesn't need
    // it (down).

    /// <summary>One step of a plain move within a block of the nodes held, side by side from <paramref name="from"/> to
    /// <paramref name="last"/> (the node, or its run): the graph after it and what was carried with them, or why it
    /// can't be made, said without naming them ("is as high as what it uses lets it go"), as its caller names them.
    /// Widened (the app's move, <see cref="MoveMode.Run"/>), the node passed is passed with the whole of its run, so no
    /// step leaves another run split (the review of #186); only where some of that run is what the nodes held need
    /// above them, or needs them below, is the one node passed, as a node alone would be.</summary>
    private static (Graph? Graph, string? Refused, IReadOnlyList<NodeId> Carried) CarryStep(Graph graph, NodePlace place, int from, int last, int by, bool run, bool widen)
    {
        var nodes = place.Nodes;

        // Where the run of the node at an index begins and ends in the block, as the rail joins it.
        (int Top, int End) Whole(int at)
        {
            var (top, end) = (at, at);
            while (top > 0 && Joined(graph, nodes, top))
            {
                top--;
            }

            while (end + 1 < nodes.Count && Joined(graph, nodes, end + 1))
            {
                end++;
            }

            return (top, end);
        }

        // Which of the block's nodes each uses, a node counted with everything in its blocks: from what each node in a
        // subtree uses, looked up to the subtree it is in, rather than every pair of subtrees compared (the square of the
        // block's size).
        var dependencies = new Dependencies(graph);
        var subtrees = nodes.Select(Subtree).ToList();
        var position = new Dictionary<NodeId, List<int>>();
        for (var v = 0; v < nodes.Count; v++)
        {
            foreach (var inner in subtrees[v])
            {
                (position.TryGetValue(inner, out var at) ? at : position[inner] = []).Add(v);
            }
        }

        var uses = new HashSet<int>[nodes.Count];
        var usedBy = new List<int>[nodes.Count];
        for (var u = 0; u < nodes.Count; u++)
        {
            (uses[u], usedBy[u]) = ([], []);
        }

        for (var u = 0; u < nodes.Count; u++)
        {
            foreach (var f in subtrees[u])
            {
                foreach (var g in dependencies.Uses(f))
                {
                    foreach (var v in position.GetValueOrDefault(g) ?? [])
                    {
                        if (u != v)
                        {
                            uses[u].Add(v);
                        }
                    }
                }
            }
        }

        // And the other way, each list in the block's order, as a walk down the block would find them.
        for (var v = 0; v < nodes.Count; v++)
        {
            foreach (var u in uses[v])
            {
                usedBy[u].Add(v);
            }
        }

        var mine = Enumerable.Range(from, last - from + 1).ToList();
        var order = Enumerable.Range(0, nodes.Count).ToList();
        IReadOnlyList<NodeId> carried;
        if (by < 0)
        {
            // Up: past the nearest node above that they don't need; what they need between comes too.
            var needed = Closure(mine, u => uses[u]);
            needed.ExceptWith(mine);
            var past = Enumerable.Range(0, from).Reverse().FirstOrDefault(u => !needed.Contains(u), -1);
            if (past < 0)
            {
                return (null, run ? "are as high as what they use lets them go" : "is as high as what it uses lets it go", []);
            }

            // The whole of the run in the way, where none of it is needed: passing one node of it would split it.
            var (top, end) = widen ? Whole(past) : (past, past);
            if (end != past || Enumerable.Range(top, end - top + 1).Any(needed.Contains))
            {
                (top, end) = (past, past);
            }

            carried = [.. Enumerable.Range(past + 1, from - past - 1).Select(i => nodes[i].Id)];
            order.RemoveRange(top, end - top + 1);
            order.InsertRange(last - (end - top), Enumerable.Range(top, end - top + 1));
        }
        else
        {
            // Down: past the nearest node below that doesn't need them; what needs them between comes too.
            var needing = Closure(mine, u => usedBy[u]);
            needing.ExceptWith(mine);
            var past = Enumerable.Range(last + 1, nodes.Count - last - 1).FirstOrDefault(u => !needing.Contains(u), -1);
            if (past < 0)
            {
                return (null, run ? "are as low as what uses them lets them go" : "is as low as what uses it lets it go", []);
            }

            // As going up: the whole run in the way, where none of it needs what moves.
            var (top, end) = widen ? Whole(past) : (past, past);
            if (top != past || Enumerable.Range(top, end - top + 1).Any(needing.Contains))
            {
                (top, end) = (past, past);
            }

            carried = [.. Enumerable.Range(last + 1, past - last - 1).Select(i => nodes[i].Id)];
            order.RemoveRange(top, end - top + 1);
            order.InsertRange(from, Enumerable.Range(top, end - top + 1));
        }

        var moved = References.Rewrite(graph, graph.Arrange(place.Node.Id, [.. order.Select(i => nodes[i].Id)])).Graph;
        if (References.InputsChanged(graph, moved).Count > 0 || Invalid(moved) is not null)
        {
            // Can't happen by the rules above; if it does, say so rather than change the graph.
            return (null, run ? "couldn't be carried without changing what a node uses, so they weren't moved" : "couldn't be carried without changing what a node uses, so it wasn't moved", []);
        }

        return (moved, null, carried);
    }

    // ----- Splice: out as a delete would take it, in as an add would put it

    /// <summary>
    /// Splices a node (Shift; F4 of docs/format-4.md, worked case 10): it is taken out of its chain as a delete takes a
    /// node out (<see cref="Deleting.Plan"/>: its users are handed its base, or left missing where that doesn't fit), and
    /// put in before <paramref name="before"/> (or at the end of the block) as an add puts a node in: its base becomes
    /// what is before its new place (<see cref="Chains.Lead"/>'s rule 1, or for a Join, a Cut or an Intersect
    /// <see cref="Chains.Target"/>'s rule 2), and it takes that node's place for everything below
    /// (<see cref="Chains.TakePlace"/>, rule 3). Only a node with a base can be spliced, and only one whose base is its
    /// own to say: a fillet's base is the shape its edges are selected of (D4), the one reference there is to change,
    /// and where those edges are a named selection (an Edges node, which other nodes may use too) that shape is the
    /// Edges node's, so the fillet isn't spliced. Everything a splice changes is in the state's
    /// <see cref="AppState.Told"/>, and asked first (<see cref="MoveOutcome.Question"/>).
    /// </summary>
    public static MoveOutcome Splice(AppState s, NodeId id, NodeId? owner, string? block, NodeId? before, string where)
    {
        if (Commands.HeldTwice(s.Graph) is { } twice)
        {
            return new MoveOutcome(s, twice, []);
        }

        var graph = s.Graph;
        if (graph.Find(id) is not { } place)
        {
            return new MoveOutcome(s, "There's no such node to move.", []);
        }

        var name = Capital(Called(graph, id));
        var operation = Commands.OperationOf(graph, Registry, place.Node.Operation);
        // Into a block it isn't in, a plain move is refused too where anything uses it: say what to do instead.
        string Otherwise() =>
            owner is { } inside && !References.Holds(graph, inside, id) && new Dependencies(graph).UsedBy(id).Count > 0 ? Instead : " Move it without Shift.";
        if (operation is null || Chains.BaseOf(graph, Registry, place.Node) is not var (parameter, _))
        {
            return new MoveOutcome(s, $"{name} can't be spliced: it doesn't carry on a shape it works on, so there is nothing to hand on." + Otherwise(), []);
        }

        // Its base held apart until it is put in, as what it was can't always be reached from there, and is replaced in
        // any case. The base is one reference (D4): the base input itself, or its selector's shape. A named selection's
        // shape is its own node's to say, and may be shared, so a node working on one has no base of its own to change.
        if (Chains.WithBase(graph, Registry, place.Node, Held.Instance) is not { } held)
        {
            var selection = place.Node.Arguments.GetValueOrDefault(parameter.Name) is { } selected && References.Resolve(graph, selected) is { } named
                ? Called(graph, named.Target)
                : "a selection node";
            // Said so a newcomer can follow it in one reading: where its edges come from, who says which solid, and the
            // two things that can be done instead.
            var what = parameter.DisplayName.ToLowerInvariant();
            return new MoveOutcome(s, $"{name} can't be spliced: its {what} come from {selection}, and {selection} says which solid they are of. " +
                                      $"To work on another solid, change {selection}'s Of." + Otherwise(), []);
        }

        if (owner is { } o && (o == id || References.Holds(graph, id, o)))
        {
            return new MoveOutcome(s, $"{name} can't go inside itself.", []);
        }

        // Out, as a delete would take it: its users handed its base.
        var plan = Deleting.Plan(graph, Registry, id, moving: true)!;
        var put = Put(plan.After, [held], owner, block, before, place.Function?.Id);
        var (moved, lost) = References.Rewrite(graph, put);
        if (lost.Count > 0)
        {
            var (user, target) = lost[0];
            return new MoveOutcome(s, $"{name} can't be spliced {where}: {Called(graph, user)} uses {Called(graph, target)}, {Lost(put, user, target)}.", []);
        }

        // In, as an add would put it: its base what is before its new place.
        var at = moved.Find(id)!;
        var spot = Spot.Above(at);
        var given = Commands.Swappable(operation) is var (tool, _) && at.Node.Arguments.GetValueOrDefault(tool) is { } toolArgument
            ? Chains.Target(moved, Registry, parameter, toolArgument, spot)
            : Chains.Above(moved, Registry, spot).FirstOrDefault(c => Chains.CarriesOn(operation, parameter, c.Gives))?.Reference;
        if (given is null)
        {
            var takes = Chain.IsSelection(parameter.Kind) ? $"a solid for its {parameter.DisplayName.ToLowerInvariant()} to be of" : $"what its {parameter.DisplayName.ToLowerInvariant()} takes";
            return new MoveOutcome(s, $"{name} can't be spliced {where}: nothing above it there gives {takes}.", []);
        }

        // Its base, the one input a splice changes: what was held is given what is before it now.
        var node = Chains.WithBase(moved, Registry, at.Node, given)!;
        var own = new List<InputChange> { new(id, parameter.Name, place.Node.Arguments[parameter.Name], node.Arguments[parameter.Name]) };

        var (placed, below) = Chains.TakePlace(moved.Replace(node), Registry, id);
        if (Invalid(placed, s.Graph) is { } bad)
        {
            return new MoveOutcome(s, $"{name} can't be spliced {where}: {bad}.", []);
        }

        // One account: an input handed on and then given the node again is no change at all.
        var changes = new List<InputChange>(own);
        Merge(changes, plan.Told.Changes);
        Merge(changes, below);
        // Written alike isn't always meaning alike: from inside an if or a loop, the owner's name means what its block
        // works on, so a base written the same that now means something else is a change, and said.
        var meaning = References.InputsChanged(graph, placed).ToHashSet();
        changes.RemoveAll(c => Equals(c.Was, c.Now) && !meaning.Contains(c.Node));
        var told = new Told
        {
            Moved = id, Changes = changes, Missing = plan.Told.Missing, Owners = Owners(graph, placed, Registry),
            Unused = [.. plan.Told.Unused, .. below.Count == 0 && Deleting.Unused(placed, Registry, id) ? [id] : Array.Empty<NodeId>()],
        };
        if (!told.Any)
        {
            told = null;
        }
        else
        {
            placed = Mentioned(placed, told);
        }

        var graphAfter = Names.OnDemand(placed, Registry);
        var state = Commands.Edit(s, graphAfter, id, told);
        var asks = told is not null && (told.Inputs.Any() || told.Owners.Count > 0);
        return new MoveOutcome(state, null, told is null ? [] : [.. told.Marked, .. told.Owners.Select(w => w.Owner).OfType<NodeId>()])
        {
            Spliced = true,
            Question = asks ? $"Splice {Called(graphAfter, id)}? {string.Join("; ", Telling.Will(graphAfter, Registry, told!, instead: false))}." : null,
        };

        // A change made earlier to the same input is one change: from what it was first to what it is last.
        static void Merge(List<InputChange> into, IEnumerable<InputChange> more)
        {
            foreach (var change in more)
            {
                var k = into.FindIndex(c => c.Node == change.Node && c.Parameter == change.Parameter);
                if (k < 0)
                {
                    into.Add(change);
                }
                else
                {
                    into[k] = into[k] with { Now = change.Now };
                }
            }
        }
    }

    /// <summary>A spliced node's base while it is being put in: never in a graph a move returns.</summary>
    private sealed record Held : Argument
    {
        public static Held Instance { get; } = new();
    }

    // ----- What a block's owner gives

    /// <summary>
    /// What blocks' owners give differently after a move (F4 of docs/format-4.md): an if's branch, a switch's case, a
    /// loop's body or condition, or a function, whose last node is its result; a group, whose last shape is its shape; a
    /// list, whose items are its value, in number and in order. A sketch is solved as one, whatever its order.
    /// </summary>
    public static IReadOnlyList<OwnerChange> Owners(Graph before, Graph after, Registry registry)
    {
        var changes = new List<OwnerChange>();
        foreach (var node in Tree.AllNodes(after).Where(n => n.Blocks.Count > 0 && n.Operation is not (Flow.Sketch or Flow.Assembly)))
        {
            if (before.Find(node.Id)?.Node is not { } was)
            {
                continue;
            }

            if (node.Operation == Flow.List)
            {
                var (items, old) = (node.Block("items")?.Nodes ?? [], was.Block("items")?.Nodes ?? []);
                if (!items.Select(n => n.Id).SequenceEqual(old.Select(n => n.Id)))
                {
                    changes.Add(new OwnerChange(node.Id, null, "items", OwnerGives.Items, null, items.Count, Reordered: items.Count == old.Count));
                }
            }
            else if (node.Operation == Flow.Group)
            {
                var shape = Flow.ShapeOf(node, registry.Find)?.Id;
                if (shape != Flow.ShapeOf(was, registry.Find)?.Id)
                {
                    changes.Add(new OwnerChange(node.Id, null, "nodes", OwnerGives.Shape, shape));
                }
            }
            else if (Flow.TakesFrom(node.Operation))
            {
                foreach (var block in node.Blocks)
                {
                    var last = block.Nodes.Count > 0 ? block.Nodes[^1].Id : (NodeId?)null;
                    var old = was.Block(block.Name) is { Nodes.Count: > 0 } b ? b.Nodes[^1].Id : (NodeId?)null;
                    if (last != old)
                    {
                        var gives = node.Operation is Flow.While or Flow.Until && block.Name == "condition" ? OwnerGives.Condition : OwnerGives.Result;
                        changes.Add(new OwnerChange(node.Id, null, block.Name, gives, last));
                    }
                }
            }
        }

        foreach (var function in after.Functions)
        {
            var last = function.Body.Count > 0 ? function.Body[^1].Id : (NodeId?)null;
            if (before.Function(function.Id) is { } was && last != (was.Body.Count > 0 ? was.Body[^1].Id : null))
            {
                changes.Add(new OwnerChange(null, function.Id, "", OwnerGives.Result, last));
            }
        }

        return changes;
    }

    // ----- The graph's checks

    /// <summary>The nodes whose uses differ between two graphs: their inputs, or what makes their result.</summary>
    public static IReadOnlyList<NodeId> Changed(Graph from, Graph to) => References.Changed(from, to);

    /// <summary>
    /// What is in a block it can't go in, if anything: a sketch's own nodes anywhere else, or anything else in a sketch
    /// (<see cref="SketchProblem"/>); a part, a frame or a joint outside an assembly, or anything but those and numbers in one
    /// (<see cref="Flow.Misplaced"/>).
    /// </summary>
    public static string? BlockProblem(Graph graph, Registry registry, Graph? names = null)
    {
        if (SketchProblem(graph, names) is { } sketch)
        {
            return sketch;
        }

        foreach (var node in Tree.AllNodes(graph).Where(n => n.Operation is Flow.Part or Flow.JointFrame or Flow.Joint or Flow.Assembly))
        {
            if (node.Operation != Flow.Assembly && (graph.Find(node.Id)!.Owners is not [.., var (owner, _)] || owner.Operation != Flow.Assembly))
            {
                return $"{Called(names ?? graph, node.Id)} is {node.Operation switch { Flow.Part => "a part of an assembly", Flow.Joint => "a joint between parts of an assembly", _ => "a joint's frame on a part of an assembly" }}, and can't be anywhere else";
            }

            foreach (var inner in node.Operation == Flow.Assembly ? node.Blocks.SelectMany(b => b.Nodes) : [])
            {
                if (Commands.OperationOf(graph, registry, inner.Operation) is { } op && Flow.Misplaced(op, Flow.Assembly) is not null)
                {
                    return $"only parts, their joints and frames, and numbers go in an assembly, not {Called(names ?? graph, inner.Id)}";
                }
            }
        }

        return null;
    }

    /// <summary>
    /// What's out of place in a sketch, if anything (docs/sketch-nodes.md): its geometry, constraints and dimensions stay in
    /// it, and nothing else goes there but Number nodes. So no move takes a line out of its sketch, or a
    /// box into one.
    /// </summary>
    public static string? SketchProblem(Graph graph, Graph? names = null)
    {
        names ??= graph;
        foreach (var node in Tree.AllNodes(graph))
        {
            var place = graph.Find(node.Id)!;
            var inSketch = place.Owners.Count > 0 && place.Owners[^1].Owner.Operation == Flow.Sketch;
            if (Core.Sketching.SketchNodes.InSketchOnly(node.Operation) && !inSketch)
            {
                return $"{Called(names, node.Id)} is part of a sketch, and can't be anywhere else";
            }

            if (inSketch && !Core.Sketching.SketchNodes.Allowed(node.Operation))
            {
                return $"only a sketch's own geometry, constraints and dimensions, and Number nodes, go in a sketch, not {Called(names, node.Id)}";
            }
        }

        return null;
    }

    /// <summary>Why a graph is invalid (a reference to a node it can't see, such as one below it, or a loop's variable
    /// outside that loop), or null.</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="names">The graph its nodes are called from, where they have no name: the graph before a move, so a
    /// refusal numbers every node where the maker sees it, not where the move would have put it.</param>
    public static string? Invalid(Graph graph, Graph? names = null)
    {
        names ??= graph;
        if (BlockProblem(graph, Registry.Default, names) is { } misplaced)
        {
            return misplaced;
        }

        // What each node can see, asked of one Sight: a list of it made for every node cost the square of a block's size.
        var sight = new Tree.Sight(graph);
        foreach (var node in Tree.AllNodes(graph))
        {
            foreach (var target in Named(node.Arguments.Values))
            {
                if (!sight.Sees(node.Id, target, owners: true) && graph.Find(target) is not null)
                {
                    return $"{Called(names, node.Id)} uses {Called(names, target)}, which would be {(Below(graph, node.Id, target) ? "below it" : "out of its sight")}";
                }
            }

            foreach (var loop in Variables(node.Arguments.Values))
            {
                if (!References.Holds(graph, loop, node.Id) && graph.Find(loop) is not null)
                {
                    return $"{Called(names, node.Id)} uses the count of {Called(names, loop)}, and would be outside it";
                }
            }
        }

        return null;
    }

    // Why a reference a move would leave couldn't be written: what it names would be below it, or out of its sight
    // (inside an if, a loop or a sketch it isn't in).
    private static string Lost(Graph graph, NodeId user, NodeId target) =>
        Below(graph, user, target) ? "which would be below it" : "and couldn't reach it there";

    // Whether a node comes after another in reading order (in the same graph or function).
    private static bool Below(Graph graph, NodeId from, NodeId target)
    {
        var order = Tree.AllNodes(graph).Select(n => n.Id).ToList();
        return order.IndexOf(target) > order.IndexOf(from);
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
                case Call or Selector or ArgumentList:
                    foreach (var n in Named(Nested.In(a))) // a call's own arguments, a selector's shape
                    {
                        yield return n;
                    }

                    break;
            }
        }
    }

    private static IEnumerable<NodeId> Variables(IEnumerable<Argument> arguments)
    {
        foreach (var a in arguments)
        {
            switch (a)
            {
                case LoopVariable v:
                    yield return v.Loop;
                    break;
                case Call or Selector or ArgumentList:
                    foreach (var n in Variables(Nested.In(a)))
                    {
                        yield return n;
                    }

                    break;
            }
        }
    }

    /// <summary>The run of nodes a node is in, each working on the one before (just the node, if none), in order: what
    /// the list joins by its rail, and what the app's plain move takes whole (owner, 20 November 2026). It is read from
    /// the references within the node's block and never crosses the block's edge: a block's first node working on what
    /// the block starts from is anchored there, but the node holding the block isn't in its run. A node that doesn't
    /// work on the one before ends it: a Number between two steps, or a second node working on the same one as the
    /// first. An Edges node selecting of the step before, and a Fillet of its edges after it, carry it on, as the rail
    /// joins them.
    /// </summary>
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
    /// Several siblings with the whole run each is in (D2, "Several selected": the plain move of a selection takes each
    /// one's run, as it takes one node's), in their block's order, each once. The block's runs are found once, in one pass
    /// down it, never once per node.
    /// </summary>
    public static IReadOnlyList<NodeId> WithRuns(Graph graph, IReadOnlyList<NodeId> ids)
    {
        if (ids.Count == 0 || graph.Find(ids[0]) is not { } place)
        {
            return ids;
        }

        var nodes = place.Nodes;
        var chosen = ids.ToHashSet();
        var taken = new List<NodeId>();
        for (var from = 0; from < nodes.Count;)
        {
            var to = from;
            while (to + 1 < nodes.Count && Joined(graph, nodes, to + 1))
            {
                to++;
            }

            var run = Enumerable.Range(from, to - from + 1).Select(i => nodes[i].Id).ToList();
            if (run.Any(chosen.Contains))
            {
                taken.AddRange(run);
            }

            from = to + 1;
        }

        return taken;
    }

    // Where every node is, as one text: each id, its blocks' nodes inside brackets, and each function's body; a move
    // changes it, an edit of an input doesn't.
    private static string Arrangement(Graph graph)
    {
        var text = new System.Text.StringBuilder();
        void Walk(IEnumerable<Node> nodes)
        {
            foreach (var node in nodes)
            {
                text.Append(node.Id).Append(' ');
                foreach (var block in node.Blocks)
                {
                    text.Append('[').Append(block.Name).Append(':');
                    Walk(block.Nodes);
                    text.Append(']');
                }
            }
        }

        Walk(graph.Nodes);
        foreach (var function in graph.Functions)
        {
            text.Append('{').Append(function.Id).Append(':');
            Walk(function.Body);
            text.Append('}');
        }

        return text.ToString();
    }

    /// <summary>Whether nodes are side by side in their block, in the order given, so that they can be moved as one.</summary>
    public static bool SideBySide(Graph graph, IReadOnlyList<NodeId> held) =>
        held.Count > 0 && graph.Find(held[0]) is { } place && Span(place, held) is not null;

    /// <summary>
    /// Whether the node at a place in a block works on the node before it (<see cref="Tree.Joined"/>): the one before
    /// it in the block, or, for the block's first node, what the block starts from (<see cref="Tree.Before"/>). Such
    /// nodes make a run, which the list joins by its rail.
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

    private static HashSet<int> Closure(IEnumerable<int> starts, Func<int, IEnumerable<int>> next)
    {
        var seen = new HashSet<int>();
        var todo = new Stack<int>(starts.SelectMany(next));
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
