// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever it moves faces: so the node and the exported code refuse a result by the very same
// code. It uses only Kerf and System, with names written in full where the exported file has no using for them.
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Faces of a solid moved square to themselves, the faces beside them carried on to meet them (Move faces; Kerf's OffsetFaces, step 22 of
/// docs/kerf-features.md), and Kerf's refusals in a maker's words. Kerf refuses a face moved through another, or a body into a body, and says how far there is room
/// for. Two things it gets wrong with nothing said, each to go once it is mended (C37): two other faces of the solid that cut partly across each other, as a bore across a
/// bore, lose the edge where they meet and pass through each other (Kerf #231); and a ball's face beside the moved one is carried on straight.
/// </summary>
public static class FaceMoves
{
    /// <summary>Faces moved so far that the solid runs into itself, or into another body.</summary>
    public const string RunsInto = "swarf.move-faces-crosses";

    /// <summary>A result that passes through itself, away from the faces moved.</summary>
    public const string Wrong = "swarf.move-faces-wrong";

    /// <summary>The warning of a round face carried on straight.</summary>
    public const string Straightened = "swarf.move-faces-straightened";

    /// <summary>Faces of more than one body, which can't be moved at once.</summary>
    public const string TwoBodies = "swarf.move-faces-bodies";

    /// <summary>Faces moved further than there is room for.</summary>
    public const string TooFar = "swarf.move-faces-too-far";

    /// <summary>Faces that can't be moved at all, for what is beside them.</summary>
    public const string Stuck = "swarf.move-faces-stuck";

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
        var (refused, warned) = Judged(solid, moved);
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

    /// <summary>Kerf's refusal of a move in a maker's words, with Kerf's own under it; null where it was made, or failed in a way not known
    /// here. A solid with a hollow closed inside it Kerf never moves a face of (Kerf #194). One with free-curved faces (Kerf #193) it moves some of, and refuses others by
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
        // Through another face of the body, or into another body: how far there is room for is known of some.
        if (error.Code.Value == "offset.faces-meet")
        {
            // Kerf says where they meet, and just under that is the most that fits; so little that it isn't a figure is left unsaid.
            var room = error.Values.Where(v => v.Name == "limit" && v.Value >= 1e-4).Select(v => Under(v.Value)).FirstOrDefault();
            return new Refused("swarf.move-faces-crosses", $"Moved {way}, the faces run into another face of the solid, or into another body{(room is null ? "" : $": there is room for less than {room} mm")}.",
                $"Move them less far{(room is null ? "" : $", by less than {room} mm")}. To go right through, or to join with what is there, use a Cut or a Join.") { Detail = error.Message };
        }

        const string instead = "Where everything beside a flat face is square to it, Extrude the face instead, and join or cut: that does the same.";
        if (solid.Faces().Any(f => f.GeometryKind is GeometryKind.BSpline or GeometryKind.Bezier))
        {
            return new Refused("swarf.move-faces-stuck", $"{them} can't be moved {way}: the solid has free-curved faces, such as a thread's or a loft's, and Kerf couldn't remake it round them.",
                $"Move the faces before the step that makes the thread or the curved faces, or move {it} less far. {instead}") { Detail = error.Message };
        }

        // A fault inside Kerf, not a refusal, which plain solids meet where two bores cut partly across each other (Kerf #231).
        if (error.Code.Value.StartsWith("engine.", System.StringComparison.Ordinal))
        {
            return new Refused("swarf.move-faces-stuck", $"{them} can't be moved {way}: Kerf failed while remaking the solid's faces, as it can where two holes run into one another.",
                $"Move the faces before the step that makes the holes cross. {instead}") { Detail = error.Message };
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

    /// <summary>What is wrong with a result Kerf calls valid, or may be: a refusal, or a warning. Told by its faces and edges, as a move remakes those beside
    /// it and never makes or loses one.</summary>
    public static (Refused? Refused, (string Code, string Said, string Try)? Warned) Judged(Part solid, Part moved)
    {
        var (was, now) = (solid.Faces(), moved.Faces());
        if (now.Count == was.Count && moved.Edges().Count < solid.Edges().Count)
        {
            return (new Refused("swarf.move-faces-wrong", "The faces came out wrong: Kerf lost an edge where other faces of the solid cut across each other, as where two holes run into one another, and left them passing through.",
                "Move the faces before the step that makes them cross; or make the change with an Extrude or a Cut."), null);
        }

        // A ball's face, or a ring's, is remade as another kind of surface: true where it is cut back, and where it is carried on, straight past where it ended.
        static bool Ball(Face f) => f.GeometryKind is GeometryKind.Sphere or GeometryKind.Torus;
        static double Curved(System.Collections.Generic.IEnumerable<Face> faces) => faces.Where(f => f.GeometryKind is not (GeometryKind.Plane or GeometryKind.Cylinder or GeometryKind.Cone)).Sum(f => f.Area);
        return now.Count(Ball) < was.Count(Ball) && Curved(now) > Curved(was) * (1 + 1e-6)
            ? (null, ("swarf.move-faces-straightened", "A ball-shaped or ring-shaped face beside the moved one is carried on straight past where it ended, not round, so the solid is a little out there.",
                "Where that matters, move the face before the step that cuts or adds the round shape; or make the change with an Extrude or a Cut."))
            : (null, null);
    }

    // A figure as a maker reads it.
    private static string F(double x) => /*<*/Values.InWords.Figure(x, /*>*/x.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 4)/*>*/;

    // One that is a limit, so cut down and never rounded past it.
    private static string Under(double x) => /*<*/Values.InWords.Figure(x, /*>*/(System.Math.Floor((x * 1e4) + 1e-6) / 1e4).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 4, up: false)/*>*/;
    // </exported>
}
