using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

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
    /// <summary>
    /// The shape a suggestion's own selectors select of (an <c>of</c> step's faces), before it is known which node the
    /// selector will be written in: <see cref="SelectorSteps.Bound"/> gives them that node's shape, which is the picks'.
    /// </summary>
    public static Argument ThisShape { get; } = new NodeReference(new NodeId("(the picked shape)"));

    /// <summary>
    /// Up to <paramref name="count"/> selectors that select exactly <paramref name="picked"/>; empty if none does (the
    /// caller may then pick by number, the last resort, which always warns). Swarf's own rules are tried first (D5): the
    /// edges round one face (its outer boundary, its holes, or all), and one edge carried on along those meeting it
    /// smoothly (a chain); then Kerf's own search (<c>Selector.For</c>) of up to <paramref name="maxSteps"/> steps;
    /// then, for one pick, the one nearest its centre, a point that stays put while the part moves or grows (so after a
    /// change above it may select another), and so comes after Kerf's, whose rules are ranked with distance last for
    /// that reason. Each is proved by applying it.
    /// </summary>
    public static IReadOnlyList<SelectorSteps> Suggest(ModelShape part, Selects of, IEnumerable<int> picked, int count = 5, int maxSteps = 3)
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
        void Offer(SelectorSteps candidate)
        {
            if (found.Count < count && !found.Contains(candidate) && Proved(part, of, candidate, all, target))
            {
                found.Add(candidate);
            }
        }

        if (of == Selects.Edges)
        {
            foreach (var candidate in Round(part, all, target, maxSteps).Concat(Chains(part, all, target, maxSteps)))
            {
                Offer(candidate);
            }
        }

        // For one pick, one place is kept for the nearest its centre, after them.
        foreach (var steps in Kerfs(part, all, target, target.Length == 1 && count > 1 ? count - 1 : count, maxSteps))
        {
            Offer(steps);
        }

        if (target.Length == 1 && Centre(all[target[0]]) is { } centre)
        {
            Offer(SelectorSteps.Of([new NearStep(Operations.Literals.Vector(centre.X, centre.Y, centre.Z), SelectorStep.Plain(1))]));
        }

        return found;
    }

    /// <summary>
    /// The one rule that selects exactly the picks by what the shape's own operation made (D5's made-by step, F14), or
    /// null: that alone, where the picks are all it made; else that narrowed by one more step, the first that tells them
    /// apart, in the order a maker would look for one (a kind; parallel to X, Y or Z; a group along Z, X or Y, the first
    /// and the last before any between); proved by applying it. None where the shape has no record, where what it made is
    /// everything of the kind (a primitive: "all" says it more simply), or where a pick is something it didn't make. The
    /// step names <see cref="ThisShape"/>, which <see cref="SelectorSteps.Bound"/> makes the node the selector is of.
    /// <para>
    /// Only the caller knows whether the shape's record answers for its node (a Move's result carries the record of what
    /// it moved; a loop's, its last pass's): it asks <see cref="SwarfSteps.Problem"/> first. It costs one reading of the
    /// record, and a few list steps over what was made where the picks are some of it.
    /// </para>
    /// </summary>
    public static SelectorSteps? MadeBy(ModelShape part, Selects of, IEnumerable<int> picked)
    {
        if (part.History is null)
        {
            return null;
        }

        var all = All(part, of);
        var target = picked.Distinct().Order().ToArray();
        var made = SwarfSteps.Made(part, of);
        if (target.Length == 0 || made.Count < target.Length || made.Count >= all.Count)
        {
            return null;
        }

        int[] Numbers(IEnumerable<Shape> shapes) => [.. shapes.Select(s => IndexOf(all, s)).Where(i => i >= 0).Distinct().Order()];
        var numbers = Numbers(made);
        var by = new MadeByStep(ThisShape);
        if (numbers.SequenceEqual(target))
        {
            return Checked(SelectorSteps.Of([by]));
        }

        if (!target.All(t => Array.BinarySearch(numbers, t) >= 0))
        {
            return null; // a pick of something it didn't make costs no more than reading the record
        }

        // Narrowed by one step, worked out on what was made alone: cheap, and the same as the rule applied whole.
        foreach (var step in Narrowings(made, of))
        {
            try
            {
                var narrowed = step switch
                {
                    TypeStep t => made.Where(t.Is),
                    ParallelStep p => made.ParallelTo(((Values.AxisValue)((Literal)p.To).Value).Axis),
                    GroupStep { Along: Literal { Value: Values.AxisValue axis }, Index: { } index } => Group(made, axis.Axis, index),
                    _ => [],
                };
                if (Numbers(narrowed).SequenceEqual(target) && Checked(SelectorSteps.Of([by, step])) is { } rule)
                {
                    return rule;
                }
            }
            catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException or NotImplementedException, out var threw))
            {
                // A step Kerf can't apply to these is no candidate; a bug in Kerf ends the search, as Kerf's (C10).
                KerfFaults.Caught(e, threw, $"the step .{step.Text}, to find a selector for the picks");
            }
        }

        return null;

        // Proved as every suggestion is, applied whole to the shape in Swarf's numbering (C17).
        SelectorSteps? Checked(SelectorSteps rule) => Proved(part, of, rule, all, target) ? rule : null;
    }

    // The steps tried after made-by, in the order a maker looks for one: a kind; for edges, parallel to an axis (the
    // upright ones), then a group along an axis, the first and the last before any between; for faces the groups (the
    // top) before parallel.
    private static IEnumerable<SelectorStep> Narrowings(ShapeList<Shape> made, Selects of)
    {
        foreach (var type in made.Select(TypeOf).OfType<GeometryKind>().Distinct().Order())
        {
            yield return new TypeStep(type);
        }

        string[] axes = ["Z", "X", "Y"];
        var parallel = axes.Select(axis => (SelectorStep)new ParallelStep(SelectorStep.Axis(axis)));
        var ends = axes.SelectMany(axis => new[] { GroupStep.AlongAxis(SelectorStep.Axis(axis), -1), GroupStep.AlongAxis(SelectorStep.Axis(axis), 0) });
        foreach (var step in of == Selects.Edges ? parallel.Concat(ends) : ends.Concat(parallel))
        {
            yield return step;
        }

        foreach (var axis in axes)
        {
            int groups;
            try
            {
                groups = made.GroupBy(Values.AxisValue.Named(axis)!.Axis).Count;
            }
            catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException or NotImplementedException, out var threw))
            {
                KerfFaults.Caught(e, threw, "the picks' groups along an axis, to find a selector for them");
                continue;
            }

            for (var g = 1; g < groups - 1; g++)
            {
                yield return GroupStep.AlongAxis(SelectorStep.Axis(axis), g);
            }
        }
    }

    private static ShapeList<Shape> Group(ShapeList<Shape> shapes, Axis3D axis, int take)
    {
        var groups = shapes.GroupBy(axis);
        var at = take < 0 ? groups.Count + take : take;
        return at >= 0 && at < groups.Count ? groups[at] : [];
    }

    // Kerf's own selectors for the picks, as Swarf's steps; one Swarf can't write is passed over.
    private static IEnumerable<SelectorSteps> Kerfs(ModelShape part, ShapeList<Shape> all, int[] target, int count, int maxSteps)
    {
        IReadOnlyList<Kerf.Modeling.Selector> found;
        try
        {
            found = Kerf.Modeling.Selector.For(part.Shape, target.Select(i => all[i]), count, maxSteps);
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: e is ArgumentException, out var threw))
        {
            KerfFaults.Caught(e, threw, "Kerf's own selectors for the picks");
            yield break;
        }

        foreach (var selector in found)
        {
            if (SelectorSteps.From(selector.Steps) is { } steps)
            {
                yield return steps;
            }
        }
    }

    // The edges round one face, where they are exactly the picks: its outer boundary first, then its holes, then all
    // of them; the face by the simplest of Kerf's rules for it alone.
    private static IEnumerable<SelectorSteps> Round(ModelShape part, ShapeList<Shape> all, int[] target, int maxSteps)
    {
        var faces = part.Faces();
        for (var f = 0; f < faces.Count; f++)
        {
            var face = faces[f];
            foreach (var loop in new[] { EdgeLoop.Outer, EdgeLoop.Holes, EdgeLoop.All })
            {
                IEnumerable<Edge> edges;
                try
                {
                    edges = loop switch
                    {
                        EdgeLoop.Outer => face.OuterWire().Value.Edges(),
                        EdgeLoop.Holes => face.InnerWires().SelectMany(w => w.Edges()),
                        _ => face.Edges(),
                    };
                }
                catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException, out var threw))
                {
                    KerfFaults.Caught(e, threw, "a face's edges, to find a selector for the picks");
                    continue;
                }

                var numbers = edges.Select(e => IndexOf(all, e.AsShape())).Where(i => i >= 0).Distinct().Order().ToArray();
                if (!numbers.SequenceEqual(target))
                {
                    continue;
                }

                // The face's own rule: a selector of faces of the same shape, which the node it is written in binds.
                foreach (var rule in Kerfs(part, faces.AsShapes(), [f], 1, maxSteps))
                {
                    yield return SelectorSteps.Of([new OfStep(new Selector(Selects.Faces, ThisShape, rule, null), loop)]);
                }

                yield break; // the first loop that fits: an outer boundary that is all the edges isn't offered twice
            }
        }
    }

    // One of the picks carried on along the edges that meet it smoothly, where that is exactly the picks: that edge's own
    // rule, then .Chain().
    private static IEnumerable<SelectorSteps> Chains(ModelShape part, ShapeList<Shape> all, int[] target, int maxSteps)
    {
        if (target.Length < 2)
        {
            yield break;
        }

        foreach (var start in target)
        {
            var chained = SwarfSteps.Chained(part, new ShapeList<Shape>([all[start]])).Select(e => IndexOf(all, e)).Order().ToArray();
            if (!chained.SequenceEqual(target))
            {
                continue;
            }

            foreach (var rule in Kerfs(part, all, [start], 1, maxSteps))
            {
                yield return rule.Then(new ChainStep());
                yield break;
            }
        }
    }

    private static Point3D? Centre(Shape shape)
    {
        try
        {
            return Boxes.Of(shape).Known?.Center; // an unknown box (C32) has no centre: no "nearest" rule, the others still offered
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException, out var threw))
        {
            // Kerf refusing the box (an approximation it wouldn't keep, say) is no centre either; a bug in Kerf is said as
            // Kerf's, never passed over as no centre (C10).
            KerfFaults.Caught(e, threw, "a pick's box, to find the nearest");
            return null;
        }
    }

    private static bool Proved(ModelShape part, Selects of, SelectorSteps steps, ShapeList<Shape> all, int[] target)
    {
        try
        {
            return Selected(part, of, steps, all).SequenceEqual(target);
        }
        catch (SelectorException)
        {
            return false;
        }
    }

    /// <summary>The numbers (in the solid's list) of what some steps select. A selector inside them (an <c>of</c>
    /// step's faces) is worked out on the same shape (<see cref="SelectorSteps.On"/>).</summary>
    public static int[] Selected(ModelShape part, Selects of, SelectorSteps steps, ShapeList<Shape>? all = null)
    {
        all ??= All(part, of);
        steps = steps.On(part);
        var selection = of == Selects.Edges ? steps.Edges(part).AsShapes() : steps.Faces(part).AsShapes();
        return [.. selection.Select(s => IndexOf(all, s)).Where(i => i >= 0).Distinct().Order()];
    }

    /// <summary>
    /// "Select similar" (vision.md): every edge or face like one of those picked. Lines in the same direction, circles
    /// and cylinders of the same radius, planes facing the same way (either side); anything else, the same geometry
    /// type and length or area. The result is a pick, so it feeds <see cref="Suggest"/>.
    /// </summary>
    public static int[] Similar(ModelShape part, Selects of, IEnumerable<int> picked)
    {
        var all = All(part, of);
        var types = all.Select(TypeOf).ToArray();
        // Group numbers in Kerf's grouping by a measure: two in one group share the measure, to Kerf's tolerance.
        var radius = new Lazy<int[]?>(() => GroupNumbers(all, () => all.GroupBy(ShapeKey.Radius).Select(g => (IReadOnlyList<Shape>)g)));
        var size = new Lazy<int[]?>(() => GroupNumbers(all, () => all.GroupBy(of == Selects.Edges ? ShapeKey.Length : ShapeKey.Area).Select(g => (IReadOnlyList<Shape>)g)));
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

    private static bool Alike(ShapeList<Shape> all, int a, int b, GeometryKind? type, Lazy<int[]?> radius, Lazy<int[]?> size)
    {
        switch (type)
        {
            case GeometryKind.Line when Direction(all[a]) is { } da && Direction(all[b]) is { } db:
                return Parallel(da, db);
            case GeometryKind.Plane when Normal(all[a]) is { } na && Normal(all[b]) is { } nb:
                return Parallel(na, nb);
            case GeometryKind.Circle or GeometryKind.Cylinder or GeometryKind.Sphere or GeometryKind.Torus when radius.Value is { } r:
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
        catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException, out var threw))
        {
            KerfFaults.Caught(e, threw, "a face's normal, to find a selector for the picks");
            return null;
        }
    }

    private static GeometryKind? TypeOf(Shape s)
    {
        try
        {
            return s.GeometryKind;
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException, out var threw))
        {
            KerfFaults.Caught(e, threw, "a pick's kind of geometry, to find a selector for the picks");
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
        catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException or NotImplementedException, out var threw))
        {
            KerfFaults.Caught(e, threw, "the picks' groups, to find a selector for them");
            return null;
        }
    }

    private static ShapeList<Shape> All(ModelShape part, Selects of) => of == Selects.Edges ? part.Edges().AsShapes() : part.Faces().AsShapes();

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
