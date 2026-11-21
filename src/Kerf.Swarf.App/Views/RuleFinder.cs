using Avalonia.Threading;
using Kerf.Modeling;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// Finds the rule a choice's picks make (<see cref="Choose"/>), off the UI thread, since the search applies rules to
/// the solid: for the picks of the choice under way, and for every choice left while its rule was still being found
/// (<see cref="AppState.Settling"/>), which is written into its node when it arrives, wherever the maker is by then.
/// One search for a set of picks, however it ended. Every search is watched to the end: one that fails, however it
/// fails, is said (in the bar, or in the message after an edit), and the picks are kept by number, never left waiting.
/// </summary>
public sealed class RuleFinder
{
    private readonly AppStore _store;

    // The picks a search is under way for (by the set itself: a choice's picks are a new set whenever they change).
    private readonly HashSet<IReadOnlySet<ElementRef>> _running = new(ReferenceEqualityComparer.Instance);
    private TaskCompletionSource _idle = Completed();

    public RuleFinder(AppStore store)
    {
        _store = store;
        store.Changed += (_, after) => Look(after);
    }

    /// <summary>
    /// The search itself: every rule that selects exactly these picks on the shape, simplest first (the new rules
    /// first, by number last). Off the UI thread. A test sets its own, to hold each search until it lets it go, and so
    /// decide when, and in what order, rules arrive.
    /// </summary>
    internal Func<ModelShape, Selects, int[], Task<IReadOnlyList<SelectorSteps>>> Suggest { get; set; } =
        (part, selects, picks) => Task.Run(() => SelectorSearch.Suggest(part, selects, picks));

    /// <summary>How many searches are under way (held, for a test's gate, or running).</summary>
    internal int Running => _running.Count;

    /// <summary>Done when no search is under way.</summary>
    public Task Idle => _idle.Task;

    /// <summary>Something went wrong that the bar can't say, as there is no choice to say it beside: the message to give
    /// the maker, as the app gives any unexpected failure.</summary>
    public event Action<string>? Failed;

    private static TaskCompletionSource Completed()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        done.SetResult();
        return done;
    }

    private void Look(AppState s)
    {
        if (s.Choosing is { } c && Choose.Pending(s) && !_running.Contains(s.Picked) && Choose.Part(s, c) is { } part)
        {
            Begin(part, c.Selects, s.Picked);
        }

        foreach (var left in s.Settling)
        {
            if (_running.Contains(left.Picks))
            {
                continue; // the search under way when it was left: its answer settles it
            }

            if (left.Choice.On is { } on)
            {
                Begin(on, left.Choice.Selects, left.Picks);
            }
            else
            {
                // Left before the shape it was picked on was ever known: there is nothing to find the rule on. Said.
                var unsettled = left;
                Post(() => Safely(() => _store.Dispatch(st => Choose.Settle(st, unsettled, Numbered(unsettled.Picks), null,
                    "the shape the picks were made on was never worked out"))));
            }
        }
    }

    private static SelectorSteps Numbered(IReadOnlySet<ElementRef> picks) => SelectorSteps.Numbered(picks.Select(p => p.Index).Order());

    private void Begin(ModelShape part, Selects selects, IReadOnlySet<ElementRef> picks)
    {
        _running.Add(picks);
        if (_idle.Task.IsCompleted)
        {
            _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        _ = Run(part, selects, picks);
    }

    // Never throws: whatever happens is delivered (a rule, or what went wrong), and the search let go.
    private async Task Run(ModelShape part, Selects selects, IReadOnlySet<ElementRef> picks)
    {
        IReadOnlyList<SelectorSteps>? found = null;
        Expectation? expect = null;
        string? fault = null;
        var numbers = picks.Select(p => p.Index).Order().ToArray();
        try
        {
            var rules = await Suggest(part, selects, numbers).ConfigureAwait(false);
            // Where no rule selects exactly the picks, their numbers: the last resort, which always warns (C14).
            found = rules.Count > 0 ? rules : [SelectorSteps.Numbered(numbers)];
            expect = await Task.Run(() => Selectors.Picked(part, selects, found[0])).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // Anything at all: a search that fails is a fault in Swarf, said in plain words, with what went wrong.
            fault = $"{e.GetType().Name}: {e.Message}";
        }

        Post(() => Deliver(picks, found, expect, fault));
    }

    private static void Post(Action action) => Dispatcher.UIThread.Post(action);

    // Work posted to the UI thread, which nobody awaits: whatever goes wrong in it is said, never lost.
    private void Safely(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Failed?.Invoke($"Swarf couldn't keep the rule for the picks, which is a fault in Swarf; please report it ({e.GetType().Name}: {e.Message}).");
        }
    }

    private void Deliver(IReadOnlySet<ElementRef> picks, IReadOnlyList<SelectorSteps>? found, Expectation? expect, string? fault)
    {
        _running.Remove(picks);
        try
        {
            Safely(() => _store.Dispatch(s =>
            {
                // The choice under way, if these are still its picks (Choose.Rule checks), and any left with them.
                var now = found is not null && fault is null ? Choose.Rule(s, picks, found[0], expect, found) : Choose.Failed(s, picks, fault ?? "no rule");
                foreach (var left in s.Settling.Where(u => ReferenceEquals(u.Picks, picks)))
                {
                    now = found is not null && fault is null
                        ? Choose.Settle(now, left, found[0], expect)
                        : Choose.Settle(now, left, Numbered(picks), null, fault ?? "no rule");
                }

                return now;
            })); // writing it failing is a fault in Swarf too, said, never lost in a task nobody watches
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
