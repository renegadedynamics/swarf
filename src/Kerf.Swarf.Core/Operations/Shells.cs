// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever it shells a solid: so the node and the exported code refuse a shell by the very same
// code. It uses only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Whether a shell's walls really reach its openings. Where a side leans and the wall is thick, Kerf may stop the new wall
/// short of the opening's plane and close the gap by calling its edges the same to within that gap: a solid it calls valid,
/// a few parts in a hundred short of its volume, with only a warning (offset.tolerance-grown). That warning alone doesn't
/// say so, as it comes with right shells too, so the wall itself is looked at. And where the edges round the opening were rounded first, Kerf
/// (0.12.1 and 0.13.0) doesn't open it at all, with no warning: its face stays, whole, with a face of the inside lying on it, and the volume comes out right.
/// </summary>
public static class Shells
{
    /// <summary>A shell refused because its wall stops short of an opening.</summary>
    public const string Short = "swarf.shell-stops-short";

    // <exported>
    // How far short of an opening's plane a wall may stop, as a share of the wall. Measured on some 160 bowls, vases and lofts
    // against volumes worked apart from Kerf (24 December 2026): every right shell reaches the plane to rounding (1e-14 of the
    // wall), and every wrong one stops at least an eighth of the wall short.
    private const double MayStop = 0.01;

    // Where an opening isn't flat, there is no plane to measure from, so how loosely Kerf holds the shell's edges is all
    // there is to go by, as a share of the wall: right shells were held to within a quarter of it, and most wrong ones to
    // half of it or more. One between is still warned of.
    private const double MayGrow = 1.0 / 3;

    /// <summary>A solid shelled, the options' openings left open, its warnings kept: refused where a wall stops short of an opening.</summary>
    public static Part Hollowed(Part solid, double thickness, ModelOffsetOptions options)
    {
        var shelled = global::Kerf.Modeling.Operations.Offset(solid, thickness, options);
        return StopsShort(shelled, solid, options.Openings, thickness) is { } refused ? throw refused : Warned.Kept(shelled).Value;
    }

    /// <summary>The refusal of a shell whose wall stops short of an opening; null where every wall reaches, or it wasn't made.</summary>
    public static Refused? StopsShort(global::Kerf.Result<Part> shelled, Part solid, System.Collections.Generic.IEnumerable<Face> openings, double thickness)
    {
        if (!shelled.TryGetValue(out var made))
        {
            return null;
        }

        var wall = System.Math.Abs(thickness);
        var gap = 0.0;
        foreach (var opening in openings)
        {
            // Measured beyond what the solid's own faces there stand off by, as an imported solid's edges needn't lie quite on
            // their faces.
            var most = opening.GeometryKind == GeometryKind.Plane && StandsOff(made, opening) is { } off
                ? off - (StandsOff(solid, opening) ?? 0)
                : 0;
            gap = System.Math.Max(gap, most > MayStop * wall ? most : 0);
        }

        if (gap == 0)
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
