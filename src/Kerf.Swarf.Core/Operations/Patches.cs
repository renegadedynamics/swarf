using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;
using static Kerf.Modeling.Operations;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of a Patch and an Enclose (docs/kerf-features.md, step 14) as one piece of code, which the nodes run and the C#
/// export writes into the class it exports (C9: it runs without Swarf), so the graph and the code can't disagree. Between the
/// markers only Kerf, System and LINQ are used, and every type is written as the exported file's usings find it.
/// <para>
/// The surface and the sewing are Kerf's. What is Swarf's: how close a patch must be; which side it faces; that one which
/// folds, or swells far past its loop, is said to, as Kerf checks only some of its patches for a fold (Kerf #135); and where and how wide a
/// gap is that keeps faces from closing, as Kerf gives only the edges round it (Kerf #136).
/// </para>
/// </summary>
public static class Patches
{
    // <exported>
    // Off its loop by more than this, it is said to be: less than any printer or mill can show.
    private const double Noticed = 0.001;

    // How many steps along an edge it is looked at in.
    private const int Along = 128;

    // How far past its loop a patch may swell, as a share of the loop's width, before it is said to: a half ball is half.
    private const double Swell = 0.75;

    /// <summary>The error of a patch that took longer than it was given.</summary>
    public const string OutOfTime = "swarf.patch-out-of-time";

    /// <summary>A patch, and what is said of it.</summary>
    /// <param name="Rise">How far it rises past its loop, straight out from it, whether to a point it goes through or not; null where that isn't known.</param>
    /// <param name="Wraps">Whether it goes more than half way round, so that no one way is straight out from it.</param>
    public sealed record Patched(Shell Shell, PatchReport Report, double? Rise, bool Wraps, System.Collections.Generic.IReadOnlyList<(string Code, string Said, string Try)> Said);

    /// <summary>A patch as the exported code makes it, what Swarf warns of kept.</summary>
    public static Assembly Patching(object edges, object? faces = null, System.Collections.IEnumerable? points = null, double seconds = 120, double? tolerance = null, bool curvature = false)
    {
        var made = Filled(edges, faces, points, seconds, tolerance, curvature);
        foreach (var (code, said, _) in made.Said)
        {
            Warned.Add(code, said);
        }

        return new Assembly((Shape)made.Shell);
    }

    private const string CheckSide = "Check the plain side in the view before thickening it Out or In, or splitting along it.";

    /// <summary>
    /// The surface across a loop of edges: tangent to faces beside it, or bending as they bend too, and through points, where asked. The seconds are for all of it,
    /// Kerf's making and Swarf's looking it over; past them it is refused, so the time never chooses what is made or said.
    /// </summary>
    /// <param name="tolerance">How far off its edges and points it may be; null for Kerf's own, a hundred-thousandth of the loop's size.</param>
    public static Patched Filled(object edges, object? faces, System.Collections.IEnumerable? points, double seconds, double? tolerance = null, bool curvature = false)
    {
        var outer = global::Kerf.Cancellation.Current;
        try
        {
            // Kerf reads its limit on the clock wherever it asks, so it is kept in a web app on one thread too, which has no timer until its work
            // is done; and takes none of nought.
            using (global::Kerf.Cancellation.Within(System.TimeSpan.FromSeconds(System.Math.Max(1e-3, seconds))))
            {
                return Filled(edges, faces, points, tolerance, curvature, global::Kerf.Cancellation.ThrowIfRequested);
            }
        }
        catch (System.OperationCanceledException) when (!outer.IsCancellationRequested)
        {
            throw new Refused(OutOfTime, $"The time ran out ({(seconds < 60 ? $"{F(seconds)} seconds" : $"{F(seconds / 60)} minutes")}) making the patch and looking it over, so it was refused unfinished. Nothing was found wrong with it.",
                "Choose a longer Try for (under More options); or try again when the computer is quiet.") { RanOutOfTime = true };
        }
    }

    private static Patched Filled(object edges, object? faces, System.Collections.IEnumerable? points, double? tolerance, bool curvature, System.Action check)
    {
        var loop = new System.Collections.Generic.List<Edge>();
        foreach (var edge in EdgesOf(edges, null))
        {
            // One picked twice is one edge; one of no length (a sphere's pole) adds nothing to the loop.
            check();
            if (edge.Length > 1e-9 && !loop.Any(e => e.IsSame(edge)))
            {
                loop.Add(edge);
            }
        }

        if (loop.Count == 0)
        {
            throw new Refused("swarf.patch-no-edges", "There are no edges to fill.", "Pick the edges round the gap: every one, so that they join end to end and come back to where they start.");
        }

        var beside = faces is null ? [] : FacesOf(faces, null).Select(f => f.Face).ToList();
        if (faces is not null && beside.Count == 0)
        {
            throw new Refused("swarf.patch-no-faces", "The patch is to carry on faces, and none is chosen.", "Pick the faces beside the loop; or set Beside the loop to Free.");
        }

        var through = (points?.Cast<object>() ?? []).Select((p, n) => p switch
        {
            Vector3D v => new Point3D(v.X, v.Y, v.Z),
            Point3D q => q,
            _ => throw new Refused("swarf.wrong-argument", $"Through points takes points alone, and item {Lists.PlaceOf(points!, n)} is not one.", "Take it out of the list."),
        }).ToList();
        for (var a = 0; a < through.Count; a++)
        {
            for (var b = 0; b < a; b++)
            {
                if (through[a].DistanceTo(through[b]) < 1e-6)
                {
                    throw new Refused("swarf.patch-point-twice", $"Points {Lists.PlaceOf(points!, b)} and {Lists.PlaceOf(points!, a)} are the same place, {P(through[a])}.", "Take one of them out.");
                }
            }
        }

        var tangent = beside.Where((f, n) => !beside.Take(n).Any(g => g.IsSame(f))).ToList();
        if (tolerance is not (null or > 0 and < double.PositiveInfinity))
        {
            // The node's input refuses these itself; the exported code is given them by whoever runs it.
            throw new Refused("swarf.wrong-argument", "A patch's Tolerance must be more than nothing.", "Give a length above 0, or leave it out.");
        }

        if (tolerance is { } loose && loose > SizeOf(loop) / 100)
        {
            // Off by more than that it isn't a patch of this loop at all: a slip of the decimal point, not a choice.
            throw new Refused("swarf.patch-tolerance-loose", $"A Tolerance of {F(loose)} mm is more than a hundredth of the loop's size ({F(System.Math.Round(SizeOf(loop), 2))} mm), so the patch could miss its edges altogether.",
                $"Give a smaller one: {F(0.01)} mm is finer than a printer shows; or leave it out.");
        }

        var result = curvature ? Bending(loop, tangent, tolerance, check) : Near(loop, tangent, through, tolerance, 0, check);
        if (!result.TryGetValue(out var patch))
        {
            if (result.Error is { Code.Value: "modeling.patch-not-closed" } open && Loose(loop) is var (gap, at, to))
            {
                throw new Refused("swarf.patch-open", $"The edges don't close into a loop: one ends at {P(at)}, and the nearest end of another is {F(gap)} mm away, at {P(to)}.",
                    gap > 0.01 ? "Pick every edge round the gap, or draw the one that is missing; for a loop across several solids, put the edges of each in a List."
                        : "Move or draw the edges so that their ends meet exactly.") { Detail = open.Message };
            }

            throw new KerfRefused(result.Diagnostics);
        }

        // How far it is off its loop is always said, as a figure, so Kerf's own warning of it (at a ten-thousandth of a hair) isn't repeated.
        const string raised = "modeling.patch-tolerance-raised";
        Warned.Keep(result.Diagnostics.Where(d => d.Code.Value != raised));
        var face = patch.Faces()[0];
        var said = new System.Collections.Generic.List<(string, string, string)>();
        var inside = result.Diagnostics.Where(d => d.Code.Value == raised).SelectMany(d => d.Values).Where(v => v.Name == "inside").Select(v => v.Value).DefaultIfEmpty(0).Max();
        var off = patch.Report.Deviation;
        if (System.Math.Max(off.Value, inside) > Noticed)
        {
            said.Add(("swarf.patch-off", $"The patch is up to {F(off.Value)} mm off its edges{(off.IsBound ? "" : ", as measured")}{(inside > off.Value ? $", and may be {F(inside)} mm from its true shape inside them" : "")}: as near as Kerf could make it.",
                tolerance is null ? "If that matters, fill the loop in smaller parts, each with four sides or fewer."
                    : "That is within the Tolerance given (under More options). If it matters, give a smaller one, or fill the loop in smaller parts, each with four sides or fewer."));
        }

        // Nobody asked for a patch that only nearly bends as the faces do, so past what Kerf holds by itself it is said, and how far.
        if (patch.Report.CurvatureError is { } bends && bends.Value > Bends)
        {
            said.Add(("swarf.patch-bends-apart", $"The patch meets the faces with no crease, but bends up to {F(System.Math.Ceiling(bends.Value * 1000) / 10)}% differently from them where they join, as measured: as near as Kerf could make it.",
                "A reflection may show it. To bring it nearer, make the loop's other edges bend as the faces do where they leave them, as a Bridge does; or fill the loop in smaller parts."));
        }

        foreach (var left in Lists.ItemsOff("edges", edges, "patch").Concat(Lists.ItemsOff("faces to carry on", faces, "patch")).Concat(Lists.ItemsOff("points", points, "patch")))
        {
            said.Add(("swarf.patch-item-off", left, Lists.TurnOn));
        }

        if (points is not null && through.Count == 0)
        {
            said.Add(("swarf.patch-no-points", "Through points is given a list with no points in it, so the patch goes through none.", "Put points in the list, or turn on those that are off; or take the list away."));
        }

        check();
        // Once for all that asks. By the edge's own parameter where that goes along it evenly enough: Kerf's going by its length takes it milliseconds
        // for each place of a finely waved one.
        var sampled = loop.Select(e =>
        {
            check();
            var curve = e.AsCurve();
            var (from, to) = (curve.Range.Minimum, curve.Range.Maximum);
            var places = Enumerable.Range(0, Along + 1).Select(k => curve.Evaluate(from + ((to - from) * k / Along))).ToArray();
            return places.Zip(places.Skip(1), (a, b) => a.DistanceTo(b)).Max() <= 3 * e.Length / Along ? places : [.. Enumerable.Range(0, Along + 1).Select(k =>
            {
                check();
                return e.PositionAt(k / (double)Along);
            })];
        }).ToList();
        var rims = sampled.SelectMany(e => e).ToList();
        var flat = patch.Report.Construction == PatchConstruction.Plane;
        // A plane, and a ball or a cone Kerf carries on as itself, can neither fold nor cross. But a ball's belt is a wall as any other is.
        var exact = flat || patch.Report.Construction == PatchConstruction.Quadric;
        var seen = exact ? null : Look(face, sampled, rims, whole: patch.Report.Construction == PatchConstruction.Coons, off.Value, check);
        var facings = flat ? null : seen?.Facings ?? Meshed(face, rims);
        var ring = Ring(sampled);
        var across = Through(ring);
        // The way straight through its loop; none for a wall that comes nearly back to where it starts, or a strip twisted evenly.
        var way = flat ? face.NormalAt() : across.Magnitude > 0.01 * (seen?.Area ?? face.Area)
            ? Unit(across) * (across.Dot(facings?.Aggregate(new Vector3D(0, 0, 0), (sum, f) => sum + (f.Unit * f.Area)) ?? face.NormalAt()) < 0 ? -1 : 1) : (Vector3D?)null;
        var (crosses, unsure) = exact ? (false, false) : seen is null ? (false, true) : SelfCrossing.Look(face, seen.Outline, check);
        if (crosses)
        {
            throw new Refused("swarf.patch-crosses", "The patch would pass through itself, so it was refused.", "The loop is too twisted for one surface: fill it in parts, with an edge drawn across it between them.");
        }

        var wall = facings is null ? null
            // Every line square to a ball goes through its middle, so how it faces says little of which way a belt of it stands: its edges do.
            : Walled(facings, ring, patch.Report.Construction == PatchConstruction.Quadric ? Upright(ring) : null);
        // A fold is judged where it is. That some of it faces against the way straight out is none: a wall bent far enough does, and must.
        var folds = seen is { Folds: true };
        if (folds)
        {
            said.Add(("swarf.patch-folds", $"The patch folds back over itself, so it reaches outside its edges or doubles over inside them{(unsure ? "; whether it passes through itself too can't be told" : "")}.",
                "A loop with a corner that turns inwards does this. Fill it in parts, with an edge drawn across from that corner."));
        }
        else if (unsure || (!exact && seen is not { Fine: true }))
        {
            said.Add(("swarf.patch-not-checked", $"The patch is not fully checked: it is too finely shaped, or parts of it come too near one another, for Swarf to tell whether it {(!unsure ? "folds" : seen is { Fine: true } ? "passes through itself" : "passes through itself or folds")}. Nothing was found wrong with it.",
                "Look it over in the view before using it; or fill the loop in parts."));
        }

        if (patch.Report.Construction == PatchConstruction.Quadric && beside.Count == 0 && facings is not null && Beyond(face, facings, ring) is { } rest)
        {
            said.Add(("swarf.patch-smaller-part", $"The loop lies on a ball and parts it in two, and either part could be meant, as this one goes more than half way round the ball. The patch is the smaller, {F(System.Math.Round(face.Area, 1))} mm²; the other is {F(System.Math.Round(rest, 1))} mm².",
                "If the other was meant, fill it in two halves, with an arc drawn across it between them."));
            if (wall is not { Sure: >= 0 })
            {
                said.Add(("swarf.patch-side-unsure", "The patch goes more than half way round the ball and yet stands no one way, so whether it faces out of the ball or into it hangs on little.", CheckSide));
            }
        }

        var wraps = wall is { Sure: >= 0, Stands: true } && !folds;
        // Of a cover only: a wall, which hardly any of its loop is seen of from any one way, has no way straight on.
        if (seen is not null && !folds && !wraps && across.Magnitude > 0.5 * seen.Area && beside.Count == 0 && through.Count == 0 && way is { } straight && Outside(seen, ring, straight) is var past && past > 0.01 * rims.Max(q => q.DistanceTo(rims[0])))
        {
            said.Add(("swarf.patch-past-outline", $"Seen straight on, the patch reaches {F(System.Math.Round(past, 3))} mm outside its own edges.",
                "A loop with a corner that turns inwards does this. If it isn't meant, fill it in parts, with an edge drawn across from that corner."));
        }

        check();
        var middle = Middle(rims);
        var width = 2 * rims.Max(p => p.DistanceTo(middle));
        var (rise, swells) = Past(face, loop, through, way ?? new Vector3D(0, 0, 1), seen?.Places);
        // Kerf's boxes and the edges themselves are this near.
        var hair = System.Math.Max(3 * off.Value, System.Math.Min(0.001, 1e-4 * width));
        if (swells is { } far && far > Swell * width)
        {
            said.Add(("swarf.patch-swells", $"The patch swells {F(System.Math.Round(far, 3))} mm past its loop, which is {F(System.Math.Round(width, 3))} mm across{(beside.Count > 0 ? ", to carry on the faces beside it" : "")}.",
                // Bending as the faces do, it takes no points: they would be hidden.
                curvature ? "If that isn't meant, set Beside the loop to Free. Nothing can hold it in while its curvature is to be the faces' own."
                : beside.Count > 0 ? "If that isn't meant, add a point under Through points to hold it in, or set Beside the loop to Free." : "If that isn't meant, add a point under Through points to hold it in."));
        }

        check();
        // Which side it faces is Swarf's to say, as Thicken's Out and Split's Top go by it: the side the faces it carries on do. Else, for a wall
        // that goes more than half way round, outwards, away from its own middle, as a solid's side does; else up, else towards +X, else +Y, as an
        // axis taken from geometry points. Between a wall and what is none, where the two rules would have it face different ways, it is said.
        var with = patch.Report.Edges.Where(e => e.TangentTo is not null).Sum(e => face.NormalAt(e.Boundary.PositionAt(0.5)).Dot(e.TangentTo!.Value.NormalAt(e.Boundary.PositionAt(0.5))));
        var turned = false;
        if (System.Math.Abs(with) > 0.5)
        {
            turned = with < 0;
        }
        else if (way is not { } n)
        {
            turned = wall is { Outwards: < 0 };
            if (wall is not { } round || System.Math.Abs(round.Outwards) < 0.05)
            {
                said.Add(("swarf.patch-side-unsure", "The patch twists or winds so evenly that neither side of it is its outside, so which side it faces goes by how its edges were drawn.", CheckSide));
            }
        }
        else
        {
            var (up, outwards) = (Up(n), wall is not { Outwards: < 0 });
            turned = !(wall is { Sure: >= 0 } ? outwards : up);
            if (wall is { Sure: > -1 and < 1 } && up != outwards)
            {
                said.Add(("swarf.patch-side-unsure", $"The patch is all but balanced between a wall, which faces out, away from its middle, and a cover, which faces up: it was made to face {(turned == up ? "out" : "up")}, and a small change may turn it over.", CheckSide));
            }
            else if (wall is not { Sure: >= 0 } && System.Math.Abs(n.Z) is > 1e-6 and < 0.0175 && Up(new Vector3D(n.X, n.Y, 0)) != up)
            {
                // Exactly upright, it goes by X or Y, and leaning, by which side is the upper; between, a hair more or less turns it over.
                said.Add(("swarf.patch-side-unsure", $"The patch leans only {F(System.Math.Round(System.Math.Asin(System.Math.Abs(n.Z)) * 180 / System.Math.PI, 3))}° from upright, and faces up by that alone, so a small change may turn it over.", CheckSide));
            }
        }

        return new Patched(Shell.Create([turned ? face.Reversed() : face]), patch.Report, rise <= hair ? 0 : rise, wraps, said);
    }

    // The coarsest patch that is near enough, as Kerf refuses one its first settings don't bring near enough (Kerf #136). The finest Kerf can make comes nearest, but Kerf takes 15 s to enclose one that it takes
    // 0.3 s for where it is coarser, so each finer one is made only where the one before was refused for how near it came.
    private static global::Kerf.Result<Patch> Near(System.Collections.Generic.List<Edge> loop, System.Collections.Generic.List<Face> tangent, System.Collections.Generic.List<Point3D> through, double? tolerance, int step, System.Action check)
    {
        check();
        (int Degree, int Segments)[] fineness = [(8, 30), (12, 60), (16, 60), (25, 60)];
        // Given no tolerance, Kerf holds it to a hundred-thousandth of its loop's size, however large: 0.0003 mm for a loop 30 mm across, a
        // millimetre for one of 100 m.
        var made = Patch.Make(loop.Cast<IShape>(), new PatchOptions
        {
            TangentTo = [.. tangent], Points = [.. through], AngularTolerance = Angle.FromDegrees(0.1),
            MaxDegree = fineness[step].Degree, MaxSegments = fineness[step].Segments, Tolerance = tolerance,
        });
        return step < fineness.Length - 1 && made.Error is { Code.Value: "modeling.patch-inexact" or "modeling.patch-not-tangent" } ? Near(loop, tangent, through, tolerance, step + 1, check) : made;
    }

    // Across the box round the loop, corner to corner, by places along each edge.
    private static double SizeOf(System.Collections.Generic.List<Edge> loop)
    {
        var at = loop.SelectMany(e => Enumerable.Range(0, 9).Select(k => e.PositionAt(k / 8.0))).ToList();
        return new Point3D(at.Min(p => p.X), at.Min(p => p.Y), at.Min(p => p.Z)).DistanceTo(new Point3D(at.Max(p => p.X), at.Max(p => p.Y), at.Max(p => p.Z)));
    }

    // How differently a patch may bend from the faces it carries on, as a share, before it is said: what Kerf holds one to unless told.
    private const double Bends = 1e-3;

    // One that bends as the faces beside it do. Kerf refuses most at its own limits, which one coming twice as near as an eye could tell apart may miss
    // by a hair, so where that alone is what it was refused for, it is tried with room for 5% in how it bends, which is then said; and last with ten
    // times the distance from its loop, said too where that comes to more than a thousandth of a millimetre. Never without the bending asked for.
    private static global::Kerf.Result<Patch> Bending(System.Collections.Generic.List<Edge> loop, System.Collections.Generic.List<Face> beside, double? tolerance, System.Action check)
    {
        global::Kerf.Result<Patch> Made(double bends, double? within) => Patch.Make(loop.Cast<IShape>(), new PatchOptions
        {
            CurvatureTo = [.. beside], AngularTolerance = Angle.FromDegrees(0.1), CurvatureTolerance = bends, Tolerance = within,
        });
        static bool Missed(global::Kerf.Result<Patch> made) => made.Error is { Code.Value: "modeling.patch-inexact" or "modeling.patch-not-tangent" or "modeling.patch-not-curvature-continuous" };
        check();
        var made = Made(Bends, tolerance);
        if (!Missed(made))
        {
            return made;
        }

        check();
        var looser = Made(0.05, tolerance);
        if (!Missed(looser))
        {
            return looser;
        }

        // How far off its loop it may be is the maker's to say, where they have.
        if (tolerance is not null)
        {
            return made;
        }

        check();
        var ends = loop.SelectMany(e => new[] { e.PositionAt(0), e.PositionAt(0.25), e.PositionAt(0.5), e.PositionAt(0.75) }).ToList();
        var size = new Vector3D(ends.Max(p => p.X) - ends.Min(p => p.X), ends.Max(p => p.Y) - ends.Min(p => p.Y), ends.Max(p => p.Z) - ends.Min(p => p.Z)).Magnitude;
        var last = Made(0.05, 1e-4 * size);
        return Missed(last) ? made : last;
    }

    private static bool Up(Vector3D n) => System.Math.Abs(n.Z) > 1e-6 ? n.Z > 0 : System.Math.Abs(n.X) > 1e-6 ? n.X > 0 : n.Y >= 0;

    // What is seen of a patch by going over it: which way it faces on the whole, how its small parts and its edges face (the edges with no area),
    // whether it folds, and whether the parts are fine enough for how it bends; and for a trimmed one, its outline in its own two directions.
    private sealed record Looked(Vector3D Facing, double Area, bool Folds, bool Fine, System.Collections.Generic.IReadOnlyList<(Vector3D Unit, double Area, Point3D At)> Facings,
        System.Collections.Generic.IReadOnlyList<Point3D> Places, System.Collections.Generic.IReadOnlyList<((double U, double V) A, (double U, double V) B)>? Outline);

    // How the triangles of a face face, and its edges, with no area; null where Kerf can't mesh it. For one that needs no looking over.
    private static System.Collections.Generic.List<(Vector3D Unit, double Area, Point3D At)>? Meshed(Face face, System.Collections.Generic.IReadOnlyList<Point3D> rims)
    {
        if (ThickenedFaces.Triangles((Shape)face) is not var (p, t))
        {
            return null;
        }

        Point3D At(int corner) => new(p[3 * t[corner]], p[(3 * t[corner]) + 1], p[(3 * t[corner]) + 2]);
        var found = new System.Collections.Generic.List<(Vector3D, double, Point3D)>();
        for (var k = 0; k < t.Length; k += 3)
        {
            var (a, b, c) = (At(k), At(k + 1), At(k + 2));
            var n = (b - a).Cross(c - a);
            if (n.Magnitude > 0)
            {
                found.Add((n * (1 / n.Magnitude), n.Magnitude / 2, Middle([a, b, c])));
            }
        }

        found.AddRange(rims.Select(q => (face.NormalAt(q), 0.0, q)));
        return found.Count > rims.Count ? found : null;
    }

    // The area of the rest of a ball that a patch is a part of, where the patch has two places straight opposite each other on it: no cap,
    // star or strip that half a ball holds does, and a belt that goes round does, or the two caps and the slit that such a belt leaves. Null for the others.
    private static double? Beyond(Face face, System.Collections.Generic.IReadOnlyList<(Vector3D Unit, double Area, Point3D At)> facings, System.Collections.Generic.IReadOnlyList<Point3D> ring)
    {
        // The ball, by its edges: where they are, and how they face there.
        var edges = facings.Where(f => f.Area == 0).ToList();
        var far = edges.MaxBy(f => f.At.DistanceTo(edges[0].At));
        var (between, turn) = (far.At - edges[0].At, far.Unit - edges[0].Unit);
        if (turn.Magnitude < 1e-6)
        {
            return null;
        }

        var radius = between.Dot(turn) / turn.Dot(turn);
        var centre = edges[0].At - (edges[0].Unit * radius);
        var way = ring.Select(q => q - centre).ToList();
        var from = Unit(facings.MaxBy(f => f.Area).At - centre);
        // Whether the loop is crossed an odd number of times going straight over the ball to a place from one that is on the patch.
        bool Off(Vector3D to)
        {
            var over = from.Cross(to);
            var odd = false;
            for (var k = 0; k < way.Count; k++)
            {
                var (a, b) = (way[k], way[(k + 1) % way.Count]);
                if (over.Dot(a) > 0 == over.Dot(b) > 0)
                {
                    continue;
                }

                // Where the two circles meet, on this side of the ball, is on both of the short ways or on neither.
                var side = a.Cross(b);
                var meet = over.Cross(side);
                meet *= meet.Dot(a + b) < 0 ? -1 : 1;
                odd ^= side.Dot(from) > 0 != side.Dot(to) > 0 && meet.Dot(from + to) > 0;
            }

            return odd;
        }

        const int places = 2000;
        for (var k = 0; k < places / 2; k++)
        {
            var (z, turned) = (1 - (((2 * k) + 1.0) / places), k * System.Math.PI * (3 - System.Math.Sqrt(5)));
            var to = new Vector3D(System.Math.Sqrt(1 - (z * z)) * System.Math.Cos(turned), System.Math.Sqrt(1 - (z * z)) * System.Math.Sin(turned), z);
            if (!Off(to) && !Off(to * -1))
            {
                return (4 * System.Math.PI * radius * radius) - face.Area;
            }
        }

        return null;
    }

    // How far a patch reaches past its own edges, seen along a way; 0 where it doesn't, or has no corner that turns inwards (by 20° or more), or
    // where the edges seen so cross each other and have no inside. It can't, unless some of it faces away.
    private static double Outside(Looked seen, System.Collections.Generic.IReadOnlyList<Point3D> ring, Vector3D way)
    {
        var side = seen.Facing.Dot(way) < 0 ? -1 : 1;
        if (seen.Facings.All(f => f.Unit.Dot(way) * side > -0.01))
        {
            return 0;
        }

        var x = Unit(way.Cross(System.Math.Abs(way.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0)));
        var y = way.Cross(x);
        (double X, double Y) Seen(Point3D p) => ((p - ring[0]).Dot(x), (p - ring[0]).Dot(y));
        var at = ring.Select(Seen).ToList();
        var hair = 1e-6 * at.Max(p => System.Math.Abs(p.X) + System.Math.Abs(p.Y));
        at = [.. at.Where((p, k) => k == 0 || System.Math.Abs(p.X - at[k - 1].X) + System.Math.Abs(p.Y - at[k - 1].Y) > hair)];
        static double Turn((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) => ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        for (var i = 0; i < at.Count; i++)
        {
            for (var j = i + 2; j < at.Count && (j + 1) % at.Count != i; j++)
            {
                var (a, b, c, d) = (at[i], at[i + 1], at[j], at[(j + 1) % at.Count]);
                if (Turn(a, b, c) * Turn(a, b, d) < 0 && Turn(c, d, a) * Turn(c, d, b) < 0)
                {
                    return 0;
                }
            }
        }

        // Only for a corner that turns inwards: a channel whose sides lean in reaches outside its ends too, and that is its shape.
        var area = Enumerable.Range(0, at.Count).Sum(k => (at[k].X * at[(k + 1) % at.Count].Y) - (at[(k + 1) % at.Count].X * at[k].Y));
        if (!Enumerable.Range(0, at.Count).Any(k =>
        {
            var (a, b, c) = (at[k], at[(k + 1) % at.Count], at[(k + 2) % at.Count]);
            var turn = System.Math.Atan2(Turn(a, b, c), ((b.X - a.X) * (c.X - b.X)) + ((b.Y - a.Y) * (c.Y - b.Y)));
            return turn * System.Math.Sign(area) < -0.35;
        }))
        {
            return 0;
        }

        var most = 0.0;
        // Places of its far side and those about it: enough of them, never all of a finely looked-at one.
        foreach (var p in seen.Places.Where((_, k) => k % (1 + (seen.Places.Count / 5000)) == 0).Select(Seen))
        {
            var (near, inside) = (double.MaxValue, false);
            for (var k = 0; k < at.Count; k++)
            {
                var (s, t) = (at[k], at[(k + 1) % at.Count]);
                var (lx, ly) = (t.X - s.X, t.Y - s.Y);
                var along = (lx * lx) + (ly * ly) is > 0 and var l ? System.Math.Clamp((((p.X - s.X) * lx) + ((p.Y - s.Y) * ly)) / l, 0, 1) : 0;
                var (ox, oy) = (s.X + (along * lx) - p.X, s.Y + (along * ly) - p.Y);
                near = System.Math.Min(near, (ox * ox) + (oy * oy));
                inside ^= s.Y > p.Y != t.Y > p.Y && p.X < s.X + ((p.Y - s.Y) / (t.Y - s.Y) * (t.X - s.X));
            }

            most = inside ? most : System.Math.Max(most, near);
        }

        return System.Math.Sqrt(most);
    }

    // Whether a surface is a wall that goes more than half way round a middle of its own, which isn't within its loop as a dome's is, and whether it
    // faces out from there (1 for a tube, 0 for a strip that winds both ways). Sure from 1, that it is one, to -1, that it isn't. And whether all of
    // it stands: a sheet twisted right over faces every way too, but some of it lies flat across the way the rest stands.
    private static (double Sure, double Outwards, bool Stands)? Walled(System.Collections.Generic.IReadOnlyList<(Vector3D Unit, double Area, Point3D At)> facings, System.Collections.Generic.IReadOnlyList<Point3D> ring, Vector3D? upright = null)
    {
        // The way it stands, where that isn't given: that in which how it faces varies least, whatever its flare.
        var all = facings.Sum(f => f.Area);
        var mean = facings.Aggregate(new Vector3D(0, 0, 0), (sum, f) => sum + (f.Unit * (f.Area / all)));
        var spread = new double[3, 3];
        foreach (var f in facings)
        {
            double[] d = [f.Unit.X - mean.X, f.Unit.Y - mean.Y, f.Unit.Z - mean.Z];
            for (var i = 0; i < 3; i++)
            {
                for (var j = 0; j < 3; j++)
                {
                    spread[i, j] += f.Area / all * d[i] * d[j];
                }
            }
        }

        var stands = upright ?? Least(spread);
        var x = Unit(stands.Cross(System.Math.Abs(stands.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0)));
        var y = stands.Cross(x);
        var from = ring[0];
        (double X, double Y) Seen(Point3D p) => ((p - from).Dot(x), (p - from).Dot(y));
        var level = facings.Select(f => (X: f.Unit.Dot(x), Y: f.Unit.Dot(y), f.Area, At: Seen(f.At))).Where(f => (f.X * f.X) + (f.Y * f.Y) > 1e-6).ToList();
        if (level.Count < 3)
        {
            return null;
        }

        // How far round it faces: all but the widest gap.
        var turns = level.Select(f => System.Math.Atan2(f.Y, f.X) * 180 / System.Math.PI).Order().ToList();
        var round = 360 - turns.Select((t, k) => k == 0 ? t + 360 - turns[^1] : t - turns[k - 1]).Max();
        var steep = level.Sum(f => f.Area * System.Math.Sqrt((f.X * f.X) + (f.Y * f.Y))) / all;
        // Its middle: the place its facings, seen along the way it stands, pass nearest to.
        var (a, b, c, p, q) = (0.0, 0.0, 0.0, 0.0, 0.0);
        foreach (var f in level)
        {
            var off = (f.At.X * f.Y) - (f.At.Y * f.X);
            (a, b, c, p, q) = (a + (f.Area * f.Y * f.Y), b - (f.Area * f.X * f.Y), c + (f.Area * f.X * f.X), p + (f.Area * f.Y * off), q - (f.Area * f.X * off));
        }

        var d2 = (a * c) - (b * b);
        if (d2 <= 1e-9 * (a + c) * (a + c))
        {
            return null;
        }

        var (cx, cy) = (((c * p) - (b * q)) / d2, ((a * q) - (b * p)) / d2);
        var (outwards, reach) = (0.0, 0.0);
        foreach (var f in level)
        {
            var (dx, dy) = (f.At.X - cx, f.At.Y - cy);
            (outwards, reach) = (outwards + (f.Area * ((f.X * dx) + (f.Y * dy))), reach + (f.Area * System.Math.Sqrt(((f.X * f.X) + (f.Y * f.Y)) * ((dx * dx) + (dy * dy)))));
        }

        // How far its middle is outside its loop, seen so; less than nothing inside.
        var (near, inside) = (double.MaxValue, false);
        var at = ring.Select(Seen).ToList();
        for (var k = 0; k < at.Count; k++)
        {
            var (s, t) = (at[k], at[(k + 1) % at.Count]);
            var (lx, ly) = (t.X - s.X, t.Y - s.Y);
            var along = (lx * lx) + (ly * ly) is > 0 and var l ? System.Math.Clamp((((cx - s.X) * lx) + ((cy - s.Y) * ly)) / l, 0, 1) : 0;
            var (ox, oy) = (s.X + (along * lx) - cx, s.Y + (along * ly) - cy);
            near = System.Math.Min(near, System.Math.Sqrt((ox * ox) + (oy * oy)));
            inside ^= s.Y > cy != t.Y > cy && cx < s.X + ((cy - s.Y) / (t.Y - s.Y) * (t.X - s.X));
        }

        var size = at.Max(k => System.Math.Sqrt((k.X * k.X) + (k.Y * k.Y)));
        // Each from -1, surely not, through 0, balanced, to 1, surely.
        static double Between(double measured, double low, double high) => System.Math.Clamp(((2 * measured) - low - high) / (high - low), -1, 1);
        var facing = reach > 0 ? outwards / reach : 0;
        double[] sure = [Between(round, 178, 182), Between(steep, 0.18, 0.22), Between(System.Math.Abs(facing), 0.05, 0.15), Between((inside ? -near : near) / size, -0.02, 0.02)];
        return (sure.Min(), facing, level.Min(f => (f.X * f.X) + (f.Y * f.Y)) > 0.01);
    }

    // The way a loop bends round most, its corners aside: up, for a belt of a ball, whose two rims bend round that and its sides never do.
    private static Vector3D Upright(System.Collections.Generic.IReadOnlyList<Point3D> ring)
    {
        var spread = new double[3, 3];
        var steps = Enumerable.Range(0, ring.Count).Select(k => ring[(k + 1) % ring.Count] - ring[k]).Where(d => d.Magnitude > 0).Select(Unit).ToList();
        for (var k = 0; k < steps.Count; k++)
        {
            var turn = steps[k].Cross(steps[(k + 1) % steps.Count]);
            // An edge turns by a few degrees at most from one of its places to the next.
            if (turn.Magnitude is 0 or > 0.15 || steps[k].Dot(steps[(k + 1) % steps.Count]) < 0)
            {
                continue;
            }

            double[] d = [turn.X, turn.Y, turn.Z];
            for (var n = 0; n < 9; n++)
            {
                spread[n / 3, n % 3] -= d[n / 3] * d[n % 3] / turn.Magnitude;
            }
        }

        return Least(spread);
    }

    // The way in which a spread is least: of a symmetric matrix, by turning it square in one plane after another.
    private static Vector3D Least(double[,] m)
    {
        var ways = new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        for (var n = 0; n < 60; n++)
        {
            var (i, j) = (n % 3) switch { 0 => (0, 1), 1 => (0, 2), _ => (1, 2) };
            if (System.Math.Abs(m[i, j]) < 1e-15)
            {
                continue;
            }

            var angle = 0.5 * System.Math.Atan2(2 * m[i, j], m[j, j] - m[i, i]);
            var (c, s) = (System.Math.Cos(angle), System.Math.Sin(angle));
            for (var k = 0; k < 3; k++)
            {
                (m[k, i], m[k, j]) = ((c * m[k, i]) - (s * m[k, j]), (s * m[k, i]) + (c * m[k, j]));
            }

            for (var k = 0; k < 3; k++)
            {
                (m[i, k], m[j, k]) = ((c * m[i, k]) - (s * m[j, k]), (s * m[i, k]) + (c * m[j, k]));
                (ways[k, i], ways[k, j]) = ((c * ways[k, i]) - (s * ways[k, j]), (s * ways[k, i]) + (c * ways[k, j]));
            }
        }

        var least = Enumerable.Range(0, 3).MinBy(k => m[k, k]);
        return Unit(new Vector3D(ways[0, least], ways[1, least], ways[2, least]));
    }

    // Places round a loop, its edges taken end to end.
    private static System.Collections.Generic.List<Point3D> Ring(System.Collections.Generic.IReadOnlyList<Point3D[]> loop)
    {
        var left = loop.ToList();
        var ring = new System.Collections.Generic.List<Point3D>(left[0]);
        left.RemoveAt(0);
        // The first edge the way that its end, not its start, is where the next begins.
        if (left.Count > 0 && left.Min(e => System.Math.Min(e[0].DistanceTo(ring[^1]), e[^1].DistanceTo(ring[^1]))) > left.Min(e => System.Math.Min(e[0].DistanceTo(ring[0]), e[^1].DistanceTo(ring[0]))) + 1e-3)
        {
            ring.Reverse();
        }

        while (left.Count > 0)
        {
            var next = left.MinBy(e => System.Math.Min(e[0].DistanceTo(ring[^1]), e[^1].DistanceTo(ring[^1])))!;
            left.Remove(next);
            ring.AddRange((next[0].DistanceTo(ring[^1]) <= next[^1].DistanceTo(ring[^1]) ? next : next.Reverse()).Skip(1));
        }

        ring.RemoveAt(ring.Count - 1);
        return ring;
    }

    // What a surface across a loop faces on the whole, whatever it does between, and as long as the area it covers seen from there: the sum of
    // its small parts' facings is a sum round the loop alone.
    private static Vector3D Through(System.Collections.Generic.IReadOnlyList<Point3D> ring)
    {
        var (middle, sum) = (Middle(ring), new Vector3D(0, 0, 0));
        for (var k = 0; k < ring.Count; k++)
        {
            sum += (ring[k] - middle).Cross(ring[(k + 1) % ring.Count] - middle) * 0.5;
        }

        return sum;
    }

    // Goes over a patch by its own two directions, in steps of about 10° of its bending. A trimmed one is looked at inside its edges only.
    private static Looked? Look(Face face, System.Collections.Generic.IReadOnlyList<Point3D[]> loop, System.Collections.Generic.IReadOnlyList<Point3D> rims, bool whole, double off, System.Action check)
    {
        const int least = 24, most = 60_000;
        // How far it turns along a line across it one way, its edges too, at the line where it turns most, in steps of 10°.
        int Steps(System.Func<double, double, Point3D> at, out double turns)
        {
            turns = 0;
            foreach (var line in new[] { 0, 0.25, 0.5, 0.75, 1 })
            {
                check();
                var (last, turned) = (default(Vector3D?), 0.0);
                var from = at(0, line);
                for (var k = 1; k <= 1024; k++)
                {
                    var to = at(k / 1024.0, line);
                    if (to.DistanceTo(from) > 1e-12 && Unit(to - from) is var next)
                    {
                        turned += last is { } l ? System.Math.Acos(System.Math.Clamp(l.Dot(next), -1, 1)) * 180 / System.Math.PI : 0;
                        (last, from) = (next, to);
                    }
                }

                turns = System.Math.Max(turns, turned);
            }

            return System.Math.Max(least, (int)System.Math.Ceiling(turns / 10));
        }

        var (across, up) = (Steps((k, line) => face.PositionAt(k, line), out var turnsAcross), Steps((k, line) => face.PositionAt(line, k), out var turnsUp));
        if ((double)across * up > most)
        {
            var share = System.Math.Sqrt(most / ((double)across * up));
            (across, up) = up * share < least ? (most / least, least) : across * share < least ? (least, most / least) : ((int)(across * share), (int)(up * share));
        }

        var fine = turnsAcross / across < 45 && turnsUp / up < 45;
        var p = new Point3D[across + 1, up + 1];
        for (var i = 0; i <= across; i++)
        {
            check();
            for (var j = 0; j <= up; j++)
            {
                p[i, j] = face.PositionAt(i / (double)across, j / (double)up);
            }
        }

        var inside = new bool[across + 1, up + 1];
        System.Collections.Generic.List<((double U, double V) A, (double U, double V) B)>? outline = null;
        if (whole)
        {
            for (var i = 0; i <= across; i++)
            {
                for (var j = 0; j <= up; j++)
                {
                    inside[i, j] = true;
                }
            }
        }
        else
        {
            outline = Trimmed(face, loop, rims, p, inside, off, check);
            if (outline is null)
            {
                return null;
            }
        }

        var (sum, all) = (new Vector3D(0, 0, 0), 0.0);
        var normals = new System.Collections.Generic.List<(Vector3D Unit, double Area, Point3D At)>();
        (double Sharp, int I, int J) flattest = (-1, 0, 0);
        for (var i = 0; i < across; i++)
        {
            for (var j = 0; j < up; j++)
            {
                if (!inside[i, j] || !inside[i + 1, j] || !inside[i, j + 1] || !inside[i + 1, j + 1])
                {
                    continue;
                }

                var (s, t) = (p[i + 1, j + 1] - p[i, j], p[i, j + 1] - p[i + 1, j]);
                var n = s.Cross(t);
                if (n.Magnitude > 0)
                {
                    sum += n;
                    all += n.Magnitude;
                    normals.Add((n * (1 / n.Magnitude), n.Magnitude, Middle([p[i, j], p[i + 1, j + 1]])));
                    var sharp = n.Magnitude / (s.Magnitude * t.Magnitude);
                    flattest = sharp > flattest.Sharp + 1e-9 ? (sharp, i, j) : flattest;
                }
            }
        }

        if (normals.Count == 0)
        {
            return null;
        }

        // The face's own side, which its directions needn't agree with.
        var (fi, fj) = (flattest.I, flattest.J);
        var own = face.NormalAt((fi + 0.5) / across, (fj + 0.5) / up).Dot((p[fi + 1, fj + 1] - p[fi, fj]).Cross(p[fi, fj + 1] - p[fi + 1, fj])) < 0 ? -1.0 : 1.0;
        // Its edges as they face: its small parts' middles stop short of them. A side that is a point faces no way.
        var edges = outline is not null ? outline.Select(o => o.A) : from k in Enumerable.Range(0, across + up + 2) from end in new[] { 0.0, 1.0 }
                                                                    select k <= across ? (k / (double)across, end) : (end, (k - across - 1) / (double)up);
        foreach (var (u, v) in edges)
        {
            var n = face.DerivativeAt(u, v, 1, 0, true).Cross(face.DerivativeAt(u, v, 0, 1, true));
            if (n.Magnitude > 1e-9 * all)
            {
                normals.Add((n * (1 / n.Magnitude), 0, face.PositionAt(u, v)));
            }
        }

        check();
        return new Looked(sum * own, 0.5 * all, Folds(p, inside), fine, [.. normals.Select(n => (n.Unit * own, n.Area, n.At))],
            [.. from i in Enumerable.Range(0, across + 1) from j in Enumerable.Range(0, up + 1) where inside[i, j] select p[i, j]], outline);
    }

    // Which of the places looked at are inside a trimmed patch's edges, by its own two directions; and those edges in them. None where an edge can't
    // be found on it.
    private static System.Collections.Generic.List<((double U, double V) A, (double U, double V) B)>? Trimmed(Face face, System.Collections.Generic.IReadOnlyList<Point3D[]> loop, System.Collections.Generic.IReadOnlyList<Point3D> rims, Point3D[,] p, bool[,] inside, double off, System.Action check)
    {
        var (across, up) = (p.GetLength(0) - 1, p.GetLength(1) - 1);
        var size = rims.Max(q => q.DistanceTo(rims[0]));
        var sides = new System.Collections.Generic.List<((double U, double V) A, (double U, double V) B)>();
        foreach (var edge in loop)
        {
            check();
            (double, double)? last = null;
            for (var k = 0; k <= Along; k += 2)
            {
                var q = edge[k];
                var (best, u, v) = (double.MaxValue, 0.0, 0.0);
                for (var i = 0; i <= across; i += 2)
                {
                    for (var j = 0; j <= up; j += 2)
                    {
                        if (p[i, j].DistanceTo(q) is var d && d < best)
                        {
                            (best, u, v) = (d, i / (double)across, j / (double)up);
                        }
                    }
                }

                // From the nearest place looked at to the nearest there is, by the surface's slopes.
                for (var step = 0; step < 12; step++)
                {
                    var (left, du, dv) = (q - face.PositionAt(u, v), face.DerivativeAt(u, v, 1, 0, true), face.DerivativeAt(u, v, 0, 1, true));
                    var (a, b, c) = (du.Dot(du), du.Dot(dv), dv.Dot(dv));
                    var d = (a * c) - (b * b);
                    if (d <= 1e-12 * a * c)
                    {
                        break;
                    }

                    var (x, y) = (((c * du.Dot(left)) - (b * dv.Dot(left))) / d, ((a * dv.Dot(left)) - (b * du.Dot(left))) / d);
                    (u, v) = (System.Math.Clamp(u + x, 0, 1), System.Math.Clamp(v + y, 0, 1));
                    if (System.Math.Abs(x) + System.Math.Abs(y) < 1e-7)
                    {
                        break;
                    }
                }

                if (face.PositionAt(u, v).DistanceTo(q) > (10 * off) + (1e-3 * size))
                {
                    return null;
                }

                if (last is { } from)
                {
                    sides.Add((from, (u, v)));
                }

                last = (u, v);
            }
        }

        for (var i = 0; i <= across; i++)
        {
            for (var j = 0; j <= up; j++)
            {
                var (u, v) = (i / (double)across, j / (double)up);
                var crossed = sides.Count(s => s.A.V > v != s.B.V > v && u < s.A.U + ((v - s.A.V) / (s.B.V - s.A.V) * (s.B.U - s.A.U)));
                inside[i, j] = crossed % 2 == 1;
            }
        }

        return sides;
    }

    // Whether a surface folds back over itself. Where it does, its two directions come nearly into line, as at a crease, and it faces the other
    // way on the far side. A wall that bends round, however far, keeps them apart; and one that only narrows faces the same way after.
    private static bool Folds(Point3D[,] p, bool[,] inside)
    {
        var (across, up) = (p.GetLength(0) - 1, p.GetLength(1) - 1);
        bool Line(int cells, System.Func<int, (int I, int J)> cell)
        {
            var run = new System.Collections.Generic.List<(double Sine, Vector3D Facing)>();
            bool Turns()
            {
                for (var m = 1; m < run.Count - 1; m++)
                {
                    if (run[m].Sine > 0.35 || run[m].Sine > run[m - 1].Sine || run[m].Sine > run[m + 1].Sine)
                    {
                        continue;
                    }

                    var (a, b) = (m - 1, m + 1);
                    var clear = System.Math.Max(2.5 * run[m].Sine, 0.02);
                    while (a >= 0 && run[a].Sine < clear)
                    {
                        a--;
                    }

                    while (b < run.Count && run[b].Sine < clear)
                    {
                        b++;
                    }

                    if (a >= 0 && b < run.Count && run[a].Facing.Dot(run[b].Facing) < 0)
                    {
                        return true;
                    }
                }

                return false;
            }

            for (var k = 0; k < cells; k++)
            {
                var (i, j) = cell(k);
                if (!inside[i, j] || !inside[i + 1, j] || !inside[i, j + 1] || !inside[i + 1, j + 1])
                {
                    if (Turns())
                    {
                        return true;
                    }

                    run.Clear();
                    continue;
                }

                var (u, v) = ((p[i + 1, j] - p[i, j]) + (p[i + 1, j + 1] - p[i, j + 1]), (p[i, j + 1] - p[i, j]) + (p[i + 1, j + 1] - p[i + 1, j]));
                var n = u.Cross(v);
                run.Add(n.Magnitude > 0 ? (n.Magnitude / (u.Magnitude * v.Magnitude), n * (1 / n.Magnitude)) : (0, new Vector3D(0, 0, 0)));
            }

            return Turns();
        }

        return Enumerable.Range(0, up).Any(j => Line(across, i => (i, j))) || Enumerable.Range(0, across).Any(i => Line(up, j => (i, j)));
    }

    private static Vector3D Unit(Vector3D v) => v * (1 / v.Magnitude);

    // How far a patch goes past its loop straight out from it, and past its loop and points any way. By the boxes Kerf works out exactly, not by
    // places along the edges: measured so, a wavy edge's own crests are never taken for the surface's. Where Kerf can't bound the patch itself (a
    // cone's tip, on the edge of its face), by places on it, which fall short by a hair and never past. Nothing where an edge can't be bounded.
    private static (double? Rise, double? Swells) Past(Face face, System.Collections.Generic.IReadOnlyList<Edge> loop, System.Collections.Generic.IReadOnlyList<Point3D> through, Vector3D way, System.Collections.Generic.IReadOnlyList<Point3D>? places)
    {
        var side = System.Math.Abs(way.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
        var frame = Frame3D.At(loop[0].PositionAt(0), Unit(side - (way * side.Dot(way))), way);
        double[] Reach(System.Collections.Generic.IReadOnlyList<Point3D> of) => [-of.Min(q => q.X), of.Max(q => q.X), -of.Min(q => q.Y), of.Max(q => q.Y), -of.Min(q => q.Z), of.Max(q => q.Z)];
        double[]? Boxed(Shape shape) => Boxes.Of(frame.ToLocalCoordinates(shape)).TryGetQuietly(out var box) ? Reach([box.Minimum, box.Maximum]) : null;
        var held = loop.Select(e => Boxed((Shape)e)).ToList();
        if (held.Any(h => h is null))
        {
            return (null, null);
        }

        if (Boxed((Shape)face) is not { } whole)
        {
            if (places is null && ThickenedFaces.Triangles((Shape)face) is var (p, _))
            {
                places = [.. Enumerable.Range(0, p.Length / 3).Select(i => new Point3D(p[3 * i], p[(3 * i) + 1], p[(3 * i) + 2]))];
            }

            if (places is not { Count: > 0 })
            {
                return (null, null);
            }

            whole = Reach([.. places.Select(q => frame.ToLocalCoordinates(q))]);
        }

        var rims = Enumerable.Range(0, 6).Select(k => held.Max(h => h![k])).ToArray();
        var points = through.Count == 0 ? rims : Reach([.. through.Select(q => frame.ToLocalCoordinates(q))]);
        return (System.Math.Max(0, System.Math.Max(whole[4] - rims[4], whole[5] - rims[5])), System.Math.Max(0, Enumerable.Range(0, 6).Max(k => whole[k] - System.Math.Max(rims[k], points[k]))));
    }

    // The end of an edge that is furthest from the end of any other, how far, and that other; none where there is only one end.
    private static (double Gap, Point3D At, Point3D To)? Loose(System.Collections.Generic.IReadOnlyList<Edge> loop)
    {
        var ends = loop.SelectMany(e => new[] { e.StartPoint(), e.EndPoint() }).ToList();
        return ends.Count < 2 ? null : ends.Select((p, i) => ends.Where((_, j) => j != i).Select(q => (Gap: p.DistanceTo(q), At: p, To: q)).MinBy(g => g.Gap)).MaxBy(g => g.Gap);
    }

    // The edges of what was given: edges picked, a sketch's or a curve's, a surface's open boundary, or those of every item of a list.
    private static System.Collections.Generic.IEnumerable<Edge> EdgesOf(object given, int? item) => given switch
    {
        System.ValueTuple<ModelShape, ShapeList<Edge>> picked => picked.Item2,
        Assembly surface => Surfaces.BoundaryOf(surface.Shells()[0]),
        Sketch sketch => sketch.Edges(),
        Curve curve => curve.Edges(),
        System.Collections.Generic.IEnumerable<Edge> edges => edges,
        System.Collections.Generic.IEnumerable<Curve> curves => curves.SelectMany(c => c.Edges()),
        not ModelShape and System.Collections.IEnumerable items and not string => items.Cast<object>().SelectMany((x, n) => EdgesOf(x, item ?? Lists.PlaceOf(items, n))),
        _ => throw new Refused("swarf.wrong-argument", $"Edges needs edges to fill: edges picked, a sketch, a curve or a surface{(item is { } n ? $"; item {n} of the list is none of them" : "")}.",
            "Pick the edges of the solid with A selector, not the solid itself."),
    };

    /// <summary>The faces of what was given, each with the item of the list it is of, counted from 1 (0 where there is no list).</summary>
    public static System.Collections.Generic.IEnumerable<(Face Face, int Item)> FacesOf(object given, int? item) => given switch
    {
        System.ValueTuple<ModelShape, ShapeList<Face>> picked => picked.Item2.Select(f => (f, item ?? 0)),
        Assembly surface => surface.Faces().Select(f => (f, item ?? 0)),
        Sketch sketch when sketch.Faces().Count > 0 => sketch.Faces().Select(f => (f, item ?? 0)),
        System.Collections.Generic.IEnumerable<Face> faces => faces.Select(f => (f, item ?? 0)),
        not ModelShape and not System.Collections.Generic.IEnumerable<Edge> and System.Collections.IEnumerable items and not string => items.Cast<object>().SelectMany((x, n) => FacesOf(x, item ?? Lists.PlaceOf(items, n))),
        _ => throw new Refused("swarf.wrong-argument", $"Faces needs faces, surfaces, or sketches of closed shapes{(item is { } n ? $"; item {n} of the list is none of them" : "")}.",
            given is Part ? "Pick the faces of the solid that are wanted, with A selector, not the solid itself." : "Give faces picked on a solid, a surface, or a sketch of a closed shape."),
    };

    /// <summary>The solid that faces enclose, as the exported code makes it.</summary>
    public static Part Enclosing(object faces)
    {
        var result = Enclosed(faces);
        if (!result.IsSuccess)
        {
            throw new KerfRefused(result.Diagnostics);
        }

        var made = Warned.Kept(result).Value;
        foreach (var (code, said, _) in EnclosedWithout(faces))
        {
            Warned.Add(code, said);
        }

        return made;
    }

    /// <summary>What is said of the items of Enclose's faces that are off.</summary>
    public static System.Collections.Generic.IEnumerable<(string Code, string Said, string Try)> EnclosedWithout(object faces) =>
        Lists.ItemsOff("faces", faces, "solid").Select(off => ("swarf.enclose-item-off", off, Lists.TurnOn));

    /// <summary>The solid that faces enclose, joined edge to edge: Kerf's Enclose. Whatever keeps them from closing is refused, saying where.</summary>
    public static global::Kerf.Result<Part> Enclosed(object given)
    {
        var faces = new System.Collections.Generic.List<(Face Face, int Item)>();
        foreach (var next in FacesOf(given, null))
        {
            // The same face picked twice, by two selectors that share it, is one face.
            if (!faces.Any(f => f.Face.IsSame(next.Face)))
            {
                faces.Add(next);
            }
        }

        if (faces.Count == 0)
        {
            throw new Refused("swarf.enclose-no-faces", "There are no faces to enclose with.", "Put the surfaces, sketches and picked faces that close round the solid in the list.");
        }

        foreach (var (a, b) in Doubles([.. faces.Select(f => f.Face)]))
        {
            throw new Refused("swarf.enclose-twice", $"Two of the faces lie one on the other, round {P(faces[a].Face.Center())}{Items(faces[b].Item, faces[a].Item)}, so which one closes the solid can't be told.",
                "Take one of them out. Two solids that touch each have a face there.");
        }

        var result = Enclose(faces.Select(f => (IShape)f.Face));
        if (result.Error is { Code.Value: "modeling.enclose-open" } open)
        {
            var (said, tryThis) = Gaps([.. open.Shapes.SelectMany(s => s.Edges())], faces);
            throw new Refused("swarf.enclose-open", said, tryThis) { Detail = open.Message };
        }

        return !result.IsSuccess || result.Value.Volume > 0 ? result
            : throw new Refused("swarf.enclose-inside-out", "The faces closed into a solid that is inside out, so it was refused.", "Please report it, with the file.");
    }

    private static string Items(int a, int b) => a == 0 || b == 0 ? "" : a == b ? $" (item {a} of the list)" : $" (items {a} and {b} of the list)";

    // The pairs of faces that lie one on the other all over, the later one first. Each face's area and middle are worked out once, and only
    // those of nearly one area are compared: an area takes Kerf far longer to work out than to compare.
    private static System.Collections.Generic.IEnumerable<(int A, int B)> Doubles(System.Collections.Generic.IReadOnlyList<Face> faces)
    {
        var token = global::Kerf.Cancellation.Current;
        var sized = new System.Collections.Generic.List<(double Area, Point3D Middle, int At)>();
        for (var n = 0; n < faces.Count; n++)
        {
            token.ThrowIfCancellationRequested();
            sized.Add((faces[n].Area, faces[n].Center(), n));
        }

        sized.Sort((x, y) => x.Area.CompareTo(y.Area));
        var alike = new System.Collections.Generic.List<(int A, int B)>();
        for (var i = 0; i < sized.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            for (var j = i + 1; j < sized.Count && sized[j].Area - sized[i].Area <= 1e-6 * sized[j].Area; j++)
            {
                if (sized[i].Middle.DistanceTo(sized[j].Middle) <= 1e-6 * System.Math.Max(1, System.Math.Sqrt(sized[j].Area)))
                {
                    alike.Add((System.Math.Max(sized[i].At, sized[j].At), System.Math.Min(sized[i].At, sized[j].At)));
                }
            }
        }

        foreach (var (a, b) in alike.Order())
        {
            token.ThrowIfCancellationRequested();
            if (Doubled(faces[a], faces[b]))
            {
                yield return (a, b);
            }
        }
    }

    // Whether two faces of one area and one middle lie one on the other all over: places across each on the other.
    private static bool Doubled(Face a, Face b) =>
        a.Edges().SelectMany(e => new[] { 0.0, 0.3, 0.7 }.Select(k => e.PositionAt(k))).Concat(from u in new[] { 0.2, 0.5, 0.8 } from v in new[] { 0.2, 0.5, 0.8 } select a.PositionAt(u, v) into p where a.IsInside(p, 1e-6) select p)
            .All(p => ((Shape)b).DistanceTo(p) < 1e-5);

    // An edge, the face it is of, and the box round it, so that most distances to it needn't be worked out.
    private sealed record Side(Edge Edge, int Of, global::Kerf.Geometry.BoundingBox? Box)
    {
        public static Side Make(Edge edge, int of) => new(edge, of, Boxes.Of((Shape)edge).TryGet(out var box) ? box : null);

        // No nearer than this; nothing where its box isn't known.
        public double AtLeast(Point3D p)
        {
            if (Box is not { } box)
            {
                return 0;
            }

            static double Out(double x, double low, double high) => System.Math.Max(0, System.Math.Max(low - x, x - high));
            var (x, y, z) = (Out(p.X, box.Minimum.X, box.Maximum.X), Out(p.Y, box.Minimum.Y, box.Maximum.Y), Out(p.Z, box.Minimum.Z, box.Maximum.Z));
            return System.Math.Sqrt((x * x) + (y * y) + (z * z));
        }

        public double From(Point3D p) => ((Shape)Edge).DistanceTo(p);

        // The nearest of some edges to some places together, and how far.
        public static (Side? Nearest, double Far) To(System.Collections.Generic.IEnumerable<Side> sides, params Point3D[] places)
        {
            var (nearest, far) = (default(Side), double.MaxValue);
            foreach (var side in sides)
            {
                if (places.Sum(side.AtLeast) < far && places.Sum(side.From) is var here && here < far)
                {
                    (nearest, far) = (side, here);
                }
            }

            return (nearest, far);
        }
    }

    // What to say of the edges that only one face has. Where one runs beside another face's all its length, either the two were meant to meet, or
    // a narrow face between them is missing: the shapes are the same, so unless they are all but touching, both are said. The rest are round an
    // opening, where a face is missing, or round a face that joins no other.
    private static (string Said, string Try) Gaps(System.Collections.Generic.IReadOnlyList<Edge> free, System.Collections.Generic.IReadOnlyList<(Face Face, int Item)> faces)
    {
        const double same = 2e-6;
        var token = global::Kerf.Cancellation.Current;
        static Point3D[] Places(Edge e) => [.. Enumerable.Range(0, 9).Select(k => e.PositionAt(k / 8.0))];
        var rims = faces.Select((f, n) => f.Face.Edges().Where(e => e.Length > 1e-9).Select(e => Side.Make(e, n)).ToList()).ToList();
        var every = rims.SelectMany(r => r).ToList();
        var edges = free.Where(e => e.Length > 1e-9).ToList();
        var runs = edges.Select(Places).ToList();
        // Which of the faces given an edge is of: the one with an edge there.
        var sides = edges.Select((e, i) =>
        {
            token.ThrowIfCancellationRequested();
            return Side.Make(e, Side.To(every, runs[i][4], runs[i][2]).Nearest!.Of);
        }).ToList();
        // What runs beside another, as parts of one gap where they do so with the same or end at one place: how wide, where, and whether that is
        // so little that it can be nothing but a gap.
        var close = new bool[runs.Count];
        var part = Enumerable.Range(0, runs.Count).ToArray();
        var widths = new (double Wide, Point3D At, bool Slight)[runs.Count];
        void Join(int a, int b)
        {
            var (from, to) = (part[b], part[a]);
            for (var k = 0; from != to && k < part.Length; k++)
            {
                part[k] = part[k] == from ? to : part[k];
            }
        }

        for (var i = 0; i < runs.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            // What runs beside it, all along: each no further from it than it is from them. A row of holes near an edge doesn't, nor does what only
            // comes near it somewhere, so those further than the gap is wide are left out until none is.
            var most = 0.25 * edges[i].Length;
            var beside = Enumerable.Range(0, runs.Count).Where(j => sides[j].Of != sides[i].Of && runs[j].All(p => sides[i].AtLeast(p) < most))
                .Select(j => (J: j, Far: runs[j].Max(sides[i].From))).Where(b => b.Far < most).ToList();
            var (wide, at) = (0.0, runs[i][0]);
            for (var before = -1; beside.Count > 0 && beside.Count != before;)
            {
                before = beside.Count;
                (wide, at) = runs[i].Select(p => (Side.To(beside.Select(b => sides[b.J]), p).Far, p)).MaxBy(w => w.Far);
                beside.RemoveAll(b => b.Far > (1.05 * wide) + same);
            }

            if (beside.Count > 0 && wide > 0 && wide < most)
            {
                foreach (var j in beside.Select(b => b.J).Append(i))
                {
                    close[j] = true;
                    Join(i, j);
                }

                widths[i] = (wide, at, wide <= System.Math.Min(0.01, 0.01 * edges[i].Length));
            }
        }

        foreach (var (a, b) in from a in Enumerable.Range(0, runs.Count) where close[a] from b in Enumerable.Range(0, a) where close[b] select (a, b))
        {
            if (part[a] != part[b] && new[] { runs[a][0], runs[a][^1] }.Any(p => p.DistanceTo(runs[b][0]) < same || p.DistanceTo(runs[b][^1]) < same))
            {
                Join(a, b);
            }
        }

        // The widest of each, the widest first.
        var apart = Enumerable.Range(0, runs.Count).Where(i => widths[i].Wide > 0).GroupBy(i => part[i]).Select(g => g.Select(i => widths[i]).MaxBy(w => w.Wide)).OrderByDescending(w => w.Wide).ToList();
        var (gaps, strips) = (apart.Where(w => w.Slight).ToList(), apart.Where(w => !w.Slight).ToList());

        // A face none of whose edges met another's.
        var alone = faces.Count == 1 ? [] : Enumerable.Range(0, faces.Count).Where(f => rims[f].Count > 0 &&
            rims[f].All(e => runs.Where((_, i) => sides[i].Of == f && !close[i]).Any(r => r.All(p => e.AtLeast(p) < same && e.From(p) < same)))).ToList();
        if (alone.Count == faces.Count)
        {
            alone = [];
        }

        var openings = new System.Collections.Generic.List<System.Collections.Generic.List<Point3D>>();
        foreach (var (run, i) in runs.Select((r, i) => (r, i)).Where(x => !close[x.i] && !alone.Contains(sides[x.i].Of)))
        {
            var joined = openings.Where(o => o.Any(p => p.DistanceTo(run[0]) < same || p.DistanceTo(run[^1]) < same)).ToList();
            openings.RemoveAll(joined.Contains);
            openings.Add([.. joined.SelectMany(o => o), .. run]);
        }

        // The end of a gap, where a third face stops at it, is no opening of its own: it reaches from one of the gap's sides to the other, and no
        // further than the gap is wide. Any other opening is one, however small beside the gap.
        var widestOf = apart.Select(w => w.Wide).DefaultIfEmpty(0).Max();
        var ends = runs.Where((_, i) => close[i]).SelectMany(r => new[] { r[0], r[^1] }).ToList();
        openings.RemoveAll(o => Across(o) <= (1.5 * widestOf) + same && ends.Count(e => o.Any(p => p.DistanceTo(e) < same)) >= 2);

        var said = new System.Collections.Generic.List<string>();
        var tries = new System.Collections.Generic.List<string>();
        static string Gap(System.Collections.Generic.IReadOnlyList<(double Wide, Point3D At, bool Slight)> of) => of.Count == 1 ? $"There is a gap between two of them up to {F(of[0].Wide)} mm wide, near {P(of[0].At)}"
            : $"There are {of.Count} gaps, each between two of them: {string.Join("; ", of.Take(3).Select(w => $"up to {F(w.Wide)} mm wide, near {P(w.At)}"))}{(of.Count > 3 ? $"; and {of.Count - 3} no wider" : "")}";
        if (gaps.Count > 0)
        {
            said.Add($"{Gap(gaps)}.");
        }

        if (strips.Count > 0)
        {
            said.Add($"{Gap(strips)}{(strips.Count == 1 ? ", or a narrow face is missing there" : "; or a narrow face is missing at each")}.");
        }

        if (apart.Count > 0)
        {
            tries.Add($"{(strips.Count == 0 ? "Make" : "If they are meant to meet, make")} the faces meet exactly, edge to edge: fill the gap with a Patch of the solid's own edges, or draw both faces from the same curve.");
        }

        if (strips.Count > 0)
        {
            tries.Add($"If a face is missing between them, add it{(strips.Count == 1 ? "" : ", at each of them")}: picked on the solid it is of, or a sketch of its shape.");
        }

        if (openings.Count > 0)
        {
            var (across, middle) = openings.Select(o => (Across(o), Middle(o))).MaxBy(o => o.Item1);
            said.Add(openings.Count == 1 ? $"There is an opening {F(across)} mm across, round {P(middle)}." : $"There are {openings.Count} openings, the widest {F(across)} mm across, round {P(middle)}.");
            tries.Add(openings.Count == 1 || tries.Count == 0 ? "Add the face that is missing: a Patch of the edges round the opening, or a face picked on the solid beside it." : "Add a face over each opening too.");
        }

        if (alone.Count > 0)
        {
            said.Add($"The face round {P(faces[alone[0]].Face.Center())}{(faces[alone[0]].Item is > 0 and var item ? $" (item {item} of the list)" : "")} joins no other{(alone.Count > 1 ? $", nor do {alone.Count - 1} more" : "")}.");
        }

        return ("The faces don't close, so they enclose nothing. " + (said.Count == 0 ? $"{free.Count} of their edges are on one face only." : string.Join(" ", said)),
            tries.Count > 0 ? string.Join(" ", tries) : "Take out the face that isn't part of the outside.");
    }

    private static double Across(System.Collections.Generic.IReadOnlyList<Point3D> of) => of.Max(p => of.Max(q => p.DistanceTo(q)));

    private static Point3D Middle(System.Collections.Generic.IReadOnlyList<Point3D> of) =>
        new((of.Min(p => p.X) + of.Max(p => p.X)) / 2, (of.Min(p => p.Y) + of.Max(p => p.Y)) / 2, (of.Min(p => p.Z) + of.Max(p => p.Z)) / 2);

    private static string P(Point3D p) => $"({F(p.X)}, {F(p.Y)}, {F(p.Z)}) mm";

    // A figure as a maker reads it: four places, and one too small for them in full enough to be told from nothing.
    private static string F(double x)
    {
        var text = System.Math.Abs(x) >= 5e-5 || System.Math.Abs(x) < 1e-7 ? x.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) : x.ToString("0.#######", System.Globalization.CultureInfo.InvariantCulture);
        return /*<*/Values.InWords.Figure(x, /*>*/text == "-0" ? "0" : text/*<*/, 4)/*>*/;
    }
    // </exported>
}
