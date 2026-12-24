using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>Where a measurement kept on screen stands against the model as it is now.</summary>
public enum PinState
{
    /// <summary>Measured on its node's shape as it is now.</summary>
    Current,

    /// <summary>Its node is being worked out again, or it's being measured again: no number until it is.</summary>
    Working,

    /// <summary>What it measured can't be measured now: its node failed or was deleted, or the picks aren't on the new
    /// shape. Said, never shown as a number.</summary>
    Gone,
}

/// <summary>
/// A measurement kept on screen (pinned): the picks it measures on which node (none: the node's overall size), the shape
/// and the Kerf elements they were when it was last measured (to find them again in a changed shape), and what it
/// measures now. Part of the view, not the document: never saved, and let go when another document is opened.
/// </summary>
public sealed record Pin(int Number, NodeId Node, IReadOnlyList<ElementRef> Picks, IReadOnlyList<Kerf.Topology.Shape> Elements, ModelShape Shape,
                         Measurement Measured, PinState State)
{
    /// <summary>What it read before the model last changed it, where that differs from what it reads now, in the
    /// document's unit as it is now: so a change is seen, not slipped in. Never from a change of unit alone.</summary>
    public string? Was { get; init; }

    /// <summary>The shape and picks <see cref="Was"/> is measured from (kept, so it's said again in another unit).</summary>
    public (ModelShape Shape, IReadOnlyList<ElementRef> Picks)? Earlier { get; init; }

    /// <summary>
    /// Whether a pick was followed by its number into a changed shape, rather than found as the very same face, edge or
    /// corner: a guess that can be wrong (an edit can renumber faces without changing how many there are), so a warning,
    /// shown as one wherever the pin is, until it's pinned again or removed.
    /// </summary>
    public bool Followed { get; init; }

    /// <summary>What of the app state it was last measured against, so it's measured again only when that changes.</summary>
    internal Seen? Against { get; init; }

    /// <summary>Whether it's on the node's overall size rather than on picks.</summary>
    public bool IsOverall => Picks.Count == 0;
}

/// <summary>What of the app state a pin's measurement depends on: whether its node is there, its result, the document's
/// settings and the node's label (a pin names its node).</summary>
internal sealed record Seen(bool Exists, Value? Result, Settings Settings, string Of)
{
    public static Seen By(AppState s, NodeId node) => new(s.Graph.Find(node) is not null, s.ResultOf(node), s.Graph.Settings, ViewMeasures.Of(s.Graph, node));

    /// <summary>The same, the result by reference: a value is the same result only if it's the same one.</summary>
    public bool Matches(Seen? other) => other is not null && other.Exists == Exists && ReferenceEquals(other.Result, Result) &&
                                        Equals(other.Settings, Settings) && other.Of == Of;
}

/// <summary>Runs measuring work off the UI thread, as the app's other Kerf work is (meshing, evaluation): Task.Run, or a
/// test's own, which decides when each piece runs.</summary>
public delegate Task MeasureScheduler(Action work, CancellationToken cancellationToken);

/// <summary>
/// The view's measuring (the roadmap's "Measure and context"): what's picked measured as it changes, with nothing picked
/// the shape's overall size, and up to <see cref="MostPinned"/> measurements kept on screen while other things are picked,
/// each measured again when the model changes, and saying so plainly when what it measured is gone. Measuring never
/// changes the graph, a selector or the picks: it reads the app state and keeps its own.
/// <para>
/// Kerf's measuring can take a while on a large part (the nearest points of two curved faces), so it runs off the UI
/// thread. Until it's done the readout says it's being measured, with no number and nothing drawn. Work overtaken by a
/// newer state is cancelled where it can be, never queued (only the newest is measured next), and a result that comes back
/// after the picks, the node, the results or the unit have moved on is dropped, never shown.
/// </para>
/// </summary>
public sealed class ViewMeasures
{
    /// <summary>How many measurements can be kept on screen at once: a handful, so the view stays readable.</summary>
    public const int MostPinned = 5;

    /// <summary>The window's keys as the maker reads them, for words that name one (the measure panel's buttons): when
    /// they change, what shows the measurements shows them again (<see cref="Changed"/>).</summary>
    public KeyNames Keys
    {
        get => _keys;
        set
        {
            _keys.Changed -= KeysChanged;
            _keys = value;
            value.Changed += KeysChanged;
            KeysChanged();
        }
    }

    private KeyNames _keys = KeyNames.Swarfs;

    private void KeysChanged() => Changed?.Invoke();

    private readonly List<Pin> _pins = [];
    private object? _key;
    private object? _document;
    private AppState? _state;

    // The newest state's measuring, the one being worked out, and whether anything is: one at a time, the newest next.
    private long _generation;
    private Request? _wanted;
    private CancellationTokenSource? _running;
    private bool _busy;
    private TaskCompletionSource _idle = Done();

    /// <summary>What's measured now: the picks', or the shape's overall size; null when there's nothing to measure.</summary>
    public Measurement? Current { get; private set; }

    /// <summary>The state <see cref="Current"/> was worked out for: what is announced of it is only ever of the state
    /// the maker is in (Announcements).</summary>
    public AppState? State => _state;

    /// <summary>The node and picks <see cref="Current"/> measures (no picks: the overall size), and the shape it measured;
    /// null while it's being measured or when it isn't one node's shape.</summary>
    public (NodeId Node, IReadOnlyList<ElementRef> Picks, ModelShape Shape)? CurrentOf { get; private set; }

    // The Kerf elements of CurrentOf's picks, found off the UI thread with the measurement, for a pin to find again.
    private IReadOnlyList<Kerf.Topology.Shape> _currentElements = [];

    // What Current is the measured answer to, and in which settings: null while it's being measured, or when it's said
    // without measuring or measuring failed (measured again at the next change, as there's no answer to keep).
    private (ToMeasure Measure, Settings Settings)? _measured;

    public IReadOnlyList<Pin> Pinned => _pins;

    /// <summary>What's measured or pinned changed.</summary>
    public event Action? Changed;

    /// <summary>Showing a measurement failed unexpectedly (a fault in Swarf, not in what was measured): the message to
    /// give the maker, as the app gives any unexpected failure. The numbers it was to give already say so.</summary>
    public event Action<string>? Failed;

    /// <summary>Where measuring runs: off the UI thread. A test may set its own to decide the order work finishes in.</summary>
    public MeasureScheduler Scheduler { get; set; } = (work, token) => Task.Run(work, token);

    /// <summary>Done when nothing is being measured.</summary>
    public Task Idle => _idle.Task;

    /// <summary>A label for a node as a measurement names it: its name and its place, "plate (node 1)".</summary>
    public static string Of(Graph graph, NodeId node) =>
        graph.Find(node)?.Node.Name is { } name ? $"{name} ({Tree.Label(graph, node)})" : Tree.Label(graph, node);

    /// <summary>Measures again for a state, if what it measures could have changed; then the pins.</summary>
    /// <param name="exploded">Whether the view is exploded: the readout says the numbers are the model's.</param>
    public void Update(AppState s, bool exploded)
    {
        _state = s;
        if (!ReferenceEquals(s.Document, _document))
        {
            // Another document: its pins were of the last one's nodes, numbered as that one numbered them.
            _document = s.Document;
            _pins.Clear();
        }

        var key = (s.Picked, s.Results, s.Graph, s.Selected, s.Inspecting, s.View.Focus, s.Sketching is null && s.Choosing is null, s.Evaluating, exploded, s.Document);
        if (Equals(key, _key))
        {
            return;
        }

        _key = key;
        _generation++;
        _running?.Cancel(); // overtaken: whatever it finds would be dropped

        // What can be said without Kerf is said now; the rest is measured off the UI thread, said meanwhile to be so.
        var plan = Plan(s, exploded);
        var measure = plan.Measure;
        if (measure is not null && _measured is { } last && Same(measure, last.Measure) && Equals(s.Graph.Settings, last.Settings))
        {
            // What's shown was measured on the very same shape, picks, label and unit: the answer can't have changed, so
            // it stays, rather than flickering to "being measured" at each publish of the results or change of focus.
            measure = null;
        }
        else
        {
            (Current, CurrentOf, _currentElements, _measured) = (plan.Said, null, [], null);
        }

        var stale = new List<Pin>();
        for (var i = 0; i < _pins.Count; i++)
        {
            var pin = _pins[i];
            if (!Seen.By(s, pin.Node).Matches(pin.Against))
            {
                // A pin shown as being measured is always in the next request: its placeholder is measured against
                // nothing, so it's stale whatever the state becomes. Otherwise, were the state to go back to what it was
                // last measured against (an undo gives back the very same results) before its result came, it would no
                // longer look stale, its result would be dropped as overtaken, and nothing would measure it again.
                _pins[i] = pin with
                {
                    Measured = Measurement.Cannot(pin.Measured.Title, "Being measured again: no number until it is."), State = PinState.Working, Against = null,
                };
                stale.Add(_pins[i]);
            }
        }

        _wanted = measure is not null || stale.Count > 0 ? new Request(_generation, s, measure, stale) : null;
        if (_wanted is not null && !_busy)
        {
            Ui.Observe(Run());
        }

        Changed?.Invoke();
    }

    /// <summary>What's to be measured for a state: said now (nothing, or why it can't be), or measured off the UI thread.</summary>
    private sealed record Planned(Measurement? Said, ToMeasure? Measure);

    /// <summary>A measurement to make: picks on a node's shape (none: its overall size), named, with a note.</summary>
    private sealed record ToMeasure(NodeId Node, IReadOnlyList<ElementRef> Picks, ModelShape Shape, string Of, State.Words? Note, bool Pinnable);

    /// <summary>Whether two measurements to make have the very same answer: the same node, picks, shape (by reference: a
    /// changed result is a new shape), label, note and pinnability. Anything else differing, they're measured afresh.</summary>
    private static bool Same(ToMeasure a, ToMeasure b) =>
        a.Node == b.Node && ReferenceEquals(a.Shape, b.Shape) && SamePicks(a.Picks, b.Picks) && a.Of == b.Of && a.Note == b.Note && a.Pinnable == b.Pinnable;

    /// <summary>Whether two lists of picks are the same picks, in whatever order.</summary>
    internal static bool SamePicks(IReadOnlyList<ElementRef> a, IReadOnlyList<ElementRef> b) => a.Count == b.Count && a.ToHashSet().SetEquals(b);

    /// <summary>What a measurement is titled when it can't be given: the node's size, or picks on it.</summary>
    private static string TitleOf(IReadOnlyList<ElementRef> picks, string of) => picks.Count == 0 ? $"Size of {of}" : $"Picks on {of}";

    private static Planned Plan(AppState s, bool exploded)
    {
        // Sketch mode's clicks and choosing's are theirs, not picks to measure (Choose): nothing is measured meanwhile.
        if (s.Sketching is not null || s.Choosing is not null)
        {
            return new(null, null);
        }

        var note = exploded ? "Exploded: measured as modelled. Moving a whole shape doesn't change distances within it." : null;
        if (s.Picked.Count > 0)
        {
            var items = s.Picked.Select(p => p.Item).Distinct().ToList();
            // On a part inside an assembly another part places (C36): where that is in the whole. No pin is of it, as a pin is measured again on a
            // node's own result, and that node's part stands somewhere else.
            if (items is [var inside] && s.Graph.Find(new NodeId(inside)) is null && PartPicks.Leaf(s, inside) is { } leaf)
            {
                return new(Measurement.Working($"Picks on {leaf.Part.Name}"),
                           new ToMeasure(leaf.Way[^1], [.. s.Picked.OrderBy(p => p.Kind).ThenBy(p => p.Index)], leaf.Part.Placed.Shown, leaf.Part.Name, note, Pinnable: false));
            }

            if (items.Count != 1 || s.Graph.Find(new NodeId(items[0])) is null)
            {
                return new(Measurement.Cannot("Picks", "The picks aren't all on one node's shape, so they can't be measured together."), null);
            }

            var node = new NodeId(items[0]);
            var of = Of(s.Graph, node);
            var picks = s.Picked.OrderBy(p => p.Kind).ThenBy(p => p.Index).ToList();
            if (Problem(s, node, of) is { } problem)
            {
                return new(Measurement.Cannot($"Picks on {of}", problem), null);
            }

            return new(Measurement.Working($"Picks on {of}"), new ToMeasure(node, picks, Shown.ShapeOf(s.ResultOf(node))!, of, note, Pinnable: true));
        }

        if (Shown.For(s) is not { } shown)
        {
            return new(s.Evaluating && Tree.Nodes(s).Count > 0 ? Measurement.Cannot("Size", "Still being worked out: nothing to measure yet.") : null, null);
        }

        if (shown.Inspecting is not null)
        {
            return new(null, null); // a selector's selection is shown: what it selects is the point, not the solid's size
        }

        var label = shown.IsWhole ? $"the {shown.Items.Count} {(shown.Items.All(i => i.Part is not null) ? "parts" : "shapes")} of {Of(s.Graph, shown.Node)}" : Of(s.Graph, shown.Node);
        // A pin of a size is on the node, measured again on its result: so only a node shown as its own result can be
        // pinned (not shapes shown together, or a failed node's input shown in its place).
        var own = !shown.IsWhole && ReferenceEquals(Shown.ShapeOf(s.ResultOf(shown.Node)), shown.Shape);
        return new(Measurement.Working($"Size of {label}"), new ToMeasure(shown.Node, [], shown.Shape, label, Together(shown.Note, exploded), own));
    }

    // Several shapes' size is of them together, as modelled, which an exploded view doesn't show: said beside what the view says of them.
    private static State.Words? Together(State.Words? said, bool exploded) =>
        !exploded ? said : new State.Words($"{(said is null ? "" : said.Template.TrimEnd('.') + ". ")}Exploded: measured as modelled, not as drawn.");

    /// <summary>Why a node's shape can't be measured now, or null if it can.</summary>
    private static string? Problem(AppState s, NodeId node, string of) => s.Graph.Find(node) is null
        ? $"{Capital(of)} was deleted."
        : s.ResultOf(node) switch
        {
            null => $"{Capital(of)} is being worked out: no number until it is.",
            ErrorValue => $"{Capital(of)} failed: there's no shape to measure.",
            var v when Shown.ShapeOf(v) is null => $"{Capital(of)} isn't a shape.",
            _ => null,
        };

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    // ----- Off the UI thread

    private sealed record Request(long Generation, AppState State, ToMeasure? Measure, IReadOnlyList<Pin> Pins);

    private sealed record Outcome(Measurement? Current, IReadOnlyList<Kerf.Topology.Shape> Elements, IReadOnlyList<(Pin Was, Pin Now)> Pins);

    private static TaskCompletionSource Done()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        done.SetResult();
        return done;
    }

    /// <summary>Measures the newest request, then the newest after that, until there's none; each result shown only if
    /// nothing has moved on since it was asked for.</summary>
    private async Task Run()
    {
        _busy = true;
        if (_idle.Task.IsCompleted)
        {
            _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        try
        {
            while (_wanted is { } request)
            {
                _wanted = null;
                using var cancel = new CancellationTokenSource();
                _running = cancel;
                Outcome? outcome = null;
                try
                {
                    await Scheduler(() => outcome = Work(request, cancel.Token), cancel.Token);
                }
                catch (OperationCanceledException)
                {
                    // Overtaken before it finished: the newer request, if any, is measured next.
                }
                catch (Exception e)
                {
                    // Measuring itself failed: said in place of every number it was to give, never left saying "being
                    // measured" for ever.
                    outcome = Failure(request, $"Measuring failed: {e.Message}");
                }
                finally
                {
                    _running = null;
                }

                if (outcome is not null && request.Generation == _generation)
                {
                    Show(request, outcome);
                }
            }
        }
        finally
        {
            _busy = false;
            _idle.TrySetResult();
        }
    }

    // Under the request's own cancellation, for everything Kerf does in it and every wait for a fine volume (Volumes.Of): a
    // Measure overtaken stops at once, never holding the next up while a measure it no longer wants lands.
    private static Outcome Work(Request r, CancellationToken token)
    {
        using (Kerf.Cancellation.Use(token))
        {
            return Measured(r, token);
        }
    }

    private static Outcome Measured(Request r, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Measurement? current = null;
        IReadOnlyList<Kerf.Topology.Shape> elements = [];
        if (r.Measure is { } m)
        {
            current = Safely(m.Picks, m.Of, r.State.Graph.Settings, () => MeasureOf(m.Shape, m.Picks, r.State.Graph.Settings, m.Of)) with { Note = m.Note };
            elements = [.. m.Picks.Select(p => Measuring.Element(m.Shape, p.Kind, p.Index)).OfType<Kerf.Topology.Shape>()];
        }

        var pins = new List<(Pin, Pin)>();
        foreach (var pin in r.Pins)
        {
            token.ThrowIfCancellationRequested();
            pins.Add((pin, Refresh(pin, r.State)));
        }

        return new Outcome(current, elements, pins);
    }

    /// <summary>Kerf's measuring, any failure of it said in place of a number rather than lost.</summary>
    internal static Measurement Safely(IReadOnlyList<ElementRef> picks, string of, Settings settings, Func<Measurement> measure)
    {
        try
        {
            return measure();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return Measurement.Cannot(TitleOf(picks, of), Measuring.CouldntMeasure(e, "this", settings.Length));
        }
    }

    /// <summary>A failure said in place of every number a request was to give, never left saying "being measured" for
    /// ever. Each pin is measured against the state it was asked for, so it's tried again when that changes, not at once
    /// (which would fail the same way, again and again).</summary>
    private static Outcome Failure(Request r, string why) =>
        new(r.Measure is { } m ? Measurement.Cannot(TitleOf(m.Picks, m.Of), why) : null, [],
            [.. r.Pins.Select(p => (p, p with { Measured = Measurement.Cannot(p.Measured.Title, why), State = PinState.Gone, Against = Seen.By(r.State, p.Node) }))]);

    /// <summary>
    /// A result applied and shown; or, if that throws (a fault in Swarf: in applying it, or in what shows it), the failure
    /// said in place of its numbers and to the maker, as the app says any unexpected failure. Caught here, as this runs
    /// in a task nobody awaits: a throw would otherwise be lost, and the loop would stop with newer work still wanted.
    /// </summary>
    private void Show(Request r, Outcome outcome)
    {
        try
        {
            Apply(r, outcome);
            Changed?.Invoke();
            return;
        }
        catch (Exception e)
        {
            var why = $"Measuring failed: {e.Message}";
            Apply(r, Failure(r, why), outcome);
            Failed?.Invoke($"{why} The measurement says so in place of its numbers. ({Core.Operations.Volumes.SwarfFault})");
        }

        try
        {
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            // Showing even the failure failed: the maker is still told, and measuring carries on.
            Failed?.Invoke($"Measuring failed, and so did showing that it had: {e.Message} ({Core.Operations.Volumes.SwarfFault})");
        }
    }

    /// <summary>A result taken in: what's measured now, and each pin still kept. <paramref name="tried"/>, when a result
    /// was partly applied before it failed, says what its pins were replaced with, so the failure finds them.</summary>
    private void Apply(Request r, Outcome outcome, Outcome? tried = null)
    {
        if (r.Measure is { } m && outcome.Current is { } current)
        {
            Current = current;
            CurrentOf = current.Problem is null && m.Pinnable ? (m.Node, m.Picks, m.Shape) : null;
            _currentElements = current.Problem is null ? outcome.Elements : [];
            // Kept while nothing that could change the answer changes; a failure or a problem is measured again.
            _measured = current.Problem is null ? (m, r.State.Graph.Settings) : null;
        }

        // Pins removed while they were measured stay removed; any kept are replaced by what they measure now.
        for (var k = 0; k < outcome.Pins.Count; k++)
        {
            var (was, now) = outcome.Pins[k];
            var replaced = tried is not null && k < tried.Pins.Count ? tried.Pins[k].Now : null;
            var i = _pins.FindIndex(p => ReferenceEquals(p, was) || (replaced is not null && ReferenceEquals(p, replaced)));
            if (i >= 0)
            {
                _pins[i] = now;
            }
        }
    }

    // ----- Pins

    /// <summary>
    /// Keeps the current measurement on screen: what's picked, or with nothing picked the node's overall size. What's
    /// wrong, if it can't be (nothing measured, still being measured, a measurement that can't be made, already kept, or
    /// as many kept as there's room for), so nothing happens quietly. Pinning again what a pin followed by its number
    /// makes that pin certain again.
    /// </summary>
    public string? Pin()
    {
        if (Current is not { } m)
        {
            return "Pick something in the view to measure first: an edge, a face, a corner, or two of them.";
        }

        if (m.Pending)
        {
            return "It's still being measured: pin it once its number is shown.";
        }

        if (m.Problem is { } problem)
        {
            return $"This can't be pinned: {problem}";
        }

        if (CurrentOf is not { } of || _state is not { } s)
        {
            return "This can't be pinned: only one node's own shape, or what's picked on it, can be. Select one shape.";
        }

        var existing = _pins.FindIndex(p => p.Node == of.Node && SamePicks(p.Picks, of.Picks) && p.State == PinState.Current && ReferenceEquals(p.Shape, of.Shape));
        if (existing >= 0 && !_pins[existing].Followed)
        {
            return "That measurement is pinned already.";
        }

        if (existing < 0 && _pins.Count >= MostPinned)
        {
            return $"{MostPinned} measurements are pinned already, as many as the view can show clearly: remove one first (each has its ×), or clear them all{Keys.Bracketed("measure.clear")}.";
        }

        var number = existing >= 0 ? _pins[existing].Number : Enumerable.Range(1, MostPinned).First(n => _pins.All(p => p.Number != n));
        var pin = new Pin(number, of.Node, of.Picks, _currentElements, of.Shape, m, PinState.Current)
        {
            Against = Seen.By(s, of.Node),
        };
        if (existing >= 0)
        {
            _pins[existing] = pin; // picked again and pinned: certain again
        }
        else
        {
            _pins.Add(pin);
        }

        Changed?.Invoke();
        return null;
    }

    /// <summary>Stops keeping a measurement, by its number; false if there's none of that number.</summary>
    public bool Unpin(int number)
    {
        var removed = _pins.RemoveAll(p => p.Number == number) > 0;
        if (removed)
        {
            Changed?.Invoke();
        }

        return removed;
    }

    /// <summary>Stops keeping every measurement.</summary>
    public void Clear()
    {
        if (_pins.Count > 0)
        {
            _pins.Clear();
            Changed?.Invoke();
        }
    }

    /// <summary>A node's overall size (no picks), or its picks, measured.</summary>
    private static Measurement MeasureOf(ModelShape shape, IReadOnlyList<ElementRef> picks, Settings settings, string of) =>
        picks.Count == 0 ? Measuring.Overall(shape, settings, of) : Measuring.Picks(shape, picks, settings, of);

    /// <summary>Whether two measurements, made in the same unit, read the same: every figure of every reading. A change
    /// of unit or of settings alone is never a change, as both are said in the unit now.</summary>
    private static bool ReadSame(Measurement a, Measurement b) =>
        a.Problem is null && b.Problem is null &&
        a.Readings.Select(Figures).SequenceEqual(b.Readings.Select(Figures), StringComparer.Ordinal);

    private static string Figures(Reading r) => $"{r.Label}: {string.Join(" ", r.Figures.Select(f => $"{f.Prefix}{f.Text}"))}";

    /// <summary>
    /// A pin measured again on its node's shape as it is now (off the UI thread): the same shape, measured as it was (in
    /// the unit now); a changed one, with its picks found again in it, and what it read before if that differs; a node
    /// being worked out, failed or deleted, or picks not found, said so. A pin of the overall size has no picks to find:
    /// it's measured on the node's new shape.
    /// </summary>
    private static Pin Refresh(Pin pin, AppState s)
    {
        var seen = Seen.By(s, pin.Node);
        var settings = s.Graph.Settings;
        var of = seen.Of;
        string? Said((ModelShape Shape, IReadOnlyList<ElementRef> Picks)? measured) =>
            measured is { } e && Safely(e.Picks, of, settings, () => MeasureOf(e.Shape, e.Picks, settings, of)) is { Problem: null } m ? m.Headline : null;

        if (Problem(s, pin.Node, of) is { } problem)
        {
            var working = seen.Exists && seen.Result is null;
            // What it last read, so the maker knows what was there.
            return pin with
            {
                Measured = Measurement.Cannot(pin.Measured.Title, problem), State = working ? PinState.Working : PinState.Gone, Was = Said((pin.Shape, pin.Picks)),
                Against = seen,
            };
        }

        var shape = Shown.ShapeOf(seen.Result)!;
        if (ReferenceEquals(shape, pin.Shape))
        {
            var again = Safely(pin.Picks, of, settings, () => MeasureOf(shape, pin.Picks, settings, of));
            return pin with
            {
                Measured = again, State = again.Problem is null ? PinState.Current : PinState.Gone, Was = Said(pin.Earlier), Against = seen,
            };
        }

        var found = Refind(pin, shape);
        if (found is null)
        {
            return pin with
            {
                Measured = Measurement.Cannot(pin.Measured.Title, $"What this measured isn't certainly on {of}'s shape as it is now: pick it again and pin the new measurement."),
                State = PinState.Gone, Was = Said((pin.Shape, pin.Picks)), Against = seen,
            };
        }

        var measured = Safely(found.Value.Picks, of, settings, () => MeasureOf(shape, found.Value.Picks, settings, of));
        if (measured.Problem is not null)
        {
            return pin with { Measured = measured, State = PinState.Gone, Was = Said((pin.Shape, pin.Picks)), Against = seen };
        }

        // "Was" is what it read before the change that last altered it, measured in the unit now: compared by what's
        // measured, never by the text a change of unit alters.
        var before = Safely(pin.Picks, of, settings, () => MeasureOf(pin.Shape, pin.Picks, settings, of));
        var same = ReadSame(measured, before);
        return pin with
        {
            Picks = found.Value.Picks, Elements = found.Value.Elements, Shape = shape, Measured = measured, State = PinState.Current,
            Earlier = same ? pin.Earlier : (pin.Shape, pin.Picks), Was = same ? Said(pin.Earlier) : before.Headline,
            Followed = pin.Followed || found.Value.Followed, Against = seen,
        };
    }

    /// <summary>
    /// A pin's picks in a changed shape: each the very same face, edge or corner (Kerf keeps one an operation didn't
    /// touch); or else, where nothing says the numbering moved, the one of the same number (a box made longer), which is a
    /// guess and said to be one. Null when any pick can't be found, when anything about following it is doubtful, or when
    /// two picks land on one element (a distance from a face to itself is no measurement).
    /// </summary>
    internal static (IReadOnlyList<ElementRef> Picks, IReadOnlyList<Kerf.Topology.Shape> Elements, bool Followed)? Refind(Pin pin, ModelShape now)
    {
        if (pin.IsOverall)
        {
            return ([], [], false);
        }

        var (before, after) = (new Elements(pin.Shape), new Elements(now));
        var found = new int[pin.Picks.Count];
        var moved = false;
        for (var i = 0; i < pin.Picks.Count; i++)
        {
            found[i] = Elements.IndexIn(after.Of(pin.Picks[i].Kind), pin.Elements[i]);
            moved |= found[i] >= 0 && found[i] != pin.Picks[i].Index;
        }

        // By number only if the shape kept its count of faces, edges and corners and no pick found as the very same has
        // moved to another number (which would say the numbering changed).
        var byNumber = !moved && before.Faces.Count == after.Faces.Count && before.Edges.Count == after.Edges.Count &&
                       before.Vertices.Count == after.Vertices.Count;
        var followed = false;
        for (var i = 0; i < pin.Picks.Count; i++)
        {
            if (found[i] >= 0)
            {
                continue;
            }

            if (!byNumber || !Consistent(before, after, pin.Picks[i].Kind, pin.Picks[i].Index))
            {
                return null;
            }

            found[i] = pin.Picks[i].Index;
            followed = true;
        }

        // Sorted as fresh picks are (the very same elements can come back under numbers in another order), so a pin is
        // the same measurement, in the same order, as picking them again, and is known for the same one when pinned.
        var picks = pin.Picks.Select((p, i) => p with { Index = found[i] }).OrderBy(p => p.Kind).ThenBy(p => p.Index).ToList();
        if (picks.Distinct().Count() != picks.Count)
        {
            return null;
        }

        return (picks, [.. picks.Select(p => after.Of(p.Kind)[p.Index])], followed);
    }

    /// <summary>
    /// Whether an element of one number in two shapes can be taken for the same one: what an edit that keeps the
    /// numbering can't change must match. Its kind of geometry (a plane stays a plane), and its place among its
    /// neighbours by their numbers: a face's edges, an edge's corners, a corner's edges. If the numbering had moved, its
    /// neighbours' numbers would have moved with it. Anything that can't be told is doubtful, so false.
    /// </summary>
    private static bool Consistent(Elements before, Elements after, ElementKind kind, int index)
    {
        var (a, b) = (before.Of(kind), after.Of(kind));
        if (index < 0 || index >= a.Count || index >= b.Count || Kind(a[index]) is not { } was || Kind(b[index]) is not { } now || was != now)
        {
            return false;
        }

        return before.Neighbours(kind, index) is { } x && after.Neighbours(kind, index) is { } y && x.SequenceEqual(y);
    }

    /// <summary>A shape's faces, edges and corners, as the view numbers them, each list made once.</summary>
    private sealed class Elements(ModelShape shape)
    {
        private IReadOnlyList<Kerf.Topology.Shape>? _faces, _edges, _vertices;

        public IReadOnlyList<Kerf.Topology.Shape> Faces => _faces ??= [.. shape.Faces().Select(f => (Kerf.Topology.Shape)f)];
        public IReadOnlyList<Kerf.Topology.Shape> Edges => _edges ??= [.. shape.Edges().Select(e => (Kerf.Topology.Shape)e)];
        public IReadOnlyList<Kerf.Topology.Shape> Vertices => _vertices ??= [.. shape.Vertices().Select(v => (Kerf.Topology.Shape)v)];

        public IReadOnlyList<Kerf.Topology.Shape> Of(ElementKind kind) => kind switch
        {
            ElementKind.Edge => Edges,
            ElementKind.Face => Faces,
            _ => Vertices,
        };

        public static int IndexIn(IReadOnlyList<Kerf.Topology.Shape> all, Kerf.Topology.Shape one)
        {
            for (var i = 0; i < all.Count; i++)
            {
                if (all[i].IsSame(one))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>The numbers of an element's neighbours, sorted: a face's edges, an edge's corners, a corner's edges.
        /// Null if any can't be found.</summary>
        public IReadOnlyList<int>? Neighbours(ElementKind kind, int index)
        {
            IEnumerable<int> numbers;
            try
            {
                numbers = kind switch
                {
                    ElementKind.Face => Faces[index].Edges().Select(e => IndexIn(Edges, e)),
                    ElementKind.Edge => Edges[index].Vertices().Select(v => IndexIn(Vertices, v)),
                    _ => Edges.Select((e, i) => (e, i)).Where(p => p.e.Vertices().Any(v => v.IsSame(Vertices[index]))).Select(p => p.i),
                };
            }
            catch (Exception e) when (Core.KerfFaults.Catches(e, asWas: e is InvalidOperationException, out var threw))
            {
                // Kerf refusing to find them is none found; a bug in Kerf is said as Kerf's (C10).
                Core.KerfFaults.Caught(e, threw, "an element's neighbours");
                return null;
            }

            var list = numbers.Distinct().Order().ToList();
            return list.Contains(-1) ? null : list;
        }
    }

    /// <summary>An element's kind of geometry ("Plane", "Circle"; a corner is a corner), or null if Kerf can't say.</summary>
    private static string? Kind(Kerf.Topology.Shape shape)
    {
        try
        {
            return shape.TryAs<Kerf.Topology.Vertex>(out _) ? "corner" : shape.GeometryKind.ToString();
        }
        catch (Exception e) when (Core.KerfFaults.Catches(e, asWas: e is InvalidOperationException, out var threw))
        {
            Core.KerfFaults.Caught(e, threw, "an element's kind of geometry");
            return null;
        }
    }
}
