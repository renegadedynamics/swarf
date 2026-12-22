using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using SketchDrawing = Kerf.Swarf.Core.Sketching.Drawing;

namespace Kerf.Swarf.State;

/// <summary>Naming a sketch's points, for a loft to join its sections at (step 12c of docs/kerf-features.md).</summary>
public static partial class SketchCommands
{
    /// <summary>What the offer to name a point is called, wherever it is heard.</summary>
    public const string NameOffer = "name";

    // The first of a, b, c … that is free, compared ignoring case as every name is (C7); then a2, a3. The same letters in
    // every sketch, so the first point named on one section has the name of the first on the next, and they join.
    private static string FreeName(Func<string, bool> taken) =>
        Enumerable.Range('a', 26).Select(c => ((char)c).ToString()).Concat(Enumerable.Range(2, 1000).Select(n => $"a{n}")).First(n => !taken(n));

    /// <summary>Why Name can't be given to what's selected, in words for the bar; null where it can: one point of the sketch
    /// with no name yet.</summary>
    public static string? NameWhyNot(AppState s)
    {
        if (s.Sketching is not { } m)
        {
            return "Name this point is for a sketch: open it in the view first.";
        }

        if (SketchView.Of(s, m.Node) is not { } view)
        {
            return "A point can't be named while the sketch can't be read: its node says why.";
        }

        return m.Selected is not [var only] || KindOf(view, only) != "point" ? "Name needs one point selected: click a corner, an end or a point with Select."
            : AlreadyNamed(view, Outlined(view, only));
    }

    // Why the place of a point can't be named again: it has a name, by this point or another at the same corner (two lines'
    // ends). A second would be there unasked, and share the corner, which is another thing (one corner opening to two).
    private static string? AlreadyNamed(SketchView view, string reference)
    {
        var places = Points(view).ToList();
        return places.FirstOrDefault(p => p.Reference == reference) is { Reference: not null } here &&
               view.Drawing.PointsNamed.FirstOrDefault(n => places.Any(p => p.Reference == n.Point && Distance(p.At, here.At) <= OnePlace)) is { Name: { } already }
            ? $"That corner is named {already} already. Select {already} in the graph to rename it or delete it." : null;
    }

    // How near two points are to be one: as near as a named point lies to its sketch (PointNames).
    private const double OnePlace = 1e-6;

    // The point to name for one selected or picked: at a corner, the end of a curve of the sketch, never a construction line's
    // end, a circle's centre or a hole's point that happens to lie there, which would stay behind when the corner moves. A
    // point where no such curve ends (one held on a circle) is itself.
    private static string Outlined(SketchView view, string reference) =>
        Points(view).FirstOrDefault(p => p.Reference == reference) is { Reference: not null } here ? CurveEnds(view, here.At).Prepend(reference).FirstOrDefault(r => IsCurveEnd(view, r)) ?? reference : reference;

    private static bool IsCurveEnd(SketchView view, string reference) =>
        reference.Split('.') is [var curve, "start" or "end"] && Core.Sketching.SketchGeometry.Drawn(view.Solution).Any(e => e.Id == curve) && OfOutline(view, curve);

    // The ends of the sketch's own curves at a place, the maker's before a pattern's copies.
    private static IEnumerable<string> CurveEnds(SketchView view, Point2D at) =>
        Points(view).Where(p => Distance(p.At, at) <= OnePlace && IsCurveEnd(view, p.Reference)).Select(p => p.Reference).OrderBy(r => r.Contains('/', StringComparison.Ordinal) ? 1 : 0);

    // Whether a curve is part of the sketch: not construction, by itself or, for a pattern's copy, by what it is a copy of.
    private static bool OfOutline(SketchView view, string curve) => !view.Drawing.IsConstruction(curve) && !view.Drawing.IsConstruction(curve.Split('/')[^1]);

    private static AppState NameSelected(AppState s, SketchMode m)
    {
        if (NameWhyNot(s) is { } why)
        {
            return s with { Sketching = m with { Said = new SketchSaid(why, Problem: true) } };
        }

        var point = Outlined(SketchView.Of(s, m.Node)!, m.Selected[0]);
        var (named, name) = Named(s, m.Node, point);
        return named.Sketching is { } after
            ? named with { Sketching = after with { Said = new SketchSaid($"{point} is named {name}. A loft set to join At named points runs from it to the point named {name} on the next section.", Problem: false) } }
            : named;
    }

    private static (AppState State, string Name) Named(AppState s, NodeId sketch, string reference)
    {
        var taken = SketchNodes.NodesOf(s.Graph[sketch]).Select(n => n.Name ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = FreeName(taken.Contains);
        return (Add(s, sketch, [$"{name}: {SketchNodes.NameKind} {reference}"]), name);
    }

    /// <summary>
    /// A corner of a sketch named by the edges picked that meet there. In a drawn sketch it is the point's own name, held to
    /// the point by its id; on any other sketch, a Name a point node after it, whose corner is the picked edges, remembered
    /// as every pick is (C14). One undo step.
    /// </summary>
    /// <param name="s">The state.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="source">The node whose sketch the edges are of.</param>
    /// <param name="corner">Where they meet, in the model.</param>
    /// <param name="edges">The edges.</param>
    /// <param name="steps">The rule that selects them.</param>
    /// <param name="expect">What it selects now.</param>
    public static AppState NameCorner(AppState s, Registry registry, NodeId source, Point3D corner, IReadOnlyList<Kerf.Topology.Edge> edges, SelectorSteps steps, Expectation? expect)
    {
        if (s.Graph.Find(source) is not { } place)
        {
            return s;
        }

        if (place.Node.Operation == Flow.Sketch && PointAt(s, source, corner, edges) is { } reference)
        {
            if (AlreadyNamed(SketchView.Of(s, source)!, reference) is { } why)
            {
                return s with { Refusal = why };
            }

            var (named, name) = Named(s, source, reference);
            // Its node selected, so the name it was given is seen, and can be typed over.
            return SketchNodes.NodesOf(named.Graph[source]).FirstOrDefault(n => n.Name == name) is { } node ? Commands.Select(named, node.Id) : named;
        }

        // On any other, a name there already is refused too, whichever node gave it.
        var sketch = (s.Results.GetValueOrDefault(source) as SketchValue)?.Sketch;
        if (sketch?.Tags.FirstOrDefault(t => sketch.TaggedPoints(t).TryGetValue(out var points) && points.Any(p => p.Point.DistanceTo(corner) <= OnePlace)) is { } already)
        {
            return s with { Refusal = $"That corner is named {already} already. To change the name, change it where it was given." };
        }

        return Commands.AddNamedCorner(s, registry, source, steps, expect, FreeName(t => sketch?.Tags.Contains(t, StringComparer.OrdinalIgnoreCase) == true));
    }

    // The drawn sketch's own point at the corner where picked edges meet: an end of a curve one of those edges is of, by its
    // reference. Never another point that happens to lie there. Null where none ends there: a corner where two lines only
    // cross has no point of its own.
    private static string? PointAt(AppState s, NodeId sketch, Point3D corner, IReadOnlyList<Kerf.Topology.Edge> edges)
    {
        if (SketchView.Of(s, sketch) is not { Failed: false } view || s.Results.GetValueOrDefault(sketch) is not SketchValue { Frame: { } frame })
        {
            return null;
        }

        Point2D Flat(Point3D p) => new((p - frame.Origin).Dot(frame.XDirection), (p - frame.Origin).Dot(frame.YDirection));
        // Along the edge as well as at its end, as other curves may end there too.
        var along = edges.Select(e => new[] { 0.25, 0.5, 0.75 }.Select(t => Flat(e.PositionAt(t))).ToList()).ToList();
        bool Of(string curve) => Core.Sketching.SketchGeometry.Drawn(view.Solution).FirstOrDefault(e => e.Id == curve) is { } drawn &&
                                 along.Any(edge => edge.All(p => Core.Sketching.SketchGeometry.DistanceTo(drawn, p) <= 1e-4));
        return CurveEnds(view, Flat(corner)).FirstOrDefault(r => Of(r.Split('.')[0]));
    }
}
