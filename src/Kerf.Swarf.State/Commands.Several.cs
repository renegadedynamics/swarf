using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.State;

/// <summary>
/// The commands on several selected nodes at once (D2 of docs/format-4.md, "Several selected"; C15): delete, suppress,
/// duplicate, and paste after them, each one edit and one undo step, each refusing or saying what it didn't do rather
/// than doing part in silence. With one node given, each is exactly the one node's command.
/// </summary>
public static partial class Commands
{
    /// <summary>Where a new node or a paste goes: after the selected node, or with several selected after the last of
    /// them in their block; null with nothing selected.</summary>
    private static NodePlace? Below(AppState s) =>
        s.Selection.Several ? s.SelectedInOrder is [.., var last] ? s.Graph.Find(last) : null
        : s.SelectedNode is { } selected ? s.Graph.Find(selected.Id) : null;

    /// <summary>
    /// Deletes several nodes at once (D2, "Several selected"): one plan for the whole set (<see cref="Deleting.Plan(Graph, Registry, IReadOnlyList{NodeId}, bool)"/>),
    /// so a node whose base is being deleted too hands on what that one hands on, never something deleted. One undo step;
    /// the node after the last of them is selected (or before the first, or their block's owner), as after one. One node
    /// given is <see cref="DeleteNode"/>.
    /// </summary>
    public static AppState Delete(AppState s, IReadOnlyList<NodeId> ids, Registry? registry = null)
    {
        registry ??= Registry.Default;
        if (ids.Count == 1)
        {
            return DeleteNode(s, ids[0], registry);
        }

        if (Siblings(s, ids, "deleted") is { } refused)
        {
            return refused;
        }

        if (Deleting.Plan(s.Graph, registry, ids) is not { } plan || s.Graph.Find(plan.Node!.Value) is not { } place)
        {
            return s;
        }

        // The next node in their block that isn't going, after the last of them; else the one before the first; else the
        // block's owner.
        var going = ids.ToHashSet();
        var at = place.Nodes.Select((n, i) => (n.Id, i)).Where(e => going.Contains(e.Id)).Select(e => e.i).ToList();
        NodeId? next = place.Nodes.Skip(at.Max() + 1).FirstOrDefault(n => !going.Contains(n.Id))?.Id
            ?? place.Nodes.Take(at.Min()).LastOrDefault(n => !going.Contains(n.Id))?.Id
            ?? (place.Owners.Count > 0 ? place.Owners[^1].Owner.Id : null);
        return Edit(s, Names.OnDemand(plan.After, registry), next, plan.Told.Any ? plan.Told : null) with { Selected = next };
    }

    /// <summary>
    /// Suppresses several nodes, or switches them back on, at once (D2, "Suppress" and "Several selected"): one undo step.
    /// <paramref name="suppressed"/> null is the key's toggle on a mixed selection: if any is on, all are suppressed;
    /// else all are switched back on. Where none can be (a sketch's own geometry), refused, saying why; where all are
    /// so already, said. One node given is <see cref="Suppress(AppState, NodeId, bool)"/>.
    /// </summary>
    public static AppState Suppress(AppState s, IReadOnlyList<NodeId> ids, bool? suppressed = null)
    {
        if (ids.Count == 0)
        {
            return s;
        }

        if (ids.Count == 1)
        {
            return s.Graph.Find(ids[0]) is { } one ? Suppress(s, ids[0], suppressed ?? !one.Node.Suppressed) : s with { Refusal = HandingOn.WhyNot(s.Graph, ids[0]) };
        }

        if (Siblings(s, ids, "suppressed") is { } refused)
        {
            return refused;
        }

        var cannot = ids.Where(i => HandingOn.WhyNot(s.Graph, i) is not null).ToList();
        if (cannot.Count > 0)
        {
            // Nothing done rather than part: the maker chose them together.
            var names = string.Join(", ", cannot.Take(3).Select(i => s.Graph.Find(i) is null ? "a node no longer in the graph" : Telling.Name(s.Graph, i)));
            return s with
            {
                Refusal = $"Nothing was suppressed: {(cannot.Count == 1 ? $"{names} can't be" : $"{cannot.Count} of the {ids.Count} nodes can't be ({names}{(cannot.Count > 3 ? ", …" : "")})")}. " +
                          HandingOn.WhyNot(s.Graph, cannot[0]),
            };
        }

        var on = suppressed ?? ids.Any(i => !s.Graph[i].Suppressed);
        var change = ids.Where(i => s.Graph[i].Suppressed != on).ToList();
        if (change.Count == 0)
        {
            return s with { Refusal = $"All {ids.Count} nodes are already {(on ? "suppressed" : "on")}." };
        }

        return Edit(s, s.Graph.ReplaceAll([.. change.Select(id => s.Graph[id] with { Suppressed = on })]));
    }

    /// <summary>
    /// Duplicates several nodes at once (D2, "Duplicate" and "Several selected"): their copies together, in their order,
    /// directly below the last of them, selected. Whatever referred to a node among them refers, in the copies, to that
    /// node's copy (so a copy of a plate and its fillet is a plate and a fillet of it); whatever referred outside still
    /// does. Names take their next free numbers, as one copy's does. One undo step. Siblings only; one node given is
    /// <see cref="Duplicate(AppState, Registry, NodeId)"/>.
    /// </summary>
    public static AppState Duplicate(AppState s, Registry registry, IReadOnlyList<NodeId> ids)
    {
        if (ids.Count == 1)
        {
            return Duplicate(s, registry, ids[0]);
        }

        if (ids.Count == 0 || ids.Any(i => s.Graph.Find(i) is null))
        {
            return s;
        }

        if (ids.Select(i => Selecting.LevelOf(s.Graph, i)).Distinct().Count() > 1)
        {
            return s with { Refusal = "Those nodes can't be duplicated together: they aren't side by side in one block." };
        }

        var place = s.Graph.Find(ids[0])!;
        var set = ids.ToHashSet();
        var originals = place.Nodes.Where(n => set.Contains(n.Id)).ToList();
        var last = originals[^1].Id;
        var taken = s.Graph.NameNeighbours(last).Select(n => n.Name).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (copies, copiedIds) = CopiesOf(originals, new FreeNames(taken).Next, taken);
        var graph = s.Graph.InsertAllAfter(last, copies);
        if (place.Owners.Count > 0 && place.Owners[^1].Owner.Operation == Flow.List)
        {
            graph = References.Rewrite(s.Graph, graph).Graph; // the items after them are further down
            graph = KeptAsCopies(graph, registry, originals.ToDictionary(o => copiedIds[o.Id], o => o.Id));
        }

        (graph, var unheld) = Unheld(graph, registry, copies);
        var (settled, told) = SettledCopies(graph, registry, copies);
        told = unheld is null ? told : (told ?? new Told { Copy = true }) with { Said = unheld };
        return Selected(Edit(s, Names.OnDemand(settled, registry), copies[^1].Id, told), copies);
    }

    /// <summary>
    /// The next free number for each of many names (<see cref="NextFree"/>'s, exactly), without counting up from each
    /// name's own number every time: where a document has plate1 to plate1600, a copy of each would count past them all,
    /// the square of their number. A run of numbers found taken is jumped over the next time (a skip, shortened as it is
    /// walked), so many copies named together cost what their names do.
    /// </summary>
    private sealed class FreeNames(HashSet<string> taken)
    {
        private readonly Dictionary<string, Dictionary<int, int>> _skips = new(StringComparer.OrdinalIgnoreCase);

        public string Next(string name)
        {
            var digits = name.Length;
            while (digits > 0 && char.IsAsciiDigit(name[digits - 1]))
            {
                digits--;
            }

            var stem = digits == 0 ? name : name[..digits];
            var n = digits < name.Length && digits > 0 && int.TryParse(name[digits..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number + 1 : 2;
            var skips = _skips.TryGetValue(stem, out var s) ? s : _skips[stem] = [];
            var walked = new List<int>();
            while (taken.Contains($"{stem}{n.ToString(System.Globalization.CultureInfo.InvariantCulture)}"))
            {
                walked.Add(n);
                n = skips.TryGetValue(n, out var on) ? on : n + 1;
            }

            // Everything walked is taken, up to n, which is about to be: next time, straight past it.
            foreach (var k in walked)
            {
                skips[k] = n + 1;
            }

            skips[n] = n + 1;
            var free = $"{stem}{n.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
            taken.Add(free);
            return free;
        }
    }

    /// <summary>
    /// The refusal of a command on several nodes that aren't siblings (one block, all at the top, or one function's body,
    /// as they are selected): what each command does with several is defined on neighbours, so the command itself refuses,
    /// saying why, whoever calls it. Null where they are siblings, or one isn't in the graph (each command says that its
    /// own way).
    /// </summary>
    private static AppState? Siblings(AppState s, IReadOnlyList<NodeId> ids, string done)
    {
        var levels = ids.Select(i => Selecting.LevelOf(s.Graph, i)).ToList();
        return levels.Any(l => l is null) || levels.Distinct().Count() <= 1 ? null
            : s with { Refusal = $"Nothing was {done}: those nodes aren't side by side in one block (or all at the top), and several are {done} together only as siblings, as they are selected." };
    }

    /// <summary>Several nodes' copies, with their blocks, as <see cref="CopyOf"/> makes one's, made together: whatever
    /// referred to a node among them refers to its copy.</summary>
    private static (List<Node> Copies, IReadOnlyDictionary<NodeId, NodeId> Ids) CopiesOf(IReadOnlyList<Node> originals, Func<string, string> rename, HashSet<string> taken)
    {
        if (originals.Count == 1)
        {
            var (one, map) = CopyOf(originals[0], rename, taken);
            return ([one], map);
        }

        var ids = new Dictionary<NodeId, NodeId>();
        foreach (var inner in originals.SelectMany(Deleting.Inside))
        {
            ids.TryAdd(inner, NodeId.New());
        }

        var copies = originals.Select(o => Copied(o, ids, name =>
        {
            name = rename(name);
            taken.Add(name);
            return name;
        })).ToList();
        return (copies, ids);
    }

    /// <summary>Several copies just put in, as <see cref="Settled"/> settles one: nothing takes them (each a branch until
    /// the maker uses it); what nothing uses is said, by name; and what a block's owner now gives, where the last copy is
    /// last in it. Worked out once for them all, never once per copy.</summary>
    private static (Graph Graph, Told? Told) SettledCopies(Graph graph, Registry registry, IReadOnlyList<Node> copies)
    {
        var uses = new Dependencies(graph);
        var unused = copies.Where(c => Deleting.Unused(graph, registry, uses, c.Id)).Select(c => c.Id).ToList();
        var told = new Told { Node = copies[^1].Id, Copy = true, Owner = Chains.Decides(graph, registry, copies[^1].Id), Unused = unused };
        if (!told.Any)
        {
            return (graph, null);
        }

        foreach (var id in unused.Append(copies[^1].Id).Distinct())
        {
            graph = graph.EnsureNamed(id, OperationOf(graph, registry, graph[id].Operation)?.NameStem ?? "node");
        }

        return (graph, told);
    }

    /// <summary>Copies just made, selected together, the last the primary (one copy: as it always was), each with blocks
    /// to fill opened.</summary>
    private static AppState Selected(AppState s, IReadOnlyList<Node> copies)
    {
        if (copies.Count > 1 && copies.All(c => s.Graph.Find(c.Id) is not null))
        {
            s = s with { Selection = NodeSelection.Of(copies[^1].Id, copies[0].Id, copies.Select(c => c.Id)) };
        }

        return copies.Aggregate(s, ExpandNew);
    }
}
