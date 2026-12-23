using System.Globalization;
using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.State;

/// <summary>Which of the three print checks a finding is of.</summary>
public enum PrintCheck
{
    /// <summary>Whether the part fits the printer's bed and build height, the way up it prints.</summary>
    Bed,

    /// <summary>Faces that face down too steeply, and flat ceilings too long to bridge.</summary>
    Overhangs,

    /// <summary>Where the part is thinner than the printer can lay.</summary>
    Walls,
}

/// <summary>
/// One thing the print checks found, said as advice from the geometry, never as a fault in the model: a warning
/// (<see cref="Note"/> false: likely to need supports, may not print) or a quiet note (a bridge that prints, a bed it fits
/// only turned). Its place on the model, where it has one: the item's faces, and the region found.
/// </summary>
public sealed record PrintFinding(PrintCheck Check, string Code, string Message)
{
    // Its words, their lengths carried (InWords).
    internal string Carrying { get; private init; } = Message;

    public string Message { get => InWords.Plain(Carrying); init => Carrying = value; }

    /// <summary>The finding with its words in a document's unit.</summary>
    public PrintFinding In(NumberUnit unit) => this with { Carrying = InWords.In(Carrying, unit) };

    /// <summary>A note, said quietly: nothing to do about it.</summary>
    public bool Note { get; init; }

    /// <summary>Its words, Swarf's own, as said.</summary>
    public string Said => Message;

    /// <summary>The view's item it is on (a node's id, or a list's item's), where it is on one.</summary>
    public string? Item { get; init; }

    /// <summary>The body it is on, as the view's list of bodies names it.</summary>
    public string? Body { get; init; }

    /// <summary>What the geometry found there.</summary>
    public PrintRegion? Region { get; init; }
}

/// <summary>
/// What the print checks found of what an export would write (<see cref="Exports.Items"/>: the selected part, or the
/// model's result; a body hidden in the view left out, as an export leaves it), the way up the document says it prints,
/// against the maker's printer. <see cref="Finished"/> is false where the work was stopped: then nothing it didn't reach is
/// known, and it never says "nothing found".
/// </summary>
public sealed record PrintReport(NodeId Node, string What, PrintWayUp Orientation, Printer Printer, IReadOnlyList<PrintFinding> Findings)
{
    /// <summary>The unit its words are in: millimetres, until it is shown (<see cref="In"/>).</summary>
    public NumberUnit Unit { get; private init; } = NumberUnit.Millimetre;

    /// <summary>The report with its words in a document's unit: what is checked and found is the same.</summary>
    public PrintReport In(NumberUnit unit) => unit == Unit ? this : this with
    {
        Unit = unit, Orientation = Orientation.In(unit), Findings = [.. Findings.Select(f => f.In(unit))], Taken = Taken?.In(unit),
        KerfWarned = [.. KerfWarned.Select(n => n.In(unit))], UncheckedCarrying = [.. UncheckedCarrying.Select(l => InWords.In(l, unit))], LeftOutCarrying = [.. LeftOutCarrying.Select(l => InWords.In(l, unit))],
    };

    // Lines whose lengths are carried (InWords).
    internal IReadOnlyList<string> UncheckedCarrying { get; init; } = [];

    private IReadOnlyList<string> LeftOutCarrying { get; init; } = [];

    /// <summary>The graph checked, so a report of another graph (one edited since) is known to be out of date.</summary>
    public Graph? Graph { get; init; }

    /// <summary>The bodies hidden in the view when checked (what is checked is what is shown).</summary>
    public IReadOnlyList<HiddenBody> Hidden { get; init; } = [];

    /// <summary>The items checked, by their ids in the view, with the shape of each, so a report is shown only on the
    /// shapes it was made of.</summary>
    public IReadOnlyList<ShownItem> Items { get; init; } = [];

    /// <summary>Which node was taken, where it was the model's end and that isn't the graph's last node
    /// (<see cref="ModelTaken.Said"/>): said with the findings, as an export says it with the file.</summary>
    public Notice? Taken { get; init; }

    /// <summary>Whether every check ran to its end.</summary>
    public bool Finished { get; init; } = true;

    /// <summary>What the checks didn't cover and couldn't, said beside the findings: a mesh, a body not closed, points
    /// that couldn't be read, a spacing coarser than asked.</summary>
    public IReadOnlyList<string> Unchecked { get => [.. UncheckedCarrying.Select(l => InWords.Plain(l))]; init => UncheckedCarrying = value; }

    /// <summary>What Kerf warned in the checks that no mesh carried (the way up's boxes and turn, a body's box), each once,
    /// counted: said apart, as "Kerf warned in the checks", never among what they couldn't cover.</summary>
    public IReadOnlyList<Notice> KerfWarned { get; init; } = [];

    /// <summary>What was left out of the overhangs by rule (small round holes, the faces on the bed), said.</summary>
    public IReadOnlyList<string> LeftOut { get => [.. LeftOutCarrying.Select(l => InWords.Plain(l))]; init => LeftOutCarrying = value; }

    /// <summary>Where the bed is under the part: the middle of its footprint, in the model's coordinates.</summary>
    public Vector3 BedCentre { get; init; }

    /// <summary>How far apart the walls were measured, in millimetres.</summary>
    public double Spacing { get; init; }

    /// <summary>The part's size the way up it prints, in millimetres.</summary>
    public Vector3 Size { get; init; }

    /// <summary>The findings that are warnings, not notes.</summary>
    public IEnumerable<PrintFinding> Warnings => Findings.Where(f => !f.Note);

    /// <summary>"2 overhangs and 1 thin wall", "nothing to look at": what is heard, and what an export says.</summary>
    public string Counted
    {
        get
        {
            var parts = new List<string>();
            var bed = Warnings.Count(f => f.Check == PrintCheck.Bed);
            var threads = Warnings.Count(f => f.Code == "swarf.print-thread");
            var over = Warnings.Count(f => f.Check == PrintCheck.Overhangs) - threads;
            var walls = Warnings.Count(f => f.Check == PrintCheck.Walls);
            if (bed > 0)
            {
                parts.Add(bed == 1 ? "1 about the bed" : $"{bed} about the bed");
            }

            if (over > 0)
            {
                parts.Add(over == 1 ? "1 overhang" : $"{over} overhangs");
            }

            if (threads > 0)
            {
                parts.Add(threads == 1 ? "1 about a thread" : $"{threads} about threads");
            }

            if (walls > 0)
            {
                parts.Add(walls == 1 ? "1 thin wall" : $"{walls} thin walls");
            }

            var found = parts.Count == 0 ? "nothing to look at" : string.Join(parts.Count == 2 ? " and " : ", ", parts);
            // Never "nothing to look at" alone where Kerf warned in the checks, which may bear on what they found.
            return KerfWarned.Count == 0 ? found : $"{found}; Kerf warned in the checks ({KerfWarned.Count})";
        }
    }
}

/// <summary>
/// The print checks (the roadmap's phase 3, "Print checks"): does the part fit the bed; are there overhangs that will
/// droop or need supports; are there walls too thin to print. Advice from the geometry, said honestly as such: Swarf isn't
/// a slicer, and what a slicer decides (supports, bridges' speed, the walls it lays) is the slicer's. One place for the
/// app's panel, the command line's <c>print-check</c>, the assistants' <c>print_check</c> and the note an export carries,
/// so each says the same findings with the same figures.
/// </summary>
public static class PrintChecks
{
    /// <summary>What the checks never cover, said in the panel and the tools.</summary>
    public const string NotCovered = "Not checked: warping, how well the first layer sticks, stringing, the fit between parts (Check fit says that), " +
                                     "and anything the slicer decides (supports, infill, the walls it lays). An edge is said as sharp where its faces meet at under 60°, " +
                                     "a point where one face closes in (a cone's) at under 87°, or several faces at under 60°: a blunter point (a pyramid's 80° apex, say) isn't said, though it prints blunt too.";

    /// <summary>
    /// Runs the checks on what an export of the state would write. Throws <see cref="ShapeExportException"/> where there's
    /// nothing to check (as an export would refuse), <see cref="PrintCheckException"/> where the part can't be meshed,
    /// and <see cref="OperationCanceledException"/> when cancelled, between Kerf's meshes and each triangle's rays.
    /// </summary>
    public static PrintReport Run(AppState s, Printer printer, NodeId? node = null, bool withHidden = false, IProgress<double>? progress = null,
                                  CancellationToken cancellationToken = default)
    {
        // Everything Kerf does in the checks is outside any node: taken, so what it warns of that no mesh carries (the way
        // up's boxes and turn, a body's box) is said apart, as Kerf warned in the checks, each once, counted, with Kerf's
        // code; a mesh's own warnings are said already, in the export's words.
        var taken = KerfWarnings.Taken(() => Checking(s, printer, node, withHidden, progress, cancellationToken));
        var report = taken.Value;
        var more = KerfWarnings.Said(taken.Warnings, "measure", "print check", already: report.Orientation.Warnings);
        return more.Count == 0 ? report : report with { KerfWarned = [.. report.KerfWarned, .. more] };
    }

    // What the print checks need of a node selected, said where it is refused (Exports.NodeFor).
    private const string Needs = "the print checks need a solid";

    private static PrintReport Checking(AppState s, Printer printer, NodeId? node, bool withHidden, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        // An imported mesh is triangles, a solid only where a node takes it as one (C28): its slopes could be read from them, but not its inside from
        // its outside where it isn't sound, and Swarf checks what it can measure truly. Said, with the way to a solid.
        if ((node ?? Exports.NodeFor(s, ShapeFormat.ThreeMf, needs: Needs)) is { } at && OffValue.Shown(s.ResultOf(at)) is MeshValue)
        {
            throw new PrintCheckException($"{Tree.Label(s.Graph, at)} is an imported mesh, and Swarf checks overhangs and walls on solids: they are measured from the true surface. " +
                                          "Mesh to solid makes a closed mesh one; or check it in the slicer.", "swarf.print-mesh");
        }

        var (id, what, whole, all) = Exports.Items(s, ShapeFormat.ThreeMf, node, Needs);
        if (Exports.Assembled(s, id) is not null || all.Any(i => i.Part is not null))
        {
            throw new PrintCheckException($"{Tree.Label(s.Graph, id)} is {(Exports.Assembled(s, id) is not null ? "an assembly" : "a list with an assembly in it")}, and its parts are printed apart: together they have no one way up. " +
                                          "Select a part's shape to check that.", "swarf.print-assembly");
        }

        // An imported mesh beside the solids (a list's STL) is exported with them, but checked as a mesh is alone: not
        // at all, said by name, with the bed's fit, which is measured on what is checked. Only meshes: refused, as one is.
        var meshItems = all.Where(i => MeshValue.IsMesh(i.Shape)).ToList();
        // A surface beside the solids is left out, by name, as it is of the STL or 3MF the checks are for (owner, 23 December 2026);
        // and so, alike, is a sketch or a curve.
        var thinItems = all.Where(i => SurfaceValue.IsSurface(i.Shape)).ToList();
        var items = all.Where(i => i.Shape is Part && !MeshValue.IsMesh(i.Shape) && !SurfaceValue.IsSurface(i.Shape)).ToList();
        var drawnItems = all.Except(meshItems).Except(thinItems).Except(items).ToList();
        string Named(ShownItem i) => i.Node is { } n && s.Graph.Find(n) is not null ? Telling.Name(s.Graph, n) : i.Id;
        if (meshItems.Count > 0 && items.Count == 0)
        {
            throw new PrintCheckException($"{what} {(thinItems.Count + drawnItems.Count == 0 ? "is imported meshes only" : "has no solid but imported meshes")} ({string.Join(", ", meshItems.Select(Named))}), and Swarf checks overhangs and walls on solids: they are measured " +
                                          "from the true surface. Mesh to solid makes a closed mesh one; or check it in the slicer.", "swarf.print-mesh");
        }

        // With no solid beside them there is nothing to check.
        if (items.Count == 0 && thinItems.Select(Named).ToList() is { Count: > 0 } thin)
        {
            throw new ShapeExportException($"{what} has no solid to print or check: {string.Join(", ", thin)} {(thin.Count == 1 ? "is a surface, which has" : "are surfaces, which have")} no thickness.",
                                           ShapeExport.SurfaceNotWritten)
            {
                Try = thin.Count == 1 ? "Thicken it to make a solid of it." : "Thicken them to make solids of them.",
            };
        }

        if (items.Count == 0)
        {
            // A sketch or curves: nothing to print, so nothing to check; an export would refuse the same.
            throw new ShapeExportException($"{what} is no solid, so there's nothing to print or check.", "swarf.export-not-a-solid");
        }

        // The bodies the view shows, by the solids themselves, as an export leaves the hidden ones out.
        var hidden = withHidden ? [] : Exports.Hidden(s, ShapeFormat.ThreeMf, node).ToList();
        var checkedItems = new List<PrintItem>();
        var names = new List<IReadOnlyList<string>>();
        var shown = new List<Kerf.Topology.Shape>();
        var left = 0;
        foreach (var item in items)
        {
            var map = BodyMap.Of(item.Shape);
            var label = item.Node is { } n && s.Graph.Find(n) is not null ? Tree.Label(s.Graph, n) : item.Id;
            var kept = new List<int>();
            for (var i = 0; i < map.Count; i++)
            {
                if (Exports.IsHidden(hidden, all, item, map.Solids[i]))
                {
                    left++;
                }
                else
                {
                    kept.Add(i);
                    shown.Add(map.Solids[i]);
                }
            }

            checkedItems.Add(new PrintItem(item.Shape, kept));
            names.Add([.. Enumerable.Range(0, map.Count).Select(i => ShapeExport.BodyName(label, i, map.Count))]);
        }

        if (checkedItems.All(i => i.Bodies.Count == 0))
        {
            throw new ShapeExportException($"Every {(thinItems.Count + drawnItems.Count > 0 ? "solid" : "body")} of {ShapeExport.Lower(what)} is hidden in the view, so there's nothing to check.", "swarf.export-all-hidden")
            {
                Try = "Show a body (its eye in the list of bodies, or Show all) and check again.",
            };
        }

        // Which way up, from the face chosen for the bed found on the part now, resting on what is shown: as drawn while it is in doubt, said.
        var orientation = PrintFace.Of(s, id, whole, shown);
        // The way up's own warnings: none within this taking, which says them, but said as the checks' should it have any.
        var report = new PrintReport(id, what, orientation, printer, [])
        {
            Graph = s.Graph, Items = items, Hidden = withHidden ? [] : s.View.HiddenBodies, KerfWarned = orientation.Warnings,
            Taken = Exports.Taken(s, ShapeFormat.ThreeMf, node),
        };

        var missed = new List<string>();
        if (left > 0)
        {
            missed.Add($"{(left == 1 ? "1 body" : $"{left} bodies")} hidden in the view {(left == 1 ? "isn't" : "aren't")} checked: what is shown is what is checked, as it is what is exported.");
        }

        // A hidden surface is left out of the view as well as the file, so isn't said.
        var thinShown = thinItems.Where(i => !Exports.IsHidden(hidden, all, i, BodyMap.Of(i.Shape).Solids[0])).Select(Named).ToList();
        if (thinShown.Count > 0)
        {
            missed.Add($"{(thinShown.Count == 1 ? $"{thinShown[0]}, a surface, isn't" : $"{thinShown.Count} surfaces ({string.Join(", ", thinShown)}) aren't")} checked, " +
                       $"and an STL or a 3MF leaves {(thinShown.Count == 1 ? "it" : "them")} out: a surface has no thickness, so there's nothing of it to print. Thicken it to make a solid of it.");
        }

        var drawnShown = drawnItems.Where(i => !i.Shape.IsEmpty && !Exports.IsHidden(hidden, all, i, i.Shape.Shape)).Select(i => Named(i) + (i.Shape is Sketch ? ", a sketch" : ", a curve")).ToList();
        if (drawnShown.Count > 0)
        {
            missed.Add(drawnShown.Count == 1 ? $"{drawnShown[0]}, isn't checked, and an STL or a 3MF leaves it out: only solids are printed."
                : $"{drawnShown.Count} sketches and curves aren't checked ({string.Join("; ", drawnShown)}), and an STL or a 3MF leaves them out: only solids are printed.");
        }

        // A hidden mesh isn't exported either, so isn't said: only those the export writes.
        var meshes = meshItems.Where(i => !Exports.IsHidden(hidden, all, i, BodyMap.Of(i.Shape).Solids[0])).Select(Named).ToList();
        if (meshes.Count > 0)
        {
            missed.Add($"{(meshes.Count == 1 ? $"{meshes[0]}, an imported mesh, isn't" : $"{meshes.Count} imported meshes ({string.Join(", ", meshes)}) aren't")} checked, " +
                       $"though {(meshes.Count == 1 ? "it is" : "they are")} exported with the rest: overhangs, walls and the fit on the bed are measured on solids, from the true surface. " +
                       "Mesh to solid makes a solid of a sound mesh, which is checked; or check it in the slicer.");
        }

        // The threads each item holds (its node's result's records, judged against the solid as it is), whose flanks are
        // said as the thread's, in its own words (Said), never as generic overhangs and walls.
        var marks = items.Select(i => i.Node is { } n && OffValue.Shown(s.ResultOf(n)) is PartValue { Threads: var held }
            ? (IReadOnlyList<ThreadMark>)[.. held.Select(m => m with { Node = Cutter(s, m) })] : []).ToList();
        var found = PrintGeometry.Check(checkedItems, orientation.Down, printer.Limits, walls: true, progress, cancellationToken,
                                        [.. marks.Select(m => (IReadOnlyList<ThreadPlace>)[.. m.Select(t => t.Place)])]);
        var traps = items.Select(i => Traps(s, (Part)i.Shape, missed)).ToList();
        // A selection the parts are made from that isn't checked (C14): said, so nothing reads as checked against it.
        if (Selectors.Unchecked(s, report.Node) is { } unsure)
        {
            missed.Add(unsure);
        }

        return Report(report with { Unchecked = missed }, found, names, printer, traps, marks);
    }

    // The node that cut a thread, as the graph names it now: the Hole or the Thread (only they cut one) whose own result
    // holds a thread of that size the evaluator named alike. Its name, or its place as the rows call it; a thread a function's
    // body cut keeps the words it was given ("the Hole in Tap, called by first"). The evaluator's place for an unnamed
    // node counts within its block, so a node grouped would be named by another's place (the review of Group these).
    private static string Cutter(AppState s, ThreadMark mark)
    {
        foreach (var node in s.Graph.EveryNode().Where(n => n.Operation is "op.hole" or "op.thread"))
        {
            if (OffValue.Shown(s.ResultOf(node.Id)) is PartValue { Threads: var held } && held.Any(m => m.Size == mark.Size && m.Node == mark.Node))
            {
                return node.Name ?? Tree.Label(s.Graph, node.Id);
            }
        }

        return mark.Node;
    }

    /// <summary>
    /// What the checks say of one thread, in its own words, in place of the generic overhang and wall findings over its
    /// flanks (a tapped hole lying flat was told of overhangs "up to 89° from vertical", and every one of a wall 0.09 mm
    /// thick): which way up it prints, what its flanks do then, and what its size makes of it, each true of an ISO thread.
    /// Upright, its flanks lean 60° from vertical and each turn overhangs by no more than the thread's depth, which prints
    /// without supports; lying down, those under the roof face down nearly flat where no support can reach. Its depth
    /// against a nozzle's line, and its pitch against the layers, say whether its form can be printed at all. A note
    /// (quiet) only upright with a depth of at least a nozzle line and four layers or more a turn; else a warning.
    /// </summary>
    private static PrintFinding Said(PrintThread found, ThreadMark mark, Vector3 down, PrintLimits limits)
    {
        var p = mark.Place;
        var axis = Vector3.Normalize(new Vector3((float)p.Axis.X, (float)p.Axis.Y, (float)p.Axis.Z));
        var tilt = Math.Acos(Math.Min(1, Math.Abs(Vector3.Dot(axis, Vector3.Normalize(down))))) * 180 / Math.PI;
        var upright = tilt <= 10;
        var depth = p.Major - p.Minor;
        var layers = p.Pitch / limits.Layer;
        var deep = depth >= limits.Nozzle - 1e-9;
        var name = $"The {mark.Size} thread of {mark.Node}";
        var way = upright ? "prints upright, its axis vertical" : tilt >= 80 ? "prints lying on its side" : $"prints tilted {Degrees(tilt)} from upright";
        var text = new System.Text.StringBuilder($"{name} {way}");
        if (found.Overhang is { } over)
        {
            text.Append(upright
                ? $": its flanks lean {Degrees(over.Figure)} from vertical, past the {Degrees(limits.Overhang)} limit, but each turn overhangs by no more than " +
                  $"the thread's depth, {Mm(depth)} mm, so it usually prints without supports."
                : $": {(p.Inside ? "under the hole's roof" : "along its underside")} its flanks face down up to {Degrees(over.Figure)} from vertical, " +
                  (p.Inside ? "where no support can reach inside the hole, so the turns there may droop and a screw may bind."
                            : "and supports there are hard to clear from the turns, so they may droop and a nut may bind."));
        }
        else
        {
            text.Append('.');
        }

        if (found.Teeth is not null)
        {
            text.Append($" Its teeth are narrower than two lines of a {Mm(limits.Nozzle)} mm nozzle, as a thread's of this pitch are: they print as the " +
                        "outline's own lines, so aren't said as thin walls.");
        }

        if (upright)
        {
            text.Append($" Each turn of its {Mm(p.Pitch)} mm pitch is {NumberValue.Format(Math.Round(layers, 1))} layers of {Mm(limits.Layer)} mm" +
                        (layers < 4 ? ", too few to shape it well: print finer layers, or raise its Allowance if a screw binds." : "."));
        }

        text.Append(deep
            ? upright ? $" At this size it usually prints well enough to take a {(p.Inside ? "screw" : "nut")}."
                      : " At this size it usually prints acceptably all the same; printed upright, its flanks lean only 60° from vertical and it prints better."
            : $" At this size its depth, {Mm(depth)} mm, is less than one line of a {Mm(limits.Nozzle)} mm nozzle, so its form may barely print: " +
              (p.Inside ? "tap the hole after printing, or make it a pocket for a heat-set insert." : "run a die over it after printing, or use a metal screw."));
        var note = upright && deep && layers >= 4;
        return new PrintFinding(PrintCheck.Overhangs, "swarf.print-thread", text.ToString()) { Note = note, Region = found.Overhang };
    }

    /// <summary>A nut trap still where its Hole made it on the part checked, and the Hole's name.</summary>
    private sealed record Trap(NutPlace Place, string Name)
    {
        public Vector3 Origin => new((float)Place.Origin.X, (float)Place.Origin.Y, (float)Place.Origin.Z);

        public Vector3 Axis => new((float)Place.Axis.X, (float)Place.Axis.Y, (float)Place.Axis.Z);

        public double Corner => Place.Across / Math.Sqrt(3);

        // Where a point is from the trap: its height along the axis (0 at the hole's start), and how far it is from the axis.
        public (double Height, double Off) Of(Vector3 point)
        {
            var v = point - Origin;
            var h = Vector3.Dot(v, Axis);
            return (h, (v - Axis * h).Length());
        }

        // The heights its bridging layers span, low to high; none for none.
        public (double Low, double High)? Layers => Place.Bridging == Kerf.Swarf.Core.Operations.NutTraps.NoBridging ? null
            : (Math.Min(Place.LayersFrom, Place.LayersTo), Math.Max(Place.LayersFrom, Place.LayersTo));
    }

    /// <summary>
    /// The nut traps on a part checked, by the places their Holes recorded (<see cref="PartValue.NutTraps"/>), kept only where
    /// the pocket is still there as made: its middle and the way to each corner, nine tenths out, are out of the part. A trap
    /// moved or changed by a later step isn't found, and the checks then say what they would of any ceiling. Where Kerf
    /// can't tell whether a point of the pocket is in the part (Kerf 0.10.0: a point grazing a curved face), the trap isn't
    /// taken as there, so its ceiling is checked as any ceiling, and that is said in <paramref name="missed"/>: never a
    /// pocket assumed.
    /// </summary>
    private static List<Trap> Traps(AppState s, Part part, List<string> missed)
    {
        var found = new List<Trap>();
        foreach (var node in s.Graph.EveryNode())
        {
            if (s.ResultOf(node.Id) is not PartValue { NutTraps.Count: > 0 } made)
            {
                continue;
            }

            foreach (var place in made.NutTraps)
            {
                var trap = new Trap(place, node.Name ?? Tree.Label(s.Graph, node.Id));
                var (o, z) = (place.Origin, place.Axis);
                var c = place.Corner;
                var w = (z.Y * c.Z - z.Z * c.Y, z.Z * c.X - z.X * c.Z, z.X * c.Y - z.Y * c.X);
                var h = (place.Top + place.Bottom) / 2;
                Kerf.Geometry.Point3D At(double r, double a) => new(o.X + z.X * h + r * (c.X * Math.Cos(a) + w.Item1 * Math.Sin(a)),
                                                                    o.Y + z.Y * h + r * (c.Y * Math.Cos(a) + w.Item2 * Math.Sin(a)),
                                                                    o.Z + z.Z * h + r * (c.Z * Math.Cos(a) + w.Item3 * Math.Sin(a)));
                bool Inside(Kerf.Geometry.Point3D p) => Kerf.Swarf.Core.Operations.Checks.Decided(q => part.IsInside(q), p);
                try
                {
                    if (!Inside(At(0, 0)) && Enumerable.Range(0, 6).All(k => !Inside(At(0.9 * trap.Corner, k * Math.PI / 3))))
                    {
                        found.Add(trap);
                    }
                }
                catch (Kerf.Swarf.Core.Refused refused) when (refused.Code == Kerf.Swarf.Core.Operations.Checks.Undecided)
                {
                    missed.Add($"Whether the pocket of the nut trap {trap.Name} is still there couldn't be told (Kerf couldn't place a point of it inside or outside the part), " +
                               "so its ceiling is checked as any ceiling, not as the trap's.");
                }
            }
        }

        return found;
    }

    // The trap a region of the part is a ceiling or skin of: within its pocket's corners of its axis, between its pocket's
    // ends and its bridging, a hair either way.
    private static Trap? TrapOf(IReadOnlyList<List<Trap>> traps, PrintRegion r)
    {
        if (r.Item >= traps.Count)
        {
            return null;
        }

        foreach (var trap in traps[r.Item])
        {
            var (h, off) = trap.Of(r.Centre);
            var low = Math.Min(trap.Place.Bottom, trap.Layers?.Low ?? trap.Place.Bottom) - 0.05;
            var high = Math.Max(trap.Place.Top, trap.Layers?.High ?? trap.Place.Top) + 0.05;
            // Its middle within the pocket's corners of the axis (a stepped layer's piece), or the axis through it at its
            // height (a pocket's ceiling with its slot, whose middle is off the axis towards the slot).
            var onAxis = trap.Origin + trap.Axis * (float)h;
            var (min, max) = (r.Box.Min - new Vector3(0.05f), r.Box.Max + new Vector3(0.05f));
            var through = onAxis.X >= min.X && onAxis.X <= max.X && onAxis.Y >= min.Y && onAxis.Y <= max.Y && onAxis.Z >= min.Z && onAxis.Z <= max.Z;
            if ((off <= trap.Corner + 0.1 || through) && h >= low && h <= high)
            {
                return trap;
            }
        }

        return null;
    }

    // Whether Bridging, chosen, would lay its layers at the pocket's end a region is at: from the face, its far end; from the far
    // side or a side, its end towards the hole's face.
    private static bool BridgedHere(Trap trap, PrintRegion r) =>
        Math.Abs(trap.Of(r.Centre).Height - (trap.Place.Entry == Kerf.Swarf.Core.Operations.NutTraps.FromFace ? trap.Place.Bottom : trap.Place.Top)) <= 0.05;

    // Whether, the way up it prints, a trap's pocket lies under its bridging layers (they are its ceiling) rather than over them.
    private static bool PocketBelow(Trap trap, Vector3 down)
    {
        var pocket = (trap.Place.Top + trap.Place.Bottom) / 2;
        var layers = (trap.Place.LayersFrom + trap.Place.LayersTo) / 2;
        return Vector3.Dot(trap.Axis * (float)(pocket - layers), down) > 0;
    }

    // Whether a region is at a trap's bridged end: its bridging layers, the first of them on the pocket's end itself.
    private static bool InLayers(Trap trap, PrintRegion r) =>
        trap.Layers is var (low, high) && trap.Of(r.Centre).Height is var h && h >= low - 0.05 && h <= high + 0.05;

    // The findings in words: the bed's fit, then overhangs and bridges, then thin walls, each in the mesh's order.
    private static PrintReport Report(PrintReport report, PrintFound found, List<IReadOnlyList<string>> names, Printer printer, IReadOnlyList<List<Trap>> traps,
                                      IReadOnlyList<IReadOnlyList<ThreadMark>> marks)
    {
        var limits = printer.Limits;
        var findings = new List<PrintFinding>();
        var size = found.Size;
        if (report.Orientation.DoubtCarrying is { } doubt)
        {
            findings.Add(new PrintFinding(PrintCheck.Bed, "swarf.print-way-up-in-doubt",
                                          $"Which way up is in doubt: {doubt} The checks below take the part as drawn, its Z up, and an export isn't turned."));
        }

        var fit = printer.Bed.Check(new Bounds(Vector3.Zero, size), InWords.Of);
        if (fit.Problem is { } tooBig)
        {
            findings.Add(new PrintFinding(PrintCheck.Bed, "swarf.print-too-big", $"{tooBig}, the way up it prints ({report.Orientation.SaidCarrying})."));
        }
        else if (fit.Note is { } turned)
        {
            findings.Add(new PrintFinding(PrintCheck.Bed, "swarf.print-turned-to-fit", $"{turned}: turn it on the bed in the slicer.") { Note = true });
        }

        if (!found.FlatBase && size.Z > 1e-4f)
        {
            findings.Add(new PrintFinding(PrintCheck.Bed, "swarf.print-no-flat-base",
                                          $"Nothing flat rests on the bed {(report.Orientation.Turned ? "the way up it prints" : "as drawn")}: it stands on an edge or a point, so it may not stick or may tip over. " +
                                          "A flat face down (Put on the bed, on a face's menu), a brim, or supports in the slicer may help."));
        }

        string? BodyOf(PrintRegion r) => r.Item < names.Count && r.Body < names[r.Item].Count ? names[r.Item][r.Body] : null;
        string? ItemOf(PrintRegion r) => r.Item < report.Items.Count ? report.Items[r.Item].Id : null;
        foreach (var r in found.Regions.Where(r => r.Kind is not (PrintRegionKind.ThinWall or PrintRegionKind.SharpEdge)))
        {
            var trap = TrapOf(traps, r);
            var (code, message, note) = r.Kind switch
            {
                // A hole through a ceiling: the lines laid across it are cut into pieces held at one end only, which a bridge's
                // rule alone would call sound (nut traps, 23 November 2026). What to do is true of what it is: a nut trap's own
                // setting where it has none; where its bridging is at the pocket's other end, that; else what anyone can do.
                PrintRegionKind.Bridge or PrintRegionKind.LongBridge when r.Pierced is { } piece => ("swarf.print-bridge-hole",
                    $"A flat ceiling {Mm(r.Figure)} mm across, held at both sides, with a hole through it: " +
                    (r.Kind == PrintRegionKind.Bridge ? $"short enough to bridge (up to {Mm(limits.Bridge)} mm), but " : $"longer than a {Mm(limits.Bridge)} mm bridge, so likely to sag, and ") +
                    $"the hole cuts the lines laid across it into pieces up to {InWords.Figure(piece, NumberValue.Format(Math.Round(piece, 1)), 1)} mm long, held at one end only, which may droop into it; " +
                    (trap is not null && InLayers(trap, r) && trap.Place.Bridging == Kerf.Swarf.Core.Operations.NutTraps.Stepped
                        ? $"these are the stepped bridging layers of {trap.Name}, for an {trap.Place.Nut}: for a nut this large the corners of their square, " +
                          "beyond the round hole, aren't all held at both ends, so print them where your printer bridges well, or support the pocket, or print it " +
                          "open side up"
                        : trap is null || InLayers(trap, r) ? "print it the other way up, or support it"
                        : trap.Place.Bridging == Kerf.Swarf.Core.Operations.NutTraps.NoBridging
                            // Bridging is advised only where it would lay its layers over this end; from the side, printed with
                            // the hole's face down, it would lay them at the other (the second review: a dead end).
                            ? BridgedHere(trap, r)
                                ? $"it is the pocket of {trap.Name}: choose Stepped layers for the Bridging of {trap.Name}, so each line is held at both ends, or print it the other way up"
                                : $"it is the pocket of {trap.Name}, and Bridging lays its layers at the pocket's other end: print it the other way up and choose Stepped " +
                                  $"layers for the Bridging of {trap.Name}, so each line is held at both ends"
                            : $"it is the pocket of {trap.Name}, and the bridging layers are at the other end of the pocket: print it the other way up" +
                              (trap.Place.Entry == Kerf.Swarf.Core.Operations.NutTraps.FromSide ? "" : ", or put the nut in from the other side")) +
                    $", over {Area(r.Area)}.", false),
                PrintRegionKind.Bridge => ("swarf.print-bridge",
                    $"A flat ceiling {Mm(r.Figure)} mm across, held at both sides: a bridge short enough to print across (up to {Mm(limits.Bridge)} mm), over {Area(r.Area)}.", true),
                PrintRegionKind.LongBridge => ("swarf.print-long-bridge",
                    $"A flat ceiling {Mm(r.Figure)} mm across, held at both sides: longer than a {Mm(limits.Bridge)} mm bridge, so it is likely to sag; supports may be needed, over {Area(r.Area)}." +
                    // A large nut's stepped layers: said as theirs, as the guide says they can't keep every bridge in the limit.
                    (trap is not null && trap.Place.Bridging == Kerf.Swarf.Core.Operations.NutTraps.Stepped && InLayers(trap, r)
                        ? $" These are the stepped bridging layers of {trap.Name}, for an {trap.Place.Nut}: for a nut this large they can't keep every bridge to " +
                          $"{Mm(limits.Bridge)} mm, so print them where your printer bridges that far, or support the pocket, or print it open side up."
                        : ""), false),
                _ => ("swarf.print-overhang",
                    $"An overhang of {Area(r.Area)}, up to {Degrees(r.Figure)} from vertical: steeper than {Degrees(limits.Overhang)}, so likely to need supports.", false),
            };
            findings.Add(new PrintFinding(PrintCheck.Overhangs, code, message) { Note = note, Item = ItemOf(r), Body = BodyOf(r), Region = r });
        }

        // Each thread, once, in its own words: its flanks and teeth are said here and nowhere else.
        foreach (var thread in found.Threads.Where(t => t.Overhang is not null || t.Teeth is not null))
        {
            var said = Said(thread, marks[thread.Item][thread.Thread], report.Orientation.Down, limits);
            findings.Add(said with { Item = thread.Item < report.Items.Count ? report.Items[thread.Item].Id : null, Body = thread.Overhang is { } o ? BodyOf(o) : null });
        }

        foreach (var r in found.Regions.Where(r => r.Kind == PrintRegionKind.ThinWall))
        {
            // A flat skin is printed as layers, so a nozzle's lines don't decide it (nut traps' sacrificial layer, 23 November
            // 2026): it prints where it is at least a layer thick. A nut trap's sacrificial layer is judged by the trap's own
            // Layer height, any other by the printer's; within the mesh's tolerance under it, it is said as one layer measured.
            if (r.Flat)
            {
                var skinTrap = TrapOf(traps, r) is { Place.Bridging: Kerf.Swarf.Core.Operations.NutTraps.Sacrificial } t && InLayers(t, r) ? t : null;
                var height = skinTrap?.Place.Layer ?? limits.Layer;
                var whose = skinTrap is null ? $"{Mm(height)} mm, the printer's layer height" : $"{Mm(height)} mm, the Layer height of {skinTrap.Name}";
                var (layer, exactly) = (r.Figure >= height - PrintLimits.WallTolerance, r.Figure >= height);
                // A trap's layer thinner than the printer lays its layers may be left out, whatever the trap says: warned
                // (the second review). What it bridges is what lies under it as printed: the pocket, or the bolt's hole.
                var underThin = skinTrap is not null && r.Figure < limits.Layer - PrintLimits.WallTolerance;
                layer &= !underThin;
                var across = skinTrap is not null && PocketBelow(skinTrap, report.Orientation.Down) ? "the pocket" : "the bolt hole";
                var words = skinTrap is not null
                    ? $"A flat skin {Mm(r.Figure)} mm thick, over about {Area(r.Area)} (one side): the sacrificial layer of {skinTrap.Name}, " +
                      (underThin
                          ? $"one layer at its Layer height, {Mm(height)} mm, but thinner than the printer's layer height, {Mm(limits.Layer)} mm, so a slicer may leave it out: " +
                            $"make the trap's Layer height {Mm(limits.Layer)} mm, the printer's, or the printer's {Mm(height)} mm."
                          : layer
                              ? $"one layer at its Layer height, {Mm(height)} mm: it prints as a bridge across {across}, to drill or push through after printing."
                              : $"thinner than its Layer height, {Mm(height)} mm, so a slicer may leave it out.") +
                      (!underThin && Math.Abs(skinTrap.Place.Layer - limits.Layer) > 1e-9
                          ? $" The printer's layer height here is {Mm(limits.Layer)} mm: if you print at that, make the trap's Layer height the same."
                          : "")
                    : $"A flat skin {Mm(r.Figure)} mm thick, over about {Area(r.Area)} (one side): laid flat, it prints as layers, not as a wall of nozzle lines, and it is " +
                      (exactly ? $"at least one layer ({whose}), so it prints."
                       : layer ? $"one layer as near as the checks measure ({whose}), so it prints."
                       : $"thinner than one layer ({whose}), so a slicer may leave it out.");
                findings.Add(new PrintFinding(PrintCheck.Walls, "swarf.print-flat-skin", words)
                {
                    Note = layer, Item = ItemOf(r), Body = BodyOf(r), Region = r,
                });
                continue;
            }

            findings.Add(new PrintFinding(PrintCheck.Walls, "swarf.print-thin-wall",
                                          $"A wall {Mm(r.Figure)} mm thick, over about {Area(r.Area)} (one side): thinner than {Mm(limits.WallLimit)} mm, so it may not print with a {Mm(limits.Nozzle)} mm nozzle.")
            {
                Item = ItemOf(r), Body = BodyOf(r), Region = r,
            });
        }

        var edges = found.Regions.Where(r => r.Kind == PrintRegionKind.SharpEdge).ToList();
        if (edges.Count > 0)
        {
            findings.Add(new PrintFinding(PrintCheck.Walls, "swarf.print-sharp-edges",
                                          $"{(edges.Count == 1 ? "An edge is" : $"{edges.Count} edges are")} sharper than a {Mm(limits.Nozzle)} mm nozzle's line (a knife edge, a rim or a tip): {(edges.Count == 1 ? "it prints" : "they print")} blunt, which is usually fine.")
            {
                Note = true, Item = ItemOf(edges[0]), Body = BodyOf(edges[0]), Region = edges[0],
            });
        }

        var missed = new List<string>(report.UncheckedCarrying);
        foreach (var (item, body) in found.NotClosed)
        {
            missed.Add($"The walls of {names[item][body]} weren't measured: its surface isn't closed, so its inside can't be told from its outside.");
        }

        // Kerf's warnings of the checks' mesh, every one, in the export's words (SolidMesh.Said): the checks measure that
        // mesh, so a mesh further off than its tolerance is said with what that means for them.
        foreach (var (item, taken) in found.MeshWarnings)
        {
            var called = names[item].Count == 1 ? names[item][0] : "the part";
            foreach (var said in taken.Said(called, $"{Mm(PrintGeometry.MeshTolerance)} mm"))
            {
                missed.Add(said.Code == "swarf.mesh-off-tolerance"
                    ? $"{said.Carrying.Message} The checks measure that mesh, so overhangs and walls there are no closer than it."
                    : $"{said.Carrying.Message} The checks measure that mesh.");
            }
        }

        var (measured, unread) = found.Samples;
        if (unread > 0)
        {
            missed.Add($"{unread.ToString("N0", CultureInfo.InvariantCulture)} of {measured.ToString("N0", CultureInfo.InvariantCulture)} points measured for walls couldn't be read (the ray left along a face); the rest were.");
        }

        if (found.Coarse)
        {
            missed.Add($"The part is large, so its walls were measured every {Mm(found.Spacing)} mm, not every {Mm(limits.WallLimit / 2)} mm: a thin place narrower than {Mm(found.Spacing)} mm may be missed.");
        }

        var leftOut = new List<string>();
        if (found.SmallHoles > 0)
        {
            leftOut.Add($"{(found.SmallHoles == 1 ? "1 round hole" : $"{found.SmallHoles} round holes")} up to Ø{Mm(PrintLimits.SmallHole)} mm, lying flat or tilted, {(found.SmallHoles == 1 ? "isn't" : "aren't")} counted as overhangs: a small whole bore prints as it is, its roof drooping a little.");
        }

        if (found.FirstLayer > 0)
        {
            leftOut.Add($"{(found.FirstLayer == 1 ? "1 face facing down" : $"{found.FirstLayer} faces facing down")} lower than half the first layer " +
                        $"({Mm(printer.Limits.FirstLayer / 2)} mm of {Mm(printer.Limits.FirstLayer)} mm) above the bed {(found.FirstLayer == 1 ? "isn't" : "aren't")} " +
                        $"counted as a ceiling or an overhang: a slicer cuts each layer at its middle, so {(found.FirstLayer == 1 ? "it prints" : "they print")} in the first layer.");
        }

        if (found.OnBed.Count > 0)
        {
            leftOut.Add($"{(found.OnBed.Count == 1 ? "1 face rests" : $"{found.OnBed.Count} faces rest")} on the bed.");
        }

        return report with { Findings = findings, Unchecked = missed, LeftOut = leftOut, Size = size, BedCentre = found.BedCentre, Spacing = found.Spacing };
    }

    /// <summary>
    /// The one note an export of a part with findings carries (a warning, never a refusal: the maker may add supports in the
    /// slicer), naming how many of each, with the first of each kind's figure; none where nothing was found.
    /// </summary>
    public static Notice? Note(PrintReport report)
    {
        var warnings = report.Warnings.ToList();
        if (warnings.Count == 0 && report.Finished)
        {
            return null;
        }

        var said = report.Finished
            ? $"The print checks found {report.Counted}: {string.Join(" ", warnings.Take(3).Select(w => w.Carrying))}{(warnings.Count > 3 ? $" And {warnings.Count - 3} more." : "")}"
            : "The print checks didn't finish, so what this file holds hasn't been checked for printing.";
        return new Notice("swarf.export-print-findings", said)
        {
            Try = "Look at them in Print checks before printing; the slicer's supports can carry an overhang.",
        };
    }

    /// <summary>
    /// The report as the command line and the assistants say it: what was checked and against what, each finding with its
    /// code and figures (a WARNING, or a NOTE), what was left out and why, what the checks don't cover, and the count.
    /// </summary>
    public static string Text(PrintReport report, Func<NodeId, string> named)
    {
        var text = new System.Text.StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Print checks of {named(report.Node)}, {report.Orientation.Said}, {Mm(report.Size.X)} × {Mm(report.Size.Y)} × {Mm(report.Size.Z)} mm.");
        text.AppendLine(CultureInfo.InvariantCulture, $"Against {report.Printer.Describe(report.Unit)}{(report.Printer.Chosen ? "" : " (Swarf's figures: none chosen)")}.");
        if (report.Printer.ProblemIn(report.Unit) is { } problem)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"WARNING {problem} (swarf.print-preferences)");
        }

        if (report.Taken is { } taken)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"NOTE {taken.Message} ({taken.Code})");
        }

        foreach (var f in report.Findings)
        {
            var where = f.Body is { } body ? $" On {body}{(f.Region is { Faces.Count: > 0 } r ? $", {(r.Faces.Count == 1 ? "face" : "faces")} {string.Join(", ", r.Faces)}" : "")}." : "";
            text.AppendLine(CultureInfo.InvariantCulture, $"{(f.Note ? "NOTE" : "WARNING")} {f.Message}{where} ({f.Code})");
        }

        foreach (var line in report.LeftOut)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Left out: {line}");
        }

        foreach (var line in report.Unchecked)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"WARNING {line} (swarf.print-unchecked)");
        }

        foreach (var warned in report.KerfWarned)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"WARNING Kerf warned in the checks: {warned.Text} ({warned.Code})");
        }

        text.AppendLine(NotCovered);
        text.Append(report.Finished ? $"Found {report.Counted}." : "Not finished: what it didn't reach isn't known.");
        return InWords.In(text.ToString(), report.Unit);
    }

    /// <summary>A length as the checks say it: 0.5, 12.3.</summary>
    public static string Mm(double value) => InWords.Figure(value, NumberValue.Format(Math.Round(value, Math.Abs(value) >= 10 ? 1 : 2)), Math.Abs(value) >= 10 ? 1 : 2);

    /// <summary>An area: "184 mm²".</summary>
    public static string Area(double value) => $"{InWords.Figure(value, NumberValue.Format(Math.Round(value, value >= 10 ? 0 : 1)), value >= 10 ? 0 : 1)} mm²";

    /// <summary>An angle from vertical: "62°".</summary>
    public static string Degrees(double value) => $"{NumberValue.Format(Math.Round(value))}°";
}
