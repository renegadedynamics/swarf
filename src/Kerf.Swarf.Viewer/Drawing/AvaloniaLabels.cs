using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Kerf.Swarf.Viewer.Drawing;

/// <summary>
/// Draws the viewer's labels with Avalonia's own text rendering (Skia), which both heads have, so the labels use the
/// app's typeface (Inter, C16). All the labels share one size. Given a size in pixels, that's it, at the app's own weight:
/// the toolbar's and the lists' labels, drawn at exactly their size on screen, so they're as sharp as the app's text
/// (owner, 16 November 2026: they were blurry and heavy, stretched from cells of another size). Without one, the
/// largest at which the longest fits its cell, semi-bold: the view cube's face names, which turn with the cube.
/// </summary>
public static class AvaloniaLabels
{
    /// <summary>
    /// The app's typeface (C16), named: both heads register it (WithInterFont). The default family was the platform's,
    /// which in the browser fell back to a heavy, square font unlike the app's text (seen in the guide's screenshots).
    /// </summary>
    private static readonly FontFamily Inter = new("fonts:Inter#Inter, $Default");

    /// <summary>How wide text is drawn at a size in pixels, at the labels' weight, trailing spaces counted: where an entry
    /// box's caret and selection go (<see cref="EntryLayout.Measure"/>).</summary>
    public static double Measure(string text, double pixels) =>
        new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Inter, FontStyle.Normal, FontWeight.Medium),
                          pixels, Brushes.White).WidthIncludingTrailingWhitespace;

    /// <param name="left">Each label from its cell's left, not centred: the legend's lines, beside their swatches.</param>
    public static (byte[] Rgba, int Width, int Height) Draw(IReadOnlyList<string> labels, int cellWidth, int cellHeight, double? textPixels = null,
                                                            bool left = false)
    {
        var typeface = new Typeface(Inter, FontStyle.Normal, textPixels is null ? FontWeight.SemiBold : FontWeight.Medium);
        FormattedText Text(string s, double size) =>
            new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, Brushes.White);
        // Given a size, that size. Otherwise wide cells keep their text to a quarter of their width, and a small square
        // (a constraint's symbol) takes its height's worth. Either way it shrinks to fit the widest label below.
        var size = textPixels ?? (cellWidth >= cellHeight * 3 ? Math.Min(cellHeight * 0.55, cellWidth * 0.24) : cellHeight * 0.55);
        var widest = labels.Max(l => Text(l, size).Width);
        // Set from the left, the whole cell is the text's: it's shrunk only if it wouldn't fit at all.
        size *= Math.Min(1, cellWidth * (left ? 1 : 0.86) / Math.Max(widest, 1));

        var (width, height) = (cellWidth * labels.Count, cellHeight);
        using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        using (var context = bitmap.CreateDrawingContext())
        // Greyscale antialiasing, asked for: on a transparent bitmap the text is otherwise drawn without it, which only
        // showed once the labels were no longer shrunk (shrinking had averaged the jagged edges away).
        using (context.PushTextOptions(new TextOptions { TextRenderingMode = TextRenderingMode.Antialias }))
        using (context.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Antialias }))
        {
            for (var i = 0; i < labels.Count; i++)
            {
                var text = Text(labels[i], size);
                context.DrawText(text, new Point(i * cellWidth + (left ? 0 : (cellWidth - text.Width) / 2), (cellHeight - text.Height) / 2));
            }
        }

        var pixels = new byte[width * height * 4];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new Avalonia.PixelRect(0, 0, width, height), handle.AddrOfPinnedObject(), pixels.Length, width * 4);
        }
        finally
        {
            handle.Free();
        }

        // White, with the text's coverage as alpha: the shader only reads alpha. The alpha byte is fourth whether the
        // platform's bitmaps are BGRA or RGBA.
        for (var i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 1], pixels[i + 2]) = (255, 255, 255);
        }

        return (pixels, width, height);
    }
}
