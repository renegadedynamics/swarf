using System.Diagnostics;
using System.Globalization;

namespace Kerf.Swarf.App;

/// <summary>
/// Recovery copies as files in a folder of their own (the desktop's: "recovery" beside preferences.json), one for each
/// key, named for it: bracket-1a2b3c4d.swarf-recovery. Each is written atomically (<see cref="AtomicFile"/>).
/// <para>
/// A run holds a key by keeping its lock file (key.lock) open and unshared. The system lets go of it when the run ends,
/// however it ends, so a copy whose lock can be taken was left by a run that's gone, and one whose lock can't be is
/// still being kept by a Swarf that's running (another window), and isn't offered. Lock files are never deleted: one
/// deleted as it's let go could be opened by one run and made afresh by another, and then two runs would hold one key.
/// They're empty, one for each file that has had a copy.
/// </para>
/// <para>
/// A copy the maker discards goes to "discarded" beside the recovery folder, not away, and is deleted there after
/// <see cref="KeepDiscarded"/>.
/// </para>
/// </summary>
public sealed class FileRecoveryStore(string folder) : IRecoveryStore, IDisposable
{
    private const string Extension = ".swarf-recovery";

    /// <summary>How long a discarded copy is kept.</summary>
    public static readonly TimeSpan KeepDiscarded = TimeSpan.FromDays(30);

    private readonly Dictionary<string, FileStream> _held = new(StringComparer.Ordinal);

    public string Folder => folder;

    /// <summary>Where discarded copies go: beside the recovery folder.</summary>
    public string DiscardedFolder => Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)))!, "discarded");

    public string Where => $"in {folder}";

    public string? Caveat { get; private set; }

    /// <summary>For tests: runs between writing a copy's temporary file and moving it into place, where a crash would
    /// stop it.</summary>
    internal Action? BeforeMove { get; set; }

    /// <summary>For tests: whether locks work here, in place of trying (a folder without them can't be made on
    /// demand).</summary>
    internal bool? LocksWorkHere { get; set; }

    /// <summary>A key's copy (for tests, and for saying where it is).</summary>
    public string CopyPath(string key) => Path.Combine(folder, key + Extension);

    private string LockPath(string key) => Path.Combine(folder, key + ".lock");

    public string? Locate(string key) => CopyPath(key);

    public Task<RecoveryScan> TakeLeftAsync()
    {
        if (!Directory.Exists(folder))
        {
            return Task.FromResult(new RecoveryScan([], 0));
        }

        Caveat = (LocksWorkHere ?? LocksWork()) ? null
            : $"Swarf can't lock files {Where} (a network home folder, perhaps), so its recovery copies there can't be " +
              "protected from another Swarf running at the same time: two windows could offer, or write, the same copy.";
        CleanUp();

        var left = new List<RecoveryEntry>();
        var inUse = 0;
        foreach (var file in Directory.EnumerateFiles(folder, "*" + Extension).Order(StringComparer.Ordinal))
        {
            var key = Path.GetFileNameWithoutExtension(file);
            if (_held.ContainsKey(key))
            {
                continue;
            }

            // One file's failure is that copy's, said with it; the scan goes on to the rest.
            try
            {
                if (!TryHold(key))
                {
                    inUse++;
                    continue;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                left.Add(new RecoveryEntry(key, null, $"its lock file can't be opened ({e.Message})"));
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

        return Task.FromResult(new RecoveryScan(left, inUse));
    }

    /// <summary>Whether an unshared lock here keeps a second opening out (it doesn't on some network folders, or with
    /// .NET's file locking turned off).</summary>
    private bool LocksWork()
    {
        var probe = Path.Combine(folder, $"probe.{Environment.ProcessId}.lock");
        try
        {
            using var first = new FileStream(probe, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            try
            {
                using var second = new FileStream(probe, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return false;
            }
            catch (IOException)
            {
                return true;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true; // can't tell; writing copies will say if the folder can't be written
        }
        finally
        {
            TryDelete(probe); // named for this run only, so no other run opens it
        }
    }

    /// <summary>Temporary files left by a run killed between writing a copy and moving it into place (named for that run's
    /// process, which is gone), and discarded copies past their time.</summary>
    private void CleanUp()
    {
        foreach (var temporary in Directory.EnumerateFiles(folder, "*.tmp"))
        {
            var parts = Path.GetFileName(temporary).Split('.');
            if (parts.Length >= 3 && int.TryParse(parts[^2], CultureInfo.InvariantCulture, out var pid) && pid != Environment.ProcessId && !Running(pid))
            {
                TryDelete(temporary);
            }
        }

        if (Directory.Exists(DiscardedFolder))
        {
            foreach (var old in Directory.EnumerateFiles(DiscardedFolder).Where(f => File.GetLastWriteTimeUtc(f) < DateTime.UtcNow - KeepDiscarded))
            {
                TryDelete(old);
            }
        }
    }

    private static bool Running(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Tidying only: a file left here is never read as a copy, and is tried again next start.
        }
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

        Release(key);
    }

    public string Discard(string key)
    {
        var copy = CopyPath(key);
        var aside = Path.Combine(DiscardedFolder, $"{key}-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}{Extension}");
        if (!File.Exists(copy))
        {
            Release(key);
            return "It was already gone.";
        }

        Directory.CreateDirectory(DiscardedFolder);
        File.Move(copy, aside, overwrite: true);
        File.SetLastWriteTimeUtc(aside, DateTime.UtcNow); // its 30 days start now
        Release(key);
        return $"It's been moved to {aside}, and is deleted after {KeepDiscarded.Days} days.";
    }

    // The lock is closed, never deleted (see the class's summary).
    private void Release(string key)
    {
        if (_held.Remove(key, out var held))
        {
            held.Dispose();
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
