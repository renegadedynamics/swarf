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
/// rule that finds the edge does; picking again says it anew. Where the shape isn't worked out yet, nothing is filled in, and the
/// axis is refused, saying which ways there are. Place against's Axes in line turns a part by two round faces' axes, and keeps the way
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
    public static Graph Filled(AppState s, Graph after, Registry registry)
    {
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
                    !(was is not null && Asked(was) && !was.Arguments.ContainsKey(points) && was.Arguments.GetValueOrDefault(input) is { } before && Selectors.SameButRemembered(given, before)) &&
                    Picked(s, node.Id, given) is { } way)
                {
                    arguments = arguments.SetItem(points, Way(way));
                }
            }

            if (BuiltIn.AxisFrom(node.Operation) is null && Commands.OperationOf(after, registry, node.Operation) is { } operation)
            {
                foreach (var p in operation.Parameters.Where(p => p.Kind == ValueKind.Axis))
                {
                    if (node.Arguments.TryGetValue(p.Name, out var given) &&
                        !(was?.Arguments.GetValueOrDefault(p.Name) is { } before && Selectors.SameButRemembered(given, before)) &&
                        Said(s, after, registry, node.Id, given) is var now && !ReferenceEquals(now, given))
                    {
                        arguments = arguments.SetItem(p.Name, now);
                    }
                }
            }

            if (!ReferenceEquals(arguments, node.Arguments))
            {
                changed.Add(node with { Arguments = arguments });
            }
        }

        return changed.Count == 0 ? after : after.ReplaceAll(changed);
    }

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
        Planes.PickedWay(Now(s, node, from) ?? (from is Selector { Steps: not null } selector ? Selected(s, node, selector) : null));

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
        : node.Arguments.GetValueOrDefault(parameter) is Call c && Taken(c) is not null ? node.WithArgument(parameter, c with { Arguments = c.Arguments.Remove(BuiltIn.AxisPoints) })
        : node;

    /// <summary>What says which way the axis in one of a node's inputs points: its Points; null where it has none.</summary>
    public static Argument? PointsOf(Node node, string? parameter) =>
        parameter is null ? null
        : BuiltIn.WayBeside(node.Operation, parameter) is { } beside ? node.Arguments.GetValueOrDefault(beside)
        : Taken(node.Arguments.GetValueOrDefault(parameter))?.Points;

    /// <summary>A node with the axis in one of its inputs pointing a way, where it is taken from an edge or a face.</summary>
    public static Node Pointing(Node node, string? parameter, Argument points) =>
        parameter is null ? node
        : BuiltIn.WayBeside(node.Operation, parameter) is { } beside ? node.WithArgument(beside, points)
        : node.Arguments.GetValueOrDefault(parameter) switch
        {
            Call c when Taken(c) is not null => node.WithArgument(parameter, c with { Arguments = c.Arguments.SetItem(BuiltIn.AxisPoints, points) }),
            Selector selector => node.WithArgument(parameter, Written(selector.Selects == Selects.Edges, selector, points)),
            _ => node,
        };

    /// <summary>
    /// The ways the inspector offers for the axis in one of a node's inputs: the one it has turned round, while that can be told; or,
    /// where it has none or it no longer can be, the way it would be given if it were picked now. Null where there is none to offer
    /// (an axis that isn't taken from an edge or a face, or whose edge isn't worked out).
    /// </summary>
    public static (string Way, bool Turns)? Offered(AppState s, Node node, string parameter)
    {
        var argument = node.Arguments.GetValueOrDefault(parameter);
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

        var now = BuiltIn.AxisFrom(node.Operation) is null && node.Arguments.GetValueOrDefault(parameter) is { } bare && Bare(s, id, bare) is { } edge ? node.WithArgument(parameter, Written(edge, bare, Way(way))) : Pointing(node, parameter, Way(way));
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
