using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Kerf.Swarf.App.Views;
using Xunit;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Tests;

/// <summary>Shortcuts named and recognised as the maker's platform does: Cmd and Option on a Mac, Ctrl and Alt elsewhere.</summary>
public sealed class ShortcutTests
{
    [Theory]
    [InlineData("Ctrl+K", false, null, "Ctrl+K")]
    [InlineData("Ctrl+Shift+S", false, null, "Ctrl+Shift+S")]
    [InlineData("Ctrl+Y", false, "Cmd+Shift+Z", "Ctrl+Y")]
    [InlineData("Ctrl+K", true, null, "Cmd+K")]
    [InlineData("Ctrl+Shift+S", true, null, "Cmd+Shift+S")]
    [InlineData("Ctrl+Y", true, "Cmd+Shift+Z", "Cmd+Shift+Z")]
    [InlineData("Alt+Up", false, null, "Alt+Up")]
    [InlineData("Alt+Up", true, null, "Option+Up")]
    [InlineData("L or Alt+wheel", true, null, "L or Option+wheel")]
    [InlineData("F", true, null, "F")]
    public void Shortcuts_read_as_the_platform_names_them(string shortcut, bool cmd, string? mac, string expected) =>
        Assert.Equal(expected, Ui.Keys(shortcut, cmd, mac));

    // The headless platform has a PC's keys, so its command key is Ctrl and its labels must say so.
    [AvaloniaFact]
    public void The_headless_platform_names_Ctrl() => Assert.Equal("Ctrl+K", Ui.Keys("Ctrl+K"));

    [AvaloniaTheory]
    [InlineData(KeyModifiers.Control, Key.V, true)]
    [InlineData(KeyModifiers.Shift, Key.Insert, true)]
    [InlineData(KeyModifiers.None, Key.V, false)]
    [InlineData(KeyModifiers.Control, Key.C, false)]
    public void Paste_is_the_platforms_own_gesture(KeyModifiers modifiers, Key key, bool paste) =>
        Assert.Equal(paste, Ui.IsPaste(new KeyEventArgs { Key = key, KeyModifiers = modifiers }));
}
