using System.Numerics;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Viewer.Drawing;

namespace Kerf.Swarf.Viewer;

/// <summary>A pointer button, as the viewer distinguishes them.</summary>
public enum PointerButton
{
    Left,
    Middle,
    Right,
}

/// <summary>Keys held during a click.</summary>
[Flags]
public enum Modifiers
{
    None = 0,
    Shift = 1,
    Control = 2,
    Alt = 4,

    /// <summary>The platform's own way of asking for a menu with the main button: Ctrl held on a Mac (whose Cmd is
    /// <see cref="Control"/> too). A left click with it opens the menu, as a right-click does; a drag with it orbits as
    /// ever.</summary>
    Menu = 8,
}

/// <summary>
/// The viewer (C17), apart from the head that shows it: what it shows, the camera, input, picking and the events back
/// to the host. A head (the desktop's OpenGL control, the browser's canvas) gives it a drawing interface, pointer events
/// in device pixels and the size, and draws a frame when <see cref="FrameRequested"/> asks. Everything happens on the
/// UI thread. It never sees the graph: the host sets a scene of items with ids it chose, and hears back about elements
/// by those ids.
/// </summary>
public sealed partial class ViewerSession
{
    /// <summary>How far the pointer may move, in device-independent pixels, and still be a click rather than a drag.</summary>
    public const double ClickSlop = 4;

    /// <summary>Whether a press that has moved by (<paramref name="dx"/>, <paramref name="dy"/>) pixels (at
    /// <paramref name="scale"/> device pixels to one device-independent pixel) is still a click, not a drag: within
    /// <see cref="ClickSlop"/> either way. The one rule for every click: the view's, and every menu's right-click in the
    /// app (C15).</summary>
    public static bool StillAClick(double dx, double dy, double scale = 1) => Math.Max(Math.Abs(dx), Math.Abs(dy)) <= ClickSlop * scale;

    /// <summary>How near the cursor an edge or vertex must pass to be hovered or picked, in device-independent pixels.</summary>
    public const float PickRadius = 6;

    /// <summary>How long animated camera moves take.</summary>
    public static readonly TimeSpan MoveTime = TimeSpan.FromMilliseconds(300);

    private readonly TimeProvider _time;
    private readonly long _start;
    private SceneModel _scene = SceneModel.Empty;
    private IReadOnlySet<ElementRef> _highlighted = new HashSet<ElementRef>();
    private IReadOnlySet<string> _hidden = new HashSet<string>();
    private ViewerColours _colours = new();
    private Renderer? _renderer;
    private readonly LabelArtist? _labels;

    // Input state.
    private PointerButton? _button;
    private Modifiers _pressKeys;
    private DragAction _drag;
    private bool _dragging;
    private double _downX, _downY, _lastX, _lastY;
    private Vector3 _pivot;
    private bool _pivotSet;
    private float _panDepth;
    private Vector3? _cubeDown;
    private string? _toolbarDown;
    private IReadOnlyDictionary<string, Ghost> _ghosts = new Dictionary<string, Ghost>();
    private IReadOnlySet<ElementRef> _peeled = new HashSet<ElementRef>();
    private SectionPlane? _section;
    private SectionBox? _sectionBox;
    private bool _hiddenEdges;

    // The buttons of a press on the view itself (not a handle's, the toolbar's or a sketch's grab): one, or a chord, and
    // whether a chord was ever made of them (a chord is never a click). A button pressed after the drag has started isn't
    // one of them, and its release is ignored.
    private Buttons _buttons;
    private bool _chord;

    // The selection box being dragged (a left drag, Keys 3), to where.
    private double _boxX, _boxY;

    // The last middle click, for a double click of the middle button (fit all).
    private (double Time, double X, double Y)? _lastMiddle;

    // Whether a box is being drawn: a drag the preset makes a box.
    private bool Boxing => _dragging && _drag == DragAction.Box;

    // The section handle: held, and whether the cursor is over it.
    private bool _handleDown;
    private int? _handleIndex, _handleHover;

    // The list of everything under the cursor: its entries, where it opened, which entry is hovered or stepped to,
    // and whether it opened from a long press (so letting go over an entry chooses it).
    private IReadOnlyList<Hit>? _stack;
    private double _stackX, _stackY;
    private int? _stackHover;
    private bool _stackFromPress;
    private double _pressStart = double.NaN;

    // Camera history (Back, Forward): the views as they stood before each change, and those gone back from.
    private readonly List<CameraPose> _back = [], _forward = [];
    private double _lastWheel = double.NegativeInfinity;

    // The last plain click on the model, for a double-click (FaceOn).
    private (double Time, double X, double Y)? _lastClick;
    private IReadOnlyList<ToolbarItem> _toolbar = [];
    private Vector3? _toolbarAnchor;
    private int? _toolbarHover;
    private double _hoverX = double.NaN, _hoverY = double.NaN;

    // An animated camera move: from, to, and when it started.
    private (CameraPose From, CameraPose To, double Start)? _move;

    /// <param name="labels">Draws the view cube's names (none: an unlabelled cube).</param>
    /// <param name="time">The clock camera moves are timed by (the system's by default).</param>
    public ViewerSession(LabelArtist? labels = null, TimeProvider? time = null)
    {
        _labels = labels;
        _time = time ?? TimeProvider.System;
        _start = _time.GetTimestamp();
    }

    private double Now => _time.GetElapsedTime(_start).TotalMilliseconds;

    public Camera Camera { get; } = new();
    public int Width { get; private set; } = 1;
    public int Height { get; private set; } = 1;

    /// <summary>Device pixels per device-independent pixel.</summary>
    public double Scale { get; private set; } = 1;

    /// <summary>What the cursor is over now, and everything along its line of sight.</summary>
    public PickResult Hover { get; private set; } = PickResult.None;

    /// <summary>The view cube region the cursor is over, if any.</summary>
    public Vector3? CubeHover { get; private set; }

    /// <summary>Set when drawing fails (a shader that won't compile, an OpenGL error): the viewer shows nothing rather
    /// than something wrong, and the host should show this.</summary>
    public string? Failure { get; private set; }

    /// <summary>The cursor moved onto a different element (or off the model).</summary>
    public event Action<PickResult>? HoverChanged;

    /// <summary>A click (not a drag) on the model or empty space, with the keys held. Never raised for the view cube.</summary>
    public event Action<PickResult, Modifiers>? Picked;

    /// <summary>The menu asked for at a pixel (C15; the clicks settled by the owner, 24 November 2026): a right-click, or Ctrl+click on a Mac, let go within the
    /// click's slop of where it went down, with everything of every kind under it, nearest first. Never raised for a drag,
    /// for the view cube, or while the list of what's under the pointer is open (a press closes it).</summary>
    public event Action<PickResult, double, double>? MenuRequested;

    /// <summary>How the mouse, the wheel and the touchpad move the view (the maker's preset, kept by the host).</summary>
    public NavigationSettings Navigation { get; set; } = NavigationSettings.Default;

    public event Action? CameraChanged;

    /// <summary>Something changed that needs a frame drawing; the head should draw one soon.</summary>
    public event Action? FrameRequested;

    /// <summary>Drawing failed; see <see cref="Failure"/>.</summary>
    public event Action<string>? Failed;

    /// <summary>A button of the toolbar near the selection was clicked, by its id.</summary>
    public event Action<string>? ToolbarClicked;

    /// <summary>A selection box was let go (Shift and drag): what it selected, with the keys held. Dragged left to right
    /// it selects what is wholly inside; right to left, what it crosses (AutoCAD's convention, vision.md).</summary>
    public event Action<IReadOnlySet<ElementRef>, Modifiers>? BoxPicked;

    /// <summary>The section plane was moved by its handle in the view.</summary>
    public event Action<SectionPlane?>? SectionChanged;

    /// <summary>The section box moved by dragging one of its handles.</summary>
    public event Action<SectionBox>? SectionBoxChanged;

    /// <summary>Items drawn translucent and not picked (a host command), each as its <see cref="Ghost"/> says: a Boolean's
    /// tool, the rest of the model.</summary>
    public IReadOnlyDictionary<string, Ghost> Ghosts
    {
        get => _ghosts;
        set
        {
            _ghosts = value;
            _fit = null;
            RefreshHover();
            Request();
        }
    }

    /// <summary>Items drawn under everything else (a host command): the model behind a sketch, drawn first, solid or
    /// ghosted, so the rest (the sketch's own faces, its marks and notes) is always drawn over it, never sharing a depth
    /// with it. Picked as any item is.</summary>
    public IReadOnlySet<string> Underlay
    {
        get => _underlay;
        set
        {
            if (_underlay.SetEquals(value))
            {
                return;
            }

            _underlay = value;
            Request();
        }
    }

    private IReadOnlySet<string> _underlay = new HashSet<string>();

    /// <summary>Lines drawn over the model in the host's colours (a host command), such as a sketch's
    /// geometry, free or fixed.</summary>
    public IReadOnlyList<Mark> Marks
    {
        get => _marks;
        set
        {
            _marks = value;
            Request();
        }
    }

    /// <summary>Labels pinned to points in the scene (a host command): constraint symbols, dimension values.</summary>
    public IReadOnlyList<Note> Notes
    {
        get => _notes;
        set
        {
            _notes = value;
            Request();
        }
    }

    private IReadOnlyList<Mark> _marks = [];

    /// <summary>A box of text drawn in the view (a host command: a sketch's dimension being typed over, a size typed
    /// while drawing), or none. The viewer draws it; the host has the keys.</summary>
    public EntryBox? Entry
    {
        get => _entry;
        set
        {
            if (!Equals(_entry, value))
            {
                _entry = value;
                Request();
            }
        }
    }

    private EntryBox? _entry;

    // ----- The places a problem concerns (the roadmap's "Legible failure")

    /// <summary>
    /// The places the selected node's error or warnings concern, drawn over the model (a host command): heavier edges,
    /// tinted faces, marked points, named or only given, each labelled as the message says it. Never picked, never part of
    /// the scene's bounds (so Fit all ignores them), never exported.
    /// </summary>
    public IReadOnlyList<ProblemMark> ProblemMarks
    {
        get => _problemMarks;
        set
        {
            _problemMarks = value;
            _anchors = null;
            _markHover = null;
            RefreshHover();
            Request();
        }
    }

    /// <summary>What the marks mean, as lines drawn in the view's bottom left with their swatches (a host command), so
    /// colour is never all that says what a mark is.</summary>
    public IReadOnlyList<LegendLine> Legend
    {
        get => _legend;
        set
        {
            _legend = value;
            Request();
        }
    }

    /// <summary>The mark shown hovered, by its place in <see cref="ProblemMarks"/>: set by the host when its mention is
    /// hovered elsewhere, and by the pointer over the mark or its label (<see cref="MarkHovered"/>).</summary>
    public int? HoveredMark
    {
        get => _markHover;
        set
        {
            if (_markHover != value)
            {
                _markHover = value;
                Request();
            }
        }
    }

    /// <summary>The pointer moved onto a problem's mark or its label, or off them (null).</summary>
    public event Action<int?>? MarkHovered;

    /// <summary>Where each mark's label points, where it's drawn: on a part of it that can be seen, where there is one.</summary>
    public IReadOnlyList<Vector3> MarkAnchors => Seen().Anchors;

    /// <summary>For each mark, whether any of it can be seen: not on a hidden item, not all cut away by the section.</summary>
    public IReadOnlyList<bool> MarksShown => Seen().Shown;

    /// <summary>The legend as drawn: the host's lines, and when some marks can't be seen (hidden, or cut away by the
    /// section) a line that says how many of them are shown and why the rest aren't, so nothing is silently missing.</summary>
    public IReadOnlyList<LegendLine> LegendShown
    {
        get
        {
            var (_, shown) = Seen();
            var missing = Enumerable.Range(0, shown.Count).Where(i => !shown[i]).ToList();
            if (missing.Count == 0)
            {
                return _legend;
            }

            var onHidden = missing.Count(i => _problemMarks[i].Element is { } e && (_hidden.Contains(e.Item) || Concealed(e)));
            var why = onHidden == missing.Count ? "on a hidden shape" : onHidden == 0 ? "cut away by the section" : "hidden or cut away by the section";
            var labels = missing.Select(i => _problemMarks[i].Label).ToList();
            var which = labels.All(l => l is not null) && labels.Count <= 3 ? string.Join(", ", labels) : $"{missing.Count} of them";
            var text = $"{shown.Count - missing.Count} of {shown.Count} shown: {which} {(missing.Count == 1 && which != "1 of them" ? "is" : "are")} {why}";
            return [.. _legend, new LegendLine(text, _problemMarks[missing[0]].Colour, false) { Swatch = false }];
        }
    }

    // The marks' anchors and whether each can be seen, worked out again when the marks, the scene, what's hidden or the
    // section change.
    private (IReadOnlyList<Vector3> Anchors, IReadOnlyList<bool> Shown) Seen()
    {
        var sections = Sections;
        if (_anchors is { } known && ReferenceEquals(_anchorsHidden, _hidden) && _anchorsSections.SequenceEqual(sections))
        {
            return known;
        }

        bool Cut(Vector3 p) => sections.Any(plane => Vector4.Dot(new Vector4(p, 1), plane.Equation) > 0);
        // A mark on a hidden body is as one on a hidden item: not drawn, and the legend says so.
        var seen = _problemMarks.Select(m => m.Element is { } e && Concealed(e) ? null : ProblemLayout.Seen(_scene, m, sections.Count == 0 ? null : Cut, _hidden)).ToList();
        _anchors = ([.. seen.Select((p, i) => p ?? ProblemLayout.Anchor(_scene, _problemMarks[i]))], [.. seen.Select(p => p is not null)]);
        (_anchorsHidden, _anchorsSections) = (_hidden, sections);
        return _anchors.Value;
    }

    /// <summary>What the marks cover, where they're drawn: the box to frame them in. Empty with no marks.</summary>
    public Bounds MarkBounds()
    {
        var b = _scene.BoundsOf(_problemMarks.Select(m => m.Element).OfType<ElementRef>());
        foreach (var (mark, i) in _problemMarks.Select((m, i) => (m, i)))
        {
            if (mark.Element is not { } e || _scene.Find(e.Item) is null)
            {
                b = b.Union(new Bounds(MarkAnchors[i], MarkAnchors[i]));
            }
        }

        return b;
    }

    /// <summary>Frames the marks: the view looks at them from where it looks now, close enough to read them (a single
    /// point gets some room round it). False, with the view unchanged, when there are none.</summary>
    public bool FitMarks(bool animate = true)
    {
        var b = MarkBounds();
        if (b.IsEmpty)
        {
            return false;
        }

        // Room round a point or a short edge, so it's seen in its place rather than filling the view.
        var room = MathF.Max(_scene.Bounds.IsEmpty ? 1 : _scene.Bounds.Diagonal * 0.15f, b.Diagonal * 0.25f);
        Fit(b.Inflated(room), animate);
        return true;
    }

    // The labels' pills on screen as the camera stands.
    private PixelRect?[] MarkLabels() =>
        ProblemLayout.Labels(_problemMarks, MarkAnchors, p => Camera.Project(p, Width, Height), Scale, MarksShown);

    /// <summary>The mark under a pixel: its label first, then its element as hovering finds it, then a point drawn alone.</summary>
    private int? MarkAt(double x, double y, PickResult hover)
    {
        if (_problemMarks.Count == 0)
        {
            return null;
        }

        var labels = MarkLabels();
        for (var i = labels.Length - 1; i >= 0; i--)
        {
            if (labels[i] is { } r && r.Contains(x, y))
            {
                return i;
            }
        }

        if (hover.Top is { } top && _problemMarks.Select((m, i) => (m, i)).FirstOrDefault(p => p.m.Element == top.Element) is { m: not null } found)
        {
            return found.i;
        }

        for (var i = 0; i < _problemMarks.Count; i++)
        {
            if (MarksShown[i] && (_problemMarks[i].Element is null || _scene.Find(_problemMarks[i].Element!.Value.Item) is null) &&
                Camera.Project(MarkAnchors[i], Width, Height) is { } p && Vector2.Distance(p, new Vector2((float)x, (float)y)) <= 2 * PickRadius * Scale)
            {
                return i;
            }
        }

        return null;
    }

    // ----- Measurements

    /// <summary>
    /// Measurements drawn in the view (a host command): the one being made and any kept on screen, each a line or an arc
    /// with its value. Over the model, so a distance through a solid is seen; never picked, never part of the scene's
    /// bounds (so fitting ignores them), never exported.
    /// </summary>
    public IReadOnlyList<MeasureMark> Measures
    {
        get => _measures;
        set
        {
            _measures = value;
            Request();
        }
    }

    private IReadOnlyList<MeasureMark> _measures = [];

    /// <summary>The lines a loft's sections are joined along (a host command), or none.</summary>
    public JoinLines? Joins
    {
        get => _joins;
        set
        {
            if (!ReferenceEquals(_joins, value))
            {
                _joins = value;
                Request();
            }
        }
    }

    private JoinLines? _joins;

    /// <summary>Where each measurement's label is on screen as the camera stands (null: behind the camera).</summary>
    public PixelRect?[] MeasureLabels() =>
        MeasureLayout.Labels(_measures, p => Camera.Project(p, Width, Height), Scale, ToolbarLayout() is { } toolbar ? [toolbar.Bar] : null);

    private IReadOnlyList<ProblemMark> _problemMarks = [];
    private (IReadOnlyList<Vector3> Anchors, IReadOnlyList<bool> Shown)? _anchors;
    private IReadOnlySet<string>? _anchorsHidden;
    private IReadOnlyList<SectionPlane> _anchorsSections = [];
    private IReadOnlyList<LegendLine> _legend = [];
    private int? _markHover;

    /// <summary>
    /// A plane to draw on (a host command: sketch mode), or none. While there is one, a left click is a point on it
    /// (<see cref="PlaneClicked"/>), not a pick, and the pointer's point on it is reported as it moves
    /// (<see cref="PlanePointer"/>), so the host can draw and preview. Orbiting, panning and zooming are as ever.
    /// </summary>
    public Plane? DrawingPlane
    {
        get => _drawingPlane;
        set
        {
            _drawingPlane = value;
            Request();
        }
    }

    private Plane? _drawingPlane;

    /// <summary>A left click on the drawing plane: the point clicked, and the keys held.</summary>
    public event Action<Vector3, Modifiers>? PlaneClicked;

    /// <summary>A second plain click on the drawing plane soon after the first and near it (a double-click), after its
    /// <see cref="PlaneClicked"/>: the point clicked. Sketch mode opens a dimension to type over on it.</summary>
    public event Action<Vector3>? PlaneDoubleClicked;

    // The last plain click on the drawing plane, for a double-click there.
    private (double Time, double X, double Y)? _lastPlaneClick;

    // A click on the drawing plane, said; and if it's the second of a double-click, that too.
    private void PlaneClick(Vector3 point, double x, double y, Modifiers modifiers)
    {
        PlaneClicked?.Invoke(point, modifiers);
        if (_keyClicking)
        {
            // A click by a key is never half of a double-click (the keyboard pointer).
            _lastPlaneClick = null;
            return;
        }

        if (modifiers == Modifiers.None && _lastPlaneClick is { } last && Now - last.Time <= DoubleClick.TotalMilliseconds &&
            Math.Max(Math.Abs(x - last.X), Math.Abs(y - last.Y)) <= 2 * ClickSlop * Scale)
        {
            _lastPlaneClick = null;
            PlaneDoubleClicked?.Invoke(point);
            return;
        }

        _lastPlaneClick = modifiers == Modifiers.None ? (Now, x, y) : null;
    }

    /// <summary>
    /// Whether a press at a point of the drawing plane grabs something to drag (a host command: sketch mode's points and
    /// lines). If so, the press doesn't orbit: the drag is reported as <see cref="PlaneDragged"/>, and the release as
    /// <see cref="PlaneDropped"/>. A press let go without moving is still a click.
    /// </summary>
    public Func<Vector3, bool>? CanGrab { get; set; }

    /// <summary>
    /// A host command: what a left drag is in the host's mode now, ahead of the preset and Left drag orbits (Keys 3):
    /// <see cref="LeftDrag.Preset"/> (unset too) as the rows have it; <see cref="LeftDrag.Box"/>, a box whatever the
    /// setting (sketch mode's Select tool); <see cref="LeftDrag.Tool"/>, the tool's (a drawing or editing tool, Model edge,
    /// sketch mode before its plane is known, a reference image's two points): nothing moves and no box is drawn, the
    /// pointer's point on the plane is reported as it goes (<see cref="PlanePointer"/>), and where it is let go is a click.
    /// A chord, and a Mac's Ctrl with the main button (the right button's), are the preset's always.
    /// </summary>
    public Func<LeftDrag>? LeftDragIs { get; set; }

    // A left drag that is the tool's (LeftDragIs): let go, a click there.
    private bool _toolDrag;

    /// <summary>Something grabbed on the drawing plane is being dragged: where the pointer is on the plane.</summary>
    public event Action<Vector3>? PlaneDragged;

    /// <summary>What was grabbed is let go: where (null if off the plane), and whether it moved; if not, it was a click,
    /// and <see cref="PlaneClicked"/> follows.</summary>
    public event Action<Vector3?, bool, Modifiers>? PlaneDropped;

    private bool _grabbing, _grabMoved;

    /// <summary>The pointer's point on the drawing plane as it moves, or null when it leaves the view or the plane is
    /// edge-on.</summary>
    public event Action<Vector3?>? PlanePointer;

    /// <summary>Where a pixel's line of sight meets the drawing plane, if there is one and it does.</summary>
    public Vector3? OnPlane(double x, double y)
    {
        if (_drawingPlane is not { } plane)
        {
            return null;
        }

        var ray = Camera.RayThrough(x, y, Width, Height, _scene.Bounds);
        var facing = Vector3.Dot(plane.Normal, ray.Direction);
        if (MathF.Abs(facing) < 1e-6f)
        {
            return null;
        }

        var t = -(Vector3.Dot(plane.Normal, ray.Origin) + plane.D) / facing;
        return t > 0 ? ray.At(t) : null;
    }

    /// <summary>How long a pixel is at a point, in the scene's units: for snapping within a few pixels.</summary>
    public float WorldPerPixel(Vector3 at)
    {
        return Camera.PerPixel(at, Height);
    }

    /// <summary>The index in <see cref="Notes"/> of the note drawn over a point of the scene (its pill, as drawn), or
    /// null; the last in the list if several overlap. For the host to let a note be dragged.</summary>
    public int? NoteAt(Vector3 at)
    {
        if (Camera.Project(at, Width, Height) is not { } pointer)
        {
            return null;
        }

        for (var i = _notes.Count - 1; i >= 0; i--)
        {
            if (Camera.Project(_notes[i].At, Width, Height) is { } p && NoteLayout.Rect(p, _notes[i].Text, Scale).Contains(pointer.X, pointer.Y))
            {
                return i;
            }
        }

        return null;
    }
    private IReadOnlyList<Note> _notes = [];

    /// <summary>Items' bodies (a host command): each its own colour, and those hidden neither drawn nor picked, by item id.
    /// An item not here is drawn as one body in the plain face colour.</summary>
    public IReadOnlyDictionary<string, ItemBodies> Bodies
    {
        get => _bodies;
        set
        {
            _bodies = value;
            _anchors = null;
            RefreshHover();
            Request();
        }
    }

    private IReadOnlyDictionary<string, ItemBodies> _bodies = new Dictionary<string, ItemBodies>();

    /// <summary>Whether an element is of a hidden body.</summary>
    public bool Concealed(ElementRef e) => _bodies.Count > 0 && _bodies.GetValueOrDefault(e.Item)?.Conceals(e.Kind, e.Index) == true;

    /// <summary>Faces not drawn and not picked (a host command: peeling), so what is behind them shows.</summary>
    public IReadOnlySet<ElementRef> Peeled
    {
        get => _peeled;
        set
        {
            _peeled = value;
            RefreshHover();
            Request();
        }
    }

    /// <summary>The section plane, or none (a host command; its handle in the view moves it too).</summary>
    public SectionPlane? Section
    {
        get => _section;
        set
        {
            _section = value;
            RefreshHover();
            Request();
        }
    }

    /// <summary>The section box, or none (a host command; its six handles in the view move its faces). With a section
    /// plane too, both cut.</summary>
    public SectionBox? SectionBox
    {
        get => _sectionBox;
        set
        {
            _sectionBox = value;
            RefreshHover();
            Request();
        }
    }

    // Every plane that cuts: the section plane's, and the box's six.
    private IReadOnlyList<SectionPlane> Sections =>
        [.. _section is { } p ? [p] : Array.Empty<SectionPlane>(), .. _sectionBox?.Planes ?? []];

    /// <summary>Whether the view is orthographic (a view option): changing it keeps what's at the pivot, or the scene's
    /// middle, the same size.</summary>
    public bool Orthographic
    {
        get => Camera.Orthographic;
        set
        {
            if (value == Camera.Orthographic)
            {
                return;
            }

            _move = null;
            Camera.SetOrthographic(value, Anchor);
            CameraChanged?.Invoke();
            RefreshHover();
            Request();
        }
    }

    /// <summary>Whether edges hidden behind faces are drawn dashed (a view option).</summary>
    public bool HiddenEdges
    {
        get => _hiddenEdges;
        set
        {
            _hiddenEdges = value;
            Request();
        }
    }

    /// <summary>Whether the ground grid is drawn on Z = 0 (a host command; off until the host turns it on). It's never
    /// part of the scene: never picked, never fitted to.</summary>
    public bool ShowGrid
    {
        get => _showGrid;
        set
        {
            _showGrid = value;
            Request();
        }
    }

    /// <summary>Whether the origin and its X, Y and Z axes are drawn (a host command; off until the host turns it on).</summary>
    public bool ShowOrigin
    {
        get => _showOrigin;
        set
        {
            _showOrigin = value;
            Request();
        }
    }

    /// <summary>The printer's bed drawn on Z = 0, with its build height, or none (a host command). While there is one,
    /// a model too big for it is said so in the view (<see cref="BedFit"/>).</summary>
    public PrinterBed? Bed
    {
        get => _bed;
        set
        {
            _bed = value;
            _fit = null;
            Request();
        }
    }

    /// <summary>The items that are a print, by id (a host command): a sketch shown, or a face, isn't. Null: every item
    /// shown solid.</summary>
    public IReadOnlySet<string>? Printed
    {
        get => _printed;
        set
        {
            _printed = value;
            _fit = null;
            Request();
        }
    }

    /// <summary>The items that are open surfaces, by id (a host command): drawn with their two sides told apart, and never capped
    /// by a section.</summary>
    public IReadOnlySet<string> Surfaces
    {
        get => _surfaces;
        set
        {
            _surfaces = value;
            Request();
        }
    }

    private IReadOnlySet<string> _surfaces = new HashSet<string>();

    /// <summary>Regions tinted over the model, and the print bed's plane (a host command: the print checks').</summary>
    public IReadOnlyList<Tint> Tints
    {
        get => _tints;
        set
        {
            _tints = value;
            Request();
        }
    }

    /// <summary>Pictures to draw over (a host command: the reference images), never items: not picked, measured or
    /// fitted to.</summary>
    public IReadOnlyList<Drawing.PictureFrame> Pictures
    {
        get => _pictures;
        set
        {
            _pictures = value;
            Request();
        }
    }

    private IReadOnlyList<Drawing.PictureFrame> _pictures = [];
    private IReadOnlyList<Tint> _tints = [];
    private bool _showGrid, _showOrigin;
    private PrinterBed? _bed;
    private IReadOnlySet<string>? _printed;
    private BedFit? _fit; // worked out when the model shown or the bed changes, not every frame

    /// <summary>The model's bounds as modelled: the items printed, not hidden or ghosted (a Boolean's tool isn't the
    /// model), and where they are, not where an exploded view draws them.</summary>
    public Bounds ModelBounds => _scene.Items.Where(i => !_hidden.Contains(i.Id) && !_ghosts.ContainsKey(i.Id) && (_printed?.Contains(i.Id) ?? true))
                                       .Aggregate(Bounds.Empty, (b, i) => b.Union(i.Bounds));

    /// <summary>Whether the model shown would print on the bed, by its size: none if there's no bed.</summary>
    public BedFit BedFit => _bed is null ? BedFit.Fits : _fit ??= JudgeBed is { } judge ? judge(_bed, ModelBounds) : _bed.Check(ModelBounds);

    /// <summary>How the model is judged against the bed, where the host says it in its own words (a document's unit); null for
    /// the bed's own (<see cref="PrinterBed.Check"/>), in millimetres.</summary>
    public Func<PrinterBed, Bounds, BedFit>? JudgeBed
    {
        get => _judgeBed;
        set
        {
            _judgeBed = value;
            _fit = null;
            Request();
        }
    }

    private Func<PrinterBed, Bounds, BedFit>? _judgeBed;

    /// <summary>The time a still press takes to open the list of everything under the cursor.</summary>
    public static readonly TimeSpan LongPress = TimeSpan.FromMilliseconds(500);

    /// <summary>Whether the list of everything under the cursor is open.</summary>
    public bool StackOpen => _stack is not null;

    /// <summary>Opens the list of everything along the line of sight under the cursor (vision.md); a host may open it
    /// on a key. Each entry hovered is highlighted; clicking one picks it.</summary>
    public void OpenStack() => OpenStack(_hoverX, _hoverY);

    private void OpenStack(double x, double y)
    {
        if (double.IsNaN(x))
        {
            return;
        }

        var stack = PickAt(x, y, Filter).Stack;
        if (stack.Count == 0)
        {
            return;
        }

        (_stack, _stackX, _stackY, _stackHover) = ([.. stack.Take(MaxStack)], x, y, 0);
        SetHover(new PickResult(_stack[0], _stack), null);
        Request();
    }

    public void CloseStack()
    {
        if (_stack is not null)
        {
            (_stack, _stackHover, _stackFromPress) = (null, null, false);
            RefreshHover();
            Request();
        }
    }

    /// <summary>The most entries the list shows.</summary>
    public const int MaxStack = 12;

    /// <summary>Where the list is: its panel and its rows, near where it opened, inside the view.</summary>
    public (PixelRect Panel, PixelRect[] Rows)? StackLayout()
    {
        if (_stack is not { } stack)
        {
            return null;
        }

        var sc = (float)Scale;
        // Wider where the host gives each entry its measured words.
        float rowWidth = (ElementWords is null ? 170 : 320) * sc, rowHeight = 24 * sc, gap = 2 * sc, pad = 4 * sc;
        var width = rowWidth + 2 * pad;
        var height = stack.Count * rowHeight + (stack.Count - 1) * gap + 2 * pad;
        var x = (float)Math.Clamp(_stackX + 16 * sc, 4 * sc, Math.Max(4 * sc, Width - width - 4 * sc));
        var y = (float)Math.Clamp(_stackY + 16 * sc, 4 * sc, Math.Max(4 * sc, Height - height - 4 * sc));
        var rows = Enumerable.Range(0, stack.Count).Select(i => new PixelRect(x + pad, y + pad + i * (rowHeight + gap), rowWidth, rowHeight)).ToArray();
        return (new PixelRect(x, y, width, height), rows);
    }

    private string Describe(Hit h) =>
        $"{(ElementWords?.Invoke(h.Element) is { } words ? Capital(words) : $"{h.Element.Kind} {h.Element.Index}")}{(h.Visible ? "" : "  (hidden)")}";

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>A host command: an element in words ("face 3: flat, 40 × 30 mm"), for the list of what's under the pointer
    /// (pick by keys, piece C: one source of words with the host's list and its screen reader); unset, its kind and number.</summary>
    public Func<ElementRef, string?>? ElementWords { get; set; }

    /// <summary>
    /// Makes an element the hover, as the pointer over it would (a host's list moving among elements): highlighted and told
    /// (<see cref="HoverChanged"/>); null lets it go. The pointer's next move finds what's under it again.
    /// </summary>
    public void HoverOn(ElementRef? element)
    {
        if (element is not { } e || _scene.Find(e.Item) is not { } item || e.Index < 0 || e.Index >= item.Count(e.Kind))
        {
            SetHover(PickResult.None, null);
            return;
        }

        var hit = new Hit(e, item.BoundsOf(e.Kind, e.Index).Centre + _scene.OffsetOf(e.Item), 0, 0, true);
        SetHover(new PickResult(hit, [hit]), null);
    }

    private int? StackRowAt(double x, double y)
    {
        if (StackLayout() is not { } layout || !layout.Panel.Contains(x, y))
        {
            return null;
        }

        for (var i = 0; i < layout.Rows.Length; i++)
        {
            if (layout.Rows[i].Contains(x, y))
            {
                return i;
            }
        }

        return -1;
    }

    // ----- The section's handles: a dot at the end of a short shaft along a plane's normal, from the plane's middle (the
    // section plane's, in the scene) or the middle of a box's face.

    private IReadOnlyList<(Vector3 Centre, Vector3 Tip, Vector3 Normal)> HandlePoints()
    {
        if (_scene.Bounds.IsEmpty)
        {
            return [];
        }

        var handles = new List<(Vector3, Vector3, Vector3)>();
        (Vector3, Vector3, Vector3) At(Vector3 centre, Vector3 n) => (centre, centre + n * Camera.PerPixel(centre, Height) * (float)(60 * Scale), n);
        if (_section is { } plane)
        {
            var n = Vector3.Normalize(plane.Normal);
            var centre = _scene.Bounds.IsEmpty ? Vector3.Zero : _scene.Bounds.Centre;
            handles.Add(At(centre + n * (plane.Offset - Vector3.Dot(n, centre)), n));
        }

        if (_sectionBox is { } box)
        {
            var middle = (box.Min + box.Max) / 2;
            foreach (var face in box.Planes)
            {
                handles.Add(At(middle + face.Normal * (face.Offset - Vector3.Dot(face.Normal, middle)), face.Normal));
            }
        }

        return handles;
    }

    /// <summary>Where the section's handles are on screen: one for a plane, then one on each face of a box; empty if
    /// there's no section.</summary>
    public IReadOnlyList<PixelRect?> SectionHandles()
    {
        var size = (float)(16 * Scale);
        return [.. HandlePoints().Select(h => Camera.Project(h.Tip, Width, Height) is { } at ? new PixelRect(at.X - size / 2, at.Y - size / 2, size, size) : (PixelRect?)null)];
    }

    /// <summary>Where the section plane's handle is on screen, or null if there is no section plane.</summary>
    public PixelRect? SectionHandle() => _section is null ? null : SectionHandles().FirstOrDefault();

    private int? HandleAt(double x, double y)
    {
        var rects = SectionHandles();
        for (var i = rects.Count - 1; i >= 0; i--)
        {
            if (rects[i] is { } r && r.Contains(x, y))
            {
                return i;
            }
        }

        return null;
    }

    private void DragHandle(int index, double dx, double dy)
    {
        var handles = HandlePoints();
        if (index >= handles.Count)
        {
            return;
        }

        var h = handles[index];
        if (Camera.Project(h.Centre, Width, Height) is not { } p0 || Camera.Project(h.Centre + h.Normal, Width, Height) is not { } p1)
        {
            return;
        }

        // How far along the normal the pointer moved, from the normal's direction on screen.
        var along = p1 - p0;
        var squared = along.LengthSquared();
        if (squared < 1e-6f)
        {
            return; // the normal points at the eye: dragging can't say which way
        }

        var moved = (float)((dx * along.X + dy * along.Y) / squared);
        var depths = _scene.Bounds.Corners().Select(c => Vector3.Dot(h.Normal, c)).ToArray();
        if (_section is { } plane && index == 0)
        {
            var offset = Math.Clamp(plane.Offset + moved * plane.Normal.Length(), depths.Min(), depths.Max());
            _section = plane with { Offset = offset };
            SectionChanged?.Invoke(_section);
        }
        else if (_sectionBox is { } box)
        {
            // A box's face may go a little beyond the scene (where it starts), but not past the face opposite.
            var face = index - (_section is null ? 0 : 1);
            var slack = 0.05f * MathF.Max(SceneSize, 1e-3f);
            var offset = Math.Clamp(box.Planes[face].Offset + moved, depths.Min() - slack, depths.Max() + slack);
            _sectionBox = box.WithFace(face, offset, gap: 1e-3f * MathF.Max(SceneSize, 1));
            SectionBoxChanged?.Invoke(_sectionBox.Value);
        }

        Request();
    }

    // ----- Box selection

    /// <summary>What a box on screen selects: wholly inside it, or crossing it. Only what can be picked: not hidden
    /// or ghosted items, peeled faces or anything the section cuts away, and only the kinds the filter allows (or, given
    /// <paramref name="kinds"/>, those).</summary>
    public IReadOnlySet<ElementRef> InBox(PixelRect box, bool inside, ElementKinds? kinds = null)
    {
        var allowed = kinds ?? Filter;
        var result = new HashSet<ElementRef>();
        bool In(Vector2 p) => box.Contains(p.X, p.Y);

        // Whether a set of screen points, joined in order (closed if it is a triangle), meets the box.
        bool Meets(Vector2?[] points, bool closed)
        {
            if (points.Any(p => p is { } q && In(q)))
            {
                return true;
            }

            var count = closed ? points.Length : points.Length - 1;
            for (var i = 0; i < count; i++)
            {
                if (points[i] is { } a && points[(i + 1) % points.Length] is { } b && SegmentMeetsBox(a, b, box))
                {
                    return true;
                }
            }

            return closed && points.All(p => p is not null) && Contains(points.Select(p => p!.Value).ToArray(), new Vector2(box.X + box.Width / 2, box.Y + box.Height / 2));
        }

        foreach (var item in _scene.Items.Where(i => !_hidden.Contains(i.Id) && !_ghosts.ContainsKey(i.Id)))
        {
            // Where the item is drawn: moved by its offset in an exploded view.
            var offset = _scene.OffsetOf(item.Id);
            Vector2? Screen(Vector3 p) => Kept(p + offset) ? Camera.Project(p + offset, Width, Height) : null;
            if (allowed.HasFlag(ElementKinds.Vertices))
            {
                for (var v = 0; v < item.VertexCount; v++)
                {
                    if (Screen(item.Points[v]) is { } q && In(q))
                    {
                        result.Add(new ElementRef(item.Id, ElementKind.Vertex, v));
                    }
                }
            }

            if (allowed.HasFlag(ElementKinds.Edges))
            {
                for (var e = 0; e < item.EdgeCount; e++)
                {
                    var points = Enumerable.Range(item.EdgeSegments[e] * 2, (item.EdgeSegments[e + 1] - item.EdgeSegments[e]) * 2)
                        .Select(i => Screen(item.EdgePoint(i))).ToArray();
                    if (points.Length > 0 && (inside ? points.All(p => p is { } q && In(q)) : Meets(points, closed: false)))
                    {
                        result.Add(new ElementRef(item.Id, ElementKind.Edge, e));
                    }
                }
            }

            if (allowed.HasFlag(ElementKinds.Faces))
            {
                for (var f = 0; f < item.FaceCount; f++)
                {
                    var face = new ElementRef(item.Id, ElementKind.Face, f);
                    if (_peeled.Contains(face))
                    {
                        continue;
                    }

                    var hit = inside;
                    for (var t = item.FaceTriangles[f]; t < item.FaceTriangles[f + 1]; t++)
                    {
                        var (a, b, c) = item.Tree.Corners(t);
                        Vector2?[] corners = [Screen(a), Screen(b), Screen(c)];
                        if (inside && !corners.All(p => p is { } q && In(q)))
                        {
                            hit = false;
                            break;
                        }

                        if (!inside && Meets(corners, closed: true))
                        {
                            hit = true;
                            break;
                        }
                    }

                    if (hit && item.FaceTriangles[f + 1] > item.FaceTriangles[f])
                    {
                        result.Add(face);
                    }
                }
            }
        }

        // Nothing of a hidden body: it isn't drawn, so a box can't take it.
        if (_bodies.Count > 0)
        {
            result.RemoveWhere(Concealed);
        }

        return result;
    }

    /// <summary>Whether an element lies wholly beyond the section (cut away), so a click can't reach it: what a host's list
    /// says beside it. False with no section, or where any of it is kept.</summary>
    public bool CutAway(ElementRef e) =>
        (_section is not null || _sectionBox is not null) && _scene.Find(e.Item) is { } item && e.Index >= 0 && e.Index < item.Count(e.Kind) &&
        item.BoundsOf(e.Kind, e.Index).Moved(_scene.OffsetOf(e.Item)).Corners().All(p => !Kept(p));

    /// <summary>What's under the pointer found again where it is (a host's list put away, which had lit an element of its
    /// own): as after the scene or the camera changed under a still pointer.</summary>
    public void FindHoverAgain() => RefreshHover();

    private bool Kept(Vector3 p) => (_section is not { } plane || plane.Keeps(p)) && (_sectionBox is not { } box || box.Planes.All(f => f.Keeps(p)));

    private static bool SegmentMeetsBox(Vector2 a, Vector2 b, PixelRect r)
    {
        Vector2[] corners = [new(r.X, r.Y), new(r.X + r.Width, r.Y), new(r.X + r.Width, r.Y + r.Height), new(r.X, r.Y + r.Height)];
        for (var i = 0; i < 4; i++)
        {
            if (Cross(a, b, corners[i], corners[(i + 1) % 4]))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Cross(Vector2 p1, Vector2 p2, Vector2 q1, Vector2 q2)
    {
        static float Side(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        var d1 = Side(q1, q2, p1);
        var d2 = Side(q1, q2, p2);
        var d3 = Side(p1, p2, q1);
        var d4 = Side(p1, p2, q2);
        return d1 * d2 < 0 && d3 * d4 < 0;
    }

    private static bool Contains(Vector2[] triangle, Vector2 p)
    {
        static float Side(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        var (s1, s2, s3) = (Side(triangle[0], triangle[1], p), Side(triangle[1], triangle[2], p), Side(triangle[2], triangle[0], p));
        return (s1 >= 0 && s2 >= 0 && s3 >= 0) || (s1 <= 0 && s2 <= 0 && s3 <= 0);
    }

    private PixelRect BoxRect() =>
        new((float)Math.Min(_downX, _boxX), (float)Math.Min(_downY, _boxY), (float)Math.Abs(_boxX - _downX), (float)Math.Abs(_boxY - _downY));

    /// <summary>Shows the toolbar near the selection (a host command): these buttons beside a point in the scene, such
    /// as the centre of what is picked. No buttons or no point hides it.</summary>
    public void SetToolbar(IReadOnlyList<ToolbarItem> items, Vector3? anchor)
    {
        (_toolbar, _toolbarAnchor, _toolbarHover) = (items, anchor, null);
        Request();
    }

    /// <summary>Where the toolbar is on screen now, or null if it is hidden (or its point is behind the camera).</summary>
    public (PixelRect Bar, PixelRect[] Buttons)? ToolbarLayout() =>
        _toolbar.Count > 0 && _toolbarAnchor is { } anchor && Camera.Project(anchor, Width, Height) is { } at
            ? Toolbar.Layout(at, _toolbar.Count, Width, Height, Scale, Toolbar.WidthFor(_toolbar.Select(t => t.Label)))
            : null;

    private int? ToolbarButtonAt(double x, double y)
    {
        if (ToolbarLayout() is not { } layout || !layout.Bar.Contains(x, y))
        {
            return null;
        }

        for (var i = 0; i < layout.Buttons.Length; i++)
        {
            if (layout.Buttons[i].Contains(x, y))
            {
                return i;
            }
        }

        return -1; // on the bar, between buttons: still not the model
    }

    /// <summary>The scene to show (a host command). The first scene with something in it is fitted to the view.</summary>
    public SceneModel Scene
    {
        get => _scene;
        set
        {
            var first = _scene.Bounds.IsEmpty && !value.Bounds.IsEmpty;
            _scene = value;
            _fit = null;
            _anchors = null; // the marks' elements are found in the new scene, where it draws them
            if (first)
            {
                Camera.Pose = Fitting(Camera.Isometric);
                CameraChanged?.Invoke();
            }

            RefreshHover();
            Request();
        }
    }

    /// <summary>Elements drawn in the accent colour, such as the selection (a host command).</summary>
    public IReadOnlySet<ElementRef> Highlighted
    {
        get => _highlighted;
        set
        {
            _highlighted = value;
            Request();
        }
    }

    /// <summary>Items not drawn and not picked (a host command).</summary>
    public IReadOnlySet<string> Hidden
    {
        get => _hidden;
        set
        {
            _hidden = value;
            _fit = null;
            RefreshHover();
            Request();
        }
    }

    /// <summary>Which kinds of element hovering and picking find (the selection filter).</summary>
    public ElementKinds Filter { get; set; } = ElementKinds.All;

    public ViewerColours Colours
    {
        get => _colours;
        set
        {
            _colours = value;
            Request();
        }
    }

    /// <summary>Whether a camera move is under way.</summary>
    public bool Animating => _move is not null;

    /// <summary>Whether a frame has been asked for since the last was drawn (for a head that polls, such as the
    /// browser's animation-frame loop, rather than listening to <see cref="FrameRequested"/>).</summary>
    public bool FramePending { get; private set; } = true;

    // ----- Camera commands

    /// <summary>Looks at the whole scene from the current direction.</summary>
    public void FitAll(bool animate = true)
    {
        // The pictures to draw over too (they are never items): a picture brought in to draw over is in view once fitted.
        var all = ToFit;
        foreach (var corner in _pictures.SelectMany(p => p.Corners))
        {
            all = all.Including(corner);
        }

        Fit(all, animate);
    }

    // What a fit brings into view: the items where they're drawn, and not the marks drawn through them (Ghost.Through). A joint's far
    // limit is a mark, and with it in view the parts would be a speck; it may run off the view.
    private Bounds ToFit
    {
        get
        {
            var marks = _scene.Items.Where(i => _ghosts.GetValueOrDefault(i.Id)?.Through == true).Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
            var all = marks.Count == 0 ? _scene.Bounds
                : _scene.Items.Where(i => !marks.Contains(i.Id)).Aggregate(Bounds.Empty, (b, i) => b.Union(i.Bounds.Moved(_scene.OffsetOf(i.Id))));
            return all.IsEmpty ? _scene.Bounds : all;
        }
    }

    /// <summary>Looks at a box (for instance the selection's) from the current direction.</summary>
    public void Fit(Bounds box, bool animate = true)
    {
        if (!box.IsEmpty)
        {
            MoveTo(Camera.Fitting(box, Camera.Pose.Yaw, Camera.Pose.Pitch, Aspect, Camera.Pose.Roll), animate); // the roll kept
        }
    }

    /// <summary>Looks along a direction (from the eye towards the model) at the whole scene.</summary>
    public void LookAlong(Vector3 direction, bool animate = true) => MoveTo(Fitting(direction), animate);

    // ----- The view moved by keys (the roadmap's keys step 2): each a step from where the view was going, so presses in
    // quick succession add up exactly, and a run of them, each soon after the last, one step back as the wheel's is.

    /// <summary>
    /// Looks at the whole scene from a standard view (<see cref="StandardViews"/>): the keys', the chooser's and the
    /// palette's way in. The view cube's faces look the same way.
    /// </summary>
    /// <remarks>Upright: a standard view sets the roll to nought (the roll ruling in C15), as the cube's faces do.</remarks>
    public void Look(StandardView view, bool animate = true) => LookAlong(StandardViews.Direction(view), animate);

    /// <summary>
    /// Turns to look square at a face (the picked one, N): along its normal at <paramref name="at"/> (where it was clicked,
    /// in the scene's coordinates), or at the middle of its largest triangle where no click is known; from the side the
    /// view sees it from, the zoom kept, that point in the middle of the view and the pivot. Looking square at it already,
    /// it turns to look at it from the other side (as Onshape's N does pressed again). False, and nothing moves, where the
    /// face isn't one drawn.
    /// </summary>
    /// <remarks>Upright first; pressed again, the next of <see cref="SquareAgain"/>'s steps (the roll ruling).</remarks>
    public bool FaceOn(ElementRef face, Vector3? at = null)
    {
        if (face.Kind != ElementKind.Face || _scene.Find(face.Item) is not { } item || face.Index < 0 || face.Index >= item.FaceCount)
        {
            return false;
        }

        Finish();
        var reach = SceneSize + 1;
        Ray ray;
        if (at is { } point)
        {
            var direction = Camera.Orthographic ? Camera.Forward : Vector3.Normalize(point - Camera.Eye);
            ray = new Ray(point - direction * reach, direction);
        }
        else
        {
            // The largest triangle's middle, along its own normal from the side the view sees, so the ray meets it there.
            var (best, area) = (-1, -1f);
            for (var t = item.FaceTriangles[face.Index]; t < item.FaceTriangles[face.Index + 1]; t++)
            {
                var (a, b, c) = item.Tree.Corners(t);
                var size = Vector3.Cross(b - a, c - a).Length();
                if (size > area)
                {
                    (best, area) = (t, size);
                }
            }

            if (best < 0 || area <= 0)
            {
                return false;
            }

            var (p, q, r) = item.Tree.Corners(best);
            var middle = (p + q + r) / 3 + _scene.OffsetOf(face.Item);
            var n = Vector3.Normalize(Vector3.Cross(q - p, r - p));
            n = Vector3.Dot(n, Camera.Forward) > 0 ? -n : n;
            ray = new Ray(middle + n * reach, -n);
        }

        if (item.NormalAt(face.Index, Local(face.Item, ray)) is not { } normal)
        {
            return false;
        }

        // The point the ray was aimed at, on the face.
        var target = ray.Origin + ray.Direction * reach;
        var looking = -normal;
        var roll = 0f; // upright first
        if (Vector3.Dot(Camera.Forward, looking) > 1 - 1e-5f)
        {
            // Square to it already: the next of N's steps.
            (var flip, roll) = SquareAgain(Camera.Pose.Roll);
            looking = flip ? normal : looking;
        }

        var (yaw, pitch) = Camera.Looking(looking);
        var depth = MathF.Max(Vector3.Dot(target - Camera.Eye, Camera.Forward), 1e-3f);
        (_pivot, _pivotSet) = (target, true);
        MoveTo(new CameraPose(target - Camera.ForwardOf(yaw, pitch) * depth, yaw, pitch, Camera.Pose.Half, roll));
        return true;
    }

    /// <summary>
    /// N pressed again, looking square at the face already: upright, then rolled 90°, 180° and 270°, then from the other
    /// side, upright. The two settled rulings disagree (the keys batch's "again flips it", Onshape's; the roll ruling's "N
    /// again turns it in 90° steps"), so this reconciles them (conventions.md C15, <i>proposed</i>, 2 December 2026), in
    /// this one place, so it is cheap to change. Rolled to anything but a quarter turn, it is upright again.
    /// </summary>
    /// <returns>Whether to look from the other side, and the roll to look with.</returns>
    public static (bool OtherSide, float Roll) SquareAgain(float roll)
    {
        var degrees = Camera.Normalised(roll) * 180 / MathF.PI;
        var quarter = MathF.Round(degrees / 90);
        if (MathF.Abs(degrees - quarter * 90) > 0.5f)
        {
            return (false, 0);
        }

        return ((int)quarter) switch
        {
            0 => (false, MathF.PI / 2),
            1 => (false, MathF.PI),
            2 or -2 => (false, -MathF.PI / 2),
            _ => (true, 0),
        };
    }

    /// <summary>Zooms by wheel steps towards the middle of the view (positive in), as the wheel rolled forward zooms in,
    /// whatever way the maker has the wheel turned: a key says which way it zooms.</summary>
    public void ZoomStep(double steps)
    {
        if (steps == 0)
        {
            return;
        }

        Finish();
        Run();
        // About the keyboard pointer while it's out, as the wheel zooms about the mouse's; else about the middle.
        var (x, y) = _keyPointer && PointerAt is { } at ? at : (Width / 2.0, Height / 2.0);
        ZoomAt(x, y, (float)(1 - Math.Pow(0.85, Math.Clamp(steps, -5, 5))), hover: false);
        KeptPointer();
    }

    /// <summary>
    /// Turns the view about the point in the middle of it, at the depth of the scene's centre, by angles in degrees, as a
    /// drag that way does: <paramref name="right"/> positive as a drag to the right (about Z, which stays up), and
    /// <paramref name="up"/> positive as a drag upwards (about the view's horizontal), stopping at straight up and straight
    /// down as an orbit does. A turn of 90° or more is animated, so it can be followed; a smaller one is at once.
    /// </summary>
    /// <remarks>With a roll, a drag's directions are the rolled screen's, so these follow them (the roll ruling).</remarks>
    public void Turn(float right, float up)
    {
        Finish();
        var before = Camera.Pose;
        var pivot = Camera.Eye + Camera.Forward * Vector3.Dot(Middle - Camera.Eye, Camera.Forward);
        // As a drag that way on the rolled screen: right as a drag to the right, up as a drag upwards.
        var (levelRight, levelDown) = Camera.Level(right, -up);
        Camera.Orbit(pivot, -(float)levelRight * MathF.PI / 180, -(float)levelDown * MathF.PI / 180);
        var after = Camera.Pose;
        Camera.Pose = before;
        if (MathF.Max(MathF.Abs(right), MathF.Abs(up)) >= 90)
        {
            MoveTo(after);
            return;
        }

        Run();
        Go(after, animate: false);
        KeptPointer();
    }

    /// <summary>
    /// Rolls the view about the line of sight through the middle of the view by <paramref name="degrees"/>, positive
    /// turning the model clockwise as seen (Alt+Right; the roll ruling in C15). A quarter turn or more is animated, so it
    /// can be followed; a smaller one is at once, a run of them one step back.
    /// </summary>
    public void Roll(float degrees)
    {
        Finish();
        var roll = Camera.Normalised(Camera.Pose.Roll + degrees * MathF.PI / 180);
        // Steps that come round to upright are upright, not a whisker off it, so the level button goes.
        var after = Camera.Pose with { Roll = MathF.Abs(roll) < 1e-4f ? 0 : roll };
        if (MathF.Abs(degrees) >= 90)
        {
            MoveTo(after);
            return;
        }

        Run();
        Go(after, animate: false);
        KeptPointer();
    }

    /// <summary>Level the view: the roll taken away and nothing else (the angle, the zoom and the pivot kept), moved there
    /// smoothly. False, and nothing moves, where the view isn't rolled.</summary>
    public bool Level()
    {
        Finish();
        if (!Rolled)
        {
            return false;
        }

        MoveTo(Camera.Pose with { Roll = 0 });
        return true;
    }

    /// <summary>A status line's words for a roll in whole degrees (the roll ruling in C15): "Rolled 30°", anticlockwise
    /// with a minus sign ("Rolled −15°"). The app's and the VS Code viewer's alike.</summary>
    public static string RolledWords(int degrees) => degrees < 0 ? $"Rolled \u2212{-degrees}°" : $"Rolled {degrees}°";

    /// <summary>Whether a pixel is on the level button, which is there only while the view is rolled.</summary>
    public bool LevelButtonAt(double x, double y) => Rolled && ViewCube.LevelRect(Width, Scale).Contains(x, y);

    // Whether the pointer is over the level button; and the id a press on it is held by, as a press on the toolbar is.
    private bool _levelHover;
    private const string LevelDown = "\u0001level";

    /// <summary>Whether the view is rolled (or rolling to be) at all: where the level button is shown.</summary>
    public bool Rolled => Target.Roll != 0;

    /// <summary>The roll the view has, or is moving to, in whole degrees from −179 to 180, positive clockwise; "Rolled 30°"
    /// on the status line. Less than half a degree is said as 0, though the view is still rolled (<see cref="Rolled"/>).</summary>
    public int RollDegrees
    {
        get
        {
            var degrees = (int)MathF.Round(Camera.Normalised(Target.Roll) * 180 / MathF.PI);
            return degrees == -180 ? 180 : degrees;
        }
    }

    /// <summary>Slides the view by device-independent pixels, the model following (positive right and down, as on
    /// screen), at the depth of the scene's centre, as a drag pans.</summary>
    public void PanStep(double dx, double dy)
    {
        Finish();
        Run();
        var depth = MathF.Max(Vector3.Dot(Middle - Camera.Eye, Camera.Forward), 1e-3f);
        Camera.Pan(dx * Scale, dy * Scale, depth, Height);
        CameraChanged?.Invoke();
        KeptPointer();
        Request();
    }

    // What the keys turn and pan about: the scene's centre, or the pivot where nothing is drawn.
    private Vector3 Middle => _scene.Bounds.IsEmpty ? (_pivotSet ? _pivot : Vector3.Zero) : _scene.Bounds.Centre;

    // What the wheel and the trackpad turn, pan and zoom about: the pivot once one is set, else the scene's centre, or the
    // origin where nothing is drawn. An empty scene's bounds run from +infinity to -infinity, so their centre is NaN, and a
    // camera turned about NaN draws nothing, not even the grid and the origin a new document opens with.
    private Vector3 Anchor => _pivotSet ? _pivot : _scene.Bounds.IsEmpty ? Vector3.Zero : _scene.Bounds.Centre;

    // The scene's diagonal, 0 where nothing is drawn (an empty scene's is infinite, which would stop zooming in at all).
    private float SceneSize => _scene.Bounds.IsEmpty ? 0 : _scene.Bounds.Diagonal;

    // A move under way finished at once, so a step by a key is from where the view was going.
    private void Finish()
    {
        if (_move is { } m)
        {
            _move = null;
            Camera.Pose = m.To;
            CameraChanged?.Invoke();
        }
    }

    // A run of steps by the wheel or the keys, each soon after the last, is one step back.
    private void Run()
    {
        if (Now - _lastWheel > WheelRun.TotalMilliseconds)
        {
            Remember();
        }

        _lastWheel = Now;
    }

    public void MoveTo(CameraPose pose, bool animate = true)
    {
        Remember();
        Go(pose, animate);
    }

    // ----- Camera history

    /// <summary>How many views back are kept.</summary>
    public const int HistoryLength = 50;

    /// <summary>How long a pause ends a run of wheel steps, each run one step back.</summary>
    public static readonly TimeSpan WheelRun = TimeSpan.FromMilliseconds(600);

    /// <summary>Whether there's a view to go back to, or forward to again.</summary>
    public bool CanGoBack => _back.Count > 0;

    public bool CanGoForward => _forward.Count > 0;

    /// <summary>Goes back to the view before the last change (an orbit, a pan, a run of zooming, a fit, a view cube
    /// click, a double-click), as a browser goes back a page; animated.</summary>
    public void Back()
    {
        if (!_dragging) // a mouse's back button during a drag is ignored, on every head
        {
            Step(_back, _forward);
        }
    }

    /// <summary>Goes forward again to a view gone back from.</summary>
    public void Forward()
    {
        if (!_dragging)
        {
            Step(_forward, _back);
        }
    }

    /// <summary>
    /// The pointer lost (the head lost its capture, the window lost the focus, a browser's lostpointercapture): a drag of
    /// the view's own under way ends where it is, a box drawn is dropped and picks nothing, a tool's drag clicks nothing,
    /// and a long press is forgotten, so the next press starts afresh rather than finding a button still held. A handle,
    /// a grip or a sketch's grab is left to its own release.
    /// </summary>
    public void CancelPointer()
    {
        if (_grabbing || _handleDown || _gripDown is not null)
        {
            return;
        }

        if (_button is null && _buttons == Buttons.None)
        {
            return;
        }

        (_button, _buttons, _dragging, _drag, _toolDrag, _chord, _toolbarDown) = (null, Buttons.None, false, DragAction.None, false, false, null);
        (_cubeDown, _pressStart) = (null, double.NaN);
        Request();
    }

    private void Step(List<CameraPose> from, List<CameraPose> to)
    {
        if (from.Count == 0)
        {
            return;
        }

        var pose = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(Target);
        Go(pose, animate: true);
    }

    // Where the camera is going: the end of a move under way, or where it is.
    private CameraPose Target => _move is { } m ? m.To : Camera.Pose;

    /// <summary>Where the camera is going: the end of a move under way, or where it is. The view a maker has chosen, even
    /// while the camera is still on its way there.</summary>
    public CameraPose Destination => Target;

    // Keeps the view as it stands before a change, unless it's the one kept last; a new change forgets the views gone
    // back from, as a browser does.
    private void Remember()
    {
        var now = Target;
        _forward.Clear();
        if (_back.Count > 0 && _back[^1] == now)
        {
            return;
        }

        _back.Add(now);
        if (_back.Count > HistoryLength)
        {
            _back.RemoveAt(0);
        }
    }

    private void Go(CameraPose pose, bool animate)
    {
        if (animate)
        {
            _move = (Camera.Pose, pose, Now);
        }
        else
        {
            _move = null;
            Camera.Pose = pose;
            CameraChanged?.Invoke();
        }

        Request();
    }

    private float Aspect => (float)Width / Height;

    private CameraPose Fitting(Vector3 direction)
    {
        var (yaw, pitch) = Camera.Looking(direction);
        return Camera.Fitting(ToFit, yaw, pitch, Aspect);
    }

    // ----- From the head

    /// <summary>The drawing surface's size in device pixels, and device pixels per device-independent pixel.</summary>
    public void Resize(int width, int height, double scale)
    {
        (width, height) = (Math.Max(1, width), Math.Max(1, height));
        if ((width, height, scale) != (Width, Height, Scale))
        {
            var ratio = Scale > 0 ? scale / Scale : 1;
            (Width, Height, Scale) = (width, height, scale);
            if (_keyPointer && PointerAt is { } at)
            {
                // The keyboard pointer keeps its device-independent place: at a new scale its pixels are scaled with the
                // view's, so it stays over the same point of the model (the camera's picture is the same in
                // device-independent pixels); a view made smaller keeps it inside. What's under it is found again.
                (_hoverX, _hoverY) = (Math.Clamp(at.X * ratio, 0, width - 1), Math.Clamp(at.Y * ratio, 0, height - 1));
                if (_keyBox is { } corner)
                {
                    _keyBox = (Math.Clamp(corner.X * ratio, 0, width - 1), Math.Clamp(corner.Y * ratio, 0, height - 1));
                }

                KeptPointer();
            }

            Request();
        }
    }

    /// <summary>The head's drawing interface is ready (or ready again after the context was lost).</summary>
    public void GlReady(IGl gl)
    {
        try
        {
            _renderer = new Renderer(gl, _labels);
        }
        catch (Exception e)
        {
            Fail(e);
        }

        Request();
    }

    /// <summary>The drawing context has gone; its objects went with it.</summary>
    public void GlLost() => _renderer = null;

    private int _framesDrawn;

    /// <summary>How many frames have been drawn in full, without failing: the packaged app's start-up check reads it, to
    /// prove the view really drew (release.yml).</summary>
    public int FramesDrawn => Volatile.Read(ref _framesDrawn);

    /// <summary>Asks for a frame though nothing has changed: the view draws only when asked, so the start-up check asks
    /// for one once everything is ready, to see it drawn.</summary>
    public void Redraw() => Request();

    /// <summary>Draws a frame into the head's current framebuffer, advancing any camera move.</summary>
    public void Render()
    {
        FramePending = false;
        if (!double.IsNaN(_pressStart) && _buttons == Buttons.Left && !_dragging && !_handleDown && _stack is null)
        {
            if (Now - _pressStart >= LongPress.TotalMilliseconds)
            {
                // A long press opens the list; letting go over an entry then chooses it.
                _pressStart = double.NaN;
                OpenStack(_downX, _downY);
                _stackFromPress = _stack is not null;
            }
            else
            {
                Request(); // keep checking while the press lasts
            }
        }

        if (_move is { } m)
        {
            var t = (float)Math.Clamp((Now - m.Start) / MoveTime.TotalMilliseconds, 0, 1);
            var eased = t * t * (3 - 2 * t);
            Camera.Pose = CameraPose.Lerp(m.From, m.To, eased);
            if (t >= 1)
            {
                _move = null;
                RefreshHover();
            }

            CameraChanged?.Invoke();
        }

        if (_renderer is null || Failure is not null)
        {
            return;
        }

        try
        {
            var toolbar = ToolbarLayout() is { } layout ? new ToolbarFrame(_toolbar, layout.Bar, layout.Buttons, _toolbarHover) : null;
            var stack = StackLayout() is { } list ? new StackFrame([.. _stack!.Select(Describe)], list.Panel, list.Rows, _stackHover) : null;
            var points = HandlePoints();
            var rects = SectionHandles();
            var handles = points.Select((h, i) => rects[i] is { } rect ? new HandleFrame(rect, h.Centre, h.Tip, _handleDown ? _handleIndex == i : _handleHover == i) : null)
                                .OfType<HandleFrame>().ToList();
            var orbiting = _dragging && _drag == DragAction.Orbit && !_handleDown;
            var (notes, leaders) = DrawnNotes();
            _renderer.Draw(new FrameState(_scene, Camera, Width, Height, Scale, _highlighted, Hover.Top?.Element, _hidden,
                                          orbiting ? _pivot : null, CubeHover, _colours)
            {
                Toolbar = toolbar, Stack = stack, Box = Boxing ? new BoxFrame(BoxRect(), _boxX >= _downX) : KeyBoxFrame(), Handles = handles,
                Pointer = _keyPointer && PointerAt is { } pointer ? new PointerFrame((float)pointer.X, (float)pointer.Y) : null,
                Ghosts = _ghosts, Underlay = _underlay, Surfaces = _surfaces, Peeled = _peeled, Bodies = _bodies, Sections = Sections, HiddenEdges = _hiddenEdges, Marks = leaders.Count == 0 ? _marks : [.. _marks, .. leaders], Grips = _grips.Count == 0 ? [] : [.. GripMarks()], Notes = notes,
                Grid = _showGrid, Origin = _showOrigin, Bed = _bed, Warning = BedFit.Problem, Remark = BedFit.Note,
                Problems = _problemMarks.Count == 0 && _legend.Count == 0 ? null
                    : new ProblemFrame(_problemMarks, MarkAnchors, MarkLabels(), _markHover, LegendShown, MarksShown),
                Joins = _joins,
                Measures = _measures.Count == 0 ? null : new MeasureFrame(_measures, MeasureLabels()),
                Entry = _entry, Tints = _tints, Pictures = _pictures,
                Level = Rolled ? (ViewCube.LevelRect(Width, Scale), _levelHover) : null,
            });
            Interlocked.Increment(ref _framesDrawn);
        }
        catch (Exception e)
        {
            Fail(e);
        }

        if (_move is not null)
        {
            Request(); // the next step of the move
        }
    }

    private void Fail(Exception e)
    {
        Failure = $"The viewer can't draw: {e.Message}";
        _renderer = null;
        Failed?.Invoke(Failure);
    }

    /// <summary>
    /// A button pressed anywhere in the view, before anything else is done with it: the host takes the keyboard's focus
    /// to the view, away from any box it was typing in. In the browser the press reaches only the viewer's own canvas
    /// (C19's airspace), never Avalonia, so this is how the host hears of it in both heads.
    /// </summary>
    public event Action<Modifiers>? Pressed;

    /// <summary>The keys held at the pointer's last event (a press, a move, a release, the wheel), as the event said:
    /// truer than a latch kept from key presses, whose release is never seen when the window loses the focus with a key
    /// held (Alt+Tab).</summary>
    public Modifiers PointerKeys { get; private set; }

    /// <summary>
    /// A press in the box of text drawn in the view (<see cref="Entry"/>): where in its text, as a count of characters, for
    /// the host to put its caret there. The press is the box's alone: it isn't told as <see cref="Pressed"/> (the host would
    /// take the focus from the box it types into, closing it), nor picks, orbits or draws.
    /// </summary>
    public event Action<int>? EntryPressed;

    /// <summary>Where in the entry box's text a point is, as a count of characters (its nearest place between them), if
    /// the point is in the box as it's drawn; else null.</summary>
    public int? EntryAt(double x, double y)
    {
        if (_entry is not { } box || Camera.Project(box.At, Width, Height) is not { } at)
        {
            return null;
        }

        var rect = EntryLayout.Placed(box, at, Scale, Width, Height);
        return rect.Contains(x, y) ? EntryLayout.CaretAt(box, rect, x, Scale) : null;
    }

    public void PointerDown(double x, double y, PointerButton button, Modifiers modifiers = Modifiers.None)
    {
        PointerKeys = modifiers;
        if (!_keyClicking)
        {
            _mouseAt = (x, y);
        }

        DropKeyBox(); // a mouse's press ends a box being drawn by keys, taking nothing (a click by a key ends it first)
        if (button == PointerButton.Left && _button is null && EntryAt(x, y) is { } caret)
        {
            // Held as a press on nothing of the toolbar's, so the move and the release after it do nothing either.
            (_button, _toolbarDown) = (button, "");
            EntryPressed?.Invoke(caret);
            return;
        }

        Pressed?.Invoke(modifiers);
        if (_button is not null)
        {
            // A second button on a press of the view's own, before it has become a drag, makes a chord (FreeCAD's middle
            // with left orbits); after, or on anything else's press, it is ignored, and so is its release.
            if (_buttons != Buttons.None && !_dragging && !_buttons.HasFlag(Of(button)))
            {
                _buttons |= Of(button);
                _chord = true;
                _pressStart = double.NaN; // a chord is never a long press
            }

            return;
        }

        if (_stack is not null)
        {
            // With the list open, a press chooses an entry, or anywhere else closes it.
            if (button == PointerButton.Left && StackRowAt(x, y) is { } row && row >= 0)
            {
                var chosen = _stack[row];
                var stack = _stack;
                CloseStack();
                Picked?.Invoke(new PickResult(chosen, stack), modifiers);
            }
            else
            {
                CloseStack();
            }

            return;
        }

        // What the press takes, by the one rule a box and a jump by keys ask too (LeftPressTakes). The second press of a
        // double-click is the double-click's, even where the toolbar has appeared under it since the first (it shows beside
        // what that click picked or selected): it never presses a button the maker hadn't seen.
        var second = button == PointerButton.Left && SecondOfDouble(x, y, modifiers);
        var takes = button == PointerButton.Left ? LeftPressTakes(x, y, second) : LevelButtonAt(x, y) ? PressTaker.Level : PressTaker.View;
        if (takes == PressTaker.Level)
        {
            // The level button is on top of everything under it (a handle, a sketch's grab, the model): a left press is
            // for it, levelled when let go over it, as a toolbar's button is clicked; any other press does nothing there,
            // never the view's menu.
            (_button, _toolbarDown) = (button, button == PointerButton.Left ? LevelDown : "");
            return;
        }

        if (takes == PressTaker.Handle && HandleAt(x, y) is { } handle)
        {
            (_button, _handleDown, _handleIndex, _lastX, _lastY) = (button, true, handle, x, y);
            Request();
            return;
        }

        // A handle of the host's (Grips): a left press on its shape takes it, not the camera or a pick; the toolbar,
        // drawn over it, keeps its own buttons.
        if (takes == PressTaker.Grip && PressGrip(x, y, button, modifiers))
        {
            return;
        }

        if (takes == PressTaker.Grab)
        {
            // Sketch mode: a press on something that can be dragged drags it, not the camera.
            (_button, _grabbing, _grabMoved, _downX, _downY) = (button, true, false, x, y);
            return;
        }

        if (takes == PressTaker.Toolbar && ToolbarButtonAt(x, y) is { } onToolbar)
        {
            // A press on the toolbar is for the toolbar: no orbit, no pick.
            _button = button;
            _toolbarDown = onToolbar >= 0 ? _toolbar[onToolbar].Id : "";
            return;
        }

        _move = null; // the user takes over from any camera move
        _button = button;
        (_buttons, _chord) = (Of(button), false);
        _pressKeys = modifiers;
        _dragging = false;
        (_drag, _toolDrag) = (DragAction.None, false);
        (_downX, _downY, _lastX, _lastY) = (x, y, x, y);
        (_boxX, _boxY) = (x, y);
        // A long press lists what's under the pointer; with Shift (adding to the picks) it is a Shift+click or a box.
        _pressStart = button == PointerButton.Left && !modifiers.HasFlag(Modifiers.Shift) ? Now : double.NaN;
        if (_pressStart is var started && !double.IsNaN(started))
        {
            Request(); // the long press is checked as frames are drawn
        }
        _cubeDown = button == PointerButton.Left ? ViewCube.Pick(Camera, x, y, Width, Scale) : null;
        if (_cubeDown is null)
        {
            // Orbit about the point under the cursor, found when the button goes down; over empty space, the last pivot,
            // or the scene's centre at first (vision.md).
            var hit = PickAt(x, y, ElementKinds.Faces).Top;
            if (hit is { } h)
            {
                (_pivot, _pivotSet) = (h.Point, true);
            }
            else if (!_pivotSet)
            {
                _pivot = _scene.Bounds.IsEmpty ? Vector3.Zero : _scene.Bounds.Centre;
            }

            _panDepth = MathF.Max(Vector3.Dot(_pivot - Camera.Eye, Camera.Forward), 1e-3f);
        }
    }

    /// <summary>What a left press takes before the model and empty space do, in the order a press asks.</summary>
    public enum PressTaker
    {
        View,
        Entry,
        Level,
        Handle,
        Grip,
        Grab,
        Toolbar,
        Cube,
    }

    // What a left press at a pixel takes, in the order PointerDown asks: the box of text drawn in the view, the level
    // button, a section's handle, a host's handle (not under the toolbar's buttons), a sketch's grab (the second press of a
    // double-click's even over the toolbar), the toolbar, the view cube, else the view itself (the model or empty space).
    // The one rule: the keyboard pointer asks it too, so a jump never lands where a press would be something else's, and a
    // box by keys never starts where a dragged one wouldn't.
    /// <summary>What a left press at a pixel would take (the one rule <see cref="PointerDown"/> follows): for the host's words
    /// on what a click by a key there would do, where nothing of the model is hovered.</summary>
    public PressTaker PressTakes(double x, double y) => LeftPressTakes(x, y, second: false);

    /// <summary>The toolbar's button at a pixel, or null.</summary>
    public ToolbarItem? ToolbarItemAt(double x, double y) => ToolbarButtonAt(x, y) is { } i && i >= 0 && i < _toolbar.Count ? _toolbar[i] : null;

    private PressTaker LeftPressTakes(double x, double y, bool second)
    {
        if (EntryAt(x, y) is not null)
        {
            return PressTaker.Entry;
        }

        if (LevelButtonAt(x, y))
        {
            return PressTaker.Level;
        }

        if (HandleAt(x, y) is not null)
        {
            return PressTaker.Handle;
        }

        var onToolbar = ToolbarButtonAt(x, y);
        if (onToolbar is null && GripAt(x, y) is { } grip && _grips.Any(g => g.Id == grip))
        {
            return PressTaker.Grip;
        }

        if (_drawingPlane is not null && CanGrab is { } canGrab && (second || onToolbar is null) && OnPlane(x, y) is { } grabbed && canGrab(grabbed))
        {
            return PressTaker.Grab;
        }

        if (!second && onToolbar is not null)
        {
            return PressTaker.Toolbar;
        }

        return ViewCube.Pick(Camera, x, y, Width, Scale) is not null ? PressTaker.Cube : PressTaker.View;
    }

    public void PointerMove(double x, double y, Modifiers modifiers = Modifiers.None)
    {
        PointerKeys = modifiers;
        if (!_movingByKeys)
        {
            // A move to where the mouse already was isn't one (Windows sends them as a window is activated or the cursor
            // changes): while the keyboard pointer is out it would take the pointer back and end a box by keys.
            if (_keyPointer && _mouseAt == (x, y))
            {
                return;
            }

            // The mouse moved: it is over the view, and a box being drawn by keys gives way to it (the keyboard pointer).
            (_mouseAt, _mouseOut) = ((x, y), false);
            DropKeyBox();
        }

        if (_toolbarDown is not null)
        {
            return;
        }

        if (MoveGrip(x, y, modifiers))
        {
            return;
        }

        if (_grabbing)
        {
            _grabMoved |= Math.Abs(x - _downX) > ClickSlop || Math.Abs(y - _downY) > ClickSlop;
            if (_grabMoved && OnPlane(x, y) is { } point)
            {
                PlaneDragged?.Invoke(point);
            }

            return;
        }

        if (_handleDown)
        {
            DragHandle(_handleIndex ?? 0, x - _lastX, y - _lastY);
            (_lastX, _lastY) = (x, y);
            return;
        }

        if (_stack is not null && _button is null || _stackFromPress)
        {
            // Over the list: each entry hovered is highlighted.
            var row = StackRowAt(x, y);
            var hovered = row is >= 0 ? row : null;
            if (hovered != _stackHover)
            {
                _stackHover = hovered;
                if (hovered is { } i)
                {
                    SetHover(new PickResult(_stack![i], _stack), null);
                }

                Request();
            }

            return;
        }

        if (_button is { } button)
        {
            if (!_dragging && !StillAClick(x - _downX, y - _downY, Scale))
            {
                _dragging = _cubeDown is null; // a drag that starts on the cube does nothing
                _pressStart = double.NaN;      // and a moving press isn't a long one
                // What the drag does is the preset's, by the buttons down now and the keys held as the first went down
                // (Navigation), and it stays so until they are let go, whatever keys come and go meanwhile.
                _drag = _dragging ? DragOf(_buttons, _pressKeys) : DragAction.None;
                if (_dragging && _buttons == Buttons.Left && !_pressKeys.HasFlag(Modifiers.Menu))
                {
                    switch (LeftDragIs?.Invoke() ?? LeftDrag.Preset)
                    {
                        case LeftDrag.Box:
                            _drag = DragAction.Box;
                            break;
                        case LeftDrag.Tool:
                            (_drag, _toolDrag) = (DragAction.None, true);
                            break;
                    }
                }
                if (_drag is not (DragAction.None or DragAction.Box))
                {
                    Remember(); // an orbit, a pan or a zoom is one step back
                }
            }

            if (Boxing)
            {
                (_boxX, _boxY) = (x, y);
                Request();
            }
            else if (_toolDrag && _drawingPlane is not null)
            {
                PlanePointer?.Invoke(OnPlane(x, y)); // the tool's preview follows the drag, as it follows the pointer
            }
            else if (_dragging && _drag != DragAction.None)
            {
                Dragged(x - _lastX, y - _lastY);
                CameraChanged?.Invoke();
                Request();
            }

            (_lastX, _lastY) = (x, y);
            return;
        }

        UpdateHover(x, y);
    }

    private static Buttons Of(PointerButton button) => button switch
    {
        PointerButton.Left => Buttons.Left,
        PointerButton.Middle => Buttons.Middle,
        _ => Buttons.Right,
    };

    // What a drag with these buttons and keys does. On a Mac, Ctrl with the main button is the platform's right button
    // (its click is the menu), so its drag is the right button's, without the Ctrl.
    private DragAction DragOf(Buttons buttons, Modifiers keys) =>
        buttons == Buttons.Left && keys.HasFlag(Modifiers.Menu)
            ? Navigation.Drag(Buttons.Right, keys & ~(Modifiers.Control | Modifiers.Menu))
            : Navigation.Drag(buttons, keys);

    // A drag of the view, by the pixels moved since the last: an orbit about the pivot, a pan at its depth, or a zoom
    // towards it (up, in).
    private void Dragged(double dx, double dy)
    {
        switch (_drag)
        {
            case DragAction.Orbit:
                var perPixel = (float)(0.008 / Scale);
                var (lx, ly) = Camera.Level(dx, dy); // as the maker sees it move on the rolled screen
                Camera.Orbit(_pivot, -(float)lx * perPixel, -(float)ly * perPixel);
                break;
            case DragAction.Roll:
                // A dial turned about the view's middle: the model turns as the pointer goes round it.
                var (cx, cy) = (Width / 2.0, Height / 2.0);
                var before = Math.Atan2(_lastY - cy, _lastX - cx);
                var after = Math.Atan2(_lastY + dy - cy, _lastX + dx - cx);
                Camera.Pose = Camera.Pose with { Roll = Camera.Normalised(Camera.Pose.Roll + (float)(after - before)) };
                break;
            case DragAction.Pan:
                Camera.Pan(dx, dy, _panDepth, Height);
                break;
            case DragAction.Zoom:
                // A wheel's step for every ScrollStep pixels dragged, so a drag up and back down again ends where it began.
                var steps = -dy / (ScrollStep * Scale);
                Camera.Zoom(_pivot, (float)(1 - Math.Pow(0.85, steps)), MathF.Max(SceneSize * 1e-4f, 1e-5f));
                break;
        }
    }

    public void PointerUp(double x, double y, PointerButton button, Modifiers modifiers)
    {
        PointerKeys = modifiers;
        if (_buttons.HasFlag(Of(button)) && _buttons != Of(button))
        {
            // One button of a chord let go: the drag holds until the last of them is.
            _buttons &= ~Of(button);
            if (_button == button)
            {
                _button = _buttons.HasFlag(Buttons.Middle) ? PointerButton.Middle : _buttons.HasFlag(Buttons.Left) ? PointerButton.Left : PointerButton.Right;
            }

            return;
        }

        if (_button != button)
        {
            return;
        }

        _buttons = Buttons.None;

        if (ReleaseGrip(modifiers))
        {
            UpdateHover(x, y);
            return;
        }

        if (_grabbing)
        {
            var moved = _grabMoved;
            (_button, _grabbing, _grabMoved) = (null, false, false);
            var at = OnPlane(x, y);
            PlaneDropped?.Invoke(at, moved, modifiers);
            if (!moved && modifiers.HasFlag(Modifiers.Menu))
            {
                MenuRequested?.Invoke(PickAt(x, y, ElementKinds.All), x, y); // Ctrl+click on a Mac: the menu, not a click
            }
            else if (!moved && at is { } point)
            {
                PlaneClick(point, x, y, modifiers);
            }

            UpdateHover(x, y);
            Request();
            return;
        }

        if (_toolbarDown is { } down)
        {
            _button = null;
            _toolbarDown = null;
            if (down == LevelDown)
            {
                if (LevelButtonAt(x, y))
                {
                    Level();
                }
            }
            else if (down.Length > 0 && ToolbarButtonAt(x, y) is { } at && at >= 0 && _toolbar[at].Id == down)
            {
                ToolbarClicked?.Invoke(down);
            }

            Request();
            return;
        }

        _pressStart = double.NaN;
        if (_handleDown)
        {
            (_button, _handleDown) = (null, false);
            RefreshHover();
            Request();
            return;
        }

        if (_stackFromPress)
        {
            // The list opened from this press: letting go over an entry chooses it; elsewhere, the list stays open.
            _button = null;
            _stackFromPress = false;
            if (StackRowAt(x, y) is { } row && row >= 0 && _stack is { } stack)
            {
                var chosen = stack[row];
                CloseStack();
                Picked?.Invoke(new PickResult(chosen, stack), modifiers);
            }

            return;
        }

        if (Boxing)
        {
            (_button, _dragging, _drag) = (null, false, DragAction.None);
            (_boxX, _boxY) = (x, y);
            LastBox = (BoxRect(), x >= _downX);
            // The keys held as the box began say what it does to the picks (Shift adds, Ctrl toggles, none replaces),
            // never those held as it was let go.
            BoxPicked?.Invoke(InBox(BoxRect(), inside: x >= _downX), _pressKeys);
            Request();
            return;
        }

        // A left press let go without moving, Shift or not, is a click: only a drag draws a box. A chord is never a click.
        var click = (!_dragging || _toolDrag) && !_chord;
        (_chord, _toolDrag) = (false, false);
        _drag = DragAction.None;
        var cube = _cubeDown;
        _button = null;
        _dragging = false;
        _cubeDown = null;
        // The menu (C15; the clicks settled by the owner, 24 November 2026): a right-click, or a left one with the platform's menu key held (Ctrl on a Mac), let go
        // where it went down, within the click's slop, however long it was held. Never on the press, so a drag with the
        // same button never opens it; never on the view cube.
        if (click && cube is null && (button == PointerButton.Right || button == PointerButton.Left && (modifiers | _pressKeys).HasFlag(Modifiers.Menu)))
        {
            _lastClick = null;
            MenuRequested?.Invoke(PickAt(x, y, ElementKinds.All), x, y);
            UpdateHover(x, y);
            Request();
            return;
        }

        if (click && button == PointerButton.Middle)
        {
            // A double click of the middle button fits everything in the view (the common core's mouse table).
            if (_lastMiddle is { } m && Now - m.Time <= DoubleClick.TotalMilliseconds && Math.Max(Math.Abs(x - m.X), Math.Abs(y - m.Y)) <= 2 * ClickSlop * Scale)
            {
                _lastMiddle = null;
                FitAll();
            }
            else
            {
                _lastMiddle = (Now, x, y);
            }
        }

        if (click && button == PointerButton.Left)
        {
            if (cube is { } region)
            {
                if (ViewCube.Pick(Camera, x, y, Width, Scale) == region)
                {
                    // A face of the cube sets the roll to nought, as a standard view does (Look).
                    LookAlong(-region);
                }
            }
            else if (_drawingPlane is not null)
            {
                if (OnPlane(x, y) is { } point)
                {
                    PlaneClick(point, x, y, modifiers);
                }
            }
            else if (DoubleClickFaces && !_keyClicking && modifiers == Modifiers.None && _lastClick is { } last && Now - last.Time <= DoubleClick.TotalMilliseconds &&
                     Math.Max(Math.Abs(x - last.X), Math.Abs(y - last.Y)) <= 2 * ClickSlop * Scale)
            {
                // A double-click: the first click picked; the second is the host's if it takes it (what's under it, of
                // any kind: sketch mode entered on a sketch's lines), else it turns to face the surface rather than pick again.
                _lastClick = null;
                if (DoubleClickTaken?.Invoke(PickAt(x, y, ElementKinds.All)) != true)
                {
                    FaceOn(x, y);
                }
            }
            else
            {
                _lastClick = modifiers == Modifiers.None && !_keyClicking ? (Now, x, y) : null;
                LastClickAt = (x, y);
                Picked?.Invoke(PickAt(x, y, Filter), modifiers);
            }
        }

        UpdateHover(x, y);
        Request();
    }

    /// <summary>Whether a quick second click in the same place turns the view to face the surface (a double-click).
    /// Off while a click is wanted for itself each time: choosing edges or faces, where a second click on one picked
    /// takes it away again, and must never be taken for half of a double-click.</summary>
    public bool DoubleClickFaces { get; set; } = true;

    /// <summary>A host command: whether a double-click on the model (with <see cref="DoubleClickFaces"/> on) is the host's,
    /// given everything under it, nearest first, of every kind whatever the filter. True, and the view doesn't turn to face
    /// the surface: the host has done something with it (Swarf enters sketch mode on a sketch's lines). Unset, or false,
    /// and a double-click faces the surface, as it always has.</summary>
    public Func<PickResult, bool>? DoubleClickTaken { get; set; }

    // Whether a press is the second of a double-click: plain, soon after a plain click on the model (where double-clicks
    // are on) or on the drawing plane, and near it, as the release will judge it.
    private bool SecondOfDouble(double x, double y, Modifiers modifiers)
    {
        if (_keyClicking)
        {
            return false; // a click by a key is never half of a double-click (the keyboard pointer)
        }

        bool Near((double Time, double X, double Y)? last) =>
            last is { } l && Now - l.Time <= DoubleClick.TotalMilliseconds && Math.Max(Math.Abs(x - l.X), Math.Abs(y - l.Y)) <= 2 * ClickSlop * Scale;
        return modifiers == Modifiers.None && ((DoubleClickFaces && Near(_lastClick)) || (_drawingPlane is not null && Near(_lastPlaneClick)));
    }

    /// <summary>How soon a second click makes a double-click.</summary>
    public static readonly TimeSpan DoubleClick = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// Turns to look straight at the surface under a pixel (a double-click on it): along its normal there, on the side
    /// it was seen from, with that point in the middle of the view and the zoom kept; the point becomes the pivot.
    /// False, and nothing moves, where there's no face.
    /// </summary>
    public bool FaceOn(double x, double y)
    {
        if (PickAt(x, y, ElementKinds.Faces).Top is not { Element.Kind: ElementKind.Face } hit ||
            _scene.Find(hit.Element.Item)?.NormalAt(hit.Element.Index, Local(hit.Element.Item, Camera.RayThrough(x, y, Width, Height, _scene.Bounds))) is not { } normal)
        {
            return false;
        }

        var (yaw, pitch) = Camera.Looking(-normal);
        var depth = MathF.Max(Vector3.Dot(hit.Point - Camera.Eye, Camera.Forward), 1e-3f);
        (_pivot, _pivotSet) = (hit.Point, true);
        MoveTo(new CameraPose(hit.Point - Camera.ForwardOf(yaw, pitch) * depth, yaw, pitch, Camera.Pose.Half));
        return true;
    }

    /// <summary>A ray as an item sees it: taken back by the offset it's drawn at.</summary>
    private Ray Local(string item, Ray ray) => ray with { Origin = ray.Origin - _scene.OffsetOf(item) };

    /// <summary>The pointer left the viewer.</summary>
    public void PointerLeave()
    {
        (_mouseOut, _mouseAt) = (true, null);
        if (_keyPointer)
        {
            return; // the keyboard pointer is still where it was, and so is what's under it
        }

        if (_button is null)
        {
            SetHover(PickResult.None, null);
            if (_markHover is not null)
            {
                _markHover = null;
                MarkHovered?.Invoke(null);
                Request();
            }
        }
    }

    /// <summary>How far a scroll of one step moves the view, in device-independent pixels, where a trackpad's two fingers
    /// orbit or pan: as a drag of that many pixels does. A zoom drag takes a wheel's step for each.</summary>
    public const double ScrollStep = 50;

    /// <summary>The wheel turned (or a trackpad scrolled), by steps rolled away from the maker: it zooms towards the point
    /// under the cursor, in or out as the maker's <see cref="Navigation"/> has the wheel (SOLIDWORKS's forward zooms out).
    /// Where the maker has a trackpad (<see cref="NavigationSettings.Trackpad"/>), two fingers moved by
    /// <paramref name="deltaX"/> and <paramref name="delta"/> steps orbit as a drag that way does, with Shift they pan, and
    /// only with Ctrl held (as Windows and the browsers send a trackpad's pinch) does it zoom. Alt with it steps through
    /// what's under the cursor, either way.</summary>
    public void Wheel(double x, double y, double delta, Modifiers modifiers = Modifiers.None, double deltaX = 0)
    {
        PointerKeys = modifiers;
        if (Navigation.Trackpad && !modifiers.HasFlag(Modifiers.Alt) && !modifiers.HasFlag(Modifiers.Control))
        {
            Scrolled(x, y, deltaX, delta, orbit: !modifiers.HasFlag(Modifiers.Shift));
            return;
        }

        if (delta == 0)
        {
            return;
        }

        // The pinch a trackpad sends as Ctrl with the scroll zooms in as the fingers part, whatever way the wheel is set.
        if (!Navigation.ForwardZoomsIn && !modifiers.HasFlag(Modifiers.Alt) && !(Navigation.Trackpad && modifiers.HasFlag(Modifiers.Control)))
        {
            delta = -delta;
        }

        if (modifiers.HasFlag(Modifiers.Alt))
        {
            // Alt and the wheel step through everything under the cursor (vision.md), opening the list first.
            if (_stack is null)
            {
                OpenStack(x, y);
                return;
            }

            var next = ((_stackHover ?? 0) + (delta > 0 ? -1 : 1) + _stack.Count) % _stack.Count;
            _stackHover = next;
            SetHover(new PickResult(_stack[next], _stack), null);
            Request();
            return;
        }

        _move = null;
        // A run of wheel steps, each soon after the last, is one step back.
        if (Now - _lastWheel > WheelRun.TotalMilliseconds)
        {
            Remember();
        }

        _lastWheel = Now;
        var steps = Math.Clamp(delta, -5, 5);
        var fraction = (float)(1 - Math.Pow(0.85, steps)); // in steps out exactly undo steps in
        ZoomAt(x, y, fraction);
    }

    /// <summary>A pinch (a Mac's touchpad magnifying, or two fingers on a touch screen): zooms about the point between the
    /// fingers by <paramref name="magnification"/> (0.1 is a tenth larger; negative, smaller), as the wheel zooms, never
    /// through the model. Each pinch's run is one step back, as the wheel's is.</summary>
    public void Magnify(double x, double y, double magnification)
    {
        if (magnification == 0 || double.IsNaN(magnification))
        {
            return;
        }

        _move = null;
        if (Now - _lastWheel > WheelRun.TotalMilliseconds)
        {
            Remember();
        }

        _lastWheel = Now;
        var m = Math.Clamp(magnification, -0.5, 1);
        ZoomAt(x, y, (float)(m / (1 + m)));
    }

    // Zooms a fraction of the way towards the point under the pointer (or the view's middle, where the maker zooms
    // there), or a point at the pivot's depth along that line of sight.
    private void ZoomAt(double x, double y, float fraction, bool hover = true)
    {
        var (atX, atY) = Navigation.ZoomToPointer ? (x, y) : (Width / 2.0, Height / 2.0);
        var ray = Camera.RayThrough(atX, atY, Width, Height, _scene.Bounds);
        var hit = PickAt(atX, atY, ElementKinds.Faces).Top;
        var depth = MathF.Max(Vector3.Dot(Anchor - Camera.Eye, Camera.Forward), 1e-3f);
        var target = hit?.Point ?? ray.At(depth / MathF.Max(Vector3.Dot(ray.Direction, Camera.Forward), 1e-3f));
        // No nearer than a ten-thousandth of the scene's size: close enough to see anything, far enough to stay precise.
        Camera.Zoom(target, fraction, MathF.Max(SceneSize * 1e-4f, 1e-5f));
        CameraChanged?.Invoke();
        if (hover)
        {
            UpdateHover(x, y);
        }

        Request();
    }

    // A trackpad's two fingers: they orbit as a drag of ScrollStep pixels a step does, about the point under the pointer
    // as the run of them began (or the last pivot); with Shift they slide the view as a scrolled page does, the point
    // under the pointer (or at the pivot's depth) keeping pace. A run of them is one step back.
    private void Scrolled(double x, double y, double dx, double dy, bool orbit)
    {
        if (dx == 0 && dy == 0)
        {
            return;
        }

        _move = null;
        var hit = PickAt(x, y, ElementKinds.Faces).Top;
        if (Now - _lastWheel > WheelRun.TotalMilliseconds)
        {
            Remember();
            if (orbit && hit is { } h)
            {
                (_pivot, _pivotSet) = (h.Point, true);
            }
        }

        _lastWheel = Now;
        if (orbit)
        {
            var perPixel = (float)(0.008 * ScrollStep);
            var (lx, ly) = Camera.Level(dx, dy);
            Camera.Orbit(Anchor, -(float)lx * perPixel, -(float)ly * perPixel);
            CameraChanged?.Invoke();
            UpdateHover(x, y);
            Request();
            return;
        }

        var at = hit?.Point ?? Anchor;
        var depth = MathF.Max(Vector3.Dot(at - Camera.Eye, Camera.Forward), 1e-3f);
        Camera.Pan(dx * ScrollStep * Scale, dy * ScrollStep * Scale, depth, Height);
        CameraChanged?.Invoke();
        UpdateHover(x, y);
        Request();
    }

    /// <summary>Where the last click on the model was, in pixels: what a click the filter found nothing under can be
    /// looked at again for (choosing edges, a click on a face's middle, is said rather than lost).</summary>
    public (double X, double Y)? LastClickAt { get; private set; }

    /// <summary>The last box drawn, and whether it took what was wholly inside it: looked at again as the click is.</summary>
    public (PixelRect Box, bool Inside)? LastBox { get; private set; }

    /// <summary>The ghosted item under the pointer where nothing that can be picked is (C17), or null: never picked, never
    /// highlighted, only told, so the host can say how to select what it is part of. <see cref="HoverChanged"/> is raised
    /// when it changes.</summary>
    public string? GhostHover { get; private set; }

    /// <summary>The ghosted item under a pixel, or null: by the same ray cast as a pick, through what's cut away, peeled or
    /// of a hidden body as a pick is; and only where it is what's drawn in front, so a solid face of an item drawn solid
    /// nearer along the line of sight (one the filter won't let be picked included) hides it.</summary>
    public string? GhostAt(double x, double y)
    {
        if (_ghosts.Count == 0 || _scene.Items.Count == 0)
        {
            return null;
        }

        var ray = Camera.RayThrough(x, y, Width, Height, _scene.Bounds);
        var tolerance = Camera.Tolerance((float)(PickRadius * Scale), Height);
        Func<ElementRef, Vector3, bool>? keep = _section is null && _sectionBox is null && _peeled.Count == 0 && !_bodies.Values.Any(b => b.Hidden.Count > 0)
            ? null
            : (e, p) => Kept(p) && !(e.Kind == ElementKind.Face && _peeled.Contains(e)) && !Concealed(e);
        if (_scene.Pick(ray, tolerance, ElementKinds.Faces, id => _ghosts.ContainsKey(id) && !_hidden.Contains(id), keep).Top is not { } ghost)
        {
            return null;
        }

        var solid = _scene.Pick(ray, tolerance, ElementKinds.Faces, id => !_ghosts.ContainsKey(id) && !_hidden.Contains(id), keep).Top;
        return solid is { } front && front.Distance <= ghost.Distance ? null : ghost.Element.Item;
    }

    /// <summary>What is under a pixel, by the scene's ray cast (C18).</summary>
    public PickResult PickAt(double x, double y, ElementKinds kinds)
    {
        if (_scene.Items.Count == 0)
        {
            return PickResult.None;
        }

        var ray = Camera.RayThrough(x, y, Width, Height, _scene.Bounds);
        Func<string, bool>? include = _hidden.Count == 0 && _ghosts.Count == 0 ? null : id => !_hidden.Contains(id) && !_ghosts.ContainsKey(id);
        // What's cut away, peeled or of a hidden body isn't there to pick, nor does it hide what's behind it.
        Func<ElementRef, Vector3, bool>? keep = _section is null && _sectionBox is null && _peeled.Count == 0 && !_bodies.Values.Any(b => b.Hidden.Count > 0)
            ? null
            : (e, p) => Kept(p) && !(e.Kind == ElementKind.Face && _peeled.Contains(e)) && !Concealed(e);
        return _scene.Pick(ray, Camera.Tolerance((float)(PickRadius * Scale), Height), kinds, include, keep);
    }

    private void UpdateHover(double x, double y)
    {
        (_hoverX, _hoverY) = (x, y);
        if (_drawingPlane is not null)
        {
            PlanePointer?.Invoke(OnPlane(x, y));
        }

        HoverGrip(x, y);
        var onHandle = HandleAt(x, y);
        if (onHandle != _handleHover)
        {
            _handleHover = onHandle;
            Request();
        }

        if (_stack is not null)
        {
            return;
        }

        var onToolbar = ToolbarButtonAt(x, y);
        var hover = onToolbar is >= 0 ? onToolbar : null;
        if (hover != _toolbarHover)
        {
            _toolbarHover = hover;
            Request();
        }

        var onLevel = onToolbar is null && LevelButtonAt(x, y);
        if (onLevel != _levelHover)
        {
            _levelHover = onLevel;
            Request();
        }

        var cube = onToolbar is null ? ViewCube.Pick(Camera, x, y, Width, Scale) : null;
        // Nothing of the model is hovered under the toolbar, the level button or the cube (HoverHiddenAt says the same).
        var picked = cube is null && onToolbar is null && !onLevel ? PickAt(x, y, Filter) : PickResult.None;
        // A ghost is never picked, but where nothing that can be is under the pointer, the host is told which ghost is,
        // so it can say how to select what it is part of (C17).
        SetHover(picked, cube, picked.Top is null && cube is null && onToolbar is null && !onLevel ? GhostAt(x, y) : null);
        var mark = cube is null && onToolbar is null && !onLevel ? MarkAt(x, y, Hover) : null;
        if (mark != _markHover)
        {
            _markHover = mark;
            MarkHovered?.Invoke(mark);
            Request();
        }
    }

    // Whether what's drawn over the model hides it from the pointer at a pixel, so nothing of it is hovered there: the
    // toolbar (its bar too), the level button, the view cube. UpdateHover's rule, asked without hovering.
    private bool HoverHiddenAt(double x, double y) =>
        ToolbarButtonAt(x, y) is not null || LevelButtonAt(x, y) || ViewCube.Pick(Camera, x, y, Width, Scale) is not null;

    // After the scene or the camera changes under a still cursor.
    private void RefreshHover()
    {
        if (!double.IsNaN(_hoverX) && _button is null && _stack is null)
        {
            UpdateHover(_hoverX, _hoverY);
        }
    }

    private void SetHover(PickResult hover, Vector3? cube, string? ghost = null)
    {
        var changed = hover.Top?.Element != Hover.Top?.Element || ghost != GhostHover;
        var cubeChanged = cube != CubeHover;
        Hover = hover;
        CubeHover = cube;
        GhostHover = ghost;
        if (changed)
        {
            HoverChanged?.Invoke(hover);
        }

        if (changed || cubeChanged)
        {
            Request();
        }
    }

    private void Request()
    {
        FramePending = true;
        FrameRequested?.Invoke();
    }
}
