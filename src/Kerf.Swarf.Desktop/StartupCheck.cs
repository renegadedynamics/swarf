using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App;
using Kerf.Swarf.Viewer.Desktop;

namespace Kerf.Swarf.Desktop;

/// <summary>
/// The release workflow's proof that a packaged Swarf starts (release.yml): with SWARF_STARTUP_CHECK set to a file's
/// path, Swarf starts as it always does, and then watches until its window is shown and the 3D view has drawn with a
/// real OpenGL context (and, given a graph to open, until that graph is open, worked out and drawn), writes what it saw
/// to the file, and quits: 0 if all of it happened, 1 if not, within the time allowed. It's a check, not a feature: an
/// environment variable, never on the command line or in the palette, and it doesn't look for updates.
///
/// It fails honestly: a view that never got an OpenGL context (Avalonia fell back to drawing in software, which can't host
/// the view: a maker would see a blank view), a view whose drawing failed (it says "The viewer can't draw"), or a graph
/// that didn't open or didn't evaluate, all fail it.
/// </summary>
internal static class StartupCheck
{
    public const string Variable = "SWARF_STARTUP_CHECK";

    /// <summary>Long enough for a cold start of a ReadyToRun build drawing in software on a shared runner.</summary>
    private static readonly TimeSpan Allowed = TimeSpan.FromSeconds(120);

    /// <summary>The report's path, if this run is the check.</summary>
    public static string? Report => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } path ? path : null;

    /// <summary>Watches the view, from its window's first showing, and quits with the answer.</summary>
    public static void Watch(MainView view, string report, string? graph)
    {
        var started = DateTime.UtcNow;
        int? framesWhenReady = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) =>
        {
            var window = TopLevel.GetTopLevel(view) as Window;
            var viewer = view.GetVisualDescendants().OfType<DesktopViewer>().FirstOrDefault();
            var session = view.Model.Session;
            var state = view.Store.State;
            var seen = $"window shown: {window?.IsVisible == true}; view made: {viewer is not null}; OpenGL context: {viewer?.Context ?? "none"}; " +
                       $"frames drawn: {session.FramesDrawn}; graph open: {state.FileName ?? "none"}; items in the view: {session.Scene.Items.Count}";

            if (session.Failure is { } failure)
            {
                Finish(timer, report, 1, $"FAILED: {failure} ({seen})");
                return;
            }

            // Ready to be drawn: the window up, a context, and the graph (if one was given) open and worked out.
            var ready = window?.IsVisible == true && viewer?.Context is not null &&
                        (graph is null || (state.FileName == Path.GetFileName(graph) && !state.Evaluating &&
                                           ReferenceEquals(state.ResultsOf, state.Graph) && session.Scene.Items.Count > 0));
            if (ready)
            {
                // A frame drawn after everything was ready, so it drew what the maker would see. The view draws only
                // when asked, and may have drawn its last before this tick, so it's asked for one.
                if (framesWhenReady is null)
                {
                    framesWhenReady = session.FramesDrawn;
                    session.Redraw();
                }

                if (session.FramesDrawn > framesWhenReady)
                {
                    Finish(timer, report, 0, $"STARTED: {seen}");
                    return;
                }
            }

            if (DateTime.UtcNow - started > Allowed)
            {
                Finish(timer, report, 1, viewer?.Context is null
                    ? $"FAILED: the view never had an OpenGL context in {Allowed.TotalSeconds} s, so a maker would see a blank view ({seen})"
                    : $"FAILED: not drawn, with the graph worked out, in {Allowed.TotalSeconds} s (ready: {framesWhenReady is not null}; evaluating: {state.Evaluating}; " +
                      $"results of this graph: {ReferenceEquals(state.ResultsOf, state.Graph)}; {seen})");
            }
        };
        timer.Start();
    }

    private static void Finish(DispatcherTimer timer, string report, int code, string said)
    {
        timer.Stop();
        File.WriteAllText(report, said + Environment.NewLine);
        Console.Error.WriteLine($"Swarf start-up check: {said}");
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown(code);
        }
        else
        {
            Environment.Exit(code);
        }
    }
}
