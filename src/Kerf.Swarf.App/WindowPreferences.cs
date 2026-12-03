using Kerf.Swarf.State;

namespace Kerf.Swarf.App;

/// <summary>
/// A window's preferences: every edit the window makes, whatever it is of (the theme, recent files, the panels, the
/// keys), goes through here, so that one place decides whether the maker's changes are saved (C15). The window's keys
/// that couldn't be saved are merged in and written with any edit that can be (<see cref="MainView.JoinKeys"/>), and
/// after it the window says whether all is saved (<see cref="MainView.Edited"/>): the store alone can't, as it doesn't
/// know of the keys' own entries waiting against what was last saved.
/// </summary>
internal sealed class WindowPreferences(IPreferences inner, MainView view) : IPreferences
{
    private int _depth;

    public string? Get(string key) => inner.Get(key);

    public void Set(string key, string value) => Edit<bool>(p =>
    {
        p.Set(key, value);
        return true;
    });

    public string? Kept(string key) => inner.Kept(key);

    public bool Pending => inner.Pending;

    public string? Unsaved => inner.Unsaved;

    public IReadOnlyList<string> TakeSuperseded() => inner.TakeSuperseded();

    public T Edit<T>(Func<IPreferences, T> edit)
    {
        if (_depth > 0)
        {
            return inner.Edit(edit); // part of the edit under way, which joins the keys once
        }

        _depth++;
        T result;
        try
        {
            result = inner.Edit(p =>
            {
                var r = edit(p);
                view.JoinKeys(p);
                return r;
            });
        }
        finally
        {
            _depth--;
        }

        view.Edited();
        return result;
    }
}
