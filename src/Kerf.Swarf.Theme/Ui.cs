using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Kerf.Swarf.Theme;

/// <summary>Small builders for the app's controls, so every view uses the tokens (C16) the same way.</summary>
public static class Ui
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

    /// <summary>Whether a key press should go to a text box rather than act as a shortcut.</summary>
    public static bool Typing(TopLevel? top) => top?.FocusManager?.GetFocusedElement() is TextBox;

    /// <summary>Whether a control does its own cut, copy and paste: a text box, or text that can be selected (people copy
    /// errors into bug reports). Clicking such text gives it the focus, so the focus says whose the keys are.</summary>
    public static bool CopiesItself(object? focused) => focused is TextBox or SelectableTextBlock;

    // Either key counts, so a Mac's Cmd and a PC keyboard's Ctrl both work wherever Swarf runs.
    public static bool Ctrl(KeyEventArgs e) => e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);

    /// <summary>True where the command key is Cmd: macOS, and the browser app on a Mac or iPad. Avalonia's own hotkey
    /// settings decide it, not the operating system, because the browser app runs on "browser" wherever it is.</summary>
    public static bool CommandIsCmd =>
        Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers == KeyModifiers.Meta;

    /// <summary>A shortcut as the maker's keyboard names it: shortcuts are written with Ctrl and Alt, which read Cmd and
    /// Option on a Mac.
    /// <paramref name="mac"/> is for the few whose Mac convention is a different key altogether (redo is Cmd+Shift+Z).</summary>
    public static string Keys(string shortcut, string? mac = null) => Keys(shortcut, CommandIsCmd, mac);

    public static string Keys(string shortcut, bool cmd, string? mac = null) =>
        !cmd ? shortcut : mac ?? shortcut.Replace("Ctrl+", "Cmd+", StringComparison.Ordinal).Replace("Alt+", "Option+", StringComparison.Ordinal);

    /// <summary>True for the platform's own paste gestures, the ones a text box pastes with: Cmd+V on a Mac, Ctrl+V or
    /// Shift+Insert elsewhere. A fixed Ctrl+V missed every paste on a Mac.</summary>
    public static bool IsPaste(KeyEventArgs e) =>
        Application.Current?.PlatformSettings?.HotkeyConfiguration.Paste.Any(g => g.Matches(e)) == true;
}
