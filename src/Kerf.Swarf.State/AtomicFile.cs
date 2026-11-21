using System.Text;

namespace Kerf.Swarf.State;

/// <summary>
/// Writes a file so that a crash part-way can't leave it half-written: the text goes to a temporary file beside it,
/// flushed to the disk, which is then moved over the old one in one step. Until the move, the old file is untouched.
/// </summary>
public static class AtomicFile
{
    /// <param name="beforeMove">For tests: runs between writing the temporary file and moving it into place, where a
    /// crash would stop it.</param>
    public static void Write(string path, string text, Action? beforeMove = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Named for this process, so two Swarfs writing one file (the preferences) don't write into each other's.
        var temporary = $"{path}.{Environment.ProcessId}.tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(Encoding.UTF8.GetBytes(text));
                stream.Flush(flushToDisk: true);
            }

            beforeMove?.Invoke();
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            // The old file is as it was; the half-made one goes, so it isn't mistaken for anything later. Rethrown: the
            // caller says what failed.
            TryDelete(temporary);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left behind: a .tmp file is never read, and the original failure is the one to report.
        }
    }
}
