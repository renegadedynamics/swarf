using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The maker's keys kept by two Swarf windows at once (C15): each window's change merged into what is kept now, a
/// command's keys in a context by whole entries, never written over what the other kept; where both changed one, the
/// later wins and that is returned to be said; the set and the single-letter switch written only where changed; the
/// clashes answered and the changes that couldn't be read merged as sets; a read again only reading. Two preferences over
/// one file stand in for two desktop windows; one store shared, read live, for two browser tabs.
/// </summary>
public sealed class KeysTwoWindowsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "swarf-keys-two-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static KeyChord K(string text) => KeyChord.Parse(text) ?? throw new InvalidOperationException(text);

    public static TheoryData<bool> Files => [true, false];

    // Two windows' preferences: two copies of one file, each read once as it starts, or one store read live.
    private (IPreferences A, IPreferences B, Func<IPreferences> Fresh) Two(bool files)
    {
        if (files)
        {
            return (new FilePreferences(_folder), new FilePreferences(_folder), () => new FilePreferences(_folder));
        }

        var shared = new MemoryPreferences();
        return (shared, shared, () => shared);
    }

    private static KeyTable Read(IPreferences preferences) => KeyTable.Read(preferences, KeyPlace.Default).Table;

    [Theory]
    [MemberData(nameof(Files))]
    public void Changes_to_two_commands_in_two_windows_are_both_kept(bool files)
    {
        var (a, b, fresh) = Two(files);
        var ta = Read(a);
        var tb = Read(b);
        KeyTable.Keep(a, ta, ta.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
        var kept = KeyTable.Keep(b, tb, tb.Give("node.duplicate", KeyContext.Everywhere, K("Ctrl+Shift+D"), add: false));
        Assert.Empty(kept.Conflicts);
        Assert.Null(kept.SetReplaced);
        // The window that kept last has the other's too, and so does what is kept.
        Assert.Equal("F or Shift+J", kept.Table.Shown("view.fit"));
        var now = Read(fresh());
        Assert.Equal("F or Shift+J", now.Shown("view.fit"));
        Assert.Equal("Ctrl+Shift+D", now.Shown("node.duplicate"));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void One_commands_keys_changed_in_both_the_later_wins_and_is_returned_to_be_said(bool files)
    {
        var (a, b, fresh) = Two(files);
        var ta = Read(a);
        var tb = Read(b);
        KeyTable.Keep(a, ta, ta.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
        var kept = KeyTable.Keep(b, tb, tb.Give("view.fit", KeyContext.View, K("Shift+K"), add: false));
        var conflict = Assert.Single(kept.Conflicts);
        Assert.True(conflict.Replaced);
        Assert.Equal(("view.fit", KeyContext.View), (conflict.Command, conflict.Context));
        Assert.Equal(["F", "Shift+J"], conflict.Before.Select(k => k.Text).Order());
        Assert.Equal(["Shift+K"], conflict.Now.Select(k => k.Text));
        Assert.Equal("Shift+K", Read(fresh()).Shown("view.fit"));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void A_reset_over_another_windows_change_is_a_conflict_too_and_one_over_nothing_isnt(bool files)
    {
        var (a, b, fresh) = Two(files);
        var start = Read(a);
        KeyTable.Keep(a, start, start.Give("view.fit", KeyContext.View, K("Shift+J"), add: true).Give("view.peel", KeyContext.View, K("Shift+P"), add: true));
        var ta = Read(fresh());
        var tb = Read(fresh());
        KeyTable.Keep(a, ta, ta.Give("view.fit", KeyContext.View, K("Shift+L"), add: false));
        var kept = KeyTable.Keep(b, tb, tb.Reset("view.fit").Reset("view.peel"));
        var conflict = Assert.Single(kept.Conflicts);
        Assert.Equal("view.fit", conflict.Command);
        Assert.True(conflict.Replaced);
        Assert.Equal(["Shift+L"], conflict.Before.Select(k => k.Text));
        Assert.Equal(["F"], conflict.Now.Select(k => k.Text));
        var now = Read(fresh());
        Assert.Empty(now.Changes);
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void A_set_chosen_in_one_isnt_put_back_by_a_key_changed_in_the_other_and_two_choices_are_said(bool files)
    {
        var (a, b, fresh) = Two(files);
        var ta = Read(a);
        var tb = Read(b);
        KeyTable.Keep(a, ta, ta.WithSet(KeySets.Find("fusion")!).WithSingleLetters(false));
        var kept = KeyTable.Keep(b, tb, tb.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
        Assert.Null(kept.SetReplaced);
        Assert.False(kept.LettersReplaced);
        Assert.Equal("fusion", kept.Table.Set);
        var now = Read(fresh());
        Assert.Equal("fusion", now.Set);
        Assert.False(now.SingleLetters);

        // Both choose: the later wins, and what it replaced is returned.
        var tc = Read(fresh());
        var td = Read(fresh());
        KeyTable.Keep(a, tc, tc.WithSet(KeySets.Find("onshape")!).WithSingleLetters(true));
        var both = KeyTable.Keep(b, td, td.WithSet(KeySets.Find("solidworks")!).WithSingleLetters(true));
        Assert.Equal("onshape", both.SetReplaced);
        Assert.False(both.LettersReplaced); // both on: nothing replaced
        Assert.Equal("solidworks", Read(fresh()).Set);
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void Clashes_answered_and_changes_that_couldnt_be_read_are_merged_not_written_over(bool files)
    {
        var (a, b, fresh) = Two(files);
        a.Set(KeyTable.Preference, """{"format":1,"changes":[{"command":"view.fit","context":"view","keys":[["V","F"]]},{"command":"view.peel","context":"the moon","keys":[]}]}""");
        var fusion = KeySets.Find("fusion")!;
        KeyClash Clash(string command, string key) => new(new KeyRow(K(key), KeyContext.Everywhere, command, KeySource.Set), null, Removed: false);
        var start = Read(a);
        Assert.Equal(2, start.Unread.Count);
        KeyTable.Keep(a, start, start.KeptOver(fusion, [Clash("view.peel", "Ctrl+Alt+P")]));
        var ta = Read(fresh());
        var tb = Read(fresh());

        // One forgets a change that couldn't be read and remembers a clash; the other forgets the clash it had and the
        // other change. Written whole, the later would put back what the earlier took away, and lose what it added.
        KeyTable.Keep(a, ta, ta.ForgetUnread(ta.Unread[0]).KeptOver(fusion, [Clash("view.fit", "Ctrl+Alt+F")]));
        var kept = KeyTable.Keep(b, tb, tb.ForgetUnread(tb.Unread[1]).Reset("view.peel"));
        Assert.Empty(kept.Conflicts);
        var now = Read(fresh());
        Assert.Empty(now.Unread);
        Assert.Equal(["view.fit"], now.Kept.Select(k => k.Command));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void Keys_that_cant_be_read_found_as_a_change_is_kept_are_set_aside_not_written_over(bool files)
    {
        var (a, b, fresh) = Two(files);
        var tb = Read(b);
        a.Set(KeyTable.Preference, "not keys");
        var kept = KeyTable.Keep(b, tb, tb.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
        Assert.Contains(kept.Problems, p => p.Contains("couldn't be read", StringComparison.Ordinal));
        var now = fresh();
        Assert.Equal("not keys", now.Get(KeyTable.UnreadPreference));
        Assert.Equal("F or Shift+J", Read(now).Shown("view.fit"));
    }

    [Fact]
    public void Keeping_what_is_kept_already_writes_nothing()
    {
        var preferences = new FilePreferences(_folder);
        var table = Read(preferences);
        KeyTable.Keep(preferences, table, table.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
        var file = Path.Combine(_folder, "preferences.json");
        var old = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(file, old);
        var same = Read(new FilePreferences(_folder));
        var kept = KeyTable.Keep(new FilePreferences(_folder), same, same);
        Assert.True(kept.Table.Keeps(same));
        Assert.Equal(old, File.GetLastWriteTimeUtc(file));
    }

    [Fact]
    public void Kept_with_no_file_at_all_makes_it()
    {
        var preferences = new FilePreferences(_folder);
        var table = Read(preferences);
        KeyTable.Keep(preferences, table, table.Without("view.peel", KeyContext.View, K("V")));
        Assert.Null(Read(new FilePreferences(_folder)).Shown("view.peel"));
    }

    [Fact]
    public void A_read_again_only_reads()
    {
        var preferences = new FilePreferences(_folder);
        preferences.Set(KeyTable.Preference, "not keys");
        var file = Path.Combine(_folder, "preferences.json");
        var before = File.ReadAllText(file);
        var (table, problems) = KeyTable.ReadAgain(new FilePreferences(_folder), KeyPlace.Default);
        Assert.Empty(table.Changes);
        Assert.Contains(problems, p => p.Contains("couldn't be read", StringComparison.Ordinal));
        Assert.Equal(before, File.ReadAllText(file)); // not set aside: only a change of keys does that
        Assert.Null(new FilePreferences(_folder).Get(KeyTable.UnreadPreference));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void One_key_given_to_two_commands_in_two_windows_is_the_later_givers_and_the_other_losing_it_is_returned(bool fitFirst)
    {
        var (a, b, fresh) = Two(files: true);
        var ta = Read(a);
        var tb = Read(b);
        var (first, second) = fitFirst ? ("view.fit", "view.peel") : ("view.peel", "view.fit");
        KeyTable.Keep(a, ta, ta.Give(first, KeyContext.View, K("Shift+K"), add: true));
        var kept = KeyTable.Keep(b, tb, tb.Give(second, KeyContext.View, K("Shift+K"), add: true));
        var conflict = Assert.Single(kept.Conflicts);
        Assert.Equal((KeyConflictKind.Taken, first, second, "Shift+K"), (conflict.Kind, conflict.Command, conflict.Taker, conflict.Chord!.Text));
        Assert.Contains("Shift+K", conflict.Before.Select(k => k.Text));
        Assert.DoesNotContain("Shift+K", conflict.Now.Select(k => k.Text));
        var now = Read(fresh());
        Assert.Contains("Shift+K", now.Shown(second) ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("Shift+K", now.Shown(first) ?? "", StringComparison.Ordinal);
        Assert.Empty(now.Aside);
    }

    [Fact]
    public void What_another_window_kept_that_cant_be_used_is_returned_as_a_change_is_kept()
    {
        var (a, b, _) = Two(files: true);
        var tb = Read(b);
        a.Set(KeyTable.SetPreference, "nonesuch");
        var kept = KeyTable.Keep(b, tb, tb.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
        Assert.Contains(kept.Problems, p => p.Contains("“nonesuch”", StringComparison.Ordinal));
    }
}
