using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App;

/// <summary>
/// A command's keys as the maker reads them, wherever words or a tooltip name them (the problems' buttons, the measure
/// panel's, the status line, the view's notes): read from the window's key table as it is now, with the labels the
/// maker's layout gives, so words never name a key the maker moved or a US label as if it were right. One for each window
/// (<see cref="MainView"/>'s), never shared; <see cref="Changed"/> tells what shows keys once to show them again.
/// </summary>
public sealed class KeyNames(Func<KeyTable> table, KeyLabels labels)
{
    /// <summary>Swarf's own keys, nothing learnt: what a view shows before a window gives it its own.</summary>
    public static KeyNames Swarfs { get; } = new(() => KeyTable.Defaults, KeyLabels.None);

    /// <summary>Raised when the keys or a label changed: whatever names keys once (a tooltip) names them again.</summary>
    public event Action? Changed;

    /// <summary>A command's keys now, as the platform names them ("Cmd+E" on a Mac), or null for none.</summary>
    public string? Of(string command) => table().Shown(command, labels) is { } keys ? Ui.Keys(keys) : null;

    /// <summary>A command's keys in brackets after a space (" (Shift+M)"), or nothing where it has none.</summary>
    public string Bracketed(string command) => Of(command) is { } keys ? $" ({keys})" : "";

    /// <summary>A text the state made with the placeholders it names keys by (<see cref="State.KeyText"/>) filled from the
    /// keys as they are now.</summary>
    public string Fill(string text) => State.KeyText.Fill(text, Of);

    /// <summary>Says the keys changed.</summary>
    internal void Changes() => Changed?.Invoke();
}
