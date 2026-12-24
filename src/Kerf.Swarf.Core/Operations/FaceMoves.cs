// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever it moves faces: so the node and the exported code refuse a result by the very same
// code. It uses only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Faces of a solid moved square to themselves, the faces beside them carried on to meet them (Move faces; Kerf's OffsetFaces, step 22 of
/// docs/kerf-features.md), and whether what came of it is sound. Kerf checks that each face went as far as it was asked and that the volume
/// fits, and refuses most moves that run into something; but a face can go right through another it doesn't touch (a pocket's floor out through
/// the bottom of the block), and Kerf calls that a valid solid. So each result is looked at here for faces that cross.
/// </summary>
public static class FaceMoves
{
    /// <summary>Faces moved so far that the solid runs into itself, or into another body.</summary>
    public const string RunsInto = "swarf.move-faces-crosses";

    /// <summary>Faces of more than one body, which can't be moved at once.</summary>
    public const string TwoBodies = "swarf.move-faces-bodies";

    /// <summary>A result that doesn't add up: not valid, not as many bodies, or not the volume the faces moved through.</summary>
    public const string Wrong = "swarf.move-faces-wrong";

    /// <summary>Faces moved further than there is room for.</summary>
    public const string TooFar = "swarf.move-faces-too-far";

    /// <summary>Faces that can't be moved at all, for what is beside them.</summary>
    public const string Stuck = "swarf.move-faces-stuck";

    /// <summary>The warning of a result too large to look over for faces that cross.</summary>
    public const string Unchecked = "swarf.move-faces-unchecked";

    // <exported>
    /// <summary>Faces of a solid moved out of it, or into it where the distance is less than nought, its warnings kept; refused where the
    /// result isn't sound.</summary>
    public static Part Moved(Part solid, System.Collections.Generic.IEnumerable<Face> faces, double distance)
    {
        var picked = System.Linq.Enumerable.ToList(faces);
        Checks.NotZero(distance);
        if (Bodies(solid, picked) is { } bodies)
        {
            throw bodies;
        }

        var made = global::Kerf.Modeling.Operations.OffsetFaces(solid, picked, distance);
        if (Couldnt(made, solid, picked, distance) is { } couldnt)
        {
            throw couldnt;
        }

        var moved = Warned.Value(made);
        var (refused, warned) = Judged(solid, picked, distance, moved);
        if (warned is { } said)
        {
            Warned.Add(said.Code, said.Said);
        }

        return refused is null ? moved : throw refused;
    }

    /// <summary>The refusal of faces that are on more than one body; null where they are all on one.</summary>
    public static Refused? Bodies(Part solid, System.Collections.Generic.IReadOnlyList<Face> faces)
    {
        var on = solid.Solids().Count(s => s.Faces().Any(f => faces.Any(p => ((Shape)p).IsSame((Shape)f))));
        return on < 2 ? null : new Refused("swarf.move-faces-bodies", $"The faces picked are on {on} separate bodies, and only one body's faces can be moved at once.",
            "Use a Move faces for each body.");
    }

    /// <summary>Kerf's refusal of a move in a maker's words, with Kerf's own under it; null where it was made, or failed by a fault rather than a
    /// refusal. A solid with a hollow closed inside it Kerf never moves a face of. One with free-curved faces it moves some of, and refuses others by
    /// whatever its own sums come to, a fault among them; on a thread each try takes it a minute or more, so it is asked once. Otherwise a hundredth
    /// of the way tells a face moved too far from one that can't be moved at all, for what is beside it.</summary>
    public static Refused? Couldnt(global::Kerf.Result<Part> made, Part solid, System.Collections.Generic.IReadOnlyList<Face> faces, double distance)
    {
        if (made.IsSuccess || made.Error is not { } error)
        {
            return null;
        }

        var one = faces.Count == 1;
        var (them, it, way) = (one ? "The face" : "The faces", one ? "it" : "them", $"{(distance < 0 ? "in" : "out")} {F(System.Math.Abs(distance))} mm");
        const string instead = "Where everything beside a flat face is square to it, Extrude the face instead, and join or cut: that does the same.";
        if (solid.Faces().Any(f => f.GeometryKind is GeometryKind.BSpline or GeometryKind.Bezier))
        {
            return new Refused("swarf.move-faces-stuck", $"{them} can't be moved {way}: the solid has free-curved faces, such as a thread's or a loft's, and Kerf couldn't remake it round them.",
                $"Move the faces before the step that makes the thread or the curved faces, or move {it} less far. {instead}") { Detail = error.Message };
        }

        if (error.Code.Value != "offset.failed")
        {
            return null;
        }

        if (solid.Solids().Any(s => s.Shells().Count > 1))
        {
            return new Refused("swarf.move-faces-stuck", $"{them} can't be moved: the solid has a hollow closed inside it, and Kerf can't move a face of such a solid.",
                $"Move the faces before the step that makes the hollow. {instead}") { Detail = error.Message };
        }

        return global::Kerf.Modeling.Operations.OffsetFaces(solid, faces, distance / 100).IsSuccess
            ? new Refused("swarf.move-faces-too-far", $"Moving {(one ? "the face" : "the faces")} {way} is too far: {(one ? "it" : "they")} would pass a face beside {it}, or run into something in the way.",
                "Move them less far. To go right past, add to the solid with an Extrude, or take from it with a Cut.") { Detail = error.Message }
            : new Refused("swarf.move-faces-stuck", $"{them} can't be moved, however little: Kerf can't carry the faces beside {it} on to meet {it}.",
                $"{instead} Otherwise pick the faces beside too, so they move together; or move the faces before the step that rounds their edges.") { Detail = error.Message };
    }

    /// <summary>What is wrong with a result, or might be: a refusal, or a warning where it couldn't be looked over.</summary>
    public static (Refused? Refused, (string Code, string Said)? Warned) Judged(Part solid, System.Collections.Generic.IReadOnlyList<Face> faces, double distance, Part moved)
    {
        Refused Bad(string why) => new("swarf.move-faces-wrong", $"The faces came out wrong: {why}.", "Move them less far, or make the change with an Extrude or a Cut.");
        if (!moved.IsValid)
        {
            return (Bad("the solid isn't sound"), null);
        }

        if (moved.Solids().Count != solid.Solids().Count)
        {
            return (Bad($"{solid.Solids().Count} {(solid.Solids().Count == 1 ? "body" : "bodies")} became {moved.Solids().Count}"), null);
        }

        // Out is more and in is less, always; and flat faces whose neighbours all run square to them sweep exactly their area by the distance.
        var (before, change) = (solid.Volume, moved.Volume - solid.Volume);
        var near = System.Math.Max(1e-4 * System.Math.Abs(change), 3e-6 * System.Math.Abs(before));
        var swept = distance * faces.Sum(f => f.Area);
        if (change * distance < 0 && System.Math.Abs(change) > near || Square(solid, faces) && System.Math.Abs(change - swept) > near)
        {
            return (Bad("the solid's volume doesn't change by what the faces moved through"), null);
        }

        return Crossing(moved) switch
        {
            true => (new Refused("swarf.move-faces-crosses", $"Moved {(distance < 0 ? "in" : "out")} {F(System.Math.Abs(distance))} mm, the faces run into another face of the solid, or into another body.",
                "Move them less far. To go right through, or to join with what is there, use a Cut or a Join."), null),
            false => (null, null),
            _ => (null, ("swarf.move-faces-unchecked", "The solid is too large to look over for faces that cross, so whether the moved faces run into another isn't known. Look it over where they went.")),
        };
    }

    // Whether every face is flat, and every face beside it that stays runs straight on square to it.
    private static bool Square(Part solid, System.Collections.Generic.IReadOnlyList<Face> faces)
    {
        bool Picked(Face f) => faces.Any(p => ((Shape)p).IsSame((Shape)f));
        if (faces.Any(f => f.GeometryKind != GeometryKind.Plane))
        {
            return false;
        }

        var beside = solid.Faces().Where(f => f.GeometryKind != GeometryKind.Plane || !Picked(f)).Select(f => (Face: f, Edges: f.Edges())).ToList();
        foreach (var face in faces)
        {
            var way = face.NormalAt();
            var edges = face.Edges();
            // Two faces picked that meet move the edge between them too, so the corner is more than either sweeps.
            if (faces.Any(o => !((Shape)o).IsSame((Shape)face) && o.Edges().Any(e => edges.Any(x => ((Shape)x).IsSame((Shape)e)))))
            {
                return false;
            }

            foreach (var (other, its) in beside.Where(b => b.Edges.Any(e => edges.Any(x => ((Shape)x).IsSame((Shape)e)))))
            {
                var square = other.GeometryKind == GeometryKind.Plane ? System.Math.Abs(other.NormalAt().Dot(way)) < 1e-9
                    : other.GeometryKind == GeometryKind.Cylinder && other.AxisOfRotation is { } axis && System.Math.Abs(System.Math.Abs(axis.Direction.Dot(way)) - 1) < 1e-9;
                if (!square)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // Whether any face crosses another, or one lies on another it isn't joined to; null where there is too much to look at. By the
    // triangles, made finer once before a crossing is believed, as two curved faces close together can cross in a coarse mesh; and
    // two flat or round faces that only touch are asked of Kerf, exactly.
    private static bool? Crossing(Part part)
    {
        if (Crossings(part) is not { } coarse)
        {
            return null;
        }

        if (coarse > 0)
        {
            // Finer, and finer again where the first of these isn't many triangles already: faces that cross still do, and those nearer than the
            // last can tell (a few thousandths of a millimetre in a part of 50) are taken to, as a refusal is the safe side to be wrong on.
            var across = Boxes.Loose(part.Shape) is { IsKnown: true } whole ? whole.Holding.Diagonal : 100;
            foreach (var fineness in new[] { 2e-4, 5e-5 })
            {
                if (ThickenedFaces.Triangles(part.Shape, fineness * across) is not var (p, t))
                {
                    return true;
                }

                if (MeshCheck.Crossings(p, t, System.Threading.CancellationToken.None) == 0)
                {
                    return false;
                }

                if (t.Length > 60_000)
                {
                    return true;
                }
            }

            return true;
        }

        var faces = part.Faces().Where(f => f.GeometryKind is GeometryKind.Plane or GeometryKind.Cylinder)
            .Select(f => (Face: (Shape)f, Box: Boxes.Loose((Shape)f), Corners: ((Shape)f).Vertices())).ToList();
        for (var i = 0; i < faces.Count; i++)
        {
            for (var j = i + 1; j < faces.Count; j++)
            {
                if (faces[i].Box is { IsKnown: true } a && faces[j].Box is { IsKnown: true } b && (Past(a.Holding.Minimum, b.Holding.Maximum) || Past(b.Holding.Minimum, a.Holding.Maximum)) ||
                    faces[i].Corners.Any(v => faces[j].Corners.Any(u => ((Shape)u).IsSame((Shape)v))))
                {
                    continue;
                }

                if (Checks.Near(faces[i].Face, faces[j].Face, 1e-6, apart => apart.Found < 1e-3))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Past(Point3D low, Point3D high) => low.X > high.X + 1e-6 || low.Y > high.Y + 1e-6 || low.Z > high.Z + 1e-6;

    private static int? Crossings(Part part) => ThickenedFaces.Triangles(part.Shape) is var (p, t) ? MeshCheck.Crossings(p, t, System.Threading.CancellationToken.None) : null;

    // A figure as a maker reads it.
    private static string F(double x) => /*<*/Values.InWords.Figure(x, /*>*/x.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 4)/*>*/;
    // </exported>
}
