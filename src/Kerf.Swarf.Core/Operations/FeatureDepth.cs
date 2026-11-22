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
    private static string F(double x)
    {
        // Never "-0": a figure that rounds to nothing is 0.
        var r = System.Math.Round(x, 4);
        return (r == 0 ? 0 : r).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
    }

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
        // no skin, is shortened in the plane alone (no build) where the outline wouldn't keep its shape that far.
        var sign = System.Math.Sign(distance);
        var depth = System.Math.Abs(distance) - 1;
        if (taper == 0)
        {
            return Tapered(faces, distance, false, 0);
        }

        var tan = System.Math.Tan(System.Math.Abs(taper) * System.Math.PI / 180);
        var margin = 1.0;
        if (Outline(faces, depth * tan, taper) is null)
        {
            for (var n = 0; n < 10 && Outline(faces, (depth + margin) * tan, taper) is not null; n++)
            {
                margin /= 2;
            }
        }

        return Tapered(faces, sign * (depth + margin), false, taper, inLine: depth);
    }

    /// <summary>What a test counts and switches (the builds a refusal costs; the first rule off, to show the second
    /// guard alone catches what it should). Nothing outside a test sets it.</summary>
    public sealed class Probe
    {
        public int Builds { get; set; }

        public int FaceBuilds { get; set; }

        public bool NoShapeRule { get; init; }

        public int Outlines { get; set; }

        public System.TimeSpan InOutlines { get; set; }

        public System.TimeSpan InBuilds { get; set; }
    }

    /// <summary>The probe of the test running, if any, as its own: flowing with its awaits, never another test's.</summary>
    public static readonly System.Threading.AsyncLocal<Probe?> Probing = new();

    // A figure a maker reads for an area: to a hundredth.
    private static string Area(double area) => F(System.Math.Round(area, 2));

    // A face a maker can find: which it is from the left (where there are several), its area and where it is.
    private static string Name(Face face, System.Collections.Generic.IReadOnlyList<Face> faces)
    {
        var c = face.Center();
        var nth = faces.Count > 1 ? $"the {Nth(faces.OrderBy(f => f.Center().X).ToList().IndexOf(face) + 1)} face from the left, " : "the face ";
        return $"{nth}of {Area(face.Area)} mm² at ({F(c.X)}, {F(c.Y)}, {F(c.Z)})";
    }

    // Two faces that meet; where they share a centre, the smaller as the one inside the other.
    private static string Pair(Face a, Face b, System.Collections.Generic.IReadOnlyList<Face> faces)
    {
        if ((a.Center() - b.Center()).Magnitude <= 1e-6)
        {
            var (outer, inner) = a.Area >= b.Area ? (a, b) : (b, a);
            return $"{Name(outer, faces)} and the face of {Area(inner.Area)} mm² inside it";
        }

        return $"{Name(a, faces)} and {Name(b, faces)}";
    }

    private static string Nth(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    // Kerf couldn't build the taper at all (it threw, or failed its result): told apart from what it built and was wrong.
    private const string NotBuilt = "Kerf couldn't build the tapered sides";

    // The mitred offset can't be made of this outline at all, even a hair: only what Kerf builds can judge it.
    private const string CantOffset = "the profile can't be offset";

    // What the outline is: each face's loops, and the corners in each loop (where two sides meet at an angle), so two
    // outlines of the same shape compare equal. Corners, not edges: an offset may cut a circle or a smooth run of arcs into
    // other pieces without changing its shape, but a side shrinking to nothing, or a gap closing, takes corners away.
    private static System.Collections.Generic.List<string> ShapeOf(System.Collections.Generic.IEnumerable<Face> faces) =>
        [.. faces.Select(f => string.Join(",", new[] { f.OuterWire() }.Concat(f.InnerWires()).Select(Corners).Order()))
                 .Order(System.StringComparer.Ordinal)];

    // The corners of a loop: its ends where the sides' tangents differ. Each side's ends and tangents are asked of Kerf
    // once; matching them is plain arithmetic.
    private static int Corners(Wire loop)
    {
        var ends = new System.Collections.Generic.List<(Point3D At, Vector3D Tangent)>();
        foreach (var e in loop.Edges())
        {
            ends.Add((e.PositionAt(0), e.TangentAt(0.0)));
            ends.Add((e.PositionAt(1), e.TangentAt(1.0)));
        }

        var corners = 0;
        var seen = new bool[ends.Count];
        for (var m = 0; m < ends.Count; m++)
        {
            if (seen[m])
            {
                continue;
            }

            for (var n = m + 1; n < ends.Count; n++)
            {
                if (!seen[n] && (ends[m].At - ends[n].At).Magnitude < 1e-6)
                {
                    (seen[m], seen[n]) = (true, true);
                    if (ends[m].Tangent.Cross(ends[n].Tangent).Magnitude > 1e-4)
                    {
                        corners++;
                    }

                    break;
                }
            }
        }

        return corners;
    }

    // Whether a taper stays in the outline's own words where it fails: an edge, a gap or a neck, not a closing.
    private static bool ChangesShape(string what) => what.StartsWith("an edge", System.StringComparison.Ordinal) ||
                                                     what.StartsWith("a gap", System.StringComparison.Ordinal) ||
                                                     what.StartsWith("a neck", System.StringComparison.Ordinal);

    /// <summary>
    /// The first rule, in the plane alone: Kerf's draft carries each side of the outline straight along, so a taper is
    /// right only while the outline keeps its shape. The mitred offset (Kerf's own construction, sharp corners kept) by
    /// how far each side has moved must have the same faces, the same loops in each and the same edges in each loop as the
    /// profile, and, leaning out, faces that were apart must stay apart (each grown on its own, boxes first). Edges and
    /// loops lost don't come back, so the far end is enough. Null where it keeps its shape; <see cref="CantOffset"/> where
    /// the offset can't be made at all.
    /// </summary>
    private static string? Outline(System.Collections.Generic.IReadOnlyList<Face> faces, double by, double taper, System.Collections.Generic.List<string>? start = null,
                                   bool quick = false)
    {
        if (Probing.Value is not { } probe)
        {
            return Outlined(faces, by, taper, start, quick);
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            return Outlined(faces, by, taper, start, quick);
        }
        finally
        {
            probe.Outlines++;
            probe.InOutlines += watch.Elapsed;
        }
    }

    // Quick, for a search: whether it keeps its shape is all that is asked, so a failed offset isn't told apart further.
    private static string? Outlined(System.Collections.Generic.IReadOnlyList<Face> faces, double by, double taper, System.Collections.Generic.List<string>? start, bool quick)
    {
        if (by <= 0 || taper == 0)
        {
            return null;
        }

        var mitred = new OffsetOptions { Kind = Kind.Intersection };
        var amount = taper > 0 ? -by : by;
        var holes = faces.Sum(f => f.InnerWires().Count);
        // Which goes, shrinking: where the profile with its holes filled would still be whole, a hole closed it.
        bool Filled() => holes > 0 && Offset(faces.Select(f => (Shape)Face.Make(f.OuterWire())), amount, mitred).TryGetValue(out var outline) &&
                         outline.Faces().Count >= faces.Count && outline.Faces().All(f => f.Area > Tolerance);
        if (!Offset(faces.Select(f => (Shape)f), amount, mitred).TryGetValue(out var all) || all.Faces().Count == 0)
        {
            if (quick)
            {
                return CantOffset;
            }

            if (!Offset(faces.Select(f => (Shape)f), System.Math.Sign(amount) * 1e-3, mitred).TryGetValue(out var hair) || hair.Faces().Count == 0)
            {
                return CantOffset;
            }

            return taper > 0 ? Filled() ? "a hole runs into the edge or another hole" : "the profile, or a part of it, narrows to nothing" : "two of the profile's faces run into each other";
        }

        var now = all.Faces();
        var loops = now.Sum(f => f.InnerWires().Count);
        if (now.Count < faces.Count)
        {
            if (quick)
            {
                return "part of the profile closes";
            }

            return taper > 0 ? Filled() ? "a hole runs into the edge or another hole" : "part of the profile closes" : "two of the profile's faces run into each other";
        }

        if (now.Count > faces.Count)
        {
            return "a neck in the profile closes, parting it in two";
        }

        if (now.Any(f => f.Area <= Tolerance))
        {
            return "the profile, or a part of it, narrows to nothing";
        }

        if (loops < holes)
        {
            return taper > 0 ? "a hole runs into the edge or another hole" : "a hole closes";
        }

        if (loops > holes)
        {
            return "a gap in the profile closes, shutting a hole inside it";
        }

        if (!ShapeOf(now).SequenceEqual(start ?? ShapeOf(faces)))
        {
            return taper > 0 ? "an edge of the profile shrinks to nothing" : "a gap in the profile closes";
        }

        if (taper < 0 && faces.Count > 1)
        {
            // Each face's box grown by the lean rules out nearly every pair before anything exact is asked.
            var boxes = faces.Select(f => f.Bounds()).ToList();
            System.Collections.Generic.List<Shape?> grown = [.. faces.Select(_ => (Shape?)null)];
            Shape? GrownFace(int k) => grown[k] ??= Offset((Shape)faces[k], by, mitred).TryGetValue(out var one) ? one.Shape : null;
            var reach = 2 * by * 1.5 + Tolerance; // a mitred corner reaches further than the lean, and both faces grow
            for (var m = 0; m < faces.Count; m++)
            {
                for (var n = m + 1; n < faces.Count; n++)
                {
                    var (p, q) = (boxes[m], boxes[n]);
                    if (p.Min.X > q.Max.X + reach || q.Min.X > p.Max.X + reach || p.Min.Y > q.Max.Y + reach || q.Min.Y > p.Max.Y + reach ||
                        p.Min.Z > q.Max.Z + reach || q.Min.Z > p.Max.Z + reach)
                    {
                        continue;
                    }

                    if (GrownFace(m) is { } a && GrownFace(n) is { } b && a.DistanceTo(b) <= Tolerance)
                    {
                        return $"{Pair(faces[m], faces[n], faces)} run into each other";
                    }
                }
            }
        }

        return null;
    }

    // The area of the outline offset as the taper moves its sides, for the volume the profile describes.
    private static double OffsetArea(System.Collections.Generic.IReadOnlyList<Face> faces, double by, double taper) =>
        by <= 0 ? faces.Sum(f => f.Area)
        : Offset(faces.Select(f => (Shape)f), taper > 0 ? -by : by, new OffsetOptions { Kind = Kind.Intersection }).Value.Faces().Sum(f => f.Area);

    /// <summary>
    /// The one judge of a taper (feature depth, after its fourth review): accepted exactly when this says nothing. First
    /// the outline must keep its shape (<see cref="Outline"/>). Then what Kerf's taper built, once: built at all, valid,
    /// the distance long, its solids neither overlapping nor touching (boxes first), its far end's loops not crossing;
    /// and, a second guard independent of the first, its volume that of the outline's sides carried straight on: the
    /// mitred offset's area integrated along the length, which Simpson's rule (start, middle, far end) gives exactly while
    /// the outline keeps its shape, as each area is a quadratic in how far the sides have moved. The guard applies where
    /// Kerf drafts the sides (every edge a line or an arc); a side of any other curve Kerf lofts to the offset copy, whose
    /// volume isn't that integral, and where the outline can't be offset there is nothing to integrate: there it can't speak.
    /// </summary>
    private static string? Judge(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper, out Part made, bool shapeKnown = false) =>
        Judge(faces, distance, both, taper, out made, out _, shapeKnown);

    // The same, saying whether what it found was found in the plane (by the outline) rather than in what Kerf built.
    private static string? Judge(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper, out Part made, out bool inPlane, bool shapeKnown = false)
    {
        made = default!;
        inPlane = false;
        var normal = OneWay(faces, "taper the extrusion");
        var by = System.Math.Abs(distance) * System.Math.Tan(System.Math.Abs(taper) * System.Math.PI / 180);
        // Known to keep its shape (an advised figure, inside what the search found), the plane isn't asked again.
        var outline = shapeKnown || Probing.Value is { NoShapeRule: true } ? null : Outline(faces, by, taper);
        if (outline is { } what && what != CantOffset)
        {
            inPlane = true;
            return what;
        }

        var counting = Probing.Value;
        var building = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            if (!Extrude(faces, distance, new ExtrudeOptions { Both = both, Taper = taper }).TryGetValue(out var built))
            {
                return NotBuilt;
            }

            made = built;
        }
        catch (System.Exception e) when (e is not System.OperationCanceledException and not System.OutOfMemoryException)
        {
            return NotBuilt;
        }
        finally
        {
            if (counting is not null)
            {
                counting.Builds++;
                counting.InBuilds += building.Elapsed;
            }
        }

        var start = faces[0].Center();
        var (least, most) = Along(made.Shape, start, normal);
        var (wantLeast, wantMost) = both ? (-System.Math.Abs(distance), System.Math.Abs(distance)) : distance > 0 ? (0.0, distance) : (distance, 0.0);
        if (!made.IsValid || System.Math.Abs(least - wantLeast) > 1e-4 || System.Math.Abs(most - wantMost) > 1e-4)
        {
            return "the sides cross each other";
        }

        // Its solids, one a face: none may meet another, touching included.
        var solids = made.Solids();
        for (var m = 0; m < solids.Count; m++)
        {
            for (var n = m + 1; n < solids.Count; n++)
            {
                if (Near(solids[m].Bounds(), solids[n].Bounds()) && solids[m].DistanceTo(solids[n]) <= Tolerance)
                {
                    var first = faces.FirstOrDefault(f => solids[m].DistanceTo(f) <= Tolerance);
                    var second = faces.FirstOrDefault(f => solids[n].DistanceTo(f) <= Tolerance);
                    return $"{Pair(first, second, faces)} run into each other";
                }
            }
        }

        // Its far end (each end, both ways): no loop crossing itself or another, judged by its edges, those that don't
        // share an end tried pairwise, boxes first.
        foreach (var off in both ? new[] { distance, -distance } : new[] { distance })
        {
            foreach (var cap in made.Faces().Where(f => f.GeomType == GeomType.Plane && System.Math.Abs(new Plane(f).ZDir.ToVector().Dot(normal)) > 1 - 1e-9 &&
                                                         System.Math.Abs((f.Center() - start).Dot(normal) - off) < 1e-6))
            {
                var edges = cap.Edges();
                for (var m = 0; m < edges.Count; m++)
                {
                    var ends = edges[m].Vertices();
                    for (var n = m + 1; n < edges.Count; n++)
                    {
                        if (edges[n].Vertices().Any(v => ends.Any(e => e.IsSame(v))) || !Near(edges[m].Bounds(), edges[n].Bounds()))
                        {
                            continue;
                        }

                        if (edges[m].DistanceTo(edges[n]) <= Tolerance)
                        {
                            return "the sides cross each other";
                        }
                    }
                }
            }
        }

        // The second guard: the volume the outline's straight sides describe.
        if (outline != CantOffset && faces.All(f => f.Edges().All(e => e.GeomType is GeomType.Line or GeomType.Circle)))
        {
            // Gauss's three-point rule: with straight sides each area is a quadratic in how far the sides have moved,
            // which it integrates exactly (as Simpson's would); where arcs meet at a corner the corner moves along a curve
            // and the area isn't quite a quadratic, and Gauss's rule, exact to the fifth degree, still meets the tolerance
            // with three offsets where Simpson's would need nine.
            var h = System.Math.Abs(distance);
            var spread = System.Math.Sqrt(0.6) / 2;
            var described = (both ? 2 : 1) * h / 18 *
                            (5 * OffsetArea(faces, by * (0.5 - spread), taper) + 8 * OffsetArea(faces, by / 2, taper) + 5 * OffsetArea(faces, by * (0.5 + spread), taper));
            if (System.Math.Abs(made.Volume - described) > 1e-5 * System.Math.Max(1, described))
            {
                return $"the tapered solid Kerf built isn't the one the profile describes: it holds {F(System.Math.Round(made.Volume, 3))} mm³, where the " +
                       $"profile's sides carried straight on hold {F(System.Math.Round(described, 3))} mm³";
            }
        }

        return null;
    }

    // Whether two boxes come within the tolerance of each other.
    private static bool Near(BoundingBox a, BoundingBox b) =>
        !(a.Min.X > b.Max.X + Tolerance || b.Min.X > a.Max.X + Tolerance || a.Min.Y > b.Max.Y + Tolerance ||
          b.Min.Y > a.Max.Y + Tolerance || a.Min.Z > b.Max.Z + Tolerance || b.Min.Z > a.Max.Z + Tolerance);

    /// <summary>The most Kerf builds of the whole profile a refusal costs: the one asked for, and one to confirm each of
    /// the two figures it advises.</summary>
    public const int MostBuilds = 3;

    /// <summary>
    /// The refusal of a taper the judge refused. Where the outline doesn't keep its shape, how far along and the most
    /// taper and Distance that fit are searched on the outline in the plane alone (no build), rounded down, and each
    /// confirmed by one build; a figure the build doesn't confirm is left out, never searched again. Where only the built
    /// solid could judge, what is true is said without figures. Where Kerf can't build the taper at all, even a slight
    /// one, the faces it can't are named (each tried alone).
    /// </summary>
    private static Refused Refusal(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper, string what, double? inLine = null,
                                   bool inPlane = false)
    {
        var through = inLine is not null;
        var side = inLine ?? System.Math.Abs(distance);
        var over = through ? $"through the target, {F(side)} mm of it in line"
            : both ? $"over a Distance of {F(2 * side)} mm, Symmetric ({F(side)} mm each side)"
            : $"over a Distance of {F(side)} mm";
        var lean = System.Math.Sign(taper) * 0.01;
        var cannot = what != NotBuilt ? new System.Collections.Generic.List<Face>() : faces.Where(f =>
        {
            if (Probing.Value is { } probe)
            {
                probe.FaceBuilds++;
            }

            try
            {
                return !Extrude([f], distance, new ExtrudeOptions { Both = both, Taper = lean }).TryGetValue(out _);
            }
            catch (System.Exception e) when (e is not System.OperationCanceledException and not System.OutOfMemoryException)
            {
                return true;
            }
        }).ToList();
        if (cannot.Count > 0)
        {
            // Counted from the left, as a line of text reads, so each can be found.
            var order = faces.OrderBy(f => f.Center().X).ToList();
            var counted = string.Join(", ", cannot.Select(f => order.IndexOf(f) + 1).Order().Select(Nth));
            var named = cannot.Count == 1 ? Name(cannot[0], faces)
                : $"{cannot.Count} of the profile's {faces.Count} faces (the {counted} from the left), among them {Name(cannot[0], faces)} and {Name(cannot[1], faces)},";
            return new Refused("swarf.taper-not-built",
                $"Kerf can't taper {named} leaning {(taper > 0 ? "in" : "out")}, however slightly: {(cannot.Count == 1 ? "its" : "their")} sides include free-form curves, which Kerf " +
                "0.9.0 tapers by lofting each edge loop to an offset copy, and for these the offset or the loft fails. (A font's letters are drawn " +
                "with such curves, so text often can't be tapered.)",
                "Extrude it straight, with a Taper of 0°; or taper a profile drawn with lines and arcs, which Kerf drafts.");
        }

        var tan = System.Math.Tan(System.Math.Abs(taper) * System.Math.PI / 180);
        var moved = side * tan;
        var outline = inPlane ? what : Outline(faces, moved, taper);
        if (outline != what)
        {
            // The outline keeps its shape, or can't be offset: only the built solid judged, and there is nothing to search.
            return new Refused("swarf.taper-closes", $"A taper of {F(taper)}° {over} can't be made: {(what == NotBuilt ? "Kerf couldn't build the tapered sides" : what)}.",
                "Make the taper smaller or the extrusion shorter; Swarf can't say by how much here.");
        }

        // How far each side can move with the outline keeping its shape: the plane alone, halving until the figures it
        // gives (a Distance to a hundredth, a taper to a hundredth of a degree) are settled, and never more than 40 times.
        var start = ShapeOf(faces);
        var (fits, fails) = (0.0, moved);
        var fine = System.Math.Min(0.0002 * tan, side * 2e-6);
        // Loops that move towards each other meet when each has moved half the gap between them (holes in a face growing
        // as it shrinks; separate faces growing). Tried first, as two offsets settle it where that is what happens.
        if (Gap(faces, moved, taper) is { } half && half < moved)
        {
            // Either side of it by more than touching's tolerance, which counts as meeting.
            var (below, above) = (half - 2 * Tolerance, half + 2 * Tolerance);
            if (Outline(faces, above, taper, start, quick: true) is not null)
            {
                (fits, fails) = Outline(faces, below, taper, start, quick: true) is null ? (below, above) : (0.0, below);
            }
        }

        for (var n = 0; n < 40 && fails - fits > fine; n++)
        {
            var mid = (fits + fails) / 2;
            (fits, fails) = Outline(faces, mid, taper, start, quick: true) is null ? (mid, fails) : (fits, mid);
        }

        // Where an edge shrinks to nothing or a gap closes: the shortest edge just before.
        var place = "";
        if (ChangesShape(outline) && fits > 0 &&
            Offset(faces.Select(f => (Shape)f), taper > 0 ? -fits : fits, new OffsetOptions { Kind = Kind.Intersection }).TryGetValue(out var before))
        {
            var shortest = before.Edges().OrderBy(e => e.Length).First().Center();
            place = $" near ({F(shortest.X)}, {F(shortest.Y)}, {F(shortest.Z)})";
        }

        // The advised figures, rounded down, each confirmed by one build; one not confirmed is left out.
        var advice = new System.Collections.Generic.List<string>();
        var mostTaper = Down(System.Math.Atan(fits / side) * 180 / System.Math.PI);
        if (mostTaper > 0 && Judge(faces, System.Math.Sign(distance) * side, both, System.Math.Sign(taper) * mostTaper, out _, shapeKnown: true) is null)
        {
            advice.Add($"the taper at most {F(System.Math.Sign(taper) * mostTaper)}°");
        }

        var mostDistance = Down((both ? 2 : 1) * fits / tan);
        if (!through && mostDistance > 0 && Judge(faces, System.Math.Sign(distance) * mostDistance / (both ? 2 : 1), both, taper, out _, shapeKnown: true) is null)
        {
            advice.Add($"the Distance at most {F(mostDistance)} mm");
        }

        var at = System.Math.Round(fails / tan, 2);
        var limit = ChangesShape(outline)
            ? " Swarf can't yet taper past where the profile changes shape: Kerf's draft carries each side straight on, and past there it " +
              "builds a solid that crosses itself."
            : "";
        return new Refused("swarf.taper-closes",
            $"A taper of {F(taper)}° {over} can't be made: {outline}{place} {F(at)} mm along{(both ? " each side" : "")}, where each side has moved " +
            $"{F(System.Math.Round(fails, 2))} mm.{limit}",
            advice.Count == 0 ? "Make the taper smaller or the extrusion shorter." : $"Make {string.Join(", or ", advice)}.");
    }

    // Half the least gap between loops the taper moves towards each other, within reach of the lean (boxes first); null
    // where none do.
    private static double? Gap(System.Collections.Generic.IReadOnlyList<Face> faces, double moved, double taper)
    {
        var loops = new System.Collections.Generic.List<(Wire Wire, int Face, bool Hole, BoundingBox Box)>();
        for (var k = 0; k < faces.Count; k++)
        {
            loops.Add((faces[k].OuterWire(), k, false, faces[k].OuterWire().Bounds()));
            loops.AddRange(faces[k].InnerWires().Select(w => (w, k, true, w.Bounds())));
        }

        double? least = null;
        var reach = 2 * moved * 1.5 + Tolerance;
        for (var m = 0; m < loops.Count; m++)
        {
            for (var n = m + 1; n < loops.Count; n++)
            {
                var (a, b) = (loops[m], loops[n]);
                // Shrinking, a hole grows towards its own face's edge, another hole, or a face inside it; growing, faces grow
                // towards each other and into a hole of another face.
                var towards = taper > 0
                    ? a.Face == b.Face ? a.Hole || b.Hole : a.Hole != b.Hole
                    : a.Face != b.Face && !(a.Hole && b.Hole);
                if (!towards || a.Box.Min.X > b.Box.Max.X + reach || b.Box.Min.X > a.Box.Max.X + reach || a.Box.Min.Y > b.Box.Max.Y + reach ||
                    b.Box.Min.Y > a.Box.Max.Y + reach || a.Box.Min.Z > b.Box.Max.Z + reach || b.Box.Min.Z > a.Box.Max.Z + reach)
                {
                    continue;
                }

                var half = a.Wire.DistanceTo(b.Wire) / 2;
                least = least is { } l ? System.Math.Min(l, half) : half;
            }
        }

        return least;
    }

    /// <summary>The faces extruded by a distance (each way where <paramref name="both"/>), tapered, as the judge accepts it.</summary>
    public static Part Tapered(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper, double? inLine = null)
    {
        OneWay(faces, "taper the extrusion");
        if (taper == 0)
        {
            return Extrude(faces, distance, new ExtrudeOptions { Both = both }).Value;
        }

        return Judge(faces, distance, both, taper, out var made, out var inPlane) is { } what ? throw Refusal(faces, distance, both, taper, what, inLine, inPlane) : made;
    }

    /// <summary>
    /// A chamfer of two lengths (or a length and an angle), as the node makes it: where Kerf can't, it is said by the
    /// figure that doesn't fit, with the most that fits found by trying, to a hundredth, so the figure typed works: the
    /// second length (or the angle that makes it), the Length, or both. Where even slivers don't fit, Kerf's own failure.
    /// </summary>
    public static Result<Part> Chamfered(Part solid, System.Collections.Generic.IReadOnlyList<Edge> edges, Face face, double length, double second, double? angle)
    {
        var made = angle is { } a ? Chamfer(solid, edges, length, null, a, face) : Chamfer(solid, edges, length, second, null, face);
        if (made.TryGetValue(out _))
        {
            return made;
        }

        bool Works(double l, double s) => (angle is { } g ? Chamfer(solid, edges, l, null, g, face) : Chamfer(solid, edges, l, s, null, face)).TryGetValue(out _);
        bool Pair(double l, double s) => Chamfer(solid, edges, l, s, null, face).TryGetValue(out _);
        double Most(System.Func<double, bool> fits, double from, double to)
        {
            var (good, bad) = (from, to);
            for (var n = 0; n < 16; n++)
            {
                var mid = (good + bad) / 2;
                (good, bad) = fits(mid) ? (mid, bad) : (good, mid);
            }

            var down = Down(good);
            while (down > from && !fits(down))
            {
                down -= 0.01;
            }

            return down;
        }

        const double sliver = 0.01;
        if (!Pair(sliver, sliver))
        {
            return made;
        }

        if (Pair(length, sliver))
        {
            // The Length fits: the second figure doesn't.
            var fits = Most(s => Pair(length, s), sliver, second);
            if (angle is { } given)
            {
                var most = Down(System.Math.Atan(fits / length) * 180 / System.Math.PI);
                while (most > 0 && !Chamfer(solid, edges, length, null, most, face).TryGetValue(out _))
                {
                    most -= 0.01;
                }

                throw new Refused("modeling.chamfer-failed",
                    $"The Angle, {F(given)}°, makes the bevel cut back {F(System.Math.Round(second, 3))} mm along the other face, more than fits: with a Length of " +
                    $"{F(length)} mm, the most angle that fits is {F(most)}°.",
                    $"Make the Angle at most {F(most)}°, or the Length smaller.");
            }

            throw new Refused("modeling.chamfer-failed",
                $"The Second length, {F(second)} mm, is too long for the other face beside the edges: with a Length of {F(length)} mm, the most that fits is {F(fits)} mm.",
                $"Make the Second length at most {F(fits)} mm, or the Length smaller.");
        }

        if (angle is not null || Pair(sliver, second))
        {
            // The Length is too long (with the second figure as given, or the angle's).
            var longest = Most(l => Works(l, second), sliver, length);
            throw new Refused("modeling.chamfer-failed",
                $"The Length, {F(length)} mm, is too long for the first face beside the edges: with the {(angle is null ? $"Second length of {F(second)} mm" : $"Angle of {F(angle.Value)}°")}, " +
                $"the most that fits is {F(longest)} mm.",
                $"Make the Length at most {F(longest)} mm.");
        }

        // Both too long: the longest Length alone, then the longest Second length with it.
        var l0 = Most(l => Pair(l, sliver), sliver, length);
        var s0 = Most(s => Pair(l0, s), sliver, second);
        throw new Refused("modeling.chamfer-failed",
            $"Both lengths are too long for the faces beside the edges: the Length, {F(length)} mm, and the Second length, {F(second)} mm.",
            $"Make the Length at most {F(l0)} mm and the Second length at most {F(s0)} mm.");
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
