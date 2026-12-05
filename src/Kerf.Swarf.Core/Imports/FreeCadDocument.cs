// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever the program imports a FreeCAD document: so the node and the exported code choose the
// same objects from the file, read them by the same code, and say the same of what they leave out. It uses only System,
// LINQ and Kerf, and names every other type in full, so it reads alike in both places.

using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// A FreeCAD document (<c>.FCStd</c>) read as its final shapes (C28, the owner's ruling of 1 December 2026): each solid it
/// shows comes in as a body named by its Label, with no history. A <c>.FCStd</c> is a zip holding <c>Document.xml</c> (the
/// objects and their properties), <c>GuiDocument.xml</c> (how each is shown) and each object's shape as OCCT's BREP, which
/// Kerf reads.
/// <para>
/// <b>What comes in is what FreeCAD shows.</b> Every object that stores a shape is a candidate, except a PartDesign Body's
/// own features (the Body's stored shape is its Tip's, placed: its features are its history). A candidate shown is read; one
/// hidden that another object uses (a Cut's tool, an Extrude's sketch) is an intermediate shape, counted; one hidden that
/// nothing uses is left out and said by its label. A hidden <c>App::Part</c> hides what it holds, as FreeCAD draws it.
/// A shape's BREP carries its object's own placement (FreeCAD keeps the two equal), so only the placements of the
/// <c>App::Part</c>s above it are composed, from Document.xml. FreeCAD's lengths are millimetres, always.
/// </para>
/// <para>
/// <b>Wrong is loud:</b> a shape that doesn't read, one missing from the zip, an object never recomputed or whose last
/// recompute failed, a link (to another file or within this one), what isn't a solid, a newer format: each said by label.
/// <b>Someone else's data:</b> the zip is never extracted; its entries are counted from its end record before its directory
/// is read, every name is judged before any is read, each entry's bytes are counted as they decompress (never the sizes the
/// zip claims), the XML is read with no DTD and no resolver and its depth bounded, and the whole reading is behind one
/// boundary, so whatever a damaged file makes .NET throw is a refusal in Swarf's words.
/// </para>
/// </summary>
public static class FreeCadDocument
{
    // <exported>
    /// <summary>The bounds a FreeCAD document is read within, each past any real document: the tests give smaller ones.</summary>
    public sealed record FreeCadLimits
    {
        /// <summary>The most entries in the zip: a shape file per object, and FreeCAD's few of its own.</summary>
        public int MaxEntries { get; init; } = 20_000;

        /// <summary>The most bytes Document.xml or GuiDocument.xml may decompress to: a document of thousands of objects is a
        /// few megabytes.</summary>
        public long MaxXmlBytes { get; init; } = 64L * 1024 * 1024;

        /// <summary>The most bytes one shape may decompress to: Swarf's largest file (256 MB).</summary>
        public long MaxShapeBytes { get; init; } = 256L * 1024 * 1024;

        /// <summary>The most bytes every entry read may decompress to together.</summary>
        public long MaxTotalBytes { get; init; } = 1024L * 1024 * 1024;

        /// <summary>The deepest the XML nests: FreeCAD's is under ten.</summary>
        public int MaxDepth { get; init; } = 64;

        /// <summary>The most objects a document may hold.</summary>
        public int MaxObjects { get; init; } = 20_000;

        /// <summary>The default bounds.</summary>
        public static FreeCadLimits Default { get; } = new();
    }

    /// <summary>A body read: the label FreeCAD gives it (with a number where its shape holds several solids), its solid in
    /// millimetres, placed, and the object it came from.</summary>
    public sealed record FreeCadBody(string Label, global::Kerf.Topology.Shape Solid, string Object);

    /// <summary>Something said of the reading: Swarf's code, its words, what to try, and Kerf's words where Kerf said it.</summary>
    public sealed record FreeCadNote(string Code, string Words, string Try = "", string? Detail = null);

    /// <summary>A document read: its bodies in the document's order, what was said, and a line saying what it was.</summary>
    public sealed record FreeCadRead(System.Collections.Generic.IReadOnlyList<FreeCadBody> Bodies, System.Collections.Generic.IReadOnlyList<FreeCadNote> Notes, string Summary);

    /// <summary>The newest Document.xml schema Swarf knows: FreeCAD's from 0.14 to 1.0.</summary>
    public const int KnownSchema = 4;

    /// <summary>The newest file version Swarf knows, written by FreeCAD 0.19 to 1.0.</summary>
    public const int KnownFileVersion = 1;

    /// <summary>
    /// A FreeCAD document's final solids, or why it can't be read (<see cref="Refused"/>, a code and words a maker can act
    /// on). The one boundary: anything else the reading throws is said as the file being damaged, with where; a cancellation
    /// is passed on.
    /// </summary>
    public static FreeCadRead OpenFreeCad(byte[] bytes, string fileName, System.Threading.CancellationToken cancellationToken, FreeCadLimits? limits = null)
    {
        var where = new string[] { "its zip's directory" };
        try
        {
            return FreeCadReadAll(bytes, fileName, limits ?? FreeCadLimits.Default, where, cancellationToken);
        }
        catch (System.Exception e) when (e is not (Refused or System.OperationCanceledException))
        {
            throw new Refused("swarf.import-freecad-damaged", $"{fileName} is damaged ({where[0]}), so Swarf can't read it.",
                "Open it in FreeCAD and save it again.");
        }
    }

    /// <summary>
    /// How many entries a zip's directory says it holds, read from its end record (and the zip64 one where that says so)
    /// before the directory itself is read, so a zip claiming millions of entries is refused without reading one. Null where
    /// there is no end record: not a zip.
    /// </summary>
    public static long? ZipEntryCount(System.ReadOnlySpan<byte> zip)
    {
        // The end record is 22 bytes and a comment of up to 65,535 after it: looked for from the end.
        for (var at = zip.Length - 22; at >= System.Math.Max(0, zip.Length - 22 - 65_535); at--)
        {
            if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(zip[at..]) != 0x06054b50)
            {
                continue;
            }

            long count = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(zip[(at + 10)..]);
            if (count == 0xFFFF && at >= 20 && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(zip[(at - 20)..]) == 0x07064b50)
            {
                // Zip64: the locator says where the zip64 end record is, which holds the true count.
                var record = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(zip[(at - 20 + 8)..]);
                if (zip.Length < 56 || record > (ulong)(zip.Length - 56) || System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(zip[(int)record..]) != 0x06064b50)
                {
                    return long.MaxValue; // a zip64 record that isn't where it says: as good as unbounded
                }

                var big = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(zip[((int)record + 32)..]);
                count = big > long.MaxValue ? long.MaxValue : (long)big;
            }

            return count;
        }

        return null;
    }

    /// <summary>Whether a name within a zip stays within it: no <c>..</c> or <c>.</c> part, no backslash, no drive, no empty
    /// part, nothing that names another computer, no control character.</summary>
    public static bool ZipNameStaysInside(string name)
    {
        if (name.Length == 0 || name.Contains('\\', System.StringComparison.Ordinal) || name.Contains(':', System.StringComparison.Ordinal) ||
            name.StartsWith('/') || name.Any(char.IsControl))
        {
            return false;
        }

        return name.Split('/').All(p => p.Length > 0 && p != ".." && p != ".");
    }

    // An object of Document.xml as the reading needs it.
    private sealed class FreeCadObject
    {
        public required string Name { get; init; }
        public string Type { get; set; } = "";
        public string Label { get; set; } = "";
        public bool Touched { get; set; }
        public bool Invalid { get; set; }
        public string? Error { get; set; }
        public string? ShapeFile { get; set; }
        public bool HasShape { get; set; }
        public bool? Visible { get; set; }
        public bool? ShownInGui { get; set; }
        public uint? Colour { get; set; }
        public double[]? Placement { get; set; }
        public System.Collections.Generic.List<string> Group { get; } = [];
        public System.Collections.Generic.List<string> Uses { get; } = [];
        public System.Collections.Generic.List<string> OtherFiles { get; } = [];
        public string? LinkedTo { get; set; }
        public string? LinkedFile { get; set; }

        public string Said => Label.Length == 0 || Label == Name ? $"\"{Name}\"" : $"\"{Label}\" ({Name})";
    }

    private static readonly string[] FreeCadStructure = ["App::Origin", "App::Line", "App::Plane", "App::Point", "App::Part", "PartDesign::Body", "App::DocumentObjectGroup", "App::DocumentObjectGroupPython"];

    // Kinds whose shape is never a solid (sketches, datums): hidden, they are left out with the intermediate shapes, not each
    // warned of; shown, each is said as not a solid.
    private static bool FreeCadNeverSolid(string type) =>
        type.StartsWith("Sketcher::", System.StringComparison.Ordinal) || type.StartsWith("Part::Part2DObject", System.StringComparison.Ordinal) ||
        type.StartsWith("PartDesign::Plane", System.StringComparison.Ordinal) || type.StartsWith("PartDesign::Line", System.StringComparison.Ordinal) ||
        type.StartsWith("PartDesign::Point", System.StringComparison.Ordinal) || type.StartsWith("PartDesign::CoordinateSystem", System.StringComparison.Ordinal) ||
        type.StartsWith("Part::Datum", System.StringComparison.Ordinal);

    private static bool FreeCadIsLink(string type) => type.StartsWith("App::Link", System.StringComparison.Ordinal);

    private static FreeCadRead FreeCadReadAll(byte[] bytes, string fileName, FreeCadLimits limits, string[] where, System.Threading.CancellationToken token)
    {
        switch (ZipEntryCount(bytes))
        {
            case null:
                throw new Refused("swarf.import-freecad-unreadable", $"{fileName} isn't a FreeCAD document Swarf can read: it isn't a zip archive, as every .FCStd is.",
                    "Check it is a FreeCAD document, saved again from FreeCAD.");
            case var n when n > limits.MaxEntries:
                throw new Refused("swarf.import-too-large", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"{fileName} holds {n:N0} files in its archive, more than the {limits.MaxEntries:N0} Swarf reads in a FreeCAD document."));
        }

        using var zip = new System.IO.Compression.ZipArchive(new System.IO.MemoryStream(bytes, writable: false), System.IO.Compression.ZipArchiveMode.Read);
        if (zip.Entries.Count > limits.MaxEntries)
        {
            throw new Refused("swarf.import-too-large", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{fileName} holds {zip.Entries.Count:N0} files in its archive, more than the {limits.MaxEntries:N0} Swarf reads in a FreeCAD document."));
        }

        // Every name judged before any entry is read: one that could leave the archive refuses the file, and two of one name
        // can't be told apart, so neither is taken.
        var entries = new System.Collections.Generic.Dictionary<string, System.IO.Compression.ZipArchiveEntry>(System.StringComparer.Ordinal);
        foreach (var entry in zip.Entries)
        {
            if (!ZipNameStaysInside(entry.FullName.TrimEnd('/')))
            {
                throw new Refused("swarf.import-freecad-unsafe-path", $"{fileName} holds a file named so that it would lie outside the archive, which FreeCAD never writes, so it isn't read.",
                    "Open it in FreeCAD and save it again.");
            }

            if (!entry.FullName.EndsWith('/') && !entries.TryAdd(entry.FullName, entry))
            {
                throw new Refused("swarf.import-freecad-unreadable", $"{fileName} holds two files of the same name, so which is meant can't be told.");
            }
        }

        long total = 0;
        byte[] Bytes(System.IO.Compression.ZipArchiveEntry entry, long bound)
        {
            // Counted as it decompresses: the size the zip claims is never trusted, so a zip bomb stops at the bound.
            using var opened = entry.Open();
            using var kept = new System.IO.MemoryStream();
            var buffer = new byte[81920];
            int n;
            while ((n = opened.Read(buffer, 0, buffer.Length)) > 0)
            {
                token.ThrowIfCancellationRequested();
                total += n;
                if (kept.Length + n > bound || total > limits.MaxTotalBytes)
                {
                    var over = kept.Length + n > bound ? bound : limits.MaxTotalBytes;
                    throw new Refused("swarf.import-too-large",
                        $"{fileName} decompresses to more than {over / (1024 * 1024)} MB{(over == bound ? $" in {entry.FullName}" : "")}, more than Swarf reads in a FreeCAD document.",
                        "It may be a file made to fill memory (a zip bomb); if it is a real document, open it in FreeCAD and save it again.");
                }

                kept.Write(buffer, 0, n);
            }

            return kept.ToArray();
        }

        System.Xml.Linq.XDocument Xml(System.IO.Compression.ZipArchiveEntry entry)
        {
            var data = Bytes(entry, limits.MaxXmlBytes);
            var settings = new System.Xml.XmlReaderSettings
            {
                DtdProcessing = System.Xml.DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersFromEntities = 0,
                MaxCharactersInDocument = limits.MaxXmlBytes,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
            };
            try
            {
                // Its depth judged in a first pass that builds nothing, then read whole.
                using (var reader = System.Xml.XmlReader.Create(new System.IO.MemoryStream(data, writable: false), settings))
                {
                    while (reader.Read())
                    {
                        if (reader.Depth > limits.MaxDepth)
                        {
                            throw new Refused("swarf.import-too-large", $"{fileName}'s {entry.FullName} nests deeper than {limits.MaxDepth}, far deeper than FreeCAD writes, so it isn't read.");
                        }
                    }
                }

                using var again = System.Xml.XmlReader.Create(new System.IO.MemoryStream(data, writable: false), settings);
                return System.Xml.Linq.XDocument.Load(again);
            }
            catch (System.Xml.XmlException)
            {
                throw new Refused("swarf.import-freecad-unreadable", $"{fileName} isn't a FreeCAD document Swarf can read: its {entry.FullName} isn't well-formed XML, or uses a DTD, which FreeCAD never writes.",
                    "Open it in FreeCAD and save it again.");
            }
        }

        if (!entries.TryGetValue("Document.xml", out var documentEntry))
        {
            throw new Refused("swarf.import-freecad-unreadable", $"{fileName} isn't a FreeCAD document Swarf can read: it holds no Document.xml, as every .FCStd does.",
                "Check it is a FreeCAD document, saved again from FreeCAD.");
        }

        where[0] = "its Document.xml";
        var document = Xml(documentEntry);
        var root = document.Root;
        if (root is null || root.Name.LocalName != "Document")
        {
            throw new Refused("swarf.import-freecad-unreadable", $"{fileName} isn't a FreeCAD document Swarf can read: its Document.xml isn't a FreeCAD document's.");
        }

        var notes = new System.Collections.Generic.List<FreeCadNote>();
        static int? Number(string? text) => int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
        var program = ((string?)root.Attribute("ProgramVersion"))?.Trim();
        var schema = Number((string?)root.Attribute("SchemaVersion"));
        if (schema is > KnownSchema)
        {
            throw new Refused("swarf.import-freecad-newer",
                $"{fileName} was saved by a newer FreeCAD{(string.IsNullOrEmpty(program) ? "" : $" ({program})")}, in a document format (schema {schema}) Swarf doesn't know, so it isn't read rather than read wrongly.",
                "Export the solids from FreeCAD as STEP and import that, or look for a newer Swarf.");
        }

        if (schema is null or < KnownSchema)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-older",
                $"{fileName} was saved by an older FreeCAD{(string.IsNullOrEmpty(program) ? "" : $" ({program})")} than Swarf has been checked against (document schema {schema?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "not given"}).",
                "Check the solids against the document in FreeCAD; saving it again in a current FreeCAD makes it one Swarf knows."));
        }

        var fileVersion = Number((string?)root.Attribute("FileVersion"));
        if (fileVersion is > KnownFileVersion)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-newer",
                $"{fileName} was saved by a newer FreeCAD{(string.IsNullOrEmpty(program) ? "" : $" ({program})")} as file version {fileVersion}; Swarf knows version {KnownFileVersion}, so what changed since may be read wrongly.",
                "Check the solids against the document in FreeCAD, or export them from FreeCAD as STEP and import that."));
        }

        // The objects: their kinds and states from <Objects>, their properties from <ObjectData>.
        var objects = new System.Collections.Generic.Dictionary<string, FreeCadObject>(System.StringComparer.Ordinal);
        var order = new System.Collections.Generic.List<FreeCadObject>();
        FreeCadObject Object(string name)
        {
            if (!objects.TryGetValue(name, out var o))
            {
                if (objects.Count >= limits.MaxObjects)
                {
                    throw new Refused("swarf.import-too-large", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                        $"{fileName} holds more than {limits.MaxObjects:N0} objects, more than Swarf reads in a FreeCAD document."));
                }

                objects[name] = o = new FreeCadObject { Name = name };
                order.Add(o);
            }

            return o;
        }

        static bool Flag(System.Xml.Linq.XElement e, string name) => (string?)e.Attribute(name) is "1" or "true" or "True";
        foreach (var e in System.Xml.Linq.Extensions.Elements(root.Elements("Objects"), "Object"))
        {
            if ((string?)e.Attribute("name") is not { Length: > 0 } name)
            {
                continue;
            }

            var o = Object(name);
            o.Type = (string?)e.Attribute("type") ?? "";
            o.Touched |= Flag(e, "Touched");
            o.Invalid |= Flag(e, "Invalid");
            o.Error ??= (string?)e.Attribute("Error");
        }

        static bool? Bool(System.Xml.Linq.XElement property) => (string?)property.Element("Bool")?.Attribute("value") switch
        {
            "true" or "True" or "1" => true,
            "false" or "False" or "0" => false,
            _ => null,
        };

        static double[]? Placed(System.Xml.Linq.XElement property)
        {
            if (property.Element("PropertyPlacement") is not { } p)
            {
                return null;
            }

            var keys = new[] { "Px", "Py", "Pz", "Q0", "Q1", "Q2", "Q3" };
            var values = new double[7];
            for (var i = 0; i < 7; i++)
            {
                if (!double.TryParse((string?)p.Attribute(keys[i]), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out values[i]) ||
                    !double.IsFinite(values[i]))
                {
                    return [double.NaN];
                }
            }

            return values;
        }

        foreach (var e in System.Xml.Linq.Extensions.Elements(root.Elements("ObjectData"), "Object"))
        {
            token.ThrowIfCancellationRequested();
            if ((string?)e.Attribute("name") is not { Length: > 0 } name)
            {
                continue;
            }

            var o = Object(name);
            o.Touched |= Flag(e, "Touched");
            o.Invalid |= Flag(e, "Invalid");
            foreach (var property in System.Xml.Linq.Extensions.Elements(e.Elements("Properties"), "Property"))
            {
                var pname = (string?)property.Attribute("name") ?? "";
                var ptype = (string?)property.Attribute("type") ?? "";
                switch (pname)
                {
                    case "Label":
                        o.Label = (string?)property.Element("String")?.Attribute("value") ?? "";
                        break;
                    case "Visibility":
                        o.Visible = Bool(property);
                        break;
                    case "Placement" when ptype == "App::PropertyPlacement":
                        o.Placement = Placed(property);
                        break;
                    case "Shape" when ptype == "Part::PropertyPartShape":
                        o.HasShape = true;
                        o.ShapeFile = (string?)property.Element("Part")?.Attribute("file") is { Length: > 0 } file ? file : null;
                        break;
                }

                // What it refers to: a group's members (holding, not using), every other link (using), and any other file.
                foreach (var link in property.Descendants())
                {
                    var local = link.Name.LocalName;
                    var target = local switch
                    {
                        "Link" => (string?)link.Attribute("value") ?? (string?)link.Attribute("obj"),
                        "LinkSub" => (string?)link.Attribute("value"),
                        "XLink" or "XLinkSub" => (string?)link.Attribute("name"),
                        _ => null,
                    };
                    var otherFile = local is "XLink" or "XLinkSub" ? (string?)link.Attribute("file") : null;
                    if (!string.IsNullOrEmpty(otherFile))
                    {
                        o.OtherFiles.Add(otherFile);
                    }

                    if (pname == "LinkedObject")
                    {
                        o.LinkedTo ??= target;
                        o.LinkedFile ??= string.IsNullOrEmpty(otherFile) ? null : otherFile;
                    }

                    if (string.IsNullOrEmpty(target))
                    {
                        continue;
                    }

                    if (pname is "Group" or "Origin" or "OriginFeatures" or "Tip")
                    {
                        if (pname == "Group")
                        {
                            o.Group.Add(target);
                        }
                    }
                    else if (string.IsNullOrEmpty(otherFile))
                    {
                        o.Uses.Add(target);
                    }
                }
            }
        }

        // How each is shown, from GuiDocument.xml where the document has one (one saved without FreeCAD's window has none,
        // and the objects' own Visibility, written since 0.19, says it instead).
        if (entries.TryGetValue("GuiDocument.xml", out var guiEntry))
        {
            where[0] = "its GuiDocument.xml";
            var gui = Xml(guiEntry).Root;
            foreach (var view in gui is null ? [] : System.Xml.Linq.Extensions.Elements(gui.Elements("ViewProviderData"), "ViewProvider"))
            {
                if ((string?)view.Attribute("name") is not { } name || !objects.TryGetValue(name, out var o))
                {
                    continue;
                }

                foreach (var property in System.Xml.Linq.Extensions.Elements(view.Elements("Properties"), "Property"))
                {
                    switch ((string?)property.Attribute("name"))
                    {
                        case "Visibility":
                            o.ShownInGui = Bool(property);
                            break;
                        case "ShapeColor" when uint.TryParse((string?)property.Element("PropertyColor")?.Attribute("value"), System.Globalization.NumberStyles.Integer,
                                                             System.Globalization.CultureInfo.InvariantCulture, out var packed):
                            o.Colour = packed;
                            break;
                    }
                }
            }
        }

        // Where each object sits: the Body that holds it as a feature, and the App::Parts above it.
        var holder = new System.Collections.Generic.Dictionary<string, FreeCadObject>(System.StringComparer.Ordinal);
        foreach (var o in order)
        {
            foreach (var member in o.Group)
            {
                if (objects.ContainsKey(member) && member != o.Name)
                {
                    holder.TryAdd(member, o);
                }
            }
        }

        System.Collections.Generic.List<FreeCadObject> Above(FreeCadObject o)
        {
            var above = new System.Collections.Generic.List<FreeCadObject>();
            var seen = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal) { o.Name };
            for (var at = o; holder.TryGetValue(at.Name, out var up) && seen.Add(up.Name); at = up)
            {
                above.Add(up);
            }

            return above;
        }

        bool Shown(FreeCadObject o) => (o.ShownInGui ?? o.Visible) != false;
        var used = new System.Collections.Generic.HashSet<string>(order.SelectMany(o => o.Uses.Where(u => u != o.Name)), System.StringComparer.Ordinal);

        var bodies = new System.Collections.Generic.List<FreeCadBody>();
        var hidden = new System.Collections.Generic.List<string>();
        var notSolid = new System.Collections.Generic.List<string>();
        var noShape = new System.Collections.Generic.List<string>();
        var unreadable = new System.Collections.Generic.List<(string Said, string? Detail)>();
        var notRecomputed = new System.Collections.Generic.List<string>();
        var failed = new System.Collections.Generic.List<(string Said, string? Error)>();
        var external = new System.Collections.Generic.List<(string Said, string File)>();
        var internalLinks = new System.Collections.Generic.List<(string Said, string? To)>();
        var otherFiles = new System.Collections.Generic.List<(string Said, string File)>();
        var invalidSolids = new System.Collections.Generic.List<string>();
        var coloured = new System.Collections.Generic.List<string>();
        var leftOut = new System.Collections.Generic.List<string>();
        var badPlacement = new System.Collections.Generic.List<string>();
        var intermediate = 0;
        var quietlyNotSolid = 0;

        foreach (var o in order)
        {
            token.ThrowIfCancellationRequested();
            var above = Above(o);
            if (above.Any(a => a.Type.StartsWith("PartDesign::Body", System.StringComparison.Ordinal)) || o.Type.StartsWith("App::Origin", System.StringComparison.Ordinal) ||
                above.Any(a => a.Type.StartsWith("App::Origin", System.StringComparison.Ordinal)))
            {
                continue; // a Body's features are its history, and an origin's axes and planes are FreeCAD's, not the document's
            }

            var link = FreeCadIsLink(o.Type);
            if (!o.HasShape && !link)
            {
                if (System.Array.IndexOf(FreeCadStructure, o.Type) < 0)
                {
                    leftOut.Add($"{o.Said} ({o.Type})");
                }

                continue;
            }

            // Shown only where it and every App::Part above it are shown (a plain group's eye sets its members' own).
            var shown = Shown(o) && above.Where(a => a.Type == "App::Part").All(Shown);
            if (!shown)
            {
                if (used.Contains(o.Name) || FreeCadNeverSolid(o.Type))
                {
                    intermediate++;
                }
                else
                {
                    hidden.Add(o.Said);
                }

                continue;
            }

            if (link)
            {
                if (o.LinkedFile is { } other)
                {
                    external.Add((o.Said, other));
                }
                else
                {
                    internalLinks.Add((o.Said, o.LinkedTo is { } to && objects.TryGetValue(to, out var target) ? target.Said : o.LinkedTo));
                }

                continue;
            }

            if (o.Invalid)
            {
                failed.Add((o.Said, o.Error));
            }
            else if (o.Touched)
            {
                notRecomputed.Add(o.Said);
            }

            foreach (var other in o.OtherFiles.Distinct(System.StringComparer.Ordinal))
            {
                otherFiles.Add((o.Said, other));
            }

            if (o.ShapeFile is not { } shapeFile)
            {
                noShape.Add(o.Said);
                continue;
            }

            if (!ZipNameStaysInside(shapeFile) || !entries.TryGetValue(shapeFile, out var shapeEntry))
            {
                unreadable.Add((o.Said, $"Its shape, {shapeFile}, isn't in the file."));
                continue;
            }

            where[0] = $"the shape of {o.Said}, {shapeFile}";
            var brep = Bytes(shapeEntry, limits.MaxShapeBytes);
            using var stream = new System.IO.MemoryStream(brep, writable: false);
            var read = global::Kerf.Exchange.Brep.Read(stream, new global::Kerf.Exchange.ReadLimits { MaxBytes = limits.MaxShapeBytes }, token);
            // What Kerf warns of as it reads a shape is kept as every Kerf warning is: the node's, and the program's to say.
            Warned.Keep(read.Diagnostics);
            if (!read.TryGetValue(out var shape))
            {
                unreadable.Add((o.Said, read.Error?.Message));
                continue;
            }

            // The App::Parts above it place it: their placements aren't in its shape, which is in their frame.
            var placement = new global::Kerf.Topology.Placement();
            var placedWell = true;
            foreach (var part in Enumerable.Reverse(above).Where(a => a.Type == "App::Part"))
            {
                if (part.Placement is not { } p)
                {
                    continue;
                }

                if (FreeCadPlacement(p) is not { } transform)
                {
                    placedWell = false;
                    break;
                }

                placement *= new global::Kerf.Topology.Placement(transform);
            }

            if (!placedWell)
            {
                badPlacement.Add(o.Said);
                continue;
            }

            var placed = placement.IsIdentity ? shape : shape.Moved(placement);
            var solids = placed.Solids();
            if (solids.Count == 0)
            {
                if (placed.Faces().Count == 0 && placed.Edges().Count == 0 && placed.Vertices().Count == 0)
                {
                    noShape.Add(o.Said);
                }
                else if (FreeCadNeverSolid(o.Type))
                {
                    quietlyNotSolid++;
                    notSolid.Add(o.Said);
                }
                else
                {
                    notSolid.Add(o.Said);
                }

                continue;
            }

            var label = o.Label.Length == 0 ? o.Name : o.Label;
            for (var i = 0; i < solids.Count; i++)
            {
                var solid = (global::Kerf.Topology.Shape)solids[i];
                bodies.Add(new FreeCadBody(solids.Count == 1 ? label : $"{label} {i + 1}", solid, o.Name));
                if (!solid.IsValid)
                {
                    invalidSolids.Add(solids.Count == 1 ? o.Said : $"{o.Said}, solid {i + 1}");
                }
            }

            // FreeCAD's default grey (0.8, 0.8, 0.8), with any transparency byte: any other colour is the maker's.
            if (o.Colour is { } colour && (colour >> 8) != 0xCCCCCC)
            {
                coloured.Add(o.Said);
            }
        }

        where[0] = "what it holds";
        static string Listed(System.Collections.Generic.IEnumerable<string> items)
        {
            var all = items.ToList();
            return all.Count <= 10 ? string.Join(", ", all) : string.Join(", ", all.Take(10)) + $" and {all.Count - 10} more";
        }

        if (external.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-external-link",
                $"{fileName} links to other FreeCAD documents, which Swarf doesn't read: {Listed(external.Select(x => $"{x.Said} to {x.File}"))}; left out.",
                "Open the document in FreeCAD and export its solids as STEP (which places what links bring in), or import each linked document too."));
        }

        if (internalLinks.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-link",
                $"{fileName} holds links, which Swarf doesn't place yet: {Listed(internalLinks.Select(x => x.To is null ? x.Said : $"{x.Said}, a link to {x.To}"))}; left out.",
                "In FreeCAD, make a simple copy of each linked solid where it is placed (Part, Create a copy, Create simple copy), save, and import again; or export the solids as STEP."));
        }

        if (unreadable.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-shape-unreadable",
                $"Kerf couldn't read the shape of {Listed(unreadable.Select(x => x.Said))} in {fileName}; left out.",
                "Open the document in FreeCAD, recompute it (Ctrl+R) and save it again.", string.Join(" ", unreadable.Select(x => x.Detail).Where(d => !string.IsNullOrEmpty(d)))));
        }

        if (noShape.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-no-shape",
                $"{fileName} stores no shape for {Listed(noShape)}: FreeCAD never worked {(noShape.Count == 1 ? "it" : "them")} out, or {(noShape.Count == 1 ? "it is" : "they are")} empty; left out.",
                "Open the document in FreeCAD, recompute it (Ctrl+R) and save it again."));
        }

        if (failed.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-failed",
                $"FreeCAD's last recompute of {Listed(failed.Select(x => x.Said))} in {fileName} failed, so the shape imported is the one it last stored, which may be out of date.",
                "Fix the error in FreeCAD, recompute and save, and take the new file.", string.Join(" ", failed.Select(x => x.Error).Where(d => !string.IsNullOrEmpty(d)))));
        }

        if (notRecomputed.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-not-recomputed",
                $"{Listed(notRecomputed)} in {fileName} changed in FreeCAD and {(notRecomputed.Count == 1 ? "wasn't" : "weren't")} recomputed before it was saved, so the shape imported may be out of date.",
                "Open the document in FreeCAD, recompute it (Ctrl+R), save, and take the new file."));
        }

        if (otherFiles.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-other-document",
                $"{Listed(otherFiles.Select(x => $"{x.Said} (from {x.File})"))} in {fileName} depend{(otherFiles.Count == 1 ? "s" : "")} on another FreeCAD document; the shape imported is the one last saved here, not read from that document.",
                "If the other document has changed, open this one in FreeCAD, recompute and save, and take the new file."));
        }

        if (badPlacement.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-placement",
                $"The placement of the App::Part holding {Listed(badPlacement)} in {fileName} can't be read, so {(badPlacement.Count == 1 ? "it is" : "they are")} left out rather than put in the wrong place.",
                "Open the document in FreeCAD, check the Part's placement, and save it again."));
        }

        if (hidden.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-hidden",
                $"{Listed(hidden)} {(hidden.Count == 1 ? "is" : "are")} hidden in {fileName}, and nothing uses {(hidden.Count == 1 ? "it" : "them")}, so {(hidden.Count == 1 ? "it is" : "they are")} left out: Swarf imports what FreeCAD shows.",
                "To bring one in, show it in FreeCAD (Space), save, and take the new file."));
        }

        if (notSolid.Count > quietlyNotSolid || (notSolid.Count > 0 && bodies.Count == 0))
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-not-solid",
                $"{Listed(notSolid)} in {fileName} {(notSolid.Count == 1 ? "isn't a solid" : "aren't solids")} (a sketch, a surface or a wire), so {(notSolid.Count == 1 ? "it is" : "they are")} left out: Swarf imports solids.",
                "If one should be a solid, make it one in FreeCAD (Part, Convert to solid, or a Pad of a sketch) and save."));
        }

        if (leftOut.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-left-out",
                $"{fileName} holds what isn't a shape, left out: {Listed(leftOut)}.",
                "Spreadsheets, drawings, meshes and the rest aren't brought in; a mesh is better exported from FreeCAD as STL or 3MF and imported."));
        }

        if (invalidSolids.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-invalid-solid",
                $"{Listed(invalidSolids)} in {fileName} {(invalidSolids.Count == 1 ? "isn't a valid solid" : "aren't valid solids")} as read: a cut, a fillet or a hole on {(invalidSolids.Count == 1 ? "it" : "them")} may fail, and {(invalidSolids.Count == 1 ? "its" : "their")} volume may be wrong.",
                "Check it in FreeCAD (Part, Check geometry), repair it, and save again."));
        }

        if (coloured.Count > 0)
        {
            notes.Add(new FreeCadNote("swarf.import-freecad-colours",
                $"The colours of {Listed(coloured)} in {fileName} are left out: Swarf colours bodies by its own palette."));
        }

        if (bodies.Count == 0)
        {
            var why = notes.Count == 0 ? "" : " " + string.Join(" ", notes.Select(n => n.Words));
            throw new Refused("swarf.import-freecad-no-solid", $"{fileName} shows no solid Swarf can import.{why}",
                notes.FirstOrDefault()?.Try is { Length: > 0 } first ? first : "Open it in FreeCAD, show the solids you want (Space), recompute (Ctrl+R) and save.");
        }

        var summary = $"{fileName}{(string.IsNullOrEmpty(program) ? "" : $", saved by FreeCAD {program}")}, in millimetres: {bodies.Count} {(bodies.Count == 1 ? "solid" : "solids")}";
        if (intermediate > 0)
        {
            summary += $"; {intermediate} hidden {(intermediate == 1 ? "shape" : "shapes")} used by others (sketches, tools, steps) left out";
        }

        return new FreeCadRead(bodies, notes, summary);
    }

    /// <summary>A FreeCAD placement (Px, Py, Pz, then its rotation as a quaternion x, y, z, w) as Kerf's transformation;
    /// null where it isn't one (not numbers, or a rotation of no length).</summary>
    public static global::Kerf.Geometry.Transform3D? FreeCadPlacement(double[] p)
    {
        if (p.Length != 7)
        {
            return null;
        }

        var (x, y, z, w) = (p[3], p[4], p[5], p[6]);
        var length = System.Math.Sqrt((x * x) + (y * y) + (z * z) + (w * w));
        if (!(length > 1e-12))
        {
            return null;
        }

        (x, y, z, w) = (x / length, y / length, z / length, w / length);
        return global::Kerf.Geometry.Transform3D.Values(
            1 - (2 * ((y * y) + (z * z))), 2 * ((x * y) - (z * w)), 2 * ((x * z) + (y * w)), p[0],
            2 * ((x * y) + (z * w)), 1 - (2 * ((x * x) + (z * z))), 2 * ((y * z) - (x * w)), p[1],
            2 * ((x * z) - (y * w)), 2 * ((y * z) + (x * w)), 1 - (2 * ((x * x) + (y * y))), p[2]);
    }
    // </exported>
}
