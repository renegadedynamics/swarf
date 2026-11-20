using Avalonia.Threading;
using Kerf.Swarf.App;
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
            Dispatcher.UIThread.Post(() => SayLastAttempt(view, current));

            var update = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
            if (update is null)
            {
                return;
            }

            var version = update.TargetFullRelease.Version.ToString();

            // An AppImage is updated by moving the new one over it, after Swarf quits: said beforehand if that will ask
            // for an administrator's password, and refused only where nobody could replace the file (AppImageUpdates).
            var assessment = LinuxDesktop.AppImage() is { } appImage ? AppImageUpdates.Assess(AppImageUpdates.Gather(appImage)) : null;
            if (assessment?.Way == AppImageUpdates.Way.Impossible)
            {
                Dispatcher.UIThread.Post(() => view.ShowMessage(AppImageUpdates.Refusal(version, current, assessment), error: false, warning: true));
                return;
            }

            var offer = assessment is null ? $"Swarf {version} is out: you have {current}." : AppImageUpdates.Offer(version, current, assessment);
            Dispatcher.UIThread.Post(() => view.ShowOffer(offer, "Update and restart", () => _ = Apply(view, manager, update, version, current), "Update"));
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidOperationException or TaskCanceledException)
        {
            // Offline, or GitHub unreachable: say nothing now, and look again next time.
        }
    });

    /// <summary>An update handed to Velopack at the last run that didn't happen is said, with Velopack's reason
    /// (UpdateAttempt); either way it's forgotten.</summary>
    private static void SayLastAttempt(MainView view, string current)
    {
        var recorded = view.Preferences?.Get(UpdateAttempt.Preference);
        if (string.IsNullOrEmpty(recorded))
        {
            return;
        }

        view.Preferences?.Set(UpdateAttempt.Preference, "");
        var logPath = UpdateAttempt.LogPath("Swarf");
        string? log = null;
        try
        {
            log = File.Exists(logPath) ? File.ReadAllText(logPath) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        if (UpdateAttempt.Outcome(recorded, current, log, logPath) is { } said)
        {
            view.ShowMessage(said, error: false, warning: true);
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
