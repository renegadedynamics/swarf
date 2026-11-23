using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.State;

public static partial class Commands
{
    /// <summary>
    /// A node of an operation added after <paramref name="source"/>, its <paramref name="parameter"/> given
    /// <paramref name="value"/>, as one edit and one undo step, selected (the handles of the roadmap's phase 3: a solid
    /// dragged that has no Move gets one after it, by how far it was dragged). It takes the source's place for what comes
    /// after, as any node added there does, and that is said (D2).
    /// </summary>
    public static AppState AddPlaced(AppState s, Registry registry, NodeId source, string operation, string parameter, Argument value) =>
        AddPlaced(s, registry, source, operation, [(parameter, value)]);

    /// <summary>
    /// A node of an operation added after <paramref name="source"/> with the arguments given (a Rotate by the triad's
    /// rings: its axis through the part's middle and its angle), as one edit and one undo step, selected: the one rule the
    /// triad's arrows, squares and rings all follow. An item of a List or a Group is moved or turned in its place
    /// (<see cref="InItsPlace"/>), and where it can't leave its List that is said (<see cref="Beside"/>).
    /// </summary>
    public static AppState AddPlaced(AppState s, Registry registry, NodeId source, string operation, IReadOnlyList<(string Parameter, Argument Value)> arguments)
    {
        if (s.Graph.Find(source) is not { } place || OperationOf(s.Graph, registry, operation) is not { } op || arguments.Any(a => op.Parameter(a.Parameter) is null))
        {
            return s;
        }

        // A Move dragged edits itself (its own arrows), and a Rotate its own ring: a step never stacks on one of its own
        // kind here.
        if (place.Node.Operation == operation)
        {
            return s with { Refusal = $"{Handles.Called(s.Graph, source)} is a {op.DisplayName} already: drag its own handles to change it." };
        }

        var node = NewNode(s, registry, op, Spot.AfterNode(place));
        foreach (var (parameter, value) in arguments)
        {
            node = node.WithArgument(parameter, value);
        }

        // A part that is an item of a List or a Group is moved in its place, so the List shows it once (InItsPlace).
        if (InItsPlace(s, registry, source, node) is { } inPlace)
        {
            return inPlace;
        }

        var graph = WithTarget(s.Graph.InsertAfter(source, node), registry, node.Id, keepResult: false);
        var (placed, told) = Settled(graph, registry, node.Id, copy: false);
        return Beside(s, ExpandNew(Edit(s, Names.OnDemand(placed, registry), node.Id, told), node), source);
    }
}
