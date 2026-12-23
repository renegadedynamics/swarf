using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Values;
using static Kerf.Modeling.Operations;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of a Patch and an Enclose (docs/kerf-features.md, step 14) as one piece of code, which the nodes run and the C#
/// export writes into the class it exports (C9: it runs without Swarf), so the graph and the code can't disagree. Between the
/// markers only Kerf, System and LINQ are used, and every type is written as the exported file's usings find it.
/// <para>
/// The surface and the sewing are Kerf's. What is Swarf's: how close a patch must be; which side it faces; that one which
/// folds, or swells far past its loop, is said to, as Kerf checks only some of its patches for a fold; and where and how wide a
/// gap is that keeps faces from closing, as Kerf gives only the edges round it.
/// </para>
/// </summary>
public static class Patches
{
    // <exported>
    // Kerf holds a patch to the least of this and a hundred-thousandth of its loop's size, so given no limit of its own it goes by
    // the size alone: 0.0003 mm for a loop 30 mm across, a millimetre for one of 100 m.
    private const double NoLimit = 1e6;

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
    public static Assembly Patching(object edges, object? faces = null, System.Collections.IEnumerable? points = null, double seconds = 120)
    {
        var made = Filled(edges, faces, points, seconds);
        foreach (var (code, said, _) in made.Said)
        {
            Warned.Add(code, said);
        }

        return new Assembly((Shape)made.Shell);
    }

    // What to do about an item that is off.
    private const string TurnOn = "If that isn't meant, turn it on again; if it is, take it out of the list.";

    // What is said of the items of a list that are off, and of those of any list inside it, each by its place in its own list.
    private static System.Collections.Generic.IEnumerable<string> ItemsOff(string input, object? given, string made, string within = "")
    {
        if (given is not System.Collections.Immutable.ImmutableList<object> list)
        {
            yield break;
        }

        var off = Lists.LeftOut(list);
        if (off.Length > 0)
        {
            yield return off.Length == 1 ? $"Item {off[0]} of the list of {input}{within} is off, so the {made} was made without it."
                : $"Items {string.Join(", ", off.Take(off.Length - 1))} and {off[^1]} of the list of {input}{within} are off, so the {made} was made without them.";
        }

        for (var n = 0; n < list.Count; n++)
        {
            // An empty list can't hold what it was made without, so that it is empty is said instead.
            if (list[n] is System.Collections.Immutable.ImmutableList<object> { IsEmpty: true })
            {
                yield return $"Item {PlaceOf(list, n)} of the list of {input}{within} is a list with nothing in it, or nothing that is on, so the {made} was made without it.";
            }

            foreach (var said in ItemsOff(input, list[n], made, $" (the list that is its item {PlaceOf(list, n)}){within}"))
            {
                yield return said;
            }
        }
    }

    // Where an item is in its list as the maker sees it, counted from 1, past those that are off.
    private static int PlaceOf(object list, int n)
    {
        var off = Lists.LeftOut(list);
        return Enumerable.Range(1, n + 1 + off.Length).Except(off).ElementAt(n);
    }

    /// <summary>
    /// The surface across a loop of edges: tangent to faces beside it, and through points, where asked. The seconds are for all of it,
    /// Kerf's making and Swarf's looking it over; past them it is refused, so the time never chooses what is made or said.
    /// </summary>
    public static Patched Filled(object edges, object? faces, System.Collections.IEnumerable? points, double seconds)
    {
        var outer = global::Kerf.Cancellation.Current;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var limit = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(outer);
        limit.CancelAfter(System.TimeSpan.FromSeconds(seconds));
        // Asked between steps too: a web app on one thread has no timer until its work is done.
        void Check()
        {
            outer.ThrowIfCancellationRequested();
            if (clock.Elapsed.TotalSeconds > seconds)
            {
                throw new System.OperationCanceledException();
            }
        }

        try
        {
            using (global::Kerf.Cancellation.Use(limit.Token))
            {
                return Filled(edges, faces, points, clock, seconds, Check, limit.Token);
            }
        }
        catch (System.OperationCanceledException) when (!outer.IsCancellationRequested)
        {
            throw new Refused(OutOfTime, $"The time ran out ({(seconds < 60 ? $"{F(seconds)} seconds" : $"{F(seconds / 60)} minutes")}) making the patch and looking it over, so it was refused unfinished. Nothing was found wrong with it.",
                "Choose a longer Try for (under More options); or try again when the computer is quiet.") { RanOutOfTime = true };
        }
    }

    private static Patched Filled(object edges, object? faces, System.Collections.IEnumerable? points, System.Diagnostics.Stopwatch clock, double seconds, System.Action check, System.Threading.CancellationToken token)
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
            _ => throw new Refused("swarf.wrong-argument", $"Through points takes points alone, and item {PlaceOf(points!, n)} is not one.", "Take it out of the list."),
        }).ToList();
        for (var a = 0; a < through.Count; a++)
        {
            for (var b = 0; b < a; b++)
            {
                if (through[a].DistanceTo(through[b]) < 1e-6)
                {
                    throw new Refused("swarf.patch-point-twice", $"Points {PlaceOf(points!, b)} and {PlaceOf(points!, a)} are the same place, {P(through[a])}.", "Take one of them out.");
                }
            }
        }

        var tangent = beside.Where((f, n) => !beside.Take(n).Any(g => g.IsSame(f))).ToList();
        var result = Near(loop, tangent, through, 0, clock, seconds);
        if (!result.TryGetValue(out var patch))
        {
            if (result.Error is { Code.Value: "modeling.patch-timed-out" })
            {
                throw new System.OperationCanceledException();
            }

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
        if (System.Math.Max(patch.Report.Deviation, inside) > Noticed)
        {
            said.Add(("swarf.patch-off", $"The patch is up to {F(patch.Report.Deviation)} mm off its edges{(inside > patch.Report.Deviation ? $", and may be {F(inside)} mm from its true shape inside them" : "")}: as near as Kerf could make it.",
                "If that matters, fill the loop in smaller parts, each with four sides or fewer."));
        }

        foreach (var off in ItemsOff("edges", edges, "patch").Concat(ItemsOff("faces to carry on", faces, "patch")).Concat(ItemsOff("points", points, "patch")))
        {
            said.Add(("swarf.patch-item-off", off, TurnOn));
        }

        if (points is not null && through.Count == 0)
        {
            said.Add(("swarf.patch-no-points", "Through points is given a list with no points in it, so the patch goes through none.", "Put points in the list, or turn on those that are off; or take the list away."));
        }

        check();
        // Once for all that asks: Kerf goes by an edge's length, so on a finely waved one each place takes it milliseconds.
        var sampled = loop.Select(e => Enumerable.Range(0, Along + 1).Select(k =>
        {
            check();
            return e.PositionAt(k / (double)Along);
        }).ToArray()).ToList();
        var rims = sampled.SelectMany(e => e).ToList();
        var flat = patch.Report.Construction == PatchConstruction.Plane;
        // A plane, and a ball or a cone Kerf carries on as itself, can neither fold nor cross.
        var exact = flat || patch.Report.Construction == PatchConstruction.Quadric;
        var seen = exact ? null : Look(face, sampled, rims, whole: patch.Report.Construction == PatchConstruction.Coons, patch.Report.Deviation, check);
        var ring = Ring(sampled);
        var across = Through(ring);
        // The way straight through its loop; none for a wall that comes nearly back to where it starts, or a strip twisted evenly.
        var way = flat ? face.NormalAt() : across.Magnitude > 0.01 * (seen?.Area ?? face.Area) ? Unit(across) * (across.Dot(seen?.Facing ?? face.NormalAt()) < 0 ? -1 : 1) : (Vector3D?)null;
        if (seen is { Mesh: var (nodes, corners) } && Crosses(nodes, corners, token) is var crosses and not false)
        {
            if (crosses is true)
            {
                throw new Refused("swarf.patch-crosses", "The patch would pass through itself, so it was refused.", "The loop is too twisted for one surface: fill it in parts, with an edge drawn across it between them.");
            }

            seen = seen with { Mesh = null };
        }

        if (!exact && seen is not { Mesh: not null, Fine: true })
        {
            said.Add(("swarf.patch-not-checked", "The patch is too finely shaped to look over closely, so Swarf can't tell whether it passes through itself or folds.", "Look it over in the view before using it; or fill the loop in parts."));
        }

        // Some of it faces against the way straight out: so does a wall that goes more than half way round, and must, as its loop seen straight on
        // crosses itself. One across a loop that doesn't need never have, unless faces beside it or points sent it there.
        var against = seen is not null && (way is not { } main || seen.Normals.Any(n => n.Dot(main) < -0.001));
        var folds = seen is { Folds: true } || (against && way is { } on && tangent.Count == 0 && through.Count == 0 && Clear(ring, on));
        if (folds)
        {
            said.Add(("swarf.patch-folds", "The patch folds back over itself, so it reaches outside its edges or doubles over inside them.",
                "A loop with a corner that turns inwards does this. Fill it in parts, with an edge drawn across from that corner."));
        }

        var wraps = against && !folds;
        check();
        var middle = Middle(rims);
        var width = 2 * rims.Max(p => p.DistanceTo(middle));
        var (rise, swells) = Past(face, loop, through, way ?? new Vector3D(0, 0, 1), seen?.Places);
        // Kerf's boxes and the edges themselves are this near.
        var hair = System.Math.Max(3 * patch.Report.Deviation, System.Math.Min(0.001, 1e-4 * width));
        if (swells is { } far && far > Swell * width)
        {
            said.Add(("swarf.patch-swells", $"The patch swells {F(System.Math.Round(far, 3))} mm past its loop, which is {F(System.Math.Round(width, 3))} mm across{(beside.Count > 0 ? ", to carry on the faces beside it" : "")}.",
                beside.Count > 0 ? "If that isn't meant, add a point under Through points to hold it in, or set Beside the loop to Free." : "If that isn't meant, add a point under Through points to hold it in."));
        }

        // Which side it faces is Swarf's to say, as Thicken's Out and Split's Top go by it: the side the faces it carries on do. Else, where it
        // wraps, outwards, away from its middle, as a solid's side does; else up, else towards +X, else +Y, as an axis taken from geometry points.
        var with = patch.Report.Edges.Where(e => e.TangentTo is not null).Sum(e => face.NormalAt(e.Boundary.PositionAt(0.5)).Dot(e.TangentTo!.Value.NormalAt(e.Boundary.PositionAt(0.5))));
        var turned = false;
        if (System.Math.Abs(with) > 0.5)
        {
            turned = with < 0;
        }
        else if (wraps && System.Math.Abs(seen!.Outwards) > 0.05)
        {
            turned = seen.Outwards < 0;
        }
        else if (way is { } n)
        {
            turned = !Up(n);
        }
        else
        {
            said.Add(("swarf.patch-side-unsure", "The patch twists or winds so evenly that neither side of it is its outside, so which side it faces goes by how its edges were drawn.", "Check the plain side in the view before thickening it Out or In, or splitting along it."));
        }

        return new Patched(Shell.Create([turned ? face.Reversed() : face]), patch.Report, rise <= hair ? 0 : rise, wraps, said);
    }

    // The coarsest patch that is near enough. The finest Kerf can make comes nearest, but Kerf takes 15 s to enclose one that it takes
    // 0.3 s for where it is coarser, so each finer one is made only where the one before was refused for how near it came.
    private static global::Kerf.Result<Patch> Near(System.Collections.Generic.List<Edge> loop, System.Collections.Generic.List<Face> tangent, System.Collections.Generic.List<Point3D> through, int step, System.Diagnostics.Stopwatch clock, double seconds)
    {
        (int Degree, int Segments)[] fineness = [(8, 30), (12, 60), (16, 60), (25, 60)];
        var made = Patch.Make(loop.Cast<IShape>(), new PatchOptions
        {
            TangentTo = [.. tangent], Points = [.. through], Tolerance = NoLimit, AngularTolerance = Angle.FromDegrees(0.1),
            MaxDegree = fineness[step].Degree, MaxSegments = fineness[step].Segments,
            Timeout = System.TimeSpan.FromSeconds(System.Math.Max(1e-6, seconds - clock.Elapsed.TotalSeconds)),
        });
        return step < fineness.Length - 1 && made.Error is { Code.Value: "modeling.patch-inexact" or "modeling.patch-not-tangent" } ? Near(loop, tangent, through, step + 1, clock, seconds) : made;
    }

    private static bool Up(Vector3D n) => System.Math.Abs(n.Z) > 1e-6 ? n.Z > 0 : System.Math.Abs(n.X) > 1e-6 ? n.X > 0 : n.Y >= 0;

    // What is seen of a patch by going over it: the normals of its small parts, which way they face on the whole, whether outwards from its
    // middle (1 for a tube, 0 for a plane), whether it folds, its triangles, and whether they are fine enough for how it bends.
    private sealed record Looked(Vector3D Facing, double Area, double Outwards, bool Folds, bool Fine, System.Collections.Generic.IReadOnlyList<Vector3D> Normals, System.Collections.Generic.IReadOnlyList<Point3D> Places, (double[] P, int[] T)? Mesh);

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

    // Whether a loop, seen straight on along a way, never crosses or runs over itself.
    private static bool Clear(System.Collections.Generic.IReadOnlyList<Point3D> ring, Vector3D way)
    {
        var x = Unit(way.Cross(System.Math.Abs(way.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0)));
        var y = way.Cross(x);
        var at = ring.Select(p => (X: (p - ring[0]).Dot(x), Y: (p - ring[0]).Dot(y))).ToList();
        at = [.. at.Where((p, k) => System.Math.Abs(p.X - at[(k + 1) % at.Count].X) + System.Math.Abs(p.Y - at[(k + 1) % at.Count].Y) > 0)];
        var n = at.Count;
        var hair = 1e-9 * System.Math.Pow(at.Max(p => p.X) - at.Min(p => p.X) + at.Max(p => p.Y) - at.Min(p => p.Y), 2);
        // Which side of a line from a to b a place is: 0 on it.
        int Side((double X, double Y) a, (double X, double Y) b, (double X, double Y) p) =>
            ((b.X - a.X) * (p.Y - a.Y)) - ((b.Y - a.Y) * (p.X - a.X)) is var s && System.Math.Abs(s) <= hair ? 0 : System.Math.Sign(s);
        for (var i = 0; i < n; i++)
        {
            var (a, b) = (at[i], at[(i + 1) % n]);
            // Back the way it came.
            var c = at[(i + 2) % n];
            if (Side(a, b, c) == 0 && ((b.X - a.X) * (c.X - b.X)) + ((b.Y - a.Y) * (c.Y - b.Y)) < 0)
            {
                return false;
            }

            for (var j = i + 2; j < n && (j + 1) % n != i; j++)
            {
                var (p, q) = (at[j], at[(j + 1) % n]);
                if (System.Math.Max(a.X, b.X) >= System.Math.Min(p.X, q.X) && System.Math.Max(p.X, q.X) >= System.Math.Min(a.X, b.X) &&
                    System.Math.Max(a.Y, b.Y) >= System.Math.Min(p.Y, q.Y) && System.Math.Max(p.Y, q.Y) >= System.Math.Min(a.Y, b.Y) &&
                    Side(a, b, p) * Side(a, b, q) <= 0 && Side(p, q, a) * Side(p, q, b) <= 0)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // Goes over a patch by its own two directions, in steps of about 10° of its bending. A trimmed one is looked at inside its edges only. What is
    // narrower than a step isn't seen.
    private static Looked? Look(Face face, System.Collections.Generic.IReadOnlyList<Point3D[]> loop, System.Collections.Generic.IReadOnlyList<Point3D> rims, bool whole, double off, System.Action check)
    {
        const int least = 24, most = 60_000;
        // How far it turns along a line across it one way, at the line where it turns most, in steps of 10°.
        int Steps(System.Func<double, double, Point3D> at, out double turns)
        {
            turns = 0;
            foreach (var line in new[] { 0.02, 0.5, 0.98 })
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
        else if (!Trimmed(face, loop, rims, p, inside, off, check))
        {
            return null;
        }

        var (sum, all) = (new Vector3D(0, 0, 0), 0.0);
        var normals = new System.Collections.Generic.List<(Vector3D Unit, double Area, Point3D At)>();
        var corners = new System.Collections.Generic.List<int>();
        (double Sharp, int I, int J) flattest = (-1, 0, 0);
        for (var i = 0; i < across; i++)
        {
            for (var j = 0; j < up; j++)
            {
                if (!inside[i, j] || !inside[i + 1, j] || !inside[i, j + 1] || !inside[i + 1, j + 1])
                {
                    continue;
                }

                int At(int x, int y) => (x * (up + 1)) + y;
                corners.AddRange([At(i, j), At(i + 1, j), At(i + 1, j + 1), At(i, j), At(i + 1, j + 1), At(i, j + 1)]);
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
        var middle = normals.Aggregate(new Vector3D(0, 0, 0), (m, n) => m + ((n.At - p[0, 0]) * (n.Area / all)));
        var centre = p[0, 0] + middle;
        var (outwards, reach) = (0.0, 0.0);
        foreach (var n in normals)
        {
            var from = n.At - centre;
            (outwards, reach) = (outwards + (n.Area * n.Unit.Dot(from)), reach + (n.Area * from.Magnitude));
        }

        check();
        var flatNodes = new double[3 * (across + 1) * (up + 1)];
        for (var i = 0; i <= across; i++)
        {
            for (var j = 0; j <= up; j++)
            {
                var k = 3 * ((i * (up + 1)) + j);
                (flatNodes[k], flatNodes[k + 1], flatNodes[k + 2]) = (p[i, j].X, p[i, j].Y, p[i, j].Z);
            }
        }

        return new Looked(sum * own, 0.5 * all, reach > 0 ? own * outwards / reach : 0, Folds(p, inside), fine, [.. normals.Select(n => n.Unit * own)], [.. from i in Enumerable.Range(0, across + 1) from j in Enumerable.Range(0, up + 1) where inside[i, j] select p[i, j]], MeshCheck.Weld(flatNodes, [.. corners]));
    }

    // Which of the places looked at are inside a trimmed patch's edges, by its own two directions. False where an edge can't be found on it.
    private static bool Trimmed(Face face, System.Collections.Generic.IReadOnlyList<Point3D[]> loop, System.Collections.Generic.IReadOnlyList<Point3D> rims, Point3D[,] p, bool[,] inside, double off, System.Action check)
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
                    return false;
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

        return true;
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

    // Whether its triangles pass through one another; null where there are too many, or too crowded, to say.
    private static bool? Crosses(double[] nodes, int[] corners, System.Threading.CancellationToken token) => MeshCheck.Crossings(nodes, corners, token) is { } count ? count > 0 : null;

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
        not ModelShape and System.Collections.IEnumerable items and not string => items.Cast<object>().SelectMany((x, n) => EdgesOf(x, item ?? PlaceOf(items, n))),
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
        not ModelShape and not System.Collections.Generic.IEnumerable<Edge> and System.Collections.IEnumerable items and not string => items.Cast<object>().SelectMany((x, n) => FacesOf(x, item ?? PlaceOf(items, n))),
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
        ItemsOff("faces", faces, "solid").Select(off => ("swarf.enclose-item-off", off, TurnOn));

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
        (double Wide, Point3D At)? gap = null, strip = null;
        var close = new bool[runs.Count];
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
                }

                if (wide <= System.Math.Min(0.01, 0.01 * edges[i].Length))
                {
                    gap = gap is { } widest && widest.Wide >= wide ? gap : (wide, at);
                }
                else
                {
                    strip = strip is { } widest && widest.Wide >= wide ? strip : (wide, at);
                }
            }
        }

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
        var widestOf = System.Math.Max(gap?.Wide ?? 0, strip?.Wide ?? 0);
        var ends = runs.Where((_, i) => close[i]).SelectMany(r => new[] { r[0], r[^1] }).ToList();
        openings.RemoveAll(o => Across(o) <= (1.5 * widestOf) + same && ends.Count(e => o.Any(p => p.DistanceTo(e) < same)) >= 2);

        var said = new System.Collections.Generic.List<string>();
        var tries = new System.Collections.Generic.List<string>();
        if (gap is var (width, place))
        {
            said.Add($"There is a gap between two of them up to {F(width)} mm wide, near {P(place)}.");
        }

        if (strip is var (apart, there))
        {
            said.Add($"There is a gap between two of them up to {F(apart)} mm wide, near {P(there)}, or a narrow face is missing there.");
        }

        if (gap is not null || strip is not null)
        {
            tries.Add($"{(strip is null ? "Make" : "If they are meant to meet, make")} the faces meet exactly, edge to edge: fill the gap with a Patch of the solid's own edges, or draw both faces from the same curve.");
        }

        if (strip is not null)
        {
            tries.Add("If a face is missing between them, add it: picked on the solid it is of, or a sketch of its shape.");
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

    private static string P(Point3D p) => $"({F(p.X)}, {F(p.Y)}, {F(p.Z)})";

    // A figure as a maker reads it: four places, and one too small for them in full enough to be told from nothing.
    private static string F(double x)
    {
        var text = System.Math.Abs(x) >= 5e-5 || System.Math.Abs(x) < 1e-7 ? x.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) : x.ToString("0.#######", System.Globalization.CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }
    // </exported>
}
