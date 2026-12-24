// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever a sketch has a named point: so the app and the exported code put a name on the same
// point by the very same code. It names nothing outside Kerf, System, System.Linq and Swarf's own Refused and Warned.

using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// Names on a sketch's points (step 12c of docs/kerf-features.md), which a loft joins its sections by: Kerf's tags, on a
/// vertex of the sketch or a point part-way along one of its edges. A name is given to a point by what the point <b>is</b>:
/// in a drawn sketch, a point of its geometry by the node's id (<c>constraint.name</c>); on any other, the corner where
/// picked edges meet (<c>sketch.name-point</c>). Only once the sketch is worked out is it a place, and only here is the
/// place looked for on the outline. A name that lands on nothing is refused, never put on what is nearest.
/// </summary>
public static class PointNames
{
    // <exported>
    /// <summary>A point's name that isn't one: one rule for a name given in a drawn sketch, which is its node's name, and by Name a point, so either can match the other: up to 32 letters, digits and _, starting with a letter.</summary>
    public const string NotAName = "swarf.point-name";

    /// <summary>A named point that isn't on the sketch.</summary>
    public const string OffSketch = "swarf.point-off-sketch";

    /// <summary>One name given to two points of a sketch.</summary>
    public const string Twice = "swarf.point-named-twice";

    /// <summary>The note of a step that makes a new sketch without the names on the one it was given: a loft that would have joined
    /// at them warns (<see cref="Lofts.NamesDropped"/>).</summary>
    public const string Dropped = "swarf.point-names-dropped";

    /// <summary>Edges picked for a corner that don't meet in one point.</summary>
    public const string NoCorner = "swarf.no-corner";

    // How near a solved point lies to the outline it is on: as near as two curve ends are to be one point (SketchFaces.Meets).
    private const double On = 1e-6;

    /// <summary>Why a text can't be a point's name, or null if it can.</summary>
    public static string? Problem(string name) =>
        name.Length is > 0 and <= 32 && char.IsAsciiLetter(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? null
        : $"\"{name}\" can't be a point's name: it is up to 32 letters, digits and _, starting with a letter.";

    /// <summary>A sketch with names on its points, each where the solve put it: on a corner, or part-way along an edge, of
    /// its outline; or on a point of the sketch that is no part of an outline.</summary>
    public static Sketch Named(Sketch sketch, params (string Name, Point3D At)[] names) =>
        names.Aggregate(sketch, (named, n) => Put(named, n.Name, n.At));

    /// <summary>Where the solve put a point of a pattern's or an offset's copy; refused where the copy isn't made now, as with a
    /// smaller count.</summary>
    public static Point3D At(global::Kerf.Sketching.SketchSolution solved, string point) =>
        solved.Entities.Any(e => e.Id == point.Split('.')[0]) ? solved.GlobalPoint(point)
            : throw new Refused("swarf.copy-gone", $"A name is held to {point}, which isn't made now.", "Name a point of a copy that is made, or take the name away.");

    /// <summary>A sketch with a name on the corner where some of its edges meet, the one point they all end at.</summary>
    public static Sketch NamedCorner(Sketch sketch, System.Collections.Generic.IEnumerable<Edge> edges, string name)
    {
        var picked = edges.ToList();
        var own = sketch.Edges();
        return picked.All(e => own.Any(o => ((Shape)o).IsSame((Shape)e))) ? Put(sketch, name, Corner(picked))
            : throw new Refused(NoCorner, "The edges chosen for the corner are of another shape, not of this sketch, so the corner may not be one of its own.",
                "Choose the corner's edges of the same sketch: in the inspector, set what they are of to it.");
    }

    /// <summary>The one point where edges meet; refused where there are fewer than two, or they meet nowhere or twice.</summary>
    public static Point3D Corner(System.Collections.Generic.IEnumerable<Edge> edges)
    {
        const string pick = "Pick the two edges that end at the corner, and nothing else.";
        var picked = edges.ToList();
        if (picked.Count < 2)
        {
            throw new Refused(NoCorner, $"A corner is where two edges meet, and {(picked.Count == 0 ? "no edge" : "only one edge")} is chosen.", pick);
        }

        var ends = picked.Select(e => new[] { e.PositionAt(0), e.PositionAt(1) }).ToList();
        var shared = new System.Collections.Generic.List<Point3D>();
        foreach (var p in ends[0].Where(p => ends.All(of => of.Any(q => q.DistanceTo(p) <= On))))
        {
            if (!shared.Any(q => q.DistanceTo(p) <= On))
            {
                shared.Add(p);
            }
        }

        return shared switch
        {
            [var only] => only,
            [] => throw new Refused(NoCorner, $"The {picked.Count} edges chosen don't all end at one point, so there is no corner to name.", pick),
            _ => throw new Refused(NoCorner, "The edges chosen meet at both ends, so which corner is meant can't be told.",
                "Name the point in the sketch it is drawn in, or draw the outline there in more than two pieces."),
        };
    }

    // What each sketch of a program lost on the way to it, by the step that dropped it ("the Scale", or its name), kept beside the
    // sketch, which has nowhere to hold it.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Sketch, System.Collections.Generic.IReadOnlyList<(string Step, System.Collections.Generic.IReadOnlyList<string> Names)>> Lacks = new();

    /// <summary>
    /// What a step made of the sketches it was given, with the names lost on the way to it remembered, for a loft after it to
    /// say it joins without them (<see cref="GoneFrom"/>). Kerf keeps names on a sketch that is only placed (a Move, a Place), and
    /// on none that is made anew (a Cut, a Scale, a Round corners, a Regions). Only that step can say which were lost.
    /// </summary>
    public static T Kept<T>(string step, T made, params object?[] given)
    {
        foreach (var sketch in Sketches(made))
        {
            if (Carried(step, sketch, given.SelectMany(Sketches).Select(s => (s, GoneFrom(s)))) is { Count: > 0 } gone)
            {
                Lacks.AddOrUpdate(sketch, gone);
            }
        }

        return made;
    }

    /// <summary>The names lost on the way to a sketch, by the steps that dropped them (<see cref="Kept"/>).</summary>
    public static System.Collections.Generic.IReadOnlyList<(string Step, System.Collections.Generic.IReadOnlyList<string> Names)> GoneFrom(object? sketch) =>
        sketch is Sketch s && Lacks.TryGetValue(s, out var gone) ? gone : [];

    /// <summary>The names lost on the way to a sketch a step made: those lost on the way to the ones it was given, and those it
    /// dropped itself, but for any its points have (again), whatever their capitals.</summary>
    public static System.Collections.Generic.IReadOnlyList<(string Step, System.Collections.Generic.IReadOnlyList<string> Names)> Carried(string step, Sketch made,
        System.Collections.Generic.IEnumerable<(Sketch Sketch, System.Collections.Generic.IReadOnlyList<(string Step, System.Collections.Generic.IReadOnlyList<string> Names)> Gone)> given)
    {
        var before = given.ToList();
        return [.. before.SelectMany(b => b.Gone).Append((Step: step, Names: Lost(made, [.. before.Select(b => b.Sketch)]))).GroupBy(g => g.Step)
            .Select(by => (by.Key, (System.Collections.Generic.IReadOnlyList<string>)[.. by.SelectMany(g => g.Names).Distinct(System.StringComparer.Ordinal)
                .Except(made.Tags, System.StringComparer.OrdinalIgnoreCase).Order(System.StringComparer.Ordinal)])).Where(g => g.Item2.Count > 0)];
    }

    /// <summary>The names on the sketches a step was given that are on none it made; none where it made no new sketch.</summary>
    public static System.Collections.Generic.IReadOnlyList<string> Lost(object? made, params object?[] given)
    {
        var (before, after) = (given.SelectMany(Sketches).ToList(), Sketches(made).ToList());
        return after.All(a => before.Any(b => ReferenceEquals(a, b))) ? []
            : [.. before.SelectMany(s => s.Tags).Distinct(System.StringComparer.Ordinal).Except(after.SelectMany(s => s.Tags)).Order(System.StringComparer.Ordinal)];
    }

    private static System.Collections.Generic.IEnumerable<Sketch> Sketches(object? value) => value switch
    {
        Sketch s => [s],
        string => [],
        // A list's items, as the exported code holds them; never a shape's own parts.
        System.Collections.Generic.IEnumerable<object> many and not IShape => many.SelectMany(Sketches),
        _ => [],
    };

    private static Sketch Put(Sketch sketch, string name, Point3D at)
    {
        if (Problem(name) is { } problem)
        {
            throw new Refused(NotAName, problem, "Give the point another name.");
        }

        // Compared ignoring case, as every name is (C7).
        if (sketch.Tags.FirstOrDefault(t => string.Equals(t, name, System.StringComparison.OrdinalIgnoreCase)) is { } already)
        {
            throw new Refused(Twice, $"The sketch already has a point named {already}, and a name is one point's.", "Give this point another name, or take the other's away.");
        }

        // Its faces' own corners first, then a place along their edges; then an open curve's end, or a place along one; and a
        // point drawn on its own (a hole's) last. A loft runs along the faces' edges, so an open curve that ends at a corner
        // must not take the name from it, nor have it too.
        var here = sketch.Vertices().Where(v => v.Center().DistanceTo(at) <= On).ToList();
        var faces = sketch.Faces().SelectMany(f => ((Shape)f).Edges()).ToList();
        foreach (var edges in new System.Collections.Generic.IReadOnlyList<Edge>[] { faces, [.. sketch.Edges()] })
        {
            var ends = edges.SelectMany(e => ((Shape)e).Vertices()).ToList();
            var corners = here.Where(v => ends.Any(e => ((Shape)e).IsSame((Shape)v))).ToList();
            if (corners.Count > 0)
            {
                return sketch.WithTag(name, corners.Select(v => (IShape)v));
            }

            foreach (var edge in edges)
            {
                if (((Shape)edge).DistanceTo(at) > On)
                {
                    continue;
                }

                // Kept only where Kerf's fraction gives the very point back: along some curves the two could be measured apart.
                var tagged = sketch.WithTag(name, edge, System.Math.Clamp(edge.ParameterAtPoint(at), 0, 1));
                var put = tagged.TaggedPoints(name);
                if (put.IsSuccess && Warned.Value(put).All(p => p.Point.DistanceTo(at) <= 10 * On))
                {
                    return tagged;
                }
            }
        }

        return here.Count > 0 ? sketch.WithTag(name, here.Select(v => (IShape)v))
            : throw new Refused(OffSketch, $"The point named {name} isn't on the sketch: no edge of its faces, no open curve and no point of its own is there.",
                "A construction line, a centre, or a corner since rounded is no part of the sketch. Name a point that is, or take the name away.");
    }
    // </exported>

    /// <summary>What is said of the names a step dropped, on the step.</summary>
    public static string DroppedWords(System.Collections.Generic.IReadOnlyList<string> lost) =>
        $"This makes a new sketch, which doesn't keep the name{(lost.Count == 1 ? "" : "s")} on the points of the one it was given: {string.Join(", ", lost)}.";

    /// <summary>Where picked edges meet, for a corner to be named; or why they aren't one corner.</summary>
    public static (Point3D? Corner, string? Why) CornerOf(System.Collections.Generic.IEnumerable<Edge> edges)
    {
        try
        {
            return (Corner(edges), null);
        }
        catch (Refused refused)
        {
            return (null, $"{refused./*<*/Carrying./*>*/Said} {refused./*<*/Carrying./*>*/Try}");
        }
    }
}
