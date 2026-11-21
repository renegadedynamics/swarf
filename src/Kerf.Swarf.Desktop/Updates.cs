using Avalonia.Threading;
using Kerf.Swarf.App;
using Kerf.Swarf.Theme;
using Velopack;
using Velopack.Sources;

namespace Kerf.Swarf.Desktop;

/// <summary>
/// Updates from Swarf's GitHub releases (release-0.1.0.md, decided: Velopack, updates from GitHub). Checked once at
/// start, in the background, only in an installed Swarf (a build being run from source has nothing to update); a newer
/// release is offered in a banner, and nothing is downloaded until the maker says so. A release candidate follows
/// release candidates; a release, releases.
///
/// No channel is named here: Velopack's UpdateManager reads the channel the package was packed with from the install's
/// own manifest (sq.version) when none is given (Velopack 1.2.161, UpdateManager.DefaultChannel and the locators). So
/// Windows reads releases.win.json, Apple silicon releases.osx.json (as 0.1 did), an Intel Mac releases.osx-x64.json
/// and Linux releases.linux.json, each from the same GitHub release (release-0.1.0.md, "The platforms").
/// </summary>
internal static class Updates
{
    private const string Releases = "https://github.com/renegadedynamics/swarf";

    // Not awaited, nor watched as Swarf's own work is (Ui.Observe): the check is nothing the maker is doing, and a
    // failure outside what it catches (offline, no manifest) is only written to the log, as any unobserved task's is.
    public static void CheckInBackground(MainView view) => _ = Task.Run(async () =>
    {
        try
        {
            // On Linux, only Swarf's own AppImage (RunningAppImage): Velopack's locator trusts $APPIMAGE, which a Swarf
            // started from inside another AppImage inherits, and its update would replace that other program's file.
            if (OperatingSystem.IsLinux() && LinuxDesktop.AppImage() is null)
            {
                return;
            }

            var manager = Manager();
            if (!manager.IsInstalled)
            {
                return;
            }

            var current = manager.CurrentVersion?.ToString() ?? "this one";
            UpdateInfo? update = null;
            try
            {
                update = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpRequestException or IOException or InvalidOperationException or TaskCanceledException)
            {
                // Offline, or GitHub unreachable: nothing is offered, and it looks again next time. An update that failed
                // last time is still said.
            }

            // An AppImage is updated by moving the new one over it, after Swarf quits: said beforehand if that will ask
            // for an administrator's password, and refused only where nobody could replace the file (AppImageUpdates).
            var assessment = update is not null && LinuxDesktop.AppImage() is { } appImage ? AppImageUpdates.Assess(AppImageUpdates.Gather(appImage)) : null;
            var logPath = UpdateAttempt.LogPath("Swarf");
            // Read now, after the check, not at Swarf's first moment: Velopack writes its final error just after starting
            // this Swarf again, and it's read once more if its last run's reason isn't there yet (UpdateAttempt).
            var recorded = await Dispatcher.UIThread.InvokeAsync(() => view.Preferences?.Get(UpdateAttempt.Preference));
            var log = string.IsNullOrEmpty(recorded) ? null : await UpdateAttempt.ReadLogAsync(() => ReadLog(logPath), TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() => Present(view, manager, update, current, assessment, log, logPath));
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            // Velopack couldn't read this install's own manifest: there's nothing to update from.
        }
    });

    private static void Present(MainView view, UpdateManager manager, UpdateInfo? update, string current, AppImageUpdates.Assessment? assessment, string? log, string logPath)
    {
        var version = update?.TargetFullRelease.Version.ToString();
        UpdateAttempt.Present(view, current, log, logPath, version, assessment, () => Ui.Observe(Apply(view, manager, update!, version!, current)));
    }

    /// <summary>Velopack's log, or null if it isn't there or can't be read.</summary>
    private static string? ReadLog(string logPath)
    {
        try
        {
            return File.Exists(logPath) ? File.ReadAllText(logPath) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static UpdateManager Manager()
    {
        var prerelease = (typeof(Updates).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "").Contains('-', StringComparison.Ordinal);
        return new UpdateManager(new GithubSource(Releases, null, prerelease));
    }

    private static async Task Apply(MainView view, UpdateManager manager, UpdateInfo update, string version, string current)
    {
        try
        {
            view.ShowMessage("Downloading the update…", error: false);
            await manager.DownloadUpdatesAsync(update).ConfigureAwait(true);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidOperationException or TaskCanceledException)
        {
            view.ShowMessage($"The update couldn't be downloaded: {e.Message} Swarf carries on as it is; it will offer again next time.");
            return;
        }

        try
        {
            // Noted first: Velopack applies it after Swarf has quit, and if that fails, only its log says so; the next
            // start finds the version unchanged and says why (UpdateAttempt).
            view.Preferences?.Set(UpdateAttempt.Preference, UpdateAttempt.Record(version, current));
            manager.ApplyUpdatesAndRestart(update);
        }
        catch (Exception e)
        {
            view.Preferences?.Set(UpdateAttempt.Preference, "");
            view.ShowMessage($"The update couldn't be started: {e.Message} Swarf carries on as it is; it will offer again next time.");
        }
    }
}
