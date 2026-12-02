namespace Kerf.Swarf.State;

/// <summary>
/// The maker's preferences, kept between runs where the head can keep them: a file on the desktop, the page's local
/// storage in the browser. Small things only, such as whether the welcome has been seen.
/// </summary>
public interface IPreferences
{
    string? Get(string key);

    void Set(string key, string value);

    /// <summary>
    /// Sets one preference unless it is already <paramref name="unless"/>, as kept at this moment, not as read when this run
    /// began: for a value another Swarf running at once (a second window or browser tab) may have moved past, which this
    /// one mustn't put back (the first-run question answered in one, put off in the other). Returns whether it was set.
    /// Where the preferences are read afresh on every <see cref="Get"/> (a browser's local storage) this is that; a file
    /// read once a run reads itself again.
    /// </summary>
    bool SetUnless(string key, string value, string unless)
    {
        if (Get(key) == unless)
        {
            return false;
        }

        Set(key, value);
        return true;
    }

    /// <summary>Why the last <see cref="Set"/> couldn't be kept beyond this run (it couldn't be written), or null if it
    /// was, or if these preferences are only ever for this run. For a caller that must say so, not only the maker's
    /// banner: the command line, which has no other way to tell.</summary>
    string? Unsaved => null;
}

/// <summary>Preferences for this run only: the tests', and a head that can't keep them.</summary>
public sealed class MemoryPreferences : IPreferences
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    public string? Get(string key) => _values.GetValueOrDefault(key);

    public void Set(string key, string value) => _values[key] = value;
}
