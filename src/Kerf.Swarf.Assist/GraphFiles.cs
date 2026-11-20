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
    /// (null for nothing). An edit is an undo step. Working a graph out also fills, with no undo step, what each selector
    /// selects where the file held none (<c>"expect": "unset"</c>; D6 of docs/format-4.md): that alone is not an edit,
    /// and a command that only reads (show, check, describe, render, export) never writes the file it read. It says
    /// instead that the file still holds them unset, so nobody takes a clean check for a file that could warn of a
    /// change. An edit saves the graph whole, with what was filled.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="workspace">The workspace the tool worked in.</param>
    /// <param name="before">The graph as the file held it.</param>
    /// <param name="cancellationToken">Stops the save.</param>
    public static async Task<string?> SaveIfEdited(string path, FileWorkspace workspace, Graph before, CancellationToken cancellationToken = default)
    {
        var after = workspace.State.Graph;
        if (ReferenceEquals(before, after))
        {
            return null;
        }

        var unset = before.EveryNode().Sum(node => Nested.All(node.Arguments.Values).Count(a => a is Selector { Steps: not null, Expect: null }));
        if (workspace.State.CanUndo || unset == 0)
        {
            // Edited; or changed with nothing to fill, which no read does: saved, as any change always was, never dropped.
            await Save(path, after, cancellationToken).ConfigureAwait(false);
            return null;
        }

        return $"NOTE {(unset == 1 ? "1 selector in this file holds" : $"{unset} selectors in this file hold")} nothing of what " +
               $"{(unset == 1 ? "it" : "they")} selected when made (\"expect\": \"unset\"), so {(unset == 1 ? "it" : "they")} can't warn of a change made " +
               "since. What is selected now was worked out for this reply and not written: this command only reads. Any edit to the file saves it.";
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
