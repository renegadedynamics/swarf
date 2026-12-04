using Avalonia.Threading;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App;

/// <summary>
/// What a maker using a screen reader hears of the view without moving to it (C26), the rule in one place: what was
/// picked, once, with what it measures once it is measured ("2 edges picked: 13 mm from the axis"); an edit's work
/// done, once its result is in, in a few words (the selected node's size, or its error, at once); a failure to show the
/// model, at once. Never the pointer's hover, never "working it out", never the status line's standing tail, never the
/// same words twice running (<see cref="Announcer"/>). The status line itself is not live: it changes on every move of
/// the pointer, and read whole each time it drowned everything else. What the banner, the palette, sketch mode, the
/// chat and a refused box say goes through the same announcer, by their own calls.
/// </summary>
internal sealed class Announcements
{
    private readonly Announcer _announcer;
    private readonly AppStore _store;
    private readonly ModelView _model;

    // The UI thread's dispatcher, taken as the view is made: measures change on the thread pool, and Dispatcher.UIThread
    // looked up there may be another test's (MainView.PostingHere).
    private readonly Dispatcher _ui = Dispatcher.UIThread;

    // The picks' words, waiting for what they measure; and whether an edit's result is waited for.
    private string? _picked;
    private bool _edited;

    public Announcements(Announcer announcer, AppStore store, ModelView model)
    {
        _announcer = announcer;
        _store = store;
        _model = model;
        store.Changed += (before, after) =>
        {
            if (!ReferenceEquals(before.Picked, after.Picked))
            {
                _picked = ModelView.PickedWords(after.Picked);
            }

            if (after.Edits != before.Edits)
            {
                (_edited, _picked) = (true, null);
            }

            Later();
        };
        model.Measures.Changed += Later;
        model.Session.Failed += failure => _announcer.Say(failure, urgent: true);
        // A hover moved by a key, once each change (C26, pick by keys): a key moved it, so it's never the flood a mouse's
        // hover would be.
        model.PointerSaid += said => _announcer.Say(said);
        // The print checks' findings, once, as a count: what the colours on the model show, heard in words.
        model.Print.Heard += said => _announcer.Say(said);
        model.Fit.Heard += said => _announcer.Say(said);
    }

    // After every handler of the change has run, so the view's measures are of the state as it is now.
    private void Later() => _ui.Post(Try, DispatcherPriority.Background);

    private void Try()
    {
        var s = _store.State;
        var measures = _model.Measures;
        // What is measured, only once it is measured, and only of the state the maker is in.
        var measured = ReferenceEquals(measures.State?.Graph, s.Graph) && ReferenceEquals(measures.State?.Results, s.Results) &&
                       ReferenceEquals(measures.State?.Picked, s.Picked) && measures.Current is { Pending: false } m ? m : null;
        if (_edited && !s.Evaluating)
        {
            if (s.SelectedNode is not { } node)
            {
                _edited = false;
            }
            else if (s.ResultOf(node.Id) is { } result)
            {
                var label = node.Name ?? Tree.Label(s.Graph, node.Id);
                if (result is OffValue off)
                {
                    // Suppressed, or off with a node that is (D2, "Suppress"): said once, as what the edit did.
                    _edited = false;
                    _announcer.Say(Suppressing.Words(s.Graph, node.Id, off) + (off.Passed is null ? ": it hands nothing on." : ": the model is shown without it."));
                }
                else if (result is ErrorValue { Code: not ("swarf.not-run" or "swarf.not-taken") } error)
                {
                    _edited = false;
                    _announcer.Say($"{label} failed: {error.Message}", urgent: true);
                }
                else if (measured is not null)
                {
                    _edited = false;
                    _announcer.Say(measures.CurrentOf is { Picks.Count: 0 } of && of.Node == node.Id
                        ? $"{label}: {measured.Problem ?? measured.Headline}"
                        : $"{label}: {NodeText.Output(result, node.Operation, s.Graph.Settings)}");
                }
            }
        }

        if (_picked is { } picked && measured is not null)
        {
            _picked = null;
            _announcer.Say($"{picked}: {measured.Problem ?? measured.Headline}");
        }
    }
}
