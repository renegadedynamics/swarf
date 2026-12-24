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

    /// <summary>
    /// The symbols drawn as lines rather than as text: perpendicular (⊥) and parallel (∥), which the app's typeface hasn't
    /// got, and the browser has no other, so as text they'd be empty boxes there. Drawn here, with Avalonia's own lines,
    /// they're the same in both heads. Only the viewer's labels can have them (a constraint's symbol on the sketch, the
    /// toolbar, the preview's words); text the app shows in its own controls can't.
    /// </summary>
    public static IReadOnlySet<char> DrawnSymbols { get; } = new HashSet<char> { '⊥', '∥' };

    // How wide a drawn symbol is, in ems, about a capital's width.
    private const double SymbolWidth = 0.72;

    // A label's width at a size: its text runs as the typeface sets them, and each drawn symbol its own width.
    private static double Width(string label, double size, Func<string, double, FormattedText> text) =>
        Runs(label).Sum(r => r.Symbol is null ? text(r.Text, size).WidthIncludingTrailingWhitespace : SymbolWidth * size);

    // A label in runs of text and drawn symbols, in order.
    private static IEnumerable<(string Text, char? Symbol)> Runs(string label)
    {
        var start = 0;
        for (var i = 0; i < label.Length; i++)
        {
            if (DrawnSymbols.Contains(label[i]))
            {
                if (i > start)
                {
                    yield return (label[start..i], null);
                }

                yield return ("", label[i]);
                start = i + 1;
            }
        }

        if (start < label.Length)
        {
            yield return (label[start..], null);
        }
    }

    // One label in its cell, centred or from the left: its text as the typeface sets it, its drawn symbols as lines from
    // the baseline to a capital's height, a stroke as heavy as the text's.
    private static void Label(DrawingContext context, string label, double size, Func<string, double, FormattedText> text, double cell, double cellWidth,
                              double cellHeight, bool left)
    {
        var sample = text("H", size);
        var y = (cellHeight - sample.Height) / 2;
        var x = cell + (left ? 0 : (cellWidth - Width(label, size, text)) / 2);
        var baseline = y + sample.Baseline;
        var top = baseline - 0.72 * size;
        var pen = new Pen(Brushes.White, Math.Max(1, size * 0.12), lineCap: PenLineCap.Flat);
        foreach (var (run, symbol) in Runs(label))
        {
            if (symbol is null)
            {
                var formatted = text(run, size);
                context.DrawText(formatted, new Point(x, y));
                x += formatted.WidthIncludingTrailingWhitespace;
                continue;
            }

            var w = SymbolWidth * size;
            if (symbol == '⊥')
            {
                context.DrawLine(pen, new Point(x + w / 2, top), new Point(x + w / 2, baseline));
                context.DrawLine(pen, new Point(x + w * 0.12, baseline), new Point(x + w * 0.88, baseline));
            }
            else
            {
                // Two upright strokes, a little apart, as the sign is set in mathematics.
                context.DrawLine(pen, new Point(x + w * 0.32, top), new Point(x + w * 0.32, baseline));
                context.DrawLine(pen, new Point(x + w * 0.68, top), new Point(x + w * 0.68, baseline));
            }

            x += w;
        }
    }

    /// <summary>How wide text is drawn at a size in pixels, at the labels' weight, trailing spaces counted: where an entry
    /// box's caret and selection go (<see cref="EntryLayout.Measure"/>).</summary>
    public static double Measure(string text, double pixels) =>
        new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Inter, FontStyle.Normal, FontWeight.Medium),
                          pixels, Brushes.White).WidthIncludingTrailingWhitespace;

    /// <summary>What reads a label last before it is drawn (the app's: a length in it no one wrote in a unit), or null.</summary>
    public static Func<string, string>? Reads { get; set; }

    /// <param name="left">Each label from its cell's left, not centred: the legend's lines, beside their swatches.</param>
    public static (byte[] Rgba, int Width, int Height) Draw(IReadOnlyList<string> labels, int cellWidth, int cellHeight, double? textPixels = null,
                                                            bool left = false)
    {
        labels = Reads is { } reads ? [.. labels.Select(reads)] : labels;
        var typeface = new Typeface(Inter, FontStyle.Normal, textPixels is null ? FontWeight.SemiBold : FontWeight.Medium);
        FormattedText Text(string s, double size) =>
            new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, Brushes.White);
        // Given a size, that size. Otherwise wide cells keep their text to a quarter of their width, and a small square
        // (a constraint's symbol) takes its height's worth. Either way it shrinks to fit the widest label below.
        var size = textPixels ?? (cellWidth >= cellHeight * 3 ? Math.Min(cellHeight * 0.55, cellWidth * 0.24) : cellHeight * 0.55);
        var widest = labels.Max(l => Width(l, size, Text));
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
                Label(context, labels[i], size, Text, i * cellWidth, cellWidth, cellHeight, left);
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
