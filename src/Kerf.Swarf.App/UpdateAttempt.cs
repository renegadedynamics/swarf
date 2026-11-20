namespace Kerf.Swarf.App;

/// <summary>
/// An update that Swarf handed to Velopack, remembered across the restart, so that one which failed is said. Velopack
/// applies an update after Swarf has quit; where applying fails (on Linux, a move the maker may not make and an
/// administrator's password refused or not given), its updater logs why and starts the old Swarf again, and nothing
/// else tells the maker (Velopack 1.2.161, apply.rs: "we never surface a dialog for genuine errors"). So before quitting
/// Swarf notes the version it's updating to and the one it's updating from, and at the next start compares: still the
/// version it started from, and the reason from Velopack's log is said, with where the log is. Any other version
/// isn't this attempt's to judge: the preferences are shared by every copy of Swarf, and a maker may start another
/// copy, or install another version by hand, before the next start of this one.
/// </summary>
public static class UpdateAttempt
{
    /// <summary>The preference: "target|from", or empty when no update is in hand.</summary>
    public const string Preference = "update.applying";

    public static string Record(string target, string from) => $"{target}|{from}";

    /// <summary>An update that didn't happen: what it was to, what this still is, and Velopack's reason if its log gave
    /// one.</summary>
    public sealed record Failure(string Target, string Current, string? Reason, string LogPath)
    {
        private string Why => Reason is null
            ? $"Velopack, which applies updates, gave no reason in its log ({LogPath})."
            : $"Velopack, which applies updates, said: \"{Reason}\" (its log: {LogPath}).";

        /// <summary>Said on its own, when no offer of the same update is there to say it beside.</summary>
        public string Report => $"Swarf couldn't update to {Target}, so this is still {Current}. {Why}" +
                                " Swarf will offer the update again; the guide's troubleshooting page says what to try.";

        /// <summary>Said in the offer of the same update, beside the button that tries again.</summary>
        public string InOffer => $"The last try didn't finish: {Why} The guide's troubleshooting page says what to try.";
    }

    /// <summary>What to say at start about an update handed to Velopack last time, or null if there was none or it
    /// worked. The caller forgets the attempt once what this says has been shown and dismissed.</summary>
    /// <param name="recorded">The preference's value.</param>
    /// <param name="current">The version running now.</param>
    /// <param name="log">Velopack's log, if it could be read.</param>
    /// <param name="logPath">Where Velopack's log is, for the maker to look at it.</param>
    public static Failure? Judge(string? recorded, string current, string? log, string logPath)
    {
        if (string.IsNullOrEmpty(recorded) || recorded.Split('|') is not [var target, var from])
        {
            return null;
        }

        // Only the version it started from is still it, not updated: the target is the update done, and anything else
        // is another copy or another install, which says nothing of this attempt.
        if (target == current || from != current)
        {
            return null;
        }

        return new Failure(target, current, log is null ? null : LastError(log), logPath);
    }

    /// <summary>True if the attempt recorded is done with: it worked (this is the version it went to), or the record
    /// can't be read. Only then is it forgotten without being said; another version starting leaves it.</summary>
    public static bool Settled(string? recorded, string current) =>
        !string.IsNullOrEmpty(recorded) && (recorded.Split('|') is not [var target, _] || target == current);

    /// <summary>Velopack's log, read for its reason. Velopack starts the old Swarf again and then writes its final error,
    /// so the log may not have it yet at Swarf's first moments: if the last run's reason isn't there, it's read once more
    /// after <paramref name="again"/>.</summary>
    /// <param name="read">Reads the log, or null if it isn't there or can't be read.</param>
    public static async Task<string?> ReadLogAsync(Func<string?> read, TimeSpan again)
    {
        var log = read();
        if (log is not null && LastError(log) is not null)
        {
            return log;
        }

        await Task.Delay(again).ConfigureAwait(false);
        return read() ?? log;
    }

    /// <summary>What to say on its own (<see cref="Failure.Report"/>), or null.</summary>
    public static string? Outcome(string? recorded, string current, string? log, string logPath) => Judge(recorded, current, log, logPath)?.Report;

    /// <summary>
    /// What the maker is told at start: the update on offer, and an update handed to Velopack last time that didn't
    /// happen. Where the failed update is the one on offer again, its reason is said in the offer, beside the button
    /// that tries again; otherwise each is said, the failure first, neither replacing the other (the banner keeps a
    /// failure and a question until each is dealt with). The attempt is forgotten only once what was said of it has been
    /// dismissed (or the update is tried again, which notes a new one), so a Swarf closed first says it again.
    /// </summary>
    /// <param name="version">The version on offer, or null if there's none (or it couldn't be looked for).</param>
    /// <param name="assessment">On Linux, whether the AppImage can be replaced (AppImageUpdates); null elsewhere.</param>
    /// <param name="apply">Downloads and applies the update on offer.</param>
    public static void Present(MainView view, string current, string? log, string logPath, string? version, AppImageUpdates.Assessment? assessment, Action apply)
    {
        var recorded = view.Preferences?.Get(Preference);
        void Forget() => view.Preferences?.Set(Preference, "");
        var failure = Judge(recorded, current, log, logPath);
        if (Settled(recorded, current))
        {
            Forget(); // it worked
        }

        var folded = failure is not null && version == failure.Target && assessment?.Way != AppImageUpdates.Way.Impossible;
        if (failure is not null && !folded)
        {
            view.ShowMessage(failure.Report, error: false, warning: true, waits: true, dismissed: Forget);
        }

        if (version is null)
        {
            return;
        }

        if (assessment?.Way == AppImageUpdates.Way.Impossible)
        {
            view.ShowMessage(AppImageUpdates.Refusal(version, current, assessment), error: false, warning: true, waits: true);
            return;
        }

        var offer = assessment is null ? $"Swarf {version} is out: you have {current}." : AppImageUpdates.Offer(version, current, assessment);
        view.ShowOffer(folded ? $"{offer} {failure!.InOffer}" : offer, "Update and restart", apply, "Update", later: folded ? Forget : null);
    }

    /// <summary>The last error Velopack's updater logged in its last run: the lines after the last "Starting Velopack
    /// Updater", the last marked [ERROR] (its log writes "[update:pid] [time] [ERROR] words"), without the marks. A log
    /// with no such line has no last run to read, and an error from somewhere in it may be months old: null, and the
    /// maker is told the log gave no reason, and where it is.</summary>
    public static string? LastError(string log)
    {
        var lines = log.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        var start = Array.FindLastIndex(lines, l => l.Contains("Starting Velopack Updater", StringComparison.Ordinal));
        if (start < 0)
        {
            return null;
        }

        var error = lines.Skip(start).LastOrDefault(l => l.Contains("[ERROR]", StringComparison.Ordinal));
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
