using System.Text;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    // ----- Files

    /// <summary>Asks whether to throw away unsaved changes; true straight away if there are none.</summary>
    public Task<bool> ConfirmDiscardAsync(string doing)
    {
        if (!Store.State.Dirty)
        {
            return Task.FromResult(true);
        }

        // Another question about the document still waiting is withdrawn first, said, before anything is touched.
        WithdrawQuestions("another was asked in its place.");
        var answer = new TaskCompletionSource<bool>();
        BannerMessage? asked = null;
        void Answer(bool discard)
        {
            Dealt(asked);
            answer.TrySetResult(discard);
        }

        var question = $"{Store.State.FileName ?? "This graph"} has unsaved changes. Discard them and {doing}?";
        var text = Ui.Text(question);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        asked = Ask(question, new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children =
            {
                text,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { Ui.Button("Discard", () => Answer(true), accent: true), Ui.Button("Cancel", () => Answer(false)) } },
            },
        }, unprompted: false, () => Answer(false), Replaced(Store.State.Document),
            // Saved while it waited: nothing would be discarded, so the flow goes ahead, as it does for a saved document.
            settled: s => !s.Dirty, proceed: () => Answer(true)); // New, Open, a file opened from the system: the maker's choice
        return answer.Task;
    }

    // ----- The file changed on disk (C21: the swarf command line, or an assistant through it)

    private FileSystemWatcher? _watcher;
    // The file's bytes as Swarf last read or wrote them, so its own saves aren't news. Bytes, not text: reading as text
    // drops a byte-order mark, which made an unchanged file look changed.
    private byte[]? _onDisk;

    /// <summary>A graph from a file's bytes. A UTF-8 byte-order mark (which some editors write) is the reader's to
    /// step over, for every way a file is opened (the command line and the assistants' tools too).</summary>
    private static Core.Graphs.Graph ReadGraph(byte[] data) => GraphFile.Read(data);

    /// <summary>Watches the current file, if it is on a disk, for changes made outside Swarf.</summary>
    private void Watch(byte[]? data)
    {
        _watcher?.Dispose();
        _watcher = null;
        _onDisk = data;
        if (Files.CurrentPath is not { } path || !File.Exists(path))
        {
            return;
        }

        _watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            EnableRaisingEvents = true,
        };
        // Raised on the watcher's own thread: posted to the view's dispatcher (never Dispatcher.UIThread looked up from there;
        // see PostingHere).
        void Changed(object? sender, FileSystemEventArgs e) => Dispatcher.Post(() => Ui.Observe(CheckDiskAsync()));
        _watcher.Changed += Changed;
        _watcher.Renamed += (s, e) => Changed(s, e); // the command line writes beside the file and moves it over
        _watcher.Created += Changed;
    }

    /// <summary>
    /// Looks at the current file on disk; if it isn't what Swarf last read or wrote, offers to reload it (warning that
    /// unsaved changes would go). Reloading is one undo step, and keeps the assistant's marks.
    /// </summary>
    // The question about a change on disk, while it's unanswered.
    private BannerMessage? _diskQuestion;

    public async Task CheckDiskAsync()
    {
        if (Files.CurrentPath is not { } path || !File.Exists(path))
        {
            return;
        }

        byte[] text;
        try
        {
            text = await File.ReadAllBytesAsync(path);
        }
        catch (IOException)
        {
            return; // still being written: the next change notice comes when it's done
        }

        if (_onDisk is not null && text.AsSpan().SequenceEqual(_onDisk))
        {
            return;
        }

        var name = Path.GetFileName(path);
        var dirty = Store.State.Dirty;
        var message = Ui.Text(dirty
            ? $"{name} has changed on disk (by the swarf command line, perhaps). Reloading it discards your unsaved changes here."
            : $"{name} has changed on disk (by the swarf command line, perhaps). Reload it? Undo takes you back.",
            colour: dirty ? Tokens.Warning : Tokens.Text);
        message.TextWrapping = TextWrapping.Wrap;
        message.Name = "BannerText";
        BannerMessage? asked = null;
        var reload = Ui.Button("Reload", () =>
        {
            Dealt(asked);
            try
            {
                var graph = ReadGraph(text);
                _onDisk = text;
                Ui.Observe(ReloadedAsync(graph));
            }
            catch (GraphFileException e)
            {
                ShowMessage($"{name} couldn't be read: {e.Message}");
            }
        }, accent: true);
        reload.Name = "Reload";
        var keep = Ui.Button("Keep mine", () =>
        {
            Dealt(asked);
            _onDisk = text; // asked once for this change
        });
        // A newer change on disk replaces the question about an older one, still unanswered: only the newest can be
        // reloaded.
        if (_diskQuestion is { } older)
        {
            Dealt(older);
        }

        asked = _diskQuestion = Ask(message.Text!, new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { message, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { reload, keep } } },
        }, unprompted: true, () =>
        {
            Dealt(asked);
            _onDisk = text; // Esc keeps the maker's, the safe answer
        }); // the file changed outside Swarf
    }

    // A graph read again from its file, with its files kept by path read from beside it (D19), off the UI thread.
    private async Task ReloadedAsync(Core.Graphs.Graph graph)
    {
        var loaded = await WithFilesAsync(graph, DocumentFolder);
        Store.Dispatch(s => Commands.Reloaded(s, loaded));
    }

    public async Task NewAsync()
    {
        if (await ConfirmDiscardAsync("start a new graph"))
        {
            Files.Forget();
            Watch(null);
            Store.Dispatch(s => Commands.New(s.Library));
        }
    }

    public async Task OpenAsync()
    {
        if (!await ConfirmDiscardAsync("open another"))
        {
            return;
        }

        try
        {
            if (await Files.OpenAsync() is { } file)
            {
                // Its files kept by path read from beside it, off the UI thread (D19).
                var graph = await WithFilesAsync(ReadGraph(file.Data), DocumentFolder);
                Store.Dispatch(s => Commands.Opened(graph, file.Name, Folding.Remembered(Preferences?.Get(Folding.Key), graph), s.Library));
                Watch(file.Data);
                RememberRecent();
                Model.FitWhenShown();
            }
        }
        catch (Exception e)
        {
            ShowMessage(e is GraphFileException ? e.Message : $"The file couldn't be opened: {e.Message}");
        }
    }

    /// <summary>Opens a graph by its path, as the desktop does with a file on its command line (a double-click on a
    /// .swarf file). Nothing to discard: it happens as Swarf starts.</summary>
    public async Task OpenPathAsync(string path)
    {
        try
        {
            if (await Files.OpenPathAsync(path) is { } file)
            {
                var graph = await WithFilesAsync(ReadGraph(file.Data), DocumentFolder);
                Store.Dispatch(s => Commands.Opened(graph, file.Name, Folding.Remembered(Preferences?.Get(Folding.Key), graph), s.Library));
                Watch(file.Data);
                RememberRecent();
                Model.FitWhenShown();
            }
            else
            {
                ShowMessage($"There's no file at {path}.");
            }
        }
        catch (Exception e)
        {
            ShowMessage(e is GraphFileException ? e.Message : $"The file couldn't be opened: {e.Message}");
        }
    }

    /// <summary>Opens a graph the system hands Swarf while it may already have one open (Finder on a Mac): asks first
    /// if there are unsaved changes.</summary>
    public async Task OpenFromSystemAsync(string path)
    {
        if (await ConfirmDiscardAsync($"open {Path.GetFileName(path)}"))
        {
            await OpenPathAsync(path);
        }
    }

    public Task OpenExampleAsync() => OpenExampleAsync(Examples.Bracket(), "Bracket example");

    public async Task OpenExampleAsync(Core.Graphs.Graph graph, string name)
    {
        if (await ConfirmDiscardAsync("open the example"))
        {
            Files.Forget();
            Watch(null);
            // A new document that starts as the example: saving asks where, and it counts as unsaved until then.
            Store.Dispatch(s => Commands.Opened(graph, name, library: s.Library) with { FileName = null, Saved = Core.Graphs.Graph.Empty });
            Model.FitWhenShown();
        }
    }

    public async Task SaveAsync(bool ask)
    {
        try
        {
            var s = Store.State;
            var data = Encoding.UTF8.GetBytes(GraphFile.Write(s.Graph, Store.Registry));
            var folder = DocumentFolder;
            if (await Files.SaveAsync(data, s.FileName ?? "Untitled.swarf", ask) is { } name)
            {
                // Saved into another folder: its files kept by a relative path are kept relative to the new one (D19), and
                // the file written again with them, so it still finds them.
                if (DocumentFolder is { } now && now != folder && Importing.Rebased(s.Graph, folder, now) is var rebased && !ReferenceEquals(rebased, s.Graph))
                {
                    Store.Dispatch(state => state.Edits == s.Edits ? state with { Graph = rebased } : state);
                    s = Store.State;
                    data = Encoding.UTF8.GetBytes(GraphFile.Write(rebased, Store.Registry));
                    await Files.SaveAsync(data, name, ask: false);
                }

                // The graph saved is the one written, even if it was edited while the dialog was open. A selector filled
                // meanwhile is no edit: the document is as saved, and the next save writes what it now remembers.
                Store.Dispatch(now => now.Edits == s.Edits ? Commands.Saved(now, name) : now with { FileName = name });
                // Files kept by path outside the folder it is now in were chosen by the maker in this session, or read under
                // an earlier choice: remembered for it where it now is, so opening it again reads them (C28).
                if (DocumentFolder is { } savedIn && Core.Imports.ImportFiles.RealPath(savedIn) is { } realSaved)
                {
                    foreach (var (_, _, file) in Core.Imports.ImportFiles.Files(Store.State.Graph))
                    {
                        if (file.Read is { Real: { } real, Bytes: not null } && !Core.Imports.ImportFiles.IsInside(real, realSaved))
                        {
                            Importing.Choose(Preferences, Files.CurrentPath, real);
                        }
                    }
                }
                Watch(data);
                _autosave?.Saved(); // changed while the dialog was open: the copy follows the file
                RememberRecent();
            }
        }
        catch (Exception e)
        {
            ShowMessage($"The graph couldn't be saved: {e.Message}");
        }
    }

    /// <summary>
    /// Exports the model as STL, 3MF, glTF, STEP, BREP, SVG or DXF, to a file the maker chooses: the selected node's result where the
    /// format takes it, else the model's end, as the view shows it, said where it isn't the last node (<see cref="Exports"/>,
    /// as the command line and the assistants do). One
    /// action, no questions: the document's own export settings, every body shown, each named as the list of bodies names
    /// it. What was left out or approximated is said with the file; a body hidden in the view is left out, with a button to
    /// export again with it.
    /// </summary>
    public async Task ExportShapeAsync(ShapeFormat format, bool withHidden = false, bool asDrawn = false, Proof proof = Proof.NotAsked)
    {
        if (await WriteExportAsync(format, withHidden, asDrawn, proof) is not var (file, s))
        {
            return;
        }

        var stem = Path.GetFileNameWithoutExtension(s.FileName ?? "Model");
        var extension = ShapeExport.Extension(format);
        string? name;
        try
        {
            name = await Files.ExportAsync(file.Data, $"{stem}.{extension}", ShapeExport.TypeName(format), extension);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowMessage("The file couldn't be written there: the system refused it. Choose another folder and export again. (swarf.export-not-written)", now: true);
            return;
        }

        if (name is not null)
        {
            SayExported(file, s, format, $"as {name}", () => Ui.Observe(ExportShapeAsync(format, withHidden: true, asDrawn, proof)),
                        () => Ui.Observe(ExportShapeAsync(format, withHidden, asDrawn: true, proof)));
        }
    }

    /// <summary>The formats an export with proof is offered in: what a printer's or another program's file is made from.</summary>
    private static readonly (ShapeFormat Format, string Name)[] Provable =
        [(ShapeFormat.Step, "STEP, for other CAD programs"), (ShapeFormat.ThreeMf, "3MF, for 3D printing"), (ShapeFormat.Stl, "STL, for 3D printing")];

    /// <summary>
    /// Asks which file, and what to do where the model can't be proved, then exports it once Kerf has checked it closely (step 28 of
    /// docs/kerf-features.md). Apart from the plain exports, which ask nothing (C27).
    /// </summary>
    public void ExportWithProof()
    {
        const string question = "Export with proof";
        BannerMessage? asked = null;
        var formats = Provable.Select((f, i) => new RadioButton { Content = Ui.Text(f.Name), IsChecked = i == 0, GroupName = "ExportProofFormat", Name = $"ExportProof.{f.Format}" }).ToList();
        void Go(Proof proof)
        {
            var format = Provable[Math.Max(0, formats.FindIndex(f => f.IsChecked == true))].Format;
            Dealt(asked);
            Ui.Observe(ExportShapeAsync(format, proof: proof));
        }

        var title = Ui.Text(question, weight: Avalonia.Media.FontWeight.SemiBold);
        title.Name = "BannerText";
        var text = Ui.Text("Kerf checks the whole model closely first, which can take as long as the model took to make. A model with a drawn sketch, a fillet, " +
                           "a loft or an import in it can't be proved yet.");
        text.TextWrapping = TextWrapping.Wrap;
        text.TextTrimming = TextTrimming.None;
        var choices = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceL };
        choices.Children.AddRange(formats);
        var only = Ui.Button("Export only if it is proved", () => Go(Proof.Required), accent: true);
        only.Name = "ExportProof.only";
        var said = Ui.Button("Export, and say whether it is", () => Go(Proof.Said));
        said.Name = "ExportProof.said";
        var cancel = Ui.Button("Cancel", () => Dealt(asked));
        cancel.Name = "ExportProof.cancel";
        asked = Ask(question, new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { title, text, choices, new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceS, LineSpacing = Tokens.SpaceXs, Children = { only, said, cancel } } },
        }, unprompted: false, () => Dealt(asked), Replaced(Store.State.Document));
    }

    /// <summary>
    /// Exports the model as 3MF and opens it in the maker's slicer (desktop only: <see cref="SlicerService"/>), the file
    /// written where the slicer can load it again when it is exported again. Said as any export is, with the slicer's name.
    /// </summary>
    public async Task OpenInSlicerAsync(bool withHidden = false, bool asDrawn = false)
    {
        if (Slicer is not { } slicer)
        {
            ShowMessage("Opening a file in a slicer needs Swarf on the desktop: a browser can't start a program. Export as 3MF and open the download in your slicer. (swarf.slicer-not-here)");
            return;
        }

        if (await WriteExportAsync(ShapeFormat.ThreeMf, withHidden, asDrawn) is not var (file, s))
        {
            return;
        }

        try
        {
            var (path, used, notes) = slicer.Open(file.Data, Path.GetFileNameWithoutExtension(s.FileName ?? "Model"), "3mf");
            var where = used is null ? $"and opened {Path.GetFileName(path)} with the system's program for 3MF" : $"and opened it in {used}";
            SayExported(file, s, ShapeFormat.ThreeMf, where, () => Ui.Observe(OpenInSlicerAsync(withHidden: true, asDrawn)),
                        () => Ui.Observe(OpenInSlicerAsync(withHidden, asDrawn: true)), notes);
        }
        catch (SlicerException e)
        {
            ShowMessage($"{e.Message} ({e.Code})", now: true);
        }
    }

    /// <summary>The desktop's slicers, where Swarf can start one; null in the browser, which can't.</summary>
    public SlicerService? Slicer { get; set; }

    /// <summary>
    /// Works out an export off the UI thread, from the state as it is once its results are in, with Cancel in the banner
    /// and each body said as it is meshed. The store is never held: the maker goes on editing, and the export is of the
    /// graph as it was. Null where it was refused or cancelled, which is said. Its Cancel, and what it says, are shown at
    /// once, never behind a message waiting to be dismissed (see BannerMessage): a warning about what was just written
    /// mustn't wait behind something else. Cancel is shown before the export waits for the results it is of, and cancels
    /// that wait too: while a long evaluation ran, the export was begun but showed nothing, and couldn't be cancelled.
    /// </summary>
    private async Task<(ShapeFile File, AppState State)?> WriteExportAsync(ShapeFormat format, bool withHidden, bool asDrawn = false, Proof proof = Proof.NotAsked)
    {
        using var cancel = new CancellationTokenSource();
        var shown = proof == Proof.NotAsked ? $"Exporting as {ShapeExport.TypeName(format)}…" : $"Checking the model closely, then exporting as {ShapeExport.TypeName(format)}…";
        ShowMessage(shown, error: false, action: ("Cancel", "ExportCancel", cancel.Cancel), now: true);
        var done = false;
        var progress = new Progress<ExportProgress>(p =>
        {
            // A report posted before the end but run after it is let go of: its message would never be taken away.
            if (done || cancel.IsCancellationRequested || p.Of < 2)
            {
                return;
            }

            var was = shown;
            shown = $"Exporting as {ShapeExport.TypeName(format)}: body {p.Body} of {p.Of}{(p.Name is { } n ? $" ({n})" : "")}…";
            ShowMessage(shown, error: false, action: ("Cancel", "ExportCancel", cancel.Cancel), now: true, replacing: was);
        });
        try
        {
            await Store.Idle.WaitAsync(cancel.Token);
            var s = Store.State;
            // The print checks' findings where the panel has them for this very state; an export never runs them itself.
            var report = Model.Print.Stale ? null : Model.Print.Report;
            var file = await Task.Run(() => Exports.Write(s, format, withHidden: withHidden, progress: progress, cancellationToken: cancel.Token,
                                                          checkedReport: report, asDrawn: asDrawn, proof: proof), cancel.Token);
            return (file, s);
        }
        catch (ShapeExportException e)
        {
            ShowMessage($"{e.In(LengthUnit).Said} ({e.Code})", now: true);
            return null;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            ShowMessage("The export was cancelled; nothing was written.", error: false, now: true);
            return null;
        }
        finally
        {
            done = true;
            WithdrawMessage(shown);
        }
    }

    /// <summary>
    /// What an export wrote, said once in the banner: what it was of, where it went, its size (bodies, triangles, bytes and
    /// the tolerance for a mesh), then every note with its code, Kerf's words after Swarf's (D17). A body left out as
    /// hidden gives the button to do it again with it.
    /// </summary>
    private void SayExported(ShapeFile file, AppState s, ShapeFormat format, string where, Action again, Action? asDrawn = null, IReadOnlyList<string>? more = null)
    {
        var label = Tree.Label(s.Graph, file.Node);
        var message = $"Exported {label}'s result {where}: {Size(file, format, s.Graph.Settings.Export, s.Graph.Settings.Length)}.";
        // Which node was taken as the model, where it isn't the last node: a note, said first, never a warning.
        var noted = string.Concat(file.Noted.Select(n => $" {n.Message} ({n.Code})"));
        var said = string.Concat(file.Warnings.Select(w => $" {(w.Grave ? NodeText.GraveLabel + ". " : "")}{w.Message}{(w.Detail is { } d ? $" Kerf: {d}" : "")} ({w.Code})"));
        var beside = more is { Count: > 0 } ? string.Concat(more.Select(m => $" {m}.")) : "";
        // What is neither a warning nor a refusal (the print checks not run on it): said, quietly, after.
        var remarks = string.Concat(file.Remarks.Select(r => $" {r}"));
        var hidden = file.Warnings.Any(w => w.Code == "swarf.export-hidden-left-out");
        // The choice where the maker is: a part turned for printing can go out again as drawn, from the message itself.
        (string, string, Action)? action = hidden ? ("Export again with the hidden bodies", "ExportWithHidden", again)
            : file.Turned && asDrawn is not null ? ("Export again as drawn", "ExportAsDrawn", asDrawn) : null;
        // A grave warning on what was exported (a check that met a bug in Kerf, on it or on what it was made from) is said as
        // seriously as an error.
        ShowMessage(message + noted + said + beside + remarks, error: file.Warnings.Any(w => w.Grave), warning: file.Warnings.Count > 0, waits: file.Warnings.Count > 0 ? true : null,
                    action: action, now: true);
    }

    /// <summary>An export's size as a maker reads it: "2 bodies, 24,812 triangles, 1.2 MB, to 0.01 mm". With a point and
    /// commas between thousands, as Swarf writes every number, whatever the machine's language.</summary>
    public static string Size(ShapeFile file, ShapeFormat format, Core.Values.ExportSettings settings, Core.Values.NumberUnit unit)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var bytes = file.Data.Length;
        var size = bytes >= 1_000_000 ? string.Create(culture, $"{bytes / 1e6:0.0} MB")
            : bytes >= 1_000 ? string.Create(culture, $"{bytes / 1e3:0} KB")
            : $"{bytes} bytes";
        if (!ShapeExport.IsMesh(format))
        {
            return ShapeExport.IsExact(format) && file.Bodies > 1 ? $"{file.Bodies} bodies, {size}" : size;
        }

        var triangles = file.Triangles.ToString("N0", culture);
        var bodies = file.Bodies == 1 ? "" : $"{file.Bodies} bodies, ";
        return $"{bodies}{triangles} triangles, {size}, to {InWords.In(BodyMeshes.Tolerance(settings), unit)}";
    }

    public async Task ExportAsync()
    {
        using var cancel = new CancellationTokenSource();
        const string waiting = "Exporting as C#, once the model is worked out…";
        try
        {
            // Of the model once its results are in, as every export is: what colours the shapes of an assembly in an assembly have only they tell (C36).
            if (!Store.Idle.IsCompleted)
            {
                ShowMessage(waiting, error: false, action: ("Cancel", "ExportCancel", cancel.Cancel), now: true);
                try
                {
                    await Store.Idle.WaitAsync(cancel.Token);
                }
                finally
                {
                    WithdrawMessage(waiting);
                }
            }

            var s = Store.State;
            var stem = Path.GetFileNameWithoutExtension(s.FileName ?? "Model");
            var className = CSharpExport.Identifier(stem, "Model", pascal: true);
            // The model as Swarf shows it: a suppressed step left out, and said, in the code and here (D2, "Suppress").
            var code = Suppressing.CSharp(s, className, Store.Registry);
            if (await Files.ExportAsync(Encoding.UTF8.GetBytes(code), $"{className}.cs", "C# code", "cs") is { } name)
            {
                var off = Suppressing.Said(s.Graph);
                var files = Core.Operations.BuiltIn.FilesNamed(s.Graph);
                var also = string.Join(" ", new[] { off, files, Suppressing.Uncoloured(s) }.OfType<string>());
                ShowMessage(also.Length == 0 ? $"Exported as {name}." : $"Exported as {name}. {also}", error: false, warning: also.Length > 0, now: true);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            ShowMessage("The export was cancelled; nothing was written.", error: false, now: true);
        }
        catch (Exception e)
        {
            ShowMessage($"The graph couldn't be exported as C#: {(e is ExportException x ? x.In(LengthUnit) : e.Message)}", now: true);
        }
    }
}
