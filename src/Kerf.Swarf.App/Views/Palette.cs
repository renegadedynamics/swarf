using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>One thing the palette can do: add a node of an operation, or run a command. The description, if any, shows
/// under the list while the item is highlighted (an operation's own documentation), so a maker can tell what it does
/// before adding it. The id is an operation's; a command, which has none, is known by its title. The command is its stable
/// id where it isn't an operation (<see cref="SwarfKeys.Commands"/>): what a key is kept against, so a title can be
/// reworded without losing a key (C15, D1).</summary>
public sealed record PaletteItem(string Title, string Detail, string Icon, Action Run, string? Shortcut = null, string? Description = null, string? Id = null,
                                 string? Command = null)
{
    /// <summary>What the synonyms, the absences, the recently used and the maker's keys know the item by: its operation's
    /// id, or its title.</summary>
    public string Key => Id ?? Title;

    /// <summary>Why it can't be done now, in the maker's words, or null where it can: worked out with the item, from the
    /// state it was made for, so the palette, every menu and a key say the same reason (the command's one shape).</summary>
    public string? Unavailable
    {
        get => _asked?.Value ?? _unavailable;
        init => _unavailable = value;
    }

    /// <summary>Asks the command itself why it can't be done now (its own refusal for the state the item was made for),
    /// worked out only when wanted, once: so a reason is never a restatement that could drift from what the command does.</summary>
    public Func<string?> Asks
    {
        init => _asked = new Lazy<string?>(value);
    }

    private readonly string? _unavailable;
    private readonly Lazy<string?>? _asked;

    /// <summary>Its keys as Swarf gives them, before the maker's changes (<see cref="KeyTable"/>): what the keys page puts
    /// back.</summary>
    public string? Default { get; init; }

    /// <summary>What a key is kept against: the command's id, or its operation's; null for a command that comes and goes
    /// with the document (a recent file, a function, a pinned measurement), which can't be given a key.</summary>
    public string? CommandId => Command ?? Id;

    /// <summary>Does it, or says why it can't (<see cref="Unavailable"/>): how every way in runs a command.</summary>
    public void Invoke(Action<string> say)
    {
        if (Unavailable is { } why)
        {
            say(why);
            return;
        }

        Run();
    }
}

/// <summary>
/// The command palette (vision.md: the toolbox mainly as a palette, Ctrl+K or Space). A search box at the top of the
/// sidebar; typing lists matching operations and commands below it, over the graph. It stays in the sidebar, never over
/// the view, because in the browser the view's canvas covers anything drawn over it (C17).
/// </summary>
public sealed class Palette : UserControl
{
    private readonly Func<IReadOnlyList<PaletteItem>> _items;
    private readonly Func<IPreferences?> _preferences;
    private readonly TextBox _search;
    private readonly TextBlock _note;
    private readonly StackPanel _list = new StackPanel().ListOf("The palette's results");
    private readonly Border _results;
    private readonly TextBlock _description;
    private readonly Border _descriptionBox;
    private List<PaletteFound> _shown = [];

    // The character of the key that opened the palette (the "k" of Ctrl+K, a Space, the view's S), and when it opened. In
    // the multithreaded browser build a key is handled on the UI thread after the browser has already turned it into
    // text, and that text arrives once the palette has the focus. It's the opening key's echo only if it is that very
    // character, soon after opening (EchoWindow), and no key has come down in the box first: a key typed on purpose always
    // does. Opened any other way (a click, a menu), nothing is an echo, so no text typed is ever lost.
    private (string Text, long At)? _echo;

    /// <summary>How long after opening the opening key's own character may still arrive, in milliseconds.</summary>
    internal const long EchoWindow = 500;

    /// <summary>The clock the echo is timed by, in milliseconds (for tests).</summary>
    internal Func<long> Clock { get; set; } = () => Environment.TickCount64;

    // A follow-up choice the palette asks for in place of everything it offers (a polygon's number of sides), until it
    // closes.
    private IReadOnlyList<PaletteItem>? _choices;
    private int _index;

    /// <summary>A palette of the items; <paramref name="preferences"/>, where the head keeps them, remember what was
    /// used recently between launches.</summary>
    public Palette(Func<IReadOnlyList<PaletteItem>> items, Func<IPreferences?>? preferences = null)
    {
        _items = items;
        _preferences = preferences ?? (() => null);
        _search = new TextBox
        {
            PlaceholderText = $"Add a node or run a command…   {Ui.Keys("Ctrl+K")}",
            InnerLeftContent = Icons.Create(Icons.Search, 14, Tokens.Muted).Also(i => i.Margin = new Thickness(Tokens.SpaceS, 0, 0, 0)),
            Name = "PaletteSearch",
        }.Named("Add a node or run a command", Ui.Keys("Ctrl+K"), // the placeholder's words, which a maker sees there
            "Type a few letters; Up and Down move through the results, Enter runs the one highlighted, Esc closes");
        _search.TextChanged += (_, _) => Filter();
        _search.GotFocus += (_, _) =>
        {
            // What had the focus just before the box got it, by whatever route it came (a key, a click, Tab), to have it
            // back when the palette closes, as a dialog gives it back to its opener. A follow-up choice keeps the first.
            Opener = _outside;

            Open();
        };
        _search.LostFocus += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            // Closing after the focus has settled, so a click on a result still lands on it; the focus has gone where it
            // went (Tab, a click elsewhere), so nothing is handed back (no Done).
            if (!IsKeyboardFocusWithin)
            {
                Close();
            }
        });
        // Every focus change in the window, to know what had the focus last outside the palette.
        AttachedToVisualTree += (_, _) =>
        {
            _window = TopLevel.GetTopLevel(this);
            _window?.AddHandler(GotFocusEvent, Outside, RoutingStrategies.Bubble, handledEventsToo: true);
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _window?.RemoveHandler(GotFocusEvent, Outside);
            _window = null;
        };
        _search.KeyDown += OnKey;
        _search.AddHandler(KeyDownEvent, (_, _) => _echo = null, RoutingStrategies.Tunnel, handledEventsToo: true);
        _search.AddHandler(TextInputEvent, (_, e) =>
        {
            // The opening key's own character (Ctrl+K's k, Space, the view's S, or a key the maker gave the palette), and
            // only that, soon after opening and before any key came down in the box.
            if (_echo is { } echo && Clock() - echo.At <= EchoWindow && string.Equals(e.Text, echo.Text, StringComparison.OrdinalIgnoreCase))
            {
                e.Handled = true;
            }

            _echo = null;
        }, RoutingStrategies.Tunnel);
        _note = Ui.Text("", colour: Tokens.Muted);
        _note.TextWrapping = TextWrapping.Wrap;
        _note.TextTrimming = TextTrimming.None;
        _note.Name = "PaletteNote";
        _note.Margin = new Thickness(Tokens.SpaceS);
        _note.IsVisible = false;
        _description = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
        _description.TextWrapping = TextWrapping.Wrap;
        _description.Name = "PaletteDescription";
        _descriptionBox = new Border
        {
            Child = _description,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(Tokens.SpaceS, Tokens.SpaceS, Tokens.SpaceS, Tokens.SpaceXs),
            Margin = new Thickness(0, Tokens.SpaceXs, 0, 0),
            IsVisible = false,
        }.Token(Border.BorderBrushProperty, Tokens.Border);
        var results = new DockPanel();
        DockPanel.SetDock(_descriptionBox, Dock.Bottom);
        DockPanel.SetDock(_note, Dock.Top);
        results.Children.Add(_descriptionBox);
        results.Children.Add(_note);
        results.Children.Add(new ScrollViewer { Content = _list, MaxHeight = 420 });
        _results = new Border
        {
            Child = results,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Tokens.RadiusM),
            Padding = new Thickness(Tokens.SpaceXs),
            Margin = new Thickness(0, Tokens.SpaceXs, 0, 0),
            IsVisible = false,
            BoxShadow = new BoxShadows(new BoxShadow { OffsetY = 4, Blur = 16, Color = Avalonia.Media.Color.FromArgb(40, 0, 0, 0) }),
        }.Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);
        Results = _results;
        Content = _search;
    }

    /// <summary>The list of results, which the main view places over the graph.</summary>
    public Control Results { get; }

    public bool IsOpen => _results.IsVisible;

    /// <summary>Opens the palette with the cursor in the search box, and a search typed if one is given. <paramref name="echo"/>
    /// is the character of the key that opened it, if a key did, which isn't typed into the search when it follows.</summary>
    public void Show(string? text = null, string? echo = null)
    {
        _search.Focus();
        if (text is not null)
        {
            _search.Text = text;
            _search.CaretIndex = text.Length;
        }
        else
        {
            _search.SelectAll();
            _echo = echo is null ? null : (echo, Clock());
        }

        Open();
    }

    private void Open()
    {
        _results.IsVisible = true;
        Filter();
    }

    /// <summary>Asks a follow-up choice, once the choice that led to it has closed the palette: these items, with a
    /// prompt in the search box; the first is taken on Enter.</summary>
    public void Choose(IReadOnlyList<PaletteItem> choices, string prompt) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        _choices = choices;
        _search.PlaceholderText = prompt;
        Show("");
    });

    public void Close()
    {
        _echo = null;
        _choices = null;
        _search.PlaceholderText = $"Add a node or run a command…   {Ui.Keys("Ctrl+K")}";
        _results.IsVisible = false;
        _search.Text = "";
        Closed?.Invoke();
    }

    /// <summary>The palette closed, however it closed (after running a choice, if one was made).</summary>
    public event Action? Closed;

    /// <summary>The preference that keeps the keys of the items used most recently, newest first, one to a line.</summary>
    public const string RecentKey = "palette.recent";

    /// <summary>How many recently used items lead the list when the box is empty.</summary>
    public const int RecentCount = 5;

    /// <summary>The recently used list with <paramref name="key"/> put first (once), kept to <see cref="RecentCount"/>.</summary>
    public static string Remember(string? remembered, string key) =>
        string.Join('\n', new[] { key }.Concat(Recent(remembered).Where(k => k != key)).Take(RecentCount));

    /// <summary>The keys in a recently used list, newest first.</summary>
    public static IReadOnlyList<string> Recent(string? remembered) =>
        (remembered ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The items with the recently used first, newest first, then the rest in the catalogue's order. A key
    /// remembered for something not offered now (a sketch's node outside a sketch, a deleted function) is passed over.</summary>
    public static List<PaletteItem> RecentFirst(IReadOnlyList<PaletteItem> items, string? remembered)
    {
        var recent = Recent(remembered).Select(k => items.FirstOrDefault(i => i.Key == k)).OfType<PaletteItem>().Distinct().ToList();
        return [.. recent, .. items.Where(i => !recent.Contains(i))];
    }

    /// <summary>What the palette lists for a search: a follow-up choice's items by title only; the catalogue by
    /// <see cref="PaletteSearch"/>, or, with nothing typed, the recently used first.</summary>
    public PaletteResult Search(string? text)
    {
        if (_choices is { } choices)
        {
            return PaletteSearch.Find(choices, text, catalogue: false);
        }

        var items = _items();
        return string.IsNullOrWhiteSpace(text)
            ? new([.. RecentFirst(items, _preferences()?.Get(RecentKey)).Select(i => new PaletteFound(i, PaletteTier.Title, null))], null)
            : PaletteSearch.Find(items, text);
    }

    private void Filter()
    {
        var result = Search(_search.Text);
        _shown = [.. result.Found];
        _index = 0;
        _list.Children.Clear();
        for (var i = 0; i < _shown.Count; i++)
        {
            _list.Children.Add(ItemView(_shown[i], i));
        }

        // Said plainly above the list: what Swarf hasn't got (the ways round it listed below), or that nothing matched
        // and what to try.
        var note = result.Absent?.Message ?? (_shown.Count == 0 ? Nothing(_search.Text ?? "", _items()) : null);
        _note.Text = note ?? "";
        _note.IsVisible = note is not null;
        _note.Token(TextBlock.ForegroundProperty, result.Absent is null ? Tokens.Muted : Tokens.Text);
        Highlight();
    }

    /// <summary>What an empty result says: that nothing matched, and what to try. The examples of Swarf's words are
    /// the catalogue's own names, looked up by id, so a rename (Union to Join, say) changes them too; one not offered
    /// here (in a sketch) is left out.</summary>
    public static string Nothing(string text, IReadOnlyList<PaletteItem> catalogue)
    {
        var examples = new[] { ("op.cut", "subtract"), ("op.join", "combine"), ("op.fillet", "round") }
            .Select(e => catalogue.FirstOrDefault(i => i.Key == e.Item1) is { } item ? $"{item.Title} for {e.Item2}" : null)
            .OfType<string>().ToList();
        var swarfSays = examples.Count == 0 ? "" : $": Swarf says {string.Join(", ", examples)}";
        return $"Nothing matches “{text.Trim()}”. Try the start of a word, one word at a time, or another word for the " +
               $"same thing{swarfSays}. Clear the box to see everything.";
    }

    private Control ItemView(PaletteFound found, int index)
    {
        var item = found.Item;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("24,*,Auto") };
        grid.Children.Add(Icons.Create(Icons.Has(item.Icon) ? item.Icon : Icons.Plus, 14, Tokens.Muted));
        var text = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { Ui.Text(item.Title), Ui.Text(item.Detail, Tokens.TextSmall, Tokens.Muted) } };
        if (found.Hint is { } hint)
        {
            // Why it was found when its title doesn't say, so the maker learns Swarf's word for it: a synonym in the
            // accent, as it's the answer; a description's word quieter, as it's only a lead.
            var why = Ui.Text(hint, Tokens.TextSmall, found.Tier is PaletteTier.Synonym or PaletteTier.ExactSynonym ? Tokens.Accent : Tokens.Muted);
            why.Name = "PaletteHint";
            text.Children.Add(why);
        }

        if (item.Unavailable is not null)
        {
            // Never left out where a maker would look for it: shown, quieter, and its reason under the list when highlighted.
            text.Opacity = 0.6;
        }

        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        if (item.Shortcut is not null)
        {
            var shortcut = Ui.Text(Ui.Keys(item.Shortcut), Tokens.TextSmall, Tokens.Muted);
            shortcut.Name = "PaletteShortcut";
            shortcut.Margin = new Thickness(Tokens.SpaceS, 0, 0, 0);
            Grid.SetColumn(shortcut, 2);
            grid.Children.Add(shortcut);
        }

        // A list's item to assistive technology: the highlighted result is its list's selection.
        var border = new ListRow { Child = grid, Padding = new Thickness(Tokens.SpaceS, 6), CornerRadius = new CornerRadius(Tokens.RadiusS), Background = Brushes.Transparent, Invoke = () => Run(item) }
            .Named(Words(found), item.Shortcut is { } keys ? Ui.Keys(keys) : null);
        Avalonia.Automation.AutomationProperties.SetPositionInSet(border, index + 1);
        Avalonia.Automation.AutomationProperties.SetSizeOfSet(border, _shown.Count);
        // Selecting it through assistive technology highlights it, as the arrows do; invoking it runs it.
        border.Choose = () =>
        {
            _index = index;
            Highlight();
        };
        border.PointerEntered += (_, _) =>
        {
            _index = index;
            Highlight(announce: false); // the pointer's hover is never heard
        };
        border.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            Run(item);
        };
        return border;
    }

    /// <summary>A result in words, for assistive technology: its title, what it is, and why it was found, as the row
    /// shows them; its shortcut is its accelerator key.</summary>
    private static string Words(PaletteFound found) =>
        string.Join(", ", new[] { found.Item.Title, found.Item.Detail, found.Hint }.Where(w => !string.IsNullOrWhiteSpace(w)));

    private void Highlight(bool announce = true)
    {
        // The focus stays in the search box as the arrows move through the results, so the result they come to is said
        // where assistive technology hears it, as it changes (a live region): which, of how many, and its description.
        var description = _index < _shown.Count ? Described(_shown[_index].Item) : null;
        if (announce && _results.IsVisible)
        {
            Announcer.Say(this, _shown.Count == 0 ? _note.Text ?? "Nothing matches"
                : $"{Words(_shown[_index])}, {_index + 1} of {_shown.Count}{(string.IsNullOrWhiteSpace(description) ? "" : $": {description}")}");
        }
        _description.Text = description ?? "";
        _descriptionBox.IsVisible = !string.IsNullOrWhiteSpace(description);
        for (var i = 0; i < _list.Children.Count && i < _shown.Count; i++)
        {
            var b = (ListRow)_list.Children[i];
            b.Selected(i == _index);
            if (i == _index)
            {
                b.Token(Border.BackgroundProperty, Tokens.Hover);
                b.BringIntoView();
            }
            else
            {
                b.Background = Brushes.Transparent;
            }
        }
    }

    // What shows under the list for an item: why it can't be done now, first, then what it does.
    private static string? Described(PaletteItem item) =>
        item.Unavailable is { } why ? (item.Description is { } d ? $"Not now: {why} {d}" : $"Not now: {why}") : item.Description;

    private void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                _index = Math.Min(_index + 1, _shown.Count - 1);
                Highlight();
                e.Handled = true;
                break;
            case Key.Up:
                _index = Math.Max(_index - 1, 0);
                Highlight();
                e.Handled = true;
                break;
            case Key.Enter when _shown.Count > 0:
                Run(_shown[_index].Item);
                e.Handled = true;
                break;
            case Key.Escape:
                MovedFocus = false;
                Close();
                Done?.Invoke();
                Opener = null;
                e.Handled = true;
                break;
        }
    }

    private void Run(PaletteItem item)
    {
        // Run before closing, so the item still knows what the palette was opened for (a block to add to). Remembered
        // for the next empty palette; a follow-up choice (a polygon's sides) isn't something to look for again.
        if (_choices is null && _preferences() is { } preferences)
        {
            preferences.Set(RecentKey, Remember(preferences.Get(RecentKey), item.Key));
        }

        _results.IsVisible = false;
        // Under the app's last line of defence: a fault in a command is said, and the palette closes. One that can't be
        // done now says why, as it would from a menu or a key.
        Ui.Run(() => item.Invoke(Say));
        // A command that took the focus somewhere of its own (a box to type in, the view) keeps it there; otherwise the focus
        // goes back to what had it (Done).
        MovedFocus = !Within(TopLevel.GetTopLevel(_search)?.FocusManager?.GetFocusedElement());
        Close();
        Done?.Invoke();
        Opener = null;
    }

    // What last had the focus outside the palette, and the window whose focus is followed.
    private IInputElement? _outside;
    private TopLevel? _window;

    private void Outside(object? sender, FocusChangedEventArgs e)
    {
        if (e.Source is IInputElement element && !Within(element))
        {
            _outside = element;
        }
    }

    /// <summary>What had the focus just before the palette's box got it, by any route (not the palette itself), until the
    /// palette closes; null otherwise.</summary>
    public IInputElement? Opener { get; private set; }

    /// <summary>Whether the command chosen last moved the focus itself, out of the palette; false after Escape.</summary>
    public bool MovedFocus { get; private set; }

    // Whether an element is the palette's own (its search box, its list of results).
    /// <summary>Whether an element is the palette's own (its box, its list of results).</summary>
    public bool Owns(object? element) => element is IInputElement input && Within(input);

    private bool Within(IInputElement? element) =>
        element is Visual v && (ReferenceEquals(v, _search) || ReferenceEquals(v, _results) ||
                                v.GetVisualAncestors().Any(a => ReferenceEquals(a, _search) || ReferenceEquals(a, _results)));

    /// <summary>Says why a command chosen can't be done now (the main view's banner); nothing by default.</summary>
    public Action<string> Say { get; set; } = _ => { };

    /// <summary>The palette closed, by a choice or Escape: the main view gives the focus back to what had it as it opened
    /// (<see cref="Opener"/>), or to the graph, unless the command chosen moved it (<see cref="MovedFocus"/>).</summary>
    public event Action? Done;
}
