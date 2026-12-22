using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Xml;
using Kerf.Swarf.Core.Values;
using static System.FormattableString;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// The bounds a 3MF is read within (C28: every piece of work bounded before it is done), each with its reason.
/// <para>
/// <b>The budget:</b> whatever a file holds, an accepted one makes Swarf hold no more than about 1 GB while it is read and
/// shown, the cost of the triangle cap itself: 4 million placed triangles and 4 million placed vertices (their doubles and
/// indices about 150 MB, kept twice, as read and as placed), the STL Kerf is given to draw them (200 MB, for a moment) and
/// Kerf's face of them. Everything that could grow past that is counted before the work that would cost it: the zip's
/// entries from its own end record; each model part's and all parts' bytes as they decompress (never the sizes the zip
/// claims, so a zip bomb stops at the bound); the longest run of characters between XML's delimiters (an attribute, a text,
/// a run of spaces), so no single string can be large; the nesting; the vertices and triangles read; and the triangles and
/// the vertices the build places once every component is expanded, counted through the component tree before any is
/// placed, so a small file of one object placed many times inside one placed many times is refused having placed
/// nothing. An object's vertices are copied for a placing only where its triangles use them.
/// </para>
/// The defaults are past any part a maker prints; the tests give smaller ones, so each bound is shown working without the
/// test doing the unbounded work.
/// </summary>
public sealed record ThreeMfLimits
{
    /// <summary>The most entries in the zip: a slicer's project holds tens (Bambu Studio's a part each, in the tens).</summary>
    public int MaxEntries { get; init; } = 1_000;

    /// <summary>The most bytes one model part may decompress to: 512 MB, the XML of about 4 million triangles and their
    /// vertices.</summary>
    public long MaxPartBytes { get; init; } = 512L * 1024 * 1024;

    /// <summary>The most bytes the package's relationships may decompress to: a few lines in any real file.</summary>
    public long MaxRelationshipBytes { get; init; } = 1024 * 1024;

    /// <summary>The most bytes every part read may decompress to together.</summary>
    public long MaxTotalBytes { get; init; } = 1024L * 1024 * 1024;

    /// <summary>The longest run of characters inside a tag (a name, an attribute's value): a vertex's coordinate is tens
    /// of characters, an object's name hundreds. Text between tags, a comment or CDATA is read past, never held.</summary>
    public int MaxRun { get; init; } = 64 * 1024;

    /// <summary>The deepest the XML nests: a 3MF's model is six deep.</summary>
    public int MaxDepth { get; init; } = 32;

    /// <summary>The most vertices read, and the most the build places with every component expanded.</summary>
    public long MaxVertices { get; init; } = 4_000_000;

    /// <summary>The most triangles read, and the most the build places with every component expanded: four million, past
    /// the finest print a maker slices (a 0.01 mm export of a busy part is a few hundred thousand).</summary>
    public long MaxTriangles { get; init; } = 4_000_000;

    /// <summary>The most objects, and the most components in all.</summary>
    public int MaxObjects { get; init; } = 100_000;

    /// <summary>The most items the build places: a slicer's plate holds tens, a plate of small parts hundreds.</summary>
    public int MaxItems { get; init; } = 10_000;

    /// <summary>The most model parts read (the production extension keeps objects in parts of their own).</summary>
    public int MaxParts { get; init; } = 1_000;

    /// <summary>The deepest components nest: slicers write one or two levels, an assembly a few more.</summary>
    public int MaxComponentDepth { get; init; } = 8;

    public static ThreeMfLimits Default { get; } = new();
}

/// <summary>A 3MF's or a glTF's bodies as read: each object the build or the scene places, its triangles in millimetres,
/// with its name; the unit the file's numbers are in, in words; and what was left out or noticed, said.</summary>
public sealed record MeshFileModel(IReadOnlyList<(string Name, Triangles Mesh)> Bodies, string Unit, IReadOnlyList<Notice> Notes);

/// <summary>
/// A 3MF file's meshes (3MF Core Specification 1.3; Kerf 0.9.0 reads none, request 37), on the path an STL takes: each
/// object the build places is a body, named as the file names it, its build item's and its components' transforms applied,
/// in the unit the file states, converted to millimetres. What isn't geometry Swarf reads (colours and materials, slicer
/// settings, thumbnails, beam lattices, slices, data given to triangles) is left out and said; encrypted content, and an
/// extension the file requires that Swarf doesn't know, are refused, never half read. The production extension's objects
/// kept in other model parts are read, bounded as the root's are.
/// <para>
/// Someone else's data: the zip is never extracted, only its entries read by name; a name or a reference that could leave
/// the package (<c>..</c>, a drive, a backslash, another computer) is refused; the XML is read with its DTD prohibited and no
/// resolver; every index is checked before it is used; every piece of work is bounded first (<see cref="ThreeMfLimits"/>);
/// and the whole reader is behind one boundary, so anything a damaged file makes .NET throw is a refusal in Swarf's words
/// with where it was, never an exception's own text.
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

    /// <summary>The code of a file .NET couldn't read as it should be: damaged, said with where.</summary>
    public const string Damaged = "swarf.import-3mf-damaged";

    /// <summary>
    /// A 3MF's bodies, or why it can't be read (<see cref="ImportException"/>, a code and words a maker can act on). The one
    /// boundary: anything else the reading throws (a damaged zip's directory, a part that ends early) is said as the file
    /// being damaged, with where; a cancellation is passed on.
    /// </summary>
    public static MeshFileModel Read(ReadOnlyMemory<byte> bytes, string fileName, CancellationToken cancellationToken = default, ThreeMfLimits? limits = null)
    {
        var reading = new Reading(bytes, fileName, limits ?? ThreeMfLimits.Default, cancellationToken);
        try
        {
            return reading.Run();
        }
        catch (Exception e) when (e is not (ImportException or OperationCanceledException))
        {
            throw Refused(Damaged, $"{fileName} is damaged ({reading.Where}), so Swarf can't read it.",
                "Save or download it again from the program or the site it came from.");
        }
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
                if (zip.Length < 56 || record > (ulong)(zip.Length - 56) || BinaryPrimitives.ReadUInt32LittleEndian(zip[(int)record..]) != 0x06064b50)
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
        public bool Closed { get; set; }

        // Each vertex's place among those its triangles use (−1: unused), and how many it uses: made once, when first
        // needed, so a placing copies only what is drawn.
        public int[]? Used { get; set; }
        public int UsedCount { get; set; }

        // With every component expanded: how many triangles and vertices one placing of it makes (−1: not yet counted).
        public long Triangles { get; set; } = -1;
        public long Vertices { get; set; } = -1;

        // How many levels of components lie below it, once counted.
        public int Height { get; set; }
    }

    private sealed class Reading(ReadOnlyMemory<byte> bytes, string name, ThreeMfLimits limits, CancellationToken token)
    {
        // Kept as fields, so the counting stream reads them too.
        private readonly string _fileName = name;
        private readonly CancellationToken _token = token;

        public string FileName => _fileName;

        public CancellationToken Token => _token;

        public int MaxRun => limits.MaxRun;

        /// <summary>Where the reading is, as a maker reads it, for a refusal of a damaged file.</summary>
        public string Where { get; private set; } = "its zip's directory";

        private readonly Dictionary<(string Part, int Id), Object> _objects = [];
        private readonly HashSet<string> _partsRead = new(StringComparer.Ordinal);
        private readonly List<(string Part, int Id, double[] Transform)> _build = [];
        private readonly SortedDictionary<string, int> _leftOut = new(StringComparer.Ordinal);
        private readonly SortedSet<string> _triangleData = new(StringComparer.Ordinal);
        private Dictionary<string, ZipArchiveEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
        private long _total;
        private long _vertices;
        private long _triangles;
        private int _components;
        private string? _unit;
        private readonly List<Notice> _notes = [];

        private void LeftOut(string what, int count = 1) => _leftOut[what] = _leftOut.GetValueOrDefault(what) + count;

        public MeshFileModel Run()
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

            using var zip = new ZipArchive(new MemoryStream(bytes.ToArray(), writable: false), ZipArchiveMode.Read);
            if (zip.Entries.Count > limits.MaxEntries)
            {
                throw Refused("swarf.import-too-large", Invariant($"{_fileName} holds {zip.Entries.Count:N0} files in its archive, more than the {limits.MaxEntries:N0} Swarf reads in a 3MF."));
            }

            // Every name is judged before any is read: one that could leave the package refuses the file, and two that are
            // one name (OPC compares names without case) can't be told apart, so neither is taken.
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
            return Built();
        }

        /// <summary>
        /// The one spelling of a part's name (OPC compares names without case): the entry's own name, without its leading
        /// slash, where the package holds it, else the name as given. Every part named anywhere (a relationship, a build item,
        /// a component's path) goes through it, so one part is never two.
        /// </summary>
        private string Key(string name)
        {
            var trimmed = name.TrimStart('/');
            return _entries.TryGetValue(trimmed, out var entry) ? entry.FullName.TrimStart('/') : trimmed;
        }

        // The model part the package's relationships name, else the usual one; what else they name is said.
        private string RootPart()
        {
            string? root = null;
            if (_entries.TryGetValue("_rels/.rels", out var rels))
            {
                Where = "its package's relationships, _rels/.rels";
                using var reader = Xml(rels, limits.MaxRelationshipBytes);
                try
                {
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
                        }
                    }
                }
                catch (XmlException)
                {
                    throw Refused("swarf.import-3mf-unreadable", $"{_fileName} isn't a 3MF file Swarf can read: its package's relationships (_rels/.rels) aren't well-formed XML, or use a DTD, which a 3MF never does.",
                        "Save it again from the program that made it.");
                }
            }

            root ??= Key("3D/3dmodel.model");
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

        // An entry's XML, its bytes counted as they are decompressed (the zip's claimed size is never trusted) and bounded,
        // and no run of characters between delimiters longer than the bound.
        private XmlReader Xml(ZipArchiveEntry entry, long bound)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersFromEntities = 0,
                MaxCharactersInDocument = bound,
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

            return XmlReader.Create(new Counted(opened, this, entry.FullName, bound), settings);
        }

        // Each byte decompressed counts against the part's bound and the file's.
        private void Count(long read, long partTotal, long bound, string entry)
        {
            _total += read;
            if (partTotal > bound || _total > limits.MaxTotalBytes)
            {
                throw Refused("swarf.import-too-large",
                    Invariant($"{_fileName} decompresses to more than {FileValue.Bytes(partTotal > bound ? bound : limits.MaxTotalBytes)}{(partTotal > bound ? $" in {entry}" : "")}, more than Swarf reads in a 3MF."),
                    "It may be a file made to fill memory (a zip bomb); if it is a real part, export it with fewer triangles.");
            }
        }

        private void Run(int run, string entry)
        {
            if (run > limits.MaxRun)
            {
                throw Refused("swarf.import-too-large",
                    Invariant($"{_fileName} holds, in {entry}, a name or an attribute's value of more than {limits.MaxRun:N0} characters, far longer than any a 3MF holds, so it isn't read."),
                    "It may be a file made to fill memory; save it again from the program that made it.");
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
                throw Refused("swarf.import-3mf-unreadable", $"{_fileName} refers to a model part it doesn't hold ({Shown(part)}).", "Save it again from the program that made it.");
            }

            Where = $"its model part {Shown(part)}";
            try
            {
                using var reader = Xml(entry, limits.MaxPartBytes);
                ReadModel(reader, part, isRoot);
            }
            catch (XmlException)
            {
                throw Refused("swarf.import-3mf-unreadable", $"{_fileName} isn't a 3MF file Swarf can read: its model ({Shown(part)}) isn't well-formed XML, or uses a DTD, which a 3MF never does.",
                    "Save it again from the program that made it.");
            }
        }

        private void ReadModel(XmlReader r, string part, bool isRoot)
        {
            Object? current = null;
            var inBuild = false;
            var inOtherBuild = false;
            var inComponents = false;
            var inTriangles = false;
            var inVertices = false;
            var materials = 0;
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
                                inBuild = inOtherBuild = false;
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
                        throw Refused("swarf.import-3mf-unreadable", $"{_fileName} isn't a 3MF file Swarf can read: its model part ({Shown(part)}) holds no 3MF model.");
                    }

                    Model(r, part, isRoot);
                    continue;
                }

                if (ns == Core)
                {
                    switch (name)
                    {
                        case "object":
                            if (current is not null)
                            {
                                throw Refused("swarf.import-3mf-unreadable", Invariant($"{_fileName} has a mesh inside the mesh numbered {current.Id}, which no 3MF has."),
                                    "Save it again from the program that made it.");
                            }

                            current = Opened(r, part);
                            if (r.IsEmptyElement)
                            {
                                Close(current); // an object of nothing: no end element follows
                                current = null;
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

                            if (r.AttributeCount == 0)
                            {
                                throw Refused("swarf.import-3mf-unreadable", Invariant($"{_fileName}'s mesh numbered {current.Id} has a vertex with no coordinates."),
                                    "Save it again from the program that made it.");
                            }

                            current.Points.Add(Number(r, "x", current.Id));
                            current.Points.Add(Number(r, "y", current.Id));
                            current.Points.Add(Number(r, "z", current.Id));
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
                            if (r.AttributeCount > 3)
                            {
                                materials += TriangleData(r);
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
                            // A part other than the root holds no build of its own that counts (an empty one, as Bambu Studio
                            // writes in each, is nothing): its items are said, never placed.
                            inOtherBuild = !r.IsEmptyElement;
                            break;
                        case "item" when inOtherBuild:
                            LeftOut("items of a build in a model part other than the main one");
                            break;
                        case "item" when inBuild:
                            if (_build.Count >= limits.MaxItems)
                            {
                                throw Refused("swarf.import-too-large", Invariant($"{_fileName}'s build places more than {limits.MaxItems:N0} items, more than Swarf reads."));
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

            if (current is not null)
            {
                Close(current);
            }

            if (materials > 0)
            {
                LeftOut("colours or materials given to triangles", materials);
            }
        }

        // A triangle's attributes past its three corners: 3MF's own colours and materials (pid, p1, p2, p3) counted for the
        // caller; any other kept by its name, to be said once as data given to triangles that Swarf doesn't read.
        private int TriangleData(XmlReader r)
        {
            var materials = 0;
            for (var i = 0; i < r.AttributeCount; i++)
            {
                r.MoveToAttribute(i);
                if (r.NamespaceURI == "http://www.w3.org/2000/xmlns/")
                {
                    continue;
                }

                var local = r.LocalName;
                if (r.NamespaceURI.Length == 0 && local is "v1" or "v2" or "v3")
                {
                    continue;
                }

                if (r.NamespaceURI.Length == 0 && local is "pid" or "p1" or "p2" or "p3")
                {
                    materials = 1;
                }
                else if (_triangleData.Count < 8)
                {
                    _triangleData.Add(Shown(r.Name, 40));
                }
            }

            r.MoveToElement();
            return materials;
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
                throw Refused("swarf.import-3mf-unreadable", $"{_fileName} keeps meshes in parts of different units ({Shown(part)} is in {Units[unit ?? "millimeter"].Said}), which Swarf doesn't read as one model.");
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

            o.Closed = true;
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

        // A coordinate, or what is wrong with it in words: missing, a comma where a point belongs, or not a finite number.
        private double Number(XmlReader r, string attribute, int mesh)
        {
            var text = r.GetAttribute(attribute);
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.IsFinite(x))
            {
                return x;
            }

            throw text switch
            {
                null => Refused("swarf.import-3mf-unreadable", Invariant($"{_fileName}'s mesh numbered {mesh} has a vertex with no {attribute}."), "Save it again from the program that made it."),
                _ when text.Contains(',', StringComparison.Ordinal) =>
                    Refused("swarf.import-3mf-unreadable", Invariant($"{_fileName}'s mesh numbered {mesh} has a vertex whose {attribute} is written with a comma where a decimal point belongs (\"{Shown(text, 20)}\"): a 3MF writes 1.5, never 1,5."),
                        "Export it again from the program that made it; one that writes a comma isn't writing 3MF."),
                _ => Refused("swarf.import-3mf-not-finite", Invariant($"{_fileName}'s mesh numbered {mesh} has a vertex whose {attribute} isn't a finite number (\"{Shown(text, 20)}\"), so it can't be imported."),
                        "Export it again from the program that made it."),
            };
        }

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

        // Whether a transform flattens what it places: its determinant against its own size (the product of its rows'
        // lengths), so a uniform scale of 1e-5 is a scale and a flattening of any size is one.
        private static bool Flattens(double[] m)
        {
            static double Row(double[] m, int r) => Math.Sqrt((m[3 * r] * m[3 * r]) + (m[(3 * r) + 1] * m[(3 * r) + 1]) + (m[(3 * r) + 2] * m[(3 * r) + 2]));
            var size = Row(m, 0) * Row(m, 1) * Row(m, 2);
            return !(size > 0) || Math.Abs(Determinant(m)) <= 1e-9 * size;
        }

        private MeshFileModel Built()
        {
            // Every object a build item or a component names, read first from the parts that hold them (bounded as the
            // root is).
            Where = "its build";
            var pending = new Queue<string>(_build.Select(b => b.Part).Concat(_objects.Values.SelectMany(o => o.Components).Select(c => c.Part)).Distinct(StringComparer.Ordinal));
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

            Where = "its build";
            if (_build.Count == 0)
            {
                throw Refused("swarf.import-3mf-empty", $"{_fileName}'s build places nothing, so there is nothing to import.", "Check the file in the program that made it: its parts must be on the build plate.");
            }

            // How many triangles and vertices the build places, every component expanded, worked out before any is placed:
            // an object placed many times inside one placed many times is refused here, having placed nothing.
            long placedTriangles = 0, placedVertices = 0;
            foreach (var (part, id, _) in _build)
            {
                var o = Find(part, id);
                Expand(o);
                placedTriangles = Saturated(placedTriangles + o.Triangles);
                placedVertices = Saturated(placedVertices + o.Vertices);
            }

            if (placedTriangles > limits.MaxTriangles || placedVertices > limits.MaxVertices)
            {
                throw Refused("swarf.import-too-large",
                    Invariant($"{_fileName}'s build places more than {(placedTriangles > limits.MaxTriangles ? $"{limits.MaxTriangles:N0} triangles" : $"{limits.MaxVertices:N0} vertices")} once its components are placed, more than Swarf imports."),
                    "It may be a file made to fill memory; if it is a real model, export it with fewer copies or fewer triangles.");
            }

            var scale = Units[_unit ?? "millimeter"].Millimetres;
            var used = new HashSet<(string, int)>();
            var bodies = new List<(string Name, Triangles Mesh)>();
            var stem = Path.GetFileNameWithoutExtension(_fileName);
            var number = 0;
            var renamed = new List<(string From, string To)>();
            foreach (var (part, id, transform) in _build)
            {
                number++;
                var o = Find(part, id);
                if (!Printed(o.Type))
                {
                    used.Add((o.Part, o.Id));
                    LeftOut($"{Kind(o.Type)} meshes");
                    continue;
                }

                var points = new double[o.Vertices * 3];
                var corners = new int[o.Triangles * 3];
                var (p, c) = (0, 0);
                Emit(o, transform, points, ref p, corners, ref c, used);
                if (c == 0)
                {
                    LeftOut(o.HasSlices ? "meshes given only as slices" : "meshes with no triangles");
                    continue;
                }

                for (var i = 0; i < p; i++)
                {
                    points[i] *= scale;
                    if (!double.IsFinite(points[i]) || Math.Abs(points[i]) >= 1e6)
                    {
                        throw Refused("swarf.import-3mf-not-finite", $"{_fileName} places a vertex more than a kilometre away, or one that isn't a number, so it can't be shown or measured.");
                    }
                }

                string bodyName;
                if (string.IsNullOrWhiteSpace(o.Name))
                {
                    bodyName = _build.Count == 1 ? stem : Invariant($"{stem} {number}");
                }
                else
                {
                    bodyName = ImportNames.Body(o.Name, out var changed);
                    if (changed)
                    {
                        renamed.Add((o.Name, bodyName));
                    }
                }

                bodies.Add((ImportNames.Body(bodyName, out _), new Triangles(p == points.Length ? points : points[..p], c == corners.Length ? corners : corners[..c])));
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

            if (renamed.Count > 0)
            {
                _notes.Add(ImportNames.Said(_fileName, renamed));
            }

            OtherFiles();
            if (_triangleData.Count > 0)
            {
                LeftOut($"data given to triangles that Swarf doesn't read ({string.Join(", ", _triangleData)}), such as painting");
            }

            if (_leftOut.Count > 0)
            {
                _notes.Add(new Notice("swarf.import-3mf-left-out",
                    $"{_fileName}: left out, as Swarf reads a 3MF's triangles alone: {string.Join("; ", _leftOut.Select(kv => kv.Value == 1 ? kv.Key : Invariant($"{kv.Key} ({kv.Value:N0})")))}."));
            }

            return new MeshFileModel(bodies, Units[_unit ?? "millimeter"].Said, _notes);
        }

        // The package's files that hold no model Swarf read, said by what they are.
        private void OtherFiles()
        {
            foreach (var key in _entries.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                if (_partsRead.Contains(Key(key)) || key.Equals("[Content_Types].xml", StringComparison.OrdinalIgnoreCase) ||
                    key.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var lower = key.ToLowerInvariant();
                LeftOut(lower.EndsWith(".png", StringComparison.Ordinal) || lower.EndsWith(".jpg", StringComparison.Ordinal) || lower.EndsWith(".jpeg", StringComparison.Ordinal)
                        ? lower.Contains("thumbnail", StringComparison.Ordinal) || lower.StartsWith("metadata/", StringComparison.Ordinal) ? "thumbnails" : "pictures"
                    : lower.EndsWith(".config", StringComparison.Ordinal) || lower.StartsWith("metadata/", StringComparison.Ordinal) || lower.StartsWith("cura/", StringComparison.Ordinal)
                        ? "slicer settings"
                    : lower.EndsWith(".model", StringComparison.Ordinal) ? "model parts nothing in the build refers to"
                    : "other files");
            }
        }

        private static bool Printed(string type) => type is "model" or "solidsupport";

        // A kind of object 3MF names, as said; any other, as one of no kind it names (so the file's words aren't repeated).
        private static string Kind(string type) => type is "support" or "surface" or "other" ? type : "unknown-kind";

        private Object Find(string part, int id) =>
            _objects.TryGetValue((part, id), out var o)
                ? o
                : throw Refused("swarf.import-3mf-unreadable", Invariant($"{_fileName} places a mesh numbered {id}, which it doesn't hold."), "Save it again from the program that made it.");

        private static long Saturated(long x) => x < 0 ? long.MaxValue : x;

        // An object's triangles and the vertices they use, with every component expanded, and how many levels of components
        // lie below it (its height), counted once an object, without recursion (an explicit stack: a file's nesting can
        // never reach the machine's own stack). A chain deeper than the bound below any object placed is refused, whatever
        // was counted before, so depth is a property of every placing, never of the order things were counted in; and an
        // object made of itself is met on the stack and refused the same way.
        private void Expand(Object root)
        {
            var stack = new List<(Object Object, int Next)> { (root, 0) };
            var onStack = new HashSet<Object>(ReferenceEqualityComparer.Instance) { root };
            while (stack.Count > 0)
            {
                _token.ThrowIfCancellationRequested();
                var (o, next) = stack[^1];
                if (o.Triangles >= 0)
                {
                    onStack.Remove(o);
                    stack.RemoveAt(stack.Count - 1);
                    continue;
                }

                if (next == 0)
                {
                    if (!o.Closed)
                    {
                        Close(o);
                    }

                    Uses(o);
                }

                if (next < o.Components.Count)
                {
                    stack[^1] = (o, next + 1);
                    var (part, id, _) = o.Components[next];
                    var c = Find(part, id);
                    if (!Printed(c.Type))
                    {
                        continue;
                    }

                    // The levels above this child on the stack, and those already counted below it: past the bound, refused.
                    if (onStack.Contains(c) || stack.Count + Math.Max(0, c.Height) > limits.MaxComponentDepth)
                    {
                        throw Refused("swarf.import-too-large",
                            Invariant($"{_fileName}'s components nest more than {limits.MaxComponentDepth} deep (or refer to themselves), more than Swarf reads."));
                    }

                    if (c.Triangles < 0)
                    {
                        stack.Add((c, 0));
                        onStack.Add(c);
                    }

                    continue;
                }

                // Every component counted: this object's own, and theirs.
                long triangles = o.Corners.Count / 3, vertices = o.UsedCount;
                var height = 0;
                foreach (var (part, id, _) in o.Components)
                {
                    var c = Find(part, id);
                    if (!Printed(c.Type))
                    {
                        continue;
                    }

                    triangles = Saturated(triangles + c.Triangles);
                    vertices = Saturated(vertices + c.Vertices);
                    height = Math.Max(height, c.Height + 1);
                }

                (o.Triangles, o.Vertices, o.Height) = (triangles, vertices, height);
                onStack.Remove(o);
                stack.RemoveAt(stack.Count - 1);
            }

            if (root.Height > limits.MaxComponentDepth)
            {
                throw Refused("swarf.import-too-large", Invariant($"{_fileName}'s components nest more than {limits.MaxComponentDepth} deep (or refer to themselves), more than Swarf reads."));
            }
        }

        // Which of an object's vertices its triangles use, each its place among them: once an object.
        private static void Uses(Object o)
        {
            if (o.Used is not null)
            {
                return;
            }

            var used = new int[o.Points.Count / 3];
            Array.Fill(used, -1);
            var n = 0;
            foreach (var i in o.Corners)
            {
                if (used[i] < 0)
                {
                    used[i] = n++;
                }
            }

            (o.Used, o.UsedCount) = (used, n);
        }

        // An object placed, and every component of it, in the order the file gives them (each object's own triangles, then
        // its components', depth first), without recursion: an explicit stack, no deeper than the object's height, which
        // Expand has bounded.
        private void Emit(Object root, double[] rootTransform, double[] points, ref int p, int[] corners, ref int c, HashSet<(string, int)> used)
        {
            var stack = new Stack<(Object Object, double[] Transform)>();
            stack.Push((root, rootTransform));
            while (stack.TryPop(out var top))
            {
                _token.ThrowIfCancellationRequested();
                var (o, transform) = top;
                used.Add((o.Part, o.Id));
                if (Flattens(transform))
                {
                    throw Refused("swarf.import-3mf-unreadable", $"{_fileName} places a mesh with a transform that flattens it, so it has no shape to import.");
                }

                // Only the vertices its triangles use, each once, placed.
                var first = p / 3;
                var map = o.Used!;
                var src = o.Points;
                for (var i = 0; i < map.Length; i++)
                {
                    if (map[i] < 0)
                    {
                        continue;
                    }

                    var (x, y, z) = (src[3 * i], src[(3 * i) + 1], src[(3 * i) + 2]);
                    var at = (first + map[i]) * 3;
                    points[at] = (x * transform[0]) + (y * transform[3]) + (z * transform[6]) + transform[9];
                    points[at + 1] = (x * transform[1]) + (y * transform[4]) + (z * transform[7]) + transform[10];
                    points[at + 2] = (x * transform[2]) + (y * transform[5]) + (z * transform[8]) + transform[11];
                }

                p += o.UsedCount * 3;

                // A transform that mirrors turns every triangle inside out: wound the other way, so the mesh still faces out.
                var mirrored = Determinant(transform) < 0;
                for (var i = 0; i < o.Corners.Count; i += 3)
                {
                    corners[c++] = first + map[o.Corners[i]];
                    corners[c++] = first + map[o.Corners[mirrored ? i + 2 : i + 1]];
                    corners[c++] = first + map[o.Corners[mirrored ? i + 1 : i + 2]];
                }

                // Its components pushed last first, so the first is placed next, as a depth-first walk places them.
                for (var k = o.Components.Count - 1; k >= 0; k--)
                {
                    var (part, id, local) = o.Components[k];
                    var child = Find(part, id);
                    if (!Printed(child.Type))
                    {
                        used.Add((child.Part, child.Id));
                        LeftOut($"{Kind(child.Type)} components");
                        continue;
                    }

                    stack.Push((child, Then(local, transform)));
                }
            }
        }

        private static string Shown(string text, int most = 60)
        {
            var clean = new string([.. text.Select(ch => char.IsControl(ch) || ch is '\u2028' or '\u2029' ? ' ' : ch)]);
            return clean.Length > most ? clean[..most] + "…" : clean;
        }

        /// <summary>
        /// A decompressing stream whose bytes are counted as they are read, against the reading's bounds: a part's and the
        /// file's bytes, and the longest run of characters within a tag (a name, an attribute's value) between XML's
        /// delimiters, so no string the reader makes can be large. Text between tags (a metadata description, which Swarf
        /// reads none of), a comment and a CDATA section aren't strings it makes: they are bounded by the part's bytes alone,
        /// and skipped without being built (<see cref="Reading.ReadModel"/>).
        /// </summary>
        private sealed class Counted(Stream inner, Reading reading, string entry, long bound) : Stream
        {
            private long _read;
            private int _run;

            // Where the bytes are: between tags, in a tag, in an attribute's value (quoted by which mark), or in a comment or
            // a CDATA section, with how much of its end has been seen.
            private enum Place { Text, Tag, Quoted, Comment, Data }

            private Place _place = Place.Text;
            private byte _quote;
            private int _seen;
            private readonly byte[] _opening = new byte[9];
            private int _opened;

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
                reading.Count(n, _read, bound, entry);
                for (var i = offset; i < offset + n; i++)
                {
                    Step(buffer[i]);
                }

                return n;
            }

            private void Step(byte b)
            {
                switch (_place)
                {
                    case Place.Text:
                        if (b == '<')
                        {
                            (_place, _run, _opened) = (Place.Tag, 0, 0);
                        }

                        return;
                    case Place.Comment:
                        // Its end is "-->".
                        _seen = b == '-' ? Math.Min(_seen + 1, 2) : b == '>' && _seen == 2 ? 3 : 0;
                        if (_seen == 3)
                        {
                            (_place, _seen) = (Place.Text, 0);
                        }

                        return;
                    case Place.Data:
                        // Its end is "]]>".
                        _seen = b == ']' ? Math.Min(_seen + 1, 2) : b == '>' && _seen == 2 ? 3 : 0;
                        if (_seen == 3)
                        {
                            (_place, _seen) = (Place.Text, 0);
                        }

                        return;
                    case Place.Quoted:
                        if (b == _quote)
                        {
                            (_place, _run) = (Place.Tag, 0);
                            return;
                        }

                        break;
                    case Place.Tag:
                        // A comment or a CDATA section begins as a tag does: told apart by its first characters.
                        if (_opened < _opening.Length)
                        {
                            _opening[_opened++] = b;
                            if (_opened == 3 && _opening.AsSpan(0, 3).SequenceEqual("!--"u8))
                            {
                                (_place, _seen) = (Place.Comment, 0);
                                return;
                            }

                            if (_opened == 8 && _opening.AsSpan(0, 8).SequenceEqual("![CDATA["u8))
                            {
                                (_place, _seen) = (Place.Data, 0);
                                return;
                            }
                        }

                        if (b == '>')
                        {
                            _place = Place.Text;
                            return;
                        }

                        if (b is (byte)'"' or (byte)'\'')
                        {
                            (_place, _quote, _run) = (Place.Quoted, b, 0);
                            return;
                        }

                        if (b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'=' or (byte)'/')
                        {
                            _run = 0;
                            return;
                        }

                        break;
                }

                if (++_run > reading.MaxRun)
                {
                    reading.Run(_run, entry);
                }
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
