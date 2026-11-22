using Avalonia.Input;
using Avalonia.Platform.Storage;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App;

/// <summary>
/// Importing (the roadmap's "Import"; D19 of docs/format-4.md): "Import…" in the palette, or a file dropped on the window,
/// brings a STEP, STL, SVG or DXF file in at true size with nothing asked, as one edit. The file is read off the UI thread,
/// and its parsing is the node's evaluation, off it too, cancelled with the run it belongs to, so the store is never held
/// (C15). A document's files kept by path are read from beside it whenever it is opened or reloaded.
/// </summary>
public sealed partial class MainView
{
    /// <summary>The document's folder on a disk, if it has one: what a file kept by path is relative to.</summary>
    private string? DocumentFolder => Files.CurrentPath is { } path ? Path.GetDirectoryName(path) : null;

    /// <summary>Asks for a file and imports it.</summary>
    public async Task ImportAsync()
    {
        try
        {
            if (await Files.ChooseImportAsync() is { } chosen)
            {
                Import(chosen.Name, chosen.Path, chosen.Data);
            }
        }
        catch (ImportException e)
        {
            ShowMessage($"{e.Said} ({e.Code})");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowMessage("The file couldn't be read: the system refused it. Nothing was imported. (swarf.import-file-unreadable)");
        }
    }

    /// <summary>
    /// Imports a file whose content has been read: the node its kind calls for, after the selected node, kept as the maker
    /// hasn't chosen otherwise (<see cref="Importing.Brought"/>; always in the document in the browser, which has no
    /// paths), and said once.
    /// </summary>
    public void Import(string name, string? path, byte[] data)
    {
        FileValue file;
        try
        {
            file = Importing.Brought(name, OperatingSystem.IsBrowser() ? null : path, data, DocumentFolder);
        }
        catch (ImportException e)
        {
            ShowMessage($"{e.Said} ({e.Code})");
            return;
        }

        var before = Store.State.Graph;
        Store.Dispatch(s => Importing.Import(s, Store.Registry, file));
        var now = Store.State;
        if (ReferenceEquals(now.Graph, before))
        {
            return; // refused: the store says why
        }

        if (now.Selected is { } id)
        {
            ShowMessage(Importing.Said(file, Telling.Name(now.Graph, id)) + (OperatingSystem.IsBrowser() ? " In the browser every file is kept in the document." : ""), error: false);
        }

        Model.FitWhenShown();
    }

    /// <summary>A file dropped on the window: a graph (.swarf) is opened, asking first where there are unsaved changes; a
    /// file Swarf imports is imported, each that was dropped; anything else is said.</summary>
    private void TakeDrops()
    {
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (e.Handled || e.DataTransfer.TryGetFiles() is not { } items)
            {
                return;
            }

            e.Handled = true;
            Ui.Observe(DroppedAsync([.. items.OfType<IStorageFile>()]));
        });
    }

    private async Task DroppedAsync(IReadOnlyList<IStorageFile> files)
    {
        foreach (var file in files)
        {
            if (file.Name.EndsWith(".swarf", StringComparison.OrdinalIgnoreCase) && file.TryGetLocalPath() is { } graph)
            {
                await OpenFromSystemAsync(graph);
                continue;
            }

            if (ImportFiles.OperationFor(file.Name) is null)
            {
                ShowMessage($"{file.Name} isn't a file Swarf opens or imports: it opens graphs (.swarf) and imports {ImportFiles.KindsSaid}. (swarf.import-wrong-kind)");
                continue;
            }

            try
            {
                if (await StorageFiles.Read(file) is { } read)
                {
                    Import(read.Name, read.Path, read.Data);
                }
            }
            catch (ImportException e)
            {
                ShowMessage($"{e.Said} ({e.Code})");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ShowMessage($"{file.Name} couldn't be read: the system refused it. Nothing was imported. (swarf.import-file-unreadable)");
            }
        }
    }

    /// <summary>A graph's files kept by path, read from beside it (<see cref="ImportFiles.Load"/>), off the UI thread.</summary>
    internal static Task<Graph> WithFilesAsync(Graph graph, string? folder) =>
        ImportFiles.Files(graph).Any(f => f.File.Path is not null) ? Task.Run(() => ImportFiles.Load(graph, folder)) : Task.FromResult(graph);

    /// <summary>A node's file chosen again (the inspector's Choose file…): read, and set in place of the one it had.</summary>
    internal async Task ChooseFileAgainAsync(NodeId id)
    {
        try
        {
            if (await Files.ChooseImportAsync() is { } chosen)
            {
                var file = Importing.Brought(chosen.Name, OperatingSystem.IsBrowser() ? null : chosen.Path, chosen.Data, DocumentFolder,
                                             embed: Store.State.Graph.Find(id)?.Node is { } node && Importing.FileOf(node) is { IsEmbedded: true } ? true : null);
                Store.Dispatch(s => Importing.Replace(s, id, file));
            }
        }
        catch (ImportException e)
        {
            ShowMessage($"{e.Said} ({e.Code})");
        }
    }
}
