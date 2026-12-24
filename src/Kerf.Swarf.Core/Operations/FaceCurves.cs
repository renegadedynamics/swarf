using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;
using static Kerf.Modeling.Operations;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of the curves taken from faces and from other curves (docs/kerf-features.md, steps 25 to 27): an opening left in faces,
/// a bridge between two curves, a curve projected onto faces, where two faces meet, and one from two views. One piece of code, which
/// the nodes run and the C# export writes into the class it exports (C9: it runs without Swarf). Between the markers only Kerf,
/// System and LINQ are used, and every type is written as the exported file's usings find it.
/// <para>
/// The curves are Kerf's. What is Swarf's: which of several is meant is never guessed; which end of a curve a bridge leaves; and that each is
/// looked at again on the faces and at the ends it was asked for.
/// </para>
/// </summary>
public static class FaceCurves
{
    // <exported>
    // Off what it should lie on by more than this, a curve is said to be: less than any printer or mill can show.
    private const double Noticed = 0.001;

    // Two places are about equally near where the further is no more than this many times as far: which was meant can't be told.
    private const double AsNear = 1.1;

    // Two ends nearer than this are one place, as a curve through points takes them.
    private const double Join = 1e-4;

    /// <summary>The error of a curve that took longer than it was given.</summary>
    public const string OutOfTime = "swarf.curve-out-of-time";

    /// <summary>A curve, what was found of it (each a name, its words with {0} and {1} for lengths, those lengths in millimetres, and whether they were
    /// only measured), and what is said of it.</summary>
    public sealed record Made(System.Collections.Immutable.ImmutableList<Curve> Curve, System.Collections.Generic.IReadOnlyList<(string Name, string Said, double[] Lengths, bool Measured)> Found,
        System.Collections.Generic.IReadOnlyList<(string Code, string Said, string Try)> Said);

    /// <summary>The curve as the exported code has it, what Swarf warns of kept.</summary>
    public static System.Collections.Immutable.ImmutableList<Curve> Kept(Made made)
    {
        foreach (var (code, said, _) in made.Said)
        {
            Warned.Add(code, said);
        }

        return made.Curve;
    }

    // ----- An opening

    /// <summary>
    /// The open edge round a hole left where faces are joined edge to edge, as one closed curve: Kerf's Openings. <paramref name="which"/> is <c>only</c>,
    /// refused where there are several, so none is taken without a word; <c>largest</c>, the longest way round; or <c>near</c>, the one nearest a point.
    /// </summary>
    public static Made Opening(object given, string which, Vector3D? near = null)
    {
        const string nothing = "The faces close all round, so there is no opening between them.";
        if (given is Part)
        {
            throw new Refused("swarf.opening-none", "A solid is closed all round, so it has no opening.", "Pick the faces round the hole, not the solid. For the mouth of a bored hole, pick the edge round it.");
        }

        var faces = new System.Collections.Generic.List<Face>();
        foreach (var (face, _) in Patches.FacesOf(given, null))
        {
            if (!faces.Any(f => f.IsSame(face)))
            {
                faces.Add(face);
            }
        }

        if (faces.Count == 0)
        {
            throw new Refused("swarf.opening-no-faces", "There are no faces to look for an opening in.", "Pick the faces round the hole, or give a surface, or a List of these.");
        }

        var found = Warned.Kept(Openings(faces.Select(f => (IShape)f))).Value.Select(o =>
        {
            var edges = o.Edges.Where(e => e.Length > 1e-9).ToList();
            var places = edges.SelectMany(e => Enumerable.Range(0, 9).Select(k => e.PositionAt(k / 8.0))).ToList();
            return (Opening: o, Edges: edges, Round: edges.Sum(e => e.Length), Middle: Middle(places), Across: Across(places));
        }).Where(o => o.Edges.Count > 0).OrderByDescending(o => System.Math.Round(o.Round, 6)).ThenBy(o => System.Math.Round(o.Middle.Z, 6)).ThenBy(o => System.Math.Round(o.Middle.X, 6)).ThenBy(o => System.Math.Round(o.Middle.Y, 6)).ToList();
        if (found.Count == 0)
        {
            throw new Refused("swarf.opening-none", nothing, "Enclose makes a solid of faces that close. For the mouth of a bored hole, pick the edge round it.");
        }

        string One((Opening Opening, System.Collections.Generic.List<Edge> Edges, double Round, Point3D Middle, double Across) o) => $"{F(o.Round)} mm round, about {P(o.Middle)}";
        var chosen = found[0];
        if (which == "near" && near is { } to)
        {
            var off = found.Select(o => (O: o, Off: o.Edges.Min(e => ((Shape)e).DistanceTo(Point(to))))).OrderBy(o => o.Off).ToList();
            if (off.Count > 1 && off[1].Off <= (AsNear * off[0].Off) + Join)
            {
                throw new Refused("swarf.opening-either", $"The point {P(Point(to))} is about as near one opening as another: {One(off[0].O)}; and {One(off[1].O)}.", "Put the point on the edge of the one you mean.");
            }

            chosen = off[0].O;
        }
        else if (found.Count > 1 && which == "only")
        {
            throw new Refused("swarf.opening-several", $"The faces leave {found.Count} openings: {string.Join("; ", found.Take(6).Select((o, k) => $"{k + 1}, {One(o)}"))}{(found.Count > 6 ? $"; and {found.Count - 6} smaller" : "")}. The outer edge of a sheet is one too.",
                "Choose which with Which: the largest, or the one nearest a point.");
        }
        else if (found.Count > 1 && System.Math.Abs(found[0].Round - found[1].Round) < 1e-6 * found[0].Round)
        {
            throw new Refused("swarf.opening-either", $"Two of the openings are the largest: {One(found[0])}; and {One(found[1])}.", "Set Which to Nearest a point, and put the point on the edge of the one you mean.");
        }

        if (chosen.Opening.Loop is null)
        {
            throw new Refused("swarf.opening-not-a-loop", $"The opening about {P(chosen.Middle)} doesn't go round and close: its edges stop, or more than two meet at one place.",
                "Leave out a face that touches the others at a corner alone, or join the faces edge to edge there first.");
        }

        var said = new System.Collections.Generic.List<(string, string, string)>();
        if (which == "near" && near is { } point)
        {
            Far(said, "opening", Point(point), chosen.Edges.Min(e => ((Shape)e).DistanceTo(Point(point))), chosen.Across);
        }

        foreach (var left in Lists.ItemsOff("faces", given, "curve"))
        {
            said.Add(("swarf.opening-item-off", left, Lists.TurnOn));
        }

        // A seam between faces that all but meet leaves two edges beside each other, or one long thin loop: no hole anyone would fill.
        if (chosen.Opening.Gap is { } gap && gap.Value <= System.Math.Min(0.01, 0.01 * chosen.Round))
        {
            said.Add(("swarf.opening-seam", $"This is a seam between faces that nearly meet, not a hole: it is {F(gap.Value)} mm wide at most{(chosen.Opening.GapAt is { } at ? $", near {P(at)}" : "")}.",
                "Make the faces meet exactly, edge to edge: draw both from the same curve."));
        }

        return new Made(SpaceCurves.OfEdges(chosen.Edges),
        [
            ("Openings", found.Count == 1 ? "1, this one" : $"{found.Count}, of which this is {found.IndexOf(chosen) + 1}, counted from the largest", [], false),
            ("Across", "{0}", [chosen.Across], false),
        ], said);
    }

    // What is said where a point that was to choose one of several is further from it than it is across: it may have been meant for one that has gone.
    private static void Far(System.Collections.Generic.List<(string, string, string)> said, string what, Point3D point, double off, double across)
    {
        if (off > across)
        {
            said.Add(("swarf.nearest-is-far", $"The point {P(point)} is {F(off)} mm from the nearest {what}, which is only {F(across)} mm across, so it may have been meant for another.", $"Put the point on the {what} you mean."));
        }
    }

    // ----- A bridge

    /// <summary>One end of a bridge: the curve, where on it (<c>nearer</c>, <c>start</c>, <c>end</c> or <c>part</c>), how far along for part-way, whether it goes the
    /// other way from there, and how far it carries on before it turns.</summary>
    public sealed record End(object Curve, string At = "nearer", double Part = 0.5, bool OtherWay = false, double Reach = 1);

    // Where an end may be: its place, which edge it is on and how far along that as a part of its length, and what it is called.
    private sealed record Place(Point3D At, Edge Edge, double Along, bool Inside, string Name);

    /// <summary>
    /// A curve from one curve to another that carries on from each with no corner, and bending as each does where <paramref name="curvature"/> is asked: Kerf's
    /// BridgeCurve. From an end of a curve it carries on outwards; from part-way along one it leaves the way the curve goes, and arrives so.
    /// </summary>
    public static Made Bridge(End from, End to, bool curvature = true)
    {
        var (first, second) = (Places(from, "From", arriving: false), Places(to, "To", arriving: true));
        var pairs = (from a in first from b in second select (A: a, B: b, Far: a.At.DistanceTo(b.At))).OrderBy(p => p.Far).ToList();
        if (pairs.Count > 1 && pairs[1].Far <= (AsNear * pairs[0].Far) + Join)
        {
            var (one, two) = (pairs[0], pairs[1]);
            throw new Refused("swarf.bridge-either-end", $"Which ends to join can't be told: {one.A.Name} at {P(one.A.At)} and {one.B.Name} at {P(one.B.At)} are {F(one.Far)} mm apart, and {two.A.Name} at {P(two.A.At)} and {two.B.Name} at {P(two.B.At)} are {F(two.Far)} mm.",
                "Set From where and To where to the start or the end of each.");
        }

        var (a1, b1, far) = pairs[0];
        if (far < Join)
        {
            throw new Refused("swarf.points-together", $"The two curves already meet, at {P(a1.At)}, so there is nothing to bridge.", "Choose other ends of them.");
        }

        var smooth = curvature ? GeometricContinuity.G2 : GeometricContinuity.G1;
        var made = Warned.Kept(BridgeCurve.Make(
            new BridgeEnd(a1.Edge, a1.Along) { Continuity = smooth, Weight = from.Reach, Flip = a1.Inside && from.OtherWay },
            new BridgeEnd(b1.Edge, b1.Along) { Continuity = smooth, Weight = to.Reach, Flip = b1.Inside && to.OtherWay })).Value;
        // Asked again of the curve that was made: that it runs from the one place to the other.
        if (made.PositionAt(0).DistanceTo(a1.At) > 1e-6 || made.PositionAt(1).DistanceTo(b1.At) > 1e-6)
        {
            throw new Refused("swarf.bridge-missed", $"The bridge doesn't run from {P(a1.At)} to {P(b1.At)}, so it was refused.", "Please report it, with the file.");
        }

        var (start, end) = (made.Report.Start, made.Report.End);
        var angle = System.Math.Max(start.TangentAngle?.Degrees ?? 0, end.TangentAngle?.Degrees ?? 0);
        var found = new System.Collections.Generic.List<(string, string, double[], bool)>
        {
            ("Joins", $"{a1.Name} to {b1.Name}, with no corner{(curvature ? ", bending as each does" : "")}{(angle > 1e-3 ? $", to within {N(System.Math.Ceiling(angle * 1e3) / 1e3)}°" : "")}", [], false),
        };
        if (made.Report.MaxCurvature.Value is var most && most > 1e-9)
        {
            // Down, so that what is said is never larger than what a sweep may be.
            found.Add(("Tightest bend", "a radius of {0}", [1 / most], true));
        }

        return new Made(System.Collections.Immutable.ImmutableList.Create<Curve>(made), found, []);
    }

    private static System.Collections.Generic.IReadOnlyList<Place> Places(End end, string input, bool arriving)
    {
        if (end.At != "nearer" && end.Curve is (System.Collections.Generic.IEnumerable<Edge> or System.ValueTuple<ModelShape, ShapeList<Edge>>) and not Sketch)
        {
            // Which end of picked edges is the start goes by a rule, so a change to the solid may swap them, and a bridge would go to the other without a word.
            // A Curve from edges remembers which it was, and says when it changes.
            throw new Refused("swarf.bridge-picked-edges", $"{input} is edges picked on a solid, whose start and end a change to the solid may swap.",
                $"Put a Curve from edges between, which remembers where it starts, and give that as {input}; or set {input} where to Nearer end.");
        }

        var course = SpaceCurves.CourseOf(end.Curve);
        var said = input == "From" ? "the first curve" : "the second curve";
        var last = course.Stretches[^1];
        if (end.At != "part")
        {
            if (course.Closed)
            {
                throw new Refused("swarf.bridge-closed", $"{input} is a closed curve, which has no ends to bridge from.", $"Set {input} where to Part-way along.");
            }

            var starts = new Place(course.At(0), course.Stretches[0].Run, 0, false, $"the start of {said}");
            var ends = new Place(course.At(course.Length), last.Run, 1, false, $"the end of {said}");
            return end.At switch { "start" => [starts], "end" => [ends], _ => [starts, ends] };
        }

        if (!(end.Part >= 0 && end.Part <= 1))
        {
            throw new Refused("swarf.wrong-argument", $"{input} part must be from 0 to 1, and it is {N(end.Part)}.", "0 is the curve's start, 0.5 half way, 1 its end.");
        }

        var name = $"{N(end.Part * 100)}% along {said}";
        var (run, into) = course.FromStart();
        var left = (end.Part * course.Length) + into;
        left = course.Closed && left > course.Length ? left - course.Length : left;
        // At a joint between two of its edges, the bridge carries on from the one it leaves, or to the one it runs on into: with that one's bend.
        var onwards = arriving != end.OtherWay;
        for (var k = 0; k < run.Count; k++)
        {
            var (length, at) = (run[k].Length, left);
            left -= length;
            if (at > length + 1e-6 || (at > length - 1e-6 && onwards && (k < run.Count - 1 || course.Closed)))
            {
                continue;
            }

            var along = System.Math.Clamp(at / length, 0, 1);
            if (at < 1e-6 && !onwards && (k > 0 || course.Closed))
            {
                var before = run[(k + run.Count - 1) % run.Count];
                return [new Place(before.End, before.Run, 1, run.Count == 1, name)];
            }

            var inside = at > 1e-6 && at < length - 1e-6;
            return [new Place(run[k].Run.PositionAt(along), run[k].Run, inside ? along : System.Math.Round(along), inside || (run.Count == 1 && course.Closed), name)];
        }

        return [new Place(run[0].Start, run[0].Run, 0, run.Count == 1, name)];
    }

    // ----- On faces

    /// <summary>A curve laid on faces: every place of it moved along a direction, or square to the faces where none is given, until it is on them. Kerf's ProjectedCurve.</summary>
    public static Made OnFaces(object curve, object faces, Vector3D? along, Vector3D? near, double seconds, SpaceCurves.Took? took = null) => InTime(seconds, () =>
    {
        var onto = Patches.FacesOf(faces, null).Select(f => f.Face).ToList();
        if (onto.Count == 0)
        {
            throw new Refused("swarf.curve-no-faces", "There are no faces to lay the curve on.", "Pick the faces it is to lie on.");
        }

        if (along is { Magnitude: 0 })
        {
            throw new Refused("swarf.no-direction", "Direction is (0, 0, 0), which points no way.", "Give the way the curve is moved: (0, 0, -1) straight down.");
        }

        var whole = Whole(curve, took);
        var made = Several(at => ProjectedCurve.Make(whole, onto, new ProjectionOptions { Direction = along, Near = at }), "The curve falls on the faces in", near, c => c.Report.Branches, whole);
        var report = made.Report;
        var said = new System.Collections.Generic.List<(string, string, string)>();
        Off(said, report.Deviation.Value, "from where it should lie on the faces");
        foreach (var left in Lists.ItemsOff("faces", faces, "curve"))
        {
            said.Add(("swarf.curve-item-off", left, Lists.TurnOn));
        }

        if (report.Start > 1e-6 || report.End < 1 - 1e-6)
        {
            said.Add(("swarf.curve-part-missed", $"Only part of the curve falls on the faces{(report.Branches > 1 ? " in the piece taken" : "")}, from {N(100 * report.Start)}% to {N(100 * report.End)}% along it, so the result is the shorter.",
                "Pick the faces beside these too, or make the curve shorter, if all of it was meant."));
        }

        var curves = Curves(made);
        Lies(curves, onto, report.Deviation.Value);
        Near(said, curves, near);
        return new Made(curves, Figures(report.Deviation, report.Exact, "Off the faces", report.Branches), said);
    });

    /// <summary>The curve in which two faces meet: Kerf's SectionCurve.</summary>
    public static Made Meeting(object one, object other, Vector3D? near, double seconds) => InTime(seconds, () =>
    {
        Face Only(object given, string input) => Patches.FacesOf(given, null).Select(f => f.Face).ToList() is var faces && faces.Count == 1 ? faces[0]
            : throw new Refused("swarf.one-face", $"{input} takes one face; it was given {(faces.Count == 0 ? "none" : faces.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))}.", "Pick one face.");
        var (a, b) = (Only(one, "First face"), Only(other, "Second face"));
        var made = Several(at => SectionCurve.Make(a, b, new SectionCurveOptions { Near = at }), "The faces meet in", near, c => c.Report.Branches);
        var report = made.Report;
        var said = new System.Collections.Generic.List<(string, string, string)>();
        Off(said, report.Deviation.Value, "from where the faces meet");
        // It was made by no one's drawing, so it runs by the rule edges picked on a solid have.
        var curves = SpaceCurves.OfEdges(Smooth(made));
        Lies(curves, [a], report.Deviation.Value);
        Lies(curves, [b], report.Deviation.Value);
        Near(said, curves, near);
        return new Made(curves, Figures(report.Deviation, report.Exact, "Off both faces", report.Branches), said);
    });

    /// <summary>The curve that looks like one curve seen along one direction and like another seen along another, as from a plan and an elevation: Kerf's
    /// SectionCurve.FromViews.</summary>
    public static Made FromViews(object first, Vector3D firstWay, object second, Vector3D secondWay, Vector3D? near, double seconds, SpaceCurves.Took? took = null) => InTime(seconds, () =>
    {
        foreach (var (way, name) in new[] { (firstWay, "First seen along"), (secondWay, "Second seen along") })
        {
            if (!(way.Magnitude > 0))
            {
                throw new Refused("swarf.no-direction", $"{name} is (0, 0, 0), which points no way.", "Give the way the view is looked at: (0, 0, 1) for a plan.");
            }
        }

        if (firstWay.Cross(secondWay).Magnitude < 1e-6 * firstWay.Magnitude * secondWay.Magnitude)
        {
            throw new Refused("swarf.views-one-way", "Both views are seen along one direction, so between them they don't say how the curve goes that way.", "Look at the second from another side: (0, 1, 0) for one drawn on XZ.");
        }

        foreach (var (curve, way, name) in new[] { (first, firstWay, "first"), (second, secondWay, "second") })
        {
            if (EndOn(SpaceCurves.CourseOf(curve), way))
            {
                throw new Refused("swarf.view-end-on", $"The {name} view is seen edge on: all of it lies along the direction it is seen, or in a plane that does, so it shows no shape.",
                    "Give the direction square to the plane it is drawn on: (0, 0, 1) for XY, (0, 1, 0) for XZ, (1, 0, 0) for YZ.");
            }
        }

        // The curve goes the way the first does, so it is the first whose start is remembered.
        var (plan, side) = (Whole(first, took), Whole(second));
        var made = Several(at => SectionCurve.FromViews(plan, firstWay, side, secondWay, new SectionCurveOptions { Near = at }), "The views agree in", near, c => c.Report.Branches, plan, side);
        var report = made.Report;
        var said = new System.Collections.Generic.List<(string, string, string)>();
        Off(said, report.Deviation.Value, "from the curve the views show");
        if (report is { Start: var start, End: var end } && (start > 1e-6 || end < 1 - 1e-6))
        {
            said.Add(("swarf.curve-part-missed", $"The views overlap over only part of the first, from {N(100 * (start ?? 0))}% to {N(100 * (end ?? 1))}% along it, so the result is the shorter.", "Draw both views to the same length, if all of it was meant."));
        }

        var curves = Curves(made);
        Near(said, curves, near);
        return new Made(curves, Figures(report.Deviation, report.Exact, "Off the views", report.Branches), said);
    });

    // Whether a curve that bends, or a line, shows nothing of its shape seen along a direction: every place of it seen on one line, though it isn't one.
    private static bool EndOn(SpaceCurves.Course course, Vector3D way)
    {
        var places = Enumerable.Range(0, 33).Select(k => course.At(course.Length * k / 32) - course.At(0)).ToList();
        var u = way * (1 / way.Magnitude);
        var seen = places.Select(p => p - (u * p.Dot(u))).ToList();
        double Bend(System.Collections.Generic.IReadOnlyList<Vector3D> of)
        {
            var longest = of.MaxBy(p => p.Magnitude);
            return longest.Magnitude < 1e-9 * course.Length ? 0 : of.Max(p => p.Cross(longest).Magnitude / longest.Magnitude);
        }

        return seen.Max(p => p.Magnitude) < 1e-6 * course.Length || (Bend(seen) < 1e-6 * course.Length && Bend(places) > 1e-3 * course.Length);
    }

    private static Made InTime(double seconds, System.Func<Made> make)
    {
        var outer = global::Kerf.Cancellation.Current;
        try
        {
            using (global::Kerf.Cancellation.Within(System.TimeSpan.FromSeconds(System.Math.Max(1e-3, seconds))))
            {
                return make();
            }
        }
        catch (System.OperationCanceledException) when (!outer.IsCancellationRequested)
        {
            throw new Refused(OutOfTime, $"The time ran out ({(seconds < 60 ? $"{N(seconds)} seconds" : $"{N(seconds / 60)} minutes")}) making the curve, so it was refused unfinished. Nothing was found wrong with it.",
                "Choose a longer Try for (under More options), or fewer faces; or try again when the computer is quiet.") { RanOutOfTime = true };
        }
    }

    // One curve of Kerf's, or its refusal: several apart are listed, and none is taken unless a point says which, and says it plainly.
    private static T Several<T>(System.Func<Point3D?, global::Kerf.Result<T>> make, string falls, Vector3D? near, System.Func<T, int> branches, params IShape[] given) where T : Curve
    {
        // Kerf gives what it was asked with, which may be wires too, then a wire for each curve; none, where nothing meets.
        System.Collections.Generic.List<(double Long, Point3D At, System.Collections.Generic.List<Edge> Edges)> Each(global::Kerf.Result<T> of) =>
            of.Error is { Code.Value: "modeling.intersection-count" } several
                ? [.. several.Shapes.Where(s => s.Type == ShapeKind.Wire && !given.Any(g => g.IsSame(s))).Select(s => s.Edges().Where(e => e.Length > 1e-9).ToList()).Where(e => e.Count > 0)
                    .Select(e => (Long: e.Sum(x => x.Length), At: e[e.Count / 2].PositionAt(0.5), Edges: e)).OrderByDescending(e => e.Long)]
                : [];
        static string One((double Long, Point3D At, System.Collections.Generic.List<Edge> Edges) e) => $"{F(e.Long)} mm long, by {P(e.At)}";
        static void Told(System.Collections.Generic.List<(double Long, Point3D At, System.Collections.Generic.List<Edge> Edges)> all, Point3D point)
        {
            var off = all.Select(e => (E: e, Off: e.Edges.Min(x => ((Shape)x).DistanceTo(point)))).OrderBy(e => e.Off).ToList();
            if (off.Count > 1 && off[1].Off <= (AsNear * off[0].Off) + Join)
            {
                throw new Refused("swarf.curve-either", $"The point {P(point)} is about as near one curve as another: {One(off[0].E)}; and {One(off[1].E)}.", "Put the point on the one you mean.");
            }
        }

        Point3D? at = near is { } n ? Point(n) : null;
        var result = make(at);
        if (at is null && Each(result) is { Count: > 1 } each)
        {
            throw new Refused("swarf.several-curves", $"{falls} {each.Count} separate curves: {string.Join("; ", each.Take(6).Select(One))}{(each.Count > 6 ? $"; and {each.Count - 6} shorter" : "")}.",
                "Set Which to Nearest a point, and put the point on the one you mean.") { Detail = result.Error!.Message };
        }

        // As near two of them as can be, Kerf takes neither.
        if (at is { } between && result.Error is { Code.Value: "modeling.intersection-count" })
        {
            Told(Each(make(null)), between);
        }

        if (!result.IsSuccess)
        {
            throw new KerfRefused(result.Diagnostics);
        }

        // Kerf takes the nearest without a word of another about as near. A point on the curve is plain enough; one off it is looked at again.
        if (at is { } point && branches(result.Value) > 1 && result.Value.Edges().Min(e => ((Shape)e).DistanceTo(point)) > 0.001 * result.Value.Length)
        {
            Told(Each(make(null)), point);
        }

        // How far it is off is always said, as a figure, so Kerf's own word that it is a fit isn't repeated.
        Warned.Keep(result.Diagnostics.Where(d => d.Code.Value is not "modeling.curve-approximate"));
        return result.Value;
    }

    // A curve to give Kerf: all of it, as one run in the way it goes.
    private static IShape Whole(object given, SpaceCurves.Took? took = null) =>
        Warned.Kept(Kerf.Construction.ShapeFactory.FromEdges(SpaceCurves.OfEdges(given, took: took).SelectMany(c => c.Edges()))).Value;

    // The edges of a curve, parted at its corners: Kerf lays a path of several legs as one edge with its corners inside, where nothing that follows it would
    // look for one, so a sweep would fold there. A turn of less than a third of a degree is no corner anyone would see.
    private static System.Collections.Generic.List<Edge> Smooth(Curve made)
    {
        const double seen = 0.3;
        var parts = new System.Collections.Generic.List<Edge>();
        foreach (var edge in made.Edges().Where(e => e.Length > 1e-9))
        {
            // All by shares of its length, as Trim takes them, so that what is looked at is what is cut: each piece stops just short of the corner, and has none in it.
            var corners = new System.Collections.Generic.List<(double Before, double After)>();
            Vector3D Way(double at) => edge.TangentAt(at);
            double Turn(Vector3D a, Vector3D b) => System.Math.Atan2(a.Cross(b).Magnitude, a.Dot(b)) * 180 / System.Math.PI;
            void Look(double from, Vector3D leaving, double to, Vector3D arriving)
            {
                var (a, wa, b, wb) = (from, leaving, to, arriving);
                while (Turn(wa, wb) > seen)
                {
                    var m = (a + b) / 2;
                    if (b - a < 1e-13 || m <= a || m >= b)
                    {
                        // Another may be beside it.
                        Look(from, leaving, a, wa);
                        corners.Add((a, b));
                        Look(b, wb, to, arriving);
                        return;
                    }

                    var wm = Way(m);
                    (a, wa, b, wb) = Turn(wa, wm) >= Turn(wm, wb) ? (a, wa, m, wm) : (m, wm, b, wb);
                }
            }

            const int looks = 128;
            var ways = Enumerable.Range(0, looks + 1).Select(k => Way((double)k / looks)).ToList();
            for (var k = 0; k < looks; k++)
            {
                global::Kerf.Cancellation.ThrowIfRequested();
                Look((double)k / looks, ways[k], (k + 1.0) / looks, ways[k + 1]);
            }

            var from = 0.0;
            foreach (var (before, after) in corners.Where(c => c.Before < 1 - 1e-9))
            {
                if (before - from > 1e-9)
                {
                    parts.Add(Plain(edge.Trim(from, before)));
                }

                from = after;
            }

            parts.Add(Plain(from == 0 ? edge : edge.Trim(from, 1)));
        }

        return parts;
    }

    // A straight piece as a line, which Kerf lays as a spline that happens to be straight: a sweep turns a corner between two lines that it can't between two splines.
    private static Edge Plain(Edge edge)
    {
        var (from, to) = (edge.PositionAt(0), edge.PositionAt(1));
        var along = to - from;
        var most = 1e-10 * System.Math.Max(1, edge.Length);
        return along.Magnitude > 1e-6 && System.Math.Abs(along.Magnitude - edge.Length) < most && Enumerable.Range(1, 15).All(k => (edge.PositionAt(k / 16.0) - from).Cross(along).Magnitude < most * along.Magnitude)
            ? new Line(from, to).Edges()[0] : edge;
    }

    // The curve made, each edge of it a piece as every curve's is, still going the way it was made: and without the word Kerf leaves on it that it is a fit.
    private static System.Collections.Immutable.ImmutableList<Curve> Curves(Curve made)
    {
        var edges = Smooth(made);
        var curve = SpaceCurves.OfEdges(edges);
        return curve[0].PositionAt(0).DistanceTo(made.PositionAt(0)) <= curve[^1].PositionAt(1).DistanceTo(made.PositionAt(0)) ? curve : SpaceCurves.OfEdges(edges, reverse: true);
    }

    private static void Off(System.Collections.Generic.List<(string, string, string)> said, double off, string where)
    {
        if (off > Noticed)
        {
            said.Add(("swarf.curve-off", $"The curve is up to {F(off)} mm {where}, as measured: as near as Kerf could make it.", "If that matters, make it in shorter pieces."));
        }
    }

    // Asked again, apart from Kerf's own word: places along it, each on one of the faces.
    private static void Lies(System.Collections.Generic.IReadOnlyList<Curve> curves, System.Collections.Generic.IReadOnlyList<Face> faces, double off)
    {
        foreach (var at in curves.SelectMany(c => c.Edges()).SelectMany(e => new[] { 0.0, 0.31, 0.5, 0.77, 1 }.Select(k => e.PositionAt(k))))
        {
            global::Kerf.Cancellation.ThrowIfRequested();
            var away = double.MaxValue;
            foreach (var face in faces)
            {
                away = System.Math.Min(away, ((Shape)face).DistanceTo(at));
                if (away <= off + 1e-5)
                {
                    break;
                }
            }

            if (away > off + 1e-5)
            {
                throw new Refused("swarf.curve-not-on-faces", $"The curve was made {F(away)} mm off the faces, at {P(at)}, so it was refused.", "Please report it, with the file.");
            }
        }
    }

    private static void Near(System.Collections.Generic.List<(string, string, string)> said, System.Collections.Generic.IReadOnlyList<Curve> curves, Vector3D? near)
    {
        if (near is { } point)
        {
            var edges = curves.SelectMany(c => c.Edges()).ToList();
            Far(said, "curve", Point(point), edges.Min(e => ((Shape)e).DistanceTo(Point(point))), Across([.. edges.SelectMany(e => Enumerable.Range(0, 9).Select(k => e.PositionAt(k / 8.0)))]));
        }
    }

    private static System.Collections.Generic.IReadOnlyList<(string, string, double[], bool)> Figures(global::Kerf.Figure off, bool exact, string name, int branches)
    {
        var found = new System.Collections.Generic.List<(string, string, double[], bool)>
        {
            exact || off.Value < 1e-7 ? (name, "nothing: it lies on them", [], false) : off.Value < 1e-4 ? (name, "less than {0}", [1e-4], true) : (name, "as much as {0}", [System.Math.Ceiling(off.Value * 1e4) / 1e4], true),
        };
        if (branches > 1)
        {
            found.Add(("Curves there", $"{branches}, of which this is the nearest the point", [], false));
        }

        return found;
    }

    private static double Across(System.Collections.Generic.IReadOnlyList<Point3D> of) => of.Max(p => of.Max(q => p.DistanceTo(q)));

    private static Point3D Middle(System.Collections.Generic.IReadOnlyList<Point3D> of) =>
        new((of.Min(p => p.X) + of.Max(p => p.X)) / 2, (of.Min(p => p.Y) + of.Max(p => p.Y)) / 2, (of.Min(p => p.Z) + of.Max(p => p.Z)) / 2);

    private static Point3D Point(Vector3D v) => new(v.X, v.Y, v.Z);

    private static string P(Point3D p) => $"({F(p.X)}, {F(p.Y)}, {F(p.Z)}) mm";

    // A figure as a maker reads it: four places, and one too small for them in full enough to be told from nothing.
    private static string F(double x) => /*<*/Values.InWords.Figure(x, /*>*/N(x)/*<*/, 4)/*>*/;

    // The same for a figure that is no length: a share, an angle.
    private static string N(double x)
    {
        var text = System.Math.Abs(x) >= 5e-5 || System.Math.Abs(x) < 1e-7 ? x.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) : x.ToString("0.#######", System.Globalization.CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }
    // </exported>
}
