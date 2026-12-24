using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The selected node's handles in the view (the roadmap's phase 3, "handles and placement, on one pattern for every
/// tool"; C15 and C17, proposed): drawn where each parameter declares (<see cref="Parameter.Grips"/>), dragged with the
/// model following, snapped to round figures, typed into after Tab or a figure, nudged by the arrows, and written as one
/// edit when let go. While a handle is held, what the view shows is worked out beside the state (<see cref="AppStore.Preview"/>),
/// never in it: the store isn't held or made to wait, Esc puts nothing back because nothing was changed, and a change to
/// the document meanwhile ends the drag, saying so.
/// </summary>
public sealed partial class ModelView
{
    // The selected node's handles as last worked out, and the one the keys act on (pressed, dragged or typed into).
    private IReadOnlyList<Handle> _handles = [];
    private string? _activeHandle;

    // The node whose arrows to add a Move were asked for ("Move in the view"), until another is selected or Esc.
    private NodeId? _moveOffered;
    private NodeId? _activeNode;

    /// <summary>Whether a handle is the keys' (pressed or dragged, and not let go).</summary>
    public bool HasActiveHandle => _activeHandle is not null || _moveOffered is not null || _askedFor is not null;

    // A handle shown only when asked for (a Hole's Depth: Grip.Asked), asked for on this node: until another node is
    // selected or Esc.
    private (NodeId Node, string Parameter)? _askedFor;

    /// <summary>
    /// Shows a handle that is shown only when asked for (a Hole's Depth, which lies inside the part wherever it is seen)
    /// and opens the box to type it: the palette's, the menu's and the inspector's "Change … in the view". Esc, or another
    /// node selected, puts it away. False where the node has no such handle now.
    /// </summary>
    public bool AskHandle(NodeId node, string parameter)
    {
        if (_store.State.Selected != node || Handles.Unavailable(_store.State) is not null)
        {
            return false;
        }

        _askedFor = (node, parameter);
        ShowHandles();
        FocusView();
        return _handles.FirstOrDefault(h => h.Node == node && h.Parameter.Name == parameter && h.Adds is null) is { } handle && TypeHandle(handle.Id);
    }

    // A drag in progress: the handle, the state it began from, the figure it is at (in the handle's unit), and what the
    // view shows meanwhile (the state letting go would make, with the results worked out so far).
    private sealed class HandleDrag(Handle handle, AppState from)
    {
        public Handle Handle { get; } = handle;
        public AppState From { get; } = from;
        public decimal? Typed { get; set; }
        public decimal? Wanted { get; set; }
        public AppState? Shown { get; set; }
        public decimal? ShownTyped { get; set; }

        /// <summary>A square's second figure, beside each of the three above.</summary>
        public decimal? Typed2 { get; set; }
        public decimal? Wanted2 { get; set; }
        public decimal? ShownTyped2 { get; set; }
        public string? Refused { get; set; }

        /// <summary>The named position the drag is snapped to ("centred"), said at the handle; null where none.</summary>
        public string? Named { get; set; }
        public bool Settled { get; set; }
        public CancellationTokenSource? Running { get; set; }
        public bool Busy { get; set; }
    }

    private HandleDrag? _handleDrag;

    // A handle's value just written: until the node is shown again, the view keeps its scene rather than empty it.
    private bool _handleCommitted;
    private Task _handlePreview = Task.CompletedTask;

    /// <summary>Finishes when what a drag shows has been worked out as far as it goes (for tests, as <see cref="Shown"/>).</summary>
    public Task HandlePreview => _handlePreview;

    /// <summary>The state the view draws: the store's, or, while a handle is dragged, what letting go would make.</summary>
    private AppState Viewed => _handleDrag?.Shown ?? _store.State;

    /// <summary>The selected node's handles, as the view has them (for the palette, the menu and tests).</summary>
    public IReadOnlyList<Handle> NodeHandles => _handles;

    /// <summary>The handle the keys act on now, if any: pressed, dragged or opened to type into.</summary>
    public Handle? ActiveHandle => _handles.FirstOrDefault(h => h.Id == _activeHandle);

    /// <summary>Whether a handle is being dragged.</summary>
    public bool DraggingHandle => _handleDrag is not null;

    /// <summary>What the view says about a drag that is not settled, for the status line; null otherwise.</summary>
    private string? HandleStatus
    {
        get
        {
            if (_handleDrag is not { } drag || drag.Typed is not { } typed)
            {
                return null;
            }

            var h = drag.Handle;
            var value = h.Unit.Show((double)typed) + (drag.Typed2 is { } second ? ", " + (h.SecondUnit ?? h.Unit).Show((double)second) : "");
            if (drag.Refused is { } why)
            {
                var good = drag.ShownTyped is { } shown ? h.Unit.Show((double)shown) + (drag.ShownTyped2 is { } shown2 ? ", " + (h.SecondUnit ?? h.Unit).Show((double)shown2) : "") : h.ShownNow;
                return $"{h.Name} {value} is refused: {why} Shown: the last shape that worked, at {good}; letting go writes {value} with its error, as typing it would";
            }

            // With one thread (the browser's single-threaded build) only the dragged step is worked out while it is held.
            if (!_store.PreviewsWhole)
            {
                return $"{h.Name} {value}: the step shown as it would be; the model after it is worked out when you let go (Esc leaves it as it was)";
            }

            return drag.Settled && drag.ShownTyped == typed && drag.ShownTyped2 == drag.Typed2 ? $"{h.Name} {value}: let go to keep it, Esc to leave it as it was"
                : $"{h.Name} {value}: still working out the model after it, shown as it stood";
        }
    }

    private void HandleEvents()
    {
        Session.Pressed += _ =>
        {
            // A press anywhere lets the keys' handle go; a press on a handle takes it again just after.
            if (_handleDrag is null)
            {
                _activeHandle = null;
            }
        };
        Session.GripPressed += (id, _) => Ui.Run(() => GripPressed(id));
        Session.GripDragged += (id, along, keys) => Ui.Run(() => GripDragged(id, along, keys));
        Session.GripDraggedInPlane += (id, along, across, keys) => Ui.Run(() => GripDraggedInPlane(id, along, across, keys));
        Session.GripReleased += (id, moved, keys) => Ui.Run(() => GripReleased(id, moved, keys));
        Session.GripHovered += _ => ShowHandles();
    }

    private void GripPressed(string id)
    {
        if (_handles.FirstOrDefault(h => h.Id == id) is not { } handle || handle.Unavailable is not null)
        {
            return;
        }

        CloseHandleEntry(apply: false);
        (_activeHandle, _activeNode) = (id, _store.State.Selected);
        _handleDrag = new HandleDrag(handle, _store.State);
        ShowHandles();
    }

    // Pixels to millimetres (or degrees round a ring) at the handle, for its snap.
    private double PerPixelAt(Handle handle)
    {
        var at = handle.Grip.At(handle.Value);
        var perPixel = Session.WorldPerPixel(new System.Numerics.Vector3((float)at.X, (float)at.Y, (float)at.Z) + HandlesMoved) * Session.Scale;
        return handle.Angle ? perPixel / Math.Max(handle.Grip.Radius, 1e-6) * 180 / Math.PI : perPixel * handle.Grip.Per;
    }

    // How far the shape the handles are of is drawn from where it is (focused on, in an exploded view): they go with it. A drag is read
    // from where its handle starts, so its figure is the model's all the same.
    private System.Numerics.Vector3 HandlesMoved => _shown is { IsWhole: false } shown ? Session.Scene.OffsetOf(shown.Node.Value) : System.Numerics.Vector3.Zero;

    private void GripDragged(string id, double along, Viewer.Modifiers keys)
    {
        if (_handleDrag is not { } drag || drag.Handle.Id != id)
        {
            return;
        }

        var handle = drag.Handle;
        var value = Handles.ValueAt(handle, along);
        // Alt held: no snap, as Alt draws exactly where you click in sketch mode (C15). A named position the grip offers
        // ("centred") wins over the round figures where it is within half a step.
        var step = Handles.Step(handle, PerPixelAt(handle));
        var (typed, named) = Handles.Dragged(handle, value, step, exact: keys.HasFlag(Viewer.Modifiers.Alt));
        if (typed == drag.Typed)
        {
            return;
        }

        drag.Named = named?.Name;
        drag.Typed = typed;
        drag.Wanted = typed;
        ShowHandles();
        ShowStatus();
        if (!drag.Busy)
        {
            _handlePreview = PreviewHandle(drag);
        }
    }

    // A square dragged: both figures snapped (Alt: neither), each in its own unit by the same step on screen, and the model
    // following as for any handle.
    private void GripDraggedInPlane(string id, double along, double across, Viewer.Modifiers keys)
    {
        if (_handleDrag is not { } drag || drag.Handle.Id != id || !drag.Handle.Twofold)
        {
            return;
        }

        var handle = drag.Handle;
        var step = Handles.Step(handle, PerPixelAt(handle));
        var exact = keys.HasFlag(Viewer.Modifiers.Alt);
        var typed = exact ? Handles.Unsnapped(handle, along) : Handles.Snapped(handle, along, step);
        var typed2 = exact ? Handles.UnsnappedSecond(handle, across) : Handles.SnappedSecond(handle, across, step);
        if (typed == drag.Typed && typed2 == drag.Typed2)
        {
            return;
        }

        (drag.Typed, drag.Typed2, drag.Wanted, drag.Wanted2) = (typed, typed2, typed, typed2);
        ShowHandles();
        ShowStatus();
        if (!drag.Busy)
        {
            _handlePreview = PreviewHandle(drag);
        }
    }

    /// <summary>
    /// The model following a drag: the state letting go would make, worked out beside the store with its evaluator's cache,
    /// the newest figure only (figures that come while one is worked out are skipped, not queued). The dragged node's own
    /// result is shown as soon as it is in, the rest of the model marked as not settled until it is (C17: results kept
    /// from another preview are stale); a figure the node refuses keeps the last shape that worked, said.
    /// </summary>
    private async Task PreviewHandle(HandleDrag drag)
    {
        drag.Busy = true;
        try
        {
            while (drag.Wanted is { } typed && _handleDrag == drag)
            {
                var typed2 = drag.Wanted2;
                (drag.Wanted, drag.Wanted2) = (null, null);
                var after = Handles.Previewed(drag.From, _store.Registry, drag.Handle, typed, typed2);
                if (after.Selected is not { } node || ReferenceEquals(after.Graph, drag.From.Graph))
                {
                    continue;
                }

                drag.Running?.Cancel();
                var cancel = new CancellationTokenSource();
                drag.Running = cancel;
                var own = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var results = new System.Collections.Concurrent.ConcurrentDictionary<NodeId, Value>();
                // The dragged node's own; and for one in an assembly, that and the assemblies it may be in too, as a part is shown among the rest, never alone.
                var owners = after.Graph.Find(node)?.Owners ?? [];
                NodeId[] first = owners.Any(o => o.Owner.Operation == Flow.Assembly)
                    ? [node, .. owners.Select(o => o.Owner.Id), .. after.Graph.Nodes.Where(n => n.Operation == Flow.Assembly).Select(n => n.Id)] : [node];
                var selections = new System.Collections.Concurrent.ConcurrentDictionary<SelectorPlace, Value>();
                var run = _store.Preview(after.Graph, cancel.Token, r =>
                {
                    results[r.Node] = r.Value;
                    if (first.All(results.ContainsKey))
                    {
                        own.TrySetResult();
                    }
                }, sel => selections[sel.Place] = sel.Value, upTo: node);
                await Task.WhenAny(own.Task, run).ConfigureAwait(true);
                if (_handleDrag != drag)
                {
                    cancel.Cancel();
                    return;
                }

                AppState Showing(bool settled) => after with
                {
                    Results = new Dictionary<NodeId, Value>(results), ResultsOf = after.Graph, Selections = new Dictionary<SelectorPlace, Value>(selections),
                    Stale = !settled || !_store.PreviewsWhole, Evaluating = !settled,
                };

                var mine = own.Task.IsCompleted || run.IsCompleted ? results.GetValueOrDefault(node) : null;
                if (mine is ErrorValue refused)
                {
                    drag.Refused = refused.In(_store.State.Graph.Settings.Length).Message;
                    ShowHandles();
                    ShowStatus();
                }
                else if (mine is not null)
                {
                    drag.Refused = null;
                    drag.Shown = Showing(settled: false);
                    drag.ShownTyped = typed;
                    drag.ShownTyped2 = typed2;
                    drag.Settled = false;
                    Update();
                }

                if (drag.Wanted is not null)
                {
                    continue; // a newer figure: this run's rest is let go as the next begins
                }

                // Nothing newer yet: let it settle, and show the whole model once it has.
                try
                {
                    await run.ConfigureAwait(true);
                }
                catch (OperationCanceledException)
                {
                    continue;
                }

                if (_handleDrag == drag && drag.Wanted is null && drag.Refused is null)
                {
                    drag.Shown = Showing(settled: true);
                    drag.Settled = true;
                    Update();
                }
            }
        }
        finally
        {
            drag.Busy = false;
        }
    }

    private void GripReleased(string id, bool moved, Viewer.Modifiers keys)
    {
        if (_handleDrag is not { } drag || drag.Handle.Id != id)
        {
            return;
        }

        EndHandleDrag();
        if (!moved || drag.Typed is not { } typed)
        {
            // A click on a handle: it is the keys' now (arrows nudge it, Tab or a figure types it), said once.
            var told = drag.Handle.Twofold
                ? "the left and right arrow keys change its first figure by a step, up and down its second, Shift by ten, Tab types them in turn"
                : "the arrow keys change it by a step, Shift by ten, Tab types it";
            Announcer.Say(this, $"{drag.Handle.Name}, {drag.Handle.ShownNow}: {told}, Esc lets it go.");
            ShowHandles();
            return;
        }

        CommitHandle(drag.Handle, Handles.Written(drag.Handle, typed), drag.Typed2 is { } typed2 ? Handles.WrittenSecond(drag.Handle, typed2) : null);
    }

    // Writes a handle's value (a square's two) as one edit, and says what it came to, once. A handle that added a node
    // carries the triad over to it, so the next drag of any of its handles edits what was just added, never stacking a
    // second (a Move's arrows and squares; a Rotate's ring).
    private void CommitHandle(Handle handle, Argument value, Argument? second = null)
    {
        var before = _store.State.Edits;
        // Asked before the edit: the state's change selects the node added, which by itself would put the triad away.
        var triad = _moveOffered is not null && _moveOffered == _store.State.Selected;
        var keys = _activeHandle == handle.Id;
        _handleCommitted = true;
        _store.Dispatch(s => Handles.Commit(s, _store.Registry, handle, value, second));
        if (_store.State.Edits == before)
        {
            return;
        }

        var now = _store.State;
        var written = Expressions.Write(now.Graph, handle.Writes, value) + (second is null ? "" : ", " + Expressions.Write(now.Graph, handle.Writes, second));
        var label = Tree.Label(now.Graph, handle.Adds is null ? handle.Writes : now.Selected ?? handle.Node);
        // A ring's Rotate says the point it turns about as well as the angle and the axis (a figure: it stays there).
        var settings = now.Graph.Settings;
        var through = handle.Pivot is { } pivot ? $" through ({settings.ShowLength(pivot.X)}, {settings.ShowLength(pivot.Y)}, {settings.ShowLength(pivot.Z)})" : "";
        Announcer.Say(this, handle.Adds is not null
            ? $"Added {label}, {(handle.Angle ? "turning" : "moving")} {Tree.Label(now.Graph, handle.Node)} {written} {handle.Grip.Called}{through}."
            : $"{label}'s {(handle.Writes == handle.Node ? handle.Name : "value")} is {written}.");
        if (handle.Adds is not null && now.Selected is { } added)
        {
            // The keys go with it: to the handle of the node added that writes what this one did (a Move's By along X, in
            // XY; a Rotate's Angle), so the next nudge changes that node, as a drag would; and the triad goes with it.
            _activeHandle = null;
            if (triad)
            {
                _moveOffered = added;
            }

            if (keys)
            {
                (_activeHandle, _activeNode) = ($"{added.Value}/{handle.WritesParameter}{(handle.Grip.Part is { } part ? "." + part + handle.Grip.Second : "")}", added);
            }

            ShowHandles();
        }
    }

    // The drag over: its preview let go, so the view shows the store's state again.
    private void EndHandleDrag()
    {
        if (_handleDrag is { } drag)
        {
            drag.Running?.Cancel();
            _handleDrag = null;
            Update();
        }
    }

    /// <summary>Esc while a handle is dragged: let go of it, the model as it was (nothing was changed), said. True if a drag
    /// was in progress.</summary>
    public bool CancelHandleDrag()
    {
        if (_handleDrag is not { } drag)
        {
            return false;
        }

        Session.LetGoOfGrip();
        EndHandleDrag();
        Announcer.Say(this, $"{drag.Handle.Name} left as it was, {drag.Handle.ShownNow}.");
        return true;
    }

    /// <summary>Esc with a handle the keys' (or the arrows to move a solid asked for) and nothing dragged: let it go, and
    /// put the arrows away. True if there was one.</summary>
    public bool LetGoOfHandle()
    {
        if (_activeHandle is null && _moveOffered is null && _askedFor is null || _handleDrag is not null)
        {
            return false;
        }

        _activeHandle = null;
        _moveOffered = null;
        _askedFor = null;
        CloseHandleEntry(apply: false);
        ShowHandles();
        return true;
    }

    // A change to the store while a handle is held: an edit (an assistant's, a reload, an undo) ends the drag, said, as
    // what it would let go into is gone; anything else (a selection the drag made, a fill) leaves it.
    private void KeepHandleDragTrue()
    {
        if (_handleDrag is { } drag && (_store.State.Edits != drag.From.Edits || _store.State.Selected != drag.From.Selected || _store.State.Sketching is not null ||
                                        _store.State.Choosing is not null))
        {
            Session.LetGoOfGrip();
            drag.Running?.Cancel();
            _handleDrag = null;
            Said?.Invoke($"The drag on {drag.Handle.Name} ended: the document changed while it was held, so the drag changed nothing.");
        }
    }

    /// <summary>The selected node's handles worked out again and drawn (on each change to the state, and as one is hovered,
    /// held or typed into).</summary>
    private void ShowHandles()
    {
        if (_handleDrag is null)
        {
            if (_moveOffered is { } offered && _store.State.Selected != offered)
            {
                _moveOffered = null; // asked for one node: another selected puts the arrows away
            }

            if (_askedFor is { } asked && _store.State.Selected != asked.Node)
            {
                _askedFor = null;
            }

            _handles = Handles.For(_store.State, _store.Registry, moving: _moveOffered is not null, asked: _askedFor?.Parameter);
            // The keys' handle is kept while its node is selected, through the working out after a nudge (when the node
            // has no handles to show for a moment); another node selected, or the handle gone, lets it go.
            if (_activeHandle is { } active && (_store.State.Selected != _activeNode || !_store.State.Evaluating && _handles.All(h => h.Id != active)))
            {
                _activeHandle = null;
            }
        }

        var drag = _handleDrag;
        var marks = new List<GripMark>();
        var triad = _moveOffered is not null && _moveOffered == _store.State.Selected;
        foreach (var h in _handles)
        {
            if (h.Unavailable is not null)
            {
                continue; // driven by something it can't write: not drawn, the view's words say what drives it
            }

            var held = drag?.Handle.Id == h.Id;
            var value = held && drag!.Typed is { } typed ? Handles.ValueOf(h, typed) : h.Value;
            var second = held && drag!.Typed2 is { } typed2 ? Handles.ValueOfSecond(h, typed2) : h.Second ?? 0;
            var g = h.Grip;
            static System.Numerics.Vector3 V(double x, double y, double z) => new((float)x, (float)y, (float)z);
            var shown = h.Twofold ? h.Shown(value, second) : h.Shown(value);
            // A ball's three rings each say which they are.
            if (h.Parameter.Name.StartsWith("turn-", StringComparison.Ordinal) && _handles.Count > 1)
            {
                shown = $"{h.Parameter.DisplayName.Replace(" shown at", "", StringComparison.Ordinal)} {shown}";
            }

            var label = h.Id == Session.GripHover && !held ? $"{shown} · {h.Does(_store.State.Graph)}" : shown;
            if (held && drag!.Named is { } name)
            {
                label = $"{label} · {name}";
            }

            var shape = h.Twofold ? GripShape.Square : h.Angle ? GripShape.Ring : GripShape.Arrow;
            marks.Add(new GripMark(h.Id, shape, V(g.From.X, g.From.Y, g.From.Z) + HandlesMoved, V(g.Way.X, g.Way.Y, g.Way.Z), (float)Handles.AlongAt(h, value))
            {
                Zero = V(g.Zero.X, g.Zero.Y, g.Zero.Z), Radius = (float)g.Radius, Label = label, Across = (float)second,
                Refused = held && drag!.Refused is not null, Active = h.Id == _activeHandle,
                // With the triad up, a ring stands clear of its arrows' heads and squares, or is put away (drop what overlaps).
                LeastRadius = triad && h.Angle ? ViewerSession.GripArrowsReach : 0,
                // Asked for (the triad, a Hole's Depth): taken with reach everywhere. Else, over the model, only on its own
                // drawn pixels (C17).
                Asked = triad || g.Asked,
            });
        }

        // In sketch mode the view's grips are nobody's: handles are worked out to none there.
        Session.Grips = marks;
        ShowHandleEntry();
    }

    // ----- Keys: arrows nudge the handle the keys act on; Tab or a figure types its value at the handle.

    // The text box a handle's value is typed into: a real one, out of sight in the view's bar, drawn by the viewer at the
    // handle (as sketch mode's is, C15), so it takes every key a text box takes.
    private TextBox? _handleEntry;
    private string? _handleEntryFor, _handleEntryProblem, _handleStarted;

    // The text the problem shown under the box is about: typing anything else clears it.
    private string? _handleEntryProblemText;

    // A square's figures are typed in turn: which is being typed (0, its first; 1, its second), and what is typed in each
    // (null: not touched, so its value as it is), kept until Enter writes them both or Esc drops them.
    private int _handleEntryPart;
    private readonly string?[] _handleEntryTexts = new string?[2];

    private TextBox HandleEntryBox()
    {
        var box = new TextBox
        {
            Name = "HandleEntry", Width = 1, Height = 1, MinWidth = 0, MinHeight = 0, Padding = new Avalonia.Thickness(0),
            BorderThickness = new Avalonia.Thickness(0), Opacity = 0, IsTabStop = false, AcceptsReturn = false, AcceptsTab = false,
            IsHitTestVisible = false, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
        Avalonia.Automation.AutomationProperties.SetName(box, "A value typed at a handle in the view");
        // A problem goes once what it was about is typed over: not when the box's text is set to that very text (a square's
        // Enter showing the figure that can't be read, whose change is said after the problem is set).
        box.TextChanged += (_, _) =>
        {
            if (box.Text != _handleEntryProblemText)
            {
                (_handleEntryProblem, _handleEntryProblemText) = (null, null);
            }

            ShowHandleEntry();
        };
        box.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.CaretIndexProperty || e.Property == TextBox.SelectionStartProperty || e.Property == TextBox.SelectionEndProperty)
            {
                ShowHandleEntry();
            }
        };
        box.LostFocus += (_, _) => CloseHandleEntry(apply: false, left: true);
        // The figure that opened the box is in it already: its text, following its key, isn't typed twice.
        box.AddHandler(InputElement.TextInputEvent, (_, e) =>
        {
            if (_handleStarted is { } started && e.Text == started)
            {
                e.Handled = true;
            }

            _handleStarted = null;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _handleEntry = box;
        return box;
    }

    /// <summary>Whether the keyboard's focus is in the box a handle's value is typed into.</summary>
    public bool HandleEntryFocused => _handleEntry?.IsFocused == true && _handleEntryFor is not null;

    /// <summary>Opens the box to type a handle's value at it (Tab, a figure, or the palette's "Change … in the view"), its
    /// text the value now, all of it selected, or the figure that opened it.</summary>
    public bool TypeHandle(string? id = null, string? started = null)
    {
        if ((id is null ? ActiveHandle : _handles.FirstOrDefault(h => h.Id == id)) is not { Unavailable: null } handle || _handleEntry is not { } box)
        {
            return false;
        }

        (_activeHandle, _activeNode) = (handle.Id, _store.State.Selected);
        _handleEntryFor = handle.Id;
        _handleEntryProblem = null;
        _handleStarted = started;
        (_handleEntryPart, _handleEntryTexts[0], _handleEntryTexts[1]) = (0, null, null);
        Avalonia.Automation.AutomationProperties.SetName(box, $"The value of {Tree.Label(_store.State.Graph, handle.Node)}'s {EntryName(handle)}");
        box.Text = started ?? Expressions.Exact(handle.Unit.FromValue(handle.Value));
        box.Focus();
        if (started is null)
        {
            box.SelectAll();
        }
        else
        {
            box.ClearSelection();
            box.CaretIndex = box.Text.Length;
        }

        ShowHandles();
        return true;
    }

    // What the box at a handle is called: the handle, and for a square which of its two figures is being typed.
    private string EntryName(Handle handle) =>
        handle.Twofold ? $"{handle.Name}, {(_handleEntryPart == 0 ? handle.Grip.Part : handle.Grip.Second)?.ToUpperInvariant()}" : handle.Name;

    // A square's figure as shown in its box before anything is typed: its value now, in its unit.
    private static string FigureShown(Handle handle, int part) =>
        Expressions.Exact(part == 0 ? handle.Unit.FromValue(handle.Value) : (handle.SecondUnit ?? handle.Unit).FromValue(handle.Second ?? 0));

    // Tab or Shift+Tab in a square's box: what is typed there kept, the box on to its other figure (two, so either way is
    // the other), that figure's text as it was left, all selected. False where the box isn't a square's.
    private bool OtherHandleFigure()
    {
        if (_handleEntryFor is not { } id || _handles.FirstOrDefault(h => h.Id == id) is not { Twofold: true } handle || _handleEntry is not { } box)
        {
            return false;
        }

        _handleEntryTexts[_handleEntryPart] = box.Text ?? "";
        (_handleEntryPart, _handleEntryProblem) = (1 - _handleEntryPart, null);
        Avalonia.Automation.AutomationProperties.SetName(box, $"The value of {Tree.Label(_store.State.Graph, handle.Node)}'s {EntryName(handle)}");
        box.Text = _handleEntryTexts[_handleEntryPart] ?? FigureShown(handle, _handleEntryPart);
        box.SelectAll();
        ShowHandleEntry();
        return true;
    }

    // Closes the box at a handle: with apply, what's typed is read and written (a square's two figures as one edit, the one
    // that can't be read shown with its problem, the box kept open); without, dropped. Left without Enter or Esc (the focus
    // gone elsewhere) with something typed, that it wasn't kept is said, never lost without a word.
    private void CloseHandleEntry(bool apply, bool left = false)
    {
        if (_handleEntryFor is not { } id)
        {
            return;
        }

        var handle = _handles.FirstOrDefault(h => h.Id == id);
        _handleEntryTexts[_handleEntryPart] = _handleEntry?.Text ?? "";
        if (apply && handle is not null)
        {
            var parts = handle.Twofold ? 2 : 1;
            var read = new Argument?[2];
            for (var part = 0; part < parts; part++)
            {
                var text = _handleEntryTexts[part] ?? FigureShown(handle, part);
                if (ReadHandle(handle, text) is var (argument, problem) && argument is null)
                {
                    // Shown in the box that can't be read.
                    if (part != _handleEntryPart)
                    {
                        OtherHandleFigure();
                    }

                    (_handleEntryProblem, _handleEntryProblemText) = (problem, text);
                    _handleEntry?.SelectAll(); // the figure that can't be read, ready to be typed over, in either box
                    ShowHandleEntry();
                    return; // kept open, the problem under it
                }

                read[part] = argument;
            }

            _handleEntryFor = null;
            CommitHandle(handle, read[0]!, handle.Twofold ? read[1] : null);
        }
        else if (left && handle is not null)
        {
            var typed = Enumerable.Range(0, handle.Twofold ? 2 : 1).Where(n => _handleEntryTexts[n] is { } t && t != FigureShown(handle, n)).Select(n => _handleEntryTexts[n]!).ToList();
            if (typed.Count > 0)
            {
                Said?.Invoke($"{handle.Name} left as it was: what was typed ({string.Join(", ", typed)}) wasn't kept, as the box was left without Enter.");
            }
        }

        (_handleEntryPart, _handleEntryTexts[0], _handleEntryTexts[1]) = (0, null, null);
        _handleEntryFor = null;
        _handleEntryProblem = null;
        if (_handleEntry?.IsFocused == true)
        {
            FocusView();
        }

        ShowHandleEntry();
    }

    // What's typed, read as the inspector reads it (Typing): a number, a name or a sum, with a unit or in the document's.
    private (Argument? Argument, string? Problem) ReadHandle(Handle handle, string text)
    {
        var s = _store.State;
        if (s.Graph.Find(handle.Writes)?.Node is not { } node)
        {
            return (null, "The node has gone.");
        }

        // A part of a vector is a length; an angle of a Rotate the triad adds an angle; else read as its parameter is.
        var parsed = handle.Grip.Part is not null ? Expressions.ParseField(s.Graph, node.Id, text, Dimension.Length)
            : handle.Adds is not null ? Expressions.ParseField(s.Graph, node.Id, text, handle.Angle ? Dimension.Angle : Dimension.Length)
            : _store.Registry.Find(node.Operation)?.Parameter(handle.WritesParameter) is { } p ? Typing.Read(s.Graph, node, p, text) : Expressions.ParseField(s.Graph, node.Id, text);
        return (parsed.Argument, parsed.Argument is null ? $"\"{text}\" can't be read: {parsed.Problem}" : null);
    }

    // The box drawn at the handle's tip while it is typed into: true if it is (sketch mode's box is then not drawn).
    private bool ShowHandleEntry()
    {
        if (_handleEntryFor is not { } id || _handles.FirstOrDefault(h => h.Id == id) is not { } handle || _handleEntry is not { } box)
        {
            if (_store.State.Sketching is null)
            {
                Session.Entry = null;
            }

            return false;
        }

        var at = handle.Twofold ? handle.Grip.At(handle.Value, handle.Second ?? 0) : handle.Grip.At(handle.Value);
        var selection = box.SelectionStart != box.SelectionEnd ? (box.SelectionStart, box.SelectionEnd) : ((int, int)?)null;
        var text = box.Text ?? "";
        Session.Entry = new EntryBox(new System.Numerics.Vector3((float)at.X, (float)at.Y, (float)at.Z), text, IsAll(selection, text))
        {
            Label = EntryName(handle), Suffix = SketchCommands.EditUnit(_store.State, text), Problem = LengthsSaid(_handleEntryProblem),
            Offset = new System.Numerics.Vector2(18, 22), Caret = box.CaretIndex, Selection = IsAll(selection, text) ? null : selection,
        };
        return true;
    }

    /// <summary>
    /// A key while the focus is in the box a handle's value is typed into: Enter keeps what's typed (one edit), Esc leaves
    /// it. False for every other key, which is the box's.
    /// </summary>
    public bool HandleEntryKey(KeyEventArgs e)
    {
        if (!HandleEntryFocused || Ui.Ctrl(e) || e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            return false;
        }

        switch (e.Key)
        {
            case Key.Enter:
                CloseHandleEntry(apply: true);
                return true;
            case Key.Escape:
                CloseHandleEntry(apply: false);
                return true;
            case Key.Tab:
                // A square's two figures, typed in turn, either way round; any other box keeps Tab's own meaning.
                return OtherHandleFigure();
            default:
                return false;
        }
    }

    /// <summary>
    /// A key where the view has the keys and a handle is the keys' (pressed or dragged): the arrows change it by its snap
    /// step at this zoom (Up and Right more, Down and Left less), Shift by ten steps, each press one edit; Tab, or a figure,
    /// a minus or a decimal point, opens the box to type it. False for any other key, and whenever no handle is the keys',
    /// so every key does what it always did until a handle is taken.
    /// </summary>
    public bool HandleKey(KeyEventArgs e)
    {
        if (_activeHandle is null || _handleDrag is not null || Ui.Ctrl(e) || e.KeyModifiers.HasFlag(KeyModifiers.Alt) || !_viewer.IsFocused)
        {
            return false;
        }

        if (ActiveHandle is not { Unavailable: null } handle)
        {
            // Its node is being worked out after the last nudge: the handle's keys wait, never falling through to the
            // graph (an arrow would select another node), and a key pressed meanwhile does nothing.
            return e.Key is Key.Up or Key.Right or Key.Down or Key.Left or Key.Tab;
        }

        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (e.Key is Key.Up or Key.Right or Key.Down or Key.Left)
        {
            var step = Handles.Step(handle, PerPixelAt(handle)) * (shift ? 10 : 1);
            var more = e.Key is Key.Up or Key.Right ? step : -step;
            if (handle.Twofold)
            {
                // A square: left and right its first figure, up and down its second, the other kept as it is.
                var first = Handles.Unsnapped(handle, handle.Value) + (e.Key is Key.Left or Key.Right ? more : 0);
                var second = Handles.UnsnappedSecond(handle, handle.Second ?? 0) + (e.Key is Key.Up or Key.Down ? more : 0);
                CommitHandle(handle, Handles.Written(handle, first), Handles.WrittenSecond(handle, second));
                return true;
            }

            var typed = Handles.Unsnapped(handle, handle.Value) + more;
            // At a limit it stops, and says so: past it the node would fail, and the handle with it.
            if (Handles.Past(handle, Handles.ValueOf(handle, typed)) is { } limit)
            {
                typed = (decimal)handle.Unit.FromValue(limit.Value);
                Announcer.Say(this, $"{handle.Name} is at {limit.Name}, {handle.Shown(limit.Value)}.");
                if (Handles.ValueOf(handle, typed) == handle.Value)
                {
                    return true;
                }
            }

            CommitHandle(handle, Handles.Written(handle, typed));
            return true;
        }

        if (e.Key == Key.Tab && !shift)
        {
            return TypeHandle();
        }

        if (!shift && Printable(e.KeySymbol) is { } typedKey && (char.IsDigit(typedKey[0]) || typedKey is "-" or "." or ","))
        {
            return TypeHandle(started: typedKey);
        }

        return false;
    }

    /// <summary>The palette's commands for the selected node's handles: "Change Distance in the view", which opens the box
    /// at the handle, so a maker who can't drag reaches what a drag does (C26).</summary>
    public IEnumerable<PaletteItem> HandleCommands()
    {
        var s = _store.State;
        var why = Handles.Unavailable(s);
        // The handles shown now, and those shown only when asked for (a Hole's Depth), which this asks for.
        var own = why is null ? _handles.Where(h => h.Unavailable is null && h.Adds is null).ToList() : [];
        if (why is null)
        {
            own.AddRange(Handles.For(s, _store.Registry, asked: Handles.EveryAsked).Where(h => h.Grip.Asked && h.Unavailable is null && own.All(o => o.Id != h.Id)));
        }

        foreach (var h in own)
        {
            yield return new PaletteItem($"Change {h.Name} in the view", "View", Icons.Move, () =>
            {
                if (h.Grip.Asked)
                {
                    AskHandle(h.Node, h.Parameter.Name);
                    return;
                }

                FocusView();
                TypeHandle(h.Id);
            }, Description: $"Types {Handles.Called(s.Graph, h.Node)}'s {h.Name} at its handle in the view ({h.ShownNow} now){(h.Twofold ? ", its two figures in turn (Tab between them)" : "")}; the arrow keys then change it by a step.");
        }

        // The triad's handles that add a node, while it is up: each typed at its handle, so a maker who can't drag moves or
        // turns the part by the same rule (C26).
        foreach (var h in why is null ? _handles.Where(h => h.Unavailable is null && h.Adds is not null) : [])
        {
            yield return new PaletteItem($"{h.Name} in the view", "View", h.Angle ? Icons.Rotate3d : Icons.Move, () =>
            {
                FocusView();
                TypeHandle(h.Id);
            }, Description: $"Types how far to {(h.Angle ? "turn" : "move")} {Handles.Called(s.Graph, h.Node)} {h.Grip.Called}{(h.Twofold ? ", its two figures in turn (Tab between them)" : "")}, at its handle in the view: " +
                            $"Enter adds a {Core.Operations.Registry.Default.Find(h.Adds!)?.DisplayName} after it, which the next one changes.");
        }

        // With none to offer, the command is still there, saying why (C15: a command's one shape).
        if (own.Count == 0)
        {
            var driven = _handles.FirstOrDefault(h => h.Unavailable is not null)?.Unavailable;
            yield return new PaletteItem("Change a value in the view", "View", Icons.Move, () => { },
                Description: "Types the selected step's value at its handle in the view (an Extrude's Distance, a Fillet's Radius, a Rotate's Angle).")
            {
                Unavailable = Keys.Fill(why) ?? driven ?? $"{Handles.Called(s.Graph, s.Selected!.Value)} has no value with a handle in the view: change it in the inspector.",
            };
        }

        // The triad on a solid, a mesh or a surface: its arrows, squares and rings, drawn only when asked for.
        var selected = s.Selected;
        var solid = why is null && selected is { } at && s.ResultOf(at) is PartValue or MeshValue or SurfaceValue;
        yield return new PaletteItem("Move in the view", "View", Icons.Move, () =>
        {
            _moveOffered = selected;
            FocusView();
            ShowHandles();
            Announcer.Say(this, Handles.Words(_store.State, _handles) ?? "");
        }, Description: "The triad on the selected solid: arrows along X, Y and Z, squares to move it in XY, YZ or ZX, and rings to turn it about " +
                        "X, Y or Z through its middle. Dragging one adds a Move or a Rotate after it (a Move's own arrows and a Rotate's own ring " +
                        "change it), and the next drag changes what was added. Esc puts them away.")
        {
            Unavailable = Keys.Fill(why)
                ?? (solid && _moveOffered == selected ? "The triad is in the view already: drag one of its handles, or Esc to put it away." : null)
                ?? (solid ? null : $"{Handles.Called(s.Graph, selected!.Value)} isn't a solid, a mesh or a surface, so it can't be moved in the view."),
        };
    }
}
