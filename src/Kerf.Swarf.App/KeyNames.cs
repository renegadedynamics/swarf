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

    /// <summary>A command's keys that reach it in sketch mode, where a tool's key comes first (G is the Polygon tool's), or
    /// null for none.</summary>
    public string? InSketchMode(string command) => table().ShownWhere(command, KeyTable.InSketchMode, labels) is { } keys ? Ui.Keys(keys) : null;

    /// <summary>A command's keys in brackets after a space (" (Shift+M)"), or nothing where it has none.</summary>
    public string Bracketed(string command) => Of(command) is { } keys ? $" ({keys})" : "";

    /// <summary>Words the state made, the keys they name by placeholders (<see cref="State.KeyText"/>) named as they are
    /// now. Every place that shows such words fills them so; one that forgot would show the command's words, never a
    /// placeholder, as <see cref="State.Words"/> has no way to a string but this and its own fill.</summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(words))]
    public string? Fill(State.Words? words) => words?.Fill(Of);

    /// <summary>Says the keys changed.</summary>
    internal void Changes() => Changed?.Invoke();
}
