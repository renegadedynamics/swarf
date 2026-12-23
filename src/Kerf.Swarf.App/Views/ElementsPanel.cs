using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The list of faces, edges and vertices (pick by keys, piece C; C15, C26): every element of what the view shows that can
/// be picked, by node (where several are shown) and kind, each in measured words; a face folds open to its edges, an edge
/// to its faces and its ends, a vertex to its edges. The row with the list's focus is the view's hover; Enter picks it
/// alone and Space adds it or takes it away, through the view's one pick handler, so choosing a selector's edges, Model
/// edge and the picks all behave as a click on it. It is the way in for a screen reader: a list (<see cref="ListPeer"/>)
/// of rows (<see cref="ListRow"/>) with names, places, selection and folds. Rows are made only as they're scrolled to
/// (a virtualising panel) and their words worked out only then, so a model of thousands of faces costs what is seen.
/// </summary>
public sealed class ElementsPanel : UserControl
{
    /// <summary>What a row of the list is.</summary>
    public enum EntryKind
    {
        /// <summary>A shape shown among several: its name, folding its kinds.</summary>
        Item,

        /// <summary>One body of a part of several: its name, folding its kinds.</summary>
        Body,

        /// <summary>Faces, Edges or Vertices of one shape, with how many, folding them.</summary>
        Kind,

        /// <summary>One element.</summary>
        Element,

        /// <summary>An element's neighbour, under it.</summary>
        Neighbour,
    }

    /// <summary>One row: what it is, how deep, what it stands for, and whether it's open (null where it folds nothing).</summary>
    public sealed record Entry(string Key, EntryKind Kind, int Depth, string Label, ElementRef? Element, bool? Open);

    private readonly ModelView _view;
    private readonly AppStore _store;
    private readonly TextBox _filter;
    private readonly ItemsControl _items;
    private readonly ElementsList _list;
    private readonly TextBlock _title = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
    private readonly HashSet<string> _open = [];
    private readonly Dictionary<string, ListRow> _realised = [];
    private IReadOnlyList<Entry> _entries = [];
    private int _current;

    public ElementsPanel(ModelView view, AppStore store)
    {
        _view = view;
        _store = store;
        Name = "ElementsPanel";
        IsVisible = false;
        _filter = new TextBox { Name = "ElementsFilter", PlaceholderText = "Find: face, edge, vertex, flat, round, line, circle, or a number", FontSize = Tokens.TextSmall }
            .Named("Find among the faces, edges and vertices", help: "Narrows the list by kind or number; Down goes into the list");
        _filter.TextChanged += (_, _) => Refresh();
        _filter.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Down)
            {
                _list?.Focus(); // made below, before any key
                e.Handled = true;
            }
        };
        _items = new ItemsControl
        {
            ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()),
            ItemTemplate = new FuncDataTemplate<Entry>((_, _) => NewRow()),
        };
        _list = new ElementsList(this) { Child = new ScrollViewer { Content = _items, MaxHeight = 220 } };
        var close = Ui.IconButton(Icons.X, "Close the list of faces, edges and vertices", Close, name: "ElementsClose");
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(_title);
        Content = new Border
        {
            Padding = new Thickness(Tokens.SpaceM, 6),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = new StackPanel { Spacing = 4, Children = { header, _filter, _list } },
        }.Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);
        this.Pane("The list of faces, edges and vertices", AutomationLandmarkType.Region);
        store.Changed += (before, after) =>
        {
            if (!IsVisible)
            {
                return;
            }

            // A body hidden or shown again: what can be picked changed, so the list is built again; the picks or the unit:
            // only the rows' words.
            if (!ReferenceEquals(before.View.HiddenBodies, after.View.HiddenBodies))
            {
                Refresh();
            }
            else if (!ReferenceEquals(before.Picked, after.Picked) || !ReferenceEquals(before.Graph.Settings, after.Graph.Settings))
            {
                RefreshRows();
            }
        };
    }

    /// <summary>The list itself, which holds the keyboard's focus while the arrows move along it.</summary>
    public Control List => _list;

    /// <summary>The rows as they stand now, in order (for tests and the list's words).</summary>
    public IReadOnlyList<Entry> Entries => _entries;

    /// <summary>The row the list's focus is on, by its place, or -1 with none.</summary>
    public int Current => _entries.Count == 0 ? -1 : _current;

    /// <summary>How many rows are made now (the virtualising panel makes only those scrolled to).</summary>
    public int RowsMade => _items.GetRealizedContainers().Count();

    /// <summary>Opens the list (Shift+K), built afresh for what the view shows, the focus in it on its first element; or, open
    /// already, closes it.</summary>
    public void Toggle()
    {
        if (IsVisible)
        {
            Close();
            return;
        }

        IsVisible = true;
        // To start with, the first kind the selection filter lets be picked open (the faces, as most picks are faces, unless
        // only edges or vertices are picked now), of the first body where a part has several.
        var first = Plural(Kinds().FirstOrDefault());
        foreach (var (id, _, _) in Items())
        {
            _open.UnionWith([$"kind:{first}:{id}:-1", $"body:{id}:0", $"kind:{first}:{id}:0"]);
        }

        Refresh();
        _current = Math.Max(0, _entries.ToList().FindIndex(e => e.Kind == EntryKind.Element));
        ShowCurrent();
        // The focus to the list once it's laid out: a control just made visible can't take it until then.
        if (!_list.Focus())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => _list.Focus(), Avalonia.Threading.DispatcherPriority.Loaded);
        }
    }

    /// <summary>Closes the list, the focus back on the view.</summary>
    public void Close()
    {
        IsVisible = false;
        // The element the list lit let go, and what's under the pointer (the mouse's, or the keyboard pointer's) found again.
        _view.Session.HoverOn(null);
        _view.Session.FindHoverAgain();
        _view.FocusTheView();
    }

    /// <summary>The selection filter the list was built for: built again when it changes (choosing begins or ends).</summary>
    public ElementKinds BuiltFor { get; private set; } = ElementKinds.All;

    // The kinds the selection filter lets be picked now, in the list's order: only those are listed, so Enter on a row is
    // exactly a click on it.
    private IEnumerable<ElementKind> Kinds() =>
        new[] { (ElementKind.Face, ElementKinds.Faces), (ElementKind.Edge, ElementKinds.Edges), (ElementKind.Vertex, ElementKinds.Vertices) }
            .Where(k => _view.Session.Filter.HasFlag(k.Item2)).Select(k => k.Item1);

    private static string Plural(ElementKind kind) => kind switch { ElementKind.Face => "faces", ElementKind.Edge => "edges", _ => "vertices" };

    /// <summary>The view showed something else: the list built again for it, keeping the row the focus was on where that
    /// still is, by what it stands for.</summary>
    public void Refresh()
    {
        if (!IsVisible)
        {
            return;
        }

        var key = Current >= 0 && Current < _entries.Count ? _entries[Current].Key : null;
        var filtered = BuiltFor != _view.Session.Filter;
        BuiltFor = _view.Session.Filter;
        _entries = Build();
        var again = key is null ? -1 : _entries.ToList().FindIndex(e => e.Key == key);
        if (filtered && key is not null && again < 0 && Kinds().FirstOrDefault() is var kind)
        {
            // The filter took the row with the focus away (choosing edges began, say): the first kind it allows opened, the
            // focus on its first row, and why said.
            foreach (var (id, _, _) in Items())
            {
                _open.UnionWith([$"kind:{Plural(kind)}:{id}:-1", $"kind:{Plural(kind)}:{id}:0"]);
            }

            _entries = Build();
            again = _entries.ToList().FindIndex(e => e.Element is not null);
            var kinds = Kinds().Select(Plural).ToList();
            _view.ShowNote($"Only {(kinds.Count == 1 ? kinds[0] : string.Join(" and ", kinds))} can be picked now, so the list shows only them.");
        }

        _places = Places(_entries);
        _items.ItemsSource = _entries;
        _current = Math.Clamp(again >= 0 ? again : _current, 0, Math.Max(0, _entries.Count - 1));
        var shown = Items();
        _title.Text = shown.Count == 0 ? "Nothing shown to pick" : shown.Count == 1 ? $"Faces, edges and vertices of {shown[0].Label}" : $"Faces, edges and vertices of {shown.Count} shapes";
        ShowCurrent();
    }

    // The rows' words again (the picks changed, or the unit): only those made.
    private void RefreshRows()
    {
        foreach (var row in _items.GetRealizedContainers().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Select(c => c.Child).OfType<ListRow>())
        {
            Fill(row, row.DataContext as Entry);
        }
    }

    // What can be picked in the view: the node shown, or each of several shown.
    private List<(string Id, string Label, ModelShape Shape)> Items()
    {
        var s = _store.State;
        return _view.ShownNow switch
        {
            null => [],
            { IsWhole: false } shown => [(shown.Node.Value, shown.Placed?.Name ?? Tree.Label(s.Graph, shown.Node), shown.Shape)],
            { } shown => [.. shown.Items.Select(i => (i.Id, i.Part?.Name ?? (i.Node is { } n ? Tree.Label(s.Graph, n) : i.Id), i.Shape))],
        };
    }

    // The rows, as folded and found: each shape (only where several are shown), its kinds, their elements, and an open
    // element's neighbours. The filter keeps the elements whose kind or number it names.
    private List<Entry> Build()
    {
        var find = _filter.Text?.Trim().ToLowerInvariant() ?? "";
        var rows = new List<Entry>();
        var items = Items();
        var bodies = Bodies.Of(_store.State, _view.ShownNow);
        foreach (var (id, label, shape) in items)
        {
            var depth = 0;
            if (items.Count > 1)
            {
                var itemKey = $"item:{id}";
                var open = _open.Contains(itemKey) || find.Length > 0;
                rows.Add(new Entry(itemKey, EntryKind.Item, 0, label, null, open));
                if (!open)
                {
                    continue;
                }

                depth = 1;
            }

            // A part of several bodies: each body a heading of its own, those hidden in the view left out (they can't be
            // picked); else the kinds straight under the shape.
            var map = BodyMap.Of(shape);
            if (map.Count > 1)
            {
                for (var b = 0; b < map.Count; b++)
                {
                    var body = bodies.Bodies.FirstOrDefault(x => x.Item == id && x.Index == b);
                    if (body is { Hidden: true })
                    {
                        continue;
                    }

                    var bodyKey = $"body:{id}:{b}";
                    var bodyOpen = _open.Contains(bodyKey) || find.Length > 0;
                    var at = rows.Count;
                    rows.Add(new Entry(bodyKey, EntryKind.Body, depth, body?.Name ?? $"Body {b + 1} of {map.Count}", null, bodyOpen));
                    if (bodyOpen)
                    {
                        Kinds(rows, id, shape, b, depth + 1, find);
                    }

                    if (find.Length > 0 && rows.Count == at + 1)
                    {
                        rows.RemoveAt(at); // nothing in it found
                    }
                }
            }
            else
            {
                Kinds(rows, id, shape, -1, depth, find);
            }
        }

        return rows;
    }

    // The kinds of one shape (or one body of it, <paramref name="body"/> ≥ 0) as headings, with their elements and an open
    // element's neighbours.
    private void Kinds(List<Entry> rows, string id, ModelShape shape, int body, int depth, string find)
    {
        foreach (var (kind, plural) in Kinds().Select(k => (k, Plural(k))))
        {
            var all = OfBody(shape, kind, body);
            var kindKey = $"kind:{plural}:{id}:{body}";
            var open = _open.Contains(kindKey) || find.Length > 0;
            var matches = find.Length == 0 ? all : all.Where(i => Matches(shape, kind, i, find)).ToList();
            if (find.Length > 0 && matches.Count == 0)
            {
                continue;
            }

            rows.Add(new Entry(kindKey, EntryKind.Kind, depth, $"{char.ToUpperInvariant(plural[0])}{plural[1..]} ({(find.Length > 0 ? $"{matches.Count} of {all.Count}" : all.Count)})", null, open));
            if (!open)
            {
                continue;
            }

            foreach (var i in matches)
            {
                var element = new ElementRef(id, kind, i);
                var elementKey = $"el:{element}";
                var neighbours = _open.Contains(elementKey);
                rows.Add(new Entry(elementKey, EntryKind.Element, depth + 1, "", element, neighbours));
                if (neighbours)
                {
                    // Only those the filter lets be picked, as Enter on one picks it.
                    var allowed = Kinds().ToHashSet();
                    rows.AddRange(Measuring.Neighbours(shape, id, kind, i).Where(n => allowed.Contains(n.Kind))
                                           .Select(n => new Entry($"{elementKey}>{n}", EntryKind.Neighbour, depth + 2, "", n, null)));
                }
            }
        }
    }

    // The elements of a kind, of one body (or all, body −1), by number: worked out once for each shape.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModelShape, Dictionary<(ElementKind, int), IReadOnlyList<int>>> ByBody = new();

    private static IReadOnlyList<int> OfBody(ModelShape shape, ElementKind kind, int body)
    {
        var known = ByBody.GetValue(shape, _ => []);
        if (!known.TryGetValue((kind, body), out var list))
        {
            var count = Measuring.Count(shape, kind);
            var map = body >= 0 ? BodyMap.Of(shape) : null;
            list = [.. Enumerable.Range(0, count).Where(i => map is null || map.Of(kind, i) == body)];
            known[(kind, body)] = list;
        }

        return list;
    }

    // Whether an element is one the filter names: by its kind ("face"), its number, or the kind of its surface or curve
    // ("flat", "round", "line", "circle"), which needs no measuring, so finding among thousands is quick.
    private bool Matches(ModelShape shape, ElementKind kind, int index, string find) =>
        Measuring.KindName(kind).StartsWith(find, StringComparison.Ordinal) || index.ToString(System.Globalization.CultureInfo.InvariantCulture) == find ||
        Measuring.SurfaceWord(shape, kind, index).StartsWith(find, StringComparison.Ordinal) ||
        $"{Measuring.KindName(kind)} {index}" == find;

    // ----- The rows, made as they're scrolled to

    private ListRow NewRow()
    {
        var row = new ListRow { Padding = new Thickness(4, 1), Child = new TextBlock { FontSize = Tokens.TextSmall, TextTrimming = TextTrimming.CharacterEllipsis } };
        row.DataContextChanged += (_, _) => Fill(row, row.DataContext as Entry);
        row.PointerPressed += (_, e) =>
        {
            if (row.DataContext is Entry entry && _entries.ToList().IndexOf(entry) is var i and >= 0)
            {
                _current = i;
                ShowCurrent();
                _list.Focus();
                if (e.ClickCount == 2)
                {
                    Act(entry, adding: e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                }
            }
        };
        return row;
    }

    private void Fill(ListRow row, Entry? entry)
    {
        foreach (var stale in _realised.Where(r => ReferenceEquals(r.Value, row)).Select(r => r.Key).ToList())
        {
            _realised.Remove(stale);
        }

        if (entry is null)
        {
            return;
        }

        _realised[entry.Key] = row;
        row.Key = entry.Key;
        row.IsExpanded = entry.Open;
        row.Margin = new Thickness(entry.Depth * 14, 0, 0, 0);
        var words = Words(entry);
        ((TextBlock)row.Child!).Text = (entry.Open is { } open ? open ? "▾ " : "▸ " : "") + words;
        row.Words(words);
        // Kerf's own reason, where an element isn't measured: the row's help, for whoever asks, never its name.
        Avalonia.Automation.AutomationProperties.SetHelpText(row, entry.Element is { } el && _view.ShapeOfItem(el.Item) is { } shape
            ? Measuring.ElementWhyNot(shape, el.Kind, el.Index, _store.State.Graph.Settings) : null);
        row.Choose = () => Go(entry);
        row.Invoke = () => Act(entry, adding: false);
        row.Fold = entry.Open is null ? null : () => FoldAt(entry, !(entry.Open ?? false));
        var selected = _entries.Count > 0 && _current < _entries.Count && _entries[_current].Key == entry.Key;
        row.Selected(selected);
        row.Token(Border.BackgroundProperty, selected ? Tokens.Hover : Tokens.Surface);
    }

    // A row in words: an element's measured words; whether it's picked, peeled or cut away by the section (a click can't
    // reach those, but the list can, so it says so: nothing is picked unseen); and its place among its heading's rows
    // ("3 of 24"), as a screen reader isn't told a drawn list's places. A heading's label.
    private string Words(Entry entry)
    {
        if (entry.Element is not { } e)
        {
            return entry.Label;
        }

        var words = _view.WordsOf(e) ?? $"{Measuring.KindName(e.Kind)} {e.Index}";
        var session = _view.Session;
        var notes = new[]
        {
            _store.State.Picked.Contains(e) ? "picked" : null,
            e.Kind == ElementKind.Face && session.Peeled.Contains(e) ? "peeled" : null,
            session.CutAway(e) ? "cut away by the section" : null,
        }.OfType<string>();
        var place = _places.TryGetValue(entry.Key, out var at) ? $", {at.Place} of {at.Of}" : "";
        return string.Join(", ", [words, .. notes]) + place;
    }

    // Each element's and neighbour's place among the rows of its heading (or its element), by key: counted once a build.
    private Dictionary<string, (int Place, int Of)> _places = [];

    private static Dictionary<string, (int Place, int Of)> Places(IReadOnlyList<Entry> rows)
    {
        var places = new Dictionary<string, (int, int)>();
        var i = 0;
        while (i < rows.Count)
        {
            if (rows[i].Element is null || places.ContainsKey(rows[i].Key))
            {
                i++;
                continue;
            }

            // The run of rows at this depth under the same row above: from here to the first row shallower than it.
            var depth = rows[i].Depth;
            var siblings = new List<int>();
            for (var j = i; j < rows.Count && rows[j].Depth >= depth; j++)
            {
                if (rows[j].Depth == depth && rows[j].Element is not null)
                {
                    siblings.Add(j);
                }
            }

            foreach (var (j, n) in siblings.Select((j, n) => (j, n)))
            {
                places[rows[j].Key] = (n + 1, siblings.Count);
            }

            i++;
        }

        return places;
    }

    // ----- Moving, folding and picking

    private void Go(Entry entry)
    {
        if (_entries.ToList().IndexOf(entry) is var i and >= 0)
        {
            _current = i;
            ShowCurrent();
        }
    }

    // The row with the focus made the view's hover, marked, scrolled to and told to assistive technology.
    private void ShowCurrent()
    {
        foreach (var (key, row) in _realised)
        {
            var selected = Current >= 0 && _entries[Current].Key == key;
            row.Selected(selected);
            row.Token(Border.BackgroundProperty, selected ? Tokens.Hover : Tokens.Surface);
        }

        if (Current < 0)
        {
            _view.Session.HoverOn(null);
            return;
        }

        _items.ScrollIntoView(Current);
        _view.Session.HoverOn(_entries[Current].Element);
        (ControlAutomationPeer.FromElement(_list) as ListPeer)?.Changed();
    }

    /// <summary>The row the list's focus is on, as made (for its peer), or null.</summary>
    internal ListRow? CurrentRow => Current >= 0 && _realised.TryGetValue(_entries[Current].Key, out var row) ? row : null;

    // Enter on an element picks it alone, Space adds it or takes it away, through the view's one pick handler; on a heading
    // it opens or folds what it holds.
    private void Act(Entry entry, bool adding)
    {
        if (entry.Element is { } e)
        {
            _view.PickElement(e, adding);
            RefreshRows();
        }
        else
        {
            FoldAt(entry, !(entry.Open ?? false));
        }
    }

    private void FoldAt(Entry entry, bool open)
    {
        if (open)
        {
            _open.Add(entry.Key);
        }
        else
        {
            _open.Remove(entry.Key);
        }

        Refresh();
    }

    /// <summary>A key on the list, which holds the focus while the arrows move along it: Up and Down, Home and End, Page Up
    /// and Down move; Right opens a row's fold (or goes into it), Left folds it (or goes to its heading); Enter picks an
    /// element alone or opens a heading; Space adds an element to the picks or takes it away; Esc closes the list, the focus
    /// back on the view. True where the key was the list's.</summary>
    internal bool ListKey(Key key, KeyModifiers modifiers)
    {
        if (_entries.Count == 0)
        {
            if (key == Avalonia.Input.Key.Escape)
            {
                Close();
                return true;
            }

            return false;
        }

        var entry = _entries[_current];
        switch (key)
        {
            case Avalonia.Input.Key.Up:
                _current = Math.Max(0, _current - 1);
                break;
            case Avalonia.Input.Key.Down:
                _current = Math.Min(_entries.Count - 1, _current + 1);
                break;
            case Avalonia.Input.Key.Home:
                _current = 0;
                break;
            case Avalonia.Input.Key.End:
                _current = _entries.Count - 1;
                break;
            case Avalonia.Input.Key.PageUp:
                _current = Math.Max(0, _current - 10);
                break;
            case Avalonia.Input.Key.PageDown:
                _current = Math.Min(_entries.Count - 1, _current + 10);
                break;
            case Avalonia.Input.Key.Right when entry.Open == false:
                FoldAt(entry, open: true);
                return true;
            case Avalonia.Input.Key.Right when entry.Open == true:
                _current = Math.Min(_entries.Count - 1, _current + 1);
                break;
            case Avalonia.Input.Key.Left when entry.Open == true:
                FoldAt(entry, open: false);
                return true;
            case Avalonia.Input.Key.Left:
                // To the heading it's under: the nearest row above it that's shallower.
                for (var i = _current - 1; i >= 0; i--)
                {
                    if (_entries[i].Depth < entry.Depth)
                    {
                        _current = i;
                        break;
                    }
                }

                break;
            case Avalonia.Input.Key.Enter:
                Act(entry, adding: false);
                return true;
            case Avalonia.Input.Key.Space when entry.Element is not null:
                Act(entry, adding: true);
                return true;
            case Avalonia.Input.Key.Escape:
                Close();
                return true;
            default:
                return false;
        }

        ShowCurrent();
        return true;
    }

    /// <summary>The list control: focusable, a list to assistive technology whose selection is the row with the focus.</summary>
    private sealed class ElementsList : Border
    {
        private readonly ElementsPanel _panel;

        public ElementsList(ElementsPanel panel)
        {
            _panel = panel;
            Focusable = true;
            Name = "ElementsList";
            this.ListOf("The faces, edges and vertices");
            // Its keys are its own (Ui.Keeps): the arrows, Enter, Space and Esc.
            this.AboutTheNode(KeyUse.Moving | KeyUse.Press | KeyUse.Escape);
            this.Token(BorderBrushProperty, Tokens.Border);
            BorderThickness = new Thickness(1);
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new ListPeer(this, () => _panel.CurrentRow);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!e.Handled && _panel.ListKey(e.Key, e.KeyModifiers))
            {
                e.Handled = true;
            }
        }
    }
}
