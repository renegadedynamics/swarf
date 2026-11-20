namespace Kerf.Swarf.App;

/// <summary>
/// Whether an AppImage can update itself where it is. Velopack updates an AppImage by moving the new one over the old
/// file, after Swarf has quit, and asks for an administrator's password (pkexec) if it can't; where neither works, the
/// update fails out of sight. So Swarf looks first, and says plainly when it can't, and why, rather than offering an
/// update that won't happen.
/// </summary>
public static class AppImageUpdates
{
    /// <summary>Where a new Swarf can always be had by hand.</summary>
    public const string ReleasesPage = "https://github.com/renegadedynamics/swarf/releases";

    /// <summary>Why the AppImage at this path can't be updated in place, in words for the maker; null if it can. A file
    /// is made and removed in its folder to find out, which answers for a read-only disk, a folder of another user's
    /// and a mount that refuses writes alike, as reading the permissions wouldn't.</summary>
    public static string? Problem(string appImage)
    {
        if (!File.Exists(appImage))
        {
            return $"Swarf can't find its own AppImage at {appImage}.";
        }

        var folder = Path.GetDirectoryName(Path.GetFullPath(appImage))!;
        var probe = Path.Combine(folder, $".swarf-update-check-{Environment.ProcessId}");
        try
        {
            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
            }

            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"its folder, {folder}, can't be written to, so the new AppImage can't replace this one.";
        }
    }

    /// <summary>What to say instead of the update's offer when <see cref="Problem"/> says it can't be done.</summary>
    public static string Refusal(string newVersion, string current, string problem) =>
        $"Swarf {newVersion} is out (you have {current}), but this Swarf can't update itself: {problem} " +
        $"Move Swarf's AppImage to a folder of your own, such as ~/Applications, and start it from there, or download the new one from {ReleasesPage}.";
}
