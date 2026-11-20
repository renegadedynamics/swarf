using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// A sketch's text form as the graph writes and reads it (docs/sketch-nodes.md): a dimension's value that refers to a
/// node is written as a reference from that dimension reads (<c>width</c>, <c>inputs.width</c>, <c>parent.width</c>;
/// <see cref="Scopes"/>), and read back the same way, from the end of the sketch.
/// </summary>
public static class SketchText
{
    /// <summary>How a dimension's value is written, seen from the dimension.</summary>
    public static Func<Node, Argument, string?> Writer(Graph graph) => (dimension, argument) => argument switch
    {
        NodeReference r => Scopes.Write(graph, dimension.Id, r.Node),
        PathReference { Root: NodeReference r } p when Scopes.Write(graph, dimension.Id, r.Node) is { } root => root + string.Concat(p.Steps.Select(st => st.ToString())),
        Call c when Expressions.Is(c) => Expressions.Write(graph, dimension.Id, c), // an expression (docs/expressions.md)
        _ => null,
    };

    /// <summary>How a name in a dimension's value is read, seen from the end of the sketch: a node it can see, and a path
    /// into it (<c>inputs.width</c>); or an expression, its bare numbers given the dimension's kind (D8), or refused where
    /// <paramref name="bareLengths"/> is false (the tools, in a document not in millimetres).</summary>
    public static Func<string, Dimension, Argument?> Reader(Graph graph, NodeId sketch, bool bareLengths = true) => (text, kind) =>
    {
        // An expression, seen from the end of the sketch (docs/expressions.md): width / 2.
        if (text.Any(c => "+-−*×/÷(),".Contains(c)))
        {
            var nodes0 = graph.Find(sketch) is { } at0 ? SketchNodes.NodesOf(at0.Node) : SchematiqList.Empty<Node>();
            return Expressions.Parse(graph, nodes0.Count > 0 ? nodes0[^1].Id : sketch, text, kind, bareLengths).Argument;
        }

        var words = text.Split('.', StringSplitOptions.TrimEntries).ToList();
        var nodes = graph.Find(sketch) is { } place ? SketchNodes.NodesOf(place.Node) : SchematiqList.Empty<Node>();
        NodeId? at = nodes.Count > 0 ? nodes[^1].Id : sketch;
        if (nodes.Count == 0 && words.Count > 0 && words[0].Equals(Scopes.Parent, StringComparison.OrdinalIgnoreCase))
        {
            words.RemoveAt(0); // from the sketch's own place, one out of it already
        }

        var (start, used, problem) = Scopes.Start(graph, at.Value, words);
        if (problem is not null || start is not { } from || used >= words.Count)
        {
            return null;
        }

        var name = words[used];
        var found = (used == 0 && nodes.Count > 0 && string.Equals(nodes[^1].Name, name, StringComparison.OrdinalIgnoreCase) ? nodes[^1].Id : (NodeId?)null)
                    ?? Scopes.Nearest(graph, from, name);
        if (found is not { } target)
        {
            return null;
        }

        var steps = words.Skip(used + 1).Select(w => (PathStep)new NameStep(w)).ToList();
        return steps.Count == 0 ? new NodeReference(target) : new PathReference(new NodeReference(target), steps.ToSchematiqList());
    };

    /// <summary>A sketch's text form, its values written as references; every length with its unit if
    /// <paramref name="units"/> (for the tools in a document not in millimetres).</summary>
    public static SketchNodes.Written Of(Graph graph, Node sketch, bool units = false) => SketchNodes.Text(sketch, Writer(graph), units);

    /// <summary>Kerf's ids in a sketch, as its text form gives them, and the node each is.</summary>
    public static IReadOnlyDictionary<string, NodeId> Ids(Graph graph, Node sketch) => SketchNodes.Ids(sketch, Writer(graph));

    /// <summary>The value each dimension's written value names, from the results so far: to solve the text form again
    /// as the evaluator did.</summary>
    public static IReadOnlyDictionary<string, Value> Values(AppState s, Node sketch)
    {
        var values = new Dictionary<string, Value>(StringComparer.Ordinal);
        var write = Writer(s.Graph);
        foreach (var dimension in SketchNodes.NodesOf(sketch).Where(SketchNodes.IsDimension))
        {
            if (dimension.Arguments.GetValueOrDefault("value") is { } argument and not Literal && write(dimension, argument) is { } key &&
                Of(s, argument) is { } value)
            {
                values[key] = value;
            }
        }

        return values;
    }

    // What an argument refers to has come to: a node's result, or a step into it.
    private static Value? Of(AppState s, Argument argument)
    {
        switch (argument)
        {
            case NodeReference r:
                return s.ResultOf(r.Node);
            case PathReference { Root: NodeReference root } p:
                var value = s.ResultOf(root.Node);
                foreach (var step in p.Steps)
                {
                    value = (step, value) switch
                    {
                        (NameStep name, GroupValue o) => o.Named.GetValueOrDefault(name.Name),
                        (NameStep name, SketchValue k) => k.Parts.GetValueOrDefault(name.Name),
                        (IndexStep index, ListValue l) when index.Position >= 0 && index.Position < l.Items.Count => l.Items[index.Position],
                        _ => null,
                    };
                }

                return value;
            default:
                return null;
        }
    }
}
