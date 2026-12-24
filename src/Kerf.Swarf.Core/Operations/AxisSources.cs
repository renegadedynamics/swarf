using System.Runtime.CompilerServices;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Which selectors of a graph an axis is taken from (D10): written straight into an Axis of an edge or of a face, or into Place
/// against's two faces for Axes in line, or in a selector node, or given to a function, that such an input refers to. Those alone
/// are checked for their line having turned (<see cref="Expectation.Line"/>): a fillet's edge turned with its part is no change to
/// the fillet, and is never warned of. The evaluator and the exported code both ask here, so they check the same ones.
/// </summary>
public static class AxisSources
{
    private static readonly ConditionalWeakTable<Graph, HashSet<Selector>> Known = [];

    /// <summary>Whether an axis is taken from what a selector of a graph selects.</summary>
    public static bool Has(Graph graph, Selector selector) => Known.GetValue(graph, Of).Contains(selector);

    private static HashSet<Selector> Of(Graph graph)
    {
        var found = new HashSet<Selector>(ReferenceEqualityComparer.Instance);
        var seen = new HashSet<(NodeId, string)>();
        foreach (var node in graph.EveryNode())
        {
            Within(node, node.Operation, node.Arguments);
        }

        return found;

        void Within(Node at, string operation, IEnumerable<KeyValuePair<string, Argument>> arguments)
        {
            // How Place against places is Axes in line, or comes from another node and may be.
            var asked = operation != BuiltIn.PlaceAgainst || at.Arguments.GetValueOrDefault("how") is { } how && how is not Literal { Value: ChoiceValue { Choice: not "axes" } };
            foreach (var (name, argument) in arguments)
            {
                if (asked && BuiltIn.WayBeside(operation, name) is not null)
                {
                    Source(at, argument);
                }

                if (argument is Call call)
                {
                    Within(at, call.Operation, call.Arguments);
                }
                else if (argument is Selector { Steps: { } steps })
                {
                    // Parallel to a line is parallel to it either way round.
                    foreach (var step in steps.Steps.Where(s => s is not ParallelStep))
                    {
                        Within(at, "", step.Arguments);
                    }
                }
            }
        }

        // What gives the edge or the face, followed to the selector that picked it.
        void Source(Node at, Argument argument)
        {
            switch (argument)
            {
                case Selector selector:
                    found.Add(selector);
                    break;
                case NodeReference or PathReference when SwarfSteps.Reached(argument, id => graph.Find(id)?.Node) is { } node:
                    if (BuiltIn.IsSelectorNode(node.Operation) && seen.Add((node.Id, "select")) && node.Arguments.GetValueOrDefault("select") is { } select)
                    {
                        Source(node, select);
                    }

                    break;
                case Input input when graph.Functions.FirstOrDefault(f => Holds(f.Body, at.Id)) is { } function && seen.Add((at.Id, input.Name)):
                    foreach (var call in graph.EveryNode().Where(n => n.Operation == function.Id))
                    {
                        if (call.Arguments.GetValueOrDefault(input.Name) is { } given)
                        {
                            Source(call, given);
                        }
                    }

                    break;
            }
        }
    }

    private static bool Holds(IEnumerable<Node> nodes, NodeId id) => nodes.Any(n => n.Id == id || n.Blocks.Any(b => Holds(b.Nodes, id)));
}
