using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>One face picked for a placement: the node whose solid it is on, the rule that selects it, and what that rule
/// selects now (D6), as a pick's action makes a selector of it.</summary>
public sealed record PlacedPick(NodeId Source, SelectorSteps Steps, Expectation? Selected);

public static partial class Commands
{
    /// <summary>
    /// The List or Group a node is an item of, outermost where Lists and Groups hold one another: the one whose block the
    /// node's own List or Group sits in, and so on out. Null where the node is no item (it is in the graph's chain, or
    /// in another kind of block).
    /// </summary>
    public static NodeId? ItemOf(Graph graph, NodeId id)
    {
        if (graph.Find(id) is not { Owners.Count: > 0 } place)
        {
            return null;
        }

        NodeId? outer = null;
        for (var i = place.Owners.Count - 1; i >= 0 && place.Owners[i].Owner.Operation is Flow.List or Flow.Group; i--)
        {
            outer = place.Owners[i].Owner.Id;
        }

        return outer;
    }

    /// <summary>
    /// A step added to a List's or a Group's item, in its place (a Place against, a Move dragged in the view): the step
    /// takes the item's slot, so a reference by place (<c>parts[1]</c>) or by name (<c>parts.lid</c>) reaches the part as
    /// it now is, and the item as drawn moves out to just before the outermost List or Group, where the step and anything
    /// else that used it by id still see it. The one rule is D2's for any step added: a reference by id after the step,
    /// in its block, now uses the step, said; one before it or outside the List keeps the part as drawn; a place or a
    /// name in the List means the item, now the step. The step takes the item's name, and the item as drawn is called name_drawn. Null where the
    /// node is no item, and the step goes after it as any step does.
    /// </summary>
    public static AppState? InItsPlace(AppState s, Registry registry, NodeId item, Node step)
    {
        if (ItemOf(s.Graph, item) is not { } outside)
        {
            return null;
        }

        // First as any step added after the item: the step takes the item's place for what follows it (D2), its chain's
        // later steps now continuing from it; then the item as drawn moves out, its id unchanged, so what used it by id
        // for something else (a Cut's tool) still uses it.
        var original = s.Graph[item];
        var drawn = original.Name is { } called ? Free(s.Graph, outside, $"{called}_drawn") : null;
        var named = original.Name is { } name ? step.WithName(name) : step;
        var graph = drawn is null ? s.Graph : s.Graph.Replace(original.WithName(drawn));
        graph = WithTarget(graph.InsertAfter(item, named), registry, step.Id, keepResult: false);
        var (settled, told) = Settled(graph, registry, step.Id, copy: false);
        var moved = settled[item];
        settled = settled.Remove(item);
        var around = settled.Find(outside)!;
        settled = around.Index > 0 ? settled.InsertAfter(around.Nodes[around.Index - 1].Id, moved)
            : around.Owners is [.., var (owner, block)] ? settled.InsertInto(owner.Id, block, 0, moved)
            : settled.Insert(0, moved);
        told = (told ?? new Told { Node = step.Id }) with { InPlace = (item, outside) };
        return ExpandNew(Edit(s, Names.OnDemand(settled, registry), step.Id, told), named);
    }

    // A name not taken beside a node: the name itself, else with the first free number after it.
    private static string Free(Graph graph, NodeId beside, string name)
    {
        var taken = graph.NameNeighbours(beside).Select(n => n.Name).Where(n => n is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var free = name;
        for (var n = 2; taken.Contains(free); n++)
        {
            free = $"{name}{n}";
        }

        return free;
    }

    /// <summary>
    /// Where a placement of <paramref name="placed"/>'s solid against <paramref name="against"/>'s goes: after whichever of
    /// the two comes later, where it sees both (C7); null where no place sees both (they are in blocks apart).
    /// </summary>
    public static NodeId? PlacementSpot(Graph graph, NodeId placed, NodeId against)
    {
        // An item of a List or a Group is placed in its own place, which must see what it goes against.
        if (placed == against || graph.Find(placed) is null || graph.Find(against) is null)
        {
            return null;
        }

        bool Sees(NodeId from, NodeId other) => Tree.Visible(graph, from).Any(v => v.Node.Id == other && !v.Owner);
        if (ItemOf(graph, placed) is not null)
        {
            return Sees(placed, against) ? placed : null;
        }

        return Sees(placed, against) ? placed : Sees(against, placed) ? against : null;
    }

    /// <summary>
    /// A Place against (<see cref="BuiltIn.PlaceAgainst"/>) of the solid <paramref name="placed"/> is on, against the face
    /// <paramref name="against"/> is, put together <paramref name="how"/> (On it, Flush with it, Axes in line): both faces
    /// held by their rules and what they select now, added after the later of the two solids, taking the placed one's place
    /// for what comes after (D2), selected, so its handles show. One edit and one undo step. Nothing where there is nowhere
    /// that sees both.
    /// </summary>
    public static AppState AddPlacement(AppState s, Registry registry, PlacedPick placed, PlacedPick against, string how)
    {
        if (PlacementSpot(s.Graph, placed.Source, against.Source) is not { } after || OperationOf(s.Graph, registry, BuiltIn.PlaceAgainst) is not { } op)
        {
            return s;
        }

        Selector Of(PlacedPick pick) => Selectors.Make(Selects.Faces, pick.Steps.Bound(new NodeReference(pick.Source)), new NodeReference(pick.Source),
            Choose.Remembers(s, pick.Source) ? pick.Selected : null);
        var node = Node.Create(op.Id, op.Version, ("face", Of(placed)), ("against", Of(against)), ("how", new Literal(new ChoiceValue(how))));
        // A part that is an item of a List or a Group is placed in its place, so the List shows it once (InItsPlace).
        if (after == placed.Source && InItsPlace(s, registry, placed.Source, node) is { } inPlace)
        {
            return inPlace;
        }

        return Added(s, registry, s.Graph.InsertAfter(after, node), node, settle: true, stem: null);
    }
}
