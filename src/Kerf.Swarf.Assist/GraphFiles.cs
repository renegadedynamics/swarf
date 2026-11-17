using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.Assist;

/// <summary>Reading and writing .swarf files for the command line and the MCP server, the same way for both.</summary>
public static class GraphFiles
{
    public static async Task<Graph> Load(string path, CancellationToken cancellationToken = default)
    {
        var full = Path.GetFullPath(path);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"There is no file {full}. Make one first (swarf new, or the new_graph tool).", full);
        }

        return GraphFile.Read(await File.ReadAllBytesAsync(full, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Written beside the file and moved over it, so a failure halfway never leaves half a graph (and a watching
    /// Swarf sees one change).</summary>
    public static async Task Save(string path, Graph graph, CancellationToken cancellationToken = default)
    {
        var full = Path.GetFullPath(path);
        var temporary = full + ".saving";
        await File.WriteAllTextAsync(temporary, GraphFile.Write(graph), cancellationToken).ConfigureAwait(false);
        File.Move(temporary, full, overwrite: true);
    }
}
