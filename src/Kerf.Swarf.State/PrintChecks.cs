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
    /// <summary>The graph checked, so a report of another graph (one edited since) is known to be out of date.</summary>
    public Graph? Graph { get; init; }

    /// <summary>The bodies hidden in the view when checked (what is checked is what is shown).</summary>
    public IReadOnlyList<HiddenBody> Hidden { get; init; } = [];

    /// <summary>The items checked, by their ids in the view, with the shape of each, so a report is shown only on the
    /// shapes it was made of.</summary>
    public IReadOnlyList<ShownItem> Items { get; init; } = [];

    /// <summary>Whether every check ran to its end.</summary>
    public bool Finished { get; init; } = true;

    /// <summary>What the checks didn't cover and couldn't, said beside the findings: a mesh, a body not closed, points
    /// that couldn't be read, a spacing coarser than asked.</summary>
    public IReadOnlyList<string> Unchecked { get; init; } = [];

    /// <summary>What was left out of the overhangs by rule (small round holes, the faces on the bed), said.</summary>
    public IReadOnlyList<string> LeftOut { get; init; } = [];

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
            var over = Warnings.Count(f => f.Check == PrintCheck.Overhangs);
            var walls = Warnings.Count(f => f.Check == PrintCheck.Walls);
            if (bed > 0)
            {
                parts.Add(bed == 1 ? "1 about the bed" : $"{bed} about the bed");
            }

            if (over > 0)
            {
                parts.Add(over == 1 ? "1 overhang" : $"{over} overhangs");
            }

            if (walls > 0)
            {
                parts.Add(walls == 1 ? "1 thin wall" : $"{walls} thin walls");
            }

            return parts.Count == 0 ? "nothing to look at" : string.Join(parts.Count == 2 ? " and " : ", ", parts);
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
    public const string NotCovered = "Not checked: warping, how well the first layer sticks, stringing, the fit between mating parts, " +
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
        // An imported mesh is triangles, never a solid (C28): its slopes could be read from them, but not its inside from
        // its outside where it isn't sound, and Swarf checks what it can measure truly. Said, with the way to a solid.
        if ((node ?? Exports.NodeFor(s, ShapeFormat.ThreeMf)) is { } at && OffValue.Shown(s.ResultOf(at)) is MeshValue)
        {
            throw new PrintCheckException($"{Tree.Label(s.Graph, at)} is an imported mesh, and Swarf checks overhangs and walls on solids: they are measured from the true surface. " +
                                          "Mesh to solid makes a sound mesh of up to 20,000 triangles one; or check it in the slicer.", "swarf.print-mesh");
        }

        var (id, what, whole, items) = Exports.Items(s, ShapeFormat.ThreeMf, node);
        // Which way up, from the face chosen for the bed found on the part now: as drawn while it is in doubt, said.
        var orientation = PrintFace.Of(s, id, whole);
        var report = new PrintReport(id, what, orientation, printer, []) { Graph = s.Graph, Items = items, Hidden = withHidden ? [] : s.View.HiddenBodies };
        if (items.Any(i => i.Shape is not Part))
        {
            // A sketch or curves: nothing to print, so nothing to check; an export would refuse the same.
            throw new ShapeExportException($"{what} is no solid, so there's nothing to print or check.", "swarf.export-not-a-solid");
        }

        // The bodies the view shows, by the solids themselves, as an export leaves the hidden ones out.
        var hidden = withHidden ? [] : Bodies.Of(s, Shown.For(s)).Bodies.Where(b => b.Hidden).Select(b => b.Solid).ToList();
        var checkedItems = new List<PrintItem>();
        var names = new List<IReadOnlyList<string>>();
        var left = 0;
        foreach (var item in items)
        {
            var map = BodyMap.Of(item.Shape);
            var label = item.Node is { } n && s.Graph.Find(n) is not null ? Tree.Label(s.Graph, n) : item.Id;
            var kept = new List<int>();
            for (var i = 0; i < map.Count; i++)
            {
                if (hidden.Any(h => h.IsSame(map.Solids[i])))
                {
                    left++;
                }
                else
                {
                    kept.Add(i);
                }
            }

            checkedItems.Add(new PrintItem(item.Shape, kept));
            names.Add([.. Enumerable.Range(0, map.Count).Select(i => ShapeExport.BodyName(label, i, map.Count))]);
        }

        if (checkedItems.All(i => i.Bodies.Count == 0))
        {
            throw new ShapeExportException($"Every body of {what} is hidden in the view, so there's nothing to check.", "swarf.export-all-hidden")
            {
                Try = "Show a body (its eye in the list of bodies, or Show all) and check again.",
            };
        }

        var missed = new List<string>();
        if (left > 0)
        {
            missed.Add($"{(left == 1 ? "1 body" : $"{left} bodies")} hidden in the view {(left == 1 ? "isn't" : "aren't")} checked: what is shown is what is checked, as it is what is exported.");
        }

        var found = PrintGeometry.Check(checkedItems, orientation.Down, printer.Limits, walls: true, progress, cancellationToken);
        return Report(report with { Unchecked = missed }, found, names, printer);
    }

    // The findings in words: the bed's fit, then overhangs and bridges, then thin walls, each in the mesh's order.
    private static PrintReport Report(PrintReport report, PrintFound found, List<IReadOnlyList<string>> names, Printer printer)
    {
        var limits = printer.Limits;
        var findings = new List<PrintFinding>();
        var size = found.Size;
        if (report.Orientation.Doubt is { } doubt)
        {
            findings.Add(new PrintFinding(PrintCheck.Bed, "swarf.print-way-up-in-doubt",
                                          $"Which way up is in doubt: {doubt} The checks below take the part as drawn, its Z up, and an export isn't turned."));
        }

        var fit = printer.Bed.Check(new Bounds(Vector3.Zero, size));
        if (fit.Problem is { } tooBig)
        {
            findings.Add(new PrintFinding(PrintCheck.Bed, "swarf.print-too-big", $"{tooBig}, the way up it prints ({report.Orientation.Said})."));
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
            var (code, message, note) = r.Kind switch
            {
                // A hole through a ceiling: the lines laid beside it end at its edge, held at one end only, which a bridge's
                // rule alone would call sound (nut traps, 23 November 2026).
                PrintRegionKind.Bridge or PrintRegionKind.LongBridge when r.Pierced is { } hole => ("swarf.print-bridge-hole",
                    $"A flat ceiling {Mm(r.Figure)} mm across, held at both sides, with a hole {Mm(hole)} mm across through it: " +
                    (r.Kind == PrintRegionKind.Bridge ? $"short enough to bridge (up to {Mm(limits.Bridge)} mm), " : $"longer than a {Mm(limits.Bridge)} mm bridge, so likely to sag, and ") +
                    "the lines laid beside the hole end at its edge, held at one end only, so they may droop into it; stepped bridging layers (a slot, then a " +
                    $"square, then the hole) avoid that, over {Area(r.Area)}.", false),
                PrintRegionKind.Bridge => ("swarf.print-bridge",
                    $"A flat ceiling {Mm(r.Figure)} mm across, held at both sides: a bridge short enough to print across (up to {Mm(limits.Bridge)} mm), over {Area(r.Area)}.", true),
                PrintRegionKind.LongBridge => ("swarf.print-long-bridge",
                    $"A flat ceiling {Mm(r.Figure)} mm across, held at both sides: longer than a {Mm(limits.Bridge)} mm bridge, so it is likely to sag; supports may be needed, over {Area(r.Area)}.", false),
                _ => ("swarf.print-overhang",
                    $"An overhang of {Area(r.Area)}, up to {Degrees(r.Figure)} from vertical: steeper than {Degrees(limits.Overhang)}, so likely to need supports.", false),
            };
            findings.Add(new PrintFinding(PrintCheck.Overhangs, code, message) { Note = note, Item = ItemOf(r), Body = BodyOf(r), Region = r });
        }

        foreach (var r in found.Regions.Where(r => r.Kind == PrintRegionKind.ThinWall))
        {
            // A flat skin is printed as layers, so a nozzle's lines don't decide it (nut traps' sacrificial layer, 23 November
            // 2026): it prints where it is at least a layer thick, the first layer's height standing for a layer's.
            if (r.Flat)
            {
                var layer = r.Figure >= limits.FirstLayer - PrintLimits.WallTolerance;
                findings.Add(new PrintFinding(PrintCheck.Walls, "swarf.print-flat-skin",
                                              $"A flat skin {Mm(r.Figure)} mm thick, over about {Area(r.Area)} (one side): laid flat, it prints as layers, not as a wall " +
                                              (layer ? $"of nozzle lines, and it is at least one layer ({Mm(limits.FirstLayer)} mm, the first layer's height), so it prints."
                                                     : $"of nozzle lines, and it is thinner than one layer ({Mm(limits.FirstLayer)} mm, the first layer's height), so a slicer may leave it out."))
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

        var missed = new List<string>(report.Unchecked);
        foreach (var (item, body) in found.NotClosed)
        {
            missed.Add($"The walls of {names[item][body]} weren't measured: its surface isn't closed, so its inside can't be told from its outside.");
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
            ? $"The print checks found {report.Counted}: {string.Join(" ", warnings.Take(3).Select(w => w.Said))}{(warnings.Count > 3 ? $" And {warnings.Count - 3} more." : "")}"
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
        text.AppendLine(CultureInfo.InvariantCulture, $"Against {report.Printer.Describe()}{(report.Printer.Chosen ? "" : " (Swarf's figures: none chosen)")}.");
        if (report.Printer.Problem is { } problem)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"WARNING {problem} (swarf.print-preferences)");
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

        text.AppendLine(NotCovered);
        text.Append(report.Finished ? $"Found {report.Counted}." : "Not finished: what it didn't reach isn't known.");
        return text.ToString();
    }

    /// <summary>A length as the checks say it: 0.5, 12.3.</summary>
    public static string Mm(double value) => NumberValue.Format(Math.Round(value, Math.Abs(value) >= 10 ? 1 : 2));

    /// <summary>An area: "184 mm²".</summary>
    public static string Area(double value) => $"{NumberValue.Format(Math.Round(value, value >= 10 ? 0 : 1))} mm²";

    /// <summary>An angle from vertical: "62°".</summary>
    public static string Degrees(double value) => $"{NumberValue.Format(Math.Round(value))}°";
}
