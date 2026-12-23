using System.Globalization;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// An edit of the preferences as they are kept now (<see cref="IPreferences.Edit{T}"/>, C15): the file read again under
/// its lock, what the edit set written in one atomic write and nothing if it set nothing or threw, an edit inside an edit
/// part of it; the same promise from preferences read live (the browser's local storage) and from a run's own memory.
/// </summary>
public sealed class PreferencesEditTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "swarf-edit-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string File_ => Path.Combine(_folder, "preferences.json");

    // Preferences read afresh at every look, with no edit of their own: as the browser's local storage is.
    private sealed class Live : IPreferences
    {
        public Dictionary<string, string> Kept { get; } = new(StringComparer.Ordinal);

        public int Writes { get; private set; }

        public string? Get(string key) => Kept.GetValueOrDefault(key);

        public void Set(string key, string value)
        {
            Writes++;
            Kept[key] = value;
        }
    }

    public static TheoryData<string> Kinds => ["file", "memory", "live"];

    private IPreferences Make(string kind) => kind switch
    {
        "file" => new FilePreferences(_folder),
        "memory" => new MemoryPreferences(),
        _ => new Live(),
    };

    [Fact]
    public void An_edit_reads_what_another_swarf_kept_since_and_keeps_both()
    {
        Directory.CreateDirectory(_folder);
        var first = new FilePreferences(_folder);
        var second = new FilePreferences(_folder);
        first.Set("a", "1");
        // The second's own copy hasn't it; its edit reads the file as it is now.
        var seen = second.Edit(p =>
        {
            p.Set("b", p.Get("a") + "+");
            return p.Get("a");
        });
        Assert.Equal("1", seen);
        var after = new FilePreferences(_folder);
        Assert.Equal("1", after.Get("a"));
        Assert.Equal("1+", after.Get("b"));
        Assert.Equal("1", second.Get("a")); // taken up
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void An_edit_that_throws_keeps_nothing_and_the_exception_goes_on(string kind)
    {
        var preferences = Make(kind);
        preferences.Set("a", "1");
        var thrown = Assert.Throws<InvalidOperationException>(() => preferences.Edit<bool>(p =>
        {
            p.Set("a", "2");
            p.Set("b", "3");
            throw new InvalidOperationException("half done");
        }));
        Assert.Equal("half done", thrown.Message);
        Assert.Equal("1", preferences.Get("a"));
        Assert.Null(preferences.Get("b"));
        if (kind == "file")
        {
            var again = new FilePreferences(_folder);
            Assert.Equal("1", again.Get("a"));
            Assert.Null(again.Get("b"));
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void An_edit_that_sets_nothing_writes_nothing(string kind)
    {
        var preferences = Make(kind);
        Assert.Equal("none", preferences.Edit(p => p.Get("a") ?? "none"));
        if (kind == "file")
        {
            // The file missing: not made for nothing.
            Assert.False(File.Exists(File_));
            preferences.Set("a", "1");
            var old = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(File_, old);
            preferences.Edit(p => p.Set("a", "1")); // set to what it is: nothing changed
            Assert.Equal(old, File.GetLastWriteTimeUtc(File_));
        }
        else if (preferences is Live live)
        {
            ((IPreferences)live).Edit(p => p.Set("a", "1"));
            ((IPreferences)live).Edit(p => p.Set("a", "1"));
            Assert.Equal(1, live.Writes);
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void An_edit_inside_an_edit_is_part_of_it(string kind)
    {
        var preferences = Make(kind);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        preferences.Edit(p =>
        {
            p.Set("a", "1");
            // Through the outer preferences too, as code that only has them would: the lock isn't taken again (taking it
            // again would wait for itself, and then fail).
            preferences.Set("b", "2");
            p.Edit(q => q.Set("c", q.Get("a") + "3"));
        });
        Assert.True(watch.Elapsed < TimeSpan.FromMilliseconds(800 * Machine.Slower), $"took {watch.Elapsed}");
        var read = kind == "file" ? new FilePreferences(_folder) : preferences;
        Assert.Equal("1", read.Get("a"));
        Assert.Equal("2", read.Get("b"));
        Assert.Equal("13", read.Get("c"));
        Assert.Null(preferences.Unsaved);
    }

    [Fact]
    public async Task Edits_of_two_swarfs_at_once_lose_nothing()
    {
        // Each reads, adds one and writes, and sets a key of its own; two Swarfs at once, each its own copy. Read stale or
        // written in pieces, an add would be lost; a key of its own is never lost, even by an edit that waited too long
        // for the lock (it is written by the next).
        Directory.CreateDirectory(_folder);
        const int each = 40;
        async Task Count(FilePreferences preferences, string who)
        {
            for (var i = 0; i < each; i++)
            {
                preferences.Edit(p =>
                {
                    p.Set("count", (int.Parse(p.Get("count") ?? "0", CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture));
                    p.Set($"{who}.{i}", "yes");
                });
                await Task.Yield();
            }

            preferences.Set($"{who}.done", "yes"); // a last edit, which writes any that waited
        }

        var first = new FilePreferences(_folder);
        var second = new FilePreferences(_folder);
        await Task.WhenAll(Task.Run(() => Count(first, "first"), TestContext.Current.CancellationToken), Task.Run(() => Count(second, "second"), TestContext.Current.CancellationToken));
        var kept = new FilePreferences(_folder);
        Assert.All(Enumerable.Range(0, each), i => Assert.Equal(("yes", "yes"), (kept.Get($"first.{i}"), kept.Get($"second.{i}"))));
        Assert.Null(first.Unsaved);
        Assert.Null(second.Unsaved);
        // With no edit kept waiting past the lock's wait (five seconds), none of the adds is lost either.
        Assert.Equal((2 * each).ToString(CultureInfo.InvariantCulture), kept.Get("count"));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void An_edit_inside_an_edit_that_throws_keeps_none_of_its_own_and_the_outer_goes_on(string kind)
    {
        var preferences = Make(kind);
        preferences.Edit(p =>
        {
            p.Set("a", "1");
            Assert.Throws<InvalidOperationException>(() => p.Edit<bool>(q =>
            {
                q.Set("b", "2");
                throw new InvalidOperationException("half done");
            }));
            if (kind == "file")
            {
                // Through the outer preferences, as code that only has them would.
                Assert.Throws<InvalidOperationException>(() => preferences.Edit<bool>(q =>
                {
                    q.Set("c", "3");
                    throw new InvalidOperationException("half done");
                }));
            }

            Assert.Null(p.Get("b"));
            p.Set("d", "4");
        });
        var read = kind == "file" ? new FilePreferences(_folder) : preferences;
        Assert.Equal(("1", null, null, "4"), (read.Get("a"), read.Get("b"), read.Get("c"), read.Get("d")));
    }

    [Fact]
    public void A_change_that_couldnt_be_saved_wins_over_the_file_until_it_is_saved()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // a folder made read-only by its mode: the Mac and Linux
        }

        Directory.CreateDirectory(_folder);
        var told = new List<string>();
        var preferences = new FilePreferences(_folder) { Report = told.Add };
        preferences.Set("a", "1");
        File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            preferences.Set("a", "2");
            Assert.NotNull(preferences.Unsaved);
            Assert.Equal("2", preferences.Get("a"));
            // Read again under the lock, the file's older value doesn't put it back.
            Assert.Equal("2", preferences.Edit(p => p.Get("a")));
            Assert.Equal("2", preferences.Get("a"));
        }
        finally
        {
            File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        Assert.Equal("1", new FilePreferences(_folder).Get("a"));
        preferences.Set("b", "3");
        var kept = new FilePreferences(_folder);
        Assert.Equal(("2", "3"), (kept.Get("a"), kept.Get("b")));
        Assert.Null(preferences.Unsaved);
        Assert.False(preferences.Pending);
        Assert.Empty(told); // the store doesn't say it: the window does, knowing of its keys too

        // Saved, it is the file's again: another Swarf's later change is taken up.
        new FilePreferences(_folder).Set("a", "4");
        Assert.Equal("4", preferences.Edit(p => p.Get("a")));
    }

    [Fact]
    public void A_change_that_waited_too_long_for_the_lock_is_written_by_a_later_edit()
    {
        Directory.CreateDirectory(_folder);
        var preferences = new FilePreferences(_folder) { LockWait = TimeSpan.FromMilliseconds(100) };
        preferences.Set("a", "1");
        using (new FileStream(Path.Combine(_folder, "preferences.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            preferences.Set("a", "2"); // another Swarf stuck writing
            Assert.NotNull(preferences.Unsaved);
        }

        Assert.Equal("1", new FilePreferences(_folder).Get("a"));
        preferences.Set("b", "3");
        var kept = new FilePreferences(_folder);
        Assert.Equal(("2", "3"), (kept.Get("a"), kept.Get("b")));
    }

    [Fact]
    public void An_edit_whose_file_cant_be_written_lasts_for_the_run_and_waits()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "preferences.json"));
        var told = new List<string>();
        var preferences = new FilePreferences(_folder) { Report = told.Add };
        preferences.Edit(p =>
        {
            p.Set("a", "1");
            p.Set("b", "2");
        });
        preferences.Edit(p => p.Set("a", "3"));
        Assert.Equal("3", preferences.Get("a"));
        Assert.Equal("2", preferences.Get("b"));
        Assert.Empty(told);
        Assert.True(preferences.Pending);
        Assert.Contains("couldn't be saved", preferences.Unsaved);
    }

    // Another Swarf stuck writing: the lock held, so an edit's change can't be saved.
    private FileStream Held() => new(Path.Combine(_folder, "preferences.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

    [Fact]
    public void A_change_that_couldnt_be_saved_is_replaced_by_a_later_one_from_another_swarf_and_that_is_reported()
    {
        Directory.CreateDirectory(_folder);
        var preferences = new FilePreferences(_folder) { LockWait = TimeSpan.FromMilliseconds(100) };
        preferences.Set("a", "1");
        using (Held())
        {
            preferences.Set("a", "2");
        }

        // Not moved on: still this run's own, and the file's is what it is a change of.
        Assert.Equal(("2", "1"), preferences.Edit(p => (p.Get("a"), p.Kept("a"))));
        Assert.Empty(preferences.TakeSuperseded());

        new FilePreferences(_folder).Set("a", "3"); // another Swarf, later
        Assert.Equal("3", preferences.Edit(p => p.Get("a")));
        Assert.Equal(["a"], preferences.TakeSuperseded());
        Assert.Empty(preferences.TakeSuperseded()); // said once
        preferences.Set("b", "4");
        var kept = new FilePreferences(_folder);
        Assert.Equal(("3", "4"), (kept.Get("a"), kept.Get("b")));
    }

    [Fact]
    public void Put_off_but_not_saved_then_answered_in_another_swarf_stays_answered()
    {
        Directory.CreateDirectory(_folder);
        var preferences = new FilePreferences(_folder) { LockWait = TimeSpan.FromMilliseconds(100) };
        using (Held())
        {
            Assert.True(preferences.SetUnless("first-run.program", "later", "answered"));
        }

        new FilePreferences(_folder).Set("first-run.program", "answered");
        Assert.False(preferences.SetUnless("first-run.program", "later", "answered"));
        preferences.Set("theme", "dark");
        Assert.Equal("answered", new FilePreferences(_folder).Get("first-run.program"));
    }
}
