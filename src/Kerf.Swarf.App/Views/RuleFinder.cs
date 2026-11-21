using Avalonia.Threading;
using Kerf.Modeling;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// Finds the rule a choice's picks make (<see cref="Choose"/>), off the UI thread, since the search applies rules to
/// the solid: for the picks of the choice under way, and for every choice left while its rule was still being found
/// (<see cref="AppState.Settling"/>), whose rule is kept with it when it arrives and written in the order the choices
/// were left (<see cref="Choose.Arrived"/>). One search for a set of picks, however it ended, and never a second: a
/// search that fails, however it fails, is said in the bar (or in the message after an edit), and the picks are kept by
/// number; an answer the store won't take is dropped and said, never searched for again.
/// <para>
/// Faults outside the search itself are the safety net's (C23): the search runs under <see cref="Ui.Observe"/>, its
/// answer is written through <see cref="AppStore.Dispatch"/>, and what is posted to the UI thread is said by the net if
/// it throws. Only the search's own failure is caught here, since it has a home of its own: the bar, beside the picks.
/// </para>
/// </summary>
public sealed class RuleFinder
{
    private readonly AppStore _store;

    // The picks a search is under way for (by the set itself: a choice's picks are a new set whenever they change).
    private readonly HashSet<IReadOnlySet<ElementRef>> _running = new(ReferenceEqualityComparer.Instance);

    // Picks whose answer the store wouldn't take: searched once, so never again, which bounds what a store that refuses
    // can cost (it would otherwise be asked again on every change, for ever).
    private readonly HashSet<IReadOnlySet<ElementRef>> _refused = new(ReferenceEqualityComparer.Instance);

    private TaskCompletionSource _idle = Completed();

    public RuleFinder(AppStore store)
    {
        _store = store;
        Write = (s, picks, found) => Choose.Arrived(s, picks, found, _store.Registry);
        store.Changed += (_, after) => Look(after);
    }

    /// <summary>
    /// The search itself: every rule that selects exactly these picks on the shape, simplest first (the new rules
    /// first, by number last). Off the UI thread. A test sets its own, to hold each search until it lets it go, and so
    /// decide when, and in what order, rules arrive.
    /// </summary>
    internal Func<ModelShape, Selects, int[], Task<IReadOnlyList<SelectorSteps>>> Suggest { get; set; } =
        (part, selects, picks) => Task.Run(() => SelectorSearch.Suggest(part, selects, picks));

    /// <summary>The command that writes what was found (<see cref="Choose.Arrived"/>). A test sets one that throws, as a
    /// store that won't take the answer.</summary>
    internal Func<AppState, IReadOnlySet<ElementRef>, Found, AppState> Write { get; set; }

    /// <summary>How many searches are under way (held, for a test's gate, or running).</summary>
    internal int Running => _running.Count;

    /// <summary>Done when no search is under way.</summary>
    public Task Idle => _idle.Task;

    private static TaskCompletionSource Completed()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        done.SetResult();
        return done;
    }

    private bool Wanted(IReadOnlySet<ElementRef> picks) => !_running.Contains(picks) && !_refused.Contains(picks);

    private void Look(AppState s)
    {
        if (s.Choosing is { } c && Choose.Pending(s) && Wanted(s.Picked) && Choose.Part(s, c) is { } part)
        {
            Begin(part, c.Selects, s.Picked);
        }

        foreach (var left in s.Settling)
        {
            if (left.Answer is not null || !Wanted(left.Picks))
            {
                continue; // answered, and waiting for an earlier choice; or the search under way when it was left answers it
            }

            if (left.Choice.On is { } on)
            {
                Begin(on, left.Choice.Selects, left.Picks);
            }
            else
            {
                // Left before the shape it was picked on was ever known: there is nothing to find the rule on. Said, and
                // kept by number.
                Started(left.Picks);
                var picks = left.Picks;
                Post(() => Deliver(picks, new Found([Numbered(picks)], null, "the shape the picks were made on was never worked out")));
            }
        }
    }

    private static SelectorSteps Numbered(IReadOnlySet<ElementRef> picks) => SelectorSteps.Numbered(picks.Select(p => p.Index).Order());

    private void Started(IReadOnlySet<ElementRef> picks)
    {
        _running.Add(picks);
        if (_idle.Task.IsCompleted)
        {
            _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    private void Begin(ModelShape part, Selects selects, IReadOnlySet<ElementRef> picks)
    {
        Started(picks);
        Ui.Observe(Run(part, selects, picks));
    }

    // The search, and its answer posted to the UI thread: a rule, or what went wrong.
    private async Task Run(ModelShape part, Selects selects, IReadOnlySet<ElementRef> picks)
    {
        var numbers = picks.Select(p => p.Index).Order().ToArray();
        Found found;
        try
        {
            var rules = await Suggest(part, selects, numbers).ConfigureAwait(false);
            // Where no rule selects exactly the picks, their numbers: the last resort, which always warns (C14).
            IReadOnlyList<SelectorSteps> offered = rules.Count > 0 ? rules : [SelectorSteps.Numbered(numbers)];
            var expect = await Task.Run(() => Selectors.Picked(part, selects, offered[0])).ConfigureAwait(false);
            found = new Found(offered, expect, null);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The search failing, however it fails, is a fault in Swarf with a place to be said: beside the picks, which
            // are kept by number so the maker can still finish or cancel. Caught here, not by the net, for that.
            found = new Found([SelectorSteps.Numbered(numbers)], null, $"{e.GetType().Name}: {e.Message}");
        }

        Post(() => Deliver(picks, found));
    }

    private static void Post(Action action) => Dispatcher.UIThread.Post(action);

    private void Deliver(IReadOnlySet<ElementRef> picks, Found found)
    {
        _running.Remove(picks);
        try
        {
            _store.Dispatch(s => Write(s, picks, found));
            var now = _store.State;
            if (now.Settling.Any(u => ReferenceEquals(u.Picks, picks) && u.Answer is null) ||
                (Choose.Pending(now) && ReferenceEquals(now.Picked, picks)))
            {
                // The store didn't take it: it refused the change, or met a fault in Swarf writing it, and said so. It is
                // never searched again; a choice left with it is dropped, saying so, and the choice under way keeps its
                // picks by number, saying why, so neither waits for ever.
                _refused.Add(picks);
                _store.Dispatch(s => Choose.Failed(Choose.Drop(s, picks, _store.Registry), picks, "the rule found couldn't be written into the node"));
            }
        }
        finally
        {
            if (_running.Count == 0)
            {
                _idle.TrySetResult();
            }
        }
    }
}
