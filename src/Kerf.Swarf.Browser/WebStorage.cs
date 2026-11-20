using System.Runtime.InteropServices.JavaScript;
using Kerf.Swarf.App;

namespace Kerf.Swarf.Browser;

/// <summary>The page's local storage for the app's recovery copies (WebRecoveryStore): a refusal (full, or a private
/// window) is an IOException, which the app reports.</summary>
internal sealed partial class LocalStorage : IWebStorage
{
    [JSImport("globalThis.localStorage.getItem")]
    private static partial string? GetItem(string key);

    [JSImport("globalThis.localStorage.setItem")]
    private static partial void SetItem(string key, string value);

    [JSImport("globalThis.localStorage.removeItem")]
    private static partial void RemoveItem(string key);

    [JSImport("globalThis.localStorage.key")]
    private static partial string? Key(int index);

    public string? Get(string key) => Do(() => GetItem(key));

    public void Set(string key, string value) => Do(() =>
    {
        SetItem(key, value);
        return 0;
    });

    public void Remove(string key) => Do(() =>
    {
        RemoveItem(key);
        return 0;
    });

    public string? KeyAt(int index) => Do(() => Key(index));

    private static T Do<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (JSException e)
        {
            throw new IOException($"the browser's storage refused it ({e.Message})", e);
        }
    }
}

/// <summary>The browser's Web Locks (main.js, swarfHoldLock).</summary>
internal sealed partial class WebLocks : IWebLocks
{
    [JSImport("globalThis.swarfHasLocks")]
    private static partial bool HasLocks();

    [JSImport("globalThis.swarfHoldLock")]
    [return: JSMarshalAs<JSType.Promise<JSType.Boolean>>]
    private static partial Task<bool> HoldLock(string name);

    /// <summary>The browser's locks, or null where it has none (and then the store says so).</summary>
    public static WebLocks? IfAny()
    {
        try
        {
            return HasLocks() ? new WebLocks() : null;
        }
        catch (JSException)
        {
            return null;
        }
    }

    public Task<bool> TryHoldAsync(string name) => HoldLock(name);
}
