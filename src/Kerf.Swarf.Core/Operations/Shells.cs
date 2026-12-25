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
/// say so, as it comes with right shells too, so the wall itself is looked at (Kerf #156). And where the edges round the opening were rounded first, Kerf
/// (0.12.1 and 0.13.0) doesn't open it at all, with no warning (Kerf #179): its face stays, whole, with a face of the inside lying on it, and the volume comes out right.
/// Nor does it say when sharp corners inside a solid come out wrong (Kerf #180): a wall that should be cut off by two beside it, close to a corner of the
/// solid, runs on past them, and leaves less wall there than asked. So a solid whose edges all stand out is shelled the other way, which gives the same solid
/// there, and the inside of any other is measured. And a round bar cut by slanted planes comes out with up to twice what it should hold (Kerf #215), so a shell is
/// held to the most its walls could. Each of these covers for a fault of Kerf's, and goes when it is mended: KerfStillTests says when (C37).
/// </summary>
public static class Shells
{
    /// <summary>A shell refused because its wall stops short of an opening.</summary>
    public const string Short = "swarf.shell-stops-short";

    /// <summary>A shell refused because its walls are thinner than asked at an inside corner.</summary>
    public const string Thin = "swarf.shell-too-thin";

    /// <summary>A shell refused because it holds more than walls so thick could.</summary>
    public const string Full = "swarf.shell-too-full";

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

    // How much more than its walls could a shell must hold before it is refused, as a share: far more than Kerf's measure of either is out by, and
    // far less than the wrong ones it is for are over by.
    private const double MayHold = 1e-3;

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

        if (thickness < 0 && Overfull(made, solid, open, -thickness) is { } full)
        {
            return (full, null);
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

    /// <summary>The refusal of an inward shell that holds more than its walls could: a cylinder cut by slanted planes comes out so (Kerf #215), up to twice
    /// what it should hold, valid and with nothing said. Null where it doesn't, or where no such limit is sure.</summary>
    public static Refused? Overfull(Part made, Part solid, System.Collections.Generic.IReadOnlyList<Face> openings, double wall)
    {
        if (AtMost(solid, openings, wall) is not { } most || Holds(made) is not { } holds || holds <= most * (1 + MayHold))
        {
            return null;
        }

        return new Refused("swarf.shell-too-full", $"The shell came out wrong: it holds {V(holds)} mm³, and walls {F(wall)} mm thick can hold no more than {V(most)} mm³ there.",
            "Shell the solid before the cuts that slant across its round side, not after them. Or make it as one solid less another: Cut a smaller copy from it, running past the opening.");
    }

    /// <summary>
    /// The most the walls of an inward shell can hold, whatever the corners, or null where no limit is sure. Never more than the solid does. In one that bulges
    /// everywhere, each place in a wall is less than the wall's thickness straight in from the shut face nearest it, and the layers of a face that
    /// is flat or bulges only shrink on the way in, so the walls hold no more than the thickness times the area of the faces shut; but for what
    /// lies under an opening, straight in from where a face would have carried on past it (as where a side leans in towards it). Every way in to that
    /// goes through the opening, so it is no more than the thickness times the opening's own area, nor than what the faces beside it can reach there.
    /// </summary>
    public static double? AtMost(Part solid, System.Collections.Generic.IReadOnlyList<Face> openings, double wall)
    {
        var faces = System.Linq.Enumerable.ToList(solid.Faces());
        // Of any other kind the volume alone can take seconds, and which way it bulges isn't known without searching it.
        if (System.Linq.Enumerable.Any(faces, f => f.GeometryKind is not (GeometryKind.Plane or GeometryKind.Cylinder or GeometryKind.Cone or GeometryKind.Sphere or GeometryKind.Torus)) ||
            Holds(solid) is not { } whole)
        {
            return null;
        }

        if (!System.Linq.Enumerable.All(faces, Bulges) || System.Linq.Enumerable.Any(solid.Edges(), e => solid.ConvexityOf(e) is not (Convexity.Convex or Convexity.Smooth)) ||
            System.Linq.Enumerable.Any(openings, o => o.GeometryKind != GeometryKind.Plane))
        {
            return whole;
        }

        var shut = faces.FindAll(f => !System.Linq.Enumerable.Any(openings, o => ((Shape)o).IsSame((Shape)f)))
            .ConvertAll(f => (Face: f, Corners: System.Linq.Enumerable.ToList(f.Vertices())));
        var most = System.Linq.Enumerable.Sum(shut, f => Layer(f.Face, wall));
        foreach (var opening in openings)
        {
            var under = 0.0;
            var across = Boxes.Loose((Shape)opening) is { IsKnown: true } box ? box.Holding.Diagonal : double.PositiveInfinity;
            foreach (var (face, corners) in shut)
            {
                if (System.Linq.Enumerable.Any(opening.Vertices(), v => System.Linq.Enumerable.Any(corners, c => ((Shape)c).IsSame((Shape)v))))
                {
                    under += Beyond(face, opening, wall, across);
                }
            }

            most += System.Math.Min(wall * opening.Area, under);
        }

        return System.Math.Min(whole, most);
    }

    // A solid's volume, or null where Kerf doesn't measure it, or has any doubt of the figure: nothing is refused by one that may be out. What Kerf says of it
    // isn't said again here, as it is of this check and not of the shell.
    private static double? Holds(Part part) => Warned.Trying(() =>
    {
        var measured = global::Kerf.Measurement.MeasureOperations.IntegrateVolume(part.Shape, new global::Kerf.Measurement.MassOptions { Tolerance = 1e-6 });
        return measured.TryGetValue(out var holds) && System.Linq.Enumerable.All(measured.Diagnostics, d => d.Severity != global::Kerf.Severity.Warning) ? holds : (double?)null;
    });

    // What lies within the wall of a face, straight in from it, were nothing else in the way: a round one's layers shrink towards its axis or its middle.
    private static double Layer(Face face, double wall)
    {
        if (face.Radius is not { } round || face.GeometryKind is not (GeometryKind.Cylinder or GeometryKind.Sphere))
        {
            return wall * face.Area;
        }

        var deep = System.Math.Min(wall, round);
        return face.Area * (face.GeometryKind == GeometryKind.Cylinder ? deep - (deep * deep / (2 * round)) : deep - (deep * deep / round) + (deep * deep * deep / (3 * round * round)));
    }

    // The most that can lie under an opening, so far across, within the wall of the face beside it, were that carried on past the opening; without limit where
    // that isn't known.
    private static double Beyond(Face face, Face opening, double wall, double across)
    {
        var (way, on, out_) = (opening.NormalAt(), opening.Center(), face.NormalAt());
        // A wedge, as deep as the wall and as wide as the face runs on past the opening before it is that far from it, for each millimetre along the opening.
        double Wedge(double lean, double along) => lean <= 1e-9 ? 0 : lean >= 1 ? double.PositiveInfinity : 0.5 * wall * wall * lean / System.Math.Sqrt(System.Math.Max(0, 1 - (lean * lean))) * along;
        if (face.GeometryKind == GeometryKind.Plane)
        {
            return Wedge(out_.Dot(way), across);
        }

        if (face.GeometryKind == GeometryKind.Sphere && face.Radius is { } ball)
        {
            // Opened at its middle or below it, nothing faces the opening's way.
            var middle = face.PositionAt(0.5, 0.5) - (face.NormalAt(0.5, 0.5) * ball);
            return (on - middle).Dot(way) <= 1e-6 ? 0 : double.PositiveInfinity;
        }

        if (face.AxisOfRotation is not { } axis)
        {
            return double.PositiveInfinity;
        }

        var along = System.Math.Abs(new Vector3D(axis.Direction.X, axis.Direction.Y, axis.Direction.Z).Dot(way));
        return face.GeometryKind switch
        {
            // Wedges all round, wide on the side that leans towards the opening and none on the other.
            GeometryKind.Cylinder when along > 1e-6 && face.Radius is { } round => wall * wall * round * System.Math.Sqrt(System.Math.Max(0, 1 - (along * along))) / along,
            GeometryKind.Cylinder => (on - axis.Origin).Dot(way) <= 1e-6 ? 0 : double.PositiveInfinity,
            GeometryKind.Cone when along > 1 - 1e-9 => Wedge(out_.Dot(way), System.Math.PI * across),
            _ => double.PositiveInfinity,
        };
    }

    // Whether a face is flat, or bulges out of the solid whichever way it is followed.
    private static bool Bulges(Face face)
    {
        if (face.GeometryKind == GeometryKind.Plane)
        {
            return true;
        }

        if (face.GeometryKind == GeometryKind.Sphere)
        {
            // Two places on it, and the ways it faces there: apart the same way, or it is a hollow.
            var (a, b) = (face.PositionAt(0.25, 0.4), face.PositionAt(0.75, 0.6));
            return (b - a).Dot(face.NormalAt(0.75, 0.6) - face.NormalAt(0.25, 0.4)) > 0;
        }

        if (face.AxisOfRotation is not { } axis)
        {
            return false;
        }

        // Round an axis, it bulges where it faces away from it: all over, as a ring's outer half does and its inner doesn't.
        var way = new Vector3D(axis.Direction.X, axis.Direction.Y, axis.Direction.Z);
        // Looked at just inside its ends, as a cone that runs to a point (a rounded corner of a taper does) faces no way there, and Kerf throws.
        static double At(int k) => System.Math.Clamp(k / 4.0, 1e-3, 1 - 1e-3);
        for (var u = 0; u <= 4; u++)
        {
            for (var v = 0; v <= 4; v++)
            {
                var from = face.PositionAt(At(u), At(v)) - axis.Origin;
                if ((from - (way * from.Dot(way))).Dot(face.NormalAt(At(u), At(v))) < -1e-9)
                {
                    return false;
                }
            }
        }

        return true;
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

    /// <summary>The refusal of a shell whose wall stops short of an opening (Kerf #156), or that is left closed (Kerf #179); null where every wall reaches, or it wasn't made.</summary>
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

    // A volume as a maker reads it.
    private static string V(double x) => /*<*/Values.InWords.Figure(x, /*>*/x.ToString(x < 100 ? "0.##" : "0", System.Globalization.CultureInfo.InvariantCulture)/*<*/, x < 100 ? 2 : 0)/*>*/;
    // </exported>
}
