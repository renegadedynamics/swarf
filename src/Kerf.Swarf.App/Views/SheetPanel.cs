using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.App.State;
using Kerf.Swarf.App.Theme;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The sheet (vision.md): a grid of three columns, name, operation and output, a row per operation. Hovering or
/// selecting a row lights up the rows it uses and the rows that use it; nothing is drawn permanently. A row several
/// rows use shows how many. The output column shows each result, or its error, loudly.
/// </summary>
public sealed class SheetPanel : UserControl
{
    private const double NumberWidth = 26, NameWidth = 96, OutputWidth = 132;

    private readonly AppStore _store;
    private readonly StackPanel _rows = new() { Spacing = 1 };
    private readonly ScrollViewer _scroll;
    private readonly List<(RowId Id, Border Bar)> _bars = [];
    private Dependencies _dependencies = new(Sheet.Empty);
    private RowId? _hovered;

    public SheetPanel(AppStore store, Action addRow)
    {
        _store = store;
        var header = new Grid { ColumnDefinitions = Columns(), Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceXs) };
        AddCell(header, 1, Ui.Label("Name"));
        AddCell(header, 2, Ui.Label("Operation"));
        AddCell(header, 3, Ui.Label("Output"));

        var add = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS,
                Children = { Icons.Create(Icons.Plus, colour: Tokens.Muted), Ui.Text("Add a row", colour: Tokens.Muted), Ui.Text("Ctrl+K", Tokens.TextSmall, Tokens.Muted) },
            },
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Margin = new Thickness(Tokens.SpaceXs, Tokens.SpaceXs),
            Name = "AddRow",
        };
        add.Click += (_, _) => addRow();

        _scroll = new ScrollViewer
        {
            Content = new StackPanel { Children = { _rows, add } },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        var legend = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceM, Margin = new Thickness(Tokens.SpaceS, Tokens.SpaceXs),
            Children = { Swatch(Tokens.Uses, "used by this row"), Swatch(Tokens.UsedBy, "uses this row") },
        };
        var dock = new DockPanel { Margin = new Thickness(0, Tokens.SpaceS, 0, 0) };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(legend, Dock.Bottom);
        dock.Children.Add(header);
        dock.Children.Add(legend);
        dock.Children.Add(_scroll);
        Content = dock;

        store.Changed += (before, after) =>
        {
            if (!ReferenceEquals(before.Sheet, after.Sheet) || !ReferenceEquals(before.Results, after.Results) || before.Selected != after.Selected)
            {
                Rebuild();
            }
        };
        Rebuild();
    }

    private static ColumnDefinitions Columns() => new($"{NumberWidth},{NameWidth},*,{OutputWidth}");

    private static void AddCell(Grid grid, int column, Control control)
    {
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private static Control Swatch(string colour, string text) => new StackPanel
    {
        Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs,
        Children = { new Border { Width = 3, Height = 12, CornerRadius = new CornerRadius(1.5) }.Token(Border.BackgroundProperty, colour), Ui.Label(text) },
    };

    /// <summary>Builds the rows again from the state. Sheets are small, so this is simple and quick enough.</summary>
    private void Rebuild()
    {
        var s = _store.State;
        _dependencies = new Dependencies(s.Sheet);
        _rows.Children.Clear();
        _bars.Clear();
        for (var i = 0; i < s.Sheet.Rows.Count; i++)
        {
            var row = s.Sheet.Rows[i];
            _rows.Children.Add(RowView(s, row, i, _dependencies.UsedBy(row.Id).Count));
        }

        Mark();
    }

    /// <summary>Lights up what the hovered row (or else the selected one) uses and what uses it, without rebuilding.</summary>
    private void Mark()
    {
        var s = _store.State;
        var focus = _hovered is { } h && s.Sheet.IndexOf(h) >= 0 ? h : s.Selected;
        var uses = focus is { } f ? _dependencies.Uses(f) : new HashSet<RowId>();
        var usedBy = focus is { } g ? _dependencies.UsedBy(g) : new HashSet<RowId>();
        foreach (var (id, bar) in _bars)
        {
            var mark = uses.Contains(id) ? Tokens.Uses : usedBy.Contains(id) ? Tokens.UsedBy : null;
            if (mark is null)
            {
                bar.Background = Brushes.Transparent;
            }
            else
            {
                bar.Token(Border.BackgroundProperty, mark);
            }

            bar.Tag = mark; // for tests: which mark the row shows
        }
    }

    private Control RowView(AppState s, Row row, int index, int useCount)
    {
        var op = _store.Registry.Find(row.Operation);
        var grid = new Grid { ColumnDefinitions = Columns() };
        AddCell(grid, 0, Ui.Text($"{index + 1}", Tokens.TextSmall, Tokens.Muted));

        var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs };
        name.Children.Add(Ui.Text(row.Name ?? "", weight: FontWeight.SemiBold));
        if (useCount > 1)
        {
            var badge = Ui.Text($"×{useCount}", Tokens.TextSmall, Tokens.Muted);
            ToolTip.SetTip(badge, $"{useCount} rows use this row");
            name.Children.Add(badge);
        }

        AddCell(grid, 1, name);
        // A dock panel, not a stack, so long text is trimmed at the output column rather than running into it.
        var operation = new DockPanel { Margin = new Thickness(0, 0, Tokens.SpaceS, 0) };
        if (op is not null && Icons.Has(op.Icon))
        {
            var icon = Icons.Create(op.Icon, 14, Tokens.Muted);
            icon.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
            DockPanel.SetDock(icon, Dock.Left);
            operation.Children.Add(icon);
        }

        var text = RowText.Describe(s.Sheet, _store.Registry, row);
        operation.Children.Add(Ui.Text(text));
        ToolTip.SetTip(operation, text);
        AddCell(grid, 2, operation);
        AddCell(grid, 3, Output(s.ResultOf(row.Id)));

        var bar = new Border
        {
            Width = 3, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(-6, 2, 0, 2), Name = $"Mark{index + 1}",
        };
        _bars.Add((row.Id, bar));

        var selected = s.Selected == row.Id;
        var border = new Border
        {
            Child = new Panel { Children = { grid, bar } },
            Padding = new Thickness(Tokens.SpaceS, 5),
            Margin = new Thickness(Tokens.SpaceXs, 0),
            CornerRadius = new CornerRadius(Tokens.RadiusM),
            Background = Brushes.Transparent,
            Name = $"Row{index + 1}",
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        if (selected)
        {
            border.Token(Border.BackgroundProperty, Tokens.Selected);
        }

        border.PointerEntered += (_, _) =>
        {
            if (!selected)
            {
                border.Token(Border.BackgroundProperty, Tokens.Hover);
            }

            SetHovered(row.Id);
        };
        border.PointerExited += (_, _) =>
        {
            if (!selected)
            {
                border.Background = Brushes.Transparent;
            }

            SetHovered(null);
        };
        border.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(border).Properties.IsLeftButtonPressed)
            {
                _store.Dispatch(st => Commands.Select(st, row.Id));
            }
        };
        return border;
    }

    private void SetHovered(RowId? id)
    {
        if (_hovered != id)
        {
            _hovered = id;
            Mark();
        }
    }

    private static Control Output(Value? value)
    {
        switch (value)
        {
            case null:
                return Ui.Text("…", colour: Tokens.Muted);
            case ErrorValue e:
                var notRun = e.Code == "swarf.not-run";
                var icon = Icons.Create(Icons.CircleAlert, 14, notRun ? Tokens.Muted : Tokens.Error);
                icon.Margin = new Thickness(0, 0, Tokens.SpaceXs, 0);
                DockPanel.SetDock(icon, Dock.Left);
                var panel = new DockPanel { Children = { icon, Ui.Text(e.Message, Tokens.TextSmall, notRun ? Tokens.Muted : Tokens.Error) } };
                ToolTip.SetTip(panel, $"{e.Message}\n({e.Code})");
                return panel;
            case { Warnings.Count: > 0 }:
                // Loud, not wrong: the result, marked, with the warnings on hover and in the inspector.
                var mark = Icons.Create(Icons.CircleAlert, 14, Tokens.Warning);
                mark.Margin = new Thickness(0, 0, Tokens.SpaceXs, 0);
                DockPanel.SetDock(mark, Dock.Left);
                var warned = new DockPanel { Children = { mark, Ui.Text(RowText.Output(value), Tokens.TextSmall, Tokens.Warning) }, Name = "Warned" };
                ToolTip.SetTip(warned, string.Join('\n', value.Warnings));
                return warned;
            default:
                var text = Ui.Text(RowText.Output(value), Tokens.TextSmall, Tokens.Muted);
                ToolTip.SetTip(text, value.Summary);
                return text;
        }
    }
}
