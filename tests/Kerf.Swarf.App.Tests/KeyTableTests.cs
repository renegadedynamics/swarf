using Avalonia.Input;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The key table (C15, proposed): chords read and written as the palette writes them, the keys that can't be bound,
/// the maker's keys kept in the preferences and read back (what can't be read falls back to Swarf's own and says so),
/// a clash resolved by giving the key over, and which keys a change makes act or fall silent.
/// </summary>
public sealed class KeyTableTests
{
    [Theory]
    [InlineData("Ctrl+Shift+F", "Ctrl+Shift+F")]
    [InlineData("Shift+E", "Shift+E")]
    [InlineData("F", "F")]
    [InlineData("[", "[")]
    [InlineData("5", "5")]
    [InlineData("Cmd+K", "Ctrl+K")]
    [InlineData("Option+Up", "Alt+Up")]
    [InlineData("F8", "F8")]
    [InlineData("Ctrl+'", "Ctrl+'")]
    [InlineData("Delete", "Delete")]
    public void A_chord_reads_and_writes_as_the_palette_writes_it(string text, string written) =>
        Assert.Equal(written, KeyChord.Parse(text)!.Text);

    [Theory]
    [InlineData("")]
    [InlineData("wheel")]
    [InlineData("Hyper+F")]
    [InlineData("Ctrl+Nothing")]
    public void What_isnt_a_key_reads_as_none(string text) => Assert.Null(KeyChord.Parse(text));

    [Fact]
    public void Cmd_is_ctrl_and_a_keypads_figure_is_the_figure_and_a_modifier_alone_is_no_chord()
    {
        Assert.Equal(new KeyChord(Key.K, Ctrl: true), KeyChord.Of(Key.K, KeyModifiers.Meta));
        Assert.Equal(new KeyChord(Key.D5), KeyChord.Of(Key.NumPad5, KeyModifiers.None));
        Assert.Null(KeyChord.Of(Key.LeftShift, KeyModifiers.Shift));
        Assert.Equal([KeyChord.Parse("F8")!, KeyChord.Parse("Ctrl+'")!], KeyChord.All("F8 or Ctrl+'"));
        Assert.Equal([new KeyChord(Key.L)], KeyChord.All("L or Alt+wheel"));
    }

    [Theory]
    [InlineData("Esc")]
    [InlineData("Tab")]
    [InlineData("Shift+Tab")]
    [InlineData("Enter")]
    [InlineData("Space")]
    [InlineData("Alt+Up")]
    [InlineData("Ctrl+Shift+Left")]
    [InlineData("Delete")]
    [InlineData("Backspace")]
    [InlineData("F1")]
    [InlineData("F2")]
    [InlineData("Menu")]
    [InlineData("Shift+F10")]
    [InlineData("Ctrl+Z")]
    [InlineData("Ctrl+Shift+Z")]
    [InlineData("Ctrl+C")]
    [InlineData("Ctrl+V")]
    [InlineData("Ctrl+A")]
    [InlineData("Ctrl+K")]
    [InlineData("Ctrl+S")]
    [InlineData("Ctrl+Shift+S")]
    [InlineData("Ctrl+W")]
    [InlineData("Ctrl+Q")]
    [InlineData("Alt+F4")]
    [InlineData("F11")]
    [InlineData("Ctrl+1")]
    [InlineData("Home")]
    public void A_key_with_a_settled_meaning_cant_be_given_to_a_command(string key) =>
        Assert.NotNull(KeyTable.Fixed(KeyChord.Parse(key)!));

    [Theory]
    [InlineData("Shift+E")]
    [InlineData("Ctrl+Shift+F")]
    [InlineData("F7")]
    [InlineData("G")]
    [InlineData("Ctrl+D")]
    [InlineData("Alt+F")]
    public void Other_keys_can_be_given(string key) => Assert.Null(KeyTable.Fixed(KeyChord.Parse(key)!));

    [Fact]
    public void Sketch_modes_letters_are_a_layer_of_their_own_said_for_a_key_given_one()
    {
        Assert.Contains("Select tool", KeyTable.InSketchMode(KeyChord.Parse("S")!), StringComparison.Ordinal);
        Assert.Contains("Centre rectangle tool", KeyTable.InSketchMode(KeyChord.Parse("Shift+R")!), StringComparison.Ordinal);
        Assert.Contains("size", KeyTable.InSketchMode(KeyChord.Parse("5")!), StringComparison.Ordinal);
        Assert.Null(KeyTable.InSketchMode(KeyChord.Parse("Shift+E")!));
        Assert.Null(KeyTable.InSketchMode(KeyChord.Parse("Ctrl+S")!));
    }

    [Fact]
    public void The_keys_swarf_adds_are_none_of_the_fixed_or_sketch_modes_or_the_palettes_own()
    {
        foreach (var (command, key) in KeyTable.Added)
        {
            var chord = KeyChord.Parse(key)!;
            Assert.Null(KeyTable.Fixed(chord));
            Assert.Null(KeyTable.InSketchMode(chord));
            Assert.True(chord is { Shift: true, Ctrl: false, Alt: false }, $"{command}'s key {key} isn't Shift and a letter.");
        }

        Assert.Equal(KeyTable.Added.Count, KeyTable.Added.Values.Distinct().Count());
        // Shift+I, a second way to copy beside Mirror's I, is sketch mode's Pattern in a line, which its tools' letters leave be.
        Assert.Equal("Shift+I", KeyTable.Added[KeyTable.PatternInALine]);
        Assert.Contains("Mirror tool", KeyTable.InSketchMode(KeyChord.Parse("I")!), StringComparison.Ordinal);
    }

    private static PaletteItem Item(string title, string? keys, Action? run = null) => new(title, "Test", "x", run ?? (() => { }), keys);

    private static readonly PaletteItem[] Items =
    [
        Item("Fit", "F"), Item("Next", "F8 or Ctrl+'"), Item("Duplicate", "Ctrl+D"), Item("Export", null),
        new("Extrude", "Features", "x", () => { }, Id: "op.extrude"),
    ];

    [Fact]
    public void The_defaults_are_the_palettes_own_and_the_ones_swarf_adds()
    {
        var applied = KeyTable.Defaults.Apply(Items);
        Assert.Equal("F", applied[0].Shortcut);
        Assert.Equal("F", applied[0].Default);
        Assert.Null(applied[3].Shortcut);
        Assert.Equal("Shift+E", applied[4].Shortcut); // added
        // The window's own handler acts on its defaults as ever: only a key added here is the table's to act on.
        Assert.Null(KeyTable.Bound(applied, KeyChord.Parse("F")!));
        Assert.Equal("Extrude", KeyTable.Bound(applied, KeyChord.Parse("Shift+E")!)?.Title);
        Assert.False(KeyTable.Freed(applied, KeyChord.Parse("F")!));
    }

    [Fact]
    public void A_key_given_to_a_command_acts_and_its_old_default_falls_silent_unless_another_has_it()
    {
        var applied = KeyTable.Defaults.Apply(Items);
        var table = KeyTable.Defaults.With(applied, "Fit", KeyChord.Parse("Shift+G"));
        applied = table.Apply(Items);
        Assert.Equal("Shift+G", applied[0].Shortcut);
        Assert.Equal("Fit", KeyTable.Bound(applied, KeyChord.Parse("Shift+G")!)?.Title);
        Assert.True(KeyTable.Freed(applied, KeyChord.Parse("F")!)); // F does nothing now
        // F given to Export: F is Export's, never Fit's.
        table = table.With(applied, "Export", KeyChord.Parse("F"));
        applied = table.Apply(Items);
        Assert.Equal("Export", KeyTable.Bound(applied, KeyChord.Parse("F")!)?.Title);
        Assert.False(KeyTable.Freed(applied, KeyChord.Parse("F")!));
    }

    [Fact]
    public void A_key_given_over_is_taken_from_the_command_that_had_it_and_a_default_given_back_is_forgotten()
    {
        var applied = KeyTable.Defaults.Apply(Items);
        Assert.Equal("Duplicate", KeyTable.Holder(applied, KeyChord.Parse("Ctrl+D")!)?.Title);
        var table = KeyTable.Defaults.With(applied, "Export", KeyChord.Parse("Ctrl+D"));
        applied = table.Apply(Items);
        Assert.Null(applied[2].Shortcut); // Duplicate gave it over
        Assert.Equal("Ctrl+D", applied[3].Shortcut);
        Assert.Equal("Export", KeyTable.Bound(applied, KeyChord.Parse("Ctrl+D")!)?.Title);

        table = table.With(applied, "Duplicate", KeyChord.Parse("Ctrl+D"));
        Assert.False(table.Mine.ContainsKey("Duplicate")); // its own default again: nothing kept
        Assert.Null(table.Mine["Export"]); // which gave it back
        Assert.Empty(table.Reset("Export").Mine);
    }

    [Fact]
    public void The_makers_keys_are_kept_and_read_back_in_a_steady_order()
    {
        var preferences = new MemoryPreferences();
        var applied = KeyTable.Defaults.Apply(Items);
        var table = KeyTable.Defaults.With(applied, "Fit", KeyChord.Parse("Shift+G")).With(applied, "Duplicate", null);
        table.Write(preferences);
        Assert.Equal("Duplicate\tnone\nFit\tShift+G\n", preferences.Get(KeyTable.Preference));
        var (read, problem) = KeyTable.Read(preferences);
        Assert.Null(problem);
        Assert.Equal(table.Mine, read.Mine);
    }

    [Theory]
    [InlineData("Fit Shift+G", "not a command and a key")]
    [InlineData("Fit\tHyper+G", "not a key Swarf knows")]
    [InlineData("Fit\tEsc", "Esc steps back")]
    [InlineData("Fit\tShift+G\nExport\tShift+G", "Shift+G is given to Fit too")]
    [InlineData("Fit\t", "no key written")]
    public void Keys_that_cant_be_read_fall_back_to_swarfs_own_and_say_so(string kept, string why)
    {
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.Preference, kept);
        var (table, problem) = KeyTable.Read(preferences);
        Assert.Empty(table.Mine);
        Assert.NotNull(problem);
        Assert.Contains(why, problem, StringComparison.Ordinal);
        Assert.Contains("Swarf's own are used", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Windows_line_endings_are_read_as_any_others()
    {
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.Preference, "Fit\tShift+G\r\nExport\tF7\r\n");
        var (table, problem) = KeyTable.Read(preferences);
        Assert.Null(problem);
        Assert.Equal(KeyChord.Parse("F7"), table.Mine["Export"]);
    }

    [Fact]
    public void A_key_kept_for_a_command_swarf_hasnt_got_is_listed()
    {
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.Preference, "Fit the whole thing\tShift+J\n");
        var (table, _) = KeyTable.Read(preferences);
        var orphan = Assert.Single(table.Orphans(table.Apply(Items)));
        Assert.Equal("Fit the whole thing", orphan.Command);
        Assert.Empty(table.Forget("Fit the whole thing").Orphans(Items));
    }
}
