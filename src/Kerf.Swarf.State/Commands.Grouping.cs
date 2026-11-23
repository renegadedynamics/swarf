using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.State;

/// <summary>
/// Group these and Ungroup (<see cref="Grouping"/>), and a value the selected nodes share written to all of them: each
/// one edit and one undo step, refusing whole, saying why, rather than doing part.
/// </summary>
public static partial class Commands
{
    /// <summary>What Group these would do with the nodes given, on the state as it is: the graph after it, or why not,
    /// with its question and what it says.</summary>
    public static Grouped PlanGroup(AppState s, Registry registry, IReadOnlyList<NodeId> ids) =>
        Sketching(s) ?? State.Grouping.These(s.Graph, registry, ids, Settled(s) ? s.Results : null);

    /// <summary>Group these refused in sketch mode, or null.</summary>
    public static Grouped? Sketching(AppState s) => s.Sketching is not null ? new(null, "In sketch mode the graph's nodes aren't grouped: Finish the sketch first.") : null;

    /// <summary>Whether a state's results are its graph's own, every one: worked out from exactly this graph, and finished.</summary>
    public static bool Settled(AppState s) => ReferenceEquals(s.ResultsOf, s.Graph) && !s.Evaluating && !s.Stale;

    /// <summary>What Ungroup would do with the selected group, on the state as it is.</summary>
    public static Grouped PlanUngroup(AppState s, Registry registry) =>
        s.Sketching is not null ? new(null, "In sketch mode the graph's nodes aren't ungrouped: Finish the sketch first.")
        : s.Selection.Several ? new(null, $"Ungroup lets out one group, and {s.Selection.Count} nodes are selected: select just the group.")
        : s.Selected is { } id ? State.Grouping.Ungroup(s.Graph, registry, id)
        : new(null, "Nothing is selected to ungroup: select a group first.");

    /// <summary>
    /// Wraps the nodes given (siblings side by side) in a new group in their place, as one undo step, the group selected
    /// and opened (Group these; <see cref="State.Grouping.These"/> has the rule for what refers to them). Refused, saying
    /// why, as the plan says.
    /// </summary>
    public static AppState GroupThese(AppState s, Registry registry, IReadOnlyList<NodeId> ids) => ApplyGroup(s, PlanGroup(s, registry, ids));

    /// <summary>Lets the selected group's nodes out into its place and takes the group away, as one undo step, the nodes
    /// let out selected (Ungroup; <see cref="State.Grouping.Ungroup"/>). Refused, saying why, as the plan says.</summary>
    public static AppState Ungroup(AppState s, Registry registry) => ApplyUngroup(s, PlanUngroup(s, registry));

    /// <summary>A plan for Group these made: one undo step, the group selected alone and opened.</summary>
    public static AppState ApplyGroup(AppState s, Grouped plan)
    {
        if (plan.Refused is { } refused || plan.Graph is not { } graph || plan.Group is not { } group)
        {
            return s with { Refusal = plan.Refused ?? "Nothing was grouped." };
        }

        var done = Edit(s, graph, group);
        return ReferenceEquals(done, s) || done.Refusal is not null ? done : Expand(done with { Selected = group }, group, true);
    }

    /// <summary>A plan for Ungroup made: one undo step, the nodes let out selected together (the last the primary), or,
    /// where the group held nothing, the node before its place.</summary>
    public static AppState ApplyUngroup(AppState s, Grouped plan)
    {
        if (plan.Refused is not null || plan.Graph is not { } graph || plan.Group is not { } group)
        {
            return s with { Refusal = plan.Refused ?? "Nothing was ungrouped." };
        }

        var before = s.Graph.Find(group) is { } place && place.Index > 0 ? place.Nodes[place.Index - 1].Id : (NodeId?)null;
        var done = Edit(s, graph, plan.Nodes.Count > 0 ? plan.Nodes[^1] : before);
        if (ReferenceEquals(done, s) || done.Refusal is not null)
        {
            return done;
        }

        return plan.Nodes.Count == 0 ? done with { Selected = before }
            : done with { Selection = NodeSelection.Of(plan.Nodes[^1], plan.Nodes[0], plan.Nodes) };
    }

    /// <summary>Several nodes, each with one input changed (a value they share, <see cref="Sharing.Set"/>), as one edit: each
    /// filled in after as a change of that input alone is (a target found where its choice now joins), and named on
    /// demand.</summary>
    internal static AppState Shared(AppState s, Registry registry, IReadOnlyList<Node> changed)
    {
        var graph = s.Graph.ReplaceAll(changed);
        foreach (var node in changed)
        {
            graph = WithTarget(graph, registry, node.Id, keepResult: true);
        }

        return Edit(s, Names.OnDemand(graph, registry));
    }
}
