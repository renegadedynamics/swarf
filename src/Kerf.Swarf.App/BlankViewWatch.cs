namespace Kerf.Swarf.App;

/// <summary>
/// Says when the 3D view hasn't drawn, and only what is known. Where the system gives Avalonia no OpenGL it can use,
/// Avalonia draws the window in software, which can't host the view's OpenGL control: the view stays blank, and left
/// alone nothing says why (found by the release's start-up check on Linux). But a view that hasn't drawn yet isn't proof
/// of that: a window started minimised or hidden isn't drawn at all, and a slow virtual machine may take long to make a
/// context. So:
///
/// - while the window isn't shown, it isn't judged, and the wait starts again when it is;
/// - once it has been shown for <see cref="Patience"/> with no context, it says the view hasn't been able to draw yet, a
///   warning, without a cause;
/// - where Avalonia has reported that it couldn't set the view's OpenGL up (OpenGlSetupLog), it says that, as an error,
///   with Avalonia's words;
/// - whenever a context appears, what it said is withdrawn, and it stops.
///
/// Checked on a timer by the head; the time is read from a TimeProvider, so tests set it.
/// </summary>
/// <param name="shown">Whether the window is shown with the view in it (visible, not minimised, the view laid out).</param>
/// <param name="context">The view's OpenGL context, once it has one (DesktopViewer.Context).</param>
/// <param name="setupFailure">Avalonia's words if it reported that the view's OpenGL couldn't be set up, else null.</param>
public sealed class BlankViewWatch(MainView view, Func<bool> shown, Func<string?> context, Func<string?> setupFailure, TimeProvider time)
{
    /// <summary>How long a shown window's view may go without a context before that's said.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    /// <summary>How often the head checks.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    public const string NotYet = "Swarf's 3D view hasn't been able to draw yet: it has had no OpenGL context since the window was shown. " +
        "If it stays blank, the guide's troubleshooting page says what to check.";

    public static string CantDraw(string avalonia) => CantDraw(avalonia, OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux");

    /// <summary>What to check depends on how the platform gives Swarf OpenGL (C4): on Windows through ANGLE, over
    /// Direct3D 11 and the graphics driver; on a Mac from macOS itself, which every Mac Swarf runs on has, so it's missing
    /// only in a virtual machine or a remote session; on Linux through GLX, from Mesa or the graphics card's own driver.</summary>
    /// <param name="platform">"windows", "macos" or "linux".</param>
    internal static string CantDraw(string avalonia, string platform) => $"Swarf's 3D view can't draw: Avalonia couldn't set up OpenGL for it (\"{avalonia}\"), so the view stays blank. " +
        platform switch
        {
            "windows" => "On Windows Swarf draws through Direct3D 11: check your graphics driver is installed and up to date (Windows Update, or the card maker's site). A remote desktop or a virtual machine may give no Direct3D 11.",
            "macos" => "Every Mac Swarf runs on gives it OpenGL, so this is most likely a virtual machine or a screen-sharing session that gives none: try Swarf on the Mac itself.",
            _ => "Swarf needs OpenGL 3.3 or later through GLX: check your graphics driver (Mesa, or your card maker's) is installed and up to date, and that you're in a desktop session with a display.",
        } + " The guide's troubleshooting page says more.";

    private DateTimeOffset? _shownSince;

    /// <summary>What it has said and not withdrawn, if anything.</summary>
    public string? Said { get; private set; }

    /// <summary>True once the view has a context: there's nothing more to watch.</summary>
    public bool Done { get; private set; }

    public void Check()
    {
        if (Done)
        {
            return;
        }

        if (context() is not null)
        {
            if (Said is { } said)
            {
                view.WithdrawMessage(said);
                Said = null;
            }

            Done = true;
            return;
        }

        if (setupFailure() is { } failure)
        {
            Say(CantDraw(failure), error: true);
            return;
        }

        if (!shown())
        {
            _shownSince = null;
            return;
        }

        var now = time.GetUtcNow();
        _shownSince ??= now;
        if (Said is null && now - _shownSince >= Patience)
        {
            Say(NotYet, error: false);
        }
    }

    private void Say(string message, bool error)
    {
        if (Said == message)
        {
            return;
        }

        if (Said is { } before)
        {
            view.WithdrawMessage(before);
        }

        Said = message;
        view.ShowMessage(message, error: error, warning: !error, waits: true); // a failure, kept until dismissed or withdrawn
    }
}
