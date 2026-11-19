using System.Runtime.InteropServices.JavaScript;
using Kerf.Swarf.App;

namespace Kerf.Swarf.Browser;

/// <summary>
/// Recovery copies (Autosave, in the app) in the page's local storage, one item for each key: swarf.recovery.untitled.
/// Setting an item replaces it whole, so a write can't leave half a copy. The browser has no locks that outlive a tab
/// as files' do, so a key is held only by this tab: a second tab open at once can offer the first's copy, as the web app
/// always could.
/// </summary>
internal sealed partial class BrowserRecoveryStore : IRecoveryStore
{
    private const string Prefix = "swarf.recovery.";

    // What the web app kept before copies had keys: the graph, and its file's name. Offered once more, as a copy.
    private const string Older = "swarf.autosave", OlderName = "swarf.autosave.name", OlderKey = "from-before";

    private readonly HashSet<string> _held = new(StringComparer.Ordinal);

    [JSImport("globalThis.localStorage.getItem")]
    private static partial string? GetItem(string key);

    [JSImport("globalThis.localStorage.setItem")]
    private static partial void SetItem(string key, string value);

    [JSImport("globalThis.localStorage.removeItem")]
    private static partial void RemoveItem(string key);

    [JSImport("globalThis.localStorage.key")]
    private static partial string? KeyAt(int index);

    public string Where => "in this browser";

    public IReadOnlyList<RecoveryEntry> TakeLeft()
    {
        var left = new List<RecoveryEntry>();
        try
        {
            for (var i = 0; KeyAt(i) is { } item; i++)
            {
                if (item.StartsWith(Prefix, StringComparison.Ordinal) && item[Prefix.Length..] is var key && _held.Add(key))
                {
                    left.Add(new RecoveryEntry(key, GetItem(item)));
                }
            }

            if (GetItem(Older) is { } graph && _held.Add(OlderKey))
            {
                left.Add(new RecoveryEntry(OlderKey, new RecoveryCopy(graph, GetItem(OlderName), null, null, null).ToJson()));
            }
        }
        catch (JSException e)
        {
            // Storage refused (a private window, blocked site data): said, not taken for there being nothing.
            throw new IOException($"the browser's storage can't be read ({e.Message})", e);
        }

        return left;
    }

    public string Claim(string baseKey)
    {
        for (var n = 1; ; n++)
        {
            var key = n == 1 ? baseKey : $"{baseKey}-{n}";
            if (!_held.Contains(key) && Get(Prefix + key) is null)
            {
                _held.Add(key);
                return key;
            }
        }
    }

    public void Write(string key, string content) => Do(() => SetItem(Prefix + key, content));

    public void Remove(string key)
    {
        Do(() =>
        {
            if (key == OlderKey)
            {
                RemoveItem(Older);
                RemoveItem(OlderName);
            }
            else
            {
                RemoveItem(Prefix + key);
            }
        });
        _held.Remove(key);
    }

    private static string? Get(string item)
    {
        string? value = null;
        Do(() => value = GetItem(item));
        return value;
    }

    // Full, or storage refused: an IOException, which autosave reports as a store that can't be written.
    private static void Do(Action action)
    {
        try
        {
            action();
        }
        catch (JSException e)
        {
            throw new IOException(e.Message, e);
        }
    }
}
