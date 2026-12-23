using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    // ----- The keys and the way the view moves (C15's keys and navigation): the machine's preferences, never the document's

    private KeyTable _keys = KeyTable.Defaults;

    // The keys and the way of moving the view as this window last read or kept them: what it changes since is its own,
    // merged into what is kept now, where another Swarf window may have changed the rest (C15).
    private KeyTable _keysBase = KeyTable.Defaults;
    private NavigationSettings _navigationBase = NavigationSettings.Default;

    // What has been said of the keys kept that can't be used, so a read again doesn't say it twice.
    private readonly HashSet<string> _keyProblemsSaid = new(StringComparer.Ordinal);
    private readonly KeyLabels _labels = new();

    // The keys as the maker reads them, for every word and tooltip that names one (KeyNames): the toolbar's, the view's,
    // the inspector's, the graph's.
    private readonly KeyNames _names;

    // The toolbar's buttons and the command each names the keys of.
    private readonly (Avalonia.Controls.Button Button, string Tip, string Command)[] _toolbarKeys;

    // The banner's words that name a key, and the words they were filled from: named again while they show.
    private readonly List<(TextBlock Text, Words Words)> _bannerWords = [];

    // The toolbar's buttons name their commands' keys as they are now, and the banner's words name theirs.
    private void ShowWindowKeys()
    {
        _bannerWords.RemoveAll(b => TopLevel.GetTopLevel(b.Text) is null);
        foreach (var (text, words) in _bannerWords)
        {
            text.Text = _names.Fill(words);
        }

        foreach (var (button, tip, command) in _toolbarKeys)
        {
            var keys = _names.Of(command);
            button.Tip(tip, keys);
            if (keys is null)
            {
                button.ClearValue(Avalonia.Automation.AutomationProperties.AcceleratorKeyProperty);
            }
        }

        // Tip clears the help; undo's and redo's say when there's nothing to do.
        Avalonia.Automation.AutomationProperties.SetHelpText(_undo, Store.State.CanUndo ? null : "Nothing to undo");
        Avalonia.Automation.AutomationProperties.SetHelpText(_redo, Store.State.CanRedo ? null : "Nothing to redo");
    }
    private Border? _keysBorder;
    private KeysPage? _keysPage;

    /// <summary>The key table in use: Swarf's own keys with the maker's changes over them.</summary>
    internal KeyTable Keys => _keys;

    /// <summary>The keys and navigation page, while it's open (for tests).</summary>
    internal KeysPage? KeysPage => _keysBorder is { IsVisible: true } ? _keysPage : null;

    /// <summary>The labels the maker's keyboard gives its figures and punctuation keys, as learnt from presses.</summary>
    internal KeyLabels KeyLabels => _labels;

    /// <summary>The head Swarf runs in, for the keys it can't be given (D6): the browser's where the app runs in one.</summary>
    internal KeyHead Head { get; init; } = OperatingSystem.IsBrowser() ? KeyHead.Browser : KeyHead.Desktop;

    /// <summary>The platform, for the keys it keeps for itself (D6). In a browser, a Mac's where its command key is Cmd, and
    /// otherwise a PC's, whose refusals are the browser's own.</summary>
    internal KeyPlatform Platform { get; init; } = Ui.CommandIsCmd ? KeyPlatform.Mac : OperatingSystem.IsLinux() ? KeyPlatform.Linux : KeyPlatform.Windows;

    private const string NavigationKey = "view.navigation", ZoomReversedKey = "view.zoom-reversed", ZoomToPointerKey = "view.zoom-to-pointer",
                         TrackpadKey = "view.trackpad", LeftOrbitsKey = "view.left-orbits", OldScrollPansKey = "view.scroll-pans";

    /// <summary>The maker's keys and way of moving the view, from the preferences: what can't be read is said, and Swarf's
    /// own used in its place (wrong must be loud). A key kept for a command Swarf hasn't got is said too, and listed in the
    /// keys page.</summary>
    private void RestoreKeys()
    {
        var (table, problems, unread) = KeyTable.Read(Preferences, new KeyPlace(Head, Platform));
        _keys = _keysBase = table;
        if (unread is not null && Preferences is { } kept)
        {
            // Never lost: what couldn't be read is moved aside untouched (after anything set aside before), so the next
            // write of the keys can't wipe it, and the keys page offers to forget it.
            kept.Edit(p => KeyTable.PutUnreadAside(p, unread));
        }

        SayKeyProblems(problems);

        if (_keys.Orphans(Known) is { Count: > 0 } orphans)
        {
            var names = orphans.Select(o => o.Command).Distinct().ToList();
            ShowMessage($"{(names.Count == 1 ? "A key you set is" : "Keys you set are")} kept for {(names.Count == 1 ? "a command" : "commands")} Swarf hasn't got " +
                        $"({string.Join(", ", names.Select(o => $"“{o}”"))}), so {(names.Count == 1 ? "it does" : "they do")} nothing: " +
                        "Keys and navigation… in the palette lists them.", error: false, warning: true);
        }

        ShowToolKeys();
        var preset = Preferences?.Get(NavigationKey);
        var found = Navigation.Find(preset);
        if (preset is not null && found is null)
        {
            // Said once: what was kept is replaced by Swarf's own, and that is said too, so the next start says nothing.
            ShowMessage($"The way of moving the view kept on this machine (“{preset}”) isn't one Swarf has, so Swarf's own is used and kept from now on: " +
                        "right drag orbits, middle drag pans, left drag draws a box. Keys and navigation… in the palette chooses another.", error: false, warning: true);
            // Only where it is still what was read: another Swarf window may have chosen one meanwhile.
            Preferences?.Edit(p =>
            {
                if (p.Get(NavigationKey) == preset)
                {
                    p.Set(NavigationKey, Navigation.Swarf.Key);
                }
            });
        }

        if (Preferences?.Get(OldScrollPansKey) == "yes")
        {
            // A choice of builds before Keys 3, which no release kept: said once, as it is gone, and not guessed into the
            // trackpad setting, whose two fingers orbit where it panned.
            ShowMessage("Scrolling that pans the view is gone: a trackpad is now a setting of its own (two fingers orbit, with Shift they pan, a pinch zooms). " +
                        "Keys and navigation… in the palette turns it on.", error: false, warning: true);
            Preferences.Set(OldScrollPansKey, "");
        }

        Model.Session.Navigation = _navigationBase = Preferences is { } preferences ? ReadNavigation(preferences) : NavigationSettings.Default;
    }

    // The way of moving the view as kept, a preset Swarf hasn't got read as Swarf's own (said as Swarf starts).
    private static NavigationSettings ReadNavigation(IPreferences preferences) =>
        new(Navigation.Find(preferences.Get(NavigationKey)) ?? Navigation.Swarf, preferences.Get(ZoomReversedKey) == "yes",
            preferences.Get(ZoomToPointerKey) != "no", preferences.Get(TrackpadKey) == "yes", preferences.Get(LeftOrbitsKey) == "yes");

    // What is said of the keys kept that can't be used, once: a read again finds the same until it is put right.
    private void SayKeyProblems(IEnumerable<string> problems)
    {
        foreach (var problem in problems.Where(_keyProblemsSaid.Add))
        {
            ShowMessage(problem, error: false, warning: true);
        }
    }

    /// <summary>
    /// Takes up the keys and the way of moving the view as kept now, where another Swarf window changed them since this
    /// one read or kept them (C15): as the window is activated, and as the keys page opens. Only read, never written.
    /// </summary>
    internal void TakeUpKeys()
    {
        if (Preferences is not { } preferences)
        {
            return;
        }

        var (keys, navigation) = KeysEdit(p => (KeysNow(p), ReadNavigation(p)));
        Arrived(keys);
        Arrive(_keys, keys.Table, Saved(keys), _navigationBase, navigation, [.. keys.Conflicts.Select(c => c.Command)], refresh: false);
        SaySaved();
    }

    /// <summary>
    /// The keys as kept now, in an edit of the preferences, with this window's changes that couldn't be saved (its own
    /// entries against what was last saved) merged in and written, as any change of keys is (C15): so every edit that
    /// can be saved saves them too. Only read where there are none.
    /// </summary>
    private KeyKeeping KeysNow(IPreferences p)
    {
        if (_keys.Keeps(_keysBase))
        {
            var (now, problems) = KeyTable.ReadAgain(p, new KeyPlace(Head, Platform));
            return new KeyKeeping(now, [], null, false, problems, Kept: now);
        }

        return KeyTable.Keep(p, _keysBase, _keys, _keys);
    }

    // What was saved, after an edit that kept keys: what it wrote, or, where nothing could be written, what was kept.
    private KeyTable Saved(KeyKeeping keys) => Preferences?.Pending == true ? keys.Kept ?? keys.Table : keys.Table;

    // What an edit that kept the keys found, said: problems, conflicts and the preferences another window replaced.
    private void Arrived(KeyKeeping keys)
    {
        SayKeyProblems(keys.Problems);
        SayKept(keys);
        if (Preferences is { } preferences)
        {
            SaySuperseded(preferences);
        }
    }

    // An edit of the preferences by the keys' own paths (a change of keys, taking up, steering), which merge the keys
    // themselves: the window's preferences then leave the keys to them, and say whether all is saved once they have.
    private T KeysEdit<T>(Func<IPreferences, T> edit)
    {
        _keysOwnEdit = true;
        try
        {
            return Preferences!.Edit(edit);
        }
        finally
        {
            _keysOwnEdit = false;
        }
    }

    private bool _keysOwnEdit;
    private KeyKeeping? _joined;

    /// <summary>In every other edit of the window's preferences (the theme, recent files, anything): this window's keys
    /// that couldn't be saved are merged in and written with it (<see cref="WindowPreferences"/>).</summary>
    internal void JoinKeys(IPreferences p)
    {
        if (!_keysOwnEdit && !_keys.Keeps(_keysBase))
        {
            _joined = KeyTable.Keep(p, _keysBase, _keys, _keys);
        }
    }

    /// <summary>After every edit of the window's preferences: what keeping the keys with it found said and used, and
    /// whether all is saved said.</summary>
    internal void Edited()
    {
        if (_keysOwnEdit)
        {
            return; // the keys' own path says, once it has used what it found
        }

        if (_joined is { } joined)
        {
            _joined = null;
            Arrived(joined);
            Arrive(_keys, joined.Table, Saved(joined), Model.Session.Navigation, Model.Session.Navigation, [.. joined.Conflicts.Select(c => c.Command)], refresh: false);
        }

        SaySaved();
    }

    // What the maker was told when their changes couldn't be saved, until they are.
    private string? _toldUnsaved;

    // The one place that says whether the preferences are saved: nothing waiting in the store, and the keys as saved.
    private void SaySaved()
    {
        if (Preferences is not { } preferences)
        {
            return;
        }

        var unsaved = preferences.Pending || !_keys.Keeps(_keysBase);
        if (unsaved && _toldUnsaved is null)
        {
            _toldUnsaved = $"{preferences.Unsaved ?? "Swarf's preferences couldn't be saved"}, so changes to them last until Swarf closes, unless a later " +
                           "change can save them.";
            ShowMessage(_toldUnsaved, error: false, warning: true, waits: true);
        }
        else if (!unsaved && _toldUnsaved is { } told)
        {
            // In its place: no longer true, it isn't left up.
            _toldUnsaved = null;
            ShowMessage("Your changes to Swarf's preferences that couldn't be saved are saved now.", error: false, replacing: told);
        }
    }

    // The preferences this window couldn't save that another window changed since: its, the later, are used, and said.
    private void SaySuperseded(IPreferences preferences)
    {
        // The keys are merged entry by entry, and what is replaced said there; the first-run question says its own.
        var replaced = preferences.TakeSuperseded()
            .Where(key => !key.StartsWith(KeyTable.Preference, StringComparison.Ordinal) && !key.StartsWith("first-run.", StringComparison.Ordinal))
            .Select(key => key switch
            {
                NavigationKey => "the mouse as in a program",
                ZoomReversedKey => "which way the wheel zooms",
                ZoomToPointerKey => "where the wheel zooms to",
                TrackpadKey => "the trackpad setting",
                LeftOrbitsKey => "whether left drag orbits",
                _ => $"a preference (“{key}”)",
            })
            .ToList();
        if (replaced.Count > 0)
        {
            ShowMessage($"Your {(replaced.Count == 1 ? "change" : "changes")} to {string.Join(", ", replaced)}, which couldn't be saved, " +
                        $"{(replaced.Count == 1 ? "was" : "were")} replaced by another Swarf window's, made later; that is used here now.", error: false, warning: true, waits: true);
        }
    }

    /// <summary>
    /// Uses <paramref name="keys"/> and <paramref name="navigation"/>, as kept now, where this window meant
    /// <paramref name="meantKeys"/> and <paramref name="meantNavigation"/> (what it last read or kept, with its own change):
    /// the one way what came from another Swarf window is said (C15), whether taken up as the window is activated or
    /// merged in as it keeps a change of its own. What differs is said on the status line, but for the commands already
    /// said in the banner; the keys page, if open, then drops what it asked of the keys it had, and is shown once.
    /// <paramref name="saved"/> is the keys as saved, which this window's next change is made against: without its own
    /// changes that couldn't be saved, which stay its own.
    /// </summary>
    private void Arrive(KeyTable meantKeys, KeyTable keys, KeyTable saved, NavigationSettings meantNavigation, NavigationSettings navigation,
                        IReadOnlyCollection<string> saidAlready, bool refresh)
    {
        var said = new List<string>();
        if (keys.Set != meantKeys.Set)
        {
            said.Add(keys.KeySet.IsSwarfsOwn ? "Swarf's own keys" : $"keys as in {keys.KeySet.Program}");
        }

        if (keys.Differing(meantKeys).Where(c => !saidAlready.Contains(c)).ToList() is { Count: > 0 } commands)
        {
            said.Add($"your keys for {string.Join(", ", commands.Select(KeyTitle))}");
        }

        if (keys.SingleLetters != meantKeys.SingleLetters)
        {
            said.Add(keys.SingleLetters ? "single-letter keys on" : "single-letter keys off");
        }

        if (said.Count == 0 && !keys.SameAside(meantKeys))
        {
            said.Add("your answers to the keys' clashes, and the keys that couldn't be read, as kept there");
        }

        if (navigation.Preset.Key != meantNavigation.Preset.Key)
        {
            said.Add(navigation.Preset.Key == Navigation.Swarf.Key ? "Swarf's own mouse" : $"the mouse as in {navigation.Preset.Program}");
        }

        if (navigation.ReverseZoom != meantNavigation.ReverseZoom)
        {
            said.Add(navigation.ReverseZoom ? "the wheel zooming the other way from the preset's" : "the wheel zooming the preset's way");
        }

        if (navigation.ZoomToPointer != meantNavigation.ZoomToPointer)
        {
            said.Add(navigation.ZoomToPointer ? "the wheel zooming towards the pointer" : "the wheel zooming towards the view's middle");
        }

        if (navigation.Trackpad != meantNavigation.Trackpad)
        {
            said.Add(navigation.Trackpad ? "the trackpad setting on" : "the trackpad setting off");
        }

        if (navigation.LeftOrbits != meantNavigation.LeftOrbits)
        {
            said.Add(navigation.LeftOrbits ? "left drag orbiting" : "left drag drawing a box");
        }

        var keysChanged = !keys.Keeps(_keys) || keys.Set != _keys.Set;
        var steered = !SameNavigation(navigation, Model.Session.Navigation);
        // What was saved is the base this window's changes are made against: one that couldn't be saved stays its own.
        _keys = keys;
        _keysBase = saved;
        Model.Session.Navigation = _navigationBase = navigation;
        if (keysChanged)
        {
            ShowToolKeys();
        }

        if (said.Count > 0)
        {
            Model.ShowNote($"From another Swarf window, used here now: {string.Join("; ", said)}.");
            _keysPage?.Adopted();
        }
        else if (refresh || keysChanged || steered)
        {
            _keysPage?.Refresh();
        }
    }

    private static bool SameNavigation(NavigationSettings one, NavigationSettings other) =>
        one.Preset.Key == other.Preset.Key && one with { Preset = other.Preset } == other;

    // A command's title, as the keys page names it.
    private string KeyTitle(string command) =>
        KeyCommands().FirstOrDefault(i => i.CommandId == command)?.Title ?? SketchModeTitles.GetValueOrDefault(command) ?? command;

    private string KeysSaid(IReadOnlyList<KeyChord> keys) =>
        keys.Count == 0 ? "no key" : string.Join(" or ", keys.Select(k => k.Label(_labels)));

    /// <summary>Whether a command id is one this Swarf has: a command of its own, or an operation.</summary>
    internal bool Known(string command) => SwarfKeys.Commands.Contains(command) || Store.Registry.All.Any(o => o.Id == command);

    internal void KeepKeys(KeyTable table)
    {
        // A key set chosen while the first-run question waits answers it (D10).
        if (table.Set != _keys.Set)
        {
            FirstRunAnsweredElsewhere(FirstRun.Question);
        }

        if (Preferences is not { } preferences)
        {
            _keys = _keysBase = table;
            ShowToolKeys();
            _keysPage?.Refresh();
            return;
        }

        // Merged into what is kept now, never written over what another Swarf window kept meanwhile (C15); the way of
        // moving the view read with it, so what came from there is taken up and said together.
        var current = _keys;
        var (kept, navigation) = KeysEdit(p => (KeyTable.Keep(p, _keysBase, table, current), ReadNavigation(p)));
        Arrived(kept);
        Arrive(table, kept.Table, Saved(kept), _navigationBase, navigation, [.. kept.Conflicts.Select(c => c.Command)], refresh: true);
        SaySaved();
    }

    // One conflict in words, without what to do about it; the context named even where it is everywhere, when the
    // command met another window's keys in more than one.
    private string Conflict(KeyConflict c, bool several)
    {
        var where = c.Context == KeyContext.Everywhere ? several ? " everywhere" : "" : $" in {KeyTable.Said(c.Context)}";
        return c.Kind switch
        {
            KeyConflictKind.Replaced =>
                $"{KeyTitle(c.Command)}'s keys{where} were changed in another Swarf window too, to {KeysSaid(c.Before)}; the change made here, later, " +
                $"replaces that, so it has {KeysSaid(c.Now)}.",
            KeyConflictKind.Superseded when c.Chord is { } chord =>
                $"Your {chord.Label(_labels)} for {KeyTitle(c.Command)}{where}, which couldn't be saved, was given to {KeyTitle(c.Taker!)} in another Swarf " +
                $"window, later, so {KeyTitle(c.Command)} has {KeysSaid(c.Now)}.",
            KeyConflictKind.Superseded =>
                $"Your change to {KeyTitle(c.Command)}'s keys{where}, which couldn't be saved, was replaced by another Swarf window's, made later, so it " +
                $"has {KeysSaid(c.Now)} (yours: {KeysSaid(c.Before)}).",
            KeyConflictKind.Taken =>
                $"{KeyTitle(c.Command)} was given {c.Chord!.Label(_labels)}{where} in another Swarf window; given here to {KeyTitle(c.Taker!)}, later, it is " +
                $"{KeyTitle(c.Taker!)}'s, so {KeyTitle(c.Command)} has {KeysSaid(c.Now)} (it had {KeysSaid(c.Before)}).",
            _ => $"{KeyTitle(c.Command)}'s keys{where} aren't as set here ({KeysSaid(c.Before)}): with keys changed in another Swarf window, it has " +
                 $"{KeysSaid(c.Now)}.",
        };
    }

    // Wrong must be loud: where another Swarf window changed what this one just changed, this one's, made later, wins,
    // and what it replaced is said, so the maker can set it again.
    private void SayKept(KeyKeeping kept)
    {
        // One message for a command, naming each context where it met another window's keys, with what it had and has:
        // never one taking the place of another, as each may hold the only record of the other window's keys.
        foreach (var conflicts in kept.Conflicts.GroupBy(c => c.Command))
        {
            var several = conflicts.Count() > 1;
            ShowMessage(string.Join(" ", conflicts.Select(c => Conflict(c, several))) + " Keys and navigation… in the palette changes it again.",
                        error: false, warning: true, waits: true);
        }

        if (kept.SetReplaced is { } set)
        {
            var there = KeySets.Find(set) is { } found ? found.IsSwarfsOwn ? "Swarf's own" : $"as in {found.Program}" : $"“{set}”";
            ShowMessage($"The keys were made {there} in another Swarf window; the choice made here, later, replaces that. " +
                        "Keys and navigation… in the palette changes it again.", error: false, warning: true, waits: true);
        }

        if (kept.SetSuperseded is { } mine)
        {
            var here = KeySets.Find(mine) is { } found ? found.IsSwarfsOwn ? "Swarf's own" : $"as in {found.Program}" : $"“{mine}”";
            ShowMessage($"Your choice of keys {here}, which couldn't be saved, was replaced by another Swarf window's, made later. " +
                        "Keys and navigation… in the palette changes it again.", error: false, warning: true, waits: true);
        }

        if (kept.LettersSuperseded)
        {
            ShowMessage("Your switch of single-letter keys, which couldn't be saved, was replaced by another Swarf window's, made later. " +
                        "Keys and navigation… in the palette changes it again.", error: false, warning: true, waits: true);
        }

        if (kept.LettersReplaced)
        {
            ShowMessage("Single-letter keys were switched in another Swarf window too; the change made here, later, replaces that. " +
                        "Keys and navigation… in the palette changes it again.", error: false, warning: true, waits: true);
        }
    }

    // The sketch tools' buttons name the keys they have now, and every other word that names a key is told to (KeyNames).
    private void ShowToolKeys()
    {
        Model.ShowToolKeys(_names.Of);
        _names.Changes();
    }

    internal void Steer(NavigationSettings settings)
    {
        // A way of moving the view chosen, or the trackpad set, while the first-run question waits answers it (D10).
        if (settings.Preset.Key != Model.Session.Navigation.Preset.Key)
        {
            FirstRunAnsweredElsewhere(FirstRun.Question);
        }

        if (settings.Trackpad != Model.Session.Navigation.Trackpad)
        {
            FirstRunAnsweredElsewhere(FirstRun.PointerQuestion);
        }

        if (Preferences is { } preferences)
        {
            // Only what changed here (or isn't kept yet) is written, into what is kept now, so another Swarf window's change
            // to another setting stays; where it changed the same one, this one's, made later, wins, and that is said (C15).
            var before = _navigationBase;
            var meant = settings;
            var replaced = new List<string>();
            var (merged, keys) = KeysEdit(p =>
            {
                var now = ReadNavigation(p);
                T Field<T>(Func<NavigationSettings, T> of, string key, Func<T, string> written, string name)
                {
                    // Unchanged here, what is kept stands; where nothing is kept yet, the value in force is written, as a
                    // choice made (the first-run question's mouse), which overwrites no other window's.
                    if (EqualityComparer<T>.Default.Equals(of(settings), of(before)) && p.Get(key) is { Length: > 0 })
                    {
                        return of(now);
                    }

                    if (!EqualityComparer<T>.Default.Equals(of(now), of(before)) && !EqualityComparer<T>.Default.Equals(of(now), of(settings)))
                    {
                        replaced.Add(name);
                    }

                    p.Set(key, written(of(settings)));
                    return of(settings);
                }

                var preset = Field(n => n.Preset.Key, NavigationKey, k => k, "the mouse as in a program");
                return (new NavigationSettings(Navigation.Find(preset) ?? Navigation.Swarf,
                    Field(n => n.ReverseZoom, ZoomReversedKey, YesNo, "which way the wheel zooms"),
                    Field(n => n.ZoomToPointer, ZoomToPointerKey, YesNo, "where the wheel zooms to"),
                    Field(n => n.Trackpad, TrackpadKey, YesNo, "the trackpad"),
                    Field(n => n.LeftOrbits, LeftOrbitsKey, YesNo, "whether left drag orbits")),
                    KeysNow(p));
            });
            Arrived(keys);
            if (replaced.Count > 0)
            {
                ShowMessage($"The way of moving the view was changed in another Swarf window too ({string.Join(", ", replaced)}); the change made here, later, " +
                            "replaces that. Keys and navigation… in the palette changes it again.", error: false, warning: true, waits: true);
            }

            // The keys read with it, so what came from another window is taken up and said as a change of keys does.
            Arrive(_keys, keys.Table, Saved(keys), meant, merged, [.. keys.Conflicts.Select(c => c.Command)], refresh: true);
            SaySaved();
            return;
        }

        Model.Session.Navigation = _navigationBase = settings;
        _keysPage?.Refresh();
    }

    private static string YesNo(bool on) => on ? "yes" : "no";

    /// <summary>Opens the keys and navigation page in the sidebar.</summary>
    public void ShowKeys()
    {
        // What another Swarf window changed meanwhile is shown, never an older choice to be put back.
        TakeUpKeys();
        _keysPage = new KeysPage(KeyCommands, () => _keys, KeepKeys, () => Model.Session.Navigation, Steer, CloseKeys, _labels,
                                 () => _unreadShown = Preferences?.Get(KeyTable.UnreadPreference) is { Length: > 0 } text ? text : null,
                                 ForgetUnreadShown, mac: Platform == KeyPlatform.Mac);
        _keysBorder!.Child = _keysPage;
        _keysBorder.IsVisible = true;
    }

    // The keys that couldn't be read at all, as the keys page last showed them: Forget forgets those, not what another
    // Swarf window set aside since.
    private string? _unreadShown;

    private void ForgetUnreadShown()
    {
        if (_unreadShown is not { } shown || Preferences is not { } preferences)
        {
            return;
        }

        preferences.Edit(p =>
        {
            // Set aside one after another, each on a line of its own: what was shown is what was there first.
            var now = p.Get(KeyTable.UnreadPreference) ?? "";
            var lines = shown.Split('\n');
            var left = now.StartsWith(shown, StringComparison.Ordinal) ? now[shown.Length..] : string.Join("\n", now.Split('\n').Where(l => !lines.Contains(l)));
            p.Set(KeyTable.UnreadPreference, left.Trim('\n'));
        });
        _unreadShown = null;
    }

    private void CloseKeys()
    {
        if (_keysBorder is not null)
        {
            _keysBorder.IsVisible = false;
            _keysBorder.Child = null;
        }

        _keysPage = null;
        _graph.Focus();
    }

    /// <summary>Where the page is shown: a panel in the sidebar, under the palette, made by the constructor.</summary>
    private Border KeysBorder() => _keysBorder = new Border
    {
        IsVisible = false, Padding = new Thickness(Tokens.SpaceM), Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS),
        CornerRadius = new CornerRadius(Tokens.RadiusM), BorderThickness = new Thickness(1), Name = "Keys",
    }.Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Accent);

    // ----- Looking a key up

    /// <summary>
    /// Whether the model has the focus, where a one-character key may act (D1, read as *proposed*, 1 December 2026): the
    /// view, the graph, or nothing at all. The graph counts as the view does, as both are about the model and neither
    /// types (C15: the node's keys act only where the focus is about the node), and so does a button of the view's own
    /// (a sketch tool's), which presses with Enter and Space only; a control there that takes typed letters (a box, a
    /// choice, a list), a banner and anything outside the view and the graph (the inspector, a page of the sidebar)
    /// never does, so a letter there is never a command.
    /// </summary>
    internal bool ModelFocused(object? focused) =>
        focused is null or TopLevel || focused is Visual v && (v == Model || v == _graph || v.GetVisualAncestors().Any(a => a == Model || a == _graph)) &&
        (Ui.KindOf(focused).Uses(focused) & (KeyUse.Finding | KeyUse.Everything)) == KeyUse.None && !Ui.InBanner(focused);

    /// <summary>The contexts a press is looked up in now, most particular first (<see cref="KeyContext"/>): sketching
    /// while sketch mode is on; the view while the model has the focus; then everywhere.</summary>
    internal KeyLookup Lookup(object? focused)
    {
        var model = ModelFocused(focused);
        // The 3D view itself, not the graph, nor nothing focused: where D6's keys of a list given in the view act (the arrows
        // turn it, Enter repeats); the graph keeps them, as it does while nothing has the focus, as they always did.
        var view = focused is Visual v && (v == Model || v.GetVisualAncestors().Any(a => a == Model)) && model;
        // The keyboard pointer's own keys act only with the view's surface itself focused (not one of its buttons).
        return KeyTable.Where(Store.State.Sketching is not null, model, BackspaceDeletesNode, view, Model.Session.KeyPointer && Model.IsSurface(focused));
    }

    /// <summary>The command the last key pressed was looked up to (for tests: each row of each set pressed is seen to
    /// reach its own command, past the modal owners and the focus rule).</summary>
    internal string? LastKeyCommand { get; set; }

    /// <summary>
    /// Runs the command a key's row names, as every way in runs a command (C15's command of one shape): the window's own
    /// commands first, then the palette's, each saying its reason where it can't be done now. A row for a command that
    /// isn't here now (a head's own, or one Swarf hasn't got) says so. False where the key was the window's own and found
    /// nothing to do (Enter with nothing to keep, open or name), so it travels on.
    /// </summary>
    private bool RunKey(KeyRow row)
    {
        LastKeyCommand = row.Command;
        // A key of the graph's nodes that was off in sketch mode says why, where it did nothing in silence.
        if (Store.State.Sketching is not null && OffInSketchMode.TryGetValue(row.Command, out var what))
        {
            Say(InSketchMode(what));
            return true;
        }

        // The palette opened by a key: that key's own character, if it follows, isn't typed into the search.
        if (row.Command == "app.palette")
        {
            _palette.Show(echo: Echo(row.Chord));
            return true;
        }

        if (WindowCommands().FirstOrDefault(c => c.Id == row.Command) is { } own)
        {
            if (own.Unavailable() is { } why)
            {
                Say(why);
                return true;
            }

            return own.Run();
        }

        if (PaletteItems().FirstOrDefault(i => i.CommandId == row.Command) is { } item)
        {
            item.Invoke(Say);
            return true;
        }

        var key = Ui.Keys(row.Chord.Label(_labels));
        Say(Known(row.Command)
            ? $"{key} is for “{row.Command}”, which can't be done here now."
            : $"{key} is kept for “{row.Command}”, a command Swarf hasn't got: Keys and navigation… in the palette lists it.");
        return true;
    }

    // What the press being handled types (its key symbol), if anything.
    private string? _pressed;

    // The character a key's press types, as the palette may see it arrive after the key opened it: the press's own symbol
    // (Shift+1's "!", an AZERTY figure's own), where the platform gave one; else a letter (either case) or a Space; none for
    // any other key, so nothing typed is ever taken for an echo it isn't.
    private string? Echo(KeyChord chord) =>
        _pressed is { Length: 1 } typed && !char.IsControl(typed[0]) ? typed
        : chord.Key is >= Avalonia.Input.Key.A and <= Avalonia.Input.Key.Z ? ((char)('a' + (chord.Key - Avalonia.Input.Key.A))).ToString()
        : chord.Key == Avalonia.Input.Key.Space ? " "
        : null;

    /// <summary>A command of the window's own, which no palette entry is: what Esc, Enter, the graph's arrows and select
    /// all do, and the palette and the menu themselves. Run says whether it did anything.</summary>
    internal sealed record WindowCommand(string Id, string Title, string Description, Func<string?> Unavailable, Func<bool> Run);

    /// <summary>The window's own commands (<see cref="WindowCommand"/>), each with an id of <see cref="SwarfKeys.Commands"/>.</summary>
    internal IReadOnlyList<WindowCommand> WindowCommands() =>
    [
        new("app.step-back", "Step back", "Esc: closes the list of what's under the pointer; else cancels choosing edges or faces; else steps back in sketch mode; " +
            "else lets go of a handle; else of the picks; else of all but one of several nodes selected; else stops focusing on a shape; " +
            "else lets go of the one node selected.", () => null, StepBack),
        new("app.enter", "Name the node, with Enter", "Enter, where nothing is pending (choosing, a spline, a dimension, which take Enter first): names the selected node.",
            () => null, Enter),
        new("app.palette", "Open the palette", "To add a node or run any command.", () => null, () =>
        {
            _palette.Show();
            return true;
        }),
        new("app.menu", "Open the menu of what's focused", "As a right-click does: the selected node's, the picks' or the view's own, a problem's, a body's.",
            () => null, () =>
            {
                MenuForFocus();
                return true;
            }),
        new("node.select-all", "Select every node beside the selected one", "Every node in its block, or every top node.",
            () => Store.State.Sketching is not null ? InSketchMode("selecting every node") : null, () => Dispatched(Selecting.All)),
        new("select.previous", "Select the node above", "In the graph's order.", () => null, () => Dispatched(s => Commands.SelectBy(s, -1))),
        new("select.next", "Select the node below", "In the graph's order.", () => null, () => Dispatched(s => Commands.SelectBy(s, 1))),
        new("select.extend-up", "Select the node above as well", "From where the selection began.", () => null, () => Dispatched(s => Selecting.ExtendBy(s, -1))),
        new("select.extend-down", "Select the node below as well", "From where the selection began.", () => null, () => Dispatched(s => Selecting.ExtendBy(s, 1))),
        new("view.alt-arrows", "Say what the arrows do in the view",
            "Alt+Down, Alt+Shift with Up and Down, and any arrow chord the view has no other use for, with the 3D view focused: the view owns " +
            "every arrow chord, so these say what the arrows do there and never move the node; in the graph Alt and Ctrl+Shift with them move it.", () => null, () =>
            {
                Model.SayAltArrows();
                return true;
            }),
    ];

    private bool Dispatched(Func<AppState, AppState> command)
    {
        Store.Dispatch(command);
        return true;
    }

    /// <summary>Why a command on the graph's nodes is off in sketch mode, where the sketch, not the graph, is what's worked on.</summary>
    internal static string InSketchMode(string what) =>
        $"In sketch mode {what} works on the graph's nodes, not the sketch: finish or leave the sketch first (Finish, or Esc until out).";

    // Esc's owners after the modal ones and the focused control (C15's Esc): the list of what's under the pointer, then
    // choosing, then sketch mode, then a handle taken, then the picks, then several selected, then focus, then the one
    // node selected (the owner's ruling of 7 December 2026): nothing selected, the view shows the last node and an
    // export takes the model.
    private bool StepBack()
    {
        if (Model.Session.KeyBoxing && Model.PointerStepBack())
        {
            // A box by keys dropped first (pick by keys: Esc's order, C15).
        }
        else if (Model.Session.StackOpen)
        {
            Model.Session.CloseStack();
        }
        else if (Model.PointerStepBack())
        {
            // A box by keys dropped, else the keyboard pointer put away (pick by keys): before choosing, so Esc, then Enter,
            // keeps the choice.
        }
        else if (Store.State.Choosing is not null)
        {
            Store.Dispatch(Choose.Cancel);
        }
        else if (Store.State.Sketching is not null)
        {
            Store.Dispatch(SketchCommands.Escape);
        }
        else if (Model.HasActiveHandle)
        {
            Model.LetGoOfHandle();
        }
        else
        {
            Store.Dispatch(s => s.Picked.Count > 0 ? Commands.Pick(s, new HashSet<Scene.ElementRef>())
                : s.Selection.Several ? Selecting.One(s)
                : s.View.Focus is not null ? Commands.Unfocus(s)
                : Commands.Select(s, null));
        }

        return true;
    }

    // Enter's last owner, once nothing pending took it (PendingEnter): the selected node is named, outside sketch mode.
    // With nothing to name, the key travels on.
    private bool Enter()
    {
        if (Store.State.Sketching is null && Store.State.Selected is { } named)
        {
            _graph.EditName(named);
            return true;
        }

        return false;
    }

    /// <summary>Every command a key can be given, as the keys page lists them: the palette's with an id, and the window's
    /// own, each with the keys it has now.</summary>
    internal IReadOnlyList<PaletteItem> KeyCommands() =>
    [
        .. PaletteItems().Where(i => i.CommandId is not null),
        .. _keys.Apply([.. WindowCommands().Select(c => new PaletteItem(c.Title, "Window", Icons.Search, () => c.Run(), Description: c.Description, Command: c.Id)
        {
            Unavailable = c.Unavailable(),
        })], _labels),
    ];
}
