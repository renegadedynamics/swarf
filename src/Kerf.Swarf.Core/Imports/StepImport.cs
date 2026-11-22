using System.Text;
using System.Text.RegularExpressions;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// A STEP file's solids (the roadmap's "STEP as solids"), read by Kerf from the bytes alone, so no other file is ever
/// opened (Kerf refuses one that refers to others, <c>exchange.external-references</c>). Kerf converts the file's unit to
/// millimetres; Swarf reads the file's own declaration of it too, so it can say which it was, and warns where there is
/// none. Every solid is a body (C17), named from the file where it names it. What isn't a solid is left out and said by
/// kind and count, an assembly's structure is flattened into its placed solids and said, and a solid Kerf finds invalid is
/// said: never a quietly partial import.
/// </summary>
public static partial class StepImport
{
    /// <summary>The solids of a STEP file, with what was left out said, or the file's error.</summary>
    public static Value Read(FileValue file, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default)
    {
        var limits = new ImportLimits(MaxBytes: ImportFiles.MaxBytes);
        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        var read = Importers.ImportStep(stream, limits, cancellationToken, name: file.Name);
        if (!read.TryGetValue(out var model))
        {
            var error = read.Error;
            return error?.Code.Value switch
            {
                "exchange.external-references" => new ErrorValue("swarf.import-step-references",
                    $"{file.Name} refers to other STEP files for some of its parts, which Swarf doesn't read: it reads only the file it is given.")
                {
                    Try = "Export the assembly from its program as one STEP file holding every part (often called \"single file\" or \"no external references\").",
                    Detail = ErrorValue.Words(error.Message),
                },
                "exchange.limit-exceeded" => new ErrorValue("swarf.import-too-large", $"{file.Name} is past the limits Swarf reads a STEP file within.")
                {
                    Detail = ErrorValue.Words(error.Message),
                },
                _ => new ErrorValue("swarf.import-step-unreadable", $"{file.Name} isn't a STEP file Swarf can read.")
                {
                    Try = "Check it is a STEP file (ISO 10303-21, beginning ISO-10303-21;), saved again from the program that made it.",
                    Detail = error is null ? null : ErrorValue.Words(error.Message),
                },
            };
        }

        var warnings = new List<Notice>();
        foreach (var d in read.Diagnostics.Where(d => d.Severity == Severity.Warning))
        {
            warnings.Add(d.Code.Value switch
            {
                "exchange.entity-skipped" => new Notice("swarf.import-step-skipped", $"Kerf left part of {file.Name} out as it read it: what it couldn't read, and what refers to it.")
                {
                    Try = "Compare the solids with the file in the program that made it; saving it again as AP214 or AP242 may help.",
                    Detail = ErrorValue.Words(d.Message),
                },
                "exchange.invalid-face" => new Notice("swarf.import-step-invalid-face", $"Some faces of {file.Name} are invalid as read: a cut, a fillet or a hole on them may fail.")
                {
                    Detail = ErrorValue.Words(d.Message),
                },
                _ => Notice.From(d) with { Message = $"Kerf warned as it read {file.Name}." },
            });
        }

        // The solids, in the file's order, each with the name the file gives it (its product's, or its own).
        var solids = new List<Solid>();
        var names = new List<string?>();
        var left = new Left();
        Walk(model, null, solids, names, left, depth: 0);
        if (solids.Count == 0)
        {
            return new ErrorValue("swarf.import-step-no-solid", $"{file.Name} holds no solid{left.Said(" (only ", ")")}: Swarf imports a STEP file's solids.")
            {
                Try = "Export it again as solids (a \"solid\" or \"body\" export, not surfaces). A mesh is better imported as STL.",
            };
        }

        if (left.Any)
        {
            warnings.Add(new Notice("swarf.import-step-left-out", $"{file.Name}: {left.Said("", "")} left out, as Swarf imports only solids.")
            {
                Try = "If they matter, export them from the program that made the file as solids.",
            });
        }

        if (left.Assemblies > 0)
        {
            warnings.Add(new Notice("swarf.import-step-flattened",
                $"{file.Name} is an assembly; its {(solids.Count == 1 ? "solid is" : $"{solids.Count} solids are")} imported where the assembly places them, as bodies of one result, and its structure isn't kept."));
        }

        var invalid = solids.Select((s, i) => (s, i)).Where(x => !((Shape)x.s).IsValid).Select(x => x.i).ToList();
        if (invalid.Count > 0)
        {
            warnings.Add(new Notice("swarf.import-step-invalid-solid",
                $"{(invalid.Count == 1 ? $"Body {invalid[0] + 1} of {file.Name} isn't" : $"{invalid.Count} bodies of {file.Name} aren't")} a valid solid as read: a cut, a fillet or a hole on {(invalid.Count == 1 ? "it" : "them")} may fail, and {(invalid.Count == 1 ? "its" : "their")} volume may be wrong.")
            {
                Try = "Repair it in the program that made it and export it again.",
            });
        }

        var inside = solids.Select((s, i) => (s, i)).Where(x => ((Shape)x.s).Volume < 0).Select(x => x.i).ToList();
        if (inside.Count > 0)
        {
            warnings.Add(new Notice("swarf.import-step-inside-out", $"{(inside.Count == 1 ? $"Body {inside[0] + 1} of {file.Name} is" : $"{inside.Count} bodies of {file.Name} are")} inside out (a negative volume)."));
        }

        var unit = UnitOf(bytes.Span);
        if (unit.Said is null)
        {
            warnings.Add(new Notice("swarf.import-step-no-unit", $"{file.Name} doesn't say what unit its lengths are in, so they are read as millimetres.")
            {
                Try = "Check its size against the part (the inspector shows it). If it is wrong, Scale it (by 25.4 for inches), or export it again saying its unit.",
            });
        }
        else if (unit.Several)
        {
            warnings.Add(new Notice("swarf.import-step-units", $"{file.Name} uses more than one length unit ({unit.Said}); Kerf converts each part from its own."));
        }

        var part = new Part(solids.Select(s => (Shape)s));
        return new PartValue(part)
        {
            Warnings = warnings,
            BodyNames = names.Any(n => n is not null) ? names : [],
            Imported = unit.Said is null ? $"{file.Name}, its unit not said (read as mm)" : $"{file.Name}, in {unit.Said}{(unit.Said == "millimetres" ? "" : ", converted to mm")}",
        };
    }

    // What was left out of a STEP file: its shapes that aren't solids, by kind, and whether it was an assembly.
    private sealed class Left
    {
        public int Faces { get; set; }

        public int Edges { get; set; }

        public int Points { get; set; }

        public int Assemblies { get; set; }

        public bool Any => Faces + Edges + Points > 0;

        public string Said(string before, string after)
        {
            static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";
            var parts = new List<string>();
            if (Faces > 0)
            {
                parts.Add(Count(Faces, "face that is part of no solid (a surface)", "faces that are part of no solid (surfaces)"));
            }

            if (Edges > 0)
            {
                parts.Add(Count(Edges, "curve", "curves"));
            }

            if (Points > 0)
            {
                parts.Add(Count(Points, "point", "points"));
            }

            return parts.Count == 0 ? "" : before + string.Join(", ", parts) + after;
        }
    }

    // Every solid in the tree, placed, with the nearest name; what isn't a solid counted. Kerf has placed each child already.
    private static void Walk(ModelShape node, string? named, List<Solid> solids, List<string?> names, Left left, int depth)
    {
        var name = string.IsNullOrWhiteSpace(node.Label) ? named : node.Label.Trim();
        if (node is Assembly { Children.Count: > 0 } assembly)
        {
            if (depth > 0 || assembly.Children.Count > 1)
            {
                left.Assemblies++;
            }

            if (depth > 64)
            {
                return; // Kerf bounds the file's nesting; this only guards against a tree deeper than any assembly
            }

            foreach (var child in assembly.Children)
            {
                Walk(child, name, solids, names, left, depth + 1);
            }

            return;
        }

        var shape = (Shape)node;
        var these = shape.Solids();
        var inSolids = new HashSet<Shape>(these.SelectMany(s => ((Shape)s).Faces().Select(f => (Shape)f)), ShapeComparer.Same);
        var edgesInFaces = new HashSet<Shape>(shape.Faces().SelectMany(f => ((Shape)f).Edges().Select(e => (Shape)e)), ShapeComparer.Same);
        left.Faces += shape.Faces().Count(f => !inSolids.Contains(f));
        left.Edges += shape.Edges().Count(e => !edgesInFaces.Contains(e));
        var onEdges = new HashSet<Shape>(shape.Edges().SelectMany(e => ((Shape)e).Vertices().Select(v => (Shape)v)), ShapeComparer.Same);
        left.Points += shape.Vertices().Count(v => !onEdges.Contains(v));
        foreach (var solid in these)
        {
            solids.Add(solid);
            names.Add(name is null ? null : these.Count == 1 ? name : $"{name} {solids.Count}");
        }
    }

    /// <summary>
    /// The length unit a STEP file declares, as a maker reads it ("inches"), and whether it declares more than one; null
    /// where it declares none. Read from the records that are a length unit, in either of STEP's spellings, an SI unit with
    /// its prefix or a unit converted from one (INCH, FOOT); the conversion is Kerf's.
    /// </summary>
    public static (string? Said, bool Several) UnitOf(ReadOnlySpan<byte> bytes)
    {
        // Only the records with LENGTH_UNIT in them, each from the semicolon before it to the one after (a file is ASCII by
        // the standard); found by a plain search, so a large file costs one pass.
        var text = Encoding.Latin1.GetString(bytes);
        var found = new SortedSet<string>(StringComparer.Ordinal);
        var si = new SortedSet<string>(StringComparer.Ordinal);
        for (var at = text.IndexOf("LENGTH_UNIT", StringComparison.OrdinalIgnoreCase); at >= 0;
             at = text.IndexOf("LENGTH_UNIT", at + 11, StringComparison.OrdinalIgnoreCase))
        {
            var start = text.LastIndexOf(';', at) + 1;
            var end = text.IndexOf(';', at);
            var body = text[start..(end < 0 ? text.Length : end)].ToUpperInvariant();
            if (Converted().Match(body) is { Success: true } converted)
            {
                found.Add(converted.Groups[1].Value.Trim() switch
                {
                    "INCH" or "IN" => "inches",
                    "FOOT" or "FT" => "feet",
                    "MIL" or "THOU" => "thousandths of an inch",
                    var other => other.ToLowerInvariant(),
                });
                continue;
            }

            if (Si().Match(body) is { Success: true } unit)
            {
                si.Add(unit.Groups[1].Value switch
                {
                    ".MILLI." => "millimetres",
                    ".CENTI." => "centimetres",
                    ".MICRO." => "micrometres",
                    ".KILO." => "kilometres",
                    ".DECI." => "decimetres",
                    _ => "metres",
                });
            }
        }

        // A unit converted from another (an inch, 25.4 of the file's millimetres) names that SI unit as its base, which is
        // a length unit record too: the SI units count only where nothing is converted from one.
        if (found.Count == 0)
        {
            found.UnionWith(si);
        }

        return found.Count == 0 ? (null, false) : (string.Join(" and ", found), found.Count > 1);
    }

    [GeneratedRegex(@"CONVERSION_BASED_UNIT\s*\(\s*'([^']*)'", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex Converted();

    [GeneratedRegex(@"SI_UNIT\s*\(\s*(\$|\.[A-Z]+\.)\s*,\s*\.METRE\.", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex Si();
}
