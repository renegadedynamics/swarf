using System.Runtime.CompilerServices;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Scene;

/// <summary>
/// Which of a result's bodies (its solids, in Kerf's order) each of its faces, edges and vertices belongs to, numbered
/// as the item numbers them (C17), so the viewer can colour each body and hide one without the item, and so its
/// numbering, being split. A shape that isn't a part of several solids is one body.
/// </summary>
public sealed class BodyMap
{
    private static readonly ConditionalWeakTable<ModelShape, BodyMap> Known = new();

    private BodyMap(int count, int[] faces, int[] edges, int[] vertices) => (Count, Faces, Edges, Vertices) = (count, faces, edges, vertices);

    /// <summary>How many bodies: at least one.</summary>
    public int Count { get; }

    /// <summary>Each face's body, by the face's number in the shape.</summary>
    public int[] Faces { get; }

    /// <summary>Each edge's body.</summary>
    public int[] Edges { get; }

    /// <summary>Each vertex's body.</summary>
    public int[] Vertices { get; }

    /// <summary>The body an element belongs to; 0 for a number past the end (one body, or a stale number).</summary>
    public int Of(ElementKind kind, int index)
    {
        var of = kind switch
        {
            ElementKind.Face => Faces,
            ElementKind.Edge => Edges,
            _ => Vertices,
        };
        return index >= 0 && index < of.Length ? of[index] : 0;
    }

    /// <summary>How many bodies a shape has: its solids, for a part of more than one; else one. Cheap: worked out once a
    /// shape, with the rest of its map.</summary>
    public static int CountOf(ModelShape shape) => Of(shape).Count;

    /// <summary>A shape's map, worked out once for it (found by Kerf's sameness of subshapes, not their place in a list).</summary>
    public static BodyMap Of(ModelShape shape) => Known.GetValue(shape, Make);

    private static BodyMap Make(ModelShape shape)
    {
        if (shape is not Part part || part.Solids() is not { Count: > 1 } solids)
        {
            return new BodyMap(1, new int[shape.Faces().Count], new int[shape.Edges().Count], new int[shape.Vertices().Count]);
        }

        var face = new Dictionary<Shape, int>(ShapeComparer.Same);
        var edge = new Dictionary<Shape, int>(ShapeComparer.Same);
        var vertex = new Dictionary<Shape, int>(ShapeComparer.Same);
        for (var i = 0; i < solids.Count; i++)
        {
            Shape solid = solids[i];
            foreach (var f in solid.Faces())
            {
                face.TryAdd(f.AsShape(), i);
            }

            foreach (var e in solid.Edges())
            {
                edge.TryAdd(e.AsShape(), i);
            }

            foreach (var v in solid.Vertices())
            {
                vertex.TryAdd(v.AsShape(), i);
            }
        }

        // What isn't in any solid (a loose face or edge in the part) counts with the first body.
        static int[] Numbered<T>(ShapeList<T> all, Dictionary<Shape, int> body) where T : IShape =>
            [.. all.Select(x => body.GetValueOrDefault(x.AsShape()))];
        return new BodyMap(solids.Count, Numbered(part.Faces(), face), Numbered(part.Edges(), edge), Numbered(part.Vertices(), vertex));
    }
}
