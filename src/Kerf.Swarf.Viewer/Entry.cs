using System.Numerics;

namespace Kerf.Swarf.Viewer;

/// <summary>
/// A small box of text the viewer draws at a point of the scene (a host command): a dimension's value being typed over in
/// sketch mode, or a size typed while a shape is drawn. The viewer only draws it; the host has the keys and the text.
/// It's the viewer's own, not a text box over the view, because in the browser the view's canvas covers anything drawn
/// on it (C17), and the browser's view can't take the keyboard's focus as the desktop's can.
/// </summary>
/// <param name="At">The point it's drawn at, in the scene.</param>
/// <param name="Text">What's typed so far.</param>
/// <param name="Selected">Whether the whole text is selected, so the next key typed replaces it.</param>
public sealed record EntryBox(Vector3 At, string Text, bool Selected)
{
    /// <summary>What's being typed, in a few words before the text, muted ("Length"); none for no label.</summary>
    public string? Label { get; init; }

    /// <summary>The unit a bare number is in, after the text, muted ("mm"); none for none.</summary>
    public string? Suffix { get; init; }

    /// <summary>Why what was typed can't be taken, under the box in the error colour; none while there's no problem.</summary>
    public string? Problem { get; init; }

    /// <summary>How far from the point on screen the box's middle left edge is, in device-independent pixels: beside the
    /// pointer for a size being typed, so it doesn't hide what's drawn; none to centre it on the point.</summary>
    public Vector2? Offset { get; init; }
}

/// <summary>Where an entry box goes on screen, shared by the drawing and by tests.</summary>
public static class EntryLayout
{
    /// <summary>Sizes in device-independent pixels; the text is the app's small text, as notes have.</summary>
    public const float Height = 22, Padding = 6, Gap = 4, PerCharacter = 6.8f, ProblemLine = 17, ProblemWidth = 300;

    /// <summary>A part's width for its text, generous so it's never shrunk to fit, in device-independent pixels.</summary>
    public static float Width(string text) => MathF.Max(12, text.Length * PerCharacter + 4);

    /// <summary>The box's rectangle in device pixels, with its point at a pixel: centred on it, or from its offset.</summary>
    public static PixelRect Rect(EntryBox box, Vector2 at, double scale)
    {
        var s = (float)scale;
        var width = Padding * 2 + (box.Label is { } l ? Width(l) + Gap : 0) + Width(box.Text + " ") + (box.Suffix is { } u ? Gap + Width(u) : 0);
        var (w, h) = (MathF.Round(width * s), MathF.Round(Height * s));
        return box.Offset is { } o
            ? new PixelRect(MathF.Round(at.X + o.X * s), MathF.Round(at.Y + o.Y * s - h / 2), w, h)
            : new PixelRect(MathF.Round(at.X - w / 2), MathF.Round(at.Y - h / 2), w, h);
    }

    /// <summary>A problem's words in lines of about so many characters, broken between words.</summary>
    public static List<string> Lines(string text, int most)
    {
        var lines = new List<string>();
        var current = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var joined = current.Length == 0 ? word : current + " " + word;
            if (joined.Length > most && current.Length > 0)
            {
                lines.Add(current);
                current = word;
            }
            else
            {
                current = joined;
            }
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        return lines;
    }
}
