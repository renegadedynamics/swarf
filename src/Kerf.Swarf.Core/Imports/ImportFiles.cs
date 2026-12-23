using System.Security.Cryptography;
using System.Text;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// Files brought in (D19 of docs/format-4.md): their hashes, their two forms, and reading a document's files kept by path,
/// which the heads do when they open a document (never the evaluator, which reads no disk: C12). An imported file is
/// someone else's data, and so is a document that names one: a path is read only if it names an ordinary file of a kind
/// Swarf imports, no larger than <see cref="MaxBytes"/>, and nothing in a file read is ever followed.
/// </summary>
public static class ImportFiles
{
    /// <summary>The largest file read or brought in: 256 MB, well past a 50 MB STEP or a five-million-triangle STL.</summary>
    public const long MaxBytes = 256L * 1024 * 1024;

    /// <summary>The largest file kept in the document itself: 32 MB. Larger is kept by path, and that is said.</summary>
    public const long MaxEmbedded = 32L * 1024 * 1024;

    /// <summary>A file kept in the document above this size is said to make the document large (not refused).</summary>
    public const long LargeEmbedded = 2L * 1024 * 1024;

    /// <summary>The kinds of file Swarf imports, by extension, lower case, and the operation that imports each.</summary>
    public static IReadOnlyDictionary<string, string> Kinds { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [".step"] = Operations.BuiltIn.ImportStepId,
        [".stp"] = Operations.BuiltIn.ImportStepId,
        [".fcstd"] = Operations.BuiltIn.ImportFreeCadId,
        [".stl"] = Operations.BuiltIn.ImportMeshId,
        [".3mf"] = Operations.BuiltIn.ImportMeshId,
        [".glb"] = Operations.BuiltIn.ImportMeshId,
        [".gltf"] = Operations.BuiltIn.ImportMeshId,
        [".brep"] = Operations.BuiltIn.ImportBrepId,
        [".brp"] = Operations.BuiltIn.ImportBrepId,
        [".svg"] = Operations.BuiltIn.ImportDrawingId,
        [".dxf"] = Operations.BuiltIn.ImportDrawingId,
        [".png"] = Operations.BuiltIn.ImportImageId,
        [".jpg"] = Operations.BuiltIn.ImportImageId,
        [".jpeg"] = Operations.BuiltIn.ImportImageId,
        // A font is brought in as a Text in it.
        [".ttf"] = Operations.BuiltIn.TextId,
        [".otf"] = Operations.BuiltIn.TextId,
        [".ttc"] = Operations.BuiltIn.TextId,
        [".otc"] = Operations.BuiltIn.TextId,
    };

    /// <summary>The operation that imports a file of this name, by its extension in any case; null for a kind Swarf doesn't
    /// import.</summary>
    public static string? OperationFor(string fileName) =>
        Kinds.GetValueOrDefault(System.IO.Path.GetExtension(fileName).ToLowerInvariant());

    /// <summary>The words for the kinds Swarf imports, for a message.</summary>
    public const string KindsSaid = "STEP (.step, .stp), FreeCAD documents (.FCStd), BREP (.brep, .brp), STL (.stl), 3MF (.3mf), glTF (.glb, .gltf), SVG (.svg), DXF (.dxf), pictures to draw over (.png, .jpg) and fonts for Text (.ttf, .otf, .ttc)";

    /// <summary>A file's hash as the document holds it: <c>sha256:</c> and 64 lower-case hexadecimal digits.</summary>
    public static string Hash(ReadOnlySpan<byte> bytes) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Whether text is a hash in the document's form.</summary>
    public static bool IsHash(string text) =>
        text.Length == 71 && text.StartsWith("sha256:", StringComparison.Ordinal) && text[7..].All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>A file's own name as it is kept: the last part of a path, either separator.</summary>
    public static string NameOf(string path) => path.Replace('\\', '/').Split('/')[^1];

    /// <summary>
    /// A file brought into the document itself: its content, hash and size. Refused, saying why, past
    /// <see cref="MaxEmbedded"/>.
    /// </summary>
    public static FileValue Embedded(string name, ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length > MaxEmbedded)
        {
            throw new ImportException("swarf.import-too-large-to-embed",
                $"{name} is {FileValue.Bytes(bytes.Length)}, larger than the {FileValue.Bytes(MaxEmbedded)} a document keeps in itself.",
                "Keep it by path beside the document instead (Import… on the desktop offers that).");
        }

        return new FileValue(NameOf(name), Hash(bytes.Span), bytes.Length) { Embedded = bytes };
    }

    /// <summary>
    /// A file brought in by path: where it is relative to the document's folder (<see cref="Kept"/>), with what is there now
    /// read, hashed and kept with it. Refused, saying why, where it can't be read (<see cref="ReadAt"/>).
    /// </summary>
    public static FileValue ByPath(string fullPath, string? documentFolder)
    {
        var read = ReadAt(fullPath);
        if (read.Bytes is not { } bytes)
        {
            throw new ImportException("swarf.import-file-unreadable", read.Problem!, null);
        }

        return new FileValue(NameOf(fullPath), read.Hash!, bytes.Length) { Path = Kept(fullPath, documentFolder), Read = read };
    }

    /// <summary>The same file kept the other way: by path, embedded (where it has its content, and isn't too large); or by
    /// path, kept at <paramref name="fullPath"/>.</summary>
    public static FileValue Embed(FileValue file) =>
        file.IsEmbedded ? file
        : file.Content is { } content ? Embedded(file.Name, content) with { Hash = file.Read?.Hash ?? file.Hash }
        : throw new ImportException("swarf.import-file-missing", $"{file.Name} can't be kept in the document: it couldn't be read ({file.Read?.Problem ?? "it hasn't been read"}).", null);

    /// <summary>
    /// The file as it is now taken: its hash and size those of what was read at its path, so it no longer warns that it
    /// changed (D19: an ordinary edit). The same value where nothing changed.
    /// </summary>
    public static FileValue Retaken(FileValue file) =>
        file is { Changed: true, Read: { Bytes: { } bytes, Hash: { } hash } } ? file with { Hash = hash, Size = bytes.Length } : file;

    /// <summary>
    /// How a path is kept (D19): relative to the document's folder, with forward slashes, wherever the two are on the same
    /// volume (<c>parts/motor.step</c>, <c>../shared/motor.step</c>), so a folder moved whole keeps its files; absolute,
    /// with forward slashes, where they aren't, or the document has no folder yet (it hasn't been saved).
    /// </summary>
    public static string Kept(string fullPath, string? documentFolder)
    {
        var full = System.IO.Path.GetFullPath(fullPath);
        if (documentFolder is not null)
        {
            var relative = System.IO.Path.GetRelativePath(System.IO.Path.GetFullPath(documentFolder), full);
            if (!System.IO.Path.IsPathRooted(relative))
            {
                return relative.Replace('\\', '/');
            }
        }

        return full.Replace('\\', '/');
    }

    /// <summary>Where a kept path is on this machine: an absolute one as it is, a relative one from the document's folder;
    /// null where it is relative and the document has no folder.</summary>
    public static string? Resolve(string kept, string? documentFolder)
    {
        var native = kept.Replace('/', System.IO.Path.DirectorySeparatorChar);
        if (System.IO.Path.IsPathRooted(native))
        {
            return System.IO.Path.GetFullPath(native);
        }

        return documentFolder is null ? null : System.IO.Path.GetFullPath(System.IO.Path.Combine(documentFolder, native));
    }

    /// <summary>The most a document's files kept by path may hold together, read on opening it: 512 MB, two of the largest
    /// files Swarf imports, which a part's supplier files never approach. Each distinct file is read once however many
    /// nodes name it, so the bound is of what is held, not of how often it is named.</summary>
    public const long MaxDocumentBytes = 512L * 1024 * 1024;

    /// <summary>
    /// Whether a path names another machine or a device rather than a file of this one's (<c>\\host\share</c>,
    /// <c>//host/share</c>, <c>\\?\UNC\…</c>, <c>\\.\</c>, <c>\\?\</c>), judged by its text alone before any call to the
    /// file system, so merely naming one never makes a connection (on Windows, opening a UNC path sends the login's hash to
    /// that host). A drive letter, mapped or not, is the maker's own volume.
    /// </summary>
    public static bool IsNetworkOrDevice(string path)
    {
        var p = path.Trim();
        return p.StartsWith(@"\\", StringComparison.Ordinal) || p.StartsWith("//", StringComparison.Ordinal) ||
               p.StartsWith(@"\/", StringComparison.Ordinal) || p.StartsWith(@"/\", StringComparison.Ordinal) || IsAddress(p);
    }

    /// <summary>
    /// The schemes a path is refused for even without slashes after its colon (<c>https:x.png</c>), each because something
    /// on the way would take it for somewhere other than a file of this machine: .NET's <see cref="Uri"/>, the system's
    /// openers (macOS's open, Windows' shell, xdg-open) and a browser's file picker all read a known scheme and a colon as an
    /// address and go there over the network (<c>http</c>, <c>https</c>, <c>ftp</c>, <c>ftps</c>, <c>sftp</c>, <c>smb</c>,
    /// <c>cifs</c>, <c>nfs</c>, <c>afp</c>, <c>webdav</c>, <c>dav</c>, <c>davs</c>, <c>ws</c>, <c>wss</c>) or to this machine
    /// by a means other than its files (<c>file</c>, which a host name follows; <c>unc</c>). Windows' device names are
    /// refused as well (<c>CON:</c>, <c>NUL:</c>, <c>COM1:</c> and the like), which name a device, not a file, whatever
    /// follows. Any other word and a colon (<c>photo: front.png</c>, <c>a:b.png</c>, a drive letter) is a file's name.
    /// </summary>
    private static readonly HashSet<string> AddressSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "http", "https", "ftp", "ftps", "sftp", "smb", "cifs", "nfs", "afp", "webdav", "dav", "davs", "ws", "wss", "file", "unc",
    };

    private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "con", "nul", "prn", "aux", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9", "conin$", "conout$",
    };

    // An address rather than a file: a URL's form (any scheme followed by "://"), or one of the schemes or device names
    // above and a colon. A single letter and a colon is a drive (C:\x.png, D:relative.png), always this machine's.
    private static bool IsAddress(string p)
    {
        var colon = p.IndexOf(':', StringComparison.Ordinal);
        if (colon < 2)
        {
            return false;
        }

        var scheme = p[..colon];
        var isScheme = char.IsAsciiLetter(scheme[0]) && scheme.All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.');
        return isScheme && (p.AsSpan(colon).StartsWith("://") || AddressSchemes.Contains(scheme)) || DeviceNames.Contains(scheme);
    }

    /// <summary>
    /// A path with every link along it followed (each folder's and the file's own, up to 40 in all) and <c>..</c> collapsed:
    /// where it really is. Null where a link can't be followed (a loop, too many).
    /// </summary>
    public static string? RealPath(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        var hops = 0;
        while (true)
        {
            var root = System.IO.Path.GetPathRoot(full) ?? "";
            var parts = full[root.Length..].Split(System.IO.Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            var at = root;
            var changed = false;
            for (var i = 0; i < parts.Length; i++)
            {
                var next = System.IO.Path.Combine(at, parts[i]);
                FileSystemInfo info = Directory.Exists(next) ? new DirectoryInfo(next) : new FileInfo(next);
                if (info.Exists && info.LinkTarget is { } target)
                {
                    // A link's target is judged by its text before any call on it, as every path is: one to another computer
                    // or a device is never followed (on Windows, merely looking would connect).
                    if (++hops > 40 || IsNetworkOrDevice(target))
                    {
                        return null;
                    }

                    // The link's target, relative to the folder the link is in, with what follows it.
                    var resolved = System.IO.Path.GetFullPath(System.IO.Path.IsPathRooted(target) ? target : System.IO.Path.Combine(at, target));
                    full = System.IO.Path.GetFullPath(System.IO.Path.Combine([resolved, .. parts[(i + 1)..]]));
                    changed = true;
                    break;
                }

                at = next;
            }

            if (!changed)
            {
                return full;
            }
        }
    }

    /// <summary>
    /// The folders too wide to be a document's own (C28): where a document saved in one of them would have every file of
    /// an imported kind below it read without asking. The home folder, the system's temporary folder, and the user's
    /// Desktop, Documents and Downloads themselves (not their subfolders); a volume's root is judged by itself. Settable for
    /// tests.
    /// </summary>
    public static Func<IEnumerable<string>> WideFolders { get; set; } = () =>
    [
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        System.IO.Path.GetTempPath(),
    ];

    /// <summary>Whether a document's folder is too wide to read files inside it without asking (<see cref="WideFolders"/>).</summary>
    public static bool IsWide(string folder)
    {
        var real = RealPath(folder) ?? System.IO.Path.GetFullPath(folder);
        static string Trimmed(string p) => p.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        if (System.IO.Path.GetPathRoot(real) is { } root && string.Equals(Trimmed(root), Trimmed(real), Case))
        {
            return true;
        }

        return WideFolders().Where(w => !string.IsNullOrEmpty(w)).Any(w => string.Equals(Trimmed(RealPath(w) ?? System.IO.Path.GetFullPath(w)), Trimmed(real), Case));
    }

    // Names compared as the file system compares them: without case on a Mac and Windows, with it on Linux.
    private static StringComparison Case => OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>Whether a real path is inside a real folder (or one of its subfolders).</summary>
    public static bool IsInside(string realPath, string realFolder)
    {
        var folder = realFolder.TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
        return realPath.StartsWith(folder, Case);
    }

    /// <summary>
    /// What is at a path the maker chose (Import…, Choose file…, the command line's or a tool's import of a file it names):
    /// its bytes and their hash, or why not, in words a maker can act on. Read only where its real target (every link
    /// followed) is an ordinary, non-empty file whose own name is of a kind Swarf imports (<see cref="Kinds"/>), no larger
    /// than <see cref="MaxBytes"/>, and the path names no other machine or device (<see cref="IsNetworkOrDevice"/>). So a
    /// file named <c>secret.stl</c> that is a link to a key is never read.
    /// </summary>
    public static FileRead ReadAt(string fullPath, CancellationToken cancellationToken = default) => ReadAt(fullPath, false, null, cancellationToken);

    /// <summary>
    /// As <see cref="ReadAt(string, CancellationToken)"/>, and, where <paramref name="inFolderOnly"/> (opening a document),
    /// only where the real target is inside <paramref name="within"/>, the document's folder (none, for a document never
    /// saved: then nothing is inside); one outside isn't read, and says so (<see cref="FileRead.Outside"/>), unless the
    /// maker chose it (<paramref name="chosen"/>, by real path).
    /// </summary>
    public static FileRead ReadAt(string fullPath, bool inFolderOnly, string? within, CancellationToken cancellationToken, Func<string, bool>? chosen = null)
    {
        var name = NameOf(fullPath);
        if (IsNetworkOrDevice(fullPath))
        {
            return new FileRead(null, null, $"{fullPath} names another computer or a device, which Swarf never reads a file from.", fullPath);
        }

        if (OperationFor(name) is null)
        {
            return new FileRead(null, null, $"{name} isn't a kind of file Swarf imports ({KindsSaid}), so it isn't read.", fullPath);
        }

        try
        {
            if (Directory.Exists(fullPath))
            {
                return new FileRead(null, null, $"{fullPath} is a folder, not a file.", fullPath);
            }

            if (!File.Exists(fullPath) && new FileInfo(fullPath).LinkTarget is null)
            {
                return new FileRead(null, null, $"There is no file at {fullPath}.", fullPath);
            }

            // Where it really is: every link followed, so what is judged is what would be read.
            if (RealPath(fullPath) is not { } real || IsNetworkOrDevice(real))
            {
                return new FileRead(null, null, $"{fullPath} is a link that can't be followed to a file of this computer's, so it isn't read.", fullPath);
            }

            var target = new FileInfo(real);
            if (!target.Exists)
            {
                return new FileRead(null, null, $"{fullPath} is a link to {real}, which isn't there.", fullPath);
            }

            if (OperationFor(target.Name) != OperationFor(name))
            {
                return new FileRead(null, null, $"{fullPath} is a link to {target.Name}, which isn't a file of the same kind, so it isn't read.", fullPath);
            }

            if (inFolderOnly && !(within is not null && !IsWide(within) && RealPath(within) is { } folder && IsInside(real, folder)) && chosen?.Invoke(real) != true)
            {
                return new FileRead(null, null,
                    $"This document links to {fullPath}{(real != fullPath ? $" (really {real})" : "")}, outside its folder; Swarf hasn't read it.", fullPath)
                {
                    Outside = real,
                };
            }

            // A pipe, a socket or a device has no length (and opening a pipe waits for a writer): refused before it is
            // opened, as an empty file is, which holds nothing to import.
            if (target.Attributes.HasFlag(FileAttributes.Device) || target.Attributes.HasFlag(FileAttributes.Directory))
            {
                return new FileRead(null, null, $"{fullPath} isn't an ordinary file, so it isn't read.", fullPath);
            }

            if (target.Length == 0)
            {
                return new FileRead(null, null, $"{fullPath} is empty (or isn't an ordinary file), so there's nothing in it to import.", fullPath);
            }

            if (target.Length > MaxBytes)
            {
                return new FileRead(null, null, $"{name} is {FileValue.Bytes(target.Length)}, larger than the {FileValue.Bytes(MaxBytes)} Swarf imports.", fullPath);
            }

            using var stream = new FileStream(real, FileMode.Open, FileAccess.Read, FileShare.Read);
            var bytes = new byte[target.Length];
            var at = 0;
            while (at < bytes.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var n = stream.Read(bytes, at, Math.Min(1 << 20, bytes.Length - at));
                if (n == 0)
                {
                    break;
                }

                at += n;
            }

            // A file that grew while read is read only as far as it was long, and hashed as read.
            var read = at == bytes.Length ? bytes : bytes[..at];
            return new FileRead(read, Hash(read), null, fullPath) { Real = real };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new FileRead(null, null, $"{fullPath} couldn't be read: the system refused it ({e.GetType().Name.Replace("Exception", "", StringComparison.Ordinal)}).", fullPath);
        }
    }

    /// <summary>
    /// A document's files kept by path, read from beside it and held with them, so that its import nodes have their content:
    /// what a head does on opening a document, off the UI thread. The same graph where it has none.
    /// <list type="bullet">
    /// <item>Only files inside the document's folder (or a subfolder) are read without asking, judged on their real path; one
    /// outside is not read, and its node says so, with "Read it" (<see cref="FileRead.Outside"/>), unless
    /// <paramref name="chosen"/> says the maker chose it (remembered on this machine for this document, never in it).</item>
    /// <item>Each distinct file is read once, however many nodes name it, and the bytes shared; together they may hold at most
    /// <see cref="MaxDocumentBytes"/>, and a file past that isn't read, saying so.</item>
    /// <item>A suppressed node's file isn't read: it hands on nothing, so its content is never wanted until it is on.</item>
    /// <item>A document with no folder (never saved) reads nothing kept by a relative path.</item>
    /// </list>
    /// </summary>
    /// <param name="graph">The document.</param>
    /// <param name="documentFolder">Its folder; null where it has none (a new document, or the browser's).</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <param name="chosen">Whether the maker chose a file outside the folder, by its real path.</param>
    public static Graph Load(Graph graph, string? documentFolder, CancellationToken cancellationToken = default, Func<string, bool>? chosen = null)
    {
        var loaded = graph;
        var reads = new Dictionary<string, FileRead>(StringComparer.Ordinal);
        long total = 0;
        foreach (var node in Nodes(graph))
        {
            if (node.Suppressed)
            {
                continue;
            }

            foreach (var (parameter, argument) in node.Arguments)
            {
                if (argument is not Literal { Value: FileValue { Path: { } kept } file })
                {
                    continue;
                }

                cancellationToken.ThrowIfCancellationRequested();
                FileRead read;
                if (IsNetworkOrDevice(kept))
                {
                    read = new FileRead(null, null, $"{file.Name} is kept at {kept}, which names another computer or a device, which Swarf never reads a file from.", kept);
                }
                else if (Resolve(kept, documentFolder) is not { } where)
                {
                    read = new FileRead(null, null, $"{file.Name} is kept by a path relative to the document ({kept}), and the document hasn't been saved, so it has no folder to start from.", kept);
                }
                else if (reads.TryGetValue(where, out var known))
                {
                    read = known;
                }
                else
                {
                    read = ReadAt(where, inFolderOnly: true, documentFolder, cancellationToken, chosen);
                    if (read.Bytes is { } bytes)
                    {
                        // The same real file named by two paths is read once too.
                        var same = reads.Values.FirstOrDefault(r => r.Real is not null && r.Real == read.Real && r.Bytes is not null);
                        if (same is not null)
                        {
                            read = same with { Where = where };
                        }
                        else if (total + bytes.Length > MaxDocumentBytes)
                        {
                            read = new FileRead(null, null,
                                $"{file.Name} isn't read: with it, this document's files would hold more than the {FileValue.Bytes(MaxDocumentBytes)} Swarf reads for one document.", where);
                        }
                        else
                        {
                            total += bytes.Length;
                        }
                    }

                    reads[where] = read;
                }

                loaded = loaded.Replace(loaded[node.Id].WithArgument(parameter, new Literal(file with { Read = read })));
            }
        }

        return loaded;
    }

    /// <summary>Every file kept by path in a document, with the node that imports it.</summary>
    public static IEnumerable<(Node Node, string Parameter, FileValue File)> Files(Graph graph) =>
        Nodes(graph).SelectMany(n => n.Arguments.Where(a => a.Value is Literal { Value: FileValue }).Select(a => (n, a.Key, (FileValue)((Literal)a.Value).Value)));

    // Every node, in the graph's tree and in its functions' bodies, each before its blocks' nodes.
    private static IEnumerable<Node> Nodes(Graph graph) => graph.AllNodes().Concat(graph.Functions.SelectMany(f => Within(f.Body)));

    private static IEnumerable<Node> Within(IEnumerable<Node> nodes) =>
        nodes.SelectMany(n => n.Blocks.SelectMany(b => Within(b.Nodes)).Prepend(n));

    // ----- The two embedded forms (D19 as built)

    /// <summary>
    /// Whether content is kept as text lines (<c>"text"</c>), so a document holding it stays readable and its changes
    /// diff line by line: UTF-8, with no control character but a tab, a carriage return or a line feed, and no byte-order
    /// mark, so its lines joined are the very bytes. Otherwise it is kept as base64 (<c>"base64"</c>).
    /// </summary>
    public static bool IsText(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith("﻿"u8))
        {
            return false;
        }

        foreach (var b in bytes)
        {
            if (b < 0x20 && b is not (0x09 or 0x0A or 0x0D) || b == 0x7F)
            {
                return false;
            }
        }

        try
        {
            _ = new UTF8Encoding(false, throwOnInvalidBytes: true).GetCharCount(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    /// <summary>Text content as the document keeps it: one string a line, each with its own line ending (CR LF, LF or CR
    /// as the file has it), so the lines joined are the text exactly.</summary>
    public static IReadOnlyList<string> Lines(ReadOnlySpan<byte> bytes)
    {
        var text = Encoding.UTF8.GetString(bytes);
        var lines = new List<string>();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n' || text[i] == '\r' && (i + 1 == text.Length || text[i + 1] != '\n'))
            {
                lines.Add(text[start..(i + 1)]);
                start = i + 1;
            }
        }

        if (start < text.Length)
        {
            lines.Add(text[start..]);
        }

        return lines;
    }

    /// <summary>Binary content as the document keeps it: base64, 76 characters a line (MIME's), so a long one isn't a
    /// single line of the file.</summary>
    public static IReadOnlyList<string> Base64Lines(ReadOnlySpan<byte> bytes)
    {
        var all = Convert.ToBase64String(bytes);
        var lines = new List<string>((all.Length / 76) + 1);
        for (var i = 0; i < all.Length; i += 76)
        {
            lines.Add(all.Substring(i, Math.Min(76, all.Length - i)));
        }

        return lines;
    }
}

/// <summary>Why a file couldn't be brought in, in Swarf's words, with a code and what to try (D17).</summary>
public sealed class ImportException(string code, string message, string? tryThis) : Exception(Values.InWords.Plain(message))
{
    public string Code { get; } = code;

    public string? Try { get; } = Values.InWords.Plain(tryThis);

    /// <summary>The message and what to try as given, each length in them carried as a value (<see cref="Values.InWords"/>).</summary>
    public (string Words, string? Try) Carrying => (message, tryThis);

    /// <summary>The same with its words in a document's unit.</summary>
    public ImportException In(Values.NumberUnit unit) => unit == Values.NumberUnit.Millimetre ? this :
        new(Code, Values.InWords.In(message, unit), Values.InWords.In(tryThis, unit)) { Detail = Values.InWords.Detail(Detail, unit) };

    /// <summary>Swarf's own words for why (the message: never a parser's, which no import passes on).</summary>
    public string Words => Message;

    /// <summary>Kerf's own words, where its reader refused the file; shown after Swarf's, as every error's detail is.</summary>
    public string? Detail { get; init; }

    /// <summary>The whole of it as one line: the words, then what to try.</summary>
    public string Said => Try is null ? Message : $"{Message} {Try}";
}
