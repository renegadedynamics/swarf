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
