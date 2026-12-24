using System.Runtime.CompilerServices;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Topology;

namespace Kerf.Swarf.App;

// One element in a few measured words, and its neighbours (pick by keys, piece C): what the list of faces, edges and
// vertices, the list under the pointer, the keyboard pointer's words and a screen reader all say of a face, an edge or a
// vertex, from one place, so they never say it differently.
public static partial class Measuring
{
    // Per shape, worked out once and kept while the shape lives: its elements as Kerf numbers them, their index by identity,
    // the topology's ancestors, and each element's words once asked for.
    private sealed class ElementCache(ModelShape shape)
    {
        public readonly Lazy<IReadOnlyList<Shape>> Faces = new(() => [.. shape.Faces().Select(f => f.AsShape())]);
        public readonly Lazy<IReadOnlyList<Shape>> Edges = new(() => [.. shape.Edges().Select(e => e.AsShape())]);
        public readonly Lazy<IReadOnlyList<Shape>> Vertices = new(() => [.. shape.Vertices().Select(v => v.AsShape())]);
        public readonly Lazy<ShapeGraph?> Graph = new(() => shape.IsEmpty ? null : ShapeGraph.Of(shape.Shape));
        public readonly Dictionary<(ElementKind, int, string), (string Words, string? Why)> Words = [];
        private readonly Dictionary<ElementKind, Dictionary<Shape, int>> _index = [];

        public IReadOnlyList<Shape> Of(ElementKind kind) => kind switch
        {
            ElementKind.Face => Faces.Value,
            ElementKind.Edge => Edges.Value,
            _ => Vertices.Value,
        };

        public int IndexOf(ElementKind kind, Shape s)
        {
            if (!_index.TryGetValue(kind, out var map))
            {
                map = new Dictionary<Shape, int>(ShapeComparer.Same);
                var all = Of(kind);
                for (var i = 0; i < all.Count; i++)
                {
                    map.TryAdd(all[i], i);
                }

                _index[kind] = map;
            }

            return map.TryGetValue(s, out var j) ? j : -1;
        }
    }

    private static readonly ConditionalWeakTable<ModelShape, ElementCache> Elements = new();

    private static ElementCache CacheOf(ModelShape shape) => Elements.GetValue(shape, s => new ElementCache(s));

    /// <summary>How many elements of a kind a shape has, as the view numbers them.</summary>
    public static int Count(ModelShape shape, ElementKind kind) => CacheOf(shape).Of(kind).Count;

    /// <summary>
    /// One element in a few measured words, from the exact shape (C25), without the element's own name: "flat, 40 × 20 mm,
    /// facing up", "round, Ø6 mm", "line, 40 mm", "circle, Ø6 mm", "at (40, 20, 10) mm". Worked out once for the shape and
    /// kept; where Kerf can't measure it, the kind alone and why, never a number that might be wrong.
    /// </summary>
    public static string ElementWords(ModelShape shape, ElementKind kind, int index, Settings settings) => Said(shape, kind, index, settings).Words;

    /// <summary>Why an element isn't measured, in Kerf's own words, where it isn't (for the row's help, never its name); else
    /// null.</summary>
    public static string? ElementWhyNot(ModelShape shape, ElementKind kind, int index, Settings settings) => Said(shape, kind, index, settings).Why;

    private static (string Words, string? Why) Said(ModelShape shape, ElementKind kind, int index, Settings settings)
    {
        var cache = CacheOf(shape);
        var key = (kind, index, settings.Length.Key);
        if (cache.Words.TryGetValue(key, out var said))
        {
            return said;
        }

        said = Core.Values.MeshValue.IsMesh(shape)
            ? ("a mesh: its faces aren't measured one by one", null) // as Measure says it: a mesh's triangles have no surface
            : Describe(cache, kind, index, settings);
        cache.Words[key] = said;
        return said;
    }

    /// <summary>An element named and described: "face 3: flat, 40 × 20 mm, facing up".</summary>
    public static string NamedWords(ModelShape shape, ElementKind kind, int index, Settings settings) =>
        $"{KindName(kind)} {index}: {ElementWords(shape, kind, index, settings)}";

    /// <summary>An element's kind as words name it: face, edge, vertex.</summary>
    public static string KindName(ElementKind kind) => kind switch
    {
        ElementKind.Face => "face",
        ElementKind.Edge => "edge",
        _ => "vertex",
    };

    private static (string Words, string? Why) Describe(ElementCache cache, ElementKind kind, int index, Settings settings)
    {
        var all = cache.Of(kind);
        if (index < 0 || index >= all.Count)
        {
            return ("not on the shape as it is now", null);
        }

        string L(double mm) => Length(settings, mm);
        try
        {
            // An element Kerf can't bound even loosely (a face reaching the whole space, or a box Kerf refused, C32) has no
            // length or area to trust: said, never a figure of 1e100, with Kerf's reason as the row's help where it gave
            // one. Read inside the catch, so a bug in Kerf at the box is said in the row as Kerf's, as below.
            if (Boxes.Enclosure(all[index]) is { IsKnown: false } unknown)
            {
                // In the seam's words: a box Kerf refused isn't one it can't bound (C32).
                return (unknown.IsRefused ? $"not measured: Kerf refused to work out this {KindName(kind)}'s box" : $"not measured: Kerf can't bound this {KindName(kind)}",
                    Core.Values.InWords.Kerfs(unknown.Fallback?.Message, settings.Length));
            }

            switch (Classify(all[index], kind, index))
            {
                case Corner c:
                    return ($"at {Point(c.At, settings)}", null);
                case Straight s:
                    return ($"line, {L(s.Direction.Length)}{Along(s.Direction)}", null);
                case Round { IsFace: false } r:
                {
                    var length = r.Shape.As<Edge>().Length;
                    var whole = Math.Abs(length / r.Radius - 2 * Math.PI) < 1e-6;
                    return (whole ? $"circle, {Kerf.Swarf.State.SketchView.DiameterMark}{L(2 * r.Radius)}"
                        : $"arc, {Kerf.Swarf.State.SketchView.DiameterMark}{L(2 * r.Radius)}, {L(length)} long", null);
                }

                case Round r:
                    return ($"round, {Kerf.Swarf.State.SketchView.DiameterMark}{L(2 * r.Radius)}", null);
                case Flat f:
                {
                    // Its outline's sides where it's four at right angles, else its area; and its holes, as Measure's title
                    // says them.
                    var face = f.Shape.As<Face>();
                    var size = Outline(face, settings) is { Label: "Size" } outline ? string.Join(" × ", outline.Figures.Select(x => x.Text)) : Area(settings, face.Area);
                    var holes = face.InnerWires().Count;
                    return ($"flat, {size}{(holes == 0 ? "" : holes == 1 ? ", with a hole" : $", with {holes} holes")}{Facing(f.Normal)}", null);
                }

                default:
                    return (all[index].TryAs<Edge>(out var edge) ? $"{Plain(edge.GeometryKind)}, {L(edge.Length)} long"
                        : all[index].TryAs<Face>(out var other) ? $"{Plain(other.GeometryKind)}, {Area(settings, other.Area)}"
                        : "not measured", null);
            }
        }
        catch (Exception e) when (Core.KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException, out var threw))
        {
            // Said as Kerf couldn't measure it: never a number that might be wrong, and never an exception's text read out;
            // Kerf's own reason is the row's help, for whoever asks. A bug in Kerf is said as Kerf's (C10), with its code, so
            // Report a problem… is offered under it, as Measure says it.
            return threw == Core.KerfThrew.Bug
                ? ($"not measured: Kerf met a fault of its own measuring this {KindName(kind)}, a bug in Kerf ({Core.KerfFaults.Fault})", Core.Values.InWords.Kerfs(e.Message, settings.Length))
                : ($"not measured: Kerf couldn't measure this {KindName(kind)}", Core.Values.InWords.Kerfs(e.Message, settings.Length));
        }
    }

    /// <summary>An element's kind of surface or curve in one word, needing no measuring (what the list's search finds by):
    /// a face "flat", "round", "cone"; an edge "line", "circle", "spline"; a vertex "vertex".</summary>
    public static string SurfaceWord(ModelShape shape, ElementKind kind, int index)
    {
        var all = CacheOf(shape).Of(kind);
        if (index < 0 || index >= all.Count)
        {
            return "";
        }

        return all[index] switch
        {
            var s when s.TryAs<Face>(out var face) => face.GeometryKind switch { GeometryKind.Plane => "flat", GeometryKind.Cylinder => "round", var t => Plain(t) },
            var s when s.TryAs<Edge>(out var edge) => edge.GeometryKind switch { GeometryKind.Line => "line", GeometryKind.Circle => "circle", var t => Plain(t) },
            _ => "vertex",
        };
    }

    // A kind of surface or curve without its article: "spline", "cone".
    private static string Plain(GeometryKind type) => Words(type) is var w && w.StartsWith("a ", StringComparison.Ordinal) ? w[2..] : w.StartsWith("an ", StringComparison.Ordinal) ? w[3..] : w;

    // Which way a flat face faces, where it's along an axis: "facing up", "facing +X"; nothing where it isn't.
    private static string Facing(V normal)
    {
        var n = normal.Unit;
        return n.Z > 1 - Parallel ? ", facing up"
            : n.Z < -1 + Parallel ? ", facing down"
            : n.X > 1 - Parallel ? ", facing +X"
            : n.X < -1 + Parallel ? ", facing −X"
            : n.Y > 1 - Parallel ? ", facing +Y"
            : n.Y < -1 + Parallel ? ", facing −Y"
            : "";
    }

    // Which way a straight edge runs, where it's along an axis: "along X"; nothing where it isn't.
    private static string Along(V direction)
    {
        var d = direction.Unit;
        return Math.Abs(d.X) > 1 - Parallel ? ", along X" : Math.Abs(d.Y) > 1 - Parallel ? ", along Y" : Math.Abs(d.Z) > 1 - Parallel ? ", along Z" : "";
    }

    /// <summary>
    /// An element's neighbours, by the shape's own topology: a face's edges, in the order its wires give them; an edge's
    /// faces and its ends; a vertex's edges. Each as the view numbers it, each once.
    /// </summary>
    public static IReadOnlyList<ElementRef> Neighbours(ModelShape shape, string item, ElementKind kind, int index)
    {
        var cache = CacheOf(shape);
        var all = cache.Of(kind);
        if (index < 0 || index >= all.Count || cache.Graph.Value is not { } graph)
        {
            return [];
        }

        IEnumerable<(ElementKind Kind, Shape Shape)> found = kind switch
        {
            ElementKind.Face => all[index].As<Face>().Edges().Select(e => (ElementKind.Edge, e.AsShape())),
            ElementKind.Edge => graph.Ancestors(all[index], ShapeKind.Face).Select(f => (ElementKind.Face, f))
                                     .Concat(all[index].Vertices().Select(v => (ElementKind.Vertex, v.AsShape()))),
            _ => graph.Ancestors(all[index], ShapeKind.Edge).Select(e => (ElementKind.Edge, e)),
        };
        return [.. found.Select(f => (f.Kind, Index: cache.IndexOf(f.Kind, f.Shape))).Where(f => f.Index >= 0).Distinct()
                        .Select(f => new ElementRef(item, f.Kind, f.Index))];
    }
}
