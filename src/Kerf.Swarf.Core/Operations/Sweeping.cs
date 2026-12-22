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
            at = Found(ref route, sections, doubts);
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
            sections = Unturned(sections, route, at, frames, beside is not null ? "the Rail" : "the axis", doubts);
        }

        var options = new ModelSweepOptions { Frame = frame, Corners = corners, Multisection = sections.Count > 1 };
        var (part, report) = sections.Count == 1 ? One(sections[0], route, options) : Several(sections, route, options, at, frames, doubts);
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

    // Left where they are, sections must be drawn turned as the rail (or the axis to face) turns the profile between them. One drawn
    // as if nothing turned it is a shape Kerf takes as meant, so the sweep twists back on its way there, its holes to one another's
    // places: warned of where a section fits the one before it so, and doesn't as the sweep carries it. A circle about the path is
    // the same however it is turned, and Kerf joins where one starts to where the next does, which twisted would draw the sweep in
    // half-way (30 degrees lose a pipe a twentieth of its volume): so where it starts is turned for the maker.
    private static System.Collections.Generic.List<Sketch> Unturned(System.Collections.Generic.List<Sketch> sections, Route route, double[] at, System.Func<double, Placement> frames, string faced, System.Collections.Generic.List<Doubt> doubts)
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

        var placed = sections.ToList();
        for (var k = 1; k < sections.Count; k++)
        {
            var (point, along) = route.At(at[k]);
            var face = sections[k].Faces()[0];
            if (face.InnerWires().Prepend(Warned.Value(face.OuterWire())).All(w => Rings.Outline(w).Select(p => p.Point.DistanceTo(point)).ToList() is var far && far.Max() - far.Min() < 1e-7 * far.Max()))
            {
                var normal = Unit(face.NormalAt());
                var turn = (Turned(k) - Turned(0)) * System.Math.Sign(normal.Dot(along));
                placed[k] = Placement.Rotation(new Axis3D(point, new Direction3D(normal.X, normal.Y, normal.Z)), Angle.FromRadians(turn)) * sections[k];
                continue;
            }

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
                doubts.Add(new Doubt("swarf.sweep-section-unturned", $"Section {k + 1} is drawn the same way round as section {k}, but facing {faced} turns the profile {degrees}° between them, so the sweep twists back on the way, and a hole may run to another hole's place.",
                    $"Turn section {k + 1} by {degrees}° about the path, as {faced} turns the profile there; or choose At the start for Profile, which turns each section for you."));
            }
        }

        return placed;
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

    private static (Part, SweepReport) One(Sketch profile, Route route, ModelSweepOptions options)
    {
        var swept = Warned.Value(global::Kerf.Modeling.Operations.Sweep(profile, route.Path, options));
        return (swept.Shape, swept.Report);
    }

    // One solid through every section. Kerf sweeps their outsides alone, so each hole is swept as they are and cut out.
    private static (Part, SweepReport) Several(System.Collections.Generic.List<Sketch> sections, Route route, ModelSweepOptions options, double[] at,
                                               System.Func<double, Placement> frames, System.Collections.Generic.List<Doubt> doubts)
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
        var holes = HolesOf(sections, frames, at);
        var cut = holes.Select(h => Solid(h, route, options).Item1).ToList();
        Looked(across => [new Rings(part, outsides, route, at, frames, across), .. holes.Select((h, k) => new Rings(cut[k], h, route, at, frames, across))], route, at, doubts);
        if (cut.Count == 0)
        {
            return (part, report);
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

        return (part, report);
    }

    private static (Part, SweepReport) Solid(System.Collections.Generic.IReadOnlyList<Face> sections, Route route, ModelSweepOptions options)
    {
        var swept = Warned.Value(global::Kerf.Modeling.Operations.Sweep(sections, route.Path, options));
        return (new Part(((ModelShape)swept.Shape).Solids()), swept.Report);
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

    // Kerf runs one smooth curve through three sections or more (and round a loop), which may swing past them, and says nothing. So
    // the solid is looked at across the path, at places between each two sections, by one rule: at each place round it, how far that
    // side is from the side that faces it, through the material or across a hole or a gap, against what those two sections give
    // there, which is anything from the one to the other, and what a straight blend of them has on the way (a strip turned a quarter
    // round is a square half-way). Never the size of the whole, which a thin web or wall can all but vanish inside. Then whether it
    // has moved aside whole; and with holes, whether each is where its own sections put it.
    private static void Looked(System.Func<int, System.Collections.Generic.List<Rings>> read, Route route, double[] at, System.Collections.Generic.List<Doubt> doubts)
    {
        const string mend = "Add a section where it strays, space the sections more evenly, or change less from one to the next.";
        const string why = "it runs in one smooth curve through every section";
        const int coarse = 128, fine = 192; // places across each round side
        var all = read(coarse);
        if (all.Any(r => !r.Read))
        {
            doubts.Add(new Doubt("swarf.sweep-strays", "What the sweep does between its sections couldn't be measured, so nothing says whether it swells or pinches there.", "Look at it closely between the sections; add a section where it isn't as you want it."));
            return;
        }

        var (outside, holes) = (all[0], all.Count - 1);
        var each = System.Math.Clamp(240 / all.Count, 40, 100); // places round each outline and hole to measure from
        var curved = at.Length > 2 || route.Closed; // else it is straight from the one to the other
        if (curved)
        {
            // Read finely enough that a round side's chords are a thirtieth of the thinnest wall off it, or as near as is worth it.
            var rough = at.Max(a =>
            {
                var rings = all.Select(r => r.At(a)).ToList();
                var slice = new Slice(rings);
                return rings.Max(r => r.Sag) / rings.SelectMany((r, i) => r.Marks(each).Select(m => slice.Across(i, m, true)?.Wide ?? double.PositiveInfinity)).Min();
            });
            if (rough > 1.0 / 30 && read((int)System.Math.Min(coarse * System.Math.Ceiling(System.Math.Sqrt(30 * rough)), fine)) is var finer && finer.All(r => r.Read))
            {
                (all, outside) = (finer, finer[0]);
            }
        }

        var places = (System.Collections.Generic.List<double>)[.. at];
        if (route.Closed)
        {
            places.Add(route.Length);
        }

        // The ways the holes' middles go from section to section, each square to those before it (Placed).
        var ways = new System.Collections.Generic.List<double[]>();
        foreach (var way in at.Select(a => Centres(all.Select(r => r.At(a)))).Append([.. Enumerable.Range(0, 2 * holes).Select(n => 1.0 - n % 2)]).Append([.. Enumerable.Range(0, 2 * holes).Select(n => (double)(n % 2))]))
        {
            var left = Less(way);
            var size = System.Math.Sqrt(left.Sum(x => x * x));
            if (size > 1e-6 * System.Math.Sqrt(way.Sum(x => x * x)))
            {
                ways.Add([.. left.Select(x => x / size)]);
            }
        }


        const int steps = 16;
        for (var k = 1; k < places.Count; k++)
        {
            var between = k < at.Length ? $"sections {k} and {k + 1}" : $"section {k} and the first again";
            var (from, to) = (places[k - 1], places[k]);
            var before = all.Select(r => r.At(from)).ToList();
            var after = all.Select(r => r.At(to)).ToList();
            var marks = all.Select(r => r.At((from + to) / 2).Marks(each)).ToList();
            var given = curved ? new[] { before, after }.Select(r => Gauged(r, marks)).ToArray() : [];
            // The furthest each strays, by what it is of (the material, a gap, any of the holes) and which way.
            var worst = new System.Collections.Generic.Dictionary<(string Of, string Way), (double By, double Wide, string Said)>();
            for (var n = 1; n < steps; n++)
            {
                var part = (double)n / steps;
                var s = from + (to - from) * part;
                var here = all.Select(r => r.At(s)).ToList();
                Placed(here, s);
                if (!curved)
                {
                    continue;
                }

                var mixed = here.Select((r, i) => r.Between(before[i], after[i], part)).ToList();
                System.Collections.Generic.List<Gauge>? blended = null; // dear, and seldom needed
                var now = Gauged(here, marks);
                for (var g = 0; g < now.Count; g++)
                {
                    if (now[g].Is is not { } found || given[0][g].Is is null || given[1][g].Is is null)
                    {
                        continue; // nothing faces it, or didn't
                    }

                    // What they give there: how far it is there to whatever faces it, and how far the same two places are apart. Either
                    // alone may be another width than this, where what faces a place near a corner is one side and then another.
                    var (ring, mark, met) = (now[g].Ring, marks[now[g].Ring][now[g].Of], found);
                    double Apart(System.Collections.Generic.List<Ring> rings)
                    {
                        var (a, b) = (rings[ring].On(mark), rings[met.Ring].On(met.Mark >= 1 ? met.Mark - 1 : met.Mark));
                        return System.Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
                    }

                    var (one, other, mid) = (Apart(before), Apart(after), Apart(mixed));
                    if (found.Wide <= (1 + Stray) * System.Math.Max(System.Math.Max(one, other), mid) && found.Wide >= (1 - Stray) * System.Math.Min(System.Math.Min(one, other), mid))
                    {
                        continue;
                    }

                    var (first, second) = (given[0][g].Is!.Value.Wide, given[1][g].Is!.Value.Wide);
                    if (found.Wide <= (1 + Stray) * System.Math.Max(first, second) && found.Wide >= (1 - Stray) * System.Math.Min(first, second))
                    {
                        continue;
                    }

                    var blend = blended ??= Gauged(mixed, marks);
                    if (blend[g].Is is null)
                    {
                        continue;
                    }

                    var (least, most) = (Near(false), Near(true));
                    var what = !now[g].Solid ? now[g].Ring == 0 ? "the gap in its side" : holes == 1 ? "its hole" : $"its hole {now[g].Ring}" : "the sweep";
                    var (unit, of) = now[g].Solid ? ("mm thick", "solid") : ("mm across", now[g].Ring == 0 ? "gap" : "hole");
                    string Where() => P(here[0].Place(found.X, found.Y));
                    most.Wide = System.Math.Max(most.Wide, System.Math.Max(System.Math.Max(one, other), mid));
                    least.Wide = System.Math.Min(least.Wide, System.Math.Min(System.Math.Min(one, other), mid));
                    if (found.Wide > (1 + Stray) * most.Wide && found.Cost > (1 + Stray) * most.Cost)
                    {
                        Note(of, "swells", found.Wide / most.Wide - 1, found.Wide, () => $"{what} swells to {Figure(found.Wide)} {unit} near {Where()}, where they give at most {Figure(most.Wide)}");
                    }
                    else if (found.Wide < (1 - Stray) * least.Wide && found.Cost < (1 - Stray) * least.Cost)
                    {
                        Note(of, "pinches", least.Wide / System.Math.Max(found.Wide, 1e-9) - 1, found.Wide, () => $"{what} pinches in to {Figure(found.Wide)} {unit} near {Where()}, where they give at least {Figure(least.Wide)}");
                    }

                    // The least or the most they give there, or a little to either side: as far as it may move aside unsaid.
                    (double Wide, double Cost) Near(bool most)
                    {
                        var (wide, cost) = (most ? 0 : double.PositiveInfinity, most ? 0 : double.PositiveInfinity);
                        foreach (var (gauges, rings) in new[] { (given[0], before), (given[1], after), (blend, before) })
                        {
                            var beside = Stray * rings[0].Most;
                            foreach (var by in gauges)
                            {
                                if (by.Ring == now[g].Ring && by.Solid == now[g].Solid && by.Is is { } it && System.Math.Abs(by.X - gauges[g].X) < beside && System.Math.Abs(by.Y - gauges[g].Y) < beside)
                                {
                                    (wide, cost) = most ? (System.Math.Max(wide, it.Wide), System.Math.Max(cost, it.Cost)) : (System.Math.Min(wide, it.Wide), System.Math.Min(cost, it.Cost));
                                }
                            }
                        }

                        return (wide, cost);
                    }
                }

                for (var i = 0; i < all.Count; i++)
                {
                    if (here[i].Aside(before[i], after[i]) is var aside && aside > Stray * System.Math.Max(before[i].Most, after[i].Most))
                    {
                        var what = i == 0 ? "the sweep" : holes == 1 ? "its hole" : $"its hole {i}";
                        Note(i == 0 ? "solid" : "hole", "aside", aside / here[i].Most, here[i].Most, () => $"{what} swings {Figure(aside)} mm to one side of them, near {P(route.At(s).Point)}");
                    }
                }
            }

            foreach (var (_, _, said) in worst.Values.OrderByDescending(w => w.By))
            {
                doubts.Add(new Doubt("swarf.sweep-strays", $"Between {between} {said}: {why}.", mend));
            }

            void Note(string of, string way, double by, double wide, System.Func<string> said)
            {
                // Of places that stray as much for their size, the widest: not the last sliver of a sharp edge.
                if (!worst.TryGetValue((of, way), out var most) || by > most.By * 1.05 || by > most.By / 1.05 && wide > most.Wide)
                {
                    worst[(of, way)] = (by, wide, said());
                }
            }
        }

        if (route.Closed && outside.Crease() is var crease && crease > 5)
        {
            // Kerf's curve through the sections starts and ends at the first, and isn't turned smoothly there.
            doubts.Add(new Doubt("swarf.sweep-crease", $"Where the loop closes, at the first section, the sides meet at a crease of about {F(crease, 0)}°: Kerf doesn't smooth the join.",
                "Start the loop where the shape changes least: put two like sections either side of the first, near it. Or start it where a crease won't show."));
        }

        // The proof, on the solid, that each hole is its own all the way: Kerf puts every hole of a place somewhere between where its
        // sections have it, by the same shares for each. Were one joined to another's place, or carried in another frame than it was
        // matched in, no shares would do.
        void Placed(System.Collections.Generic.List<Ring> here, double s)
        {
            if (holes < 2)
            {
                return;
            }

            var off = Less(Centres(here)).Max(System.Math.Abs);
            var apart = Enumerable.Range(1, holes).SelectMany(i => Enumerable.Range(1, i - 1).Select(j => System.Math.Sqrt(System.Math.Pow(here[i].X - here[j].X, 2) + System.Math.Pow(here[i].Y - here[j].Y, 2)))).Min();
            if (off > 0.1 * apart)
            {
                throw new Refused("swarf.sweep-holes", $"Near {P(route.At(s).Point)} the holes aren't where their sections put them, by {F(off, 2)} mm, so which is which can't be sure.",
                    "Sweep the outside alone, and cut each hole after with a sweep of its own along the same path.");
            }

        }

        static double[] Centres(System.Collections.Generic.IEnumerable<Ring> rings) => [.. rings.Skip(1).SelectMany(r => new[] { r.X, r.Y })];

        double[] Less(double[] of)
        {
            foreach (var way in ways)
            {
                var along = of.Zip(way, (a, b) => a * b).Sum();
                of = [.. of.Zip(way, (a, b) => a - along * b)];
            }

            return of;
        }
    }

    /// <summary>A place round a slice, and how far it is there through the material, or across the hole or the gap outside it.</summary>
    private readonly record struct Gauge(int Ring, int Of, bool Solid, double X, double Y, Facing? Is);

    /// <summary>The side that faces a place: how far off it is, that made dearer the less squarely it faces, half-way between them, and
    /// where it is met.</summary>
    private readonly record struct Facing(double Wide, double Cost, double X, double Y, int Ring, double Mark);

    private static System.Collections.Generic.List<Gauge> Gauged(System.Collections.Generic.List<Ring> rings, System.Collections.Generic.List<System.Collections.Generic.List<double>> marks)
    {
        var slice = new Slice(rings);
        return [.. marks.SelectMany((of, i) => of.SelectMany((m, n) => new[] { true, false }.Select(solid => rings[i].On(m) is var at ? new Gauge(i, n, solid, at.X, at.Y, slice.Across(i, m, solid)) : default)))];
    }

    /// <summary>A swept solid cut across the path at one place: its outline and its holes, as the straight sides between their points.</summary>
    private sealed class Slice
    {
        private readonly System.Collections.Generic.List<Ring> _rings;
        // Each side's ring, its mark at its start and on to its end, its start, the way along it, and the way square to it into the material, of length 1.
        private readonly (int Ring, double Mark, double To, double X, double Y, double Dx, double Dy, double Nx, double Ny)[] _sides;

        public Slice(System.Collections.Generic.List<Ring> rings)
        {
            _rings = rings;
            _sides = [.. rings.SelectMany((r, i) => r.Sides(i > 0).Select(d => (i, d.Mark, d.To, d.X, d.Y, d.Dx, d.Dy, d.Nx, d.Ny)))];
        }

        /// <summary>
        /// How far a place on a ring is from the nearest side that faces it, through the material or away from it; null where none does.
        /// Two sides face each other where the way between them is within 44 degrees of square to both, so the two sides of a square
        /// corner don't. Its cost is that distance, the dearer the less squarely they face: least at the width a maker would measure,
        /// and never jumping as a side comes to face or stops.
        /// </summary>
        public Facing? Across(int ring, double mark, bool solid) =>
            // Whether another side is in the way is dear to ask, and it seldom is: so asked of the nearest alone, then of each.
            Nearest(ring, mark, solid, false) is not { } found ? null
            : _rings[ring].On(mark) is var at && Clear(at.X, at.Y, 2 * found.X - at.X, 2 * found.Y - at.Y) ? found : Nearest(ring, mark, solid, true);

        private Facing? Nearest(int ring, double mark, bool solid, bool clear)
        {
            const double facing = 0.7193; // the cosine of 44 degrees
            var (x, y) = _rings[ring].On(mark);
            var (nx, ny) = _rings[ring].Into(mark, ring > 0);
            var sign = solid ? 1 : -1;
            (nx, ny) = (nx * sign, ny * sign);
            Facing? best = null;
            var least = double.PositiveInfinity;
            foreach (var side in _sides)
            {
                // How far it is in front of that side: no place on it is nearer.
                var ahead = ((x - side.X) * side.Nx + (y - side.Y) * side.Ny) * sign;
                if (ahead <= 1e-9 || ahead >= least)
                {
                    continue;
                }

                var foot = System.Math.Clamp(((x - side.X) * side.Dx + (y - side.Y) * side.Dy) / (side.Dx * side.Dx + side.Dy * side.Dy), 0, 1);
                var against = -(nx * side.Nx + ny * side.Ny) * sign;
                var hit = against > 1e-9
                    ? System.Math.Clamp(((x + nx * ahead / against - side.X) * side.Dx + (y + ny * ahead / against - side.Y) * side.Dy) / (side.Dx * side.Dx + side.Dy * side.Dy), 0, 1)
                    : foot;
                for (var n = 0; n < (hit == foot ? 1 : 3); n++)
                {
                    var part = foot + (hit - foot) * n / 2;
                    var (qx, qy) = (side.X + side.Dx * part, side.Y + side.Dy * part);
                    var wide = System.Math.Sqrt((qx - x) * (qx - x) + (qy - y) * (qy - y));
                    var (from, to) = (((qx - x) * nx + (qy - y) * ny) / wide - facing, ahead / wide - facing);
                    if (from <= 0 || to <= 0)
                    {
                        continue;
                    }

                    var cost = wide * (1 - facing) * (1 - facing) / (from * to);
                    if (cost < least && (!clear || Clear(x, y, qx, qy)))
                    {
                        (least, best) = (cost, new Facing(wide, cost, (x + qx) / 2, (y + qy) / 2, side.Ring, side.Mark + side.To * part));
                    }
                }
            }

            return best;
        }

        // Whether no side is in the way between two places.
        private bool Clear(double x, double y, double qx, double qy)
        {
            var (dx, dy) = (qx - x, qy - y);
            foreach (var side in _sides)
            {
                var cross = dx * side.Dy - dy * side.Dx;
                if (cross == 0)
                {
                    continue;
                }

                var along = ((side.X - x) * side.Dy - (side.Y - y) * side.Dx) / cross;
                var on = ((side.X - x) * dy - (side.Y - y) * dx) / cross;
                if (along is > 1e-6 and < 1 - 1e-6 && on is >= 0 and <= 1)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>The outline of a swept solid at one place along the path, flat, in the frame the sweep carries its profile in there:
    /// each point with its mark, how far round the first section's outline the line it is on set off from (0 to 1).</summary>
    private sealed class Ring
    {
        private readonly (double Mark, double X, double Y)[] _points;
        private readonly double _round;
        private readonly System.Func<double, double, Point3D> _place;

        public Ring(System.Collections.Generic.IEnumerable<(double Mark, double X, double Y)> points, System.Func<double, double, Point3D> place)
        {
            _place = place;
            _points = [.. points.OrderBy(p => p.Mark)];
            var (x0, y0) = (_points[0].X, _points[0].Y); // measured from one of its own points, so being far off the path loses nothing
            double area = 0, x = 0, y = 0;
            for (var k = 0; k < _points.Length; k++)
            {
                var (a, b) = (_points[k], _points[(k + 1) % _points.Length]);
                var cross = (a.X - x0) * (b.Y - y0) - (b.X - x0) * (a.Y - y0);
                (area, x, y) = (area + cross / 2, x + (a.X + b.X - 2 * x0) * cross / 6, y + (a.Y + b.Y - 2 * y0) * cross / 6);
            }

            _round = System.Math.Sign(area);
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

        /// <summary>What it would be were it part of the way straight from one ring to another.</summary>
        public Ring Between(Ring one, Ring other, double part) => new(_points.Select(p =>
        {
            var (a, b) = (one.On(p.Mark), other.On(p.Mark));
            return (p.Mark, a.X + (b.X - a.X) * part, a.Y + (b.Y - a.Y) * part);
        }), _place);

        /// <summary>Where a place in it is.</summary>
        public Point3D Place(double x, double y) => _place(x, y);

        /// <summary>The straight sides between its points, each with the way into the material: inwards, or outwards of a hole.</summary>
        public System.Collections.Generic.IEnumerable<(double Mark, double To, double X, double Y, double Dx, double Dy, double Nx, double Ny)> Sides(bool hole)
        {
            var into = hole ? -_round : _round;
            for (var k = 0; k < _points.Length; k++)
            {
                var (dx, dy, length) = Side(k);
                if (length > 1e-9 * Most)
                {
                    yield return (_points[k].Mark, (k + 1 < _points.Length ? _points[k + 1].Mark : _points[0].Mark + 1) - _points[k].Mark, _points[k].X, _points[k].Y, dx, dy, -dy * into / length, dx * into / length);
                }
            }
        }

        private (double Dx, double Dy, double Length) Side(int k)
        {
            var (a, b) = (_points[k], _points[(k + 1) % _points.Length]);
            var (dx, dy) = (b.X - a.X, b.Y - a.Y);
            return (dx, dy, System.Math.Sqrt(dx * dx + dy * dy));
        }

        /// <summary>The way into the material at a mark, of length 1.</summary>
        public (double X, double Y) Into(double mark, bool hole)
        {
            // Its side there, past any of no length.
            var k = (Before(mark) + _points.Length) % _points.Length;
            for (var n = 0; n < _points.Length && Side(k).Length <= 1e-9 * Most; n++)
            {
                k = (k + 1) % _points.Length;
            }

            var (dx, dy, length) = Side(k);
            var into = hole ? -_round : _round;
            return (-dy * into / length, dx * into / length);
        }

        /// <summary>How far its sides are off the round ones they stand for, at the most: a corner isn't one.</summary>
        public double Sag => Turns().Max(t => t.Turn < 0.5 ? t.Length * t.Turn / 8 : 0);

        /// <summary>Marks to measure from, about <paramref name="count"/> evenly round it, and one on every side between two corners; at a
        /// corner part-way along the side, where it faces one way.</summary>
        public System.Collections.Generic.List<double> Marks(int count)
        {
            const double corner = 0.35; // 20 degrees
            var turns = Turns();
            var step = turns.Sum(t => t.Length) / count;
            var (marks, since) = (new System.Collections.Generic.List<double>(), step);
            foreach (var (k, length, turn) in turns)
            {
                since = turn > corner ? step : since + length;
                if (since < step)
                {
                    continue;
                }

                since = 0;
                if (turn <= corner && length < step)
                {
                    marks.Add(_points[k].Mark); // round a curve, the point on it, not its chord's middle inside it
                    continue;
                }

                var next = k + 1 < _points.Length ? _points[k + 1].Mark : _points[0].Mark + 1;
                var pieces = (int)System.Math.Ceiling(length / step);
                marks.AddRange(Enumerable.Range(0, pieces).Select(n => _points[k].Mark + (next - _points[k].Mark) * (n + 0.5) / pieces).Select(m => m >= 1 ? m - 1 : m));
            }

            return marks;
        }

        // Each side with any length: its number, its length, and how far round it has turned from the one before, in radians.
        private System.Collections.Generic.List<(int K, double Length, double Turn)> Turns()
        {
            System.Collections.Generic.List<int> sides = [.. Enumerable.Range(0, _points.Length).Where(k => Side(k).Length > 1e-9 * Most)];
            return [.. sides.Select((k, n) =>
            {
                var (a, b) = (Side(sides[(n + sides.Count - 1) % sides.Count]), Side(k));
                return (k, b.Length, System.Math.Abs(System.Math.Atan2(a.Dx * b.Dy - a.Dy * b.Dx, a.Dx * b.Dx + a.Dy * b.Dy)));
            })];
        }

        /// <summary>How far its middle is past the way from one ring's to another's, at either end of it.</summary>
        public double Aside(Ring one, Ring other)
        {
            var (x, y, wx, wy) = (X - one.X, Y - one.Y, other.X - one.X, other.Y - one.Y);
            var way = System.Math.Sqrt(wx * wx + wy * wy);
            if (way < Stray * System.Math.Max(one.Most, other.Most))
            {
                return System.Math.Sqrt(x * x + y * y) - way;
            }

            var along = (x * wx + y * wy) / way;
            return System.Math.Max(System.Math.Max(-along, along - way), 0);
        }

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

        private sealed record Run(double Mark, double To, System.Func<double, Point3D> At);

        public Rings(Part part, System.Collections.Generic.IReadOnlyList<Face> sections, Route route, double[] at, System.Func<double, Placement> frames, int across)
        {
            (_route, _frames) = (route, frames);
            var outline = Outline(Warned.Value(sections[0].OuterWire()));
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
                    for (var u = 0; u <= across; u++)
                    {
                        var place = u;
                        runs.Add(new Run(marks[u].Mark, along, s => On(place, one ? route.Share(s, from, along) : (s - from) / (along - from))));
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
                        runs.Add(new Run(mark, along, s => start + (stop - start) * ((s - from) / (along - from))));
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

        private System.Collections.Generic.List<(double Mark, Point3D Point)> Points(double s)
        {
            var runs = (_stretches.Find(x => s <= x.To) is { Runs: not null } found ? found : _stretches[^1]).Runs;
            return [.. runs.OrderBy(r => r.Mark).Select(r => (r.Mark, r.At(s)))];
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
            var x = Unit(Square(frame.XDirection.ToVector(), normal));
            var y = normal.Cross(x);
            y = y.Dot(frame.YDirection.ToVector()) < 0 ? y * -1 : y;
            var off = (points[0].Point - frame.Origin).Dot(normal);
            return new Ring(points.Select(p => (p.Mark, (p.Point - frame.Origin).Dot(x), (p.Point - frame.Origin).Dot(y))),
                (a, b) => frame.Origin + x * a + y * b + normal * off);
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
        return (r == 0 ? 0 : r).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
    }

    // A measured size: to three figures, as near as places along a curve measure it, or to two below a millimetre.
    private static string Figure(double x) => F(x, System.Math.Clamp((x < 1 ? 1 : 2) - (int)System.Math.Floor(System.Math.Log10(System.Math.Max(x, 1e-3))), 0, 4));

    private static string P(Point3D p) => $"({F(p.X)}, {F(p.Y)}, {F(p.Z)}) mm";
    // </exported>
}
