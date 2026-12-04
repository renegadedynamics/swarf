using System.Numerics;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Viewer.Drawing;

namespace Kerf.Swarf.Viewer;

/// <summary>A key that moves the keyboard pointer: which way, one step.</summary>
public enum PointerWay
{
    Left,
    Right,
    Up,
    Down,
}

// The keyboard pointer (pick by keys; C15, C17): the pointer the mouse moves, moved by keys as well, with a crosshair drawn
// where it is. It is one pointer, so hover, the list under it, a click's point and a box all read one place, and a click
// by a key goes through the click a mouse makes. The host decides which keys do what; this holds what they do.
public sealed partial class ViewerSession
{
    /// <summary>How far one press of an arrow moves the keyboard pointer, in device-independent pixels: so its step on the
    /// model follows the zoom, as Inkscape's Alt with the arrows does.</summary>
    public const double PointerStep = 8;

    /// <summary>The furthest a held arrow moves it at one repeat, in device-independent pixels.</summary>
    public const double PointerFastest = 64;

    /// <summary>How soon a press after one the same way counts as the key held (its repeat), for speeding up: longer than
    /// any platform's repeat interval, shorter than a deliberate second press.</summary>
    public static readonly TimeSpan PointerRepeat = TimeSpan.FromMilliseconds(150);

    private bool _keyPointer;
    private bool _mouseOut = true;

    // Speeding up while an arrow is held: the way of the last press, when, and how many in a row.
    private (PointerWay Way, double Time, int Run)? _pointerRun;

    // A box drawn by keys: its first corner, where the pointer was when it began.
    private (double X, double Y)? _keyBox;

    // Being inside a click by a key: never half of a double-click.
    private bool _keyClicking;

    // J's cycle: the places to jump to, nearest first from where it began, the next one's number, and where the pointer
    // was put by the last jump (another move starts the cycle afresh).
    private IReadOnlyList<(ElementRef Element, double X, double Y)>? _jumps;
    private int _jumpNext;
    private (double X, double Y)? _jumpedTo;

    /// <summary>Whether the keyboard pointer is out: its crosshair drawn, and the keys the host gives it moving it.</summary>
    public bool KeyPointer => _keyPointer;

    /// <summary>Where the pointer is, in pixels (the mouse's or the keys'), or null where it has never been over the view.</summary>
    public (double X, double Y)? PointerAt => double.IsNaN(_hoverX) ? null : (_hoverX, _hoverY);

    /// <summary>The keyboard pointer came out, went away, or a box by keys began or ended: for the host's status line.</summary>
    public event Action? KeyPointerChanged;

    /// <summary>Whether a box is being drawn by keys (<see cref="StartKeyBox"/>).</summary>
    public bool KeyBoxing => _keyBox is not null;

    /// <summary>Whether the box being drawn by keys takes what is wholly inside it (its second corner right of its first,
    /// or level with it), else what it crosses: the mouse's rule (D5). Null with no box.</summary>
    public bool? KeyBoxInside => _keyBox is { } from ? _hoverX >= from.X : null;

    /// <summary>
    /// Brings the keyboard pointer out: where the mouse is over the view; else the middle of what's highlighted (the
    /// picks) as seen; else the middle of the view. Nothing moves the camera. Out already, it stays where it is.
    /// </summary>
    public void ShowKeyPointer()
    {
        if (_keyPointer)
        {
            return;
        }

        var (x, y) = !_mouseOut && Inside(_hoverX, _hoverY) ? (_hoverX, _hoverY) : HighlightedMiddle() ?? (Width / 2.0, Height / 2.0);
        _keyPointer = true;
        (_pointerRun, _jumps, _jumpedTo) = (null, null, null);
        PointTo(x, y);
        KeyPointerChanged?.Invoke();
    }

    /// <summary>Puts the keyboard pointer away, dropping a box being drawn by keys. The hover stays where the pointer was, as
    /// a still mouse's would, until the mouse moves.</summary>
    public void HideKeyPointer()
    {
        if (!_keyPointer)
        {
            return;
        }

        (_keyPointer, _keyBox, _pointerRun, _jumps, _jumpedTo) = (false, null, null, null, null);
        Request();
        KeyPointerChanged?.Invoke();
    }

    /// <summary>
    /// Moves the keyboard pointer one step (<see cref="PointerStep"/>, at the display's scale), kept inside the view. A
    /// press soon after one the same way (<see cref="PointerRepeat"/>), as a held key repeats, goes further, doubling every
    /// four repeats up to <see cref="PointerFastest"/>, as Mouse Keys speeds up; any other press starts slow again. With a
    /// box being drawn by keys, this moves its second corner. Returns the step taken, in device-independent pixels; none
    /// while the list under the pointer is open (its own keys step it) or the pointer isn't out.
    /// </summary>
    public double MoveKeyPointer(PointerWay way)
    {
        if (!_keyPointer || _stack is not null || _button is not null)
        {
            return 0; // the list's own keys step it; a mouse's press holds the pointer where it is
        }

        var run = _pointerRun is { } last && last.Way == way && Now - last.Time <= PointerRepeat.TotalMilliseconds ? last.Run + 1 : 0;
        _pointerRun = (way, Now, run);
        var step = Math.Min(PointerFastest, PointerStep * Math.Pow(2, run / 4));
        var (dx, dy) = way switch
        {
            PointerWay.Left => (-step, 0.0),
            PointerWay.Right => (step, 0.0),
            PointerWay.Up => (0.0, -step),
            _ => (0.0, step),
        };
        var (x, y) = PointerAt ?? (Width / 2.0, Height / 2.0);
        _jumps = null;
        PointTo(x + dx * Scale, y + dy * Scale);
        return step;
    }

    /// <summary>
    /// A click where the pointer is, by a key (Enter): the mouse's left click there, with these keys held, through the very
    /// press and release a mouse makes, so it picks, chooses, presses a toolbar's button, turns the view cube or clicks the
    /// drawing plane exactly as one would. Two differences, on purpose: it is never half of a double-click (two quick
    /// presses of Enter don't face a surface or enter a sketch), and it never moves, so it is never a drag. With a box
    /// being drawn by keys it ends the box instead (<see cref="EndKeyBox"/>), and with the list under the pointer open it
    /// chooses the entry stepped to (<see cref="ChooseStacked"/>). False where the pointer isn't out.
    /// </summary>
    public bool KeyClick(Modifiers modifiers = Modifiers.None)
    {
        if (!_keyPointer || PointerAt is not { } at || _button is not null)
        {
            return false; // a mouse's press under way is the mouse's to finish
        }

        if (_stack is not null)
        {
            return ChooseStacked(modifiers);
        }

        if (_keyBox is not null)
        {
            return EndKeyBox(modifiers);
        }

        _keyClicking = true;
        try
        {
            PointerDown(at.X, at.Y, PointerButton.Left, modifiers);
            PointerUp(at.X, at.Y, PointerButton.Left, modifiers);
        }
        finally
        {
            _keyClicking = false;
        }

        return true;
    }

    /// <summary>
    /// Begins a box by keys at the pointer (B): the arrows then move its other corner, and <see cref="EndKeyBox"/> takes it.
    /// False, and nothing begins, where a left drag wouldn't draw a box either (<see cref="LeftDragIs"/> says it is a
    /// tool's: a sketch's drawing tool), where the pointer isn't out, or with the list under the pointer open.
    /// </summary>
    public bool StartKeyBox()
    {
        if (!_keyPointer || _stack is not null || _button is not null || PointerAt is not { } at || LeftDragIs?.Invoke() == LeftDrag.Tool)
        {
            return false;
        }

        _keyBox = at;
        Request();
        KeyPointerChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Takes the box drawn by keys: what it catches, by the mouse's direction rule (its second corner right of its first,
    /// what is wholly inside; left, what it crosses), told as a dragged box is (<see cref="BoxPicked"/>, with
    /// <see cref="LastBox"/>), with the keys held now saying what it does to the picks (none replaces, Shift adds, Ctrl
    /// toggles), as there was no press for them to be held at. A box no bigger than a click's slop catches nothing and is
    /// kept, returning false, so a stray Enter never clears the picks: as a mouse's press that never moved is no box.
    /// </summary>
    public bool EndKeyBox(Modifiers keys = Modifiers.None)
    {
        if (_keyBox is not { } from || PointerAt is not { } to)
        {
            return false;
        }

        if (StillAClick(to.X - from.X, to.Y - from.Y, Scale))
        {
            return false;
        }

        var rect = KeyBoxRect(from, to);
        var inside = to.X >= from.X;
        _keyBox = null;
        LastBox = (rect, inside);
        BoxPicked?.Invoke(InBox(rect, inside), keys);
        Request();
        KeyPointerChanged?.Invoke();
        return true;
    }

    /// <summary>Drops a box being drawn by keys, taking nothing (Esc); the pointer stays out. False with no box.</summary>
    public bool DropKeyBox()
    {
        if (_keyBox is null)
        {
            return false;
        }

        _keyBox = null;
        Request();
        KeyPointerChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Jumps the keyboard pointer to the next thing nearest it (J): each visible face, edge and vertex the selection filter
    /// lets be picked, of the items shown (not hidden, not ghosted), at a point of it that is what's under the pointer
    /// there, taken nearest first by distance on screen from where the first jump began, the thing under the pointer then
    /// left out. Each press goes one further, round to the first after the last. A move by any other way starts the order
    /// afresh. Returns the element jumped to, or null (and the pointer stays) where there's nothing to jump to.
    /// </summary>
    public ElementRef? JumpToNext()
    {
        if (!_keyPointer || _stack is not null || _keyBox is not null || _button is not null || PointerAt is not { } at)
        {
            return null;
        }

        if (_jumps is null || _jumpedTo != at)
        {
            var under = Hover.Top?.Element;
            _jumps = [.. JumpPlaces().Where(p => p.Element != under).OrderBy(p => (p.X - at.X) * (p.X - at.X) + (p.Y - at.Y) * (p.Y - at.Y))
                                     .ThenBy(p => p.Element.Item, StringComparer.Ordinal).ThenBy(p => p.Element.Kind).ThenBy(p => p.Element.Index)];
            _jumpNext = 0;
        }

        // Each place found is checked as it's reached: what's in front may hide it, and then it's passed over.
        for (var tried = 0; tried < _jumps.Count; tried++)
        {
            var place = _jumps[_jumpNext];
            _jumpNext = (_jumpNext + 1) % _jumps.Count;
            if (PickAt(place.X, place.Y, Filter).Top?.Element == place.Element)
            {
                PointTo(place.X, place.Y);
                _jumpedTo = (place.X, place.Y);
                return place.Element;
            }
        }

        return null;
    }

    /// <summary>
    /// Steps through the list of what's under the pointer, opened (by a long press, Alt and the wheel, or the host's key)
    /// and open now: by <paramref name="by"/> entries, round from the last to the first, each one stepped to highlighted as
    /// hovering it is. Onshape's "Select other" steps so with its key. False with the list closed.
    /// </summary>
    public bool StepStack(int by)
    {
        if (_stack is not { Count: > 0 } stack)
        {
            return false;
        }

        var next = (((_stackHover ?? 0) + by) % stack.Count + stack.Count) % stack.Count;
        return StackTo(next);
    }

    /// <summary>Steps the list of what's under the pointer to one entry, by its place (0 the nearest; a place past either end
    /// goes to that end, so Home and End are 0 and <see cref="int.MaxValue"/>). False with the list closed.</summary>
    public bool StackTo(int index)
    {
        if (_stack is not { Count: > 0 } stack)
        {
            return false;
        }

        _stackHover = Math.Clamp(index, 0, stack.Count - 1);
        SetHover(new PickResult(stack[_stackHover.Value], stack), null);
        Request();
        return true;
    }

    /// <summary>The entry of the list under the pointer stepped to, by its place, or null with the list closed or nothing
    /// stepped to.</summary>
    public int? StackStepped => _stack is null ? null : _stackHover;

    /// <summary>Chooses the entry of the list under the pointer stepped to (Enter), as a press on its row does: the list
    /// closes and the entry is picked (<see cref="Picked"/>), with these keys held. False with the list closed or nothing
    /// stepped to.</summary>
    public bool ChooseStacked(Modifiers modifiers = Modifiers.None)
    {
        if (_stack is not { } stack || _stackHover is not { } row || row < 0 || row >= stack.Count)
        {
            return false;
        }

        var chosen = stack[row];
        CloseStack();
        Picked?.Invoke(new PickResult(chosen, stack), modifiers);
        return true;
    }

    // ----- Within the session

    // The pointer put at a pixel, kept inside the view, and what's under it found as a mouse moved there would find it.
    private void PointTo(double x, double y)
    {
        x = Math.Clamp(x, 0, Math.Max(0, Width - 1));
        y = Math.Clamp(y, 0, Math.Max(0, Height - 1));
        if (_keyBox is not null)
        {
            (_hoverX, _hoverY) = (x, y); // a box's corner: what's under it isn't hovered, as under a dragged box
            Request();
            return;
        }

        PointerMove(x, y);
        _mouseOut = false;
        Request();
    }

    private bool Inside(double x, double y) => !double.IsNaN(x) && x >= 0 && y >= 0 && x < Width && y < Height;

    // The middle of what's highlighted (the picks), as seen, if it is in the view.
    private (double X, double Y)? HighlightedMiddle()
    {
        var bounds = Bounds.Empty;
        foreach (var e in _highlighted)
        {
            if (_scene.Find(e.Item) is { } item && e.Index >= 0 && e.Index < item.Count(e.Kind))
            {
                bounds = bounds.Union(item.BoundsOf(e.Kind, e.Index).Moved(_scene.OffsetOf(e.Item)));
            }
        }

        return !bounds.IsEmpty && Camera.Project(bounds.Centre, Width, Height) is { } p && Inside(p.X, p.Y) ? (p.X, p.Y) : null;
    }

    private static PixelRect KeyBoxRect((double X, double Y) a, (double X, double Y) b) =>
        new((float)Math.Min(a.X, b.X), (float)Math.Min(a.Y, b.Y), (float)Math.Abs(b.X - a.X), (float)Math.Abs(b.Y - a.Y));

    // The box drawn by keys as one frame shows it.
    private BoxFrame? KeyBoxFrame() =>
        _keyBox is { } from && PointerAt is { } to ? new BoxFrame(KeyBoxRect(from, to), to.X >= from.X) : null;

    // Where J may land: one point on screen for each element of the shown items the filter lets be picked, in the view. A
    // face's is the middle of its largest triangle as seen, an edge's the middle of its middle segment, a vertex itself.
    // Whether it is what's under the pointer there is checked as it's reached (JumpToNext).
    private IEnumerable<(ElementRef Element, double X, double Y)> JumpPlaces()
    {
        foreach (var item in _scene.Items)
        {
            if (_hidden.Contains(item.Id) || _ghosts.ContainsKey(item.Id))
            {
                continue;
            }

            var offset = _scene.OffsetOf(item.Id);
            (double X, double Y)? Seen(Vector3 p) =>
                Camera.Project(p + offset, Width, Height) is { } q && Inside(q.X, q.Y) ? (q.X, q.Y) : null;

            if (Filter.HasFlag(ElementKinds.Faces))
            {
                for (var f = 0; f < item.FaceCount; f++)
                {
                    if (FaceMiddle(item, f, offset) is { } at && Seen(at) is { } q)
                    {
                        yield return (new ElementRef(item.Id, ElementKind.Face, f), q.X, q.Y);
                    }
                }
            }

            if (Filter.HasFlag(ElementKinds.Edges))
            {
                for (var e = 0; e < item.EdgeCount; e++)
                {
                    var (first, last) = (item.EdgeSegments[e], item.EdgeSegments[e + 1]);
                    if (last > first)
                    {
                        var s = (first + last) / 2;
                        if (Seen((item.EdgePoint(s * 2) + item.EdgePoint(s * 2 + 1)) / 2) is { } q)
                        {
                            yield return (new ElementRef(item.Id, ElementKind.Edge, e), q.X, q.Y);
                        }
                    }
                }
            }

            if (Filter.HasFlag(ElementKinds.Vertices))
            {
                for (var v = 0; v < item.VertexCount; v++)
                {
                    if (Seen(item.Points[v]) is { } q)
                    {
                        yield return (new ElementRef(item.Id, ElementKind.Vertex, v), q.X, q.Y);
                    }
                }
            }
        }
    }

    // The middle of a face's largest triangle as seen (in the item's own place; the offset only to judge the size on
    // screen), or null where none of it is in front of the camera.
    private Vector3? FaceMiddle(SceneItem item, int face, Vector3 offset)
    {
        Vector3? best = null;
        var largest = -1f;
        for (var t = item.FaceTriangles[face]; t < item.FaceTriangles[face + 1]; t++)
        {
            var (a, b, c) = (item.Tree.Position(item.Indices[t * 3]), item.Tree.Position(item.Indices[t * 3 + 1]), item.Tree.Position(item.Indices[t * 3 + 2]));
            if (Camera.Project(a + offset, Width, Height) is not { } pa || Camera.Project(b + offset, Width, Height) is not { } pb ||
                Camera.Project(c + offset, Width, Height) is not { } pc)
            {
                continue;
            }

            var area = MathF.Abs((pb.X - pa.X) * (pc.Y - pa.Y) - (pc.X - pa.X) * (pb.Y - pa.Y));
            if (area > largest)
            {
                (largest, best) = (area, (a + b + c) / 3);
            }
        }

        return best;
    }

    // After the camera moved by a key: the pointer keeps its pixel, and what's under it is found again.
    private void KeptPointer()
    {
        if (_keyPointer && _move is null)
        {
            RefreshHover();
        }
    }
}
