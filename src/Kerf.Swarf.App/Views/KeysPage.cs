using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The keys and navigation page (C15's keys and navigation): how the mouse and the touchpad move the view (a preset, and
/// the wheel's choices); which program's keys Swarf's follow (Keys as in…, D1 and D8), a clash with the maker's own keys
/// asked about once; the Single-letter keys switch; and every command's keys, found by a search, each key with where it
/// acts and where it comes from, changed, added or taken away by pressing a key, a clash shown and resolved by the maker,
/// one command's keys put back or every key reset to the set, after asking.
/// What it changes is the machine's preferences, never the document. In the sidebar, as the welcome is: in the browser
/// the view's canvas would cover anything drawn over it.
/// </summary>
public sealed class KeysPage : UserControl
{
    private readonly Func<IReadOnlyList<PaletteItem>> _items;
    private readonly Func<KeyTable> _table;
    private readonly Action<KeyTable> _keep;
    private readonly Func<NavigationSettings> _navigation;
    private readonly Action<NavigationSettings> _steer;
    private readonly KeyLabels _labels;
    private readonly Func<string?> _unread;
    private readonly Action _forgetUnread;
    private readonly TextBox _search;
    private readonly StackPanel _rows = new() { Spacing = 2, Name = "KeysRows" };
    private readonly StackPanel _orphans = new() { Spacing = Tokens.SpaceXs };
    private readonly ComboBox _preset;
    private readonly TextBlock _presetWords;
    private readonly CheckBox _toPointer, _reverse, _trackpad, _leftOrbits, _letters;
    private readonly ComboBox _set;
    private readonly TextBlock _setWords;
    private readonly StackPanel _setQuestion = new() { Spacing = Tokens.SpaceXs, Name = "KeySetQuestion" };
    private readonly StackPanel _resetQuestion = new() { Spacing = Tokens.SpaceXs, Name = "KeysResetQuestion" };
    private readonly Button _resetAll;
    private bool _settingSet;

    // A set chosen whose keys clash with the maker's own, waiting for the answer (D8): view state of the page only, never
    // the store's, so nothing waits on it; closing the page or choosing again leaves the keys as they were. With one by
    // one, which clashes are to be the set's. From is the set in force when it was asked: the clashes are with it, so once
    // another is in force (the first-run question answered meanwhile) the question is no longer true, and goes.
    private (KeySet Set, IReadOnlyList<KeyClash> Clashes, HashSet<KeyClash>? OneByOne, string From)? _asking;

    // What was said under the choice when a set was chosen: its keys this head refuses, said once (D6).
    private string? _setSaid;

    // Whether Reset to the set is asking first.
    private bool _resetting;

    // Whether the keys are a Mac's, so the words name Cmd and Option.
    private readonly bool _mac;
    private bool _steering;

    // Inside an action of the page's own (Act), and whether the window asked for a refresh meanwhile.
    private int _acting;
    private bool _refreshAsked;

    /// <summary>How many times the page has been rebuilt: for the tests that one action rebuilds it once.</summary>
    internal int Rebuilds { get; private set; }

    // The command whose key is being changed or added: the next key pressed is its new one.
    private (string Command, bool Add)? _capturing;

    // A clash waiting for the maker: the command, the key, where it would act, whether it's added, and who holds it.
    private (string Command, KeyChord Chord, KeyContext Context, bool Add, KeyRow Holder)? _clash;

    // What the page says about the last change, under the row it was for.
    private (string Command, string Words, bool Problem)? _said;

    /// <param name="items">Every command a key can be given, with its keys now.</param>
    /// <param name="table">The key table now.</param>
    /// <param name="keep">Keeps a changed table (in the preferences) and uses it.</param>
    /// <param name="navigation">How the view moves now.</param>
    /// <param name="steer">Keeps a changed way of moving the view, and uses it.</param>
    /// <param name="close">Closes the page.</param>
    /// <param name="labels">The labels the maker's layout gives figures and punctuation keys, as learnt.</param>
    /// <param name="unread">Keys kept on this machine that couldn't be read at all, set aside untouched, if any.</param>
    /// <param name="forgetUnread">Forgets those.</param>
    public KeysPage(Func<IReadOnlyList<PaletteItem>> items, Func<KeyTable> table, Action<KeyTable> keep, Func<NavigationSettings> navigation,
        Action<NavigationSettings> steer, Action close, KeyLabels? labels = null, Func<string?>? unread = null, Action? forgetUnread = null, bool mac = false)
    {
        _mac = mac;
        (_items, _table, _keep, _navigation, _steer, _labels) = (items, table, keep, navigation, steer, labels ?? new KeyLabels());
        (_unread, _forgetUnread) = (unread ?? (() => null), forgetUnread ?? (() => { }));
        var heading = Ui.Text("Keys and navigation", Tokens.TextTitle, weight: FontWeight.SemiBold);
        heading.VerticalAlignment = VerticalAlignment.Center;
        var shut = Ui.IconButton(Icons.X, "Close keys and navigation", close, "KeysClose");
        DockPanel.SetDock(shut, Dock.Right);

        _preset = new ComboBox
        {
            ItemsSource = Navigation.All.Select(n => n.Name).ToList(), HorizontalAlignment = HorizontalAlignment.Stretch, Name = "NavigationPreset",
        }.Named("Navigation as in");
        _preset.SelectionChanged += (_, _) => Steer(n => n with { Preset = Navigation.All[Math.Clamp(_preset.SelectedIndex, 0, Navigation.All.Count - 1)] });
        _presetWords = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
        _presetWords.TextWrapping = TextWrapping.Wrap;
        _presetWords.Name = "NavigationWords";
        _toPointer = new CheckBox { Content = "The wheel zooms towards the pointer (else the view's middle)", Name = "ZoomToPointer" };
        _reverse = new CheckBox { Content = "The wheel zooms the other way from the preset's", Name = "ZoomReversed" };
        _trackpad = new CheckBox
        {
            Content = "A trackpad: two fingers orbit, with Shift they pan, and a pinch zooms. Swarf can't tell a trackpad from a mouse's wheel, " +
                      "so a wheel then orbits too",
            Name = "Trackpad",
        };
        _leftOrbits = new CheckBox
        {
            Content = $"Left drag orbits; Shift or {(mac ? "Cmd" : "Ctrl")} with a left drag still draws a box. In sketch mode a left drag boxes the sketch " +
                      "with Select and is the tool's with any other tool, whatever this says",
            Name = "LeftOrbits",
        };
        // Each control changes only its own field, over the navigation in force: what changed elsewhere meanwhile (the
        // first-run question answered) is never put back by a tick here.
        _toPointer.IsCheckedChanged += (_, _) => Steer(n => n with { ZoomToPointer = _toPointer.IsChecked == true });
        _reverse.IsCheckedChanged += (_, _) => Steer(n => n with { ReverseZoom = _reverse.IsChecked == true });
        _trackpad.IsCheckedChanged += (_, _) => Steer(n => n with { Trackpad = _trackpad.IsChecked == true });
        _leftOrbits.IsCheckedChanged += (_, _) => Steer(n => n with { LeftOrbits = _leftOrbits.IsChecked == true });

        // Keys as in…: the middle layer (D1, D8), a set of only the keys where a program differs from Swarf's own.
        _set = new ComboBox
        {
            ItemsSource = KeySets.All.Select(k => k.Choice).ToList(), HorizontalAlignment = HorizontalAlignment.Stretch, Name = "KeySet",
        }.Named("Keys as in");
        _set.SelectionChanged += (_, _) =>
        {
            if (!_settingSet && _set.SelectedIndex >= 0)
            {
                ChooseSet(KeySets.All[_set.SelectedIndex].Name);
            }
        };
        _setWords = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
        _setWords.TextWrapping = TextWrapping.Wrap;
        _setWords.Name = "KeySetWords";
        // Other programs' names are plain text, under one line (D2).
        var trademarks = Ui.Text(KeyGuide.Trademarks,
                                 Tokens.TextSmall, Tokens.Muted);
        trademarks.TextWrapping = TextWrapping.Wrap;
        trademarks.Name = "KeysTrademarks";

        // The Single-letter keys switch (D1, WCAG 2.1's success criterion 2.1.4).
        _letters = new CheckBox
        {
            Content = "Single-letter keys: a letter, a figure or a punctuation key, alone or with Shift, acts while the view or the graph has the focus. " +
                      "Off, none of them does anything, Shift+E included; keys with Ctrl or Alt still work.",
            Name = "SingleLetters", IsChecked = table().SingleLetters,
        };
        _letters.IsCheckedChanged += (_, _) =>
        {
            if (_table().SingleLetters != (_letters.IsChecked == true))
            {
                Act(() => _keep(_table().WithSingleLetters(_letters.IsChecked == true)));
            }
        };

        _search = new TextBox { PlaceholderText = "Find a command", Name = "KeysSearch" }.Named("Find a command's key");
        _search.TextChanged += (_, _) => Show();
        // Reset to the set clears every key of the maker's, so it asks first (D8).
        _resetAll = Ui.Button("Reset to Swarf's own", () =>
        {
            Cancel();
            _resetting = true;
            Show();
        });
        _resetAll.Name = "KeysResetAll";

        var limits = Ui.Text("A key can't be given where it has a settled meaning: Esc, Tab, Delete and Backspace, F1 and F2, the Menu key and " +
                             "Shift+F10, a text box's editing keys (undo, redo, cut, copy, paste, select all), the window's own (Ctrl+K, Ctrl+N, " +
                             "Ctrl+O, Ctrl+S) and the system's and the browsers'; and, outside the view, Enter, Space, the arrows, Home, End, Page Up " +
                             "and Down. Each key says where it acts: everywhere, in the view (with the view or the graph focused), or in sketch mode, " +
                             "whose keys come first while you sketch. A box you're typing in keeps its letters whatever they're given to. A figure " +
                             "or punctuation key is the key in that place on your keyboard, named as your keyboard names it once you've pressed it.",
                             Tokens.TextSmall, Tokens.Muted);
        limits.TextWrapping = TextWrapping.Wrap;

        Content = new ScrollViewer
        {
            MaxHeight = 560,
            Content = new StackPanel
            {
                Spacing = Tokens.SpaceS,
                Children =
                {
                    new DockPanel { Children = { shut, heading } },
                    Ui.Text("Navigation as in…", weight: FontWeight.SemiBold),
                    _preset, _presetWords, _toPointer, _reverse, _trackpad, _leftOrbits,
                    Ui.Text("Keys", weight: FontWeight.SemiBold),
                    _set, _setWords, _setQuestion, _letters,
                    _search, _rows, _orphans, _resetAll, _resetQuestion, limits, trademarks,
                },
            },
        };
        Name = "KeysPage";
        // Nothing here is about the node: the node's keys do nothing to it with the focus on the page (Ui.Kinds).
        this.ViewOnly();
        ShowNavigation();
        Show();
    }

    /// <summary>The clashes of a set chosen with the maker's own keys, while the page asks about them (D8), else null.</summary>
    public IReadOnlyList<KeyClash>? Asking => _asking?.Clashes;

    /// <summary>Chooses a key set (as the choice does): with no clash with the maker's own keys it is used at once; with
    /// some, the page asks first, Keep mine the default, and nothing changes until it's answered.</summary>
    public void ChooseSet(string name)
    {
        var set = KeySets.Find(name) ?? throw new ArgumentException($"Swarf has no key set “{name}”.", nameof(name));
        Cancel();
        _asking = null;
        _resetting = false;
        if (set.Name == _table().KeySet.Name && set.Name == _table().Set)
        {
            Show();
            return;
        }

        // What the maker keeps out of the set being left is remembered first, so coming back doesn't ask about it (N2).
        var leaving = _table().KeepingWhatIsKeptOut();
        var clashes = leaving.Clashes(set);
        if (clashes.Count == 0)
        {
            UseSet(set, leaving.WithSet(set));
            return;
        }

        _asking = (set, clashes, null, _table().Set);
        Show();
        Announcer.Say(this, $"{Asked(set)} clash with {clashes.Count} of your own. Keep mine, use {Theirs(set)}, or choose one by one.");
    }

    // The keys a choice brings, as the question names them, and what using them is called.
    private static string Asked(KeySet set) => set.IsSwarfsOwn ? "Swarf's own keys" : $"Keys as in {set.Program}";

    private static string Theirs(KeySet set) => set.IsSwarfsOwn ? "Swarf's own" : "the set's";

    // The set used, its keys this head refuses said once under the choice (D6), as well as listed below.
    private void UseSet(KeySet set, KeyTable table)
    {
        Act(() =>
        {
            _asking = null;
            _keep(table);
            var refused = _table().SetAside;
            _setSaid = refused.Count == 0 ? null
                : $"Here {(refused.Count == 1 ? "one key" : $"{refused.Count} keys")} of the set can't act: " +
                  string.Join("; ", refused.Select(a => $"{Key(a.Chord)} for {Title(a.Command)} ({a.Why}): instead, {Instead(a)}")) + ".";
        });
        if (_setSaid is not null)
        {
            Announcer.Say(this, _setSaid);
        }
    }

    // The answer to the question: every clash the maker's way, every one the set's, or those chosen one by one.
    private void Answer(Func<KeyClash, bool> theSets)
    {
        if (_asking is not { } asking)
        {
            return;
        }

        var table = _table().KeepingWhatIsKeptOut().WithSet(asking.Set);
        foreach (var clash in asking.Clashes.Where(theSets))
        {
            table = table.UseTheSets(clash);
        }

        // Those answered Keep mine are remembered, so choosing this set again doesn't ask them again (N2).
        table = table.KeptOver(asking.Set, asking.Clashes.Where(c => !theSets(c)));

        UseSet(asking.Set, table);
    }

    /// <summary>Answers the question about a set's clashes: the maker's own kept (the default), or the set's used.</summary>
    public void AnswerClashes(bool useTheSets) => Answer(_ => useTheSets);

    // Another way in to a command whose key a head refuses (D6): its other keys, the mouse's way, else the palette.
    private string Instead(KeyAside aside) => _table().OtherWay(aside.Command, aside.Chord, _labels) is { } other ? Ui.Keys(other) : $"{Title(aside.Command)} in the palette";

    /// <summary>Whether the next key pressed is a command's new key: the window gives it to the page first.</summary>
    public bool Capturing => _capturing is not null;

    /// <summary>Starts changing a command's keys (as its Change button does): the next key pressed takes the place of
    /// every key it has.</summary>
    public void Change(string command) => Capture(command, add: false);

    /// <summary>Starts adding a key to a command (as its Add a key button does): the next key pressed is one more.</summary>
    public void Add(string command) => Capture(command, add: true);

    private void Capture(string command, bool add)
    {
        _capturing = (command, add);
        _clash = null;
        _said = (command, "Press the new key, with Ctrl, Shift or Alt if you like (Cmd and Option on a Mac); Esc leaves it as it was.", false);
        Show();
    }

    /// <summary>Takes the key pressed while a key is being changed: Esc leaves it; a key alone (Shift held, say) waits for
    /// the rest; a key that can't be given says why; one another command has asks first; any other is given.</summary>
    public void Take(KeyEventArgs e)
    {
        if (_capturing is not { } capturing)
        {
            return;
        }

        e.Handled = true;
        if (e.Key == Avalonia.Input.Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            Cancel();
            _said = (capturing.Command, "Left as it was.", false);
            Show();
            return;
        }

        if (KeyChord.Of(e) is not { } chord)
        {
            return; // a modifier on its own: the key is still to come
        }

        Give(capturing.Command, chord, capturing.Add);
    }

    /// <summary>Gives <paramref name="command"/> the key <paramref name="chord"/>, as pressing it while changing (or, with
    /// <paramref name="add"/>, adding) does.</summary>
    public void Give(string command, KeyChord chord, bool add = false)
    {
        _capturing = null;
        var context = KeyTable.Where(command, chord);
        if (KeyTable.Fixed(chord, context, _table().Place.Head, _table().Place.Platform) is { } refused)
        {
            Tell(command, $"Not given: {refused}.", problem: true);
            return;
        }

        if (_table().Holder(chord, context, except: command) is { } holder)
        {
            _clash = (command, chord, context, add, holder);
            Tell(command, $"{Key(chord)} is {Title(holder.Command)}'s now ({KeyTable.Said(context)}). Give it to this command (and {Title(holder.Command)} loses it), " +
                          "or keep it where it is?", problem: true);
            return;
        }

        Keep(command, chord, context, add);
    }

    // Said under the command's row, and heard once, as a refusal or a question under a box is.
    private void Tell(string command, string words, bool problem)
    {
        _said = (command, words, problem);
        Show();
        if (problem)
        {
            Announcer.Say(this, words);
        }
    }

    // The new key kept, said with where it acts and what it leaves to another command in another context, if anything.
    private void Keep(string command, KeyChord chord, KeyContext context, bool add)
    {
        Act(() =>
        {
            _clash = null;
            _keep(_table().Give(command, context, chord, add));
            var where = context == KeyTable.Home(command) ? "" : $" It acts in {KeyTable.Said(context)} only, as a key of one character does.";
            var shadow = _table().Shadowing(chord, context, command, Title);
            _said = (command, $"{Key(chord)} now.{where}{(shadow is null ? "" : $" {shadow}")}", false);
        });
    }

    private void Cancel()
    {
        _capturing = null;
        _clash = null;
    }

    private string Title(string command) => _items().FirstOrDefault(i => i.CommandId == command)?.Title ?? MainView.SketchModeTitles.GetValueOrDefault(command) ?? command;

    private string Key(KeyChord chord) => Ui.Keys(chord.Label(_labels));

    // The choice, the line under it made from the set's rows (so it never says other than they do), and the question.
    // While a question waits, the choice shows the set in force, as nothing has changed yet.
    private void ShowSet(KeyTable table)
    {
        _settingSet = true;
        var shown = table.KeySet;
        _set.SelectedIndex = KeySets.All.ToList().FindIndex(k => k.Name == shown.Name);
        _settingSet = false;
        _setWords.Text = SetWords(shown) + (_setSaid is null ? "" : " " + _setSaid);
        var reset = table.KeySet.IsSwarfsOwn ? "Reset to Swarf's own" : $"Reset to the set (as in {table.KeySet.Program})";
        _resetAll.Content = reset;
        Avalonia.Automation.AutomationProperties.SetName(_resetAll, reset);

        _setQuestion.Children.Clear();
        if (_asking is { } stale && stale.From != table.Set)
        {
            _asking = null;
        }

        if (_asking is { } asking)
        {
            var question = Ui.Text($"{Asked(asking.Set)} give keys your own keep out:", Tokens.TextSmall, Tokens.Warning);
            question.TextWrapping = TextWrapping.Wrap;
            question.Name = "KeyKeyClashes";
            _setQuestion.Children.Add(question);
            foreach (var clash in asking.Clashes)
            {
                var row = clash.Row;
                var where = row.Context == KeyContext.Everywhere ? "" : $" ({KeyTable.Said(row.Context)})";
                var from = row.Source == KeySource.Set ? $"as in {asking.Set.Program}" : "Swarf's own";
                var yours = (clash.Holder, clash.Removed) switch
                {
                    ({ } holder, true) => $"you took it from {Title(row.Command)} and gave it to {Title(holder)}",
                    ({ } holder, false) => $"yours gives it to {Title(holder)}",
                    _ => $"you took it from {Title(row.Command)}",
                };
                var words = $"{Key(row.Chord)}{where}: {Title(row.Command)}, {from}; {yours}.";
                if (asking.OneByOne is { } chosen)
                {
                    var use = $"Use {Theirs(asking.Set)}";
                    var box = new CheckBox { Content = $"{words} {use}", IsChecked = chosen.Contains(clash) }.Named($"{use} {row.Chord.Text}");
                    box.IsCheckedChanged += (_, _) =>
                    {
                        if (box.IsChecked == true)
                        {
                            chosen.Add(clash);
                        }
                        else
                        {
                            chosen.Remove(clash);
                        }
                    };
                    _setQuestion.Children.Add(box);
                }
                else
                {
                    var line = Ui.Text("• " + words, Tokens.TextSmall, Tokens.Warning);
                    line.TextWrapping = TextWrapping.Wrap;
                    _setQuestion.Children.Add(line);
                }
            }

            var buttons = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceXs, LineSpacing = Tokens.SpaceXs };
            if (asking.OneByOne is { } picked)
            {
                buttons.Children.Add(Ui.Button("Done", () => Answer(picked.Contains), accent: true).Named("Done choosing one by one"));
            }
            else
            {
                buttons.Children.Add(Ui.Button("Keep mine", () => Answer(_ => false), accent: true).Named("Keep mine"));
                buttons.Children.Add(Ui.Button($"Use {Theirs(asking.Set)}", () => Answer(_ => true)).Named($"Use {Theirs(asking.Set)}"));
                buttons.Children.Add(Ui.Button("Choose one by one", () =>
                {
                    _asking = asking with { OneByOne = [] };
                    Show();
                }).Named("Choose one by one"));
            }

            buttons.Children.Add(Ui.Button("Leave the keys as they were", () =>
            {
                _asking = null;
                Show();
            }).Named("Leave the keys as they were"));
            _setQuestion.Children.Add(buttons);
        }

        _resetQuestion.Children.Clear();
        if (_resetting)
        {
            // Counted by command, and only where the keys in force differ (N1); a change that does nothing here is said
            // apart, as Reset forgets it too.
            var (differing, asideOnly, elsewhere) = table.ChangedCommands();
            var count = differing.Count + asideOnly.Count + elsewhere.Count;
            var to = table.KeySet.IsSwarfsOwn ? "Swarf's own keys" : $"the keys as in {table.KeySet.Program}";
            var also = new List<string>();
            if (asideOnly.Count > 0)
            {
                also.Add($"{Commands(asideOnly.Count)} with a key of yours that can't act here, kept for where it can");
            }

            if (elsewhere.Count > 0)
            {
                also.Add($"{Commands(elsewhere.Count)} whose change does nothing with these keys, kept for another set");
            }

            var question = differing.Count > 0
                ? $"Forget your own keys for {Commands(differing.Count)} and use {to}?{(also.Count > 0 ? $" Forgotten too: {string.Join("; ", also)}." : "")}"
                : $"Your own keys change nothing here: these are {to} already. Forget them anyway ({string.Join("; ", also)})?";
            var ask = Ui.Text(count == 0 ? $"None of your own keys is kept: these are {to} already." : question, Tokens.TextSmall, Tokens.Warning);
            ask.TextWrapping = TextWrapping.Wrap;
            ask.Name = "KeysResetAsk";
            _resetQuestion.Children.Add(ask);
            var buttons = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceXs, LineSpacing = Tokens.SpaceXs };
            if (count > 0)
            {
                buttons.Children.Add(Ui.Button("Reset", () =>
                {
                    Act(() =>
                    {
                        _resetting = false;
                        _keep(_table().ResetAll());
                        _said = null;
                    });
                }, accent: true).Named("Reset, forgetting your own keys"));
            }

            buttons.Children.Add(Ui.Button(count > 0 ? "Keep them" : "Close", () =>
            {
                _resetting = false;
                Show();
            }).Named(count > 0 ? "Keep your own keys" : "Close the reset"));
            _resetQuestion.Children.Add(buttons);
        }
    }

    // What a set does, from its rows: the keys it gives, and the commands left with no key in a context.
    private string SetWords(KeySet set)
    {
        if (set.IsSwarfsOwn)
        {
            return "Swarf's own keys are the ones most common among other CAD programs. A program's set changes only the keys where it differs.";
        }

        var table = _table().WithSet(set);
        var parts = new List<string>();
        foreach (var context in new[] { KeyContext.Everywhere, KeyContext.View, KeyContext.Sketching, KeyContext.Pointer })
        {
            var rows = set.Rows.Where(r => r.Context == context).ToList();
            if (rows.Count > 0)
            {
                var where = context == KeyContext.Everywhere ? "everywhere" : $"in {KeyTable.Said(context)}";
                parts.Add($"{where}, " + string.Join(", ", rows.Select(r => $"{Key(r.Chord)} {Title(r.Command)}")));
            }
        }

        var keyless = table.GivenAway.Select(g => g.Lost).Where(l => !l.Quiet && !table.SetRows.Any(r => r.Command == l.Command && r.Context == l.Context && !r.Quiet))
                           .Select(l => Title(l.Command)).Distinct().ToList();
        return $"As in {set.Program}: {string.Join("; ", parts)}." + (keyless.Count == 0 ? "" : $" Then with no key of its own: {string.Join(", ", keyless)}.") +
               " Every other key is Swarf's own.";
    }

    private void Show()
    {
        Rebuilds++;
        ShowSet(_table());
        _rows.Children.Clear();
        var items = _items();
        var table = _table();
        var search = _search.Text?.Trim() ?? "";
        // A toggle's two states follow its key: shown once, as the toggle (KeyTable.Follows).
        var shown = items.Where(i => i.CommandId is { } id && !KeyTable.Follows.ContainsKey(id)).GroupBy(i => i.CommandId).Select(g => g.First())
                         .Where(i => search.Length == 0 || PaletteSearch.Find([i], search).Found.Count > 0)
                         .ToList();
        foreach (var item in shown)
        {
            _rows.Children.Add(Row(item, table));
        }

        if (shown.Count == 0)
        {
            _rows.Children.Add(Ui.Text($"No command matches “{search}”.", Tokens.TextSmall, Tokens.Muted));
        }

        _orphans.Children.Clear();
        Aside(table);
        var ids = items.Select(i => i.CommandId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        foreach (var command in table.Orphans(c => ids.Contains(c) || SwarfKeys.Commands.Contains(c)).Select(o => o.Command).Distinct())
        {
            // Wrong must be loud: a key kept for a command this Swarf hasn't got is listed, not dropped quietly.
            var keys = string.Join(" or ", table.Of(command).Select(r => Key(r.Chord)));
            var line = Ui.Text($"{(keys.Length > 0 ? keys : "No key")} is kept for “{command}”, which Swarf hasn't got (renamed or gone): it does nothing.",
                               Tokens.TextSmall, Tokens.Warning);
            line.TextWrapping = TextWrapping.Wrap;
            var forget = Ui.Button("Forget it", () =>
            {
                Act(() => _keep(_table().Forget(command)));
            }).Named($"Forget it: the key kept for {command}");
            _orphans.Children.Add(new StackPanel { Spacing = Tokens.SpaceXs, Children = { line, forget } });
        }
    }

    // What isn't in force, each said (wrong must be loud): keys that couldn't be read at all, set aside untouched; changes
    // kept as written that this Swarf can't read; keys of the maker's refused here or given twice (D6); and the set's keys
    // a key of the maker's took (D8).
    private void Aside(KeyTable table)
    {
        void Line(string words, string? button = null, Action? act = null)
        {
            var line = Ui.Text(words, Tokens.TextSmall, Tokens.Warning);
            line.TextWrapping = TextWrapping.Wrap;
            line.Name = "KeysAside";
            var panel = new StackPanel { Spacing = Tokens.SpaceXs, Children = { line } };
            if (button is not null)
            {
                panel.Children.Add(Ui.Button(button, () => Act(act!)).Named(button));
            }

            _orphans.Children.Add(panel);
        }

        if (_unread() is { } unread)
        {
            Line($"Keys kept on this machine that couldn't be read are set aside, untouched ({unread.Length} characters): they do nothing.",
                 "Forget the keys that couldn't be read", _forgetUnread);
        }

        foreach (var (kept, n) in table.Unread.Select((u, n) => (u, n + 1)))
        {
            // Forget forgets that one change, never the others beside it.
            Line($"A change of your keys couldn't be read ({kept.Why}): it's kept as it was, and does nothing here.",
                 $"Forget change {n} that couldn't be read", () => _keep(_table().ForgetUnread(kept)));
        }

        foreach (var a in table.Aside)
        {
            // The context is left out where the command's name says it already ("… in the view").
            var where = Title(a.Command).EndsWith(KeyTable.Said(a.Context), StringComparison.Ordinal) ? "" : $" in {KeyTable.Said(a.Context)}";
            Line($"{Key(a.Chord)}, your key for {Title(a.Command)}{where}, isn't used here: {a.Why}. It's kept, for where it can be. " +
                 $"Instead: {Instead(a)}.");
        }

        // The set's keys this head or platform refuses (D6): the set still loads, and each says another way in.
        foreach (var a in table.SetAside)
        {
            Line($"{Key(a.Chord)}, {table.KeySet.Said} for {Title(a.Command)}, can't act here: {a.Why}. Instead: {Instead(a)}.");
        }

        foreach (var d in table.Displaced)
        {
            Line($"{Key(d.Chord)} was {Title(d.Command)}'s in {KeyTable.Said(d.Context)}: your own key for another command takes it.");
        }
    }

    // A key as the row shows it: the key (a punctuation key not yet pressed here named as a US keyboard names it, and
    // saying so), where it acts, where it comes from, and whether it is fixed.
    private string Described(KeyRow row)
    {
        var where = row.Context == KeyContext.Everywhere ? "" : $", {KeyTable.Said(row.Context)}";
        // Your own is always said; Swarf's own and the set's only while a set is chosen, where they differ (D2).
        var from = row.Source == KeySource.Mine
            ? _table().KeptNow.Any(k => k.Holder == row.Command && k.Chord == row.Chord && k.Context == row.Context) ? $", your own, kept over {Over(_table().KeySet)}" : ", your own"
            : _table().KeySet.IsSwarfsOwn ? ""
            : row.Source == KeySource.Set ? $", {_table().KeySet.Said}" : ", Swarf's own";
        var fixedKey = _table().IsFixed(row) ? ", fixed" : "";
        return $"{Key(row.Chord)}{where}{from}{fixedKey}";
    }

    // What a key the maker keeps is kept over: the set's, or Swarf's own.
    private static string Over(KeySet set) => set.IsSwarfsOwn ? "Swarf's own" : "the set's";

    private static string Commands(int n) => $"{n} command{(n == 1 ? "" : "s")}";

    private Control Row(PaletteItem item, KeyTable table)
    {
        var command = item.CommandId!;
        var rows = table.Of(command);
        // Something to put back only where the maker changed this command's own keys, and that change does something here:
        // its keys in force differ from the set's, or a key of its is set aside here (N1). A command whose key another
        // took (the maker gave F elsewhere) has nothing of its own to put back: the key is the other command's change.
        var followed = KeyTable.Follows.GetValueOrDefault(command) ?? command;
        var changed = table.Changes.Any(c => c.Command == followed) && (table.Differs(command) || table.Aside.Any(a => a.Command == followed));

        var title = Ui.Text(item.Title);
        title.TextWrapping = TextWrapping.Wrap;
        // A variant kept only so a held modifier isn't refused (Shift+Esc) is left out, as the palette leaves it out.
        // No key because the head never lets Swarf's own reach the page (Ctrl+N in a browser): said, with why.
        var never = rows.Count == 0 ? table.NeverHere(command) : [];
        var none = never.Count == 0 ? "No key" : $"No key here: {string.Join("; ", never.Select(n => $"{Key(n.Chord)} {n.Why[(n.Why.IndexOf(" is ", StringComparison.Ordinal) + 1)..]}"))}. It's in the palette.";
        var key = Ui.Text(rows.Count == 0 ? none : string.Join("; ", rows.Where(r => !r.Quiet).Select(Described)), Tokens.TextSmall, changed ? Tokens.Accent : Tokens.Muted);
        key.Name = "KeysShown";
        key.TextWrapping = TextWrapping.Wrap;
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceXs, LineSpacing = Tokens.SpaceXs };
        // Every command can be given another key, or have its keys changed: its fixed keys stay its own, shown as fixed,
        // with why as their tip, and can't be taken away.
        foreach (var fixedRow in rows.Where(r => !r.Quiet && table.IsFixed(r)).GroupBy(r => r.Chord).Select(g => g.First()))
        {
            buttons.Children.Add(Ui.Text($"{Key(fixedRow.Chord)} fixed", Tokens.TextSmall, Tokens.Muted)
                                   .Tooltip(KeyTable.Fixed(fixedRow.Chord, fixedRow.Context, table.Place.Head, table.Place.Platform)));
        }

        {
            var capturing = _capturing is { } c && c.Command == command;
            buttons.Children.Add(Ui.Button(capturing && !_capturing!.Value.Add ? "Press a key…" : "Change", () => Change(command)).Named($"Change {item.Title}'s key"));
            buttons.Children.Add(Ui.Button(capturing && _capturing!.Value.Add ? "Press a key…" : "Add a key", () => Add(command)).Named($"Add a key to {item.Title}"));
            // Each named by its place among the command's keys and where it acts, never by the key itself: a key's name read
            // aloud is noise (C26), and the same key may be the command's in two contexts.
            foreach (var (row, n) in rows.Where(r => !r.Quiet && !table.IsFixed(r)).Select((r, n) => (r, n + 1)))
            {
                buttons.Children.Add(Ui.Button($"Take away {Key(row.Chord)}", () =>
                {
                    Cancel();
                    Act(() =>
                    {
                        _keep(_table().Without(command, row.Context, row.Chord));
                        _said = (command, $"{Key(row.Chord)} taken away.", false);
                    });
                }).Named($"Take away {item.Title}'s key {n}, {KeyTable.Said(row.Context)}"));
            }

            if (changed)
            {
                buttons.Children.Add(Ui.Button("Put back", () =>
                {
                    Cancel();
                    Act(() =>
                    {
                        _keep(_table().Reset(command));
                        _said = (command, $"Back to {(_table().SetKeys(command, _labels) is { } d ? Ui.Keys(d) : "no key")}.", false);
                    });
                }).Named($"Put back {item.Title}'s key"));
            }
        }

        var block = new StackPanel { Spacing = 2, Children = { title, key, buttons }, Name = $"KeysRow.{command}" };
        // A key of Swarf's own the set gives another command is said where it went, so it isn't lost in silence.
        foreach (var given in table.GivenAway.Where(g => g.Lost.Command == (KeyTable.Follows.GetValueOrDefault(command) ?? command) && !g.Lost.Quiet))
        {
            var went = Ui.Text($"{Key(given.Lost.Chord)} is {Title(given.Taker.Command)}'s, {table.KeySet.Said} ({KeyTable.Said(given.Lost.Context)}).",
                               Tokens.TextSmall, Tokens.Muted);
            went.TextWrapping = TextWrapping.Wrap;
            went.Name = "KeysGivenAway";
            block.Children.Insert(2, went);
        }

        // A key of the layer below the maker keeps out, answered Keep mine (N2): said under its command, so a remembered
        // answer is never silent.
        foreach (var kept in table.KeptNow.Where(k => k.Command == (KeyTable.Follows.GetValueOrDefault(command) ?? command)))
        {
            var whose = kept.Holder is { } holder ? $"your own key gives it to {Title(holder)}" : "you took it away";
            var line = Ui.Text($"{Key(kept.Chord)} ({KeyTable.Said(kept.Context)}) would be this command's, {table.KeySet.Said}: {whose}, kept over {Over(table.KeySet)}.",
                               Tokens.TextSmall, Tokens.Muted);
            line.TextWrapping = TextWrapping.Wrap;
            line.Name = "KeysKeptOver";
            block.Children.Insert(2, line);
        }

        // A key of the set's in a narrower context hides this command's there: said, with where it still acts.
        foreach (var hidden in table.Hidden.Where(h => h.Hidden.Command == (KeyTable.Follows.GetValueOrDefault(command) ?? command) && !h.Hidden.Quiet))
        {
            var hiding = Key(hidden.By.Chord);
            var by = Title(hidden.By.Command);
            var words = hidden.By.Context switch
            {
                KeyContext.Sketching => $"In sketch mode {hiding} is {by}'s, {table.KeySet.Said}; outside sketch mode it stays this command's.",
                KeyContext.Pointer => $"While the keyboard pointer is out {hiding} is {by}'s, {table.KeySet.Said}; otherwise it stays this command's.",
                _ when KeyTable.OnlyInTheView(hidden.By.Chord) => $"With the 3D view focused {hiding} is {by}'s, {table.KeySet.Said}; elsewhere it stays this command's.",
                _ => $"With the view or the graph focused {hiding} is {by}'s, {table.KeySet.Said}; elsewhere it stays this command's.",
            };
            var line = Ui.Text(words, Tokens.TextSmall, Tokens.Muted);
            line.TextWrapping = TextWrapping.Wrap;
            line.Name = "KeysHidden";
            block.Children.Insert(2, line);
        }

        if (_said is { } said && said.Command == command)
        {
            var words = Ui.Text(said.Words, Tokens.TextSmall, said.Problem ? Tokens.Warning : Tokens.Muted);
            words.TextWrapping = TextWrapping.Wrap;
            words.Name = "KeysSaid";
            block.Children.Add(words);
            if (_clash is { } clash && clash.Command == command)
            {
                block.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs,
                    Children =
                    {
                        Ui.Button("Give it to this", () => Keep(clash.Command, clash.Chord, clash.Context, clash.Add), accent: true)
                          .Named($"Give the key to {item.Title}"),
                        Ui.Button("Keep it where it is", () =>
                        {
                            _clash = null;
                            _said = (command, "Left as it was.", false);
                            Show();
                        }).Named($"Keep the key for {Title(clash.Holder.Command)}"),
                    },
                });
            }
        }

        return block;
    }

    private void ShowNavigation()
    {
        _steering = true;
        var now = _navigation();
        _preset.SelectedIndex = Math.Max(0, Navigation.All.ToList().FindIndex(n => n.Key == now.Preset.Key));
        _presetWords.Text = now.Preset.Description(now.LeftOrbits, _mac);
        _toPointer.IsChecked = now.ZoomToPointer;
        _reverse.IsChecked = now.ReverseZoom;
        _trackpad.IsChecked = now.Trackpad;
        _leftOrbits.IsChecked = now.LeftOrbits;
        _steering = false;
    }

    private void Steer(Func<NavigationSettings, NavigationSettings> change)
    {
        if (_steering)
        {
            return;
        }

        var now = change(_navigation());
        Act(() => _steer(now));
        _presetWords.Text = now.Preset.Description(now.LeftOrbits, _mac);
    }

    // One action of the page's own, rebuilt once: the window's Refresh, which keeping a table or a way of moving the view
    // calls from inside, waits for the action to end, so the page is shown once, after its own words (what it says under
    // a row) are set, rather than once with the old words and again with the new.
    private void Act(Action change)
    {
        _acting++;
        try
        {
            change();
        }
        finally
        {
            _acting--;
        }

        if (_acting == 0)
        {
            if (_refreshAsked)
            {
                _refreshAsked = false;
                ShowNavigation();
            }

            Show();
        }
    }

    /// <summary>
    /// Shows the keys and the navigation another Swarf window kept, which this window has taken up (C15): what the page
    /// was asking or saying about the keys it had (a set's clashes, a clash of a key pressed, Reset's question, what was
    /// said under a row or the set) no longer holds, and goes; a key being pressed for a command is still waited for. Shown
    /// once.
    /// </summary>
    public void Adopted()
    {
        _asking = null;
        _clash = null;
        _resetting = false;
        _setSaid = null;
        if (_capturing is null)
        {
            _said = null;
        }

        Refresh();
    }

    /// <summary>Shows the navigation and the keys in force again: the window calls it whenever either changes, from
    /// anywhere (the first-run question answered while the page is open), so the page never shows, nor puts back, an
    /// older choice.</summary>
    public void Refresh()
    {
        if (_acting > 0)
        {
            _refreshAsked = true;
            return;
        }

        ShowNavigation();
        Show();
    }
}
