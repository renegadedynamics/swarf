using Kerf.Exchange;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using static System.FormattableString;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// A BREP file's solids: Open CASCADE's own text format, as FreeCAD, build123d and CadQuery write it, read by Kerf from the
/// bytes alone. It holds a shape and nothing else: no unit, so its numbers are taken as millimetres (what every one of
/// those programs works in) and the size read is said; no names, so its bodies have none. Every solid is a body, as a
/// STEP's is; what isn't a solid is left out and said. Read within the bounds a FreeCAD document's shapes are, as those are
/// BREP too (<see cref="FreeCadDocument.FreeCadLimits"/>): a small file can list one shape a million times over.
/// </summary>
public static class BrepImport
{
    /// <summary>The note that a BREP says no unit, with the size read.</summary>
    public const string UnitAssumed = "swarf.import-brep-unit";

    /// <summary>The solids of a BREP file, with what was left out said, or the file's error.</summary>
    public static Value Read(FileValue file, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default, FreeCadDocument.FreeCadLimits? limits = null)
    {
        var bounds = limits ?? FreeCadDocument.FreeCadLimits.Default;
        if (IsBinary(bytes.Span))
        {
            return new ErrorValue("swarf.import-brep-binary", $"{file.Name} is a binary BREP, which Swarf doesn't read: it reads the text kind.")
            {
                Try = "Save it as a text BREP (FreeCAD's .brep export writes one), or as STEP.",
            };
        }

        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        var read = KerfSeam.Planted("brep-file-read", Brep.Read(stream, new ReadLimits
        {
            MaxBytes = ImportFiles.MaxBytes,
            MaxTraversalSteps = bounds.MaxWalkSteps,
            MaxPlacementItems = bounds.MaxPlacementItems,
            MaxSubShapes = bounds.MaxShapeParts,
            MaxExpandedShapes = bounds.MaxShapeParts,
        }, cancellationToken));
        if (!read.TryGetValue(out var shape))
        {
            return Refused(file.Name, read.Error);
        }

        // What it holds, counted before anything walks it: finding its solids and checking each costs what it holds, which a
        // few bytes can make millions.
        var holds = FreeCadDocument.FreeCadCountHeld(shape, cancellationToken);
        if (holds.Solids > bounds.MaxSolids || holds.Parts > bounds.MaxShapeParts)
        {
            return TooLarge(file.Name, holds.Solids > bounds.MaxSolids
                ? Invariant($"it holds {holds.Solids:N0} solids, more than the {bounds.MaxSolids:N0} Swarf imports")
                : Invariant($"it holds {holds.Parts:N0} faces, edges and other parts, more than the {bounds.MaxShapeParts:N0} Swarf imports"), null);
        }

        var warnings = new List<Notice>();
        foreach (var d in read.Diagnostics.Where(d => d.Severity == Severity.Warning))
        {
            warnings.Add(d.Code == ExchangeDiagnostics.RootScaled
                ? new Notice("swarf.import-brep-scaled",
                    $"{file.Name} places its shape at {(d.TryGetValue("scale", out var scale) ? Invariant($"{scale:0.######} times") : "another")} its size, so it is imported at that size.")
                {
                    Try = "Check its size against the part (the inspector shows it).",
                    Detail = ErrorValue.Words(d.Message),
                }
                : Notice.From(d) with { Message = $"Kerf warned as it read {file.Name}." });
        }

        var solids = shape.Solids();
        if (solids.Count == 0)
        {
            var only = Loose(shape, holds.Loose);
            return new ErrorValue("swarf.import-brep-no-solid", $"{file.Name} holds no solid{(only.Length == 0 ? ": it is empty" : $" (only {only})")}. Swarf imports a BREP file's solids.")
            {
                Try = "Make a solid of it in the program that made it, and export that (in FreeCAD, Part, Convert to solid).",
            };
        }

        if (holds.Loose > 0)
        {
            var left = Loose(shape, holds.Loose);
            warnings.Add(new Notice("swarf.import-brep-left-out", $"{file.Name}: {left} left out, as Swarf imports only solids.")
            {
                Try = "If they matter, make solids of them in the program that made the file, and export it again.",
            });
        }

        // Too far to be a part, as a FreeCAD document's is judged: said and refused, as a file of one shape has nothing else.
        // One part from here, so its boxes are kept with it.
        var part = new Part(solids.Select(s => (Shape)s));
        if (Boxes.Enclosure(part).TryGet(out var reach) && !(Within(reach.Minimum) && Within(reach.Maximum)))
        {
            return new ErrorValue("swarf.import-brep-too-far", Invariant($"{file.Name} reaches more than {bounds.MaxReach / 1e6:0.###} km from the origin, so it isn't a part Swarf can model."))
            {
                Try = "Move it to the origin in the program that made it, check its size, and export it again.",
            };
        }

        warnings.AddRange(StepImport.Unsound(file.Name, "swarf.import-brep", solids, out var insideOut));
        if (insideOut)
        {
            // Said here, or the evaluator would say only that the import "made a solid with no volume".
            return new ErrorValue("swarf.import-brep-inside-out", $"{file.Name}'s {(solids.Count == 1 ? "solid is" : "solids are all")} inside out (a negative volume), so there is nothing of it to use.")
            {
                Try = "Repair it in the program that made it (in FreeCAD, Part, Reverse shapes), and export it again.",
            };
        }

        warnings.Add(new Notice(UnitAssumed, $"BREP says no unit, so {file.Name} is read as millimetres{(Size(Boxes.Of(part)) is { } size ? $" ({size})" : "")}.")
        {
            Try = "If its size is wrong, Scale it (by 25.4 where it was drawn in inches).",
            Note = true,
        });
        return new PartValue(part)
        {
            Warnings = warnings,
            BodyNames = [],
            Imported = $"{file.Name}, its unit not said (read as mm)",
        };

        bool Within(Kerf.Geometry.Point3D p) => Math.Abs(p.X) <= bounds.MaxReach && Math.Abs(p.Y) <= bounds.MaxReach && Math.Abs(p.Z) <= bounds.MaxReach;
    }

    // Whether data is OCCT's binary BREP: it opens with a name of its own, "Open CASCADE Topology V4", where the text kind
    // says "CASCADE Topology V3".
    private static bool IsBinary(ReadOnlySpan<byte> bytes) =>
        bytes[..Math.Min(bytes.Length, 64)].IndexOf("Open CASCADE Topology V"u8) >= 0;

    private static ErrorValue TooLarge(string name, string why, string? detail) =>
        new("swarf.import-too-large", $"{name} is past the limits Swarf reads a BREP file within: {why}.")
        {
            Try = "Export the parts you need as files of their own, or one copy of a part repeated many times, and repeat it in Swarf.",
            Detail = detail,
        };

    // Kerf's refusal in a maker's words. A fault of Kerf's own is never said as the file's alone (C10).
    private static ErrorValue Refused(string name, Diagnostic? error) => error?.Code.Value switch
    {
        "exchange.limit-exceeded" => TooLarge(name, "its parts are too many, or listed too many times over", ErrorValue.Words(error.Message)),
        KerfFaults.Fault => ErrorValue.From(error) with
        {
            Message = $"Kerf couldn't read {name}: its reader met a fault of its own, a bug in Kerf. The file may be damaged too.",
            Try = "Save it again from the program that made it. " + Explain.Report,
            Unexplained = false,
        },
        // A stretch or a shear in the file's own placements, told by the value Kerf gives, never by its words.
        "exchange.malformed" when error.TryGetValue("departure", out _) || error.TryGetValue("scale", out _) => new ErrorValue("swarf.import-brep-stretched",
            $"{name} holds a shape placed stretched, sheared or at another size, which Swarf doesn't read, as it couldn't be shown as the file means it.")
        {
            Try = "Make the stretch part of the shape in the program that made it (in FreeCAD, a refined or a simple copy), and export it again, or export it as STEP.",
            Detail = ErrorValue.Words(error.Message),
        },
        _ => new ErrorValue("swarf.import-brep-unreadable", $"{name} isn't a BREP file Swarf can read, or it is cut short.")
        {
            Try = "Check it is Open CASCADE's text BREP (its first lines say \"CASCADE Topology\"), saved again from the program that made it, or export it as STEP.",
            Detail = ErrorValue.Words(error?.Message),
        },
    };

    // What of a shape is in no solid, by kind and count; "" for nothing.
    private static string Loose(Shape shape, long loose)
    {
        if (loose == 0)
        {
            return "";
        }

        var inSolids = new HashSet<Shape>(shape.Solids().SelectMany(s => ((Shape)s).Faces().Select(f => (Shape)f)), ShapeComparer.Same);
        var faces = shape.Faces().Count(f => !inSolids.Contains(f));
        var onFaces = new HashSet<Shape>(shape.Faces().SelectMany(f => ((Shape)f).Edges().Select(e => (Shape)e)), ShapeComparer.Same);
        var edges = shape.Edges().Count(e => !onFaces.Contains(e));
        var parts = new List<string>();
        if (faces > 0)
        {
            parts.Add(faces == 1 ? "1 face that is part of no solid (a surface)" : Invariant($"{faces:N0} faces that are part of no solid (surfaces)"));
        }

        if (edges > 0)
        {
            parts.Add(edges == 1 ? "1 curve" : Invariant($"{edges:N0} curves"));
        }

        return parts.Count == 0 ? "points" : string.Join(" and ", parts);
    }

    private static string? Size(Boxed box) =>
        box.TryGet(out var b) ? Invariant($"{b.Maximum.X - b.Minimum.X:0.###} × {b.Maximum.Y - b.Minimum.Y:0.###} × {b.Maximum.Z - b.Minimum.Z:0.###} mm") : null;
}
