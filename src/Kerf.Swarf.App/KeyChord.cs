using Avalonia.Input;

namespace Kerf.Swarf.App;

// A key and the keys held with it names keys to read, write and match them, and handles none itself (MainView asks the
// key table), so the keys page's check of what the handlers act on passes over this file by its mark.
// keys-page: sorts keys, handles none.

/// <summary>
/// One key with the keys held with it, as the palette writes it ("Ctrl+Shift+F", "Shift+E", "F", "["): Ctrl means Cmd
/// on a Mac, as everywhere in Swarf (C15). A figure or a punctuation key is the key in that place on the keyboard,
/// whatever the maker's layout prints on it (C15's keys batch, point 15), named as a US keyboard names it; a letter is
/// the letter the layout gives, as other programs' letters are.
/// </summary>
public sealed record KeyChord(Key Key, bool Ctrl = false, bool Shift = false, bool Alt = false)
{
    /// <summary>As the palette, the menus and the keys page write it, platform-free (Ctrl, not Cmd), a figure or a
    /// punctuation key by its US label.</summary>
    public string Text => Label(null);

    /// <summary>As <see cref="Text"/>, a figure or a punctuation key by the label the maker's own layout gives it, where
    /// <paramref name="labels"/> has seen it pressed; a punctuation key not yet seen says its label is a US keyboard's
    /// ("[ (US label)"), as it may not be what the maker's key shows. Wherever a key is shown to the maker (the palette,
    /// the menus, the tooltips, the keys page) it is written so.</summary>
    public string Label(KeyLabels? labels) =>
        (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + (labels?.Name(Key) ?? Name(Key)) +
        (labels?.Unsure(Key) == true ? " (US label)" : "");

    public override string ToString() => Text;

    /// <summary>Whether it is one character, alone or with Shift: a letter, a figure or a punctuation key with neither
    /// Ctrl nor Alt. Such a key acts only where the model has the focus, and the Single-letter keys switch turns every one
    /// off (D1; WCAG 2.1's success criterion 2.1.4).</summary>
    public bool SingleCharacter => !Ctrl && !Alt && (Key is >= Key.A and <= Key.Z || IsFigureOrPunctuation(Key));

    /// <summary>The chord a key event is, or null for a modifier pressed alone.</summary>
    public static KeyChord? Of(KeyEventArgs e) => Of(e.Key, e.KeyModifiers, e.PhysicalKey);

    /// <summary>The chord a key is, with the keys held, read by its place on the keyboard where it's a figure or a
    /// punctuation key and the platform says where it was (<paramref name="physical"/>), else by the key the layout gave.</summary>
    public static KeyChord? Of(Key key, KeyModifiers modifiers, PhysicalKey physical = PhysicalKey.None)
    {
        if (key is Key.None or Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or
            Key.CapsLock or Key.NumLock or Key.Scroll)
        {
            return null;
        }

        // A figure's or punctuation's place, not what the layout calls it: a German keyboard's ü is where a US one has [,
        // and Shift+1 is the 1 key whatever Shift makes of it. But a letter is always the layout's, wherever it sits: an
        // AZERTY keyboard's M is where a US one has ;, and Dvorak's Z where a US one has /, so Ctrl+Z must stay Ctrl+Z.
        var at = key is not (>= Key.A and <= Key.Z) && IsFigureOrPunctuation(physical) ? physical.ToQwertyKey() : key;
        return new KeyChord(Same(at), modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta), modifiers.HasFlag(KeyModifiers.Shift),
                            modifiers.HasFlag(KeyModifiers.Alt));
    }

    /// <summary>Whether a place on the keyboard is a figure's or a punctuation key's, read by its place (point 15).</summary>
    public static bool IsFigureOrPunctuation(PhysicalKey physical) => physical is >= PhysicalKey.Digit0 and <= PhysicalKey.Digit9 or PhysicalKey.Minus or
        PhysicalKey.Equal or PhysicalKey.BracketLeft or PhysicalKey.BracketRight or PhysicalKey.Backslash or PhysicalKey.Semicolon or PhysicalKey.Quote or
        PhysicalKey.Backquote or PhysicalKey.Comma or PhysicalKey.Period or PhysicalKey.Slash or PhysicalKey.IntlBackslash;

    /// <summary>Whether a key is a figure or a punctuation key, as a chord names it.</summary>
    public static bool IsFigureOrPunctuation(Key key) => key is >= Key.D0 and <= Key.D9 or Key.OemMinus or Key.OemPlus or Key.OemOpenBrackets or
        Key.OemCloseBrackets or Key.OemPipe or Key.OemSemicolon or Key.OemQuotes or Key.OemTilde or Key.OemComma or Key.OemPeriod or Key.OemQuestion or
        Key.OemBackslash or Key.Multiply or Key.Divide or Key.Decimal;

    /// <summary>The chord a written key is ("Ctrl+Shift+F"; Cmd and Option read as Ctrl and Alt), or null for one Swarf
    /// can't read (a wheel, words).</summary>
    public static KeyChord? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var parts = text.Trim().Split('+');
        var name = parts[^1];
        var held = parts[..^1];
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

    // A key with two keys on the keyboard (5 and the keypad's 5) is one key to a maker.
    private static Key Same(Key key) => key switch
    {
        >= Key.NumPad0 and <= Key.NumPad9 => Key.D0 + (key - Key.NumPad0),
        Key.Add => Key.OemPlus,
        Key.Subtract => Key.OemMinus,
        Key.Return => Key.Enter,
        _ => key,
    };

    /// <summary>A key as the palette writes it, a figure or a punctuation key by its US label.</summary>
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
        // The keypad's, which have no key of their own elsewhere: named so as not to be taken for / and . on the keyboard.
        Key.Multiply => "Num *",
        Key.Divide => "Num /",
        Key.Decimal => "Num .",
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
/// The labels the maker's own keyboard gives its figures and punctuation keys, learnt as they're pressed (C15, point
/// 15): Avalonia 12 can't ask a platform what its layout prints on a key, so a key is shown by its US label, said as
/// such on the keys page, until it has been pressed here once without Shift, Ctrl or Alt. Learnt again on every such
/// press, so a label never outlives a change of layout. One for each window, never shared, as tests run side by side.
/// </summary>
public sealed class KeyLabels
{
    private readonly Dictionary<Key, string> _learnt = [];

    /// <summary>Learns what a press of a figure or a punctuation key types on the layout in use now; true where a label
    /// changed, so what shows it can show it again.</summary>
    public bool Learn(KeyEventArgs e) => Learn(e.KeyModifiers, e.PhysicalKey, e.KeySymbol);

    /// <inheritdoc cref="Learn(KeyEventArgs)"/>
    public bool Learn(KeyModifiers modifiers, PhysicalKey physical, string? symbol)
    {
        // Only a plain press: Shift types the key's other character, and Ctrl or Alt may type nothing or something else. A
        // figure is always named by its figure (Keys 5): every layout prints it on its key, though a French keyboard types
        // it with Shift and its 1 key types & alone, and "Shift+&" for Swarf's Shift+1 would name the key by what it isn't.
        if (modifiers != KeyModifiers.None || !KeyChord.IsFigureOrPunctuation(physical) || physical is >= PhysicalKey.Digit0 and <= PhysicalKey.Digit9)
        {
            return false;
        }

        var key = physical.ToQwertyKey();
        var before = _learnt.GetValueOrDefault(key);
        if (symbol is { Length: 1 } typed && !char.IsControl(typed[0]) && !char.IsWhiteSpace(typed[0]))
        {
            _learnt[key] = typed.ToUpperInvariant();
        }
        else
        {
            // A dead key (an accent waiting for its letter) types nothing yet: what was learnt before may be another
            // layout's, so it's forgotten rather than kept.
            _learnt.Remove(key);
        }

        return before != _learnt.GetValueOrDefault(key);
    }

    /// <summary>The key's name: the maker's layout's label where it's been learnt, else the palette's.</summary>
    public string Name(Key key) => _learnt.GetValueOrDefault(key) ?? KeyChord.Name(key);

    /// <summary>Whether the key is shown by its US label, not yet learnt from the maker's layout.</summary>
    public bool UsLabel(Key key) => KeyChord.IsFigureOrPunctuation(key) && !_learnt.ContainsKey(key);

    /// <summary>Whether the key's label may be wrong for the maker's keyboard: a punctuation key not yet learnt. A figure's
    /// label is printed on its key on every layout (a French keyboard's 1 key has 1 on it, with Shift), so it is never
    /// in doubt; the keypad's are named by the keypad.</summary>
    public bool Unsure(Key key) => UsLabel(key) && key is not (>= Key.D0 and <= Key.D9 or Key.Multiply or Key.Divide or Key.Decimal);

    /// <summary>No label learnt: what a control drawn before any key was pressed shows, each unsure label marked.</summary>
    public static KeyLabels None => new();
}
