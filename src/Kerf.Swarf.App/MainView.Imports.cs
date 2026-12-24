using Avalonia.Controls;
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
/// brings a STEP, STL, SVG or DXF file in at true size as one edit, asking nothing but an STL's unit, which an STL never says. The file is read off the UI thread,
/// and its parsing is the node's evaluation, off it too, cancelled with the run it belongs to, so the store is never held
/// (C15). A document's files kept by path are read from beside it whenever it is opened or reloaded.
/// </summary>
public sealed partial class MainView
{
    // The unit the document's words are in.
    private Core.Values.NumberUnit LengthUnit => Store.State.Graph.Settings.Length;

    /// <summary>The document's folder on a disk, if it has one: what a file kept by path is relative to.</summary>
    private string? DocumentFolder => Files.CurrentPath is { } path ? Path.GetDirectoryName(path) : null;

    /// <summary>Asks for a file and imports it.</summary>
    public async Task ImportAsync()
    {
        try
        {
            if (await Files.ChooseImportAsync() is { } chosen)
            {
                await ImportAsync(chosen.Name, chosen.Path, chosen.Data);
            }
        }
        catch (ImportException e)
        {
            ShowMessage($"{e.In(LengthUnit).Said} ({e.Code})");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowMessage("The file couldn't be read: the system refused it. Nothing was imported. (swarf.import-file-unreadable)");
        }
    }

    /// <summary>
    /// Make editable (C28): the selected imported drawing made a sketch. The work (reading its file, making the sketch,
    /// solving it and comparing it with the drawing) is done off the UI thread; the store is given only the answer, which it
    /// refuses where the node has changed meanwhile (<see cref="Editable.Apply"/>), so it never waits on the work.
    /// </summary>
    private async Task MakeEditableAsync()
    {
        if (Editable.Unavailable(Store.State) is { } why)
        {
            ShowMessage(why, error: false);
            return;
        }

        var node = Store.State.SelectedNode!;
        ShowMessage($"Making {Telling.Name(Store.State.Graph, node.Id)} editable…", error: false);
        var answer = await Task.Run(() => Editable.Work(node));
        Store.Dispatch(s => Editable.Apply(s, node, answer));
    }

    /// <summary>Asks for a picture and brings it in as a reference image to draw over (Reference image…): what Import… does
    /// with a picture, the chooser showing pictures first. A file of another kind chosen there is refused, saying so.</summary>
    public async Task ImportPictureAsync()
    {
        try
        {
            if (await Files.ChoosePictureAsync() is not { } chosen)
            {
                return;
            }

            if (ImportFiles.OperationFor(chosen.Name) != Core.Operations.BuiltIn.ImportImageId)
            {
                ShowMessage($"{chosen.Name} isn't a picture: Reference image… takes a PNG or a JPEG. Import… takes it as what it is. Nothing was imported. (swarf.import-wrong-kind)");
                return;
            }

            await ImportAsync(chosen.Name, chosen.Path, chosen.Data);
        }
        catch (ImportException e)
        {
            ShowMessage($"{e.In(LengthUnit).Said} ({e.Code})");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowMessage("The file couldn't be read: the system refused it. Nothing was imported. (swarf.import-file-unreadable)");
        }
    }

    /// <summary>
    /// Imports a file the maker chose (Import…, or dropped on the window): the node its kind calls for, after the selected
    /// node, an STL's unit asked first (<see cref="AskUnitsAsync"/>), kept as the maker hasn't chosen otherwise (<see cref="Importing.Brought"/>; always in the document in the
    /// browser, which has no paths), and said once. On a disk the file is read again by Swarf's own rule
    /// (<see cref="ImportFiles.ReadAt(string, CancellationToken)"/>: its real target an ordinary file of its own kind, never
    /// another computer's), not taken from the dialog's bytes, so a link named <c>secret.stl</c> is never read. A file that
    /// doesn't parse as its kind isn't added, and nothing of it is kept. Its reading and parsing run off the UI thread.
    /// </summary>
    public async Task ImportAsync(string name, string? path, byte[] data)
    {
        // The document the import is for, as the maker chose the file: one replaced while the file is read or its unit
        // asked is never given it.
        var document = Store.State.Document;
        var local = OperatingSystem.IsBrowser() ? null : path;
        if (local is not null)
        {
            var read = await Task.Run(() => ImportFiles.ReadAt(local));
            if (read.Bytes is not { } bytes)
            {
                ShowMessage($"{read.Problem} Nothing was imported. (swarf.import-file-unreadable)");
                return;
            }

            data = bytes.ToArray();
            if (read.Real is { } real && DocumentFolder is { } folder && ImportFiles.RealPath(folder) is { } realFolder && !ImportFiles.IsInside(real, realFolder))
            {
                // Chosen by the maker: read again on opening this document, on this computer (C28).
                Importing.Choose(Preferences, Files.CurrentPath, real);
            }
        }

        FileValue file;
        try
        {
            file = Importing.Brought(name, local, data, DocumentFolder);
        }
        catch (ImportException e)
        {
            ShowMessage($"{e.In(LengthUnit).Said} ({e.Code})");
            return;
        }

        var imported = await Task.Run(() => Importing.Read(file, Store.Registry));
        if (Importing.Unread(imported) is { } problem)
        {
            ShowMessage($"{problem.In(LengthUnit).Message} Nothing was imported. ({problem.Code})");
            return;
        }

        var (go, units) = await UnitsFor(file, imported, document, own: null, "imported");
        if (!go)
        {
            return;
        }

        var before = Store.State.Graph;
        Store.Dispatch(s => Importing.Import(s, Store.Registry, file, units));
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

    /// <summary>
    /// An STL's unit, asked (C28): a wrong one is a part 25.4 or 10 times wrong, which no one should find at the slicer.
    /// Its size in every unit and Swarf's guess are said, the guess offered first (or the node's own unit, for a file
    /// chosen again), and the answer is the next default. Whether to go on, and the unit: not for a file that isn't an
    /// STL (null, go on); nothing where it was cancelled, said, or where the document it was for was replaced (before it
    /// was asked, said here; while it was, withdrawn, which the banner says).
    /// </summary>
    private async Task<(bool Go, string? Units)> UnitsFor(FileValue file, Value read, object document, string? own, string done)
    {
        if (!ReferenceEquals(Store.State.Document, document))
        {
            ShowMessage($"{file.Name} wasn't {done}: the document it was for isn't open any more.", error: false);
            return (false, null);
        }

        if (Importing.UnitsQuestion(file, read, Importing.LastUnits(Preferences), own, LengthUnit) is not var (question, guess))
        {
            return (true, null);
        }

        var units = await AskUnitsAsync(question, guess.Key, document);
        if (!ReferenceEquals(Store.State.Document, document))
        {
            return (false, null); // withdrawn, and said
        }

        if (units is null)
        {
            ShowMessage($"{file.Name} wasn't {done}: no unit was chosen for it.", error: false);
            return (false, null);
        }

        Importing.RememberUnits(Preferences, units);
        return (true, units);
    }

    /// <summary>
    /// Asks an STL's unit (C28) in the banner, as every question is asked: the question says the file, that STL says none,
    /// and Swarf's guess with why; its answers are the units, the guess first and marked as the one to take (so the first
    /// Tab reaches it and Enter or Space takes it), then Cancel, which Esc gives. Heard as it is shown, with its answers. The
    /// unit's key, or null where it was cancelled, or withdrawn because the document it was for isn't open any more.
    /// </summary>
    private Task<string?> AskUnitsAsync(string question, string offered, object document)
    {
        var answer = new TaskCompletionSource<string?>();
        BannerMessage? asked = null;
        void Answer(string? key)
        {
            Dealt(asked);
            answer.TrySetResult(key);
        }

        var text = Ui.Text(question);
        text.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        text.Name = "BannerText";
        var answers = new WrapPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, ItemSpacing = Tokens.SpaceS, LineSpacing = Tokens.SpaceS };
        // The three the owner named; a node's own unit outside them (Metres, set in the inspector) offered too, first.
        foreach (var key in MeshImport.Asked.Append(offered).Distinct().OrderBy(k => k == offered ? 0 : 1))
        {
            var unit = Ui.Button(MeshImport.Units.First(u => u.Key == key).Name, () => Answer(key), accent: key == offered);
            unit.Name = $"Units.{key}";
            answers.Children.Add(unit);
        }

        answers.Children.Add(Ui.Button("Cancel", () => Answer(null)).Also(b => b.Name = "Units.Cancel"));
        asked = Ask(question, new StackPanel { Spacing = Tokens.SpaceS, Children = { text, answers } }, unprompted: false, () => Answer(null),
                    Replaced(document));
        return answer.Task;
    }

    /// <summary>"Read it" (C28): the maker chooses a file outside the document's folder that the document names; remembered
    /// on this computer for this document, and read now.</summary>
    internal async Task ReadOutsideAsync(NodeId id)
    {
        if (Store.State.Graph.Find(id)?.Node is not { } node || Importing.FileOf(node) is not { Read.Outside: { } real })
        {
            return;
        }

        Importing.Choose(Preferences, Files.CurrentPath, real);
        var chosen = new HashSet<string>([real], StringComparer.Ordinal);
        // Read on a worker from the graph as it is, and given to the store only if the graph is still that one: an edit made
        // meanwhile is never undone by an older graph. Where one was made, the graph as it now is is read again (the choice
        // is remembered, so that is the same read); only if it keeps changing is it said, so the read is never dropped
        // without a word (the review's fourth round).
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var graph = Store.State.Graph;
            var loaded = await Task.Run(() => ImportFiles.Load(graph, DocumentFolder, chosen: f => chosen.Contains(f) || Importing.IsChosen(Preferences, Files.CurrentPath, f)));
            var applied = false;
            // Not an edit: the document is as it was, its file now read.
            Store.Dispatch(s =>
            {
                if (!ReferenceEquals(s.Graph, graph))
                {
                    return s;
                }

                applied = true;
                return s with { Graph = loaded, Saved = s.Dirty ? s.Saved : loaded };
            });
            if (applied)
            {
                return;
            }
        }

        ShowMessage($"{Path.GetFileName(real)} wasn't read: the document kept changing while it was being read. Choose Read it again. (swarf.import-file-not-read)");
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
                    await ImportAsync(read.Name, read.Path, read.Data);
                }
            }
            catch (ImportException e)
            {
                ShowMessage($"{e.In(LengthUnit).Said} ({e.Code})");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ShowMessage($"{file.Name} couldn't be read: the system refused it. Nothing was imported. (swarf.import-file-unreadable)");
            }
        }
    }

    /// <summary>A graph's files kept by path, read from beside it (<see cref="ImportFiles.Load"/>), off the UI thread.</summary>
    internal Task<Graph> WithFilesAsync(Graph graph, string? folder)
    {
        var document = Files.CurrentPath;
        var preferences = Preferences;
        return ImportFiles.Files(graph).Any(f => f.File.Path is not null)
            ? Task.Run(() => ImportFiles.Load(graph, folder, chosen: real => Importing.IsChosen(preferences, document, real)))
            : Task.FromResult(graph);
    }

    /// <summary>A node's file chosen again (the inspector's Choose file…): read, and set in place of the one it had.</summary>
    internal async Task ChooseFileAgainAsync(NodeId id)
    {
        var document = Store.State.Document;
        try
        {
            if (await Files.ChooseImportAsync() is { } chosen)
            {
                var local = OperatingSystem.IsBrowser() ? null : chosen.Path;
                var data = chosen.Data;
                if (local is not null)
                {
                    var read = await Task.Run(() => ImportFiles.ReadAt(local));
                    if (read.Bytes is not { } bytes)
                    {
                        ShowMessage($"{read.Problem} The file wasn't changed. (swarf.import-file-unreadable)");
                        return;
                    }

                    data = bytes.ToArray();
                    if (read.Real is { } real)
                    {
                        Importing.Choose(Preferences, Files.CurrentPath, real);
                    }
                }

                // A file of another kind is refused before anything is read or asked (an .stl for an Import STEP).
                if (Store.State.Graph.Find(id)?.Node is { } kind && ImportFiles.OperationFor(chosen.Name) != kind.Operation)
                {
                    ShowMessage($"{chosen.Name} isn't a kind of file this node imports; import it as a new node instead. The file wasn't changed. (swarf.import-wrong-kind)");
                    return;
                }

                var file = Importing.Brought(chosen.Name, local, data, DocumentFolder,
                                             embed: Store.State.Graph.Find(id)?.Node is { } node && Importing.FileOf(node) is { IsEmbedded: true } ? true : null);
                var worked = await Task.Run(() => Importing.Read(file, Store.Registry));
                if (Importing.Unread(worked) is { } problem)
                {
                    ShowMessage($"{problem.In(LengthUnit).Message} The file wasn't changed. ({problem.Code})");
                    return;
                }

                // An STL chosen again is asked its unit as any is (C28): another file may be in another unit. The node's own
                // unit is offered first.
                var own = Store.State.Graph.Find(id)?.Node.Arguments.GetValueOrDefault("unit") is Literal { Value: ChoiceValue { Choice: var key } } ? key : null;
                var (go, units) = await UnitsFor(file, worked, document, own, "taken");
                if (!go)
                {
                    return;
                }

                Store.Dispatch(s => Importing.Replace(s, id, file, units));
            }
        }
        catch (ImportException e)
        {
            ShowMessage($"{e.In(LengthUnit).Said} ({e.Code})");
        }
    }
}
