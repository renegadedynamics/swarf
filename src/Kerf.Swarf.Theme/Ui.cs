using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Kerf.Swarf.Theme;

/// <summary>Which keys the focused control keeps for itself (<see cref="Ui.KeysOf"/>).</summary>
public enum FocusKeys
{
    /// <summary>None: the focus is on something about the node (the graph, the view, the problems list), or nowhere.
    /// Every key that acts on the node does.</summary>
    None,

    /// <summary>Enter and Space, which press it: a plain push button. It holds nothing to delete, cut, copy or paste, so
    /// those keys act on the node, as they would have before the button was clicked.</summary>
    Press,

    /// <summary>All of them: a control that holds a value of its own (a text box, selectable text, a checkbox, a radio
    /// button, a toggle, a combo box or its open list, a slider), or any control the rule doesn't know.</summary>
    All,
}

/// <summary>Small builders for the app's controls, so every view uses the tokens (C16) the same way.</summary>
public static class Ui
{
    /// <summary>
    /// The app's last line of defence for what a control does (the app's <c>FaultNet</c>): given what one of Swarf's
    /// own actions threw, it says it and returns true to carry on, or returns false to let it go (out of memory). Null,
    /// as in the tests, lets everything go, so a throw still fails the test that caused it.
    /// </summary>
    public static Func<Exception, bool>? Catch { get; set; }

    /// <summary>Runs what a control does under <see cref="Catch"/>: Avalonia ends the app on an exception from an input
    /// handler, and gives no public way to wrap a window's input, so the app's own ways in from input come through here.</summary>
    public static void Run(Action action)
    {
        if (Catch is not { } caught)
        {
            action();
            return;
        }

        try
        {
            action();
        }
        catch (Exception e) when (caught(e))
        {
            // Said by the net: the action is dropped, and the app carries on.
        }
    }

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
        button.Click += (_, _) => Run(click);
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

        button.Click += (_, _) => Run(click);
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
                Run(commit);
                e.Handled = true;
            }
        };
        box.LostFocus += (_, _) => Run(commit);
    }

    /// <summary>Whether a key press should go to a text box rather than act as a shortcut.</summary>
    public static bool Typing(TopLevel? top) => top?.FocusManager?.GetFocusedElement() is TextBox;

    /// <summary>
    /// Marks a control whose keys are the selected node's: the graph, the view, a row of the problems list. Each is
    /// about the node, and holds nothing of its own that Delete or Ctrl+C could mean.
    /// </summary>
    public static readonly AttachedProperty<bool> AboutTheNodeProperty =
        AvaloniaProperty.RegisterAttached<InputElement, bool>("AboutTheNode", typeof(Ui));

    /// <summary>Marks <paramref name="control"/> as about the node (<see cref="AboutTheNodeProperty"/>).</summary>
    public static T AboutTheNode<T>(this T control) where T : InputElement
    {
        control.SetValue(AboutTheNodeProperty, true);
        return control;
    }

    /// <summary>
    /// Whose keys are whose: which of the keys that act on the selected node the focused control keeps for itself. The
    /// app's shortcuts are handled at the window, before the focused control sees a key, so they must stand aside for a
    /// control that has a use for it. The rule is by kind, and fails safe: only the controls that are plainly about the
    /// node, nothing focused, and a plain push button give the node its keys; every other control, of any kind, now or
    /// added later, keeps them. A checkbox, a radio button and a toggle are buttons to Avalonia, so "is a Button" would
    /// hand them over; a plain push button is exactly a <see cref="Button"/>.
    /// </summary>
    public static FocusKeys KeysOf(object? focused) => focused switch
    {
        null or TopLevel => FocusKeys.None,
        AvaloniaObject o when o.GetValue(AboutTheNodeProperty) => FocusKeys.None,
        Button b when b.GetType() == typeof(Button) => FocusKeys.Press,
        _ => FocusKeys.All,
    };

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
