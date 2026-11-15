using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Sheets;

namespace Kerf.Swarf.Assist;

/// <summary>Reading and writing .swarf files for the command line and the MCP server, the same way for both.</summary>
public static class SheetFiles
{
    public static async Task<Sheet> Load(string path, CancellationToken cancellationToken = default)
    {
        var full = Path.GetFullPath(path);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"There is no file {full}. Make one first (swarf new, or the new_sheet tool).", full);
        }

        return SheetFile.Read(await File.ReadAllBytesAsync(full, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Written beside the file and moved over it, so a failure halfway never leaves half a sheet (and a watching
    /// Swarf sees one change).</summary>
    public static async Task Save(string path, Sheet sheet, CancellationToken cancellationToken = default)
    {
        var full = Path.GetFullPath(path);
        var temporary = full + ".saving";
        await File.WriteAllTextAsync(temporary, SheetFile.Write(sheet), cancellationToken).ConfigureAwait(false);
        File.Move(temporary, full, overwrite: true);
    }
}
