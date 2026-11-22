namespace Kerf.Swarf.Core.Export;

/// <summary>
/// A file written whole or not at all: the bytes go to a temporary name beside it, then are moved into its place in one
/// step, so a slicer watching the file never reads half of one, and a write that fails leaves the old file (or none) as
/// it was. The temporary file is Swarf's alone (a name no other program uses, beginning with a dot) and is taken away
/// whatever happens; nothing else is ever deleted.
/// </summary>
public static class WholeFiles
{
    /// <summary>What a temporary file's name ends with.</summary>
    public const string Partial = ".swarf-partial";

    /// <summary>Writes the bytes to the path, whole, replacing what is there. Throws what the file system throws.</summary>
    public static void Write(string path, byte[] data)
    {
        var full = Path.GetFullPath(path);
        var folder = Path.GetDirectoryName(full) ?? throw new IOException("The file has no folder.");
        var temporary = Path.Combine(folder, $".{Guid.NewGuid():N}{Partial}");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, full, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    /// <summary><see cref="Write"/>, off the calling thread.</summary>
    public static Task WriteAsync(string path, byte[] data, CancellationToken cancellationToken = default) =>
        Task.Run(() => Write(path, data), cancellationToken);
}
