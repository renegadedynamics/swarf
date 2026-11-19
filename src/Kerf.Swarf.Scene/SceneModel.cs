using System.Numerics;

namespace Kerf.Swarf.Scene;

/// <summary>
/// What the viewer shows (C17): items, each with an id its host chose, and where each is drawn moved from where it is
/// (an exploded view's offsets; none by default). Immutable: changing it makes a new scene, and items that didn't change
/// are shared, so the viewer re-uploads only new items. Bounds, picking and elements' bounds are where items are drawn;
/// what's picked is still the item's own element, as Kerf numbers it (C17).
/// </summary>
public sealed class SceneModel
{
    public static SceneModel Empty { get; } = new([]);

    private readonly Dictionary<string, SceneItem> _byId;
    private readonly IReadOnlyDictionary<string, Vector3> _offsets;

    public IReadOnlyList<SceneItem> Items { get; }
    public Bounds Bounds { get; }

    /// <summary>A scene of these items, each drawn moved by its offset if it has one; two with one id is an error.</summary>
    public SceneModel(IEnumerable<SceneItem> items, IReadOnlyDictionary<string, Vector3>? offsets = null)
    {
        Items = [.. items];
        _offsets = offsets ?? new Dictionary<string, Vector3>();
        _byId = new Dictionary<string, SceneItem>(StringComparer.Ordinal);
        var bounds = Bounds.Empty;
        foreach (var item in Items)
        {
            if (!_byId.TryAdd(item.Id, item))
            {
                throw new ArgumentException($"Two scene items have the id \"{item.Id}\".", nameof(items));
            }

            bounds = bounds.Union(item.Bounds.Moved(OffsetOf(item.Id)));
        }

        Bounds = bounds;
    }

    public SceneItem? Find(string id) => _byId.GetValueOrDefault(id);

    /// <summary>How far an item is drawn from where it is (zero unless the view is exploded).</summary>
    public Vector3 OffsetOf(string id) => _offsets.GetValueOrDefault(id);

    /// <summary>Whether any item is drawn moved.</summary>
    public bool Moved => _offsets.Values.Any(o => o != Vector3.Zero);

    /// <summary>The same items, drawn moved by these offsets (none: where they are).</summary>
    public SceneModel WithOffsets(IReadOnlyDictionary<string, Vector3>? offsets) => new(Items, offsets);

    /// <summary>This scene with the item added, or replacing the one with its id.</summary>
    public SceneModel With(SceneItem item) =>
        new(_byId.ContainsKey(item.Id) ? Items.Select(i => i.Id == item.Id ? item : i) : Items.Append(item), _offsets);

    public SceneModel Without(string id) => new(Items.Where(i => i.Id != id), _offsets);

    /// <summary>The bounds of some elements (empty if none of them are in the scene).</summary>
    public Bounds BoundsOf(IEnumerable<ElementRef> elements)
    {
        var b = Bounds.Empty;
        foreach (var e in elements)
        {
            if (Find(e.Item) is { } item && e.Index >= 0 && e.Index < item.Count(e.Kind))
            {
                b = b.Union(item.BoundsOf(e.Kind, e.Index).Moved(OffsetOf(item.Id)));
            }
        }

        return b;
    }

    /// <summary>
    /// Everything along a ray, and the element a click there means (C18: plain C#, the same everywhere). Faces are hit
    /// where the ray crosses them; edges and vertices where the ray passes within the tolerance, so they can be picked
    /// at all. The top pick prefers a visible vertex, then a visible edge, then the nearest face: nearby edges and
    /// vertices win over the face behind them (vision.md). Faces hide what is behind them even when the filter leaves
    /// faces out.
    /// </summary>
    /// <param name="ray">The line of sight; its direction must be a unit vector.</param>
    /// <param name="tolerance">How near the ray an edge or vertex must pass, by distance along it.</param>
    /// <param name="kinds">The selection filter.</param>
    /// <param name="include">Which items to consider (by default all), so hidden items can't be picked.</param>
    /// <param name="keep">Which hits count, by element and point (by default all): what a section plane cuts away or
    /// a peeled face neither hides nor can be picked. A face counts where the ray first meets a kept part of it.</param>
    public PickResult Pick(Ray ray, PickTolerance tolerance, ElementKinds kinds = ElementKinds.All, Func<string, bool>? include = null,
                           Func<ElementRef, Vector3, bool>? keep = null)
    {
        var kept = keep ?? (static (_, _) => true);
        var hits = new List<Hit>();
        foreach (var item in Items)
        {
            if (include is not null && !include(item.Id))
            {
                continue;
            }

            // A moved item is picked where it's drawn: the ray taken back by its offset, and what it hits put forward
            // again, so distances along the ray and what a section keeps are as drawn.
            var offset = OffsetOf(item.Id);
            var local = new Ray(ray.Origin - offset, ray.Direction);
            Func<ElementRef, Vector3, bool> keepHere = offset == Vector3.Zero ? kept : (e, p) => kept(e, p + offset);
            var from = hits.Count;
            var far = Far(item.Bounds, local.Origin);
            if (item.Bounds.Inflated(tolerance.Radius(far)).Enter(local) is null)
            {
                continue;
            }

            PickFaces(item, local, hits, keepHere);
            if (kinds.HasFlag(ElementKinds.Edges))
            {
                PickEdges(item, local, tolerance, hits, keepHere);
            }

            if (kinds.HasFlag(ElementKinds.Vertices))
            {
                PickVertices(item, local, tolerance, hits, keepHere);
            }

            for (var i = from; offset != Vector3.Zero && i < hits.Count; i++)
            {
                hits[i] = hits[i] with { Point = hits[i].Point + offset };
            }
        }

        // What can be seen: the nearest face, and edges and vertices not behind it. An edge lies on the faces beside it,
        // so it may be found a little beyond where the ray meets them, the more so at a grazing angle: hence the slack.
        var nearestFace = hits.Where(h => h.Element.Kind == ElementKind.Face).Select(h => h.Distance).DefaultIfEmpty(float.PositiveInfinity).Min();
        for (var i = 0; i < hits.Count; i++)
        {
            var h = hits[i];
            var visible = h.Element.Kind == ElementKind.Face
                ? h.Distance <= nearestFace
                : h.Distance <= nearestFace + 3 * tolerance.Radius(h.Distance);
            hits[i] = h with { Visible = visible };
        }

        var stack = hits.Where(h => Allowed(h.Element.Kind, kinds)).OrderBy(h => h.Distance).ToList();
        var top = Best(stack, ElementKind.Vertex) ?? Best(stack, ElementKind.Edge) ?? Best(stack, ElementKind.Face);
        return new PickResult(top, stack);
    }

    private static Hit? Best(List<Hit> stack, ElementKind kind)
    {
        Hit? best = null;
        foreach (var h in stack)
        {
            if (h.Visible && h.Element.Kind == kind && (best is null || h.Offset < best.Value.Offset))
            {
                best = h;
            }
        }

        return best;
    }

    private static bool Allowed(ElementKind kind, ElementKinds kinds) => kind switch
    {
        ElementKind.Face => kinds.HasFlag(ElementKinds.Faces),
        ElementKind.Edge => kinds.HasFlag(ElementKinds.Edges),
        _ => kinds.HasFlag(ElementKinds.Vertices),
    };

    private static float Far(Bounds b, Vector3 from) => b.IsEmpty ? 0 : b.Corners().Max(c => Vector3.Distance(c, from));

    private static void PickFaces(SceneItem item, Ray ray, List<Hit> hits, Func<ElementRef, Vector3, bool> keep)
    {
        // Each face once, where the ray first meets a kept part of it (a cylinder's face can be crossed twice).
        var nearest = new Dictionary<int, float>();
        item.Tree.All(ray, (triangle, distance) =>
        {
            var f = item.FaceOf(triangle);
            if (!keep(new ElementRef(item.Id, ElementKind.Face, f), ray.At(distance)))
            {
                return;
            }

            if (!nearest.TryGetValue(f, out var d) || distance < d)
            {
                nearest[f] = distance;
            }
        });
        foreach (var (f, d) in nearest)
        {
            hits.Add(new Hit(new ElementRef(item.Id, ElementKind.Face, f), ray.At(d), d, 0, false));
        }
    }

    private static void PickEdges(SceneItem item, Ray ray, PickTolerance tolerance, List<Hit> hits, Func<ElementRef, Vector3, bool> keep)
    {
        for (var e = 0; e < item.EdgeCount; e++)
        {
            var bounds = item.EdgeBounds(e);
            if (bounds.Inflated(tolerance.Radius(Far(bounds, ray.Origin))).Enter(ray) is null)
            {
                continue;
            }

            Hit? best = null;
            for (var s = item.EdgeSegments[e]; s < item.EdgeSegments[e + 1]; s++)
            {
                var (t, point, gap) = Closest(ray, item.EdgePoint(2 * s), item.EdgePoint(2 * s + 1));
                var radius = tolerance.Radius(t);
                var element = new ElementRef(item.Id, ElementKind.Edge, e);
                if (t > 0 && gap <= radius && (best is null || gap / radius < best.Value.Offset) && keep(element, point))
                {
                    best = new Hit(element, point, t, gap / radius, false);
                }
            }

            if (best is { } hit)
            {
                hits.Add(hit);
            }
        }
    }

    private static void PickVertices(SceneItem item, Ray ray, PickTolerance tolerance, List<Hit> hits, Func<ElementRef, Vector3, bool> keep)
    {
        for (var v = 0; v < item.VertexCount; v++)
        {
            var p = item.Points[v];
            var t = Vector3.Dot(p - ray.Origin, ray.Direction);
            var gap = Vector3.Distance(ray.At(t), p);
            var radius = tolerance.Radius(t);
            var element = new ElementRef(item.Id, ElementKind.Vertex, v);
            if (t > 0 && gap <= radius && keep(element, p))
            {
                hits.Add(new Hit(element, p, t, gap / radius, false));
            }
        }
    }

    /// <summary>Where a ray passes nearest a segment: the distance along the ray, the segment's nearest point, and the
    /// gap between them.</summary>
    internal static (float T, Vector3 Point, float Gap) Closest(Ray ray, Vector3 a, Vector3 b)
    {
        var u = b - a;
        var w = ray.Origin - a;
        var uu = Vector3.Dot(u, u);
        var ud = Vector3.Dot(u, ray.Direction);
        var uw = Vector3.Dot(u, w);
        var dw = Vector3.Dot(ray.Direction, w);
        // The squared gap is a convex quadratic in s (with t free), so clamping its unconstrained minimum to the segment
        // is exact. Parallel to the ray (or a point), every s gives the same gap: take the start.
        var denominator = uu - ud * ud; // the direction is a unit vector
        var s = denominator > 1e-12f * uu ? Math.Clamp((uw - ud * dw) / denominator, 0, 1) : 0;
        var point = a + u * s;
        var t = Vector3.Dot(point - ray.Origin, ray.Direction);
        return (t, point, Vector3.Distance(ray.At(t), point));
    }
}

/// <summary>How near a ray an edge or vertex must pass to be picked, at a distance along it: a constant (for an
/// orthographic view) plus a part that grows with distance (for a perspective one), from a radius in pixels.</summary>
public readonly record struct PickTolerance(float Constant, float PerDistance)
{
    public float Radius(float distance) => Constant + PerDistance * MathF.Max(0, distance);
}

/// <summary>One element along the line of sight: where, how far along the ray, how far off it as a fraction of the
/// tolerance (0 for a face, which the ray crosses), and whether it can be seen from the ray's origin.</summary>
public readonly record struct Hit(ElementRef Element, Vector3 Point, float Distance, float Offset, bool Visible);

/// <summary>The element a click means (<see cref="Top"/>, none over empty space), and every element along the line of
/// sight, nearest first, for the "everything under the cursor" list (vision.md).</summary>
public sealed record PickResult(Hit? Top, IReadOnlyList<Hit> Stack)
{
    public static PickResult None { get; } = new(null, []);
}
