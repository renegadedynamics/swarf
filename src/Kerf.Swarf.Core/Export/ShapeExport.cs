using Kerf.Modeling;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Export;

/// <summary>The file formats a sheet's result can be written as, for printing, cutting or other CAD programs.</summary>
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
public sealed record ShapeFile(byte[] Data, RowId Row, IReadOnlyList<string> Warnings);

/// <summary>Why a result couldn't be written.</summary>
public sealed class ShapeExportException(string message) : Exception(message);

/// <summary>
/// Writes a sheet's result as STL, 3MF or STEP with Kerf's exporters, in millimetres. The result is the last top-level
/// row's, as the C# export's method returns (C9), so the file and the code agree. Meshes use Kerf's default deflections
/// (relative to each edge's size), and Kerf's warnings about them are passed on.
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
    /// Writes a sheet's result, given its rows' results. Throws <see cref="ShapeExportException"/>, saying why, when
    /// there's nothing to write: no rows, a result still being worked out, an error, or not a shape the format takes
    /// (STL and 3MF take a solid; STEP a solid or a sketch).
    /// </summary>
    public static ShapeFile Write(Sheet sheet, IReadOnlyDictionary<RowId, Value> results, ShapeFormat format, CancellationToken cancellationToken = default)
    {
        if (sheet.Rows.Count == 0)
        {
            throw new ShapeExportException("The sheet has no rows, so there's nothing to export.");
        }

        var row = sheet.Rows[^1];
        var where = $"row {sheet.Rows.Count}{(row.Name is { } n ? $" ({n})" : "")}";
        ModelShape shape = results.GetValueOrDefault(row.Id) switch
        {
            null => throw new ShapeExportException($"The sheet's result, {where}, is still being worked out; try again when it's done."),
            ErrorValue e => throw new ShapeExportException($"The sheet's result, {where}, failed: {e.Message}"),
            PartValue p => p.Part,
            SketchValue s when format == ShapeFormat.Step => s.Sketch,
            var v => throw new ShapeExportException(
                $"The sheet's result, {where}, is {v.Summary}; {TypeName(format)} needs a solid{(format == ShapeFormat.Step ? " or a sketch" : "")}."),
        };

        using var stream = new MemoryStream();
        var result = format switch
        {
            ShapeFormat.Stl => Exporters3D.ExportStl(shape, stream, cancellationToken: cancellationToken),
            ShapeFormat.ThreeMf => Exporters3D.Export3mf(shape, stream, cancellationToken: cancellationToken),
            _ => Exporters3D.ExportStep(shape, stream, cancellationToken: cancellationToken),
        };
        if (result.IsFailure)
        {
            throw new ShapeExportException($"Kerf couldn't write the {TypeName(format)}: {result.Error!.Message}");
        }

        var warnings = result.Diagnostics.Where(d => d.Severity == Kerf.Severity.Warning).Select(d => d.Message).ToList();
        return new ShapeFile(stream.ToArray(), row.Id, warnings);
    }
}
