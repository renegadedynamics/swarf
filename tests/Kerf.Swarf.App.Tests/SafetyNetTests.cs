using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Kerf.Swarf.State;
using Kerf.Swarf.Core.Files;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The safety nets (roadmap, closing the gap): autosave and recovery, recent files, and remembered preferences. Every
/// file is in a temporary folder of the test's own, never the user's application data, and no window opens (headless).
/// </summary>
public sealed class SafetyNetTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "swarf-tests", Guid.NewGuid().ToString("N"));
    private readonly List<FileRecoveryStore> _stores = [];

    public void Dispose()
    {
        foreach (var store in _stores)
        {
            store.Dispose();
        }

        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string RecoveryFolder => Path.Combine(_folder, "recovery");

    /// <summary>A run of Swarf's recovery store: disposing it without removing anything is what a crash leaves.</summary>
    private FileRecoveryStore Run()
    {
        var store = new FileRecoveryStore(RecoveryFolder);
        _stores.Add(store);
        return store;
    }

    private static (Window Window, MainView View, FakeFiles Files) Open(FakeFiles? files = null)
    {
        files ??= new FakeFiles();
        var view = new MainView(new AppStore(OnUi.Post()), files);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view, files);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void AddBox(MainView view) => view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));

    /// <summary>Runs the UI thread's work for a while before a screenshot, so what's drawn has settled. Never for
    /// autosave's wait: that's a <see cref="ManualTimer"/>, moved by hand.</summary>
    private static async Task Pump(TimeSpan time)
    {
        var until = DateTime.UtcNow + time;
        while (DateTime.UtcNow < until)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Dispatcher.UIThread.RunJobs();
    }

    private string[] Copies() => Directory.Exists(RecoveryFolder) ? Directory.GetFiles(RecoveryFolder, "*.swarf-recovery") : [];

    private static RecoveryCopy Read(string file) => RecoveryCopy.FromJson(File.ReadAllText(file));

    private static string Banner(MainView view) => Find<Border>(view, "Banner").IsVisible ? Find<TextBlock>(view, "BannerText").Text ?? "" : "";

    // ----- Autosave

    [AvaloniaFact]
    public void A_recovery_copy_is_written_a_moment_after_a_change_and_not_before()
    {
        // The wait is on a clock this test moves, so however long the UI's own work takes (a cold, loaded machine's first
        // layout can take longer than the delay), the copy is written when the clock says and not before.
        var clock = new ManualTimer();
        var (_, view, _) = Open();
        view.UseRecovery(Run(), clock);
        var moment = TimeSpan.FromMilliseconds(100);

        AddBox(view);
        Dispatcher.UIThread.RunJobs();
        clock.Advance(clock.Interval - moment);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(Copies()); // not before the delay

        // Another change before then: the wait starts again from it, so typing doesn't write on every key.
        AddBox(view);
        clock.Advance(moment);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(Copies()); // the delay has passed since the first change, but not since the last

        clock.Advance(clock.Interval - moment);
        Dispatcher.UIThread.RunJobs();
        var copy = Read(Assert.Single(Copies())); // the delay has passed since the last change: written, with both
        Assert.Equal(2, GraphFile.Read(copy.Graph).Nodes.Count);
        Assert.Null(copy.Path);
        Assert.EndsWith("untitled.swarf-recovery", Copies()[0], StringComparison.Ordinal);
        Assert.False(clock.IsEnabled); // written once, and nothing more waits
    }

    [Fact]
    public void A_crash_between_writing_and_moving_into_place_leaves_the_copy_before()
    {
        var store = Run();
        var key = store.Claim("untitled");
        store.Write(key, "first");
        store.BeforeMove = () => throw new IOException("the power went");
        Assert.Throws<IOException>(() => store.Write(key, "second"));

        Assert.Equal("first", File.ReadAllText(store.CopyPath(key)));
        Assert.Empty(Directory.GetFiles(RecoveryFolder, "*.tmp"));
    }

    [Fact]
    public async Task Two_documents_and_two_runs_never_share_a_copy()
    {
        var first = Run();
        var second = Run();
        Assert.Equal("untitled", first.Claim("untitled"));
        Assert.Equal("untitled-2", second.Claim("untitled")); // the first run holds "untitled"
        Assert.Equal("untitled-3", first.Claim("untitled")); // a second document in the first run
        first.Write("untitled", "one");
        second.Write("untitled-2", "two");
        first.Write("untitled-3", "three");
        Assert.Equal("one", File.ReadAllText(first.CopyPath("untitled")));
        Assert.Equal("two", File.ReadAllText(first.CopyPath("untitled-2")));

        // A file's key is its own, and two files of one name in different folders differ.
        Assert.NotEqual(RecoveryCopy.BaseKey("/a/bracket.swarf"), RecoveryCopy.BaseKey("/b/bracket.swarf"));
        Assert.StartsWith("bracket-", RecoveryCopy.BaseKey("/a/bracket.swarf"), StringComparison.Ordinal);

        // A run starting now sees nothing to offer: both are running. Once the first has crashed, its two are offered,
        // and the second's isn't.
        Assert.Empty((await Run().TakeLeftAsync()).Left);
        first.Dispose();
        var third = Run();
        Assert.Equal(["untitled", "untitled-3"], (await third.TakeLeftAsync()).Left.Select(e => e.Key).Order(StringComparer.Ordinal));
        // Held by the run offering them: a fourth doesn't offer them too, and nothing claims their keys.
        Assert.Empty((await Run().TakeLeftAsync()).Left);
        Assert.Equal("untitled-4", third.Claim("untitled"));
    }

    [AvaloniaFact]
    public async Task A_copy_left_by_a_crash_is_offered_back_and_restored_unsaved()
    {
        var (_, before, _) = Open();
        var crashed = Run();
        before.UseRecovery(crashed, new ManualTimer());
        AddBox(before);
        before.FlushRecovery();
        crashed.Dispose(); // the crash

        var (_, view, _) = Open();
        view.UseRecovery(Run(), new ManualTimer());
        Assert.True(Find<Border>(view, "Recovery").IsVisible);
        var text = Find<TextBlock>(view, "RecoveryText").Text!;
        Assert.Contains("An untitled graph wasn't saved when Swarf last closed, last changed", text);
        Assert.Empty(view.Store.State.Graph.Nodes); // never restored without being asked

        Click(Find<Button>(view, "RecoveryRestore"));
        Dispatcher.UIThread.RunJobs(); // the restore's work, all queued on the UI thread
        Assert.Single(view.Store.State.Graph.Nodes);
        Assert.True(view.Store.State.Dirty);
        Assert.Null(view.Store.State.FileName);
        Assert.False(Find<Border>(view, "Recovery").IsVisible);

        // Still kept, under its own key, until it's saved; then it goes.
        Assert.Equal("untitled", view.RecoveryKey);
        await view.SaveAsync(false);
        Assert.Empty(Copies());
    }

    [AvaloniaFact]
    public async Task Restoring_a_copy_straight_after_a_pick_asks_first_then_restores_the_copy_whole()
    {
        var crashed = Run();
        crashed.Write(crashed.Claim("untitled"), new RecoveryCopy(GraphFile.Write(Examples.Bracket()), null, null, DateTimeOffset.Now, null).ToJson());
        crashed.Dispose();

        // A box, and a fillet choosing its edges: one picked, its rule in with the pick (D7).
        var (_, view, _) = Open();
        view.UseRecovery(Run(), new ManualTimer());
        var registry = view.Store.Registry;
        AddBox(view);
        await Idle(view);
        view.Store.Dispatch(s => Choose.Added(s, Commands.AddNode(s, registry, "op.fillet"), registry));
        await Idle(view);
        var box = view.Store.State.Graph.Nodes[0].Id;
        var fillet = view.Store.State.Choosing!.Node;
        view.Store.Dispatch(s => Choose.Click(s, new Scene.ElementRef(box.Value, Scene.ElementKind.Edge, 0), search: view.Store.Search));
        Assert.NotNull(Assert.IsType<Core.Graphs.Selector>(view.Store.State.Graph[fillet].Arguments["edges"]).Steps);
        await Idle(view);
        var document = view.Store.State.Document;
        var seen = new List<AppState>();
        view.Store.Changed += (_, after) => seen.Add(after);

        // Restore asks first (the pick changed the graph), then the copy comes in whole.
        Click(Find<Button>(view, "RecoveryRestore"));
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(seen);
        Click(view.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "Discard") && b.IsEffectivelyVisible));
        Dispatcher.UIThread.RunJobs();

        // The copy, straight away, kept under its own key: nothing of the choice came first.
        Assert.NotSame(document, seen[0].Document);
        var s = view.Store.State;
        Assert.NotSame(document, s.Document);
        Assert.Null(s.Choosing);
        Assert.Equal(Examples.Bracket().Nodes.Select(n => n.Name), s.Graph.Nodes.Select(n => n.Name));
        Assert.Null(s.Graph.Find(fillet));
        Assert.True(s.Dirty);
        Assert.Equal("untitled", view.RecoveryKey);
        Assert.NotEmpty(Copies());
    }

    // The store idle, with the UI thread's work done, in rounds, not by a clock.
    private static async Task Idle(MainView view)
    {
        for (var i = 0; !view.Store.Idle.IsCompleted || i < 2; i++)
        {
            Assert.True(i < 10_000, "The store didn't settle.");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task A_copy_discarded_is_gone_and_one_left_for_later_stays()
    {
        var crashed = Run();
        crashed.Write(crashed.Claim("untitled"), new RecoveryCopy(GraphFile.Write(Examples.Bracket()), null, null, DateTimeOffset.Now, null).ToJson());
        crashed.Dispose();

        var (_, view, _) = Open();
        var store = Run();
        view.UseRecovery(store, new ManualTimer());
        Click(Find<Button>(view, "RecoveryLater"));
        Assert.False(Find<Border>(view, "Recovery").IsVisible);
        Assert.Single(Copies()); // kept, for the next start
        store.Dispose();

        var (_, again, _) = Open();
        again.UseRecovery(Run(), new ManualTimer());
        Click(Find<Button>(again, "RecoveryDiscard"));
        Assert.Empty(Copies());
        Assert.Empty(again.Store.State.Graph.Nodes);

        // Discarded is set aside for 30 days, not deleted, and the maker is told where.
        var aside = Assert.Single(Directory.GetFiles(Path.Combine(_folder, "discarded")));
        Assert.Contains(aside, Find<TextBlock>(again, "BannerText").Text);
        Assert.Contains("deleted after 30 days", Find<TextBlock>(again, "BannerText").Text);

        // Past its time, it goes as Swarf next starts.
        File.SetLastWriteTimeUtc(aside, DateTime.UtcNow.AddDays(-31));
        Directory.CreateDirectory(RecoveryFolder);
        await Run().TakeLeftAsync();
        Assert.Empty(Directory.GetFiles(Path.Combine(_folder, "discarded")));
    }

    [AvaloniaFact]
    public void A_copy_that_cant_be_read_says_why_and_can_be_shown_or_discarded()
    {
        Directory.CreateDirectory(RecoveryFolder);
        File.WriteAllText(Path.Combine(RecoveryFolder, "untitled.swarf-recovery"), "{\"format\": 2, \"graph\": \"{}\"}");
        var (_, view, _) = Open();
        view.UseRecovery(Run(), new ManualTimer());
        var text = Find<TextBlock>(view, "RecoveryText").Text;
        Assert.Contains("this Swarf can't read it", text);
        Assert.Contains("written by another version of Swarf", text);
        Assert.True(Find<Button>(view, "RecoveryShow").IsVisible);
        Assert.Single(Copies());
        Click(Find<Button>(view, "RecoveryDiscard"));
        Assert.Empty(Copies());
    }

    [AvaloniaFact]
    public async Task The_offer_says_when_the_file_has_changed_on_disk_since_or_gone()
    {
        var path = Path.Combine(_folder, "bracket.swarf");
        Directory.CreateDirectory(_folder);
        var original = GraphFile.Write(Examples.Bracket());
        File.WriteAllText(path, original);
        var files = new FakeFiles { ToOpen = ("bracket.swarf", Encoding.UTF8.GetBytes(original)), CurrentPath = path };
        var (_, before, _) = Open(files);
        var crashed = Run();
        before.UseRecovery(crashed, new ManualTimer());
        await before.OpenAsync();
        AddBox(before);
        before.FlushRecovery();
        var copy = Read(Assert.Single(Copies()));
        Assert.Equal(path, copy.Path);
        Assert.Equal("bracket.swarf", copy.FileName);
        crashed.Dispose();

        // Unchanged on disk: nothing more to say.
        var (_, same, _) = Open(new FakeFiles { ToOpen = files.ToOpen });
        var sameStore = Run();
        same.UseRecovery(sameStore, new ManualTimer());
        Assert.Contains("bracket.swarf wasn't saved", Find<TextBlock>(same, "RecoveryText").Text);
        Assert.Throws<Xunit.Sdk.XunitException>(() => Find<TextBlock>(same, "RecoveryNote"));
        sameStore.Dispose();

        // Changed on disk since: said, as restoring and saving would lose those changes.
        File.WriteAllText(path, GraphFile.Write(Examples.Spacer()));
        var (_, changed, _) = Open(new FakeFiles { ToOpen = ("bracket.swarf", File.ReadAllBytes(path)), CurrentPath = path });
        var changedStore = Run();
        changed.UseRecovery(changedStore, new ManualTimer());
        Assert.Contains("has changed on disk since", Find<TextBlock>(changed, "RecoveryNote").Text);

        // Restored: against the file as it is now, so it counts as unsaved, and saves go to the file.
        Click(Find<Button>(changed, "RecoveryRestore"));
        Dispatcher.UIThread.RunJobs(); // the restore's work, all queued on the UI thread
        Assert.Equal("bracket.swarf", changed.Store.State.FileName);
        Assert.True(changed.Store.State.Dirty);
        Assert.Equal(Examples.Bracket().Nodes.Count + 1, changed.Store.State.Graph.Nodes.Count);
        changed.FlushRecovery();
        Assert.Equal(path, Read(Assert.Single(Copies())).Path); // still the file's copy
        changedStore.Dispose();

        // Gone: said, and it opens as a new graph.
        File.Delete(path);
        var (_, gone, _) = Open();
        gone.UseRecovery(Run(), new ManualTimer());
        Assert.Contains("is no longer at", Find<TextBlock>(gone, "RecoveryNote").Text);
    }

    [AvaloniaFact]
    public async Task Saving_or_closing_cleanly_removes_the_copy()
    {
        var (_, view, _) = Open();
        view.UseRecovery(Run(), new ManualTimer());
        AddBox(view);
        view.FlushRecovery();
        Assert.Single(Copies());
        await view.SaveAsync(false);
        Assert.Empty(Copies());

        // Closing with nothing unsaved asks nothing.
        Assert.True(await view.ConfirmCloseAsync());

        // Closing and not saving: asked first, and the copy goes with the changes.
        AddBox(view);
        view.FlushRecovery();
        Assert.Single(Copies());
        var close = view.ConfirmCloseAsync();
        Assert.Contains("unsaved changes. Save them before closing?", Banner(view));
        Click(Find<Button>(view, "CloseDiscard"));
        Assert.True(await close);
        Assert.Empty(Copies());

        // Cancelled: nothing closes, and the copy stays.
        AddBox(view);
        view.FlushRecovery();
        close = view.ConfirmCloseAsync();
        Click(Find<Button>(view, "CloseCancel"));
        Assert.False(await close);
        Assert.Single(Copies());

        // Saved as it closes: closes, and the copy goes.
        close = view.ConfirmCloseAsync();
        Click(Find<Button>(view, "CloseSave"));
        Assert.True(await close);
        Assert.False(view.Store.State.Dirty);
        Assert.Empty(Copies());
    }

    [AvaloniaFact]
    public void A_graph_the_file_refuses_keeps_the_last_copy_and_is_said_once()
    {
        var refuse = false;
        var (_, view, _) = Open();
        view.UseRecovery(Run(), new ManualTimer(), g => refuse ? throw new GraphFileException("The node box2 can't be written: its input is missing.") : GraphFile.Write(g));
        AddBox(view);
        view.FlushRecovery();
        var good = File.ReadAllText(Assert.Single(Copies()));

        refuse = true;
        AddBox(view);
        view.FlushRecovery();
        Assert.Equal(good, File.ReadAllText(Assert.Single(Copies())));
        var said = Banner(view);
        Assert.Contains("Autosave isn't working", said);
        Assert.Contains("The node box2 can't be written", said);
        Assert.Contains("is kept, without your changes since", said);

        // Once: further changes that fail too say nothing more.
        Find<Border>(view, "Banner").IsVisible = false;
        AddBox(view);
        view.FlushRecovery();
        Assert.Equal("", Banner(view));

        // Working again: said, and written.
        refuse = false;
        AddBox(view);
        view.FlushRecovery();
        Assert.Contains("Autosave is working again", Banner(view));
        Assert.Equal(4, GraphFile.Read(Read(Copies()[0]).Graph).Nodes.Count);
    }

    [AvaloniaFact]
    public void A_recovery_folder_that_cant_be_written_keeps_the_last_copy_and_is_said_once()
    {
        var store = Run();
        var (_, view, _) = Open();
        view.UseRecovery(store, new ManualTimer());
        AddBox(view);
        view.FlushRecovery();
        var good = File.ReadAllText(Assert.Single(Copies()));

        store.BeforeMove = () => throw new IOException("No space left on device");
        AddBox(view);
        view.FlushRecovery();
        Assert.Equal(good, File.ReadAllText(Assert.Single(Copies())));
        Assert.Contains("No space left on device", Banner(view));
        Assert.Contains(RecoveryFolder, Banner(view));
    }

    // ----- Recent files

    [Fact]
    public void Recent_files_are_newest_first_once_each_and_ten_at_most()
    {
        // Full paths of this system's kind ("/models/part1.swarf" becomes "D:\models\part1.swarf" on Windows).
        string Part(int i) => Path.Combine(_folder, "models", $"part{i}.swarf");
        var recent = new RecentFiles(new MemoryPreferences());
        for (var i = 0; i < 12; i++)
        {
            recent.Add(Part(i));
        }

        Assert.Equal(10, recent.All.Count);
        Assert.Equal(Part(11), recent.All[0]);
        Assert.Equal(Part(2), recent.All[^1]);

        recent.Add(Part(5));
        Assert.Equal(Part(5), recent.All[0]);
        Assert.Equal(10, recent.All.Count);
        Assert.Single(recent.All, p => p == Part(5));

        recent.Remove(Part(5));
        Assert.DoesNotContain(Part(5), recent.All);
    }

    [AvaloniaFact]
    public async Task Opening_and_saving_add_to_recent_files_shown_on_the_welcome_and_in_the_palette()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "bracket.swarf");
        File.WriteAllText(path, GraphFile.Write(Examples.Bracket()));
        var files = new FakeFiles { ToOpen = ("bracket.swarf", File.ReadAllBytes(path)), CurrentPath = path };
        var (_, view, _) = Open(files);
        var preferences = new MemoryPreferences();
        view.UsePreferences(preferences);
        await view.OpenAsync();
        Assert.Equal([path], view.Recent!.All);

        view.ShowWelcome();
        Assert.Contains(Find<StackPanel>(view, "WelcomeRecent").GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "bracket.swarf");
        var item = Assert.Single(view.PaletteCommands(), i => i.Title == "Open recent: bracket.swarf");
        Assert.Equal(RecentFiles.Folder(path), item.Detail);
    }

    [AvaloniaFact]
    public async Task A_recent_file_thats_gone_is_marked_and_choosing_it_says_so()
    {
        var gone = Path.Combine(_folder, "gone.swarf");
        var (_, view, _) = Open();
        view.UsePreferences(new MemoryPreferences());
        view.Recent!.Add(gone);
        Assert.StartsWith("missing", Assert.Single(view.PaletteCommands(), i => i.Title == "Open recent: gone.swarf").Detail, StringComparison.Ordinal);
        view.ShowWelcome();
        Assert.True(Find<Button>(view, "RecentRemove.gone.swarf").IsVisible);

        var opening = view.OpenRecentAsync(gone);
        Assert.Contains("gone.swarf is no longer in", Banner(view));
        Click(Find<Button>(view, "BannerYes"));
        await opening;
        Assert.Empty(view.Recent.All);
        Assert.Empty(view.Store.State.Graph.Nodes);
    }

    // ----- Preferences

    [AvaloniaFact]
    public void The_theme_is_remembered()
    {
        try
        {
            var preferences = new MemoryPreferences();
            var (_, view, _) = Open();
            view.UsePreferences(preferences);
            Assert.Single(view.PaletteCommands(), i => i.Title == "Dark theme").Run();
            Assert.Equal("dark", preferences.Get("theme"));

            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            var (_, again, _) = Open();
            again.UsePreferences(preferences);
            Assert.Equal(ThemeVariant.Dark, Application.Current.RequestedThemeVariant);

            Assert.Single(again.PaletteCommands(), i => i.Title == "Theme as the system's").Run();
            Assert.Equal("system", preferences.Get("theme"));
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    [AvaloniaFact]
    public void The_sidebar_width_and_split_are_remembered()
    {
        var preferences = new MemoryPreferences();
        var (_, view, _) = Open();
        view.UsePreferences(preferences);
        var layout = (Grid)view.Content!;
        layout.ColumnDefinitions[0].Width = new GridLength(620);
        view.RememberPanels();

        var (_, again, _) = Open();
        again.UsePreferences(preferences);
        Assert.Equal(new GridLength(620), ((Grid)again.Content!).ColumnDefinitions[0].Width);
    }

    [Fact]
    public void Window_placement_round_trips_and_is_kept_only_if_it_fits_a_screen()
    {
        var placement = new WindowPlacement(120, 80, 1280.5, 800, Maximised: true);
        Assert.Equal(placement, WindowPlacement.Parse(placement.Format()));
        Assert.Null(WindowPlacement.Parse("nonsense"));
        Assert.Null(WindowPlacement.Parse("0,0,10,10,normal")); // too small to be meant

        PixelRect[] screen = [new(0, 0, 1920, 1080)];
        Assert.True(placement.Fits(screen, 1));
        Assert.False(placement.Fits(screen, 2)); // at twice the scaling it no longer fits
        Assert.False((placement with { X = 2000 }).Fits(screen, 1)); // on a screen since unplugged
        Assert.True((placement with { X = 2000 }).Fits([.. screen, new PixelRect(1920, 0, 2560, 1440)], 1));
    }

    [AvaloniaFact]
    public void The_window_comes_back_where_it_was_left()
    {
        var preferences = new MemoryPreferences();
        var window = new Window { Width = 1000, Height = 700, Position = new PixelPoint(50, 60) };
        WindowPlacement.Remember(window, () => preferences);
        window.Show();
        window.Close();
        var kept = WindowPlacement.Parse(preferences.Get(WindowPlacement.Key));
        Assert.NotNull(kept);
        Assert.Equal((50, 60, 1000d, 700d, false), (kept.X, kept.Y, kept.Width, kept.Height, kept.Maximised));

        var next = new Window();
        // The headless platform's screen must hold the window, or this test proves nothing.
        Assert.Contains(next.Screens.All, s => s.WorkingArea.Contains(new PixelRect(50, 60, 1000, 700)));
        WindowPlacement.Restore(next, preferences);
        Assert.Equal((new PixelPoint(50, 60), 1000d, 700d, WindowStartupLocation.Manual),
            (next.Position, next.Width, next.Height, next.WindowStartupLocation));

        // Kept off every screen (one since unplugged): left where the system puts it.
        preferences.Set(WindowPlacement.Key, new WindowPlacement(100_000, 60, 1000, 700, false).Format());
        var lost = new Window();
        WindowPlacement.Restore(lost, preferences);
        Assert.NotEqual(100_000, lost.Position.X);
    }

    [Fact]
    public void Preferences_that_cant_be_read_are_set_aside_and_said_and_writes_are_whole()
    {
        Directory.CreateDirectory(_folder);
        var file = Path.Combine(_folder, "preferences.json");
        File.WriteAllText(file, "{\"theme\": \"da");
        var preferences = new FilePreferences(_folder);
        Assert.Contains("couldn't be read", preferences.Problem);
        Assert.Null(preferences.Get("theme"));
        Assert.False(File.Exists(file));
        var aside = Assert.Single(Directory.GetFiles(_folder, "preferences.unreadable-*.json"));
        Assert.Equal("{\"theme\": \"da", File.ReadAllText(aside));

        preferences.Set("theme", "dark");
        var again = new FilePreferences(_folder);
        Assert.Null(again.Problem);
        Assert.Equal("dark", again.Get("theme"));
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Fact]
    public void Preferences_that_cant_be_saved_last_for_the_run_and_are_left_for_the_window_to_say()
    {
        Directory.CreateDirectory(_folder);
        // A folder where the file should be: it can't be written.
        Directory.CreateDirectory(Path.Combine(_folder, "preferences.json"));
        var told = new List<string>();
        var preferences = new FilePreferences(_folder) { Report = told.Add };
        preferences.Set("theme", "dark");
        preferences.Set("theme", "light");
        Assert.Equal("light", preferences.Get("theme")); // kept for this run
        // Said by the window, which alone knows whether everything is saved (its keys too): the store says why.
        Assert.Empty(told);
        Assert.True(preferences.Pending);
        Assert.Contains("couldn't be saved", preferences.Unsaved);
    }

    [Fact]
    public void Set_unless_reads_the_file_afresh_so_another_swarfs_answer_isnt_put_back()
    {
        // Two Swarfs running at once, each reading the file once as it starts: one answers, the other then puts off. The
        // second's own copy still says put off, so only the file, read again under the lock, can tell it not to write.
        Directory.CreateDirectory(_folder);
        var first = new FilePreferences(_folder);
        var second = new FilePreferences(_folder);
        first.Set("first-run.program", "later");
        second.Set("theme", "dark"); // takes up the first's "later"
        first.Set("first-run.program", "answered");
        Assert.Equal("later", second.Get("first-run.program")); // its copy, stale

        Assert.False(second.SetUnless("first-run.program", "later", "answered"));
        Assert.Equal("answered", new FilePreferences(_folder).Get("first-run.program"));
        Assert.Equal("answered", second.Get("first-run.program")); // taken up

        // Where the file holds something else, it is set; and a key with no value at all is set.
        Assert.True(first.SetUnless("theme", "light", "answered"));
        Assert.Equal("light", new FilePreferences(_folder).Get("theme"));
        Assert.True(first.SetUnless("first-run.pointer", "later", "answered"));
        Assert.Equal("later", new FilePreferences(_folder).Get("first-run.pointer"));
    }

    [Fact]
    public void Set_unless_with_a_file_that_cant_be_written_decides_by_this_runs_own_value()
    {
        Directory.CreateDirectory(_folder);
        Directory.CreateDirectory(Path.Combine(_folder, "preferences.json"));
        var told = new List<string>();
        var preferences = new FilePreferences(_folder) { Report = told.Add };
        Assert.True(preferences.SetUnless("first-run.program", "later", "answered"));
        preferences.Set("first-run.program", "answered");
        Assert.False(preferences.SetUnless("first-run.program", "later", "answered"));
        Assert.Equal("answered", preferences.Get("first-run.program"));
        Assert.Empty(told);
        Assert.Contains("couldn't be saved", preferences.Unsaved);
    }

    // ----- Screenshots

    /// <summary>The recovery offer, and the welcome with recent files, in both themes (in the test output's screenshots
    /// folder).</summary>
    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Screenshots(string theme)
    {
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(folder);
            Directory.CreateDirectory(_folder);
            var path = Path.Combine(_folder, "bracket.swarf");
            File.WriteAllText(path, GraphFile.Write(Examples.Bracket()));
            var crashed = Run();
            var key = crashed.Claim(RecoveryCopy.BaseKey(path));
            crashed.Write(key, new RecoveryCopy(GraphFile.Write(Examples.Bracket()), "bracket.swarf", path, new DateTimeOffset(2026, 11, 19, 14, 32, 0, TimeSpan.Zero),
                RecoveryCopy.Fingerprint("as it was"u8)).ToJson());
            crashed.Dispose();

            var (window, view, _) = Open(new FakeFiles());
            view.UseRecovery(Run(), new ManualTimer());
            await Pump(TimeSpan.FromMilliseconds(100));
            using (var frame = window.CaptureRenderedFrame()!)
            {
                frame.Save(Path.Combine(folder, $"recovery-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }

            var preferences = new MemoryPreferences();
            var (welcomeWindow, welcome, _) = Open();
            welcome.UsePreferences(preferences);
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            welcome.Recent!.Add(Path.Combine(home, "Models", "Old bracket.swarf"));
            welcome.Recent.Add(Path.Combine(home, "Models", "Printer", "spacer.swarf"));
            welcome.Recent.Add(path);
            welcome.ShowWelcome();
            await Pump(TimeSpan.FromMilliseconds(100));
            using var shot = welcomeWindow.CaptureRenderedFrame()!;
            shot.Save(Path.Combine(folder, $"welcome-recent-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }
}
