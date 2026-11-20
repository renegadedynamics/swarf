using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What updating an AppImage where it is will take (AppImageUpdates), and an update Velopack couldn't apply being said at
/// the next start (UpdateAttempt). The decisions are tested from facts on every platform; what Swarf reads of a real
/// folder, on Linux.
/// </summary>
public sealed class AppImageUpdatesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "swarf-tests", "appimage-updates " + Guid.NewGuid().ToString("N"));

    public AppImageUpdatesTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            if (!OperatingSystem.IsWindows())
            {
                foreach (var d in Directory.GetDirectories(_folder, "*", SearchOption.AllDirectories).Append(_folder))
                {
                    File.SetUnixFileMode(d, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
            }

            Directory.Delete(_folder, recursive: true);
        }
    }

    private static AppImageUpdates.Facts Mine(string folder = "/home/me/Applications") =>
        new(folder, Writable: true, Sticky: false, Me: 1000, FileOwner: 1000, FolderOwner: 1000, ReadOnly: false, NoExec: false, Pkexec: true);

    [Fact]
    public void A_folder_of_the_makers_own_is_offered_plainly()
    {
        var a = AppImageUpdates.Assess(Mine());
        Assert.Equal(AppImageUpdates.Way.Ready, a.Way);
        Assert.Equal("Swarf 0.3.0 is out: you have 0.2.0.", AppImageUpdates.Offer("0.3.0", "0.2.0", a));
    }

    [Fact]
    public void A_folder_that_isnt_the_makers_is_offered_saying_an_administrators_password_will_be_asked()
    {
        // Before, Swarf refused here and told the maker to move the AppImage; Velopack would have asked with pkexec.
        var a = AppImageUpdates.Assess(Mine("/opt/swarf") with { Writable = false, FileOwner = 0, FolderOwner = 0 });
        Assert.Equal(AppImageUpdates.Way.Administrator, a.Way);
        Assert.Equal("Swarf 0.3.0 is out: you have 0.2.0. Updating will ask for an administrator's password: its folder, /opt/swarf, isn't yours to write, so only an administrator can replace the AppImage there.",
            AppImageUpdates.Offer("0.3.0", "0.2.0", a));
    }

    [Fact]
    public void Another_users_AppImage_in_a_shared_folder_needs_an_administrator_though_the_folder_can_be_written()
    {
        // /tmp: anyone may make a file there, but its sticky bit lets only the file's owner replace it. Before, Swarf's
        // probe file passed here, and the update would have failed.
        var shared = Mine("/tmp") with { Sticky = true, FileOwner = 1001, FolderOwner = 0 };
        var a = AppImageUpdates.Assess(shared);
        Assert.Equal(AppImageUpdates.Way.Administrator, a.Way);
        Assert.Contains("the AppImage is another user's", a.Reason, StringComparison.Ordinal);

        // The maker's own file there is theirs to replace; one whose owner can't be read may need an administrator.
        Assert.Equal(AppImageUpdates.Way.Ready, AppImageUpdates.Assess(shared with { FileOwner = 1000 }).Way);
        var unknown = AppImageUpdates.Assess(shared with { FileOwner = null });
        Assert.Equal(AppImageUpdates.Way.Administrator, unknown.Way);
        Assert.Contains("may need", unknown.Reason, StringComparison.Ordinal);

        // Root replaces anything on a writable disk.
        Assert.Equal(AppImageUpdates.Way.Ready, AppImageUpdates.Assess(shared with { Me = 0 }).Way);
    }

    [Fact]
    public void Only_what_nobody_could_do_is_refused_with_the_reason_and_what_to_do()
    {
        var readOnly = AppImageUpdates.Assess(Mine("/media/me/stick") with { Writable = false, ReadOnly = true });
        Assert.Equal(AppImageUpdates.Way.Impossible, readOnly.Way);
        Assert.Contains("mounted read-only", readOnly.Reason, StringComparison.Ordinal);
        Assert.Equal(AppImageUpdates.Way.Impossible, AppImageUpdates.Assess(Mine() with { ReadOnly = true, Me = 0 }).Way);

        var noPkexec = AppImageUpdates.Assess(Mine("/opt/swarf") with { Writable = false, Pkexec = false });
        Assert.Equal(AppImageUpdates.Way.Impossible, noPkexec.Way);
        Assert.Contains("no pkexec", noPkexec.Reason, StringComparison.Ordinal);

        var said = AppImageUpdates.Refusal("0.3.0", "0.2.0", readOnly);
        Assert.StartsWith("Swarf 0.3.0 is out (you have 0.2.0), but this Swarf can't update itself: the disk its folder, /media/me/stick, is on is mounted read-only", said, StringComparison.Ordinal);
        Assert.Contains("~/Applications", said, StringComparison.Ordinal);
        Assert.Contains(AppImageUpdates.ReleasesPage, said, StringComparison.Ordinal);
    }

    [Fact]
    public void A_noexec_disk_is_said_beside_the_offer()
    {
        var a = AppImageUpdates.Assess(Mine("/media/me/stick") with { NoExec = true });
        Assert.Equal(AppImageUpdates.Way.Ready, a.Way);
        Assert.Contains("mounted noexec", AppImageUpdates.Offer("0.3.0", "0.2.0", a), StringComparison.Ordinal);
    }

    [Fact]
    public void The_mount_is_read_from_mountinfo_by_its_longest_mount_point()
    {
        const string mountinfo = """
            22 1 8:2 / / rw,relatime shared:1 - ext4 /dev/sda2 rw,errors=remount-ro
            30 22 8:17 / /media/me/My\040Stick ro,nosuid,nodev,relatime shared:2 - vfat /dev/sdb1 ro,fmask=0022
            31 22 8:18 / /media/me/scratch rw,nosuid,nodev,noexec,relatime shared:3 - ext4 /dev/sdb2 rw
            32 22 0:40 / /mnt/iso rw,relatime shared:4 - iso9660 /dev/sr0 ro
            """;
        Assert.Equal((false, false), AppImageUpdates.MountOf(mountinfo, "/home/me/Applications"));
        Assert.Equal((true, false), AppImageUpdates.MountOf(mountinfo, "/media/me/My Stick/apps"));
        Assert.Equal((false, true), AppImageUpdates.MountOf(mountinfo, "/media/me/scratch"));
        Assert.Equal((true, false), AppImageUpdates.MountOf(mountinfo, "/mnt/iso/x")); // read-only by its file system
        Assert.Equal((false, false), AppImageUpdates.MountOf(mountinfo, "/media/me/scratchpad")); // a prefix, not inside
    }

    [Fact]
    public void Of_mounts_stacked_at_one_point_the_last_listed_is_the_one_seen()
    {
        // A read-only disk mounted at /media/me/stick, then a writable one mounted over it at the same point: the later
        // hides the earlier, and mountinfo lists them in the order they were mounted.
        const string mountinfo = """
            22 1 8:2 / / rw,relatime shared:1 - ext4 /dev/sda2 rw
            40 22 8:17 / /media/me/stick ro,relatime shared:2 - vfat /dev/sdb1 ro
            41 40 8:33 / /media/me/stick rw,noexec,relatime shared:3 - ext4 /dev/sdc1 rw
            """;
        Assert.Equal((false, true), AppImageUpdates.MountOf(mountinfo, "/media/me/stick/apps"));
    }

    [Fact]
    public void A_real_folder_is_read_as_it_is()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // Unix permissions: Windows' head never runs an AppImage
        }

        var appImage = Path.Combine(_folder, "Swarf.AppImage");
        File.WriteAllText(appImage, "");
        var facts = AppImageUpdates.Gather(appImage);
        Assert.Equal(_folder, facts.Folder);
        Assert.True(facts.Writable);
        Assert.False(facts.Sticky);
        Assert.Empty(Directory.GetFiles(_folder, ".swarf-update-check-*")); // the probe is gone
        if (OperatingSystem.IsLinux())
        {
            // The owners, read with statx, are this process's user.
            Assert.NotNull(facts.Me);
            Assert.Equal(facts.Me, facts.FileOwner);
            Assert.Equal(facts.Me, facts.FolderOwner);
        }

        File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.UserWrite | UnixFileMode.StickyBit);
        Assert.True(AppImageUpdates.Gather(appImage).Sticky);

        File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        if (Environment.UserName != "root")
        {
            Assert.False(AppImageUpdates.Gather(appImage).Writable);
        }
    }

    // ----- An update Velopack couldn't apply

    private const string FailedLog = """
        [update:4120] [10:01:02] [INFO] --
        [update:4120] [10:01:02] [INFO] Starting Velopack Updater (1.2.161)
        [update:4120] [10:01:03] [ERROR] Old run's error, before this one
        [update:5230] [11:01:02] [INFO] Starting Velopack Updater (1.2.161)
        [update:5230] [11:01:04] [ERROR] An error occurred (Output { status: ExitStatus(1) }), will attempt to elevate permissions and try again...
        [update:5230] [11:01:09] [ERROR] Apply error: Error applying package: pkexec failed with status: ExitStatus(126)
        [update:5230] [11:01:09] [INFO] Starting Swarf
        """;

    [Fact]
    public void An_update_still_not_applied_at_the_next_start_is_said_with_Velopacks_words()
    {
        var recorded = UpdateAttempt.Record("0.3.0", "0.2.0");
        var said = UpdateAttempt.Outcome(recorded, "0.2.0", FailedLog, "/tmp/velopack_Swarf.log");
        Assert.Equal("Swarf couldn't update to 0.3.0, so this is still 0.2.0. Velopack, which applies updates, said: \"Apply error: Error applying package: pkexec failed with status: ExitStatus(126)\" (its log: /tmp/velopack_Swarf.log). Swarf will offer the update again; the guide's troubleshooting page says what to try.", said);

        // No log, or none from this run: still said, never lost.
        Assert.Contains("gave no reason in its log (/tmp/velopack_Swarf.log)", UpdateAttempt.Outcome(recorded, "0.2.0", null, "/tmp/velopack_Swarf.log"), StringComparison.Ordinal);
        Assert.Null(UpdateAttempt.LastError("[update:1] [10:00:00] [INFO] Starting Velopack Updater\n[update:1] [10:00:01] [INFO] fine"));
    }

    [Fact]
    public void An_update_that_happened_or_none_at_all_says_nothing()
    {
        Assert.Null(UpdateAttempt.Outcome(UpdateAttempt.Record("0.3.0", "0.2.0"), "0.3.0", FailedLog, "log"));
        Assert.Null(UpdateAttempt.Outcome(null, "0.2.0", FailedLog, "log"));
        Assert.Null(UpdateAttempt.Outcome("", "0.2.0", FailedLog, "log"));
    }

    [Fact]
    public void Another_version_starting_says_nothing_of_the_attempt_and_leaves_it()
    {
        // 0.2.0 tried to update to 0.2.1; then the maker started another copy, 0.3.0-rc, or installed it by hand.
        var recorded = UpdateAttempt.Record("0.2.1", "0.2.0");
        Assert.Null(UpdateAttempt.Outcome(recorded, "0.3.0-rc", FailedLog, "log"));
        Assert.False(UpdateAttempt.Settled(recorded, "0.3.0-rc")); // still the 0.2.0 copy's to say
        Assert.NotNull(UpdateAttempt.Outcome(recorded, "0.2.0", FailedLog, "log"));
        Assert.True(UpdateAttempt.Settled(recorded, "0.2.1"));
    }

    [Fact]
    public void A_log_without_this_runs_start_gives_no_reason_rather_than_an_old_one()
    {
        const string old = """
            [update:4120] [10:01:03] [ERROR] An error from months ago
            [update:4120] [10:01:04] [INFO] something else
            """;
        Assert.Null(UpdateAttempt.LastError(old));
        Assert.Contains("gave no reason in its log (/tmp/velopack_Swarf.log)", UpdateAttempt.Outcome(UpdateAttempt.Record("0.3.0", "0.2.0"), "0.2.0", old, "/tmp/velopack_Swarf.log"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_log_is_read_again_once_if_Velopack_hadnt_written_its_reason_yet()
    {
        // Velopack starts the old Swarf, then writes its final error: the first read finds the run started, no reason.
        var reads = new Queue<string?>([
            "[update:5230] [11:01:02] [INFO] Starting Velopack Updater (1.2.161)\n",
            FailedLog,
        ]);
        var log = await UpdateAttempt.ReadLogAsync(() => reads.Dequeue(), TimeSpan.Zero);
        Assert.Equal("Apply error: Error applying package: pkexec failed with status: ExitStatus(126)", UpdateAttempt.LastError(log!));

        // A reason found at once is read once.
        var once = 0;
        Assert.Equal(FailedLog, await UpdateAttempt.ReadLogAsync(() => { once++; return FailedLog; }, TimeSpan.Zero));
        Assert.Equal(1, once);
    }
}
