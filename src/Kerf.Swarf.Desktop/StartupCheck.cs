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
/// real OpenGL context (and, given a graph to open, until that graph is open, worked out, its result meshed into the
/// view's scene and drawn), writes what it saw to the file, with the node shown and its face count, and quits: 0 if all
/// of it happened, 1 if not, within the time allowed. The release workflow requires the same node and face count from
/// every platform for the same graph, so a platform that shows something else fails. It's a check, not a feature: an
/// environment variable, never on the command line or in the palette, and it doesn't look for updates.
///
/// It fails honestly: a view that never got an OpenGL context (Avalonia fell back to drawing in software, which can't host
/// the view: a maker would see a blank view), a view whose drawing failed (it says "The viewer can't draw"), or a graph
/// that didn't open, didn't evaluate or couldn't be meshed, all fail it.
///
/// A weaker check, for a machine with no OpenGL to give (GitHub's Macs): with SWARF_STARTUP_CHECK_WITHOUT_VIEW set too,
/// it passes once the window is shown and the graph is open, worked out and meshed into the view's scene (no OpenGL is
/// needed for that), asking nothing of the view's drawing, and its report
/// says so in its first words ("started; the view was not checked: this runner has no OpenGL"), so it can't be taken for
/// the full one. It still proves the packed app starts on that machine, as that kind of Mac's program.
/// </summary>
internal static class StartupCheck
{
    public const string Variable = "SWARF_STARTUP_CHECK", WithoutViewVariable = "SWARF_STARTUP_CHECK_WITHOUT_VIEW";

    /// <summary>The weaker check: the view isn't asked to draw.</summary>
    public static bool WithoutView => Environment.GetEnvironmentVariable(WithoutViewVariable) is { Length: > 0 } value && value != "0";

    /// <summary>Long enough for a cold start of a ReadyToRun build drawing in software on a shared runner.</summary>
    private static readonly TimeSpan Allowed = TimeSpan.FromSeconds(120);

    /// <summary>The report's path, if this run is the check.</summary>
    public static string? Report => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } path ? path : null;

    /// <summary>Watches the view, from its window's first showing, and quits with the answer.</summary>
    public static void Watch(MainView view, string report, string? graph)
    {
        var withoutView = WithoutView;
        Console.Error.WriteLine($"Swarf: running as the release's start-up check ({Variable}{(withoutView ? $", {WithoutViewVariable}: the view isn't checked" : "")}): " +
                                $"it opens {graph ?? "no graph"}, writes what it sees to {report}, and quits.");
        var started = DateTime.UtcNow;
        int? framesWhenReady = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) =>
        {
            var window = TopLevel.GetTopLevel(view) as Window;
            var viewer = view.GetVisualDescendants().OfType<DesktopViewer>().FirstOrDefault();
            var model = view.Model;
            var session = model.Session;
            var state = view.Store.State;
            var loaded = model.InScene;
            var seen = $"window shown: {window?.IsVisible == true}; view made: {viewer is not null}; OpenGL context: {viewer?.Context ?? "none"}; " +
                       $"frames drawn: {session.FramesDrawn}; graph open: {state.FileName ?? "none"}; items in the view: {session.Scene.Items.Count}; " +
                       $"shown: {(loaded is null ? "nothing" : $"{loaded.Label}, {loaded.Faces} faces")}; meshing: {(model.LoadPending ? "under way" : "done")}; " +
                       $"Avalonia's OpenGL report: {Program.OpenGlLog?.Failure ?? "none"}" +
                       (OperatingSystem.IsLinux() ? $"; AppImage: {LinuxDesktop.AppImage() ?? "none"}" : "");

            if (session.Failure is { } failure)
            {
                Finish(timer, report, 1, $"FAILED: {failure} ({seen})");
                return;
            }

            // Ready to be drawn: the window up, a context, and the graph (if one was given) open, worked out, and its
            // result meshed and in the view's scene. The view meshes after the results come (ModelView.Load, off the UI
            // thread), so until nothing is pending the scene may still be an older one: on the Intel Mac under Rosetta
            // the check once passed showing node 10, before the document's own node 11 was meshed, so a failure to mesh
            // it would have passed too.
            var evaluated = graph is null || (state.FileName == Path.GetFileName(graph) && !state.Evaluating && ReferenceEquals(state.ResultsOf, state.Graph));
            if (graph is not null && evaluated && !model.LoadPending && model.LoadFailure is { } meshing)
            {
                Finish(timer, report, 1, $"FAILED: {meshing} ({seen})");
                return;
            }

            var worked = graph is null || (evaluated && !model.LoadPending && loaded is not null && session.Scene.Items.Count > 0);
            if (withoutView)
            {
                // The weaker check: started, shown and worked out, and said for what it is.
                if (window?.IsVisible == true && viewer is not null && worked)
                {
                    Finish(timer, report, 0, $"STARTED; the view was not checked: this runner has no OpenGL ({seen})");
                }
                else if (DateTime.UtcNow - started > Allowed)
                {
                    Finish(timer, report, 1, $"FAILED: the window wasn't shown with the graph worked out and its result meshed into the view's scene in {Allowed.TotalSeconds} s; the view was not checked ({seen})");
                }

                return;
            }

            var ready = window?.IsVisible == true && viewer?.Context is not null && worked;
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
                    : $"FAILED: not drawn, with the graph worked out and meshed, in {Allowed.TotalSeconds} s (ready: {framesWhenReady is not null}; evaluating: {state.Evaluating}; " +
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
