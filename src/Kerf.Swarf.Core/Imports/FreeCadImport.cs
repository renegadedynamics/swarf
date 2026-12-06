using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// A FreeCAD document as Swarf's node gives it (C28): its final solids read by <see cref="FreeCadDocument"/>, the code the
/// exported C# runs too, each a body named from its Label by Swarf's rule for names from a file (<see cref="ImportNames"/>,
/// applied by the reader), with everything the reading said as the node's warnings, and a refusal as the node's error.
/// </summary>
public static class FreeCadImport
{
    /// <summary>The solids of a FreeCAD document, with what was left out said, or the file's error.</summary>
    public static Value Read(FileValue file, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default, FreeCadDocument.FreeCadLimits? limits = null)
    {
        FreeCadDocument.FreeCadRead read;
        try
        {
            read = FreeCadDocument.OpenFreeCad(bytes.ToArray(), file.Name, cancellationToken, limits);
        }
        catch (Refused refused)
        {
            // Its code, words, what to try and the detail (Kerf's code and figures where Kerf refused it), as every refusal is.
            return ErrorValue.Of(refused);
        }

        var warnings = read.Notes.Select(n => new Notice(n.Code, n.Words)
        {
            Try = n.Try.Length == 0 ? null : n.Try,
            Detail = string.IsNullOrEmpty(n.Detail) ? null : ErrorValue.Words(n.Detail),
        }).ToList();

        // Each body's name is its label by Swarf's one rule for names from a file, a change said among the reading's notes,
        // so the exported program, which reads by the same code, says it too.
        return new PartValue(new Part(read.Bodies.Select(b => b.Solid)))
        {
            Warnings = warnings,
            BodyNames = [.. read.Bodies.Select(b => (string?)b.Name)],
            Imported = read.Summary,
        };
    }
}
