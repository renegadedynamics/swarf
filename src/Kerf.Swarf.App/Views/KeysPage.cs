using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The keys and navigation page (C15, proposed): how the mouse and the touchpad move the view (a preset, and the wheel's
/// choices), and every palette command's key, found by a search, changed by pressing the new key, a clash shown and
/// resolved by the maker, one or every key put back. What it changes is the machine's preferences, never the document.
/// In the sidebar, as the welcome is: in the browser the view's canvas would cover anything drawn over it.
/// </summary>
public sealed class KeysPage : UserControl
{
    private readonly Func<IReadOnlyList<PaletteItem>> _items;
    private readonly Func<KeyTable> _table;
    private readonly Action<KeyTable> _keep;
    private readonly Func<NavigationSettings> _navigation;
    private readonly Action<NavigationSettings> _steer;
    private readonly TextBox _search;
    private readonly StackPanel _rows = new() { Spacing = 2, Name = "KeysRows" };
    private readonly StackPanel _orphans = new() { Spacing = Tokens.SpaceXs };
    private readonly ComboBox _preset;
    private readonly TextBlock _presetWords;
    private readonly CheckBox _toPointer, _reverse, _scrollPans;
    private bool _steering;

    // The command whose key is being changed: the next key pressed is its new one.
    private string? _capturing;

    // A clash waiting for the maker: the command, the key it was given, and who holds it.
    private (string Command, KeyChord Chord, PaletteItem Holder)? _clash;

    // What the page says about the last change, under the row it was for.
    private (string Command, string Words, bool Problem)? _said;

    /// <param name="items">The palette's commands, with their keys now.</param>
    /// <param name="table">The key table now.</param>
    /// <param name="keep">Keeps a changed table (in the preferences) and uses it.</param>
    /// <param name="navigation">How the view moves now.</param>
    /// <param name="steer">Keeps a changed way of moving the view, and uses it.</param>
    /// <param name="close">Closes the page.</param>
    public KeysPage(Func<IReadOnlyList<PaletteItem>> items, Func<KeyTable> table, Action<KeyTable> keep, Func<NavigationSettings> navigation,
        Action<NavigationSettings> steer, Action close)
    {
        (_items, _table, _keep, _navigation, _steer) = (items, table, keep, navigation, steer);
        var heading = Ui.Text("Keys and navigation", Tokens.TextTitle, weight: FontWeight.SemiBold);
        heading.VerticalAlignment = VerticalAlignment.Center;
        var shut = Ui.IconButton(Icons.X, "Close keys and navigation", close, "KeysClose");
        DockPanel.SetDock(shut, Dock.Right);

        _preset = new ComboBox
        {
            ItemsSource = Navigation.All.Select(n => n.Name).ToList(), HorizontalAlignment = HorizontalAlignment.Stretch, Name = "NavigationPreset",
        }.Named("How the mouse moves the view");
        _preset.SelectionChanged += (_, _) => Steer();
        _presetWords = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
        _presetWords.TextWrapping = TextWrapping.Wrap;
        _presetWords.Name = "NavigationWords";
        _toPointer = new CheckBox { Content = "The wheel zooms towards the pointer (else the view's middle)", Name = "ZoomToPointer" };
        _reverse = new CheckBox { Content = "The wheel zooms the other way", Name = "ZoomReversed" };
        _scrollPans = new CheckBox { Content = "Scrolling pans the view, for a touchpad: two fingers pan, a pinch zooms. A mouse's wheel then pans too", Name = "ScrollPans" };
        foreach (var box in new[] { _toPointer, _reverse, _scrollPans })
        {
            box.IsCheckedChanged += (_, _) => Steer();
        }

        _search = new TextBox { PlaceholderText = "Find a command", Name = "KeysSearch" }.Named("Find a command's key");
        _search.TextChanged += (_, _) => Show();
        var resetAll = Ui.Button("Put back every key", () =>
        {
            Cancel();
            _keep(KeyTable.Defaults);
            _said = null;
            Show();
        });
        resetAll.Name = "KeysResetAll";

        var limits = Ui.Text("A key can't be given to a command where it has a settled meaning: Esc, Tab, Enter, Space, the arrows, Home, End, " +
                             "Page Up and Down, Delete and Backspace, F1 and F2, the Menu key and Shift+F10, a text box's editing keys (undo, redo, " +
                             "cut, copy, paste, select all), the window's own (Ctrl+K, Ctrl+N, Ctrl+O, Ctrl+S) and the system's and the browsers'. " +
                             "A box you're typing in keeps its letters whatever they're given to, and in sketch mode its tools' letters come first.",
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
                    Ui.Text("Moving round the view", weight: FontWeight.SemiBold),
                    _preset, _presetWords, _toPointer, _reverse, _scrollPans,
                    Ui.Text("Keys", weight: FontWeight.SemiBold),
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

    /// <summary>Starts changing a command's key (as its Change button does): the next key pressed is its new one.</summary>
    public void Change(string command)
    {
        _capturing = command;
        _clash = null;
        _said = (command, "Press the new key, with Ctrl, Shift or Alt if you like (Cmd and Option on a Mac); Esc leaves it as it was.", false);
        Show();
    }

    /// <summary>Takes the key pressed while a key is being changed: Esc leaves it; a key alone (Shift held, say) waits for
    /// the rest; a key that can't be given says why; one another command has asks first; any other is given.</summary>
    public void Take(KeyEventArgs e)
    {
        if (_capturing is not { } command)
        {
            return;
        }

        e.Handled = true;
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            Cancel();
            _said = (command, "Left as it was.", false);
            Show();
            return;
        }

        if (KeyChord.Of(e) is not { } chord)
        {
            return; // a modifier on its own: the key is still to come
        }

        Give(command, chord);
    }

    /// <summary>Gives <paramref name="command"/> the key <paramref name="chord"/>, as pressing it while changing does.</summary>
    public void Give(string command, KeyChord chord)
    {
        _capturing = null;
        if (KeyTable.Fixed(chord) is { } refused)
        {
            _said = (command, $"Not given: {refused}.", true);
            Show();
            Announcer.Say(this, _said.Value.Words); // a refusal is heard, once, as one under a box is
            return;
        }

        var items = _items();
        if (KeyTable.Holder(items, chord, except: command) is { } holder)
        {
            _clash = (command, chord, holder);
            _said = (command, $"{Ui.Keys(chord.Text)} is {holder.Title}'s now. Give it to this command (and {holder.Title} has no key), or keep it where it is?", true);
            Show();
            Announcer.Say(this, _said.Value.Words); // a question is heard, once
            return;
        }

        Keep(command, chord);
    }

    // The new key kept, said with what sketch mode does with it, if anything.
    private void Keep(string command, KeyChord? chord)
    {
        _clash = null;
        _keep(_table().With(_items(), command, chord));
        var sketch = chord is null ? null : KeyTable.InSketchMode(chord);
        _said = (command, chord is null ? "No key now." : $"{Ui.Keys(chord.Text)} now.{(sketch is null ? "" : $" Outside sketch mode: {sketch}.")}", false);
        Show();
    }

    private void Cancel()
    {
        _capturing = null;
        _clash = null;
    }

    private void Show()
    {
        _rows.Children.Clear();
        var items = _items();
        var table = _table();
        var search = _search.Text?.Trim() ?? "";
        // A toggle's two states follow its key: shown once, as the toggle (KeyTable.Follows).
        var shown = items.Where(i => !KeyTable.Follows.ContainsKey(i.Key)).GroupBy(i => i.Key).Select(g => g.First())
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
        foreach (var (command, chord) in table.Orphans(items))
        {
            // Wrong must be loud: a key kept for a command this Swarf hasn't got is listed, not dropped quietly.
            var line = Ui.Text($"{Ui.Keys(chord?.Text ?? "No key")} is kept for “{command}”, which Swarf hasn't got (renamed or gone): it does nothing.",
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

    private Control Row(PaletteItem item, KeyTable table)
    {
        var keys = item.Shortcut is { } shortcut ? Ui.Keys(shortcut) : "No key";
        var changed = table.Mine.ContainsKey(item.Key);
        var fixedWhy = KeyChord.All(item.Default).Select(KeyTable.Fixed).FirstOrDefault(w => w is not null);
        var title = Ui.Text(item.Title);
        title.TextWrapping = TextWrapping.Wrap;
        var key = Ui.Text(keys, Tokens.TextSmall, changed ? Tokens.Accent : Tokens.Muted);
        key.Name = "KeysShown";
        key.VerticalAlignment = VerticalAlignment.Center;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs };
        if (fixedWhy is not null)
        {
            // A command whose key has a settled meaning keeps it, and says why.
            buttons.Children.Add(Ui.Text("fixed", Tokens.TextSmall, Tokens.Muted).Tooltip(fixedWhy));
        }
        else
        {
            buttons.Children.Add(Ui.Button(_capturing == item.Key ? "Press a key…" : "Change", () => Change(item.Key)).Named($"Change {item.Title}'s key"));
            if (changed)
            {
                buttons.Children.Add(Ui.Button("Put back", () =>
                {
                    Cancel();
                    _keep(_table().Reset(item.Key));
                    _said = (item.Key, $"Back to {(KeyTable.Default(item) is { } d ? Ui.Keys(d) : "no key")}.", false);
                    Show();
                }).Named($"Put back {item.Title}'s key"));
            }

            if (item.Shortcut is not null)
            {
                buttons.Children.Add(Ui.Button("No key", () => Keep(item.Key, null)).Named($"No key for {item.Title}"));
            }
        }

        var line = new DockPanel { Children = { buttons.Also(b => DockPanel.SetDock(b, Dock.Right)), key.Also(k => { DockPanel.SetDock(k, Dock.Right); k.Margin = new Thickness(Tokens.SpaceS, 0); }), title } };
        var row = new StackPanel { Spacing = 2, Children = { line }, Name = $"KeysRow.{item.Key}" };
        if (_said is { } said && said.Command == item.Key)
        {
            var words = Ui.Text(said.Words, Tokens.TextSmall, said.Problem ? Tokens.Warning : Tokens.Muted);
            words.TextWrapping = TextWrapping.Wrap;
            words.Name = "KeysSaid";
            row.Children.Add(words);
            if (_clash is { } clash && clash.Command == item.Key)
            {
                row.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs,
                    Children =
                    {
                        Ui.Button("Give it to this", () => Keep(clash.Command, clash.Chord), accent: true).Named($"Give {Ui.Keys(clash.Chord.Text)} to {item.Title}"),
                        Ui.Button("Keep it where it is", () =>
                        {
                            _clash = null;
                            _said = (item.Key, "Left as it was.", false);
                            Show();
                        }).Named($"Keep {Ui.Keys(clash.Chord.Text)} for {clash.Holder.Title}"),
                    },
                });
            }

        }

        return row;
    }

    private void ShowNavigation()
    {
        _steering = true;
        var now = _navigation();
        _preset.SelectedIndex = Math.Max(0, Navigation.All.ToList().FindIndex(n => n.Key == now.Preset.Key));
        _presetWords.Text = now.Preset.Description;
        _toPointer.IsChecked = now.ZoomToPointer;
        _reverse.IsChecked = now.ReverseZoom;
        _scrollPans.IsChecked = now.ScrollPans;
        _steering = false;
    }

    private void Steer()
    {
        if (_steering)
        {
            return;
        }

        var preset = Navigation.All[Math.Clamp(_preset.SelectedIndex, 0, Navigation.All.Count - 1)];
        _steer(new NavigationSettings(preset, _reverse.IsChecked == true, _toPointer.IsChecked == true, _scrollPans.IsChecked == true));
        _presetWords.Text = preset.Description;
    }
}
