using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// Selectors in the app (C14; D4 to D7 of docs/format-4.md): making them, working out what one selects now so that it
/// always holds what it selected when made, filling that in at the first good result where it couldn't be worked out
/// when the selector was made, and describing their steps in words.
/// </summary>
public static class Selectors
{
    /// <summary>The operation of the node that names a selection of edges or of faces.</summary>
    public static string OperationOf(SelectorOf of) => of == SelectorOf.Edges ? BuiltIn.SelectEdges : BuiltIn.SelectFaces;

    /// <summary>What a selector node's operation selects; null for any other operation.</summary>
    public static SelectorOf? OfOperation(string operation) => operation switch
    {
        BuiltIn.SelectEdges => SelectorOf.Edges,
        BuiltIn.SelectFaces => SelectorOf.Faces,
        _ => null,
    };

    public static SelectorOf Of(ValueKind kind) => kind == ValueKind.Faces ? SelectorOf.Faces : SelectorOf.Edges;

    /// <summary>The top ones, grouped along Z, the last group: a maker's usual first choice, and easy to change.</summary>
    public static SelectorSteps Top { get; } = SelectorSteps.Of([GroupStep.AlongAxis(SelectorStep.Axis("Z"), -1)]);

    /// <summary>The shape a selector selects of, as an input (D4): a solid or a sketch. What deciding whether a
    /// reference fits it, and saying what it needs, go by.</summary>
    public static Parameter Shape { get; } = new("of", "Of", ValueKind.Part) { AlsoAccepts = [ValueKind.Sketch] };

    /// <summary>How the tools' text writes a selector with no rule yet, where its steps would be: <c>edges(@plate:
    /// unset)</c>. Never the same as no steps, which selects them all.</summary>
    public const string Unset = "unset";

    /// <summary>A selector's steps as the tools' text writes them: Kerf's spelling, or <see cref="Unset"/>.</summary>
    public static string Text(SelectorSteps? steps) => steps?.ToString() ?? Unset;

    /// <summary>How the tools' text writes the node before the one a selector is written in, where that node has no
    /// name: <c>edges(above: .ParallelTo(Axis.Z))</c>. Read when given, stored as a reference to that node (D1).</summary>
    public const string Above = "above";

    /// <summary>
    /// A selector as the assistants' tools write it, and read it back to the same selector (D19, D20 of
    /// docs/format-4.md): what it selects, the shape it selects of, then its steps in Kerf's spelling,
    /// <c>edges(@plate: .ParallelTo(Axis.Z))</c>. The shape is always written, since it is what the node works on:
    /// a node by <c>@name</c> (or <c>@parent.name</c>, as the node it is written in can reach it), by <c>above</c> where
    /// it is the node before and has no name, or by its place (<c>@3</c>); a path into one (<c>@parts[0]</c>); a
    /// function's input (<c>input(shape)</c>); or, once what it referred to was deleted, <c>(missing: was plate)</c>. No
    /// steps, which selects them all, is the shape alone, <c>edges(@plate)</c>; no rule yet is <c>edges(@plate:
    /// unset)</c>. What it selected when made isn't written: it is worked out when the selector is set.
    /// </summary>
    /// <param name="graph">The graph.</param>
    /// <param name="from">The node the selector is written in.</param>
    /// <param name="selector">The selector.</param>
    public static string Written(Graph graph, NodeId? from, Selector selector)
    {
        var word = selector.Selects == SelectorOf.Edges ? "edges" : "faces";
        var shape = Shape(selector.Of);
        var steps = Text(selector.Steps);
        return steps.Length == 0 ? $"{word}({shape})" : $"{word}({shape}: {steps})";

        string Shape(Argument of) => of switch
        {
            NodeReference r when graph.Find(r.Node) is null => "(a deleted node)",
            NodeReference r when from is { } at && Scopes.Write(graph, at, r.Node) is { } name => $"@{name}",
            NodeReference r when from is { } at && Tree.Before(graph, at) == r.Node => Above,
            // A name the node can't write (none, or one hidden where it is): its place, which a reference reads too.
            NodeReference r => $"@{Tree.Address(graph, r.Node)}",
            PathReference p => Shape(p.Root) + string.Concat(p.Steps.Select(step => step.ToString())),
            Input i => $"input({i.Name})",
            Missing m => $"(missing: was {m.Was})",
            _ => "?",
        };
    }

    // ----- Making

    /// <summary>
    /// A selector (the one form there is: <see cref="Selector"/>'s own constructor), of a shape, with what it selected
    /// when made where the caller knows it. One with no rule remembers nothing. Where the caller doesn't know what it
    /// selects, the selector says it holds none (it warns of that), and the first good result fills it in
    /// (<see cref="Remembered(AppState)"/>).
    /// </summary>
    public static Selector Make(SelectorOf of, SelectorSteps? steps, Argument shape, Expectation? expect = null) =>
        new(of, shape, steps, steps is null ? null : expect);

    /// <summary>A selector written at a node, with what it selects now worked out from the results there are (D6);
    /// unset where they aren't in yet or its shape failed.</summary>
    public static Selector Make(AppState s, NodeId at, SelectorOf of, SelectorSteps? steps, Argument shape) =>
        Remembering(s, at, new Selector(of, shape, steps, null));

    /// <summary>
    /// A new selector for one of a node's inputs, as the inspector's "A selector" makes it: the top ones of the nearest
    /// solid or sketch above it, by reference (D1 of docs/format-4.md), with what they select now remembered (C14). The
    /// nearest shape, as a new node's lead is found (<see cref="Chains.Above"/>), not simply the node before: a Number
    /// or a selection there is stepped over, and from a block or a function's body it is what the block works on or the
    /// function's input. Null with no shape above it: there is nothing to select of, so there is no selector to make,
    /// and the input says what it needs.
    /// </summary>
    public static Selector? New(AppState s, Registry registry, NodeId node, ValueKind kind) =>
        s.Graph.Find(node) is { } place &&
        Chains.Above(s.Graph, registry, Spot.Above(place)).FirstOrDefault(c => c.Gives is ValueKind.Part or ValueKind.Sketch) is { } shape
            ? Make(s, node, Of(kind), Top, shape.Reference)
            : null;

    // ----- A node's selector

    /// <summary>The selector a node holds: a selector node's own (<paramref name="parameter"/> null), or the one
    /// written into an input, directly or as a plane moved along its normal (D10). Null if there is none there.</summary>
    public static Selector? In(Node node, string? parameter) =>
        parameter is null
            ? BuiltIn.IsSelectorNode(node.Operation) ? node.Arguments.GetValueOrDefault("select") as Selector : null
            : PlaneArguments.SelectorIn(node.Arguments.GetValueOrDefault(parameter));

    /// <summary>A node with the selector it holds (see <see cref="In"/>) replaced, keeping any distance a plane is
    /// moved by; null if it holds none there.</summary>
    public static Node? With(Node node, string? parameter, Selector selector)
    {
        if (In(node, parameter) is null)
        {
            return null;
        }

        return parameter is null
            ? node.WithArgument("select", selector)
            : node.WithArgument(parameter, PlaneArguments.WithSelector(node.Arguments.GetValueOrDefault(parameter), selector));
    }

    // ----- What a selector selects now

    /// <summary>The shape a selector's <c>of</c> means now, seen from the node it is written in, from the results
    /// there are; null while it isn't worked out, or where it failed or isn't a solid or a sketch.</summary>
    public static ModelShape? ShapeOf(AppState s, NodeId at, Argument of) => ShapeOf(s.Graph, at, of, s.ResultOf, s.InputOf);

    /// <summary>
    /// The same, from any results: a node's by its id, and, for a selector in a function's body, the inputs the
    /// function was previewed with. A reference from inside an if or a loop to that node means what it works on (D3),
    /// which for a loop is the first pass's (<see cref="Tree.Meant"/>). A group stands for its shape, as it does
    /// wherever a shape goes.
    /// </summary>
    public static ModelShape? ShapeOf(Graph graph, NodeId at, Argument of, Func<NodeId, Value?> result, Func<string, string, Value?>? input = null)
    {
        var value = ValueOf(of);
        return (value is GroupValue { Shape: { } made } ? made : value) switch
        {
            PartValue p => p.Part,
            SketchValue k => k.Sketch,
            _ => null,
        };

        Value? ValueOf(Argument argument)
        {
            switch (argument)
            {
                case NodeReference r:
                    return Tree.Meant(graph, at, r.Node) is { } id ? result(id) : null;
                case Input i:
                    return graph.Find(at)?.Function is { } function ? input?.Invoke(function.Id, i.Name) : null;
                case PathReference path:
                    var reached = ValueOf(path.Root);
                    foreach (var step in path.Steps)
                    {
                        reached = (step, reached) switch
                        {
                            (NameStep name, GroupValue group) => group.Named.GetValueOrDefault(name.Name),
                            (NameStep name, SketchValue sketch) => sketch.Parts.GetValueOrDefault(name.Name),
                            (IndexStep item, ListValue list) when item.Position >= 0 && item.Position < list.Items.Count => list.Items[item.Position],
                            _ => null,
                        };
                    }

                    return reached;
                default:
                    return null;
            }
        }
    }

    /// <summary>What a rule selects of a shape now, as a selector remembers it (D6): null if the rule can't be applied
    /// or selects nothing, where the selector's own error shows instead and there is nothing to remember.</summary>
    public static Expectation? ExpectOf(ModelShape shape, SelectorOf of, SelectorSteps steps) =>
        BuiltIn.Select(shape, of, steps) is SelectionValue selection ? selection.Selected : null;

    /// <summary>What a selector written at a node selects now, from the results there are; null if that can't be
    /// worked out yet, or it has no rule.</summary>
    public static Expectation? ExpectOf(AppState s, NodeId at, Selector selector) =>
        selector.Steps is { } steps && ShapeOf(s, at, selector.Of) is { } shape ? ExpectOf(shape, selector.Selects, steps) : null;

    /// <summary>The edges or faces a selector written at a node selects now, on the shape it selects of; null if that
    /// can't be worked out, it has no rule, or its rule fails.</summary>
    public static SelectionValue? SelectionOf(AppState s, NodeId at, Selector selector) =>
        selector.Steps is { } steps && ShapeOf(s, at, selector.Of) is { } shape ? BuiltIn.Select(shape, selector.Selects, steps) as SelectionValue : null;

    /// <summary>A selector remembering what it selects now ("Remember this selection"), where that can be worked out;
    /// as it is where it can't.</summary>
    public static Selector Remembering(AppState s, NodeId at, Selector selector) =>
        ExpectOf(s, at, selector) is { } expect ? selector with { Expect = expect } : selector;

    // ----- The first good result fills what couldn't be worked out when the selector was made (D6)

    /// <summary>
    /// The state with every selector that has a rule and holds nothing of what it selected, and whose shape has a good
    /// result now, given what it selects now: the first good result fills it. Not an edit: nothing is added to the undo
    /// history, and what the last edit said stays said (its changes follow the selectors, so each can still be put
    /// back). The same state if there is nothing to fill, so it can't go round: a selector filled has something, and
    /// one that can't be worked out is left exactly as it is.
    /// </summary>
    public static AppState Remembered(AppState s)
    {
        var graph = Remembered(s.Graph, s.ResultOf, s.InputOf);
        if (ReferenceEquals(graph, s.Graph))
        {
            return s;
        }

        // What was said names inputs by what they were given: an input whose selector was filled is the same input.
        InputChange Follow(InputChange change) =>
            s.Graph.Find(change.Node) is { } was && graph.Find(change.Node) is { } now &&
            was.Node.Arguments.GetValueOrDefault(change.Parameter) is { } before && Equals(before, change.Now) &&
            now.Node.Arguments.GetValueOrDefault(change.Parameter) is { } after && !ReferenceEquals(before, after)
                ? change with { Now = after }
                : change;
        var told = s.Told is null ? null : s.Told with
        {
            Changes = [.. s.Told.Changes.Select(Follow)], Restored = [.. s.Told.Restored.Select(Follow)], Missing = [.. s.Told.Missing.Select(Follow)],
        };
        // The results are still this graph's: only what a filled selector warns of can differ, and the store works that
        // out again.
        return s with { Graph = graph, ResultsOf = ReferenceEquals(s.ResultsOf, s.Graph) ? graph : s.ResultsOf, Told = told };
    }

    /// <summary>
    /// A graph with every selector that has a rule and remembers nothing given what it selects now, where its shape has
    /// a good result: wherever it is written (straight into an input, in a selector node, inside a moved plane or an
    /// axis through a point, in a block, in a function's body). The same graph if nothing is filled.
    /// </summary>
    /// <param name="graph">The graph.</param>
    /// <param name="result">A node's result, or null where there is none yet.</param>
    /// <param name="input">For a function's body: the value an input was previewed with, by the function's id and the
    /// input's name; null where the bodies weren't previewed.</param>
    /// <param name="only">The one node to fill, for a command that fills what it has just made; null for every node.</param>
    public static Graph Remembered(Graph graph, Func<NodeId, Value?> result, Func<string, string, Value?>? input = null, NodeId? only = null)
    {
        var filled = graph;
        IReadOnlyList<Node> nodes = only is not { } one ? Tree.AllNodes(graph) : graph.Find(one) is { } place ? [place.Node] : [];
        foreach (var node in nodes)
        {
            var arguments = node.Arguments;
            foreach (var (name, argument) in node.Arguments)
            {
                var now = Fill(argument);
                if (!ReferenceEquals(now, argument))
                {
                    arguments = arguments.SetItem(name, now);
                }
            }

            if (!ReferenceEquals(arguments, node.Arguments))
            {
                // The node as it is now in the graph being built: its blocks may hold nodes filled before it.
                filled = filled.Replace(filled[node.Id] with { Arguments = arguments });
            }

            Argument Fill(Argument argument) => argument switch
            {
                // A selector node's own selection is its result: exactly what it selected, in a loop the last pass's,
                // which is the one the maker sees and picks on (D6). Not for a command filling the node it has just
                // changed: the result there is still the selector it had, and the shape's result is what to go by.
                Selector { Steps: not null, Expect: null } named when only is null && BuiltIn.IsSelectorNode(node.Operation) &&
                                                                     result(node.Id) is SelectionValue { NoRule: false, Selected: { } selected } =>
                    named with { Expect = selected },
                Selector { Steps: { } steps, Expect: null } selector when ShapeOf(graph, node.Id, selector.Of, result, input) is { } shape &&
                                                                         ExpectOf(shape, selector.Selects, steps) is { } expect =>
                    selector with { Expect = expect },
                Call => Nested.With(argument, Fill),
                _ => argument,
            };
        }

        return filled;
    }

    /// <summary>
    /// A graph evaluated, and then filled as <see cref="Remembered(AppState)"/> fills the app's: for the assistants'
    /// tools, the examples and tests, which have no store. Functions' bodies are previewed as the store previews them:
    /// with their first call's inputs, or their defaults.
    /// </summary>
    public static async Task<Graph> Remembered(Graph graph, Evaluator evaluator, CancellationToken cancellationToken = default)
    {
        var (results, inputs) = await Evaluated(graph, evaluator, cancellationToken).ConfigureAwait(false);
        return Remembered(graph, results.GetValueOrDefault, (function, name) => inputs.GetValueOrDefault(function)?.GetValueOrDefault(name));
    }

    /// <summary>Every node's result, the graph's and each function's body's as previewed, and the inputs each function
    /// was previewed with (<see cref="PreviewInputs"/>).</summary>
    public static async Task<(IReadOnlyDictionary<NodeId, Value> Results, IReadOnlyDictionary<string, IReadOnlyDictionary<string, Value>> Inputs)> Evaluated(
        Graph graph, Evaluator evaluator, CancellationToken cancellationToken = default)
    {
        var calls = new System.Collections.Concurrent.ConcurrentDictionary<NodeId, CallInputs>();
        var results = new Dictionary<NodeId, Value>(await evaluator.Evaluate(graph, cancellationToken, null, c => calls[c.Node] = c).ConfigureAwait(false));
        var inputs = new Dictionary<string, IReadOnlyDictionary<string, Value>>(StringComparer.Ordinal);
        foreach (var function in graph.Functions)
        {
            var given = Tree.PreviewCall(graph, function.Id, null) is { } call && calls.TryGetValue(call, out var found) ? found.Inputs : null;
            inputs[function.Id] = PreviewInputs(function, given);
            foreach (var (id, value) in await evaluator.Preview(graph, function, given, cancellationToken).ConfigureAwait(false))
            {
                results[id] = value;
            }
        }

        return (results, inputs);
    }

    /// <summary>The inputs a function's body is previewed with, where each has a value: a call's, or the input's
    /// default. One with neither has nothing to preview with, and isn't here.</summary>
    public static IReadOnlyDictionary<string, Value> PreviewInputs(Function function, IReadOnlyDictionary<string, Value>? given)
    {
        var inputs = new Dictionary<string, Value>(StringComparer.Ordinal);
        foreach (var input in function.Inputs)
        {
            if ((given?.GetValueOrDefault(input.Name) ?? input.DefaultValue) is { } value)
            {
                inputs[input.Name] = value;
            }
        }

        return inputs;
    }

    // ----- In words

    /// <summary>Steps in words: "top edges", "edges › parallel to Z › the last group along X", "edges 3, 7 (by number)";
    /// and for a selector with no rule yet, "no edges chosen yet": never "all".</summary>
    public static string Describe(SelectorSteps? steps, SelectorOf of)
    {
        var what = of == SelectorOf.Edges ? "edges" : "faces";
        if (steps is null)
        {
            return $"no {what} chosen yet";
        }

        if (steps.Numbers is { } numbers)
        {
            return $"{what} {string.Join(", ", numbers)} (by number)";
        }

        switch (steps.Steps)
        {
            case []:
                return $"all {what}";
            case [GroupStep { Take: -1, Along: { } along }] when SelectorStep.AxisKey(along) == "Z":
                return $"top {what}";
            case [GroupStep { Take: 0, Along: { } along }] when SelectorStep.AxisKey(along) == "Z":
                return $"bottom {what}";
        }

        return string.Join(" › ", new[] { what }.Concat(steps.Steps.Select(Describe)));
    }

    public static string Describe(SelectorStep step) => step switch
    {
        TypeStep t => t.Is switch
        {
            GeomType.Line => "straight",
            GeomType.Circle => "circles",
            GeomType.Plane => "flat",
            _ => t.Is.ToString().ToLowerInvariant(),
        },
        ParallelStep p => $"parallel to {AxisName(p.To)}",
        GroupStep { Along: { } along } g => $"{Ordinal(g.Take)} along {AxisName(along)}",
        GroupStep g => (g.By, g.Take) switch
        {
            (ShapeKey.Length, 0) => "shortest",
            (ShapeKey.Length, -1) => "longest",
            (ShapeKey.Area, 0) => "smallest",
            (ShapeKey.Area, -1) => "largest",
            (ShapeKey.Radius, 0) => "smallest radius",
            (ShapeKey.Radius, -1) => "largest radius",
            _ => $"{Ordinal(g.Take)} by {g.By.ToString()!.ToLowerInvariant()}",
        },
        _ => step.Text,
    };

    /// <summary>The axis a step takes, as a maker reads it: X, Y or Z.</summary>
    public static string AxisName(Argument axis) => SelectorStep.AxisKey(axis) ?? "an axis";

    /// <summary>A group index in words: 0 "the first", -1 "the last", 2 "the 3rd", -2 "the 2nd from last".</summary>
    public static string Ordinal(int index) => index switch
    {
        0 => "the first",
        -1 => "the last",
        > 0 => $"the {Nth(index + 1)}",
        _ => $"the {Nth(-index)} from last",
    };

    private static string Nth(int n) => n.ToString(CultureInfo.InvariantCulture) + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });
}
