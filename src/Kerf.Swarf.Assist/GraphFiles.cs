using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;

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

    /// <summary>
    /// Saves a file a tool has worked on, if the tool edited it, and gives what to say besides the tool's own words
    /// (null for nothing). An edit is an undo step. Working a graph out also fills, with no undo step, what each
    /// selector that remembers nothing selects (<c>"expect": "unset"</c>; D6 of docs/format-4.md): a fill is not an
    /// edit, and a command that only reads (show, check, describe, render, export) never writes the file it read. It
    /// says instead what is so: which selectors the file still holds unset though what they select is now known (the
    /// next edit saves that), and which can't be worked out at all as the graph stands, and so remember nothing.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="workspace">The workspace the tool worked in.</param>
    /// <param name="before">The graph as the file held it.</param>
    /// <param name="cancellationToken">Stops the save.</param>
    public static async Task<string?> SaveIfEdited(string path, FileWorkspace workspace, Graph before, CancellationToken cancellationToken = default)
    {
        var after = workspace.State.Graph;
        var unset = Selectors.All(before).Count(found => found.Selector.IsOwed);
        if (workspace.State.CanUndo || !ReferenceEquals(before, after) && unset == 0)
        {
            // Edited; or changed with nothing to fill, which no read does: saved, as any change always was, never dropped.
            await Save(path, after, cancellationToken).ConfigureAwait(false);
            return null;
        }

        if (unset == 0)
        {
            return null;
        }

        // Only read. What was filled is known here and not in the file; what couldn't be is known nowhere.
        var still = Selectors.All(after).Count(found => found.Selector.IsOwed);
        var filled = unset - still;
        var notes = new List<string>();
        if (filled > 0)
        {
            notes.Add($"NOTE {(filled == 1 ? "1 selector in this file holds" : $"{filled} selectors in this file hold")} nothing of what " +
                      $"{(filled == 1 ? "it" : "they")} selected when made (\"expect\": \"unset\"). What {(filled == 1 ? "it selects" : "each selects")} " +
                      "now is in this reply, and is what it will remember once the file is next edited and saved; this command only reads, so the file " +
                      $"still holds {(filled == 1 ? "it" : "them")} unset, and {(filled == 1 ? "it" : "they")} can't yet warn of a change.");
        }

        if (still > 0)
        {
            notes.Add($"NOTE {(still == 1 ? "1 selector in this file holds" : $"{still} selectors in this file hold")} nothing of what " +
                      $"{(still == 1 ? "it" : "they")} selected when made, and what {(still == 1 ? "it selects" : "they select")} can't be worked out as " +
                      $"the graph stands ({(still == 1 ? "its node says" : "their nodes say")} why, or nothing reaches {(still == 1 ? "it" : "them")}): " +
                      "nothing is remembered, here or in the file, until it can be.");
        }

        return string.Join("\n", notes);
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
