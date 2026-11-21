namespace Kerf.Swarf.Assist.Tests;

/// <summary>The settings every file holds (D16, D18 of docs/format-4.md): its unit, and what its exports are made to. A
/// file written by hand for a test holds them too, as a file without them is refused.</summary>
internal static class FileSettings
{
    public const string Json =
        """ "settings": { "units": { "length": "mm" }, "export": { "tolerance": { "number": 0.02, "unit": "mm" }, "angle": { "number": 15, "unit": "deg" } } }, """;

    /// <summary>What a test puts before a file's nodes, with the settings unless it gives its own.</summary>
    public static string Or(string more) => more.Contains("\"settings\"", StringComparison.Ordinal) ? more : Json + more;
}
