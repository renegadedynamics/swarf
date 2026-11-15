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
}

/// <summary>
/// The viewer (C17), apart from the head that shows it: what it shows, the camera, input, picking and the events back
/// to the host. A head (the desktop's OpenGL control, the browser's canvas) gives it a drawing interface, pointer events
/// in device pixels and the size, and draws a frame when <see cref="FrameRequested"/> asks. Everything happens on the
/// UI thread. It never sees the sheet: the host sets a scene of items with ids it chose, and hears back about elements
/// by those ids.
/// </summary>
public sealed class ViewerSession
{
    /// <summary>How far the pointer may move, in device-independent pixels, and still be a click rather than a drag.</summary>
    public const double ClickSlop = 4;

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
    private bool _dragging;
    private double _downX, _downY, _lastX, _lastY;
    private Vector3 _pivot;
    private bool _pivotSet;
    private float _panDepth;
    private Vector3? _cubeDown;
    private string? _toolbarDown;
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

    public event Action? CameraChanged;

    /// <summary>Something changed that needs a frame drawing; the head should draw one soon.</summary>
    public event Action? FrameRequested;

    /// <summary>Drawing failed; see <see cref="Failure"/>.</summary>
    public event Action<string>? Failed;

    /// <summary>A button of the toolbar near the selection was clicked, by its id.</summary>
    public event Action<string>? ToolbarClicked;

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
            ? Toolbar.Layout(at, _toolbar.Count, Width, Height, Scale)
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
    public void FitAll(bool animate = true) => Fit(_scene.Bounds, animate);

    /// <summary>Looks at a box (for instance the selection's) from the current direction.</summary>
    public void Fit(Bounds box, bool animate = true)
    {
        if (!box.IsEmpty)
        {
            MoveTo(Camera.Fitting(box, Camera.Pose.Yaw, Camera.Pose.Pitch, Aspect), animate);
        }
    }

    /// <summary>Looks along a direction (from the eye towards the model) at the whole scene.</summary>
    public void LookAlong(Vector3 direction, bool animate = true) => MoveTo(Fitting(direction), animate);

    public void MoveTo(CameraPose pose, bool animate = true)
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
        return Camera.Fitting(_scene.Bounds, yaw, pitch, Aspect);
    }

    // ----- From the head

    /// <summary>The drawing surface's size in device pixels, and device pixels per device-independent pixel.</summary>
    public void Resize(int width, int height, double scale)
    {
        (width, height) = (Math.Max(1, width), Math.Max(1, height));
        if ((width, height, scale) != (Width, Height, Scale))
        {
            (Width, Height, Scale) = (width, height, scale);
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

    /// <summary>Draws a frame into the head's current framebuffer, advancing any camera move.</summary>
    public void Render()
    {
        FramePending = false;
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
            _renderer.Draw(new FrameState(_scene, Camera, Width, Height, Scale, _highlighted, Hover.Top?.Element, _hidden,
                                          _button == PointerButton.Left && _dragging ? _pivot : null, CubeHover, _colours) { Toolbar = toolbar });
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

    public void PointerDown(double x, double y, PointerButton button)
    {
        if (_button is not null)
        {
            return; // a second button during a drag: ignored
        }

        if (button == PointerButton.Left && ToolbarButtonAt(x, y) is { } onToolbar)
        {
            // A press on the toolbar is for the toolbar: no orbit, no pick.
            _button = button;
            _toolbarDown = onToolbar >= 0 ? _toolbar[onToolbar].Id : "";
            return;
        }

        _move = null; // the user takes over from any camera move
        _button = button;
        _dragging = false;
        (_downX, _downY, _lastX, _lastY) = (x, y, x, y);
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

    public void PointerMove(double x, double y)
    {
        if (_toolbarDown is not null)
        {
            return;
        }

        if (_button is { } button)
        {
            if (!_dragging && Math.Max(Math.Abs(x - _downX), Math.Abs(y - _downY)) > ClickSlop * Scale)
            {
                _dragging = _cubeDown is null; // a drag that starts on the cube does nothing
            }

            if (_dragging)
            {
                var (dx, dy) = (x - _lastX, y - _lastY);
                if (button == PointerButton.Left)
                {
                    var perPixel = (float)(0.008 / Scale);
                    Camera.Orbit(_pivot, -(float)dx * perPixel, -(float)dy * perPixel);
                }
                else
                {
                    Camera.Pan(dx, dy, _panDepth, Height);
                }

                CameraChanged?.Invoke();
                Request();
            }

            (_lastX, _lastY) = (x, y);
            return;
        }

        UpdateHover(x, y);
    }

    public void PointerUp(double x, double y, PointerButton button, Modifiers modifiers)
    {
        if (_button != button)
        {
            return;
        }

        if (_toolbarDown is { } down)
        {
            _button = null;
            _toolbarDown = null;
            if (down.Length > 0 && ToolbarButtonAt(x, y) is { } at && at >= 0 && _toolbar[at].Id == down)
            {
                ToolbarClicked?.Invoke(down);
            }

            Request();
            return;
        }

        var click = !_dragging;
        var cube = _cubeDown;
        _button = null;
        _dragging = false;
        _cubeDown = null;
        if (click && button == PointerButton.Left)
        {
            if (cube is { } region)
            {
                if (ViewCube.Pick(Camera, x, y, Width, Scale) == region)
                {
                    LookAlong(-region);
                }
            }
            else
            {
                Picked?.Invoke(PickAt(x, y, Filter), modifiers);
            }
        }

        UpdateHover(x, y);
        Request();
    }

    /// <summary>The pointer left the viewer.</summary>
    public void PointerLeave()
    {
        if (_button is null)
        {
            SetHover(PickResult.None, null);
        }
    }

    /// <summary>The wheel turned: positive zooms in, towards the point under the cursor.</summary>
    public void Wheel(double x, double y, double delta)
    {
        if (delta == 0)
        {
            return;
        }

        _move = null;
        // Towards the point under the cursor, or a point at the pivot's depth along the cursor's line of sight.
        var ray = Camera.RayThrough(x, y, Width, Height);
        var hit = PickAt(x, y, ElementKinds.Faces).Top;
        var depth = MathF.Max(Vector3.Dot((_pivotSet ? _pivot : _scene.Bounds.Centre) - Camera.Eye, Camera.Forward), 1e-3f);
        var target = hit?.Point ?? ray.At(depth / MathF.Max(Vector3.Dot(ray.Direction, Camera.Forward), 1e-3f));
        var steps = Math.Clamp(delta, -5, 5);
        var fraction = (float)(1 - Math.Pow(0.85, steps)); // in steps out exactly undo steps in
        // No nearer than a ten-thousandth of the scene's size: close enough to see anything, far enough to stay precise.
        Camera.Zoom(target, fraction, MathF.Max(_scene.Bounds.Diagonal * 1e-4f, 1e-5f));
        CameraChanged?.Invoke();
        UpdateHover(x, y);
        Request();
    }

    /// <summary>What is under a pixel, by the scene's ray cast (C18).</summary>
    public PickResult PickAt(double x, double y, ElementKinds kinds)
    {
        if (_scene.Items.Count == 0)
        {
            return PickResult.None;
        }

        var ray = Camera.RayThrough(x, y, Width, Height);
        return _scene.Pick(ray, Camera.Tolerance((float)(PickRadius * Scale), Height), kinds,
                           _hidden.Count == 0 ? null : id => !_hidden.Contains(id));
    }

    private void UpdateHover(double x, double y)
    {
        (_hoverX, _hoverY) = (x, y);
        var onToolbar = ToolbarButtonAt(x, y);
        var hover = onToolbar is >= 0 ? onToolbar : null;
        if (hover != _toolbarHover)
        {
            _toolbarHover = hover;
            Request();
        }

        var cube = onToolbar is null ? ViewCube.Pick(Camera, x, y, Width, Scale) : null;
        SetHover(cube is null && onToolbar is null ? PickAt(x, y, Filter) : PickResult.None, cube);
    }

    // After the scene or the camera changes under a still cursor.
    private void RefreshHover()
    {
        if (!double.IsNaN(_hoverX) && _button is null)
        {
            UpdateHover(_hoverX, _hoverY);
        }
    }

    private void SetHover(PickResult hover, Vector3? cube)
    {
        var changed = hover.Top?.Element != Hover.Top?.Element;
        var cubeChanged = cube != CubeHover;
        Hover = hover;
        CubeHover = cube;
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
