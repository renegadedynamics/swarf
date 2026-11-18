using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// A sketch's open curves (docs/sketch-nodes.md, decision 2): the edges that are no face's, kept beside its faces. A
/// sketch of nothing else is a path, which Sweep follows.
/// </summary>
public static class Paths
{
    /// <summary>The sketch's edges that bound no face.</summary>
    public static IReadOnlyList<Edge> LooseOf(Sketch sketch) => Found.GetValue(sketch, s =>
    {
        var bounding = s.Faces().SelectMany(f => f.Edges()).ToList();
        return [.. s.Edges().Where(e => !bounding.Any(b => b.IsSame(e)))];
    });

    // Kept for each sketch, which is immutable: the output column asks on every redraw.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Sketch, IReadOnlyList<Edge>> Found = [];

    /// <summary>The same, as C# over a Kerf sketch written as <paramref name="sketch"/>, for the export.</summary>
    public static string CSharp(string sketch) =>
        $"{sketch}.Edges().Where(e => !{sketch}.Faces().SelectMany(f => f.Edges()).Any(b => b.IsSame(e)))";
}
