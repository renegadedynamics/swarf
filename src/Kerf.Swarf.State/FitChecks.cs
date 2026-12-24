using System.Globalization;
using System.Numerics;
using Kerf.Measurement;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Geometry;
using Checks = Kerf.Swarf.Core.Operations.Checks;
using Clashes = Kerf.Swarf.Core.Operations.Clashes;
using Volumes = Kerf.Swarf.Core.Operations.Volumes;
using Distances = Kerf.Swarf.Core.Operations.Distances;
using Intersections = Kerf.Swarf.Core.Operations.Intersections;
using Shape = Kerf.Topology.Shape;
using static Kerf.Swarf.Core.Operations.MeshMeeting;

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

    /// <summary>A gap within how closely Kerf proves a distance of the least gap wanted (or of touching): which side of it
    /// the pair is isn't known, so it is warned, never said as clear.</summary>
    Borderline,

    /// <summary>A bolt in a tapped hole of its size but out of step with it (moved along the axis by other than whole
    /// pitches): usually a placement slip, its flanks nearer than the allowances leave, which printed together may fuse.</summary>
    OutOfStep,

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
    /// <summary>Its box, in the model's coordinates (Kerf's box round the solid, or the mesh's); null where Kerf can't bound
    /// the solid (a damaged face, C32).</summary>
    public Bounds? Box { get; init; }
}

/// <summary>
/// What Check fit found of one pair of bodies (by their places in <see cref="FitReport.Bodies"/>): what it is, its code and
/// words, and where on the model: the two nearest points of a gap, the box of an overlap or a contact, and the overlap's
/// edges (lines, in pairs of points) to draw over the model.
/// </summary>
public sealed record FitPair(int A, int B, FitKind Kind, string Code, string Message)
{
    // Its words, their lengths carried (InWords).
    private readonly string _message = Message;

    public string Message { get => InWords.Plain(_message); init => _message = value; }

    /// <summary>The pair with its words in a document's unit.</summary>
    public FitPair In(NumberUnit unit) => this with { Message = InWords.In(_message, unit) };

    /// <summary>A note, said quietly (a thread's or a trap's own fit, a gap wide enough): nothing to do about it.</summary>
    public bool Note => Kind is FitKind.Fit or FitKind.Apart;

    /// <summary>The least distance between them, where measured (0 for touching and overlapping).</summary>
    public double? Distance { get; init; }

    /// <summary>The nearest points, on A and on B, where measured.</summary>
    public (Vector3 A, Vector3 B)? Nearest { get; init; }

    /// <summary>The least a thread's flanks are proved apart (Kerf's, or proved through the aligned pair where that is more),
    /// where it is a thread's fit; <see cref="Distance"/> is the figure of two real points, so the truth lies between.</summary>
    public double? Least { get; init; }

    /// <summary>The volume they share, where they overlap and it was measured (never on meshes).</summary>
    public double? Volume { get; init; }

    /// <summary>Whether <see cref="Volume"/> is confirmed (false only where Swarf's finer measure of it failed: Volumes).</summary>
    public bool VolumeConfirmed { get; init; } = true;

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
    /// <summary>The unit its words are in: millimetres, until it is shown (<see cref="In"/>).</summary>
    public NumberUnit Unit { get; private init; } = NumberUnit.Millimetre;

    /// <summary>The report with its words in a document's unit: what is checked and found is the same.</summary>
    public FitReport In(NumberUnit unit) => unit == Unit ? this : this with
    {
        Unit = unit, Pairs = [.. Pairs.Select(p => p.In(unit))], Unchecked = [.. Unchecked.Select(l => l.In(unit))], Grave = [.. Grave.Select(n => n.In(unit))],
        KerfWarned = [.. KerfWarned.Select(n => n.In(unit))], Taken = Taken?.In(unit),
    };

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

    /// <summary>What wasn't checked and why, said beside the pairs, each with its code: bodies hidden or left out
    /// (<c>swarf.fit-left-out</c>), pairs past the bound (<c>swarf.fit-limit</c>).</summary>
    public IReadOnlyList<FitLine> Unchecked { get; init; } = [];

    /// <summary>The warnings as serious as an error on what was checked, or carried to it from what it was made from (a
    /// check that met a bug in Kerf, <see cref="GraveWarnings"/>): said first, as nothing here makes up for them.</summary>
    public IReadOnlyList<Notice> Grave { get; init; } = [];

    /// <summary>Which node was taken, where it was the model's end and that isn't the graph's last node
    /// (<see cref="ModelTaken.Said"/>): said with the pairs, as an export says it with the file.</summary>
    public Notice? Taken { get; init; }

    /// <summary>What Kerf warned in the check that no distance or intersection carried (a box, a Boolean's clean, an
    /// overlap's volume), each once, counted, naming the bodies or pairs it arose in: said apart, as "Kerf warned in the
    /// check", never among what wasn't checked, and never under a summary that sounds sure.</summary>
    public IReadOnlyList<Notice> KerfWarned { get; init; } = [];

    /// <summary>The pairs not checked because the check reached its bound: said once, by count and the first few.</summary>
    public int Stopped { get; init; }

    /// <summary>The exact intersections and distances Kerf was asked for.</summary>
    public (int Booleans, int Distances) Work { get; init; }

    /// <summary>The warnings: overlaps, touching and too close, and pairs not checked.</summary>
    public IEnumerable<FitPair> Warnings => Pairs.Where(p => !p.Note);

    /// <summary>"Touching: lid and box. Nothing overlaps.": what is heard, and the panel's summary.</summary>
    public string Counted => InWords.In(Counting, Unit);

    private string Counting
    {
        get
        {
            // What was checked stands on an unchecked result (a check that met a bug in Kerf): said first, so no summary of
            // it sounds sure.
            var grave = Grave.Count == 0 ? "" : $"{(Grave.Count == 1 ? "1 warning" : $"{Grave.Count} warnings")} as serious as an error on what was checked; ";
            if (Bodies.Count < 2)
            {
                return grave + "one body, so nothing to check between";
            }

            var overlaps = Pairs.Count(p => p.Kind == FitKind.Overlap);
            var touching = Pairs.Count(p => p.Kind == FitKind.Touching);
            var close = Pairs.Count(p => p.Kind == FitKind.TooClose);
            var borderline = Pairs.Count(p => p.Kind == FitKind.Borderline);
            var notChecked = Pairs.Count(p => p.Kind == FitKind.Unchecked) + Stopped;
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
                parts.Add(close == 1 ? $"1 pair is closer than {FitChecks.Line(Gap)} mm" : $"{close} pairs are closer than {FitChecks.Line(Gap)} mm");
            }

            if (borderline > 0)
            {
                parts.Add(borderline == 1 ? "1 pair is too near the line to call" : $"{borderline} pairs are too near the line to call");
            }

            // A thread in its hole and a nut in its trap are said as what they are, so "nothing comes closer" is never said
            // of a pair a tenth apart.
            var threads = Pairs.Count(p => p.Code == "swarf.fit-thread");
            var nuts = Pairs.Count(p => p.Code == "swarf.fit-trap");
            var outOfStep = Pairs.Count(p => p.Kind == FitKind.OutOfStep);
            if (threads > 0)
            {
                parts.Add(threads == 1 ? "1 thread in its hole" : $"{threads} threads in their holes");
            }

            if (outOfStep > 0)
            {
                parts.Add(outOfStep == 1 ? "1 thread out of step with its hole" : $"{outOfStep} threads out of step with their holes");
            }

            if (nuts > 0)
            {
                parts.Add(nuts == 1 ? "1 nut in its trap" : $"{nuts} nuts in their traps");
            }

            if (notChecked > 0 || !Finished)
            {
                parts.Add(!Finished ? "not finished" : notChecked == 1 ? "1 pair not checked" : $"{notChecked} pairs not checked");
            }

            if (KerfWarned.Count > 0)
            {
                parts.Add($"Kerf warned in the check ({KerfWarned.Count})");
            }

            // Never "nothing overlaps" where a pair or a body wasn't checked: of the rest, only; nor where Kerf warned in
            // the check, which may bear on what it found.
            if (overlaps == 0)
            {
                parts.Add(notChecked > 0 || !Finished ? "no overlap among the rest"
                    : KerfWarned.Count > 0 ? "no overlap found, though Kerf warned"
                    : Grave.Count > 0 ? "no overlap found, though what was checked isn't itself checked"
                    : parts.Count == 0 ? $"nothing overlaps, touches or comes closer than {FitChecks.Line(Gap)} mm" : "nothing overlaps");
            }

            return grave + string.Join("; ", parts);
        }
    }
}

/// <summary>A line of what Check fit didn't check, with its code.</summary>
public sealed record FitLine(string Code, string Said)
{
    // Its words, their lengths carried (InWords).
    private readonly string _said = Said;

    public string Said { get => InWords.Plain(_said); init => _said = value; }

    /// <summary>The line with its words in a document's unit.</summary>
    public FitLine In(NumberUnit unit) => this with { Said = InWords.In(_said, unit) };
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
    public const long MostMeshWork = MostWork;

    /// <summary>A distance at most this, in millimetres, is nought: the bodies meet (touch or overlap).</summary>
    public const double Meeting = Checks.AtTheLine;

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
        // Under the check's cancellation, for everything Kerf does in it and every wait for a fine volume (Volumes.Of).
        using var cancelling = Kerf.Cancellation.Use(cancellationToken);
        // Everything Kerf does in the check is outside any node, so each step of it is taken (KerfWarnings.Taken): the items,
        // each item's bodies and boxes, each pair. What Kerf warns of in them that no distance or intersection carries (a
        // box, a Boolean's clean, an overlap's volume) is said apart, as Kerf warned in the check, naming the body or the
        // pair it arose in; what a distance or an intersection carried is said by the pair already.
        var heard = new List<(Kerf.Diagnostic, string?)>();
        T Take<T>(string? at, Func<T> work)
        {
            var taken = KerfWarnings.Taken(work);
            heard.AddRange(taken.Warnings.Select(w => (w, at)));
            return taken.Value;
        }

        var (id, what, items) = Take(null, () => ItemsOf(s, node));
        // The bodies hidden in the view, each known within its own item as the view's list knows it (Bodies.Of): two
        // identical copies in one place are two bodies, and hiding one leaves the other.
        var hidden = new HashSet<(string, int)>();
        var bodies = new List<Checked>();
        var missed = new List<FitLine>();
        var left = 0;
        var sketches = 0;
        var surfaces = new List<string>();
        // Whether every body was found and every pair looked at: Kerf's measures of a body, a print's or a box's, hear Cancel too.
        var finished = true;
        try
        {
            hidden = withHidden ? [] : Take(null, () => Exports.Hidden(s, ShapeFormat.ThreeMf, node).Select(b => (b.Item, b.Index)).ToHashSet());
            foreach (var item in items)
            {
                // Named as the view's list of bodies names them, so the words and the list agree.
                var label = item.Part?.Name ?? (item.Node is { } n && s.Graph.Find(n) is not null ? Telling.Name(s.Graph, n) : item.Id);
                // A part of an assembly's by the shape it places, with its threads and its nut traps where the part has them.
                var value = item.Part is { } part ? part.Placed.Shape : item.Node is { } of ? OffValue.Shown(s.ResultOf(of)) : null;
                var map = Take(label, () => BodyMap.Of(item.Shape));
                // A mesh by its shape, so one no node stands behind (a loop's list) is checked as one with a node is.
                if (MeshValue.Of(item.Shape) is { } mesh)
                {
                    if (hidden.Contains((item.Id, 0)))
                    {
                        left++;
                        continue;
                    }

                    // A 3MF's bodies each its own, named as its file names them; an STL is one.
                    var parts = mesh.Bodies.Count > 1 ? mesh.Bodies.Select(b => (Name: ShapeExport.BodyName(label, 0, 1, b.Name), b.Mesh, Closed: b.Health.OpenEdges == 0)).ToList()
                        : [(Name: label, mesh.Mesh, Closed: mesh.Health.OpenEdges == 0)];
                    foreach (var (name, triangles, closed) in parts)
                    {
                        var fit = FitMesh.Of(triangles.Positions, triangles.Corners, closed);
                        bodies.Add(new Checked(new FitBody(name, item.Id, item.Node, true) { Box = new Bounds(F(fit.Min), F(fit.Max)) }, (fit.Min, fit.Max), null, () => fit, [], []));
                    }

                    continue;
                }

                if (SurfaceValue.IsSurface(item.Shape))
                {
                    surfaces.Add(label);
                    continue;
                }

                if (item.Shape is not Part)
                {
                    sketches++;
                    continue;
                }

                var named = value is not null ? ShapeExport.FileNames(value, item.Part is null ? item.Shape : Shown.ShapeOf(value)!) : [];
                var threads = item.Part?.Placed.Threads ?? (value is PartValue p ? p.Threads : []);
                var traps = (item.Part?.Placed.NutTraps ?? (value is PartValue q ? q.NutTraps : [])).Select(t => (t, label)).ToList();
                for (var i = 0; i < map.Count; i++)
                {
                    if (hidden.Contains((item.Id, i)))
                    {
                        left++;
                        continue;
                    }

                    var solid = map.Solids[i];
                    // Kept in double precision: far from the origin a float's box loses the hundredths the least gap is about.
                    // Read through the box seam (C32). A body Kerf can't bound (a damaged face) reaches everywhere as far as its box
                    // says: no pair with it is cleared by boxes, each is measured, and every thread and trap of its part is taken
                    // for its own. A box Kerf measured from a fine mesh (from Kerf 0.10.0-offline.24) holds the body, so it clears
                    // pairs as a known one does; read within the taking, so its note is said with the check, naming the body.
                    var (known, box) = Take(label, () => (Boxes.Loose(solid).TryGet(out var read), read));
                    var (min, max) = known ? (new D3(box.Minimum.X, box.Minimum.Y, box.Minimum.Z), new D3(box.Maximum.X, box.Maximum.Y, box.Maximum.Z))
                        : (new D3(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity), new D3(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity));
                    var name = ShapeExport.BodyName(label, i, map.Count, named.Count == map.Count ? named[i] : null);
                    // A thread or a trap is this body's where its middle is in the body's box (a part of several solids).
                    bool Holds(Kerf.Geometry.Point3D at) => !known || at.X >= box.Minimum.X && at.X <= box.Maximum.X && at.Y >= box.Minimum.Y && at.Y <= box.Maximum.Y && at.Z >= box.Minimum.Z && at.Z <= box.Maximum.Z;
                    var own = threads.Where(t => Holds(Along(t.Place, (t.Place.From + t.Place.To) / 2))).ToList();
                    var trapped = traps.Where(t => Holds(TrapMiddle(t.t))).Select(t => (t.t, t.label)).ToList();
                    bodies.Add(new Checked(new FitBody(name, item.Id, item.Node, false) { Box = known ? new Bounds(F(box.Minimum), F(box.Maximum)) : null }, (min, max), solid, null, own, trapped));
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            finished = false;
        }

        if (bodies.Count == 0 && finished)
        {
            throw left > 0
                ? new ShapeExportException($"Every body of {ShapeExport.Lower(what)} is hidden in the view, so there's nothing to check.", "swarf.export-all-hidden") { Try = "Show a body (its eye in the list of bodies, or Show all) and check again." }
                : new ShapeExportException($"{what} is no solid, so there are no bodies to check.", "swarf.export-not-a-solid");
        }

        if (left > 0)
        {
            missed.Add(new FitLine("swarf.fit-left-out", $"{(left == 1 ? "1 body" : $"{left} bodies")} hidden in the view {(left == 1 ? "isn't" : "aren't")} checked: what is shown is what is checked, as it is what is exported."));
        }

        if (surfaces.Count > 0)
        {
            missed.Add(new FitLine("swarf.fit-left-out", $"{(surfaces.Count == 1 ? $"The surface {surfaces[0]} isn't" : $"The surfaces {string.Join(", ", surfaces)} aren't")} checked: a surface has no volume to overlap."));
        }

        if (sketches > 0)
        {
            missed.Add(new FitLine("swarf.fit-left-out", $"{(sketches == 1 ? "1 sketch" : $"{sketches} sketches")} {(sketches == 1 ? "isn't" : "aren't")} checked: a sketch has no volume to overlap."));
        }

        var report = new FitReport(id, what, gap, [.. bodies.Select(b => b.Body)], [])
        {
            Graph = s.Graph, Hidden = withHidden ? [] : s.View.HiddenBodies, GapChosen = gapChosen, Grave = GraveWarnings.On(s, id),
            Taken = Exports.Taken(s, ShapeFormat.ThreeMf, node),
        };

        // Which pairs: all, or those among the bodies asked for (one: it with every other).
        // One asked for and not found before a cancel isn't missing: nothing is looked at then.
        var asked = finished ? Asked(bodies.Select(b => b.Body).ToList(), only) : [];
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

        // The boxes first, grown by the least gap: a pair whose boxes don't meet so is farther apart than it, with no Kerf
        // call. In double precision, so the boxes never clear a pair that measuring wouldn't.
        var near = pairs.Where(p => BoxGap(bodies[p.A].Box, bodies[p.B].Box) <= gap + Meeting).ToList();
        var found = new List<FitPair>();
        var (booleans, distances) = (0, 0);
        var stopped = new List<(int A, int B)>();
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
                    var (mostB, b0, d0) = (mostBooleans, booleans, distances);
                    (pair, booleans, distances) = Take($"{Name(a)} and {Name(b)}", () =>
                    {
                        var (nb, nd) = (b0, d0);
                        var made = Exact(a, b, Name(a), Name(b), sa, sb, first.Threads, second.Threads, first.Traps, second.Traps, gap, mostB, ref nb, ref nd, missed, cancellationToken);
                        return (made, nb, nd);
                    });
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
                    found.Add(Take($"{Name(a)} and {Name(b)}", () =>
                        OnMeshes(a, b, Name(a), Name(b), first.Mesh?.Invoke() ?? MeshOf(first.Solid!.Value, Name(a), missed, cancellationToken),
                                 second.Mesh?.Invoke() ?? MeshOf(second.Solid!.Value, Name(b), missed, cancellationToken),
                                 first.Solid is null ? Name(a) : Name(b), gap, cancellationToken)));
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    finished = false;
                    break;
                }
            }
        }

        // Past the bound, one line: how many, and the first few by name (two hundred cubes in a row once gave 149 warnings).
        if (stopped.Count > 0)
        {
            var named = string.Join("; ", stopped.Take(8).Select(p => $"{Name(p.A)} and {Name(p.B)}")) + (stopped.Count > 8 ? $"; and {stopped.Count - 8} more" : "");
            missed.Add(new FitLine("swarf.fit-limit",
                                   $"{(stopped.Count == 1 ? "1 pair wasn't" : $"{stopped.Count} pairs weren't")} checked ({named}): the check stops after {mostBooleans} exact intersections or " +
                                   $"{mostDistances} distances, so it can't run for ever on a large model. Pick faces on the bodies to check (or name them to the command), so only their pairs are checked."));
        }

        // A selection the parts are made from that isn't checked (C14): said, so no fit reads as checked against it.
        if (Selectors.Unchecked(s, report.Node) is { } unsure)
        {
            missed.Add(new FitLine("swarf.fit-selection-unchecked", unsure));
        }

        progress?.Report(1);
        return report with
        {
            Pairs = [.. found.OrderBy(p => Rank(p.Kind)).ThenBy(p => p.A).ThenBy(p => p.B)],
            Clear = pairs.Count - near.Count, Looked = pairs.Count, Unchecked = missed, Finished = finished, Work = (booleans, distances), Stopped = stopped.Count,
            KerfWarned = KerfWarnings.Said(heard, "measure", "fit check"),
        };
    }

    // A body to check: what is said of it, its box in double precision, and the solid (or the mesh) with its threads and traps.
    private sealed record Checked(FitBody Body, (D3 Min, D3 Max) Box, Shape? Solid, Func<FitMesh>? Mesh, IReadOnlyList<ThreadMark> Threads,
                                  IReadOnlyList<(NutPlace Place, string Name)> Traps);

    // The order pairs are listed in: what to look at first.
    private static int Rank(FitKind kind) => kind switch
    {
        FitKind.Overlap => 0,
        FitKind.Unchecked => 1,
        FitKind.Touching => 2,
        FitKind.TooClose => 3,
        FitKind.Borderline => 4,
        FitKind.OutOfStep => 5,
        FitKind.Fit => 6,
        _ => 7,
    };

    // What Check fit needs of a node selected, said where it is refused (Exports.NodeFor).
    private const string Needs = "Check fit needs a solid or an imported mesh";

    // The node checked, how it is named, and its items: as an export takes them, or a mesh node's alone.
    private static (NodeId Id, string What, IReadOnlyList<ShownItem> Items) ItemsOf(AppState s, NodeId? node)
    {
        if (Exports.NodeFor(s, ShapeFormat.ThreeMf, node, Needs) is { } at && OffValue.Shown(s.ResultOf(at)) is MeshValue mesh)
        {
            return (at, ShapeExport.What(s.Graph, at, s.Results), [new ShownItem(at.Value, at, mesh.Shown)]);
        }

        var (id, what, _, items) = Exports.Items(s, ShapeFormat.ThreeMf, node, Needs);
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
            var within = bodies.Select((b, i) => (b, i)).Where(x => x.b.Mesh && x.b.Name.StartsWith(t + ", ", StringComparison.OrdinalIgnoreCase)).Select(x => x.i).ToList();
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

    /// <summary>
    /// How far under the least gap a gap must be to be warned, in millimetres, and how far under it the least Kerf proves
    /// may be for the pair still to be clear: <see cref="Checks.AtTheLine"/>, a millionth. A gap made exactly the least gap
    /// reads 0.19999999999999993 from Kerf (its arithmetic in doubles), proved to within 2e-7 (Kerf 0.10.0-offline.8, its
    /// decision 11305), which is the gap asked for, not closer: a millionth is far below anything a printer makes, and above
    /// both. A billionth, before, left every gap made exactly the least gap too near the line to call.
    /// </summary>
    public const double AtTheGap = Checks.AtTheLine;

    // One pair of solids, exactly: Kerf's distance first; where it is nought, Kerf's intersection says overlap or touch.
    private static FitPair Exact(int a, int b, string nameA, string nameB, Shape sa, Shape sb, IReadOnlyList<ThreadMark> threadsA, IReadOnlyList<ThreadMark> threadsB,
                                 IReadOnlyList<(NutPlace Place, string Name)> trapsA, IReadOnlyList<(NutPlace Place, string Name)> trapsB, double gap, int mostBooleans, ref int booleans,
                                 ref int distances, List<FitLine> missed, CancellationToken cancellationToken)
    {
        var taken = Measure(sa, sb, nameA, nameB, missed, cancellationToken);
        var measured = taken.Result;
        // Where Kerf's distance doesn't prove them apart, or failed, what they share says whether they overlap, as an assembly's clashes
        // have it (Clashes.OfSolids), so the two agree.
        var sharesNothing = false;
        if ((taken.Apart is not { } proved || proved.Found > Meeting && proved.Least <= Meeting) && booleans < mostBooleans)
        {
            booleans++;
            var asked = Intersect(sa, sb, nameA, nameB, "intersection", missed, cancellationToken);
            if (!asked.Doubtful && asked.Result.TryGetValue(out var both) && !both.Shape.IsEmpty && Overlapping(both.Shape, false) is { } overlapping)
            {
                return overlapping;
            }

            sharesNothing = !asked.Doubtful && asked.Result.IsSuccess;
        }

        if (taken.Apart is not { } apart || !measured.TryGetValue(out var distance))
        {
            return new FitPair(a, b, FitKind.Unchecked, "swarf.fit-unchecked",
                               $"{Cap(nameA)} and {nameB} couldn't be checked: Kerf couldn't measure the distance between them{Undecided(measured.Diagnostics)}, so whether they overlap isn't known.");
        }

        // Kerf's figure is how far apart two real points of them are, so a pair it puts within touching does touch (or
        // overlap); one further off is judged in Gap by the least Kerf proves it may be too (Kerf 0.10.0-offline.7).
        var d = apart.Found;
        var (onA, onB) = (distance.Solutions[0].PointOnA, distance.Solutions[0].PointOnB);
        var (pa, pb) = (V(onA), V(onB));
        if (d > Meeting)
        {
            // A thread's own fit: an inside thread of one and an outside thread of the other of one size, both nearest points
            // in the thread. Only the thread is judged by its allowance; the rest of the pair is measured against the least gap.
            if ((Fitting(threadsA, threadsB, holeIsA: true) ?? Fitting(threadsB, threadsA, holeIsA: false)) is { } thread && thread.Holds(onA) && thread.Holds(onB))
            {
                return ThreadFit(a, b, nameA, nameB, sa, sb, thread, apart, (pa, pb), onA, onB, gap, ref distances, missed, cancellationToken);
            }

            // A nut in its trap: the other body is the trap's nut by its size and form, and both nearest points are in the pocket.
            if (TrapOf(trapsA, sb, onA, onB) is { } holder)
            {
                return TrapFit(a, b, nameB, holder, apart, (pa, pb));
            }

            if (TrapOf(trapsB, sa, onA, onB) is { } other)
            {
                return TrapFit(a, b, nameA, other, apart, (pa, pb));
            }

            var near = Gap(a, b, nameA, nameB, apart, (pa, pb), gap, "");
            return sharesNothing ? near with { Message = near.Message.Replace("may even touch or overlap", "may even touch (they don't overlap)", StringComparison.Ordinal) } : near;
        }

        if (booleans >= mostBooleans)
        {
            return new FitPair(a, b, FitKind.Unchecked, "swarf.fit-limit", "");
        }

        booleans++;
        // Kerf's intersection through its entry point (Intersections.Common, as Distances.Between is for a distance): its
        // warnings said among what wasn't checked, for the pair, and one that leaves it in doubt decides nothing.
        var intersected = Intersect(sa, sb, nameA, nameB, "intersection", missed, cancellationToken);
        var common = intersected.Result;
        // Measured through an approximation, nought shows no two real points that close: without an intersection to stand
        // on, not even that they meet is known (Gap says so).
        if (apart.Approximated && (intersected.Doubtful || common.IsFailure))
        {
            return Gap(a, b, nameA, nameB, apart, (pa, pb), gap, "");
        }

        if (intersected.Doubtful && common.IsSuccess)
        {
            return new FitPair(a, b, FitKind.Unchecked, "swarf.fit-unchecked",
                               $"{Cap(nameA)} and {nameB} meet, but couldn't be checked further: Kerf intersected them only with a warning that leaves the intersection in " +
                               "doubt (said with what wasn't checked), so whether they overlap or only touch isn't known.")
            {
                Distance = 0, Nearest = (pa, pb),
            };
        }

        if (!common.TryGetValue(out var shared))
        {
            // A tapped part and its bolt whose intersection Kerf refused: said by the thread, never clear, never an overlap.
            // (Kerf 0.10.0 places a point in a thread's groove rightly, request 43, so a sound pair intersects; one it can't
            // place fails, and is said as such.)
            if ((Fitting(threadsA, threadsB, holeIsA: true) ?? Fitting(threadsB, threadsA, holeIsA: false)) is { } meeting)
            {
                return new FitPair(a, b, FitKind.Unchecked, "swarf.fit-thread-unchecked",
                                   $"{Cap(nameA)} and {nameB} meet, and their {meeting.Size} threads go together, but couldn't be checked further: Kerf couldn't intersect " +
                                   $"the threads{Undecided(common.Diagnostics)}, so whether they overlap or only touch isn't known. " +
                                   "Check that the threads are in step (a part moved along the thread's axis by other than whole pitches isn't).")
                {
                    Distance = 0, Nearest = (pa, pb),
                };
            }

            return new FitPair(a, b, FitKind.Unchecked, "swarf.fit-unchecked",
                               $"{Cap(nameA)} and {nameB} meet, but couldn't be checked further: Kerf couldn't intersect them{Undecided(common.Diagnostics)}, so whether they overlap or only touch isn't known.")
            {
                Distance = 0, Nearest = (pa, pb),
            };
        }

        if (!shared.Shape.IsEmpty && Overlapping(shared.Shape, distance.IsInside) is { } overlap)
        {
            return overlap;
        }

        var held = shared.Shape.IsEmpty ? new Volumes.Figure(0, true) : Volumes.OfShape(shared.Shape);
        var volume = held.Value;

        // Kerf's figure passed through an approximation it kept past its tolerance: nought by it shows no two real points
        // that close, so that they touch isn't known, and is said as the gap is (Gap), never as touching.
        if (apart.Approximated)
        {
            return Gap(a, b, nameA, nameB, apart, (pa, pb), gap, "");
        }

        // Touching: where faces lie on one another, their area; else they meet along an edge or at a point. What Kerf's
        // intersection shares under the overlap's least is said with its figure, never as nothing: from Kerf
        // 0.10.0-offline.8 (its decision 11302) shapes overlapping by under 0.001 read nought apart, so they come here.
        // Marked as every figure of it is, where Kerf couldn't confirm it (Volumes.Figure.Said).
        var none = volume > 0 ? $"sharing only {held.Said(Volume(volume))}, too little to count as an overlap" : "with nothing shared";
        var (area, contact, lines, whole, refused, doubtful) = Contact(sa, sb, nameA, nameB, missed, mostBooleans, ref booleans, cancellationToken);
        return new FitPair(a, b, FitKind.Touching, "swarf.fit-touching",
                           (area > 1e-9 ? $"{Cap(nameA)} and {nameB} touch, face to face over {(whole ? "" : "at least ")}{AreaSaid(area)}, {none}"
                            : whole ? $"{Cap(nameA)} and {nameB} touch, along an edge or at a point (no face lies on another), {none}"
                            // Faces Kerf couldn't intersect: whether they lie on each other isn't known, and isn't guessed.
                            : refused ? $"{Cap(nameA)} and {nameB} touch, {none} (whether face to face isn't known: Kerf couldn't intersect some of their faces lying in one plane)"
                            // Faces Kerf intersected only with a warning that leaves it in doubt: not taken as not lying on each other.
                            : doubtful ? $"{Cap(nameA)} and {nameB} touch, {none} (whether face to face isn't known: Kerf intersected some of their faces lying in one plane " +
                                         "only with a warning that leaves it in doubt, said with what wasn't checked)"
                            // The bound reached before the faces were looked at: where they touch isn't known, and isn't guessed.
                            : $"{Cap(nameA)} and {nameB} touch, {none} (whether face to face wasn't looked at: the check's bound was reached)") +
                           $": printed together, they would fuse there. To print them together as separate parts, leave at least {Line(gap)} mm between them.")
        {
            Distance = 0, Nearest = (pa, pb), Contact = area > 1e-9 ? area : null, Box = contact ?? new Bounds(pa, pa), Lines = lines,
        };

        // The volumes as Swarf shows every volume (Volumes), so the shared part and the two compared are measured alike, finer
        // where Kerf's usual measure can be quietly off.
        FitPair? Overlapping(Shape common, bool whole)
        {
            var held = Volumes.OfShape(common);
            var volume = held.Value;
            double va = Volumes.OfShape(sa).Value, vb = Volumes.OfShape(sb).Value;
            if (double.IsNaN(volume))
            {
                return new FitPair(a, b, FitKind.Unchecked, "swarf.fit-unchecked",
                                   $"{Cap(nameA)} and {nameB} meet, but Kerf couldn't measure the volume they share, so whether they overlap or only touch isn't known.") { Distance = 0 };
            }

            if (!Clashes.Counts(volume, va, vb))
            {
                return null;
            }

            // The shared part's box, said and drawn where it is known (C32); where Kerf can't bound it, the overlap is said
            // without it.
            var sharedKnown = Boxes.Of(common).TryGet(out var box);
            Bounds? bounds = sharedKnown ? new Bounds(F(box.Minimum), F(box.Maximum)) : null;
            var size = sharedKnown ? box.Maximum - box.Minimum : default;
            var allOfOne = Math.Abs(volume - Math.Min(va, vb)) <= 1e-6 * Math.Max(1, volume);
            var inner = va <= vb ? nameA : nameB;
            var outer = va <= vb ? nameB : nameA;
            return new FitPair(a, b, FitKind.Overlap, "swarf.fit-overlap",
                               (allOfOne && whole
                                   ? $"{Cap(inner)} is wholly inside {outer}: all of its {held.Said(Volume(volume))} is shared"
                                   : $"{Cap(nameA)} and {nameB} overlap: {held.Said(Volume(volume))} shared, " + (sharedKnown ? $"in a box {Mm(size.X)} × {Mm(size.Y)} × {Mm(size.Z)} mm" : "in a box Kerf can't give (a damaged face)")) +
                               ". As separate parts they can't both be where they are; printed together they would be one.")
            {
                Distance = 0, Volume = volume, VolumeConfirmed = held.Confirmed, Box = bounds, Lines = Edges(common),
            };
        }
    }

    // Kerf's distance between two of the pair's shapes (Distances.Between, the one way Swarf takes one): its other warnings
    // (an approximation Kerf kept past its tolerance, which also leaves the distance unproved) said among what wasn't
    // checked, for the pair, each once.
    private static Distances.Taken Measure(Shape a, Shape b, string nameA, string nameB, List<FitLine> missed, CancellationToken cancellationToken)
    {
        var taken = Distances.Between(a, b, new DistanceOptions { Parallel = true }, cancellationToken);
        foreach (var n in taken.Said)
        {
            Note(missed, n.Code, $"{Cap(nameA)} and {nameB}: {n.Carrying.Message}");
        }

        return taken;
    }

    // Kerf's intersection of two of the pair's shapes (Intersections.Common, the one way Swarf takes one outside a node): its
    // warnings said among what wasn't checked, for the pair, each once.
    private static Intersections.Taken Intersect(Shape a, Shape b, string nameA, string nameB, string noun, List<FitLine> missed, CancellationToken cancellationToken)
    {
        var taken = Intersections.Common(a, b, noun, cancellationToken);
        foreach (var n in taken.Said)
        {
            Note(missed, n.Code, $"{Cap(nameA)} and {nameB}: {n.Carrying.Message}");
        }

        return taken;
    }

    // A line of what wasn't checked, once however often it is met.
    private static void Note(List<FitLine> missed, string code, string said)
    {
        lock (missed)
        {
            if (!missed.Any(m => m.Said == InWords.Plain(said)))
            {
                missed.Add(new FitLine(code, said));
            }
        }
    }

    /// <summary>The code of a pair whose distance Kerf couldn't prove either side of the least gap, or of touching.</summary>
    public const string Unproven = "swarf.fit-unproven";

    // A gap measured, judged by both Kerf's figure and the least it proves the pair may be (Kerf 0.10.0-offline.7): closer
    // than the least gap (by more than AtTheGap) where the figure is, as two real points are that close; clear where even
    // the least is not. Between, the pair is too near the line to call: borderline where Kerf proved the figure to within
    // its allowance, not checked where it couldn't prove it at all; never said as clear.
    private static FitPair Gap(int a, int b, string nameA, string nameB, Checks.Apart apart, (Vector3, Vector3) near, double gap, string where)
    {
        var (d, least) = (apart.Found, apart.Least);
        var line = gap - AtTheGap;
        // Which line it is too near: touching where the figure is already under the gap, or the least gap is nought.
        var what = d < line || gap <= Meeting ? "whether they touch" : $"whether they are closer than the {Line(gap)} mm you want between parts";
        if (apart.Approximated)
        {
            // Kerf's figure passed through an approximation it kept past its tolerance: it is of shapes Kerf moved, so it
            // shows no two real points that close or that far, and nothing is proved either way (said with its warning).
            return new FitPair(a, b, FitKind.Unchecked, Unproven,
                               $"{Cap(nameA)} and {nameB} couldn't be checked{where}: Kerf found them about {Checks.Fine(d)} mm apart, but measured them through an " +
                               $"approximation it kept past its tolerance, so it proved nothing of how near they come: they may even touch or overlap, so {what} isn't known.")
            {
                Distance = d, Nearest = near,
            };
        }

        if (d < line && least > Meeting)
        {
            return new FitPair(a, b, FitKind.TooClose, "swarf.fit-too-close",
                               (apart.Proved
                                   ? $"{Cap(nameA)} and {nameB} are {Closer(d, gap)} mm apart at the nearest{where}: "
                                   : $"{Cap(nameA)} and {nameB} are at most {AtMost(d)} mm apart at the nearest{where}, and may be as little as {AtLeast(least)} mm apart " +
                                     "(Kerf couldn't prove there is no nearer place): ") +
                               $"closer than the {Line(gap)} mm you want between parts, so printed together they may fuse there.")
            {
                Distance = d, Nearest = near,
            };
        }

        // Clear only where the least Kerf proves is at the line and over nought: at a least gap of nought, a least of nought
        // (an unproved distance whose lower is nought) is a pair that may touch, never a clear one.
        if (least >= line && least > Meeting)
        {
            return new FitPair(a, b, FitKind.Apart, "swarf.fit-gap",
                               $"{Cap(nameA)} and {nameB} are {Mm(d)} mm apart at the nearest{where}" +
                               $"{(apart.Proved ? "" : $" (Kerf couldn't prove there is no nearer place, but proved they are at least {AtLeast(least)} mm apart)")}.")
            {
                Distance = d, Nearest = near,
            };
        }

        if (apart.Proved)
        {
            return new FitPair(a, b, FitKind.Borderline, "swarf.fit-borderline",
                               $"{Cap(nameA)} and {nameB} are {InWords.RoundedUp(Mm(d))} mm apart at the nearest{where}, and Kerf proves a distance to within {AtMost(apart.Allowance)} mm, so {what} is too near to call: " +
                               $"they may be as little as {Under(least, d < line ? d : gap)} mm apart. Move them apart a little ({InWords.Fixed("0.01 mm")} will do) to be sure of the gap.")
            {
                Distance = d, Nearest = near,
            };
        }

        return new FitPair(a, b, FitKind.Unchecked, Unproven,
                           $"{Cap(nameA)} and {nameB} couldn't be checked to the end{where}: Kerf found them {Checks.Fine(d)} mm apart, but couldn't prove there is no nearer place, and " +
                           $"{(least <= Meeting ? "they may even touch or overlap" : $"they may be as little as {AtLeast(least)} mm apart")}, so {what} isn't known{(d < line ? $"; either way they are closer than the {Line(gap)} mm you want between parts" : "")}.")
        {
            Distance = d, Nearest = near,
        };
    }

    // A thread in its tapped hole: the thread is the allowance's fit; the rest of the two (a bolt's head over the plate, say)
    // is measured on its own, the faces wholly within the thread left out, and warned against the least gap as any pair.
    private static FitPair ThreadFit(int a, int b, string nameA, string nameB, Shape sa, Shape sb, ThreadPair thread, Checks.Apart apart, (Vector3, Vector3) near,
                                     Kerf.Geometry.Point3D onA, Kerf.Geometry.Point3D onB, double gap, ref int distances, List<FitLine> missed, CancellationToken cancellationToken)
    {
        // A face is the thread's where every point of it found lies within the thread's region: no farther from the axis than
        // the larger major radius, along it within the threads' span and a pitch beyond. Those faces are judged as the
        // threads' fit; every other face of the one is measured against every other face of the other. What isn't measured
        // is the distance from a thread's face to the other part's other faces: a place of those farther than the margin
        // from the thread's region is at least the margin from every thread face, so it can hide nothing under the least gap.
        var margin = Math.Max(thread.Pitch, gap) + 1e-3;
        var withinA = sa.Faces().Where(thread.Within).Select(f => (Shape)f).ToList();
        var withinB = sb.Faces().Where(thread.Within).Select(f => (Shape)f).ToList();
        var restA = sa.Faces().Where(f => !thread.Within(f)).Select(f => (Shape)f).ToList();
        var restB = sb.Faces().Where(f => !thread.Within(f)).Select(f => (Shape)f).ToList();

        // The flanks' own figure: the pair's nearest where both its points are on the threads' faces; else measured between
        // those faces alone (a shank nearer the hole's crests than the flanks are to each other).
        var d = apart.Found;
        Checks.Apart? flanks = null;
        // The shapes the flanks' figure is of, hole's first, so a proof of it through the aligned pair is of the same
        // shapes: the two bodies where it is the pair's own figure, the threads' faces where it was measured between them.
        var (holeShape, boltShape) = thread.HoleIsA ? (sa, sb) : (sb, sa);
        if (withinA.Count > 0 && withinB.Count > 0)
        {
            var (ta, tb) = ((Shape)Kerf.Topology.Compound.Create(withinA), (Shape)Kerf.Topology.Compound.Create(withinB));
            // On the flanks only where Kerf proves both points are; else (or where it can't prove it) measured between
            // the flanks alone, which is exact.
            // Whether Kerf proves a point is on a shape (within touching), through Distances.Between so its warnings are
            // said: where it can't prove it, or couldn't measure, not on it.
            bool OnIt(Shape shape, Kerf.Geometry.Point3D point) =>
                Measure(shape, Kerf.Construction.ShapeFactory.VertexAt(point), nameA, nameB, missed, cancellationToken).Apart is { } on && on.Within(Meeting, () => false);

            if (OnIt(ta, onA) && OnIt(tb, onB))
            {
                flanks = apart;
            }
            else
            {
                distances++;
                flanks = Measure(ta, tb, nameA, nameB, missed, cancellationToken).Apart;
                if (flanks is not null)
                {
                    (holeShape, boltShape) = thread.HoleIsA ? (ta, tb) : (tb, ta);
                }
            }
        }

        // Where the flanks couldn't be measured alone, the pair's own distance stands for them: its nearest points are on
        // the thread.
        flanks ??= apart;

        // A pair a hair off one axis, which Kerf could only search, is proved through the aligned pair: Kerf proves the bolt
        // moved onto the hole's axis, and the least of the pair as it is is no less than that less how far the move takes
        // any point of the bolt that matters (Through), on the shapes the figure is of. Where that can't be proved, the
        // pair is said as Kerf searched it, with why. It costs one more of Kerf's distances, proved in closed form, and
        // only for a pair off the axis.
        Aligned? through = null;
        if (flanks is { Proved: false, Approximated: false } searchedOnly && (thread.Aside > 0 || thread.Aslant > 0))
        {
            distances++;
            through = Judged(Through(thread, holeShape, boltShape, cancellationToken), searchedOnly);
        }

        var judgedFlanks = Flanks(a, b, nameA, nameB, thread, flanks.Value, through, gap, near);
        if (judgedFlanks.Warned is { } warned)
        {
            return warned;
        }

        var (fit, kind, code, proved) = (judgedFlanks.Fit, judgedFlanks.Kind, judgedFlanks.Code, judgedFlanks.Least);
        var f = flanks.Value;
        var said = $"Not measured: from the faces lying wholly within the thread (within {Mm(thread.Major)} mm of its axis, along it and a pitch beyond) to the other part's " +
                   $"other faces, which can hide a place nearer than the least gap only within {Mm(margin)} mm of the thread.";
        if (restA.Count == 0 || restB.Count == 0)
        {
            return new FitPair(a, b, kind, code, $"{Cap(nameA)} and {nameB}: {fit}. Nothing else of {(restA.Count == 0 ? nameA : nameB)} but its thread comes near. {said}")
            {
                Distance = f.Found, Nearest = near, Least = proved,
            };
        }

        distances++;
        var restTaken = Measure(Kerf.Topology.Compound.Create(restA), Kerf.Topology.Compound.Create(restB), nameA, nameB, missed, cancellationToken);
        var rest = restTaken.Result;
        if (restTaken.Apart is not { } outside || !rest.TryGetValue(out var other))
        {
            return new FitPair(a, b, FitKind.Unchecked, "swarf.fit-rest-unchecked",
                               $"{Cap(nameA)} and {nameB}: {fit}; but the rest of them couldn't be checked: Kerf couldn't measure the distance between their faces outside the thread.")
            {
                Distance = d, Nearest = near,
            };
        }

        // The rest is judged as any pair is: only where it is proved clear is the pair the thread's fit alone.
        var restNear = (V(other.Solutions[0].PointOnA), V(other.Solutions[0].PointOnB));
        var judged = Gap(a, b, nameA, nameB, outside, restNear, gap, $" outside their threads (though {fit})");
        if (judged.Kind != FitKind.Apart)
        {
            return judged;
        }

        return new FitPair(a, b, kind, code,
                           $"{Cap(nameA)} and {nameB}: {fit}. Outside the thread they are {Mm(outside.Found)} mm apart at the nearest{(outside.Proved ? "" : $" (at least {AtLeast(outside.Least)} mm, as Kerf proves it)")}. {said}")
        {
            Distance = f.Found, Nearest = near, Least = proved,
        };
    }

    /// <summary>How a thread pair's flanks are said, from their figure and what the aligned pair proved of it: a warning
    /// (<c>Warned</c>) where they may touch, where the least proved doesn't meet the least gap that applies, or where the
    /// proof through the aligned pair contradicted Kerf's figure; else the fit's words, its kind and code, and the least
    /// proved. Pure, so every way it falls back is tested.</summary>
    internal sealed record FlanksSaid(FitPair? Warned, string Fit, FitKind Kind, string Code, double? Least);

    /// <summary>Kerf's figure rounded up and a claim over it cut down, each to as many places (7 at least) as it takes for
    /// the claim to read as the larger, so a contradiction never reads backwards; past 17 places, each as it is ("R").</summary>
    internal static (string Found, string Claimed) Ordered(double found, double claimed)
    {
        for (var places = 7; places <= 17; places++)
        {
            var (f, c) = (Checks.Rounded(found, places, up: true), Checks.Rounded(claimed, places, up: false));
            if (c > f)
            {
                var format = "0." + new string('#', places);
                return (InWords.Figure(found, f.ToString(format, CultureInfo.InvariantCulture), places, up: true), InWords.Figure(claimed, c.ToString(format, CultureInfo.InvariantCulture), places, up: false));
            }
        }

        return (InWords.Figure(found, found.ToString("R", CultureInfo.InvariantCulture)), InWords.Figure(claimed, claimed.ToString("R", CultureInfo.InvariantCulture)));
    }

    internal static FlanksSaid Flanks(int a, int b, string nameA, string nameB, ThreadPair thread, Checks.Apart flanks, Aligned? through, double gap, (Vector3, Vector3) near)
    {
        var proved = through?.Least;
        // Why the aligned pair didn't prove it, where it was tried, said after the cause.
        var unaligned = through is { Least: null, Why: { } why } ? $" ({why})" : "";
        var together = $"their {thread.Size} threads go together{(thread.InStep ? ", in step" : " but aren't in step (one is moved along the axis by other than whole pitches)")}";
        FlanksSaid Warn(string said, double? least = null) => new(new FitPair(a, b, FitKind.Unchecked, Unproven, said) { Distance = flanks.Found, Nearest = near, Least = least }, "", FitKind.Unchecked, Unproven, least);

        // A proof shown wrong: the least proved through the aligned pair is over Kerf's figure, two real points' distance.
        // One of the two is wrong, Kerf's or Swarf's, so neither is used and the pair is warned, whatever its least gap.
        if (through is { Contradicted: true } shown)
        {
            var (found, claimed) = Ordered(flanks.Found, shown.Claimed);
            return Warn($"{Cap(nameA)} and {nameB}: {together}, but couldn't be checked to the end: Kerf found two points of their flanks " +
                        $"{found} mm apart, but the proof through the aligned pair said they are at least " +
                        $"{claimed} mm apart, more than that, so a proof is wrong (Kerf's or Swarf's) and isn't used: " +
                        $"how near the threads come isn't known. {NotOneScrew(thread)}.");
        }

        // Flanks Kerf can't prove apart at all may touch: warned, never a note.
        if (flanks is { Proved: false } loose && loose.Least <= Meeting && proved is null)
        {
            // Kerf proves a thread's distance where both threads' faces are ruled helicoids of one screw (Kerf 0.10.0-offline.9,
            // its decision 11401: a bolt in its hole, M3 to M12, coarse and fine, in step or not, either hand, to 2e-7, and to
            // about 5e-6 with a chamfered tip), so a pair it can't prove apart at all isn't one screw to Kerf: said with
            // the cause, and still a warning, as Kerf hasn't shown they don't touch.
            return Warn(loose.Approximated
                ? $"{Cap(nameA)} and {nameB}: their {thread.Size} threads go together{(thread.InStep ? ", in step" : " but aren't in step")}, but couldn't be checked to the end: " +
                  $"Kerf found their flanks about {Checks.Fine(loose.Found)} mm apart through an approximation it kept past its tolerance, so it proved nothing of how near " +
                  "they come, and whether the threads touch isn't known."
                : $"{Cap(nameA)} and {nameB}: {together}, " +
                  $"but couldn't be checked to the end: Kerf found their flanks {Checks.Fine(loose.Found)} mm apart and couldn't prove there is no nearer place, " +
                  $"so whether the threads touch isn't known. {NotOneScrew(thread)}{unaligned}.");
        }

        // A pair in step that Kerf only searched is the threads' fit, a quiet note, only where the least proved meets the
        // least gap that applies to the fit: the maker's least gap where the flanks' figure is at or over it (the maker wants
        // them that far apart, and only a proof may say they are), touching where the figure is under it (a thread's fit is
        // under the least gap by its allowances, by design, and the case above warns of touching). Otherwise "they go
        // together" would rest on Swarf's argument that the pair lies within its tolerances of one screw, not on a proof.
        // The least proved is Kerf's, or the aligned pair's where that is higher.
        if (thread.InStep && flanks is { Proved: false } searched && searched.Found >= gap - AtTheGap && (proved ?? searched.Least) < gap - AtTheGap)
        {
            return Warn(
                $"{Cap(nameA)} and {nameB}: their {thread.Size} threads go together, in step, at most {AtMost(searched.Found)} mm apart on their flanks at the nearest, " +
                (proved is { } p
                    ? $"but couldn't be checked to the end: they are proved only at least {AtLeast(p)} mm apart, through the aligned pair ({ThroughWords(thread, through!.Value)}), " +
                      $"under the {Line(gap)} mm you want between parts, so whether they are closer than that isn't known."
                    : $"but couldn't be checked to the end: Kerf proves them only at least {AtLeast(searched.Least)} mm apart, under the {Line(gap)} mm you want between parts, " +
                      $"and couldn't prove there is no nearer place, so whether they are closer than that isn't known. {NotOneScrew(thread)}{unaligned}."),
                proved ?? searched.Least);
        }

        // The flanks' figure is Kerf's, proved: from offline.9 even where its least was reached all along a helix. It is said
        // to four places (Checks.Fine), never rounded to the 0.1 the allowances give by hand: that figure, δz/√(1 + tan² 30° +
        // (P/2πr)²), takes the flanks for planes at one radius and is first order, and Kerf's exact least lies within
        // about 5e-6 of it (M5 in step 0.0998678 against the hand's 0.099865, its decision 11401). A least Kerf proves
        // only to a search's share (a pair it couldn't take as one screw) is said beside the figure where it shows; a least
        // proved through the aligned pair is said as such.
        // A bound is said rounded its own way (AtMost up, AtLeast down), so "at most" is never under the figure and "at least"
        // never over what Kerf proved; a proved figure is said to its nearest, and its least only where that reads otherwise
        // (0.0998717 proved to 2e-7 is "0.0999 mm apart", with no "at least 0.0998" beside it).
        var f = flanks;
        var shown2 = Checks.Fine(f.Found);
        var figure = f.Proved ? $"{shown2} mm apart" : $"at most {AtMost(f.Found)} mm apart";
        var least = f.Proved
            ? InWords.Plain(Checks.Fine(f.Least)) == InWords.Plain(shown2) ? "" : $" (Kerf proves at least {AtLeast(f.Least)} mm)"
            : proved is { } atLeast
                ? $" and at least {AtLeast(atLeast)} mm, proved through the aligned pair ({ThroughWords(thread, through!.Value)})"
                : $" (Kerf proves at least {AtLeast(f.Least)} mm, but couldn't prove there is no nearer place: {NotOneScrew(thread)}{unaligned})";
        var fit = thread.InStep
            ? $"their {thread.Size} threads go together, {figure} on their flanks at the nearest{least}: the fit their allowances leave " +
              $"({Mm(thread.Allowances)} mm on the diameter between them)"
            : $"their {thread.Size} threads go together but aren't in step (one is moved along the axis by other than whole pitches), {figure} on their flanks at the nearest" +
              $"{least}: nearer than the fit their allowances leave ({Mm(thread.Allowances)} mm on the diameter between them)";
        // Out of step, a bolt is usually placed by a slip, and its flanks are nearer than the allowances leave: a warning,
        // not a quiet note, though Kerf proves them apart (decided by the directing session, 27 November 2026; the owner
        // may reverse it).
        var (kind, code) = thread.InStep ? (FitKind.Fit, "swarf.fit-thread") : (FitKind.OutOfStep, "swarf.fit-thread-out-of-step");
        return new FlanksSaid(null, fit, kind, code, proved ?? f.Least);
    }

    // A nut Kerf can't prove clear of its pocket may touch it: warned, never a note; otherwise the trap's fit, as its
    // Allowance makes it.
    private static FitPair TrapFit(int a, int b, string nut, string holder, Checks.Apart apart, (Vector3, Vector3) near) =>
        apart is { Proved: false, Least: <= Meeting }
            ? new(a, b, FitKind.Unchecked, Unproven,
                  $"{Cap(nut)} sits in the nut trap of {holder}, but couldn't be checked to the end: Kerf found it {(apart.Approximated ? "about " : "")}{Checks.Fine(apart.Found)} mm from its pocket and couldn't prove " +
                  $"there is no nearer place{(apart.Approximated ? " (it measured through an approximation it kept past its tolerance)" : "")}, so whether it touches the pocket isn't known.")
            {
                Distance = apart.Found, Nearest = near,
            }
            // The nut's place in its pocket isn't checked to the trap's allowance (only that it is the trap's nut, near its
            // axis), so a figure Kerf couldn't prove is said with the least it does prove, never "by construction".
            : new(a, b, FitKind.Fit, "swarf.fit-trap",
                  $"{Cap(nut)} sits in the nut trap of {holder}, {(apart.Proved ? Mm(apart.Found) : $"at most {AtMost(apart.Found)}")} mm from its pocket at the nearest" +
                  $"{(apart.Proved ? "" : $" (Kerf proves at least {AtLeast(apart.Least)} mm)")}: the fit the trap's Allowance leaves.")
            {
                Distance = apart.Found, Nearest = near,
            };

    // Why Kerf didn't prove a thread pair's distance, as far as Swarf can tell it: Kerf proves it only where both threads turn
    // about one axis with one pitch (its decision 11401), and Swarf takes threads as going together a little short of that
    // (axes within 1e-4 mm of each other and 4.5e-5 rad of one line, pitches within 1e-6 mm). Where Swarf sees no such
    // difference, the cause is Kerf's, and said as such, not guessed.
    private static string NotOneScrew(ThreadPair thread) => Off(thread) is { } off
        ? $"Kerf proves a thread's distance only where both turn about one axis with one pitch, and {off}, so it could only search them"
        : "Kerf proves a thread's distance where it finds both threads' faces are the helical faces of one screw, and it didn't find these so, so it could only search them";

    // How far a thread pair is from one screw, in words ("their axes are 0.00005 mm apart"); null where Swarf sees nothing.
    private static string? Off(ThreadPair thread)
    {
        var axes = new List<string>();
        if (thread.Aside > 1e-9)
        {
            axes.Add($"{Checks.Fine(thread.Aside)} mm apart");
        }

        if (thread.Aslant > 1e-12)
        {
            axes.Add($"{Checks.Fine(thread.Aslant * 180 / Math.PI)}° out of line");
        }

        var off = new List<string>();
        if (axes.Count > 0)
        {
            off.Add($"their axes are {string.Join(" and ", axes)}");
        }

        if (thread.PitchApart > 1e-12)
        {
            off.Add($"their pitches differ by {Checks.Fine(thread.PitchApart)} mm");
        }

        return off.Count > 0 ? string.Join(" and ", off) : null;
    }

    /// <summary>
    /// A thread pair's least proved through the aligned pair, or why it couldn't be: <c>Moved</c> is the least Kerf proves
    /// of the pair with the bolt moved onto the hole's axis, <c>Travel</c> the most the move takes any point of the bolt that
    /// matters, and <c>Least</c> the first less the second (null where it isn't proved, <c>Why</c> then saying why).
    /// </summary>
    /// <summary>A thread pair's least proved through the aligned pair, or why it couldn't be: <c>Moved</c> is the least Kerf
    /// proves of the pair with the bolt moved onto the hole's axis, <c>Travel</c> the most the move takes any point of the
    /// bolt that matters, and <c>Least</c> the first less the second (null where it isn't proved, <c>Why</c> then saying
    /// why). <c>Contradicted</c> where the least proved is over Kerf's figure of two real points of the pair: then a proof,
    /// Kerf's or Swarf's, is wrong, and the pair is warned.</summary>
    internal readonly record struct Aligned(double Moved, double Travel, double? Least, string? Why)
    {
        public bool Contradicted { get; init; }

        /// <summary>The least proved before it was found over Kerf's figure (said with the contradiction).</summary>
        public double Claimed { get; init; }
    }

    /// <summary>Why the aligned pair proved nothing, as said after the cause: each way it falls back has its words.</summary>
    internal static class NotAligned
    {
        public const string Unmoved = "and Swarf couldn't move the bolt onto the hole's axis to prove it that way";
        public const string Unproved = "and Kerf couldn't prove the pair moved onto one axis either";
        public const string Unbounded = "and Swarf couldn't bound how far the move takes the bolt";
    }

    // What the aligned pair proved, in words, after "proved through the aligned pair (".
    private static string ThroughWords(ThreadPair thread, Aligned aligned) =>
        $"{Off(thread) ?? "their axes are a hair apart"}, so Kerf could only search them as they are; moved onto one axis, it proves them at least " +
        $"{AtLeast(aligned.Moved)} mm apart, and no point of the bolt near the hole moves more than {AtMost(aligned.Travel)} mm to get there";

    /// <summary>
    /// The least of a thread pair a hair off one axis, proved through the aligned pair (C30). Kerf proves a thread's distance
    /// only where both turn about one axis (its decision 11401), and searches a pair a hair off it, proving about half the
    /// figure or nothing. So the bolt's shape <paramref name="bolt"/> is moved by a rigid motion T that carries its thread's
    /// axis onto the hole's (its frame at the engagement's middle onto the hole's axis, its axis along the hole's), Kerf
    /// proves the moved pair's least L', and the pair as it is is at least L' − D apart, where D is the most T moves any
    /// point of the bolt that matters:
    /// <list type="bullet">
    /// <item>For a point b of the bolt and h of the hole, |h − b| ≥ |h − T b| − |T b − b| ≥ L' − |T b − b|, by the triangle
    /// inequality alone (T needn't even be exactly rigid: D is measured on the transform Kerf applies).</item>
    /// <item>Only points within L' of the hole's box matter: a point of the bolt outside the hole's box grown by L' is more
    /// than L' from every point of the hole already. So D is taken over the bolt's box cut by the hole's box grown by L'
    /// (Kerf's loose boxes, which hold their shapes, as the boxes that clear a pair are taken).</item>
    /// <item>|T b − b| is the length of an affine function of b, so convex, and its most over a box is at a corner: D is the
    /// most over the eight corners, with no assumption of where the tilt's pivot is. It is rounded up a part in 10⁹ and
    /// by 1e-12 mm, far over the rounding of the corners' arithmetic.</item>
    /// </list>
    /// Wrong must be loud: nothing is proved where the bolt can't be moved (<see cref="Moving"/>), and the rest is decided
    /// by <see cref="Bounded"/> and <see cref="Judged"/>, each pure, so every way it falls back is tested.
    /// The shapes are those the figure it proves is of: the two bodies where the figure is the pair's, the faces within
    /// the thread where it was measured between those alone.
    /// </summary>
    private static Aligned Through(ThreadPair thread, Shape hole, Shape bolt, CancellationToken cancellationToken)
    {
        if (Moving(thread) is not { } t)
        {
            return new Aligned(0, 0, null, NotAligned.Unmoved);
        }

        var taken = Distances.Between(hole, bolt.Moved(new Kerf.Topology.Placement(t)), new DistanceOptions { Parallel = true }, cancellationToken);
        // A box Kerf can't give (C32) is none: Bounded takes an empty one for unbounded, and proves nothing by it.
        return Bounded(t, taken.Apart, taken.Said.Count > 0, Boxes.Loose(hole).TryGet(out var h) ? h : Kerf.Geometry.BoundingBox.Empty,
                       Boxes.Loose(bolt).TryGet(out var b) ? b : Kerf.Geometry.BoundingBox.Empty);
    }

    /// <summary>The rigid motion that carries the bolt's thread's axis onto the hole's: its frame at the middle of the hole's
    /// thread onto the hole's axis, its way along it kept, its Across turned square to it; null where it can't be made (an
    /// Across along the axis).</summary>
    internal static Kerf.Geometry.Transform3D? Moving(ThreadPair thread)
    {
        var (p, q) = (thread.Hole, thread.Bolt);
        static Kerf.Geometry.Point3D P((double X, double Y, double Z) v) => new(v.X, v.Y, v.Z);
        static (double X, double Y, double Z) At((double X, double Y, double Z) o, (double X, double Y, double Z) d, double t) => (o.X + d.X * t, o.Y + d.Y * t, o.Z + d.Z * t);
        static (double X, double Y, double Z) Less((double X, double Y, double Z) a, (double X, double Y, double Z) b) => (a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        // The bolt's axis at the hole's engagement's middle, and the point of the hole's axis nearest it.
        var middle = At(p.Origin, p.Axis, (p.From + p.To) / 2);
        var pivot = At(q.Origin, q.Axis, Dot(Less(middle, q.Origin), q.Axis));
        var onto = At(p.Origin, p.Axis, Dot(Less(pivot, p.Origin), p.Axis));
        // The bolt's axis carried onto the hole's, its way round kept; its Across turned square to it.
        var way = Dot(p.Axis, q.Axis) >= 0 ? 1.0 : -1.0;
        var axis = (way * p.Axis.X, way * p.Axis.Y, way * p.Axis.Z);
        var across = At(q.Across, axis, -Dot(q.Across, axis));
        var acrossBolt = At(q.Across, q.Axis, -Dot(q.Across, q.Axis));
        if (Math.Sqrt(Dot(across, across)) < 0.5 || Math.Sqrt(Dot(acrossBolt, acrossBolt)) < 0.5)
        {
            return null;
        }

        return Kerf.Geometry.Transform3D.MoveBetween(
            new Kerf.Geometry.CoordinateSystem(P(pivot), new Kerf.Geometry.Direction3D(q.Axis.X, q.Axis.Y, q.Axis.Z), new Kerf.Geometry.Direction3D(q.Across.X, q.Across.Y, q.Across.Z)),
            new Kerf.Geometry.CoordinateSystem(P(onto), new Kerf.Geometry.Direction3D(axis.Item1, axis.Item2, axis.Item3), new Kerf.Geometry.Direction3D(across.X, across.Y, across.Z)));
    }

    /// <summary>
    /// What Kerf's distance of the moved pair (<paramref name="moved"/>, with any other warning in <paramref name="warned"/>)
    /// proves of the pair as it is, by the boxes of the hole's shape and the bolt's (unmoved): nothing where Kerf didn't prove
    /// the moved pair in full, where a box is empty or unbounded or the bolt's comes nowhere near the hole's, or where the
    /// move's travel leaves nothing over nought.
    /// </summary>
    internal static Aligned Bounded(Kerf.Geometry.Transform3D t, Checks.Apart? moved, bool warned, Kerf.Geometry.BoundingBox boxHole, Kerf.Geometry.BoundingBox boxBolt)
    {
        if (moved is not { Proved: true, Approximated: false } aligned || warned)
        {
            return new Aligned(0, 0, null, NotAligned.Unproved);
        }

        // The bolt's box cut by the hole's grown by the aligned least: only there can a point of the bolt come nearer.
        if (boxHole.IsEmpty || boxBolt.IsEmpty || boxHole.IsInfinite || boxBolt.IsInfinite)
        {
            return new Aligned(aligned.Least, 0, null, NotAligned.Unbounded);
        }

        var grown = boxHole.Enlarged(aligned.Least);
        var (lo, hi) = (new Kerf.Geometry.Point3D(Math.Max(grown.Minimum.X, boxBolt.Minimum.X), Math.Max(grown.Minimum.Y, boxBolt.Minimum.Y), Math.Max(grown.Minimum.Z, boxBolt.Minimum.Z)),
                        new Kerf.Geometry.Point3D(Math.Min(grown.Maximum.X, boxBolt.Maximum.X), Math.Min(grown.Maximum.Y, boxBolt.Maximum.Y), Math.Min(grown.Maximum.Z, boxBolt.Maximum.Z)));
        if (!(lo.X <= hi.X && lo.Y <= hi.Y && lo.Z <= hi.Z))
        {
            return new Aligned(aligned.Least, 0, null, NotAligned.Unbounded);
        }

        var travel = Travel(t, lo, hi);
        var least = aligned.Least - travel;
        return double.IsFinite(least) && least > Meeting
            ? new Aligned(aligned.Least, travel, least, null)
            : new Aligned(aligned.Least, travel, null, $"and moved onto one axis, Kerf proves them at least {AtLeast(aligned.Least)} mm apart, but the move takes the bolt up to {AtMost(travel)} mm, which proves nothing");
    }

    /// <summary>The aligned pair's least judged against what Kerf found of the pair as it is: used only where it is over Kerf's
    /// own least (else nothing is gained); and where it is over Kerf's figure, which is two real points' distance, a proof is
    /// wrong somewhere, Kerf's or Swarf's: <c>Contradicted</c>, and the pair is warned (<see cref="Flanks"/>).</summary>
    internal static Aligned Judged(Aligned aligned, Checks.Apart real) => aligned.Least switch
    {
        null => aligned,
        var least when least > real.Found => aligned with { Least = null, Contradicted = true, Claimed = least.Value, Why = "and the proof through the pair moved onto one axis contradicted Kerf's figure, so it isn't used" },
        var least when least <= real.Least => aligned with
        {
            Least = null,
            Why = $"and moved onto one axis, Kerf proves them at least {AtLeast(aligned.Moved)} mm apart, but the move takes the bolt up to {AtMost(aligned.Travel)} mm, which proves no more",
        },
        _ => aligned,
    };

    /// <summary>The most a transform moves any point of the box from <paramref name="lo"/> to <paramref name="hi"/>, rounded
    /// up: |T b − b| is convex in b (the length of an affine function), so its most over the box is at one of its corners.</summary>
    public static double Travel(Kerf.Geometry.Transform3D t, Kerf.Geometry.Point3D lo, Kerf.Geometry.Point3D hi)
    {
        var most = 0.0;
        foreach (var x in new[] { lo.X, hi.X })
        {
            foreach (var y in new[] { lo.Y, hi.Y })
            {
                foreach (var z in new[] { lo.Z, hi.Z })
                {
                    var corner = new Kerf.Geometry.Point3D(x, y, z);
                    var to = t * corner;
                    var (dx, dy, dz) = (to.X - x, to.Y - y, to.Z - z);
                    most = Math.Max(most, Math.Sqrt(dx * dx + dy * dy + dz * dz));
                }
            }
        }

        return most * (1 + 1e-9) + 1e-12;
    }

    /// <summary>A tapped hole's thread and a bolt's that go together; <c>InStep</c> where they are one helix, so the bolt's
    /// crest lies where the hole's form puts it (a bolt moved along the axis by other than whole pitches isn't).
    /// <c>Aside</c>, <c>Aslant</c> and <c>PitchApart</c> are how far the two are from one screw (their axes apart in
    /// millimetres and out of line in radians, their pitches' difference), within what Swarf takes as going together.
    /// <c>Bolt</c> is the bolt's thread's place, and <c>HoleIsA</c> whether the hole is the pair's first body.</summary>
    internal sealed record ThreadPair(string Size, double Allowances, ThreadPlace Hole, double Lo, double Hi, double Major, double Minor, double Pitch, bool InStep,
                                     double Aside, double Aslant, double PitchApart, ThreadPlace Bolt, bool HoleIsA)
    {
        private (double R, double H) Of(Kerf.Geometry.Point3D at)
        {
            var v = (at.X - Hole.Origin.X, at.Y - Hole.Origin.Y, at.Z - Hole.Origin.Z);
            var h = Dot(v, Hole.Axis);
            return (Math.Sqrt(Math.Max(0, Dot(v, v) - h * h)), h);
        }

        // Whether a nearest point is on the thread: between the minor and major radii, along the span.
        public bool Holds(Kerf.Geometry.Point3D at) => Of(at) is var (r, h) && r <= Major + 1e-3 && r >= Minor - 1e-3 && h >= Lo - Pitch && h <= Hi + Pitch;

        // Whether a point is within a margin of the thread's region.
        public bool Near(Kerf.Geometry.Point3D at, double margin) => Of(at) is var (r, h) && r <= Major + 1e-3 + margin && h >= Lo - Pitch - margin && h <= Hi + Pitch + margin;

        // Whether a face lies wholly in the thread's region: its points on a grid, and along its edges.
        public bool Within(Kerf.Topology.Face face)
        {
            for (var i = 0; i <= 6; i++)
            {
                for (var j = 0; j <= 6; j++)
                {
                    if (!Near(face.PositionAt(i / 6.0, j / 6.0), 0))
                    {
                        return false;
                    }
                }
            }

            return ((Shape)face).Edges().All(e => Enumerable.Range(0, 13).All(k => Near(e.PositionAt(k / 12.0), 0)));
        }
    }

    // A tapped hole's thread of one body and a bolt's of the other that go together: one hand, one pitch, one axis line, one
    // size (by name, never a size typed in, and by their forms: the hole's no smaller on both diameters, by the same), spans
    // that meet. A bolt of another size of the same pitch is no thread's fit, and is measured as any pair.
    private static ThreadPair? Fitting(IReadOnlyList<ThreadMark> mine, IReadOnlyList<ThreadMark> theirs, bool holeIsA)
    {
        foreach (var m in mine.Where(t => t.Place.Inside))
        {
            foreach (var o in theirs.Where(t => !t.Place.Inside))
            {
                var (p, q) = (m.Place, o.Place);
                var d = (q.Origin.X - p.Origin.X, q.Origin.Y - p.Origin.Y, q.Origin.Z - p.Origin.Z);
                var along = Dot(d, p.Axis);
                var off = (d.Item1 - along * p.Axis.X, d.Item2 - along * p.Axis.Y, d.Item3 - along * p.Axis.Z);
                var way = Dot(p.Axis, q.Axis);
                var (major, minor) = (p.Major - q.Major, p.Minor - q.Minor);
                if (m.LeftHanded != o.LeftHanded || Math.Abs(p.Pitch - q.Pitch) > 1e-6 || Math.Abs(way) < 1 - 1e-9 || Math.Sqrt(Dot(off, off)) > 1e-4 ||
                    m.Size != o.Size || m.Size == "custom" || major < -1e-9 || Math.Abs(major - minor) > 1e-6)
                {
                    continue;
                }

                var (from, to) = (along + way * q.From, along + way * q.To);
                var (lo, hi) = (Math.Min(p.From, p.To), Math.Max(p.From, p.To));
                var (boltLo, boltHi) = (Math.Min(from, to), Math.Max(from, to));
                if (boltHi < lo || boltLo > hi)
                {
                    continue;
                }

                // In step: seen at the hole's Across, where its form's crest lies at its origin, the bolt's crest lies a whole
                // number of pitches from it along the axis (ThreadPlace: the crest is φ / 2π pitches along at angle φ from
                // Across, against the axis for a left hand; either way round the axis, a hand is the same hand).
                var across = (q.Axis.Y * q.Across.Z - q.Axis.Z * q.Across.Y, q.Axis.Z * q.Across.X - q.Axis.X * q.Across.Z, q.Axis.X * q.Across.Y - q.Axis.Y * q.Across.X);
                var phi = Math.Atan2(Dot(p.Across, across), Dot(p.Across, q.Across));
                var crest = along + way * (m.LeftHanded ? -1 : 1) * phi / (2 * Math.PI) * q.Pitch;
                var inStep = Math.Abs(crest - p.Pitch * Math.Round(crest / p.Pitch)) <= 1e-4;
                var cross = (p.Axis.Y * q.Axis.Z - p.Axis.Z * q.Axis.Y, p.Axis.Z * q.Axis.X - p.Axis.X * q.Axis.Z, p.Axis.X * q.Axis.Y - p.Axis.Y * q.Axis.X);
                return new ThreadPair(m.Size, 2 * major, p, Math.Min(lo, boltLo), Math.Max(hi, boltHi), p.Major, Math.Min(p.Minor, q.Minor), p.Pitch, inStep,
                                      Math.Sqrt(Dot(off, off)), Math.Asin(Math.Min(1, Math.Sqrt(Dot(cross, cross)))), Math.Abs(p.Pitch - q.Pitch), q, holeIsA);
            }
        }

        return null;
    }

    // The nut trap of one body another sits in as its nut: the other is the trap's nut by its form (as thick as the nut,
    // its corners as far out as the nut's, a little less where they are chamfered, on the trap's axis), and both nearest
    // points lie in the pocket. Anything else (a clamp round the plate) is measured as any pair.
    private static string? TrapOf(IReadOnlyList<(NutPlace Place, string Name)> traps, Shape nut, Kerf.Geometry.Point3D onA, Kerf.Geometry.Point3D onB)
    {
        foreach (var (place, name) in traps)
        {
            if (place.Flats <= 0)
            {
                continue;
            }

            (double R, double H) Of(Kerf.Geometry.Point3D at)
            {
                var v = (at.X - place.Origin.X, at.Y - place.Origin.Y, at.Z - place.Origin.Z);
                var h = Dot(v, place.Axis);
                return (Math.Sqrt(Math.Max(0, Dot(v, v) - h * h)), h);
            }

            var (low, high) = (Math.Min(place.Bottom, place.Top), Math.Max(place.Bottom, place.Top));
            var corner = place.Across / Math.Sqrt(3);
            bool InPocket(Kerf.Geometry.Point3D at) => Of(at) is var (r, h) && r <= corner + 1e-3 && h >= low - 1e-3 && h <= high + 1e-3;
            if (!InPocket(onA) || !InPocket(onB))
            {
                continue;
            }

            var points = nut.Vertices().Select(v => ((Shape)v).Center()).ToList();
            if (points.Count == 0)
            {
                continue;
            }

            var heights = points.Select(p => Of(p).H).ToList();
            var outmost = points.Max(p => Of(p).R);
            var middle = new Kerf.Geometry.Point3D(points.Average(p => p.X), points.Average(p => p.Y), points.Average(p => p.Z));
            var nutCorner = place.Flats / Math.Sqrt(3);
            var thick = heights.Max() - heights.Min();
            if (Math.Abs(thick - place.Thickness) <= Math.Max(0.02, 0.02 * place.Thickness) && outmost >= 0.85 * nutCorner && outmost <= 1.02 * nutCorner &&
                Of(middle).R <= 0.05 * place.Flats)
            {
                return name;
            }
        }

        return null;
    }

    // The faces of two solids lying on one another (flat, facing each other, in one plane), the area they share, the box
    // round it and its edges; at most 32 pairs of faces, each an intersection counted against the bound. Not whole where the
    // bound was reached, where Kerf refused a pair's intersection (Refused), or where it intersected one only with a warning
    // that leaves it in doubt (Doubtful, its area not counted): an area left out is never said as none.
    private static (double Area, Bounds? Box, IReadOnlyList<Vector3> Lines, bool Whole, bool Refused, bool Doubtful) Contact(Shape a, Shape b, string nameA, string nameB,
        List<FitLine> missed, int mostBooleans, ref int booleans, CancellationToken cancellationToken)
    {
        var (fa, fb) = (a.Faces().Where(f => f.TryGetPlane(out _)).ToList(), b.Faces().Where(f => f.TryGetPlane(out _)).ToList());
        var area = 0.0;
        Bounds? box = null;
        var lines = new List<Vector3>();
        var tried = 0;
        var (refused, doubtful) = (false, false);
        foreach (var f in fa)
        {
            var (nf, cf) = (f.NormalAt(), f.Center());
            var boxF = Boxes.Loose((Shape)f).Box; // a flat face, which Kerf always bounds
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

                var boxG = Boxes.Loose((Shape)g).Box;
                if (boxF.Minimum.X > boxG.Maximum.X || boxG.Minimum.X > boxF.Maximum.X || boxF.Minimum.Y > boxG.Maximum.Y || boxG.Minimum.Y > boxF.Maximum.Y || boxF.Minimum.Z > boxG.Maximum.Z || boxG.Minimum.Z > boxF.Maximum.Z)
                {
                    continue;
                }

                if (tried++ >= 32 || booleans >= mostBooleans)
                {
                    return (area, box, lines, false, refused, doubtful);
                }

                booleans++;
                var intersected = Intersect(f, g, nameA, nameB, "intersection of their faces", missed, cancellationToken);
                var shared = intersected.Result;
                refused |= shared.IsFailure;
                doubtful |= intersected.Doubtful;
                if (!intersected.Doubtful && shared.TryGetValue(out var on) && !on.Shape.IsEmpty)
                {
                    var faceArea = on.Shape.Faces().Sum(x => x.Area);
                    if (faceArea > 1e-9)
                    {
                        area += faceArea;
                        // Flat faces' common part, which Kerf always bounds; were it not (C32), it is left out of the box drawn.
                        if (Boxes.Of(on.Shape).TryGet(out var bb))
                        {
                            var next = new Bounds(F(bb.Minimum), F(bb.Maximum));
                            box = box is { } was ? new Bounds(Vector3.Min(was.Min, next.Min), Vector3.Max(was.Max, next.Max)) : next;
                        }

                        lines.AddRange(Edges(on.Shape));
                    }
                }
            }
        }

        return (area, box, lines, !refused && !doubtful, refused, doubtful);
    }

    // Why Kerf couldn't measure or intersect, where it is that a point couldn't be placed (Kerf 0.10.0, decision 9502): it
    // tells the maker the pair isn't broken, only too fine to judge where faces graze. Nothing for any other failure.
    private static string Undecided(IEnumerable<Kerf.Diagnostic> diagnostics) =>
        diagnostics.Any(d => d.IsError && d.Code == Kerf.Measurement.MeasurementDiagnostics.ClassificationUnknown)
            ? " (it couldn't tell whether some points lie inside them: they are too near a curved face)" : "";

    // One pair where a body is a mesh: on triangles (a solid meshed for it), its overlap with the volume those share.
    private static FitPair OnMeshes(int a, int b, string nameA, string nameB, FitMesh ma, FitMesh mb, string mesh, double gap, CancellationToken cancellationToken)
    {
        var on = $" (on their meshes: {mesh} is an imported mesh, so this is measured on triangles, not exact surfaces)";
        // The judgement is the one an assembly's overlaps use, so the two never differ; the words are Check fit's.
        var met = Of(ma, mb, gap, Meeting, cancellationToken);
        var found = met.Found;
        var (ofName, otherName) = ReferenceEquals(met.Of, ma) ? (nameA, nameB) : (nameB, nameA);
        FitPair Unchecked(string code, string said) => new(a, b, FitKind.Unchecked, code, said) { OnMeshes = true };
        switch (met.How)
        {
            case Meets.Stopped:
                return Unchecked("swarf.fit-unchecked", $"{Cap(nameA)} and {nameB} weren't checked to the end: their meshes are too fine where they come near each other, and the check stopped.");
            case Meets.Apart when !met.Gap:
                return Unchecked("swarf.fit-unchecked", $"{Cap(nameA)} and {nameB} don't overlap{on}, but how near they come wasn't worked out: their meshes are fine enough near each other that " +
                                                        $"the check stopped after {MostMeshWork.ToString("N0", CultureInfo.InvariantCulture)} pairs of triangles.");
            case Meets.TooNear:
                return Unchecked("swarf.fit-unchecked", $"Whether {nameA} and {nameB} overlap can't be told: a curved face of {ofName} comes within {Clashes.Far(met.Within)} mm of {otherName}, " +
                                                        "which is as near as its triangles follow it. Turn the mesh into a solid with Mesh to solid, which is compared exactly; or move one a little, so they are clearly apart or clearly overlap.");
            case Meets.Unmeasured:
                return Unchecked("swarf.fit-unchecked", $"Whether {nameA} and {nameB} overlap can't be told: a face of {ofName} can't be turned into triangles that follow it closely enough to compare with a mesh. " +
                                                        "Turn the mesh into a solid with Mesh to solid, which is compared exactly.");
            case Meets.Tangled:
                return Unchecked("swarf.fit-unchecked", $"Whether {nameA} and {nameB} overlap can't be told: pieces of {ofName}'s mesh overlap one another or are inside out where {otherName} is. " +
                                                        "Join them into one, and check again.");
            // An open mesh has no inside: whether the other is in it can't be told, and that is said, never taken as "not inside".
            case Meets.Open:
                return Unchecked("swarf.fit-mesh-open", $"{Cap(nameA)} and {nameB} couldn't be checked: {ofName} isn't closed (its mesh has holes), " +
                                                        "so whether the other lies inside it can't be told. Mend the mesh (or make it a solid), and check again.");
            case Meets.Inside or Meets.Overlap:
                // Where it is: the one inside; else where their surfaces cross; else, as with faces all in shared planes, the room their boxes share.
                var crossed = met is { How: Meets.Inside, Of: { } inner } ? (inner.Min, inner.Max) : (found ?? FitGeometry.Of(ma, mb, 0, MostWork, cancellationToken))?.Crossed ??
                    (new D3(Math.Max(ma.Min.X, mb.Min.X), Math.Max(ma.Min.Y, mb.Min.Y), Math.Max(ma.Min.Z, mb.Min.Z)), new D3(Math.Min(ma.Max.X, mb.Max.X), Math.Min(ma.Max.Y, mb.Max.Y), Math.Min(ma.Max.Z, mb.Max.Z)));
                var much = met.Volume is { } volume ? $"{(met.AtLeast ? "at least " : "")}{(met.About ? "about " : "")}{Volume(volume)}" : null;
                return new FitPair(a, b, FitKind.Overlap, "swarf.fit-overlap",
                                   met.How == Meets.Inside ? $"{Cap(ofName)} is wholly inside {otherName}{on}: all of it, {much}, is shared."
                                   : much is not null ? $"{Cap(nameA)} and {nameB} overlap: they share {much}{on}. As separate parts they can't both be where they are."
                                   : $"{Cap(nameA)} and {nameB} overlap{on}. The volume shared isn't measured, as a mesh isn't closed or has pieces that overlap one another. As separate parts they can't both be where they are.")
                {
                    Volume = met.Volume, Distance = 0, Box = new Bounds(F(crossed.Item1), F(crossed.Item2)), OnMeshes = true,
                };
        }

        if (found is null)
        {
            return new FitPair(a, b, FitKind.Apart, "swarf.fit-gap", $"{Cap(nameA)} and {nameB} are more than {InWords.CutDown(Mm(gap))} mm apart{on}.") { OnMeshes = true };
        }

        var near = (F(found.A), F(found.B));
        if (met.How == Meets.Touching)
        {
            return new FitPair(a, b, FitKind.Touching, "swarf.fit-touching",
                               $"{Cap(nameA)} and {nameB} touch, with nothing shared{on}: printed together, they would fuse there. To print them together as separate parts, leave at least {Line(gap)} mm between them.")
            {
                Distance = 0, Nearest = near, Box = new Bounds(near.Item1, near.Item1), OnMeshes = true,
            };
        }

        // Measured on the triangles by Swarf's own geometry, exactly for them: nothing more to prove.
        return Gap(a, b, nameA, nameB, new Checks.Apart(found.Distance, found.Distance, true, 0), near, gap, on) with { OnMeshes = true };
    }

    // A solid meshed to be checked against a mesh, at the print checks' fine tolerance. Kerf's warning that some faces may
    // be meshed further off than that (from Kerf 0.10.0-offline.6 every surface is measured) is said once a solid, as the
    // gap is measured on the mesh.
    private static FitMesh MeshOf(Shape solid, string name, List<FitLine> missed, CancellationToken cancellationToken)
    {
        var options = new MeshOptions { LinearDeflection = PrintGeometry.MeshTolerance, AngularDeflection = Angle.FromRadians(15 * Math.PI / 180), IsRelative = false, Parallel = true, MaxTriangles = PrintGeometry.MaxTriangles };
        var taken = SolidMesh.Of(solid, options, cancellationToken: cancellationToken);
        if (!taken.Result.TryGetValue(out var mesh))
        {
            throw new FitCheckException("Kerf couldn't mesh a solid to check it against a mesh.", "swarf.fit-not-meshed");
        }

        // Every warning of Kerf's on the mesh, in the export's words (SolidMesh.Said): its gap to a mesh is measured on it.
        foreach (var n in taken.Said(name, $"{InWords.Figure(PrintGeometry.MeshTolerance, NumberValue.Format(PrintGeometry.MeshTolerance))} mm"))
        {
            var said = n.Code == "swarf.mesh-off-tolerance"
                ? $"{n.Carrying.Message} Its gap to a mesh is measured on that mesh, so it is no closer than that."
                : $"{n.Carrying.Message} Its gap to a mesh is measured on that mesh.";
            Note(missed, n.Code == "swarf.mesh-off-tolerance" ? "swarf.fit-mesh-off-tolerance" : n.Code, said);
        }

        // How far the triangles really are from it, measured, as Kerf doesn't always say.
        var fit = Clashes.Finer(solid, Clashes.Meshed(mesh.Source!, PrintGeometry.MeshTolerance));
        if (fit.Off is { Length: > 0 } off && off.Max() is var most and > Close)
        {
            Note(missed, "swarf.fit-mesh-off-tolerance", most > Furthest ? $"{Cap(name)} has a face that can't be turned into triangles that follow it closely, so a gap from it to a mesh isn't known closely either."
                : $"{Cap(name)} has a face its triangles follow only to {Clashes.Far(most)} mm, so its gap to a mesh may be that much more or less than is said.");
        }

        return fit;
    }

    // A shape's edges as lines to draw, two points a line: each edge in up to twelve pieces, at most 400 edges.
    private static IReadOnlyList<Vector3> Edges(Shape shape)
    {
        var lines = new List<Vector3>();
        foreach (var e in shape.Edges().Take(400))
        {
            var pieces = e.GeometryKind == GeometryKind.Line ? 1 : 12;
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

    // The distance between two boxes in double precision: no point of one nearer the other than it.
    private static double BoxGap((D3 Min, D3 Max) a, (D3 Min, D3 Max) b)
    {
        static double Apart(double aMin, double aMax, double bMin, double bMax) => Math.Max(0, Math.Max(aMin - bMax, bMin - aMax));
        var (x, y, z) = (Apart(a.Min.X, a.Max.X, b.Min.X, b.Max.X), Apart(a.Min.Y, a.Max.Y, b.Min.Y, b.Max.Y), Apart(a.Min.Z, a.Max.Z, b.Min.Z, b.Max.Z));
        return Math.Sqrt(x * x + y * y + z * z);
    }

    private static Vector3 V(Kerf.Geometry.Point3D p) => new((float)p.X, (float)p.Y, (float)p.Z);

    private static Vector3 F(Kerf.Geometry.Point3D p) => V(p);

    private static Vector3 F(D3 p) => new((float)p.X, (float)p.Y, (float)p.Z);

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>A distance as Check fit says it: to one place from ten, two from one, three from a hundredth, and below that
    /// to three significant figures, so a gap of a few thousandths keeps its figures and a non-zero one never reads nought.</summary>
    public static string Mm(double value)
    {
        var v = Math.Abs(value);
        return InWords.Figure(value, Figure(v >= 10 ? Math.Round(value, 1) : v >= 1 ? Math.Round(value, 2) : v >= 0.01 ? Math.Round(value, 3) : Significant(value)),
            v >= 10 ? 1 : v >= 1 ? 2 : 3);
    }

    /// <summary>The least gap as a line that a figure said is under: rounded up in another unit, to the places <see cref="Closer"/>
    /// and <see cref="Under"/> may cut theirs down to, so that figure reads under it there too; the largest least gap cut down, as its limit is said.</summary>
    public static string Line(double gap) => gap == Printer.MostGap ? Printer.MostGapSaid : InWords.Figure(gap, InWords.Plain(Mm(gap)), 4, up: true);

    /// <summary>The least a pair may be apart, under the line it is too near (the least gap, or a figure found), with as
    /// many places as it takes to tell it from that line.</summary>
    public static string Under(double value, double gap)
    {
        // As many places as it takes for the figure to read under the line, then cut down there, so "as little as" never
        // says more than Kerf proved: 0.1999998 against 0.2, not "0.2".
        for (var places = 4; places <= 12; places++)
        {
            if (Math.Round(value, places) < Math.Round(gap, places))
            {
                var scale = Math.Pow(10, places);
                return InWords.Figure(value, Figure(Math.Floor(value * scale) / scale), places, up: false);
            }
        }

        // Past twelve places the figure is said as a least, cut down, never rounded up to the line.
        return AtLeast(value);
    }

    /// <summary>A figure said as a most, rounded up: <see cref="Checks.AtMost"/>, kept here by name for Check fit's words.</summary>
    public static string AtMost(double mm) => Checks.AtMost(mm);

    /// <summary>A figure said as a least, rounded down: <see cref="Checks.AtLeast"/>, kept here by name for Check fit's words.</summary>
    public static string AtLeast(double mm) => Checks.AtLeast(mm);

    /// <summary>A gap closer than the least gap, with as many places as show it is closer: 0.1999, never 0.2.</summary>
    public static string Closer(double value, double gap)
    {
        var said = InWords.Plain(Mm(value));
        for (var places = 3; places <= 12 && double.Parse(said, CultureInfo.InvariantCulture) >= gap; places++)
        {
            said = Figure(Math.Round(value, places));
        }

        return InWords.Figure(value, said, 4, up: false);
    }

    /// <summary>A volume: "282.7 mm³", "0.000016 mm³"; never nought for one that isn't.</summary>
    public static string Volume(double value) => $"{Sized(value)} mm³";

    /// <summary>An area: "480 mm²".</summary>
    public static string AreaSaid(double value) => $"{Sized(value)} mm²";

    private static string Sized(double value) => InWords.Figure(value, Figure(Math.Abs(value) >= 10 ? Math.Round(value, 1) : Math.Abs(value) >= 0.01 ? Math.Round(value, 3) : Significant(value)));

    // A figure to three significant places.
    private static double Significant(double value) =>
        value == 0 ? 0 : Math.Round(value, Math.Clamp(2 - (int)Math.Floor(Math.Log10(Math.Abs(value))), 0, 15));

    // A number written as rounded, without a fixed count of places (NumberValue.Format keeps four, which made 1.6e-5 nought).
    private static string Figure(double value) => value.ToString("0.###############", CultureInfo.InvariantCulture);

    private static string Place(Vector3 p) => $"({Mm(p.X)}, {Mm(p.Y)}, {Mm(p.Z)}) mm";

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
                                                      $"{(report.Looked == 1 ? "1 pair" : $"{report.Looked} pairs")}, against a least gap of {Line(report.Gap)} mm{(report.GapChosen ? "" : " (Swarf's: none chosen)")}.");
        foreach (var grave in report.Grave)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"WARNING, AS SERIOUS AS AN ERROR: {grave.Message} ({grave.Code}){(grave.Detail is { } d ? $"\n  Kerf: {d}" : "")}");
        }

        if (report.Taken is { } taken)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"NOTE {taken.Message} ({taken.Code})");
        }

        foreach (var p in report.Pairs)
        {
            var where = p.Nearest is { } n && p.Kind is not FitKind.Overlap
                ? $" Nearest at {Place(n.A)} and {Place(n.B)}."
                : p.Box is { } box && p.Kind == FitKind.Overlap ? $" From {Place(box.Min)} to {Place(box.Max)}." : "";
            text.AppendLine(CultureInfo.InvariantCulture, $"{(p.Note ? "NOTE" : "WARNING")} {p.Message}{where} ({p.Code})");
        }

        if (report.Clear > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Clear: {(report.Clear == 1 ? "1 other pair is" : $"{report.Clear} other pairs are")} farther apart than {InWords.CutDown(Mm(report.Gap))} mm (by their boxes), so not measured exactly.");
        }

        foreach (var line in report.Unchecked)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"WARNING {line.Said} ({line.Code})");
        }

        foreach (var warned in report.KerfWarned)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"WARNING Kerf warned in the check: {warned.Text} ({warned.Code})");
        }

        text.AppendLine(Measured + (report.Bodies.Any(b => b.Mesh) ? " A mesh is measured on its triangles, as said." : ""));
        text.AppendLine(NotCovered);
        text.Append(report.Finished ? $"Found: {report.Counted}." : "Not finished: what it didn't reach isn't known.");
        return InWords.In(text.ToString(), report.Unit);
    }
}
