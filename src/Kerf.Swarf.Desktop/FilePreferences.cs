using System.Text.Json;
using Kerf.Swarf.App;

namespace Kerf.Swarf.Desktop;

/// <summary>
/// The maker's preferences in a small JSON file of their own: preferences.json in Swarf's folder of the user's
/// application data (%LOCALAPPDATA%\Swarf on Windows, ~/.local/share/Swarf on Linux, ~/Library/Application Support/Swarf
/// on a Mac). A file that can't be read is set aside rather than lost, and the app carries on with none.
/// </summary>
internal sealed class FilePreferences : IPreferences
{
    private readonly string _file;
    private readonly Dictionary<string, string> _values;

    public FilePreferences()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Swarf");
        _file = Path.Combine(folder, "preferences.json");
        _values = Read(_file);
    }

    private static Dictionary<string, string> Read(string file)
    {
        try
        {
            if (File.Exists(file))
            {
                using var stream = File.OpenRead(file);
                using var document = JsonDocument.Parse(stream);
                return document.RootElement.EnumerateObject()
                    .Where(p => p.Value.ValueKind == JsonValueKind.String)
                    .ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal);
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Move(file, file + ".unreadable", overwrite: true);
            }
            catch (Exception m) when (m is IOException or UnauthorizedAccessException)
            {
                // Left where it is; it's read again next time.
            }
        }

        return new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public string? Get(string key) => _values.GetValueOrDefault(key);

    public void Set(string key, string value)
    {
        _values[key] = value;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            using var stream = File.Create(_file);
            using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
            writer.WriteStartObject();
            foreach (var (k, v) in _values.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                writer.WriteString(k, v);
            }

            writer.WriteEndObject();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Kept for this run only: a preference isn't worth stopping for.
        }
    }
}
