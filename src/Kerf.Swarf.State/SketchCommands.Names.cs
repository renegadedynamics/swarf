using Kerf.Geometry;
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
            : view.Drawing.PointsNamed.FirstOrDefault(n => n.Point == only) is { Name: { } already }
                ? $"{only} is named {already} already. Select {already} in the graph to rename it or delete it."
            : null;
    }

    private static AppState NameSelected(AppState s, SketchMode m)
    {
        if (NameWhyNot(s) is { } why)
        {
            return s with { Sketching = m with { Said = new SketchSaid(why, Problem: true) } };
        }

        var (named, name) = Named(s, m.Node, m.Selected[0]);
        return named.Sketching is { } after
            ? named with { Sketching = after with { Said = new SketchSaid($"{m.Selected[0]} is named {name}. A loft set to join At named points runs from it to the point named {name} on the next section.", Problem: false) } }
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
    /// <param name="steps">The rule that selects them.</param>
    /// <param name="expect">What it selects now.</param>
    public static AppState NameCorner(AppState s, Registry registry, NodeId source, Point3D corner, SelectorSteps steps, Expectation? expect)
    {
        if (s.Graph.Find(source) is not { } place)
        {
            return s;
        }

        if (place.Node.Operation == Flow.Sketch && PointAt(s, source, corner) is { } reference)
        {
            if (SketchView.Of(s, source)!.Drawing.PointsNamed.FirstOrDefault(n => PointAt(s, source, corner, n.Point) is not null) is { Name: { } already })
            {
                return s with { Refusal = $"That corner is named {already} already. Select {already} in the graph to rename it or delete it." };
            }

            var (named, name) = Named(s, source, reference);
            // Its node selected, so the name it was given is seen, and can be typed over.
            return SketchNodes.NodesOf(named.Graph[source]).FirstOrDefault(n => n.Name == name) is { } node ? Commands.Select(named, node.Id) : named;
        }

        var tags = s.Results.GetValueOrDefault(source) is SketchValue { Sketch: var sketch } ? sketch.Tags : [];
        return Commands.AddNamedCorner(s, registry, source, steps, expect, FreeName(t => tags.Contains(t, StringComparer.OrdinalIgnoreCase)));
    }

    // The drawn sketch's own point at a place in the model, by its reference; the maker's before a pattern's copy. Or null:
    // a corner where two lines only cross has no point of its own.
    private static string? PointAt(AppState s, NodeId sketch, Point3D at, string? only = null)
    {
        if (SketchView.Of(s, sketch) is not { Failed: false } view || s.Results.GetValueOrDefault(sketch) is not SketchValue { Frame: { } frame })
        {
            return null;
        }

        return Points(view).Where(p => only is null || p.Reference == only)
            .Where(p => (frame.Origin + frame.XDirection * p.At.X + frame.YDirection * p.At.Y).DistanceTo(at) <= 1e-6)
            .Select(p => p.Reference).OrderBy(r => r.Contains('/', StringComparison.Ordinal) ? 1 : 0).FirstOrDefault();
    }
}
