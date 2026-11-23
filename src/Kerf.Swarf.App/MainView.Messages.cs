using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
    /// come back when the question is answered. So is the outcome of an action just taken that the maker must see while it
    /// is news (<paramref name="Now"/> on a message: an export's Cancel while it runs, what it wrote and its warnings): shown
    /// at once, what it displaces kept at the front; but never over a question, which keeps its place (the question the
    /// maker is answering is never hidden, and Esc answers it as before), the outcome then waiting first behind it. One
    /// banner at a time, so the keys are only ever the shown message's.
    /// </summary>
    private sealed record BannerMessage(string Text, Control Content, bool Waits, bool Question = false, bool Now = false)
    {
        /// <summary>What Esc does to it: a question answered Cancel, its safe answer; an offer answered Later; a message
        /// dismissed. Null where Esc can't deal with it.</summary>
        public Action? Escape { get; init; }

        /// <summary>Whether it's a question about the document the maker has just asked for (a delete, a move, discarding
        /// changes, closing): Esc answers it Cancel wherever the focus is, and a flow asking a question of its own
        /// withdraws it first (<see cref="WithdrawQuestions"/>).</summary>
        public bool AboutTheDocument { get; init; }

        /// <summary>Works the question out again on the state it's given (<see cref="KeepQuestionsTrue"/>): it stays,
        /// is shown anew with new words, or is withdrawn, saying why. Null for one about nothing in the graph.</summary>
        public Action<AppState>? Again { get; init; }

        /// <summary>Withdraws the question, answering it Cancel, and says so with the reason given.</summary>
        public Action<string>? Withdraw { get; init; }

        /// <summary>Whether it says a question was withdrawn (<see cref="SayWithdrawn"/>): shown when it happens, let go when
        /// the next thing is said or asked.</summary>
        public bool Withdrawal { get; init; }

        /// <summary>The words of a message it takes the place of (an export's progress, body by body): shown where that one
        /// is, what waits behind it kept as it was; or, where that one waits, it goes.</summary>
        public string? Replacing { get; init; }
    }

    /// <summary>
    /// Keeps every question about the document true (the review of the keys fix): whenever the graph or the document
    /// changes while one waits, by the maker from anywhere, an assistant, a reload or an undo, it is worked out again at
    /// once, here where the question lives, not in the store, which refuses nothing because a question waits. Still the
    /// same: it stays. Different: it is shown anew with the new words. No longer applying (its node gone, nothing to ask,
    /// the document replaced): it is withdrawn, and the banner says so in one line.
    /// </summary>
    private void KeepQuestionsTrue(AppState state)
    {
        foreach (var message in new[] { _bannerShown }.Concat(_bannerWaiting).OfType<BannerMessage>().Where(m => m.Again is not null).ToList())
        {
            message.Again!(state);
        }
    }

    /// <summary>
    /// A flow about to ask a question of its own (a delete, a move, discarding changes) withdraws any question
    /// about the document still waiting, said, before it touches anything (a file, the watcher, the recent files, the
    /// clipboard, the chat): so two questions about the document never wait at once, one answered for the other.
    /// </summary>
    private void WithdrawQuestions(string because)
    {
        foreach (var message in new[] { _bannerShown }.Concat(_bannerWaiting).OfType<BannerMessage>().Where(m => m.AboutTheDocument && m.Withdraw is not null).ToList())
        {
            message.Withdraw!(because);
        }
    }

    /// <summary>
    /// Says a question was withdrawn, in one line, when it happens: it reports no failure and asks nothing, so it is shown
    /// at once, in front of a message that waits (which comes back after it), and let go when the next thing is said or
    /// asked. One at a time, never queued: a newer one takes an older one's place. Where a question is shown (the withdrawn
    /// one was waiting behind it), the question keeps its place and the line isn't shown: the question the maker is
    /// answering is never hidden by news about another.
    /// </summary>
    private void SayWithdrawn(string question, string because)
    {
        var text = $"Withdrawn: \"{question}\" {because}";
        var line = Ui.Text(text, colour: Tokens.Warning);
        line.TextWrapping = TextWrapping.Wrap;
        line.Name = "BannerText";
        BannerMessage? said = null;
        var content = new DockPanel
        {
            Children =
            {
                Ui.IconButton(Icons.X, "Dismiss", () => Dealt(said), "BannerDismiss").Also(b => DockPanel.SetDock(b, Dock.Right)),
                line,
            },
        };
        said = new BannerMessage(text, content, Waits: false) { Withdrawal = true, Escape = () => Dealt(said) };
        _bannerWaiting.RemoveAll(m => m.Withdrawal);
        var showing = _banner.IsVisible ? _bannerShown : null;
        if (showing is { Question: true })
        {
            return;
        }

        if (showing is { Waits: true })
        {
            _bannerWaiting.Insert(0, showing); // back after the line
        }

        Put(said);
    }

    /// <summary>
    /// Esc for the banner, before any other owner of Esc: a question about the document is answered Cancel, wherever the
    /// focus is; with the focus in the banner, a question or an offer is answered Cancel (or Later) and a message is
    /// dismissed. A second Esc goes on to the next owner. False where Esc isn't the banner's.
    /// </summary>
    private bool BannerEscape()
    {
        if (!_banner.IsVisible || _bannerShown is not { Escape: { } escape } shown || !(shown.AboutTheDocument || _banner.IsKeyboardFocusWithin))
        {
            return false;
        }

        escape();
        return true;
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
        // A line saying a question was withdrawn is let go when the next thing is said; what waited behind it comes back
        // first, so the message said next is ordered against it as ever.
        if (_banner.IsVisible && _bannerShown is { Withdrawal: true })
        {
            if (_bannerWaiting is [{ Waits: true } front, ..])
            {
                _bannerWaiting.RemoveAt(0);
                Put(front);
            }
            else
            {
                Clear();
                _bannerShown = null;
                _banner.IsVisible = false;
            }
        }

        if (message.Replacing is { } old)
        {
            _bannerWaiting.RemoveAll(m => m.Text == old);
            if (_banner.IsVisible && _bannerShown?.Text == old)
            {
                Put(message);
                return message;
            }
        }

        var showing = _banner.IsVisible ? _bannerShown : null;
        if (showing is not { Waits: true })
        {
            Put(message);
            return message;
        }

        // Asked for by the maker just now: shown at once. The one it displaces isn't dealt with, so it goes back to
        // waiting, ahead of the rest, and is the next shown. A second such question (closing the window while a delete
        // question is showing) displaces the first in the same way: the newest click is answered, then the older one.
        // The outcome of an action just taken does the same, but never over a question (see BannerMessage).
        if (message.Now && (message.Question || !showing.Question))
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

        // Heard as it is shown, wherever the focus is: a question, or a failure that waits to be dealt with, at once; a
        // passing notice after what is being said. The banner is a group named by the message's own words.
        _banner.Pane(message.Text);
        _banner.IsVisible = true;
        if (message.Question)
        {
            // A question's buttons say what they answer: the question is their help, so coming to one says it again. The
            // focus stays where it was (a sighted maker's keys do what they did): the question is heard with its answers,
            // Tab goes to them first while it waits (Answering), and Esc answers it Cancel from anywhere, as before.
            var answers = Answers(message);
            foreach (var answer in answers)
            {
                Avalonia.Automation.AutomationProperties.SetHelpText(answer, message.Text);
            }

            var said = answers.Select(a => a.Content as string ?? Avalonia.Automation.AutomationProperties.GetName(a)).Where(w => !string.IsNullOrEmpty(w)).ToList();
            Announcer.Say(said.Count == 0 ? message.Text
                : $"{message.Text} {string.Join(", or ", said)}{(message.Escape is not null ? ": Esc answers " + said[^1] : "")}. The next Tab goes to the answers.", urgent: true);
            if (!ReferenceEquals(message, _armedFor))
            {
                // A new question arms the one Tab that goes to its answers (Answering); the same question shown again
                // (with another count waiting behind it) doesn't.
                (_armedFor, _armed) = (message, true);
            }
        }
        else
        {
            Announcer.Say(message.Text, urgent: message.Waits);
        }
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

    // A question's answers: its buttons but the dismissing ×.
    private static List<Button> Answers(BannerMessage message) =>
        [.. message.Content.GetLogicalDescendants().OfType<Button>().Where(b => b.Name != "BannerDismiss")];

    // The question whose one Tab to its answers is armed (Put), and whether it still is.
    private BannerMessage? _armedFor;
    private bool _armed;

    /// <summary>
    /// The first Tab after a question appears, from outside the banner, goes to its first answer, so a maker on the
    /// keyboard or with a screen reader reaches what to answer first (C26). Only that one: once it has, or once the focus
    /// has been in the banner for this question, Tab and Shift+Tab move in the ordinary order, the answers ordinary stops
    /// in it, so a question waiting never traps Tab. Shift+Tab is never redirected; a new question arms it again. Nothing
    /// moves the focus unasked: any other key does what it did.
    /// </summary>
    private bool Answering(KeyEventArgs e)
    {
        if (e.Key != Key.Tab || e.KeyModifiers != KeyModifiers.None || !_armed || !_banner.IsVisible || _bannerShown is not { Question: true } shown)
        {
            return false;
        }

        _armed = false;
        if (_banner.IsKeyboardFocusWithin || Answers(shown).FirstOrDefault(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled) is not { } first)
        {
            return false;
        }

        // As any Tab away does: a choice's list open where the focus was closes.
        foreach (var open in this.GetVisualDescendants().OfType<ComboBox>().Where(c => c.IsDropDownOpen))
        {
            open.IsDropDownOpen = false;
        }

        first.Focus(NavigationMethod.Tab);
        return true;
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
    /// <param name="now">The outcome of an action the maker has just taken (an export running with its Cancel, or what it
    /// wrote and warned of): shown at once, even before a message that waits, which waits on behind it (see
    /// <see cref="BannerMessage"/>).</param>
    /// <param name="replacing">The words of a message this takes the place of, as an export's progress does.</param>
    public void ShowMessage(string message, bool error = true, bool warning = false, bool? waits = null, Action? dismissed = null,
        (string Label, string Name, Action Run)? action = null, bool now = false, string? replacing = null)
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
        said = Say(new BannerMessage(message, content, waits ?? error, Now: now)
        {
            Escape = () =>
            {
                Dealt(said);
                dismissed?.Invoke();
            },
            Replacing = replacing,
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
    /// asked for about the document says, by <paramref name="gone"/>, when it no longer applies, and is then withdrawn
    /// (<see cref="KeepQuestionsTrue"/>); <paramref name="escape"/> is its safe answer, which Esc gives.</summary>
    /// <param name="settled">For a question asked only because the document has unsaved changes: whether it has none now
    /// (saved while the question waited); then <paramref name="proceed"/> answers it as a clean document would have had it,
    /// the flow going ahead, as nothing can be lost by it.</param>
    /// <param name="proceed">See <paramref name="settled"/>.</param>
    private BannerMessage Ask(string text, Control content, bool unprompted, Action escape, Func<AppState, string?>? gone = null,
        Func<AppState, bool>? settled = null, Action? proceed = null)
    {
        void Withdrawn(string why)
        {
            escape();
            SayWithdrawn(text, why);
        }

        return Say(new BannerMessage(text, content, Waits: true, Question: true, Now: !unprompted)
        {
            Escape = escape, AboutTheDocument = gone is not null,
            Again = gone is null ? null : s =>
            {
                if (gone(s) is { } why)
                {
                    Withdrawn(why);
                }
                else if (settled?.Invoke(s) == true)
                {
                    proceed?.Invoke();
                }
            },
            Withdraw = gone is null ? null : Withdrawn,
        });
    }

    // Why a question about the document, asked when the document was the one given, no longer applies: another is open.
    private static Func<AppState, string?> Replaced(object document) =>
        s => ReferenceEquals(s.Document, document) ? null : "the document it was about isn't open any more.";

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
        asked = Say(new BannerMessage(question, new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { ok, Ui.Button(no, () => Answer(false)).Also(b => b.Name = "BannerNo") } } },
        }, Waits: true, Question: true, Now: !unprompted)
        {
            Escape = () => Answer(false),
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

    /// <summary>Asked before Group these wraps the graph's last node, or Ungroup lets it out of the group that is: the
    /// graph's result is then the group, or no longer is (C15, proposed 23 November 2026).</summary>
    private const string AskGroup = "ask.group";

    private static readonly string[] Questions = [AskSplice, AskMove, AskDelete, AskGroup];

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
        _told.Pane(said);
        Announcer.Say(said); // heard as the edit is made, wherever the focus is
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
                Ui.IconButton(Icons.X, "Dismiss what the edit changed", () =>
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
    /// <remarks>With several selected, all of them (D2, "Several selected"): one plan, one question naming how many and
    /// what depends on them, one undo step. A question kept true while it waits (KeepQuestionsTrue) is withdrawn if one of
    /// them goes meanwhile.</remarks>
    public Task DeleteAsync() => DeleteAsync(Store.State.SelectedInOrder);

    private Task DeleteAsync(IReadOnlyList<NodeId> ids) =>
        ids.Count > 0 ? AskThenApplyAsync(s => Folded(s, ids, Deleting.Plan(s.Graph, Store.Registry, ids)), s => Commands.Delete(s, ids, Store.Registry)) : Task.CompletedTask;

    /// <summary>
    /// A delete of the node a fold has just selected in place of the nodes selected inside it (C15): asked first, even
    /// where nothing uses it, naming it and how many nodes it holds, as a maker who folded it may still mean only those.
    /// </summary>
    private static Deletion? Folded(AppState s, IReadOnlyList<NodeId> ids, Deletion? plan)
    {
        if (plan is null || s.Selection.Hid == 0 || ids is not [var only] || only != s.Selected || s.Graph.Find(only) is not { } place)
        {
            return plan;
        }

        var inside = Deleting.Inside(place.Node).Count - 1;
        var hid = s.Selection.Hid == 1 ? "the one you had selected" : $"the {s.Selection.Hid} you had selected";
        return plan with { Asks = true, Name = $"{plan.Name}, and the {inside} node{(inside == 1 ? "" : "s")} it holds ({hid} among them, before it was folded)" };
    }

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
        // The question kept true while it waits (KeepQuestionsTrue): its words again, or why it no longer applies.
        (string? Words, string? Why) Again(AppState s) => plan(s) switch
        {
            null => (null, "what it would remove is no longer in the graph."),
            { Asks: false } => (null, "nothing uses it now, so it needs no question: do it again if you still want it."),
            var p => (Deleting.Question(s.Graph, Store.Registry, p), null),
        };

        // Once a question has been asked, the removal is made only on a yes to words that were showing: where its words went
        // stale (stale), and the graph since needs no question, or nothing to remove, it is withdrawn and said, never made.
        string? agreed = null;
        string? stale = null;
        while (plan(Store.State) is { } now)
        {
            var asked = now.Asks && Preferences?.Get(AskDelete) != "no";
            var question = asked ? Deleting.Question(Store.State.Graph, Store.Registry, now) : null;
            if (asked && question != agreed)
            {
                switch (await AskOnceAsync(AskDelete, question!, now.Verb, Again))
                {
                    case false:
                        return;
                    case true:
                        (agreed, stale) = (question, null);
                        break;
                    default:
                        stale = question;
                        break;
                }

                continue; // worked out again on the state the answer came to; asked anew if its words changed
            }

            if (stale is not null)
            {
                SayWithdrawn(stale, "it needs no question now: do it again if you still want it.");
                return;
            }

            _askedDelete = asked;
            Store.Dispatch(apply);
            _askedDelete = false;
            return;
        }

        if (stale is not null)
        {
            SayWithdrawn(stale, "what it would remove is no longer in the graph.");
        }
    }

    /// <summary>Moves the selected node one place, as the mode says: a refusal says why; a splice that changes inputs, or
    /// a move that changes what a block's owner gives, asks first.</summary>
    public Task MoveAsync(int by, MoveMode mode) =>
        Store.State.Selected is { } id ? ApplyMoveAsync(s => Held(s, mode) is { } held ? Moves.Step(s, id, by, mode, held) : Unheld(s, mode)) : Task.CompletedTask;

    /// <summary>Moves the selected node into or out of a block (<see cref="Moves.In"/>, <see cref="Moves.Out"/>).</summary>
    public Task MoveAcrossAsync(Func<AppState, NodeId, MoveMode, IReadOnlyList<NodeId>?, MoveOutcome> move, MoveMode mode) =>
        Store.State.Selected is { } id ? ApplyMoveAsync(s => Held(s, mode) is { } held ? move(s, id, mode, held) : Unheld(s, mode)) : Task.CompletedTask;

    /// <summary>What the keys move (D2, "Several selected"): the selected node, as it always was (null held: the move takes
    /// its run itself); with several selected side by side, all of them, each with its run (or, as they are, Ctrl+Shift).
    /// Null where they can't be moved by the keys (<see cref="Unheld"/> says why).</summary>
    private static IReadOnlyList<NodeId>? Held(AppState s, MoveMode mode)
    {
        if (!s.Selection.Several)
        {
            return [];
        }

        if (mode == MoveMode.Splice)
        {
            return null;
        }

        var held = mode == MoveMode.Run ? Moves.WithRuns(s.Graph, s.SelectedInOrder) : s.SelectedInOrder;
        return Moves.SideBySide(s.Graph, held) ? held : null;
    }

    // Why several selected aren't moved by the keys: said, never moved in part.
    private static MoveOutcome Unheld(AppState s, MoveMode mode) => new(s, mode == MoveMode.Splice
        ? $"A splice takes one node out of its chain, and {s.Selection.Count} are selected: select one to splice it."
        : $"The {s.Selection.Count} nodes selected aren't side by side{(mode == MoveMode.Run ? " with their runs" : "")}, so the keys can't move them as one: drag one of them, and they are gathered where you drop them; or select nodes side by side.", []);

    /// <summary>
    /// Makes a move, asking first where it says to (F4 of docs/format-4.md): "Splice fillet1? fillet1 will round plate;
    /// cut1 will cut from fillet1." The answer is to the question asked: when it comes, the move is worked out again on
    /// the state as it is then, and asked again if it would now do something else. Unasked ("Don't ask again"), what it
    /// changed is said afterwards.
    /// </summary>
    private async Task ApplyMoveAsync(Func<AppState, MoveOutcome> move)
    {
        (string? Words, string? Why) Again(AppState s) => move(s) switch
        {
            { Refused: { } refused } => (null, $"the move can't be made now: {char.ToLowerInvariant(refused[0])}{refused[1..]}"),
            { Question: null } => (null, "it needs no question now: do it again if you still want it."),
            var o => (o.Question, null),
        };

        string? agreed = null;
        string? stale = null; // as for a delete: asked, then gone stale, the move is made only on a yes to words showing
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
                switch (await AskOnceAsync(key, outcome.Question!, outcome.Spliced ? "Splice" : "Move", Again))
                {
                    case false:
                        return;
                    case true:
                        (agreed, stale) = (outcome.Question, null);
                        break;
                    default:
                        stale = outcome.Question;
                        break;
                }

                continue; // worked out again on the state the answer came to; asked anew if its words changed
            }

            if (stale is not null)
            {
                SayWithdrawn(stale, "it needs no question now: do it again if you still want it.");
                return;
            }

            _askedDelete = asked;
            Store.Dispatch(s => ReferenceEquals(s, at) ? outcome.State : move(s).State);
            _askedDelete = false;
            if (outcome.Note is { } note)
            {
                // What came with it is news; a carry that stopped short is a warning.
                ShowMessage(Ui.Keys(note), error: false, warning: outcome.Stopped);
            }

            return;
        }
    }

    // ----- Group these and Ungroup (C15, proposed 23 November 2026)

    /// <summary>Wraps the selected nodes in a new group in their place (Grouping.These): refused, saying why; asked first
    /// where the graph's last node is among them; what was done said after.</summary>
    public Task GroupAsync()
    {
        var ids = Store.State.SelectedInOrder;
        return ApplyGroupingAsync(s => Commands.PlanGroup(s, Store.Registry, ids), Commands.ApplyGroup, "Group");
    }

    /// <summary>Lets the selected group's nodes out into its place (Grouping.Ungroup), as <see cref="GroupAsync"/> does.</summary>
    public Task UngroupAsync() => ApplyGroupingAsync(s => Commands.PlanUngroup(s, Store.Registry), Commands.ApplyUngroup, "Ungroup");

    // Asks first where the plan says to, as a move does (ApplyMoveAsync): the answer is to the question asked, the plan
    // worked out again when it comes, and asked anew if its words changed; made only on a yes to words that were showing.
    private async Task ApplyGroupingAsync(Func<AppState, Grouped> plan, Func<AppState, Grouped, AppState> apply, string yes)
    {
        (string? Words, string? Why) Again(AppState s) => plan(s) switch
        {
            { Refused: { } refused } => (null, $"it can't be done now: {char.ToLowerInvariant(refused[0])}{refused[1..]}"),
            { Question: null } => (null, "it needs no question now: do it again if you still want it."),
            var p => (p.Question, null),
        };

        string? agreed = null;
        string? stale = null;
        while (true)
        {
            var at = Store.State;
            var outcome = plan(at);
            if (outcome.Refused is { } refused)
            {
                ShowMessage(refused, error: false, warning: true);
                return;
            }

            var asked = outcome.Question is not null && Preferences?.Get(AskGroup) != "no";
            if (asked && outcome.Question != agreed)
            {
                switch (await AskOnceAsync(AskGroup, outcome.Question!, yes, Again))
                {
                    case false:
                        return;
                    case true:
                        (agreed, stale) = (outcome.Question, null);
                        break;
                    default:
                        stale = outcome.Question;
                        break;
                }

                continue;
            }

            if (stale is not null)
            {
                SayWithdrawn(stale, "it needs no question now: do it again if you still want it.");
                return;
            }

            // Made on the state the plan was worked out on, or worked out again on the one there is now.
            Store.Dispatch(s => apply(s, ReferenceEquals(s, at) ? outcome : plan(s)));
            if (outcome.Note is { } note)
            {
                ShowMessage(asked || outcome.Unasked is null ? note : $"{note} {outcome.Unasked}", error: false);
            }

            return;
        }
    }

    // ----- Cut, copy and paste (F4 of docs/format-4.md)

    // What was copied or cut: kept by the view, not the document, so it can be pasted into a graph opened since.
    private State.Clip? _clip;

    private PaletteItem[] ClipboardCommands() =>
    [
        new("Copy the node", "Edit", Icons.Layers2, () => Copy(Store.State.SelectedInOrder), "Ctrl+C",
            Description: "Keeps a copy of the node, with its blocks, to paste here or into another graph. With several selected, all of them, to paste together.")
        {
            Unavailable = Store.State.Selected is null ? "Nothing is selected to copy: select a node first." : null,
        },
        new("Cut the node", "Edit", Icons.Scissors, () => Ui.Observe(CutAsync(Store.State.SelectedInOrder)), "Ctrl+X",
            Description: "Copies the node, then deletes it, as Delete does: asked first if others use it. With several selected, all of them.")
        {
            Unavailable = Store.State.Selected is null ? "Nothing is selected to cut: select a node first." : null,
        },
        new("Paste", "Edit", Icons.Layers, Paste, "Ctrl+V",
            Description: "A copy of what was copied, after the selected node (with several selected, the last of them), which nothing uses yet. What it used that can't be seen there is taken away, and said.")
        {
            Unavailable = _clip is null ? "Nothing has been copied to paste: select a node and copy it first." : null,
        },
    ];

    /// <summary>Copies a node, with its blocks, to paste (Ctrl+C).</summary>
    /// <summary>The node copied or cut, if any: the view's, not the document's.</summary>
    internal State.Clip? CopiedNode => _clip;

    public void Copy(NodeId id) => Copy([id]);

    /// <summary>Copies several nodes together (siblings, in their order), to paste together.</summary>
    public void Copy(IReadOnlyList<NodeId> ids)
    {
        if (State.Clip.Of(Store.State.Graph, ids) is { } clip)
        {
            _clip = clip;
            ShowMessage(ids.Count == 1 ? $"Copied {Telling.Name(clip.From, ids[0])}." : $"Copied {ids.Count} nodes: {string.Join(", ", ids.Take(5).Select(i => Telling.Name(clip.From, i)))}{(ids.Count > 5 ? ", …" : "")}.", error: false);
        }
    }

    /// <summary>Copies a node, then deletes it as Delete does, asking first where others use it (Ctrl+X).</summary>
    public Task CutAsync(NodeId id) => CutAsync([id]);

    /// <summary>Copies several nodes, then deletes them all as Delete does, in one step, asking first where others use them.</summary>
    public Task CutAsync(IReadOnlyList<NodeId> ids)
    {
        if (State.Clip.Of(Store.State.Graph, ids) is not { } clip)
        {
            return Task.CompletedTask;
        }

        _clip = clip;
        return DeleteAsync(ids);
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

    /// <summary>
    /// Asks first, unless the maker said not to ask this again: the banner, with "Don't ask again", kept in the preferences
    /// until <see cref="AskAgain"/>. True for yes, false for Cancel (or withdrawn), null where its words went stale while it
    /// waited: the caller works it out again and asks anew with the new words.
    /// </summary>
    /// <param name="again">The question worked out again on a state: its words, or why it no longer applies. While it
    /// waits, whenever the graph or the document changes (<see cref="KeepQuestionsTrue"/>), the same words leave it be;
    /// other words take it down for the caller to ask anew; none withdraw it, saying why. A click on its buttons that was
    /// already on its way when it was taken down finds the question answered and counts for nothing: the only yes that
    /// counts is one pressed on words that were showing, and the caller makes only what those words said.</param>
    public async Task<bool?> AskOnceAsync(string key, string question, string yes, Func<AppState, (string? Words, string? Why)> again)
    {
        if (Preferences?.Get(key) == "no")
        {
            return true;
        }

        // Another question about the document still waiting is withdrawn first, said, so this one isn't answered for it.
        WithdrawQuestions("another was asked in its place.");
        var answer = new TaskCompletionSource<bool?>();
        var dontAsk = new CheckBox { Content = Ui.Text("Don't ask again", Tokens.TextSmall), Name = "BannerDontAsk" };
        BannerMessage? asked = null;
        void Answer(bool? said)
        {
            if (answer.Task.IsCompleted)
            {
                return; // answered already, or taken down: a late click counts for nothing
            }

            Dealt(asked);
            if (said == true && dontAsk.IsChecked == true)
            {
                Preferences?.Set(key, "no");
            }

            answer.TrySetResult(said);
        }

        var document = Store.State.Document;
        void Withdrawn(string why)
        {
            Answer(false);
            SayWithdrawn(question, why);
        }

        var text = Ui.Text(question);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var ok = Ui.Button(yes, () => Answer(true), accent: true);
        ok.Name = "BannerYes";
        var cancel = Ui.Button("Cancel", () => Answer(false));
        cancel.Name = "BannerNo";
        // A delete, move or splice the maker has just chosen: shown at once, and kept true while it waits.
        asked = Say(new BannerMessage(question, new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { ok, cancel, dontAsk } } },
        }, Waits: true, Question: true, Now: true)
        {
            Escape = () => Answer(false), AboutTheDocument = true, Withdraw = Withdrawn,
            Again = s =>
            {
                var (words, why) = Replaced(document)(s) is { } replaced ? (null, replaced) : again(s);
                if (words is null)
                {
                    Withdrawn(why ?? "it no longer applies.");
                }
                else if (words != question)
                {
                    Answer(null); // asked anew by the caller, with the words as they are now
                }
            },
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
