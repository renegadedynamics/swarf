// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever it rounds or cuts a solid's edges or offsets a sketch, so the exported program warns as
// the node does.
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// What an operation of Kerf's took away that wasn't asked for, and that it says nothing of (its known faults, 0.13.0): a small boss
/// in the way of a round (issue to be filed), and the piece of a sketch a hole closes round as it grows (Kerf #119). Each is told from Kerf's own record of what it
/// did, never by measuring the shapes, so it costs next to nothing and never doubts a right one.
/// </summary>
public static class Losses
{
    // <exported>
    /// <summary>The warning of a fillet or a chamfer that took away faces its edges don't touch.</summary>
    public const string FacesGone = "swarf.round-took-faces";

    /// <summary>The warning of a sketch shrunk until a hole closed round part of it, and that part was lost.</summary>
    public const string PieceLost = "swarf.offset-lost-piece";

    /// <summary>What to try where a round took faces away.</summary>
    public const string RoundTry = "Make it smaller, or leave out the edge beside what is gone; or add that part after the rounding.";

    /// <summary>What to try where a piece was lost.</summary>
    public const string OffsetTry = "Shrink it by less; or draw the lost piece again and Join it on.";

    /// <summary>
    /// The faces of a solid that rounding or cutting its edges took away though none of those edges touches them, by Kerf's record. A
    /// face at an edge may be used up by the round, which Kerf warns of itself.
    /// </summary>
    public static System.Collections.Generic.IReadOnlyList<Face> Gone(Part solid, System.Collections.Generic.IEnumerable<Edge> edges, Part made)
    {
        if (made.History is not { } record)
        {
            return [];
        }

        var gone = solid.Faces().Where(f => record.IsRemoved(f)).ToList();
        if (gone.Count == 0)
        {
            return gone;
        }

        var touched = edges.SelectMany(e => e.Vertices()).ToLookup(v => v.GetHashCode());
        return [.. gone.Where(f => !f.Vertices().Any(v => touched[v.GetHashCode()].Any(t => t.IsSame(v))))];
    }

    /// <summary>What is said of so many faces gone.</summary>
    public static string GoneSaid(int faces) =>
        $"{(faces == 1 ? "A face" : $"{faces} faces")} of the solid that the edges chosen don't touch {(faces == 1 ? "is" : "are")} gone: something small in the way of the round, a boss or a pin, was taken away with it.";

    /// <summary>Kerf's fillet of a solid's edges, its warnings kept, and one of what else went (<see cref="Gone"/>).</summary>
    public static Part Fillet(Part solid, System.Collections.Generic.IReadOnlyList<Edge> edges, double radius) =>
        Cut(solid, edges, (of, picked) => Warned.Kept(global::Kerf.Modeling.Operations.Fillet(of, picked, radius)).Value);

    /// <summary>Kerf's chamfer of a solid's edges, as <see cref="Fillet"/>.</summary>
    public static Part Chamfer(Part solid, System.Collections.Generic.IReadOnlyList<Edge> edges, double length) =>
        Cut(solid, edges, (of, picked) => Warned.Kept(global::Kerf.Modeling.Operations.Chamfer(of, picked, length)).Value);

    /// <summary>Kerf's chamfer of a solid's edges by a ball's radius, as <see cref="Fillet"/>.</summary>
    public static Part BallChamfer(Part solid, System.Collections.Generic.IReadOnlyList<Edge> edges, double radius) =>
        Cut(solid, edges, (of, picked) => Warned.Kept(global::Kerf.Modeling.Operations.Chamfer(of, picked, radius, new global::Kerf.Fillets.ChamferOptions { Mode = global::Kerf.Fillets.ChamferMode.RollingBall })).Value);

    /// <summary>A solid with its edges rounded or cut by <paramref name="made"/>, and a warning kept of what else went (<see cref="Gone"/>).
    /// It is given the solid and the edges, so that each is worked out once, and warned of once.</summary>
    public static Part Cut(Part solid, System.Collections.Generic.IReadOnlyList<Edge> edges, System.Func<Part, System.Collections.Generic.IReadOnlyList<Edge>, Part> made)
    {
        var cut = made(solid, edges);
        if (Gone(solid, edges, cut) is { Count: > 0 } gone)
        {
            Warned.Add(FacesGone, GoneSaid(gone.Count));
        }

        return cut;
    }

    /// <summary>
    /// Whether shrinking a sketch closed one of its holes round part of it, which Kerf then leaves out: each hole grown by as much, filled,
    /// says for itself that it closed round a gap (Kerf's <c>modeling.offset-faces-overlap</c>).
    /// </summary>
    public static bool Shut(Sketch sketch, double distance) => distance < 0 && sketch.Faces().SelectMany(f => f.InnerWires())
        // A round hole closes round nothing.
        .Where(hole => hole.Edges() is not [{ GeometryKind: GeometryKind.Circle or GeometryKind.Ellipse }]).Any(hole =>
        Warned.Trying(() => global::Kerf.Construction.ShapeFactory.FromWire(hole, planarOnly: true).TryGetValue(out var filled) &&
            global::Kerf.Modeling.Operations.Offset(new Sketch(new[] { (Shape)filled }), -distance).Diagnostics
                .Any(d => d.Code.Value == "modeling.offset-faces-overlap" && d.TryGetValue("gaps", out var gaps) && gaps > 0)));

    /// <summary>What is said of a piece lost.</summary>
    public const string ShutSaid = "Shrunk so far, a hole of the sketch closes round part of it, and that part is lost.";

    /// <summary>Kerf's offset of a sketch, its warnings kept, and one of a piece lost (<see cref="Shut"/>).</summary>
    public static Sketch Offset(Sketch sketch, double distance)
    {
        var made = Warned.Kept(global::Kerf.Modeling.Operations.Offset(sketch, distance)).Value;
        if (Shut(sketch, distance))
        {
            Warned.Add(PieceLost, ShutSaid);
        }

        return made;
    }
    // </exported>
}
