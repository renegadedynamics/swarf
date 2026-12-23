using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Assist;

/// <summary>Reading and writing .swarf files for the command line and the MCP server, the same way for both.</summary>
public static class GraphFiles
{
    /// <summary>A .swarf file, with its files kept by path read from beside it by the rule opening a document reads by
    /// (C28): those inside its folder; those outside only where <paramref name="readOutside"/> (the command line's
    /// <c>--read-outside yes</c>), else each one's node says it wasn't read.</summary>
    public static async Task<Graph> Load(string path, CancellationToken cancellationToken = default, bool readOutside = false)
    {
        var full = Path.GetFullPath(path);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"There is no file {full}. Make one first (swarf new, or the new_graph tool).", full);
        }

        var graph = GraphFile.Read(await File.ReadAllBytesAsync(full, cancellationToken).ConfigureAwait(false));
        // Its files kept by path read from beside it (D19), as the app reads them when it opens a document.
        return await Task.Run(() => Core.Imports.ImportFiles.Load(graph, Path.GetDirectoryName(full), cancellationToken, chosen: _ => readOutside), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Opens a file in a <see cref="FileWorkspace"/>, lets a tool work on it, and saves it if the tool edited it: the
    /// command line's and <c>swarf mcp</c>'s way with a file, the same for both. A fault in Swarf's own code anywhere in
    /// that (opening, the tool's commands, the work it waited on) is thrown as a <see cref="SwarfFaultException"/> that
    /// names the file and says it was not written; nothing is saved after one.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="work">The tool's work, giving what it says.</param>
    /// <param name="dataFolder">Swarf's data folder, as the head was given it (<see cref="DataFolder"/>), whose
    /// preferences hold the maker's own rows; null for none (Swarf's rows alone, and none kept).</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <returns>What the tool said, and what to say besides (<see cref="SaveIfEdited"/>), with a warning after it if the
    /// maker's own table rows couldn't be read (<see cref="FileWorkspace.ForFile"/>).</returns>
    public static async Task<(string Said, string? Note)> Work(string path, Func<FileWorkspace, Task<string>> work, string? dataFolder,
                                                               CancellationToken cancellationToken = default, bool readOutside = false)
    {
        // The maker's own rows, as the app reads them, so the same edit copies the same figures (D18).
        string? rows = null;
        var (said, note) = await Work(path, work, (graph, name) =>
        {
            (var workspace, rows) = FileWorkspace.ForFile(graph, name, dataFolder);
            return workspace;
        }, cancellationToken, readOutside).ConfigureAwait(false);
        return (said, rows is null ? note : note is null ? $"Warning: {rows}" : $"{note}\nWarning: {rows}");
    }

    /// <param name="path">The file.</param>
    /// <param name="work">The tool's work.</param>
    /// <param name="open">Makes the workspace: the tests of the net make one that isn't strict, or whose opening throws.</param>
    /// <param name="cancellationToken">Stops it.</param>
    internal static async Task<(string Said, string? Note)> Work(string path, Func<FileWorkspace, Task<string>> work, Func<Graph, string, FileWorkspace> open,
                                                                 CancellationToken cancellationToken = default, bool readOutside = false)
    {
        var graph = await Load(path, cancellationToken, readOutside).ConfigureAwait(false);
        try
        {
            var workspace = open(graph, Path.GetFileName(path));
            workspace.Folder = Path.GetDirectoryName(Path.GetFullPath(path));
            var before = workspace.State.Graph;
            // What the store said of a fill while the tool worked (D11): added to the reply where the file is then saved,
            // and so holds what was filled. A command that only reads leaves the file as it was, so "remembered now" would
            // be untrue of it: what it says instead is SaveIfEdited's one note, that the places are this reply's alone.
            var notes = new List<string>();
            void Hear(string words)
            {
                lock (notes)
                {
                    notes.Add(words);
                }
            }

            workspace.Noticed += Hear;
            string said;
            try
            {
                said = await work(workspace).ConfigureAwait(false);
            }
            finally
            {
                workspace.Noticed -= Hear;
            }

            lock (notes)
            {
                if (Edited(workspace, before) && notes.Count > 0)
                {
                    said = $"{said.TrimEnd()}\n{string.Join("\n", notes.Select(n => "NOTE " + n))}";
                }
            }

            return (said, await SaveIfEdited(path, workspace, before, cancellationToken).ConfigureAwait(false));
        }
        catch (SwarfFaultException e) when (e.File is null)
        {
            // Said of the file, which is what the caller has: whatever the fault left in memory, the file wasn't written.
            throw new SwarfFaultException(e.Fault, Path.GetFullPath(path));
        }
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
        // A workspace that met a fault in Swarf holds what the fault left, which is never written over the maker's file.
        if (workspace.Faults.Count > 0)
        {
            throw new SwarfFaultException(workspace.Faults[0], Path.GetFullPath(path));
        }

        var after = workspace.State.Graph;
        var unset = Selectors.All(before).Count(found => Selectors.Outside(before, found.Place, found.Selector));
        // Sketches whose model edges have no place stored (D11): owed their snapshot, filled as a selector is.
        var undrawn = Core.Sketching.Snapshot.Owing(before).Count();
        if (Edited(workspace, before))
        {
            // Edited; or changed with nothing to fill, which no read does: saved, as any change always was, never dropped.
            // What was filled is saved with it, and said, as the edit's own words don't say it.
            await Save(path, after, cancellationToken).ConfigureAwait(false);
            var (paidSelectors, paidSketches) = (unset - Selectors.All(after).Count(found => Selectors.Outside(after, found.Place, found.Selector)), undrawn - Core.Sketching.Snapshot.Owing(after).Count());
            var also = new List<string>();
            if (paidSketches > 0)
            {
                also.Add($"where the model edges of {(paidSketches == 1 ? "1 sketch" : $"{paidSketches} sketches")} are, with {(paidSketches == 1 ? "its" : "their")} drawing as it solves");
            }

            if (paidSelectors > 0)
            {
                also.Add($"what {(paidSelectors == 1 ? "1 selector" : $"{paidSelectors} selectors")} select{(paidSelectors == 1 ? "s" : "")}");
            }

            return also.Count == 0 ? null : $"NOTE The file now also holds {string.Join(", and ", also)}, which it held nothing of: remembered as the graph was worked out, not edited.";
        }

        if (unset == 0 && undrawn == 0)
        {
            return null;
        }

        // Only read. What was filled is known here and not in the file; what couldn't be is known nowhere.
        var still = Selectors.All(after).Count(found => Selectors.Outside(after, found.Place, found.Selector));
        var filled = unset - still;
        var notes = new List<string>();
        var stillUndrawn = Core.Sketching.Snapshot.Owing(after).Count();
        var drawnNames = Core.Sketching.Snapshot.Owing(before).Select(k => k.Id).Where(id => after.Find(id) is { Node: var k } && !Core.Sketching.Snapshot.Owes(k))
            .Select(id => Telling.Name(after, id)).ToList();
        var drawn = drawnNames.Count;
        if (drawn > 0)
        {
            notes.Add($"NOTE {(drawn == 1 ? "1 sketch in this file" : $"{drawn} sketches in this file")} ({string.Join(", ", drawnNames)}) " +
                      $"{(drawn == 1 ? "holds" : "hold")} model edges with no place stored. Where they are was worked out for this reply and is not in the file, " +
                      "as this command only reads: an editing command, or opening the file in Swarf and saving it, stores them.");
        }

        if (stillUndrawn > 0)
        {
            notes.Add($"NOTE {(stillUndrawn == 1 ? "1 sketch in this file holds" : $"{stillUndrawn} sketches in this file hold")} model edges with no place stored, " +
                      $"and {(stillUndrawn == 1 ? "it doesn't" : "they don't")} solve as the graph stands ({(stillUndrawn == 1 ? "its node says" : "their nodes say")} why): " +
                      "where they are is remembered, here or in the file, only once it does.");
        }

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

    // Whether the tool edited what it worked on, so the file is saved: an undo step, or a change with nothing to fill, which
    // no read makes.
    private static bool Edited(FileWorkspace workspace, Graph before) =>
        workspace.State.CanUndo ||
        !ReferenceEquals(before, workspace.State.Graph) && !Selectors.All(before).Any(found => Selectors.Outside(before, found.Place, found.Selector)) && !Core.Sketching.Snapshot.Owing(before).Any();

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
