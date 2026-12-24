using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>One face picked for a placement: the node whose solid it is on, the rule that selects it, and what that rule
/// selects now (D6), as a pick's action makes a selector of it.</summary>
/// <param name="Number">The face's number on the shape picked, where known: what re-placing a placement finds its rule
/// again from, on the part as drawn (whose faces are the placed part's, in the same order).</param>
public sealed record PlacedPick(NodeId Source, SelectorSteps Steps, Expectation? Selected, int? Number = null);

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
    /// Whether an item of a List or a Group can be taken out to just before it: nothing it refers to (in its arguments or
    /// in its own blocks) is inside that List or Group, which it would lose sight of. Where it can't, the names of what it
    /// uses there, for the edit to say.
    /// </summary>
    public static IReadOnlyList<string> Holds(Graph graph, NodeId item)
    {
        if (ItemOf(graph, item) is not { } outside || graph.Find(item)?.Node is not { } node)
        {
            return [];
        }

        var own = Deleting.Inside(node);
        IEnumerable<Node> All(Node n) => n.Blocks.SelectMany(b => b.Nodes).SelectMany(All).Prepend(n);
        return [.. All(node).SelectMany(n => Apart.Uses(n.Arguments.Values)).Distinct()
                            .Where(id => !own.Contains(id) && graph.Find(id) is { } place && place.Owners.Any(o => o.Owner.Id == outside))
                            .Select(id => Handles.Called(graph, id))];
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
        if (ItemOf(s.Graph, item) is not { } outside || Holds(s.Graph, item).Count > 0)
        {
            return null;
        }

        // First as any step added after the item: the step takes the item's place for what follows it (D2), its chain's
        // later steps now continuing from it; then the item as drawn moves out, its id unchanged, so what used it by id
        // for something else (a Cut's tool) still uses it.
        var original = s.Graph[item];
        // Only the part as drawn is called drawn. An item that is itself a step put in its place before (its base a node
        // outside the List: a Rotate, a Move, a Place against added so) is moved out named for what it is, after the part,
        // by its operation's stem, numbered only where that name is taken: lid_rotated, lid_moved, lid_rotated2.
        var stepped = HandingOn.BaseOf(s.Graph, registry, original) is { Reference: NodeReference r } &&
                      s.Graph.Find(r.Node) is { } under && under.Owners.All(o => o.Owner.Id != outside);
        var stem = stepped ? OperationOf(s.Graph, registry, original.Operation)?.NameStem ?? "step" : "drawn";
        var drawn = original.Name is { } called ? Free(s.Graph, outside, $"{called}_{stem}") : null;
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
        told = (told ?? new Told { Node = step.Id }) with { InPlace = (item, outside), InPlaceStep = stepped };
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
    /// Where a placement of <paramref name="placed"/>'s solid against <paramref name="against"/>'s goes, or why it can't
    /// go anywhere, in true words. A part placed in its List's slot (<see cref="InItsPlace"/>) must see what it goes
    /// against there, so it must come after it in the List; any other goes after whichever of the two comes later, where it
    /// sees both (C7). A part that is a placement already is re-placed where it is.
    /// </summary>
    public static (NodeId? After, string? Problem) PlacementSpot(Graph graph, NodeId placed, NodeId against)
    {
        if (graph.Find(placed) is not { } it || graph.Find(against) is null)
        {
            return (null, "One of the picked parts isn't in the graph.");
        }

        if (placed == against)
        {
            return (null, "Both faces are of the same part: a part is placed against another part, never against itself.");
        }

        bool Sees(NodeId from, NodeId other) => Tree.Visible(graph, from).Any(v => v.Node.Id == other && !v.Owner);
        var (first, second) = (Handles.Called(graph, placed), Handles.Called(graph, against));
        if (it.Node.Operation == BuiltIn.PlaceAgainst)
        {
            return Sees(placed, against) ? (placed, null)
                : (null, $"{first} is placed already, where it can't see {second}, which comes after it: move {first} below {second}, then place it again.");
        }

        if (ItemOf(graph, placed) is { } list && Holds(graph, placed).Count == 0)
        {
            return Sees(placed, against) ? (placed, null)
                : (null, $"{first} comes before {second} in {Handles.Called(graph, list)}, and is placed in its own place there, where it can't see {second}: " +
                         $"move {first} below {second} in the list, then put it on again.");
        }

        return Sees(placed, against) ? (placed, null) : Sees(against, placed) ? (against, null)
            : (null, $"{first} and {second} are in blocks apart, so no step can see both: place them where one comes after the other.");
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
        // A part Kerf can't bound (C32) has no place to set another against, or to be set by: refused, saying why, never a
        // placement worked out from a box of ±1e100.
        foreach (var pick in new[] { placed, against })
        {
            if (OffValue.Shown(s.ResultOf(pick.Source)) is PartValue { Part: var part } && Boxes.Of(part) is { IsKnown: false } unknown)
            {
                var called = Handles.Called(s.Graph, pick.Source);
                return s with { Refusal = $"{char.ToUpperInvariant(called[0])}{called[1..]} can't be placed by a face: {unknown.Said}" };
            }
        }

        if (PlacementSpot(s.Graph, placed.Source, against.Source) is not (After: { } after, _) || OperationOf(s.Graph, registry, BuiltIn.PlaceAgainst) is not { } op)
        {
            return s with { Refusal = PlacementSpot(s.Graph, placed.Source, against.Source).Problem };
        }

        Selector Of(PlacedPick pick) => Selectors.Make(Selects.Faces, pick.Steps.Bound(new NodeReference(pick.Source)), new NodeReference(pick.Source),
            pick.Selected);

        // A placement placed again is edited, never stacked: as the next drag of a Move edits that Move.
        if (s.Graph[placed.Source] is { Operation: BuiltIn.PlaceAgainst } placement)
        {
            return Replaced(s, registry, placement, placed, Of(against), how);
        }

        var node = Node.Create(op.Id, op.Version, ("face", Of(placed)), ("against", Of(against)), ("how", new Literal(new ChoiceValue(how))));
        // A part that is an item of a List or a Group is placed in its place, so the List shows it once (InItsPlace).
        if (after == placed.Source && InItsPlace(s, registry, placed.Source, node) is { } inPlace)
        {
            return inPlace;
        }

        var added = Added(s, registry, s.Graph.InsertAfter(after, node), node, settle: true, stem: null);
        return Beside(s, added, placed.Source);
    }

    /// <summary>
    /// A step added after an item of a List or a Group that couldn't take its place, as it uses what is only inside that
    /// List: said as a warning on the edit, never left silent, as the List now holds both the part as it was and the step.
    /// </summary>
    internal static AppState Beside(AppState before, AppState added, NodeId item)
    {
        if (ItemOf(before.Graph, item) is not { } list || Holds(before.Graph, item) is not { Count: > 0 } uses || ReferenceEquals(added, before))
        {
            return added;
        }

        var (part, called) = (Handles.Called(before.Graph, item), Handles.Called(before.Graph, list));
        var said = $"{called} now holds both {part} as it was and {part} placed: {part} uses {string.Join(", ", uses)}, which only " +
                   $"{(uses.Count == 1 ? "exists" : "exist")} inside {called}, so it couldn't be taken out of the list for the placed one to take its place. " +
                   $"Hide or suppress {part} as it was, or draw {part} outside {called}.";
        return added with { Told = (added.Told ?? new Told { Node = added.Selected }) with { Said = said } };
    }

    // A placement placed again: its Against, How and, where another face was picked, its Face, set afresh; its turn, slides,
    // gap and flip back to their defaults, since they were of the old pair. One edit, said.
    private static AppState Replaced(AppState s, Registry registry, Node placement, PlacedPick placed, Selector against, string how)
    {
        var face = placement.Arguments.GetValueOrDefault("face") as Selector;
        // The face picked is on the placed part; the placement's Face selects of the part as drawn, whose faces are the same
        // in the same order (a placement only turns and moves). Its rule is found again there, unless it is the same face.
        if (face is not null && placed.Number is { } number && face.Of is NodeReference drawn &&
            OffValue.Shown(s.ResultOf(drawn.Node)) is PartValue { Part: var part } && number >= 0 && number < part.Faces().Count &&
            BuiltIn.Select(part, Selects.Faces, face.Steps ?? SelectorSteps.Numbered([])) is FacesValue selected && !(selected.Faces.Count == 1 && selected.Faces[0].IsSame(part.Faces()[number])))
        {
            var found = SelectorSearch.Suggest(part, Selects.Faces, [number], count: 1);
            var steps = found.Count > 0 ? found[0] : SelectorSteps.Numbered([number]);
            face = Selectors.Make(Selects.Faces, steps.Bound(drawn), drawn, Selectors.Picked(part, Selects.Faces, steps));
        }

        var was = placement.Arguments.GetValueOrDefault("against") is Selector { Of: NodeReference on } ? Handles.Called(s.Graph, on.Node) : "where it was";
        var arguments = placement.Arguments.Remove("turn").Remove("slide-x").Remove("slide-y").Remove("along").Remove("gap").Remove("flip").Remove(BuiltIn.PlaceFacePoints).Remove(BuiltIn.PlaceAgainstPoints)
            .SetItem("against", against).SetItem("how", new Literal(new ChoiceValue(how)));
        if (face is not null)
        {
            arguments = arguments.SetItem("face", face);
        }

        var now = against.Of is NodeReference to ? Handles.Called(s.Graph, to.Node) : "the face picked";
        var name = Handles.Called(s.Graph, placement.Id);
        var graph = Names.OnDemand(s.Graph.Replace(placement with { Arguments = arguments }), registry);
        return Edit(s, graph, placement.Id, new Told { Node = placement.Id, Said = $"{name} was on {was}; now on {now} (its turn, slides and gap set back)." });
    }
}
