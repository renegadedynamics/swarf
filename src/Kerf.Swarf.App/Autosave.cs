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
    private readonly Func<string?> _path, _original;
    private readonly Func<Graph, string> _write;
    private readonly Action<string, bool> _say;
    private readonly DispatcherTimer _timer;
    private string? _key, _base;
    private DateTimeOffset? _lastWritten;
    private bool _failing;

    /// <param name="path">Where the open document's file is, if it has one on a disk.</param>
    /// <param name="original">The file's text as Swarf last read or wrote it, to tell later whether it changed.</param>
    /// <param name="write">The graph as its file would be (<see cref="GraphFile.Write(Graph, Core.Operations.Registry?)"/>).</param>
    /// <param name="say">Tells the maker something: the message, and whether it's a warning.</param>
    public Autosave(IRecoveryStore store, AppStore app, Func<string?> path, Func<string?> original, Func<Graph, string> write,
        Action<string, bool> say, TimeSpan delay)
    {
        (_store, _app, _path, _original, _write, _say) = (store, app, path, original, write, say);
        _timer = new DispatcherTimer { Interval = delay };
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Keep();
        };
        app.Changed += Changed;
    }

    /// <summary>The key the open document's copy is under, or null while it has none.</summary>
    public string? Key => _key;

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
            RemoveCopy(); // saved, or a new or opened document: nothing to recover
        }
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
        RemoveCopy();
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
            RemoveCopy(); // nothing worth recovering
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
            if (_failing)
            {
                _failing = false;
                _say("Autosave is working again: a recovery copy of your changes is kept.", false);
            }
        }
        catch (Exception e)
        {
            if (claimed is not null && claimed != _key)
            {
                Release(claimed);
            }

            // Wrong must be loud, once: the copy before is kept (writes are atomic), and the maker is told why and what
            // to do. Not again for each change while it goes on failing, so it doesn't nag every second.
            if (!_failing)
            {
                _failing = true;
                _say(Failed(e), true);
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

    private string Failed(Exception e)
    {
        var why = e switch
        {
            GraphFileException => $"Swarf can't write this graph as a file: {e.Message}",
            IOException or UnauthorizedAccessException => $"the recovery copy can't be written {_store.Where}: {e.Message}",
            _ => $"something went wrong writing the recovery copy: {e.Message}",
        };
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

        (_key, _base) = (null, null);
        _failing = false;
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
