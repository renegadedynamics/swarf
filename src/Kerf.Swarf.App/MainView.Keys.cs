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
        _keys = table;
        if (unread is not null && Preferences is { } kept)
        {
            // Never lost: what couldn't be read is moved aside untouched (after anything set aside before), so the next
            // write of the keys can't wipe it, and the keys page offers to forget it.
            var before = kept.Get(KeyTable.UnreadPreference);
            if (before is null || !before.Contains(unread, StringComparison.Ordinal))
            {
                kept.Set(KeyTable.UnreadPreference, string.IsNullOrEmpty(before) ? unread : before + "\n" + unread);
            }

            kept.Set(KeyTable.Preference, "");
        }

        foreach (var problem in problems)
        {
            ShowMessage(problem, error: false, warning: true);
        }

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
            Preferences?.Set(NavigationKey, Navigation.Swarf.Key);
        }

        if (Preferences?.Get(OldScrollPansKey) == "yes")
        {
            // A choice of builds before Keys 3, which no release kept: said once, as it is gone, and not guessed into the
            // trackpad setting, whose two fingers orbit where it panned.
            ShowMessage("Scrolling that pans the view is gone: a trackpad is now a setting of its own (two fingers orbit, with Shift they pan, a pinch zooms). " +
                        "Keys and navigation… in the palette turns it on.", error: false, warning: true);
            Preferences.Set(OldScrollPansKey, "");
        }

        Model.Session.Navigation = new NavigationSettings(found ?? Navigation.Swarf, Preferences?.Get(ZoomReversedKey) == "yes",
                                                          Preferences?.Get(ZoomToPointerKey) != "no", Preferences?.Get(TrackpadKey) == "yes",
                                                          Preferences?.Get(LeftOrbitsKey) == "yes");
    }

    /// <summary>Whether a command id is one this Swarf has: a command of its own, or an operation.</summary>
    internal bool Known(string command) => SwarfKeys.Commands.Contains(command) || Store.Registry.All.Any(o => o.Id == command);

    private void KeepKeys(KeyTable table)
    {
        // A key set chosen while the first-run question waits answers it (D10).
        if (table.Set != _keys.Set)
        {
            FirstRunAnsweredElsewhere(FirstRun.Question);
        }

        _keys = table;
        if (Preferences is { } preferences)
        {
            table.Write(preferences);
        }

        ShowToolKeys();
        _keysPage?.Refresh();
    }

    // The sketch tools' buttons name the keys they have now, and every other word that names a key is told to (KeyNames).
    private void ShowToolKeys()
    {
        Model.ShowToolKeys(_names.Of);
        _names.Changes();
    }

    private void Steer(NavigationSettings settings)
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

        Model.Session.Navigation = settings;
        if (Preferences is { } preferences)
        {
            preferences.Set(NavigationKey, settings.Preset.Key);
            preferences.Set(ZoomReversedKey, settings.ReverseZoom ? "yes" : "no");
            preferences.Set(ZoomToPointerKey, settings.ZoomToPointer ? "yes" : "no");
            preferences.Set(TrackpadKey, settings.Trackpad ? "yes" : "no");
            preferences.Set(LeftOrbitsKey, settings.LeftOrbits ? "yes" : "no");
        }

        _keysPage?.Refresh();
    }

    /// <summary>Opens the keys and navigation page in the sidebar.</summary>
    public void ShowKeys()
    {
        _keysPage = new KeysPage(KeyCommands, () => _keys, KeepKeys, () => Model.Session.Navigation, Steer, CloseKeys, _labels,
                                 () => Preferences?.Get(KeyTable.UnreadPreference) is { Length: > 0 } text ? text : null,
                                 () => Preferences?.Set(KeyTable.UnreadPreference, ""), mac: Platform == KeyPlatform.Mac);
        _keysBorder!.Child = _keysPage;
        _keysBorder.IsVisible = true;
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
        List<KeyContext> contexts = [];
        if (Store.State.Sketching is not null)
        {
            contexts.Add(KeyContext.Sketching);
        }

        if (model)
        {
            contexts.Add(KeyContext.View);
        }

        contexts.Add(KeyContext.Everywhere);
        return new KeyLookup(contexts, model, BackspaceDeletesNode, view);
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
            "else lets go of a handle; else of the picks; else of all but one of several nodes selected; else stops focusing on a shape.", () => null, StepBack),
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
    // choosing, then sketch mode, then a handle taken, then the picks, then several selected, then focus.
    private bool StepBack()
    {
        if (Model.Session.StackOpen)
        {
            Model.Session.CloseStack();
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
            Store.Dispatch(s => s.Picked.Count > 0 ? Commands.Pick(s, new HashSet<Scene.ElementRef>()) : s.Selection.Several ? Selecting.One(s) : Commands.Unfocus(s));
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
