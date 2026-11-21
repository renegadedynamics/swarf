using System.Globalization;
using Avalonia.Threading;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;

namespace Kerf.Swarf.App;

/// <summary>
/// Keeps a recovery copy of the open document while it has unsaved changes, in both heads: written a moment after the
/// last change (so typing doesn't write on every key), never to the maker's own file (saving stays the maker's act), and
/// removed once the document is saved or its changes are discarded. The store (<see cref="IRecoveryStore"/>) is the
/// head's: files on the desktop, local storage in the browser.
/// <para>
/// A copy that can't be written (a graph the file's checks refuse, a full disk, a folder that can't be written) leaves
/// the last good copy as it was, and the maker is told once, plainly; then again only if it starts working.
/// </para>
/// </summary>
internal sealed class Autosave
{
    /// <summary>A second after the last change, as the browser has always kept its copy.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(1);

    private readonly IRecoveryStore _store;
    private readonly AppStore _app;
    private readonly Func<string?> _path;
    private readonly Func<byte[]?> _original;
    private readonly Func<Graph, string> _write;
    private readonly Action<string, bool> _say;
    private readonly IAutosaveTimer _timer;
    private string? _key, _base;
    private DateTimeOffset? _lastWritten;

    // Why the last write failed, while writes are failing: told once for each reason, and forgotten when the graph is
    // clean or a write works, so a later failure is never hidden behind an earlier one.
    private string? _failure;

    /// <param name="path">Where the open document's file is, if it has one on a disk.</param>
    /// <param name="original">The file's bytes as Swarf last read or wrote them, to tell later whether it changed.</param>
    /// <param name="write">The graph as its file would be (<see cref="GraphFile.Write(Graph, Core.Operations.Registry?)"/>).</param>
    /// <param name="say">Tells the maker something: the message, and whether it's a warning.</param>
    /// <param name="timer">The wait after a change: <see cref="DispatcherAutosaveTimer"/> of <see cref="Delay"/>, except in
    /// tests, which move a clock of their own instead of waiting.</param>
    public Autosave(IRecoveryStore store, AppStore app, Func<string?> path, Func<byte[]?> original, Func<Graph, string> write,
        Action<string, bool> say, IAutosaveTimer timer)
    {
        (_store, _app, _path, _original, _write, _say, _timer) = (store, app, path, original, write, say, timer);
        _timer.Tick += () =>
        {
            _timer.Stop();
            Keep();
        };
        app.Changed += Changed;
    }

    /// <summary>The key the open document's copy is under, or null while it has none.</summary>
    public string? Key => _key;

    /// <summary>Whether a copy is kept that has every change: written, the last write worked, and none waiting.</summary>
    public bool Current => _key is not null && _failure is null && !_timer.IsEnabled;

    private void Changed(AppState before, AppState after)
    {
        if (ReferenceEquals(before.Graph, after.Graph) && ReferenceEquals(before.Saved, after.Saved))
        {
            return;
        }

        _timer.Stop();
        if (after.Dirty)
        {
            _timer.Start(); // restarted by each change: written once the changes pause
        }
        else
        {
            Clean(); // saved, or a new or opened document: nothing to recover
        }
    }

    /// <summary>The document was saved, perhaps to a new file (Save as…) while it changed: if it still has unsaved
    /// changes, the copy is written now under the new file's key, with its path, and the old file's copy goes.</summary>
    public void Saved()
    {
        if (_app.State.Dirty)
        {
            _timer.Stop();
            Keep();
        }
    }

    private void Clean()
    {
        _failure = null;
        RemoveCopy();
    }

    /// <summary>Takes over a key this run already holds: a copy restored, which goes on being kept under its own key.</summary>
    public void Adopt(string key, string? path)
    {
        Discard();
        (_key, _base) = (key, RecoveryCopy.BaseKey(path));
    }

    /// <summary>The maker discarded the changes (closing without saving): the copy goes, and nothing waiting is written.</summary>
    public void Discard()
    {
        _timer.Stop();
        Clean();
    }

    /// <summary>Writes the copy now, if one is waiting (tests, and a head about to close).</summary>
    public void Flush()
    {
        if (_timer.IsEnabled)
        {
            _timer.Stop();
            Keep();
        }
    }

    private void Keep()
    {
        var s = _app.State;
        var path = _path();
        if (!s.Dirty || (path is null && s.Graph.Nodes.Count == 0 && s.Graph.Functions.Count == 0))
        {
            Clean(); // nothing worth recovering
            return;
        }

        string? claimed = null;
        try
        {
            var text = _write(s.Graph);
            var baseKey = RecoveryCopy.BaseKey(path);
            var old = _key;
            // Saved somewhere new with changes made since (Save as… while editing): a key for the new file, and the old
            // copy goes once the new one is written.
            var key = old is not null && _base == baseKey ? old : claimed = _store.Claim(baseKey);
            var now = DateTimeOffset.Now;
            var copy = new RecoveryCopy(text, s.FileName, path, now, _original() is { } original ? RecoveryCopy.Fingerprint(original) : null);
            _store.Write(key, copy.ToJson());
            (_key, _base) = (key, baseKey);
            if (old is not null && old != key)
            {
                _store.Remove(old);
            }

            _lastWritten = now;
            if (_failure is not null)
            {
                _failure = null;
                _say("Autosave is working again: a recovery copy of your changes is kept.", false);
            }
        }
        catch (Exception e)
        {
            if (claimed is not null && claimed != _key)
            {
                Release(claimed);
            }

            // Wrong must be loud, once for each reason: the copy before is kept (writes are atomic), and the maker is told
            // why and what to do. Not again for each change while it fails the same way, so it doesn't nag every second.
            var why = Why(e);
            if (why != _failure)
            {
                _failure = why;
                _say(Failed(why), true);
            }
        }
    }

    // A key claimed for a copy that was never written: let go, so the next try claims it afresh.
    private void Release(string key)
    {
        try
        {
            _store.Remove(key);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It holds no copy, so nothing is at risk; the failure being reported is the write's.
        }
    }

    private string Why(Exception e) => e switch
    {
        GraphFileException => $"Swarf can't write this graph as a file: {e.Message}",
        IOException or UnauthorizedAccessException => $"the recovery copy can't be written {_store.Where}: {e.Message}",
        _ => $"something went wrong writing the recovery copy: {e.Message}",
    };

    private string Failed(string why)
    {
        var kept = _lastWritten is { } at
            ? $" The copy from {at.ToString("HH:mm:ss", CultureInfo.InvariantCulture)} is kept, without your changes since."
            : "";
        return $"Autosave isn't working, so a crash now would lose your changes. Why: {why}.{kept} Save your work to a file to be safe.";
    }

    private void RemoveCopy()
    {
        if (_key is not { } key)
        {
            return;
        }

        (_key, _base, _lastWritten) = (null, null, null);
        try
        {
            _store.Remove(key);
        }
        catch (Exception e)
        {
            _say($"The recovery copy {key} couldn't be removed {_store.Where} ({e.Message}), so Swarf may offer it back next time; discard it then.", true);
        }
    }
}

/// <summary>The wait after a change, as a timer of the UI thread: in real use <see cref="DispatcherAutosaveTimer"/>.
/// A seam so that tests say "the delay hasn't passed" and "it has" by moving a clock, never by waiting on a real one
/// (which a slow machine overruns).</summary>
internal interface IAutosaveTimer
{
    /// <summary>Waiting: started, and not yet stopped.</summary>
    bool IsEnabled { get; }

    /// <summary>Starts the wait from now, again if it was already waiting (as <see cref="DispatcherTimer.Start"/>).</summary>
    void Start();

    void Stop();

    /// <summary>Raised on the UI thread each time the delay passes while it's waiting.</summary>
    event Action? Tick;
}

/// <summary>The wait in real use: a <see cref="DispatcherTimer"/>, so the copy is written on the UI thread, between
/// the UI's other work, exactly as before the seam.</summary>
internal sealed class DispatcherAutosaveTimer : IAutosaveTimer
{
    private readonly DispatcherTimer _timer;

    public DispatcherAutosaveTimer(TimeSpan delay)
    {
        _timer = new DispatcherTimer { Interval = delay };
        _timer.Tick += (_, _) => Tick?.Invoke();
    }

    public bool IsEnabled => _timer.IsEnabled;

    public void Start() => _timer.Start();

    public void Stop() => _timer.Stop();

    public event Action? Tick;
}
