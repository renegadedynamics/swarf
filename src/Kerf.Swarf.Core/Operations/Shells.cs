// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever it shells a solid: so the node and the exported code refuse a shell by the very same
// code. It uses only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Whether a shell is what was asked for, where Kerf can give a wrong one it calls valid. Through an opening that isn't flat, it may hold the edges of the walls only
/// loosely to it, and warn of no more than that (offset.tolerance-grown, which comes with right shells too), the inside turned out (Kerf #156). An outside wall with rounded
/// corners can run on over the opening from one rounded edge beside it, with nothing said (Kerf #232, left of #179). And sharp corners inside a solid can come out wrong
/// (Kerf #180): a wall that should be cut off by two beside it, close to a corner of the solid, runs on past them, and leaves less wall there than asked. So a solid
/// whose edges all stand out is shelled the other way, which gives the same solid there, and the inside of any other is measured. Each of these covers for a fault of
/// Kerf's, and goes when it is mended: KerfStillTests says when (C37).
/// </summary>
public static class Shells
{
    /// <summary>A shell refused because its walls don't meet an opening, or run over it.</summary>
    public const string Short = "swarf.shell-stops-short";

    /// <summary>A shell Kerf couldn't open through a face whose edges are rounded.</summary>
    public const string Rounded = "swarf.shell-opening-rounded";

    /// <summary>A shell refused because its walls are thinner than asked at an inside corner.</summary>
    public const string Thin = "swarf.shell-too-thin";

    /// <summary>The warning of a shell whose walls may be thinner than asked at an inside corner.</summary>
    public const string MaybeThin = "swarf.shell-corner-unsure";

    // <exported>
    // How loosely Kerf may hold a shell's edges to an opening that isn't flat, as a share of the wall: right shells were held to
    // within a quarter of it, and most wrong ones to half of it or more. One between is still warned of.
    private const double MayGrow = 1.0 / 3;

    // How much thinner than asked a wall may measure at a corner before it is refused, and before it is said, as shares of the wall. Right corners
    // measure the wall to within a hundred-thousandth, on curved faces, which Kerf's offset meets by approximation; wrong ones, most of it short.
    private const double MayThin = 0.01, MayWander = 1e-3;

    /// <summary>A solid shelled, the options' openings left open, its warnings kept: refused where a wall doesn't meet an opening, runs over it, or is too thin.</summary>
    public static Part Hollowed(Part solid, double thickness, ModelOffsetOptions options)
    {
        var shelled = Made(solid, thickness, options);
        if (Couldnt(shelled, solid, options.Openings, thickness) is { } couldnt)
        {
            throw couldnt;
        }

        var (refused, warned) = Judged(shelled, solid, options.Openings, thickness, options.Join);
        if (refused is not null)
        {
            throw refused;
        }

        var made = Warned.Kept(shelled).Value;
        if (warned is { } said)
        {
            Warned.Add(said.Code, said.Said);
        }

        return made;
    }

    /// <summary>Kerf's shell of a solid. Inside one whose edges all stand out between flat faces, the walls only ever close in on each other, so sharp and
    /// rounded corners are the same solid; and Kerf makes that one right as rounded, where as sharp it may not.</summary>
    public static global::Kerf.Result<Part> Made(Part solid, double thickness, ModelOffsetOptions options)
    {
        if (thickness < 0 && options.Join == JoinKind.Intersection && StandsOut(solid))
        {
            var rounded = global::Kerf.Modeling.Operations.Offset(solid, thickness, options with { Join = JoinKind.Arc });
            if (rounded.IsSuccess)
            {
                return rounded;
            }
        }

        return global::Kerf.Modeling.Operations.Offset(solid, thickness, options);
    }

    private static bool StandsOut(Part solid) =>
        System.Linq.Enumerable.All(solid.Faces(), f => f.GeometryKind == GeometryKind.Plane) &&
        System.Linq.Enumerable.All(solid.Edges(), e => solid.ConvexityOf(e) == Convexity.Convex);

    /// <summary>Kerf's refusal in a maker's words, where an opening's edges were rounded first: Kerf mostly can't open such a face, and says only that its offset
    /// failed. Null of any other, and where the shell was made.</summary>
    public static Refused? Couldnt(global::Kerf.Result<Part> shelled, Part solid, System.Collections.Generic.IEnumerable<Face> openings, double thickness) =>
        shelled.Error is { } error && error.Code.Value == "modeling.offset-failed" &&
        System.Linq.Enumerable.Any(openings, o => o.GeometryKind == GeometryKind.Plane && System.Linq.Enumerable.Any(o.Edges(), e => solid.ConvexityOf(e) == Convexity.Smooth))
            ? new Refused("swarf.shell-opening-rounded", $"The shell couldn't be made with walls {F(System.Math.Abs(thickness))} mm thick: the solid curves smoothly into an open face, as where the edges round it are rounded, and Kerf mostly can't open a shell there.",
                "Round those edges after the shell, not before it; or leave another face open. If it still fails, make the walls thinner.") { Detail = error.Message }
            : null;

    /// <summary>What is wrong with a shell, or might be: a refusal, or a warning where its corners couldn't be measured. Neither where it wasn't made.</summary>
    public static (Refused? Refused, (string Code, string Said, string Try)? Warned) Judged(
        global::Kerf.Result<Part> shelled, Part solid, System.Collections.Generic.IEnumerable<Face> openings, double thickness, JoinKind join)
    {
        if (!shelled.TryGetValue(out var made))
        {
            return (null, null);
        }

        var open = System.Linq.Enumerable.ToList(openings);
        if (Amiss(shelled, made, solid, open, thickness) is { } refused)
        {
            return (refused, null);
        }

        if (thickness > 0 || join != JoinKind.Intersection)
        {
            return (null, null);
        }

        // For Kerf #180, as Made is.
        var (wall, thinner) = (-thickness, "Use thinner walls, or choose Rounded for the Corners.");
        var (found, least) = Thinnest(made, solid, open, wall);
        return found < (1 - MayThin) * wall
            ? (new Refused("swarf.shell-too-thin", $"The shell came out wrong: its walls, {F(wall)} mm thick, are only {F(found)} mm at an inside corner.", thinner), null)
            : found < (1 - MayWander) * wall
                ? (null, ("swarf.shell-corner-unsure", $"The shell's walls, {F(wall)} mm thick, are {F(found)} mm at an inside corner.", thinner))
                : least < (1 - MayThin) * wall
                    ? (null, ("swarf.shell-corner-unsure", "The shell is built, but whether its walls are as thick as asked at the inside corners couldn't be measured: sharp ones can come out thin.",
                        "Look the corners over in the view, with a section through them. " + thinner))
                    : (null, null);
    }

    // The least from the inside of a shell, at its corners and along its edges, to the faces of the solid kept shut: as measured, and as little as it may
    // be where Kerf doesn't prove the measure. No more than the wall.
    private static (double Found, double Least) Thinnest(Part made, Part solid, System.Collections.Generic.List<Face> open, double wall)
    {
        static bool Among(System.Collections.Generic.List<Shape> shapes, Shape one) => shapes.Exists(s => s.IsSame(one));
        var openings = open.ConvertAll(f => (Shape)f);
        var bodies = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Select(solid.Solids(), body => (Body: body, Kept: System.Linq.Enumerable.ToList(
            System.Linq.Enumerable.Select(System.Linq.Enumerable.Where(body.Faces(), f => !Among(openings, (Shape)f)), f => (Face: (Shape)f, Box: Boxes.Loose((Shape)f)))))));
        // The outside of the shell is the solid's own faces, whose edges aren't looked at; of the rest, a point on the outside says nothing.
        var outside = System.Linq.Enumerable.ToLookup(solid.Faces(), f => f.GetHashCode());
        var skin = new System.Collections.Generic.HashSet<int>();
        var inner = new System.Collections.Generic.Dictionary<int, Edge>();
        foreach (var face in made.Faces())
        {
            var own = System.Linq.Enumerable.Any(outside[face.GetHashCode()], f => ((Shape)f).IsSame((Shape)face));
            foreach (var edge in face.Edges())
            {
                if (own)
                {
                    skin.Add(edge.GetHashCode());
                }
                else
                {
                    inner.TryAdd(edge.GetHashCode(), edge);
                }
            }
        }

        var (found, least) = (wall, wall);
        foreach (var (hash, edge) in inner)
        {
            if (skin.Contains(hash))
            {
                continue;
            }

            for (var k = 0; k <= 4; k++)
            {
                global::Kerf.Cancellation.ThrowIfRequested();
                var at = edge.PositionAt(k / 4.0);
                // Of the body it is in: another that stands on an opening is no wall of this one. In two that touch, of whichever leaves it more.
                (double Found, double Least)? here = null;
                foreach (var (body, kept) in bodies)
                {
                    if (bodies.Count > 1 && !body.IsInside(at))
                    {
                        continue;
                    }

                    var (near, atLeast) = (wall, wall);
                    foreach (var (face, box) in kept)
                    {
                        if (box.IsKnown && Off(box.Holding, at) >= wall)
                        {
                            continue;
                        }

                        var apart = Checks.Measured(face, at);
                        (near, atLeast) = (System.Math.Min(near, apart.Found), System.Math.Min(atLeast, apart.Least));
                    }

                    here = here is { } most && most.Found >= near ? most : (near, atLeast);
                }

                if (here is not { } measured)
                {
                    least = 0; // in none of them, as far as Kerf can tell: nothing is known of it
                }
                else if (measured.Found > 1e-6)
                {
                    (found, least) = (System.Math.Min(found, measured.Found), System.Math.Min(least, measured.Least));
                }
            }
        }

        return (found, least);
    }

    // How far a point is from a box, nought within it.
    private static double Off(BoundingBox box, Point3D at)
    {
        static double Past(double x, double low, double high) => System.Math.Max(0, System.Math.Max(low - x, x - high));
        var (x, y, z) = (Past(at.X, box.Minimum.X, box.Maximum.X), Past(at.Y, box.Minimum.Y, box.Maximum.Y), Past(at.Z, box.Minimum.Z, box.Maximum.Z));
        return System.Math.Sqrt((x * x) + (y * y) + (z * z));
    }

    // The refusal of a shell whose walls don't meet an opening that isn't flat (Kerf #156), or run over one that is (Kerf #232, left of #179).
    private static Refused? Amiss(global::Kerf.Result<Part> shelled, Part made, Part solid, System.Collections.Generic.List<Face> openings, double thickness)
    {
        var wall = System.Math.Abs(thickness);
        if (openings.Exists(o => o.GeometryKind == GeometryKind.Plane && Covered(made, solid, openings, o, thickness)))
        {
            return new Refused("swarf.shell-stops-short", $"The shell doesn't open: with walls {F(wall)} mm thick, one of them runs on over an open face and covers some of it, as where an edge beside it is rounded.",
                "Round the edges beside the opening after the shell, not before it; or leave another face open.");
        }

        if (openings.TrueForAll(o => o.GeometryKind == GeometryKind.Plane))
        {
            return null;
        }

        var loosest = System.Linq.Enumerable.Max(System.Linq.Enumerable.Append(
            System.Linq.Enumerable.Select(System.Linq.Enumerable.Where(
                System.Linq.Enumerable.SelectMany(shelled.Diagnostics, d => d.Code.Value == "offset.tolerance-grown" ? d.Values : []),
                v => v.Name == "largest"), v => v.Value), 0.0));
        return loosest <= MayGrow * wall ? null
            : new Refused("swarf.shell-stops-short", $"The shell doesn't close: Kerf couldn't bring its walls, {F(wall)} mm thick, and an open face together, and holds the edges between them only to within {F(loosest)} mm.",
                "Leave a flat face open instead of a curved one. Or make it as one solid less another: Cut a smaller copy from a larger one, running past the opening.");
    }

    // Whether a face of the shell lies over a flat opening, facing in at it. An outside wall may, beside the faces left shut, where the solid turns inwards there (the
    // walls of a pocket stand on its open floor), but reaches no further from them than it is thick, or than the corner of two.
    private static bool Covered(Part made, Part solid, System.Collections.Generic.List<Face> openings, Face opening, double thickness)
    {
        var (on, way) = (opening.Center(), opening.NormalAt());
        System.Collections.Generic.List<Face>? shut = null;
        foreach (var face in made.Faces())
        {
            if (face.GeometryKind != GeometryKind.Plane || System.Math.Abs((face.Center() - on).Dot(way)) > 1e-6 || face.NormalAt().Dot(way) > -1 + 1e-9)
            {
                continue;
            }

            shut ??= System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(solid.Faces(), f => !openings.Exists(o => ((Shape)o).IsSame((Shape)f))));
            foreach (var at in System.Linq.Enumerable.Append(System.Linq.Enumerable.SelectMany(face.Edges(), e => System.Linq.Enumerable.Select(new[] { 0, 0.25, 0.5, 0.75 }, t => e.PositionAt(t))), face.Center()))
            {
                if (((Shape)face).DistanceTo(at) < 1e-6 && ((Shape)opening).DistanceTo(at) < 1e-6 && shut.TrueForAll(s => ((Shape)s).DistanceTo(at) > System.Math.Max(1e-5, 1.5 * thickness)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // A figure as a maker reads it: three places are plenty for a wall and how loosely it is held.
    private static string F(double x) => /*<*/Values.InWords.Figure(x, /*>*/x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 3)/*>*/;
    // </exported>
}
