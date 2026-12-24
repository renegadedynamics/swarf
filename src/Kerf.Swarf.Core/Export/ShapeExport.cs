using Kerf.Exchange;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Export;

/// <summary>The file formats a graph's result can be written as, for printing, cutting or other CAD programs.</summary>
public enum ShapeFormat
{
    /// <summary>A mesh, for 3D printing (binary STL).</summary>
    Stl,

    /// <summary>A mesh with units and named bodies, for 3D printing (3MF).</summary>
    ThreeMf,

    /// <summary>A mesh with named and coloured bodies, to show the model on a web page or in another 3D program (binary
    /// glTF 2.0, <c>.glb</c>); in metres and Y up in the file, as glTF is.</summary>
    Gltf,

    /// <summary>Exact geometry, for other CAD programs (STEP AP214).</summary>
    Step,

    /// <summary>Exact geometry in Open CASCADE's own text format, for FreeCAD and other programs built on it (BREP): the
    /// shapes alone, with no unit, name or colour.</summary>
    Brep,

    /// <summary>A sketch's or a flat face's outline at true size, for laser and vinyl cutters (SVG).</summary>
    Svg,

    /// <summary>A sketch's or a flat face's outline, for laser cutters and other CAD programs (DXF 2013).</summary>
    Dxf,
}

/// <summary>
/// A file written: its bytes, what it holds, and what is so of it that a maker should know (loud, not wrong): bodies left
/// out, curves approximated, a mesh that isn't closed, Kerf's warnings. Several sources add notes (the export itself, and
/// anything that leaves a part of the model out), each with its own code.
/// </summary>
public sealed record ShapeFile(byte[] Data, NodeId Node, IReadOnlyList<Notice> Warnings)
{
    /// <summary>The triangles written, all bodies together; 0 for STEP, BREP, SVG and DXF.</summary>
    public int Triangles { get; init; }

    /// <summary>How many bodies were written (objects in a 3MF); 0 for SVG and DXF.</summary>
    public int Bodies { get; init; }

    /// <summary>The bodies written, by name (null for one with no name of its own), in order; none for SVG and DXF.</summary>
    public IReadOnlyList<string?> BodyNames { get; init; } = [];

    /// <summary>What is said with the file that is neither a warning nor a refusal: a quiet word, such as that the print
    /// checks haven't been run on what was exported.</summary>
    public IReadOnlyList<string> Remarks { get; init; } = [];

    /// <summary>Notes said with the file, each with its code, quieter than a warning and never counted as one: which node
    /// was taken as the model where it isn't the graph's last node (<c>swarf.model-end-taken</c>).</summary>
    public IReadOnlyList<Notice> Noted { get; init; } = [];

    /// <summary>Whether the bodies were turned the way up they print.</summary>
    public bool Turned { get; init; }
}

/// <summary>
/// Why a result couldn't be written: Swarf's words, with a code (<c>swarf.…</c>), what to try where Swarf knows, and Kerf's
/// own words where Kerf refused, shown after the message, never in its place (D17).
/// </summary>
public sealed class ShapeExportException(string message, string code) : Exception(Values.InWords.Plain(message))
{
    private readonly string? _try, _detail;

    /// <summary>The refusal's code: <c>swarf.export-not-a-solid</c>, say.</summary>
    public string Code { get; } = code;

    /// <summary>What to do about it, where Swarf knows.</summary>
    public string? Try { get => InWords.Plain(_try); init => _try = value; }

    /// <summary>The message as given, each length in it carried as a value (<see cref="InWords"/>).</summary>
    public string Carrying => message;

    /// <summary>The same with its words in a document's unit.</summary>
    public ShapeExportException In(NumberUnit unit) => unit == NumberUnit.Millimetre ? this :
        new(InWords.In(message, unit), Code) { Try = InWords.In(_try, unit), Detail = InWords.Detail(_detail, unit) };

    /// <summary>Kerf's own words, where Kerf couldn't write the file.</summary>
    public string? Detail { get => InWords.Plain(_detail); init => _detail = value; }

    /// <summary>The whole of it as one line for a message: the words, what to try, then Kerf's.</summary>
    public string Said => Message + (Try is { } t ? $" {t}" : "") + (Detail is { } d ? $" Kerf: {d}" : "");
}

/// <summary>How far an export has got: the body being meshed, of how many, by name where it has one.</summary>
public sealed record ExportProgress(int Body, int Of, string? Name);

/// <summary>A shape written beside an export's bodies that is no body (a surface, a sketch, a curve), by the name messages give it.</summary>
public sealed record ExportBeside(string Name, ModelShape Shape);

/// <summary>
/// What an export writes: a node's result as a shape, and its bodies as they will be written (a body hidden in the view
/// already left out of them, said in <see cref="Notes"/>). The app, the command line and the assistants' tool make one the
/// same way (Exports in Kerf.Swarf.State), so they write the same bytes.
/// </summary>
/// <param name="Node">The node whose result it is.</param>
/// <param name="What">How messages name it: "The graph's result, node 4 (lid),".</param>
/// <param name="Shape">The whole shape: a solid of one or more bodies, a list's or a group's shapes together, or a sketch.</param>
/// <param name="Bodies">The bodies to write, in order; for a sketch, none.</param>
public sealed record ExportTarget(NodeId Node, string What, ModelShape Shape, IReadOnlyList<ExportBody> Bodies)
{
    /// <summary>The imported meshes to write after the bodies, each its own object (a list's mesh beside its solids); a
    /// STEP leaves them out, said. Empty for most.</summary>
    public IReadOnlyList<ExportMesh> Meshes { get; init; } = [];

    /// <summary>The surfaces to write beside the bodies, as the view shows them (<see cref="SurfaceValue.Shown"/>), never among
    /// the bodies: an exact file holds them, and a mesh format leaves them out, said. Empty for most.</summary>
    public IReadOnlyList<ExportBeside> Surfaces { get; init; } = [];

    /// <summary>The sketches and curves shown beside the bodies in a list's or a group's shapes: an exact file holds them, also where
    /// the bodies are written alone (<see cref="Partial"/>), and a mesh format leaves them out, said. Empty for most.</summary>
    public IReadOnlyList<ExportBeside> Flat { get; init; } = [];

    /// <summary>The assembly it is, where it is one (<see cref="AssemblyExport"/>), so its parts are kept apart in the formats that can; <see cref="Bodies"/> and
    /// <see cref="Meshes"/> are its parts' where they stand. Null for anything else.</summary>
    public ExportAssembly? Assembly { get; init; }

    /// <summary>Notes said with the file, from whoever made the target (bodies left out, say).</summary>
    public IReadOnlyList<Notice> Notes { get; init; } = [];

    /// <summary>Whether anything of the shape was left out or is turned, so STEP writes <see cref="Bodies"/> and
    /// <see cref="Flat"/>, not the whole shape.</summary>
    public bool Partial { get; init; }

    /// <summary>Whether anything hidden, and so left out, is what the format can be made of (a solid or a mesh; for a STEP or a
    /// BREP a sketch or a surface too, never a curve), so that showing it is a way out where nothing else can be written.</summary>
    public bool HiddenHeld { get; init; }

    /// <summary>Whether the bodies are to be turned the way up they print (the document's print orientation), so the app
    /// can offer to export again as drawn.</summary>
    public bool Turned { get; init; }

    /// <summary>How many of <see cref="Bodies"/>, from the first, are set down on the bed once turned; the rest are imported
    /// meshes made solids for a STEP, moved with them as an STL's meshes are. Null for all of them.</summary>
    public int? Resting { get; init; }

    /// <summary>The turn, about the origin (an axis and degrees), where <see cref="Turned"/>; none for a turn of nothing
    /// (the face already down). After it the bodies are set down with their lowest point at Z = 0.</summary>
    public (Kerf.Geometry.Vector3D Axis, double Degrees)? Turn { get; init; }
}

/// <summary>
/// Writes a graph's result as STL, 3MF, glTF, STEP or BREP, in millimetres (glTF in metres, as that format is). The result is the last top-level node's, as the C#
/// export's method returns (C9), so the file and the code agree, or a node chosen. A mesh is made to the document's own
/// export settings (D18 of docs/format-4.md; <see cref="BodyMeshes"/>): no facet stands further off the true surface than
/// its tolerance, a distance, and no two along a curve turn by more than its angle. So the same file exports the same
/// mesh from the app, the command line and an assistant, whatever a later Swarf's defaults are.
/// </summary>
public static class ShapeExport
{
    /// <summary>
    /// What STEP's header gives as the time it was written: fixed, so the same model writes the same file whenever it is
    /// written (STEP demands a time; the file's own date on the disk says when it was made).
    /// </summary>
    public const string StepTimestamp = "2000-01-01T00:00:00";

    /// <summary>
    /// What every file Swarf writes says it is, so that writing over a file at a path given (the command line's, an
    /// assistant's) can be limited to an earlier one of Swarf's own: a 3MF's <c>Application</c> metadata, an STL's
    /// header, a glTF's <c>asset.generator</c>, the line before a BREP's own first, a comment in a STEP, an SVG and a DXF.
    /// </summary>
    public const string Mark = "Written by Swarf";

    /// <summary>A binary STL's header as Swarf writes it, its mark in it; never beginning "solid", which would make some
    /// readers take the file for text.</summary>
    public const string StlHeader = "Binary STL in millimetres. " + Mark;

    /// <summary>The mark as an SVG comment, after its XML declaration.</summary>
    public const string SvgMark = "<!-- " + Mark + " -->";

    /// <summary>The mark as the line before a BREP's own first line ("CASCADE Topology …"), which its readers look for, passing
    /// over any lines before it (OCCT's own Draw writes one there).</summary>
    public const string BrepMark = Mark;

    /// <summary>The mark as a STEP comment, on the line after <c>ISO-10303-21;</c> (Part 21 allows a comment anywhere
    /// space is allowed).</summary>
    public const string StepMark = "/* " + Mark + " */";

    public static string Extension(ShapeFormat format) => format switch
    {
        ShapeFormat.Stl => "stl",
        ShapeFormat.ThreeMf => "3mf",
        ShapeFormat.Gltf => "glb",
        ShapeFormat.Brep => "brep",
        ShapeFormat.Svg => "svg",
        ShapeFormat.Dxf => "dxf",
        _ => "step",
    };

    public static string TypeName(ShapeFormat format) => format switch
    {
        ShapeFormat.Stl => "STL mesh",
        ShapeFormat.ThreeMf => "3MF mesh",
        ShapeFormat.Gltf => "glTF mesh",
        ShapeFormat.Brep => "BREP model",
        ShapeFormat.Svg => "SVG outline",
        ShapeFormat.Dxf => "DXF outline",
        _ => "STEP model",
    };

    /// <summary>Whether a format is a mesh, made to the document's tolerance.</summary>
    public static bool IsMesh(ShapeFormat format) => format is ShapeFormat.Stl or ShapeFormat.ThreeMf or ShapeFormat.Gltf;

    /// <summary>The refusal of a surface by a format that holds only what has a volume.</summary>
    public const string SurfaceNotWritten = "swarf.export-surface";

    /// <summary>What to do with a surface such a format can't hold.</summary>
    public const string InsteadOfSurface = "Thicken it and export the solid that makes, or export it as STEP or BREP, which hold surfaces.";

    /// <summary>Why a mesh format can't hold a surface, after what names it.</summary>
    public static string SurfaceRefused(ShapeFormat format) =>
        $"is a surface, which has no thickness and encloses nothing; {TypeName(format)} holds solids{(IsForPrinting(format) ? ", which are all a printer can make" : "")}";

    /// <summary>Whether a format is a mesh for a slicer, so what the print checks found (or that they haven't run) is said
    /// with it. A glTF is to look at.</summary>
    public static bool IsForPrinting(ShapeFormat format) => format is ShapeFormat.Stl or ShapeFormat.ThreeMf;

    /// <summary>Whether a format holds the exact shape, a sketch's too (STEP, BREP), never a mesh.</summary>
    public static bool IsExact(ShapeFormat format) => format is ShapeFormat.Step or ShapeFormat.Brep;

    /// <summary>What is said with every BREP: what the format can't hold, where a maker used to a STEP would expect it.</summary>
    public const string BrepHoldsShapesAlone = "BREP holds the shapes alone: no unit (its numbers are millimetres), no names and no colours. Export as STEP to keep the unit.";

    /// <summary>Whether a format is a flat outline (SVG, DXF), of a sketch or a flat face (Outlines).</summary>
    public static bool IsOutline(ShapeFormat format) => format is ShapeFormat.Svg or ShapeFormat.Dxf;

    /// <summary>
    /// What a body is called, in the view's list of bodies and in a 3MF alike: its node's name or place, and which body
    /// of it where the node's result has several ("bracket, body 2 of 3").
    /// </summary>
    public static string BodyName(string label, int index, int of) => of == 1 ? label : $"{label}, body {index + 1} of {of}";

    /// <summary>
    /// What a body is called where the file it was imported from names it (an Import STEP node's, C17): its node's name and
    /// the file's ("motor, rotor"), so the maker's name still leads; as <see cref="BodyName(string, int, int)"/> where it
    /// doesn't.
    /// </summary>
    public static string BodyName(string label, int index, int of, string? named) =>
        string.IsNullOrWhiteSpace(named) ? BodyName(label, index, of) : $"{label}, {named}";

    /// <summary>The names a node's result gives its bodies from its file, where that result is this very shape (an Import
    /// STEP node's own result); empty otherwise.</summary>
    public static IReadOnlyList<string?> FileNames(Values.Value? result, ModelShape shape) =>
        result is Values.PartValue { BodyNames.Count: > 0 } part && ReferenceEquals(part.Part, shape) ? part.BodyNames : [];

    /// <summary>
    /// A shape's bodies: a part's solids in Kerf's order (the view's order, C17), or the shape as one body where it isn't a
    /// part of several. <paramref name="label"/> names them (null: no name, for a lone body with no name of its own).
    /// </summary>
    public static IReadOnlyList<ExportBody> BodiesOf(ModelShape shape, string? label, IReadOnlyList<string?>? named = null)
    {
        // The names its file gives them (FileNames), by the one rule the app's export names them by (BodyName).
        string? From(int i, int of) => named is { } n && n.Count == of ? n[i] : null;
        if (shape is Part part && part.Solids() is { Count: > 1 } solids)
        {
            return [.. solids.Select((s, i) => new ExportBody(BodyName(label ?? "body", i, solids.Count, From(i, solids.Count)), (Shape)s))];
        }

        Shape one = shape is Part lone && lone.Solids() is { Count: 1 } single ? single[0] : shape.Shape;
        return [new ExportBody(label is null ? null : BodyName(label, 0, 1, From(0, 1)), one)];
    }

    /// <summary>
    /// Writes a graph's result, given its nodes' results. Throws <see cref="ShapeExportException"/>, saying why, when
    /// there's nothing to write: no nodes, a result still being worked out, an error, or not a shape the format takes
    /// (STL and 3MF take a solid or an imported mesh, written as imported; STEP a solid or a sketch).
    /// </summary>
    public static ShapeFile Write(Graph graph, IReadOnlyDictionary<NodeId, Value> results, ShapeFormat format, CancellationToken cancellationToken = default)
    {
        if (graph.Nodes.Count == 0)
        {
            throw new ShapeExportException("The graph has no nodes, so there's nothing to export.", "swarf.export-nothing");
        }

        // The graph's result passes over the nodes that are off, as the model does (D2, "Suppress").
        var last = graph.Nodes.LastOrDefault(n => !SteppedOver(n, results.GetValueOrDefault(n.Id))) ?? graph.Nodes[^1];
        return Write(graph, results, format, last.Id, cancellationToken);
    }

    /// <summary>
    /// Writes one node's result (release-0.1.0.md, B7): a part on the way to the graph's result, say, or one of several
    /// parts a graph makes. Throws <see cref="ShapeExportException"/>, saying why, as the graph's result does.
    /// </summary>
    public static ShapeFile Write(Graph graph, IReadOnlyDictionary<NodeId, Value> results, ShapeFormat format, NodeId nodeId, CancellationToken cancellationToken = default)
    {
        var (what, shape) = Of(graph, results, format, nodeId);
        // An imported mesh is written as imported, its own triangles, as the app writes it (Exports.Target).
        var meshes = OffValue.Shown(results.GetValueOrDefault(nodeId)) is MeshValue mesh
            ? MeshesOf(mesh, graph.Find(nodeId)!.Node.Name)
            : [];
        // What is suppressed is said with the file (D2, "Suppress"), first among its notes.
        return Write(new ExportTarget(nodeId, what, shape, shape is Part ? BodiesOf(shape, graph.Find(nodeId)!.Node.Name, FileNames(OffValue.Shown(results.GetValueOrDefault(nodeId)), shape)) : [])
                     {
                         Notes = HandingOn.Said(graph) is { } off ? [off] : [],
                         Meshes = meshes,
                         Surfaces = SurfaceValue.IsSurface(shape) ? [new ExportBeside(what, shape)] : [],
                     }, format, graph.Settings.Export, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// An imported mesh as the meshes a file writes, named <paramref name="label"/> (null: no name of its own, as a lone
    /// solid unnamed is written): the mesh itself, or for a 3MF's of several bodies each body its own, named as its file names
    /// it ("label, body", as the view and Check fit name it), with its own health; <paramref name="before"/> bodies before it.
    /// </summary>
    public static IReadOnlyList<ExportMesh> MeshesOf(MeshValue mesh, string? label, int before = 0)
    {
        var showing = new object();
        return mesh.Bodies.Count > 1
            ? [.. mesh.Bodies.Select(b => new ExportMesh(label is null ? b.Name : BodyName(label, 0, 1, b.Name), b.Mesh, b.Health, before) { Source = mesh, Label = label, Showing = showing })]
            : [new ExportMesh(label, mesh.Mesh, mesh.Health, before) { Source = mesh, Label = label, Showing = showing }];
    }

    /// <summary>
    /// A node's result as the shape an export writes, and how messages name it. Throws <see cref="ShapeExportException"/>,
    /// saying why, where there is none the format takes.
    /// </summary>
    /// <param name="graph">The graph.</param>
    /// <param name="results">Its results.</param>
    /// <param name="format">The format written.</param>
    /// <param name="nodeId">The node whose result is written.</param>
    /// <param name="said">How messages name it, where not by its own place (a group's shape, said as the group).</param>
    public static (string What, ModelShape Shape) Of(Graph graph, IReadOnlyDictionary<NodeId, Value> results, ShapeFormat format, NodeId nodeId, string? said = null)
    {
        // A node in the graph's tree, a block's included; a function's body has no results of its own to write.
        if (graph.Find(nodeId) is not { Function: null } place)
        {
            throw new ShapeExportException("That node isn't in the graph's nodes, so there's nothing to export.", "swarf.export-nothing");
        }

        var node = place.Node;
        var what = said ?? What(graph, nodeId, results);
        // A node that is off is exported as the model shows it: what it hands on, which is its base's (D2, "Suppress").
        var value = results.GetValueOrDefault(node.Id) switch
        {
            OffValue { Passed: { } passed } => passed,
            OffValue => throw new ShapeExportException($"{what} is suppressed, or off with a node that is, and hands nothing on: there's nothing to export. Switch it back on, or export another node.", "swarf.export-nothing"),
            var given => given,
        };
        ModelShape shape = value switch
        {
            null => throw new ShapeExportException($"{what} is still being worked out; try again when it's done.", "swarf.export-not-ready"),
            ErrorValue e => throw new ShapeExportException($"{what} failed: {e.Carrying.Message}", "swarf.export-node-failed"),
            PartValue p => p.Part,
            SketchValue s when IsExact(format) => s.Sketch,
            SurfaceValue f when IsExact(format) => f.Shown,
            SurfaceValue when IsMesh(format) => throw new ShapeExportException($"{what} {SurfaceRefused(format)}.", SurfaceNotWritten) { Try = InsteadOfSurface },
            // An imported mesh (D19) is written as its own triangles by a mesh format, never as a solid; an exact format can't hold it.
            MeshValue m when IsMesh(format) => m.Shown,
            // STEP and BREP write it as the solid it bounds (C28), made where it is written (Write, MeshesAsSolids).
            MeshValue m when IsExact(format) => m.Shown,
            var v => throw new ShapeExportException(
                $"{what} is {v.Worded}; {TypeName(format)} needs a solid{(IsExact(format) ? " or a sketch" : "")}.", "swarf.export-not-a-solid"),
        };
        return (what, shape);
    }

    /// <summary>
    /// Whether a top-level node is stepped over in finding the graph's result (its last node): one off with nothing to hand
    /// on (D2, "Suppress"), as a delete would leave the graph; and a reference image, which is never part of the model, so a
    /// picture brought in last leaves the model what it was.
    /// </summary>
    public static bool SteppedOver(Node node, Value? result) =>
        HandingOn.HandsNothingOn(node, result);

    /// <summary>How messages name a node: "The graph's result, node 4 (lid),", "Node 2 (base)", "The node holes". The graph's
    /// result is its last node, passing over those off with nothing to hand on (D2, "Suppress"), where the results are given.</summary>
    public static string What(Graph graph, NodeId nodeId, IReadOnlyDictionary<NodeId, Value>? results = null)
    {
        var node = graph.Find(nodeId)!.Node;
        var index = graph.IndexOf(nodeId);
        var name = node.Name is { } n ? $" ({n})" : "";
        return index >= 0 && graph.Nodes.Skip(index + 1).All(n => SteppedOver(n, results?.GetValueOrDefault(n.Id))) ? $"The graph's result, node {index + 1}{name},"
            : index >= 0 ? $"Node {index + 1}{name}"
            : node.Name is { } inBlock ? $"The node {inBlock}" : "The selected node";
    }

    /// <summary>
    /// Writes a shape a node stands for that isn't its own value: a list's or a group's shapes together, as the view
    /// shows them (C8, 0.2.0: export what's shown). <paramref name="what"/> names it in messages.
    /// </summary>
    public static ShapeFile Write(ModelShape shape, NodeId node, string what, ShapeFormat format, ExportSettings settings, CancellationToken cancellationToken = default) =>
        Write(new ExportTarget(node, what, shape, shape is Part ? BodiesOf(shape, null) : []), format, settings, cancellationToken: cancellationToken);

    /// <summary>
    /// Writes what an export takes (<see cref="ExportTarget"/>) as STL, 3MF, glTF, STEP or BREP. Each body is meshed in turn, said to
    /// <paramref name="progress"/>, and the work stops at <paramref name="cancellationToken"/>; nothing is written unless
    /// all of it is. The target's notes come first in the file's warnings, then the mesh's.
    /// </summary>
    public static ShapeFile Write(ExportTarget target, ShapeFormat format, ExportSettings settings, IProgress<ExportProgress>? progress = null,
                                  CancellationToken cancellationToken = default)
    {
        if (IsOutline(format))
        {
            throw new ShapeExportException($"{TypeName(format)} is written from a sketch or a flat face, not from a solid.", "swarf.export-not-a-sketch")
            {
                Try = "Select a sketch, or pick one flat face, and export again.",
            };
        }

        var shape = target.Shape;
        var what = target.What;
        if (target.Assembly is not null && IsExact(format))
        {
            // The parts themselves, each in its place, never one part of all their solids.
            var said = new List<Notice>(target.Notes);
            var whole = AssemblyExport.Exact(target, format, said);
            cancellationToken.ThrowIfCancellationRequested();
            return (format == ShapeFormat.Brep ? Breped(target, whole, said) : Stepped(target, whole, said, cancellationToken)) with
            {
                Bodies = target.Bodies.Count + target.Meshes.Count, BodyNames = [.. target.Assembly.Parts.Select(p => p.Name)],
            };
        }

        if (target.Meshes.Count > 0)
        {
            return WithMeshes(target, format, settings, progress, cancellationToken);
        }

        if (!IsExact(format) && shape is not Part)
        {
            if (target.HiddenHeld)
            {
                throw NeedsHidden(target, format);
            }

            if (target.Surfaces.Count == 0 && PointsAlone(target, format) is { } points)
            {
                throw points;
            }

            if (target.Surfaces.Count > 0 && target.Flat.Count > 0)
            {
                throw NoSolid(target, format);
            }

            if (target.Surfaces.Count > 0 && shape is not (Sketch or Curve))
            {
                throw new ShapeExportException($"{what} {(target.Surfaces.Count == 1 ? SurfaceRefused(format) : $"is surfaces, which have no thickness and enclose nothing; {TypeName(format)} holds solids")}.", SurfaceNotWritten)
                {
                    Try = InsteadOfSurface,
                };
            }

            throw new ShapeExportException(
                shape is Curve ? $"{what} is curves only; {TypeName(format)} needs a solid."
                               : $"{what} is sketches or curves, not solids; {TypeName(format)} needs solids. STEP and BREP take sketches.",
                "swarf.export-not-a-solid")
            {
                Try = NoSolidTry,
            };
        }

        if (shape is Curve)
        {
            throw new ShapeExportException($"{what} is curves only; {TypeName(format)} needs a solid or a sketch.", "swarf.export-not-a-solid");
        }

        if (shape is Part && target.Bodies.Count == 0 && !(IsExact(format) && (target.Surfaces.Count > 0 || target.Flat.Any(f => f.Shape is Sketch))))
        {
            // What is shown is nothing the file can be of alone. Where something hidden could have been in it, that is said,
            // with the way out; else what is shown is all there is.
            var shown = target.Flat.Count + target.Surfaces.Count > 0;
            if (shown && target.HiddenHeld)
            {
                throw NeedsHidden(target, format);
            }

            if (shown || !target.Partial && shape.Solids().Count == 0)
            {
                throw NoSolid(target, format);
            }

            throw new ShapeExportException($"Every body of {Lower(what)} is hidden in the view, so there's nothing to export.", "swarf.export-all-hidden")
            {
                Try = "Show a body (its eye in the list of bodies, or Show all) and export again.",
            };
        }

        var notes = new List<Notice>(target.Notes);
        if (IsExact(format) && target.Surfaces.Count == 0 && (shape.IsEmpty || shape.Edges().Count == 0))
        {
            // Points alone are something drawn, so never called empty.
            if (PointsAlone(target, format) is { } points)
            {
                throw points;
            }

            throw new ShapeExportException($"{what} is empty: there is nothing in it to write.", "swarf.export-nothing")
            {
                Try = "Draw something in the sketch first, or export another node.",
            };
        }

        if (IsExact(format))
        {
            var solids = target.Turned ? Turned(target) : target.Bodies.Select(b => b.Solid).ToList();
            if (target.Turned && !SetDown(target))
            {
                // An exact file has no mesh to rest on the bed by: with no lowest point known, it isn't written turned at all.
                throw new ShapeExportException($"{what} can't be turned for printing and set down on the bed: {NotBounded(target)}", Boxes.Code)
                {
                    Try = "Export it as drawn (no face chosen for the bed), or as an STL or 3MF, which are set down by their mesh; or " + Boxes.TryThis[..1].ToLowerInvariant() + Boxes.TryThis[1..],
                };
            }

            // With something left out, or turned, the whole shape can't be written, so what is shown and is no solid goes beside
            // them as shapes of its own, never merged into a solid, turned and set down with them. A surface is in its own list
            // only, so the shape is left out where it is surfaces and nothing else.
            var down = target.Turned ? TurnedAndDown(target).Down : 0;
            List<ModelShape> Beside(IReadOnlyList<ExportBeside> those) =>
                [.. those.Select(o => target.Turned ? new Assembly(Placed(o.Shape.Shape, target.Turn, down)) : o.Shape)];
            var (flat, surfaces) = (Beside(target.Flat), Beside(target.Surfaces));
            ModelShape? rest = target.Partial ? solids.Count + flat.Count > 0 ? new Part([.. solids, .. flat.Select(f => f.Shape)]) : null
                : surfaces.Count == 0 || shape is Part or Sketch && shape.Vertices().Count > 0 ? shape : null;
            List<ModelShape> all = rest is null ? surfaces : [rest, .. surfaces];
            var written = all is [var alone] ? alone : new Assembly(all);
            if (target.Turned)
            {
                notes.AddRange(MeshesBelowBed(target, solids));
                notes.AddRange(BelowBed([.. target.Flat, .. target.Surfaces], [.. flat, .. surfaces]));
            }

            if (format == ShapeFormat.Brep)
            {
                return Breped(target, written, notes);
            }

            return Stepped(target, PointsLaidOut(written), notes, cancellationToken);
        }

        // Turned for print, the solids are turned and set down first, as a STEP's are: Kerf meshes each as drawn and places
        // it last, so its triangles are the as-drawn ones turned.
        IReadOnlyList<ExportBody> bodies = target.Turned ? [.. Turned(target).Select((solid, i) => target.Bodies[i] with { Solid = solid })] : target.Bodies;
        if (target.Turned && !SetDown(target))
        {
            notes.Add(NotSetDownByBox(what, target));
        }

        List<BodyMesh> Meshed(IReadOnlyList<ExportBody> those, List<Notice> said)
        {
            var made = new List<BodyMesh>(those.Count);
            for (var i = 0; i < those.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var body = those[i];
                progress?.Report(new ExportProgress(i + 1, those.Count, body.Name));
                var called = body.Name ?? (those.Count == 1 ? Lower(what).TrimEnd(',') : $"body {i + 1}");
                made.Add(BodyMeshes.Mesh(body, called, settings, said, cancellationToken: cancellationToken));
            }

            return made;
        }

        var meshNotes = new List<Notice>();
        var meshes = Meshed(bodies, meshNotes);
        if (target.Turned)
        {
            // Set down by the mesh's lowest point, which is what a slicer rests on the bed: Kerf's tight box can lie a
            // little under it (0.005 mm, measured), so the solids are moved by what is left and meshed again, the same
            // triangles moved (Kerf meshes as drawn, and keeps a shape's triangulation).
            // Within a nanometre of the bed is on it: the turn's arithmetic leaves the lowest point some 1e-15 mm off, which
            // no printer or slicer sees, and meshing again for that would mesh nearly every turned part twice.
            var lowest = meshes.Min(m => m.Source!.ToPointArray().Min(p => p.Z));
            if (Math.Abs(lowest) > 1e-9)
            {
                bodies = [.. bodies.Select(b => b with { Solid = b.Solid.Translated(new Kerf.Geometry.Vector3D(0, 0, -lowest)) })];
                meshNotes.Clear();
                meshes = Meshed(bodies, meshNotes);
            }
        }

        notes.AddRange(meshNotes);
        if (format == ShapeFormat.Stl)
        {
            // One list of triangles: bodies that meet are said, as a slicer reads them as one surface touching itself.
            notes.AddRange(BodyMeshes.Meetings(meshes, [.. bodies.Select((b, i) => b.Name ?? $"body {i + 1}")], [.. bodies.Select(b => (Shape?)b.Solid)],
                                               settings, cancellationToken));
        }

        var triangles = meshes.Sum(m => (long)m.TriangleCount);
        if (triangles > BodyMeshes.MaxTriangles)
        {
            throw new ShapeExportException($"{what} would take {triangles:N0} triangles at a tolerance of {BodyMeshes.Tolerance(settings)}, more than {BodyMeshes.MaxTriangles:N0}.",
                                           "swarf.export-too-fine")
            {
                Try = InWords.Fixed("Choose a coarser export tolerance in the document's settings (select nothing, then Export tolerance): 0.05 mm is fine for a large print."),
            };
        }

        cancellationToken.ThrowIfCancellationRequested();
        var data = Written(format, meshes, target.Assembly, settings, notes, cancellationToken);
        return new ShapeFile(data, target.Node, notes) { Triangles = (int)triangles, Bodies = meshes.Count, BodyNames = [.. target.Bodies.Select(b => b.Name)], Turned = target.Turned };
    }

    // The refusal of what is shown where that is points and nothing else, as a sketch of hole centres is; null for any other. Where the
    // shapes are apart, those shown are counted: the whole has the hidden ones in it.
    private static ShapeExportException? PointsAlone(ExportTarget target, ShapeFormat format)
    {
        var shown = target.Partial || target.Flat.Count > 0 ? target.Flat.Select(f => f.Shape).ToList() : [target.Shape];
        var points = shown.Sum(s => s.IsEmpty ? 0 : s.Vertices().Count);
        return points == 0 || shown.Any(s => !s.IsEmpty && s.Edges().Count > 0) ? null : new ShapeExportException(
            $"{target.What} is {(points == 1 ? "a point" : $"{points} points")} and nothing else, with no line, face or solid; {TypeName(format)} needs {(IsExact(format) ? "a solid, or a sketch with a line or a shape in it" : "a solid")}.",
            IsExact(format) ? "swarf.export-nothing" : "swarf.export-not-a-solid")
        {
            Try = "Points say where holes and copies go: export the solid they are used on" + (IsExact(format) ? ", or put them in a list with one, and the file holds both." : "."),
        };
    }

    // A STEP of a shape, by Kerf's writer.
    private static ShapeFile Stepped(ExportTarget target, ModelShape written, List<Notice> notes, CancellationToken cancellationToken)
    {
        const ShapeFormat format = ShapeFormat.Step;
        using var stream = new MemoryStream();
        var result = Exporters3D.ExportStep(written, stream, StepWriteOptions.Default with { Timestamp = StepTimestamp }, cancellationToken);
        if (result.IsFailure)
        {
            var error = Explain.Error("export", null, null, ErrorValue.From([.. result.Diagnostics]));
            throw new ShapeExportException($"Kerf couldn't write the {TypeName(format)}.", "swarf.export-kerf-refused") { Detail = error.CarryingDetail };
        }

        notes.AddRange(Explain.Notices("export", null, null, Notice.Of(result.Diagnostics)));
        return new ShapeFile(Marked(stream.ToArray()), target.Node, notes) { Bodies = target.Bodies.Count, BodyNames = [.. target.Bodies.Select(b => b.Name)], Turned = target.Turned };
    }

    /// <summary>
    /// A BREP of the shape, in OCCT's text format by Kerf's writer, after a line of Swarf's mark. The triangles Kerf may be
    /// keeping on the faces (the view's, an earlier mesh's) are left out: they aren't the shape, and would make the file
    /// differ by what was looked at before it was written.
    /// </summary>
    private static ShapeFile Breped(ExportTarget target, ModelShape shape, List<Notice> notes)
    {
        using var stream = new MemoryStream();
        stream.Write(System.Text.Encoding.ASCII.GetBytes(BrepMark + "\n"));
        var result = Brep.Write(shape.Shape, stream, BrepWriteOptions.Default with { WithTriangles = false });
        if (result.IsFailure)
        {
            var error = Explain.Error("export", null, null, ErrorValue.From([.. result.Diagnostics]));
            throw new ShapeExportException($"Kerf couldn't write the {TypeName(ShapeFormat.Brep)}.", "swarf.export-kerf-refused") { Detail = error.CarryingDetail };
        }

        notes.AddRange(Explain.Notices("export", null, null, Notice.Of(result.Diagnostics)));
        return new ShapeFile(stream.ToArray(), target.Node, notes)
        {
            Bodies = target.Bodies.Count, BodyNames = [.. target.Bodies.Select(b => b.Name)], Turned = target.Turned, Remarks = [BrepHoldsShapesAlone],
        };
    }

    /// <summary>
    /// A STEP or a BREP of a target with meshes among it (C28, the owner's ruling of 4 December 2026): each mesh written as the solid
    /// it bounds, made as wherever a mesh is taken as a solid (<see cref="Imports.MeshTaken"/>), its warnings said with the
    /// file. A mesh that bounds none refuses the whole file, naming it, its file and why: a STEP that quietly lacked a part
    /// would look complete once it left Swarf.
    /// </summary>
    private static ShapeFile MeshesAsSolids(ExportTarget target, ShapeFormat format, ExportSettings settings, IProgress<ExportProgress>? progress, CancellationToken cancellationToken)
    {
        var bodies = new List<ExportBody>();
        var notes = new List<Notice>(target.Notes);
        foreach (var mesh in target.Meshes.GroupBy(m => m.Showing ?? m.Source ?? (object)m).Select(g => g.First()))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (mesh.Source is not { } source)
            {
                throw new ShapeExportException($"{target.What} holds an imported mesh ({Called(mesh)}) whose solid isn't known, so it can't be written as {TypeName(format)}.", "swarf.export-not-a-solid");
            }

            var label = mesh.Label is { } l ? $"\"{l}\"" : null;
            switch (Imports.MeshTaken.Of(source, label, format == ShapeFormat.Brep ? "A BREP file" : "A STEP file"))
            {
                case ErrorValue error:
                    // A fault (Kerf's solid not valid) carries its code in brackets, as every fault said as words does.
                    throw new ShapeExportException($"{target.What} can't be written as {(format == ShapeFormat.Brep ? "BREP" : "STEP")}. {error.Carrying.Message}" + (FaultCodes.IsFault(error.Code) ? $" ({error.Code})" : ""), error.Code)
                    {
                        Try = $"Leave that node out of the export, or mend the mesh. {error.Carrying.Try}".Trim(),
                        Detail = error.CarryingDetail,
                    };
                case PartValue made:
                    var solids = made.Part.Solids().Select(x => (Shape)x).ToList();
                    for (var i = 0; i < solids.Count; i++)
                    {
                        // A 3MF's solid by its body's name, after its node's where it has one, as the view's list names it.
                        var body = made.BodyNames.ElementAtOrDefault(i);
                        var name = body is null ? mesh.Label : mesh.Label is { } of ? BodyName(of, 0, 1, body) : body;
                        bodies.Add(new ExportBody(name, solids[i]));
                    }

                    notes.AddRange(made.Warnings.Where(w => !w.Note && !notes.Any(n => n.Code == w.Code && n.Message == w.Message)).ToList());
                    break;
            }
        }

        if (target.Shape is Part whole)
        {
            // The whole shape (its sketches too, where a list holds some) with the meshes' solids beside it; or, where bodies
            // were left out or are turned, the bodies alone, as without a mesh.
            List<ExportBody> all = [.. target.Bodies, .. bodies];
            return Write(target with { Meshes = [], Notes = notes, Bodies = all, Resting = target.Bodies.Count, Shape = new Part([whole.Shape, .. bodies.Select(b => b.Solid)]) }, format, settings, progress, cancellationToken);
        }

        if (target.Shape is not Sketch)
        {
            return Write(target with { Meshes = [], Notes = notes, Bodies = bodies, Partial = true, Shape = new Part(bodies.Select(b => b.Solid)) }, format, settings, progress, cancellationToken);
        }

        // Sketches beside the meshes: both written, as a list of solids and sketches is, and any surfaces with them; where some
        // are hidden, those shown alone (never
        // turned: a mesh has no face of a solid to put on the bed).
        return Write(target with
        {
            Meshes = [], Notes = notes, Bodies = bodies, Surfaces = target.Partial ? target.Surfaces : [], Flat = target.Partial ? target.Flat : [],
            Shape = new Assembly([target.Shape, new Part(bodies.Select(b => b.Solid)), .. target.Surfaces.Select(x => x.Shape)]),
        }, format, settings, progress, cancellationToken);
    }

    /// <summary>
    /// Writes a target with imported meshes among it (a list's STL beside its solids, or a mesh alone): an STL or a 3MF
    /// writes the solids meshed as ever and each mesh with its own triangles as imported (to single precision, as both
    /// formats keep points), in the list's order, a 3MF each as an object of its own, named; a STEP, which holds exact
    /// solids and sketches, writes those and says each mesh it left out by name, and refuses where there are only meshes.
    /// What isn't sound about a mesh is said with the file, as its import said it.
    /// </summary>
    private static ShapeFile WithMeshes(ExportTarget target, ShapeFormat format, ExportSettings settings, IProgress<ExportProgress>? progress,
                                        CancellationToken cancellationToken)
    {
        var what = target.What;
        var names = string.Join(", ", target.Meshes.Select(Called));
        var many = target.Meshes.Count > 1;
        if (IsExact(format))
        {
            return MeshesAsSolids(target, format, settings, progress, cancellationToken);
        }

        // Too many triangles in the meshes themselves: no tolerance can help, so said as the meshes' own size.
        var imported = target.Meshes.Sum(m => (long)m.Mesh.Corners.Length / 3);
        if (imported > BodyMeshes.MaxTriangles)
        {
            throw new ShapeExportException($"The imported {(many ? "meshes" : "mesh")} ({names}) {(many ? "hold" : "holds")} {imported:N0} triangles, more than Swarf writes ({BodyMeshes.MaxTriangles:N0}).",
                                           "swarf.export-mesh-too-large")
            {
                Try = "Make the mesh smaller (fewer triangles) in the program it came from, and import it again.",
            };
        }

        // Each imported mesh as Kerf's face of its triangles, and what isn't sound about it said: written as imported,
        // never to the export's tolerance, so a file with a hole in it never goes to the slicer as if it were whole.
        // Separate pieces are no fault (an STL of several parts is pieces), unless they cross, which the crossings say.
        var notes = new List<Notice>(target.Notes);
        var faces = new List<Shape>(target.Meshes.Count);
        foreach (var mesh in target.Meshes)
        {
            faces.Add(Imports.MeshImport.FaceOf(mesh.Mesh, cancellationToken) ??
                      throw new ShapeExportException($"Kerf couldn't take {Called(mesh)}'s triangles to write them.", "swarf.export-not-meshed"));
            var h = mesh.Health;
            if (!(h.Closed && h.FlippedEdges == 0 && !h.InsideOut && h.Degenerate == 0 && h.Crossings == 0))
            {
                notes.Add(new Notice("swarf.export-mesh-unsound", $"{Capital(Called(mesh))}, an imported mesh, is written as it was imported, and it isn't sound: {h.Carrying}.")
                {
                    Try = "Mend it in the program it came from, or look at it in the slicer before printing.",
                });
            }
        }

        // Turned for print: the solids are turned and set down as without a mesh (Turned), resting on the face chosen for
        // the bed as the print checks checked them, and each mesh is turned and moved with them, so it stays where it is
        // beside them. Moving the solids off their face to suit a mesh would print them other than checked.
        IReadOnlyList<ExportBody> bodies = target.Bodies;
        if (target.Turned)
        {
            var (solids, down) = TurnedAndDown(target);
            if (!SetDown(target))
            {
                notes.Add(NotSetDownByBox(what, target));
            }

            bodies = [.. solids.Select((solid, i) => target.Bodies[i] with { Solid = solid })];
            faces = [.. faces.Select(f => Placed(f, target.Turn, down))];
        }

        var total = bodies.Count + faces.Count;
        List<BodyMesh> Meshed(IReadOnlyList<ExportBody> those, IReadOnlyList<Shape> theirs, List<Notice> said)
        {
            // In the list's order: each mesh before the bodies that came after it.
            var made = new List<BodyMesh>(total);
            var m = 0;
            for (var i = 0; i <= those.Count; i++)
            {
                for (; m < target.Meshes.Count && target.Meshes[m].Before <= i; m++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    progress?.Report(new ExportProgress(made.Count + 1, total, target.Meshes[m].Name));
                    made.Add(BodyMeshes.Imported(target.Meshes[m], theirs[m], Called(target.Meshes[m]), settings, said, cancellationToken));
                }

                if (i < those.Count)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    progress?.Report(new ExportProgress(made.Count + 1, total, those[i].Name));
                    made.Add(BodyMeshes.Mesh(those[i], those[i].Name ?? $"body {i + 1}", settings, said, cancellationToken: cancellationToken));
                }
            }

            return made;
        }

        var meshNotes = new List<Notice>();
        var meshes = Meshed(bodies, faces, meshNotes);
        if (target.Turned && meshes.Any(m => !m.Imported))
        {
            // Set down by the solids' meshed lowest point, as without a mesh (Kerf's tight box can lie a little under it),
            // and the meshes moved by the same.
            var lowest = meshes.Where(m => !m.Imported).Min(m => m.Source!.ToPointArray().Min(p => p.Z));
            if (Math.Abs(lowest) > 1e-9)
            {
                var by = new Kerf.Geometry.Vector3D(0, 0, -lowest);
                bodies = [.. bodies.Select(b => b with { Solid = b.Solid.Translated(by) })];
                faces = [.. faces.Select(f => f.Translated(by))];
                meshNotes.Clear();
                meshes = Meshed(bodies, faces, meshNotes);
            }

            for (var m = 0; m < target.Meshes.Count; m++)
            {
                var below = -Boxes.Of(faces[m]).Box.Minimum.Z; // an imported mesh's faces, flat, which Kerf always bounds
                if (below > PrintBelow)
                {
                    notes.Add(new Notice("swarf.export-mesh-below-bed",
                                         $"{Capital(Called(target.Meshes[m]))}, an imported mesh, reaches {InWords.Figure(below, NumberValue.Format(Math.Round(below, 3)), 3)} mm below the bed once turned for printing: " +
                                         "the solids rest on the face chosen for the bed, and the mesh is moved with them, so it stays where it is beside them. " +
                                         (format == ShapeFormat.Stl
                                             ? "An STL is one list of triangles, so a slicer lifts the whole onto the bed: the solids then stand in the air above their face."
                                             : format == ShapeFormat.Gltf ? "It is written there."
                                             : "Most slicers drop that object onto the bed on its own, or cut off what is below it."))
                    {
                        Try = "Move the mesh up in the model; or export as drawn; or export the mesh in a list of its own.",
                    });
                }
            }
        }

        notes.AddRange(meshNotes);
        if (format == ShapeFormat.Stl)
        {
            // As without a mesh: the meshes are in the list's order, the solids' among them in theirs.
            var (called, solids, next, mesh) = (new List<string>(meshes.Count), new List<Shape?>(meshes.Count), 0, 0);
            foreach (var made in meshes)
            {
                if (made.Imported)
                {
                    called.Add(Called(target.Meshes[mesh++]));
                    solids.Add(null);
                }
                else
                {
                    called.Add(bodies[next].Name ?? $"body {next + 1}");
                    solids.Add(bodies[next++].Solid);
                }
            }

            notes.AddRange(BodyMeshes.Meetings(meshes, called, solids, settings, cancellationToken));
        }

        var triangles = meshes.Sum(m => (long)m.TriangleCount);
        if (triangles > BodyMeshes.MaxTriangles)
        {
            throw new ShapeExportException($"{what} would take {triangles:N0} triangles at a tolerance of {BodyMeshes.Tolerance(settings)} ({imported:N0} of them the imported {(many ? "meshes'" : "mesh's")}), more than {BodyMeshes.MaxTriangles:N0}.",
                                           "swarf.export-too-fine")
            {
                Try = InWords.Fixed("Choose a coarser export tolerance in the document's settings (select nothing, then Export tolerance): 0.05 mm is fine for a large print."),
            };
        }

        cancellationToken.ThrowIfCancellationRequested();
        var data = Written(format, meshes, target.Assembly, settings, notes, cancellationToken);
        return new ShapeFile(data, target.Node, notes)
        {
            Triangles = (int)triangles, Bodies = meshes.Count, BodyNames = [.. meshes.Select(m => m.Name)], Turned = target.Turned,
        };
    }

    // How far below the bed a mesh's point may be and still be on it: a float's step at a model's size, not a reach.
    private const double PrintBelow = 1e-3;

    private const string NoSolidTry = "Extrude or revolve a sketch, or sweep one along a curve, and export the solid that makes.";

    // Why nothing here can be written where there is no solid among sketches, curves and surfaces, each kind named.
    private static ShapeExportException NoSolid(ExportTarget target, ShapeFormat format)
    {
        static string Some(int n, string one, string many) => n == 1 ? $"a {one}" : $"{n} {many}";
        var sketches = target.Flat.Count(f => f.Shape is Sketch);
        List<string> held = [];
        if (sketches > 0)
        {
            held.Add(Some(sketches, "sketch", "sketches"));
        }

        if (target.Flat.Count > sketches)
        {
            held.Add(Some(target.Flat.Count - sketches, "curve", "curves"));
        }

        if (target.Surfaces.Count > 0)
        {
            held.Add(Some(target.Surfaces.Count, "surface", "surfaces"));
        }

        var what = held.Count == 0 ? "no solid" : (held.Count == 1 ? held[0] : string.Join(", ", held[..^1]) + " and " + held[^1]) + ", and no solid";
        return new ShapeExportException($"{target.What} holds {what}; {TypeName(format)} {(IsExact(format) ? "needs a solid, a sketch or a surface" : "holds solids alone")}.",
                                        target.Surfaces.Count > 0 ? SurfaceNotWritten : "swarf.export-not-a-solid")
        {
            Try = target.Surfaces.Count > 0 ? InsteadOfSurface
                : IsExact(format) ? "Sweep something along the curve, or close it into a sketch, and export that."
                : NoSolidTry,
        };
    }

    // Why nothing is written where only what the format can't be of alone is shown, and what it could be of is hidden.
    private static ShapeExportException NeedsHidden(ExportTarget target, ShapeFormat format) =>
        new($"Every {(IsExact(format) ? "solid, mesh, sketch or surface" : "solid or mesh")} of {Lower(target.What)} is hidden in the view, and {TypeName(format)} needs one, so there's nothing to export.", "swarf.export-all-hidden")
        {
            Try = "Show a body (its eye in the list of bodies, or Show all) and export again.",
        };

    // What a STEP is written of: the shape as it is, or, where a list's sketch has points beside a face or a curve, its shapes laid
    // out side by side. Kerf 0.12.1 loses such points from a STEP, saying nothing, wherever the sketch is one shape within
    // another (Kerf request 131), and keeps them side by side. A BREP keeps them either way.
    private static ModelShape PointsLaidOut(ModelShape shape)
    {
        static bool Loses(Kerf.Topology.Shape s) => s.Type == ShapeKind.Compound && s.Children.ToList() is var held
            && ((held.Any(c => c.Type == ShapeKind.Vertex) && held.Any(c => c.Type != ShapeKind.Vertex)) || held.Any(Loses));
        static IEnumerable<Kerf.Topology.Shape> Leaves(Kerf.Topology.Shape s) => s.Type == ShapeKind.Compound ? s.Children.SelectMany(Leaves) : [s];
        return shape.Shape is { Type: ShapeKind.Compound } whole && whole.Children.Any(Loses) ? new Part([.. Leaves(whole)]) : shape;
    }

    // The bodies the turned export is set down by: the model's own solids, never a mesh beside them.
    private static IEnumerable<ExportBody> Resting(ExportTarget target) => target.Bodies.Take(target.Resting ?? target.Bodies.Count);

    // Each imported mesh written as a solid beside them that reaches below the bed once turned, as an STL says it; one above it
    // is a normal design (a mesh on top of a solid), so isn't said. A mesh of several pieces is one, by its lowest.
    private static IEnumerable<Notice> MeshesBelowBed(ExportTarget target, IReadOnlyList<Shape> placed)
    {
        var meshes = Enumerable.Range(0, placed.Count).Skip(target.Resting ?? placed.Count).Select(i => (target.Bodies[i].Name, Box: Boxes.Of(placed[i])))
                               .Where(m => m.Box.IsKnown && !m.Box.Box.IsEmpty).GroupBy(m => m.Name, m => m.Box.Box.Minimum.Z);
        foreach (var mesh in meshes)
        {
            var below = -mesh.Min();
            if (below <= PrintBelow)
            {
                continue;
            }

            yield return new Notice("swarf.export-mesh-below-bed",
                                    $"{Capital(mesh.Key ?? "the imported mesh")}, an imported mesh, reaches {InWords.Figure(below, NumberValue.Format(Math.Round(below, 3)), 3)} mm below the bed once turned for printing: " +
                                    "the solids are set down on the bed, and the mesh is turned and moved with them, so it stays where it is beside them.")
            {
                Try = "Move the mesh up in the model, the way up it prints; or export as drawn; or export the mesh in a list of its own.",
            };
        }
    }

    // What beside the solids is below the bed once turned with them: it stays where it is beside them, so it is said.
    private static IEnumerable<Notice> BelowBed(IReadOnlyList<ExportBeside> those, IReadOnlyList<ModelShape> placed)
    {
        for (var i = 0; i < those.Count; i++)
        {
            var box = Boxes.Of(placed[i].Shape);
            if (box.IsKnown && !box.Box.IsEmpty && -box.Box.Minimum.Z is var below && below > PrintBelow)
            {
                yield return new Notice("swarf.export-beside-below-bed",
                                        $"{Capital(those[i].Name)}, a {(those[i].Shape is Sketch ? "sketch" : those[i].Shape is Curve ? "curve" : "surface")}, reaches {InWords.Figure(below, NumberValue.Format(Math.Round(below, 3)), 3)} mm below the bed once turned for printing: " +
                                        "it is turned and set down with the solids, so it stays where it is beside them.")
                {
                    // No file is of a curve alone.
                    Try = those[i].Shape is Curve ? "Export as drawn." : "Export as drawn, or export it on its own.",
                };
            }
        }
    }

    // A mesh as a message names it.
    private static string Called(ExportMesh mesh) => mesh.Name ?? "the imported mesh";

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    // A shape turned the way up the part prints and moved down by as much as the solids were set down.
    private static Shape Placed(Shape shape, (Kerf.Geometry.Vector3D Axis, double Degrees)? turn, double down)
    {
        var turned = turn is var (axis, degrees) ? shape.Rotated(Axis3D.Through(Kerf.Geometry.Point3D.Origin, axis), Angle.FromDegrees(degrees)) : shape;
        return down != 0 ? turned.Translated(new Kerf.Geometry.Vector3D(0, 0, -down)) : turned;
    }

    // The solids turned the way up they print and set down on Z = 0, by Kerf's tight bounds: a STEP's, and a mesh file's
    // before they are meshed.
    private static List<Shape> Turned(ExportTarget target) => TurnedAndDown(target).Solids;

    // Whether the solids, turned, can be set down by their boxes (C32): not where Kerf can't bound one (a damaged face),
    // whose lowest point by its box would be 1e100 below the bed. A mesh file is set down by its mesh's lowest point after,
    // as always; a STEP is refused.
    private static bool SetDown(ExportTarget target) => Resting(target).All(b => Boxes.Of(b.Solid).IsKnown);

    // Why a body can't be set down by its box: the first one's own words, and Kerf's where it gave them.
    // (Not FirstOrDefault: a Boxed's default is an unknown box, so it can't tell none from one.)
    private static string NotBounded(ExportTarget target) =>
        Resting(target).Select(b => Boxes.Of(b.Solid)).Where(b => !b.IsKnown).Select(b => b.Said).FirstOrDefault() ?? Boxes.Words + ".";

    private static Notice NotSetDownByBox(string what, ExportTarget target) =>
        new(Boxes.Code, $"{what} was turned for printing and set down on the bed by its mesh's lowest point alone: {NotBounded(target)}")
        {
            Try = "Look at it in the slicer before printing. " + Boxes.TryThis,
        };

    // The solids turned and set down, and how far they were set down, so what goes beside them can be moved by as much.
    // Where a solid can't be bounded (SetDown), they are turned only: never moved by a figure that isn't one.
    private static (List<Shape> Solids, double Down) TurnedAndDown(ExportTarget target)
    {
        var solids = target.Bodies.Select(b => b.Solid).ToList();
        if (target.Turn is var (axis, degrees))
        {
            var turn = Axis3D.Through(Kerf.Geometry.Point3D.Origin, axis);
            solids = [.. solids.Select(s => s.Rotated(turn, Angle.FromDegrees(degrees)))];
        }

        if (!SetDown(target))
        {
            return (solids, 0);
        }

        var lowest = solids.Take(target.Resting ?? solids.Count).Min(s => Boxes.Of(s).Box.Minimum.Z);
        return Math.Abs(lowest) > 0 ? ([.. solids.Select(s => s.Translated(new Kerf.Geometry.Vector3D(0, 0, -lowest)))], lowest) : (solids, 0);
    }

    // The meshes checked, written by Kerf's writers as they are (Kerf 0.10.0, its decision 4703): an STL of every body's
    // triangles in one list, under Swarf's header; a 3MF of an object and a build item for each body, named where it has a
    // name, standing where its points are, its Application Swarf's mark. Each point is written in single precision, as each
    // file holds it. The tolerance and angle are the document's, though Kerf meshes nothing here but a glTF's solids: the meshes are made already.
    // Kerf's warnings on a file it wrote are said with the export's own, never dropped.
    private static byte[] Written(ShapeFormat format, List<BodyMesh> meshes, ExportAssembly? assembly, ExportSettings settings, List<Notice> notes, CancellationToken cancellationToken)
    {
        // Kerf's writers take a file's mesh (Kerf 0.10.0's TriangleMesh): the checked mesh's triangles on its shared points,
        // as they were written before. An STL and a 3MF hold points and triangles alone, and a slicer wants each point once. A
        // glTF holds a normal at each point too, which is how it is lit, so a point on an edge must be there once for each face
        // that meets it: Kerf is given the solid, and meshes it as it was meshed for the checks, giving each face its own points
        // with its surface's normals. That it is the same mesh is checked after (SameTriangles). An imported mesh has no faces:
        // its points are split where it turns sharply (BodyMeshes.Shaded).
        var parts = meshes.Select(m => format == ShapeFormat.Gltf && m.Solid is { } solid
                              ? ModelNode.Part(solid, m.Name, m.Colour)
                              : ModelNode.Part(Mesh(m), m.Name, format == ShapeFormat.Gltf || assembly is not null ? m.Colour : null)).ToList();
        if (assembly is not null)
        {
            // An object, or a node, for each part, by its name, so each is moved on its own; one of several bodies holds them, and an assembly in it (C36)
            // holds its parts. Each mesh stands where it is in the whole, so none of them is placed.
            var next = 0;
            parts = [.. assembly.Nested((p, _) => p.Bodies == 1 ? parts[next++] : ModelNode.Assembly([.. Enumerable.Range(0, p.Bodies).Select(_ => parts[next++])], p.Name),
                                        (part, _, within) => ModelNode.Assembly(within, part.Name))];
        }

        Kerf.Meshing.TriangleMesh Mesh(BodyMesh m)
        {
            var mesh = m.Source?.ToTriangleMesh() ?? throw new InvalidOperationException("A body's mesh has no mesh of Kerf's to write.");
            return format == ShapeFormat.Gltf ? BodyMeshes.Shaded(mesh, cancellationToken) : mesh;
        }

        var (tolerance, angle) = (settings.Millimetres, settings.Degrees * Math.PI / 180);
        using var stream = new MemoryStream();
        var result = format == ShapeFormat.Gltf
            ? Gltf.Write(ModelNode.Assembly(parts), stream,
                         new GltfWriteOptions { Binary = true, Producer = Mark, LinearDeflection = tolerance, AngularDeflection = Angle.FromRadians(angle) }, cancellationToken)
            : format == ShapeFormat.Stl
            ? Kerf.Exchange.Stl.Write(Kerf.Exchange.ModelNode.Assembly(parts), stream,
                                      new Kerf.Exchange.StlWriteOptions { Producer = StlHeader, LinearDeflection = tolerance, AngularDeflection = Angle.FromRadians(angle) }, cancellationToken)
            : Kerf.Exchange.ThreeMf.Write(parts, stream, new Kerf.Exchange.ThreeMfWriteOptions { Producer = Mark, LinearDeflection = tolerance, AngularDeflection = Angle.FromRadians(angle) }, cancellationToken);
        if (result.IsFailure)
        {
            throw new ShapeExportException($"Kerf couldn't write the {TypeName(format)}.", "swarf.export-kerf-refused")
            {
                Detail = string.Join(" ", result.Diagnostics.Where(d => d.IsError).Select(d => d.Message)),
            };
        }

        // What Kerf warned of in meshing a solid is said already, in Swarf's words by the body's name; a glTF's writer, meshing
        // it again, warns of it again.
        var said = format == ShapeFormat.Gltf ? meshes.SelectMany(m => m.Warned).ToHashSet() : [];
        notes.AddRange(Explain.Notices("export", null, null, Notice.Of([.. result.Diagnostics.Where(d => !said.Contains(d.Code))])));
        var data = stream.ToArray();
        if (format == ShapeFormat.Gltf)
        {
            SameTriangles(data, meshes);
        }

        return data;
    }

    // That a glTF holds the meshes checked: as many triangles for each body, in the bodies' order. The checks (closed, within
    // the tolerance, not inside out) are of Swarf's mesh of each solid, and Kerf meshes the solid again as it writes it, by the
    // same options and so the same way; a file that isn't what was checked is never written.
    private static void SameTriangles(byte[] glb, List<BodyMesh> meshes)
    {
        using var json = System.Text.Json.JsonDocument.Parse(glb.AsMemory(20, (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(12))));
        var root = json.RootElement;
        var written = new List<int>();
        void Walk(int at)
        {
            var node = root.GetProperty("nodes")[at];
            if (node.TryGetProperty("mesh", out var mesh))
            {
                written.Add(root.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray()
                    .Sum(p => root.GetProperty("accessors")[p.GetProperty("indices").GetInt32()].GetProperty("count").GetInt32() / 3));
            }

            if (node.TryGetProperty("children", out var children))
            {
                foreach (var child in children.EnumerateArray())
                {
                    Walk(child.GetInt32());
                }
            }
        }

        foreach (var node in root.GetProperty("scenes")[0].GetProperty("nodes").EnumerateArray())
        {
            Walk(node.GetInt32());
        }

        if (!written.SequenceEqual(meshes.Select(m => m.TriangleCount)))
        {
            throw new ShapeExportException("Kerf wrote other triangles to the glTF than the mesh Swarf checked, so the file isn't written.", "swarf.export-not-meshed")
            {
                Try = "This is a fault in Swarf or Kerf, not in your model: please report it with the file. A 3MF of it can still be written.",
                Detail = InWords.NotKerfs($"Triangles checked: {string.Join(", ", meshes.Take(20).Select(m => m.TriangleCount))}; written: {string.Join(", ", written.Take(20))}."),
            };
        }
    }

    // A STEP's text with Swarf's mark on the line after its first, with the file's own line end.
    private static byte[] Marked(byte[] step)
    {
        var end = Array.IndexOf(step, (byte)'\n');
        if (end < 0)
        {
            return step;
        }

        var newline = end > 0 && step[end - 1] == '\r' ? "\r\n" : "\n";
        return [.. step.AsSpan(0, end + 1), .. System.Text.Encoding.ASCII.GetBytes(StepMark + newline), .. step.AsSpan(end + 1)];
    }

    // "The graph's result, node 4," as it reads mid-sentence.
    /// <summary>What an export is of (<see cref="ExportTarget.What"/>) as it reads within a sentence.</summary>
    public static string Lower(string what) => what.StartsWith("The ", StringComparison.Ordinal) || what.StartsWith("What ", StringComparison.Ordinal) ? char.ToLowerInvariant(what[0]) + what[1..] : what;
}
