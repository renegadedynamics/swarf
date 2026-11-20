namespace Kerf.Swarf.App.Tests;

/// <summary>Drawings for the sketch tests, changed by line: checked out on Windows a drawing's lines end in "\r\n", so a
/// change written with "\n" would quietly change nothing there.</summary>
internal static class Drawings
{
    /// <summary>A drawing without its lines that start with these words.</summary>
    public static string Without(string drawing, string start) =>
        string.Join('\n', drawing.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => !l.Trim().StartsWith(start, StringComparison.Ordinal)));
}
