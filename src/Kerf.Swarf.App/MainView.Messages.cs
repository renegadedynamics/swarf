using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    /// <summary>Shows a message in the banner (a failed open or save: loud, and it stays until dismissed).</summary>
    /// <summary>A message with an action to take or leave (an update to install): the action's button, and Later.</summary>
    public void ShowOffer(string message, string action, Action run, string name)
    {
        var text = Ui.Text(message);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var go = Ui.Button(action, () =>
        {
            _banner.IsVisible = false;
            run();
        }, accent: true);
        go.Name = $"Offer.{name}";
        var later = Ui.Button("Later", () => _banner.IsVisible = false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Margin = new Thickness(0, Tokens.SpaceS, 0, 0), Children = { go, later } };
        _banner.Child = new StackPanel { Children = { text, buttons } };
        _banner.IsVisible = true;
    }

    public void ShowMessage(string message, bool error = true, bool warning = false)
    {
        // Loud, in proportion: an error in red, a warning (it worked, but look) in the warning colour.
        var text = Ui.Text(message, colour: error ? Tokens.Error : warning ? Tokens.Warning : Tokens.Text);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        _banner.Child = new DockPanel
        {
            Children =
            {
                Ui.IconButton(Icons.X, "Dismiss", () => _banner.IsVisible = false).Also(b => DockPanel.SetDock(b, Dock.Right)),
                text,
            },
        };
        _banner.IsVisible = true;
    }

    /// <summary>Takes a message out of the banner if it's still the one shown there (it was true when said, and no longer
    /// is); anything shown since is left.</summary>
    public void WithdrawMessage(string message)
    {
        if (_banner.IsVisible && _banner.Child is DockPanel panel && panel.Children.OfType<TextBlock>().FirstOrDefault(t => t.Name == "BannerText")?.Text == message)
        {
            _banner.IsVisible = false;
        }
    }

    /// <summary>Asks a question in the banner, with a button for yes and one for no.</summary>
    public Task<bool> AskAsync(string question, string yes, string no = "Cancel")
    {
        var answer = new TaskCompletionSource<bool>();
        void Answer(bool said)
        {
            _banner.IsVisible = false;
            answer.TrySetResult(said);
        }

        var text = Ui.Text(question);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var ok = Ui.Button(yes, () => Answer(true), accent: true);
        ok.Name = "BannerYes";
        _banner.Child = new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { ok, Ui.Button(no, () => Answer(false)).Also(b => b.Name = "BannerNo") } } },
        };
        _banner.IsVisible = true;
        return answer.Task;
    }

    // ----- Moving nodes, and asking first

    /// <summary>The questions a maker can choose not to be asked again (C: what a maker mightn't expect is asked first):
    /// before a splice that changes what nodes use (F4 of docs/format-4.md).</summary>
    private const string AskSplice = "ask.splice";

    /// <summary>Asked before a plain move that changes what a block's owner gives: a branch's last node, a list's items, a
    /// group's shape (F4).</summary>
    private const string AskMove = "ask.move";

    /// <summary>Asked before deleting a node that something uses, or that decides what its block's owner gives (D2 of
    /// docs/format-4.md).</summary>
    private const string AskDelete = "ask.delete";

    private static readonly string[] Questions = [AskSplice, AskMove, AskDelete];

    // ----- What an edit changed: said, not asked (D2, rule 4)

    private Told? _shownTold;
    private Graph? _toldOf;
    private bool _toldDismissed;
    // Whether the edit about to be told (a delete, a splice, a move) was asked about first: what the question said isn't
    // said again.
    private bool _askedDelete;

    /// <summary>
    /// Says what the last edit that changed something else changed (D2 of docs/format-4.md): "2 inputs now use fillet1:
    /// boss's plane, part's target", each with a button to put it back; "Nothing uses cylinder1"; what a block's owner
    /// now gives. It stays until it is dismissed, or another edit that says something replaces it (undo and redo bring
    /// back the account of the graph they go to): a selection, a change of view or an edit that says nothing leaves it.
    /// A change that has since been changed again can't be put back, and its button says so.
    /// </summary>
    private void ShowTold(AppState s)
    {
        if (ReferenceEquals(s.Told, _shownTold) && (_toldDismissed || ReferenceEquals(s.Graph, _toldOf)))
        {
            return;
        }

        var fresh = !ReferenceEquals(s.Told, _shownTold);
        _shownTold = s.Told;
        _toldOf = s.Graph;
        var asked = _askedDelete;
        if (fresh)
        {
            _toldDismissed = false;
            _askedAbout = asked;
        }

        _askedDelete = false;
        if (s.Told is not { } told || Telling.Text(s.Graph, Store.Registry, told, _askedAbout) is not { } said)
        {
            _told.IsVisible = false;
            return;
        }

        var text = Ui.Text(said);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "ToldText";
        var panel = new StackPanel { Spacing = Tokens.SpaceS, Children = { text } };
        // Each input an added step took over (or a swap sent back) can be put back from here (rule 4): one button a name
        // in the message, while that input is still as the message left it.
        var changes = told.Changes.Concat(told.Restored).ToList();
        if (told.Node is not null && !told.Copy && changes.Count > 0)
        {
            var buttons = new WrapPanel { Name = "ToldPutBack" };
            foreach (var (label, group) in Telling.Labels(s.Graph, Store.Registry, changes))
            {
                var node = group[0].Node;
                string[] parameters = [.. group.Select(c => c.Parameter)];
                var applies = group.All(c => Commands.Applies(s.Graph, c));
                var back = Ui.Button(applies ? $"Put back {label}" : $"{label}: changed since", () => Store.Dispatch(st => Commands.PutBack(st, Store.Registry, node, parameters)));
                back.Name = $"PutBack.{label}";
                back.IsEnabled = applies;
                back.Margin = new Thickness(0, 0, Tokens.SpaceS, Tokens.SpaceXs);
                ToolTip.SetTip(back, applies
                    ? $"{label} goes back to using what it used before; the rest stay as they are now."
                    : $"{label} has been changed since, so putting it back no longer applies: undo, or set it by hand.");
                buttons.Children.Add(back);
            }

            panel.Children.Add(buttons);
        }

        _told.Child = new DockPanel
        {
            Children =
            {
                Ui.IconButton(Icons.X, "Dismiss", () =>
                {
                    _toldDismissed = true;
                    _told.IsVisible = false;
                }, "ToldDismiss").Also(b => DockPanel.SetDock(b, Dock.Right)),
                panel,
            },
        };
        _told.IsVisible = !_toldDismissed;
    }

    // Whether the account on screen followed a question the maker agreed to, so only what is news is said.
    private bool _askedAbout;

    /// <summary>
    /// Deletes the selected node (D2 of docs/format-4.md). A node nothing uses goes at once. One that something uses,
    /// or that decides what its block's owner gives, is asked about first, naming its users and what becomes of them
    /// ("fillet1 will round plate instead"), with "Don't ask again"; unasked, the same is said afterwards.
    /// </summary>
    public Task DeleteAsync() =>
        Store.State.Selected is { } id ? AskThenApplyAsync(s => Deleting.Plan(s.Graph, Store.Registry, id), s => Commands.DeleteNode(s, id, Store.Registry)) : Task.CompletedTask;

    /// <summary>
    /// Asks first where a removal changes what others use (a delete, a switch's case, a function's input), then makes
    /// it. The answer is to the question asked: when it comes, what the removal would do is worked out again on the
    /// state as it is then (an assistant may have edited meanwhile), and if that is not what was asked, it is asked
    /// again. Unasked ("Don't ask again", or nothing to ask), what it changed is said afterwards.
    /// </summary>
    /// <param name="plan">What the removal would do, from a state; null if it can't be made there.</param>
    /// <param name="apply">The removal.</param>
    public async Task AskThenApplyAsync(Func<AppState, Deletion?> plan, Func<AppState, AppState> apply)
    {
        string? agreed = null;
        while (plan(Store.State) is { } now)
        {
            var asked = now.Asks && Preferences?.Get(AskDelete) != "no";
            var question = asked ? Deleting.Question(Store.State.Graph, Store.Registry, now) : null;
            if (asked && question != agreed)
            {
                if (!await AskOnceAsync(AskDelete, question!, now.Verb))
                {
                    return;
                }

                agreed = question;
                continue; // worked out again on the state the answer came to
            }

            _askedDelete = asked;
            Store.Dispatch(apply);
            _askedDelete = false;
            return;
        }
    }

    /// <summary>Moves the selected node one place, as the mode says: a refusal says why; a splice that changes inputs, or
    /// a move that changes what a block's owner gives, asks first.</summary>
    public Task MoveAsync(int by, MoveMode mode) =>
        Store.State.Selected is { } id ? ApplyMoveAsync(s => Moves.Step(s, id, by, mode)) : Task.CompletedTask;

    /// <summary>Moves the selected node into or out of a block (<see cref="Moves.In"/>, <see cref="Moves.Out"/>).</summary>
    public Task MoveAcrossAsync(Func<AppState, NodeId, MoveMode, MoveOutcome> move, MoveMode mode) =>
        Store.State.Selected is { } id ? ApplyMoveAsync(s => move(s, id, mode)) : Task.CompletedTask;

    /// <summary>
    /// Makes a move, asking first where it says to (F4 of docs/format-4.md): "Splice fillet1? fillet1 will round plate;
    /// cut1 will cut from fillet1." The answer is to the question asked: when it comes, the move is worked out again on
    /// the state as it is then, and asked again if it would now do something else. Unasked ("Don't ask again"), what it
    /// changed is said afterwards.
    /// </summary>
    private async Task ApplyMoveAsync(Func<AppState, MoveOutcome> move)
    {
        string? agreed = null;
        while (true)
        {
            var at = Store.State;
            var outcome = move(at);
            if (outcome.Refused is { } refused)
            {
                ShowMessage(refused, error: false, warning: true);
                return;
            }

            var key = outcome.Spliced ? AskSplice : AskMove;
            var asked = outcome.Question is not null && Preferences?.Get(key) != "no";
            if (asked && outcome.Question != agreed)
            {
                if (!await AskOnceAsync(key, outcome.Question!, outcome.Spliced ? "Splice" : "Move"))
                {
                    return;
                }

                agreed = outcome.Question;
                continue; // worked out again on the state the answer came to
            }

            _askedDelete = asked;
            Store.Dispatch(s => ReferenceEquals(s, at) ? outcome.State : move(s).State);
            _askedDelete = false;
            if (outcome.Note is { } note)
            {
                // What came with it is news; a carry that stopped short is a warning.
                ShowMessage(note, error: false, warning: outcome.Carried.Count == 0);
            }

            return;
        }
    }

    // ----- Cut, copy and paste (F4 of docs/format-4.md)

    // What was copied or cut: kept by the view, not the document, so it can be pasted into a graph opened since.
    private State.Clip? _clip;

    private PaletteItem[] ClipboardCommands() =>
    [
        new("Copy the node", "Edit", Icons.Layers2, () => { if (Store.State.Selected is { } id) Copy(id); }, "Ctrl+C",
            Description: "Keeps a copy of the node, with its blocks, to paste here or into another graph."),
        new("Cut the node", "Edit", Icons.Scissors, () => { if (Store.State.Selected is { } id) _ = CutAsync(id); }, "Ctrl+X",
            Description: "Copies the node, then deletes it, as Delete does: asked first if others use it."),
        new("Paste", "Edit", Icons.Layers, Paste, "Ctrl+V",
            Description: "A copy of what was copied, after the selected node, which nothing uses yet. What it used that can't be seen there is taken away, and said."),
    ];

    /// <summary>Copies a node, with its blocks, to paste (Ctrl+C).</summary>
    /// <summary>The node copied or cut, if any: the view's, not the document's.</summary>
    internal State.Clip? CopiedNode => _clip;

    public void Copy(NodeId id)
    {
        if (State.Clip.Of(Store.State.Graph, id) is { } clip)
        {
            _clip = clip;
            ShowMessage($"Copied {Telling.Name(clip.From, id)}.", error: false);
        }
    }

    /// <summary>Copies a node, then deletes it as Delete does, asking first where others use it (Ctrl+X).</summary>
    public Task CutAsync(NodeId id)
    {
        if (State.Clip.Of(Store.State.Graph, id) is not { } clip)
        {
            return Task.CompletedTask;
        }

        _clip = clip;
        return AskThenApplyAsync(s => Deleting.Plan(s.Graph, Store.Registry, id), s => Commands.DeleteNode(s, id, Store.Registry));
    }

    /// <summary>Pastes what was copied or cut after the selected node (Ctrl+V), or says why it can't.</summary>
    public void Paste()
    {
        if (_clip is not { } clip)
        {
            ShowMessage("Nothing has been copied to paste: select a node and copy it first.", error: false, warning: true);
            return;
        }

        string? refused = null;
        Store.Dispatch(s =>
        {
            var (state, why) = Commands.Paste(s, Store.Registry, clip);
            refused = why;
            return state;
        });
        if (refused is not null)
        {
            ShowMessage(refused, error: false, warning: true);
        }
    }

    /// <summary>Asks first, unless the maker said not to ask this again: the banner, with "Don't ask again", kept in the
    /// preferences until <see cref="AskAgain"/>.</summary>
    public async Task<bool> AskOnceAsync(string key, string question, string yes)
    {
        if (Preferences?.Get(key) == "no")
        {
            return true;
        }

        var answer = new TaskCompletionSource<bool>();
        var again = new CheckBox { Content = Ui.Text("Don't ask again", Tokens.TextSmall), Name = "BannerDontAsk" };
        void Answer(bool said)
        {
            _banner.IsVisible = false;
            if (said && again.IsChecked == true)
            {
                Preferences?.Set(key, "no");
            }

            answer.TrySetResult(said);
        }

        var text = Ui.Text(question);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var ok = Ui.Button(yes, () => Answer(true), accent: true);
        ok.Name = "BannerYes";
        var cancel = Ui.Button("Cancel", () => Answer(false));
        cancel.Name = "BannerNo";
        _banner.Child = new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { ok, cancel, again } } },
        };
        _banner.IsVisible = true;
        return await answer.Task;
    }

    /// <summary>Every question the maker chose not to be asked again is asked again.</summary>
    public void AskAgain()
    {
        foreach (var key in Questions)
        {
            Preferences?.Set(key, "");
        }

        ShowMessage("Swarf will ask again before anything you'd chosen not to be asked about.", error: false);
    }

    /// <summary>Shows whether assistants are connected to this graph (C21), with a button to disconnect them.</summary>
    public void ShowAssistants(int connected, Action disconnect)
    {
        _assistants.IsVisible = connected > 0;
        if (connected == 0)
        {
            return;
        }

        var text = Ui.Text(connected == 1
            ? "An assistant is connected: its edits show here as it makes them, each one undoable, marked until you accept them."
            : $"{connected} assistants are connected: their edits show here as they make them, each one undoable, marked until you accept them.",
            Tokens.TextSmall);
        text.TextWrapping = TextWrapping.Wrap;
        text.VerticalAlignment = VerticalAlignment.Center;
        text.Name = "AssistantsText";
        var off = Ui.Button("Disconnect", disconnect);
        off.Name = "Disconnect";
        DockPanel.SetDock(off, Dock.Right);
        var mark = Icons.Create(Icons.Sparkles, 14, Tokens.Accent);
        mark.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
        DockPanel.SetDock(mark, Dock.Left);
        _assistants.Child = new DockPanel { Children = { off, mark, text } };
    }
}
