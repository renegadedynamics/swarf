using Kerf.Measurement;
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
        // Through the seam, so a test can plant a failure of the reader's that no file is known to make (KerfSeam.Faults).
        var read = KerfSeam.Planted("step-read", Kerf.Exchange.Step.Read(stream, new Kerf.Exchange.StepReadOptions { Limits = new Kerf.Exchange.ReadLimits { MaxBytes = ImportFiles.MaxBytes } },
                                                                          cancellationToken: cancellationToken));
        if (!read.TryGetValue(out var model))
        {
            var error = read.Error;
            return error?.Code.Value switch
            {
                // From Kerf 0.10.0-offline.24 (its decisions 5703 and 5705) a reference is read whatever format it states, its
                // file deciding by its content, so the files referred to may be other than STEP; read from bytes, as here,
                // any reference is still refused.
                "exchange.external-references-not-read" => new ErrorValue("swarf.import-step-references",
                    $"{file.Name} refers to other files for some of its parts, which Swarf doesn't read: it reads only the file it is given.")
                {
                    Try = "Export the assembly from its program as one STEP file holding every part (often called \"single file\" or \"no external references\").",
                    Detail = ErrorValue.Words(error.Message),
                },
                // Past the bytes Swarf reads, or, from Kerf 0.10.0-offline.21 (its decisions 7001 to 7008, Swarf's request 70),
                // past the nodes Kerf's model would have once each shared assembly or part is counted everywhere it is placed,
                // the shapes it would copy to scale them, or its own guards on a shape: refused before anything is built.
                // Kerf's words, the detail, give the count and the limit.
                "exchange.limit-exceeded" => new ErrorValue("swarf.import-too-large", $"{file.Name} is past the limits Swarf reads a STEP file within.")
                {
                    Try = "It may be a file made to fill memory. If it is a real assembly, export the parts you need as a file of their own, " +
                          "or one copy of a part repeated many times, and repeat it in Swarf.",
                    Detail = ErrorValue.Words(error.Message),
                },
                // A fault of Kerf's reader's own, met on data that is likely damaged too (Kerf 0.10.0-offline.21, its decision
                // 7005), where it threw: a bug in Kerf (C10), never said as the file alone being unreadable, and offered
                // Report a problem… by its code.
                KerfFaults.Fault => ErrorValue.From(error) with
                {
                    Message = $"Kerf couldn't read {file.Name}: its reader met a fault of its own, a bug in Kerf. The file may be damaged too.",
                    Try = "Save it again from the program that made it. " + Explain.Report,
                    Unexplained = false,
                },
                _ => new ErrorValue("swarf.import-step-unreadable", $"{file.Name} isn't a STEP file Swarf can read.")
                {
                    Try = "Check it is a STEP file (ISO 10303-21, beginning ISO-10303-21;), saved again from the program that made it.",
                },
            };
        }

        var warnings = new List<Notice>();
        // A length unit converted from another but given no name (CONVERSION_BASED_UNIT('', …)) is a unit to Kerf (Kerf
        // 0.10.0, its decision 4804): "" in FileUnits, its own warning (exchange.unit-unnamed), never a unit missing, so
        // "read as millimetres, Scale it by 25.4" is never said of it (it would make such a part 25.4 times too large). Where
        // some part has no unit at all, Kerf warns of that too, naming them; both are said.
        var missing = read.Diagnostics.Any(d => d.Code == Kerf.Exchange.ExchangeDiagnostics.UnitMissing);
        var unit = Said(model.FileUnits);
        // Kerf warns of an unnamed unit once a size (an unnamed inch and an unnamed foot); Swarf says it once, counted, the
        // first size's, in Kerf's words, as the detail.
        var unnamed = read.Diagnostics.Where(d => d.Code == Kerf.Exchange.ExchangeDiagnostics.UnitUnnamed).ToList();
        foreach (var d in read.Diagnostics.Where(d => d.Severity == Severity.Warning && (d.Code != Kerf.Exchange.ExchangeDiagnostics.UnitUnnamed || ReferenceEquals(d, unnamed[0]))))
        {
            // Kerf's codes by its constants (Kerf.Exchange.Step's), never by their spelling. The parts Kerf names in its
            // words are the detail.
            warnings.Add(d.Code switch
            {
                var c when c == Kerf.Exchange.ExchangeDiagnostics.UnitUnnamed => new Notice("swarf.import-step-unit-unnamed", missing
                    ? $"Some of {file.Name}'s lengths are converted from a unit it doesn't name, so they are converted to mm as the file says, though which unit it was can't be said."
                    : $"{file.Name} converts its lengths from a unit it doesn't name, so they are converted to mm as the file says, though which unit it was can't be said.")
                {
                    Try = missing
                        ? "Check its parts' sizes against each other (the inspector shows them); if one is wrong, export the file again naming every part's unit."
                        : "Check its size against the part (the inspector shows it); if it is wrong, export the file again naming its unit.",
                    Detail = ErrorValue.Words(d.Message),
                    Count = unnamed.Count,
                },
                var c when c == Kerf.Exchange.ExchangeDiagnostics.UnitMissing => unit is null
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
                var c when c == Kerf.Exchange.ExchangeDiagnostics.UnitsMixed => new Notice("swarf.import-step-units",
                    $"{file.Name} uses more than one length unit ({unit ?? "several"}); Kerf converts each part from its own.")
                {
                    Detail = ErrorValue.Words(d.Message),
                },
                // From Kerf 0.10.0-offline.21 (its decision 7005) a damaged colour, name or layer is skipped too, under the same
                // code with no value to tell it from a shape: Kerf's words, the detail, list what was skipped and why. So the words
                // say both, and that a colour, name or layer skipped loses no geometry.
                var c when c == Kerf.Exchange.ExchangeDiagnostics.EntitySkipped => new Notice("swarf.import-step-skipped",
                    $"Kerf left part of {file.Name} out as it read it: what it couldn't read, and what refers to it. That may be a shape, or only a colour, " +
                    "name or layer, which loses no geometry; Kerf's words below list what it left out.")
                {
                    Try = "Where Kerf's words name only a colour, a name or a layer, the solids are whole. Otherwise compare the solids with the file in the " +
                          "program that made it; saving it again as AP214 or AP242 may help.",
                    Detail = ErrorValue.Words(d.Message),
                },
                var c when c == Kerf.Exchange.ExchangeDiagnostics.InvalidFace => new Notice("swarf.import-step-invalid-face", $"Some faces of {file.Name} are invalid as read: a cut, a fillet or a hole on them may fail.")
                {
                    Detail = ErrorValue.Words(d.Message),
                },
                // An edge on a circle or other closed curve spanning less of it than Kerf resolves (Kerf 0.10.0-offline.13, its
                // decision 12001): Kerf's edge builder refuses such a piece, where OCCT made it the whole curve unsaid, so the
                // reader keeps the edge as the file gives it, and an operation on it may still take it for the whole curve or
                // fail. Kerf carries no count as a value; its words, the detail, count the edges and name them by the file's numbers, which don't say whether an edge is on a solid Swarf imports or on a face it leaves out, so the words hold either way.
                var c when c == Kerf.Construction.ConstructionDiagnostics.PieceTooShort => new Notice("swarf.import-step-piece-too-short",
                    $"Some edges of {file.Name} are pieces of a circle or other closed curve too short for Kerf to tell from the whole curve. " +
                    "Kerf kept them as the file gives them; where one is on a solid imported, a cut, fillet or other operation that meets it may take it for the whole curve, or fail.")
                {
                    Try = "Look over the result wherever an operation meets the file's tiniest curved edges; if one comes out wrong, export the file again " +
                          "from the program that made it with that sliver removed, or at a finer tolerance.",
                    Detail = ErrorValue.Words(d.Message),
                },
                _ => Notice.From(d) with { Message = $"Kerf warned as it read {file.Name}." },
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

        warnings.AddRange(Unsound(file.Name, "swarf.import-step", solids, out _));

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

    /// <summary>
    /// What is said of a file's solids that aren't sound: those Kerf finds invalid, and those inside out, by their place among
    /// the bodies, as warnings under the import's own code (<c>swarf.import-step</c>, <c>swarf.import-brep</c>), and whether
    /// every one is inside out, so the file holds no volume at all.
    /// </summary>
    internal static List<Notice> Unsound(string name, string code, IReadOnlyList<Solid> solids, out bool allInsideOut)
    {
        var warnings = new List<Notice>();
        var invalid = solids.Select((s, i) => (s, i)).Where(x => !((Shape)x.s).IsValid).Select(x => x.i).ToList();
        if (invalid.Count > 0)
        {
            warnings.Add(new Notice($"{code}-invalid-solid",
                $"{(invalid.Count == 1 ? $"Body {invalid[0] + 1} of {name} isn't" : $"{invalid.Count} bodies of {name} aren't")} a valid solid as read: a cut, a fillet or a hole on {(invalid.Count == 1 ? "it" : "them")} may fail, and {(invalid.Count == 1 ? "its" : "their")} volume may be wrong.")
            {
                Try = "Repair it in the program that made it and export it again.",
            });
        }

        // Inside out is read from Kerf's usual volume; where Kerf can't confirm that (NIST's CTC-02 in its AP203 file with PMI,
        // where the throw refused the whole file as one that "couldn't be read"), from its fixed rule, which gives a sign for
        // any solid, and that is said with the warning.
        var roughly = new List<int>();
        double Signed(Solid solid, int i)
        {
            try
            {
                return ((Shape)solid).Volume;
            }
            catch (ModelingException e) when (e.Error.Code == MeasurementDiagnostics.AccuracyUnconfirmed)
            {
                roughly.Add(i);
                return ((Shape)solid).IntegrateVolume(new MassOptions { Tolerance = 0 }).Value;
            }
        }

        var inside = solids.Select((s, i) => (s, i)).Where(x => Signed(x.s, x.i) < 0).Select(x => x.i).ToList();
        if (inside.Count > 0)
        {
            warnings.Add(new Notice($"{code}-inside-out", $"{(inside.Count == 1 ? $"Body {inside[0] + 1} of {name} is" : $"{inside.Count} bodies of {name} are")} inside out (a negative volume)." +
                                    (inside.Any(roughly.Contains) ? " Kerf couldn't confirm the volume, so its sign was read by Kerf's fixed rule." : "")));
        }

        allInsideOut = inside.Count == solids.Count;
        return warnings;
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
            if (Math.Abs(Math.Abs(node.Placement.Transform.ScaleFactor) - 1.0) > 1e-14)
            {
                shape = node.ToShape().Value;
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
