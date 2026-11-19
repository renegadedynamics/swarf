using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.State;
using Kerf.Swarf.Core.Files;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>A page's local storage, in memory: shared by the "tabs" of one browser, with a quota, or refusing everything
/// as a private window can.</summary>
internal sealed class FakeStorage : IWebStorage
{
    private readonly List<(string Key, string Value)> _items = [];

    /// <summary>How many characters it holds at most.</summary>
    public int Quota { get; set; } = int.MaxValue;

    /// <summary>Refuses everything, as a private window with storage blocked does.</summary>
    public bool Refuse { get; set; }

    public IEnumerable<string> Keys => _items.Select(i => i.Key);

    public string? Get(string key)
    {
        Check();
        return _items.FirstOrDefault(i => i.Key == key).Value;
    }

    public void Set(string key, string value)
    {
        Check();
        var others = _items.Where(i => i.Key != key).Sum(i => i.Key.Length + i.Value.Length);
        if (others + key.Length + value.Length > Quota)
        {
            throw new IOException("QuotaExceededError: the quota has been exceeded");
        }

        var at = _items.FindIndex(i => i.Key == key);
        if (at >= 0)
        {
            _items[at] = (key, value);
        }
        else
        {
            _items.Add((key, value));
        }
    }

    public void Remove(string key)
    {
        Check();
        _items.RemoveAll(i => i.Key == key);
    }

    public string? KeyAt(int index)
    {
        Check();
        return index < _items.Count ? _items[index].Key : null;
    }

    private void Check()
    {
        if (Refuse)
        {
            throw new IOException("SecurityError: the operation is insecure");
        }
    }
}

/// <summary>Web Locks across the tabs of one browser: a tab's locks go when it closes (or crashes).</summary>
internal sealed class FakeBrowser
{
    public HashSet<string> Held { get; } = [];

    public Tab Open() => new(this);

    internal sealed class Tab(FakeBrowser browser) : IWebLocks
    {
        private readonly List<string> _mine = [];

        public Task<bool> TryHoldAsync(string name)
        {
            if (!browser.Held.Add(name))
            {
                return Task.FromResult(false);
            }

            _mine.Add(name);
            return Task.FromResult(true);
        }

        public void Close()
        {
            browser.Held.ExceptWith(_mine);
            _mine.Clear();
        }
    }
}

/// <summary>The browser's recovery store (WebRecoveryStore) through fakes of local storage and Web Locks.</summary>
public sealed class WebRecoveryTests
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(150);
    private readonly FakeStorage _storage = new();
    private readonly FakeBrowser _browser = new();

    private static MainView Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        new Window { Width = 1440, Height = 900, Content = view }.Show();
        return view;
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void AddBox(MainView view) => view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));

    private static string Banner(MainView view) => Find<Border>(view, "Banner").IsVisible ? Find<TextBlock>(view, "BannerText").Text ?? "" : "";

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

    private string[] Copies() => [.. _storage.Keys.Where(k => k.StartsWith("swarf.recovery.", StringComparison.Ordinal))];

    private Task<WebRecoveryStore> Tab(string id, IWebLocks? locks) => WebRecoveryStore.CreateAsync(_storage, locks, id);

    private void KeepTheOldWay()
    {
        _storage.Set("swarf.autosave", GraphFile.Write(Examples.Bracket()));
        _storage.Set("swarf.autosave.name", "bracket.swarf");
    }

    [AvaloniaFact]
    public async Task What_was_kept_the_old_way_is_moved_restored_and_gone_once_saved()
    {
        KeepTheOldWay();
        var view = Open();
        view.UseRecovery(await Tab("aaaa", _browser.Open()), Delay);
        Assert.DoesNotContain("swarf.autosave", _storage.Keys);
        Assert.Equal(["swarf.recovery.from-before.aaaa"], Copies());
        Assert.Contains("bracket.swarf wasn't saved", Find<TextBlock>(view, "RecoveryText").Text);

        Click(Find<Button>(view, "RecoveryRestore"));
        await Pump(Delay);
        AddBox(view);
        view.FlushRecovery();
        Assert.Equal(["swarf.recovery.from-before.aaaa"], Copies());
        await view.SaveAsync(false);
        Assert.Empty(Copies());

        // Nothing is offered again.
        var next = Open();
        next.UseRecovery(await Tab("bbbb", _browser.Open()), Delay);
        Assert.False(Find<Border>(next, "Recovery").IsVisible);
    }

    [AvaloniaFact]
    public async Task What_was_kept_the_old_way_can_be_discarded_and_is_kept_aside()
    {
        KeepTheOldWay();
        var view = Open();
        view.UseRecovery(await Tab("aaaa", _browser.Open()), Delay);
        Click(Find<Button>(view, "RecoveryDiscard"));
        Assert.Empty(Copies());
        Assert.DoesNotContain("swarf.autosave", _storage.Keys);
        Assert.Single(_storage.Keys, k => k.StartsWith("swarf.discarded.", StringComparison.Ordinal));
        Assert.Contains("for 30 days", Banner(view));

        var next = Open();
        next.UseRecovery(await Tab("bbbb", _browser.Open()), Delay);
        Assert.False(Find<Border>(next, "Recovery").IsVisible);
    }

    [AvaloniaFact]
    public async Task Two_tabs_dont_share_a_copy_and_a_closed_tabs_is_offered_once()
    {
        var first = _browser.Open();
        var a = Open();
        a.UseRecovery(await Tab("aaaa", first), Delay);
        AddBox(a);
        a.FlushRecovery();
        Assert.Equal(["swarf.recovery.untitled.aaaa"], Copies());

        // A second tab: the first's copy is in use, said and not offered; its own goes under its own key.
        var b = Open();
        b.UseRecovery(await Tab("bbbb", _browser.Open()), Delay);
        Assert.False(Find<Border>(b, "Recovery").IsVisible);
        Assert.Contains("1 kept copy is in use by another Swarf", Banner(b));
        AddBox(b);
        b.FlushRecovery();
        Assert.Equal(["swarf.recovery.untitled.aaaa", "swarf.recovery.untitled.bbbb"], Copies().Order(StringComparer.Ordinal));

        // The first tab crashes: the next tab offers its copy, and a tab after that doesn't offer it too.
        first.Close();
        var c = Open();
        c.UseRecovery(await Tab("cccc", _browser.Open()), Delay);
        Assert.True(Find<Button>(c, "RecoveryRestore").IsVisible);
        var d = await Tab("dddd", _browser.Open());
        var scan = await d.TakeLeftAsync();
        Assert.Empty(scan.Left);
        Assert.Equal(2, scan.InUse); // b's, open, and a's, now c's
    }

    [AvaloniaFact]
    public async Task Without_web_locks_the_tab_says_copies_are_shared()
    {
        var view = Open();
        view.UseRecovery(await Tab("aaaa", null), Delay);
        Assert.Contains("can't tell Swarf whether another tab is using a kept copy", Banner(view));
    }

    [AvaloniaFact]
    public async Task A_full_storage_keeps_the_last_copy_and_is_said_once()
    {
        var view = Open();
        view.UseRecovery(await Tab("aaaa", _browser.Open()), Delay);
        AddBox(view);
        view.FlushRecovery();
        var good = _storage.Get(Assert.Single(Copies()));
        _storage.Quota = good!.Length + 60;

        for (var i = 0; i < 3; i++)
        {
            AddBox(view);
            view.FlushRecovery();
        }

        Assert.Contains("QuotaExceededError", Banner(view));
        Assert.Contains("in this browser", Banner(view));
        Assert.Equal(good, _storage.Get(Copies()[0]));
    }

    [AvaloniaFact]
    public async Task Storage_that_refuses_everything_is_said_as_the_app_starts_and_as_it_edits()
    {
        _storage.Refuse = true;
        var view = Open();
        view.UseRecovery(await Tab("aaaa", _browser.Open()), Delay);
        Assert.Contains("couldn't look for work kept from an earlier run in this browser", Banner(view));
        Assert.Contains("SecurityError", Banner(view));

        Find<Border>(view, "Banner").IsVisible = false;
        AddBox(view);
        view.FlushRecovery();
        Assert.Contains("Autosave isn't working", Banner(view));
    }

    [Fact]
    public async Task Discarded_copies_are_kept_thirty_days()
    {
        var today = new DateTime(2026, 11, 19);
        var tab = await WebRecoveryStore.CreateAsync(_storage, _browser.Open(), "aaaa", () => today);
        var key = tab.Claim("untitled");
        tab.Write(key, "kept");
        tab.Discard(key);
        Assert.Equal("kept", _storage.Get("swarf.discarded.20261119.untitled.aaaa"));

        today = today.AddDays(29);
        await tab.TakeLeftAsync();
        Assert.NotNull(_storage.Get("swarf.discarded.20261119.untitled.aaaa"));
        today = today.AddDays(2);
        await tab.TakeLeftAsync();
        Assert.Null(_storage.Get("swarf.discarded.20261119.untitled.aaaa"));
    }
}
