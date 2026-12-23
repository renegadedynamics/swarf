using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;
using static Kerf.Swarf.App.Tests.FocusKeysUiTests;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The first-run question (C15's keys and navigation, D10; the roadmap's keys step 5): "Which CAD program are you used
/// to?" asked only when a head asks for it, never by the window by itself; each answer setting both the navigation and the
/// key set as the keys page would; Ask me later or Esc asked again next time; a maker who chose already never asked; on a
/// Mac then "Trackpad or mouse?"; the keys page answering it while it waits; and nothing waiting on it, the store refusing
/// nothing while it's up.
/// </summary>
public sealed class FirstRunUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static async Task<(Window Window, MainView View)> Open(IPreferences preferences, KeyPlatform platform = KeyPlatform.Windows, bool ask = true)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles()) { Head = KeyHead.Desktop, Platform = platform };
        preferences.Set("welcome-seen", "yes");
        view.UsePreferences(preferences);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        if (ask)
        {
            view.AskFirstRun();
        }

        await Settle(window, view);
        return (window, view);
    }

    private static void Click(MainView view, string name) =>
        view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name && b.IsEffectivelyVisible).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    // A button by the name it is read out by (Names.Named), as the keys page names its own.
    private static void Spoken(MainView view, string name) =>
        view.GetVisualDescendants().OfType<Button>().Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == name)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static string Answer(FirstRunAnswer answer) => $"FirstRun.{answer.Navigation}.{answer.Keys}";

    [AvaloniaFact]
    public async Task The_window_never_asks_by_itself_only_when_a_head_asks()
    {
        var (window, view) = await Open(new MemoryPreferences(), ask: false);
        Assert.False(view.FirstRunWaiting);
        Assert.DoesNotContain(FirstRun.Question, Banners(view), StringComparison.Ordinal);
        view.AskFirstRun();
        await Settle(window, view);
        Assert.True(view.FirstRunWaiting);
        Assert.Contains(FirstRun.Question, Banners(view), StringComparison.Ordinal);
        window.Close();
    }

    public static TheoryData<int> Answers => [.. Enumerable.Range(0, FirstRun.Answers.Count)];

    [AvaloniaTheory]
    [MemberData(nameof(Answers))]
    public async Task Each_answer_sets_both_the_navigation_and_the_keys_and_says_once_where_to_change_them(int n)
    {
        var answer = FirstRun.Answers[n];
        var preferences = new MemoryPreferences();
        var (window, view) = await Open(preferences);
        Click(view, Answer(answer));
        await Settle(window, view);
        Assert.False(view.FirstRunWaiting);
        Assert.Equal(answer.Navigation, preferences.Get("view.navigation"));
        Assert.Equal(answer.Navigation, view.Model.Session.Navigation.Preset.Key);
        Assert.Equal(answer.Keys, preferences.Get(KeyTable.SetPreference));
        Assert.Equal(answer.Keys, view.Keys.KeySet.Name);
        Assert.Equal("answered", preferences.Get(FirstRun.ProgramPreference));
        Assert.Contains("Keys and navigation… in the palette changes them", view.Model.Note, StringComparison.Ordinal);
        Assert.DoesNotContain(FirstRun.Question, Banners(view), StringComparison.Ordinal);
        Assert.Null(preferences.Get(FirstRun.PointerPreference)); // not a Mac: not asked
        window.Close();

        // Answered: never asked again.
        var (again, next) = await Open(preferences);
        Assert.False(next.FirstRunWaiting);
        again.Close();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Ask_me_later_or_esc_changes_nothing_and_asks_again_at_the_next_start(bool esc)
    {
        var preferences = new MemoryPreferences();
        var (window, view) = await Open(preferences);
        if (esc)
        {
            view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "FirstRunLater").Focus();
            await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        }
        else
        {
            Click(view, "FirstRunLater");
            await Settle(window, view);
        }

        Assert.False(view.FirstRunWaiting);
        Assert.Equal("later", preferences.Get(FirstRun.ProgramPreference));
        Assert.Null(preferences.Get("view.navigation"));
        Assert.Null(preferences.Get(KeyTable.SetPreference));
        Assert.Contains("Swarf asks again next time", view.Model.Note, StringComparison.Ordinal);
        window.Close();

        var (again, next) = await Open(preferences);
        Assert.True(next.FirstRunWaiting);
        again.Close();
    }

    [AvaloniaTheory]
    [InlineData("view.navigation", "solidworks")]
    [InlineData(KeyTable.SetPreference, "swarf")]
    [InlineData(KeyTable.Preference, """{"format":2,"changes":[{"command":"view.fit","context":"view","add":[["Shift+J"]]}]}""")]
    public async Task A_maker_who_chose_already_isnt_asked(string preference, string value)
    {
        var preferences = new MemoryPreferences();
        preferences.Set(preference, value);
        var (window, view) = await Open(preferences);
        Assert.False(view.FirstRunWaiting);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("FirstRunTrackpad", "yes", "answered")]
    [InlineData("FirstRunMouse", "no", "answered")]
    [InlineData("FirstRunPointerLater", null, "later")]
    public async Task On_a_mac_the_answer_is_followed_by_trackpad_or_mouse(string button, string? trackpad, string kept)
    {
        var preferences = new MemoryPreferences();
        var (window, view) = await Open(preferences, KeyPlatform.Mac);
        Click(view, Answer(FirstRun.Answers[0]));
        await Settle(window, view);
        Assert.True(view.FirstRunWaiting);
        Assert.Contains(FirstRun.PointerQuestion, Banners(view), StringComparison.Ordinal);
        Click(view, button);
        await Settle(window, view);
        Assert.False(view.FirstRunWaiting);
        Assert.Equal(kept, preferences.Get(FirstRun.PointerPreference));
        Assert.Equal(trackpad is null ? "no" : trackpad, preferences.Get("view.trackpad"));
        Assert.Equal(trackpad == "yes", view.Model.Session.Navigation.Trackpad);
        Assert.Equal("fusion", view.Model.Session.Navigation.Preset.Key); // the first answer kept
        window.Close();

        // Later is asked again (only the trackpad's, the program answered); answered isn't.
        var (again, next) = await Open(preferences, KeyPlatform.Mac);
        Assert.Equal(kept == "later", next.FirstRunWaiting);
        Assert.DoesNotContain(FirstRun.Question, Banners(next), StringComparison.Ordinal);
        again.Close();
    }

    [AvaloniaFact]
    public async Task On_a_mac_with_the_program_answered_before_only_the_trackpad_is_asked()
    {
        var preferences = new MemoryPreferences();
        preferences.Set(FirstRun.ProgramPreference, "answered");
        var (window, view) = await Open(preferences, KeyPlatform.Mac);
        Assert.Contains(FirstRun.PointerQuestion, Banners(view), StringComparison.Ordinal);
        Assert.DoesNotContain(FirstRun.Question, Banners(view), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_set_or_a_way_of_moving_chosen_on_the_keys_page_while_it_waits_answers_it()
    {
        var preferences = new MemoryPreferences();
        var (window, view) = await Open(preferences);
        view.ShowKeys();
        await Settle(window, view);
        view.KeysPage!.ChooseSet("onshape");
        await Settle(window, view);
        Assert.False(view.FirstRunWaiting);
        Assert.Equal("answered", preferences.Get(FirstRun.ProgramPreference));
        Assert.DoesNotContain(FirstRun.Question, Banners(view), StringComparison.Ordinal);
        window.Close();

        var other = new MemoryPreferences();
        var (second, view2) = await Open(other);
        view2.ShowKeys();
        await Settle(second, view2);
        view2.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "NavigationPreset").SelectedIndex = 3;
        await Settle(second, view2);
        Assert.False(view2.FirstRunWaiting);
        Assert.Equal("answered", other.Get(FirstRun.ProgramPreference));
        second.Close();
    }

    [AvaloniaFact]
    public async Task Nothing_waits_on_it_the_store_refuses_nothing_while_its_up_and_a_later_answer_still_applies()
    {
        var preferences = new MemoryPreferences();
        var (window, view) = await Open(preferences);
        Assert.True(view.FirstRunWaiting);

        // Work goes on: a model opened, a node added and selected, a key in the view acting, the keys page used.
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        await view.OpenExampleAsync(Graph.Of(plate), "Example");
        await Settle(window, view);
        var before = view.Store.State.Graph;
        var cube = Node.Create("part.box", 1, ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5))).WithName("cube");
        view.Store.Dispatch(s => Commands.Select(Commands.Edit(s, Graph.Of(plate, cube)), cube.Id));
        await Settle(window, view);
        Assert.NotSame(before, view.Store.State.Graph);
        Assert.Equal(2, view.Store.State.Graph.Nodes.Count);
        view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single().Focus();
        view.LastKeyCommand = null;
        await Press(window, view, Key.F, RawInputModifiers.None, PhysicalKey.F);
        Assert.Equal("view.fit", view.LastKeyCommand);
        Assert.True(view.FirstRunWaiting);

        // A key of the maker's own given meanwhile (F to Hide or show what's picked), then Fusion answered: the set's F
        // clashes with it, so the maker's is kept, and that is said.
        view.ShowKeys();
        await Settle(window, view);
        view.KeysPage!.Give("view.hide-picked", KeyChord.Parse("F")!);
        await Settle(window, view);
        view.GetVisualDescendants().OfType<Button>().Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Give the key to Hide or show what's picked")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Settle(window, view);
        Assert.Equal("view.hide-picked", view.Keys.Holder(KeyChord.Parse("F")!, KeyContext.View)!.Command);
        Assert.True(view.FirstRunWaiting);
        Click(view, Answer(FirstRun.Answers[0]));
        await Settle(window, view);
        Assert.Equal("fusion", view.Keys.KeySet.Name);
        Assert.Equal("view.hide-picked", view.Keys.Holder(KeyChord.Parse("F")!, KeyContext.View)!.Command);
        Assert.Contains("1 of the keys as in Fusion clash with keys of your own, so yours are kept", Banners(view), StringComparison.Ordinal);
        window.Close();
    }

    // ----- The review, round 1: a question shown is never silenced by a tick, and the open keys page follows an answer

    private static void Tick(MainView view, string name) =>
        view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == name).IsChecked ^= true;

    [AvaloniaFact]
    public async Task Put_off_then_a_checkbox_ticked_on_the_keys_page_still_asks_at_the_next_start()
    {
        var preferences = new MemoryPreferences();
        var (window, view) = await Open(preferences);
        Click(view, "FirstRunLater");
        await Settle(window, view);
        view.ShowKeys();
        await Settle(window, view);
        Tick(view, "ZoomToPointer"); // keeps the navigation whole, view.navigation included
        Tick(view, "SingleLetters"); // keeps the keys whole, keys.set included
        await Settle(window, view);
        Assert.NotNull(preferences.Get("view.navigation"));
        Assert.NotNull(preferences.Get(KeyTable.SetPreference));
        window.Close();

        var (again, next) = await Open(preferences);
        Assert.True(next.FirstRunWaiting);
        again.Close();
    }

    [AvaloniaFact]
    public async Task Shown_and_left_unanswered_when_the_run_ends_it_asks_again()
    {
        var preferences = new MemoryPreferences();
        var (window, view) = await Open(preferences);
        Assert.Equal("later", preferences.Get(FirstRun.ProgramPreference));
        window.Close();
        var (again, next) = await Open(preferences);
        Assert.True(next.FirstRunWaiting);
        again.Close();
    }

    [AvaloniaFact]
    public async Task On_a_mac_the_trackpad_question_put_off_then_a_tick_still_asks_at_the_next_start()
    {
        var preferences = new MemoryPreferences();
        var (window, view) = await Open(preferences, KeyPlatform.Mac);
        Click(view, Answer(FirstRun.Answers[1]));
        await Settle(window, view);
        Click(view, "FirstRunPointerLater");
        await Settle(window, view);
        view.ShowKeys();
        await Settle(window, view);
        Tick(view, "ZoomReversed");
        await Settle(window, view);
        window.Close();

        var (again, next) = await Open(preferences, KeyPlatform.Mac);
        Assert.Contains(FirstRun.PointerQuestion, Banners(next), StringComparison.Ordinal);
        again.Close();
    }

    [AvaloniaFact]
    public async Task Answered_with_the_keys_page_open_the_page_shows_the_answer_and_a_tick_keeps_it()
    {
        var preferences = new MemoryPreferences();
        var (window, view) = await Open(preferences, KeyPlatform.Mac);
        view.ShowKeys();
        await Settle(window, view);
        Click(view, Answer(FirstRun.Answers[0])); // Fusion
        await Settle(window, view);
        Click(view, "FirstRunTrackpad");
        await Settle(window, view);
        Assert.Equal("As in Fusion", view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "NavigationPreset").SelectedItem);
        Assert.Equal("Fusion", view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "KeySet").SelectedItem);
        Assert.True(view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "Trackpad").IsChecked);

        // A tick on the page changes its own setting only: the answer stays.
        Tick(view, "ZoomToPointer");
        await Settle(window, view);
        Assert.Equal("fusion", view.Model.Session.Navigation.Preset.Key);
        Assert.True(view.Model.Session.Navigation.Trackpad);
        Assert.Equal("fusion", preferences.Get("view.navigation"));
        Assert.Equal("yes", preferences.Get("view.trackpad"));
        window.Close();
    }
    // Two starts at once, sharing what's kept: two browser tabs share the page's local storage, read afresh at every look
    // (a memory store shared stands in for it); two desktop processes share the preferences file, each reading it once as
    // it starts.
    private static (Func<IPreferences> Store, Action Done) Shared(bool files)
    {
        if (!files)
        {
            var shared = new MemoryPreferences();
            return (() => shared, () => { });
        }

        var folder = Path.Combine(Path.GetTempPath(), "swarf-first-run-" + Guid.NewGuid().ToString("N"));
        return (() => new FilePreferences(folder), () =>
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        });
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Two_starts_at_once_answered_in_one_then_put_off_in_the_other_stays_answered(bool files, bool esc)
    {
        var (store, done) = Shared(files);
        try
        {
            var (windowA, a) = await Open(store());
            var (windowB, b) = await Open(store());
            Assert.True(a.FirstRunWaiting);
            Assert.True(b.FirstRunWaiting);

            Click(a, Answer(FirstRun.Answers[0])); // Fusion
            await Settle(windowA, a);
            if (esc)
            {
                b.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "FirstRunLater").Focus();
                await Press(windowB, b, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            }
            else
            {
                Click(b, "FirstRunLater");
                await Settle(windowB, b);
            }

            Assert.False(b.FirstRunWaiting);
            Assert.Equal("answered", store().Get(FirstRun.ProgramPreference));
            // Said as it is: not "asks again next time", which it won't.
            Assert.Contains("answered in another Swarf window", b.Model.Note, StringComparison.Ordinal);
            windowA.Close();
            windowB.Close();

            var (again, next) = await Open(store());
            Assert.False(next.FirstRunWaiting);
            Assert.Equal("fusion", next.Keys.KeySet.Name);
            again.Close();
        }
        finally
        {
            done();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Two_starts_at_once_the_second_asked_after_the_first_answered_isnt_asked_and_puts_nothing_back(bool files)
    {
        // The second read what's kept before the first was answered, and asks only after: it reads again before asking.
        var (store, done) = Shared(files);
        try
        {
            var (windowA, a) = await Open(store());
            var (windowB, b) = await Open(store(), ask: false);
            Click(a, Answer(FirstRun.Answers[1])); // Onshape
            await Settle(windowA, a);
            b.AskFirstRun();
            await Settle(windowB, b);
            Assert.False(b.FirstRunWaiting);
            Assert.Equal("answered", store().Get(FirstRun.ProgramPreference));
            windowA.Close();
            windowB.Close();
        }
        finally
        {
            done();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task On_a_mac_two_starts_at_once_the_trackpad_answered_in_one_then_put_off_in_the_other_stays_answered(bool files)
    {
        var (store, done) = Shared(files);
        try
        {
            store().Set(FirstRun.ProgramPreference, "answered");
            var (windowA, a) = await Open(store(), KeyPlatform.Mac);
            var (windowB, b) = await Open(store(), KeyPlatform.Mac);
            Assert.True(a.FirstRunWaiting);
            Assert.True(b.FirstRunWaiting);
            Click(a, "FirstRunTrackpad");
            await Settle(windowA, a);
            Click(b, "FirstRunPointerLater");
            await Settle(windowB, b);
            Assert.Equal("answered", store().Get(FirstRun.PointerPreference));
            Assert.Contains("answered in another Swarf window", b.Model.Note, StringComparison.Ordinal);
            windowA.Close();
            windowB.Close();
        }
        finally
        {
            done();
        }
    }

    [AvaloniaFact]
    public async Task A_clash_question_on_the_keys_page_goes_when_the_first_run_answer_changes_the_set_under_it()
    {
        // The page asks about Onshape's clash with the maker's own Y; the maker then answers Fusion in the banner. The page
        // shows Fusion, and the question, about leaving Swarf's own for Onshape, is no longer true: it goes.
        var preferences = new MemoryPreferences();
        preferences.Set(FirstRun.ProgramPreference, "later");
        preferences.Set(KeyTable.Preference, """{"format":2,"changes":[{"command":"view.fit","context":"view","add":[["Y"]]}]}""");
        var (window, view) = await Open(preferences);
        Assert.True(view.FirstRunWaiting);
        view.ShowKeys();
        await Settle(window, view);
        view.KeysPage!.ChooseSet("onshape");
        await Settle(window, view);
        Assert.NotNull(view.KeysPage.Asking);

        // A change that leaves the set in force leaves the question: the Single-letter switch, a way of zooming.
        Tick(view, "SingleLetters");
        await Settle(window, view);
        Tick(view, "ZoomToPointer");
        await Settle(window, view);
        Assert.NotNull(view.KeysPage.Asking);

        Click(view, Answer(FirstRun.Answers[0])); // Fusion
        await Settle(window, view);
        Assert.Equal("fusion", view.Keys.KeySet.Name);
        Assert.Equal("Fusion", view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "KeySet").SelectedItem);
        Assert.Null(view.KeysPage.Asking);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "KeyKeyClashes" && t.IsEffectivelyVisible);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), b => b.Name == "Keep mine" && b.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task One_action_on_the_keys_page_rebuilds_it_once()
    {
        // The window refreshes the page whenever the keys or the navigation change, and the page's own actions change them:
        // the refresh from inside waits for the action, which shows the page once, with its own words.
        var preferences = new MemoryPreferences();
        preferences.Set(FirstRun.ProgramPreference, "answered");
        var (window, view) = await Open(preferences);
        view.ShowKeys();
        await Settle(window, view);
        var page = view.KeysPage!;

        async Task Once(string what, Action act)
        {
            var before = page.Rebuilds;
            act();
            await Settle(window, view);
            Assert.True(page.Rebuilds - before == 1, $"{what} rebuilt the page {page.Rebuilds - before} times");
        }

        await Once("The Single-letter switch", () => Tick(view, "SingleLetters"));
        await Once("A way of zooming", () => Tick(view, "ZoomToPointer"));
        await Once("A set chosen", () => page.ChooseSet("fusion"));
        await Once("A key given", () => page.Give("view.fit", KeyChord.Parse("Shift+J")!));
        Assert.Contains("Shift+J", view.Keys.Of("view.fit").Select(r => r.Chord.Text));
        await Once("Put back", () => Spoken(view, "Put back Fit the model in the view's key"));
        await Once("Reset asked", () => Spoken(view, "Reset to the set (as in Fusion)"));
        Assert.Equal("fusion", view.Keys.KeySet.Name);

        // And a change from outside the page, a way of moving the view chosen elsewhere, still shows on it.
        view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "NavigationPreset").SelectedIndex = 2;
        await Settle(window, view);
        Assert.Equal(Navigation.All[2].Key, view.Model.Session.Navigation.Preset.Key);
        window.Close();
    }
}
