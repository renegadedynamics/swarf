using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The VS Code viewer's keys (C15's keys and navigation; the roadmap's keys step 5): the extension contributes
/// keybindings for the roll and Level the view, active only while the viewer is focused, so VS Code's own Keyboard
/// Shortcuts is where a maker changes them; each is held to Swarf's own keys for the same command, so the viewer and the
/// app never differ.
/// </summary>
public sealed class VsCodeKeysTests
{
    // VS Code writes keys lower-case, Shift before Alt ("shift+alt+left"); Swarf's chords read either way.
    private static KeyChord Chord(string vscode) =>
        KeyChord.Parse(string.Join("+", vscode.Split('+').Select(p => p switch
        {
            "ctrl" or "cmd" => "Ctrl",
            "alt" => "Alt",
            "shift" => "Shift",
            _ => char.ToUpperInvariant(p[0]) + p[1..],
        }))) ?? throw new InvalidOperationException(vscode);

    [Fact]
    public void Each_viewer_command_has_swarfs_own_keys_as_its_vs_code_keybindings_while_the_viewer_is_focused()
    {
        var extension = File.ReadAllText(Path.Combine(GuidePage.Root, "vscode", "src", "extension.ts"));
        var ids = Regex.Matches(extension, @"'(?<command>swarf\.viewer\.\w+)': '(?<id>[\w.-]+)'").ToDictionary(m => m.Groups["command"].Value, m => m.Groups["id"].Value);
        Assert.Equal(["view.level", "view.roll-left", "view.roll-left-90", "view.roll-right", "view.roll-right-90"], ids.Values.Order(StringComparer.Ordinal));

        using var package = JsonDocument.Parse(File.ReadAllText(Path.Combine(GuidePage.Root, "vscode", "package.json")));
        var contributes = package.RootElement.GetProperty("contributes");
        var bindings = contributes.GetProperty("keybindings").EnumerateArray().ToList();
        foreach (var (command, id) in ids)
        {
            var given = bindings.Where(b => b.GetProperty("command").GetString() == command).ToList();
            // Only while the viewer is the active editor and the focus isn't in a box, the side bar or a panel: the active
            // editor stays the viewer while the maker types in the Explorer or Search, which must keep Alt with the arrows.
            Assert.All(given, b => Assert.Equal("activeWebviewPanelId == 'swarf.viewer' && !inputFocus && !sideBarFocus && !panelFocus && !auxiliaryBarFocus",
                                                b.GetProperty("when").GetString()));
            Assert.All(given, b => Assert.False(b.TryGetProperty("mac", out _))); // VS Code's alt is a Mac's Option already
            // Swarf's own keys for it, but a stand-in for a browser's Back: VS Code's keybinding wins in its own webview.
            var own = SwarfKeys.Rows.Where(r => r.Command == id && !r.Quiet && !r.StandIn).Select(r => r.Chord).ToHashSet();
            Assert.True(own.SetEquals(given.Select(b => Chord(b.GetProperty("key").GetString()!))), $"{command}'s keys differ from Swarf's own for {id}.");
            Assert.Contains(contributes.GetProperty("commands").EnumerateArray(), c => c.GetProperty("command").GetString() == command);
        }
    }
}
