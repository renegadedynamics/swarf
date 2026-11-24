using System.Text;
using Avalonia.Input;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App;

// The key table names keys to read, write and refuse them, and handles none itself (MainView asks it), so the keys page's
// check of what the handlers act on passes over this file by its mark. keys-page: sorts keys, handles none.

/// <summary>
/// One key with the keys held with it, as the palette writes it ("Ctrl+Shift+F", "Shift+E", "F", "["): Ctrl means Cmd
/// on a Mac, as everywhere in Swarf (C15).
/// </summary>
public sealed record KeyChord(Key Key, bool Ctrl = false, bool Shift = false, bool Alt = false)
{
    /// <summary>As the palette, the menus and the keys page write it, platform-free (Ctrl, not Cmd).</summary>
    public string Text => (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + Name(Key);

    public override string ToString() => Text;

    /// <summary>The chord a key event is, or null for a modifier pressed alone.</summary>
    public static KeyChord? Of(KeyEventArgs e) => Of(e.Key, e.KeyModifiers);

    /// <inheritdoc cref="Of(KeyEventArgs)"/>
    public static KeyChord? Of(Key key, KeyModifiers modifiers) => key is Key.None or Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or
        Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.CapsLock or Key.NumLock or Key.Scroll
        ? null
        : new KeyChord(Same(key), modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta), modifiers.HasFlag(KeyModifiers.Shift),
                       modifiers.HasFlag(KeyModifiers.Alt));

    /// <summary>The chord a written key is ("Ctrl+Shift+F"; Cmd and Option read as Ctrl and Alt), or null for one Swarf
    /// can't read (a wheel, words).</summary>
    public static KeyChord? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var parts = text.Trim().Split('+');
        // "Ctrl++" is the plus key with Ctrl: the last part is the key, empty where it was a plus.
        var name = parts[^1].Length == 0 && parts.Length > 1 ? "+" : parts[^1];
        var held = parts.Length > 1 && parts[^1].Length == 0 ? parts[..^2] : parts[..^1];
        bool ctrl = false, shift = false, alt = false;
        foreach (var h in held)
        {
            switch (h)
            {
                case "Ctrl" or "Cmd":
                    ctrl = true;
                    break;
                case "Shift":
                    shift = true;
                    break;
                case "Alt" or "Option":
                    alt = true;
                    break;
                default:
                    return null;
            }
        }

        return KeyOf(name) is { } key ? new KeyChord(key, ctrl, shift, alt) : null;
    }

    /// <summary>Every chord a palette's shortcut names ("F8 or Ctrl+'"): those Swarf can read.</summary>
    public static IReadOnlyList<KeyChord> All(string? shortcut) =>
        shortcut is null ? [] : [.. shortcut.Split(" or ", StringSplitOptions.TrimEntries).Select(Parse).OfType<KeyChord>()];

    // A key with two keys on the keyboard (5 and the keypad's 5) is one key to a maker.
    private static Key Same(Key key) => key switch
    {
        >= Key.NumPad0 and <= Key.NumPad9 => Key.D0 + (key - Key.NumPad0),
        Key.Add => Key.OemPlus,
        Key.Subtract => Key.OemMinus,
        Key.Return => Key.Enter,
        _ => key,
    };

    /// <summary>A key as the palette writes it.</summary>
    public static string Name(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        >= Key.A and <= Key.Z => key.ToString(),
        Key.Escape => "Esc",
        Key.Back => "Backspace",
        Key.Enter => "Enter",
        Key.OemQuotes => "'",
        Key.OemOpenBrackets => "[",
        Key.OemCloseBrackets => "]",
        Key.OemComma => ",",
        Key.OemPeriod => ".",
        Key.OemQuestion => "/",
        Key.OemSemicolon => ";",
        Key.OemPipe => "\\",
        Key.OemTilde => "`",
        Key.OemPlus => "=",
        Key.OemMinus => "-",
        Key.Apps => "Menu",
        Key.PageUp => "Page Up",
        Key.PageDown => "Page Down",
        _ => key.ToString(),
    };

    private static Key? KeyOf(string name)
    {
        if (name.Length == 1 && char.IsAsciiLetterUpper(name[0]))
        {
            return Key.A + (name[0] - 'A');
        }

        if (name.Length == 1 && char.IsAsciiDigit(name[0]))
        {
            return Key.D0 + (name[0] - '0');
        }

        foreach (var key in Enum.GetValues<Key>())
        {
            if (Name(key) == name)
            {
                return Same(key);
            }
        }

        return null;
    }
}

/// <summary>
/// The keys of the palette's commands (C15, proposed): one table, the built-in defaults (each command's own shortcut, as
/// the palette declares it, and the few added here) with the maker's changes laid over them, kept in the preferences
/// on this machine and never in a document. Whose key it is stays <see cref="Ui.Keeps(object?, KeyEventArgs)"/>'s to say:
/// a box being typed in keeps its letters whatever is bound, and a node's key acts only where the focus is about the node.
/// </summary>
public sealed class KeyTable
{
    /// <summary>The preference the maker's keys are kept in: a line for each changed command, its key, a tab, then the
    /// chord ("op.fillet\tShift+F"), or <c>none</c> for a command whose key was taken away. An empty key is a slip, said as
    /// any other line that can't be read.</summary>
    public const string Preference = "keys";

    /// <summary>The palette's entry for sketch mode's Pattern in a line tool, which has Shift+I.</summary>
    public const string PatternInALine = "Sketch: Pattern in a line";

    /// <summary>
    /// Default keys Swarf adds for commands the palette declares none for (settled by the owner, 24 November 2026). The
    /// operations a maker adds most have Shift with the operation's first letter, as no platform, browser or screen reader
    /// takes Shift with a letter (it is a capital letter, which a box being typed in keeps), sketch mode's tools take only
    /// L, R, C and A with Shift and none of these operations is offered there, and the view's bare letters stay as they
    /// were. Move is V, the move tool's key in drawing programs, as M pins a measurement and Shift+M clears them. Sketch
    /// mode's Pattern in a line is Shift+I, a second way to copy beside Mirror's I (every letter of its name is taken): a
    /// command key, not a tool's letter, so the maker can change it as any other.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Added { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Core.Operations.Flow.Sketch] = "Shift+S",
        ["op.extrude"] = "Shift+E",
        ["op.fillet"] = "Shift+F",
        ["op.hole"] = "Shift+H",
        ["op.move"] = "Shift+V",
        [PatternInALine] = "Shift+I",
    };

    /// <summary>
    /// Commands whose key is another's (C15, proposed): the two states of one toggle, each in the palette by its own words,
    /// whose key is the toggle's, so moving it moves both, and the keys page shows it once. Ctrl+E is "Suppress or switch
    /// back on"; "Suppress the node" and "Unsuppress the node" show it and follow it. No other command shares a key (a
    /// test holds every default to one command, but these).
    /// </summary>
    public static IReadOnlyDictionary<string, string> Follows { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Suppress the node"] = MainView.SuppressToggle,
        ["Unsuppress the node"] = MainView.SuppressToggle,
    };

    // How a key taken away is written.
    private const string None = "none";

    private readonly Dictionary<string, KeyChord?> _mine;

    private KeyTable(Dictionary<string, KeyChord?> mine) => _mine = mine;

    /// <summary>Swarf's own keys, nothing changed.</summary>
    public static KeyTable Defaults => new(new Dictionary<string, KeyChord?>(StringComparer.Ordinal));

    /// <summary>The maker's changes: a command's key, or null for one taken away.</summary>
    public IReadOnlyDictionary<string, KeyChord?> Mine => _mine;

    /// <summary>The maker's keys as kept in <paramref name="preferences"/>, or Swarf's own and why, where what is kept can't
    /// be read (a line that isn't a command and a key, a key Swarf can't read or won't bind, two commands given one key):
    /// never some of them quietly.</summary>
    public static (KeyTable Table, string? Problem) Read(IPreferences? preferences)
    {
        var text = preferences?.Get(Preference);
        if (string.IsNullOrWhiteSpace(text))
        {
            return (Defaults, null);
        }

        var mine = new Dictionary<string, KeyChord?>(StringComparer.Ordinal);
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < lines.Length; i++)
        {
            var parts = lines[i].Split('\t');
            string? Bad(string why) => $"Your keys couldn't be read (line {i + 1}, \"{lines[i]}\": {why}), so Swarf's own are used. Choose Keys and navigation… in the palette to set them again.";
            if (parts.Length != 2 || parts[0].Length == 0)
            {
                return (Defaults, Bad("not a command and a key"));
            }

            KeyChord? chord = null;
            if (parts[1].Length == 0)
            {
                return (Defaults, Bad("no key written: \"none\" takes a command's key away"));
            }

            if (parts[1] != None)
            {
                if (KeyChord.Parse(parts[1]) is not { } read)
                {
                    return (Defaults, Bad("not a key Swarf knows"));
                }

                if (Fixed(read) is { } fixedKey)
                {
                    return (Defaults, Bad(fixedKey));
                }

                if (mine.FirstOrDefault(m => m.Value == read) is { Key: { } other })
                {
                    return (Defaults, Bad($"{read.Text} is given to {other} too"));
                }

                chord = read;
            }

            mine[parts[0]] = chord;
        }

        return (new KeyTable(mine), null);
    }

    /// <summary>Keeps the maker's changes in <paramref name="preferences"/>, in the order of their commands, so the file
    /// doesn't change for nothing.</summary>
    public void Write(IPreferences preferences)
    {
        var text = new StringBuilder();
        foreach (var (command, chord) in _mine.OrderBy(m => m.Key, StringComparer.Ordinal))
        {
            text.Append(command).Append('\t').Append(chord?.Text ?? None).Append('\n');
        }

        preferences.Set(Preference, text.ToString());
    }

    /// <summary>The command's default key: as the palette declares it, or the one added here.</summary>
    public static string? Default(PaletteItem item) => item.Shortcut ?? Added.GetValueOrDefault(item.Key);

    /// <summary>The key a command has now: the maker's, else its default; null for none.</summary>
    public string? Shown(PaletteItem item) => _mine.TryGetValue(item.Key, out var mine) ? mine?.Text : Default(item);

    /// <summary>The palette's items with the keys they have now, each remembering its default.</summary>
    public IReadOnlyList<PaletteItem> Apply(IReadOnlyList<PaletteItem> items) =>
        [.. items.Select(i => Follows.TryGetValue(i.Key, out var leader) && items.FirstOrDefault(l => l.Key == leader) is { } led
            ? i with { Shortcut = Shown(led), Default = Default(led) }
            : i with { Shortcut = Shown(i), Default = Default(i) })];

    /// <summary>The command given <paramref name="chord"/> now that the window's key handler doesn't know of itself: one the
    /// maker gave a key, or one added here. Null where the chord is its default command's, handled as it always was.</summary>
    public static PaletteItem? Bound(IReadOnlyList<PaletteItem> applied, KeyChord chord) =>
        applied.FirstOrDefault(i => !Follows.ContainsKey(i.Key) && i.Shortcut != i.Default && KeyChord.All(i.Shortcut).Contains(chord)) ??
        applied.FirstOrDefault(i => !Follows.ContainsKey(i.Key) && i.Shortcut == i.Default && i.Shortcut is not null && Added.TryGetValue(i.Key, out var p) && p == i.Shortcut &&
                                    KeyChord.All(i.Shortcut).Contains(chord));

    /// <summary>Whether <paramref name="chord"/> is a default the maker has moved away (and no command has now): it does
    /// nothing, rather than its old command.</summary>
    public static bool Freed(IReadOnlyList<PaletteItem> applied, KeyChord chord) =>
        applied.Any(i => i.Default != i.Shortcut && KeyChord.All(i.Default).Contains(chord)) &&
        !applied.Any(i => KeyChord.All(i.Shortcut).Contains(chord));

    /// <summary>Whether any change the maker made, or a key added here, could be what <paramref name="chord"/> means: cheap,
    /// so the palette's list is made only for a key that may need it.</summary>
    public bool Concerns(KeyChord chord) =>
        _mine.Count > 0 || Added.Values.Any(p => KeyChord.Parse(p) == chord);

    /// <summary>The command that has <paramref name="chord"/> now, other than <paramref name="except"/>.</summary>
    public static PaletteItem? Holder(IReadOnlyList<PaletteItem> applied, KeyChord chord, string? except = null) =>
        applied.FirstOrDefault(i => i.Key != except && !Follows.ContainsKey(i.Key) && (except is null || Follows.GetValueOrDefault(i.Key) != except) &&
                                    KeyChord.All(i.Shortcut).Contains(chord));

    /// <summary>The table with <paramref name="command"/> given <paramref name="chord"/> (null: no key), any other command
    /// holding it losing it (the maker said to give it over), and a command given back its default forgotten.</summary>
    public KeyTable With(IReadOnlyList<PaletteItem> applied, string command, KeyChord? chord)
    {
        command = Follows.GetValueOrDefault(command) ?? command; // a toggle's state: the toggle's key
        var mine = new Dictionary<string, KeyChord?>(_mine, StringComparer.Ordinal);
        if (chord is not null)
        {
            foreach (var holder in applied.Where(i => i.Key != command && !Follows.ContainsKey(i.Key) && KeyChord.All(i.Shortcut).Contains(chord)))
            {
                mine[holder.Key] = null;
            }
        }

        var item = applied.FirstOrDefault(i => i.Key == command);
        if (item is not null && KeyChord.All(item.Default) is var defaults && (chord is null ? item.Default is null : defaults.Count == 1 && defaults[0] == chord))
        {
            mine.Remove(command); // its own default again
        }
        else
        {
            mine[command] = chord;
        }

        return new KeyTable(mine);
    }

    /// <summary>The table with <paramref name="command"/> given its default key back.</summary>
    public KeyTable Reset(string command)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        var mine = new Dictionary<string, KeyChord?>(_mine, StringComparer.Ordinal);
        mine.Remove(command);
        return new KeyTable(mine);
    }

    /// <summary>The maker's keys given to commands this Swarf hasn't got (renamed, or gone): listed, never quietly lost.</summary>
    public IReadOnlyList<(string Command, KeyChord? Chord)> Orphans(IReadOnlyList<PaletteItem> applied) =>
        [.. _mine.Where(m => !applied.Any(i => i.Key == m.Key)).Select(m => (m.Key, m.Value))];

    /// <summary>The table without the maker's key for a command it hasn't got.</summary>
    public KeyTable Forget(string command) => Reset(command);

    /// <summary>
    /// Why a chord can't be given to a command (C15, proposed), or null where it can: the keys with settled meanings
    /// everywhere (Esc steps back, Tab moves the focus, Enter keeps, Space opens the palette or presses, the arrows select
    /// and move, Delete and Backspace delete, F2 names, F1 is help), the menu's keys, the editing keys every text box has
    /// (undo, redo, cut, copy, paste, select all), the window's own (the palette, new, open, save, save as), and the
    /// platforms' and the browsers' (close, quit, hide, minimise, print, a new tab, full screen, the developer tools,
    /// switching windows).
    /// </summary>
    public static string? Fixed(KeyChord chord) => chord switch
    {
        { Key: Key.Escape } => "Esc steps back, everywhere: it can't be given to a command",
        { Key: Key.Tab } => "Tab moves the focus: it can't be given to a command",
        { Key: Key.Enter } => "Enter keeps what's typed, presses, or names the node: it can't be given to a command",
        { Key: Key.Space, Ctrl: false, Alt: false } => "Space opens the palette or presses what's focused: it can't be given to a command",
        { Key: Key.Space } => "Ctrl+Space and Alt+Space are the system's (switching input, the window's menu)",
        { Key: Key.Up or Key.Down or Key.Left or Key.Right } => "The arrows select and move nodes, and move in boxes and lists: they can't be given to a command",
        { Key: Key.Home or Key.End or Key.PageUp or Key.PageDown } => "Home, End, Page Up and Page Down move in boxes and lists: they can't be given to a command",
        { Key: Key.Delete or Key.Back } => "Delete and Backspace delete: they can't be given to a command",
        { Key: Key.F1 } => "F1 opens the guide, as help is everywhere",
        { Key: Key.F2, Ctrl: false, Alt: false, Shift: false } => "F2 names the node, as it renames in every file list",
        { Key: Key.Apps } or { Key: Key.F10, Shift: true } => "The Menu key and Shift+F10 open the menu of what's focused",
        { Key: Key.F10 } => "F10 is the system's (the menu bar on Windows and Linux)",
        { Key: Key.F11 or Key.F12 } => "F11 and F12 are the system's and the browsers' (full screen, the developer tools)",
        { Key: Key.F4, Alt: true } => "Alt+F4 closes the window on Windows and Linux",
        { Ctrl: true, Key: Key.K or Key.N or Key.O or Key.S } => $"{chord.Text} is the window's own (the palette, new, open, save, save as)",
        { Ctrl: true, Key: Key.Z or Key.Y or Key.C or Key.X or Key.V or Key.A } => $"{chord.Text} is every text box's (undo, redo, copy, cut, paste, select all), and the node's",
        { Ctrl: true, Key: Key.Q or Key.W or Key.H or Key.M or Key.P or Key.T or Key.R or Key.L } =>
            $"{chord.Text} is the system's or the browser's (quit, close, hide, minimise, print, a new tab, reload, the address)",
        { Ctrl: true, Key: >= Key.D0 and <= Key.D9 } => $"{chord.Text} is the browser's (going to a tab)",
        { Ctrl: false, Alt: false, Shift: false, Key: Key.OemPlus or Key.OemMinus } => "+ and − step a polygon's sides in sketch mode",
        _ => null,
    };

    /// <summary>What sketch mode does with a chord, which it takes before any command (its tools' letters, a size's
    /// figures), or null: a command given such a key still has it outside sketch mode, and the keys page says so.</summary>
    public static string? InSketchMode(KeyChord chord)
    {
        if (chord is { Ctrl: false, Alt: false } && ModelView.SketchTools.FirstOrDefault(t => t.Key == chord.Key && t.Shift == chord.Shift) is { Label: { } label })
        {
            return $"in sketch mode {chord.Text} chooses the {label} tool there";
        }

        return chord is { Ctrl: false, Alt: false, Shift: false, Key: >= Key.D0 and <= Key.D9 or Key.OemPeriod }
            ? $"in sketch mode {chord.Text} starts a size being typed"
            : null;
    }
}
