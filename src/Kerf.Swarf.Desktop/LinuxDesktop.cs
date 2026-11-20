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
    public static string? AppImage() =>
        OperatingSystem.IsLinux() ? RunningAppImage.Find(Environment.GetEnvironmentVariable, Environment.ProcessPath) : null;

    public static LinuxDesktopEntry Entry(string appImage) => new(
        LinuxDesktopEntry.DataHomeFrom(Environment.GetEnvironmentVariable, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), appImage);

    /// <summary>Rebuilds the caches the desktop reads the files through: shared-mime-info's, which a double-click on a
    /// .swarf needs, and the desktop entries' (optional: most desktops read the entries themselves). What couldn't be
    /// done, in words, or null.</summary>
    public static string? Refresh(LinuxDesktopEntry entry)
    {
        var mime = Run("update-mime-database", Path.Combine(entry.DataHome, "mime"));
        Run("update-desktop-database", Path.Combine(entry.DataHome, "applications"));
        return mime switch
        {
            null => "update-mime-database isn't on this system (it comes with shared-mime-info), so your desktop may not know .swarf files until something else updates its list of file types.",
            false => "update-mime-database failed, so your desktop may not know .swarf files yet.",
            true => null,
        };
    }

    /// <summary>True if the tool ran and succeeded, false if it failed, null if it isn't there.</summary>
    private static bool? Run(string tool, string folder)
    {
        try
        {
            var start = new ProcessStartInfo(tool) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add(folder);
            using var process = Process.Start(start)!;
            // Read before waiting, so a tool with a lot to say can't fill its pipe and stall.
            _ = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            return process.WaitForExit(30_000) && process.ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return null;
        }
    }
}
