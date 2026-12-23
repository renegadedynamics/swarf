using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The click that asks for a menu on a control of the app's own (C15; the clicks settled by the owner, 24 November 2026): a right-click, or, on a Mac, Ctrl with
/// the main button (its platform's right-click; Cmd+click stays the graph's add-or-take-away). The press is the menu's
/// alone, taken before the control's own handlers see it (a row's select, a button's press), and the menu is asked for
/// on the release, as the view's is: what it selects first (a row not selected) is done then too, as a press that
/// rebuilt the rows would leave the release to a row that never saw the press.
/// </summary>
internal static class MenuClicks
{
    /// <summary>Whether a press with these keys is the platform's right-click with the main button: Ctrl on a Mac.</summary>
    public static bool IsMacMenuClick(KeyModifiers keys) => Ui.CommandIsCmd && keys.HasFlag(KeyModifiers.Control);

    /// <summary>Makes a right-click (or a Mac's Ctrl+click) on <paramref name="control"/> run <paramref name="asked"/> on
    /// the release: only one let go over the control, never having moved past the click's slop from where it went down
    /// (in device-independent pixels, by the view's own rule, <see cref="Viewer.ViewerSession.StillAClick"/>), however long
    /// it was held. A right drag away is no menu.</summary>
    public static void Attach(Control control, Action asked)
    {
        Avalonia.Point? down = null;
        var dragged = false;
        Avalonia.Point At(PointerEventArgs e) => TopLevel.GetTopLevel(control) is { } top ? e.GetPosition(top) : e.GetPosition(control);
        bool Still(PointerEventArgs e) => down is { } d && At(e) is var p && Viewer.ViewerSession.StillAClick(p.X - d.X, p.Y - d.Y);
        control.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            var p = e.GetCurrentPoint(control).Properties;
            if (p.IsRightButtonPressed || p.IsLeftButtonPressed && IsMacMenuClick(e.KeyModifiers))
            {
                (down, dragged) = (At(e), false);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        control.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
        {
            dragged |= down is not null && !Still(e);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        control.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            if (down is null)
            {
                return;
            }

            var click = !dragged && Still(e) && new Avalonia.Rect(control.Bounds.Size).Contains(e.GetPosition(control));
            (down, dragged) = (null, false);
            e.Handled = true;
            if (click)
            {
                Ui.Run(asked);
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
    }
}
