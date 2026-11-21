using System.ComponentModel;
using System.Diagnostics;
using Kerf.Swarf.App;

namespace Kerf.Swarf.Desktop;

/// <summary>
/// Swarf as an AppImage on a Linux desktop: the applications-menu offer (LinuxDesktopOffer, in the app, where it's
/// tested), and telling the desktop that its files changed. Nothing here runs outside an AppImage: a build run from
/// source, or a publish folder, has no stable path for a menu entry to start.
/// </summary>
internal static class LinuxDesktop
{
    /// <summary>The AppImage Swarf is running from, or null when Swarf isn't running from one of its own: not $APPIMAGE
    /// alone, which a program started from inside another AppImage inherits (RunningAppImage says how it's told).</summary>
    public static string? AppImage() => Found.Value.AppImage;

    /// <summary>Why Swarf, which looks like its own AppImage, didn't take itself for one (RunningAppImage), or null: said
    /// on standard error as Swarf starts, and in the window, so a maker or a bug report sees it.</summary>
    public static string? Doubt => Found.Value.Doubt;

    // Once a run: the environment and the program don't change while it runs.
    private static readonly Lazy<(string? AppImage, string? Doubt)> Found = new(() =>
    {
        if (!OperatingSystem.IsLinux())
        {
            return (null, null);
        }

        var appImage = RunningAppImage.Find(Environment.GetEnvironmentVariable, Environment.ProcessPath, out var doubt);
        if (doubt is not null)
        {
            Console.Error.WriteLine($"Swarf: {doubt}");
        }

        return (appImage, doubt);
    });

    public static LinuxDesktopEntry Entry(string appImage) => new(
        LinuxDesktopEntry.DataHomeFrom(Environment.GetEnvironmentVariable, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), appImage);

    /// <summary>Rebuilds the caches the desktop reads the files through: shared-mime-info's, which a double-click on a
    /// .swarf needs, and the desktop entries' (optional: most desktops read the entries themselves). Run off the UI
    /// thread, as they're other programs and may be slow; each is ended if it takes longer than 30 seconds. What couldn't
    /// be done, in words, or null.</summary>
    public static Task<string?> RefreshAsync(LinuxDesktopEntry entry) => Task.Run(() =>
    {
        var mime = Run("update-mime-database", Path.Combine(entry.DataHome, "mime"));
        var desktop = Run("update-desktop-database", Path.Combine(entry.DataHome, "applications"));
        var said = new List<string>();
        if (mime.Failed is { } mimeFailed)
        {
            said.Add(mime.Missing
                ? "update-mime-database isn't on this system (it comes with shared-mime-info), so your desktop may not know .swarf files until something else updates its list of file types."
                : $"update-mime-database {mimeFailed}, so your desktop may not know .swarf files yet.");
        }

        // Its absence is ordinary (most desktops read the entries themselves); its failure is said.
        if (desktop.Failed is { } desktopFailed && !desktop.Missing)
        {
            said.Add($"update-desktop-database {desktopFailed}, so the menu may not show the change until you log in again.");
        }

        return said.Count == 0 ? null : string.Join(" ", said);
    });

    /// <summary>Runs a tool on a folder: null if it succeeded, else how it failed, and whether it isn't there at all.</summary>
    private static (string? Failed, bool Missing) Run(string tool, string folder)
    {
        try
        {
            var start = new ProcessStartInfo(tool) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add(folder);
            using var process = Process.Start(start)!;
            // Read before waiting, so a tool with a lot to say can't fill its pipe and stall.
            // Not awaited: only drained, and what it says isn't wanted (the errors are read, and said).
            _ = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30_000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // It ended as it was being ended.
                }

                return ("took longer than 30 seconds and was stopped", false);
            }

            if (process.ExitCode == 0)
            {
                return (null, false);
            }

            var said = errors.Wait(1_000) ? errors.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() : null;
            return ($"failed (exit code {process.ExitCode}{(string.IsNullOrEmpty(said) ? "" : ": " + said)})", false);
        }
        catch (Win32Exception)
        {
            return ("isn't on this system", true);
        }
    }
}
