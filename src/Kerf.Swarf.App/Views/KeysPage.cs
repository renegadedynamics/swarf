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
/// the wheel's choices); which keys Swarf's are as (Keys as in…, Swarf's own the only set yet); the Single-letter keys
/// switch; and every command's keys, found by a search, each key with where it acts and where it comes from, changed,
/// added or taken away by pressing a key, a clash shown and resolved by the maker, one command's or every key put back.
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

    // Whether the keys are a Mac's, so the words name Cmd and Option.
    private readonly bool _mac;
    private bool _steering;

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
        _preset.SelectionChanged += (_, _) => Steer();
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
        foreach (var box in new[] { _toPointer, _reverse, _trackpad, _leftOrbits })
        {
            box.IsCheckedChanged += (_, _) => Steer();
        }

        // Keys as in…: the middle layer (D1, D8). Only Swarf's own exists yet; the other programs' sets come later.
        var set = new ComboBox
        {
            ItemsSource = new[] { "Swarf's own" }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch, Name = "KeySet",
        }.Named("Keys as in");
        var setWords = Ui.Text("Swarf's own keys are the ones most common among other CAD programs. Sets that follow one program's keys come later.",
                               Tokens.TextSmall, Tokens.Muted);
        setWords.TextWrapping = TextWrapping.Wrap;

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
                _keep(_table().WithSingleLetters(_letters.IsChecked == true));
                Show();
            }
        };

        _search = new TextBox { PlaceholderText = "Find a command", Name = "KeysSearch" }.Named("Find a command's key");
        _search.TextChanged += (_, _) => Show();
        var resetAll = Ui.Button("Put back every key", () =>
        {
            Cancel();
            _keep(_table().ResetAll());
            _said = null;
            Show();
        });
        resetAll.Name = "KeysResetAll";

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
                    set, setWords, _letters,
                    _search, _rows, _orphans, resetAll, limits,
                },
            },
        };
        Name = "KeysPage";
        // Nothing here is about the node: the node's keys do nothing to it with the focus on the page (Ui.Kinds).
        this.ViewOnly();
        ShowNavigation();
        Show();
    }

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
        _clash = null;
        _keep(_table().Give(command, context, chord, add));
        var where = context == KeyTable.Home(command) ? "" : $" It acts in {KeyTable.Said(context)} only, as a key of one character does.";
        var shadow = _table().Shadowing(chord, context, command, Title);
        _said = (command, $"{Key(chord)} now.{where}{(shadow is null ? "" : $" {shadow}")}", false);
        Show();
    }

    private void Cancel()
    {
        _capturing = null;
        _clash = null;
    }

    private string Title(string command) => _items().FirstOrDefault(i => i.CommandId == command)?.Title ?? command;

    private string Key(KeyChord chord) => Ui.Keys(chord.Label(_labels));

    private void Show()
    {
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
                _keep(_table().Forget(command));
                Show();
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
                panel.Children.Add(Ui.Button(button, () =>
                {
                    act!();
                    Show();
                }).Named(button));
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
            Line($"{Key(a.Chord)}, your key for {Title(a.Command)} in {KeyTable.Said(a.Context)}, isn't used here: {a.Why}. It's kept, for where it can be.");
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
        var from = row.Source == KeySource.Mine ? ", your own" : "";
        var fixedKey = _table().IsFixed(row) ? ", fixed" : "";
        return $"{Key(row.Chord)}{where}{from}{fixedKey}";
    }

    private Control Row(PaletteItem item, KeyTable table)
    {
        var command = item.CommandId!;
        var rows = table.Of(command);
        var changed = table.Changes.Any(c => c.Command == (KeyTable.Follows.GetValueOrDefault(command) ?? command));

        var title = Ui.Text(item.Title);
        title.TextWrapping = TextWrapping.Wrap;
        // A variant kept only so a held modifier isn't refused (Shift+Esc) is left out, as the palette leaves it out.
        var key = Ui.Text(rows.Count == 0 ? "No key" : string.Join("; ", rows.Where(r => !r.Quiet).Select(Described)), Tokens.TextSmall, changed ? Tokens.Accent : Tokens.Muted);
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
                    _keep(_table().Without(command, row.Context, row.Chord));
                    _said = (command, $"{Key(row.Chord)} taken away.", false);
                    Show();
                }).Named($"Take away {item.Title}'s key {n}, {KeyTable.Said(row.Context)}"));
            }

            if (changed)
            {
                buttons.Children.Add(Ui.Button("Put back", () =>
                {
                    Cancel();
                    _keep(_table().Reset(command));
                    _said = (command, $"Back to {(KeyTable.Own(command, _labels) is { } d ? Ui.Keys(d) : "no key")}.", false);
                    Show();
                }).Named($"Put back {item.Title}'s key"));
            }
        }

        var block = new StackPanel { Spacing = 2, Children = { title, key, buttons }, Name = $"KeysRow.{command}" };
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

    private void Steer()
    {
        if (_steering)
        {
            return;
        }

        var preset = Navigation.All[Math.Clamp(_preset.SelectedIndex, 0, Navigation.All.Count - 1)];
        _steer(new NavigationSettings(preset, _reverse.IsChecked == true, _toPointer.IsChecked == true, _trackpad.IsChecked == true, _leftOrbits.IsChecked == true));
        _presetWords.Text = preset.Description(_leftOrbits.IsChecked == true, _mac);
    }
}
