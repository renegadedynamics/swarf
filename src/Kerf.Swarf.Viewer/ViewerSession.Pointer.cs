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
// by a key goes through the click a mouse makes. The host decides which keys do what; this holds what they do. Nothing
// here acts while a mouse's press is under way: the press is the mouse's to finish.
public sealed partial class ViewerSession
{
    /// <summary>How far one press of an arrow moves the keyboard pointer, in device-independent pixels: so its step on the
    /// model follows the zoom, as Inkscape's Alt with the arrows does.</summary>
    public const double PointerStep = 8;

    /// <summary>The furthest a held arrow moves it at one repeat, in device-independent pixels.</summary>
    public const double PointerFastest = 64;

    /// <summary>How many repeats of a held arrow double its step.</summary>
    public const int RepeatsToDouble = 4;

    private bool _keyPointer;
    private bool _mouseOut = true;

    // Where the mouse itself last was over the view (a move or a press of its own), or null since it left.
    private (double X, double Y)? _mouseAt;

    // Moving the pointer by keys, through the mouse's own move: not the mouse coming over the view.
    private bool _movingByKeys;

    // Speeding up while an arrow is held: the way of the last press, and how many repeats of it in a row.
    private (PointerWay Way, int Run)? _pointerRun;

    // A box drawn by keys: its first corner, where the pointer was when it began.
    private (double X, double Y)? _keyBox;

    // Being inside a click by a key: never half of a double-click.
    private bool _keyClicking;

    // J's cycle: the places to jump to, nearest first from where it began, the next one's number, the elements already
    // jumped to (a face offers several places), where the pointer was put by the last jump, and what the places were worked
    // out for (the camera, the scene, the filter and what's shown: any change starts the cycle afresh).
    private IReadOnlyList<(ElementRef Element, double X, double Y)>? _jumps;
    private int _jumpNext;
    private HashSet<ElementRef> _jumped = [];
    private (double X, double Y)? _jumpedTo;
    private object? _jumpsFor;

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
    /// picks) as seen; else the middle of the view. Nothing moves the camera. Out already, it stays where it is. False,
    /// and nothing happens, while a mouse's press is under way: the pointer it would move is the press's.
    /// </summary>
    public bool ShowKeyPointer()
    {
        if (_button is not null)
        {
            return false;
        }

        if (_keyPointer)
        {
            return true;
        }

        var (x, y) = !_mouseOut && Inside(_hoverX, _hoverY) ? (_hoverX, _hoverY) : HighlightedMiddle() ?? (Width / 2.0, Height / 2.0);
        _keyPointer = true;
        (_pointerRun, _jumps, _jumpedTo) = (null, null, null);
        PointTo(x, y);
        KeyPointerChanged?.Invoke();
        return true;
    }

    /// <summary>Puts the keyboard pointer away, dropping a box being drawn by keys. With the mouse over the view, the hover
    /// stays where the pointer was, as a still mouse's would, until the mouse moves; with the mouse outside it, nothing is
    /// hovered, as when the mouse leaves.</summary>
    public void HideKeyPointer()
    {
        if (!_keyPointer)
        {
            return;
        }

        (_keyPointer, _keyBox, _pointerRun, _jumps, _jumpedTo) = (false, null, null, null, null);
        if (_mouseOut)
        {
            PointerLeave();
        }

        Request();
        KeyPointerChanged?.Invoke();
    }

    /// <summary>
    /// Moves the keyboard pointer one step (<see cref="PointerStep"/>, at the display's scale), kept inside the view.
    /// <paramref name="repeat"/> says the press is the key held (its repeat, as the host sees a second key-down with no
    /// key-up between): a run of repeats the same way goes further, doubling every <see cref="RepeatsToDouble"/> up to
    /// <see cref="PointerFastest"/>, as Mouse Keys speeds up, whatever the platform's repeat interval; a fresh press starts
    /// slow again. With a box being drawn by keys, this moves its second corner. Returns the step taken, in
    /// device-independent pixels; none while the list under the pointer is open (its own keys step it), while a mouse's
    /// press is under way, or while the pointer isn't out.
    /// </summary>
    public double MoveKeyPointer(PointerWay way, bool repeat = false)
    {
        if (!_keyPointer || _stack is not null || _button is not null)
        {
            return 0;
        }

        var run = repeat && _pointerRun is { } last && last.Way == way ? last.Run + 1 : 0;
        _pointerRun = (way, run);
        var step = Math.Min(PointerFastest, PointerStep * Math.Pow(2, run / RepeatsToDouble));
        var (dx, dy) = way switch
        {
            PointerWay.Left => (-step, 0.0),
            PointerWay.Right => (step, 0.0),
            PointerWay.Up => (0.0, -step),
            _ => (0.0, step),
        };
        var (x, y) = PointerAt ?? (Width / 2.0, Height / 2.0);
        PointTo(x + dx * Scale, y + dy * Scale);
        return step;
    }

    /// <summary>
    /// Puts the keyboard pointer at a pixel exactly, for a host that steps it its own way (sketch mode's grid, on the
    /// sketch's plane; a jump to a sketch's point): as a move by keys there, hovering what's under it. False, and nothing
    /// moves, where the pixel is outside the view, the pointer isn't out, the list under it is open (its own keys step
    /// it), or a mouse's press is under way.
    /// </summary>
    public bool PlacePointer(double x, double y)
    {
        if (!_keyPointer || _stack is not null || _button is not null || !Inside(x, y))
        {
            return false;
        }

        (_pointerRun, _jumps, _jumpedTo) = (null, null, null);
        PointTo(x, y);
        return true;
    }

    /// <summary>Whether the click under way is the keyboard pointer's (Enter), not the mouse's: a host that placed the
    /// pointer at an exact point of its own (<see cref="PlacePointer"/>) clicks there, not where its pixel's ray lands.</summary>
    public bool KeyClicking => _keyClicking;

    /// <summary>
    /// A click where the pointer is, by a key (Enter): the mouse's left click there, with these keys held, through the very
    /// press and release a mouse makes, so it picks, chooses, presses a toolbar's button, turns the view cube or clicks the
    /// drawing plane exactly as one would. Two differences, on purpose: it is never half of a double-click (two quick
    /// presses of Enter don't face a surface or enter a sketch), and it never moves, so it is never a drag. With a box
    /// being drawn by keys it ends the box instead (<see cref="EndKeyBox"/>), and with the list under the pointer open it
    /// chooses the entry stepped to (<see cref="ChooseStacked"/>). False where the pointer isn't out, or while a mouse's
    /// press is under way.
    /// </summary>
    public bool KeyClick(Modifiers modifiers = Modifiers.None)
    {
        if (!_keyPointer || PointerAt is not { } at || _button is not null)
        {
            return false;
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
    /// False, and nothing begins, wherever a left drag from there wouldn't draw a box: where a press is something else's
    /// first (the view cube, the toolbar, the level button, the box of text, a section's or a host's handle, a sketch's
    /// grab: the one rule a press follows), or where <see cref="LeftDragIs"/> says a left drag is a tool's; and while the
    /// pointer isn't out, the list under it is open, or a mouse's press is under way.
    /// </summary>
    public bool StartKeyBox()
    {
        if (!_keyPointer || _stack is not null || _button is not null || PointerAt is not { } at || _keyBox is not null ||
            LeftPressTakes(at.X, at.Y, second: false) != PressTaker.View || LeftDragIs?.Invoke() == LeftDrag.Tool)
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
    /// or level with it, what is wholly inside; left, what it crosses), told as a dragged box is (<see cref="BoxPicked"/>,
    /// with <see cref="LastBox"/>), with the keys held now saying what it does to the picks (none replaces, Shift adds,
    /// Ctrl toggles), as there was no press for them to be held at. A box no bigger than a click's slop catches nothing
    /// and is kept, returning false, so a stray Enter never clears the picks: as a mouse's press that never moved is no
    /// box. What's under the pointer is found again afterwards, as after a dragged box.
    /// </summary>
    public bool EndKeyBox(Modifiers keys = Modifiers.None)
    {
        if (_keyBox is not { } from || PointerAt is not { } to || _button is not null)
        {
            return false;
        }

        // The platform's menu click (a Mac's Ctrl) takes no box, as a drag with it orbits: never read as a box that replaces.
        if (keys.HasFlag(Modifiers.Menu))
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
        RefreshHover();
        Request();
        KeyPointerChanged?.Invoke();
        return true;
    }

    /// <summary>Drops a box being drawn by keys, taking nothing (Esc, or the mouse taking over); the pointer stays out, and
    /// what's under it is found again. False with no box.</summary>
    public bool DropKeyBox()
    {
        if (_keyBox is null)
        {
            return false;
        }

        _keyBox = null;
        RefreshHover();
        Request();
        KeyPointerChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Jumps the keyboard pointer to the next thing nearest it (J): each visible face, edge and vertex the selection filter
    /// lets be picked, at a point of it where the pointer then hovers it and a press there would be the view's (not the
    /// toolbar's, the cube's, the level button's, the box of text's or a handle's; a sketch's grab is a click there, so it's
    /// the view's too), taken nearest first by distance on screen from where the first jump began, the thing under the
    /// pointer then left out. Each press goes one further, round to the first after the last. A move by any other way, or a change of the camera, the scene, the filter or
    /// what's shown, starts the order afresh. Returns the element jumped to, or null (and the pointer stays) where there's
    /// nothing to jump to.
    /// </summary>
    public ElementRef? JumpToNext()
    {
        if (!_keyPointer || _stack is not null || _keyBox is not null || _button is not null || PointerAt is not { } at)
        {
            return null;
        }

        var key = JumpKey();
        if (_jumps is null || _jumpedTo != at || !Equals(_jumpsFor, key))
        {
            var under = Hover.Top?.Element;
            _jumps = [.. JumpPlaces().Where(p => p.Element != under).OrderBy(p => (p.X - at.X) * (p.X - at.X) + (p.Y - at.Y) * (p.Y - at.Y))
                                     .ThenBy(p => p.Element.Item, StringComparer.Ordinal).ThenBy(p => p.Element.Kind).ThenBy(p => p.Element.Index)];
            (_jumpNext, _jumped, _jumpsFor) = (0, [], key);
        }

        // Each place is tried as it's reached, by putting the pointer there: what's in front may hide it, or a press there
        // may be something else's; then it's passed over. Once every element has been reached, round again.
        for (var round = 0; round < 2; round++)
        {
            for (var tried = 0; tried < _jumps.Count; tried++)
            {
                var place = _jumps[_jumpNext];
                _jumpNext = (_jumpNext + 1) % _jumps.Count;
                if (_jumped.Contains(place.Element))
                {
                    continue;
                }

                // What a mouse there would hover (nothing over the toolbar, the cube or the level button), and a press there
                // the view's: asked first, so the pointer moves once, and only where it lands.
                // A sketch's grab there is no other taker: Enter there clicks, as a press let go unmoved does (NIT 2 of
                // piece A's review: a jump goes where Enter would do what a click does).
                if (!HoverHiddenAt(place.X, place.Y) && PickAt(place.X, place.Y, Filter).Top?.Element == place.Element &&
                    LeftPressTakes(place.X, place.Y, second: false) is PressTaker.View or PressTaker.Grab)
                {
                    PointTo(place.X, place.Y);
                    if (Hover.Top?.Element == place.Element)
                    {
                        _jumped.Add(place.Element);
                        _jumpedTo = PointerAt;
                        return place.Element;
                    }
                }
            }

            if (_jumped.Count == 0)
            {
                break;
            }

            (_jumped, _jumpNext) = ([], 0);
        }

        if (PointerAt != at)
        {
            PointTo(at.X, at.Y);
        }

        _jumpedTo = null;
        return null;
    }

    /// <summary>
    /// Steps through the list of what's under the pointer, opened (by a long press, Alt and the wheel, or the host's key)
    /// and open now: by <paramref name="by"/> entries, round from the last to the first, each one stepped to highlighted as
    /// hovering it is. Onshape's "Select other" steps so with its key. False with the list closed, or while a mouse's
    /// press is under way.
    /// </summary>
    public bool StepStack(int by)
    {
        if (_stack is not { Count: > 0 } stack || _button is not null)
        {
            return false;
        }

        var next = (((_stackHover ?? 0) + by) % stack.Count + stack.Count) % stack.Count;
        return StackTo(next);
    }

    /// <summary>Steps the list of what's under the pointer to one entry, by its place (0 the nearest; a place past either end
    /// goes to that end, so Home and End are 0 and <see cref="int.MaxValue"/>). False with the list closed, or while a
    /// mouse's press is under way.</summary>
    public bool StackTo(int index)
    {
        if (_stack is not { Count: > 0 } stack || _button is not null)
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
    /// closes and the entry is picked (<see cref="Picked"/>), with these keys held. False with the list closed, nothing
    /// stepped to, or a mouse's press under way.</summary>
    public bool ChooseStacked(Modifiers modifiers = Modifiers.None)
    {
        if (_stack is not { } stack || _stackHover is not { } row || row < 0 || row >= stack.Count || _button is not null)
        {
            return false;
        }

        var chosen = stack[row];
        CloseStack();
        Picked?.Invoke(new PickResult(chosen, stack), modifiers);
        return true;
    }

    // ----- Within the session

    // The pointer put at a pixel, kept inside the view, and what's under it found as a mouse moved there would find it;
    // never the mouse coming over the view. With a box being drawn by keys, only its corner moves, as under a dragged box;
    // with the list under the pointer open, only the place, the list keeping what's highlighted.
    private void PointTo(double x, double y)
    {
        x = Math.Clamp(x, 0, Math.Max(0, Width - 1));
        y = Math.Clamp(y, 0, Math.Max(0, Height - 1));
        if (_keyBox is not null || _stack is not null)
        {
            (_hoverX, _hoverY) = (x, y);
            Request();
            return;
        }

        _movingByKeys = true;
        try
        {
            PointerMove(x, y);
        }
        finally
        {
            _movingByKeys = false;
        }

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

    // What J's places were worked out for: any change to it (the camera, the view's size, the scene and its offsets, the
    // filter, what's hidden, ghosted, peeled or cut away, the bodies hidden) makes them stale. The sets and the scene are
    // replaced, never changed in place, so they are compared by reference.
    private object JumpKey() => (Camera.Pose, Width, Height, _scene, Filter, _hidden, _ghosts, (_peeled, _section, _sectionBox, _bodies));

    // How many places each face offers J: its largest triangles as seen, so a face partly hidden or half covered by the
    // toolbar is still reached where any of them is, where one place alone may be the hidden part. Each is checked.
    private const int PlacesPerFace = 4;

    // Where J may land: points on screen for each element of the scene the filter lets be picked, in the view: a face's
    // largest triangles' middles, an edge's middle segment's middle, a vertex itself. Hidden and ghosted items are left to
    // the check as J reaches them, which uses the very hover a mouse there would have.
    private IEnumerable<(ElementRef Element, double X, double Y)> JumpPlaces()
    {
        foreach (var item in _scene.Items)
        {
            var offset = _scene.OffsetOf(item.Id);
            (double X, double Y)? Seen(Vector3 p) =>
                Camera.Project(p + offset, Width, Height) is { } q && Inside(q.X, q.Y) ? (q.X, q.Y) : null;

            if (Filter.HasFlag(ElementKinds.Faces))
            {
                for (var f = 0; f < item.FaceCount; f++)
                {
                    foreach (var at in FacePlaces(item, f, offset))
                    {
                        if (Seen(at) is { } q)
                        {
                            yield return (new ElementRef(item.Id, ElementKind.Face, f), q.X, q.Y);
                        }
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

    // The middles of a face's largest triangles as seen (in the item's own place; the offset only to judge their size on
    // screen), largest first; none where none of it is in front of the camera.
    private IEnumerable<Vector3> FacePlaces(SceneItem item, int face, Vector3 offset)
    {
        var seen = new List<(float Area, Vector3 Middle)>();
        for (var t = item.FaceTriangles[face]; t < item.FaceTriangles[face + 1]; t++)
        {
            var (a, b, c) = (item.Tree.Position(item.Indices[t * 3]), item.Tree.Position(item.Indices[t * 3 + 1]), item.Tree.Position(item.Indices[t * 3 + 2]));
            if (Camera.Project(a + offset, Width, Height) is not { } pa || Camera.Project(b + offset, Width, Height) is not { } pb ||
                Camera.Project(c + offset, Width, Height) is not { } pc)
            {
                continue;
            }

            seen.Add((MathF.Abs((pb.X - pa.X) * (pc.Y - pa.Y) - (pc.X - pa.X) * (pb.Y - pa.Y)), (a + b + c) / 3));
        }

        return seen.OrderByDescending(s => s.Area).Take(PlacesPerFace).Select(s => s.Middle);
    }

    // After the camera moved by a key, or the view's size changed: the pointer keeps its pixel, and what's under it is
    // found again (a box being drawn by keys has no hover, as a dragged one hasn't).
    private void KeptPointer()
    {
        if (_keyPointer && _move is null && _keyBox is null)
        {
            RefreshHover();
        }
    }
}
