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
        Assert.True(watch.Elapsed < TimeSpan.FromMilliseconds(800), $"took {watch.Elapsed}");
        var read = kind == "file" ? new FilePreferences(_folder) : preferences;
        Assert.Equal("1", read.Get("a"));
        Assert.Equal("2", read.Get("b"));
        Assert.Equal("13", read.Get("c"));
        Assert.Null(preferences.Unsaved);
    }

    [Fact]
    public async Task Edits_of_two_swarfs_at_once_lose_nothing()
    {
        // Each reads, adds one and writes; two Swarfs at once, each its own copy. Read stale or written in pieces, an add
        // would be lost.
        Directory.CreateDirectory(_folder);
        const int each = 40;
        void Count(FilePreferences preferences)
        {
            for (var i = 0; i < each; i++)
            {
                preferences.Edit(p => p.Set("count", (int.Parse(p.Get("count") ?? "0", System.Globalization.CultureInfo.InvariantCulture) + 1)
                                                         .ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }
        }

        var first = new FilePreferences(_folder);
        var second = new FilePreferences(_folder);
        await Task.WhenAll(Task.Run(() => Count(first), TestContext.Current.CancellationToken), Task.Run(() => Count(second), TestContext.Current.CancellationToken));
        Assert.Equal((2 * each).ToString(System.Globalization.CultureInfo.InvariantCulture), new FilePreferences(_folder).Get("count"));
    }

    [Fact]
    public void An_edit_whose_file_cant_be_written_lasts_for_the_run_and_is_said_once()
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
        Assert.Contains("couldn't be saved", Assert.Single(told));
        Assert.Contains("couldn't be saved", preferences.Unsaved);
    }
}
