using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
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
    public void UseRecovery(IRecoveryStore store, TimeSpan? delay = null) => UseRecovery(store, delay, null);

    /// <param name="write">For tests: the graph as its file would be, in place of <see cref="GraphFile.Write(Graph, Core.Operations.Registry?)"/>.</param>
    internal void UseRecovery(IRecoveryStore store, TimeSpan? delay, Func<Graph, string>? write)
    {
        _recoveryStore = store;
        _autosave = new Autosave(store, Store, () => Files.CurrentPath, () => _onDisk, write ?? (g => GraphFile.Write(g, Store.Registry)),
            (message, warning) => ShowMessage(message, error: false, warning: warning), delay ?? Autosave.Delay);

        IReadOnlyList<RecoveryEntry> left;
        try
        {
            left = store.TakeLeft();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowMessage($"Swarf couldn't look for work kept from an earlier run {store.Where} ({e.Message}). Anything there is " +
                        "still there; Swarf looks again next time it starts.", error: false, warning: true);
            return;
        }

        foreach (var entry in left)
        {
            Offer(entry);
        }
    }

    /// <summary>The recovery copy's key for the open graph (tests).</summary>
    internal string? RecoveryKey => _autosave?.Key;

    /// <summary>Writes the recovery copy now if one is waiting (tests).</summary>
    internal void FlushRecovery() => _autosave?.Flush();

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
                _recoveryStore!.Remove(entry.Key);
                Done();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ShowMessage($"The kept copy couldn't be discarded ({e.Message}); it's {_recoveryStore!.Where}.");
            }
        });
        discard.Name = "RecoveryDiscard";
        var later = Ui.Button("Decide next time", Done);
        later.Name = "RecoveryLater";
        ToolTip.SetTip(later, "Keeps the copy and hides this; Swarf offers it again when it next starts.");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS };

        if (copy is null || graph is null)
        {
            Text($"Swarf found work kept from an earlier run {_recoveryStore!.Where}, but it can't be read, so it can't be restored: {problem}.", Tokens.Warning, "RecoveryText");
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

            var restore = Ui.Button("Restore it", () => _ = RestoreAsync(entry.Key, copy, graph, Done), accent: true);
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
            var now = RecoveryCopy.Fingerprint(File.ReadAllText(path));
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

    private async Task RestoreAsync(string key, RecoveryCopy copy, Graph graph, Action done)
    {
        if (!await ConfirmDiscardAsync("restore the kept copy"))
        {
            return;
        }

        // The graph here goes (its changes were just discarded), and the restored one is kept under its own key.
        Graph? saved = null;
        if (copy.Path is { } path && File.Exists(path))
        {
            try
            {
                if (await Files.OpenPathAsync(path) is { } file)
                {
                    var text = Encoding.UTF8.GetString(file.Data);
                    Watch(text);
                    try
                    {
                        saved = GraphFile.Read(text);
                    }
                    catch (GraphFileException)
                    {
                        // The file on disk can't be read now: the restored graph counts as unsaved against nothing.
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ShowMessage($"{Path.GetFileName(path)} couldn't be opened ({e.Message}), so the copy is restored as a new graph: save it to keep it.",
                    error: false, warning: true);
                Files.Forget();
                Watch(null);
            }
        }
        else
        {
            Files.Forget();
            Watch(null);
        }

        _autosave?.Adopt(key, Files.CurrentPath);
        // Unsaved, as it was: against the file as it is on disk, or against nothing, so Save asks where.
        Store.Dispatch(_ => Commands.Opened(graph, copy.FileName ?? "Untitled", Folding.Remembered(Preferences?.Get(Folding.Key), graph))
            with { FileName = copy.FileName, Saved = saved ?? Core.Graphs.Graph.Empty });
        done();
        Model.FitWhenShown();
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
        void Answer(string said)
        {
            _banner.IsVisible = false;
            answer.TrySetResult(said);
        }

        var text = Ui.Text($"{Store.State.FileName ?? "This graph"} has unsaved changes. Save them before closing?");
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var save = Ui.Button("Save", () => Answer("save"), accent: true);
        save.Name = "CloseSave";
        var discard = Ui.Button("Don't save", () => Answer("discard"));
        discard.Name = "CloseDiscard";
        var cancel = Ui.Button("Cancel", () => Answer("cancel"));
        cancel.Name = "CloseCancel";
        _banner.Child = new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { save, discard, cancel } } },
        };
        _banner.IsVisible = true;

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
