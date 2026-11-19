namespace Kerf.Swarf.App;

/// <summary>
/// Recovery copies as files in a folder of their own (the desktop's: "recovery" beside preferences.json), one for each
/// key, named for it: bracket-1a2b3c4d.swarf-recovery. Each is written atomically (<see cref="AtomicFile"/>).
/// <para>
/// A run holds a key by keeping its lock file (key.lock) open and unshared. The system lets go of it when the run ends,
/// however it ends, so a copy whose lock can be taken was left by a run that's gone, and one whose lock can't be is
/// still being kept by a Swarf that's running (another window), and isn't offered.
/// </para>
/// </summary>
public sealed class FileRecoveryStore(string folder) : IRecoveryStore, IDisposable
{
    private const string Extension = ".swarf-recovery";
    private readonly Dictionary<string, FileStream> _held = new(StringComparer.Ordinal);

    public string Folder => folder;

    public string Where => $"in {folder}";

    /// <summary>For tests: runs between writing a copy's temporary file and moving it into place, where a crash would
    /// stop it.</summary>
    internal Action? BeforeMove { get; set; }

    /// <summary>A key's copy (for tests, and for saying where it is).</summary>
    public string CopyPath(string key) => Path.Combine(folder, key + Extension);

    private string LockPath(string key) => Path.Combine(folder, key + ".lock");

    public IReadOnlyList<RecoveryEntry> TakeLeft()
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var left = new List<RecoveryEntry>();
        foreach (var file in Directory.EnumerateFiles(folder, "*" + Extension).Order(StringComparer.Ordinal))
        {
            var key = Path.GetFileNameWithoutExtension(file);
            if (_held.ContainsKey(key) || !TryHold(key))
            {
                continue;
            }

            try
            {
                left.Add(new RecoveryEntry(key, File.ReadAllText(file)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                left.Add(new RecoveryEntry(key, null, e.Message));
            }
        }

        return left;
    }

    public string Claim(string baseKey)
    {
        for (var n = 1; n <= 1000; n++)
        {
            var key = n == 1 ? baseKey : $"{baseKey}-{n}";
            // A copy no one holds is one the maker hasn't answered for yet (offered, or left by a run that's gone):
            // never written over.
            if (_held.ContainsKey(key) || File.Exists(CopyPath(key)) || !TryHold(key))
            {
                continue;
            }

            return key;
        }

        throw new IOException($"Every recovery copy for {baseKey} in {folder} is taken; remove the ones you don't need.");
    }

    public void Write(string key, string content)
    {
        if (!_held.ContainsKey(key))
        {
            throw new InvalidOperationException($"The recovery copy {key} isn't held by this Swarf, so it isn't written.");
        }

        AtomicFile.Write(CopyPath(key), content, BeforeMove);
    }

    public void Remove(string key)
    {
        var copy = CopyPath(key);
        if (File.Exists(copy))
        {
            File.Delete(copy);
        }

        if (_held.Remove(key, out var held))
        {
            held.Dispose();
            try
            {
                File.Delete(LockPath(key));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Another run took the lock as it was let go; an empty lock file means nothing on its own.
            }
        }
    }

    private bool TryHold(string key)
    {
        // Outside the try: a folder that can't be made is a failure to report, not a key held by another run.
        Directory.CreateDirectory(folder);
        try
        {
            _held[key] = new FileStream(LockPath(key), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false; // held by a Swarf that's running
        }
    }

    /// <summary>Lets go of every key without removing its copy, as a run that ends does (and, in tests, as a crash
    /// does).</summary>
    public void Dispose()
    {
        foreach (var held in _held.Values)
        {
            held.Dispose();
        }

        _held.Clear();
    }
}
