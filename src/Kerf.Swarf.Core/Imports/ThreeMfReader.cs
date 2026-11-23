using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Xml;
using Kerf.Swarf.Core.Values;
using static System.FormattableString;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// The bounds a 3MF is read within (C28: every piece of work bounded before it is done). A 3MF is a zip of XML, so each
/// thing that could grow without end is counted as it is read and refused past its bound, before more is done: the zip's
/// entries (from its own directory's count, before the directory is read), each entry's and all entries' bytes as they are
/// decompressed (so a zip bomb stops at the bound however small it claims to be), the XML's nesting, the vertices and
/// triangles read, the model parts, objects and build items, how deep components nest and how many triangles the build
/// places once every component is expanded (so an object placed a hundred times inside one placed a hundred times is
/// refused before any is). The defaults are far past any part a maker prints; the tests give smaller ones, so each bound is
/// shown working without the test doing the unbounded work.
/// </summary>
public sealed record ThreeMfLimits
{
    /// <summary>The most entries in the zip: a slicer's project holds tens.</summary>
    public int MaxEntries { get; init; } = 1_000;

    /// <summary>The most bytes one entry may decompress to: 1 GB, about ten million triangles of XML.</summary>
    public long MaxEntryBytes { get; init; } = 1024L * 1024 * 1024;

    /// <summary>The most bytes every entry read may decompress to together.</summary>
    public long MaxTotalBytes { get; init; } = 2L * 1024 * 1024 * 1024;

    /// <summary>The deepest the XML nests: a 3MF's model is six deep.</summary>
    public int MaxDepth { get; init; } = 32;

    /// <summary>The most vertices read, in every object together.</summary>
    public long MaxVertices { get; init; } = MeshImport.MaxTriangles;

    /// <summary>The most triangles read, and the most the build places with every component expanded.</summary>
    public long MaxTriangles { get; init; } = MeshImport.MaxTriangles;

    /// <summary>The most objects, and the most build items and components, each.</summary>
    public int MaxObjects { get; init; } = 100_000;

    /// <summary>The most model parts read (the production extension keeps objects in parts of their own).</summary>
    public int MaxParts { get; init; } = 1_000;

    /// <summary>The deepest components nest (an object made of objects made of objects).</summary>
    public int MaxComponentDepth { get; init; } = 16;

    public static ThreeMfLimits Default { get; } = new();
}

/// <summary>A 3MF's bodies as read: each object the build places, its triangles in millimetres, with its name; the unit
/// the file states, in words; and what was left out or noticed, said.</summary>
public sealed record ThreeMfModel(IReadOnlyList<(string Name, Triangles Mesh)> Bodies, string Unit, IReadOnlyList<Notice> Notes);

/// <summary>
/// A 3MF file's meshes (3MF Core Specification 1.3; Kerf 0.9.0 reads none, request 37), on the path an STL takes: each
/// object the build places is a body, named as the file names it, its build item's and its components' transforms applied,
/// in the unit the file states, converted to millimetres. What isn't geometry Swarf reads (colours and materials, slicer
/// settings, thumbnails, beam lattices, slices) is left out and said; encrypted content, and an extension the file requires
/// that Swarf doesn't know, are refused, never half read. The production extension's objects kept in other model parts are
/// read, bounded as the root's are.
/// <para>
/// Someone else's data: the zip is never extracted, only its entries read by name; a name or a reference that could leave
/// the package (<c>..</c>, a drive, a backslash, another computer) is refused; the XML is read with its DTD prohibited and no
/// resolver; every index is checked before it is used; and every piece of work is bounded first (<see cref="ThreeMfLimits"/>).
/// </para>
/// </summary>
public static class ThreeMfReader
{
    private const string Core = "http://schemas.microsoft.com/3dmanufacturing/core/2015/02";
    private const string Production = "http://schemas.microsoft.com/3dmanufacturing/production/2015/06";
    private const string Materials = "http://schemas.microsoft.com/3dmanufacturing/material/2015/02";
    private const string BeamLattice = "http://schemas.microsoft.com/3dmanufacturing/beamlattice/2017/02";
    private const string BeamBalls = "http://schemas.microsoft.com/3dmanufacturing/beamlattice/balls/2020/07";
    private const string Slices = "http://schemas.microsoft.com/3dmanufacturing/slice/2015/07";
    private const string SecureContent = "http://schemas.microsoft.com/3dmanufacturing/securecontent/2019/04";
    private const string Relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string ModelRelationship = "http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel";
    private const string ThumbnailRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail";
    private const string KeystoreRelationship = "http://schemas.microsoft.com/3dmanufacturing/2019/04/keystore";
    private const string SignatureRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";

    /// <summary>The units 3MF names, with their size in millimetres and the words a maker reads.</summary>
    private static readonly Dictionary<string, (double Millimetres, string Said)> Units = new(StringComparer.Ordinal)
    {
        ["micron"] = (0.001, "microns"),
        ["millimeter"] = (1, "millimetres"),
        ["centimeter"] = (10, "centimetres"),
        ["inch"] = (25.4, "inches"),
        ["foot"] = (304.8, "feet"),
        ["meter"] = (1000, "metres"),
    };

    /// <summary>A 3MF's bodies, or why it can't be read (<see cref="ImportException"/>, a code and words a maker can act on).</summary>
    public static ThreeMfModel Read(ReadOnlyMemory<byte> bytes, string fileName, CancellationToken cancellationToken = default, ThreeMfLimits? limits = null)
    {
        limits ??= ThreeMfLimits.Default;
        var reading = new Reading(bytes, fileName, limits, cancellationToken);
        return reading.Run();
    }

    /// <summary>Refused: the file's name, and why, in Swarf's words.</summary>
    private static ImportException Refused(string code, string words, string? tryThis = null) => new(code, words, tryThis);

    /// <summary>
    /// How many entries a zip's directory says it holds, read from its end record (and the zip64 one where that says so)
    /// before the directory itself is read, so a zip claiming millions of entries is refused without reading one. Null where
    /// there is no end record: not a zip.
    /// </summary>
    internal static long? EntryCount(ReadOnlySpan<byte> zip)
    {
        // The end record is 22 bytes and a comment of up to 65,535 after it: looked for from the end.
        for (var at = zip.Length - 22; at >= Math.Max(0, zip.Length - 22 - 65_535); at--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(zip[at..]) != 0x06054b50)
            {
                continue;
            }

            long count = BinaryPrimitives.ReadUInt16LittleEndian(zip[(at + 10)..]);
            if (count == 0xFFFF && at >= 20 && BinaryPrimitives.ReadUInt32LittleEndian(zip[(at - 20)..]) == 0x07064b50)
            {
                // Zip64: the locator says where the zip64 end record is, which holds the true count.
                var record = BinaryPrimitives.ReadUInt64LittleEndian(zip[(at - 20 + 8)..]);
                if (record > (ulong)(zip.Length - 56) || BinaryPrimitives.ReadUInt32LittleEndian(zip[(int)record..]) != 0x06064b50)
                {
                    return long.MaxValue; // a zip64 record that isn't where it says: as good as unbounded
                }

                var big = BinaryPrimitives.ReadUInt64LittleEndian(zip[((int)record + 32)..]);
                count = big > long.MaxValue ? long.MaxValue : (long)big;
            }

            return count;
        }

        return null;
    }

    /// <summary>Whether a name within the package stays within it: no <c>..</c> or <c>.</c> part, no backslash, no drive,
    /// no empty part, nothing that names another computer.</summary>
    internal static bool StaysInside(string name)
    {
        if (name.Length == 0 || name.Contains('\\', StringComparison.Ordinal) || name.Contains(':', StringComparison.Ordinal) || name.StartsWith("//", StringComparison.Ordinal) ||
            name.Any(char.IsControl))
        {
            return false;
        }

        var parts = name.TrimStart('/').Split('/');
        return parts.All(p => p.Length > 0 && p != ".." && p != ".");
    }

    // A part's name as the package keeps it: without its leading slash. OPC compares names without case (ASCII).
    private static string Key(string name) => name.TrimStart('/');

    /// <summary>An object: its triangles or its components, its name, its kind; in the part it came from.</summary>
    private sealed class Object
    {
        public required string Part { get; init; }
        public required int Id { get; init; }
        public string? Name { get; set; }
        public string Type { get; set; } = "model";
        public List<double> Points { get; } = [];
        public List<int> Corners { get; } = [];
        public List<(string Part, int Id, double[] Transform)> Components { get; } = [];
        public bool HasMesh { get; set; }
        public bool HasSlices { get; set; }
        public long Expanded { get; set; } = -1;
    }

    private sealed class Reading(ReadOnlyMemory<byte> bytes, string name, ThreeMfLimits limits, CancellationToken token)
    {
        // Kept as fields, so the counting stream reads them too.
        private readonly string _fileName = name;
        private readonly CancellationToken _token = token;

        public string FileName => _fileName;

        public CancellationToken Token => _token;
        private readonly Dictionary<(string Part, int Id), Object> _objects = [];
        private readonly HashSet<string> _partsRead = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<(string Part, int Id, double[] Transform)> _build = [];
        private readonly SortedDictionary<string, int> _leftOut = new(StringComparer.Ordinal);
        private Dictionary<string, ZipArchiveEntry> _entries = [];
        private long _total;
        private long _vertices;
        private long _triangles;
        private int _components;
        private string? _unit;
        private readonly List<Notice> _notes = [];

        private void LeftOut(string what, int count = 1) => _leftOut[what] = _leftOut.GetValueOrDefault(what) + count;

        public ThreeMfModel Run()
        {
            // Before the zip's directory is read: how many entries it says it holds.
            switch (EntryCount(bytes.Span))
            {
                case null:
                    throw Refused("swarf.import-3mf-unreadable", $"{_fileName} isn't a 3MF file Swarf can read: it isn't a zip archive, as every 3MF is.",
                        "Check it is a 3MF file, saved again from the program that made it.");
                case var n when n > limits.MaxEntries:
                    throw Refused("swarf.import-too-large", Invariant($"{_fileName} holds {n:N0} files in its archive, more than the {limits.MaxEntries:N0} Swarf reads in a 3MF."));
            }

            ZipArchive zip;
            try
            {
                zip = new ZipArchive(new MemoryStream(bytes.ToArray(), writable: false), ZipArchiveMode.Read);
            }
            catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or NotSupportedException)
            {
                throw Refused("swarf.import-3mf-unreadable", $"{_fileName} isn't a 3MF file Swarf can read: its archive is damaged or of a kind Swarf can't open.",
                    "Save it again from the program that made it.");
            }

            using (zip)
            {
                if (zip.Entries.Count > limits.MaxEntries)
                {
                    throw Refused("swarf.import-too-large", Invariant($"{_fileName} holds {zip.Entries.Count:N0} files in its archive, more than the {limits.MaxEntries:N0} Swarf reads in a 3MF."));
                }

                // Every name is judged before any is read: one that could leave the package refuses the file, and two that are
                // one name (OPC compares names without case) can't be told apart, so neither is taken.
                _entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in zip.Entries)
                {
                    if (!StaysInside(entry.FullName.TrimEnd('/')))
                    {
                        throw Refused("swarf.import-3mf-unsafe-path", $"{_fileName} holds a file named so that it would lie outside the archive, which a 3MF never does, so it isn't read.",
                            "Save it again from the program that made it.");
                    }

                    if (!entry.FullName.EndsWith('/') && !_entries.TryAdd(Key(entry.FullName), entry))
                    {
                        throw Refused("swarf.import-3mf-unreadable", $"{_fileName} holds two files of the same name, so which is meant can't be told.");
                    }
                }

                var root = RootPart();
                ReadPart(root, isRoot: true);
                return Built(root);
            }
        }

        // The model part the package's relationships name, else the usual one; what else they name is said.
        private string RootPart()
        {
            string? root = null;
            if (_entries.TryGetValue("_rels/.rels", out var rels))
            {
                using var reader = Xml(rels);
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "Relationship" || reader.NamespaceURI != Relationships)
                    {
                        continue;
                    }

                    var type = reader.GetAttribute("Type");
                    var target = reader.GetAttribute("Target") ?? "";
                    switch (type)
                    {
                        case ModelRelationship when root is null:
                            root = Inside(target);
                            break;
                        case KeystoreRelationship:
                            throw Refused("swarf.import-3mf-encrypted", $"{_fileName} holds encrypted content (3MF's secure content), which Swarf can't read.",
                                "Export it again from the program that made it without encryption.");
                        case SignatureRelationship:
                            _notes.Add(new Notice("swarf.import-3mf-signature-unchecked", $"{_fileName} is signed; Swarf doesn't check the signature, so it can't say who made the file or that it is unchanged."));
                            break;
                        case ThumbnailRelationship:
                            break; // its file is said with the other files not read
                    }
                }
            }

            root ??= "3D/3dmodel.model";
            if (!_entries.ContainsKey(root))
            {
                throw Refused("swarf.import-3mf-unreadable", $"{_fileName} holds no 3D model where its package says it is.", "Check it is a 3MF file, saved again from the program that made it.");
            }

            return root;
        }

        // A name the package refers to, as a key of its entries; refused where it would leave the package.
        private string Inside(string target)
        {
            var unescaped = Uri.UnescapeDataString(target);
            if (!StaysInside(target) || !StaysInside(unescaped))
            {
                throw Refused("swarf.import-3mf-unsafe-path", $"{_fileName} refers to a file outside its archive, which Swarf never reads.",
                    "Save it again from the program that made it, with everything in the one file.");
            }

            return Key(unescaped);
        }

        // An entry's XML, its bytes counted as they are decompressed (the zip's claimed size is never trusted).
        private XmlReader Xml(ZipArchiveEntry entry)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersFromEntities = 0,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
                IgnoreWhitespace = true,
                CloseInput = true,
            };
            Stream opened;
            try
            {
                opened = entry.Open();
            }
            catch (Exception e) when (e is InvalidDataException or IOException or NotSupportedException)
            {
                throw Refused("swarf.import-3mf-unreadable", $"{_fileName} has a part Swarf can't decompress ({entry.FullName}).", "Save it again from the program that made it.");
            }

            return XmlReader.Create(new Counted(opened, this, entry.FullName), settings);
        }

        // Each byte decompressed counts against the entry's bound and the file's.
        private void Count(long read, long entryTotal, string entry)
        {
            _total += read;
            if (entryTotal > limits.MaxEntryBytes || _total > limits.MaxTotalBytes)
            {
                throw Refused("swarf.import-too-large",
                    Invariant($"{_fileName} decompresses to more than {FileValue.Bytes(entryTotal > limits.MaxEntryBytes ? limits.MaxEntryBytes : limits.MaxTotalBytes)}{(entryTotal > limits.MaxEntryBytes ? $" in {entry}" : "")}, more than Swarf reads in a 3MF."),
                    "It may be a file made to fill memory (a zip bomb); if it is a real part, export it with fewer triangles.");
            }
        }

        private void ReadPart(string part, bool isRoot)
        {
            if (!_partsRead.Add(part))
            {
                return;
            }

            if (_partsRead.Count > limits.MaxParts)
            {
                throw Refused("swarf.import-too-large", Invariant($"{_fileName} keeps its meshes in more than {limits.MaxParts:N0} model parts, more than Swarf reads."));
            }

            if (!_entries.TryGetValue(part, out var entry))
            {
                throw Refused("swarf.import-3mf-unreadable", $"{_fileName} refers to a model part it doesn't hold ({part}).", "Save it again from the program that made it.");
            }

            try
            {
                using var reader = Xml(entry);
                ReadModel(reader, part, isRoot);
            }
            catch (XmlException)
            {
                throw Refused("swarf.import-3mf-unreadable", $"{_fileName} isn't a 3MF file Swarf can read: its model ({part}) isn't well-formed XML, or uses a DTD, which a 3MF never does.",
                    "Save it again from the program that made it.");
            }
        }

        private void ReadModel(XmlReader r, string part, bool isRoot)
        {
            Object? current = null;
            var inBuild = false;
            var inComponents = false;
            var inTriangles = false;
            var inVertices = false;
            var colours = 0;
            while (r.Read())
            {
                if (r.NodeType != XmlNodeType.Element)
                {
                    if (r.NodeType == XmlNodeType.EndElement && r.NamespaceURI == Core)
                    {
                        switch (r.LocalName)
                        {
                            case "object":
                                if (current is not null)
                                {
                                    Close(current);
                                }

                                current = null;
                                break;
                            case "build":
                                inBuild = false;
                                break;
                            case "components":
                                inComponents = false;
                                break;
                            case "triangles":
                                inTriangles = false;
                                break;
                            case "vertices":
                                inVertices = false;
                                break;
                        }
                    }

                    continue;
                }

                if (r.Depth > limits.MaxDepth)
                {
                    throw Refused("swarf.import-too-large", Invariant($"{_fileName}'s model nests more than {limits.MaxDepth} deep, far deeper than a 3MF's does."));
                }

                var ns = r.NamespaceURI;
                var name = r.LocalName;
                if (r.Depth == 0)
                {
                    if (ns != Core || name != "model")
                    {
                        throw Refused("swarf.import-3mf-unreadable", $"{_fileName} isn't a 3MF file Swarf can read: its model part holds no 3MF model.");
                    }

                    Model(r, part, isRoot);
                    continue;
                }

                if (ns == Core)
                {
                    switch (name)
                    {
                        case "object":
                            current = Opened(r, part);
                            if (r.IsEmptyElement)
                            {
                                current = null; // an object of nothing: no end element follows
                            }

                            break;
                        case "mesh" when current is not null:
                            current.HasMesh = true;
                            break;
                        case "vertices" when current is not null:
                            inVertices = !r.IsEmptyElement;
                            break;
                        case "vertex" when current is not null && inVertices:
                            if (++_vertices > limits.MaxVertices)
                            {
                                throw Refused("swarf.import-too-large", Invariant($"{_fileName} holds more than {limits.MaxVertices:N0} vertices, more than Swarf imports."));
                            }

                            current.Points.Add(Number(r, "x"));
                            current.Points.Add(Number(r, "y"));
                            current.Points.Add(Number(r, "z"));
                            break;
                        case "triangles" when current is not null:
                            inTriangles = !r.IsEmptyElement;
                            break;
                        case "triangle" when current is not null && inTriangles:
                            if (++_triangles > limits.MaxTriangles)
                            {
                                throw Refused("swarf.import-too-large", Invariant($"{_fileName} holds more than {limits.MaxTriangles:N0} triangles, more than Swarf imports."));
                            }

                            if ((_triangles & 0xFFFF) == 0)
                            {
                                _token.ThrowIfCancellationRequested();
                            }

                            current.Corners.Add(Index(r, "v1"));
                            current.Corners.Add(Index(r, "v2"));
                            current.Corners.Add(Index(r, "v3"));
                            if (r.GetAttribute("pid") is not null || r.GetAttribute("p1") is not null)
                            {
                                colours++;
                            }

                            break;
                        case "components" when current is not null:
                            inComponents = !r.IsEmptyElement;
                            break;
                        case "component" when current is not null && inComponents:
                            if (++_components > limits.MaxObjects)
                            {
                                throw Refused("swarf.import-too-large", Invariant($"{_fileName} holds more than {limits.MaxObjects:N0} components, more than Swarf reads."));
                            }

                            current.Components.Add((Referred(r, part), Id(r, "objectid"), Transform(r)));
                            break;
                        case "build" when isRoot:
                            inBuild = !r.IsEmptyElement;
                            break;
                        case "build":
                            // A part other than the root holds no build of its own that counts: said, never followed.
                            LeftOut("a build in a model part other than the main one");
                            break;
                        case "item" when inBuild:
                            if (_build.Count >= limits.MaxObjects)
                            {
                                throw Refused("swarf.import-too-large", Invariant($"{_fileName}'s build places more than {limits.MaxObjects:N0} items, more than Swarf reads."));
                            }

                            _build.Add((Referred(r, part), Id(r, "objectid"), Transform(r)));
                            break;
                        case "basematerials":
                            LeftOut("materials");
                            break;
                    }
                }
                else if (ns == Materials)
                {
                    if (name is "colorgroup" or "texture2d" or "texture2dgroup" or "compositematerials" or "multiproperties")
                    {
                        LeftOut(name == "colorgroup" ? "colours" : name is "texture2d" or "texture2dgroup" ? "textures" : "materials");
                    }
                }
                else if (ns == BeamLattice || ns == BeamBalls)
                {
                    if (name == "beamlattice")
                    {
                        LeftOut("beam lattices (their beams; the mesh's triangles come in)");
                    }
                }
                else if (ns == Slices)
                {
                    if (name == "slicestack")
                    {
                        LeftOut("slice stacks");
                    }
                }
            }

            if (colours > 0)
            {
                LeftOut("colours given to triangles");
            }
        }

        // The model element: its unit, and the extensions it requires, each known or refused.
        private void Model(XmlReader r, string part, bool isRoot)
        {
            var unit = r.GetAttribute("unit");
            if (unit is not null && !Units.ContainsKey(unit))
            {
                throw Refused("swarf.import-3mf-unit-unknown", $"{_fileName} gives its unit as \"{Shown(unit)}\", which isn't one of 3MF's units, so its size can't be known.",
                    "Export it again from the program that made it.");
            }

            if (isRoot)
            {
                _unit = unit;
            }
            else if ((unit ?? "millimeter") != (_unit ?? "millimeter"))
            {
                throw Refused("swarf.import-3mf-unreadable", $"{_fileName} keeps meshes in parts of different units ({part} is in {Units[unit ?? "millimeter"].Said}), which Swarf doesn't read as one model.");
            }

            foreach (var prefix in (r.GetAttribute("requiredextensions") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var required = r.LookupNamespace(prefix);
                switch (required)
                {
                    case Production or Materials or BeamLattice or BeamBalls or Slices:
                        break; // read, or left out and said where it holds anything
                    case SecureContent:
                        throw Refused("swarf.import-3mf-encrypted", $"{_fileName} holds encrypted content (3MF's secure content), which Swarf can't read.",
                            "Export it again from the program that made it without encryption.");
                    default:
                        throw Refused("swarf.import-3mf-extension", $"{_fileName} requires a 3MF extension Swarf doesn't know ({Shown(required ?? prefix)}), so it can't be read as its maker meant.",
                            "Export it again as plain 3MF (its core alone), or as STL.");
                }
            }
        }

        private Object Opened(XmlReader r, string part)
        {
            if (_objects.Count >= limits.MaxObjects)
            {
                throw Refused("swarf.import-too-large", Invariant($"{_fileName} holds more than {limits.MaxObjects:N0} meshes, more than Swarf reads."));
            }

            var o = new Object { Part = part, Id = Id(r, "id"), Name = r.GetAttribute("name"), Type = r.GetAttribute("type") ?? "model" };
            if (r.GetAttribute("pid") is not null)
            {
                LeftOut("colours given to meshes");
            }

            if (r.GetAttribute("slicestackid", Slices) is not null)
            {
                o.HasSlices = true;
            }

            if (!_objects.TryAdd((part, o.Id), o))
            {
                throw Refused("swarf.import-3mf-unreadable", Invariant($"{_fileName} has two meshes numbered {o.Id}, so which is meant can't be told."));
            }

            return o;
        }

        // An object finished: its indices checked against its vertices before anything uses them.
        private void Close(Object o)
        {
            var count = o.Points.Count / 3;
            foreach (var i in o.Corners)
            {
                if (i < 0 || i >= count)
                {
                    throw Refused("swarf.import-3mf-unreadable", Invariant($"{_fileName}'s mesh numbered {o.Id} has a triangle naming vertex {i}, and it has {count:N0}."),
                        "Save it again from the program that made it.");
                }
            }

            if (o.HasMesh && o.Components.Count > 0)
            {
                throw Refused("swarf.import-3mf-unreadable", Invariant($"{_fileName}'s mesh numbered {o.Id} is both triangles and made of components, which no mesh of a 3MF is."));
            }
        }

        // The part an item or a component refers to: its own, or another by the production extension's path.
        private string Referred(XmlReader r, string part) =>
            r.GetAttribute("path", Production) is { Length: > 0 } path ? Inside(path) : part;

        private int Id(XmlReader r, string attribute) =>
            int.TryParse(r.GetAttribute(attribute), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id >= 0
                ? id
                : throw Refused("swarf.import-3mf-unreadable", $"{_fileName} has a mesh, an item or a component without a sound {attribute}.", "Save it again from the program that made it.");

        private int Index(XmlReader r, string attribute) =>
            int.TryParse(r.GetAttribute(attribute), NumberStyles.None, CultureInfo.InvariantCulture, out var i)
                ? i
                : throw Refused("swarf.import-3mf-unreadable", $"{_fileName} has a triangle whose {attribute} isn't a vertex's number.", "Save it again from the program that made it.");

        private double Number(XmlReader r, string attribute) =>
            double.TryParse(r.GetAttribute(attribute), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.IsFinite(x)
                ? x
                : throw Refused("swarf.import-3mf-not-finite", $"{_fileName} has a vertex whose {attribute} isn't a finite number, so it can't be imported.", "Export it again from the program that made it.");

        // A transform as 3MF writes it: twelve numbers, the rows of a 4 × 3 matrix by which a point (x, y, z, 1) is multiplied.
        private double[] Transform(XmlReader r)
        {
            if (r.GetAttribute("transform") is not { } text)
            {
                return Identity;
            }

            var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length != 12)
            {
                throw Refused("swarf.import-3mf-unreadable", $"{_fileName} has a transform that isn't twelve numbers.", "Save it again from the program that made it.");
            }

            var m = new double[12];
            for (var i = 0; i < 12; i++)
            {
                if (!double.TryParse(words[i], NumberStyles.Float, CultureInfo.InvariantCulture, out m[i]) || !double.IsFinite(m[i]))
                {
                    throw Refused("swarf.import-3mf-not-finite", $"{_fileName} has a transform with a number that isn't finite.", "Save it again from the program that made it.");
                }
            }

            return m;
        }

        private static readonly double[] Identity = [1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0];

        // a then b: a point is multiplied by a, then by b (3MF's row vectors).
        private static double[] Then(double[] a, double[] b)
        {
            var m = new double[12];
            for (var row = 0; row < 4; row++)
            {
                for (var col = 0; col < 3; col++)
                {
                    var sum = row == 3 ? b[9 + col] : 0;
                    for (var k = 0; k < 3; k++)
                    {
                        sum += a[(3 * row) + k] * b[(3 * k) + col];
                    }

                    m[(3 * row) + col] = sum;
                }
            }

            return m;
        }

        private static double Determinant(double[] m) =>
            (m[0] * ((m[4] * m[8]) - (m[5] * m[7]))) - (m[1] * ((m[3] * m[8]) - (m[5] * m[6]))) + (m[2] * ((m[3] * m[7]) - (m[4] * m[6])));

        private ThreeMfModel Built(string root)
        {
            // Every object a build item or a component names, read first from the parts that hold them (bounded as the
            // root is).
            var pending = new Queue<string>(_build.Select(b => b.Part).Concat(_objects.Values.SelectMany(o => o.Components).Select(c => c.Part)).Distinct(StringComparer.OrdinalIgnoreCase));
            while (pending.TryDequeue(out var part))
            {
                if (!_partsRead.Contains(part))
                {
                    ReadPart(part, isRoot: false);
                    foreach (var more in _objects.Values.SelectMany(o => o.Components).Select(c => c.Part).Where(p => !_partsRead.Contains(p)))
                    {
                        pending.Enqueue(more);
                    }
                }
            }

            if (_build.Count == 0)
            {
                throw Refused("swarf.import-3mf-empty", $"{_fileName}'s build places nothing, so there is nothing to import.", "Check the file in the program that made it: its parts must be on the build plate.");
            }

            // How many triangles the build places, every component expanded, worked out before any is placed: an object
            // placed many times inside one placed many times is refused here, having placed nothing.
            long placed = 0;
            foreach (var (part, id, _) in _build)
            {
                placed = Saturated(placed + Expanded(Find(part, id), 0));
            }

            if (placed > limits.MaxTriangles)
            {
                throw Refused("swarf.import-too-large", Invariant($"{_fileName}'s build places more than {limits.MaxTriangles:N0} triangles once its components are placed, more than Swarf imports."));
            }

            var scale = Units[_unit ?? "millimeter"].Millimetres;
            var used = new HashSet<(string, int)>();
            var bodies = new List<(string Name, Triangles Mesh)>();
            var stem = Path.GetFileNameWithoutExtension(_fileName);
            var number = 0;
            foreach (var (part, id, transform) in _build)
            {
                number++;
                var o = Find(part, id);
                var points = new List<double>();
                var corners = new List<int>();
                Emit(o, transform, points, corners, used, 0);
                if (!Printed(o.Type))
                {
                    LeftOut($"{o.Type} meshes");
                    continue;
                }

                if (corners.Count == 0)
                {
                    LeftOut(o.HasSlices ? "meshes given only as slices" : "meshes with no triangles");
                    continue;
                }

                var mm = new double[points.Count];
                for (var i = 0; i < mm.Length; i++)
                {
                    mm[i] = points[i] * scale;
                    if (!double.IsFinite(mm[i]) || Math.Abs(mm[i]) >= 1e6)
                    {
                        throw Refused("swarf.import-3mf-not-finite", $"{_fileName} places a vertex more than a kilometre away, or one that isn't a number, so it can't be shown or measured.");
                    }
                }

                var name = string.IsNullOrWhiteSpace(o.Name) ? _build.Count == 1 ? stem : Invariant($"{stem} {number}") : o.Name.Trim();
                bodies.Add((name, new Triangles(mm, [.. corners])));
            }

            var unreferenced = _objects.Values.Count(o => !used.Contains((o.Part, o.Id)));
            if (unreferenced > 0)
            {
                LeftOut("meshes the build doesn't place", unreferenced);
            }

            if (bodies.Count == 0)
            {
                throw Refused("swarf.import-3mf-empty", $"{_fileName}'s build places no mesh of triangles that Swarf imports.",
                    "Check the file in the program that made it: a support or a surface alone isn't imported.");
            }

            // Names said once each: a second body of one name is numbered, so each is told apart in a list.
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < bodies.Count; i++)
            {
                var n = seen[bodies[i].Name] = seen.GetValueOrDefault(bodies[i].Name) + 1;
                if (n > 1)
                {
                    bodies[i] = (Invariant($"{bodies[i].Name} ({n})"), bodies[i].Mesh);
                }
            }

            OtherFiles();
            if (_leftOut.Count > 0)
            {
                _notes.Add(new Notice("swarf.import-3mf-left-out",
                    $"{_fileName}: left out, as Swarf reads a 3MF's triangles alone: {string.Join("; ", _leftOut.Select(kv => kv.Value == 1 ? kv.Key : Invariant($"{kv.Key} ({kv.Value:N0})")))}."));
            }

            return new ThreeMfModel(bodies, Units[_unit ?? "millimeter"].Said, _notes);
        }

        // The package's files that hold no model Swarf read, said by what they are.
        private void OtherFiles()
        {
            foreach (var name in _entries.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                if (_partsRead.Contains(name) || name.Equals("[Content_Types].xml", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var lower = name.ToLowerInvariant();
                LeftOut(lower.EndsWith(".png", StringComparison.Ordinal) || lower.EndsWith(".jpg", StringComparison.Ordinal) || lower.EndsWith(".jpeg", StringComparison.Ordinal)
                        ? lower.Contains("thumbnail", StringComparison.Ordinal) || lower.StartsWith("metadata/", StringComparison.Ordinal) ? "thumbnails" : "pictures"
                    : lower.EndsWith(".config", StringComparison.Ordinal) || lower.StartsWith("metadata/", StringComparison.Ordinal) || lower.StartsWith("cura/", StringComparison.Ordinal)
                        ? "slicer settings"
                    : lower.EndsWith(".model", StringComparison.Ordinal) ? "model parts nothing in the build refers to"
                    : "other files");
            }
        }

        private static bool Printed(string type) => type is "model" or "solidsupport";

        private Object Find(string part, int id) =>
            _objects.TryGetValue((part, id), out var o)
                ? o
                : throw Refused("swarf.import-3mf-unreadable", Invariant($"{_fileName} places a mesh numbered {id}, which it doesn't hold."), "Save it again from the program that made it.");

        private static long Saturated(long x) => x < 0 ? long.MaxValue : x;

        // An object's triangles with every component expanded, counted once an object and bounded in depth.
        private long Expanded(Object o, int depth)
        {
            if (depth > limits.MaxComponentDepth)
            {
                throw Refused("swarf.import-too-large", Invariant($"{_fileName}'s components nest more than {limits.MaxComponentDepth} deep (or refer to themselves), more than Swarf reads."));
            }

            if (o.Expanded >= 0)
            {
                return o.Expanded;
            }

            long n = o.Corners.Count / 3;
            foreach (var (part, id, _) in o.Components)
            {
                n = Saturated(n + Expanded(Find(part, id), depth + 1));
            }

            o.Expanded = n;
            return n;
        }

        private void Emit(Object o, double[] transform, List<double> points, List<int> corners, HashSet<(string, int)> used, int depth)
        {
            _token.ThrowIfCancellationRequested();
            used.Add((o.Part, o.Id));
            if (Math.Abs(Determinant(transform)) < 1e-12)
            {
                throw Refused("swarf.import-3mf-unreadable", $"{_fileName} places a mesh with a transform that flattens it, so it has no shape to import.");
            }

            var first = points.Count / 3;
            var p = o.Points;
            for (var i = 0; i < p.Count; i += 3)
            {
                var (x, y, z) = (p[i], p[i + 1], p[i + 2]);
                points.Add((x * transform[0]) + (y * transform[3]) + (z * transform[6]) + transform[9]);
                points.Add((x * transform[1]) + (y * transform[4]) + (z * transform[7]) + transform[10]);
                points.Add((x * transform[2]) + (y * transform[5]) + (z * transform[8]) + transform[11]);
            }

            // A transform that mirrors turns every triangle inside out: wound the other way, so the mesh still faces out.
            var mirrored = Determinant(transform) < 0;
            for (var i = 0; i < o.Corners.Count; i += 3)
            {
                corners.Add(first + o.Corners[i]);
                corners.Add(first + o.Corners[mirrored ? i + 2 : i + 1]);
                corners.Add(first + o.Corners[mirrored ? i + 1 : i + 2]);
            }

            foreach (var (part, id, local) in o.Components)
            {
                var c = Find(part, id);
                if (!Printed(c.Type))
                {
                    used.Add((c.Part, c.Id));
                    LeftOut($"{c.Type} components");
                    continue;
                }

                Emit(c, Then(local, transform), points, corners, used, depth + 1);
            }
        }

        private static string Shown(string text) => text.Length > 60 ? text[..60] + "…" : text;

        /// <summary>A decompressing stream whose bytes are counted as they are read, against the reading's bounds.</summary>
        private sealed class Counted(Stream inner, Reading reading, string entry) : Stream
        {
            private long _read;

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => _read; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override int Read(byte[] buffer, int offset, int count)
            {
                reading.Token.ThrowIfCancellationRequested();
                int n;
                try
                {
                    n = inner.Read(buffer, offset, count);
                }
                catch (InvalidDataException)
                {
                    throw Refused("swarf.import-3mf-unreadable", $"{reading.FileName} has a part Swarf can't decompress ({entry}).", "Save it again from the program that made it.");
                }

                _read += n;
                reading.Count(n, _read, entry);
                return n;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    inner.Dispose();
                }

                base.Dispose(disposing);
            }
        }
    }
}
