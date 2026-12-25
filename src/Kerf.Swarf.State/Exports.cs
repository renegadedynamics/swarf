using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Geometry;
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
    /// (release-0.1.0.md, B7), what a node that is off hands on counting as its own, and **refused where it isn't**, saying
    /// why and how to export the model, never another node's in its place (the owner's ruling of 6 December 2026, C27);
    /// else, with nothing selected, the model, by the one rule (<see cref="ModelTaken.For"/>: the model's end, as the view
    /// shows it; the graph's result where no node gives a part, or for an outline where it is a sketch). Null for an empty
    /// graph. <paramref name="needs"/> says what a check needs where a check takes it ("the print checks need a solid"),
    /// in place of the format's needs.
    /// </summary>
    public static NodeId? NodeFor(AppState s, ShapeFormat format, NodeId? given = null, string? needs = null) => Chosen(s, format, given, needs).Id;

    /// <summary>
    /// What is said where a format's export (or a check of what it takes) took the model, with no node given and none
    /// selected, and the model isn't the graph's last node (<see cref="ModelTaken.Said"/>); null otherwise.
    /// </summary>
    public static Notice? Taken(AppState s, ShapeFormat format, NodeId? given = null) =>
        Chosen(s, format, given, null) is { Model: true, Id: { } id } ? ModelTaken.Said(s, id) : null;

    // The node taken (NodeFor), and whether it is the model, taken with no node given or selected.
    private static (NodeId? Id, bool Model) Chosen(AppState s, ShapeFormat format, NodeId? given, string? needs)
    {
        if (given is not null)
        {
            return (given, false);
        }

        if (s.SelectedNode is not { } selected)
        {
            return (ModelTaken.For(s, format)?.Id, true);
        }

        if (OffValue.Shown(s.ResultOf(selected.Id)) switch
            {
                PartValue => !ShapeExport.IsOutline(format),
                SketchValue => ShapeExport.IsExact(format) || ShapeExport.IsOutline(format),
                // A mesh selected is what a mesh format writes, and what a STEP or a BREP writes as its solid or refuses,
                // saying so: never another node's.
                MeshValue => !ShapeExport.IsOutline(format),
                // An exact file holds a surface; a mesh for a slicer or a viewer is of what has a volume (NotTaken says so).
                SurfaceValue => ShapeExport.IsExact(format),
                AssemblyValue => !ShapeExport.IsOutline(format),
                ListValue or GroupValue => Shown.WholeOf(s, selected.Id) is not null,
                _ => false,
            })
        {
            return (selected.Id, false);
        }

        // A sketch selected that is off with nothing to hand on is the one an outline is of: refused, saying so, never
        // another node's outline in its place.
        if (ShapeExport.IsOutline(format) && selected is { Operation: Flow.Sketch } && s.ResultOf(selected.Id) is OffValue { Passed: null })
        {
            return (selected.Id, false);
        }

        throw NotTaken(s, format, selected, needs);
    }

    // A node selected that the format (or the check) can't take: refused, naming it, saying what it is and how to export
    // the model, never another node's written in its place (the owner's ruling of 6 December 2026, C27).
    private static ShapeExportException NotTaken(AppState s, ShapeFormat format, Node selected, string? needs)
    {
        var name = ModelTaken.Named(s, selected.Id);
        var outline = ShapeExport.IsOutline(format);
        var result = s.ResultOf(selected.Id);
        var model = outline ? "Select a sketch, or pick one flat face, and export again; to export the model, clear the selection (Esc)."
            : "Clear the selection (Esc) to export the model, or select a part.";
        if (s.Graph.Find(selected.Id) is { Function: not null })
        {
            return new ShapeExportException($"The selected node, {name}, is in a function's body, which has no result of its own to export.",
                                            "swarf.export-nothing") { Try = model };
        }

        var needed = needs ?? (outline ? $"an {ShapeExport.TypeName(format)} is written from a sketch or a flat face"
                                   : $"{ShapeExport.TypeName(format)} needs a solid{(ShapeExport.IsExact(format) ? " or a sketch" : "")}");
        var (said, code) = OffValue.Shown(result) switch
        {
            null when result is OffValue => ("is off and hands nothing on, so there's nothing of it to export", "swarf.export-nothing"),
            null => ("is still being worked out; try again when it's done", "swarf.export-not-ready"),
            ErrorValue e => ($"failed: {e.Carrying.Message}", "swarf.export-node-failed"),
            SurfaceValue when needs is null && ShapeExport.IsMesh(format) => (ShapeExport.SurfaceRefused(format), ShapeExport.SurfaceNotWritten),
            var v => ($"is {Kind(v, s.Graph.Settings)}; {needed}", outline ? "swarf.export-not-a-sketch" : "swarf.export-not-a-solid"),
        };
        return new ShapeExportException($"The selected node, {name}, {said}.", code)
        {
            Try = code == ShapeExport.SurfaceNotWritten ? ShapeExport.InsteadOfSurface
                : OffValue.Shown(result) is PlacedValue && !outline ? "Select the assembly to have it with the rest, or the part's shape to have it alone." : model,
        };
    }

    // What a value is, as a refusal says it: "a sketch", "a solid", "10 mm".
    private static string Kind(Value value, Settings settings) => value switch
    {
        SketchValue => "a sketch",
        PartValue => "a solid",
        MeshValue => "an imported mesh",
        CurveValue => "a curve",
        SurfaceValue => "a surface",
        PlaneValue => "a plane",
        AxisValue => "an axis",
        AssemblyValue => "an assembly",
        PlacedValue => "a part of an assembly",
        BillValue => "a bill of materials",
        JointFrameValue => "a joint's frame",
        JointValue => "a joint",
        ListValue => "a list with nothing in it to export",
        GroupValue => "a group with nothing in it to export",
        _ => settings.Show(value),
    };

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

    // A warning as serious as an error on what is exported (a check of its own that met a bug in Kerf): said in the file's
    // notes, as seriously, so the file is never taken for a checked part (the owner's ruling of 1 December 2026).
    private static IEnumerable<Notice> Grave(AppState s, NodeId node) => GraveWarnings.On(s, node);

    // What is suppressed, said first with every export (D2, "Suppress"): a model with steps off is never taken for the whole.
    private static IReadOnlyList<Notice> Suppressed(AppState s) =>
        HandingOn.Said(s.Graph, id => Telling.Name(s.Graph, id)) is { } off ? [off] : [];

    /// <summary>
    /// The bodies hidden in the view of what a format's export takes, as the view draws that node selected: the node
    /// given, selected, or the model's end, whichever node the view shows now (the end may be ghosted behind a sketch
    /// begun after it, every body of it drawn, as the ghost never hides one). So a body the maker hid is never written
    /// unsaid (<see cref="ModelTaken"/>).
    /// </summary>
    public static IEnumerable<Body> Hidden(AppState s, ShapeFormat format, NodeId? node = null)
    {
        var seen = Chosen(s, format, node, null).Id is { } id ? s with { Selected = id } : s;
        return Bodies.Of(seen, Shown.For(seen)).Bodies.Where(b => b.Hidden);
    }

    /// <summary>Whether a body of an item is one of the hidden: the same solid in the same item, as two items may show the very
    /// same shape (a sketch, and a step switched off that hands it on), each with its own eye. Where the view drew it under
    /// another item than the export has, the solid alone tells.</summary>
    public static bool IsHidden(IReadOnlyList<Body> hidden, IReadOnlyList<ShownItem> items, ShownItem item, Kerf.Topology.Shape solid) =>
        hidden.Any(h => h.Solid.IsSame(solid) && (h.Item == item.Id || items.All(i => i.Id != h.Item)));

    /// <summary>
    /// The node a format's export (and the print checks, which check what is exported) takes, how messages name it, its
    /// whole shape, and the items it is drawn as: a list's or a group's shapes each with its own node, or the node's result
    /// alone, named for what made it. Throws <see cref="ShapeExportException"/>, saying why, where there's none.
    /// </summary>
    public static (NodeId Id, string What, ModelShape Shape, IReadOnlyList<ShownItem> Items) Items(AppState s, ShapeFormat format, NodeId? node = null,
                                                                                                   string? needs = null)
    {
        if (NodeFor(s, format, node, needs) is not { } id)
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
            // A group showing one shape is exported as that shape, said as the node itself: what it writes and why it
            // refuses read as they would for its shape node, but for the subject, so a group made round a part changes
            // nothing an export says of it.
            if (!whole.IsWhole && s.Graph.Find(id)?.Node.Operation == Flow.Group && whole.Node != id)
            {
                var (said, single) = ShapeExport.Of(s.Graph, s.Results, format, whole.Node, ShapeExport.What(s.Graph, id, s.Results));
                return (id, said, single, [new ShownItem(whole.Node.Value, Maker(s, whole.Node), single)]);
            }


            // Each body named for the node that made it, never for a step switched off (a group's or a list's too).
            return (id, $"What {Tree.Label(s.Graph, id)} shows", Exported(whole),
                    whole.IsWhole ? [.. whole.Items.Select(i => i.Node is { } n ? i with { Node = Maker(s, n) } : i)] : [new ShownItem(whole.Node.Value, Maker(s, whole.Node), whole.Shape)]);
        }

        var (what, shape) = ShapeExport.Of(s.Graph, s.Results, format, id);
        return (id, what, shape, [new ShownItem(id.Value, Maker(s, id), shape)]);
    }

    // The whole shape an export takes of shapes shown together: as the view shows it, but with a mesh or a surface among them
    // (an assembly, Shown.Combined), the rest without it, as the solids are what is turned, checked and written as solids,
    // the meshes are written with their own triangles, and the surfaces beside them (Target). Nothing else: the view's
    // assembly, which is no solid.
    private static ModelShape Exported(Shown whole)
    {
        static bool Apart(ModelShape shape) => MeshValue.IsMesh(shape) || SurfaceValue.IsSurface(shape);
        if (!whole.IsWhole || !whole.Items.Any(i => i.Part is not null || Apart(i.Shape)))
        {
            return whole.Shape;
        }

        var rest = whole.Items.Where(i => !Apart(i.Shape)).Select(i => i.Shape).ToList();
        return rest.Count == 0 ? whole.Shape
            : rest.All(r => r is Sketch) ? new Sketch(rest.Select(r => r.Shape))
            : new Part(rest.Select(r => r.Shape));
    }

    /// <summary>
    /// What a mesh, STEP or BREP export of a state writes (<see cref="ExportTarget"/>): the node's result, or a list's or a
    /// group's shapes together as the view shows them (C8), and its bodies. **What is shown is what is exported:** a body
    /// hidden in the view (its eye off) is left out, said in the file's notes, unless <paramref name="withHidden"/>. A
    /// body is named as the view's list of bodies names it; where several are written and one has no name of its own (its
    /// node isn't named), that is said, since a slicer will list it by its place. Throws
    /// <see cref="ShapeExportException"/>, saying why, where there's nothing the format takes.
    /// </summary>
    public static ExportTarget Target(AppState s, ShapeFormat format, NodeId? node = null, bool withHidden = false, bool asDrawn = false)
    {
        var (id, what, shape, items) = Items(s, format, node);
        if (Assembled(s, id) is { } assembly)
        {
            return OfAssembly(s, format, id, what, assembly, withHidden ? [] : [.. Hidden(s, format, node)]);
        }

        if (items.Any(i => i.Part is not null))
        {
            throw new ShapeExportException($"{Tree.Label(s.Graph, id)} is a list with an assembly in it, which isn't exported: a file is of one assembly, or of shapes.", AssemblyInList)
            {
                Try = "Select the assembly and export that, or add the list's other shapes to it as parts.",
            };
        }

        // An imported mesh among a list's shapes (D19) is written beside the solids with its own triangles, never left
        // out without a word: STEP, which can't hold one, says so (ShapeExport).
        var meshItems = items.Where(i => MeshValue.Of(i.Shape) is not null).ToList();
        // A surface among them goes in an exact file beside the rest; a mesh format leaves it out, said below.
        var exact = ShapeExport.IsExact(format);
        var alone = shape is not Part && meshItems.Count == 0 && !items.Any(i => SurfaceValue.IsSurface(i.Shape));
        // The bodies hidden in the view, by the shapes themselves: the view's own list, for the same results, where a sketch
        // and a curve have an eye as a solid has. No mesh is made of sketches alone, but the refusal says what is shown.
        var hidden = withHidden || (alone && s.View.HiddenBodies.Count == 0)
            ? [] : Hidden(s, format, node).ToList();
        if (alone && hidden.Count == 0)
        {
            return new ExportTarget(id, what, shape, []) { Notes = Suppressed(s) };
        }

        var bodies = new List<ExportBody>();
        var meshes = new List<ExportMesh>();
        var left = new List<string>();
        var hiddenHeld = false; // whether any left out is what the format can be made of: a curve alone never is
        var unnamed = new List<string>();
        var flat = new List<ExportBeside>();
        var outlines = new List<(string Name, bool Sketch, bool Hidden)>(); // the sketches and curves, hidden or not: no mesh file holds one either way
        var thin = new List<ExportBeside>(); // the surfaces likewise: for an exact file those shown, for a mesh file all, as it holds none
        var thinHidden = false;
        // Each body's place among all of them, hidden ones too, which gives a glTF's body its colour from the view's palette,
        // so hiding one body doesn't change the colour of another beside it.
        var place = 0;
        static Kerf.Color Colour(int at)
        {
            var colour = BodyPalette.Of(at);
            return new Kerf.Color(colour.X, colour.Y, colour.Z);
        }

        // In the list's order, so a 3MF lists its objects as the view lists its shapes; a mesh among them remembers how
        // many bodies come before it.
        foreach (var item in items)
        {
            // A name of nothing but spaces is no name: the body is called by its place, as an unnamed one is.
            var own = item.Node is { } n && s.Graph.Find(n)?.Node.Name is { } given && !string.IsNullOrWhiteSpace(given) ? given : null;
            var label = own ?? (item.Node is { } m && s.Graph.Find(m) is not null ? Tree.Label(s.Graph, m) : item.Id);
            if (MeshValue.Of(item.Shape) is { } mesh)
            {
                var colour = Colour(place++);
                if (IsHidden(hidden, items, item, BodyMap.Of(item.Shape).Solids[0]))
                {
                    left.Add(label);
                    hiddenHeld = true;
                    continue;
                }

                // A lone mesh with no name of its own is left unnamed, as a lone solid is: a slicer names it after the file.
                meshes.AddRange(ShapeExport.MeshesOf(mesh, own is null && items.Count == 1 ? null : label, bodies.Count).Select(m => m with { Colour = colour }));
                if (own is null)
                {
                    unnamed.Add(label);
                }

                continue;
            }

            if (SurfaceValue.IsSurface(item.Shape))
            {
                place++;
                var off = IsHidden(hidden, items, item, BodyMap.Of(item.Shape).Solids[0]);
                thinHidden |= off;
                if (off && exact)
                {
                    left.Add(label);
                    hiddenHeld = true;
                }
                else
                {
                    thin.Add(new ExportBeside(label, item.Shape));
                }

                continue;
            }

            if (item.Shape is not Part)
            {
                var off = IsHidden(hidden, items, item, item.Shape.Shape);
                outlines.Add((label, item.Shape is Sketch, off));
                // With nothing drawn in it yet there is nothing to write, or to say was left out. Points alone (hole centres) are
                // something: they have no edges, and a STEP holds them.
                if (item.Shape.IsEmpty || (item.Shape.Edges().Count == 0 && item.Shape.Vertices().Count == 0))
                {
                    continue;
                }

                if (!off)
                {
                    flat.Add(new ExportBeside(label, item.Shape));
                }
                else if (exact)
                {
                    left.Add(label);
                    hiddenHeld |= item.Shape is Sketch;
                }

                continue;
            }

            var map = BodyMap.Of(item.Shape);
            var named = item.Node is { } of ? ShapeExport.FileNames(s.ResultOf(of), item.Shape) : [];
            for (var i = 0; i < map.Count; i++)
            {
                var colour = Colour(place++);
                var name = ShapeExport.BodyName(label, i, map.Count, named.Count == map.Count ? named[i] : null);
                if (IsHidden(hidden, items, item, map.Solids[i]))
                {
                    left.Add(name);
                    hiddenHeld = true;
                    continue;
                }

                // A lone body with no name of its own is left unnamed: a slicer names it after the file.
                bodies.Add(new ExportBody(own is null && map.Count == 1 && items.Count == 1 ? null : name, map.Solids[i]) { Colour = colour });
                if (own is null)
                {
                    unnamed.Add(name);
                }
            }
        }

        if (shape is not Part && meshes.Count + flat.Count + thin.Count == 0 && left.Count > 0)
        {
            throw new ShapeExportException($"Every body of {ShapeExport.Lower(what)} is hidden in the view, so there's nothing to export.", "swarf.export-all-hidden")
            {
                Try = "Show a body (its eye in the list of bodies, or Show all) and export again.",
            };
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

        // A sketch or curves beside what is printed: a mesh format holds what has a volume, so they are left out, said
        // (a STEP or a BREP holds them, and writes them).
        if (outlines.Count > 0 && ShapeExport.IsMesh(format))
        {
            notes.Add(new Notice("swarf.export-sketch-left-out",
                                 $"{(outlines.Count == 1 ? "A sketch or curve" : $"{outlines.Count} sketches or curves")} ({string.Join(", ", outlines.Select(o => o.Name))}) {(outlines.Count == 1 ? "was" : "were")} left out: {ShapeExport.TypeName(format)} holds what has a volume{(ShapeExport.IsForPrinting(format) ? " to print" : "")}.")
            {
                // A STEP leaves a hidden one out too, and SVG and DXF are written from a sketch.
                Try = (outlines.Any(o => o.Hidden) ? "Show what is hidden, and export as STEP to have them with the rest" : "Export as STEP to have them with the rest") +
                      (outlines.Any(o => o.Sketch) ? ", or export a sketch as SVG or DXF for a cutter." : "."),
            });
        }

        if (thin.Count > 0 && ShapeExport.IsMesh(format))
        {
            notes.Add(new Notice("swarf.export-surface-left-out",
                                 $"{(thin.Count == 1 ? "A surface" : $"{thin.Count} surfaces")} ({string.Join(", ", thin.Select(f => f.Name))}) {(thin.Count == 1 ? "was" : "were")} left out: {ShapeExport.TypeName(format)} holds what has a volume{(ShapeExport.IsForPrinting(format) ? " to print" : "")}, and a surface has none.")
            {
                Try = thinHidden ? "Show what is hidden, and thicken it and export the solid that makes, or export as STEP or BREP, which hold surfaces." : ShapeExport.InsteadOfSurface,
            });
        }

        if (unnamed.Count > 0 && bodies.Count + meshes.Count > 1 && format is ShapeFormat.ThreeMf or ShapeFormat.Gltf)
        {
            var lister = format == ShapeFormat.Gltf ? "a program that opens it" : "a slicer";
            notes.Add(new Notice("swarf.export-body-unnamed",
                                 $"{Count(unnamed.Count, "body")} {(unnamed.Count == 1 ? "has" : "have")} no name of {(unnamed.Count == 1 ? "its" : "their")} own, so {lister} lists {(unnamed.Count == 1 ? "it" : "them")} by place: {string.Join(", ", unnamed)}.")
            {
                Try = "Name the node that makes each body (F2, or its name in the inspector), and it is listed by that name.",
            });
        }

        // Turned the way up it prints, where the document says so (draft 27): the face chosen for the bed found on the part
        // now, as the print checks find it, so the slicer gets the part the way up it was checked; turned about the origin,
        // then set down with its lowest point on Z = 0. Where the face can't be trusted, never turned by guesswork: as
        // drawn, said.
        var print = s.Graph.Settings.Print;
        var turnWanted = print.Face is not null && print.TurnExports && !asDrawn;
        var noSolid = shape is not Part || bodies.Count == 0;
        if (turnWanted && noSolid && (shape is Part || meshes.Count > 0))
        {
            // With no solid written there is no face to put on the bed: as drawn, said, never a turn of another part's.
            var why = shape is Part && shape.Solids().Count > 0 ? "every solid in it is hidden in the view"
                : "there is no solid in it" + (flat.Count + thin.Count == 0 ? ", only imported meshes" : "");
            notes.Add(new Notice("swarf.export-not-turned",
                                 $"Not turned for printing: {why}, and the face chosen for the bed is a solid's, so there is no face of it to put down. It was written as drawn, its Z up.")
            {
                Try = shape is Part && shape.Solids().Count > 0 ? "Show the solid whose face is on the bed and export again, or export as drawn."
                    : meshes.Count == 0 ? "Export as drawn."
                    : "Export as drawn, or make a solid of the mesh (Mesh to solid) and put one of its faces on the bed.",
            });
        }

        if (turnWanted && !noSolid)
        {
            var wayUp = PrintFace.Of(s, id, shape, [.. bodies.Select(b => b.Solid)]);
            notes.AddRange(wayUp.Warnings); // none within an export's own taking, which says them with the rest
            if (wayUp.DoubtCarrying is { } doubt)
            {
                notes.Add(new Notice("swarf.export-not-turned", $"Not turned for printing: {doubt} It was written as drawn, its Z up, not on another face.")
                {
                    Try = "Pick the face to print on and choose Put on the bed again, or, if the face found now is right, Remember the face on the bed in Print checks.",
                });
                return new ExportTarget(id, what, shape, bodies) { Notes = notes, Partial = left.Count > 0, Meshes = meshes, Surfaces = thin, Flat = flat, HiddenHeld = hiddenHeld };
            }

            // The turn is the writer's to make (ShapeExport): a mesh is made as drawn and its points moved, so it is the
            // as-drawn mesh exactly; a STEP's solid is turned. An imported mesh beside the solids is moved with them, and
            // they rest on the face chosen (ShapeExport.WithMeshes says a mesh that would then reach below the bed).
            var n = shape.Faces()[wayUp.Face!.Value].NormalAt();
            var turning = PrintGeometry.TurningExactly((n.X, n.Y, n.Z));
            notes.Add(new Notice("swarf.export-turned-for-print",
                                 $"Turned for printing: {wayUp.SaidCarrying}{(wayUp.Above > PrintGeometry.OnBed ? "" : $", the {(bodies.Count == 1 ? "solid" : "solids")} resting on the bed")}, as the document's print orientation says, {(ShapeExport.IsForPrinting(format) ? "so the slicer gets it the way up it was checked" : "the way up it was checked")}.")
            {
                Try = "To have it as drawn, choose Export again as drawn in this message, or Export as drawn, not turned for printing in the palette.",
            });
            return new ExportTarget(id, what, shape, bodies) { Notes = notes, Partial = true, Turned = true, Turn = turning, Meshes = meshes, Surfaces = thin, Flat = flat, HiddenHeld = hiddenHeld };
        }

        return new ExportTarget(id, what, shape, bodies) { Notes = notes, Partial = left.Count > 0 || alone && !exact, Meshes = meshes, Surfaces = thin, Flat = flat, HiddenHeld = hiddenHeld };
    }

    /// <summary>The assembly a node gives, itself or as the shape of a group; null for anything else.</summary>
    internal static AssemblyValue? Assembled(AppState s, NodeId id)
    {
        var value = OffValue.Shown(s.ResultOf(id));
        while (value is GroupValue group)
        {
            value = OffValue.Shown(group.Shape);
        }

        return value as AssemblyValue;
    }

    /// <summary>What refuses a list with an assembly among its shapes.</summary>
    public const string AssemblyInList = "swarf.export-assembly-in-list";

    // An assembly: its parts as they stand, those shown. Never turned for the bed: a face to print on is one shape's, and parts put
    // together aren't how they are printed.
    private static ExportTarget OfAssembly(AppState s, ShapeFormat format, NodeId id, string what, AssemblyValue assembly, IReadOnlyList<Body> hidden)
    {
        var notes = Suppressed(s).ToList();
        // The view's items for it are its shapes in order (Shown.Items), by the way to each, whatever node or list they are shown under: one part of an
        // assembly used twice is two of them.
        var at = assembly.Every.Select((l, i) => (l.Id, i)).ToDictionary(p => p.Id, p => p.i, StringComparer.Ordinal);
        int Of(string item)
        {
            while (!at.ContainsKey(item) && item.IndexOf('/', StringComparison.Ordinal) is >= 0 and var next)
            {
                item = item[(next + 1)..];
            }

            return at.GetValueOrDefault(item, -1);
        }

        var off = hidden.Select(b => (Of(b.Item), b.Index)).ToHashSet();
        if (ShapeExport.IsForPrinting(format) && s.Graph.Settings.Print is { Face: not null, TurnExports: true })
        {
            notes.Add(new Notice("swarf.export-not-turned", "Not turned for printing: an assembly is written as it stands, its Z up, " +
                                 (off.Count > 0 && BedFaceHidden(s, assembly, off) ? "and the face chosen for the bed is on a body hidden in the view, so it isn't in the file." : "and the face chosen for the bed is of one shape."))
            {
                Try = "To print a part, select its shape and export that.",
            });
        }

        return AssemblyExport.Target(id, what, Telling.Name(s.Graph, id), assembly, (part, solid) => off.Contains((part, solid)), format, notes);
    }

    // Whether the face chosen for the bed is on what is hidden and nowhere on what is written: found on each part's own shape.
    private static bool BedFaceHidden(AppState s, AssemblyValue assembly, HashSet<(int Part, int Solid)> off)
    {
        var hidden = false;
        for (var p = 0; p < assembly.Every.Count; p++)
        {
            if (assembly.Every[p].Part is not { Placed.Shape: PartValue { Part: var shape } } part)
            {
                continue;
            }

            var solids = shape.Solids();
            var shown = Enumerable.Range(0, solids.Count).Where(i => !off.Contains((p, i))).Select(i => (Kerf.Topology.Shape)solids[i]).ToList();
            var wayUp = PrintFace.Of(s, part.ShapeNode ?? part.Node, shape, shown);
            if (wayUp.Turned && !wayUp.FaceHidden)
            {
                return false;
            }

            hidden |= wayUp.FaceHidden;
        }

        return hidden;
    }

    /// <summary>
    /// Writes a state's export: a mesh, STEP or BREP (<see cref="Target"/>), or an outline (<see cref="Outline"/>) as SVG or
    /// DXF. The same function for the app, the command line and the assistants, so the same state writes the same bytes.
    /// </summary>
    /// <param name="checkedReport">The print checks' report the maker has at hand (the app's panel), if any: where it is of
    /// this very state, an STL or 3MF says its findings once (a warning, never a refusal: supports can be added in the
    /// slicer); otherwise it says, quietly, that the checks haven't been run on it. An export never runs the checks
    /// itself, so it never waits on them; glTF, STEP and BREP are for other programs, and say nothing of printing.</param>
    /// <param name="asDrawn">Whether to write the part as drawn, though the document turns exports for printing (the
    /// banner's Export again as drawn).</param>
    /// <param name="proof">Whether the model is checked closely first (<see cref="CloseChecks"/>), and what is done where it can't be proved.</param>
    public static ShapeFile Write(AppState s, ShapeFormat format, NodeId? node = null, bool withHidden = false, int? face = null,
                                  IProgress<ExportProgress>? progress = null, CancellationToken cancellationToken = default,
                                  PrintReport? checkedReport = null, bool asDrawn = false, Proof proof = Proof.NotAsked)
    {
        // Under the export's cancellation, for everything Kerf does in it and every wait for a fine volume (Volumes.Of).
        using var cancelling = Kerf.Cancellation.Use(cancellationToken);
        // Everything Kerf does for the export is outside any node: taken, so what it warns of (a box, a Boolean's clean, a
        // volume the mesh is checked against) is said with the file, after what the writers said, each once.
        var taken = KerfWarnings.Taken(() => Writing(s, format, node, withHidden, face, progress, cancellationToken, checkedReport, asDrawn, proof));
        var file = taken.Value;
        var more = KerfWarnings.Said(taken.Warnings, "export", already: file.Warnings);
        // Its notes in the document's unit, for whoever says them.
        var unit = s.Graph.Settings.Length;
        return file with { Warnings = [.. file.Warnings.Concat(more).Select(n => n.In(unit))], Noted = [.. file.Noted.Select(n => n.In(unit))] };
    }

    /// <summary>
    /// A bill of materials as CSV, in the document's unit: the node given, or the one selected, or the graph's only one; its bytes begin with UTF-8's mark,
    /// without which a spreadsheet may read a name's accents, and the ³ of the heading, as something else. What the bill warns of is said with the file.
    /// </summary>
    private static ShapeFile Listed(AppState s, NodeId? node)
    {
        const string how = "Add a Bill of materials of the assembly, and export that.";
        var bills = s.Graph.AllNodes().Where(n => n.Operation == BuiltIn.BillId).ToList();
        var id = node ?? (s.SelectedNode is { Operation: BuiltIn.BillId } selected ? selected.Id : bills.Count == 1 ? bills[0].Id
            : throw new ShapeExportException(bills.Count == 0 ? "There is no bill of materials to write as CSV." : $"There are {bills.Count} bills of materials, and a CSV holds one.",
                                             "swarf.export-no-bill") { Try = bills.Count == 0 ? how : "Select the one to export." });
        var name = ModelTaken.Named(s, id);
        return s.ResultOf(id) switch
        {
            BillValue bill => new ShapeFile([.. System.Text.Encoding.UTF8.Preamble, .. System.Text.Encoding.UTF8.GetBytes(bill.Csv(s.Graph.Settings.Length))], id, [.. bill.Warnings.Where(w => !w.Note)])
            {
                Noted = [.. bill.Warnings.Where(w => w.Note)],
            },
            ErrorValue e => throw new ShapeExportException($"{name} failed: {e.Message}", "swarf.export-node-failed"),
            null => throw new ShapeExportException($"{name} is still being worked out; try again when it's done.", "swarf.export-not-ready"),
            var v => throw new ShapeExportException($"{name} is {(v is OffValue ? "off" : Kind(v, s.Graph.Settings))}; a CSV is written of a bill of materials.", "swarf.export-no-bill") { Try = how },
        };
    }

    private static ShapeFile Writing(AppState s, ShapeFormat format, NodeId? node, bool withHidden, int? face, IProgress<ExportProgress>? progress,
                                     CancellationToken cancellationToken, PrintReport? checkedReport, bool asDrawn, Proof proof)
    {
        if (format == ShapeFormat.Csv)
        {
            // Refused, never left unsaid: a maker who asked for proof would take the file for a proved one.
            if (proof != Proof.NotAsked)
            {
                throw new ShapeExportException("A bill of materials is a list, so there is nothing in it to prove; nothing was written.", "swarf.export-proof-of-drawing")
                {
                    Try = "Ask for proof of the assembly it lists, as a STEP, a 3MF, an STL, a glTF or a BREP.",
                };
            }

            return Listed(s, node);
        }

        // Which node was taken, where it is the model's end and that isn't the graph's last node: said with the file, as a
        // note, never a warning (ModelTaken.Said), so the file is never taken for the last node's.
        IReadOnlyList<Notice> taken = (face is null && node is null && PickedFace(s) is not null) || Taken(s, format, node) is not { } said ? [] : [said];
        if (ShapeExport.IsOutline(format))
        {
            if (proof != Proof.NotAsked)
            {
                throw new ShapeExportException($"{ShapeExport.TypeName(format)} is a drawing, so there is nothing for it to prove; nothing was written.", "swarf.export-proof-of-drawing")
                {
                    Try = "Ask for proof of a STEP, a 3MF, an STL, a glTF or a BREP.",
                };
            }

            var (outline, of) = Outline(s, node, face);
            return Outlines.Write(outline with { Notes = [.. Grave(s, of), .. outline.Notes] }, of, format, s.Graph.Settings.Export, cancellationToken) with { Noted = taken };
        }

        var target = Target(s, format, node, withHidden, asDrawn);
        target = target with { Notes = [.. Grave(s, target.Node), .. target.Notes] };
        // Before the file is made, as one that is refused for want of proof is never made.
        var (proved, unproved) = Proving(s, target.Node, format, proof, cancellationToken);
        target = target with { Notes = [.. target.Notes, .. unproved] };
        taken = [.. taken, .. proved];
        string? remark = null;
        if (ShapeExport.IsForPrinting(format) && target.Assembly is not null)
        {
            remark = AssemblyNotChecked;
        }
        else if (ShapeExport.IsForPrinting(format) && target.Shape is Part)
        {
            if (checkedReport is { } r && ReferenceEquals(r.Graph, s.Graph) && r.Node == target.Node && r.Hidden.SequenceEqual(withHidden ? Array.Empty<HiddenBody>() : s.View.HiddenBodies) &&
                r.Finished)
            {
                if (PrintChecks.Note(r) is { } note)
                {
                    target = target with { Notes = [.. target.Notes, note] };
                }
            }
            else
            {
                remark = NotChecked;
            }
        }

        var file = ShapeExport.Write(target, format, s.Graph.Settings.Export, progress, cancellationToken) with { Noted = taken };
        return remark is null ? file : file with { Remarks = [.. file.Remarks, remark] };
    }

    // Checks the model closely where proof is asked for: what is said with the file, as a note where it is proved and as a warning where it isn't, or
    // refused where only a proved one was wanted. The whole of the node's result is checked, a body hidden in the view with the rest.
    private static (IReadOnlyList<Notice> Proved, IReadOnlyList<Notice> Unproved) Proving(AppState s, NodeId node, ShapeFormat format, Proof proof,
                                                                                          CancellationToken cancellationToken)
    {
        if (proof == Proof.NotAsked)
        {
            return ([], []);
        }

        // Of its value as it is, failed or not worked out too: whatever isn't understood is not known, never passed over.
        var figured = Figured.Of(s.ResultOf(node));
        foreach (var shape in figured.Shapes)
        {
            CloseChecks.Check(shape, cancellationToken);
        }

        var why = Sure.Carried(s, node) ?? "There is no shape here that Kerf can check.";
        if (HowSure.Of(figured) is { Class: Sureness.Exact or Sureness.Proved })
        {
            var triangles = ShapeExport.IsMesh(format) ? " That is of the model: the file's triangles follow it to the export's tolerance." : "";
            return ([new Notice("swarf.export-proved", $"{why}{triangles}")], []);
        }

        return proof == Proof.Required
            ? throw new ShapeExportException($"The model can't be shown to be proved, so nothing was written. {why}", "swarf.export-not-proved")
            {
                Try = "Export it without asking for proof, or ask for it to be written and said.",
            }
            : ([], [new Notice("swarf.export-not-proved", $"Written, though it isn't proved. {why}")]);
    }

    /// <summary>What an STL or 3MF of an assembly says, quietly: the checks are of a part as it is printed.</summary>
    public const string AssemblyNotChecked = "The assembly is written as it stands, not checked for printing: its parts are printed apart. Select a part's shape to check it or export it alone.";

    /// <summary>What an STL or 3MF says, quietly, of a part the print checks haven't been run on as it is.</summary>
    public const string NotChecked = "The print checks haven't been run on the part as it is: Print checks: will it print? in the palette (or swarf print-check) " +
                                     "says what may droop, what is too thin, and whether it fits the bed.";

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
                ErrorValue e => new ShapeExportException($"{name} failed: {e.Carrying.Message}", "swarf.export-node-failed"),
                _ => NotOutline($"{name} is {s.Graph.Settings.Show(value)}"),
            };
        }

        var outline = Outlines.Of(sketch.Sketch, sketch.Frame ?? Frame3D.XY, $"The sketch {name}", settings);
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
        if (!face.TryGetPlane(out _))
        {
            throw new ShapeExportException($"{label} isn't flat ({face.GeometryKind.ToString().ToLowerInvariant()}), so it has no true-size outline.",
                                           "swarf.export-face-not-flat")
            {
                Try = "Pick a flat face, or make a sketch on one and export the sketch.",
            };
        }

        return Outlines.Of(face, Frame3D.Of(face), label, settings);
    }

    private static ShapeExportException NotOutline(string why) =>
        new($"{why}; SVG and DXF are written from a sketch or a flat face.", "swarf.export-not-a-sketch")
        {
            Try = "Select a sketch, or pick one flat face of the model, and export again.",
        };

    private static string Count(int n, string one, string? many = null) => n == 1 ? $"1 {one}" : $"{n} {many ?? (one == "body" ? "bodies" : one + "s")}";
}
