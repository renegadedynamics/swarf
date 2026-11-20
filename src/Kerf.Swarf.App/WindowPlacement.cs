using System.Globalization;
using Avalonia;
using Avalonia.Controls;

namespace Kerf.Swarf.App;

/// <summary>
/// Where the desktop's window was, kept in the preferences as Swarf closes and put back as it starts: its position (in
/// the screen's pixels), its size (in Avalonia's units) when not maximised, and whether it was maximised. Put back only
/// if it still fits a connected screen, so a window last on a screen since unplugged doesn't open out of sight.
/// </summary>
public sealed record WindowPlacement(int X, int Y, double Width, double Height, bool Maximised)
{
    public const string Key = "window";

    public string Format() => string.Create(CultureInfo.InvariantCulture, $"{X},{Y},{Width},{Height},{(Maximised ? "maximised" : "normal")}");

    public static WindowPlacement? Parse(string? text)
    {
        var parts = text?.Split(',') ?? [];
        return parts.Length == 5
               && int.TryParse(parts[0], CultureInfo.InvariantCulture, out var x) && int.TryParse(parts[1], CultureInfo.InvariantCulture, out var y)
               && double.TryParse(parts[2], CultureInfo.InvariantCulture, out var w) && double.TryParse(parts[3], CultureInfo.InvariantCulture, out var h)
               && w >= 200 && h >= 200 && parts[4] is "maximised" or "normal"
            ? new WindowPlacement(x, y, w, h, parts[4] == "maximised")
            : null;
    }

    /// <summary>Whether the window, at a screen scaling, lies wholly within one of the screens' working areas.</summary>
    public bool Fits(IEnumerable<PixelRect> workingAreas, double scaling)
    {
        var bounds = new PixelRect(new PixelPoint(X, Y), PixelSize.FromSize(new Size(Width, Height), scaling));
        return workingAreas.Any(area => area.Contains(bounds));
    }

    /// <summary>Puts a window, not yet shown, where the preferences say it was, if that still fits a screen.</summary>
    public static void Restore(Window window, IPreferences? preferences)
    {
        if (Parse(preferences?.Get(Key)) is not { } placement)
        {
            return;
        }

        var screens = window.Screens.All;
        var scaling = screens.FirstOrDefault(s => s.WorkingArea.Contains(new PixelPoint(placement.X, placement.Y)))?.Scaling ?? 1;
        if (!placement.Fits(screens.Select(s => s.WorkingArea), scaling))
        {
            return; // Avalonia's own placement instead
        }

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Position = new PixelPoint(placement.X, placement.Y);
        (window.Width, window.Height) = (placement.Width, placement.Height);
        if (placement.Maximised)
        {
            window.WindowState = WindowState.Maximized;
        }
    }

    /// <summary>
    /// Keeps track of a window's place while it's neither maximised nor minimised, so a maximised window remembers the
    /// size it comes back to; and keeps it in the preferences as the window closes.
    /// </summary>
    public static void Remember(Window window, Func<IPreferences?> preferences)
    {
        var normal = new WindowPlacement(window.Position.X, window.Position.Y, window.Width, window.Height, false);
        void Track()
        {
            if (window.WindowState == WindowState.Normal && window.IsVisible)
            {
                normal = new WindowPlacement(window.Position.X, window.Position.Y, window.ClientSize.Width, window.ClientSize.Height, false);
            }
        }

        window.PositionChanged += (_, _) => Track();
        window.Resized += (_, _) => Track();
        window.Opened += (_, _) => Track();
        window.Closing += (_, e) =>
        {
            if (!e.Cancel)
            {
                Track();
                preferences()?.Set(Key, (normal with { Maximised = window.WindowState == WindowState.Maximized }).Format());
            }
        };
    }
}
