using System.Text.RegularExpressions;
using Avalonia.Input;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The key table (C15's keys and navigation, D1 to D8): chords read and written as the palette writes them, figures and
/// punctuation read by their place on the keyboard; Swarf's own rows, every one in a context, none twice; a press looked
/// up in its contexts, most particular first, a one-character key only where the model has the focus and the switch is
/// on; the keys that can't be given, by context, head and platform; the maker's changes kept in the preferences and read
/// back, whatever can't be read said and Swarf's own used; and a clash given over only when the maker says so.
/// </summary>
public sealed class KeyTableTests
{
    private static KeyChord K(string text) => KeyChord.Parse(text) ?? throw new InvalidOperationException(text);

    private static readonly KeyLookup InTheView = new([KeyContext.View, KeyContext.Everywhere], ModelFocused: true, BackspaceDeletes: false);
    private static readonly KeyLookup Sketching = new([KeyContext.Sketching, KeyContext.View, KeyContext.Everywhere], ModelFocused: true, BackspaceDeletes: false);
    private static readonly KeyLookup Elsewhere = new([KeyContext.Everywhere], ModelFocused: false, BackspaceDeletes: false);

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
    [InlineData("Ctrl+Alt+Shift+Up", "Ctrl+Alt+Shift+Up")]
    public void A_chord_reads_and_writes_as_the_palette_writes_it(string text, string written) => Assert.Equal(written, K(text).Text);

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
    }

    [Theory]
    // A German keyboard's ü is where a US one has [; a French one's & is the 1 key, its ( the 5; a UK keyboard's # is
    // where a US one's \ is. Each is the key in that place, whatever the layout calls it.
    [InlineData(Key.Oem1, PhysicalKey.BracketLeft, KeyModifiers.None, "[")]
    [InlineData(Key.Oem4, PhysicalKey.Minus, KeyModifiers.None, "-")]
    [InlineData(Key.D1, PhysicalKey.Digit1, KeyModifiers.Shift, "Shift+1")]
    [InlineData(Key.Oem7, PhysicalKey.Digit5, KeyModifiers.None, "5")]
    [InlineData(Key.OemQuestion, PhysicalKey.Backslash, KeyModifiers.None, "\\")]
    [InlineData(Key.OemQuotes, PhysicalKey.Quote, KeyModifiers.Meta, "Ctrl+'")]
    // A letter is the letter the layout gives: a French keyboard's A is where a US one has Q.
    [InlineData(Key.A, PhysicalKey.Q, KeyModifiers.None, "A")]
    public void Figures_and_punctuation_are_read_by_their_place_and_letters_by_the_layout(Key key, PhysicalKey physical, KeyModifiers modifiers, string chord) =>
        Assert.Equal(chord, KeyChord.Of(key, modifiers, physical)!.Text);

    [Theory]
    [InlineData("F", true)]
    [InlineData("Shift+E", true)]
    [InlineData("5", true)]
    [InlineData("Shift+1", true)]
    [InlineData("[", true)]
    [InlineData("Ctrl+D", false)]
    [InlineData("Alt+F", false)]
    [InlineData("F8", false)]
    [InlineData("Space", false)]
    [InlineData("Up", false)]
    public void One_character_keys_are_letters_figures_and_punctuation_with_shift_or_alone(string key, bool single) =>
        Assert.Equal(single, K(key).SingleCharacter);

    [Fact]
    public void A_label_is_learnt_from_a_plain_press_learnt_again_as_the_layout_changes_and_forgotten_for_a_dead_key()
    {
        var labels = new KeyLabels();
        var bracket = K("[");
        Assert.True(labels.UsLabel(bracket.Key));
        Assert.Equal("[ (US label)", bracket.Label(labels)); // marked: it may not be what the maker's key shows
        labels.Learn(KeyModifiers.Shift, PhysicalKey.BracketLeft, "Ü"); // with Shift: the key's other character, not learnt
        Assert.True(labels.UsLabel(bracket.Key));
        labels.Learn(KeyModifiers.None, PhysicalKey.BracketLeft, "ü"); // German
        Assert.Equal("Ctrl+Ü", K("Ctrl+[").Label(labels));
        Assert.False(labels.UsLabel(bracket.Key));
        labels.Learn(KeyModifiers.None, PhysicalKey.BracketLeft, "["); // the layout changed to UK
        Assert.Equal("[", bracket.Label(labels));
        labels.Learn(KeyModifiers.None, PhysicalKey.BracketLeft, "ü");
        labels.Learn(KeyModifiers.None, PhysicalKey.BracketLeft, null); // French: a dead key (^), typing nothing yet
        Assert.True(labels.UsLabel(bracket.Key));
        Assert.Equal("[ (US label)", bracket.Label(labels));
        labels.Learn(KeyModifiers.None, PhysicalKey.Digit1, "&"); // French
        Assert.Equal("Shift+1", K("Shift+1").Label(labels)); // a figure is always its figure (Keys 5), never "Shift+&"
        labels.Learn(KeyModifiers.None, PhysicalKey.Q, "a"); // a letter is never relabelled
        Assert.Equal("A", K("A").Label(labels));
    }

    // ----- Swarf's own

    [Fact]
    public void Swarfs_own_keys_have_no_clash_and_no_one_character_key_outside_the_view_or_a_sketch()
    {
        Assert.Null(KeyTable.Defaults.Clash());
        Assert.DoesNotContain(SwarfKeys.Rows, r => r.Chord.SingleCharacter && r.Context is not (KeyContext.View or KeyContext.Sketching or KeyContext.Pointer));
        Assert.All(SwarfKeys.Rows, r => Assert.Equal(KeySource.SwarfsOwn, r.Source));
        Assert.All(SwarfKeys.Rows, r => Assert.False(string.IsNullOrWhiteSpace(r.Why), $"{r.Chord} for {r.Command} says no why."));
    }

    [Fact]
    public void Every_command_id_is_unique_and_area_dot_verb_in_hyphened_lower_case()
    {
        var shape = new Regex("^[a-z]+\\.[a-z0-9]+(-[a-z0-9]+)*$");
        Assert.Equal(SwarfKeys.Commands.Count, SwarfKeys.Commands.Distinct(StringComparer.Ordinal).Count());
        Assert.All(SwarfKeys.Commands, id => Assert.Matches(shape, id));
        Assert.All(SwarfKeys.HeadOnly.Keys, id => Assert.Contains(id, SwarfKeys.Commands));
        Assert.All(Enum.GetValues<SketchTool>(), t => Assert.Contains(SwarfKeys.Tool(t), SwarfKeys.Commands));
    }

    [Theory]
    // Ctrl+1 to 8: the desktop's to give in the view; the browsers' tab keys; fixed outside the view everywhere.
    [InlineData("Ctrl+1", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, false)]
    [InlineData("Ctrl+8", KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac, false)]
    [InlineData("Ctrl+1", KeyContext.View, KeyHead.Browser, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+1", KeyContext.View, KeyHead.VsCodeViewer, KeyPlatform.Linux, true)]
    [InlineData("Ctrl+1", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Windows, true)]
    // The arrows: the view's to give; the graph's and a list's elsewhere.
    [InlineData("Up", KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac, false)]
    [InlineData("Shift+Left", KeyContext.Sketching, KeyHead.Browser, KeyPlatform.Windows, false)]
    [InlineData("Alt+Right", KeyContext.View, KeyHead.VsCodeViewer, KeyPlatform.Mac, false)]
    [InlineData("Up", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Alt+Up", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Windows, true)]
    // Ctrl+arrows: Windows' and Linux's to give in the view; macOS's (moving between desktops) and VS Code's.
    [InlineData("Ctrl+Left", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, false)]
    [InlineData("Ctrl+Left", KeyContext.View, KeyHead.Desktop, KeyPlatform.Linux, false)]
    [InlineData("Ctrl+Left", KeyContext.View, KeyHead.Browser, KeyPlatform.Windows, false)]
    [InlineData("Ctrl+Left", KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac, true)]
    [InlineData("Ctrl+Left", KeyContext.View, KeyHead.Browser, KeyPlatform.Mac, true)]
    [InlineData("Ctrl+Left", KeyContext.View, KeyHead.VsCodeViewer, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+Shift+Left", KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac, false)]
    // Space, Enter, Home, End, Page Up and Page Down: the view's to give, fixed elsewhere.
    [InlineData("Space", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, false)]
    [InlineData("Space", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Enter", KeyContext.View, KeyHead.Browser, KeyPlatform.Windows, false)]
    [InlineData("Enter", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Home", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, false)]
    [InlineData("Page Down", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Windows, true)]
    // Always fixed.
    [InlineData("Esc", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Tab", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Shift+Tab", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Delete", KeyContext.Sketching, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Backspace", KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac, true)]
    [InlineData("F1", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("F2", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Menu", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Shift+F10", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("F10", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("F11", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Alt+F4", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+Z", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+Shift+Z", KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac, true)]
    [InlineData("Ctrl+C", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+V", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+A", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+K", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+S", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+Shift+S", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+W", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+Q", KeyContext.View, KeyHead.Desktop, KeyPlatform.Linux, true)]
    [InlineData("Ctrl+P", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+Space", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("=", KeyContext.Sketching, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("-", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, true)]
    // The platform's own, Cmd on a Mac: hide and minimise.
    [InlineData("Ctrl+H", KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac, true)]
    [InlineData("Ctrl+M", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Mac, true)]
    [InlineData("Ctrl+H", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, false)]
    [InlineData("Ctrl+M", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Linux, false)]
    [InlineData("Ctrl+H", KeyContext.View, KeyHead.Browser, KeyPlatform.Windows, true)]
    // A browser's: a new tab, the address, reload.
    [InlineData("Ctrl+T", KeyContext.Everywhere, KeyHead.Browser, KeyPlatform.Linux, true)]
    [InlineData("Ctrl+T", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Linux, false)]
    [InlineData("Ctrl+L", KeyContext.View, KeyHead.VsCodeViewer, KeyPlatform.Windows, true)]
    // GNOME's window keys.
    [InlineData("Alt+F2", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Linux, true)]
    [InlineData("Alt+F2", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Windows, false)]
    // VS Code's own.
    [InlineData("Ctrl+Shift+P", KeyContext.Everywhere, KeyHead.VsCodeViewer, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+B", KeyContext.View, KeyHead.VsCodeViewer, KeyPlatform.Mac, true)]
    [InlineData("Ctrl+B", KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac, false)]
    // A text box keeps what it types and edits with; a chord with Ctrl or Alt it has no use for can be given there.
    [InlineData("J", KeyContext.TextBox, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Shift+J", KeyContext.TextBox, KeyHead.Desktop, KeyPlatform.Windows, true)]
    [InlineData("Ctrl+J", KeyContext.TextBox, KeyHead.Desktop, KeyPlatform.Windows, false)]
    // Free.
    [InlineData("Shift+E", KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows, false)]
    [InlineData("Ctrl+Shift+F", KeyContext.Everywhere, KeyHead.Browser, KeyPlatform.Mac, false)]
    [InlineData("F7", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Windows, false)]
    [InlineData("G", KeyContext.Sketching, KeyHead.Desktop, KeyPlatform.Windows, false)]
    [InlineData("Ctrl+D", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Windows, false)]
    [InlineData("Alt+F", KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Mac, false)]
    public void What_cant_be_given_is_by_context_head_and_platform(string key, KeyContext context, KeyHead head, KeyPlatform platform, bool refused) =>
        Assert.Equal(refused, KeyTable.Fixed(K(key), context, head, platform) is not null);

    [Fact]
    public void A_refusal_names_the_key_as_the_platform_does()
    {
        Assert.Contains("Cmd+H is macOS's", KeyTable.Fixed(K("Ctrl+H"), KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac), StringComparison.Ordinal);
        Assert.Contains("Cmd+Left is macOS's", KeyTable.Fixed(K("Ctrl+Left"), KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac), StringComparison.Ordinal);
        Assert.Contains("Ctrl+Z is every text box's", KeyTable.Fixed(K("Ctrl+Z"), KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows), StringComparison.Ordinal);
        Assert.Contains("Cmd+Z is every text box's", KeyTable.Fixed(K("Ctrl+Z"), KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac), StringComparison.Ordinal);
    }

    // ----- Looking a key up

    [Fact]
    public void A_key_is_looked_up_in_its_most_particular_context_first()
    {
        var keys = KeyTable.Defaults;
        Assert.Equal("view.model-behind", keys.Find(K("G"), InTheView)?.Command);
        Assert.Equal("sketch.polygon", keys.Find(K("G"), Sketching)?.Command); // sketch mode's tool, ahead of the view's letter
        Assert.Equal("view.model-behind", keys.Find(K("Shift+G"), InTheView)?.Command);
        Assert.Equal("view.model-behind", keys.Find(K("Shift+G"), Sketching)?.Command); // in every mode (owner, 1 December 2026)
        Assert.Equal("view.fit", keys.Find(K("F"), Sketching)?.Command); // the view's letters still act in sketch mode, where no tool has them
        Assert.Equal("sketch.delete", keys.Find(K("Delete"), Sketching)?.Command);
        Assert.Equal("node.delete", keys.Find(K("Delete"), InTheView)?.Command);
        Assert.Equal("node.duplicate", keys.Find(K("Ctrl+D"), Elsewhere)?.Command);
        Assert.Equal("app.step-back", keys.Find(K("Esc"), Elsewhere)?.Command);
        Assert.Equal("select.previous", keys.Find(K("Up"), InTheView)?.Command); // the graph's, until the view has arrows of its own
    }

    [Fact]
    public void A_one_character_key_acts_only_where_the_model_has_the_focus_and_the_switch_is_on()
    {
        var keys = KeyTable.Defaults;
        Assert.Null(keys.Find(K("F"), Elsewhere with { Contexts = [KeyContext.View, KeyContext.Everywhere] }));
        Assert.Null(keys.Find(K("Shift+E"), Elsewhere with { Contexts = [KeyContext.View, KeyContext.Everywhere] }));
        var off = keys.WithSingleLetters(false);
        Assert.Null(off.Find(K("F"), InTheView));
        Assert.Null(off.Find(K("Shift+E"), InTheView)); // Shift with a letter is one character too
        Assert.Null(off.Find(K("5"), InTheView));
        Assert.Null(off.Find(K("L"), Sketching));
        Assert.Equal("node.duplicate", off.Find(K("Ctrl+D"), InTheView)?.Command); // Ctrl and Alt chords still work
        Assert.Equal("node.move-up", off.Find(K("Alt+Up"), InTheView)?.Command);
        Assert.Equal("problems.next", off.Find(K("F8"), InTheView)?.Command);
    }

    [Fact]
    public void Backspace_deletes_the_node_only_where_it_is_the_delete_key_and_the_sketchs_selection_in_sketch_mode()
    {
        var keys = KeyTable.Defaults;
        Assert.Null(keys.Find(K("Backspace"), InTheView));
        Assert.Equal("node.delete", keys.Find(K("Backspace"), InTheView with { BackspaceDeletes = true })?.Command);
        Assert.Equal("sketch.delete", keys.Find(K("Backspace"), Sketching)?.Command);
        Assert.Equal("Delete", keys.Shown("node.delete")); // a Mac's keyboard calls Backspace delete
    }

    // ----- The maker's keys

    [Fact]
    public void Several_keys_a_change_replacing_a_commands_keys_and_put_back()
    {
        var keys = KeyTable.Defaults;
        Assert.Equal("F8 or Ctrl+'", keys.Shown("problems.next"));
        Assert.Equal("L or Alt+wheel", keys.Shown("view.list-under"));
        Assert.Equal("G or Shift+G", keys.Shown("view.model-behind"));
        var added = keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: true);
        Assert.Equal("F or Shift+J", added.Shown("view.fit"));
        Assert.Equal("F", KeyTable.Own("view.fit"));
        var changed = keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: false);
        Assert.Equal("Shift+J", changed.Shown("view.fit"));
        Assert.Null(changed.Find(K("F"), InTheView)); // a default moved away does nothing
        Assert.Equal("view.fit", changed.Find(K("Shift+J"), InTheView)?.Command);
        Assert.Equal(KeySource.Mine, changed.Find(K("Shift+J"), InTheView)?.Source);
        Assert.Equal("F", changed.Reset("view.fit").Shown("view.fit"));
        Assert.Empty(changed.Give("view.fit", KeyContext.View, K("F"), add: false).Changes); // its own key again: no change kept
        Assert.Null(changed.Without("view.fit", KeyContext.View, K("Shift+J")).Shown("view.fit"));
    }

    [Fact]
    public void A_key_given_over_is_taken_from_its_holder_in_that_context_only()
    {
        var keys = KeyTable.Defaults;
        Assert.Equal("op.extrude", keys.Holder(K("Shift+E"), KeyContext.View)?.Command);
        var given = keys.Give("view.fit", KeyContext.View, K("Shift+E"), add: false);
        Assert.Equal("E", given.Shown("op.extrude")); // its other key kept
        Assert.Equal("view.fit", given.Find(K("Shift+E"), InTheView)?.Command);
        Assert.Null(given.Clash());
        // G in the view to Fit: the Polygon tool keeps G in sketch mode, and the rest of the model keeps Shift+G.
        var g = keys.Give("view.fit", KeyContext.View, K("G"), add: false);
        Assert.Equal("sketch.polygon", g.Find(K("G"), Sketching)?.Command);
        Assert.Equal("Shift+G", g.Shown("view.model-behind"));
    }

    [Fact]
    public void A_one_character_key_given_to_a_command_of_everywhere_acts_in_the_view()
    {
        Assert.Equal(KeyContext.Everywhere, KeyTable.Home("file.import"));
        Assert.Equal(KeyContext.View, KeyTable.Where("file.import", K("J")));
        Assert.Equal(KeyContext.Everywhere, KeyTable.Where("file.import", K("Ctrl+J")));
        Assert.Equal(KeyContext.Sketching, KeyTable.Home("sketch.relation-horizontal"));
        Assert.Equal(KeyContext.View, KeyTable.Home("view.grid"));
        Assert.Equal(KeyContext.Everywhere, KeyTable.Home("node.suppress")); // a toggle's state: its toggle's
    }

    [Fact]
    public void A_shadowed_key_is_said_naming_both_commands_and_both_contexts()
    {
        string Title(string id) => id switch { "view.fit" => "Fit", "sketch.polygon" => "Polygon", "file.import" => "Import", "node.duplicate" => "Duplicate", _ => id };
        var keys = KeyTable.Defaults;
        var g = keys.Give("view.fit", KeyContext.View, K("G"), add: false).Shadowing(K("G"), KeyContext.View, "view.fit", Title);
        Assert.Equal("In sketch mode G stays Polygon's (sketching's keys come first); in the view outside sketch mode it is Fit's.", g);
        var j = keys.Give("file.import", KeyContext.Everywhere, K("Ctrl+J"), add: false).Give("view.fit", KeyContext.View, K("Ctrl+J"), add: true);
        Assert.Equal("With the view or the graph focused Ctrl+J is Fit's; elsewhere it stays Import's (everywhere).",
                     j.Shadowing(K("Ctrl+J"), KeyContext.View, "view.fit", Title));
        var d = keys.Give("sketch.polygon", KeyContext.Sketching, K("Ctrl+D"), add: true);
        Assert.Equal("In sketch mode Ctrl+D is Polygon's; outside sketch mode it stays Duplicate's (everywhere).",
                     d.Shadowing(K("Ctrl+D"), KeyContext.Sketching, "sketch.polygon", Title));
        Assert.Null(keys.Shadowing(K("Shift+J"), KeyContext.View, "view.fit", Title));
    }

    [Fact]
    public void A_toggles_states_show_and_follow_its_key()
    {
        var keys = KeyTable.Defaults.Give("node.suppress", KeyContext.Everywhere, K("Ctrl+Shift+U"), add: false);
        Assert.Equal("Ctrl+Shift+U", keys.Shown("node.suppress-toggle"));
        Assert.Equal("Ctrl+Shift+U", keys.Shown("node.unsuppress"));
        Assert.Equal("node.suppress-toggle", Assert.Single(keys.Changes).Command);
    }

    // ----- Kept on this machine

    private static (KeyTable Table, IReadOnlyList<string> Problems, string? Unread) Read(string? keys, string? set = null, string? letters = null,
        KeyHead head = KeyHead.Desktop, KeyPlatform platform = KeyPlatform.Windows)
    {
        var preferences = new MemoryPreferences();
        if (keys is not null)
        {
            preferences.Set(KeyTable.Preference, keys);
        }

        if (set is not null)
        {
            preferences.Set(KeyTable.SetPreference, set);
        }

        if (letters is not null)
        {
            preferences.Set(KeyTable.SingleLettersPreference, letters);
        }

        return KeyTable.Read(preferences, new KeyPlace(head, platform));
    }

    [Fact]
    public void The_makers_keys_are_kept_as_the_set_the_switch_and_the_changes_and_read_back()
    {
        var table = KeyTable.Defaults.Give("view.fit", KeyContext.View, K("Shift+J"), add: true).Give("node.duplicate", KeyContext.Everywhere, K("Ctrl+Shift+D"), add: false)
                                     .Without("view.peel", KeyContext.View, K("V")).WithSingleLetters(false);
        var preferences = new MemoryPreferences();
        table.Write(preferences);
        Assert.Equal("swarf", preferences.Get(KeyTable.SetPreference));
        Assert.Equal("off", preferences.Get(KeyTable.SingleLettersPreference));
        // Kept as what each change adds to and takes from the keys below it (keys step 4), never a copy of them.
        Assert.Equal("""{"format":2,"changes":[{"command":"node.duplicate","context":"everywhere","add":[["Ctrl+Shift+D"]],"remove":[["Ctrl+D"]]},""" +
                     """{"command":"view.fit","context":"view","add":[["Shift+J"]]},{"command":"view.peel","context":"view","remove":[["V"]]}]}""",
                     preferences.Get(KeyTable.Preference));
        var (read, problems, unread) = KeyTable.Read(preferences, KeyPlace.Default);
        Assert.Empty(problems);
        Assert.Null(unread);
        Assert.False(read.SingleLetters);
        Assert.Equal("F or Shift+J", read.Shown("view.fit"));
        Assert.Equal("Ctrl+Shift+D", read.Shown("node.duplicate"));
        Assert.Null(read.Shown("view.peel"));

        KeyTable.Defaults.Write(preferences);
        Assert.Equal("", preferences.Get(KeyTable.Preference));
        Assert.Equal("on", preferences.Get(KeyTable.SingleLettersPreference));
    }

    [Fact]
    public void A_kept_value_written_on_windows_reads_the_same()
    {
        var (table, problems, _) = Read("{\r\n  \"format\": 1,\r\n  \"changes\": [\r\n    {\"command\": \"view.fit\", \"context\": \"view\", \"keys\": [[\"Shift+J\"]]}\r\n  ]\r\n}\r\n");
        Assert.Empty(problems);
        Assert.Equal("Shift+J", table.Shown("view.fit"));
    }

    [Theory]
    [InlineData("nonsense", "they aren't in the form Swarf keeps them in")]
    [InlineData("view.fit\tShift+J\n", "older form")]
    [InlineData("""{"format":3,"changes":[]}""", "form 3")]
    [InlineData("""{"changes":[]}""", "they aren't in the form")]
    public void A_value_that_isnt_the_form_at_all_is_handed_back_untouched_to_be_set_aside_and_swarfs_own_used(string kept, string why)
    {
        var (table, problems, unread) = Read(kept);
        Assert.Empty(table.Changes);
        Assert.Equal(kept, unread);
        Assert.Contains(why, Assert.Single(problems), StringComparison.Ordinal);
        Assert.Contains("set aside, untouched", problems[0], StringComparison.Ordinal);
    }

    // A good change beside the one that can't be read: it applies.
    private const string Good = """{"command":"view.peel","context":"view","keys":[["Shift+U"]]}""";

    [Theory]
    [InlineData("""{"command":"view.fit","keys":[["F"]]}""", "not a command, a context and its keys")]
    [InlineData("""{"command":"view.fit","context":"the moon","keys":[["F"]]}""", "isn't a place keys act in")]
    [InlineData("""{"command":"view.fit","context":"view","keys":[["Hyper+F"]]}""", "isn't a key Swarf knows")]
    [InlineData("""{"command":"view.fit","context":"view","keys":["F"]}""", "isn't a list of keys")]
    [InlineData("""{"command":"view.fit","context":"view","keys":[["V","F"]]}""", "a key after a key, which Swarf doesn't have yet")]
    [InlineData("""{"command":"view.fit","context":"everywhere","keys":[["J"]]}""", "acts only in the view or a sketch")]
    [InlineData("""{"command":"view.peel","context":"view","keys":[]}""", "written twice")]
    public void A_change_that_cant_be_read_is_kept_as_written_and_said_and_the_rest_apply(string entry, string why)
    {
        var kept = $$"""{"format":1,"changes":[{{Good}},{{entry}}]}""";
        var (table, problems, unread) = Read(kept);
        Assert.Null(unread);
        Assert.Equal("Shift+U", table.Shown("view.peel"));
        Assert.Contains(why, Assert.Single(table.Unread).Why, StringComparison.Ordinal);
        Assert.Contains(why, Assert.Single(problems), StringComparison.Ordinal);

        // Written back untouched beside the rest, so a later Swarf that reads it (a two-key entry, D4) finds it.
        var preferences = new MemoryPreferences();
        table.Write(preferences);
        Assert.Contains(entry, preferences.Get(KeyTable.Preference), StringComparison.Ordinal);
        Assert.Contains("Shift+U", preferences.Get(KeyTable.Preference), StringComparison.Ordinal);
        Assert.Empty(table.ForgetUnread().Unread);
    }

    [Fact]
    public void A_key_refused_on_this_head_or_platform_is_set_aside_there_said_and_kept_and_the_rest_apply()
    {
        // D6: a set that uses a key a head refuses still loads there; the keys page says which key.
        const string kept = """{"format":1,"changes":[{"command":"view.fit","context":"view","keys":[["Ctrl+H"],["Shift+J"]]}]}""";
        var (windows, none, _) = Read(kept, platform: KeyPlatform.Windows);
        Assert.Empty(none);
        Assert.Equal("Ctrl+H or Shift+J", windows.Shown("view.fit"));
        var (mac, problems, _) = Read(kept, platform: KeyPlatform.Mac);
        Assert.Equal("Shift+J", mac.Shown("view.fit"));
        var aside = Assert.Single(mac.Aside);
        Assert.Equal(("Ctrl+H", "view.fit"), (aside.Chord.Text, aside.Command));
        Assert.Contains("Cmd+H is macOS's", aside.Why, StringComparison.Ordinal);
        Assert.Contains("isn't used here", Assert.Single(problems), StringComparison.Ordinal);
        var preferences = new MemoryPreferences();
        mac.Write(preferences);
        Assert.Contains("Ctrl+H", preferences.Get(KeyTable.Preference), StringComparison.Ordinal); // kept, for the desktop on Windows

        // A key fixed everywhere is set aside the same way, never the whole of the maker's keys.
        var (z, said, _) = Read("""{"format":1,"changes":[{"command":"view.fit","context":"view","keys":[["Ctrl+Z"]]}""" + "," + Good + "]}");
        Assert.Equal("Shift+U", z.Shown("view.peel"));
        Assert.Contains("Ctrl+Z is every text box's", Assert.Single(z.Aside).Why, StringComparison.Ordinal);
        Assert.Single(said);
    }

    [Fact]
    public void The_makers_own_key_wins_over_the_sets_and_a_key_given_twice_is_set_aside()
    {
        var (table, problems, _) = Read("""{"format":1,"changes":[{"command":"view.fit","context":"view","keys":[["Shift+E"]]},""" +
                                        """{"command":"view.peel","context":"view","keys":[["Shift+E"]]}]}""");
        Assert.Equal("view.fit", table.Find(K("Shift+E"), InTheView)?.Command); // D8: the maker's own, over the set's Extrude
        Assert.Equal("op.extrude", Assert.Single(table.Displaced).Command);
        Assert.Equal("E", table.Shown("op.extrude")); // its other key kept
        Assert.Equal("view.peel", Assert.Single(table.Aside).Command); // the second of the maker's, set aside, said
        Assert.Null(table.Clash());
        Assert.Equal(2, problems.Count);
    }

    [Fact]
    public void A_set_or_a_switch_swarf_cant_read_is_said_and_swarfs_own_used_for_it()
    {
        var (table, problems, _) = Read("""{"format":1,"changes":[{"command":"view.fit","context":"view","keys":[["Shift+J"]]}]}""", set: "creo", letters: "sometimes");
        Assert.Equal(2, problems.Count);
        Assert.Contains("“creo”", problems[0], StringComparison.Ordinal);
        Assert.Contains("“sometimes”", problems[1], StringComparison.Ordinal);
        Assert.True(table.SingleLetters);
        Assert.True(table.KeySet.IsSwarfsOwn); // Swarf's own used…
        Assert.Equal("creo", table.Set); // …and the name kept as written, so nothing kept is lost (keys step 4)
        Assert.Equal("Shift+J", table.Shown("view.fit")); // the maker's own keys are kept over Swarf's own
    }

    [Fact]
    public void A_key_kept_for_a_command_swarf_hasnt_got_is_kept_and_listed_never_dropped()
    {
        var (table, problems, _) = Read("""{"format":1,"changes":[{"command":"view.fit-the-whole-thing","context":"view","keys":[["Shift+J"]]}]}""");
        Assert.Empty(problems);
        Assert.Equal("view.fit-the-whole-thing", Assert.Single(table.Orphans(SwarfKeys.Commands.Contains)).Command);
        Assert.Equal("view.fit-the-whole-thing", table.Find(K("Shift+J"), InTheView)?.Command);
        Assert.Empty(table.Forget("view.fit-the-whole-thing").Changes);
    }

    // ----- Round 2 of the review

    [Theory]
    // AZERTY's M is where a US keyboard has ;, Dvorak's Z where it has /, its S where ;, its V where .; Colemak's O where ;.
    [InlineData(Key.M, PhysicalKey.Semicolon, KeyModifiers.None, "M")]
    [InlineData(Key.Z, PhysicalKey.Slash, KeyModifiers.Control, "Ctrl+Z")]
    [InlineData(Key.S, PhysicalKey.Semicolon, KeyModifiers.Control, "Ctrl+S")]
    [InlineData(Key.V, PhysicalKey.Period, KeyModifiers.Control, "Ctrl+V")]
    [InlineData(Key.O, PhysicalKey.Semicolon, KeyModifiers.Control, "Ctrl+O")]
    [InlineData(Key.W, PhysicalKey.Comma, KeyModifiers.None, "W")]
    public void A_letter_is_the_layouts_wherever_it_sits(Key key, PhysicalKey physical, KeyModifiers modifiers, string chord) =>
        Assert.Equal(chord, KeyChord.Of(key, modifiers, physical)!.Text);

    [Fact]
    public void The_keypads_star_slash_and_point_are_one_character_named_as_the_keypads()
    {
        foreach (var key in new[] { Key.Multiply, Key.Divide, Key.Decimal })
        {
            var chord = KeyChord.Of(key, KeyModifiers.None)!;
            Assert.True(chord.SingleCharacter, key.ToString());
            Assert.Equal(chord, KeyChord.Parse(chord.Text));
        }

        Assert.Equal("Num *", KeyChord.Of(Key.Multiply, KeyModifiers.None)!.Text);
    }

    [Fact]
    public void A_punctuation_keys_us_label_is_marked_wherever_it_is_shown_and_a_figures_is_not()
    {
        var labels = KeyLabels.None;
        Assert.Equal("[ (US label)", KeyTable.Defaults.Shown("view.back", labels));
        Assert.Equal("F8 or Ctrl+' (US label)", KeyTable.Defaults.Shown("problems.next", labels));
        Assert.Equal("5", KeyTable.Defaults.Shown("view.orthographic", labels));
        labels.Learn(KeyModifiers.None, PhysicalKey.BracketLeft, "ü");
        Assert.Equal("Ü", KeyTable.Defaults.Shown("view.back", labels));
        Assert.Equal("[", KeyTable.Defaults.Shown("view.back")); // the guide's: a US keyboard's, said so on its page
    }

    [Theory]
    [InlineData("Alt+J", true)]
    [InlineData("Ctrl+Alt+J", true)]
    [InlineData("Alt+5", true)]
    [InlineData("Ctrl+J", false)]
    [InlineData("Ctrl+Shift+J", false)]
    public void A_text_box_keeps_alt_and_ctrl_alt_with_a_character_as_altgr_and_option_type_with_them(string key, bool refused) =>
        Assert.Equal(refused, KeyTable.Fixed(K(key), KeyContext.TextBox, KeyHead.Desktop, KeyPlatform.Windows) is not null);

    [Theory]
    [InlineData("Ctrl+Alt+K")]
    [InlineData("Ctrl+Shift+N")]
    [InlineData("Ctrl+Alt+Shift+S")]
    [InlineData("Ctrl+Alt+Z")]
    [InlineData("Ctrl+Shift+Y")]
    [InlineData("Ctrl+Alt+F1")]
    [InlineData("Shift+Esc")]
    [InlineData("Alt+Delete")]
    public void A_held_variant_the_window_takes_is_fixed_as_its_key_is(string key) =>
        Assert.NotNull(KeyTable.Fixed(K(key), KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows));

    [Fact]
    public void A_d6_key_given_in_the_view_acts_only_with_the_view_focused_and_the_graph_keeps_its_own()
    {
        var keys = KeyTable.Defaults.Give("view.fit", KeyContext.View, K("Up"), add: true);
        Assert.Equal("select.previous", keys.Find(K("Up"), InTheView)?.Command); // the graph focused: its own
        Assert.Equal("view.fit", keys.Find(K("Up"), InTheView with { ViewFocused = true })?.Command);
        Assert.Equal(KeyContext.View, KeyTable.Where("node.duplicate", K("Up"))); // given to a command of everywhere: the view's
    }

    [Fact]
    public void A_commands_fixed_keys_are_its_own_never_written_and_any_command_can_be_given_another()
    {
        var keys = KeyTable.Defaults.Give("node.copy", KeyContext.Everywhere, K("Ctrl+Shift+J"), add: true);
        Assert.Equal("Ctrl+C or Ctrl+Shift+J", keys.Shown("node.copy"));
        Assert.Equal(["Ctrl+Shift+J"], Assert.Single(keys.Changes).Add.Select(k => k.Text));
        var changed = KeyTable.Defaults.Give("node.copy", KeyContext.Everywhere, K("Ctrl+Shift+J"), add: false);
        Assert.Equal("Ctrl+C or Ctrl+Shift+J", changed.Shown("node.copy")); // Change keeps the fixed key
        Assert.Equal("Ctrl+C", changed.Without("node.copy", KeyContext.Everywhere, K("Ctrl+Shift+J")).Shown("node.copy"));
        Assert.Equal("Ctrl+C", KeyTable.Defaults.Without("node.copy", KeyContext.Everywhere, K("Ctrl+C")).Shown("node.copy")); // a fixed key can't go
        Assert.Empty(changed.Reset("node.copy").Changes);
        Assert.True(KeyTable.Defaults.IsFixed(KeyTable.Defaults.Of("node.copy").Single()));
    }

    // The window's key switch as it was (b69351cd), its patterns extracted by git into OldKeySwitch.b69351cd.txt.
    private static IEnumerable<string> OldSwitch()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "tests", "Kerf.Swarf.App.Tests", "OldKeySwitch.b69351cd.txt");
            if (File.Exists(file))
            {
                return File.ReadAllLines(file).Where(l => l.Length > 0 && !l.StartsWith('#'));
            }
        }

        throw new FileNotFoundException("OldKeySwitch.b69351cd.txt isn't under the repository's tests.");
    }

    [Fact]
    public void A_commands_set_aside_keys_are_carried_through_every_edit_still_set_aside_and_said()
    {
        // The review's probe: About and Welcome both given Ctrl+Alt+J, then Ctrl+Alt+M added to Welcome.
        var (table, problems, _) = Read("""{"format":1,"changes":[{"command":"help.about","context":"everywhere","keys":[["Ctrl+Alt+J"]]},""" +
                                        """{"command":"help.welcome","context":"everywhere","keys":[["Ctrl+Alt+J"]]}]}""");
        Assert.Equal("help.welcome", Assert.Single(table.Aside).Command);
        Assert.Single(problems);
        var added = table.Give("help.welcome", KeyContext.Everywhere, K("Ctrl+Alt+M"), add: true);
        Assert.Equal(["Ctrl+Alt+J", "Ctrl+Alt+M"], added.Changes.Single(c => c.Command == "help.welcome").Add.Select(k => k.Text));
        Assert.Equal(("help.welcome", "Ctrl+Alt+J"), (Assert.Single(added.Aside).Command, added.Aside[0].Chord.Text));
        Assert.Equal("Ctrl+Alt+M", added.Shown("help.welcome"));

        // A change of its keys, and a key taken away, carry it too; only taking it away by name drops it.
        var changed = added.Give("help.welcome", KeyContext.Everywhere, K("Ctrl+Alt+K"), add: false);
        Assert.Contains(changed.Aside, a => a.Command == "help.welcome" && a.Chord.Text == "Ctrl+Alt+J");
        Assert.Contains(added.Without("help.welcome", KeyContext.Everywhere, K("Ctrl+Alt+M")).Aside, a => a.Chord.Text == "Ctrl+Alt+J");
        Assert.DoesNotContain(added.Without("help.welcome", KeyContext.Everywhere, K("Ctrl+Alt+J")).Aside, a => a.Command == "help.welcome");

        // Written and read back: still kept, still set aside, still said.
        var preferences = new MemoryPreferences();
        added.Write(preferences);
        var (again, said, _) = KeyTable.Read(preferences, KeyPlace.Default);
        Assert.Contains(again.Aside, a => a.Command == "help.welcome" && a.Chord.Text == "Ctrl+Alt+J");
        Assert.Contains(said, w => w.Contains("Ctrl+Alt+J", StringComparison.Ordinal));
    }

    [Fact]
    public void Forgetting_a_change_that_couldnt_be_read_forgets_only_that_one()
    {
        var (table, _, _) = Read("""{"format":1,"changes":[{"command":"view.fit","context":"view","keys":[["V","F"]]},{"command":"view.peel","context":"the moon","keys":[]}]}""");
        Assert.Equal(2, table.Unread.Count);
        var left = table.ForgetUnread(table.Unread[0]);
        Assert.Contains("the moon", Assert.Single(left.Unread).Json, StringComparison.Ordinal);
        Assert.Empty(table.ForgetUnread().Unread);
    }

    [Fact]
    public void The_cores_and_the_states_words_name_no_key_that_can_be_changed()
    {
        // The words Core (the operations' documentation and refusals, a sketch's) and the state make can't read the
        // window's key table, so they never name a key that can be changed: the state names one by a placeholder
        // (KeyText), and Core not at all. Checked over every string literal under src/Kerf.Swarf.Core and
        // src/Kerf.Swarf.State, comments left out, for a changeable key in the shapes words write one: "(Shift+C)",
        // ", Shift+C)", "press Q". A letter alone in brackets can't be told from a word there ("horizontal (X)" is an
        // axis), so a bare letter is looked for only after "press".
        string? root = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && root is null; dir = dir.Parent)
        {
            root = File.Exists(Path.Combine(dir.FullName, "Swarf.slnx")) ? dir.FullName : null;
        }

        Assert.NotNull(root);
        // A key fixed somewhere (Enter: a spline's finish and a dimension's box own it, whatever Enter is given in the view)
        // means that there, and words may name it.
        var fixedSomewhere = SwarfKeys.Rows.Where(KeyTable.Defaults.IsFixed).Select(r => r.Chord).ToHashSet();
        var keys = SwarfKeys.Rows.Where(r => !KeyTable.Defaults.IsFixed(r) && !fixedSomewhere.Contains(r.Chord)).Select(r => r.Chord).Distinct().ToList();
        var literal = new Regex("\"(?:[^\"\\\\]|\\\\.)*\"");
        var named = new List<string>();
        foreach (var project in new[] { "Kerf.Swarf.Core", "Kerf.Swarf.State" })
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root!, "src", project), "*.cs", SearchOption.AllDirectories)
                                          .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                                                      !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                                          .Order(StringComparer.Ordinal))
            {
                foreach (var line in File.ReadAllLines(file).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)))
                {
                    foreach (Match m in literal.Matches(line))
                    {
                        foreach (var chord in keys)
                        {
                            var k = chord.Text;
                            var hit = chord.Ctrl || chord.Alt || chord.Shift
                                ? m.Value.Contains($"({k})", StringComparison.Ordinal) || m.Value.Contains($", {k})", StringComparison.Ordinal) ||
                                  m.Value.Contains($"press {k}", StringComparison.Ordinal) || m.Value.Contains($"({k},", StringComparison.Ordinal)
                                : Regex.IsMatch(m.Value, $@"press {Regex.Escape(k)}\b");
                            if (hit)
                            {
                                named.Add($"{Path.GetFileName(file)}: {k} in {m.Value}");
                            }
                        }
                    }
                }
            }
        }

        Assert.Empty(named);
    }

    // What each old case's action became: the command whose row the chord now finds. Every action is a command of the
    // same work, but for Esc's and Enter's owners, which are one command each now (app.step-back, app.enter; Enter's
    // pending owners, choosing and a spline and a dimension, are modal ahead of app.enter's row, D7), and the moves, whose
    // one action took its direction and mode from the key and is now a command for each (by the chord).
    private static string Became(string action, KeyChord chord)
    {
        string Dir(string up, string down, string right, string left) => chord.Key switch { Key.Up => up, Key.Down => down, Key.Right => right, _ => left };
        (string Has, Func<string> Id)[] map =
        [
            ("Model.Session.CloseStack", () => "app.step-back"), ("Choose.Cancel", () => "app.step-back"), ("SketchCommands.Escape", () => "app.step-back"),
            ("LetGoOfHandle", () => "app.step-back"),
            ("Choose.Finish", () => "app.enter"), ("FinishSpline", () => "app.enter"), ("EditSelectedDimension", () => "app.enter"),
            ("_graph.EditName(named)", () => "app.enter"), ("\"Name the node\"", () => "node.name"),
            ("SketchDeleteAsync", () => "sketch.delete"), ("DeleteAsync", () => "node.delete"),
            ("_palette.Show", () => "app.palette"), ("MenuForFocus", () => "app.menu"), ("HelpAsync", () => "help.guide"),
            ("NextProblem(", () => chord.Shift ? "problems.previous" : "problems.next"),
            ("Selecting.All", () => "node.select-all"), ("NewAsync", () => "file.new"), ("OpenAsync", () => "file.open"),
            ("SaveAsync", () => chord.Shift ? "file.save-as" : "file.save"), ("Commands.Undo", () => "edit.undo"), ("Commands.Redo", () => "edit.redo"),
            ("Commands.Duplicate", () => "node.duplicate"), ("ToggleSuppressed", () => "node.suppress-toggle"), ("UngroupAsync", () => "node.ungroup"),
            ("GroupAsync", () => "node.group"),
            ("Move", () => chord.Ctrl ? Dir("node.move-alone-up", "node.move-alone-down", "node.move-alone-in", "node.move-alone-out")
                                      : chord.Shift ? Dir("node.splice-up", "node.splice-down", "node.splice-in", "node.splice-out")
                                      : Dir("node.move-up", "node.move-down", "node.move-in", "node.move-out")),
            ("Copy(", () => "node.copy"), ("CutAsync", () => "node.cut"), ("Paste", () => "node.paste"),
            ("ExtendBy(s, -1)", () => "select.extend-up"), ("ExtendBy(s, 1)", () => "select.extend-down"),
            ("SelectBy(s, -1)", () => "select.previous"), ("SelectBy(s, 1)", () => "select.next"),
            ("Commands.Expand(s, id, true)", () => "node.expand"), ("CollapseOrUp", () => "node.collapse"),
            ("FitAll", () => "view.fit"), ("PeelHovered", () => "view.peel"), ("Session.Back", () => "view.back"), ("Session.Forward", () => "view.forward"),
            ("Orthographic", () => "view.orthographic"), ("IsolatePicked", () => "view.isolate"), ("ShowAll", () => "view.show-all"),
            ("ToggleModelBehind", () => "view.model-behind"), ("PinMeasurement", () => "measure.pin"), ("Measures.Clear", () => "measure.clear"),
            ("OpenStack", () => "view.list-under"),
        ];
        return action.Trim() == "Focus" ? "view.focus"
            : map.FirstOrDefault(m => action.Contains(m.Has, StringComparison.Ordinal)).Id?.Invoke() ?? throw new InvalidOperationException($"No command is known for the old action “{action}”.");
    }

    // The keys the common core moved (C15's keys and navigation, settled 1 December 2026; the roadmap's keys step 2): each
    // chord the old switch or sketch mode's letters had, in the view (false) or sketch mode (true), and what it is now. The
    // arrows and Enter aren't here: given in the view, they act only with the 3D view itself focused, and the graph keeps
    // them as they were (D6), which is what the old switch's test asks of them.
    internal static readonly Dictionary<(string Chord, bool Sketching), string> Moved = new()
    {
        [("H", false)] = "op.hole", [("H", true)] = SwarfKeys.Relation("horizontal"),
        [("I", false)] = "measure.pin", [("I", true)] = "measure.pin",
        [("M", false)] = "op.move", [("M", true)] = "sketch.mirror",
        [("T", true)] = "sketch.trim", [("Shift+A", true)] = "sketch.tangent-arc", [("O", true)] = "sketch.offset",
        [("E", true)] = SwarfKeys.Relation("equal"), [("X", true)] = "sketch.extend", [("D", true)] = "sketch.dimension",
        [("Q", true)] = "sketch.construction", // the view's Q (focus) in sketch mode
    };

    // Where each command the core moved went, and the commands it left with no key (C15: the three-point arc and the slot).
    internal static readonly Dictionary<string, string?> MovedTo = new()
    {
        ["view.peel"] = "V", ["view.isolate"] = ".", ["measure.pin"] = "I", ["sketch.tangent-arc"] = "Shift+A", ["sketch.trim"] = "T",
        ["sketch.extend"] = "X", ["sketch.fillet"] = "Shift+F", ["sketch.mirror"] = "M", ["sketch.offset"] = "O",
        ["sketch.three-point-arc"] = null, ["sketch.slot"] = null,
    };

    [Fact]
    public void Every_key_the_common_core_moved_runs_its_command_and_the_old_key_no_longer_does()
    {
        foreach (var ((text, sketching), now) in Moved)
        {
            var lookup = new KeyLookup(sketching ? [KeyContext.Sketching, KeyContext.View, KeyContext.Everywhere] : [KeyContext.View, KeyContext.Everywhere], true, true, true);
            Assert.Equal(now, KeyTable.Defaults.Find(K(text), lookup)?.Command);
        }

        foreach (var (command, key) in MovedTo)
        {
            Assert.Equal(key, KeyTable.Defaults.Shown(command));
        }

        // The new keys of the core, each its command's (the view's, sketch mode's).
        (string Key, KeyContext Context, string Command)[] added =
        [
            ("E", KeyContext.View, "op.extrude"), ("Shift+W", KeyContext.View, "op.revolve"), ("S", KeyContext.View, "app.palette"),
            ("V", KeyContext.View, "view.peel"), (".", KeyContext.View, "view.isolate"), ("Q", KeyContext.Sketching, "sketch.construction"),
            ("V", KeyContext.Sketching, SwarfKeys.Relation("vertical")), ("Shift+T", KeyContext.Sketching, SwarfKeys.Relation("tangent")),
            ("Shift+P", KeyContext.Sketching, SwarfKeys.Relation("parallel")), ("Shift+N", KeyContext.Sketching, SwarfKeys.Relation("perpendicular")),
            ("Shift+O", KeyContext.Sketching, SwarfKeys.Relation("concentric")), ("Shift+F", KeyContext.Sketching, "sketch.fillet"),
        ];
        Assert.All(added, a => Assert.Equal(a.Command, KeyTable.Defaults.Holder(K(a.Key), a.Context)?.Command));
    }

    [Fact]
    public void The_arrows_and_enter_given_in_the_view_turn_and_repeat_there_and_the_graph_keeps_them()
    {
        (string Key, string View, string Graph)[] keys =
        [
            ("Up", "view.turn-up", "select.previous"), ("Down", "view.turn-down", "select.next"), ("Left", "view.turn-left", "node.collapse"),
            ("Right", "view.turn-right", "node.expand"), ("Shift+Up", "view.turn-up-90", "select.extend-up"), ("Shift+Down", "view.turn-down-90", "select.extend-down"),
            ("Enter", "edit.repeat", "app.enter"), ("Ctrl+Shift+Up", "view.pan-up", "node.move-alone-up"), ("Ctrl+Shift+Left", "view.pan-left", "node.move-alone-out"),
        ];
        foreach (var (key, inView, inGraph) in keys)
        {
            Assert.Equal(inView, KeyTable.Defaults.Find(K(key), new KeyLookup([KeyContext.View, KeyContext.Everywhere], true, true, ViewFocused: true))?.Command);
            Assert.Equal(inGraph, KeyTable.Defaults.Find(K(key), new KeyLookup([KeyContext.View, KeyContext.Everywhere], true, true, ViewFocused: false))?.Command);
        }

        // Ctrl+arrows pan on Windows and Linux; on a Mac, which keeps them (D6), they are no key at all, not a fixed one.
        // Ctrl+Shift+arrows pan everywhere, with the 3D view focused (Keys 5), so a Mac has a pan by keys.
        Assert.Equal(["Ctrl+Left", "Ctrl+Shift+Left"], KeyTable.Defaults.Of("view.pan-left").Select(r => r.Chord.Text));
        var mac = KeyTable.For(new KeyPlace(KeyHead.Desktop, KeyPlatform.Mac));
        Assert.Equal("Ctrl+Shift+Left", mac.Of("view.pan-left").Single().Chord.Text);
        // No key on a Mac: with the view focused it says what the arrows do there, as any arrow chord the view lacks does.
        Assert.Equal(KeyTable.ArrowsSaid, mac.Find(K("Ctrl+Left"), new KeyLookup([KeyContext.View, KeyContext.Everywhere], true, true, true))?.Command);
        Assert.Equal("view.pan-left", mac.Find(K("Ctrl+Shift+Left"), new KeyLookup([KeyContext.View, KeyContext.Everywhere], true, true, true))?.Command);
        Assert.Equal("Ctrl+Shift+Up", KeyTable.For(new KeyPlace(KeyHead.VsCodeViewer, KeyPlatform.Windows)).Of("view.pan-up").Single().Chord.Text);
    }

    [Fact]
    public void In_a_browser_on_a_Mac_the_arrow_chords_the_browser_keeps_are_left_to_it_with_the_view_focused()
    {
        // Cmd+Left and Cmd+Right are the browser's Back and Forward on a Mac (the second tier), and Cmd+Option+Left and Right
        // its tabs (the first): the view's one rule for the arrows mustn't take them, so the browser still acts.
        var browser = KeyTable.For(new KeyPlace(KeyHead.Browser, KeyPlatform.Mac));
        var focused = new KeyLookup([KeyContext.View, KeyContext.Everywhere], true, true, ViewFocused: true);
        Assert.All(["Ctrl+Left", "Ctrl+Right", "Ctrl+Alt+Left", "Ctrl+Alt+Right"], key => Assert.Null(browser.Find(K(key), focused)));

        // The rest of the rule stands there: the view's own arrow keys act, and an arrow chord it lacks says what the arrows do.
        Assert.Equal("view.turn-left", browser.Find(K("Left"), focused)?.Command);
        Assert.Equal("view.pan-left", browser.Find(K("Ctrl+Shift+Left"), focused)?.Command);
        Assert.Equal(KeyTable.ArrowsSaid, browser.Find(K("Ctrl+Up"), focused)?.Command);
        Assert.Equal(KeyTable.ArrowsSaid, browser.Find(K("Ctrl+Alt+Shift+Left"), focused)?.Command);

        // On the desktop the browser keeps nothing: Cmd+Left still says what the arrows do; and a browser on Windows pans by it.
        Assert.Equal(KeyTable.ArrowsSaid, KeyTable.For(new KeyPlace(KeyHead.Desktop, KeyPlatform.Mac)).Find(K("Ctrl+Left"), focused)?.Command);
        Assert.Equal("view.pan-left", KeyTable.For(new KeyPlace(KeyHead.Browser, KeyPlatform.Windows)).Find(K("Ctrl+Left"), focused)?.Command);
    }

    [Fact]
    public void Every_chord_the_old_key_switch_acted_on_still_has_a_row_of_the_same_command()
    {
        var pattern = new Regex(@"\((?<keys>Key\.\w+(?: or Key\.\w+)*), *(?<c>[^,]+), *(?<s>[^,]+), *(?<a>[^)]+)\)");
        static bool[] Either(string flag) => flag.Trim() switch { "true" => [true], "false" => [false], _ => [false, true] };
        var wrong = new List<string>();
        var count = 0;
        // The switch took the first case that matched: a chord an earlier case took (Delete in sketch mode, the sketch's)
        // is that case's, whatever a later one says. Conditions other than sketch mode's are taken as true.
        var claimed = new HashSet<(KeyChord, bool)>();
        // Sketch mode's tools' letters came first in sketch mode (ModelView.SketchKey, ahead of the switch): each is its
        // tool's row in the sketching context now.
        var tool = new Regex(@"^sketch \(Key\.(?<key>\w+), (?<shift>true|false)\) => SketchTool\.(?<tool>\w+)$");
        foreach (var line in OldSwitch().Where(l => l.StartsWith("sketch ", StringComparison.Ordinal)))
        {
            var t = tool.Match(line);
            Assert.True(t.Success, line);
            var chord = new KeyChord(Enum.Parse<Key>(t.Groups["key"].Value), Shift: t.Groups["shift"].Value == "true");
            claimed.Add((chord, true));
            count++;
            var found = KeyTable.Defaults.Find(chord, new KeyLookup([KeyContext.Sketching, KeyContext.View, KeyContext.Everywhere], true, true, true))?.Command;
            var expected = Moved.GetValueOrDefault((chord.Text, true)) ?? SwarfKeys.Tool(Enum.Parse<SketchTool>(t.Groups["tool"].Value));
            if (found != expected)
            {
                wrong.Add($"{chord.Text} in sketch mode: {found ?? "no row"}, where it was {expected} ({line})");
            }
        }

        foreach (var line in OldSwitch().Where(l => !l.StartsWith("sketch ", StringComparison.Ordinal)))
        {
            var arrow = line.IndexOf(" => ", StringComparison.Ordinal);
            var (head, action) = (line[..arrow], line[(arrow + 4)..]);
            var when = head.Contains(" when ", StringComparison.Ordinal) ? head[head.IndexOf(" when ", StringComparison.Ordinal)..] : "";
            bool[] modes = when.Contains("!sketching", StringComparison.Ordinal) ? [false] : when.Contains("sketching", StringComparison.Ordinal) ? [true] : [false, true];
            foreach (Match m in pattern.Matches(head))
            {
                foreach (var name in m.Groups["keys"].Value.Split(" or ").Select(k => k["Key.".Length..]))
                {
                    foreach (var (ctrl, shift, alt) in from c in Either(m.Groups["c"].Value) from s in Either(m.Groups["s"].Value) from a in Either(m.Groups["a"].Value) select (c, s, a))
                    {
                        var modifiers = (ctrl ? KeyModifiers.Control : 0) | (shift ? KeyModifiers.Shift : 0) | (alt ? KeyModifiers.Alt : 0);
                        var chord = KeyChord.Of(Enum.Parse<Key>(name), modifiers)!;
                        foreach (var sketching in modes.Where(m => claimed.Add((chord, m))))
                        {
                            count++;
                            // A key of a list given in the view (the arrows, Enter) is the graph's as it was: looked up there.
                            var lookup = new KeyLookup(sketching ? [KeyContext.Sketching, KeyContext.View, KeyContext.Everywhere] : [KeyContext.View, KeyContext.Everywhere],
                                                       ModelFocused: true, BackspaceDeletes: true, ViewFocused: !KeyTable.OnlyInTheView(chord));
                            var expected = Moved.GetValueOrDefault((chord.Text, sketching)) ?? Became(action, chord);
                            var found = KeyTable.Defaults.Find(chord, lookup)?.Command;
                            if (found != expected)
                            {
                                wrong.Add($"{chord.Text}{(sketching ? " in sketch mode" : "")}: {found ?? "no row"}, where it was {expected} ({line})");
                            }
                        }
                    }
                }
            }
        }

        Assert.True(count > 120, $"Only {count} chords were read from the old switch: the file or the pattern is wrong.");
        Assert.Empty(wrong);
    }
}
