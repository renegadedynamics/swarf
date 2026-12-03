using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Kerf.Swarf.State;

/// <summary>
/// The maker's preferences in a small JSON file of their own: preferences.json in Swarf's folder of the user's
/// application data (%LOCALAPPDATA%\Swarf on Windows, ~/.local/share/Swarf on Linux, ~/Library/Application Support/Swarf
/// on a Mac). It's written whole, atomically (<see cref="AtomicFile"/>), so a crash can't leave it half-written. A file
/// that can't be read is moved aside, not lost, and Swarf starts with the defaults and says so (<see cref="Problem"/>).
/// </summary>
public sealed class FilePreferences : IPreferences
{
    private readonly string _file;
    private readonly Dictionary<string, string> _values;
    private bool _toldWriteFailed;

    // One edit at a time in this run (Monitor is re-entrant, so an edit inside an edit gets through), and the edit under
    // way, which a Get or Set inside it reads and changes.
    private readonly object _gate = new();
    private Edited? _editing;

    // The preferences this run set but couldn't write (the folder read-only, the disk full, the lock not had in time),
    // each with what the file held for it then (null: nothing). Three-way, as every change here is: while the file still
    // holds that, the change is this run's own, and wins over the file in every read of it until an edit writes it;
    // once another Swarf has changed it since, theirs is the later, and wins, and the change is superseded, to be said.
    private readonly Dictionary<string, string?> _pending = new(StringComparer.Ordinal);
    private readonly List<string> _superseded = [];

    /// <param name="folder">Swarf's folder of the user's application data; tests give a temporary one.</param>
    public FilePreferences(string folder)
    {
        _file = Path.Combine(folder, "preferences.json");
        (_values, Problem) = Read(_file);
    }

    /// <summary>Where the preferences are kept.</summary>
    public string FilePath => _file;

    /// <summary>What went wrong reading the preferences as Swarf started, for the maker to be told once; null if
    /// nothing did.</summary>
    public string? Problem { get; }

    /// <summary>Told, once a run, if the preferences can't be written: they then last for this run only.</summary>
    public Action<string>? Report { get; set; }

    /// <summary>How long to wait for another Swarf writing the preferences before this one's change lasts for this run
    /// only (until a later change writes it): writing takes milliseconds, so this is only ever reached by a Swarf stuck.
    /// Tests set it short.</summary>
    public TimeSpan LockWait { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Why the last change couldn't be written to the file, or null if it was.</summary>
    public string? Unsaved { get; private set; }

    private static (Dictionary<string, string>, string?) Read(string file)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(file))
        {
            return (values, null);
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(file));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("it isn't a JSON object");
            }

            foreach (var p in document.RootElement.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String))
            {
                values[p.Name] = p.Value.GetString()!;
            }

            return (values, null);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Kept aside under a name of its own, so a second bad file doesn't replace the first, for the maker (or a
            // bug report) to look at.
            var aside = Path.Combine(Path.GetDirectoryName(file)!,
                $"preferences.unreadable-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.json");
            string where;
            try
            {
                File.Move(file, aside, overwrite: true);
                where = $"It has been kept as {aside}.";
            }
            catch (Exception m) when (m is IOException or UnauthorizedAccessException)
            {
                where = $"It couldn't be moved aside ({m.Message}), so it's still at {file}, and will be replaced when a preference changes.";
            }

            return (values, $"Swarf's preferences couldn't be read ({e.Message}), so it has started with the defaults. {where}");
        }
    }

    public string? Get(string key)
    {
        lock (_gate)
        {
            return _editing is { } editing ? editing.Get(key) : _values.GetValueOrDefault(key);
        }
    }

    /// <summary>A preference as the file held it when last read, without this run's changes that couldn't be saved.</summary>
    public string? Kept(string key)
    {
        lock (_gate)
        {
            return _editing is { } editing ? editing.Kept(key) : _pending.TryGetValue(key, out var then) ? then : _values.GetValueOrDefault(key);
        }
    }

    /// <summary>
    /// Sets one preference, and writes it into the file as it is now: read again under a lock, with only this key
    /// changed, so two Swarfs running at once each keep what the other set (one's recent files aren't lost when the other
    /// changes the theme). What the other set is taken up here too.
    /// </summary>
    public void Set(string key, string value) => Edit(p => p.Set(key, value));

    /// <summary>As <see cref="Set"/>, unless the file, read again under the lock, has <paramref name="unless"/> for the key:
    /// another Swarf running at once set it since this one read it.</summary>
    public bool SetUnless(string key, string value, string unless) => Edit(p => IPreferences.SetUnlessIn(p, key, value, unless));

    /// <summary>As <see cref="Edit{T}(Func{IPreferences, T})"/>, for an edit with nothing to return.</summary>
    public void Edit(Action<IPreferences> edit) => Edit<bool>(p =>
    {
        edit(p);
        return true;
    });

    /// <summary>
    /// Reads the file again under the lock and hands <paramref name="edit"/> the preferences as they are there (with this
    /// run's own where the file has none), then writes what it set in one atomic write, and nothing if it set nothing or
    /// threw. Whatever the file holds is taken up here too. An edit inside an edit is part of it: the lock is taken once.
    /// Where the lock can't be taken, this run's own values decide; where the file can't be written, what was set lasts
    /// for this run and the maker is told, once, as for <see cref="Set"/>.
    /// </summary>
    public T Edit<T>(Func<IPreferences, T> edit)
    {
        lock (_gate)
        {
            if (_editing is { } outer)
            {
                // Part of the edit under way, kept in it only if it ends without throwing, as a savepoint is.
                var inner = new Edited(outer);
                _editing = inner;
                T kept;
                try
                {
                    kept = edit(inner);
                }
                finally
                {
                    _editing = outer;
                }

                inner.Keep();
                return kept;
            }

            FileStream? held = null;
            var values = new Dictionary<string, string>(_values, StringComparer.Ordinal);
            try
            {
                held = Lock();
                var (now, problem) = Read(_file);
                if (problem is not null)
                {
                    Report?.Invoke(problem);
                }

                // What this run couldn't write is its own while the file holds what it did then; changed there since,
                // the file's is the later.
                foreach (var (k, then) in _pending.ToList())
                {
                    var there = now.GetValueOrDefault(k);
                    if (there == values.GetValueOrDefault(k))
                    {
                        _pending.Remove(k); // the file has it now: saved, by whichever Swarf
                    }
                    else if (there != then)
                    {
                        _pending.Remove(k);
                        _superseded.Add(k);
                        if (there is null)
                        {
                            values.Remove(k);
                        }
                    }
                }

                foreach (var (k, v) in now.Where(kv => !_pending.ContainsKey(kv.Key)))
                {
                    values[k] = v;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The file can't be read again: this run's own values decide, and what is set can't be written.
                held?.Dispose();
                held = null;
            }

            using (held)
            {
                // The file as it is, without this run's changes that couldn't be saved: what they are changes of.
                var kept = new Dictionary<string, string>(values, StringComparer.Ordinal);
                foreach (var (k, then) in _pending)
                {
                    if (then is null)
                    {
                        kept.Remove(k);
                    }
                    else
                    {
                        kept[k] = then;
                    }
                }

                var edited = new Edited(new Values(values, kept));
                T result;
                _editing = edited;
                try
                {
                    result = edit(edited);
                }
                finally
                {
                    _editing = null;
                }

                if (!edited.Changed)
                {
                    TakeUp(values);
                    return result;
                }

                edited.Keep();
                TakeUp(values);
                try
                {
                    if (held is null)
                    {
                        throw new IOException("the preferences are being written by another Swarf");
                    }

                    AtomicFile.Write(_file, Json(values));
                    Unsaved = null;
                    if (_pending.Count > 0)
                    {
                        // Said, as their not being saved was: the maker may have been told to set them again.
                        _pending.Clear();
                        _toldWriteFailed = false;
                        Report?.Invoke("Your changes to Swarf's preferences that couldn't be saved, kept only until Swarf closed, are saved now.");
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    foreach (var k in edited.Keys)
                    {
                        _pending.TryAdd(k, kept.GetValueOrDefault(k));
                    }

                    Unsaved = $"Swarf's preferences couldn't be saved to {_file} ({e.Message})";
                    // Kept for this run: a preference isn't worth stopping for, but the maker is told it won't last, once.
                    if (!_toldWriteFailed)
                    {
                        _toldWriteFailed = true;
                        Report?.Invoke($"Swarf's preferences couldn't be saved to {_file} ({e.Message}), so changes to them last until Swarf closes.");
                    }
                }

                return result;
            }
        }
    }

    // What the file holds now, with this run's own where it has none, is this run's from here on.
    private void TakeUp(Dictionary<string, string> values)
    {
        _values.Clear();
        foreach (var (k, v) in values)
        {
            _values[k] = v;
        }
    }

    /// <summary>The preferences this run couldn't save that another Swarf has changed since, its own replaced by that
    /// Swarf's, the later, since last asked: for the maker to be told.</summary>
    public IReadOnlyList<string> TakeSuperseded()
    {
        lock (_gate)
        {
            var taken = _superseded.Distinct(StringComparer.Ordinal).ToList();
            _superseded.Clear();
            return taken;
        }
    }

    // The preferences of a dictionary, for an edit to read and set, with the file's own beside them.
    private sealed class Values(Dictionary<string, string> values, Dictionary<string, string> kept) : IPreferences
    {
        public string? Get(string key) => values.GetValueOrDefault(key);

        public string? Kept(string key) => kept.GetValueOrDefault(key);

        public void Set(string key, string value) => values[key] = value;
    }

    /// <summary>A short-lived lock on the preferences, waited for a moment if another Swarf is writing them.</summary>
    private FileStream Lock()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        var path = Path.Combine(Path.GetDirectoryName(_file)!, "preferences.lock");
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (waited.Elapsed < LockWait)
            {
                // Another Swarf is writing: it takes milliseconds. Waits of differing lengths, so two Swarfs waiting
                // don't keep trying at the same moments, and each gets its turn.
                Thread.Sleep(Random.Shared.Next(5, 40));
            }
        }
    }

    private static string Json(Dictionary<string, string> values)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            foreach (var (k, v) in values.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                writer.WriteString(k, v);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
