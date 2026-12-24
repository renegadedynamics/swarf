using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.State;

/// <summary>
/// Picks on a part of an assembly (step 16 of docs/kerf-features.md). A part is a shape made elsewhere, in its place, and nothing is made from
/// the placed copy: what is made from a pick on it goes on the shape itself, so every part of that shape has it. The picks are the
/// same numbers there, as a shape put somewhere else keeps the order of its faces, edges and vertices (Kerf 0.12.1), but the rule
/// for them is found on the shape as it was drawn: "the top faces" of a part turned over are its shape's bottom ones.
/// </summary>
public static class PartPicks
{
    /// <summary>Whether a node is a part of an assembly.</summary>
    public static bool IsPart(AppState s, NodeId id) => s.Graph.Find(id)?.Node.Operation == Flow.Part;

    /// <summary>The part an item of the view is: the part's own node, or, for one a call or a loop made, the node named at the end of its id; null
    /// for anything else.</summary>
    public static NodeId? PartAt(AppState s, string item) =>
        new NodeId(item[(item.LastIndexOf('/') + 1)..]) is var id && IsPart(s, id) ? id : null;

    /// <summary>
    /// The Part nodes that lead to what an item of the view is (C36): the shown assembly's own part first, and the one whose shape it is last; one
    /// for a part that is one shape. None for anything else.
    /// </summary>
    public static IReadOnlyList<NodeId> WayOf(AppState s, string item) =>
        [.. item.Split('/').Select(i => new NodeId(i)).Reverse().TakeWhile(id => IsPart(s, id)).Reverse()];

    /// <summary>The part whose shape an item of the view is, where the assembly it is shown in is itself in the graph, not given by a call or a loop.</summary>
    public static NodeId? Direct(AppState s, string item) => WayOf(s, item) is { Count: > 0 } way && string.Join("/", way.Select(n => n.Value)) == item ? way[^1] : null;

    /// <summary>What an item of the view is in the assembly it is shown in: its whole name and its place there; null for anything else, and
    /// while the assembly isn't made.</summary>
    public static AssemblyLeaf? Leaf(AppState s, string item) =>
        Direct(s, item) is not null && s.Graph.Find(WayOf(s, item)[0]) is { Owners: [.., var (owner, _)] } && s.ResultOf(owner.Id) is AssemblyValue assembly
            ? assembly.Every.FirstOrDefault(l => l.Id == item) : null;

    /// <summary>What a pick's item is called: a part by its whole way ("left hinge.pin"), any other node as it is.</summary>
    public static string Called(AppState s, string item) => Leaf(s, item)?.Part.Name ?? Tree.Label(s.Graph, WayOf(s, item) is { Count: > 0 } way ? way[^1] : new NodeId(item));

    /// <summary>The node that gives a part's shape, and the shape as it gives it: where what is picked on the part is made. Null where no
    /// one node does, or a step after it wouldn't be what the part places (<see cref="Problem"/>), or the part isn't made.</summary>
    public static (NodeId Node, ModelShape Shape)? Shape(AppState s, NodeId part)
    {
        if (s.Graph.Find(part)?.Node is not { Operation: Flow.Part } node || s.ResultOf(part) is not PlacedValue placed ||
            AssemblyShapes.Of(s.Graph, node).Node is not { } from || Shown.ShapeOf(placed.Shape) is not { } drawn)
        {
            return null;
        }

        // A group gives its last shape, which that node made; never another shape than the one placed, whatever the graph says. A node
        // switched off gives what it hands on, and a step after it works on that.
        var (made, shape) = Shown.WholeOf(s, from) is { IsWhole: false } group ? (group.Node, group.Shape) : (from, Shown.ShapeOf(OffValue.Shown(s.ResultOf(from))));
        return ReferenceEquals(shape, drawn) && s.Graph.Find(made) is not null && ListOf(s, made) is null ? (made, drawn) : null;
    }

    // The list a node is an item of: a step after it there would be one more item, not that one changed.
    private static NodeId? ListOf(AppState s, NodeId id) => s.Graph.Find(id) is { Owners: [.., var (owner, _)] } && owner.Operation == Flow.List ? owner.Id : null;

    /// <summary>Why nothing can be made from picks on a part whose shape no one node gives.</summary>
    public static string Problem(AppState s, NodeId part)
    {
        var name = s.Graph.Find(part)?.Node is { } node ? Telling.Name(s.Graph, node.Id) : "This part";
        return s.ResultOf(part) switch
        {
            OffValue => $"{name}, or the shape it places, is suppressed, so there is nothing to work on. Unsuppress it first.",
            PlacedValue { Inner: not null } =>
                $"{name} is an assembly{(AssemblyShapes.Inner(s.Graph, s.Graph[part]) is { } inner ? $", {Telling.Name(s.Graph, inner.Id)}" : "")}, not one shape. Pick on one of its parts, or select one there, to work on that part's shape.",
            PlacedValue when AssemblyShapes.Of(s.Graph, s.Graph[part]).Node is { } made && ListOf(s, made) is { } list =>
                $"{name}'s shape is an item of a list, {Telling.Name(s.Graph, list)}, and a step added there would be one more item. " +
                "Make the shape above the list, with this step after it, and put the finished one in the list.",
            PlacedValue when s.Graph[part].Arguments.GetValueOrDefault("shape") is Input input =>
                $"{name}'s shape is the function's own input, {input.Name}, so there is no step here to add this to. Add one above the assembly that works on that input, and place what it gives.",
            PlacedValue => MadeElsewhere(s, part),
            null => $"{name} is still being worked out, so its shape isn't known yet. Try again once it is.",
            _ => $"{name} isn't made, so nothing can be made from it.",
        };
    }

    /// <summary>Why, where a loop, a list or a function makes it.</summary>
    public static string MadeElsewhere(AppState s, NodeId part) =>
        $"{Telling.Name(s.Graph, part)}'s shape is made by a loop, a list or a function, so there is no one step to add this to. Add it where the shape is made.";

    /// <summary>That, as why an add was refused.</summary>
    public static string Refusal(string problem) => $"Nothing was added: {problem}";

    /// <summary>A place on a part as it stands, where it is on the shape as it was drawn.</summary>
    public static System.Numerics.Vector3 AsDrawn(AppState s, string item, System.Numerics.Vector3 at)
    {
        if ((Leaf(s, item)?.Part.Placed ?? s.ResultOf(new NodeId(item)) as PlacedValue) is not { } placed)
        {
            return at;
        }

        var (x, y, z) = RigidTransform.Of(placed.Place.Inverted()).Apply((at.X, at.Y, at.Z));
        return new((float)x, (float)y, (float)z);
    }
}
