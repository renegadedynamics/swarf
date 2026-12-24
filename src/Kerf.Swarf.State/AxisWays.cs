using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// The way an axis taken from an edge or a face points, as the graph holds it (D10; <see cref="KeptWays"/> is the rule). An edge
/// given where an axis goes is written in as an Axis of an edge of its own, <c>axis.of-edge</c> with its Points, and a face as an
/// Axis of a face, so the way is one choice in the file that the maker sees, never one worked out afresh or remembered unseen.
/// <para>
/// Points is filled in the edit that picks the edge or the face (<see cref="Filled"/>, which every edit goes through, whoever
/// makes it): the way the line runs there and then, up, else towards +X, else +Y. It is kept when the model changes and when the
/// rule that finds the edge does; picking again says it anew. Where the shape isn't worked out yet, a pick's own memory of the
/// edge says it; and where nothing does (an edge of a function's input), the way is owed, and written in as soon as the edge is
/// known (<see cref="Known"/>), so a maker is never refused what they had no way to say. An axis a file came with that says no way
/// is refused, saying which ways there are. Place against's Axes in line turns a part by two round faces' axes, and keeps the way
/// of each the same, in two choices of its own.
/// </para>
/// </summary>
public static class AxisWays
{
    /// <summary>What an axis argument is taken from, where it is an Axis of an edge or of a face written in, and its Points (null
    /// where it has none); null for any other argument.</summary>
    public static (Argument From, Argument? Points)? Taken(Argument? argument) =>
        argument is Call c && BuiltIn.AxisFrom(c.Operation) is { } from && c.Arguments.TryGetValue(from, out var given)
            ? (given, c.Arguments.GetValueOrDefault(BuiltIn.AxisPoints)) : null;

    /// <summary>The way in an argument for Points: its key; null where there is none, or it is taken from another node.</summary>
    public static string? KeyOf(Argument? points) => points is Literal { Value: ChoiceValue { Choice: var way } } ? way : null;

    /// <summary>An axis taken from an edge or a face, written in.</summary>
    /// <param name="edge">Whether it is from an edge, else a face.</param>
    /// <param name="from">The selector, or what gives the edge or the face.</param>
    /// <param name="points">Which way it points; null where that isn't known yet.</param>
    public static Call Written(bool edge, Argument from, Argument? points)
    {
        var operation = edge ? BuiltIn.AxisOfEdgeId : BuiltIn.AxisOfFaceId;
        var input = BuiltIn.AxisFrom(operation)!;
        return new Call(operation, Registry.Default[operation].Version, points is null ? Node.Args((input, from)) : Node.Args((input, from), (BuiltIn.AxisPoints, points)));
    }

    /// <summary>A way as Points holds it.</summary>
    public static Literal Way(string key) => new(new ChoiceValue(key));

    /// <summary>
    /// The graph an edit made of a state's, with the way of each edge and face it gives where an axis goes written in beside it.
    /// Only what the edit gave: one a file came with is left as it is, refused, until the maker says.
    /// </summary>
    public static Graph Filled(AppState s, Graph after, Registry registry) => Edited(s, after, registry).Graph;

    /// <summary>The same, and what is owed a way after it (<see cref="AppState.WaysOwed"/>): each axis the edit gave an edge or a face
    /// that isn't known yet, beside those owed before. None is taken away: an undo may bring one back.</summary>
    public static (Graph Graph, IReadOnlyDictionary<(NodeId Node, string Input), Argument> Owed) Edited(AppState s, Graph after, Registry registry)
    {
        var owed = new Dictionary<(NodeId, string), Argument>();
        var changed = new List<Node>();
        foreach (var node in after.EveryNode())
        {
            var was = s.Graph.Find(node.Id)?.Node;
            if (ReferenceEquals(was, node) || was is not null && ReferenceEquals(was.Arguments, node.Arguments))
            {
                continue;
            }

            var arguments = node.Arguments;
            foreach (var (input, given) in node.Arguments)
            {
                if (BuiltIn.WayBeside(node.Operation, input) is { } points && !node.Arguments.ContainsKey(points) && Asked(node) &&
                    !(was is not null && Asked(was) && !was.Arguments.ContainsKey(points) && was.Arguments.GetValueOrDefault(input) is { } before && Selectors.SameButRemembered(given, before)))
                {
                    if (Picked(s, node.Id, given) is { } way)
                    {
                        arguments = arguments.SetItem(points, Way(way));
                    }
                    else
                    {
                        owed[(node.Id, input)] = given;
                    }
                }
            }

            if (BuiltIn.AxisFrom(node.Operation) is null && Commands.OperationOf(after, registry, node.Operation) is { } operation)
            {
                foreach (var p in operation.Parameters.Where(p => p.Kind == ValueKind.Axis))
                {
                    if (node.Arguments.TryGetValue(p.Name, out var given) &&
                        !(was?.Arguments.GetValueOrDefault(p.Name) is { } before && Selectors.SameButRemembered(given, before)) &&
                        Said(s, after, registry, node.Id, given) is var now)
                    {
                        arguments = ReferenceEquals(now, given) ? arguments : arguments.SetItem(p.Name, now);
                        if (Inner(now) is Call and var inner && Taken(inner) is (_, null) || now is NodeReference or PathReference or Input or LoopVariable && Chains.Gives(after, registry, node.Id, now) is not ValueKind.Axis)
                        {
                            owed[(node.Id, p.Name)] = now;
                        }
                    }
                }
            }

            if (!ReferenceEquals(arguments, node.Arguments))
            {
                changed.Add(node with { Arguments = arguments });
            }
        }

        return (changed.Count == 0 ? after : after.ReplaceAll(changed),
                owed.Count == 0 ? s.WaysOwed : new Dictionary<(NodeId, string), Argument>([.. s.WaysOwed.Where(o => !owed.ContainsKey(o.Key)), .. owed]));
    }

    /// <summary>
    /// A state whose results have just come, with the way of each edge and face it is owed (<see cref="AppState.WaysOwed"/>) written
    /// in where it is now known: a part of the edit that gave them, so no undo step, and in each graph of the history that holds one,
    /// as a selector's memory is filled (<see cref="Selectors.Filled(AppState, Func{Graph, Graph})"/>). The results shown stay those of
    /// the graph as it was, and it is worked out again. While one is still to come, what is refused for want of it is shown as being
    /// worked out, not as an error. The same state if nothing is owed.
    /// </summary>
    public static AppState Known(AppState s, Registry registry)
    {
        if (!ReferenceEquals(s.ResultsOf, s.Graph) ||
            !s.WaysOwed.Any(o => s.Graph.Find(o.Key.Node)?.Node is { } n && n.Arguments.GetValueOrDefault(o.Key.Input) is { } now && Selectors.SameButRemembered(now, o.Value) && PointsOf(n, o.Key.Input) is null))
        {
            return s;
        }

        if (s.Stale)
        {
            return s with { Results = Held(s.Results) }; // a selection may still be the one of the edit before
        }

        var known = new Dictionary<(NodeId Node, string Input), (Argument Owed, Func<Node, Node> Fill)>();
        foreach (var ((id, input), argument) in s.WaysOwed)
        {
            if (s.Graph.Find(id)?.Node is not { } node || !Selectors.SameButRemembered(node.Arguments.GetValueOrDefault(input), argument))
            {
                continue;
            }

            if (BuiltIn.WayBeside(node.Operation, input) is { } points)
            {
                if (!node.Arguments.ContainsKey(points) && Asked(node) && Picked(s, id, node.Arguments[input]) is { } way)
                {
                    known[(id, input)] = (argument, n => n.Arguments.ContainsKey(points) ? n : n.WithArgument(points, Way(way)));
                }
            }
            else if (node.Arguments[input] is var bare && Said(s, s.Graph, registry, id, bare) is var said && !ReferenceEquals(said, bare) && Taken(Inner(said)) is (_, { } its))
            {
                known[(id, input)] = (argument, n => Pointing(n, input, its));
            }
        }

        if (known.Count == 0)
        {
            return s.Evaluating ? s with { Results = Held(s.Results) } : s;
        }

        var filled = Selectors.Filled(s, graph =>
        {
            foreach (var ((id, input), (owed, fill)) in known)
            {
                if (graph.Find(id)?.Node is { } node && Selectors.SameButRemembered(node.Arguments.GetValueOrDefault(input), owed))
                {
                    graph = graph.Replace(fill(node));
                }
            }

            return graph;
        });
        return filled with { Results = Held(s.Results), ResultsOf = s.ResultsOf, Settled = s.Settled, Evaluating = true };
    }

    // Results without those refused for want of a way that is on its way, nor those not run for it.
    private static IReadOnlyDictionary<NodeId, Value> Held(IReadOnlyDictionary<NodeId, Value> results) =>
        results.Values.Any(v => v is ErrorValue { Code: KeptWays.BadAxis })
            ? results.Where(r => r.Value is not ErrorValue { Code: KeptWays.BadAxis or ErrorValue.NotRunCode }).ToDictionary(r => r.Key, r => r.Value) : results;

    /// <summary>
    /// A state whose edit gave an input the edge or the face it already had, with nothing said of its way: given again is picked again,
    /// so the way is written in, or owed. The same state for any other.
    /// </summary>
    public static AppState GivenAgain(AppState s, NodeId id, string parameter)
    {
        if (s.Graph.Find(id)?.Node is not { } node || node.Arguments.GetValueOrDefault(parameter) is not { } given ||
            Commands.OperationOf(s.Graph, Registry.Default, node.Operation)?.Parameter(parameter) is not { } p)
        {
            return s;
        }

        var from = BuiltIn.WayBeside(node.Operation, parameter) is { } beside ? !node.Arguments.ContainsKey(beside) && Asked(node) ? given : null
            : p.Kind != ValueKind.Axis ? null
            : Inner(given) is var inner && Taken(inner) is var (taken, points) ? points is null ? taken : null
            : Bare(s, id, inner) is null ? null : inner;
        return from is null ? s
            : Picked(s, id, from) is { } way ? Point(s, id, parameter, way)
            : s with { WaysOwed = new Dictionary<(NodeId, string), Argument>(s.WaysOwed) { [(id, parameter)] = given } };
    }

    // The axis itself where one is moved to go through a point, whose way is the same; the argument itself for any other.
    private static Argument? Inner(Argument? argument) =>
        argument is Call { Operation: PlaneArguments.AxisThrough } c && c.Arguments.GetValueOrDefault("axis") is { } axis ? axis : argument;

    // An argument with the axis in it (Inner) another.
    private static Argument Outer(Argument was, Argument axis) =>
        was is Call { Operation: PlaneArguments.AxisThrough } c && c.Arguments.ContainsKey("axis") ? c with { Arguments = c.Arguments.SetItem("axis", axis) } : axis;

    // Whether the way of the faces a node is given is asked at all: of Place against's, for Axes in line alone.
    private static bool Asked(Node node) =>
        node.Operation != BuiltIn.PlaceAgainst || node.Arguments.GetValueOrDefault("how") is Literal { Value: ChoiceValue { Choice: "axes" } };

    // An axis argument with its way said, where it is taken from an edge or a face and has none: the same argument for any other.
    private static Argument Said(AppState s, Graph after, Registry registry, NodeId node, Argument argument)
    {
        switch (argument)
        {
            case Call { Operation: PlaneArguments.AxisThrough } c when c.Arguments.TryGetValue("axis", out var inner):
                return Said(s, after, registry, node, inner) is var said && ReferenceEquals(said, inner) ? c : c with { Arguments = c.Arguments.SetItem("axis", said) };
            case Call c when Taken(c) is (var from, null):
                return Picked(s, node, from) is { } known ? c with { Arguments = c.Arguments.SetItem(BuiltIn.AxisPoints, Way(known)) } : c;
            case Selector selector:
                return Written(selector.Selects == Selects.Edges, selector, Picked(s, node, selector) is { } way ? Way(way) : null);
            case NodeReference or PathReference or Input or LoopVariable when Chains.Gives(after, registry, node, argument) is (ValueKind.Edges or ValueKind.Faces) and var gives:
                return Written(gives == ValueKind.Edges, argument, Picked(s, node, argument) is { } its ? Way(its) : null);
            default:
                return argument;
        }
    }

    /// <summary>
    /// The way an edge or a face is given when it is picked, from the shape as a state shows it now: a selector's, whether the state
    /// has worked that out already or it is only now being written, or what a node gives. Null where it isn't known.
    /// </summary>
    public static string? Picked(AppState s, NodeId node, Argument from) =>
        Planes.PickedWay(Now(s, node, from) ?? (from is Selector { Steps: not null } selector ? Selected(s, node, selector) : null)) ??
        // Not worked out yet: a pick remembers the edge or the face as it was on the shape it was made on.
        (from is Selector { Expect: { Count: 1 } then } && (then.Line ?? then.FrameNormal) is [var x, var y, var z] ? KeptWays.Picked(new Kerf.Geometry.Vector3D(x, y, z)) : null);

    /// <summary>The edges or the faces an axis is taken from, as they were last worked out; null where they aren't.</summary>
    public static Value? Now(AppState s, NodeId node, Argument from) => from is Selector selector ? Selectors.Selection(s, node, selector) : Given(s, node, from);

    // What a selector not yet in the graph selects, of its shape as the state shows it.
    private static Value? Selected(AppState s, NodeId node, Selector selector)
    {
        if ((Given(s, node, selector.Of) is var given && given is GroupValue { Shape: { } shape } ? shape : given) is not { } of || Shown.ShapeOf(of) is not { } model)
        {
            return null;
        }

        try
        {
            var steps = selector.Steps!.On(model, selector.Of);
            return steps.IsWrittenIn ? BuiltIn.Select(model, selector.Selects, steps) : null;
        }
        catch (SelectorException)
        {
            return null; // the selector's own error says why
        }
    }

    // A reference's result, seen from a node, which may be one the edit is only now adding.
    private static Value? Given(AppState s, NodeId node, Argument argument) =>
        argument is NodeReference or PathReference && References.Resolve(s.Graph, argument) is { Left.Count: 0 } reached
            ? s.ResultOf(s.Graph.Find(node) is null ? reached.Target : Tree.Meant(s.Graph, node, reached.Target) ?? reached.Target)
            : null;

    /// <summary>
    /// A node one of whose inputs is about to be picked again: an axis's way that was kept is let go, to be said anew by the edit
    /// from what is picked. The same node where the input is no such axis.
    /// </summary>
    public static Node PickedAnew(Node node, string? parameter) =>
        parameter is null ? node
        : BuiltIn.WayBeside(node.Operation, parameter) is { } beside ? node with { Arguments = node.Arguments.Remove(beside) }
        : node.Arguments.GetValueOrDefault(parameter) is { } given && Inner(given) is Call c && Taken(c) is not null ? node.WithArgument(parameter, Outer(given, c with { Arguments = c.Arguments.Remove(BuiltIn.AxisPoints) }))
        : node;

    /// <summary>What says which way the axis in one of a node's inputs points: its Points; null where it has none.</summary>
    public static Argument? PointsOf(Node node, string? parameter) =>
        parameter is null ? null
        : BuiltIn.WayBeside(node.Operation, parameter) is { } beside ? node.Arguments.GetValueOrDefault(beside)
        : Taken(Inner(node.Arguments.GetValueOrDefault(parameter)))?.Points;

    /// <summary>A node with the axis in one of its inputs pointing a way, where it is taken from an edge or a face.</summary>
    public static Node Pointing(Node node, string? parameter, Argument points) =>
        parameter is null ? node
        : BuiltIn.WayBeside(node.Operation, parameter) is { } beside ? node.WithArgument(beside, points)
        : node.Arguments.GetValueOrDefault(parameter) is not { } given ? node
        : Inner(given) switch
        {
            Call c when Taken(c) is not null => node.WithArgument(parameter, Outer(given, c with { Arguments = c.Arguments.SetItem(BuiltIn.AxisPoints, points) })),
            Selector selector => node.WithArgument(parameter, Outer(given, Written(selector.Selects == Selects.Edges, selector, points))),
            _ => node,
        };

    /// <summary>
    /// The ways the inspector offers for the axis in one of a node's inputs: the one it has turned round, while that can be told; or,
    /// where it has none or it no longer can be, the way it would be given if it were picked now. Null where there is none to offer
    /// (an axis that isn't taken from an edge or a face, or whose edge isn't worked out).
    /// </summary>
    public static (string Way, bool Turns)? Offered(AppState s, Node node, string parameter)
    {
        var argument = Inner(node.Arguments.GetValueOrDefault(parameter));
        var taken = Taken(argument);
        var points = taken?.Points;
        if ((taken?.From ?? (Bare(s, node.Id, argument) is null ? null : argument)) is not { } from || points is not null && KeyOf(points) is null)
        {
            return null; // no such axis, or its way comes from another node, which is where it is changed
        }

        return KeyOf(points) is { } way && PlaneArguments.Derived(s, node.Id, argument) is not null ? (KeptWays.Other(way), true)
            : Picked(s, node.Id, from) is { } now ? (now, false) : null;
    }

    /// <summary>Points the axis in one of a node's inputs a way (<see cref="Offered"/>).</summary>
    public static AppState Point(AppState s, NodeId id, string parameter, string way)
    {
        if (s.Graph.Find(id) is not { Node: var node })
        {
            return s;
        }

        var now = BuiltIn.WayBeside(node.Operation, parameter) is null && node.Arguments.GetValueOrDefault(parameter) is { } given && Inner(given) is { } bare && Bare(s, id, bare) is { } edge
            ? node.WithArgument(parameter, Outer(given, Written(edge, bare, Way(way)))) : Pointing(node, parameter, Way(way));
        // One remembered before a selection's line was (a file from before), and otherwise what it was: remembered with it, as the maker
        // is saying which way it runs, and is not to be asked again.
        if (Selectors.In(now, parameter) is { Expect: { Line: null } then } picked && Now(s, id, picked) switch { EdgesValue e => e.Now, FacesValue f => f.Now, _ => null } is { Line: { } line } selects &&
            (then with { Line = line }).Equals(selects) && Selectors.With(now, parameter, Selectors.Make(picked.Selects, picked.Steps, picked.Of, selects)) is { } remembered)
        {
            now = remembered;
        }

        return ReferenceEquals(now, node) ? s : Commands.Edit(s, s.Graph.Replace(now));
    }

    // Whether an argument given for an axis is an edge (else a face) with nothing said of its way: a selector, or what a node gave,
    // as a file written by hand can hold one, or a node that gave something else when it was joined up. Null where it is neither.
    private static bool? Bare(AppState s, NodeId node, Argument? argument) => argument switch
    {
        Selector selector => selector.Selects == Selects.Edges,
        NodeReference or PathReference => Now(s, node, argument) switch { EdgesValue => true, FacesValue => false, _ => null },
        _ => null,
    };
}
