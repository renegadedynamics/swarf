// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever it cuts a section, so the exported program refuses and warns where the node does.
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of Section: a plane cuts a solid, and the cut is a sketch on that plane. Between the markers only Kerf,
/// System and LINQ are used, and every type is written as the exported file's usings find it.
/// <para>
/// Kerf's own Section gives an empty sketch, without a word, for a plane that misses, touches at an edge or a point, or
/// meets nothing; here each is refused, saying which. A plane along one of the solid's own flat faces cuts a solid that is
/// wider on one side of it than on the other at the very step, where Kerf gives the wider of the two: that is right of the
/// solid as a closed set, and rarely what was meant, so it is warned of.
/// </para>
/// </summary>
public static class Sections
{
    // <exported>
    /// <summary>A plane that doesn't reach the solid.</summary>
    public const string Misses = "swarf.section-misses";

    /// <summary>A plane that meets the solid only at an edge or a point, so the cut has no area.</summary>
    public const string OnlyTouches = "swarf.section-touches";

    /// <summary>A plane that lies along a flat face of the solid with solid on both sides of it (a step, a pocket's floor).</summary>
    public const string AlongAFace = "swarf.section-along-face";

    // How near a plane must be to a solid's highest or lowest point, or to a flat face, to lie on it, in millimetres:
    // Kerf's own tolerance for points that are one.
    private const double Near = 1e-6;

    /// <summary>The section as the exported program makes it: the node's, its warnings kept (<see cref="Warned"/>).</summary>
    public static Sketch Section(Part shape, Frame3D plane)
    {
        var (sketch, warning) = Across(shape, plane);
        if (warning is { } said)
        {
            Warned.Add(AlongAFace, said);
        }

        return sketch;
    }

    /// <summary>
    /// The sketch a plane cuts from a solid, lying on the plane, its faces facing the plane's own way; and what to warn of.
    /// Each body is cut by itself, and faces that meet or overlap are joined, so the sketch holds each place once.
    /// </summary>
    public static (Sketch Sketch, string? Warning) Across(Part shape, Frame3D plane)
    {
        var solids = shape.Solids();
        var cut = new System.Collections.Generic.List<Face>();
        var (low, high, step) = (double.PositiveInfinity, double.NegativeInfinity, false);
        // Read in the plane's own coordinates, so "above" is the way the plane faces.
        var home = Placement.FromFrame(plane).Inverted();
        foreach (var solid in solids)
        {
            var box = Boxes.Of((Shape)(home * solid)).Box;
            var (under, over) = (box.Minimum.Z, box.Maximum.Z);
            (low, high) = (System.Math.Min(low, under), System.Math.Max(high, over));
            if (under > Near || over < -Near)
            {
                continue;
            }

            cut.AddRange(Warned.Value(Kerf.Modeling.Operations.Section((Shape)solid, new[] { plane }, 0, true)).Faces().Where(f => f.Area > 0));
            step |= under < -Near && over > Near && solid.Faces().Any(f => Along(f, plane));
        }

        if (cut.Count == 0)
        {
            throw low > Near || high < -Near
                ? new Refused(Misses, $"The plane misses the solid: the nearest of it is {Figure(low > Near ? low : -high)} mm {(low > Near ? "in front of" : "behind")} the plane (the way it faces is in front), so there's nothing to cut.",
                    "Move the plane into the solid.")
                : low < -Near && high > Near
                ? new Refused(Misses, "The plane passes between the solid's bodies and cuts none of them, so there's nothing to cut.", "Move the plane into one of them.")
                : new Refused(OnlyTouches, "The plane only touches the solid, along an edge or at a point, and doesn't cut into it, so the section has no area.",
                    "Move the plane a little into the solid.");
        }

        var sketch = new Sketch(cut.Take(1).Select(f => (Shape)Facing(f, plane)));
        foreach (var face in cut.Skip(1))
        {
            sketch = Warned.Value(sketch.Add(new Sketch(new[] { (Shape)Facing(face, plane) })));
        }

        return (sketch, step ? "The plane lies along a flat face of the solid, where its section changes at a step: this is the outline of all that meets the plane there, on both sides of it. " +
                               "Move the plane a little to one side to cut the solid just there."
                             : null);
    }

    // Whether a face is flat and lies on the plane.
    private static bool Along(Face face, Frame3D plane)
    {
        if (!face.TryGetPlane(out _))
        {
            return false;
        }

        var (n, o, at, own) = (plane.ZDirection, plane.Origin, face.PositionAt(0.5, 0.5), face.NormalAt());
        var off = ((at.X - o.X) * n.X) + ((at.Y - o.Y) * n.Y) + ((at.Z - o.Z) * n.Z);
        var turned = (own.X * n.X) + (own.Y * n.Y) + (own.Z * n.Z);
        return System.Math.Abs(off) <= Near && 1 - System.Math.Abs(turned) <= 1e-12;
    }

    // The face facing the plane's own way: an Extrude goes the way a face faces, so a section extrudes as a sketch drawn on
    // the same plane does.
    private static Face Facing(Face face, Frame3D plane)
    {
        var (f, n) = (face.NormalAt(), plane.ZDirection);
        return (f.X * n.X) + (f.Y * n.Y) + (f.Z * n.Z) < 0 ? face.Reversed() : face;
    }

    // A distance as a maker reads it: up to three places, no trailing zeros, and never "0" for one that isn't.
    private static string Figure(double x) => (x < 0.001 ? x : System.Math.Round(x, 3)).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
    // </exported>
}
