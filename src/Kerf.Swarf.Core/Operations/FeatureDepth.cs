using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using static Kerf.Modeling.Operations;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of phase 3's feature depth (an Extrude up to a face, through its target, tapered; a Chamfer's first face;
/// Scale's factor) as one piece of code, which the nodes run and the C# export writes into the class it exports (C9:
/// it runs without Swarf), so the graph and the code can't disagree: what the node refuses, the code throws, with the
/// same code and words (<see cref="Refused"/>). Between the markers only Kerf, System and LINQ are used, and every type
/// is written as the exported file's usings find it.
/// </summary>
public static class FeatureDepth
{
    /// <summary>The source between the markers, for the export, as SketchFollow's is.</summary>
    public static string ExportedCode()
    {
        using var stream = typeof(FeatureDepth).Assembly.GetManifestResourceStream("Kerf.Swarf.Core.Operations.FeatureDepth.cs")
                           ?? throw new InvalidOperationException("Swarf's own FeatureDepth.cs isn't embedded in it.");
        using var reader = new StreamReader(stream);
        // Read whatever line endings the file was checked out with (Windows writes \r\n), and written with \n.
        var lines = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var from = Array.FindIndex(lines, l => l.Trim() == "// <exported>");
        var to = Array.FindIndex(lines, l => l.Trim() == "// </exported>");
        var body = lines[(from + 1)..to].Select(l => l.Length == 0 ? l : "    " + l);
        return "\n    /// <summary>Swarf's rules for an Extrude up to a face, through or tapered, a Chamfer's first face and Scale's factor (C9).</summary>\n" +
               "    private static class FeatureDepth\n    {\n" + string.Join('\n', body).TrimEnd() + "\n    }\n";
    }

    // <exported>
    /// <summary>What a node refuses, thrown: its code, what is wrong and what to try, as the node says them.</summary>
    public sealed class Refused(string code, string said, string tryThis) : System.Exception(code + ": " + said)
    {
        public string Code { get; } = code;

        public string Said { get; } = said;

        public string Try { get; } = tryThis;
    }

    /// <summary>A refusal where a value is wanted.</summary>
    public static T Refuse<T>(string code, string said, string tryThis) => throw new Refused(code, said, tryThis);

    private const double Tolerance = 1e-6;

    // A figure as a maker reads it: up to four places, no trailing zeros, the invariant culture.
    private static string F(double x) => System.Math.Round(x, 4).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    // A figure that fits, rounded down to a hundredth, so the figure said is accepted when typed.
    private static double Down(double x) => System.Math.Floor(x * 100 - 1e-9) / 100;

    /// <summary>The way the faces extrude, each along its plane's normal as Kerf does: one way for them all, or refused.</summary>
    public static Vector3D OneWay(System.Collections.Generic.IReadOnlyList<Face> faces, string doing)
    {
        if (faces.Count == 0 || faces.Any(f => f.GeomType != GeomType.Plane))
        {
            throw new Refused("swarf.profile-faces-differ", $"To {doing}, the profile must be flat faces, and these aren't.",
                "Extrude a sketch, or flat faces of a solid.");
        }

        var normal = new Plane(faces[0]).ZDir.ToVector();
        if (faces.Any(f => new Plane(f).ZDir.ToVector().Dot(normal) < 1 - 1e-9))
        {
            throw new Refused("swarf.profile-faces-differ", $"The profile's faces don't all face the same way, so there is no one way to {doing}.",
                "Extrude faces that lie side by side, facing the same way, or give each its own Extrude.");
        }

        return normal;
    }

    // How far a shape reaches from the profile's plane, along a direction (and against it, as a negative least): its
    // tight box in the plane's own coordinates.
    private static (double Least, double Most) Along(Shape shape, Point3D from, Vector3D direction)
    {
        var box = new Plane(from, zDir: direction).ToLocalCoords(shape).Bounds(optimal: true);
        return (box.Min.Z, box.Max.Z);
    }

    /// <summary>
    /// Up to a face: the part of the profile's prism between the profile and the face, exactly. A prism long enough to
    /// pass the face is split by the face itself (Kerf's split by a face, where the face is), and the piece that holds
    /// the profile is kept, if the face closed it off: the piece doesn't reach the prism's far end, and holds the whole
    /// profile. It goes whichever way the face is (into the material first for a cut or an intersection), so a face behind
    /// the sketch, the first face into a solid from a sketch on its top, or one in the middle of a solid is reached alike.
    /// A taper isn't Kerf's here, and is refused.
    /// </summary>
    public static Part UpTo(System.Collections.Generic.IReadOnlyList<Face> faces, Face face, bool into, double taper)
    {
        if (taper != 0)
        {
            throw new Refused("swarf.taper-up-to-face", $"A taper can't go up to a face: Kerf extrudes up to a face only straight, so the taper of {F(taper)}° would be left out.",
                "Set the Taper to 0°; or, to keep the taper, choose One way for the Extent and give the distance to the face.");
        }

        var normal = OneWay(faces, "go up to a face");
        var starts = faces.Select(f => f.Center()).ToList();
        var notInTheWay = "Pick a face that lies across the profile's path, or move the sketch so the face is in front of or behind it.";
        if (face.GeomType == GeomType.Plane)
        {
            var across = new Plane(face).ZDir.ToVector().Dot(normal);
            if (System.Math.Abs(across) < 1e-9)
            {
                throw new Refused("swarf.up-to-not-reached", "The face lies along the way the profile goes, not across it, so the profile never ends on it.", notInTheWay);
            }

            if (System.Math.Abs(System.Math.Abs(across) - 1) < 1e-9 && starts.Any(p => System.Math.Abs((face.Center() - p).Dot(normal)) < Tolerance))
            {
                throw new Refused("swarf.up-to-not-reached", "The face is in the profile's own plane, so there is no way to go up to it.", notInTheWay);
            }
        }

        // Far enough to pass every point of the face either way, and 1 mm more.
        var (least, most) = Along(face, starts[0], normal);
        var reach = System.Math.Max(System.Math.Abs(least), System.Math.Abs(most)) + starts.Max(p => System.Math.Abs((p - starts[0]).Dot(normal))) + 1;
        var area = faces.Sum(f => f.Area);
        var touched = false;
        foreach (var sign in into ? new[] { -1.0, 1.0 } : new[] { 1.0, -1.0 })
        {
            // In the way: the prism touches the face, or holds it (a face inside the prism touches none of its sides).
            if (!Extrude(faces, sign * reach).TryGetValue(out var prism) ||
                (prism.Shape.DistanceTo(face) > Tolerance && !face.Vertices().Select(v => v.Center()).Append(face.Center()).Any(p => prism.IsInside(p))))
            {
                continue;
            }

            touched = true;
            ShapeList<Shape> pieces;
            try
            {
                pieces = prism.Shape.Split(face.AsShape(), Keep.All);
            }
            catch (System.Exception e) when (e is System.ArgumentException or System.InvalidOperationException)
            {
                continue;
            }

            // The pieces holding the profile: each has a face in a profile face's plane, facing along it.
            var way = sign * normal;
            var kept = new System.Collections.Generic.List<Shape>();
            var held = 0.0;
            var closed = true;
            foreach (var piece in pieces)
            {
                var foot = piece.Faces().Where(f => f.GeomType == GeomType.Plane && System.Math.Abs(new Plane(f).ZDir.ToVector().Dot(normal)) > 1 - 1e-9 &&
                                                    starts.Any(p => System.Math.Abs((f.Center() - p).Dot(normal)) < Tolerance)).ToList();
                if (foot.Count == 0)
                {
                    continue;
                }

                kept.Add(piece);
                held += foot.Sum(f => f.Area);
                // Reaching the prism's far end, the face didn't close it off there.
                var height = (foot[0].Center() - starts[0]).Dot(way);
                if (Along(piece, starts[0], way).Most >= height + reach - 1e-4)
                {
                    closed = false;
                }
            }

            if (kept.Count > 0 && closed && System.Math.Abs(held - area) <= 1e-6 * System.Math.Max(1, area))
            {
                return new Part(new ShapeList<Shape>(kept).Solids());
            }
        }

        throw touched
            ? new Refused("swarf.up-to-past-the-face", "The face doesn't lie across the whole of the profile's path: the profile is wider than the face where they meet, or the face crosses the profile itself.",
                "Make the profile fit inside the face where it meets it, or pick a face that covers it; or choose One way and give a distance.")
            : new Refused("swarf.up-to-not-reached", "The face is nowhere in the profile's way: extruded either way, the profile never meets it.", notInTheWay);
    }

    /// <summary>
    /// Through: how far, and which way (by its sign along the faces' normal), the profile goes right through the target,
    /// judged by the target's own material in line with the profile (within its prism, both ways), not by a box. It goes
    /// the way the material is, as far as its far end and 1 mm more; where there is material on both sides of the sketch,
    /// the way the sketch faces, along its normal, and says so (<paramref name="both"/>, with how deep the other side
    /// is). Null where none of the target is in line.
    /// </summary>
    public static double? ThroughDistance(Part target, System.Collections.Generic.IReadOnlyList<Face> faces, out bool both, out double behind)
    {
        var normal = OneWay(faces, "go through the target");
        var start = faces[0].Center();
        var box = target.Shape.Bounds();
        var reach = box.Diagonal + (box.Center() - start).Magnitude + 1;
        (both, behind) = (false, 0);
        var line = Extrude(faces, reach, new ExtrudeOptions { Both = true }).Value;
        if (!target.Common(line).TryGetValue(out var inLine) || inLine.Solids().Count == 0 || inLine.Volume <= Tolerance)
        {
            return null;
        }

        var (least, most) = Along(inLine.Shape, start, normal);
        var (ahead, back) = (most, -least);
        if (ahead > Tolerance && back > Tolerance)
        {
            (both, behind) = (true, back);
            return ahead + 1;
        }

        return ahead > Tolerance ? ahead + 1 : -(back + 1);
    }

    /// <summary>The Extrude through the target, as the node makes it (a cut or an intersection only).</summary>
    public static Part Through(Part target, System.Collections.Generic.IReadOnlyList<Face> faces, double taper, bool cutOrIntersect)
    {
        if (!cutOrIntersect)
        {
            throw new Refused("swarf.through-needs-a-cut", "Through cuts right through the target, so it works only for a cut or an intersection: a new solid or a join has nothing to go through.",
                "Choose Cut (or Intersect) for the Result; or, for a new solid or a join, choose One way and give the distance, or Up to a face.");
        }

        var distance = ThroughDistance(target, faces, out _, out _)
                       ?? throw new Refused("swarf.through-misses", "None of the target lies in line with the profile, either way, so going through it cuts nothing.",
                           "Move the sketch so the target lies across its path, or check the Target.");
        // The taper is judged over the material really in line; the 1 mm past it, which only makes sure the cut leaves
        // no skin, is shortened where it would close the profile, never refused for it.
        var depth = System.Math.Abs(distance) - 1;
        TaperFits(faces, depth, taper, through: true);
        var margin = 1.0;
        while (taper != 0 && margin > 1e-3 && Breaks(faces, (depth + margin) * System.Math.Tan(System.Math.Abs(taper) * System.Math.PI / 180), taper) is not null)
        {
            margin /= 2;
        }

        return Tapered(faces, System.Math.Sign(distance) * (depth + margin), false, taper, through: true);
    }

    /// <summary>
    /// What goes when every side of the profile moves by <paramref name="by"/> (in for a positive taper, out for a
    /// negative one), or null if the profile stays whole: a face or a hole closing; a hole running into the edge or
    /// another hole; or, growing, two of the profile's faces meeting, which the offset of them together doesn't show (it
    /// keeps both, overlapping), so each face is grown on its own and each pair tried, touching counted as meeting: two
    /// solids that meet along an edge are neither one solid nor apart.
    /// </summary>
    private static string? Breaks(System.Collections.Generic.IReadOnlyList<Face> faces, double by, double taper)
    {
        var holes = faces.Sum(f => f.InnerWires().Count);
        bool Whole(System.Collections.Generic.IEnumerable<Face> of) =>
            Offset(of.Select(f => (Shape)f), taper > 0 ? -by : by).TryGetValue(out var grown) && grown.Faces().Count >= of.Count() && grown.Faces().All(f => f.Area > Tolerance);
        if (!Offset(faces.Select(f => (Shape)f), taper > 0 ? -by : by).TryGetValue(out var all) || all.Faces().Count == 0)
        {
            return taper > 0
                ? holes > 0 && Whole(faces.Select(f => Face.Make(f.OuterWire()))) ? "a hole runs into the edge or another hole" : "the profile closes"
                : holes > 0 ? "a hole closes" : "two of the profile's faces run into each other";
        }

        var now = all.Faces();
        if (now.Count < faces.Count)
        {
            return taper > 0 ? "part of the profile closes" : "two of the profile's faces run into each other";
        }

        if (now.Any(f => f.Area <= Tolerance))
        {
            return "the profile closes";
        }

        if (now.Sum(f => f.InnerWires().Count) < holes)
        {
            return taper > 0 ? "a hole runs into the edge or another hole" : "a hole closes";
        }

        if (taper < 0 && faces.Count > 1)
        {
            var grown = new System.Collections.Generic.List<Shape>();
            foreach (var f in faces)
            {
                if (!Offset((Shape)f, by).TryGetValue(out var one))
                {
                    return "two of the profile's faces run into each other";
                }

                grown.Add(one.Shape);
            }

            for (var m = 0; m < grown.Count; m++)
            {
                var near = grown[m].Bounds();
                for (var n = m + 1; n < grown.Count; n++)
                {
                    var other = grown[n].Bounds();
                    var apart = near.Min.X > other.Max.X + Tolerance || other.Min.X > near.Max.X + Tolerance ||
                                near.Min.Y > other.Max.Y + Tolerance || other.Min.Y > near.Max.Y + Tolerance ||
                                near.Min.Z > other.Max.Z + Tolerance || other.Min.Z > near.Max.Z + Tolerance;
                    if (!apart && grown[m].DistanceTo(grown[n]) <= Tolerance)
                    {
                        var (c, d) = (faces[m].Center(), faces[n].Center());
                        return $"the profile's faces at ({F(c.X)}, {F(c.Y)}, {F(c.Z)}) and ({F(d.X)}, {F(d.Y)}, {F(d.Z)}) run into each other";
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a taper over a distance keeps the profile whole, worked out before Kerf is asked (<see cref="Breaks"/>):
    /// every face and every hole kept, none closing and none meeting another. Refused where it doesn't, saying what goes
    /// and how far along, and the most taper and the longest Distance that fit, each rounded down so it works when typed:
    /// the Distance as the maker types it (Symmetric's whole length, both sides), and for Through, where no length is
    /// typed, the taper alone.
    /// </summary>
    public static void TaperFits(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, double taper, bool through = false, bool symmetric = false)
    {
        if (taper == 0)
        {
            return;
        }

        var tan = System.Math.Tan(System.Math.Abs(taper) * System.Math.PI / 180);
        var side = System.Math.Abs(distance);
        if (Breaks(faces, side * tan, taper) is not { } what)
        {
            return;
        }

        var over = through ? $"through the target, {F(side)} mm of it in line"
            : symmetric ? $"over a Distance of {F(2 * side)} mm, Symmetric ({F(side)} mm each side)"
            : $"over a Distance of {F(side)} mm";
        if (Breaks(faces, 1e-4, taper) is not null)
        {
            throw new Refused("swarf.taper-closes", $"A taper of {F(taper)}° {over} can't be made: {what} as soon as the sides lean {(taper > 0 ? "in" : "out")}.",
                taper > 0 ? "Lean the sides out (a negative taper) or make the extrusion straight." : "Lean the sides in (a positive taper), make the extrusion straight, or move the faces apart.");
        }

        // The most each side can move and the profile still whole, to a part in a hundred thousand.
        var (fits, fails) = (0.0, side * tan);
        for (var n = 0; n < 24; n++)
        {
            var mid = (fits + fails) / 2;
            (fits, fails) = Breaks(faces, mid, taper) is null ? (mid, fails) : (fits, mid);
        }

        var mostTaper = Down(System.Math.Atan(fits / side) * 180 / System.Math.PI) * System.Math.Sign(taper);
        var mostDistance = Down((symmetric ? 2 : 1) * fits / tan);
        throw new Refused("swarf.taper-closes",
            $"A taper of {F(taper)}° {over} can't be made: {what} {F(System.Math.Round(fails / tan, 2))} mm along{(symmetric ? " each side" : "")}, where each side has moved {F(System.Math.Round(fails, 2))} mm.",
            through ? $"Make the taper at most {F(mostTaper)}°." : $"Make the taper at most {F(mostTaper)}°, or the Distance at most {F(mostDistance)} mm.");
    }

    /// <summary>The faces extruded by a distance (each way where <paramref name="both"/>), tapered, checked before and after:
    /// the solid must be the distance long, and whole.</summary>
    public static Part Tapered(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper, bool through = false)
    {
        var normal = OneWay(faces, "taper the extrusion");
        if (!through)
        {
            TaperFits(faces, distance, taper, false, both);
        }

        var closes = new Refused("swarf.taper-closes", $"A taper of {F(taper)}° can't be made here: the sides cross, or Kerf couldn't build them.",
            "Make the taper smaller or the distance shorter.");
        Part made;
        try
        {
            made = Extrude(faces, distance, new ExtrudeOptions { Both = both, Taper = taper }).Value;
        }
        catch (System.Exception e) when (e is System.InvalidOperationException or System.ArgumentException)
        {
            throw closes;
        }

        var (least, most) = Along(made.Shape, faces[0].Center(), normal);
        var (wantLeast, wantMost) = both ? (-System.Math.Abs(distance), System.Math.Abs(distance)) : distance > 0 ? (0.0, distance) : (distance, 0.0);
        if (!made.IsValid || System.Math.Abs(least - wantLeast) > 1e-4 || System.Math.Abs(most - wantMost) > 1e-4)
        {
            throw closes;
        }

        return made;
    }

    /// <summary>
    /// A chamfer of two lengths (or a length and an angle, given as the second length it makes), as the node makes it:
    /// where Kerf can't, and the Length fits with a sliver on the other face, it is the second figure that doesn't, and
    /// the most that fits is found by trying, to a hundredth, and said, so the figure typed works. Else Kerf's own failure.
    /// </summary>
    public static Result<Part> Chamfered(Part solid, System.Collections.Generic.IReadOnlyList<Edge> edges, Face face, double length, double second, double? angle)
    {
        var made = angle is { } a ? Chamfer(solid, edges, length, null, a, face) : Chamfer(solid, edges, length, second, null, face);
        if (made.TryGetValue(out _))
        {
            return made;
        }

        bool Fits(double other) => Chamfer(solid, edges, length, other, null, face).TryGetValue(out _);
        const double sliver = 0.01;
        if (second <= sliver || !Fits(sliver))
        {
            return made;
        }

        var (fits, fails) = (sliver, second);
        for (var n = 0; n < 16; n++)
        {
            var mid = (fits + fails) / 2;
            (fits, fails) = Fits(mid) ? (mid, fails) : (fits, mid);
        }

        if (angle is { } given)
        {
            var most = Down(System.Math.Atan(fits / length) * 180 / System.Math.PI);
            throw new Refused("modeling.chamfer-failed",
                $"The Angle, {F(given)}°, makes the bevel cut back {F(System.Math.Round(second, 3))} mm along the other face, more than fits: with a Length of " +
                $"{F(length)} mm, the most angle that fits is {F(most)}°.",
                $"Make the Angle at most {F(most)}°, or the Length smaller.");
        }

        throw new Refused("modeling.chamfer-failed",
            $"The Second length, {F(second)} mm, is too long for the other face beside the edges: with a Length of {F(length)} mm, the most that fits is {F(Down(fits))} mm.",
            $"Make the Second length at most {F(Down(fits))} mm, or the Length smaller.");
    }

    /// <summary>A Chamfer's first face: one face, every edge one of its edges.</summary>
    public static Face FirstFace(ShapeList<Face> faces, System.Collections.Generic.IReadOnlyList<Edge> edges, string kind)
    {
        if (faces.Count != 1)
        {
            throw new Refused("swarf.chamfer-one-face", $"A chamfer of {kind} measures its first length on one face, and {faces.Count} are chosen.",
                "Click the one face the first length lies on in the view, or choose a rule that selects one face.");
        }

        var own = faces[0].Edges();
        for (var n = 0; n < edges.Count; n++)
        {
            if (!own.Any(e => e.IsSame(edges[n])))
            {
                throw new Refused("swarf.chamfer-edge-off-face", $"Edge {n} (numbered from 0) isn't one of the first face's edges, so which side each length goes on there isn't said.",
                    "Chamfer only edges round the first face (the edges of that face), or give the edges of another face a Chamfer of their own.");
            }
        }

        return faces[0];
    }

    /// <summary>Scale's factor: more than 0.</summary>
    public static double Factor(double factor) => factor > 0 ? factor
        : factor == 0 ? Refuse<double>("swarf.scale-factor", "A factor of 0 would shrink it to nothing.", "Give a factor more than 0: 0.5 halves every size, 2 doubles it.")
        : Refuse<double>("swarf.scale-factor", $"A factor of {F(factor)} is less than 0, which would turn it inside out through the point, mirrored.",
            $"To mirror it, use Mirror; to scale it, give a factor more than 0 ({F(-factor)}, say), then mirror it if you mean to.");
    // </exported>
}
