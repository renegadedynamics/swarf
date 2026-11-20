using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App;
using Kerf.Swarf.Viewer.Desktop;

namespace Kerf.Swarf.Desktop;

/// <summary>
/// Says when the 3D view has no OpenGL. Where the system gives Avalonia none it can use (no graphics driver, or one it
/// refuses), Avalonia draws the window in software, which can't host the view's OpenGL control: the view stays blank and,
/// left alone, nothing says why (found by the release's start-up check on Linux). Wrong must be loud, so once the window
/// has been up long enough for any system to have made a context, a view without one is said.
/// </summary>
internal static class BlankViewWatch
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    public const string Message = "Swarf's 3D view can't draw: your system gave it no OpenGL it could use, so the view stays blank. " +
        "Swarf needs OpenGL 3.3 or later: check your graphics driver is installed and up to date. The guide's troubleshooting page says more.";

    public static void Start(MainView view)
    {
        void Attached(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
        {
            view.AttachedToVisualTree -= Attached;
            DispatcherTimer.RunOnce(() =>
            {
                if (view.GetVisualDescendants().OfType<DesktopViewer>().FirstOrDefault() is { Context: null })
                {
                    view.ShowMessage(Message);
                }
            }, Wait);
        }

        view.AttachedToVisualTree += Attached;
    }
}
