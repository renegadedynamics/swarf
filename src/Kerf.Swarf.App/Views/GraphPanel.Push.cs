using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.App.Views;

public sealed partial class GraphPanel
{
    // ----- Pushing (release-0.2.0.md and spike D, docs/spikes/d-push-drag.md; owner, 18 November 2026)
    //
    // A drag pushes the node through the graph, with the whole run it is in (owner, 20 November 2026), or, with Shift,
    // the node alone to splice it. The graph shown while dragging is a preview: each step is a real move (Moves.Step
    // within a block, Moves.Into across one), in the mode the keys held choose, so it's valid at every step. The rows slide from where they were drawn to their new places, and the dragged row follows the pointer
    // with some give: it has to be pushed past the middle of the run in the way, and a little further, before that run
    // gives way.

    // The feel, together so it can be tuned.
    private const double StartDrag = 4, ResistBase = 10, ResistPerRow = 3, EdgeBand = 40, EdgeSpeed = 14, CancelWidth = 20;
    private static readonly TimeSpan OpenAfter = TimeSpan.FromMilliseconds(400);

    /// <summary>The next step one way: the preview it would give, how far the rows passed reach (pixels, rows), or why
    /// it can't go (and the row in the way), or a collapsed node to open first.</summary>
    private sealed record Candidate(AppState? To, double Run, int Rows, string? Refused, NodeId? Wall, NodeId? Open, bool Back = false);

    private sealed class Push
    {
        public required NodeId Node { get; init; }

        // Where the drag's steps start from: where it began, or, with several selected that weren't side by side, them
        // gathered round the row grabbed (Moves.Gather), so the rest of the drag moves them as one.
        public required AppState Start { get; set; }

        // Where the drag began: what a cancel shows again, and what the drop is one move from.
        public required AppState Origin { get; init; }

        // Several selected, held as they are (Ctrl+Shift): the selection, in order, with what had to come between them
        // where they were gathered; else the row grabbed alone.
        public required IReadOnlyList<NodeId> Alone { get; set; }

        // The nodes selected, in order, and with their runs: what the two plain modes are asked to hold, before any gather.
        public required IReadOnlyList<NodeId> SelectedAlone { get; init; }

        public required IReadOnlyList<NodeId> SelectedRuns { get; init; }

        // What the preview has selected: as the drag began, the row grabbed the primary.
        public required NodeSelection Selection { get; init; }

        // Whether several selected are held (each with its run, or as they are), rather than one node.
        public bool Several => SelectedAlone.Count > 1;

        /// <summary>What a mode holds: the runs, for the plain move; the nodes as they are, for Ctrl+Shift; the node alone,
        /// spliced.</summary>
        public IReadOnlyList<NodeId> HeldFor(MoveMode mode) => mode switch
        {
            MoveMode.Run => Held,
            MoveMode.Carry => Alone,
            _ => [Node],
        };
        public required AppState Preview { get; set; }
        public required double Grab { get; init; }
        public required IReadOnlyDictionary<NodeId, Relation> Related { get; init; }

        // The run picked up, fixed for the drag: what is held is what was lifted, even where a step puts the run beside
        // a node it then joins.
        public required IReadOnlyList<NodeId> Held { get; set; }
        public MoveMode Mode { get; set; } = MoveMode.Run;
        public Point Pointer { get; set; }

        // Which way the pointer last moved (−1 up, +1 down), from where it last turned, so a slow hand still counts:
        // the graph scrolls only that way to keep rows in view.
        public int Heading { get; set; }

        public double HeadingFrom { get; set; }
        public Point Viewport { get; set; }
        public bool? Into { get; set; }
        public Candidate? Up { get; set; }
        public Candidate? Down { get; set; }
        public NodeId? Opening { get; set; }
        public DateTime OpeningSince { get; set; }
        public HashSet<NodeId> Opened { get; } = [];
        public NodeId? Wall { get; set; }
        public IReadOnlySet<NodeId> Changed { get; set; } = new HashSet<NodeId>();

        // The steps taken, each with its direction: pushing back the other way retraces them, so what was collected or
        // pushed along goes back where it came from (owner, 18 November 2026).
        public List<(AppState Before, int By)> Steps { get; } = [];

        // On the strip at the left edge: shown as it was, and let go there, nothing moves.
        public bool Cancelling { get; set; }

        // How far the row was moved by things other than steps (folding, opening) that scrolling couldn't take up, so
        // a fold doesn't count as a push.
        public double Bias { get; set; }
    }

    private Push? _push;
    private HashSet<NodeId> _dragRun = [];
    private HashSet<NodeId> _wallRun = [];
    private readonly List<Control> _carried = [];
    private readonly List<(NodeId Id, Control[] Parts)> _rails = [];
    private bool _compensate;
    private AppState? _holding; // the preview, still shown while the drop is asked about
    private bool _animate;
    private Border? _marker;
    private Avalonia.Threading.DispatcherTimer? _tick;

    /// <summary>A push finished: the move to make. The head asks first where the move says to (a splice that changes
    /// inputs, or a move that changes what a block's owner gives).</summary>
    public Func<Func<AppState, MoveOutcome>, Task>? Pushed { get; set; }

    /// <summary>Asks first where a removal changes what others use, then makes it (MainView.AskThenApplyAsync): here,
    /// removing a function's input that calls give. Without it, the change is made at once and said afterwards.</summary>
    public Action<Func<AppState, Deletion?>, Func<AppState, AppState>>? AskFirst { get; set; }

    /// <summary>Whether a node is being dragged.</summary>
    public bool Dragging => _push is not null;

    /// <summary>The graph the drag shows now, for tests: what would be dropped if it were let go here.</summary>
    internal Graph? Previewing => _push?.Preview.Graph;

    private AppState Shown => _push is { } p ? (p.Cancelling ? p.Origin with { Expanded = Opened(p) } : p.Preview) : _holding ?? _store.State;

    // The strip at the graph's left edge while dragging: let go on it to cancel (owner, 18 November 2026).
    private readonly Border _cancel = CancelStrip();

    // Resting, the strip says "Cancel" down its length: an icon there read as part of the nearest node's row (owner,
    // 18 November 2026). Under the pointer it widens and says what letting go does.
    private static Border CancelStrip()
    {
        var resting = new LayoutTransformControl
        {
            LayoutTransform = new RotateTransform(-90), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Text("Cancel", Tokens.TextSmall, Tokens.Error, FontWeight.SemiBold),
        };
        var active = Ui.Text("Release to cancel", Tokens.TextSmall, Tokens.Error, FontWeight.SemiBold);
        active.IsVisible = false;
        active.HorizontalAlignment = HorizontalAlignment.Center;
        active.VerticalAlignment = VerticalAlignment.Center;
        return new Border
        {
            Width = CancelWidth, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Stretch, IsVisible = false,
            CornerRadius = new CornerRadius(0, Tokens.RadiusM, Tokens.RadiusM, 0), IsHitTestVisible = false, Name = "CancelStrip",
            Child = new Panel { Children = { resting, active } },
        };
    }

    // Why a push won't go further, over the bottom of the graph: a banner would move the graph under the pointer.
    private readonly Border _hint = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(Tokens.SpaceS),
        Padding = new Thickness(Tokens.SpaceS, Tokens.SpaceXs), CornerRadius = new CornerRadius(Tokens.RadiusM), BorderThickness = new Thickness(1),
        IsVisible = false, IsHitTestVisible = false, MaxWidth = 380, Name = "PushHint",
        Child = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = Tokens.TextSmall },
    };

    private void Hint(string? text)
    {
        _hint.IsVisible = text is not null;
        if (text is not null)
        {
            ((TextBlock)_hint.Child!).Text = text;
            _hint.Token(Border.BackgroundProperty, Tokens.Surface);
            _hint.Token(Border.BorderBrushProperty, Tokens.Error);
            ((TextBlock)_hint.Child!).Token(TextBlock.ForegroundProperty, Tokens.Text);
        }
    }

    private void ShowCancel()
    {
        var active = _push?.Cancelling == true;
        _cancel.IsVisible = _push is not null;
        _cancel.Width = active ? 150 : CancelWidth;
        var parts = ((Panel)_cancel.Child!).Children;
        parts[0].IsVisible = !active;
        parts[1].IsVisible = active;
        _cancel.Token(Border.BackgroundProperty, active ? Tokens.Tint(Tokens.Error) : Tokens.Faint(Tokens.Error));
    }

    /// <summary>Where a row is drawn: its place, moved by any slide still running.</summary>
    private static double Top(Control view) => Y(view) + ((view.RenderTransform as TranslateTransform)?.Y ?? 0);

    private static void Slide(Control view, double from)
    {
        var t = new TranslateTransform(0, from);
        view.RenderTransform = t;
        t.Transitions =
        [
            new Avalonia.Animation.DoubleTransition
            {
                Property = TranslateTransform.YProperty,
                Duration = TimeSpan.FromMilliseconds(Math.Min(260, 110 + Math.Abs(from) * 0.4)),
                Easing = new Avalonia.Animation.Easings.CubicEaseOut(),
            },
        ];
        t.Y = 0;
    }

    /// <summary>The highlight for a row while pushing, if any: red for the row in the way, amber for a node whose input
    /// would change, else how it's related to the node pushed.</summary>
    private void Highlight(Border border, NodeId id)
    {
        if (_push is not { } p)
        {
            return;
        }

        if (_dragRun.Contains(id))
        {
            // The run held lifts as one card: what's joined to it, each working on the one before, goes where it goes.
            border.Token(Border.BackgroundProperty, Tokens.Selected);
            border.ZIndex = 10;
            _carried.Add(border);
            if (id == p.Node)
            {
                border.BoxShadow = BoxShadows.Parse("0 4 12 0 #40000000");
                _marker = new Border { Width = 2, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0), CornerRadius = new CornerRadius(1) };
                ((Panel)border.Child!).Children.Add(_marker);
            }

            return;
        }

        var tint =
            _wallRun.Contains(id) ? Tokens.Tint(Tokens.Error)
            : p.Opening == id ? Tokens.Tint(Tokens.Joined)
            : p.Changed.Contains(id) ? Tokens.Tint(Tokens.Warning)
            : p.Related.TryGetValue(id, out var r) ? r switch
            {
                Relation.JoinedDirect => Tokens.Tint(Tokens.Joined),
                Relation.JoinedIndirect => Tokens.Faint(Tokens.Joined),
                Relation.UsesDirect => Tokens.Tint(Tokens.Uses),
                Relation.UsesIndirect => Tokens.Faint(Tokens.Uses),
                Relation.UsedByDirect => Tokens.Tint(Tokens.UsedBy),
                _ => Tokens.Faint(Tokens.UsedBy),
            }
            : null;
        if (tint is not null)
        {
            border.Token(Border.BackgroundProperty, tint);
            border.Tag = tint; // for tests: which highlight the row shows
        }
    }

    private void DragMoved(PointerEventArgs e)
    {
        if (_press is not { } press || !e.GetCurrentPoint(_nodes).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var at = e.GetPosition(_nodes);
        if (_push is null)
        {
            if (Math.Abs(at.Y - press.Start.Y) < StartDrag || !_views.TryGetValue(press.Node, out var view))
            {
                return;
            }

            var s = _store.State;
            _pending = null; // a drag, not a click: the selection stays as it is
            // One of several selected grabbed: they all go, each with its run (or, Ctrl+Shift, as they are), gathered round
            // the row grabbed first where they aren't side by side (D2, "Several selected"). Where they can't be gathered,
            // nothing moves, and why is said where the push's hint is.
            var several = SelectionHeld(s, press.Node);
            var selection = several is null ? NodeSelection.Of(press.Node) : NodeSelection.Of(press.Node, s.Selection.Anchor, s.Selection.Nodes);
            var start = s;
            var runs = several?.Runs ?? Moves.Run(s.Graph, press.Node);
            if (several is { } held)
            {
                if (Gathered(s, press.Node, held.Runs, selection) is not { } gathered)
                {
                    _press = null;
                    return; // why is in the hint
                }

                (start, runs) = gathered;
            }

            _push = new Push
            {
                Node = press.Node, Start = start, Origin = s, Preview = start, HeadingFrom = press.Start.Y, Grab = press.Start.Y - Y(view),
                Related = Relations.Of(s.Graph, press.Node), Held = runs, Alone = several?.Alone ?? [press.Node],
                SelectedRuns = several?.Runs ?? [press.Node], SelectedAlone = several?.Alone ?? [press.Node], Selection = selection,
            };
            e.Pointer.Capture(_nodes);
            _tick = new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(16), Avalonia.Threading.DispatcherPriority.Normal, (_, _) => Tick());
            _tick.Start();
            _compensate = true; // long runs fold as the drag starts
            Legend();
            Rebuild();
        }

        var p = _push;
        if (Math.Abs(at.Y - p.HeadingFrom) >= 2)
        {
            (p.Heading, p.HeadingFrom) = (Math.Sign(at.Y - p.HeadingFrom), at.Y);
        }

        p.Pointer = at;
        p.Viewport = e.GetPosition(_scroll);
        Hold(e.KeyModifiers, evaluate: false);

        var cancelling = at.X < CancelWidth;
        if (cancelling != p.Cancelling)
        {
            // Onto the strip, everything slides back to where it was; off it, back to where the push had got to.
            (p.Cancelling, p.Opening, p.Wall, p.Up, p.Down) = (cancelling, null, null, null, null);
            _animate = true;
            Rebuild();
        }

        ShowCancel();
        Evaluate();
    }

    /// <summary>
    /// The keys held while dragging (owner, 18 November 2026; F4 of docs/format-4.md): none, the whole run is lifted and
    /// moves plainly (owner, 20 November 2026). Shift, the node alone is lifted out of its run and spliced, what would
    /// take a different input shown amber and asked about on release; where it can't be (a node with no base, or nothing
    /// there for it to work on) it stops, red. Ctrl+Shift (Cmd+Shift), the node alone moves plainly, as it is, nothing
    /// re-linked (the review of #186). The preview is worked out again from where the drag began, to where the node is
    /// now, in the new way. Called by the head as the keys change too, so it shows at once, not at the next movement.
    /// </summary>
    public void Hold(KeyModifiers keys, bool evaluate = true)
    {
        var shift = keys.HasFlag(KeyModifiers.Shift);
        var ctrl = keys.HasFlag(KeyModifiers.Control) || keys.HasFlag(KeyModifiers.Meta);
        var mode = !shift ? MoveMode.Run : ctrl ? MoveMode.Carry : MoveMode.Splice;
        // Several held can't be spliced (a splice takes one node out of its chain): Shift alone leaves them as they were.
        if (_push is { Several: true } && mode == MoveMode.Splice)
        {
            mode = MoveMode.Run;
        }

        if (_push is not { } p || mode == p.Mode)
        {
            return;
        }

        var was = p.Mode;
        (p.Mode, p.Up, p.Down, p.Wall) = (mode, null, null, null);
        // Several held the other way (with their runs, or as they are) are gathered again from where the drag began.
        var start = p.Start;
        if (p.Several)
        {
            // What the new way holds: the selection with its runs, or as it is, gathered from where the drag began; where
            // that can't be, the drag holds what it held, from where it began, and the hint says why.
            var wanted = mode == MoveMode.Run ? p.SelectedRuns : p.SelectedAlone;
            if (Gathered(p.Origin, p.Node, wanted, p.Selection) is var (again0, held0))
            {
                start = again0;
                if (mode == MoveMode.Run)
                {
                    p.Held = held0;
                }
                else
                {
                    p.Alone = held0;
                }
            }
        }

        if (!ReferenceEquals(p.Preview.Graph, p.Start.Graph) || !ReferenceEquals(start.Graph, p.Start.Graph))
        {
            var from = p.Start;
            p.Start = start;
            // The steps taken were the other way's: retracing them would mix the two.
            p.Steps.Clear();
            // Where the node is now, past the rest of its run if that was held with it: alone, it goes where the run ended.
            var skip = was == MoveMode.Run ? p.Held : was == MoveMode.Carry && p.Several ? p.Alone : null;
            var again = ReferenceEquals(p.Preview.Graph, from.Graph) ? new MoveOutcome(start, null, [])
                : Moves.Into(start, p.Node, Moves.SlotOf(start.Graph, p.Node, p.Preview.Graph, skip), mode, p.HeldFor(mode));
            p.Preview = (again.Moved ? again.State : start) with { Expanded = Opened(p), Selection = p.Selection };
            p.Changed = Moves.Changed(p.Origin.Graph, p.Preview.Graph).ToHashSet();
            _animate = true;
        }

        Legend();
        if (evaluate)
        {
            Rebuild();
            Evaluate();
        }
    }

    /// <summary>Takes a step if the pointer has pushed far enough, then puts the dragged row under the pointer.</summary>
    private void Evaluate(int depth = 0)
    {
        if (_push is not { } p || !_views.TryGetValue(p.Node, out var view))
        {
            return;
        }

        if (p.Cancelling)
        {
            Hint(null);
            PlaceDragged();
            return;
        }

        var into = p.Pointer.X >= _nodes.Bounds.Width - OutputWidth;
        if (p.Into != into || p.Up is null || p.Down is null)
        {
            (p.Into, p.Up, p.Down) = (into, Next(p, -1, into, p.Mode), Next(p, 1, into, p.Mode));
        }

        var shift = p.Pointer.Y - p.Grab - Y(view) + p.Bias;
        var c = shift < 0 ? p.Up : p.Down;
        var far = Math.Abs(shift) > Threshold(c);

        // Spring-loaded: pushing into a collapsed node opens it after a pause.
        var opening = c.Open is { } o && Math.Abs(shift) > ResistBase ? o : (NodeId?)null;
        if (opening != p.Opening)
        {
            (p.Opening, p.OpeningSince) = (opening, DateTime.UtcNow);
            Rebuild();
            return;
        }

        if (far && c.To is { } next && depth < 20)
        {
            if (c.Back)
            {
                p.Steps.RemoveAt(p.Steps.Count - 1);
            }
            else
            {
                p.Steps.Add((p.Preview, shift < 0 ? -1 : 1));
            }

            Step(p, next);
            CloseBehind(p);
            Evaluate(depth + 1);
            return;
        }

        var wall = far ? c.Wall : null;
        if (wall != p.Wall)
        {
            p.Wall = wall;
            Rebuild();
        }

        Hint(far ? c.Refused : null);

        PlaceDragged();
    }

    private void Step(Push p, AppState next)
    {
        // Whatever the node is inside stays open (retracing can take it back into a node closed behind it).
        p.Opened.UnionWith(Owners(next.Graph, p.Node).Where(o => !p.Start.Expanded.Contains(o)));
        p.Preview = next with { Expanded = Opened(p), Selection = p.Selection };
        (p.Up, p.Down, p.Wall) = (null, null, null);
        p.Changed = Moves.Changed(p.Origin.Graph, p.Preview.Graph).ToHashSet();
        _animate = true;
        Rebuild();
    }

    private static HashSet<NodeId> Opened(Push p) => [.. p.Start.Expanded, .. p.Opened];

    private static IEnumerable<NodeId> Owners(Graph graph, NodeId id) => graph.Find(id)?.Owners.Select(o => o.Owner.Id) ?? [];

    /// <summary>Closes again a node the push opened, once the push has gone past it rather than in (release-0.2.0.md).
    /// The rows it hid go, so the held row is kept under the pointer.</summary>
    private void CloseBehind(Push p)
    {
        var owners = Owners(p.Preview.Graph, p.Node).ToHashSet();
        if (p.Opened.RemoveWhere(o => !owners.Contains(o)) > 0)
        {
            _compensate = true;
            Step(p, p.Preview);
        }
    }

    private static double Threshold(Candidate? c) => c is null ? ResistBase : c.Run / 2 + ResistBase + ResistPerRow * c.Rows;

    /// <summary>Puts the dragged row under the pointer: freely at first, then with a little give as it pushes against
    /// the run in the way; and the pointer's place from left to right marked in it.</summary>
    private void PlaceDragged()
    {
        if (_push is not { } p || !_views.TryGetValue(p.Node, out var view))
        {
            return;
        }

        var shift = p.Pointer.Y - p.Grab - Y(view) + p.Bias;
        var half = Threshold(shift < 0 ? p.Up : p.Down) / 2;
        var shown = Math.Abs(shift) <= half ? shift : Math.Sign(shift) * (half + half * Math.Tanh((Math.Abs(shift) - half) / half));
        foreach (var carried in _carried)
        {
            carried.RenderTransform = new TranslateTransform(0, shown);
        }
        if (_marker is not null)
        {
            var into = p.Pointer.X >= _nodes.Bounds.Width - OutputWidth;
            _marker.Margin = new Thickness(Math.Clamp(p.Pointer.X - view.Bounds.X - view.Padding.Left, 0, Math.Max(0, view.Bounds.Width - 12)), 0, 0, 0);
            _marker.Token(Border.BackgroundProperty, into ? Tokens.Accent : Tokens.Muted);
        }
    }

    /// <summary>The next step up (−1) or down (+1) from the preview: past the nearest run in the way (carrying or alone),
    /// into a node with blocks if the pointer is on the right, or out of the block at its end.</summary>
    private Candidate Next(Push p, int by, bool into, MoveMode mode)
    {
        var s = p.Preview;
        var id = p.Node;
        if (s.Graph.Find(id) is not { } place)
        {
            return new Candidate(null, 0, 0, null, null, null);
        }

        // Pushing back the way it came retraces the last step, putting back what it collected or pushed along.
        if (p.Steps.Count > 0 && p.Steps[^1].By == -by)
        {
            return Make(s, p.Steps[^1].Before, id) with { Back = true };
        }

        if (mode == MoveMode.Splice)
        {
            return SpliceNext(p, place, by, into);
        }

        var step = Moves.Step(s, id, by, mode, p.HeldFor(mode));
        if (step.Moved && step.State.Graph.Find(id) is { } after)
        {
            // The nearest sibling passed: into it if it has blocks and is open, its contents in view (owner, 18 November
            // 2026); a collapsed one only if the pointer is on the right, opening it after a pause.
            var index = after.Nodes.Select((n, i) => (n.Id, i)).ToDictionary(e => e.Id, e => e.i);
            var passed = place.Nodes.Select((n, i) => (n, i))
                .Where(e => e.n.Id != id && (by < 0 ? e.i < place.Index && index[e.n.Id] > after.Index : e.i > place.Index && index[e.n.Id] < after.Index))
                .Select(e => e.n).ToList();
            var near = by < 0 ? passed[^1] : passed[0];
            if (near.Blocks.Count > 0 && (into || s.Expanded.Contains(near.Id)))
            {
                if (!s.Expanded.Contains(near.Id))
                {
                    return new Candidate(null, 0, 0, null, null, near.Id);
                }

                var block = by < 0 ? near.Blocks[^1] : near.Blocks[0];
                var inside = Moves.Into(s, id, new Slot(near.Id, block.Name, by < 0 ? block.Nodes.Count : 0), mode, p.HeldFor(mode));
                return inside.Moved ? Make(s, inside.State, id) : new Candidate(null, 0, 0, inside.Refused, near.Id, null);
            }

            return Make(s, step.State, id);
        }

        // At the end of its block (or stopped by what it can't leave behind): out of the block, past the node holding it.
        // The edge is the run's, where the run is held: its head at the top, its tail at the bottom.
        var held = place.Nodes.Select((n, i) => (n.Id, i)).Where(e => p.HeldFor(mode).Contains(e.Id)).Select(e => e.i).ToList();
        var edge = by < 0 ? held.Min() == 0 : held.Max() == place.Nodes.Count - 1;
        if (place.Owners.Count > 0)
        {
            var outer = s.Graph.Find(place.Owners[^1].Owner.Id)!;
            var at = outer.Index + (by > 0 ? 1 : 0);
            var slot = outer.Owners.Count > 0 ? new Slot(outer.Owners[^1].Owner.Id, outer.Owners[^1].Block, at) : new Slot(null, null, at);
            var exit = Moves.Into(s, id, slot, mode, p.HeldFor(mode));
            if (exit.Moved)
            {
                return Make(s, exit.State, id);
            }

            return new Candidate(null, 0, 0, edge ? exit.Refused : step.Refused, Beyond(s, p.HeldFor(mode), by), null);
        }

        return edge ? new Candidate(null, 0, 0, null, null, null) : new Candidate(null, 0, 0, step.Refused, Beyond(s, p.HeldFor(mode), by), null);
    }

    /// <summary>
    /// The next place a spliced node goes, one up or down as the list shows it (past a sibling, into an open node with
    /// blocks, or out past its block's owner), and the splice there worked out from where the drag began: a splice is
    /// never made on top of another, since handing on twice needn't be handing on once.
    /// </summary>
    private Candidate SpliceNext(Push p, NodePlace place, int by, bool into)
    {
        var s = p.Preview;
        var id = p.Node;
        var (owner, block) = place.Owners.Count > 0 ? (place.Owners[^1].Owner.Id, place.Owners[^1].Block) : ((NodeId?)null, (string?)null);
        Slot slot;
        var k = place.Index + by;
        if (k >= 0 && k < place.Nodes.Count)
        {
            var near = place.Nodes[k];
            if (near.Blocks.Count > 0 && (into || s.Expanded.Contains(near.Id)))
            {
                if (!s.Expanded.Contains(near.Id))
                {
                    return new Candidate(null, 0, 0, null, null, near.Id);
                }

                var inside = by < 0 ? near.Blocks[^1] : near.Blocks[0];
                slot = new Slot(near.Id, inside.Name, by < 0 ? inside.Nodes.Count : 0);
            }
            else
            {
                slot = new Slot(owner, block, by < 0 ? k : k + 1);
            }
        }
        else if (owner is { } o)
        {
            var outer = s.Graph.Find(o)!;
            var at = outer.Index + (by > 0 ? 1 : 0);
            slot = outer.Owners.Count > 0 ? new Slot(outer.Owners[^1].Owner.Id, outer.Owners[^1].Block, at) : new Slot(null, null, at);
        }
        else
        {
            return new Candidate(null, 0, 0, null, null, null);
        }

        // The slot as the preview has it, then the node it lands before, which the start has too.
        var there = slot.Owner is { } so ? s.Graph[so].Block(slot.Block!)!.Nodes : place.Function is { } f ? s.Graph.Function(f.Id)!.Body : s.Graph.Nodes;
        var before = there.Skip(slot.Index).FirstOrDefault(n => n.Id != id)?.Id;
        var spliced = Moves.Splice(p.Start, id, slot.Owner, slot.Block, before, "there");
        return spliced.Moved ? Make(s, spliced.State, id) : new Candidate(null, 0, 0, spliced.Refused, Neighbour(s, id, by), null);
    }

    /// <summary>A step's preview, with how far the rows it passes reach, as drawn now.</summary>
    private Candidate Make(AppState from, AppState to, NodeId id)
    {
        to = to with { Expanded = from.Expanded };
        var was = Tree.Showing(from).Select(n => n.Id).ToList();
        var now = Tree.Showing(to).Select(n => n.Id).ToList();
        var (i, j) = (was.IndexOf(id), now.IndexOf(id));
        var passed = was.Where((n, k) => n != id && now.IndexOf(n) is var m && m >= 0 && (k < i) != (m < j)).ToList();
        var run = passed.Sum(n => _views.TryGetValue(n, out var v) ? v.Bounds.Height + 1 : 0);
        return new Candidate(to, run, passed.Count, null, null, null);
    }

    /// <summary>The row in the way of what is held, as the list shows it: the row just above the first held, or just
    /// below the last and anything shown inside it. Taken beside the row grabbed, a run held by its middle or tail would
    /// mark its own head as in the way, and leave what is really in the way unmarked (the review of #186).</summary>
    private static NodeId? Beyond(AppState s, IReadOnlyCollection<NodeId> held, int by)
    {
        var shown = Tree.Showing(s).Select(n => n.Id).ToList();
        var mine = shown.Select((n, i) => (n, i))
            .Where(e => held.Contains(e.n) || s.Graph.Find(e.n)?.Owners.Any(o => held.Contains(o.Owner.Id)) == true)
            .Select(e => e.i).ToList();
        if (mine.Count == 0)
        {
            return null;
        }

        var k = by < 0 ? mine.Min() - 1 : mine.Max() + 1;
        return k >= 0 && k < shown.Count ? shown[k] : null;
    }

    private static NodeId? Neighbour(AppState s, NodeId id, int by)
    {
        var shown = Tree.Showing(s).Select(n => n.Id).ToList();
        var k = shown.IndexOf(id) + by;
        return k >= 0 && k < shown.Count ? shown[k] : null;
    }

    /// <summary>Scrolls while the pointer is near the top or bottom, and opens a collapsed node pushed into long enough.</summary>
    private void Tick()
    {
        if (_push is not { } p)
        {
            return;
        }

        // Scrolls when the pointer nears the top or bottom, or when what's held does, with fewer than two free rows
        // beyond it in view (release-0.2.0.md), so there's always something in sight to push past. The second only the
        // way the pointer is going, or picking up a node near the top would set the graph scrolling.
        var vp = p.Viewport;
        var height = _scroll.Bounds.Height;
        var (top, bottom) = (vp.Y, vp.Y);
        if (Held() is { } held)
        {
            var lead = 2 * (held.Row + 1);
            top = Math.Min(top, p.Heading < 0 ? held.Top - lead : top);
            bottom = Math.Max(bottom, p.Heading > 0 ? held.Bottom + lead : bottom);
        }

        var speed = top < EdgeBand ? -(EdgeBand - top) / EdgeBand : bottom > height - EdgeBand ? (bottom - (height - EdgeBand)) / EdgeBand : 0;
        var max = Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height);
        if (speed != 0 && (speed < 0 ? _scroll.Offset.Y > 0 : _scroll.Offset.Y < max))
        {
            _scroll.Offset = new Vector(_scroll.Offset.X, Math.Clamp(_scroll.Offset.Y + Math.Clamp(speed, -1, 1) * EdgeSpeed, 0, max));
            _scroll.UpdateLayout();
            if (_scroll.TranslatePoint(vp, _nodes) is { } content)
            {
                p.Pointer = content;
            }

            Evaluate();
        }

        if (p.Opening is { } open && DateTime.UtcNow - p.OpeningSince >= OpenAfter)
        {
            p.Opened.Add(open);
            p.Opening = null;
            _compensate = true; // what opens above mustn't count as a push
            Step(p, p.Preview);
            Evaluate();
        }
    }

    /// <summary>Where the rows held are drawn, in the scroll viewer, and the height of a row.</summary>
    private (double Top, double Bottom, double Row)? Held()
    {
        if (_push is not { } p || !_views.TryGetValue(p.Node, out var view))
        {
            return null;
        }

        var (top, bottom) = (double.MaxValue, double.MinValue);
        foreach (var row in _carried)
        {
            if (row.TranslatePoint(default, _scroll) is { } at)
            {
                (top, bottom) = (Math.Min(top, at.Y), Math.Max(bottom, at.Y + row.Bounds.Height));
            }
        }

        return top <= bottom ? (top, bottom, view.Bounds.Height) : null;
    }

    private void DragReleased(PointerReleasedEventArgs e)
    {
        _press = null;
        if (_push is not { } p)
        {
            Clicked(); // a press let go without a drag: a click
            return;
        }

        EndPush();
        e.Pointer.Capture(null);
        var graph = p.Cancelling ? p.Origin.Graph : p.Preview.Graph;
        _animate = true;
        if (ReferenceEquals(graph, p.Origin.Graph))
        {
            Rebuild();
            return;
        }

        // Shown as dropped while the head asks (if it must), then from the store.
        _holding = p.Preview;
        Rebuild();
        if (Pushed is { } pushed)
        {
            Ui.Observe(Finish(pushed(Drop)));
        }

        // A node it was pushed into stays open, so it's seen where it went; any other opened while pushing closes. The
        // drop is the preview's graph, so if the graph was edited while dragging (an assistant's edit, say), dropping
        // would undo that edit: that's refused, saying so (wrong must be loud). A fill is not an edit (it gives a
        // selector what it was owed, and counts no edit): the drag goes on, and the preview, made before the fill, is
        // given what was paid before it is dropped, so the drop takes nothing back.
        MoveOutcome Drop(AppState s)
        {
            if (s.Edits != p.Origin.Edits)
            {
                return new MoveOutcome(s, "The graph changed while you were dragging, so nothing moved. Drag it again.", []);
            }

            // One move from where the drag began to where it was let go, with one account and one question.
            var outcome = Moves.Dropped(s, p.Node, _store.Filled(graph), p.Mode, p.HeldFor(p.Mode));
            // Several moved stay selected, as they were.
            outcome = outcome.Moved && p.Several ? outcome with { State = outcome.State with { Selection = Selecting.Kept(outcome.State.Graph, s.Selection, s.Editing, () => p.Node) } } : outcome;
            var opened = Owners(graph, p.Node).Where(p.Opened.Contains).ToList();
            return opened.Count > 0 && outcome.Moved
                ? outcome with { State = outcome.State with { Expanded = new HashSet<NodeId>([.. outcome.State.Expanded, .. opened]) } }
                : outcome;
        }
    }

    private async Task Finish(Task done)
    {
        try
        {
            await done;
        }
        finally
        {
            // Whatever became of the move (a fault in it is said by the net), the panel never goes on holding the drop.
            _holding = null;
            _animate = true;
            Rebuild();
        }
    }

    /// <summary>Stops a drag (Esc), everything sliding back to where it was.</summary>
    public void CancelDrag()
    {
        if (_push is null)
        {
            return;
        }

        EndPush();
        _press = null;
        _pending = null;
        _animate = true;
        Rebuild();
    }

    private void EndPush()
    {
        _tick?.Stop();
        _tick = null;
        _push = null;
        _marker = null;
        ShowCancel();
        Legend();
        Hint(null);
    }
}
