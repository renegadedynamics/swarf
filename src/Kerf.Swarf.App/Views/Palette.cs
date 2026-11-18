using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.App.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>One thing the palette can do: add a node of an operation, or run a command. The description, if any, shows
/// under the list while the item is highlighted (an operation's own documentation), so a maker can tell what it does
/// before adding it.</summary>
public sealed record PaletteItem(string Title, string Detail, string Icon, Action Run, string? Shortcut = null, string? Description = null);

/// <summary>
/// The command palette (vision.md: the toolbox mainly as a palette, Ctrl+K or Space). A search box at the top of the
/// sidebar; typing lists matching operations and commands below it, over the graph. It stays in the sidebar, never over
/// the view, because in the browser the view's canvas covers anything drawn over it (C17).
/// </summary>
public sealed class Palette : UserControl
{
    private readonly Func<IReadOnlyList<PaletteItem>> _items;
    private readonly TextBox _search;
    private readonly StackPanel _list = new();
    private readonly Border _results;
    private readonly TextBlock _description;
    private readonly Border _descriptionBox;
    private List<PaletteItem> _shown = [];

    // A follow-up choice the palette asks for in place of everything it offers (a polygon's number of sides), until it
    // closes.
    private IReadOnlyList<PaletteItem>? _choices;
    private int _index;

    public Palette(Func<IReadOnlyList<PaletteItem>> items)
    {
        _items = items;
        _search = new TextBox
        {
            PlaceholderText = $"Add a node or run a command…   {Ui.Keys("Ctrl+K")}",
            InnerLeftContent = Icons.Create(Icons.Search, 14, Tokens.Muted).Also(i => i.Margin = new Thickness(Tokens.SpaceS, 0, 0, 0)),
            Name = "PaletteSearch",
        };
        _search.TextChanged += (_, _) => Filter();
        _search.GotFocus += (_, _) => Open();
        _search.LostFocus += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            // Closing after the focus has settled, so a click on a result still lands on it.
            if (!IsKeyboardFocusWithin)
            {
                Close();
            }
        });
        _search.KeyDown += OnKey;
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
        results.Children.Add(_descriptionBox);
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

    /// <summary>Opens the palette with the cursor in the search box, and a search typed if one is given.</summary>
    public void Show(string? text = null)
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
        _choices = null;
        _search.PlaceholderText = $"Add a node or run a command…   {Ui.Keys("Ctrl+K")}";
        _results.IsVisible = false;
        _search.Text = "";
        Closed?.Invoke();
    }

    /// <summary>The palette closed, however it closed (after running a choice, if one was made).</summary>
    public event Action? Closed;

    /// <summary>Items whose words all start a word of the title or detail: a title that is exactly what was typed first
    /// ("sketch" finds Sketch before Sketch union), then the title's matches.</summary>
    public static List<PaletteItem> Match(IEnumerable<PaletteItem> items, string? query)
    {
        var words = (query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        static bool Starts(string text, string word) =>
            text.Split(' ', '-', '›').Any(w => w.StartsWith(word, StringComparison.OrdinalIgnoreCase));
        return items
            .Where(i => words.All(w => Starts(i.Title, w) || Starts(i.Detail, w)))
            .OrderBy(i => string.Equals(i.Title, string.Join(' ', words), StringComparison.OrdinalIgnoreCase) ? 0
                : words.Length > 0 && Starts(i.Title, words[0]) ? 1 : 2)
            .ToList();
    }

    private void Filter()
    {
        _shown = Match(_choices ?? _items(), _search.Text);
        _index = 0;
        _list.Children.Clear();
        for (var i = 0; i < _shown.Count; i++)
        {
            _list.Children.Add(ItemView(_shown[i], i));
        }

        if (_shown.Count == 0)
        {
            _list.Children.Add(Ui.Text($"Nothing matches \"{_search.Text}\".", colour: Tokens.Muted).Also(t => t.Margin = new Thickness(Tokens.SpaceS)));
        }

        Highlight();
    }

    private Control ItemView(PaletteItem item, int index)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("24,*,Auto") };
        grid.Children.Add(Icons.Create(Icons.Has(item.Icon) ? item.Icon : Icons.Plus, 14, Tokens.Muted));
        var text = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { Ui.Text(item.Title), Ui.Text(item.Detail, Tokens.TextSmall, Tokens.Muted) } };
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        if (item.Shortcut is not null)
        {
            var shortcut = Ui.Text(Ui.Keys(item.Shortcut), Tokens.TextSmall, Tokens.Muted);
            Grid.SetColumn(shortcut, 2);
            grid.Children.Add(shortcut);
        }

        var border = new Border { Child = grid, Padding = new Thickness(Tokens.SpaceS, 6), CornerRadius = new CornerRadius(Tokens.RadiusS), Background = Brushes.Transparent };
        border.PointerEntered += (_, _) =>
        {
            _index = index;
            Highlight();
        };
        border.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            Run(item);
        };
        return border;
    }

    private void Highlight()
    {
        var description = _index < _shown.Count ? _shown[_index].Description : null;
        _description.Text = description ?? "";
        _descriptionBox.IsVisible = !string.IsNullOrWhiteSpace(description);
        for (var i = 0; i < _list.Children.Count && i < _shown.Count; i++)
        {
            var b = (Border)_list.Children[i];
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
                Run(_shown[_index]);
                e.Handled = true;
                break;
            case Key.Escape:
                Close();
                Done?.Invoke();
                e.Handled = true;
                break;
        }
    }

    private void Run(PaletteItem item)
    {
        // Run before closing, so the item still knows what the palette was opened for (a block to add to).
        _results.IsVisible = false;
        item.Run();
        Close();
        Done?.Invoke();
    }

    /// <summary>The palette closed, by a choice or Escape: the main view moves the focus back to the graph.</summary>
    public event Action? Done;
}
