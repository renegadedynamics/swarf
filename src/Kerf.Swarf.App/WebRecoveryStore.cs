using System.Globalization;

namespace Kerf.Swarf.App;

/// <summary>A page's local storage, as the browser head gives it. Every call can throw an <see cref="IOException"/>:
/// storage full, or refused (a private window, blocked site data).</summary>
public interface IWebStorage
{
    string? Get(string key);

    void Set(string key, string value);

    void Remove(string key);

    /// <summary>The name of the item at an index, or null past the last.</summary>
    string? KeyAt(int index);
}

/// <summary>The browser's Web Locks (navigator.locks): a lock taken is held until the tab closes or crashes, when the
/// browser lets go of it, as the system does a desktop run's lock files.</summary>
public interface IWebLocks
{
    /// <summary>Takes a lock if no tab holds it, and holds it for as long as this tab is open; false if another tab
    /// does.</summary>
    Task<bool> TryHoldAsync(string name);
}

/// <summary>
/// Recovery copies (<see cref="Autosave"/>) in the page's local storage: one item for each key,
/// swarf.recovery.&lt;key&gt;. Setting an item replaces it whole, so a write can't leave half a copy.
/// <para>
/// Each tab has an id of its own and holds a Web Lock named for it, and its keys end with it (untitled.3f9a2c41), so two
/// tabs never write one copy. A copy whose tab's lock can be taken was left by a tab that's gone; this tab then holds that
/// lock too, so no third tab offers it. Without Web Locks (an old browser), Swarf can't tell a closed tab's copy from an
/// open one's, and says so (<see cref="Caveat"/>): each tab still writes only its own keys.
/// </para>
/// <para>
/// A copy the maker discards is kept for 30 days as swarf.discarded.&lt;date&gt;.&lt;key&gt;, if there's room. What the
/// web app kept before copies had keys (swarf.autosave) is moved to a key of this tab's the first time it's found.
/// </para>
/// </summary>
public sealed class WebRecoveryStore : IRecoveryStore
{
    private const string Prefix = "swarf.recovery.", Discarded = "swarf.discarded.", TabLock = "swarf.tab.";
    private const string Older = "swarf.autosave", OlderName = "swarf.autosave.name";

    private readonly IWebStorage _storage;
    private readonly IWebLocks? _locks;
    private readonly string _tab;
    private readonly HashSet<string> _held = new(StringComparer.Ordinal);
    private readonly HashSet<string> _tabs = new(StringComparer.Ordinal); // tabs whose copies this one holds: its own, and gone ones'
    private readonly Func<DateTime> _today;

    private WebRecoveryStore(IWebStorage storage, IWebLocks? locks, string tab, Func<DateTime> today)
    {
        (_storage, _locks, _tab, _today) = (storage, locks, tab, today);
        _tabs.Add(tab);
    }

    /// <summary>A store for this tab, holding its own lock first.</summary>
    /// <param name="locks">The browser's Web Locks; null where it has none.</param>
    /// <param name="tab">This tab's id; tests give one, and otherwise it's made up.</param>
    /// <param name="today">For tests: today's date, to keep discarded copies 30 days.</param>
    public static async Task<WebRecoveryStore> CreateAsync(IWebStorage storage, IWebLocks? locks, string? tab = null, Func<DateTime>? today = null)
    {
        tab ??= Guid.NewGuid().ToString("N")[..8];
        // A new id's lock is free; if it somehow isn't, this tab can't promise its copies are its own, and says so.
        var held = locks is not null && await locks.TryHoldAsync(TabLock + tab);
        return new WebRecoveryStore(storage, held ? locks : null, tab, today ?? (() => DateTime.UtcNow));
    }

    public string Where => "in this browser";

    public string? Caveat => _locks is null
        ? "This browser can't tell Swarf whether another tab is using a kept copy, so a copy offered here may be another " +
          "open tab's: restoring or discarding it here changes it there too."
        : null;

    public string? Locate(string key) => null;

    private static string Tab(string key) => key[(key.LastIndexOf('.') + 1)..];

    public async Task<RecoveryScan> TakeLeftAsync()
    {
        Prune();
        var left = new List<RecoveryEntry>();
        Migrate(left);

        var keys = new List<string>();
        for (var i = 0; _storage.KeyAt(i) is { } item; i++)
        {
            if (item.StartsWith(Prefix, StringComparison.Ordinal))
            {
                keys.Add(item[Prefix.Length..]);
            }
        }

        var inUse = 0;
        foreach (var key in keys.Order(StringComparer.Ordinal))
        {
            if (_held.Contains(key))
            {
                continue;
            }

            var tab = Tab(key);
            if (!_tabs.Contains(tab))
            {
                if (_locks is not null && !await _locks.TryHoldAsync(TabLock + tab))
                {
                    inUse++; // its tab is open
                    continue;
                }

                _tabs.Add(tab); // gone: its copies are this tab's to offer now
            }

            _held.Add(key);
            left.Add(new RecoveryEntry(key, _storage.Get(Prefix + key)));
        }

        return new RecoveryScan(left, inUse);
    }

    /// <summary>What the web app kept before copies had keys, moved to a key of this tab's (so restoring, saving and
    /// discarding it work as for any copy), and the old items removed once it's safely there.</summary>
    private void Migrate(List<RecoveryEntry> left)
    {
        if (_storage.Get(Older) is not { } graph)
        {
            return;
        }

        var content = new RecoveryCopy(graph, _storage.Get(OlderName), null, null, null).ToJson();
        var key = Claim("from-before");
        _storage.Set(Prefix + key, content);
        _storage.Remove(Older);
        _storage.Remove(OlderName);
        left.Add(new RecoveryEntry(key, content));
    }

    private void Prune()
    {
        var cutoff = _today().AddDays(-FileRecoveryStore.KeepDiscarded.Days).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var old = new List<string>();
        for (var i = 0; _storage.KeyAt(i) is { } item; i++)
        {
            if (item.StartsWith(Discarded, StringComparison.Ordinal) && string.CompareOrdinal(item[Discarded.Length..][..Math.Min(8, item.Length - Discarded.Length)], cutoff) < 0)
            {
                old.Add(item);
            }
        }

        foreach (var item in old)
        {
            _storage.Remove(item);
        }
    }

    public string Claim(string baseKey)
    {
        for (var n = 1; ; n++)
        {
            var key = $"{(n == 1 ? baseKey : $"{baseKey}-{n}")}.{_tab}";
            if (!_held.Contains(key) && _storage.Get(Prefix + key) is null)
            {
                _held.Add(key);
                return key;
            }
        }
    }

    public void Write(string key, string content)
    {
        if (!_held.Contains(key))
        {
            throw new InvalidOperationException($"The recovery copy {key} isn't held by this tab, so it isn't written.");
        }

        _storage.Set(Prefix + key, content);
    }

    public void Remove(string key)
    {
        _storage.Remove(Prefix + key);
        _held.Remove(key);
    }

    public string Discard(string key)
    {
        if (_storage.Get(Prefix + key) is not { } content)
        {
            Remove(key);
            return "It was already gone.";
        }

        var aside = $"{Discarded}{_today().ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.{key}";
        try
        {
            _storage.Set(aside, content);
        }
        catch (IOException e)
        {
            // The maker chose to discard it; with no room to keep it aside, it goes, and they're told so.
            Remove(key);
            return $"The browser had no room to keep it aside ({e.Message}), so it's gone.";
        }

        Remove(key);
        return $"It's kept in this browser's storage as {aside} for {FileRecoveryStore.KeepDiscarded.Days} days.";
    }
}
