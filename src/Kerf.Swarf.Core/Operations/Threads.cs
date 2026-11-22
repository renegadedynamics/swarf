using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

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
        return (r == 0 ? 0 : r).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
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
        Edge Turn(double r, double z) => Edge.MakeHelix(pitch, pitch, r, new Point3D(0, 0, z), angle: 0, leftHanded: leftHanded);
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
                    faces.Add(Face.MakeSurfaceFromCurves(helices[k], helices[k + 1]));
                }

                var low = Turn(wall, z - pitch / 2);
                var high = Turn(wall, z + pitch / 2);
                faces.Add(Face.MakeSurfaceFromCurves(low, high));
                if (t == 0)
                {
                    faces.Add(Face.MakeSurfaceFromCurves(low, helices[0]));
                }

                if (t == turns - 1)
                {
                    faces.Add(Face.MakeSurfaceFromCurves(helices[^1], high));
                }
            }

            var end = Face.Make(Wire.MakePolygon(profile.Select(p => new Point3D(p.R, 0, centre + p.Z))));
            faces.Add(end);
            faces.Add(end.Moved(new Location(new Vector3D(0, 0, turns * pitch))));
            made = new Part(Solid.Make(Shell.Make(faces, 1e-6)));
        }
        catch (System.Exception e) when (e is System.InvalidOperationException or System.ArgumentException)
        {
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
                "Mend the thread's figures (a pitch is a small part of the diameter: M5's is 0.8 mm), or choose another Thread.");
        }

        if (allowance < 0)
        {
            return new Refused("swarf.thread-allowance", $"The Allowance can't be less than nothing: it is {F(allowance)} mm.",
                "Give an Allowance of 0 (the standard's own size) or more: 0.2 mm suits most printers.");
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
            ? $"Make the Allowance less than {F(depth)} mm; 0.2 mm, which suits most printers, fits this thread."
            : $"Make the Allowance less than {F(depth)} mm, and {F(System.Math.Floor(depth / 2 * 100) / 100)} mm or less for a thread that holds: a pitch this " +
              "fine leaves little to engage, so 0.2 mm is too much here, and a heat-set insert or a coarser thread holds better.";

    /// <summary>The warning of an allowance that leaves less than half the thread's depth to engage, or null.</summary>
    public static Finding? Shallow(string size, double major, double pitch, double allowance)
    {
        var depth = major - MinorOf(major, pitch);
        return allowance > depth / 2
            ? new Finding("swarf.thread-shallow",
                $"An Allowance of {F(allowance)} mm leaves less than half of {size}'s thread to engage: the thread's major and minor diameters differ by {F(depth)} mm.",
                $"For a thread that holds, make the Allowance {F(System.Math.Floor(depth / 2 * 100) / 100)} mm or less; for a small screw in a print, a heat-set insert holds better.")
            : null;
    }

    // A point in a hole's own frame (Z out of the material), in the world.
    private static Point3D At(Plane frame, double r, double angle, double z) =>
        frame.Origin + frame.XDir * (r * System.Math.Cos(angle)) + frame.YDir * (r * System.Math.Sin(angle)) + frame.ZDir * z;

    /// <summary>
    /// How deep the part is along a hole's axis from its start, first leaving it: probed down the axis in steps of a
    /// fraction of the pitch, then halved to a hundredth. A part that the axis runs out of and back into (a hollow) is
    /// measured to where it first leaves.
    /// </summary>
    public static double DepthAlong(Part target, Location start, double pitch, double most)
    {
        var frame = new Plane(start);
        var step = System.Math.Max(pitch / 4, 0.05);
        var inside = 0.0;
        for (var z = step; z <= most; z += step)
        {
            if (!target.IsInside(At(frame, 0, 0, -z)))
            {
                var outside = z;
                while (outside - inside > 0.005)
                {
                    var mid = (inside + outside) / 2;
                    if (target.IsInside(At(frame, 0, 0, -mid)))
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
    /// The tool that cuts a threaded hole, in the hole's own frame (Z out of the material, the hole going down from 0):
    /// the screw whose form is the internal thread's (each diameter the standard's and the allowance); a core filling the
    /// screw's middle; below a thread that stops short, a plain bore at the thread's minor diameter (a hair less) to the
    /// hole's depth. Through, the screw runs a pitch and a half past both ends, so its ends are out of the part.
    /// </summary>
    public static System.Collections.Generic.List<Shape> HoleTool(double major, double pitch, double allowance, double depth, bool through, double? threadDepth,
                                                                 bool leftHanded, double shift = 0)
    {
        var rMajor = (major + allowance) / 2;
        var rMinor = (MinorOf(major, pitch) + allowance) / 2;
        var wall = rMinor / 2;
        var core = (wall + rMinor) / 2;
        var bottom = ScrewBottom(depth, through, threadDepth, pitch, shift);
        var turns = TurnsReaching(bottom, 1.5 * pitch, pitch);
        var tools = new System.Collections.Generic.List<Shape> { Screw(rMajor, rMinor, pitch, wall, turns, bottom, leftHanded).Shape };
        var floor = through ? -depth - pitch / 2 : -depth;
        var coreBottom = bottom + 1.25 * pitch;
        tools.Add(new Cylinder(core, pitch / 2 - coreBottom, align: new Alignment(Align.Center, Align.Center, Align.Min)).Moved(new Location(new Vector3D(0, 0, coreBottom))).Shape);
        if (threadDepth is not null || !through)
        {
            // A plain bore below the thread, from inside the screw's last whole turn down to the hole's floor.
            // Its top a quarter pitch above the core's bottom, so the two share no face.
            var top = bottom + 1.5 * pitch;
            tools.Add(new Cylinder(rMinor - Hair, top - floor, align: new Alignment(Align.Center, Align.Center, Align.Min)).Moved(new Location(new Vector3D(0, 0, floor))).Shape);
        }

        return tools;
    }

    /// <summary>Where a hole's screw starts, its lowest point: the thread's depth, the hole's, or past a through hole's far
    /// end; moved by <paramref name="shift"/>, a fraction of a pitch, where Kerf couldn't cut it where it was.</summary>
    public static double ScrewBottom(double depth, bool through, double? threadDepth, double pitch, double shift) =>
        (threadDepth is { } t ? -t : through ? -depth - 1.5 * pitch : -depth) + shift;

    /// <summary>
    /// The shifts a hole's screw is tried at, in order: where it belongs, then a seventh and two sevenths of a pitch away
    /// (the sweep of the table, 22 November 2026: Kerf 0.9.0 fails some cuts, an M5 with no allowance through 10 mm among
    /// them, and makes them a little along). Up into the hole where it ends inside the part, so it never goes deeper than
    /// asked; down where it passes out of a through hole. A thread's phase round its axis is nobody's choice, so this changes
    /// nothing a maker asked for but, in a blind hole, its last fraction of a turn.
    /// </summary>
    public static double[] Shifts(double pitch, bool beyond) =>
        [0, (beyond ? -1 : 1) * pitch / 7, (beyond ? -2 : 2) * pitch / 7];

    /// <summary>
    /// A threaded hole's lead-in chamfer, in the hole's own frame: a 90° cone, a quarter pitch wider than the major
    /// diameter at the mouth, narrowing into the hole, so a screw finds the thread. Its tip is cut off inside the hole,
    /// clear of the screw's faces. It is cut after the thread, by a second cut: Kerf 0.9.0 can't cut the cone and the
    /// screw in one (the soak of the table, 22 November 2026: an invalid result at M3, as in every cone tried).
    /// </summary>
    public static Shape LeadIn(double major, double pitch, double allowance)
    {
        var rMajor = (major + allowance) / 2;
        var rMinor = (MinorOf(major, pitch) + allowance) / 2;
        var tip = rMinor * 0.625;
        var mouth = rMajor + pitch / 4;
        var low = -(mouth - tip);
        return new Cone(tip, mouth + pitch, pitch - low, align: new Alignment(Align.Center, Align.Center, Align.Min)).Moved(new Location(new Vector3D(0, 0, low))).Shape;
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
    /// bolt's own cylinder where it is narrower than the thread, whose crests are then its face.
    /// </summary>
    public static void Measure(Part before, Part after, Location at, double majorRadius, double minorRadius, double pitch, double bottom, double middle,
                               bool leftHanded, bool inside, int hole, double chamfer = double.NaN, double slope = 0, double within = double.PositiveInfinity)
    {
        // The middle no lower than the whole form's first turn.
        middle = System.Math.Max(middle, bottom + 2 * pitch);
        var frame = new Plane(at);
        // The pitch radius: half the pitch diameter's depth below the major.
        var pitchRadius = majorRadius - PitchDepth * pitch / 2;
        var wrong = new System.Collections.Generic.List<string>();
        var surface = (Shape)after.Shape;
        for (var k = 0; k < 4; k++)
        {
            var angle = k * System.Math.PI / 2;
            // Where the form's crest (the external thread's) is at this angle, nearest the middle: a pitch higher each turn.
            var turn = (leftHanded ? -angle : angle) / (2 * System.Math.PI) * pitch;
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
                if (z < bottom + 1.5 * pitch || chamfered || r > within || !before.IsInside(At(frame, side, angle, z)))
                {
                    continue;
                }

                if (surface.DistanceTo(At(frame, r, angle, z)) > SurfaceTolerance && !wrong.Contains(what))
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
    /// near the thread (the inside of a tube drilled across).
    /// </summary>
    public static System.Collections.Generic.List<int> ThinWalls(Part target, System.Collections.Generic.IReadOnlyList<Location> at, double majorRadius,
                                                                System.Collections.Generic.IReadOnlyList<(double From, double To)> spans)
    {
        var thin = new System.Collections.Generic.List<int>();
        var far = target.Shape.Bounds().Diagonal + 1;
        var reach = majorRadius + LeastWall;
        for (var n = 0; n < at.Count; n++)
        {
            var frame = new Plane(at[n]);
            var (from, to) = spans[n];
            if (to - from < 1e-6)
            {
                continue;
            }

            var along = (Shape)Edge.MakeLine(At(frame, 0, 0, from), At(frame, 0, 0, to));
            var line = (Shape)Edge.MakeLine(At(frame, 0, 0, far), At(frame, 0, 0, -far));
            var box = along.Bounds();
            foreach (var face in target.Faces())
            {
                var b = ((Shape)face).Bounds();
                if (b.Min.X > box.Max.X + reach || b.Max.X < box.Min.X - reach || b.Min.Y > box.Max.Y + reach || b.Max.Y < box.Min.Y - reach ||
                    b.Min.Z > box.Max.Z + reach || b.Max.Z < box.Min.Z - reach || ((Shape)face).DistanceTo(line) < 1e-6)
                {
                    continue;
                }

                if (((Shape)face).DistanceTo(along) < reach - 1e-9)
                {
                    thin.Add(n + 1);
                    break;
                }
            }
        }

        return thin;
    }

    /// <summary>Threaded holes, as the other Tapped cuts them, what it warns of kept as the exported code keeps warnings
    /// (<c>Warned</c>).</summary>
    public static Part Tapped(Part target, System.Collections.Generic.IReadOnlyList<Location> at, string size, double major, double pitch, double allowance,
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

    // A hole's tools cut at each place: all in one cut; or, where Kerf can't (the sweep of the table, 22 November 2026: a
    // left-hand blind thread four diameters deep, an M5 with no allowance through 10 mm), the screws first and the plain
    // bores after. Each result is checked by Kerf; only both failing is the node's error.
    private static Part CutInTurn(Part target, System.Collections.Generic.IReadOnlyList<Location> at, System.Collections.Generic.List<Shape> tools, string size)
    {
        System.Collections.Generic.List<Shape> Placed(System.Collections.Generic.IEnumerable<Shape> some) =>
            at.SelectMany(l => some.Select(t => (Shape)(l * new Part(t)).Shape)).ToList();
        var once = target.Subtract(Placed(tools));
        if (once.TryGetValue(out var all))
        {
            return all;
        }

        return Cut(Cut(target, Placed(tools.Take(1)), size), Placed(tools.Skip(1)), size);
    }

    // A cut of a thread's tools, Kerf's failure refused in the node's words with Kerf's own beside them.
    private static Part Cut(Part target, System.Collections.Generic.List<Shape> tools, string size)
    {
        var made = target.Subtract(tools);
        return made.TryGetValue(out var cut) ? cut
            : throw new Refused("swarf.thread-wrong", $"Kerf couldn't cut {size}'s thread into the target.",
                "Try another Allowance, or no Lead-in chamfer; if it persists, the thread can't be made here.")
            {
                Detail = string.Join(" ", made.Diagnostics.Where(d => d.IsError).Select(d => d.Message)),
            };
    }

    /// <summary>
    /// Threaded holes cut into a part at each place, as the Hole node cuts them: the thread's problems refused, the tool
    /// built and checked, the holes cut, and the result measured; what is warned of added to <paramref name="said"/>.
    /// Through, the thread runs to where the part ends along each hole's axis; to a depth, the hole goes that deep and the
    /// thread its Thread depth, or all of it.
    /// </summary>
    public static Part Tapped(Part target, System.Collections.Generic.IReadOnlyList<Location> at, string size, double major, double pitch, double allowance,
                              bool through, double depth, double? threadDepth, bool leftHanded, bool leadIn,
                              System.Collections.Generic.List<Finding> said)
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
        var most = target.Shape.Bounds().Diagonal + 1;
        var deep = through ? at.Select(l => DepthAlong(target, l, pitch, most)).ToList() : at.Select(_ => depth).ToList();
        if (threadDepth is { } given)
        {
            if (given < LeastTurns * pitch)
            {
                throw new Refused("swarf.thread-length", $"A thread {F(given)} mm deep is fewer than {LeastTurns} turns of {size}'s pitch, {F(pitch)} mm, and holds a screw by almost nothing.",
                    $"Make the Thread depth at least {F(LeastTurns * pitch)} mm, or choose Whole hole for Thread extent.");
            }

            var room = through ? deep.Min() : depth;
            if (given > room + 1e-9)
            {
                throw new Refused("swarf.thread-length",
                    $"The Thread depth, {F(given)} mm, is more than the hole is deep{(through ? " where the part is thinnest" : "")}, {F(room)} mm: a thread can't go past the end of its hole.",
                    through ? "Make the Thread depth less, or choose Whole hole for Thread extent." : "Make the Thread depth no more than the Depth, or make the hole deeper.");
            }
        }

        // Through, the screw passes the farthest the part reaches below any hole's start (its box, in the hole's frame), so
        // a part the axis leaves and enters again is threaded right through, as a plain hole goes through.
        var reach = through ? at.Max(l => -new Plane(l).ToLocalCoords(target.Shape).Bounds().Min.Z) : depth;
        var beyond = through && threadDepth is null;
        Part? cut = null;
        var shift = 0.0;
        Refused? failed = null;
        foreach (var tried in Shifts(pitch, beyond))
        {
            try
            {
                cut = CutInTurn(target, at, HoleTool(major, pitch, allowance, reach, through, threadDepth, leftHanded, tried), size);
                shift = tried;
                break;
            }
            catch (Refused refused) when (refused.Code == "swarf.thread-wrong")
            {
                failed ??= refused;
            }
        }

        if (cut is null)
        {
            throw failed!;
        }

        if (leadIn)
        {
            var cone = new Part(LeadIn(major, pitch, allowance));
            cut = Cut(cut, at.Select(l => (Shape)(l * cone).Shape).ToList(), size);
        }

        // The thread's middle, in each hole's frame: where it is measured.
        var rMajor = (major + allowance) / 2;
        var rMinor = (MinorOf(major, pitch) + allowance) / 2;
        var bottom = ScrewBottom(through ? reach : depth, through, threadDepth, pitch, shift);
        var spans = new System.Collections.Generic.List<(double From, double To)>();
        for (var n = 0; n < at.Count; n++)
        {
            var length = System.Math.Min(threadDepth ?? (through ? deep[n] : depth), through ? deep[n] : depth);
            spans.Add((-length + pitch, -pitch));
            var (coneTip, coneLow) = (rMinor * 0.625, -(rMajor + pitch / 4 - rMinor * 0.625));
            Measure(target, cut, at[n], rMajor, rMinor, pitch, bottom, -length / 2, leftHanded, inside: true, n + 1,
                leadIn ? coneTip - coneLow : double.NaN, leadIn ? 1 : 0);
        }

        var thin = ThinWalls(target, at, rMajor, spans);
        if (thin.Count > 0)
        {
            said.Add(new Finding("swarf.thread-wall",
                $"The part leaves less than {F(LeastWall)} mm round the thread of {(thin.Count == 1 ? $"hole {thin[0]}" : $"holes {string.Join(", ", thin)}")}: a wall " +
                "that thin may split when the screw is driven.",
                $"Move the hole further from the part's side, so its rim has {F(LeastWall)} mm of part beyond the thread's major diameter, " +
                $"{F(2 * rMajor)} mm; or choose a smaller Thread."));
        }

        return cut;
    }

    // The face's surface in its axis's frame (Z along the axis): a point at a radius, an angle and a height.
    private static Point3D OnAxis(Plane frame, double r, double angle, double z) => At(frame, r, angle, z);

    /// <summary>
    /// A thread cut on a cylindrical face of a solid, as the Thread node cuts it (a bolt, a stud, a bottle's neck): from
    /// the face's free end (where the solid ends just past it), for its whole length or <paramref name="length"/>, each
    /// diameter the standard's less the allowance, with a 45° chamfer at the free end so it starts in a nut. The face must
    /// go right round, with the solid inside it, about as wide as the thread (the crests are cut to the thread's major
    /// diameter: a face a little wider is turned down to it; one narrower gives flat crests, said). Where neither end is
    /// free (a thread between two shoulders), the thread stops a hair short of each. Checked as a hole's is.
    /// </summary>
    public static Part Threaded(Part target, ShapeList<Face> faces, string size, double major, double pitch, double allowance, double? length, bool leftHanded,
                                bool chamfer, System.Collections.Generic.List<Finding> said)
    {
        if (faces.Count != 1 || faces[0].GeomType != GeomType.Cylinder || faces[0].AxisOfRotation is not { } axis || faces[0].Radius is not { } radius)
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
        var frame = new Plane(axis);
        var box = frame.ToLocalCoords((Shape)faces[0]).Bounds();
        var (low, high) = (box.Min.Z, box.Max.Z);
        var hair = System.Math.Min(0.05, radius / 4);
        var middle = (low + high) / 2;
        for (var k = 0; k < 4; k++)
        {
            var angle = k * System.Math.PI / 2;
            if (!target.IsInside(OnAxis(frame, radius - hair, angle, middle)) || target.IsInside(OnAxis(frame, radius + hair, angle, middle)))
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
        bool Free(double z) => !target.IsInside(OnAxis(frame, radius - hair, 0, z));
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
                length is null ? "Thread a longer cylinder." : $"Make the Length at least {F(LeastTurns * pitch)} mm, or choose Whole face for Extent.");
        }

        if (t > available + 1e-9)
        {
            throw new Refused("swarf.thread-length", $"The Length, {F(t)} mm, is more than the face is long, {F(available)} mm.",
                "Make the Length no more than the face, or choose Whole face for Extent.");
        }

        // The thread's own frame: Z out of the solid at the end it starts from, as a hole's is.
        var origin = frame.Origin + frame.ZDir * (fromHigh ? high : low);
        var place = new Location(new Plane(origin, frame.XDir.ToVector(), fromHigh ? frame.ZDir.ToVector() : -frame.ZDir.ToVector()));
        const double clear = 0.01;
        var whole = t >= available - 1e-9;
        var bottom = whole ? (farFree ? -available - 1.5 * pitch : -available + clear) : -t;
        var wall = System.Math.Max(radius, rMajor) + pitch / 2;
        var turns = startFree ? TurnsReaching(bottom, 1.5 * pitch, pitch) : (int)System.Math.Floor((-clear - bottom) / pitch - 1 + 1e-9);
        if (turns < 1)
        {
            throw new Refused("swarf.thread-length", $"Between its two shoulders the face is too short for {size}'s thread.", "Thread a longer face.");
        }

        var screw = new Part(Screw(rMajor, rMinor, pitch, wall, turns, bottom, leftHanded).Shape);
        var cut = Cut(target, [(Shape)(place * screw).Shape], size);
        if (chamfer && startFree)
        {
            // A 45° chamfer from the root at the end, out past the crests: a ring of a triangle turned round the axis.
            var e = pitch / 4;
            var ring = Kerf.Modeling.Operations.Revolve(
                (Shape)Face.Make(Wire.MakePolygon([new Point3D(rMinor - e, 0, e), new Point3D(wall + e, 0, e), new Point3D(wall + e, 0, e - (wall + 2 * e - rMinor))])),
                Axis.Z, 360);
            if (!ring.TryGetValue(out var turned))
            {
                throw new Refused("swarf.thread-wrong", $"Kerf couldn't make {size}'s chamfer.", "Leave the Chamfered start off.");
            }

            cut = Cut(cut, [(Shape)(place * turned).Shape], size);
        }

        var span = whole ? available : t;
        Measure(target, cut, place, rMajor, rMinor, pitch, bottom, -span / 2, leftHanded, inside: false, 0,
            chamfer && startFree ? rMinor : double.NaN, chamfer && startFree ? -1 : 0, radius + 1e-9);
        // A tube threaded outside: the wall under the root.
        if (rMinor - LeastWall > 0 && Enumerable.Range(0, 16).Any(k => !target.IsInside(At(new Plane(place), rMinor - LeastWall, 2 * System.Math.PI * k / 16, -span / 2))))
        {
            said.Add(new Finding("swarf.thread-wall",
                $"The solid leaves less than {F(LeastWall)} mm inside the thread's root, {F(2 * rMinor)} mm across: a tube's wall that thin may split when a nut is tightened.",
                $"Make the bore inside it smaller, so {F(LeastWall)} mm of wall is left under the thread."));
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
