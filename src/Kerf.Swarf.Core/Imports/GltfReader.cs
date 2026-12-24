using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using Kerf.Exchange;
using Kerf.Geometry;
using Kerf.Swarf.Core.Values;
using static System.FormattableString;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// The bounds a glTF is read within (C28: every piece of work bounded before it is done), as a 3MF's are
/// (<see cref="ThreeMfLimits"/>): past any part a maker prints, and holding what an accepted file costs to about 1 GB. The
/// tests give smaller ones, so each is shown working without the unbounded work.
/// </summary>
public sealed record GltfLimits
{
    /// <summary>The most JSON values and names: each costs a dozen bytes to hold, however short it is written.</summary>
    public long MaxTokens { get; init; } = 5_000_000;

    /// <summary>The most nodes: a program's scene of a part holds tens.</summary>
    public int MaxNodes { get; init; } = 100_000;

    /// <summary>The most bodies: each is named, checked and drawn by itself.</summary>
    public int MaxBodies { get; init; } = 10_000;

    /// <summary>The most triangles, each mesh's counted at every node that places it.</summary>
    public long MaxTriangles { get; init; } = 4_000_000;

    /// <summary>The most points, counted likewise.</summary>
    public long MaxVertices { get; init; } = 4_000_000;

    public static GltfLimits Default { get; } = new();
}

/// <summary>
/// Reads a glTF file (<c>.glb</c>, or <c>.gltf</c> holding its own data) as the meshes its scene places, each a body, as a
/// 3MF's objects are: named by its node, or its mesh where the node has no name. Kerf reads the triangles, turning them from
/// Y up in metres, as glTF has them, to Z up in millimetres; Swarf reads the file's JSON first, for what Kerf doesn't say:
/// data kept in another file or compressed, refused with the way round it; a scene that would be far larger placed than
/// the file, refused before anything is placed; and what is left out or can't be shown as the file means it (other
/// scenes, meshes no scene places, a posed figure, copies made by an extension, colours), said.
/// </summary>
public static class GltfReader
{
    /// <summary>The note of what of a file's looks isn't read: colours, materials, textures, lights, cameras.</summary>
    public const string LooksLeftOut = "swarf.import-gltf-looks";

    /// <summary>The warning that a file's size is far from a maker's part's, as where its program wrote millimetres as metres.</summary>
    public const string SizeUnlikely = "swarf.import-gltf-size";

    /// <summary>The warning that parts the file hides are left out.</summary>
    public const string HiddenLeftOut = "swarf.import-gltf-hidden";

    /// <summary>The warning that the file uses extensions of glTF Swarf doesn't read, which may change what it shows.</summary>
    public const string ExtensionUnread = "swarf.import-gltf-extension-unread";

    // The extension that places copies of a node's mesh, which Swarf doesn't read.
    private const string Instancing = "EXT_mesh_gpu_instancing";

    // The extension that hides a node and all it holds (visible: false), which Swarf reads.
    private const string Visibility = "KHR_node_visibility";

    // The extensions of a file's looks and of notes about it, by how their names begin: what the parts are is the same
    // without them. The compressions are here too: where one isn't required, the file holds the same triangles uncompressed.
    private static readonly string[] LooksAlone =
    [
        "KHR_materials_", "EXT_materials_", "ADOBE_materials_", "MSFT_packing_", "KHR_texture_", "EXT_texture_", "MSFT_texture_", "KHR_lights_", "EXT_lights_", "KHR_xmp", "KHR_animation_",
        "KHR_draco_mesh_compression", "EXT_meshopt_compression", "KHR_meshopt_compression",
    ];

    private static readonly string[] Compressed = ["KHR_draco_mesh_compression", "EXT_meshopt_compression", "KHR_meshopt_compression", "KHR_mesh_quantization"];

    /// <summary>
    /// A glTF's bodies, or why it can't be read (<see cref="ImportException"/>, a code and words a maker can act on). One
    /// boundary: anything else the scan throws is said as the file being damaged; a cancellation is passed on.
    /// </summary>
    public static MeshFileModel Read(ReadOnlyMemory<byte> bytes, string fileName, CancellationToken cancellationToken = default, GltfLimits? limits = null)
    {
        var bounds = limits ?? GltfLimits.Default;
        var notes = new List<Notice>();
        try
        {
            if (bytes.Span.StartsWith("\uFEFF"u8))
            {
                bytes = bytes[3..];
            }

            var json = Json(bytes, fileName);
            Count(json.Span, fileName, bounds, cancellationToken);
            using var document = JsonDocument.Parse(json);
            var scan = new Scan(document.RootElement, fileName, bounds, notes, cancellationToken);
            scan.Run();
            if (scan.Rewritten)
            {
                bytes = Rewritten(bytes, json, scan);
            }
        }
        catch (Exception e) when (e is not (ImportException or OperationCanceledException))
        {
            throw Damaged(fileName);
        }

        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        var read = KerfSeam.Planted("gltf-read", Gltf.Read(stream, new GltfReadOptions
        {
            Unit = LengthUnit.Millimeter,
            Limits = new ReadLimits { MaxBytes = ImportFiles.MaxBytes, MaxNodes = bounds.MaxNodes, MaxTriangles = bounds.MaxTriangles, MaxDepth = ModelNode.MaxNesting },
        }, cancellationToken));
        if (!read.TryGetValue(out var model))
        {
            throw read.Error?.Code.Value == KerfFaults.Fault
                ? new ImportException(KerfFaults.Fault, $"Kerf couldn't read {fileName}: its reader met a fault of its own, a bug in Kerf. The file may be damaged too.",
                    "Save it again from the program that made it. " + Explain.Report)
                : read.Error?.Code.Value == "exchange.limit-exceeded"
                ? TooLarge(fileName, "it is past the limits Swarf reads a glTF within")
                : new ImportException("swarf.import-gltf-unreadable", $"{fileName} is glTF, but Kerf can't read what it holds: it is damaged, or kept in a way Kerf doesn't know.",
                    "Export it again from the program that made it, as a .glb without compression, or as STL or 3MF.")
                {
                    Detail = Words(read.Error?.Message),
                };
        }

        foreach (var d in read.Diagnostics.Where(d => d.Severity == Severity.Warning))
        {
            if (Said(fileName, d, notes) is { } said && !notes.Contains(said))
            {
                notes.Add(said);
            }
        }

        return new MeshFileModel(Bodies(model, fileName, bounds, notes, cancellationToken), "metres", notes);
    }

    // The JSON of a .glb (its first chunk) or a .gltf (the file), or why it is neither.
    private static ReadOnlyMemory<byte> Json(ReadOnlyMemory<byte> bytes, string name)
    {
        var span = bytes.Span;
        if (!span.StartsWith("glTF"u8))
        {
            var start = span.IndexOfAnyExcept(" \t\r\n"u8);
            return start >= 0 && span[start] == (byte)'{' ? bytes : throw new ImportException("swarf.import-gltf-not-gltf", $"{name} isn't a glTF file.",
                "Check it is a .glb, or a .gltf (which is text), saved again from the program that made it.");
        }

        if (span.Length < 20)
        {
            throw CutShort(name);
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(span[4..]) == 1)
        {
            throw Old(name);
        }

        var whole = BinaryPrimitives.ReadUInt32LittleEndian(span[8..]);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(span[12..]);
        if (whole > span.Length || length > span.Length - 20)
        {
            throw CutShort(name);
        }

        return span[16..20].SequenceEqual("JSON"u8) ? bytes.Slice(20, (int)length) : throw Damaged(name);
    }

    // The file as Kerf is given it where it says something Kerf doesn't read and Swarf does: the nodes it hides taken out of
    // what places them (a node hides all it holds), and a data URI's scheme in small letters, which Kerf looks for (a scheme
    // is the same in any case). Everything else, the triangles among it, is as the file has it.
    private static byte[] Rewritten(ReadOnlyMemory<byte> bytes, ReadOnlyMemory<byte> json, Scan scan)
    {
        var root = JsonNode.Parse(json.Span)!.AsObject();
        foreach (var buffer in (root["buffers"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (buffer["uri"] is JsonValue value && value.TryGetValue(out string? uri) && uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                buffer["uri"] = string.Concat("data:", uri.AsSpan(5));
            }
        }

        if (scan.Hidden.Count > 0)
        {
            foreach (var node in (root["nodes"] as JsonArray ?? []).OfType<JsonObject>())
            {
                if (node["children"] is JsonArray children)
                {
                    var kept = children.Select(c => c!.GetValue<int>()).Where(c => !scan.Hidden.Contains(c)).Select(c => (JsonNode)c).ToArray();
                    if (kept.Length == 0)
                    {
                        node.Remove("children"); // glTF has no empty list of them
                    }
                    else
                    {
                        node["children"] = new JsonArray(kept);
                    }
                }
            }

            // One scene, of what is shown: a node taken from its parent would otherwise be one of its own in a file of none.
            root["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray([.. scan.Roots.Where(r => !scan.Hidden.Contains(r)).Select(r => (JsonNode)r)]) });
            root["scene"] = 0;
        }

        if (root["extensionsRequired"] is JsonArray required)
        {
            var kept = required.Select(r => r!.GetValue<string>()).Where(r => r != Visibility).Select(r => (JsonNode)r).ToArray();
            root.Remove("extensionsRequired");
            if (kept.Length > 0)
            {
                root["extensionsRequired"] = new JsonArray(kept);
            }
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            root.WriteTo(writer);
        }

        var text = stream.ToArray();
        if (!bytes.Span.StartsWith("glTF"u8))
        {
            return text;
        }

        // A .glb: its header, its JSON padded with spaces to four bytes, and its other chunks as they are.
        var padded = (text.Length + 3) / 4 * 4;
        var rest = bytes.Span[(20 + json.Length)..];
        var whole = new byte[20 + padded + rest.Length];
        bytes.Span[..20].CopyTo(whole);
        BinaryPrimitives.WriteUInt32LittleEndian(whole.AsSpan(8), (uint)whole.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(whole.AsSpan(12), (uint)padded);
        whole.AsSpan(20, padded).Fill((byte)' ');
        text.CopyTo(whole.AsSpan(20));
        rest.CopyTo(whole.AsSpan(20 + padded));
        return whole;
    }

    // A name or an address from the file as a message holds it: a line of it, no more.
    private static string Cut(string text) => new string([.. text.Take(60).Select(c => char.IsControl(c) ? ' ' : c)]) + (text.Length > 60 ? "…" : "");

    // Kerf's words as a detail, held to a length: they can repeat what the file holds.
    private static string? Words(string? kerfs) => ErrorValue.Words(kerfs is { Length: > 400 } ? kerfs[..400] + "…" : kerfs);

    // The JSON's values counted before they are held: a value takes two bytes to write and a dozen to hold.
    private static void Count(ReadOnlySpan<byte> json, string name, GltfLimits limits, CancellationToken token)
    {
        var reader = new Utf8JsonReader(json);
        for (long n = 1; reader.Read(); n++)
        {
            if (n > limits.MaxTokens)
            {
                throw TooLarge(name, Invariant($"its description holds more than {limits.MaxTokens:N0} values"));
            }

            if (n % 65_536 == 0)
            {
                token.ThrowIfCancellationRequested();
            }
        }
    }

    private static ImportException Damaged(string name) =>
        new("swarf.import-gltf-damaged", $"{name} is damaged, so Swarf can't read it.", "Save or download it again from the program or the site it came from.");

    private static ImportException CutShort(string name) =>
        new("swarf.import-gltf-truncated", $"{name} is cut short: part of it is missing.", "Save or download it again.");

    private static ImportException Old(string name) =>
        new("swarf.import-gltf-old", $"{name} is glTF 1, an old form Swarf doesn't read: it reads glTF 2.", "Open it in Blender or another program that reads it, and export it again as a .glb.");

    private static ImportException TooLarge(string name, string why) =>
        new("swarf.import-too-large", $"{name} is larger than Swarf imports: {why}.", "Export it with fewer copies or fewer triangles (decimate it), and import it again.");

    // Kerf's warnings in a maker's words. An extension of its looks alone is left out, as every look is, and said with them.
    private static Notice? Said(string name, Diagnostic d, IReadOnlyList<Notice> notes)
    {
        double? Value(string key) => d.TryGetValue(key, out var v) ? v : null;
        if (d.Code == ExchangeDiagnostics.ExtensionIgnored)
        {
            return null;
        }

        // Copies, poses and extensions Swarf finds in the file's JSON itself and says in words of its own.
        if (d.Code == ExchangeDiagnostics.ContentSkipped && notes.Any(n => n.Code is "swarf.import-gltf-posed" or "swarf.import-gltf-copies" or ExtensionUnread))
        {
            return null;
        }

        if (d.Code == ExchangeDiagnostics.PrimitiveSkipped)
        {
            return new Notice("swarf.import-gltf-not-triangles", $"{name} holds points or lines beside its triangles: they are left out, as a mesh is triangles.")
            {
                Detail = Words(d.Message),
            };
        }

        if (d.Code == ExchangeDiagnostics.TrianglesDropped)
        {
            var count = Value("count") ?? 1;
            return new Notice("swarf.import-gltf-dropped", count == 1
                ? $"{name} has a triangle with two corners at one point: it has no area, so it was left out."
                : Invariant($"{name} has {count:N0} triangles with two corners at one point: they have no area, so they were left out."))
            {
                Try = "Nothing is lost from the surface. If the mesh isn't closed without them, repair it in a mesh program and import it again.",
                Detail = Words(d.Message),
            };
        }

        return Notice.From(d);
    }

    // Each mesh of Kerf's model placed, in millimetres, with a name of its own.
    private static List<(string Name, Triangles Mesh)> Bodies(ModelNode model, string fileName, GltfLimits limits, List<Notice> notes, CancellationToken token)
    {
        var found = new List<(string? Name, Triangles Mesh)>();
        long triangles = 0;
        Walk(model, Transform3D.Identity, null);
        if (found.Count == 0)
        {
            throw Nothing(fileName);
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        var bodies = new List<(string Name, Triangles Mesh)>();
        var renamed = new List<(string From, string To)>();
        for (var i = 0; i < found.Count; i++)
        {
            var name = found[i].Name;
            if (name is null)
            {
                name = ImportNames.Body(found.Count == 1 ? stem : Invariant($"{stem} {i + 1}"), out _);
            }
            else
            {
                var raw = name;
                name = ImportNames.Body(raw, out var changed);
                if (changed && renamed.All(r => r.From != raw))
                {
                    renamed.Add((raw, name));
                }
            }

            bodies.Add((name, found[i].Mesh));
        }

        // A second body of one name is numbered, so each is told apart in a list, passing over a name another body has.
        var taken = new HashSet<string>(bodies.Select(b => b.Name), StringComparer.Ordinal);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < bodies.Count; i++)
        {
            var name = bodies[i].Name;
            var n = seen.GetValueOrDefault(name) + 1;
            if (n > 1)
            {
                while (!taken.Add(Invariant($"{name} ({n})")))
                {
                    n++;
                }

                bodies[i] = (Invariant($"{name} ({n})"), bodies[i].Mesh);
            }

            seen[name] = n;
        }

        if (renamed.Count > 0)
        {
            notes.Add(ImportNames.Said(fileName, renamed));
        }

        Size(fileName, bodies, notes);
        return bodies;

        void Walk(ModelNode node, Transform3D outer, string? named)
        {
            var name = string.IsNullOrWhiteSpace(node.Name) ? named : node.Name;
            if (node.Mesh is { } mesh)
            {
                token.ThrowIfCancellationRequested();
                triangles += mesh.TriangleCount;
                if (triangles > limits.MaxTriangles || found.Count >= limits.MaxBodies)
                {
                    throw TooLarge(fileName, triangles > limits.MaxTriangles
                        ? Invariant($"it places more than {limits.MaxTriangles:N0} triangles")
                        : Invariant($"it places more than {limits.MaxBodies:N0} parts"));
                }

                found.Add((name, Placed(mesh, outer, fileName)));
                return;
            }

            var inner = node.Placement.IsIdentity ? outer : outer.Multiplied(node.Placement.Transform);
            foreach (var child in node.Children)
            {
                Walk(child, inner, name);
            }
        }
    }

    // A mesh's points placed, those its triangles use alone (glTF's meshes may share one list of points among many).
    private static Triangles Placed(Kerf.Meshing.TriangleMesh mesh, Transform3D place, string fileName)
    {
        var points = mesh.PointPositions.Span;
        var corners = mesh.Triangles.ToArray();
        var number = new int[mesh.PointCount];
        var positions = new List<double>();
        for (var i = 0; i < corners.Length; i++)
        {
            var at = corners[i];
            if (number[at] == 0)
            {
                var p = new Point3D(points[3 * at], points[(3 * at) + 1], points[(3 * at) + 2]).Transformed(place);
                if (!(Math.Abs(p.X) < 1e6 && Math.Abs(p.Y) < 1e6 && Math.Abs(p.Z) < 1e6))
                {
                    throw new ImportException("swarf.import-gltf-too-far", $"{fileName} places a point more than a kilometre away, or one that isn't a number, so it can't be shown or measured.",
                        "glTF's numbers are metres, and the program that made it may have written millimetres. Scale it there by 0.001, or export it as STL, whose unit Swarf asks.");
                }

                positions.AddRange([p.X, p.Y, p.Z]);
                number[at] = positions.Count / 3;
            }

            corners[i] = number[at] - 1;
        }

        return new Triangles([.. positions], corners);
    }

    private static ImportException Nothing(string name) =>
        new("swarf.import-gltf-empty", $"{name}'s scene places no mesh of triangles, so there is nothing to import.", "Check the file in the program that made it: export what is shown, as a mesh.");

    // glTF is in metres and says no other, so its size can't be asked; one far from a maker's part's is said, never changed.
    private static void Size(string fileName, List<(string Name, Triangles Mesh)> bodies, List<Notice> notes)
    {
        var (lo, hi) = (new[] { double.MaxValue, double.MaxValue, double.MaxValue }, new[] { double.MinValue, double.MinValue, double.MinValue });
        foreach (var (_, mesh) in bodies)
        {
            var (min, max) = mesh.Box;
            (lo[0], lo[1], lo[2]) = (Math.Min(lo[0], min.X), Math.Min(lo[1], min.Y), Math.Min(lo[2], min.Z));
            (hi[0], hi[1], hi[2]) = (Math.Max(hi[0], max.X), Math.Max(hi[1], max.Y), Math.Max(hi[2], max.Z));
        }

        var across = Math.Max(hi[0] - lo[0], Math.Max(hi[1] - lo[1], hi[2] - lo[2]));
        if (across is >= MeshImport.LikelySmallest and <= MeshImport.LikelyLargest)
        {
            return;
        }

        var large = across > MeshImport.LikelyLargest;
        notes.Add(new Notice(SizeUnlikely,
            Invariant($"{fileName} is {(large ? "large" : "small")} for a part: {InWords.Figure(hi[0] - lo[0], Invariant($"{hi[0] - lo[0]:0.###}"))} × {InWords.Figure(hi[1] - lo[1], Invariant($"{hi[1] - lo[1]:0.###}"))} × {InWords.Figure(hi[2] - lo[2], Invariant($"{hi[2] - lo[2]:0.###}"))} mm. A glTF's numbers are metres, and it is read so."))
        {
            Try = large ? "If the program that made it wrote millimetres, Scale the mesh by 0.001." : "If it should be larger, Scale the mesh.",
        });
    }

    // The file's own JSON, looked through before Kerf reads it.
    private sealed class Scan(JsonElement root, string name, GltfLimits limits, List<Notice> notes, CancellationToken token)
    {
        /// <summary>The nodes the file hides that something shown would place, by number.</summary>
        public HashSet<int> Hidden { get; } = [];

        /// <summary>The nodes its scene stands on.</summary>
        public List<int> Roots { get; private set; } = [];

        /// <summary>Whether Kerf is given the file rewritten: it hides something, or says it can't be read without what hides
        /// it, or spells a data URI in a way Kerf doesn't read.</summary>
        public bool Rewritten { get; private set; }

        public void Run()
        {
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("asset", out var asset) || Text(asset, "version") is not { } version)
            {
                throw new ImportException("swarf.import-gltf-not-gltf", $"{name} isn't a glTF file: it doesn't say which glTF it is.",
                    "Check it is a .glb or a .gltf, saved again from the program that made it.");
            }

            if (version.StartsWith("1.", StringComparison.Ordinal))
            {
                throw Old(name);
            }

            Outside();
            var required = Items(root, "extensionsRequired").Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList();
            if (required.FirstOrDefault(Compressed.Contains) is { } packed)
            {
                throw new ImportException("swarf.import-gltf-compressed", $"{name} is compressed ({packed}), which Swarf doesn't read.",
                    "Export it again without compression (in Blender, untick Compression in the glTF export), or as STL or 3MF.");
            }

            // One it says it can't be read without, that isn't of its looks alone (which Kerf reads it without, and says).
            if (required.FirstOrDefault(e => !e.StartsWith("KHR_materials_", StringComparison.Ordinal) && !e.StartsWith("KHR_texture_", StringComparison.Ordinal) && e != Visibility) is { } unknown)
            {
                throw new ImportException("swarf.import-gltf-extension", $"{name} needs an extension of glTF that Swarf doesn't read ({Cut(unknown)}), so it can't be shown as it is meant.",
                    "Export it again from the program that made it without that extension, or as STL or 3MF.");
            }

            Rewritten = required.Contains(Visibility);
            Placed();
            Rewritten |= Hidden.Count > 0 || Items(root, "buffers").Any(b => Text(b, "uri") is { } uri && uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && !uri.StartsWith("data:", StringComparison.Ordinal));
            Looks(required.Where(e => e != Visibility).ToList());
        }

        // A buffer kept in another file: never opened (C28), whatever it names.
        private void Outside()
        {
            foreach (var buffer in Items(root, "buffers"))
            {
                if (Text(buffer, "uri") is { } uri && !uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ImportException("swarf.import-gltf-outside-file", $"{name} keeps its triangles in another file ({Cut(uri)}), which Swarf doesn't read: it reads only the file it is given.",
                        "Export it as a .glb, which holds everything in one file.");
                }
            }
        }

        // What the scene places, counted before Kerf places it, and what is left out of it.
        private void Placed()
        {
            var nodes = Items(root, "nodes");
            if (nodes.Count > limits.MaxNodes)
            {
                throw TooLarge(name, Invariant($"it holds {nodes.Count:N0} nodes, and Swarf reads {limits.MaxNodes:N0}"));
            }

            var meshes = Items(root, "meshes");
            var sizes = meshes.Select(Size).ToList();
            var scenes = Items(root, "scenes");
            IEnumerable<int> roots;
            if (scenes.Count == 0)
            {
                var children = nodes.SelectMany(n => Items(n, "children")).Select(Number).ToHashSet();
                roots = Enumerable.Range(0, nodes.Count).Where(i => !children.Contains(i));
            }
            else
            {
                var shown = Whole(root, "scene") ?? 0;
                roots = shown >= 0 && shown < scenes.Count ? Items(scenes[shown], "nodes").Select(Number) : throw Damaged(name);
            }

            Roots = [.. roots];
            // Each node once (glTF gives a node one parent, and Kerf refuses more), its depth held to what Kerf's model holds.
            // One the file hides takes all it holds with it, so only what is shown is counted and placed.
            var seen = new HashSet<int>();
            var pending = new Stack<(int Node, int Depth, bool Hidden)>(Roots.Select(r => (r, 1, false)));
            var hiddenMeshes = new HashSet<int>();
            var hiddenParts = 0;
            long triangles = 0, vertices = 0;
            var bodies = 0;
            var usedMeshes = new HashSet<int>();
            bool posed = false, copied = false;
            while (pending.TryPop(out var at))
            {
                token.ThrowIfCancellationRequested();
                if (at.Node < 0 || at.Node >= nodes.Count || !seen.Add(at.Node))
                {
                    throw Damaged(name);
                }

                if (at.Depth >= ModelNode.MaxNesting)
                {
                    throw TooLarge(name, Invariant($"its nodes are more than {ModelNode.MaxNesting:N0} deep"));
                }

                var node = nodes[at.Node];
                var hidden = at.Hidden;
                if (!hidden && node.TryGetProperty("extensions", out var extended) && extended.ValueKind == JsonValueKind.Object &&
                    extended.TryGetProperty(Visibility, out var shows) && shows.ValueKind == JsonValueKind.Object && shows.TryGetProperty("visible", out var visible) && visible.ValueKind == JsonValueKind.False)
                {
                    hidden = Hidden.Add(at.Node);
                }

                if (Whole(node, "mesh") is { } mesh)
                {
                    if (mesh < 0 || mesh >= meshes.Count)
                    {
                        throw Damaged(name);
                    }

                    if (hidden)
                    {
                        hiddenMeshes.Add(mesh);
                        hiddenParts++;
                    }
                    else if (sizes[mesh].Sparse)
                    {
                        throw new ImportException("swarf.import-gltf-sparse", $"{name} keeps some of its points as changes to others (sparse accessors), which Swarf doesn't read.",
                            "Export it again from the program that made it, as a plain mesh, or as STL or 3MF.");
                    }

                    if (!hidden)
                    {
                        usedMeshes.Add(mesh);
                        triangles += sizes[mesh].Triangles;
                        vertices += sizes[mesh].Vertices;
                        bodies++;
                        posed |= node.TryGetProperty("skin", out _) || sizes[mesh].Morphs;
                        copied |= node.TryGetProperty("extensions", out var more) && more.ValueKind == JsonValueKind.Object && more.TryGetProperty(Instancing, out _);
                    }
                }

                if (triangles > limits.MaxTriangles || vertices > limits.MaxVertices || bodies > limits.MaxBodies)
                {
                    throw TooLarge(name, triangles > limits.MaxTriangles ? Invariant($"its scene places more than {limits.MaxTriangles:N0} triangles")
                        : vertices > limits.MaxVertices ? Invariant($"its scene places more than {limits.MaxVertices:N0} points")
                        : Invariant($"its scene places more than {limits.MaxBodies:N0} parts"));
                }

                foreach (var child in Items(node, "children"))
                {
                    pending.Push((Number(child), at.Depth + 1, hidden));
                }
            }

            if (bodies == 0)
            {
                throw hiddenParts == 0 ? Nothing(name) : new ImportException("swarf.import-gltf-empty", $"{name} hides every part of its scene, so there is nothing to import: Swarf imports what a glTF shows.",
                    "Show the parts you need in the program that made it, and export it again.");
            }

            if (hiddenParts > 0)
            {
                notes.Add(new Notice(HiddenLeftOut, $"{name} hides {(hiddenParts == 1 ? "a part" : Invariant($"{hiddenParts:N0} parts"))} of its scene, left out, as Swarf imports what a glTF shows.")
                {
                    Try = "To bring one in, show it in the program that made the file, and export it again.",
                });
            }

            usedMeshes.UnionWith(hiddenMeshes);

            var left = new List<string>();
            if (scenes.Count > 1)
            {
                left.Add(scenes.Count == 2 ? "another scene (Swarf imports the one the file shows)" : Invariant($"{scenes.Count - 1:N0} other scenes (Swarf imports the one the file shows)"));
            }

            if (meshes.Count > usedMeshes.Count)
            {
                left.Add(meshes.Count - usedMeshes.Count == 1 ? "a mesh its scene doesn't place" : Invariant($"{meshes.Count - usedMeshes.Count:N0} meshes its scene doesn't place"));
            }

            if (left.Count > 0)
            {
                notes.Add(new Notice("swarf.import-gltf-left-out", $"{name}: left out, {string.Join(", and ", left)}.")
                {
                    Try = "If they matter, export them from the program that made the file, shown in one scene.",
                });
            }

            if (copied)
            {
                notes.Add(new Notice("swarf.import-gltf-copies", $"{name} makes copies of a part by an extension Swarf doesn't read ({Instancing}), so one of each is imported, where its own node is.")
                {
                    Try = "Export it again without instancing, or repeat the part in Swarf.",
                });
            }

            // Any other extension the file uses is named, as what it adds isn't read: Kerf reads past one without a word.
            var unread = Items(root, "extensionsUsed").Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!)
                .Where(e => e != Visibility && !(copied && e == Instancing) && !LooksAlone.Any(l => e.StartsWith(l, StringComparison.Ordinal))).Distinct(StringComparer.Ordinal).ToList();
            if (unread.Count > 0)
            {
                var one = unread.Count == 1;
                notes.Add(new Notice(ExtensionUnread, $"{name} uses {(one ? "an extension" : "extensions")} of glTF that Swarf doesn't read ({string.Join(", ", unread.Take(5).Select(Cut))}{(unread.Count > 5 ? Invariant($" and {unread.Count - 5:N0} more") : "")}), so what {(one ? "it adds or changes" : "they add or change")} isn't shown.")
                {
                    Try = $"Check the parts against the program that made the file; if something is missing or extra, export it again without {(one ? "that extension" : "those extensions")}, or as STL or 3MF.",
                });
            }

            if (posed)
            {
                notes.Add(new Notice("swarf.import-gltf-posed", $"{name} holds a figure that is posed or changes shape (a skeleton or shape keys): it is imported in the shape its triangles are stored in, which may not be the pose shown.")
                {
                    Try = "To have the pose, apply it in the program that made the file, and export it again.",
                });
            }
        }

        // What of its looks isn't read, once, as a note: nothing of the shape is lost.
        private void Looks(List<string> required)
        {
            var left = new List<string>();
            void Has(string property, string said)
            {
                if (Items(root, property).Count > 0)
                {
                    left.Add(said);
                }
            }

            Has("materials", "colours and materials");
            Has("textures", "pictures on its surfaces");
            Has("animations", "animations");
            Has("cameras", "cameras");
            if (root.TryGetProperty("extensions", out var more) && more.ValueKind == JsonValueKind.Object && more.TryGetProperty("KHR_lights_punctual", out _))
            {
                left.Add("lights");
            }

            if (left.Count > 0 || required.Count > 0)
            {
                notes.Add(new Notice(LooksLeftOut, $"{name}: {(left.Count == 0 ? "how its surfaces look is" : $"{string.Join(", ", left)} are")} left out, as Swarf reads a glTF's triangles alone.") { Note = true });
            }
        }

        // The most triangles and points a mesh gives, from the counts its accessors state (Kerf checks those against the data).
        private (long Triangles, long Vertices, bool Morphs, bool Sparse) Size(JsonElement mesh)
        {
            var accessors = _accessors ??= Items(root, "accessors");
            long triangles = 0, vertices = 0;
            bool morphs = false, sparse = false;
            foreach (var primitive in Items(mesh, "primitives"))
            {
                if (primitive.ValueKind != JsonValueKind.Object || (Whole(primitive, "mode") ?? 4) is not (>= 4 and <= 6) ||
                    !primitive.TryGetProperty("attributes", out var attributes) || Whole(attributes, "POSITION") is not { } position)
                {
                    continue;
                }

                var points = Held(accessors, position);
                var corners = Whole(primitive, "indices") is { } indices ? Held(accessors, indices) : points;
                vertices += points;
                triangles += (Whole(primitive, "mode") ?? 4) == 4 ? corners / 3 : Math.Max(0, corners - 2);
                morphs |= primitive.TryGetProperty("targets", out _);
                sparse |= new[] { position, Whole(primitive, "indices"), Whole(attributes, "NORMAL") }
                    .Any(a => a is { } used && used >= 0 && used < accessors.Count && accessors[used].TryGetProperty("sparse", out _));
            }

            return (triangles, vertices, morphs, sparse);
        }

        private List<JsonElement>? _accessors;

        private long Held(List<JsonElement> accessors, int at) => at >= 0 && at < accessors.Count ? Math.Max(0, Whole(accessors[at], "count") ?? 0) : throw Damaged(name);

        private static List<JsonElement> Items(JsonElement of, string property) =>
            of.ValueKind == JsonValueKind.Object && of.TryGetProperty(property, out var items) && items.ValueKind == JsonValueKind.Array ? [.. items.EnumerateArray()] : [];

        private static string? Text(JsonElement of, string property) =>
            of.ValueKind == JsonValueKind.Object && of.TryGetProperty(property, out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;

        private static int? Whole(JsonElement of, string property) =>
            of.ValueKind == JsonValueKind.Object && of.TryGetProperty(property, out var number) ? Number(number) : null;

        private static int Number(JsonElement number) => number.ValueKind == JsonValueKind.Number && number.TryGetInt32(out var n) ? n : -1;
    }
}
