using System.Globalization;
using System.Text;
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
public static class StepImport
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
                },
            };
        }

        var warnings = new List<Notice>();
        foreach (var d in read.Diagnostics.Where(d => d.Severity == Severity.Warning))
        {
            // Kerf's codes by its constants (Kerf.Exchange.Step's), never by their spelling.
            warnings.Add(d.Code switch
            {
                var c when c == Kerf.Exchange.Step.EntitySkipped => new Notice("swarf.import-step-skipped", $"Kerf left part of {file.Name} out as it read it: what it couldn't read, and what refers to it.")
                {
                    Try = "Compare the solids with the file in the program that made it; saving it again as AP214 or AP242 may help.",
                    Detail = ErrorValue.Words(d.Message),
                },
                var c when c == Kerf.Exchange.Step.InvalidFace => new Notice("swarf.import-step-invalid-face", $"Some faces of {file.Name} are invalid as read: a cut, a fillet or a hole on them may fail.")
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

        var unit = UnitOf(bytes.Span, cancellationToken);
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

        // Each name the file gives as Swarf's names hold it (ImportNames, the one rule for names from a file), a change said.
        var renamed = new List<(string From, string To)>();
        for (var i = 0; i < names.Count; i++)
        {
            if (names[i] is { } raw)
            {
                names[i] = ImportNames.Body(raw, out var changed);
                if (changed && renamed.All(r => r.From != raw))
                {
                    renamed.Add((raw, names[i]!));
                }
            }
        }

        if (renamed.Count > 0)
        {
            warnings.Add(ImportNames.Said(file.Name, renamed));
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
    /// The length unit a STEP file's geometry is in, as a maker reads it ("inches"), and whether it has more than one; null
    /// where none is assigned. Read as Kerf reads it, from the structure, in one pass: the records of the data section
    /// (comments and quoted strings passed over, so a comment that mentions INCH says nothing), each representation context's
    /// GLOBAL_UNIT_ASSIGNED_CONTEXT, the length unit among the units it names, and that unit: an SI unit with its prefix, or
    /// one converted from another (INCH, FOOT). Cancellable; no more work than the file's length.
    /// </summary>
    public static (string? Said, bool Several) UnitOf(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken = default, ImportCounts? counts = null)
    {
        var records = new Dictionary<int, string>();
        var contexts = new List<string>();
        var text = new StringBuilder();
        int? id = null;
        var inRecord = false;
        for (var i = 0; i < bytes.Length; i++)
        {
            if (counts is not null)
            {
                counts.Scanned++;
            }

            if ((i & 0xFFFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var c = (char)bytes[i];
            if (c == '/' && i + 1 < bytes.Length && bytes[i + 1] == '*')
            {
                // A comment, to its end.
                var end = bytes[(i + 2)..].IndexOf("*/"u8);
                i = end < 0 ? bytes.Length : i + 2 + end + 1;
                continue;
            }

            if (!inRecord)
            {
                if (c == '#')
                {
                    // #12 = … ;
                    var n = 0;
                    var j = i + 1;
                    while (j < bytes.Length && bytes[j] is >= (byte)'0' and <= (byte)'9' && n < 100_000_000)
                    {
                        n = (n * 10) + (bytes[j] - '0');
                        j++;
                    }

                    while (j < bytes.Length && bytes[j] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
                    {
                        j++;
                    }

                    if (j < bytes.Length && bytes[j] == '=' && j > i + 1)
                    {
                        (id, inRecord) = (n, true);
                        text.Clear();
                        i = j;
                    }
                }

                continue;
            }

            if (c == '\'')
            {
                // A string, to its closing quote ('' is a quote within it): passed over whole.
                var j = i + 1;
                while (j < bytes.Length && !(bytes[j] == '\'' && (j + 1 >= bytes.Length || bytes[j + 1] != '\'')))
                {
                    j += bytes[j] == '\'' ? 2 : 1;
                }

                var quoted = Encoding.Latin1.GetString(bytes[(i + 1)..Math.Min(j, bytes.Length)]);
                // Only a unit's name is kept, and only so long.
                text.Append('\'').Append(quoted.Length <= 32 ? quoted : "").Append('\'');
                i = j;
                continue;
            }

            if (c == ';')
            {
                var record = text.ToString().ToUpperInvariant();
                if (record.Contains("UNIT", StringComparison.Ordinal))
                {
                    records[id!.Value] = record;
                }

                if (record.Contains("GLOBAL_UNIT_ASSIGNED_CONTEXT", StringComparison.Ordinal))
                {
                    contexts.Add(record);
                }

                inRecord = false;
                continue;
            }

            // A record is kept only while short: a unit's or a context's is a few hundred characters.
            if (text.Length < 4096 && !char.IsWhiteSpace(c))
            {
                text.Append(c);
            }
        }

        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var context in contexts)
        {
            var at = context.IndexOf("GLOBAL_UNIT_ASSIGNED_CONTEXT((", StringComparison.Ordinal);
            if (at < 0)
            {
                continue;
            }

            var list = context[(at + 30)..];
            list = list[..Math.Max(0, list.IndexOf(')', StringComparison.Ordinal))];
            foreach (var reference in list.Split(','))
            {
                if (reference.StartsWith('#') && int.TryParse(reference[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var unit) &&
                    records.TryGetValue(unit, out var record) && record.Contains("LENGTH_UNIT", StringComparison.Ordinal) && Named(record) is { } said)
                {
                    found.Add(said);
                }
            }
        }

        return found.Count == 0 ? (null, false) : (string.Join(" and ", found), found.Count > 1);
    }

    // A length unit's record as a maker reads it: the name of one converted from another, or an SI unit by its prefix.
    private static string? Named(string record)
    {
        var converted = record.IndexOf("CONVERSION_BASED_UNIT('", StringComparison.Ordinal);
        if (converted >= 0)
        {
            var name = record[(converted + 23)..];
            name = name[..Math.Max(0, name.IndexOf('\'', StringComparison.Ordinal))];
            return name.Trim() switch
            {
                "INCH" or "IN" => "inches",
                "FOOT" or "FT" => "feet",
                "MIL" or "THOU" => "thousandths of an inch",
                var other => other.Length == 0 ? "a unit converted from another" : other.ToLowerInvariant(),
            };
        }

        var si = record.IndexOf("SI_UNIT(", StringComparison.Ordinal);
        if (si < 0 || !record.Contains(".METRE.", StringComparison.Ordinal))
        {
            return null;
        }

        var prefix = record[(si + 8)..];
        return prefix.StartsWith(".MILLI.", StringComparison.Ordinal) ? "millimetres"
            : prefix.StartsWith(".CENTI.", StringComparison.Ordinal) ? "centimetres"
            : prefix.StartsWith(".MICRO.", StringComparison.Ordinal) ? "micrometres"
            : prefix.StartsWith(".KILO.", StringComparison.Ordinal) ? "kilometres"
            : prefix.StartsWith(".DECI.", StringComparison.Ordinal) ? "decimetres"
            : "metres";
    }
}
