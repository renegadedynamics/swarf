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
/// The sweep is Kerf's. What is Swarf's is what Kerf 0.12.1 does without a word: it puts sections in order itself, runs on past
/// the first and the last of them to the path's ends, drops their holes, and leans the profile off the path where the rail isn't
/// beside it. Each is made right here, or refused, or said.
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

    // How far past its neighbouring sections a sweep may swell before it is said, as a share of its largest section: as Kerf says
    // of a loft. And how thin it may pinch between two, as a share of the thinner: two unlike shapes blended draw in a little
    // (a triangle turned half-way to another, to 0.87), so only more is said.
    private const double Swell = 0.05, Pinch = 0.75;

    /// <summary>Something to warn of: its code, what is so, and what to try.</summary>
    public sealed record Doubt(string Code, string Said, string Try);

    /// <summary>What a sweep made and what it met: Kerf's report, how far along the path each section is and how far it leans from
    /// square to it, how near and how far the rail is, and where it is nearest; and whether the path closes.</summary>
    public sealed record Swept(Part Part, System.Collections.Generic.IReadOnlyList<Doubt> Doubts, SweepReport Report,
                               System.Collections.Generic.IReadOnlyList<(double At, double Lean)> Places, (double Nearest, double Furthest, double At)? Rail, bool Closed);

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
            at = Found(ref route, sections, doubts);
        }

        var beside = rail is null ? null : Beside(route, rail);
        var frame = beside is not null ? ModelSweepFrame.Rail(beside.Wire) : up is { } way ? ModelSweepFrame.Up(way) : ModelSweepFrame.MinimalTwist;
        if (placed)
        {
            at = [.. Enumerable.Range(0, sections.Count).Select(k => sections.Count == 1 ? 0 : route.Length * k / (route.Closed ? sections.Count : sections.Count - 1))];
            var frames = Frames(route, beside, up);
            sections = [.. sections.Select((s, k) => frames(at[k]) * s)];
        }

        var options = new ModelSweepOptions { Frame = frame, Corners = corners, Multisection = sections.Count > 1 };
        var (part, report) = sections.Count == 1 ? One(sections[0], route, options) : Several(sections, route, options, at, doubts);
        (double, double, double)? near = null;
        if (beside is not null)
        {
            Faced(route, beside, report, sections, doubts);
            near = (beside.Nearest, beside.Furthest, beside.NearestAt);
        }

        return new Swept(part, doubts, report, [.. sections.Select((s, k) => (at[k], sections.Count == 1 ? 0 : Lean(s, route, at[k])))], near, route.Closed);
    }

    // ----- The sections

    // The profile and the sections after it, each a sketch of one face with as many holes as the rest; refused by its number.
    private static System.Collections.Generic.List<Sketch> SectionsOf(Sketch profile, System.Collections.Generic.IEnumerable<object>? further)
    {
        if (further is null)
        {
            return [profile];
        }

        const string number = "The Sketch is section 1, and the list's sketches follow it in order.";
        var sections = new System.Collections.Generic.List<Sketch> { profile };
        foreach (var item in further)
        {
            sections.Add(item as Sketch ?? throw new Refused("swarf.sweep-sections", $"Section {sections.Count + 1} isn't a sketch, and a sweep passes only through sketches.", number));
        }

        if (sections.Count == 1)
        {
            throw new Refused("swarf.sweep-sections", "The list of Further sections is empty.", "Put a sketch in the list for each section after the first; or choose Not given for Further sections.");
        }

        for (var k = 0; k < sections.Count; k++)
        {
            var faces = sections[k].Faces().Count;
            if (faces != 1)
            {
                throw new Refused("swarf.sweep-sections", faces == 0
                        ? $"Section {k + 1} encloses nothing, so there is nothing to sweep through there."
                        : $"Section {k + 1} has {faces} separate faces, and a sweep carries one from section to section.",
                    faces == 0 ? $"Close its outline. {number}" : $"Draw each in a sketch of its own and make a sweep of each, joining them after. {number}");
            }
        }

        var holes = sections.Select(s => s.Faces()[0].InnerWires().Count).ToList();
        var unlike = holes.FindIndex(h => h != holes[0]);
        return unlike < 0 ? sections : throw new Refused("swarf.sweep-holes",
            $"Section 1 has {Holes(holes[0])} and section {unlike + 1} has {Holes(holes[unlike])}, so a hole would have to start or stop part-way.",
            "Give every section the same number of holes; or sweep the outsides alone and cut the holes after.");

        static string Holes(int n) => n switch { 0 => "no hole", 1 => "one hole", _ => $"{n} holes" };
    }

    // Where along the path each section lies, left where it is: refused where the path doesn't cross it, or not in this order.
    // Round a loop the first is where the sweep starts, so the path is started there.
    private static double[] Found(ref Route route, System.Collections.Generic.List<Sketch> sections, System.Collections.Generic.List<Doubt> doubts)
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

    // How far a point in a face's plane is outside its outline; 0 within it, a hole in it or not.
    private static double Outside(Face face, Point3D point) =>
        Warned.Value(Kerf.Measurement.MeasureOperations.Distance(Kerf.Construction.ShapeFactory.VertexAt(point), Filled(Warned.Value(face.OuterWire())))).Value;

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

    private static (Part, SweepReport) One(Sketch profile, Route route, ModelSweepOptions options)
    {
        var swept = Warned.Value(global::Kerf.Modeling.Operations.Sweep(profile, route.Path, options));
        return (swept.Shape, swept.Report);
    }

    // One solid through every section. Kerf sweeps their outsides alone, so each hole is swept as they are and cut out.
    private static (Part, SweepReport) Several(System.Collections.Generic.List<Sketch> sections, Route route, ModelSweepOptions options, double[] at,
                                               System.Collections.Generic.List<Doubt> doubts)
    {
        if (route.Closed)
        {
            // Kerf 0.12.1 fails (engine.out-of-range) on a loop whose first section is before the path's start by as little as
            // rounding leaves, 1e-14 mm: so it is put a hair after it, far less than anything made could show.
            var face = sections[0].Faces()[0];
            var ((start, along), normal) = (route.At(0), Unit(face.NormalAt()));
            var behind = (start - face.Center()).Dot(normal) / along.Dot(normal);
            sections = [Placement.Translation(along * (behind + System.Math.Max(1e-9, 1e-12 * route.Length))) * sections[0], .. sections.Skip(1)];
        }

        var outsides = sections.Select(s => Filled(Warned.Value(s.Faces()[0].OuterWire()))).ToList();
        var (part, report) = Solid(outsides, route, options);
        Strayed(part, outsides, route, at, "the sweep", doubts);
        var holes = HolesOf(sections, route, at);
        if (holes.Count == 0)
        {
            return (part, report);
        }

        var left = part.Volume;
        for (var h = 0; h < holes.Count; h++)
        {
            var (hole, _) = Solid(holes[h], route, options);
            Strayed(hole, holes[h], route, at, holes.Count == 1 ? "its hole" : $"its hole {h + 1}", doubts);
            left -= hole.Volume;
            part = Warned.Value(part.Subtract(hole));
        }

        // A hole that is inside the outside all the way, and clear of the others, takes exactly its own volume.
        if (System.Math.Abs(part.Volume - left) > 1e-6 * System.Math.Max(System.Math.Abs(left), part.Volume) || part.Solids().Count != 1)
        {
            throw new Refused("swarf.sweep-holes", "Between the sections a hole breaks out of the profile, or runs into another, so the sweep would have a gap in its side.",
                "Leave more wall round the holes, or add a section where they come too close.");
        }

        return (part, report);
    }

    private static (Part, SweepReport) Solid(System.Collections.Generic.IReadOnlyList<Face> sections, Route route, ModelSweepOptions options)
    {
        var swept = Warned.Value(global::Kerf.Modeling.Operations.Sweep(sections, route.Path, options));
        return (new Part(((ModelShape)swept.Shape).Solids()), swept.Report);
    }

    // Each hole through the sections, filled, the same hole in each told by where it is in the profile, never by the order it was
    // drawn: the one nearest where the hole was in the section before, and it nearest to no other.
    private static System.Collections.Generic.List<System.Collections.Generic.List<Face>> HolesOf(System.Collections.Generic.List<Sketch> sections, Route route, double[] at)
    {
        var count = sections[0].Faces()[0].InnerWires().Count;
        if (count == 0)
        {
            return [];
        }

        var frames = Frames(route, null, null);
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

    // Kerf runs one smooth curve through three sections or more (and round a loop), which may swing past them: how far the solid
    // is from the path, measured on its own sides, against the sections either side. A side that swings through nothing Kerf refuses.
    private static void Strayed(Part part, System.Collections.Generic.List<Face> sections, Route route, double[] at, string what, System.Collections.Generic.List<Doubt> doubts)
    {
        if (sections.Count == 2 && !route.Closed)
        {
            return; // straight from the one to the other
        }

        var reach = sections.Select((s, k) => Reach(s, route.At(at[k]).Point)).ToList();
        var places = (System.Collections.Generic.List<double>)[.. at];
        if (route.Closed)
        {
            places.Add(route.Length);
            reach.Add(reach[0]);
        }

        // The sides' points, by how far along the path each is.
        const int rows = 64, across = 16;
        var points = new System.Collections.Generic.List<(double At, double Away)>();
        foreach (var face in part.Faces().Where(f => f.GeometryKind != GeometryKind.Plane))
        {
            for (var v = 0; v <= rows; v++)
            {
                for (var u = 0; u < across; u++)
                {
                    points.Add(route.Nearest(face.PositionAt((double)u / across, (double)v / rows)));
                }
            }
        }

        points.Sort((a, b) => a.At.CompareTo(b.At));
        var most = reach.Max();
        (double By, double At, int After)? swell = null, pinch = null;
        var step = route.Length / rows / 2;
        for (var k = 1; k < places.Count; k++)
        {
            var (from, to) = (places[k - 1], places[k]);
            var within = points.Where(p => p.At > from && p.At < to).ToList();
            foreach (var (s, away) in within)
            {
                if (away - System.Math.Max(reach[k - 1], reach[k]) is var by && by > (swell?.By ?? Swell * most))
                {
                    swell = (by, s, k);
                }
            }

            for (var s = from + step; s <= to - step; s += step)
            {
                // Wide enough to hold a whole row of points, two steps apart, wherever rounding puts them.
                var ring = within.Where(p => System.Math.Abs(p.At - s) <= step * 2.02).Select(p => p.Away).DefaultIfEmpty(double.NaN).Max();
                if (ring / System.Math.Min(reach[k - 1], reach[k]) is var share && share < (pinch?.By ?? Pinch))
                {
                    pinch = (share, s, k);
                }
            }
        }

        string Between(int k) => k < sections.Count ? $"sections {k} and {k + 1}" : $"section {k} and the first again";
        const string mend = "Add a section where it strays, space the sections more evenly, or change less from one to the next.";
        if (swell is { } out_)
        {
            doubts.Add(new Doubt("swarf.sweep-strays", $"Between {Between(out_.After)} {what} swings out past both of them by {F(out_.By, 2)} mm, near {P(route.At(out_.At).Point)}: it runs in one smooth curve through every section.", mend));
        }

        if (pinch is { } in_)
        {
            doubts.Add(new Doubt("swarf.sweep-strays", $"Between {Between(in_.After)} {what} pinches in to {F(in_.By * 100, 0)}% of the smaller of them, near {P(route.At(in_.At).Point)}: it runs in one smooth curve through every section.", mend));
        }

        if (route.Closed && what == "the sweep")
        {
            // Kerf's curve through the sections starts and ends at the first, and isn't turned smoothly there.
            double Slope(double near, double far) => (Ring(far) - Ring(near)) / System.Math.Abs(far - near);
            double Ring(double s) => points.Where(p => System.Math.Abs(p.At - s) <= step * 1.01).Select(p => p.Away).DefaultIfEmpty(reach[0]).Max();
            var (leaves, comes) = (Slope(step * 2, step * 4), Slope(route.Length - step * 2, route.Length - step * 4));
            var crease = System.Math.Abs(System.Math.Atan(leaves) + System.Math.Atan(comes)) * 180 / System.Math.PI;
            if (crease > 5)
            {
                doubts.Add(new Doubt("swarf.sweep-crease", $"Where the loop closes, at the first section, the sides meet at a crease of about {F(crease, 0)}°: Kerf doesn't smooth the join.",
                    "Start the loop where the shape changes least: put two like sections either side of the first, near it. Or start it where a crease won't show."));
            }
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
        if (rail.Spin * reach > System.Math.PI / 2)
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

            Meets = Nearest < Join ? path.At(NearestAt).Point : null;

            void Turning(double part, double by)
            {
                var (from, to) = (System.Math.Max(part - by, 0), System.Math.Min(part + by, 1));
                var (a, b, along) = (Across(from), Across(to), path.At(part * path.Length).Along);
                var turned = System.Math.Abs(System.Math.Atan2(a.Cross(b).Dot(along), a.Dot(b)));
                if (to > from && turned / ((to - from) * path.Length) is var fast && fast > Spin)
                {
                    (Spin, SpinsAt) = (fast, path.At(part * path.Length).Point);
                }
            }
        }

        public Wire Wire => _rail.Path;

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
        return (r == 0 ? 0 : r).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string P(Point3D p) => $"({F(p.X)}, {F(p.Y)}, {F(p.Z)}) mm";
    // </exported>
}
