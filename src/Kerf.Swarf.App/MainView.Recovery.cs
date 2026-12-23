using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    // ----- Autosave and recovery (Autosave), and closing with unsaved changes

    private Autosave? _autosave;
    private IRecoveryStore? _recoveryStore;
    private readonly StackPanel _offers = new() { Spacing = Tokens.SpaceM };

    /// <summary>
    /// Keeps a recovery copy of the open graph while it has unsaved changes, in the head's store, and offers back any
    /// copy an earlier run left (it crashed, or the power went): each in a panel of its own at the top of the sidebar,
    /// to restore or discard, that nothing else replaces. Nothing is restored or discarded without the maker's word.
    /// </summary>
    public void UseRecovery(IRecoveryStore store) => UseRecovery(store, null, null);

    /// <param name="timer">For tests: the wait after a change, on a clock the test moves, in place of a
    /// <see cref="DispatcherAutosaveTimer"/> of <see cref="Autosave.Delay"/>.</param>
    /// <param name="write">For tests: the graph as its file would be, in place of <see cref="GraphFile.Write(Graph, Core.Operations.Registry?)"/>.</param>
    internal void UseRecovery(IRecoveryStore store, IAutosaveTimer? timer, Func<Graph, string>? write = null)
    {
        _recoveryStore = store;
        _autosave = new Autosave(store, Store, () => Files.CurrentPath, () => _onDisk, write ?? (g => GraphFile.Write(g, Store.Registry)),
            (message, warning) => ShowMessage(message, error: false, warning: warning, waits: warning), timer ?? new DispatcherAutosaveTimer(Autosave.Delay));

        Ui.Observe(OfferLeftAsync(store));
    }

    // The store's own scan: on the desktop it's done before this returns; in the browser it waits for the tab's locks.
    private async Task OfferLeftAsync(IRecoveryStore store)
    {
        RecoveryScan scan;
        try
        {
            scan = await store.TakeLeftAsync();
        }
        catch (Exception e)
        {
            ShowMessage($"Swarf couldn't look for work kept from an earlier run {store.Where} ({e.Message}). Anything there is " +
                        "still there; Swarf looks again next time it starts.", error: false, warning: true);
            return;
        }

        foreach (var entry in scan.Left)
        {
            Offer(entry);
        }

        // Said, not hidden: copies another Swarf is keeping, and what the store can't promise here. One message, as the
        // banner shows one thing at a time.
        var said = new List<string>();
        if (scan.InUse > 0)
        {
            said.Add(scan.InUse == 1
                ? "1 kept copy is in use by another Swarf, so it isn't offered here; it's offered if that one closes without saving it."
                : $"{scan.InUse} kept copies are in use by another Swarf, so they aren't offered here; they're offered if that one closes without saving them.");
        }

        if (store.Caveat is { } caveat)
        {
            said.Add(caveat);
        }

        if (said.Count > 0)
        {
            ShowMessage(string.Join(" ", said), error: false, warning: store.Caveat is not null);
        }
    }

    /// <summary>The recovery copy's key for the open graph (tests).</summary>
    internal string? RecoveryKey => _autosave?.Key;

    /// <summary>Writes the recovery copy now if one is waiting: before the window asks about closing, so a shut-down
    /// that doesn't wait for the answer leaves the copy current (and for tests).</summary>
    public void FlushRecovery() => _autosave?.Flush();

    /// <summary>Whether a recovery copy is kept with every unsaved change in it (for saying so after a fault).</summary>
    internal bool RecoveryCurrent => _autosave?.Current == true;

    private void Offer(RecoveryEntry entry)
    {
        RecoveryCopy? copy = null;
        Graph? graph = null;
        var problem = entry.Problem;
        if (problem is null)
        {
            try
            {
                copy = RecoveryCopy.FromJson(entry.Content!);
                graph = GraphFile.Read(copy.Graph);
            }
            catch (Exception e) when (e is FormatException or GraphFileException)
            {
                problem = e.Message;
            }
        }

        var panel = new StackPanel { Spacing = Tokens.SpaceS, Name = $"Recovery.{entry.Key}" };
        void Text(string text, string colour, string? name = null)
        {
            var block = Ui.Text(text, colour: colour);
            block.TextWrapping = TextWrapping.Wrap;
            if (name is not null)
            {
                block.Name = name;
            }

            panel.Children.Add(block);
        }

        void Done()
        {
            _offers.Children.Remove(panel);
            _recovery.IsVisible = _offers.Children.Count > 0;
        }

        var discard = Ui.Button("Discard it", () =>
        {
            try
            {
                var where = _recoveryStore!.Discard(entry.Key);
                Done();
                ShowMessage($"Discarded. {where}", error: false);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ShowMessage($"The kept copy couldn't be discarded ({e.Message}); it's still {_recoveryStore!.Where}.");
            }
        });
        discard.Name = "RecoveryDiscard";
        var later = Ui.Button("Decide next time", Done);
        later.Name = "RecoveryLater";
        ToolTip.SetTip(later, "Keeps the copy and hides this; Swarf offers it again when it next starts.");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS };

        if (copy is null || graph is null)
        {
            Text($"Swarf found work kept from an earlier run {_recoveryStore!.Where}, but this Swarf can't read it, so it can't be " +
                 $"restored here. Why: {problem}. A newer Swarf may read it; it's kept until you discard it.", Tokens.Warning, "RecoveryText");
            if (_recoveryStore.Locate(entry.Key) is { } file)
            {
                var show = Ui.Button("Show the file", () => Ui.Observe(ShowFileAsync(file)));
                show.Name = "RecoveryShow";
                buttons.Children.Add(show);
            }

            buttons.Children.Add(discard);
            buttons.Children.Add(later);
        }
        else
        {
            var name = copy.FileName ?? "An untitled graph";
            var when = copy.Changed is { } at ? $", last changed {When(at)}" : "";
            Text($"{name} wasn't saved when Swarf last closed{when}. Swarf kept a copy of your changes. Restore it?", Tokens.Text, "RecoveryText");
            if (Original(copy) is { } note)
            {
                Text(note, Tokens.Warning, "RecoveryNote");
            }

            var restore = Ui.Button("Restore it", () => Ui.Observe(RestoreAsync(entry.Key, copy, graph, Done)), accent: true);
            restore.Name = "RecoveryRestore";
            buttons.Children.Add(restore);
            buttons.Children.Add(discard);
            buttons.Children.Add(later);
        }

        panel.Children.Add(buttons);
        _offers.Children.Add(panel);
        _recovery.Child ??= new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS,
                    Children = { Icons.Create(Icons.CircleAlert, 16, Tokens.Warning), Ui.Text("Recovered work", weight: FontWeight.SemiBold) },
                },
                _offers,
            },
        };
        _recovery.IsVisible = true;
    }

    private static string When(DateTimeOffset at) =>
        at.ToLocalTime().ToString("d MMMM yyyy 'at' HH:mm", CultureInfo.InvariantCulture);

    /// <summary>What the maker should know about the file the copy came from: gone, or changed on disk since, when
    /// restoring and saving would lose those changes.</summary>
    private static string? Original(RecoveryCopy copy)
    {
        if (copy.Path is not { } path)
        {
            return null;
        }

        var name = Path.GetFileName(path);
        if (!File.Exists(path))
        {
            return $"{name} is no longer at {path}, so restoring opens the copy as a new graph: save it to keep it.";
        }

        try
        {
            var now = RecoveryCopy.Fingerprint(File.ReadAllBytes(path));
            return copy.OriginalSha256 is { } was && was != now
                ? $"{name} has changed on disk since (at {When(File.GetLastWriteTime(path))}). Restoring and then saving would " +
                  "replace those changes; use Save as… to keep both."
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"{name} can't be read to check whether it has changed since ({e.Message}).";
        }
    }

    /// <summary>Opens the folder a kept copy is in, in the system's file manager.</summary>
    private async Task ShowFileAsync(string file)
    {
        var folder = Path.GetDirectoryName(file)!;
        try
        {
            if (TopLevel.GetTopLevel(this)?.Launcher is not { } launcher || !await launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder)))
            {
                ShowMessage($"The folder couldn't be opened; the copy is {file}", error: false, warning: true);
            }
        }
        catch (Exception e)
        {
            ShowMessage($"The folder couldn't be opened ({e.Message}); the copy is {file}", error: false, warning: true);
        }
    }

    private async Task RestoreAsync(string key, RecoveryCopy copy, Graph graph, Action done)
    {
        try
        {
            if (!await ConfirmDiscardAsync("restore the kept copy"))
            {
                return;
            }

            // From here the document's file is the copy's own, or none: never the document open before.
            Files.Forget();
            Watch(null);
            Graph? saved = null;
            if (copy.Path is { } path && File.Exists(path))
            {
                var name = Path.GetFileName(path);
                string? problem = null;
                try
                {
                    if (await Files.OpenPathAsync(path) is { } file)
                    {
                        saved = ReadGraph(file.Data);
                        Watch(file.Data);
                    }
                    else
                    {
                        problem = $"{name} couldn't be opened";
                    }
                }
                catch (GraphFileException e)
                {
                    problem = $"{name} on disk can't be read now ({e.Message})";
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    problem = $"{name} couldn't be opened ({e.Message})";
                }

                if (problem is not null)
                {
                    // Not tied to the file, so a save can't write over what's there unasked.
                    Files.Forget();
                    Watch(null);
                    saved = null;
                    ShowMessage($"{problem}, so the copy is restored as a new graph, not tied to it: use Save as… to keep it.",
                        error: false, warning: true);
                }
            }

            _autosave?.Adopt(key, Files.CurrentPath);
            // Unsaved, as it was: against the file as it is on disk, or against nothing, so Save asks where.
            Store.Dispatch(s => Commands.Opened(graph, copy.FileName ?? "Untitled", Folding.Remembered(Preferences?.Get(Folding.Key), graph), s.Library)
                with { FileName = copy.FileName, Saved = saved ?? Core.Graphs.Graph.Empty });
            done();
            Model.FitWhenShown();
        }
        catch (Exception e)
        {
            ShowMessage($"The kept copy couldn't be restored ({e.Message}). It's still kept {_recoveryStore?.Where}.");
        }
    }

    /// <summary>
    /// Before the window closes: true to close. With unsaved changes, asks whether to save them, discard them or not
    /// close; discarding removes the recovery copy, and saving closes only once the graph is saved. With none, there's
    /// nothing to ask, and no copy to keep.
    /// </summary>
    public async Task<bool> ConfirmCloseAsync()
    {
        if (!Store.State.Dirty)
        {
            _autosave?.Discard();
            return true;
        }

        var answer = new TaskCompletionSource<string>();
        BannerMessage? asked = null;
        void Answer(string said)
        {
            Dealt(asked);
            answer.TrySetResult(said);
        }

        var question = $"{Store.State.FileName ?? "This graph"} has unsaved changes. Save them before closing?";
        var text = Ui.Text(question);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var save = Ui.Button("Save", () => Answer("save"), accent: true);
        save.Name = "CloseSave";
        var discard = Ui.Button("Don't save", () => Answer("discard"));
        discard.Name = "CloseDiscard";
        var cancel = Ui.Button("Cancel", () => Answer("cancel"));
        cancel.Name = "CloseCancel";
        asked = Ask(question, new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { save, discard, cancel } } },
        }, unprompted: false, () => Answer("cancel"), Replaced(Store.State.Document),
            // Saved while it waited: the window closes, as a saved document's does, nothing unsaved being let go.
            settled: s => !s.Dirty, proceed: () => Answer("discard")); // the maker is closing the window

        switch (await answer.Task)
        {
            case "save":
                await SaveAsync(false);
                // Saved, or not (cancelled, or it failed and said why): only a saved graph closes.
                return !Store.State.Dirty;
            case "discard":
                _autosave?.Discard();
                return true;
            default:
                return false;
        }
    }
}
