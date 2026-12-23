using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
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

    // Everything said in the banner: what shows, and what waits behind it.
    private static string Said(MainView view) => string.Join(" | ", [Banners(view), .. view.Waiting]);

    private static KeyChord K(string text) => KeyChord.Parse(text) ?? throw new InvalidOperationException(text);

    private Task<(Window Window, MainView View)> Open() => Open(new FilePreferences(_folder), KeyHead.Desktop);

    private static async Task<(Window Window, MainView View)> Open(IPreferences preferences, KeyHead head)
    {
        preferences.Set("welcome-seen", "yes");
        preferences.Set(FirstRun.ProgramPreference, "answered");
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles()) { Head = head, Platform = KeyPlatform.Windows };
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
        Assert.DoesNotContain("another Swarf window too", Said(b), StringComparison.Ordinal);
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
        var said = Said(b);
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
        Assert.DoesNotContain("another Swarf window too", Said(b), StringComparison.Ordinal);

        windowA.Activate();
        await Settle(windowA, a);
        Assert.True(a.Model.Session.Navigation.ReverseZoom);
        Assert.Contains("From another Swarf window", a.Model.Note, StringComparison.Ordinal);
        // Named for what changed there, not the preset, which didn't.
        Assert.Contains("the wheel zooming the other way", a.Model.Note, StringComparison.Ordinal);
        Assert.DoesNotContain("mouse", a.Model.Note, StringComparison.Ordinal);

        // The same setting changed in both: the later wins, and is said.
        a.Steer(a.Model.Session.Navigation with { Preset = Navigation.Find("onshape")! });
        b.Steer(b.Model.Session.Navigation with { Preset = Navigation.Find("solidworks")! });
        await Settle(windowB, b);
        Assert.Contains("changed in another Swarf window too", Said(b), StringComparison.Ordinal);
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
        Assert.Single(Said(a).Split(" | "), t => t.Contains("couldn't be read", StringComparison.Ordinal));
        Assert.Equal(before, File.ReadAllText(file));
        windowA.Close();
    }

    // Two windows over one file (the desktop), or two browser tabs over one store read live.
    private async Task<((Window Window, MainView View) A, (Window Window, MainView View) B)> Two(bool browser)
    {
        if (!browser)
        {
            return (await Open(), await Open());
        }

        var shared = new MemoryPreferences();
        return (await Open(shared, KeyHead.Browser), await Open(shared, KeyHead.Browser));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Keeping_a_key_or_a_mouse_setting_says_what_came_from_another_window_with_it(bool browser)
    {
        var ((windowA, a), (windowB, b)) = await Two(browser);
        a.KeepKeys(a.Keys.WithSet(KeySets.Find("fusion")!));
        a.Steer(a.Model.Session.Navigation with { Preset = Navigation.Find("onshape")! });

        // B, never activated, keeps a key of its own: it has A's keys and mouse with it, and says so.
        b.KeepKeys(b.Keys.Give("view.peel", KeyContext.View, K("Shift+P"), add: true));
        await Settle(windowB, b);
        Assert.Equal("fusion", b.Keys.Set);
        Assert.Equal("onshape", b.Model.Session.Navigation.Preset.Key);
        Assert.Contains("From another Swarf window", b.Model.Note, StringComparison.Ordinal);
        Assert.Contains("keys as in Fusion", b.Model.Note, StringComparison.Ordinal);
        Assert.Contains("the mouse as in Onshape", b.Model.Note, StringComparison.Ordinal);
        Assert.DoesNotContain("Peel", b.Model.Note, StringComparison.Ordinal); // its own change isn't from elsewhere

        // A steers, having B's key with it.
        a.Steer(a.Model.Session.Navigation with { ReverseZoom = true });
        await Settle(windowA, a);
        Assert.Contains("Shift+P", a.Keys.Shown("view.peel") ?? "", StringComparison.Ordinal);
        Assert.Contains("From another Swarf window", a.Model.Note, StringComparison.Ordinal);
        Assert.DoesNotContain("zooming", a.Model.Note, StringComparison.Ordinal); // its own change isn't from elsewhere

        // B resets to the set, not having A's latest: what A kept since stays, and is said.
        a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
        b.KeepKeys(b.Keys.ResetAll());
        await Settle(windowB, b);
        Assert.Contains("Shift+J", b.Keys.Shown("view.fit") ?? "", StringComparison.Ordinal);
        Assert.Contains("From another Swarf window", b.Model.Note, StringComparison.Ordinal);
        Assert.DoesNotContain("Shift+P", b.Keys.Shown("view.peel") ?? "", StringComparison.Ordinal); // its own reset
        windowA.Close();
        windowB.Close();
    }

    [AvaloniaFact]
    public async Task A_change_that_couldnt_be_saved_isnt_put_back_on_activation_nor_said_to_come_from_another_window()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // a folder made read-only by its mode: the Mac and Linux
        }

        var (window, view) = await Open();
        // Older keys and zoom kept in the file, for the changes that can't be saved to be newer than.
        view.KeepKeys(view.Keys.Give("view.peel", KeyContext.View, K("Shift+L"), add: true));
        view.Steer(view.Model.Session.Navigation with { ReverseZoom = false });
        Assert.Equal("no", new FilePreferences(_folder).Get("view.zoom-reversed"));
        File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            view.KeepKeys(view.Keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
            view.Steer(view.Model.Session.Navigation with { ReverseZoom = true });
            view.TakeUpKeys();
            await Settle(window, view);
            Assert.Contains("Shift+J", view.Keys.Shown("view.fit") ?? "", StringComparison.Ordinal);
            Assert.True(view.Model.Session.Navigation.ReverseZoom);
            Assert.DoesNotContain("From another Swarf window", view.Model.Note ?? "", StringComparison.Ordinal);
        }
        finally
        {
            File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        // Writable again, the next change writes them too.
        view.KeepKeys(view.Keys.Give("view.peel", KeyContext.View, K("Shift+P"), add: true));
        await Settle(window, view);
        var kept = new FilePreferences(_folder);
        var keys = KeyTable.Read(kept, KeyPlace.Default).Table;
        Assert.Contains("Shift+J", keys.Shown("view.fit") ?? "", StringComparison.Ordinal);
        Assert.Contains("Shift+P", keys.Shown("view.peel") ?? "", StringComparison.Ordinal);
        Assert.Equal("yes", kept.Get("view.zoom-reversed"));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_key_given_to_two_commands_in_two_windows_is_the_later_givers_and_the_banner_says_so(bool fitFirst)
    {
        var (windowA, a) = await Open();
        var (windowB, b) = await Open();
        var (first, second) = fitFirst ? ("view.fit", "view.peel") : ("view.peel", "view.fit");
        a.KeepKeys(a.Keys.Give(first, KeyContext.View, K("Shift+K"), add: true));
        b.KeepKeys(b.Keys.Give(second, KeyContext.View, K("Shift+K"), add: true));
        await Settle(windowB, b);
        Assert.Contains("Shift+K", b.Keys.Shown(second) ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("Shift+K", b.Keys.Shown(first) ?? "", StringComparison.Ordinal);
        Assert.Contains("was given Shift+K in the view in another Swarf window", Said(b), StringComparison.Ordinal);
        windowA.Close();
        windowB.Close();
    }

    [AvaloniaFact]
    public async Task Forget_forgets_only_the_keys_that_couldnt_be_read_the_page_showed()
    {
        var (windowA, a) = await Open();
        var kept = new FilePreferences(_folder);
        kept.Set(KeyTable.UnreadPreference, "first");
        a.ShowKeys();
        await Settle(windowA, a);
        // Another window sets more aside meanwhile.
        new FilePreferences(_folder).Edit(p => KeyTable.PutUnreadAside(p, "second"));
        a.GetVisualDescendants().OfType<Button>().Single(x => Avalonia.Automation.AutomationProperties.GetName(x) == "Forget the keys that couldn't be read")
         .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(windowA, a);
        Assert.Equal("second", new FilePreferences(_folder).Get(KeyTable.UnreadPreference));
        windowA.Close();
    }

    // A window's preferences that, as the preset is read, have another window choose one: the moment between this one
    // reading what is kept and replacing it.
    private sealed class Racing(FilePreferences inner, Action meanwhile) : IPreferences
    {
        private bool _raced;

        public string? Get(string key)
        {
            var value = inner.Get(key);
            if (key == "view.navigation" && !_raced)
            {
                _raced = true;
                meanwhile();
            }

            return value;
        }

        public void Set(string key, string value) => inner.Set(key, value);

        public T Edit<T>(Func<IPreferences, T> edit) => inner.Edit(edit);
    }

    [AvaloniaFact]
    public void A_preset_swarf_hasnt_got_is_replaced_only_where_no_other_window_chose_one_meanwhile()
    {
        var kept = new FilePreferences(_folder);
        kept.Set("view.navigation", "nonesuch");
        kept.Set("welcome-seen", "yes");
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles()) { Head = KeyHead.Desktop, Platform = KeyPlatform.Windows };
        var preferences = new Racing(new FilePreferences(_folder), () => new FilePreferences(_folder).Set("view.navigation", "fusion"));
        view.UsePreferences(preferences);
        Assert.Equal("fusion", new FilePreferences(_folder).Get("view.navigation"));
        Assert.Equal("fusion", view.Model.Session.Navigation.Preset.Key);
    }

    private FileStream Held() => new(Path.Combine(_folder, "preferences.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

    private Task<(Window Window, MainView View)> OpenWaitingLittle() =>
        Open(new FilePreferences(_folder) { LockWait = TimeSpan.FromMilliseconds(100) }, KeyHead.Desktop);

    private KeyTable Kept() => KeyTable.Read(new FilePreferences(_folder), KeyPlace.Default).Table;

    [AvaloniaFact]
    public async Task A_key_that_couldnt_be_saved_is_merged_entry_by_entry_and_another_windows_later_key_survives()
    {
        // The reviewer's probe: A's Shift+J for Fit can't be saved; B saves Shift+P for Peel; A gives Fit Shift+K too.
        var (windowA, a) = await OpenWaitingLittle();
        var (windowB, b) = await Open();
        using (Held())
        {
            a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
        }

        b.KeepKeys(b.Keys.Give("view.peel", KeyContext.View, K("Shift+P"), add: true));

        // Taken up, B's key is A's too, and A's unsaved key stays its own.
        a.TakeUpKeys();
        await Settle(windowA, a);
        Assert.Contains("Shift+P", a.Keys.Shown("view.peel") ?? "", StringComparison.Ordinal);
        Assert.Contains("Shift+J", a.Keys.Shown("view.fit") ?? "", StringComparison.Ordinal);

        a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+K"), add: true));
        await Settle(windowA, a);
        var kept = Kept();
        Assert.Contains("Shift+P", kept.Shown("view.peel") ?? "", StringComparison.Ordinal);
        Assert.Contains("Shift+J", kept.Shown("view.fit") ?? "", StringComparison.Ordinal);
        Assert.Contains("Shift+K", kept.Shown("view.fit") ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("another Swarf window too", Said(a), StringComparison.Ordinal);
        windowA.Close();
        windowB.Close();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_key_that_couldnt_be_saved_against_another_windows_later_change_of_the_same_command_is_the_later_ones(bool takeUpFirst)
    {
        // The latest act wins: B's Shift+L, saved after A's unsaved Shift+J, over it; then A's new Shift+K, the latest.
        var (windowA, a) = await OpenWaitingLittle();
        var (windowB, b) = await Open();
        using (Held())
        {
            a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
            a.KeepKeys(a.Keys.Give("view.peel", KeyContext.View, K("Shift+Q"), add: true));
        }

        b.KeepKeys(b.Keys.Give("view.fit", KeyContext.View, K("Shift+L"), add: false));
        b.KeepKeys(b.Keys.Give("view.peel", KeyContext.View, K("Shift+R"), add: false));
        if (takeUpFirst)
        {
            a.TakeUpKeys();
            await Settle(windowA, a);
            Assert.Equal("Shift+L", a.Keys.Shown("view.fit"));
            Assert.Equal("Shift+L", Kept().Shown("view.fit"));
            Assert.Contains("Your change to Fit", Said(a), StringComparison.Ordinal);
            Assert.Contains("which couldn't be saved, was replaced by another Swarf window's, made later", Said(a), StringComparison.Ordinal);
            a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+K"), add: true));
            await Settle(windowA, a);
            Assert.Equal(["Shift+K", "Shift+L"], (Kept().Shown("view.fit") ?? "").Split(" or ").Order());
            Assert.DoesNotContain("another Swarf window too", Said(a), StringComparison.Ordinal);
        }
        else
        {
            // Changed again in this act, Fit's keys here are the latest: they win, and what they replaced is said.
            a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+K"), add: true));
            await Settle(windowA, a);
            Assert.Contains("were changed in another Swarf window too, to Shift+L", Said(a), StringComparison.Ordinal);
            var fit = Kept().Shown("view.fit") ?? "";
            Assert.Contains("Shift+K", fit, StringComparison.Ordinal);
            Assert.DoesNotContain("Shift+L", fit, StringComparison.Ordinal);

            // Peel's, changed earlier here and not saved, and not in this act, is older than B's: B's is kept, and said.
            Assert.Equal("Shift+R", Kept().Shown("view.peel"));
            Assert.Contains("Your change to Peel", Said(a), StringComparison.Ordinal);
        }

        windowA.Close();
        windowB.Close();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Saved_now_is_said_only_once_the_keys_that_couldnt_be_saved_are(bool takeUpFirst)
    {
        // The reviewer's probe: A locked out gives Fit Shift+J and turns zoom to the pointer off; B saves Shift+P for
        // Peel; A reverses the zoom.
        var (windowA, a) = await OpenWaitingLittle();
        var (windowB, b) = await Open();
        bool FitSaved() => (Kept().Shown("view.fit") ?? "").Contains("Shift+J", StringComparison.Ordinal);
        void NeverSavedNowUnsaved() => Assert.True(!Said(a).Contains("saved now", StringComparison.Ordinal) || FitSaved(), "saved now said with Fit's key unsaved");
        using (Held())
        {
            a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
            a.Steer(a.Model.Session.Navigation with { ZoomToPointer = false });
        }

        await Settle(windowA, a);
        // Said once, though two changes couldn't be saved.
        Assert.Single(Said(a).Split(" | "), t => t.Contains("couldn't be saved to", StringComparison.Ordinal));
        NeverSavedNowUnsaved();
        b.KeepKeys(b.Keys.Give("view.peel", KeyContext.View, K("Shift+P"), add: true));
        if (takeUpFirst)
        {
            a.TakeUpKeys();
            await Settle(windowA, a);
            NeverSavedNowUnsaved();
        }

        a.Steer(a.Model.Session.Navigation with { ReverseZoom = true });
        await Settle(windowA, a);
        NeverSavedNowUnsaved();
        Assert.True(FitSaved());
        Assert.Contains("Shift+P", Kept().Shown("view.peel") ?? "", StringComparison.Ordinal);
        var kept = new FilePreferences(_folder);
        Assert.Equal(("no", "yes"), (kept.Get("view.zoom-to-pointer"), kept.Get("view.zoom-reversed")));
        Assert.Single(Said(a).Split(" | "), t => t.Contains("are saved now", StringComparison.Ordinal));
        Assert.DoesNotContain("couldn't be saved to", Said(a), StringComparison.Ordinal); // withdrawn, as no longer true
        windowA.Close();
        windowB.Close();
    }

    [AvaloniaFact]
    public async Task A_preference_set_off_the_ui_thread_is_set_on_it_and_saves_the_keys_that_waited()
    {
        // An assistant keeping the maker's own rows, on its own thread, with a key of the window's unsaved.
        var (window, a) = await OpenWaitingLittle();
        var ui = Environment.CurrentManagedThreadId;
        using (Held())
        {
            a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
        }

        int? editedOn = null;
        var set = Task.Run(() => a.Preferences!.Edit(p =>
        {
            editedOn = Environment.CurrentManagedThreadId;
            p.Set("tables", "{}");
            return "kept";
        }), TestContext.Current.CancellationToken);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!set.IsCompleted)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(DateTime.UtcNow < deadline, "the edit never ran");
        }

        Assert.Equal("kept", await set); // the caller hears what was kept, not a failure
        Assert.Equal(ui, editedOn);
        await Settle(window, a);
        Assert.Contains("Shift+J", Kept().Shown("view.fit") ?? "", StringComparison.Ordinal);
        Assert.Equal("{}", new FilePreferences(_folder).Get("tables"));
        Assert.Contains("are saved now", Said(a), StringComparison.Ordinal);
        window.Close();
    }

    private sealed class NoLauncher : ILauncher
    {
        public void Start(System.Diagnostics.ProcessStartInfo start)
        {
        }
    }

    [AvaloniaFact]
    public async Task A_slicer_chosen_that_couldnt_be_saved_is_said()
    {
        var (window, a) = await OpenWaitingLittle();
        var slicers = new SlicerService(Desktop.Linux, [], new NoLauncher(), a.Preferences!, _folder, Path.Combine(_folder, "slicer"));
        using (Held())
        {
            slicers.Choose(new Slicer("PrusaSlicer", "/opt/prusa-slicer"));
        }

        await Settle(window, a);
        Assert.Contains("couldn't be saved", Said(a), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Two_conflicts_on_a_command_in_two_keeps_are_both_said()
    {
        var (windowA, a) = await Open();
        var (windowB, b) = await Open();
        a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: false));
        b.KeepKeys(b.Keys.Give("view.fit", KeyContext.View, K("Shift+K"), add: false));
        a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+L"), add: false));
        b.KeepKeys(b.Keys.Give("view.fit", KeyContext.View, K("Shift+M"), add: false));
        await Settle(windowB, b);
        // Each holds the only record of what the other window gave: neither takes the other's place.
        var said = Said(b).Split(" | ").Where(t => t.Contains("were changed in another Swarf window too", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, said.Count);
        Assert.Contains(said, t => t.Contains("to Shift+J", StringComparison.Ordinal));
        Assert.Contains(said, t => t.Contains("to Shift+L", StringComparison.Ordinal));
        windowA.Close();
        windowB.Close();
    }

    [AvaloniaFact]
    public async Task A_reset_that_meets_another_windows_keys_in_two_contexts_says_both_in_one_message()
    {
        var (windowA, a) = await Open();
        var (windowB, b) = await Open();
        b.KeepKeys(b.Keys.Give("help.welcome", KeyContext.View, K("Ctrl+Shift+F5"), add: true).Give("help.welcome", KeyContext.Everywhere, K("Ctrl+Shift+F6"), add: true));
        a.TakeUpKeys();
        a.KeepKeys(a.Keys.Give("help.welcome", KeyContext.View, K("Ctrl+Shift+F7"), add: true).Give("help.welcome", KeyContext.Everywhere, K("Ctrl+Shift+F8"), add: true));
        b.KeepKeys(b.Keys.Reset("help.welcome")); // B never saw A's
        await Settle(windowB, b);
        var said = Assert.Single(Said(b).Split(" | "), t => t.Contains("another Swarf window too", StringComparison.Ordinal));
        Assert.Contains("in the view were changed in another Swarf window too, to", said, StringComparison.Ordinal);
        Assert.Contains("Ctrl+Shift+F7", said, StringComparison.Ordinal);
        Assert.Contains("everywhere were changed in another Swarf window too, to", said, StringComparison.Ordinal);
        Assert.Contains("Ctrl+Shift+F8", said, StringComparison.Ordinal);
        windowA.Close();
        windowB.Close();
    }

    [AvaloniaFact]
    public async Task A_key_that_couldnt_be_saved_is_saved_by_the_next_preference_written_whatever_it_is()
    {
        var (windowA, a) = await OpenWaitingLittle();
        var (windowB, b) = await Open();
        using (Held())
        {
            a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
        }

        b.KeepKeys(b.Keys.Give("view.peel", KeyContext.View, K("Shift+P"), add: true)); // the store's own copy superseded
        a.Preferences!.Set("theme", "dark");
        await Settle(windowA, a);
        var kept = Kept();
        Assert.Contains("Shift+J", kept.Shown("view.fit") ?? "", StringComparison.Ordinal);
        Assert.Contains("Shift+P", kept.Shown("view.peel") ?? "", StringComparison.Ordinal);
        Assert.Equal("dark", new FilePreferences(_folder).Get("theme"));
        Assert.Contains("are saved now", Said(a), StringComparison.Ordinal);
        windowA.Close();
        windowB.Close();
    }

    [AvaloniaFact]
    public async Task A_mouse_setting_that_couldnt_be_saved_is_replaced_by_another_windows_later_one_and_that_is_said()
    {
        var (windowA, a) = await OpenWaitingLittle();
        var (windowB, b) = await Open();
        using (Held())
        {
            a.Steer(a.Model.Session.Navigation with { Preset = Navigation.Find("fusion")! });
        }

        Assert.Equal("fusion", a.Model.Session.Navigation.Preset.Key);
        b.Steer(b.Model.Session.Navigation with { Preset = Navigation.Find("onshape")! });
        a.TakeUpKeys();
        await Settle(windowA, a);
        Assert.Equal("onshape", a.Model.Session.Navigation.Preset.Key);
        Assert.Contains("the mouse as in a program", Said(a), StringComparison.Ordinal);
        Assert.Contains("which couldn't be saved, was replaced by another Swarf window's", Said(a), StringComparison.Ordinal);
        a.Steer(a.Model.Session.Navigation with { ReverseZoom = true });
        Assert.Equal("onshape", new FilePreferences(_folder).Get("view.navigation"));
        windowA.Close();
        windowB.Close();
    }

    [AvaloniaFact]
    public async Task A_key_that_couldnt_be_saved_saved_later_by_another_change_is_no_conflict_with_itself()
    {
        var (window, view) = await OpenWaitingLittle();
        using (Held())
        {
            view.KeepKeys(view.Keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
        }

        // Another preference changed: the store saves the keys that waited with it, without the window's knowing.
        view.Preferences!.Set("theme", "dark");
        Assert.Contains("Shift+J", Kept().Shown("view.fit") ?? "", StringComparison.Ordinal);
        view.KeepKeys(view.Keys.Give("view.fit", KeyContext.View, K("Shift+K"), add: true));
        await Settle(window, view);
        Assert.DoesNotContain("another Swarf window", Said(view), StringComparison.Ordinal);
        Assert.Contains("Shift+K", Kept().Shown("view.fit") ?? "", StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Two_keys_that_couldnt_be_saved_stay_the_windows_own_after_another_window_saves()
    {
        // Two changes in a row that can't be saved: the second mustn't take the first as saved.
        var (windowA, a) = await OpenWaitingLittle();
        var (windowB, b) = await Open();
        using (Held())
        {
            a.KeepKeys(a.Keys.Give("view.fit", KeyContext.View, K("Shift+J"), add: true));
            a.KeepKeys(a.Keys.Give("view.peel", KeyContext.View, K("Shift+K"), add: true));
        }

        b.KeepKeys(b.Keys.Give("node.duplicate", KeyContext.Everywhere, K("Ctrl+Shift+Q"), add: true));
        a.KeepKeys(a.Keys.Give("view.peel", KeyContext.View, K("Shift+M"), add: true));
        await Settle(windowA, a);
        var kept = Kept();
        Assert.Contains("Shift+J", kept.Shown("view.fit") ?? "", StringComparison.Ordinal);
        Assert.Contains("Shift+K", kept.Shown("view.peel") ?? "", StringComparison.Ordinal);
        Assert.Contains("Shift+M", kept.Shown("view.peel") ?? "", StringComparison.Ordinal);
        Assert.Contains("Ctrl+Shift+Q", kept.Shown("node.duplicate") ?? "", StringComparison.Ordinal);
        windowA.Close();
        windowB.Close();
    }
}
