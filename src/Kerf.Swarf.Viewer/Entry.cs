using System.Numerics;

namespace Kerf.Swarf.Viewer;

/// <summary>
/// A small box of text the viewer draws at a point of the scene (a host command): a dimension's value being typed over in
/// sketch mode, or a size typed while a shape is drawn. The viewer only draws it; the host has the keys and the text (Swarf
/// types into a real text box of its own, out of sight, and the viewer draws what it holds). It's drawn by the viewer, not
/// a text box over the view, because in the browser the view's canvas covers anything drawn on it (C17).
/// </summary>
/// <param name="At">The point it's drawn at, in the scene.</param>
/// <param name="Text">What's typed so far.</param>
/// <param name="Selected">Whether the whole text is selected, so the next key typed replaces it.</param>
public sealed record EntryBox(Vector3 At, string Text, bool Selected)
{
    /// <summary>Where the next key goes, as a count of characters from the start; the end when none is given.</summary>
    public int? Caret { get; init; }

    /// <summary>The part of the text selected, from and to as counts of characters, when it isn't all or none of it.</summary>
    public (int From, int To)? Selection { get; init; }

    /// <summary>A note under the box in the warning colour, for what's taken but worth a look (a size far bigger than the
    /// document's); none for none. A problem is said instead, where there is one.</summary>
    public string? Warning { get; init; }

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

    /// <summary>The text's size, in device-independent pixels: the app's small text, as notes have.</summary>
    public const double TextSize = NoteLayout.TextSize;

    /// <summary>
    /// How wide text is drawn at a size in pixels, in pixels: the typeface's own measure where the head gives one
    /// (<see cref="ViewerControls.NewSession"/>), so the caret and a selection inside the text land between the right
    /// characters; else a generous guess.
    /// </summary>
    public static Func<string, double, double> Measure { get; set; } = (text, pixels) => text.Length * pixels * 0.6;

    /// <summary>A part's width for its text, generous so it's never shrunk to fit, in device-independent pixels.</summary>
    public static float Width(string text) => MathF.Max(12, MathF.Max(text.Length * PerCharacter, (float)Measure(text, TextSize)) + 4);

    /// <summary>How far into the text a count of its characters reaches, in device pixels at a scale: where the caret goes.</summary>
    public static float Into(string text, int characters, double scale) =>
        characters <= 0 ? 0 : MathF.Round((float)Measure(text[..Math.Min(characters, text.Length)], TextSize * scale));

    /// <summary>The box's rectangle in device pixels, with its point at a pixel: centred on it, or from its offset.</summary>
    public static PixelRect Rect(EntryBox box, Vector2 at, double scale)
    {
        var s = (float)scale;
        var width = Padding * 2 + (box.Label is { } l ? Width(l) + Gap : 0) + Width(box.Text + "  ") + (box.Suffix is { } u ? Gap + Width(u) : 0);
        var (w, h) = (MathF.Round(width * s), MathF.Round(Height * s));
        return box.Offset is { } o
            ? new PixelRect(MathF.Round(at.X + o.X * s), MathF.Round(at.Y + o.Y * s - h / 2), w, h)
            : new PixelRect(MathF.Round(at.X - w / 2), MathF.Round(at.Y - h / 2), w, h);
    }

    /// <summary>The box's rectangle as it's drawn, in device pixels: <see cref="Rect"/> kept inside a view of a size, a few
    /// pixels from its edges.</summary>
    public static PixelRect Placed(EntryBox box, Vector2 at, double scale, double width, double height)
    {
        var px = (float)scale;
        var rect = Rect(box, at, scale);
        return rect with
        {
            X = MathF.Round(Math.Clamp(rect.X, 4 * px, Math.Max(4 * px, (float)width - rect.Width - 4 * px))),
            Y = MathF.Round(Math.Clamp(rect.Y, 4 * px, Math.Max(4 * px, (float)height - rect.Height - 4 * px))),
        };
    }

    /// <summary>Where the box's text starts, in device pixels across: after its padding and its label, as it's drawn.</summary>
    public static float TextStart(EntryBox box, PixelRect rect, double scale)
    {
        var px = (float)scale;
        var x = rect.X + MathF.Round(Padding * px);
        return MathF.Round(box.Label is { } label ? x + MathF.Round(Width(label) * px) + Gap * px : x);
    }

    /// <summary>The place between characters nearest a point across the box's text, as a count of characters: where a
    /// press there puts the caret. Before the text, its start; after it, its end.</summary>
    public static int CaretAt(EntryBox box, PixelRect rect, double x, double scale)
    {
        var start = TextStart(box, rect, scale);
        var text = box.Text;
        var best = 0;
        for (var i = 1; i <= text.Length; i++)
        {
            if (Math.Abs(start + Into(text, i, scale) - x) < Math.Abs(start + Into(text, best, scale) - x))
            {
                best = i;
            }
        }

        return best;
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
