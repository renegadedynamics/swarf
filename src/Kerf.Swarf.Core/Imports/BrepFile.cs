// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever the program imports a BREP: so the node and the exported code read the same files,
// within the same bounds, and refuse the rest with one code and the same words. It uses only System, LINQ and Kerf, and
// Swarf's own ExactSolids, FreeCadDocument (its bounds and its count of what a shape holds), Boxes and Refused, exported
// beside it.
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// A BREP file read as its solids: what <see cref="BrepImport"/>'s node and the exported C# both run. Read within the bounds
/// a FreeCAD document's shapes are, as those are BREP too (<see cref="FreeCadDocument.FreeCadLimits"/>): a small file can
/// list one shape a million times over.
/// </summary>
public static class BrepFile
{
    // <exported>
    /// <summary>A file read: its solids as one part, and what Swarf says of them (Kerf's own warnings on reading
    /// it are kept as every Kerf warning is, <c>Warned</c>).</summary>
    public sealed record Read(Part Part, System.Collections.Generic.IReadOnlyList<ExactSolids.Said> Said);

    /// <summary>The solids of a BREP file called <paramref name="name"/>, or a refusal (<see cref="Refused"/>); a fault in
    /// Kerf's reader ends it as Kerf's (<see cref="KerfFaulted"/>).</summary>
    public static Read Open(byte[] bytes, string name, System.Threading.CancellationToken token = default, FreeCadDocument.FreeCadLimits? limits = null)
    {
        var bounds = limits ?? FreeCadDocument.FreeCadLimits.Default;
        if (IsBinary(bytes))
        {
            throw new Refused("swarf.import-brep-binary", $"{name} is a binary BREP, which Swarf doesn't read: it reads the text kind.",
                "Save it as a text BREP (FreeCAD's .brep export writes one), or as STEP.");
        }

        using var stream = new System.IO.MemoryStream(bytes, writable: false);
        var read = global::Kerf.Exchange.Brep.Read(stream, new global::Kerf.Exchange.ReadLimits
        {
            MaxBytes = bounds.MaxShapeBytes,
            MaxTraversalSteps = bounds.MaxWalkSteps,
            MaxPlacementItems = bounds.MaxPlacementItems,
            MaxSubShapes = bounds.MaxShapeParts,
            MaxExpandedShapes = bounds.MaxShapeParts,
        }, token);
        // <not-exported>
        // Through the seam, so a test can plant a failure of Kerf's reader that no file is known to make (KerfSeam.Faults).
        read = KerfSeam.Planted("brep-file-read", read);
        // </not-exported>
        KerfFaults.Check(read.Diagnostics, $"reading {name}", asked: true);
        // What Kerf warns of as it reads is about the solids it gives, so it is kept, but its scaled root, said below in
        // Swarf's words with the scale, and a mirror inside a solid that Kerf couldn't settle, which ExactSolids refuses or turns round.
        if (read.IsSuccess)
        {
            Warned.Keep(System.Linq.Enumerable.Where(read.Diagnostics, d => d.Code != global::Kerf.Exchange.ExchangeDiagnostics.RootScaled && d.Code != global::Kerf.Exchange.ExchangeDiagnostics.MirrorInside));
        }

        if (!read.TryGetValue(out var shape))
        {
            throw Unread(name, read.Error);
        }

        // What it holds, counted before anything walks it: finding its solids and checking each costs what it holds, which a
        // few bytes can make millions.
        var holds = FreeCadDocument.FreeCadCountHeld(shape, token);
        if (holds.Solids > bounds.MaxSolids || holds.Parts > bounds.MaxShapeParts)
        {
            throw TooLarge(name, holds.Solids > bounds.MaxSolids
                ? Figures($"it holds {holds.Solids:N0} solids, more than the {bounds.MaxSolids:N0} Swarf imports")
                : Figures($"it holds {holds.Parts:N0} faces, edges and other parts, more than the {bounds.MaxShapeParts:N0} Swarf imports"), null);
        }

        var said = new System.Collections.Generic.List<ExactSolids.Said>();
        foreach (var d in System.Linq.Enumerable.Where(read.Diagnostics, d => d.Code == global::Kerf.Exchange.ExchangeDiagnostics.RootScaled))
        {
            said.Add(new ExactSolids.Said("swarf.import-brep-scaled",
                $"{name} places its shape at {(d.TryGetValue("scale", out var scale) ? Figures($"{scale:0.######} times") : "another")} its size, so it is imported at that size.",
                "Check its size against the part (the inspector shows it)."));
        }

        var loose = holds.Loose == 0 ? new ExactSolids.Loose(0, 0, 0) : ExactSolids.Loose.Of(shape);
        if (holds.Solids == 0)
        {
            throw new Refused("swarf.import-brep-no-solid", $"{name} holds no solid{(loose.Any ? loose.Said(" (only ", ")") : ": it is empty")}. Swarf imports a BREP file's solids.",
                "Make a solid of it in the program that made it, and export that (in FreeCAD, Part, Convert to solid).");
        }

        if (loose.Any)
        {
            said.Add(new ExactSolids.Said("swarf.import-brep-left-out", $"{name}: {loose.Said()} left out, as Swarf imports only solids.",
                "If they matter, make solids of them in the program that made the file, and export it again."));
        }

        var (solids, of, volume) = ExactSolids.Of(name, "swarf.import-brep", System.Linq.Enumerable.Select(shape.Solids(), s => (global::Kerf.Topology.Shape)s));
        said.AddRange(of);
        if (!(volume >= 1e-9))
        {
            throw new Refused("swarf.no-volume", $"{name}'s {(solids.Count == 1 ? "solid has" : "solids have")} no volume, so there is nothing of it to use.",
                "Check it in the program that made it, and export it again.");
        }

        // Too far to be a part, as a FreeCAD document's is judged: said and refused, as a file of one shape has nothing else.
        // One part from here, so its boxes are kept with it.
        var part = new Part(solids);
        if (Boxes.Enclosure(part).TryGet(out var reach) && !(Within(reach.Minimum) && Within(reach.Maximum)))
        {
            throw new Refused("swarf.import-brep-too-far", Figures($"{name} reaches more than {bounds.MaxReach / 1e6:0.###} km from the origin, so it isn't a part Swarf can model."),
                "Move it to the origin in the program that made it, check its size, and export it again.");
        }

        return new Read(part, said);

        bool Within(global::Kerf.Geometry.Point3D p) => System.Math.Abs(p.X) <= bounds.MaxReach && System.Math.Abs(p.Y) <= bounds.MaxReach && System.Math.Abs(p.Z) <= bounds.MaxReach;
    }

    /// <summary>The same as the exported code takes it: what is said kept (<c>Warned</c>).</summary>
    public static Part Taken(byte[] bytes, string name)
    {
        var read = Open(bytes, name);
        foreach (var s in read.Said)
        {
            Warned.Add(s.Code, s.Words);
        }

        return read.Part;
    }

    // Whether data is OCCT's binary BREP: it opens with a name of its own, "Open CASCADE Topology V4", where the text kind
    // says "CASCADE Topology V3".
    private static bool IsBinary(byte[] bytes) =>
        System.Text.Encoding.Latin1.GetString(bytes, 0, System.Math.Min(bytes.Length, 64)).Contains("Open CASCADE Topology V", System.StringComparison.Ordinal);

    // Figures as every message has them, in no one culture.
    private static string Figures(System.FormattableString words) => System.FormattableString.Invariant(words);

    private static Refused TooLarge(string name, string why, string? detail) =>
        new("swarf.import-too-large", $"{name} is past the limits Swarf reads a BREP file within: {why}.",
            "Export the parts you need as files of their own, or one copy of a part repeated many times, and repeat it in Swarf.") { Detail = detail };

    // Kerf's refusal in a maker's words.
    private static Refused Unread(string name, global::Kerf.Diagnostic? error) => error?.Code.Value switch
    {
        "exchange.limit-exceeded" => TooLarge(name, "its parts are too many, or listed too many times over", error.Message),
        // A stretch or a shear in the file's own placements, told by the value Kerf gives, never by its words.
        "exchange.malformed" when error.TryGetValue("departure", out _) || error.TryGetValue("scale", out _) => new Refused("swarf.import-brep-stretched",
            $"{name} holds a shape placed stretched, sheared or at another size, which Swarf doesn't read, as it couldn't be shown as the file means it.",
            "Make the stretch part of the shape in the program that made it (in FreeCAD, a refined or a simple copy), and export it again, or export it as STEP.") { Detail = error.Message },
        _ => new Refused("swarf.import-brep-unreadable", $"{name} isn't a BREP file Swarf can read, or it is cut short.",
            "Check it is Open CASCADE's text BREP (its first lines say \"CASCADE Topology\"), saved again from the program that made it, or export it as STEP.") { Detail = error?.Message },
    };
    // </exported>
}
