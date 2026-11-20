using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;

namespace Kerf.Swarf.App.Views;

/// <summary>Where a measurement kept on screen stands against the model as it is now.</summary>
public enum PinState
{
    /// <summary>Measured on its node's shape as it is now.</summary>
    Current,

    /// <summary>Its node is being worked out again: no number until it is.</summary>
    Working,

    /// <summary>What it measured can't be measured now: its node failed or was deleted, or the picks aren't on the new
    /// shape. Said, never shown as a number.</summary>
    Gone,
}

/// <summary>
/// A measurement kept on screen (pinned): the picks it measures, on which node, the Kerf shapes they were (to find them
/// again in a changed shape), and what it measures now. Part of the view, not the document: never saved.
/// </summary>
public sealed record Pin(int Number, NodeId Node, IReadOnlyList<ElementRef> Picks, IReadOnlyList<Kerf.Topology.Shape> Elements, ModelShape Shape,
                         Measurement Measured, PinState State)
{
    /// <summary>What it said when it was last current, where that differs from now: so a change is seen, not slipped in.</summary>
    public string? Was { get; init; }

    /// <summary>Whether a pick was found again by its number in a changed shape (the shape kept its count of faces,
    /// edges and corners, and the element its kind of geometry), rather than as the very same face or edge.</summary>
    public bool Followed { get; init; }
}

/// <summary>
/// The view's measuring (the roadmap's "Measure and context"): what's picked measured as it changes, with nothing picked
/// the shape's overall size, and up to <see cref="MostPinned"/> measurements kept on screen while other things are picked,
/// each measured again when the model changes, and saying so plainly when what it measured is gone. Measuring never
/// changes the graph, a selector or the picks: it reads the app state and keeps its own.
/// </summary>
public sealed class ViewMeasures
{
    /// <summary>How many measurements can be kept on screen at once: a handful, so the view stays readable.</summary>
    public const int MostPinned = 5;

    private readonly List<Pin> _pins = [];
    private object? _key;

    /// <summary>What's measured now: the picks', or the shape's overall size; null when there's nothing to measure.</summary>
    public Measurement? Current { get; private set; }

    /// <summary>The node and picks <see cref="Current"/> measures (no picks: the overall size), and the shape it measured.</summary>
    public (NodeId Node, IReadOnlyList<ElementRef> Picks, ModelShape Shape)? CurrentOf { get; private set; }

    public IReadOnlyList<Pin> Pinned => _pins;

    /// <summary>What's measured or pinned changed.</summary>
    public event Action? Changed;

    /// <summary>A label for a node as a measurement names it: its name and its place, "plate (node 1)".</summary>
    public static string Of(Graph graph, NodeId node) =>
        graph.Find(node)?.Node.Name is { } name ? $"{name} ({Tree.Label(graph, node)})" : Tree.Label(graph, node);

    /// <summary>Measures again for a state, if what it measures could have changed; then the pins.</summary>
    /// <param name="exploded">Whether the view is exploded: the readout says the numbers are the model's.</param>
    public void Update(AppState s, bool exploded)
    {
        var key = (s.Picked, s.Results, s.Graph, s.Selected, s.Inspecting, s.View.Focus, s.Sketching is null, s.Evaluating, exploded);
        if (Equals(key, _key))
        {
            return;
        }

        _key = key;
        (Current, CurrentOf) = Measure(s, exploded);
        Refresh(s);
        Changed?.Invoke();
    }

    private static (Measurement?, (NodeId, IReadOnlyList<ElementRef>, ModelShape)?) Measure(AppState s, bool exploded)
    {
        if (s.Sketching is not null)
        {
            return (null, null);
        }

        var note = exploded ? "Exploded: measured as modelled. Moving a whole shape doesn't change distances within it." : null;
        if (s.Picked.Count > 0)
        {
            var items = s.Picked.Select(p => p.Item).Distinct().ToList();
            if (items.Count != 1 || s.Graph.Find(new NodeId(items[0])) is null)
            {
                return (Measurement.Cannot("Picks", "The picks aren't all on one node's shape, so they can't be measured together."), null);
            }

            var node = new NodeId(items[0]);
            var of = Of(s.Graph, node);
            var picks = s.Picked.OrderBy(p => p.Kind).ThenBy(p => p.Index).ToList();
            if (Problem(s, node, of) is { } problem)
            {
                return (Measurement.Cannot($"Picks on {of}", problem), null);
            }

            var shape = Shown.ShapeOf(s.ResultOf(node))!;
            return (Measuring.Picks(shape, picks, s.Graph.Settings, of) with { Note = note }, (node, picks, shape));
        }

        if (Shown.For(s) is not { } shown)
        {
            return (s.Evaluating && Tree.Nodes(s).Count > 0 ? Measurement.Cannot("Size", "Still being worked out: nothing to measure yet.") : null, null);
        }

        if (shown.Inspecting is not null)
        {
            return (null, null); // a selector's selection is shown: what it selects is the point, not the solid's size
        }

        var label = shown.IsWhole ? $"the {shown.Items.Count} shapes of {Of(s.Graph, shown.Node)}" : Of(s.Graph, shown.Node);
        var overall = Measuring.Overall(shown.Shape, s.Graph.Settings, label);
        return (overall with { Note = shown.Note ?? note }, shown.IsWhole ? null : (shown.Node, Array.Empty<ElementRef>(), shown.Shape));
    }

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

    /// <summary>
    /// Keeps the current measurement on screen. What's wrong, if it can't be (nothing measured, a measurement that can't
    /// be made, already kept, or as many kept as there's room for), so nothing happens quietly.
    /// </summary>
    public string? Pin()
    {
        if (Current is not { } m || CurrentOf is not { } of)
        {
            return "Pick something in the view to measure first: an edge, a face, a corner, or two of them.";
        }

        if (m.Problem is { } problem)
        {
            return $"This can't be pinned: {problem}";
        }

        if (_pins.Any(p => p.Node == of.Node && p.Picks.SequenceEqual(of.Picks) && p.State == PinState.Current && ReferenceEquals(p.Shape, of.Shape)))
        {
            return "That measurement is pinned already.";
        }

        if (_pins.Count >= MostPinned)
        {
            return $"{MostPinned} measurements are pinned already, as many as the view can show clearly: remove one first (each has its ×), or clear them all (Shift+M).";
        }

        var number = Enumerable.Range(1, MostPinned).First(n => _pins.All(p => p.Number != n));
        var elements = of.Picks.Select(p => Measuring.Element(of.Shape, p.Kind, p.Index)).OfType<Kerf.Topology.Shape>().ToList();
        _pins.Add(new Pin(number, of.Node, of.Picks, elements, of.Shape, m, PinState.Current));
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

    /// <summary>Each pin measured again on its node's shape as it is now: the same shape, measured as it was; a changed
    /// one, with its picks found again in it; a node being worked out, failed or deleted, or picks not found, said so.</summary>
    private void Refresh(AppState s)
    {
        for (var i = 0; i < _pins.Count; i++)
        {
            var pin = _pins[i];
            var of = Of(s.Graph, pin.Node);
            if (Problem(s, pin.Node, of) is { } problem)
            {
                var working = s.Graph.Find(pin.Node) is not null && s.ResultOf(pin.Node) is null;
                _pins[i] = pin with
                {
                    Measured = Measurement.Cannot(pin.Measured.Title, problem), State = working ? PinState.Working : PinState.Gone,
                    Was = pin.State == PinState.Current ? pin.Measured.Headline : pin.Was,
                };
                continue;
            }

            var shape = Shown.ShapeOf(s.ResultOf(pin.Node))!;
            if (ReferenceEquals(shape, pin.Shape) && pin.State == PinState.Current)
            {
                continue;
            }

            var found = Refind(pin, shape);
            if (found is null)
            {
                _pins[i] = pin with
                {
                    Measured = Measurement.Cannot(pin.Measured.Title, $"What this measured isn't on {of}'s shape as it is now: pick it again and pin the new measurement."),
                    State = PinState.Gone, Shape = shape, Was = pin.State == PinState.Current ? pin.Measured.Headline : pin.Was,
                };
                continue;
            }

            var measured = Measuring.Picks(shape, found.Value.Picks, s.Graph.Settings, of);
            var before = pin.State == PinState.Current ? pin.Measured.Headline : pin.Was;
            _pins[i] = pin with
            {
                Picks = found.Value.Picks, Elements = found.Value.Elements, Shape = shape, Measured = measured,
                State = measured.Problem is null ? PinState.Current : PinState.Gone,
                Was = before is not null && before != measured.Headline ? before : null,
                Followed = pin.Followed || found.Value.Followed,
            };
        }
    }

    /// <summary>
    /// A pin's picks in a changed shape: each the very same face, edge or corner (Kerf keeps one an operation didn't
    /// touch), or else the one of the same number, so long as the shape kept its count of faces, edges and corners and
    /// that one is the same kind of geometry (a box made longer); null if any can't be found either way.
    /// </summary>
    private static (IReadOnlyList<ElementRef> Picks, IReadOnlyList<Kerf.Topology.Shape> Elements, bool Followed)? Refind(Pin pin, ModelShape now)
    {
        var sameCounts = now.Faces().Count == pin.Shape.Faces().Count && now.Edges().Count == pin.Shape.Edges().Count &&
                         now.Vertices().Count == pin.Shape.Vertices().Count;
        var picks = new List<ElementRef>();
        var elements = new List<Kerf.Topology.Shape>();
        var followed = false;
        for (var i = 0; i < pin.Picks.Count; i++)
        {
            var pick = pin.Picks[i];
            var all = pick.Kind switch
            {
                ElementKind.Edge => now.Edges().Select(e => (Kerf.Topology.Shape)e).ToList(),
                ElementKind.Face => now.Faces().Select(f => (Kerf.Topology.Shape)f).ToList(),
                _ => now.Vertices().Select(v => (Kerf.Topology.Shape)v).ToList(),
            };
            var same = all.FindIndex(e => e.IsSame(pin.Elements[i]));
            if (same < 0 && sameCounts && pick.Index < all.Count && Kind(all[pick.Index]) == Kind(pin.Elements[i]))
            {
                same = pick.Index;
                followed = true;
            }

            if (same < 0)
            {
                return null;
            }

            picks.Add(pick with { Index = same });
            elements.Add(all[same]);
        }

        return (picks, elements, followed);
    }

    private static GeomType? Kind(Kerf.Topology.Shape shape)
    {
        try
        {
            return shape.TryAs<Kerf.Topology.Vertex>(out _) ? null : shape.GeomType;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
