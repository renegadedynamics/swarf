using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Selection;

/// <summary>
/// Selectors from a pick (C14): given edges or faces picked in the view, the selectors that select exactly them,
/// simplest and most robust first, each proved by applying it. Picks are by Kerf's numbering of the solid's edges or
/// faces, as the viewer reports them (C17).
/// </summary>
/// <remarks>
/// The search is Kerf's <c>Selector.For</c>, for a set of picks (since Kerf 0.7.0; Swarf's requests 6 and 7), ranked by
/// Kerf's cost: end groups and filters before groups further in, and both before distance from the origin. Swarf ran
/// its own search until then.
/// </remarks>
public static class SelectorSearch
{
    /// <summary>Up to <paramref name="count"/> selectors of up to <paramref name="maxSteps"/> steps that select
    /// exactly <paramref name="picked"/>; empty if none does (the caller may then pick by number, with a warning).</summary>
    public static IReadOnlyList<SelectorSteps> Suggest(ModelShape part, SelectorOf of, IEnumerable<int> picked, int count = 5, int maxSteps = 3)
    {
        var all = All(part, of);
        var target = picked.Distinct().Order().ToArray();
        if (target.Length == 0 || target[0] < 0 || target[^1] >= all.Count)
        {
            throw new ArgumentException($"The picks must be {of.ToString().ToLowerInvariant()} of the solid, numbered 0 to {all.Count - 1}.", nameof(picked));
        }

        // Kerf applies each selector before returning it; applying it again here, in Swarf's numbering, is the proof the
        // viewer's picks and the selection agree (C17), which the warnings and what a selector remembers rely on.
        var found = new List<SelectorSteps>();
        foreach (var selector in Kerf.Modeling.Selector.For(part.AsShape(), target.Select(i => all[i]), count, maxSteps))
        {
            // Kerf's steps as Swarf's own, which is what is stored (D5); one Swarf can't write is passed over.
            if (SelectorSteps.From(selector.Steps) is { } candidate && Selected(part, of, candidate, all).SequenceEqual(target))
            {
                found.Add(candidate);
            }
        }

        return found;
    }

    /// <summary>The numbers (in the solid's list) of what some steps select.</summary>
    public static int[] Selected(ModelShape part, SelectorOf of, SelectorSteps steps, ShapeList<Shape>? all = null)
    {
        all ??= All(part, of);
        var selection = of == SelectorOf.Edges ? steps.Edges(part).Upcast() : steps.Faces(part).Upcast();
        return [.. selection.Select(s => IndexOf(all, s)).Where(i => i >= 0).Distinct().Order()];
    }

    /// <summary>
    /// "Select similar" (vision.md): every edge or face like one of those picked. Lines in the same direction, circles
    /// and cylinders of the same radius, planes facing the same way (either side); anything else, the same geometry
    /// type and length or area. The result is a pick, so it feeds <see cref="Suggest"/>.
    /// </summary>
    public static int[] Similar(ModelShape part, SelectorOf of, IEnumerable<int> picked)
    {
        var all = All(part, of);
        var types = all.Select(TypeOf).ToArray();
        // Group numbers in Kerf's grouping by a measure: two in one group share the measure, to Kerf's tolerance.
        var radius = new Lazy<int[]?>(() => GroupNumbers(all, () => all.GroupBy(ShapeKey.Radius).Select(g => (IReadOnlyList<Shape>)g)));
        var size = new Lazy<int[]?>(() => GroupNumbers(all, () => all.GroupBy(of == SelectorOf.Edges ? ShapeKey.Length : ShapeKey.Area).Select(g => (IReadOnlyList<Shape>)g)));
        var result = new SortedSet<int>();
        foreach (var p in picked.Distinct())
        {
            for (var i = 0; i < all.Count; i++)
            {
                if (types[i] == types[p] && Alike(all, p, i, types[p], radius, size))
                {
                    result.Add(i);
                }
            }
        }

        return [.. result];
    }

    private static bool Alike(ShapeList<Shape> all, int a, int b, GeomType? type, Lazy<int[]?> radius, Lazy<int[]?> size)
    {
        switch (type)
        {
            case GeomType.Line when Direction(all[a]) is { } da && Direction(all[b]) is { } db:
                return Parallel(da, db);
            case GeomType.Plane when Normal(all[a]) is { } na && Normal(all[b]) is { } nb:
                return Parallel(na, nb);
            case GeomType.Circle or GeomType.Cylinder or GeomType.Sphere or GeomType.Torus when radius.Value is { } r:
                return r[a] == r[b];
            default:
                return size.Value is { } m && m[a] == m[b];
        }
    }

    private static bool Parallel(Vector3D a, Vector3D b) => Math.Abs(Math.Abs(a.X * b.X + a.Y * b.Y + a.Z * b.Z) - 1) < 1e-6;

    private static Vector3D? Direction(Shape edge)
    {
        var points = edge.Vertices().Select(v => v.Point).ToArray();
        if (points.Length < 2)
        {
            return null;
        }

        var d = points[^1] - points[0];
        var length = Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
        return length > 1e-12 ? new Vector3D(d.X / length, d.Y / length, d.Z / length) : null;
    }

    private static Vector3D? Normal(Shape face)
    {
        try
        {
            var n = face.As<Face>().NormalAt();
            var length = Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z);
            return length > 1e-12 ? new Vector3D(n.X / length, n.Y / length, n.Z / length) : null;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static GeomType? TypeOf(Shape s)
    {
        try
        {
            return s.GeomType;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    // Each candidate's group number in Kerf's own grouping of all of them; null if Kerf can't group them.
    private static int[]? GroupNumbers(ShapeList<Shape> all, Func<IEnumerable<IReadOnlyList<Shape>>> groups)
    {
        try
        {
            var key = new int[all.Count];
            Array.Fill(key, -1);
            var g = 0;
            foreach (var group in groups())
            {
                foreach (var s in group)
                {
                    var i = IndexOf(all, s);
                    if (i >= 0)
                    {
                        key[i] = g;
                    }
                }

                g++;
            }

            return key.All(k => k >= 0) ? key : null;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException or NotImplementedException)
        {
            return null;
        }
    }

    private static ShapeList<Shape> All(ModelShape part, SelectorOf of) => of == SelectorOf.Edges ? part.Edges().Upcast() : part.Faces().Upcast();

    private static int IndexOf(ShapeList<Shape> all, Shape s)
    {
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i].IsSame(s))
            {
                return i;
            }
        }

        return -1;
    }
}
