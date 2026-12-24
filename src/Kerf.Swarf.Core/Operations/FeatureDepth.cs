using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using static Kerf.Modeling.Operations;
using Kerf.Swarf.Core.Values;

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
    public static string ExportedCode() =>
        Export.ExportedSource.Nested("Kerf.Swarf.Core.Operations.FeatureDepth.cs", "FeatureDepth",
            "Swarf's rules for an Extrude up to a face, through or tapered, a Chamfer's first face and Scale's factor (C9).");

    // <exported>
    private const double Tolerance = 1e-6;

    // A figure as a maker reads it: up to four places, no trailing zeros, the invariant culture.
    private static string F(double x)
    {
        // Never "-0": a figure that rounds to nothing is 0.
        var r = System.Math.Round(x, 4);
        return /*<*/Values.InWords.Figure(x, /*>*/(r == 0 ? 0 : r).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 4)/*>*/;
    }

    // A figure that fits, rounded down to a hundredth, so the figure said is accepted when typed.
    private static double Down(double x) => System.Math.Floor(x * 100 - 1e-9) / 100;

    // Where Kerf says a taper's outline changes shape, said at a hundredth rounded up (Checks.Rounded's strict rule) from
    // its bound less a millionth, Kerf's tolerance, so "past there its sides would cross" is true of the figure said but
    // for that millionth (said so in the words): to the nearest, a bound of 2.344 read "past 2.34", and a Distance of
    // 2.342 builds past that; and a bound of 1.0000000002, Kerf's noise on 1, is "1", not 1.01.
    internal static string Past(double bound) => /*<*/Values.InWords.Figure(bound - Tolerance, /*>*/F(Checks.Rounded(bound - Tolerance, 2, up: true))/*<*/, up: true)/*>*/;

    // Where Swarf's search found a taper fails, said as a hundredth at or past the true point, which lies somewhere in
    // (fits, fails]: the first hundredth at or over the last place that held, where that is proved failing (one probe),
    // else the hundredth at or over the first place found failing. So a ring's hole closing at 4 is "4", not 4.01 for a
    // search's 4.00003, and never under the truth: from the last place that held alone, 2.34015 between them read 2.34,
    // and a Distance of 2.3401 builds.
    internal static double Reached(double fits, double fails, System.Func<double, bool> failsAt)
    {
        var first = Checks.Rounded(fits, 2, up: true);
        return first >= fails || first > fits && failsAt(first) ? first : Checks.Rounded(fails, 2, up: true);
    }

    /// <summary>The way the faces extrude, each along its plane's normal as Kerf does: one way for them all, or refused.</summary>
    public static Vector3D OneWay(System.Collections.Generic.IReadOnlyList<Face> faces, string doing)
    {
        if (faces.Count == 0 || faces.Any(f => f.GeometryKind != GeometryKind.Plane))
        {
            throw new Refused("swarf.profile-faces-differ", $"To {doing}, the profile must be flat faces, and these aren't.",
                "Extrude a sketch, or flat faces of a solid.");
        }

        var normal = Frame3D.Of(faces[0]).ZDirection.ToVector();
        if (faces.Any(f => Frame3D.Of(f).ZDirection.ToVector().Dot(normal) < 1 - 1e-9))
        {
            throw new Refused("swarf.profile-faces-differ", $"The profile's faces don't all face the same way, so there is no one way to {doing}.",
                "Extrude faces that lie side by side, facing the same way, or give each its own Extrude.");
        }

        return normal;
    }

    /// <summary>
    /// The way a slanted extrusion goes (step 2 of docs/kerf-features.md): along an axis, to the side the profile faces,
    /// whichever way the axis points, as an axis taken from an edge points by a rule and not by the maker's choice; so a
    /// slant changes only the lean, and the Distance's sign and a cut's going into the material mean what they do without
    /// one. An axis within a degree of the profile's own plane is refused: the sides would lie almost along the profile, a
    /// solid of next to no thickness.
    /// </summary>
    public static Vector3D Slant(System.Collections.Generic.IReadOnlyList<Face> faces, Axis3D along)
    {
        var normal = OneWay(faces, "extrude at a slant");
        var way = along.Direction.ToVector();
        var across = way.Dot(normal);
        if (System.Math.Abs(across) < System.Math.Sin(System.Math.PI / 180))
        {
            throw new Refused("swarf.direction-in-the-plane", "The Along axis lies in the profile's own plane (or within 1° of it), so extruding along it makes no solid.",
                "Choose an axis that crosses the sketch's plane, or Straight for the Direction.");
        }

        return across < 0 ? -1 * way : way;
    }

    // Kerf's options for a way given; none, along the profile's normal, is Kerf's own default.
    private static ModelExtrudeOptions? Going(Vector3D? along, bool both = false) =>
        along is null && !both ? null : new ModelExtrudeOptions { Direction = along, BothDirections = both };

    // How far a shape reaches from the profile's plane, along a direction (and against it, as a negative least): its
    // tight box in the plane's own coordinates, and how far that box may lie outside the shape on each side (0 where Kerf
    // knows it exactly; a measured box's tolerance, from Kerf 0.10.0-offline.24, C32).
    private static (double Least, double Most, double Within) Along(Shape shape, Point3D from, Vector3D direction)
    {
        var boxed = Boxes.Of(Frame3D.At(from, zDirection: direction).ToLocalCoordinates(shape));
        var box = boxed.Box;
        return (box.Minimum.Z, box.Maximum.Z, boxed.Tolerance);
    }

    /// <summary>
    /// Up to a face: the part of the profile's prism between the profile and the face, exactly. A prism long enough to
    /// pass the face is split by the face itself (Kerf's split by a face, where the face is), and the piece that holds
    /// the profile is kept, if the face closed it off: the piece doesn't reach the prism's far end, and holds the whole
    /// profile. It goes whichever way the face is (into the material first for a cut or an intersection), so a face behind
    /// the sketch, the first face into a solid from a sketch on its top, or one in the middle of a solid is reached alike.
    /// A taper isn't Kerf's here, and is refused.
    /// </summary>
    public static Part UpTo(System.Collections.Generic.IReadOnlyList<Face> faces, Face face, bool into, double taper, Vector3D? along = null)
    {
        var part = UpTo(faces, face, into, taper, out var doubted, along);
        if (doubted)
        {
            Warned.Add(UpToUnsure, UpToUnsureSaid);
        }

        return part;
    }

    /// <summary>The warning of an Up to a face whose way was judged from a prism or a split Kerf warned of.</summary>
    public const string UpToUnsure = "swarf.up-to-unsure";

    /// <summary>What <see cref="UpToUnsure"/> says.</summary>
    public const string UpToUnsureSaid =
        "Up to a face judged which way the face is, and where the extrusion ends on it, from a prism or a split that Kerf gave a warning with, so it may be wrong " +
        "(Kerf's warning is shown with this node's): check in the view that it goes the way meant, and ends on the face.";

    // Kerf's warning that its solid builder left faces out of every solid (a split's splitter past the part, among others).
    private const string UnusedFaces = "boolean.solid-builder-unused-faces";

    // Whether the pieces of a split hold the whole of what was split, by volume: nothing of it among the faces left out.
    private static bool Whole(ModelShape pieces, Part split) =>
        System.Math.Abs(pieces.Solids().Sum(x => x.Volume) - split.Volume) <= 1e-9 * System.Math.Max(1, split.Volume);

    /// <summary>The same, and whether a prism or a split it judged by was one Kerf warned of (<see cref="UpToUnsure"/>).</summary>
    public static Part UpTo(System.Collections.Generic.IReadOnlyList<Face> faces, Face face, bool into, double taper, out bool doubted, Vector3D? along = null)
    {
        doubted = false;
        if (taper != 0)
        {
            throw new Refused("swarf.taper-up-to-face", $"A taper can't go up to a face: Kerf extrudes up to a face only straight, so the taper of {F(taper)}° would be left out.",
                "Set the Taper to 0°; or, to keep the taper, choose One way for the Extent and give the distance to the face.");
        }

        var normal = OneWay(faces, "go up to a face");
        // The way it goes: along the normal, or at a slant, whose length runs further than it rises from the profile's plane.
        var going = along ?? normal;
        var rise = going.Dot(normal);
        var starts = faces.Select(f => f.Center()).ToList();
        var notInTheWay = "Pick a face that lies across the profile's path, or move the sketch so the face is in front of or behind it.";
        if (face.GeometryKind == GeometryKind.Plane)
        {
            var across = Frame3D.Of(face).ZDirection.ToVector().Dot(normal);
            if (System.Math.Abs(Frame3D.Of(face).ZDirection.ToVector().Dot(going)) < 1e-9)
            {
                throw new Refused("swarf.up-to-not-reached", "The face lies along the way the profile goes, not across it, so the profile never ends on it.", notInTheWay);
            }

            if (System.Math.Abs(System.Math.Abs(across) - 1) < 1e-9 && starts.Any(p => System.Math.Abs((face.Center() - p).Dot(normal)) < Tolerance))
            {
                throw new Refused("swarf.up-to-not-reached", "The face is in the profile's own plane, so there is no way to go up to it.", notInTheWay);
            }
        }

        // Far enough to pass every point of the face either way, and 1 mm more.
        var (least, most, _) = Along(face, starts[0], normal);
        var reach = (System.Math.Max(System.Math.Abs(least), System.Math.Abs(most)) + starts.Max(p => System.Math.Abs((p - starts[0]).Dot(normal)))) / rise + 1;
        var area = faces.Sum(f => f.Area);
        var touched = false;
        foreach (var sign in into ? new[] { -1.0, 1.0 } : new[] { 1.0, -1.0 })
        {
            // In the way: the prism touches the face, or holds it (a face inside the prism touches none of its sides). The
            // prism and its split are questions (Checks.Ask) as well as what a piece of the value is made of: what Kerf gives
            // decides which way the extrusion goes, so its warnings are kept once, and one that leaves the answer in doubt is
            // said (UpToUnsure), never a quiet turn the other way.
            var extruded = Checks.Ask(Extrude(faces, sign * reach, Going(along)), out var prismDoubted);
            doubted |= prismDoubted && extruded.IsSuccess;
            if (!extruded.TryGetValue(out var prism) ||
                (!Checks.Within(prism.Shape, face, Tolerance, "whether the face is in the extrusion's way") && !face.Vertices().Select(v => v.Center()).Append(face.Center()).Any(p => Checks.Decided(q => prism.IsInside(q), p))))
            {
                continue;
            }

            touched = true;
            // Kerf.Modeling's split by the face, which gives its result and warnings (the shape's own drops them): a face that
            // doesn't reach the prism's solid is the answer (modeling.not-split), read by what the pieces close off.
            // From Kerf 0.11 (its decision 3033, gap G7) the split carries its Boolean's warnings. In 0.11 a face larger than
            // the prism left its own surplus unused (boolean.solid-builder-unused-faces) in every ordinary Up to; 0.12 no
            // longer warns it of a split by a face, but should it come, it is still read here, not taken as doubt, where the
            // pieces hold the whole prism, so nothing of it was what went unused.
            var split = Checks.Ask(Kerf.Modeling.Operations.Split(prism.Shape, face, Keep.All), out var splitDoubted, Kerf.Modeling.ModelingDiagnostics.NotSplit.Value, UnusedFaces);
            doubted |= splitDoubted && split.IsSuccess;
            if (!split.TryGetValue(out var parts))
            {
                // Not reaching the prism's solid is an answer (not-split): try the other way. Any other failure is Kerf's
                // refusal and said as Kerf says it, never as the face missing the profile: from Kerf 0.12 every split checks
                // its pieces (kerf.invalid-result) and never guesses a side (modeling.split-no-side, -side-unknown).
                if (split.Diagnostics.Any(d => d.IsError && d.Code.Value != Kerf.Modeling.ModelingDiagnostics.NotSplit.Value))
                {
                    throw new KerfRefused(split.Diagnostics);
                }

                continue;
            }

            var unused = split.Diagnostics.Where(d => d.Severity == global::Kerf.Severity.Warning && d.Code.Value == UnusedFaces).ToList();
            if (unused.Count > 0 && !Whole(parts, prism))
            {
                Warned.KeepOnce(unused);
                doubted = true;
            }

            System.Collections.Generic.IReadOnlyList<Shape> pieces = [.. parts.Solids().Select(x => (Shape)x)];

            // The pieces holding the profile: each has a face in a profile face's plane, facing along it.
            var way = sign * normal;
            var kept = new System.Collections.Generic.List<Shape>();
            var held = 0.0;
            var closed = true;
            foreach (var piece in pieces)
            {
                var foot = piece.Faces().Where(f => f.GeometryKind == GeometryKind.Plane && System.Math.Abs(Frame3D.Of(f).ZDirection.ToVector().Dot(normal)) > 1 - 1e-9 &&
                                                    starts.Any(p => System.Math.Abs((f.Center() - p).Dot(normal)) < Tolerance)).ToList();
                if (foot.Count == 0)
                {
                    continue;
                }

                kept.Add(piece);
                held += foot.Sum(f => f.Area);
                // Reaching the prism's far end, the face didn't close it off there. A box Kerf measured from a mesh (C32)
                // may lie past the piece by its tolerance, so it can only make a piece seem to reach the end, and the Up to
                // be refused as not closed off, loudly, never accepted wrongly: so its tolerance isn't allowed here, as it
                // is where a box that seemed short of its figure would refuse a sound result (a taper's reach, below).
                var height = (foot[0].Center() - starts[0]).Dot(way);
                if (Along(piece, starts[0], way).Most >= height + reach * rise - 1e-4)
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
    /// is). Null where none of the target is in line. The material in line is a Boolean the node only asks a question of
    /// (<see cref="Checks.Ask"/>): where Kerf leaves it in doubt (<paramref name="doubted"/>), the way and the depth found
    /// are taken and said to be unsure (<see cref="ThroughUnsure"/>), as there is no safe side to take of which way the
    /// material lies; where it leaves nothing in line or fails, Through is refused (<see cref="ThroughUnjudged"/>), never
    /// said to miss.
    /// </summary>
    public static double? ThroughDistance(Part target, System.Collections.Generic.IReadOnlyList<Face> faces, out bool both, out double behind, out bool doubted, Vector3D? along = null)
    {
        var normal = OneWay(faces, "go through the target");
        var rise = along?.Dot(normal) ?? 1;
        var start = faces[0].Center();
        // How far is far enough only: a box that holds the target (Boxed.Holding), its note not carried.
        var box = Boxes.Of(target).Holding;
        var reach = (box.Diagonal + (box.Center - start).Magnitude) / rise + 1;
        (both, behind) = (false, 0);
        // The prism in line with the profile, both ways, is part of the question too: its warnings kept once, and one leaves
        // the answer in doubt as the Boolean's does.
        var line = Checks.Ask(Extrude(faces, reach, Going(along, both: true)), out var lineDoubted).Value;
        var asked = Checks.Ask(target.Intersect(line), target.Shape, line.Shape);
        doubted = asked.Doubtful || lineDoubted;
        var inLine = asked.Result.TryGetValue(out var shared) && shared.Solids().Count > 0 && shared.Volume > Tolerance ? shared : null;
        if (doubted && inLine is null)
        {
            throw new Refused(ThroughUnjudged,
                "Swarf couldn't judge how far and which way Through goes: Kerf's Boolean that finds the target's material in line with the profile failed or gave a warning that leaves it in doubt.",
                "Choose One way and give the distance, which needs no judging.");
        }

        if (inLine is null)
        {
            return null;
        }

        var (least, most, _) = Along(inLine.Shape, start, normal);
        // How far along the way it goes, which at a slant is further than the material rises from the profile's plane.
        var (ahead, back) = (most / rise, -least / rise);
        if (ahead > Tolerance && back > Tolerance)
        {
            (both, behind) = (true, back);
            return ahead + 1;
        }

        return ahead > Tolerance ? ahead + 1 : -(back + 1);
    }

    /// <summary>The refusal of a Through whose material in line Kerf left in doubt and found none of, or couldn't find.</summary>
    public const string ThroughUnjudged = "swarf.through-unjudged";

    /// <summary>The warning of a Through whose way and depth were judged from a Boolean Kerf left in doubt.</summary>
    public const string ThroughUnsure = "swarf.through-unsure";

    /// <summary>What <see cref="ThroughUnsure"/> says.</summary>
    public const string ThroughUnsureSaid =
        "Through judged which way and how far to go from Kerf's Boolean that finds the target's material in line with the profile, and Kerf gave it a warning that " +
        "leaves it in doubt (Kerf's warning is shown with this node's): check in the view that the cut goes right through, the way meant.";

    /// <summary>The Extrude through the target, as the node makes it (a cut or an intersection only).</summary>
    public static Part Through(Part target, System.Collections.Generic.IReadOnlyList<Face> faces, double taper, bool cutOrIntersect, Vector3D? along = null,
                               bool rounded = false, bool holesWith = false)
    {
        var part = Through(target, faces, taper, cutOrIntersect, out var warning, out _, along, rounded, holesWith);
        if (warning is not null)
        {
            Warned.Add("swarf.taper-unchecked", warning);
        }

        return part;
    }

    /// <summary>How Through judged the target's material in line: the distance it goes (signed, as <see cref="ThroughDistance"/>
    /// gives it), whether there is material on both sides and how deep the other side is, and whether Kerf left it in doubt.</summary>
    public sealed record ThroughJudged(double Distance, bool Both, double Behind, bool Doubted);

    /// <summary>The Extrude through the target, the warning of a taper whose volume couldn't be checked, if any, and how the
    /// material in line was judged, worked out once (the node says what it found from it: asking again would ask Kerf's
    /// Boolean again, and say its warning twice).</summary>
    public static Part Through(Part target, System.Collections.Generic.IReadOnlyList<Face> faces, double taper, bool cutOrIntersect, out string? warning,
                               out ThroughJudged judged, Vector3D? along = null, bool rounded = false, bool holesWith = false)
    {
        warning = null;
        if (!cutOrIntersect)
        {
            throw new Refused("swarf.through-needs-a-cut", "Through cuts right through the target, so it works only for a cut or an intersection: a new solid or a join has nothing to go through.",
                "Choose Cut (or Intersect) for the Result; or, for a new solid or a join, choose One way and give the distance, or Up to a face.");
        }

        if (along is not null)
        {
            Upright(taper);
        }

        var distance = ThroughDistance(target, faces, out var both, out var behind, out var doubted, along)
                       ?? throw new Refused("swarf.through-misses", "None of the target lies in line with the profile, either way, so going through it cuts nothing.",
                           "Move the sketch so the target lies across its path, or check the Target.");
        judged = new ThroughJudged(distance, both, behind, doubted);
        if (doubted)
        {
            Warned.Add(ThroughUnsure, ThroughUnsureSaid);
        }

        if (along is not null)
        {
            return Slanted(faces, distance, false, taper, along.Value);
        }

        // The taper is judged over the material really in line; the 1 mm past it, which only makes sure the cut leaves
        // no skin, is shortened in the plane alone (no build) where the outline wouldn't keep its shape that far.
        if (taper == 0)
        {
            return Tapered(faces, distance, false, 0, out warning);
        }

        var depth = System.Math.Abs(distance) - 1;
        // Its length found by the outline's offsets, which the taper's judgement then shares: one scope of doubt for both.
        Begin();
        try
        {
            return Tapered(faces, System.Math.Sign(distance) * ThroughLength(faces, depth, taper, new Manner(rounded, holesWith)), false, taper, out warning, inLine: depth, rounded, holesWith);
        }
        finally
        {
            s_judging--;
        }
    }

    /// <summary>The error of a taper with a slanted Direction.</summary>
    public const string TaperSlanted = "swarf.taper-slanted";

    // A slanted extrusion has no taper: Kerf's taper moves the outline square to the profile's plane, and Swarf's checks of it
    // judge that, so a slant's would be a solid nobody has checked.
    private static void Upright(double taper)
    {
        if (taper != 0)
        {
            throw new Refused(TaperSlanted, $"A slanted extrusion can't be tapered: the Taper is {F(taper)}°, and the Direction is Slanted.",
                "Set the Taper to 0°, or choose Straight for the Direction. For sides that lean by different amounts, Loft between two sketches.");
        }
    }

    /// <summary>The faces extruded a distance at a slant (<see cref="Slant"/>), measured along the slant.</summary>
    public static Part Slanted(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper, Vector3D along)
    {
        Upright(taper);
        return Warned.Value(Extrude(faces, distance, Going(along, both)));
    }

    /// <summary>The error of an Extrude up to a solid's next or last face with no solid to go up to.</summary>
    public const string NextNeedsASolid = "swarf.next-needs-a-solid";

    /// <summary>What stands for the solid to go up to where none is given: always the error.</summary>
    public static Part NoSolid() => throw new Refused(NextNeedsASolid, "There is no solid whose next or last face to go up to.",
        "Choose the solid to go up to for Of; or join, cut or intersect with a Target, whose faces it then goes up to.");

    /// <summary>What <see cref="UpToUnsure"/> says of a next or a last face where Kerf gave a warning.</summary>
    public const string NextUnsureSaid =
        "Where the next or the last face lies was judged from Booleans that Kerf gave a warning with, so it may be wrong (Kerf's warning is shown with this node's): " +
        "check in the view that the extrusion goes the way meant, and ends on the face.";

    // What it says where a face turns back too little to be worked round, or where Swarf couldn't prove that it doesn't (Overhangs).
    private static string TurnsBack(Face face, double area, bool seen)
    {
        var most = double.IsFinite(area) ? $"at most {MillimetresAtMost(area)[..^3]} mm² of it" : "";
        return seen
            ? $"The curved face at {Place(face)} turns back on itself a little, seen from the profile{(most == "" ? "" : $": {most} does, as seen from there")}. " +
              "Behind that the extrusion is filled where it should be empty: check in the view that it is too little to matter."
            : $"Swarf couldn't prove that the curved face at {Place(face)} nowhere turns back on itself, seen from the profile{(most == "" ? "" : $" ({most} might, as seen from there)")}. " +
              "Behind such an overhang the extrusion would be filled where it should be empty: check in the view that it ends where it first meets that face.";
    }

    /// <summary>Up to the next or the last face, as the exported code calls it: what it is unsure of kept as a warning.</summary>
    public static Part UpToNext(System.Collections.Generic.IReadOnlyList<Face> faces, Part solid, bool last, bool into, Vector3D? along = null, double seconds = ShadowSeconds)
    {
        var part = UpToNext(faces, solid, last, into, out var doubt, along, seconds);
        if (doubt is not null)
        {
            Warned.Add(UpToUnsure, doubt);
        }

        return part;
    }

    /// <summary>
    /// Up to a solid's next face, or its last (step 2 of docs/kerf-features.md), judged point by point along the way it goes
    /// (C9): <b>Next</b> takes each point of the profile until it first meets the solid or, where the profile starts in the
    /// material (or on its face going in), until it first leaves it; <b>Last</b> takes each point to where its line leaves the
    /// solid for good. So the face it stops on may be several (a step, a boss on a plate, two plates one above the other), and
    /// what is behind an overhang is never filled. A point whose line never meets the solid has nowhere to stop: refused, as
    /// is a Next from a profile partly in the material and partly out of it, where there is no one next face. It goes the way
    /// an Extrude goes (into the material for a cut or an intersection), or the other way where the solid lies only there, as
    /// Up to a face does.
    /// <para>
    /// It is made of what of the profile's prism lies outside the solid, or inside it, with what lies behind the solid taken
    /// away (<c>Reached</c>);
    /// a Last is all the prism but what is reached so from its far end, coming back.
    /// Cutting shadows away takes at most <paramref name="seconds"/>, then is refused (<see cref="NextOutOfTime"/>): the time
    /// decides whether there is an answer, never which.
    /// Not Kerf's own <c>Until</c>, which refuses a next face narrower than the profile, a boss within the path
    /// (<c>modeling.extent-not-reached</c>, probed on Kerf 0.13.0).
    /// </para>
    /// </summary>
    public static Part UpToNext(System.Collections.Generic.IReadOnlyList<Face> faces, Part solid, bool last, bool into, out string? doubt, Vector3D? along = null, double seconds = ShadowSeconds)
    {
        doubt = null;
        var doubted = false;
        // The first face Swarf couldn't prove doesn't turn back, of the pieces the result is made of.
        string? unproved = null;
        var clock = new ShadowClock(seconds);
        var named = last ? "last" : "next";
        var normal = OneWay(faces, $"go up to the {named} face");
        var going = along ?? normal;
        var rise = going.Dot(normal);
        // How far is far enough only: a box that holds the solid (Boxed.Holding), its note not carried.
        var box = Boxes.Of(solid).Holding;
        var reach = (box.Diagonal + faces.Max(f => (box.Center - f.Center()).Magnitude)) / rise + 1;

        // Faces at different heights are judged apart, each height by its own prism, where all that lies in the profile's plane
        // is the profile: judged together, a step level with one face would be read as part of the profile.
        var heights = new System.Collections.Generic.List<System.Collections.Generic.List<Face>>();
        foreach (var face in faces)
        {
            var level = heights.Find(h => System.Math.Abs((face.Center() - h[0].Center()).Dot(normal)) < Tolerance);
            if (level is null)
            {
                heights.Add([face]);
            }
            else
            {
                level.Add(face);
            }
        }

        foreach (var sign in into ? new[] { -1.0, 1.0 } : new[] { 1.0, -1.0 })
        {
            var way = sign * going;
            var levels = new System.Collections.Generic.List<(System.Collections.Generic.List<Face> Of, Point3D From, double Area, Part Prism, System.Collections.Generic.List<Shape> Inside)>();
            var meets = false;
            foreach (var level in heights)
            {
                var made = Checks.Ask(Extrude(level, sign * reach, Going(along)), out var prismDoubted);
                var prism = made.TryGetValue(out var whole) ? whole : throw new KerfRefused(made.Diagnostics);
                var (inside, insideDoubted) = Pieces(Checks.Ask(prism.Intersect(solid), prism.Shape, solid.Shape));
                doubted |= prismDoubted || insideDoubted;
                meets |= Volume(inside) > Tolerance;
                levels.Add((level, level[0].Center(), level.Sum(f => f.Area), prism, inside));
            }

            if (!meets)
            {
                continue; // nothing of the solid this way
            }

            var kept = new System.Collections.Generic.List<Part>();
            var (open, buried) = (0, 0);
            foreach (var (level, from, area, prism, inside) in levels)
            {
                var (outside, outsideDoubted) = Pieces(Checks.Ask(prism.Subtract(solid), prism.Shape, solid.Shape));
                doubted |= outsideDoubted;
                Adds(Volume(inside) + Volume(outside), prism.Volume, named);
                bool All(double held) => System.Math.Abs(held - area) <= 1e-6 * System.Math.Max(1, area);
                double HeldAt(System.Collections.Generic.IEnumerable<Shape> pieces, Point3D plane) => pieces.Sum(p => At(p, plane, normal).Sum(f => f.Area));
                double Held(System.Collections.Generic.IEnumerable<Shape> pieces) => HeldAt(pieces, from);
                var end = from + reach * way;
                // The far end is where a line that never stops is found, so it must be where the prism ends.
                if (!All(HeldAt(prism.Solids().Select(s => (Shape)s), end)))
                {
                    throw NotJudged(named, "the path Kerf made for the profile doesn't end where it should");
                }

                // Asked where there is an overhang to work round, before it is: no time given to that would help.
                void Meets()
                {
                    var until = clock.Spent + seconds / 4;
                    if (Misses(level, solid, reach * way, () =>
                    {
                        clock.Check(named);
                        return clock.Spent > until;
                    }))
                    {
                        throw GoesPast(named);
                    }
                }

                System.Collections.Generic.List<Shape> reached;
                if (last)
                {
                    // What lies beyond the solid: reached from the prism's far end, coming back until each line meets the solid.
                    var beyond = Reached(outside, inside, end, normal, -1 * way, reach, named, clock, Meets, out var beyondDoubted, out var beyondUnproved);
                    doubted |= beyondDoubted;
                    unproved ??= beyondUnproved;
                    // Every line of the path comes out beyond the solid, so what lies there covers all of the far end; what was
                    // missing there would be filled, right past the solid.
                    if (!All(HeldAt(beyond, end)))
                    {
                        throw NotJudged(named, "what lies beyond the solid doesn't cover the whole of the path");
                    }

                    if (Held(beyond) > 1e-6 * System.Math.Max(1, area))
                    {
                        throw GoesPast(named);
                    }

                    var past = new Part(new ShapeList<Shape>(beyond).Solids());
                    var (before, beforeDoubted) = Pieces(Checks.Ask(prism.Subtract(past), prism.Shape, past.Shape));
                    doubted |= beforeDoubted;
                    Adds(Volume(before) + Volume(beyond), prism.Volume, named);
                    reached = before;
                    string? beforeUnproved = null;
                    if (clock.Within(named, () => Turned(reached, from, normal, way, () => clock.Check(named), out beforeUnproved)).Count > 0)
                    {
                        throw NotJudged(named, "what Kerf made of it goes on behind the solid's last face");
                    }

                    unproved ??= beforeUnproved;
                }
                else
                {
                    var (isOpen, isBuried) = (All(Held(outside)), All(Held(inside)));
                    open += isOpen ? 1 : 0;
                    buried += isBuried ? 1 : 0;
                    if (!isOpen && !isBuried || open > 0 && buried > 0)
                    {
                        throw new Refused("swarf.starts-half-inside",
                            "Part of the profile starts inside the solid and part outside it, so the next face isn't the same for all of it.",
                            "Move the sketch so the whole profile starts inside the solid or outside it; or choose Up to a face and pick the face to stop at.");
                    }

                    reached = Reached(isOpen ? outside : inside, isOpen ? inside : outside, from, normal, way, reach, named, clock, Meets, out var reachedDoubted, out var reachedUnproved);
                    doubted |= reachedDoubted;
                    unproved ??= reachedUnproved;
                    if (reached.Any(p => At(p, end, normal).Count > 0))
                    {
                        throw GoesPast(named);
                    }
                }

                if (!All(Held(reached)))
                {
                    throw NotJudged(named, "what Kerf made of it doesn't start from the whole profile");
                }

                kept.Add(new Part(new ShapeList<Shape>(reached).Solids()));
            }

            // Heights whose prisms overlap or touch are one solid, as an Extrude of them is.
            var result = kept[0];
            foreach (var other in kept.Skip(1))
            {
                var joined = Checks.Ask(result.Add(other), result.Shape, other.Shape);
                doubted |= joined.Doubtful;
                result = joined.Result.TryGetValue(out var both) ? both : throw new KerfRefused(joined.Result.Diagnostics);
            }

            doubt = doubted && unproved is not null ? $"{NextUnsureSaid} {unproved}" : doubted ? NextUnsureSaid : unproved;
            return result;
        }

        throw new Refused("swarf.up-to-not-reached", "The solid is nowhere in the profile's way: extruded either way, the profile never meets it.",
            "Move the sketch so the solid is in front of or behind it, or choose another solid to go up to.");
    }

    private static Refused GoesPast(string named) => new("swarf.up-to-past-the-face",
        $"The solid doesn't lie across the whole of the profile's path, so there is no {named} face to stop at: part of the profile goes past it.",
        "Make the profile fit inside the solid where it meets it, or move it; or choose One way and give a distance.");

    /// <summary>The error of an Up to the next or the last face Swarf can't work out, or whose result failed its check.</summary>
    public const string NextNotJudged = "swarf.next-not-judged";

    private static Refused NotJudged(string named, string why) => new(NextNotJudged, $"Swarf couldn't work out where the profile meets the {named} face: {why}.",
        "Choose Up to a face and pick the face to stop at, or One way and give a distance.");

    // An overhang whose shadow Swarf can't cut away. The last face is judged from beyond the solid, so what overhangs part way
    // along doesn't trouble it: the way out for a Next that may go on past it.
    private static Refused Overhung(string named, Face face, bool round) => new(NextNotJudged,
        $"Swarf couldn't work out where the profile meets the {named} face: the solid's face at {Place(face)} overhangs what is behind it, and " +
        (round ? "Swarf couldn't leave out what it hides." : "Swarf can leave out only what is hidden by a flat face, a ball, a cylinder, a cone, or a ring seen along its axis."),
        (named == "next" ? "If the extrusion may go on past that face, choose Up to the last face. Otherwise move the sketch" : "Move the sketch") +
        " so that face is out of the profile's path, choose Up to a face and pick the face to stop at, or choose One way and give a distance.");

    /// <summary>The error of an Up to the next or the last face whose shadows took longer to cut away than it was given.</summary>
    public const string NextOutOfTime = "swarf.next-out-of-time";

    /// <summary>How long cutting shadows away may take where nothing else is said, in seconds (Try for).</summary>
    public const double ShadowSeconds = 20;

    // The time all of one node's shadow cuts take together, and the end to it. A cut stopped part way is never taken as one that
    // failed, for which another way of making the shadow is tried: then the time would choose the answer.
    private sealed class ShadowClock(double seconds)
    {
        private readonly System.Diagnostics.Stopwatch _spent = new();

        public double Spent => _spent.Elapsed.TotalSeconds;

        public T Within<T>(string named, System.Func<T> cuts)
        {
            var outer = global::Kerf.Cancellation.Current;
            _spent.Start();
            try
            {
                // Kerf takes no limit of nought.
                using (global::Kerf.Cancellation.Within(System.TimeSpan.FromSeconds(System.Math.Max(1e-3, seconds - _spent.Elapsed.TotalSeconds))))
                {
                    return cuts();
                }
            }
            catch (System.OperationCanceledException) when (!outer.IsCancellationRequested)
            {
                throw OutOfTime(named);
            }
            finally
            {
                _spent.Stop();
            }
        }

        // Asked between cuts too, which Swarf's own work is.
        public void Check(string named)
        {
            global::Kerf.Cancellation.Current.ThrowIfCancellationRequested();
            if (_spent.Elapsed.TotalSeconds > seconds)
            {
                throw OutOfTime(named);
            }
        }

        private Refused OutOfTime(string named) => new(NextOutOfTime,
            $"Swarf ran out of time ({(seconds < 60 ? $"{F(seconds)} seconds" : $"{F(seconds / 60)} minutes")}) leaving out what is hidden behind the solid's overhangs on the way to the {named} face, so it was refused. Nothing was found wrong with it.",
            (seconds < 600 ? "Choose a longer Try for (under More options). A busy computer takes longer, so the same extrusion tried again when it is quiet may build. Or choose"
                : "Try the same extrusion again when the computer is quiet; or choose") + " Up to a face and pick the face to stop at, or One way and give a distance.")
        {
            RanOutOfTime = true,
        };
    }

    private static double Volume(System.Collections.Generic.IEnumerable<Shape> pieces) => pieces.Sum(p => ((Solid)p).Volume);

    // The two parts of a prism must make up the whole of it, or a Boolean lost some: refused, never built on.
    private static void Adds(double parts, double whole, string named)
    {
        if (System.Math.Abs(parts - whole) > 1e-6 * whole)
        {
            throw NotJudged(named, $"Kerf cut the profile's path in two parts of {F(parts)} mm³ together, and it is {F(whole)} mm³");
        }
    }

    // A piece's faces in the plane through a point: of a prism that starts or ends there, all it has of that end.
    private static System.Collections.Generic.List<Face> At(Shape piece, Point3D plane, Vector3D normal) =>
        [.. piece.Faces().Where(f => f.GeometryKind == GeometryKind.Plane && System.Math.Abs(f.NormalAt().Dot(normal)) > 1 - 1e-9 &&
                                     System.Math.Abs((f.Center() - plane).Dot(normal)) < Tolerance)];

    // The faces of pieces that look back the way they came, but for the start itself. A line along the way enters a solid only
    // through such a face, so with none, each line that is in a piece at all is in it from the start, once, until it leaves
    // for good: what Next means. With one, the piece goes on behind something.
    // Where a face isn't proved not to look back, or does so on next to nothing, the first such is said (unproved), and the
    // result with it. Check is asked now and then, and may throw to stop.
    private static System.Collections.Generic.List<(Face Face, bool Whole)> Turned(System.Collections.Generic.IEnumerable<Shape> pieces, Point3D from, Vector3D normal, Vector3D way,
                                                                                    System.Action check, out string? unproved)
    {
        unproved = null;
        var found = new System.Collections.Generic.List<(Face, bool)>();
        foreach (var piece in pieces)
        {
            var starts = At(piece, from, normal);
            foreach (var face in piece.Faces())
            {
                if (starts.Any(s => s.IsSame(face)))
                {
                    continue;
                }

                var (least, most, unsure, seen) = Facing(face, way, check);
                if (least < 0)
                {
                    found.Add((face, most <= 0));
                }
                else if (unsure > 0)
                {
                    unproved ??= TurnsBack(face, unsure, seen);
                }
            }
        }

        return found;
    }

    // How a face faces along a way: the least and the most of its outward normal along it, 0 where it only lies along it, near
    // enough that its far end is not a millionth of a millimetre aside. Looked for at points of it first, which find most that
    // look back; where none does, that is no proof, so it is then proved, or how much of it may still look back is given
    // (Unsure, the area it would hide; infinite where it can't be bounded), and whether any of it was seen to (Seen).
    private static (double Least, double Most, double Unsure, bool Seen) Facing(Face face, Vector3D way, System.Action check)
    {
        var size = Boxes.Of(face).Holding.Diagonal;
        double Said(double x, double allowed) => System.Math.Abs(x) * size < Tolerance || System.Math.Abs(x) < allowed ? 0 : x;
        if (face.GeometryKind == GeometryKind.Plane)
        {
            var flat = Said(face.NormalAt().Dot(way), 0);
            return (flat, flat, 0, false);
        }

        var (least, most) = (0.0, 0.0);
        void Take(double x) => (least, most) = (System.Math.Min(least, x), System.Math.Max(most, x));
        // Along its edges, where a face cut at its outline (below) lies along the way but for rounding.
        foreach (var edge in face.Edges().Where(e => e.Length > Tolerance))
        {
            // Not quite to its ends: a cone's edge may end at its point, which has no normal.
            double Along(double t) => face.NormalAt(edge.PositionAt(System.Math.Clamp(t, 1e-4, 1 - 1e-4))).Dot(way);
            const int steps = 32;
            var found = Enumerable.Range(0, steps + 1).Select(n => (T: (double)n / steps, X: Along((double)n / steps))).ToList();
            foreach (var side in new[] { 1.0, -1.0 })
            {
                // The furthest it turns between two of them, closed in on.
                var (t, x) = found.MinBy(p => side * p.X);
                for (var step = 0.5 / steps; step > 1e-6; step /= 2)
                {
                    foreach (var near in new[] { t - step, t + step })
                    {
                        if (side * Along(near) < side * x)
                        {
                            (t, x) = (System.Math.Clamp(near, 0, 1), Along(near));
                        }
                    }
                }

                Take(Said(x, 1e-4));
            }
        }

        // And within it.
        const int across = 16;
        for (var u = 0; u < across; u++)
        {
            for (var v = 0; v < across; v++)
            {
                var (s, t) = ((u + 0.5) / across, (v + 0.5) / across);
                var x = Said(face.NormalAt(s, t).Dot(way), 0);
                if ((x < least || x > most) && Checks.Decided(p => face.IsInside(p, Tolerance), face.PositionAt(s, t)))
                {
                    Take(x);
                }
            }
        }

        if (least < 0)
        {
            return (least, most, 0, true);
        }

        if (face.GeometryKind is GeometryKind.Cylinder or GeometryKind.Cone && face.AxisOfRotation is { } round && way.Cross(round.Direction.ToVector()).Magnitude < 1e-9)
        {
            return (least, most, 0, false); // seen along its axis, it faces alike all over
        }

        if (face.GeometryKind == GeometryKind.Sphere && OnlyAhead(face, way, Tolerance * size))
        {
            return (least, most, 0, false);
        }

        // A strip a thousandth of a millimetre wide is little enough to be said, not refused: a fillet's side is often that far
        // off square at the edge where it runs out into a wall.
        var (unsure, seen, back) = Overhangs.Unproved(face, way, Tolerance * size, 1e-3, check);
        return (back ? -1 : least, back ? 1 : most, back ? 0 : unsure, seen);
    }

    // Whether a ball's face is proved to look back on no more than an area, seen along a way: the same rule as Overhangs', which
    // takes seconds over a half of a ball cut across its turns, as every ball's shadow at a slant leaves. A ball looks back on
    // one side of the flat plane its outline lies in, and there a band of it as deep as d hides just pi x d x d. So where the
    // furthest point of that side isn't in the face, and none of its edges is deeper than d, no more of it than that band is.
    private static bool OnlyAhead(Face face, Vector3D way, double allowed)
    {
        var plane = Outlines(face, way)[0];
        var (p, n) = (face.PositionAt(0.5, 0.5), face.NormalAt(0.5, 0.5));
        var outward = (p - plane.Origin).Dot(n) > 0 ? 1 : -1;
        var ahead = Frame3D.At(plane.Origin, zDirection: outward * way);
        var deep = System.Math.Sqrt(allowed / System.Math.PI) / 2;
        return !In(q => face.IsInside(q, Tolerance), plane.Origin - outward * (p - plane.Origin).Magnitude * way) &&
            face.Edges().All(e => e.Length <= Tolerance || Overhangs.LeastBeyond(e, ahead, deep) >= -2 * deep);
    }

    // Whether a point is in a shape, or can't be placed: where that only asks for a longer way round, it is no reason to refuse.
    private static bool In(System.Func<Point3D, bool> ask, Point3D p)
    {
        try
        {
            return Checks.Decided(ask, p);
        }
        catch (Refused)
        {
            return true;
        }
    }

    // Whether some line from the profile surely never meets the solid. No surely says nothing: only some of the lines are
    // asked, evenly over each face, and of them only those that meet it at none of some points along them, as Kerf's distance
    // to a line takes longer. Nor are more asked once there has been enough time for them: a screw thread's take seconds each,
    // and what they would say is only which refusal it is, never whether there is one.
    private static bool Misses(System.Collections.Generic.IReadOnlyList<Face> faces, Part solid, Vector3D path, System.Func<bool> enough)
    {
        const int across = 7;
        const int along = 24;
        foreach (var face in faces)
        {
            for (var n = 0; n < across * across; n++)
            {
                if (enough())
                {
                    return false;
                }

                var start = face.PositionAt((n % across + 0.5) / across, (n / across + 0.5) / across);
                if (!In(p => face.IsInside(p, Tolerance), start) ||
                    Enumerable.Range(0, along).Any(k => In(p => solid.IsInside(p), start + (k + 0.5) / along * path)))
                {
                    continue;
                }

                if (Warned.Kept(Kerf.Construction.ShapeFactory.Line(start, start + path)).TryGetValue(out var line) &&
                    Checks.Proof(Checks.Hinted(line, solid.Shape)) is { } apart && apart.Least > Tolerance)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// What is reached from a start, going one way, before a line first leaves <paramref name="through"/> (the prism's pieces
    /// outside the solid, say) for <paramref name="against"/> (its pieces inside): the pieces that hold the start, less the
    /// shadow of what stands in the way, until no face looks back (<see cref="Turned"/>). Everything a shadow is made from
    /// (<see cref="Shadowers"/>) lies in <paramref name="against"/> or on it, so all in the shadow is behind it and never
    /// wanted: taking one away can't take too much; and it isn't done until no face looks back, so not too little is taken.
    /// </summary>
    private static System.Collections.Generic.List<Shape> Reached(System.Collections.Generic.List<Shape> through, System.Collections.Generic.List<Shape> against, Point3D from,
                                                                  Vector3D normal, Vector3D way, double reach, string named, ShadowClock clock, System.Action meets, out bool doubted, out string? unproved)
    {
        var (unsure, said) = (false, (string?)null);
        var kept = clock.Within(named, () => Unshadowed(through, against, from, normal, way, reach, named, clock, meets, ref unsure, ref said));
        (doubted, unproved) = (unsure, said);
        return kept;
    }

    private static System.Collections.Generic.List<Shape> Unshadowed(System.Collections.Generic.List<Shape> through, System.Collections.Generic.List<Shape> against, Point3D from,
                                                                     Vector3D normal, Vector3D way, double reach, string named, ShadowClock clock, System.Action meets, ref bool doubted, ref string? unproved)
    {
        var kept = through.Where(p => At(p, from, normal).Count > 0).ToList();
        void Check() => clock.Check(named);
        for (var first = true; ; first = false)
        {
            // The nearest first: its shadow may hold the others.
            var turned = Turned(kept, from, normal, way, Check, out unproved).OrderBy(t => (t.Face.Center() - from).Dot(way)).ToList();
            if (turned.Count == 0)
            {
                return kept;
            }

            if (first)
            {
                meets();
            }

            var before = Volume(kept);
            System.Exception? failed = null;
            foreach (var shadowers in turned.SelectMany(t => Shadowers(t.Face, t.Whole, against, way, Check)))
            {
                // One way of making a shadow that Kerf can't cut away is no answer: another may do, and where none does, Kerf's
                // words are said. All that is judged is that the face no longer looks back.
                foreach (var shadower in shadowers)
                {
                    clock.Check(named);
                    if (!Checks.Ask(Extrude(shadower, reach + 1, new ModelExtrudeOptions { Direction = way }), out var shadowDoubted).TryGetValue(out var shadow))
                    {
                        continue;
                    }

                    var part = new Part(new ShapeList<Shape>(kept).Solids());
                    var asked = Checks.Ask(part.Subtract(shadow), part.Shape, shadow.Shape);
                    if (!asked.Result.TryGetValue(out var left))
                    {
                        failed ??= new KerfRefused(asked.Result.Diagnostics);
                        continue;
                    }

                    doubted |= shadowDoubted || asked.Doubtful;
                    kept = [.. left.Solids().Where(p => At(p, from, normal).Count > 0)];
                }

                if (Volume(kept) < before * (1 - 1e-9))
                {
                    break;
                }
            }

            if (Volume(kept) >= before * (1 - 1e-9))
            {
                throw failed ?? Overhung(named, turned[0].Face, turned[0].Whole || Outlines(turned[0].Face, way).Count > 0);
            }
        }
    }

    // What to make the shadow of a face that looks back from, the ways of it in the order to try them: of a round face, the
    // flat sections, through its outline as seen along the way, of what stands in the way, as Kerf cuts by flat faces and round
    // sides the most surely; then the face itself, or the part of it that looks back.
    private static System.Collections.Generic.IEnumerable<System.Collections.Generic.List<Face>> Shadowers(Face face, bool whole, System.Collections.Generic.List<Shape> against, Vector3D way, System.Action check)
    {
        var outlines = Outlines(face, way);
        foreach (var plane in outlines)
        {
            yield return Sections(against, plane);
        }

        if (whole)
        {
            yield return [face];
        }
        else if (outlines.Count > 0)
        {
            System.Collections.Generic.List<Face> parts = [face];
            foreach (var plane in outlines)
            {
                parts = [.. parts.SelectMany(p => Checks.Ask(Kerf.Modeling.Operations.Split(p, plane, Keep.All), out _).TryGetValue(out var cut) ? cut.Faces() : [])];
            }

            yield return [.. parts.Where(p => Facing(p, way, check) is { Least: < 0, Most: <= 0 })];
        }
    }

    // The flat faces of pieces cut by a plane.
    private static System.Collections.Generic.List<Face> Sections(System.Collections.Generic.List<Shape> pieces, Frame3D plane)
    {
        var found = new System.Collections.Generic.List<Face>();
        foreach (var piece in pieces)
        {
            if (Checks.Ask(Section(piece, plane), out _).TryGetValue(out var section))
            {
                found.AddRange(section.Faces());
            }
        }

        return found;
    }

    private static string Place(Face face)
    {
        var c = face.Center();
        return $"({F(c.X)}, {F(c.Y)}, {F(c.Z)}) mm";
    }

    // The planes a round face's outline lies in, seen along a way: where its normal is square to the way. A sphere's, a
    // cylinder's and a cone's lie in one plane each (their polar plane), and a torus's where it is seen along its axis. None
    // for any other face, whose outline is no flat curve.
    private static System.Collections.Generic.List<Frame3D> Outlines(Face face, Vector3D way)
    {
        var (p, n) = (face.PositionAt(0.5, 0.5), face.NormalAt(0.5, 0.5));
        var (q, m) = (face.PositionAt(0.2, 0.3), face.NormalAt(0.2, 0.3));
        if (face.GeometryKind == GeometryKind.Sphere)
        {
            // Its centre: where the normals at two places meet.
            var out1 = n - m;
            return [Frame3D.At(p - (p - q).Dot(out1) / out1.Dot(out1) * n, zDirection: way)];
        }

        if (face.GeometryKind is GeometryKind.Cylinder or GeometryKind.Cone or GeometryKind.Torus && face.AxisOfRotation is { } round)
        {
            var (axis, on) = (round.Direction.ToVector(), round.Origin);
            var lean = way.Dot(axis);
            if (face.GeometryKind == GeometryKind.Cylinder)
            {
                // Never along the way: such a side looks neither back nor on.
                return [Frame3D.At(on, zDirection: way - lean * axis)];
            }

            var slope = n.Dot(axis);
            if (face.GeometryKind == GeometryKind.Cone)
            {
                // Every plane that touches a cone goes through its point.
                var across = way - lean / (1 - slope * slope) * axis;
                return across.Magnitude < 1e-9 ? [] : [Frame3D.At(on + n.Dot(p - on) / slope * axis, zDirection: across)];
            }

            // A torus: its tube's radius, and the height of its middle, from two places' normals.
            var tube = (p - q).Dot(axis) / (slope - m.Dot(axis));
            var middle = on + ((p - on).Dot(axis) - tube * slope) * axis;
            if (System.Math.Abs(lean) > 1 - 1e-12)
            {
                return [Frame3D.At(middle, zDirection: axis)];
            }
        }

        return [];
    }

    // The solids of a Boolean the way to a next face is judged by and made from: its warnings kept once, whether they leave it
    // in doubt, and a failure Kerf's own refusal.
    private static (System.Collections.Generic.List<Shape> Pieces, bool Doubted) Pieces(Checks.Asked asked) =>
        asked.Result.TryGetValue(out var part) ? ([.. part.Solids().Select(s => (Shape)s)], asked.Doubtful) : throw new KerfRefused(asked.Result.Diagnostics);

    /// <summary>
    /// How long a tapered Through is built: the material in line, and up to 1 mm past it so the cut leaves no skin, the
    /// extra halved in the plane alone (no build) as far as it must be for the profile to keep its shape, up to 40 times,
    /// and none at all where even a hair past would change it. The one rule the build and its advice both use.
    /// </summary>
    private static double ThroughLength(System.Collections.Generic.IReadOnlyList<Face> faces, double depth, double taper, Manner manner)
    {
        var tan = System.Math.Tan(System.Math.Abs(taper) * System.Math.PI / 180);
        if (taper == 0)
        {
            return depth + 1;
        }

        if (Outline(faces, depth * tan, taper, manner, quick: true) is not null)
        {
            return depth;
        }

        var margin = 1.0;
        for (var n = 0; n < 40; n++, margin /= 2)
        {
            if (Outline(faces, (depth + margin) * tan, taper, manner, quick: true) is null)
            {
                return depth + margin;
            }
        }

        return depth;
    }

    // <not-exported>
    /// <summary>What a test counts and switches (the builds a refusal costs; the first rule off, to show the second
    /// guard alone catches what it should). Nothing outside a test sets it, and the export doesn't write it.</summary>
    public sealed class Probe
    {
        public int Builds { get; set; }

        public int FaceBuilds { get; set; }

        public bool NoShapeRule { get; init; }

        // The second guard left unasked of a lofted profile, as before it was asked: to measure what asking it costs.
        public bool NoLoftedGuard { get; init; }

        public int Outlines { get; set; }
    }

    /// <summary>The probe of the test running, if any, as its own: flowing with its awaits, never another test's.</summary>
    public static readonly System.Threading.AsyncLocal<Probe?> Probing = new();
    // </not-exported>

    // A figure a maker reads for an area: to a hundredth.
    private static string Area(double area) => F(System.Math.Round(area, 2));

    // A face a maker can find: which it is from the left (where there are several), its area and where it is.
    private static string Name(Face face, System.Collections.Generic.IReadOnlyList<Face> faces)
    {
        var c = face.Center();
        var nth = faces.Count > 1 ? $"the {Nth(faces.OrderBy(f => f.Center().X).ToList().IndexOf(face) + 1)} face from the left, " : "the face ";
        return $"{nth}of {Area(face.Area)} mm² at ({F(c.X)}, {F(c.Y)}, {F(c.Z)}) mm";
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

    // Which of the judge's checks a taper failed. A refusal is chosen by this, never by reading the words it will give.
    private enum Check
    {
        // In the plane, the mitred offset can't be made of this outline at all, even a hair: only what Kerf builds can
        // judge it, so it is no fault of its own.
        CantOffset,

        // In the plane: part of the profile closes or narrows to nothing, a hole closes or runs into an edge, or faces run
        // into each other.
        Closes,

        // In the plane: the outline changes shape (an edge or a round shrinks to nothing, a gap or a neck closes), past
        // which Kerf's draft builds a solid that crosses itself.
        ChangesShape,

        // Kerf couldn't build the taper at all (it threw, or failed its result): told apart from what it built and was wrong.
        NotBuilt,

        // What Kerf built crosses itself, isn't the distance long, or its solids meet.
        BuiltWrongly,

        // Kerf found the outline changes shape along the length where Swarf's rule in the plane didn't (Kerf 0.10.0's
        // modeling.taper-changes-shape), with how far along as its bound.
        KerfChangesShape,

        // The second guard: what Kerf built isn't the volume the profile describes, with the outline keeping its shape.
        WrongVolume,

        // Kerf found a sharp corner the taper opens out whose two sides, carried on past their ends along their circles of
        // curvature (rule C), curve away from each other and part along the length (Kerf 0.10.0-offline.8's
        // modeling.taper-corner-unmet, its decision 3216), with how far along as its bound and the face it is of.
        KerfCornerUnmet,

        // Kerf measured the sides of the loft it tapered the profile by, and refused it (Kerf 0.10.0's
        // modeling.taper-inexact, its decision 3206): further from the taper's sides than the limit, a volume further off
        // than Kerf accepts, or sides it couldn't measure. Kerf's figures are true (its decision 3207), so they are said,
        // and Swarf's guards, which would judge the same solid again, aren't asked.
        KerfInexact,

        // In the plane: loops touch in the profile already (two faces leaning out, a hole and its face's edge or another
        // hole leaning in), so they overlap from the start, whatever the taper or the Distance.
        Touching,
    }

    // What the judge found, and the words a maker reads for it.
    private sealed record Fault(Check Check, string Said)
    {
        // Found by the outline in the plane, where the figures can be searched without building.
        public bool InPlane => Check is Check.Closes or Check.ChangesShape;

        // Read from an offset Kerf couldn't make, or made only near its distance: that says nothing of the taper for certain, so
        // Kerf's own taper decides, and these are the words only where it refuses too.
        public bool Uncertain { get; init; }

        // Of a profile whose sides Kerf lofts (an edge neither a line nor an arc), not drafts.
        public bool Lofted { get; init; }

        // Of a profile where a free-form side meets another at a corner, where Kerf's loft is known to be inexact; without
        // one, a refusal can't blame a corner.
        public bool FreeCorner { get; init; }

        // How far along Kerf found the outline changes shape (KerfChangesShape).
        public double Bound { get; init; }

        // Kerf's own words, where Kerf refused it: the refusal's detail, never its message.
        public string? KerfWords { get; init; }

        // Where Kerf couldn't build it (NotBuilt) because it couldn't follow the outline as the taper moves it
        // (modeling.taper-not-offset, from Kerf 0.10.0-offline.8 only that, or a loft fallback's far wire): Kerf's fault, not
        // the taper's size, so no figure is offered.
        public bool NotFollowed { get; init; }

        // What to try, where outlines touch (Touching): the ways the taper could lean that draw them apart (which way, whether
        // the holes go with the outside, and the words, with {0} for the taper), each tried before it is said; and what to
        // do to the profile instead.
        public System.Collections.Generic.IReadOnlyList<(int Lean, bool HolesWith, string Words)> Ways { get; init; } = [];

        public string Otherwise { get; init; } = "";

        // Kerf's figures of a loft it refused (KerfInexact): how far its sides stray, largest and mean, where Kerf could
        // measure them; the volume of what it carries and its taper's; which outline's loft they are, where they are one
        // loft's rather than the whole solid's (0 the outer, then the holes, numbered in each face); and how many faces and
        // holes the profile has.
        public double? Largest { get; init; }

        public double? Mean { get; init; }

        public double Volume { get; init; }

        public double Expected { get; init; }

        public int? Wire { get; init; }

        public int Faces { get; init; }

        public int Holes { get; init; }

        // Of a profile of several faces, the one whose loft Kerf refused, where it can be found (Kerf tapers each face apart,
        // so its figures are that face's alone): a number among them, counted from the left.
        public string? Face { get; init; }
    }

    /// <summary>
    /// How far, in millimetres, the sides of a taper Kerf lofts may stray from the taper's and still be built, with Swarf's
    /// warning saying how far: Kerf's own default (its <c>ExtrudeOptions.DefaultTaperDeviationLimit</c>, 0.05 mm, decision
    /// 3206), for now. The figure a maker accepts is Swarf's to choose, and is a question for the owner.
    /// </summary>
    public const double TaperLimit = ModelExtrudeOptions.DefaultMaxTaperDeviation;

    private static readonly Fault CantOffset = new(Check.CantOffset, "the profile can't be offset");

    /// <summary>How far along, in millimetres, a corner's sides part for that to be "almost at once" (Kerf's 4 of
    /// Liberation Sans at 1°: 0.0586): a tenth of a millimetre, under any extrusion a maker means.</summary>
    internal const double Soon = 0.1;

    private static Fault Closes(string said) => new(Check.Closes, said);

    private static Fault ChangesShape(string said) => new(Check.ChangesShape, said);

    private static readonly Fault NotBuilt = new(Check.NotBuilt, "Kerf couldn't build the tapered sides");

    private static Fault BuiltWrongly(string said) => new(Check.BuiltWrongly, said);

    // What the outline is: each face's loops, and the corners in each loop (where two sides meet at an angle), so two
    // outlines of the same shape compare equal. Corners, not edges: an offset may cut a circle or a smooth run of arcs into
    // other pieces without changing its shape, but a side shrinking to nothing, or a gap closing, takes corners away.
    private static System.Collections.Generic.List<string> ShapeOf(System.Collections.Generic.IEnumerable<Face> faces) =>
        [.. faces.Select(f => string.Join(",", new[] { Warned.Kept(f.OuterWire()).Value }.Concat(f.InnerWires()).Select(Corners).Order()))
                 .Order(System.StringComparer.Ordinal)];

    // The corners of a loop: its ends where the sides' tangents differ. Each side's ends and tangents are asked of Kerf
    // once; matching them is plain arithmetic.
    private static int Corners(Wire loop) => Corners(loop, out _, out _);

    // The same, saying whether any corner has a side that isn't straight beside it, where an offset's corner moves along
    // a curve and its area is no longer a quadratic in how far the sides have moved; and whether any has a free-form side
    // beside it (neither a line nor an arc: a side Kerf lofts), where the loft is known to be inexact.
    private static int Corners(Wire loop, out bool curved, out bool freeForm)
    {
        (curved, freeForm) = (false, false);
        var straight = new System.Collections.Generic.List<bool>();
        var free = new System.Collections.Generic.List<bool>();
        var ends = new System.Collections.Generic.List<(Point3D At, Vector3D Tangent, Vertex Corner)>();
        foreach (var e in loop.Edges())
        {
            Vertex Of(Point3D at) => (e.FirstVertex.Point - at).Magnitude <= (e.LastVertex.Point - at).Magnitude ? e.FirstVertex : e.LastVertex;
            var (from, to) = (e.PositionAt(0), e.PositionAt(1));
            ends.Add((from, e.TangentAt(0.0), Of(from)));
            ends.Add((to, e.TangentAt(1.0), Of(to)));
            straight.Add(e.GeometryKind == GeometryKind.Line);
            straight.Add(e.GeometryKind == GeometryKind.Line);
            free.Add(e.GeometryKind is not GeometryKind.Line and not GeometryKind.Circle);
            free.Add(e.GeometryKind is not GeometryKind.Line and not GeometryKind.Circle);
        }

        var corners = 0;
        var seen = new bool[ends.Count];
        for (var m = 0; m < ends.Count; m++)
        {
            if (seen[m])
            {
                continue;
            }

            // Two sides meet at the vertex they share, however far short of it each stops: Kerf's offset of a letter leaves up to 6e-6 mm
            // between them at a corner of a few hundredths of a degree (0.13.0). Failing that, where their ends are at one place.
            var n = Enumerable.Range(m + 1, ends.Count - m - 1).Where(k => !seen[k])
                .OrderBy(k => ends[m].Corner.IsSame(ends[k].Corner) ? 0 : 1).FirstOrDefault(k => ends[m].Corner.IsSame(ends[k].Corner) || (ends[m].At - ends[k].At).Magnitude < 1e-6, -1);
            if (n < 0)
            {
                continue;
            }

            (seen[m], seen[n]) = (true, true);
            // Where they stop short, a turn as slight as 2e-4 may be the offset's own: a round run into a spline it only approximates.
            var turn = (ends[m].At - ends[n].At).Magnitude < 1e-6 ? 1e-4 : 5e-4;
            if (ends[m].Tangent.Cross(ends[n].Tangent).Magnitude > turn)
            {
                corners++;
                curved |= !straight[m] || !straight[n];
                freeForm |= free[m] || free[n];
            }
        }

        return corners;
    }

    /// <summary>
    /// The first rule, in the plane alone: Kerf's draft carries each side of the outline straight along, so a taper is
    /// right only while the outline keeps its shape. The mitred offset (Kerf's own construction, sharp corners kept) by
    /// how far each side has moved must have the same faces, the same loops in each and the same edges in each loop as the
    /// profile, and, leaning out, faces that were apart must stay apart (each grown on its own, boxes first). Edges and
    /// loops lost don't come back, so the far end is enough. Null where it keeps its shape; <see cref="CantOffset"/> where
    /// the offset can't be made at all.
    /// </summary>
    private static Fault? Outline(System.Collections.Generic.IReadOnlyList<Face> faces, double by, double taper, Manner manner, System.Collections.Generic.List<string>? start = null,
                                   bool quick = false) => Outline(faces, by, taper, manner, out _, start, quick);

    // The same, giving the area of the outline at the far end, for the second guard, so the offset is made once.
    private static Fault? Outline(System.Collections.Generic.IReadOnlyList<Face> faces, double by, double taper, Manner manner, out double far,
                                   System.Collections.Generic.List<string>? start = null, bool quick = false)
    {
        // <not-exported>
        if (Probing.Value is { } probe)
        {
            probe.Outlines++;
        }

        // </not-exported>
        return manner.Usual ? Outlined(faces, by, taper, start, quick, out far) : Moved(faces, by, taper, manner, quick, out far, out _);
    }

    // Quick, for a search: whether it keeps its shape is all that is asked, so a failed offset isn't told apart further.
    private static Fault? Outlined(System.Collections.Generic.IReadOnlyList<Face> faces, double by, double taper, System.Collections.Generic.List<string>? start, bool quick,
                                    out double far)
    {
        far = double.NaN;
        if (by <= 0 || taper == 0)
        {
            far = faces.Sum(f => f.Area);
            return null;
        }

        // Faces that touch in the profile already (a plate drawn round an island) overlap as soon as they lean out: said so,
        // with nothing to search, as no taper or Distance short of none parts them. Asked first, as the offset of them
        // together merges them, which would read as faces running into each other somewhere along the length.
        if (Touching(faces, taper) is { } touching)
        {
            return touching;
        }

        var mitred = new ModelOffsetOptions { Join = JoinKind.Intersection };
        var amount = taper > 0 ? -by : by;
        var holes = faces.Sum(f => f.InnerWires().Count);
        // Which goes, shrinking: where the profile with its holes filled would still be whole, a hole closed it.
        bool Filled() => holes > 0 && Asked(Offset(faces.Select(f => Warned.Kept(global::Kerf.Construction.ShapeFactory.FromWire(Warned.Kept(f.OuterWire()).Value, planarOnly: true, fix: true)).Value), amount, mitred)).TryGetValue(out var outline) &&
                         outline.Faces().Count >= faces.Count && outline.Faces().All(f => f.Area > Tolerance);
        // Its far area is the guard's only where Kerf's offset is exact (Approximate, read below): offset.approximate is read.
        var offsetAll = Asked(Offset(faces, amount, mitred), "offset.approximated");
        if (!offsetAll.TryGetValue(out var all) || all.Faces().Count == 0)
        {
            // A profile of straight sides only is offset exactly without Kerf (Straight), where Kerf can't offset it even a
            // hair (the letter X's), or here and there along the way: its shape and its area known all the same, so it is
            // judged, not left unchecked.
            var straight = faces.All(f => f.Edges().All(e => e.GeometryKind == GeometryKind.Line));
            if (quick && !straight)
            {
                return CantOffset;
            }

            var exactly = straight ? Straight(faces, amount) : null;
            if (exactly is (Kept.Yes, var known))
            {
                far = known;
                return null;
            }

            if (!Asked(Offset(faces, System.Math.Sign(amount) * 1e-3, mitred)).TryGetValue(out var hair) || hair.Faces().Count == 0)
            {
                switch (exactly)
                {
                    case (Kept.Shrinks, _):
                        return ChangesShape(taper > 0 ? "an edge of the profile shrinks to nothing" : "a gap in the profile closes");
                    case (Kept.Meets, _):
                        return taper > 0 ? Closes("part of the profile closes")
                            : faces.Count == 1 ? ChangesShape("a gap in the profile closes") : Closes("two of the profile's faces run into each other");
                    default:
                        return CantOffset;
                }
            }

            if (quick && exactly is null)
            {
                return CantOffset;
            }

            // Kerf can't offset a curved outline (an 8's, an h's) here and there along its way (0.13.0), though it keeps its shape
            // there: so not made is no proof that it closed, but of straight sides, worked out above.
            return (taper > 0 ? Closes(Filled() ? "a hole runs into the edge or another hole" : "the profile, or a part of it, narrows to nothing")
                : faces.Count == 1 ? ChangesShape("a gap in the profile closes") : Closes("two of the profile's faces run into each other")) with { Uncertain = exactly is null };
        }

        // Where a polyline stands in for a curve, its joints read as corners, and what it crosses as closed.
        var near = Approximate(offsetAll);

        var now = all.Faces();
        var loops = now.Sum(f => f.InnerWires().Count);
        if (now.Count < faces.Count)
        {
            if (quick)
            {
                return Closes("part of the profile closes") with { Uncertain = near };
            }

            return (taper > 0 ? Closes(Filled() ? "a hole runs into the edge or another hole" : "part of the profile closes")
                : faces.Count == 1 ? ChangesShape("a gap in the profile closes") : Closes("two of the profile's faces run into each other")) with { Uncertain = near };
        }

        if (now.Count > faces.Count)
        {
            return ChangesShape("a neck in the profile closes, parting it in two") with { Uncertain = near };
        }

        if (now.Any(f => f.Area <= Tolerance))
        {
            return Closes("the profile, or a part of it, narrows to nothing") with { Uncertain = near };
        }

        if (loops < holes)
        {
            return Closes(taper > 0 ? "a hole runs into the edge or another hole" : "a hole closes") with { Uncertain = near };
        }

        if (loops > holes)
        {
            return ChangesShape("a gap in the profile closes, shutting a hole inside it") with { Uncertain = near };
        }

        if (!ShapeOf(now).SequenceEqual(start ?? ShapeOf(faces)))
        {
            // A round that shrinks to nothing leaves its sides meeting at a corner: corners gained. A side shrinking to
            // nothing, or a gap closing, takes them away.
            return ChangesShape(CornersOf(now) > CornersOf(faces) ? "a rounded corner of the profile shrinks to nothing"
                : taper > 0 ? "an edge of the profile shrinks to nothing" : "a gap in the profile closes") with { Uncertain = near };
        }

        if (taper < 0 && faces.Count > 1)
        {
            // Each face's box grown by the lean rules out nearly every pair before anything exact is asked.
            var boxes = faces.Select(f => Boxes.Of(f).Box).ToList();
            System.Collections.Generic.List<Shape?> grown = [.. faces.Select(_ => (Shape?)null)];
            Shape? GrownFace(int k) => grown[k] ??= Asked(Offset((Shape)faces[k], by, mitred)).TryGetValue(out var one) ? one.Shape : null;
            var reach = 2 * by * 1.5 + Tolerance; // a mitred corner reaches further than the lean, and both faces grow
            for (var m = 0; m < faces.Count; m++)
            {
                for (var n = m + 1; n < faces.Count; n++)
                {
                    var (p, q) = (boxes[m], boxes[n]);
                    if (p.Minimum.X > q.Maximum.X + reach || q.Minimum.X > p.Maximum.X + reach || p.Minimum.Y > q.Maximum.Y + reach || q.Minimum.Y > p.Maximum.Y + reach ||
                        p.Minimum.Z > q.Maximum.Z + reach || q.Minimum.Z > p.Maximum.Z + reach)
                    {
                        continue;
                    }

                    if (GrownFace(m) is { } a && GrownFace(n) is { } b && Checks.Within(a, b, Tolerance, "whether two of the profile's faces, grown by the taper, run into each other"))
                    {
                        return Closes($"{Pair(faces[m], faces[n], faces)} run into each other");
                    }
                }
            }
        }

        // The far end's area, for the second guard, only where Kerf's offset is exact: where it put a polyline in a curve's
        // place it isn't (Approximate), and the guard works the far end out again, and says it couldn't check.
        far = near ? double.NaN : now.Sum(f => f.Area);
        return null;
    }

    /// <summary>
    /// How a taper goes round corners, and which way its holes lean (the last of step 2 of docs/kerf-features.md). As every
    /// taper went (<see cref="Usual"/>): sharp corners, each side carried on until it meets the next, and holes leaning the
    /// other way to the outside, so that all the walls lean one way. <paramref name="Rounded"/>: a corner the taper opens is
    /// rounded about the profile's own, the outline then being the true offset of it; one it closes stays sharp.
    /// <paramref name="HolesWith"/>: a hole narrows as the outside narrows, and widens as it widens.
    /// </summary>
    private readonly record struct Manner(bool Rounded, bool HolesWith)
    {
        public bool Usual => !Rounded && !HolesWith;

        public ModelOffsetOptions Offset => new() { Join = Rounded ? JoinKind.Arc : JoinKind.Intersection };

        public ModelExtrudeOptions Of(ModelExtrudeOptions options) => Usual ? options
            : options with { TaperCorners = Rounded ? TaperCorners.Rounded : TaperCorners.Sharp, ReverseHoleTaper = HolesWith };

        // How far a loop's own region grows (less than nothing, shrinks) as each side has moved by.
        public double Grows(bool hole, double by, double taper) => (hole && !HolesWith) == taper > 0 ? by : -by;
    }

    // A loop of the profile as a region of its own (a hole filled, an outer outline without its holes), and whose it is.
    private sealed record Loop(Face Region, int Of, bool Hole)
    {
        public Wire Wire => Warned.Kept(Region.OuterWire()).Value;
    }

    private static System.Collections.Generic.List<Loop> Loops(System.Collections.Generic.IReadOnlyList<Face> faces)
    {
        static Face Filled(Wire wire) => Warned.Kept(global::Kerf.Construction.ShapeFactory.FromWire(wire, planarOnly: true, fix: true)).Value;
        return [.. faces.SelectMany((f, k) => f.InnerWires().Select(w => new Loop(Filled(w), k, true)).Prepend(new Loop(Filled(Warned.Kept(f.OuterWire()).Value), k, false)))];
    }

    // The outline's area as a taper of any manner moves it, by its loops, each offset as a region of its own: not a number where
    // one can't be, or is only near its distance.
    private static double MovedArea(System.Collections.Generic.IReadOnlyList<Face> faces, double by, double taper, Manner manner, out bool approximate)
    {
        approximate = false;
        var area = 0.0;
        foreach (var loop in Loops(faces))
        {
            var moved = MovedLoop(loop, manner.Grows(loop.Hole, by, taper), manner, out _, out var near);
            approximate |= near;
            area += near || moved is null ? double.NaN : (loop.Hole ? -1 : 1) * moved.Sum(f => f.Area);
        }

        return area;
    }

    // One loop's region offset, by Kerf, or where it can't be of straight sides kept sharp, by Swarf (Straight). Null where it
    // comes to nothing or changes shape, which is known only of straight sides; where Kerf can't make it, nothing is (unknown).
    private static System.Collections.Generic.IReadOnlyList<Face>? MovedLoop(Loop loop, double amount, Manner manner, out bool unknown, out bool approximate)
    {
        (unknown, approximate) = (false, false);
        var made = Asked(Offset((Shape)loop.Region, amount, manner.Offset), "offset.approximated");
        approximate = made.IsSuccess && Approximate(made);
        if (made.TryGetValue(out var moved) && moved.Faces().Count > 0)
        {
            return [.. moved.Faces()];
        }

        // Kerf can't offset a letter here and there along its way (0.13.0), and so no sign that it comes to nothing. Rounded,
        // moving twice is moving by the two together, exactly.
        if (manner.Rounded && Asked(Offset((Shape)loop.Region, amount * 0.6, manner.Offset), "offset.approximated") is var first && first.TryGetValue(out var part) && !Approximate(first) &&
            Asked(Offset((Shape)part, amount * 0.4, manner.Offset), "offset.approximated") is var second && second.TryGetValue(out var grown) && grown.Faces().Count > 0)
        {
            approximate = Approximate(second);
            return [.. grown.Faces()];
        }

        if (!manner.Rounded && Straight([loop.Region], amount, out var ends) is { } straight)
        {
            return straight.Kept == Kept.Yes
                ? [Warned.Kept(global::Kerf.Construction.ShapeFactory.FromWire(Warned.Kept(global::Kerf.Construction.ShapeFactory.Polygon(ends[0], closed: true)).Value, planarOnly: true, fix: true)).Value]
                : null;
        }

        unknown = true;
        return null;
    }

    /// <summary>
    /// The first rule for a taper with rounded corners, or whose holes go with the outside: <see cref="Outlined"/>'s, loop by
    /// loop, as Kerf's offset of a whole face takes its holes only the other way. Each loop, moved as a region of its own, must
    /// stay one region with nothing shut inside it and keep its corners; and loops that were apart must stay apart, each on
    /// the side of the other it was on. Rounded, only a corner that closes is still a corner, and the round at one that
    /// opens must have both its ends: a side beside it that shrinks away leaves as many corners as there were, but takes an
    /// end of it.
    /// </summary>
    private static Fault? Moved(System.Collections.Generic.IReadOnlyList<Face> faces, double by, double taper, Manner manner, bool quick, out double far,
                                 out System.Collections.Generic.IReadOnlyList<Face> regions)
    {
        far = double.NaN;
        regions = [];
        if (by <= 0 || taper == 0)
        {
            far = faces.Sum(f => f.Area);
            return null;
        }

        if ((manner.HolesWith ? TouchingWith(faces, by, taper, manner) : Touching(faces, taper)) is { } touching)
        {
            return touching;
        }

        // Moved by next to nothing, a round is too small to be one, and Kerf keeps the corner sharp.
        manner = manner with { Rounded = manner.Rounded && by > 1e-5 };
        var loops = Loops(faces);
        // Each loop moved, and whether its shape there is known: one Kerf couldn't move, or only nearly, isn't, and nor is a rounded
        // one whose corners don't agree, as Kerf's rounded offset leaves a spur beside some slight corners, or one with a
        // free-form side, as its sharp offset may lose a short side beside one (seen on 0.12.1, not tried since), saying nothing of either.
        var moved = new System.Collections.Generic.List<(Face? Region, bool Known)>();
        // What it looks to be where that isn't known, for the words if Kerf's own taper refuses it too.
        Fault? looks = null;
        var (unknown, near) = (false, false);
        foreach (var loop in loops)
        {
            var (what, grows) = (loop.Hole ? "a hole" : "the profile", manner.Grows(loop.Hole, by, taper));
            var made = MovedLoop(loop, grows, manner, out var cannot, out var approximate);
            near |= approximate;
            if (made is null || made.Any(f => f.Area <= Tolerance))
            {
                // One that grows never comes to nothing.
                var fault = grows > 0 ? ChangesShape(loop.Hole ? "an edge of a hole shrinks to nothing" : "a gap in the profile closes")
                    : Closes(loop.Hole ? "a hole closes" : "the profile, or a part of it, narrows to nothing");
                if (!cannot && !approximate)
                {
                    return fault;
                }

                looks ??= grows > 0 ? null : fault;
                unknown = true;
                moved.Add((null, false));
                continue;
            }

            Fault? shape = null;
            var sure = !approximate;
            if (made.Count > 1)
            {
                shape = ChangesShape($"a neck in {what} closes, parting it in two");
            }
            else if (made[0].InnerWires().Count > 0)
            {
                shape = ChangesShape(loop.Hole ? "a neck in the profile closes, parting it in two" : "a gap in the profile closes, shutting a hole inside it");
            }
            else
            {
                var (corners, rounds) = Turns(loop.Region, grows, manner);
                var edge = Warned.Kept(made[0].OuterWire()).Value;
                var now = Corners(edge);
                if (now != corners || rounds.Any(p => !Checks.Within(edge, p, 1e-5, "whether a rounded corner of the taper keeps its ends")))
                {
                    Corners(Warned.Kept(loop.Region.OuterWire()).Value, out _, out var freeForm);
                    sure &= !manner.Rounded && !freeForm;
                    shape = ChangesShape(now > corners ? $"a rounded corner of {what} shrinks to nothing"
                        : grows > 0 && !manner.Rounded && !loop.Hole ? "a gap in the profile closes" : $"an edge of {what} shrinks to nothing");
                }
            }

            if (shape is not null && sure)
            {
                return shape;
            }

            looks ??= shape;
            unknown |= shape is not null;
            moved.Add((made[0], shape is null));
        }

        for (var m = 0; m < loops.Count; m++)
        {
            for (var n = 0; n < loops.Count; n++)
            {
                // Loops of different faces whose boxes are apart have nothing to run into.
                if (m != n && moved[m] is ({ } a, var sureOfA) && moved[n] is ({ } b, var sureOfB) && (loops[m].Of == loops[n].Of || Near(Boxes.Of(a).Box, Boxes.Of(b).Box)) &&
                    Between(loops[m], loops[n], m < n, faces) is { } between && !Clear(a, b, between.Inside))
                {
                    if (sureOfA && sureOfB)
                    {
                        return Closes(between.Said());
                    }

                    looks ??= Closes(between.Said());
                }
            }
        }

        if (unknown)
        {
            return looks is null ? CantOffset : looks with { Uncertain = true };
        }

        regions = [.. moved.Select(m => m.Region!.Value)];
        far = near ? double.NaN : regions.Select((f, k) => (loops[k].Hole ? -1 : 1) * f.Area).Sum();
        return null;
    }

    // Two loops that mustn't meet, whether the first is inside the second or beside it, and what to say if they do; null for
    // two that can't meet but through another. Each pair once: beside each other only in order (first).
    private static (bool Inside, System.Func<string> Said)? Between(Loop a, Loop b, bool first, System.Collections.Generic.IReadOnlyList<Face> faces)
    {
        if (a.Of == b.Of)
        {
            return a.Hole && !b.Hole ? (true, () => "a hole runs into the edge")
                : a.Hole && b.Hole && first ? (false, () => "a hole runs into another hole") : null;
        }

        string Runs() => $"{Pair(faces[a.Of], faces[b.Of], faces)} run into each other";
        // A face inside a hole of another meets that hole's edge; any other two faces, each other's.
        return a.Hole ? null
            : b.Hole ? Within(a, b.Region) ? (true, Runs) : null
            : first && !Loops([faces[b.Of]]).Any(h => h.Hole && Within(a, h.Region)) && !Loops([faces[a.Of]]).Any(h => h.Hole && Within(b, h.Region)) ? (false, Runs) : null;
    }

    // Whether a loop lies in a region, touching its edge or not.
    private static bool Within(Loop loop, Face region) =>
        loop.Wire.Edges().SelectMany(e => new[] { 0.0, 0.29, 0.61 }.Select(t => e.PositionAt(t))).All(p => Checks.Within(region, p, Tolerance, "whether one of the profile's faces lies in a hole of another"));

    // Whether two regions' edges are apart, the first still inside the second, or neither in the other.
    private static bool Clear(Face a, Face b, bool inside)
    {
        var (p, q) = (Warned.Kept(a.OuterWire()).Value, Warned.Kept(b.OuterWire()).Value);
        var (boxA, boxB) = (Boxes.Of(p).Box, Boxes.Of(q).Box);
        if (!Near(boxA, boxB))
        {
            return !inside;
        }

        const string what = "whether two of the profile's outlines, moved by the taper, run into each other";
        bool In(Wire w, Face region) => Checks.Within(region, w.Edges()[0].PositionAt(0.29), Tolerance, what);
        return !Checks.Within(p, q, Tolerance, what) && (inside ? In(p, b) : !In(p, b) && !In(q, a));
    }

    /// <summary>
    /// What a region's corners are once it has moved by an amount (outwards, or less than nothing inwards): how many are still
    /// corners, and, rounded, the ends of the round at each that opens, which lie that far square off the corner's two sides.
    /// </summary>
    private static (int Corners, System.Collections.Generic.List<Point3D> Rounds) Turns(Face region, double amount, Manner manner)
    {
        var wire = Warned.Kept(region.OuterWire()).Value;
        var rounds = new System.Collections.Generic.List<Point3D>();
        if (!manner.Rounded)
        {
            return (Corners(wire), rounds);
        }

        var normal = Frame3D.Of(region).ZDirection.ToVector();
        // Each side turned to run on from the one before it (Kerf's OrderEdges).
        var sides = wire.OrderEdges();
        // Which way round it runs, by the area it goes round.
        var at = sides[0].PositionAt(0);
        var area = 0.0;
        foreach (var edge in sides)
        {
            const int steps = 32;
            var points = Enumerable.Range(0, steps + 1).Select(n => edge.PositionAt((double)n / steps) - at).ToList();
            area += points.Zip(points.Skip(1), (p, q) => p.Cross(q).Dot(normal)).Sum();
        }

        var up = area > 0 ? normal : -1 * normal;
        var corners = 0;
        for (var k = 0; k < sides.Count; k++)
        {
            var (from, on) = (sides[k], sides[(k + 1) % sides.Count]);
            var arrives = from.TangentAt(1.0);
            var leaves = on.TangentAt(0.0);
            var turn = arrives.Cross(leaves);
            if (turn.Magnitude <= 1e-4)
            {
                continue; // runs smoothly on: no corner
            }

            if (turn.Dot(up) > 0 != amount > 0)
            {
                corners++; // closes, and stays sharp
                continue;
            }

            // Outwards, the region on the left: each side's way turned a quarter clockwise.
            var corner = from.PositionAt(1);
            rounds.Add(corner + amount / arrives.Magnitude * arrives.Cross(up));
            rounds.Add(corner + amount / leaves.Magnitude * leaves.Cross(up));
        }

        return (corners, rounds);
    }

    // Loops that touch in the profile already, where the holes go with the outside. Two of a kind draw together as they grow,
    // so run into each other from the start, and part as they shrink. A hole and what it touches, its face's edge or a face
    // inside it, move the same way, so may go on touching all the way along, with nothing between them.
    private static Fault? TouchingWith(System.Collections.Generic.IReadOnlyList<Face> faces, double by, double taper, Manner manner)
    {
        var loops = Loops(faces);
        for (var m = 0; m < loops.Count; m++)
        {
            for (var n = 0; n < loops.Count; n++)
            {
                var (a, b) = (loops[m], loops[n]);
                if (m == n || !Near(Boxes.Of(a.Wire).Box, Boxes.Of(b.Wire).Box) || Between(a, b, m < n, faces) is not { } between || !between.Inside && taper > 0 ||
                    !Checks.Within(a.Wire, b.Wire, Tolerance, "whether two outlines of the profile touch"))
                {
                    continue;
                }

                if (!between.Inside && !a.Hole)
                {
                    return new Fault(Check.Touching, $"{Pair(faces[a.Of], faces[b.Of], faces)} touch in the profile, so leaning out, each grows into the other from the start")
                    {
                        Ways = [(1, true, "lean them in ({0}), which parts them")], Otherwise = "join them into one face first, or taper each in a node of its own",
                    };
                }

                if (!between.Inside)
                {
                    return new Fault(Check.Touching, "two of the profile's holes touch in it, so leaning out with the outside, each grows into the other from the start")
                    {
                        Ways = [(1, true, "lean it in ({0}), which draws them apart"), (-1, false, "choose Lean the other way for the Holes, which draws them apart too")],
                        Otherwise = "draw the holes apart",
                    };
                }

                var (p, q) = (MovedLoop(a, manner.Grows(a.Hole, by, taper), manner, out var lostA, out _), MovedLoop(b, manner.Grows(b.Hole, by, taper), manner, out var lostB, out _));
                if (lostA || lostB || p is [var one] && q is [var two] && Clear(one, two, inside: true))
                {
                    continue; // they touch at a corner, which the taper draws away; or Kerf's own taper will tell
                }

                return new Fault(Check.Touching, a.Hole
                    ? "a hole touches its face's outer edge in the profile, and leaning with the outside it stays against it, leaving nothing between them"
                    : $"{Pair(faces[a.Of], faces[b.Of], faces)} touch in the profile, and with the hole leaning with the outside they stay touching all the way along")
                {
                    Ways = [(a.Hole ? -1 : 1, false, "choose Lean the other way for the Holes, with {0}, which draws them apart")], Otherwise = "draw them apart",
                };
            }
        }

        return null;
    }

    /// <summary>What a taper's Corners and Holes did nothing to, for the node to say: whether, rounded, any corner opens; and
    /// whether there is any hole.</summary>
    public static (bool NoCorner, bool NoHole) Idle(System.Collections.Generic.IReadOnlyList<Face> faces, double taper, bool rounded, bool holesWith)
    {
        var manner = new Manner(rounded, holesWith);
        return (rounded && !Loops(faces).Any(l => Turns(l.Region, manner.Grows(l.Hole, 1, taper), manner).Rounds.Count > 0),
                holesWith && !faces.Any(f => f.InnerWires().Count > 0));
    }


    /// <summary>
    /// Whether Kerf says its offset in the plane is near its distance, not exact (<c>offset.approximate</c>, Kerf
    /// 0.10.0-offline.6, its decision 10202: a polyline stood in for a curve bending more tightly than the distance on the
    /// side offset to). Its area is then no figure to check a volume to a part in 10⁵ by.
    /// </summary>
    private static bool Approximate<T>(global::Kerf.Result<T> offset) => offset.Diagnostics.Any(d => d.Code.Value == "offset.approximated");

    /// <summary>
    /// A result the judge of a taper only asks a question of (an offset of the outline: whether it keeps its shape, how much
    /// area it has, where it changes; each face tapered alone, to tell whose solids meet): a question
    /// (<see cref="Checks.Ask{T}(global::Kerf.Result{T}, out bool, string[])"/>), its warnings kept as the node's once, but those
    /// of <paramref name="read"/>, which the caller reads itself (an offset's <c>offset.approximate</c> where the guard reads
    /// it, <see cref="Approximate"/>; elsewhere it is doubt like any other). One Kerf made and warned of leaves the judgement in
    /// doubt, outside a trial: there is no safe side to take of a shape, so the judge goes on as it would, and what it decides
    /// is said to be unsure (<see cref="Unsure"/>): a taper it accepts as unchecked, never as checked; one it refuses with the
    /// doubt beside the reason. A failure is an answer the judge reads (it can't be offset), as before.
    /// </summary>
    private static global::Kerf.Result<T> Asked<T>(global::Kerf.Result<T> result, params string[] read)
    {
        var asked = Checks.Ask(result, out var doubtful, read);
        if (doubtful && asked.IsSuccess && !Warned.InTrial)
        {
            s_unsure = true;
        }

        return asked;
    }

    // Whether an offset the judge asked of, since the outermost of Tapered and Through began on this thread, left it in
    // doubt; and how deep in them it is, so only the outermost begins afresh (Through finds its length, then tapers).
    [System.ThreadStatic]
    private static bool s_unsure;

    [System.ThreadStatic]
    private static int s_judging;

    /// <summary>What a taper's warning says where an offset the judge asked of was one Kerf warned of.</summary>
    private const string UnsureSaid =
        "Swarf couldn't be sure this taper keeps the profile's shape: Kerf gave a warning with an offset of the profile it was judged by (Kerf's warning is shown " +
        "with this node's).";

    /// <summary>A refusal with the doubt beside its reason, where an offset the judge asked of was one Kerf warned of.</summary>
    private static Refused Unsure(Refused refused) => !s_unsure ? refused
        : new Refused(refused.Code, refused./*<*/Carrying./*>*/Said + " Kerf gave a warning with an offset of the profile this was judged by (Kerf's warning is shown with this node's), so this may be wrong.", refused./*<*/Carrying./*>*/Try)
        {
            Detail = refused.Detail, Diagnostics = refused.Diagnostics,
        };

    // Loops of the profile that touch already, which the taper moves into each other from the start, as a fault; null where
    // none do. Leaning out, two faces (a plate drawn round an island, two squares side by side) grow into each other;
    // leaning in, a hole grows into its face's outer edge or another hole it touches (a crescent: a hole tangent inside a
    // circle). Boxes first.
    private static Fault? Touching(System.Collections.Generic.IReadOnlyList<Face> faces, double taper)
    {
        if (taper < 0)
        {
            var boxes = faces.Select(f => Boxes.Of(f).Box).ToList();
            for (var m = 0; m < faces.Count; m++)
            {
                for (var n = m + 1; n < faces.Count; n++)
                {
                    if (Near(boxes[m], boxes[n]) && Checks.Within(faces[m], faces[n], Tolerance, "whether two of the profile's faces touch"))
                    {
                        return new Fault(Check.Touching, $"{Pair(faces[m], faces[n], faces)} touch in the profile, so leaning out, each grows into the other from the start")
                        {
                            Ways = [(1, false, "lean them in ({0}), which parts them")], Otherwise = "join them into one face first, or taper each in a node of its own",
                        };
                    }
                }
            }

            return null;
        }

        foreach (var face in faces)
        {
            var holes = face.InnerWires();
            for (var m = 0; m < holes.Count; m++)
            {
                var hole = Boxes.Of(holes[m]).Box;
                var inner = $"a hole of {(faces.Count == 1 ? "the profile" : Name(face, faces))}";
                if (Near(hole, Boxes.Of(Warned.Kept(face.OuterWire()).Value).Box) && Checks.Within(holes[m], Warned.Kept(face.OuterWire()).Value, Tolerance, "whether a hole of the profile touches its outer edge"))
                {
                    return new Fault(Check.Touching, $"{inner} touches its outer edge in the profile, so leaning in, the hole grows through that edge from the start")
                    {
                        Ways = [(-1, false, "lean it out ({0}), which draws the hole away from the edge")], Otherwise = "draw the hole clear of the edge",
                    };
                }

                for (var n = m + 1; n < holes.Count; n++)
                {
                    if (Near(hole, Boxes.Of(holes[n]).Box) && Checks.Within(holes[m], holes[n], Tolerance, "whether two of the profile's holes touch"))
                    {
                        return new Fault(Check.Touching, $"two holes of {(faces.Count == 1 ? "the profile" : Name(face, faces))} touch in the profile, so leaning in, each grows into the other from the start")
                        {
                            Ways = [(-1, false, "lean it out ({0}), which draws the holes apart")], Otherwise = "draw the holes apart",
                        };
                    }
                }
            }
        }

        return null;
    }

    // A profile's shape for the first rule, and whether an arc meets any corner, for the second guard: each loop once.
    // And whether a free-form side meets another at a corner, for what a refusal of a lofted profile says.
    private static (System.Collections.Generic.List<string> Shape, bool Curved, bool FreeCorner) Summary(System.Collections.Generic.IReadOnlyList<Face> faces)
    {
        var (curved, freeCorner) = (false, false);
        var shape = new System.Collections.Generic.List<string>();
        foreach (var f in faces)
        {
            var counts = new System.Collections.Generic.List<int>();
            foreach (var loop in new[] { Warned.Kept(f.OuterWire()).Value }.Concat(f.InnerWires()))
            {
                counts.Add(Corners(loop, out var bent, out var free));
                curved |= bent;
                freeCorner |= free;
            }

            shape.Add(string.Join(",", counts.Order()));
        }

        shape.Sort(System.StringComparer.Ordinal);
        return (shape, curved, freeCorner);
    }

    private static int CornersOf(System.Collections.Generic.IEnumerable<Face> faces) => faces.Sum(f => new[] { Warned.Kept(f.OuterWire()).Value }.Concat(f.InnerWires()).Sum(Corners));

    // The area of the outline offset as the taper moves its sides, for the volume the profile describes: Kerf's offset, or
    // where it can't be made of straight sides that keep their shape, their own (Straight).
    private static double OffsetArea(System.Collections.Generic.IReadOnlyList<Face> faces, double by, double taper, Manner manner)
    {
        if (by <= 0)
        {
            return faces.Sum(f => f.Area);
        }

        if (!manner.Usual)
        {
            return MovedArea(faces, by, taper, manner, out _);
        }

        var offset = Asked(Offset(faces, taper > 0 ? -by : by, new ModelOffsetOptions { Join = JoinKind.Intersection }));
        return !offset.TryGetValue(out _) && Straight(faces, taper > 0 ? -by : by) is (Kept.Yes, var area) ? area : offset.Value.Faces().Sum(f => f.Area);
    }

    // Whether straight sides offset keep the outline's shape (Straight): they do; a side shrinks to nothing (or turns
    // inside out); or two sides that share no corner meet.
    private enum Kept
    {
        Yes,
        Shrinks,
        Meets,
    }

    /// <summary>
    /// A profile of straight sides offset exactly, without Kerf's offset (which can't make some: the letter X's): each loop
    /// its corners in order, the material on its left; each corner's mitred point moves straight as the sides do, so each
    /// side's length is linear in how far they have moved (t, outwards), and the area is A + P·t + K·t², K the sum over the
    /// corners of the tangent of half the turn there (less than nothing where it turns away, as round a hole): the
    /// quadratic the second guard integrates. Whether the outline keeps its shape out to t: no side shorter than nothing
    /// at t (each linear, so t is enough), and no two sides that share no corner meeting, tried at each quarter of the way.
    /// Null where a side isn't straight or a loop can't be read as corners.
    /// </summary>
    private static (Kept Kept, double Area)? Straight(System.Collections.Generic.IReadOnlyList<Face> faces, double t) => Straight(faces, t, out _);

    // The same, giving each loop's corners where they have moved to, where the outline keeps its shape.
    private static (Kept Kept, double Area)? Straight(System.Collections.Generic.IReadOnlyList<Face> faces, double t, out System.Collections.Generic.List<Point3D[]> ends)
    {
        ends = [];
        if (faces.Count == 0 || faces.Any(f => f.Edges().Any(e => e.GeometryKind != GeometryKind.Line)))
        {
            return null;
        }

        // Points in the plane, by two directions across the normal.
        var normal = Frame3D.Of(faces[0]).ZDirection.ToVector();
        var size = System.Math.Sqrt(normal.X * normal.X + normal.Y * normal.Y + normal.Z * normal.Z);
        var (nx, ny, nz) = (normal.X / size, normal.Y / size, normal.Z / size);
        var (ax, ay, az) = System.Math.Abs(nz) < 0.9 ? (0.0, 0.0, 1.0) : (1.0, 0.0, 0.0);
        var (ux, uy, uz) = (ny * az - nz * ay, nz * ax - nx * az, nx * ay - ny * ax);
        var across = System.Math.Sqrt(ux * ux + uy * uy + uz * uz);
        (ux, uy, uz) = (ux / across, uy / across, uz / across);
        var (vx, vy, vz) = (ny * uz - nz * uy, nz * ux - nx * uz, nx * uy - ny * ux);
        var origin = Warned.Kept(faces[0].OuterWire()).Value.Edges()[0].PositionAt(0);

        var loops = new System.Collections.Generic.List<(double X, double Y)[]>();
        foreach (var face in faces)
        {
            foreach (var (wire, hole) in new[] { (Warned.Kept(face.OuterWire()).Value, false) }.Concat(face.InnerWires().Select(w => (w, true))))
            {
                if (CornersOf(wire) is not { Count: >= 3 } corners)
                {
                    return null;
                }

                var points = corners.Select(p => (X: (p.X - origin.X) * ux + (p.Y - origin.Y) * uy + (p.Z - origin.Z) * uz,
                                                  Y: (p.X - origin.X) * vx + (p.Y - origin.Y) * vy + (p.Z - origin.Z) * vz)).ToArray();
                var twice = 0.0;
                for (var k = 0; k < points.Length; k++)
                {
                    var (p, q) = (points[k], points[(k + 1) % points.Length]);
                    twice += p.X * q.Y - q.X * p.Y;
                }

                // The material on the left: an outer loop anticlockwise, a hole clockwise.
                if (hole ? twice > 0 : twice < 0)
                {
                    System.Array.Reverse(points);
                }

                loops.Add(points);
            }
        }

        // Each loop's sides' ways, the tangent of half the turn at each corner, and how each corner moves.
        var turns = 0.0;
        var shrinks = false;
        var moves = new System.Collections.Generic.List<(double X, double Y)[]>();
        foreach (var points in loops)
        {
            var m = points.Length;
            var ways = new (double X, double Y)[m];
            var lengths = new double[m];
            for (var k = 0; k < m; k++)
            {
                var (p, q) = (points[k], points[(k + 1) % m]);
                lengths[k] = System.Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y));
                if (lengths[k] <= Tolerance)
                {
                    return null;
                }

                ways[k] = ((q.X - p.X) / lengths[k], (q.Y - p.Y) / lengths[k]);
            }

            var halves = new double[m];
            var move = new (double X, double Y)[m];
            for (var k = 0; k < m; k++)
            {
                var (a, b) = (ways[(k + m - 1) % m], ways[k]);
                var dot = a.X * b.X + a.Y * b.Y;
                if (1 + dot < 1e-9)
                {
                    return null; // a side doubling back on the one before: no mitre
                }

                halves[k] = (a.X * b.Y - a.Y * b.X) / (1 + dot);
                // Outwards, the material on the left: each side's normal is its way turned a quarter clockwise.
                move[k] = ((a.Y + b.Y) / (1 + dot), (-a.X - b.X) / (1 + dot));
                turns += halves[k];
            }

            for (var k = 0; k < m; k++)
            {
                shrinks |= lengths[k] + t * (halves[k] + halves[(k + 1) % m]) <= Tolerance;
            }

            moves.Add(move);
        }

        var area = faces.Sum(f => f.Area) + faces.Sum(f => f.Edges().Sum(e => e.Length)) * t + turns * t * t;
        if (shrinks)
        {
            return (Kept.Shrinks, area);
        }

        foreach (var part in new[] { 0.25, 0.5, 0.75, 1.0 })
        {
            var sides = new System.Collections.Generic.List<(double Ax, double Ay, double Bx, double By, int Loop, int Index, int Count)>();
            for (var l = 0; l < loops.Count; l++)
            {
                var (points, move) = (loops[l], moves[l]);
                for (var k = 0; k < points.Length; k++)
                {
                    var j = (k + 1) % points.Length;
                    sides.Add((points[k].X + part * t * move[k].X, points[k].Y + part * t * move[k].Y, points[j].X + part * t * move[j].X,
                               points[j].Y + part * t * move[j].Y, l, k, points.Length));
                }
            }

            for (var m = 0; m < sides.Count; m++)
            {
                for (var n = m + 1; n < sides.Count; n++)
                {
                    var (a, b) = (sides[m], sides[n]);
                    if (a.Loop == b.Loop && (System.Math.Abs(a.Index - b.Index) == 1 || System.Math.Abs(a.Index - b.Index) == a.Count - 1))
                    {
                        continue;
                    }

                    if (System.Math.Max(a.Ax, a.Bx) + Tolerance < System.Math.Min(b.Ax, b.Bx) || System.Math.Max(b.Ax, b.Bx) + Tolerance < System.Math.Min(a.Ax, a.Bx) ||
                        System.Math.Max(a.Ay, a.By) + Tolerance < System.Math.Min(b.Ay, b.By) || System.Math.Max(b.Ay, b.By) + Tolerance < System.Math.Min(a.Ay, a.By))
                    {
                        continue;
                    }

                    if (Apart(a.Ax, a.Ay, a.Bx, a.By, b.Ax, b.Ay, b.Bx, b.By) <= Tolerance)
                    {
                        return (Kept.Meets, area);
                    }
                }
            }
        }

        // Between two of the tries a loop may have gone clean through another (a hole grown past the outline round it), crossing
        // nothing at either: what they are to each other is as it was, or they met on the way. A loop goes on over what it has
        // met, never back, so the end tells.
        var moved = loops.Zip(moves, (points, move) => points.Zip(move, (q, d) => (X: q.X + t * d.X, Y: q.Y + t * d.Y)).ToArray()).ToList();
        for (var m = 0; m < moved.Count; m++)
        {
            for (var n = 0; n < moved.Count; n++)
            {
                // Told by the corner that starts clearest of the other loop, as one that touches it is neither in nor out.
                var clear = m == n ? -1 : Enumerable.Range(0, loops[n].Length).MaxBy(k => Off(loops[m], loops[n][k]));
                if (clear >= 0 && Off(loops[m], loops[n][clear]) > Tolerance && Inside(moved[m], moved[n][clear]) != Inside(loops[m], loops[n][clear]))
                {
                    return (Kept.Meets, area);
                }
            }
        }

        ends = [.. loops.Zip(moves, (points, move) => points.Zip(move, (p, d) =>
        {
            var (x, y) = (p.X + t * d.X, p.Y + t * d.Y);
            return new Point3D(origin.X + x * ux + y * vx, origin.Y + x * uy + y * vy, origin.Z + x * uz + y * vz);
        }).ToArray())];
        return (Kept.Yes, area);
    }

    // A loop of straight sides as its corners in order, or null where its sides don't join end to end.
    private static System.Collections.Generic.List<Point3D>? CornersOf(Wire loop)
    {
        var edges = loop.OrderEdges();
        if (edges.Count < 3)
        {
            return null;
        }

        static bool Same(Point3D p, Point3D q) => (p - q).Magnitude < 1e-6;
        var (a, b) = (edges[0].PositionAt(0), edges[0].PositionAt(1));
        var (c, d) = (edges[1].PositionAt(0), edges[1].PositionAt(1));
        var at = Same(b, c) || Same(b, d) ? b : a;
        var corners = new System.Collections.Generic.List<Point3D> { Same(at, b) ? a : b };
        for (var k = 1; k < edges.Count; k++)
        {
            corners.Add(at);
            var (p, q) = (edges[k].PositionAt(0), edges[k].PositionAt(1));
            if (Same(p, at))
            {
                at = q;
            }
            else if (Same(q, at))
            {
                at = p;
            }
            else
            {
                return null;
            }
        }

        return Same(at, corners[0]) ? corners : null;
    }

    // How far a point is from a loop of corners' sides.
    private static double Off((double X, double Y)[] loop, (double X, double Y) at) => Enumerable.Range(0, loop.Length).Min(k =>
    {
        var (p, q) = (loop[k], loop[(k + 1) % loop.Length]);
        var (wx, wy) = (q.X - p.X, q.Y - p.Y);
        var along = System.Math.Clamp(((at.X - p.X) * wx + (at.Y - p.Y) * wy) / (wx * wx + wy * wy), 0, 1);
        var (ex, ey) = (p.X + along * wx - at.X, p.Y + along * wy - at.Y);
        return System.Math.Sqrt(ex * ex + ey * ey);
    });

    // Whether a loop of corners goes round a point.
    private static bool Inside((double X, double Y)[] loop, (double X, double Y) at)
    {
        var inside = false;
        for (var k = 0; k < loop.Length; k++)
        {
            var (p, q) = (loop[k], loop[(k + 1) % loop.Length]);
            inside ^= p.Y > at.Y != q.Y > at.Y && at.X < p.X + (at.Y - p.Y) / (q.Y - p.Y) * (q.X - p.X);
        }

        return inside;
    }

    // How far apart two sides are in the plane: nothing where they cross.
    private static double Apart(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
    {
        static double Side(double px, double py, double qx, double qy, double rx, double ry) => (qx - px) * (ry - py) - (qy - py) * (rx - px);
        var (d1, d2) = (Side(ax, ay, bx, by, cx, cy), Side(ax, ay, bx, by, dx, dy));
        var (d3, d4) = (Side(cx, cy, dx, dy, ax, ay), Side(cx, cy, dx, dy, bx, by));
        if (((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0)))
        {
            return 0;
        }

        static double ToSide(double px, double py, double qx, double qy, double rx, double ry)
        {
            var (wx, wy) = (qx - px, qy - py);
            var along = System.Math.Clamp(((rx - px) * wx + (ry - py) * wy) / (wx * wx + wy * wy), 0, 1);
            var (ex, ey) = (px + along * wx - rx, py + along * wy - ry);
            return System.Math.Sqrt(ex * ex + ey * ey);
        }

        return System.Math.Min(System.Math.Min(ToSide(ax, ay, bx, by, cx, cy), ToSide(ax, ay, bx, by, dx, dy)),
                               System.Math.Min(ToSide(cx, cy, dx, dy, ax, ay), ToSide(cx, cy, dx, dy, bx, by)));
    }

    // The same where the offset may not be made (a free-form outline part way along): NaN where it can't, or where Kerf
    // made it only near its distance (approximate, which is said apart).
    private static double OffsetAreaOrNot(System.Collections.Generic.IReadOnlyList<Face> faces, double by, double taper, Manner manner, out bool approximate)
    {
        approximate = false;
        if (by <= 0)
        {
            return faces.Sum(f => f.Area);
        }

        if (!manner.Usual)
        {
            return MovedArea(faces, by, taper, manner, out approximate);
        }

        var made = Asked(Offset(faces, taper > 0 ? -by : by, new ModelOffsetOptions { Join = JoinKind.Intersection }), "offset.approximated");
        approximate = made.IsSuccess && Approximate(made);
        return !approximate && made.TryGetValue(out var offset) && offset.Faces().Count > 0 ? offset.Faces().Sum(f => f.Area) : double.NaN;
    }

    /// <summary>
    /// The one judge of a taper (feature depth, after its fourth review): accepted exactly when this says nothing. First
    /// the outline must keep its shape (<see cref="Outline"/>); where Kerf's offset of it can't tell, or only roughly, what
    /// follows decides (<see cref="Fault.Uncertain"/>). Then what Kerf's taper built, once: built at all, valid,
    /// the distance long, its solids neither overlapping nor touching (boxes first), its far end's loops not crossing;
    /// and, a second guard independent of the first, its volume that of the outline's sides carried straight on: the
    /// mitred offset's area integrated along the length, which Simpson's rule (start, middle, far end) gives exactly while
    /// the outline keeps its shape, as each area is a quadratic in how far the sides have moved. The guard applies whether
    /// Kerf drafts the sides (every edge a line or an arc) or lofts them (any other curve) to the offset copy; where the
    /// outline can't be offset, at the far end or part of the way along, there is nothing to integrate, and the taper is
    /// accepted with the warning that it couldn't be checked: never quietly taken as right.
    /// </summary>
    // A taper as a notice of a fault met building it says what was tried.
    private static string Tried(double distance, bool both, double taper) =>
        $"a taper of {F(taper)}° over {(both ? $"{F(2 * System.Math.Abs(distance))} mm, Symmetric" : $"{F(System.Math.Abs(distance))} mm")}{(Warned.InTrial ? ", to find what fits" : "")}";

    private static Fault? Judge(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper, Manner manner, out Part made, bool shapeKnown = false) =>
        Judge(faces, distance, both, taper, manner, out made, out _, shapeKnown);

    // The same, giving the warning of a taper whose volume couldn't be checked closely enough, if any.
    private static Fault? Judge(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper, Manner manner, out Part made, out string? doubt,
                                bool shapeKnown = false)
    {
        made = default!;
        doubt = null;
        var normal = OneWay(faces, "taper the extrusion");
        var by = System.Math.Abs(distance) * System.Math.Tan(System.Math.Abs(taper) * System.Math.PI / 180);
        var (ruleOff, loftedOff) = (false, false);
        // <not-exported>
        ruleOff = Probing.Value is { NoShapeRule: true };
        loftedOff = Probing.Value is { NoLoftedGuard: true };
        // </not-exported>
        // Known to keep its shape (an advised figure, inside what the search found), the plane isn't asked again.
        var far = double.NaN;
        // What the profile is (its loops' corners, whether an arc meets one), worked out once for the rule and the guard.
        var (shape, curved, freeCorner) = Summary(faces);
        var outline = shapeKnown || ruleOff ? null : Outline(faces, by, taper, manner, out far, shape);
        if (outline is { InPlane: true, Uncertain: false } or { Check: Check.Touching })
        {
            return outline;
        }

        // What the plane couldn't tell, Kerf's own taper decides: refused by both, it is what the plane saw.
        var looks = outline is { InPlane: true } ? outline : null;

        // <not-exported>
        if (Probing.Value is { } counting)
        {
            counting.Builds++;
        }

        // </not-exported>
        // Kerf judges a taper itself too (Kerf 0.10.0, its decisions 3201 to 3207), failing with a code where it changes
        // shape (how far along, its bound), can't be offset, or where it lofts the sides (free-form curves, or lines and arcs
        // whose draft failed) and the loft, measured on its sides, is further from the taper's than the limit, or its volume
        // further off than Kerf accepts. Within the limit it builds the loft and warns how far it strays
        // (modeling.taper-approximate), which the node keeps, said in Swarf's words (Explain). Kerf's figures are true, so
        // a refusal says them; Swarf's guards judge only what Kerf built and kept.
        //
        // Which face a failure, a warning or a solid is of is known by construction, never by geometry: Kerf tapers each face
        // of a profile apart, in order, and refuses at the first it can't. Its refusal and its warnings carry which face they
        // are of (the value `face`, the face's index among those given, from Kerf 0.10.0-offline.6, its decision 3215), and
        // its wire names the loft within that face (0 its outer outline, then its holes). Geometry can't tell them apart: a
        // plate's hole and the island that fills it have the same area and centroid, and their solids touch along the edge
        // they share. Only where solids meet is each face tapered in a call of its own (EachFace), as which solids are whose
        // is carried by no diagnostic. The whole profile is tapered in one call, as its result: Kerf's record of it (what made
        // what) and, both ways, its fuse of every face's two halves are that call's.
        var drafted = faces.All(f => f.Edges().All(e => e.GeometryKind is GeometryKind.Line or GeometryKind.Circle));
        var approximate = new System.Collections.Generic.List<global::Kerf.Diagnostic>();
        var options = manner.Of(new ModelExtrudeOptions { BothDirections = both, Taper = Angle.FromDegrees(taper), MaxTaperDeviation = TaperLimit });
        try
        {
            var extruded = Warned.Kept(Extrude(faces, distance, options));
            // <not-exported>
            extruded = Values.KerfSeam.Planted("taper", extruded);
            // </not-exported>
            // A fault in Kerf is no taper that can't be made (KerfFaults): it ends the judgement, the taper asked's own
            // failure where this is the taper asked, else a trial's of the search for what fits.
            KerfFaults.Check(extruded.Diagnostics, Tried(distance, both, taper), asked: !Warned.InTrial);
            if (!extruded.TryGetValue(out var built))
            {
                if (extruded.Error is { } changed && changed.Code == ModelingDiagnostics.TaperChangesShape &&
                    changed.TryGetValue(global::Kerf.DiagnosticValue.Bound, out var bound))
                {
                    return looks ?? new Fault(Check.KerfChangesShape, "the profile's outline changes shape") { Bound = bound, KerfWords = changed.Message };
                }

                // A sharp corner whose sides part (rule C): its bound and its face are Kerf's values. Kerf's words name the
                // corner's point, which no value carries, so they are the detail; Swarf names the face.
                if (extruded.Error is { } unmet && unmet.Code == ModelingDiagnostics.TaperCornerGap)
                {
                    var k = faces.Count == 1 ? 0 : FaceOf(unmet, faces.Count) ?? -1;
                    return new Fault(Check.KerfCornerUnmet, "a sharp corner's sides part")
                    {
                        Bound = unmet.TryGetValue(global::Kerf.DiagnosticValue.Bound, out var parts) ? parts : double.NaN, KerfWords = unmet.Message,
                        Lofted = !drafted, Face = faces.Count > 1 && k >= 0 ? Name(faces[k], faces) : null,
                    };
                }

                if (extruded.Error is { } whole && whole.Code == ModelingDiagnostics.TaperInexact)
                {
                    // The face Kerf refused, as its refusal says (-1 where it says none, which Kerf 0.10.0-offline.6 always
                    // does: the refusal is then said of the profile, unnamed, never of a face guessed).
                    var (k, wrong) = (faces.Count == 1 ? 0 : FaceOf(whole, faces.Count) ?? -1, whole);

                    if (wrong.TryGetValue("volume", out var volume) && wrong.TryGetValue("expected", out var expected))
                    {
                        return new Fault(Check.KerfInexact, "Kerf's loft isn't near enough the taper")
                        {
                            Lofted = true, FreeCorner = freeCorner, KerfWords = wrong.Message, Volume = volume, Expected = expected,
                            Largest = wrong.TryGetValue("largest", out var largest) ? largest : null,
                            Mean = wrong.TryGetValue("mean", out var mean) ? mean : null,
                            Wire = wrong.TryGetValue("wire", out var wire) ? (int)System.Math.Round(wire) : null,
                            Faces = faces.Count,
                            // The holes of the face refused (of every face, where Kerf didn't say which)
                            Holes = k >= 0 ? faces[k].InnerWires().Count : faces.Sum(f => f.InnerWires().Count),
                            Face = faces.Count > 1 && k >= 0 ? Name(faces[k], faces) : null,
                        };
                    }
                }

                return looks ?? NotBuilt with { KerfWords = extruded.Error?.Message, NotFollowed = extruded.Error?.Code == ModelingDiagnostics.TaperNotOffset };
            }

            // A hole that meets the outline or another part way along: Kerf cuts them from the outer solid as they are, and warns.
            // Swarf's rule in the plane finds it but where it can't offset a loop, and there Kerf's word is taken. Loops that
            // touch in the profile meet at its very start, and are no fault where the plane found them parting (Touching,
            // TouchingWith): built, with Kerf's warning.
            if (extruded.Diagnostics.FirstOrDefault(d => d.Code == ModelingDiagnostics.TaperChangesShape) is { } meets && meets.TryGetValue(global::Kerf.DiagnosticValue.Bound, out var reached) &&
                (looks is not null || !manner.Usual && reached > Tolerance))
            {
                return looks ?? new Fault(Check.KerfChangesShape, "the profile's outline changes shape") { Bound = reached, KerfWords = meets.Message };
            }

            approximate.AddRange(extruded.Diagnostics.Where(d => d.Severity == global::Kerf.Severity.Warning && d.Code == ModelingDiagnostics.TaperApproximate));
            made = built;
        }
        catch (System.Exception e) when (e is not System.OperationCanceledException and not System.OutOfMemoryException)
        {
            // A bug in Kerf ends the work, a fault in Swarf's own code goes on to the safety net: only Kerf's refusal is read below.
            KerfFaults.Sort(e, Tried(distance, both, taper), asked: !Warned.InTrial);

            return looks ?? NotBuilt;
        }

        var start = faces[0].Center();
        var (least, most, within) = Along(made.Shape, start, normal);
        var (wantLeast, wantMost) = both ? (-System.Math.Abs(distance), System.Math.Abs(distance)) : distance > 0 ? (0.0, distance) : (distance, 0.0);
        var reachOff = System.Math.Max(System.Math.Abs(least - wantLeast), System.Math.Abs(most - wantMost));
        // A box Kerf measured from a mesh (C32) may lie outside the solid by its tolerance: off by more than that and the
        // check's own 1e-4 is wrong; off by less, but more than 1e-4, it can't be told from right, and is said so, never
        // refused as wrong nor taken as checked.
        if (!made.IsValid || reachOff > 1e-4 + within)
        {
            return looks ?? BuiltWrongly("the sides cross each other");
        }

        var reachDoubt = reachOff > 1e-4
            ? $"Swarf couldn't check how far this taper reaches closely: Kerf measured the solid's box from a fine mesh, sure only to within {Checks.Fine(within)} mm, so a length off the distance by up to that can't be told from right."
            : null;

        // Its solids, one a face: none may meet another, touching included, but where their faces already touch in the
        // profile (a plate drawn round an island): leaning in, those part as they go, and meet only along the edge they
        // share at the start, which is the profile's own. (Leaning out, they overlap from the start, which the rule in the
        // plane refuses first.) Where some meet, which faces they are is found by tapering each face in its own call.
        var solids = made.Solids();
        var meet = false;
        for (var m = 0; m < solids.Count && !meet; m++)
        {
            for (var n = m + 1; n < solids.Count && !meet; n++)
            {
                meet = Near(Boxes.Of(solids[m]).Box, Boxes.Of(solids[n]).Box) && Checks.Within(solids[m], solids[n], Tolerance, "whether two of the tapered solids meet");
            }
        }

        if (meet && Meeting(faces, EachFace(faces, distance, options), taper) is { } met)
        {
            return looks ?? met;
        }

        // Its far end (each end, both ways): no loop crossing itself or another, judged by its edges, those that don't
        // share an end tried pairwise, boxes first.
        foreach (var off in both ? new[] { distance, -distance } : new[] { distance })
        {
            foreach (var cap in made.Faces().Where(f => f.GeometryKind == GeometryKind.Plane && System.Math.Abs(Frame3D.Of(f).ZDirection.ToVector().Dot(normal)) > 1 - 1e-9 &&
                                                         System.Math.Abs((f.Center() - start).Dot(normal) - off) < 1e-6))
            {
                // Each edge's ends and box asked of Kerf once.
                var edges = cap.Edges();
                var ends = edges.Select(e => e.Vertices()).ToList();
                var boxes = edges.Select(e => Boxes.Of(e).Box).ToList();
                for (var m = 0; m < edges.Count; m++)
                {
                    for (var n = m + 1; n < edges.Count; n++)
                    {
                        if (!Near(boxes[m], boxes[n]) || ends[n].Any(v => ends[m].Any(e => e.IsSame(v))))
                        {
                            continue;
                        }

                        if (Checks.Within(edges[m], edges[n], Tolerance, "whether the tapered sides cross each other"))
                        {
                            return looks ?? BuiltWrongly("the sides cross each other");
                        }
                    }
                }
            }
        }

        // The second guard: the volume the outline's straight sides describe, integrated knowing its own error. Where Kerf
        // drafts the sides (every edge a line or an arc) as before; where it lofts them (any other curve: an ellipse, a
        // spline, a font's curves) too, wherever the offset can be made, the offset's area being no quadratic there, so
        // integrated as an arc at a corner is.
        if (looks is not null)
        {
            // Kerf followed it where it couldn't be offset: built, and unchecked for the same reason.
            doubt = Unchecked("can't be offset in its plane as far as the taper moves it", made.Volume);
        }
        else if (outline?.Check == Check.CantOffset)
        {
            // Kerf built it, but the outline can't be offset in the plane even a hair, so there is no volume to compare
            // its solid with: given, and said to be unchecked, never quietly taken as right.
            doubt = Unchecked("can't be offset in its plane", made.Volume);
        }
        else if (drafted || !loftedOff)
        {
            // What Kerf accepted of the lofts it built (TaperAllowance): Swarf's guard, judging the whole profile's solid
            // (every face, each outer loft less its holes'), allows no more than the sum of Kerf's bounds on each loft, so it
            // never refuses what Kerf accepted, and still finds a face left out or a hole not cut.
            var allowance = approximate.Count == 0 ? 0 : TaperAllowance(faces, distance, both, taper, ByFace(approximate, faces.Count), manner.Rounded, manner.HolesWith);
            var (fault, uncertain) = Guard(faces, distance, both, taper, manner, by, far, made.Volume, curved || !drafted, lofted: !drafted, allowance);
            if (fault is not null)
            {
                // Whether Kerf lofted any of it, so a refusal blames a loft only where there was one: it warns of a loft past
                // its tolerance, and keeps no record of a one-way taper with any wire lofted, where it keeps one of sides it
                // drafted or ruled (Kerf 0.10.0-offline.6, its decision 3211). Both ways it keeps none either way, so there
                // only its warning says.
                var lofted = !drafted && (approximate.Count > 0 || (!both && made.History is null));
                return new Fault(Check.WrongVolume, fault) { Lofted = lofted, FreeCorner = freeCorner };
            }

            doubt = uncertain;
        }

        doubt = doubt is null ? reachDoubt : reachDoubt is null ? doubt : doubt + " " + reachDoubt;
        return null;
    }

    /// <summary>
    /// How far a tapered solid Kerf lofted and warned of (<paramref name="warnings"/>, its <c>modeling.taper-approximate</c>)
    /// may hold from the taper's volume, by Kerf's own bounds on each loft it accepted (its decision 3206): a loft's volume
    /// within 0.1% of its taper's, and within twice its sides' mean distance from the taper's times their area (Kerf's
    /// third guard). Each loft's bound is the lesser, its taper's volume and side area bounded from above by the wire's
    /// area, length and how far it moves (h·(A + P·d + π·d²), h·(P + π·d)); the loft a warning names takes its mean, any
    /// other of that face its largest distance (which bounds every loft's mean, as the warning's loft strays furthest), and
    /// a face with no warning Kerf's tolerance. The sum over every loft is no looser than Kerf's own bounds summed, and
    /// never tighter, so the whole solid's volume within it is what Kerf accepted, and one past it (a face left out, a hole
    /// not cut) is caught.
    /// </summary>
    internal static double TaperAllowance(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper,
                                          System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic>> warnings,
                                          bool rounded = false, bool holesWith = false)
    {
        var h = (both ? 2 : 1) * System.Math.Abs(distance);
        var d = System.Math.Abs(distance) * System.Math.Tan(System.Math.Abs(taper) * System.Math.PI / 180);
        var mitred = new Manner(rounded, holesWith).Offset;
        var allowance = 0.0;
        for (var k = 0; k < faces.Count; k++)
        {
            var wires = new System.Collections.Generic.List<Wire> { Warned.Kept(faces[k].OuterWire()).Value };
            wires.AddRange(faces[k].InnerWires());
            // The face's own warning (one, or none where its lofts are within Kerf's tolerance; both ways one a side, the
            // further taken for both, as each side's loft is the same length).
            var own = warnings[k];
            var warning = own.Count == 0 ? null : own.MaxBy(w => w.TryGetValue("largest", out var l) ? l : 0);
            var largest = warning is not null && warning.TryGetValue("largest", out var furthest) ? furthest : Tolerance;
            for (var i = 0; i < wires.Count; i++)
            {
                // The region the wire bounds grows along the length where it moves out (the outline leaning out, a hole as
                // the profile narrows, or as it widens where the holes go with the outside), else shrinks; an offset contains the one before it, so the taper's volume of this
                // wire is at most the length times its larger end's area: the far end's, offset as Kerf offsets it (sharp
                // corners kept), where it grows; its own where it shrinks.
                var grows = (i == 0 || holesWith) == (taper < 0);
                var area = WireArea(wires[i]);
                var volume = h * (grows ? GrownArea(wires[i], d, mitred) ?? double.PositiveInfinity : area);
                var perimeter = wires[i].Edges().Sum(e => e.Length);
                // Kerf's own figure for the area of a loft's sides (TaperOutline.SideArea).
                var sides = h * (perimeter + System.Math.PI * d);
                var mean = warning is not null && warning.TryGetValue("wire", out var wire) && (int)System.Math.Round(wire) == i &&
                           warning.TryGetValue("mean", out var m) ? m : largest;
                // Kerf accepts a loft whose volume is within 0.1% of its taper's, and within its own tolerance (the sides'
                // length times Kerf.Modeling's tolerance, and a part in 10⁹), twice its sides' mean distance times their area,
                // and the measures' error (a part in 10⁶, twice) of its taper's (TaperOutline.Expected, Solid.ExtrudeTaper):
                // the lesser. Not known here: Kerf's integral's own error where its rule doesn't settle, which Swarf's own
                // estimate of the volume allows for apart. Where the far end's area isn't known, no 0.1% can be said, and
                // the measures' share is of the wire's own area grown by far more than it can hold.
                var known = !double.IsPositiveInfinity(volume);
                var bound = h * perimeter * Tolerance + 2 * mean * sides + (1e-9 + 2e-6) * (known ? volume : h * (area + 10 * d * perimeter + 100 * d * d));
                allowance += known ? System.Math.Min(1e-3 * volume, bound) : bound;
            }
        }

        return allowance;
    }

    /// <summary>The name of the value Kerf's taper diagnostics carry for which of the faces given they are of (its
    /// <c>TaperOutline.FaceValue</c>, decision 3215): 0-based, in the order given.</summary>
    internal const string FaceValue = "face";

    // Which of the faces given a taper diagnostic is of, by Kerf's value; null where it carries none, or one that isn't a
    // face given (which Kerf never gives).
    private static int? FaceOf(global::Kerf.Diagnostic d, int faces) =>
        d.TryGetValue(FaceValue, out var f) && System.Math.Round(f) is var k && k >= 0 && k < faces && k == f ? (int)k : null;

    /// <summary>
    /// A taper's warnings that it is approximate, each face's own, by the face Kerf says each is of (<see cref="FaceValue"/>).
    /// A warning that says no face is put with every face: each face's allowance then takes it, which is looser, never
    /// tighter, so Swarf's guard never refuses what Kerf accepted (Kerf 0.10.0-offline.6 says the face of every one).
    /// </summary>
    internal static System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic>> ByFace(
        System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> approximate, int faces) =>
        faces == 1 ? [approximate]
        : [.. System.Linq.Enumerable.Range(0, faces).Select(k => (System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic>)[.. approximate.Where(w => FaceOf(w, faces) is not { } f || f == k)])];

    // Each face tapered in a call of its own, in order, as Kerf tapers them: what each made is that face's, which is how
    // solids that meet are told apart. A question (Asked), not a trial: whether the faces' solids meet decides a refusal. Its
    // loft's own approximation (modeling.taper-approximate), the whole call's too and read by the guard there, is read;
    // any other warning leaves the judgement in doubt, said.
    private static System.Collections.Generic.List<global::Kerf.Result<Part>> EachFace(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, ModelExtrudeOptions options) =>
        [.. faces.Select(f => Asked(Extrude([f], distance, options), ModelingDiagnostics.TaperApproximate.Value))];

    // Where some of a tapered profile's solids meet: the faces whose own solids meet, unless, leaning in, they touch in the
    // profile already (they part as they go). Null where none is a fault.
    private static Fault? Meeting(System.Collections.Generic.IReadOnlyList<Face> faces, System.Collections.Generic.List<global::Kerf.Result<Part>> each, double taper)
    {
        var made = each.Select(r => r.TryGetValue(out var part) ? part.Solids() : null).ToList();
        if (faces.Count == 1)
        {
            return BuiltWrongly("two of its solids run into each other");
        }

        for (var p = 0; p < faces.Count; p++)
        {
            for (var q = p + 1; q < faces.Count; q++)
            {
                if (made[p] is not { } a || made[q] is not { } b ||
                    !a.Any(x => b.Any(y => Near(Boxes.Of(x).Box, Boxes.Of(y).Box) && Checks.Within(x, y, Tolerance, "whether the profile's tapered faces run into each other"))))
                {
                    continue;
                }

                if (taper > 0 && Checks.Within(faces[p], faces[q], Tolerance, "whether two of the profile's faces touch"))
                {
                    continue;
                }

                return BuiltWrongly($"{Pair(faces[p], faces[q], faces)} run into each other");
            }
        }

        // Solids of one face meeting, or a face its own call couldn't make where the whole call did (which a deterministic
        // Kerf doesn't give): said, unnamed.
        static bool Within(System.Collections.Generic.IReadOnlyList<Solid> ones) =>
            ones.Select((x, i) => ones.Skip(i + 1).Any(y => Near(Boxes.Of(x).Box, Boxes.Of(y).Box) && Checks.Within(x, y, Tolerance, "whether two of the profile's solids run into each other"))).Any(t => t);
        return made.Any(m => m is null || Within(m)) ? BuiltWrongly("two of the profile's solids run into each other") : null;
    }

    // The area a wire bounds, or, where Kerf can't make a face of it alone, its box's, which is more: still an upper bound.
    private static double WireArea(Wire wire)
    {
        try
        {
            return System.Math.Abs(Warned.Kept(global::Kerf.Construction.ShapeFactory.FromWire(wire, planarOnly: true, fix: true)).Value.Area);
        }
        catch (System.Exception e) when (KerfFaults.Catches(e, asWas: false))
        {
            // A bug in Kerf (an argument out of range among them) is no outline it can't make a face of (KerfFaults). A fault in Swarf's own code, or one whose fault can't be told, isn't caught (KerfFaults.Catches): it goes on to the safety net.
            KerfFaults.Sort(e, "a face of one of the profile's outlines, to judge the taper by its area");

            var box = Boxes.Of(wire).Box;
            return (box.Maximum.X - box.Minimum.X) * (box.Maximum.Y - box.Minimum.Y) + (box.Maximum.Y - box.Minimum.Y) * (box.Maximum.Z - box.Minimum.Z) + (box.Maximum.X - box.Minimum.X) * (box.Maximum.Z - box.Minimum.Z);
        }
    }

    // The area a wire bounds offset out by a distance, sharp corners kept; null where Kerf can't offset it.
    private static double? GrownArea(Wire wire, double by, ModelOffsetOptions mitred)
    {
        try
        {
            return Asked(Offset(Warned.Kept(global::Kerf.Construction.ShapeFactory.FromWire(wire, planarOnly: true, fix: true)).Value, by, mitred)).TryGetValue(out var grown) && grown.Faces().Count > 0
                ? System.Math.Abs(grown.Faces().Sum(f => f.Area)) : null;
        }
        catch (System.Exception e) when (KerfFaults.Catches(e, asWas: false))
        {
            // A bug in Kerf is no outline it can't offset (KerfFaults). A fault in Swarf's own code, or one whose fault can't be told, isn't caught (KerfFaults.Catches): it goes on to the safety net.
            KerfFaults.Sort(e, $"an offset of one of the profile's outlines by {F(by)} mm, to judge the taper by its area");

            return null;
        }
    }

    /// <summary>
    /// The second guard: the built solid's volume against the outline's offset area integrated along the length. Where
    /// every corner is between two straight sides, each area is a quadratic in how far the sides have moved, and Simpson's
    /// rule on the profile, the middle and the far end (whose area the first rule found already) is exact. Where a side
    /// beside a corner is an arc, the corner moves along a curve: Simpson's rule on two, four and then eight pieces, each
    /// compared with the last to know its own error (Richardson's), until that error is a tenth of the tolerance. Within
    /// that bound, a mismatch is a refusal. Past it, Swarf can't say Kerf's solid is wrong: within the estimate's own error
    /// it is accepted; beyond, it is accepted with a warning that the taper couldn't be checked, never refused in untrue words.
    /// </summary>
    private static (string? Fault, string? Doubt) Guard(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper, Manner manner, double by,
                                                        double far, double volume, bool curved, bool lofted = false, double allowance = 0)
    {
        var h = System.Math.Abs(distance);
        var areas = new System.Collections.Generic.Dictionary<int, double> { [0] = faces.Sum(f => f.Area) };
        var known = !double.IsNaN(far);
        var approximate = false;
        double At(int k, int of)
        {
            // By eighths of the way, so each offset is made once whatever the pieces.
            var key = k * (8 / of);
            if (!areas.TryGetValue(key, out var area))
            {
                var inexact = false;
                area = key == 8 && known ? far : lofted ? OffsetAreaOrNot(faces, by * key / 8, taper, manner, out inexact) : OffsetArea(faces, by * key / 8, taper, manner);
                approximate |= inexact;
                areas[key] = area;
            }

            return area;
        }

        double Simpson(int pieces)
        {
            var sum = 0.0;
            for (var k = 0; k <= pieces; k++)
            {
                sum += (k == 0 || k == pieces ? 1 : k % 2 == 1 ? 4 : 2) * At(k, pieces);
            }

            return (both ? 2 : 1) * h / (3 * pieces) * sum;
        }

        // With no arc at a corner the area is a quadratic whose slope at the start is the profile's length round its loops
        // (outwards for a lean out, inwards for a lean in), and whose far end the first rule offset already: integrated
        // exactly with no offset more.
        if (!curved)
        {
            var a0 = areas[0];
            var a1 = known ? far : At(8, 8);
            // (A hole that goes with the outside gives up what it loses, so its length counts the other way.)
            var slope = (taper > 0 ? -1 : 1) * (faces.Sum(f => f.Edges().Sum(e => e.Length)) -
                                                (manner.HolesWith ? 2 * faces.Sum(f => f.InnerWires().Sum(w => w.Edges().Sum(e => e.Length))) : 0));
            var bend = by == 0 ? 0 : (a1 - a0 - slope * by) / (by * by);
            var exact = (both ? 2 : 1) * h * (a0 + slope * by / 2 + bend * by * by / 3);
            var within = 1e-5 * System.Math.Max(1, exact) + allowance;
            return System.Math.Abs(volume - exact) > within ? (Mismatch(volume, exact), null) : (null, null);
        }

        // A lofted outline that can't be offset part of the way along (though it can at the far end) leaves nothing to
        // integrate: the solid is given, said to be unchecked, never quietly taken as right.
        var estimate = Simpson(2);
        if (double.IsNaN(estimate))
        {
            return (null, Unchecked(approximate ? Inexactly : "can't be offset part of the way along", volume));
        }

        var error = 0.0;
        var tolerance = 1e-5 * System.Math.Max(1, estimate);
        if (curved)
        {
            foreach (var pieces in new[] { 4, 8 })
            {
                var finer = Simpson(pieces);
                if (double.IsNaN(finer))
                {
                    return (null, Unchecked(approximate ? Inexactly : "can't be offset part of the way along", volume));
                }

                error = System.Math.Abs(finer - estimate) / 15;
                estimate = finer;
                tolerance = 1e-5 * System.Math.Max(1, estimate);
                if (error <= tolerance / 10)
                {
                    break;
                }
            }
        }

        var off = System.Math.Abs(volume - estimate);
        if (error <= tolerance / 10)
        {
            return off > tolerance + allowance ? (Mismatch(volume, estimate), null) : (null, null);
        }

        var (built, described) = Volumes(volume, estimate);
        return off <= 15 * error + tolerance + allowance
            ? (null, null)
            : (null, $"Swarf couldn't check this taper's volume closely enough: Kerf's solid holds {built} mm³, and the " +
                     $"profile's sides carried straight on {described} mm³, give or take {F(System.Math.Round(15 * error, 3))} mm³.");
    }

    // Why the guard had nothing to check against where Kerf's offset of the outline is only near its distance.
    private const string Inexactly = "can be offset only approximately part of the way along (Kerf put short straight lines in place of a curve " +
                                     "bending more tightly than the taper moves it)";

    // The warning of a taper whose volume there was nothing to check against, the outline being one that can't be offset.
    private static string Unchecked(string why, double volume) =>
        $"Swarf couldn't check this taper's volume: the profile {why}, so there is nothing to compare Kerf's solid of {Volumes(volume, volume).A} mm³ with.";

    // The second guard's refusal: the two volumes, told apart.
    private static string Mismatch(double volume, double described)
    {
        var (built, wanted) = Volumes(volume, described);
        return $"the tapered solid Kerf built isn't the one the profile describes: it holds {built} mm³, where the profile's sides carried " +
               $"straight on hold {wanted} mm³";
    }

    // Two volumes a maker compares, to a thousandth of a mm³, or to as many more places as it takes to tell them apart (up
    // to twelve), so two figures said to differ never read the same.
    private static (string A, string B) Volumes(double a, double b)
    {
        var places = 3;
        while (places < 12 && a != b && System.Math.Round(a, places) == System.Math.Round(b, places))
        {
            places++;
        }

        string Said(double x)
        {
            var r = System.Math.Round(x, places);
            return /*<*/Values.InWords.Figure(x, /*>*/(r == 0 ? 0 : r).ToString("0." + new string('#', places), System.Globalization.CultureInfo.InvariantCulture)/*<*/, places)/*>*/;
        }

        return (Said(a), Said(b));
    }

    // Whether two boxes come within the tolerance of each other.
    private static bool Near(BoundingBox a, BoundingBox b) =>
        !(a.Minimum.X > b.Maximum.X + Tolerance || b.Minimum.X > a.Maximum.X + Tolerance || a.Minimum.Y > b.Maximum.Y + Tolerance ||
          b.Minimum.Y > a.Maximum.Y + Tolerance || a.Minimum.Z > b.Maximum.Z + Tolerance || b.Minimum.Z > a.Maximum.Z + Tolerance);

    /// <summary>The most Kerf builds of the whole profile a refusal costs where its figures are made as advised: the one asked
    /// for, and one to confirm each of the two. More where one isn't, as another that is made is looked for.</summary>
    public const int MostBuilds = 3;

    /// <summary>
    /// The refusal of a taper the judge refused. Where the outline doesn't keep its shape, how far along and the most
    /// taper and Distance that fit are searched on the outline in the plane alone (no build), rounded down, and each
    /// confirmed by one build; a figure the build doesn't confirm is left out, never searched again. Where only the built
    /// solid could judge, what is true is said without figures. Where Kerf can't build the taper at all, even a slight
    /// one, the faces it can't are named (each tried alone).
    /// </summary>
    private static Refused Refusal(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper, Manner manner, Fault fault, double? inLine = null)
    {
        // Kerf's own words, where Kerf refused it, under Swarf's.
        var said = Worded(faces, distance, both, taper, manner, fault, inLine);
        return fault.KerfWords is null || said.Detail is not null ? said : new Refused(said.Code, said./*<*/Carrying./*>*/Said, said./*<*/Carrying./*>*/Try) { Detail = fault.KerfWords };
    }

    // How far a taper goes, as its refusal says it.
    private static string Over(double distance, bool both, double? inLine)
    {
        var side = inLine ?? System.Math.Abs(distance);
        return inLine is not null ? $"through the target, {F(side)} mm of it in line"
            : both ? $"over a Distance of {F(2 * side)} mm, Symmetric ({F(side)} mm each side)"
            : $"over a Distance of {F(side)} mm";
    }

    private static Refused Worded(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper, Manner manner, Fault fault, double? inLine,
                                 double? within = null, int turn = 0)
    {
        var through = inLine is not null;
        var side = inLine ?? System.Math.Abs(distance);
        var over = Over(distance, both, inLine);
        var lean = System.Math.Sign(taper) * 0.01;
        // Rounding the corners asks more of Kerf than carrying them on (it never lofts such a taper): where that alone is what
        // can't be done, sharp corners are the way out, tried before it is said.
        if (manner.Rounded && fault.Check == Check.NotBuilt && Warned.Trying(() => Judge(faces, distance, both, taper, manner with { Rounded = false }, out _)) is null)
        {
            return new Refused("swarf.taper-not-built", $"A taper of {F(taper)}° {over} can't be made with its corners rounded: Kerf couldn't round them exactly. With sharp corners it can.",
                "Choose Sharp for the Corners (under More options).");
        }

        var cannot = fault.Check != Check.NotBuilt ? new System.Collections.Generic.List<Face>() : faces.Where(f =>
        {
            // <not-exported>
            if (Probing.Value is { } probe)
            {
                probe.FaceBuilds++;
            }

            // </not-exported>
            try
            {
                // Tried only to name the faces a refusal is of (Warned.Trying): what Kerf warns in it isn't the node's. A
                // fault in Kerf is no face it can't taper (KerfFaults).
                return !Warned.Trying(() =>
                {
                    var trial = Extrude([f], distance, manner.Of(new ModelExtrudeOptions { BothDirections = both, Taper = Angle.FromDegrees(lean) }));
                    // <not-exported>
                    trial = Values.KerfSeam.Planted("taper-face", trial);
                    // </not-exported>
                    return trial.IsSuccess || KerfFaults.Unbuilt(trial.Diagnostics, $"a face of the profile tapered alone by {F(lean)}°, to find which can't be");
                });
            }
            catch (System.Exception e) when (e is not System.OperationCanceledException and not System.OutOfMemoryException)
            {
                // A bug in Kerf ends the work, a fault in Swarf's own code goes on to the safety net: only Kerf's refusal is read below.
                KerfFaults.Sort(e, $"a face of the profile tapered alone by {F(lean)}°, to find which can't be");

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
            // Free-form curves are blamed only where they are there: a face of lines and arcs alone, which Kerf drafts, is
            // said plainly, with Kerf's words beneath.
            return cannot.All(f => f.Edges().All(e => e.GeometryKind is GeometryKind.Line or GeometryKind.Circle))
                ? new Refused("swarf.taper-not-built",
                    $"Kerf can't taper {named} leaning {(taper > 0 ? "in" : "out")}, however slightly: Kerf's draft of {(cannot.Count == 1 ? "its" : "their")} sides of lines and arcs fails.",
                    fault.KerfWords is null
                        ? "Extrude it straight, with a Taper of 0°."
                        : "Extrude it straight, with a Taper of 0°. Kerf's words below are from its taper of the whole profile, not of the face alone.") { Detail = fault.KerfWords }
                : new Refused("swarf.taper-not-built",
                    $"Kerf can't taper {named} leaning {(taper > 0 ? "in" : "out")}, however slightly: {(cannot.Count == 1 ? "its" : "their")} sides include free-form curves, which Kerf " +
                    "tapers by building each side out to its edge loop's offset copy, and for these the offset or the sides to it can't be made. (A font's letters are drawn " +
                    "with such curves, so text often can't be tapered.)",
                    "Extrude it straight, with a Taper of 0°; or taper a profile drawn in a sketch of lines and arcs, which Kerf drafts exactly.");
        }

        var tan = System.Math.Tan(System.Math.Abs(taper) * System.Math.PI / 180);
        var moved = side * tan;
        if (fault.Check == Check.Touching)
        {
            // Each way offered is one that was made, at this taper or, where that is too much that way, at a slighter one, said.
            var tries = new System.Collections.Generic.List<string>();
            foreach (var (way, holesWith, words) in fault.Ways)
            {
                foreach (var size in new[] { System.Math.Abs(taper), 5, 1 }.Where(x => x <= System.Math.Abs(taper)).Distinct())
                {
                    if (Warned.Trying(() => Judge(faces, distance, both, way * size, manner with { HolesWith = holesWith }, out _)) is not null)
                    {
                        continue;
                    }

                    var slighter = size < System.Math.Abs(taper);
                    var sign = $"a {(way > 0 ? "positive" : "negative")} Taper";
                    tries.Add(words.Contains("{0}", System.StringComparison.Ordinal)
                        ? words.Replace("{0}", slighter ? $"{sign}, such as {F(way * size)}°" : sign, System.StringComparison.Ordinal)
                        : slighter ? $"{words}, with a Taper such as {F(way * size)}°" : words);
                    break;
                }
            }

            var instead = string.Join("; or ", tries.Append(fault.Otherwise));
            return new Refused("swarf.taper-closes", $"A taper of {F(taper)}° {over} can't be made: {fault.Said}.", $"{char.ToUpperInvariant(instead[0])}{instead[1..]}.");
        }

        if (fault.Check == Check.KerfInexact)
        {
            return Inexact(fault, taper, over, faces.All(f => f.Edges().All(e => e.GeometryKind is GeometryKind.Line or GeometryKind.Circle)), both);
        }

        // A Distance offered is one that was made: what stops the taper at this one, or nothing.
        Fault? Stopped(double length) => Warned.Trying(() => Judge(faces, System.Math.Sign(distance) * length / (both ? 2 : 1), both, taper, manner, out _));

        // Where the figure a limit gives isn't made after all (the limit is of the first face to stop, or only just past the
        // figure), the longest of a few shorter that is; nothing where none is.
        double Shorter(double length)
        {
            foreach (var part in new[] { 0.995, 0.98, 0.95, 0.9, 0.8, 0.65, 0.5, 0.25 })
            {
                if (Down(length * part) is > 0 and var shorter && Stopped(shorter) is null)
                {
                    return shorter;
                }
            }

            return 0;
        }

        // How far along what stopped a shorter one is known to stop it, for the limit to be said there instead.
        Refused? Sooner(Fault other, double length) =>
            turn < 6 && (other.InPlane || other.Check is Check.KerfChangesShape or Check.KerfCornerUnmet && other.Bound * (both ? 2 : 1) < length)
                ? Worded(faces, distance, both, taper, manner, other, inLine, length / (both ? 2 : 1) * tan, turn + 1) : null;

        if (!fault.InPlane)
        {
            // The outline keeps its shape, or can't be offset: only the built solid judged, and there is nothing to search.
            // Where Kerf built a solid of the wrong volume with the shape kept, that is Kerf's fault at this length, not a
            // taper too large: another figure, even a larger one, may work (docs/kerf-requests.md, 32).
            if (fault is { Check: Check.WrongVolume, Lofted: true, FreeCorner: true })
            {
                // A free-form side (an ellipse's, a spline's, a font's curve) Kerf lofted to an offset copy, as it couldn't
                // rule it exactly (Kerf 0.10.0-offline.6 rules such sides where it can, its decisions 3208 to 3211, and lofts
                // only where it can't), and where one meets another side at a corner that loft is inexact: a valid solid,
                // slightly the wrong size, the more so the longer and steeper the taper (docs/kerf-requests.md, 31).
                return new Refused("swarf.taper-closes",
                    $"A taper of {F(taper)}° {over} can't be made: {fault.Said}. Kerf couldn't build this profile's free-form sides (a spline's, an ellipse's, a " +
                    "letter's curve) exactly, so it lofted them to an offset copy, and where such a side meets another at a corner the loft is inexact: a fault " +
                    "of Kerf's, recorded for it, growing with the taper and the length.",
                    "Round the corners where a curve meets another side (a fillet there), which removes the cause; or make the taper smaller or " +
                    "the extrusion shorter, which brings it nearer, Swarf checking each; or extrude it straight.");
            }

            if (fault is { Check: Check.WrongVolume, Lofted: true })
            {
                // With no corner a free-form side meets, Kerf's loft is still not always exact (a stretched smooth closed
                // spline slightly, a blob of a spline badly): said as it is, blaming no corner (docs/kerf-requests.md, 31).
                return new Refused("swarf.taper-closes",
                    $"A taper of {F(taper)}° {over} can't be made: {fault.Said}. Kerf couldn't build this profile's free-form sides (a spline's, an ellipse's, a " +
                    "letter's curve) exactly, so it lofted them to an offset copy, and its loft of this profile isn't exact here: a fault of Kerf's, recorded " +
                    "for it, growing with the taper and the length.",
                    "Make the taper smaller or the extrusion shorter, which brings it nearer, Swarf checking each; or extrude it straight.");
            }

            if (fault.Check == Check.KerfChangesShape)
            {
                // Kerf found how far along it changes shape; Swarf's rule in the plane didn't, so the figure is Kerf's.
                var most = Down(fault.Bound * (both ? 2 : 1));
                if (most > 0 && !through && Stopped(most) is { } other)
                {
                    if (Sooner(other, most) is { } first)
                    {
                        return first;
                    }

                    most = Shorter(most);
                }

                return new Refused("swarf.taper-closes",
                    $"A taper of {F(taper)}° {over} can't be made: {fault.Said} {Past(fault.Bound)} mm along{(both ? " each side" : "")} (as Kerf finds it, to a millionth), " +
                    "and past there its sides, carried straight on, would cross each other.",
                    most > 0 && !through ? $"Make the Distance at most {/*<*/Values.InWords.CutDown(/*>*/F(most)/*<*/)/*>*/} mm, or the taper smaller." : "Make the taper smaller or the extrusion shorter.");
            }

            if (fault.Check == Check.KerfCornerUnmet)
            {
                // Beside a curve that bends tightly at its end (a font's letters: a radius of a hundredth of a millimetre), the
                // sides part almost at once, a few microns along, so a shorter extrusion is offered only where it is a real
                // length, and "almost at once" is said only where they part within Soon; rounding the corner in the sketch
                // removes the cause, as rounding only what the taper opens does (Corners), offered where it builds.
                var parts = double.IsFinite(fault.Bound) ? fault.Bound : double.NaN;
                // The Distance advised is confirmed by building it, as every advised figure is: Kerf refuses at the first
                // corner it meets, and another (of another face, or further round) may part sooner, so each nearer parting
                // is taken in turn until one builds; a figure not confirmed is left out.
                var shortest = double.IsFinite(parts) && !through ? Down(parts * (both ? 2 : 1)) : 0;
                double? soonest = null;
                for (var n = 0; shortest > 0; n++)
                {
                    var tried = shortest;
                    var again = Warned.Trying(() => Judge(faces, System.Math.Sign(distance) * tried / (both ? 2 : 1), both, taper, manner, out _));
                    if (again is null)
                    {
                        break;
                    }

                    if (n < 8 && again is { Check: Check.KerfCornerUnmet } sooner && Down(sooner.Bound * (both ? 2 : 1)) is var next && next < shortest)
                    {
                        (shortest, soonest) = (next, sooner.Bound);
                    }
                    else
                    {
                        // Something other than a corner stops it there, or the corners go on being met: a shorter one that builds, if any.
                        shortest = Shorter(shortest);
                        break;
                    }
                }

                var rounds = !manner.Rounded && Warned.Trying(() => Judge(faces, distance, both, taper, manner with { Rounded = true }, out _)) is null;
                return new Refused("swarf.taper-corner-unmet",
                    $"A taper of {F(taper)}° {over} can't be made: at a sharp corner of {fault.Face ?? "the profile"} where a curve meets another side, the two sides part" +
                    (double.IsFinite(parts) ? $" {Checks.AtLeast(parts)} mm along{(both ? " each side" : "")}" : "") +
                    ": the taper opens the corner out, so each side is carried on past its end along its own curve (a line along itself, an arc round its circle, " +
                    "a free-form curve round the circle it bends by there), and these curve away from each other, so past there the taper has no sharp corner. " +
                    (parts <= Soon ? "Beside a side curved as tightly as this, a sharp corner parts almost at once. " : "") + "Kerf's words below give the corner's place.",
                    (shortest > 0 && !through
                        ? $"Make the Distance at most {/*<*/Values.InWords.CutDown(/*>*/F(shortest)/*<*/)/*>*/} mm{(soonest is { } other ? $" (another corner parts sooner, {Checks.AtLeast(other)} mm along{(both ? " each side" : "")})" : "")}, or the taper smaller; or "
                        : "Make the taper smaller; or ") +
                    "round that corner in the sketch (a fillet there), so no sharp corner meets the curve; or " +
                    (rounds ? "choose Rounded for the Corners (under More options), which rounds it as it opens; or " : "") +
                    "extrude it straight, with a Taper of 0°.");
            }

            if (fault is { Check: Check.NotBuilt, NotFollowed: true })
            {
                return new Refused("swarf.taper-not-built",
                    $"A taper of {F(taper)}° {over} can't be made: Kerf couldn't follow the profile's outline as the taper moves it (at a corner whose sides' " +
                    "crossing it couldn't work out, or a free-form side that comes to a stop). That is a fault of Kerf's, not a change in the taper's shape, so " +
                    "there is no size Swarf can say would build; Kerf's words below say where.",
                    "Try a slightly different taper or Distance, Swarf checking each; or extrude it straight, with a Taper of 0°.");
            }

            if (fault.Check == Check.WrongVolume)
            {
                return new Refused("swarf.taper-closes",
                    $"A taper of {F(taper)}° {over} can't be made: {fault.Said}. Kerf built this taper wrongly at this length, though the profile keeps its " +
                    "shape: a fault of Kerf's, recorded for it, not a taper too large.",
                    "Try another Distance or taper: a different one, longer or shorter, steeper or shallower, may build rightly; Swarf checks each.");
            }

            return new Refused("swarf.taper-closes", $"A taper of {F(taper)}° {over} can't be made: {fault.Said}.",
                "Make the taper smaller or the extrusion shorter; Swarf can't say by how much here.");
        }

        // How far each side can move with the outline keeping its shape: the plane alone, halving until the figures it
        // gives (a Distance to a hundredth, a taper to a hundredth of a degree) are settled, and never more than 40 times.
        var start = ShapeOf(faces);
        var (fits, fails) = (0.0, within ?? moved);
        double? kerfs = null;
        var fine = System.Math.Min(0.0002 * tan, side * 2e-6);
        // Loops that move towards each other meet when each has moved half the gap between them (holes in a face growing
        // as it shrinks; separate faces growing). Tried first, as two offsets settle it where that is what happens.
        if (Gap(faces, fails, taper, manner) is { } half && half < fails)
        {
            // Either side of it by more than touching's tolerance, which counts as meeting.
            var (below, above) = (half - 2 * Tolerance, half + 2 * Tolerance);
            if (Fails(above))
            {
                (fits, fails) = !Fails(below) ? (below, above) : (0.0, below);
            }
        }

        // Two outlines so near that Kerf can't measure between them are as good as met: the search passes that close by nature,
        // the maker's own figure hardly ever.
        Fault? At(double m, bool quick)
        {
            try
            {
                return Outline(faces, m, taper, manner, start, quick: quick);
            }
            catch (Refused undecided) when (!manner.Usual && undecided.Code == Checks.DistanceUndecided)
            {
                return Closes("two of the profile's outlines meet");
            }
        }

        // Where the outline can't be offset to tell, Kerf's own taper of each face says how far it goes, asked once. Where that says
        // nothing either, it counts as failing for the usual manner, whose offsets fail most where an outline closes.
        bool Fails(double m) => At(m, quick: true) switch
        {
            null => false,
            { Uncertain: false, Check: not Check.CantOffset } => true,
            _ => (kerfs ??= KerfsLimit(faces, distance, taper, manner)) is var most && double.IsNaN(most) ? manner.Usual : m >= (most - Tolerance) * tan, // its figure is to a millionth (Past)
        };
        for (var n = 0; n < 40 && fails - fits > fine; n++)
        {
            var mid = (fits + fails) / 2;
            (fits, fails) = Fails(mid) ? (fits, mid) : (mid, fails);
        }

        // What happens is what happens where the search found it, just past the limit, not the far end's state: a profile
        // whose rounds vanish first and which closes later says the rounds.
        // A hair past it, clear of the touching itself (where Kerf's offset is degenerate), well before anything later.
        var past = fails + System.Math.Max(1e-4, fails * 1e-3);
        var outline = Certain(At(past, quick: false)) ?? Certain(At(fails, quick: false)) ?? (fault.Uncertain ? null : fault) ?? ChangesShape("the profile's outline changes shape");

        // What an offset that wasn't made looks to be is said only where the outline just before shows it: a loop all but gone, or
        // two all but touching.
        Fault? Certain(Fault? found)
        {
            if (found is null or { Check: Check.CantOffset } || !found.Uncertain)
            {
                return found is { Check: not Check.CantOffset } ? found : null;
            }

            var before = Loops(faces).Select(l => (l.Region.Area, Loop: MovedLoop(l, manner.Grows(l.Hole, fits * 0.999, taper), manner, out _, out _))).ToList();
            var gone = before.Any(l => l.Loop is { } region && region.Sum(f => f.Area) < 0.02 * l.Area);
            var meet = Enumerable.Range(0, before.Count).Any(m => Enumerable.Range(m + 1, before.Count - m - 1).Any(n =>
                before[m].Loop is [var a] && before[n].Loop is [var b] && Near(Boxes.Of(a).Box, Boxes.Of(b).Box) &&
                Checks.Proof(Checks.Hinted(Warned.Kept(a.OuterWire()).Value, Warned.Kept(b.OuterWire()).Value)) is { } apart && apart.Found < 0.02 * fits + Tolerance));
            return found.Check == Check.Closes && (gone || meet) ? found : null;
        }

        // Where an edge shrinks to nothing or a gap closes: the shortest edge just before that was longer half-way there. Kerf joins two sides
        // at a slight corner by a line a thousandth as long as they have moved, which grows, and is nothing of the profile's.
        System.Collections.Generic.IReadOnlyList<Edge> EdgesAt(double moved)
        {
            if (!manner.Usual)
            {
                Moved(faces, moved, taper, manner, quick: true, out _, out var loops);
                return [.. loops.SelectMany(l => l.Edges())];
            }

            return Asked(Offset(faces, taper > 0 ? -moved : moved, new ModelOffsetOptions { Join = JoinKind.Intersection })).TryGetValue(out var offset) ? [.. offset.Edges()] : [];
        }

        var place = "";
        if (outline is { Check: Check.ChangesShape, Uncertain: false } && fits > 0 && EdgesAt(fits) is { Count: > 0 } before && EdgesAt(fits / 2) is { Count: > 0 } halfway &&
            before.OrderBy(e => e.Length).Take(12).Where(e => halfway.MinBy(h => (h.Center() - e.Center()).Magnitude).Length > e.Length).Select(e => e.Center()).Take(1).ToList() is [var shrinking])
        {
            place = $" near ({F(shrinking.X)}, {F(shrinking.Y)}, {F(shrinking.Z)}) mm,";
        }

        // The advised figures, rounded down, each confirmed by one build; one not confirmed is left out.
        var advice = new System.Collections.Generic.List<string>();
        var mostTaper = Down(System.Math.Atan(fits / side) * 180 / System.Math.PI);
        // Through is confirmed at the length it would be built, as the build has its own rule for the extra past the face.
        var length = through ? ThroughLength(faces, side, System.Math.Sign(taper) * mostTaper, manner) : side;
        // Each figure is tried and the trial thrown away: what Kerf warns in it isn't the node's (Warned.Trying).
        if (mostTaper > 0 && Warned.Trying(() => Judge(faces, System.Math.Sign(distance) * length, both, System.Math.Sign(taper) * mostTaper, manner, out _)) is null)
        {
            advice.Add($"the taper at most {F(System.Math.Sign(taper) * mostTaper)}°");
        }

        var mostDistance = Down((both ? 2 : 1) * fits / tan);
        if (!through && mostDistance > 0)
        {
            if (Stopped(mostDistance) is { } other)
            {
                // Stopped sooner than the plane told: said there.
                if (Sooner(other, mostDistance) is { } first)
                {
                    return first;
                }

                mostDistance = Shorter(mostDistance);
            }

            if (mostDistance > 0)
            {
                advice.Add($"the Distance at most {/*<*/Values.InWords.CutDown(/*>*/F(mostDistance)/*<*/)/*>*/} mm");
            }
        }

        // Where it fails, at or past the true point (Reached): along the extrusion, and how far each side has moved there.
        var along = Reached(fits / tan, fails / tan, d => Fails(d * tan));
        var reach = Reached(fits, fails, Fails);
        var limit = outline.Check == Check.ChangesShape
            ? " Swarf can't yet taper past where the profile changes shape: Kerf's draft carries each side straight on, and past there it " +
              "builds a solid that crosses itself."
            : "";
        return new Refused("swarf.taper-closes",
            $"A taper of {F(taper)}° {over} can't be made: {outline.Said}{place} {F(along)} mm along{(both ? " each side" : "")}, where each side has moved " +
            $"{F(reach)} mm.{limit}",
            advice.Count == 0 ? "Make the taper smaller or the extrusion shorter." : $"Make {string.Join(", or ", advice)}.");
    }

    /// <summary>
    /// How far along Kerf's own taper goes, each face tapered in a call of its own, as Kerf names only the first of a profile's to
    /// stop: endless where it builds them all; not a number where Kerf refuses one and gives no figure.
    /// </summary>
    private static double KerfsLimit(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, double taper, Manner manner)
    {
        var (least, unsaid) = (double.PositiveInfinity, false);
        foreach (var face in faces)
        {
            // <not-exported>
            if (Probing.Value is { } probe)
            {
                probe.FaceBuilds++;
            }

            // </not-exported>
            try
            {
                Warned.Trying(() =>
                {
                    var trial = Extrude([face], distance, manner.Of(new ModelExtrudeOptions { Taper = Angle.FromDegrees(taper), MaxTaperDeviation = TaperLimit }));
                    var said = trial.Diagnostics.Where(d => d.Code == ModelingDiagnostics.TaperChangesShape || d.Code == ModelingDiagnostics.TaperCornerGap)
                        .Select(d => d.TryGetValue(global::Kerf.DiagnosticValue.Bound, out var bound) ? bound : 0).Where(b => b > Tolerance).ToList();
                    least = System.Math.Min(least, said.Count > 0 ? said.Min() : double.PositiveInfinity);
                    unsaid |= said.Count == 0 && !trial.IsSuccess && KerfFaults.Unbuilt(trial.Diagnostics, Tried(distance, both: false, taper)) is false;
                    return true;
                });
            }
            catch (System.Exception e) when (e is not System.OperationCanceledException and not System.OutOfMemoryException)
            {
                // A bug in Kerf ends the work, a fault in Swarf's own code goes on to the safety net: only Kerf's refusal is read below.
                KerfFaults.Sort(e, Tried(distance, both: false, taper));

                unsaid = true;
            }
        }

        return double.IsInfinity(least) && unsaid ? double.NaN : least;
    }

    // The refusal of a taper whose loft Kerf measured and refused (Kerf 0.10.0's modeling.taper-inexact): Kerf's figures,
    // which are true (its decision 3207), in Swarf's words. Where they are one loft's, not the whole solid's (a hole
    // reaching through the outer wall, or the whole not made), they are said as that loft's, never as the profile's. A
    // smaller taper isn't offered: how far a loft strays isn't the taper's doing (Kerf's D is as far off at 0.001° as at 1°).
    // The same from Kerf's figures alone, for the tests of its words where no profile Swarf draws reaches them now (a loft
    // of lines and arcs, which Kerf 0.10.0-offline.6 rules exactly).
    internal static Refused Inexact(double taper, string over, bool drafted, bool both, double volume, double expected, double? largest, double? mean,
                                    int faces = 1, int holes = 0, int? wire = null, string? face = null) =>
        Inexact(new Fault(Check.KerfInexact, "Kerf's loft isn't near enough the taper")
        {
            Lofted = true, Volume = volume, Expected = expected, Largest = largest, Mean = mean, Faces = faces, Holes = holes, Wire = wire, Face = face,
        }, taper, over, drafted, both);

    private static Refused Inexact(Fault fault, double taper, string over, bool drafted, bool both)
    {
        // Kerf tapers each face of a profile apart, and refuses at the first it can't, so with several faces its figures
        // are that face's alone; and it numbers a face's holes, so a number is said only where the profile is one face.
        var face = fault.Face ?? "one of its faces";
        var whose = fault is { Faces: 1, Holes: 0 } ? "its loft"
            : fault.Faces > 1 ? fault.Wire is not { } h ? $"the loft of {face}" : h == 0 ? $"the loft of the outer outline of {face}"
                : fault.Holes == 1 ? $"the loft of the hole of {face}" : $"the loft of hole {h} of {face}"
            : fault.Wire is not { } w ? "the loft of one of its outlines"
            : w == 0 ? "the loft of its outer outline"
            : fault.Holes == 1 ? "the loft of its hole" : $"the loft of its hole {w}";
        // Kerf refuses only a loft at Swarf's limit: it drafts or rules the sides where it can (Kerf 0.10.0-offline.6, its
        // decisions 3208 to 3211), within a ten-thousandth of the limit, and lofts only where it can't.
        var how = drafted
            ? "Kerf couldn't draft or rule this profile's sides exactly, so it lofted them to its outline offset at the far end"
            : "Kerf couldn't build this profile's free-form sides (a spline's, an ellipse's, a letter's curves) exactly, so it lofted them to its outline offset at the far end";
        var why = fault.Largest is not { } largest
            ? $"Kerf couldn't measure {whose} against the taper's sides, so can't be sure it is right"
            : largest > TaperLimit
                ? $"{whose} strays from the taper's sides as far as {MillimetresAtMost(largest)}{(fault.Mean is { } mean ? $" ({Millimetres(mean)} on average)" : "")} where Kerf sampled it (it may stray further between the samples), " +
                  $"more than the {Millimetres(TaperLimit)} Swarf accepts"
                : $"{whose} holds a volume further from its taper's than Kerf accepts, though its sides stray from the taper's only as far as {MillimetresAtMost(largest)} where Kerf sampled them (they may stray further between the samples)";
        var (holds, wanted) = Volumes(fault.Volume, fault.Expected);
        var error = fault.Expected == 0 ? "" : $" ({Percent((fault.Volume - fault.Expected) / System.Math.Abs(fault.Expected))} the taper's)";
        // Symmetric, Kerf tapers each side of the profile apart, so its figures are one side's.
        var side = both ? " on one side of the profile" : "";
        var figures = fault.Wire is not null
            ? $"That loft{side} holds {holds} mm³, where its taper holds {wanted} mm³{error}: the figures are the loft's alone, not the profile's."
            : fault.Faces > 1
                ? $"That face's tapered solid{side} holds {holds} mm³, where its taper holds {wanted} mm³{error}: the figures are that face's alone, not the profile's."
                : both
                    ? $"The solid Kerf built{side} holds {holds} mm³, where the taper there holds {wanted} mm³{error}: the figures are that side's alone."
                    : $"The solid Kerf built holds {holds} mm³, where the taper holds {wanted} mm³{error}.";
        return new Refused("swarf.taper-closes",
            $"A taper of {F(taper)}° {over} can't be made near enough: {how}, and {why}. {figures}",
            drafted
                ? "Extrude it straight, with a Taper of 0°, which is exact."
                : "Draw the profile with lines and arcs, whose sides Kerf drafts exactly; or extrude it straight, with a Taper of 0°, which is exact.");
    }

    /// <summary>
    /// A distance a maker reads, in millimetres, to three significant figures, written out in full (0.0000224 mm, never
    /// 2.24E-05): how far a loft strays is said so.
    /// </summary>
    public static string Millimetres(double x)
    {
        if (x <= 0 || !double.IsFinite(x))
        {
            return /*<*/Values.InWords.Fixed(/*>*/"0 mm"/*<*/)/*>*/;
        }

        var places = System.Math.Clamp(2 - (int)System.Math.Floor(System.Math.Log10(x)), 0, 15);
        return /*<*/Values.InWords.Figure(x, /*>*/System.Math.Round(x, places).ToString("0." + new string('#', System.Math.Max(1, places)), System.Globalization.CultureInfo.InvariantCulture)/*<*/, places)/*>*/ + " mm";
    }

    /// <summary>
    /// A furthest Kerf measured, as <see cref="Millimetres"/> says a distance but rounded up (<see cref="Checks.Rounded"/>),
    /// so it is never said nearer than Kerf found it: a loft found 0.0001234 mm off is "0.000124 mm". Kerf's figure is
    /// itself only the furthest of the points it sampled, so the words beside it say so, never "up to".
    /// </summary>
    public static string MillimetresAtMost(double x)
    {
        if (x <= 0 || !double.IsFinite(x))
        {
            return Millimetres(x);
        }

        var places = System.Math.Clamp(2 - (int)System.Math.Floor(System.Math.Log10(x)), 0, 15);
        return /*<*/Values.InWords.Figure(x, /*>*/Checks.Rounded(x, places, up: true).ToString("0." + new string('#', System.Math.Max(1, places)), System.Globalization.CultureInfo.InvariantCulture)/*<*/, places, up: true)/*>*/ + " mm";
    }

    /// <summary>A relative error as a maker reads it: "0.0462% more than", "1.04% less than", to three significant figures.</summary>
    public static string Percent(double error)
    {
        var size = System.Math.Abs(error) * 100;
        var places = size <= 0 ? 0 : System.Math.Clamp(2 - (int)System.Math.Floor(System.Math.Log10(size)), 0, 15);
        var said = System.Math.Round(size, places).ToString("0." + new string('#', System.Math.Max(1, places)), System.Globalization.CultureInfo.InvariantCulture);
        return $"{said}% {(error >= 0 ? "more" : "less")} than";
    }

    // Half the least gap between loops the taper moves towards each other, within reach of the lean (boxes first); null
    // where none do.
    private static double? Gap(System.Collections.Generic.IReadOnlyList<Face> faces, double moved, double taper, Manner manner)
    {
        var loops = new System.Collections.Generic.List<(Wire Wire, int Face, bool Hole, BoundingBox Box)>();
        for (var k = 0; k < faces.Count; k++)
        {
            loops.Add((Warned.Kept(faces[k].OuterWire()).Value, k, false, Boxes.Of(Warned.Kept(faces[k].OuterWire()).Value).Box));
            loops.AddRange(faces[k].InnerWires().Select(w => (w, k, true, Boxes.Of(w).Box)));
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
                // With the holes going with the outside, only two of a kind draw together, and only growing.
                var towards = manner.HolesWith ? taper < 0 && (a.Face == b.Face ? a.Hole && b.Hole : !a.Hole && !b.Hole)
                    : taper > 0
                    ? a.Face == b.Face ? a.Hole || b.Hole : a.Hole != b.Hole
                    : a.Face != b.Face && !(a.Hole && b.Hole);
                if (!towards || a.Box.Minimum.X > b.Box.Maximum.X + reach || b.Box.Minimum.X > a.Box.Maximum.X + reach || a.Box.Minimum.Y > b.Box.Maximum.Y + reach ||
                    b.Box.Minimum.Y > a.Box.Maximum.Y + reach || a.Box.Minimum.Z > b.Box.Maximum.Z + reach || b.Box.Minimum.Z > a.Box.Maximum.Z + reach)
                {
                    continue;
                }

                // A hint the offsets then confirm, so what Kerf couldn't prove is no warning of the node's: where it is
                // unproved, the least it may be, as loops nearer than the figure found would meet sooner.
                var half = (Checks.Proof(Checks.Hinted(a.Wire, b.Wire)) is { } apart
                    ? apart.Proved ? apart.Found : apart.Least
                    : a.Wire.DistanceTo(b.Wire)) / 2;
                least = least is { } l ? System.Math.Min(l, half) : half;
            }
        }

        return least;
    }

    /// <summary>The faces extruded by a distance (each way where <paramref name="both"/>), tapered, as the judge accepts it.</summary>
    public static Part Tapered(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper, double? inLine = null,
                               bool rounded = false, bool holesWith = false)
    {
        // A taper whose volume couldn't be checked is kept as the node warns of it, for the exported code's caller.
        var part = Tapered(faces, distance, both, taper, out var doubt, inLine, rounded, holesWith);
        if (doubt is not null)
        {
            Warned.Add("swarf.taper-unchecked", doubt);
        }

        return part;
    }

    /// <summary>The same, giving the warning of a taper whose volume couldn't be checked closely enough, if any.</summary>
    public static Part Tapered(System.Collections.Generic.IReadOnlyList<Face> faces, double distance, bool both, double taper, out string? warning, double? inLine = null,
                               bool rounded = false, bool holesWith = false)
    {
        warning = null;
        OneWay(faces, "taper the extrusion");
        if (taper == 0)
        {
            return Warned.Kept(Extrude(faces, distance, new ModelExtrudeOptions { BothDirections = both })).Value;
        }

        // A choice that changes nothing here is as if it weren't made, so the taper is the one it always was.
        var manner = new Manner(rounded, holesWith && faces.Any(f => f.InnerWires().Count > 0));
        Begin();
        try
        {
            if (Judge(faces, distance, both, taper, manner, out var made, out warning) is { } fault)
            {
                // The refusal's words and advice are worked out by trying (Warned.Trying): what Kerf warns of there isn't the
                // node's, nor a doubt of the judgement, which was made above. A fault in Kerf in a trial ends the search
                // (KerfFaults): the taper asked's own failure, as the judgement found it, then the notice and the fault.
                Refused refusal;
                try
                {
                    refusal = Warned.Trying(() => Refusal(faces, distance, both, taper, manner, fault, inLine));
                }
                catch (KerfFaulted later) when (!later.Asked)
                {
                    throw later.After(Unsure(new Refused("swarf.taper-closes", $"A taper of {F(taper)}° {Over(distance, both, inLine)} can't be made: {fault.Said}.")
                    {
                        Detail = fault.KerfWords,
                    }));
                }

                throw Unsure(refusal);
            }

            // Accepted by a judgement an offset Kerf warned of left in doubt: given, and said to be unchecked.
            if (s_unsure)
            {
                warning = warning is null ? UnsureSaid : warning + " " + UnsureSaid;
            }

            return made;
        }
        finally
        {
            s_judging--;
        }
    }

    // The outermost of Tapered and Through begins the judgement's doubt afresh; one within it (Through's taper) keeps it.
    private static void Begin()
    {
        if (s_judging++ == 0)
        {
            s_unsure = false;
        }
    }

    /// <summary>
    /// A chamfer of two lengths (or a length and an angle), as the node makes it: where Kerf can't, it is said by the
    /// figure that doesn't fit, with the most that fits found by trying, to a hundredth, so the figure typed works: the
    /// second length (or the angle that makes it), the Length, or both. Where even slivers don't fit, Kerf's own failure.
    /// </summary>
    public static Result<Part> Chamfered(Part solid, System.Collections.Generic.IReadOnlyList<Edge> edges, Face face, double length, double second, double? angle)
    {
        var made = angle is { } a ? Chamfer(solid, edges, length, Angle.FromDegrees(a), face) : Chamfer(solid, edges, length, second, face);
        // <not-exported>
        made = Values.KerfSeam.Planted("chamfer", made);
        // </not-exported>
        if (made.TryGetValue(out _))
        {
            return made;
        }

        // A fault in Kerf (engine.fault, a bug in Kerf) is never judged as a figure that doesn't fit (C10): the chamfer asked
        // meeting one is Kerf's failure as it is, said as a bug. A trial meeting one ends the search, and the chamfer asked's
        // own failure is given, then a notice of the trial, then the fault, as Kerf composes its own (its decision 12304).
        if (KerfFaults.Holds(made.Diagnostics))
        {
            return made;
        }

        try
        {
            return Advised(made, solid, edges, face, length, second, angle);
        }
        catch (KerfFaulted trial) when (!trial.Asked)
        {
            return Result<Part>.Failure([.. trial.Composed(made.Diagnostics)]);
        }
    }

    // Why a chamfer's trial was built, as a notice of a fault met in one says it.
    private const string MostThatFits = ", to find the most that fits";

    // The figures that fit, where the chamfer asked doesn't: by the figure that doesn't fit, or Kerf's own failure.
    private static Result<Part> Advised(Result<Part> made, Part solid, System.Collections.Generic.IReadOnlyList<Edge> edges, Face face, double length, double second, double? angle)
    {
        // Each figure is tried, and what is built thrown away (Warned.Trying): what Kerf warns in a trial isn't the node's, and
        // each figure advised is one a trial built.
        bool Works(double l, double s) => Warned.Trying(() =>
        {
            var trial = angle is { } g ? Chamfer(solid, edges, l, Angle.FromDegrees(g), face) : Chamfer(solid, edges, l, s, face);
            // <not-exported>
            trial = Values.KerfSeam.Planted("chamfer", trial);
            // </not-exported>
            return trial.IsSuccess || KerfFaults.Unbuilt(trial.Diagnostics, (angle is { } at ? $"a chamfer of {F(l)} mm at {F(at)}°" : $"a chamfer of {F(l)} and {F(s)} mm") + MostThatFits);
        });
        bool Pair(double l, double s) => Warned.Trying(() =>
        {
            var trial = Chamfer(solid, edges, l, s, face);
            // <not-exported>
            trial = Values.KerfSeam.Planted("chamfer", trial);
            // </not-exported>
            return trial.IsSuccess || KerfFaults.Unbuilt(trial.Diagnostics, $"a chamfer of {F(l)} and {F(s)} mm{MostThatFits}");
        });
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
                while (most > 0 && !Warned.Trying(() =>
                       {
                           var trial = Chamfer(solid, edges, length, Angle.FromDegrees(most), face);
                           // <not-exported>
                           trial = Values.KerfSeam.Planted("chamfer", trial);
                           // </not-exported>
                           return trial.IsSuccess || KerfFaults.Unbuilt(trial.Diagnostics, $"a chamfer of {F(length)} mm at {F(most)}°{MostThatFits}");
                       }))
                {
                    most -= 0.01;
                }

                throw new Refused(ModelingDiagnostics.ChamferFailed.Value,
                    $"The Angle, {F(given)}°, makes the bevel cut back further along the other face than fits: with a Length of " +
                    $"{F(length)} mm, the most angle that fits is {F(most)}°.",
                    $"Make the Angle at most {F(most)}°, or the Length smaller.");
            }

            throw new Refused(ModelingDiagnostics.ChamferFailed.Value,
                $"The Second length, {F(second)} mm, is too long for the other face beside the edges: with a Length of {F(length)} mm, the most that fits is {/*<*/Values.InWords.CutDown(/*>*/F(fits)/*<*/)/*>*/} mm.",
                $"Make the Second length at most {/*<*/Values.InWords.CutDown(/*>*/F(fits)/*<*/)/*>*/} mm, or the Length smaller.");
        }

        if (angle is not null || Pair(sliver, second))
        {
            // The Length is too long (with the second figure as given, or the angle's).
            var longest = Most(l => Works(l, second), sliver, length);
            throw new Refused(ModelingDiagnostics.ChamferFailed.Value,
                $"The Length, {F(length)} mm, is too long for the first face beside the edges: with the {(angle is null ? $"Second length of {F(second)} mm" : $"Angle of {F(angle.Value)}°")}, " +
                $"the most that fits is {/*<*/Values.InWords.CutDown(/*>*/F(longest)/*<*/)/*>*/} mm.",
                $"Make the Length at most {/*<*/Values.InWords.CutDown(/*>*/F(longest)/*<*/)/*>*/} mm.");
        }

        // Both too long: the longest Length alone, then the longest Second length with it.
        var l0 = Most(l => Pair(l, sliver), sliver, length);
        var s0 = Most(s => Pair(l0, s), sliver, second);
        throw new Refused(ModelingDiagnostics.ChamferFailed.Value,
            $"Both lengths are too long for the faces beside the edges: the Length, {F(length)} mm, and the Second length, {F(second)} mm.",
            $"Make the Length at most {/*<*/Values.InWords.CutDown(/*>*/F(l0)/*<*/)/*>*/} mm and the Second length at most {/*<*/Values.InWords.CutDown(/*>*/F(s0)/*<*/)/*>*/} mm.");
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
        : factor == 0 ? Refused.Throw<double>("swarf.scale-factor", "A factor of 0 would shrink it to nothing.", "Give a factor more than 0: 0.5 halves every size, 2 doubles it.")
        : Refused.Throw<double>("swarf.scale-factor", $"A factor of {F(factor)} is less than 0, which would turn it inside out through the point, mirrored.",
            $"To mirror it, use Mirror; to scale it, give a factor more than 0 ({F(-factor)}, say), then mirror it if you mean to.");
    // </exported>
}
