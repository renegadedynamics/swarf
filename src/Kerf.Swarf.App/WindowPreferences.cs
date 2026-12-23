using Kerf.Swarf.State;

namespace Kerf.Swarf.App;

/// <summary>
/// A window's preferences: every edit the window makes, whatever it is of (the theme, recent files, the panels, the
/// keys), goes through here, so that one place decides whether the maker's changes are saved (C15). The window's keys
/// that couldn't be saved are merged in and written with any edit that can be (<see cref="MainView.JoinKeys"/>), and
/// after it the window says whether all is saved (<see cref="MainView.Edited"/>): the store alone can't, as it doesn't
/// know of the keys' own entries waiting against what was last saved.
/// </summary>
/// <param name="onUi">Runs an action on the UI thread and waits for it, passing on any exception (Avalonia's
/// <c>Invoke</c> on the window's own dispatcher), as the assistants' workspace does (<c>StoreWorkspace</c>): an edit made from
/// another thread (an assistant keeping the maker's own rows, an update noted) is made there whole, as the window's
/// keys and its banner are the UI thread's.</param>
internal sealed class WindowPreferences(IPreferences inner, MainView view, Action<Action> onUi) : IPreferences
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
        if (!view.Dispatcher.CheckAccess()) // the window's own dispatcher, never looked up on this thread (C4)
        {
            // Made on the UI thread, this thread waiting for it; what it throws is thrown here, for the caller to say.
            T result = default!;
            onUi(() => result = Edit(edit));
            return result;
        }

        if (_depth > 0)
        {
            return inner.Edit(edit); // part of the edit under way, which joins the keys once
        }

        _depth++;
        T made;
        try
        {
            made = inner.Edit(p =>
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
        return made;
    }
}
