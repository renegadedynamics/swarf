using System.Numerics;

namespace Kerf.Swarf.Viewer;

/// <summary>A button on the toolbar near the selection: the id the host hears back, and its label.</summary>
public sealed record ToolbarItem(string Id, string Label);

/// <summary>A line the host draws over the model in a colour of its own (a host command), such as a constrained sketch's
/// geometry coloured by whether it's free. Drawn thick, like the selection, and not picked.</summary>
public sealed record Mark(Vector3 From, Vector3 To, Vector3 Colour);

/// <summary>A short label the host pins to a point in the scene (a host command): a constraint's symbol, a dimension's
/// value. Its edge is in its colour; it stays the same size on screen, and isn't picked.</summary>
public sealed record Note(Vector3 At, string Text, Vector3 Colour);

/// <summary>A rectangle in device pixels, origin top left.</summary>
public readonly record struct PixelRect(float X, float Y, float Width, float Height)
{
    public bool Contains(double x, double y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
}

/// <summary>
/// The toolbar near the selection (vision.md, C17): a row of buttons the viewer draws itself beside what is picked,
/// offering what can be done to it. Placed just below and right of the picks' centre on screen, and kept inside the
/// view.
/// </summary>
public static class Toolbar
{
    /// <summary>Sizes in device-independent pixels.</summary>
    public const float ButtonWidth = 92, ButtonHeight = 28, Gap = 4, Padding = 4, Offset = 20, Radius = 6;

    /// <summary>The bar and its buttons for <paramref name="count"/> buttons, near <paramref name="anchor"/> (pixels).</summary>
    public static (PixelRect Bar, PixelRect[] Buttons) Layout(Vector2 anchor, int count, int width, int height, double scale)
    {
        var s = (float)scale;
        var barWidth = (Padding * 2 + count * ButtonWidth + Math.Max(0, count - 1) * Gap) * s;
        var barHeight = (Padding * 2 + ButtonHeight) * s;
        var x = Math.Clamp(anchor.X + Offset * s, 4 * s, Math.Max(4 * s, width - barWidth - 4 * s));
        var y = Math.Clamp(anchor.Y + Offset * s, 4 * s, Math.Max(4 * s, height - barHeight - 4 * s));
        var buttons = new PixelRect[count];
        for (var i = 0; i < count; i++)
        {
            buttons[i] = new PixelRect(x + (Padding + i * (ButtonWidth + Gap)) * s, y + Padding * s, ButtonWidth * s, ButtonHeight * s);
        }

        return (new PixelRect(x, y, barWidth, barHeight), buttons);
    }
}
