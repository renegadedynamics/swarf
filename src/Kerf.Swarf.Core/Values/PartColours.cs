using System.Globalization;

namespace Kerf.Swarf.Core.Values;

/// <summary>
/// The colours bodies are shown in, in turn (C17), as a file and the exported code write them, <c>#rrggbb</c>: the view's
/// own table (<c>BodyPalette</c>) to the nearest a file holds, which a test compares, so an assembly's part is the same colour in the view and in every file.
/// </summary>
public static class PartColours
{
    /// <summary>The colours, the first the plain face colour, so the first body looks as a lone one does.</summary>
    public static IReadOnlyList<string> All { get; } = ["#9eadc2", "#8cb894", "#d1b580", "#b299cc", "#80bdc2", "#d1999e", "#adb275", "#78808c"];

    /// <summary>The colour at a place, from 0, the table's in turn.</summary>
    public static string Of(int place) => All[place % All.Count];

    /// <summary>A colour's red, green and blue, each from 0 to 1; null for text that isn't one, which is # and six figures from
    /// 0 to 9 and a to f, and nothing else.</summary>
    public static (float Red, float Green, float Blue)? Read(string text)
    {
        if (text.Length != 7 || text[0] != '#' || !int.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
        {
            return null;
        }

        return ((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
    }
}
