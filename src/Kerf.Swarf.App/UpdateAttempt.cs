namespace Kerf.Swarf.App;

/// <summary>
/// An update that Swarf handed to Velopack, remembered across the restart, so that one which failed is said. Velopack
/// applies an update after Swarf has quit; where applying fails (on Linux, a move the maker may not make and an
/// administrator's password refused or not given), its updater logs why and starts the old Swarf again, and nothing
/// else tells the maker (Velopack 1.2.161, apply.rs: "we never surface a dialog for genuine errors"). So before quitting
/// Swarf notes the version it's updating to, and at the next start compares: still the old version, and the reason from
/// Velopack's log is said, with where the log is.
/// </summary>
public static class UpdateAttempt
{
    /// <summary>The preference: "target|from", or empty when no update is in hand.</summary>
    public const string Preference = "update.applying";

    public static string Record(string target, string from) => $"{target}|{from}";

    /// <summary>What to say at start about an update handed to Velopack last time, or null if there was none or it
    /// worked. The preference is cleared by the caller either way.</summary>
    /// <param name="recorded">The preference's value.</param>
    /// <param name="current">The version running now.</param>
    /// <param name="log">Velopack's log, if it could be read.</param>
    /// <param name="logPath">Where Velopack's log is, for the maker to look at it.</param>
    public static string? Outcome(string? recorded, string current, string? log, string logPath)
    {
        if (string.IsNullOrEmpty(recorded) || recorded.Split('|') is not [var target, _])
        {
            return null;
        }

        if (target == current)
        {
            return null;
        }

        var reason = log is null ? null : LastError(log);
        return $"Swarf couldn't update to {target}, so this is still {current}. " +
               (reason is null
                   ? $"Velopack, which applies updates, gave no reason in its log ({logPath})."
                   : $"Velopack, which applies updates, said: \"{reason}\" (its log: {logPath}).") +
               " Swarf will offer the update again; the guide's troubleshooting page says what to try.";
    }

    /// <summary>The last error Velopack's updater logged in its last run: the lines after the last "Starting Velopack
    /// Updater", the last marked [ERROR] (its log writes "[update:pid] [time] [ERROR] words"), without the marks.</summary>
    public static string? LastError(string log)
    {
        var lines = log.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        var start = Array.FindLastIndex(lines, l => l.Contains("Starting Velopack Updater", StringComparison.Ordinal));
        var error = lines.Skip(Math.Max(0, start)).LastOrDefault(l => l.Contains("[ERROR]", StringComparison.Ordinal));
        if (error is null)
        {
            return null;
        }

        var words = error[(error.IndexOf("[ERROR]", StringComparison.Ordinal) + "[ERROR]".Length)..].Trim();
        return words.Length > 400 ? words[..400] + "…" : words;
    }

    /// <summary>Where Velopack's updater writes its log for an app of this id (Velopack 1.2.161, logging.rs).</summary>
    public static string LogPath(string id)
    {
        var name = $"velopack_{id}.log";
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "velopack", name);
        }

        if (OperatingSystem.IsMacOS())
        {
            var logs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Logs");
            if (Directory.Exists(logs))
            {
                return Path.Combine(logs, name);
            }
        }

        return Path.Combine(Path.GetTempPath(), name);
    }
}
