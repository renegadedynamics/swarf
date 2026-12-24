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
            return Split(shape, Frame3D.At(faces[0].PositionAt(0.5, 0.5), zDirection: faces[0].NormalAt()), keep);
        }

        var part = SplitAlong(shape, faces, keep, out var nothing);
        if (nothing)
        {
            Warned.Add("swarf.split-nothing", SplitNothingSaid);
        }

        return part;
    }

    /// <summary>A solid split along a surface, where it is: the top is the side the surface faces.</summary>
    public static Part Split(Part shape, Assembly surface, Keep keep)
    {
        var part = SplitAlong(shape, [], keep, out var nothing, surface.Shells()[0]);
        if (nothing)
        {
            Warned.Add("swarf.split-nothing", SplitNothingSaid);
        }

        return part;
    }

    /// <summary>The same where the code can't tell before it runs what it is split by.</summary>
    public static Part Split(Part shape, object by, Keep keep) => by switch
    {
        Frame3D plane => Split(shape, plane, keep),
        Assembly surface => Split(shape, surface, keep),
        System.ValueTuple<ModelShape, ShapeList<Face>> picked => Split(shape, picked.Item2, keep),
        _ => Split(shape, (System.Collections.Generic.IReadOnlyList<Face>)by, keep),
    };

    /// <summary>What a Split by a plane says where nothing was split off.</summary>
    public const string PlaneSplitNothingSaid = "The plane doesn't cross the solid, so nothing was split off.";

    /// <summary>What to try where a plane misses the solid.</summary>
    public const string MoveThePlane =
        "Move the plane through the part: XY is the bottom of a part standing on the bed, and XY + 5 mm goes through the middle of one " +
        "10 mm tall. Or pick a plane node or a face to cut along.";

    /// <summary>A solid split by a plane, as the C# is written for a Split: what the plane misses said as the node says it.</summary>
    public static Part Split(Part shape, Frame3D plane, Keep keep)
    {
        var part = SplitAt(shape, plane, keep, out var nothing);
        if (nothing)
        {
            Warned.Add("swarf.split-nothing", PlaneSplitNothingSaid);
        }

        return part;
    }

    /// <summary>
    /// A solid split by a plane, right across. By a plane, Kerf judges nothing itself: it refuses a split that doesn't divide
    /// (<c>modeling.not-split</c>) only by a face. So nothing on the side kept is refused here, not given as an empty solid,
    /// and a plane that doesn't cross the solid at all, which gives it back whole, is <paramref name="nothing"/>: right, but
    /// never what a split is for (XY is the bottom face of every primitive standing on the bed).
    /// </summary>
    public static Part SplitAt(Part shape, Frame3D plane, Keep keep, out bool nothing) =>
        Taken(shape, Kerf.Modeling.Operations.Split(shape, plane, keep), keep, "plane", /*<*/Values.InWords.Fixed(/*>*/MoveThePlane/*<*/)/*>*/, out nothing);

    /// <summary>
    /// A solid split along the faces themselves, where they are: Kerf's split by a face or a shell. The top is the side the
    /// faces point to. A surface that curves must cut right through every solid it is given, or Kerf refuses it
    /// (<c>modeling.not-split</c>); flat faces in one plane that miss a solid leave it whole on its side, which is
    /// <paramref name="nothing"/> where none was cut.
    /// </summary>
    /// <param name="surface">A surface to split along in place of the faces, which needs no sewing.</param>
    public static Part SplitAlong(Part shape, System.Collections.Generic.IReadOnlyList<Face> faces, Keep keep, out bool nothing, Shell? surface = null)
    {
        var flipped = false;
        var sheet = surface is { } whole ? whole : Sheet(faces, out flipped);
        // Sewn the other way round, the sheet's top is the faces' bottom.
        var side = !flipped ? keep : keep == Keep.Top ? Keep.Bottom : keep == Keep.Bottom ? Keep.Top : keep;
        return Taken(shape, Kerf.Modeling.Operations.Split(shape, sheet, side), keep, surface is null ? "faces" : "surface", ReachAcross, out nothing);
    }

    // What a split gave: refused where it failed or left nothing on the side kept, and whether it split nothing off.
    private static Part Taken(Part shape, Result<Part> split, Keep keep, string by, string tryThis, out bool nothing)
    {
        if (!split.TryGetValue(out var part))
        {
            throw new KerfRefused(split.Diagnostics);
        }

        if (part.Solids().Count == 0)
        {
            throw new Refused("swarf.split-empty", $"Nothing of the solid is on the {(keep == Keep.Top ? "top" : "bottom")} side of the {by}.", tryThis);
        }

        // Both keeps every piece, so it is told by the pieces; one side, by what is left.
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
    /// direction (within a degree, as a slanted Extrude's axis) would go the way a rounding chose, and one that curves so far
    /// round that part of it faces the direction and part away (more than half of a cylinder's side) the way its middle
    /// happens to lie: each is refused, naming it.
    /// </summary>
    public static Result<Part> ThickenedTowards(System.Collections.Generic.IEnumerable<Face> faces, double thickness, Axis3D towards)
    {
        var all = faces.ToList();
        var up = towards.Direction.ToVector();
        foreach (var face in all)
        {
            FacesAlong(face, up);
        }

        return Kerf.Modeling.Operations.Thicken(all, thickness, new ModelThickenOptions { NormalOverride = up });
    }

    /// <summary>Whether the whole of a face faces along a direction (true) or away from it; refused where it does neither.</summary>
    public static bool FacesAlong(Face face, Vector3D up)
    {
        // How it faces the direction: the least and the most of its normals along it, over an even grid of it, only where
        // the face is, and along its edges, where a curved one turns the furthest.
        var (least, most) = (double.MaxValue, double.MinValue);
        void Take(double facing) => (least, most) = (System.Math.Min(least, facing), System.Math.Max(most, facing));
        Take(face.NormalAt().Dot(up));
        if (!face.TryGetPlane(out _))
        {
            for (var u = 0; u < 9; u++)
            {
                for (var v = 0; v < 9; v++)
                {
                    var (s, t) = ((u + 0.5) / 9, (v + 0.5) / 9);
                    if (face.IsInside(face.PositionAt(s, t), 1e-6))
                    {
                        Take(face.NormalAt(s, t).Dot(up));
                    }
                }
            }

            foreach (var edge in face.Edges().Where(e => e.Length > 1e-6))
            {
                for (var n = 0; n <= 16; n++)
                {
                    // Not quite to its ends: a cone's edge may end at its point, which has no normal.
                    Take(face.NormalAt(edge.PositionAt(System.Math.Clamp(n / 16.0, 1e-4, 1 - 1e-4))).Dot(up));
                }
            }
        }

        var degree = System.Math.Sin(System.Math.PI / 180);
        if (System.Math.Max(-least, most) < degree)
        {
            throw NoSide(face, "lies along that way (or within 1° of it), facing neither towards it nor away");
        }

        if (least < -degree && most > degree)
        {
            throw NoSide(face, "curves round so far that part of it faces that way and part of it away");
        }

        return most >= degree;
    }

    private static Refused NoSide(Face face, string why)
    {
        static string F(double x) => /*<*/Values.InWords.Figure(x, /*>*/(System.Math.Abs(x) < 5e-5 ? 0 : x).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)/*<*/)/*>*/;
        var c = face.Center();
        return new Refused(ThickenNoSide, $"The face at ({F(c.X)}, {F(c.Y)}, {F(c.Z)}) mm has no side to thicken to: it {why}.",
            "Choose another way for Towards, leave that face out, or choose Out or In for the Direction.");
    }
    // </exported>
}
