using System.Runtime.InteropServices.JavaScript;
using Kerf.Swarf.App;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Browser;

/// <summary>
/// The maker's preferences in the page's local storage, kept for this site in this browser. Storage can be refused (a
/// private window, blocked site data): then they last for this visit only.
/// </summary>
/// <remarks>
/// An edit (<see cref="IPreferences.Edit{T}"/>) reads local storage afresh and writes what it set straight after, in one
/// turn of this tab's thread, with no lock shared with other tabs: the only lock browsers share between tabs
/// (navigator.locks) is asynchronous, and an edit can't wait. Another tab could write between the read and the write,
/// but only in that same moment, which a maker working in one tab at a time doesn't meet; accepted (C15,
/// fix/keys-two-windows, 3 December 2026, *proposed*).
/// </remarks>
internal sealed partial class BrowserPreferences : IPreferences
{
    private const string Prefix = "swarf.";
    private readonly MemoryPreferences _fallback = new();

    [JSImport("globalThis.localStorage.getItem")]
    private static partial string? GetItem(string key);

    [JSImport("globalThis.localStorage.setItem")]
    private static partial void SetItem(string key, string value);

    public string? Get(string key)
    {
        try
        {
            return GetItem(Prefix + key) ?? _fallback.Get(key);
        }
        catch (JSException)
        {
            return _fallback.Get(key);
        }
    }

    public void Set(string key, string value)
    {
        _fallback.Set(key, value);
        try
        {
            SetItem(Prefix + key, value);
        }
        catch (JSException)
        {
            // This visit only.
        }
    }
}
