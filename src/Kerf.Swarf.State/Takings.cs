using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.State;

/// <summary>
/// What each node remembers of what its own rule took (<see cref="Node.Taken"/>: where a curve of picked edges starts, which of
/// several meetings a point is at), kept true by one pass over every edit, as <see cref="Cases"/> keeps where a selector's
/// memory lives. A node whose rule takes something is given a memory, which is then owed and paid as any selector's is. One
/// whose own inputs the maker chose anew (<see cref="Operation.Takes"/>: another edge, the switch that runs it the other way) is
/// given a new one, as a selector with another rule is another selector: what it takes now is what was just chosen. Any other
/// edit leaves it as it is, and it is then that it warns. Where only some of its inputs answer that warning
/// (<see cref="Operation.Answers"/>), choosing another anew while it warns leaves it as it is too.
/// </summary>
public static class Takings
{
    /// <summary>The graph an edit made of <paramref name="before"/>, with what each node remembers of its rule there and
    /// true. The same graph where nothing needs it.</summary>
    /// <param name="before">The graph before the edit; null for one opened or built.</param>
    /// <param name="after">The graph after it.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="warns">Whether what a node remembers of its rule warned of a change before the edit.</param>
    public static Graph Kept(Graph? before, Graph after, Registry registry, Func<NodeId, bool>? warns = null)
    {
        var changed = new List<Node>();
        foreach (var node in after.EveryNode())
        {
            if (registry.Find(node.Operation) is not { Takes: { Count: > 0 } takes } operation)
            {
                continue;
            }

            if (node.Taken is null)
            {
                changed.Add(node with { Taken = Selector.OfPlaces() });
            }
            else if (before?.Find(node.Id) is { Node: var was } && !ReferenceEquals(was.Arguments, node.Arguments) &&
                     (operation.Answers is { } answers && warns?.Invoke(node.Id) == true ? answers : takes).Any(name => Chosen(before, after, node.Id, was.Arguments.GetValueOrDefault(name), node.Arguments.GetValueOrDefault(name), operation.Parameter(name) is { Default: not null } or { Optional: true })))
            {
                changed.Add(node with { Taken = Selector.OfPlaces() });
            }
        }

        return changed.Count == 0 ? after : after.ReplaceAll(changed);
    }

    // Whether an input was chosen anew, and not only followed to where the edit moved what it uses: a rename, a step taking
    // its source's place, an input made of it, or its source deleted leave it the input it was.
    private static bool Chosen(Graph before, Graph after, NodeId node, Argument? was, Argument? now, bool defaults) => (was, now) switch
    {
        _ when Equals(was, now) => false,
        (_, Missing) => false,
        // Left with nothing, as deleting what it used leaves it: nothing is chosen until it is given something. Where the
        // input has a default, or may be left out, taking it away chooses that.
        (_, null) => defaults,
        // The same selector followed, or one that only remembers its selection anew: its edges are those it had.
        (Selector a, Selector b) => !ReferenceEquals(a.Owed, b.Owed) && !Selectors.SameButRemembered(b, a),
        // Written another way: another choice where it reaches something else, that was there before, and what it reached is
        // still there; else a rename, or a move, has only been followed.
        (NodeReference or PathReference, NodeReference or PathReference) when (References.Resolve(before, was), References.Resolve(after, now)) is ({ } a, { } b) =>
            (a.Target != b.Target || !a.Left.SequenceEqual(b.Left)) && before.Find(b.Target) is not null && after.Find(a.Target) is not null,
        (Input a, Input b) => Has(before, node, b) && Has(after, node, a),
        (NodeReference or PathReference or Input, NodeReference or PathReference or Input) => false,
        _ => true,
    };

    private static bool Has(Graph graph, NodeId node, Input input) => Tree.FunctionOf(graph, node)?.Inputs.Any(i => i.Name == input.Name) == true;
}
