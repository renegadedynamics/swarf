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

    /// <summary>Asks a question in the banner, with a button for yes and one for no.</summary>
    public Task<bool> AskAsync(string question, string yes)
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
            Children = { text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { ok, Ui.Button("Cancel", () => Answer(false)) } } },
        };
        _banner.IsVisible = true;
        return answer.Task;
    }

    // ----- Moving nodes, and asking first

    /// <summary>The questions a maker can choose not to be asked again (C: what a maker mightn't expect is asked first).</summary>
    private const string AskRelink = "ask.relink";

    /// <summary>Asked before deleting a node that something uses, or that decides what its block's owner gives (D2 of
    /// docs/format-4.md).</summary>
    private const string AskDelete = "ask.delete";

    private static readonly string[] Questions = [AskRelink, AskDelete];

    // ----- What an edit changed: said, not asked (D2, rule 4)

    private Told? _shownTold;
    // Whether the delete about to be told was asked about first: what the question said isn't said again.
    private bool _askedDelete;

    /// <summary>
    /// Says what the last edit changed besides the node it was about (D2 of docs/format-4.md): "2 inputs now use
    /// fillet1: boss's plane, part's target", each with a button to put it back; "Nothing uses cylinder1"; what a
    /// block's owner now gives. It stays until the next edit, as the rows' marks do, or until dismissed.
    /// </summary>
    private void ShowTold(AppState s)
    {
        if (ReferenceEquals(s.Told, _shownTold))
        {
            return;
        }

        _shownTold = s.Told;
        var asked = _askedDelete;
        _askedDelete = false;
        if (s.Told is not { } told || Telling.Text(s.Graph, Store.Registry, told, asked) is not { } said)
        {
            _told.IsVisible = false;
            return;
        }

        var text = Ui.Text(said);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "ToldText";
        var panel = new StackPanel { Spacing = Tokens.SpaceS, Children = { text } };
        // Each input an added step took over can be put back from here (rule 4): one button a name in the message.
        if (told.Node is not null && !told.Copy && told.Changes.Count > 0)
        {
            var buttons = new WrapPanel { Name = "ToldPutBack" };
            foreach (var (label, changes) in Telling.Labels(s.Graph, Store.Registry, told.Changes))
            {
                var node = changes[0].Node;
                string[] parameters = [.. changes.Select(c => c.Parameter)];
                var back = Ui.Button($"Put back {label}", () => Store.Dispatch(st => Commands.PutBack(st, Store.Registry, node, parameters)));
                back.Name = $"PutBack.{label}";
                back.Margin = new Thickness(0, 0, Tokens.SpaceS, Tokens.SpaceXs);
                ToolTip.SetTip(back, $"{label} goes back to using what it used before; the rest stay as they are now.");
                buttons.Children.Add(back);
            }

            panel.Children.Add(buttons);
        }

        _told.Child = new DockPanel
        {
            Children =
            {
                Ui.IconButton(Icons.X, "Dismiss", () => _told.IsVisible = false, "ToldDismiss").Also(b => DockPanel.SetDock(b, Dock.Right)),
                panel,
            },
        };
        _told.IsVisible = true;
    }

    /// <summary>
    /// Deletes the selected node (D2 of docs/format-4.md). A node nothing uses goes at once. One that something uses,
    /// or that decides what its block's owner gives, is asked about first, naming its users and what becomes of them
    /// ("fillet1 will round plate instead"), with "Don't ask again"; unasked, the same is said afterwards.
    /// </summary>
    public async Task DeleteAsync()
    {
        if (Store.State.Selected is not { } id || Deleting.Plan(Store.State.Graph, Store.Registry, id) is not { } plan)
        {
            return;
        }

        var asked = plan.Asks && Preferences?.Get(AskDelete) != "no";
        if (asked && !await AskOnceAsync(AskDelete, Deleting.Question(Store.State.Graph, Store.Registry, plan), "Delete"))
        {
            return;
        }

        // Worked out again on the state when it's applied: the graph may have changed while asking.
        _askedDelete = asked;
        Store.Dispatch(s => Commands.DeleteNode(s, id, Store.Registry));
        _askedDelete = false;
    }

    /// <summary>Moves the selected node one place, as the mode allows: a refusal says why; re-linking asks first.</summary>
    public Task MoveAsync(int by, MoveMode mode) =>
        Store.State.Selected is { } id ? ApplyMoveAsync(s => Moves.Step(s, id, by, mode)) : Task.CompletedTask;

    /// <summary>Moves the selected node into or out of a block (<see cref="Moves.In"/>, <see cref="Moves.Out"/>).</summary>
    public Task MoveAcrossAsync(Func<AppState, NodeId, MoveMode, MoveOutcome> move, MoveMode mode) =>
        Store.State.Selected is { } id ? ApplyMoveAsync(s => move(s, id, mode)) : Task.CompletedTask;

    private async Task ApplyMoveAsync(Func<AppState, MoveOutcome> move)
    {
        var outcome = move(Store.State);
        if (outcome.Refused is { } refused)
        {
            ShowMessage(refused, error: false, warning: true);
            return;
        }

        if (outcome.Relinked.Count > 0)
        {
            var graph = Store.State.Graph;
            var names = string.Join(", ", outcome.Relinked.Select(n => graph.Find(n)?.Node.Name ?? Tree.Label(graph, n)));
            var question = $"Re-link? Moving it changes what {(outcome.Relinked.Count == 1 ? "this node uses" : "these nodes use")}: {names}. " +
                           "A node that works on the node before it works on whichever is before it now, and one that used a node now inside an if or a loop uses its output; results may change. Undo puts it back.";
            if (!await AskOnceAsync(AskRelink, question, "Move and re-link"))
            {
                return;
            }
        }

        // Worked out again on the state when it's applied: the graph may have changed while asking.
        Store.Dispatch(s => move(s).State);
        if (outcome.Note is { } note)
        {
            // What came with it is news; a carry that stopped short is a warning.
            ShowMessage(note, error: false, warning: outcome.Carried.Count == 0);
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
