using Avalonia.Controls;
using Kerf.Swarf.Viewer.Desktop;
using Kerf.Swarf.Viewer.Drawing;

namespace Kerf.Swarf.Viewer;

/// <summary>
/// Makes the control that shows a viewer session in this head: the desktop's OpenGL control by default; the browser
/// head sets its canvas host here at start-up (C19), so shared UI such as the app's window needn't know which head runs.
/// </summary>
public static class ViewerControls
{
    public static Func<ViewerSession, Control> Create { get; set; } = session => new DesktopViewer(session);

    /// <summary>A new session with the view cube's labels drawn by Avalonia, and an entry box's text measured by it; on
    /// the clock given (a test's, for a double-click's timing), else the system's.</summary>
    public static ViewerSession NewSession(TimeProvider? time = null)
    {
        EntryLayout.Measure = AvaloniaLabels.Measure;
        return new(AvaloniaLabels.Draw, time);
    }
}
