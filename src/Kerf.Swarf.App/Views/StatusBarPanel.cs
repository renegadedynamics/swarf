using Avalonia;
using Avalonia.Controls;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The view's status line: the problems' count, the sentence saying what's shown, and the view's options. All on one
/// line when the sentence fits there whole; otherwise the count and the sentence on a line of their own above the
/// options, so the sentence reads as a sentence rather than three or four squeezed lines, and the options get the whole
/// width (wrapping, right-aligned, only if even that isn't enough). Nothing is hidden either way.
/// </summary>
/// <remarks>Its children, in order: the count, the sentence (a wrapping text block), the options.</remarks>
public sealed class StatusBarPanel : Panel
{
    /// <summary>The gap between the sentence and the options on one line, and between the two lines.</summary>
    private const double Gap = Tokens.SpaceS;

    /// <summary>Whether the sentence has a line of its own (for tests).</summary>
    public bool Stacked { get; private set; }

    private (Control Count, Control Status, Control Options) Parts => (Children[0], Children[1], Children[2]);

    protected override Size MeasureOverride(Size available)
    {
        var (count, status, options) = Parts;
        var width = double.IsInfinity(available.Width) ? double.MaxValue : available.Width;
        count.Measure(Size.Infinity);
        options.Measure(Size.Infinity);
        status.Measure(Size.Infinity); // its width on one line
        var oneLine = count.DesiredSize.Width + status.DesiredSize.Width + Gap + options.DesiredSize.Width;
        Stacked = oneLine > width;
        if (!Stacked)
        {
            status.Measure(new Size(Math.Max(0, width - count.DesiredSize.Width - Gap - options.DesiredSize.Width), double.PositiveInfinity));
            var height = Math.Max(count.DesiredSize.Height, Math.Max(status.DesiredSize.Height, options.DesiredSize.Height));
            return new Size(Math.Min(width, oneLine), height);
        }

        status.Measure(new Size(Math.Max(0, width - count.DesiredSize.Width), double.PositiveInfinity));
        options.Measure(new Size(width, double.PositiveInfinity));
        var top = Math.Max(count.DesiredSize.Height, status.DesiredSize.Height);
        return new Size(width, top + Gap / 2 + options.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (count, status, options) = Parts;
        if (!Stacked)
        {
            var height = final.Height;
            count.Arrange(Centred(0, count.DesiredSize, height, 0));
            var room = Math.Max(0, final.Width - count.DesiredSize.Width - Gap - options.DesiredSize.Width);
            status.Arrange(Centred(count.DesiredSize.Width, new Size(room, status.DesiredSize.Height), height, 0));
            options.Arrange(Centred(final.Width - options.DesiredSize.Width, options.DesiredSize, height, 0));
            return final;
        }

        var top = Math.Max(count.DesiredSize.Height, status.DesiredSize.Height);
        count.Arrange(Centred(0, count.DesiredSize, top, 0));
        status.Arrange(Centred(count.DesiredSize.Width, new Size(Math.Max(0, final.Width - count.DesiredSize.Width), status.DesiredSize.Height), top, 0));
        // The options across the whole width, so a WrapPanel's items keep to the right as they do on one line.
        options.Arrange(new Rect(0, top + Gap / 2, final.Width, options.DesiredSize.Height));
        return final;
    }

    // A child's rectangle, so wide, at x, centred in a line so high starting at y.
    private static Rect Centred(double x, Size size, double height, double y) =>
        new(x, y + Math.Max(0, (height - size.Height) / 2), size.Width, size.Height);
}
