// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever it shells a solid: so the node and the exported code refuse a shell by the very same
// code. It uses only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Whether a shell's walls really reach its openings. Where a side leans and the wall is thick, Kerf may stop the new wall
/// short of the opening's plane and close the gap by calling its edges the same to within that gap: a solid it calls valid,
/// a few parts in a hundred short of its volume, with only a warning (offset.tolerance-grown). That warning alone doesn't
/// say so, as it comes with right shells too, so the wall itself is looked at. And where the edges round the opening were rounded first, Kerf
/// (0.12.1 and 0.13.0) doesn't open it at all, with no warning: its face stays, whole, with a face of the inside lying on it, and the volume comes out right.
/// Nor does it say when sharp corners inside a solid come out wrong (Kerf #180): a wall that should be cut off by two beside it, close to a corner of the
/// solid, runs on past them, and leaves less wall there than asked. So a solid whose edges all stand out is shelled the other way, which gives the same solid
/// there, and the inside of any other is measured.
/// </summary>
public static class Shells
{
    /// <summary>A shell refused because its wall stops short of an opening.</summary>
    public const string Short = "swarf.shell-stops-short";

    /// <summary>A shell refused because its walls are thinner than asked at an inside corner.</summary>
    public const string Thin = "swarf.shell-too-thin";

    /// <summary>The warning of a shell whose walls may be thinner than asked at an inside corner.</summary>
    public const string MaybeThin = "swarf.shell-corner-unsure";

    // <exported>
    // How far short of an opening's plane a wall may stop, as a share of the wall. Measured on some 160 bowls, vases and lofts
    // against volumes worked apart from Kerf (24 December 2026): every right shell reaches the plane to rounding (1e-14 of the
    // wall), and every wrong one stops at least an eighth of the wall short.
    private const double MayStop = 0.01;

    // Where an opening isn't flat, there is no plane to measure from, so how loosely Kerf holds the shell's edges is all
    // there is to go by, as a share of the wall: right shells were held to within a quarter of it, and most wrong ones to
    // half of it or more. One between is still warned of.
    private const double MayGrow = 1.0 / 3;

    // How much thinner than asked a wall may measure at a corner before it is refused, and before it is said, as shares of the wall. Right corners
    // measure the wall to within a hundred-thousandth, on curved faces, which Kerf's offset meets by approximation; wrong ones, most of it short.
    private const double MayThin = 0.01, MayWander = 1e-3;

    /// <summary>A solid shelled, the options' openings left open, its warnings kept: refused where a wall stops short of an opening, or is too thin.</summary>
    public static Part Hollowed(Part solid, double thickness, ModelOffsetOptions options)
    {
        var shelled = Made(solid, thickness, options);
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

    /// <summary>What is wrong with a shell, or might be: a refusal, or a warning where its corners couldn't be measured. Neither where it wasn't made.</summary>
    public static (Refused? Refused, (string Code, string Said, string Try)? Warned) Judged(
        global::Kerf.Result<Part> shelled, Part solid, System.Collections.Generic.IEnumerable<Face> openings, double thickness, JoinKind join)
    {
        if (!shelled.TryGetValue(out var made))
        {
            return (null, null);
        }

        var open = System.Linq.Enumerable.ToList(openings);
        if (StopsShort(shelled, solid, open, thickness) is { } refused)
        {
            return (refused, null);
        }

        if (thickness > 0 || join != JoinKind.Intersection)
        {
            return (null, null);
        }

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

    /// <summary>The refusal of a shell whose wall stops short of an opening; null where every wall reaches, or it wasn't made.</summary>
    public static Refused? StopsShort(global::Kerf.Result<Part> shelled, Part solid, System.Collections.Generic.IEnumerable<Face> openings, double thickness)
    {
        if (!shelled.TryGetValue(out var made))
        {
            return null;
        }

        var wall = System.Math.Abs(thickness);
        var (gap, unmeasured) = (0.0, false);
        foreach (var opening in openings)
        {
            // Measured beyond what the solid's own faces there stand off by, as an imported solid's edges needn't lie quite on
            // their faces.
            double? stands = opening.GeometryKind == GeometryKind.Plane ? StandsOff(made, opening) : null;
            unmeasured |= stands is null;
            var most = stands is { } off ? off - (StandsOff(solid, opening) ?? 0) : 0;
            gap = System.Math.Max(gap, most > MayStop * wall ? most : 0);
        }

        // Where every opening was measured, and the walls reach them, the edges say nothing more: right shells of a cone cut slantwise are held to
        // five times their wall and more.
        var loosely = gap == 0 && unmeasured;
        if (loosely)
        {
            var loosest = System.Linq.Enumerable.Max(System.Linq.Enumerable.Append(
                System.Linq.Enumerable.Select(System.Linq.Enumerable.Where(
                    System.Linq.Enumerable.SelectMany(shelled.Diagnostics, d => d.Code.Value == "offset.tolerance-grown" ? d.Values : []),
                    v => v.Name == "largest"), v => v.Value), 0.0));
            gap = loosest > MayGrow * wall ? loosest : 0;
        }

        if (gap == 0)
        {
            return null;
        }

        if (loosely)
        {
            // Nothing was measured from an opening here, so nothing is said of how the solid meets it.
            return new Refused("swarf.shell-stops-short", $"The shell doesn't close: Kerf couldn't bring its walls, {F(wall)} mm thick, and an open face together, and holds the edges between them only to within {F(gap)} mm.",
                "Leave a flat face open instead of a curved one. Or make it as one solid less another: Cut a smaller copy from a larger one, running past the opening.");
        }

        // Short by the whole wall: the faces beside the opening run level where they meet it, so a wall square to them never comes near its plane.
        return gap > 0.999 * wall
            ? new Refused("swarf.shell-stops-short", "The shell doesn't open: the solid curves smoothly into an open face, as where the edges round it are rounded, so the wall never reaches it and Kerf leaves it closed over.",
                "Round those edges after the shell, not before it; or leave another face open.")
            : new Refused("swarf.shell-stops-short", $"The shell doesn't close: its wall, {F(wall)} mm thick, stops up to {F(gap)} mm short of an open face.",
                "Use thinner walls. Or make it as one solid less another: Cut a smaller copy from a larger one, both running past the opening.");
    }

    // How far the edges of a solid's faces in an opening's plane stand off that plane, at the most; null where it has no
    // face there. The faces are the shell's rim: by rights every edge of theirs lies in the plane.
    private static double? StandsOff(Part part, Face opening)
    {
        var (on, square) = (opening.Center(), opening.NormalAt());
        double Off(Point3D p) => System.Math.Abs(((p.X - on.X) * square.X) + ((p.Y - on.Y) * square.Y) + ((p.Z - on.Z) * square.Z));
        double? most = null;
        foreach (var face in part.Faces())
        {
            if (face.GeometryKind != GeometryKind.Plane || Off(face.PositionAt(0.5, 0.5)) > 1e-6)
            {
                continue;
            }

            var way = face.NormalAt();
            if (System.Math.Abs(System.Math.Abs((way.X * square.X) + (way.Y * square.Y) + (way.Z * square.Z)) - 1) > 1e-9)
            {
                continue;
            }

            foreach (var edge in face.Edges())
            {
                for (var k = 0; k <= 8; k++)
                {
                    most = System.Math.Max(most ?? 0, Off(edge.PositionAt(k / 8.0)));
                }
            }
        }

        return most;
    }

    // A figure as a maker reads it: three places are plenty for a wall and a gap of a hundredth of one or more.
    private static string F(double x) => /*<*/Values.InWords.Figure(x, /*>*/x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 3)/*>*/;
    // </exported>
}
