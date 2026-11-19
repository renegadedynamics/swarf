using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Kerf.Swarf.App;

/// <summary>
/// Where recovery copies are kept (<see cref="Autosave"/>): files in a folder on the desktop
/// (<see cref="FileRecoveryStore"/>), the page's local storage in the browser. A copy is kept under a key, one for each
/// open document, which this run holds while it has the document open, so two windows or two documents never write over
/// each other's. A store deals only in text; <see cref="RecoveryCopy"/> says what's in it.
/// </summary>
public interface IRecoveryStore
{
    /// <summary>Where the copies are, in words for the maker ("in /Users/…/recovery", "in this browser").</summary>
    string Where { get; }

    /// <summary>
    /// The copies no running Swarf is keeping: those left by a run that ended without saving (a crash, a power cut).
    /// Each is held for this run from now on, so another Swarf starting meanwhile doesn't offer it too. A copy that
    /// can't be read comes back with the reason, not left out.
    /// </summary>
    IReadOnlyList<RecoveryEntry> TakeLeft();

    /// <summary>A key for a document whose copies go under <paramref name="baseKey"/>: that key unless it is held, by
    /// this run or another, or has a copy no one has answered for; then baseKey-2, baseKey-3 and so on. Held from now
    /// on.</summary>
    string Claim(string baseKey);

    /// <summary>Writes a key's copy, atomically: a write that fails part-way leaves the copy before it.</summary>
    void Write(string key, string content);

    /// <summary>Removes a key's copy, if it has one, and lets go of the key.</summary>
    void Remove(string key);
}

/// <summary>A copy left from an earlier run: its text, or why it couldn't be read.</summary>
public sealed record RecoveryEntry(string Key, string? Content, string? Problem = null);

/// <summary>
/// What a recovery copy holds: the graph as its file would be, the document's name and where its file is, when it was
/// written, and a fingerprint of the file as Swarf last read or wrote it, so a copy offered back can say whether the
/// file has changed on disk since.
/// </summary>
public sealed record RecoveryCopy(string Graph, string? FileName, string? Path, DateTimeOffset? Changed, string? OriginalSha256)
{
    private const int Format = 1;

    public string ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("format", Format);
            Optional(writer, "name", FileName);
            Optional(writer, "path", Path);
            Optional(writer, "changed", Changed?.ToString("O", CultureInfo.InvariantCulture));
            Optional(writer, "original-sha256", OriginalSha256);
            writer.WriteString("graph", Graph);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static void Optional(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }

    /// <summary>Reads a copy; a <see cref="FormatException"/> says why one can't be.</summary>
    public static RecoveryCopy FromJson(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.Number)
            {
                throw new FormatException("it isn't a recovery copy");
            }

            if (format.GetInt32() != Format)
            {
                throw new FormatException($"it was written by another version of Swarf (recovery format {format.GetInt32()})");
            }

            string? Text(string name) => root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
            var graph = Text("graph") ?? throw new FormatException("it has no graph in it");
            DateTimeOffset? changed = Text("changed") is { } c && DateTimeOffset.TryParse(c, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
            return new RecoveryCopy(graph, Text("name"), Text("path"), changed, Text("original-sha256"));
        }
        catch (JsonException e)
        {
            throw new FormatException($"it isn't valid JSON ({e.Message})", e);
        }
    }

    /// <summary>The fingerprint of a file's text, as <see cref="OriginalSha256"/> holds it.</summary>
    public static string Fingerprint(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>
    /// The key a document's copies go under: "untitled" for one with no file, else the file's name with a short
    /// fingerprint of its whole path, so two files of one name in different folders don't share a copy, and the folder
    /// still shows which file a copy belongs to.
    /// </summary>
    public static string BaseKey(string? path)
    {
        if (path is null)
        {
            return "untitled";
        }

        var stem = new string([.. System.IO.Path.GetFileNameWithoutExtension(path).Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_').Take(40)]);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..8];
        return $"{(stem.Length == 0 ? "graph" : stem)}-{hash}";
    }
}
