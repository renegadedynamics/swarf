using Kerf.Swarf.Core.Values;
using static System.FormattableString;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// A BREP file's solids: Open CASCADE's own text format, as FreeCAD, build123d and CadQuery write it, read by Kerf from the
/// bytes alone (<see cref="BrepFile"/>, which the exported C# runs too). It holds a shape and nothing else: no unit, so its
/// numbers are taken as millimetres (what every one of those programs works in) and the size read is said; no names, so its
/// bodies have none. Every solid is a body, as a STEP's is; what isn't a solid is left out and said.
/// </summary>
public static class BrepImport
{
    /// <summary>The note that a BREP says no unit, with the size read.</summary>
    public const string UnitAssumed = "swarf.import-brep-unit";

    /// <summary>The solids of a BREP file, with what was left out said, or the file's error.</summary>
    public static Value Read(FileValue file, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default, FreeCadDocument.FreeCadLimits? limits = null)
    {
        BrepFile.Read read;
        try
        {
            read = BrepFile.Open(bytes.ToArray(), file.Name, cancellationToken, limits);
        }
        catch (Refused refused)
        {
            return ErrorValue.Of(refused) with { Detail = ErrorValue.Words(refused.Detail) };
        }
        catch (KerfFaulted fault) when (fault.Faults.Count > 0)
        {
            // A fault of Kerf's own is never said as the file's alone (C10).
            return ErrorValue.From(fault.Faults[0]) with
            {
                Message = $"Kerf couldn't read {file.Name}: its reader met a fault of its own, a bug in Kerf. The file may be damaged too.",
                Try = "Save it again from the program that made it. " + Explain.Report,
                Unexplained = false,
            };
        }

        var warnings = read.Said.Select(s => new Notice(s.Code, s.Words) { Try = s.Try.Length == 0 ? null : s.Try }).ToList();
        warnings.AddRange(read.Kerfs.Select(d => Notice.From(d) with { Message = $"Kerf warned as it read {file.Name}." }));
        warnings.Add(new Notice(UnitAssumed, $"BREP says no unit, so {file.Name} is read as millimetres{(Size(Boxes.Of(read.Part)) is { } size ? $" ({size})" : "")}.")
        {
            Try = "If its size is wrong, Scale it (by 25.4 where it was drawn in inches).",
            Note = true,
        });
        return new PartValue(read.Part)
        {
            Warnings = warnings,
            BodyNames = [],
            Imported = $"{file.Name}, its unit not said (read as mm)",
        };
    }

    private static string? Size(Boxed box) =>
        box.TryGet(out var b) ? Invariant($"{b.Maximum.X - b.Minimum.X:0.###} × {b.Maximum.Y - b.Minimum.Y:0.###} × {b.Maximum.Z - b.Minimum.Z:0.###} mm") : null;
}
