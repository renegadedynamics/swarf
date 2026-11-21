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
        // Every way to another document comes here first. While a choice in the view finishes, it waits, its bar saying
        // so; while the rule for its picks is being found, they are kept by number first, as an edit, so the document
        // counts as changed and the question below is asked of them (D7: nothing about a choice arrives later).
        if (Choose.Finishing(Store.State))
        {
            Store.Dispatch(Choose.Nudge);
            return Task.FromResult(false);
        }

        if (Choose.Pending(Store.State))
        {
            Store.DispatchChoosing(Choose.KeepAsPicked);
        }

        if (!Store.State.Dirty)
        {
            return Task.FromResult(true);
        }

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
        }, unprompted: false); // New, Open, a file opened from the system: the maker's choice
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
        void Changed(object? sender, FileSystemEventArgs e) => Dispatcher.UIThread.Post(() => Ui.Observe(CheckDiskAsync()));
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
                // From outside the choice in the view, if there is one: picks whose rule is being found are kept first.
                Store.DispatchFromOutside(s => Commands.Reloaded(s, graph));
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
        }, unprompted: true); // the file changed outside Swarf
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
                var graph = ReadGraph(file.Data);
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
                var graph = ReadGraph(file.Data);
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
            if (await Files.SaveAsync(data, s.FileName ?? "Untitled.swarf", ask) is { } name)
            {
                // The graph saved is the one written, even if it was edited while the dialog was open. A selector filled
                // meanwhile is no edit: the document is as saved, and the next save writes what it now remembers.
                Store.Dispatch(now => now.Edits == s.Edits ? Commands.Saved(now, name) : now with { FileName = name });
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

    /// <summary>Writes the graph's result (its last node's, as the C# export's) as STL, 3MF or STEP, once the evaluation
    /// has finished. Kerf's warnings show in the banner with the file's name; a result that can't be written says why.</summary>
    public async Task ExportShapeAsync(ShapeFormat format)
    {
        try
        {
            await Store.Idle;
            var s = Store.State;
            // The selected node's shape when it has one the format takes (release-0.1.0.md, B7), else the graph's result;
            // the message says which node was written either way. A list or a group writes what the view shows for it
            // (C8, 0.2.0): its shapes together, or a group's last.
            var chosen = s.SelectedNode is { } selected && s.Results.GetValueOrDefault(selected.Id) switch
            {
                PartValue => true,
                SketchValue => format == ShapeFormat.Step,
                ListValue or GroupValue => State.Shown.WholeOf(s, selected.Id) is not null,
                _ => false,
            }
                ? selected.Id
                : (NodeId?)null;

            var target = chosen ?? (s.Graph.Nodes.Count > 0 ? s.Graph.Nodes[^1].Id : (NodeId?)null);
            var whole = target is { } t ? State.Shown.WholeOf(s, t) : null;
            var file = await Task.Run(() =>
                whole is not null ? ShapeExport.Write(whole.Shape, whole.Node, $"What {Tree.Label(s.Graph, target!.Value)} shows", format, s.Graph.Settings.Export)
                : chosen is { } node ? ShapeExport.Write(s.Graph, s.Results, format, node)
                : ShapeExport.Write(s.Graph, s.Results, format));
            var stem = Path.GetFileNameWithoutExtension(s.FileName ?? "Model");
            var extension = ShapeExport.Extension(format);
            if (await Files.ExportAsync(file.Data, $"{stem}.{extension}", ShapeExport.TypeName(format), extension) is { } name)
            {
                var label = Tree.Label(s.Graph, file.Node);
                var message = $"Exported {label}'s result as {name}.";
                // Kerf's warnings in Swarf's words, Kerf's own after them (D17).
                ShowMessage(file.Warnings.Count == 0 ? message : $"{message} {string.Join(" ", file.Warnings.Select(w => w.Detail is { } d ? $"{w.Message} Kerf: {d}" : w.Message))}",
                            error: false, warning: file.Warnings.Count > 0);
            }
        }
        catch (ShapeExportException e)
        {
            ShowMessage(e.Detail is { } detail ? $"{e.Message} Kerf: {detail}" : e.Message);
        }
        catch (Exception e)
        {
            ShowMessage($"The graph's result couldn't be exported: {e.Message}");
        }
    }

    public async Task ExportAsync()
    {
        try
        {
            var s = Store.State;
            var stem = Path.GetFileNameWithoutExtension(s.FileName ?? "Model");
            var className = CSharpExport.Identifier(stem, "Model", pascal: true);
            var code = CSharpExport.Export(s.Graph, className, Store.Registry);
            if (await Files.ExportAsync(Encoding.UTF8.GetBytes(code), $"{className}.cs", "C# code", "cs") is { } name)
            {
                ShowMessage($"Exported as {name}.", error: false);
            }
        }
        catch (Exception e)
        {
            ShowMessage($"The graph couldn't be exported as C#: {e.Message}");
        }
    }
}
