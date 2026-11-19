using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Kerf.Swarf.App;

/// <summary>
/// The maker's preferences in a small JSON file of their own: preferences.json in Swarf's folder of the user's
/// application data (%LOCALAPPDATA%\Swarf on Windows, ~/.local/share/Swarf on Linux, ~/Library/Application Support/Swarf
/// on a Mac). It's written whole, atomically (<see cref="AtomicFile"/>), so a crash can't leave it half-written. A file
/// that can't be read is moved aside, not lost, and Swarf starts with the defaults and says so (<see cref="Problem"/>).
/// </summary>
public sealed class FilePreferences : IPreferences
{
    private readonly string _file;
    private readonly Dictionary<string, string> _values;
    private bool _toldWriteFailed;

    /// <param name="folder">Swarf's folder of the user's application data; tests give a temporary one.</param>
    public FilePreferences(string folder)
    {
        _file = Path.Combine(folder, "preferences.json");
        (_values, Problem) = Read(_file);
    }

    /// <summary>Where the preferences are kept.</summary>
    public string FilePath => _file;

    /// <summary>What went wrong reading the preferences as Swarf started, for the maker to be told once; null if
    /// nothing did.</summary>
    public string? Problem { get; }

    /// <summary>Told, once a run, if the preferences can't be written: they then last for this run only.</summary>
    public Action<string>? Report { get; set; }

    private static (Dictionary<string, string>, string?) Read(string file)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(file))
        {
            return (values, null);
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(file));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("it isn't a JSON object");
            }

            foreach (var p in document.RootElement.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String))
            {
                values[p.Name] = p.Value.GetString()!;
            }

            return (values, null);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Kept aside under a name of its own, so a second bad file doesn't replace the first, for the maker (or a
            // bug report) to look at.
            var aside = Path.Combine(Path.GetDirectoryName(file)!,
                $"preferences.unreadable-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.json");
            string where;
            try
            {
                File.Move(file, aside, overwrite: true);
                where = $"It has been kept as {aside}.";
            }
            catch (Exception m) when (m is IOException or UnauthorizedAccessException)
            {
                where = $"It couldn't be moved aside ({m.Message}), so it's still at {file}, and will be replaced when a preference changes.";
            }

            return (values, $"Swarf's preferences couldn't be read ({e.Message}), so it has started with the defaults. {where}");
        }
    }

    public string? Get(string key) => _values.GetValueOrDefault(key);

    public void Set(string key, string value)
    {
        if (_values.TryGetValue(key, out var was) && was == value)
        {
            return;
        }

        _values[key] = value;
        try
        {
            AtomicFile.Write(_file, Json(_values));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Kept for this run: a preference isn't worth stopping for, but the maker is told it won't last, once.
            if (!_toldWriteFailed)
            {
                _toldWriteFailed = true;
                Report?.Invoke($"Swarf's preferences couldn't be saved to {_file} ({e.Message}), so changes to them last until Swarf closes.");
            }
        }
    }

    private static string Json(Dictionary<string, string> values)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            foreach (var (k, v) in values.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                writer.WriteString(k, v);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
