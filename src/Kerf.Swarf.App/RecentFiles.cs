using System.Text;
using System.Text.Json;

namespace Kerf.Swarf.App;

/// <summary>
/// The files last opened or saved, most recent first, kept in the preferences as a JSON list of paths. Only where files
/// have paths (the desktop): the browser's files have none to open again by.
/// </summary>
public sealed class RecentFiles(IPreferences preferences)
{
    public const string Key = "recent";

    /// <summary>How many are kept.</summary>
    public const int Cap = 10;

    // A Mac's and Windows' disks don't tell "Bracket.swarf" from "bracket.swarf"; Linux's do.
    private static readonly StringComparer Paths = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    /// <summary>The files, most recent first.</summary>
    public IReadOnlyList<string> All => Read(preferences.Get(Key));

    /// <summary>A file opened or saved: first in the list, once, and the oldest beyond <see cref="Cap"/> dropped.</summary>
    public void Add(string path) => Write([Path.GetFullPath(path), .. All.Where(p => !Paths.Equals(p, Path.GetFullPath(path)))]);

    /// <summary>A file taken off the list (one that's no longer there, at the maker's word).</summary>
    public void Remove(string path) => Write([.. All.Where(p => !Paths.Equals(p, path))]);

    private void Write(IEnumerable<string> paths)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var p in paths.Take(Cap))
            {
                writer.WriteStringValue(p);
            }

            writer.WriteEndArray();
        }

        preferences.Set(Key, Encoding.UTF8.GetString(buffer.ToArray()));
    }

    private static string[] Read(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ? [.. document.RootElement.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).Distinct(Paths).Take(Cap)]
                : [];
        }
        catch (JsonException)
        {
            // Only a list of paths written by hand could be bad here (the preferences file itself is checked as it's
            // read); the list starts again, which loses nothing but shortcuts.
            return [];
        }
    }

    /// <summary>A folder as the maker would recognise it, short: the home folder as ~.</summary>
    public static string Folder(string path)
    {
        var folder = Path.GetDirectoryName(path) ?? "";
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var inHome = home.Length > 0 && (folder == home || folder.StartsWith(home + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        return inHome ? "~" + folder[home.Length..] : folder;
    }
}
