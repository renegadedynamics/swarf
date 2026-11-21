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
    // ----- The banner, and what waits for it

    /// <summary>
    /// One message for the banner: what it shows, and whether it waits its turn. A message that reports a failure or asks
    /// a question waits: nothing replaces it before the maker has dismissed or answered it, and anything said meanwhile
    /// waits behind it, the banner saying how many. An ordinary passing notice ("Copied box1.") is replaced by whatever
    /// comes next, as it always was, and a newer one takes the place of one still waiting. A question the maker's own
    /// action has just asked for (<paramref name="Now"/>: "Save the changes before closing?") doesn't wait: to the maker,
    /// a click that waits behind an error did nothing. It's shown at once, and what it displaces waits at the front, to
    /// come back when the question is answered.
    /// </summary>
    private sealed record BannerMessage(string Text, Control Content, bool Waits, bool Question = false, bool Now = false)
    {
        /// <summary>What Esc does to it: a question answered Cancel, its safe answer; an offer answered Later; a message
        /// dismissed. Null where Esc can't deal with it.</summary>
        public Action? Escape { get; init; }

        /// <summary>Whether it's a question about the document the maker has just asked for (a delete, a move, discarding
        /// changes): while it's shown, nothing else changes the document (<see cref="AQuestionWaits"/>).</summary>
        public bool Holds { get; init; }

        /// <summary>Its line saying the question must be answered first, shown when an edit was held back behind it.</summary>
        public TextBlock? First { get; init; }
    }

    /// <summary>
    /// Whether a question about the document is waiting for its answer, shown in the banner: then no command changes the
    /// document behind it (AppStore.HoldsTheDocument), and nothing that would ask a question of its own (a delete, a move) is begun.
    /// What was held back isn't done, and the question says to answer it first: nothing is lost or done twice, and the
    /// maker never ends with a node deleted while the banner still asks about another (the review of the keys fix).
    /// </summary>
    internal bool AQuestionWaits => _banner.IsVisible && _bannerShown is { Holds: true };

    /// <summary>Something that would have changed the document was held back behind the question: the question says so.</summary>
    private void HeldBack()
    {
        if (_bannerShown?.First is { } first)
        {
            first.IsVisible = true;
        }
    }

    /// <summary>
    /// Esc for the banner, before any other owner of Esc: a question about the document is answered Cancel, wherever the
    /// focus is; with the focus in the banner, a question or an offer is answered Cancel (or Later) and a message is
    /// dismissed. A second Esc goes on to the next owner. False where Esc isn't the banner's.
    /// </summary>
    private bool BannerEscape()
    {
        if (!_banner.IsVisible || _bannerShown is not { Escape: { } escape } shown || !(shown.Holds || _banner.IsKeyboardFocusWithin))
        {
            return false;
        }

        escape();
        return true;
    }

    // The line a question shows when something was held back behind it.
    private static TextBlock FirstLine()
    {
        var first = Ui.Text("Answer this question first: nothing else was changed while it waits.", Tokens.TextSmall, Tokens.Warning);
        first.TextWrapping = TextWrapping.Wrap;
        first.TextTrimming = TextTrimming.None;
        first.IsVisible = false;
        first.Name = "BannerFirst";
        return first;
    }

    private BannerMessage? _bannerShown;
    private readonly List<BannerMessage> _bannerWaiting = [];

    /// <summary>What waits behind the message shown, for tests: each one's words, in the order they'll be shown.</summary>
    internal IReadOnlyList<string> Waiting => [.. _bannerWaiting.Select(m => m.Text)];

    /// <summary>Puts a message in the banner, or behind the one there if that one waits (see <see cref="BannerMessage"/>).
    /// The same words already shown or waiting aren't said twice: what the banner keeps for them is returned, so an
    /// answer or a dismissal can say which message it dealt with.</summary>
    private BannerMessage Say(BannerMessage message)
    {
        var showing = _banner.IsVisible ? _bannerShown : null;
        if (showing is not { Waits: true })
        {
            Put(message);
            return message;
        }

        // Asked for by the maker just now: shown at once. The one it displaces isn't dealt with, so it goes back to
        // waiting, ahead of the rest, and is the next shown. A second such question (closing the window while a delete
        // question is showing) displaces the first in the same way: the newest click is answered, then the older one.
        if (message.Now)
        {
            _bannerWaiting.Insert(0, showing);
            Put(message);
            return message;
        }

        // A message said again while it's still there is the same message (a question is asked afresh: its answer is
        // awaited).
        if (!message.Question && (showing.Text == message.Text || _bannerWaiting.Any(m => m.Text == message.Text && !m.Question)))
        {
            return showing.Text == message.Text ? showing : _bannerWaiting.First(m => m.Text == message.Text && !m.Question);
        }

        if (!message.Waits)
        {
            _bannerWaiting.RemoveAll(m => !m.Waits); // a passing notice: only the latest is still news
        }

        _bannerWaiting.Add(message);
        Put(showing); // to count the one added
        return message;
    }

    /// <summary>Shows a message, with a line saying how many wait behind it.</summary>
    private void Put(BannerMessage message)
    {
        Clear();
        _bannerShown = message;
        if (_bannerWaiting.Count == 0)
        {
            _banner.Child = message.Content;
        }
        else
        {
            var more = Ui.Text(_bannerWaiting.Count == 1
                ? "1 more message is waiting: it shows when this one is dismissed or answered."
                : $"{_bannerWaiting.Count} more messages are waiting: the next shows when this one is dismissed or answered.", Tokens.TextSmall, Tokens.Muted);
            more.Name = "BannerWaiting";
            more.Margin = new Thickness(0, Tokens.SpaceXs, 0, 0);
            _banner.Child = new StackPanel { Name = "BannerWithWaiting", Children = { message.Content, more } };
        }

        _banner.IsVisible = true;
    }

    /// <summary>Lets go of the banner's content: a control has one parent, and a message may be shown again in a new
    /// wrapping (with a different count waiting).</summary>
    private void Clear()
    {
        var old = _banner.Child;
        _banner.Child = null;
        if (old is StackPanel { Name: "BannerWithWaiting" } wrapping)
        {
            wrapping.Children.Clear();
        }
    }

    /// <summary>The maker has dealt with a message (dismissed or answered it): if it's the one shown, the next waiting
    /// message is shown, or the banner closes; if it was still waiting, it's taken out.</summary>
    private void Dealt(BannerMessage? message = null)
    {
        if (message is not null && !ReferenceEquals(message, _bannerShown))
        {
            _bannerWaiting.Remove(message);
            return;
        }

        Clear();
        _bannerShown = null;
        if (_bannerWaiting.Count > 0)
        {
            var next = _bannerWaiting[0];
            _bannerWaiting.RemoveAt(0);
            Put(next);
            return;
        }

        _banner.IsVisible = false;
    }

    /// <summary>A message with an action to take or leave (an update to install): the action's button, and Later. It
    /// waits its turn, as a question Swarf asks by itself does: the update is offered unasked.</summary>
    /// <param name="later">Run when the maker chooses Later.</param>
    public void ShowOffer(string message, string action, Action run, string name, Action? later = null)
    {
        var text = Ui.Text(message);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        BannerMessage? said = null;
        var go = Ui.Button(action, () =>
        {
            Dealt(said);
            run();
        }, accent: true);
        go.Name = $"Offer.{name}";
        var notNow = Ui.Button("Later", () =>
        {
            Dealt(said);
            later?.Invoke();
        });
        notNow.Name = $"Offer.{name}.Later";
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Margin = new Thickness(0, Tokens.SpaceS, 0, 0), Children = { go, notNow } };
        said = Say(new BannerMessage(message, new StackPanel { Children = { text, buttons } }, Waits: true, Question: true)
        {
            Escape = () =>
            {
                Dealt(said);
                later?.Invoke();
            },
        });
    }

    /// <summary>Shows a message in the banner. An error waits its turn, as does a warning said with
    /// <paramref name="waits"/> (one that reports a failure, or that something was taken away); other notices pass.</summary>
    /// <param name="dismissed">Run when the maker dismisses it.</param>
    /// <param name="action">A button under it that deals with it as it acts ("Put back On: p on l"), named for tests.</param>
    public void ShowMessage(string message, bool error = true, bool warning = false, bool? waits = null, Action? dismissed = null,
        (string Label, string Name, Action Run)? action = null)
    {
        // Loud, in proportion: an error in red, a warning (it worked, but look) in the warning colour.
        var text = Ui.Text(message, colour: error ? Tokens.Error : warning ? Tokens.Warning : Tokens.Text);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        BannerMessage? said = null;
        Control body = text;
        if (action is var (label, name, run))
        {
            var act = Ui.Button(label, () =>
            {
                Dealt(said);
                run();
            });
            act.Name = name;
            act.HorizontalAlignment = HorizontalAlignment.Left;
            body = new StackPanel { Spacing = Tokens.SpaceS, Children = { text, act } };
        }

        var content = new DockPanel
        {
            Children =
            {
                Ui.IconButton(Icons.X, "Dismiss", () =>
                {
                    Dealt(said);
                    dismissed?.Invoke();
                }, "BannerDismiss").Also(b => DockPanel.SetDock(b, Dock.Right)),
                body,
            },
        };
        said = Say(new BannerMessage(message, content, waits ?? error)
        {
            Escape = () =>
            {
                Dealt(said);
                dismissed?.Invoke();
            },
        });
    }

    /// <summary>
    /// A constraint sketch mode took away because one the maker chose holds what it held (C20): said in the banner, in the
    /// warning colour, waiting until it's dismissed, as what was taken from the maker's sketch mustn't go unseen when the
    /// bar's words go at the next click; with a button to put it back. What putting it back did is said in its place.
    /// </summary>
    private void ShowTaken(AppState before, AppState after)
    {
        if (after.Sketching?.Said is not { Taken.Count: > 0 } said || ReferenceEquals(said.Taken, before.Sketching?.Said?.Taken))
        {
            return;
        }

        foreach (var taken in said.Taken)
        {
            ShowMessage(SketchCommands.TakenText(taken), error: false, warning: true, waits: true, action: ($"Put back {taken.Held}", "SketchPutBack", () =>
            {
                string? told = null;
                var (problem, warns) = (false, false);
                Store.Dispatch(s =>
                {
                    (var back, told, problem, warns) = SketchCommands.PutBack(s, taken);
                    return back;
                });
                if (told is not null)
                {
                    ShowMessage(told, error: problem, warning: warns);
                }
            }));
        }
    }

    /// <summary>
    /// What an editing tool (Trim, say) took away because it no longer meant anything (C20): said in the banner, in the
    /// warning colour, waiting until it's dismissed, each by what it held, so nothing goes unseen when the bar's words go
    /// at the next click; with a button that undoes the edit while it's still the last change made, and says why not
    /// once it isn't.
    /// </summary>
    private void ShowLost(AppState before, AppState after)
    {
        if (after.Sketching?.Said?.Lost is not { } lost || ReferenceEquals(lost, before.Sketching?.Said?.Lost))
        {
            return;
        }

        ShowMessage(lost.Text, error: false, warning: true, waits: true, action: ($"Undo the {lost.Tool.ToLowerInvariant()}", "SketchUndoEdit", () =>
        {
            if (ReferenceEquals(Store.State.Graph, lost.After))
            {
                Store.Dispatch(Commands.Undo);
            }
            else
            {
                ShowMessage($"The {lost.Tool.ToLowerInvariant()} isn't the last change any more, so it wasn't undone here: undo (Ctrl+Z) back to it.", error: false, warning: true);
            }
        }));
    }

    /// <summary>A question or an offer. One Swarf asks by itself (<paramref name="unprompted"/>: at start, or because
    /// something changed outside it) waits its turn; one the maker's action has just asked for is shown at once (see
    /// <see cref="BannerMessage"/>). What the banner keeps for it, so its answer can say it's dealt with. One the maker
    /// asked for holds the document while it waits (<see cref="AQuestionWaits"/>); <paramref name="escape"/> is its safe answer,
    /// which Esc gives.</summary>
    private BannerMessage Ask(string text, Control content, bool unprompted, Action escape)
    {
        var first = FirstLine();
        return Say(new BannerMessage(text, new StackPanel { Spacing = Tokens.SpaceS, Children = { content, first } }, Waits: true, Question: true, Now: !unprompted)
        {
            Escape = escape, Holds = !unprompted, First = first,
        });
    }

    /// <summary>Takes a message out of the banner if it's still there, shown or waiting (it was true when said, and no
    /// longer is); anything else is left.</summary>
    public void WithdrawMessage(string message)
    {
        _bannerWaiting.RemoveAll(m => m.Text == message);
        if (_banner.IsVisible && _bannerShown?.Text == message)
        {
            Dealt();
        }
        else if (_banner.IsVisible && _bannerShown is { } shown)
        {
            Put(shown); // the count of those waiting
        }
    }

    /// <summary>Asks a question in the banner, with a button for yes and one for no.</summary>
    /// <param name="unprompted">True when Swarf asks by itself, not because of something the maker has just done: the
    /// question then waits its turn behind a failure already shown. Otherwise it's shown at once, as the answer to the
    /// maker's click.</param>
    public Task<bool> AskAsync(string question, string yes, string no = "Cancel", bool unprompted = false)
    {
        var answer = new TaskCompletionSource<bool>();
        BannerMessage? asked = null;
        void Answer(bool said)
        {
            Dealt(asked);
            answer.TrySetResult(said);
        }

        var text = Ui.Text(question);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var ok = Ui.Button(yes, () => Answer(true), accent: true);
        ok.Name = "BannerYes";
        var first = FirstLine();
        asked = Say(new BannerMessage(question, new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { text, first, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { ok, Ui.Button(no, () => Answer(false)).Also(b => b.Name = "BannerNo") } } },
        }, Waits: true, Question: true, Now: !unprompted)
        {
            Escape = () => Answer(false), Holds = !unprompted, First = first,
        });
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

        // The message shown with only a choice's kept-by-number sentence taken away (a later pick found the rule, or an
        // edit after it that says nothing of its own, Told.Inherited) is no news: a dismissal stands, and an older
        // message never comes back as if it were the new edit's.
        var fresh = !ReferenceEquals(s.Told, _shownTold) &&
                    !(s.Told is { Kept: null } now && _shownTold is { Kept: not null } shown && Equals(now, shown with { Kept = null }));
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

        // A pasted size whose row here differs: the pasted holes can keep the figures they were copied with, as typed sizes.
        if (told.Rows.Any(r => r.Holes.Count > 0))
        {
            var keep = new WrapPanel { Name = "ToldKeepCopied" };
            foreach (var differs in told.Rows.Where(r => r.Holes.Count > 0))
            {
                var button = Ui.Button($"Keep the copied {differs.Key} for the pasted holes", () => Store.Dispatch(st => Rows.KeepCopied(st, Store.Registry, differs)));
                button.Name = $"KeepCopied.{differs.Key}";
                button.Margin = new Thickness(0, 0, Tokens.SpaceS, Tokens.SpaceXs);
                ToolTip.SetTip(button, $"The pasted holes of {differs.Key} are given the copied figures as typed (Custom) sizes. This document's {differs.Key}, and its other holes, are unchanged.");
                keep.Children.Add(button);
            }

            panel.Children.Add(keep);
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
        if (AQuestionWaits)
        {
            HeldBack(); // a question already waits: this one isn't asked over it, nor the removal made behind it
            return;
        }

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
            Store.Unheld(() => Store.Dispatch(apply)); // the answer's own edit, whatever is shown by then
            _askedDelete = false;
            return;
        }
    }

    /// <summary>Moves the selected node one place, as the mode says: a refusal says why; a splice that changes inputs, or
    /// a move that changes what a block's owner gives, asks first.</summary>
    public Task MoveAsync(int by, MoveMode mode) =>
        Store.State.Selected is { } id ? ApplyMoveAsync(s => Moves.Step(s, id, by, mode)) : Task.CompletedTask;

    /// <summary>Moves the selected node into or out of a block (<see cref="Moves.In"/>, <see cref="Moves.Out"/>).</summary>
    public Task MoveAcrossAsync(Func<AppState, NodeId, MoveMode, IReadOnlyList<NodeId>?, MoveOutcome> move, MoveMode mode) =>
        Store.State.Selected is { } id ? ApplyMoveAsync(s => move(s, id, mode, null)) : Task.CompletedTask;

    /// <summary>
    /// Makes a move, asking first where it says to (F4 of docs/format-4.md): "Splice fillet1? fillet1 will round plate;
    /// cut1 will cut from fillet1." The answer is to the question asked: when it comes, the move is worked out again on
    /// the state as it is then, and asked again if it would now do something else. Unasked ("Don't ask again"), what it
    /// changed is said afterwards.
    /// </summary>
    private async Task ApplyMoveAsync(Func<AppState, MoveOutcome> move)
    {
        if (AQuestionWaits)
        {
            HeldBack();
            return;
        }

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
            Store.Unheld(() => Store.Dispatch(s => ReferenceEquals(s, at) ? outcome.State : move(s).State));
            _askedDelete = false;
            if (outcome.Note is { } note)
            {
                // What came with it is news; a carry that stopped short is a warning.
                ShowMessage(Ui.Keys(note), error: false, warning: outcome.Stopped);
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
        new("Cut the node", "Edit", Icons.Scissors, () => { if (Store.State.Selected is { } id) Ui.Observe(CutAsync(id)); }, "Ctrl+X",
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
        BannerMessage? asked = null;
        void Answer(bool said)
        {
            Dealt(asked);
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
        var first = FirstLine();
        // A delete, move or splice the maker has just chosen: shown at once, and holding the document until it's answered.
        asked = Say(new BannerMessage(question, new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { text, first, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { ok, cancel, again } } },
        }, Waits: true, Question: true, Now: true)
        {
            Escape = () => Answer(false), Holds = true, First = first,
        });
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
