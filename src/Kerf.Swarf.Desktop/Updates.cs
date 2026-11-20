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
            var manager = Manager();
            if (!manager.IsInstalled)
            {
                return;
            }

            var update = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
            if (update is null)
            {
                return;
            }

            var version = update.TargetFullRelease.Version.ToString();

            // An AppImage is updated by moving the new one over it, which its folder must allow: if it can't, say so
            // now, rather than offer an update that would fail after Swarf had quit.
            if (LinuxDesktop.AppImage() is { } appImage && AppImageUpdates.Problem(appImage) is { } problem)
            {
                Dispatcher.UIThread.Post(() => view.ShowMessage(AppImageUpdates.Refusal(version, manager.CurrentVersion?.ToString() ?? "this one", problem), error: false, warning: true));
                return;
            }

            Dispatcher.UIThread.Post(() => view.ShowOffer($"Swarf {version} is out: you have {manager.CurrentVersion}.", "Update and restart",
                () => _ = Apply(view, manager, update), "Update"));
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidOperationException or TaskCanceledException)
        {
            // Offline, or GitHub unreachable: say nothing now, and look again next time.
        }
    });

    private static UpdateManager Manager()
    {
        var prerelease = (typeof(Updates).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "").Contains('-', StringComparison.Ordinal);
        return new UpdateManager(new GithubSource(Releases, null, prerelease));
    }

    private static async Task Apply(MainView view, UpdateManager manager, UpdateInfo update)
    {
        try
        {
            view.ShowMessage("Downloading the update…", error: false);
            await manager.DownloadUpdatesAsync(update).ConfigureAwait(true);
            manager.ApplyUpdatesAndRestart(update);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidOperationException or TaskCanceledException)
        {
            view.ShowMessage($"The update couldn't be downloaded: {e.Message} Swarf carries on as it is; it will offer again next time.");
        }
    }
}
