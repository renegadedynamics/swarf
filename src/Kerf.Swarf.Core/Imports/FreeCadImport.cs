using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// A FreeCAD document as Swarf's node gives it (C28): its final solids read by <see cref="FreeCadDocument"/>, the code the
/// exported C# runs too, each a body named from its Label by Swarf's rule for names from a file (<see cref="ImportNames"/>),
/// with everything the reading said as the node's warnings, and a refusal as the node's error.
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
            return new ErrorValue(refused.Code, refused.Said) { Try = refused.Try.Length == 0 ? null : refused.Try };
        }

        var warnings = read.Notes.Select(n => new Notice(n.Code, n.Words)
        {
            Try = n.Try.Length == 0 ? null : n.Try,
            Detail = string.IsNullOrEmpty(n.Detail) ? null : ErrorValue.Words(n.Detail),
        }).ToList();

        var renamed = new List<(string From, string To)>();
        var names = new List<string?>();
        foreach (var body in read.Bodies)
        {
            var name = ImportNames.Body(body.Label, out var changed);
            if (changed && renamed.All(r => r.From != body.Label))
            {
                renamed.Add((body.Label, name));
            }

            names.Add(name);
        }

        if (renamed.Count > 0)
        {
            warnings.Add(ImportNames.Said(file.Name, renamed));
        }

        return new PartValue(new Part(read.Bodies.Select(b => b.Solid)))
        {
            Warnings = warnings,
            BodyNames = names,
            Imported = read.Summary,
        };
    }
}
