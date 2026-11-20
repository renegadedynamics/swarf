using System.Runtime.InteropServices;
using System.Text;

namespace Kerf.Swarf.App;

/// <summary>
/// What updating an AppImage where it is will take, said before the maker chooses. Velopack 1.2.161's Linux updater
/// (apply_linux_impl.rs), after Swarf has quit, unpacks the new AppImage to a temporary file and moves it over the old
/// one with mv; if that fails, it shows a dialogue asking to elevate, then runs the move through pkexec, which asks for
/// an administrator's password. If that fails too it logs the error, starts the old Swarf again, and shows nothing
/// more (UpdateAttempt finds the failure at the next start, and says Velopack's words).
///
/// So Swarf doesn't refuse on its own guess: it offers the update, saying beforehand when it can see the move needs an
/// administrator (a folder that isn't the maker's to write, or a shared folder such as /tmp, whose sticky bit lets only
/// a file's owner replace it). It refuses only where nobody can replace the file: a disk mounted read-only, or a folder
/// the maker can't write on a system without pkexec.
/// </summary>
public static class AppImageUpdates
{
    /// <summary>Where a new Swarf can always be had by hand.</summary>
    public const string ReleasesPage = "https://github.com/renegadedynamics/swarf/releases";

    /// <summary>What Swarf can see of where the AppImage is. A null owner is one that couldn't be read.</summary>
    /// <param name="Folder">The AppImage's folder.</param>
    /// <param name="Writable">A file could be made in the folder (made and removed to find out).</param>
    /// <param name="Sticky">The folder's sticky bit is set, as /tmp's is: only a file's owner, or the folder's, may
    /// replace it.</param>
    /// <param name="Me">This process's effective user id.</param>
    /// <param name="FileOwner">The AppImage's owner.</param>
    /// <param name="FolderOwner">The folder's owner.</param>
    /// <param name="ReadOnly">The disk it's on is mounted read-only.</param>
    /// <param name="NoExec">The disk it's on is mounted noexec, so programs can't be started from it.</param>
    /// <param name="Pkexec">pkexec is on the PATH, for Velopack to ask for an administrator with.</param>
    public sealed record Facts(string Folder, bool Writable, bool Sticky, uint? Me, uint? FileOwner, uint? FolderOwner, bool ReadOnly, bool NoExec, bool Pkexec);

    public enum Way
    {
        /// <summary>The maker can replace the file: Velopack's move should just work.</summary>
        Ready,

        /// <summary>The move will fail as the maker, and Velopack will ask for an administrator's password.</summary>
        Administrator,

        /// <summary>Nobody can replace the file there.</summary>
        Impossible,
    }

    /// <summary>What updating will take, and why, in words for the maker (null for a plain <see cref="Way.Ready"/>).
    /// <paramref name="Note"/> is said beside the offer, whatever the way.</summary>
    public sealed record Assessment(Way Way, string? Reason, string? Note = null);

    /// <summary>Decides from what Swarf can see.</summary>
    public static Assessment Assess(Facts f)
    {
        var note = f.NoExec
            ? $"The disk {f.Folder} is on is mounted noexec, so the updated Swarf may not start by itself: start it as you started this one."
            : null;
        if (f.ReadOnly)
        {
            return new(Way.Impossible, $"the disk its folder, {f.Folder}, is on is mounted read-only, so nobody can replace the AppImage there, not even an administrator.");
        }

        if (f.Me == 0)
        {
            return new(Way.Ready, null, note); // root may replace any file on a writable disk
        }

        // Writable, and not a shared folder where the file is someone else's: the maker's own mv replaces it.
        var mine = f.Me is { } me && (f.FileOwner == me || f.FolderOwner == me);
        if (f.Writable && (!f.Sticky || mine))
        {
            return new(Way.Ready, null, note);
        }

        var why = f.Writable
            ? f.Me is null || f.FileOwner is null || f.FolderOwner is null
                ? $"its folder, {f.Folder}, is shared (its sticky bit is set, as /tmp's is), and Swarf can't tell whose the AppImage is, so the update may need an administrator's password"
                : $"its folder, {f.Folder}, is shared (its sticky bit is set, as /tmp's is) and the AppImage is another user's, so only an administrator can replace it"
            : $"its folder, {f.Folder}, isn't yours to write, so only an administrator can replace the AppImage there";
        return f.Pkexec
            ? new(Way.Administrator, why + ".", note)
            : new(Way.Impossible, why + ", and this system has no pkexec for Velopack to ask for one with.", note);
    }

    /// <summary>What the update's offer says: the version, and beforehand what applying it will ask.</summary>
    public static string Offer(string newVersion, string current, Assessment assessment) =>
        $"Swarf {newVersion} is out: you have {current}." +
        (assessment.Way == Way.Administrator ? $" Updating will ask for an administrator's password: {assessment.Reason}" : "") +
        (assessment.Note is { } note ? " " + note : "");

    /// <summary>What to say instead of the offer when nobody can replace the AppImage where it is.</summary>
    public static string Refusal(string newVersion, string current, Assessment assessment) =>
        $"Swarf {newVersion} is out (you have {current}), but this Swarf can't update itself: {assessment.Reason} " +
        $"Move Swarf's AppImage to a folder of your own, such as ~/Applications, and start it from there, or download the new one from {ReleasesPage}.";

    // ----- What Swarf can see, on Linux

    /// <summary>Looks at the AppImage's folder: a probe file made and removed, its mode, the owners, the mount, pkexec.</summary>
    public static Facts Gather(string appImage)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(appImage))!;
        var probe = Path.Combine(folder, $".swarf-update-check-{Environment.ProcessId}");
        bool writable;
        try
        {
            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
            }

            writable = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            writable = false;
        }

        var sticky = !OperatingSystem.IsWindows() && File.GetUnixFileMode(folder).HasFlag(UnixFileMode.StickyBit);
        string? mountinfo = null;
        try
        {
            mountinfo = File.ReadAllText("/proc/self/mountinfo");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        var (readOnly, noExec) = mountinfo is null ? (false, false) : MountOf(mountinfo, folder);
        return new(folder, writable, sticky, EffectiveUser(), Owner(appImage), Owner(folder), readOnly, noExec, OnPath("pkexec"));
    }

    /// <summary>Whether the mount holding <paramref name="path"/> is read-only, and whether it's noexec, from
    /// /proc/self/mountinfo (proc(5)): the mount whose mount point is the longest that holds the path, the last listed if
    /// several are stacked there. A mount is
    /// read-only if its own options or its file system's say "ro".</summary>
    public static (bool ReadOnly, bool NoExec) MountOf(string mountinfo, string path)
    {
        (int Length, bool ReadOnly, bool NoExec) best = (-1, false, false);
        foreach (var line in mountinfo.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.Split(' ');
            var dash = Array.IndexOf(fields, "-");
            if (fields.Length < 6 || dash < 6 || dash + 3 >= fields.Length)
            {
                continue;
            }

            var point = Unescape(fields[4]);
            // The longest point that holds the path; of several stacked at one point, the last listed, which was
            // mounted last and hides those under it.
            if (!Holds(point, path) || point.Length < best.Length)
            {
                continue;
            }

            var options = fields[5].Split(',');
            var superOptions = fields[dash + 3].Split(',');
            best = (point.Length, options.Contains("ro") || superOptions.Contains("ro"), options.Contains("noexec"));
        }

        return (best.ReadOnly, best.NoExec);
    }

    private static bool Holds(string point, string path) =>
        point == "/" || path == point || path.StartsWith(point.TrimEnd('/') + "/", StringComparison.Ordinal);

    /// <summary>mountinfo writes a space, a tab, a newline and a backslash in a path as \040, \011, \012 and \134.</summary>
    private static string Unescape(string field)
    {
        var s = new StringBuilder();
        for (var i = 0; i < field.Length; i++)
        {
            if (field[i] == '\\' && IsOctal(field, i + 1))
            {
                s.Append((char)Convert.ToInt32(field.Substring(i + 1, 3), 8));
                i += 3;
            }
            else
            {
                s.Append(field[i]);
            }
        }

        return s.ToString();
    }

    private static bool IsOctal(string s, int at) =>
        at + 3 <= s.Length && s[at] is >= '0' and <= '7' && s[at + 1] is >= '0' and <= '7' && s[at + 2] is >= '0' and <= '7';

    private static bool OnPath(string tool) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries)
        .Any(d => File.Exists(Path.Combine(d, tool)));

    /// <summary>This process's effective user id (geteuid), or null off Linux.</summary>
    public static uint? EffectiveUser()
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }

        try
        {
            return GetEffectiveUserId();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <summary>A file's owner (statx's stx_uid), or null off Linux or if it can't be read. statx's buffer is the
    /// kernel's own layout, the same on every architecture: the owner is the 32 bits at byte 20.</summary>
    public static uint? Owner(string path)
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }

        const int atFdCwd = -100;
        const uint statxUid = 0x8;
        var buffer = new byte[256];
        var name = Encoding.UTF8.GetBytes(path + "\0");
        try
        {
            return Statx(atFdCwd, name, 0, statxUid, buffer) == 0 && (BitConverter.ToUInt32(buffer, 0) & statxUid) != 0
                ? BitConverter.ToUInt32(buffer, 20)
                : null;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null; // a C library older than glibc 2.28, without statx
        }
    }

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();

    [DllImport("libc", EntryPoint = "statx")]
    private static extern int Statx(int dirfd, byte[] path, int flags, uint mask, [Out] byte[] buffer);
}
