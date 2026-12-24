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

    /// <summary>A plane that goes through a body, of which Kerf gives no cut: a fault, never a plane that misses.</summary>
    public const string NoCut = "swarf.section-no-cut";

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
        // What was cut, and whether the body it is of goes on past the plane, above it and below it.
        var cut = new System.Collections.Generic.List<(Face Face, bool Above, bool Below)>();
        var (low, high, step) = (double.PositiveInfinity, double.NegativeInfinity, false);
        // Read in the plane's own coordinates, so "above" is the way the plane faces.
        var home = Placement.FromFrame(plane).Inverted();
        foreach (var solid in shape.Solids())
        {
            var box = Boxes.Of((Shape)(home * solid)).Box;
            var (under, over) = (box.Minimum.Z, box.Maximum.Z);
            (low, high) = (System.Math.Min(low, under), System.Math.Max(high, over));
            if (under > Near || over < -Near)
            {
                continue;
            }

            var faces = Warned.Value(Kerf.Modeling.Operations.Section((Shape)solid, new[] { Beside(box, plane) }, 0, true)).Faces().Where(f => f.Area > 0).ToList();
            var (above, below) = (over > Near, under < -Near);
            if (faces.Count == 0 && above && below)
            {
                throw new Refused(NoCut, "The plane goes through the solid, and Kerf found no cut there, so nothing is shown.", "Move the plane a little, and please report it, with the file.");
            }

            cut.AddRange(faces.Select(f => (Facing(f, plane), above, below)));
            step |= above && below && solid.Faces().Any(f => Along(f, plane));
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

        var sketch = Together(cut.Select(c => c.Face));
        // A body that ends at the plane is there on one side of it and not on the other, so beside others the section changes
        // there too: just above, or just below, it is of fewer bodies and may be smaller. With nothing cut on the one side,
        // the body's own end is the only answer there is.
        bool Fewer(System.Collections.Generic.List<Face> side) => side.Count > 0 && side.Count < cut.Count && Together(side).Area < sketch.Area * (1 - 1e-9);
        step |= cut.Any(c => c.Above) && cut.Any(c => c.Below) &&
                (Fewer([.. cut.Where(c => c.Above).Select(c => c.Face)]) || Fewer([.. cut.Where(c => c.Below).Select(c => c.Face)]));
        return (sketch, step ? "The plane lies along a flat face of the solid, where its section changes at a step: this is the shape of all that meets the plane there, on both sides of it. " +
                               "Move the plane a little to one side to cut the solid just there."
                             : null);
    }

    // Faces as one sketch, joined where they meet or overlap.
    private static Sketch Together(System.Collections.Generic.IEnumerable<Face> faces)
    {
        var sketch = new Sketch(faces.Take(1).Select(f => (Shape)f));
        foreach (var face in faces.Skip(1))
        {
            sketch = Warned.Value(sketch.Add(new Sketch(new[] { (Shape)face })));
        }

        return sketch;
    }

    // The same plane with its origin beside a body (level with the middle of the body's box, which is in the plane's own
    // coordinates). Kerf cuts with a square about the origin, sized by how far the body is from the document's own origin and
    // not from the plane's, so from an origin off to one side the square stops short: part of the section is gone, or all of
    // it, without a word (Kerf 0.12.1). From here it always reaches past the body on every side.
    private static Frame3D Beside(BoundingBox box, Frame3D plane)
    {
        var (x, y, o, across, up) = (box.Center.X, box.Center.Y, plane.Origin, plane.XDirection, plane.YDirection);
        return Frame3D.At(new Point3D(o.X + (x * across.X) + (y * up.X), o.Y + (x * across.Y) + (y * up.Y), o.Z + (x * across.Z) + (y * up.Z)),
            new Vector3D(across.X, across.Y, across.Z), new Vector3D(plane.ZDirection.X, plane.ZDirection.Y, plane.ZDirection.Z));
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
    private static string Figure(double x) => /*<*/Values.InWords.Figure(x, /*>*/(x < 0.001 ? x : System.Math.Round(x, 3)).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 3)/*>*/;
    // </exported>
}
