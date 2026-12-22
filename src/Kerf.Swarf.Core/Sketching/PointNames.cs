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
    /// <summary>A point's name that isn't one: Kerf's tags are up to 32 letters, digits, - and _, starting with a letter.</summary>
    public const string NotAName = "swarf.point-name";

    /// <summary>A named point that isn't on the sketch.</summary>
    public const string OffSketch = "swarf.point-off-sketch";

    /// <summary>One name given to two points of a sketch.</summary>
    public const string Twice = "swarf.point-named-twice";

    /// <summary>Edges picked for a corner that don't meet in one point.</summary>
    public const string NoCorner = "swarf.no-corner";

    // How near a solved point lies to the outline it is on: as near as two curve ends are to be one point (SketchFaces.Meets).
    private const double On = 1e-6;

    /// <summary>Why a text can't be a point's name, or null if it can.</summary>
    public static string? Problem(string name) =>
        name.Length is > 0 and <= 32 && char.IsAsciiLetter(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? null
        : $"\"{name}\" can't be a point's name: it is up to 32 letters, digits, - and _, starting with a letter.";

    /// <summary>A sketch with names on its points, each where the solve put it: on a corner, or part-way along an edge, of
    /// its outline; or on a point of the sketch that is no part of an outline.</summary>
    public static Sketch Named(Sketch sketch, params (string Name, Point3D At)[] names) =>
        names.Aggregate(sketch, (named, n) => Put(named, n.Name, n.At));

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

    private static Sketch Put(Sketch sketch, string name, Point3D at)
    {
        if (Problem(name) is { } problem)
        {
            throw new Refused(NotAName, problem, "Give the point another name.");
        }

        if (sketch.Tags.Contains(name))
        {
            throw new Refused(Twice, $"The sketch already has a point named {name}, and a name is one point's.", "Give this point another name, or take the other's away.");
        }

        // A vertex an edge ends at, before a point drawn on its own in the same place (a hole's): a loft runs along edges.
        var ends = sketch.Edges().SelectMany(e => ((Shape)e).Vertices()).ToList();
        var here = sketch.Vertices().Where(v => v.Center().DistanceTo(at) <= On).ToList();
        var corners = here.Where(v => ends.Any(e => ((Shape)e).IsSame((Shape)v))).ToList();
        if (corners.Count > 0)
        {
            return sketch.WithTag(name, corners.Select(v => (IShape)v));
        }

        foreach (var edge in sketch.Edges())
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

        return here.Count > 0 ? sketch.WithTag(name, here.Select(v => (IShape)v))
            : throw new Refused(OffSketch, $"The point named {name} isn't on the sketch: no edge of its faces, no open curve and no point of its own is there.",
                "A construction line, a centre, or a corner since rounded is no part of the sketch. Name a point that is, or take the name away.");
    }
    // </exported>

    /// <summary>Where picked edges meet, for a corner to be named; or why they aren't one corner.</summary>
    public static (Point3D? Corner, string? Why) CornerOf(System.Collections.Generic.IEnumerable<Edge> edges)
    {
        try
        {
            return (Corner(edges), null);
        }
        catch (Refused refused)
        {
            return (null, $"{refused.Said} {refused.Try}");
        }
    }
}
