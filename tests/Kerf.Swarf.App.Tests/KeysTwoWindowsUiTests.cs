using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;
using static Kerf.Swarf.App.Tests.FocusKeysUiTests;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Two Swarf windows at once, headless, sharing one preferences file (C15): a window takes up the keys and the mouse the
/// other kept as it is activated and as the keys page opens, said on the status line, the page's question about the
/// keys it had dropped and the page shown once; a change of the mouse writes only what changed, so the other's stays; a
/// change of the same key or setting in both said in the banner; a read again only reading, and saying a problem once.
/// </summary>
public sealed class KeysTwoWindowsUiTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "swarf-keys-two-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static KeyChord K(string text) => KeyChord.Parse(text) ?? throw new InvalidOperationException(text);

    private async Task<(Window Window, MainView View)> Open()
    {
        var preferences = new FilePreferences(_folder);
        preferences.Set("welcome-seen", "yes");
        preferences.Set(FirstRun.ProgramPreference, "answered");
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles()) { Head = KeyHead.Desktop, Platform = KeyPlatform.Windows };
        view.UsePreferences(preferences);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        await Settle(window, view);
        return (window, view);
    }

    [AvaloniaFact]
    public async Task A_window_takes_up_the_other_windows_keys_as_it_is_activated_and_its_page_drops_what_it_asked()
    {
        var (windowA, a) = await Open();
        var (windowB, b) = await Open();

        // B asks about a set's clashes with a key of its own: F given to Hide or show what's picked, which Fusion gives Fit.
        b.KeepKeys(b.Keys.Give("view.hide-picked", KeyContext.View, K("F"), add: false));
        b.ShowKeys();
        await Settle(windowB, b);
        var page = b.KeysPage!;
        page.ChooseSet("fusion");
        Assert.NotNull(page.Asking);

        windowA.Activate(); // the maker goes to the other window, and changes a key there
        await Settle(windowA, a);
        a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
        await Settle(windowA, a);
        Assert.DoesNotContain("Shift+J", b.Keys.Shown("view.fit") ?? "", StringComparison.Ordinal); // not until it's activated

        var before = page.Rebuilds;
        windowB.Activate();
        await Settle(windowB, b);
        Assert.Contains("Shift+J", b.Keys.Shown("view.fit") ?? "", StringComparison.Ordinal);
        Assert.Equal("F", b.Keys.Shown("view.hide-picked")); // its own still kept
        Assert.Contains("From another Swarf window", b.Model.Note, StringComparison.Ordinal);
        Assert.Null(page.Asking);
        Assert.Equal(1, page.Rebuilds - before);

        // Taken up as kept, so a change in B now puts nothing of A's back, and says no conflict.
        b.KeepKeys(b.Keys.Give("view.peel", KeyContext.View, K("Shift+P"), add: true));
        await Settle(windowB, b);
        Assert.DoesNotContain("another Swarf window too", Banners(b), StringComparison.Ordinal);
        windowA.Close();
        windowB.Close();
    }

    [AvaloniaFact]
    public async Task The_keys_page_opening_takes_up_the_other_windows_keys()
    {
        var (windowA, a) = await Open();
        var (windowB, b) = await Open();
        a.KeepKeys(a.Keys.WithSet(KeySets.Find("onshape")!));
        b.ShowKeys();
        await Settle(windowB, b);
        Assert.Equal("onshape", b.Keys.Set);
        Assert.Equal("Onshape", Find<ComboBox>(b, "KeySet").SelectedItem);
        windowA.Close();
        windowB.Close();
    }

    [AvaloniaFact]
    public async Task One_commands_keys_changed_in_both_the_later_wins_and_the_banner_says_what_it_replaced()
    {
        var (windowA, a) = await Open();
        var (windowB, b) = await Open();
        a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
        b.KeepKeys(b.Keys.Give("view.fit", KeyContext.View, K("Shift+K"), add: false));
        await Settle(windowB, b);
        var said = Banners(b);
        Assert.Contains("were changed in another Swarf window too", said, StringComparison.Ordinal);
        Assert.Contains("Shift+J", said, StringComparison.Ordinal);
        Assert.Equal("Shift+K", KeyTable.Read(new FilePreferences(_folder), KeyPlace.Default).Table.Shown("view.fit"));
        windowA.Close();
        windowB.Close();
    }

    [AvaloniaFact]
    public async Task A_mouse_chosen_in_one_and_the_zoom_changed_in_the_other_are_both_kept()
    {
        var (windowA, a) = await Open();
        var (windowB, b) = await Open();
        a.Steer(a.Model.Session.Navigation with { Preset = Navigation.Find("fusion")! });
        b.Steer(b.Model.Session.Navigation with { ReverseZoom = true });
        await Settle(windowB, b);
        var kept = new FilePreferences(_folder);
        Assert.Equal("fusion", kept.Get("view.navigation"));
        Assert.Equal("yes", kept.Get("view.zoom-reversed"));
        Assert.Equal("fusion", b.Model.Session.Navigation.Preset.Key); // taken up as it wrote
        Assert.DoesNotContain("another Swarf window too", Banners(b), StringComparison.Ordinal);

        windowA.Activate();
        await Settle(windowA, a);
        Assert.True(a.Model.Session.Navigation.ReverseZoom);
        Assert.Contains("From another Swarf window", a.Model.Note, StringComparison.Ordinal);

        // The same setting changed in both: the later wins, and is said.
        a.Steer(a.Model.Session.Navigation with { Preset = Navigation.Find("onshape")! });
        b.Steer(b.Model.Session.Navigation with { Preset = Navigation.Find("solidworks")! });
        await Settle(windowB, b);
        Assert.Contains("changed in another Swarf window too", Banners(b), StringComparison.Ordinal);
        Assert.Equal("solidworks", new FilePreferences(_folder).Get("view.navigation"));
        windowA.Close();
        windowB.Close();
    }

    [AvaloniaFact]
    public async Task Activated_with_keys_that_cant_be_read_it_writes_nothing_and_says_so_once()
    {
        var (windowA, a) = await Open();
        new FilePreferences(_folder).Set(KeyTable.Preference, "not keys");
        var file = Path.Combine(_folder, "preferences.json");
        var before = File.ReadAllText(file);
        a.TakeUpKeys();
        a.TakeUpKeys();
        await Settle(windowA, a);
        Assert.Single(Banners(a).Split(" | "), t => t.Contains("couldn't be read", StringComparison.Ordinal));
        Assert.Equal(before, File.ReadAllText(file));
        windowA.Close();
    }
}
