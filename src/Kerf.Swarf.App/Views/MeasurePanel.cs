using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// What's picked in the view, measured (the roadmap's "Measure and context"), at the top of the sidebar's picks: what it
/// measured and on which node's result, each reading with its figures, every figure a button that copies it with its
/// unit (the next thing a maker does with a measurement is type it into a field); then the measurements kept on screen,
/// each with its number as the view labels it and a × to remove it. With nothing picked, the shape's overall size.
/// </summary>
public sealed class MeasurePanel : UserControl
{
    private readonly ViewMeasures _measures;
    private readonly StackPanel _panel = new() { Spacing = Tokens.SpaceXs };
    private TextBlock _copied = new();

    private readonly Func<Action?> _report;
    private readonly HowSureView? _howSure;

    /// <param name="report">Report a problem…, offered beside a figure a fault kept from being measured (C23).</param>
    /// <param name="store">The app's state, for how sure the figures are; none (a panel made alone) doesn't say.</param>
    public MeasurePanel(ViewMeasures measures, Func<Action?>? report = null, AppStore? store = null)
    {
        _howSure = store is null ? null : new HowSureView(store, "Measure", "of what is measured");
        _measures = measures;
        _report = report ?? (() => null);
        Name = "Measure";
        Content = new Border
        {
            Child = _panel, Padding = new Thickness(Tokens.SpaceM, Tokens.SpaceS), CornerRadius = new CornerRadius(Tokens.RadiusM), BorderThickness = new Thickness(1),
        }.Token(Border.BackgroundProperty, Tokens.Background).Token(Border.BorderBrushProperty, Tokens.Border);
        measures.Changed += Show;
        Show();
    }

    /// <summary>What a click on a figure put on the clipboard last (for tests, and for a head without one).</summary>
    public string? LastCopied { get; private set; }

    private void Show()
    {
        _panel.Children.Clear();
        // Made afresh with the rest: it says what a click just did, until something changes.
        _copied = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
        _copied.Name = "Measure.copied";
        _copied.IsVisible = false; // until a click has something to say
        var current = _measures.Current;
        var pins = _measures.Pinned;
        IsVisible = current is not null || pins.Count > 0;
        if (current is { } m)
        {
            var title = Ui.Text(m.Title, Tokens.TextBody, weight: FontWeight.SemiBold);
            title.Name = "Measure.title";
            title.TextWrapping = TextWrapping.Wrap;
            _panel.Children.Add(title);
            if (m.Problem is { } problem)
            {
                // Being measured is no fault: said quietly. Anything else that stops a number is a warning.
                _panel.Children.Add(Wrapped(problem, m.Pending ? Tokens.Muted : Tokens.Warning, "Measure.problem"));
                if (Core.Values.FaultCodes.In(problem) is not null && _report() is { } report)
                {
                    // Not measured for a bug in Kerf or a fault in Swarf: reported, never a refusal of the shape (C23).
                    var button = Ui.Button("Report a problem…", report);
                    button.Name = "Measure.report";
                    button.HorizontalAlignment = HorizontalAlignment.Left;
                    _panel.Children.Add(button);
                }
            }

            for (var i = 0; i < m.Readings.Count; i++)
            {
                _panel.Children.Add(Row(m.Readings[i], $"Measure.{i}"));
            }

            if (_measures.Keys.Fill(m.Note) is { } note)
            {
                _panel.Children.Add(Wrapped(note, Tokens.Muted, "Measure.note"));
            }

            // Of the shape the figures were read from, once there are figures.
            if (_howSure is not null && m.Problem is null && _measures is { CurrentOf: { } read, State: { } state })
            {
                _howSure.Of(Sure.Shapes(read.Shape), least => Sure.Because(state, read.Node, least), m.Sure);
                _panel.Children.Add(_howSure);
            }

            // Kerf's warnings on what was measured, styled as warnings, as a problem is.
            for (var i = 0; i < m.Warnings.Count; i++)
            {
                _panel.Children.Add(Wrapped(m.Warnings[i], Tokens.Warning, $"Measure.warning.{i}"));
            }

            // Offered whenever M would pin it: what's picked, or with nothing picked the node's overall size.
            if (m.Problem is null && _measures.CurrentOf is { } of)
            {
                var pinKeys = _measures.Keys.Of("measure.pin");
                var keep = SmallButton(pinKeys is null ? "Pin" : $"Pin ({pinKeys})", "Measure.pin", () =>
                {
                    if (_measures.Pin() is { } why)
                    {
                        _copied.Text = why;
                        _copied.IsVisible = true;
                    }
                }).Named("Pin", pinKeys); // the key, shown in brackets, is its accelerator key, not its name
                ToolTip.SetTip(keep, of.Picks.Count == 0
                    ? "Keep this size in the sidebar while you pick things; it's measured again when the model changes"
                    : "Keep this measurement in the view while you pick other things; it's measured again when the model changes");
                _panel.Children.Add(new WrapPanel { Children = { keep, _copied }, ItemSpacing = Tokens.SpaceS });
            }
            else
            {
                _panel.Children.Add(_copied);
            }
        }
        else
        {
            _panel.Children.Add(_copied);
        }

        if (pins.Count > 0)
        {
            _panel.Children.Add(new Border { Height = 1, Margin = new Thickness(0, Tokens.SpaceXs) }.Token(Border.BackgroundProperty, Tokens.Border));
            _panel.Children.Add(Ui.Text($"Pinned ({pins.Count} of {ViewMeasures.MostPinned})", Tokens.TextSmall, Tokens.Muted, FontWeight.SemiBold));
            foreach (var pin in pins.OrderBy(p => p.Number))
            {
                _panel.Children.Add(PinRow(pin));
            }

            var clearKeys = _measures.Keys.Of("measure.clear");
            var clear = SmallButton(clearKeys is null ? "Clear them" : $"Clear them ({clearKeys})", "Measure.clear", _measures.Clear).Named("Clear the pinned measurements", clearKeys);
            _panel.Children.Add(clear);
        }
    }

    /// <summary>A reading: its label, its figures as buttons that copy, and its note.</summary>
    private Control Row(Reading reading, string name, string? of = null)
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceXs, Name = name };
        var label = Ui.Text(reading.Label, Tokens.TextSmall, Tokens.Muted);
        label.MinWidth = 96;
        row.Children.Add(label);
        for (var i = 0; i < reading.Figures.Count; i++)
        {
            var figure = reading.Figures[i];
            if (i > 0 && figure.Prefix is null)
            {
                row.Children.Add(Ui.Text("×", Tokens.TextSmall, Tokens.Muted)); // a size: one side × the other
            }

            if (figure.Prefix is { } prefix)
            {
                row.Children.Add(Ui.Text(prefix, Tokens.TextSmall, Tokens.Muted));
            }

            // Called by the figure, then what it is (the reading's label, its prefix, which of several), and whose, for a pin:
            // the figures of one view are told apart by ear as by eye.
            var which = string.Join(", ", new[] { reading.Label, Said(figure.Prefix), reading.Figures.Count > 1 && figure.Prefix is null ? $"{i + 1} of {reading.Figures.Count}" : null, of }
                .Where(w => !string.IsNullOrEmpty(w)));
            row.Children.Add(FigureButton(figure, $"{name}.{i}").Named($"{figure.Text}: {which}"));
        }

        if (reading.Note is { } note)
        {
            row.Children.Add(Ui.Text(note, Tokens.TextSmall, Tokens.Muted));
        }

        if (reading.Fault && _report() is { } report)
        {
            // Not measured for a bug in Kerf or a fault in Swarf: reported, never a refusal of the shape.
            var button = Ui.Button("Report a problem…", report);
            button.Name = $"{name}.report";
            row.Children.Add(button);
        }

        return row;
    }

    // A figure's prefix as words, for assistive technology: a size's L, W and H, and an axis's letter, say what they are.
    private static string? Said(string? prefix) => prefix?.Trim() switch
    {
        "L" => "length, along X",
        "W" => "width, along Y",
        "H" => "height, along Z",
        "X" or "Y" or "Z" => $"along {prefix.Trim()}",
        var other => other,
    };

    /// <summary>A figure as a flat button showing it; a click copies it, with its unit, as the app's other copies do.</summary>
    private Button FigureButton(Figure figure, string name)
    {
        var button = new Button
        {
            Content = Ui.Text(figure.Text, Tokens.TextBody, Tokens.Text, FontWeight.Medium), Padding = new Thickness(4, 1), MinHeight = 0,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(Tokens.RadiusS), Name = name,
            Classes = { "flat" }, VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(button, $"Copy {figure.Text}");
        button.Click += async (_, _) =>
        {
            LastCopied = figure.Text;
            _copied.Text = $"Copied {figure.Text}";
            _copied.IsVisible = true;
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(Core.Values.InWords.Shown(figure.Text));
            }
        };
        return button;
    }

    /// <summary>A kept measurement: its number as the view labels it, what it says now (or, plainly, why it can't), what
    /// it said before a change, and a × to stop keeping it.</summary>
    private Control PinRow(Pin pin)
    {
        var remove = Ui.IconButton(Icons.X, $"Unpin measurement {pin.Number}", () => _measures.Unpin(pin.Number), $"Measure.unpin.{pin.Number}");
        remove.Padding = new Thickness(3);
        remove.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(remove, Dock.Right);
        var number = Ui.Text($"{pin.Number}", Tokens.TextSmall, Tokens.Muted, FontWeight.SemiBold);
        number.VerticalAlignment = VerticalAlignment.Top;
        number.Margin = new Thickness(0, 3, Tokens.SpaceS, 0);
        DockPanel.SetDock(number, Dock.Left);
        var body = new StackPanel { Spacing = 0 };
        var m = pin.Measured;
        if (pin.State == PinState.Current && m.Readings.Count > 0)
        {
            body.Children.Add(Row(m.Readings[0], $"Measure.pin.{pin.Number}", $"pinned measurement {pin.Number}"));
        }
        else
        {
            body.Children.Add(Wrapped(m.Problem ?? m.Headline, pin.State == PinState.Working ? Tokens.Muted : Tokens.Warning, $"Measure.pin.{pin.Number}.problem"));
        }

        var about = m.Title + (pin.Was is { } was ? $"; was {was} before the model changed" : "");
        body.Children.Add(Wrapped(about, Tokens.Muted, $"Measure.pin.{pin.Number}.about"));
        if (pin.Followed)
        {
            // A guess, so a warning: its colour, its icon and its words, until it's pinned again or removed.
            var text = Wrapped($"Followed by its number into the changed shape: check it is still the one you meant. In the view it's dashed and marked {ModelView.FollowedMark}; " +
                               "pick it and pin it again to make it certain.", Tokens.Warning, $"Measure.pin.{pin.Number}.followed");
            var icon = Icons.Create(Icons.CircleAlert, 12, Tokens.Warning);
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(0, 2, Tokens.SpaceXs, 0);
            DockPanel.SetDock(icon, Dock.Left);
            body.Children.Add(new DockPanel { Children = { icon, text }, Name = $"Measure.pin.{pin.Number}.check" });
        }

        return new DockPanel { Children = { remove, number, body }, Name = $"Measure.pinned.{pin.Number}" };
    }

    private static Button SmallButton(string text, string name, Action click)
    {
        var button = new Button
        {
            Content = Ui.Text(text, Tokens.TextSmall), Padding = new Thickness(8, 3), CornerRadius = new CornerRadius(Tokens.RadiusS), Name = name,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        button.Click += (_, _) => click();
        return button;
    }

    private static TextBlock Wrapped(string text, string colour, string name)
    {
        var t = Ui.Text(text, Tokens.TextSmall, colour);
        t.TextWrapping = TextWrapping.Wrap;
        t.TextTrimming = TextTrimming.None;
        t.Name = name;
        return t;
    }
}
