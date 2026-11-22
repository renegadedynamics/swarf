using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.State;

/// <summary>
/// Names given on demand (D1 of docs/format-4.md). A row shows what it uses by name, so a node something refers to
/// needs one, with one exception: the node directly before its user, used by an input the list's rail shows
/// (<see cref="Tree.Joins"/>), which the row leaves out of its text. So when an edit leaves a reference pointing at an
/// unnamed node any other way (a node put between the two, a node moved away from what it works on, an input set to a
/// node further up), that node is named, in the same undo step, as <see cref="Graph.EnsureNamed"/> names it:
/// <c>box1</c>.
/// </summary>
public static class Names
{
    /// <summary>The graph with every unnamed node named that a reference needs a name for.</summary>
    public static Graph OnDemand(Graph graph, Registry registry)
    {
        foreach (var node in Tree.AllNodes(graph))
        {
            var all = Referred(node.Arguments.Values).ToList();
            if (all.Count == 0)
            {
                continue;
            }

            var before = Tree.Before(graph, node.Id);
            var joined = Tree.Leads(graph, registry, node).ToList();
            foreach (var target in all.Distinct())
            {
                // Used only as the node before, by inputs the rail shows: the row doesn't write it, so it needs no name.
                if (target == before && all.Count(t => t == target) == joined.Count(t => t == target))
                {
                    continue;
                }

                if (graph.Find(target) is { Node.Name: null } place)
                {
                    graph = graph.EnsureNamed(target, Commands.OperationOf(graph, registry, place.Node.Operation)?.NameStem ?? "node");
                }
            }
        }

        return graph;
    }

    // Every node an argument refers to, plainly or as the root of a path, in inline calls and selectors too.
    private static IEnumerable<NodeId> Referred(IEnumerable<Argument> arguments)
    {
        foreach (var argument in arguments)
        {
            switch (argument)
            {
                case NodeReference r:
                    yield return r.Node;
                    break;
                case PathReference { Root: NodeReference root }:
                    yield return root.Node;
                    break;
                case Call or Selector or ArgumentList:
                    // A selector inside a selector's step (an "of" step's faces, D5) of the same shape is written as
                    // part of it ("outer edges of the top faces"): its shape is the outer one's, and needs no name more.
                    var inside = argument is Selector outer
                        ? Nested.In(argument).Select(a => a is Selector { } inner && Core.Operations.Literals.Same(inner.Of, outer.Of)
                            ? new Selector(inner.Selects, new Missing("-", "-"), inner.Steps, inner.Expect)
                            : a)
                        : Nested.In(argument);
                    foreach (var inner in Referred(inside))
                    {
                        yield return inner;
                    }

                    break;
            }
        }
    }
}
