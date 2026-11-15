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
/// Kerf's <c>Selector.For</c> does this for one picked subshape, but isn't in Kerf.Modeling 0.6.0 and doesn't take
/// several; until it does (docs/kerf-requests.md, 6 and 7) this search does the same over Kerf's own steps, with the
/// same ordering: fewer steps first, then groups at the ends of the model's axes, filters by type and direction, the
/// smallest or largest of a measure, and groups further in.
/// </remarks>
public static class SelectorSearch
{
    private static readonly Axis[] Axes = [Axis.Z, Axis.X, Axis.Y];
    private static readonly string[] AxisNames = ["Z", "X", "Y"];
    private static readonly ShapeKey[] Measures = [ShapeKey.Area, ShapeKey.Length, ShapeKey.Radius];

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

        var found = new List<SelectorSteps>();
        foreach (var steps in new Search(all, target).Run(maxSteps))
        {
            var candidate = SelectorSteps.Of(steps);
            if (Selected(part, of, candidate, all).SequenceEqual(target))
            {
                found.Add(candidate); // the search models the steps; applying them is the proof
            }

            if (found.Count == count)
            {
                break;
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

    /// <summary>A breadth-first search over sets of candidates holding the target, each step's effect worked out from
    /// keys measured once (group numbers along each axis and by each measure) rather than by applying it.</summary>
    private sealed class Search
    {
        private readonly int _n;
        private readonly int[] _target;
        private readonly List<Func<int[], (Selector.Step Step, int Cost, int[] Set)?>> _moves = [];

        public Search(ShapeList<Shape> all, int[] target)
        {
            _n = all.Count;
            _target = target;
            // Groups along the model's axes: the most robust as a model changes, the outermost most of all.
            for (var a = 0; a < Axes.Length; a++)
            {
                var axis = Axes[a];
                var key = GroupNumbers(all, () => all.GroupBy(axis).Select(g => (IReadOnlyList<Shape>)g));
                if (key is not null)
                {
                    _moves.Add(set => Group(set, key, index => new Selector.GroupByAxis(axis, index), extremeCost: 0, innerCost: 3, inner: true));
                }
            }

            // Filters by type and direction, where every target shares them.
            var types = all.Select(TypeOf).ToArray();
            if (types[target[0]] is { } type && target.All(i => types[i] == type))
            {
                _moves.Add(set => Filter(set, i => types[i] == type, new Selector.OfGeomType(type), 1));
            }

            foreach (var axis in Axes)
            {
                var parallel = all.ParallelTo(axis);
                var flags = Enumerable.Range(0, _n).Select(i => parallel.Any(p => p.IsSame(all[i]))).ToArray();
                if (target.All(i => flags[i]))
                {
                    _moves.Add(set => Filter(set, i => flags[i], new Selector.ParallelTo(axis), 1));
                }
            }

            // The smallest or largest of a measure, where every candidate has it.
            foreach (var measure in Measures)
            {
                var key = GroupNumbers(all, () => all.GroupBy(measure).Select(g => (IReadOnlyList<Shape>)g));
                if (key is not null)
                {
                    _moves.Add(set => Group(set, key, index => new Selector.GroupByKey(measure, index), extremeCost: 2, innerCost: 0, inner: false));
                }
            }
        }

        public IEnumerable<IReadOnlyList<Selector.Step>> Run(int maxSteps)
        {
            var start = Enumerable.Range(0, _n).ToArray();
            if (start.SequenceEqual(_target))
            {
                yield return [];
                yield break;
            }

            var seen = new HashSet<string> { Signature(start) };
            var level = new List<(int[] Set, List<Selector.Step> Steps, int Cost)> { (start, [], 0) };
            var given = new List<List<Selector.Step>>();
            for (var depth = 1; depth <= maxSteps && level.Count > 0; depth++)
            {
                var next = new List<(int[] Set, List<Selector.Step> Steps, int Cost)>();
                var solved = new List<(List<Selector.Step> Steps, int Cost)>();
                foreach (var (set, steps, cost) in level)
                {
                    foreach (var move in _moves)
                    {
                        if (move(set) is not { } narrowed || narrowed.Set.Length == set.Length || !_target.All(t => narrowed.Set.Contains(t)))
                        {
                            continue;
                        }

                        List<Selector.Step> path = [.. steps, narrowed.Step];
                        if (narrowed.Set.SequenceEqual(_target))
                        {
                            solved.Add((path, cost + narrowed.Cost));
                        }
                        else if (seen.Add(Signature(narrowed.Set)))
                        {
                            next.Add((narrowed.Set, path, cost + narrowed.Cost));
                        }
                    }
                }

                foreach (var (steps, _) in solved.OrderBy(s => s.Cost))
                {
                    if (!given.Any(simpler => IsSubsequence(simpler, steps)))
                    {
                        given.Add(steps);
                        yield return steps;
                    }
                }

                level = [.. next.OrderBy(n => n.Cost)];
            }
        }

        private static (Selector.Step, int, int[])? Filter(int[] set, Func<int, bool> keep, Selector.Step step, int cost) =>
            (step, cost, [.. set.Where(keep)]);

        // The group holding every target, by its index from the nearer end among the set's groups; not applicable if
        // the targets fall in different groups.
        private (Selector.Step, int, int[])? Group(int[] set, int[] key, Func<int, Selector.Step> step, int extremeCost, int innerCost, bool inner)
        {
            var want = key[_target[0]];
            if (_target.Any(t => key[t] != want))
            {
                return null;
            }

            var keys = set.Select(i => key[i]).Distinct().Order().ToList();
            int at = keys.BinarySearch(want), fromEnd = keys.Count - 1 - at;
            var extreme = at == 0 || fromEnd == 0;
            if (!extreme && !inner)
            {
                return null;
            }

            var index = at <= fromEnd ? at : -(fromEnd + 1);
            var cost = extreme ? extremeCost : innerCost + Math.Min(at, fromEnd);
            return (step(index), cost, [.. set.Where(i => key[i] == want)]);
        }

        private static bool IsSubsequence(List<Selector.Step> small, List<Selector.Step> large)
        {
            var k = 0;
            foreach (var s in large)
            {
                if (k < small.Count && small[k].Equals(s))
                {
                    k++;
                }
            }

            return k == small.Count;
        }

        private static string Signature(int[] set) => string.Join(",", set);
    }
}
