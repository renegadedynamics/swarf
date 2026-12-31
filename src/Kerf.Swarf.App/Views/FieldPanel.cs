using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// How the inspector looks, the maker's choice (kept on this computer, never in the document): whether what each value
/// means is in view, or only when asked for by its name; and whether it is spaced for a finger, or close together for a
/// mouse. Problems and warnings are no part of it: they show whatever is chosen.
/// </summary>
internal sealed record PanelLook(bool Explained, bool Compact)
{
    /// <summary>As Swarf starts: everything explained, and room for a finger.</summary>
    public static readonly PanelLook Usual = new(true, false);

    /// <summary>The explanations opened one at a time, by the words of each, while the others are put away: kept here, as
    /// the inspector is built again after every edit.</summary>
    public HashSet<string> Opened { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// A parameter's name, what it means, and its editor. One above another, or in a compact inspector the name beside an
/// editor of one box. It follows the look by an inherited property, so changing the look builds nothing again: a box
/// being typed in keeps its text and the focus.
/// </summary>
internal sealed class FieldPanel : Panel
{
    public static readonly AttachedProperty<PanelLook> LookProperty =
        AvaloniaProperty.RegisterAttached<FieldPanel, Control, PanelLook>("Look", PanelLook.Usual, inherits: true);

    private const double Gap = 2, WidestName = 130, NarrowestBeside = 200;

    private readonly TextBlock _name;
    private readonly TextBlock? _help;
    private readonly Control _editor;
    private readonly Control? _box;
    private bool _beside;

    static FieldPanel() => AffectsMeasure<FieldPanel>(LookProperty);

    public FieldPanel(TextBlock name, TextBlock? help, Control editor)
    {
        (_name, _help, _editor) = (name, help, editor);
        name.TextWrapping = TextWrapping.Wrap; // beside its box a long name has little room, and mustn't be cut short
        Children.Add(name);
        if (help is not null)
        {
            Children.Add(help);
            Explain(name, help);
        }

        Children.Add(editor);

        // The one box it can stand beside. An editor of several (a selector, a point, a drawing's text) needs the width.
        var parts = new ILogical[] { editor }.Concat(editor.GetLogicalDescendants()).ToList();
        var boxes = parts.OfType<Control>().Where(c => c is TextBox or ComboBox or CheckBox or Slider or NumericUpDown).ToList();
        _box = boxes is [var only] && only is not TextBox { AcceptsReturn: true } && !parts.OfType<FieldPanel>().Any() ? only : null;
    }

    /// <summary>
    /// Ties an explanation to the name it is about: in view, or put away and shown by hovering the name, or by pressing it,
    /// which works on a touch screen too, where there are no tooltips.
    /// </summary>
    public static void Explain(TextBlock name, TextBlock help)
    {
        var words = help.Text ?? "";
        void Show()
        {
            var look = help.GetValue(LookProperty);
            help.IsVisible = look.Explained || look.Opened.Contains(words);
            ToolTip.SetTip(name, help.IsVisible ? null : words);
            AutomationProperties.SetHelpText(name, help.IsVisible ? null : words);
            // Without a background only the letters themselves would take the pointer.
            name.Background = look.Explained ? null : Brushes.Transparent;
            name.Cursor = look.Explained ? null : new Cursor(StandardCursorType.Help);
        }

        help.PropertyChanged += (_, e) =>
        {
            if (e.Property == LookProperty)
            {
                Show();
            }
        };
        name.PointerPressed += (_, e) =>
        {
            var look = help.GetValue(LookProperty);
            if (look.Explained || !e.GetCurrentPoint(name).Properties.IsLeftButtonPressed)
            {
                return;
            }

            if (!look.Opened.Remove(words))
            {
                look.Opened.Add(words);
            }

            ToolTip.SetIsOpen(name, false);
            Show();
            e.Handled = true;
        };
        Show();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = availableSize.Width;
        _beside = GetValue(LookProperty).Compact && _box is not null && double.IsFinite(width) && width >= NarrowestBeside;
        _help?.Measure(new Size(width, double.PositiveInfinity));
        var help = _help is { IsVisible: true } ? _help.DesiredSize.Height + Gap : 0;
        if (_beside)
        {
            var side = NameWidth(width);
            _name.Measure(new Size(side, double.PositiveInfinity));
            _editor.Measure(new Size(width - side - Tokens.SpaceS, double.PositiveInfinity));
            return new Size(width, Math.Max(_name.DesiredSize.Height, _editor.DesiredSize.Height) + help);
        }

        _name.Measure(new Size(width, double.PositiveInfinity));
        _editor.Measure(new Size(width, double.PositiveInfinity));
        return new Size(Math.Max(_name.DesiredSize.Width, Math.Max(_editor.DesiredSize.Width, _help?.DesiredSize.Width ?? 0)),
                        _name.DesiredSize.Height + Gap + help + _editor.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = finalSize.Width;
        var help = _help is { IsVisible: true } ? _help.DesiredSize.Height : 0;
        if (_beside)
        {
            // Level with the box itself, not with the middle of it and a problem said under it.
            var side = NameWidth(width);
            var name = _name.DesiredSize.Height;
            _name.Arrange(new Rect(0, Math.Max(0, (_box!.DesiredSize.Height - name) / 2), side, name));
            _editor.Arrange(new Rect(side + Tokens.SpaceS, 0, width - side - Tokens.SpaceS, _editor.DesiredSize.Height));
            // Under both, across the whole width: beside the box it would be many short lines.
            _help?.Arrange(new Rect(0, Math.Max(name, _editor.DesiredSize.Height) + Gap, width, help));
            return finalSize;
        }

        var y = _name.DesiredSize.Height + Gap;
        _name.Arrange(new Rect(0, 0, width, _name.DesiredSize.Height));
        if (help > 0)
        {
            _help!.Arrange(new Rect(0, y, width, help));
            y += help + Gap;
        }

        _editor.Arrange(new Rect(0, y, width, _editor.DesiredSize.Height));
        return finalSize;
    }

    private static double NameWidth(double width) => Math.Min(WidestName, Math.Round(width * 0.36));
}
