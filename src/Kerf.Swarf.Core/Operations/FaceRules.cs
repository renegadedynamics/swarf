using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of what works by faces and the side they face (docs/kerf-features.md, steps 1 and 3), as one piece of code,
/// which the nodes run and the C# export writes into the class it exports (C9: it runs without Swarf), so the graph and
/// the code can't disagree: what the node refuses, the code throws, with the same code and words (<see cref="Refused"/>).
/// Between the markers only Kerf, System and LINQ are used, and every type is written as the exported file's usings find it.
/// </summary>
public static class FaceRules
{
    // <exported>
    /// <summary>The error of a Split by faces that don't join edge to edge into one sheet, so there is no one cut to make.</summary>
    public const string SplitFacesApart = "swarf.split-faces-apart";

    /// <summary>What a Split by faces says where nothing was split off.</summary>
    public const string SplitNothingSaid = "The faces don't cross the solid, so nothing was split off.";

    /// <summary>What to try where faces to split by don't reach across.</summary>
    public const string ReachAcross =
        "Pick faces that reach right through the solid, past its sides (make the surface larger if it stops short); or cut with a plane, which has no edges.";

    /// <summary>
    /// A solid split by faces (C9), as the C# is written for a Split whose Plane is a selection of faces: one flat face is its
    /// whole plane, as anywhere a plane goes; any other, or several joined edge to edge, cut where they are.
    /// </summary>
    public static Part Split(Part shape, System.Collections.Generic.IReadOnlyList<Face> faces, Keep keep)
    {
        if (faces.Count == 1 && faces[0].TryGetPlane(out _))
        {
            var plane = Frame3D.At(faces[0].PositionAt(0.5, 0.5), zDirection: faces[0].NormalAt());
            return Warned.Value(Kerf.Modeling.Operations.Split(shape, plane, keep));
        }

        var part = SplitAlong(shape, faces, keep, out var nothing);
        if (nothing)
        {
            Warned.Add("swarf.split-nothing", SplitNothingSaid);
        }

        return part;
    }

    /// <summary>
    /// A solid split along the faces themselves, where they are: Kerf's split by a face or a shell. The top is the side the
    /// faces point to. A surface that curves must cut right through every solid it is given, or Kerf refuses it
    /// (<c>modeling.not-split</c>); flat faces in one plane that miss a solid leave it whole on its side, which is
    /// <paramref name="nothing"/> where none was cut.
    /// </summary>
    public static Part SplitAlong(Part shape, System.Collections.Generic.IReadOnlyList<Face> faces, Keep keep, out bool nothing)
    {
        var sheet = Sheet(faces, out var flipped);
        // Sewn the other way round, the sheet's top is the faces' bottom.
        var side = !flipped ? keep : keep == Keep.Top ? Keep.Bottom : keep == Keep.Bottom ? Keep.Top : keep;
        var split = Kerf.Modeling.Operations.Split(shape, sheet, side);
        if (!split.TryGetValue(out var part))
        {
            throw new KerfRefused(split.Diagnostics);
        }

        if (part.Solids().Count == 0)
        {
            throw new Refused("swarf.split-empty", $"Nothing of the solid is on the {(keep == Keep.Top ? "top" : "bottom")} side of the faces.", ReachAcross);
        }

        nothing = keep == Keep.Both ? part.Solids().Count <= shape.Solids().Count
            : System.Math.Abs(part.Volume - shape.Volume) <= 1e-9 * System.Math.Max(1, System.Math.Abs(shape.Volume));
        // Kerf's word that a solid was left whole is the news above, where none was cut; where another was, it is said.
        var missed = nothing;
        Warned.Keep(split.Diagnostics.Where(d => !(missed && d.Code.Value == Kerf.Modeling.ModelingDiagnostics.NotSplit.Value)));
        return part;
    }

    // The faces as one surface to cut by: a face as it is, several sewn edge to edge. Sewing may turn faces round to agree
    // with each other, so the sheet is read back: the same way round, the other way (flipped), or refused where some were
    // turned and some not, as then the picked faces have no one top.
    private static IShape2D Sheet(System.Collections.Generic.IReadOnlyList<Face> faces, out bool flipped)
    {
        flipped = false;
        if (faces.Count == 1)
        {
            return faces[0];
        }

        var sewn = Warned.Value(Kerf.Healing.HealingOperations.Sew(faces.Select(f => (Shape)f), new Kerf.Healing.SewOptions())).Shape;
        if (sewn.TryAs(out Face one))
        {
            return one;
        }

        if (!sewn.TryAs(out Shell shell))
        {
            throw new Refused(SplitFacesApart, $"The {faces.Count} faces don't join edge to edge into one surface, so there is no one cut to make along them.",
                "Pick faces that share edges, one beside the next; or split once by each, a Split after a Split.");
        }

        var (kept, turned) = (0, 0);
        foreach (var face in shell.Faces())
        {
            var at = face.PositionAt(0.5, 0.5);
            var picked = faces.OrderBy(f => (f.PositionAt(0.5, 0.5) - at).Magnitude).First();
            if (picked.NormalAt(at).Dot(face.NormalAt(at)) >= 0)
            {
                kept++;
            }
            else
            {
                turned++;
            }
        }

        if (kept > 0 && turned > 0)
        {
            throw new Refused(SplitFacesApart, "The faces point to different sides of the surface they make together, so it has no one top to keep.",
                "Pick faces of one solid, one beside the next, which all point out of it.");
        }

        flipped = turned > 0;
        return shell;
    }

    /// <summary>The error of a Thicken to one side of a face that has no one side that way.</summary>
    public const string ThickenNoSide = "swarf.thicken-no-side";

    /// <summary>
    /// Faces thickened all towards one side, the way <paramref name="towards"/> points, whichever way each faces: Kerf's
    /// Thicken, its normal overridden. Kerf turns a face by the normal at its middle alone, so one that lies along the
    /// direction would go the way a rounding chose, and one that curves right round (a cylinder's whole side) the way its
    /// seam happens to lie: each is refused, naming it.
    /// </summary>
    public static Result<Part> ThickenedTowards(System.Collections.Generic.IEnumerable<Face> faces, double thickness, Axis3D towards)
    {
        var all = faces.ToList();
        var up = towards.Direction.ToVector();
        foreach (var face in all)
        {
            var middle = face.NormalAt().Dot(up);
            if (face.TryGetPlane(out _))
            {
                if (System.Math.Abs(middle) < 1e-6)
                {
                    throw NoSide(face, "lies along that way, facing neither towards it nor away");
                }

                continue;
            }

            // How the face faces on the whole: its normals over an even grid of it, only where the face is.
            var (sum, count) = (0.0, 0);
            for (var u = 0; u < 9; u++)
            {
                for (var v = 0; v < 9; v++)
                {
                    var (s, t) = ((u + 0.5) / 9, (v + 0.5) / 9);
                    if (face.IsInside(face.PositionAt(s, t), 1e-6))
                    {
                        sum += face.NormalAt(s, t).Dot(up);
                        count++;
                    }
                }
            }

            var whole = count == 0 ? middle : sum / count;
            if (System.Math.Abs(whole) < 0.05 || whole * middle <= 0)
            {
                throw NoSide(face, "curves round so far that it faces that way as much as away from it");
            }
        }

        return Kerf.Modeling.Operations.Thicken(all, thickness, new ModelThickenOptions { NormalOverride = up });
    }

    private static Refused NoSide(Face face, string why)
    {
        static string F(double x) => (System.Math.Abs(x) < 5e-5 ? 0 : x).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
        var c = face.Center();
        return new Refused(ThickenNoSide, $"The face at ({F(c.X)}, {F(c.Y)}, {F(c.Z)}) has no side to thicken to: it {why}.",
            "Choose another way for Towards, leave that face out, or choose Out or In for the Direction.");
    }
    // </exported>
}
