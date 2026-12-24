using System.Numerics;

namespace Kerf.Swarf.Viewer;

/// <summary>A button on the toolbar near the selection: the id the host hears back, and its label.</summary>
public sealed record ToolbarItem(string Id, string Label);

/// <summary>A line the host draws over the model in a colour of its own (a host command), such as a sketch's
/// geometry coloured by whether it's free. Drawn thick, like the selection, and not picked. Its weight and dashes are
/// the host's too, so what it means is never told by its colour alone (C16): a sketch's construction lines dashed, its
/// free lines lighter than those held.</summary>
public sealed record Mark(Vector3 From, Vector3 To, Vector3 Colour)
{
    /// <summary>How wide it's drawn, in device-independent pixels.</summary>
    public float Width { get; init; } = 3;

    /// <summary>How long its dashes are, in device-independent pixels; none for a solid line.</summary>
    public float Dash { get; init; }

    /// <summary>How far along its line (in the scene's units) its start is, so the dashes of a curve drawn in short
    /// segments run on from one segment to the next.</summary>
    public float Along { get; init; }
}

/// <summary>A short label the host pins to a point in the scene (a host command): a constraint's symbol, a dimension's
/// value. Its edge is in its colour; it stays the same size on screen, and isn't picked.</summary>
public sealed record Note(Vector3 At, string Text, Vector3 Colour)
{
    /// <summary>Whether it gives way: drawn beside its point, with a line to it, where at it it would cover another label or a
    /// handle (<see cref="ViewerSession.DrawnNotes"/>). Not a sketch's, which are dragged where they're drawn.</summary>
    public bool GivesWay { get; init; }
}

/// <summary>
/// Where a note is drawn: a pill centred on its point, a symbol in a small one and longer text in a wider one, on whole
/// pixels and drawn at exactly its size, so its text is as sharp as the toolbar's (#47). It was drawn three times too
/// big and shrunk, which left it soft. The host uses the same sizes to tell whether the pointer is on a note.
/// </summary>
public static class NoteLayout
{
    /// <summary>Sizes in device-independent pixels; the text is the app's small text (Tokens.TextSmall).</summary>
    public const float Height = 18, Narrow = 26, Wide = 110;

    /// <summary>The text's size, in device-independent pixels.</summary>
    public const double TextSize = 11;

    /// <summary>A note's width, in device-independent pixels: narrow for a symbol or a short number.</summary>
    public static float Width(string text) => text.Length <= 3 ? Narrow : Wide;

    /// <summary>A note's size in whole device pixels at a scale: the same for every note of its width, so they share
    /// one texture whose cells are exactly that size.</summary>
    public static (int Width, int Height) Size(string text, double scale) =>
        ((int)Math.Max(1, Math.Round(Width(text) * scale)), (int)Math.Max(1, Math.Round(Height * scale)));

    /// <summary>The pill of a note whose point is at a pixel, on whole pixels.</summary>
    public static PixelRect Rect(Vector2 at, string text, double scale)
    {
        var (w, h) = Size(text, scale);
        return new PixelRect(MathF.Round(at.X - w / 2f), MathF.Round(at.Y - h / 2f), w, h);
    }
}

/// <summary>A rectangle in device pixels, origin top left.</summary>
public readonly record struct PixelRect(float X, float Y, float Width, float Height)
{
    public bool Contains(double x, double y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
}

/// <summary>
/// The toolbar near the selection (vision.md, C17): a row of buttons the viewer draws itself beside what is picked,
/// offering what can be done to it. Placed just below and right of the picks' centre on screen, and kept inside the
/// view. Its buttons are as wide as its longest label needs (so none is shrunk to fit), and wrap onto more rows when
/// they're wider together than the view, as sketch mode's many constraints for two points can be.
/// </summary>
public static class Toolbar
{
    /// <summary>Sizes in device-independent pixels.</summary>
    public const float ButtonWidth = 92, ButtonHeight = 28, Gap = 4, Padding = 4, Offset = 20, Radius = 6, WidestButton = 180;

    /// <summary>About how wide a character of a button's label is, at the toolbar's text size, in device-independent
    /// pixels: a little generous, so a label is never shrunk to fit.</summary>
    public const float PerCharacter = 7.6f;

    /// <summary>The buttons' width for their labels: the usual width, or wider for a long label, up to a limit.</summary>
    public static float WidthFor(IEnumerable<string> labels) =>
        Math.Clamp(labels.Select(l => l.Length * PerCharacter + 16).DefaultIfEmpty(0).Max(), ButtonWidth, WidestButton);

    /// <summary>The bar and its buttons for <paramref name="count"/> buttons, near <paramref name="anchor"/> (pixels).</summary>
    public static (PixelRect Bar, PixelRect[] Buttons) Layout(Vector2 anchor, int count, int width, int height, double scale, float buttonWidth = ButtonWidth)
    {
        var s = (float)scale;
        // As many to a row as fit in the view, less a margin each side.
        var room = Math.Max(1, width - 8 * s - Padding * 2 * s);
        var perRow = Math.Max(1, Math.Min(count, (int)((room + Gap * s) / ((buttonWidth + Gap) * s))));
        var rows = Math.Max(1, (count + perRow - 1) / perRow);
        var barWidth = (Padding * 2 + perRow * buttonWidth + Math.Max(0, perRow - 1) * Gap) * s;
        var barHeight = (Padding * 2 + rows * ButtonHeight + Math.Max(0, rows - 1) * Gap) * s;
        var x = Math.Clamp(anchor.X + Offset * s, 4 * s, Math.Max(4 * s, width - barWidth - 4 * s));
        var y = Math.Clamp(anchor.Y + Offset * s, 4 * s, Math.Max(4 * s, height - barHeight - 4 * s));
        var buttons = new PixelRect[count];
        for (var i = 0; i < count; i++)
        {
            var (row, column) = (i / perRow, i % perRow);
            buttons[i] = new PixelRect(x + (Padding + column * (buttonWidth + Gap)) * s, y + (Padding + row * (ButtonHeight + Gap)) * s,
                                       buttonWidth * s, ButtonHeight * s);
        }

        return (new PixelRect(x, y, barWidth, barHeight), buttons);
    }
}
