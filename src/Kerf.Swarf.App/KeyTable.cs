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
/// box is typed in, where it keeps every other key. The keyboard pointer's context is the narrowest of all, asked only while
/// the pointer is out and the 3D view itself has the focus (pick by keys, C15), ahead of sketching, the view and
/// everywhere, so the sweep refuses a key of its own that any of those has.
/// </summary>
public enum KeyContext
{
    Everywhere,
    View,
    Sketching,
    TextBox,
    Pointer,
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
/// only where Backspace is the delete key (a Mac); <paramref name="Quiet"/> one kept so that a hand already on Shift or
/// Alt isn't refused (as the window's key switch always let them be), which the palette and the menus don't show;
/// <paramref name="OnlyWhereFree"/> one that is there only where its head and platform let it be given (D6: Ctrl+arrows,
/// which macOS keeps), and on other heads isn't a key at all rather than a fixed one; <paramref name="StandIn"/> one that
/// is there only where its command's first key may be the head's own (the roll ruling: Ctrl+Alt+Left and Right in a
/// browser on Windows and Linux, whose Back and Forward are Alt+Left and Alt+Right; not tried in a real browser).</summary>
public sealed record KeyRow(KeyChord Chord, KeyContext Context, string Command, KeySource Source = KeySource.SwarfsOwn, string? Why = null,
                            bool WhereBackspaceDeletes = false, bool Quiet = false, bool OnlyWhereFree = false, bool StandIn = false);

/// <summary>The maker's change to one command's keys in one context, relative to the layer below (Swarf's own and the set
/// chosen, D8): the keys added, and the keys of that layer taken away. Never a copy of the layer, so a fix to a set, or
/// another set chosen, reaches every key the maker didn't touch. A fixed key is always its command's own and never
/// written here.</summary>
public sealed record KeyChange(string Command, KeyContext Context, IReadOnlyList<KeyChord> Add, IReadOnlyList<KeyChord> Remove);

/// <summary>How a change of keys in this window met one made meanwhile in another Swarf window (C15).</summary>
public enum KeyConflictKind
{
    /// <summary>Both changed one command's keys in a context: this window's, the later, replaced the other's.</summary>
    Replaced,

    /// <summary>The other gave a command a key this window has just given another: this window's, the later, took it.</summary>
    Taken,

    /// <summary>Merged with the other's change, this window's doesn't act as meant.</summary>
    NotAsMeant,

    /// <summary>This window's change, made earlier and not saved, met the other's, made since and saved: the other's,
    /// the later, won. With a key, the other gave it to <see cref="KeyConflict.Taker"/>.</summary>
    Superseded,
}

/// <summary>A command's keys in a context changed in this window and, meanwhile, in another Swarf window (C15), by
/// <paramref name="Kind"/>. <paramref name="Before"/> are the keys it had there (Replaced, Taken) or the keys meant here
/// (NotAsMeant); <paramref name="Now"/> are the keys in force. Where Taken, <paramref name="Chord"/> is the key taken and
/// <paramref name="Taker"/> the command given it here.</summary>
public sealed record KeyConflict(string Command, KeyContext Context, IReadOnlyList<KeyChord> Before, IReadOnlyList<KeyChord> Now, KeyConflictKind Kind,
                                 KeyChord? Chord = null, string? Taker = null)
{
    /// <summary>Whether this window's change replaced the other's to the same command's keys.</summary>
    public bool Replaced => Kind == KeyConflictKind.Replaced;
}

/// <summary>What keeping a window's keys (<see cref="KeyTable.Keep"/>) kept: the table as kept now, the changes of another
/// window this one's replaced or that change what this one meant, the set another window chose that this one's choice
/// replaced, whether the single-letter switch another window changed was replaced, and what couldn't be read, set aside;
/// and <paramref name="Kept"/>, the table as the preferences kept it before (without any change of this run's that
/// couldn't be saved), which is what is saved where this keeping couldn't be either.</summary>
public sealed record KeyKeeping(KeyTable Table, IReadOnlyList<KeyConflict> Conflicts, string? SetReplaced, bool LettersReplaced, IReadOnlyList<string> Problems,
                                KeyTable? Kept = null, string? SetSuperseded = null, bool LettersSuperseded = false);

/// <summary>A key of the maker's that isn't in force here, and why: refused on this head or platform (D6), or given to
/// two commands in one context. Kept, and written back, so it acts again wherever it can; the keys page says it.</summary>
public sealed record KeyAside(KeyChord Chord, KeyContext Context, string Command, string Why);

/// <summary>A change kept as it was written that this Swarf can't read (a two-key entry, a context it doesn't know):
/// written back untouched, and said.</summary>
public sealed record KeyUnread(string Json, string Why);

/// <summary>A key of the layer below (Swarf's own or the set's) that a change of set would bring into force but the maker's
/// own keys keep out (D8), to be asked about: <paramref name="Holder"/> is the command the maker gave that key to there,
/// if any; <paramref name="Removed"/> whether the maker took it from <paramref name="Row"/>'s command. Both may hold.</summary>
public sealed record KeyClash(KeyRow Row, string? Holder, bool Removed);

/// <summary>A clash (<see cref="KeyClash"/>) the maker answered Keep mine to, for <paramref name="Set"/>: remembered
/// (<see cref="KeyTable.KeptPreference"/>), so the same clash isn't asked again on every change of set; a different one
/// is. Reset to the set forgets them, and the keys page marks each key so kept "your own, kept over the set's".</summary>
public sealed record KeyKept(string Set, KeyChord Chord, KeyContext Context, string Command, string? Holder, bool Removed)
{
    /// <summary>Whether this is the answer to <paramref name="clash"/> when choosing <paramref name="set"/>.</summary>
    public bool Answers(string set, KeyClash clash) =>
        Set == set && Chord == clash.Row.Chord && Context == clash.Row.Context && Command == clash.Row.Command && Holder == clash.Holder && Removed == clash.Removed;
}

/// <summary>A wider key a set's key in a narrower context hides there (<paramref name="By"/>): SOLIDWORKS's Space in the
/// view over the palette's Space everywhere, with the 3D view focused; Onshape's I in sketch mode over the view's I.</summary>
public sealed record KeyHidden(KeyRow Hidden, KeyRow By);

/// <summary>A key of Swarf's own that a set gives another command (<paramref name="Taker"/>'s), so its own command has it
/// no longer while the set is chosen (point 2 of the keys batch).</summary>
public sealed record KeyGiven(KeyRow Lost, KeyRow Taker);

/// <summary>Where Swarf runs, for the keys it can't be given (D6).</summary>
public sealed record KeyPlace(KeyHead Head, KeyPlatform Platform)
{
    /// <summary>The desktop on Windows: what a table made with no place is for (the tests', the guide's).</summary>
    public static KeyPlace Default { get; } = new(KeyHead.Desktop, KeyPlatform.Windows);
}

/// <summary>How a press is looked up: the contexts that apply now, most particular first; whether the model has the
/// focus (the view or the graph), where one-character keys may act; whether Backspace is the delete key; and whether the
/// 3D view itself has the focus, where D6's keys of a list (the arrows, Space, Enter, Home, End, Page Up and Down, Ctrl
/// with a figure) given in the view act, never in the graph, which keeps them.</summary>
public sealed record KeyLookup(IReadOnlyList<KeyContext> Contexts, bool ModelFocused, bool BackspaceDeletes, bool ViewFocused = false);

/// <summary>
/// Every key Swarf has, one table (C15's keys and navigation, D1): Swarf's own rows (<see cref="SwarfKeys"/>), less the
/// keys the set chosen gives other commands, with the set's own (<see cref="KeySet"/>, Keys as in…), and then the maker's
/// changes over them (D8), each a command's keys in a context. A fixed key (<see cref="Fixed"/>) is always its command's own: a change holds only the maker's keys over the
/// keys that can be changed. The window's key handler asks <see cref="Find"/> after the modal owners and the focused
/// control have had a press; the palette, the menus, the tooltips and the keys page show <see cref="Shown"/>. Kept in the
/// preferences on this machine, never in a document.
/// </summary>
public sealed class KeyTable
{
    /// <summary>The preference the maker's changes are kept in, as JSON (<see cref="Write"/>).</summary>
    public const string Preference = "keys";

    /// <summary>Where a value of <see cref="Preference"/> that couldn't be read at all is moved, untouched, so nothing a
    /// maker kept is lost by the next write; the keys page offers to forget it.</summary>
    public const string UnreadPreference = "keys.unread";

    /// <summary>The preference the key set chosen is kept in: its name (<see cref="KeySets.Names"/>), never a copy of it.</summary>
    public const string SetPreference = "keys.set";

    /// <summary>The preference the Single-letter keys switch is kept in: <c>on</c> or <c>off</c>.</summary>
    public const string SingleLettersPreference = "keys.single-letters";

    /// <summary>The preference the clashes the maker answered Keep mine to are remembered in, as JSON
    /// (<see cref="KeyKept"/>), so the same clash isn't asked again (Keys 5, N2).</summary>
    public const string KeptPreference = "keys.kept";

    /// <summary>Swarf's own key set's name in <see cref="SetPreference"/>.</summary>
    public const string SwarfsOwn = "swarf";

    /// <summary>The format the maker's changes are written in: 2, keys added and taken away (keys step 4). Form 1, each
    /// command's whole list, which builds since keys step 1 wrote and no release did, is read as changes over Swarf's own.</summary>
    public const int Format = 2;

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
    private readonly IReadOnlyList<KeyUnread> _unread;
    private readonly IReadOnlyList<KeyKept> _kept;
    private Work? _worked;
    private KeyTable? _bare;

    // The table worked out: the layer below, what the maker took from it, the maker's own, and what each key is now.
    private sealed record Work(IReadOnlyList<KeyRow> Lower, IReadOnlyList<KeyAside> SetAside, IReadOnlyList<KeyRow> Rows, IReadOnlyList<KeyAside> Aside,
                               IReadOnlyList<KeyRow> Displaced, IReadOnlyList<KeyRow> Removed, IReadOnlyList<KeyGiven> Given, IReadOnlyList<KeyHidden> Hidden);

    private KeyTable(IReadOnlyList<KeyChange> changes, IReadOnlyList<KeyUnread> unread, bool singleLetters, KeyPlace place, KeySet set, string setName,
                     IReadOnlyList<KeyKept>? kept = null)
    {
        _kept = kept ?? [];
        _changes = [.. changes.Where(c => c.Add.Count > 0 || c.Remove.Count > 0).OrderBy(c => c.Command, StringComparer.Ordinal).ThenBy(c => c.Context)];
        _unread = unread;
        SingleLetters = singleLetters;
        Place = place;
        KeySet = set;
        Set = setName;
    }

    /// <summary>Swarf's own keys, nothing changed, single letters on, on the desktop.</summary>
    public static KeyTable Defaults { get; } = new([], [], true, KeyPlace.Default, KeySet.Swarf, SwarfsOwn);

    /// <summary>Swarf's own keys where Swarf runs, or a set's over them.</summary>
    public static KeyTable For(KeyPlace place, KeySet? set = null) => new([], [], true, place, set ?? KeySet.Swarf, (set ?? KeySet.Swarf).Name);

    /// <summary>Where Swarf runs: what decides the keys it refuses.</summary>
    public KeyPlace Place { get; }

    /// <summary>The key set in use (Keys as in…): Swarf's own where none is chosen, or where the one kept can't be used.</summary>
    public KeySet KeySet { get; }

    /// <summary>The key set's name as kept (<see cref="SetPreference"/>): the set in use, or one kept that this Swarf can't
    /// use, written back as it was so nothing kept is lost (Swarf's own used meanwhile, and that said).</summary>
    public string Set { get; }

    /// <summary>Whether one-character keys act (the Single-letter keys switch, D1).</summary>
    public bool SingleLetters { get; }

    /// <summary>The maker's changes, by command, then context.</summary>
    public IReadOnlyList<KeyChange> Changes => _changes;

    /// <summary>The clashes the maker answered Keep mine to, remembered so they aren't asked again.</summary>
    public IReadOnlyList<KeyKept> Kept => _kept;

    /// <summary>Changes kept as written that this Swarf couldn't read, written back untouched.</summary>
    public IReadOnlyList<KeyUnread> Unread => _unread;

    /// <summary>Every key in force: the layer below less what the maker took away and what the maker's own keys take, with
    /// the maker's own; a key of Swarf's own the set gives another command, where that key of the set's is in force.</summary>
    public IReadOnlyList<KeyRow> Rows => Worked().Rows;

    /// <summary>The maker's keys not in force here, and why (D6: a set or a key a head refuses still loads, the rest
    /// applied, and the keys page says which key).</summary>
    public IReadOnlyList<KeyAside> Aside => Worked().Aside;

    /// <summary>Keys of the layer below a key of the maker's own took the place of (D8: the maker's own keys win).</summary>
    public IReadOnlyList<KeyRow> Displaced => Worked().Displaced;

    /// <summary>Keys of the layer below the maker took away.</summary>
    public IReadOnlyList<KeyRow> Removed => Worked().Removed;

    /// <summary>The keys before the maker's changes (Swarf's own and the set's, worked out as with no change): what Put back
    /// puts back.</summary>
    public IReadOnlyList<KeyRow> SetRows => (_bare ??= With([])).Rows;

    /// <summary>The set's keys this head or platform refuses (D6), each with why: not in force here, said on the keys page
    /// with another way in; the rest of the set loads.</summary>
    public IReadOnlyList<KeyAside> SetAside => Worked().SetAside;

    /// <summary>Swarf's own keys a key of the set's in force gives another command, and to which.</summary>
    public IReadOnlyList<KeyGiven> GivenAway => Worked().Given;

    /// <summary>Keys in force a key of the set's in a narrower context hides there.</summary>
    public IReadOnlyList<KeyHidden> Hidden => Worked().Hidden;

    /// <summary>Whether Alt with Left or Right may be the head's own here, so a stand-in key is given beside it: a browser
    /// on Windows or Linux, whose Back and Forward they are. Swarf asks the browser to leave them to it, which it can't
    /// know it does (not tried in a real browser).</summary>
    public bool AltArrowsMayBeLost => Place.Head == KeyHead.Browser && Place.Platform != KeyPlatform.Mac;

    /// <summary>Whether a row is fixed here: one of Swarf's own whose key can't be given in its context.</summary>
    public bool IsFixed(KeyRow row) => row.Source != KeySource.Mine && Fixed(row.Chord, row.Context, Place.Head, Place.Platform) is not null;

    // How narrow a context is: a narrower one's key is looked up first and hides a wider one's.
    private static int Narrowness(KeyContext context) => context switch
    {
        KeyContext.Pointer => 3,
        KeyContext.Sketching => 2,
        KeyContext.View => 1,
        _ => 0,
    };

    private Work Worked()
    {
        if (_worked is { } done)
        {
            return done;
        }

        // The layer below: Swarf's own (a row there only where its key is free goes where its head or platform keeps the
        // key) and the set's, those this head or platform refuses set aside, said with another way in (D6).
        // A key the head never lets reach the page (Ctrl+N in a browser) isn't one there at all, rather than a fixed key that
        // never acts.
        // So is a quiet variant of one (Ctrl+Alt+N, a hand on Alt let be), which would be the key's only one left.
        var lower = SwarfKeys.Rows.Where(r => !(r.OnlyWhereFree && IsFixed(r)) && !(r.StandIn && !AltArrowsMayBeLost) &&
                                              Unreachable(r.Chord, Place.Head, Place.Platform) is null &&
                                              !(r.Quiet && Unreachable(r.Chord with { Alt = false }, Place.Head, Place.Platform) is not null)).ToList();
        var setAside = new List<KeyAside>();
        foreach (var row in KeySet.Rows)
        {
            if (Fixed(row.Chord, row.Context, Place.Head, Place.Platform) is { } refused)
            {
                setAside.Add(new KeyAside(row.Chord, row.Context, row.Command, refused));
            }
            else
            {
                lower.Add(row);
            }
        }

        // The maker's own: what they took away from the layer below (never a fixed key), and the keys they added, each
        // refused here or given to two commands set aside and said.
        var removed = lower.Where(r => !IsFixed(r) && Change(r.Command, r.Context) is { } c && c.Remove.Contains(r.Chord)).ToList();
        var mine = new List<KeyRow>();
        var aside = new List<KeyAside>();
        foreach (var change in _changes)
        {
            foreach (var key in change.Add)
            {
                if (Fixed(key, change.Context, Place.Head, Place.Platform) is { } refused)
                {
                    aside.Add(new KeyAside(key, change.Context, change.Command, refused));
                }
                else if (mine.FirstOrDefault(m => m.Chord == key && m.Context == change.Context && m.Command != change.Command) is { } first)
                {
                    aside.Add(new KeyAside(key, change.Context, change.Command, $"{key.Text} is given to {first.Command} too, in {Said(change.Context)}"));
                }
                else
                {
                    mine.Add(new KeyRow(key, change.Context, change.Command, KeySource.Mine));
                }
            }
        }

        // The maker's own keys win (D8): a key of the layer below the maker gave another command is that command's; one
        // the maker gave its own command again is theirs, shown once.
        var left = lower.Except(removed).ToList();
        var displaced = left.Where(r => !IsFixed(r) && mine.Any(m => m.Chord == r.Chord && m.Context == r.Context && m.Command != r.Command)).ToList();
        left = [.. left.Except(displaced).Where(r => !mine.Any(m => m.Chord == r.Chord && m.Context == r.Context && m.Command == r.Command))];

        // Only now does the set take a key of Swarf's own, and only by a key of its own still in force, so the maker taking
        // the set's key away gives Swarf's own back, and no key is ever left with no command (point 2 of the keys batch).
        var given = left.Where(r => r.Source == KeySource.SwarfsOwn && !IsFixed(r))
                        .SelectMany(r => left.Where(t => t.Source == KeySource.Set && t.Chord == r.Chord && t.Context == r.Context && t.Command != r.Command)
                                             .Select(t => new KeyGiven(r, t)).Take(1)).ToList();
        // The keyboard pointer's context is active with sketching, the view and everywhere at once (pick by keys), so a key
        // of Swarf's own there gives way to a set's key in any of those (Onshape's B, Parallel in a sketch), the set giving
        // the pointer's command a key of its own instead (W), never hiding what the maker's program has.
        given.AddRange(left.Where(r => r.Source == KeySource.SwarfsOwn && r.Context == KeyContext.Pointer && !IsFixed(r) && given.All(g => g.Lost != r))
                           .SelectMany(r => left.Where(t => t.Source == KeySource.Set && t.Chord == r.Chord && t.Command != r.Command &&
                                                            t.Context is KeyContext.Everywhere or KeyContext.View or KeyContext.Sketching)
                                                .Select(t => new KeyGiven(r, t)).Take(1)));
        IReadOnlyList<KeyRow> rows = [.. left.Except(given.Select(g => g.Lost)), .. mine];

        // What a key of the set's in a narrower context hides of a wider one's in force, said under the hidden command.
        var hidden = rows.Where(r => r.Source == KeySource.Set)
                         .SelectMany(s => rows.Where(w => w.Chord == s.Chord && w.Command != s.Command && w.Context != KeyContext.TextBox &&
                                                          Narrowness(w.Context) < Narrowness(s.Context))
                                              .Select(w => new KeyHidden(w, s))).ToList();
        _worked = new Work(lower, setAside, rows, aside, displaced, removed, given, hidden);
        return _worked;
    }

    // The maker's change to a command's keys in a context, if any.
    private KeyChange? Change(string command, KeyContext context) => _changes.FirstOrDefault(c => c.Command == command && c.Context == context);

    /// <summary>
    /// The row a press is, looked up in each context in turn, or null where no command has it. A one-character key is
    /// passed over unless the model has the focus and the Single-letter keys switch is on; one of D6's keys of a list
    /// given in the view or a sketch, unless the 3D view itself has the focus (the graph keeps them).
    /// </summary>
    public KeyRow? Find(KeyChord chord, KeyLookup lookup)
    {
        if (chord.SingleCharacter && (!SingleLetters || !lookup.ModelFocused))
        {
            return null;
        }

        foreach (var context in lookup.Contexts)
        {
            if (context is KeyContext.View or KeyContext.Sketching or KeyContext.Pointer && OnlyInTheView(chord) && !lookup.ViewFocused)
            {
                continue;
            }

            // With the 3D view itself focused, the view owns every arrow chord (the roll ruling's one rule, Keys 5): one it
            // has no row for never falls through to everywhere's, where the graph's node moves are, but says what the view
            // does with the arrows instead. A chord the head itself keeps (a browser's Cmd+Left, Back on a Mac) is left to it:
            // a maker expects the browser's own there, which is why it can't be given.
            if (context == KeyContext.Everywhere && lookup.ViewFocused && lookup.Contexts.Contains(KeyContext.View) &&
                chord.Key is Key.Up or Key.Down or Key.Left or Key.Right)
            {
                return HeadKeeps(chord) ? null : new KeyRow(chord, KeyContext.View, ArrowsSaid);
            }

            if (Rows.FirstOrDefault(r => r.Context == context && r.Chord == chord && (!r.WhereBackspaceDeletes || lookup.BackspaceDeletes)) is { } row)
            {
                return row;
            }
        }

        return null;
    }

    // Whether the head keeps a chord from the view where the desktop on this platform wouldn't: a browser's or VS Code's key
    // of either tier (Unreachable's, or Fixed's for the head). Asked of the view, where D6 leaves the arrows free, so what
    // differs from the desktop's is the head's alone; macOS's own (Ctrl+Up) is the same on both and stays the view's.
    private bool HeadKeeps(KeyChord chord) =>
        Place.Head != KeyHead.Desktop && Fixed(chord, KeyContext.View, Place.Head, Place.Platform) is { } kept &&
        kept != Fixed(chord, KeyContext.View, KeyHead.Desktop, Place.Platform);

    /// <summary>The command an arrow chord the view has no row for reaches, with the 3D view focused: it says what the view
    /// does with the arrows, and leaves the model alone.</summary>
    public const string ArrowsSaid = "view.alt-arrows";

    /// <summary>Whether a key is one of D6's keys of a list, a box and the graph (the arrows, Space, Enter, Home, End, Page
    /// Up and Down, Ctrl with a figure): fixed there, free in the view, and acting there only with the 3D view focused.</summary>
    public static bool OnlyInTheView(KeyChord chord) =>
        chord.Key is Key.Up or Key.Down or Key.Left or Key.Right or Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Enter ||
        chord is { Key: Key.Space, Ctrl: false, Alt: false } || chord is { Ctrl: true, Key: >= Key.D0 and <= Key.D9 };

    /// <summary>A command's keys in force (its toggle's, where it follows one), Swarf's own order kept.</summary>
    public IReadOnlyList<KeyRow> Of(string command)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        return [.. Rows.Where(r => r.Command == command)];
    }

    /// <summary>A command's keys as the palette, the menus and the keys page show them ("F8 or Ctrl+'"), or null for none.
    /// A key there only where Backspace deletes (a Mac's delete key) isn't shown: a Mac's keyboard calls it delete.</summary>
    public string? Shown(string command, KeyLabels? labels = null) => WithMouse(command, Join(Of(command).Where(r => !r.WhereBackspaceDeletes && !r.Quiet), labels));

    /// <summary>A command's keys that reach it where <paramref name="lookup"/> looks (in sketch mode, say, where a tool's own
    /// key comes first): what words about that place name, so they never name a key that does something else there.</summary>
    public string? ShownWhere(string command, KeyLookup lookup, KeyLabels? labels = null)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        var keys = Join(Of(command).Where(r => !r.WhereBackspaceDeletes && !r.Quiet && Find(r.Chord, lookup)?.Command == command), labels);
        return keys.Length > 0 ? keys : null;
    }

    /// <summary>The contexts a press is looked up in, most particular first: the keyboard pointer's while it is out and the
    /// 3D view itself has the focus; sketching while sketch mode is on; the view while the model has the focus; then
    /// everywhere. The one rule the window's handler (<see cref="MainView.Lookup"/>) and words about a mode both use.</summary>
    public static KeyLookup Where(bool sketching, bool modelFocused, bool backspaceDeletes = false, bool viewFocused = false, bool pointer = false)
    {
        List<KeyContext> contexts = [];
        if (pointer && viewFocused)
        {
            contexts.Add(KeyContext.Pointer);
        }

        if (sketching)
        {
            contexts.Add(KeyContext.Sketching);
        }

        if (modelFocused)
        {
            contexts.Add(KeyContext.View);
        }

        contexts.Add(KeyContext.Everywhere);
        return new KeyLookup(contexts, modelFocused, backspaceDeletes, viewFocused);
    }

    /// <summary>Where sketch mode's keys are looked up, with the model's focus, by the window's own rule.</summary>
    public static KeyLookup InSketchMode { get; } = Where(sketching: true, modelFocused: true);

    /// <summary>A command's keys as the set chosen gives them, before the maker's changes: what Put back puts back.</summary>
    public string? SetKeys(string command, KeyLabels? labels = null)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        return WithMouse(command, Join(SetRows.Where(r => r.Command == command && !r.WhereBackspaceDeletes && !r.Quiet), labels));
    }

    /// <summary>Another way in to a command than <paramref name="except"/> (D6: a key a head refuses is said with one): its
    /// other keys in force, else what the mouse does for it, else null, for the palette's title.</summary>
    public string? OtherWay(string command, KeyChord except, KeyLabels? labels = null)
    {
        var keys = Join(Of(command).Where(r => r.Chord != except && !r.WhereBackspaceDeletes && !r.Quiet), labels);
        return keys.Length > 0 ? keys : SwarfKeys.Mouse.GetValueOrDefault(command) ?? SwarfKeys.MouseWays.GetValueOrDefault(command);
    }

    /// <summary>A command's keys as Swarf gives them, before the maker's changes, as a US keyboard names them (the guide's).</summary>
    public static string? Own(string command, KeyLabels? labels = null)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        return WithMouse(command, Join(SwarfKeys.Rows.Where(r => r.Command == command && !r.WhereBackspaceDeletes && !r.Quiet), labels));
    }

    private static string? WithMouse(string command, string keys) =>
        SwarfKeys.Mouse.GetValueOrDefault(command) is { } mouse ? keys.Length > 0 ? $"{keys} or {mouse}" : mouse : keys.Length > 0 ? keys : null;

    /// <summary>The palette's items with the keys they have now and Swarf's own, by their command ids; an item with no id
    /// has no key.</summary>
    public IReadOnlyList<PaletteItem> Apply(IReadOnlyList<PaletteItem> items, KeyLabels? labels = null) =>
        [.. items.Select(i => i.CommandId is { } id ? i with { Shortcut = Shown(id, labels), Default = SetKeys(id, labels) } : i with { Shortcut = null, Default = null })];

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

    /// <summary>Where a key given to a command acts: its home; but a one-character key, or one of D6's keys of a list,
    /// given to a command of everywhere acts in the view only, so it goes there (D1, D6).</summary>
    public static KeyContext Where(string command, KeyChord chord) =>
        Home(command) is var home && home == KeyContext.Everywhere && (chord.SingleCharacter || OnlyInTheView(chord)) ? KeyContext.View : home;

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
                (KeyContext.Pointer, _) => $"While the keyboard pointer is out {key} is {mine}'s; otherwise it stays {theirs}'s ({Said(other.Context)}).",
                (_, KeyContext.Pointer) => $"While the keyboard pointer is out {key} stays {theirs}'s (its keys come first); otherwise it is {mine}'s.",
                (KeyContext.View, KeyContext.Sketching) => $"In sketch mode {key} stays {theirs}'s (sketching's keys come first); in the view outside sketch mode it is {mine}'s.",
                (KeyContext.Sketching, _) => $"In sketch mode {key} is {mine}'s; outside sketch mode it stays {theirs}'s ({Said(other.Context)}).",
                (KeyContext.View, KeyContext.Everywhere) when OnlyInTheView(chord) => $"With the view focused {key} is {mine}'s; in the graph and everywhere else it stays {theirs}'s.",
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
        KeyContext.Pointer => "the keyboard pointer",
        _ => "everywhere",
    };

    private KeyTable With(IReadOnlyList<KeyChange> changes) => new(changes, _unread, SingleLetters, Place, KeySet, Set, _kept);

    /// <summary>The table with another key set chosen (Keys as in…), the maker's changes kept over it (D8). Clashes are the
    /// keys page's to ask about first (<see cref="Clashes"/>).</summary>
    public KeyTable WithSet(KeySet set) => new(_changes, _unread, SingleLetters, Place, set, set.Name, _kept);

    // A row's identity, whatever its source: its key, where it acts and its command.
    private static (KeyChord, KeyContext, string) Id(KeyRow r) => (r.Chord, r.Context, r.Command);

    /// <summary>
    /// What choosing <paramref name="set"/> (Swarf's own included) would bring into force but for the maker's own keys
    /// (D8), to be asked about: each key of the new layer below that would act with no change of the maker's, which the
    /// maker's keys keep out (given to another command, or taken away) and didn't keep out of force before. Found the same way
    /// whichever set is left and whichever chosen.
    /// </summary>
    public IReadOnlyList<KeyClash> Clashes(KeySet set)
    {
        var next = WithSet(set);
        // Kept out before only counts where it would have acted then: a key of Swarf's own a set had taken was never
        // the maker's to keep out, so going back to Swarf's own asks about it.
        var actedBefore = SetRows.Select(Id).ToHashSet();
        var before = Displaced.Concat(Removed).Select(Id).Where(actedBefore.Contains).ToHashSet();
        var wouldAct = next.SetRows.Select(Id).ToHashSet();
        var clashes = new List<KeyClash>();
        foreach (var row in next.Displaced.Concat(next.Removed).DistinctBy(Id).Where(r => wouldAct.Contains(Id(r)) && !before.Contains(Id(r))))
        {
            var holder = next.Rows.FirstOrDefault(r => r.Source == KeySource.Mine && r.Chord == row.Chord && r.Context == row.Context && r.Command != row.Command)?.Command;
            var clash = new KeyClash(row, holder, next.Removed.Any(r => Id(r) == Id(row)));
            // One the maker answered Keep mine to before, choosing this set, isn't asked again (N2): the keys page marks
            // the key "kept over the set's" instead.
            if (!_kept.Any(k => k.Answers(set.Name, clash)))
            {
                clashes.Add(clash);
            }
        }

        return clashes;
    }

    /// <summary>The table with one clash answered the layer's way, and only that key moved (the rest of the maker's
    /// changes kept): taken from the maker's other command, and given back to its own where the maker took it away.</summary>
    public KeyTable UseTheSets(KeyClash clash)
    {
        var row = clash.Row;
        var table = clash.Holder is { } holder ? TakeAway(holder, row.Context, row.Chord) : this;
        return clash.Removed ? table.Ensure(row.Command, row.Context, row.Chord) : table;
    }

    // The keys of the layer below a command has in a context that can be changed (before any is given to another command).
    private IReadOnlyList<KeyChord> LowerKeys(string command, KeyContext context) =>
        [.. Worked().Lower.Where(r => r.Command == command && r.Context == context && !IsFixed(r)).Select(r => r.Chord).Distinct()];

    // The table with a command's change in a context made these keys added and taken away (none: no change kept).
    private KeyTable Put(string command, KeyContext context, IEnumerable<KeyChord> add, IEnumerable<KeyChord> remove)
    {
        var changes = _changes.Where(c => !(c.Command == command && c.Context == context)).ToList();
        changes.Add(new KeyChange(command, context, [.. add.Distinct()], [.. remove.Distinct()]));
        return With(changes);
    }

    // The table with a command's key in a context taken away: one the maker added is forgotten, one of the layer below is
    // written as taken away.
    private KeyTable TakeAway(string command, KeyContext context, KeyChord chord)
    {
        var change = Change(command, context);
        var add = change?.Add ?? [];
        var remove = change?.Remove ?? [];
        return add.Contains(chord) ? Put(command, context, add.Where(k => k != chord), remove)
            : LowerKeys(command, context).Contains(chord) ? Put(command, context, add, [.. remove, chord])
            : this;
    }

    // The table with a command's key in a context its own: no longer taken away, and added where the layer below hasn't it.
    private KeyTable Ensure(string command, KeyContext context, KeyChord chord)
    {
        var change = Change(command, context);
        var add = change?.Add ?? [];
        var remove = (change?.Remove ?? []).Where(k => k != chord).ToList();
        return Put(command, context, LowerKeys(command, context).Contains(chord) || add.Contains(chord) ? add : [.. add, chord], remove);
    }

    /// <summary>The table with <paramref name="command"/>'s keys in <paramref name="context"/> that can be changed made
    /// <paramref name="keys"/> (none: no key there but its fixed ones), kept as what's added to and taken from the keys
    /// it has with no change of the maker's, so nothing of the layer below is copied. A fixed key among them is its own already and isn't written; a key taken
    /// away that belongs to another set's layer is kept, for when that set is chosen again.</summary>
    public KeyTable With(string command, KeyContext context, IReadOnlyList<KeyChord> keys)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        var fixedOwn = Worked().Lower.Where(r => r.Command == command && r.Context == context && IsFixed(r)).Select(r => r.Chord).ToHashSet();
        var wanted = keys.Where(k => !fixedOwn.Contains(k)).Distinct().ToList();
        // Measured against the keys the command has with no change of the maker's, as the maker saw them: a key of Swarf's
        // own a set had taken isn't taken away again here, so going back to Swarf's own brings it back unasked.
        var shown = SetRows.Where(r => r.Command == command && r.Context == context && !IsFixed(r)).Select(r => r.Chord).Distinct().ToList();
        var elsewhere = (Change(command, context)?.Remove ?? []).Where(k => !shown.Contains(k));
        return Put(command, context, wanted.Where(k => !shown.Contains(k)), [.. shown.Where(k => !wanted.Contains(k)), .. elsewhere]);
    }

    /// <summary>
    /// The table with <paramref name="chord"/> given to <paramref name="command"/> in <paramref name="context"/>: added to
    /// its keys (<paramref name="add"/>), or in place of every key of it that can be changed; any other command holding it
    /// there losing it (the maker said to give it over). Its fixed keys stay, and its keys set aside here are kept.
    /// </summary>
    public KeyTable Give(string command, KeyContext context, KeyChord chord, bool add)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        var table = this;
        // Every other command with the key there loses it: the one it acts for now, and any of the layer below whose key it
        // would be again once that one lost it (Swarf's own under a set's), so the key is this command's alone.
        foreach (var holder in Rows.Concat(Worked().Lower).Where(r => r.Context == context && r.Chord == chord && r.Command != command && !IsFixed(r))
                                   .Select(r => r.Command).Distinct().ToList())
        {
            table = table.TakeAway(holder, context, chord);
        }

        if (add)
        {
            return table.Ensure(command, context, chord);
        }

        // In place of every key it has that can be changed, in every context, its keys set aside here kept as they are.
        foreach (var elsewhere in table.Worked().Lower.Concat(table.Rows).Where(r => r.Command == command && r.Context != context && !table.IsFixed(r))
                                       .Select(r => r.Context).Distinct().ToList())
        {
            table = table.With(command, elsewhere, [.. table.AsideOf(command, elsewhere)]);
        }

        return table.With(command, context, [.. table.AsideOf(command, context).Where(k => k != chord), chord]);
    }

    // A command's keys of the maker's set aside in a context: kept through a change of its keys, as they aren't in force
    // to be changed.
    private IEnumerable<KeyChord> AsideOf(string command, KeyContext context) =>
        Aside.Where(a => a.Command == command && a.Context == context).Select(a => a.Chord);

    /// <summary>The table with <paramref name="command"/>'s <paramref name="chord"/> in <paramref name="context"/> taken
    /// away; a fixed key stays its own.</summary>
    public KeyTable Without(string command, KeyContext context, KeyChord chord) => TakeAway(Follows.GetValueOrDefault(command) ?? command, context, chord);

    /// <summary>The table with <paramref name="command"/> given the set's keys back.</summary>
    public KeyTable Reset(string command)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        return new([.. _changes.Where(c => c.Command != command)], _unread, SingleLetters, Place, KeySet, Set,
                   [.. _kept.Where(k => k.Command != command && k.Holder != command)]);
    }

    /// <summary>The table without the maker's keys for a command it hasn't got.</summary>
    public KeyTable Forget(string command) => Reset(command);

    /// <summary>The table without one change kept that couldn't be read, or without every one.</summary>
    public KeyTable ForgetUnread(KeyUnread? one = null) => new(_changes, one is null ? [] : [.. _unread.Where(u => !ReferenceEquals(u, one))], SingleLetters, Place, KeySet, Set, _kept);

    /// <summary>The table with every change of the maker's taken away, and the clashes answered Keep mine forgotten with
    /// them (nothing of the maker's is left for them to be kept over), the switch kept (and what couldn't be read, which
    /// only Forget takes away).</summary>
    public KeyTable ResetAll() => new([], _unread, SingleLetters, Place, KeySet, Set, []);

    /// <summary>The table remembering that the maker answered Keep mine to <paramref name="clashes"/> when choosing
    /// <paramref name="set"/>, so they aren't asked again (Keys 5, N2).</summary>
    public KeyTable KeptOver(KeySet set, IEnumerable<KeyClash> clashes)
    {
        var kept = _kept.ToList();
        foreach (var clash in clashes.Where(c => !kept.Any(k => k.Answers(set.Name, c))))
        {
            kept.Add(new KeyKept(set.Name, clash.Row.Chord, clash.Row.Context, clash.Row.Command, clash.Holder, clash.Removed));
        }

        return new(_changes, _unread, SingleLetters, Place, KeySet, Set, kept);
    }

    /// <summary>
    /// The table remembering, for the set in use, every key of its layer the maker's own keys keep out now, as if answered
    /// Keep mine (N2): taken as the set is left, so coming back to it doesn't ask about what the maker kept out while using
    /// it (a key given on the keys page under Swarf's own, say, which asked then whether to take it).
    /// </summary>
    public KeyTable KeepingWhatIsKeptOut()
    {
        var acting = SetRows.Select(Id).ToHashSet();
        var removed = Removed.Select(Id).ToHashSet();
        var clashes = Displaced.Concat(Removed).DistinctBy(Id).Where(r => acting.Contains(Id(r)))
                               .Select(row => new KeyClash(row, Rows.FirstOrDefault(m => m.Source == KeySource.Mine && m.Chord == row.Chord && m.Context == row.Context &&
                                                                                        m.Command != row.Command)?.Command, removed.Contains(Id(row))))
                               .ToList();
        return clashes.Count == 0 ? this : KeptOver(KeySet, clashes);
    }

    /// <summary>The clashes answered Keep mine for the set in use that still hold: a key of the layer below the maker's
    /// own keys keep out now, as they did when answered. The keys page marks each.</summary>
    public IReadOnlyList<KeyKept> KeptNow
    {
        get
        {
            var keptOut = Displaced.Concat(Removed).Select(Id).ToHashSet();
            return [.. _kept.Where(k => k.Set == KeySet.Name && keptOut.Contains((k.Chord, k.Context, k.Command)))];
        }
    }

    /// <summary>
    /// Whether the maker's changes make <paramref name="command"/>'s keys in force here differ from the keys it has with
    /// no change of the maker's (Keys 5, N1): only then is there anything for Put back to put back here, and only such
    /// commands are counted by Reset to the set. Its toggle's, where it follows one.
    /// </summary>
    public bool Differs(string command)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        var now = Rows.Where(r => r.Command == command).Select(r => (r.Chord, r.Context)).ToHashSet();
        var below = SetRows.Where(r => r.Command == command).Select(r => (r.Chord, r.Context)).ToHashSet();
        return !now.SetEquals(below);
    }

    /// <summary>The distinct commands the maker's changes are kept for, by what Reset would do with them here (N1): those
    /// whose keys in force differ; those with a key of the maker's set aside here, kept for where it can act; and those
    /// whose changes do nothing here (a key taken from another set's layer, kept for when it is chosen again).</summary>
    public (IReadOnlyList<string> Differing, IReadOnlyList<string> AsideOnly, IReadOnlyList<string> Elsewhere) ChangedCommands()
    {
        var commands = _changes.Select(c => c.Command).Distinct(StringComparer.Ordinal).ToList();
        var differing = commands.Where(Differs).ToList();
        var aside = commands.Except(differing).Where(c => Aside.Any(a => a.Command == c)).ToList();
        return (differing, aside, [.. commands.Except(differing).Except(aside)]);
    }

    /// <summary>The table with the Single-letter keys switch on or off.</summary>
    public KeyTable WithSingleLetters(bool on) => new(_changes, _unread, on, Place, KeySet, Set, _kept);

    /// <summary>The maker's changes for commands this Swarf hasn't got (renamed, or gone): listed, never quietly lost.</summary>
    public IReadOnlyList<KeyChange> Orphans(Func<string, bool> known) => [.. _changes.Where(c => !known(c.Command))];

    /// <summary>Two commands given one key in one context among the keys in force, in words, or null (never, once the
    /// table is worked out: a second is set aside; kept for the tests' sake).</summary>
    public string? Clash() =>
        Rows.GroupBy(r => (r.Chord, r.Context, r.WhereBackspaceDeletes)).FirstOrDefault(g => g.Select(r => r.Command).Distinct().Count() > 1) is { } two
            ? $"{two.Key.Chord.Text} is given to {string.Join(" and ", two.Select(r => r.Command).Distinct())} in {Said(two.Key.Context)}"
            : null;

    // ----- Kept on this machine

    /// <summary>
    /// The maker's keys as kept in <paramref name="preferences"/>, for <paramref name="place"/>, with what couldn't be
    /// used said. A value that isn't Swarf's form at all (an older form included) is <c>Unread</c>, to be set aside
    /// untouched (<see cref="UnreadPreference"/>), and Swarf's own are used. A change that can't be read (a two-key entry,
    /// D4; a context or a key Swarf doesn't know; a one-character key given everywhere; a command's keys written twice)
    /// is kept as written and said; the rest apply. A key refused here, or given twice, is set aside (<see cref="Aside"/>).
    /// A set Swarf hasn't got, or a switch it can't read, is said and Swarf's own used for it.
    /// </summary>
    public static (KeyTable Table, IReadOnlyList<string> Problems, string? Unread) Read(IPreferences? preferences, KeyPlace place) =>
        Read(preferences, place, workedOut: true);

    // As above; without what the working out says (a key given over, a key set aside) where workedOut is false: for a read
    // of the keys again while Swarf runs, where that is the maker's own doing, which the keys page shows, said already.
    private static (KeyTable Table, IReadOnlyList<string> Problems, string? Unread) Read(IPreferences? preferences, KeyPlace place, bool workedOut)
    {
        var problems = new List<string>();
        var setName = preferences?.Get(SetPreference) is { Length: > 0 } kept ? kept : SwarfsOwn;
        var set = KeySets.Find(setName);
        if (set is null)
        {
            // Kept as written (written back so), so a later Swarf that has it uses it again; Swarf's own meanwhile.
            problems.Add($"The keys kept on this machine are as in a set Swarf hasn't got (“{setName}”), so Swarf's own are used under your own. Keys and navigation… in the palette chooses another.");
        }
        else
        {
            foreach (var problem in set.Problems)
            {
                problems.Add($"{problem}, so Swarf's own key is used there and the rest of the set as it is. Keys and navigation… in the palette chooses another set.");
            }
        }

        var inUse = set ?? KeySet.Swarf;

        var letters = preferences?.Get(SingleLettersPreference);
        if (letters is not null and not "on" and not "off")
        {
            problems.Add($"Whether single-letter keys act couldn't be read (“{letters}”), so they do, as Swarf's own. Keys and navigation… in the palette turns them off.");
        }

        var singleLetters = letters != "off";
        var answered = ReadKept(preferences?.Get(KeptPreference), problems);
        var text = preferences?.Get(Preference);
        if (string.IsNullOrWhiteSpace(text))
        {
            return (new KeyTable([], [], singleLetters, place, inUse, setName, answered), problems, null);
        }

        var (changes, unread, bad) = Parse(text);
        if (bad is not null)
        {
            problems.Add($"Your keys couldn't be read ({bad}), so Swarf's own are used. What was kept is set aside, untouched: Keys and navigation… in the palette can forget it.");
            return (new KeyTable([], [], singleLetters, place, inUse, setName, answered), problems, text);
        }

        foreach (var u in unread)
        {
            problems.Add($"One of your keys couldn't be read ({u.Why}): it's kept as it was, and your other keys are used.");
        }

        var table = new KeyTable(changes, unread, singleLetters, place, inUse, setName, answered);
        if (!workedOut)
        {
            return (table, problems, null);
        }

        foreach (var d in table.Displaced)
        {
            var taker = table.Rows.First(r => r.Chord == d.Chord && r.Context == d.Context);
            problems.Add($"{d.Chord.Text} was “{d.Command}”'s in {Said(d.Context)}; your own key gives it to “{taker.Command}”, as your own keys win.");
        }

        foreach (var a in table.Aside)
        {
            problems.Add($"{a.Chord.Text}, kept for “{a.Command}” in {Said(a.Context)}, isn't used here: {a.Why}. Your other keys are; Keys and navigation… lists it.");
        }

        return (table, problems, null);
    }

    /// <summary>
    /// The maker's keys as kept now, read afresh for a window to take up what another Swarf window changed (C15): only
    /// read, never written, so a value that can't be read stays where it is until a change of keys sets it aside. What
    /// the working out of the maker's own keys says isn't said again.
    /// </summary>
    public static (KeyTable Table, IReadOnlyList<string> Problems) ReadAgain(IPreferences preferences, KeyPlace place)
    {
        var (table, problems, _) = preferences.Edit(p => Read(new AsKept(p), place, workedOut: false));
        return (table, problems);
    }

    // The preferences as kept, without this run's changes that couldn't be saved: the keys never lean on those, as a
    // window's own unsaved keys are its own entries against what was saved (C15), merged into what is kept now as any
    // change is, entry by entry.
    private sealed class AsKept(IPreferences under) : IPreferences
    {
        public string? Get(string key) => under.Kept(key);

        public void Set(string key, string value) => under.Set(key, value);
    }

    /// <summary>Sets a value of <see cref="Preference"/> that couldn't be read at all aside, untouched, after anything set
    /// aside before, so the next write of the keys can't wipe it, and the keys page offers to forget it.</summary>
    public static void PutUnreadAside(IPreferences preferences, string unread)
    {
        var before = preferences.Get(UnreadPreference);
        if (before is null || !before.Contains(unread, StringComparison.Ordinal))
        {
            preferences.Set(UnreadPreference, string.IsNullOrEmpty(before) ? unread : before + "\n" + unread);
        }

        preferences.Set(Preference, "");
    }

    /// <summary>
    /// Keeps <paramref name="after"/>, this window's table, changed from <paramref name="before"/>, the table as this
    /// window last read or kept it (C15): not written whole over what is kept, which another Swarf window may have changed
    /// since, but merged into it, in one edit of the preferences as they are now. A command's keys in a context this
    /// window changed (or reset) are its own; the rest are as kept. The set and the single-letter switch are written only
    /// where this window changed them. The clashes answered Keep mine and the changes that couldn't be read are what is
    /// kept, with what this window added and without what it took away. Where another window changed what this one changed
    /// too, this one's, the later, wins, and it is returned to be said. The table returned is what is kept now.
    /// </summary>
    public static KeyKeeping Keep(IPreferences preferences, KeyTable before, KeyTable after, KeyTable? current = null) => preferences.Edit(p =>
    {
        var (now, problems, unread) = Read(new AsKept(p), after.Place, workedOut: false);
        if (unread is not null)
        {
            PutUnreadAside(p, unread);
        }

        var merging = Merge(before, after, now, current);
        merging.Table.Write(p);
        return merging with { Problems = problems, Kept = now };
    });

    /// <summary>
    /// The merge <see cref="Keep"/> makes, without writing it: <paramref name="after"/>, changed from
    /// <paramref name="before"/> (what was saved), merged into <paramref name="now"/>, what is kept now. Where
    /// <paramref name="current"/> is given, the window's table before this change (with changes not yet saved), another
    /// window's entry the same as it is no conflict: it is this window's own, saved meanwhile.
    /// </summary>
    public static KeyKeeping Merge(KeyTable before, KeyTable after, KeyTable now, KeyTable? current = null)
    {
        var b = Entries(before);
        var a = Entries(after);
        var n = Entries(now);
        var c = current is null ? null : Entries(current);
        var mine = a.Keys.Union(b.Keys).Where(k => !Same(a.GetValueOrDefault(k), b.GetValueOrDefault(k))).ToHashSet();

        // The latest act wins (C15). An entry changed in this act is the latest; one this window changed earlier and
        // couldn't save is older than another window's change to it since, which then wins.
        bool ThisAct((string, KeyContext) id) => c is null || !Same(c.GetValueOrDefault(id), a.GetValueOrDefault(id));
        bool Theirs((string, KeyContext) id) =>
            !Same(n.GetValueOrDefault(id), b.GetValueOrDefault(id)) && !Same(n.GetValueOrDefault(id), a.GetValueOrDefault(id)) &&
            (c is null || !Same(n.GetValueOrDefault(id), c.GetValueOrDefault(id)));
        var superseded = mine.Where(id => Theirs(id) && !ThisAct(id)).ToList();
        mine.ExceptWith(superseded);

        // In the order kept, so the file doesn't change for nothing; this window's new ones after.
        var changes = new List<KeyChange>();
        foreach (var change in now._changes)
        {
            var id = (change.Command, change.Context);
            if (!mine.Contains(id))
            {
                changes.Add(change);
            }
            else if (a.TryGetValue(id, out var own))
            {
                changes.Add(own);
            }
        }

        changes.AddRange(after._changes.Where(x => mine.Contains((x.Command, x.Context)) && !n.ContainsKey((x.Command, x.Context))));

        var setHere = after.Set != before.Set;
        var setThere = setHere && now.Set != before.Set && now.Set != after.Set;
        var setOurs = setHere && !(setThere && current is not null && current.Set == after.Set);
        var lettersHere = after.SingleLetters != before.SingleLetters;
        var lettersThere = lettersHere && now.SingleLetters != before.SingleLetters && now.SingleLetters != after.SingleLetters;
        var lettersOurs = lettersHere && !(lettersThere && current is not null && current.SingleLetters == after.SingleLetters);
        var merged = new KeyTable(changes, Merged(before._unread, after._unread, now._unread, u => u.Json),
                                  lettersOurs ? after.SingleLetters : now.SingleLetters, after.Place,
                                  setOurs ? after.KeySet : now.KeySet, setOurs ? after.Set : now.Set,
                                  Merged(before._kept, after._kept, now._kept, k => k));

        var conflicts = new List<KeyConflict>();
        foreach (var id in mine.Where(a.ContainsKey))
        {
            // A key given in this act is this window's, the latest: another window's command given it meanwhile in the
            // same context loses it, rather than the two being settled by their names, and that is said. One given
            // earlier here and not saved is older than another window's giving it since, which keeps it.
            var given = (ThisAct(id) ? c?.GetValueOrDefault(id) ?? b.GetValueOrDefault(id) : b.GetValueOrDefault(id))?.Add ?? [];
            var earlier = b.GetValueOrDefault(id)?.Add ?? [];
            foreach (var chord in a[id].Add.Where(k => !earlier.Contains(k)))
            {
                var newHere = !given.Contains(chord) && ThisAct(id);
                foreach (var holder in merged._changes.Where(x => x.Context == id.Context && x.Command != id.Command && x.Add.Contains(chord) && !mine.Contains((x.Command, x.Context)))
                                                      .Select(x => x.Command).Distinct().ToList())
                {
                    if (newHere)
                    {
                        merged = merged.TakeAway(holder, id.Context, chord);
                        conflicts.Add(new KeyConflict(holder, id.Context, now.KeysOf(holder, id.Context), merged.KeysOf(holder, id.Context), KeyConflictKind.Taken, chord, id.Command));
                    }
                    else if (!Same(n.GetValueOrDefault((holder, id.Context)), b.GetValueOrDefault((holder, id.Context))))
                    {
                        var was = merged.KeysOf(id.Command, id.Context);
                        merged = merged.TakeAway(id.Command, id.Context, chord);
                        conflicts.Add(new KeyConflict(id.Command, id.Context, was, merged.KeysOf(id.Command, id.Context), KeyConflictKind.Superseded, chord, holder));
                    }
                }
            }
        }

        foreach (var id in superseded)
        {
            conflicts.Add(new KeyConflict(id.Item1, id.Item2, after.KeysOf(id.Item1, id.Item2), merged.KeysOf(id.Item1, id.Item2), KeyConflictKind.Superseded));
        }

        foreach (var id in mine.Where(id => conflicts.All(x => (x.Command, x.Context) != id)))
        {
            var (command, context) = id;
            if (Theirs(id))
            {
                conflicts.Add(new KeyConflict(command, context, now.KeysOf(command, context), merged.KeysOf(command, context), KeyConflictKind.Replaced));
            }
            else if (!merged.KeysOf(command, context).ToHashSet().SetEquals(after.KeysOf(command, context)))
            {
                // Merged with another window's change to another command (a key given to two), what this window meant
                // isn't what acts.
                conflicts.Add(new KeyConflict(command, context, after.KeysOf(command, context), merged.KeysOf(command, context), KeyConflictKind.NotAsMeant));
            }
        }

        return new KeyKeeping(merged, conflicts, setThere && setOurs ? now.Set : null, lettersThere && lettersOurs, [],
                              SetSuperseded: setThere && !setOurs ? after.Set : null, LettersSuperseded: lettersThere && !lettersOurs);
    }

    /// <summary>Whether this table keeps the same as <paramref name="other"/>: the same changes, set, switch, clashes
    /// answered and changes that couldn't be read.</summary>
    public bool Keeps(KeyTable other) =>
        Set == other.Set && SingleLetters == other.SingleLetters && Differing(other).Count == 0 && SameAside(other);

    /// <summary>Whether this table keeps the same clashes answered and changes that couldn't be read as
    /// <paramref name="other"/>.</summary>
    public bool SameAside(KeyTable other) =>
        _unread.Select(u => u.Json).ToHashSet().SetEquals(other._unread.Select(u => u.Json)) && _kept.ToHashSet().SetEquals(other._kept);

    /// <summary>The commands whose changes differ between this table and <paramref name="other"/>.</summary>
    public IReadOnlyList<string> Differing(KeyTable other)
    {
        var mine = Entries(this);
        var theirs = Entries(other);
        return [.. mine.Keys.Union(theirs.Keys).Where(k => !Same(mine.GetValueOrDefault(k), theirs.GetValueOrDefault(k))).Select(k => k.Command).Distinct()];
    }

    // A command's keys in force in a context.
    private IReadOnlyList<KeyChord> KeysOf(string command, KeyContext context) =>
        [.. Rows.Where(r => r.Command == command && r.Context == context).Select(r => r.Chord).Distinct()];

    private static Dictionary<(string Command, KeyContext Context), KeyChange> Entries(KeyTable table) =>
        table._changes.GroupBy(c => (c.Command, c.Context)).ToDictionary(g => g.Key, g => g.First());

    // Two changes of one command's keys in a context the same, by the keys they add and take away (none: no change).
    private static bool Same(KeyChange? one, KeyChange? other) =>
        (one?.Add ?? []).ToHashSet().SetEquals(other?.Add ?? []) && (one?.Remove ?? []).ToHashSet().SetEquals(other?.Remove ?? []);

    // What is kept now, without what this window took away and with what it added, each known by its id.
    private static List<T> Merged<T, TId>(IReadOnlyList<T> before, IReadOnlyList<T> after, IReadOnlyList<T> now, Func<T, TId> id)
    {
        var was = before.Select(id).ToHashSet();
        var have = after.Select(id).ToHashSet();
        var merged = now.Where(x => !was.Contains(id(x)) || have.Contains(id(x))).ToList();
        var there = now.Select(id).ToHashSet();
        merged.AddRange(after.Where(x => !was.Contains(id(x)) && !there.Contains(id(x))));
        return merged;
    }

    // The clashes answered Keep mine, as kept: a memory of answers only, so one that can't be read is said and forgotten
    // (the clash is asked again), never guessed.
    private static IReadOnlyList<KeyKept> ReadKept(string? text, List<string> problems)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var kept = new List<KeyKept>();
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) || !format.TryGetInt32(out var number) || number != 1 ||
                !root.TryGetProperty("kept", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException("not the form Swarf keeps them in");
            }

            foreach (var entry in list.EnumerateArray())
            {
                string? Text(string name) => entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                var holder = entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("holder", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() : null;
                var removed = entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("removed", out var r) && r.ValueKind == JsonValueKind.True;
                if (Text("set") is not { Length: > 0 } set || Text("command") is not { Length: > 0 } command || ContextOf(Text("context")) is not { } context ||
                    KeyChord.Parse(Text("key")) is not { } chord)
                {
                    throw new FormatException("an answer isn't a set, a key, a context and a command");
                }

                kept.Add(new KeyKept(set, chord, context, command, holder, removed));
            }
        }
        catch (Exception e) when (e is JsonException or FormatException)
        {
            problems.Add($"Which of a set's keys you chose to keep yours over couldn't be read ({(e is FormatException ? e.Message : "not the form Swarf keeps them in")}), " +
                         "so choosing a set asks about them again.");
            return [];
        }

        return kept;
    }

    private static (List<KeyChange> Changes, List<KeyUnread> Unread, string? Bad) Parse(string text)
    {
        var changes = new List<KeyChange>();
        var unread = new List<KeyUnread>();
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            // The tab-separated lines builds before December 2026 kept, which no release wrote (0.1 kept no keys).
            return (changes, unread, text.Contains('\t', StringComparison.Ordinal) ? "they're in the older form Swarf kept before December 2026" : "they aren't in the form Swarf keeps them in");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.Number ||
                !root.TryGetProperty("changes", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                return (changes, unread, "they aren't in the form Swarf keeps them in");
            }

            // Form 1, each command's whole list over Swarf's own, is read as what it adds to and takes from them.
            if (!format.TryGetInt32(out var number) || number is not (1 or Format))
            {
                return (changes, unread, $"they're in form {format.GetRawText()}, which this Swarf can't read");
            }

            foreach (var entry in list.EnumerateArray())
            {
                if (Entry(entry) is { } why)
                {
                    unread.Add(new KeyUnread(entry.GetRawText(), why));
                }
            }
        }

        return (changes, unread, null);

        // One change read into the list, or why it can't be: keys added and taken away, or (form 1) a command's whole list.
        string? Entry(JsonElement entry)
        {
            if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("command", out var command) || command.ValueKind != JsonValueKind.String ||
                command.GetString() is not { Length: > 0 } id || !entry.TryGetProperty("context", out var where) || where.ValueKind != JsonValueKind.String)
            {
                return "not a command, a context and its keys";
            }

            if (ContextOf(where.GetString()) is not { } context)
            {
                return $"“{where.GetString()}” isn't a place keys act in";
            }

            var whole = entry.TryGetProperty("keys", out var keys);
            var added = entry.TryGetProperty("add", out var add);
            var taken = entry.TryGetProperty("remove", out var remove);
            if (whole == (added || taken) || whole && keys.ValueKind != JsonValueKind.Array || added && add.ValueKind != JsonValueKind.Array ||
                taken && remove.ValueKind != JsonValueKind.Array)
            {
                return "not a command, a context and its keys";
            }

            if (changes.Any(c => c.Command == id && c.Context == context))
            {
                return $"{id}'s keys in {Said(context)} are written twice";
            }

            if (whole)
            {
                if (Chords(keys, context, id, out var list) is { } why)
                {
                    return why;
                }

                var own = SwarfKeys.Rows.Where(r => r.Command == id && r.Context == context).Select(r => r.Chord).Distinct().ToList();
                changes.Add(new KeyChange(id, context, [.. list.Where(k => !own.Contains(k))], [.. own.Where(k => !list.Contains(k))]));
                return null;
            }

            List<KeyChord> plus = [], minus = [];
            if (added && Chords(add, context, id, out plus) is { } bad)
            {
                return bad;
            }

            if (taken && Chords(remove, context, id, out minus) is { } worse)
            {
                return worse;
            }

            changes.Add(new KeyChange(id, context, plus, minus));
            return null;
        }

        // A list of keys, each a list of chords pressed one after another, so a two-key entry can be added later without a
        // change of format (D4); none is read yet.
        static string? Chords(JsonElement keys, KeyContext context, string id, out List<KeyChord> chords)
        {
            chords = [];
            foreach (var key in keys.EnumerateArray())
            {
                if (key.ValueKind != JsonValueKind.Array || key.GetArrayLength() == 0 || key.EnumerateArray().Any(c => c.ValueKind != JsonValueKind.String))
                {
                    return $"a key of {id}'s isn't a list of keys";
                }

                if (key.GetArrayLength() > 1)
                {
                    return $"{id} is given {string.Join(", ", key.EnumerateArray().Select(c => c.GetString()))}, a key after a key, which Swarf doesn't have yet";
                }

                var written = key[0].GetString();
                if (KeyChord.Parse(written) is not { } chord)
                {
                    return $"“{written}” isn't a key Swarf knows";
                }

                if (chord.SingleCharacter && context is not (KeyContext.View or KeyContext.Sketching or KeyContext.Pointer))
                {
                    return $"{chord.Text} is one character, which acts only in the view or a sketch, and it's given {Said(context)}";
                }

                chords.Add(chord);
            }

            return null;
        }
    }

    /// <summary>Keeps the maker's changes, those kept that couldn't be read (untouched), the set and the switch in
    /// <paramref name="preferences"/>, in the order of their commands, so the file doesn't change for nothing.</summary>
    public void Write(IPreferences preferences)
    {
        preferences.Set(SetPreference, Set);
        preferences.Set(SingleLettersPreference, SingleLetters ? "on" : "off");
        WriteKept(preferences);
        if (_changes.Count == 0 && _unread.Count == 0)
        {
            preferences.Set(Preference, "");
            return;
        }

        using var stream = new MemoryStream();
        // Written as a maker would read it: "Shift+J", not "Shift+J" (it is never put in a web page).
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
                Keys(json, "add", change.Add);
                Keys(json, "remove", change.Remove);
                json.WriteEndObject();
            }

            foreach (var kept in _unread)
            {
                json.WriteRawValue(kept.Json);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        preferences.Set(Preference, Encoding.UTF8.GetString(stream.ToArray()));

        // A list of keys, each a list of one chord (room for a key after a key, D4); left out when there are none.
        static void Keys(Utf8JsonWriter json, string name, IReadOnlyList<KeyChord> keys)
        {
            if (keys.Count == 0)
            {
                return;
            }

            json.WriteStartArray(name);
            foreach (var key in keys)
            {
                json.WriteStartArray();
                json.WriteStringValue(key.Text);
                json.WriteEndArray();
            }

            json.WriteEndArray();
        }
    }

    // The clashes answered Keep mine (N2), in the order answered.
    private void WriteKept(IPreferences preferences)
    {
        if (_kept.Count == 0)
        {
            preferences.Set(KeptPreference, "");
            return;
        }

        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteNumber("format", 1);
            json.WriteStartArray("kept");
            foreach (var k in _kept)
            {
                json.WriteStartObject();
                json.WriteString("set", k.Set);
                json.WriteString("key", k.Chord.Text);
                json.WriteString("context", Name(k.Context));
                json.WriteString("command", k.Command);
                if (k.Holder is { } holder)
                {
                    json.WriteString("holder", holder);
                }

                if (k.Removed)
                {
                    json.WriteBoolean("removed", true);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        preferences.Set(KeptPreference, Encoding.UTF8.GetString(stream.ToArray()));
    }

    /// <summary>A context as the preferences write it.</summary>
    public static string Name(KeyContext context) => context switch
    {
        KeyContext.View => "view",
        KeyContext.Sketching => "sketching",
        KeyContext.TextBox => "text-box",
        KeyContext.Pointer => "pointer",
        _ => "everywhere",
    };

    /// <summary>A context as the preferences and the sets' files write it, or null for one Swarf doesn't know.</summary>
    public static KeyContext? ContextOf(string? name) => name switch
    {
        "everywhere" => KeyContext.Everywhere,
        "view" => KeyContext.View,
        "sketching" => KeyContext.Sketching,
        "text-box" => KeyContext.TextBox,
        "pointer" => KeyContext.Pointer,
        _ => null,
    };

    // ----- What can't be given

    /// <summary>
    /// Why <paramref name="chord"/> never reaches a page on this head, or null: the keys a browser keeps from every page,
    /// which no page can stop (the first tier, Keys 5). Chromium reserves its new tab, new window, new incognito window,
    /// close tab, close window, restore tab, next and previous tab, and quit (<c>BrowserCommandController::
    /// IsReservedCommandOrKey</c>); Firefox marks the same family <c>reserved</c>. Such a key is refused, and Swarf's own
    /// key of it isn't a key on that head at all (Ctrl+N's New is the palette's there), as it would never act. Safari's are
    /// unknown.
    /// </summary>
    /// <summary>Swarf's own keys of <paramref name="command"/> this head never lets reach the page, each with why: the keys
    /// page says them where the command has no key here (New in a browser).</summary>
    public IReadOnlyList<KeyAside> NeverHere(string command)
    {
        command = Follows.GetValueOrDefault(command) ?? command;
        return [.. SwarfKeys.Rows.Where(r => r.Command == command && !r.Quiet && Unreachable(r.Chord, Place.Head, Place.Platform) is not null)
                                 .Select(r => new KeyAside(r.Chord, r.Context, r.Command, Unreachable(r.Chord, Place.Head, Place.Platform)!))];
    }

    public static string? Unreachable(KeyChord chord, KeyHead head, KeyPlatform platform)
    {
        if (head is not (KeyHead.Browser or KeyHead.VsCodeViewer))
        {
            return null;
        }

        var mac = platform == KeyPlatform.Mac;
        var text = mac ? chord.Text.Replace("Ctrl+", "Cmd+", StringComparison.Ordinal).Replace("Alt+", "Option+", StringComparison.Ordinal) : chord.Text;
        var reserved = chord is { Ctrl: true, Alt: false, Key: Key.T or Key.N or Key.W or Key.Q or Key.PageUp or Key.PageDown or Key.F4 } ||
                       chord is { Ctrl: true, Alt: false, Shift: true, Key: Key.P } ||
                       mac && chord is { Ctrl: true, Alt: false, Shift: true, Key: Key.OemOpenBrackets or Key.OemCloseBrackets } ||
                       mac && chord is { Ctrl: true, Alt: true, Shift: false, Key: Key.Left or Key.Right };
        return reserved ? $"{text} is the browser's, which it never lets a page have (a new, closed or reopened tab or window, the next tab, quitting)" : null;
    }

    /// <summary>
    /// Why <paramref name="chord"/> can't be given to a command in <paramref name="context"/> on this head and platform
    /// (D6, and point 7 of the keys batch), or null where it can. Some keys are fixed everywhere (Esc steps back, Tab moves
    /// the focus, Delete deletes, a text box's editing keys, the window's own, the platform's and the browsers'); some only
    /// outside the view, where a list, a box or the graph has a use for them (the arrows, Space, Home, End, Page Up and
    /// Down, Enter); and some by head and platform (Ctrl+1 to 8 are the browsers', Ctrl+arrows macOS's).
    /// </summary>
    public static string? Fixed(KeyChord chord, KeyContext context, KeyHead head, KeyPlatform platform)
    {
        var view = context is KeyContext.View or KeyContext.Sketching or KeyContext.Pointer;
        var mac = platform == KeyPlatform.Mac;
        var browser = head is KeyHead.Browser or KeyHead.VsCodeViewer;
        var text = mac ? chord.Text.Replace("Ctrl+", "Cmd+", StringComparison.Ordinal).Replace("Alt+", "Option+", StringComparison.Ordinal) : chord.Text;
        // A key the head never lets reach the page first: its reason is the true one there (Ctrl+N in a browser is the
        // browser's new window, not the window's New).
        if (Unreachable(chord, head, platform) is { } never)
        {
            return never;
        }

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
            // With Shift or Alt held as well: the window has always taken those too (its key switch's wildcards), so they are
            // its own as much as the plain chord is.
            { Ctrl: true, Key: Key.K or Key.N or Key.O or Key.S } => $"{text} is the window's own (the palette, new, open, save, save as)",
            { Ctrl: true, Key: Key.Z or Key.Y } => $"{text} is every text box's (undo, redo), and the window's",
            { Ctrl: true, Alt: false, Key: Key.C or Key.X or Key.V or Key.A } => $"{text} is every text box's (copy, cut, paste, select all), and the node's",
            { Ctrl: true, Alt: false, Shift: false, Key: Key.Q or Key.W or Key.P } => $"{text} is the system's or the browser's (quit, close, print)",
            { Ctrl: false, Alt: false, Shift: false, Key: Key.OemPlus or Key.OemMinus } => "+ and − step a polygon's sides and a pattern's count in sketch mode, and − starts a point's X there",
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

        // macOS's screenshots (Cmd+Shift+3, 4 and 5) and its moving between a program's windows (Cmd+`, with Shift the
        // other way); Cmd+Tab and Cmd+Option+Esc are Tab's and Esc's, fixed already.
        if (mac && chord is { Ctrl: true, Alt: false, Shift: true, Key: Key.D3 or Key.D4 or Key.D5 })
        {
            return $"{text} is macOS's (a screenshot)";
        }

        if (mac && chord is { Ctrl: true, Alt: false, Key: Key.OemTilde })
        {
            return $"{text} is macOS's (moving between a program's windows)";
        }

        if (platform == KeyPlatform.Linux && head == KeyHead.Desktop && chord is { Alt: true, Ctrl: false, Key: >= Key.F1 and <= Key.F8 })
        {
            return $"{text} is the desktop's on Linux (GNOME's window keys)";
        }

        // A browser's, and VS Code's, which take a key before the page sees it.
        if (browser && chord is { Ctrl: true, Alt: false, Shift: false, Key: Key.L or Key.R or Key.H or Key.J or Key.D })
        {
            return $"{text} is the browser's (the address, reload, history, downloads, a bookmark)";
        }

        // Keys a browser acts on that a page may stop (the second tier, Keys 5): Swarf takes them, as Avalonia stops every key
        // it's given, but a maker expects the browser's own there, so none is given to a command. Not tried in a real
        // browser; Safari's own are unknown.
        if (browser && (chord is { Ctrl: true, Alt: false, Shift: false, Key: Key.F or Key.G or Key.U or Key.E or Key.OemPlus or Key.OemMinus } ||
                        chord is { Ctrl: true, Alt: false, Shift: true, Key: Key.G or Key.I or Key.J or Key.C or Key.B or Key.O or Key.Delete } ||
                        chord.Key is Key.F3 or Key.F7 ||
                        chord is { Alt: true, Ctrl: false, Shift: false, Key: Key.D or Key.Home }))
        {
            return $"{text} is the browser's (find, zoom, the page's source, the developer tools, bookmarks, the address, home)";
        }

        if (browser && mac && chord is { Ctrl: true, Alt: false, Shift: false, Key: Key.Left or Key.Right or Key.OemOpenBrackets or Key.OemCloseBrackets })
        {
            return $"{text} is the browser's on a Mac (back and forward)";
        }

        if (browser && chord.Key is Key.F5 or Key.F6)
        {
            return $"{text} is the browser's (F5 reloads the page, F6 moves to the address bar)";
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

        // The keyboard pointer's own: the arrows move it and Enter clicks at it, with any keys held, fixed as D6 fixes them in a
        // list (pick by keys, C15).
        if (context == KeyContext.Pointer && chord.Key is Key.Up or Key.Down or Key.Left or Key.Right or Key.Enter)
        {
            return "The arrows move the keyboard pointer and Enter clicks at it: they can't be given to a command there";
        }

        if (chord.Key is Key.Home or Key.End or Key.PageUp or Key.PageDown && !view)
        {
            return "Home, End, Page Up and Page Down move in boxes and lists: outside the view they can't be given to a command";
        }

        if (chord.Key == Key.Enter && !view)
        {
            return "Enter keeps what's typed, presses, or names the node: outside the view it can't be given to a command";
        }

        // A text box keeps every key it types or edits with: Alt, and Ctrl with Alt, with a letter, a figure or punctuation
        // type characters too (AltGr on a PC, Option on a Mac).
        if (context == KeyContext.TextBox && (chord is { Ctrl: false, Alt: false } || chord.Key is Key.Home or Key.End ||
                                               chord.Alt && (chord.Key is >= Key.A and <= Key.Z || KeyChord.IsFigureOrPunctuation(chord.Key))))
        {
            return $"A text box types or edits with {text}";
        }

        return null;
    }
}
