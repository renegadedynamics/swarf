using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.App.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>Small builders for the app's controls, so every view uses the tokens (C16) the same way.</summary>
internal static class Ui
{
    public static TextBlock Text(string text, double size = Tokens.TextBody, string colour = Tokens.Text, FontWeight weight = FontWeight.Normal) =>
        new TextBlock { Text = text, FontSize = size, FontWeight = weight, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }
            .Token(TextBlock.ForegroundProperty, colour);

    public static TextBlock Label(string text) => Text(text, Tokens.TextSmall, Tokens.Muted);

    /// <summary>A flat button with an icon and a tooltip, which names its shortcut if it has one.</summary>
    public static Button IconButton(string icon, string tip, Action click, string? name = null)
    {
        var button = new Button
        {
            Content = Icons.Create(icon),
            Padding = new Thickness(6),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(Tokens.RadiusS),
            Name = name,
            Classes = { "flat" },
        };
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>A text button in the accent, for the main choice in a prompt.</summary>
    public static Button Button(string text, Action click, bool accent = false)
    {
        var button = new Button { Content = text, Padding = new Thickness(10, 4), CornerRadius = new CornerRadius(Tokens.RadiusS), FontSize = Tokens.TextBody };
        if (accent)
        {
            button.Classes.Add("accent");
        }

        button.Click += (_, _) => click();
        return button;
    }

    public static Border Rule() => new Border { Height = 1 }.Token(Border.BackgroundProperty, Tokens.Border);

    /// <summary>Whether a key press should go to a text box rather than act as a shortcut.</summary>
    /// <summary>Runs <paramref name="commit"/> when a text box's edit is done: Enter, or the focus leaving it.</summary>
    public static void OnCommit(TextBox box, Action commit)
    {
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                commit();
                e.Handled = true;
            }
        };
        box.LostFocus += (_, _) => commit();
    }

    public static bool Typing(TopLevel? top) => top?.FocusManager?.GetFocusedElement() is TextBox;

    public static bool Ctrl(KeyEventArgs e) => e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
}
