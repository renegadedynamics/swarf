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

    /// <summary>The node that gives a part's shape, and the shape as it gives it: where what is picked on the part is made. Null where no
    /// one node does (<see cref="Problem"/>), or the part isn't made.</summary>
    public static (NodeId Node, ModelShape Shape)? Shape(AppState s, NodeId part)
    {
        if (s.Graph.Find(part)?.Node is not { Operation: Flow.Part } node || s.ResultOf(part) is not PlacedValue placed ||
            AssemblyShapes.Of(s.Graph, node).Node is not { } from || Shown.ShapeOf(placed.Shape) is not { } drawn)
        {
            return null;
        }

        // A group gives its last shape, which that node made; never another shape than the one placed, whatever the graph says.
        var (made, shape) = Shown.WholeOf(s, from) is { IsWhole: false } group ? (group.Node, group.Shape) : (from, Shown.ShapeOf(s.ResultOf(from)));
        return ReferenceEquals(shape, drawn) && s.Graph.Contains(made) ? (made, drawn) : null;
    }

    /// <summary>Why nothing can be made from picks on a part whose shape no one node gives.</summary>
    public static string Problem(AppState s, NodeId part)
    {
        var name = s.Graph.Find(part)?.Node.Name ?? "This part";
        return s.ResultOf(part) is not PlacedValue ? $"{name} isn't made, so nothing can be made from what is picked on it."
            : $"{name}'s shape is made by a loop, a list or a function, so there is no one step to add this to. Add it where the shape is made.";
    }

    /// <summary>That, as why an add was refused.</summary>
    public static string Refusal(string problem) => $"Nothing was added: {problem}";

    /// <summary>
    /// The state as it would be with the same picks on the part's shape and its node selected: what an add begins from, so it goes where one on
    /// the shape itself goes. As it was where nothing is picked on a part. With no node to go to, null, and <paramref name="problem"/> says why.
    /// </summary>
    public static AppState? OnShape(AppState s, out string? problem)
    {
        problem = null;
        if (s.Choosing is not null || s.Picked.Select(p => p.Item).Distinct().ToList() is not [var item] || new NodeId(item) is var part && !IsPart(s, part))
        {
            return s;
        }

        if (Shape(s, part) is not { } made)
        {
            problem = Problem(s, part);
            return null;
        }

        var picks = (PickList.Ordered(s.Picked) ?? [.. s.Picked]).Select(p => p with { Item = made.Node.Value });
        return Commands.Pick(Commands.Select(s, made.Node), new PickList(picks));
    }

    /// <summary>A place on a part as it stands, where it is on the shape as it was drawn.</summary>
    public static System.Numerics.Vector3 AsDrawn(AppState s, NodeId part, System.Numerics.Vector3 at)
    {
        if (s.ResultOf(part) is not PlacedValue placed)
        {
            return at;
        }

        var (x, y, z) = RigidTransform.Of(placed.Place.Inverted()).Apply((at.X, at.Y, at.Z));
        return new((float)x, (float)y, (float)z);
    }
}
