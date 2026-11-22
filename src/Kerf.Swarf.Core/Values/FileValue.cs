using System.Globalization;

namespace Kerf.Swarf.Core.Values;

/// <summary>
/// A file brought in (D19 of docs/format-4.md): the <c>file</c> argument of an import node, written in as a literal. It is
/// kept one of two ways. <b>By path</b>: where it is, relative to the document's folder where the document has one, with
/// the hash and size of what was brought in; its content is read by the head that opens the document
/// (<see cref="Imports.ImportFiles.Load"/>) into <see cref="Read"/>, never by the evaluator, which reads no disk (C12), and
/// never written to the file. <b>Embedded</b>: the content itself, in the file, the only form the browser can keep and the
/// one that lets a document travel alone.
/// <para>
/// Equal to another that names the same content the same way (by its hash, not its bytes, which the hash stands for), as
/// read the same: so the evaluator's cache parses a file once per content, and a file changed on disk is a new value.
/// </para>
/// </summary>
/// <param name="Name">The file's own name, as the maker knows it: <c>motor.step</c>.</param>
/// <param name="Hash">What was brought in, <c>sha256:</c> and 64 hexadecimal digits.</param>
/// <param name="Size">Its size in bytes.</param>
public sealed record FileValue(string Name, string Hash, long Size) : Value
{
    /// <summary>Where it is, for a file kept by path: relative to the document's folder with forward slashes
    /// (<c>parts/motor.step</c>), or absolute where it isn't under it or the document has no folder. Null when embedded.</summary>
    public string? Path { get; init; }

    /// <summary>The content itself, for an embedded file; null for one kept by path. Checked against <see cref="Hash"/>
    /// when read from a file, so the two can't disagree.</summary>
    public ReadOnlyMemory<byte>? Embedded { get; init; }

    /// <summary>For a file kept by path: what was found there when the document was opened (or the file brought in or taken
    /// anew); null where nothing has looked yet, as in a document read but not opened by a head.</summary>
    public FileRead? Read { get; init; }

    public override ValueKind Kind => ValueKind.File;

    /// <summary>Whether its content is in the document.</summary>
    public bool IsEmbedded => Embedded is not null;

    /// <summary>The content to import: the embedded bytes, or those read from its path; null where there are none.</summary>
    public ReadOnlyMemory<byte>? Content => Embedded ?? Read?.Bytes;

    /// <summary>Whether the file at its path is no longer what was brought in: read, but with another hash.</summary>
    public bool Changed => Read is { Bytes: not null, Hash: { } now } && now != Hash;

    public override string Summary =>
        $"{Name}, {Bytes(Size)}{(IsEmbedded ? ", in the document" : Read is { Bytes: null } ? ", missing" : Changed ? ", changed since brought in" : "")}";

    /// <summary>A size in bytes as a maker reads it: 812 bytes, 48 KB, 3.2 MB.</summary>
    public static string Bytes(long size) => size switch
    {
        1 => "1 byte",
        < 1024 => $"{size} bytes",
        < 1024 * 1024 => $"{(size / 1024.0).ToString("0.#", CultureInfo.InvariantCulture)} KB",
        _ => $"{(size / (1024.0 * 1024)).ToString("0.#", CultureInfo.InvariantCulture)} MB",
    };

    public bool Equals(FileValue? other) =>
        other is not null && Name == other.Name && Hash == other.Hash && Size == other.Size && Path == other.Path && IsEmbedded == other.IsEmbedded &&
        Read?.Hash == other.Read?.Hash && Read?.Problem == other.Read?.Problem && Read?.Outside == other.Read?.Outside && (Read is null) == (other.Read is null);

    public override int GetHashCode() => HashCode.Combine(Name, Hash, Size, Path, IsEmbedded, Read?.Hash, Read?.Problem);
}

/// <summary>
/// What was found at a file's path (<see cref="FileValue.Read"/>): its bytes and their hash, or why there are none (it
/// isn't there, it is too large, it isn't an ordinary file), in Swarf's words, with where it was looked for.
/// </summary>
/// <param name="Bytes">The content, or null where it couldn't be read.</param>
/// <param name="Hash">The content's hash, or null where it couldn't be read.</param>
/// <param name="Problem">Why it couldn't be read, or null.</param>
/// <param name="Where">Where it was looked for: the full path.</param>
public sealed record FileRead(ReadOnlyMemory<byte>? Bytes, string? Hash, string? Problem, string Where)
{
    /// <summary>Where it really is, every link followed, where it was read.</summary>
    public string? Real { get; init; }

    /// <summary>Where it isn't read only because it is outside the document's folder and the maker hasn't chosen it: its
    /// real path, which "Read it" chooses. Null otherwise.</summary>
    public string? Outside { get; init; }
}
