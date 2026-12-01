using System.Text;
using System.Text.Json;
using Avalonia.Input;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;

namespace Kerf.Swarf.App;

// The key table names keys to read, write, find and refuse them, and handles none itself (MainView asks it), so the
// keys page's check of what the handlers act on passes over this file by its mark. keys-page: sorts keys, handles none.

/// <summary>
/// Where a key is looked up (C15's keys and navigation, D1). A press is looked up in the most particular context that
/// applies first: sketching (sketch mode is on), then the view (the model has the focus: the view, or the graph), then
/// everywhere; a key in a narrower context shadows the same key everywhere. A text box's context is asked only while a
/// box is typed in, where it keeps every other key.
/// </summary>
public enum KeyContext
{
    Everywhere,
    View,
    Sketching,
    TextBox,
}

/// <summary>Which head Swarf runs in: what each lets a key be given to (D6).</summary>
public enum KeyHead
{
    Desktop,
    Browser,
    VsCodeViewer,
}

/// <summary>Which platform: what each keeps for itself (D6). A browser on a PC is Windows' for this, as its refusals
/// are the browser's own.</summary>
public enum KeyPlatform
{
    Windows,
    Mac,
    Linux,
}

/// <summary>Where a key comes from (D2): Swarf's own, the key set chosen (Keys as in…), or the maker's own.</summary>
public enum KeySource
{
    SwarfsOwn,
    Set,
    Mine,
}

/// <summary>One key of one command in one context. <paramref name="Why"/> is why Swarf's own key is that key (the
/// common core records a reason beside each default); <paramref name="WhereBackspaceDeletes"/> marks a row that is there
/// only where Backspace is the delete key (a Mac).</summary>
public sealed record KeyRow(KeyChord Chord, KeyContext Context, string Command, KeySource Source = KeySource.SwarfsOwn, string? Why = null,
                            bool WhereBackspaceDeletes = false);

/// <summary>The maker's keys for one command in one context, replacing the set's there (none: an empty list).</summary>
public sealed record KeyChange(string Command, KeyContext Context, IReadOnlyList<KeyChord> Keys);

/// <summary>How a press is looked up: the contexts that apply now, most particular first; whether the model has the
/// focus, where one-character keys may act; and whether Backspace is the delete key.</summary>
public sealed record KeyLookup(IReadOnlyList<KeyContext> Contexts, bool ModelFocused, bool BackspaceDeletes);

/// <summary>
/// Every key Swarf has, one table (C15's keys and navigation, D1): Swarf's own rows (<see cref="SwarfKeys"/>), then the
/// key set chosen (only Swarf's own exists yet), then the maker's changes over them (D8), each a command's keys in a
/// context. The window's key handler asks <see cref="Find"/> after the modal owners and the focused control have had a
/// press; the palette, the menus, the tooltips and the keys page show <see cref="Shown"/>. Kept in the preferences on
/// this machine, never in a document.
/// </summary>
public sealed class KeyTable
{
    /// <summary>The preference the maker's changes are kept in, as JSON (<see cref="Write"/>).</summary>
    public const string Preference = "keys";

    /// <summary>The preference the key set chosen is kept in: <c>swarf</c>, Swarf's own, is the only one yet.</summary>
    public const string SetPreference = "keys.set";

    /// <summary>The preference the Single-letter keys switch is kept in: <c>on</c> or <c>off</c>.</summary>
    public const string SingleLettersPreference = "keys.single-letters";

    /// <summary>Swarf's own key set's name in <see cref="SetPreference"/>.</summary>
    public const string SwarfsOwn = "swarf";

    /// <summary>The format the maker's changes are written in.</summary>
    public const int Format = 1;

    /// <summary>
    /// Commands whose key is another's: the two states of one toggle, each in the palette by its own words, whose key is the
    /// toggle's, so moving it moves both, and the keys page shows it once. Ctrl+E is "Suppress or switch back on".
    /// </summary>
    public static IReadOnlyDictionary<string, string> Follows { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["node.suppress"] = "node.suppress-toggle",
        ["node.unsuppress"] = "node.suppress-toggle",
    };

    private readonly IReadOnlyList<KeyChange> _changes;
    private IReadOnlyList<KeyRow>? _rows;

    private KeyTable(IReadOnlyList<KeyChange> changes, bool singleLetters)
    {
        _changes = [.. changes.OrderBy(c => c.Command, StringComparer.Ordinal).ThenBy(c => c.Context)];
        SingleLetters = singleLetters;
    }

    /// <summary>Swarf's own keys, nothing changed, single letters on.</summary>
    public static KeyTable Defaults { get; } = new([], true);

    /// <summary>The key set chosen (<see cref="SetPreference"/>): Swarf's own, the only one yet.</summary>
    public string Set => SwarfsOwn;

    /// <summary>Whether one-character keys act (the Single-letter keys switch, D1).</summary>
    public bool SingleLetters { get; }

    /// <summary>The maker's changes, by command, then context.</summary>
    public IReadOnlyList<KeyChange> Changes => _changes;

    /// <summary>Every key in force: the set's, but where the maker changed a command's keys in a context, the maker's.</summary>
    public IReadOnlyList<KeyRow> Rows => _rows ??=
    [
        .. SwarfKeys.Rows.Where(r => !_changes.Any(c => c.Command == r.Command && c.Context == r.Context)),
        .. _changes.SelectMany(c => c.Keys.Select(k => new KeyRow(k, c.Context, c.Command, KeySource.Mine))),
    ];

    /// <summary>The row a press is, looked up in each context in turn, or null where no command has it. A one-character
    /// key is passed over unless the model has the focus and the Single-letter keys switch is on.</summary>
    public KeyRow? Find(KeyChord chord, KeyLookup lookup)
    {
        if (chord.SingleCharacter && (!SingleLetters || !lookup.ModelFocused))
        {
            return null;
        }

        foreach (var context in lookup.Contexts)
        {
            if (Rows.FirstOrDefault(r => r.Context == context && r.Chord == chord && (!r.WhereBackspaceDeletes || lookup.BackspaceDeletes)) is { } row)
            {
                return row;
            }
        }

        return null;
    }

    /// <summary>A command's keys in force (its toggle's, where it follows one), Swarf's own order kept.</summary>
    public IReadOnlyList<KeyRow> Of(string command)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        return [.. Rows.Where(r => r.Command == command)];
    }

    /// <summary>A command's keys as the palette, the menus and the keys page show them ("F8 or Ctrl+'"), or null for none.
    /// A key there only where Backspace deletes (a Mac's delete key) isn't shown: a Mac's keyboard calls it delete.</summary>
    public string? Shown(string command, KeyLabels? labels = null) => WithMouse(command, Join(Of(command).Where(r => !r.WhereBackspaceDeletes), labels));

    /// <summary>A command's keys as Swarf gives them, before the maker's changes.</summary>
    public static string? Own(string command)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        return WithMouse(command, Join(SwarfKeys.Rows.Where(r => r.Command == command && !r.WhereBackspaceDeletes), null));
    }

    private static string? WithMouse(string command, string keys) =>
        SwarfKeys.Mouse.GetValueOrDefault(command) is { } mouse ? keys.Length > 0 ? $"{keys} or {mouse}" : mouse : keys.Length > 0 ? keys : null;

    /// <summary>The palette's items with the keys they have now and Swarf's own, by their command ids; an item with no id
    /// has no key.</summary>
    public IReadOnlyList<PaletteItem> Apply(IReadOnlyList<PaletteItem> items, KeyLabels? labels = null) =>
        [.. items.Select(i => i.CommandId is { } id ? i with { Shortcut = Shown(id, labels), Default = Own(id) } : i with { Shortcut = null, Default = null })];

    private static string Join(IEnumerable<KeyRow> rows, KeyLabels? labels) =>
        string.Join(" or ", rows.Select(r => r.Chord.Label(labels)).Distinct());

    /// <summary>The context a key given to <paramref name="command"/> goes into: that of its own keys, else by its kind
    /// (the view's and measuring's commands the view's, sketch mode's sketching's, any other everywhere).</summary>
    public static KeyContext Home(string command)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        if (SwarfKeys.Rows.FirstOrDefault(r => r.Command == command) is { } own)
        {
            return own.Context;
        }

        return command.StartsWith("view.", StringComparison.Ordinal) || command.StartsWith("measure.", StringComparison.Ordinal) ? KeyContext.View
            : command.StartsWith("sketch.", StringComparison.Ordinal) ? KeyContext.Sketching
            : KeyContext.Everywhere;
    }

    /// <summary>Where a key given to a command acts: its home, but a one-character key given to a command of everywhere
    /// acts with the model's focus only, so it goes into the view (D1).</summary>
    public static KeyContext Where(string command, KeyChord chord) =>
        Home(command) is var home && home == KeyContext.Everywhere && chord.SingleCharacter ? KeyContext.View : home;

    /// <summary>The command other than <paramref name="except"/> that has <paramref name="chord"/> in
    /// <paramref name="context"/>, or null.</summary>
    public KeyRow? Holder(KeyChord chord, KeyContext context, string? except = null)
    {
        except = except is null ? null : Follows.GetValueOrDefault(except) ?? except;
        return Rows.FirstOrDefault(r => r.Context == context && r.Chord == chord && r.Command != except);
    }

    /// <summary>
    /// What a key given in <paramref name="context"/> leaves to another command in another context, in words naming both
    /// commands and both contexts, or null: a key in a narrower context shadows the same key in a wider one (sketching's
    /// over the view's, the view's over everywhere's), so the maker is told where each still acts.
    /// </summary>
    public string? Shadowing(KeyChord chord, KeyContext context, string command, Func<string, string> title)
    {
        var mine = title(command);
        var key = chord.Text;
        foreach (var other in Rows.Where(r => r.Chord == chord && r.Context != context && r.Command != command && r.Context != KeyContext.TextBox))
        {
            var theirs = title(other.Command);
            return (context, other.Context) switch
            {
                (KeyContext.View, KeyContext.Sketching) => $"In sketch mode {key} stays {theirs}'s (sketching's keys come first); in the view outside sketch mode it is {mine}'s.",
                (KeyContext.Sketching, _) => $"In sketch mode {key} is {mine}'s; outside sketch mode it stays {theirs}'s ({Said(other.Context)}).",
                (KeyContext.View, KeyContext.Everywhere) => $"With the view or the graph focused {key} is {mine}'s; elsewhere it stays {theirs}'s (everywhere).",
                (KeyContext.Everywhere, _) => $"{key} is {mine}'s everywhere but {Said(other.Context)}, where it stays {theirs}'s ({Said(other.Context)}'s keys come first).",
                _ => null,
            };
        }

        return null;
    }

    /// <summary>A context as a maker reads it.</summary>
    public static string Said(KeyContext context) => context switch
    {
        KeyContext.View => "the view",
        KeyContext.Sketching => "sketch mode",
        KeyContext.TextBox => "a text box",
        _ => "everywhere",
    };

    /// <summary>The table with <paramref name="command"/>'s keys in <paramref name="context"/> made
    /// <paramref name="keys"/> (none: no key there), forgotten as a change where they are the set's own.</summary>
    public KeyTable With(string command, KeyContext context, IReadOnlyList<KeyChord> keys)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        var changes = _changes.Where(c => !(c.Command == command && c.Context == context)).ToList();
        var own = SwarfKeys.Rows.Where(r => r.Command == command && r.Context == context).Select(r => r.Chord).ToList();
        if (!own.SequenceEqual(keys))
        {
            changes.Add(new KeyChange(command, context, keys));
        }

        return new KeyTable(changes, SingleLetters);
    }

    /// <summary>
    /// The table with <paramref name="chord"/> given to <paramref name="command"/> in <paramref name="context"/>: added to
    /// its keys (<paramref name="add"/>), or in place of every key it has; any other command holding it there losing it
    /// (the maker said to give it over).
    /// </summary>
    public KeyTable Give(string command, KeyContext context, KeyChord chord, bool add)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        var table = this;
        foreach (var holder in Rows.Where(r => r.Context == context && r.Chord == chord && r.Command != command).Select(r => r.Command).Distinct().ToList())
        {
            table = table.With(holder, context, [.. table.Rows.Where(r => r.Command == holder && r.Context == context && r.Chord != chord).Select(r => r.Chord)]);
        }

        if (!add)
        {
            foreach (var elsewhere in table.Rows.Where(r => r.Command == command && r.Context != context).Select(r => r.Context).Distinct().ToList())
            {
                table = table.With(command, elsewhere, []);
            }
        }

        var kept = add ? table.Rows.Where(r => r.Command == command && r.Context == context && r.Chord != chord).Select(r => r.Chord).ToList() : [];
        return table.With(command, context, [.. kept, chord]);
    }

    /// <summary>The table with <paramref name="command"/>'s <paramref name="chord"/> in <paramref name="context"/> taken away.</summary>
    public KeyTable Without(string command, KeyContext context, KeyChord chord)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        return With(command, context, [.. Rows.Where(r => r.Command == command && r.Context == context && r.Chord != chord).Select(r => r.Chord)]);
    }

    /// <summary>The table with <paramref name="command"/> given the set's keys back.</summary>
    public KeyTable Reset(string command)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        return new KeyTable([.. _changes.Where(c => c.Command != command)], SingleLetters);
    }

    /// <summary>The table without the maker's keys for a command it hasn't got.</summary>
    public KeyTable Forget(string command) => Reset(command);

    /// <summary>The table with every change of the maker's taken away, the switch kept.</summary>
    public KeyTable ResetAll() => new([], SingleLetters);

    /// <summary>The table with the Single-letter keys switch on or off.</summary>
    public KeyTable WithSingleLetters(bool on) => new(_changes, on);

    /// <summary>The maker's changes for commands this Swarf hasn't got (renamed, or gone): listed, never quietly lost.</summary>
    public IReadOnlyList<KeyChange> Orphans(Func<string, bool> known) => [.. _changes.Where(c => !known(c.Command))];

    // ----- Kept on this machine

    /// <summary>
    /// The maker's keys as kept in <paramref name="preferences"/>, with what couldn't be read said: a value that isn't the
    /// format (an older form included), a key Swarf can't read, a two-key entry (not yet, D4), a key fixed where it was
    /// given, a one-character key anywhere but the view or a sketch, or two commands given one key in one context. Any of
    /// those sets every change aside and Swarf's own are used, never some of them quietly. A set Swarf hasn't got, or a
    /// switch it can't read, is said and Swarf's own used for it.
    /// </summary>
    public static (KeyTable Table, IReadOnlyList<string> Problems) Read(IPreferences? preferences, KeyHead head, KeyPlatform platform)
    {
        var problems = new List<string>();
        var set = preferences?.Get(SetPreference);
        if (set is not null && set != SwarfsOwn)
        {
            problems.Add($"The keys kept on this machine are as in a set Swarf hasn't got (“{set}”), so Swarf's own are used under your own. Keys and navigation… in the palette chooses another.");
        }

        var letters = preferences?.Get(SingleLettersPreference);
        if (letters is not null and not "on" and not "off")
        {
            problems.Add($"Whether single-letter keys act couldn't be read (“{letters}”), so they do, as Swarf's own. Keys and navigation… in the palette turns them off.");
        }

        var singleLetters = letters != "off";
        var text = preferences?.Get(Preference);
        if (string.IsNullOrWhiteSpace(text))
        {
            return (new KeyTable([], singleLetters), problems);
        }

        var (changes, bad) = Parse(text, head, platform);
        if (bad is not null)
        {
            problems.Add($"Your keys couldn't be read ({bad}), so Swarf's own are used. Choose Keys and navigation… in the palette to set them again.");
            return (new KeyTable([], singleLetters), problems);
        }

        var table = new KeyTable(changes, singleLetters);
        if (table.Clash() is { } clash)
        {
            problems.Add($"Your keys couldn't be read ({clash}), so Swarf's own are used. Choose Keys and navigation… in the palette to set them again.");
            return (new KeyTable([], singleLetters), problems);
        }

        return (table, problems);
    }

    /// <summary>Two commands given one key in one context, in words, or null where there are none.</summary>
    public string? Clash() =>
        Rows.GroupBy(r => (r.Chord, r.Context, r.WhereBackspaceDeletes)).FirstOrDefault(g => g.Select(r => r.Command).Distinct().Count() > 1) is { } two
            ? $"{two.Key.Chord.Text} is given to {string.Join(" and ", two.Select(r => r.Command).Distinct())} in {Said(two.Key.Context)}"
            : null;

    private static (List<KeyChange> Changes, string? Bad) Parse(string text, KeyHead head, KeyPlatform platform)
    {
        var changes = new List<KeyChange>();
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            // The tab-separated lines builds before December 2026 kept, which no release wrote (0.1 kept no keys).
            return (changes, text.Contains('\t', StringComparison.Ordinal) ? "they're in the older form Swarf kept before December 2026" : "they aren't in the form Swarf keeps them in");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.Number ||
                !root.TryGetProperty("changes", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                return (changes, "they aren't in the form Swarf keeps them in");
            }

            if (!format.TryGetInt32(out var number) || number != Format)
            {
                return (changes, $"they're in form {format.GetRawText()}, which this Swarf can't read");
            }

            var i = 0;
            foreach (var entry in list.EnumerateArray())
            {
                i++;
                string Bad(string why) => $"change {i}: {why}";
                if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("command", out var command) || command.ValueKind != JsonValueKind.String ||
                    command.GetString() is not { Length: > 0 } id || !entry.TryGetProperty("context", out var where) || where.ValueKind != JsonValueKind.String ||
                    !entry.TryGetProperty("keys", out var keys) || keys.ValueKind != JsonValueKind.Array)
                {
                    return (changes, Bad("not a command, a context and its keys"));
                }

                if (ContextOf(where.GetString()) is not { } context)
                {
                    return (changes, Bad($"“{where.GetString()}” isn't a place keys act in"));
                }

                var chords = new List<KeyChord>();
                foreach (var key in keys.EnumerateArray())
                {
                    // A key is a list of chords, pressed one after another, so a two-key entry can be added later without a
                    // change of format (D4); none is read yet.
                    if (key.ValueKind != JsonValueKind.Array || key.GetArrayLength() == 0 || key.EnumerateArray().Any(c => c.ValueKind != JsonValueKind.String))
                    {
                        return (changes, Bad($"a key of {id}'s isn't a list of keys"));
                    }

                    if (key.GetArrayLength() > 1)
                    {
                        return (changes, Bad($"{id} is given {string.Join(", ", key.EnumerateArray().Select(c => c.GetString()))}, a key after a key, which Swarf doesn't have yet"));
                    }

                    var written = key[0].GetString();
                    if (KeyChord.Parse(written) is not { } chord)
                    {
                        return (changes, Bad($"“{written}” isn't a key Swarf knows"));
                    }

                    if (Fixed(chord, context, head, platform) is { } why)
                    {
                        return (changes, Bad(why));
                    }

                    if (chord.SingleCharacter && context is not (KeyContext.View or KeyContext.Sketching))
                    {
                        return (changes, Bad($"{chord.Text} is one character, which acts only in the view or a sketch, and it's given {Said(context)}"));
                    }

                    chords.Add(chord);
                }

                if (changes.Any(c => c.Command == id && c.Context == context))
                {
                    return (changes, Bad($"{id}'s keys in {Said(context)} are written twice"));
                }

                changes.Add(new KeyChange(id, context, chords));
            }
        }

        return (changes, null);
    }

    /// <summary>Keeps the maker's changes, the set and the switch in <paramref name="preferences"/>, in the order of their
    /// commands, so the file doesn't change for nothing.</summary>
    public void Write(IPreferences preferences)
    {
        preferences.Set(SetPreference, Set);
        preferences.Set(SingleLettersPreference, SingleLetters ? "on" : "off");
        if (_changes.Count == 0)
        {
            preferences.Set(Preference, "");
            return;
        }

        using var stream = new MemoryStream();
        // Written as a maker would read it: "Shift+J", not "Shift\u002BJ" (it is never put in a web page).
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteNumber("format", Format);
            json.WriteStartArray("changes");
            foreach (var change in _changes)
            {
                json.WriteStartObject();
                json.WriteString("command", change.Command);
                json.WriteString("context", Name(change.Context));
                json.WriteStartArray("keys");
                foreach (var key in change.Keys)
                {
                    json.WriteStartArray();
                    json.WriteStringValue(key.Text);
                    json.WriteEndArray();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        preferences.Set(Preference, Encoding.UTF8.GetString(stream.ToArray()));
    }

    /// <summary>A context as the preferences write it.</summary>
    public static string Name(KeyContext context) => context switch
    {
        KeyContext.View => "view",
        KeyContext.Sketching => "sketching",
        KeyContext.TextBox => "text-box",
        _ => "everywhere",
    };

    private static KeyContext? ContextOf(string? name) => name switch
    {
        "everywhere" => KeyContext.Everywhere,
        "view" => KeyContext.View,
        "sketching" => KeyContext.Sketching,
        "text-box" => KeyContext.TextBox,
        _ => null,
    };

    // ----- What can't be given

    /// <summary>
    /// Why <paramref name="chord"/> can't be given to a command in <paramref name="context"/> on this head and platform
    /// (D6, and point 7 of the keys batch), or null where it can. Some keys are fixed everywhere (Esc steps back, Tab moves
    /// the focus, Delete deletes, a text box's editing keys, the window's own, the platform's and the browsers'); some only
    /// outside the view, where a list, a box or the graph has a use for them (the arrows, Space, Home, End, Page Up and
    /// Down, Enter); and some by head and platform (Ctrl+1 to 8 are the browsers', Ctrl+arrows macOS's).
    /// </summary>
    public static string? Fixed(KeyChord chord, KeyContext context, KeyHead head, KeyPlatform platform)
    {
        var view = context is KeyContext.View or KeyContext.Sketching;
        var mac = platform == KeyPlatform.Mac;
        var browser = head is KeyHead.Browser or KeyHead.VsCodeViewer;
        var text = mac ? chord.Text.Replace("Ctrl+", "Cmd+", StringComparison.Ordinal).Replace("Alt+", "Option+", StringComparison.Ordinal) : chord.Text;
        var always = chord switch
        {
            { Key: Key.Escape } => "Esc steps back, everywhere: it can't be given to a command",
            { Key: Key.Tab } => "Tab moves the focus: it can't be given to a command",
            { Key: Key.Delete or Key.Back } => "Delete and Backspace delete: they can't be given to a command",
            { Key: Key.F1 } => "F1 opens the guide, as help is everywhere",
            { Key: Key.F2, Ctrl: false, Alt: false, Shift: false } => "F2 names the node, as it renames in every file list",
            { Key: Key.Apps } or { Key: Key.F10, Shift: true } => "The Menu key and Shift+F10 open the menu of what's focused",
            { Key: Key.F10 } => "F10 is the system's (the menu bar on Windows and Linux)",
            { Key: Key.F11 or Key.F12 } => "F11 and F12 are the system's and the browsers' (full screen, the developer tools)",
            { Key: Key.F4, Alt: true } => "Alt+F4 closes the window on Windows and Linux",
            { Key: Key.Space, Ctrl: true } or { Key: Key.Space, Alt: true } => $"{text} is the system's (switching input, the window's menu)",
            { Ctrl: true, Alt: false, Key: Key.K or Key.N or Key.O or Key.S } => $"{text} is the window's own (the palette, new, open, save, save as)",
            { Ctrl: true, Alt: false, Key: Key.Z or Key.Y or Key.C or Key.X or Key.V or Key.A } => $"{text} is every text box's (undo, redo, copy, cut, paste, select all), and the node's",
            { Ctrl: true, Alt: false, Shift: false, Key: Key.Q or Key.W or Key.P } => $"{text} is the system's or the browser's (quit, close, print)",
            { Ctrl: false, Alt: false, Shift: false, Key: Key.OemPlus or Key.OemMinus } => "+ and − step a polygon's sides and a pattern's count in sketch mode",
            _ => null,
        };
        if (always is not null)
        {
            return always;
        }

        // The platform's own.
        if (mac && chord is { Ctrl: true, Alt: false, Shift: false, Key: Key.H or Key.M })
        {
            return $"{text} is macOS's (hide, minimise)";
        }

        if (platform == KeyPlatform.Linux && head == KeyHead.Desktop && chord is { Alt: true, Ctrl: false, Key: >= Key.F1 and <= Key.F8 })
        {
            return $"{text} is the desktop's on Linux (GNOME's window keys)";
        }

        // A browser's, and VS Code's, which take a key before the page sees it.
        if (browser && chord is { Ctrl: true, Alt: false, Shift: false, Key: Key.T or Key.L or Key.R or Key.H or Key.J or Key.D })
        {
            return $"{text} is the browser's (a new tab, the address, reload, history, downloads, a bookmark)";
        }

        if (browser && chord is { Ctrl: true, Alt: false, Key: >= Key.D0 and <= Key.D9 })
        {
            return $"{text} is the browser's (going to a tab): in the browser and the VS Code viewer it can't be given";
        }

        if (head == KeyHead.VsCodeViewer && chord is { Ctrl: true, Alt: false } &&
            (chord is { Shift: false, Key: Key.B or Key.OemTilde or Key.OemPipe or Key.OemComma or Key.Tab } ||
             chord is { Shift: true, Key: Key.P or Key.E or Key.F or Key.G or Key.D or Key.X }))
        {
            return $"{text} is VS Code's own, which it takes before the viewer sees it";
        }

        // Ctrl with a figure is the desktop's to give in the view only (D6).
        if (chord is { Ctrl: true, Alt: false, Key: >= Key.D0 and <= Key.D9 } && !view)
        {
            return $"{text} can be given only in the view, where a browser's tab keys don't reach";
        }

        // The keys a list, a box or the graph uses: fixed there, free in the view (D6).
        var moving = chord.Key is Key.Up or Key.Down or Key.Left or Key.Right;
        if (moving && !view)
        {
            return "The arrows select and move nodes, and move in boxes and lists: outside the view they can't be given to a command";
        }

        if (moving && chord is { Ctrl: true, Alt: false, Shift: false } && (mac || head == KeyHead.VsCodeViewer))
        {
            return mac ? $"{text} is macOS's (moving between desktops)" : $"{text} is VS Code's own, which it takes before the viewer sees it";
        }

        if (chord is { Key: Key.Space, Ctrl: false, Alt: false } && !view)
        {
            return "Space presses what's focused or opens the palette: outside the view it can't be given to a command";
        }

        if (chord.Key is Key.Home or Key.End or Key.PageUp or Key.PageDown && !view)
        {
            return "Home, End, Page Up and Page Down move in boxes and lists: outside the view they can't be given to a command";
        }

        if (chord.Key == Key.Enter && !view)
        {
            return "Enter keeps what's typed, presses, or names the node: outside the view it can't be given to a command";
        }

        // A text box keeps every key it types or edits with.
        if (context == KeyContext.TextBox && (chord is { Ctrl: false, Alt: false } || chord.Key is Key.Home or Key.End))
        {
            return $"A text box types or edits with {text}";
        }

        return null;
    }
}
