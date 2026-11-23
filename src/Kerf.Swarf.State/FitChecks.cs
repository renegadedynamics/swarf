using System.Globalization;
using System.Numerics;
using Kerf.Booleans;
using Kerf.Measurement;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Shape = Kerf.Topology.Shape;

namespace Kerf.Swarf.State;

/// <summary>What Check fit found of a pair of bodies.</summary>
public enum FitKind
{
    /// <summary>They share volume: as separate parts they can't both be where they are.</summary>
    Overlap,

    /// <summary>They meet, with no volume shared: printed together they fuse there.</summary>
    Touching,

    /// <summary>A gap closer than the least gap wanted.</summary>
    TooClose,

    /// <summary>A gap that is a thread's or a nut trap's own fit, from its allowance: said, not warned.</summary>
    Fit,

    /// <summary>A gap at least the least gap wanted, measured.</summary>
    Apart,

    /// <summary>Not checked: Kerf failed on the pair, or the check stopped at its bound or was cancelled.</summary>
    Unchecked,
}

/// <summary>One body checked: its name as the view's list of bodies names it, the view's item it is in, the node that made
/// it, and whether it is a mesh (checked on its triangles).</summary>
public sealed record FitBody(string Name, string Item, NodeId? Node, bool Mesh)
{
    /// <summary>Its box, in the model's coordinates (Kerf's box round the solid, or the mesh's).</summary>
    public Bounds Box { get; init; }
}

/// <summary>
/// What Check fit found of one pair of bodies (by their places in <see cref="FitReport.Bodies"/>): what it is, its code and
/// words, and where on the model: the two nearest points of a gap, the box of an overlap or a contact, and the overlap's
/// edges (lines, in pairs of points) to draw over the model.
/// </summary>
public sealed record FitPair(int A, int B, FitKind Kind, string Code, string Message)
{
    /// <summary>A note, said quietly (a thread's or a trap's own fit, a gap wide enough): nothing to do about it.</summary>
    public bool Note => Kind is FitKind.Fit or FitKind.Apart;

    /// <summary>The least distance between them, where measured (0 for touching and overlapping).</summary>
    public double? Distance { get; init; }

    /// <summary>The nearest points, on A and on B, where measured.</summary>
    public (Vector3 A, Vector3 B)? Nearest { get; init; }

    /// <summary>The volume they share, where they overlap and it was measured (never on meshes).</summary>
    public double? Volume { get; init; }

    /// <summary>The area of their faces lying on one another, where they touch face to face.</summary>
    public double? Contact { get; init; }

    /// <summary>Where it is: the box round the shared volume, or round the faces in contact.</summary>
    public Bounds? Box { get; init; }

    /// <summary>Lines to draw it by, two points a line: the shared volume's edges, or the contact's.</summary>
    public IReadOnlyList<Vector3> Lines { get; init; } = [];

    /// <summary>Whether it was measured on meshes (a body is an imported mesh), not on exact solids.</summary>
    public bool OnMeshes { get; init; }
}

/// <summary>
/// What Check fit found of what an export would write (the selected part, else the model's result; a body hidden in the
/// view left out, as an export leaves it): every pair of its bodies, or the pairs among those asked for. <see
/// cref="Finished"/> is false where it was cancelled: then nothing it didn't reach is known, and it never says "nothing
/// overlaps".
/// </summary>
public sealed record FitReport(NodeId Node, string What, double Gap, IReadOnlyList<FitBody> Bodies, IReadOnlyList<FitPair> Pairs)
{
    /// <summary>The graph checked, so a report of another (one edited since) is known to be out of date.</summary>
    public Graph? Graph { get; init; }

    /// <summary>The bodies hidden in the view when checked (what is checked is what is shown).</summary>
    public IReadOnlyList<HiddenBody> Hidden { get; init; } = [];

    /// <summary>Whether the least gap is the maker's own; if not, Swarf's, and said.</summary>
    public bool GapChosen { get; init; }

    /// <summary>Whether it ran to its end (not cancelled).</summary>
    public bool Finished { get; init; } = true;

    /// <summary>The pairs whose boxes are farther apart than the least gap, so not measured exactly: clear.</summary>
    public int Clear { get; init; }

    /// <summary>How many pairs were looked at: every pair, or those among the bodies asked for.</summary>
    public int Looked { get; init; }

    /// <summary>What wasn't checked and why, said beside the pairs: bodies hidden or left out, pairs past the bound.</summary>
    public IReadOnlyList<string> Unchecked { get; init; } = [];

    /// <summary>The exact intersections and distances Kerf was asked for.</summary>
    public (int Booleans, int Distances) Work { get; init; }

    /// <summary>The warnings: overlaps, touching and too close, and pairs not checked.</summary>
    public IEnumerable<FitPair> Warnings => Pairs.Where(p => !p.Note);

    /// <summary>"Touching: lid and box. Nothing overlaps.": what is heard, and the panel's summary.</summary>
    public string Counted
    {
        get
        {
            if (Bodies.Count < 2)
            {
                return "one body, so nothing to check between";
            }

            var overlaps = Pairs.Count(p => p.Kind == FitKind.Overlap);
            var touching = Pairs.Count(p => p.Kind == FitKind.Touching);
            var close = Pairs.Count(p => p.Kind == FitKind.TooClose);
            var notChecked = Pairs.Count(p => p.Kind == FitKind.Unchecked);
            var parts = new List<string>();
            if (overlaps > 0)
            {
                parts.Add(overlaps == 1 ? "1 pair overlaps" : $"{overlaps} pairs overlap");
            }

            if (touching > 0)
            {
                parts.Add(touching == 1 ? "1 pair touches" : $"{touching} pairs touch");
            }

            if (close > 0)
            {
                parts.Add(close == 1 ? $"1 pair is closer than {FitChecks.Mm(Gap)} mm" : $"{close} pairs are closer than {FitChecks.Mm(Gap)} mm");
            }

            // A thread in its hole and a nut in its trap are said as what they are, so "nothing comes closer" is never said
            // of a pair a tenth apart.
            var threads = Pairs.Count(p => p.Code == "swarf.fit-thread");
            var nuts = Pairs.Count(p => p.Code == "swarf.fit-trap");
            if (threads > 0)
            {
                parts.Add(threads == 1 ? "1 thread in its hole" : $"{threads} threads in their holes");
            }

            if (nuts > 0)
            {
                parts.Add(nuts == 1 ? "1 nut in its trap" : $"{nuts} nuts in their traps");
            }

            if (notChecked > 0 || !Finished)
            {
                parts.Add(!Finished ? "not finished" : notChecked == 1 ? "1 pair not checked" : $"{notChecked} pairs not checked");
            }

            // Never "nothing overlaps" where a pair wasn't checked: of the rest, only.
            if (overlaps == 0)
            {
                parts.Add(notChecked > 0 || !Finished ? "no overlap among the rest" : parts.Count == 0 ? $"nothing overlaps, touches or comes closer than {FitChecks.Mm(Gap)} mm" : "nothing overlaps");
            }

            return string.Join("; ", parts);
        }
    }
}

/// <summary>Why Check fit couldn't run, in Swarf's own words, with a code.</summary>
public sealed class FitCheckException(string message, string code) : Exception(message)
{
    public string Said => Message;

    public string Code { get; } = code;
}

/// <summary>
/// Check fit (the roadmap's "Interference and clearance", 23 November 2026): whether the bodies of a multi-part design
/// overlap, touch, or come closer than the least gap the maker wants between parts printed together; one place for the
/// app's panel, the command line's <c>fit-check</c> and the assistants' <c>fit_check</c>, so each says the same pairs with
/// the same figures. Never run by an export.
/// <para>
/// <b>Exact:</b> overlaps by Kerf's Boolean intersection of the solids, gaps by Kerf's distance between them, never a mesh's;
/// a mesh (an imported STL's or 3MF's) is checked on its triangles, said. <b>Honest:</b> a pair Kerf fails on, or the check
/// stops before, is said as not checked with a code, never shown as clear. <b>Bounded:</b> N bodies make N(N−1)/2 pairs,
/// each first judged by the bodies' boxes grown by the least gap (no Kerf call), and at most <see cref="MostBooleans"/>
/// intersections and <see cref="MostDistances"/> distances a run; past them it stops, saying which pairs it didn't check.
/// </para>
/// </summary>
public static class FitChecks
{
    /// <summary>The most exact intersections a run asks Kerf for (each pair at a distance of nought, and the faces of a
    /// contact): past it the pairs left are said as not checked.</summary>
    public const int MostBooleans = 100;

    /// <summary>The most exact distances a run asks Kerf for (each pair whose boxes come within the least gap).</summary>
    public const int MostDistances = 500;

    /// <summary>The most triangle pairs measured for one pair where a body is a mesh.</summary>
    public const long MostMeshWork = 20_000_000;

    /// <summary>A distance at most this, in millimetres, is nought: the bodies meet (touch or overlap).</summary>
    public const double Meeting = 1e-6;

    /// <summary>What the check never covers, said in the panel and the tools.</summary>
    public const string NotCovered = "Not checked: whether parts can be put together (a path in for each), how they move, and what a printer does to sizes " +
                                     "(holes print small, outsides large): the least gap is where that is allowed for.";

    private const string Measured = "Measured on Kerf's exact solids: overlaps by intersecting them, gaps by the least distance between them.";

    /// <summary>
    /// Checks the bodies of what an export of the state would write. <paramref name="only"/>, where given, names the bodies
    /// to check (as the view's list of bodies names them, or by number from 1): two or more, the pairs among them; one, it
    /// with every other. Throws <see cref="ShapeExportException"/> where there's nothing to check (as an export would refuse),
    /// <see cref="FitCheckException"/> for a body asked for that isn't there, and <see cref="OperationCanceledException"/>
    /// when cancelled.
    /// </summary>
    public static FitReport Run(AppState s, double gap, NodeId? node = null, IReadOnlyList<string>? only = null, bool withHidden = false,
                                IProgress<double>? progress = null, CancellationToken cancellationToken = default, bool gapChosen = true,
                                int mostBooleans = MostBooleans, int mostDistances = MostDistances)
    {
        var (id, what, items) = ItemsOf(s, node);
        var hidden = withHidden ? [] : Bodies.Of(s, Shown.For(s)).Bodies.Where(b => b.Hidden).Select(b => b.Solid).ToList();
        var bodies = new List<(FitBody Body, Shape? Solid, Func<FitMesh>? Mesh, IReadOnlyList<ThreadMark> Threads, IReadOnlyList<(NutPlace Place, string Name)> Traps)>();
        var missed = new List<string>();
        var left = 0;
        var sketches = 0;
        foreach (var item in items)
        {
            // Named as the view's list of bodies names them, so the words and the list agree.
            var label = item.Node is { } n && s.Graph.Find(n) is not null ? Telling.Name(s.Graph, n) : item.Id;
            var value = item.Node is { } of ? OffValue.Shown(s.ResultOf(of)) : null;
            var map = BodyMap.Of(item.Shape);
            if (MeshValue.IsMesh(item.Shape) && value is MeshValue mesh)
            {
                if (hidden.Any(h => h.IsSame(map.Solids[0])))
                {
                    left++;
                    continue;
                }

                // A 3MF's bodies each its own, named as its file names them; an STL is one.
                var parts = mesh.Bodies.Count > 1 ? mesh.Bodies.Select(b => (Name: $"{label}: {b.Name}", b.Mesh, Closed: b.Health.OpenEdges == 0)).ToList()
                    : [(Name: label, mesh.Mesh, Closed: mesh.Health.OpenEdges == 0)];
                foreach (var (name, triangles, closed) in parts)
                {
                    var fit = FitMesh.Of(triangles.Positions, triangles.Corners, closed);
                    bodies.Add((new FitBody(name, item.Id, item.Node, true) { Box = new Bounds(F(fit.Min), F(fit.Max)) }, null, () => fit, [], []));
                }

                continue;
            }

            if (item.Shape is not Part)
            {
                sketches++;
                continue;
            }

            var named = value is not null ? ShapeExport.FileNames(value, item.Shape) : [];
            var threads = value is PartValue p ? p.Threads : [];
            var traps = value is PartValue q ? q.NutTraps.Select(t => (t, label)).ToList() : [];
            for (var i = 0; i < map.Count; i++)
            {
                if (hidden.Any(h => h.IsSame(map.Solids[i])))
                {
                    left++;
                    continue;
                }

                var solid = map.Solids[i];
                var box = solid.Bounds(optimal: false);
                var bounds = new Bounds(F(box.Min), F(box.Max));
                var name = ShapeExport.BodyName(label, i, map.Count, named.Count == map.Count ? named[i] : null);
                // A thread or a trap is this body's where its middle is in the body's box (a part of several solids).
                bool Holds(Kerf.Geometry.Point3D at) => at.X >= box.Min.X && at.X <= box.Max.X && at.Y >= box.Min.Y && at.Y <= box.Max.Y && at.Z >= box.Min.Z && at.Z <= box.Max.Z;
                var own = threads.Where(t => Holds(Along(t.Place, (t.Place.From + t.Place.To) / 2))).ToList();
                var trapped = traps.Where(t => Holds(TrapMiddle(t.t))).Select(t => (t.t, t.label)).ToList();
                bodies.Add((new FitBody(name, item.Id, item.Node, false) { Box = bounds }, solid, null, own, trapped));
            }
        }

        if (bodies.Count == 0)
        {
            throw left > 0
                ? new ShapeExportException($"Every body of {what} is hidden in the view, so there's nothing to check.", "swarf.export-all-hidden") { Try = "Show a body (its eye in the list of bodies, or Show all) and check again." }
                : new ShapeExportException($"{what} is no solid, so there are no bodies to check.", "swarf.export-not-a-solid");
        }

        if (left > 0)
        {
            missed.Add($"{(left == 1 ? "1 body" : $"{left} bodies")} hidden in the view {(left == 1 ? "isn't" : "aren't")} checked: what is shown is what is checked, as it is what is exported.");
        }

        if (sketches > 0)
        {
            missed.Add($"{(sketches == 1 ? "1 sketch" : $"{sketches} sketches")} {(sketches == 1 ? "isn't" : "aren't")} checked: a sketch has no volume to overlap.");
        }

        var report = new FitReport(id, what, gap, [.. bodies.Select(b => b.Body)], [])
        {
            Graph = s.Graph, Hidden = withHidden ? [] : s.View.HiddenBodies, GapChosen = gapChosen,
        };

        // Which pairs: all, or those among the bodies asked for (one: it with every other).
        var asked = Asked(bodies.Select(b => b.Body).ToList(), only);
        var pairs = new List<(int A, int B)>();
        for (var a = 0; a < bodies.Count; a++)
        {
            for (var b = a + 1; b < bodies.Count; b++)
            {
                if (asked is null || (asked.Count == 1 ? asked.Contains(a) || asked.Contains(b) : asked.Contains(a) && asked.Contains(b)))
                {
                    pairs.Add((a, b));
                }
            }
        }

        // The boxes first, grown by the least gap: a pair whose boxes don't meet so is farther apart than it, with no Kerf call.
        var near = pairs.Where(p => BoxGap(bodies[p.A].Body.Box, bodies[p.B].Body.Box) <= gap + Meeting).ToList();
        var found = new List<FitPair>();
        var (booleans, distances) = (0, 0);
        var stopped = new List<(int A, int B)>();
        var finished = true;
        string Name(int i) => bodies[i].Body.Name;
        for (var k = 0; k < near.Count; k++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                finished = false;
                break;
            }

            progress?.Report((double)k / near.Count);
            var (a, b) = near[k];
            var (first, second) = (bodies[a], bodies[b]);
            if (first.Solid is { } sa && second.Solid is { } sb)
            {
                if (distances >= mostDistances)
                {
                    stopped.Add((a, b));
                    continue;
                }

                distances++;
                FitPair pair;
                try
                {
                    pair = Exact(a, b, Name(a), Name(b), sa, sb, first.Threads, second.Threads, first.Traps, second.Traps, gap, mostBooleans, ref booleans, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    finished = false;
                    break;
                }

                if (pair.Code == "swarf.fit-limit")
                {
                    stopped.Add((a, b));
                    continue;
                }

                found.Add(pair);
            }
            else
            {
                try
                {
                    found.Add(OnMeshes(a, b, Name(a), Name(b), first.Mesh?.Invoke() ?? MeshOf(first.Solid!.Value, cancellationToken), second.Mesh?.Invoke() ?? MeshOf(second.Solid!.Value, cancellationToken),
                                       first.Solid is null ? Name(a) : Name(b), gap, cancellationToken));
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    finished = false;
                    break;
                }
            }
        }

        if (stopped.Count > 0)
        {
            var named = string.Join("; ", stopped.Take(8).Select(p => $"{Name(p.A)} and {Name(p.B)}")) + (stopped.Count > 8 ? $"; and {stopped.Count - 8} more" : "");
            foreach (var (a, b) in stopped)
            {
                found.Add(new FitPair(a, b, FitKind.Unchecked, "swarf.fit-limit",
                                      $"{Cap(Name(a))} and {Name(b)} weren't checked: the check stops after {mostBooleans} exact intersections or {mostDistances} distances, so it can't run for ever on a large model."));
            }

            missed.Add($"{(stopped.Count == 1 ? "1 pair wasn't" : $"{stopped.Count} pairs weren't")} checked ({named}): the check stops after {mostBooleans} exact intersections or " +
                       $"{mostDistances} distances. Pick faces on the bodies to check (or name them to the command), so only their pairs are checked.");
        }

        progress?.Report(1);
        return report with
        {
            Pairs = [.. found.OrderBy(p => Rank(p.Kind)).ThenBy(p => p.A).ThenBy(p => p.B)],
            Clear = pairs.Count - near.Count, Looked = pairs.Count, Unchecked = missed, Finished = finished, Work = (booleans, distances),
        };
    }

    // The order pairs are listed in: what to look at first.
    private static int Rank(FitKind kind) => kind switch
    {
        FitKind.Overlap => 0,
        FitKind.Unchecked => 1,
        FitKind.Touching => 2,
        FitKind.TooClose => 3,
        FitKind.Fit => 4,
        _ => 5,
    };

    // The node checked, how it is named, and its items: as an export takes them, or a mesh node's alone.
    private static (NodeId Id, string What, IReadOnlyList<ShownItem> Items) ItemsOf(AppState s, NodeId? node)
    {
        if (Exports.NodeFor(s, ShapeFormat.ThreeMf, node) is { } at && OffValue.Shown(s.ResultOf(at)) is MeshValue mesh)
        {
            return (at, ShapeExport.What(s.Graph, at, s.Results), [new ShownItem(at.Value, at, mesh.Shown)]);
        }

        var (id, what, _, items) = Exports.Items(s, ShapeFormat.ThreeMf, node);
        return (id, what, items);
    }

    // The bodies asked for, by name or by number from 1; null for every one.
    private static HashSet<int>? Asked(List<FitBody> bodies, IReadOnlyList<string>? only)
    {
        if (only is null || only.Count == 0)
        {
            return null;
        }

        var asked = new HashSet<int>();
        foreach (var given in only)
        {
            var t = given.Trim();
            var at = bodies.FindIndex(b => string.Equals(b.Name, t, StringComparison.OrdinalIgnoreCase));
            if (at < 0 && int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= bodies.Count)
            {
                at = number - 1;
            }

            // A mesh's bodies by the mesh's own name, as the view lists it (one body, its 3MF's bodies within).
            var within = bodies.Select((b, i) => (b, i)).Where(x => x.b.Mesh && x.b.Name.StartsWith(t + ": ", StringComparison.OrdinalIgnoreCase)).Select(x => x.i).ToList();
            if (at < 0 && within.Count > 0)
            {
                asked.UnionWith(within);
                continue;
            }

            if (at < 0)
            {
                throw new FitCheckException($"There's no body \"{t}\" to check: the bodies are {string.Join(", ", bodies.Select((b, i) => $"{i + 1} ({b.Name})"))}.", "swarf.fit-no-body");
            }

            asked.Add(at);
        }

        return asked;
    }

    // One pair of solids, exactly: Kerf's distance first; where it is nought, Kerf's intersection says overlap or touch.
    private static FitPair Exact(int a, int b, string nameA, string nameB, Shape sa, Shape sb, IReadOnlyList<ThreadMark> threadsA, IReadOnlyList<ThreadMark> threadsB,
                                 IReadOnlyList<(NutPlace Place, string Name)> trapsA, IReadOnlyList<(NutPlace Place, string Name)> trapsB, double gap, int mostBooleans, ref int booleans,
                                 CancellationToken cancellationToken)
    {
        var measured = sa.Distance(sb, new DistanceOptions { Parallel = true }, cancellationToken);
        if (!measured.TryGetValue(out var distance) || distance.Solutions.Length == 0)
        {
            return new FitPair(a, b, FitKind.Unchecked, "swarf.fit-unchecked",
                               $"{Cap(nameA)} and {nameB} couldn't be checked: Kerf couldn't measure the distance between them, so whether they overlap isn't known.");
        }

        var d = distance.Value;
        var (pa, pb) = (V(distance.Solutions[0].OnA), V(distance.Solutions[0].OnB));
        if (d > Meeting)
        {
            var near = (pa, pb);
            // A thread's own fit: an inside thread of one and an outside thread of the other, one helix, the nearest points
            // in the thread. Said as the allowance's, not against the least gap, which is for parts printed side by side.
            if ((Threaded(threadsA, threadsB, distance.Solutions[0].OnA) ?? Threaded(threadsB, threadsA, distance.Solutions[0].OnB)) is { } thread)
            {
                return new FitPair(a, b, FitKind.Fit, "swarf.fit-thread",
                                   $"The {thread.Size} threads of {nameA} and {nameB} go together, {Mm(d)} mm apart on their flanks at the nearest: the fit their allowances leave " +
                                   $"({Mm(thread.Allowances)} mm on the diameter between them).")
                {
                    Distance = d, Nearest = near,
                };
            }

            if ((Trapped(trapsA, sb) ?? Trapped(trapsB, sa)) is { } trap)
            {
                var (nut, holder) = Trapped(trapsA, sb) is not null ? (nameB, trap) : (nameA, trap);
                return new FitPair(a, b, FitKind.Fit, "swarf.fit-trap",
                                   $"{Cap(nut)} sits in the nut trap of {holder}, {Mm(d)} mm from its pocket at the nearest: the fit the trap's Allowance leaves.")
                {
                    Distance = d, Nearest = near,
                };
            }

            return d < gap
                ? new FitPair(a, b, FitKind.TooClose, "swarf.fit-too-close",
                              $"{Cap(nameA)} and {nameB} are {Mm(d)} mm apart at the nearest: closer than the {Mm(gap)} mm you want between parts, so printed together they may fuse there.")
                {
                    Distance = d, Nearest = near,
                }
                : new FitPair(a, b, FitKind.Apart, "swarf.fit-gap", $"{Cap(nameA)} and {nameB} are {Mm(d)} mm apart at the nearest.") { Distance = d, Nearest = near };
        }

        if (booleans >= mostBooleans)
        {
            return new FitPair(a, b, FitKind.Unchecked, "swarf.fit-limit", "");
        }

        booleans++;
        var common = BooleanOperations.Common([sa], [sb], null, null, cancellationToken);
        if (!common.TryGetValue(out var shared))
        {
            // A tapped part and its bolt: Kerf 0.9.0 takes a point a hundredth into a thread's groove for inside, and so can
            // refuse a true intersection of the two (docs/kerf-requests.md, 43). Said as such, by the thread: never clear,
            // never an overlap.
            if (Mating(threadsA, threadsB) is { } size)
            {
                return new FitPair(a, b, FitKind.Unchecked, "swarf.fit-thread-unchecked",
                                   $"{Cap(nameA)} and {nameB} meet, and their {size} threads go together, but couldn't be checked further: Kerf couldn't intersect " +
                                   "the threads, which it can't yet do reliably for a thread in its tapped hole, so whether they overlap or only touch isn't known. " +
                                   "Check that the threads are in step (a part moved along the thread's axis by other than whole pitches isn't).")
                {
                    Distance = 0, Nearest = (pa, pb),
                };
            }

            return new FitPair(a, b, FitKind.Unchecked, "swarf.fit-unchecked",
                               $"{Cap(nameA)} and {nameB} meet, but couldn't be checked further: Kerf couldn't intersect them, so whether they overlap or only touch isn't known.")
            {
                Distance = 0, Nearest = (pa, pb),
            };
        }

        var volume = shared.Shape.IsEmpty ? 0 : shared.Shape.Volume;
        if (volume > Math.Max(1e-6, 1e-9 * Math.Min(sa.Volume, sb.Volume)))
        {
            var box = shared.Shape.Bounds(optimal: true);
            var bounds = new Bounds(F(box.Min), F(box.Max));
            var size = box.Max - box.Min;
            var allOfOne = Math.Abs(volume - Math.Min(sa.Volume, sb.Volume)) <= 1e-6 * Math.Max(1, volume);
            var inner = sa.Volume <= sb.Volume ? nameA : nameB;
            var outer = sa.Volume <= sb.Volume ? nameB : nameA;
            return new FitPair(a, b, FitKind.Overlap, "swarf.fit-overlap",
                               (allOfOne && distance.IsInnerSolution
                                   ? $"{Cap(inner)} is wholly inside {outer}: all of its {Volume(volume)} is shared"
                                   : $"{Cap(nameA)} and {nameB} overlap: {Volume(volume)} shared, in a box {Mm(size.X)} × {Mm(size.Y)} × {Mm(size.Z)} mm") +
                               ". As separate parts they can't both be where they are; printed together they would be one.")
            {
                Distance = 0, Volume = volume, Box = bounds, Lines = Edges(shared.Shape),
            };
        }

        // Touching: where faces lie on one another, their area; else they meet along an edge or at a point.
        var (area, contact, lines, whole) = Contact(sa, sb, mostBooleans, ref booleans, cancellationToken);
        return new FitPair(a, b, FitKind.Touching, "swarf.fit-touching",
                           (area > 1e-9 ? $"{Cap(nameA)} and {nameB} touch, face to face over {(whole ? "" : "at least ")}{AreaSaid(area)}, with nothing shared"
                            : whole ? $"{Cap(nameA)} and {nameB} touch, along an edge or at a point (no face lies on another), with nothing shared"
                            // The bound reached before the faces were looked at: where they touch isn't known, and isn't guessed.
                            : $"{Cap(nameA)} and {nameB} touch, with nothing shared (whether face to face wasn't looked at: the check's bound was reached)") +
                           $": printed together, they would fuse there. To print them together as separate parts, leave at least {Mm(gap)} mm between them.")
        {
            Distance = 0, Nearest = (pa, pb), Contact = area > 1e-9 ? area : null, Box = contact ?? new Bounds(pa, pa), Lines = lines,
        };
    }

    // The faces of two solids lying on one another (flat, facing each other, in one plane), the area they share, the box
    // round it and its edges; at most 32 pairs of faces, each an intersection counted against the bound.
    private static (double Area, Bounds? Box, IReadOnlyList<Vector3> Lines, bool Whole) Contact(Shape a, Shape b, int mostBooleans, ref int booleans, CancellationToken cancellationToken)
    {
        var (fa, fb) = (a.Faces().Where(f => f.IsPlanar is not null).ToList(), b.Faces().Where(f => f.IsPlanar is not null).ToList());
        var area = 0.0;
        Bounds? box = null;
        var lines = new List<Vector3>();
        var tried = 0;
        foreach (var f in fa)
        {
            var (nf, cf) = (f.NormalAt(), f.Center());
            var boxF = ((Shape)f).Bounds(optimal: false);
            foreach (var g in fb)
            {
                var ng = g.NormalAt();
                if (nf.X * ng.X + nf.Y * ng.Y + nf.Z * ng.Z > -1 + 1e-9)
                {
                    continue;
                }

                var cg = g.Center();
                if (Math.Abs(nf.X * (cg.X - cf.X) + nf.Y * (cg.Y - cf.Y) + nf.Z * (cg.Z - cf.Z)) > 1e-5)
                {
                    continue;
                }

                var boxG = ((Shape)g).Bounds(optimal: false);
                if (boxF.Min.X > boxG.Max.X || boxG.Min.X > boxF.Max.X || boxF.Min.Y > boxG.Max.Y || boxG.Min.Y > boxF.Max.Y || boxF.Min.Z > boxG.Max.Z || boxG.Min.Z > boxF.Max.Z)
                {
                    continue;
                }

                if (tried++ >= 32 || booleans >= mostBooleans)
                {
                    return (area, box, lines, false);
                }

                booleans++;
                if (BooleanOperations.Common([(Shape)f], [(Shape)g], null, null, cancellationToken).TryGetValue(out var on) && !on.Shape.IsEmpty)
                {
                    var faceArea = on.Shape.Faces().Sum(x => x.Area);
                    if (faceArea > 1e-9)
                    {
                        area += faceArea;
                        var bb = on.Shape.Bounds(optimal: true);
                        var next = new Bounds(F(bb.Min), F(bb.Max));
                        box = box is { } was ? new Bounds(Vector3.Min(was.Min, next.Min), Vector3.Max(was.Max, next.Max)) : next;
                        lines.AddRange(Edges(on.Shape));
                    }
                }
            }
        }

        return (area, box, lines, true);
    }

    // A thread of one and a thread of the other that go together: one inside, one outside, of one pitch and hand on one axis
    // line, their spans meeting, and the nearest point (on the first's body) within the first's thread: its size, and the
    // allowances between them on the diameter.
    private static (string Size, double Allowances)? Threaded(IReadOnlyList<ThreadMark> mine, IReadOnlyList<ThreadMark> theirs, Kerf.Geometry.Point3D at)
    {
        foreach (var m in mine)
        {
            foreach (var o in theirs)
            {
                var (p, q) = (m.Place, o.Place);
                var dot = Dot(p.Axis, q.Axis);
                if (p.Inside == q.Inside || m.LeftHanded != o.LeftHanded || Math.Abs(p.Pitch - q.Pitch) > 1e-6 || Math.Abs(dot) < 1 - 1e-9)
                {
                    continue;
                }

                // One line: the other's origin on this one's axis.
                var d = (q.Origin.X - p.Origin.X, q.Origin.Y - p.Origin.Y, q.Origin.Z - p.Origin.Z);
                var along = Dot(d, p.Axis);
                var off = (d.Item1 - along * p.Axis.X, d.Item2 - along * p.Axis.Y, d.Item3 - along * p.Axis.Z);
                if (Math.Sqrt(Dot(off, off)) > 1e-4)
                {
                    continue;
                }

                // The point within this thread: no farther from the axis than its major radius, along it within its span.
                var v = (at.X - p.Origin.X, at.Y - p.Origin.Y, at.Z - p.Origin.Z);
                var h = Dot(v, p.Axis);
                var r = Math.Sqrt(Math.Max(0, Dot(v, v) - h * h));
                var (inside, outside) = p.Inside ? (p, q) : (q, p);
                if (r <= Math.Max(p.Major, q.Major) + 1e-3 && r >= Math.Min(p.Minor, q.Minor) - 1e-3 && h >= Math.Min(p.From, p.To) - p.Pitch && h <= Math.Max(p.From, p.To) + p.Pitch)
                {
                    return (m.Size, 2 * (inside.Major - outside.Major));
                }
            }
        }

        return null;
    }

    // The size of a thread of one that goes with a thread of the other (one inside, one outside, of one pitch and hand on one
    // axis line), wherever the two meet; null where none does.
    private static string? Mating(IReadOnlyList<ThreadMark> mine, IReadOnlyList<ThreadMark> theirs)
    {
        foreach (var m in mine)
        {
            foreach (var o in theirs)
            {
                var (p, q) = (m.Place, o.Place);
                var d = (q.Origin.X - p.Origin.X, q.Origin.Y - p.Origin.Y, q.Origin.Z - p.Origin.Z);
                var along = Dot(d, p.Axis);
                var off = (d.Item1 - along * p.Axis.X, d.Item2 - along * p.Axis.Y, d.Item3 - along * p.Axis.Z);
                if (p.Inside != q.Inside && m.LeftHanded == o.LeftHanded && Math.Abs(p.Pitch - q.Pitch) <= 1e-6 && Math.Abs(Dot(p.Axis, q.Axis)) >= 1 - 1e-9 &&
                    Math.Sqrt(Dot(off, off)) <= 1e-4)
                {
                    return m.Size;
                }
            }
        }

        return null;
    }

    // The nut trap of a part another body sits in: the other's middle within the trap's pocket.
    private static string? Trapped(IReadOnlyList<(NutPlace Place, string Name)> traps, Shape other)
    {
        if (traps.Count == 0)
        {
            return null;
        }

        var box = other.Bounds(optimal: false);
        var c = new Kerf.Geometry.Point3D((box.Min.X + box.Max.X) / 2, (box.Min.Y + box.Max.Y) / 2, (box.Min.Z + box.Max.Z) / 2);
        foreach (var (place, name) in traps)
        {
            var v = (c.X - place.Origin.X, c.Y - place.Origin.Y, c.Z - place.Origin.Z);
            var h = Dot(v, place.Axis);
            var r = Math.Sqrt(Math.Max(0, Dot(v, v) - h * h));
            if (r <= place.Across / Math.Sqrt(3) && h >= Math.Min(place.Bottom, place.Top) - 1e-6 && h <= Math.Max(place.Bottom, place.Top) + 1e-6)
            {
                return name;
            }
        }

        return null;
    }

    // One pair where a body is a mesh: on triangles (a solid meshed for it), within the mesh's tolerance; overlap said
    // without a volume, since a mesh is no solid.
    private static FitPair OnMeshes(int a, int b, string nameA, string nameB, FitMesh ma, FitMesh mb, string mesh, double gap, CancellationToken cancellationToken)
    {
        var on = $" (on their meshes: {mesh} is an imported mesh, so this is measured on triangles, not exact surfaces)";
        var found = FitGeometry.Of(ma, mb, gap, MostMeshWork, cancellationToken);
        if (found is { Stopped: true })
        {
            return new FitPair(a, b, FitKind.Unchecked, "swarf.fit-unchecked",
                               $"{Cap(nameA)} and {nameB} weren't checked to the end: their meshes are fine enough near each other that the check stopped after " +
                               $"{MostMeshWork.ToString("N0", CultureInfo.InvariantCulture)} pairs of triangles{(found.Crossing ? ", by when they were found to overlap" : "")}.")
            {
                OnMeshes = true,
            };
        }

        if (found is { Crossing: true })
        {
            var box = found.Crossed is { } c ? new Bounds(F(c.Min), F(c.Max)) : (Bounds?)null;
            return new FitPair(a, b, FitKind.Overlap, "swarf.fit-overlap",
                               $"{Cap(nameA)} and {nameB} overlap: their surfaces cross{on}, so the volume shared isn't measured. As separate parts they can't both be where they are.")
            {
                Distance = 0, Box = box, OnMeshes = true,
            };
        }

        // Nothing crosses: one may still be wholly inside the other, told by whether a point of it is inside.
        foreach (var (inner, outer, innerName, outerName) in new[] { (ma, mb, nameA, nameB), (mb, ma, nameB, nameA) })
        {
            if (inner.Count > 0 && Within(inner.Min, inner.Max, outer.Min, outer.Max) && FitGeometry.Inside(outer, inner.Node(inner.T[0])) == true)
            {
                return new FitPair(a, b, FitKind.Overlap, "swarf.fit-overlap",
                                   $"{Cap(innerName)} is wholly inside {outerName}{on}: all of it, about {Volume(inner.Volume)} by its mesh, is shared.")
                {
                    Distance = 0, Box = new Bounds(F(inner.Min), F(inner.Max)), OnMeshes = true,
                };
            }
        }

        if (found is null)
        {
            return new FitPair(a, b, FitKind.Apart, "swarf.fit-gap", $"{Cap(nameA)} and {nameB} are more than {Mm(gap)} mm apart{on}.") { OnMeshes = true };
        }

        var near = (F(found.A), F(found.B));
        if (found.Distance <= Meeting)
        {
            // Meeting with no surfaces crossing strictly (faces lying in one plane, edges along faces) may still be an
            // overlap: two cubes side by side, half into each other, share their top and side planes. A point just inside
            // one, by a face of it the other comes near, lying inside the other says so.
            foreach (var (inner, outer, innerName, outerName) in new[] { (ma, mb, nameA, nameB), (mb, ma, nameB, nameA) })
            {
                if (FitGeometry.Shares(inner, outer, cancellationToken) is { } inside)
                {
                    return new FitPair(a, b, FitKind.Overlap, "swarf.fit-overlap",
                                       $"{Cap(innerName)} and {outerName} overlap: part of {innerName} lies inside {outerName}{on}, so the volume shared isn't measured. " +
                                       "As separate parts they can't both be where they are.")
                    {
                        Distance = 0, Box = new Bounds(F(inside), F(inside)), OnMeshes = true,
                    };
                }
            }

            return new FitPair(a, b, FitKind.Touching, "swarf.fit-touching",
                               $"{Cap(nameA)} and {nameB} touch, with nothing shared{on}: printed together, they would fuse there. To print them together as separate parts, leave at least {Mm(gap)} mm between them.")
            {
                Distance = 0, Nearest = near, Box = new Bounds(near.Item1, near.Item1), OnMeshes = true,
            };
        }

        return found.Distance < gap
            ? new FitPair(a, b, FitKind.TooClose, "swarf.fit-too-close",
                          $"{Cap(nameA)} and {nameB} are {Mm(found.Distance)} mm apart at the nearest{on}: closer than the {Mm(gap)} mm you want between parts, so printed together they may fuse there.")
            {
                Distance = found.Distance, Nearest = near, OnMeshes = true,
            }
            : new FitPair(a, b, FitKind.Apart, "swarf.fit-gap", $"{Cap(nameA)} and {nameB} are {Mm(found.Distance)} mm apart at the nearest{on}.") { Distance = found.Distance, Nearest = near, OnMeshes = true };
    }

    // A solid meshed to be checked against a mesh, at the print checks' fine tolerance.
    private static FitMesh MeshOf(Shape solid, CancellationToken cancellationToken)
    {
        var options = new MeshOptions { LinearDeflection = PrintGeometry.MeshTolerance, AngularDeflection = 15 * Math.PI / 180, Relative = false, Parallel = true, MaxTriangles = PrintGeometry.MaxTriangles };
        var meshed = SolidMesh.Of(solid, options, cancellationToken: cancellationToken);
        if (!meshed.TryGetValue(out var mesh))
        {
            throw new FitCheckException("Kerf couldn't mesh a solid to check it against a mesh.", "swarf.fit-not-meshed");
        }

        return FitMesh.Of(mesh.Positions, mesh.Triangles, closed: true);
    }

    private static bool Within(D3 min, D3 max, D3 outerMin, D3 outerMax) =>
        min.X >= outerMin.X && min.Y >= outerMin.Y && min.Z >= outerMin.Z && max.X <= outerMax.X && max.Y <= outerMax.Y && max.Z <= outerMax.Z;

    // A shape's edges as lines to draw, two points a line: each edge in up to twelve pieces, at most 400 edges.
    private static IReadOnlyList<Vector3> Edges(Shape shape)
    {
        var lines = new List<Vector3>();
        foreach (var e in shape.Edges().Take(400))
        {
            var pieces = e.GeomType == GeomType.Line ? 1 : 12;
            var last = V(e.PositionAt(0));
            for (var i = 1; i <= pieces; i++)
            {
                var next = V(e.PositionAt((double)i / pieces));
                lines.Add(last);
                lines.Add(next);
                last = next;
            }
        }

        return lines;
    }

    private static Kerf.Geometry.Point3D Along(ThreadPlace p, double h) => new(p.Origin.X + p.Axis.X * h, p.Origin.Y + p.Axis.Y * h, p.Origin.Z + p.Axis.Z * h);

    private static Kerf.Geometry.Point3D TrapMiddle(NutPlace p)
    {
        var h = (p.Top + p.Bottom) / 2;
        return new(p.Origin.X + p.Axis.X * h, p.Origin.Y + p.Axis.Y * h, p.Origin.Z + p.Axis.Z * h);
    }

    private static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    // The distance between two boxes: no point of one nearer the other than it.
    private static double BoxGap(Bounds a, Bounds b)
    {
        var gap = Vector3.Max(Vector3.Max(a.Min - b.Max, b.Min - a.Max), Vector3.Zero);
        return gap.Length();
    }

    private static Vector3 V(Kerf.Geometry.Point3D p) => new((float)p.X, (float)p.Y, (float)p.Z);

    private static Vector3 F(Kerf.Geometry.Point3D p) => V(p);

    private static Vector3 F(D3 p) => new((float)p.X, (float)p.Y, (float)p.Z);

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>A distance as Check fit says it: to three places under a millimetre (0.1, 0.05), two under ten, one above;
    /// a gap of a few thousandths keeps its figures, never rounded to nought.</summary>
    public static string Mm(double value)
    {
        var v = Math.Abs(value);
        return NumberValue.Format(Math.Round(value, v >= 10 ? 1 : v >= 1 ? 2 : v >= 0.01 ? 3 : 6));
    }

    /// <summary>A volume: "282.7 mm³", "0.004 mm³".</summary>
    public static string Volume(double value) => $"{NumberValue.Format(Math.Round(value, value >= 10 ? 1 : value >= 0.01 ? 3 : 6))} mm³";

    /// <summary>An area: "480 mm²".</summary>
    public static string AreaSaid(double value) => $"{NumberValue.Format(Math.Round(value, value >= 10 ? 1 : 3))} mm²";

    /// <summary>
    /// The report as the command line and the assistants say it: what was checked and against what least gap, each pair
    /// with its code and figures (a WARNING, or a NOTE), what wasn't checked and why, what the check doesn't cover, and the
    /// count.
    /// </summary>
    public static string Text(FitReport report, Func<NodeId, string> named)
    {
        var text = new System.Text.StringBuilder();
        var bodies = string.Join(", ", report.Bodies.Select((b, i) => $"{i + 1} {b.Name}{(b.Mesh ? " (a mesh)" : "")}"));
        text.AppendLine(CultureInfo.InvariantCulture, $"Check fit of {named(report.Node)}: {(report.Bodies.Count == 1 ? "1 body" : $"{report.Bodies.Count} bodies")} ({bodies}), " +
                                                      $"{(report.Looked == 1 ? "1 pair" : $"{report.Looked} pairs")}, against a least gap of {Mm(report.Gap)} mm{(report.GapChosen ? "" : " (Swarf's: none chosen)")}.");
        foreach (var p in report.Pairs)
        {
            var where = p.Nearest is { } n && p.Kind is not FitKind.Overlap
                ? $" Nearest at ({Mm(n.A.X)}, {Mm(n.A.Y)}, {Mm(n.A.Z)}) and ({Mm(n.B.X)}, {Mm(n.B.Y)}, {Mm(n.B.Z)})."
                : p.Box is { } box && p.Kind == FitKind.Overlap ? $" From ({Mm(box.Min.X)}, {Mm(box.Min.Y)}, {Mm(box.Min.Z)}) to ({Mm(box.Max.X)}, {Mm(box.Max.Y)}, {Mm(box.Max.Z)})." : "";
            text.AppendLine(CultureInfo.InvariantCulture, $"{(p.Note ? "NOTE" : "WARNING")} {p.Message}{where} ({p.Code})");
        }

        if (report.Clear > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Clear: {(report.Clear == 1 ? "1 other pair is" : $"{report.Clear} other pairs are")} farther apart than {Mm(report.Gap)} mm (by their boxes), so not measured exactly.");
        }

        foreach (var line in report.Unchecked)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"WARNING {line} (swarf.fit-unchecked)");
        }

        text.AppendLine(Measured + (report.Bodies.Any(b => b.Mesh) ? " A mesh is measured on its triangles, as said." : ""));
        text.AppendLine(NotCovered);
        text.Append(report.Finished ? $"Found: {report.Counted}." : "Not finished: what it didn't reach isn't known.");
        return text.ToString();
    }
}
