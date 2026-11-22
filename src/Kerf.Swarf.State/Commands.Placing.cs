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
    /// Where a placement of <paramref name="placed"/>'s solid against <paramref name="against"/>'s goes: after whichever of
    /// the two comes later, where it sees both (C7); null where no place sees both (they are in blocks apart).
    /// </summary>
    public static NodeId? PlacementSpot(Graph graph, NodeId placed, NodeId against)
    {
        if (placed == against || graph.Find(placed) is null || graph.Find(against) is null)
        {
            return null;
        }

        bool Sees(NodeId from, NodeId other) => Tree.Visible(graph, from).Any(v => v.Node.Id == other && !v.Owner);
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
        return Added(s, registry, s.Graph.InsertAfter(after, node), node, settle: true, stem: null);
    }
}
