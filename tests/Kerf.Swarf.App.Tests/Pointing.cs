using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Clicking a control the way a maker does, through the pointer, on the control meant, and loudly if something else is
/// there. A point worked out from the layout is only where the control was: the pointer is hit-tested against what was
/// last drawn, after whatever work is waiting has run (the headless window runs it, and draws one frame, before each
/// press), so a scroll not yet drawn, or a rebuild in between, leaves something else under it. Here the control is drawn
/// where it is, the point is checked to be on it, and the press is checked to have reached it.
/// </summary>
internal static class Pointing
{
    /// <summary>Runs what's waiting, lays out and draws once.</summary>
    public static void Drawn(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// The point in the window, given in the control's own coordinates, once the control is scrolled into view and drawn
    /// there; fails, naming what is there instead, unless the pointer there reaches the control. Scrolling takes more than
    /// one frame to reach what's drawn (the scroll is arranged after the frame that asked for it), and frames otherwise
    /// come on the render timer, whenever it ticks: so they are drawn here until the control is under the point, never
    /// left to whether the timer happened to tick during a wait.
    /// </summary>
    public static Point On(Window window, Control control, Point within, string what)
    {
        control.BringIntoView();
        var point = default(Point);
        Visual? hit = null;
        for (var frame = 0; frame < 10; frame++)
        {
            Drawn(window);
            point = control.TranslatePoint(within, window) ?? throw new Xunit.Sdk.XunitException($"{what} isn't in the window.");
            hit = window.InputHitTest(point) as Visual;
            if (hit is not null && (ReferenceEquals(hit, control) || hit.GetVisualAncestors().Contains(control)))
            {
                return point;
            }
        }

        var there = hit is null ? "nothing" : string.Join(" in ", new[] { hit }.Concat(hit.GetVisualAncestors()).Take(4)
            .Select(v => v is Control { Name: { Length: > 0 } name } ? $"{v.GetType().Name} {name}" : v is TextBlock t ? $"TextBlock \"{t.Text}\"" : v.GetType().Name));
        throw new Xunit.Sdk.XunitException($"{what} isn't under the pointer at {point}: {there} is.");
    }

    /// <summary>Clicks a control, at <paramref name="within"/> or its middle, checking it is the one pressed.</summary>
    public static void Click(Window window, Control control, string what, Point? within = null)
    {
        var point = On(window, control, within ?? new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), what);
        window.MouseDown(point, MouseButton.Left);
        if (control is Button { IsPressed: false })
        {
            window.MouseUp(point, MouseButton.Left);
            throw new Xunit.Sdk.XunitException($"{what} wasn't pressed by a press on it at {point}.");
        }

        window.MouseUp(point, MouseButton.Left);
    }
}
