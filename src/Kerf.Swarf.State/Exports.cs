using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Face = Kerf.Topology.Face;

namespace Kerf.Swarf.State;

/// <summary>
/// What an export takes, worked out from a state in one place for every way Swarf exports (the app, the command line,
/// the assistants' tool), so that each writes the same file and says the same things. The simple case asks nothing: a
/// mesh of the model, every body of it shown in the view, each named as the view's list of bodies names it.
/// </summary>
public static class Exports
{
    /// <summary>
    /// The node a format's export takes: the one given; else the selected node, where its result is one the format takes
    /// (release-0.1.0.md, B7), what a node that is off hands on counting as its own; else the model, by the one rule
    /// (<see cref="GraphResult"/>: its last node, passing over what is off with nothing to hand on). Null for an empty graph.
    /// </summary>
    public static NodeId? NodeFor(AppState s, ShapeFormat format, NodeId? given = null)
    {
        if (given is not null)
        {
            return given;
        }

        if (s.SelectedNode is { } selected && OffValue.Shown(s.ResultOf(selected.Id)) switch
            {
                PartValue => !ShapeExport.IsOutline(format),
                SketchValue => format is ShapeFormat.Step or ShapeFormat.Svg or ShapeFormat.Dxf,
                ListValue or GroupValue => Shown.WholeOf(s, selected.Id) is not null,
                _ => false,
            })
        {
            return selected.Id;
        }

        // A sketch selected that is off with nothing to hand on is the one an outline is of: refused, saying so, never
        // another node's outline in its place.
        if (ShapeExport.IsOutline(format) && s.SelectedNode is { Operation: Flow.Sketch } off && s.ResultOf(off.Id) is OffValue { Passed: null })
        {
            return off.Id;
        }

        return GraphResult.Of(s)?.Id;
    }

    // The node whose body a node's result is: itself; or, for a node that is off handing a part on (D2, "Suppress"), the
    // node it hands on, and so on up, so a body is named for what made it, never for a step that is switched off.
    private static NodeId Maker(AppState s, NodeId id)
    {
        for (var guard = 0; guard < 256 && s.ResultOf(id) is OffValue { Passed: not null } && s.Graph.Find(id)?.Node is { } off &&
                            HandingOn.BaseOf(s.Graph, Core.Operations.Registry.Default, off) is { } @base &&
                            HandingOn.Resolve(s.Graph, @base.Reference) is { Left.Count: 0 } reached; guard++)
        {
            id = reached.Target;
        }

        return id;
    }

    // What is suppressed, said first with every export (D2, "Suppress"): a model with steps off is never taken for the whole.
    private static IReadOnlyList<Notice> Suppressed(AppState s) =>
        HandingOn.Said(s.Graph, id => Telling.Name(s.Graph, id)) is { } off ? [off] : [];

    /// <summary>
    /// The node a format's export (and the print checks, which check what is exported) takes, how messages name it, its
    /// whole shape, and the items it is drawn as: a list's or a group's shapes each with its own node, or the node's result
    /// alone, named for what made it. Throws <see cref="ShapeExportException"/>, saying why, where there's none.
    /// </summary>
    public static (NodeId Id, string What, ModelShape Shape, IReadOnlyList<ShownItem> Items) Items(AppState s, ShapeFormat format, NodeId? node = null)
    {
        if (NodeFor(s, format, node) is not { } id)
        {
            throw new ShapeExportException("The graph has no nodes, so there's nothing to export.", "swarf.export-nothing");
        }

        if (s.Graph.Find(id) is not { Function: null })
        {
            throw new ShapeExportException("That node isn't in the graph's nodes, so there's nothing to export.", "swarf.export-nothing");
        }

        // A list or a group: its shapes together, each with its own node, as the view shows them.
        if (Shown.WholeOf(s, id) is { } whole)
        {
            return (id, $"What {Tree.Label(s.Graph, id)} shows", whole.Shape,
                    whole.IsWhole ? whole.Items : [new ShownItem(whole.Node.Value, whole.Node, whole.Shape)]);
        }

        var (what, shape) = ShapeExport.Of(s.Graph, s.Results, format, id);
        return (id, what, shape, [new ShownItem(id.Value, Maker(s, id), shape)]);
    }

    /// <summary>
    /// What a mesh or STEP export of a state writes (<see cref="ExportTarget"/>): the node's result, or a list's or a
    /// group's shapes together as the view shows them (C8), and its bodies. **What is shown is what is exported:** a body
    /// hidden in the view (its eye off) is left out, said in the file's notes, unless <paramref name="withHidden"/>. A
    /// body is named as the view's list of bodies names it; where several are written and one has no name of its own (its
    /// node isn't named), that is said, since a slicer will list it by its place. Throws
    /// <see cref="ShapeExportException"/>, saying why, where there's nothing the format takes.
    /// </summary>
    public static ExportTarget Target(AppState s, ShapeFormat format, NodeId? node = null, bool withHidden = false)
    {
        var (id, what, shape, items) = Items(s, format, node);
        if (shape is not Part)
        {
            return new ExportTarget(id, what, shape, []) { Notes = Suppressed(s) };
        }

        // The bodies hidden in the view, by the solids themselves: the view's own list, for the same results.
        var hidden = withHidden ? [] : Bodies.Of(s, Shown.For(s)).Bodies.Where(b => b.Hidden).Select(b => b.Solid).ToList();
        var bodies = new List<ExportBody>();
        var left = new List<string>();
        var unnamed = new List<string>();
        foreach (var item in items.Where(i => i.Shape is Part))
        {
            // A name of nothing but spaces is no name: the body is called by its place, as an unnamed one is.
            var own = item.Node is { } n && s.Graph.Find(n)?.Node.Name is { } given && !string.IsNullOrWhiteSpace(given) ? given : null;
            var label = own ?? (item.Node is { } m && s.Graph.Find(m) is not null ? Tree.Label(s.Graph, m) : item.Id);
            var map = BodyMap.Of(item.Shape);
            var named = item.Node is { } of ? ShapeExport.FileNames(s.ResultOf(of), item.Shape) : [];
            for (var i = 0; i < map.Count; i++)
            {
                var name = ShapeExport.BodyName(label, i, map.Count, named.Count == map.Count ? named[i] : null);
                if (hidden.Any(h => h.IsSame(map.Solids[i])))
                {
                    left.Add(name);
                    continue;
                }

                // A lone body with no name of its own is left unnamed: a slicer names it after the file.
                bodies.Add(new ExportBody(own is null && map.Count == 1 && items.Count == 1 ? null : name, map.Solids[i]));
                if (own is null)
                {
                    unnamed.Add(name);
                }
            }
        }

        var notes = new List<Notice>(Suppressed(s));
        if (left.Count > 0)
        {
            notes.Add(new Notice("swarf.export-hidden-left-out",
                                 $"{Count(left.Count, "body")} hidden in the view {(left.Count == 1 ? "was" : "were")} left out ({string.Join(", ", left)}): what is shown is what is exported.")
            {
                Try = "Export again with the hidden bodies, or show them (their eyes, or Show all) first.",
            });
        }

        if (unnamed.Count > 0 && bodies.Count > 1 && format == ShapeFormat.ThreeMf)
        {
            notes.Add(new Notice("swarf.export-body-unnamed",
                                 $"{Count(unnamed.Count, "body")} {(unnamed.Count == 1 ? "has" : "have")} no name of {(unnamed.Count == 1 ? "its" : "their")} own, so a slicer lists {(unnamed.Count == 1 ? "it" : "them")} by place: {string.Join(", ", unnamed)}.")
            {
                Try = "Name the node that makes each body (F2, or its name in the inspector), and the slicer lists it by that name.",
            });
        }

        // Turned the way up it prints, where the document says so (draft 27): the orientation the print checks used, so
        // the slicer gets the part the way up it was checked. About the origin: every slicer drops a part onto its bed.
        var print = s.Graph.Settings.Print;
        if (print.TurnExports && PrintGeometry.TurningExactly(print.Down) is var (axis, degrees))
        {
            var turn = new Axis(Kerf.Geometry.Point3D.Origin, axis);
            bodies = [.. bodies.Select(b => b with { Solid = b.Solid.Rotate(turn, degrees) })];
            notes.Add(new Notice("swarf.export-turned-for-print",
                                 $"Turned for printing: {print.Said}, as the document's print orientation says, so the slicer gets it the way up it was checked.")
            {
                Try = "To export it as drawn, turn off Turn exports for printing (select nothing, then Print orientation), or put the model's own −Z back on the bed.",
            });
            return new ExportTarget(id, what, shape, bodies) { Notes = notes, Partial = true };
        }

        return new ExportTarget(id, what, shape, bodies) { Notes = notes, Partial = left.Count > 0 };
    }

    /// <summary>
    /// Writes a state's export: a mesh or STEP (<see cref="Target"/>), or an outline (<see cref="Outline"/>) as SVG or
    /// DXF. The same function for the app, the command line and the assistants, so the same state writes the same bytes.
    /// </summary>
    /// <param name="printer">The maker's printer, to run the print checks against and say their findings with the file,
    /// once (a warning, never a refusal: supports can be added in the slicer); none, not checked. The app, the command line
    /// and the assistants each pass the maker's (<see cref="Printer.Load"/>), so the same file says the same.</param>
    public static ShapeFile Write(AppState s, ShapeFormat format, NodeId? node = null, bool withHidden = false, int? face = null,
                                  IProgress<ExportProgress>? progress = null, CancellationToken cancellationToken = default, Printer? printer = null)
    {
        if (ShapeExport.IsOutline(format))
        {
            var (outline, of) = Outline(s, node, face);
            return Outlines.Write(outline, of, format, s.Graph.Settings.Export, cancellationToken);
        }

        var target = Target(s, format, node, withHidden);
        if (printer is not null && target.Shape is Part && PrintNote(s, printer, target.Node, withHidden, cancellationToken) is { } note)
        {
            target = target with { Notes = [.. target.Notes, note] };
        }

        return ShapeExport.Write(target, format, s.Graph.Settings.Export, progress, cancellationToken);
    }

    // The print checks' one note for an export (PrintChecks.Note), or why the part couldn't be checked: never left unsaid.
    private static Notice? PrintNote(AppState s, Printer printer, NodeId node, bool withHidden, CancellationToken cancellationToken)
    {
        try
        {
            return PrintChecks.Note(PrintChecks.Run(s, printer, node, withHidden, cancellationToken: cancellationToken));
        }
        catch (PrintCheckException e)
        {
            return new Notice("swarf.export-print-unchecked", $"The print checks couldn't be run on it: {e.Message}");
        }
    }

    /// <summary>
    /// The flat outline an SVG or DXF export writes: one face picked in the view, where exactly one is and it is flat
    /// (seen from outside the part, its holes with it); else a face of a node's result given by number (the command
    /// line's and the assistants' way); else the sketch selected or given (its own plane, its construction left out, said).
    /// Throws <see cref="ShapeExportException"/>, saying why, where there's no such thing or the face isn't flat.
    /// </summary>
    public static (Outline Outline, NodeId Node) Outline(AppState s, NodeId? node = null, int? face = null)
    {
        var settings = s.Graph.Settings.Export;
        if (face is null && node is null && PickedFace(s) is var (pickedNode, picked, label))
        {
            var flat = Flat(picked, label, settings);
            return (flat with { Notes = [.. Suppressed(s), .. flat.Notes] }, pickedNode);
        }

        var id = node ?? NodeFor(s, ShapeFormat.Svg)
                 ?? throw new ShapeExportException("The graph has no nodes, so there's nothing to export.", "swarf.export-nothing");
        var name = Telling.Name(s.Graph, id);
        // A sketch that is off (D2, "Suppress"): one handing a sketch on is exported as what the view shows, what it hands
        // on; one with nothing to hand on (a suppressed Sketch, or one off with something) is refused, saying why.
        if (s.ResultOf(id) is OffValue { Passed: null } nothing)
        {
            throw new ShapeExportException($"{Suppressing.Words(s.Graph, id, nothing)}, and hands nothing on, so it has no outline to export. Switch it back on, or export another.",
                                           "swarf.export-nothing");
        }

        var value = OffValue.Shown(s.ResultOf(id));
        if (face is { } number)
        {
            var shape = Shown.ShapeOf(value) ?? throw NotOutline($"{name} gives no shape with faces");
            var faces = shape.Faces();
            if (number < 0 || number >= faces.Count)
            {
                throw new ShapeExportException($"{name} has no face {number}: it has {faces.Count}, numbered from 0.", "swarf.export-nothing");
            }

            var numbered = Flat(faces[number], $"face {number} of {name}", settings);
            return (numbered with { Notes = [.. Suppressed(s), .. numbered.Notes] }, id);
        }

        if (value is not SketchValue sketch)
        {
            throw value switch
            {
                null => new ShapeExportException($"{name} is still being worked out; try again when it's done.", "swarf.export-not-ready"),
                ErrorValue e => new ShapeExportException($"{name} failed: {e.Message}", "swarf.export-node-failed"),
                _ => NotOutline($"{name} is {value.Summary}"),
            };
        }

        var outline = Outlines.Of(sketch.Sketch, sketch.Frame ?? Plane.XY, $"The sketch {name}", settings);
        var notes = new List<Notice>([.. Suppressed(s), .. outline.Notes]);
        if (s.Graph.Find(id)?.Node is { Operation: Flow.Sketch } sketchNode)
        {
            var construction = Core.Sketching.SketchNodes.NodesOf(sketchNode)
                                   .Count(n => n.Arguments.GetValueOrDefault("construction") is Literal { Value: BooleanValue { Boolean: true } });
            if (construction > 0)
            {
                notes.Add(new Notice("swarf.export-construction-left-out",
                                     $"The sketch's construction geometry ({Count(construction, "entity", "entities")}) is left out: it helps place the rest, and isn't to be cut."));
            }
        }

        var points = Holes.PointsOf(sketch.Sketch).Count;
        if (points > 0)
        {
            notes.Add(new Notice("swarf.export-points-left-out",
                                 $"The sketch's {Count(points, "point")} (where holes go) {(points == 1 ? "is" : "are")} left out: a point has no line to cut."));
        }

        return (outline with { Notes = notes }, id);
    }

    // One face picked in the view, of a shape shown: the node it is of, the face, and how it is called.
    private static (NodeId Node, Face Face, string Label)? PickedFace(AppState s)
    {
        var faces = s.Picked.Where(p => p.Kind == ElementKind.Face).ToList();
        if (faces.Count != 1 || Shown.For(s) is not { } shown)
        {
            return null;
        }

        var pick = faces[0];
        var items = shown.IsWhole ? shown.Items : [new ShownItem(shown.Node.Value, shown.Node, shown.Shape)];
        if (items.FirstOrDefault(i => i.Id == pick.Item) is not { Node: { } node } item || item.Shape.Faces() is not { } all || pick.Index >= all.Count)
        {
            return null;
        }

        return (node, all[pick.Index], $"The face picked ({Telling.Name(s.Graph, node)}'s face {pick.Index})");
    }

    // A face as an outline, in its own plane seen from outside the part; a face that isn't flat is refused.
    private static Outline Flat(Face face, string label, ExportSettings settings)
    {
        if (face.IsPlanar is null)
        {
            throw new ShapeExportException($"{label} isn't flat ({face.GeomType.ToString().ToLowerInvariant()}), so it has no true-size outline.",
                                           "swarf.export-face-not-flat")
            {
                Try = "Pick a flat face, or make a sketch on one and export the sketch.",
            };
        }

        return Outlines.Of(face, new Plane(face), label, settings);
    }

    private static ShapeExportException NotOutline(string why) =>
        new($"{why}; SVG and DXF are written from a sketch or a flat face.", "swarf.export-not-a-sketch")
        {
            Try = "Select a sketch, or pick one flat face of the model, and export again.",
        };

    private static string Count(int n, string one, string? many = null) => n == 1 ? $"1 {one}" : $"{n} {many ?? (one == "body" ? "bodies" : one + "s")}";
}
