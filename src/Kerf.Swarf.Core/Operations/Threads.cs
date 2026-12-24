using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Threads as real geometry (phase 3, "a hole and a thread as one step each"): a threaded hole, and a thread cut into a
/// cylinder, of the ISO 68-1 basic profile, enlarged or reduced by an allowance so a printed thread fits. One piece of
/// code that the Hole and Thread nodes run and the C# export writes into the class it exports (C9), so the graph and the
/// code can't disagree: what the node refuses, the code throws, with the same code and words (<see cref="Refused"/>).
/// Between the markers only Kerf, System and LINQ are used, and every type is written as the exported file's usings
/// find it.
/// <para>
/// <b>The construction.</b> A thread is cut by one tool, a "screw": a pitch-tall profile (the thread form on one side,
/// a plain wall on the other) carried round a helix turn by turn. Each of its faces is a ruled surface between two
/// one-turn helices through the profile's corners, which is the true helicoid (a flank's generators are straight lines
/// in the axial plane, as the ruled surface's are), and the faces of each turn meet the next turn's on shared helices,
/// so the screw is sewn into one closed solid with no Boolean at all. The one Boolean is the cut into the part, where
/// the screw's long faces meet only the part's own faces near the hole's ends. (A spike, 22 November 2026: Kerf's
/// Sweep of the profile, or a ruled ridge, cut together with a tap-drill core, took 51 s for M10 × 40, the ridge and the
/// core meeting along a helix 30 turns long; this, 3 s.)
/// </para>
/// <para>
/// <b>Checked independently</b> (wrong must be loud: Kerf has twice given valid solids of the wrong volume): the screw's
/// volume against Pappus's for a helicoid, the profile's first moment about the axis times 2π a turn; and on the result,
/// the three diameters and the hand, by points the form puts on its surface (<see cref="SurfaceTolerance"/>).
/// </para>
/// </summary>
public static class Threads
{
    /// <summary>The source between the markers, for the export, as FeatureDepth's is.</summary>
    public static string ExportedCode() =>
        Export.ExportedSource.Nested("Kerf.Swarf.Core.Operations.Threads.cs", "Threads", "Swarf's threads (C9): their form, the tool that cuts them, and its checks.");

    // <exported>
    /// <summary>ISO 68-1: the basic minor diameter is the major less this many pitches (5H/4 each side, H = √3/2 · P).</summary>
    public const double MinorDepth = 1.0825317547305482;

    /// <summary>ISO 68-1: the basic pitch diameter is the major less this many pitches (3H/8 each side).</summary>
    public const double PitchDepth = 0.6495190528383290;

    /// <summary>How far from the result's surface a point the form puts on it may be, in millimetres: so each diameter is
    /// checked to a hundredth of a millimetre.</summary>
    public const double SurfaceTolerance = 0.005;

    /// <summary>How near the thread's root a plain bore below a blind thread comes, in millimetres on the radius: never on
    /// the root's own surface, where two faces would lie one on the other.</summary>
    public const double Hair = 0.005;

    /// <summary>The least wall round a thread, in millimetres, before it is warned of: as a counterbore's shoulder
    /// (C22), a millimetre is four or five layers of a print.</summary>
    public const double LeastWall = 1;

    /// <summary>The fewest turns a thread given a length may have: fewer hold a screw by almost nothing.</summary>
    public const int LeastTurns = 3;

    /// <summary>What a thread warns of: its code, its words and what to try, as the node says them.</summary>
    public sealed record Finding(string Code, string Said, string Try);

    // A figure as a maker reads it: up to four places, no trailing zeros, never "-0".
    private static string F(double x)
    {
        var r = System.Math.Round(x, 4);
        return /*<*/Values.InWords.Figure(x, /*>*/(r == 0 ? 0 : r).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 4)/*>*/;
    }

    /// <summary>The basic minor diameter of a thread (ISO 68-1).</summary>
    public static double MinorOf(double major, double pitch) => major - MinorDepth * pitch;

    /// <summary>The basic pitch diameter of a thread (ISO 68-1).</summary>
    public static double PitchDiameterOf(double major, double pitch) => major - PitchDepth * pitch;

    /// <summary>
    /// The thread form's side in the axial plane, one pitch tall and centred on a crest of the external thread: the
    /// basic profile of ISO 68-1, with flats of P/8 at the major radius and P/4 at the minor, and flanks at 30° to the
    /// radial. The same shape bounds an internal thread (the screw that cuts it) and an external one (the screw's
    /// groove), at its own radii. Pairs of (radius, height), from the bottom up.
    /// </summary>
    public static (double R, double Z)[] Side(double majorRadius, double minorRadius, double pitch) =>
    [
        (minorRadius, -pitch / 2), (minorRadius, -3 * pitch / 8), (majorRadius, -pitch / 16),
        (majorRadius, pitch / 16), (minorRadius, 3 * pitch / 8), (minorRadius, pitch / 2),
    ];

    /// <summary>The profile's first moment about the axis, ∫ r dA, by Green's theorem: times 2π, the volume of a turn
    /// (Pappus, for a helicoid as for a ring, since the turn's rise moves the profile only within its own plane).</summary>
    public static double FirstMoment(System.Collections.Generic.IReadOnlyList<(double R, double Z)> polygon)
    {
        var moment = 0.0;
        for (var k = 0; k < polygon.Count; k++)
        {
            var (r1, z1) = polygon[k];
            var (r2, z2) = polygon[(k + 1) % polygon.Count];
            moment += (r1 + r2) * (r1 * z2 - r2 * z1) / 6;
        }

        return System.Math.Abs(moment);
    }

    /// <summary>
    /// The screw: <paramref name="turns"/> turns of the profile (the thread form's side and a plain wall at
    /// <paramref name="wall"/>, inside it or outside), about the Z axis, its lowest point at <paramref name="bottom"/>
    /// (on the X axis's side, where its first turn starts). Each face is ruled between two one-turn helices; the turns
    /// share their helices and are sewn into one solid. Its volume is checked against Pappus's, and anything else refused.
    /// </summary>
    public static Part Screw(double majorRadius, double minorRadius, double pitch, double wall, int turns, double bottom, bool leftHanded)
    {
        var side = Side(majorRadius, minorRadius, pitch);
        var profile = new System.Collections.Generic.List<(double R, double Z)> { (wall, -pitch / 2) };
        profile.AddRange(side);
        profile.Add((wall, pitch / 2));
        var centre = bottom + pitch / 2;
        Edge Turn(double r, double z) => new Helix(pitch, pitch, r, new Point3D(0, 0, z), coneAngle: Angle.FromDegrees(0), leftHanded: leftHanded).Edge;
        Part made;
        try
        {
            var faces = new System.Collections.Generic.List<Face>();
            for (var t = 0; t < turns; t++)
            {
                var z = centre + t * pitch;
                var helices = side.Select(p => Turn(p.R, z + p.Z)).ToList();
                for (var k = 0; k + 1 < helices.Count; k++)
                {
                    faces.Add((Face)Warned.Kept(global::Kerf.Construction.Sweeps.Ruled(helices[k], helices[k + 1])).Value.Shape);
                }

                var low = Turn(wall, z - pitch / 2);
                var high = Turn(wall, z + pitch / 2);
                faces.Add((Face)Warned.Kept(global::Kerf.Construction.Sweeps.Ruled(low, high)).Value.Shape);
                if (t == 0)
                {
                    faces.Add((Face)Warned.Kept(global::Kerf.Construction.Sweeps.Ruled(low, helices[0])).Value.Shape);
                }

                if (t == turns - 1)
                {
                    faces.Add((Face)Warned.Kept(global::Kerf.Construction.Sweeps.Ruled(helices[^1], high)).Value.Shape);
                }
            }

            var end = Warned.Kept(global::Kerf.Construction.ShapeFactory.FromWire(Warned.Kept(global::Kerf.Construction.ShapeFactory.Polygon([.. profile.Select(p => new Point3D(p.R, 0, centre + p.Z))], closed: true)).Value, planarOnly: true, fix: true)).Value;
            faces.Add(end);
            faces.Add(end.Moved(Placement.Translation(new Vector3D(0, 0, turns * pitch))));
            made = new Part(Warned.Kept(global::Kerf.Healing.HealingOperations.MakeSolid((Shell)Warned.Kept(global::Kerf.Healing.HealingOperations.Sew(faces.Select(f => (Shape)f), new global::Kerf.Healing.SewOptions { Tolerance = 1e-6 })).Value.Shape)).Value.Shape);
        }
        catch (System.Exception e) when (KerfFaults.Catches(e, asWas: false))
        {
            // A bug in Kerf (an argument out of range among them) is never the thread's size (KerfFaults). A fault in Swarf's own code, or one whose fault can't be told, isn't caught (KerfFaults.Catches): it goes on to the safety net.
            KerfFaults.Sort(e, $"the thread's shape, {F(2 * majorRadius)} mm across, pitch {F(pitch)} mm, {turns} turns", asked: true);

            throw new Refused("swarf.thread-wrong", $"Kerf couldn't build the thread's shape ({F(2 * majorRadius)} mm across, pitch {F(pitch)} mm, {turns} turns).",
                "Try another Allowance or length; if it persists, the thread can't be made at this size.") { Detail = e.Message };
        }

        var expected = FirstMoment(profile) * 2 * System.Math.PI * turns;
        var volume = made.Volume;
        if (!((Shape)made.Shape).IsValid || System.Math.Abs(volume - expected) > 1e-6 * expected)
        {
            throw new Refused("swarf.thread-wrong",
                $"Kerf built the thread's shape wrongly: its volume is {F(volume)} mm³, and a thread {F(2 * majorRadius)} mm across of pitch {F(pitch)} mm and " +
                $"{turns} turns has {F(expected)} mm³.",
                "Try another Allowance or length; if it persists, the thread can't be made at this size.");
        }

        return made;
    }

    /// <summary>How many whole turns a screw has to reach from <paramref name="bottom"/> to at least <paramref name="top"/>:
    /// its height is a pitch more than its turns, since its first and last turns are part-turns of the profile.</summary>
    public static int TurnsReaching(double bottom, double top, double pitch) => System.Math.Max(1, (int)System.Math.Ceiling((top - bottom) / pitch - 1 - 1e-9));

    /// <summary>
    /// Why a thread can't be made, in the node's words, or null: a pitch or a diameter that leaves no thread, an
    /// allowance that takes the whole thread away. <paramref name="inside"/> for a threaded hole.
    /// </summary>
    public static Refused? Problem(string size, double major, double pitch, double allowance, bool inside)
    {
        var minor = MinorOf(major, pitch);
        if (!(major > 0) || !(pitch > 0) || minor <= 0)
        {
            return new Refused("swarf.thread-size", $"{char.ToUpperInvariant(size[0])}{size[1..]}'s pitch, {F(pitch)} mm, is too coarse for its major diameter, {F(major)} mm: the thread's minor " +
                                                    $"diameter would be {F(minor)} mm, and leave no core.",
                /*<*/Values.InWords.Fixed(/*>*/"Mend the thread's figures (a pitch is a small part of the diameter: M5's is 0.8 mm), or choose another Thread."/*<*/)/*>*/);
        }

        if (allowance < 0)
        {
            return new Refused("swarf.thread-allowance", $"The Allowance can't be less than nothing: it is {F(allowance)} mm.",
                /*<*/Values.InWords.Fixed(/*>*/"Give an Allowance of 0 (the standard's own size) or more: 0.2 mm suits most printers."/*<*/)/*>*/);
        }

        var depth = major - minor;
        if (allowance >= depth)
        {
            return new Refused("swarf.thread-allowance",
                $"An Allowance of {F(allowance)} mm takes {size}'s whole thread away: the thread is {F(depth / 2)} mm deep, so its major and minor diameters " +
                $"differ by {F(depth)} mm, and an allowance that large leaves a screw nothing to bite on.",
                Fits(depth));
        }

        if (!inside && minor - allowance <= 0)
        {
            return new Refused("swarf.thread-allowance", $"An Allowance of {F(allowance)} mm leaves {size}'s thread no core.", "Make the Allowance smaller.");
        }

        return null;
    }

    // What Allowance to give a thread whose major and minor diameters differ by `depth`: less than that is cut (the sweep
    // of the table built every allowance up to 95% of it), and half of it or less is cut without the warning that too
    // little engages; 0.2 mm, which suits most printers, is offered only where it is so.
    private static string Fits(double depth) =>
        depth / 2 >= 0.2
            ? /*<*/Values.InWords.Fixed(/*>*/$"Make the Allowance less than {/*<*/Values.InWords.CutDown(/*>*/F(depth)/*<*/)/*>*/} mm; 0.2 mm, which suits most printers, fits this thread."/*<*/)/*>*/
            : depth / 2 >= 0.01
            ? $"Make the Allowance less than {/*<*/Values.InWords.CutDown(/*>*/F(depth)/*<*/)/*>*/} mm, and {/*<*/Values.InWords.CutDown(/*>*/F(System.Math.Floor(depth / 2 * 100) / 100)/*<*/)/*>*/} mm or less for a thread that holds: a pitch this " +
              /*<*/Values.InWords.Fixed(/*>*/"fine leaves little to engage, so 0.2 mm is too much here, and a heat-set insert or a coarser thread holds better."/*<*/)/*>*/
            // A thread a few hundredths deep takes no allowance a printer needs, and a hundredth less is nothing a maker can use.
            : $"A pitch this fine makes a thread only {F(depth / 2)} mm deep, too shallow to take any allowance a printer needs: use a coarser pitch " +
              /*<*/Values.InWords.Fixed(/*>*/"(an M3's is 0.5 mm), or an Allowance of 0 for a resin print or a part to be machined."/*<*/)/*>*/;

    /// <summary>The warning of an allowance that leaves less than half the thread's depth to engage, or null.</summary>
    public static Finding? Shallow(string size, double major, double pitch, double allowance)
    {
        var depth = major - MinorOf(major, pitch);
        return allowance > depth / 2
            ? new Finding("swarf.thread-shallow",
                $"An Allowance of {F(allowance)} mm leaves less than half of {size}'s thread to engage: the thread's major and minor diameters differ by {F(depth)} mm.",
                depth / 2 >= 0.01
                    ? $"For a thread that holds, make the Allowance {/*<*/Values.InWords.CutDown(/*>*/F(System.Math.Floor(depth / 2 * 100) / 100)/*<*/)/*>*/} mm or less; for a small screw in a print, a heat-set insert holds better."
                    : "A pitch this fine is too shallow for any allowance a printer needs: use a coarser pitch, or an Allowance of 0.")
            : null;
    }

    // A point in a hole's own frame (Z out of the material), in the world.
    private static Point3D At(Frame3D frame, double r, double angle, double z) =>
        frame.Origin + frame.XDirection * (r * System.Math.Cos(angle)) + frame.YDirection * (r * System.Math.Sin(angle)) + frame.ZDirection * z;

    /// <summary>
    /// How deep the part is along a hole's axis from its start, first leaving it: probed down the axis in steps of a
    /// fraction of the pitch, then halved to a hundredth. A part that the axis runs out of and back into (a hollow) is
    /// measured to where it first leaves.
    /// </summary>
    public static double DepthAlong(Part target, Placement start, double pitch, double most)
    {
        var frame = start.Frame;
        var step = System.Math.Max(pitch / 4, 0.05);
        var inside = 0.0;
        for (var z = step; z <= most; z += step)
        {
            if (!Checks.Decided(q => target.IsInside(q), At(frame, 0, 0, -z)))
            {
                var outside = z;
                while (outside - inside > 0.005)
                {
                    var mid = (inside + outside) / 2;
                    if (Checks.Decided(q => target.IsInside(q), At(frame, 0, 0, -mid)))
                    {
                        inside = mid;
                    }
                    else
                    {
                        outside = mid;
                    }
                }

                return (inside + outside) / 2;
            }

            inside = z;
        }

        return most;
    }

    /// <summary>
    /// Where a hole's axis, below its start, enters and leaves the part on a flat face square to it, exactly (the face's own
    /// plane): each wall a through thread crosses has its entry and its exit (round 5 of the review: a hole through two
    /// walls had a mouth at the top alone, the faces between carrying the crest's slivers). Found down the axis as
    /// <see cref="DepthAlong"/> is, then held to the face found there; where the face isn't flat and square, nothing.
    /// </summary>
    public static System.Collections.Generic.List<(double Depth, bool Entering)> Crossings(Part target, Placement start, double pitch, double most)
    {
        var frame = start.Frame;
        var step = System.Math.Max(pitch / 4, 0.05);
        var found = new System.Collections.Generic.List<(double Depth, bool Entering)>();
        var was = true;
        var last = 0.0;
        for (var z = step; z <= most + step; z += step)
        {
            var now = Checks.Decided(q => target.IsInside(q), At(frame, 0, 0, -z));
            if (now != was)
            {
                var (a, b) = (last, z);
                while (b - a > 0.005)
                {
                    var mid = (a + b) / 2;
                    if (Checks.Decided(q => target.IsInside(q), At(frame, 0, 0, -mid)) == was)
                    {
                        a = mid;
                    }
                    else
                    {
                        b = mid;
                    }
                }

                // The flat face square to the axis there, and its plane's own depth.
                var near = (a + b) / 2;
                foreach (var face in target.Faces())
                {
                    var (n, z0) = (face.NormalAt(), frame.ZDirection);
                    if (face.GeometryKind != GeometryKind.Plane || System.Math.Abs(System.Math.Abs(n.X * z0.X + n.Y * z0.Y + n.Z * z0.Z) - 1) > 1e-9)
                    {
                        continue;
                    }

                    var c = face.Center();
                    var depth = -((c.X - frame.Origin.X) * z0.X + (c.Y - frame.Origin.Y) * z0.Y + (c.Z - frame.Origin.Z) * z0.Z);
                    if (System.Math.Abs(depth - near) < 0.01 && Checks.Within(face, At(frame, 0, 0, -depth), 1e-6, "where the hole's floor is"))
                    {
                        found.Add((depth, now));
                        break;
                    }
                }

                was = now;
            }

            last = z;
        }

        return found;
    }

    /// <summary>
    /// The tool that cuts a threaded hole, in the hole's own frame (Z out of the material, the hole going down from 0):
    /// the screw whose form is the internal thread's (each diameter the standard's and the allowance); a core filling the
    /// screw's middle; below a thread that stops short, a plain bore at the thread's minor diameter (a hair less: on the
    /// root's own surface two faces would lie one on the other) to the hole's depth. Through, the screw runs a pitch and a
    /// half past both ends, so its ends are out of the part. The screw's inner wall is at half its minor radius, inside the
    /// hole, so it changes nothing cut. With <paramref name="leadIn"/>, the lead-in's cone too (<see cref="LeadIn"/>).
    /// </summary>
    public static System.Collections.Generic.List<Shape> HoleTool(double major, double pitch, double allowance, double depth, bool through, double? threadDepth,
                                                                 bool leftHanded, bool leadIn = false)
    {
        var rMajor = (major + allowance) / 2;
        var rMinor = (MinorOf(major, pitch) + allowance) / 2;
        var inner = rMinor / 2;
        var core = (inner + rMinor) / 2;
        var bottom = ScrewBottom(depth, through, threadDepth, pitch);
        var turns = TurnsReaching(bottom, 1.5 * pitch, pitch);
        var tools = new System.Collections.Generic.List<Shape> { Screw(rMajor, rMinor, pitch, inner, turns, bottom, leftHanded).Shape };
        var floor = through ? -depth - pitch / 2 : -depth;
        var coreBottom = bottom + 1.25 * pitch;
        tools.Add(new Cylinder(core, pitch / 2 - coreBottom, align: new Alignment(Align.Center, Align.Center, Align.Minimum)).Moved(Placement.Translation(new Vector3D(0, 0, coreBottom))).Shape);
        if (threadDepth is not null || !through)
        {
            // A plain bore below the thread, from inside the screw's first whole turn down to the hole's floor, its top a
            // quarter pitch above the core's bottom, so the two share no face.
            var top = bottom + 1.5 * pitch;
            tools.Add(new Cylinder(rMinor - Hair, top - floor, align: new Alignment(Align.Center, Align.Center, Align.Minimum)).Moved(Placement.Translation(new Vector3D(0, 0, floor))).Shape);
        }

        if (leadIn)
        {
            tools.Add(LeadIn(major, pitch, allowance));
        }

        return tools;
    }

    /// <summary>
    /// Where a hole's screw starts, its lowest point, so that its whole form reaches as far as asked: a pitch and a half
    /// below a Thread depth (the screw's first turn and a half is its run-out, which the plain bore below takes); a pitch
    /// and a half past a through hole's far end; and, a thread the whole of a blind hole, the hole's floor, so its whole
    /// form ends a pitch and a half above it, as a tap's does short of a drilled hole's floor.
    /// </summary>
    public static double ScrewBottom(double depth, bool through, double? threadDepth, double pitch) =>
        threadDepth is { } t ? -t - 1.5 * pitch : through ? -depth - 1.5 * pitch : -depth;

    // The line's way as D10 points an axis: up (+Z), else towards +X, else +Y; so a hole drilled from either side of a
    // part has one way along its axis.
    private static Vector3D Pointed(Vector3D a) =>
        a.Z > 1e-9 || System.Math.Abs(a.Z) <= 1e-9 && (a.X > 1e-9 || System.Math.Abs(a.X) <= 1e-9 && a.Y > 0) ? a : -a;

    /// <summary>
    /// The turn a thread's tool is given about its own axis so that every thread of one pitch and hand on one line in the
    /// model is the same helix, whatever part it is cut in and whichever way it is drilled (proposed, 22 November 2026): two
    /// plates tapped on one axis and stacked take one bolt. The helix is anchored on the axis line: the axis pointed as D10
    /// points one; measured along it from the point where it passes nearest the model's origin; and round it from the
    /// model's X made square to the axis (its Y, for an axis along X). There the form's crest, the external thread's, is at
    /// height 0 at angle 0, and rises a pitch a turn (falls, left-hand). A part moved along its axis afterwards by other
    /// than a whole number of pitches is out of step with one that wasn't.
    /// </summary>
    public static double Phase(Placement place, double pitch, bool leftHanded, double bottom)
    {
        var frame = place.Frame;
        var z = frame.ZDirection.ToVector();
        var axis = Pointed(z);
        var sigma = z.Dot(axis) > 0 ? 1.0 : -1.0;
        var hand = leftHanded ? -1.0 : 1.0;
        var across = new Vector3D(1, 0, 0) - axis * axis.X;
        if (across.Magnitude < 1e-6)
        {
            across = new Vector3D(0, 1, 0) - axis * axis.Y;
        }

        across = across.Normalized();
        var x = frame.XDirection.ToVector();
        var theta = System.Math.Atan2(axis.Dot(across.Cross(x)), across.Dot(x));
        var along = new Vector3D(frame.Origin.X, frame.Origin.Y, frame.Origin.Z).Dot(axis);
        var alpha = sigma * hand * 2 * System.Math.PI / pitch * (along + sigma * (bottom + pitch / 2)) - sigma * theta;
        alpha %= 2 * System.Math.PI;
        return alpha < 0 ? alpha + 2 * System.Math.PI : alpha;
    }

    // A tool turned about its own Z by an angle, in radians.
    private static Shape Turned(Shape tool, double angle) => new Part(tool).Rotated(Axis3D.ZAxis, Angle.FromDegrees(angle * 180 / System.Math.PI)).Shape;

    /// <summary>
    /// A threaded hole's lead-in chamfer, in the hole's own frame: a 90° cone, a quarter pitch wider than the major
    /// diameter at the mouth, narrowing into the hole, so a screw finds the thread. Its tip is cut off inside the hole,
    /// clear of the screw's faces. It is cut with the thread, in the one cut (<see cref="HoleTool"/>): Kerf 0.9.0 couldn't
    /// cut the cone and the screw in one (Swarf's request 44: an invalid result at M3, as in every cone tried), so it was a
    /// second cut until Kerf 0.10.0 cut them right (its decision 9601). Its radius at a height z in the hole's frame is the
    /// mouth's and z, a 90° cone (<see cref="LeadInMouth"/>).
    /// </summary>
    public static Shape LeadIn(double major, double pitch, double allowance)
    {
        var rMinor = (MinorOf(major, pitch) + allowance) / 2;
        var tip = rMinor * 0.625;
        var mouth = LeadInMouth(major, pitch, allowance);
        var low = -(mouth - tip);
        return new Cone(tip, mouth + pitch, pitch - low, align: new Alignment(Align.Center, Align.Center, Align.Minimum)).Moved(Placement.Translation(new Vector3D(0, 0, low))).Shape;
    }

    /// <summary>The lead-in's radius at the hole's mouth, a quarter pitch wider than the thread's major radius.</summary>
    public static double LeadInMouth(double major, double pitch, double allowance) => (major + allowance) / 2 + pitch / 4;

    /// <summary>
    /// The volume the lead-in takes from a threaded hole <paramref name="length"/> long besides the thread, in a blank wider
    /// than the cone's mouth: by the helix's symmetry, at each height the cone and the thread together leave a disc of radius
    /// the larger of the cone's and the hole's at each place along one pitch, so what the cone adds is π times the mean over
    /// a pitch of max(R, c)² − R², integrated over the cone's radii c (slope 1). Between the flats' radii that mean is a cubic
    /// in c (the flanks are straight), so Gauss's three-point rule on each piece is exact. So the volume check of a through
    /// thread holds with the lead-in cut in the same cut.
    /// </summary>
    public static double LeadInTakes(double major, double pitch, double allowance, double length)
    {
        var rMajor = (major + allowance) / 2;
        var rMinor = (MinorOf(major, pitch) + allowance) / 2;
        var side = Side(rMajor, rMinor, pitch);
        // The mean over a pitch of max(R, c)², R straight between the side's points, which run the whole pitch.
        double Mean(double c)
        {
            var sum = 0.0;
            for (var k = 0; k + 1 < side.Length; k++)
            {
                var ((r1, z1), (r2, z2)) = (side[k], side[k + 1]);
                double Square(double a, double b, double h) => h * (a * a + a * b + b * b) / 3;
                if (r1 >= c && r2 >= c)
                {
                    sum += Square(r1, r2, z2 - z1);
                }
                else if (r1 <= c && r2 <= c)
                {
                    sum += c * c * (z2 - z1);
                }
                else
                {
                    // Split where the side crosses c.
                    var t = (c - r1) / (r2 - r1);
                    var (below, above) = (t * (z2 - z1), (1 - t) * (z2 - z1));
                    sum += r1 > c ? Square(r1, c, below) + c * c * above : c * c * below + Square(c, r2, above);
                }
            }

            return sum / pitch;
        }

        var bare = Mean(0);
        var mouth = LeadInMouth(major, pitch, allowance);
        // The cone's radii inside the blank: from its mouth at the top (z = 0) down to the hole's end, and nothing below the
        // thread's minor radius, where the hole is wider than the cone everywhere.
        var low = System.Math.Max(rMinor, mouth - length);
        var breaks = new[] { low, System.Math.Clamp(rMajor, low, mouth), mouth };
        var (g, w) = (System.Math.Sqrt(0.6), new[] { 5.0 / 9, 8.0 / 9, 5.0 / 9 });
        var taken = 0.0;
        for (var k = 0; k + 1 < breaks.Length; k++)
        {
            var (a, b) = (breaks[k], breaks[k + 1]);
            var (mid, half) = ((a + b) / 2, (b - a) / 2);
            taken += half * (w[0] * (Mean(mid - g * half) - bare) + w[1] * (Mean(mid) - bare) + w[2] * (Mean(mid + g * half) - bare));
        }

        return System.Math.PI * taken;
    }

    /// <summary>
    /// A threaded hole's mouth with no lead-in, in the hole's own frame: the thread's first sixteenth of a pitch below the
    /// surface opened to a hair over its major diameter. Without it the thread's crest flat meets the surface in a sliver
    /// face that a selector of "the top" groups with the top (the review, 23 November 2026: the top then read as two faces,
    /// and a sketch or a Shell on it failed); with it the surface meets only a plain bore, as a plain hole's does.
    /// </summary>
    public static Shape Mouth(double major, double pitch, double allowance)
    {
        var rMajor = (major + allowance) / 2;
        return new Cylinder(rMajor + Hair, pitch + pitch / 16, align: new Alignment(Align.Center, Align.Center, Align.Minimum))
            .Moved(Placement.Translation(new Vector3D(0, 0, -pitch / 16))).Shape;
    }

    /// <summary>
    /// The same at the far end of a thread through the whole hole, <paramref name="length"/> below its start: the face it leaves by meets
    /// only a plain bore, so it too is one face (the placement review, 23 November 2026: "the bottom" of a tapped plate read
    /// as two faces, and Place against refused it).
    /// </summary>
    public static Shape Exit(double major, double pitch, double allowance, double length)
    {
        var rMajor = (major + allowance) / 2;
        return new Cylinder(rMajor + Hair, pitch + pitch / 16, align: new Alignment(Align.Center, Align.Center, Align.Maximum))
            .Moved(Placement.Translation(new Vector3D(0, 0, -length + pitch / 16))).Shape;
    }

    /// <summary>
    /// The thread's three diameters and its hand, measured on the cut part (wrong must be loud): at four angles, at a
    /// height in the middle of the thread, the points where the form puts its surface (the middle of the flat at the
    /// major diameter, the middle of the flat at the minor, and both flanks where they cross the pitch diameter) must lie
    /// on the result's surface, to within <see cref="SurfaceTolerance"/>. Measured by distance from the surface, not by asking
    /// whether a point is inside: Kerf 0.9.0 says points a hundredth of a millimetre into a cut thread's groove are in
    /// the solid (docs/kerf-requests.md, the point classifier). Where the part had no material to begin with beside a
    /// point, it isn't judged (a thin wall is the wall's warning, not this). Refused, saying which, where any is off.
    /// <paramref name="inside"/> for a threaded hole: the part is outside the form; else inside it. Only the whole form is
    /// judged: nothing in the screw's first turn and a half above <paramref name="bottom"/>, where its end runs out and a
    /// blind hole's plain bore begins; and nothing a chamfer took, inside (in a hole) or outside (on a bolt) the line r =
    /// <paramref name="chamfer"/> + <paramref name="slope"/> × z (NaN: no chamfer); nor past <paramref name="within"/>, a
    /// bolt's own cylinder where it is narrower than the thread, whose crests are then its face. <paramref name="phase"/> is
    /// the turn the tool was given about its axis (<see cref="Phase"/>).
    /// </summary>
    public static void Measure(Part before, Part after, Placement at, double majorRadius, double minorRadius, double pitch, double bottom, double middle,
                               bool leftHanded, bool inside, int hole, double chamfer = double.NaN, double slope = 0, double within = double.PositiveInfinity,
                               double phase = 0)
    {
        // The middle no lower than the whole form's first turn.
        middle = System.Math.Max(middle, bottom + 2 * pitch);
        var frame = at.Frame;
        // The pitch radius: half the pitch diameter's depth below the major.
        var pitchRadius = majorRadius - PitchDepth * pitch / 2;
        var wrong = new System.Collections.Generic.List<string>();
        var surface = (Shape)after.Shape;
        for (var k = 0; k < 4; k++)
        {
            var angle = k * System.Math.PI / 2;
            // Where the form's crest (the external thread's) is at this angle, nearest the middle: a pitch higher each turn.
            var turn = (leftHanded ? -(angle - phase) : angle - phase) / (2 * System.Math.PI) * pitch;
            var crest = bottom + pitch / 2 + turn;
            crest += pitch * System.Math.Round((middle - crest) / pitch);
            (double R, double Z, string What)[] points =
            [
                (majorRadius, crest, "major"), (minorRadius, crest + pitch / 2, "minor"),
                (pitchRadius, crest + pitch / 4, "pitch"), (pitchRadius, crest - pitch / 4, "pitch"),
            ];
            foreach (var (r, z, what) in points)
            {
                // The part's own side of the surface: outside the form for a hole, inside it for a thread on a cylinder.
                var side = inside ? r + pitch / 4 : r - pitch / 4;
                // A chamfer takes the inside of its cone in a hole, and the outside of its line on a bolt.
                var chamfered = !double.IsNaN(chamfer) && (inside ? r <= chamfer + slope * z + pitch / 8 : r >= chamfer + slope * z - pitch / 8);
                if (z < bottom + 1.5 * pitch || inside && z > -pitch / 4 || chamfered || r > within || !Checks.Decided(q => before.IsInside(q), At(frame, side, angle, z)))
                {
                    continue;
                }

                if (!Checks.Within(surface, At(frame, r, angle, z), SurfaceTolerance, "whether the thread's surface is where its form puts it") && !wrong.Contains(what))
                {
                    wrong.Add(what);
                }
            }
        }

        if (wrong.Count > 0)
        {
            var which = inside ? $"The thread of hole {hole}" : "The thread";
            throw new Refused("swarf.thread-wrong",
                $"{which} came out the wrong shape: measured on the result, its {string.Join(" and ", wrong)} diameter" +
                $"{(wrong.Count == 1 ? " isn't" : "s aren't")} where the form puts {(wrong.Count == 1 ? "it" : "them")}, to within {F(SurfaceTolerance)} mm.",
                "Try another Allowance or length; if it persists, the thread can't be made here.");
        }
    }

    /// <summary>
    /// Whether the part leaves at least <see cref="LeastWall"/> round each threaded hole, exactly: the least distance from
    /// the hole's axis, along the thread, to each face of the part the axis doesn't pass through (the face it starts on
    /// and those it leaves by, a blind hole deeper than its part's included, are the hole's own ends, not its wall), against
    /// the thread's major radius and the least wall. Faces whose box is further off than that are passed over without
    /// measuring. The holes where a face is nearer. What it can't see: a face the axis passes through that also curves back
    /// near the thread (the inside of a tube drilled across). <c>Thin</c> are the holes whose wall Kerf proves thin; <c>May</c>,
    /// those it can't prove either way, with the wall Kerf measured (beyond the major radius), said as "may".
    /// </summary>
    public static (System.Collections.Generic.List<int> Thin, System.Collections.Generic.List<(int Hole, Checks.Apart Wall)> May) ThinWalls(Part target, System.Collections.Generic.IReadOnlyList<Placement> at, double majorRadius,
                                                                System.Collections.Generic.IReadOnlyList<(double From, double To)> spans)
    {
        var thin = new System.Collections.Generic.List<int>();
        var may = new System.Collections.Generic.List<(int Hole, Checks.Apart Wall)>();
        var far = Boxes.Enclosure(target).Holding.Diagonal + 1;
        var reach = majorRadius + LeastWall;
        for (var n = 0; n < at.Count; n++)
        {
            var frame = at[n].Frame;
            var (from, to) = spans[n];
            if (to - from < 1e-6)
            {
                continue;
            }

            var along = (Shape)Warned.Kept(global::Kerf.Construction.ShapeFactory.Line(At(frame, 0, 0, from), At(frame, 0, 0, to))).Value;
            var line = (Shape)Warned.Kept(global::Kerf.Construction.ShapeFactory.Line(At(frame, 0, 0, far), At(frame, 0, 0, -far))).Value;
            var box = Boxes.Of(along).Box;
            Checks.Apart? unsure = null;
            void Unsure(Checks.Apart wall) => unsure = unsure is { } was && was.Found <= wall.Found ? was : wall;
            foreach (var face in target.Faces())
            {
                var b = Boxes.Of((Shape)face).Box;
                // A face Kerf can't prove the axis passes through is measured as a wall, not passed over; but as Kerf
                // couldn't say whether it is the hole's own end, a wall near it is said only as one that may be thin.
                var onAxis = false;
                if (b.Minimum.X > box.Maximum.X + reach || b.Maximum.X < box.Minimum.X - reach || b.Minimum.Y > box.Maximum.Y + reach || b.Maximum.Y < box.Minimum.Y - reach ||
                    b.Minimum.Z > box.Maximum.Z + reach || b.Maximum.Z < box.Minimum.Z - reach || Checks.Near(face, line, 1e-6, _ =>
                    {
                        onAxis = true;
                        return false;
                    }))
                {
                    continue;
                }

                // Only a warning hangs on it, never a refusal. A wall Kerf proves thin is thin. One it can't prove either way
                // is settled, where the face's surface gives it exactly, by the surface's own distance from the axis (no point
                // of the face is nearer); else kept, its nearest, to say it may be thin.
                // At the least wall within a millionth is at it (Checks.AtTheLine), so a wall made exactly 1 mm is settled by
                // Kerf's proof where its face is settled in closed form (a plane or a cylinder: to 1e-7).
                var near = Checks.Near(face, along, reach - Checks.AtTheLine, wall =>
                {
                    if (!(Clear(face, frame) >= reach - Checks.AtTheLine))
                    {
                        Unsure(wall);
                    }

                    return false;
                });
                if (near && onAxis)
                {
                    Unsure(Checks.Measured(face, along));
                }
                else if (near)
                {
                    thin.Add(n + 1);
                    unsure = null;
                    break;
                }
            }

            if (unsure is { } found)
            {
                may.Add((n + 1, found));
            }
        }

        return (thin, may);
    }

    /// <summary>
    /// How far a face's surface is from a hole's axis at the least, where that is exact: a plane parallel to the axis, its
    /// offset; a cylinder whose axis is parallel to it, its radius less the axes' distance apart (or the other way round).
    /// Every point of the face is at least that far from the axis. Null for any other face.
    /// </summary>
    private static double? Clear(Face face, Frame3D frame)
    {
        var z = frame.ZDirection;
        double Dot(double x, double y, double w) => x * z.X + y * z.Y + w * z.Z;
        if (face.GeometryKind == GeometryKind.Plane)
        {
            var plane = Frame3D.Of(face);
            var nz = plane.ZDirection;
            if (System.Math.Abs(nz.X * z.X + nz.Y * z.Y + nz.Z * z.Z) > 1e-9)
            {
                return null;
            }

            var (o, q) = (frame.Origin, plane.Origin);
            return System.Math.Abs((q.X - o.X) * nz.X + (q.Y - o.Y) * nz.Y + (q.Z - o.Z) * nz.Z);
        }

        if (face.GeometryKind == GeometryKind.Cylinder && face.Radius is { } radius && face.AxisOfRotation is { } axis)
        {
            var d = axis.Direction;
            if (System.Math.Abs(System.Math.Abs(Dot(d.X, d.Y, d.Z)) - 1) > 1e-9)
            {
                return null;
            }

            var (o, c) = (frame.Origin, axis.Origin);
            var (dx, dy, dz) = (c.X - o.X, c.Y - o.Y, c.Z - o.Z);
            var h = Dot(dx, dy, dz);
            var apart = System.Math.Sqrt(System.Math.Max(0, dx * dx + dy * dy + dz * dz - h * h));
            return System.Math.Abs(radius - apart);
        }

        return null;
    }

    /// <summary>Threaded holes, as the other Tapped cuts them, what it warns of kept as the exported code keeps warnings
    /// (<c>Warned</c>).</summary>
    public static Part Tapped(Part target, System.Collections.Generic.IReadOnlyList<Placement> at, string size, double major, double pitch, double allowance,
                              bool through, double depth, double? threadDepth, bool leftHanded, bool leadIn)
    {
        var said = new System.Collections.Generic.List<Finding>();
        var cut = Tapped(target, at, size, major, pitch, allowance, through, depth, threadDepth, leftHanded, leadIn, said);
        foreach (var finding in said)
        {
            Warned.Add(finding.Code, finding.Said);
        }

        return cut;
    }

    // A hole's tools cut at each place, each turned by its hole's phase, all in one cut. Kerf 0.10.0 cuts a thread by several
    // tools right or fails loudly (its decisions 9601 to 9603, Swarf's request 44), so nothing is tried again another way:
    // before it, another inner wall or the screws first were tried where a cut came out invalid, and a cut Kerf can't make
    // now costs a long time to fail (a minute and more), which a retry would pay again.
    private static Part CutOnce(Part target, System.Collections.Generic.IReadOnlyList<Placement> at, System.Collections.Generic.IReadOnlyList<double> phases,
                                System.Collections.Generic.List<Shape> tools, string size, System.Collections.Generic.List<global::Kerf.Diagnostic>? warned = null) =>
        Cut(target, [.. at.SelectMany((l, n) => tools.Select(t => (Shape)(l * new Part(Turned(t, phases[n]))).Shape))], size, warned);

    // A cut of a thread's tools, Kerf's failure refused in the node's words with Kerf's own beside them. Where Kerf made the
    // cut and couldn't show it right (result.invalid: a thread of several starts, or tools that only just touch the part's
    // faces), it is said so, as Kerf refuses rather than give a wrong thread.
    // Its warnings are kept, and added to the list given, where one is (a sleeve's, kept with it).
    private static Part Cut(Part target, System.Collections.Generic.List<Shape> tools, string size,
                            System.Collections.Generic.List<global::Kerf.Diagnostic>? warned = null)
    {
        var made = Warned.Kept(target.Subtract(tools));
        // <not-exported>
        made = Values.KerfSeam.Planted("thread-cut", made);
        // </not-exported>
        if (made.TryGetValue(out var cut))
        {
            warned?.AddRange(made.Diagnostics.Where(d => d.Severity == global::Kerf.Severity.Warning));
            return cut;
        }

        // A fault in Kerf is no thread that can't be made here, and no Allowance to change (KerfFaults).
        KerfFaults.Check(made.Diagnostics, $"the cut of {size}'s thread into the target", asked: !Warned.InTrial);
        var invalid = made.Diagnostics.Any(d => d.IsError && d.Code == global::Kerf.DiagnosticCode.InvalidResult);
        throw new Refused("swarf.thread-wrong",
            invalid ? $"Kerf couldn't cut {size}'s thread into the target and be sure it came out right: what it made failed its own check, so it was refused rather than given wrong."
                    : $"Kerf couldn't cut {size}'s thread into the target.",
            invalid ? /*<*/Values.InWords.Fixed(/*>*/"Try another Allowance or Thread depth, or move the hole a little (0.01 mm will do) so the thread's ends don't only just meet the part's faces; if it persists, the thread can't be made here."/*<*/)/*>*/
                    : "Try another Allowance, or no Lead-in chamfer; if it persists, the thread can't be made here.")
        {
            Detail = string.Join(" ", made.Diagnostics.Where(d => d.IsError).Select(d => d.Message)),
        };
    }

    /// <summary>A threaded hole cut once into a plain cylinder (<see cref="Sleeve"/>), with its volume, and what Kerf warned
    /// of in cutting it (a cut made again another way), said again at every hole made from it.</summary>
    public sealed record SleeveCut(Part Sleeve, double Volume, double Radius, double Length)
    {
        public System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> Warnings { get; init; } = [];
    }

    // Sleeves already cut, by what defines them, shared by every hole of that kind: a document's eight M5 holes are cut
    // once, and an edit to the part they are in cuts none again. Bounded, the oldest forgotten first.
    private static readonly System.Collections.Generic.Dictionary<string, SleeveCut> Sleeves = new(System.StringComparer.Ordinal);
    private static readonly System.Collections.Generic.Queue<string> SleevesMade = new();

    // <not-exported>
    /// <summary>How the last threaded holes were made, for the tests: from sleeves, or why not.</summary>
    public static string? SleeveUsed;

    /// <summary>For the tests: cut every threaded hole into the part, as where no sleeve fits, so the two ways can be compared.</summary>
    public static readonly System.Threading.AsyncLocal<bool> CutOnly = new();
    // </not-exported>

    /// <summary>
    /// A threaded hole's whole tool cut once into a plain cylinder a half pitch wider than the thread's major diameter, as
    /// long as the hole (through) or a half pitch longer (blind), in the hole's own frame, its top at 0: the "sleeve" that a
    /// hole is made from by boring the part to the sleeve's size, which is cheap, and putting the sleeve in its place, faces
    /// sewn to faces with no Boolean. So the costly cut is paid once for each kind of hole, not for each hole on every edit
    /// (the review, 22 November 2026: eight M6 holes cost 15 s on every edit to the plate). Checked once: its thread
    /// measured, and, through, its volume against Pappus's (the cylinder less 2π times the form's first moment about the
    /// axis a pitch, over its length), before its lead-in is cut.
    /// </summary>
    public static SleeveCut Sleeve(double major, double pitch, double allowance, double length, bool through, double? threadDepth, bool leftHanded, bool leadIn,
                                   string size)
    {
        var key = string.Join("|", new object[] { major, pitch, allowance, length, through, threadDepth ?? -1, leftHanded, leadIn }
            .Select(o => System.Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture)));
        lock (Sleeves)
        {
            if (Sleeves.TryGetValue(key, out var known))
            {
                // Its cut isn't made again, so what Kerf warned of making it is said again here.
                Warned.Keep(known.Warnings);
                return known;
            }
        }

        var rMajor = (major + allowance) / 2;
        var rMinor = (MinorOf(major, pitch) + allowance) / 2;
        var radius = rMajor + pitch / 2;
        var tall = through ? length : length + pitch / 2;
        var blank = new Part(new Cylinder(radius, tall, align: new Alignment(Align.Center, Align.Center, Align.Maximum)).Shape);
        var warned = new System.Collections.Generic.List<global::Kerf.Diagnostic>();
        var sleeve = CutOnce(blank, [Placement.Identity], [0], HoleTool(major, pitch, allowance, length, through, threadDepth, leftHanded, leadIn), size, warned);
        if (through && threadDepth is null)
        {
            var form = new System.Collections.Generic.List<(double R, double Z)> { (0, -pitch / 2) };
            form.AddRange(Side(rMajor, rMinor, pitch));
            form.Add((0, pitch / 2));
            var expected = blank.Volume - 2 * System.Math.PI * FirstMoment(form) * length / pitch - (leadIn ? LeadInTakes(major, pitch, allowance, length) : 0);
            if (System.Math.Abs(sleeve.Volume - expected) > 1e-6 * blank.Volume)
            {
                throw new Refused("swarf.thread-wrong",
                    $"Kerf cut {size}'s thread wrongly: what it leaves of a cylinder is {F(sleeve.Volume)} mm³, and the thread's form leaves {F(expected)} mm³.",
                    "Try another Allowance or length; if it persists, the thread can't be made at this size.");
            }
        }

        var bottom = ScrewBottom(length, through, threadDepth, pitch);
        var (coneTip, coneLow) = (rMinor * 0.625, -(rMajor + pitch / 4 - rMinor * 0.625));
        Measure(blank, sleeve, Placement.Identity, rMajor, rMinor, pitch, bottom, -System.Math.Min(threadDepth ?? length, length) / 2, leftHanded, inside: true, 1,
            leadIn ? coneTip - coneLow : double.NaN, leadIn ? 1 : 0);
        // The mouth's and the far end's plain bores, a second cut (only the lead-in was tried in one with the thread); the
        // lead-in is the thread's own cut's.
        var ends = new System.Collections.Generic.List<Shape>();
        if (!leadIn)
        {
            ends.Add(Mouth(major, pitch, allowance));
        }

        if (through && threadDepth is null)
        {
            ends.Add(Exit(major, pitch, allowance, length));
        }

        if (ends.Count > 0)
        {
            sleeve = Cut(sleeve, ends, size, warned);
        }

        var made = new SleeveCut(sleeve, sleeve.Volume, radius, tall) { Warnings = warned };
        lock (Sleeves)
        {
            if (Sleeves.TryAdd(key, made))
            {
                SleevesMade.Enqueue(key);
                while (SleevesMade.Count > 64)
                {
                    Sleeves.Remove(SleevesMade.Dequeue());
                }
            }
        }

        return made;
    }

    /// <summary>
    /// How long a hole's sleeve can be, or null where one can't be used: the face the hole starts on is flat and square to
    /// it all round the sleeve's radius, and so is the face a through hole leaves by (its depth then the sleeve's length,
    /// exactly), and no other face of the part comes within the sleeve's radius of the hole's axis along it (a blind sleeve
    /// is a half pitch longer than the hole, so the part must go on below it). Elsewhere the hole is cut as it is, into the
    /// part.
    /// </summary>
    public static double? SleeveFits(Part target, Placement place, double radius, double depth, bool through, double pitch)
    {
        var frame = place.Frame;
        var far = Boxes.Enclosure(target).Holding.Diagonal + 1;
        var line = (Shape)Warned.Kept(global::Kerf.Construction.ShapeFactory.Line(At(frame, 0, 0, far), At(frame, 0, 0, -far))).Value;
        var reach = radius + 0.01;
        var ends = new System.Collections.Generic.List<double>();
        var deepest = through ? far : depth + pitch / 2;
        var along = (Shape)Warned.Kept(global::Kerf.Construction.ShapeFactory.Line(At(frame, 0, 0, 0.01), At(frame, 0, 0, -deepest - 0.01))).Value;
        var box = Boxes.Of(along).Box;
        var axisWay = frame.ZDirection.ToVector();
        var origin = new Vector3D(frame.Origin.X, frame.Origin.Y, frame.Origin.Z);
        foreach (var face in target.Faces())
        {
            var b = Boxes.Of((Shape)face).Box;
            if (b.Minimum.X > box.Maximum.X + reach || b.Maximum.X < box.Minimum.X - reach || b.Minimum.Y > box.Maximum.Y + reach || b.Maximum.Y < box.Minimum.Y - reach ||
                b.Minimum.Z > box.Maximum.Z + reach || b.Maximum.Z < box.Minimum.Z - reach)
            {
                continue;
            }

            // A flat face square to the axis, which the axis passes through: an end of the sleeve, or beyond a blind one.
            // Where Kerf can't prove a face's place against the sleeve, no sleeve: the thread is cut in the part itself.
            var unplaced = false;
            if (face.GeometryKind == GeometryKind.Plane && Checks.Near(face, line, 1e-6, _ => unplaced = true))
            {
                var plane = Frame3D.Of(face);
                if (System.Math.Abs(System.Math.Abs(plane.ZDirection.ToVector().Dot(axisWay)) - 1) <= 1e-9)
                {
                    var o = plane.Origin;
                    var z = (new Vector3D(o.X, o.Y, o.Z) - origin).Dot(axisWay);
                    if (z < -deepest - 1e-6)
                    {
                        continue; // below a blind sleeve: the part goes on there
                    }

                    if (unplaced || z > 1e-6 || face.Edges().Any(e => Checks.Near(e, line, reach, _ => true)))
                    {
                        return null; // above the start (the tool would cut it), or an end that doesn't go right round
                    }

                    ends.Add(z);
                    continue;
                }
            }

            if (Checks.Near(face, along, reach, _ => true))
            {
                return null; // any other face within the sleeve
            }
        }

        if (!ends.Any(z => System.Math.Abs(z) <= 1e-6))
        {
            return null; // the face it starts on isn't flat and square all round
        }

        if (!through)
        {
            return ends.Count == 1 ? depth : null;
        }

        return ends.Count == 2 ? -ends.Min() : null;
    }

    // Threaded holes made from their sleeves: the part bored to each sleeve's size, and the sleeves, turned by each hole's
    // phase and put in place, sewn to it face to face (the bores' walls and a blind bore's floor, and each sleeve's outside
    // and blind bottom, lie one on the other, and go). The result's volume is checked against the part's less the bores'
    // and with the sleeves'. Null where it can't be made so (the case is cut as it is, into the part).
    private static Part? Sleeved(Part target, System.Collections.Generic.IReadOnlyList<Placement> at, System.Collections.Generic.IReadOnlyList<double> phases,
                                 System.Collections.Generic.IReadOnlyList<SleeveCut> sleeves)
    {
        var bores = at.Select((l, n) => (Shape)(l * new Part(new Cylinder(sleeves[n].Radius, sleeves[n].Length + 1,
            align: new Alignment(Align.Center, Align.Center, Align.Maximum)).Moved(Placement.Translation(new Vector3D(0, 0, 1))).Shape)).Shape).ToList();
        if (!Warned.Kept(target.Subtract(bores)).TryGetValue(out var bored))
        {
            return null;
        }

        bool Spent(Face f, Frame3D frame, SleeveCut sleeve)
        {
            if (f.GeometryKind == GeometryKind.Cylinder && f.Radius is { } r && System.Math.Abs(r - sleeve.Radius) < 1e-7 && f.AxisOfRotation is { } axis)
            {
                var gap = frame.Origin - axis.Origin;
                var cross = gap.Cross(axis.Direction.ToVector());
                return System.Math.Abs(System.Math.Abs(axis.Direction.ToVector().Dot(frame.ZDirection.ToVector())) - 1) < 1e-9 && cross.Magnitude < 1e-6;
            }

            // A blind sleeve's bottom and its bore's floor: a disc on the axis at the sleeve's length.
            if (f.GeometryKind == GeometryKind.Plane)
            {
                var c = f.Center();
                var local = new Vector3D(c.X - frame.Origin.X, c.Y - frame.Origin.Y, c.Z - frame.Origin.Z);
                var z = local.Dot(frame.ZDirection.ToVector());
                var off = (local - frame.ZDirection.ToVector() * z).Magnitude;
                return off < 1e-6 && System.Math.Abs(z + sleeve.Length) < 1e-6 && System.Math.Abs(f.Area - System.Math.PI * sleeve.Radius * sleeve.Radius) < 1e-6;
            }

            return false;
        }

        var frames = at.Select(l => l.Frame).ToList();
        var faces = bored.Faces().Where(f => !frames.Select((fr, n) => Spent(f, fr, sleeves[n])).Any(x => x)).ToList();
        for (var n = 0; n < at.Count; n++)
        {
            var placed = at[n] * new Part(Turned(sleeves[n].Sleeve.Shape, phases[n]));
            faces.AddRange(placed.Faces().Where(f => !Spent(f, frames[n], sleeves[n])));
        }

        Part made;
        try
        {
            // Sewn, then the sleeves' end rings made one with the faces they lie in (Kerf's same-domain unify, as a Boolean's
            // result is cleaned): so the part's top is one face with the thread's mouth in it, as a cut gives, and a selector
            // of "the top face", a sketch or a Shell on it, finds one (the review: two faces broke the next step).
            made = new Part(Warned.Kept(global::Kerf.Healing.HealingOperations.MakeSolid((Shell)Warned.Kept(global::Kerf.Healing.HealingOperations.Sew(faces.Select(f => (Shape)f), new global::Kerf.Healing.SewOptions { Tolerance = 1e-6 })).Value.Shape)).Value.Shape).Clean();
        }
        catch (System.Exception e) when (KerfFaults.Catches(e, asWas: false))
        {
            // A bug in Kerf (an argument out of range among them) is never a shape that couldn't be sewn (KerfFaults). A fault in Swarf's own code, or one whose fault can't be told, isn't caught (KerfFaults.Catches): it goes on to the safety net.
            KerfFaults.Sort(e, "sewing the thread's faces into a solid", asked: true);

            return null;
        }

        using var parallel = Kerf.ParallelVolumes.Use(true);
        var expected = bored.Volume + sleeves.Sum(v => v.Volume);
        var volume = made.Volume;
        // <not-exported>
        // Kept with the figure for its later readers. From Kerf 0.11 a measure that warns throws the warning (its decision
        // 3031), so a figure read here was measured without one.
        Volumes.Seed(made, volume);
        // </not-exported>
        return ((Shape)made.Shape).IsValid && System.Math.Abs(volume - expected) <= 1e-6 * System.Math.Max(1, expected) ? made : null;
    }

    /// <summary>
    /// Threaded holes cut into a part at each place, as the Hole node cuts them: the thread's problems refused, the tool
    /// built and checked, the holes made, and the result checked; what is warned of added to <paramref name="said"/>. Through,
    /// the thread runs to where the part ends along each hole's axis; to a depth, the hole goes that deep and the thread its
    /// Thread depth, or all of it. Each hole is made from its sleeve where one fits (<see cref="SleeveFits"/>), else cut into
    /// the part, each turned to its phase on its axis (<see cref="Phase"/>).
    /// </summary>
    public static Part Tapped(Part target, System.Collections.Generic.IReadOnlyList<Placement> at, string size, double major, double pitch, double allowance,
                              bool through, double depth, double? threadDepth, bool leftHanded, bool leadIn,
                              System.Collections.Generic.List<Finding> said,
                              System.Collections.Generic.List<(Placement Frame, double Phase, double Bottom, double From, double To, double Major, double Minor)>? where = null)
    {
        if (Problem(size, major, pitch, allowance, inside: true) is { } problem)
        {
            throw problem;
        }

        if (Shallow(size, major, pitch, allowance) is { } shallow)
        {
            said.Add(shallow);
        }

        // How deep the part is at each hole, along its axis: through, the screw passes the deepest; and the wall is judged
        // along each hole's own thread.
        var most = Boxes.Enclosure(target).Holding.Diagonal + 1;
        var deep = through ? at.Select(l => DepthAlong(target, l, pitch, most)).ToList() : at.Select(_ => depth).ToList();
        if (threadDepth is { } given)
        {
            if (given < LeastTurns * pitch)
            {
                throw new Refused("swarf.thread-length", $"A thread {F(given)} mm deep is fewer than {LeastTurns} turns of {size}'s pitch, {F(pitch)} mm, and holds a screw by almost nothing.",
                    $"Make the Thread depth at least {/*<*/Values.InWords.RoundedUp(/*>*/F(LeastTurns * pitch)/*<*/)/*>*/} mm, or choose Whole hole for Thread extent.");
            }

            // The whole form reaches the Thread depth, and the screw's run-out, a pitch and a half, goes on below it.
            var room = (through ? deep.Min() : depth) - 1.5 * pitch;
            if (given > room + 1e-9)
            {
                throw new Refused("swarf.thread-length",
                    $"The Thread depth, {F(given)} mm, leaves less than a pitch and a half of the hole below it{(through ? " where the part is thinnest" : "")}, " +
                    $"{F(1.5 * pitch)} mm, for the thread to run out in, so its whole form wouldn't reach that deep.",
                    $"Make the Thread depth at most {/*<*/Values.InWords.CutDown(/*>*/F(System.Math.Floor(room * 100) / 100)/*<*/)/*>*/} mm, or make the hole deeper, or choose Whole hole for Thread extent.");
            }
        }

        // Through, the screw passes the farthest the part reaches below any hole's start (its box, in the hole's frame), so
        // a part the axis leaves and enters again is threaded right through, as a plain hole goes through.
        var reach = through ? at.Max(l => -Boxes.Of(l.Frame.ToLocalCoordinates(target.Shape)).Holding.Minimum.Z) : depth;
        var rMajor = (major + allowance) / 2;
        var rMinor = (MinorOf(major, pitch) + allowance) / 2;

        // Each hole's sleeve where one fits: all of them, or the holes are cut as they are.
        var fits = at.Select((l, n) => SleeveFits(target, l, rMajor + pitch / 2, through ? deep[n] : depth, through, pitch)).ToList();
        // Two sleeves that would overlap can't both go in: the holes are cut as they are.
        var apart = at.SelectMany((a, i) => at.Skip(i + 1).Select(b => (b.Origin - a.Origin).Magnitude)).All(d => d > 2 * (rMajor + pitch / 2) + 0.01);
        Part? cut = null;
        // <not-exported>
        apart &= !CutOnly.Value;
        // </not-exported>
        if (apart && fits.All(f => f is not null))
        {
            var sleeves = fits.Select(f => Sleeve(major, pitch, allowance, f!.Value, through, threadDepth, leftHanded, leadIn, size)).ToList();
            var phases = at.Select((l, n) => Phase(l, pitch, leftHanded, ScrewBottom(sleeves[n].Length - (through ? 0 : pitch / 2), through, threadDepth, pitch))).ToList();
            cut = Sleeved(target, at, phases, sleeves);
        }

        // <not-exported>
        SleeveUsed = cut is not null ? "sleeves" : fits.All(f => f is not null) ? (apart ? "sleeves failed" : "too close") : "no fit";
        // </not-exported>

        var bottom = ScrewBottom(through ? reach : depth, through, threadDepth, pitch);
        var turns = at.Select(l => Phase(l, pitch, leftHanded, bottom)).ToList();
        if (cut is null)
        {
            // The lead-in in the thread's own cut, as a sleeve's; the mouth with none, and the ends below, a second cut.
            cut = CutOnce(target, at, turns, HoleTool(major, pitch, allowance, reach, through, threadDepth, leftHanded, leadIn), size);
            // Turned to each hole's phase as its screw is, so the mouth's seam lies where a sleeve's does, and the two ways give one
            // result edge for edge.
            var ends = leadIn ? new System.Collections.Generic.List<Shape>() : at.Select((l, n) => (Shape)(l * new Part(Turned(Mouth(major, pitch, allowance), turns[n]))).Shape).ToList();
            // Where the thread leaves a wall and enters the next, on a flat face square to it, by the face's exact depth (the
            // probed depth is a little short, and a mouth placed by it leaves a sliver of the crest): an exit's mouth, and an
            // entry's, as at the top, so each such face meets only a plain bore. A face that isn't flat and square has none.
            if (through && threadDepth is null)
            {
                for (var n = 0; n < at.Count; n++)
                {
                    foreach (var (wall, entering) in Crossings(target, at[n], pitch, reach + pitch))
                    {
                        var end = entering ? Mouth(major, pitch, allowance).Moved(Placement.Translation(new Vector3D(0, 0, -wall))) : Exit(major, pitch, allowance, wall);
                        ends.Add((Shape)(at[n] * new Part(Turned(end, turns[n]))).Shape);
                    }
                }
            }

            cut = (ends.Count > 0 ? Cut(cut, ends, size) : cut).Clean();

            for (var n = 0; n < at.Count; n++)
            {
                var length = System.Math.Min(threadDepth ?? (through ? deep[n] : depth), through ? deep[n] : depth);
                var (coneTip, coneLow) = (rMinor * 0.625, -(rMajor + pitch / 4 - rMinor * 0.625));
                Measure(target, cut, at[n], rMajor, rMinor, pitch, bottom, -length / 2, leftHanded, inside: true, n + 1,
                    leadIn ? coneTip - coneLow : double.NaN, leadIn ? 1 : 0, phase: turns[n]);
            }
        }

        var spans = at.Select((_, n) => (-System.Math.Min(threadDepth ?? (through ? deep[n] : depth), through ? deep[n] : depth) + pitch, -pitch)).ToList();
        var (thin, may) = ThinWalls(target, at, rMajor, spans);
        var wallTry = $"Move the hole further from the part's side, so its rim has {F(LeastWall)} mm of part beyond the thread's major diameter, " +
                      $"{F(2 * rMajor)} mm; or choose a smaller Thread.";
        if (thin.Count > 0)
        {
            said.Add(new Finding("swarf.thread-wall",
                $"The part leaves less than {F(LeastWall)} mm round the thread of {(thin.Count == 1 ? $"hole {thin[0]}" : $"holes {string.Join(", ", thin)}")}: a wall " +
                "that thin may split when the screw is driven.", wallTry));
        }

        // A wall Kerf can't prove either side of the least wall: said as what it may be, with Kerf's own figures.
        foreach (var (hole, wall) in may)
        {
            said.Add(new Finding("swarf.thread-wall",
                $"The part may leave less than {F(LeastWall)} mm round the thread of hole {hole}: {wall.Figures("the wall", rMajor)}. " +
                "A wall that thin may split when the screw is driven.", wallTry));
        }

        // Where each thread is, for the app's record of it: its frame, its turn and where the screw's form is anchored (one
        // helix whichever way it was made), and the span its whole form fills, clear of the mouth or lead-in above and the
        // run-out or the far face's mouth below.
        if (where is not null)
        {
            var top = leadIn ? -(rMajor + pitch / 4 - rMinor) - pitch / 8 : -pitch / 4 - pitch / 8;
            for (var n = 0; n < at.Count; n++)
            {
                var length = System.Math.Min(threadDepth ?? (through ? deep[n] : depth), through ? deep[n] : depth);
                var low = System.Math.Max(-length + (through && threadDepth is null ? pitch / 4 : 0), bottom + 1.5 * pitch) + pitch / 8;
                where.Add((at[n], turns[n], bottom, System.Math.Min(low, top), System.Math.Max(low, top), rMajor, rMinor));
            }
        }

        return cut;
    }

    // The face's surface in its axis's frame (Z along the axis): a point at a radius, an angle and a height.
    private static Point3D OnAxis(Frame3D frame, double r, double angle, double z) => At(frame, r, angle, z);

    /// <summary>
    /// A thread cut on a cylindrical face of a solid, as the Thread node cuts it (a bolt, a stud, a bottle's neck): from
    /// the face's free end (where the solid ends just past it), for its whole length or <paramref name="length"/>, each
    /// diameter the standard's less the allowance, with a 45° chamfer at the free end so it starts in a nut. The face must
    /// go right round, with the solid inside it, about as wide as the thread (the crests are cut to the thread's major
    /// diameter: a face a little wider is turned down to it; one narrower gives flat crests, said). Where neither end is
    /// free (a thread between two shoulders), the thread stops a hair short of each. Checked as a hole's is.
    /// </summary>
    public static Part Threaded(Part target, ShapeList<Face> faces, string size, double major, double pitch, double allowance, double? length, bool leftHanded,
                                bool chamfer, System.Collections.Generic.List<Finding> said,
                                System.Collections.Generic.List<(Placement Frame, double Phase, double Bottom, double From, double To, double Major, double Minor)>? where = null)
    {
        if (faces.Count != 1 || faces[0].GeometryKind != GeometryKind.Cylinder || faces[0].AxisOfRotation is not { } axis || faces[0].Radius is not { } radius)
        {
            throw new Refused("swarf.thread-face", faces.Count == 1 ? "A thread goes on a cylinder's round face, and this face isn't one."
                    : $"A thread goes on one round face; {faces.Count} faces are chosen.",
                "Pick the round side of the cylinder to thread (a bolt's shank), and only that face.");
        }

        if (Problem(size, major, pitch, allowance, inside: false) is { } problem)
        {
            throw problem;
        }

        if (Shallow(size, major, pitch, allowance) is { } shallow)
        {
            said.Add(shallow);
        }

        // The face along its axis, and whether the solid is inside it all the way round.
        var frame = Frame3D.Of(axis);
        var box = Boxes.Of(frame.ToLocalCoordinates((Shape)faces[0])).Box;
        var (low, high) = (box.Minimum.Z, box.Maximum.Z);
        var hair = System.Math.Min(0.05, radius / 4);
        var middle = (low + high) / 2;
        for (var k = 0; k < 4; k++)
        {
            var angle = k * System.Math.PI / 2;
            if (!Checks.Decided(q => target.IsInside(q), OnAxis(frame, radius - hair, angle, middle)) || Checks.Decided(q => target.IsInside(q), OnAxis(frame, radius + hair, angle, middle)))
            {
                throw new Refused("swarf.thread-face", "A thread goes on the outside of a solid cylinder, and this face isn't one: it is a hole's side, or doesn't go right round.",
                    "For a thread inside a hole, give the Hole the Kind Threaded. To thread a bolt, pick its shank's round face.");
            }
        }

        var rMajor = (major - allowance) / 2;
        var rMinor = (MinorOf(major, pitch) - allowance) / 2;
        if (radius < rMinor + pitch / 8 || radius > rMajor + pitch)
        {
            throw new Refused("swarf.thread-face",
                $"The face is {F(2 * radius)} mm across, and {size}'s thread wants a cylinder of about {F(major)} mm: " +
                (radius < rMinor + pitch / 8
                    ? $"it is narrower than the thread's root, {F(2 * rMinor)} mm across with its allowance, and a quarter of its pitch, {F(pitch / 4)} mm, " +
                      $"the least that leaves the thread a crest ({F(2 * rMinor + pitch / 4)} mm)."
                    : $"wider than its major diameter with its allowance, {F(2 * rMajor)} mm, by more than two pitches, so the thread would cut it down by " +
                      $"more than a pitch all round."),
                $"Make the cylinder {F(major)} mm across (its Diameter), or choose the thread of its size.");
        }

        if (radius < rMajor - 1e-6)
        {
            said.Add(new Finding("swarf.thread-crests",
                $"The face is {F(2 * radius)} mm across, less than {size}'s major diameter with its allowance, {F(2 * rMajor)} mm: the thread's crests are flat there, " +
                "and a nut holds on less of them.",
                $"Make the cylinder {F(major)} mm across, the thread's own size; the allowance is taken off as the thread is cut."));
        }

        // Which end is free: just past it, just inside the face's radius, there is no solid (a shoulder or a head has some).
        bool Free(double z) => !Checks.Decided(q => target.IsInside(q), OnAxis(frame, radius - hair, 0, z));
        var highFree = Free(high + hair);
        var lowFree = Free(low - hair);
        var fromHigh = highFree || !lowFree;
        var startFree = fromHigh ? highFree : lowFree;
        var farFree = fromHigh ? lowFree : highFree;
        var available = high - low;
        var t = length ?? available;
        if (t < LeastTurns * pitch)
        {
            throw new Refused("swarf.thread-length", $"A thread {F(t)} mm long is fewer than {LeastTurns} turns of {size}'s pitch, {F(pitch)} mm, and holds a nut by almost nothing.",
                length is null ? "Thread a longer cylinder." : $"Make the Length at least {/*<*/Values.InWords.RoundedUp(/*>*/F(LeastTurns * pitch)/*<*/)/*>*/} mm, or choose Whole face for Extent.");
        }

        if (t > available + 1e-9)
        {
            throw new Refused("swarf.thread-length", $"The Length, {F(t)} mm, is more than the face is long, {F(available)} mm.",
                "Make the Length no more than the face, or choose Whole face for Extent.");
        }

        // The thread's own frame: Z out of the solid at the end it starts from, as a hole's is.
        var origin = frame.Origin + frame.ZDirection * (fromHigh ? high : low);
        var place = Placement.FromFrame(Frame3D.At(origin, frame.XDirection.ToVector(), fromHigh ? frame.ZDirection.ToVector() : -frame.ZDirection.ToVector()));
        const double clear = 0.01;
        var whole = t >= available - 1e-9;
        // The whole form reaches the Length: the screw's run-out, a pitch and a half, goes on past it, but never into a
        // shoulder.
        var bottom = whole ? (farFree ? -available - 1.5 * pitch : -available + clear)
            : farFree ? -t - 1.5 * pitch : System.Math.Max(-t - 1.5 * pitch, -available + clear);
        var turns = startFree ? TurnsReaching(bottom, 1.5 * pitch, pitch) : (int)System.Math.Floor((-clear - bottom) / pitch - 1 + 1e-9);
        if (turns < 1)
        {
            throw new Refused("swarf.thread-length", $"Between its two shoulders the face is too short for {size}'s thread.", "Thread a longer face.");
        }

        // Turned to its phase on its axis, as a hole's is, so a bolt and the holes it goes through are one helix. Its outer
        // wall is half a pitch outside the bolt, so it changes nothing cut. Cut once: before Kerf 0.10.0 (its decision 9601) a
        // cut that came out invalid was tried again with the wall moved (the sweep of the table: a 1/4-20 at no allowance,
        // right hand), which Kerf now cuts right or refuses loudly.
        var phase = Phase(place, pitch, leftHanded, bottom);
        var wall = System.Math.Max(radius, rMajor) + pitch / 2;
        var screw = Screw(rMajor, rMinor, pitch, wall, turns, bottom, leftHanded).Shape;
        var cut = Cut(target, [(Shape)(place * new Part(Turned(screw, phase))).Shape], size);

        if (chamfer && startFree)
        {
            // A 45° chamfer from the root at the end, out past the crests: a ring of a triangle turned round the axis.
            var e = pitch / 4;
            var ring = Kerf.Modeling.Operations.Revolve(
                (Shape)Warned.Kept(global::Kerf.Construction.ShapeFactory.FromWire(Warned.Kept(global::Kerf.Construction.ShapeFactory.Polygon([new Point3D(rMinor - e, 0, e), new Point3D(wall + e, 0, e), new Point3D(wall + e, 0, e - (wall + 2 * e - rMinor))], closed: true)).Value, planarOnly: true, fix: true)).Value,
                Axis3D.ZAxis, Angle.FromDegrees(360));
            var kept = Warned.Kept(ring);
            // <not-exported>
            kept = Values.KerfSeam.Planted("thread-chamfer", kept);
            // </not-exported>
            // A fault in Kerf is no chamfer to leave off (KerfFaults).
            KerfFaults.Check(kept.Diagnostics, $"{size}'s chamfer, a ring turned round the axis", asked: !Warned.InTrial);
            if (!kept.TryGetValue(out var turned))
            {
                throw new Refused("swarf.thread-wrong", $"Kerf couldn't make {size}'s chamfer.", "Leave the Chamfered start off.");
            }

            cut = Cut(cut, [(Shape)(place * turned).Shape], size);
        }

        var span = whole ? available : t;
        Measure(target, cut, place, rMajor, rMinor, pitch, bottom, -span / 2, leftHanded, inside: false, 0,
            chamfer && startFree ? rMinor : double.NaN, chamfer && startFree ? -1 : 0, radius + 1e-9, phase);
        // A tube threaded outside: the wall under the root.
        if (rMinor - LeastWall > 0 && Enumerable.Range(0, 16).Any(k => !Checks.Decided(q => target.IsInside(q), At(place.Frame, rMinor - LeastWall, 2 * System.Math.PI * k / 16, -span / 2))))
        {
            said.Add(new Finding("swarf.thread-wall",
                $"The solid leaves less than {F(LeastWall)} mm inside the thread's root, {F(2 * rMinor)} mm across: a tube's wall that thin may split when a nut is tightened.",
                $"Make the bore inside it smaller, so {F(LeastWall)} mm of wall is left under the thread."));
        }

        // Where the thread is, as a hole's (Tapped): clear of the chamfer at its start and the run-out at its end.
        if (where is not null)
        {
            var top = chamfer && startFree ? -(rMajor - rMinor) - pitch / 8 : -pitch / 4;
            var end = System.Math.Max(bottom + 1.5 * pitch, -span) + pitch / 8;
            where.Add((place, phase, bottom, System.Math.Min(end, top), System.Math.Max(end, top), rMajor, rMinor));
        }

        return cut;
    }

    /// <summary>A thread on a cylinder, as the other Threaded cuts it, what it warns of kept as the exported code keeps
    /// warnings (<c>Warned</c>).</summary>
    public static Part Threaded(Part target, ShapeList<Face> faces, string size, double major, double pitch, double allowance, double? length, bool leftHanded,
                                bool chamfer)
    {
        var said = new System.Collections.Generic.List<Finding>();
        var cut = Threaded(target, faces, size, major, pitch, allowance, length, leftHanded, chamfer, said);
        foreach (var finding in said)
        {
            Warned.Add(finding.Code, finding.Said);
        }

        return cut;
    }
    // </exported>
}
