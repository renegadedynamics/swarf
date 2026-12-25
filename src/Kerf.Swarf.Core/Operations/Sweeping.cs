using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of a sweep through several sections, or turned to face a rail, as one piece of code, which the node runs and the
/// C# export writes into the class it exports (C9: it runs without Swarf), so the graph and the code can't disagree: what the
/// node refuses, the code refuses, with the same code. Between the markers only Kerf, System and LINQ are used, and every type
/// is written as the exported file's usings find it. A sweep of one profile with no rail needs none of this: it is Kerf's alone.
/// <para>
/// The sweep is Kerf's. What is Swarf's is what a maker didn't ask for: Kerf puts sections in order itself, runs on past the first
/// and the last of them to the path's ends (Kerf #116), swells or pinches between them (Kerf #115), leans the profile off the path where
/// the rail isn't beside it (Kerf #117), and leaves a crease where a loop closes (Kerf #121). Each is made right here, or refused, or said. Kerf 0.13.0 warns of most of it; Swarf refuses the first two, and makes a
/// sweep that strays again a stretch at a time. Holes are swept by themselves and cut out: Kerf 0.13.0 carries them too (Kerf #114), but along an
/// uneven path takes minutes over it or refuses.
/// </para>
/// </summary>
public static class Sweeping
{
    /// <summary>What a sweep is refused by where its sections aren't ones it can pass through.</summary>
    public const string Sections = "swarf.sweep-sections";

    /// <summary>A section that isn't on the path, or is off its line where the others are on it (a warning).</summary>
    public const string Aside = "swarf.sweep-section-off-path";

    /// <summary>Sections that aren't in the order the path meets them.</summary>
    public const string Order = "swarf.sweep-sections-order";

    /// <summary>A path longer than its sections reach.</summary>
    public const string Ends = "swarf.sweep-sections-ends";

    /// <summary>A sharp corner in the path of a sweep through several sections.</summary>
    public const string Corner = "swarf.sweep-sections-corner";

    /// <summary>Sections to be put on the path that weren't drawn level with XY, or were drawn at different heights.</summary>
    public const string Plane = "swarf.sweep-section-plane";

    /// <summary>The warning of a section left where it is that is drawn as if the rail, or facing an axis, didn't turn the profile.</summary>
    public const string TurnedBack = "swarf.sweep-section-unturned";

    /// <summary>Holes that can't be told apart from section to section, or that break out of the profile between them.</summary>
    public const string HolesLost = "swarf.sweep-holes";

    /// <summary>The warning of a sweep that swells or pinches between its sections.</summary>
    public const string Strays = "swarf.sweep-strays";

    /// <summary>The warning of a loop whose sides meet at a crease where it closes.</summary>
    public const string Crease = "swarf.sweep-crease";

    /// <summary>A rail given with an axis to keep facing: two answers to one question.</summary>
    public const string TwoFacings = "swarf.sweep-rail-and-facing";

    /// <summary>A rail that meets the path, where there is no way to face it.</summary>
    public const string RailMeets = "swarf.sweep-rail-meets-path";

    /// <summary>A rail that doesn't run beside the whole path.</summary>
    public const string RailShort = "swarf.sweep-rail-short";

    /// <summary>The warning of a rail that isn't quite beside the path, so that the profile leans.</summary>
    public const string RailLeans = "swarf.sweep-rail-leans";

    /// <summary>The warning of a rail so near the path somewhere that the profile spins round there.</summary>
    public const string RailSpins = "swarf.sweep-rail-spins";

    // <exported>
    // How near two places must be to be one, in millimetres, as a curve in space takes them.
    private const double Join = 1e-4;

    // How far from the path's ends the first and the last section may be and still be at them, in millimetres.
    private const double AtEnd = 1e-3;

    // How far a section may lean from square to the path, in degrees: past this it is as good as edge-on to it.
    private const double MostLean = 75;

    // How far off square to the path the way to the rail may be, in degrees, before it is said, as Kerf says a tilt; and before
    // the rail is more ahead than beside, and isn't one to face.
    private const double LeanSaid = 1, LeanRefused = 45;

    // How far past what the sections either side of it give a sweep may stray before it is said, as a share of what they give, at
    // each place round it. As Kerf says of a loft.
    private const double Stray = 0.05;

    /// <summary>Something to warn of: its code, what is so, and what to try.</summary>
    public sealed record Doubt(string Code, string Said, string Try);

    /// <summary>What a sweep made and what it met: Kerf's report, how far along the path each section is and how far it leans from
    /// square to it, how near and how far the rail is, and where it is nearest; whether the path closes; and whether it was made a stretch at a
    /// time, each reported by its own two sections.</summary>
    public sealed record Swept(Part Part, System.Collections.Generic.IReadOnlyList<Doubt> Doubts, SweepReport Report,
                               System.Collections.Generic.IReadOnlyList<(double At, double Lean)> Places, (double Nearest, double Furthest, double At)? Rail, bool Closed, bool Apart);

    /// <summary>The sweep as the exported code makes it before any target, its warnings kept (<see cref="Warned"/>).</summary>
    public static Part Made(Wire path, Sketch profile, System.Collections.Generic.IEnumerable<object>? further, bool placed, object? rail, Vector3D? up, SweepCorners corners)
    {
        var swept = Through(path, profile, further, placed, rail, up, corners);
        foreach (var doubt in swept.Doubts)
        {
            Warned.Add(doubt.Code, doubt.Said);
        }

        return swept.Part;
    }

    /// <summary>
    /// The profile, and any <paramref name="further"/> sections in order after it, swept along the path. <paramref name="placed"/>:
    /// the profile is put at the path's start and the rest spaced evenly along it, each turned as the sweep carries the profile;
    /// else each is where it lies, across the path. A <paramref name="rail"/> turns them to face it, or <paramref name="up"/>
    /// keeps them facing a way.
    /// </summary>
    public static Swept Through(Wire path, Sketch profile, System.Collections.Generic.IEnumerable<object>? further, bool placed, object? rail, Vector3D? up, SweepCorners corners)
    {
        if (rail is not null && up is not null)
        {
            throw new Refused("swarf.sweep-rail-and-facing", "The sweep has both a Rail and an axis to keep facing, and it can turn to only one of them.",
                "Choose Not given for the Rail or for Keep facing.");
        }

        var sections = SectionsOf(profile, further);
        sections = placed ? Level(sections) : sections;
        var route = new Route(path);
        if (sections.Count > 1 && route.Corner() is { } corner)
        {
            throw new Refused("swarf.sweep-sections-corner", $"The path has a sharp corner at {P(corner)}, and a sweep through several sections can't be carried round one.",
                "Round the path's corners: in a sketch, Round corners on it; or make the path a curve through points.");
        }

        var doubts = new System.Collections.Generic.List<Doubt>();
        double[] at = [0];
        if (sections.Count > 1 && !placed)
        {
            at = Found(ref route, sections, up, doubts);
        }
        else if (!placed && Checks.SweepOffPath(sections[0], path, up) is { } doubt)
        {
            doubts.Add(new Doubt("swarf.sweep-section-off-path", doubt.Said, doubt.Try));
        }

        var beside = rail is null ? null : Beside(route, rail);
        var frame = beside is not null ? ModelSweepFrame.Rail(beside.Wire) : up is { } way ? ModelSweepFrame.Up(way) : ModelSweepFrame.MinimalTwist;
        var frames = Frames(route, beside, up);
        if (placed)
        {
            at = [.. Enumerable.Range(0, sections.Count).Select(k => sections.Count == 1 ? 0 : route.Length * k / (route.Closed ? sections.Count : sections.Count - 1))];
            sections = [.. sections.Select((s, k) => frames(at[k]) * s)];
        }

        else if (beside is not null || up is not null)
        {
            Unturned(sections, route, at, frames, beside is not null ? "the Rail" : "the axis", doubts);
        }

        var options = new ModelSweepOptions { Frame = frame, Corners = corners, Multisection = sections.Count > 1, Tolerance = NearSweep.Nearness };
        var (part, report, apart) = sections.Count == 1 ? One(sections[0], route, options, up) : Several(sections, route, options, at, frames, beside, doubts);
        (double, double, double)? near = null;
        if (beside is not null)
        {
            Faced(route, beside, report, sections, doubts);
            near = (beside.Nearest, beside.Furthest, beside.NearestAt);
        }

        return new Swept(part, doubts, report, [.. sections.Select((s, k) => (at[k], sections.Count == 1 ? 0 : Lean(s, route, at[k])))], near, route.Closed, apart);
    }

    // ----- The sections

    // The profile and the sections after it, each a sketch of one face with as many holes as the rest; refused by its number.
    private static System.Collections.Generic.List<Sketch> SectionsOf(Sketch profile, System.Collections.Generic.IEnumerable<object>? further)
    {
        const string number = "The Sketch is section 1, and the list's sketches follow it in order.";
        var sections = new System.Collections.Generic.List<Sketch> { profile };
        foreach (var item in further ?? [])
        {
            sections.Add(item as Sketch ?? throw new Refused("swarf.sweep-sections", $"Section {sections.Count + 1} isn't a sketch, and a sweep passes only through sketches.", number));
        }

        if (further is not null && sections.Count == 1)
        {
            throw new Refused("swarf.sweep-sections", "There is no sketch among the Further sections: the list is empty, or what is in it is suppressed.", "Put a sketch in the list for each section after the first; or choose Not given for Further sections.");
        }

        for (var k = 0; k < sections.Count; k++)
        {
            var (faces, which) = (sections[k].Faces().Count, further is null ? "The Sketch" : $"Section {k + 1}");
            if (faces == 0)
            {
                throw new Refused("swarf.no-faces", $"{which} encloses nothing, so there is nothing to sweep there.", $"Close its outline.{(further is null ? "" : $" {number}")}");
            }

            if (faces > 1 && further is not null)
            {
                throw new Refused("swarf.sweep-sections", $"{which} has {faces} separate faces, and a sweep carries one from section to section.",
                    $"Draw each in a sketch of its own and make a sweep of each, joining them after. {number}");
            }
        }

        if (sections.Count == 1)
        {
            return sections;
        }

        var holes = sections.Select(s => s.Faces()[0].InnerWires().Count).ToList();
        var unlike = holes.FindIndex(h => h != holes[0]);
        return unlike < 0 ? sections : throw new Refused("swarf.sweep-holes",
            $"Section 1 has {Holes(holes[0])} and section {unlike + 1} has {Holes(holes[unlike])}, so a hole would have to start or stop part-way.",
            "Give every section the same number of holes; or sweep the outsides alone and cut the holes after.");

        static string Holes(int n) => n switch { 0 => "no hole", 1 => "one hole", _ => $"{n} holes" };
    }

    // The sections as drawn on XY, for being put on the path: a sketch has no plane of its own to be read from once it is made, so
    // one that isn't level can't be put there as drawn, and heights that differ (as a loft's sections are drawn) would mean nothing.
    // One height for them all means nothing either way, and is taken off.
    private static System.Collections.Generic.List<Sketch> Level(System.Collections.Generic.List<Sketch> sections)
    {
        const string leave = "or place each across the path where it belongs, and choose Where it is for Profile";
        string Which(int k) => sections.Count == 1 ? "The Sketch" : $"Section {k + 1}";
        var heights = sections.Select(s => s.Faces()[0].Center().Z).ToList();
        for (var k = 0; k < sections.Count; k++)
        {
            foreach (var face in sections[k].Faces())
            {
                // Only a lone profile may have several faces (SectionsOf), and all of them are to be at the path's start.
                if (System.Math.Abs(face.Center().Z - heights[k]) > Join && Off(Unit(face.NormalAt()), new Vector3D(0, 0, 1)) <= 0.01)
                {
                    throw new Refused("swarf.sweep-section-plane", $"{Which(k)} has faces at different heights, {F(heights[k])} mm and {F(face.Center().Z)} mm, and At the start puts them all at the path's start.",
                        $"Draw them all on XY, about the origin; {leave}.");
                }

                if (sections.Count > 1 && Unit(face.NormalAt()).Dot(Unit(sections[0].Faces()[0].NormalAt())) < 0)
                {
                    throw new Refused("swarf.sweep-section-plane", $"{Which(k)} faces the other way from section 1: one of them is drawn on the underside of XY.",
                        $"Draw both facing up; {leave}.");
                }

                if (Off(Unit(face.NormalAt()), new Vector3D(0, 0, 1)) is var lean && lean > 0.01)
                {
                    throw new Refused("swarf.sweep-section-plane", $"{Which(k)} is drawn on a plane {F(lean, 1)}° from level, and At the start takes a sketch as drawn on XY.",
                        $"Draw it on XY, about the origin; {leave}.");
                }
            }

            if (System.Math.Abs(heights[k] - heights[0]) > Join)
            {
                throw new Refused("swarf.sweep-section-plane", $"The sections are drawn at different heights, section 1 at {F(heights[0])} mm and section {k + 1} at {F(heights[k])} mm, " +
                    "and At the start spaces them along the path itself, so their heights would mean nothing.",
                    $"Draw them all on XY, about the origin; {leave}.");
            }
        }

        return [.. sections.Select(s => heights[0] == 0 ? s : Placement.Translation(new Vector3D(0, 0, -heights[0])) * s)];
    }

    // Where along the path each section lies, left where it is: refused where the path doesn't cross it, or not in this order.
    // Round a loop the first is where the sweep starts, so the path is started there.
    private static double[] Found(ref Route route, System.Collections.Generic.List<Sketch> sections, Vector3D? up, System.Collections.Generic.List<Doubt> doubts)
    {
        var at = new double[sections.Count];
        var off = new double[sections.Count];
        for (var k = 0; k < sections.Count; k++)
        {
            var face = sections[k].Faces()[0];
            var (centre, normal) = (face.Center(), Unit(face.NormalAt()));
            if (route.Crossing(centre, normal) is not { } crossed)
            {
                throw new Refused("swarf.sweep-section-off-path", $"Section {k + 1} isn't on the path: the path never crosses the plane it is drawn on, at {P(centre)}.",
                    "Place it across the path, on a plane the path passes through; or choose At the start for Profile, which puts every section on the path.");
            }

            at[k] = crossed;
            var (point, along) = route.At(crossed);
            if (Off(normal, along) > MostLean)
            {
                throw new Refused("swarf.sweep-section-off-path", $"Section {k + 1} lies along the path at {P(point)}, not across it: it leans {F(Off(normal, along), 1)}° from square to it.",
                    "Turn it to face along the path; or choose At the start for Profile, which turns every section to.");
            }

            // At an open path's end it was plainly placed so; between them, a lean leaves the solid thinner across the path than was drawn.
            if ((route.Closed || (crossed > AtEnd && crossed < route.Length - AtEnd)) && Checks.SweepHeading(along, normal, up) is var lean && lean > Checks.LeanUnsaid)
            {
                doubts.Add(new Doubt("swarf.sweep-section-off-path", $"Section {k + 1} isn't square to the path at {P(point)}: it leans {F(lean, 1)}° from square, so the solid is thinner across the path there than the section drawn.",
                    "Turn it to lie square across the path; or choose At the start for Profile, which turns every section to."));
            }

            off[k] = Outside(face, point);
        }

        if (off.Any(d => d < Join) && System.Array.FindIndex(off, d => d >= Join) is >= 0 and var aside)
        {
            doubts.Add(new Doubt("swarf.sweep-section-off-path",
                $"The path passes {F(off[aside])} mm outside section {aside + 1}, though it runs through section {System.Array.FindIndex(off, d => d < Join) + 1}: the sweep goes off to one side of the path to reach it.",
                "If that isn't meant, move the section onto the path."));
        }

        if (route.Closed)
        {
            var first = at[0];
            if (first > AtEnd && first < route.Length - AtEnd)
            {
                route = route.From(first);
            }

            var length = route.Length;
            at = [.. at.Select(s => s - first < -AtEnd ? s - first + length : System.Math.Max(s - first, 0))];
        }

        string Where(int k) => $"section {k + 1} is {F(at[k])} mm along it";
        const string swap = "Put the list's sketches in the order the path meets them, from its start.";
        for (var k = 1; k < at.Length; k++)
        {
            if (System.Math.Abs(at[k] - at[k - 1]) <= AtEnd || route.Closed && route.Length - at[k] <= AtEnd)
            {
                var same = System.Math.Abs(at[k] - at[k - 1]) <= AtEnd ? k - 1 : 0;
                throw new Refused("swarf.sweep-sections-order", $"Sections {same + 1} and {k + 1} are at one place on the path, {F(at[same])} mm along it.",
                    route.Closed && same == 0 ? "Take the later one out: round a loop the sweep comes back to its first section by itself." : "Move one of them along the path, or take it out.");
            }

            if (at[k] < at[k - 1])
            {
                var back = !route.Closed && Enumerable.Range(1, at.Length - 1).All(j => at[j] < at[j - 1]);
                throw new Refused("swarf.sweep-sections-order", $"The sections aren't in order along the path: {Where(k - 1)}, and {Where(k)}.",
                    back ? "They run from the path's end to its start: turn the path round, or put them the other way about." : swap);
            }
        }

        if (!route.Closed && (at[0] > AtEnd || route.Length - at[^1] > AtEnd))
        {
            var early = at[0] > AtEnd;
            throw new Refused("swarf.sweep-sections-ends", early
                    ? $"The path starts {F(at[0])} mm before the first section, at {P(route.At(0).Point)}, with nothing to say what shape it has there."
                    : $"The path runs on {F(route.Length - at[^1])} mm past the last section, to {P(route.At(route.Length).Point)}, with nothing to say what shape it has there.",
                $"Put a section at the path's {(early ? "start" : "end")}, or {(early ? "start" : "end")} the path at the {(early ? "first" : "last")} section.");
        }

        return at;
    }

    // Left where they are, sections must be drawn turned as the rail (or the axis to face) turns the profile between them. One drawn
    // as if nothing turned it is a shape Kerf takes as meant, so the sweep twists back on its way there, its holes to one another's
    // places: warned of where a section fits the one before it so, and doesn't as the sweep carries it.
    private static void Unturned(System.Collections.Generic.List<Sketch> sections, Route route, double[] at, System.Func<double, Placement> frames, string faced, System.Collections.Generic.List<Doubt> doubts)
    {
        var plain = Frames(route, null, null);
        double Turned(int k)
        {
            var (there, x) = (plain(at[k]).Frame, frames(at[k]).Frame.XDirection.ToVector());
            return System.Math.Atan2(x.Dot(there.YDirection.ToVector()), x.Dot(there.XDirection.ToVector()));
        }

        System.Collections.Generic.List<System.Collections.Generic.List<(double Mark, Point3D Point)>> Drawn(int k)
        {
            var face = frames(at[k]).Inverted() * sections[k].Faces()[0];
            return [.. face.InnerWires().Prepend(Warned.Value(face.OuterWire())).Select(w => Rings.Outline(w))];
        }

        for (var k = 1; k < sections.Count; k++)
        {
            var by = System.Math.IEEERemainder(Turned(k) - Turned(k - 1), 2 * System.Math.PI);
            if (System.Math.Abs(by) < 5 * System.Math.PI / 180)
            {
                continue;
            }

            var (one, other) = (Drawn(k - 1), Drawn(k));
            var size = System.Math.Sqrt(sections[k].Faces()[0].Area);
            var grown = size / System.Math.Sqrt(sections[k - 1].Faces()[0].Area);
            double Unlike(double turn)
            {
                var (cos, sin) = (grown * System.Math.Cos(turn), grown * System.Math.Sin(turn));
                return one.SelectMany(w => w).Max(p => other.Min(w => Rings.MarkOf(w, new Point3D(p.Point.X * cos - p.Point.Y * sin, p.Point.X * sin + p.Point.Y * cos, p.Point.Z)).Away)) / size;
            }

            if (Unlike(0) is var carried && carried > Stray && Unlike(-by) < carried / 2)
            {
                var degrees = F(System.Math.Abs(by) * 180 / System.Math.PI, 0);
                doubts.Add(new Doubt("swarf.sweep-section-unturned", $"Section {k + 1} is drawn the same way round as section {k}, but facing {faced} turns the profile {degrees}° between them, so the sweep twists back on the way{(sections[k].Faces()[0].InnerWires().Count > 0 ? ", and a hole may run to another hole's place" : "")}.",
                    $"Turn section {k + 1} by {degrees}° about the path, as {faced} turns the profile there; or choose At the start for Profile, which turns each section for you."));
            }
        }
    }

    // How far a point in a face's plane is outside its outline; 0 within it, a hole in it or not. Only a warning hangs on it, so
    // the distance found does, proved the least or not.
    private static double Outside(Face face, Point3D point) =>
        Checks.Measured(Kerf.Construction.ShapeFactory.VertexAt(point), Filled(Warned.Value(face.OuterWire()))).Found;

    private static Face Filled(Wire outline) => Warned.Value(Kerf.Construction.ShapeFactory.FromWire(outline, planarOnly: true, fix: true));

    private static double Lean(Sketch section, Route route, double at) => Off(Unit(section.Faces()[0].NormalAt()), route.At(at).Along);

    // The angle between two lines, in degrees, whichever way along each.
    private static double Off(Vector3D a, Vector3D b) => System.Math.Atan2(a.Cross(b).Magnitude, System.Math.Abs(a.Dot(b))) * 180 / System.Math.PI;

    // ----- Where each section goes, put on the path

    // The frame the sweep carries the profile in, at a distance along the path: across it, and turned as the sweep turns it.
    private static System.Func<double, Placement> Frames(Route route, Track? rail, Vector3D? up)
    {
        if (rail is not null)
        {
            return s =>
            {
                var (point, along) = route.At(s);
                return Placement.FromFrame(Frame3D.At(point, Square(rail.At(s / route.Length) - point, along), along));
            };
        }

        Placement Start(CurveFrameMode mode, double part) => route.Path.PlacementAt(part, frameMode: mode);
        if (up is not { } way)
        {
            // Round a loop the frame comes back turned, and Kerf spreads that turn evenly along it, back the other way.
            var closing = route.Closed
                ? Warned.Value(Kerf.Construction.Sweeps.PathFrames(route.Path, new Kerf.Construction.SweepOptions { Frame = Kerf.Construction.SweepFrame.MinimalTwist }, 1)).ClosingTwist?.Radians ?? 0
                : 0;
            return s => Start(CurveFrameMode.MinimalTwist, s / route.Length) * Placement.Rotation(Axis3D.ZAxis, Angle.FromRadians(-closing * s / route.Length));
        }

        // Kept facing an axis: it keeps its attitude to it, turning only about it, so where the path's slope changes it leans, as
        // the sweep of one profile does.
        var up1 = Unit(way);
        Placement? Upright(double s)
        {
            var (point, along) = route.At(s);
            var level = up1.Cross(along);
            // Along the axis there is no such attitude: Kerf refuses the sweep, saying so.
            return level.Magnitude > 1e-9 ? Placement.FromFrame(Frame3D.At(point, level, level.Cross(up1))) : null;
        }

        var start = Start(CurveFrameMode.Frenet, 0);
        var back = Upright(0)?.Inverted();
        return s => s > 0 && back is { } first && Upright(s) is { } there ? there * first * start : s > 0 ? Start(CurveFrameMode.Frenet, s / route.Length) : start;
    }

    // ----- The sweep

    private static (Part, SweepReport, bool) One(Sketch profile, Route route, ModelSweepOptions options, Vector3D? up)
    {
        var swept = Warned.Value(NearSweep.Made(profile, route.Path, options, up));
        return (swept.Shape, swept.Report, false);
    }

    private const string Mend = "Add a section where it strays, space the sections more evenly, or change less from one to the next.";

    // One solid through every section, given without its holes: each is swept as the outsides are, and cut out.
    private static (Part, SweepReport, bool) Several(System.Collections.Generic.List<Sketch> sections, Route route, ModelSweepOptions options, double[] at,
                                               System.Func<double, Placement> frames, Track? beside, System.Collections.Generic.List<Doubt> doubts)
    {
        var hair = System.Math.Max(1e-9, 1e-12 * route.Length); // far less than anything made could show
        var drawn = HolesOf(sections, frames, at).Prepend([.. sections.Select(s => Filled(Warned.Value(s.Faces()[0].OuterWire())))]).ToList();
        double[] places = route.Closed ? [.. at, route.Length] : at;
        var straight = places.Length == 2; // from the one to the other, with nothing to swing past
        var (made, report) = ((System.Collections.Generic.List<Part>)[], default(SweepReport)!);
        // What Kerf warns of the sweep that is kept, and of none that is made and put aside.
        var warned = new System.Collections.Generic.List<global::Kerf.Diagnostic>();
        foreach (var chain in drawn)
        {
            if (Tried(chain, route, options, again: true) is not { } one)
            {
                break;
            }

            warned.AddRange(one.Kerfs);
            report = made.Count == 0 ? one.Report : report;
            made.Add(one.Part);
        }

        // Kerf joins the sections in one smooth curve, which may swing past them, or fold through itself where they are thin. Where
        // that isn't the way that keeps between them, each stretch from one to the next is made by itself, with sections between
        // that say the way. What is drawn joins to what is read from what Kerf made of it: of each stretch alone, where it can't make all.
        var whole = made.Count == drawn.Count;
        var alone = whole || straight ? null : Stretches(null);
        if (!whole && alone is null)
        {
            _ = Warned.Value(global::Kerf.Modeling.Operations.Sweep(drawn[made.Count], route.Path, options)); // refused, as it was above, in Kerf's words
        }

        var seen = alone?.Seen ?? new Seen([.. Enumerable.Repeat(made.Select((m, i) => new Rings(m, drawn[i], route, at, frames)).ToList(), places.Length - 1)], new double[places.Length]);
        var (part, cut) = alone is { } a ? (a.Whole, a.Holes) : (made[0], made[1..]);
        report = alone?.Report ?? report;
        warned = alone?.Kerfs ?? warned;
        if (seen.Read && !straight)
        {
            var held = new Held(seen, places, route.Closed);
            if (!whole || !held.Is(seen))
            {
                if (Stretches(held) is { } stretches)
                {
                    (part, cut, seen, whole, warned) = (stretches.Whole, stretches.Holes, stretches.Seen, false, stretches.Kerfs);
                }

                if (seen.Read)
                {
                    Looked(held, seen, whole && route.Closed, at, doubts);
                }
            }
        }

        Warned.Keep(warned);
        if (seen.Read)
        {
            Placed(s => seen.At(Enumerable.Range(0, places.Length - 1).Last(k => places[k] <= s), s), route, at);
            Turned(seen, places, at.Length, doubts);
        }
        else
        {
            doubts.Add(new Doubt("swarf.sweep-strays", "What the sweep does between its sections couldn't be measured, so nothing says whether it swells or pinches there.", "Look at it closely between the sections; add a section where it isn't as you want it."));
        }

        if (cut.Count == 0)
        {
            return (part, report, alone is not null);
        }

        // All at once: one after another, each takes as long as the last (27 s for four along a helix of three turns, for 5).
        var left = part.Volume - cut.Sum(h => h.Volume);
        part = Warned.Value(part.Subtract(cut.Cast<IShape>()));

        // A hole that is inside the outside all the way, and clear of the others, takes exactly its own volume.
        if (System.Math.Abs(part.Volume - left) > 1e-6 * System.Math.Max(System.Math.Abs(left), part.Volume) || part.Solids().Count != 1)
        {
            throw new Refused("swarf.sweep-holes", "Between the sections a hole breaks out of the profile, or runs into another, so the sweep would have a gap in its side.",
                "Leave more wall round the holes, or add a section where they come too close.");
        }

        return (part, report, alone is not null);

        // The sweep a stretch at a time: whole, each hole's stretches, and the outlines of each. Straight from section to section; or on
        // the way `held` says, where a cubic through four places is the way itself. Round a loop that nothing else turns, Kerf's frame
        // along a stretch hasn't the turn that closes the loop, and takes a few more to follow it. Null where Kerf can't make one, or
        // they don't join.
        (Part Whole, System.Collections.Generic.List<Part> Holes, Seen Seen, SweepReport Report, System.Collections.Generic.List<global::Kerf.Diagnostic> Kerfs)? Stretches(Held? held)
        {
            var kerfs = new System.Collections.Generic.List<global::Kerf.Diagnostic>();
            var pieces = route.Closed && beside is null && options.Frame == ModelSweepFrame.MinimalTwist ? 6 : 3;
            var (solids, read, said) = (new System.Collections.Generic.List<System.Collections.Generic.List<Part>>(), new System.Collections.Generic.List<System.Collections.Generic.List<Rings>>(), new System.Collections.Generic.List<(double From, SweepReport Report)>());
            for (var k = 0; k + 1 < places.Length; k++)
            {
                var (from, stretch) = (places[k], route.Piece(places[k], places[k + 1]));
                var along = beside is null ? options : options with { Frame = ModelSweepFrame.Rail(beside.Piece(from / route.Length, places[k + 1] / route.Length)) };
                solids.Add([]);
                read.Add([]);
                for (var i = 0; i < drawn.Count; i++)
                {
                    // Each a hair inside the stretch: past its end by what rounding leaves, Kerf can't face a rail there.
                    Face Inside(int n, double by) => (Face)(Placement.Translation(route.At(places[n]).Along * (by - (n % at.Length == 0 && route.Closed ? hair : 0))) * drawn[i][n % at.Length]);
                    Face[] ends = [Inside(k, hair), Inside(k + 1, -hair)];
                    ends = held is null ? ends : [held.Divided(ends[0], i, k), held.Divided(ends[1], i, k + 1)];
                    if (Tried(held is null ? ends : [ends[0], .. held.More(i, k, pieces), ends[1]], stretch, along) is not { } one)
                    {
                        return null;
                    }

                    kerfs.AddRange(one.Kerfs);
                    if (i == 0)
                    {
                        said.Add((from, one.Report));
                    }

                    solids[k].Add(one.Part);
                    // Marked on from the stretch before, or as what was drawn was.
                    var marked = held is not null ? held.Outlined(i, k) : k > 0 ? read[k - 1][i].Outlined(places[k] - places[k - 1]) : null;
                    read[k].Add(new Rings(one.Part, ends, stretch, [0, stretch.Length], s => frames(from + s), marked));
                }
            }

            var joined = Warned.Kept(solids[0][0].Add(solids.Skip(1).Select(s => (IShape)s[0])));
            return joined.IsSuccess && joined.Value.Solids().Count == 1 && System.Math.Abs(joined.Value.Volume / solids.Sum(s => s[0].Volume) - 1) < 1e-5
                ? (joined.Value, [.. solids.SelectMany(s => s.Skip(1))], new Seen(read, places), Together(said), kerfs) : null;
        }

        // What Kerf says of each stretch, as one of them all: the worst bend of any; and how far the profile turns and tilts from the start, which
        // a stretch counts from its own, from a sweep of the first section alone. Where that can't be made, the most the stretches can add up to.
        SweepReport Together(System.Collections.Generic.List<(double From, SweepReport Report)> said)
        {
            var (from, bend) = said.MaxBy(s => s.Report.TightestRatio);
            var tilted = said.MaxBy(s => s.Report.LargestTilt.Degrees).Report;
            var one = global::Kerf.Modeling.Operations.Sweep([drawn[0][0]], route.Path, options with { Multisection = false });
            var all = one.IsSuccess ? one.Value.Report : tilted with { LargestTwist = Angle.FromDegrees(said.Sum(s => s.Report.LargestTwist.Degrees)) };
            return all with { TightestRatio = bend.TightestRatio, TightestRadius = bend.TightestRadius, TightestExtent = bend.TightestExtent, TightestAt = from + bend.TightestAt, TightestPoint = bend.TightestPoint };
        }
    }

    /// <summary>The outlines of what was made, the outside's and each hole's: those of each stretch from section to section, and how far along
    /// the path what they were read from starts.</summary>
    private sealed class Seen(System.Collections.Generic.List<System.Collections.Generic.List<Rings>> stretches, double[] from)
    {
        public bool Read => stretches.All(k => k.All(r => r.Read));

        /// <summary>Them all, a distance along the path, in the stretch after a section.</summary>
        public System.Collections.Generic.List<Ring> At(int k, double s) => [.. stretches[k].Select(r => r.At(s - from[k]))];

        public Rings Of(int ring, int k) => stretches[k][ring];

        public double Along(int k, double s) => s - from[k];
    }

    // The same, or nothing where Kerf can't make it; a bug of Kerf's is said as one. What Kerf warns is given with it, for
    // whoever keeps it to say.
    private static (Part Part, SweepReport Report, System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> Kerfs)? Tried(System.Collections.Generic.IReadOnlyList<Face> sections, Route route, ModelSweepOptions options, bool again = false)
    {
        // All of it at once, asked again where Kerf says it folds; a stretch of it only as it is, as many are tried.
        var swept = again ? NearSweep.Through(sections, route.Path, options)
            : global::Kerf.Modeling.Operations.Sweep(sections, route.Path, options);
        // <not-exported>
        Values.Explain.IsSweeps(swept.Diagnostics);
        // </not-exported>
        if (!swept.TryGetValue(out var made))
        {
            return swept.Diagnostics.Any(d => d.Code.Value == "kerf.engine-fault") ? throw new KerfRefused(swept.Diagnostics) : null;
        }

        return (new Part(((ModelShape)made.Shape).Solids()), made.Report, swept.Diagnostics);
    }

    // Each hole through the sections, filled, the same hole in each told by where it is in the profile, never by the order it was
    // drawn: the one nearest where the hole was in the section before, and it nearest to no other. Where it was is in the frame the
    // sweep itself carries the profile in, so a hole a rail turns half-way round the path is still the same hole.
    private static System.Collections.Generic.List<System.Collections.Generic.List<Face>> HolesOf(System.Collections.Generic.List<Sketch> sections, System.Func<double, Placement> frames, double[] at)
    {
        var count = sections[0].Faces()[0].InnerWires().Count;
        if (count == 0)
        {
            return [];
        }

        System.Collections.Generic.List<(Face Face, Point3D Centre)> In(int k)
        {
            var back = frames(at[k]).Inverted();
            return [.. sections[k].Faces()[0].InnerWires().Select(Filled).Select(f => (f, (back * f).Center()))];
        }

        var now = In(0);
        var holes = now.Select(h => new System.Collections.Generic.List<Face> { h.Face }).ToList();
        for (var k = 1; k < sections.Count; k++)
        {
            var next = In(k);
            var nearest = now.Select(h => Nearest(next, h.Centre)).ToList();
            if (nearest.Distinct().Count() < count || Enumerable.Range(0, count).Any(h => Nearest(now, next[nearest[h]].Centre) != h))
            {
                throw new Refused("swarf.sweep-holes", $"Which hole of section {k + 1} carries on which of section {k} can't be told: two of them are nearest the same one.",
                    "Draw each hole near where it is in the section before, or add a section between them.");
            }

            now = [.. nearest.Select(n => next[n])];
            for (var h = 0; h < count; h++)
            {
                holes[h].Add(now[h].Face);
            }
        }

        return holes;

        static int Nearest(System.Collections.Generic.List<(Face Face, Point3D Centre)> of, Point3D to) =>
            Enumerable.Range(0, of.Count).MinBy(n => of[n].Centre.DistanceTo(to));
    }

    // ----- What it did between its sections

    // The proof, on the solid, that each hole is its own all the way: Kerf puts every hole of a place somewhere between where its
    // sections have it, by the same shares for each. Were one joined to another's place, or carried in another frame than it was
    // matched in, no shares would do.
    private static void Placed(System.Func<double, System.Collections.Generic.List<Ring>> across, Route route, double[] at)
    {
        var holes = across(0).Count - 1;
        if (holes < 2)
        {
            return;
        }

        // The ways the holes' middles go from section to section, each square to those before it.
        static double[] Centres(System.Collections.Generic.IEnumerable<Ring> rings) => [.. rings.Skip(1).SelectMany(r => new[] { r.X, r.Y })];
        var ways = new System.Collections.Generic.List<double[]>();
        double[] Less(double[] of) => ways.Aggregate(of, (left, way) => left.Zip(way, (a, b) => a * b).Sum() is var along ? [.. left.Zip(way, (a, b) => a - along * b)] : left);
        foreach (var way in at.Select(a => Centres(across(a))).Append([.. Enumerable.Range(0, 2 * holes).Select(n => 1.0 - n % 2)]).Append([.. Enumerable.Range(0, 2 * holes).Select(n => (double)(n % 2))]))
        {
            var left = Less(way);
            var size = System.Math.Sqrt(left.Sum(x => x * x));
            if (size > 1e-6 * System.Math.Sqrt(way.Sum(x => x * x)))
            {
                ways.Add([.. left.Select(x => x / size)]);
            }
        }

        for (var n = 1; n < 16 * at.Length; n++)
        {
            var s = route.Length * n / (16 * at.Length);
            var here = across(s);
            var off = Less(Centres(here)).Max(System.Math.Abs);
            var apart = Enumerable.Range(1, holes).SelectMany(i => Enumerable.Range(1, i - 1).Select(j => System.Math.Sqrt(System.Math.Pow(here[i].X - here[j].X, 2) + System.Math.Pow(here[i].Y - here[j].Y, 2)))).Min();
            if (off > 0.1 * apart)
            {
                throw new Refused("swarf.sweep-holes", $"Near {P(route.At(s).Point)} the holes aren't where their sections put them, by {F(off, 2)} mm, so which is which can't be sure.",
                    "Sweep the outside alone, and cut each hole after with a sweep of its own along the same path.");
            }
        }
    }

    // What was made is held to the rule it was made by, in the solid itself: nothing past its sections is let by without a word.
    private static void Looked(Held held, Seen seen, bool creased, double[] at, System.Collections.Generic.List<Doubt> doubts)
    {
        foreach (var (k, said) in held.Strays(seen))
        {
            doubts.Add(new Doubt("swarf.sweep-strays", $"Between {(k + 1 < at.Length ? $"sections {k + 1} and {k + 2}" : $"section {k + 1} and the first again")} {said}.", Mend));
        }

        if (creased && seen.Of(0, 0).Crease() is var crease && crease > 5)
        {
            doubts.Add(new Doubt("swarf.sweep-crease", $"Where the loop closes, at the first section, the sides meet at a crease of about {F(crease, 0)}°: Kerf doesn't smooth the join.",
                "Start the loop where the shape changes least: put two like sections either side of the first, near it. Or start it where a crease won't show."));
        }
    }

    // A section that fits the one before it only once turned is meant as a twist, and the straight blend between the two, which is all
    // the rule above holds a sweep to, isn't one: each place goes straight to one in the next section, across the turn. A little of
    // that draws the profile in; more, and each corner goes to another corner, so a slim bar swells through a square on the way.
    private static void Turned(Seen seen, double[] places, int sections, System.Collections.Generic.List<Doubt> doubts)
    {
        const int looks = 16;
        for (var k = 0; k + 1 < places.Length; k++)
        {
            var (one, other) = (seen.At(k, places[k]), seen.At(k, places[k + 1]));
            var worst = (By: Stray, Ring: -1, At: 0.0, Larger: false);
            for (var n = 1; n < looks; n++)
            {
                var s = places[k] + (places[k + 1] - places[k]) * n / looks;
                var here = seen.At(k, s);
                for (var i = 0; i < here.Count; i++)
                {
                    var (least, most) = (System.Math.Min(one[i].Area, other[i].Area), System.Math.Max(one[i].Area, other[i].Area));
                    var by = System.Math.Max(here[i].Area / most - 1, 1 - here[i].Area / least);
                    // The outside's is said where a hole's is as much.
                    worst = by > worst.By + (worst.Ring < 0 ? 0 : 1e-6) ? (by, i, s, here[i].Area > most) : worst;
                }
            }

            if (worst.Ring < 0 || one[worst.Ring].TurnTo(other[worst.Ring], Stray) is not { } turn)
            {
                continue;
            }

            var (next, middle) = (k + 1 < sections ? k + 2 : 1, seen.At(k, worst.At)[0]);
            var what = worst.Ring == 0 ? "Section" : "A hole in section";
            var place = P(seen.Of(0, k).Placing(seen.Along(k, worst.At), middle.Plane)(middle.X, middle.Y));
            doubts.Add(new Doubt("swarf.sweep-strays",
                $"{what} {next} is turned about {F(turn, 0)}° from section {k + 1}, and the sweep goes straight from one to the other, not round with the turn: near {place} {(worst.Ring == 0 ? "its cross-section" : "the hole")} is {F(worst.By * 100, 0)}% {(worst.Larger ? "larger" : "smaller")} than at either.",
                "If a twist is meant, put more sections between them, each turned about 15° further than the last."));
        }
    }

    /// <summary>
    /// The way through three sections or more, or round a loop, that keeps between them. Each place on an outline goes from section to
    /// section along a cubic, whose slope at each section is that of the smooth curve through them all, less by one share for the
    /// whole of that section. With no slope left at two sections all between them is a straight blend of the two, the same shares for
    /// every place, as a sweep of two is: so there is always a share that holds, and the least is taken off that does. What holds is
    /// one rule: of any two places on the outlines, holes and all, how far apart they are stays within what the straight way from
    /// the one section to the other has. So no wall, web, neck or gap closes or opens past its sections, at whatever angle it lies.
    /// </summary>
    private sealed class Held
    {
        private const double Within = 0.01; // how far past what they give is still as they give it
        private readonly Seen _seen;
        private readonly double[] _places;
        private readonly double[][] _slopes; // each section's slope, as shares of every section's place
        private readonly double[] _shares;
        private readonly System.Collections.Generic.List<System.Collections.Generic.List<Ring>> _drawn; // each section's outlines, the first again at a loop's end
        private readonly (int Ring, double Mark, int Next)[] _spots;
        private readonly double[][] _x, _y; // each section's places
        private readonly int _sections;

        public Held(Seen seen, double[] places, bool closed)
        {
            (_seen, _places) = (seen, places);
            _sections = closed ? places.Length - 1 : places.Length;
            _drawn = [.. places.Select((s, k) => seen.At(System.Math.Min(k, places.Length - 2), s))];
            _slopes = Slopes(closed);
            _spots = Spots();
            (_x, _y) = ([.. _drawn.Select(d => On(d, p => p.X))], [.. _drawn.Select(d => On(d, p => p.Y))]);
            _shares = [.. Enumerable.Repeat(1.0, _sections)];
            Hold();
        }

        private double[] On(System.Collections.Generic.List<Ring> rings, System.Func<(double X, double Y), double> of) => [.. _spots.Select(s => of(rings[s.Ring].On(s.Mark)))];

        // Each section's slope in the smooth curve through them all, the same from either side: round a loop, right round it; else the
        // curve whose first two stretches, and last two, are one cubic, which through three is a parabola, as Kerf's own is.
        private double[][] Slopes(bool closed)
        {
            var (n, h) = (_sections, _places.Skip(1).Zip(_places, (b, a) => b - a).ToArray());
            var rows = new double[n][];
            for (var k = 0; k < n; k++)
            {
                // The unknown slopes, then what they are worth in places.
                var row = rows[k] = new double[2 * n];
                void Rise(int stretch, double by) // `by` times how steep a stretch is
                {
                    row[n + (stretch + 1) % n] += by / h[stretch];
                    row[n + stretch] -= by / h[stretch];
                }

                if (!closed && k == 0 && n == 3)
                {
                    (row[0], row[1]) = (1, 1);
                    Rise(0, 2);
                }
                else if (!closed && (k == 0 || k == n - 1))
                {
                    var (a, b) = k == 0 ? (0, 1) : (n - 2, n - 3);
                    var (first, second, third) = k == 0 ? (0, 1, 2) : (n - 1, n - 2, n - 3);
                    if (n == 3)
                    {
                        (row[2], row[1]) = (1, 1);
                        Rise(1, 2);
                        continue;
                    }

                    row[first] = 1 / (h[a] * h[a]);
                    row[second] = 1 / (h[a] * h[a]) - 1 / (h[b] * h[b]);
                    row[third] = -1 / (h[b] * h[b]);
                    Rise(a, 2 / (h[a] * h[a]));
                    Rise(b, -2 / (h[b] * h[b]));
                }
                else
                {
                    var (before, after) = ((k + n - 1) % n, k);
                    row[before] += 1 / h[before];
                    row[k] += 2 / h[before] + 2 / h[after];
                    row[(k + 1) % n] += 1 / h[after];
                    Rise(before, 3 / h[before]);
                    Rise(after, 3 / h[after]);
                }
            }

            Solved(rows);
            return [.. rows.Select(r => r[n..])];
        }

        // Places round each outline to hold: every corner, and between them as far as it turns 15 degrees or runs a fiftieth of its
        // way round, in whichever section does so soonest, so a small round slot in a long plate has as many as it needs.
        private (int, double, int)[] Spots()
        {
            var spots = new System.Collections.Generic.List<(int, double, int)>();
            for (var i = 0; i < _drawn[0].Count; i++)
            {
                var rings = _drawn.Take(_sections).Select(d => d[i]).ToList();
                var marks = rings.SelectMany(r => r.Marks).Order().ToList();
                marks = [.. marks.Where((m, k) => k == 0 || m > marks[k - 1] + 1e-12)];
                var points = rings.Select(r => marks.Select(r.On).ToList()).ToList();
                (double X, double Y, double Long) Side(int r, int k)
                {
                    var (a, b) = (points[r][k], points[r][(k + 1) % marks.Count]);
                    return (b.X - a.X, b.Y - a.Y, System.Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)));
                }

                var step = points.Select((_, r) => Enumerable.Range(0, marks.Count).Sum(k => Side(r, k).Long) / 50).ToArray();
                // The last side with any length, and what it has run and turned since a place was taken.
                var last = points.Select((_, r) => Enumerable.Range(1, marks.Count).Select(k => Side(r, marks.Count - k)).First(d => d.Long > 1e-5 * step[r])).ToArray();
                var (ran, turned) = (new double[points.Count], new double[points.Count]);
                var first = spots.Count;
                for (var k = 0; k < marks.Count; k++)
                {
                    var (take, pieces) = (k == 0, 1);
                    for (var r = 0; r < points.Count; r++)
                    {
                        var side = Side(r, k);
                        if (side.Long <= 1e-5 * step[r])
                        {
                            continue;
                        }

                        turned[r] += System.Math.Abs(System.Math.Atan2(last[r].X * side.Y - last[r].Y * side.X, last[r].X * side.X + last[r].Y * side.Y));
                        take |= turned[r] > 0.26 || ran[r] + side.Long > step[r];
                        pieces = System.Math.Max(pieces, (int)System.Math.Ceiling(side.Long / step[r]));
                        (last[r], ran[r]) = (side, ran[r] + side.Long);
                    }

                    if (take)
                    {
                        spots.Add((i, marks[k], spots.Count + 1));
                        System.Array.Clear(turned);
                        ran = [.. points.Select((_, r) => Side(r, k).Long)];
                    }

                    var next = k + 1 < marks.Count ? marks[k + 1] : marks[0] + 1;
                    for (var n = 1; n < pieces; n++)
                    {
                        var mark = marks[k] + (next - marks[k]) * n / pieces;
                        spots.Add((i, mark, spots.Count + 1));
                        System.Array.Clear(ran);
                    }
                }

                spots[^1] = (i, spots[^1].Item2, first);
            }

            return [.. spots];
        }

        // At a share of the way between two sections: what each of them has, and of each one's slope.
        private (double One, double Other, double First, double Second) Way(int k, double part)
        {
            var h = _places[k + 1] - _places[k];
            var other = part * part * (3 - 2 * part);
            return (1 - other, other, h * part * (1 - part) * (1 - part) * _shares[k], -h * part * part * (1 - part) * _shares[(k + 1) % _sections]);
        }

        private double At(int k, double part, System.Func<int, double> of)
        {
            var (one, other, first, second) = Way(k, part);
            double Slope(int section) => _slopes[section].Select((share, j) => share * of(j)).Sum();
            return one * of(k) + other * of(k + 1) + first * Slope(k) + second * Slope((k + 1) % _sections);
        }

        // The slopes come down until all is held.
        private void Hold()
        {
            const int steps = 12;
            double[][] Sloped(double[][] of) => [.. _slopes.Select(row => Enumerable.Range(0, _spots.Length).Select(i => row.Select((share, j) => share * of[j][i]).Sum()).ToArray())];
            var (sx, sy) = (Sloped(_x), Sloped(_y));
            var (x, y) = (new double[_spots.Length], new double[_spots.Length]);
            for (var round = 0; round < 60; round++)
            {
                var by = Enumerable.Repeat(1.0, _sections).ToArray();
                for (var k = 0; k + 1 < _places.Length; k++)
                {
                    var after = (k + 1) % _sections;
                    if (_shares[k] == 0 && _shares[after] == 0)
                    {
                        continue;
                    }

                    for (var n = 1; n < steps; n++)
                    {
                        var (one, other, first, second) = Way(k, (double)n / steps);
                        for (var i = 0; i < x.Length; i++)
                        {
                            x[i] = one * _x[k][i] + other * _x[k + 1][i] + first * sx[k][i] + second * sx[after][i];
                            y[i] = one * _y[k][i] + other * _y[k + 1][i] + first * sy[k][i] + second * sy[after][i];
                        }

                        void Less(double less, double before, double behind)
                        {
                            // From the section whose slope does it; both, where both do.
                            by[k] = before * 3 > behind ? System.Math.Min(by[k], less) : by[k];
                            by[after] = behind * 3 > before ? System.Math.Min(by[after], less) : by[after];
                        }

                        Compared(x, y, k, Within, 1e-6, (i, j, on, here, least, most) =>
                        {
                            var next = _spots[j].Next;
                            double Of(double[] v) => v[i] - v[j] - (v[next] - v[j]) * on;
                            var straight = Far(one * Of(_x[k]) + other * Of(_x[k + 1]), one * Of(_y[k]) + other * Of(_y[k + 1]));
                            var most1 = here > most ? (1 + 0.8 * Within) * most : (1 - 0.8 * Within) * least;
                            Less(System.Math.Clamp((straight - most1) / (straight - here), 0, 0.98), Far(first * Of(sx[k]), first * Of(sy[k])), Far(second * Of(sx[after]), second * Of(sy[after])));
                        });
                        if (Aside(x, y, k) is var aside && aside > Within)
                        {
                            Less(0.98 * Within / aside, 1, 1);
                        }
                    }
                }

                if (by.All(b => b == 1))
                {
                    return;
                }

                for (var k = 0; k < _sections; k++)
                {
                    _shares[k] = by[k] < 1 && (round > 40 || _shares[k] * by[k] < 1e-3) ? 0 : _shares[k] * by[k];
                }
            }
        }

        private static double Far(double x, double y) => System.Math.Sqrt(x * x + y * y);

        // How far the whole has gone past the way from one section to the next, at either end of it, against how wide it is.
        private double Aside(double[] x, double[] y, int k)
        {
            var (one, other, here) = ((_x[k].Average(), _y[k].Average()), (_x[k + 1].Average(), _y[k + 1].Average()), (x.Average(), y.Average()));
            var most = System.Math.Max(_drawn[k][0].Most, _drawn[k + 1][0].Most);
            var (px, py, wx, wy) = (here.Item1 - one.Item1, here.Item2 - one.Item2, other.Item1 - one.Item1, other.Item2 - one.Item2);
            var way = Far(wx, wy);
            var along = way < Within * most ? 0 : (px * wx + py * wy) / way;
            return (way < Within * most ? Far(px, py) - way : System.Math.Max(System.Math.Max(-along, along - way), 0)) / most;
        }

        // Every place against every side of every outline, at the place on it nearest: how far apart they are, where that is past the
        // least or the most that the straight way between the two sections has, by more than a share of it.
        private void Compared(double[] x, double[] y, int k, double within, double hair, System.Action<int, int, double, double, double, double> stray)
        {
            var (ax, ay, bx, by, next) = (_x[k], _y[k], _x[k + 1], _y[k + 1], _spots.Select(s => s.Next).ToArray());
            for (var i = 0; i < x.Length; i++)
            {
                for (var j = 0; j < x.Length; j++)
                {
                    var m = next[j];
                    if (i == j || i == m)
                    {
                        continue;
                    }

                    var (dx, dy, px, py) = (x[m] - x[j], y[m] - y[j], x[i] - x[j], y[i] - y[j]);
                    var size = dx * dx + dy * dy;
                    var on = size > 0 ? System.Math.Clamp((px * dx + py * dy) / size, 0, 1) : 0;
                    var here = Far(px - dx * on, py - dy * on);
                    var (ox, oy) = (ax[i] - ax[j] - (ax[m] - ax[j]) * on, ay[i] - ay[j] - (ay[m] - ay[j]) * on);
                    var (tx, ty) = (bx[i] - bx[j] - (bx[m] - bx[j]) * on, by[i] - by[j] - (by[m] - by[j]) * on);
                    var (first, second) = (ox * ox + oy * oy, tx * tx + ty * ty);
                    var most = System.Math.Sqrt(System.Math.Max(first, second));
                    if (here > (1 + within) * most + hair)
                    {
                        stray(i, j, on, here, most, most);
                        continue;
                    }

                    if (here > (1 - within) * System.Math.Sqrt(System.Math.Min(first, second)) - hair)
                    {
                        continue;
                    }

                    var (wx, wy) = (tx - ox, ty - oy);
                    var way = wx * wx + wy * wy;
                    var part = way > 0 ? System.Math.Clamp(-(ox * wx + oy * wy) / way, 0, 1) : 0;
                    var least = Far(ox + wx * part, oy + wy * part);
                    if (here < (1 - within) * least - hair)
                    {
                        stray(i, j, on, here, least, double.PositiveInfinity);
                    }
                }
            }
        }

        private const int Looks = 16;

        /// <summary>Whether a solid goes this way already.</summary>
        public bool Is(Seen seen)
        {
            var same = true;
            for (var k = 0; k + 1 < _places.Length && same; k++)
            {
                var near = 1e-3 * _drawn[k].Concat(_drawn[k + 1]).Max(r => r.Most);
                for (var n = 1; n < Looks && same; n++)
                {
                    var (part, here) = ((double)n / Looks, seen.At(k, _places[k] + (_places[k + 1] - _places[k]) * n / Looks));
                    var (x, y) = (On(here, p => p.X), On(here, p => p.Y));
                    same = Enumerable.Range(0, x.Length).All(i => Far(x[i] - At(k, part, j => _x[j][i]), y[i] - At(k, part, j => _y[j][i])) < near);
                    if (same)
                    {
                        Compared(x, y, k, 2 * Within, 3 * Join, (_, _, _, _, _, _) => same = false);
                    }
                }
            }

            return same;
        }

        /// <summary>Where a solid goes past its sections: after which, and what is so there, the worst that closes and the worst that opens.</summary>
        public System.Collections.Generic.List<(int After, string Said)> Strays(Seen seen)
        {
            var strays = new System.Collections.Generic.List<(int, string)>();
            for (var k = 0; k + 1 < _places.Length; k++)
            {
                var (near, far, aside) = ((By: 0.0, Said: ""), (By: 0.0, Said: ""), (By: Stray, Said: ""));
                for (var n = 1; n < Looks; n++)
                {
                    var s = _places[k] + (_places[k + 1] - _places[k]) * n / Looks;
                    var here = seen.At(k, s);
                    var (x, y) = (On(here, p => p.X), On(here, p => p.Y));
                    string Where(double a, double b) => P(seen.Of(0, k).Placing(seen.Along(k, s), here[0].Plane)(a, b));
                    Compared(x, y, k, Stray, 3 * Join, (i, j, on, wide, least, most) =>
                    {
                        var m = _spots[j].Next;
                        var middle = ((x[i] + x[j] + (x[m] - x[j]) * on) / 2, (y[i] + y[j] + (y[m] - y[j]) * on) / 2);
                        if (wide > most && wide / System.Math.Max(most, Join) is var grown && grown > far.By)
                        {
                            far = (grown, $"two places on its sides are {Figure(wide)} mm apart near {Where(middle.Item1, middle.Item2)}, where the sections give at most {Figure(most)} mm");
                        }
                        else if (wide < least && least / System.Math.Max(wide, Join) is var shrunk && shrunk > near.By)
                        {
                            near = (shrunk, $"two places on its sides come to {Figure(wide)} mm apart near {Where(middle.Item1, middle.Item2)}, where the sections give at least {Figure(least)} mm");
                        }
                    });
                    if (Aside(x, y, k) is var off && off > aside.By)
                    {
                        aside = (off, $"the sweep swings {Figure(off * System.Math.Max(_drawn[k][0].Most, _drawn[k + 1][0].Most))} mm to one side of them, near {Where(x.Average(), y.Average())}");
                    }
                }

                strays.AddRange(new[] { near.Said, far.Said, aside.Said }.Where(said => said != "").Select(said => (k, said)));
            }

            return strays;
        }

        /// <summary>A drawn section's outline, marked as this is.</summary>
        public System.Collections.Generic.List<(double Mark, Point3D Point)> Outlined(int ring, int k) => _seen.Of(ring, k).Outlined(_seen.Along(k, _places[k]));

        /// <summary>More sections of one outline after a drawn one and before the next, on this way.</summary>
        public System.Collections.Generic.IEnumerable<Face> More(int ring, int k, int pieces)
        {
            var of = _seen.Of(ring, k);
            for (var n = 1; n < pieces; n++)
            {
                var part = (double)n / pieces;
                var s = _places[k] + (_places[k + 1] - _places[k]) * part;
                var plane = (At(k, part, j => _drawn[j][ring].Plane.P), At(k, part, j => _drawn[j][ring].Plane.Q), At(k, part, j => _drawn[j][ring].Plane.Off));
                var place = of.Placing(_seen.Along(k, s), plane);
                var sides = of.Sides(_seen.Along(k, s)).Select(marks => marks.Select(m =>
                {
                    var on = _drawn.Select(d => d[ring].On(m)).ToArray();
                    return place(At(k, part, j => on[j].X), At(k, part, j => on[j].Y));
                }).ToArray()).ToList();
                yield return Filled(Closed(sides));
            }
        }

        /// <summary>A drawn section with its outline divided where a side starts of what is made before or after it: a circle between two
        /// squares in four, as the sections between have it. Kerf divides one for itself where its neighbour has the corners, and can't
        /// where they are further on.</summary>
        public Face Divided(Face face, int ring, int k)
        {
            var place = _places[k];
            var marks = new[] { k - 1, k }.Where(n => n >= 0 && n + 1 < _places.Length).SelectMany(n => _seen.Of(ring, n).Sides(_seen.Along(n, place))).SelectMany(m => new[] { m[0], m[^1] });
            var of = _seen.Of(ring, System.Math.Min(k, _places.Length - 2));
            var put = of.Placing(_seen.Along(System.Math.Min(k, _places.Length - 2), place), _drawn[k][ring].Plane);
            var corners = marks.Select(m => _drawn[k][ring].On(m)).Select(p => put(p.X, p.Y)).ToList();
            var near = Join + 1e-3 * _drawn[k][ring].Most;
            var (edges, more) = (new System.Collections.Generic.List<Edge>(), false);
            foreach (var edge in Warned.Value(face.OuterWire()).OrderEdges())
            {
                var stretch = new Route(Warned.Value(Kerf.Construction.ShapeFactory.FromEdges([edge])));
                var at = new System.Collections.Generic.List<double> { 0 };
                foreach (var s in corners.Where(c => System.Math.Min(c.DistanceTo(edge.StartPoint()), c.DistanceTo(edge.EndPoint())) > near).Select(stretch.Nearest).Where(n => n.Away < near).Select(n => n.At).Order())
                {
                    if (s - at[^1] > near && stretch.Length - s > near)
                    {
                        at.Add(s);
                    }
                }

                at.Add(stretch.Length);
                more |= at.Count > 2;
                edges.AddRange(at.Count == 2 ? [edge] : at.Skip(1).Select((s, n) => new SpaceCurves.Stretch(edge, false).Piece(at[n], s)));
            }

            return more ? Filled(Warned.Value(Kerf.Construction.ShapeFactory.FromEdges(edges))) : face;
        }

        // An outline of these sides, joined by straight ones where they don't meet.
        private static Wire Closed(System.Collections.Generic.List<Point3D[]> sides)
        {
            var edges = new System.Collections.Generic.List<Edge>();
            var size = sides.SelectMany(p => p).Max(p => p.DistanceTo(sides[0][0]));
            for (var k = 0; k < sides.Count; k++)
            {
                var (side, next) = (sides[k], sides[(k + 1) % sides.Count]);
                if (side[^1].DistanceTo(next[0]) < 1e-5 * size)
                {
                    side[^1] = next[0];
                }

                if (side.Length > 1)
                {
                    edges.Add(Drawn(side, 1e-6 * size));
                }

                if (side[^1].DistanceTo(next[0]) > 0)
                {
                    edges.Add(new Line(side[^1], next[0]).Edges()[0]);
                }
            }

            return Warned.Value(Kerf.Construction.ShapeFactory.FromEdges(edges));
        }

        // A side through places evenly along it by its own measure, as Kerf measures the drawn one's: straight, or as few pieces as keep
        // to them all. Kerf makes one surface of every section's pieces together, so many small ones would take it a minute.
        private static Edge Drawn(Point3D[] on, double near)
        {
            var most = on.Length - 1;
            if (Enumerable.Range(1, most).All(n => on[n].DistanceTo(on[0] + (on[^1] - on[0]) * ((double)n / most)) < near))
            {
                return new Line(on[0], on[^1]).Edges()[0];
            }

            for (var pieces = 1; ; pieces *= 2)
            {
                // Each a single smooth polynomial, of a degree the places settle well.
                var each = most / pieces;
                var degree = System.Math.Min(14, each / 4);
                var fitted = Enumerable.Range(0, pieces).Select(n => Fitted(on[(n * each)..((n + 1) * each + 1)], degree)).ToList();
                if (each <= 16 || fitted.All(f => f.Off < near))
                {
                    Point3D[] poles = [.. fitted.SelectMany((f, n) => n == 0 ? f.Poles : f.Poles[1..])];
                    return Warned.Value(Kerf.Construction.ShapeFactory.FromCurve(new BSplineCurve3D(poles, Enumerable.Range(0, pieces + 1).Select(n => (double)n / pieces).ToArray(),
                        Enumerable.Range(0, pieces + 1).Select(n => n == 0 || n == pieces ? degree + 1 : degree).ToArray(), degree, false, default)));
                }
            }
        }

        // The polynomial from the first place to the last, evenly along it, that passes nearest the rest, as a Bézier curve's points;
        // and how far off them it is. By Legendre's polynomials, whose own such points are the binomials, by turns less than nothing.
        private static (Point3D[] Poles, double Off) Fitted(Point3D[] on, int degree)
        {
            var (last, terms) = (on.Length - 1, degree - 1);
            // Each term is nothing at both ends, as is what is left of the places once the straight way is taken off them.
            var values = Enumerable.Range(0, last + 1).Select(n =>
            {
                var x = 2.0 * n / last - 1;
                var p = new double[degree + 1];
                (p[0], p[1]) = (1, x);
                for (var k = 1; k < degree; k++)
                {
                    p[k + 1] = ((2 * k + 1) * x * p[k] - k * p[k - 1]) / (k + 1);
                }

                return Enumerable.Range(2, terms).Select(k => p[k] - p[k - 2]).ToArray();
            }).ToArray();
            var left = on.Select((q, n) => q - (on[0] + (on[^1] - on[0]) * ((double)n / last))).ToArray();
            var rows = Enumerable.Range(0, terms).Select(a => Enumerable.Range(0, terms).Select(b => values.Sum(v => v[a] * v[b]))
                .Concat([values.Zip(left, (v, l) => v[a] * l.X).Sum(), values.Zip(left, (v, l) => v[a] * l.Y).Sum(), values.Zip(left, (v, l) => v[a] * l.Z).Sum()]).ToArray()).ToArray();
            Solved(rows);
            var by = rows.Select(r => new Vector3D(r[terms], r[terms + 1], r[terms + 2])).ToArray();
            var off = Enumerable.Range(0, last + 1).Max(n => (left[n] - by.Select((v, k) => v * values[n][k]).Aggregate((a, b) => a + b)).Magnitude);
            var poles = Enumerable.Range(0, degree + 1).Select(n => (Vector3D)((on[^1] - on[0]) * ((double)n / degree))).ToArray();
            for (var k = 0; k < terms; k++)
            {
                foreach (var (order, sign) in new[] { (k + 2, 1), (k, -1) })
                {
                    var points = Enumerable.Range(0, order + 1).Select(i => ((order - i) % 2 == 0 ? sign : -sign) * Choose(order, i)).ToArray();
                    for (var d = order; d < degree; d++)
                    {
                        points = [.. Enumerable.Range(0, d + 2).Select(i => ((i > 0 ? i * points[i - 1] : 0) + (i <= d ? (d + 1 - i) * points[i] : 0)) / (d + 1))];
                    }

                    for (var n = 0; n <= degree; n++)
                    {
                        poles[n] += by[k] * points[n];
                    }
                }
            }

            return ([on[0], .. poles[1..^1].Select(v => on[0] + v), on[^1]], off);

            static double Choose(int n, int k) => Enumerable.Range(1, k).Aggregate(1.0, (c, i) => c * (n - k + i) / i);
        }

        // Rows of as many unknowns as there are rows, then what they come to, worked until each row is one unknown alone.
        private static void Solved(double[][] rows)
        {
            for (var c = 0; c < rows.Length; c++)
            {
                var lead = Enumerable.Range(c, rows.Length - c).MaxBy(r => System.Math.Abs(rows[r][c]));
                (rows[c], rows[lead]) = (rows[lead], rows[c]);
                rows[c] = [.. rows[c].Select(v => v / rows[c][c])];
                for (var r = 0; r < rows.Length; r++)
                {
                    var by = rows[r][c];
                    if (r != c && by != 0)
                    {
                        rows[r] = [.. rows[r].Zip(rows[c], (a, b) => a - by * b)];
                    }
                }
            }
        }
    }

    /// <summary>The outline of a swept solid at one place along the path, flat, in the frame the sweep carries its profile in there:
    /// each point with its mark, how far round the first section's outline the line it is on set off from (0 to 1).</summary>
    private sealed class Ring
    {
        private readonly (double Mark, double X, double Y)[] _points;

        public Ring(System.Collections.Generic.IEnumerable<(double Mark, double X, double Y)> points, (double P, double Q, double Off) plane)
        {
            Plane = plane;
            _points = [.. points.OrderBy(p => p.Mark)];
            var (x0, y0) = (_points[0].X, _points[0].Y); // measured from one of its own points, so being far off the path loses nothing
            double area = 0, x = 0, y = 0;
            for (var k = 0; k < _points.Length; k++)
            {
                var (a, b) = (_points[k], _points[(k + 1) % _points.Length]);
                var cross = (a.X - x0) * (b.Y - y0) - (b.X - x0) * (a.Y - y0);
                (area, x, y) = (area + cross / 2, x + (a.X + b.X - 2 * x0) * cross / 6, y + (a.Y + b.Y - 2 * y0) * cross / 6);
            }

            (Area, X, Y) = (System.Math.Abs(area), x0 + x / area, y0 + y / area);
            const int ways = 60;
            for (var n = 0; n < ways; n++)
            {
                var (cos, sin) = (System.Math.Cos(n * System.Math.PI / ways), System.Math.Sin(n * System.Math.PI / ways));
                var along = _points.Select(p => p.X * cos + p.Y * sin).ToList();
                var across = along.Max() - along.Min();
                Most = System.Math.Max(Most, across);
            }
        }

        public double Area { get; }

        /// <summary>How far across it is the way it is most.</summary>
        public double Most { get; }

        /// <summary>Its middle.</summary>
        public double X { get; }

        public double Y { get; }

        /// <summary>The plane it lies in, against the frame's: how it slopes along the frame's X and Y, and how far it is along itself.</summary>
        public (double P, double Q, double Off) Plane { get; }

        /// <summary>How far it is turned to be the other, in degrees: where, each about its own middle and at one size, they fit far better so
        /// than as they lie. Null where they fit as they lie, to within a share of their size, or no turn makes them fit much better.</summary>
        public double? TurnTo(Ring other, double within)
        {
            static System.Collections.Generic.List<(double X, double Y)> Home(Ring of) =>
                [.. of._points.Select(p => ((p.X - of.X) / System.Math.Sqrt(of.Area), (p.Y - of.Y) / System.Math.Sqrt(of.Area)))];
            var (mine, theirs) = (Home(this), Home(other));
            // Places enough of each, however many it has: a shape of flat sides has its corners alone.
            static System.Collections.Generic.List<(double X, double Y)> Some(System.Collections.Generic.List<(double X, double Y)> of) =>
                [.. Enumerable.Range(0, System.Math.Min(of.Count, 96)).Select(n => of[n * of.Count / System.Math.Min(of.Count, 96)])];
            var (some, others) = (Some(mine), Some(theirs));
            double Unlike(double degrees)
            {
                var (cos, sin) = (System.Math.Cos(degrees * System.Math.PI / 180), System.Math.Sin(degrees * System.Math.PI / 180));
                return System.Math.Max(some.Max(p => Away(theirs, p.X * cos - p.Y * sin, p.X * sin + p.Y * cos)),
                    others.Max(p => Away(mine, p.X * cos + p.Y * sin, p.Y * cos - p.X * sin)));
            }

            static double Away(System.Collections.Generic.List<(double X, double Y)> from, double x, double y)
            {
                var least = double.PositiveInfinity;
                for (var k = 0; k < from.Count; k++)
                {
                    var (a, b) = (from[k], from[(k + 1) % from.Count]);
                    var (dx, dy) = (b.X - a.X, b.Y - a.Y);
                    var size = dx * dx + dy * dy;
                    var part = size > 0 ? System.Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / size, 0, 1) : 0;
                    var (ox, oy) = (x - a.X - dx * part, y - a.Y - dy * part);
                    least = System.Math.Min(least, ox * ox + oy * oy);
                }

                return System.Math.Sqrt(least);
            }

            var asTheyLie = Unlike(0);
            if (asTheyLie <= within)
            {
                return null;
            }

            // The least turn of those that fit as well as any: a bar turned 80 degrees is one turned 100 back too.
            var tried = Enumerable.Range(-36, 73).Select(n => (Turn: 5.0 * n, Off: Unlike(5.0 * n))).ToList();
            var best = tried.Min(t => t.Off);
            var turn = tried.Where(t => t.Off <= best + 0.2 * within).MinBy(t => System.Math.Abs(t.Turn)).Turn;
            for (var step = 2.5; step > 0.1; step /= 2)
            {
                turn = new[] { turn, turn - step, turn + step }.MinBy(Unlike);
            }

            return Unlike(turn) < asTheyLie / 2 ? System.Math.Abs(turn) : null;
        }

        /// <summary>The marks of its points.</summary>
        public System.Collections.Generic.IEnumerable<double> Marks => _points.Select(p => p.Mark);

        // The last point whose mark is no more than this; -1 before the first.
        private int Before(double mark)
        {
            var (lo, hi) = (-1, _points.Length);
            while (hi - lo > 1)
            {
                var mid = (lo + hi) / 2;
                (lo, hi) = _points[mid].Mark <= mark ? (mid, hi) : (lo, mid);
            }

            return lo;
        }

        /// <summary>The place at a mark.</summary>
        public (double X, double Y) On(double mark)
        {
            mark -= System.Math.Floor(mark); // half-way along the side past the last mark may be past 1, where they begin again
            var k = Before(mark);
            var a = k < 0 ? (_points[^1].Mark - 1, _points[^1].X, _points[^1].Y) : _points[k];
            var b = k + 1 < _points.Length ? _points[k + 1] : (_points[0].Mark + 1, _points[0].X, _points[0].Y);
            var part = b.Item1 - a.Item1 > 1e-12 ? (mark - a.Item1) / (b.Item1 - a.Item1) : 1;
            return (a.Item2 + (b.Item2 - a.Item2) * part, a.Item3 + (b.Item3 - a.Item3) * part);
        }
    }

    /// <summary>
    /// A swept solid's outline across the path, anywhere along it, read off its own sides: Kerf makes a side for each edge of the
    /// section and of the path, whose lines the one way run along the path, each through its own place in every section. A flat
    /// side has no such lines (it is trimmed from its whole plane), but lies straight between its neighbours, so only the corner
    /// between two flat ones is followed, which is a straight line.
    /// </summary>
    private sealed class Rings
    {
        private readonly Route _route;
        private readonly System.Func<double, Placement> _frames;
        private readonly System.Collections.Generic.List<(double From, double To, System.Collections.Generic.List<Run> Runs)> _stretches = [];

        // A line along the solid, a share of the way across its side (0 or 1 at a corner); a corner between two flat sides is a side alone.
        private sealed record Run(int Side, double Across, double Mark, double To, System.Func<double, Point3D> At);

        public Rings(Part part, System.Collections.Generic.IReadOnlyList<Face> sections, Route route, double[] at, System.Func<double, Placement> frames, System.Collections.Generic.List<(double Mark, Point3D Point)>? marked = null)
        {
            const int across = 128; // places across each round side
            (_route, _frames) = (route, frames);
            var outline = marked ?? Outline(Warned.Value(sections[0].OuterWire()));
            var size = outline.Max(p => p.Point.DistanceTo(outline[0].Point));
            var near = Join + 1e-3 * size;
            bool Lies(Face face, Face section) =>
                face.Edges().All(e => Enumerable.Range(0, 5).All(k => System.Math.Abs((e.PositionAt(k / 4.0) - section.Center()).Dot(Unit(section.NormalAt()))) < near));
            var sides = part.Faces().Where(f => f.GeometryKind != GeometryKind.Plane || route.Closed || !(Lies(f, sections[0]) || Lies(f, sections[^1]))).ToList();
            var flat = sides.Where(f => f.GeometryKind == GeometryKind.Plane).SelectMany(f => f.Edges()).ToList();
            var corners = new System.Collections.Generic.List<Edge>();
            for (var a = 0; a < flat.Count; a++)
            {
                if (flat.Take(a).Any(e => e.IsSame(flat[a])))
                {
                    corners.Add(flat[a]);
                }
            }

            sides.RemoveAll(f => f.GeometryKind == GeometryKind.Plane);
            var joins = route.Joins();
            var count = 0;
            var last = (System.Collections.Generic.List<Run>)[];
            for (var j = 0; j + 1 < joins.Length; j++)
            {
                var (from, to) = (joins[j], joins[j + 1]);
                var runs = last.Where(r => r.To > from + AtEnd).ToList(); // a side along several edges of the path in line carries on

                foreach (var side in sides.ToList())
                {
                    Point3D On(int u, double v) => side.PositionAt((double)u / across, v);
                    var marks = Enumerable.Range(0, across + 1).Select(u => MarkOf(outline, On(u, 0))).ToList();
                    if (marks.Max(m => m.Away) > near)
                    {
                        continue; // it starts further along
                    }

                    var end = Ends([.. Enumerable.Range(0, 5).Select(u => On(u * across / 4, 1))], j);
                    var (along, one) = (joins[end], end == j + 1);
                    count++;
                    for (var u = 0; u <= across; u++)
                    {
                        var place = u;
                        runs.Add(new Run(count, (double)u / across, marks[u].Mark, along, s => On(place, one ? route.Share(s, from, along) : (s - from) / (along - from))));
                    }

                    sides.Remove(side);
                }

                foreach (var corner in corners.ToList())
                {
                    var (start, stop) = (corner.StartPoint(), corner.EndPoint());
                    var (one, other) = (MarkOf(outline, start), MarkOf(outline, stop));
                    // Not one that lies across the path, where a flat side ends at a join of the path's and the next starts.
                    if (System.Math.Min(one.Away, other.Away) <= near && System.Math.Max(one.Away, other.Away) > near)
                    {
                        (start, stop, var mark) = one.Away <= other.Away ? (start, stop, one.Mark) : (stop, start, other.Mark);
                        var along = joins[Ends([stop], j)];
                        runs.Add(new Run(++count, 0, mark, along, s => start + (stop - start) * ((s - from) / (along - from))));
                        corners.Remove(corner);
                    }
                }

                if (runs.Count < 2)
                {
                    return; // not read
                }

                _stretches.Add((from, to, runs));
                last = runs;
                outline = [.. runs.OrderBy(r => r.Mark).Select(r => (r.Mark, r.At(to)))];
            }

            // Read right, it is each section where that section is.
            Read = Enumerable.Range(0, sections.Count).All(k =>
            {
                var drawn = Flat(at[k], Outline(Warned.Value(sections[k].OuterWire()))).Area;
                return System.Math.Abs(At(at[k]).Area - drawn) < 0.02 * drawn;
            });

            // Which of the path's joins a side that starts at one ends at: the one whose plane across the path it is in, and nearest.
            int Ends(Point3D[] points, int start) => Enumerable.Range(start + 1, joins.Length - start - 1).MinBy(n =>
            {
                var (point, along) = route.At(joins[n]);
                return points.Sum(p => System.Math.Abs((p - point).Dot(along)) + 0.1 * p.DistanceTo(point));
            });
        }

        /// <summary>Whether its sides could be read, and give each section where it is.</summary>
        public bool Read { get; }

        public Ring At(double s) => Flat(s, Points(s));

        /// <summary>The most a side turns outwards or inwards where a loop closes, in degrees.</summary>
        public double Crease()
        {
            var hair = 1e-4 * _route.Length;
            var (leaves, comes) = (Slopes(0, hair), Slopes(_route.Length - hair, _route.Length));
            return leaves.Max(a => comes.MinBy(b => b.Point.DistanceTo(a.Point)) is var b ? System.Math.Abs(a.Slope - b.Slope) : 0) * 180 / System.Math.PI;

            // How each stretch of the outline there leans outwards along the path, at the end of the two that is where the loop closes.
            System.Collections.Generic.List<(Point3D Point, double Slope)> Slopes(double from, double to)
            {
                var along = _route.At(0).Along;
                var (a, b) = (Points(from), Points(to));
                var closes = from == 0 ? a : b;
                var size = closes.Max(p => p.Point.DistanceTo(closes[0].Point));
                var slopes = new System.Collections.Generic.List<(Point3D, double)>();
                for (var k = 0; k < closes.Count; k++)
                {
                    var next = (k + 1) % closes.Count;
                    var round = closes[next].Point - closes[k].Point;
                    var normal = round.Cross(b[k].Point - a[k].Point + (b[next].Point - a[next].Point));
                    if (round.Magnitude > 1e-3 * size)
                    {
                        slopes.Add((closes[k].Point + round * 0.5, System.Math.Asin(System.Math.Clamp(Unit(normal).Dot(along), -1, 1))));
                    }
                }

                return slopes;
            }
        }

        private System.Collections.Generic.List<Run> RunsAt(double s) => (_stretches.Find(x => s <= x.To) is { Runs: not null } found ? found : _stretches[^1]).Runs;

        private System.Collections.Generic.List<(double Mark, Point3D Point)> Points(double s) => [.. RunsAt(s).OrderBy(r => r.Mark).Select(r => (r.Mark, r.At(s)))];

        /// <summary>Its outline there, marked: for a stretch of it made by itself to be marked by.</summary>
        public System.Collections.Generic.List<(double Mark, Point3D Point)> Outlined(double s) => Points(s);

        /// <summary>The marks across each of its round sides there, evenly by the side's own measure, and those of the corners between flat
        /// ones; in order round it, and each side's too, whichever way Kerf made it run.</summary>
        public System.Collections.Generic.List<double[]> Sides(double s) =>
            [.. RunsAt(s).GroupBy(r => r.Side).Select(g => g.OrderBy(r => r.Across).Select(r => r.Mark).ToArray())
                .Select(m => m.Skip(1).Zip(m, (b, a) => b - a - System.Math.Round(b - a)).Sum() < 0 ? [.. m.Reverse()] : m).OrderBy(m => m[m.Length / 2])];

        /// <summary>Where a place in a plane across the path there is.</summary>
        public System.Func<double, double, Point3D> Placing(double s, (double P, double Q, double Off) plane)
        {
            var frame = _frames(s).Frame;
            var normal = Unit(frame.XDirection.ToVector() * -plane.P + frame.YDirection.ToVector() * -plane.Q + frame.XDirection.ToVector().Cross(frame.YDirection.ToVector()));
            var x = Unit(Square(frame.XDirection.ToVector(), normal));
            var y = normal.Cross(x);
            return (a, b) => frame.Origin + x * a + y * b + normal * plane.Off;
        }

        // Flat in its own plane, not square to the path: where a rail or an axis to face leans the profile, it leans, which is said
        // as that, and isn't a section made smaller.
        private Ring Flat(double s, System.Collections.Generic.List<(double Mark, Point3D Point)> points)
        {
            var (frame, normal) = (_frames(s).Frame, new Vector3D(0, 0, 0));
            for (var k = 0; k < points.Count; k++)
            {
                normal += (points[k].Point - points[0].Point).Cross(points[(k + 1) % points.Count].Point - points[0].Point);
            }

            normal = Unit(normal);
            var along = frame.XDirection.ToVector().Cross(frame.YDirection.ToVector());
            normal = normal.Dot(along) < 0 ? normal * -1 : normal;
            var x = Unit(Square(frame.XDirection.ToVector(), normal));
            var y = normal.Cross(x);
            var up = normal.Dot(along);
            return new Ring(points.Select(p => (p.Mark, (p.Point - frame.Origin).Dot(x), (p.Point - frame.Origin).Dot(y))),
                (-normal.Dot(frame.XDirection.ToVector()) / up, -normal.Dot(frame.YDirection.ToVector()) / up, (points[0].Point - frame.Origin).Dot(normal)));
        }

        /// <summary>A section's outline as points close together, each marked with how far round it is.</summary>
        public static System.Collections.Generic.List<(double Mark, Point3D Point)> Outline(Wire wire)
        {
            var points = new System.Collections.Generic.List<Point3D>();
            var edges = wire.OrderEdges();
            for (var k = 0; k < edges.Count; k++)
            {
                var run = Close(edges[k]);
                var next = edges[(k + 1) % edges.Count];
                if (points.Count > 0 ? run[^1].DistanceTo(points[^1]) < run[0].DistanceTo(points[^1])
                    : edges.Count > 1 && System.Math.Min(run[0].DistanceTo(next.StartPoint()), run[0].DistanceTo(next.EndPoint())) < System.Math.Min(run[^1].DistanceTo(next.StartPoint()), run[^1].DistanceTo(next.EndPoint())))
                {
                    run.Reverse();
                }

                points.AddRange(run.Take(run.Count - 1));
            }

            var round = new double[points.Count + 1];
            for (var k = 1; k <= points.Count; k++)
            {
                round[k] = round[k - 1] + points[k % points.Count].DistanceTo(points[k - 1]);
            }

            return [.. points.Select((p, k) => (round[k] / round[^1], p))];
        }

        // Places along an edge, closer where it bends more: evenly spaced, those round a slim ellipse's tight end cut inside it by
        // more than a side may be off the outline it starts from.
        private static System.Collections.Generic.List<Point3D> Close(Edge edge)
        {
            const int each = 64;
            var within = 1e-4 * edge.Length;
            // By the curve's own parameter, which is far quicker than by length, and closer round an ellipse's ends already.
            var curve = Warned.Value(Warned.Value(Kerf.Construction.ShapeFactory.FromEdges([edge])).ToCurve());
            var (least, most) = (curve.Range.Minimum, curve.Range.Maximum);
            double Along(int n) => least + (most - least) * n / each;
            var run = new System.Collections.Generic.List<Point3D> { curve.Evaluate(least) };
            for (var n = 0; n < each; n++)
            {
                To(Along(n), run[^1], Along(n + 1), curve.Evaluate(Along(n + 1)), 6);
            }

            return run;

            void To(double from, Point3D start, double to, Point3D end, int deeper)
            {
                var (middle, on) = ((from + to) / 2, curve.Evaluate((from + to) / 2));
                if (deeper > 0 && on.DistanceTo(start + (end - start) * 0.5) > within)
                {
                    To(from, start, middle, on, deeper - 1);
                    To(middle, on, to, end, deeper - 1);
                    return;
                }

                run.Add(end);
            }
        }

        /// <summary>The mark of a point on an outline, and how far off it the point is.</summary>
        public static (double Mark, double Away) MarkOf(System.Collections.Generic.List<(double Mark, Point3D Point)> outline, Point3D p)
        {
            var (mark, away) = (0.0, double.PositiveInfinity);
            for (var k = 0; k < outline.Count; k++)
            {
                var ((m, a), (n, b)) = (outline[k], outline[(k + 1) % outline.Count]);
                var way = b - a;
                var part = System.Math.Clamp((p - a).Dot(way) / System.Math.Max(way.Dot(way), 1e-300), 0, 1);
                if (p.DistanceTo(a + way * part) is var off && off < away)
                {
                    (mark, away) = (m + ((k + 1 == outline.Count ? n + 1 : n) - m) * part, off);
                }
            }

            return (mark >= 1 ? mark - 1 : mark, away);
        }
    }

    // How far a section reaches from a point of the path.
    private static double Reach(Face section, Point3D from) =>
        section.Edges().SelectMany(e => Enumerable.Range(0, 17).Select(k => e.PositionAt(k / 16.0))).Max(p => p.DistanceTo(from));

    // ----- The rail

    // The rail beside the path: which way along it doesn't matter, nor where a loop starts, as only one of each runs with the path.
    // Kerf faces each point of the path at the rail's as far along it, as a part of its length, so the two must keep together.
    private static Track Beside(Route route, object given)
    {
        var course = SpaceCurves.CourseOf(given);
        if (course.Closed != route.Closed)
        {
            throw new Refused("swarf.sweep-rail-short", route.Closed
                    ? "The path is a loop and the Rail isn't, so the profile would come back facing another way than it set off."
                    : "The Rail is a loop and the path isn't, so it doesn't run along beside it.",
                route.Closed ? "Give a rail that goes all the way round beside the path." : "Give only the part of the rail that runs beside the path.");
        }

        var (run, into) = course.FromStart();
        System.Collections.Generic.List<Edge> edges = into == 0 ? [.. run.Select(s => s.Run)] : [run[0].Piece(into, run[0].Length), .. run.Skip(1).Select(s => s.Run), run[0].Piece(0, into)];
        var rail = new Route(Warned.Value(Kerf.Construction.ShapeFactory.FromEdges(edges)));
        var (start, along) = route.At(0);
        if (route.Closed)
        {
            var from = rail.Crossing(start, along) ?? rail.Nearest(start).At;
            rail = from > AtEnd && from < rail.Length - AtEnd ? rail.From(from) : rail;
            rail = rail.At(0).Along.Dot(along) < 0 ? rail.Turned() : rail;
        }
        else
        {
            var end = route.At(route.Length).Point;
            var (first, last) = (rail.At(0).Point, rail.At(rail.Length).Point);
            var (with, against) = (first.DistanceTo(start) + last.DistanceTo(end), last.DistanceTo(start) + first.DistanceTo(end));
            rail = against < with - Join ? rail.Turned() : rail;
        }

        var track = new Track(route, rail);
        if (track.Meets is { } met)
        {
            throw new Refused("swarf.sweep-rail-meets-path", $"The Rail meets the path at {P(met)}, where there is no way for the profile to face it.",
                "Move the rail clear of the path all the way along, end to end.");
        }

        if (track.Leans > LeanRefused)
        {
            var (atStart, atEnd) = (track.Ahead(0), track.Ahead(1));
            var end = System.Math.Abs(atStart) >= System.Math.Abs(atEnd) ? "start" : "end";
            var gap = end == "start" ? atStart : atEnd;
            throw new Refused("swarf.sweep-rail-short", track.LeansAt is > 0.02 and < 0.98
                    ? $"The Rail doesn't keep beside the path: {F(track.LeansAt * route.Length)} mm along the path, the place as far along the rail is {F(System.Math.Abs(track.Ahead(track.LeansAt)))} mm {(track.Ahead(track.LeansAt) > 0 ? "ahead" : "behind")}, further than it is away."
                    : $"The Rail doesn't run beside the whole path: its {end} is {F(System.Math.Abs(gap))} mm {((end == "start") == gap > 0 ? "short of" : "past")} the path's {end}.",
                "Make the rail run beside the path from its start to its end: a copy of the path moved square to it always does (up, for a path drawn flat).");
        }

        return track;
    }

    // What facing the rail did to the profile, that a maker should know: leaned it off the path, or spun it round.
    private static void Faced(Route route, Track rail, SweepReport report, System.Collections.Generic.List<Sketch> sections, System.Collections.Generic.List<Doubt> doubts)
    {
        var tilt = report.LargestTilt.Degrees;
        const string copy = "Make the rail keep beside the path: a copy of the path moved square to it always does (up, for a path drawn flat).";
        if (tilt > LeanRefused)
        {
            throw new Refused("swarf.sweep-rail-short", $"The Rail doesn't keep beside the path, so facing it would lean the profile {F(tilt, 1)}° off the path near {P(report.TiltPoint)}.", copy);
        }

        if (tilt > LeanSaid)
        {
            doubts.Add(new Doubt("swarf.sweep-rail-leans", $"The Rail isn't quite beside the path, so facing it leans the profile off square to the path, by as much as {F(tilt, 1)}° near {P(report.TiltPoint)}, and the solid is thinner across the path there than the profile drawn.", copy));
        }
        else if (rail.Leans > LeanSaid)
        {
            var ahead = rail.Ahead(rail.LeansAt);
            doubts.Add(new Doubt("swarf.sweep-rail-leans", $"The Rail isn't quite beside the path: {F(rail.LeansAt * route.Length)} mm along the path the profile faces a place on the rail {F(System.Math.Abs(ahead))} mm further {(ahead > 0 ? "on" : "back")}.", copy));
        }

        var reach = sections.Max(s => s.Faces().Max(f => Reach(f, route.At(s == sections[0] ? 0 : route.Nearest(f.Center()).At).Point)));
        // Only where passing near is what spins it: a rail wound evenly round the path turns the profile as fast as it was asked to.
        if (rail.Spin * reach > System.Math.PI / 2 && rail.SpinsFrom < reach && rail.Spin > 3 * rail.Turns)
        {
            doubts.Add(new Doubt("swarf.sweep-rail-spins", $"The Rail passes so near the path, at {P(rail.SpinsAt)}, that the profile spins a quarter turn there in less than its own size, which may look like a fold.",
                "Keep the rail further from the path there."));
        }
    }

    // ----- A path, and a rail beside it, measured along

    /// <summary>A path or a rail, by distance along it from its start.</summary>
    private sealed class Route
    {
        private readonly WireCurve _curve;
        private readonly double[] _parameters, _along;
        private readonly Point3D[] _points;

        public Route(Wire path)
        {
            Path = path;
            _curve = Warned.Value(path.ToCurve());
            var (least, most) = (_curve.Range.Minimum, _curve.Range.Maximum);
            Closed = _curve.Evaluate(least).DistanceTo(_curve.Evaluate(most)) < Join;
            // Close enough together that its chords are its length to a thousandth: so a helix of many turns isn't mistaken for a
            // line by places a turn apart.
            for (var n = 128; ; n *= 2)
            {
                _parameters = [.. Enumerable.Range(0, n + 1).Select(k => least + (most - least) * k / n)];
                _points = [.. _parameters.Select(_curve.Evaluate)];
                if (n >= 1 << 15 || Enumerable.Range(1, n).Sum(k => _points[k].DistanceTo(_points[k - 1])) > 0.999 * _curve.Length)
                {
                    break;
                }
            }

            _along = new double[_parameters.Length];
            for (var k = 1; k < _along.Length; k++)
            {
                _along[k] = _along[k - 1] + _curve.LengthBetween(_parameters[k - 1], _parameters[k]);
            }
        }

        public Wire Path { get; }

        public bool Closed { get; }

        public double Length => _along[^1];

        private double ParameterAt(double s)
        {
            s = System.Math.Clamp(s, 0, Length);
            var k = System.Array.BinarySearch(_along, s);
            k = System.Math.Clamp(k < 0 ? ~k - 1 : k, 0, _along.Length - 1);
            return s - _along[k] <= 0 ? _parameters[k] : Warned.Value(_curve.ParameterAtLength(s - _along[k], _parameters[k]));
        }

        /// <summary>How far through a stretch of it a place is, from 0 to 1, by its curve's own parameter: which is how the sides of a
        /// solid Kerf sweeps along one of its edges run.</summary>
        public double Share(double s, double from, double to) => (ParameterAt(s) - ParameterAt(from)) / (ParameterAt(to) - ParameterAt(from));

        /// <summary>How far along it each of its edges starts, and its end.</summary>
        public double[] Joins()
        {
            var joins = new System.Collections.Generic.List<double> { 0 };
            foreach (var edge in Path.OrderEdges())
            {
                joins.Add(joins[^1] + edge.Length);
            }

            joins[^1] = Length;
            return [.. joins];
        }

        /// <summary>The point there and the way the path runs, of length 1.</summary>
        public (Point3D Point, Vector3D Along) At(double s)
        {
            var u = ParameterAt(s);
            return (_curve.Evaluate(u), Unit(_curve.Derivative(u, 1)));
        }

        /// <summary>Where it has a sharp corner, its own join if it closes included; null where it runs smoothly.</summary>
        public Point3D? Corner()
        {
            var edges = Path.OrderEdges();
            var (at, hair) = (0.0, 1e-8 * Length);
            for (var k = 0; k < edges.Count - (Closed ? 0 : 1); k++)
            {
                at += edges[k].Length;
                var before = At(at - hair).Along;
                var after = At(k == edges.Count - 1 ? hair : at + hair).Along;
                if (System.Math.Atan2(before.Cross(after).Magnitude, before.Dot(after)) > 1e-3)
                {
                    return edges[k].EndPoint();
                }
            }

            return null;
        }

        /// <summary>How far along it crosses a plane, the crossing nearest a point where it does so more than once.</summary>
        public double? Crossing(Point3D centre, Vector3D normal)
        {
            double Side(Point3D p) => (p - centre).Dot(normal);
            double? found = null;
            var nearest = double.PositiveInfinity;
            void Take(double s, Point3D p)
            {
                if (p.DistanceTo(centre) is var away && away < nearest - Join)
                {
                    (found, nearest) = (s, away);
                }
            }

            for (var k = 0; k < _points.Length; k++)
            {
                if (System.Math.Abs(Side(_points[k])) < Join)
                {
                    // On the plane to a hair (an end drawn on it): there, unless it goes through beside it, which is found below.
                    Take(_along[k], _points[k]);
                }

                if (k > 0 && Side(_points[k - 1]) > 0 != Side(_points[k]) > 0)
                {
                    var (lo, hi, low) = (_parameters[k - 1], _parameters[k], Side(_points[k - 1]) > 0);
                    for (var n = 0; n < 60; n++)
                    {
                        var mid = (lo + hi) / 2;
                        (lo, hi) = Side(_curve.Evaluate(mid)) > 0 == low ? (mid, hi) : (lo, mid);
                    }

                    Take(_along[k - 1] + _curve.LengthBetween(_parameters[k - 1], lo), _curve.Evaluate(lo));
                }
            }

            return found;
        }

        /// <summary>The place on it nearest a point, how far along and how far away: by its chords, then square to the curve itself,
        /// as places outside a bend all gather at the ends of its chords.</summary>
        public (double At, double Away) Nearest(Point3D p)
        {
            var (chord, on, away) = (1, 0.0, double.PositiveInfinity);
            for (var k = 1; k < _points.Length; k++)
            {
                var way = _points[k] - _points[k - 1];
                var part = System.Math.Clamp((p - _points[k - 1]).Dot(way) / System.Math.Max(way.Dot(way), 1e-300), 0, 1);
                if (p.DistanceTo(_points[k - 1] + way * part) is var off && off < away)
                {
                    (chord, on, away) = (k, part, off);
                }
            }

            var (first, last) = (_parameters[0], _parameters[^1]);
            var u = _parameters[chord - 1] + (_parameters[chord] - _parameters[chord - 1]) * on;
            for (var n = 0; n < 4; n++)
            {
                var way = _curve.Derivative(u, 1);
                u = System.Math.Clamp(u + (p - _curve.Evaluate(u)).Dot(way) / System.Math.Max(way.Dot(way), 1e-300), first, last);
            }

            if (p.DistanceTo(_curve.Evaluate(u)) is var nearer && nearer < away + Join)
            {
                away = nearer;
                chord = System.Array.BinarySearch(_parameters, u) is var at && at < 0 ? System.Math.Clamp(~at, 1, _points.Length - 1) : System.Math.Max(at, 1);
                on = (u - _parameters[chord - 1]) / (_parameters[chord] - _parameters[chord - 1]);
            }

            return (_along[chord - 1] + (_along[chord] - _along[chord - 1]) * on, away);
        }

        /// <summary>A closed one started a distance along it instead.</summary>
        public Route From(double s)
        {
            var edges = Path.OrderEdges().Select(e => new SpaceCurves.Stretch(e, false)).ToList();
            var k = 0;
            while (k < edges.Count - 1 && s >= edges[k].Length - Join)
            {
                s -= edges[k++].Length;
            }

            System.Collections.Generic.List<Edge> run = [.. edges.Skip(k + 1).Concat(edges.Take(k)).Select(e => e.Run)];
            return new Route(Warned.Value(Kerf.Construction.ShapeFactory.FromEdges(
                s < Join ? [edges[k].Run, .. run] : [edges[k].Piece(s, edges[k].Length), .. run, edges[k].Piece(0, s)])));
        }

        /// <summary>The stretch of it between two distances along it.</summary>
        public Route Piece(double from, double to)
        {
            var (run, start) = (new System.Collections.Generic.List<Edge>(), 0.0);
            foreach (var edge in Path.OrderEdges())
            {
                var (a, b) = (System.Math.Max(from - start, 0), System.Math.Min(to - start, edge.Length));
                if (b - a > Join)
                {
                    var whole = a < Join && b > edge.Length - Join;
                    (a, b) = whole ? (0, edge.Length) : (a, b);
                    // A straight one is drawn afresh: Kerf 0.13.0, as 0.12.1, runs a cone between two circles back to where a trimmed line's own line
                    // starts, and fails where it would have come to a point before that (issue to be filed). (A solid's edge is such a line, whole or not.)
                    run.Add(edge.GeometryKind == GeometryKind.Line ? new Line(edge.PositionAt(a / edge.Length), edge.PositionAt(b / edge.Length)).Edges()[0]
                        : whole ? edge : new SpaceCurves.Stretch(edge, false).Piece(a, b));
                }

                start += edge.Length;
            }

            return new Route(Warned.Value(Kerf.Construction.ShapeFactory.FromEdges(run)));
        }

        /// <summary>The same run the other way.</summary>
        public Route Turned() =>
            new(Warned.Value(Kerf.Construction.ShapeFactory.FromEdges(Enumerable.Reverse(Path.OrderEdges()).Select(e => e.Reversed()))));
    }

    /// <summary>A rail beside a path, each place on the path paired with the rail's as far along it, as a part of its length: as
    /// Kerf pairs them.</summary>
    private sealed class Track
    {
        private readonly Route _path, _rail;

        public Track(Route path, Route rail)
        {
            (_path, _rail) = (path, rail);
            const int steps = 256;
            var across = Enumerable.Range(0, steps + 1).Select(k => Across((double)k / steps)).ToArray();
            Nearest = double.PositiveInfinity;
            Turns = Enumerable.Range(1, steps).Sum(k => System.Math.Atan2(across[k - 1].Cross(across[k]).Magnitude, across[k - 1].Dot(across[k]))) / path.Length;
            for (var k = 0; k <= steps; k++)
            {
                var part = (double)k / steps;
                (Furthest, var (away, lean)) = (System.Math.Max(Furthest, across[k].Magnitude), Pair(part));
                // Where it comes nearest between two steps, looked for closely: a rail that crosses the path does so in no width at all.
                // One that keeps its distance has no such place.
                var (here, before, after) = (across[k].Magnitude, across[System.Math.Max(k - 1, 0)].Magnitude, across[System.Math.Min(k + 1, steps)].Magnitude);
                if (here <= before && here <= after && System.Math.Max(before, after) - here > 1e-9 * here)
                {
                    var (lo, hi) = (System.Math.Max(part - 1.0 / steps, 0), System.Math.Min(part + 1.0 / steps, 1));
                    for (var n = 0; n < 50; n++)
                    {
                        var (a, b) = (lo + (hi - lo) / 3, hi - (hi - lo) / 3);
                        (lo, hi) = Across(a).Magnitude <= Across(b).Magnitude ? (lo, b) : (a, hi);
                    }

                    part = Across(part).Magnitude <= Across((lo + hi) / 2).Magnitude ? part : (lo + hi) / 2;
                    (away, lean) = Pair(part);
                    // How fast it turns there, over so short a way that it can't have turned far.
                    Turning(part, System.Math.Min(1.0 / steps, away / path.Length / 8));
                }

                Turning(part, 1.0 / steps);
                (Nearest, NearestAt) = away < Nearest ? (away, part * path.Length) : (Nearest, NearestAt);
                (Leans, LeansAt) = lean > Leans ? (lean, part) : (Leans, LeansAt);
            }

            // Across the path it may be no way off and still be far ahead (an arc's copy moved along its end): that is leaning.
            Meets = Nearest < Join && path.Nearest(At(NearestAt / path.Length)).Away < Join ? path.At(NearestAt).Point : null;

            void Turning(double part, double by)
            {
                var (from, to) = (System.Math.Max(part - by, 0), System.Math.Min(part + by, 1));
                var (a, b, along) = (Across(from), Across(to), path.At(part * path.Length).Along);
                var turned = System.Math.Abs(System.Math.Atan2(a.Cross(b).Dot(along), a.Dot(b)));
                if (to > from && turned / ((to - from) * path.Length) is var fast && fast > Spin)
                {
                    (Spin, SpinsAt, SpinsFrom) = (fast, path.At(part * path.Length).Point, Across(part).Magnitude);
                }
            }
        }

        public Wire Wire => _rail.Path;

        /// <summary>The rail beside a stretch of the path, between two parts of its length.</summary>
        public Wire Piece(double from, double to) => _rail.Piece(from * _rail.Length, to * _rail.Length).Path;

        /// <summary>How near and how far it is, across the path, in millimetres.</summary>
        public double Nearest { get; }

        public double Furthest { get; }

        public double NearestAt { get; }

        /// <summary>The most the way to it is off square to the path, in degrees, and at what part of the path.</summary>
        public double Leans { get; }

        public double LeansAt { get; }

        /// <summary>The fastest it turns about the path, in radians a millimetre, and where.</summary>
        public double Spin { get; private set; }

        public Point3D SpinsAt { get; private set; }

        /// <summary>How far the rail is from the path there.</summary>
        public double SpinsFrom { get; private set; }

        /// <summary>How fast it turns about the path on the whole, in radians a millimetre.</summary>
        public double Turns { get; }

        /// <summary>Where it meets the path, if it does.</summary>
        public Point3D? Meets { get; }

        public Point3D At(double part) => _rail.At(part * _rail.Length).Point;

        /// <summary>How far ahead along the path the rail's place is, there; negative behind.</summary>
        public double Ahead(double part)
        {
            var (point, along) = _path.At(part * _path.Length);
            return (At(part) - point).Dot(along);
        }

        private Vector3D Across(double part)
        {
            var (point, along) = _path.At(part * _path.Length);
            return Square(At(part) - point, along);
        }

        private (double Away, double Lean) Pair(double part)
        {
            var away = Across(part).Magnitude;
            return (away, System.Math.Atan2(System.Math.Abs(Ahead(part)), away) * 180 / System.Math.PI);
        }
    }

    private static Vector3D Square(Vector3D v, Vector3D to) => v - to * v.Dot(to);

    private static Vector3D Unit(Vector3D v) => v * (1 / v.Magnitude);

    // A figure as a maker reads it: no trailing zeros, the invariant culture; never "-0".
    private static string F(double x, int places = 3)
    {
        var r = System.Math.Round(x, places);
        return /*<*/Values.InWords.Figure(x, /*>*/(r == 0 ? 0 : r).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)/*<*/, places)/*>*/;
    }

    // A measured size: to three figures, as near as places along a curve measure it, or to two below a millimetre.
    private static string Figure(double x) => F(x, System.Math.Clamp((x < 1 ? 1 : 2) - (int)System.Math.Floor(System.Math.Log10(System.Math.Max(x, 1e-3))), 0, 4));

    private static string P(Point3D p) => $"({F(p.X)}, {F(p.Y)}, {F(p.Z)}) mm";
    // </exported>
}
