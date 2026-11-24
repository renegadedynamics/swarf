using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    // ----- The maker's keys and the way the view moves (C15, proposed): the machine's preferences, never the document's

    private KeyTable _keys = KeyTable.Defaults;
    private Border? _keysBorder;
    private KeysPage? _keysPage;

    /// <summary>The key table in use: Swarf's defaults with the maker's changes over them.</summary>
    internal KeyTable Keys => _keys;

    /// <summary>The keys and navigation page, while it's open (for tests).</summary>
    internal KeysPage? KeysPage => _keysBorder is { IsVisible: true } ? _keysPage : null;

    private const string NavigationKey = "view.navigation", ZoomReversedKey = "view.zoom-reversed", ZoomToPointerKey = "view.zoom-to-pointer",
                         ScrollPansKey = "view.scroll-pans";

    /// <summary>The maker's keys and way of moving the view, from the preferences: what can't be read is said, and Swarf's
    /// own used in its place (wrong must be loud). A key kept for a command Swarf hasn't got is said too, and listed in the
    /// keys page.</summary>
    private void RestoreKeys()
    {
        var (table, problem) = KeyTable.Read(Preferences);
        _keys = table;
        if (problem is not null)
        {
            ShowMessage(problem, error: false, warning: true);
        }
        else if (_keys.Orphans(PaletteItems()) is { Count: > 0 } orphans)
        {
            ShowMessage($"{(orphans.Count == 1 ? "A key you set is" : $"{orphans.Count} keys you set are")} kept for a command Swarf hasn't got " +
                        $"({string.Join(", ", orphans.Select(o => $"“{o.Command}”"))}), so {(orphans.Count == 1 ? "it does" : "they do")} nothing: " +
                        "Keys and navigation… in the palette lists them.", error: false, warning: true);
        }

        var preset = Preferences?.Get(NavigationKey);
        var found = Navigation.Find(preset);
        if (preset is not null && found is null)
        {
            ShowMessage($"The way of moving the view kept on this machine (“{preset}”) isn't one Swarf has, so Swarf's own is used: left drag orbits, " +
                        "right or middle drag pans. Keys and navigation… in the palette chooses another.", error: false, warning: true);
        }

        Model.Session.Navigation = new NavigationSettings(found ?? Navigation.Swarf, Preferences?.Get(ZoomReversedKey) == "yes",
                                                          Preferences?.Get(ZoomToPointerKey) != "no", Preferences?.Get(ScrollPansKey) == "yes");
    }

    private void KeepKeys(KeyTable table)
    {
        _keys = table;
        if (Preferences is { } preferences)
        {
            table.Write(preferences);
        }
    }

    private void Steer(NavigationSettings settings)
    {
        Model.Session.Navigation = settings;
        if (Preferences is { } preferences)
        {
            preferences.Set(NavigationKey, settings.Preset.Key);
            preferences.Set(ZoomReversedKey, settings.ReverseZoom ? "yes" : "no");
            preferences.Set(ZoomToPointerKey, settings.ZoomToPointer ? "yes" : "no");
            preferences.Set(ScrollPansKey, settings.ScrollPans ? "yes" : "no");
        }
    }

    /// <summary>Opens the keys and navigation page in the sidebar.</summary>
    public void ShowKeys()
    {
        _keysPage = new KeysPage(PaletteItems, () => _keys, KeepKeys, () => Model.Session.Navigation, Steer, CloseKeys);
        _keysBorder!.Child = _keysPage;
        _keysBorder.IsVisible = true;
    }

    private void CloseKeys()
    {
        if (_keysBorder is not null)
        {
            _keysBorder.IsVisible = false;
            _keysBorder.Child = null;
        }

        _keysPage = null;
        _graph.Focus();
    }

    /// <summary>Where the page is shown: a panel in the sidebar, under the palette, made by the constructor.</summary>
    private Border KeysBorder() => _keysBorder = new Border
    {
        IsVisible = false, Padding = new Thickness(Tokens.SpaceM), Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS),
        CornerRadius = new CornerRadius(Tokens.RadiusM), BorderThickness = new Thickness(1), Name = "Keys",
    }.Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Accent);

    /// <summary>
    /// The maker's keys, asked after the focused control and sketch mode have had theirs, before the window's own
    /// handler: a key the maker gave a command, or one Swarf adds (Shift+E for Extrude), runs that command as the palette
    /// runs it (or says why it can't); a default the maker moved to another key does nothing. Every other key goes on as
    /// it always did.
    /// </summary>
    private bool MakersKey(KeyEventArgs e)
    {
        if (KeyChord.Of(e) is not { } chord || KeyTable.Fixed(chord) is not null || !_keys.Concerns(chord))
        {
            return false;
        }

        var applied = PaletteItems();
        if (KeyTable.Bound(applied, chord) is { } bound)
        {
            Ui.Run(() => bound.Invoke(Say));
            return true;
        }

        return KeyTable.Freed(applied, chord);
    }
}
