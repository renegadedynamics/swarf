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
    /// Reads and changes the preferences as they are kept at this moment, not as this run read them when it began: for a
    /// value another Swarf running at once (a second window or browser tab) may have changed, which this one must merge
    /// with rather than write over (the maker's keys, the first-run answer). <paramref name="edit"/> is given the
    /// preferences as kept now; what it sets is kept as one change, and nothing at all if it sets nothing or throws.
    /// Where the preferences are read afresh on every <see cref="Get"/> (a browser's local storage) this is the edit run
    /// on them; a file read once a run reads itself again, under a lock.
    /// </summary>
    T Edit<T>(Func<IPreferences, T> edit)
    {
        var now = new Edited(this);
        var result = edit(now);
        now.Keep();
        return result;
    }

    /// <summary>As <see cref="Edit{T}(Func{IPreferences, T})"/>, for an edit with nothing to return.</summary>
    void Edit(Action<IPreferences> edit) => Edit<bool>(p =>
    {
        edit(p);
        return true;
    });

    /// <summary>
    /// Sets one preference unless it is already <paramref name="unless"/>, as kept at this moment (<see cref="Edit{T}"/>):
    /// for a value another Swarf running at once may have moved past, which this one mustn't put back (the first-run
    /// question answered in one, put off in the other). Returns whether it was set.
    /// </summary>
    bool SetUnless(string key, string value, string unless) => Edit(p => SetUnlessIn(p, key, value, unless));

    /// <summary>What <see cref="SetUnless"/> does, on preferences as kept now: for an implementation's own.</summary>
    internal static bool SetUnlessIn(IPreferences now, string key, string value, string unless)
    {
        if (now.Get(key) == unless)
        {
            return false;
        }

        now.Set(key, value);
        return true;
    }

    /// <summary>A preference as kept where the preferences are kept, without this run's changes that couldn't be saved
    /// there (<see cref="Get"/> has them): what they are changes of. The same as Get where every change is kept.</summary>
    string? Kept(string key) => Get(key);

    /// <summary>Whether a change this run made is still waiting to be saved. None where every change is kept.</summary>
    bool Pending => false;

    /// <summary>The preferences this run couldn't save that another Swarf has changed since, so that Swarf's, the later,
    /// replaced them, since last asked: for the maker to be told. None where every change is kept.</summary>
    IReadOnlyList<string> TakeSuperseded() => [];

    /// <summary>Why the last <see cref="Set"/> couldn't be kept beyond this run (it couldn't be written), or null if it
    /// was, or if these preferences are only ever for this run. For a caller that must say so, not only the maker's
    /// banner: the command line, which has no other way to tell.</summary>
    string? Unsaved => null;
}

/// <summary>
/// The preferences as an edit sees them: what it sets is held here, read back by its own <see cref="Get"/>, and kept in
/// the preferences under it only once the edit has ended without throwing, and only where it changed something.
/// </summary>
internal sealed class Edited(IPreferences under) : IPreferences
{
    private readonly Dictionary<string, string> _set = new(StringComparer.Ordinal);

    /// <summary>Whether the edit changed anything.</summary>
    public bool Changed => _set.Count > 0;

    /// <summary>The preferences the edit changed.</summary>
    public IEnumerable<string> Keys => _set.Keys;

    public string? Get(string key) => _set.TryGetValue(key, out var value) ? value : under.Get(key);

    // Set in this edit isn't kept until the edit is.
    public string? Kept(string key) => under.Kept(key);

    public void Set(string key, string value)
    {
        if (under.Get(key) == value)
        {
            _set.Remove(key); // set back to what it was: nothing to keep
        }
        else
        {
            _set[key] = value;
        }
    }

    /// <summary>Keeps what the edit set in the preferences under it.</summary>
    public void Keep()
    {
        foreach (var (key, value) in _set)
        {
            under.Set(key, value);
        }
    }
}

/// <summary>Preferences for this run only: the tests', and a head that can't keep them.</summary>
public sealed class MemoryPreferences : IPreferences
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    public string? Get(string key) => _values.GetValueOrDefault(key);

    public void Set(string key, string value) => _values[key] = value;
}
