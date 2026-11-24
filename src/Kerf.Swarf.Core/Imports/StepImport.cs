using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// A STEP file's solids (the roadmap's "STEP as solids"), read by Kerf from the bytes alone, so no other file is ever
/// opened (Kerf refuses one that refers to others, <c>exchange.external-references</c>). Kerf converts every part's
/// lengths from the unit its own context declares to millimetres, names the units it met (<c>FileUnits</c>), and warns of
/// a part that declares none or of a file in several (Kerf 0.10.0, its decision 4704), which Swarf says in its own words.
/// Every solid is a body (C17), named from the file where it names it. What isn't a solid is left out and said by
/// kind and count, an assembly's structure is flattened into its placed solids and said, and a solid Kerf finds invalid is
/// said: never a quietly partial import.
/// </summary>
public static class StepImport
{
    /// <summary>The solids of a STEP file, with what was left out said, or the file's error.</summary>
    public static Value Read(FileValue file, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default)
    {
        // Read by Kerf's STEP reader itself, whose model names the units the file declares (Kerf.Modeling's ImportStep
        // gives the same solids, but not the units: request 49).
        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        var read = Kerf.Exchange.Step.Read(stream, new Kerf.Exchange.StepReadOptions { Limits = new Kerf.Exchange.ReadLimits { MaxBytes = ImportFiles.MaxBytes } },
                                           cancellationToken: cancellationToken);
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
        // A length unit converted from another but given no name (CONVERSION_BASED_UNIT('', …)): Kerf converts by its
        // factor but leaves it out of FileUnits and warns of no unit, and "read as millimetres, Scale it by 25.4" would
        // make such a part 25.4 times too large (request 51). Where Kerf warns, the file's unit contexts are read: Kerf's
        // warning is said as an unnamed unit only where every context's length unit is the unnamed one; where some context
        // has none at all, its parts are read as millimetres, and that is said, naming them, with the unnamed unit beside.
        var (missing, unnamed) = read.Diagnostics.Any(d => d.Code == Kerf.Exchange.Step.UnitMissing) ? Contexts(bytes.Span) : (false, false);
        var unnamedAlone = unnamed && !missing;
        var unit = Said(unnamed ? [.. model.FileUnits, ""] : model.FileUnits);
        foreach (var d in read.Diagnostics.Where(d => d.Severity == Severity.Warning))
        {
            // Kerf's codes by its constants (Kerf.Exchange.Step's), never by their spelling. The parts Kerf names in its
            // words are the detail.
            warnings.Add(d.Code switch
            {
                var c when c == Kerf.Exchange.Step.UnitMissing && unnamedAlone => new Notice("swarf.import-step-unit-unnamed",
                    $"{file.Name} converts its lengths from a unit it doesn't name, so they are converted to mm as the file says, though which unit it was can't be said.")
                {
                    Try = "Check its size against the part (the inspector shows it); if it is wrong, export the file again naming its unit.",
                    Detail = ErrorValue.Words(d.Message),
                },
                var c when c == Kerf.Exchange.Step.UnitMissing => unit is null
                    ? new Notice("swarf.import-step-no-unit", $"{file.Name} doesn't say what unit its lengths are in, so they are read as millimetres.")
                    {
                        Try = "Check its size against the part (the inspector shows it). If it is wrong, Scale it (by 25.4 for inches), or export it again saying its unit.",
                        Detail = ErrorValue.Words(d.Message),
                    }
                    : new Notice("swarf.import-step-no-unit", $"Some parts of {file.Name} don't say what unit their lengths are in, so they are read as millimetres; the rest are in {unit}.")
                    {
                        Try = "Check those parts' sizes against the rest (Kerf names them, below). If one is wrong, export the file again saying every part's unit.",
                        Detail = ErrorValue.Words(d.Message),
                    },
                var c when c == Kerf.Exchange.Step.UnitsMixed => new Notice("swarf.import-step-units",
                    $"{file.Name} uses more than one length unit ({unit ?? "several"}); Kerf converts each part from its own.")
                {
                    Detail = ErrorValue.Words(d.Message),
                },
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

        if (unnamed && missing)
        {
            warnings.Add(new Notice("swarf.import-step-unit-unnamed",
                $"Some of {file.Name}'s lengths are converted from a unit it doesn't name, so they are converted to mm as the file says, though which unit it was can't be said.")
            {
                Try = "Check its parts' sizes against each other (the inspector shows them); if one is wrong, export the file again naming every part's unit.",
            });
        }

        // The solids, in the file's order, each with the name the file gives it (its product's, or its own).
        var solids = new List<Solid>();
        var names = new List<string?>();
        var left = new Left();
        Walk(model, new Placement(), null, solids, names, left, depth: 0);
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
            Imported = unit is null ? $"{file.Name}, its unit not said (read as mm)" : $"{file.Name}, in {unit}{(unit == "millimetres" ? "" : ", converted to mm")}",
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

    // Every solid in the tree, placed by its assemblies, with the nearest name; what isn't a solid counted. A part's shape
    // carries its own placement; an assembly's places its children, so the placements are composed on the way down, as
    // Kerf's own import composes them.
    private static void Walk(Kerf.Exchange.ModelNode node, Placement placement, string? named, List<Solid> solids, List<string?> names, Left left, int depth)
    {
        var name = string.IsNullOrWhiteSpace(node.Name) ? named : node.Name.Trim();
        var shape = node.Shape;
        if (shape is null && node.Children.Length > 0)
        {
            // An assembly placed with a scale, which a shape's placement can't hold: one shape, its parts with the scale made
            // part of their geometry, as Kerf.Modeling's import makes it.
            if (Math.Abs(Math.Abs(node.Placement.Transformation.ScaleFactor) - 1.0) > 1e-14)
            {
                shape = node.ToShape();
            }
            else
            {
                if (depth > 0 || node.Children.Length > 1)
                {
                    left.Assemblies++;
                }

                if (depth > 64)
                {
                    return; // Kerf bounds the file's nesting; this only guards against a tree deeper than any assembly
                }

                var inner = placement * node.Placement;
                foreach (var child in node.Children)
                {
                    Walk(child, inner, name, solids, names, left, depth + 1);
                }

                return;
            }
        }

        if (shape is not { } own)
        {
            return; // an empty model, or a mesh, which STEP doesn't give
        }

        var placed = placement.IsIdentity ? own : own.Moved(placement);
        var these = placed.Solids();
        var inSolids = new HashSet<Shape>(these.SelectMany(s => ((Shape)s).Faces().Select(f => (Shape)f)), ShapeComparer.Same);
        var edgesInFaces = new HashSet<Shape>(placed.Faces().SelectMany(f => ((Shape)f).Edges().Select(e => (Shape)e)), ShapeComparer.Same);
        left.Faces += placed.Faces().Count(f => !inSolids.Contains(f));
        left.Edges += placed.Edges().Count(e => !edgesInFaces.Contains(e));
        var onEdges = new HashSet<Shape>(placed.Edges().SelectMany(e => ((Shape)e).Vertices().Select(v => (Shape)v)), ShapeComparer.Same);
        left.Points += placed.Vertices().Count(v => !onEdges.Contains(v));
        foreach (var solid in these)
        {
            solids.Add(solid);
            names.Add(name is null ? null : these.Count == 1 ? name : $"{name} {solids.Count}");
        }
    }

    // A STEP file's unit contexts (each GLOBAL_UNIT_ASSIGNED_CONTEXT's list of units) read from its text, as Kerf can't say
    // of an unnamed unit yet (request 51): whether some context names no length unit at all, and whether some context's
    // length unit is one converted from another with an empty name (CONVERSION_BASED_UNIT('', …)). One pass over the
    // records, quoted strings and comments passed over whole, so a ';' or a unit's name in a string says nothing; only a
    // short record that mentions a unit is kept.
    private static (bool Missing, bool Unnamed) Contexts(ReadOnlySpan<byte> bytes)
    {
        var records = new Dictionary<string, string>(StringComparer.Ordinal);
        var contexts = new List<string>();
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < bytes.Length; i++)
        {
            var c = (char)bytes[i];
            if (c == '/' && i + 1 < bytes.Length && bytes[i + 1] == '*')
            {
                var end = bytes[(i + 2)..].IndexOf("*/"u8);
                i = end < 0 ? bytes.Length : i + 3 + end;
                continue;
            }

            if (c == '\'')
            {
                // A string, to its closing quote ('' is a quote within it): kept as its two quotes and, if short, its words.
                var j = i + 1;
                while (j < bytes.Length && !(bytes[j] == '\'' && (j + 1 >= bytes.Length || bytes[j + 1] != '\'')))
                {
                    j += bytes[j] == '\'' ? 2 : 1;
                }

                var quoted = System.Text.Encoding.Latin1.GetString(bytes[(i + 1)..Math.Min(j, bytes.Length)]);
                text.Append('\'').Append(quoted.Length <= 32 ? quoted : "…").Append('\'');
                i = j;
                continue;
            }

            if (c == ';')
            {
                var record = text.ToString();
                var equals = record.IndexOf('=', StringComparison.Ordinal);
                if (record.StartsWith('#') && equals > 0)
                {
                    var body = record[(equals + 1)..].ToUpperInvariant();
                    if (body.Contains("GLOBAL_UNIT_ASSIGNED_CONTEXT", StringComparison.Ordinal))
                    {
                        contexts.Add(body);
                    }
                    else if (body.Contains("LENGTH_UNIT", StringComparison.Ordinal))
                    {
                        records[record[..equals]] = body;
                    }
                }

                text.Clear();
                continue;
            }

            if (!char.IsWhiteSpace(c) && text.Length < 4096)
            {
                text.Append(c);
            }
        }

        var (missing, unnamed) = (false, false);
        foreach (var context in contexts)
        {
            var at = context.IndexOf("GLOBAL_UNIT_ASSIGNED_CONTEXT((", StringComparison.Ordinal);
            var list = at < 0 ? "" : context[(at + 30)..];
            list = list[..Math.Max(0, list.IndexOf(')', StringComparison.Ordinal))];
            var length = list.Split(',').Select(r => records.GetValueOrDefault(r)).FirstOrDefault(r => r is not null);
            missing |= length is null;
            unnamed |= length?.Contains("CONVERSION_BASED_UNIT(''", StringComparison.Ordinal) == true;
        }

        return (missing, unnamed);
    }

    /// <summary>
    /// The length units Kerf found a STEP file declares (<c>FileUnits</c>, by the names the file gives them), as a maker
    /// reads them ("inches", "inches and millimetres"); null where it declares none.
    /// </summary>
    public static string? Said(IReadOnlyList<string> units)
    {
        var said = new SortedSet<string>(units.Select(Named), StringComparer.Ordinal);
        return said.Count == 0 ? null : string.Join(" and ", said);
    }

    // A unit's name as a maker reads it: an SI unit ("millimetre", as Kerf names one by its prefix) in the plural, and one
    // converted from another by the file's own name for it.
    private static string Named(string unit) => unit.Trim().ToUpperInvariant() switch
    {
        "INCH" or "IN" => "inches",
        "FOOT" or "FT" => "feet",
        "MIL" or "THOU" => "thousandths of an inch",
        "" => "a unit converted from another",
        var si when si.EndsWith("METRE", StringComparison.Ordinal) || si.EndsWith("METER", StringComparison.Ordinal) => si.ToLowerInvariant().Replace("meter", "metre", StringComparison.Ordinal) + "s",
        _ => unit.Trim().ToLowerInvariant(),
    };
}
