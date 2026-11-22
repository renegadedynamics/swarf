using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Export;

/// <summary>The file formats a graph's result can be written as, for printing, cutting or other CAD programs.</summary>
public enum ShapeFormat
{
    /// <summary>A mesh, for 3D printing (binary STL).</summary>
    Stl,

    /// <summary>A mesh with units, for 3D printing (3MF).</summary>
    ThreeMf,

    /// <summary>Exact geometry, for other CAD programs (STEP AP214).</summary>
    Step,
}

/// <summary>A file written: its bytes, what it holds, and any warnings Kerf gave (loud, not wrong).</summary>
public sealed record ShapeFile(byte[] Data, NodeId Node, IReadOnlyList<Notice> Warnings);

/// <summary>Why a result couldn't be written.</summary>
public sealed class ShapeExportException(string message) : Exception(message)
{
    /// <summary>Kerf's own words, where Kerf couldn't write the file: shown after the message, never in its place (D17).</summary>
    public string? Detail { get; init; }
}

/// <summary>
/// Writes a graph's result as STL, 3MF or STEP with Kerf's exporters, in millimetres. The result is the last top-level
/// node's, as the C# export's method returns (C9), so the file and the code agree. A mesh is made to the document's own
/// export settings (D18 of docs/format-4.md): no facet stands further off the true surface than its tolerance, and no
/// two along a curve turn by more than its angle. So the same file exports the same mesh from the app, the command line
/// and an assistant, whatever a later Swarf's defaults are. Kerf's warnings about the mesh are passed on.
/// </summary>
public static class ShapeExport
{
    public static string Extension(ShapeFormat format) => format switch
    {
        ShapeFormat.Stl => "stl",
        ShapeFormat.ThreeMf => "3mf",
        _ => "step",
    };

    public static string TypeName(ShapeFormat format) => format switch
    {
        ShapeFormat.Stl => "STL mesh",
        ShapeFormat.ThreeMf => "3MF mesh",
        _ => "STEP model",
    };

    /// <summary>
    /// Writes a graph's result, given its nodes' results. Throws <see cref="ShapeExportException"/>, saying why, when
    /// there's nothing to write: no nodes, a result still being worked out, an error, or not a shape the format takes
    /// (STL and 3MF take a solid; STEP a solid or a sketch).
    /// </summary>
    public static ShapeFile Write(Graph graph, IReadOnlyDictionary<NodeId, Value> results, ShapeFormat format, CancellationToken cancellationToken = default)
    {
        if (graph.Nodes.Count == 0)
        {
            throw new ShapeExportException("The graph has no nodes, so there's nothing to export.");
        }

        // The graph's result passes over the nodes that are off, as the model does (D2, "Suppress").
        var last = graph.Nodes.LastOrDefault(n => results.GetValueOrDefault(n.Id) is not OffValue { Passed: null }) ?? graph.Nodes[^1];
        return Write(graph, results, format, last.Id, cancellationToken);
    }

    /// <summary>
    /// Writes one node's result (release-0.1.0.md, B7): a part on the way to the graph's result, say, or one of several
    /// parts a graph makes. Throws <see cref="ShapeExportException"/>, saying why, as the graph's result does.
    /// </summary>
    public static ShapeFile Write(Graph graph, IReadOnlyDictionary<NodeId, Value> results, ShapeFormat format, NodeId nodeId, CancellationToken cancellationToken = default)
    {
        // A node in the graph's tree, a block's included; a function's body has no results of its own to write.
        if (graph.Find(nodeId) is not { Function: null } place)
        {
            throw new ShapeExportException("That node isn't in the graph's nodes, so there's nothing to export.");
        }

        var node = place.Node;
        var index = graph.IndexOf(nodeId);
        var name = node.Name is { } n ? $" ({n})" : "";
        var what = index >= 0 && graph.Nodes.Skip(index + 1).All(n => results.GetValueOrDefault(n.Id) is OffValue { Passed: null }) ? $"The graph's result, node {index + 1}{name},"
            : index >= 0 ? $"Node {index + 1}{name}"
            : node.Name is { } inBlock ? $"The node {inBlock}" : "The selected node";
        // A node that is off is exported as the model shows it: what it hands on, which is its base's.
        var value = results.GetValueOrDefault(node.Id) switch
        {
            OffValue { Passed: { } passed } => passed,
            OffValue => throw new ShapeExportException($"{what} is suppressed, or off with a node that is, and hands nothing on: there's nothing to export. Switch it back on, or export another node."),
            var given => given,
        };
        ModelShape shape = value switch
        {
            null => throw new ShapeExportException($"{what} is still being worked out; try again when it's done."),
            ErrorValue e => throw new ShapeExportException($"{what} failed: {e.Message}"),
            PartValue p => p.Part,
            SketchValue s when format == ShapeFormat.Step => s.Sketch,
            var v => throw new ShapeExportException(
                $"{what} is {v.Summary}; {TypeName(format)} needs a solid{(format == ShapeFormat.Step ? " or a sketch" : "")}."),
        };

        var file = Write(shape, node.Id, what, format, graph.Settings.Export, cancellationToken);
        return HandingOn.Said(graph) is { } off ? file with { Warnings = [off, .. file.Warnings] } : file;
    }

    /// <summary>
    /// Writes a shape a node stands for that isn't its own value: a list's or a group's shapes together, as the view
    /// shows them (C8, 0.2.0: export what's shown). <paramref name="what"/> names it in messages.
    /// </summary>
    public static ShapeFile Write(ModelShape shape, NodeId node, string what, ShapeFormat format, ExportSettings settings, CancellationToken cancellationToken = default)
    {
        if (format != ShapeFormat.Step && shape is not Part)
        {
            throw new ShapeExportException($"{what} is sketches or curves, not solids; {TypeName(format)} needs solids. STEP takes sketches.");
        }

        if (shape is Curve)
        {
            throw new ShapeExportException($"{what} is curves only; {TypeName(format)} needs a solid{(format == ShapeFormat.Step ? " or a sketch" : "")}.");
        }

        using var stream = new MemoryStream();
        var (linear, angular) = Deflections(shape, settings);
        var result = format switch
        {
            ShapeFormat.Stl => Exporters3D.ExportStl(shape, stream, StlExportOptions.Default with { LinearDeflection = linear, AngularDeflection = angular },
                                                     cancellationToken),
            ShapeFormat.ThreeMf => Exporters3D.Export3mf(shape, stream, ThreeMfExportOptions.Default with { LinearDeflection = linear, AngularDeflection = angular },
                                                         cancellationToken),
            _ => Exporters3D.ExportStep(shape, stream, cancellationToken: cancellationToken),
        };
        if (result.IsFailure)
        {
            var error = Explain.Error("export", null, null, ErrorValue.From([.. result.Diagnostics]));
            throw new ShapeExportException($"Kerf couldn't write the {TypeName(format)}.") { Detail = error.Detail };
        }

        return new ShapeFile(stream.ToArray(), node, Explain.Notices("export", null, null, Notice.Of(result.Diagnostics)));
    }

    /// <summary>
    /// Kerf's deflections for a document's tolerance and angle. Kerf 0.9.0's exporters take a linear deflection relative to
    /// the size of what is meshed, not a distance; so it is the tolerance over the shape's largest size, and as nothing in
    /// the shape is larger than the shape, no facet stands further off the true surface than the tolerance. The cost is
    /// that small features are meshed far finer than they need (a Ø3 hole's rim on a 1 m part to about 250 segments), so
    /// a large part with small holes makes a file several times larger: a deflection Kerf took in millimetres would end
    /// that (asked of Kerf with F12). The angle is in radians. A shape with no size has nothing to mesh; it is given the
    /// tolerance itself.
    /// </summary>
    public static (double Linear, double Angular) Deflections(ModelShape shape, ExportSettings settings)
    {
        var box = shape.Shape.Bounds();
        var size = Math.Max(box.Max.X - box.Min.X, Math.Max(box.Max.Y - box.Min.Y, box.Max.Z - box.Min.Z));
        return (size > 0 && double.IsFinite(size) ? settings.Millimetres / size : settings.Millimetres, settings.Degrees * Math.PI / 180);
    }
}
